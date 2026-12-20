using System;
using System.Collections.Generic;
using System.Linq;

namespace WarIsland.Model
{
    /// <summary>
    /// CAMP_REFORGE_06B 正式空盘开局 + 常驻建筑蓝图 + 普通建造牌退出正式获取渠道（B601~B631）。
    ///
    /// 纪律：
    ///   · 每条断言都调真实代码（BoardSession / CampaignSession / RunState / CardPool），不在检查里重推公式；
    ///   · 正式数据（planning.json）本身是九格空盘（board.start=[]）；依赖过渡三建筑的旧专项用 TestLayouts 显式构造；
    ///   · 本文件只读，不改任何正式数据、不改数值。
    ///   · B632（编辑器工作台往返）在 GDScript check_all（StudioModel 属 #if TOOLS 插件程序集）。
    /// </summary>
    public static class CampReforge06bChecks
    {
        private const int A1 = 2, A2 = 3, A3 = 4, A4 = 5, A5 = 6, B1 = 7, B2 = 8, B3 = 9, B4 = 10;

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
            IDictionary<string, object> runConfigDict,
            IDictionary<string, object> scrollsDict,
            IDictionary<string, object> eventsDict,
            string levelId)
        {
            var report = new CheckReport();
            var notes = new List<string>();
            CombatRules rules = CombatRules.FromDict(combatDict);
            UnitCatalog units = UnitCatalog.FromDict(unitsDict, rules, notes);
            StatusCatalog statuses = StatusCatalog.FromDict(statusDict, notes);
            LevelSet levels = LevelSet.FromDict(levelsDict, units, notes);
            PlanningConfig cfg = PlanningConfig.FromDict(planningDict, units, notes);
            RunConfig runCfg = RunConfig.FromDict(runConfigDict, notes);
            ScrollCatalog scrolls = ScrollCatalog.FromDict(scrollsDict, notes);
            EventCatalog events = EventCatalog.FromDict(eventsDict, notes);
            LevelDef level = levels.Get(levelId);
            IDictionary<string, object> levelDefDict = FindLevelDict(levelsDict, levelId);
            if (level == null || levelDefDict == null)
            {
                report.Expect(false, "[B601] 找到关卡 " + levelId, "missing");
                return report;
            }

            var ctx = new Ctx
            {
                Units = units,
                Rules = rules,
                Cfg = cfg,
                PlanningDict = planningDict,
                LevelDict = levelDefDict,
                ShellDict = shellDict,
                LayoutDict = layoutDict,
                EncounterDict = encounterDict,
                TuningDict = tuningDict,
                Statuses = statuses,
                Levels = levels,
                Level = level,
                RunCfg = runCfg,
                Scrolls = scrolls,
                Events = events,
                EventsDict = eventsDict,
            };

            Safe(report, "B601", () => B601_SoloOpening(report, ctx));
            Safe(report, "B602", () => B602_RunOpening(report, ctx));
            Safe(report, "B603", () => B603_EmptyArrayNoFallback(report, ctx));
            Safe(report, "B604", () => B604_InitialLoadoutSlots(report, ctx));
            Safe(report, "B605", () => B605_InitialOwned(report, ctx));
            Safe(report, "B606", () => B606_FirstRoundFreeCost(report, ctx));
            Safe(report, "B607", () => B607_BuildBarracksFirstRound(report, ctx));
            Safe(report, "B608", () => B608_OtherSlotsUntouched(report, ctx));
            Safe(report, "B609", () => B609_SecondUseSameRoundFails(report, ctx));
            Safe(report, "B610", () => B610_AllThreeFirstRoundFree(report, ctx));
            Safe(report, "B611", () => B611_NextRoundRestoreNoAccumulate(report, ctx));
            Safe(report, "B612", () => B612_RoundTwoBaseCost(report, ctx));
            Safe(report, "B613", () => B613_DirectUpgradeLegal(report, ctx));
            Safe(report, "B614", () => B614_UpgradeWrongBuildingRejected(report, ctx));
            Safe(report, "B615", () => B615_UpgradeMaxStarRejected(report, ctx));
            Safe(report, "B616", () => B616_NoCpRejected(report, ctx));
            Safe(report, "B617", () => B617_EmptyUnownedUnequippedUnknown(report, ctx));
            Safe(report, "B618", () => B618_IllegalTileCancelDoubleRelease(report, ctx));
            Safe(report, "B619", () => B619_PreviewReadOnlyReevaluateOnExecute(report, ctx));
            Safe(report, "B620", () => B620_NonPlanningLocked(report, ctx));
            Safe(report, "B621", () => B621_TrainRecruitChainAfterBlueprint(report, ctx));
            Safe(report, "B622", () => B622_NewFarmAdjacentSupportImmediate(report, ctx));
            Safe(report, "B623", () => B623_LedgerNotResetByMoveSwapMerge(report, ctx));
            Safe(report, "B624", () => B624_DirectUpgradeKeepsActionAndSnapshot(report, ctx));
            Safe(report, "B625", () => B625_NextRoundKeepsBoard(report, ctx));
            Safe(report, "B626", () => B626_NewEncounterClearsBoardKeepsExpedition(report, ctx));
            Safe(report, "B627", () => B627_BlueprintDoesNotTouchCardPiles(report, ctx));
            Safe(report, "B628", () => B628_BuildCardsOutOfRewardAndShop(report, ctx));
            Safe(report, "B629", () => B629_NoBuildCardBackflowThroughChannels(report, ctx));
            Safe(report, "B630", () => B630_LegalChannelsIntact(report, ctx));
            Safe(report, "B631", () => B631_06ARegression(report, ctx));
            return report;
        }

        /// <summary>单项检查兜底：某一项抛异常只算该项 FAIL（带行号），不拖垮整份自检。</summary>
        private static void Safe(CheckReport report, string tag, Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                string where = "";
                string st = ex.StackTrace ?? "";
                foreach (string line in st.Split('\n'))
                {
                    if (line.Contains("CampReforge06bChecks.cs")) { where = line.Trim(); break; }
                }
                report.Expect(false, $"[{tag}] 检查执行异常（真实代码抛错）",
                    ex.GetType().Name + ": " + ex.Message + " @ " + where);
            }
        }

        // =================================================================
        // 上下文 / 构造器 / 小工具
        // =================================================================
        private sealed class Ctx
        {
            public UnitCatalog Units;
            public CombatRules Rules;
            public PlanningConfig Cfg;
            public IDictionary<string, object> PlanningDict;
            public IDictionary<string, object> LevelDict;
            public IDictionary<string, object> ShellDict;
            public IDictionary<string, object> LayoutDict;
            public IDictionary<string, object> EncounterDict;
            public IDictionary<string, object> TuningDict;
            public StatusCatalog Statuses;
            public LevelSet Levels;
            public LevelDef Level;
            public RunConfig RunCfg;
            public ScrollCatalog Scrolls;
            public EventCatalog Events;
            public IDictionary<string, object> EventsDict;
        }

        private static BoardSession NewBoard(Ctx ctx, int seed, PlanningConfig cfg = null,
            ExpeditionBlueprints blueprints = null)
        {
            BoardSession b = BoardSession.Create(cfg ?? ctx.Cfg, ctx.Units, ctx.ShellDict, ctx.LayoutDict,
                seed, new List<string>());
            if (blueprints != null) b.BindBlueprints(blueprints);
            b.BeginPlanning();
            return b;
        }

        private static CampaignSession NewCampaign(Ctx ctx, int seed,
            ExpeditionBlueprints blueprints = null,
            IReadOnlyList<DeckCardSpec> deck = null,
            Action<CampaignSession> setupBeforePlanning = null)
        {
            BattleArena arena = BattleArena.FromDict(ctx.LevelDict, ctx.ShellDict, ctx.LayoutDict,
                ctx.EncounterDict, ctx.Units, ctx.TuningDict);
            var s = new CampaignSession(ctx.Units, ctx.Rules, ctx.Cfg, arena, seed, false,
                -1.0, -1.0, ctx.TuningDict, ctx.Statuses, null, null, null, -1.0);
            if (deck != null) s.ApplyRunLoadout(deck, 80, 80);
            if (blueprints != null) s.ApplyRunBlueprints(blueprints);
            setupBeforePlanning?.Invoke(s);
            s.BeginPlanning();
            return s;
        }

        private static RunState NewRun(Ctx ctx, int seed)
        {
            return RunState.Create(ctx.RunCfg, ctx.Cfg, ctx.Levels, ctx.Scrolls, ctx.Events, seed);
        }

        private static List<DeckCardSpec> OfficialDeckSpecs(Ctx ctx)
        {
            var specs = new List<DeckCardSpec>();
            foreach (string id in ctx.Cfg.MakeDeck()) specs.Add(new DeckCardSpec { CardId = id });
            return specs;
        }

        private static ExpeditionBlueprints ExpeditionWithExtra(Ctx ctx, string grantId, int equipSlot = -1)
        {
            ExpeditionBlueprints exp = ExpeditionBlueprints.NewExpedition(ctx.Cfg.Blueprints);
            if (!string.IsNullOrEmpty(grantId))
            {
                exp.Grant(grantId);
                if (equipSlot >= 0) exp.Equip(equipSlot, grantId);
            }
            return exp;
        }

        private static CardInstance FindDef(List<CardInstance> hand, string defId)
        {
            for (int i = 0; i < hand.Count; i++)
                if (string.Equals(hand[i].DefId, defId, StringComparison.Ordinal)) return hand[i];
            return null;
        }

        private static int CountDef(List<CardInstance> hand, string defId)
        {
            int n = 0;
            for (int i = 0; i < hand.Count; i++)
                if (string.Equals(hand[i].DefId, defId, StringComparison.Ordinal)) n += 1;
            return n;
        }

        private static string PilesSig(PlanningMatch m)
        {
            var parts = new List<string>();
            foreach (CardInstance c in m.Hand) parts.Add($"h:{c.DefId}@{c.Star}{(c.Upgraded ? "+" : "")}#{c.Serial}");
            parts.Add($"draw={m.DrawPile.Count}");
            parts.Add($"disc={m.Discard.Count}");
            parts.Add($"exh={m.Exhaust.Count}");
            parts.Add($"pow={m.PowerZone.Count}");
            parts.Add($"army={m.Army.Count}");
            return string.Join("|", parts);
        }

        private static string BuildingSig(BoardSession b)
        {
            var tiles = new List<int>();
            foreach (BoardBuilding x in b.Buildings) tiles.Add(x.Tile);
            tiles.Sort();
            var parts = new List<string>();
            foreach (int t in tiles)
            {
                BoardBuilding x = b.BuildingAt(t);
                parts.Add($"{t}:{x.DefId}:{x.Star}:{x.Id}:a{x.ActionsLeft}/{x.ActionsMax}:{x.Stack}:{x.Source}");
            }
            return string.Join("|", parts);
        }

        private static string UsesSig(BoardSession b)
        {
            var parts = new List<string>();
            foreach (BlueprintSlotInfo slot in b.BlueprintSlots())
                parts.Add($"{slot.Slot}:{slot.BlueprintId}:{slot.UsesRemaining}:{slot.CanUse}:{slot.Reason}");
            return string.Join("|", parts);
        }

        /// <summary>执行类检查的完整只读快照：CP / 手牌与牌堆 / 部队快照 / 棋盘建筑 / 蓝图账本。</summary>
        private static string FullSig(SessionCtx s)
        {
            return $"cp={s.Session.Match.Cp};pi={s.Session.Match.PlanningIndex};" +
                   $"hand={PilesSig(s.Session.Match)};board={BuildingSig(s.Session.Board)};uses={UsesSig(s.Session.Board)}";
        }

        private sealed class SessionCtx
        {
            public CampaignSession Session;
        }

        private static string PreviewLine(BlueprintPreview p)
        {
            return $"valid={p.Valid} reason={p.Reason} action={p.Action} star={p.CurrentStar}->{p.ResultStar} " +
                   $"cost={p.CostCp} uses={p.UsesRemaining}->{p.UsesRemainingAfter} cp={p.CpNow}->{p.CpAfter}";
        }

        private static string ResultLine(BlueprintResult r)
        {
            return $"ok={r.Ok} reason={r.Reason} action={r.Action} star={r.CurrentStar}->{r.ResultStar} " +
                   $"cost={r.CostCp} uses={r.UsesRemaining} cp={r.CpAfter}";
        }

        private static bool SameNames(IEnumerable<string> a, IEnumerable<string> b)
        {
            return new HashSet<string>(a, StringComparer.Ordinal).SetEquals(new HashSet<string>(b, StringComparer.Ordinal));
        }

        private static IDictionary<string, object> FindLevelDict(IDictionary<string, object> levelsDict, string levelId)
        {
            List<object> list = JVal.List(levelsDict, "levels");
            if (list == null) return null;
            foreach (object o in list)
            {
                IDictionary<string, object> d = JVal.AsDict(o);
                if (d != null && JVal.Str(d, "id", "") == levelId) return d;
            }
            return null;
        }

        private static RunState NewRunWithEvents(Ctx ctx, EventCatalog events, int seed)
        {
            return RunState.Create(ctx.RunCfg, ctx.Cfg, ctx.Levels, ctx.Scrolls, events, seed);
        }

        private static int FindSeedWithEvent(Ctx ctx, EventCatalog events, string eventId)
        {
            for (int i = 0; i < 60; i++)
            {
                int seed = 2026126000 + i;
                RunState run = NewRunWithEvents(ctx, events, seed);
                foreach (RunNode node in run.Nodes)
                    if (node.Type == RunConfig.TypeEvent && node.EventId == eventId) return seed;
            }
            return -1;
        }

        private static RunNode EnterEvent(RunState run, string eventId)
        {
            RunNode target = null;
            foreach (RunNode node in run.Nodes)
            {
                if (node.Type == RunConfig.TypeEvent && node.EventId == eventId) { target = node; break; }
            }
            if (target == null) return null;
            int targetId = target.Id;
            RunNode entered = RunNavigator.NavigateTo(run, n => n.Id == targetId);
            return entered != null && run.Event != null ? entered : null;
        }

        private static bool AllInPool(Ctx ctx, RunState run, IEnumerable<string> ids, out string bad)
        {
            var pool = new HashSet<string>(run.RewardPool().Select(c => c.Id), StringComparer.Ordinal);
            foreach (string id in ids)
            {
                if (!pool.Contains(id)) { bad = id; return false; }
            }
            bad = "";
            return true;
        }

        // =================================================================
        // B601 / B602：正式开局空盘
        // =================================================================
        private static void B601_SoloOpening(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewCampaign(ctx, 2026121961);
            BoardSession b = s.Board;
            var slots = s.BlueprintSlots();
            bool hand = s.Match.Hand.Count == 5 && CountDef(s.Match.Hand, "attack_infantry") == 3 &&
                        CountDef(s.Match.Hand, "defense_watchtower") == 1 &&
                        CountDef(s.Match.Hand, "general_war_cry") == 1;
            bool empty = ctx.Cfg.StartBuildings.Count == 0 && b.Buildings.Count == 0 &&
                         s.Match.Buildings.Count == 0 && b.EmptyTiles().Count == Grid9Topology.CellCount;
            bool init = s.Match.Cp == 3 && s.Match.PlanningIndex == 1 && hand &&
                        slots.Count == 5 && slots[0].BlueprintId == "barracks" &&
                        slots[1].BlueprintId == "farm" && slots[2].BlueprintId == "watchtower" &&
                        slots[3].Empty && slots[4].Empty;
            report.Expect(empty && init,
                "[B601] 正式独立对战开局：九格为空（0 建筑 / 9 空位，无残留建筑对象）+ 5 张起手 + 3 CP + 5 槽装配（兵营/农场/哨塔/空/空）",
                $"empty={empty} buildings={b.Buildings.Count} empties={b.EmptyTiles().Count} hand={s.Match.Hand.Count} cp={s.Match.Cp} slots={slots.Count}");
        }

        private static void B602_RunOpening(CheckReport report, Ctx ctx)
        {
            RunState run = NewRun(ctx, 2026121962);
            RunNode first = run.AvailableNodes().Count > 0 ? run.AvailableNodes()[0] : null;
            if (first == null) { report.Expect(false, "[B602] 远征地图有可选起点", "no node"); return; }
            RunEnterResult enter = run.EnterNode(first.Id);
            CampaignSession s = NewCampaign(ctx, 2026121962, run.Blueprints, run.BattleDeck());
            bool empty = s.Board.Buildings.Count == 0 && s.Board.EmptyTiles().Count == Grid9Topology.CellCount;
            bool loadout = s.Board.Blueprints != null && s.Board.Blueprints.Slots.Count == 5 &&
                           s.Board.Blueprints.Slots[0] == "barracks" && s.Board.Blueprints.Slots[1] == "farm" &&
                           s.Board.Blueprints.Slots[2] == "watchtower" &&
                           s.Board.Blueprints.Slots[3] == "" && s.Board.Blueprints.Slots[4] == "";
            bool hand = s.Match.Hand.Count == 5 && s.Match.Cp == 3 && s.Match.PlanningIndex == 1;
            report.Expect(enter.Ok && empty && loadout && hand,
                "[B602] 正式远征新遭遇开局：远征 RunEnterNode → ApplyRunLoadout → BeginPlanning，九格为空 + 初始装配 5 槽/3 张 + 5 张起手",
                $"enter={enter.Ok} n={s.Board.Buildings.Count} slots={s.Board.Blueprints?.Slots.Count} hand={s.Match.Hand.Count}");
        }

        // =================================================================
        // B603：空数组配置 / 缺省不回落旧三建筑
        // =================================================================
        private static void B603_EmptyArrayNoFallback(CheckReport report, Ctx ctx)
        {
            PlanningConfig emptyCfg = PlanningConfig.FromDict(ctx.PlanningDict, ctx.Units, new List<string>());
            BoardSession b1 = BoardSession.Create(emptyCfg, ctx.Units, ctx.ShellDict, ctx.LayoutDict, 2026121963, new List<string>());
            b1.BeginPlanning();
            bool arrayEmpty = emptyCfg.StartBuildings.Count == 0 && b1.Buildings.Count == 0;

            // 缺 start 字段（board 里不写 start）：同样不得回落旧三建筑。
            IDictionary<string, object> noStart = TestLayouts.CloneDict(ctx.PlanningDict);
            IDictionary<string, object> board = JVal.Dict(noStart, "board");
            board.Remove("start");
            PlanningConfig noStartCfg = PlanningConfig.FromDict(noStart, ctx.Units, new List<string>());
            BoardSession b2 = BoardSession.Create(noStartCfg, ctx.Units, ctx.ShellDict, ctx.LayoutDict, 2026121964, new List<string>());
            b2.BeginPlanning();
            bool missingEmpty = noStartCfg.StartBuildings.Count == 0 && b2.Buildings.Count == 0;

            // 裸 new PlanningConfig() 默认值也必须是空（无旧三建筑默认值）。
            var bare = new PlanningConfig();
            bool bareEmpty = bare.StartBuildings.Count == 0;

            // 显式测试初态仍能解析出三建筑（仅证明机制没被删，不是正式默认）。
            PlanningConfig campCfg = PlanningConfig.FromDict(TestLayouts.WithTransitionCamp(ctx.PlanningDict), ctx.Units, new List<string>());
            BoardSession camp = BoardSession.Create(campCfg, ctx.Units, ctx.ShellDict, ctx.LayoutDict, 2026121965, new List<string>());
            camp.BeginPlanning();
            bool explicitWorks = campCfg.StartBuildings.Count == 3 && camp.Buildings.Count == 3;

            List<string> formalErrors = emptyCfg.Validate(ctx.Units, ctx.Statuses);
            report.Expect(arrayEmpty && missingEmpty && bareEmpty && explicitWorks && formalErrors.Count == 0,
                "[B603] 空数组 / 缺 start / 默认构造都不回落旧三建筑；正式空盘校验 0 错误；显式测试初态机制仍在",
                $"arrayEmpty={arrayEmpty} missingEmpty={missingEmpty} bare={bare.StartBuildings.Count} explicit={camp.Buildings.Count} errors={formalErrors.Count}");
        }

        // =================================================================
        // B604 / B605 / B606：初始装配 / 初始拥有 / 首轮 0 费
        // =================================================================
        private static void B604_InitialLoadoutSlots(CheckReport report, Ctx ctx)
        {
            ExpeditionBlueprints exp = ExpeditionBlueprints.NewExpedition(ctx.Cfg.Blueprints);
            BoardSession b = NewBoard(ctx, 2026121966);
            List<BlueprintSlotInfo> slots = b.BlueprintSlots();
            bool expSlots = exp.Slots.Count == 5 && exp.Slots[0] == "barracks" && exp.Slots[1] == "farm" &&
                            exp.Slots[2] == "watchtower" && exp.Slots[3] == "" && exp.Slots[4] == "";
            bool infoSlots = slots.Count == 5 && slots[0].BlueprintId == "barracks" && slots[0].Owned &&
                             slots[1].BlueprintId == "farm" && slots[1].Owned &&
                             slots[2].BlueprintId == "watchtower" && slots[2].Owned &&
                             slots[3].Empty && slots[3].BlueprintId == "" && slots[4].Empty;
            report.Expect(expSlots && infoSlots,
                "[B604] 初始装配固定 5 槽：0 兵营 / 1 农场 / 2 哨塔 / 3 空槽 / 4 空槽（空槽保留，不压缩）",
                $"exp=[{string.Join(",", exp.Slots)}] count={slots.Count}");
        }

        private static void B605_InitialOwned(CheckReport report, Ctx ctx)
        {
            ExpeditionBlueprints exp = ExpeditionBlueprints.NewExpedition(ctx.Cfg.Blueprints);
            bool owned = exp.Owned.Count == 3 && exp.IsOwned("barracks") && exp.IsOwned("farm") &&
                         exp.IsOwned("watchtower") && !exp.IsOwned("archery_range") &&
                         !exp.IsOwned("blacksmith") && !exp.IsOwned("lumber_mill") && !exp.IsOwned("town_hall");
            bool cfgOwned = ctx.Cfg.Blueprints.InitialOwned.Count == 3 &&
                            ctx.Cfg.Blueprints.InitialOwned.Contains("barracks") &&
                            ctx.Cfg.Blueprints.InitialOwned.Contains("farm") &&
                            ctx.Cfg.Blueprints.InitialOwned.Contains("watchtower");
            report.Expect(owned && cfgOwned,
                "[B605] 初始拥有只有已批准 3 张蓝图（兵营/农场/哨塔），其余 4 张建筑蓝图未拥有",
                $"owned=[{string.Join(",", exp.Owned)}]");
        }

        private static void B606_FirstRoundFreeCost(CheckReport report, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026121967);
            List<BlueprintSlotInfo> slots = b.BlueprintSlots();
            bool slotsFree = true;
            var detail = new List<string>();
            for (int i = 0; i < 3; i++)
            {
                BlueprintSlotInfo s = slots[i];
                bool ok = s.FirstRound && s.Planning && s.BaseCostCp == 1 && s.Discount == 1 &&
                          s.CostCp == 0 && s.UsesMax == 1 && s.UsesRemaining == 1 && s.CanUse && s.Reason == BlueprintReasons.Ok;
                slotsFree &= ok;
                detail.Add($"{s.BlueprintId}:{s.BaseCostCp}-{s.Discount}={s.CostCp}");
            }
            BlueprintPreview p1 = b.PreviewBlueprint("barracks", A2);
            BlueprintPreview p2 = b.PreviewBlueprint("farm", B2);
            BlueprintPreview p3 = b.PreviewBlueprint("watchtower", A4);
            bool previewsFree = p1.Valid && p1.FirstRound && p1.BaseCostCp == 1 && p1.Discount == 1 && p1.CostCp == 0 &&
                                p1.CpNow == 3 && p1.CpAfter == 3 && p1.UsesRemaining == 1 && p1.UsesRemainingAfter == 0 &&
                                p2.Valid && p2.CostCp == 0 && p3.Valid && p3.CostCp == 0;
            report.Expect(slotsFree && previewsFree,
                "[B606] 首轮 3 张初始蓝图实际费用全部为 0（基础 1 − 首轮优惠 1），预览/槽位同一口径",
                $"{string.Join(" ", detail)} p1=[{PreviewLine(p1)}]");
        }

        // =================================================================
        // B607 ~ B610：首轮建造 / 独立次数 / 重复使用拒绝 / 三张都用仍 3 CP
        // =================================================================
        private static void B607_BuildBarracksFirstRound(CheckReport report, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026121968);
            int eventsBefore = b.DrainEvents().Count;
            BlueprintResult r = b.ExecuteBlueprint("barracks", A2);
            List<BoardEvent> events = b.DrainEvents();
            BoardBuilding nb = b.BuildingAt(A2);
            bool ok = r.Ok && r.Action == "build" && r.Tile == A2 &&
                      r.BaseCostCp == 1 && r.CostCp == 0 && r.ResultStar == 1 &&
                      r.CpAfter == 3 && r.UsesRemaining == 0 &&
                      b.Match.Cp == 3 && b.BlueprintUsesRemaining("barracks") == 0 &&
                      nb != null && nb.DefId == "barracks" && nb.Star == 1 &&
                      nb.Source == "blueprint" && nb.ActionsLeft == 1 && nb.ActionsMax == 1 &&
                      b.Match.Buildings.Count == 1 && b.Match.Buildings[0].Plot == A2 &&
                      eventsBefore == 0 && events.Count == 1 && events[0].Kind == "placed" &&
                      events[0].Tile == A2 && events[0].DefId == "barracks";
            report.Expect(ok,
                "[B607] 首轮在 A2 建造兵营成功：0 CP、CP 仍为 3、兵营剩余次数归零、生成真实建筑（★1 / 1 行动）并发出 placed 事件",
                $"{ResultLine(r)} cp={b.Match.Cp} uses={b.BlueprintUsesRemaining("barracks")} nb={(nb != null)} ev={events.Count}");
        }

        private static void B608_OtherSlotsUntouched(CheckReport report, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026121969);
            b.ExecuteBlueprint("barracks", A2);
            List<BlueprintSlotInfo> slots = b.BlueprintSlots();
            bool ok = b.BlueprintUsesRemaining("farm") == 1 && b.BlueprintUsesRemaining("watchtower") == 1 &&
                      slots[1].BlueprintId == "farm" && slots[1].UsesRemaining == 1 && slots[1].CanUse &&
                      slots[1].CostCp == 0 && slots[2].BlueprintId == "watchtower" &&
                      slots[2].UsesRemaining == 1 && slots[2].CanUse && slots[2].CostCp == 0 &&
                      slots[0].UsesRemaining == 0 && !slots[0].CanUse && slots[0].Reason == BlueprintReasons.UsesExhausted &&
                      b.Match.Cp == 3;
            report.Expect(ok,
                "[B608] 兵营使用后农场/哨塔各自仍剩 1 次（独立账本），兵营槽明确显示 uses_exhausted；CP 仍 3",
                $"farm={b.BlueprintUsesRemaining("farm")} tower={b.BlueprintUsesRemaining("watchtower")} cp={b.Match.Cp}");
        }

        private static void B609_SecondUseSameRoundFails(CheckReport report, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026121970);
            b.ExecuteBlueprint("barracks", A2);
            b.DrainEvents();
            string before = BuildingSig(b) + "|" + UsesSig(b) + "|cp=" + b.Match.Cp;
            BlueprintPreview pv = b.PreviewBlueprint("barracks", A1);
            BlueprintResult r = b.ExecuteBlueprint("barracks", A1);
            List<BoardEvent> events = b.DrainEvents();
            string after = BuildingSig(b) + "|" + UsesSig(b) + "|cp=" + b.Match.Cp;
            bool ok = !pv.Valid && pv.Reason == BlueprintReasons.UsesExhausted &&
                      !r.Ok && r.Reason == BlueprintReasons.UsesExhausted &&
                      r.CpAfter == 3 && before == after && events.Count == 0 &&
                      b.BuildingAt(A1) == null && b.Buildings.Count == 1 && b.Buildings.Any(x => x.Tile == A2);
            report.Expect(ok,
                "[B609] 同轮第二次使用兵营被拒（uses_exhausted）：CP / 棋盘 / 次数 / 事件零变化，A1 未建出任何东西",
                $"pv=[{PreviewLine(pv)}] res=[{ResultLine(r)}] same={before == after} ev={events.Count}");
        }

        private static void B610_AllThreeFirstRoundFree(CheckReport report, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026121971);
            BlueprintResult r1 = b.ExecuteBlueprint("barracks", A2);
            BlueprintResult r2 = b.ExecuteBlueprint("farm", A1);
            BlueprintResult r3 = b.ExecuteBlueprint("watchtower", A4);
            bool ok = r1.Ok && r2.Ok && r3.Ok && r1.CostCp == 0 && r2.CostCp == 0 && r3.CostCp == 0 &&
                      b.Match.Cp == 3 && r3.CpAfter == 3 &&
                      b.BuildingAt(A2)?.DefId == "barracks" && b.BuildingAt(A1)?.DefId == "farm" &&
                      b.BuildingAt(A4)?.DefId == "watchtower" && b.Buildings.Count == 3 &&
                      b.BlueprintUsesRemaining("barracks") == 0 && b.BlueprintUsesRemaining("farm") == 0 &&
                      b.BlueprintUsesRemaining("watchtower") == 0;
            report.Expect(ok,
                "[B610] 同轮分别建成兵营(A2) / 农场(A1) / 哨塔(A4)：三次均 0 费，CP 仍为 3，三张蓝图各自次数归零",
                $"r1=[{ResultLine(r1)}] r2=[{ResultLine(r2)}] r3=[{ResultLine(r3)}] cp={b.Match.Cp}");
        }

        // =================================================================
        // B611 / B612：跨轮恢复不累积 / 第二轮基础费用扣费
        // =================================================================
        private static void B611_NextRoundRestoreNoAccumulate(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewCampaign(ctx, 2026121972);
            // 第 1 轮只用兵营；农场/哨塔不用（不得跨轮累积到 2 次）。
            BlueprintResult r1 = s.ExecuteBlueprintAt("barracks", A2);
            s.EndPlanning();
            s.BeginPlanning();
            bool round2 = s.Match.PlanningIndex == 2 && r1.Ok &&
                          s.Board.BlueprintUsesRemaining("barracks") == 1 &&
                          s.Board.BlueprintUsesRemaining("farm") == 1 &&
                          s.Board.BlueprintUsesRemaining("watchtower") == 1 &&
                          s.BlueprintSlots().Where(x => !x.Empty).All(x => x.UsesMax == 1 && x.UsesRemaining == 1);
            // 第 2 轮只用农场；第 3 轮仍各 1 次，不会变成 2。
            s.ExecuteBlueprintAt("farm", A1);
            s.EndPlanning();
            s.BeginPlanning();
            bool round3 = s.Match.PlanningIndex == 3 &&
                          s.Board.BlueprintUsesRemaining("barracks") == 1 &&
                          s.Board.BlueprintUsesRemaining("farm") == 1 &&
                          s.Board.BlueprintUsesRemaining("watchtower") == 1;
            report.Expect(round2 && round3,
                "[B611] 进入下一轮每张已装配蓝图各自恢复 1 次；未用机会不跨轮累积（UsesMax 恒 1）",
                $"round2={round2} round3={round3} pi={s.Match.PlanningIndex}");
        }

        private static void B612_RoundTwoBaseCost(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewCampaign(ctx, 2026121973);
            s.ExecuteBlueprintAt("barracks", A2);   // 第 1 轮：0 费
            s.EndPlanning();
            s.BeginPlanning();
            bool costsBase = s.Match.PlanningIndex == 2 && s.Match.Cp == 3 &&
                             s.Board.BlueprintSlots().Take(3).All(x =>
                                 !x.Empty && x.BaseCostCp == 1 && x.Discount == 0 && x.CostCp == 1 && x.CanUse);
            BlueprintPreview pv = s.PreviewBlueprint("farm", A1);
            BlueprintResult r1 = s.ExecuteBlueprintAt("farm", A1);
            BlueprintResult r2 = s.ExecuteBlueprintAt("watchtower", A4);
            BlueprintResult r3 = s.ExecuteBlueprintAt("barracks", A3);
            bool ok = costsBase && pv.Valid && pv.Discount == 0 && pv.CostCp == 1 && pv.CpAfter == 2 &&
                      r1.Ok && r1.CostCp == 1 && r1.CpAfter == 2 &&
                      r2.Ok && r2.CostCp == 1 && r2.CpAfter == 1 &&
                      r3.Ok && r3.CostCp == 1 && r3.CpAfter == 0 &&
                      s.Match.Cp == 0 && s.Board.BuildingAt(A3)?.DefId == "barracks" &&
                      s.Board.Buildings.Count == 4;
            report.Expect(ok,
                "[B612] 第二轮费用恢复基础值（1 CP，无首轮优惠）；三次建造各扣 1 CP：3→2→1→0",
                $"costsBase={costsBase} pv=[{PreviewLine(pv)}] r1=[{ResultLine(r1)}] r2=[{ResultLine(r2)}] r3=[{ResultLine(r3)}] cp={s.Match.Cp}");
        }

        // =================================================================
        // B613 ~ B616：直接升星合法 / 错类型拒绝 / 满星拒绝 / 缺 CP 拒绝
        // =================================================================
        private static void B613_DirectUpgradeLegal(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewCampaign(ctx, 2026121974);
            BlueprintResult build = s.ExecuteBlueprintAt("barracks", A2);
            int bid = s.Board.BuildingAt(A2)?.Id ?? 0;
            s.Board.DrainEvents();
            s.EndPlanning();
            s.BeginPlanning();
            BlueprintPreview pv = s.PreviewBlueprint("barracks", A2);
            BlueprintResult up = s.ExecuteBlueprintAt("barracks", A2);
            List<BoardEvent> events = s.Board.DrainEvents();
            BoardBuilding nb = s.Board.BuildingAt(A2);
            bool ok = build.Ok && pv.Valid && pv.Action == "upgrade" && pv.IsUpgrade &&
                      pv.CurrentStar == 1 && pv.ResultStar == 2 && pv.BaseCostCp == 1 && pv.CostCp == 1 &&
                      pv.Discount == 0 && pv.UsesRemaining == 1 && pv.UsesRemainingAfter == 0 && pv.CpAfter == 2 &&
                      up.Ok && up.Action == "upgrade" && up.ResultStar == 2 && up.CostCp == 1 &&
                      up.CpAfter == 2 && up.UsesRemaining == 0 &&
                      nb != null && nb.Id == bid && nb.DefId == "barracks" && nb.Star == 2 &&
                      nb.Source == "blueprint" && s.Board.Buildings.Count == 1 &&
                      s.Match.Cp == 2 && s.Board.BlueprintUsesRemaining("barracks") == 0 &&
                      events.Count == 1 && events[0].Kind == "upgraded" &&
                      events[0].Tile == A2 && events[0].Star == 2;
            report.Expect(ok,
                "[B613] 同名未满星建筑可直接升星：★1→★2，费用同新建（第二轮 1 CP，CP 3→2），消耗本轮 1 次，保留实例身份，发出 upgraded 事件",
                $"pv=[{PreviewLine(pv)}] up=[{ResultLine(up)}] id={bid}->{nb?.Id} star={nb?.Star} ev={events.Count}");
        }

        private static void B614_UpgradeWrongBuildingRejected(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewCampaign(ctx, 2026121975);
            s.ExecuteBlueprintAt("barracks", A2);
            s.ExecuteBlueprintAt("farm", A1);
            s.Board.DrainEvents();
            s.EndPlanning();
            s.BeginPlanning();
            var sc = new SessionCtx { Session = s };
            string before = FullSig(sc);
            BoardBuilding farmBefore = s.Board.BuildingAt(A1);
            int farmId = farmBefore?.Id ?? 0;
            BlueprintPreview pv = s.PreviewBlueprint("barracks", A1);
            BlueprintResult r = s.ExecuteBlueprintAt("barracks", A1);
            List<BoardEvent> events = s.Board.DrainEvents();
            string after = FullSig(sc);
            BoardBuilding farmAfter = s.Board.BuildingAt(A1);
            bool ok = farmBefore != null && farmBefore.DefId == "farm" &&
                      !pv.Valid && pv.Reason == BlueprintReasons.WrongBuilding &&
                      !r.Ok && r.Reason == BlueprintReasons.WrongBuilding && r.CpAfter == 3 &&
                      before == after && events.Count == 0 &&
                      farmAfter != null && farmAfter.Id == farmId && farmAfter.DefId == "farm" &&
                      farmAfter.Star == 1 &&
                      s.Board.BlueprintUsesRemaining("barracks") == 1 && s.Board.BlueprintUsesRemaining("farm") == 1;
            report.Expect(ok,
                "[B614] 不同名建筑上使用兵营蓝图被拒（wrong_building）：不改变建筑/星级/实例/CP/次数/手牌，零事件",
                $"pv=[{PreviewLine(pv)}] res=[{ResultLine(r)}] same={before == after} ev={events.Count}");
        }

        private static void B615_UpgradeMaxStarRejected(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewCampaign(ctx, 2026121976);
            s.ExecuteBlueprintAt("barracks", A2);          // 第 1 轮建 ★1
            s.EndPlanning(); s.BeginPlanning();            // 第 2 轮 ★2
            bool up1 = s.ExecuteBlueprintAt("barracks", A2).Ok;
            s.EndPlanning(); s.BeginPlanning();            // 第 3 轮 ★3
            bool up2 = s.ExecuteBlueprintAt("barracks", A2).Ok;
            BoardBuilding b3 = s.Board.BuildingAt(A2);
            int bid = b3?.Id ?? 0;
            s.EndPlanning(); s.BeginPlanning();            // 第 4 轮尝试再升
            s.Board.DrainEvents();
            var sc = new SessionCtx { Session = s };
            string before = FullSig(sc);
            BlueprintPreview pv = s.PreviewBlueprint("barracks", A2);
            BlueprintResult r = s.ExecuteBlueprintAt("barracks", A2);
            List<BoardEvent> events = s.Board.DrainEvents();
            string after = FullSig(sc);
            BoardBuilding bAfter = s.Board.BuildingAt(A2);
            bool ok = up1 && up2 && b3 != null && b3.Star == 3 &&
                      !pv.Valid && pv.Reason == BlueprintReasons.MaxStar &&
                      !r.Ok && r.Reason == BlueprintReasons.MaxStar && r.CpAfter == 3 &&
                      before == after && events.Count == 0 &&
                      bAfter != null && bAfter.Id == bid && bAfter.Star == 3 &&
                      s.Board.BlueprintUsesRemaining("barracks") == 1 && s.Match.Cp == 3;
            report.Expect(ok,
                "[B615] 满星（★3）建筑再升星被拒（max_star）：不扣 CP/次数，不改星级/实例，零事件",
                $"pv=[{PreviewLine(pv)}] res=[{ResultLine(r)}] same={before == after} star={bAfter?.Star}");
        }

        private static void B616_NoCpRejected(CheckReport report, Ctx ctx)
        {
            // 额外装配铁匠铺（基础费 2，首轮实付 1）；把 CP 花光 → 预览/执行都必须 no_cp 且零副作用。
            ExpeditionBlueprints exp = ExpeditionWithExtra(ctx, "blacksmith", 3);
            BoardSession b = NewBoard(ctx, 2026121977, null, exp);
            if (!b.Match.SpendCp(b.Match.Cp))
            {
                report.Expect(false, "[B616] 测试准备：花光 CP", "SpendCp failed");
                return;
            }
            string before = "cp=" + b.Match.Cp + "|board=" + BuildingSig(b) + "|uses=" + UsesSig(b);
            BlueprintSlotInfo slot3 = b.BlueprintSlot(3);
            BlueprintTargets noCpTargets = b.BlueprintTargetsFor("blacksmith");
            BlueprintPreview pv = b.PreviewBlueprint("blacksmith", A1);
            BlueprintResult r = b.ExecuteBlueprint("blacksmith", A1);
            List<BoardEvent> events = b.DrainEvents();
            string after = "cp=" + b.Match.Cp + "|board=" + BuildingSig(b) + "|uses=" + UsesSig(b);
            bool ok = slot3.BlueprintId == "blacksmith" && slot3.CostCp == 1 && slot3.BaseCostCp == 2 &&
                      slot3.Discount == 1 && !slot3.CanUse && slot3.Reason == BlueprintReasons.NoCp &&
                      !pv.Valid && pv.Reason == BlueprintReasons.NoCp && pv.CostCp == 1 && pv.CpNow == 0 && pv.CpAfter == 0 &&
                      noCpTargets.Empty.Count == 0 && noCpTargets.Upgrade.Count == 0 &&
                      !r.Ok && r.Reason == BlueprintReasons.NoCp && r.CpAfter == 0 &&
                      before == after && events.Count == 0 && b.BuildingAt(A1) == null &&
                      b.BlueprintUsesRemaining("blacksmith") == 1;
            report.Expect(ok,
                "[B616] 指挥点不足被拒（no_cp）：槽位/预览/执行一致；不建建筑、不扣次数、CP 仍 0、零事件",
                $"slot=[{slot3.Reason}:{slot3.CostCp}] pv=[{PreviewLine(pv)}] res=[{ResultLine(r)}] same={before == after}");
        }

        // =================================================================
        // B617：空槽 / 未拥有 / 未装配 / 非法 ID
        // =================================================================
        private static void B617_EmptyUnownedUnequippedUnknown(CheckReport report, Ctx ctx)
        {
            // 拥有但不装配：archery_range（Grant 进 owned，不放进 5 槽）。
            ExpeditionBlueprints exp = ExpeditionWithExtra(ctx, "archery_range", -1);
            BoardSession b = NewBoard(ctx, 2026121978, null, exp);
            string before = BuildingSig(b) + "|" + UsesSig(b) + "|cp=" + b.Match.Cp;

            BlueprintPreview pEmpty = b.PreviewBlueprint("", A1);
            BlueprintResult rEmpty = b.ExecuteBlueprint("", A1);
            BlueprintPreview pUnknown = b.PreviewBlueprint("not_a_blueprint", A1);
            BlueprintResult rUnknown = b.ExecuteBlueprint("not_a_blueprint", A1);
            BlueprintPreview pNotOwned = b.PreviewBlueprint("blacksmith", A1);
            BlueprintResult rNotOwned = b.ExecuteBlueprint("blacksmith", A1);
            BlueprintPreview pNotEq = b.PreviewBlueprint("archery_range", A1);
            BlueprintResult rNotEq = b.ExecuteBlueprint("archery_range", A1);
            int events = b.DrainEvents().Count;
            string after = BuildingSig(b) + "|" + UsesSig(b) + "|cp=" + b.Match.Cp;
            bool slotReasons = b.BlueprintSlot(3).Empty && b.BlueprintSlot(3).Reason == BlueprintReasons.EmptySlot &&
                               b.BlueprintSlot(4).Empty && b.BlueprintSlot(4).Reason == BlueprintReasons.EmptySlot;
            bool ok = pEmpty.Reason == BlueprintReasons.EmptySlot && rEmpty.Reason == BlueprintReasons.EmptySlot &&
                      pUnknown.Reason == BlueprintReasons.UnknownBlueprint && rUnknown.Reason == BlueprintReasons.UnknownBlueprint &&
                      pNotOwned.Reason == BlueprintReasons.NotOwned && rNotOwned.Reason == BlueprintReasons.NotOwned &&
                      pNotEq.Reason == BlueprintReasons.NotEquipped && rNotEq.Reason == BlueprintReasons.NotEquipped &&
                      slotReasons && before == after && events == 0 && b.Buildings.Count == 0 && b.Match.Cp == 3 &&
                      exp.IsOwned("archery_range") && !exp.IsEquipped("archery_range") && !exp.IsOwned("blacksmith");
            report.Expect(ok,
                "[B617] 空槽(empty_slot) / 未拥有(not_owned) / 已拥有但未装配(not_equipped) / 非法 ID(unknown_blueprint) 全部拒绝且零副作用",
                $"empty={pEmpty.Reason} unknown={pUnknown.Reason} notOwned={pNotOwned.Reason} notEq={pNotEq.Reason} same={before == after}");
        }

        // =================================================================
        // B618：非法格 / 取消 / 重复松手不重复执行
        // =================================================================
        private static void B618_IllegalTileCancelDoubleRelease(CheckReport report, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026121979);
            string before = BuildingSig(b) + "|" + UsesSig(b) + "|cp=" + b.Match.Cp;
            int badTilesOk = 0;
            foreach (int tile in new[] { 1, 0, 11, 99, -3 })
            {
                BlueprintPreview pv = b.PreviewBlueprint("barracks", tile);
                BlueprintResult r = b.ExecuteBlueprint("barracks", tile);
                if (!pv.Valid && pv.Reason == BlueprintReasons.IllegalTile &&
                    !r.Ok && r.Reason == BlueprintReasons.IllegalTile) badTilesOk += 1;
            }
            int eventsAfterIllegal = b.DrainEvents().Count;
            string afterIllegal = BuildingSig(b) + "|" + UsesSig(b) + "|cp=" + b.Match.Cp;

            // 取消（多次只读预览 / 未执行的预览）不改变任何状态；重复松手 = 第二次执行同一建造必须拒绝且不重复产出。
            BlueprintPreview p1 = b.PreviewBlueprint("barracks", A2);
            BlueprintPreview p2 = b.PreviewBlueprint("barracks", A2);
            string afterPreview = BuildingSig(b) + "|" + UsesSig(b) + "|cp=" + b.Match.Cp;
            BlueprintResult first = b.ExecuteBlueprint("barracks", A2);
            string afterFirst = BuildingSig(b) + "|" + UsesSig(b) + "|cp=" + b.Match.Cp;
            b.DrainEvents();
            BlueprintResult second = b.ExecuteBlueprint("barracks", A2);
            List<BoardEvent> events2 = b.DrainEvents();
            string afterSecond = BuildingSig(b) + "|" + UsesSig(b) + "|cp=" + b.Match.Cp;
            bool ok = badTilesOk == 5 && eventsAfterIllegal == 0 && before == afterIllegal &&
                      p1.Valid && p2.Valid && before == afterPreview &&
                      first.Ok && afterFirst != before && !second.Ok &&
                      second.Reason == BlueprintReasons.UsesExhausted &&
                      afterSecond == afterFirst && events2.Count == 0 &&
                      b.BuildingAt(A2) != null && b.Buildings.Count == 1 && b.Match.Cp == 3;
            report.Expect(ok,
                "[B618] 非法格（1/0/11/99/-3）拒绝且零副作用；纯预览不改状态；重复松手第二次被拒、不重复建造/扣费/扣次",
                $"bad={badTilesOk}/5 preSame={before == afterPreview} first={first.Ok} second={second.Reason} sameAfter={afterSecond == afterFirst}");
        }

        // =================================================================
        // B619：预览只读；执行以当时权威状态重新判定
        // =================================================================
        private static void B619_PreviewReadOnlyReevaluateOnExecute(CheckReport report, Ctx ctx)
        {
            // 1) 目标被占：预览兵营→A2 合法；随后用真实建造牌（旧机制显式测试授予）在 A2 建农场；执行兵营必须重新判定为 wrong_building。
            BoardSession b = NewBoard(ctx, 2026121980);
            BlueprintPreview stale = b.PreviewBlueprint("barracks", A2);
            bool staleValid = stale.Valid && stale.Action == "build" && stale.CostCp == 0;
            CardInstance oldBuild = b.Match.NewInstance("build_farm", 1, false, false);
            b.Match.AddToHand(oldBuild);
            PlayResult placedFarm = b.PlayAt(oldBuild.Token, A2);
            b.DrainEvents();
            string sigBefore = BuildingSig(b) + "|cp=" + b.Match.Cp;
            BlueprintResult r1 = b.ExecuteBlueprint("barracks", A2);
            int ev1 = b.DrainEvents().Count;
            string sigAfter = BuildingSig(b) + "|cp=" + b.Match.Cp;
            bool staleCase = staleValid && placedFarm.Ok && !r1.Ok &&
                             r1.Reason == BlueprintReasons.WrongBuilding &&
                             r1.CpAfter == b.Match.Cp && sigBefore == sigAfter && ev1 == 0 &&
                             b.BuildingAt(A2)?.DefId == "farm" &&
                             b.BlueprintUsesRemaining("barracks") == 1;

            // 2) 次数耗尽：预览兵营→A1 合法；先执行兵营→A2 用掉本轮次数；再拿旧预览去 A1 执行 → uses_exhausted。
            BoardSession b2 = NewBoard(ctx, 2026121981);
            BlueprintPreview stale2 = b2.PreviewBlueprint("barracks", A1);
            bool staleValid2 = stale2.Valid;
            BlueprintResult first = b2.ExecuteBlueprint("barracks", A2);
            b2.DrainEvents();
            string sigBefore2 = BuildingSig(b2) + "|cp=" + b2.Match.Cp;
            BlueprintResult r2 = b2.ExecuteBlueprint("barracks", A1);
            int ev2 = b2.DrainEvents().Count;
            string sigAfter2 = BuildingSig(b2) + "|cp=" + b2.Match.Cp;
            bool staleCase2 = staleValid2 && first.Ok && !r2.Ok &&
                              r2.Reason == BlueprintReasons.UsesExhausted &&
                              r2.CpAfter == 3 && sigBefore2 == sigAfter2 && ev2 == 0 &&
                              b2.BuildingAt(A1) == null && b2.Buildings.Count == 1;

            // 3) 费用不足：预览黑铁匠铺→A1 合法（首轮实付 1）；把 CP 花光后执行 → no_cp，不扣次数/不建。
            ExpeditionBlueprints exp = ExpeditionWithExtra(ctx, "blacksmith", 3);
            BoardSession b3 = NewBoard(ctx, 2026121982, null, exp);
            BlueprintPreview stale3 = b3.PreviewBlueprint("blacksmith", A1);
            bool staleValid3 = stale3.Valid && stale3.CostCp == 1;
            b3.Match.SpendCp(b3.Match.Cp);
            string sigBefore3 = BuildingSig(b3) + "|" + UsesSig(b3) + "|cp=" + b3.Match.Cp;
            BlueprintResult r3 = b3.ExecuteBlueprint("blacksmith", A1);
            int ev3 = b3.DrainEvents().Count;
            string sigAfter3 = BuildingSig(b3) + "|" + UsesSig(b3) + "|cp=" + b3.Match.Cp;
            bool staleCase3 = staleValid3 && !r3.Ok && r3.Reason == BlueprintReasons.NoCp &&
                              sigBefore3 == sigAfter3 && ev3 == 0 &&
                              b3.BuildingAt(A1) == null && b3.BlueprintUsesRemaining("blacksmith") == 1;

            report.Expect(staleCase && staleCase2 && staleCase3,
                "[B619] 预览只读不改状态；松手执行以当时权威状态重新判定（目标被占→wrong_building / 次数耗尽→uses_exhausted / 费用不足→no_cp）",
                $"staleBuild={staleCase} staleUses={staleCase2} staleCp={staleCase3} " +
                $"r1={r1.Reason}:{r1.CpAfter} r2={r2.Reason}:{r2.CpAfter} r3={r3.Reason}:{r3.CpAfter}");
        }

        // =================================================================
        // B620：非规划阶段（执行阶段）锁定
        // =================================================================
        private static void B620_NonPlanningLocked(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewCampaign(ctx, 2026121983);
            BlueprintPreview pBefore = s.PreviewBlueprint("barracks", A2);
            bool planOk = pBefore.Valid && pBefore.CostCp == 0;
            s.EndPlanning();
            var sc = new SessionCtx { Session = s };
            string endSig = FullSig(sc);
            BlueprintPreview pEnd = s.PreviewBlueprint("barracks", A2);
            BlueprintResult rEnd = s.ExecuteBlueprintAt("barracks", A2);
            string endSigAfter = FullSig(sc);
            bool endLocked = !pEnd.Valid && pEnd.Reason == BlueprintReasons.NotPlanning &&
                             pEnd.CpNow == 3 && pEnd.CpAfter == 3 && pEnd.UsesRemaining == 1 &&
                             rEnd.CpAfter == 3 && rEnd.UsesRemaining == 1 &&
                             !rEnd.Ok && rEnd.Reason == BlueprintReasons.NotPlanning &&
                             endSig == endSigAfter;

            s.BeginRound();
            bool executing = s.Executing;
            string execSig = FullSig(sc);
            BlueprintPreview pExec = s.PreviewBlueprint("barracks", A2);
            BlueprintResult rExec = s.ExecuteBlueprintAt("barracks", A2);
            bool targetsEmpty = s.BlueprintTargetsFor("barracks").Empty.Count == 0 &&
                                s.BlueprintTargetsFor("barracks").Upgrade.Count == 0;
            List<BlueprintSlotInfo> lockedSlots = s.BlueprintSlots();
            bool slotLocked = lockedSlots[0].BlueprintId == "barracks" && !lockedSlots[0].CanUse &&
                              !lockedSlots[0].Planning && lockedSlots[0].Reason == BlueprintReasons.NotPlanning &&
                              lockedSlots[0].UsesRemaining == 1;
            string execSigAfter = FullSig(sc);
            bool execLocked = executing && !pExec.Valid && pExec.Reason == BlueprintReasons.NotPlanning &&
                              pExec.CpNow == 3 && pExec.CpAfter == 3 && pExec.UsesRemaining == 1 &&
                              rExec.CpAfter == 3 && rExec.UsesRemaining == 1 &&
                              !rExec.Ok && rExec.Reason == BlueprintReasons.NotPlanning &&
                              targetsEmpty && slotLocked && execSig == execSigAfter &&
                              s.Board.Buildings.Count == 0 && s.Match.Cp == 3;

            // 回到下一轮规划：恢复可用（第二轮费用 1）。
            s.SettleRound();
            s.BeginPlanning();
            BlueprintPreview pNext = s.PreviewBlueprint("barracks", A2);
            bool backOk = !s.Executing && s.Match.PlanningIndex == 2 && pNext.Valid && pNext.CostCp == 1 &&
                          s.Board.BlueprintUsesRemaining("barracks") == 1;
            report.Expect(planOk && endLocked && execLocked && backOk,
                "[B620] 非规划阶段（EndPlanning 后 / 执行阶段）蓝图不可用：预览/执行→not_planning、目标空、槽位锁定，CP/棋盘/次数零变化；回到下一轮规划恢复",
                $"planOk={planOk} endLocked={endLocked} execLocked={execLocked} backOk={backOk} exec={executing}");
        }

        // =================================================================
        // B621 / B622：正式训练征募链路 / 新农场同排给养
        // =================================================================
        private static void B621_TrainRecruitChainAfterBlueprint(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewCampaign(ctx, 2026121984);
            BlueprintResult build = s.ExecuteBlueprintAt("barracks", A2);
            CardInstance train = FindDef(s.Match.Hand, "attack_infantry");
            if (train == null) { report.Expect(false, "[B621] 起手有训练牌", "missing attack_infantry"); return; }
            ProductionPreview pv = s.Board.PreviewProduction(train.Token, A2);
            PlayResult play = s.PlayCardAt(train.Token, A2);
            bool pvOk = pv.Valid && pv.ActionOk && pv.Rows.Count == 1 &&
                        pv.Rows[0].Squad.Origin == ProductionOrigins.Base &&
                        pv.Rows[0].Squad.Units == 4 && pv.Rows[0].Squad.Star == 1 &&
                        pv.Rows[0].Squad.SourceBuilding == "barracks" && pv.Rows[0].Squad.SourceTile == A2 &&
                        pv.Rows[0].Squad.SourceBuildingId == s.Board.BuildingAt(A2).Id;
            bool playOk = play.Ok && play.Produced == 4 && play.CostCp == 1 &&
                          s.Match.Cp == 2 && s.Match.Hand.Count == 4 && s.Match.Discard.Count == 1 &&
                          s.Board.ActionsLeftAt(A2) == 0 && s.Match.Army.Count == 1 &&
                          s.Match.Army[0].Units == 4 && s.Match.Army[0].SourceBuilding == "barracks" &&
                          s.Match.Army[0].SourceTile == A2 && s.Match.Army[0].Origin == ProductionOrigins.Base;
            CardInstance second = FindDef(s.Match.Hand, "attack_infantry");
            TargetCheck tc = second != null ? s.Board.CheckTarget(second.Token, A2) : null;
            bool actionBlocked = tc != null && !tc.Ok;
            report.Expect(build.Ok && pvOk && playOk && actionBlocked,
                "[B621] 蓝图新建兵营后正式训练/征募链路即刻识别：预览与实打都产出 4 名★1 步兵（来源 barracks/A2/实例身份），扣 1 CP 与 1 行动；再打同格被拒",
                $"pv=[{pv.Valid}/{pv.Rows.Count}:{(pv.Rows.Count > 0 ? pv.Rows[0].Squad.Units : 0)}] play={play.Ok}/{play.Produced} cp={s.Match.Cp} act={s.Board.ActionsLeftAt(A2)} tc={tc?.Ok}");
        }

        private static void B622_NewFarmAdjacentSupportImmediate(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewCampaign(ctx, 2026121985);
            // 先建农场 A1，再在它同排右邻 A2 建兵营 → 农场左优先选中同排兵营，立即给养 +2。
            BlueprintResult rf = s.ExecuteBlueprintAt("farm", A1);
            BlueprintResult rb = s.ExecuteBlueprintAt("barracks", A2);
            List<SupportLink> links = s.Board.AllSupportLinks();
            SupportLink link = links.Count == 1 ? links[0] : null;
            CellBuff buff = s.Board.BuffAt(A2);
            bool support = rf.Ok && rb.Ok && link != null &&
                           link.FromTile == A1 && link.FromDef == "farm" &&
                           link.ToTile == A2 && link.ToDef == "barracks" &&
                           link.StrategyId == "grain_supply" && link.FromStar == 1 &&
                           buff.UnitsAdd == 2 && buff.ExternalAdds.Count == 1 && buff.ExternalAdds[0].Count == 2;
            CardInstance train = FindDef(s.Match.Hand, "attack_infantry");
            ProductionPreview pv = train != null ? s.Board.PreviewProduction(train.Token, A2) : null;
            bool pvOk = pv != null && pv.Valid && pv.Rows.Count == 2 &&
                        pv.Rows.Any(r => r.Squad.Origin == ProductionOrigins.Base && r.Squad.Units == 4 && r.Squad.SourceTile == A2) &&
                        pv.Rows.Any(r => r.Squad.Origin == ProductionOrigins.ExternalFarm && r.Squad.Units == 2 && r.Squad.OriginTile == A1);
            PlayResult play = train != null ? s.PlayCardAt(train.Token, A2) : null;
            bool playOk = play != null && play.Ok && play.Produced == 6 &&
                          s.Match.Army.Count == 2 &&
                          s.Match.Army.Sum(x => x.Units) == 6 &&
                          s.Match.Army.Any(x => x.Origin == ProductionOrigins.Base && x.Units == 4) &&
                          s.Match.Army.Any(x => x.Origin == ProductionOrigins.ExternalFarm && x.Units == 2 && x.OriginTile == A1) &&
                          s.Board.ActionsLeftAt(A1) == 1 && s.Board.ActionsLeftAt(A2) == 0;
            report.Expect(support && pvOk && playOk,
                "[B622] 蓝图新建农场与兵营同排相邻：正式支援立即生效（grain_supply A1→A2，+2 步兵）；预览/实打 = 主体 4 + 农场追加 2 = 6",
                $"support={support} links={links.Count} add={buff.UnitsAdd} produced={play?.Produced} army={s.Match.Army.Count}");
        }

        // =================================================================
        // B623：移动 / 交换 / 合并后蓝图账本不被重置
        // =================================================================
        private static void B623_LedgerNotResetByMoveSwapMerge(CheckReport report, Ctx ctx)
        {
            // 场景 1：移动与交换
            CampaignSession s = NewCampaign(ctx, 2026121986);
            s.ExecuteBlueprintAt("barracks", A2);
            s.ExecuteBlueprintAt("farm", A1);
            s.ExecuteBlueprintAt("watchtower", A4);
            s.EndPlanning(); s.BeginPlanning();
            // 第 2 轮：先用兵营蓝图（次数 1→0），再做移动/交换，专门防止“重算账本把已用恢复成 1”。
            BlueprintResult spent = s.ExecuteBlueprintAt("barracks", A3);
            string usesBefore = UsesSig(s.Board);
            int cpBefore = s.Match.Cp;
            BuildingOpResult mv = s.ExecuteBuildingOp(A1, B3);
            bool usesAfterMove = UsesSig(s.Board) == usesBefore && s.Match.Cp == cpBefore;
            BuildingOpResult sw = s.ExecuteBuildingOp(A2, A4);
            bool usesAfterSwap = UsesSig(s.Board) == usesBefore && s.Match.Cp == cpBefore;

            // 场景 2：同名合并（第 1 轮兵营 A2；第 2 轮再建兵营 A3 → A3 合进 A2 升 ★2）。
            CampaignSession m = NewCampaign(ctx, 2026121987);
            m.ExecuteBlueprintAt("barracks", A2);
            m.EndPlanning(); m.BeginPlanning();          // 第 2 轮：uses 全恢复 1，CP 3
            BlueprintResult r2 = m.ExecuteBlueprintAt("barracks", A3);   // 花 1 CP，uses barracks→0
            string mUsesBefore = UsesSig(m.Board);
            int mCpBefore = m.Match.Cp;
            BuildingOpResult mg = m.ExecuteBuildingOp(A3, A2);
            bool usesAfterMerge = UsesSig(m.Board) == mUsesBefore && m.Match.Cp == mCpBefore &&
                                  r2.CostCp == 1 && mCpBefore == 2 &&
                                  mg.Ok && mg.Op == BuildingOpKinds.Merge && mg.Star == 2 &&
                                  m.Board.BuildingAt(A2)?.Star == 2 && m.Board.BuildingAt(A3) == null &&
                                  m.Board.BlueprintUsesRemaining("barracks") == 0 &&
                                  m.Board.BlueprintUsesRemaining("farm") == 1 &&
                                  m.Board.BlueprintUsesRemaining("watchtower") == 1;
            bool spentKept = spent.Ok && spent.CostCp == 1 && cpBefore == 2 &&
                             s.Board.BlueprintUsesRemaining("barracks") == 0 &&
                             s.Board.BlueprintUsesRemaining("farm") == 1 &&
                             s.Board.BlueprintUsesRemaining("watchtower") == 1;
            report.Expect(mv.Ok && mv.Op == BuildingOpKinds.Move && sw.Ok && sw.Op == BuildingOpKinds.Swap &&
                          usesAfterMove && usesAfterSwap && mg.Ok && usesAfterMerge && spentKept,
                "[B623] 建筑移动 / 交换 / 同名合并后蓝图账本不重置：已用 0 次不被恢复、未用不被改成 0，CP 不变",
                $"spent={spent.Ok}:{spent.CostCp}:cp{cpBefore} uses=[{usesBefore}] mv={mv.Ok}:{mv.Op} sw={sw.Ok}:{sw.Op} merge={mg.Ok}:{mg.Op} mergeKeep={usesAfterMerge}");
        }

        // =================================================================
        // B624：直接升星不刷新已耗建筑行动、不破坏生产快照
        // =================================================================
        private static void B624_DirectUpgradeKeepsActionAndSnapshot(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewCampaign(ctx, 2026121988);
            s.ExecuteBlueprintAt("barracks", A2);
            s.EndPlanning(); s.BeginPlanning();          // 第 2 轮：兵营 1 行动 / 蓝图 1 次
            int bid = s.Board.BuildingAt(A2)?.Id ?? 0;
            CardInstance train = FindDef(s.Match.Hand, "attack_infantry");
            PlayResult play = train != null ? s.PlayCardAt(train.Token, A2) : null;
            bool consumed = play != null && play.Ok && s.Board.ActionsLeftAt(A2) == 0 &&
                            s.Match.Army.Count == 1;
            PlannedSquad snapshot = s.Match.Army.Count > 0 ? s.Match.Army[0] : null;
            int armyBefore = s.Match.Army.Count;
            BlueprintResult up = s.ExecuteBlueprintAt("barracks", A2);
            BoardBuilding nb = s.Board.BuildingAt(A2);
            PlannedSquad current = s.Match.Army.Count > 0 ? s.Match.Army[0] : null;
            bool ok = consumed && up.Ok && up.Action == "upgrade" && up.ResultStar == 2 &&
                      nb != null && nb.Id == bid && nb.Star == 2 &&
                      nb.ActionsLeft == 0 && nb.ActionsMax == 1 &&
                      s.Board.HasActionAt(A2) == false &&
                      s.Match.Army.Count == armyBefore && snapshot != null &&
                      ReferenceEquals(current, snapshot) &&
                      current.Star == 1 && current.Units == 4 &&
                      current.SourceBuilding == "barracks" && current.SourceTile == A2 &&
                      current.SourceBuildingId == bid && current.Origin == ProductionOrigins.Base &&
                      s.Match.Cp == 1 && s.Board.BlueprintUsesRemaining("barracks") == 0;
            // 升星后本轮已行动：再打第二张训练牌到 A2 仍被拒（行动不因升星刷新）。
            CardInstance second = FindDef(s.Match.Hand, "attack_infantry");
            TargetCheck tc = second != null ? s.Board.CheckTarget(second.Token, A2) : null;
            bool stillBlocked = tc != null && !tc.Ok && s.Match.Army.Count == armyBefore;
            report.Expect(ok && stillBlocked,
                "[B624] 直接升星保留原实例与已耗行动（★2 / 行动 0，不刷新）；已生成的生产快照（★1 / 4 人 / 来源 A2）不被改写或新增",
                $"id={bid}->{nb?.Id} star={nb?.Star} act={nb?.ActionsLeft} army={armyBefore}->{s.Match.Army.Count} stillBlocked={stillBlocked}");
        }

        // =================================================================
        // B625 / B626：跨轮保留棋盘 / 新遭遇清盘保留远征资产
        // =================================================================
        private static void B625_NextRoundKeepsBoard(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewCampaign(ctx, 2026121989);
            s.ExecuteBlueprintAt("barracks", A2);
            s.ExecuteBlueprintAt("farm", A1);
            s.ExecuteBlueprintAt("watchtower", A4);
            var before = new List<int>();
            foreach (int t in new[] { A1, A2, A4 }) before.Add(s.Board.BuildingAt(t).Id);
            s.Board.SpendBuildingAction(A2);
            s.EndPlanning();
            s.BeginPlanning();
            bool ids = s.Board.BuildingAt(A1)?.Id == before[0] && s.Board.BuildingAt(A2)?.Id == before[1] &&
                       s.Board.BuildingAt(A4)?.Id == before[2] &&
                       s.Board.BuildingAt(A1)?.DefId == "farm" && s.Board.BuildingAt(A2)?.DefId == "barracks" &&
                       s.Board.BuildingAt(A4)?.DefId == "watchtower" &&
                       s.Board.BuildingAt(A1)?.Star == 1 && s.Board.BuildingAt(A2)?.Star == 1 &&
                       s.Board.Buildings.Count == 3;
            bool reset = s.Match.PlanningIndex == 2 && s.Match.Cp == 3 &&
                         s.Board.ActionsLeftAt(A1) == 1 && s.Board.ActionsLeftAt(A2) == 1 &&
                         s.Board.ActionsLeftAt(A4) == 1 &&
                         s.Board.BlueprintUsesRemaining("barracks") == 1 &&
                         s.Board.BlueprintUsesRemaining("farm") == 1 &&
                         s.Board.BlueprintUsesRemaining("watchtower") == 1 &&
                         s.Match.Hand.Count == 5;
            report.Expect(ids && reset,
                "[B625] 同一遭遇进入下一轮：棋盘建筑（位置/实例身份/类型/星级）全部保留；行动与蓝图次数各恢复 1，CP 回到 3",
                $"ids={ids} index={s.Match.PlanningIndex} cp={s.Match.Cp} actions={s.Board.ActionsLeftAt(A2)} uses={UsesSig(s.Board)}");
        }

        private static void B626_NewEncounterClearsBoardKeepsExpedition(CheckReport report, Ctx ctx)
        {
            RunState run = NewRun(ctx, 2026121990);
            bool granted = run.Blueprints.Grant("archery_range");
            bool equipped = run.Blueprints.Equip(3, "archery_range");
            // 遭遇 1：真实远征牌组与蓝图装配进入；搭两座建筑（兵营 A2 + 靶场 A3，首轮各 0 费）。
            CampaignSession s1 = NewCampaign(ctx, 2026121990, run.Blueprints, run.BattleDeck());
            BlueprintResult b1 = s1.ExecuteBlueprintAt("barracks", A2);
            BlueprintResult b2 = s1.ExecuteBlueprintAt("archery_range", A3);
            bool enc1Built = granted && equipped && b1.Ok && b2.Ok && s1.Board.Buildings.Count == 2 &&
                             s1.Board.BuildingAt(A3)?.DefId == "archery_range";
            // 遭遇 2（同一 RunState 的新 CampaignSession）：棋盘清空；拥有/装配/费用账本保留。
            CampaignSession s2 = NewCampaign(ctx, 2026121991, run.Blueprints, run.BattleDeck());
            List<BlueprintSlotInfo> slots = s2.BlueprintSlots();
            bool cleared = s2.Board.Buildings.Count == 0 && s2.Board.EmptyTiles().Count == Grid9Topology.CellCount &&
                           s2.Match.PlanningIndex == 1 && s2.Match.Cp == 3 && s2.Match.Hand.Count == 5;
            bool kept = run.Blueprints.Owned.Count == 4 && run.Blueprints.IsOwned("archery_range") &&
                        run.Blueprints.Slots.Count == 5 && run.Blueprints.Slots[3] == "archery_range" &&
                        slots.Count == 5 && slots[3].BlueprintId == "archery_range" && slots[3].Owned &&
                        slots[3].Equipped && slots[3].UsesRemaining == 1 && slots[3].CanUse &&
                        slots[3].BaseCostCp == 1 && slots[3].CostCp == 0 &&
                        s2.Board.BlueprintUsesRemaining("archery_range") == 1 &&
                        s2.Board.BlueprintUsesRemaining("barracks") == 1;
            // 全新远征回到初始资产（不继承上一局）。
            RunState fresh = NewRun(ctx, 2026121992);
            bool freshInit = fresh.Blueprints.Owned.Count == 3 && !fresh.Blueprints.IsOwned("archery_range") &&
                             fresh.Blueprints.Slots[3] == "" && fresh.Blueprints.Slots[4] == "";
            report.Expect(enc1Built && cleared && kept && freshInit,
                "[B626] 新遭遇清空棋盘（0 建筑 / 9 空位 / 新起手），但保留远征拥有（4 张）、装配（第 4 槽靶场）与费用/次数账本；全新远征回到初始 3 张",
                $"enc1={enc1Built} cleared={cleared} kept={kept} fresh={freshInit} slots=[{string.Join(",", run.Blueprints.Slots)}]");
        }

        // =================================================================
        // B627：蓝图不进普通手牌 / 抽牌堆 / 弃牌堆 / 废牌堆
        // =================================================================
        private static void B627_BlueprintDoesNotTouchCardPiles(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewCampaign(ctx, 2026121993);
            string pilesBefore = PilesSig(s.Match);
            int deckEvents = s.Match.DeckEvents.Count;
            BlueprintResult r1 = s.ExecuteBlueprintAt("barracks", A2);
            BlueprintResult r2 = s.ExecuteBlueprintAt("farm", A1);
            BlueprintResult r3 = s.ExecuteBlueprintAt("watchtower", A4);
            string pilesAfter = PilesSig(s.Match);
            int deckEventsAfter = s.Match.DeckEvents.Count;
            // 再跨一轮直接升星：同样不动任何普通牌堆。
            s.EndPlanning(); s.BeginPlanning();
            string pilesRound2 = PilesSig(s.Match);
            BlueprintResult up = s.ExecuteBlueprintAt("barracks", A2);
            string pilesAfterUp = PilesSig(s.Match);
            bool ok = r1.Ok && r2.Ok && r3.Ok && up.Ok &&
                      pilesBefore == pilesAfter && pilesAfter == pilesRound2 && pilesRound2 == pilesAfterUp &&
                      deckEvents == deckEventsAfter && s.Match.Hand.Count == 5 &&
                      s.Match.DrawPile.Count == 0 && s.Match.Discard.Count == 0 &&
                      s.Match.Exhaust.Count == 0 && s.Match.PowerZone.Count == 0;
            report.Expect(ok,
                "[B627] 蓝图新建（×3）与直接升星都不进入手牌 / 抽牌堆 / 弃牌堆 / 废牌堆 / 能力区：普通牌堆与序列号完全不变",
                $"same={pilesBefore == pilesAfter && pilesRound2 == pilesAfterUp} hand={s.Match.Hand.Count} draw={s.Match.DrawPile.Count} disc={s.Match.Discard.Count}");
        }

        // =================================================================
        // B628：普通建造牌不进正式奖励 / 商店候选
        // =================================================================
        private static void B628_BuildCardsOutOfRewardAndShop(CheckReport report, Ctx ctx)
        {
            CardPoolCensus census = CardPool.Census(ctx.Cfg);
            RunState run = NewRun(ctx, 2026121994);
            List<CardDef> pool = run.RewardPool();
            var buildIds = new HashSet<string>(
                ctx.Cfg.Cards.Values.Where(c => c != null && c.Kind == CardKind.Build).Select(c => c.Id),
                StringComparer.Ordinal);
            var invalidKind = new CardDef
            {
                Id = "test_invalid_kind", CardType = "invalid_kind", Kind = (CardKind)(-1), Count = 0,
            };
            bool invalidRejected = !CardPool.IsFormalRewardEligible(invalidKind) &&
                                   CardPool.CategoryOf(invalidKind) == CardPool.CategoryInvalid;
            bool poolClean = pool.Count > 0 && pool.All(c => !buildIds.Contains(c.Id)) &&
                             pool.All(CardPool.IsFormalRewardEligible) &&
                             pool.All(c => !c.StatusCard && !c.Curse && !c.Unplayable && c.Count == 0) &&
                             invalidRejected;
            bool censusOk = census.JsonCardsTotal == 28 && census.InitialDeckInstances == 5 &&
                            census.InitialDeckDistinct == 3 && census.RewardCandidateCount == 15 &&
                            census.ShopCandidateCount == 15 && census.BuildCardCount == 7 &&
                            census.BuildCardsFormallyObtainable == 0 && census.StatusCardCount == 1 &&
                            census.CurseCardCount == 2 && census.OtherSpecialCount == 0 &&
                            census.Problems.Count == 0 &&
                            buildIds.SetEquals(census.BuildCardIds) &&
                            SameNames(pool.Select(c => c.Id), census.RewardIds);
            report.Expect(poolClean && censusOk,
                "[B628] 普通建造牌（7 张 card_type=build）退出正式奖励与商店候选：RewardPool 15 张全是合法牌、正式可流入建造牌=0；盘点与真实数据一致",
                $"pool={pool.Count} build={buildIds.Count} obtainable={census.BuildCardsFormallyObtainable} reward={census.RewardCandidateCount} problems={census.Problems.Count}");
        }

        // =================================================================
        // B629：随机获得 / 事件 / 转化 / 额外战斗稀有牌都不回流普通建造牌
        // =================================================================
        private static void B629_NoBuildCardBackflowThroughChannels(CheckReport report, Ctx ctx)
        {
            var pieces = new List<string>();
            bool allOk = true;

            // ① 事件随机卡（event_caravan 护送：uncommon_or_rare）——真实事件节点 → 选项 → 结果必须来自正式池。
            bool randomCardOk = false;
            string randomDetail = "no-seed";
            int caravanSeed = FindSeedWithEvent(ctx, ctx.Events, "event_caravan");
            if (caravanSeed >= 0)
            {
                RunState r = NewRun(ctx, caravanSeed);
                if (EnterEvent(r, "event_caravan") != null)
                {
                    RunActionResult res = r.ChooseEventOption(1);
                    string cid = res.Ok ? r.Event.ResultCardId : "";
                    bool fromPool = res.Ok && !string.IsNullOrEmpty(cid) && AllInPool(ctx, r, new[] { cid }, out _);
                    randomCardOk = fromPool && !CardPool.IsRetiredBuildCard(r.CardDefFor(cid));
                    randomDetail = $"seed={caravanSeed} res={res.Ok}:{res.Reason} card={cid}";
                }
            }
            allOk &= randomCardOk; pieces.Add($"randomCard={randomCardOk}");

            // ② 事件策略卡（event_scout 食物：card_mode=strategy）——策略渠道仍可用，且不会混入建造牌。
            bool strategyCardOk = false;
            string stratDetail = "no-seed";
            int scoutSeed = FindSeedWithEvent(ctx, ctx.Events, "event_scout");
            if (scoutSeed >= 0)
            {
                RunState r = NewRun(ctx, scoutSeed);
                if (EnterEvent(r, "event_scout") != null)
                {
                    RunActionResult res = r.ChooseEventOption(1);
                    string cid = res.Ok ? r.Event.ResultCardId : "";
                    CardDef def = cid != "" ? r.CardDefFor(cid) : null;
                    strategyCardOk = res.Ok && def != null && def.Kind == CardKind.Strategy &&
                                     !CardPool.IsRetiredBuildCard(def) && AllInPool(ctx, r, new[] { cid }, out _);
                    stratDetail = $"seed={scoutSeed} res={res.Ok}:{res.Reason} card={cid}";
                }
            }
            allOk &= strategyCardOk; pieces.Add($"strategyCard={strategyCardOk}");

            // ③ 转化（event_deserter_campfire 整备：transform_card ×2）——被转化的牌必须来自正式奖励池。
            bool transformOk = false;
            string transDetail = "no-seed";
            int deserterSeed = FindSeedWithEvent(ctx, ctx.Events, "event_deserter_campfire");
            if (deserterSeed >= 0)
            {
                RunState r = NewRun(ctx, deserterSeed);
                if (EnterEvent(r, "event_deserter_campfire") != null)
                {
                    int deckBefore = r.Deck.Count;
                    RunActionResult res = r.ChooseEventOption(0, new List<int> { 0, 1 });
                    if (!res.Ok)
                    {
                        transDetail = $"seed={deserterSeed} res={res.Reason}";
                    }
                    else
                    {
                        string c0 = r.Deck[0].CardId;
                        string c1 = r.Deck[1].CardId;
                        bool ok0 = !CardPool.IsRetiredBuildCard(r.CardDefFor(c0)) && AllInPool(ctx, r, new[] { c0, c1 }, out _);
                        bool noBuildInDeck = r.Deck.All(c => !buildIds(ctx).Contains(c.CardId));
                        transformOk = ok0 && noBuildInDeck && r.Deck.Count == deckBefore;
                        transDetail = $"seed={deserterSeed} deck=({c0},{c1}) count={r.Deck.Count}";
                    }
                }
            }
            allOk &= transformOk; pieces.Add($"transform={transformOk}");

            // ④ 事件额外战斗稀有牌（event_black_iron_patrol 硬闯：elite + rare_card）——胜后新增牌来自正式池。
            bool rareOk = false;
            string rareDetail = "no-seed";
            int patrolSeed = FindSeedWithEvent(ctx, ctx.Events, "event_black_iron_patrol");
            if (patrolSeed >= 0)
            {
                RunState r = NewRun(ctx, patrolSeed);
                if (EnterEvent(r, "event_black_iron_patrol") != null)
                {
                    int deckBefore = r.Deck.Count;
                    RunActionResult res = r.ChooseEventOption(2);
                    if (res.Ok && r.QueuedBattle != null && r.QueuedBattle.RareCard)
                    {
                        r.LeaveEvent();
                        r.BattleFinished("win", r.Hp);
                        string rareId = r.Deck.Count > deckBefore ? r.Deck[r.Deck.Count - 1].CardId : "";
                        rareOk = rareId != "" && !CardPool.IsRetiredBuildCard(r.CardDefFor(rareId)) &&
                                 AllInPool(ctx, r, new[] { rareId }, out _);
                        rareDetail = $"seed={patrolSeed} rare={rareId} deck={deckBefore}->{r.Deck.Count}";
                    }
                }
            }
            allOk &= rareOk; pieces.Add($"rareCard={rareOk}");

            // ⑤ 显式 add_card 保护：正常招募（recruiter / status_slime）照常入组；把 add_card 指向 build_barracks 时校验拒绝且零副作用。
            bool addGuardOk = false;
            string guardDetail = "no-seed";
            // 正常渠道：黑铁巡逻补给仍可给状态牌 status_slime。
            if (patrolSeed >= 0)
            {
                RunState r = NewRun(ctx, patrolSeed);
                if (EnterEvent(r, "event_black_iron_patrol") != null)
                {
                    int before = r.Deck.Count;
                    RunActionResult res = r.ChooseEventOption(1);
                    addGuardOk = res.Ok && r.Event.ResultCardId == "status_slime" &&
                                 r.Deck.Count == before + 1 && r.Deck.Any(c => c.CardId == "status_slime");
                    guardDetail = $"status={res.Ok}:{res.Reason}:{r.Event.ResultCardId}";
                }
            }
            // 反着验：把某个真实 add_card 事件选项改成发放 build_barracks → 构造 EventCatalog 后走真实事件选项必须被拒。
            IDictionary<string, object> badEvents = TestLayouts.CloneDict(ctx.EventsDict);
            bool patched = false;
            List<object> evs = JVal.List(badEvents, "events");
            if (evs != null)
            {
                foreach (object eo in evs)
                {
                    IDictionary<string, object> ed = JVal.AsDict(eo);
                    if (ed == null || JVal.Str(ed, "id", "") != "event_roadside_recruiter") continue;
                    List<object> opts = JVal.List(ed, "options");
                    if (opts == null) continue;
                    foreach (object oo in opts)
                    {
                        IDictionary<string, object> od = JVal.AsDict(oo);
                        if (od == null || JVal.Str(od, "id", "") != "agree") continue;
                        List<object> ops = JVal.List(od, "ops");
                        if (ops == null || ops.Count == 0) continue;
                        IDictionary<string, object> op0 = JVal.AsDict(ops[0]);
                        if (op0 != null) { op0["card_id"] = "build_barracks"; patched = true; }
                    }
                }
            }
            bool badRejected = false;
            string badDetail = "not-patched";
            if (patched)
            {
                EventCatalog badCatalog = EventCatalog.FromDict(badEvents, new List<string>());
                int seed = FindSeedWithEvent(ctx, badCatalog, "event_roadside_recruiter");
                if (seed >= 0)
                {
                    RunState r = NewRunWithEvents(ctx, badCatalog, seed);
                    if (EnterEvent(r, "event_roadside_recruiter") != null)
                    {
                        EventDef def = badCatalog.Get("event_roadside_recruiter");
                        int agreeIdx = -1;
                        for (int k = 0; k < def.Options.Count; k++)
                            if (def.Options[k].Id == "agree") { agreeIdx = k; break; }
                        int beforeCount = r.Deck.Count;
                        RunActionResult res = agreeIdx >= 0 ? r.ChooseEventOption(agreeIdx) : RunActionResult.Fail("no_opt");
                        bool deckClean = r.Deck.Count == beforeCount &&
                                         r.Deck.All(c => c.CardId != "build_barracks");
                        badRejected = !res.Ok && res.Reason == "card_retired_build" && deckClean && !r.Event.Resolved;
                        badDetail = $"res={res.Ok}:{res.Reason} resolved={r.Event.Resolved} deck={beforeCount}->{r.Deck.Count}";
                    }
                }
            }
            // 也反着验 ApplyEventOps 的兜底保护（静默跳过，不入组）。
            RunState direct = NewRun(ctx, 2026121995);
            int directBefore = direct.Deck.Count;
            RunActionResult directRes = direct.ApplyEventOpForCheck(new EventOpDef { Op = EventOps.AddCard, CardId = "build_barracks" });
            bool directGuard = directRes.Ok && string.IsNullOrEmpty(directRes.CardId) &&
                               direct.Deck.Count == directBefore &&
                               direct.Deck.All(c => c.CardId != "build_barracks");
            bool guardAll = addGuardOk && patched && badRejected && directGuard;
            allOk &= guardAll; pieces.Add($"addCardGuard={guardAll}");
            pieces.Add($"normalAdd={guardDetail}");
            pieces.Add($"badAdd={badDetail}");

            report.Expect(allOk,
                "[B629] 事件随机卡 / 策略卡 / 转化 / 额外战斗稀有牌全部来自正式池，无普通建造牌回流；显式 add_card 指向建造牌被校验拒绝（card_retired_build）且兜底跳过",
                string.Join(" ", pieces) + " " + randomDetail + " " + stratDetail + " " + transDetail + " " + rareDetail);
        }

        private static HashSet<string> buildIds(Ctx ctx)
        {
            return new HashSet<string>(
                ctx.Cfg.Cards.Values.Where(c => c != null && c.Kind == CardKind.Build).Select(c => c.Id),
                StringComparer.Ordinal);
        }

        // =================================================================
        // B630：合法渠道不受损（奖励三选一 / 精英 / 商店 / 状态牌 / 旧定义与测试授予）
        // =================================================================
        private static void B630_LegalChannelsIntact(CheckReport report, Ctx ctx)
        {
            var buildSet = buildIds(ctx);
            var poolIds = new HashSet<string>(CardPool.RewardCandidates(ctx.Cfg.Cards.Values).Select(c => c.Id), StringComparer.Ordinal);

            // ① 普通战斗三选一：真实进入战斗 → 胜利 → PendingReward 三选一，全部来自正式池；选一张真的进牌组。
            RunState run = NewRun(ctx, 2026121996);
            RunNode battle = RunNavigator.NavigateTo(run, n => n.Type == RunConfig.TypeBattle, 70);
            bool rewardOk = false;
            string rewardDetail = "no-battle";
            if (battle != null)
            {
                RunActionResult win = run.BattleFinished("win", 70);
                if (win.Ok && run.PendingReward != null)
                {
                    List<string> choices = run.PendingReward.CardChoices;
                    int deckBefore = run.Deck.Count;
                    bool choicesOk = choices.Count > 0 && choices.All(c => poolIds.Contains(c) && !buildSet.Contains(c));
                    string picked = "";
                    if (choicesOk)
                    {
                        RunActionResult pick = run.ChooseRewardCard(0);
                        picked = pick.CardId;
                        rewardOk = pick.Ok && run.Deck.Count == deckBefore + 1 &&
                                   poolIds.Contains(picked) && !buildSet.Contains(picked);
                    }
                    rewardDetail = $"choices=[{string.Join(",", choices)}] picked={picked}";
                    run.LeaveReward();
                }
            }

            // ② 精英战斗三选一。
            RunState eliteRun = NewRun(ctx, 2026121997);
            RunNode elite = RunNavigator.NavigateTo(eliteRun, n => n.Type == RunConfig.TypeElite, 70);
            bool eliteOk = false;
            string eliteDetail = "no-elite";
            if (elite != null)
            {
                RunActionResult win = eliteRun.BattleFinished("win", 50);
                if (win.Ok && eliteRun.PendingReward != null)
                {
                    List<string> choices = eliteRun.PendingReward.CardChoices;
                    eliteOk = choices.Count > 0 && choices.All(c => poolIds.Contains(c) && !buildSet.Contains(c));
                    eliteDetail = $"choices=[{string.Join(",", choices)}]";
                    eliteRun.LeaveReward();
                }
            }

            // ③ 商店：6 格货架全部来自正式池；买最便宜的一张真的进牌组。
            RunState shopRun = NewRun(ctx, 2026121998);
            RunNode shop = RunNavigator.NavigateTo(shopRun, n => n.Type == RunConfig.TypeShop, 70);
            bool shopOk = false;
            string shopDetail = "no-shop";
            if (shop != null && shopRun.Shop != null)
            {
                List<RunShopCard> cards = shopRun.Shop.Cards;
                bool shelfOk = cards.Count == 6 && cards.All(c => poolIds.Contains(c.CardId) && !buildSet.Contains(c.CardId));
                int deckBefore = shopRun.Deck.Count;
                string bought = "";
                bool buyOk = false;
                for (int i = 0; i < cards.Count; i++)
                {
                    if (cards[i].Sold || cards[i].Price > shopRun.Gold) continue;
                    RunActionResult br = shopRun.BuyShopCard(i);
                    bought = br.CardId;
                    buyOk = br.Ok && shopRun.Deck.Count == deckBefore + 1 &&
                            poolIds.Contains(bought) && !buildSet.Contains(bought);
                    break;
                }
                shopOk = shelfOk && buyOk;
                shopDetail = $"shelf={cards.Count} bought={bought}";
            }

            // ④ 状态牌 / 诅咒牌：显式来源仍可用（状态牌 exists 且可经事件获得；诅咒牌标记仍在数据里）。
            bool statusExists = ctx.Cfg.Cards.TryGetValue("status_slime", out CardDef slime) &&
                                slime != null && slime.StatusCard && !slime.Curse;
            bool cursesOk = ctx.Cfg.Cards.Values.Count(c => c != null && c.Curse) == 2 &&
                            ctx.Cfg.Cards.Values.Where(c => c != null && c.Curse).All(c => c.StatusCard && c.Unplayable) &&
                            !ctx.Cfg.Cards.Values.Any(c => c != null && c.Curse && poolIds.Contains(c.Id));

            // ⑤ 旧普通建造牌：定义仍可读（7 张），显式测试授予仍能入手指并打出（仅测试路径，不代表正式获取）。
            bool buildDefsOk = buildSet.Count == 7 &&
                               buildSet.All(id => ctx.Cfg.Cards.TryGetValue(id, out CardDef d) && d != null && d.Kind == CardKind.Build);
            BoardSession b = NewBoard(ctx, 2026121999);
            CardInstance oldBuild = b.Match.NewInstance("build_farm", 1, false, false);
            b.Match.AddToHand(oldBuild);
            PlayResult oldPlay = b.PlayAt(oldBuild.Token, A1);
            bool oldGrantOk = oldPlay.Ok && b.BuildingAt(A1)?.DefId == "farm" &&
                              b.BuildingAt(A1)?.Source == "build" && b.Match.Cp == 2;

            report.Expect(rewardOk && eliteOk && shopOk && statusExists && cursesOk && buildDefsOk && oldGrantOk,
                "[B630] 合法渠道不受损：普通/精英三选一与商店 6 格全来自正式池且可购买；状态/诅咒牌与首次征募保留；7 张旧建造牌定义仍可读且显式测试授予可打出",
                $"reward={rewardOk}({rewardDetail}) elite={eliteOk}({eliteDetail}) shop={shopOk}({shopDetail}) status={statusExists} curses={cursesOk} buildDefs={buildDefsOk} oldGrant={oldGrantOk}");
        }

        // =================================================================
        // B631：06A 回归（初始牌组 / 跨轮手牌保留 / 弃牌与废牌堆 / 抽牌洗回）
        // =================================================================
        private static void B631_06ARegression(CheckReport report, Ctx ctx)
        {
            // ① 初始 5 张 + 跨轮保留未用普通牌：打 1 张训练（需要先建兵营）→ 下一轮手牌 = 4 张保留 + 1 张从弃牌堆抽回。
            CampaignSession s = NewCampaign(ctx, 2026122000);
            bool opening = s.Match.PlanningIndex == 1 && s.Match.Hand.Count == 5 &&
                           CountDef(s.Match.Hand, "attack_infantry") == 3 &&
                           CountDef(s.Match.Hand, "defense_watchtower") == 1 &&
                           CountDef(s.Match.Hand, "general_war_cry") == 1 &&
                           s.Match.DrawPile.Count == 0 && s.Match.Discard.Count == 0 && s.Match.Exhaust.Count == 0 &&
                           s.Match.HandSources.Count == 5 && s.Match.HandSources.All(x => x == "draw");
            BlueprintResult build = s.ExecuteBlueprintAt("barracks", A2);
            CardInstance train = FindDef(s.Match.Hand, "attack_infantry");
            PlayResult play = train != null && build.Ok ? s.PlayCardAt(train.Token, A2) : null;
            bool playedOk = play != null && play.Ok && s.Match.Hand.Count == 4 &&
                            s.Match.Discard.Count == 1 && s.Match.Cp == 2;
            s.EndPlanning();
            s.BeginPlanning();
            int round2Hand = s.Match.Hand.Count;
            bool retain = playedOk && s.Match.PlanningIndex == 2 && round2Hand == 5 &&
                          CountDef(s.Match.Hand, "attack_infantry") == 3 &&
                          CountDef(s.Match.Hand, "defense_watchtower") == 1 &&
                          CountDef(s.Match.Hand, "general_war_cry") == 1 &&
                          s.Match.Discard.Count == 0 && s.Match.DrawPile.Count == 0 && s.Match.Cp == 3;

            // ② 耗牌进废牌堆：战吼（exhaust）打出后不回到下一轮手牌。
            CampaignSession e = NewCampaign(ctx, 2026122001);
            CardInstance cry = FindDef(e.Match.Hand, "general_war_cry");
            PlayResult cryPlay = cry != null ? e.PlayCardAt(cry.Token, 0) : null;
            e.EndPlanning();
            e.BeginPlanning();
            bool exhaustOk = cryPlay != null && cryPlay.Ok && e.Match.Exhaust.Count == 1 &&
                             CountDef(e.Match.Hand, "general_war_cry") == 0 &&
                             e.Match.Hand.Count == 4;   // 3 训练 + 1 防守，战吼废除

            // ③ 抽牌与洗回：10 张测试牌组 = 8 训练 + 1 防守 + 1 战吼（起手 5 张必含 ≥3 张训练，洗牌顺序无关）。
            //    每轮打 1 张训练（普通牌 → 弃牌堆），验证按轮抽 3、保留手牌、抽牌堆不足时把弃牌堆洗回，总牌数守恒。
            var specs = new List<DeckCardSpec>();
            for (int i = 0; i < 8; i++) specs.Add(new DeckCardSpec { CardId = "attack_infantry" });
            specs.Add(new DeckCardSpec { CardId = "defense_watchtower" });
            specs.Add(new DeckCardSpec { CardId = "general_war_cry" });
            CampaignSession big = NewCampaign(ctx, 2026122002, null, specs);
            int totalBefore = TotalCards(big.Match);
            bool bigOpen = totalBefore == 10 && big.Match.Hand.Count == 5 && big.Match.DrawPile.Count == 5;
            big.ExecuteBlueprintAt("barracks", A2);
            big.ExecuteBlueprintAt("watchtower", A4);
            CardInstance t1 = FindDef(big.Match.Hand, "attack_infantry");
            PlayResult p1 = t1 != null ? big.PlayCardAt(t1.Token, A2) : null;
            bool r1 = p1 != null && p1.Ok && p1.Produced == 4 &&
                      big.Match.Hand.Count == 4 && big.Match.Discard.Count == 1 &&
                      big.Match.DrawPile.Count == 5 && big.Match.Cp == 2;
            big.EndPlanning();
            big.BeginPlanning();
            // 第 2 轮：保留 4 张 + 轮抽 3 张（抽牌堆 5→2），弃牌堆仍是那 1 张打出的训练。
            bool r2Hand = big.Match.PlanningIndex == 2 && big.Match.Hand.Count == 7 &&
                          big.Match.DrawPile.Count == 2 && big.Match.Discard.Count == 1 &&
                          big.Match.Cp == 3 && CountDef(big.Match.Hand, "attack_infantry") >= 2 &&
                          TotalCards(big.Match) == 10;
            CardInstance t2 = FindDef(big.Match.Hand, "attack_infantry");
            PlayResult p2 = t2 != null ? big.PlayCardAt(t2.Token, A2) : null;
            bool r2Play = p2 != null && p2.Ok && big.Match.Hand.Count == 6 &&
                          big.Match.Discard.Count == 2 && big.Board.ActionsLeftAt(A2) == 0;
            big.EndPlanning();
            big.BeginPlanning();
            // 第 3 轮：保留 6 张 + 轮抽 3 = 9（先抽光剩余 2 张，再把弃牌堆 2 张洗回抽 1 张）→ 洗回发生、牌数守恒。
            bool reshuffleOk = big.Match.PlanningIndex == 3 && big.Match.Hand.Count == 9 &&
                               big.Match.DrawPile.Count == 1 && big.Match.Discard.Count == 0 &&
                               big.Match.ReshuffleThisRound >= 1 && TotalCards(big.Match) == 10;
            bool drawOk = bigOpen && r1 && r2Hand && r2Play && reshuffleOk;

            report.Expect(opening && playedOk && retain && exhaustOk && drawOk,
                "[B631] 06A 回归：初始 5 张（3 训练/1 防守/1 战吼）/ 未用普通牌跨轮保留并抽回弃牌 / 废除牌进废牌堆不回手 / 按轮抽 3、抽牌堆不足时洗回弃牌堆，牌数守恒",
                $"open={opening} play={playedOk} retain={retain}({round2Hand}) exhaust={exhaustOk} bigOpen={bigOpen} r1={r1} r2Hand={r2Hand} r2Play={r2Play} reshuffle={reshuffleOk} total={totalBefore}->{TotalCards(big.Match)}");
        }

        private static int TotalCards(PlanningMatch m)
        {
            return m.DrawPile.Count + m.Hand.Count + m.Discard.Count + m.Exhaust.Count + m.PowerZone.Count;
        }
    }
}
