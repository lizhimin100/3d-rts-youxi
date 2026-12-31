using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 长局全流程自检：9 层多岔路远征 + 奖励 / 商店 / 营火 / Boss + 单场牌组隔离。
    ///
    /// 纪律：
    ///   · 全部调用生产代码（RunState / RunNavigator / BoardSession），检查里不重推规则；
    ///   · 数值期望来自任务契约（80/99/23~30/42~52/55/80/120/50/25/0.30），
    ///     数据被改坏时这里会立刻打红 —— 这正是"数值主权"的守门人；
    ///   · 每条都带反向验错（重复领取 / 重复购买 / 重复删牌 / 重复营火行动）。
    /// </summary>
    public static class RunLoopChecks
    {
        public static CheckReport Run(
            IDictionary<string, object> unitsDict,
            IDictionary<string, object> combatDict,
            IDictionary<string, object> planningDict,
            IDictionary<string, object> levelsDict,
            IDictionary<string, object> statusesDict,
            IDictionary<string, object> runConfigDict,
            IDictionary<string, object> scrollsDict,
            IDictionary<string, object> eventsDict,
            IDictionary<string, object> shellDict,
            IDictionary<string, object> layoutDict)
        {
            var report = new CheckReport();
            var notes = new List<string>();
            var rules = CombatRules.FromDict(combatDict);
            var units = UnitCatalog.FromDict(unitsDict, rules, notes);
            var statuses = StatusCatalog.FromDict(statusesDict, notes);
            var planning = PlanningConfig.FromDict(planningDict, units, notes);
            var levels = LevelSet.FromDict(levelsDict, units, notes);
            var cfg = RunConfig.FromDict(runConfigDict, notes);
            var scrolls = ScrollCatalog.FromDict(scrollsDict, notes);
            var events = EventCatalog.FromDict(eventsDict, notes);
            report.Expect(notes.Count == 0, "长局数据解析 0 错误/警告", notes.Count > 0 ? notes[0] : "");

            // =============================================================
            // ① 数值主权
            // =============================================================
            var cfgErrors = new List<string>();
            cfgErrors.AddRange(cfg.Validate());
            cfgErrors.AddRange(cfg.ValidateLevels(levels));
            report.Expect(cfgErrors.Count == 0, "run_config：结构 / 关卡引用全部合法",
                cfgErrors.Count > 0 ? cfgErrors[0] : "");
            report.Expect(cfg.MaxHp == 80 && cfg.StartHp == 80 && cfg.StartGold == 99,
                "长局初始：80/80 血 + 99 金", $"{cfg.StartHp}/{cfg.MaxHp} gold={cfg.StartGold}");
            report.Expect(cfg.NormalGold[0] == 23 && cfg.NormalGold[1] == 30 &&
                          cfg.EliteGold[0] == 42 && cfg.EliteGold[1] == 52,
                "战后金币区间：普通 [23,30] / 精英 [42,52]",
                $"[{cfg.NormalGold[0]},{cfg.NormalGold[1]}] / [{cfg.EliteGold[0]},{cfg.EliteGold[1]}]");
            report.Expect(cfg.ShopPriceBase[CardRarities.Common] == 55 &&
                          cfg.ShopPriceBase[CardRarities.Uncommon] == 80 &&
                          cfg.ShopPriceBase[CardRarities.Rare] == 120,
                "商店卡价基数：55 / 80 / 120");
            report.Expect(Math.Abs(cfg.ShopJitterMin - 0.85) < 1e-9 &&
                          Math.Abs(cfg.ShopJitterMax - 1.15) < 1e-9,
                "商店价格浮动 ±15%", $"{cfg.ShopJitterMin}~{cfg.ShopJitterMax}");
            report.Expect(cfg.RemoveBase == 50 && cfg.RemoveIncrement == 25 && cfg.RemovePerVisit == 1,
                "删牌服务：50 起每次 +25，每次进店限 1 次");
            report.Expect(Math.Abs(cfg.RestRatio - 0.30) < 1e-9 && cfg.ShopSlots == 6,
                "营火回复 30% / 商店 6 张卡");

            // =============================================================
            // ② 9 层地图 + 初始状态
            // =============================================================
            var run = RunState.Create(cfg, planning, levels, scrolls, events, 13013);
            report.Expect(run.Hp == 80 && run.MaxHp == 80 && run.Gold == 99,
                "RunState 初始 80/80 血、99 金", $"{run.Hp}/{run.MaxHp} gold={run.Gold}");
            int deckTraining = 0, deckDefense = 0, deckCry = 0, deckBuild = 0;
            foreach (RunCard rc in run.Deck)
            {
                if (rc.CardId == "attack_infantry") deckTraining += 1;
                else if (rc.CardId == "defense_watchtower") deckDefense += 1;
                else if (rc.CardId == "general_war_cry") deckCry += 1;
                else if (planning.Cards.TryGetValue(rc.CardId, out CardDef rcDef) && rcDef.Kind == CardKind.Build) deckBuild += 1;
            }
            report.Expect(run.Deck.Count == 8 && deckTraining == 2 && deckDefense == 1 && deckCry == 1 && deckBuild == 4,
                "BATON_08 初始牌组 = 8 张（训练×2 + 防守×1 + 战吼×1 + 普通建造牌×4）",
                $"deck={run.Deck.Count} 训{deckTraining}/防{deckDefense}/吼{deckCry}/建{deckBuild}");
            bool allBase = true;
            foreach (RunCard c in run.Deck) if (c.Upgraded) allBase = false;
            report.Expect(allBase, "初始牌组全部是未升级普通牌");
            report.Expect(run.LayerCount == 9 && run.Nodes.Count >= 20,
                "路线图 = 9 层多岔路 DAG", $"layers={run.LayerCount} nodes={run.Nodes.Count}");
            int l1Battle = 0;
            foreach (RunNode node in run.Nodes)
                if (node.Layer == 1 && node.Type == RunConfig.TypeBattle) l1Battle += 1;
            report.Expect(l1Battle >= 2 && l1Battle <= 3,
                "第 1 层 2~3 个起始普通战", $"n={l1Battle}");
            var starts = run.AvailableNodes();
            report.Expect(starts.Count == l1Battle, "开局可任选第 1 层任意起始节点",
                $"available={starts.Count}");

            // =============================================================
            // ③ 第 1 场：奖励 / 可复现 / 沿边解锁
            // =============================================================
            RunNode first = starts[0];
            var enter = run.EnterNode(first.Id);
            report.Expect(enter.Ok && enter.Kind == "battle" && !string.IsNullOrEmpty(enter.LevelId),
                "进入第 1 层 → 真实关卡", enter.LevelId);
            int deckBeforeWin = run.Deck.Count;
            RunActionResult win1 = run.BattleFinished("win", 70);
            report.Expect(win1.Ok, "第 1 场战斗胜利结算成功");
            report.Expect(run.Hp == 70, "战斗后玩家血量带出到路线图（70）", $"hp={run.Hp}");
            report.Expect(run.Gold == 99, "金币必须等玩家点击领取才进钱包", $"gold={run.Gold}");
            int g1 = run.PendingReward != null ? run.PendingReward.Gold : -1;
            report.Expect(g1 >= 23 && g1 <= 30, "普通战金币落在 [23,30]", $"gold={g1}");
            report.Expect(run.PendingReward != null && run.PendingReward.CardChoices.Count == 3,
                "普通战奖励 = 三选一", $"choices={run.PendingReward?.CardChoices.Count ?? 0}");
            report.Expect(UniqueChoices(run), "三张奖励牌互不重复");
            bool choicesValid = true;
            foreach (string id in run.PendingReward.CardChoices)
                if (run.CardDefFor(id) == null) choicesValid = false;
            report.Expect(choicesValid, "奖励牌全部能在 planning.json 找到");
            report.Expect(run.ClaimRewardGold() == g1 && run.Gold == 99 + g1 && run.ClaimRewardGold() == 0,
                "领取金币只结算一次（重复领取返回 0）", $"gold={run.Gold}");
            var mainChoices = new List<string>(run.PendingReward.CardChoices);
            string chosen = mainChoices[0];
            report.Expect(run.ChooseRewardCard(0).Ok && run.Deck.Count == deckBeforeWin + 1 &&
                          run.Deck[run.Deck.Count - 1].CardId == chosen && !run.ChooseRewardCard(0).Ok,
                "点选 1 张收入持久牌组，且不能重复抓", $"deck={run.Deck.Count}");
            run.LeaveReward();
            report.Expect(run.PendingReward == null && run.CurrentLayer == 1,
                "领取后清空战利品并解锁下一层");
            var available2 = run.AvailableNodes();
            bool alongEdges = available2.Count > 0;
            foreach (RunNode node in available2)
                if (!first.Next.Contains(node.Id)) alongEdges = false;
            report.Expect(alongEdges, "下一层可选节点严格沿上一节点的出边（多岔路不串层）",
                $"n={available2.Count}");

            var twin = RunState.Create(cfg, planning, levels, scrolls, events, 13013);
            RunNode twinFirst = twin.AvailableNodes()[0];
            twin.EnterNode(twinFirst.Id);
            twin.BattleFinished("win", 70);
            bool same = twin.PendingReward != null && twin.PendingReward.Gold == g1 &&
                        twin.PendingReward.CardChoices.Count == mainChoices.Count;
            if (same)
            {
                for (int i = 0; i < mainChoices.Count; i++)
                    if (twin.PendingReward.CardChoices[i] != mainChoices[i]) same = false;
            }
            report.Expect(same, "同种子 + 同操作 = 同金币 / 同三选一（可复现）");

            // =============================================================
            // ④ 商店：6 张卡 / 稀有度标价 / 买牌 / 删牌 50 / 卷轴货架
            // =============================================================
            RunNode shopNode = RunNavigator.NavigateTo(run, n => n.Type == RunConfig.TypeShop, 55);
            report.Expect(shopNode != null && run.Shop != null, "沿真实路线抵达营地商店",
                shopNode != null ? $"layer={shopNode.Layer}" : "不可达");
            if (run.Shop != null)
            {
                report.Expect(run.Shop.Cards.Count == 6 && ShopUnique(run),
                    "商店陈列 6 张互不重复的卡", $"n={run.Shop.Cards.Count}");
                bool priceOk = true;
                foreach (RunShopCard c in run.Shop.Cards)
                {
                    int basePrice = cfg.ShopPriceBase[c.Rarity];
                    int lo = Round(basePrice * cfg.ShopJitterMin);
                    int hi = Round(basePrice * cfg.ShopJitterMax);
                    if (c.Price < lo || c.Price > hi) priceOk = false;
                }
                report.Expect(priceOk, "每张卡价格 = 稀有度基数 × [0.85,1.15] 后取整");
                report.Expect(run.Shop.Scrolls.Count >= 2 && run.Shop.Scrolls.Count <= 3,
                    "商店卷轴货架陈列 2~3 卷", $"n={run.Shop.Scrolls.Count}");

                int goldBeforeBuy = run.Gold;
                int deckBeforeBuy = run.Deck.Count;
                int cheapSlot = CheapestAffordable(run, goldBeforeBuy - cfg.RemoveBase);
                if (cheapSlot >= 0)
                {
                    int price = run.Shop.Cards[cheapSlot].Price;
                    string bought = run.Shop.Cards[cheapSlot].CardId;
                    report.Expect(run.BuyShopCard(cheapSlot).Ok && run.Gold == goldBeforeBuy - price &&
                                  run.Shop.Cards[cheapSlot].Sold && run.Deck.Count == deckBeforeBuy + 1 &&
                                  run.Deck[run.Deck.Count - 1].CardId == bought,
                        "买牌：扣金币 + 卡进持久牌组 + 标记售罄", $"price={price} gold={run.Gold}");
                    report.Expect(!run.BuyShopCard(cheapSlot).Ok, "已售罄的卡不能重复购买");
                }
                report.Expect(run.ShopRemovePrice == 50, "首次删牌价格 = 50", $"price={run.ShopRemovePrice}");
                int goldBeforeRemove = run.Gold;
                int deckBeforeRemove = run.Deck.Count;
                report.Expect(run.RemoveShopCard(0).Ok && run.Gold == goldBeforeRemove - 50 &&
                              run.Deck.Count == deckBeforeRemove - 1 && run.RemovedCards == 1 &&
                              run.ShopRemovalsLeft == 0,
                    "删牌：50 金永久移除 1 张，本次次数用尽");
                report.Expect(!run.RemoveShopCard(0).Ok, "同一商店不能删第二次");
                run.LeaveShop();
                report.Expect(run.Shop == null && run.CurrentLayer == shopNode.Layer,
                    "离开商店 → 沿边解锁下一层");
            }

            // =============================================================
            // ⑤ 营火：回血 24 / 封顶 80
            // =============================================================
            RunNode fireNode = RunNavigator.NavigateTo(run, n => n.Type == RunConfig.TypeCampfire, 55);
            report.Expect(fireNode != null && run.Campfire != null, "沿真实路线抵达营火",
                fireNode != null ? $"layer={fireNode.Layer}" : "不可达");
            if (run.Campfire != null)
            {
                report.Expect(run.CampfireHealAmount == 24, "营火休整 = RoundToInt(80 × 0.30) = 24",
                    $"heal={run.CampfireHealAmount}");
                int hpBeforeRest = run.Hp;
                RunActionResult rest = run.RestAtCampfire();
                report.Expect(rest.Ok && rest.Amount == Math.Min(24, 80 - hpBeforeRest) &&
                              run.Hp == hpBeforeRest + rest.Amount,
                    "休整按 24 回复（封顶 80）", $"hp={hpBeforeRest}->{run.Hp} +{rest.Amount}");
                report.Expect(!run.RestAtCampfire().Ok && !run.ResearchAtCampfire("").Ok,
                    "营火主行动二选一：休整后不能再休整 / 再科研（BATON_06B 无锻造）");
                run.LeaveCampfire();
            }

            // =============================================================
            // ⑥ 精英：金币 [42,52]（独立一局直达）
            // =============================================================
            var eliteRun = RunState.Create(cfg, planning, levels, scrolls, events, 13021);
            RunNode elite = RunNavigator.NavigateTo(eliteRun, n => n.Type == RunConfig.TypeElite, 70);
            report.Expect(elite != null && eliteRun.ActiveNodeId == elite.Id,
                "地图上存在精英节点且可抵达", elite != null ? $"layer={elite.Layer}" : "不可达");
            if (elite != null)
            {
                eliteRun.BattleFinished("win", 50);
                int g4 = eliteRun.PendingReward != null ? eliteRun.PendingReward.Gold : -1;
                report.Expect(g4 >= 42 && g4 <= 52, "精英战金币落在 [42,52]", $"gold={g4}");
                eliteRun.ClaimRewardGold();
                eliteRun.SkipRewardCards();
                eliteRun.LeaveReward();
            }

            // =============================================================
            // ⑦ Boss → 长局胜利（从当前路线直达第 9 层）
            // =============================================================
            RunNode boss = RunNavigator.NavigateTo(run, n => n.Type == RunConfig.TypeBoss, 55);
            report.Expect(boss != null && run.ActiveNodeId == (boss != null ? boss.Id : -2),
                "全部分支最终收束到唯一 Boss 节点", boss != null ? $"layer={boss.Layer}" : "不可达");
            if (boss != null)
            {
                bool bossPoolOk = boss.LevelId == "level_t1_05_black_iron_lord"
                    || run.Config.Map.Generator.BossLevels.Contains(boss.LevelId);
                report.Expect(bossPoolOk,
                    "第 9 层 Boss 来自第一章 Boss 遭遇池（B01 黑铁领主 / B02 史莱姆之王）", boss.LevelId);
                run.BattleFinished("win", 80);
                report.Expect(run.Finished && run.Victory && run.LayerReached == 9,
                    "击败黑铁领主 → 征服第一层胜利", $"finished={run.Finished} layer={run.LayerReached}");
                report.Expect(run.EnemiesDefeated >= 3,
                    "本局至少击败 3 名敌人（起始 / 中途 / Boss）", $"n={run.EnemiesDefeated}");
            }

            // =============================================================
            // ⑧ 战败 + 回血封顶
            // =============================================================
            var lost = RunState.Create(cfg, planning, levels, scrolls, events, 13014);
            RunNode lostL1 = lost.AvailableNodes()[0];
            lost.EnterNode(lostL1.Id);
            lost.BattleFinished("lose", 0);
            report.Expect(lost.Finished && !lost.Victory && lost.Hp == 0 && lost.LayerReached == 1,
                "中途战败：血量归零 / 失败结算 / 到达层数 1", $"hp={lost.Hp} layer={lost.LayerReached}");

            var capRun = RunState.Create(cfg, planning, levels, scrolls, events, 13016);
            RunNode capFire = RunNavigator.NavigateTo(capRun, n => n.Type == RunConfig.TypeCampfire, 70);
            if (capFire != null && capRun.Campfire != null)
            {
                int before = capRun.Hp;
                RunActionResult capRest = capRun.RestAtCampfire();
                report.Expect(capRest.Amount == Math.Min(24, 80 - before) && capRun.Hp <= 80,
                    "营火回血封顶：绝不超过 80", $"hp={before}->{capRun.Hp}");
            }

            // =============================================================
            // ⑨ BATON_06B：营火不再锻造（API 物理移除 / legacy 字段保留）；
            //    免费工程整备可自由换装；旧存档的升级牌仍可带进战斗
            // =============================================================
            var campRun = RunState.Create(cfg, planning, levels, scrolls, events, 13015);
            RunNode campFire = RunNavigator.NavigateTo(campRun, n => n.Type == RunConfig.TypeCampfire, 70);
            report.Expect(campFire != null && campRun.Campfire != null, "营火可抵达（13015）");
            report.Expect(typeof(RunState).GetMethod("ForgeAtCampfire") == null,
                "BATON_06B：RunState.ForgeAtCampfire 已从正式 API 移除");
            report.Expect(typeof(RunCampfireState).GetField("Forged") != null &&
                          typeof(RunCampfireState).GetField("ForgedCardId") != null,
                "BATON_06B：RunCampfireState.Forged / ForgedCardId legacy 字段保留（schema 兼容）");
            if (campRun.Campfire != null)
            {
                report.Expect(typeof(RunState).GetMethod("CampfireEquipBlueprint") == null &&
                              typeof(RunState).GetMethod("CampfireUnequipBlueprint") == null &&
                              typeof(RunState).GetMethod("CampfireSwapBlueprints") == null &&
                              campRun.Campfire.PrepActions == 0,
                    "BATON_08：营火工程整备已退役（无装配 API，PrepActions 恒 0）");
                RunActionResult restNow = campRun.RestAtCampfire();
                report.Expect(restNow.Ok && campRun.Campfire.Rested && campRun.CampfireActed &&
                              campRun.Campfire.PrepActions == 0,
                    "营火主行动：休整可用，且无工程整备动作",
                    $"rest={restNow.Ok} heal={restNow.Amount}");
                campRun.LeaveCampfire();
            }

            // legacy：旧存档里已升级的牌（+）仍可进入战斗（BattleDeck 保留 upgraded 字段）
            campRun.Deck[0].Upgraded = true;
            string forgeId = campRun.Deck[0].CardId;
            List<DeckCardSpec> forgedDeck = campRun.BattleDeck();
            report.Expect(forgedDeck[0].Upgraded,
                "旧存档的 + 牌仍能写入战斗牌组副本", $"upgraded={forgedDeck[0].Upgraded}");
            var notesDeck = new List<string>();
            var battleBoard = BoardSession.Create(planning, units, shellDict, layoutDict, 5513,
                notesDeck, forgedDeck);
            battleBoard.BeginPlanning();
            report.Expect(CountZone(battleBoard.Match, forgeId, true) > 0,
                "战斗牌组里能找到旧存档的 + 牌", forgeId);
            report.Expect(CountZone(battleBoard.Match, "status_slime", null) == 0,
                "战斗开局没有临时牌（黏液）");
            battleBoard.Match.AddCp(30);
            CardInstance cryInst = battleBoard.Match.NewInstance("general_war_cry", 1, false, false);
            battleBoard.Match.AddToHand(cryInst);
            int exhaustBefore = battleBoard.Match.Exhaust.Count;
            PlayResult cryPlay = battleBoard.PlayAt(cryInst.Token, 0);
            report.Expect(cryPlay.Ok && battleBoard.Match.Exhaust.Count == exhaustBefore + 1,
                "战斗中打出一张消耗牌（战吼：生命周期 = 消耗）", $"ok={cryPlay.Ok} exhaust={battleBoard.Match.Exhaust.Count}");
            report.Expect(CountZone(battleBoard.Match, "general_war_cry", null) > 0 &&
                          battleBoard.Match.Exhaust.Count > 0,
                "消耗牌真的进了消耗堆");
            battleBoard.Match.AddCardToDiscard("status_slime", 1);
            report.Expect(CountZone(battleBoard.Match, "status_slime", null) == 1,
                "敌方意图塞入黏液 → 只进战斗弃牌堆");
            var cleanBoard = BoardSession.Create(planning, units, shellDict, layoutDict, 5514,
                new List<string>(), forgedDeck);
            cleanBoard.BeginPlanning();
            report.Expect(CountZone(cleanBoard.Match, "status_slime", null) == 0,
                "下一场战斗：黏液自动清零、不污染持久牌组");
            report.Expect(CountZone(cleanBoard.Match, "general_war_cry", null) == 1 &&
                          cleanBoard.Match.Exhaust.Count == 0,
                "下一场战斗：上一场消耗的战吼正常回归手牌（新遭遇不继承消耗状态）",
                $"cry={CountZone(cleanBoard.Match, "general_war_cry", null)} exhaust={cleanBoard.Match.Exhaust.Count}");
            report.Expect(CountZone(cleanBoard.Match, forgeId, true) > 0,
                "下一场战斗：legacy + 状态仍在");
            report.Expect(campRun.Deck.Count == campRun.BattleDeck().Count && campRun.Deck.Count >= 1,
                "持久牌组本身没有被单场战斗改写", $"deck={campRun.Deck.Count}");

            // =============================================================
            // ⑩ 第二次商店：删牌 50 → 75
            // =============================================================
            var shop2Run = RunState.Create(cfg, planning, levels, scrolls, events, 13022);
            RunNode shopA = RunNavigator.NavigateTo(shop2Run, n => n.Type == RunConfig.TypeShop, 70);
            if (shopA != null && shop2Run.Shop != null)
            {
                shop2Run.RemoveShopCard(0);
                shop2Run.LeaveShop();
                RunNode shopB = RunNavigator.NavigateTo(shop2Run, n => n.Type == RunConfig.TypeShop, 70);
                if (shopB != null && shop2Run.Shop != null)
                {
                    report.Expect(shop2Run.ShopRemovePrice == 75,
                        "第二次进商店删牌价递增到 75", $"price={shop2Run.ShopRemovePrice}");
                }
                else
                {
                    report.Pass("第二次商店：本 seed 没有第二家店，跳过价格递增断言");
                }
            }

            return report;
        }

        // =================================================================
        // 小工具
        // =================================================================
        private static bool UniqueChoices(RunState run)
        {
            if (run.PendingReward == null) return false;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in run.PendingReward.CardChoices)
                if (!seen.Add(id)) return false;
            return true;
        }

        private static bool ShopUnique(RunState run)
        {
            if (run.Shop == null) return false;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (RunShopCard card in run.Shop.Cards)
                if (!seen.Add(card.CardId)) return false;
            return true;
        }

        private static int CheapestAffordable(RunState run, int budget)
        {
            int best = -1;
            int bestPrice = int.MaxValue;
            for (int i = 0; i < run.Shop.Cards.Count; i++)
            {
                RunShopCard card = run.Shop.Cards[i];
                if (card.Sold || card.Price > budget) continue;
                if (card.Price < bestPrice)
                {
                    bestPrice = card.Price;
                    best = i;
                }
            }
            return best;
        }

        private static int FirstUpgradable(RunState run)
        {
            List<RunDeckRow> rows = run.DeckRows();
            for (int i = 0; i < rows.Count; i++)
                if (rows[i].CanUpgrade) return rows[i].Index;
            return -1;
        }

        private static int CountZone(PlanningMatch match, string cardId, bool? upgraded)
        {
            int n = 0;
            n += CountList(match.DrawPile, cardId, upgraded);
            n += CountList(match.Discard, cardId, upgraded);
            n += CountList(match.Exhaust, cardId, upgraded);
            n += CountList(match.PowerZone, cardId, upgraded);
            n += CountList(match.Hand, cardId, upgraded);
            return n;
        }

        private static int CountList(List<CardInstance> list, string cardId, bool? upgraded)
        {
            int n = 0;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].DefId != cardId) continue;
                if (upgraded.HasValue && list[i].Upgraded != upgraded.Value) continue;
                n += 1;
            }
            return n;
        }

        private static int Round(double v)
        {
            return (int)Math.Round(v, MidpointRounding.AwayFromZero);
        }
    }
}
