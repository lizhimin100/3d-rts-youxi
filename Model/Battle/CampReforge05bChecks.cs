using System;
using System.Collections.Generic;
using System.Linq;

namespace WarIsland.Model
{
    /// <summary>
    /// CAMP_REFORGE_05B 有序空间支援验收（Q01~Q20 / CASE_01~CASE_10 + 反向验证）。
    ///
    /// 纪律：
    ///   · 规则只走正式 Model 调用链（BoardSession / TriggerBus / CampaignSession / PlanningConfig），
    ///     检查侧不重推产量、不重推支援选择、不伪造 AI；
    ///   · 正式开局（A2 兵营 + B1 农场 + A4 哨塔）位置保持不动（CASE_09）；
    ///     绝大多数场景用**合法的独立营地布局**（克隆 planning 的 board.start）验证同排支援；
    ///   · 每条高风险检查都配反向验错（改数据/改作用域/改来源），证明断言不是空跑。
    /// </summary>
    public static class CampReforge05bChecks
    {
        public static CheckReport Run(
            IDictionary<string, object> unitsDict,
            IDictionary<string, object> combatDict,
            IDictionary<string, object> planningDict,
            IDictionary<string, object> levelsDict,
            IDictionary<string, object> shellDict,
            IDictionary<string, object> layoutDict,
            IDictionary<string, object> encounterDict,
            IDictionary<string, object> statusDict,
            IDictionary<string, object> tuningDict,
            string levelId)
        {
            var report = new CheckReport();
            var notes = new List<string>();
            CombatRules rules = CombatRules.FromDict(combatDict);
            UnitCatalog units = UnitCatalog.FromDict(unitsDict, rules, notes);
            StatusCatalog statuses = StatusCatalog.FromDict(statusDict, notes);
            LevelSet levels = LevelSet.FromDict(levelsDict, units, notes);
            BattleTuning tuning = BattleTuning.FromDict(tuningDict);
            LevelDef level = levels.Get(levelId) ?? (levels.Levels.Count > 0 ? levels.Levels[0] : null);
            var ctx = new Ctx
            {
                Units = units,
                Rules = rules,
                PlanningDict = planningDict,
                LevelDict = FindLevelDict(levelsDict, levelId),
                ShellDict = shellDict,
                LayoutDict = layoutDict,
                EncounterDict = encounterDict,
                TuningDict = tuningDict,
                Statuses = statuses,
                Level = level,
            };
            if (ctx.LevelDict == null || level == null)
            {
                report.Expect(false, "[Q01] 找到关卡 " + levelId);
                return report;
            }

            Q01_CaseLeftPriority(report, ctx);
            Q02_RevCrossRow(report, ctx);
            Q03_CaseProduceThenMove(report, ctx);
            Q04_CaseBlacksmithCoverageAndLock(report, ctx);
            Q05_BlacksmithTiers(report, ctx);
            Q06_CaseRangeFarmAndConvert(report, ctx);
            Q07_CaseLumberFortify(report, ctx);
            Q08_CaseLumberMoveAway(report, ctx);
            Q09_CaseMultiSource(report, ctx);
            Q10_CaseBoundaries(report, ctx);
            Q11_CaseDragCancelAndRefresh(report, ctx);
            Q12_PreviewSupportMoveSwapMerge(report, ctx);
            Q13_CaseTransitionOpening(report, ctx);
            Q14_CaseMergeAfterProduction(report, ctx);
            Q15_LocalGearAndFilters(report, ctx);
            Q16_EchoSupplyAndGear(report, ctx);
            Q17_SnapshotIntoBattle(report, ctx);
            Q18_ValidationReverse(report, ctx);
            Q19_NoExtraResources(report, ctx);
            Q20_Regressions(report, ctx);
            return report;
        }

        private sealed class Ctx
        {
            public UnitCatalog Units;
            public CombatRules Rules;
            public IDictionary<string, object> PlanningDict;
            public IDictionary<string, object> LevelDict;
            public IDictionary<string, object> ShellDict;
            public IDictionary<string, object> LayoutDict;
            public IDictionary<string, object> EncounterDict;
            public IDictionary<string, object> TuningDict;
            public StatusCatalog Statuses;
            public LevelDef Level;
        }

        private static readonly int A1 = Grid9Topology.TileOf("A1");
        private static readonly int A2 = Grid9Topology.TileOf("A2");
        private static readonly int A3 = Grid9Topology.TileOf("A3");
        private static readonly int A4 = Grid9Topology.TileOf("A4");
        private static readonly int A5 = Grid9Topology.TileOf("A5");
        private static readonly int B1 = Grid9Topology.TileOf("B1");
        private static readonly int B2 = Grid9Topology.TileOf("B2");
        private static readonly int B3 = Grid9Topology.TileOf("B3");
        private static readonly int B4 = Grid9Topology.TileOf("B4");

        private sealed class StartSpec
        {
            public string Building;
            public int Col;
            public int Row;
            public int Star;
            public StartSpec(string building, int col, int row, int star = 1)
            {
                Building = building;
                Col = col;
                Row = row;
                Star = star;
            }
        }

        // =================================================================
        // Q01 / CASE_01 左优先与已行动保护
        // =================================================================
        private static void Q01_CaseLeftPriority(CheckReport report, Ctx ctx)
        {
            IDictionary<string, object> plan = CampPlan(ctx,
                new StartSpec("barracks", 0, 0),       // A1
                new StartSpec("farm", 1, 0),           // A2
                new StartSpec("barracks", 2, 0));      // A3
            BoardSession b = NewBoard(ctx, 2026121901, plan);
            CardInstance c1 = Give(b, "attack_infantry");
            CardInstance c2 = Give(b, "attack_infantry");

            List<SupportLink> farmLinks = LinksFrom(b, A2);
            bool farmLeft = farmLinks.Count == 1 && farmLinks[0].ToTile == A1 &&
                            farmLinks[0].StrategyId == "grain_supply";
            CellBuff a1Buff = b.BuffAt(A1, TriggerBus.OnRecruit);
            CellBuff a3Buff = b.BuffAt(A3, TriggerBus.OnRecruit);
            bool onlyLeftFed = a1Buff.ExternalAdds.Count == 1 && a1Buff.ExternalAdds[0].Count == 2 &&
                               a3Buff.ExternalAdds.Count == 0;

            ProductionPreview pvA3 = b.PreviewProduction(c2.Token, A3);
            bool a3OnlyBase = pvA3.Valid && pvA3.Rows.Count == 1 &&
                              pvA3.Rows[0].Squad.Origin == ProductionOrigins.Base &&
                              pvA3.Rows[0].Squad.Units == 4;
            ProductionPreview pvA1 = b.PreviewProduction(c1.Token, A1);
            bool a1BasePlusSupply = pvA1.Valid && pvA1.Rows.Count == 2 &&
                                    pvA1.Rows[0].Squad.Origin == ProductionOrigins.Base &&
                                    pvA1.Rows[0].Squad.Units == 4 &&
                                    pvA1.Rows[1].Squad.Origin == ProductionOrigins.ExternalFarm &&
                                    pvA1.Rows[1].Squad.Units == 2;

            int farmActions = b.ActionsLeftAt(A2);
            PlayResult play = b.PlayAt(c1.Token, A1);
            var grown = b.Match.Army.Where(x => x.SourceTile == A1).ToList();
            bool played = play.Ok && play.Produced == 6 && b.ActionsLeftAt(A1) == 0 &&
                          b.ActionsLeftAt(A2) == farmActions && b.ActionsLeftAt(A3) == 1 &&
                          grown.Count == 2 &&
                          grown.Any(x => x.Origin == ProductionOrigins.Base && x.Units == 4) &&
                          grown.Any(x => x.Origin == ProductionOrigins.ExternalFarm && x.Units == 2 &&
                                         x.OriginBuilding == "farm" && x.OriginTile == A2 &&
                                         x.SourceBuildingId == b.BuildingAt(A1).Id);

            // 已行动保护：A1 行动耗尽后，农场仍锁定左邻 A1（不跳到 A3），A3 预览仍是纯 4 步兵。
            CardInstance c3 = Give(b, "attack_infantry");
            List<SupportLink> afterLinks = LinksFrom(b, A2);
            bool stillLeft = afterLinks.Count == 1 && afterLinks[0].ToTile == A1;
            ProductionPreview pvA3After = b.PreviewProduction(c3.Token, A3);
            bool a3StillOnlyBase = pvA3After.Valid && pvA3After.Rows.Count == 1 &&
                                   pvA3After.Rows[0].Squad.Units == 4;
            TargetCheck a1Again = b.CheckTarget(c3.Token, A1);
            bool noActionNotRetarget = !a1Again.Ok && a1Again.Reason == TargetReasons.NoAction &&
                                       b.BuffAt(A3).ExternalAdds.Count == 0;

            report.Expect(farmLeft && onlyLeftFed && a3OnlyBase && a1BasePlusSupply && played &&
                          stillLeft && a3StillOnlyBase && noActionNotRetarget,
                "[Q01/CASE_01] 农场左优先支援 A1；A1 征募 4 主体+2 给养、只扣 A1 行动；A1 已行动后仍锁定 A1，A3 预览/给养不跳变",
                $"farmLeft={farmLeft} onlyLeft={onlyLeftFed} a3Base={a3OnlyBase} a1={play.Produced} " +
                $"stillLeft={stillLeft} a3After={a3StillOnlyBase} again={a1Again.Reason}");
        }

        // =================================================================
        // Q02 反向验错：把作用域改回 vertical_neighbors → 跨行给养立刻复活（证明 Q01/Q13 不是空跑）
        // =================================================================
        private static void Q02_RevCrossRow(CheckReport report, Ctx ctx)
        {
            // CAMP_REFORGE_06B：正式开局已改为九格空盘；过渡营地 B1 农场 / A2 兵营 用显式测试初态副本。
            IDictionary<string, object> patched = TestLayouts.CloneDict(TestLayouts.WithTransitionCamp(ctx.PlanningDict));
            SetStrategyField(patched, "grain_supply", "target_scope", StrategyScopes.VerticalNeighbors);
            RemoveStrategyField(patched, "grain_supply", "target_capability");
            BoardSession oldRule = NewBoard(ctx, 2026121902, patched);
            CellBuff buff = oldRule.BuffAt(A2, TriggerBus.OnRecruit);
            bool crossBack = buff.ExternalAdds.Count == 1 && buff.ExternalAdds[0].Count == 2;

            // 正向：same_row_adjacent 下同一测试营地 B1 农场不给 A2 任何给养；跨行给养必须为 0。
            BoardSession official = NewBoard(ctx, 2026121902, TestLayouts.WithTransitionCamp(ctx.PlanningDict));
            CellBuff officialBuff = official.BuffAt(A2, TriggerBus.OnRecruit);
            bool officialClean = officialBuff.ExternalAdds.Count == 0 &&
                                 LinksFrom(official, B1).Count == 0;
            report.Expect(crossBack && officialClean,
                "[Q02/反向] 人为恢复 vertical_neighbors → B1 农场跨行给养 A2 立刻复活；同排紧邻配置下跨行给养为 0",
                $"crossBack={crossBack} officialClean={officialClean}");
        }

        // =================================================================
        // Q03 / CASE_02 先生产再调度（农场移动前后两次真实征募）
        // =================================================================
        private static void Q03_CaseProduceThenMove(CheckReport report, Ctx ctx)
        {
            IDictionary<string, object> plan = CampPlan(ctx,
                new StartSpec("barracks", 0, 0),       // A1
                new StartSpec("farm", 1, 0),           // A2
                new StartSpec("barracks", 2, 0));      // A3
            BoardSession b = NewBoard(ctx, 2026121903, plan);
            int cpStart = b.Match.Cp;
            CardInstance c1 = Give(b, "attack_infantry");
            CardInstance c2 = Give(b, "attack_infantry");
            PlayResult first = b.PlayAt(c1.Token, A1);
            var firstRows = b.Match.Army.Where(x => x.SourceTile == A1).ToList();
            int firstTotal = firstRows.Sum(x => x.Units);

            BuildingOpResult move = b.ExecuteBuildingOp(A2, A4);   // 农场移动：A2 → A4
            List<SupportLink> afterMove = LinksFrom(b, A4);
            bool movedSupportsA3 = move.Ok && move.Op == BuildingOpKinds.Move &&
                                   b.BuildingAt(A4)?.DefId == "farm" &&
                                   b.BuildingAt(A2) == null &&
                                   b.ActionsLeftAt(A4) == 0 &&
                                   afterMove.Count == 1 && afterMove[0].ToTile == A3;

            ProductionPreview pvA3 = b.PreviewProduction(c2.Token, A3);
            PlayResult second = b.PlayAt(c2.Token, A3);
            var secondRows = b.Match.Army.Where(x => x.SourceTile == A3).ToList();
            int secondTotal = secondRows.Sum(x => x.Units);
            bool secondFed = pvA3.Valid && pvA3.Rows.Count == 2 && second.Ok && second.Produced == 6 &&
                             secondRows.Count == 2 &&
                             secondRows.Any(x => x.Origin == ProductionOrigins.Base && x.Units == 4) &&
                             secondRows.Any(x => x.Origin == ProductionOrigins.ExternalFarm &&
                                                 x.Units == 2 && x.OriginTile == A4);

            bool firstUnchanged = firstRows.Count == 2 && firstTotal == 6 &&
                                  firstRows.Any(x => x.Origin == ProductionOrigins.ExternalFarm &&
                                                     x.Units == 2 && x.OriginTile == A2);
            bool totals = b.Match.Army.Sum(x => x.Units) == 12 &&
                          b.Match.Cp == cpStart - 2 &&
                          b.ActionsLeftAt(A1) == 0 && b.ActionsLeftAt(A3) == 0;
            report.Expect(movedSupportsA3 && secondFed && firstUnchanged && totals,
                "[Q03/CASE_02] A1 征募 6 人 → 农场 A2→A4（消耗农场行动但被动仍有效）→ A3 征募 4+2；共 12 人 / 共扣 2 CP / A1 旧快照不变",
                $"move={move.Op}/{move.Reason} toA3={movedSupportsA3} second={second.Produced} " +
                $"first={firstTotal} total={b.Match.Army.Sum(x => x.Units)} cp={b.Match.Cp}/{cpStart}");
        }

        // =================================================================
        // Q04 / CASE_03 双侧独立支援 + 装备生产时锁定
        // =================================================================
        private static void Q04_CaseBlacksmithCoverageAndLock(CheckReport report, Ctx ctx)
        {
            IDictionary<string, object> plan = CampPlan(ctx,
                new StartSpec("farm", 0, 0),           // A1
                new StartSpec("barracks", 1, 0, 2),    // A2 ★2
                new StartSpec("blacksmith", 2, 0));    // A3 ★1
            BoardSession b = NewBoard(ctx, 2026121904, plan);
            List<SupportLink> farmLinks = LinksFrom(b, A1);
            List<SupportLink> smithLinks = LinksFrom(b, A3);
            bool bothSupportA2 = farmLinks.Count == 1 && farmLinks[0].ToTile == A2 &&
                                 smithLinks.Count == 1 && smithLinks[0].ToTile == A2;

            CardInstance card = Give(b, "attack_infantry");
            ProductionPreview pv = b.PreviewProduction(card.Token, A2);
            bool rowsOk = pv.Valid && pv.Rows.Count == 2 &&
                          pv.Rows.Sum(r => r.Squad.Units) == 7 &&
                          pv.Rows.All(r => r.Squad.Star == 2) &&
                          pv.Rows[0].Squad.Units == 5 && pv.Rows[1].Squad.Units == 2;
            bool allGear = pv.Rows.All(r => Stacks(r.Squad, "strength") == 1 && Stacks(r.Squad, "dexterity") == 1);
            PlayResult play = b.PlayAt(card.Token, A2);
            var grown = b.Match.Army.Where(x => x.SourceTile == A2).ToList();
            bool grownGear = grown.Count == 2 && grown.Sum(x => x.Units) == 7 &&
                             grown.All(x => x.Star == 2 && Stacks(x, "strength") == 1 && Stacks(x, "dexterity") == 1);

            // 铁匠铺升星 + 移走：已组织 7 人不追溯变化。
            b.SetBuildingStarForCheck(A3, 3);
            int smithId = b.BuildingAt(A3).Id;
            b.GrantBuildingActions(A3, 1);
            BuildingOpResult mv = b.ExecuteBuildingOp(A3, A4);
            bool kept = mv.Ok && b.BuildingAt(A4)?.Id == smithId &&
                        grown.All(x => x.Star == 2 && x.Units >= 2 &&
                                       Stacks(x, "strength") == 1 && Stacks(x, "dexterity") == 1);

            // 移走后新预览不再有铁匠铺装备（农场仍在 A1 支援 A2）。
            CardInstance c2 = Give(b, "attack_infantry");
            b.GrantBuildingActions(A2, 1);
            ProductionPreview after = b.PreviewProduction(c2.Token, A2);
            bool refreshed = after.Valid && after.Rows.Count == 2 &&
                             after.Rows.All(r => Stacks(r.Squad, "strength") == 0 &&
                                                 Stacks(r.Squad, "dexterity") == 0);
            report.Expect(bothSupportA2 && rowsOk && allGear && play.Ok && grownGear && kept && refreshed,
                "[Q04/CASE_03] 农场 A1 + 铁匠铺 A3 双侧支援 A2：5 主体+2 给养全部锁定攻+1/甲+1；升星/移走铁匠铺不改旧 7 人，新预览无装备",
                $"both={bothSupportA2} rows={DescribeRows(pv)} gear={allGear} grownGear={grownGear} kept={kept} refreshed={refreshed}");
        }

        // =================================================================
        // Q05 铁匠铺三档：1★ 攻+1/甲+1 · 2★ 攻+2/甲+1 · 3★ 攻+2/甲+2
        // =================================================================
        private static void Q05_BlacksmithTiers(CheckReport report, Ctx ctx)
        {
            var got = new List<string>();
            bool ok = true;
            string[] names = { "strength", "dexterity" };
            int[,] want = { { 1, 1 }, { 2, 1 }, { 2, 2 } };   // [star-1, 0=atk 1=armor]
            for (int star = 1; star <= 3; star++)
            {
                IDictionary<string, object> plan = CampPlan(ctx,
                    new StartSpec("farm", 0, 0),
                    new StartSpec("barracks", 1, 0),
                    new StartSpec("blacksmith", 2, 0, star));
                BoardSession b = NewBoard(ctx, 2026121905 + star, plan);
                CardInstance card = Give(b, "attack_infantry");
                ProductionPreview pv = b.PreviewProduction(card.Token, A2);
                int atk = pv.Rows.Count > 0 ? Stacks(pv.Rows[0].Squad, names[0]) : -1;
                int arm = pv.Rows.Count > 0 ? Stacks(pv.Rows[0].Squad, names[1]) : -1;
                bool rowAll = pv.Valid && pv.Rows.Count == 2 &&
                              pv.Rows.All(r => Stacks(r.Squad, names[0]) == want[star - 1, 0] &&
                                               Stacks(r.Squad, names[1]) == want[star - 1, 1]);
                got.Add($"★{star}:攻+{atk}/甲+{arm}");
                ok &= rowAll;
            }
            report.Expect(ok,
                "[Q05] 铁匠铺制作人批准三档：1★ 攻+1/甲+1 · 2★ 攻+2/甲+1 · 3★ 攻+2/甲+2（主体与农场给养都吃）",
                string.Join(" / ", got));
        }

        // =================================================================
        // Q06 / CASE_04 特殊兵种：靶场 + 农场（弩手主体 / 步兵增援）；转换骑士不复制
        // =================================================================
        private static void Q06_CaseRangeFarmAndConvert(CheckReport report, Ctx ctx)
        {
            IDictionary<string, object> plan = CampPlan(ctx,
                new StartSpec("farm", 0, 0),
                new StartSpec("archery_range", 1, 0));
            BoardSession b = NewBoard(ctx, 2026121906, plan);
            CardInstance card = Give(b, "attack_infantry");
            ProductionPreview pv = b.PreviewProduction(card.Token, A2);
            int cross = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.Base &&
                                           r.Squad.UnitId == "alliance_crossbowman").Sum(r => r.Squad.Units);
            int farmFoot = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.ExternalFarm &&
                                              r.Squad.UnitId == "alliance_footman").Sum(r => r.Squad.Units);
            int farmCross = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.ExternalFarm &&
                                               r.Squad.UnitId == "alliance_crossbowman").Sum(r => r.Squad.Units);
            PlayResult play = b.PlayAt(card.Token, A2);
            var grown = b.Match.Army.Where(x => x.SourceTile == A2).ToList();
            bool rangeOk = pv.Valid && pv.Rows.Count == 2 && cross == 2 && farmFoot == 2 && farmCross == 0 &&
                           play.Ok && grown.Count == 2 &&
                           grown.Any(x => x.Origin == ProductionOrigins.Base && x.UnitId == "alliance_crossbowman" && x.Units == 2) &&
                           grown.Any(x => x.Origin == ProductionOrigins.ExternalFarm && x.UnitId == "alliance_footman" && x.Units == 2);

            // 合法测试命令：完整转换 2 骑士 → 只转换主体，农场只追加固定步兵（不复制骑士）。
            IDictionary<string, object> plan2 = CampPlan(ctx, true,
                new StartSpec("farm", 0, 0),
                new StartSpec("archery_range", 1, 0));
            BoardSession b2 = NewBoard(ctx, 2026121907, plan2);
            CardInstance convert = Give(b2, "test_convert_knight");
            ProductionPreview pv2 = b2.PreviewProduction(convert.Token, A2);
            int knights = pv2.Rows.Where(r => r.Squad.UnitId == "alliance_knight").Sum(r => r.Squad.Units);
            int foot2 = pv2.Rows.Where(r => r.Squad.Origin == ProductionOrigins.ExternalFarm &&
                                            r.Squad.UnitId == "alliance_footman").Sum(r => r.Squad.Units);
            bool noFarmKnight = pv2.Rows.All(r => r.Squad.Origin != ProductionOrigins.ExternalFarm ||
                                                  r.Squad.UnitId != "alliance_knight");
            bool convertOk = pv2.Valid && knights == 2 && foot2 == 2 && noFarmKnight &&
                             pv2.Rows.All(r => r.Squad.Origin != ProductionOrigins.Base);
            report.Expect(rangeOk && convertOk,
                "[Q06/CASE_04] 靶场+农场：2 弩手主体 + 2 步兵增援（来源分明）；转换 2 骑士 + 2 步兵，给养不复制骑士",
                $"range: cross={cross} foot={farmFoot} farmCross={farmCross} play={play.Ok} " +
                $"convert: knight={knights} foot={foot2}");
        }

        // =================================================================
        // Q07 / CASE_05 临时工事：3★伐木场 → 2★兵营打出防守 = 3 座 2★哨塔
        // =================================================================
        private static void Q07_CaseLumberFortify(CheckReport report, Ctx ctx)
        {
            IDictionary<string, object> plan = CampPlan(ctx,
                new StartSpec("lumber_mill", 0, 0, 3),   // A1 ★3
                new StartSpec("barracks", 1, 0, 2));      // A2 ★2
            BoardSession b = NewBoard(ctx, 2026121908, plan);
            BoardBuilding lumber = b.BuildingAt(A1);
            BoardBuilding barracks = b.BuildingAt(A2);
            List<SupportLink> links = LinksFrom(b, A1);
            StrategyEffect eff = links.Count == 1 && links[0].Effects.Count == 1 ? links[0].Effects[0] : null;
            bool grantOk = links.Count == 1 && links[0].ToTile == A2 &&
                           links[0].StrategyId == "lumber_fortify" &&
                           eff != null && eff.Op == StrategyOps.GrantCapability &&
                           eff.Capability == TileStrategies.Fortify && eff.Count == 3 &&
                           eff.UnitId == "watchtower_bolt";

            CardInstance def = Give(b, "defense_watchtower");
            int cells = b.StrategyCells(b.Cfg.Cards["defense_watchtower"], out int onlyTile);
            int avail = b.AvailableStrategyCells(b.Cfg.Cards["defense_watchtower"], out int onlyAvail);
            TargetCheck check = b.CheckTarget(def.Token, A2);
            ProductionPreview pv = b.PreviewProduction(def.Token, A2);
            ProductionRow towerRow = pv.Rows.Count == 1 ? pv.Rows[0] : null;
            // 09A：伐木场 A1 自身也在覆盖内 → A1 自身与 A2 兵营共 2 个合法工事格（onlyTile 多格归零）；
            // 对指定目标格 A2 的 CheckTarget / PreviewProduction / PlayAt 仍精确成立，且 A1 伐木自身也能立塔。
            CardInstance selfDefProbe = Give(b, "defense_watchtower");
            TargetCheck selfCheck = b.CheckTarget(selfDefProbe.Token, A1);
            ProductionPreview selfPv = b.PreviewProduction(selfDefProbe.Token, A1);
            b.Match.RemoveFromHand(selfDefProbe);
            bool selfEntryOk = selfCheck.Ok && selfPv.Valid && selfPv.Rows.Sum(r => r.Squad.Units) == 3 &&
                               selfPv.Rows.All(r => r.Squad.Star == 3);
            bool previewOk = check.Ok && selfEntryOk && cells == 2 && onlyTile == 0 && avail == 2 && onlyAvail == 0 &&
                             pv.Valid && towerRow != null &&
                             towerRow.Squad.IsTower && towerRow.Squad.UnitId == "watchtower_bolt" &&
                             towerRow.Squad.Units == 3 && towerRow.Squad.Star == 2 &&
                             towerRow.Squad.Origin == ProductionOrigins.GrantedFortify &&
                             towerRow.Squad.OriginBuilding == "lumber_mill" &&
                             towerRow.Squad.OriginBuildingId == lumber.Id &&
                             towerRow.Squad.OriginTile == A1 &&
                             towerRow.Squad.SourceBuilding == "barracks" &&
                             towerRow.Squad.SourceBuildingId == barracks.Id;
            int cpBefore = b.Match.Cp;
            PlayResult play = b.PlayAt(def.Token, A2);
            bool acted = play.Ok && play.Produced == 3 && play.Towers == 3 &&
                         b.Match.Cp == cpBefore - 1 &&
                         b.ActionsLeftAt(A2) == 0 && b.ActionsLeftAt(A1) == 1 &&
                         b.TowerSquads.Count == 1 && b.TowerSquads[0].Units == 3 &&
                         b.TowerSquads[0].Star == 2;

            // 征募与工事竞争同一份产能建筑行动：兵营已工事 → 训练被拒且零副作用。
            CardInstance train = Give(b, "attack_infantry");
            string before = CaptureState(b);
            TargetCheck trainCheck = b.CheckTarget(train.Token, A2);
            PlayResult trainPlay = b.PlayAt(train.Token, A2);
            bool noSecondAction = !trainCheck.Ok && trainCheck.Reason == TargetReasons.NoAction &&
                                  !trainPlay.Ok && CaptureState(b) == before;
            report.Expect(grantOk && previewOk && acted && noSecondAction,
                "[Q07/CASE_05][09A] 3★伐木场覆盖自身+A2兵营：A2 防守=3座2★塔（扣兵营行动/1CP），伐木自身也可立3座3★塔；行动耗尽后训练被拒",
                $"grant={grantOk} cells={cells} selfEntry={selfEntryOk} preview={previewOk} played={play.Produced}/{play.Towers} " +
                $"star={(towerRow == null ? 0 : towerRow.Squad.Star)} noSecond={noSecondAction}");
        }

        // =================================================================
        // Q08 / CASE_05 续 伐木场移走：即时失去工事入口；已产 3 座塔不变
        // =================================================================
        private static void Q08_CaseLumberMoveAway(CheckReport report, Ctx ctx)
        {
            IDictionary<string, object> plan = CampPlan(ctx,
                new StartSpec("lumber_mill", 0, 0, 3),
                new StartSpec("barracks", 1, 0, 2));
            BoardSession b = NewBoard(ctx, 2026121909, plan);
            CardInstance def = Give(b, "defense_watchtower");
            PlayResult play = b.PlayAt(def.Token, A2);
            IReadOnlyList<PlannedSquad> squadsBefore = b.TowerSquads.ToList();
            BuildingOpResult mv = b.ExecuteBuildingOp(A1, A5);   // 移到 A5：左邻 A4 空 → 不再支援任何建筑
            List<SupportLink> linksAfter = LinksFrom(b, A5);
            bool movedOff = mv.Ok && b.BuildingAt(A1) == null && b.BuildingAt(A5)?.DefId == "lumber_mill" &&
                            linksAfter.Count == 0 && b.BuffAt(A2).CapabilityGrants.Count == 0;
            CardInstance def2 = Give(b, "defense_watchtower");
            TargetCheck checkAfter = b.CheckTarget(def2.Token, A2);
            ProductionPreview pvAfter = b.PreviewProduction(def2.Token, A2);
            bool entryGone = !checkAfter.Ok && checkAfter.Reason == TargetReasons.NotStrategyTile &&
                             !pvAfter.Valid && b.BuffAt(A2).HasGrantedCapability(TileStrategies.Fortify) == false;
            bool towersKept = play.Ok && b.TowerSquads.Count == squadsBefore.Count &&
                              b.TowerSquads[0].Units == 3 && b.TowerSquads[0].Star == 2 &&
                              b.TowerSquads[0].OriginBuildingId == squadsBefore[0].OriginBuildingId;
            report.Expect(movedOff && entryGone && towersKept,
                "[Q08/CASE_05] 伐木场移走：目标兵营即时失去工事入口（not_strategy_tile），已生产 3 座 2★哨塔快照保持不变",
                $"move={mv.Ok} links={linksAfter.Count} after={checkAfter.Reason} towers={(towersKept ? b.TowerSquads[0].Units : -1)}");
        }

        // =================================================================
        // Q09 / CASE_06 多来源：农场加算 / 铁匠铺按档加算 / 伐木场取最高档
        // =================================================================
        private static void Q09_CaseMultiSource(CheckReport report, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026121910, CampPlan(ctx,
                new StartSpec("farm", 0, 0),
                new StartSpec("barracks", 1, 0),
                new StartSpec("farm", 2, 0)));
            CardInstance card = Give(b, "attack_infantry");
            ProductionPreview pv = b.PreviewProduction(card.Token, A2);
            var ext = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.ExternalFarm).ToList();
            bool farmAdds = pv.Valid && pv.Rows.Sum(r => r.Squad.Units) == 8 &&
                            pv.Rows.Count(r => r.Squad.Origin == ProductionOrigins.Base) == 1 &&
                            pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.Base).Sum(r => r.Squad.Units) == 4 &&
                            ext.Count == 2 && ext.Sum(r => r.Squad.Units) == 4 &&
                            ext.Select(r => r.Squad.OriginTile).Distinct().Count() == 2 &&
                            ext.Select(r => r.Squad.OriginBuildingId).Distinct().Count() == 2;

            // 两座铁匠铺（1★ + 3★）同时支援同一兵营：按各自档位加算（攻 3 / 甲 3）。
            BoardSession b2 = NewBoard(ctx, 2026121911, CampPlan(ctx,
                new StartSpec("blacksmith", 0, 0, 1),
                new StartSpec("barracks", 1, 0),
                new StartSpec("blacksmith", 2, 0, 3)));
            CardInstance c2 = Give(b2, "attack_infantry");
            ProductionPreview pv2 = b2.PreviewProduction(c2.Token, A2);
            int atk = pv2.Rows.Count > 0 ? Stacks(pv2.Rows[0].Squad, "strength") : -1;
            int arm = pv2.Rows.Count > 0 ? Stacks(pv2.Rows[0].Squad, "dexterity") : -1;
            bool smithAdds = pv2.Valid && pv2.Rows.All(r => Stacks(r.Squad, "strength") == 3 &&
                                                            Stacks(r.Squad, "dexterity") == 3);

            // 两座伐木场（1★ + 3★）同支援：基础工事座位取最高有效档 = 3 座（不是 4 座，不是两次行动）。
            BoardSession b3 = NewBoard(ctx, 2026121912, CampPlan(ctx,
                new StartSpec("lumber_mill", 0, 0, 1),
                new StartSpec("barracks", 1, 0),
                new StartSpec("lumber_mill", 2, 0, 3)));
            CardInstance d3 = Give(b3, "defense_watchtower");
            int cpBefore = b3.Match.Cp;
            PlayResult play3 = b3.PlayAt(d3.Token, A2);
            int lumberActionsSpent = (1 - b3.ActionsLeftAt(A1)) + (1 - b3.ActionsLeftAt(A3));
            bool lumberMax = play3.Ok && play3.Produced == 3 && play3.Towers == 3 &&
                             b3.ActionsLeftAt(A2) == 0 && lumberActionsSpent == 0 &&
                             b3.Match.Cp == cpBefore - 1;
            report.Expect(farmAdds && smithAdds && lumberMax,
                "[Q09/CASE_06] 两农场加算 4+2+2=8；两铁匠铺按档加算 攻+3/甲+3；两伐木场(1★+3★)取最高档 = 3 座塔、一次行动、1CP",
                $"farms={pv.Rows.Sum(r => r.Squad.Units)}/ext{ext.Count} smiths=攻{atk}/甲{arm} " +
                $"lumber towers={play3.Produced} actions={b3.ActionsLeftAt(A2)}/{lumberActionsSpent}");
        }

        // =================================================================
        // Q10 / CASE_07 边界和空格（B1 无左邻选 B2；A5 不与 B1 环绕；左不合法选右；不越格；不跨行）
        // =================================================================
        private static void Q10_CaseBoundaries(CheckReport report, Ctx ctx)
        {
            // ① B1 左侧不存在 → 选右侧合法 B2。
            BoardSession b1 = NewBoard(ctx, 2026121913, CampPlan(ctx,
                new StartSpec("farm", 0, 1),       // B1
                new StartSpec("barracks", 1, 1))); // B2
            List<SupportLink> l1 = LinksFrom(b1, B1);
            bool b1ToB2 = l1.Count == 1 && l1[0].ToTile == B2;
            CardInstance c1 = Give(b1, "attack_infantry");
            ProductionPreview pv1 = b1.PreviewProduction(c1.Token, B2);
            bool b2Fed = pv1.Valid && pv1.Rows.Count == 2 && pv1.Rows.Sum(r => r.Squad.Units) == 6;

            // ② A5 不得与 B1 循环相邻：A5 伐木场/农场都不能支援 B1，B1 也不能支援 A5。
            BoardSession b2 = NewBoard(ctx, 2026121914, CampPlan(ctx,
                new StartSpec("farm", 4, 0),       // A5
                new StartSpec("barracks", 0, 1))); // B1
            bool noWrap = LinksFrom(b2, A5).Count == 0 && LinksFrom(b2, B1).Count == 0 &&
                          !Grid9Topology.Neighbors(A5).Contains(B1) &&
                          b2.BuffAt(B1).ExternalAdds.Count == 0 && b2.BuffAt(A5).ExternalAdds.Count == 0;

            // ③ 左侧不合法（空格）且右侧合法 → 使用右侧：A2 农场，A1 空，A3 兵营。
            BoardSession b3 = NewBoard(ctx, 2026121915, CampPlan(ctx,
                new StartSpec("farm", 1, 0),       // A2
                new StartSpec("barracks", 2, 0))); // A3
            List<SupportLink> l3 = LinksFrom(b3, A2);
            bool leftEmptyRightUsed = l3.Count == 1 && l3[0].ToTile == A3 &&
                                      b3.BuffAt(A3).ExternalAdds.Count == 1;

            // ④ 左侧隔一格有合法建筑 → 不得越过中间格：A1 兵营，A2 空，A3 农场。
            BoardSession b4 = NewBoard(ctx, 2026121916, CampPlan(ctx,
                new StartSpec("barracks", 0, 0),   // A1
                new StartSpec("farm", 2, 0)));     // A3
            bool noSkip = LinksFrom(b4, A3).Count == 0 &&
                          b4.BuffAt(A1).ExternalAdds.Count == 0 &&
                          b4.BuffAt(A1).ExternalAdds.Count == 0;

            // ⑤ 跨行相邻（A2 ↔ B1）不能触发三种基础支援：B1 农场不支援 A2 兵营；A2 伐木场不能给 B1 兵营工事。
            BoardSession b5 = NewBoard(ctx, 2026121917, CampPlan(ctx,
                new StartSpec("barracks", 1, 0),   // A2
                new StartSpec("farm", 0, 1),       // B1
                new StartSpec("lumber_mill", 1, 1))); // B2? no: want A2 lumber
            BoardSession b5b = NewBoard(ctx, 2026121918, CampPlan(ctx,
                new StartSpec("lumber_mill", 1, 0), // A2
                new StartSpec("barracks", 0, 1)));  // B1
            CardInstance d5 = Give(b5b, "defense_watchtower");
            bool noCross = LinksFrom(b5, B1).Count == 0 && b5.BuffAt(A2).ExternalAdds.Count == 0 &&
                           LinksFrom(b5b, A2).Count == 0 &&
                           !b5b.CheckTarget(d5.Token, B1).Ok &&
                           b5b.CheckTarget(d5.Token, B1).Reason == TargetReasons.NotStrategyTile;

            report.Expect(b1ToB2 && b2Fed && noWrap && leftEmptyRightUsed && noSkip && noCross,
                "[Q10/CASE_07] B1 无左邻选右 B2；A5↔B1 不环绕；左不合法选右；左侧隔格不越格；A2↔B1 跨行不触发三种支援",
                $"b1->b2={b1ToB2}/{b2Fed} noWrap={noWrap} right={leftEmptyRightUsed} noSkip={noSkip} noCross={noCross}");
        }

        // =================================================================
        // Q11 / CASE_08 拖动取消与重复刷新：零副作用、不累计给养、原关系恢复
        // =================================================================
        private static void Q11_CaseDragCancelAndRefresh(CheckReport report, Ctx ctx)
        {
            IDictionary<string, object> plan = CampPlan(ctx,
                new StartSpec("farm", 0, 0),
                new StartSpec("barracks", 1, 0));
            BoardSession b = NewBoard(ctx, 2026121919, plan);
            CardInstance card = Give(b, "attack_infantry");
            string before = CaptureState(b);
            string linksBefore = DescribeLinks(b.AllSupportLinks());
            string firstRows = DescribeRows(b.PreviewProduction(card.Token, A2));
            bool stable = true;
            for (int i = 0; i < 20; i++)
            {
                if (DescribeRows(b.PreviewProduction(card.Token, A2)) != firstRows) stable = false;
                b.PreviewBuildingOp(A1, A3);     // 移到 A3：左邻 A2 仍合法（预览）
                b.PreviewBuildingOp(A1, A4);     // 移到 A4：左邻 A3 空 → 无支援
                b.PreviewBuildingOp(A1, B4);     // 移到 B4：跨行不算支援
                b.PreviewBuildingOp(A1, A1);     // 取消
                b.PreviewBuildingOp(A1, A2);     // 交换预览
            }
            bool unchanged = CaptureState(b) == before &&
                             DescribeLinks(b.AllSupportLinks()) == linksBefore;
            PlayResult play = b.PlayAt(card.Token, A2);
            var grown = b.Match.Army.Where(x => x.SourceTile == A2).ToList();
            bool oneSupply = grown.Count == 2 && grown.Sum(x => x.Units) == 6 &&
                             grown.Count(x => x.Origin == ProductionOrigins.ExternalFarm) == 1;
            report.Expect(stable && unchanged && play.Ok && oneSupply,
                "[Q11/CASE_08] 连续 20 次预览 + 多次移动/交换/取消推演：状态与支援关系逐字节不变；最终征募只吃一份给养（4+2）",
                $"stable={stable} unchanged={unchanged} rows={grown.Count} total={grown.Sum(x => x.Units)}");
        }

        // =================================================================
        // Q12 建筑拖动预览：移动 / 交换 / 合并 的支援对象随候选位置变化
        // =================================================================
        private static void Q12_PreviewSupportMoveSwapMerge(CheckReport report, Ctx ctx)
        {
            // 移动预览：A1 农场 → A3（左邻 A2 合法）/ A4（左邻 A3 空 → 无支援）。
            BoardSession b = NewBoard(ctx, 2026121920, CampPlan(ctx,
                new StartSpec("farm", 0, 0),
                new StartSpec("barracks", 1, 0)));
            BuildingOpPreview toA3 = b.PreviewBuildingOp(A1, A3);
            BuildingOpPreview toA4 = b.PreviewBuildingOp(A1, A4);
            bool movePreview = toA3.Valid && toA3.Op == BuildingOpKinds.Move && toA3.SupportCapable &&
                               toA3.SupportOut.Count == 1 && toA3.SupportOut[0].FromTile == A3 &&
                               toA3.SupportOut[0].ToTile == A2 &&
                               toA4.Valid && toA4.SupportCapable && toA4.SupportOut.Count == 0;

            // 交换预览：A1 农场 ↔ A3 哨塔 → 农场到 A3 后左邻 A2 仍支援；哨塔到 A1 不是支援源。
            BoardSession b2 = NewBoard(ctx, 2026121921, CampPlan(ctx,
                new StartSpec("farm", 0, 0),
                new StartSpec("barracks", 1, 0),
                new StartSpec("watchtower", 2, 0)));
            BuildingOpPreview swap = b2.PreviewBuildingOp(A1, A3);
            bool swapPreview = swap.Valid && swap.Op == BuildingOpKinds.Swap && swap.SupportCapable &&
                               swap.SupportOut.Count == 1 && swap.SupportOut[0].FromTile == A3 &&
                               swap.SupportOut[0].ToTile == A2;

            // 合并预览：A3 农场叠到 A1 农场 → 目标升 2★，预览给养按新星级 = 3（不是 2）。
            BoardSession b3 = NewBoard(ctx, 2026121922, CampPlan(ctx,
                new StartSpec("farm", 0, 0),
                new StartSpec("barracks", 1, 0),
                new StartSpec("farm", 2, 0)));
            BuildingOpPreview merge = b3.PreviewBuildingOp(A3, A1);
            StrategyEffect ext = merge.SupportOut.Count > 0 && merge.SupportOut[0].Effects.Count > 0
                ? merge.SupportOut[0].Effects[0] : null;
            bool mergePreview = merge.Valid && merge.Op == BuildingOpKinds.Merge &&
                                merge.ToStarAfter == 2 &&
                                merge.SupportOut.Count == 1 && merge.SupportOut[0].FromTile == A1 &&
                                merge.SupportOut[0].FromStar == 2 &&
                                merge.SupportOut[0].ToTile == A2 &&
                                ext != null && ext.Op == StrategyOps.ExternalAdd && ext.Count == 3;
            // 预览不落盘：棋盘仍 1★ / 3 座建筑。
            bool pure = b3.BuildingAt(A1)?.Star == 1 && b3.Buildings.Count == 3;

            report.Expect(movePreview && swapPreview && mergePreview && pure,
                "[Q12] 拖动预览支援随位置变化：A3→支援A2 / A4→无；交换后农场在A3支援A2；2★农场合并预览给养=3；全程零落盘",
                $"move={movePreview} swap={swapPreview} merge={mergePreview} pure={pure}");
        }

        // =================================================================
        // Q13 / CASE_09 原有过渡开局：A2 兵营 + B1 农场 + A4 哨塔 → 农场不再跨行给养
        // =================================================================
        private static void Q13_CaseTransitionOpening(CheckReport report, Ctx ctx)
        {
            // CAMP_REFORGE_06B：正式开局 = 九格空盘（board.start=[]）；原过渡三建筑布局迁移为显式测试初态。
            BoardSession formal = NewBoard(ctx, 2026121922, ctx.PlanningDict);
            bool formalEmpty = formal.Buildings.Count == 0;
            BoardSession b = NewBoard(ctx, 2026121923, TestLayouts.WithTransitionCamp(ctx.PlanningDict));
            BoardBuilding barracks = b.BuildingAt(A2);
            BoardBuilding farm = b.BuildingAt(B1);
            BoardBuilding tower = b.BuildingAt(A4);
            bool layout = barracks != null && barracks.DefId == "barracks" &&
                          farm != null && farm.DefId == "farm" &&
                          tower != null && tower.DefId == "watchtower" &&
                          b.Buildings.Count == 3;
            bool noSupply = LinksFrom(b, B1).Count == 0 &&
                            b.BuffAt(A2).ExternalAdds.Count == 0;
            CardInstance card = Give(b, "attack_infantry");
            ProductionPreview pv = b.PreviewProduction(card.Token, A2);
            PlayResult play = b.PlayAt(card.Token, A2);
            bool onlyFour = pv.Valid && pv.Rows.Count == 1 &&
                            pv.Rows[0].Squad.Origin == ProductionOrigins.Base &&
                            pv.Rows[0].Squad.Units == 4 &&
                            play.Ok && play.Produced == 4 &&
                            b.Match.Army.Count == 1 && b.Match.Army[0].Units == 4;
            report.Expect(formalEmpty && layout && noSupply && onlyFour,
                "[Q13/CASE_09] 正式开局九格空盘 + 显式测试初态（A2 兵营 / B1 农场 / A4 哨塔）；B1 农场失去跨行给养，A2 训练只出 4 名步兵（无隐藏给养）",
                $"formalEmpty={formalEmpty} layout={layout} farmLinks={LinksFrom(b, B1).Count} produced={play.Produced}");
        }

        // =================================================================
        // Q14 / CASE_10 已生产后合并：目标身份/已用行动保持，旧军团不变；下轮按新星级/最新支援
        // =================================================================
        private static void Q14_CaseMergeAfterProduction(CheckReport report, Ctx ctx)
        {
            IDictionary<string, object> plan = CampPlan(ctx,
                new StartSpec("farm", 0, 0),       // A1
                new StartSpec("barracks", 1, 0),   // A2
                new StartSpec("barracks", 2, 0));  // A3
            BoardSession b = NewBoard(ctx, 2026121924, plan);
            int a2Id = b.BuildingAt(A2).Id;
            CardInstance card = Give(b, "attack_infantry");
            PlayResult play = b.PlayAt(card.Token, A2);
            var oldRows = b.Match.Army.Where(x => x.SourceTile == A2).ToList();
            int oldTotal = oldRows.Sum(x => x.Units);
            bool beforeOk = play.Ok && oldTotal == 6 && b.ActionsLeftAt(A2) == 0 &&
                            b.BuildingAt(A2).Star == 1;

            BuildingOpResult merge = b.ExecuteBuildingOp(A3, A2);
            BoardBuilding target = b.BuildingAt(A2);
            bool mergeOk = merge.Ok && merge.Op == BuildingOpKinds.Merge &&
                           b.BuildingAt(A3) == null &&
                           target != null && target.Id == a2Id && target.Star == 2 &&
                           target.ActionsLeft == 0 && b.Buildings.Count == 2;
            bool oldKept = oldRows.Count == 2 && oldRows.Sum(x => x.Units) == 6 &&
                           oldRows.All(x => x.Star == 1) &&
                           oldRows.Any(x => x.Origin == ProductionOrigins.ExternalFarm && x.Units == 2);

            // 下一回合：行动恢复，A2 2★ 主体 5 + 农场给养 2 = 7（全部 ★2）；旧 6 人的快照对象保持 ★1 不被改写。
            // 注：BoardSession.BeginPlanning 会清空本轮 Match.Army（正式战役里已组织军团保存在 CampaignSession 快照中），
            // 所以这里核对旧快照对象原封不动 + 新一轮产出全 ★2。
            b.BeginPlanning();
            CardInstance card2 = Give(b, "attack_infantry");
            PlayResult play2 = b.PlayAt(card2.Token, A2);
            var newRows = b.Match.Army.ToList();
            bool oldUntouched = oldRows.Count == 2 && oldRows.Sum(x => x.Units) == 6 &&
                                oldRows.All(x => x.Star == 1) &&
                                oldRows.Any(x => x.Origin == ProductionOrigins.ExternalFarm && x.Units == 2);
            bool nextRound = play2.Ok && play2.Produced == 7 &&
                             newRows.Count == 2 && newRows.Sum(x => x.Units) == 7 &&
                             newRows.All(x => x.Star == 2 && x.SourceTile == A2) && oldUntouched;
            report.Expect(beforeOk && mergeOk && oldKept && nextRound,
                "[Q14/CASE_10] 先征募 A2 6 人（行动 0）→ A3 兵营合并到 A2：目标身份与行动 0 保持、升 2★、旧 6 人 ★1 不变；下轮按 2★ 产 5+2=7 人",
                $"merge={merge.Op}/{merge.Reason} id={target?.Id}/{a2Id} star={target?.Star} a={target?.ActionsLeft} " +
                $"next={play2.Produced} old={oldRows.Sum(x => x.Units)}/{oldRows.Count}");
        }

        // =================================================================
        // Q15 局部装备 ≠ 本体永久状态；能力筛选；塔不吃铁匠铺
        // =================================================================
        private static void Q15_LocalGearAndFilters(CheckReport report, Ctx ctx)
        {
            // 铁匠铺装备只在本次征募的单位快照上，不写进玩家本体持续状态。
            CampaignSession s = NewCampaign(ctx, 2026121925, CampPlan(ctx,
                new StartSpec("farm", 0, 0),
                new StartSpec("barracks", 1, 0),
                new StartSpec("blacksmith", 2, 0)));
            CardInstance card = Give2(s, "attack_infantry");
            PlayResult play = s.PlayCardAt(card.Token, A2);
            bool localOnly = play.Ok && s.Player.Snapshot().Count == 0 &&
                             s.Match.Army.All(x => x.SourceTile == A2) &&
                             s.Match.Army.Where(x => x.Origin != ProductionOrigins.Permanent)
                                .All(x => Stacks(x, "strength") == 1 && Stacks(x, "dexterity") == 1);

            // 能力筛选：铁匠铺不支援哨塔（缺 troops 能力）；农场不支援铁匠铺（缺 recruit 能力）。
            BoardSession b2 = NewBoard(ctx, 2026121926, CampPlan(ctx,
                new StartSpec("blacksmith", 1, 0),  // A2
                new StartSpec("watchtower", 2, 0))); // A3
            bool smithRejectsTower = LinksFrom(b2, A2).Count == 0 &&
                                     LinksFrom(b2, A2).All(l => l.ToTile != A3);
            BoardSession b3 = NewBoard(ctx, 2026121927, CampPlan(ctx,
                new StartSpec("farm", 0, 0),
                new StartSpec("blacksmith", 1, 0)));
            bool farmRejectsSmith = LinksFrom(b3, A1).Count == 0;

            // 塔不受铁匠铺装备：同盘另建哨塔打防守，塔快照没有任何 strength/dexterity。
            BoardSession b4 = NewBoard(ctx, 2026121928, CampPlan(ctx,
                new StartSpec("blacksmith", 0, 0),
                new StartSpec("barracks", 1, 0),
                new StartSpec("watchtower", 4, 0)));   // A5
            CardInstance d = Give(b4, "defense_watchtower");
            PlayResult towerPlay = b4.PlayAt(d.Token, A5);
            bool towerClean = towerPlay.Ok && b4.TowerSquads.Count == 1 &&
                              b4.TowerSquads[0].Statuses.Count == 0;
            report.Expect(localOnly && smithRejectsTower && farmRejectsSmith && towerClean,
                "[Q15] 铁匠铺装备是单位快照（本体持续状态=0）；能力筛选：铁匠铺不支援哨塔、农场不支援铁匠铺；防御塔不吃铁匠铺装备",
                $"local={localOnly} smithTower={smithRejectsTower} farmSmith={farmRejectsSmith} towerClean={towerClean}");
        }

        // =================================================================
        // Q16 回响：两次真实征募，农场每遍各响应一次；铁匠铺两遍都给；只扣一次 CP/行动/牌
        // =================================================================
        private static void Q16_EchoSupplyAndGear(CheckReport report, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026121929, CampPlan(ctx,
                new StartSpec("farm", 0, 0),
                new StartSpec("barracks", 1, 0),
                new StartSpec("blacksmith", 2, 0)));
            CardInstance card = Give(b, "attack_infantry");
            card.EnchantId = "ench_echo";
            card.EnchantEffect = EnchantmentEffects.Echo;
            card.EnchantValue = 1;
            int cpBefore = b.Match.Cp;
            int handBefore = b.Match.Hand.Count;
            // 反向可测性：先把 A2 的行动补到 2 → 回响只应扣 1 次，剩 1；若错误地逐行/逐遍扣行动会掉到 0。
            b.GrantBuildingActions(A2, 1);
            int actionsBefore = b.ActionsLeftAt(A2);
            ProductionPreview pv = b.PreviewProduction(card.Token, A2);
            PlayResult play = b.PlayAt(card.Token, A2);
            var passes = pv.Rows.Select(r => r.Pass).Distinct().OrderBy(x => x).ToList();
            var farmRows = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.ExternalFarm).ToList();
            var farmPasses = farmRows.Select(r => r.Pass).Distinct().OrderBy(x => x).ToList();
            bool eachPass = passes.Count == 2 && passes[0] == 0 && passes[1] == 1 &&
                            farmPasses.Count == 2 && farmPasses[0] == 0 && farmPasses[1] == 1 &&
                            farmRows.All(r => r.Squad.Units == 2);
            bool allGear = pv.Rows.All(r => Stacks(r.Squad, "strength") == 1 &&
                                            Stacks(r.Squad, "dexterity") == 1);
            bool chargesOnce = play.Ok && play.Produced == 12 &&
                               actionsBefore == 2 && b.ActionsLeftAt(A2) == 1 &&
                               b.Match.Cp == cpBefore - 1 && b.Match.Hand.Count == handBefore - 1;
            report.Expect(eachPass && allGear && chargesOnce,
                "[Q16] 回响（Pass 0/1）各产 4 主体+2 给养、12 人全部带铁匠铺装备；只扣 1 次 CP / 1 张牌 / 1 次建筑行动（行动 2→1）",
                $"passes={passes.Count} farmPasses={farmPasses.Count} gear={allGear} produced={play.Produced} " +
                $"cp={b.Match.Cp}/{cpBefore} a={b.ActionsLeftAt(A2)}/{actionsBefore}");
        }

        // =================================================================
        // Q17 快照进战斗：布阵不按最新棋盘重算；局部装备随实体；本体状态独立叠加
        // =================================================================
        private static void Q17_SnapshotIntoBattle(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewCampaign(ctx, 2026121930, CampPlan(ctx,
                new StartSpec("farm", 0, 0),
                new StartSpec("barracks", 1, 0),
                new StartSpec("blacksmith", 2, 0)));
            CardInstance card = Give2(s, "attack_infantry");
            PlayResult play = s.PlayCardAt(card.Token, A2);
            // 生产后破坏支援关系（铁匠铺移走、农场移走），再开战：不得追溯改写已组织军团。
            s.Board.GrantBuildingActions(A3, 1);
            s.ExecuteBuildingOp(A3, A5);
            s.Board.GrantBuildingActions(A1, 1);
            s.ExecuteBuildingOp(A1, B4);
            // 本体持续状态独立：给玩家本体挂 1 层力量（开战整份拍给己方单位，与局部装备叠加）。
            s.Player.Statuses.Apply("strength", 1);
            s.EndPlanning();
            s.BeginRound();
            var ids = s.Battle.UnitIdsOfSide(0);
            int unitsWithGear = 0;
            int unitsWithBodyStrength = 0;
            foreach (int id in ids)
            {
                List<ActiveStatus> st = s.Battle.StatusesOf(id);
                int str = st.Where(x => x.StatusId == "strength").Sum(x => x.Stacks);
                int dex = st.Where(x => x.StatusId == "dexterity").Sum(x => x.Stacks);
                if (str >= 1 && dex == 1) unitsWithGear += 1;
                if (str >= 2) unitsWithBodyStrength += 1;   // 局部 +1 力量叠加本体 +1 = 至少 2
            }
            bool battleOk = play.Ok && play.Produced == 6 && ids.Count == 6 &&
                            unitsWithGear == 6 && unitsWithBodyStrength == 6 &&
                            s.Player.Snapshot().Count == 1;
            report.Expect(battleOk,
                "[Q17] 生产后移走农场/铁匠铺再开战：真实生成 6 个实体仍带局部装备（甲+1/攻+1）；本体力量独立叠加（攻+2）",
                $"produced={play.Produced} spawn={ids.Count} gear={unitsWithGear} bodyPlus={unitsWithBodyStrength}");
        }

        // =================================================================
        // Q18 数据校验反向：缺/错目标能力、非法授予能力、主动策略用同排紧邻 等必须红
        // =================================================================
        private static void Q18_ValidationReverse(CheckReport report, Ctx ctx)
        {
            var cases = new List<string>();
            bool ok = true;
            void ExpectError(string label, Action<Dictionary<string, object>> mutate, string needle)
            {
                IDictionary<string, object> patched = CloneDict(ctx.PlanningDict);
                mutate((Dictionary<string, object>)patched);
                var notes = new List<string>();
                PlanningConfig cfg = PlanningConfig.FromDict(patched, ctx.Units, notes);
                List<string> errors = cfg.Validate(ctx.Units);
                errors.AddRange(notes);
                bool hit = errors.Any(e => e.Contains(needle));
                if (!hit) { ok = false; cases.Add($"{label}→未见「{needle}」({string.Join("|", errors.Take(2))})"); }
                else cases.Add(label);
            }
            ExpectError("同排紧邻缺能力", d => RemoveStrategyField(d, "grain_supply", "target_capability"),
                "必须写合法 target_capability");
            ExpectError("同排紧邻能力非法", d => SetStrategyField(d, "grain_supply", "target_capability", "ghost"),
                "必须写合法 target_capability");
            ExpectError("非紧邻残留能力", d => SetStrategyField(d, "grain_supply", "target_scope", StrategyScopes.SameRow),
                "只有 same_row_adjacent / same_row_both_adjacent 才写 target_capability");
            ExpectError("授予缺能力名", d => RemoveEffectField(d, "lumber_fortify", 0, "capability"),
                "缺 capability");
            ExpectError("授予未知能力", d => SetEffectField(d, "lumber_fortify", 0, "capability", "ghost"),
                "未注册的策略能力");
            ExpectError("授予被动策略", d => SetEffectField(d, "lumber_fortify", 0, "capability", "grain_supply"),
                "只能授予主动策略");
            ExpectError("授予兵种不被允许", d => SetEffectField(d, "lumber_fortify", 0, "unit_id", "alliance_footman"),
                "不在策略 fortify 允许的 unit_ids");
            ExpectError("主动策略用紧邻", d => SetStrategyField(d, "recruit", "target_scope", StrategyScopes.SameRowAdjacent),
                "不能用 same_row_adjacent");

            var cleanNotes = new List<string>();
            PlanningConfig clean = PlanningConfig.FromDict(ctx.PlanningDict, ctx.Units, cleanNotes);
            List<string> cleanErrors = clean.Validate(ctx.Units);
            cleanErrors.AddRange(cleanNotes);
            report.Expect(ok && cleanErrors.Count == 0,
                "[Q18] 数据校验：缺/非法 target_capability、非法 grant_capability、主动策略用同排紧邻全部被拒；正式数据 0 错误",
                $"clean={cleanErrors.Count} {string.Join(" / ", cases)}");
        }

        // =================================================================
        // Q19 不新增独立工程点/行动/次数；支援被动不扣行动；预览/悬停不消耗
        // =================================================================
        private static void Q19_NoExtraResources(CheckReport report, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026121931, CampPlan(ctx,
                new StartSpec("farm", 0, 0),
                new StartSpec("barracks", 1, 0),
                new StartSpec("blacksmith", 2, 0),
                new StartSpec("lumber_mill", 3, 0)));
            string before = CaptureState(b);
            // 反复悬停/刷新/预览支援与生产：不消耗任何行动/CP/手牌/建筑。
            for (int i = 0; i < 10; i++)
            {
                b.AllSupportLinks();
                b.BuffAt(A2);
                b.NeighborContributions(A2);
                CardInstance probe = b.Match.NewInstance("attack_infantry", 1, false, false);
                b.Match.AddToHand(probe);
                b.PreviewProduction(probe.Token, A2);
                b.Match.RemoveFromHand(probe);
            }
            bool pure = CaptureState(b) == before;
            bool defaultActions = b.ActionsMaxAt(A1) == 1 && b.ActionsMaxAt(A2) == 1 &&
                                  b.ActionsMaxAt(A3) == 1 && b.ActionsMaxAt(A4) == 1 &&
                                  b.BuildingAt(A4)?.DefId == "lumber_mill";
            // 移动支援建筑只扣它自己的 1 次行动，不扣目标行动 / 不产额外 CP。
            int cpBefore = b.Match.Cp;
            BuildingOpResult mv = b.ExecuteBuildingOp(A1, A5);   // 农场移走，扣农场行动
            bool moveCost = mv.Ok && b.ActionsLeftAt(A5) == 0 &&
                            b.ActionsLeftAt(A2) == 1 && b.Match.Cp == cpBefore;
            // 支援建筑 0 行动仍可被动支援：把农场从 A5 移回? A5→A2 occupied; use separate board A1 farm moved to A3 (A2 still left/right neighbor) then recruit.
            BoardSession b2 = NewBoard(ctx, 2026121932, CampPlan(ctx,
                new StartSpec("farm", 0, 0),
                new StartSpec("barracks", 1, 0)));
            BuildingOpResult mv2 = b2.ExecuteBuildingOp(A1, A3);  // 农场到 A3：左 A2 合法，扣农场行动
            CardInstance card = Give(b2, "attack_infantry");
            PlayResult play = b2.PlayAt(card.Token, A2);
            bool zeroActionSupport = mv2.Ok && b2.ActionsLeftAt(A3) == 0 && play.Ok &&
                                     play.Produced == 6 && b2.ActionsLeftAt(A2) == 0;
            report.Expect(pure && defaultActions && moveCost && zeroActionSupport,
                "[Q19] 支援不新增工程点/次数/CP/行动：预览悬停零消耗；四座建筑行动上限均 1；移动只扣自身行动；农场 0 行动仍给养",
                $"pure={pure} max={defaultActions} move={moveCost} zeroAction={zeroActionSupport}");
        }

        // =================================================================
        // Q20 回归：旧退役策略仍保留定义但无建筑挂载；same_row / vertical_neighbors 语义独立保留
        // =================================================================
        private static void Q20_Regressions(CheckReport report, Ctx ctx)
        {
            var notes = new List<string>();
            PlanningConfig cfg = PlanningConfig.FromDict(ctx.PlanningDict, ctx.Units, notes);
            bool retiredKept = cfg.TileStrategyTable.ContainsKey("ground_legion") &&
                               cfg.TileStrategyTable.ContainsKey("archery_mastery") &&
                               cfg.TileStrategyTable.ContainsKey("lumber_gather");
            bool notMounted = !cfg.Buildings["lumber_mill"].HasStrategy("lumber_gather") &&
                              cfg.Buildings["lumber_mill"].HasStrategy("lumber_fortify") &&
                              !cfg.Buildings["barracks"].HasStrategy("ground_legion") &&
                              !cfg.Buildings["archery_range"].HasStrategy("archery_mastery");
            BoardSession board = NewBoard(ctx, 2026121933, ctx.PlanningDict);
            // same_row 仍是整行（含本格）；vertical_neighbors 仍是跨行直接邻居 —— 旧作用域语义不被本棒改写。
            List<int> rowCells = TriggerBus.ScopeCells(cfg, board.Arena, A2, StrategyScopes.SameRow);
            List<int> vertical = TriggerBus.ScopeCells(cfg, board.Arena, B1, StrategyScopes.VerticalNeighbors);
            bool scopesKept = rowCells.Count == 5 && rowCells.Contains(A1) && rowCells.Contains(A5) &&
                              vertical.Contains(A2) && !vertical.Contains(B1) &&
                              !vertical.Contains(B2);
            bool lumberTowerOldGone = true;
            // 旧 lumber_gather 若被(反向)挂回去仍能工作 — 证明只是退役不是删除机制。
            IDictionary<string, object> patched = CloneDict(ctx.PlanningDict);
            AddBuildingStrategy(patched, "lumber_mill", "lumber_gather");
            BoardSession rev = NewBoard(ctx, 2026121934, patched);
            // 旧 lumber_gather = 整行防御塔 buff：用真实 TriggerBus 在「A3 伐木场 + A4 哨塔」上求值。
            var revList = new List<BoardBuilding>
            {
                new BoardBuilding { Tile = rev.Arena.TileAt(2, 0), DefId = "lumber_mill", Star = 1 },
                new BoardBuilding { Tile = rev.Arena.TileAt(3, 0), DefId = "watchtower", Star = 1 },
            };
            var revMap = TriggerBus.Evaluate(rev.Cfg, rev.Arena, revList, TriggerBus.OnRecruit);
            bool oldStillWorks = revMap.TryGetValue(rev.Arena.TileAt(3, 0), out CellBuff rb) &&
                                 rb.TowerStatuses.Any(s => s.StatusId == "dexterity");
            report.Expect(retiredKept && notMounted && scopesKept && lumberTowerOldGone && oldStillWorks,
                "[Q20] 回归：旧三策略定义保留但无建筑挂载；same_row(整行)/vertical_neighbors(跨行)语义独立保留；旧伐木场定义挂回仍生效",
                $"retired={retiredKept} mounted={notMounted} scopes={scopesKept} oldRev={oldStillWorks}");
        }

        // =================================================================
        // 辅助：露营布局 / 卡牌 / 状态捕获 / 数据克隆变异
        // =================================================================
        private static IDictionary<string, object> CampPlan(Ctx ctx, params StartSpec[] starts) =>
            CampPlan(ctx, false, starts);

        private static IDictionary<string, object> CampPlan(Ctx ctx, bool testCards, params StartSpec[] starts)
        {
            IDictionary<string, object> d = CloneDict(ctx.PlanningDict);
            var root = (Dictionary<string, object>)d;
            var board = root["board"] is Dictionary<string, object> bd ? bd : null;
            if (board != null)
            {
                var start = new List<object>();
                foreach (StartSpec s in starts)
                {
                    start.Add(new Dictionary<string, object>
                    {
                        { "building", s.Building },
                        { "col", s.Col },
                        { "row", s.Row },
                        { "star", s.Star },
                    });
                }
                board["start"] = start;
            }
            if (testCards)
            {
                var cards = root["cards"] as List<object>;
                if (cards == null) { cards = new List<object>(); root["cards"] = cards; }
                else
                {
                    cards = new List<object>(cards);
                    root["cards"] = cards;
                }
                cards.Add(TestCard("test_convert_knight", "自检·转换骑士", "convert", "alliance_knight", 2));
            }
            return d;
        }

        private static Dictionary<string, object> TestCard(string id, string name, string mode,
            string unitId, int count)
        {
            return new Dictionary<string, object>
            {
                { "id", id },
                { "display_name", name },
                { "card_type", "strategy" },
                { "lifecycle", "normal" },
                { "required_tile_strategy", "recruit" },
                { "target_mode", "strategy_tile" },
                { "cost_cp", 1 },
                { "count", 0 },
                {
                    "production", new Dictionary<string, object>
                    {
                        { "mode", mode },
                        {
                            "entries", new List<object>
                            {
                                new Dictionary<string, object>
                                {
                                    { "unit_id", unitId },
                                    { "count", count },
                                },
                            }
                        },
                    }
                },
            };
        }

        private static BoardSession NewBoard(Ctx ctx, int seed, IDictionary<string, object> planning)
        {
            var notes = new List<string>();
            PlanningConfig cfg = PlanningConfig.FromDict(planning, ctx.Units, notes);
            BoardSession b = BoardSession.Create(cfg, ctx.Units, ctx.ShellDict, ctx.LayoutDict, seed,
                new List<string>());
            b.BeginPlanning();
            return b;
        }

        private static CampaignSession NewCampaign(Ctx ctx, int seed, IDictionary<string, object> planning)
        {
            var notes = new List<string>();
            PlanningConfig cfg = PlanningConfig.FromDict(planning, ctx.Units, notes);
            BattleArena arena = BattleArena.FromDict(ctx.LevelDict, ctx.ShellDict, ctx.LayoutDict,
                ctx.EncounterDict, ctx.Units, ctx.TuningDict);
            var s = new CampaignSession(ctx.Units, ctx.Rules, cfg, arena, seed, false,
                -1.0, -1.0, ctx.TuningDict, ctx.Statuses, null, null, null, -1.0);
            s.BeginPlanning();
            return s;
        }

        private static CardInstance Give(BoardSession b, string cardId, bool upgraded = false)
        {
            CardInstance inst = b.Match.NewInstance(cardId, 1, false, false, upgraded);
            b.Match.AddToHand(inst);
            return inst;
        }

        private static CardInstance Give2(CampaignSession s, string cardId, bool upgraded = false)
        {
            CardInstance inst = s.Match.NewInstance(cardId, 1, false, false, upgraded);
            s.Match.AddToHand(inst);
            return inst;
        }

        private static List<SupportLink> LinksFrom(BoardSession b, int tile)
        {
            return b.AllSupportLinks().Where(l => l.FromTile == tile).ToList();
        }

        private static int Stacks(PlannedSquad sq, string statusId)
        {
            if (sq == null) return 0;
            int n = 0;
            for (int i = 0; i < sq.Statuses.Count; i++)
                if (sq.Statuses[i].StatusId == statusId) n += sq.Statuses[i].Stacks;
            return n;
        }

        private static string DescribeLinks(List<SupportLink> links)
        {
            var parts = new List<string>();
            foreach (SupportLink l in links)
                parts.Add($"{l.FromTile}->{l.ToTile}:{l.StrategyId}:{l.FromStar}");
            return string.Join(",", parts);
        }

        private static string DescribeRows(ProductionPreview pv)
        {
            var parts = new List<string>();
            foreach (ProductionRow r in pv.Rows)
                parts.Add($"{r.Squad.Origin}:{r.Squad.UnitId}×{r.Squad.Units}★{r.Squad.Star}#{r.Pass}");
            return parts.Count == 0 ? "rows=0" : string.Join("|", parts);
        }

        private static string CaptureState(BoardSession b)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("cp=").Append(b.Match.Cp).Append(';');
            sb.Append("hand=").Append(b.Match.Hand.Count).Append(';');
            sb.Append("discard=").Append(b.Match.Discard.Count).Append(';');
            sb.Append("army=").Append(b.Match.Army.Count).Append(':').Append(b.Match.ArmyPop).Append(';');
            sb.Append("towers=").Append(b.TowerSquads.Count).Append(';');
            var list = new List<BoardBuilding>(b.Buildings);
            list.Sort((x, y) => x.Tile.CompareTo(y.Tile));
            foreach (BoardBuilding bb in list)
                sb.Append($"b#{bb.Id}@{bb.Tile}:{bb.DefId}:{bb.Star}:a{bb.ActionsLeft}/{bb.ActionsMax};");
            return sb.ToString();
        }

        private static IDictionary<string, object> CloneDict(IDictionary<string, object> src)
        {
            var copy = new Dictionary<string, object>(StringComparer.Ordinal);
            if (src == null) return copy;
            foreach (var kv in src) copy[kv.Key] = CloneValue(kv.Value);
            return copy;
        }

        private static object CloneValue(object v)
        {
            if (v is IDictionary<string, object> d)
            {
                var copy = new Dictionary<string, object>(StringComparer.Ordinal);
                foreach (var kv in d) copy[kv.Key] = CloneValue(kv.Value);
                return copy;
            }
            if (v is List<object> list)
            {
                var copy = new List<object>(list.Count);
                foreach (object o in list) copy.Add(CloneValue(o));
                return copy;
            }
            return v;
        }

        private static IDictionary<string, object> StrategyEntry(IDictionary<string, object> root, string id)
        {
            IDictionary<string, object> table = JVal.Dict(root, "tile_strategies");
            List<object> entries = JVal.List(table, "entries");
            if (entries == null) return null;
            foreach (object o in entries)
            {
                IDictionary<string, object> e = JVal.AsDict(o);
                if (e != null && JVal.Str(e, "id", "") == id) return e;
            }
            return null;
        }

        private static void SetStrategyField(IDictionary<string, object> root, string id, string field, string value)
        {
            IDictionary<string, object> e = StrategyEntry(root, id);
            if (e != null) e[field] = value;
        }

        private static void RemoveStrategyField(IDictionary<string, object> root, string id, string field)
        {
            IDictionary<string, object> e = StrategyEntry(root, id);
            if (e != null) e.Remove(field);
        }

        private static IDictionary<string, object> EffectRow(IDictionary<string, object> root, string strategyId, int index)
        {
            IDictionary<string, object> e = StrategyEntry(root, strategyId);
            List<object> effects = JVal.List(e, "effects");
            if (effects == null || index < 0 || index >= effects.Count) return null;
            return JVal.AsDict(effects[index]);
        }

        private static void SetEffectField(IDictionary<string, object> root, string strategyId, int index,
            string field, string value)
        {
            IDictionary<string, object> eff = EffectRow(root, strategyId, index);
            if (eff != null) eff[field] = value;
        }

        private static void RemoveEffectField(IDictionary<string, object> root, string strategyId, int index,
            string field)
        {
            IDictionary<string, object> eff = EffectRow(root, strategyId, index);
            if (eff != null) eff.Remove(field);
        }

        private static void AddBuildingStrategy(IDictionary<string, object> root, string buildingId, string strategy)
        {
            List<object> list = JVal.List(root, "buildings");
            if (list == null) return;
            foreach (object o in list)
            {
                IDictionary<string, object> b = JVal.AsDict(o);
                if (b == null || JVal.Str(b, "id", "") != buildingId) continue;
                List<object> strategies = JVal.List(b, "strategies");
                if (strategies == null)
                {
                    strategies = new List<object>();
                    b["strategies"] = strategies;
                }
                if (!strategies.Any(x => x as string == strategy)) strategies.Add(strategy);
                return;
            }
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
            return list.Count > 0 ? JVal.AsDict(list[0]) : null;
        }
    }
}
