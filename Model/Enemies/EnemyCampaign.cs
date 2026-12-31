using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 「敌人本体 + 意图 + 分伤」整局推演（2026-11-28 第 5 棒，`--simulate` 的新口径）。
    ///
    /// 与 <see cref="CampaignRun"/> 的关系：**同一套** BoardSession / ArmyPlan / BattleSim /
    /// RoundResolver / EnemyRun，只是把"敌人基地血"换成了"敌人本体血 + 战后分伤"。
    /// 这里没有第二份规则：
    ///   · 出兵 = <see cref="EnemyRun.BuildBattlePlan"/> 汇总的意图；
    ///   · 分伤 = <see cref="EnemyRun.AutoAllocate"/>（与手动确认共用 ConfirmAllocation）；
    ///   · 扣血 = <see cref="RoundResolver"/>（与手动局共用）。
    ///
    /// 无头保护：布阵倒计时整体跳过（BeginFormation(0)），分伤由确定性 AI 瞬时完成，
    /// 100 局零 UI 等待。
    /// </summary>
    public static class EnemyCampaign
    {
        /// <summary>
        /// 无头推演的局级效果接收端（BATON_12）：与 CampaignSession 共用同一份原子效果语义。
        /// </summary>
        private sealed class SimSink : ICardEffectSink
        {
            public PlayerBodyState Player;
            public EnemyRun Enemies;
            public Action<int> LoseHp;

            public void OnPlayerHpLost(int amount) => LoseHp?.Invoke(amount);

            public void OnSelfStatus(string statusId, int stacks)
            {
                if (Player != null && !string.IsNullOrEmpty(statusId)) Player.Statuses.Apply(statusId, stacks);
            }

            public void OnEnemyStatus(string statusId, int stacks)
            {
                if (Enemies == null || string.IsNullOrEmpty(statusId)) return;
                for (int i = 0; i < Enemies.Bodies.Count; i++)
                {
                    EnemyBodyState b = Enemies.Bodies[i];
                    if (b.Alive && b.Statuses != null) b.Statuses.Apply(statusId, stacks);
                }
            }

            public void OnStrategyPlayed() => Enemies?.OnPlayerStrategyPlayed();
        }

        public static CampaignResult Run(
            UnitCatalog units,
            CombatRules rules,
            PlanningConfig planning,
            IDictionary<string, object> shell,
            IDictionary<string, object> layout,
            BattleArena arena,
            LevelDef level,
            EnemyCatalog enemyCatalog,
            int seed,
            IDictionary<string, object> tuningDict = null,
            StatusCatalog statuses = null)
        {
            var result = new CampaignResult
            {
                LevelId = level != null ? level.Id : "",
                LevelName = level != null ? level.DisplayName : "",
                Seed = seed,
                PlayerBaseHpStart = level != null ? level.PlayerBaseHp : 0.0,
                EnemyBaseHpStart = level != null ? level.EnemyBaseHp : 0.0,
            };
            if (units == null || rules == null || planning == null || arena == null ||
                level == null || enemyCatalog == null || !level.HasEnemies)
            {
                result.Outcome = "draw";
                result.OutcomeText = "缺数据（或本关没有敌人本体），无法开战";
                return result;
            }

            var tuning = BattleTuning.FromDict(tuningDict);
            var notes = new List<string>();
            BoardSession board = BoardSession.Create(planning, units, shell, layout, seed, notes);
            result.Notes.AddRange(notes);

            // BATON_F_FIX：状态目录必须一起传进去 —— 少了它，`StatusStack` 落到
            // `StatusCatalog.Empty`，任何本体级 Buff/Debuff（力量/愤怒/虚弱…）都会被
            // "状态未注册"整条拒收（返回 false），推演与实战就会各跑一套规则。
            var enemies = new EnemyRun(enemyCatalog, level.Enemies, seed ^ 0x6C8E9CF5, statuses);
            result.EnemyBodiesTotal = enemies.Bodies.Count;
            if (enemies.Bodies.Count == 0)
            {
                result.Outcome = "draw";
                result.OutcomeText = "敌人编组为空";
                return result;
            }

            double playerHp = Math.Max(level.PlayerBaseHp, 0.0);
            double enemyHpMax = Math.Max(enemies.TotalMaxHp, 1);
            var player = new PlayerBodyState(statuses ?? StatusCatalog.Empty);
            board.Sink = new SimSink
            {
                Player = player,
                Enemies = enemies,
                LoseHp = n => playerHp = Math.Max(0.0, playerHp - Math.Max(n, 0)),
            };

            for (int ri = 0; ri < CampaignRun.MaxRounds && playerHp > 0.0 && !enemies.AllDead; ri++)
            {
                board.BeginPlanning();
                // BATON_12：下回合状态 + 敌方延迟 Debuff（与手动局同一顺序）。
                player.BeginRound();
                enemies.FlushPendingDebuffs(player);
                int cpPenalty = enemies.ConsumeCpPenalty();
                if (cpPenalty > 0) board.Match.ApplyCpPenalty(cpPenalty);
                CampaignRun.CountBuildCards(board, result, true);
                int handAtStart = board.Match.Hand.Count;
                ScriptedPlanner.Plan(board);
                CampaignRun.CountBuildCards(board, result, false);
                CampaignRun.CountEarlyBricks(board, result, ri, handAtStart);
                if (board.MaxBuildingStar > result.MaxBuildingStar)
                    result.MaxBuildingStar = board.MaxBuildingStar;
                board.EndPlanning();
                ArmyPlan plan = board.BuildArmyPlan();
                result.PlayerUnitsProduced += plan.UnitCount;

                // ① 抽意图（明牌）→ ② 汇总成一道波次 + 盾 + 状态挂载。
                enemies.RollIntents();
                foreach (EnemyBodyState body in enemies.Bodies)
                {
                    if (body.Intent == null) continue;
                    result.IntentCounts.TryGetValue(body.Intent.Type, out int n);
                    result.IntentCounts[body.Intent.Type] = n + 1;
                }
                EnemyWavePlan wavePlan = enemies.BuildBattlePlan();
                // BATON_12：塞牌（黏液）进玩家弃牌堆。
                for (int i = 0; i < wavePlan.InjectCards.Count; i++)
                {
                    EnemyIntentCardInject inj = wavePlan.InjectCards[i];
                    board.Match.AddCardToDiscard(inj.CardId, inj.Count);
                }
                LevelRound round = EnemyRun.MakeRound(wavePlan, $"第 {ri + 1} 轮");

                // ③ 一场 60 秒死斗（与手动局同一条代码路径）。
                var battle = new BattleSim(units, rules, arena, planning,
                    seed + 7919 * (ri + 1), tuning, statuses);
                battle.SetBaseHp(playerHp, enemies.TotalHp, level.PlayerBaseHp, enemyHpMax);
                battle.SetArmyModifiers(plan.Modifiers);
                BattleSession.SpawnArmy(battle, plan, level, tuning, arena);
                BattleSession.ScheduleEnemyWaves(battle, round, level, arena);
                // 2026-11-28 第 6 棒：defend 意图真的在战场上立塔（与手动局同一条代码路径）。
                int towers = BattleSession.SpawnEnemyTowers(battle, wavePlan, level, tuning, arena);
                result.TowersSpawned += towers;
                if (towers > 0) result.TowerRounds += 1;
                result.PlayerTowersSpawned += plan.Towers.Count;
                // BATON_12：玩家本体状态（铁壁/重振/力量）与敌方本体状态在部署这一刻拍给全场。
                battle.StampBodyStatuses(0, player.Snapshot());
                battle.StampBodyStatuses(1, enemies.AggregateStatuses());
                battle.BeginFormation(0.0);
                EnemyRun.ApplyToBattle(battle, wavePlan);
                double seconds = level.RoundSeconds > 0.0 ? level.RoundSeconds : LevelDef.RoundSecondsSpec;
                battle.Run(seconds);
                bool timeUp = battle.Time >= seconds - 0.06;
                battle.Finish(timeUp ? "time" : "wipe");
                result.TowersKilled += CountDeadTowers(battle, 1);

                // BATON_12「掠夺」：带掠夺的单位击杀非塔 → 下回合额外刷。
                int plunder = 0;
                for (int i = 0; i < battle.Kills.Count; i++)
                {
                    BattleKill k = battle.Kills[i];
                    if (k.KillerSide == 1 && k.KillerPlunder && !k.VictimIsTower) plunder += 1;
                }
                if (plunder > 0) enemies.AddPlunderKills(plunder);
                // BATON_06PD：feed_on_war 击杀记账 + reckless 触发判定（与手动局同一条规则）。
                enemies.RecordKills(battle.Kills);
                enemies.NotifyRoundOutcome(1, battle.SurvivingOwnerCores(1));

                // ④ 结算：只产出"可分伤点数"，不扣敌基地血（敌人血在本体上）。
                RoundResult rr = RoundResolver.Settle(ri, round.Label, battle, tuning,
                    playerHp, enemies.TotalHp, timeUp);
                result.EnemyUnitsSpawned += rr.Stats != null ? rr.Stats.EnemyUnitsSpawned : 0;
                playerHp = rr.PlayerBaseHpAfter;
                rr.EnemyBaseHpAfter = enemies.TotalHp;

                // ⑤ 战后分伤（确定性 AI，零等待）。
                int pool = rr.DamagePool;
                result.Pools.Add(pool);
                if (pool > 0 && enemies.AliveCount > 0)
                {
                    DamageAllocation draft = enemies.BeginAllocation(pool);
                    if (draft != null)
                    {
                        AllocationResult ar = enemies.AutoAllocate();
                        result.AllocationRounds += 1;
                        result.TotalAllocated += ar.TotalApplied;
                        result.TotalBlockAbsorbed += enemies.TotalBlockAbsorbed;
                        rr.Notes.Add($"分伤 {ar.TotalApplied} 点 → " + DescribeHits(ar));
                        if (!ar.Ok) result.Notes.Add("分伤被拒：" + ar.Reason);
                    }
                }
                // BATON_06PD：本轮结算后召唤爪牙（下一轮正常组装）。
                enemies.ResolveRoundEnd();
                result.RoundResults.Add(rr);
                result.PlayerBaseDamageDealt += rr.PlayerBaseDamageApplied;
                result.PlayerBaseDamageTaken += rr.EnemyBaseDamageApplied;
                if (rr.BerserkTriggered) result.BerserkRounds += 1;
                if (rr.TieDiffUsed) result.TieDiffRounds += 1;
            }

            result.EnemyBodiesKilled = enemies.KilledCount;
            result.Rounds = result.RoundResults.Count;
            result.MergeUpgrades = board.MergeUpgrades;
            result.PlayerBaseHp = Math.Max(playerHp, 0.0);
            result.EnemyBaseHp = Math.Max(enemies.TotalHp, 0);
            double sec = 0.0;
            foreach (RoundResult rr in result.RoundResults) sec += rr.Seconds;
            result.Seconds = Math.Round(sec * 10.0) / 10.0;

            if (enemies.AllDead)
            {
                result.Outcome = "win";
                result.OutcomeText = $"胜利 · 第 {result.Rounds} 轮清空全部 {result.EnemyBodiesTotal} 名敌人本体" +
                                     $"（我方剩 {result.PlayerBaseHp:0}）";
            }
            else if (result.PlayerBaseHp <= 0.0)
            {
                result.Outcome = "lose";
                result.OutcomeText = $"战败 · 第 {result.Rounds} 轮基地被破";
            }
            else
            {
                result.Outcome = "draw";
                result.OutcomeText = $"僵持 · {CampaignRun.MaxRounds} 轮后敌人还剩 " +
                                     $"{enemies.AliveCount}/{result.EnemyBodiesTotal} 名（我方 {result.PlayerBaseHp:0}）";
            }
            return result;
        }

        /// <summary>
        /// 某一方被打掉的防御塔座数（塔是每轮重置的战场实体，不碰棋盘）。
        /// 2026-12-04 BATON_04：改走 <see cref="BattleSim.TowersKilled"/> —— 旧的
        /// "遍历快照数 !Alive 的塔"永远数到 0（阵亡实体在快照里已被剔除）。
        /// </summary>
        private static int CountDeadTowers(BattleSim battle, int side)
        {
            if (battle == null) return 0;
            return battle.TowersKilled(side);
        }

        private static string DescribeHits(AllocationResult ar)
        {
            var parts = new List<string>();
            for (int i = 0; i < ar.Hits.Count; i++)
            {
                AllocationHit h = ar.Hits[i];
                parts.Add($"{h.EnemyId} -{h.HpLost}" + (h.BlockAbsorbed > 0 ? $"(盾{h.BlockAbsorbed})" : "") +
                          (h.Killed ? " 阵亡" : ""));
            }
            return string.Join("；", parts);
        }
    }
}
