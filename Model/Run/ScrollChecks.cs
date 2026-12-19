using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// BATON_15 卷轴守门员：5 种卷轴效果、3 槽上限、商店扣金、丢弃腾槽全部调用生产代码。
    /// 不在这里重推数值 —— 期望值来自 scrolls.json 与任务契约（2 / 3 / 2 / 3 / 3）。
    /// </summary>
    public static class ScrollChecks
    {
        public static CheckReport Run(
            RunConfig cfg,
            PlanningConfig planning,
            UnitCatalog units,
            StatusCatalog statuses,
            LevelSet levels,
            ScrollCatalog scrolls,
            EventCatalog events,
            IDictionary<string, object> shell,
            IDictionary<string, object> layout,
            EnemyCatalog enemies)
        {
            var report = new CheckReport();
            if (cfg == null || planning == null || units == null || levels == null || scrolls == null)
            {
                report.Fail("ScrollChecks：依赖数据缺失");
                return report;
            }

            var scrollErrors = scrolls.Validate();
            report.Expect(scrollErrors.Count == 0, "卷轴：scrolls.json 结构合法",
                scrollErrors.Count > 0 ? scrollErrors[0] : "");
            var expected = new Dictionary<string, (string effect, int amount)>(StringComparer.Ordinal)
            {
                { "scroll_strength", (ScrollEffects.Strength, 2) },
                { "scroll_iron_wall", (ScrollEffects.IronWall, 3) },
                { "scroll_haste", (ScrollEffects.Cp, 2) },
                { "scroll_draw", (ScrollEffects.Draw, 3) },
                { "scroll_vulnerable", (ScrollEffects.Fragile, 3) },
            };
            foreach (var pair in expected)
            {
                ScrollDef def = scrolls.Get(pair.Key);
                report.Expect(def != null && def.Effect == pair.Value.effect && def.Amount == pair.Value.amount,
                    $"卷轴：{pair.Key} = {pair.Value.effect} ×{pair.Value.amount}",
                    def == null ? "缺失" : $"{def.Effect} ×{def.Amount}");
            }
            bool poolOk = cfg.ScrollPool.Count == expected.Count;
            foreach (string id in cfg.ScrollPool)
                if (scrolls.Get(id) == null) poolOk = false;
            report.Expect(poolOk, "卷轴：run_config 掉落池 = 5 种已注册卷轴",
                $"pool={cfg.ScrollPool.Count}");

            LevelDef enemyLevel = null;
            if (levels != null)
            {
                foreach (LevelDef level in levels.Levels)
                {
                    if (level.HasEnemies) { enemyLevel = level; break; }
                }
            }
            report.Expect(enemyLevel != null, "卷轴：至少有一关带敌人本体（易伤卷轴可验证）");

            var run = RunState.Create(cfg, planning, levels, scrolls, events, 15015);
            var notes = new List<string>();
            // CAMP_REFORGE_06A：正式 5 张牌组首轮即全入手（抽牌堆 0）；灵感卷轴要验「真的抽 3 张」，
            // 用 12 张扩充牌组夹具让抽牌堆有牌可抽。
            var scrollDeck = new List<DeckCardSpec>();
            for (int i = 0; i < 12; i++) scrollDeck.Add(new DeckCardSpec { CardId = "attack_infantry" });
            var board = BoardSession.Create(planning, units, shell, layout, 15015, notes, scrollDeck);
            board.BeginPlanning();
            var player = new PlayerBodyState(statuses);
            EnemyRun enemyRun = enemyLevel != null && enemies != null
                ? new EnemyRun(enemies, enemyLevel.Enemies, 15015, statuses)
                : null;

            // ---- 力量：本场 +2 ----
            run.GrantScroll("scroll_strength");
            var strengthRes = run.UseScroll(0, board.Match, player, enemyRun, true);
            report.Expect(strengthRes.Ok && player.Statuses.Get("strength") == 2 && run.Scrolls.Count == 0,
                "卷轴：力量卷轴 → 玩家本体 +2 力量并销毁",
                $"ok={strengthRes.Ok} stacks={player.Statuses.Get("strength")}");

            // ---- 铁壁：本回合全军 +3 护甲 ----
            run.GrantScroll("scroll_iron_wall");
            var wallRes = run.UseScroll(0, board.Match, player, enemyRun, true);
            report.Expect(wallRes.Ok && player.Statuses.Get("iron_wall") == 3 && run.Scrolls.Count == 0,
                "卷轴：铁壁卷轴 → 玩家本体 +3 铁壁（本回合护甲）",
                $"ok={wallRes.Ok} stacks={player.Statuses.Get("iron_wall")}");

            // ---- 急行：+2 CP（允许当回合超上限）----
            int cpBefore = board.Match.Cp;
            run.GrantScroll("scroll_haste");
            var cpRes = run.UseScroll(0, board.Match, player, enemyRun, true);
            report.Expect(cpRes.Ok && board.Match.Cp == cpBefore + 2,
                "卷轴：急行卷轴 → 立刻 +2 CP",
                $"cp={cpBefore}->{board.Match.Cp}");

            // ---- 灵感：抽 3 张 ----
            int handBefore = board.Match.Hand.Count;
            run.GrantScroll("scroll_draw");
            var drawRes = run.UseScroll(0, board.Match, player, enemyRun, true);
            report.Expect(drawRes.Ok && board.Match.Hand.Count == handBefore + 3 && drawRes.Amount == 3,
                "卷轴：灵感卷轴 → 立刻抽 3 张",
                $"hand={handBefore}->{board.Match.Hand.Count}");

            // ---- 破甲：全体敌人 3 回合脆弱 ----
            run.GrantScroll("scroll_vulnerable");
            var vulRes = run.UseScroll(0, board.Match, player, enemyRun, true);
            bool allVulnerable = enemyRun != null && enemyRun.Bodies.Count > 0;
            if (enemyRun != null)
            {
                foreach (EnemyBodyState body in enemyRun.Bodies)
                    if (body.Statuses == null || body.Statuses.Get("fragile") != 3) allVulnerable = false;
            }
            report.Expect(vulRes.Ok && allVulnerable,
                "卷轴：破甲卷轴 → 所有敌人本体 3 回合脆弱",
                $"ok={vulRes.Ok} bodies={enemyRun?.Bodies.Count ?? 0}");

            // ---- 非规划期禁用 + 不吞卷轴 ----
            run.GrantScroll("scroll_strength");
            var blocked = run.UseScroll(0, board.Match, player, enemyRun, false);
            report.Expect(!blocked.Ok && blocked.Reason == "not_planning" && run.Scrolls.Count == 1,
                "卷轴：执行阶段点击被拒，且卷轴不消失", blocked.Reason);

            // ---- 3 槽上限 / 丢弃腾槽 ----
            run.Scrolls.Clear();
            report.Expect(run.GrantScroll("scroll_strength") && run.GrantScroll("scroll_iron_wall") &&
                          run.GrantScroll("scroll_haste"),
                "卷轴：3 个空槽全部可装入");
            report.Expect(!run.GrantScroll("scroll_draw") && run.Scrolls.Count == 3,
                "卷轴：第 4 卷被 3 槽上限拦截");
            string discarded = run.DiscardScroll(1);
            report.Expect(discarded == "scroll_iron_wall" && run.Scrolls.Count == 2 &&
                          run.GrantScroll("scroll_draw") && run.Scrolls.Count == 3,
                "卷轴：丢弃中间槽腾位后可再装入", discarded);

            // ---- 商店卷轴货架：2~3 卷 / 50~65 ±10% / 扣金 / 满槽不扣金 ----
            var shopRun = RunState.Create(cfg, planning, levels, scrolls, events, 15016);
            RunNode shopNode = RunNavigator.NavigateTo(shopRun, n => n.Type == RunConfig.TypeShop);
            report.Expect(shopNode != null && shopRun.Shop != null, "卷轴：无战斗直达商店节点",
                shopNode != null ? $"layer={shopNode.Layer}" : "不可达");
            if (shopRun.Shop != null)
            {
                int shelf = shopRun.Shop.Scrolls.Count;
                report.Expect(shelf >= 2 && shelf <= 3, "卷轴：商店货架陈列 2~3 卷", $"n={shelf}");
                bool priceOk = true;
                bool unique = true;
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (RunShopScroll row in shopRun.Shop.Scrolls)
                {
                    int lo = (int)Math.Round(50 * 0.9, MidpointRounding.AwayFromZero);
                    int hi = (int)Math.Round(65 * 1.1, MidpointRounding.AwayFromZero);
                    if (row.Price < lo || row.Price > hi) priceOk = false;
                    if (!seen.Add(row.ScrollId)) unique = false;
                }
                report.Expect(priceOk, "卷轴：每卷标价 = 50~65 × [0.9,1.1] 后取整", $"n={shelf}");
                report.Expect(unique, "卷轴：同店不重复陈列同一种卷轴");

                int goldBeforeScroll = shopRun.Gold;
                var buy = shopRun.BuyShopScroll(0);
                report.Expect(buy.Ok && shopRun.Scrolls.Count == 1 &&
                              shopRun.Gold == goldBeforeScroll - buy.Price &&
                              shopRun.Shop.Scrolls[0].Sold,
                    "卷轴：买卷扣金、入顶栏槽、标记售罄", $"price={buy.Price} gold={shopRun.Gold}");
                report.Expect(!shopRun.BuyShopScroll(0).Ok, "卷轴：售罄的卷轴不能重复购买");

                if (shopRun.Shop.Scrolls.Count > 1 && !shopRun.Shop.Scrolls[1].Sold)
                {
                    shopRun.GrantScroll("scroll_strength");
                    shopRun.GrantScroll("scroll_iron_wall");
                    int goldBefore = shopRun.Gold;
                    var full = shopRun.BuyShopScroll(1);
                    report.Expect(!full.Ok && full.Reason == "scroll_slots_full" &&
                                  shopRun.Gold == goldBefore && shopRun.Scrolls.Count == 3,
                        "卷轴：槽满时买卷被拒，且一分钱不扣", full.Reason);
                }
            }

            report.Pass($"卷轴：5 种效果 / 3 槽 / 丢弃 / 商店买卖全部通过（{scrolls.All.Count} 种已注册）");
            return report;
        }
    }
}
