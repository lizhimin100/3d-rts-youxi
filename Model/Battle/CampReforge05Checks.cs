using System;
using System.Collections.Generic;
using System.Linq;

namespace WarIsland.Model
{
    /// <summary>
    /// CAMP_REFORGE_05A 建筑驱动生产验收（P01~P24）。
    ///
    /// 纪律：
    ///   · 全部走真实 Model 调用链：BoardSession / CampaignSession / PlanningMatch / ArmyPlan；
    ///   · 生产公式只有一份（<see cref="BoardSession"/> 的 ResolveProduction），检查侧不重写；
    ///   · 每条正向都配反向（非法目标 / 行动耗尽 / 人数不足 / 数据非法必须被拒且零变化）；
    ///   · 测试专用卡与工坊只在本检查里用**正式数据结构**构造（count=0，绝不进正式卡池）。
    /// </summary>
    public static class CampReforge05Checks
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
            PlanningConfig planning = PlanningConfig.FromDict(planningDict, units, notes);
            StatusCatalog statuses = StatusCatalog.FromDict(statusDict, notes);
            LevelSet levels = LevelSet.FromDict(levelsDict, units, notes);
            BattleTuning tuning = BattleTuning.FromDict(tuningDict);
            LevelDef level = levels.Get(levelId) ?? (levels.Levels.Count > 0 ? levels.Levels[0] : null);
            var ctx = new Ctx
            {
                Units = units,
                Rules = rules,
                Planning = planning,
                Levels = levels,
                LevelDict = FindLevelDict(levelsDict, levelId),
                ShellDict = shellDict,
                LayoutDict = layoutDict,
                EncounterDict = encounterDict,
                TuningDict = tuningDict,
                Tuning = tuning,
                Statuses = statuses,
                PlanningDict = planningDict,
                Level = level,
            };
            if (ctx.LevelDict == null || level == null)
            {
                report.Expect(false, "[P01] 找到关卡 " + levelId);
                return report;
            }

            CheckP01(report, ctx);
            CheckP02(report, ctx);
            CheckP03(report, ctx);
            CheckP04(report, ctx);
            CheckP05(report, ctx);
            CheckP06(report, ctx);
            CheckP07(report, ctx);
            CheckP08(report, ctx);
            CheckP09(report, ctx);
            CheckP10(report, ctx);
            CheckP11(report, ctx);
            CheckP12(report, ctx);
            CheckP13(report, ctx);
            CheckP14(report, ctx);
            CheckP15(report, ctx);
            CheckP16(report, ctx);
            CheckP17(report, ctx);
            CheckP18(report, ctx);
            CheckP19(report, ctx);
            CheckP20(report, ctx);
            CheckP21(report, ctx);
            // P22（中文工作台读写）必须在 GDScript 侧跑（StudioModel 是 #if TOOLS 程序集），
            // 这里只声明"由 check_all.gd 的 _check_camp_reforge05_studio() 覆盖"，避免假绿。
            report.Pass("[P22] 工作台读写由 check_all.gd · _check_camp_reforge05_studio() 覆盖（addons 不过桥）");
            CheckP23(report, ctx);
            CheckP24(report, ctx);
            return report;
        }

        private sealed class Ctx
        {
            public UnitCatalog Units;
            public CombatRules Rules;
            public PlanningConfig Planning;
            public LevelSet Levels;
            public LevelDef Level;
            public IDictionary<string, object> LevelDict;
            public IDictionary<string, object> ShellDict;
            public IDictionary<string, object> LayoutDict;
            public IDictionary<string, object> EncounterDict;
            public IDictionary<string, object> TuningDict;
            public IDictionary<string, object> PlanningDict;
            public BattleTuning Tuning;
            public StatusCatalog Statuses;
        }

        // 正式九格：A1..A5 = 2..6，B1..B4 = 7..10。
        private static readonly int A1 = Grid9Topology.TileOf("A1");
        private static readonly int A2 = Grid9Topology.TileOf("A2");
        private static readonly int A4 = Grid9Topology.TileOf("A4");
        private static readonly int A5 = Grid9Topology.TileOf("A5");
        private static readonly int B1 = Grid9Topology.TileOf("B1");
        private static readonly int B2 = Grid9Topology.TileOf("B2");
        private static readonly int B3 = Grid9Topology.TileOf("B3");
        private static readonly int B4 = Grid9Topology.TileOf("B4");

        // =================================================================
        // P01 兵营三档基础征募（建筑决定基础生产内容）
        // =================================================================
        private static void CheckP01(CheckReport report, Ctx ctx)
        {
            var got = new List<string>();
            bool ok = true;
            for (int star = 1; star <= 3; star++)
            {
                BoardSession b = NewBoard(ctx, 2026121801 + star);
                b.SetBuildingStarForCheck(A2, star);
                CardInstance card = Give(b, "attack_infantry");
                ProductionPreview pv = b.PreviewProduction(card.Token, A2);
                int baseMen = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.Base)
                                     .Sum(r => r.Squad.Units);
                int farmMen = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.ExternalFarm)
                                     .Sum(r => r.Squad.Units);
                bool rowOk = pv.Valid && pv.Rows.Count == 2 &&
                             pv.Rows[0].Squad.Origin == ProductionOrigins.Base &&
                             pv.Rows[1].Squad.Origin == ProductionOrigins.ExternalFarm &&
                             pv.Rows.TrueForAll(r => r.Squad.Star == star);
                // CAMP_REFORGE_05B：独立合法营地（A1 农场左邻 A2 兵营 → 同排紧邻给养 2；农场仍 1★），两条来源分开。
                int want = new[] { 4, 5, 6 }[star - 1];
                got.Add($"★{star}:主体{baseMen}+给养{farmMen}");
                ok &= rowOk && baseMen == want && farmMen == 2;
            }
            report.Expect(ok,
                "[P01] 兵营三档基础征募 = 主体 4/5/6 名步兵（origin=base），农场给养另成一条 2 名",
                string.Join(" / ", got));
        }

        // =================================================================
        // P02 靶场三档基础征募（同一张训练牌 → 弩手）
        // =================================================================
        private static void CheckP02(CheckReport report, Ctx ctx)
        {
            var got = new List<string>();
            bool ok = true;
            for (int star = 1; star <= 3; star++)
            {
                BoardSession b = NewBoard(ctx, 2026121811 + star);
                BoardBuilding range = BuildAt(b, "build_archery_range", B4);
                if (range == null) { ok = false; got.Add("no_range"); continue; }
                b.SetBuildingStarForCheck(B4, star);
                CardInstance card = Give(b, "attack_infantry");
                ProductionPreview pv = b.PreviewProduction(card.Token, B4);
                int cross = SumUnits(pv, "alliance_crossbowman");
                got.Add($"★{star}:{cross}");
                ok &= pv.Valid && cross == new[] { 2, 3, 4 }[star - 1] &&
                      pv.Rows.Count == 1 && pv.Rows[0].Squad.Star == star;
            }
            report.Expect(ok,
                "[P02] 靶场三档基础征募 = 2/3/4 名弩手（同卡不同建筑不同结果）",
                string.Join(" / ", got));
        }

        // =================================================================
        // P03 哨塔三档基础工事
        // =================================================================
        private static void CheckP03(CheckReport report, Ctx ctx)
        {
            var got = new List<string>();
            bool ok = true;
            for (int star = 1; star <= 3; star++)
            {
                BoardSession b = NewBoard(ctx, 2026121821 + star);
                b.SetBuildingStarForCheck(A4, star);
                CardInstance card = Give(b, "defense_watchtower");
                ProductionPreview pv = b.PreviewProduction(card.Token, A4);
                int towers = TowersOf(pv);
                got.Add($"★{star}:{towers}");
                ok &= pv.Valid && towers == star && pv.Rows.Count == 1 &&
                      pv.Rows[0].Squad.IsTower && pv.Rows[0].Squad.Star == star;
            }
            report.Expect(ok,
                "[P03] 哨塔三档基础工事 = 1/2/3 座哨塔实体（塔不进农场给养）",
                string.Join(" / ", got));
        }

        // =================================================================
        // P04 无旧地面军团 / 箭术专精重复生产
        // =================================================================
        private static void CheckP04(CheckReport report, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026121831);
            BoardBuilding barracks = b.BuildingAt(A2);
            bool dataClean = barracks != null &&
                             !ctx.Planning.Buildings["barracks"].HasStrategy("ground_legion") &&
                             !ctx.Planning.Buildings["archery_range"].HasStrategy("archery_mastery");
            // 旧定义必须还在（兼容读取），只是没有任何建筑挂载它们。
            bool defsKept = ctx.Planning.TileStrategyTable.ContainsKey("ground_legion") &&
                            ctx.Planning.TileStrategyTable.ContainsKey("archery_mastery");
            CardInstance card = Give(b, "attack_infantry");
            PlayResult play = b.PlayAt(card.Token, A2);
            int baseRows = b.Match.Army.Count(x => x.Origin == ProductionOrigins.Base);
            int bonusRows = b.Match.Army.Count(x => x.Origin == ProductionOrigins.StrategyBonus);
            bool noDouble = play.Ok && bonusRows == 0 && baseRows == 1;

            // 反着验：把地面军团挂回兵营 → 立刻多出一条 strategy_bonus（机制仍在，只是官方数据不挂）。
            // CAMP_REFORGE_06B：正式开局为空盘；本反向验错用显式过渡营地测试初态（改写副本，不动正式数据）。
            IDictionary<string, object> patched = TestLayouts.CloneDict(TestLayouts.WithTransitionCamp(ctx.PlanningDict));
            AddBuildingStrategy(patched, "barracks", "ground_legion");
            BoardSession b2 = NewBoard(ctx, 2026121832, patched);
            CardInstance c2 = Give(b2, "attack_infantry");
            b2.PlayAt(c2.Token, A2);
            bool reverse = b2.Match.Army.Any(x => x.Origin == ProductionOrigins.StrategyBonus);
            report.Expect(dataClean && defsKept && noDouble && reverse,
                "[P04] 兵营不再叠地面军团、靶场不再叠箭术专精（旧定义保留；挂回去立刻生效 = 反向验错）",
                $"clean={dataClean} defs={defsKept} base={baseRows} bonus={bonusRows} reverse={reverse}");
        }

        // =================================================================
        // P05 同一张训练牌在兵营 / 靶场得到不同结果
        // =================================================================
        private static void CheckP05(CheckReport report, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026121841);
            Placement(b, "build_archery_range", B4);
            CardInstance c1 = Give(b, "attack_infantry");
            CardInstance c2 = Give(b, "attack_infantry");
            ProductionPreview atBarracks = b.PreviewProduction(c1.Token, A2);
            ProductionPreview atRange = b.PreviewProduction(c2.Token, B4);
            string barracksUnit = atBarracks.Rows.Count > 0 ? atBarracks.Rows[0].Squad.UnitId : "";
            string rangeUnit = atRange.Rows.Count > 0 ? atRange.Rows[0].Squad.UnitId : "";
            report.Expect(atBarracks.Valid && atRange.Valid &&
                          barracksUnit == "alliance_footman" && rangeUnit == "alliance_crossbowman",
                "[P05] 同张训练牌：兵营产步兵、靶场产弩手（卡面只写 mode=base）",
                $"barracks={barracksUnit}×{SumUnits(atBarracks, "alliance_footman")} " +
                $"range={rangeUnit}×{SumUnits(atRange, "alliance_crossbowman")}");
        }

        // =================================================================
        // P06 普通征募 / 工事的合法目标与行动消耗
        // =================================================================
        private static void CheckP06(CheckReport report, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026121851);
            CardInstance recruit = Give(b, "attack_infantry");
            CardInstance fortify = Give(b, "defense_watchtower");
            TargetCheck recruitOnTower = b.CheckTarget(recruit.Token, A4);
            TargetCheck fortifyOnBarracks = b.CheckTarget(fortify.Token, A2);
            PlayResult p1 = b.PlayAt(recruit.Token, A2);
            int actionsAfter = b.ActionsLeftAt(A2);
            CardInstance recruit2 = Give(b, "attack_infantry");
            TargetCheck second = b.CheckTarget(recruit2.Token, A2);
            int cpBefore = b.Match.Cp;
            int handBefore = b.Match.Hand.Count;
            int armyBefore = b.Match.Army.Count;
            PlayResult p2 = b.PlayAt(recruit2.Token, A2);
            bool zeroSideEffect = b.Match.Cp == cpBefore && b.Match.Hand.Count == handBefore &&
                                  b.Match.Army.Count == armyBefore;
            report.Expect(!recruitOnTower.Ok && recruitOnTower.Reason == TargetReasons.NotStrategyTile &&
                          !fortifyOnBarracks.Ok && fortifyOnBarracks.Reason == TargetReasons.NotStrategyTile &&
                          p1.Ok && actionsAfter == 0 &&
                          !second.Ok && second.Reason == TargetReasons.NoAction &&
                          !p2.Ok && zeroSideEffect,
                "[P06] 合法目标：征募只能落产能建筑、工事只能落哨塔；正式征募扣 1 次行动，行动耗尽零副作用",
                $"recruit@tower={recruitOnTower.Reason} fortify@barracks={fortifyOnBarracks.Reason} " +
                $"actions={actionsAfter} second={second.Reason}");
        }

        // =================================================================
        // P07 完整转换（人数用命令配置，不受原主体限制）
        // =================================================================
        private static void CheckP07(CheckReport report, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026121861, PlanningWithTestCards(CampPlan(ctx)));
            b.SetBuildingStarForCheck(A2, 3);   // 主体 6 名步兵
            CardInstance card = Give(b, "test_convert_knight");
            ProductionPreview pv = b.PreviewProduction(card.Token, A2);
            int knights = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.Converted &&
                                             r.Squad.UnitId == "alliance_knight")
                                  .Sum(r => r.Squad.Units);
            int leftoverFoot = pv.Rows.Where(r => ProductionOrigins.IsBody(r.Squad.Origin) &&
                                                  r.Squad.UnitId == "alliance_footman")
                                      .Sum(r => r.Squad.Units);
            bool bodyOnlyKnights = pv.Valid &&
                                   pv.Rows.Where(r => ProductionOrigins.IsBody(r.Squad.Origin))
                                          .All(r => r.Squad.Origin == ProductionOrigins.Converted);
            PlayResult play = b.PlayAt(card.Token, A2);
            bool played = play.Ok && knights == 2 && leftoverFoot == 0 && bodyOnlyKnights &&
                          b.Match.Army.Where(x => ProductionOrigins.IsBody(x.Origin))
                                      .All(x => x.UnitId == "alliance_knight" && x.Star == 3);
            report.Expect(played,
                "[P07] 完整转换：★3 兵营 6 名步兵 → 2 名骑士（主体里没有原步兵，星级继承 ★3；农场给养另成条）",
                $"rows={DescribeRows(pv)} produced={play.Produced}");
        }

        // =================================================================
        // P08 足额部分替换（等人数，剩余主体保留）
        // =================================================================
        private static void CheckP08(CheckReport report, Ctx ctx)
        {
            var got = new List<string>();
            bool ok = true;
            foreach (int star in new[] { 1, 3 })
            {
                BoardSession b = NewBoard(ctx, 2026121870 + star, PlanningWithTestCards(CampPlan(ctx)));
                b.SetBuildingStarForCheck(A2, star);
                CardInstance card = Give(b, "test_replace_pikeman");
                ProductionPreview pv = b.PreviewProduction(card.Token, A2);
                int pike = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.Replaced)
                                  .Sum(r => r.Squad.Units);
                int left = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.ReplacedLeft)
                                  .Sum(r => r.Squad.Units);
                // 1★ 主体 4 → 3 长枪 + 1 保留步兵；3★ 主体 6 → 3 长枪 + 3 保留步兵。
                int wantLeft = (star == 1 ? 4 : 6) - 3;
                got.Add($"★{star}:{pike}枪+{left}步");
                ok &= pv.Valid && pike == 3 && left == wantLeft &&
                      pv.Rows.Any(r => r.Squad.Origin == ProductionOrigins.Replaced) &&
                      pv.Rows.Any(r => r.Squad.Origin == ProductionOrigins.ReplacedLeft);
            }
            report.Expect(ok,
                "[P08] 足额部分替换：最多 3 名变长枪兵，其余主体保留（1★=3+1 / 3★=3+3）",
                string.Join(" / ", got));
        }

        // =================================================================
        // P09 主体人数不足时的真实替换数量与预览
        // =================================================================
        private static void CheckP09(CheckReport report, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026121881, PlanningWithTestCards(CampPlan(ctx)));
            // 1★ 兵营主体 4 名；命令要求替换 6 名 → 只能换 4 名，且**不许补出额外单位**。
            CardInstance card = Give(b, "test_replace_pikeman_big");
            TargetCheck check = b.CheckTarget(card.Token, A2);
            ProductionPreview pv = b.PreviewProduction(card.Token, A2);
            int pike = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.Replaced)
                              .Sum(r => r.Squad.Units);
            int left = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.ReplacedLeft)
                              .Sum(r => r.Squad.Units);
            PlayResult play = b.PlayAt(card.Token, A2);
            bool ok = check.Ok && pv.Valid && pike == 4 && left == 0 &&
                      pv.Rows.Count(r => ProductionOrigins.IsBody(r.Squad.Origin)) == 1 &&
                      play.Ok && play.Produced == 6;   // 4 长枪 + 农场给养 2
            // 反向验错：临时把兵营基础产量改成 2 名，同一张牌只能换到 2 名（预览必须如实）。
            IDictionary<string, object> patchedThin = CloneDict(PlanningWithTestCards(CampPlan(ctx)));
            var thin = (Dictionary<string, object>)patchedThin;
            SetBaseCounts(thin, "barracks", new[] { 2, 2, 2 });
            BoardSession b2 = NewBoard(ctx, 2026121882, thin);
            CardInstance c2 = Give(b2, "test_replace_pikeman_big");
            ProductionPreview pv2 = b2.PreviewProduction(c2.Token, A2);
            bool reverse = pv2.Valid &&
                           pv2.Rows.Where(r => r.Squad.Origin == ProductionOrigins.Replaced)
                                   .Sum(r => r.Squad.Units) == 2 &&
                           pv2.Rows.All(r => r.Squad.Origin != ProductionOrigins.ReplacedLeft);
            report.Expect(ok && reverse,
                "[P09] 人数不足的替换：只换得到 4 名（主体改成 2 名时只换 2 名），预览与实际都如实、不补单位",
                $"preview={pike}枪+{left}步 played={play.Produced} thin={pv2.Rows.Count}");
        }

        // =================================================================
        // P10 追加与原主体共同存在
        // =================================================================
        private static void CheckP10(CheckReport report, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026121891, PlanningWithTestCards(CampPlan(ctx)));
            CardInstance card = Give(b, "test_add_crossbow");
            ProductionPreview pv = b.PreviewProduction(card.Token, A2);
            int foot = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.Base).Sum(r => r.Squad.Units);
            int cross = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.CommandAdd)
                               .Sum(r => r.Squad.Units);
            bool origins = pv.Rows.Any(r => r.Squad.Origin == ProductionOrigins.Base) &&
                           pv.Rows.Any(r => r.Squad.Origin == ProductionOrigins.CommandAdd);
            PlayResult play = b.PlayAt(card.Token, A2);
            bool ok = pv.Valid && foot == 4 && cross == 2 && origins && play.Ok &&
                      b.Match.Army.Any(x => x.UnitId == "alliance_footman" && x.Origin == ProductionOrigins.Base) &&
                      b.Match.Army.Any(x => x.UnitId == "alliance_crossbowman" && x.Origin == ProductionOrigins.CommandAdd);
            report.Expect(ok,
                "[P10] 追加：4 名步兵主体保留 + 追加 2 名弩手（两条来源分明，给养再另成一条）",
                $"rows={DescribeRows(pv)}");
        }

        // =================================================================
        // P11 多条主体 / 混编结果不重复触发同一份给养
        // =================================================================
        private static void CheckP11(CheckReport report, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026121901);
            CardInstance card = Give(b, "conscript");   // 完整转换 2 步兵 + 2 弩手（两条结果）
            ProductionPreview pv = b.PreviewProduction(card.Token, A2);
            var farmRows = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.ExternalFarm).ToList();
            int farmUnits = farmRows.Sum(r => r.Squad.Units);
            PlayResult play = b.PlayAt(card.Token, A2);
            int farmRowsAfter = b.Match.Army.Count(x => x.Origin == ProductionOrigins.ExternalFarm);
            report.Expect(pv.Valid && pv.Rows.Count == 3 && farmRows.Count == 1 && farmUnits == 2 &&
                          play.Ok && farmRowsAfter == 1,
                "[P11] 混编两条结果只触发**一份**农场给养（2 步兵 + 2 弩手 + 给养 2，共 3 条）",
                $"rows={DescribeRows(pv)} farmRows={farmRowsAfter}");
        }

        // =================================================================
        // P12 农场只追加规定数量的步兵（不改变其他兵种）
        // =================================================================
        private static void CheckP12(CheckReport report, Ctx ctx)
        {
            var got = new List<string>();
            bool ok = true;
            for (int star = 1; star <= 3; star++)
            {
                BoardSession b = NewBoard(ctx, 2026121910 + star);
                b.SetBuildingStarForCheck(A1, star);
                CardInstance card = Give(b, "attack_infantry");
                ProductionPreview pv = b.PreviewProduction(card.Token, A2);
                int farm = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.ExternalFarm)
                                   .Sum(r => r.Squad.Units);
                bool baseUntouched = SumUnits(pv, "alliance_footman") - farm == 4;
                got.Add($"★{star}:+{farm}");
                ok &= pv.Valid && farm == new[] { 2, 3, 4 }[star - 1] && baseUntouched;
            }
            report.Expect(ok,
                "[P12] 农场 1★/2★/3★ 只追加 2/3/4 名步兵，主体人数不变",
                string.Join(" / ", got));
        }

        // =================================================================
        // P13 骑士转换后农场不复制骑士
        // =================================================================
        private static void CheckP13(CheckReport report, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026121921, PlanningWithTestCards(CampPlan(ctx)));
            CardInstance card = Give(b, "test_convert_knight");
            ProductionPreview pv = b.PreviewProduction(card.Token, A2);
            int knights = SumUnits(pv, "alliance_knight");
            int farmFoot = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.ExternalFarm &&
                                              r.Squad.UnitId == "alliance_footman")
                                  .Sum(r => r.Squad.Units);
            int farmKnight = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.ExternalFarm &&
                                                r.Squad.UnitId == "alliance_knight")
                                    .Sum(r => r.Squad.Units);
            PlayResult play = b.PlayAt(card.Token, A2);
            report.Expect(pv.Valid && knights == 2 && farmFoot == 2 && farmKnight == 0 && play.Ok,
                "[P13] 转换为骑士后农场只追加固定步兵，不复制骑士（2 骑士 + 2 步兵）",
                $"rows={DescribeRows(pv)}");
        }

        // =================================================================
        // P14 回响两次真实征募，但只扣一次正常行动
        // =================================================================
        private static void CheckP14(CheckReport report, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026121931);
            CardInstance card = Give(b, "attack_infantry");
            card.EnchantId = "ench_echo";
            card.EnchantEffect = EnchantmentEffects.Echo;
            card.EnchantValue = 1;
            int cpBefore = b.Match.Cp;
            int handBefore = b.Match.Hand.Count;
            ProductionPreview pv = b.PreviewProduction(card.Token, A2);
            PlayResult play = b.PlayAt(card.Token, A2);
            var passes = pv.Rows.Select(r => r.Pass).Distinct().OrderBy(x => x).ToList();
            bool ok = pv.Valid && passes.Count == 2 && passes[0] == 0 && passes[1] == 1 &&
                      play.Ok && b.ActionsLeftAt(A2) == 0 &&
                      b.Match.Cp == cpBefore - 1 && b.Match.Hand.Count == handBefore - 1 &&
                      play.Produced == 12;
            report.Expect(ok,
                "[P14] 回响 = 两次真实征募（Pass 0/1 各 4+2），只扣一次 CP / 一张牌 / 一次建筑行动",
                $"rows={DescribeRows(pv)} produced={play.Produced} cp={b.Match.Cp} actions={b.ActionsLeftAt(A2)}");
        }

        // =================================================================
        // P15 回响与外部追加（给养每遍各响应一次；首次主体效果不二次领取）
        // =================================================================
        private static void CheckP15(CheckReport report, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026121941);
            CardInstance card = Give(b, "attack_infantry");
            card.EnchantId = "ench_echo";
            card.EnchantEffect = EnchantmentEffects.Echo;
            card.EnchantValue = 1;
            ProductionPreview pv = b.PreviewProduction(card.Token, A2);
            var farmRows = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.ExternalFarm).ToList();
            var farmPass = farmRows.Select(r => r.Pass).Distinct().OrderBy(x => x).ToList();
            bool eachPassFed = farmPass.Count == 2 && farmPass[0] == 0 && farmPass[1] == 1;
            PlayResult play = b.PlayAt(card.Token, A2);

            // 活力 +N 是"首次主体效果"：回响第二遍**不许**再领取。
            BoardSession b2 = NewBoard(ctx, 2026121942);
            CardInstance vig = Give(b2, "attack_infantry");
            vig.EnchantId = "ench_vigor";
            vig.EnchantEffect = EnchantmentEffects.Vigor;
            vig.EnchantValue = 4;
            ProductionPreview pv2 = b2.PreviewProduction(vig.Token, A2);
            int bodyTotal = pv2.Rows.Where(r => ProductionOrigins.IsBody(r.Squad.Origin)).Sum(r => r.Squad.Units);
            int vigorRows = pv2.Rows.Count(r => r.Vigor > 0);
            bool vigorOnce = pv2.Valid && bodyTotal == 4 + 4 && vigorRows == 1;
            report.Expect(eachPassFed && play.Ok && vigorOnce,
                "[P15] 回响两遍各吃一次农场给养；活力 +4 只兑现一次（4+4=8 主体）",
                $"farmPass={string.Join("/", farmPass)} vigorBody={bodyTotal} vigorRows={vigorRows}");
        }

        // =================================================================
        // P16 预览不改变任何状态（CP / 手牌 / 行动 / 首次效果 / 随机 / 生产）
        // =================================================================
        private static void CheckP16(CheckReport report, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026121951);
            CardInstance card = Give(b, "attack_infantry");
            string before = CaptureState(b);
            string first = DescribeRows(b.PreviewProduction(card.Token, A2));
            bool stable = true;
            for (int i = 0; i < 20; i++)
            {
                if (DescribeRows(b.PreviewProduction(card.Token, A2)) != first) stable = false;
            }
            bool unchanged = CaptureState(b) == before;
            // 随机序列：预览不消耗 RNG —— 抽 3 张必须与同种子对照桌一致。
            BoardSession control = NewBoard(ctx, 2026121951);
            Give(control, "attack_infantry");
            b.Match.DrawCards(3);
            control.Match.DrawCards(3);
            bool rngSame = HandTokens(b) == HandTokens(control);
            report.Expect(stable && unchanged && rngSame,
                "[P16] 20 次预览逐字一致、零状态变化、不吞随机序列（抽牌与对照桌相同）",
                $"stable={stable} unchanged={unchanged} rngSame={rngSame}");
        }

        // =================================================================
        // P17 正式结果与预览逐项一致（兵种 / 数量 / 星级 / 来源 / 装备）
        // =================================================================
        private static void CheckP17(CheckReport report, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026121961);
            CardInstance card = Give(b, "attack_infantry");
            ProductionPreview pv = b.PreviewProduction(card.Token, A2);
            int armyBefore = b.Match.Army.Count;
            PlayResult play = b.PlayAt(card.Token, A2);
            var added = b.Match.Army.Skip(armyBefore).ToList();
            bool ok = play.Ok && pv.Rows.Count == added.Count;
            var detail = new List<string>();
            for (int i = 0; ok && i < pv.Rows.Count; i++)
            {
                PlannedSquad want = pv.Rows[i].Squad;
                PlannedSquad got = added[i];
                bool same = want.UnitId == got.UnitId && want.Units == got.Units && want.Star == got.Star &&
                            want.Origin == got.Origin && want.OriginBuilding == got.OriginBuilding &&
                            want.OriginBuildingId == got.OriginBuildingId && want.OriginTile == got.OriginTile &&
                            want.SourceTile == got.SourceTile && want.SourceBuilding == got.SourceBuilding &&
                            want.UnitsAdd == got.UnitsAdd && Math.Abs(want.RangeAdd - got.RangeAdd) < 1e-9 &&
                            want.Statuses.Count == got.Statuses.Count;
                if (!same)
                {
                    ok = false;
                    detail.Add($"#{i} want={want.UnitId}×{want.Units}★{want.Star}/{want.Origin} " +
                               $"got={got.UnitId}×{got.Units}★{got.Star}/{got.Origin}");
                }
            }
            report.Expect(ok,
                "[P17] 正式生产与预览逐项一致（兵种/人数/星级/origin/来源实例/生产时格子/粮食层/状态）",
                detail.Count > 0 ? string.Join("; ", detail) : $"rows={pv.Rows.Count}");
        }

        // =================================================================
        // P18 生产后升星 / 移动 / 交换 / 合并 / 原格重建都不追溯
        // =================================================================
        private static void CheckP18(CheckReport report, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026121971);
            b.Match.AddCp(20, true);
            CardInstance card = Give(b, "attack_infantry");
            b.PlayAt(card.Token, A2);
            PlannedSquad produced = b.Match.Army.First(x => x.Origin == ProductionOrigins.Base);
            int buildingId = produced.OriginBuildingId;
            int originTile = produced.OriginTile;
            int star = produced.Star;
            int units = produced.Units;

            b.SetBuildingStarForCheck(A2, 3);              // 直接升星
            b.GrantBuildingActions(A2, 1);
            BuildingOpResult move = b.ExecuteBuildingOp(A2, B4);   // 移动
            b.GrantBuildingActions(B4, 1);
            BuildingOpResult swap = b.ExecuteBuildingOp(B4, A4);   // 交换（农场/哨塔位置换来换去）
            CardInstance rebuild = Give(b, "build_barracks");
            b.PlaceBuild(rebuild.Token, A2);               // 原格重新建设
            BoardBuilding rebuilt = b.BuildingAt(A2);

            bool snapshotKept = produced.UnitId == "alliance_footman" && produced.Units == units &&
                                produced.Star == star && produced.OriginBuildingId == buildingId &&
                                produced.OriginTile == originTile;
            bool rebuiltIsNew = rebuilt != null && rebuilt.Id != buildingId;
            // 再征募一次：新建筑自有行动/星级，但**旧军团不跟着变**。
            b.GrantBuildingActions(A2, 1);
            CardInstance card2 = Give(b, "attack_infantry");
            PlayResult play2 = b.PlayAt(card2.Token, A2);
            bool oldStillThere = b.Match.Army.Any(x => x.Origin == ProductionOrigins.Base &&
                                                       x.OriginBuildingId == buildingId &&
                                                       x.Star == star && x.Units == units);
            report.Expect(move.Ok && swap.Ok && snapshotKept && rebuiltIsNew && play2.Ok && oldStillThere,
                "[P18] 升星/移动/交换/原格重建都不追溯改写已产出的单位（实例身份 + 生产时星级/格子保留）",
                $"move={move.Op}/{move.Ok} swap={swap.Op}/{swap.Ok} rebuilt#{rebuilt?.Id} old#{buildingId}");
        }

        // =================================================================
        // P19 非法操作 / 取消拖动 / 行动耗尽零副作用
        // =================================================================
        private static void CheckP19(CheckReport report, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026121981);
            CardInstance card = Give(b, "attack_infantry");
            b.DrainEvents();
            string before = CaptureState(b);
            ProductionPreview noTile = b.PreviewProduction(card.Token, 0);
            PlayResult illegalTile = b.PlayAt(card.Token, A4);      // 哨塔格：不是征募落点
            PlayResult emptyTile = b.PlayAt(card.Token, B4);        // 空格：没有建筑
            bool same1 = CaptureState(b) == before && b.DrainEvents().Count == 0;
            // 行动耗尽后再次出牌：被拒且零变化
            b.Match.AddCp(20, true);
            b.PlayAt(card.Token, A2);
            b.DrainEvents();
            CardInstance card2 = Give(b, "attack_infantry");
            string afterFirst = CaptureState(b);
            PlayResult exhausted = b.PlayAt(card2.Token, A2);
            bool same2 = CaptureState(b) == afterFirst && b.DrainEvents().Count == 0;
            // CP 不足
            BoardSession broke = NewBoard(ctx, 2026121982);
            while (broke.Match.SpendCp(1)) { }
            CardInstance card3 = Give(broke, "attack_infantry");
            string brokeBefore = CaptureState(broke);
            PlayResult noCp = broke.PlayAt(card3.Token, A2);
            bool same3 = CaptureState(broke) == brokeBefore;
            report.Expect(!noTile.Valid && !illegalTile.Ok && !emptyTile.Ok && same1 &&
                          !exhausted.Ok && exhausted.Reason == TargetReasons.NoAction && same2 &&
                          !noCp.Ok && same3,
                "[P19] 非法目标 / 空格 / 取消 / 行动耗尽 / CP 不足：全部零副作用、零伪造生产事件",
                $"noTile={noTile.Valid} illegal={illegalTile.Reason} empty={emptyTile.Reason} " +
                $"exhausted={exhausted.Reason} noCp={noCp.Reason}");
        }

        // =================================================================
        // P20 旧特殊牌 / 混编 / 附魔 / 升级数据兼容
        // =================================================================
        // P20 BATON_05B：旧特殊牌全部迁到建筑驱动语义（替换 / 转换 / 追加）；
        // 不再有卡面写死产出的 spawn_entries；替换不足额时预览与实际都严格钳制。
        // =================================================================
        private static void CheckP20(CheckReport report, Ctx ctx)
        {
            var got = new List<string>();
            bool ok = true;

            // ① 替换族：1★ 兵营主体 4 名步兵（干净格 A5，远离农场）。
            //    assault(3) → 3 长枪 + 1 保留步兵；ambush(2) → 2 弩手 + 2 步兵；charge(1) → 1 骑士 + 3 步兵。
            foreach (var spec in new[]
            {
                (Card: "assault", Unit: "alliance_pikeman", Count: 3, Up: false),
                (Card: "assault", Unit: "alliance_pikeman", Count: 4, Up: true),   // 想要 5，4 人主体只换 4
                (Card: "ambush", Unit: "alliance_crossbowman", Count: 2, Up: false),
                (Card: "charge", Unit: "alliance_knight", Count: 1, Up: false),
            })
            {
                BoardSession b = NewBoard(ctx, 2026122000 + got.Count, null, false);
                BuildAt(b, "build_barracks", A5);
                CardInstance card = Give(b, spec.Card, spec.Up);
                ProductionPreview pv = b.PreviewProduction(card.Token, A5);
                int replaced = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.Replaced).Sum(r => r.Squad.Units);
                int left = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.ReplacedLeft).Sum(r => r.Squad.Units);
                int wantLeft = 4 - spec.Count;
                PlayResult play = b.PlayAt(card.Token, A5);
                int playedReplaced = b.Match.Army.Where(x => x.Origin == ProductionOrigins.Replaced).Sum(x => x.Units);
                int playedLeft = b.Match.Army.Where(x => x.Origin == ProductionOrigins.ReplacedLeft).Sum(x => x.Units);
                bool one = pv.Valid && SumUnits(pv, spec.Unit) == spec.Count && replaced == spec.Count &&
                           left == wantLeft && play.Ok && playedReplaced == spec.Count && playedLeft == wantLeft;
                got.Add($"{spec.Card}{(spec.Up ? "+" : "")}:{replaced}+{left}left");
                ok &= one;
            }

            // ② 替换钳制（正式卡）：ambush+ 想要 4 名弩手，但 1★ 靶场主体只有 2 名 → 预览/实产都只换 2。
            {
                BoardSession b = NewBoard(ctx, 2026122020, null, false);
                BuildAt(b, "build_archery_range", A5);
                CardInstance card = Give(b, "ambush", true);
                ProductionPreview pv = b.PreviewProduction(card.Token, A5);
                int replaced = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.Replaced).Sum(r => r.Squad.Units);
                int left = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.ReplacedLeft).Sum(r => r.Squad.Units);
                PlayResult play = b.PlayAt(card.Token, A5);
                bool clamp = pv.Valid && replaced == 2 && left == 0 && SumUnits(pv, "alliance_crossbowman") == 2 &&
                             play.Ok && play.Produced == 2 &&
                             b.Match.Army.Where(x => ProductionOrigins.IsBody(x.Origin)).Sum(x => x.Units) == 2;
                got.Add($"ambush+@range1:{replaced}+{left}left played={play.Produced}");
                ok &= clamp;
            }

            // ③ 转换族：conscript = 2 步兵 + 2 弩手（两条 converted），农场给养另成 external_farm 且不被覆盖。
            {
                BoardSession b = NewBoard(ctx, 2026122030);   // A1 农场 + A2 兵营 + A4 哨塔
                CardInstance card = Give(b, "conscript");
                ProductionPreview pv = b.PreviewProduction(card.Token, A2);
                int convFoot = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.Converted && r.Squad.UnitId == "alliance_footman").Sum(r => r.Squad.Units);
                int convCross = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.Converted && r.Squad.UnitId == "alliance_crossbowman").Sum(r => r.Squad.Units);
                int farm = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.ExternalFarm).Sum(r => r.Squad.Units);
                PlayResult play = b.PlayAt(card.Token, A2);
                bool conv = pv.Valid && convFoot == 2 && convCross == 2 && farm == 2 && play.Ok && play.Produced == 6 &&
                            pv.Rows.Where(r => ProductionOrigins.IsBody(r.Squad.Origin)).All(r => r.Squad.Origin == ProductionOrigins.Converted);
                got.Add($"conscript:conv{convFoot}+{convCross},farm{farm}");
                ok &= conv;
            }

            // ④ 追加族：recruiter = 原主体 4 步兵保留 + 追加 3 民兵（继承星级）。
            {
                BoardSession b = NewBoard(ctx, 2026122040, null, false);
                BuildAt(b, "build_barracks", A5);
                CardInstance card = Give(b, "recruiter");
                ProductionPreview pv = b.PreviewProduction(card.Token, A5);
                int baseFoot = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.Base && r.Squad.UnitId == "alliance_footman").Sum(r => r.Squad.Units);
                int addMilitia = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.CommandAdd && r.Squad.UnitId == "alliance_militia").Sum(r => r.Squad.Units);
                PlayResult play = b.PlayAt(card.Token, A5);
                bool add = pv.Valid && baseFoot == 4 && addMilitia == 3 && play.Ok && play.Produced == 7;
                got.Add($"recruiter:base{baseFoot}+add{addMilitia}");
                ok &= add;
            }

            // ⑤ 工事族（内部 convert，不显示征募修饰词）：哨塔 1★ → hold_fast 换 3 箭塔 / resolve 换 1 箭塔。
            {
                BoardSession b = NewBoard(ctx, 2026122050);   // A4 哨塔
                CardInstance hold = Give(b, "hold_fast");
                ProductionPreview pv = b.PreviewProduction(hold.Token, A4);
                int arrows = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.Converted && r.Squad.UnitId == "arrow_tower_bolt").Sum(r => r.Squad.Units);
                int baseTowers = pv.Rows.Where(r => r.Squad.Origin == ProductionOrigins.Base).Sum(r => r.Squad.Units);
                got.Add($"hold_fast:arrow{arrows},base{baseTowers}");
                ok &= pv.Valid && arrows == 3 && baseTowers == 0 && TowersOf(pv) == 3;

                BoardSession b2 = NewBoard(ctx, 2026122051);
                CardInstance resolve = Give(b2, "resolve");
                ProductionPreview pv2 = b2.PreviewProduction(resolve.Token, A4);
                int arrows2 = pv2.Rows.Where(r => r.Squad.Origin == ProductionOrigins.Converted && r.Squad.UnitId == "arrow_tower_bolt").Sum(r => r.Squad.Units);
                got.Add($"resolve:arrow{arrows2}");
                ok &= pv2.Valid && arrows2 == 1 && TowersOf(pv2) == 1;
            }

            // ⑥ 旧特殊牌 + 附魔：活力 +2 只加第一条主体（替换后的弩手 2 → 4）。
            BoardSession vigorBoard = NewBoard(ctx, 2026122010, null, false);
            BuildAt(vigorBoard, "build_barracks", A5);
            CardInstance vig = Give(vigorBoard, "ambush");
            vig.EnchantId = "ench_vigor";
            vig.EnchantEffect = EnchantmentEffects.Vigor;
            vig.EnchantValue = 2;
            ProductionPreview vigPv = vigorBoard.PreviewProduction(vig.Token, A5);
            int vigUnits = SumUnits(vigPv, "alliance_crossbowman");
            got.Add($"ambush+vigor:{vigUnits}");
            ok &= vigPv.Valid && vigUnits == 4;

            report.Expect(ok,
                "[P20] BATON_05B 迁移：突击/埋伏/冲锋=替换（不足额钳制）、征召=转换（保农场追加）、征募官=追加、坚毅/固守=工事转换",
                string.Join(" / ", got));
        }

        // =================================================================
        // P21 04 / KNIGHT_01 / 蓝图回归
        // =================================================================
        private static void CheckP21(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewCampaign(ctx, 2026122021);
            BoardSession b = s.Board;
            bool actionsOk = b.Buildings.Count == 3;
            var ids = new HashSet<int>();
            foreach (BoardBuilding bb in b.Buildings)
            {
                if (bb.ActionsLeft != 1 || bb.ActionsMax != 1) actionsOk = false;
                if (bb.Id <= 0 || !ids.Add(bb.Id)) actionsOk = false;
            }
            BuildingOpResult move = s.ExecuteBuildingOp(B1, B2);
            bool moveOk = move.Ok && s.Board.BuildingAt(B2)?.ActionsLeft == 0;
            UnitDef knight = ctx.Units.Get("alliance_knight");
            UnitDef royal = ctx.Units.Get("alliance_royal_knight");
            bool knightOk = knight != null && knight.Hp == 28 && knight.AttackDamage == 5 &&
                            Math.Abs(knight.Armor - 2.0) < 1e-9 &&
                            Math.Abs(knight.MoveSpeed - 5.4) < 1e-9 &&
                            Math.Abs(knight.AttackCooldown - 2.2) < 1e-9 &&
                            knight.PopCountOf(1) == 4 && royal != null && royal.Id != knight.Id;
            BlueprintConfig bp = ctx.Planning.Blueprints;
            bool blueprintOk = bp != null && bp.SlotCount == 5 && bp.UsesPerRound == 1 &&
                               bp.FirstRoundDiscount == 0;
            report.Expect(actionsOk && moveOk && knightOk && blueprintOk,
                "[P21] 04（每座 1 次行动 / 移动扣 1 次）+ KNIGHT_01（28/5/2/5.4/2.2/4）+ 蓝图（5 槽 1 次首轮无减免）回归",
                $"actions={actionsOk} move={moveOk} knight={knightOk} blueprint={blueprintOk}");
        }

        // =================================================================
        // P23 战场真实生成实体数量 = 正式生产结果
        // =================================================================
        private static void CheckP23(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewCampaign(ctx, 2026122031, CampPlan(ctx));
            s.Match.AddCp(20, true);
            CardInstance card = Give2(s, "attack_infantry");
            int handProduced = s.PlayActivateCard(card.Token, A2);
            int planned = s.Board.Match.Army.Sum(x => x.Units) + s.Board.TowerSquads.Sum(x => x.Units);
            int towers = s.Board.TowerSquads.Sum(x => x.Units);
            s.EndPlanning();
            s.BeginRound();
            int live = s.Battle.UnitIdsOfSide(0).Count;
            report.Expect(handProduced == planned && planned == 6 && towers == 0 && live == planned,
                "[P23] 战场真实生成 Entity 数 = 正式生产结果（6 名步兵 = 6 个独立实体，不折叠）",
                $"produced={handProduced} planned={planned} towers={towers} battleLive={live}");
        }

        // =================================================================
        // P24 新数据缺失 / 非法兵种 / 非法数量 / 错误来源必须被正式校验发现
        // =================================================================
        private static void CheckP24(CheckReport report, Ctx ctx)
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
            ExpectError("缺基础产量", d => RemoveBaseProduction(d, "barracks"), "没有 base_production");
            ExpectError("非法兵种", d => SetBaseUnit(d, "barracks", "alliance_ghost"), "未定义单位");
            ExpectError("非法数量", d => SetBaseCounts(d, "barracks", new[] { 0, 5, 6 }), "越界");
            ExpectError("错误来源", d => SetBaseUnit(d, "watchtower", "alliance_footman"), "允许的 unit_ids");
            ExpectError("命令人数越界", d => SetCardModeWithEntry(d, "attack_infantry", "convert", 99), "越界");
            ExpectError("base 写死人数", d => SetTestCardMode(d, "attack_infantry", "base", true), "不该写 entries");

            // 反向验错：正式数据本身必须 0 错误（证明上面抓到的是"真变异"，不是校验一直红）。
            var cleanNotes = new List<string>();
            PlanningConfig clean = PlanningConfig.FromDict(ctx.PlanningDict, ctx.Units, cleanNotes);
            List<string> cleanErrors = clean.Validate(ctx.Units);
            cleanErrors.AddRange(cleanNotes);
            report.Expect(ok && cleanErrors.Count == 0,
                "[P24] 数据缺失 / 非法兵种 / 非法数量 / 错误来源 / 写死人数 全部被正式校验发现；正式数据 0 错误",
                $"clean={cleanErrors.Count} {string.Join(" / ", cases)}");
        }

        // =================================================================
        // 辅助：会话 / 卡牌 / 数据克隆
        // =================================================================
        private static CampaignSession NewCampaign(Ctx ctx, int seed,
            IDictionary<string, object> planningOverride = null, bool instantTrain = false)
        {
            // CAMP_REFORGE_06B：正式开局已改为九格空盘；依赖过渡营地的会话自检用显式测试初态。
            PlanningConfig cfg = planningOverride == null
                ? PlanningConfig.FromDict(TestLayouts.WithTransitionCamp(ctx.PlanningDict), ctx.Units, new List<string>())
                : PlanningConfig.FromDict(planningOverride, ctx.Units, new List<string>());
            BattleArena arena = BattleArena.FromDict(ctx.LevelDict, ctx.ShellDict, ctx.LayoutDict,
                ctx.EncounterDict, ctx.Units, ctx.TuningDict);
            var s = new CampaignSession(ctx.Units, ctx.Rules, cfg, arena, seed, instantTrain,
                -1.0, -1.0, ctx.TuningDict, ctx.Statuses, null, null, null, -1.0);
            s.BeginPlanning();
            return s;
        }

        /// <summary>
        /// CAMP_REFORGE_05B 独立合法营地（克隆 planning 只换 board.start）：A1 农场 + A2 兵营 + A4 哨塔。
        /// 正式规划的开局位置保持 A2 兵营 + B1 农场 + A4 哨塔 不变（CASE_09 由 05B 专项另验）。
        /// </summary>
        private static IDictionary<string, object> CampPlan(Ctx ctx)
        {
            IDictionary<string, object> d = CloneDict(ctx.PlanningDict);
            var root = (Dictionary<string, object>)d;
            if (root.TryGetValue("board", out object bo) && bo is Dictionary<string, object> board)
            {
                board["start"] = new List<object>
                {
                    StartRow("farm", 0, 0),
                    StartRow("barracks", 1, 0),
                    StartRow("watchtower", 3, 0),
                };
            }
            return d;
        }

        private static Dictionary<string, object> StartRow(string building, int col, int row)
        {
            return new Dictionary<string, object>
            {
                { "building", building },
                { "col", col },
                { "row", row },
                { "star", 1 },
            };
        }

        private static BoardSession NewBoard(Ctx ctx, int seed,
            IDictionary<string, object> planningOverride = null, bool openingHand = true)
        {
            _ = openingHand;   // CAMP_REFORGE_06A：首轮统一从洗好的抽牌堆真随机抽 opening_draw 张
            PlanningConfig cfg = planningOverride == null
                ? PlanningConfig.FromDict(CampPlan(ctx), ctx.Units, new List<string>())
                : PlanningConfig.FromDict(planningOverride, ctx.Units, new List<string>());
            BoardSession b = BoardSession.Create(cfg, ctx.Units, ctx.ShellDict, ctx.LayoutDict, seed,
                new List<string>());
            b.BeginPlanning();
            return b;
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

        private static BoardBuilding BuildAt(BoardSession b, string buildCardId, int tile)
        {
            if (!b.Cfg.Cards.ContainsKey(buildCardId)) return null;
            CardInstance card = Give(b, buildCardId);
            int placed = b.PlaceBuild(card.Token, tile);
            return placed > 0 ? b.BuildingAt(placed) : null;
        }

        private static BoardBuilding Placement(BoardSession b, string buildCardId, int tile)
        {
            return BuildAt(b, buildCardId, tile);
        }

        private static int SumUnits(ProductionPreview pv, string unitId)
        {
            return pv.Rows.Where(r => r.Squad.UnitId == unitId).Sum(r => r.Squad.Units);
        }

        private static int TotalUnits(ProductionPreview pv) => pv.Rows.Sum(r => r.Squad.Units);

        private static int TowersOf(ProductionPreview pv)
        {
            return pv.Rows.Where(r => r.Squad.IsTower).Sum(r => r.Squad.Units);
        }

        private static string DescribeRows(ProductionPreview pv)
        {
            var parts = new List<string>();
            foreach (ProductionRow r in pv.Rows)
                parts.Add($"{r.Squad.Origin}:{r.Squad.UnitId}×{r.Squad.Units}★{r.Squad.Star}" +
                          (r.Pass > 0 ? $"#{r.Pass + 1}" : ""));
            return parts.Count == 0 ? "rows=0" : string.Join(",", parts);
        }

        private static string CaptureState(BoardSession b)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("cp=").Append(b.Match.Cp).Append(';');
            sb.Append("hand=").Append(b.Match.Hand.Count).Append(';');
            sb.Append("discard=").Append(b.Match.Discard.Count).Append(';');
            sb.Append("exhaust=").Append(b.Match.Exhaust.Count).Append(';');
            sb.Append("army=").Append(b.Match.Army.Count).Append(';');
            sb.Append("towers=").Append(b.TowerSquads.Count).Append(';');
            var buildings = new List<BoardBuilding>(b.Buildings);
            buildings.Sort((x, y) => x.Tile.CompareTo(y.Tile));
            foreach (BoardBuilding bb in buildings)
                sb.Append($"b#{bb.Id}@{bb.Tile}:{bb.DefId}:{bb.Star}:a{bb.ActionsLeft};");
            return sb.ToString();
        }

        private static string HandTokens(BoardSession b)
        {
            var parts = new List<string>();
            foreach (CardInstance inst in b.Match.Hand) parts.Add(inst.DefId);
            return string.Join(",", parts);
        }

        // ---- 数据克隆与变异（P24 / 测试卡 / 反向验错） ----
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

        private static IDictionary<string, object> FindRowById(IDictionary<string, object> root, string listKey, string id)
        {
            List<object> list = JVal.List(root, listKey);
            if (list == null) return null;
            foreach (object o in list)
            {
                IDictionary<string, object> d = JVal.AsDict(o);
                if (d != null && JVal.Str(d, "id", "") == id) return d;
            }
            return null;
        }

        private static void RemoveBaseProduction(Dictionary<string, object> root, string buildingId)
        {
            IDictionary<string, object> b = FindRowById(root, "buildings", buildingId);
            if (b != null) b.Remove("base_production");
        }

        private static void SetBaseUnit(Dictionary<string, object> root, string buildingId, string unitId)
        {
            IDictionary<string, object> b = FindRowById(root, "buildings", buildingId);
            List<object> rows = JVal.List(b, "base_production");
            if (rows == null || rows.Count == 0) return;
            IDictionary<string, object> row = JVal.AsDict(rows[0]);
            if (row != null) row["unit_id"] = unitId;
        }

        private static void SetBaseCounts(Dictionary<string, object> root, string buildingId, int[] counts)
        {
            IDictionary<string, object> b = FindRowById(root, "buildings", buildingId);
            List<object> rows = JVal.List(b, "base_production");
            if (rows == null || rows.Count == 0) return;
            IDictionary<string, object> row = JVal.AsDict(rows[0]);
            if (row == null) return;
            row["counts"] = new List<object> { counts[0], counts[1], counts[2] };
        }

        private static void SetTestCardEntryCount(Dictionary<string, object> root, string cardId, int count)
        {
            IDictionary<string, object> c = FindRowById(root, "cards", cardId);
            IDictionary<string, object> prod = JVal.Dict(c, "production");
            List<object> entries = JVal.List(prod, "entries");
            if (entries == null || entries.Count == 0) return;
            IDictionary<string, object> e = JVal.AsDict(entries[0]);
            if (e != null) e["count"] = count;
        }

        /// <summary>把某张正式牌改成"完整转换 + 指定人数"（P24 用来验人数越界被校验拦住）。</summary>
        private static void SetCardModeWithEntry(Dictionary<string, object> root, string cardId, string mode, int count)
        {
            IDictionary<string, object> c = FindRowById(root, "cards", cardId);
            if (c == null) return;
            c["production"] = new Dictionary<string, object>
            {
                { "mode", mode },
                {
                    "entries", new List<object>
                    {
                        new Dictionary<string, object>
                        {
                            { "unit_id", "alliance_pikeman" },
                            { "count", count },
                        },
                    }
                },
            };
        }

        private static void SetTestCardMode(Dictionary<string, object> root, string cardId, string mode, bool withEntries)
        {
            IDictionary<string, object> c = FindRowById(root, "cards", cardId);
            var prod = new Dictionary<string, object> { { "mode", mode } };
            if (withEntries)
            {
                prod["entries"] = new List<object>
                {
                    new Dictionary<string, object>
                    {
                        { "unit_id", "alliance_footman" },
                        { "count", 2 },
                    },
                };
            }
            if (c != null) c["production"] = prod;
        }

        private static void AddBuildingStrategy(IDictionary<string, object> root, string buildingId, string strategy)
        {
            IDictionary<string, object> b = FindRowById(root, "buildings", buildingId);
            if (b == null) return;
            List<object> list = JVal.List(b, "strategies");
            if (list == null)
            {
                list = new List<object>();
                b["strategies"] = list;
            }
            if (!list.Any(x => x as string == strategy)) list.Add(strategy);
        }

        /// <summary>
        /// 05A 测试卡（**只在本检查里用**，count=0 不进正式卡池）：
        /// 四种生产方式各一张 —— 完整转换 / 足额替换 / 超额替换 / 追加。
        /// </summary>
        private static IDictionary<string, object> PlanningWithTestCards(IDictionary<string, object> src)
        {
            IDictionary<string, object> d = CloneDict(src);
            var cards = new List<object>();
            List<object> srcCards = JVal.List(src, "cards");
            if (srcCards != null) cards.AddRange(srcCards);
            cards.Add(TestCard("test_convert_knight", "自检·转换骑士", "convert", "alliance_knight", 2));
            cards.Add(TestCard("test_replace_pikeman", "自检·换长枪", "replace", "alliance_pikeman", 3));
            cards.Add(TestCard("test_replace_pikeman_big", "自检·超额换长枪", "replace", "alliance_pikeman", 6));
            cards.Add(TestCard("test_add_crossbow", "自检·追加弩手", "add", "alliance_crossbowman", 2));
            d["cards"] = cards;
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
