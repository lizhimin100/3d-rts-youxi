using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// BATON_13 全流程自检：7 层微缩肉鸽长局。
    ///
    /// 纪律：
    ///   · 全部调用生产代码（RunState / BoardSession / PlanningMatch），检查里不重推规则；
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
            report.Expect(notes.Count == 0, "BATON_13：长局数据解析 0 错误/警告", notes.Count > 0 ? notes[0] : "");

            // =============================================================
            // ① 数值主权：任务契约里的每个数字都必须原样出现在 run_config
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
            // ② 初始状态 + 7 层路线拓扑
            // =============================================================
            var run = RunState.Create(cfg, planning, levels, 13013);
            report.Expect(run.Hp == 80 && run.MaxHp == 80 && run.Gold == 99,
                "RunState 初始 80/80 血、99 金", $"{run.Hp}/{run.MaxHp} gold={run.Gold}");
            report.Expect(run.Deck.Count == 12, "初始牌组完整继承 12 张基础牌", $"deck={run.Deck.Count}");
            bool allBase = true;
            foreach (RunCard c in run.Deck) if (c.Upgraded) allBase = false;
            report.Expect(allBase, "初始牌组全部是未升级普通牌");
            report.Expect(run.LayerCount == 7 && run.Nodes.Count == 11,
                "路线图 = 7 层 / 11 个节点", $"layers={run.LayerCount} nodes={run.Nodes.Count}");

            RunNode l1 = Find(run, 1, RunConfig.TypeBattle);
            RunNode l7 = Find(run, 7, RunConfig.TypeBoss);
            report.Expect(l1 != null && l1.LevelId == "level_t1_01_gnoll_sentry",
                "第 1 层固定豺狼人哨兵热身", l1 != null ? l1.LevelId : "null");
            report.Expect(l7 != null && l7.LevelId == "level_t1_05_black_iron_lord",
                "第 7 层固定黑铁领主", l7 != null ? l7.LevelId : "null");
            report.Expect(CountLayer(run, 2, RunConfig.TypeBattle) == 2 &&
                          CountLayer(run, 3, RunConfig.TypeShop) == 1 &&
                          CountLayer(run, 3, RunConfig.TypeCampfire) == 1 &&
                          CountLayer(run, 4, RunConfig.TypeElite) == 1 &&
                          CountLayer(run, 5, RunConfig.TypeShop) == 1 &&
                          CountLayer(run, 5, RunConfig.TypeCampfire) == 1 &&
                          CountLayer(run, 6, RunConfig.TypeCampfire) == 1,
                "2/3/4/5/6 层分叉全部就位（战战 / 商店营火 / 精英普通 / 营火商店 / 固定营火）");
            report.Expect(run.AvailableNodes().Count == 1, "开局只有第 1 层 1 个可选节点");

            // =============================================================
            // ③ 第 1 场胜利：金币区间 + 三选一 + 持久牌组
            // =============================================================
            var enter = run.EnterNode(l1.Id);
            report.Expect(enter.Ok && enter.Kind == "battle" && enter.LevelId == "level_t1_01_gnoll_sentry",
                "进入第 1 层 → 真实关卡 level_t1_01_gnoll_sentry", enter.LevelId);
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
                "领取后清空战利品并解锁第 2 层");

            // =============================================================
            // ④ 同种子确定性：同操作序列 → 同金币 / 同三选一
            // =============================================================
            var twin = RunState.Create(cfg, planning, levels, 13013);
            RunNode twinL1 = Find(twin, 1, RunConfig.TypeBattle);
            twin.EnterNode(twinL1.Id);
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
            // ⑤ 第 2 层：普通战分叉，不重复第 1 层
            // =============================================================
            var available2 = run.AvailableNodes();
            report.Expect(available2.Count == 2, "第 2 层是 2 选 1 分叉", $"n={available2.Count}");
            bool noRepeat = true;
            foreach (RunNode n in available2)
                if (run.ResolveNodeLevel(n) == "level_t1_01_gnoll_sentry") noRepeat = false;
            report.Expect(noRepeat, "第 2 层两场都不重复第 1 层哨兵");
            RunNode l2 = Find(run, 2, RunConfig.TypeBattle);
            run.EnterNode(l2.Id);
            run.BattleFinished("win", 50);
            run.ClaimRewardGold();
            run.SkipRewardCards();
            run.LeaveReward();
            report.Expect(run.Hp == 50 && run.CurrentLayer == 2,
                "第 2 场后血量 50 带出、解锁第 3 层", $"hp={run.Hp} layer={run.CurrentLayer}");

            // =============================================================
            // ⑥ 第 3 层商店：6 张随机卡 / 稀有度标价 / 买牌 / 删牌 50
            // =============================================================
            RunNode shop3 = Find(run, 3, RunConfig.TypeShop);
            report.Expect(run.EnterNode(shop3.Id).Ok && run.Shop != null, "进入第 3 层营地商店");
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
            int goldBeforeBuy = run.Gold;
            int deckBeforeBuy = run.Deck.Count;
            int cheapSlot = CheapestAffordable(run, goldBeforeBuy - cfg.RemoveBase);
            report.Expect(cheapSlot >= 0, "商店里至少有一张买得起、且留得下删牌费的卡");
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
            report.Expect(run.Shop == null && run.CurrentLayer == 3, "离开商店 → 解锁第 4 层");

            // =============================================================
            // ⑦ 第 4 层精英：金币 [42,52]
            // =============================================================
            RunNode elite4 = Find(run, 4, RunConfig.TypeElite);
            report.Expect(elite4 != null && run.ResolveNodeLevel(elite4) == "level_t1_04_gnoll_chieftain",
                "第 4 层精英 = 豺狼人头目");
            run.EnterNode(elite4.Id);
            run.BattleFinished("win", 50);
            int g4 = run.PendingReward != null ? run.PendingReward.Gold : -1;
            report.Expect(g4 >= 42 && g4 <= 52, "精英战金币落在 [42,52]", $"gold={g4}");
            run.ClaimRewardGold();
            run.SkipRewardCards();
            run.LeaveReward();

            // =============================================================
            // ⑧ 第 5 层第二次商店：删牌价 50 → 75
            // =============================================================
            RunNode shop5 = Find(run, 5, RunConfig.TypeShop);
            run.EnterNode(shop5.Id);
            report.Expect(run.ShopRemovePrice == 75, "第二次进商店删牌价递增到 75", $"price={run.ShopRemovePrice}");
            int goldBeforeRemove2 = run.Gold;
            int deckBeforeRemove2 = run.Deck.Count;
            report.Expect(run.RemoveShopCard(0).Ok && run.Gold == goldBeforeRemove2 - 75 &&
                          run.Deck.Count == deckBeforeRemove2 - 1 && run.RemovedCards == 2,
                "第二次删牌扣 75 金并永久移除", $"gold={run.Gold}");
            run.LeaveShop();

            // =============================================================
            // ⑨ 第 6 层固定营火：回血 24 / 封顶 80
            // =============================================================
            RunNode fire6 = Find(run, 6, RunConfig.TypeCampfire);
            report.Expect(fire6 != null, "第 6 层固定战前营火");
            run.EnterNode(fire6.Id);
            report.Expect(run.CampfireHealAmount == 24, "营火休整 = RoundToInt(80 × 0.30) = 24",
                $"heal={run.CampfireHealAmount}");
            int hpBeforeRest = run.Hp;
            RunActionResult rest = run.RestAtCampfire();
            report.Expect(rest.Ok && rest.Amount == Math.Min(24, 80 - hpBeforeRest) && run.Hp == hpBeforeRest + rest.Amount,
                "休整按 24 回复（封顶 80）", $"hp={hpBeforeRest}->{run.Hp} +{rest.Amount}");
            report.Expect(!run.RestAtCampfire().Ok && !run.ForgeAtCampfire(0).Ok,
                "营火二选一：休整后不能再锻造 / 再休整");
            run.LeaveCampfire();
            report.Expect(run.CurrentLayer == 6, "离开营火 → 解锁第 7 层关底");

            // 回血封顶：70 血休整只回 10，最终严格 80（绝不溢出）。
            var capRun = RunState.Create(cfg, planning, levels, 13016);
            FastWin(capRun, RunConfig.TypeBattle, 70);
            FastWin(capRun, RunConfig.TypeBattle, 70);
            RunNode capFire = Find(capRun, 3, RunConfig.TypeCampfire);
            capRun.EnterNode(capFire.Id);
            RunActionResult capRest = capRun.RestAtCampfire();
            report.Expect(capRest.Ok && capRest.Amount == 10 && capRun.Hp == 80,
                "营火回血封顶：70 血只回 10，最终严格 80", $"hp={capRun.Hp} +{capRest.Amount}");

            // =============================================================
            // ⑩ 第 7 层 Boss → 长局胜利
            // =============================================================
            RunNode boss = Find(run, 7, RunConfig.TypeBoss);
            run.EnterNode(boss.Id);
            run.BattleFinished("win", 80);
            report.Expect(run.Finished && run.Victory && run.LayerReached == 7,
                "击败黑铁领主 → 征服第一层胜利", $"finished={run.Finished} layer={run.LayerReached}");
            report.Expect(run.EnemiesDefeated == 4, "本局击败敌人数 = 4（哨兵/普通/精英/Boss）",
                $"n={run.EnemiesDefeated}");

            // =============================================================
            // ⑪ 战败：血量归零 → 征途陨落
            // =============================================================
            var lost = RunState.Create(cfg, planning, levels, 13014);
            RunNode lostL1 = Find(lost, 1, RunConfig.TypeBattle);
            lost.EnterNode(lostL1.Id);
            lost.BattleFinished("lose", 0);
            report.Expect(lost.Finished && !lost.Victory && lost.Hp == 0 && lost.LayerReached == 1,
                "中途战败：血量归零 / 失败结算 / 到达层数 1", $"hp={lost.Hp} layer={lost.LayerReached}");

            // =============================================================
            // ⑫ 营火锻造：未升级牌永久转 +，并带进后续战斗
            // =============================================================
            var forgeRun = RunState.Create(cfg, planning, levels, 13015);
            FastWin(forgeRun, RunConfig.TypeBattle, 70);
            FastWin(forgeRun, RunConfig.TypeBattle, 70);
            RunNode forgeFire = Find(forgeRun, 3, RunConfig.TypeCampfire);
            forgeRun.EnterNode(forgeFire.Id);
            int forgeIndex = FirstUpgradable(forgeRun);
            string forgeId = forgeIndex >= 0 ? forgeRun.Deck[forgeIndex].CardId : "";
            report.Expect(forgeIndex >= 0 && forgeRun.ForgeAtCampfire(forgeIndex).Ok,
                "营火锻造：选一张未升级牌转为 + 版本", forgeId);
            report.Expect(forgeRun.Deck[forgeIndex].Upgraded &&
                          !forgeRun.DeckRows()[forgeIndex].CanUpgrade &&
                          !forgeRun.ForgeAtCampfire(forgeIndex).Ok,
                "锻造后永久变 +，不能再锻同一张 / 同一营火只能行动一次");
            List<DeckCardSpec> forgedDeck = forgeRun.BattleDeck();
            report.Expect(forgedDeck[forgeIndex].Upgraded,
                "持久牌组把 + 状态带进战斗牌组副本", $"upgraded={forgedDeck[forgeIndex].Upgraded}");

            // =============================================================
            // ⑬ 单场隔离：黏液清零 / 废除的建造牌战后回归
            // =============================================================
            var notesDeck = new List<string>();
            var battleBoard = BoardSession.Create(planning, units, shellDict, layoutDict, 5513, notesDeck, forgedDeck);
            battleBoard.BeginPlanning();
            report.Expect(CountZone(battleBoard.Match, forgeId, true) > 0,
                "战斗牌组里能找到已锻造的 + 牌", forgeId);
            report.Expect(CountZone(battleBoard.Match, "status_slime", null) == 0,
                "战斗开局没有临时牌（黏液）");

            int buildTile = battleBoard.Arena.TileAt(1, 0);
            battleBoard.Match.AddCp(30);
            CardInstance buildInst = battleBoard.Match.NewInstance("build_barracks", 1, false, false);
            battleBoard.Match.AddToHand(buildInst);
            report.Expect(battleBoard.PlaceBuild(buildInst.Token, buildTile) > 0,
                "战斗中打出一张建造牌（生命周期 = 废除）");
            report.Expect(CountZone(battleBoard.Match, "build_barracks", null) > 0 &&
                          battleBoard.Match.Exhaust.Count > 0,
                "建造牌真的进了废牌堆");
            battleBoard.Match.AddCardToDiscard("status_slime", 1);
            report.Expect(CountZone(battleBoard.Match, "status_slime", null) == 1,
                "敌方意图塞入黏液 → 只进战斗弃牌堆");

            var cleanBoard = BoardSession.Create(planning, units, shellDict, layoutDict, 5514, new List<string>(), forgedDeck);
            cleanBoard.BeginPlanning();
            report.Expect(CountZone(cleanBoard.Match, "status_slime", null) == 0,
                "下一场战斗：黏液自动清零、不污染持久牌组");
            report.Expect(CountZone(cleanBoard.Match, "build_barracks", null) > 0,
                "下一场战斗：已废除的建造牌正常回归牌组");
            report.Expect(CountZone(cleanBoard.Match, forgeId, true) > 0,
                "下一场战斗：锻造 + 状态仍在");
            report.Expect(forgeRun.Deck.Count == forgeRun.BattleDeck().Count && forgeRun.Deck.Count >= 1,
                "持久牌组本身没有被单场战斗改写", $"deck={forgeRun.Deck.Count}");

            return report;
        }

        // =================================================================
        // 小工具
        // =================================================================
        private static RunNode Find(RunState run, int layer, string type)
        {
            foreach (RunNode node in run.Nodes)
                if (node.Layer == layer && node.Type == type) return node;
            return null;
        }

        private static int CountLayer(RunState run, int layer, string type)
        {
            int n = 0;
            foreach (RunNode node in run.Nodes)
                if (node.Layer == layer && node.Type == type) n += 1;
            return n;
        }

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

        private static void FastWin(RunState run, string type, int hp)
        {
            RunNode node = null;
            foreach (RunNode candidate in run.AvailableNodes())
                if (candidate.Type == type) { node = candidate; break; }
            if (node == null) return;
            run.EnterNode(node.Id);
            run.BattleFinished("win", hp);
            run.ClaimRewardGold();
            run.SkipRewardCards();
            run.LeaveReward();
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
