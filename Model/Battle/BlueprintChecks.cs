using System;
using System.Collections.Generic;
using System.Text;

namespace WarIsland.Model
{
    /// <summary>
    /// CAMP_REFORGE_02 蓝图底层专项自检（BP01~BP20）。
    ///
    /// 纪律：
    ///   · 全部走真实 Model 调用链：RunState / CampaignSession / BoardSession / PlanningMatch，
    ///     不构造独立的 BlueprintState 假对象来冒充规则；
    ///   · 共享 CP 走 PlanningMatch.Cp（普通打牌与蓝图共用同一钱包），蓝图操作不碰牌堆；
    ///   · 正式数据（planning.json）直接可用：直接升星费用 = 所属蓝图新建基础费用，
    ///     不再注入测试费用，也不断言正式升星被拒绝；
    ///   · 失败路径必须断言零扣费 / 零扣次 / 零棋盘污染（状态快照相等 + 无棋盘事件）。
    /// </summary>
    public static class BlueprintChecks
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
            IDictionary<string, object> runConfigDict,
            IDictionary<string, object> scrollsDict,
            IDictionary<string, object> eventsDict,
            string levelId)
        {
            var report = new CheckReport();
            var notes = new List<string>();
            CombatRules rules = CombatRules.FromDict(combatDict);
            UnitCatalog units = UnitCatalog.FromDict(unitsDict, rules, notes);
            // CAMP_REFORGE_06B：正式开局已改为九格空盘（由 06B 专项 B601~B632 断言）；
            // 本 02 底层专项的 BP01~BP20 依赖开局三建筑做升星/旧建造牌回归，显式构造测试初态。
            PlanningConfig planning = PlanningConfig.FromDict(TestLayouts.WithTransitionCamp(planningDict), units, notes);
            StatusCatalog statuses = StatusCatalog.FromDict(statusDict, notes);
            EnemyCatalog catalog = EnemyCatalog.FromDict(enemiesDict, notes);
            LevelSet levels = LevelSet.FromDict(levelsDict, units, notes);
            BattleTuning tuning = BattleTuning.FromDict(tuningDict);
            RunConfig runCfg = RunConfig.FromDict(runConfigDict, notes);
            ScrollCatalog scrolls = ScrollCatalog.FromDict(scrollsDict, notes);
            EventCatalog events = EventCatalog.FromDict(eventsDict, notes);
            IDictionary<string, object> levelDict = FindLevelDict(levelsDict, levelId);
            LevelDef level = levels.Get(levelId);
            if (levelDict == null || level == null)
            {
                report.Expect(false, "[BP00] 找到关卡 " + levelId);
                return report;
            }

            var ctx = new Ctx
            {
                Units = units,
                Rules = rules,
                Planning = planning,
                Levels = levels,
                LevelDict = levelDict,
                ShellDict = shellDict,
                LayoutDict = layoutDict,
                EncounterDict = encounterDict,
                TuningDict = tuningDict,
                Tuning = tuning,
                Statuses = statuses,
                Catalog = catalog,
                RunCfg = runCfg,
                Scrolls = scrolls,
                Events = events,
            };

            CheckBp01(report, ctx);
            CheckBp02(report, ctx);
            CheckBp03And04(report, ctx);
            CheckBp05(report, ctx);
            CheckBp06(report, ctx);
            CheckBp07(report, ctx);
            CheckBp08(report, ctx);
            CheckBp09(report, ctx);
            CheckBp10(report, ctx);
            CheckBp11(report, ctx);
            CheckBp12(report, ctx);
            CheckBp13(report, ctx);
            CheckBp14(report, ctx);
            CheckBp15(report, ctx);
            CheckBp16(report, ctx);
            CheckBp17(report, ctx);
            CheckBp18(report, ctx);
            CheckBp19(report, ctx);
            CheckBp20(report, ctx);
            return report;
        }

        private sealed class Ctx
        {
            public UnitCatalog Units;
            public CombatRules Rules;
            public PlanningConfig Planning;
            public LevelSet Levels;
            public IDictionary<string, object> LevelDict;
            public IDictionary<string, object> ShellDict;
            public IDictionary<string, object> LayoutDict;
            public IDictionary<string, object> EncounterDict;
            public IDictionary<string, object> TuningDict;
            public BattleTuning Tuning;
            public StatusCatalog Statuses;
            public EnemyCatalog Catalog;
            public RunConfig RunCfg;
            public ScrollCatalog Scrolls;
            public EventCatalog Events;
        }

        // =================================================================
        // BP01：初始 5 槽 + 初始 3 蓝图真实可用
        // =================================================================
        private static void CheckBp01(CheckReport report, Ctx ctx)
        {
            BlueprintConfig cfg = ctx.Planning.Blueprints;
            bool costsOk = cfg != null && cfg.Loaded
                && cfg.Costs.TryGetValue("barracks", out int c1) && c1 == 1
                && cfg.Costs.TryGetValue("archery_range", out int c2) && c2 == 1
                && cfg.Costs.TryGetValue("watchtower", out int c3) && c3 == 1
                && cfg.Costs.TryGetValue("farm", out int c4) && c4 == 1
                && cfg.Costs.TryGetValue("blacksmith", out int c5) && c5 == 2
                && cfg.Costs.TryGetValue("lumber_mill", out int c6) && c6 == 1
                && cfg.Costs.TryGetValue("town_hall", out int c7) && c7 == 3;
            int u1 = -1, u2 = -1, u3 = -1, u4 = -1, u5 = -1, u6 = -1, u7 = -1;
            bool upgradeCosts = cfg.TryUpgradeCost("barracks", out u1) && u1 == 1
                && cfg.TryUpgradeCost("archery_range", out u2) && u2 == 1
                && cfg.TryUpgradeCost("watchtower", out u3) && u3 == 1
                && cfg.TryUpgradeCost("farm", out u4) && u4 == 1
                && cfg.TryUpgradeCost("blacksmith", out u5) && u5 == 2
                && cfg.TryUpgradeCost("lumber_mill", out u6) && u6 == 1
                && cfg.TryUpgradeCost("town_hall", out u7) && u7 == 3;
            costsOk = costsOk && upgradeCosts;
            ExpeditionBlueprints exp = ExpeditionBlueprints.NewExpedition(cfg);
            bool cfgOk = cfg != null && cfg.Loaded && cfg.SlotCount == 5 && cfg.UsesPerRound == 1
                && cfg.FirstRoundDiscount == 1 && costsOk
                && SlotsEqual(exp, "barracks", "farm", "watchtower", "", "")
                && exp.IsOwned("barracks") && exp.IsOwned("farm") && exp.IsOwned("watchtower")
                && exp.Owned.Count == 3;
            report.Expect(cfgOk, "[BP01] 初始 5 槽 = 兵营 / 农场 / 哨塔 / 空 / 空，基础费用 1/2/3 且升星复用同价来自正式数据",
                $"slots={SlotsText(exp)} owned={exp.Owned.Count} upgrade(farm/blacksmith/town_hall)={u4}/{u5}/{u7}");

            CampaignSession s = NewSession(ctx, ctx.Planning, 2026121701, true, null);
            int tile = FirstEmptyTile(s.Board);
            BlueprintResult built = s.ExecuteBlueprintAt("barracks", tile);
            PlayResult play = s.PlayCardAt("attack_infantry", tile);
            BoardBuilding bb = s.Board.BuildingAt(tile);
            bool usable = built.Ok && built.Action == "build" && bb != null && bb.DefId == "barracks"
                && bb.Star == 1 && play.Ok && play.Produced > 0 && s.Board.Match.Buildings.Count == 4;
            report.Expect(usable, "[BP01] 初始蓝图兵营真实可用：蓝图新建后直接接普通征召牌产出",
                $"built={built.Ok}/{built.Reason} tile={tile} produced={play.Produced} plan_buildings={s.Board.Match.Buildings.Count}");
        }

        // =================================================================
        // BP02：重复装配 / 未拥有 / 非法槽 / 空槽错误处理
        // =================================================================
        private static void CheckBp02(CheckReport report, Ctx ctx)
        {
            ExpeditionBlueprints exp = ExpeditionBlueprints.NewExpedition(ctx.Planning.Blueprints);
            bool dup = !exp.Equip(1, "barracks", out string rDup) && rDup == BlueprintReasons.Duplicate;
            bool dupUnchanged = SlotsEqual(exp, "barracks", "farm", "watchtower", "", "");
            bool unowned = !exp.Equip(3, "archery_range", out string rUnowned)
                && rUnowned == BlueprintReasons.NotOwned && exp.Slots[3] == "";
            bool badSlot = !exp.Equip(-1, "farm", out string rBadSlot)
                && rBadSlot == BlueprintReasons.BadSlot;
            bool unknown = !exp.Equip(3, "no_such_blueprint", out string rUnknown)
                && rUnknown == BlueprintReasons.UnknownBlueprint;
            bool empty = !exp.Equip(3, "", out string rEmpty) && rEmpty == BlueprintReasons.EmptySlot;

            bool grant = exp.Grant("archery_range", out string rGrant) && rGrant == BlueprintReasons.Ok
                && exp.IsOwned("archery_range");
            bool replace = exp.Equip(1, "archery_range", out string rReplace)
                && rReplace == BlueprintReasons.Ok
                && SlotsEqual(exp, "barracks", "archery_range", "watchtower", "", "")
                && exp.IsOwned("farm") && exp.IsOwned("archery_range");
            bool unequip = exp.Unequip(1, out string rUnequip) && rUnequip == BlueprintReasons.Ok
                && exp.Slots[1] == "" && exp.IsOwned("archery_range");
            bool restore = exp.Replace(1, "farm", out string rRestore) && rRestore == BlueprintReasons.Ok
                && exp.Slots[1] == "farm";
            bool all = dup && dupUnchanged && unowned && badSlot && unknown && empty
                && grant && replace && unequip && restore;
            report.Expect(all, "[BP02] 重复装配 / 未拥有 / 非法槽 / 空槽错误处理，替换不丢失已拥有蓝图",
                $"dup={dup}/{rDup} unowned={unowned}/{rUnowned} badSlot={badSlot} unknown={unknown} " +
                $"grant={grant} replace={replace} restore={restore} slots={SlotsText(exp)}");
        }

        // =================================================================
        // BP03 / BP04：跨遭遇保留拥有与装配；新远征重置初始装配
        // =================================================================
        private static void CheckBp03And04(CheckReport report, Ctx ctx)
        {
            RunState run1 = RunState.Create(ctx.RunCfg, ctx.Planning, ctx.Levels, ctx.Scrolls, ctx.Events, 2026121703);
            bool initial = SlotsEqual(run1.Blueprints, "barracks", "farm", "watchtower", "", "");
            bool grant = run1.Blueprints.Grant("archery_range");
            bool equip = run1.Blueprints.Equip(1, "archery_range", out string rEquip)
                && rEquip == BlueprintReasons.Ok;
            bool farmStillOwned = run1.Blueprints.IsOwned("farm");
            bool runSlots = SlotsEqual(run1.Blueprints, "barracks", "archery_range", "watchtower", "", "");

            CampaignSession s1 = NewSession(ctx, ctx.Planning, 2026121704, false, run1.Blueprints);
            bool bound1 = ReferenceEquals(s1.Board.Blueprints, run1.Blueprints);
            int t1 = FirstEmptyTile(s1.Board);
            BlueprintResult used = s1.ExecuteBlueprintAt("archery_range", t1);
            bool usedOk = used.Ok && used.Action == "build" && used.BaseCostCp == 1 && used.CostCp == 0
                && s1.Board.BuildingAt(t1) != null && s1.Board.BuildingAt(t1).DefId == "archery_range";
            bool lateBindRejected = !s1.ApplyRunBlueprints(run1.Blueprints.Clone())
                && ReferenceEquals(s1.Board.Blueprints, run1.Blueprints);

            CampaignSession s2 = NewSession(ctx, ctx.Planning, 2026121705, false, run1.Blueprints);
            bool bound2 = ReferenceEquals(s2.Board.Blueprints, run1.Blueprints);
            bool carriedSlots = SlotsEqual(s2.Board.Blueprints, "barracks", "archery_range", "watchtower", "", "")
                && s2.Board.Blueprints.IsOwned("farm") && s2.Board.Blueprints.IsOwned("archery_range");
            int t2 = FirstEmptyTile(s2.Board);
            BlueprintPreview preview2 = s2.PreviewBlueprint("archery_range", t2);
            bool resetInNewEncounter = preview2.Valid && preview2.FirstRound && preview2.BaseCostCp == 1
                && preview2.CostCp == 0 && preview2.UsesRemaining == 1;
            report.Expect(initial && grant && equip && farmStillOwned && runSlots && bound1 && usedOk
                && lateBindRejected && bound2 && carriedSlots && resetInNewEncounter,
                "[BP03] 本局拥有与装配状态跨遭遇保留（替换槽位不丢失已拥有蓝图；规划开始后拒绝重绑）",
                $"runSlots={SlotsText(run1.Blueprints)} s1={bound1}/{usedOk}/late={lateBindRejected} " +
                $"s2={bound2}/{carriedSlots} preview2={preview2.Reason} uses={preview2.UsesRemaining} cost={preview2.CostCp}");

            RunState run2 = RunState.Create(ctx.RunCfg, ctx.Planning, ctx.Levels, ctx.Scrolls, ctx.Events, 2026121706);
            bool reset = SlotsEqual(run2.Blueprints, "barracks", "farm", "watchtower", "", "")
                && run2.Blueprints.IsOwned("barracks") && run2.Blueprints.IsOwned("farm")
                && run2.Blueprints.IsOwned("watchtower") && !run2.Blueprints.IsOwned("archery_range")
                && run2.Blueprints.Owned.Count == 3;
            report.Expect(reset, "[BP04] 新远征重置为初始装配与初始拥有（不含上局新增蓝图）",
                $"slots={SlotsText(run2.Blueprints)} owned={run2.Blueprints.Owned.Count}");
        }

        // =================================================================
        // BP05：首轮 1CP→0 / 2CP→1 / 3CP→2，第二轮恢复基础费用
        // =================================================================
        private static void CheckBp05(CheckReport report, Ctx ctx)
        {
            ExpeditionBlueprints exp = ExpeditionBlueprints.NewExpedition(ctx.Planning.Blueprints);
            exp.Grant("blacksmith");
            exp.Grant("town_hall");
            exp.Equip(3, "blacksmith");
            exp.Equip(4, "town_hall");
            CampaignSession s = NewSession(ctx, ctx.Planning, 2026121705, false, exp);
            List<int> empties = EmptyTiles(s.Board);
            int cp0 = s.Match.Cp;
            BlueprintPreview pBar = s.PreviewBlueprint("barracks", empties[0]);
            BlueprintPreview pBlack = s.PreviewBlueprint("blacksmith", empties[1]);
            BlueprintPreview pHall = s.PreviewBlueprint("town_hall", empties[2]);
            bool first = cp0 == 3
                && pBar.Valid && pBar.BaseCostCp == 1 && pBar.Discount == 1 && pBar.CostCp == 0
                && pBlack.Valid && pBlack.BaseCostCp == 2 && pBlack.Discount == 1 && pBlack.CostCp == 1
                && pHall.Valid && pHall.BaseCostCp == 3 && pHall.Discount == 1 && pHall.CostCp == 2
                && pBar.FirstRound && pBlack.FirstRound && pHall.FirstRound;
            BlueprintResult ex = s.ExecuteBlueprintAt("town_hall", empties[2]);
            int cpAfterExec = s.Match.Cp;
            bool actual = ex.Ok && ex.CostCp == 2 && cpAfterExec == 1 && ex.CpAfter == 1
                && s.Board.BuildingAt(empties[2]) != null && s.Board.BuildingAt(empties[2]).DefId == "town_hall";

            s.EndPlanning();
            s.BeginPlanning();
            List<int> empties2 = EmptyTiles(s.Board);
            BlueprintPreview pBar2 = s.PreviewBlueprint("barracks", empties2[0]);
            BlueprintPreview pBlack2 = s.PreviewBlueprint("blacksmith", empties2[1]);
            BlueprintPreview pHall2 = s.PreviewBlueprint("town_hall", empties2[2]);
            bool second = pBar2.Valid && pBar2.Discount == 0 && pBar2.CostCp == 1
                && pBlack2.Valid && pBlack2.Discount == 0 && pBlack2.CostCp == 2
                && pHall2.Valid && pHall2.Discount == 0 && pHall2.CostCp == 3
                && !pBar2.FirstRound && !pHall2.FirstRound;
            report.Expect(first && actual && second,
                "[BP05] 首轮 1CP→0 / 2CP→1 / 3CP→2（真实扣费 3→1），第二轮恢复 1/2/3",
                $"first={pBar.CostCp}/{pBlack.CostCp}/{pHall.CostCp} cp={cp0}->{cpAfterExec} " +
                $"actual={actual} second={pBar2.CostCp}/{pBlack2.CostCp}/{pHall2.CostCp}");
        }

        // =================================================================
        // BP06：免费使用也消耗本轮机会，不扣额外 CP
        // =================================================================
        private static void CheckBp06(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, ctx.Planning, 2026121706, false, null);
            List<int> empties = EmptyTiles(s.Board);
            BlueprintPreview p = s.PreviewBlueprint("farm", empties[0]);
            BlueprintResult r = s.ExecuteBlueprintAt("farm", empties[0]);
            BoardBuilding bb = s.Board.BuildingAt(empties[0]);
            BlueprintResult again = s.ExecuteBlueprintAt("farm", empties[1]);
            bool ok = p.Valid && p.CostCp == 0 && p.UsesRemaining == 1 && p.UsesRemainingAfter == 0
                && r.Ok && r.CostCp == 0 && r.CpAfter == 3 && s.Match.Cp == 3
                && r.UsesRemaining == 0 && s.Board.BlueprintUsesRemaining("farm") == 0
                && bb != null && bb.DefId == "farm" && bb.Star == 1 && bb.Source == "blueprint"
                && !again.Ok && again.Reason == BlueprintReasons.UsesExhausted
                && s.Board.BuildingAt(empties[1]) == null;
            report.Expect(ok, "[BP06] 首轮免费建造（0 CP）仍消耗本轮机会，CP 不变、同轮二次使用被拒",
                $"preview={p.Reason}/{p.CostCp}/{p.UsesRemaining}->{p.UsesRemainingAfter} " +
                $"exec={r.Ok}/{r.CostCp} cp={s.Match.Cp} again={again.Reason}");
        }

        // =================================================================
        // BP07：同轮不同蓝图可分别使用
        // =================================================================
        private static void CheckBp07(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, ctx.Planning, 2026121707, false, null);
            List<int> empties = EmptyTiles(s.Board);
            BlueprintResult r1 = s.ExecuteBlueprintAt("barracks", empties[0]);
            BlueprintResult r2 = s.ExecuteBlueprintAt("farm", empties[1]);
            BlueprintResult r3 = s.ExecuteBlueprintAt("watchtower", empties[2]);
            bool ok = r1.Ok && r2.Ok && r3.Ok
                && s.Board.BuildingAt(empties[0])?.DefId == "barracks"
                && s.Board.BuildingAt(empties[1])?.DefId == "farm"
                && s.Board.BuildingAt(empties[2])?.DefId == "watchtower"
                && s.Board.BlueprintUsesRemaining("barracks") == 0
                && s.Board.BlueprintUsesRemaining("farm") == 0
                && s.Board.BlueprintUsesRemaining("watchtower") == 0
                && s.Match.Cp == 3;
            report.Expect(ok, "[BP07] 同轮不同蓝图可分别使用（各自独立次数账本）",
                $"r={r1.Ok}/{r2.Ok}/{r3.Ok} cp={s.Match.Cp} uses=" +
                $"{s.Board.BlueprintUsesRemaining("barracks")}/{s.Board.BlueprintUsesRemaining("farm")}/{s.Board.BlueprintUsesRemaining("watchtower")}");
        }

        // =================================================================
        // BP08：同蓝图同轮不能重复使用
        // =================================================================
        private static void CheckBp08(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, ctx.Planning, 2026121708, false, null);
            List<int> empties = EmptyTiles(s.Board);
            BlueprintResult first = s.ExecuteBlueprintAt("farm", empties[0]);
            BlueprintPreview p = s.PreviewBlueprint("farm", empties[1]);
            BlueprintResult second = s.ExecuteBlueprintAt("farm", empties[1]);
            bool ok = first.Ok && !p.Valid && p.Reason == BlueprintReasons.UsesExhausted
                && p.UsesRemaining == 0 && !second.Ok && second.Reason == BlueprintReasons.UsesExhausted
                && s.Match.Cp == 3 && s.Board.BuildingAt(empties[1]) == null
                && s.Board.BuildingAt(empties[0])?.DefId == "farm";
            report.Expect(ok, "[BP08] 同蓝图同轮不能重复使用（预览与执行都报 uses_exhausted）",
                $"first={first.Ok} preview={p.Reason} second={second.Reason} cp={s.Match.Cp}");
        }

        // =================================================================
        // BP09：次轮恢复，未用次数不累积
        // =================================================================
        private static void CheckBp09(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, ctx.Planning, 2026121709, false, null);
            List<int> empties = EmptyTiles(s.Board);
            BlueprintResult r1 = s.ExecuteBlueprintAt("barracks", empties[0]);
            bool r1Ok = r1.Ok && s.Board.BlueprintUsesRemaining("barracks") == 0
                && s.Board.BlueprintUsesRemaining("farm") == 1;
            s.EndPlanning();
            s.BeginPlanning();
            bool resetOk = s.Board.BlueprintUsesRemaining("barracks") == 1
                && s.Board.BlueprintUsesRemaining("farm") == 1
                && s.Board.BlueprintUsesRemaining("watchtower") == 1;
            List<int> empties2 = EmptyTiles(s.Board);
            int cpBefore = s.Match.Cp;
            BlueprintResult farm1 = s.ExecuteBlueprintAt("farm", empties2[0]);
            BlueprintResult farm2 = s.ExecuteBlueprintAt("farm", empties2[1]);
            bool noAccum = farm1.Ok && farm1.CostCp == 1 && s.Match.Cp == cpBefore - 1
                && s.Board.BlueprintUsesRemaining("farm") == 0
                && !farm2.Ok && farm2.Reason == BlueprintReasons.UsesExhausted;
            report.Expect(r1Ok && resetOk && noAccum,
                "[BP09] 次轮恢复默认次数，未用次数不累积（第 2 轮同蓝图只能用 1 次）",
                $"r1={r1Ok} reset={resetOk} farm1={farm1.Ok}/{farm1.CostCp} cp={cpBefore}->{s.Match.Cp} farm2={farm2.Reason}");
        }

        // =================================================================
        // BP10：新建与直接升星共享同一蓝图机会；直接升星费用 = 所属蓝图基础费用（1/2/3CP 同价）
        //   · 首轮折扣后 0/1/2，次轮恢复 1/2/3；
        //   · 直接升星 1→2→3；3★ 拒绝零扣费零扣次；原建筑对象身份保留；
        //   · 正式 planning.json 直接可用，不依赖测试注入费用。
        // =================================================================
        private static void CheckBp10(CheckReport report, Ctx ctx)
        {
            // ---- 1CP 农场：正式数据直接升星 1→2→3（首轮 0，次轮 1），新建/升星共享机会 ----
            CampaignSession s = NewSession(ctx, ctx.Planning, 2026121710, false, null);
            int farmTile = FindBuildingTile(s.Board, "farm");
            BoardBuilding farmIdentity = s.Board.BuildingAt(farmTile);
            List<int> empties = EmptyTiles(s.Board);
            BlueprintResult up = s.ExecuteBlueprintAt("farm", farmTile);
            BoardBuilding farm = s.Board.BuildingAt(farmTile);
            BlueprintPreview buildBlocked = s.PreviewBlueprint("farm", empties[0]);
            BlueprintResult buildExec = s.ExecuteBlueprintAt("farm", empties[0]);
            bool upOk = up.Ok && up.Action == "upgrade" && up.BaseCostCp == 1 && up.CostCp == 0
                && up.CurrentStar == 1 && up.ResultStar == 2
                && farm != null && ReferenceEquals(farm, farmIdentity) && farm.Star == 2
                && s.Board.BlueprintUsesRemaining("farm") == 0;
            bool blocked = !buildBlocked.Valid && buildBlocked.Reason == BlueprintReasons.UsesExhausted
                && !buildExec.Ok && buildExec.Reason == BlueprintReasons.UsesExhausted
                && s.Match.Cp == 3 && s.Board.BuildingAt(empties[0]) == null;

            s.EndPlanning();
            s.BeginPlanning();
            int cp2 = s.Match.Cp;
            BlueprintPreview pUp2 = s.PreviewBlueprint("farm", farmTile);
            BlueprintResult up2 = s.ExecuteBlueprintAt("farm", farmTile);
            bool up2Ok = pUp2.Valid && pUp2.BaseCostCp == 1 && pUp2.CostCp == 1
                && up2.Ok && up2.CostCp == 1 && up2.ResultStar == 3 && s.Match.Cp == cp2 - 1
                && ReferenceEquals(s.Board.BuildingAt(farmTile), farmIdentity)
                && s.Board.BuildingAt(farmTile)?.Star == 3;

            s.EndPlanning();
            s.BeginPlanning();
            string before3 = CaptureState(s, "farm");
            s.Board.DrainEvents();
            BlueprintPreview pMax = s.PreviewBlueprint("farm", farmTile);
            BlueprintResult rMax = s.ExecuteBlueprintAt("farm", farmTile);
            bool maxZero = !pMax.Valid && pMax.Reason == BlueprintReasons.MaxStar
                && !rMax.Ok && rMax.Reason == BlueprintReasons.MaxStar
                && before3 == CaptureState(s, "farm") && s.Board.DrainEvents().Count == 0
                && ReferenceEquals(s.Board.BuildingAt(farmTile), farmIdentity);

            // ---- 反向：先新建兵营，同轮不能升星 ----
            CampaignSession s2 = NewSession(ctx, ctx.Planning, 2026121711, false, null);
            int startBarracks = FindBuildingTile(s2.Board, "barracks");
            List<int> empties2 = EmptyTiles(s2.Board);
            BlueprintResult built = s2.ExecuteBlueprintAt("barracks", empties2[0]);
            BlueprintPreview upBlocked = s2.PreviewBlueprint("barracks", startBarracks);
            BlueprintResult upExec = s2.ExecuteBlueprintAt("barracks", startBarracks);
            bool reverse = built.Ok && built.BaseCostCp == 1 && built.CostCp == 0
                && !upBlocked.Valid && upBlocked.Reason == BlueprintReasons.UsesExhausted
                && !upExec.Ok && upExec.Reason == BlueprintReasons.UsesExhausted
                && s2.Match.Cp == 3 && s2.Board.BuildingAt(startBarracks)?.Star == 1;

            // ---- 2CP 铁匠铺：新建与升星同价（首轮 1，次轮 2），1→2→3 ----
            ExpeditionBlueprints exp2 = ExpeditionBlueprints.NewExpedition(ctx.Planning.Blueprints);
            exp2.Grant("blacksmith");
            exp2.Equip(3, "blacksmith");
            CampaignSession sb = NewSession(ctx, ctx.Planning, 2026121712, false, exp2);
            List<int> eb = EmptyTiles(sb.Board);
            BlueprintPreview pB = sb.PreviewBlueprint("blacksmith", eb[0]);
            bool bBuild = pB.Valid && pB.IsBuild && pB.BaseCostCp == 2 && pB.Discount == 1 && pB.CostCp == 1;
            BlueprintResult rB = sb.ExecuteBlueprintAt("blacksmith", eb[0]);
            int bTile = eb[0];
            BoardBuilding bIdentity = sb.Board.BuildingAt(bTile);
            sb.EndPlanning();
            sb.BeginPlanning();
            BlueprintPreview pBU = sb.PreviewBlueprint("blacksmith", bTile);
            BlueprintResult rBU = sb.ExecuteBlueprintAt("blacksmith", bTile);
            bool bUp = rB.Ok && rB.CostCp == 1 && pBU.Valid && pBU.IsUpgrade
                && pBU.BaseCostCp == 2 && pBU.Discount == 0 && pBU.CostCp == 2
                && rBU.Ok && rBU.CostCp == 2 && rBU.ResultStar == 2
                && ReferenceEquals(sb.Board.BuildingAt(bTile), bIdentity) && sb.Match.Cp == 1;
            sb.EndPlanning();
            sb.BeginPlanning();
            BlueprintPreview pBU2 = sb.PreviewBlueprint("blacksmith", bTile);
            BlueprintResult rBU2 = sb.ExecuteBlueprintAt("blacksmith", bTile);
            bool bUp2 = pBU2.Valid && pBU2.CostCp == 2 && rBU2.Ok && rBU2.ResultStar == 3
                && ReferenceEquals(sb.Board.BuildingAt(bTile), bIdentity);

            // ---- 3CP 城镇大厅：新建与升星同价（首轮 2，次轮 3），1→2→3 ----
            ExpeditionBlueprints exp3 = ExpeditionBlueprints.NewExpedition(ctx.Planning.Blueprints);
            exp3.Grant("town_hall");
            exp3.Equip(3, "town_hall");
            CampaignSession sh = NewSession(ctx, ctx.Planning, 2026121713, false, exp3);
            List<int> eh = EmptyTiles(sh.Board);
            BlueprintPreview pH = sh.PreviewBlueprint("town_hall", eh[0]);
            bool hBuild = pH.Valid && pH.IsBuild && pH.BaseCostCp == 3 && pH.Discount == 1 && pH.CostCp == 2;
            BlueprintResult rH = sh.ExecuteBlueprintAt("town_hall", eh[0]);
            int hTile = eh[0];
            BoardBuilding hIdentity = sh.Board.BuildingAt(hTile);
            sh.EndPlanning();
            sh.BeginPlanning();
            BlueprintPreview pHU = sh.PreviewBlueprint("town_hall", hTile);
            BlueprintResult rHU = sh.ExecuteBlueprintAt("town_hall", hTile);
            bool hUp = rH.Ok && rH.CostCp == 2 && pHU.Valid && pHU.IsUpgrade
                && pHU.BaseCostCp == 3 && pHU.Discount == 0 && pHU.CostCp == 3
                && rHU.Ok && rHU.CostCp == 3 && rHU.ResultStar == 2
                && ReferenceEquals(sh.Board.BuildingAt(hTile), hIdentity);
            sh.EndPlanning();
            sh.BeginPlanning();
            BlueprintPreview pHU2 = sh.PreviewBlueprint("town_hall", hTile);
            BlueprintResult rHU2 = sh.ExecuteBlueprintAt("town_hall", hTile);
            bool hUp2 = pHU2.Valid && pHU2.CostCp == 3 && rHU2.Ok && rHU2.ResultStar == 3
                && ReferenceEquals(sh.Board.BuildingAt(hTile), hIdentity);

            report.Expect(upOk && blocked && up2Ok && maxZero && reverse && bBuild && bUp && bUp2
                && hBuild && hUp && hUp2,
                "[BP10] 新建与升星共享机会；升星同价（1/2/3CP 首轮 0/1/2 次轮 1/2/3），1→2→3 保身份，3★ 拒绝零扣费",
                $"farm={upOk}/{up.CostCp}->★{farm?.Star}/{up2Ok}/{up2.CostCp}->★{s.Board.BuildingAt(farmTile)?.Star} " +
                $"maxZero={maxZero} reverse={reverse} black={bBuild}/{bUp}/{bUp2} hall={hBuild}/{hUp}/{hUp2}");
        }

        // =================================================================
        // BP11：同种蓝图跨轮可建多座同名建筑
        // =================================================================
        private static void CheckBp11(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, ctx.Planning, 2026121711, false, null);
            List<int> empties = EmptyTiles(s.Board);
            BlueprintResult r1 = s.ExecuteBlueprintAt("barracks", empties[0]);
            s.EndPlanning();
            s.BeginPlanning();
            List<int> empties2 = EmptyTiles(s.Board);
            int cpBefore = s.Match.Cp;
            BlueprintResult r2 = s.ExecuteBlueprintAt("barracks", empties2[0]);
            int count = 0;
            foreach (BoardBuilding b in s.Board.Buildings)
                if (b.DefId == "barracks") count += 1;
            bool ok = r1.Ok && r2.Ok && r2.CostCp == 1 && s.Match.Cp == cpBefore - 1
                && s.Board.BuildingAt(empties[0])?.DefId == "barracks"
                && s.Board.BuildingAt(empties2[0])?.DefId == "barracks"
                && count == 3;
            report.Expect(ok, "[BP11] 同种蓝图跨轮可建多座同名建筑（限制的是装配种类不是建筑数量）",
                $"r1={r1.Ok} r2={r2.Ok}/{r2.CostCp} cp={cpBefore}->{s.Match.Cp} barracks={count}");
        }

        // =================================================================
        // BP12：3★ 封顶 / 错误目标 / 未装配禁止
        // =================================================================
        private static void CheckBp12(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, ctx.Planning, 2026121712, false, null);
            int farmTile = FindBuildingTile(s.Board, "farm");
            BlueprintResult up1 = s.ExecuteBlueprintAt("farm", farmTile);
            s.EndPlanning();
            s.BeginPlanning();
            BlueprintResult up2 = s.ExecuteBlueprintAt("farm", farmTile);
            s.EndPlanning();
            s.BeginPlanning();
            BlueprintPreview p3 = s.PreviewBlueprint("farm", farmTile);
            string before3 = CaptureState(s, "farm");
            s.Board.DrainEvents();
            BlueprintResult r3 = s.ExecuteBlueprintAt("farm", farmTile);
            bool maxOk = up1.Ok && up2.Ok && up1.ResultStar == 2 && up2.ResultStar == 3
                && !p3.Valid && p3.Reason == BlueprintReasons.MaxStar && p3.CurrentStar == 3 && p3.ResultStar == 3
                && !r3.Ok && r3.Reason == BlueprintReasons.MaxStar
                && before3 == CaptureState(s, "farm") && s.Board.DrainEvents().Count == 0
                && s.Board.BuildingAt(farmTile)?.Star == 3;

            int startBarracks = FindBuildingTile(s.Board, "barracks");
            BlueprintPreview wrong = s.PreviewBlueprint("farm", startBarracks);
            string beforeWrong = CaptureState(s, "farm");
            s.Board.DrainEvents();
            BlueprintResult wrongExec = s.ExecuteBlueprintAt("farm", startBarracks);
            bool wrongOk = !wrong.Valid && wrong.Reason == BlueprintReasons.WrongBuilding
                && !wrongExec.Ok && wrongExec.Reason == BlueprintReasons.WrongBuilding
                && beforeWrong == CaptureState(s, "farm") && s.Board.DrainEvents().Count == 0;

            CampaignSession s2 = NewSession(ctx, ctx.Planning, 2026121713, false, null);
            s2.Board.Blueprints.Grant("archery_range");
            int empty = FirstEmptyTile(s2.Board);
            BlueprintPreview ne = s2.PreviewBlueprint("archery_range", empty);
            string beforeNe = CaptureState(s2, "archery_range");
            s2.Board.DrainEvents();
            BlueprintResult neExec = s2.ExecuteBlueprintAt("archery_range", empty);
            bool neOk = !ne.Valid && ne.Reason == BlueprintReasons.NotEquipped
                && !neExec.Ok && neExec.Reason == BlueprintReasons.NotEquipped
                && beforeNe == CaptureState(s2, "archery_range") && s2.Board.DrainEvents().Count == 0;
            report.Expect(maxOk && wrongOk && neOk,
                "[BP12] 3★ 封顶 / 错误目标 / 未装配禁止（全部零扣费、零扣次、零棋盘变化）",
                $"max={maxOk}/{r3.Reason} wrong={wrongOk}/{wrongExec.Reason} notEquipped={neOk}/{neExec.Reason}");
        }

        // =================================================================
        // BP13：预览无副作用，连续预览结果稳定
        // =================================================================
        private static void CheckBp13(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, ctx.Planning, 2026121714, false, null);
            int farmTile = FindBuildingTile(s.Board, "farm");
            int empty = FirstEmptyTile(s.Board);
            string before = CaptureState(s, "barracks", "farm", "watchtower");
            s.Board.DrainEvents();
            BlueprintPreview b1 = s.PreviewBlueprint("barracks", empty);
            BlueprintPreview b2 = s.PreviewBlueprint("barracks", empty);
            BlueprintPreview b3 = s.PreviewBlueprint("barracks", empty);
            BlueprintPreview u1 = s.PreviewBlueprint("farm", farmTile);
            BlueprintPreview u2 = s.PreviewBlueprint("farm", farmTile);
            string keyB = PreviewKey(b1);
            string keyU = PreviewKey(u1);
            bool stable = keyB == PreviewKey(b2) && keyB == PreviewKey(b3)
                && keyU == PreviewKey(u2) && b1.Valid && b1.IsBuild && b1.CostCp == 0
                && u1.Valid && u1.IsUpgrade && u1.CurrentStar == 1 && u1.ResultStar == 2
                && u1.CostCp == 0 && u1.UsesRemainingAfter == 0;
            bool clean = before == CaptureState(s, "barracks", "farm", "watchtower")
                && s.Board.DrainEvents().Count == 0;
            report.Expect(stable && clean,
                "[BP13] 预览无副作用，连续预览结果稳定（CP / 次数 / 棋盘 / 事件全不变）",
                $"stable={stable} clean={clean} build={b1.CostCp}/{b1.UsesRemaining} upgrade={u1.CostCp}/{u1.ResultStar}");
        }

        // =================================================================
        // BP14：过期预览正式执行重新核实
        // =================================================================
        private static void CheckBp14(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, ctx.Planning, 2026121715, false, null);
            List<int> empties = EmptyTiles(s.Board);
            int tile = empties[0];
            BlueprintPreview stale = s.PreviewBlueprint("barracks", tile);
            BlueprintResult other = s.ExecuteBlueprintAt("farm", tile);
            int cpBefore = s.Match.Cp;
            string before = CaptureState(s, "barracks", "farm");
            s.Board.DrainEvents();
            BlueprintResult exec = s.ExecuteBlueprintAt("barracks", tile);
            string after = CaptureState(s, "barracks", "farm");
            bool ok = stale.Valid && stale.IsBuild && other.Ok && other.Action == "build"
                && !exec.Ok && exec.Reason == BlueprintReasons.WrongBuilding
                && before == after && s.Board.DrainEvents().Count == 0
                && s.Match.Cp == cpBefore && s.Board.BlueprintUsesRemaining("barracks") == 1
                && s.Board.BuildingAt(tile)?.DefId == "farm";
            report.Expect(ok, "[BP14] 过期预览正式执行重新核实：目标格已变 → wrong_building 且零扣费",
                $"stale={stale.Reason} other={other.Ok} exec={exec.Reason} cp={s.Match.Cp} " +
                $"uses={s.Board.BlueprintUsesRemaining("barracks")}");
        }

        // =================================================================
        // BP15：非法执行零扣费、零扣次、零棋盘污染
        // =================================================================
        private static void CheckBp15(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, ctx.Planning, 2026121716, false, null);
            int farmTile = FindBuildingTile(s.Board, "farm");
            int barracksTile = FindBuildingTile(s.Board, "barracks");
            List<int> empties = EmptyTiles(s.Board);
            int empty = empties[0];
            ExpectRejected(report, s, "", empty, BlueprintReasons.EmptySlot, "BP15", "空槽", "");
            ExpectRejected(report, s, "no_such_blueprint", empty, BlueprintReasons.UnknownBlueprint,
                "BP15", "未知蓝图", "farm");
            ExpectRejected(report, s, "archery_range", empty, BlueprintReasons.NotOwned,
                "BP15", "未拥有", "archery_range");
            s.Board.Blueprints.Grant("archery_range");
            ExpectRejected(report, s, "archery_range", empty, BlueprintReasons.NotEquipped,
                "BP15", "未装配", "archery_range");
            ExpectRejected(report, s, "farm", barracksTile, BlueprintReasons.WrongBuilding,
                "BP15", "错误建筑", "farm");
            ExpectRejected(report, s, "farm", 0, BlueprintReasons.IllegalTile, "BP15", "非法格(0)", "farm");
            ExpectRejected(report, s, "farm", 99999, BlueprintReasons.IllegalTile, "BP15", "非法格(99999)", "farm");

            BlueprintResult used = s.ExecuteBlueprintAt("farm", empty);
            ExpectRejected(report, s, "farm", empties[1], BlueprintReasons.UsesExhausted,
                "BP15", "次数耗尽", "farm");

            CampaignSession s2 = NewSession(ctx, ctx.Planning, 2026121717, false, null);
            int farmTile2 = FindBuildingTile(s2.Board, "farm");
            s2.Board.SetBuildingStarForCheck(farmTile2, 3);
            ExpectRejected(report, s2, "farm", farmTile2, BlueprintReasons.MaxStar,
                "BP15", "3★ 封顶", "farm");

            CampaignSession s3 = NewSession(ctx, ctx.Planning, 2026121718, false, null, false);
            ExpectRejected(report, s3, "farm", FirstEmptyTile(s3.Board), BlueprintReasons.NotPlanning,
                "BP15", "非规划阶段", "farm");

            bool allZero = used.Ok;
            report.Expect(allZero, "[BP15] 非法执行零扣费、零扣次、零棋盘污染（逐项状态快照相等且无棋盘事件）",
                $"used={used.Ok} cases=empty/unknown/notOwned/notEquipped/wrongTile/illegalTile/" +
                $"usesExhausted/maxStar/notPlanning");
        }

        // =================================================================
        // BP16：蓝图使用后真实普通打牌可用 CP 同步变化
        // =================================================================
        private static void CheckBp16(CheckReport report, Ctx ctx)
        {
            ExpeditionBlueprints exp = ExpeditionBlueprints.NewExpedition(ctx.Planning.Blueprints);
            exp.Grant("blacksmith");
            exp.Equip(3, "blacksmith");
            CampaignSession s = NewSession(ctx, ctx.Planning, 2026121719, true, exp);
            int cp0 = s.Match.Cp;
            int hand0 = s.Match.Hand.Count;
            int empty = FirstEmptyTile(s.Board);
            BlueprintResult bp = s.ExecuteBlueprintAt("blacksmith", empty);
            int cp1 = s.Match.Cp;
            int barracksTile = FindBuildingTile(s.Board, "barracks");
            PlayResult card = s.PlayCardAt("attack_infantry", barracksTile);
            int cp2 = s.Match.Cp;
            bool ok = cp0 == 3 && hand0 == 5 && bp.Ok && bp.CostCp == 1 && cp1 == 2
                && card.Ok && card.Produced > 0 && cp2 == 1 && s.Match.Hand.Count == 4
                && s.Board.BlueprintUsesRemaining("blacksmith") == 0;
            report.Expect(ok, "[BP16] 蓝图使用后真实普通打牌可用 CP 同步变化（3→2→1，同一 CP 池）",
                $"cp={cp0}->{cp1}->{cp2} hand={hand0}->{s.Match.Hand.Count} card={card.Ok}/{card.Produced}");
        }

        // =================================================================
        // BP17：先打普通牌后蓝图正确判定 CP 不足
        // =================================================================
        private static void CheckBp17(CheckReport report, Ctx ctx)
        {
            ExpeditionBlueprints exp = ExpeditionBlueprints.NewExpedition(ctx.Planning.Blueprints);
            exp.Grant("blacksmith");
            exp.Equip(3, "blacksmith");
            CampaignSession s = NewSession(ctx, ctx.Planning, 2026121720, true, exp);
            int barracksTile = FindBuildingTile(s.Board, "barracks");
            int played = 0;
            // CAMP_REFORGE_04：本检查验证"普通牌花光 CP 后蓝图判 no_cp"，不是行动经济；
            // 补 2 次额外行动，让同一座兵营在同一轮打满 3 张普通牌（正式规则的 GrantBuildingActions）。
            s.Board.GrantBuildingActions(barracksTile, 2);
            for (int i = 0; i < 3; i++)
            {
                PlayResult r = s.PlayCardAt("attack_infantry", barracksTile);
                if (r.Ok) played += 1;
            }
            bool spent = played == 3 && s.Match.Cp == 0 && s.Match.Hand.Count == 2;
            int empty = FirstEmptyTile(s.Board);
            BlueprintPreview p = s.PreviewBlueprint("blacksmith", empty);
            bool previewNoCp = !p.Valid && p.Reason == BlueprintReasons.NoCp && p.CostCp == 1
                && p.CpNow == 0 && p.UsesRemaining == 1 && p.UsesRemainingAfter == 1;
            ExpectRejected(report, s, "blacksmith", empty, BlueprintReasons.NoCp, "BP17", "普通牌花光 CP 后蓝图", "blacksmith");
            bool stateOk = s.Match.Cp == 0 && s.Match.Hand.Count == 2
                && s.Board.BlueprintUsesRemaining("blacksmith") == 1
                && s.Board.BuildingAt(empty) == null;
            report.Expect(spent && previewNoCp && stateOk,
                "[BP17] 先打普通牌后蓝图正确判定 CP 不足（预览 no_cp，执行零扣费/零扣次）",
                $"played={played} cp={s.Match.Cp} hand={s.Match.Hand.Count} preview={p.Reason}/{p.CostCp} " +
                $"uses={s.Board.BlueprintUsesRemaining("blacksmith")}");
        }

        // =================================================================
        // BP18：蓝图不改变普通牌堆及手牌数量
        // =================================================================
        private static void CheckBp18(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, ctx.Planning, 2026121721, true, null);
            int empty = FirstEmptyTile(s.Board);
            string before = PilesKey(s);
            int hand0 = s.Match.Hand.Count;
            int draw0 = s.Match.DrawPile.Count;
            int events0 = s.Match.DeckEvents.Count;
            int actions0 = s.Match.Actions.Count;
            BlueprintPreview p = s.PreviewBlueprint("barracks", empty);
            BlueprintResult r = s.ExecuteBlueprintAt("barracks", empty);
            BlueprintResult exhausted = s.ExecuteBlueprintAt("barracks", empty);
            string after = PilesKey(s);
            bool ok = p.Valid && r.Ok && !exhausted.Ok && before == after
                && hand0 == ctx.Planning.OpeningDraw && s.Match.Hand.Count == hand0
                && s.Match.DrawPile.Count == draw0 && s.Match.Discard.Count == 0
                && s.Match.Exhaust.Count == 0
                && s.Match.DeckEvents.Count == events0 && s.Match.Actions.Count == actions0;
            report.Expect(ok, "[BP18] 蓝图操作不改变普通牌堆及手牌数量（不进抽牌/弃牌/废除堆）",
                $"before={before} after={after} hand={hand0}->{s.Match.Hand.Count} draw={draw0}->{s.Match.DrawPile.Count}");
        }

        // =================================================================
        // BP19：新遭遇首轮减费与使用次数正确重置
        // =================================================================
        private static void CheckBp19(CheckReport report, Ctx ctx)
        {
            RunState run = RunState.Create(ctx.RunCfg, ctx.Planning, ctx.Levels, ctx.Scrolls, ctx.Events, 2026121722);
            run.Blueprints.Grant("blacksmith");
            run.Blueprints.Equip(3, "blacksmith");
            CampaignSession s1 = NewSession(ctx, ctx.Planning, 2026121723, false, run.Blueprints);
            int e1 = FirstEmptyTile(s1.Board);
            BlueprintPreview p1 = s1.PreviewBlueprint("blacksmith", e1);
            BlueprintResult r1 = s1.ExecuteBlueprintAt("blacksmith", e1);
            s1.EndPlanning();
            s1.BeginPlanning();
            int e1b = FirstEmptyTile(s1.Board);
            BlueprintPreview p1b = s1.PreviewBlueprint("blacksmith", e1b);
            bool encounter1 = p1.Valid && p1.FirstRound && p1.CostCp == 1 && p1.UsesRemaining == 1
                && r1.Ok && r1.CostCp == 1 && r1.CpAfter == 2
                && p1b.Valid && !p1b.FirstRound && p1b.CostCp == 2 && p1b.UsesRemaining == 1;

            CampaignSession s2 = NewSession(ctx, ctx.Planning, 2026121724, false, run.Blueprints);
            int e2 = FirstEmptyTile(s2.Board);
            BlueprintPreview p2 = s2.PreviewBlueprint("blacksmith", e2);
            BlueprintResult r2 = s2.ExecuteBlueprintAt("blacksmith", e2);
            bool encounter2 = p2.Valid && p2.FirstRound && p2.CostCp == 1 && p2.UsesRemaining == 1
                && s2.Match.PlanningIndex == 1 && r2.Ok && r2.CostCp == 1 && r2.CpAfter == 2
                && s2.Board.BlueprintUsesRemaining("blacksmith") == 0
                && s2.Board.BlueprintUsesRemaining("barracks") == 1
                && s2.Board.BlueprintUsesRemaining("farm") == 1
                && s2.Board.BlueprintUsesRemaining("watchtower") == 1;
            report.Expect(encounter1 && encounter2,
                "[BP19] 新遭遇首轮减费与使用次数正确重置（每场遭遇首轮 2CP→1，次轮恢复 2CP）",
                $"enc1={p1.CostCp}/{p1.UsesRemaining}->{p1b.CostCp}/{p1b.UsesRemaining} " +
                $"enc2={p2.CostCp}/{p2.UsesRemaining} exec={r2.Ok}/{r2.CostCp}");
        }

        // =================================================================
        // BP20：旧 build 卡与旧正式营地正常回归
        // =================================================================
        private static void CheckBp20(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, ctx.Planning, 2026121725, true, null);
            int startFarm = FindBuildingTile(s.Board, "farm");
            int startBarracks = FindBuildingTile(s.Board, "barracks");
            int startTower = FindBuildingTile(s.Board, "watchtower");
            int startCount = s.Board.Buildings.Count;
            List<int> empties = EmptyTiles(s.Board);
            BlueprintResult bp = s.ExecuteBlueprintAt("barracks", empties[0]);
            bool bpUsed = bp.Ok && s.Board.BlueprintUsesRemaining("barracks") == 0;
            int cp0 = s.Match.Cp;
            // CAMP_REFORGE_06A：普通建造牌不在正式起手 —— 专项夹具显式授予测试牌，不污染正式牌组。
            int hand0 = s.Match.Hand.Count;
            s.Match.AddToHand(s.Match.NewInstance("build_barracks", 1, false, false));
            int handWithBuild = s.Match.Hand.Count;
            PlayResult oldCard = s.PlayCardAt("build_barracks", empties[1]);
            BoardBuilding placed = s.Board.BuildingAt(empties[1]);
            bool oldBuild = oldCard.Ok && oldCard.Tile == empties[1] && placed != null
                && placed.DefId == "barracks" && placed.Star == 1 && placed.Source == "build"
                && s.Match.Cp == cp0 - 1 && s.Match.Hand.Count == handWithBuild - 1
                && s.Board.BlueprintUsesRemaining("barracks") == 0
                && s.Board.BlueprintUsesRemaining("farm") == 1
                && s.Board.BlueprintUsesRemaining("watchtower") == 1;
            ProductionPreview preview = s.Board.PreviewProduction("attack_infantry", empties[1]);
            PlayResult attack = s.PlayCardAt("attack_infantry", empties[1]);
            bool oldProduction = preview.Valid && preview.Complete && preview.Rows.Count > 0
                && attack.Ok && attack.Produced > 0 && s.Match.Cp == cp0 - 2
                && s.Match.Hand.Count == handWithBuild - 2;
            bool campOk = s.Board.Arena.ColumnCount == 5 && s.Board.Arena.RowCount == 2
                && s.Board.Arena.TileCount == Grid9Topology.CellCount
                && ctx.Planning.Cols == 5 && ctx.Planning.Rows == 2
                && startCount == 3 && s.Board.Buildings.Count == 5
                && s.Board.BuildingAt(startFarm)?.DefId == "farm"
                && s.Board.BuildingAt(startBarracks)?.DefId == "barracks"
                && s.Board.BuildingAt(startTower)?.DefId == "watchtower";
            report.Expect(bpUsed && oldBuild && oldProduction && campOk,
                "[BP20] 旧 build 卡与九格正式营地正常回归（旧卡不被蓝图次数限制、不消耗蓝图机会、旧生产可用）",
                $"bp={bpUsed} oldCard={oldBuild} cp={cp0}->{s.Match.Cp} hand={hand0}->{handWithBuild}->{s.Match.Hand.Count} " +
                $"preview={preview.Valid}/{preview.Rows.Count} attack={attack.Produced} buildings={s.Board.Buildings.Count}");
        }

        // =================================================================
        // 辅助
        // =================================================================
        private static void ExpectRejected(CheckReport report, CampaignSession session, string blueprintId,
            int tile, string expectedReason, string tag, string label, string watchBlueprint)
        {
            string[] watch = string.IsNullOrEmpty(watchBlueprint) ? new string[0] : new[] { watchBlueprint };
            string before = CaptureState(session, watch);
            session.Board.DrainEvents();
            BlueprintResult r = session.ExecuteBlueprintAt(blueprintId, tile);
            string after = CaptureState(session, watch);
            int events = session.Board.DrainEvents().Count;
            bool ok = !r.Ok && string.Equals(r.Reason, expectedReason, StringComparison.Ordinal)
                && before == after && events == 0;
            report.Expect(ok, $"[{tag}] 非法执行 {label}：零扣费 / 零扣次 / 零棋盘污染",
                ok ? $"reason={r.Reason}" : $"reason={r.Reason} want={expectedReason} events={events} changed={before != after}");
        }

        private static string CaptureState(CampaignSession s, params string[] watchBlueprints)
        {
            BoardSession board = s.Board;
            PlanningMatch m = s.Match;
            var sb = new StringBuilder();
            sb.Append("cp=").Append(m.Cp).Append(';');
            sb.Append("plan=").Append(m.PlanningIndex).Append(';');
            sb.Append("hand=").Append(m.Hand.Count).Append(';');
            sb.Append("draw=").Append(m.DrawPile.Count).Append(';');
            sb.Append("disc=").Append(m.Discard.Count).Append(';');
            sb.Append("exh=").Append(m.Exhaust.Count).Append(';');
            sb.Append("pow=").Append(m.PowerZone.Count).Append(';');
            sb.Append("dev=").Append(m.DeckEvents.Count).Append(';');
            sb.Append("act=").Append(m.Actions.Count).Append(';');
            sb.Append("src=").Append(m.HandSources.Count).Append(';');
            sb.Append("army=").Append(m.Army.Count).Append(';');
            sb.Append("planb=").Append(m.Buildings.Count).Append(';');
            var buildings = new List<BoardBuilding>(board.Buildings);
            buildings.Sort((a, b) => a.Tile.CompareTo(b.Tile));
            for (int i = 0; i < buildings.Count; i++)
            {
                BoardBuilding b = buildings[i];
                sb.Append($"b{b.Tile}:{b.DefId}:{b.Star}:{b.Source};");
            }
            for (int i = 0; i < watchBlueprints.Length; i++)
            {
                string id = watchBlueprints[i];
                sb.Append($"u{id}={board.BlueprintUsesRemaining(id)};");
            }
            return sb.ToString();
        }

        private static string PilesKey(CampaignSession s)
        {
            PlanningMatch m = s.Match;
            var sb = new StringBuilder();
            sb.Append("hand=").Append(m.Hand.Count).Append(';');
            for (int i = 0; i < m.Hand.Count; i++) sb.Append("h:").Append(m.Hand[i].Token).Append(';');
            sb.Append("draw=").Append(m.DrawPile.Count).Append(';');
            sb.Append("disc=").Append(m.Discard.Count).Append(';');
            sb.Append("exh=").Append(m.Exhaust.Count).Append(';');
            sb.Append("pow=").Append(m.PowerZone.Count).Append(';');
            sb.Append("dev=").Append(m.DeckEvents.Count).Append(';');
            sb.Append("act=").Append(m.Actions.Count).Append(';');
            sb.Append("src=").Append(m.HandSources.Count).Append(';');
            return sb.ToString();
        }

        private static string PreviewKey(BlueprintPreview p)
        {
            return $"{p.Valid}|{p.Reason}|{p.BlueprintId}|{p.Slot}|{p.Tile}|{p.Action}|" +
                   $"{p.CurrentStar}|{p.ResultStar}|{p.BaseCostCp}|{p.Discount}|{p.CostCp}|" +
                   $"{p.CpNow}|{p.CpAfter}|{p.UsesRemaining}|{p.UsesRemainingAfter}|{p.FirstRound}";
        }

        private static bool SlotsEqual(ExpeditionBlueprints bp, params string[] want)
        {
            if (bp == null || bp.Slots.Count != want.Length) return false;
            for (int i = 0; i < want.Length; i++)
            {
                if (!string.Equals(bp.Slots[i], want[i], StringComparison.Ordinal)) return false;
            }
            return true;
        }

        private static string SlotsText(ExpeditionBlueprints bp)
        {
            if (bp == null) return "";
            return string.Join(",", bp.Slots).Replace(",,", ",-,");
        }

        private static List<int> EmptyTiles(BoardSession board)
        {
            var list = board.EmptyTiles();
            list.Sort((a, b) => board.Arena.OrderOf(a).CompareTo(board.Arena.OrderOf(b)));
            return list;
        }

        private static int FirstEmptyTile(BoardSession board)
        {
            List<int> empties = EmptyTiles(board);
            return empties.Count > 0 ? empties[0] : 0;
        }

        private static int FindBuildingTile(BoardSession board, string defId)
        {
            foreach (BoardBuilding b in board.Buildings)
            {
                if (string.Equals(b.DefId, defId, StringComparison.Ordinal)) return b.Tile;
            }
            return 0;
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

        private static CampaignSession NewSession(Ctx ctx, PlanningConfig planning, int seed,
            bool openingHand, ExpeditionBlueprints blueprints, bool begin = true)
        {
            _ = openingHand;   // CAMP_REFORGE_06A：固定起手脚本已解除，首轮统一从洗好的抽牌堆真随机抽 opening_draw 张
            BattleArena arena = BattleArena.FromDict(ctx.LevelDict, ctx.ShellDict, ctx.LayoutDict,
                ctx.EncounterDict, ctx.Units, ctx.TuningDict);
            var session = new CampaignSession(ctx.Units, ctx.Rules, planning, arena, seed, false,
                -1.0, -1.0, ctx.TuningDict, ctx.Statuses, null, ctx.Catalog, null, -1.0);
            if (blueprints != null) session.ApplyRunBlueprints(blueprints);
            if (begin) session.BeginPlanning();
            return session;
        }
    }
}
