using System;
using System.Collections.Generic;
using System.Linq;

namespace WarIsland.Model
{
    /// <summary>
    /// CAMP_REFORGE_04 建筑行动验收（A01~A26 + CASE_1~CASE_5）。
    ///
    /// 纪律：
    ///   · 全部走真实 Model 调用链：BoardSession / CampaignSession / PlanningMatch / ArmyPlan；
    ///   · 行动、预览、事务、身份与快照只读 Model 真值，检查侧不重写公式；
    ///   · 每条正向都配反向（行动不足 / 过期身份 / 满星 / 非法落点必须被拒且零变化）；
    ///   · 隔离测试配置只在 A05（同一建筑同时挂征募 + 工事）里用，并在标签里写明"测试专用构造"。
    /// </summary>
    public static class CampActionChecks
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
            };
            if (ctx.LevelDict == null || level == null)
            {
                report.Expect(false, "[A01] 找到关卡 " + levelId);
                return report;
            }

            CheckA01(report, ctx);
            CheckA02(report, ctx);
            CheckA03(report, ctx);
            CheckA04(report, ctx);
            CheckA05(report, ctx);
            CheckA06(report, ctx);
            CheckA07(report, ctx);
            CheckA08(report, ctx);
            CheckA09(report, ctx);
            CheckA10(report, ctx);
            CheckA11(report, ctx);
            CheckA12(report, ctx);
            CheckA13(report, ctx);
            CheckA14(report, ctx);
            CheckA15(report, ctx);
            CheckA16(report, ctx);
            CheckA17(report, ctx);
            CheckA18(report, ctx);
            CheckA19(report, ctx);
            CheckA20(report, ctx);
            CheckA21(report, ctx);
            CheckA22(report, ctx);
            CheckA23(report, ctx);
            CheckA24(report, ctx);
            CheckA25(report, ctx);
            CheckA26(report, ctx);
            CheckCase1(report, ctx);
            CheckCase2(report, ctx);
            CheckCase3(report, ctx);
            CheckCase4(report, ctx);
            CheckCase5(report, ctx);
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
            public IDictionary<string, object> PlanningDict;
            public BattleTuning Tuning;
            public StatusCatalog Statuses;
        }

        // 正式九格：A1..A5 = 2..6，B1..B4 = 7..10。
        private static readonly int A1 = Grid9Topology.TileOf("A1");
        private static readonly int A2 = Grid9Topology.TileOf("A2");
        private static readonly int A3 = Grid9Topology.TileOf("A3");
        private static readonly int A4 = Grid9Topology.TileOf("A4");
        private static readonly int A5 = Grid9Topology.TileOf("A5");
        private static readonly int B1 = Grid9Topology.TileOf("B1");
        private static readonly int B2 = Grid9Topology.TileOf("B2");
        private static readonly int B3 = Grid9Topology.TileOf("B3");
        private static readonly int B4 = Grid9Topology.TileOf("B4");

        // =================================================================
        // A01 开局建筑各有 1 次行动
        // =================================================================
        private static void CheckA01(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121801);
            BoardSession b = s.Board;
            var ids = new HashSet<int>();
            bool actionsOk = b.Buildings.Count == 3;
            foreach (BoardBuilding bb in b.Buildings)
            {
                if (bb.ActionsLeft != 1 || bb.ActionsMax != 1) actionsOk = false;
                if (bb.Id <= 0 || !ids.Add(bb.Id)) actionsOk = false;
            }
            report.Expect(actionsOk,
                "[A01] 开局建筑各有 1 次行动（3 座，各自 1/1，实例身份唯一）",
                string.Join("/", b.Buildings.Select(x => $"{x.DefId}#{x.Id}@a{x.ActionsLeft}/{x.ActionsMax}")));
        }

        // =================================================================
        // A02 新建当轮可立即生产
        // =================================================================
        private static void CheckA02(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121802);
            s.Match.AddCp(10, true);
            BoardBuilding nb = BuildAt(s, "build_barracks", B3);
            int builtActions = nb != null ? nb.ActionsLeft : 0;
            CardInstance card = Give(s, "attack_infantry");
            PlayResult play = s.PlayCardAt(card.Token, B3);
            bool ok = nb != null && builtActions == 1 && play.Ok && play.Produced > 0
                && nb.ActionsLeft == 0
                && s.Match.Army.Any(x => x.SourceTile == B3 && x.SourceBuildingId == nb.Id);
            report.Expect(ok,
                "[A02] 新建建筑当轮可立即生产（B3 新兵营 1 次行动 → 首张训练牌直接产出并扣到 0）",
                $"built={nb?.Id} actions={builtActions} produced={play.Produced} reason={play.Reason}");
        }

        // =================================================================
        // A03 同建筑正式连续训练第二次被拒
        // =================================================================
        private static void CheckA03(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121803);
            CardInstance first = Give(s, "attack_infantry");
            CardInstance second = Give(s, "attack_infantry");
            PlayResult p1 = s.PlayCardAt(first.Token, A2);
            int cpAfter1 = s.Match.Cp;
            int armyAfter1 = s.Match.Army.Count;
            string before = CaptureState(s);
            s.Board.DrainEvents();
            TargetCheck check = s.Board.CheckTarget(second.Token, A2);
            PlayResult p2 = s.PlayCardAt(second.Token, A2);
            bool ok = p1.Ok && !check.Ok && check.Reason == TargetReasons.NoAction
                && !p2.Ok && p2.Reason == TargetReasons.NoAction
                && CaptureState(s) == before && s.Board.DrainEvents().Count == 0
                && s.Match.Cp == cpAfter1 && s.Match.Army.Count == armyAfter1;
            report.Expect(ok,
                "[A03] 同建筑正式连续训练第二次被拒（no_action，零扣 CP / 零扣牌 / 零产出 / 零事件）",
                $"first={p1.Ok} check={check.Reason} second={p2.Reason} cp={cpAfter1}->{s.Match.Cp}");
        }

        // =================================================================
        // A04 不同建筑可独立生产
        // =================================================================
        private static void CheckA04(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121804);
            s.Match.AddCp(10, true);
            BoardBuilding nb = BuildAt(s, "build_barracks", B3);
            CardInstance c1 = Give(s, "attack_infantry");
            CardInstance c2 = Give(s, "attack_infantry");
            PlayResult p1 = s.PlayCardAt(c1.Token, A2);
            PlayResult p2 = s.PlayCardAt(c2.Token, B3);
            bool ok = nb != null && p1.Ok && p2.Ok
                && Building(s, A2)?.ActionsLeft == 0 && Building(s, B3)?.ActionsLeft == 0
                && s.Match.Army.Any(x => x.SourceBuildingId == nb.Id);
            report.Expect(ok,
                "[A04] 不同建筑可独立生产（A2 与 B3 两座兵营各产一批，各自扣自己的 1 次行动）",
                $"A2={p1.Ok}/{p1.Produced} B3={p2.Ok}/{p2.Produced}");
        }

        // =================================================================
        // A05 同建筑征募与工事竞争一次行动（测试专用构造：一座建筑同时挂两条主动策略）
        // =================================================================
        private static void CheckA05(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121805, PlanningWithTestWorkshop(ctx.PlanningDict));
            s.Match.AddCp(10, true);
            BoardBuilding test = BuildAt(s, "build_test_workshop", B2);
            CardInstance recruit = Give(s, "attack_infantry");
            CardInstance fortify = Give(s, "defense_watchtower");
            bool bothLegalBefore = s.Board.CheckTarget(recruit.Token, B2).Ok
                && s.Board.CheckTarget(fortify.Token, B2).Ok;
            PlayResult p1 = s.PlayCardAt(recruit.Token, B2);
            TargetCheck after = s.Board.CheckTarget(fortify.Token, B2);
            bool ok = test != null && bothLegalBefore && p1.Ok && !after.Ok
                && after.Reason == TargetReasons.NoAction && test.ActionsLeft == 0;
            report.Expect(ok,
                "[A05] 同建筑征募与工事竞争一次行动（测试专用工坊：征募后工事被 no_action 拒绝）",
                $"before={bothLegalBefore} recruit={p1.Ok} fortify={after.Reason} actions={test?.ActionsLeft}");
        }

        // =================================================================
        // A06 被动支援不会扣除行动
        // =================================================================
        private static void CheckA06(CheckReport report, Ctx ctx)
        {
            // CAMP_REFORGE_05B：给养按同排紧邻左优先单格 —— 用独立合法营地（A1 农场 + A2 兵营 + A5 哨塔）。
            CampaignSession s = NewSession(ctx, 2026121806, PlanningWithSameRowCamp(ctx.PlanningDict));
            int farmActions = Building(s, A1).ActionsLeft;
            CardInstance card = Give(s, "attack_infantry");
            int rowsBefore = s.Match.Army.Count;
            PlayResult play = s.PlayCardAt(card.Token, A2);
            var added = s.Match.Army.Skip(rowsBefore).ToList();
            bool ok = play.Ok && added.Count > 1
                && added.All(x => x.SourceTile == A2)
                && Building(s, A1).ActionsLeft == farmActions
                && Building(s, A2).ActionsLeft == 0
                && added.Any(x => x.UnitsAdd == 2)
                && added.Any(x => x.Origin == ProductionOrigins.ExternalFarm && x.Units == 2);
            report.Expect(ok,
                "[A06] 被动支援不会扣除行动（同排 A1 农场给养 +2 照常生效，农场行动仍是 1；额外兵种不额外扣行动）",
                $"rows={added.Count} food={string.Join(",", added.Select(x => x.UnitsAdd))} farm_a={Building(s, A1)?.ActionsLeft}");
        }

        // =================================================================
        // A07 行动耗尽仍可提供被动支援
        // =================================================================
        private static void CheckA07(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121807, PlanningWithSameRowCamp(ctx.PlanningDict));
            BuildingOpResult mv = s.ExecuteBuildingOp(A1, A3);   // 农场移动消耗自己的行动；A3 左邻 A2 仍合法
            CardInstance card = Give(s, "attack_infantry");
            int rowsBefore = s.Match.Army.Count;
            PlayResult play = s.PlayCardAt(card.Token, A2);
            var added = s.Match.Army.Skip(rowsBefore).ToList();
            bool ok = mv.Ok && Building(s, A3)?.ActionsLeft == 0 && play.Ok
                && added.Any(x => x.UnitsAdd == 2)
                && added.Any(x => x.Origin == ProductionOrigins.ExternalFarm && x.OriginTile == A3);
            report.Expect(ok,
                "[A07] 行动耗尽仍可提供被动支援（同排农场 A1→A3 后 0 行动，给养照样 +2）",
                $"move={mv.Ok} farm_a={Building(s, A3)?.ActionsLeft} food={string.Join(",", added.Select(x => x.UnitsAdd))}");
        }

        // =================================================================
        // A08 空格移动消耗自身 1 次
        // =================================================================
        private static void CheckA08(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121808);
            BoardBuilding src = Building(s, A2);
            int id = src.Id;
            int star = src.Star;
            int cp = s.Match.Cp;
            int hand = s.Match.Hand.Count;
            BuildingOpResult op = s.ExecuteBuildingOp(A2, A1);
            BoardBuilding moved = Building(s, A1);
            bool ok = op.Ok && op.Op == BuildingOpKinds.Move && moved != null
                && moved.Id == id && moved.Star == star && moved.ActionsLeft == 0
                && Building(s, A2) == null
                && s.Match.Cp == cp && s.Match.Hand.Count == hand
                && s.Arena.PlayerBuildings.Any(x => x.Tile == A1 && x.Id == id);
            report.Expect(ok,
                "[A08] 空格移动消耗自身 1 次（A2→A1：身份/星级保持，行动 1→0，CP/手牌不变）",
                op.Line());
        }

        // =================================================================
        // A09 非相邻合法格可直接移动
        // =================================================================
        private static void CheckA09(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121809);
            bool notNeighbor = !s.Board.Arena.NeighborsOf(A2).Contains(B4);
            BuildingOpResult op = s.ExecuteBuildingOp(A2, B4);
            bool ok = notNeighbor && op.Ok && Building(s, B4)?.DefId == "barracks"
                && Building(s, A2) == null;
            report.Expect(ok,
                "[A09] 非相邻合法格可直接移动（A2→B4 不是邻居，无距离费用）",
                $"neighbor={!notNeighbor} {op.Line()}");
        }

        // =================================================================
        // A10 交换双方各扣 1 次
        // =================================================================
        private static void CheckA10(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121810);
            BoardBuilding farm = Building(s, B1);
            BoardBuilding tower = Building(s, A4);
            int farmId = farm.Id;
            int towerId = tower.Id;
            BuildingOpResult op = s.ExecuteBuildingOp(B1, A4);
            bool ok = op.Ok && op.Op == BuildingOpKinds.Swap
                && Building(s, A4)?.Id == farmId && Building(s, A4)?.ActionsLeft == 0
                && Building(s, B1)?.Id == towerId && Building(s, B1)?.ActionsLeft == 0
                && Building(s, A4)?.DefId == "farm" && Building(s, B1)?.DefId == "watchtower";
            report.Expect(ok,
                "[A10] 交换双方各扣 1 次（B1 农场 ↔ A4 哨塔：位置互换，双方行动 1→0，身份保持）",
                op.Line());
        }

        // =================================================================
        // A11 任一行动不足，交换整体失败
        // =================================================================
        private static void CheckA11(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121811);
            s.ExecuteBuildingOp(B1, B3);                       // 农场先移动，行动归 0
            string before = CaptureState(s);
            s.Board.DrainEvents();
            BuildingOpPreview preview = s.PreviewBuildingOp(A4, B3);
            BuildingOpResult op = s.ExecuteBuildingOp(A4, B3);
            bool ok = Building(s, B3)?.ActionsLeft == 0 && !preview.Valid
                && preview.Reason == BuildingOpReasons.TargetNoAction
                && !op.Ok && CaptureState(s) == before && s.Board.DrainEvents().Count == 0
                && Building(s, A4)?.ActionsLeft == 1;
            report.Expect(ok,
                "[A11] 任一行动不足，交换整体失败（目标 0 行动 → 双方都不动、不扣行动）",
                $"preview={preview.Reason} op={op.Reason}");
        }

        // =================================================================
        // A12 同名 1+1 / 1+2 / 2+1 正确合并
        // =================================================================
        private static void CheckA12(CheckReport report, Ctx ctx)
        {
            bool[] ok = new bool[3];
            int[] got = new int[3];

            CampaignSession s1 = NewSession(ctx, 2026121812);
            BuildAt(s1, "build_barracks", B3);
            BuildingOpResult r1 = s1.ExecuteBuildingOp(B3, A2);
            got[0] = Building(s1, A2)?.Star ?? 0;
            ok[0] = r1.Ok && got[0] == 2 && Building(s1, B3) == null;

            CampaignSession s2 = NewSession(ctx, 2026121813);
            s2.Board.SetBuildingStarForCheck(A2, 2);
            BuildAt(s2, "build_barracks", B3);
            BuildingOpResult r2 = s2.ExecuteBuildingOp(B3, A2);
            got[1] = Building(s2, A2)?.Star ?? 0;
            ok[1] = r2.Ok && got[1] == 3;

            CampaignSession s3 = NewSession(ctx, 2026121814);
            BuildAt(s3, "build_barracks", B3);
            s3.Board.SetBuildingStarForCheck(B3, 2);
            BuildingOpResult r3 = s3.ExecuteBuildingOp(B3, A2);
            got[2] = Building(s3, A2)?.Star ?? 0;
            ok[2] = r3.Ok && got[2] == 3;

            report.Expect(ok.All(x => x),
                "[A12] 同名 1+1、1+2、2+1 正确合并（2★ / 3★ / 3★，移动方退出棋盘）",
                $"stars={string.Join(",", got)}");
        }

        // =================================================================
        // A13 2+2 合并封顶 3 并预览损失
        // =================================================================
        private static void CheckA13(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121815);
            s.Board.SetBuildingStarForCheck(A2, 2);
            BuildAt(s, "build_barracks", B3);
            s.Board.SetBuildingStarForCheck(B3, 2);
            string before = CaptureState(s);
            BuildingOpPreview p = s.PreviewBuildingOp(B3, A2);
            bool previewClean = CaptureState(s) == before;
            BuildingOpResult r = s.ExecuteBuildingOp(B3, A2);
            bool ok = p.Valid && p.LosesStar && p.ToStarAfter == 3 && previewClean
                && r.Ok && Building(s, A2)?.Star == 3 && Building(s, B3) == null;
            report.Expect(ok,
                "[A13] 2★+2★ 合并封顶 3★并预览损失（预览 loses_star=1，执行后只留 3★）",
                $"preview={p.Line()} clean={previewClean}");
        }

        // =================================================================
        // A14 3★ 禁止合并，允许移动交换
        // =================================================================
        private static void CheckA14(CheckReport report, Ctx ctx)
        {
            CampaignSession s1 = NewSession(ctx, 2026121816);
            s1.Board.SetBuildingStarForCheck(A2, 3);
            BuildAt(s1, "build_barracks", B3);
            string before = CaptureState(s1);
            BuildingOpPreview p = s1.PreviewBuildingOp(B3, A2);
            BuildingOpResult r = s1.ExecuteBuildingOp(B3, A2);
            bool mergeBlocked = !p.Valid && p.Reason == BuildingOpReasons.MaxStar && !r.Ok
                && CaptureState(s1) == before && Building(s1, A2)?.Star == 3;

            CampaignSession s2 = NewSession(ctx, 2026121817);
            BuildAt(s2, "build_barracks", B3);
            BuildingOpResult mv = s2.ExecuteBuildingOp(B3, A1);
            bool moveOk = mv.Ok && Building(s2, A1)?.DefId == "barracks";

            CampaignSession s3 = NewSession(ctx, 2026121818);
            BuildAt(s3, "build_barracks", B3);
            BuildingOpResult sw = s3.ExecuteBuildingOp(B3, B1);
            bool swapOk = sw.Ok && Building(s3, B1)?.DefId == "barracks" && Building(s3, B3)?.DefId == "farm";

            report.Expect(mergeBlocked && moveOk && swapOk,
                "[A14] 3★ 禁止合并，允许移动与交换（max_star 拒绝；异名交换照常）",
                $"merge={p.Reason} move={moveOk} swap={swapOk}");
        }

        // =================================================================
        // A15 已行动建筑作为合并目标仍保持 0 行动
        // =================================================================
        private static void CheckA15(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121819);
            CardInstance card = Give(s, "attack_infantry");
            s.PlayCardAt(card.Token, A2);
            BuildAt(s, "build_barracks", B3);
            BuildingOpResult r = s.ExecuteBuildingOp(B3, A2);
            bool ok = r.Ok && Building(s, A2)?.ActionsLeft == 0 && Building(s, A2)?.Star == 2;
            report.Expect(ok,
                "[A15] 已行动建筑作为合并目标仍保持 0 行动（目标不因被合并刷新行动）",
                $"target_a={Building(s, A2)?.ActionsLeft} star={Building(s, A2)?.Star}");
        }

        // =================================================================
        // A16 未行动目标合并后保持原可用行动
        // =================================================================
        private static void CheckA16(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121820);
            BuildAt(s, "build_barracks", B3);
            BuildingOpResult r = s.ExecuteBuildingOp(B3, A2);
            bool ok = r.Ok && Building(s, A2)?.ActionsLeft == 1 && Building(s, A2)?.Star == 2;
            report.Expect(ok,
                "[A16] 未行动目标合并后保持原可用行动（目标仍是 1 次，星级取合并结果）",
                $"target_a={Building(s, A2)?.ActionsLeft} star={Building(s, A2)?.Star}");
        }

        // =================================================================
        // A17 直接升星不扣、不恢复行动
        // =================================================================
        private static void CheckA17(CheckReport report, Ctx ctx)
        {
            CampaignSession s1 = NewSession(ctx, 2026121821);
            CardInstance card = Give(s1, "attack_infantry");
            s1.PlayCardAt(card.Token, A2);
            BoardBuilding before = Building(s1, A2);
            int id = before.Id;
            BlueprintResult bp = s1.ExecuteBlueprintAt("barracks", A2);
            bool blueprintOk = bp.Ok && Building(s1, A2)?.Star == 2
                && Building(s1, A2)?.ActionsLeft == 0 && Building(s1, A2)?.Id == id;

            CampaignSession s2 = NewSession(ctx, 2026121822);
            s2.Match.AddCp(10, true);
            CardInstance card2 = Give(s2, "attack_infantry");
            s2.PlayCardAt(card2.Token, A2);
            BoardBuilding b2 = Building(s2, A2);
            int id2 = b2.Id;
            CardInstance build = Give(s2, "build_barracks");
            int stacked = s2.Board.PlaceBuild(build.Token, A2);
            bool stackOk = stacked == A2 && Building(s2, A2)?.Star == 2
                && Building(s2, A2)?.ActionsLeft == 0 && Building(s2, A2)?.Id == id2;

            report.Expect(blueprintOk && stackOk,
                "[A17] 直接升星不扣、不恢复行动（蓝图升星 / 建造牌叠打：星级↑，行动仍 0，身份不变）",
                $"bp={blueprintOk} stack={stackOk} a={Building(s2, A2)?.ActionsLeft}");
        }

        // =================================================================
        // A18 额外行动可以正确消耗与恢复
        // =================================================================
        private static void CheckA18(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121823);
            s.Match.AddCp(50, true);
            s.Board.GrantBuildingActions(A2, 2);
            int start = Building(s, A2).ActionsLeft;
            int played = 0;
            for (int i = 0; i < 3; i++)
            {
                CardInstance c = Give(s, "attack_infantry");
                if (s.PlayCardAt(c.Token, A2).Ok) played += 1;
            }
            bool spent = start == 3 && played == 3 && Building(s, A2)?.ActionsLeft == 0;
            bool restored = s.Board.RestoreBuildingActions(A2) && Building(s, A2)?.ActionsLeft == 3;
            CardInstance again = Give(s, "attack_infantry");
            bool replay = s.PlayCardAt(again.Token, A2).Ok && Building(s, A2)?.ActionsLeft == 2;
            report.Expect(spent && restored && replay,
                "[A18] 额外行动可以正确消耗与恢复（1+2=3 次 → 连打 3 张 → 恢复 3 次 → 再打 1 张剩 2）",
                $"start={start} played={played} left={Building(s, A2)?.ActionsLeft}");
        }

        // =================================================================
        // A19 跨轮恢复默认 1 次，不积累
        // =================================================================
        private static void CheckA19(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121824);
            s.Match.AddCp(50, true);
            CardInstance c = Give(s, "attack_infantry");
            s.PlayCardAt(c.Token, A2);
            s.Board.GrantBuildingActions(A2, 2);
            s.BeginPlanning();
            bool ok = s.Board.Buildings.All(x => x.ActionsLeft == 1 && x.ActionsMax == 1);
            report.Expect(ok,
                "[A19] 跨轮恢复默认 1 次，不积累（上一轮 2 次额外行动不会带到下一轮）",
                string.Join("/", s.Board.Buildings.Select(x => $"{x.DefId}@a{x.ActionsLeft}/{x.ActionsMax}")));
        }

        // =================================================================
        // A20 非规划阶段所有建筑操作拒绝
        // =================================================================
        private static void CheckA20(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121825);
            s.EndPlanning();
            BuildingOpPreview p = s.PreviewBuildingOp(A2, A1);
            BuildingOpResult r = s.ExecuteBuildingOp(A2, A1);
            CardInstance c = Give(s, "attack_infantry");
            string afterGive = CaptureState(s);
            int cp = s.Match.Cp;
            int army = s.Match.Army.Count;
            PlayResult play = s.PlayCardAt(c.Token, A2);
            bool ok = !p.Valid && p.Reason == BuildingOpReasons.NotPlanning
                && !r.Ok && r.Reason == BuildingOpReasons.NotPlanning
                && !play.Ok && s.Match.Cp == cp && s.Match.Army.Count == army
                && CaptureState(s) == afterGive && Building(s, A2)?.Tile == A2;
            report.Expect(ok,
                "[A20] 非规划阶段所有建筑操作拒绝（移动/交换/合并/生产全部 not_planning，状态不变）",
                $"preview={p.Reason} exec={r.Reason} play={play.Reason}");
        }

        // =================================================================
        // A21 移动、交换、合并均不扣 CP 或蓝图次数
        // =================================================================
        private static void CheckA21(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121826);
            s.Match.AddCp(20, true);
            BuildAt(s, "build_barracks", B3);
            BuildAt(s, "build_barracks", A1);
            int cp = s.Match.Cp;
            int hand = s.Match.Hand.Count;
            int bpFarm = s.Board.BlueprintUsesRemaining("farm");
            int bpBarracks = s.Board.BlueprintUsesRemaining("barracks");
            BuildingOpResult mv = s.ExecuteBuildingOp(B1, B2);
            BuildingOpResult sw = s.ExecuteBuildingOp(B3, A4);
            BuildingOpResult mg = s.ExecuteBuildingOp(A1, A2);
            bool ok = mv.Ok && sw.Ok && mg.Ok && s.Match.Cp == cp
                && s.Match.Hand.Count == hand
                && s.Board.BlueprintUsesRemaining("farm") == bpFarm
                && s.Board.BlueprintUsesRemaining("barracks") == bpBarracks;
            report.Expect(ok,
                "[A21] 移动、交换、合并均不扣 CP 或蓝图次数（三种操作后钱包/手牌/次数不动）",
                $"move={mv.Op}/{mv.Reason} swap={sw.Op}/{sw.Reason} merge={mg.Op}/{mg.Reason} cp={cp}->{s.Match.Cp} hand={hand}->{s.Match.Hand.Count}");
        }

        // =================================================================
        // A22 生产后升星不追溯改变已生产军团
        // =================================================================
        private static void CheckA22(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121827);
            s.Match.AddCp(20, true);
            CardInstance card = Give(s, "attack_infantry");
            s.PlayCardAt(card.Token, A2);
            PlannedSquad squad = s.Match.Army.FirstOrDefault(x => x.SourceTile == A2);
            int squadStar = squad?.Star ?? 0;
            int sourceId = squad?.SourceBuildingId ?? 0;
            CardInstance build = Give(s, "build_barracks");
            s.Board.PlaceBuild(build.Token, A2);
            bool ok = squad != null && Building(s, A2)?.Star == 2 && squad.Star == squadStar
                && squad.SourceBuildingId == sourceId && squadStar == 1;
            report.Expect(ok,
                "[A22] 生产后升星不追溯改变已生产军团（兵营 1★→2★，已有单兵仍是 1★、来源身份不变）",
                $"squad=★{squadStar} building=★{Building(s, A2)?.Star}");
        }

        // =================================================================
        // A23 支援改变不撤销已兑现局部装备
        // =================================================================
        private static void CheckA23(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121828);
            s.Match.AddCp(20, true);
            BoardBuilding smith = BuildAt(s, "build_blacksmith", A1);   // A 排；给本行训练出的兵挂敏捷
            CardInstance card = Give(s, "attack_infantry");
            int rowsBefore = s.Match.Army.Count;
            s.PlayCardAt(card.Token, A2);
            var added = s.Match.Army.Skip(rowsBefore).ToList();
            bool hadBuff = added.Count > 0
                && added.All(x => x.Statuses.Any(st => st.StatusId == "dexterity"));
            int buffed = added.Count;
            BuildingOpResult mv = s.ExecuteBuildingOp(A1, B4);            // 移出 A 排
            bool kept = added.All(x => x.Statuses.Any(st => st.StatusId == "dexterity"));
            CellBuff now = s.Board.BuffAt(A2);
            bool refreshed = smith != null && mv.Ok && kept
                && !now.StatusesFor(false).Any(st => st.StatusId == "dexterity");
            report.Expect(hadBuff && refreshed,
                "[A23] 支援改变不撤销已兑现局部装备（铁匠铺移出本行：新预览不再给敏捷，已生产单兵仍保留）",
                $"rows={buffed} kept={kept} buff_now={now.Describe()}");
        }

        // =================================================================
        // A24 来源退出或原格重建不丢失既有军团
        // =================================================================
        private static void CheckA24(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121829);
            s.Match.AddCp(20, true);
            CardInstance card = Give(s, "attack_infantry");
            s.PlayCardAt(card.Token, A2);
            PlannedSquad squad = s.Match.Army.First(x => x.SourceTile == A2);
            int armyCount = s.Match.Army.Count;
            int sourceId = squad.SourceBuildingId;
            int oldStar = squad.Star;
            BuildAt(s, "build_barracks", B3);
            BuildingOpResult merge = s.ExecuteBuildingOp(B3, A2);   // 目标 A2 保留，来源 B3 退出
            BuildAt(s, "build_barracks", B3);                        // 原格重建同类建筑
            BoardBuilding rebuilt = Building(s, B3);
            var garrison = s.TileDetails(A2).GarrisonUnits;
            bool ok = merge.Ok && rebuilt != null && rebuilt.Id != sourceId
                && s.Match.Army.Count == armyCount && squad.Star == oldStar
                && squad.SourceBuildingId == sourceId && garrison > 0;
            report.Expect(ok,
                "[A24] 来源退出或原格重建不丢失既有军团（合并退出 + 原格重建：旧单兵仍属于原来源身份，陈列在生产格）",
                $"merge={merge.Op} rebuilt#{rebuilt?.Id} source#{sourceId} army={armyCount} garrison@A2={garrison}");
        }

        // =================================================================
        // A25 预览、取消、非法落点均无副作用
        // =================================================================
        private static void CheckA25(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121830);
            BuildAt(s, "build_barracks", B3);
            string before = CaptureState(s);
            s.Board.DrainEvents();
            for (int i = 0; i < 4; i++)
            {
                s.PreviewBuildingOp(A2, A1);        // move
                s.PreviewBuildingOp(B1, A4);        // swap
                s.PreviewBuildingOp(A2, B3);        // merge
                s.PreviewBuildingOp(A2, A2);        // 原格 = 取消
                s.PreviewBuildingOp(A2, 11);        // 非法格
                s.ExecuteBuildingOp(A2, 11);        // 非法执行
                s.ExecuteBuildingOp(A2, A2);        // 取消执行
            }
            bool ok = CaptureState(s) == before && s.Board.DrainEvents().Count == 0;
            report.Expect(ok,
                "[A25] 预览、取消、非法落点均无副作用（反复 move/swap/merge/原格/越界：状态与事件全不变）",
                $"clean={ok}");
        }

        // =================================================================
        // A26 过期预览不误操作替代建筑
        // =================================================================
        private static void CheckA26(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121831);
            int oldFromId = Building(s, A2).Id;
            BuildingOpPreview stale = s.PreviewBuildingOp(A2, A1);
            BuildingOpResult swap = s.ExecuteBuildingOp(A2, B1);   // A2 变成农场，A1 仍空
            string afterSwap = CaptureState(s);
            BuildingOpResult op = s.ExecuteBuildingOp(A2, A1, oldFromId, stale.ToId);
            bool ok = stale.Valid && swap.Ok && Building(s, A2)?.DefId == "farm"
                && !op.Ok && op.Reason == BuildingOpReasons.StaleSource
                && CaptureState(s) == afterSwap && Building(s, A1) == null;
            report.Expect(ok,
                "[A26] 过期预览不误操作替代建筑（预览后原格已被交换：旧身份执行 stale_source，零变化）",
                $"stale={op.Reason} at_A2={Building(s, A2)?.DefId}");
        }

        // =================================================================
        // CASE_1：训练 → 直接升星 → 再次训练被拒（行动保持 0，已有士兵星级不变）
        // =================================================================
        private static void CheckCase1(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121841);
            CardInstance c1 = Give(s, "attack_infantry");
            s.PlayCardAt(c1.Token, A2);
            PlannedSquad squad = s.Match.Army.First(x => x.SourceTile == A2);
            int starBefore = squad.Star;
            BlueprintResult bp = s.ExecuteBlueprintAt("barracks", A2);
            CardInstance c2 = Give(s, "attack_infantry");
            PlayResult again = s.PlayCardAt(c2.Token, A2);
            bool ok = bp.Ok && Building(s, A2)?.Star == 2 && Building(s, A2)?.ActionsLeft == 0
                && !again.Ok && again.Reason == TargetReasons.NoAction
                && squad.Star == starBefore && starBefore == 1;
            report.Expect(ok,
                "[C01] CASE_1 训练→直接升星→再次训练被拒（行动保持 0，已有士兵星级不变）",
                $"bp={bp.Ok} star={Building(s, A2)?.Star} again={again.Reason} squad=★{squad.Star}");
        }

        // =================================================================
        // CASE_2：训练 → 新建同名兵营 → 新兵营拖入旧兵营（合并成功，目标仍 0 行动）
        // =================================================================
        private static void CheckCase2(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121842);
            s.Match.AddCp(20, true);
            CardInstance c1 = Give(s, "attack_infantry");
            s.PlayCardAt(c1.Token, A2);
            BoardBuilding fresh = BuildAt(s, "build_barracks", B3);
            BuildingOpResult merge = s.ExecuteBuildingOp(B3, A2);
            bool ok = fresh != null && merge.Ok && Building(s, A2)?.ActionsLeft == 0
                && Building(s, A2)?.Star == 2 && Building(s, B3) == null;
            report.Expect(ok,
                "[C02] CASE_2 训练→新建同名兵营→拖入旧兵营合并（目标仍 0 行动，星级 1+1=2）",
                merge.Line());
        }

        // =================================================================
        // CASE_3：未行动兵营作为目标接受合并 → 正式训练（用合并后的星级，消耗目标原有行动）
        // =================================================================
        private static void CheckCase3(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121843);
            s.Match.AddCp(20, true);
            BuildAt(s, "build_barracks", B3);
            BuildingOpResult merge = s.ExecuteBuildingOp(B3, A2);
            int targetActions = Building(s, A2)?.ActionsLeft ?? 0;
            CardInstance c = Give(s, "attack_infantry");
            int rowsBefore = s.Match.Army.Count;
            PlayResult play = s.PlayCardAt(c.Token, A2);
            var added = s.Match.Army.Skip(rowsBefore).ToList();
            bool ok = merge.Ok && targetActions == 1 && play.Ok
                && added.All(x => x.Star == 2)
                && Building(s, A2)?.ActionsLeft == 0;
            report.Expect(ok,
                "[C03] CASE_3 未行动兵营接受合并→正式训练（使用合并后 2★ 产出，并消耗目标原有 1 次行动）",
                $"target_a={targetActions} star={string.Join(",", added.Select(x => x.Star))}");
        }

        // =================================================================
        // CASE_4：被动支援一次生产 → 移动支援建筑 → 重新预览另一建筑（关系刷新、既有产出保留）
        // =================================================================
        private static void CheckCase4(CheckReport report, Ctx ctx)
        {
            // 独立营地：A1 农场 + A2 兵营 + A3 兵营 + A5 哨塔（A4 留空给农场移动）。
            CampaignSession s = NewSession(ctx, 2026121844, PlanningWithSameRowCamp(ctx.PlanningDict, true));
            s.Match.AddCp(20, true);
            CardInstance c1 = Give(s, "attack_infantry");
            int rowsBefore = s.Match.Army.Count;
            s.PlayCardAt(c1.Token, A2);
            var produced = s.Match.Army.Skip(rowsBefore).ToList();
            int foodUnits = produced.Sum(x => Math.Max(x.Units, 1));
            var foodRows = produced.Where(x => x.Origin == ProductionOrigins.ExternalFarm && x.UnitsAdd == 2).ToList();
            int foodRowUnits = foodRows.Sum(x => Math.Max(x.Units, 1));
            bool keptBefore = foodRows.Count > 0;
            BuildingOpResult mv = s.ExecuteBuildingOp(A1, A4);   // 农场 A1→A4：左邻 A3 兵营合法
            CardInstance c2 = Give(s, "attack_infantry");
            var previewA3 = s.Board.PreviewProduction(c2.Token, Grid9Topology.TileOf("A3"));
            int a3Units = previewA3.Rows.Sum(r => r.Squad.Units);
            bool kept = keptBefore && foodRows.All(x => x.UnitsAdd == 2)
                && foodRows.Sum(x => Math.Max(x.Units, 1)) == foodRowUnits;
            bool refreshed = mv.Ok && previewA3.Valid && a3Units == 6
                && previewA3.Rows.Any(r => r.Squad.Origin == ProductionOrigins.ExternalFarm &&
                                           r.Squad.Units == 2 && r.Squad.UnitsAdd == 2);
            report.Expect(kept && refreshed,
                "[C04] CASE_4 支援建筑移动后关系刷新、既有产出保留（农场 A1→A4：A3 新吃 +2，A2 旧兵仍是 4+2）",
                $"produced={foodUnits} kept={kept} A3={a3Units}");
        }

        // =================================================================
        // CASE_5：额外行动建筑生产后移动/合并，验证快照、来源身份与剩余行动
        // =================================================================
        private static void CheckCase5(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewSession(ctx, 2026121845);
            s.Match.AddCp(50, true);
            BoardBuilding b = Building(s, A2);
            int id = b.Id;
            s.Board.GrantBuildingActions(A2, 2);                 // 3 次
            CardInstance c1 = Give(s, "attack_infantry");
            s.PlayCardAt(c1.Token, A2);                          // 2 次
            BuildingOpResult mv = s.ExecuteBuildingOp(A2, B4);   // 1 次
            CardInstance c2 = Give(s, "attack_infantry");
            PlayResult p2 = s.PlayCardAt(c2.Token, B4);          // 0 次
            var first = s.Match.Army.FirstOrDefault(x => x.SourceTile == A2 && x.SourceBuildingId == id);
            var second = s.Match.Army.FirstOrDefault(x => x.SourceTile == B4 && x.SourceBuildingId == id);
            bool ok = mv.Ok && p2.Ok && Building(s, B4)?.Id == id && Building(s, B4)?.ActionsLeft == 0
                && first != null && second != null && first.Star == 1 && second.Star == 1;
            report.Expect(ok,
                "[C05] CASE_5 额外行动建筑生产后移动再生产（同一实例身份，两次生产各留自己的来源格快照，剩余行动 3→2→1→0）",
                $"move={mv.Op} first@{first?.SourceTile} second@{second?.SourceTile} left={Building(s, B4)?.ActionsLeft}");
        }

        // =================================================================
        // 辅助
        // =================================================================
        private static CampaignSession NewSession(Ctx ctx, int seed,
            IDictionary<string, object> planningOverride = null)
        {
            // CAMP_REFORGE_06B：正式开局已为空盘；未显式给布局的旧专项改用过渡营地测试副本。
            IDictionary<string, object> effective = planningOverride ?? TestLayouts.WithTransitionCamp(ctx.PlanningDict);
            PlanningConfig cfg = PlanningConfig.FromDict(effective, ctx.Units, new List<string>());
            BattleArena arena = BattleArena.FromDict(ctx.LevelDict, ctx.ShellDict, ctx.LayoutDict,
                ctx.EncounterDict, ctx.Units, ctx.TuningDict);
            var session = new CampaignSession(ctx.Units, ctx.Rules, cfg, arena, seed, false,
                -1.0, -1.0, ctx.TuningDict, ctx.Statuses, null, null, null, -1.0);
            session.BeginPlanning();
            return session;
        }

        private static BoardBuilding Building(CampaignSession s, int tile) => s.Board.BuildingAt(tile);

        /// <summary>给手牌补一张（测试夹具；不影响正式牌堆规则）。</summary>
        private static CardInstance Give(CampaignSession s, string cardId)
        {
            CardInstance inst = s.Match.NewInstance(cardId, 1, false, false);
            s.Match.AddToHand(inst);
            return inst;
        }

        /// <summary>用建造牌在指定格新建（返回新建筑；失败返回 null）。</summary>
        private static BoardBuilding BuildAt(CampaignSession s, string buildCardId, int tile)
        {
            CardInstance card = Give(s, buildCardId);
            int placed = s.Board.PlaceBuild(card.Token, tile);
            return placed > 0 ? s.Board.BuildingAt(placed) : null;
        }

        /// <summary>状态快照（CP / 手牌 / 部队 / 建筑身份·位置·星级·行动 / 蓝图次数）。</summary>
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
                sb.Append($"b#{b.Id}@{b.Tile}:{b.DefId}:{b.Star}:a{b.ActionsLeft}/{b.ActionsMax};");
            foreach (string id in new[] { "barracks", "farm", "watchtower" })
                sb.Append($"u{id}={board.BlueprintUsesRemaining(id)};");
            return sb.ToString();
        }

        /// <summary>
        /// A05 专用隔离配置：加一座同时挂 `recruit` + `fortify` 的测试工坊与一张 0 费建造牌。
        /// 只在自检里用；正式 planning.json 不变（不把第二条主动策略写进正式内容）。
        /// </summary>
        private static IDictionary<string, object> PlanningWithTestWorkshop(IDictionary<string, object> src)
        {
            var d = new Dictionary<string, object>(StringComparer.Ordinal);
            if (src != null)
            {
                foreach (var kv in src) d[kv.Key] = kv.Value;
            }
            var buildings = new List<object>();
            List<object> srcBuildings = JVal.List(src, "buildings");
            if (srcBuildings != null) buildings.AddRange(srcBuildings);
            buildings.Add(new Dictionary<string, object>
            {
                { "id", "test_workshop" },
                { "display_name", "自检工坊" },
                { "kind", BuildingKinds.Producer },
                { "tag", "test" },
                { "strategies", new List<object> { "recruit", "fortify" } },
                // CAMP_REFORGE_05A：产能建筑必须给基础产量（否则通用命令落上去产不出东西，
                // 正是新校验要拦的错误数据）。这里两条主动命令各给一条最小合法产量。
                { "base_production", new List<object>
                    {
                        new Dictionary<string, object>
                        {
                            { "command", "recruit" },
                            { "unit_id", "alliance_footman" },
                            { "counts", new List<object> { 1, 1, 1 } },
                        },
                        new Dictionary<string, object>
                        {
                            { "command", "fortify" },
                            { "unit_id", "watchtower_bolt" },
                            { "counts", new List<object> { 1, 1, 1 } },
                        },
                    }
                },
            });
            d["buildings"] = buildings;

            var cards = new List<object>();
            List<object> srcCards = JVal.List(src, "cards");
            if (srcCards != null) cards.AddRange(srcCards);
            cards.Add(new Dictionary<string, object>
            {
                { "id", "build_test_workshop" },
                { "display_name", "自检工坊" },
                { "card_type", "build" },
                { "building", "test_workshop" },
                { "target_mode", "empty_build_tile" },
                { "cost_cp", 0 },
                { "count", 0 },
            });
            d["cards"] = cards;
            return d;
        }

        /// <summary>
        /// CAMP_REFORGE_05B 隔离测试营地：克隆 planning，只替换 board.start 为合法同排布局
        /// （A1 农场 + A2 兵营 + A5 哨塔；extraBarracksA3 = 追加 A3 兵营、A4 留空）。
        /// 正式 planning.json 的开局位置一字不改（CASE_09）。
        /// </summary>
        private static IDictionary<string, object> PlanningWithSameRowCamp(
            IDictionary<string, object> src, bool extraBarracksA3 = false)
        {
            var d = new Dictionary<string, object>(StringComparer.Ordinal);
            if (src != null)
            {
                foreach (var kv in src) d[kv.Key] = kv.Value;
            }
            var board = new Dictionary<string, object>(StringComparer.Ordinal);
            IDictionary<string, object> srcBoard = JVal.Dict(src, "board");
            if (srcBoard != null)
            {
                foreach (var kv in srcBoard) board[kv.Key] = kv.Value;
            }
            var start = new List<object>
            {
                StartRow("farm", 0, 0),
                StartRow("barracks", 1, 0),
                StartRow("watchtower", 4, 0),
            };
            if (extraBarracksA3) start.Add(StartRow("barracks", 2, 0));
            board["start"] = start;
            d["board"] = board;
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
