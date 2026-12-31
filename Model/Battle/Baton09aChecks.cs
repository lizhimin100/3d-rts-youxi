using System;
using System.Collections.Generic;
using System.Linq;

namespace WarIsland.Model
{
    /// <summary>
    /// BATON_09A 专项自检（A1~A10 Model 侧 + R1~R4 逆向保护 + 数据校验反向验错）。
    /// 规则全走真实 Model（BoardSession / TriggerBus / CardPool / RunState / CampaignSession / BattleSim）；
    /// 测试专用策略定义与主动行动只挂在内存副本 / 实例运行时表上，绝不写正式 JSON。
    /// UI 真点真拖与 4×2 图标墙渲染由 Tests/checks/check_all.gd 的运行时探针另行验证。
    /// </summary>
    public static class Baton09aChecks
    {
        private const string BlessingId = "zz_test_tile_blessing";
        private const string UseRecruitId = "zz_test_use_recruit";
        private const string FirstRecruitId = "zz_test_first_recruit";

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
            IDictionary<string, object> eventsDict)
        {
            var report = new CheckReport();
            var notes = new List<string>();
            CombatRules rules = CombatRules.FromDict(combatDict);
            UnitCatalog units = UnitCatalog.FromDict(unitsDict, rules, notes);
            PlanningConfig cfg = PlanningConfig.FromDict(planningDict, units, notes);
            report.Expect(notes.Count == 0, "[09A] 正式 planning 配置装载零告警",
                notes.Count == 0 ? "ok" : string.Join("; ", notes.GetRange(0, Math.Min(3, notes.Count))));

            Safe(report, "A1", () => A1_DeckAndWatchtowerRetirement(report, cfg, planningDict, levelsDict, runConfigDict, scrollsDict, eventsDict, units));
            Safe(report, "A2", () => A2_LumbermillHybridScopes(report, cfg, planningDict, units, shellDict, layoutDict));
            Safe(report, "A3", () => A3_OverlappingLumberMaxTierAndStar(report, planningDict, units, shellDict, layoutDict));
            Safe(report, "A4", () => A4_TileBoundPersistence(report, planningDict, units, shellDict, layoutDict));
            Safe(report, "A5", () => A5_NoCapAndAdditive(report, planningDict, units, shellDict, layoutDict));
            Safe(report, "A6", () => A6_TurnDurationBeginPlanning(report, planningDict, units, rules, levelsDict, shellDict, layoutDict, tuningDict, statusDict));
            Safe(report, "A7", () => A7_UseCountDuration(report, planningDict, units, shellDict, layoutDict));
            Safe(report, "A8", () => A8_FormalRecruitsAndFirstPerRound(report, planningDict, units, shellDict, layoutDict));
            Safe(report, "A9", () => A9_NewScopesUnitChecks(report, cfg, planningDict, units, shellDict, layoutDict));
            Safe(report, "D4", () => D4_ActiveBuildingAndOverlap(report, planningDict, units, shellDict, layoutDict));
            Safe(report, "R1-R4", () => R1_R4_ReverseProtection(report, cfg, units, rules, planningDict, levelsDict, shellDict, layoutDict, tuningDict, statusDict));

            _ = encounterDict;
            return report;
        }

        private static void Safe(CheckReport report, string tag, Action action)
        {
            try { action(); }
            catch (Exception ex)
            {
                string st = (ex.StackTrace ?? "").Split('\n').FirstOrDefault() ?? "";
                report.Fail($"[09A][{tag}] 执行异常：{ex.GetType().Name}: {ex.Message} ({st.Trim()})");
            }
        }

        // =================================================================
        // A1 初始牌组 8 张 + 哨塔营地建造牌退役 + 宝箱三选一 0 哨塔
        // =================================================================
        private static void A1_DeckAndWatchtowerRetirement(
            CheckReport report, PlanningConfig cfg, IDictionary<string, object> planningDict,
            IDictionary<string, object> levelsDict, IDictionary<string, object> runConfigDict,
            IDictionary<string, object> scrollsDict, IDictionary<string, object> eventsDict, UnitCatalog units)
        {
            List<string> deck = cfg.MakeDeck();
            bool deckExact = deck.Count == 8
                && CountId(deck, "build_barracks") == 2
                && CountId(deck, "build_farm") == 1
                && CountId(deck, "build_lumber_mill") == 1
                && CountId(deck, "attack_infantry") == 2
                && CountId(deck, "defense_watchtower") == 1
                && CountId(deck, "general_war_cry") == 1
                && CountId(deck, "build_watchtower") == 0;
            report.Expect(deckExact, "[09A][A1] 初始牌组精确 8 张 = 兵营×2(2CP) + 农场×1 + 伐木场×1 + 训练×2 + 防守×1 + 战吼×1（无哨塔建筑牌）",
                $"size={deck.Count} bar={CountId(deck, "build_barracks")} farm={CountId(deck, "build_farm")} lumber={CountId(deck, "build_lumber_mill")} tower={CountId(deck, "build_watchtower")} train={CountId(deck, "attack_infantry")} def={CountId(deck, "defense_watchtower")} cry={CountId(deck, "general_war_cry")}");

            CardDef lumberCard = cfg.Cards["build_lumber_mill"];
            CardDef wtCard = cfg.Cards["build_watchtower"];
            report.Expect(lumberCard.CostCp == 1 && lumberCard.CampActive && wtCard.CampActive == false && wtCard.Count == 0,
                "[09A][A1] 伐木场建造牌 1CP 现役；哨塔建造牌 camp_active=false 且 count=0（定义仍保留）",
                $"lumberCp={lumberCard.CostCp} wtCamp={wtCard.CampActive} wtCount={wtCard.Count}");

            List<CardDef> activeCamp = CardPool.ActiveCampBuildCards(cfg);
            List<CardDef> chestPool = CardPool.BuildCardCandidates(cfg);
            bool poolClean = activeCamp.All(c => c.Id != "build_watchtower") && activeCamp.Count == 6
                && chestPool.All(c => c.Id != "build_watchtower") && chestPool.Count == 6
                && chestPool.Any(c => c.Id == "build_lumber_mill");
            report.Expect(poolClean, "[09A][A1] 现役营地建筑牌与宝箱三选一候选池均不含哨塔建造牌（各 6 张，含伐木场）",
                $"activeCamp={activeCamp.Count} chestPool={chestPool.Count}");

            var rnotes = new List<string>();
            RunConfig runCfg = RunConfig.FromDict(runConfigDict, rnotes);
            LevelSet levels = LevelSet.FromDict(levelsDict, units, rnotes);
            ScrollCatalog scrolls = ScrollCatalog.FromDict(scrollsDict, rnotes);
            EventCatalog events = EventCatalog.FromDict(eventsDict, rnotes);
            int chestRolls = 0;
            bool runChestClean = true;
            bool runDeckClean = true;
            for (int k = 0; k < 40; k++)
            {
                RunState run = RunState.Create(runCfg, cfg, levels, scrolls, events, 909100 + k * 37);
                foreach (RunCard rc in run.Deck)
                    if (rc.CardId == "build_watchtower") runDeckClean = false;
                RunNode chestNode = null;
                foreach (RunNode n in run.Nodes) if (n != null && n.Type == RunConfig.TypeChest) { chestNode = n; break; }
                if (chestNode == null) { runChestClean = false; continue; }
                List<int> path = RunNavigator.FindPath(run, n => n.Id == chestNode.Id);
                if (path.Count == 0) { runChestClean = false; continue; }
                for (int i = 0; i < path.Count - 1; i++)
                {
                    RunNode mid = run.NodeById(path[i]);
                    if (mid != null) RunNavigator.ResolveIntermediate(run, mid, 70);
                }
                RunEnterResult enter = run.EnterNode(chestNode.Id);
                if (!enter.Ok || run.Chest == null || run.Chest.CardChoices.Count != runCfg.BuildingCardChoices)
                {
                    runChestClean = false;
                    continue;
                }
                chestRolls++;
                foreach (string cid in run.Chest.CardChoices)
                    if (cid == "build_watchtower") runChestClean = false;
            }
            report.Expect(runDeckClean && runChestClean && chestRolls == 40,
                "[09A][A1] 真实 RunState 持久初始牌组无哨塔建造牌，40 场真实宝箱三选一共 120 个候选 0 次出现哨塔建造牌",
                $"chestRuns={chestRolls}/40 deckClean={runDeckClean} chestClean={runChestClean}");
            _ = planningDict;
        }

        // =================================================================
        // A2 伐木场【伐木】覆盖自身 + 左右紧邻；非产能建筑可执行工事；空格显示但拒直接出牌
        // =================================================================
        private static void A2_LumbermillHybridScopes(
            CheckReport report, PlanningConfig cfg, IDictionary<string, object> planningDict,
            UnitCatalog units, IDictionary<string, object> shellDict, IDictionary<string, object> layoutDict)
        {
            PlanningConfig c1 = PlanningConfig.FromDict(TestLayouts.WithStart(planningDict, new[]
            {
                new[] { "farm", "0", "1" },
                new[] { "lumber_mill", "1", "1" },
                new[] { "blacksmith", "2", "1" },
            }), units, new List<string>());
            BoardSession b1 = BoardSession.Create(c1, units, shellDict, layoutDict, 91001, new List<string>());
            b1.BeginPlanning();
            b1.SetBuildingStarForCheck(7, 2); // B1 农场 2★
            int b2 = 8, b3 = 9, b4 = 10;
            TileStrategyDef lf = c1.TileStrategyTable["lumber_fortify"];
            report.Expect(lf.TargetScope == StrategyScopes.SelfAndSameRowBothAdjacent &&
                          string.IsNullOrEmpty(lf.TargetCapability) && lf.Label == "伐木",
                "[09A][A2][D1] lumber_fortify 标签=伐木、作用域=self_and_same_row_both_adjacent、无 producer 能力限制",
                $"{lf.Label}/{lf.TargetScope}/cap='{lf.TargetCapability}'");

            List<int> targets = TriggerBus.ResolveTargets(c1, b1.Arena, new List<BoardBuilding>(b1.Buildings), b2, lf, 0);
            bool targetSet = targets.Count == 3 && targets.Contains(7) && targets.Contains(b2) && targets.Contains(b3) && !targets.Contains(b4);

            CardInstance fCard = Give(b1, "defense_watchtower");
            TargetCheck farmChk = b1.CheckTarget(fCard.Token, 7);
            ProductionPreview farmPv = b1.PreviewProduction(fCard.Token, 7);
            PlayResult farmPlay = b1.PlayAt(fCard.Token, 7);
            bool farmOk = farmChk.Ok && farmPv.Valid && farmPlay.Ok && farmPlay.Towers == 1 &&
                          b1.TowerSquads.Count == 1 && b1.TowerSquads[0].Star == 2 &&
                          b1.ActionsLeftAt(7) == 0 && b1.ActionsLeftAt(b2) == 1;

            PlanningConfig c2 = PlanningConfig.FromDict(TestLayouts.WithStart(planningDict, new[]
            {
                new[] { "lumber_mill", "0", "0" },
                new[] { "blacksmith", "1", "0" },
            }), units, new List<string>());
            BoardSession b2s = BoardSession.Create(c2, units, shellDict, layoutDict, 91002, new List<string>());
            b2s.BeginPlanning();
            b2s.SetBuildingStarForCheck(2, 1);
            b2s.SetBuildingStarForCheck(3, 2);
            CardInstance smithCard = Give(b2s, "defense_watchtower");
            PlayResult smithPlay = b2s.PlayAt(smithCard.Token, 3);
            bool smithOk = smithPlay.Ok && smithPlay.Towers == 1 && b2s.TowerSquads[0].Star == 2;

            BoardSession bEmpty = BoardSession.Create(PlanningConfig.FromDict(TestLayouts.WithStart(planningDict, new[]
            {
                new[] { "lumber_mill", "1", "0" },  // A2 伐木 2★
                new[] { "town_hall", "2", "0" },    // A3 城镇大厅 3★
            }), units, new List<string>()), units, shellDict, layoutDict, 91003, new List<string>());
            bEmpty.BeginPlanning();
            int a1 = 2, a2 = 3, a3 = 4;
            bEmpty.SetBuildingStarForCheck(a2, 2);
            bEmpty.SetBuildingStarForCheck(a3, 3);
            CellBuff emptyBuff = bEmpty.BuffAt(a1);
            List<TileStrategyView> emptyViews = bEmpty.TileStrategyViews(a1);
            bool emptyIndicator = emptyBuff.HasGrantedCapability(TileStrategies.Fortify) &&
                                  emptyViews.Any(v => v.StrategyId == "fortify" && v.Count == 2);
            CardInstance emptyCard = Give(bEmpty, "defense_watchtower");
            int cpBeforeEmpty = bEmpty.Match.Cp;
            int handBeforeEmpty = bEmpty.Match.Hand.Count;
            TargetCheck emptyChk = bEmpty.CheckTarget(emptyCard.Token, a1);
            PlayResult emptyPlay = bEmpty.PlayAt(emptyCard.Token, a1);
            bool emptyRejectClean = !emptyChk.Ok && emptyChk.Reason == TargetReasons.NotStrategyTile &&
                                    !emptyPlay.Ok && bEmpty.Match.Cp == cpBeforeEmpty &&
                                    bEmpty.Match.Hand.Count == handBeforeEmpty &&
                                    bEmpty.TowerSquads.Count == 0;

            CardInstance hallCard = Give(bEmpty, "defense_watchtower");
            PlayResult hallPlay = bEmpty.PlayAt(hallCard.Token, a3);
            bool hallOk = hallPlay.Ok && hallPlay.Towers == 2 &&
                          bEmpty.TowerSquads.Any(s => s.Units == 2 && s.Star == 3 && s.SourceTile == a3);

            CardInstance selfCard = Give(bEmpty, "defense_watchtower");
            PlayResult selfPlay = bEmpty.PlayAt(selfCard.Token, a2);
            bool selfOk = selfPlay.Ok && selfPlay.Towers == 2 &&
                          bEmpty.TowerSquads.Any(s => s.Units == 2 && s.Star == 2 && s.SourceTile == a2) &&
                          bEmpty.ActionsLeftAt(a2) == 0;

            List<TileStrategyView> lumberViews = bEmpty.TileStrategyViews(a2);
            int lfCount = lumberViews.Count(v => v.StrategyId == "lumber_fortify");
            int fCount = lumberViews.Count(v => v.StrategyId == "fortify");
            report.Expect(targetSet && farmOk && smithOk && emptyIndicator && emptyRejectClean && hallOk && selfOk &&
                          lfCount == 1 && fCount == 1,
                "[09A][A2] 【伐木】覆盖自身+左右；农场/铁匠铺/城镇大厅可执行【工事】；空格显示指示但干净拒牌；伐木自执有效且悬停不重复",
                $"targets=[{string.Join(",", targets)}] farm={farmOk} smith={smithOk} emptyInd={emptyIndicator} emptyRej={emptyRejectClean} hall={hallOk} self={selfOk} hover=lf{lfCount}/f{fCount}");
        }

        // =================================================================
        // A3 多伐木覆盖取最高档（1★+3★=3 而非 4）；塔星级=发动建筑星级
        // =================================================================
        private static void A3_OverlappingLumberMaxTierAndStar(
            CheckReport report, IDictionary<string, object> planningDict, UnitCatalog units,
            IDictionary<string, object> shellDict, IDictionary<string, object> layoutDict)
        {
            BoardSession b = BoardSession.Create(PlanningConfig.FromDict(TestLayouts.WithStart(planningDict, new[]
            {
                new[] { "lumber_mill", "0", "0" },
                new[] { "farm", "1", "0" },
                new[] { "lumber_mill", "2", "0" },
            }), units, new List<string>()), units, shellDict, layoutDict, 91010, new List<string>());
            b.BeginPlanning();
            b.SetBuildingStarForCheck(2, 1);
            b.SetBuildingStarForCheck(3, 2);
            b.SetBuildingStarForCheck(4, 3);
            int grantedCount = b.BuffAt(3).GrantedCount(TileStrategies.Fortify);
            int grantRows = b.BuffAt(3).CapabilityGrants.Count(g => g.Capability == TileStrategies.Fortify);
            CardInstance card = Give(b, "defense_watchtower");
            ProductionPreview pv = b.PreviewProduction(card.Token, 3);
            PlayResult play = b.PlayAt(card.Token, 3);
            int pvTowers = pv.Rows.Sum(r => r.Squad.IsTower ? r.Squad.Units : 0);
            PlannedSquad sq = b.TowerSquads.FirstOrDefault();
            bool ok = grantedCount == 3 && grantRows == 2 && pvTowers == 3 && play.Ok && play.Towers == 3 &&
                      play.Produced == 3 && b.ActionsLeftAt(3) == 0 && b.ActionsLeftAt(2) == 1 && b.ActionsLeftAt(4) == 1 &&
                      sq != null && sq.Star == 2 && sq.UnitId == "watchtower_bolt" &&
                      sq.Origin == ProductionOrigins.GrantedFortify && sq.OriginBuilding == "lumber_mill";
            report.Expect(ok, "[09A][A3] 重叠伐木（1★+3★）覆盖格工事数量取 MAX=3（不求和=4），塔星级=执行农场星级 2★",
                $"granted={grantedCount} rows={grantRows} towers={play.Towers} star={(sq == null ? 0 : sq.Star)} actA2={b.ActionsLeftAt(3)}");
        }

        // =================================================================
        // A4 地块策略不随建筑移动/交换/合并/升星；空格可见；新建筑进驻立即生效
        // =================================================================
        private static void A4_TileBoundPersistence(
            CheckReport report, IDictionary<string, object> planningDict, UnitCatalog units,
            IDictionary<string, object> shellDict, IDictionary<string, object> layoutDict)
        {
            PlanningConfig cfg = PlanningConfig.FromDict(planningDict, units, new List<string>());
            RegisterFixtureStrategies(cfg);
            BoardSession b = BoardSession.Create(cfg, units, shellDict, layoutDict, 91020, new List<string>());
            b.BeginPlanning();
            b.Match.AddCp(60, true);

            int a1 = 2, a2 = 3, a3 = 4, a4 = 5, a5 = 6;
            BuildDirect(b, "barracks", a2);
            TileStrategyInstance i1 = b.AddTileStrategy(a2, BlessingId, 1, 3, 5);
            TileStrategyInstance i2 = b.AddTileStrategy(a2, BlessingId, 1, null, null);
            bool initialApply = SumUnits(b.PreviewCommandRows(a2, TileStrategies.Recruit)) == 4 + 4 &&
                                i1 != null && i2 != null && i1.InstanceId != i2.InstanceId;

            // 移动 A2 → A3：实例留在 A2（现为空格），A3 兵营吃不到
            BuildingOpResult mv = b.ExecuteBuildingOp(a2, a3);
            bool afterMove = mv.Ok && b.BuildingAt(a2) == null && b.BuildingAt(a3)?.DefId == "barracks" &&
                             b.TileStrategiesAt(a2).Count == 2 && b.TileStrategiesAt(a3).Count == 0 &&
                             b.TileStrategyViews(a2).Count(v => v.StrategyId == BlessingId) == 2 &&
                             SumUnits(b.PreviewCommandRows(a3, TileStrategies.Recruit)) == 4;

            // 新建筑进驻空格 A2 → 立即生效
            BuildDirect(b, "barracks", a2);
            bool incoming = b.BuildingAt(a2)?.DefId == "barracks" &&
                            SumUnits(b.PreviewCommandRows(a2, TileStrategies.Recruit)) == 4 + 4;

            // 交换 A2 兵营 ↔ A1 农场：实例钉在 A2 不跟兵营走
            BuildDirect(b, "farm", a1);
            b.RestoreBuildingActions(a1);
            b.RestoreBuildingActions(a2);
            BuildingOpResult sw = b.ExecuteBuildingOp(a2, a1);
            bool afterSwap = sw.Ok && b.BuildingAt(a1)?.DefId == "barracks" && b.BuildingAt(a2)?.DefId == "farm" &&
                             b.TileStrategiesAt(a2).Count == 2 && b.TileStrategiesAt(a1).Count == 0;

            // 升星（含建造牌升星链路 + 直接改档）：实例数量与实例自身轮数/次数原样保留
            b.SetBuildingStarForCheck(a2, 2);
            b.SetBuildingStarForCheck(a1, 2);
            bool afterStar = b.TileStrategiesAt(a2).Count == 2 &&
                             i1.TurnsRemaining == 3 && i1.UsesRemaining == 5 && i2.TurnsRemaining == null;

            // 合并：A4 兵营（1 个实例）+ A5 兵营（源格另放 1 个实例）→ A5 合入 A4；A4 变 2★、A5 变空格；
            // 源格 A5 的实例留在空格 A5（不移入 A4），目标格 A4 仍只有它自己的 1 个实例
            BuildDirect(b, "barracks", a4);
            BuildDirect(b, "barracks", a5);
            b.AddTileStrategy(a4, UseRecruitId, 1, null, 3);
            b.AddTileStrategy(a5, UseRecruitId, 1, null, 7);
            b.RestoreBuildingActions(a4);
            b.RestoreBuildingActions(a5);
            BuildingOpResult mg = b.ExecuteBuildingOp(a5, a4);
            bool afterMerge = mg.Ok && mg.Op == BuildingOpKinds.Merge &&
                              b.BuildingAt(a4)?.Star == 2 && b.BuildingAt(a5) == null &&
                              b.TileStrategiesAt(a4).Count == 1 && b.TileStrategiesAt(a5).Count == 1 &&
                              b.TileStrategiesAt(a2).Count == 2;

            report.Expect(initialApply && afterMove && incoming && afterSwap && afterStar && afterMerge,
                "[09A][A4] 地块策略在建筑移动/交换/合并/升星后均留在原格；空格仍可见；新建筑进驻立即生效",
                $"init={initialApply} move={afterMove} in={incoming} swap={afterSwap} star={afterStar} merge={afterMerge}");
        }

        // =================================================================
        // A5 无上限：9+ 独立实例并存，数值加算，重复实例独立计次
        // =================================================================
        private static void A5_NoCapAndAdditive(
            CheckReport report, IDictionary<string, object> planningDict, UnitCatalog units,
            IDictionary<string, object> shellDict, IDictionary<string, object> layoutDict)
        {
            PlanningConfig cfg = PlanningConfig.FromDict(planningDict, units, new List<string>());
            RegisterFixtureStrategies(cfg);
            BoardSession b = BoardSession.Create(cfg, units, shellDict, layoutDict, 91030, new List<string>());
            b.BeginPlanning();

            int a1 = 2, a2 = 3;
            for (int i = 0; i < 10; i++)
                b.AddTileStrategy(a1, BlessingId, 1, 2 + (i % 3), 2 + (i % 4));
            bool noCapEmpty = b.TileStrategiesAt(a1).Count == 10 &&
                              b.TileStrategyViews(a1).Count == 10 &&
                              b.TileStrategyViews(a1).Select(v => v.InstanceId).Distinct().Count() == 10;

            BuildDirect(b, "barracks", a2);
            for (int i = 0; i < 9; i++) b.AddTileStrategy(a2, BlessingId, 1, null, null);
            int sumUnits = SumUnits(b.PreviewCommandRows(a2, TileStrategies.Recruit));
            bool numericSum = sumUnits == 4 + 9 * 2 && b.TileStrategyViews(a2).Count == 10;

            PlanningConfig cfg2 = PlanningConfig.FromDict(TestLayouts.WithStart(planningDict, new[] { new[] { "barracks", "1", "0" } }), units, new List<string>());
            RegisterFixtureStrategies(cfg2);
            BoardSession b2 = BoardSession.Create(cfg2, units, shellDict, layoutDict, 91031, new List<string>());
            b2.BeginPlanning();
            b2.Match.AddCp(20, true);
            TileStrategyInstance shortUse = b2.AddTileStrategy(a2, UseRecruitId, 1, null, 1);
            TileStrategyInstance longUse = b2.AddTileStrategy(a2, UseRecruitId, 1, null, 3);
            CardInstance c = Give(b2, "attack_infantry");
            PlayResult pr = b2.PlayAt(c.Token, a2);
            TileStrategyInstance still = b2.TileStrategyStore.Find(longUse.InstanceId);
            bool independentUses = pr.Ok && b2.TileStrategyStore.Find(shortUse.InstanceId) == null &&
                                   still != null && still.UsesRemaining == 2 &&
                                   b2.TileStrategiesAt(a2).Count == 1;

            report.Expect(noCapEmpty && numericSum && independentUses,
                "[09A][A5] 地块策略无上限（10 实例独立并存、视图 10 条）；同名加算 4+9×2=22；重复实例剩余次数各自独立",
                $"empty10={noCapEmpty} sum={sumUnits} independent={independentUses}");
        }

        // =================================================================
        // A6 轮数：1 轮 R2 BeginPlanning 失效，2 轮 R3 失效；EndPlanning/战斗执行期仍可见
        // =================================================================
        private static void A6_TurnDurationBeginPlanning(
            CheckReport report, IDictionary<string, object> planningDict, UnitCatalog units, CombatRules rules,
            IDictionary<string, object> levelsDict, IDictionary<string, object> shellDict,
            IDictionary<string, object> layoutDict, IDictionary<string, object> tuningDict, IDictionary<string, object> statusDict)
        {
            PlanningConfig cfg = PlanningConfig.FromDict(planningDict, units, new List<string>());
            RegisterFixtureStrategies(cfg);
            BoardSession b = BoardSession.Create(cfg, units, shellDict, layoutDict, 91040, new List<string>());
            b.BeginPlanning();
            int a2 = 3;
            BuildDirect(b, "barracks", a2);
            TileStrategyInstance t1 = b.AddTileStrategy(a2, BlessingId, 1, 1, null);
            TileStrategyInstance t2 = b.AddTileStrategy(a2, BlessingId, 1, 2, null);
            TileStrategyInstance perm = b.AddTileStrategy(a2, BlessingId, 1, null, null);

            bool r1Planning = b.Match.PlanningIndex == 1 && b.TileStrategiesAt(a2).Count == 3 &&
                              t1.TurnsRemaining == 1 && t2.TurnsRemaining == 2;
            b.EndPlanning();
            bool afterEndR1 = !b.PlanningActive && b.TileStrategiesAt(a2).Count == 3 &&
                              t1.TurnsRemaining == 1 && t2.TurnsRemaining == 2;

            b.BeginPlanning();
            bool r2Start = b.Match.PlanningIndex == 2 &&
                           b.TileStrategyStore.Find(t1.InstanceId) == null &&
                           t2.TurnsRemaining == 1 && b.TileStrategyStore.Find(t2.InstanceId) != null &&
                           perm.TurnsRemaining == null;
            b.EndPlanning();
            bool afterEndR2 = b.TileStrategyStore.Find(t2.InstanceId) != null && t2.TurnsRemaining == 1;

            b.BeginPlanning();
            bool r3Start = b.Match.PlanningIndex == 3 &&
                           b.TileStrategyStore.Find(t2.InstanceId) == null &&
                           b.TileStrategyStore.Find(perm.InstanceId) != null &&
                           perm.TurnsRemaining == null;

            // CampaignSession 真实执行阶段：EndPlanning → BeginRound（executing）→ 格子策略视图仍含该策略；下一轮 BeginPlanning 移除
            LevelSet levels = LevelSet.FromDict(levelsDict, units, new List<string>());
            string lvlId = levels.Levels.Count > 0 ? levels.Levels[0].Id : "";
            IDictionary<string, object> lvlRow = FindLevelRowDict(levelsDict, lvlId);
            BattleArena arena = BattleArena.FromDict(lvlRow, shellDict, layoutDict, null, units, null);
            StatusCatalog statuses = StatusCatalog.FromDict(statusDict, new List<string>());
            BattleTuning tuning = BattleTuning.FromDict(tuningDict);
            var core = new CampaignSession(units, rules, cfg, arena, 91041, false,
                -1.0, -1.0, tuningDict, statuses, null, null, new List<DeckCardSpec>(), -1.0);
            core.BeginPlanning();
            core.Board.AddTileStrategy(a2, UseRecruitId, 1, 1, null);
            core.EndPlanning();
            core.BeginRound();
            bool executingVisible = core.Executing && core.PhaseName == "executing" &&
                                    core.TileDetails(a2).StrategyViews.Any(v => v.StrategyId == UseRecruitId && v.TurnsRemaining == 1);
            core.BeginPlanning();
            bool nextPlanningGone = core.Match.PlanningIndex == 2 &&
                                    !core.TileDetails(a2).StrategyViews.Any(v => v.StrategyId == UseRecruitId);

            report.Expect(r1Planning && afterEndR1 && r2Start && afterEndR2 && r3Start && executingVisible && nextPlanningGone,
                "[09A][A6] 轮数在 BeginPlanning 递减：1 轮 R2 失效、2 轮 R3 失效；EndPlanning 后及真实 executing 战斗阶段仍可见；常驻不过期",
                $"r1={r1Planning} end1={afterEndR1} r2={r2Start} end2={afterEndR2} r3={r3Start} execVis={executingVisible} nextGone={nextPlanningGone}");
        }

        // =================================================================
        // A7 次数：移动/交换/升星/工事/预览均不减征募次数；回响 2 次正式征募减 2 次
        // =================================================================
        private static void A7_UseCountDuration(
            CheckReport report, IDictionary<string, object> planningDict, UnitCatalog units,
            IDictionary<string, object> shellDict, IDictionary<string, object> layoutDict)
        {
            PlanningConfig cfgL = PlanningConfig.FromDict(TestLayouts.WithStart(planningDict, new[]
            {
                new[] { "lumber_mill", "0", "0" },
                new[] { "barracks", "1", "0" },
            }), units, new List<string>());
            RegisterFixtureStrategies(cfgL);
            BoardSession bs = BoardSession.Create(cfgL, units, shellDict, layoutDict, 91061, new List<string>());
            bs.BeginPlanning();
            ClearHand(bs);
            bs.Match.AddCp(50, true);
            int a2 = 3;
            TileStrategyInstance us = bs.AddTileStrategy(a2, UseRecruitId, 1, null, 3);

            // 预览两次不减
            CardInstance pvCard = Give(bs, "attack_infantry");
            bs.PreviewProduction(pvCard.Token, a2);
            bs.PreviewProduction(pvCard.Token, a2);
            bool afterPreview = us.UsesRemaining == 3;

            // 升星（同名建造牌真实升星到 2★）不减
            BuildStarDirect(bs, a2, 2);
            bool afterUpgrade = us.UsesRemaining == 3 && bs.BuildingAt(a2).Star == 2;

            // 工事（A2 被 A1 伐木覆盖）不扣征募次数，FormalFortifiesThisRound=1、FormalRecruitsThisRound=0
            CardInstance defC = Give(bs, "defense_watchtower");
            PlayResult fPlay = bs.PlayAt(defC.Token, a2);
            bool afterFortify = fPlay.Ok && fPlay.Towers == 1 && us.UsesRemaining == 3 &&
                                bs.FormalFortifiesThisRound == 1 && bs.FormalRecruitsThisRound == 0;

            // 交换（把另一块板的农场与兵营交换验证交换动作本身不扣次数）
            PlanningConfig cfgSw = PlanningConfig.FromDict(TestLayouts.WithStart(planningDict, new[]
            {
                new[] { "barracks", "0", "0" },   // A1 兵营
                new[] { "farm", "1", "0" },       // A2 农场
            }), units, new List<string>());
            RegisterFixtureStrategies(cfgSw);
            BoardSession bSw = BoardSession.Create(cfgSw, units, shellDict, layoutDict, 91060, new List<string>());
            bSw.BeginPlanning();
            TileStrategyInstance uSw = bSw.AddTileStrategy(2, UseRecruitId, 1, null, 4); // 实例在 A1 兵营格
            BuildingOpResult swR = bSw.ExecuteBuildingOp(2, 3);   // A1 兵营 ↔ A2 农场交换
            bool afterSwap = swR.Ok && uSw.UsesRemaining == 4 && uSw.Tile == 2 &&
                             bSw.BuildingAt(3)?.DefId == "barracks" && bSw.TileStrategiesAt(2).Count == 1;

            // 移动（A7 前面升星已耗 A2 行动；用交换板的兵营测移动不扣）
            bSw.RestoreBuildingActions(3);
            int a4 = 5; // A4 空格
            BuildingOpResult mvR = bSw.ExecuteBuildingOp(3, a4);
            // 注意：uSw 实例留在 A1（tile=2）不随兵营走；这里只验证移动动作不减少任何实例的 UsesRemaining
            bool afterMove = mvR.Ok && uSw.UsesRemaining == 4 && uSw.Tile == 2 && bSw.TileStrategiesAt(2).Count == 1;

            // 回响 2 次正式征募 → 扣 2 次（3 → 1，实例仍存活剩 1）
            bs.EndPlanning();
            bs.BeginPlanning();
            ClearHand(bs);
            bs.Match.AddCp(40, true);
            CardInstance echo = MakeEcho(bs, "attack_infantry", 1);
            int recBefore = bs.FormalRecruitsThisRound;
            bs.PreviewProduction(echo.Token, a2);
            bool previewNoSpend = us.UsesRemaining == 3;
            PlayResult ePlay = bs.PlayAt(echo.Token, a2);
            bool echoTwoUses = ePlay.Ok && previewNoSpend && us.UsesRemaining == 1 &&
                               bs.TileStrategyStore.Find(us.InstanceId) != null &&
                               bs.FormalRecruitsThisRound == recBefore + 2 &&
                               ePlay.Produced == 2 * (5 + 2); // 2★ 兵营基础 5 + 实例外部追加 2，两遍各 7

            bs.GrantBuildingActions(a2, 1);
            CardInstance normal = Give(bs, "attack_infantry");
            PlayResult lastPlay = bs.PlayAt(normal.Token, a2);
            bool exhaustedRemoved = lastPlay.Ok && bs.TileStrategyStore.Find(us.InstanceId) == null &&
                                    bs.TileStrategiesAt(a2).Count == 0;

            report.Expect(afterPreview && afterUpgrade && afterFortify && afterSwap && afterMove && echoTwoUses && exhaustedRemoved,
                "[09A][A7] 预览/移动/交换/升星/工事均不扣征募 UsesRemaining；回响 2 次正式征募扣 2 次（3→1），再征募 1 次耗尽移除",
                $"pv={afterPreview} up={afterUpgrade} fort={afterFortify} sw={afterSwap} mv={afterMove} echo={echoTwoUses}(tot={ePlay.Produced}) end={exhaustedRemoved}");

            PlanningConfig cfgOne = PlanningConfig.FromDict(TestLayouts.WithStart(planningDict, new[] { new[] { "barracks", "0", "0" } }), units, new List<string>());
            RegisterFixtureStrategies(cfgOne);
            BoardSession bOne = BoardSession.Create(cfgOne, units, shellDict, layoutDict, 91062, new List<string>());
            bOne.BeginPlanning();
            bOne.Match.AddCp(20, true);
            bOne.AddTileStrategy(2, UseRecruitId, 1, null, 1);
            CardInstance e1 = MakeEcho(bOne, "attack_infantry", 1);
            ProductionPreview pv1 = bOne.PreviewProduction(e1.Token, 2);
            int p0Ext = pv1.Rows.Where(r => r.Pass == 0 && r.Squad.Origin == ProductionOrigins.ExternalFarm).Sum(r => r.Squad.Units);
            int p1Ext = pv1.Rows.Where(r => r.Pass == 1 && r.Squad.Origin == ProductionOrigins.ExternalFarm).Sum(r => r.Squad.Units);
            PlayResult play1 = bOne.PlayAt(e1.Token, 2);
            report.Expect(p0Ext == 2 && p1Ext == 0 && play1.Ok && bOne.TileStrategiesAt(2).Count == 0,
                "[09A][A7] UsesRemaining=1 遇到回响：第 1 遍触发追加 +2，第 2 遍不再触发，实例用尽的精确扣次",
                $"p0Ext={p0Ext} p1Ext={p1Ext} left={bOne.TileStrategiesAt(2).Count}");
        }

        // =================================================================
        // A8 FormalRecruitsThisRound：回响第 1 次触发首征被动、第 2 次不触发；
        //    本轮已征募后新建被动建筑不追溯触发，下一轮恢复就绪
        // =================================================================
        private static void A8_FormalRecruitsAndFirstPerRound(
            CheckReport report, IDictionary<string, object> planningDict, UnitCatalog units,
            IDictionary<string, object> shellDict, IDictionary<string, object> layoutDict)
        {
            var rows = new[] { new[] { "farm", "0", "0" }, new[] { "barracks", "1", "0" } };
            PlanningConfig cfg1 = PlanningConfig.FromDict(TestLayouts.WithStart(planningDict, rows), units, new List<string>());
            RegisterFixtureStrategies(cfg1);
            cfg1.Buildings["farm"].Strategies.Clear();
            cfg1.Buildings["farm"].Strategies.Add(FirstRecruitId);
            BoardSession b1 = BoardSession.Create(cfg1, units, shellDict, layoutDict, 91070, new List<string>());
            b1.BeginPlanning();
            ClearHand(b1);
            b1.Match.AddCp(30, true);
            int a2 = 3;

            bool readyBefore = b1.FormalRecruitsThisRound == 0 &&
                               b1.TileStrategyViews(2).Any(v => v.StrategyId == FirstRecruitId && v.FirstPerRound && v.Ready) &&
                               SumUnits(b1.PreviewCommandRows(a2, TileStrategies.Recruit)) == 4 + 3;

            CardInstance echo = MakeEcho(b1, "attack_infantry", 1);
            ProductionPreview pv = b1.PreviewProduction(echo.Token, a2);
            int p0Sum = pv.Rows.Where(r => r.Pass == 0).Sum(r => r.Squad.Units);
            int p1Sum = pv.Rows.Where(r => r.Pass == 1).Sum(r => r.Squad.Units);
            bool previewStillUnspent = b1.FormalRecruitsThisRound == 0;
            PlayResult play = b1.PlayAt(echo.Token, a2);
            int afterRecruits = b1.FormalRecruitsThisRound;
            bool readyAfter = b1.TileStrategyViews(2).Any(v => v.StrategyId == FirstRecruitId && v.FirstPerRound && !v.Ready);

            b1.GrantBuildingActions(a2, 1);
            CardInstance next = Give(b1, "attack_infantry");
            ProductionPreview pvNext = b1.PreviewProduction(next.Token, a2);
            bool noSecondBonus = pvNext.Valid && pvNext.Rows.Sum(r => r.Squad.Units) == 4;

            report.Expect(readyBefore && p0Sum == 7 && p1Sum == 4 && previewStillUnspent && play.Ok &&
                          afterRecruits == 2 && readyAfter && noSecondBonus,
                "[09A][A8] FormalRecruitsThisRound：回响第 1 遍拿首征 +3（7），第 2 遍不拿（4）；正式计数=2，本轮后续不再就绪",
                $"readyBefore={readyBefore} p0={p0Sum} p1={p1Sum} afterN={afterRecruits} readyAfter={readyAfter} next={noSecondBonus}");

            PlanningConfig cfg2 = PlanningConfig.FromDict(TestLayouts.WithStart(planningDict, new[] { new[] { "barracks", "1", "0" } }), units, new List<string>());
            RegisterFixtureStrategies(cfg2);
            cfg2.Buildings["farm"].Strategies.Clear();
            cfg2.Buildings["farm"].Strategies.Add(FirstRecruitId);
            BoardSession b2 = BoardSession.Create(cfg2, units, shellDict, layoutDict, 91071, new List<string>());
            b2.BeginPlanning();
            ClearHand(b2);
            b2.Match.AddCp(40, true);
            CardInstance firstRecruit = Give(b2, "attack_infantry");
            PlayResult prFirst = b2.PlayAt(firstRecruit.Token, a2);
            int farmTile = b2.PlaceBuild(Give(b2, "build_farm").Token, 2); // 本轮已征募后才在 A1 新建首征被动农场
            b2.GrantBuildingActions(a2, 1);
            ProductionPreview pvAfterBuild = b2.PreviewProduction(Give(b2, "attack_infantry").Token, a2);
            bool notRetroactive = prFirst.Ok && b2.FormalRecruitsThisRound == 1 && farmTile == 2 &&
                                  !b2.TileStrategyViews(2).Any(v => v.StrategyId == FirstRecruitId && v.Ready) &&
                                  pvAfterBuild.Valid && pvAfterBuild.Rows.Sum(r => r.Squad.Units) == 4;

            b2.EndPlanning();
            b2.BeginPlanning();
            int r2PreviewUnits = SumUnits(b2.PreviewCommandRows(a2, TileStrategies.Recruit));
            bool recoveredR2 = b2.FormalRecruitsThisRound == 0 && r2PreviewUnits == 4 + 3 &&
                               b2.TileStrategyViews(2).Any(v => v.StrategyId == FirstRecruitId && v.Ready);
            report.Expect(notRetroactive && recoveredR2,
                "[09A][A8] 本轮已正式征募后再新建首征被动建筑：本轮不追溯触发（仍只产 4）；R2 BeginPlanning 后恢复就绪（4+3=7）",
                $"noRetro={notRetroactive} recoveredR2={recoveredR2}(units={r2PreviewUnits})");
        }

        // =================================================================
        // A9 全部新 TriggerBus 作用域单元检查
        // =================================================================
        private static void A9_NewScopesUnitChecks(
            CheckReport report, PlanningConfig cfg, IDictionary<string, object> planningDict,
            UnitCatalog units, IDictionary<string, object> shellDict, IDictionary<string, object> layoutDict)
        {
            BoardSession arenaOwner = BoardSession.Create(cfg, units, shellDict, layoutDict, 91080, new List<string>());
            BoardArena arena = arenaOwner.Arena;
            int A1 = Grid9Topology.TileOf("A1"), A2 = Grid9Topology.TileOf("A2"), A3 = Grid9Topology.TileOf("A3");
            int A4 = Grid9Topology.TileOf("A4"), A5 = Grid9Topology.TileOf("A5");
            int B1 = Grid9Topology.TileOf("B1"), B2 = Grid9Topology.TileOf("B2");

            var list = new List<BoardBuilding>
            {
                new BoardBuilding { Id = 1, Tile = A1, DefId = "barracks", Star = 1 },
                new BoardBuilding { Id = 2, Tile = A2, DefId = "lumber_mill", Star = 1 },
                new BoardBuilding { Id = 4, Tile = A4, DefId = "farm", Star = 1 },
                new BoardBuilding { Id = 5, Tile = A5, DefId = "barracks", Star = 1 },
                new BoardBuilding { Id = 7, Tile = B1, DefId = "barracks", Star = 1 },
            };

            Func<string, string, int, int, List<int>> run = (scope, cap, from, target) =>
                TriggerBus.ResolveTargets(cfg, arena, list, from,
                    new TileStrategyDef { TargetScope = scope, TargetCapability = cap, TriggerMode = "passive" }, target);

            bool Ok1(List<int> got, params int[] want) => got.Count == want.Length && want.All(got.Contains);

            bool selfOk = Ok1(run(StrategyScopes.Self, "", A2, 0), A2) &&
                          Ok1(run(StrategyScopes.SelfOnly, "", A2, 0), A2) &&
                          Ok1(run(StrategyScopes.SameRowAdjacent, "recruit", A2, 0), A1) &&
                          run(StrategyScopes.SameRowAdjacent, "fortify", A2, 0).Count == 0;

            bool bothOk = Ok1(run(StrategyScopes.SameRowBothAdjacent, "", A2, 0), A1, A3) &&
                          Ok1(run(StrategyScopes.SameRowBothAdjacent, "recruit", A2, 0), A1) &&
                          Ok1(run(StrategyScopes.SelfAndSameRowBothAdjacent, "", A2, 0), A1, A2, A3);

            bool endsOk = Ok1(run(StrategyScopes.SameRowLeftmost, "", A2, 0), A1) &&
                          Ok1(run(StrategyScopes.SameRowRightmost, "", A2, 0), A5) &&
                          Ok1(run(StrategyScopes.SameRowLeftmost, "troops", A4, 0), A1) &&
                          Ok1(run(StrategyScopes.SameRowRightmost, "recruit", A1, 0), A5);

            var listNoA1 = list.Where(b => b.Tile != A1).ToList();
            List<int> skipLeft = TriggerBus.ResolveTargets(cfg, arena, listNoA1, A4,
                new TileStrategyDef { TargetScope = StrategyScopes.SameRowLeftmost, TargetCapability = "troops" }, 0);
            bool skipOk = Ok1(skipLeft, A5);

            bool allOk = Ok1(run(StrategyScopes.SameRowAll, "", A2, 0), A1, A3, A4, A5) &&
                         Ok1(run(StrategyScopes.SameRowAll, "recruit", A2, 0), A1, A5) &&
                         !run(StrategyScopes.SameRowAll, "", A2, 0).Contains(A2);

            List<int> crossRaw = run(StrategyScopes.CrossNeighbors, "", A2, 0);
            bool crossOk = Ok1(crossRaw, B1, B2) && !crossRaw.Contains(A1) && !crossRaw.Contains(A3) &&
                           Ok1(run(StrategyScopes.CrossNeighbors, "recruit", A2, 0), B1) &&
                           Ok1(run(StrategyScopes.CrossNeighbors, "", B1, 0), A1, A2) &&
                           Ok1(TriggerBus.ScopeCells(cfg, arena, A2, StrategyScopes.CrossNeighbors), B1, B2);

            bool targetOk = Ok1(run(StrategyScopes.TargetedTile, "", A2, Grid9Topology.TileOf("B4")), Grid9Topology.TileOf("B4")) &&
                            Ok1(run(StrategyScopes.TargetedTile, "", A2, 0), A2) &&
                            run(StrategyScopes.TargetedTile, "", A2, 999).Count == 0;

            List<int> legacySameRow = TriggerBus.ScopeCells(cfg, arena, A2, StrategyScopes.SameRow);
            bool legacyOk = legacySameRow.Count == 5 && legacySameRow.Contains(A2);

            report.Expect(selfOk && bothOk && endsOk && skipOk && allOk && crossOk && targetOk && legacyOk,
                "[09A][A9] 全部新作用域（self_only/both/self+both/leftmost/rightmost/all/cross_neighbors/targeted_tile）ResolveTargets 单测通过；旧 same_row 不变",
                $"self={selfOk} both={bothOk} ends={endsOk} skip={skipOk} all={allOk} cross={crossOk} target={targetOk} legacy={legacyOk}");

            string[] scopesToValidate =
            {
                "self_only", "self_and_same_row_both_adjacent", "same_row_leftmost",
                "same_row_rightmost", "same_row_all", "targeted_tile", "cross_neighbors", "same_row_both_adjacent",
            };
            bool validateOk = true;
            foreach (string sc in scopesToValidate)
            {
                var p = TestLayouts.WithStart(planningDict, Array.Empty<string[]>());
                var tsDict = JVal.Dict(p, "tile_strategies");
                List<object> entries = tsDict != null ? JVal.List(tsDict, "entries") : null;
                if (entries == null) { validateOk = false; break; }
                entries.Add(new Dictionary<string, object>
                {
                    { "id", "zz_validate_" + sc },
                    { "label", "校验测试" },
                    { "trigger_mode", "passive" },
                    { "target_scope", sc },
                    { "trigger_event", "on_recruit" },
                    { "effects", new List<object> { new Dictionary<string, object> { { "op", "external_add" }, { "unit_id", "alliance_footman" }, { "count", 1 } } } },
                });
                PlanningConfig vc = PlanningConfig.FromDict(p, units, new List<string>());
                List<string> errs = vc.Validate(units);
                if (errs.Count != 0)
                {
                    validateOk = false;
                    report.Fail($"[09A][A9] 新作用域 {sc} Validate 失败：{string.Join("; ", errs.Take(2))}");
                }
            }
            report.Expect(validateOk, "[09A][A9] 全部新作用域写入 tile_strategies 后通过 PlanningConfig.Validate（0 错误）");
        }

        // =================================================================
        // D4 主动建筑行动 + D5 重叠目标与 0 行动选择数据
        // =================================================================
        private static void D4_ActiveBuildingAndOverlap(
            CheckReport report, IDictionary<string, object> planningDict, UnitCatalog units,
            IDictionary<string, object> shellDict, IDictionary<string, object> layoutDict)
        {
            PlanningConfig cfg = PlanningConfig.FromDict(planningDict, units, new List<string>());
            RegisterFixtureStrategies(cfg);
            cfg.Buildings["town_hall"].ActiveActions.Add(new BuildingActiveActionDef
            {
                Id = "grant_blessing",
                StrategyId = BlessingId,
                TargetScope = StrategyScopes.TargetedTile,
                GrantStar = 0,
                GrantTurns = 2,
                GrantUses = 0,
            });

            BoardSession b = BoardSession.Create(cfg, units, shellDict, layoutDict, 91090, new List<string>());
            b.BeginPlanning();
            b.Match.AddCp(60, true);
            int b1 = 7, b2 = 8, b3 = 9;
            BuildDirect(b, "town_hall", b1);
            b.SetBuildingStarForCheck(b1, 2);
            BuildDirect(b, "barracks", b2);

            List<int> validTargets = b.GetValidActiveTargets(b1);
            bool targetsOk = validTargets.Count == 9 && validTargets.Contains(b1) && validTargets.Contains(b3);

            int recBefore = b.FormalRecruitsThisRound;
            BuildingActiveResult r = b.ExecuteBuildingActive(b1, b3);
            bool execOk = r.Ok && r.GrantedInstanceId > 0 && b.ActionsLeftAt(b1) == 0 &&
                          b.TileStrategiesAt(b3).Count == 1 && r.StrategyId == BlessingId &&
                          b.FormalRecruitsThisRound == recBefore;
            TileStrategyInstance gi = b.TileStrategyStore.Find(r.GrantedInstanceId);
            bool grantMetaOk = gi != null && gi.Tile == b3 && gi.TurnsRemaining == 2 && gi.Star == 2 &&
                               gi.SourceBuilding == "town_hall";

            BuildingActiveResult r2 = b.ExecuteBuildingActive(b1, b3);
            bool noDouble = !r2.Ok && b.TileStrategiesAt(b3).Count == 1;

            BuildDirect(b, "barracks", b3);
            int producedOnB3 = SumUnits(b.PreviewCommandRows(b3, TileStrategies.Recruit));
            bool grantWorks = producedOnB3 == 4 + 2;

            BuildingSelectionTargets zeroSel = b.GetSelectionTargets(b1);
            bool zeroSelOk = zeroSel.Valid && !zeroSel.HasAction && zeroSel.Moves.Count == 0 &&
                             zeroSel.Swaps.Count == 0 && zeroSel.Merges.Count == 0 &&
                             zeroSel.Active.Count == 0 && zeroSel.Overlap.Count == 0;

            BoardSession bSel = BoardSession.Create(cfg, units, shellDict, layoutDict, 91091, new List<string>());
            bSel.BeginPlanning();
            int a2 = 3, a3 = 4;
            BuildDirect(bSel, "town_hall", a2);
            BuildDirect(bSel, "barracks", a3);
            BuildingSelectionTargets sel = bSel.GetSelectionTargets(a2);
            // fromTile（A2 自身）不是合法 move/swap/merge 目标，故 Overlap = Active ∩ (move∪swap∪merge) = 除自身外全部 8 格
            bool overlapOk = sel.Valid && sel.HasAction && sel.Active.Count == 9 &&
                             sel.Moves.Count > 0 && sel.Swaps.Count == 1 &&
                             sel.Overlap.Count == sel.Moves.Count + sel.Swaps.Count + sel.Merges.Count &&
                             sel.Overlap.Count == 8 && !sel.Overlap.Contains(a2) &&
                             sel.Overlap.Contains(a3) && sel.Overlap.Contains(sel.Moves[0]);

            report.Expect(targetsOk && execOk && grantMetaOk && noDouble && grantWorks && zeroSelOk && overlapOk,
                "[09A][D4/D5] GetValidActiveTargets / ExecuteBuildingActive 链路正确（扣 1 行动、2 轮实例、进驻生效、0 行动拒重）；选择模型区分 0 行动与重叠目标",
                $"targets={targetsOk} exec={execOk} meta={grantMetaOk} no2={noDouble} works={grantWorks} zero={zeroSelOk} overlap={overlapOk}");
        }

        // =================================================================
        // R1~R4 逆向保护
        // =================================================================
        private static void R1_R4_ReverseProtection(
            CheckReport report, PlanningConfig cfg, UnitCatalog units, CombatRules rules,
            IDictionary<string, object> planningDict, IDictionary<string, object> levelsDict,
            IDictionary<string, object> shellDict, IDictionary<string, object> layoutDict,
            IDictionary<string, object> tuningDict, IDictionary<string, object> statusDict)
        {
            TileStrategyDef grain = cfg.TileStrategyTable["grain_supply"];
            TileStrategyDef forge = cfg.TileStrategyTable["blacksmith_forge"];
            bool r1Data = grain.TargetScope == StrategyScopes.SameRowAdjacent && grain.TargetCapability == "recruit" &&
                          forge.TargetScope == StrategyScopes.SameRowAdjacent && forge.TargetCapability == "troops";
            report.Expect(r1Data, "[09A][R1] 农场(可征募)与铁匠铺(可训练士兵)保持 same_row_adjacent 左优先单格");

            var towerUnits = units.All.Where(u => u != null && u.Enabled && (u.IsTower || u.Static)).ToList();
            bool guardOk = towerUnits.Count >= 2 && towerUnits.All(u =>
                UnitCategories.IsGuard(u) && UnitCategories.Of(u) == UnitCategory.Guard &&
                u.BasePopulation <= 1e-9 && u.PopWeight.All(w => Math.Abs(w) < 1e-9));
            report.Expect(guardOk, "[09A][R2] 战场全部防御塔保持「固守单位」身份（基础人口=0、pop_weight 全 0、UnitCategory.Guard）",
                $"towers={towerUnits.Count}");

            // 非兵营立塔（铁匠铺 + 兵营 + 伐木 2★）→ 塔不吃铁匠铺装备、SpawnArmy 100% 生成 2 个真实塔实体、只剩塔不提前结束
            BoardSession b = BoardSession.Create(PlanningConfig.FromDict(TestLayouts.WithStart(planningDict, new[]
            {
                new[] { "blacksmith", "0", "0" },
                new[] { "barracks", "1", "0" },
                new[] { "lumber_mill", "2", "0" },
            }), units, new List<string>()), units, shellDict, layoutDict, 91095, new List<string>());
            b.BeginPlanning();
            b.SetBuildingStarForCheck(4, 2);
            CardInstance def = Give(b, "defense_watchtower");
            PlayResult pr = b.PlayAt(def.Token, 3);
            bool noGearOnTowers = pr.Ok && b.TowerSquads.Count > 0 && b.TowerSquads.All(sq =>
                sq.IsTower && sq.Statuses.All(st => st.StatusId != "strength" && st.StatusId != "dexterity"));

            ArmyPlan plan = b.BuildArmyPlan();
            LevelSet levels = LevelSet.FromDict(levelsDict, units, new List<string>());
            string lvlId = levels.Levels.Count > 0 ? levels.Levels[0].Id : "";
            IDictionary<string, object> lvlRow = FindLevelRowDict(levelsDict, lvlId);
            BattleArena arena = BattleArena.FromDict(lvlRow, shellDict, layoutDict, null, units, null);
            LevelDef level = levels.Get(lvlId) ?? levels.Levels[0];
            BattleTuning tuning = BattleTuning.FromDict(tuningDict);
            StatusCatalog statuses = StatusCatalog.FromDict(statusDict, new List<string>());
            BattleSim sim = new BattleSim(units, rules, arena, cfg, 91096, tuning, statuses);
            sim.SetBaseHp(1000.0, 1000.0);

            // 纯塔对峙（G721 同口径：双方只有塔、0 兵 0 人口）→ 不得提前清场结束
            var enemyTowers = new EnemyWavePlan();
            enemyTowers.Towers.Add(new EnemyTowerSpawn { Unit = "enemy_defense_tower", Count = 1, Star = 1 });
            enemyTowers.TowerCount = 1;
            BattleSession.SpawnArmy(sim, plan, level, tuning, arena);
            BattleSession.SpawnEnemyTowers(sim, enemyTowers, level, tuning, arena);
            sim.BeginFormation(0.0);
            int spawnedTowers = sim.View().Units.Count(u => u.Side == 0 && u.IsTower && u.Alive);
            int guard = 0;
            while (sim.Time < 5.0 && !sim.Finished && guard++ < 1000) sim.Step(0.05);
            bool towersOnlyEarly = !sim.Finished && sim.AliveTowers(0) == 2 && sim.AliveTowers(1) == 1 &&
                                   sim.LivePop(0) == 0 && spawnedTowers == 2;
            report.Expect(noGearOnTowers && towersOnlyEarly,
                "[09A][R2] 塔不吃铁匠铺兵用装备；SpawnArmy 100% 生成 2 真实塔实体、0 人口；双方场上只剩塔（0 人口）时战斗推进至 5s 不提前结束",
                $"noGear={noGearOnTowers} spawned={spawnedTowers} onlyTowersAt5s={towersOnlyEarly}(fin={sim.Finished},t={sim.Time:0.##},a0={sim.AliveTowers(0)},a1={sim.AliveTowers(1)})");

            BoardSession b08 = BoardSession.Create(cfg, units, shellDict, layoutDict, 91097, new List<string>());
            b08.BeginPlanning();
            CardInstance bar = Give(b08, "build_barracks");
            int p1 = b08.PlaceBuild(bar.Token, 3);
            CardInstance bar2 = Give(b08, "build_barracks");
            TargetCheck upChk = b08.CheckTarget(bar2.Token, 3);
            int p2 = b08.PlaceBuild(bar2.Token, 3);
            bool r3Ok = b08.Match.Cp == 5 - 4 && p1 == 3 && p2 == 3 &&
                        upChk.Ok && upChk.BuildOutcome == BuildOutcomes.Upgrade &&
                        b08.Match.Discard.Count(x => x.DefId == "build_barracks") == 2 &&
                        b08.Match.Exhaust.Count == 0 && cfg.CpCap == 5 && cfg.RoundDraw == 5;
            report.Expect(r3Ok, "[09A][R3] 08A 契约保持：5CP、抽 5、建筑牌三态与进弃牌堆不废除");

            bool r4 = cfg.Validate(units).Count == 0;
            report.Expect(r4, "[09A][R4] 正式数据 PlanningConfig.Validate 0 错误（数值/引用自洽）");
        }

        private static IDictionary<string, object> FindLevelRowDict(IDictionary<string, object> levelsDict, string id)
        {
            foreach (object o in JVal.List(levelsDict, "levels") ?? new List<object>())
            {
                var d = JVal.AsDict(o);
                if (d != null && string.Equals(JVal.Str(d, "id", ""), id, StringComparison.Ordinal)) return d;
            }
            return new Dictionary<string, object>();
        }

        private static int CountId(List<string> ids, string id)
        {
            int n = 0;
            foreach (string x in ids) if (string.Equals(x, id, StringComparison.Ordinal)) n++;
            return n;
        }

        private static void ClearHand(BoardSession b)
        {
            while (b.Match.Hand.Count > 0) b.Match.RemoveFromHand(b.Match.Hand[b.Match.Hand.Count - 1]);
        }

        private static CardInstance Give(BoardSession b, string cardId)
        {
            CardInstance inst = b.Match.NewInstance(cardId, 1, false, false);
            b.Match.AddToHand(inst);
            return inst;
        }

        private static CardInstance MakeEcho(BoardSession b, string cardId, int value)
        {
            CardInstance inst = b.Match.NewInstance(cardId, 1, false, false);
            inst.EnchantId = "echo_fixture_" + value.ToString();
            inst.EnchantEffect = EnchantmentEffects.Echo;
            inst.EnchantValue = value;
            b.Match.AddToHand(inst);
            return inst;
        }

        private static void BuildDirect(BoardSession b, string defId, int tile)
        {
            if (b.BuildingAt(tile) != null) return;
            string cardId = b.CardIdForBuilding(defId);
            if (!string.IsNullOrEmpty(cardId))
            {
                b.Match.AddCp(20, true);
                CardInstance c = Give(b, cardId);
                b.PlaceBuild(c.Token, tile);
            }
        }

        private static void BuildStarDirect(BoardSession b, int tile, int targetStar)
        {
            BoardBuilding bb = b.BuildingAt(tile);
            if (bb == null || bb.Star >= targetStar) return;
            string cardId = b.CardIdForBuilding(bb.DefId);
            b.Match.AddCp(20, true);
            CardInstance c = Give(b, cardId);
            b.PlaceBuild(c.Token, tile);
        }

        private static int SumUnits(List<PlannedSquad> rows)
        {
            int n = 0;
            foreach (PlannedSquad r in rows) n += r.Units;
            return n;
        }

        private static void RegisterFixtureStrategies(PlanningConfig cfg)
        {
            cfg.TileStrategyTable[BlessingId] = new TileStrategyDef
            {
                Id = BlessingId,
                Label = "驻守补给",
                TriggerMode = StrategyTriggerModes.Passive,
                TargetScope = StrategyScopes.Self,
                TriggerEvent = TriggerBus.OnRecruit,
                TargetUnits = StrategyUnitFilters.Troops,
                Effects =
                {
                    new StrategyEffect { Op = StrategyOps.ExternalAdd, UnitId = "alliance_footman", StarValues = new[] { 2.0, 2.0, 2.0 } },
                },
            };
            cfg.TileStrategyTable[UseRecruitId] = new TileStrategyDef
            {
                Id = UseRecruitId,
                Label = "征募补给次数",
                TriggerMode = StrategyTriggerModes.Passive,
                TargetScope = StrategyScopes.Self,
                TriggerEvent = TriggerBus.OnRecruit,
                TargetUnits = StrategyUnitFilters.Troops,
                Effects =
                {
                    new StrategyEffect { Op = StrategyOps.ExternalAdd, UnitId = "alliance_footman", StarValues = new[] { 2.0, 2.0, 2.0 } },
                },
            };
            cfg.TileStrategyTable[FirstRecruitId] = new TileStrategyDef
            {
                Id = FirstRecruitId,
                Label = "首战给养",
                TriggerMode = StrategyTriggerModes.Passive,
                TargetScope = StrategyScopes.SameRowBothAdjacent,
                TargetCapability = BuildingCapabilities.Recruit,
                TriggerEvent = TriggerBus.OnRecruit,
                FirstPerRound = true,
                TargetUnits = StrategyUnitFilters.Troops,
                Effects =
                {
                    new StrategyEffect { Op = StrategyOps.ExternalAdd, UnitId = "alliance_footman", StarValues = new[] { 3.0, 3.0, 3.0 } },
                },
            };
        }
    }
}
