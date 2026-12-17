using System;
using System.Collections.Generic;
using Vec2 = System.Numerics.Vector2;

namespace WarIsland.Model
{
    /// <summary>
    /// RESULT_01 专项自检：有效战果 = 真实幸存人口全量（取消 48 点固定截断）。
    ///
    /// 纪律：
    ///   · 全部调用生产代码（BattleSim / RoundResolver.Settle / DamageAllocation /
    ///     EnemyRun / CampaignSession），不在这里重推结算或分伤公式；
    ///   · 期望值全部是独立已知字面量（由 units.json 现行 pop_weight 推出），
    ///     不把生产输出回填成期望；重新引入 48 截断时 R02~R14 必红；
    ///   · 测试夹具只用内存合成存活单位 / 目标 HP / 分配输入，不改正式配置。
    /// </summary>
    public static class Result01Checks
    {
        public static CheckReport Run(
            IDictionary<string, object> unitsDict,
            IDictionary<string, object> combatDict,
            IDictionary<string, object> planningDict,
            IDictionary<string, object> levelsDict,
            IDictionary<string, object> shellDict,
            IDictionary<string, object> layoutDict,
            IDictionary<string, object> encounterDict,
            IDictionary<string, object> enemiesDict,
            IDictionary<string, object> statusDict,
            IDictionary<string, object> tuningDict,
            string levelId)
        {
            var report = new CheckReport();
            var notes = new List<string>();
            var rules = CombatRules.FromDict(combatDict);
            UnitCatalog units = UnitCatalog.FromDict(unitsDict, rules, notes);
            PlanningConfig planning = PlanningConfig.FromDict(planningDict, units, notes);
            StatusCatalog statuses = StatusCatalog.FromDict(statusDict, notes);
            EnemyCatalog catalog = EnemyCatalog.FromDict(enemiesDict, notes);
            LevelSet levels = LevelSet.FromDict(levelsDict, units, notes);
            BattleTuning tuning = BattleTuning.FromDict(tuningDict);
            IDictionary<string, object> levelDict = FindLevelDict(levelsDict, levelId);
            LevelDef level = levels.Get(levelId);
            if (levelDict == null || level == null)
            {
                report.Expect(false, "[RESULT_01] 找到关卡 " + levelId);
                return report;
            }
            BattleArena arena = BattleArena.FromDict(levelDict, shellDict, layoutDict, encounterDict, units, tuningDict);
            if (arena == null)
            {
                report.Expect(false, "[RESULT_01] 构造战场几何 " + levelId);
                return report;
            }

            int seed = 20261216;
            RunPopulationCases(report, units, rules, arena, planning, tuning, statuses, level, seed);
            RunAllocationCases(report, catalog, statuses, units, rules, arena, planning, tuning, seed);
            RunCampaignSessionCases(report, units, rules, planning, arena, tuningDict, statuses, catalog,
                seed, tuning);
            return report;
        }

        // =====================================================================
        // R01~R09：RoundResolver.Settle / BattleSim 人口口径
        // =====================================================================
        private static void RunPopulationCases(CheckReport report, UnitCatalog units, CombatRules rules,
            BattleArena arena, PlanningConfig planning, BattleTuning tuning, StatusCatalog statuses,
            LevelDef level, int seed)
        {
            // ---- R01：0 人口，仅塔幸存 ----
            var towerBattle = NewBattle(units, rules, arena, planning, tuning, statuses, seed + 1);
            bool towerAdded = AddBatch(towerBattle, arena, 0, "watchtower_bolt", 1, 1);
            towerBattle.BeginFormation(0.0);
            int towerLive = towerBattle.LivePop(0);
            int towerDamage = (int)Math.Round(towerBattle.SurvivorBaseDamage(0));
            RoundResult towerSettle = RoundResolver.Settle(0, "RESULT_01", towerBattle, tuning,
                1000.0, 1000.0, true);
            bool towerOk = towerAdded && towerLive == 0 && towerDamage == 0
                && towerBattle.AliveTowers(0) == 1 && towerBattle.Survivors(0).Count == 1
                && towerSettle.DamagePool == 0 && towerSettle.PlayerBaseDamage == 0.0
                && towerSettle.PlayerBaseDamageApplied == 0.0 && towerSettle.EnemyBaseDamageApplied == 0.0
                && Math.Abs(towerSettle.PlayerBaseHpAfter - 1000.0) < 1e-9
                && Math.Abs(towerSettle.EnemyBaseHpAfter - 1000.0) < 1e-9
                && !towerSettle.Draw && !towerSettle.TieDiffUsed;
            report.Expect(towerOk, "[R01] 0 人口仅塔幸存：胜负规则保持，战果池 0 / 双方 0 扣血",
                $"live={towerLive} raw={towerDamage} pool={towerSettle.DamagePool} " +
                $"hp={towerSettle.PlayerBaseHpAfter:0.#}/{towerSettle.EnemyBaseHpAfter:0.#} towers={towerBattle.AliveTowers(0)}");

            // ---- R02~R06：47 / 48 / 49 / 80 / 120 人口全量结算 ----
            // 3★ 弓手 pop_weight = 4、1★ 弓手 = 1（units.json 现行真值）→ 任意人口可精确拼出。
            int[] pops = { 47, 48, 49, 80, 120 };
            string[] tags = { "R02", "R03", "R04", "R05", "R06" };
            for (int i = 0; i < pops.Length; i++)
            {
                int pop = pops[i];
                bool spawned;
                RoundResult rr = SettlePool(units, rules, arena, planning, tuning, statuses,
                    seed + 10 + pop, pop, out spawned);
                bool ok = spawned
                    && rr.DamagePool == pop
                    && Math.Abs(rr.PlayerBaseDamage - pop) < 1e-9
                    && Math.Abs(rr.PlayerBaseDamageApplied - pop) < 1e-9
                    && rr.EnemyBaseDamageApplied <= 1e-9
                    && Math.Abs(rr.EnemyBaseHpAfter - (1000.0 - pop)) < 1e-9
                    && Math.Abs(rr.PlayerBaseHpAfter - 1000.0) < 1e-9;
                report.Expect(ok, $"[{tags[i]}] {pop} 人口正式结算：有效战果池 = {pop}（无 48 截断）",
                    $"pool={rr.DamagePool} raw={rr.PlayerBaseDamage:0.#} applied={rr.PlayerBaseDamageApplied:0.#} " +
                    $"enemy_hp_after={rr.EnemyBaseHpAfter:0.#}");
            }

            // ---- R07：敌方获胜 >48 人口，玩家承受完整真实伤害 ----
            var enemyBattle = NewBattle(units, rules, arena, planning, tuning, statuses, seed + 107);
            bool enemySpawned = AddBatch(enemyBattle, arena, 1, "bandit_marauder", 3, 13)
                && AddBatch(enemyBattle, arena, 1, "bandit_scout", 1, 2); // 13×6 + 2×1 = 80
            enemyBattle.BeginFormation(0.0);
            int enemyLive = enemyBattle.LivePop(1);
            RoundResult enemyWin = RoundResolver.Settle(0, "RESULT_01", enemyBattle, tuning,
                200.0, 100.0, false);
            bool enemyOk = enemySpawned && enemyLive == 80 && enemyBattle.LivePop(0) == 0
                && Math.Abs(enemyWin.EnemyBaseDamage - 80.0) < 1e-9
                && Math.Abs(enemyWin.EnemyBaseDamageApplied - 80.0) < 1e-9
                && Math.Abs(enemyWin.PlayerBaseHpAfter - 120.0) < 1e-9
                && enemyWin.PlayerBaseDamageApplied <= 1e-9
                && enemyWin.DamagePool == 0 && enemyWin.Winner == "enemy";
            report.Expect(enemyOk, "[R07] 敌方获胜 80 人口：玩家本体完整承受 80 点伤害（200→120）",
                $"live={enemyLive} raw={enemyWin.EnemyBaseDamage:0.#} applied={enemyWin.EnemyBaseDamageApplied:0.#} " +
                $"player_hp={enemyWin.PlayerBaseHpAfter:0.#} winner={enemyWin.Winner}");

            // ---- R08：混合兵种 / 混合权重 / 死亡单位 / 存活塔并存 ----
            var mixBattle = NewBattle(units, rules, arena, planning, tuning, statuses, seed + 108);
            Vec2 o = arena.TileSpawnWorld(0);
            bool mixSpawned =
                AddBatch(mixBattle, arena, 0, "alliance_footman", 1, 1) &&        // 2
                AddBatch(mixBattle, arena, 0, "alliance_crossbowman", 2, 1) &&   // 3
                AddBatch(mixBattle, arena, 0, "alliance_royal_knight", 2, 1) &&   // 6
                AddBatch(mixBattle, arena, 0, "alliance_archer", 3, 1) &&         // 4
                AddBatch(mixBattle, arena, 0, "alliance_cavalry", 1, 1) &&        // 2
                AddBatch(mixBattle, arena, 0, "alliance_royal_knight", 2, 8) &&   // 48
                AddBatch(mixBattle, arena, 0, "watchtower_bolt", 1, 2);           // 0
            int deadFoot = mixBattle.AddUnit(0, "alliance_footman", 1, o.X + 20.0, o.Y + 2.0);       // 2（死）
            int deadKnight = mixBattle.AddUnit(0, "alliance_royal_knight", 3, o.X + 22.0, o.Y + 2.0); // 8（死）
            mixBattle.DebugSetHp(deadFoot, 0.0);
            mixBattle.DebugSetHp(deadKnight, 0.0);
            mixBattle.BeginFormation(0.0);
            int mixLive = mixBattle.LivePop(0);
            int mixRaw = (int)Math.Round(mixBattle.SurvivorBaseDamage(0));
            RoundResult mixSettle = RoundResolver.Settle(0, "RESULT_01", mixBattle, tuning,
                1000.0, 1000.0, false);
            bool mixOk = mixSpawned && deadFoot >= 0 && deadKnight >= 0
                && mixLive == 65 && mixRaw == 65 && mixSettle.DamagePool == 65
                && Math.Abs(mixSettle.PlayerBaseDamageApplied - 65.0) < 1e-9
                && mixBattle.AliveTowers(0) == 2 && mixBattle.Survivors(0).Count == 15;
            report.Expect(mixOk, "[R08] 混合兵种/权重 + 死亡单位 + 存活塔：只累计有效幸存人口 = 65",
                $"live={mixLive} raw={mixRaw} pool={mixSettle.DamagePool} " +
                $"survivors={mixBattle.Survivors(0).Count} towers={mixBattle.AliveTowers(0)}");

            // ---- R09：平局双方不产生战果 ----
            Vec2 e0 = arena.LaneToWorld(level.Battlefield.DeployEnemy, 0.0);
            var drawBattle = new BattleSim(units, rules, arena, planning, seed + 109, tuning, statuses);
            drawBattle.SetBaseHp(level.PlayerBaseHp, level.EnemyBaseHp);
            drawBattle.AddUnit(0, "alliance_royal_knight", 1, o.X, o.Y);
            drawBattle.AddUnit(1, "alliance_royal_knight", 1, e0.X, e0.Y);
            drawBattle.BeginFormation(0.0);
            drawBattle.Run(61.0);
            RoundResult drawSettle = RoundResolver.Settle(0, "RESULT_01", drawBattle, tuning,
                level.PlayerBaseHp, level.EnemyBaseHp, true);
            bool drawOk = drawBattle.Draw && drawSettle.Draw
                && drawBattle.AliveEntities(0) > 0 && drawBattle.AliveEntities(1) > 0
                && drawSettle.DamagePool == 0
                && drawSettle.PlayerBaseDamageApplied <= 1e-9
                && drawSettle.EnemyBaseDamageApplied <= 1e-9
                && Math.Abs(drawSettle.PlayerBaseHpAfter - level.PlayerBaseHp) < 1e-9
                && Math.Abs(drawSettle.EnemyBaseHpAfter - level.EnemyBaseHp) < 1e-9;
            report.Expect(drawOk, "[R09] 僵持平局：双方不产生战果（0 池 / 0 伤害 / 血量不变）",
                $"draw={drawBattle.Draw} pool={drawSettle.DamagePool} " +
                $"hp={drawSettle.PlayerBaseHpAfter:0.#}/{drawSettle.EnemyBaseHpAfter:0.#}");
        }

        // =====================================================================
        // R10~R12：DamageAllocation / EnemyRun 分伤提交与非法输入契约
        // =====================================================================
        private static void RunAllocationCases(CheckReport report, EnemyCatalog catalog, StatusCatalog statuses,
            UnitCatalog units, CombatRules rules, BattleArena arena, PlanningConfig planning,
            BattleTuning tuning, int seed)
        {
            bool spawned;
            RoundResult rr80 = SettlePool(units, rules, arena, planning, tuning, statuses, seed + 200, 80,
                out spawned);
            int pool = rr80.DamagePool;
            report.Expect(spawned && pool == 80, "[R10] 分配夹具前置：80 人口结算池 = 80", $"pool={pool}");

            // ---- R10：80 点战果分给多个目标 30+25+25 ----
            EnemyRun run10 = NewRun(catalog, statuses, seed + 201, 3);
            for (int i = 0; i < run10.Bodies.Count; i++) SetBody(run10.Bodies[i], 100, 100, 0);
            DamageAllocation d10 = run10.BeginAllocation(pool);
            bool set10 = d10 != null && d10.TrySet(0, 30) && d10.TrySet(1, 25) && d10.TrySet(2, 25);
            bool sum10 = d10 != null && d10.Allocated == 80 && d10.Remaining == 0
                && d10.Validate(out string why10) && why10 == "ok" && d10.CanConfirm;
            AllocationResult res10 = d10 != null ? run10.ConfirmAllocation() : null;
            bool hits10 = res10 != null && res10.Ok && res10.TotalApplied == 80 && res10.KilledCount == 0
                && res10.Hits.Count == 3
                && HitIs(res10.Hits[0], 0, 30, 0, 30, 100, 70, false)
                && HitIs(res10.Hits[1], 1, 25, 0, 25, 100, 75, false)
                && HitIs(res10.Hits[2], 2, 25, 0, 25, 100, 75, false)
                && run10.Bodies[0].Hp == 70 && run10.Bodies[1].Hp == 75 && run10.Bodies[2].Hp == 75
                && run10.TotalAllocated == 80 && run10.KilledCount == 0;
            report.Expect(set10 && sum10 && hits10,
                "[R10] 80 点战果分给多目标 30+25+25：总量与各目标结果完整保留",
                $"allocated={d10?.Allocated ?? -1} remaining={d10?.Remaining ?? -1} " +
                $"applied={res10?.TotalApplied ?? -1} hp={(d10 != null ? run10.Bodies[0].Hp + "/" + run10.Bodies[1].Hp + "/" + run10.Bodies[2].Hp : "-")}");

            // ---- R11：80 点集中给低血单目标（过量击杀 + 幂等）----
            EnemyRun run11 = NewRun(catalog, statuses, seed + 202, 2);
            SetBody(run11.Bodies[0], 10, 100, 0);
            SetBody(run11.Bodies[1], 100, 100, 0);
            DamageAllocation d11 = run11.BeginAllocation(pool);
            bool overSet = d11 != null && d11.TrySet(0, 80) && d11.Allocated == 80 && d11.Remaining == 0;
            AllocationResult res11 = d11 != null ? run11.ConfirmAllocation() : null;
            bool overHit = res11 != null && res11.Ok && res11.TotalApplied == 80 && res11.KilledCount == 1
                && res11.Hits.Count == 1
                && HitIs(res11.Hits[0], 0, 80, 0, 80, 10, 0, true)
                && run11.Bodies[0].Hp == 0 && !run11.Bodies[0].Alive
                && run11.Bodies[1].Hp == 100 && d11 != null && d11.Alloc[1] == 0
                && run11.TotalAllocated == 80;
            report.Expect(overSet && overHit,
                "[R11] 80 点集中给 10HP 单目标：允许过量、不自动重分配、死亡只记一次",
                $"requested={res11?.Hits[0].Requested ?? -1} hp_after={res11?.Hits[0].HpAfter ?? -1} " +
                $"other_hp={(run11.Bodies.Count > 1 ? run11.Bodies[1].Hp : -1)} killed={res11?.KilledCount ?? -1}");

            AllocationResult dup11 = run11.ConfirmAllocation();
            int killedEvents = 0;
            foreach (EnemyIntentEvent ev in run11.DrainEvents())
                if (ev != null && ev.Kind == "killed") killedEvents += 1;
            bool idem11 = dup11 != null && !dup11.Ok && dup11.Reason == "already_confirmed"
                && run11.KilledCount == 1 && run11.Bodies[0].Hp == 0 && run11.Bodies[1].Hp == 100
                && run11.TotalAllocated == 80 && killedEvents == 1;
            report.Expect(idem11,
                "[R11] 确认后重复提交幂等：already_confirmed / 无二次扣血 / 无重复死亡事件",
                $"reason={dup11?.Reason ?? "-"} killed={run11.KilledCount} events={killedEvents} " +
                $"hp={(run11.Bodies[0].Hp)}/{run11.Bodies[1].Hp}");

            // ---- R12：超池 / 负数 / 非法下标 / 已阵亡 / 未分完 / 重复提交 ----
            EnemyRun run12 = NewRun(catalog, statuses, seed + 203, 3);
            SetBody(run12.Bodies[0], 100, 100, 0);
            SetBody(run12.Bodies[1], 100, 100, 0);
            SetBody(run12.Bodies[2], 0, 100, 0); // 已阵亡
            DamageAllocation d12 = run12.BeginAllocation(pool);
            bool overPool = d12 != null && !d12.TrySet(0, 81) && d12.LastReason == "over_pool"
                && d12.Allocated == 0 && d12.Alloc[0] == 0;
            bool negative = d12 != null && !d12.TrySet(0, -1) && d12.LastReason == "negative"
                && !d12.TryAdd(0, -1) && d12.LastReason == "negative"
                && d12.Allocated == 0 && d12.Alloc[0] == 0;
            bool badIndex = d12 != null && !d12.TrySet(-1, 1) && d12.LastReason == "bad_target"
                && !d12.TrySet(99, 1) && d12.LastReason == "bad_target";
            bool deadTarget = d12 != null && !d12.TrySet(2, 1) && d12.LastReason == "dead_target"
                && d12.Alloc[2] == 0;
            report.Expect(overPool && negative && badIndex && deadTarget,
                "[R12] 非法输入拒绝：超池(over_pool) / 负数(negative) / 越界(bad_target) / 已阵亡(dead_target)",
                $"reasons={d12?.LastReason ?? "-"} allocated={d12?.Allocated ?? -1}");

            bool setPartial = d12 != null && d12.TrySet(0, 10);
            bool unspentRejected = d12 != null && !d12.Validate(out string whyU) && whyU == "unspent";
            AllocationResult rejectUnspent = run12.ConfirmAllocation();
            bool noDamage12 = rejectUnspent != null && !rejectUnspent.Ok && rejectUnspent.Reason == "unspent"
                && run12.Bodies[0].Hp == 100 && run12.Bodies[1].Hp == 100 && run12.Bodies[2].Hp == 0
                && run12.KilledCount == 0 && run12.TotalAllocated == 0;
            report.Expect(setPartial && unspentRejected && noDamage12,
                "[R12] 未分完(13/80)提交被拒 unspent：不产生任何伤害/击杀",
                $"reason={rejectUnspent?.Reason ?? "-"} hp={run12.Bodies[0].Hp}/{run12.Bodies[1].Hp}");

            bool fillRest = d12 != null && d12.TrySet(0, 40) && d12.TrySet(1, 40);
            AllocationResult res12 = fillRest ? run12.ConfirmAllocation() : null;
            string summary12 = res12 != null && res12.Ok ? "ok" : "-";
            AllocationResult dup12 = run12.ConfirmAllocation();
            AllocationResult dupBatch12 = run12.ConfirmAllocationBatch(0);
            bool dupOk = res12 != null && res12.Ok && res12.TotalApplied == 80
                && run12.Bodies[0].Hp == 60 && run12.Bodies[1].Hp == 60
                && dup12 != null && !dup12.Ok && dup12.Reason == "already_confirmed"
                && dupBatch12 != null && !dupBatch12.Ok && dupBatch12.Reason == "already_confirmed"
                && run12.Bodies[0].Hp == 60 && run12.Bodies[1].Hp == 60
                && run12.KilledCount == 0 && run12.TotalAllocated == 80 && summary12 == "ok";
            report.Expect(fillRest && dupOk,
                "[R12] 重复提交（整单/分批）被拒 already_confirmed：无额外伤害、无重复结算",
                $"dup={dup12?.Reason ?? "-"} dup_batch={dupBatch12?.Reason ?? "-"} " +
                $"hp={run12.Bodies[0].Hp}/{run12.Bodies[1].Hp} allocated={run12.TotalAllocated}");

            // 已达致死阈值后继续加码 → lethal_enough（既有契约）；[全部分配] TryDump 仍可一次清空剩余池。
            EnemyRun run12b = NewRun(catalog, statuses, seed + 204, 2);
            SetBody(run12b.Bodies[0], 10, 100, 0);
            SetBody(run12b.Bodies[1], 100, 100, 0);
            DamageAllocation d12b = run12b.BeginAllocation(pool);
            bool lethalOk = d12b != null && d12b.TrySet(0, 10) && !d12b.TrySet(0, 11)
                && d12b.LastReason == "lethal_enough" && d12b.Alloc[0] == 10;
            bool dumpOk = d12b != null && d12b.TryDump(1) && d12b.Alloc[1] == 70
                && d12b.Allocated == 80 && d12b.Remaining == 0
                && d12b.Validate(out string whyD) && whyD == "ok";
            report.Expect(lethalOk && dumpOk,
                "[R12] 致死阈值后加码被拒 lethal_enough；[全部分配] TryDump 补齐剩余 70 且总量守恒",
                $"alloc={d12b?.Allocated ?? -1} remain={d12b?.Remaining ?? -1} " +
                $"why={d12b?.LastReason ?? "-"}");
        }

        // =====================================================================
        // R01 / R14：CampaignSession 端到端（正式结算入口）
        // =====================================================================
        private static void RunCampaignSessionCases(CheckReport report, UnitCatalog units, CombatRules rules,
            PlanningConfig planning, BattleArena arena, IDictionary<string, object> tuningDict,
            StatusCatalog statuses, EnemyCatalog catalog, int seed, BattleTuning tuning)
        {
            // ---- R01：会话级流程不挂起（仅塔幸存 → 0 战果 → 可回规划再开战）----
            CampaignSession s1 = NewSession(units, rules, planning, arena, tuningDict, statuses, catalog,
                seed + 301, 200.0);
            Vec2 o1 = arena.TileSpawnWorld(0);
            int towerId = s1.Battle != null ? s1.Battle.AddUnit(0, "watchtower_bolt", 1, o1.X, o1.Y) : -1;
            KillSide(s1.Battle, 1);
            bool towerBefore = towerId >= 0 && s1.Battle != null && s1.Battle.LivePop(0) == 0
                && s1.Battle.AliveTowers(0) >= 1;
            s1.SettleRound();
            CampaignInfo st1 = s1.State();
            bool flowDone = towerBefore && st1.RoundKind == "done" && st1.Outcome == ""
                && st1.Allocation == null && !s1.AllocationPending && s1.PhaseName == "planning"
                && Math.Abs(st1.PlayerBaseHp - 200.0) < 1e-9;
            report.Expect(flowDone,
                "[R01] 会话级：仅塔幸存 → 0 战果不挂起（RoundKind=done / 无分伤草稿 / 血量不变）",
                $"kind={st1.RoundKind} phase={s1.PhaseName} outcome={st1.Outcome} hp={st1.PlayerBaseHp:0.#}");
            s1.BeginPlanning();
            s1.EndPlanning();
            s1.BeginRound();
            report.Expect(s1.RoundKind == "battle" && !s1.AllocationPending && s1.PhaseName == "executing",
                "[R01] 会话级：下一轮可正常重开（流程不挂起）",
                $"kind={s1.RoundKind} phase={s1.PhaseName}");

            // ---- R14：会话端到端 · 玩家 120 人口胜利 → 120 点完整战果 → 确认扣血 → 重复确认幂等 ----
            CampaignSession s14 = NewSession(units, rules, planning, arena, tuningDict, statuses, catalog,
                seed + 314, 200.0);
            bool hasBody = s14.HasEnemies && s14.Enemies.Bodies.Count >= 1;
            EnemyBodyState body = hasBody ? s14.Enemies.Bodies[0] : null;
            if (body != null) SetBody(body, 300, 300, 0);
            int basePop = s14.Battle != null ? s14.Battle.LivePop(0) : -1;
            bool addArchers = s14.Battle != null && AddBatch(s14.Battle, arena, 0, "alliance_archer", 3, 30); // 30×4=120
            KillSide(s14.Battle, 1);
            bool pre14 = hasBody && body != null && basePop == 0 && addArchers
                && s14.Battle.LivePop(0) == 120;
            s14.SettleRound();
            CampaignInfo st14 = s14.State();
            bool settle14 = pre14 && st14.RoundKind == "allocation" && st14.Allocation != null
                && st14.Allocation.Pending && st14.Allocation.Pool == 120
                && st14.Allocation.Allocated == 0 && st14.LiveArmyPop == 120
                && Math.Abs(st14.PlayerBaseHp - 200.0) < 1e-9
                && st14.Enemies.Count >= 1 && st14.Enemies[0].Hp == 300
                && s14.AllocationDraft != null && s14.AllocationDraft.Pool == 120;
            report.Expect(settle14,
                "[R14] 会话端到端：30 名 3★ 弓手（120 人口）→ 正式结算产出完整 120 点战果池",
                $"kind={st14.RoundKind} pool={(st14.Allocation != null ? st14.Allocation.Pool : -1)} " +
                $"live={st14.LiveArmyPop} body_hp={(st14.Enemies.Count > 0 ? st14.Enemies[0].Hp : -1)}");

            bool set14 = s14.AllocateSet(0, 120);
            CampaignInfo st14b = s14.State();
            AllocationResult res14 = s14.ConfirmAllocation();
            string summary14 = s14.AllocationSummary;
            bool confirm14 = set14 && st14b.Allocation != null && st14b.Allocation.Allocated == 120
                && st14b.Allocation.Remaining == 0
                && res14 != null && res14.Ok && res14.TotalApplied == 120 && res14.Hits.Count == 1
                && HitIs(res14.Hits[0], 0, 120, 0, 120, 300, 180, false)
                && res14.KilledCount == 0 && s14.Enemies.Bodies[0].Hp == 180
                && s14.Outcome == "" && s14.State().RoundKind == "allocated"
                && summary14.Contains("confirm:120");
            int applied14 = res14 != null ? res14.TotalApplied : -1;
            report.Expect(confirm14,
                "[R14] 会话端到端：120 点提交完整落到目标本体（300→180），回合推进一次",
                $"applied={applied14} hp_after={(hasBody ? s14.Enemies.Bodies[0].Hp : -1)} " +
                $"kind={s14.State().RoundKind} summary={summary14}");

            AllocationResult dup14 = s14.ConfirmAllocation();
            CampaignInfo st14c = s14.State();
            bool dupOk14 = dup14 != null && !dup14.Ok && dup14.Reason == "already_confirmed"
                && hasBody && s14.Enemies.Bodies[0].Hp == 180 && s14.Outcome == ""
                && s14.AllocationSummary == summary14 && st14c.Enemies[0].Hp == 180
                && st14c.Outcome == "";
            report.Expect(dupOk14,
                "[R14] 会话端到端：重复确认 already_confirmed，无二次扣血 / 无重复结局推进",
                $"reason={dup14?.Reason ?? "-"} hp={(hasBody ? s14.Enemies.Bodies[0].Hp : -1)} " +
                $"outcome={s14.Outcome} summary={s14.AllocationSummary}");

            // ---- R14：会话端到端 · 敌方 80 人口获胜 → 玩家完整承受 80 点伤害 ----
            CampaignSession sE = NewSession(units, rules, planning, arena, tuningDict, statuses, catalog,
                seed + 315, 200.0);
            KillSide(sE.Battle, 0);
            KillSide(sE.Battle, 1);
            bool addEnemy = sE.Battle != null
                && AddBatch(sE.Battle, arena, 1, "bandit_marauder", 3, 13)
                && AddBatch(sE.Battle, arena, 1, "bandit_scout", 1, 2); // 80
            int eLive = sE.Battle != null ? sE.Battle.LivePop(1) : -1;
            sE.SettleRound();
            CampaignInfo stE = sE.State();
            bool enemyOk = addEnemy && eLive == 80 && stE.RoundKind == "done" && stE.Outcome == ""
                && stE.Allocation == null && !sE.AllocationPending
                && Math.Abs(stE.PlayerBaseHp - 120.0) < 1e-9;
            report.Expect(enemyOk,
                "[R14] 会话端到端：敌方 80 人口获胜 → 玩家本体完整扣 80（200→120）",
                $"live={eLive} player_hp={stE.PlayerBaseHp:0.#} kind={stE.RoundKind} outcome={stE.Outcome}");
        }

        // =====================================================================
        // 小工具（全部调用生产代码，不重推规则）
        // =====================================================================
        private static BattleSim NewBattle(UnitCatalog units, CombatRules rules, BattleArena arena,
            PlanningConfig planning, BattleTuning tuning, StatusCatalog statuses, int seed)
        {
            var b = new BattleSim(units, rules, arena, planning, seed, tuning, statuses);
            b.SetBaseHp(1000.0, 1000.0);
            return b;
        }

        private static bool AddBatch(BattleSim b, BattleArena arena, int side, string unitId, int star, int count)
        {
            if (b == null || count <= 0) return false;
            Vec2 o = arena.TileSpawnWorld(0);
            bool ok = true;
            for (int i = 0; i < count; i++)
            {
                double x = o.X + (side == 0 ? 0.5 : 12.0) + (i % 10) * 0.4;
                double z = o.Y + 0.5 + (i / 10) * 0.4;
                int id = b.AddUnit(side, unitId, star, x, z);
                if (id < 0) ok = false;
            }
            return ok;
        }

        /// <summary>用 3★ 弓手（pop 4）+ 1★ 弓手（pop 1）拼出精确人口并调真实 RoundResolver.Settle。</summary>
        private static RoundResult SettlePool(UnitCatalog units, CombatRules rules, BattleArena arena,
            PlanningConfig planning, BattleTuning tuning, StatusCatalog statuses, int seed, int pop,
            out bool spawned)
        {
            var b = NewBattle(units, rules, arena, planning, tuning, statuses, seed);
            bool part1 = AddBatch(b, arena, 0, "alliance_archer", 3, pop / 4);
            int rem = pop % 4;
            bool part2 = rem == 0 || AddBatch(b, arena, 0, "alliance_archer", 1, rem);
            spawned = part1 && part2;
            b.BeginFormation(0.0);
            return RoundResolver.Settle(0, "RESULT_01", b, tuning, 1000.0, 1000.0, false);
        }

        private static EnemyRun NewRun(EnemyCatalog catalog, StatusCatalog statuses, int seed, int count)
        {
            var roster = new List<EnemySpawn>();
            for (int i = 0; i < count; i++) roster.Add(new EnemySpawn { Id = "gnoll_sentry" });
            return new EnemyRun(catalog, roster, seed, statuses);
        }

        private static void SetBody(EnemyBodyState b, int hp, int maxHp, int block)
        {
            if (b == null) return;
            b.MaxHp = maxHp;
            b.Hp = hp;
            b.Block = block;
        }

        private static bool HitIs(AllocationHit h, int index, int requested, int blockAbsorbed,
            int hpLost, int hpBefore, int hpAfter, bool killed)
        {
            return h.Index == index && h.Requested == requested && h.BlockAbsorbed == blockAbsorbed
                && h.HpLost == hpLost && h.HpBefore == hpBefore && h.HpAfter == hpAfter
                && h.Killed == killed;
        }

        private static void KillSide(BattleSim battle, int side)
        {
            if (battle == null) return;
            var list = new List<BattleUnit>(battle.Survivors(side));
            for (int i = 0; i < list.Count; i++) battle.DebugSetHp(list[i].Id, 0.0);
        }

        private static CampaignSession NewSession(UnitCatalog units, CombatRules rules, PlanningConfig planning,
            BattleArena arena, IDictionary<string, object> tuningDict, StatusCatalog statuses,
            EnemyCatalog catalog, int seed, double playerBaseHp)
        {
            var session = new CampaignSession(units, rules, planning, arena, seed, true,
                playerBaseHp, -1.0, tuningDict, statuses, null, catalog,
                new List<DeckCardSpec>(), -1.0, false);
            session.BeginPlanning();
            session.EndPlanning();
            session.BeginRound();
            return session;
        }

        private static IDictionary<string, object> FindLevelDict(IDictionary<string, object> levelsDict, string id)
        {
            List<object> list = JVal.List(levelsDict, "levels");
            if (list == null) return null;
            foreach (object o in list)
            {
                IDictionary<string, object> d = JVal.AsDict(o);
                if (d == null) continue;
                if (JVal.Str(d, "id", "") == id) return d;
            }
            return null;
        }
    }
}
