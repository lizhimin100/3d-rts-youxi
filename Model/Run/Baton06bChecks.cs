using System;
using System.Collections.Generic;
using System.Linq;

namespace WarIsland.Model
{
    /// <summary>
    /// BATON_06B 长局专项自检（已按 BATON_08 统一卡牌经济迁移）：
    /// 宝箱房 = 金币 + 建筑牌三选一（可重复、可跳过、直接入牌组）；营火 = 休整或免费科研（无工程整备）；
    /// 普通奖励与商店不泄漏 build_*；锻造不再出现在正式流程。
    /// </summary>
    public static class Baton06bChecks
    {
        private const int SeedBase = 83000;

        public static CheckReport Run(
            RunConfig cfg,
            PlanningConfig planning,
            LevelSet levels,
            ScrollCatalog scrolls,
            EventCatalog events,
            TechCatalog techs,
            IDictionary<string, object> runConfigDict,
            IDictionary<string, object> eventsRawDict)
        {
            var report = new CheckReport();
            if (cfg == null || planning == null || levels == null || scrolls == null || events == null)
            {
                report.Fail("BATON_06B：依赖数据缺失");
                return report;
            }
            Safe(report, "C601", () => C601_Config(report, cfg));
            Safe(report, "C602", () => C602_InvalidConfigRejected(report, runConfigDict));
            Safe(report, "C603", () => C603_MapChestLayers(report, cfg, events));
            Safe(report, "C604", () => C604_ChestEntryAndDraft(report, cfg, planning, levels, scrolls, events, techs));
            Safe(report, "C605", () => C605_ChestChooseValidation(report, cfg, planning, levels, scrolls, events, techs));
            Safe(report, "C606", () => C606_ChestSkip(report, cfg, planning, levels, scrolls, events, techs));
            Safe(report, "C607", () => C607_ChestLeaveWithoutPick(report, cfg, planning, levels, scrolls, events, techs));
            Safe(report, "C608", () => C608_ChestDetachedRejected(report, cfg, planning, levels, scrolls, events, techs));
            Safe(report, "C609", () => C609_RewardPoolNoBuildCards(report, cfg, planning, levels, scrolls, events, techs));
            Safe(report, "C610", () => C610_ShopNoBuildCards(report, cfg, planning, levels, scrolls, events, techs));
            Safe(report, "C611", () => C611_CampfireNoPrepApi(report, cfg, planning, levels, scrolls, events, techs));
            Safe(report, "C612", () => C612_ChestChoicesAlwaysBuildPool(report, cfg, planning, levels, scrolls, events, techs));
            Safe(report, "C613", () => C613_ForgeRemovedFromActiveFlows(report, cfg, planning, levels, scrolls, events, techs, eventsRawDict));
            Safe(report, "C614", () => C614_CampfireFreeResearch(report, cfg, planning, levels, scrolls, events, techs));
            Safe(report, "C615", () => C615_CampfireRestThenResearchExclusive(report, cfg, planning, levels, scrolls, events, techs));
            Safe(report, "C616", () => C616_CampfirePrimaryOnly(report, cfg, planning, levels, scrolls, events, techs));
            Safe(report, "C619", () => C619_LegacyFieldsPreserved(report, cfg, planning, levels, scrolls, events, techs));
            return report;
        }

        private static void Safe(CheckReport report, string tag, Action action)
        {
            try { action(); }
            catch (Exception ex)
            {
                string where = "";
                string st = ex.StackTrace ?? "";
                foreach (string line in st.Split('\n'))
                    if (line.Contains("Baton06bChecks.cs")) { where = line.Trim(); break; }
                report.Expect(false, $"[{tag}] 检查执行异常（真实代码抛错）",
                    ex.GetType().Name + ": " + ex.Message + " @ " + where);
            }
        }

        private static RunState NewRun(RunConfig cfg, PlanningConfig planning, LevelSet levels,
            ScrollCatalog scrolls, EventCatalog events, TechCatalog techs, int seed)
        {
            RunState run = RunState.Create(cfg, planning, levels, scrolls, events, seed);
            if (techs != null) run.Techs = techs;
            return run;
        }

        private static RunNode EnterChest(RunState run, out int goldBefore)
        {
            goldBefore = -1;
            List<int> path = RunNavigator.FindPath(run, n => n.Type == RunConfig.TypeChest);
            if (path.Count == 0) return null;
            for (int i = 0; i < path.Count - 1; i++)
            {
                RunNode mid = run.NodeById(path[i]);
                if (mid != null) RunNavigator.ResolveIntermediate(run, mid, 70);
            }
            RunNode target = run.NodeById(path[path.Count - 1]);
            goldBefore = run.Gold;
            RunEnterResult enter = run.EnterNode(target.Id);
            return enter.Ok && enter.Kind == "chest" && run.Chest != null ? target : null;
        }

        private static RunNode EnterCampfire(RunState run)
        {
            return RunNavigator.NavigateTo(run, n => n.Type == RunConfig.TypeCampfire, 70);
        }

        private static bool IsBuildId(PlanningConfig planning, string id)
        {
            return !string.IsNullOrEmpty(id) && planning.Cards.TryGetValue(id, out CardDef c) && c.Kind == CardKind.Build;
        }

        private static void C601_Config(CheckReport report, RunConfig cfg)
        {
            List<string> errors = cfg.Validate();
            RunMapGeneratorDef gen = cfg.Map.Generator;
            bool chestOk = cfg.ChestGold != null && cfg.ChestGold.Length == 2 &&
                           cfg.ChestGold[0] >= 0 && cfg.ChestGold[0] <= cfg.ChestGold[1] &&
                           cfg.BuildingCardChoices == 3;
            bool layersOk = gen.ChestLayers.Count == 2 && gen.ChestLayers[0] == 3 && gen.ChestLayers[1] == 6;
            bool campfireOk = cfg.CampfireResearchCost == 0 &&
                              Math.Abs(cfg.RestRatio - 0.30) < 1e-9;
            report.Expect(errors.Count == 0 && chestOk && layersOk && campfireOk,
                "[C601] 正式 run_config：chest 块（gold 区间 / 建筑牌三选一 3）+ chest_layers=[3,6] + 营火免费科研 research_cost=0 + rest_ratio=0.30",
                $"errors={errors.Count}{(errors.Count > 0 ? "(" + errors[0] + ")" : "")} chest={chestOk} layers=[{string.Join(",", gen.ChestLayers)}] campfire={campfireOk}");
        }

        private static void C602_InvalidConfigRejected(CheckReport report, IDictionary<string, object> runConfigDict)
        {
            var notes = new List<string>();
            IDictionary<string, object> badLayers = TestLayouts.CloneDict(runConfigDict);
            IDictionary<string, object> gen = JVal.Dict(JVal.Dict(badLayers, "map"), "generator");
            gen["chest_layers"] = new List<object> { 1, 8 };
            RunConfig c1 = RunConfig.FromDict(badLayers, notes);
            List<string> e1 = c1.Validate();

            IDictionary<string, object> badGold = TestLayouts.CloneDict(runConfigDict);
            IDictionary<string, object> chest = JVal.Dict(badGold, "chest");
            chest["gold"] = new List<object> { 30, 10 };
            chest["building_card_choices"] = 0;
            RunConfig c2 = RunConfig.FromDict(badGold, notes);
            List<string> e2 = c2.Validate();

            IDictionary<string, object> dupLayers = TestLayouts.CloneDict(runConfigDict);
            IDictionary<string, object> gen3 = JVal.Dict(JVal.Dict(dupLayers, "map"), "generator");
            gen3["chest_layers"] = new List<object> { 3, 3 };
            RunConfig c3 = RunConfig.FromDict(dupLayers, notes);
            List<string> e3 = c3.Validate();

            report.Expect(e1.Count > 0 && e2.Count >= 2 && e3.Count > 0,
                "[C602] chest_layers 落在首层/Boss 层被拒、金币区间倒置 / 建筑牌三选一为 0 均报错、重复层被拒",
                $"layersErr={e1.Count} chestErr={e2.Count} dupErr={e3.Count}");
        }

        private static void C603_MapChestLayers(CheckReport report, RunConfig cfg, EventCatalog events)
        {
            RunMapGeneratorDef gen = cfg.Map.Generator;
            int bad = 0, chestNodes = 0, chestLayerSeeds = 0;
            for (int k = 0; k < 40; k++)
            {
                int seed = SeedBase + 100 + k;
                var nodes = new List<RunNode>();
                MapGenerator.Build(cfg, seed, events.Ids(), nodes);
                bool seedOk = true;
                foreach (RunNode node in nodes)
                {
                    bool shouldChest = gen.ChestLayers.Contains(node.Layer);
                    if (shouldChest && node.Type == RunConfig.TypeChest) chestNodes += 1;
                    if (shouldChest && node.Type != RunConfig.TypeChest) { seedOk = false; bad += 1; }
                    if (!shouldChest && node.Type == RunConfig.TypeChest) { seedOk = false; bad += 1; }
                }
                foreach (int layer in gen.ChestLayers)
                {
                    if (!nodes.Any(n => n.Layer == layer && n.Type == RunConfig.TypeChest)) { seedOk = false; bad += 1; }
                }
                if (seedOk) chestLayerSeeds += 1;
                if (nodes.Any(n => n.Layer == 8 && n.Type != RunConfig.TypeCampfire) ||
                    nodes.Any(n => n.Layer == 9 && n.Type != RunConfig.TypeBoss)) bad += 1;
            }
            report.Expect(chestLayerSeeds == 40 && bad == 0 && chestNodes >= 40 * 2,
                "[C603] 40 个种子：chest_layers（3/6）整层为宝箱房、其余层零宝箱，L8 仍全营火、L9 仍唯一 Boss",
                $"seedsOk={chestLayerSeeds}/40 bad={bad} chestNodes={chestNodes}");
        }

        private static void C604_ChestEntryAndDraft(CheckReport report, RunConfig cfg,
            PlanningConfig planning, LevelSet levels, ScrollCatalog scrolls, EventCatalog events, TechCatalog techs)
        {
            int okCount = 0;
            string detail = "";
            for (int k = 0; k < 6; k++)
            {
                RunState run = NewRun(cfg, planning, levels, scrolls, events, techs, SeedBase + 1 + k);
                RunNode node = EnterChest(run, out int goldBefore);
                if (node == null || run.Chest == null) { detail = "no_chest"; continue; }
                RunChestState c = run.Chest;
                int earned = run.Gold - goldBefore;
                bool goldOk = earned == c.Gold && earned >= cfg.ChestGold[0] && earned <= cfg.ChestGold[1] &&
                              c.GoldClaimed && run.GoldEarned >= earned;
                bool choicesOk = c.CardChoices.Count == cfg.BuildingCardChoices &&
                                 c.CardChoices.All(id => IsBuildId(planning, id));
                bool stateOk = !c.Resolved && !c.Skipped && c.PickedIndex == -1 &&
                               c.PickedCardId == "" && run.Deck.Count == 8;
                if (goldOk && choicesOk && stateOk) okCount += 1;
                else detail = $"gold={earned}/{c.Gold} choices=[{string.Join(",", c.CardChoices)}] deck={run.Deck.Count}";
            }
            report.Expect(okCount == 6,
                "[C604] 宝箱房进门即发金币（区间内）+ 建筑牌三选一（3 张均来自 build_* 池，允许重复）",
                $"ok={okCount}/6 {detail}");
        }

        private static void C605_ChestChooseValidation(CheckReport report, RunConfig cfg,
            PlanningConfig planning, LevelSet levels, ScrollCatalog scrolls, EventCatalog events, TechCatalog techs)
        {
            RunState run = NewRun(cfg, planning, levels, scrolls, events, techs, SeedBase + 20);
            RunNode node = EnterChest(run, out _);
            if (node == null || run.Chest == null) { report.Expect(false, "[C605] 进入宝箱房", "no_chest"); return; }
            string want = run.Chest.CardChoices[0];
            int deckBefore = run.Deck.Count;
            string sigBefore = run.Gold + "|" + run.Deck.Count;
            RunActionResult badIndex = run.ChooseChestCard(99);
            RunActionResult negIndex = run.ChooseChestCard(-1);
            bool rejected = !badIndex.Ok && badIndex.Reason == "chest_index" &&
                            !negIndex.Ok && negIndex.Reason == "chest_index" &&
                            run.Deck.Count == deckBefore && !run.Chest.Resolved;
            RunActionResult pick = run.ChooseChestCard(0);
            bool pickOk = pick.Ok && pick.CardId == want && run.Chest.PickedIndex == 0 &&
                          run.Chest.PickedCardId == want && run.Chest.Resolved &&
                          run.Deck.Count == deckBefore + 1 &&
                          run.Deck[run.Deck.Count - 1].CardId == want;
            RunActionResult again = run.ChooseChestCard(1);
            RunActionResult skipAfter = run.SkipChestCards();
            bool locked = !again.Ok && again.Reason == "chest_resolved" &&
                          !skipAfter.Ok && skipAfter.Reason == "chest_resolved" &&
                          run.Deck.Count == deckBefore + 1;
            report.Expect(rejected && pickOk && locked,
                "[C605] 宝箱建筑牌三选一：越界索引拒绝零副作用；选中直接加入牌组并 resolved；二次选择/再跳过被拒",
                $"rejected={rejected} pick={pickOk}({want}) locked={locked} deck={run.Deck.Count}");
        }

        private static void C606_ChestSkip(CheckReport report, RunConfig cfg,
            PlanningConfig planning, LevelSet levels, ScrollCatalog scrolls, EventCatalog events, TechCatalog techs)
        {
            RunState run = NewRun(cfg, planning, levels, scrolls, events, techs, SeedBase + 30);
            RunNode node = EnterChest(run, out int goldBefore);
            if (node == null || run.Chest == null) { report.Expect(false, "[C606] 进入宝箱房", "no_chest"); return; }
            int deckBefore = run.Deck.Count;
            int goldEarnedBefore = run.Gold;
            RunActionResult skip = run.SkipChestCards();
            bool skipOk = skip.Ok && run.Chest.Skipped && run.Chest.Resolved &&
                          run.Deck.Count == deckBefore && run.Gold == goldEarnedBefore &&
                          run.Gold - goldBefore == run.Chest.Gold && run.Chest.PickedCardId == "";
            RunActionResult pickAfter = run.ChooseChestCard(0);
            bool locked = !pickAfter.Ok && pickAfter.Reason == "chest_resolved";
            run.LeaveChest();
            bool leftOk = run.Chest == null && run.ActiveNodeId == -1 && run.LastNodeId == node.Id;
            List<RunNode> avail = run.AvailableNodes();
            bool unlocked = avail.Count > 0 && avail.All(n => n.Layer == node.Layer + 1);
            report.Expect(skipOk && locked && leftOk && unlocked,
                "[C606] 宝箱可跳过：不损失金币、不取牌、不卡流程；跳过后禁止再选并正常解锁下一层",
                $"skip={skipOk} locked={locked} left={leftOk} avail={avail.Count}");
        }

        private static void C607_ChestLeaveWithoutPick(CheckReport report, RunConfig cfg,
            PlanningConfig planning, LevelSet levels, ScrollCatalog scrolls, EventCatalog events, TechCatalog techs)
        {
            RunState run = NewRun(cfg, planning, levels, scrolls, events, techs, SeedBase + 40);
            RunNode node = EnterChest(run, out _);
            if (node == null || run.Chest == null) { report.Expect(false, "[C607] 进入宝箱房", "no_chest"); return; }
            int deckBefore = run.Deck.Count;
            run.LeaveChest();
            bool ok = run.Chest == null && run.Deck.Count == deckBefore &&
                      run.ActiveNodeId == -1 && run.LastNodeId == node.Id &&
                      run.CurrentLayer >= node.Layer;
            List<RunNode> avail = run.AvailableNodes();
            bool unlocked = avail.Count > 0 && avail.All(n => n.Layer == node.Layer + 1);
            RunEnterResult next = unlocked ? run.EnterNode(avail[0].Id) : new RunEnterResult();
            report.Expect(ok && unlocked && next.Ok,
                "[C607] 未选牌直接离场：视为跳过（不丢金币、不卡流程），节点完成并解锁下一层",
                $"ok={ok} avail={avail.Count} next={next.Ok}:{next.Kind}");
        }

        private static void C608_ChestDetachedRejected(CheckReport report, RunConfig cfg,
            PlanningConfig planning, LevelSet levels, ScrollCatalog scrolls, EventCatalog events, TechCatalog techs)
        {
            RunState run = NewRun(cfg, planning, levels, scrolls, events, techs, SeedBase + 50);
            int gold = run.Gold;
            int deck = run.Deck.Count;
            RunActionResult r1 = run.ChooseChestCard(0);
            RunActionResult r2 = run.SkipChestCards();
            int claimed = run.ClaimChestGold();
            run.LeaveChest();
            bool ok = !r1.Ok && r1.Reason == "no_chest" &&
                      !r2.Ok && r2.Reason == "no_chest" &&
                      claimed == 0 && run.Gold == gold && run.Deck.Count == deck &&
                      run.Chest == null && run.ActiveNodeId == -1;
            report.Expect(ok,
                "[C608] 不在宝箱房时 选牌/跳过/领金/离场 全部拒绝零副作用",
                $"r1={r1.Reason} r2={r2.Reason} claimed={claimed}");
        }

        private static void C609_RewardPoolNoBuildCards(CheckReport report, RunConfig cfg,
            PlanningConfig planning, LevelSet levels, ScrollCatalog scrolls, EventCatalog events, TechCatalog techs)
        {
            RunState run = NewRun(cfg, planning, levels, scrolls, events, techs, SeedBase + 60);
            List<CardDef> pool = run.RewardPool();
            bool noBuild = pool.Count > 0 && pool.All(c => c.Kind != CardKind.Build);
            bool shopNoBuild = true;
            int checkedShops = 0;
            for (int k = 0; k < 8; k++)
            {
                RunState r = NewRun(cfg, planning, levels, scrolls, events, techs, SeedBase + 70 + k);
                RunNode shopNode = RunNavigator.NavigateTo(r, n => n.Type == RunConfig.TypeShop, 70);
                if (shopNode == null || r.Shop == null) continue;
                checkedShops += 1;
                foreach (RunShopCard c in r.Shop.Cards)
                    if (IsBuildId(planning, c.CardId)) shopNoBuild = false;
            }
            report.Expect(noBuild && shopNoBuild && checkedShops >= 3,
                "[C609][R4] 普通战斗奖励池与商店货架均不泄漏 build_* 建筑牌",
                $"pool={pool.Count} noBuild={noBuild} shops={checkedShops} shopNoBuild={shopNoBuild}");
        }

        private static void C610_ShopNoBuildCards(CheckReport report, RunConfig cfg,
            PlanningConfig planning, LevelSet levels, ScrollCatalog scrolls, EventCatalog events, TechCatalog techs)
        {
            bool noBlueprintField = typeof(RunShopState).GetProperties().All(p => !p.Name.ToLowerInvariant().Contains("blueprint")) &&
                                    typeof(RunShopState).GetFields().All(f => !f.Name.ToLowerInvariant().Contains("blueprint"));
            int checkedShops = 0, bad = 0;
            for (int k = 0; k < 10 && bad == 0; k++)
            {
                RunState run = NewRun(cfg, planning, levels, scrolls, events, techs, SeedBase + 100 + k);
                RunNode shopNode = RunNavigator.NavigateTo(run, n => n.Type == RunConfig.TypeShop, 70);
                if (shopNode == null || run.Shop == null) continue;
                checkedShops += 1;
                foreach (RunShopCard c in run.Shop.Cards)
                    if (IsBuildId(planning, c.CardId)) bad += 1;
                if (run.Shop.Cards.Count == 0) bad += 1;
                for (int i = 0; i < run.Shop.Cards.Count; i++)
                {
                    if (run.Shop.Cards[i].Sold || run.Shop.Cards[i].Price > run.Gold) continue;
                    int deckBefore = run.Deck.Count;
                    RunActionResult buy = run.BuyShopCard(i);
                    if (!buy.Ok || run.Deck.Count != deckBefore + 1) bad += 1;
                    break;
                }
                run.LeaveShop();
            }
            report.Expect(noBlueprintField && checkedShops >= 6 && bad == 0,
                "[C610] 商店无蓝图残留字段：货架不含 build_*，买卡只进牌组",
                $"shops={checkedShops} bad={bad}");
        }

        private static void C611_CampfireNoPrepApi(CheckReport report, RunConfig cfg,
            PlanningConfig planning, LevelSet levels, ScrollCatalog scrolls, EventCatalog events, TechCatalog techs)
        {
            bool noPrepApi = typeof(RunState).GetMethod("CampfireEquipBlueprint") == null &&
                             typeof(RunState).GetMethod("CampfireUnequipBlueprint") == null &&
                             typeof(RunState).GetMethod("CampfireSwapBlueprints") == null;
            RunState run = NewRun(cfg, planning, levels, scrolls, events, techs, SeedBase + 130);
            RunNode node = EnterCampfire(run);
            bool entered = node != null && run.Campfire != null;
            bool noPrepActions = entered && run.Campfire.PrepActions == 0;
            report.Expect(noPrepApi && entered && noPrepActions,
                "[C611][A5] 营火无工程整备 API / 状态：进入营火后 PrepActions 恒 0",
                $"api={noPrepApi} entered={entered} prep={run.Campfire?.PrepActions}");
        }

        private static void C612_ChestChoicesAlwaysBuildPool(CheckReport report, RunConfig cfg,
            PlanningConfig planning, LevelSet levels, ScrollCatalog scrolls, EventCatalog events, TechCatalog techs)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            int checks = 0, bad = 0;
            for (int k = 0; k < 20; k++)
            {
                RunState run = NewRun(cfg, planning, levels, scrolls, events, techs, SeedBase + 140 + k);
                RunNode node = EnterChest(run, out _);
                if (node == null || run.Chest == null) continue;
                checks += 1;
                if (run.Chest.CardChoices.Count != cfg.BuildingCardChoices) bad += 1;
                foreach (string id in run.Chest.CardChoices)
                {
                    if (!IsBuildId(planning, id)) bad += 1;
                    seen.Add(id);
                }
            }
            report.Expect(checks == 20 && bad == 0 && seen.Count >= 5,
                "[C612] 宝箱建筑牌抽取稳定来自 build_* 池（20 个种子：每箱 3 张、覆盖多个建筑、无非法 id）",
                $"checks={checks} bad={bad} distinct={seen.Count}");
        }

        private static void C613_ForgeRemovedFromActiveFlows(CheckReport report, RunConfig cfg,
            PlanningConfig planning, LevelSet levels, ScrollCatalog scrolls, EventCatalog events,
            TechCatalog techs, IDictionary<string, object> eventsRawDict)
        {
            bool noForgeApi = typeof(RunState).GetMethod("ForgeAtCampfire") == null;
            bool legacyStateFields = typeof(RunCampfireState).GetField("Forged") != null &&
                                     typeof(RunCampfireState).GetField("ForgedCardId") != null;
            int activeUpgrade = 0;
            foreach (EventDef def in events.All)
                foreach (EventOptionDef opt in def.Options)
                    if (opt.IsLegacyCardUpgrade) activeUpgrade += 1;
            int rawUpgrade = 0, rawRandom = 0;
            var rows = JVal.List(eventsRawDict, "events");
            if (rows != null)
            {
                foreach (object raw in rows)
                {
                    IDictionary<string, object> ev = JVal.AsDict(raw);
                    var opts = JVal.List(ev, "options");
                    if (opts == null) continue;
                    foreach (object o in opts)
                    {
                        IDictionary<string, object> od = JVal.AsDict(o);
                        if (JVal.Bool(od, "upgrade_card")) rawUpgrade += 1;
                        if (JVal.Bool(od, "random_upgrade_card")) rawRandom += 1;
                    }
                }
            }
            EventDef smith = events.Get("event_blacksmith");
            EventDef well = events.Get("event_moonwell");
            int retired = 0;
            foreach (EventDef def in events.All) retired += def.RetiredOptions.Count;
            bool catalogOk = smith != null && well != null &&
                             smith.Options.Count == 2 && well.Options.Count == 2 &&
                             smith.Options.All(o => o.Id != "forge") &&
                             well.Options.All(o => o.Id != "gaze") &&
                             smith.RetiredOptions.Count == 1 && smith.RetiredOptions[0].UpgradeCard &&
                             well.RetiredOptions.Count == 1 && well.RetiredOptions[0].RandomUpgradeCard &&
                             retired == 2;
            int upgradedBefore = 0;
            RunState run = NewRun(cfg, planning, levels, scrolls, events, techs, SeedBase + 200);
            foreach (RunCard card in run.Deck) if (card.Upgraded) upgradedBefore += 1;
            bool rowsCanUpgrade = run.DeckRows().Any(r => r.CanUpgrade);
            report.Expect(noForgeApi && legacyStateFields && activeUpgrade == 0 &&
                          rawUpgrade == 1 && rawRandom == 1 && catalogOk &&
                          upgradedBefore == 0 && !rowsCanUpgrade,
                "[C613] 锻造已移出正式流程：无 ForgeAtCampfire API、正式事件选项零升级项（2 个 legacy 项退役）、DeckRows.CanUpgrade 恒 false；legacy 字段/原始 JSON 保留",
                $"api={noForgeApi} legacyFields={legacyStateFields} active={activeUpgrade} raw={rawUpgrade}/{rawRandom} retired={retired} catalog={catalogOk}");
        }

        private static void C614_CampfireFreeResearch(CheckReport report, RunConfig cfg,
            PlanningConfig planning, LevelSet levels, ScrollCatalog scrolls, EventCatalog events, TechCatalog techs)
        {
            RunState run = NewRun(cfg, planning, levels, scrolls, events, techs, SeedBase + 210);
            RunNode node = EnterCampfire(run);
            if (node == null || run.Campfire == null) { report.Expect(false, "[C614] 营火可抵达", "unreachable"); return; }
            List<TechDef> options = run.EligibleTechs();
            if (options.Count == 0) { report.Expect(false, "[C614] 营火可研究科技候选非空", "empty"); return; }
            string pick = "";
            foreach (TechDef d in options)
                if (string.IsNullOrEmpty(d.Prereq)) { pick = d.Id; break; }
            if (string.IsNullOrEmpty(pick)) pick = options[0].Id;
            int goldBefore = run.Gold;
            bool actedBefore = run.CampfireActed;
            RunActionResult res = run.ResearchAtCampfire(pick);
            bool researchOk = res.Ok && res.Price == 0 && run.Gold == goldBefore &&
                              run.HasTech(pick) && run.Campfire.Researched &&
                              run.Campfire.ResearchedTechId == pick && run.CampfireActed && !actedBefore &&
                              !run.Campfire.Rested && !run.Campfire.Forged;
            RunActionResult again = run.ResearchAtCampfire(pick);
            RunActionResult restAfter = run.RestAtCampfire();
            bool exclusive = !again.Ok && again.Reason == "campfire_done" &&
                             !restAfter.Ok && restAfter.Reason == "campfire_done" &&
                             run.Gold == goldBefore;
            report.Expect(researchOk && exclusive,
                "[C614] 营火免费科研：不扣金币、写入已研究并占用主行动；研究后再科研/休整均被拒（campfire_done）",
                $"pick={pick} gold={goldBefore}->{run.Gold} price={res.Price} research={researchOk} exclusive={exclusive}");
        }

        private static void C615_CampfireRestThenResearchExclusive(CheckReport report, RunConfig cfg,
            PlanningConfig planning, LevelSet levels, ScrollCatalog scrolls, EventCatalog events, TechCatalog techs)
        {
            RunState run = NewRun(cfg, planning, levels, scrolls, events, techs, SeedBase + 220);
            RunNode node = EnterCampfire(run);
            if (node == null || run.Campfire == null) { report.Expect(false, "[C615] 营火可抵达", "unreachable"); return; }
            int goldBefore = run.Gold;
            RunActionResult rest = run.RestAtCampfire();
            string anyTech = "";
            List<TechDef> options = run.EligibleTechs();
            if (options.Count > 0) anyTech = options[0].Id;
            RunActionResult researchAfter = run.ResearchAtCampfire(anyTech);
            bool ok = rest.Ok && run.Campfire.Rested && run.CampfireActed &&
                      !researchAfter.Ok && researchAfter.Reason == "campfire_done" &&
                      run.Gold == goldBefore && !run.Campfire.Researched &&
                      run.ResearchedTechs.Count == 0 && !run.Campfire.Forged;
            report.Expect(ok,
                "[C615] 休整后主行动已用完：科研被拒（campfire_done），金币/已研究列表不变",
                $"rest={rest.Ok} heal={rest.Amount} after={researchAfter.Reason} gold={run.Gold}");
        }

        private static void C616_CampfirePrimaryOnly(CheckReport report, RunConfig cfg,
            PlanningConfig planning, LevelSet levels, ScrollCatalog scrolls, EventCatalog events, TechCatalog techs)
        {
            // 营火只有休整 / 免费科研两条主行动；没有工程整备/锻造入口；离开后锁定。
            RunState run = NewRun(cfg, planning, levels, scrolls, events, techs, SeedBase + 230);
            RunNode node = EnterCampfire(run);
            if (node == null || run.Campfire == null) { report.Expect(false, "[C616] 营火可抵达", "unreachable"); return; }
            bool noPrep = typeof(RunState).GetMethod("CampfireEquipBlueprint") == null;
            int gold = run.Gold;
            int hp = run.Hp;
            RunActionResult rest = run.RestAtCampfire();
            bool restOk = rest.Ok && run.Campfire.Rested && run.Campfire.PrepActions == 0;
            run.LeaveCampfire();
            RunActionResult afterRest = run.RestAtCampfire();
            RunActionResult afterResearch = run.ResearchAtCampfire("any");
            bool closed = !afterRest.Ok && afterRest.Reason == "no_campfire" &&
                          !afterResearch.Ok && afterResearch.Reason == "no_campfire" &&
                          run.Campfire == null && run.ActiveNodeId == -1 &&
                          run.Gold == gold && run.Hp == hp + rest.Amount;
            report.Expect(noPrep && restOk && closed,
                "[C616] 营火仅休整/免费科研二选一；无整备入口；离开后休整/科研均 no_campfire，金币不变、血量只按休整回复",
                $"noPrep={noPrep} rest={restOk} closed={closed} heal={rest.Amount}");
        }

        private static void C619_LegacyFieldsPreserved(CheckReport report, RunConfig cfg,
            PlanningConfig planning, LevelSet levels, ScrollCatalog scrolls, EventCatalog events, TechCatalog techs)
        {
            bool cardFields = typeof(RunCard).GetField("Upgraded") != null;
            bool campFields = typeof(RunCampfireState).GetField("Forged") != null &&
                              typeof(RunCampfireState).GetField("ForgedCardId") != null;
            bool eventFields = typeof(EventOptionDef).GetField("UpgradeCard") != null &&
                               typeof(EventOptionDef).GetField("RandomUpgradeCard") != null;
            RunState run = NewRun(cfg, planning, levels, scrolls, events, techs, SeedBase + 260);
            bool defaults = run.Campfire == null &&
                            run.Deck.All(c => !c.Upgraded) &&
                            run.DeckRows().All(r => !r.CanUpgrade);
            RunCard first = run.Deck[0];
            first.Upgraded = true;
            List<DeckCardSpec> specs = run.BattleDeck();
            bool legacyDeck = specs.Count == run.Deck.Count && specs[0].Upgraded &&
                              specs[0].CardId == first.CardId;
            bool rawEventParsed = false;
            EventDef smith = events.Get("event_blacksmith");
            if (smith != null && smith.RetiredOptions.Count > 0)
                rawEventParsed = smith.RetiredOptions[0].UpgradeCard &&
                                 smith.RetiredOptions[0].Id == "forge" &&
                                 smith.RetiredOptions[0].CostHp == 7;
            report.Expect(cardFields && campFields && eventFields && defaults && legacyDeck && rawEventParsed,
                "[C619] legacy 字段保留：RunCard.Upgraded / RunCampfireState.Forged+ForgedCardId / EventOptionDef.upgrade_card+random_upgrade_card 仍在；默认全未升级；旧存档 + 牌仍能带进 BattleDeck",
                $"card={cardFields} camp={campFields} event={eventFields} defaults={defaults} legacyDeck={legacyDeck} rawEvent={rawEventParsed}");
        }
    }
}
