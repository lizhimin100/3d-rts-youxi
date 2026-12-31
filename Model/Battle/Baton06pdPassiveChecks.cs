using System;
using System.Collections.Generic;
using Vec2 = System.Numerics.Vector2;

namespace WarIsland.Model
{
    /// <summary>
    /// BATON_06PD 第一章 10 个敌人被动 + 17 场遭遇接线的确定性自检（纯 Model，零 Godot）。
    /// 每条被动都直接跑真实内核（EnemyRun / DamageAllocation / BattleSim / BoardSession），
    /// 不重推公式；失败时 detail 带关键读数便于定位。
    /// </summary>
    internal static class Baton06pdPassiveChecks
    {
        // =============================================================
        // 入口
        // =============================================================
        public static void Run(
            CheckReport report, UnitCatalog units, CombatRules rules, PlanningConfig cfg,
            StatusCatalog statuses, EnemyCatalog enemies, LevelSet levels,
            IDictionary<string, object> levelsDict, IDictionary<string, object> shellDict,
            IDictionary<string, object> layoutDict)
        {
            Safe(report, "P01", () => AlertCheck(report, enemies, statuses));
            Safe(report, "P02", () => FeedOnWarCheck(report, enemies, statuses));
            Safe(report, "P03", () => WarDrumCheck(report, enemies, statuses));
            Safe(report, "P04", () => RobberyCheck(report, enemies, statuses));
            Safe(report, "P05", () => RecklessCheck(report, enemies, statuses));
            Safe(report, "P06", () => RegularArmyCheck(report, enemies, statuses));
            Safe(report, "P07", () => SlimeSplitCheck(report, units, rules, cfg, statuses, levels, levelsDict, shellDict, layoutDict));
            Safe(report, "P08", () => SlimeCardCheck(report, enemies, statuses, cfg));
            Safe(report, "P09", () => SummonMinionsCheck(report, enemies, statuses));
            Safe(report, "P10", () => BloodlustCheck(report, enemies, statuses, cfg, units, shellDict, layoutDict));
            Safe(report, "P11", () => RosterCheck(report, enemies, units, levels, levelsDict));
            Safe(report, "P12", () => PassiveParamsCheck(report, enemies));
        }

        private static void Safe(CheckReport report, string tag, Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                report.Expect(false, $"[{tag}] 检查执行异常（真实代码抛错）",
                    ex.GetType().Name + ": " + ex.Message);
            }
        }

        // =============================================================
        // 工具
        // =============================================================
        private static EnemyRun NewRun(EnemyCatalog enemies, StatusCatalog statuses, int seed, params string[] ids)
        {
            var roster = new List<EnemySpawn>();
            for (int i = 0; i < ids.Length; i++) roster.Add(new EnemySpawn { Id = ids[i] });
            return new EnemyRun(enemies, roster, seed, statuses);
        }

        private static bool HasUnitSpawns(EnemyBodyState b)
        {
            return b != null && b.Intent != null && b.Intent.SpawnUnits.Count > 0;
        }

        private static int CountPlanSquads(EnemyWavePlan plan, string unitId, string ownerCore = null)
        {
            int n = 0;
            if (plan == null) return 0;
            for (int i = 0; i < plan.Squads.Count; i++)
            {
                WaveSquad sq = plan.Squads[i];
                if (!string.Equals(sq.Unit, unitId, StringComparison.Ordinal)) continue;
                if (!string.IsNullOrEmpty(ownerCore) && !string.Equals(sq.OwnerCore ?? "", ownerCore, StringComparison.Ordinal))
                    continue;
                n += Math.Max(sq.Count, 1);
            }
            return n;
        }

        private static int FirstSquadTempBonus(EnemyWavePlan plan, string ownerCore)
        {
            for (int i = 0; i < plan.Squads.Count; i++)
            {
                if (string.Equals(plan.Squads[i].OwnerCore ?? "", ownerCore, StringComparison.Ordinal))
                    return plan.Squads[i].TempAttackBonus;
            }
            return -999;
        }

        private static bool AllSquadsStar(EnemyWavePlan plan, string ownerCore, int wantStar, out int seen, out int badStar)
        {
            seen = 0;
            badStar = -1;
            for (int i = 0; i < plan.Squads.Count; i++)
            {
                WaveSquad sq = plan.Squads[i];
                if (!string.Equals(sq.OwnerCore ?? "", ownerCore, StringComparison.Ordinal)) continue;
                seen += 1;
                if (sq.Star != wantStar) { badStar = sq.Star; return false; }
            }
            return seen > 0;
        }

        private static IDictionary<string, object> FindLevelRow(IDictionary<string, object> levelsDict, string id)
        {
            List<object> rows = JVal.List(levelsDict, "levels");
            if (rows == null) return null;
            for (int i = 0; i < rows.Count; i++)
            {
                var row = JVal.AsDict(rows[i]);
                if (row != null && JVal.Str(row, "id", "") == id) return row;
            }
            return null;
        }

        private static BattleArena ArenaFor(LevelDef level, UnitCatalog units,
            IDictionary<string, object> levelsDict, IDictionary<string, object> shells,
            IDictionary<string, object> layouts)
        {
            var row = FindLevelRow(levelsDict, level.Id);
            return row == null ? null : BattleArena.FromDict(row, shells, layouts, null, units, null);
        }

        // =============================================================
        // 1. alert：第一次确认伤害按 TOTAL 分配额 ceil(×0.5)，预览/取消不消耗
        // =============================================================
        private static void AlertCheck(CheckReport report, EnemyCatalog enemies, StatusCatalog statuses)
        {
            EnemyRun run = NewRun(enemies, statuses, 7301, "gnoll_sentry");
            EnemyBodyState sentry = run.At(0);
            int hp0 = sentry.Hp;

            // 预览：分配 5 颗 → 有效伤害 ceil(5×0.5)=3，但预览不消耗 alert
            DamageAllocation d = run.BeginAllocation(5);
            bool added = d != null && d.TryAdd(0, 5);
            int eff5 = d.EffectiveAlloc(0);
            int previewHp = d.PreviewHpAfter(0);
            int previewerHp = hp0 - 3;
            bool previewNoConsume = added && !sentry.AlertConsumed && sentry.Hp == hp0;
            // 取消（清空草稿）同样不消耗 alert
            d.Clear();
            bool cancelNoConsume = !sentry.AlertConsumed && sentry.Hp == hp0;
            report.Expect(eff5 == 3 && previewHp == previewerHp && previewNoConsume && cancelNoConsume,
                "[P01] alert 预览：分 5 颗显示生效 3（ceil 5×0.5），预览/取消都不消耗警觉",
                $"eff={eff5} previewHp={previewHp}/{previewerHp} consumed={sentry.AlertConsumed}");

            // 1 颗光点击（pool=1）：允许，且 ceil(1×0.5)=1，确认后消耗警觉
            DamageAllocation d1 = run.BeginAllocation(1);
            bool added1 = d1 != null && d1.TryAdd(0, 1);
            int eff1 = d1 != null ? d1.EffectiveAlloc(0) : -1;
            int previewHp1 = d1 != null ? d1.PreviewHpAfter(0) : -1;
            AllocationResult res1 = run.ConfirmAllocation();
            bool pokeOk = added1 && eff1 == 1 && res1.Ok && sentry.AlertConsumed
                && sentry.Hp == previewHp1 && sentry.Hp == hp0 - 1
                && res1.Hits.Count == 1 && res1.Hits[0].Effective == 1;
            report.Expect(pokeOk,
                "[P01] alert 1 颗光点击可生效（1 伤害），确认提交才消耗且预览=实际",
                $"ok={res1.Ok} hp={sentry.Hp}/{hp0 - 1} consumed={sentry.AlertConsumed} hitEff={(res1.Hits.Count > 0 ? res1.Hits[0].Effective : -1)}");

            // 消耗之后再挨打：全额生效（不再减半）
            if (sentry.Alive)
            {
                int hpBefore = sentry.Hp;
                DamageAllocation d2 = run.BeginAllocation(4);
                d2.TryAdd(0, 4);
                int eff2 = d2.EffectiveAlloc(0);
                AllocationResult res2 = run.ConfirmAllocation();
                report.Expect(eff2 == 4 && res2.Ok && sentry.Hp == Math.Max(0, hpBefore - 4),
                    "[P01] alert 消耗后后续伤害全额生效（不再减半）",
                    $"eff={eff2} hp={hpBefore}->{sentry.Hp}");
            }
            else
            {
                report.Expect(false, "[P01] alert 后续伤害校验：1 点伤害不应击杀哨兵", $"hp={sentry.Hp}");
            }

            // 提交路径的预览与实际血量一致
            EnemyRun run2 = NewRun(enemies, statuses, 7302, "gnoll_sentry");
            EnemyBodyState s2 = run2.At(0);
            DamageAllocation d3 = run2.BeginAllocation(5);
            d3.TryAdd(0, 5);
            int pv = d3.PreviewHpAfter(0);
            AllocationResult r3 = run2.ConfirmAllocation();
            report.Expect(r3.Ok && r3.Hits.Count > 0 && r3.Hits[0].Effective == 3 && s2.Hp == pv,
                "[P01] alert 确认：TOTAL 5 颗 → 生效 3，提交后血量 == 预览血量",
                $"eff={(r3.Hits.Count > 0 ? r3.Hits[0].Effective : -1)} preview={pv} hp={s2.Hp}");
        }

        // =============================================================
        // 2. feed_on_war：只认本核心小队击杀玩家非塔士兵；下回合 +1，用掉清零
        // =============================================================
        private static void FeedOnWarCheck(CheckReport report, EnemyCatalog enemies, StatusCatalog statuses)
        {
            EnemyRun run = NewRun(enemies, statuses, 7311, "gnoll_plunderer");
            EnemyBodyState body = run.At(0);
            string owner = body.Id;
            var kills = new List<BattleKill>
            {
                // 计数：本核心自己的小队击杀玩家士兵
                new BattleKill { KillerSide = 1, VictimSide = 0, VictimIsTower = false, KillerOwnerCore = owner, KillerUnitId = "bandit_plunderer", VictimUnitId = "alliance_footman" },
                // 不计数：防御塔
                new BattleKill { KillerSide = 1, VictimSide = 0, VictimIsTower = true, KillerOwnerCore = owner },
                // 不计数：其他核心的小队
                new BattleKill { KillerSide = 1, VictimSide = 0, VictimIsTower = false, KillerOwnerCore = "bandit_brigand" },
                // 不计数：玩家杀敌
                new BattleKill { KillerSide = 0, VictimSide = 1, VictimIsTower = false, KillerOwnerCore = owner },
            };
            int added = run.RecordKills(kills);
            report.Expect(added == 1 && body.FeedBonusPending == 1,
                "[P02] feed_on_war 记账：4 条流水只计 1 条（本核心杀玩家非塔士兵）",
                $"added={added} pending={body.FeedBonusPending}");

            // 下回合：对照同 seed 未击杀的对照组，本核心掠夺者应恰好 +1，用后清零
            EnemyRun control = NewRun(enemies, statuses, 7311, "gnoll_plunderer");
            control.RollIntents();
            EnemyWavePlan controlPlan = control.BuildBattlePlan();
            int controlRaiders = CountPlanSquads(controlPlan, "bandit_plunderer", control.At(0).Id);

            run.RollIntents();
            EnemyWavePlan plan = run.BuildBattlePlan();
            int planRaiders = CountPlanSquads(plan, "bandit_plunderer", owner);
            report.Expect(planRaiders == controlRaiders + 1 && body.FeedBonusPending == 0,
                "[P02] feed_on_war 生效：下回合本核心掠夺者比对照组 +1（出兵总览含预加），用后清零",
                $"control={controlRaiders} plan={planRaiders} pending={body.FeedBonusPending}");

            // 再下一轮不带加成：回到与对照组同轮次同口径
            control.RollIntents();
            EnemyWavePlan controlPlan2 = control.BuildBattlePlan();
            int controlRaiders2 = CountPlanSquads(controlPlan2, "bandit_plunderer", control.At(0).Id);
            run.RollIntents();
            EnemyWavePlan plan2 = run.BuildBattlePlan();
            int raiders2 = CountPlanSquads(plan2, "bandit_plunderer", owner);
            report.Expect(raiders2 == controlRaiders2,
                "[P02] feed_on_war 是一次性 1 回合加成：下一轮不再追加",
                $"control={controlRaiders2} plan={raiders2}");

            // 其他核心击杀不计入本核心
            EnemyRun run3 = NewRun(enemies, statuses, 7312, "gnoll_plunderer");
            int other = run3.RecordKills(new List<BattleKill>
            {
                new BattleKill { KillerSide = 1, VictimSide = 0, VictimIsTower = false, KillerOwnerCore = "gnoll_drummer" },
            });
            report.Expect(other == 0 && run3.At(0).FeedBonusPending == 0,
                "[P02] feed_on_war 反向：别的核心击杀不给本核心加人",
                $"added={other} pending={run3.At(0).FeedBonusPending}");
        }

        // =============================================================
        // 3. war_drum：只给 top-to-bottom 位于战鼓手**上方**的已组装友军 +2 攻（本轮、临时、不含塔）
        // =============================================================
        private static void WarDrumCheck(CheckReport report, EnemyCatalog enemies, StatusCatalog statuses)
        {
            EnemyRun found = null;
            EnemyWavePlan plan = null;
            for (int seed = 1; seed <= 120 && plan == null; seed++)
            {
                EnemyRun run = NewRun(enemies, statuses, 7320 + seed,
                    "gnoll_sentry", "gnoll_drummer", "gnoll_vanguard");
                run.RollIntents();
                if (!HasUnitSpawns(run.At(0)) || !HasUnitSpawns(run.At(2))) continue;
                found = run;
                plan = run.BuildBattlePlan();
            }
            if (plan == null)
            {
                report.Expect(false, "[P03] war_drum：找不到哨兵+先锋同时出兵的确定性种子（数据异常）");
                return;
            }
            string sentryId = found.At(0).Id;
            string drummerId = found.At(1).Id;
            string vanguardId = found.At(2).Id;

            int sentryBonus = FirstSquadTempBonus(plan, sentryId);
            int vanguardBonus = FirstSquadTempBonus(plan, vanguardId);
            int drummerBonus = FirstSquadTempBonus(plan, drummerId);
            int buffedUnits = plan.WarDrumBuffedUnits;
            report.Expect(sentryBonus == 2 && vanguardBonus == 0,
                "[P03] war_drum：S02 顺序（哨兵→战鼓手→先锋）哨兵 +2 攻、下方先锋 0 加成",
                $"sentry={sentryBonus} vanguard={vanguardBonus} drummer={drummerBonus} buffed={buffedUnits}");

            // 战鼓手自己的小队不会被自己加成（上面都不满足 j < i）
            report.Expect(drummerBonus == 0 || drummerBonus == -999,
                "[P03] war_drum：战鼓手自身小队不吃自己的鼓（只加成已组装友军）",
                $"drummer={drummerBonus}");

            // 临时：不写进本体永久力量，回合结束清零
            int strengthOnSentry = found.At(0).Statuses != null ? found.At(0).Statuses.Get("strength") : 0;
            found.EndRoundStatuses();
            int strengthAfterEnd = found.At(0).Statuses != null ? found.At(0).Statuses.Get("strength") : 0;
            report.Expect(strengthOnSentry == 0 && strengthAfterEnd == 0,
                "[P03] war_drum 是临时攻击加成：不写本体力量/士气，回合结束不残留",
                $"before={strengthOnSentry} after={strengthAfterEnd}");

            // 塔不会被加攻：WarDrum 只改 Squads（塔走 SpawnTowers/Towers，天然不在 Squads 里）
            bool towersInSquads = false;
            for (int i = 0; i < plan.Squads.Count; i++)
            {
                if (plan.Squads[i].Unit == "enemy_defense_tower" || plan.Squads[i].Unit == "watchtower_bolt") towersInSquads = true;
            }
            report.Expect(!towersInSquads,
                "[P03] war_drum：加攻只作用于出兵小队，防御塔不在加成名单内",
                $"towersInSquads={towersInSquads} planTowers={plan.TowerCount}");

            // 反向：把战鼓手移到最下面（先锋在它上面）→ 先锋这次应吃到 +2，哨兵 0
            EnemyRun rev = NewRun(enemies, statuses, 7333, "gnoll_sentry", "gnoll_vanguard", "gnoll_drummer");
            EnemyWavePlan revPlan = null;
            for (int seed = 1; seed <= 120 && revPlan == null; seed++)
            {
                rev = NewRun(enemies, statuses, 7340 + seed, "gnoll_sentry", "gnoll_vanguard", "gnoll_drummer");
                rev.RollIntents();
                if (!HasUnitSpawns(rev.At(0)) || !HasUnitSpawns(rev.At(1))) continue;
                revPlan = rev.BuildBattlePlan();
            }
            if (revPlan != null)
            {
                int sRev = FirstSquadTempBonus(revPlan, rev.At(0).Id);
                int vRev = FirstSquadTempBonus(revPlan, rev.At(1).Id);
                report.Expect(sRev == 2 && vRev == 2,
                    "[P03] war_drum 反向：鼓手移到最后时，上方哨兵与先锋都吃 +2",
                    $"sentry={sRev} vanguard={vRev}");
            }
            else
            {
                report.Expect(false, "[P03] war_drum 反向：找不到确定性种子");
            }
        }

        // =============================================================
        // 4. robbery：进攻军队才偷 min(10, 当前金币)，不为负；击败后精确退赃
        // =============================================================
        private static void RobberyCheck(CheckReport report, EnemyCatalog enemies, StatusCatalog statuses)
        {
            EnemyRun attackRun = null;
            EnemyWavePlan attackPlan = null;
            for (int seed = 1; seed <= 120 && attackPlan == null; seed++)
            {
                EnemyRun r = NewRun(enemies, statuses, 7350 + seed, "bandit_robber");
                r.RollIntents();
                if (!HasUnitSpawns(r.At(0))) continue;
                attackRun = r;
                attackPlan = r.BuildBattlePlan(25);
            }
            if (attackPlan == null)
            {
                report.Expect(false, "[P04] robbery：找不到土匪进攻意图的确定性种子");
                return;
            }
            string owner = attackRun.At(0).Id;
            report.Expect(attackPlan.RobberyStolen == 10 && attackRun.LastStolenGold == 10
                && attackRun.StolenByCore(owner) == 10 && attackRun.PlayerGoldAvailable == 15,
                "[P04] robbery：进攻军队从 25 金里偷 10（上限 10），剩余 15",
                $"stolen={attackPlan.RobberyStolen} ledger={attackRun.StolenByCore(owner)} avail={attackRun.PlayerGoldAvailable}");

            // 金币不足 10：只偷当前金币，绝不为负
            EnemyRun poorRun = null;
            for (int seed = 1; seed <= 120 && poorRun == null; seed++)
            {
                EnemyRun r = NewRun(enemies, statuses, 7360 + seed, "bandit_robber");
                r.RollIntents();
                if (!HasUnitSpawns(r.At(0))) continue;
                EnemyWavePlan p = r.BuildBattlePlan(4);
                if (p.RobberyStolen != 4) { poorRun = r; break; }
                poorRun = r;
            }
            int poorStolen = poorRun.BuildBattlePlan(4).RobberyStolen;
            report.Expect(poorStolen == 4 && poorRun.PlayerGoldAvailable == 0,
                "[P04] robbery：只有 4 金时偷 4（不为负、不超过当前金币）",
                $"stolen={poorStolen} avail={poorRun.PlayerGoldAvailable}");

            // 仅固守（无出兵载荷）不偷：土匪剧本第 2 轮 = robber_fortify
            EnemyRun fortRun = NewRun(enemies, statuses, 7371, "bandit_robber");
            fortRun.RollIntents();                 // 第 1 轮：robber_raid
            fortRun.BuildBattlePlan(25);
            fortRun.RollIntents();                 // 第 2 轮：robber_fortify
            EnemyWavePlan fortPlan = fortRun.BuildBattlePlan(25);
            report.Expect(fortPlan.RobberyStolen == 0 && fortPlan.Towers.Count > 0,
                "[P04] robbery：仅立塔固守的回合不偷金币",
                $"stolen={fortPlan.RobberyStolen} towers={fortPlan.Towers.Count} intent={fortRun.At(0).Intent?.IntentId}");

            // 击败土匪本体后：退赃精确等于实际偷走的金额
            int hp = attackRun.At(0).Hp;
            DamageAllocation d = attackRun.BeginAllocation(500);
            bool draftOk = d != null;
            if (draftOk) d.FillAll();
            AllocationResult res = attackRun.ConfirmAllocation();
            int ready = attackRun.RobberyRefundReady;
            int claimed = attackRun.ClaimRobberyRefund();
            report.Expect(res.Ok && attackRun.AllDead && ready == 10 && claimed == 10
                && attackRun.ClaimRobberyRefund() == 0,
                "[P04] robbery：击败后精确退赃 10 金（专用战后奖励行），重复领取为 0",
                $"ok={res.Ok} ready={ready} claimed={claimed} dead={attackRun.AllDead}");
        }

        // =============================================================
        // 5. reckless：仅自身小队造成 >0 本伤害才触发；CP -1 不叠加；自身下回合 +1★（封顶 3★）
        // =============================================================
        private static void RecklessCheck(CheckReport report, EnemyCatalog enemies, StatusCatalog statuses)
        {
            EnemyRun run = NewRun(enemies, statuses, 7380, "bandit_brigand");
            EnemyBodyState b = run.At(0);
            string id = b.Id;

            // 无本伤害 → 不触发
            int t0 = run.NotifyRoundOutcome(0, new HashSet<string> { id });
            bool zeroDamageOk = t0 == 0 && run.NextRoundCpPenalty == 0 && b.RecklessStarBonus == 0;
            // 有伤害但自身小队没幸存 → 不触发
            int t1 = run.NotifyRoundOutcome(1, new HashSet<string>());
            bool deadSquadOk = t1 == 0 && run.NextRoundCpPenalty == 0 && b.RecklessStarBonus == 0;
            report.Expect(zeroDamageOk && deadSquadOk,
                "[P05] reckless：没打到玩家本体 / 自身小队全灭（别队造成伤害）都不触发",
                $"t0={t0} t1={t1} pen={run.NextRoundCpPenalty} star={b.RecklessStarBonus}");

            // 触发：-1 CP + 自身下回合 +1★
            int t2 = run.NotifyRoundOutcome(1, new HashSet<string> { id });
            int pen1 = run.NextRoundCpPenalty;
            int starBonus = b.RecklessStarBonus;
            // 多个强盗触发/重复触发：CP 惩罚不叠加（仍为 1）
            run.NotifyRoundOutcome(1, new HashSet<string> { id });
            int pen2 = run.NextRoundCpPenalty;
            report.Expect(t2 == 1 && pen1 == 1 && pen2 == 1 && starBonus == 1,
                "[P05] reckless 触发：玩家下回合 CP -1（不叠加，恒为 1），本核心下回合 +1★",
                $"trig={t2} pen1={pen1} pen2={pen2} starBonus={starBonus}");

            run.RollIntents();
            EnemyWavePlan plan = run.BuildBattlePlan();
            int seen = 0, bad = -1;
            bool all2 = AllSquadsStar(plan, id, 2, out seen, out bad);
            report.Expect(all2 && b.RecklessStarBonus == 0,
                "[P05] reckless 下回合：本核心进攻单位 1★→2★，消费后清零",
                $"seen={seen} bad={bad} remain={b.RecklessStarBonus}");

            // 封顶 3★
            b.RecklessStarBonus = 3;
            run.RollIntents();
            EnemyWavePlan plan2 = run.BuildBattlePlan();
            int bad2 = -1, seen2 = 0;
            bool all3 = AllSquadsStar(plan2, id, 3, out seen2, out bad2);
            report.Expect(all3,
                "[P05] reckless 星级加成封顶 3★（1★ + 加成不会超过 3★）",
                $"seen={seen2} bad={bad2}");

            // 消费一次
            int consumed = run.ConsumeCpPenalty();
            report.Expect(consumed == 1 && run.ConsumeCpPenalty() == 0,
                "[P05] reckless CP 惩罚只作用于下一轮（消费后清零）",
                $"consumed={consumed}");
        }

        // =============================================================
        // 6. regular_army：R1-2=1★，R3-4=2★，R5+=3★（含哨塔）
        // =============================================================
        private static void RegularArmyCheck(CheckReport report, EnemyCatalog enemies, StatusCatalog statuses)
        {
            EnemyRun run = NewRun(enemies, statuses, 7390, "alliance_rebel");
            EnemyBodyState b = run.At(0);
            string id = b.Id;
            var stars = new List<int>();
            var towerStars = new List<int>();
            for (int r = 1; r <= 5; r++)
            {
                run.RollIntents();
                EnemyWavePlan plan = run.BuildBattlePlan();
                int seen = 0, bad = -1;
                int want = r >= 5 ? 3 : r >= 3 ? 2 : 1;
                AllSquadsStar(plan, id, want, out seen, out bad);
                stars.Add(bad < 0 && seen > 0 ? want : bad);
                int tw = plan.Towers.Count > 0 ? plan.Towers[0].Star : 0;
                towerStars.Add(tw);
            }
            bool starOk = stars[0] == 1 && stars[1] == 1 && stars[2] == 2 && stars[3] == 2 && stars[4] == 3;
            report.Expect(starOk,
                "[P06] regular_army：R1-2=1★、R3-4=2★、R5=3★（联盟叛军全部出兵单位）",
                $"stars=[{string.Join(",", stars)}]");

            // 哨塔也吃星级（专门找一局第 3 轮选了固守意图的种子）
            bool towerChecked = false;
            int towerStar = -1;
            for (int seed = 1; seed <= 80 && !towerChecked; seed++)
            {
                EnemyRun tr = NewRun(enemies, statuses, 7400 + seed, "alliance_rebel");
                for (int k = 0; k < 4; k++) tr.RollIntents();   // 第 4 轮 = rebel_fortify（带塔）
                if (tr.At(0).Intent == null || tr.At(0).Intent.SpawnTowers.Count == 0) continue;
                EnemyWavePlan tp = tr.BuildBattlePlan();
                if (tp.Towers.Count > 0) { towerStar = tp.Towers[0].Star; towerChecked = true; }
            }
            report.Expect(towerChecked && towerStar == 2,
                "[P06] regular_army：第 4 轮（2★ 档）联盟叛军的哨塔也升为 2★",
                $"checked={towerChecked} star={towerStar}");
        }

        // =============================================================
        // 7. slime_split：4pop 大 → 2×2pop 中 → 4×1pop 小 → 8×0pop 迷你（不再分裂）；
        //    只在战场实体层；迷你仅存不算清场且对本体 0 伤害；1x 与跳过一致
        // =============================================================
        private static void SlimeSplitCheck(CheckReport report, UnitCatalog units, CombatRules rules,
            PlanningConfig cfg, StatusCatalog statuses, LevelSet levels,
            IDictionary<string, object> levelsDict, IDictionary<string, object> shells,
            IDictionary<string, object> layouts)
        {
            LevelDef level = levels.Get("level_c1_w03_slime_pair");
            if (level == null) { report.Expect(false, "[P07] slime_split：找不到关卡 level_c1_w03_slime_pair"); return; }

            // 数据链：large→2 medium→2 small→2 mini，mini 无分裂
            UnitDef large = units.Get("large_slime");
            UnitDef medium = units.Get("medium_slime");
            UnitDef small = units.Get("small_slime");
            UnitDef mini = units.Get("mini_slime");
            bool chainData = large != null && medium != null && small != null && mini != null
                && large.SplitCount == 2 && large.SplitUnitId == "medium_slime"
                && medium.SplitCount == 2 && medium.SplitUnitId == "small_slime"
                && small.SplitCount == 2 && small.SplitUnitId == "mini_slime"
                && !mini.CanSplit;
            report.Expect(chainData,
                "[P07] slime_split 数据链：大→2 中→2 小→2 迷你，迷你不可再分裂",
                $"L={large?.SplitUnitId}x{large?.SplitCount} M={medium?.SplitUnitId}x{medium?.SplitCount} S={small?.SplitUnitId}x{small?.SplitCount} miniCanSplit={mini?.CanSplit}");

            BattleArena arena = ArenaFor(level, units, levelsDict, shells, layouts);
            if (arena == null) { report.Expect(false, "[P07] slime_split：战场几何不可用"); return; }
            Vec2 e0 = arena.LaneToWorld(level.Battlefield.DeployEnemy, 0.0);
            Vec2 p0 = arena.TileSpawnWorld(0);

            var battle = new BattleSim(units, rules, arena, cfg, 7411, null, statuses);
            battle.SetBaseHp(level.PlayerBaseHp, level.EnemyBaseHp);
            // 假想敌本体：只喂一个 ownerCore 字符串，绝不创建 EnemyRun / 本体档案
            int big = battle.AddUnit(1, "large_slime", 1, e0.X, e0.Y, "", 0, null, 0.0, 0, "", "slime_core", 0, true, 0);
            battle.DebugKill(big);
            int mediums = CountAlive(battle, 1, "medium_slime");
            int mediumsEnabled = CountAliveSplitEnabled(battle, 1, "medium_slime", "slime_core");
            battle.DebugKill(FindFirstAlive(battle, 1, "medium_slime"));
            battle.DebugKill(FindFirstAlive(battle, 1, "medium_slime"));
            int smalls = CountAlive(battle, 1, "small_slime");
            for (int i = 0; i < 4; i++) battle.DebugKill(FindFirstAlive(battle, 1, "small_slime"));
            int minis = CountAlive(battle, 1, "mini_slime");
            int spawned = battle.SplitSpawnedTotal;
            report.Expect(mediums == 2 && mediumsEnabled == 2 && smalls == 4 && minis == 8 && spawned == 14,
                "[P07] slime_split 链：1 大 → 2 中 → 4 小 → 8 迷你（共分裂 14 名，全部继承 owner）",
                $"med={mediums} smalls={smalls} minis={minis} spawned={spawned} enabled={mediumsEnabled}");

            // 迷你不再分裂；重复击杀不二次分裂
            int before = battle.SplitSpawnedTotal;
            int firstMini = FindFirstAlive(battle, 1, "mini_slime");
            battle.DebugKill(firstMini);
            battle.DebugKill(firstMini);
            int after = battle.SplitSpawnedTotal;
            report.Expect(after == before && CountAlive(battle, 1, "mini_slime") == 7,
                "[P07] slime_split 幂等：迷你死亡不分裂、重复击杀不二次分裂",
                $"spawnedBefore={before} after={after} minis={CountAlive(battle, 1, "mini_slime")}");

            // 只剩迷你：不算被清场，且对玩家本体伤害 = 0
            bool miniOnlyOk = battle.AliveEntities(1) == 7 && battle.LivePop(1) == 0
                && Math.Abs(battle.SurvivorBaseDamage(1)) < 1e-9;
            report.Expect(miniOnlyOk,
                "[P07] 仅剩迷你史莱姆：仍算有活实体（不清场），但 pop=0 → 对玩家本体 0 伤害",
                $"alive={battle.AliveEntities(1)} pop={battle.LivePop(1)} dmg={battle.SurvivorBaseDamage(1):0.###}");

            // 1x 逐帧 vs Skip Battle / Run：同一 seed 两场，结果与分裂总数完全一致
            var simA = new BattleSim(units, rules, arena, cfg, 7412, null, statuses);
            var simB = new BattleSim(units, rules, arena, cfg, 7412, null, statuses);
            simA.SetBaseHp(level.PlayerBaseHp, level.EnemyBaseHp);
            simB.SetBaseHp(level.PlayerBaseHp, level.EnemyBaseHp);
            for (int i = 0; i < 4; i++) simA.AddUnit(0, "alliance_royal_knight", 1, p0.X, p0.Y);
            for (int i = 0; i < 4; i++) simB.AddUnit(0, "alliance_royal_knight", 1, p0.X, p0.Y);
            for (int i = 0; i < 3; i++)
            {
                simA.AddUnit(1, i % 2 == 0 ? "large_slime" : "medium_slime", 1, e0.X + i * 0.6, e0.Y,
                    "", 0, null, 0.0, 0, "", "slime_core", 0, true, 0);
                simB.AddUnit(1, i % 2 == 0 ? "large_slime" : "medium_slime", 1, e0.X + i * 0.6, e0.Y,
                    "", 0, null, 0.0, 0, "", "slime_core", 0, true, 0);
            }
            simA.BeginFormation(0.0);
            simB.BeginFormation(0.0);
            int guard = 0;
            while (!simA.Finished && guard++ < 20000) simA.Step(BattleSim.Dt);
            simB.Run(61.0);
            bool sameOutcome = simA.Outcome == simB.Outcome
                && simA.AliveEntities(0) == simB.AliveEntities(0)
                && simA.AliveEntities(1) == simB.AliveEntities(1)
                && simA.SplitSpawnedTotal == simB.SplitSpawnedTotal
                && simA.Kills.Count == simB.Kills.Count;
            report.Expect(sameOutcome,
                "[P07] 1x 逐帧 == 跳过战斗（Run）：同一 seed 结局 / 存活实体 / 分裂总数 / 击杀数一致",
                $"A[{simA.Outcome} a{simA.AliveEntities(0)}/e{simA.AliveEntities(1)} split{simA.SplitSpawnedTotal} k{simA.Kills.Count}] " +
                $"B[{simB.Outcome} a{simB.AliveEntities(0)}/e{simB.AliveEntities(1)} split{simB.SplitSpawnedTotal} k{simB.Kills.Count}]");
        }

        private static int CountAlive(BattleSim battle, int side, string defId)
        {
            int n = 0;
            foreach (BattleUnit u in battle.Bodies)
            {
                if (u.Side != side || !u.Alive || u.Def == null) continue;
                if (string.Equals(u.Def.Id, defId, StringComparison.Ordinal)) n += 1;
            }
            return n;
        }

        private static int CountAliveSplitEnabled(BattleSim battle, int side, string defId, string owner)
        {
            int n = 0;
            foreach (BattleUnit u in battle.Bodies)
            {
                if (u.Side != side || !u.Alive || u.Def == null) continue;
                if (!string.Equals(u.Def.Id, defId, StringComparison.Ordinal)) continue;
                if (u.SplitEnabled && string.Equals(u.OwnerCore ?? "", owner, StringComparison.Ordinal)) n += 1;
            }
            return n;
        }

        private static int FindFirstAlive(BattleSim battle, int side, string defId)
        {
            foreach (BattleUnit u in battle.Bodies)
            {
                if (u.Side != side || !u.Alive || u.Def == null) continue;
                if (string.Equals(u.Def.Id, defId, StringComparison.Ordinal)) return u.Id;
            }
            return -1;
        }

        // =============================================================
        // 8. slime_card：大型史莱姆执行军事计划时塞 2 张 status_slime（1 CP / 抽 1 / 废除）
        // =============================================================
        private static void SlimeCardCheck(CheckReport report, EnemyCatalog enemies, StatusCatalog statuses, PlanningConfig cfg)
        {
            EnemyWavePlan attackPlan = null;
            for (int seed = 1; seed <= 120 && attackPlan == null; seed++)
            {
                EnemyRun run = NewRun(enemies, statuses, 7420 + seed, "large_slime_core");
                run.RollIntents();
                if (!HasUnitSpawns(run.At(0))) continue;
                attackPlan = run.BuildBattlePlan();
            }
            int slimes = 0;
            if (attackPlan != null)
            {
                for (int i = 0; i < attackPlan.InjectCards.Count; i++)
                    if (attackPlan.InjectCards[i].CardId == "status_slime") slimes += attackPlan.InjectCards[i].Count;
            }
            report.Expect(attackPlan != null && slimes == 2 && attackPlan.SlimeCardsInjected == 2,
                "[P08] slime_card：大型史莱姆出兵回合向弃牌堆塞 2 张 status_slime",
                $"injected={slimes} counter={(attackPlan != null ? attackPlan.SlimeCardsInjected : -1)}");

            // 仅固守回合不塞牌：大型史莱姆剧本第 2 轮 = large_wall（仅立塔）
            EnemyRun fortRun = NewRun(enemies, statuses, 7431, "large_slime_core");
            fortRun.RollIntents();                 // 第 1 轮：large_slam
            fortRun.BuildBattlePlan();
            fortRun.RollIntents();                 // 第 2 轮：large_wall
            EnemyWavePlan fp = fortRun.BuildBattlePlan();
            int fortInjected = 0;
            for (int i = 0; i < fp.InjectCards.Count; i++)
                if (fp.InjectCards[i].CardId == "status_slime") fortInjected += fp.InjectCards[i].Count;
            report.Expect(fortInjected == 0 && fp.Towers.Count > 0,
                "[P08] slime_card：仅立塔的固守回合不塞黏液（不是每个回合都塞）",
                $"injected={fortInjected} towers={fp.Towers.Count} intent={fortRun.At(0).Intent?.IntentId}");

            // status_slime 合同：1 CP / 抽 1 / 废除
            CardDef card;
            bool hasCard = cfg.Cards.TryGetValue("status_slime", out card) && card != null;
            bool costOk = hasCard && card.CostCp == 1;
            bool exhaustOk = hasCard && card.Exhaust;
            int drawOps = 0;
            if (hasCard)
            {
                for (int i = 0; i < card.Ops.Count; i++)
                    if (card.Ops[i].Op == CardEffectOps.DrawCards && card.Ops[i].StacksOrValue == 1) drawOps += 1;
            }
            report.Expect(costOk && exhaustOk && drawOps == 1,
                "[P08] status_slime 合同：1 CP + 抽 1 张 + 废除（绝不丢 Draw 1）",
                $"cost={(hasCard ? card.CostCp : -1)} exhaust={exhaustOk} draw1Ops={drawOps}");
        }

        // =============================================================
        // 9. summon_minions：总数封顶 5（E03 叛军占 1 槽 → 最多再召 3）；击杀 Boss 全溃散
        // =============================================================
        private static void SummonMinionsCheck(CheckReport report, EnemyCatalog enemies, StatusCatalog statuses)
        {
            EnemyRun run = NewRun(enemies, statuses, 7441, "bandit_ringleader", "alliance_rebel");
            int startBodies = run.Bodies.Count;
            run.RollIntents();                     // 第 1 轮
            int s1 = run.ResolveRoundEnd();        // round 1 < start 2 → 0
            run.RollIntents();                     // 第 2 轮
            int s2 = run.ResolveRoundEnd();        // 1
            int newIntentNull = 0;
            for (int i = startBodies; i < run.Bodies.Count; i++)
                if (run.Bodies[i].Intent == null) newIntentNull += 1;
            run.RollIntents();
            int s3 = run.ResolveRoundEnd();        // 第 3 轮：非节拍 → 0
            run.RollIntents();
            int s4 = run.ResolveRoundEnd();        // 第 4 轮：1
            run.RollIntents();
            int s5 = run.ResolveRoundEnd();        // 第 5 轮：1
            run.RollIntents();
            int s6 = run.ResolveRoundEnd();        // 第 6 轮：第 3 次召唤 → 满 5
            run.RollIntents();
            int s7 = run.ResolveRoundEnd();        // 第 7 轮：非节拍 → 0
            run.RollIntents();
            int s8 = run.ResolveRoundEnd();        // 第 8 轮：满 5 → 0（封顶）
            int total = s1 + s2 + s3 + s4 + s5 + s6 + s7 + s8;
            report.Expect(s1 == 0 && s2 == 1 && s3 == 0 && s4 == 1 && s5 == 0 && s6 == 1
                && s7 == 0 && s8 == 0 && total == 3 && run.Bodies.Count == 5,
                "[P09] summon_minions：E03 第 2/4/6 轮各召 1（每 2 轮 1 名），叛军占 1 槽 → 最多 3 名爪牙、总数封顶 5",
                $"summons=[{s1},{s2},{s3},{s4},{s5},{s6},{s7},{s8}] total={total} bodies={run.Bodies.Count}");
            report.Expect(newIntentNull >= 1,
                "[P09] summon_minions：新召爪牙当轮不出手（Intent=null），下一轮正常组装",
                $"nullIntents={newIntentNull}");

            // 击杀 Boss → 剩余全部爪牙（含联盟叛军）立即溃散
            DamageAllocation d = run.BeginAllocation(2000);
            bool draftOk = d != null;
            if (draftOk) d.FillAll();
            AllocationResult res = run.ConfirmAllocation();
            bool routedOk = res.Ok && res.RoutedMinions == 4 && run.AllDead;
            report.Expect(routedOk,
                "[P09] summon_minions：击杀 Boss 立即击溃其余全部爪牙（含叛军）→ 遭遇直接胜利",
                $"ok={res.Ok} routed={res.RoutedMinions} dead={run.AllDead} killed={res.KilledCount}");

            // 最小 E03（Boss + 叛军 2 体）：击杀 Boss 应连带叛军
            EnemyRun e03 = NewRun(enemies, statuses, 7442, "bandit_ringleader", "alliance_rebel");
            DamageAllocation d2 = e03.BeginAllocation(2000);
            if (d2 != null) d2.FillAll();
            AllocationResult res2 = e03.ConfirmAllocation();
            report.Expect(res2.Ok && res2.RoutedMinions == 1 && e03.AllDead
                && !e03.Bodies[1].Alive && e03.Bodies.Count == 2,
                "[P09] summon_minions：E03 开局 2 本体，击杀 Boss 连联盟叛军一并溃散（不新增本体）",
                $"routed={res2.RoutedMinions} dead={e03.AllDead} bodies={e03.Bodies.Count}");
        }

        // =============================================================
        // 10. bloodlust：策略牌（仅正式类目 strategy）每张 +2 临时士气，仅本轮；其它动作 0
        // =============================================================
        private static void BloodlustCheck(CheckReport report, EnemyCatalog enemies, StatusCatalog statuses,
            PlanningConfig cfg, UnitCatalog units, IDictionary<string, object> shellDict,
            IDictionary<string, object> layoutDict)
        {
            // 真实棋盘：策略牌触发 1 次；建筑牌 / 交换 / 黏液牌都不触发
            BoardSession board = BoardSession.Create(cfg, units, shellDict, layoutDict, 7451, new List<string>());
            board.BeginPlanning();
            var probe = new SinkProbe();
            board.Sink = probe;

            int a2 = Grid9Topology.TileOf("A2");
            int a1 = Grid9Topology.TileOf("A1");
            int a3 = Grid9Topology.TileOf("A3");
            // 建筑牌 1：兵营（普通牌，不触发策略）
            var barInst = board.Match.NewInstance("build_barracks", 1, false, false);
            board.Match.AddToHand(barInst);
            int bar = board.PlaceBuild(barInst.Token, a2);
            // 建筑牌 2：农场（不触发策略）
            var farmInst = board.Match.NewInstance("build_farm", 1, false, false);
            board.Match.AddToHand(farmInst);
            int farm = board.PlaceBuild(farmInst.Token, a1);
            int afterBlueprints = probe.Strategies;
            // 建筑移动（不触发策略）
            BuildingOpResult moved = board.ExecuteBuildingOp(a1, a3);
            int afterSwap = probe.Strategies;
            // 首张策略牌：训练（落在兵营 recruit 格上）
            var stratInst = board.Match.NewInstance("attack_infantry", 1, false, false);
            board.Match.AddToHand(stratInst);
            int produced = board.PlayActivate(stratInst.Token, a2, new List<PlannedSquad>());
            int afterStrategy = probe.Strategies;
            // 状态牌 status_slime（通用牌 / 状态牌，绝不算策略牌）
            var slimeInst = board.Match.NewInstance("status_slime", 1, false, false);
            board.Match.AddToHand(slimeInst);
            bool slimePlayed = board.PlayTactic(slimeInst.Token);
            int afterSlime = probe.Strategies;

            report.Expect(afterBlueprints == 0 && afterSwap == 0,
                "[P10] bloodlust 反向：建筑牌建造 / 建筑移动不触发「策略牌」事件",
                $"builds={afterBlueprints} move={afterSwap} bar={bar} farm={farm} moved={moved.Ok}/{moved.Op}");
            report.Expect(produced > 0 && afterStrategy == 1,
                "[P10] bloodlust：打出 1 张正式策略牌（训练）→ 事件恰好触发 1 次",
                $"produced={produced} strategies={afterStrategy}");
            report.Expect(afterSlime == 1,
                "[P10] bloodlust 反向：status_slime 状态牌不触发策略事件",
                $"strategies={afterSlime} slimePlayed={slimePlayed}");

            // 敌人侧：每触发 1 次给本核心 +2 临时士气，本轮出兵吃到，回合结束清零
            EnemyRun run = NewRun(enemies, statuses, 7452, "gnoll_chieftain");
            EnemyBodyState chief = run.At(0);
            string id = chief.Id;
            run.RollIntents();                     // 第 1 轮：chief_rage（无出兵载荷）
            run.RollIntents();                     // 第 2 轮：chief_smash（有出兵载荷）
            int before = chief.BloodlustThisRound;
            run.OnPlayerStrategyPlayed();
            int after1 = chief.BloodlustThisRound;
            EnemyWavePlan p1 = run.BuildBattlePlan();
            int temp1 = FirstSquadTempBonus(p1, id);
            run.EndRoundStatuses();
            int cleared = chief.BloodlustThisRound;
            run.RollIntents();                     // 第 3 轮：chief_warcry（无出兵载荷）
            run.RollIntents();                     // 第 4 轮：cycle[0] chief_smash（有出兵载荷）
            EnemyWavePlan p2 = run.BuildBattlePlan();
            int temp2 = FirstSquadTempBonus(p2, id);
            report.Expect(before == 0 && after1 == 2 && temp1 == 2 && cleared == 0 && temp2 == 0,
                "[P10] bloodlust：每张策略牌 +2 临时力量（显示士气），本轮出兵 +2 攻，回合结束清零",
                $"before={before} after={after1} temp1={temp1} cleared={cleared} temp2={temp2}");

            // 非策略一次都不调用 → 0
            int zero = run.OnPlayerStrategyPlayed();
            report.Expect(zero >= 0 && chief.BloodlustThisRound == 2,
                "[P10] bloodlust 计数口径：再次触发仍按 +2/张 累计",
                $"hit={zero} lust={chief.BloodlustThisRound}");
        }

        private sealed class SinkProbe : ICardEffectSink
        {
            public int Strategies;
            public void OnPlayerHpLost(int amount) { }
            public void OnSelfStatus(string statusId, int stacks) { }
            public void OnEnemyStatus(string statusId, int stacks) { }
            public void OnStrategyPlayed() { Strategies += 1; }
        }

        // =============================================================
        // 11. 第一章 17 场遭遇名册接线 + top-to-bottom 顺序完整性
        // =============================================================
        private static void RosterCheck(CheckReport report, EnemyCatalog enemies, UnitCatalog units,
            LevelSet levels, IDictionary<string, object> levelsDict)
        {
            var spec = new (string code, string tier, string levelId, string[] enemyIds)[]
            {
                ("W01", "weak", "level_t1_01_gnoll_sentry", new[] { "gnoll_sentry" }),
                ("W02", "weak", "level_t1_03_gnoll_plunderer", new[] { "gnoll_plunderer" }),
                ("W03", "weak", "level_c1_w03_slime_pair", new[] { "slime_small_left", "slime_small_right" }),
                ("W04", "weak", "level_c1_w04_robber", new[] { "bandit_robber" }),
                ("W05", "weak", "level_c1_w05_gray_mage", new[] { "gray_mage" }),
                ("S01", "strong", "level_c1_s01_outlaws", new[] { "bandit_brigand", "bandit_robber" }),
                ("S02", "strong", "level_c1_s02_warband", new[] { "gnoll_sentry", "gnoll_drummer", "gnoll_vanguard" }),
                ("S03", "strong", "level_c1_s03_slime_pack", new[] { "slime_small_left", "slime_small_right", "slime_medium" }),
                ("S04", "strong", "level_c1_s04_traitor_rebels", new[] { "bandit_robber", "alliance_rebel" }),
                ("S05", "strong", "level_c1_s05_blood_hunt", new[] { "gnoll_plunderer", "gnoll_shaman" }),
                ("S06", "strong", "level_c1_s06_gray_legion", new[] { "alliance_rebel", "gray_mage" }),
                ("S07", "strong", "level_c1_s07_gnoll_raid", new[] { "gnoll_vanguard", "gnoll_plunderer" }),
                ("E01", "elite", "level_t1_04_gnoll_chieftain", new[] { "gnoll_chieftain" }),
                ("E02", "elite", "level_c1_e02_slime_nest", new[] { "slime_medium_water", "slime_medium_rock", "slime_large_leaf" }),
                ("E03", "elite", "level_c1_e03_bandit_camp", new[] { "bandit_ringleader", "alliance_rebel" }),
                ("B01", "boss", "level_t1_05_black_iron_lord", new[] { "black_iron_lord" }),
                ("B02", "boss", "level_c1_b02_slime_king", new[] { "slime_king", "slime_medium", "large_slime_core" }),
            };

            var problems = new List<string>();
            int matched = 0;
            for (int i = 0; i < spec.Length; i++)
            {
                var row = spec[i];
                IDictionary<string, object> raw = FindLevelRow(levelsDict, row.levelId);
                if (raw == null) { problems.Add($"{row.code}: 缺关卡行 {row.levelId}"); continue; }
                string code = JVal.Str(raw, "encounter_code", "");
                string tier = JVal.Str(raw, "encounter_tier", "");
                if (code != row.code) problems.Add($"{row.code}: encounter_code={code}");
                if (tier != row.tier) problems.Add($"{row.code}: tier={tier}≠{row.tier}");
                var enemyRows = JVal.List(raw, "enemies");
                if (enemyRows == null || enemyRows.Count != row.enemyIds.Length)
                {
                    problems.Add($"{row.code}: enemies 数={enemyRows?.Count ?? 0}≠{row.enemyIds.Length}");
                    continue;
                }
                bool orderOk = true;
                for (int k = 0; k < row.enemyIds.Length; k++)
                {
                    var er = JVal.AsDict(enemyRows[k]);
                    string eid = JVal.Str(er, "id", "");
                    if (eid != row.enemyIds[k])
                    {
                        orderOk = false;
                        problems.Add($"{row.code}: 第{k + 1}位={eid}≠{row.enemyIds[k]}");
                    }
                }
                // 走真实解析层：LevelDef + EnemyRun 顺序必须与数据一致
                LevelDef lv = levels.Get(row.levelId);
                if (lv == null) { problems.Add($"{row.code}: LevelSet 缺 {row.levelId}"); continue; }
                EnemyRun erun = new EnemyRun(enemies, lv.Enemies, 7500 + i, null);
                if (erun.Bodies.Count != row.enemyIds.Length)
                {
                    problems.Add($"{row.code}: EnemyRun 本体数={erun.Bodies.Count}");
                }
                else
                {
                    for (int k = 0; k < row.enemyIds.Length; k++)
                    {
                        EnemyBodyState body = erun.Bodies[k];
                        if (body == null || body.Id != row.enemyIds[k])
                            problems.Add($"{row.code}: EnemyRun[{k}]={body?.Id}");
                        if (body != null && body.MaxHp <= 0) problems.Add($"{row.code}: {body.Id} HP=0");
                    }
                }
                if (orderOk) matched += 1;
            }
            report.Expect(problems.Count == 0 && matched == 17,
                "[P11] 第一章 17 场遭遇名册：W5 / S7 / E3 / B2 全部接线，右侧从上到下顺序与规格逐一相符",
                problems.Count == 0 ? "17/17" : string.Join(" | ", problems.GetRange(0, Math.Min(problems.Count, 6))));

            // 所有 spawn 单位 / 分裂子体 / 意图引用都必须存在
            var refProblems = new List<string>();
            int enemyDefs = 0, intents = 0;
            for (int i = 0; i < enemies.All.Count; i++)
            {
                EnemyBodyDef def = enemies.All[i];
                enemyDefs += 1;
                for (int p = 0; p < def.Passives.Count; p++)
                {
                    bool known = false;
                    for (int k = 0; k < EnemyPassives.All.Length; k++)
                        if (EnemyPassives.All[k] == def.Passives[p]) { known = true; break; }
                    if (!known) refProblems.Add($"{def.Id}: 未知被动 {def.Passives[p]}");
                }
                for (int ii = 0; ii < def.IntentPool.Count; ii++)
                {
                    EnemyIntentDef it = def.IntentPool[ii];
                    intents += 1;
                    for (int s = 0; s < it.SpawnUnits.Count; s++)
                    {
                        UnitDef u = units.Get(it.SpawnUnits[s].UnitId);
                        if (u == null || !u.Enabled) refProblems.Add($"{def.Id}/{it.Id}: 兵种 {it.SpawnUnits[s].UnitId} 缺失或禁用");
                    }
                    for (int s = 0; s < it.SpawnTowers.Count; s++)
                    {
                        UnitDef u = units.Get(it.SpawnTowers[s].UnitId);
                        if (u == null || !u.Enabled) refProblems.Add($"{def.Id}/{it.Id}: 塔 {it.SpawnTowers[s].UnitId} 缺失或禁用");
                    }
                }
            }
            for (int i = 0; i < units.All.Count; i++)
            {
                UnitDef u = units.All[i];
                if (!u.Enabled || !u.CanSplit) continue;
                UnitDef child = units.Get(u.SplitUnitId);
                if (child == null || !child.Enabled) refProblems.Add($"split: {u.Id} → 未知子体 {u.SplitUnitId}");
            }
            report.Expect(refProblems.Count == 0,
                $"[P11] 敌人定义引用完整性：{enemyDefs} 个本体 / {intents} 条意图，单位/塔/分裂子体/被动 id 全部可解析",
                refProblems.Count == 0 ? "ok" : string.Join(" | ", refProblems.GetRange(0, Math.Min(refProblems.Count, 6))));
        }

        // =============================================================
        // 12. 被动参数缺省值 = 规格基线（可调参数集中在 enemies.json › passive_params）
        // =============================================================
        private static void PassiveParamsCheck(CheckReport report, EnemyCatalog enemies)
        {
            bool ok = Math.Abs(enemies.AlertDamageMult - 0.5) < 1e-9
                && enemies.FeedOnWarBonusPerKill == 1
                && enemies.WarDrumAttackBonus == 2
                && enemies.RobberyGoldCap == 10
                && enemies.RecklessCpPenalty == 1 && enemies.RecklessStarBonus == 1 && enemies.RecklessStarCap == 3
                && enemies.RegularArmyTwoStarRound == 3 && enemies.RegularArmyThreeStarRound == 5
                && enemies.SlimeCardCount == 2
                && enemies.SummonMaxCores == 5 && enemies.SummonEveryRounds == 2
                && enemies.SummonStartRound == 2 && enemies.SummonCount == 1
                && enemies.BloodlustStrengthPerStrategy == 2;
            report.Expect(ok,
                "[P12] 第一章被动参数 = 规格基线（alert 0.5 / robbery 10 / reckless -1CP,+1★≤3 / regular 3→2★,5→3★ / summon 上限5）",
                $"alert={enemies.AlertDamageMult} robbery={enemies.RobberyGoldCap} rr={enemies.RecklessCpPenalty}/{enemies.RecklessStarBonus}/{enemies.RecklessStarCap} " +
                $"reg={enemies.RegularArmyTwoStarRound}/{enemies.RegularArmyThreeStarRound} sum={enemies.SummonMaxCores}/{enemies.SummonEveryRounds}/{enemies.SummonStartRound} bl={enemies.BloodlustStrengthPerStrategy}");
        }
    }
}
