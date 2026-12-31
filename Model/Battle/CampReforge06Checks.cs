using System;
using System.Collections.Generic;
using System.Linq;

namespace WarIsland.Model
{
    /// <summary>
    /// CAMP_REFORGE_06A 正式初始牌组与牌堆循环验收（N01~N11，已按 BATON_08 统一卡牌经济迁移）：
    /// 5CP / 首轮抽 5 / 后续每轮抽 5 / 上限 10 / 保留普通手牌 / 8 张初始牌组（含 4 张建筑牌）。
    /// </summary>
    public static class CampReforge06Checks
    {
        private static readonly int A1 = Grid9Topology.TileOf("A1");
        private static readonly int A2 = Grid9Topology.TileOf("A2");

        private sealed class Ctx
        {
            public UnitCatalog Units;
            public CombatRules Rules;
            public PlanningConfig Cfg;
            public IDictionary<string, object> PlanningDict;
            public IDictionary<string, object> ShellDict;
            public IDictionary<string, object> LayoutDict;
        }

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
            PlanningConfig cfg = PlanningConfig.FromDict(planningDict, units, notes);
            var ctx = new Ctx
            {
                Units = units, Rules = rules, Cfg = cfg, PlanningDict = planningDict,
                ShellDict = shellDict, LayoutDict = layoutDict,
            };
            N01(report, ctx);
            N02(report, ctx);
            N03(report, ctx);
            N04(report, ctx);
            N05(report, ctx);
            N06(report, ctx);
            N07(report, ctx);
            N08(report, ctx);
            N09(report, ctx);
            N10(report, ctx);
            N11(report, ctx);
            _ = levelsDict; _ = encounterDict; _ = statusDict; _ = tuningDict; _ = levelId;
            return report;
        }

        private static void N01(CheckReport r, Ctx ctx)
        {
            PlanningConfig cfg = ctx.Cfg;
            List<string> deck = cfg.MakeDeck();
            int ai = deck.Count(x => x == "attack_infantry");
            int def = deck.Count(x => x == "defense_watchtower");
            int cry = deck.Count(x => x == "general_war_cry");
            int bar = deck.Count(x => x == "build_barracks");
            int farm = deck.Count(x => x == "build_farm");
            int lumber = deck.Count(x => x == "build_lumber_mill");
            int tower = deck.Count(x => x == "build_watchtower");
            List<string> errors = cfg.Validate(ctx.Units);
            r.Expect(cfg.OpeningDraw == 5 && cfg.RoundDraw == 5 && cfg.MaxHand == 10
                    && cfg.RetainUnusedNormalCards && !cfg.ManualDiscard,
                "[N01] 数据口径：opening_draw=5 / round_draw=5 / max=10 / 保留普通手牌=true / 手动弃牌=false",
                $"open={cfg.OpeningDraw} round={cfg.RoundDraw} max={cfg.MaxHand} keep={cfg.RetainUnusedNormalCards}");
            r.Expect(deck.Count == 8 && ai == 2 && def == 1 && cry == 1 && bar == 2 && farm == 1 && lumber == 1 && tower == 0
                    && errors.Count == 0,
                "[N01][09A] 正式初始牌组 8 张 = 兵营×2 + 农场×1 + 伐木场×1 + 训练×2 + 防守×1 + 战吼×1（哨塔=0）；数据校验 0 错误",
                $"deck={deck.Count} 建{bar}+{farm}+{lumber}(哨{tower}) 训{ai}/防{def}/吼{cry} errors={errors.Count}");
            r.Expect(cfg.Cards["build_barracks"].CostCp == 2 && cfg.Cards["build_farm"].CostCp == 1
                    && cfg.Cards["build_lumber_mill"].CostCp == 1
                    && cfg.Cards["build_barracks"].Lifecycle == CardLifecycles.Normal,
                "[N01] 建筑牌费用 / 生命周期：兵营 2CP、农场/伐木 1CP、lifecycle=normal",
                $"bar={cfg.Cards["build_barracks"].CostCp} farm={cfg.Cards["build_farm"].CostCp}");
        }

        private static void N02(CheckReport r, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026122901);
            r.Expect(b.Match.Hand.Count == 5 && b.Match.HandSources.Count == 5
                    && b.Match.HandSources.All(s => s == "draw"),
                "[N02] 新遭遇首轮抽 5 张（来源全为 draw，真随机洗牌）",
                $"hand={b.Match.Hand.Count} src={string.Join(",", b.Match.HandSources)}");
            // 不同种子产生不同起手（无固定起手脚本）
            var orders = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < 12; i++)
            {
                BoardSession x = NewBoard(ctx, 2026122910 + i);
                orders.Add(string.Join(",", x.Match.Hand.Select(c => c.Serial)));
            }
            r.Expect(orders.Count > 1, "[N02] 12 个种子出现多种抽牌顺序（无固定起手脚本）", $"orders={orders.Count}");
        }

        private static void N03(CheckReport r, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026122920);
            CardInstance train = b.Match.NewInstance("attack_infantry", 1, false, false);
            CardInstance cry = b.Match.NewInstance("general_war_cry", 1, false, false);
            b.Match.AddToHand(train);
            b.Match.AddToHand(cry);
            int handBefore = b.Match.Hand.Count;
            PlayResult pTrain = b.PlayAt(train.Token, A2);
            bool trainOk = pTrain.Ok && b.Match.Discard.Contains(train);
            // 战吼是 exhaust 牌（非 build）：打出进消耗堆
            PlayResult pCry = b.PlayAt(cry.Token, 0);
            bool cryOk = pCry.Ok && b.Match.Exhaust.Any(c => c.DefId == "general_war_cry") && !b.Match.Discard.Any(c => c.DefId == "general_war_cry");
            r.Expect(trainOk || pTrain.Reason == TargetReasons.NotStrategyTile,
                "[N03] 建筑牌/策略牌出牌链路可走（训练牌需落点）", $"train={pTrain.Ok}/{pTrain.Reason}");
            r.Expect(cryOk, "[N03] 战吼（general/exhaust）打出后进入消耗堆",
                $"ok={pCry.Ok} exh={b.Match.Exhaust.Contains(cry)}");
            // 保留：未打出的普通牌不进弃牌堆
            int handAfterEnd = b.Match.Hand.Count;
            b.EndPlanning();
            r.Expect(b.Match.Hand.Count == handAfterEnd,
                "[N03] 结束规划：未打出的普通手牌跨轮保留（不弃手）", $"hand={b.Match.Hand.Count}");
            _ = handBefore;
        }

        private static void N04(CheckReport r, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026122930);
            List<int> serials = b.Match.Hand.Select(c => c.Serial).ToList();
            b.EndPlanning();
            b.BeginPlanning();
            bool kept = b.Match.Hand.Count == 8 && b.Match.DrawPile.Count == 0
                && serials.All(s => b.Match.Hand.Any(c => c.Serial == s));
            r.Expect(kept, "[N04] 五张全部不用：下轮保留原五张 + 抽完抽牌堆剩余 3 张（共 8），不凭空生成",
                $"hand={b.Match.Hand.Count} draw={b.Match.DrawPile.Count}");
        }

        private static void N05(CheckReport r, Ctx ctx)
        {
            var deck = new List<DeckCardSpec>();
            for (int i = 0; i < 10; i++) deck.Add(new DeckCardSpec { CardId = "attack_infantry" });
            BoardSession b = NewBoard(ctx, 2026122940, deck);
            r.Expect(b.Match.Hand.Count == 5 && b.Match.DrawPile.Count == 5,
                "[N05] 扩充 10 张牌组：首轮手牌 5 / 抽牌堆剩 5", $"hand={b.Match.Hand.Count} draw={b.Match.DrawPile.Count}");
            b.EndPlanning();
            b.BeginPlanning();
            r.Expect(b.Match.Hand.Count == 10 && b.Match.DrawPile.Count == 0,
                "[N05] round_draw=5：第 2 轮再抽 5 张（手牌 10、抽牌堆 0）",
                $"hand={b.Match.Hand.Count} draw={b.Match.DrawPile.Count}");
        }

        private static void N06(CheckReport r, Ctx ctx)
        {
            var deck = new List<DeckCardSpec>();
            for (int i = 0; i < 12; i++) deck.Add(new DeckCardSpec { CardId = "attack_infantry" });
            BoardSession b = NewBoard(ctx, 2026122950, deck);
            b.EndPlanning();
            b.BeginPlanning();
            int hand2 = b.Match.Hand.Count;
            int draw2 = b.Match.DrawPile.Count;
            b.EndPlanning();
            b.BeginPlanning();
            r.Expect(hand2 == 10 && draw2 == 2 && b.Match.Hand.Count == 10 && b.Match.DrawPile.Count == 2,
                "[N06] 手牌上限 10：满手后不再抽、不吞牌、牌堆总量守恒",
                $"round2 hand={hand2} draw={draw2} round3 hand={b.Match.Hand.Count} draw={b.Match.DrawPile.Count}");
        }

        private static void N07(CheckReport r, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026122960);
            CardInstance free = b.Match.NewInstance("build_barracks", 2, true, true, true);
            b.Match.AddToHand(free);
            r.Expect(b.Match.CostOf(free) == 0, "[N07] 三合一免费牌费用 0", $"cost={b.Match.CostOf(free)}");
            b.EndPlanning();
            r.Expect(!free.FreeThisTurn && !free.FromMerge && free.Upgraded
                    && b.Match.CostOf(free) == b.Cfg.CostForStar(2, 2),
                "[N07] 结束规划清理免费/临时标记，保留永久升级；费用恢复为高星牌正常费用",
                $"free={free.FreeThisTurn} merge={free.FromMerge} cost={b.Match.CostOf(free)}");
        }

        private static void N08(CheckReport r, Ctx ctx)
        {
            // ethereal 卡结束规划进消耗堆；exhaust 卡与普通牌行为不变
            PlanningConfig cfg = PlanningConfig.FromDict(ctx.PlanningDict, ctx.Units, new List<string>());
            cfg.Cards["attack_infantry"].Ethereal = true;
            BoardSession b = BoardSession.Create(cfg, ctx.Units, ctx.ShellDict, ctx.LayoutDict, 2026122970, new List<string>());
            b.BeginPlanning();
            CardInstance eth = b.Match.NewInstance("attack_infantry", 1, false, false);
            b.Match.AddToHand(eth);
            b.EndPlanning();
            r.Expect(b.Match.Exhaust.Contains(eth) && !b.Match.Hand.Contains(eth),
                "[N08] 虚无(ethereal) 牌结束规划仍在手 → 移入消耗堆",
                $"exh={b.Match.Exhaust.Contains(eth)} hand={b.Match.Hand.Contains(eth)}");
        }

        private static void N09(CheckReport r, Ctx ctx)
        {
            // 同一牌组通过 BoardSession.Create 传入 vs 默认 MakeDeck：首轮 5 张构成一致（同序同种子）
            List<DeckCardSpec> deck = ctx.Cfg.MakeDeck().Select(id => new DeckCardSpec { CardId = id }).ToList();
            BoardSession a = BoardSession.Create(ctx.Cfg, ctx.Units, ctx.ShellDict, ctx.LayoutDict, 2026122980, new List<string>());
            BoardSession b = BoardSession.Create(ctx.Cfg, ctx.Units, ctx.ShellDict, ctx.LayoutDict, 2026122980, new List<string>(), deck);
            a.BeginPlanning();
            b.BeginPlanning();
            bool same = a.Match.Hand.Count == 5 && b.Match.Hand.Count == 5
                && a.Match.Hand.Select(c => c.DefId).SequenceEqual(b.Match.Hand.Select(c => c.DefId));
            r.Expect(same, "[N09] 默认牌组与显式持久牌组（同种子）首轮手牌完全同构",
                $"a=[{string.Join(",", a.Match.Hand.Select(c => c.DefId))}] b=[{string.Join(",", b.Match.Hand.Select(c => c.DefId))}]");
        }

        private static void N10(CheckReport r, Ctx ctx)
        {
            // 过渡测试营地 + 建筑牌三态 + 训练/行动回归
            PlanningConfig testCfg = PlanningConfig.FromDict(
                TestLayouts.WithTransitionCamp(ctx.PlanningDict), ctx.Units, new List<string>());
            BoardSession b = BoardSession.Create(testCfg, ctx.Units, ctx.ShellDict, ctx.LayoutDict, 2026122990, new List<string>());
            b.BeginPlanning();
            int barracks = Grid9Topology.TileOf("A2");
            BoardBuilding bb = b.BuildingAt(barracks);
            CardInstance card = b.Match.NewInstance("build_barracks", 1, false, false);
            b.Match.AddToHand(card);
            int cpBefore = b.Match.Cp;
            bool up = b.PlaceBuild(card.Token, barracks) == barracks;
            r.Expect(bb != null && up && bb.Star == 2 && b.Match.Cp == cpBefore - 2
                    && b.Match.Discard.Any(c => c.DefId == "build_barracks"),
                "[N10] 测试初态 A2 兵营 + 建筑牌升星：★1→★2 / 扣 2CP / 卡进弃牌堆",
                $"star={bb?.Star} cp={b.Match.Cp} discard={b.Match.Discard.Count}");
            CardInstance farmCard = b.Match.NewInstance("build_farm", 1, false, false);
            b.Match.AddToHand(farmCard);
            int placed = b.PlaceBuild(farmCard.Token, A1);
            r.Expect(placed == A1 && b.BuildingAt(A1)?.DefId == "farm" && b.BuildingAt(A1)?.ActionsLeft == 1,
                "[N10] 建筑牌空位落子：A1 新建 1★ 农场 + 1 行动", $"tile={placed}");
        }

        private static void N11(CheckReport r, Ctx ctx)
        {
            bool positive = ctx.Cfg.Validate(ctx.Units).Count == 0;
            var alternate = TestLayouts.CloneDict(ctx.PlanningDict);
            JVal.Dict(alternate, "hand")["retain_unused_normal_cards"] = false;
            var discardConfig = PlanningConfig.FromDict(alternate, ctx.Units, new List<string>());
            bool retainAllowed = ctx.Cfg.RetainUnusedNormalCards && !discardConfig.RetainUnusedNormalCards
                && discardConfig.Validate(ctx.Units).Count == 0;
            bool manualReject = ValidateRejects(ctx, root => JVal.Dict(root, "hand")["manual_discard"] = true, "manual_discard");
            bool openZeroReject = ValidateRejects(ctx, root => JVal.Dict(root, "hand")["opening_draw"] = 0, "hand 配置非法");
            bool roundZeroReject = ValidateRejects(ctx, root => JVal.Dict(root, "hand")["round_draw"] = 0, "hand 配置非法");
            bool deckSizeReject = ValidateRejects(ctx, root => JVal.Dict(root, "deck")["size"] = 12, "deck.size");
            // BATON_08：建造牌进初始牌组不再被拒（反向验证旧硬门已拆除）
            bool buildAllowed = !ValidateRejects(ctx, root => SetCardCount(root, "build_barracks", 3), "普通建造牌不得进入正式初始牌组");
            r.Expect(positive && retainAllowed && manualReject && openZeroReject && roundZeroReject
                    && deckSizeReject && buildAllowed,
                "[N11] 正式保留开启，副本允许关闭；manual_discard=true / opening_draw=0 / round_draw=0 / deck.size 不一致被拒；建造牌进初始牌组放行",
                $"pos={positive} retainAllowed={retainAllowed} manual={manualReject} open0={openZeroReject} round0={roundZeroReject} deck={deckSizeReject} buildAllowed={buildAllowed}");
        }

        private static BoardSession NewBoard(Ctx ctx, int seed, IReadOnlyList<DeckCardSpec> deck = null)
        {
            BoardSession b = BoardSession.Create(ctx.Cfg, ctx.Units, ctx.ShellDict, ctx.LayoutDict, seed, new List<string>(), deck);
            b.BeginPlanning();
            return b;
        }

        private static bool ValidateRejects(Ctx ctx, Action<IDictionary<string, object>> mutate, string keyword)
        {
            IDictionary<string, object> copy = TestLayouts.CloneDict(ctx.PlanningDict);
            mutate(copy);
            PlanningConfig cfg = PlanningConfig.FromDict(copy, ctx.Units, new List<string>());
            return cfg.Validate(ctx.Units).Any(e => e.Contains(keyword, StringComparison.Ordinal));
        }

        private static void SetCardCount(IDictionary<string, object> root, string cardId, int count)
        {
            List<object> cards = JVal.List(root, "cards");
            if (cards == null) return;
            foreach (object o in cards)
            {
                IDictionary<string, object> c = JVal.AsDict(o);
                if (c != null && JVal.Str(c, "id", "") == cardId) c["count"] = count;
            }
        }
    }
}
