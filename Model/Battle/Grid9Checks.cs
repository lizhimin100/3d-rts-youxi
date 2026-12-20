using System;
using System.Collections.Generic;
using System.Linq;

namespace WarIsland.Model
{
    /// <summary>
    /// CAMP_REFORGE_03 正式九格营地验收（G01~G17）。
    ///
    /// 纪律：
    ///   · 全部走真实 Model 调用链：BoardSession / CampaignSession / BattleArena / PlanningConfig；
    ///   · 邻接/坐标/身份只读 <see cref="Grid9Topology"/>（唯一真源），检查侧不重推第二套公式；
    ///   · 正向之外带反向验错：错误邻接 / 旧索引越界 / 错格落子必须被拒；
    ///   · 失败路径断言零扣费 / 零扣次 / 零棋盘变化（状态快照相等且无棋盘事件）。
    /// </summary>
    public static class Grid9Checks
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
            // CAMP_REFORGE_06B：正式开局已改为九格空盘；本专项的布局/占格断言（G02/G07/G09/G10/G16）
            // 迁移为**显式过渡营地测试初态**；G09 同时断言正式数据本身是空盘且校验 0 错误。
            PlanningConfig officialPlanning = PlanningConfig.FromDict(planningDict, units, new List<string>());
            PlanningConfig planning = PlanningConfig.FromDict(TestLayouts.WithTransitionCamp(planningDict), units, notes);
            StatusCatalog statuses = StatusCatalog.FromDict(statusDict, notes);
            LevelSet levels = LevelSet.FromDict(levelsDict, units, notes);
            BattleTuning tuning = BattleTuning.FromDict(tuningDict);
            LevelDef level = levels.Get(levelId) ?? (levels.Levels.Count > 0 ? levels.Levels[0] : null);
            var ctx = new Ctx
            {
                Units = units,
                Rules = rules,
                Planning = planning,
                OfficialPlanning = officialPlanning,
                Levels = levels,
                LevelDict = FindLevelDict(levelsDict, levelId),
                ShellDict = shellDict,
                LayoutDict = layoutDict,
                EncounterDict = encounterDict,
                TuningDict = tuningDict,
                Tuning = tuning,
                Statuses = statuses,
            };
            if (ctx.LevelDict == null || level == null)
            {
                report.Expect(false, "[G01] 找到关卡 " + levelId);
                return report;
            }

            CheckG01(report, ctx);
            CheckG02(report, ctx);
            CheckG03(report, ctx);
            CheckG04(report, ctx);
            CheckG05(report, ctx);
            CheckG06(report, ctx);
            CheckG07(report, ctx);
            CheckG08(report, ctx);
            CheckG09(report, ctx);
            CheckG10(report, ctx);
            CheckG11(report, ctx);
            CheckG12(report, ctx);
            CheckG13(report, ctx);
            CheckG14(report, ctx);
            CheckG15(report, ctx);
            CheckG16(report, ctx);
            CheckG17(report, ctx);
            return report;
        }

        private sealed class Ctx
        {
            public UnitCatalog Units;
            public CombatRules Rules;
            public PlanningConfig Planning;
            public PlanningConfig OfficialPlanning;
            public LevelSet Levels;
            public IDictionary<string, object> LevelDict;
            public IDictionary<string, object> ShellDict;
            public IDictionary<string, object> LayoutDict;
            public IDictionary<string, object> EncounterDict;
            public IDictionary<string, object> TuningDict;
            public BattleTuning Tuning;
            public StatusCatalog Statuses;
        }

        // =================================================================
        // G01：正式入口仅 9 个合法格
        // =================================================================
        private static void CheckG01(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121701);
            BoardSession b = s.Board;
            var ids = new HashSet<int>(b.Arena.Tiles.Select(t => t.Index));
            bool exactlyNine = b.Arena.Tiles.Count == 9 && b.Arena.TileCount == 9;
            bool legalSet = ids.SetEquals(Enumerable.Range(Grid9Topology.FirstTile, Grid9Topology.CellCount));
            bool allActive = b.Arena.Tiles.All(t => b.Arena.IsActive(t.Index));
            bool oldRejected = !b.Arena.IsActive(1) && !b.Arena.IsActive(11) && !b.Arena.IsActive(19)
                && !b.Arena.IsActive(29) && !b.CanPlaceAt(11) && !b.CanPlaceAt(29);
            BattleArena battleArena = BattleArena.FromDict(ctx.LevelDict, ctx.ShellDict, ctx.LayoutDict,
                ctx.EncounterDict, ctx.Units, ctx.TuningDict);
            int battleBuildTiles = battleArena.Tiles.Count(t => t.Side == RegionKinds.Player && t.Role == "build");
            report.Expect(exactlyNine && legalSet && allActive && oldRejected && battleBuildTiles == 9,
                "[G01] 正式入口仅 9 个合法格（2..10），旧 20 格的 11/19/29 全部非法、无隐藏格",
                $"board={b.Arena.Tiles.Count} battle={battleBuildTiles} legalSet={legalSet} oldRejected={oldRejected}");
        }

        // =================================================================
        // G02：A1~B4 身份与默认顺序稳定
        // =================================================================
        private static void CheckG02(CheckReport report, Ctx ctx)
        {
            string[] expectIds = { "A1", "A2", "A3", "A4", "A5", "B1", "B2", "B3", "B4" };
            bool idsOk = Grid9Topology.Cells.Length == 9;
            for (int i = 0; i < expectIds.Length && idsOk; i++)
            {
                Grid9Cell c = Grid9Topology.Cells[i];
                if (c.Id != expectIds[i] || c.Tile != 2 + i || Grid9Topology.IdOf(c.Tile) != expectIds[i]
                    || Grid9Topology.TileOf(expectIds[i]) != c.Tile || Grid9Topology.OrderOf(c.Tile) != i)
                    idsOk = false;
            }
            CampaignSession s = NewSession(ctx, 2026121702);
            List<int> expectedEmpty = new List<int> { 2, 4, 6, 8, 9, 10 }; // A1,A3,A5,B2,B3,B4（开局占 A2/A4/B1）
            List<int> actualEmpty = s.Board.EmptyTiles().OrderBy(t => s.Board.Arena.OrderOf(t)).ToList();
            bool emptyOrder = actualEmpty.SequenceEqual(expectedEmpty);
            bool nextFill = s.Board.NextFillTile() == 2 && s.Board.NextFillCol == 0 && s.Board.NextFillRow == 0;
            report.Expect(idsOk && emptyOrder && nextFill,
                "[G02] A1~B4 身份与默认空间顺序稳定（A1→…→A5→B1→…→B4），空格按顺序取",
                $"idsOk={idsOk} empties={string.Join(",", actualEmpty)} next={s.Board.NextFillTile()}");
        }

        // =================================================================
        // G03：上 5 下 4 及半格错位几何
        // =================================================================
        private static void CheckG03(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121703);
            BoardArena a = s.Board.Arena;
            TacticalTile[] rowA = Enumerable.Range(0, 5).Select(i => a.Tile(Grid9Topology.TileAt(i, 0))).ToArray();
            TacticalTile[] rowB = Enumerable.Range(0, 4).Select(i => a.Tile(Grid9Topology.TileAt(i, 1))).ToArray();
            bool rowsCount = rowA.All(t => t != null) && rowB.All(t => t != null);
            bool geom = rowsCount;
            if (rowsCount)
            {
                geom = rowA.All(t => Math.Abs(t.Z - rowA[0].Z) < 0.01)
                    && rowB.All(t => Math.Abs(t.Z - rowB[0].Z) < 0.01)
                    && rowA[0].Z < rowB[0].Z;
                double pitch = rowA[1].X - rowA[0].X;
                for (int i = 0; i < 4 && geom; i++)
                {
                    double mid = (rowA[i].X + rowA[i + 1].X) * 0.5;
                    if (Math.Abs(rowB[i].X - mid) > 0.02) geom = false;
                    if (i > 0 && Math.Abs((rowB[i].X - rowB[i - 1].X) - pitch) > 0.02) geom = false;
                }
                double aCenter = (rowA[0].X + rowA[4].X) * 0.5;
                double bCenter = (rowB[0].X + rowB[3].X) * 0.5;
                if (Math.Abs(aCenter - bCenter) > 0.02) geom = false;
                if (rowA.Concat(rowB).Any(t => t.Width < 7.0 - 1e-6 || t.Depth < 7.0 - 1e-6)) geom = false;
            }
            // 反向：B1 不居中于 A1 正下（错位存在），且上排 5 / 下排 4。
            bool notStacked = rowsCount && Math.Abs(rowB[0].X - rowA[0].X) > 3.0;
            report.Expect(rowsCount && geom && notStacked,
                "[G03] 上 5 下 4 及半格错位几何（B 排居中对齐、每格错开半个中心距、7×7 不缩小）",
                rowsCount
                    ? $"pitch={rowA[1].X - rowA[0].X:0.##} stagger={rowB[0].X - rowA[0].X:0.##} " +
                      $"A_z={rowA[0].Z:0.##} B_z={rowB[0].Z:0.##}"
                    : "tiles missing");
        }

        // =================================================================
        // G04：15 条无向邻接边准确
        // =================================================================
        private static void CheckG04(CheckReport report, Ctx ctx)
        {
            var expect = new HashSet<string>
            {
                EdgeKey(2, 3), EdgeKey(3, 4), EdgeKey(4, 5), EdgeKey(5, 6),
                EdgeKey(7, 8), EdgeKey(8, 9), EdgeKey(9, 10),
                EdgeKey(7, 2), EdgeKey(7, 3),
                EdgeKey(8, 3), EdgeKey(8, 4),
                EdgeKey(9, 4), EdgeKey(9, 5),
                EdgeKey(10, 5), EdgeKey(10, 6),
            };
            List<KeyValuePair<int, int>> actual = Grid9Topology.Edges();
            var actualSet = new HashSet<string>(actual.Select(e => EdgeKey(e.Key, e.Value)));
            bool count = actual.Count == Grid9Topology.EdgeCount && actual.Count == 15;
            bool exact = actualSet.SetEquals(expect);
            bool symmetric = true;
            foreach (Grid9Cell c in Grid9Topology.Cells)
            {
                foreach (int n in Grid9Topology.Neighbors(c.Tile))
                {
                    if (!Grid9Topology.Neighbors(n).Contains(c.Tile)) symmetric = false;
                    if (n == c.Tile) symmetric = false;
                }
            }
            // 反向验错：错误邻接不得混入（A1-B2 / A1-A3 / A1-A5 / B1-B3 / A2-A4 都不相邻）。
            bool wrongAbsent = !actualSet.Contains(EdgeKey(2, 8)) && !actualSet.Contains(EdgeKey(2, 4))
                && !actualSet.Contains(EdgeKey(2, 6)) && !actualSet.Contains(EdgeKey(7, 9))
                && !actualSet.Contains(EdgeKey(3, 5)) && actualSet.Contains(EdgeKey(3, 7));
            report.Expect(count && exact && symmetric && wrongAbsent,
                "[G04] 15 条无向邻接边准确（同排 4+3 / 跨行 8），双向一致且无错误邻接",
                $"edges={actual.Count} exact={exact} symmetric={symmetric} wrongAbsent={wrongAbsent}");
        }

        private static string EdgeKey(int a, int b) => a < b ? $"{a}-{b}" : $"{b}-{a}";

        // =================================================================
        // G05：左右边界及跨行双向关系
        // =================================================================
        private static void CheckG05(CheckReport report, Ctx ctx)
        {
            int tA1 = Grid9Topology.TileOf("A1"), tA5 = Grid9Topology.TileOf("A5");
            int tB1 = Grid9Topology.TileOf("B1"), tB4 = Grid9Topology.TileOf("B4");
            bool bounds = Grid9Topology.Left(tA1) == 0 && Grid9Topology.Right(tA5) == 0
                && Grid9Topology.Left(tB1) == 0 && Grid9Topology.Right(tB4) == 0
                && Grid9Topology.Right(tA1) == Grid9Topology.TileOf("A2")
                && Grid9Topology.Left(Grid9Topology.TileOf("A2")) == tA1
                && Grid9Topology.Right(tB1) == Grid9Topology.TileOf("B2")
                && Grid9Topology.Left(Grid9Topology.TileOf("B2")) == tB1;
            bool crossOk = CrossEquals("A1", "B1")
                && CrossEquals("A2", "B1", "B2")
                && CrossEquals("A3", "B2", "B3")
                && CrossEquals("A4", "B3", "B4")
                && CrossEquals("A5", "B4")
                && CrossEquals("B1", "A1", "A2")
                && CrossEquals("B2", "A2", "A3")
                && CrossEquals("B3", "A3", "A4")
                && CrossEquals("B4", "A4", "A5");
            // 反向：A1 与 A5 只有一个跨行邻居；不存在 A 行同排“跨行”边。
            bool reverse = Grid9Topology.CrossNeighbors(tA1).Count == 1
                && Grid9Topology.CrossNeighbors(tA5).Count == 1
                && !Grid9Topology.Neighbors(tA1).Contains(Grid9Topology.TileOf("A3"));
            report.Expect(bounds && crossOk && reverse,
                "[G05] 左右边界（A1/A5/B1/B4 无越界邻）与跨行双向关系 B1↔A1,A2 … B4↔A4,A5",
                $"bounds={bounds} cross={crossOk} reverse={reverse}");
        }

        private static bool CrossEquals(string id, params string[] want)
        {
            int tile = Grid9Topology.TileOf(id);
            var got = new HashSet<int>(Grid9Topology.CrossNeighbors(tile));
            var exp = new HashSet<int>(want.Select(Grid9Topology.TileOf));
            if (!got.SetEquals(exp)) return false;
            foreach (int w in exp)
            {
                if (!Grid9Topology.CrossNeighbors(w).Contains(tile)) return false;
            }
            return true;
        }

        // =================================================================
        // G06：越界和不存在格拒绝
        // =================================================================
        private static void CheckG06(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121706);
            BoardSession b = s.Board;
            bool coordsRejected = Grid9Topology.TileAt(-1, 0) == 0 && Grid9Topology.TileAt(5, 0) == 0
                && Grid9Topology.TileAt(4, 1) == 0 && Grid9Topology.TileAt(0, 2) == 0
                && Grid9Topology.TileAt(0, -1) == 0 && Grid9Topology.TileOf("A6") == 0
                && Grid9Topology.TileOf("B5") == 0 && Grid9Topology.OrderOf(999) == int.MaxValue;
            bool arenaRejected = b.Arena.TileAt(5, 0) == 0 && b.Arena.TileAt(4, 1) == 0
                && !b.CanPlaceAt(0) && !b.CanPlaceAt(-1) && !b.CanPlaceAt(999) && !b.CanPlaceAt(1);
            string before = CaptureState(s);
            b.DrainEvents();
            CardInstance card = b.Match.NewInstance("build_barracks", 1, false, false);
            b.Match.AddToHand(card);
            string withCard = CaptureState(s);
            int badTile = b.PlaceBuild(card.Token, 11);
            int badTile2 = b.PlaceBuild(card.Token, 299);
            BlueprintPreview bp = s.PreviewBlueprint("farm", 11);
            bool rejected = badTile == 0 && badTile2 == 0 && !bp.Valid && bp.Reason == BlueprintReasons.IllegalTile
                && withCard == CaptureState(s) && b.DrainEvents().Count == 0;
            report.Expect(coordsRejected && arenaRejected && rejected,
                "[G06] 越界与不存在格拒绝（tile=0/1/11/999、col/row 越界、无效蓝图目标全部拒绝且无副作用）",
                $"coords={coordsRejected} arena={arenaRejected} rejected={rejected} bp={bp.Reason}");
        }

        // =================================================================
        // G07：同格重复占用拒绝（异名建筑不能覆盖；同名走升星不重复占格）
        // =================================================================
        private static void CheckG07(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121707);
            BoardSession b = s.Board;
            int farmTile = Grid9Topology.TileOf("B1");
            int barracksTile = Grid9Topology.TileOf("A2");
            string before = CaptureState(s);
            b.DrainEvents();
            CardInstance wrong = b.Match.NewInstance("build_barracks", 1, false, false);
            b.Match.AddToHand(wrong);
            string withCard = CaptureState(s);
            TargetCheck check = b.CheckTarget(wrong.Token, farmTile);
            int placed = b.PlaceBuild(wrong.Token, farmTile);
            bool rejected = !check.Ok && placed == 0 && withCard == CaptureState(s)
                && b.BuildingAt(farmTile)?.DefId == "farm"
                && b.DrainEvents().Count == 0
                && b.Buildings.Count == 3;
            // 同名同星：原地升星，不产生第二座占用同一格的建筑。
            CardInstance same = b.Match.NewInstance("build_barracks", 1, false, false);
            b.Match.AddToHand(same);
            int stacked = b.PlaceBuild(same.Token, barracksTile);
            bool upgradeNotDuplicate = stacked == barracksTile && b.BuildingAt(barracksTile)?.Star == 2
                && b.Buildings.Count == 3;
            report.Expect(rejected && upgradeNotDuplicate,
                "[G07] 同格重复占用拒绝（异名建筑不可覆盖，同名走原地升星不重复占格）",
                $"rejected={rejected} placed={placed} stacked={stacked} n={b.Buildings.Count}");
        }

        // =================================================================
        // G08：9 格铺满后继续建造安全拒绝
        // =================================================================
        private static void CheckG08(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121708);
            BoardSession b = s.Board;
            foreach (int tile in new List<int>(b.EmptyTiles()))
            {
                b.Match.AddCp(10);
                CardInstance c = b.Match.NewInstance("build_barracks", 1, false, false);
                b.Match.AddToHand(c);
                b.PlaceBuild(c.Token, tile);
            }
            bool full = b.Buildings.Count == 9 && b.EmptyTiles().Count == 0 && b.NextFillTile() == 0
                && b.PlaceableTiles().Count == 0;
            CardInstance blocked = b.Match.NewInstance("build_town_hall", 1, false, false);
            b.Match.AddToHand(blocked);
            int handBefore = b.Match.Hand.Count;
            int cpBefore = b.Match.Cp;
            b.Match.AddCp(5);
            int cpWith = b.Match.Cp;
            string before = CaptureState(s);
            b.DrainEvents();
            TargetCheck check = b.CheckTarget(blocked.Token, Grid9Topology.TileOf("B1"));
            PlayResult play = b.PlayAt(blocked.Token, Grid9Topology.TileOf("B1"));
            bool safeReject = !check.Ok && !play.Ok && CaptureState(s) == before
                && b.DrainEvents().Count == 0 && b.Buildings.Count == 9 && b.Match.Hand.Count == handBefore;
            report.Expect(full && safeReject,
                "[G08] 9 格铺满后继续建造安全拒绝（零扣费/不丢牌/不产生幽灵建筑）",
                $"full={full} check={check.Reason} play={play.Reason} cp={cpBefore}->{cpWith}->{b.Match.Cp} n={b.Buildings.Count}");
        }

        // =================================================================
        // G09：旧开局 3 座建筑合法（A2 兵营 / B1 农场 / A4 哨塔）
        // =================================================================
        private static void CheckG09(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121709);
            BoardSession b = s.Board;
            bool positions = b.Buildings.Count == 3
                && b.BuildingAt(Grid9Topology.TileOf("A2"))?.DefId == "barracks"
                && b.BuildingAt(Grid9Topology.TileOf("B1"))?.DefId == "farm"
                && b.BuildingAt(Grid9Topology.TileOf("A4"))?.DefId == "watchtower"
                && b.Buildings.All(x => Grid9Topology.IsLegalTile(x.Tile));
            // CAMP_REFORGE_05B：过渡开局位置保持不动；粮食给养改为同排紧邻单格 → B1 农场不再跨行给养 A2。
            CellBuff food = b.BuffAt(Grid9Topology.TileOf("A2"));
            bool foodOk = food.UnitsAdd == 0 && food.ExternalAdds.Count == 0;
            // CAMP_REFORGE_06B：正式数据 = 九格空盘开局（board.start=[]）；G09 只验证显式测试初态。
            BoardSession officialBoard = BoardSession.Create(ctx.OfficialPlanning, ctx.Units,
                ctx.ShellDict, ctx.LayoutDict, 2026121709, new List<string>());
            officialBoard.BeginPlanning();
            bool formalEmpty = ctx.OfficialPlanning.StartBuildings.Count == 0
                && officialBoard.Buildings.Count == 0
                && ctx.OfficialPlanning.Validate(ctx.Units).Count == 0;
            report.Expect(positions && foodOk && formalEmpty,
                "[G09] 显式测试初态 3 座建筑位置合法（A2 兵营 / B1 农场 / A4 哨塔）；正式数据为空盘（0 建筑，校验 0 错误）",
                $"positions={positions} food={food.UnitsAdd} formalEmpty={formalEmpty} slots={string.Join("/", b.Buildings.Select(x => Grid9Topology.IdOf(x.Tile) + ":" + x.DefId))}");
        }

        // =================================================================
        // G10：正式蓝图在九格新建及升星（正式费用，无注入）
        // =================================================================
        private static void CheckG10(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121710);
            BoardSession b = s.Board;
            int farmTile = Grid9Topology.TileOf("B1");
            int barracksTile = Grid9Topology.TileOf("A2");
            BoardBuilding farmObj = b.BuildingAt(farmTile);
            BlueprintResult up = s.ExecuteBlueprintAt("farm", farmTile);
            BlueprintResult build = s.ExecuteBlueprintAt("barracks", Grid9Topology.TileOf("A1"));
            BoardBuilding newBarracks = b.BuildingAt(Grid9Topology.TileOf("A1"));
            bool upOk = up.Ok && up.Action == "upgrade" && up.CostCp == 0 && b.BuildingAt(farmTile)?.Star == 2
                && ReferenceEquals(b.BuildingAt(farmTile), farmObj);
            bool buildOk = build.Ok && build.Action == "build" && build.CostCp == 0
                && newBarracks?.DefId == "barracks" && newBarracks.Star == 1;
            BlueprintPreview upPreview = s.PreviewBlueprint("watchtower", Grid9Topology.TileOf("A4"));
            bool shared = b.BlueprintUsesRemaining("farm") == 0 && b.BlueprintUsesRemaining("barracks") == 0
                && b.BlueprintUsesRemaining("watchtower") == 1 && upPreview.Valid
                && upPreview.IsUpgrade && upPreview.CostCp == 0;
            report.Expect(upOk && buildOk && shared,
                "[G10] 正式蓝图在九格新建及升星（农场升星 1→2 / 兵营新建于 A1，费用复用基础同价，次数独立）",
                $"up={upOk}/{up.Reason} build={buildOk}/{build.Reason} uses={b.BlueprintUsesRemaining("farm")}/{b.BlueprintUsesRemaining("barracks")}/{b.BlueprintUsesRemaining("watchtower")}");
        }

        // =================================================================
        // G11：普通牌生产预览与正式结果一致
        // =================================================================
        private static void CheckG11(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121711);
            BoardSession b = s.Board;
            int tile = Grid9Topology.TileOf("A2");
            CardInstance card = b.Match.NewInstance("attack_infantry", 1, false, false);
            b.Match.AddToHand(card);
            ProductionPreview preview = b.PreviewProduction(card.Token, tile);
            int armyBefore = b.Match.Army.Count;
            PlayResult play = b.PlayAt(card.Token, tile);
            int previewUnits = preview.Rows.Sum(r => r.Squad.Units);
            var added = b.Match.Army.Skip(armyBefore).ToList();
            bool ok = preview.Valid && preview.Complete && preview.Rows.Count > 0
                && preview.Rows.All(r => r.Squad.SourceTile == tile && r.Squad.SourceBuilding == "barracks")
                && play.Ok && play.Produced == previewUnits && added.Count == preview.Rows.Count
                && added.Sum(x => x.Units) == previewUnits
                && added.All(x => x.SourceTile == tile && x.SourceBuilding == "barracks");
            report.Expect(ok,
                "[G11] 普通牌生产预览与正式结果一致（预览行 = 实际落地新增单兵，来源格/来源建筑一致）",
                $"preview={preview.Valid}/{previewUnits} play={play.Ok}/{play.Produced} added={added.Count}");
        }

        // =================================================================
        // G12：取消拖牌无副作用
        // =================================================================
        private static void CheckG12(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121712);
            BoardSession b = s.Board;
            int tile = Grid9Topology.TileOf("A2");
            CardInstance hand = b.Match.InstanceOf("attack_infantry");
            CardInstance build = b.Match.NewInstance("build_barracks", 1, false, false);
            b.Match.AddToHand(build);
            string before = CaptureState(s);
            b.DrainEvents();
            TargetCheck c0 = b.CheckTarget(hand.Token, tile);
            for (int i = 0; i < 8; i++)
            {
                b.PreviewProduction(hand.Token, tile);
                b.CheckTarget(build.Token, Grid9Topology.TileOf("B2"));
                s.PreviewBlueprint("farm", Grid9Topology.TileOf("B1"));
            }
            string after = CaptureState(s);
            bool ok = c0.Ok && before == after && b.DrainEvents().Count == 0
                && b.Match.Cp == 3 && b.Match.Hand.Count == 6 && b.Match.Army.Count == 0;
            report.Expect(ok, "[G12] 取消拖牌/反复预览无副作用（CP / 手牌 / 次数 / 棋盘 / 事件全不变）",
                $"before==after:{before == after} cp={b.Match.Cp} hand={b.Match.Hand.Count}");
        }

        // =================================================================
        // G13：A 行及 B 行目标命中（Model 判定层）
        // =================================================================
        private static void CheckG13(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121713);
            BoardSession b = s.Board;
            CardInstance attack = b.Match.NewInstance("attack_infantry", 1, false, false);
            CardInstance build = b.Match.NewInstance("build_barracks", 1, false, false);
            b.Match.AddToHand(attack);
            b.Match.AddToHand(build);
            TargetCheck aRow = b.CheckTarget(attack.Token, Grid9Topology.TileOf("A2"));
            TargetCheck bRowBuild = b.CheckTarget(build.Token, Grid9Topology.TileOf("B3"));
            TargetCheck bRowStack = b.CheckTarget(build.Token, Grid9Topology.TileOf("B2"));
            bool ok = aRow.Ok && bRowBuild.Ok && bRowStack.Ok
                && b.BuildingAt(Grid9Topology.TileOf("B3")) == null;
            report.Expect(ok,
                "[G13] A 行与 B 行正式目标命中（A2 兵营接进攻牌 / B3 空格与 B2 空格接建造牌，无跨格串位）",
                $"A2={aRow.Ok} B3={bRowBuild.Ok} B2={bRowStack.Ok}");
        }

        // =================================================================
        // G14：半格空白 / 棋盘外不得命中（格子集合与越界格拒绝）
        // =================================================================
        private static void CheckG14(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121714);
            BoardSession b = s.Board;
            // 九格真实几何：A 排左端与 B 排左端之间的空白半格、A/B 两排之间的横向缝、四边外侧，
            // 都不属于任何合法格；且任意两格中心距 > 选中半宽和（不竞争同一落点）。
            bool noBlankCell = Grid9Topology.TileAt(-1, 0) == 0 && Grid9Topology.TileAt(4, 1) == 0
                && b.Arena.Tile(Grid9Topology.TileOf("A1")) != null;
            CardInstance badBuild = b.Match.NewInstance("build_barracks", 1, false, false);
            CardInstance badAttack = b.Match.NewInstance("attack_infantry", 1, false, false);
            b.Match.AddToHand(badBuild);
            b.Match.AddToHand(badAttack);
            bool outsideRejected = b.PlaceBuild(badBuild.Token, 0) == 0
                && !b.CheckTarget(badAttack.Token, 11).Ok;
            bool noOverlap = true;
            IReadOnlyList<TacticalTile> tiles = b.Arena.Tiles;
            for (int i = 0; i < tiles.Count; i++)
            {
                for (int j = i + 1; j < tiles.Count; j++)
                {
                    double dx = Math.Abs(tiles[i].X - tiles[j].X);
                    double dz = Math.Abs(tiles[i].Z - tiles[j].Z);
                    // 命中带半宽 = 半格 + 0.35m 松弛（表现层同一常量）；任意两格不得重叠。
                    bool overlapX = dx < tiles[i].Width * 0.5 + tiles[j].Width * 0.5 + 0.70 - 1e-6;
                    bool overlapZ = dz < tiles[i].Depth * 0.5 + tiles[j].Depth * 0.5 + 0.70 - 1e-6;
                    if (overlapX && overlapZ) noOverlap = false;
                }
            }
            report.Expect(noBlankCell && outsideRejected && noOverlap,
                "[G14] 半格空白与棋盘外不命中（无越界格/无重叠命中区，两格不竞争同一次落点）",
                $"noBlank={noBlankCell} outside={outsideRejected} noOverlap={noOverlap}");
        }

        // =================================================================
        // G15：军团陈列与来源建筑对应正确
        // =================================================================
        private static void CheckG15(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121715);
            BoardSession b = s.Board;
            int tile = Grid9Topology.TileOf("A2");
            CardInstance card = b.Match.NewInstance("attack_infantry", 1, false, false);
            b.Match.AddToHand(card);
            PlayResult r = b.PlayAt(card.Token, tile);
            var army = b.Match.Army.Where(x => x.SourceTile == tile).ToList();
            bool sourceOk = r.Ok && army.Count > 0
                && army.All(x => x.SourceBuilding == "barracks" && x.Star == 1)
                && b.Match.Army.All(x => Grid9Topology.IsLegalTile(x.SourceTile));
            // 敌我来源区分：同一格产出的单位来源格全是该格，不会漂到旧 20 格的其它编号。
            report.Expect(sourceOk,
                "[G15] 军团陈列与来源建筑对应正确（新增单兵全部归属 A2 兵营；来源格落在九格内）",
                $"ok={r.Ok} army={army.Count} tiles={string.Join(",", army.Select(x => Grid9Topology.IdOf(x.SourceTile)))}");
        }

        // =================================================================
        // G16：新遭遇重新初始化无残留
        // =================================================================
        private static void CheckG16(CheckReport report, Ctx ctx)
        {
            CampaignSession first = NewSession(ctx, 2026121716);
            BoardSession fb = first.Board;
            first.ExecuteBlueprintAt("farm", Grid9Topology.TileOf("B1"));
            CardInstance c = fb.Match.NewInstance("build_barracks", 1, true, true);
            fb.Match.AddToHand(c);
            fb.PlaceBuild(c.Token, Grid9Topology.TileOf("A1"));
            bool dirty = fb.Buildings.Count == 4 || fb.BuildingAt(Grid9Topology.TileOf("B1"))?.Star == 2;
            CampaignSession second = NewSession(ctx, 2026121717);
            BoardSession sb = second.Board;
            bool clean = sb.Buildings.Count == 3 && sb.BuildingAt(Grid9Topology.TileOf("A1")) == null
                && sb.BuildingAt(Grid9Topology.TileOf("B1"))?.Star == 1
                && sb.Match.Cp == 3 && sb.Match.Hand.Count == 5
                && sb.BlueprintUsesRemaining("farm") == 1
                && sb.BlueprintUsesRemaining("barracks") == 1
                && sb.BlueprintUsesRemaining("watchtower") == 1;
            dirty = fb.Buildings.Count == 4 || fb.BuildingAt(Grid9Topology.TileOf("B1"))?.Star == 2;
            report.Expect(dirty && clean,
                "[G16] 新遭遇重新初始化无残留（棋盘/建筑/CP/手牌/次数恢复初始，无幽灵建筑）",
                $"dirty={dirty} clean={clean} n={sb.Buildings.Count} cp={sb.Match.Cp} hand={sb.Match.Hand.Count}");
        }

        // =================================================================
        // G17：正式模拟不再依赖旧 20 格可用空间
        // =================================================================
        private static void CheckG17(CheckReport report, Ctx ctx)
        {
            // CAMP_REFORGE_06B：直接吃正式空盘，确认自动规划器不依赖旧预放建筑 / 旧建造牌。
            BattleArena arena = BattleArena.FromDict(ctx.LevelDict, ctx.ShellDict, ctx.LayoutDict,
                ctx.EncounterDict, ctx.Units, ctx.TuningDict);
            var s = new CampaignSession(ctx.Units, ctx.Rules, ctx.OfficialPlanning, arena, 2026121718, false,
                -1.0, -1.0, ctx.TuningDict, ctx.Statuses, null, null, null, -1.0);
            s.BeginPlanning();
            BoardSession b = s.Board;
            int before = b.Buildings.Count;
            ScriptedPlanner.Plan(b);
            bool builtFromEmpty = before == 0 && b.Buildings.Count > before;
            bool blueprintUsed = b.BlueprintUsesRemaining("barracks") == 0 ||
                                 b.BlueprintUsesRemaining("farm") == 0 ||
                                 b.BlueprintUsesRemaining("watchtower") == 0;
            bool allLegal = b.Buildings.All(x => Grid9Topology.IsLegalTile(x.Tile));
            bool noOld = b.Arena.Tiles.All(t => t.Index >= 2 && t.Index <= 10);
            bool layoutActive = true;
            List<object> active = JVal.List(ctx.LayoutDict, "active_tiles");
            if (active != null)
            {
                foreach (object o in active)
                {
                    int t = JVal.ToInt(o, 0);
                    if (t == Grid9Topology.KeepTile) continue;
                    if (!Grid9Topology.IsLegalTile(t)) layoutActive = false;
                }
            }
            report.Expect(builtFromEmpty && blueprintUsed && allLegal && noOld && layoutActive,
                "[G17] 正式空盘可被真实 ScriptedPlanner 经蓝图命令建起营地（不依赖旧预放建筑 / 旧建造牌，落点全在九格内）",
                $"n={before}->{b.Buildings.Count} built={builtFromEmpty} bpUsed={blueprintUsed} allLegal={allLegal} noOld={noOld} layoutActive={layoutActive}");
        }

        // =================================================================
        // 辅助
        // =================================================================
        private static CampaignSession NewSession(Ctx ctx, int seed)
        {
            BattleArena arena = BattleArena.FromDict(ctx.LevelDict, ctx.ShellDict, ctx.LayoutDict,
                ctx.EncounterDict, ctx.Units, ctx.TuningDict);
            var session = new CampaignSession(ctx.Units, ctx.Rules, ctx.Planning, arena, seed, false,
                -1.0, -1.0, ctx.TuningDict, ctx.Statuses, null, null, null, -1.0);
            session.BeginPlanning();
            return session;
        }

        private static string CaptureState(CampaignSession s)
        {
            BoardSession board = s.Board;
            var sb = new System.Text.StringBuilder();
            sb.Append("cp=").Append(s.Match.Cp).Append(';');
            sb.Append("hand=").Append(s.Match.Hand.Count).Append(';');
            sb.Append("army=").Append(s.Match.Army.Count).Append(';');
            var buildings = new List<BoardBuilding>(board.Buildings);
            buildings.Sort((a, b) => a.Tile.CompareTo(b.Tile));
            foreach (BoardBuilding b in buildings)
                sb.Append($"b{b.Tile}:{b.DefId}:{b.Star};");
            foreach (string id in new[] { "barracks", "farm", "watchtower" })
                sb.Append($"u{id}={board.BlueprintUsesRemaining(id)};");
            return sb.ToString();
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
