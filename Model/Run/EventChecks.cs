using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// BATON_15 随机事件守门员：5 个事件 × 全部选项分支都走真实 RunState.ChooseEventOption。
    /// 需要挑牌的选项先验 "need_card" 拒绝，再带牌组下标重试；结算后必须能继续前进。
    /// </summary>
    public static class EventChecks
    {
        private const int SeedStart = 16000;
        private const int SeedTries = 160;

        public static CheckReport Run(
            RunConfig cfg,
            PlanningConfig planning,
            LevelSet levels,
            ScrollCatalog scrolls,
            EventCatalog events)
        {
            var report = new CheckReport();
            if (cfg == null || planning == null || levels == null || scrolls == null || events == null)
            {
                report.Fail("EventChecks：依赖数据缺失");
                return report;
            }
            var errors = events.Validate(scrolls);
            report.Expect(errors.Count == 0, "随机事件：events.json 结构合法",
                errors.Count > 0 ? errors[0] : "");
            report.Expect(events.All.Count >= 5, "随机事件：第一层 5 个事件全部就位",
                $"n={events.All.Count}");

            string[] required =
            {
                "event_blacksmith", "event_caravan", "event_altar", "event_scout", "event_moonwell",
            };
            foreach (string id in required)
                report.Expect(events.Get(id) != null, "随机事件：存在 " + id);

            foreach (string eventId in required)
            {
                EventDef def = events.Get(eventId);
                if (def == null) continue;
                int seed = FindSeedWithEvent(cfg, planning, levels, scrolls, events, eventId);
                if (seed < 0)
                {
                    report.Fail($"随机事件：{eventId} 在 {SeedTries} 个 seed 里都没出现在地图上");
                    continue;
                }
                for (int optionIndex = 0; optionIndex < def.Options.Count; optionIndex++)
                {
                    EventOptionDef opt = def.Options[optionIndex];
                    CheckOption(report, cfg, planning, levels, scrolls, events, seed, eventId, optionIndex, opt);
                }
            }

            // BATON_06B：legacy 卡牌升级选项（upgrade_card / random_upgrade_card）已退出正式流程。
            bool activeUpgrade = false;
            int retiredTotal = 0;
            foreach (EventDef def in events.All)
            {
                retiredTotal += def.RetiredOptions.Count;
                foreach (EventOptionDef opt in def.Options)
                    if (opt.IsLegacyCardUpgrade) activeUpgrade = true;
            }
            EventDef smith = events.Get("event_blacksmith");
            EventDef well = events.Get("event_moonwell");
            bool smithOk = smith != null && smith.RetiredOptions.Count == 1 &&
                           smith.RetiredOptions[0].Id == "forge" && smith.RetiredOptions[0].UpgradeCard &&
                           smith.Options.Count == 2 && smith.Options[0].Id == "scrap" && smith.Options[1].Id == "leave";
            bool wellOk = well != null && well.RetiredOptions.Count == 1 &&
                          well.RetiredOptions[0].Id == "gaze" && well.RetiredOptions[0].RandomUpgradeCard &&
                          well.Options.Count == 2 && well.Options[0].Id == "drink" && well.Options[1].Id == "bottle";
            report.Expect(!activeUpgrade && retiredTotal == 2 && smithOk && wellOk,
                "随机事件：正式选项零卡牌升级（owner 铁匠铺·锻造 / 月井·凝视 退役到 RetiredOptions，legacy 字段保留）",
                $"activeUpgrade={activeUpgrade} retired={retiredTotal} smith={smithOk} well={wellOk}");

            // 槽满时买补给必须被拦截，且不扣金币。
            CheckScrollFullGuard(report, cfg, planning, levels, scrolls, events, "event_caravan");

            report.Pass($"随机事件：{required.Length} 个事件 / {CountOptions(events)} 个选项分支全部可结算");
            return report;
        }

        // =====================================================================
        // 单个选项
        // =====================================================================
        private static void CheckOption(
            CheckReport report, RunConfig cfg, PlanningConfig planning, LevelSet levels,
            ScrollCatalog scrolls, EventCatalog events, int seed, string eventId,
            int optionIndex, EventOptionDef opt)
        {
            var run = RunState.Create(cfg, planning, levels, scrolls, events, seed);
            RunNode node = EnterEvent(run, eventId);
            if (node == null)
            {
                report.Fail($"随机事件：{eventId}/{opt.Id} 无法进入事件节点");
                return;
            }
            int deckBefore = run.Deck.Count;
            int goldBefore = run.Gold;
            int hpBefore = run.Hp;
            int maxHpBefore = run.MaxHp;
            int scrollsBefore = run.Scrolls.Count;
            int upgradedBefore = CountUpgraded(run);
            int deckIndex = PickDeckIndex(run, opt);

            if (opt.NeedsCardPick)
            {
                var need = run.ChooseEventOption(optionIndex, -1);
                if (need.Ok || need.Reason != "need_card" || run.Event.Resolved ||
                    run.Gold != goldBefore || run.Hp != hpBefore || run.Deck.Count != deckBefore)
                {
                    report.Fail($"随机事件：{eventId}/{opt.Id} 未选牌时应拒绝且 0 状态变化 " +
                                $"reason={need.Reason}");
                    return;
                }
            }

            var res = run.ChooseEventOption(optionIndex, deckIndex);
            if (!res.Ok)
            {
                report.Fail($"随机事件：{eventId}/{opt.Id} 结算失败 reason={res.Reason} " +
                            $"actual={run.Event?.EventId} opt={opt.Id}#{optionIndex}");
                return;
            }
            bool resolved = run.Event != null && run.Event.Resolved &&
                            !string.IsNullOrEmpty(run.Event.ResultKey);
            report.Expect(resolved, $"随机事件：{eventId}/{opt.Id} 立即结算并产出结果文案",
                run.Event != null ? run.Event.ResultKey : "no_event");

            // ---- 每个选项的专属断言 ----
            switch (eventId + "/" + opt.Id)
            {
                case "event_blacksmith/scrap":
                    report.Expect(run.Gold == goldBefore + 35,
                        "随机事件：铁匠铺·搜刮废料 = +35 金", $"gold={goldBefore}->{run.Gold}");
                    break;
                case "event_caravan/buy":
                    report.Expect(run.Gold == goldBefore - 40 && run.Scrolls.Count == scrollsBefore + 1,
                        "随机事件：商队·购买补给 = 扣 40 金 + 随机卷轴",
                        $"gold={goldBefore}->{run.Gold} scrolls={run.Scrolls.Count}");
                    break;
                case "event_caravan/escort":
                    report.Expect(run.Hp == hpBefore - 5 && run.Deck.Count == deckBefore + 1 &&
                                  IsUncommonOrRare(run, run.Deck[run.Deck.Count - 1].CardId),
                        "随机事件：商队·护送 = 扣 5 血 + 罕见或稀有卡",
                        $"deck={deckBefore}->{run.Deck.Count}");
                    break;
                case "event_altar/blood":
                    report.Expect(run.MaxHp == maxHpBefore + 8 && run.Hp == Math.Min(run.MaxHp, hpBefore - 10 + 8),
                        "随机事件：祭坛·献血 = 扣 10 血 + 最大生命 +8 + 回复 8",
                        $"hp={hpBefore}->{run.Hp} max={maxHpBefore}->{run.MaxHp}");
                    break;
                case "event_altar/cleanse":
                    report.Expect(run.Gold == goldBefore - 35 && run.Deck.Count == deckBefore - 1 &&
                                  run.RemovedCards >= 1,
                        "随机事件：祭坛·净化 = 扣 35 金 + 永久移除 1 张牌",
                        $"gold={goldBefore}->{run.Gold} deck={deckBefore}->{run.Deck.Count}");
                    break;
                case "event_scout/rescue":
                    report.Expect(run.Hp == hpBefore - 6 && run.Gold == goldBefore + 55 &&
                                  run.Scrolls.Count == scrollsBefore + 1,
                        "随机事件：斥候·拔刀相助 = 扣 6 血 + 55 金 + 1 卷轴",
                        $"gold={goldBefore}->{run.Gold} scrolls={run.Scrolls.Count}");
                    break;
                case "event_scout/food":
                    report.Expect(run.Gold == goldBefore - 25 && run.Deck.Count == deckBefore + 1 &&
                                  IsStrategyCard(run, run.Deck[run.Deck.Count - 1].CardId),
                        "随机事件：斥候·赠予干粮 = 扣 25 金 + 1 张策略牌",
                        $"deck={deckBefore}->{run.Deck.Count}");
                    break;
                case "event_moonwell/drink":
                    report.Expect(run.Hp == Math.Min(run.MaxHp, hpBefore + 20),
                        "随机事件：月井·畅饮 = 回复 20（封顶）", $"hp={hpBefore}->{run.Hp}");
                    break;
                case "event_moonwell/bottle":
                    bool bottleOk = run.Scrolls.Count == scrollsBefore + 1;
                    string got = run.Event != null ? run.Event.ResultScrollId : "";
                    if (bottleOk && got != "scroll_iron_wall" && got != "scroll_strength") bottleOk = false;
                    report.Expect(bottleOk, "随机事件：月井·装瓶 = 铁壁或力量卷轴", got);
                    break;
                default:
                    report.Expect(run.Hp == hpBefore && run.Gold == goldBefore &&
                                  run.Deck.Count == deckBefore && run.Scrolls.Count == scrollsBefore,
                        $"随机事件：{eventId}/{opt.Id} 无事发生", "state unchanged");
                    break;
            }

            report.Expect(CountUpgraded(run) == upgradedBefore,
                $"随机事件：{eventId}/{opt.Id} 结算后不产生任何卡牌升级",
                $"upgraded={upgradedBefore}->{CountUpgraded(run)}");

            // 继续前进：事件节点必须完成，并解锁下一层。
            int layer = node.Layer;
            run.LeaveEvent();
            report.Expect(run.Event == null && run.ActiveNodeId == -1 && run.LastNodeId == node.Id &&
                          run.CurrentLayer == layer,
                $"随机事件：{eventId}/{opt.Id} 点继续前进 → 回到大地图",
                $"layer={run.CurrentLayer} last={run.LastNodeId}");
        }

        // =====================================================================
        // 卷轴槽满拦截
        // =====================================================================
        private static void CheckScrollFullGuard(
            CheckReport report, RunConfig cfg, PlanningConfig planning, LevelSet levels,
            ScrollCatalog scrolls, EventCatalog events, string eventId)
        {
            int seed = FindSeedWithEvent(cfg, planning, levels, scrolls, events, eventId);
            if (seed < 0)
            {
                report.Fail("随机事件：卷轴槽满分支找不到商队");
                return;
            }
            var run = RunState.Create(cfg, planning, levels, scrolls, events, seed);
            RunNode node = EnterEvent(run, eventId);
            if (node == null)
            {
                report.Fail("随机事件：卷轴槽满分支无法进入商队");
                return;
            }
            EventDef def = events.Get(eventId);
            int index = -1;
            for (int i = 0; i < def.Options.Count; i++)
                if (def.Options[i].Id == "buy") index = i;
            if (index < 0) return;
            run.GrantScroll("scroll_strength");
            run.GrantScroll("scroll_iron_wall");
            run.GrantScroll("scroll_haste");
            int goldBefore = run.Gold;
            var res = run.ChooseEventOption(index);
            report.Expect(!res.Ok && res.Reason == "scroll_slots_full" &&
                          run.Gold == goldBefore && !run.Event.Resolved,
                "随机事件：卷轴槽满时买补给被拒，且不扣金币", res.Reason);
        }

        // =====================================================================
        // 导航 / 查询
        // =====================================================================
        private static int FindSeedWithEvent(RunConfig cfg, PlanningConfig planning, LevelSet levels,
            ScrollCatalog scrolls, EventCatalog events, string eventId)
        {
            for (int i = 0; i < SeedTries; i++)
            {
                int seed = SeedStart + i;
                var run = RunState.Create(cfg, planning, levels, scrolls, events, seed);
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
                if (node.Type == RunConfig.TypeEvent && node.EventId == eventId)
                {
                    target = node;
                    break;
                }
            }
            if (target == null) return null;
            int targetId = target.Id;
            RunNode entered = RunNavigator.NavigateTo(run, n => n.Id == targetId);
            if (entered == null || run.Event == null) return null;
            return entered;
        }

        private static int PickDeckIndex(RunState run, EventOptionDef opt)
        {
            if (opt.UpgradeCard)
            {
                List<RunDeckRow> rows = run.DeckRows();
                foreach (RunDeckRow row in rows)
                    if (row.CanUpgrade) return row.Index;
            }
            return 0;
        }

        private static int CountUpgraded(RunState run)
        {
            int n = 0;
            foreach (RunCard card in run.Deck) if (card.Upgraded) n += 1;
            return n;
        }

        private static bool IsUncommonOrRare(RunState run, string cardId)
        {
            CardDef def = run.CardDefFor(cardId);
            if (def == null) return false;
            string rarity = def.RarityOf(false);
            return rarity == CardRarities.Uncommon || rarity == CardRarities.Rare;
        }

        private static bool IsStrategyCard(RunState run, string cardId)
        {
            CardDef def = run.CardDefFor(cardId);
            return def != null && def.CardType == "strategy";
        }

        private static int CountOptions(EventCatalog events)
        {
            int n = 0;
            foreach (EventDef def in events.All) n += def.Options.Count;
            return n;
        }
    }
}
