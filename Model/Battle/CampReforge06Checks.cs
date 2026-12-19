using System;
using System.Collections.Generic;
using System.Linq;

namespace WarIsland.Model
{
    /// <summary>
    /// CAMP_REFORGE_06A 正式初始牌组与牌堆循环验收（N01~N11）。
    ///
    /// 覆盖 Task Spec STAGE_4 A~I 的真实调用结果 + 反向验错：
    ///   · 正式初始牌组 5 张（3 训练 + 1 防守 + 1 战吼，均 1 CP；无普通建造牌）；
    ///   · 普通手牌跨规划回合保留（实例身份 / 永久升级 / 来源保持），只清本轮临时费用与免费标志；
    ///   · 首轮抽 5、后续尝试抽 3；抽牌堆不足才洗回弃牌堆；无牌可抽正常结束；满手不吞牌；
    ///   · 保留牌不重复触发抽到效果；诅咒末结算只触发一次；废除牌本场不回流；
    ///   · 真实远征（ApplyRunLoadout）与独立对战入口一致；新遭遇重置正确；
    ///   · 05A / 05B 建筑支援、行动、来源快照无回归；旧建造牌通过显式授予测试牌仍可用。
    ///
    /// 纪律：只调用正式生产代码（PlanningMatch / BoardSession / CampaignSession / PlanningConfig），
    /// 不在检查里重推抽牌、保留、费用公式。
    /// </summary>
    public static class CampReforge06Checks
    {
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
            public LevelDef Level;
        }

        private sealed class ProbeSink : ICardEffectSink
        {
            public int HpLost;
            public int SelfStatuses;
            public int StrategyPlays;

            public void OnPlayerHpLost(int amount) => HpLost += amount;
            public void OnSelfStatus(string statusId, int stacks) => SelfStatuses += 1;
            public void OnEnemyStatus(string statusId, int stacks) { }
            public void OnStrategyPlayed() => StrategyPlays += 1;
        }

        private static readonly int A1 = Grid9Topology.TileOf("A1");
        private static readonly int A2 = Grid9Topology.TileOf("A2");
        private static readonly int A4 = Grid9Topology.TileOf("A4");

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
            StatusCatalog statuses = StatusCatalog.FromDict(statusDict, notes);
            LevelSet levels = LevelSet.FromDict(levelsDict, units, notes);
            PlanningConfig cfg = PlanningConfig.FromDict(planningDict, units, notes);
            LevelDef level = levels.Get(levelId) ?? (levels.Levels.Count > 0 ? levels.Levels[0] : null);
            IDictionary<string, object> levelDict = FindLevelDict(levelsDict, levelId);
            if (levelDict == null || level == null)
            {
                report.Expect(false, "[N01] 找到关卡 " + levelId);
                return report;
            }

            var ctx = new Ctx
            {
                Units = units,
                Rules = rules,
                Cfg = cfg,
                PlanningDict = planningDict,
                LevelDict = levelDict,
                ShellDict = shellDict,
                LayoutDict = layoutDict,
                EncounterDict = encounterDict,
                TuningDict = tuningDict,
                Statuses = statuses,
                Level = level,
            };

            N01_DataAndDeck(report, ctx);
            N02_OpeningHand(report, ctx);
            N03_PlayThenRetainAndNextRound(report, ctx);
            N04_KeepAllFive(report, ctx);
            N05_ExpandedDeckRetainAndReshuffle(report, ctx);
            N06_HandCapNoSwallow(report, ctx);
            N07_TempClearedPermanentKept(report, ctx);
            N08_OnDrawCurseExhaust(report, ctx);
            N09_EntryConsistencyAndEncounterReset(report, ctx);
            N10_SupportActionSnapshotRegression(report, ctx);
            N11_ValidationReverse(report, ctx);
            return report;
        }

        // =================================================================
        // N01 / STAGE_1：数据口径与正式初始牌组
        // =================================================================
        private static void N01_DataAndDeck(CheckReport report, Ctx ctx)
        {
            PlanningConfig cfg = ctx.Cfg;
            List<string> deck = cfg.MakeDeck();
            int ai = CountId(deck, "attack_infantry");
            int def = CountId(deck, "defense_watchtower");
            int cry = CountId(deck, "general_war_cry");
            int build = 0;
            foreach (string id in deck)
                if (cfg.Cards.TryGetValue(id, out CardDef cd) && cd.Kind == CardKind.Build) build += 1;
            List<string> errors = cfg.Validate(ctx.Units, ctx.Statuses);

            var handDict = JVal.Dict(ctx.PlanningDict, "hand");
            var deckDict = JVal.Dict(ctx.PlanningDict, "deck");
            bool handSchema = handDict != null && handDict.ContainsKey("opening_draw") &&
                              handDict.ContainsKey("round_draw") && handDict.ContainsKey("max") &&
                              handDict.ContainsKey("retain_unused_normal_cards") &&
                              handDict.ContainsKey("manual_discard") &&
                              !handDict.ContainsKey("draw") && !handDict.ContainsKey("opening");
            report.Expect(cfg.OpeningDraw == 5 && cfg.RoundDraw == 3 && cfg.MaxHand == 10 &&
                          cfg.RetainUnusedNormalCards && !cfg.ManualDiscard && handSchema &&
                          deckDict != null && JVal.Int(deckDict, "size", -1) == 5,
                "[N01] 数据口径：opening_draw=5 / round_draw=3 / max=10 / 保留普通手牌=true / 手动弃牌=false / deck.size=5",
                $"open={cfg.OpeningDraw} round={cfg.RoundDraw} max={cfg.MaxHand} keep={cfg.RetainUnusedNormalCards} " +
                $"manual={cfg.ManualDiscard} deck.size={JVal.Int(deckDict, "size", -1)}");
            report.Expect(deck.Count == 5 && ai == 3 && def == 1 && cry == 1 && build == 0 && errors.Count == 0,
                "[N01] 正式初始牌组 5 张 = 3 训练 + 1 防守 + 1 战吼，无普通建造牌；数据校验 0 错误",
                $"deck={deck.Count} ai={ai} def={def} cry={cry} build={build} errors={errors.Count}");

            CardDef atk = cfg.Cards["attack_infantry"];
            CardDef dfn = cfg.Cards["defense_watchtower"];
            CardDef war = cfg.Cards["general_war_cry"];
            CardEffectOp warOp = war.OpsOf(false).Count > 0 ? war.OpsOf(false)[0] : null;
            bool cardFields = atk.CostCp == 1 && dfn.CostCp == 1 && war.CostCp == 1 &&
                              atk.Lifecycle == CardLifecycles.Normal && dfn.Lifecycle == CardLifecycles.Normal &&
                              war.Lifecycle == CardLifecycles.Exhaust && warOp != null &&
                              warOp.Op == CardEffectOps.SelfStatus && warOp.StatusId == "strength" &&
                              warOp.Stacks == 1;
            report.Expect(cardFields,
                "[N01] 三张起始牌均 1 CP；战吼沿用正式效果链（self_status strength×1）+ exhaust 本场废除",
                warOp == null ? "war_cry op missing" : $"{warOp.Op}:{warOp.StatusId}×{warOp.Stacks}/{war.Lifecycle}");

            // 普通建造牌退出初始牌组但定义 / 功能保留（06B 迁移前不删除）。
            int buildDefs = 0;
            bool buildZero = true;
            foreach (string id in new[] { "build_barracks", "build_farm", "build_watchtower" })
            {
                if (!cfg.Cards.TryGetValue(id, out CardDef bc) || bc.Kind != CardKind.Build) { buildZero = false; continue; }
                buildDefs += 1;
                if (bc.Count != 0) buildZero = false;
            }
            report.Expect(buildDefs == 3 && buildZero,
                "[N01] 普通建造牌定义保留（3 张）但不进入正式初始牌组（count=0）", $"defs={buildDefs} zero={buildZero}");

            // CAMP_REFORGE_06B：正式开局 = 九格空盘（board.start=[]）；过渡三建筑迁移为显式测试初态。
            BoardSession formalBoard = BoardSession.Create(cfg, ctx.Units, ctx.ShellDict, ctx.LayoutDict,
                2026121900, new List<string>());
            bool formalEmpty = cfg.StartBuildings.Count == 0 && formalBoard.Buildings.Count == 0;
            BoardSession b = NewBoard(ctx, 2026121901);
            bool layout = b.BuildingAt(A2) != null && b.BuildingAt(A2).DefId == "barracks" &&
                          b.BuildingAt(Grid9Topology.TileOf("B1")) != null &&
                          b.BuildingAt(Grid9Topology.TileOf("B1")).DefId == "farm" &&
                          b.BuildingAt(A4) != null && b.BuildingAt(A4).DefId == "watchtower" &&
                          b.Buildings.Count == 3;
            report.Expect(formalEmpty && layout,
                "[N01] 正式九格空盘开局（board.start=[] → 0 建筑）+ 显式测试初态（A2 兵营 / B1 农场 / A4 哨塔）",
                $"formalEmpty={formalEmpty} testLayout={b.Buildings.Count}");
        }

        // =================================================================
        // N02 / STAGE_4 A：新遭遇起手 5 张
        // =================================================================
        private static void N02_OpeningHand(CheckReport report, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026121902);
            int ai = CountDef(b.Match.Hand, "attack_infantry");
            int def = CountDef(b.Match.Hand, "defense_watchtower");
            int cry = CountDef(b.Match.Hand, "general_war_cry");
            int build = 0;
            foreach (CardInstance c in b.Match.Hand)
                if (ctx.Cfg.Cards.TryGetValue(c.DefId, out CardDef cd) && cd.Kind == CardKind.Build) build += 1;
            bool sources = b.Match.HandSources.Count == 5 && b.Match.HandSources.All(s => s == "draw");
            report.Expect(b.Match.Hand.Count == 5 && ai == 3 && def == 1 && cry == 1 && build == 0 && sources &&
                          b.Match.DrawPile.Count == 0 && b.Match.Discard.Count == 0 &&
                          b.Match.Exhaust.Count == 0 && b.Match.Cp == 3,
                "[N02] A 新遭遇起手 5 张 = 3 训练 + 1 防守 + 1 战吼 + 0 建造（真随机抽牌堆，来源全为 draw）",
                $"hand={b.Match.Hand.Count} ai={ai} def={def} cry={cry} build={build} src={string.Join(",", b.Match.HandSources)}");

            // 首轮也必须是真随机顺序（非固定起手脚本 / 非排序取牌）。
            var orders = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < 12; i++)
            {
                BoardSession probe = NewBoard(ctx, 41000000 + i * 7919);
                orders.Add(string.Join(",", probe.Match.Hand.Select(c => c.Serial.ToString())));
            }
            report.Expect(orders.Count > 1,
                "[N02] A 首轮手牌来自洗好的抽牌堆（12 个不同种子出现 >1 种抽牌顺序，无固定起手脚本）",
                $"orders={orders.Count}");
        }

        // =================================================================
        // N03 / STAGE_4 B：训练 + 战吼 → 保留 3 / 弃 1 / 废除 1；下一轮只补抽 1 张训练
        // =================================================================
        private static void N03_PlayThenRetainAndNextRound(CheckReport report, Ctx ctx)
        {
            CampaignSession s = MakeCampaign(ctx, 2026121903);
            s.BeginPlanning();

            CardInstance train = FindDef(s.Match.Hand, "attack_infantry");
            CardInstance cry = FindDef(s.Match.Hand, "general_war_cry");
            int trainSerial = train != null ? train.Serial : -1;
            int crySerial = cry != null ? cry.Serial : -1;

            PlayResult prTrain = train != null
                ? s.PlayCardAt(train.Token, A2)
                : new PlayResult { Reason = TargetReasons.NotInHand };
            PlayResult prCry = cry != null ? s.PlayCardAt(cry.Token, 0) : new PlayResult { Reason = TargetReasons.NotInHand };

            bool playedOk = prTrain.Ok && prTrain.Produced == 4 && prCry.Ok &&
                            s.Match.Cp == 1 && s.Player.Statuses.Get("strength") == 1 &&
                            s.Match.Discard.Count == 1 && s.Match.Discard[0].Serial == trainSerial &&
                            s.Match.Exhaust.Count == 1 && s.Match.Exhaust[0].Serial == crySerial &&
                            s.Match.Hand.Count == 3 && s.Match.PowerZone.Count == 0;
            report.Expect(playedOk,
                "[N03] B 打出训练（4 名步兵，扣 1 CP）+ 战吼（1 点士气/力量，进废牌堆）：手牌 5→3，弃 1，废除 1",
                $"train={prTrain.Ok}/{prTrain.Produced} cry={prCry.Ok} status={s.Player.Statuses.Get("strength")} " +
                $"cp={s.Match.Cp} hand={s.Match.Hand.Count} disc={s.Match.Discard.Count} exh={s.Match.Exhaust.Count}");

            var keptSerials = s.Match.Hand.Select(c => c.Serial).ToList();
            var keptSources = new List<string>(s.Match.HandSources);
            s.EndPlanning();
            bool endRetain = s.Match.Hand.Count == 3 && SameOrder(s.Match.Hand.Select(c => c.Serial).ToList(), keptSerials) &&
                             SameStrings(s.Match.HandSources, keptSources) &&
                             s.Match.Discard.Count == 1 && s.Match.Exhaust.Count == 1;
            report.Expect(endRetain,
                "[N03] B 结束规划：保留 3 张（实例 / 来源不变），弃牌堆仍 1、废牌堆仍 1（不再统一弃手）",
                $"hand={s.Match.Hand.Count} disc={s.Match.Discard.Count} exh={s.Match.Exhaust.Count} " +
                $"src={string.Join(",", s.Match.HandSources)}");

            s.BeginPlanning();
            CardInstance drawn = s.Match.Hand.Count > 0 ? s.Match.Hand[s.Match.Hand.Count - 1] : null;
            bool nextRound = s.Match.PlanningIndex == 2 && s.Match.Hand.Count == 4 &&
                             s.Match.ReshuffleThisRound == 1 && s.Match.DrawPile.Count == 0 &&
                             s.Match.Discard.Count == 0 && s.Match.Exhaust.Count == 1 &&
                             s.Match.Exhaust[0].Serial == crySerial &&
                             drawn != null && drawn.DefId == "attack_infantry" && drawn.Serial == trainSerial &&
                             s.Match.HandSources.Count == 4 &&
                             s.Match.HandSources[s.Match.HandSources.Count - 1] == "reshuffle" &&
                             CountDef(s.Match.Hand, "attack_infantry") == 3 &&
                             CountDef(s.Match.Hand, "defense_watchtower") == 1 &&
                             CountDef(s.Match.Hand, "general_war_cry") == 0;
            report.Expect(nextRound,
                "[N03] B 下一轮只补抽到 1 张训练（弃牌堆洗回，来源 reshuffle）→ 最终 4 张；战吼不回流",
                $"hand={s.Match.Hand.Count} ai={CountDef(s.Match.Hand, "attack_infantry")} " +
                $"def={CountDef(s.Match.Hand, "defense_watchtower")} exh={s.Match.Exhaust.Count} " +
                $"reshuffle={s.Match.ReshuffleThisRound} src={string.Join(",", s.Match.HandSources)}");

            s.EndPlanning();
            s.BeginPlanning();
            bool round3 = s.Match.Hand.Count == 4 && s.Match.ReshuffleThisRound == 0 &&
                          s.Match.Exhaust.Count == 1 && s.Match.Exhaust[0].Serial == crySerial &&
                          !s.Match.Hand.Exists(c => c.DefId == "general_war_cry");
            report.Expect(round3,
                "[N03] B 第 3 轮同样保留 4 张、不再额外生成；战吼整场留在废牌堆",
                $"hand={s.Match.Hand.Count} reshuffle={s.Match.ReshuffleThisRound} exh={s.Match.Exhaust.Count}");
        }

        // =================================================================
        // N04 / STAGE_4 C：五张全部不用 → 下轮保留原五张，不凭空生成
        // =================================================================
        private static void N04_KeepAllFive(CheckReport report, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026121904);
            var serials = b.Match.Hand.Select(c => c.Serial).ToList();
            var sources = new List<string>(b.Match.HandSources);
            b.EndPlanning();
            bool kept = b.Match.Hand.Count == 5 && SameOrder(b.Match.Hand.Select(c => c.Serial).ToList(), serials) &&
                        b.Match.Discard.Count == 0 && b.Match.DrawPile.Count == 0 && b.Match.Exhaust.Count == 0;
            b.BeginPlanning();
            bool unchanged = b.Match.Hand.Count == 5 &&
                             SameOrder(b.Match.Hand.Select(c => c.Serial).ToList(), serials) &&
                             SameStrings(b.Match.HandSources, sources) &&
                             b.Match.ReshuffleThisRound == 0 && b.Match.DrawPile.Count == 0 &&
                             b.Match.Discard.Count == 0 && b.Match.Exhaust.Count == 0 &&
                             !b.Match.Hand.Exists(c => c.Serial > serials.Max());
            report.Expect(kept && unchanged,
                "[N04] C 五张全部不用：结束规划保留原五张；下一轮保留原五张、不凭空生成 3 张",
                $"kept={kept} hand={b.Match.Hand.Count} maxSerial={serials.Max()} reshuffle={b.Match.ReshuffleThisRound}");
        }

        // =================================================================
        // N05 / STAGE_4 D：扩充牌组夹具：抽牌堆不足、弃牌堆补洗 + 手牌保留同时成立
        // =================================================================
        private static void N05_ExpandedDeckRetainAndReshuffle(CheckReport report, Ctx ctx)
        {
            var deck = new List<DeckCardSpec>();
            for (int i = 0; i < 4; i++) deck.Add(new DeckCardSpec { CardId = "attack_infantry" });
            deck.Add(new DeckCardSpec { CardId = "defense_watchtower" });
            deck.Add(new DeckCardSpec { CardId = "defense_watchtower" });
            deck.Add(new DeckCardSpec { CardId = "general_war_cry" });

            BoardSession b = NewBoard(ctx, 2026121905, null, deck);
            int openingDraw = b.Match.DrawPile.Count;
            CardInstance play = FindDef(b.Match.Hand, "attack_infantry");
            int playSerial = play != null ? play.Serial : -1;
            PlayResult pr = play != null ? b.PlayAt(play.Token, A2) : new PlayResult();
            var retainedSerials = b.Match.Hand.Select(c => c.Serial).ToList();
            b.EndPlanning();
            bool afterEnd = pr.Ok && b.Match.Hand.Count == 4 && SameOrder(b.Match.Hand.Select(c => c.Serial).ToList(), retainedSerials) &&
                            b.Match.Discard.Count == 1 && b.Match.Discard[0].Serial == playSerial &&
                            b.Match.DrawPile.Count == openingDraw;
            // 6 张剩余 draw 中首轮抽 5 → openingDraw=2；第 2 轮尝试抽 3：先抽 2 张抽牌堆，再洗回弃牌堆的 1 张。
            b.BeginPlanning();
            int n = b.Match.HandSources.Count;
            bool refill = afterEnd && b.Match.Hand.Count == 7 &&
                          b.Match.ReshuffleThisRound == 1 && b.Match.DrawPile.Count == 0 &&
                          b.Match.Discard.Count == 0 &&
                          n == 7 && b.Match.HandSources[n - 3] == "draw" &&
                          b.Match.HandSources[n - 2] == "draw" &&
                          b.Match.HandSources[n - 1] == "reshuffle" &&
                          Total(b.Match) == 7 &&
                          retainedSerials.All(s => b.Match.Hand.Exists(c => c.Serial == s));
            report.Expect(refill,
                "[N05] D 扩充牌组（7 张）：第 2 轮先抽完抽牌堆 2 张，不足才洗回弃牌堆 1 张；手牌保留 4 张同时成立（共 7）",
                $"openingDrawLeft={openingDraw} afterEnd={afterEnd} hand={b.Match.Hand.Count} " +
                $"draw={b.Match.DrawPile.Count} disc={b.Match.Discard.Count} reshuffle={b.Match.ReshuffleThisRound} " +
                $"src={string.Join(",", b.Match.HandSources)} total={Total(b.Match)}");

            // 第二轮确实只尝试抽 round_draw=3（而不再是 opening_draw=5）：
            // 10 张牌组首轮抽 5 后余 5；第 2 轮不出牌 → 保留 5 + 只抽 3 = 8 张（若误用首轮 5 会变 10）。
            var deck10 = new List<DeckCardSpec>();
            for (int i = 0; i < 8; i++) deck10.Add(new DeckCardSpec { CardId = "attack_infantry" });
            deck10.Add(new DeckCardSpec { CardId = "defense_watchtower" });
            deck10.Add(new DeckCardSpec { CardId = "general_war_cry" });
            BoardSession b2 = NewBoard(ctx, 2026121906, null, deck10);
            b2.EndPlanning();
            b2.BeginPlanning();
            bool roundDraw3 = b2.Match.PlanningIndex == 2 && b2.Match.Hand.Count == 8 &&
                              b2.Match.DrawPile.Count == 2 && b2.Match.Discard.Count == 0 &&
                              b2.Match.HandSources.Count == 8 &&
                              b2.Match.HandSources.GetRange(5, 3).All(s => s == "draw") &&
                              Total(b2.Match) == 10;
            report.Expect(roundDraw3,
                "[N05] D 后续每轮只尝试抽 round_draw=3（10 张牌组：首轮 5 + 第 2 轮 3 = 手牌 8、抽牌堆剩 2）",
                $"hand={b2.Match.Hand.Count} draw={b2.Match.DrawPile.Count} disc={b2.Match.Discard.Count} " +
                $"src={string.Join(",", b2.Match.HandSources)} total={Total(b2.Match)}");
        }

        // =================================================================
        // N06 / STAGE_4 E：手牌 9 张尝试抽 3 → 只进 1 张，其余保持正确位置与总量
        // =================================================================
        private static void N06_HandCapNoSwallow(CheckReport report, Ctx ctx)
        {
            var deck = new List<DeckCardSpec>();
            for (int i = 0; i < 15; i++) deck.Add(new DeckCardSpec { CardId = "attack_infantry" });

            var m = new PlanningMatch(ctx.Cfg, ctx.Units, 2026121906, deck);
            m.BeginPlanning();                  // 首轮抽 5
            m.DrawCards(4);                     // 手牌 9
            var nextSerials = m.DrawPile.Take(3).Select(c => c.Serial).ToList();
            int discardBefore = m.Discard.Count;
            m.BeginPlanning();                  // 第 2 轮尝试抽 3，但只有 1 个空位
            bool cap9 = m.Hand.Count == 10 && m.Cfg.MaxHand == 10 &&
                        m.Hand[m.Hand.Count - 1].Serial == nextSerials[0] &&
                        m.DrawPile.Count == 15 - 10 &&
                        m.DrawPile.Count >= 2 &&
                        m.DrawPile[0].Serial == nextSerials[1] &&
                        m.DrawPile[1].Serial == nextSerials[2] &&
                        m.Discard.Count == discardBefore && Total(m) == 15;
            report.Expect(cap9,
                "[N06] E 手牌 9 张 + 尝试抽 3：只进入 1 张到上限 10，剩余 2 张原位留在抽牌堆，总量守恒（不吞牌）",
                $"hand={m.Hand.Count} draw={m.DrawPile.Count} disc={m.Discard.Count} total={Total(m)} " +
                $"front={(m.DrawPile.Count >= 2 ? m.DrawPile[0].Serial + "/" + m.DrawPile[1].Serial : "?")}");

            var m2 = new PlanningMatch(ctx.Cfg, ctx.Units, 2026121907, deck);
            m2.BeginPlanning();
            m2.DrawCards(5);                    // 手牌满 10
            var fullOrder = m2.DrawPile.Select(c => c.Serial).ToList();
            m2.BeginPlanning();                 // 已满：尝试抽 3 → 抽 0，不动抽牌堆
            bool cap10 = m2.Hand.Count == 10 && m2.DrawPile.Count == 5 &&
                         SameOrder(m2.DrawPile.Select(c => c.Serial).ToList(), fullOrder) &&
                         Total(m2) == 15;
            report.Expect(cap10,
                "[N06] E 手牌已满 10 张：下一轮尝试抽 3 抽 0 张，抽牌堆顺序与总量完全不变",
                $"hand={m2.Hand.Count} draw={m2.DrawPile.Count} total={Total(m2)}");
        }

        // =================================================================
        // N07 / STAGE_4 F：手中临时免费牌跨轮恢复费用，永久变化保持
        // =================================================================
        private static void N07_TempClearedPermanentKept(CheckReport report, Ctx ctx)
        {
            BoardSession b = NewBoard(ctx, 2026121908, null, new List<DeckCardSpec>());
            CardInstance free = b.Match.NewInstance("attack_infantry", 1, true, true);
            CardInstance upFree = b.Match.NewInstance("build_barracks", 2, true, true, true);
            CardInstance chaos = b.Match.NewInstance("attack_infantry", 1, false, false);
            chaos.EnchantId = "ench_chaos";
            chaos.EnchantEffect = EnchantmentEffects.Chaos;
            chaos.EnchantMin = 0;
            chaos.EnchantMax = 2;
            chaos.CostOverride = 2;
            CardInstance plain = b.Match.NewInstance("defense_watchtower", 1, false, false);
            foreach (CardInstance c in new[] { free, upFree, chaos, plain }) b.Match.AddToHand(c);

            var serials = b.Match.Hand.Select(c => c.Serial).ToList();
            bool before = b.Match.Hand.Count == 4 &&
                          b.Match.CostOf(free) == 0 && free.FreeThisTurn && free.FromMerge &&
                          b.Match.CostOf(upFree) == 0 && upFree.FreeThisTurn && upFree.Upgraded && upFree.Star == 2 &&
                          b.Match.CostOf(chaos) == 2 && chaos.CostOverride == 2 &&
                          b.Match.CostOf(plain) == 1;
            report.Expect(before,
                "[N07] F 保留前：免费牌 0 CP、混沌现摇费用 2 生效（临时期限真的存在）",
                $"free={b.Match.CostOf(free)} upFree={b.Match.CostOf(upFree)} chaos={b.Match.CostOf(chaos)} plain={b.Match.CostOf(plain)}");

            b.EndPlanning();
            bool afterEnd = b.Match.Hand.Count == 4 &&
                            SameOrder(b.Match.Hand.Select(c => c.Serial).ToList(), serials) &&
                            !free.FreeThisTurn && !free.FromMerge && b.Match.CostOf(free) == 1 &&
                            !upFree.FreeThisTurn && !upFree.FromMerge && upFree.Upgraded && upFree.Star == 2 &&
                            b.Match.CostOf(upFree) == ctx.Cfg.CostForStar(1, 2) &&
                            chaos.CostOverride == -1 && b.Match.CostOf(chaos) == 1 &&
                            chaos.EnchantEffect == EnchantmentEffects.Chaos &&
                            b.Match.CostOf(plain) == 1;
            report.Expect(afterEnd,
                "[N07] F 结束规划：实例身份 / 永久升级 / 附魔保持，免费标志与临时费用清理（费用恢复为 1 / 2 / 1）",
                $"free={b.Match.CostOf(free)} upFree={b.Match.CostOf(upFree)} up={upFree.Upgraded}@{upFree.Star} " +
                $"chaos={b.Match.CostOf(chaos)}/{chaos.CostOverride} plain={b.Match.CostOf(plain)}");

            b.BeginPlanning();
            bool afterNext = b.Match.Hand.Count == 4 &&
                             SameOrder(b.Match.Hand.Select(c => c.Serial).ToList(), serials) &&
                             b.Match.CostOf(free) == 1 && b.Match.CostOf(upFree) == ctx.Cfg.CostForStar(1, 2) &&
                             upFree.Upgraded && upFree.Star == 2 && chaos.CostOverride == -1;
            int cpBefore = b.Match.Cp;
            PlayResult pr = b.PlayAt(free.Token, A2);
            bool charged = pr.Ok && b.Match.Cp == cpBefore - 1 && b.Match.Hand.Count == 3;
            report.Expect(afterNext && charged,
                "[N07] F 下一轮仍按恢复后的费用结算（免费牌真正扣 1 CP 打出），永久升级保持",
                $"cp={cpBefore}->{b.Match.Cp} played={pr.Ok} hand={b.Match.Hand.Count} cost={b.Match.CostOf(free)}");
        }

        // =================================================================
        // N08 / STAGE_4 G：保留牌不重复触发抽到效果 + 诅咒正常结算 + 废除牌不回流
        // =================================================================
        private static void N08_OnDrawCurseExhaust(CheckReport report, Ctx ctx)
        {
            // ① 保留牌不重复触发抽到效果（混沌附魔：抽到时现摇一次费用）。
            var chaosSpec = new DeckCardSpec
            {
                CardId = "attack_infantry",
                EnchantmentId = "ench_chaos",
                EnchantEffect = EnchantmentEffects.Chaos,
                EnchantMin = 0,
                EnchantMax = 2,
                EnchantValue = 0,
            };
            var m = new PlanningMatch(ctx.Cfg, ctx.Units, 2026121909, new List<DeckCardSpec> { chaosSpec });
            m.BeginPlanning();
            CardInstance ch = m.Hand.Count == 1 ? m.Hand[0] : null;
            int chSerial = ch != null ? ch.Serial : -1;
            bool rolledOnce = ch != null && ch.CostOverride >= 0 && ch.CostOverride <= 2 &&
                              m.Actions.Count(a => a.StartsWith("enchant_chaos:", StringComparison.Ordinal)) == 1;
            m.EndPlanning();
            bool cleared = ch != null && m.Hand.Count == 1 && ch.Serial == chSerial &&
                           ch.CostOverride == -1;
            m.BeginPlanning();
            bool noRetrigger = ch != null && m.Hand.Count == 1 && ch.Serial == chSerial &&
                               ch.CostOverride == -1 && m.CostOf(ch) == 1 &&
                               !m.Actions.Any(a => a.StartsWith("enchant_chaos:", StringComparison.Ordinal)) &&
                               !m.Actions.Any(a => a.StartsWith("temp_cleared:", StringComparison.Ordinal));
            report.Expect(rolledOnce && cleared && noRetrigger,
                "[N08] G 保留牌不重复触发抽到效果：混沌只摇一次；跨轮清理临时费用后不再触发",
                $"rolledOnce={rolledOnce} cleared={cleared} noRetrigger={noRetrigger} over={ch?.CostOverride} actions={string.Join("|", m.Actions)}");

            // ② 诅咒正常结算：回合末每张诅咒只结算一次；同一 PlanningIndex 重复调用 EndPlanning 不重复触发。
            BoardSession b = NewBoard(ctx, 2026121910);
            var sink = new ProbeSink();
            b.Sink = sink;
            CardInstance curse = b.Match.NewInstance("curse_iron_shackle", 1, false, false);
            int curseSerial = curse.Serial;
            b.Match.AddToHand(curse);
            b.EndPlanning();
            b.EndPlanning();   // 幂等：同一 PlanningIndex 重复收规划不叠加惩罚
            bool curseOnce = sink.HpLost == 1 &&
                             b.Match.Actions.Count(a => a == "curse_hand_end:curse_iron_shackle:hp-1") == 1 &&
                             b.Match.Hand.Contains(curse) && curse.Serial == curseSerial &&
                             b.Match.Exhaust.Count == 0 && b.Match.Discard.Count == 0;
            b.BeginPlanning();
            bool curseRetainedNoBegin = sink.HpLost == 1 && b.Match.Hand.Contains(curse);
            b.EndPlanning();
            bool curseAgainOnce = sink.HpLost == 2;
            report.Expect(curseOnce && curseRetainedNoBegin && curseAgainOnce,
                "[N08] G 诅咒正常结算：黑铁枷锁回合末失 1 血（同一轮重复收规划只触发一次），保留在手中下一轮再正常触发",
                $"hp={sink.HpLost} hand={b.Match.Hand.Count} curseKept={b.Match.Hand.Contains(curse)} " +
                $"actions={string.Join("|", b.Match.Actions)}");

            // ③ 废除牌本场不回流：战吼打出后跨 3 轮都不回抽牌堆 / 弃牌堆 / 手牌。
            BoardSession b2 = NewBoard(ctx, 2026121911);
            CardInstance cry = FindDef(b2.Match.Hand, "general_war_cry");
            int crySerial = cry != null ? cry.Serial : -1;
            PlayResult pr = cry != null ? b2.PlayAt(cry.Token, 0) : new PlayResult();
            bool exhausted = pr.Ok && b2.Match.Exhaust.Count == 1 && b2.Match.Exhaust[0].Serial == crySerial;
            b2.EndPlanning();
            for (int round = 0; round < 3; round++)
            {
                b2.BeginPlanning();
                b2.EndPlanning();
            }
            bool neverReturns = exhausted && b2.Match.Exhaust.Count == 1 &&
                                b2.Match.Exhaust[0].Serial == crySerial &&
                                !b2.Match.Hand.Exists(c => c.Serial == crySerial) &&
                                !b2.Match.DrawPile.Exists(c => c.Serial == crySerial) &&
                                !b2.Match.Discard.Exists(c => c.Serial == crySerial) &&
                                b2.Match.Hand.Count == 4 && Total(b2.Match) == 5;
            report.Expect(neverReturns,
                "[N08] G 废除牌不回流：战吼打出后跨 4 轮停在废牌堆，其他 4 张保留牌仍在手，总量守恒",
                $"ok={pr.Ok} exhaust={b2.Match.Exhaust.Count} hand={b2.Match.Hand.Count} total={Total(b2.Match)}");
        }

        // =================================================================
        // N09 / STAGE_4 H：真实远征与独立对战入口一致；新遭遇重置正确
        // =================================================================
        private static void N09_EntryConsistencyAndEncounterReset(CheckReport report, Ctx ctx)
        {
            // 独立对战入口（无 run loadout，直接吃 planning.json 初始牌组）。
            CampaignSession solo = MakeCampaign(ctx, 2026121912);
            solo.BeginPlanning();
            string soloSig = HandSig(solo.Match);
            string soloComp = HandCompSig(solo.Match);
            // 同一入口同种子同输入必须完全确定（既有可复现测试能力）。
            CampaignSession soloTwin = MakeCampaign(ctx, 2026121912);
            soloTwin.BeginPlanning();
            bool soloDeterministic = soloSig == HandSig(soloTwin.Match);

            // 远征入口：NewEncounter → ApplyRunLoadout（把 RunState 牌组副本替换进本场牌堆）→ BeginPlanning。
            var runSpecs = new List<DeckCardSpec>();
            foreach (string id in ctx.Cfg.MakeDeck()) runSpecs.Add(new DeckCardSpec { CardId = id });
            CampaignSession exp = MakeCampaign(ctx, 2026121912);
            exp.ApplyRunLoadout(runSpecs, 80, 80);
            exp.BeginPlanning();
            string expComp = HandCompSig(exp.Match);
            bool same = soloComp == expComp && soloDeterministic &&
                        solo.Match.Hand.Count == 5 && exp.Match.Hand.Count == 5 &&
                        CountDef(exp.Match.Hand, "attack_infantry") == 3 &&
                        CountDef(exp.Match.Hand, "defense_watchtower") == 1 &&
                        CountDef(exp.Match.Hand, "general_war_cry") == 1 &&
                        exp.Match.DrawPile.Count == 0 && exp.Match.Discard.Count == 0 &&
                        exp.Match.Exhaust.Count == 0 && exp.Match.Cp == 3 &&
                        exp.Match.HandSources.Count == 5 && exp.Match.HandSources.All(s => s == "draw");
            report.Expect(same,
                "[N09] H 真实远征（ApplyRunLoadout）与独立对战入口的首轮手牌构成 / CP / 牌堆完全一致；同种子同入口确定可复现",
                $"soloComp=[{soloComp}] expComp=[{expComp}] deterministic={soloDeterministic}");

            // 在第一场遭遇里打出训练 + 战吼并推进一轮：产生废除 / 弃牌 / 临时状态。
            CardInstance train = FindDef(exp.Match.Hand, "attack_infantry");
            CardInstance cry = FindDef(exp.Match.Hand, "general_war_cry");
            bool played = train != null && cry != null &&
                          exp.PlayCardAt(train.Token, A2).Ok && exp.PlayCardAt(cry.Token, 0).Ok;
            exp.EndPlanning();
            exp.BeginPlanning();
            bool dirty = played && exp.Match.Exhaust.Count == 1 && exp.Match.Discard.Count == 0;

            // 新遭遇：新 CampaignSession + 同一份持久牌组副本重新初始化 → 不继承上一遭遇的废除 / 临时费用。
            CampaignSession next = MakeCampaign(ctx, 2026121914);
            next.ApplyRunLoadout(runSpecs, 80, 80);
            next.BeginPlanning();
            bool fresh = next.Match.PlanningIndex == 1 && next.Match.Hand.Count == 5 &&
                         CountDef(next.Match.Hand, "attack_infantry") == 3 &&
                         CountDef(next.Match.Hand, "defense_watchtower") == 1 &&
                         CountDef(next.Match.Hand, "general_war_cry") == 1 &&
                         next.Match.DrawPile.Count == 0 && next.Match.Discard.Count == 0 &&
                         next.Match.Exhaust.Count == 0 && next.Match.HandSources.All(s => s == "draw") &&
                         next.Match.Hand.All(c => !c.FreeThisTurn && !c.FromMerge && c.CostOverride == -1 && !c.Upgraded);
            report.Expect(dirty && fresh,
                "[N09] H 新遭遇重置：上一场废除的战吼与废牌堆不跨遭遇；新遭遇按正式牌组重新抽 5 张（无临时费用 / 升级残留）",
                $"dirty={dirty} fresh={fresh} exh={next.Match.Exhaust.Count} hand={next.Match.Hand.Count} " +
                $"cry={CountDef(next.Match.Hand, "general_war_cry")}");
        }

        // =================================================================
        // N10 / STAGE_4 I：05A / 05B 支援、行动、来源快照与旧建造功能无回归
        // =================================================================
        private static void N10_SupportActionSnapshotRegression(CheckReport report, Ctx ctx)
        {
            // ① 正式过渡营地（A2 兵营 + B1 农场 + A4 哨塔）：同排支援不跨行 → 训练 4、防守 1。
            BoardSession b = NewBoard(ctx, 2026121915);
            bool noEmptySupport = b.AllSupportLinks().Count == 0;
            CardInstance train = FindDef(b.Match.Hand, "attack_infantry");
            CardInstance def = FindDef(b.Match.Hand, "defense_watchtower");
            PlayResult prTrain = train != null ? b.PlayAt(train.Token, A2) : new PlayResult();
            PlayResult prDef = def != null ? b.PlayAt(def.Token, A4) : new PlayResult();
            PlannedSquad baseRow = b.Match.Army.FirstOrDefault();
            BoardBuilding bar = b.BuildingAt(A2);
            BoardBuilding towerCell = b.BuildingAt(A4);
            bool transition = noEmptySupport && prTrain.Ok && prTrain.Produced == 4 &&
                              baseRow != null && baseRow.Origin == ProductionOrigins.Base &&
                              baseRow.UnitId == "alliance_footman" && baseRow.Units == 4 &&
                              bar != null && bar.ActionsLeft == 0 &&
                              prDef.Ok && prDef.Towers == 1 && towerCell != null && towerCell.ActionsLeft == 0 &&
                              b.Match.Cp == 1 && b.Match.Hand.Count == 3 && b.Match.Discard.Count == 2;
            report.Expect(transition,
                "[N10] I 05B 过渡营地回归：无跨行支援；训练→4 步兵（来源 base）耗兵营行动，防守→1 塔耗哨塔行动；正常出牌进弃牌堆",
                $"links={b.AllSupportLinks().Count} train={prTrain.Ok}/{prTrain.Produced} def={prDef.Ok}/{prDef.Towers} " +
                $"cp={b.Match.Cp} hand={b.Match.Hand.Count} disc={b.Match.Discard.Count}");

            // ② 旧建造牌功能保留：专项夹具显式授予 build_farm → A1 新建农场（不污染正式起手）。
            CardInstance build = b.Match.NewInstance("build_farm", 1, false, false);
            b.Match.AddToHand(build);
            int builtAt = b.PlaceBuild(build.Token, A1);
            BoardBuilding newFarm = b.BuildingAt(A1);
            bool oldBuild = builtAt == A1 && newFarm != null && newFarm.DefId == "farm" &&
                            newFarm.Source == "build" && newFarm.ActionsLeft == 1 &&
                            b.Match.Cp == 0 && b.Match.Hand.Count == 3 &&
                            b.Match.Exhaust.Count == 1;
            report.Expect(oldBuild,
                "[N10] I 06A 保留旧建造功能：显式授予的 build_farm 可落在 A1（不计入正式起手，打出后进废牌堆）",
                $"built={builtAt} farm={(newFarm != null ? newFarm.DefId : "none")} cp={b.Match.Cp} " +
                $"hand={b.Match.Hand.Count} exh={b.Match.Exhaust.Count}");

            // ③ 合法独立营地（A1 农场 + A2 兵营 + A4 哨塔）：同排紧邻给养 4+2=6，来源分开，农场不扣行动。
            IDictionary<string, object> campPlan = CloneDict(ctx.PlanningDict);
            var board = JVal.Dict(campPlan, "board");
            board["start"] = new List<object>
            {
                StartRow("farm", 0, 0),
                StartRow("barracks", 1, 0),
                StartRow("watchtower", 3, 0),
            };
            PlanningConfig campCfg = PlanningConfig.FromDict(campPlan, ctx.Units, new List<string>());
            BoardSession cb = BoardSession.Create(campCfg, ctx.Units, ctx.ShellDict, ctx.LayoutDict, 2026121916,
                new List<string>());
            cb.BeginPlanning();
            CardInstance ctrain = FindDef(cb.Match.Hand, "attack_infantry");
            PlayResult cpr = ctrain != null ? cb.PlayAt(ctrain.Token, A2) : new PlayResult();
            PlannedSquad cbase = cb.Match.Army.FirstOrDefault(x => x.Origin == ProductionOrigins.Base);
            PlannedSquad cext = cb.Match.Army.FirstOrDefault(x => x.Origin == ProductionOrigins.ExternalFarm);
            List<SupportLink> links = cb.AllSupportLinks();
            bool campOk = cpr.Ok && cpr.Produced == 6 && cbase != null && cbase.Units == 4 && cbase.Star == 1 &&
                          cext != null && cext.Units == 2 && cext.UnitId == "alliance_footman" &&
                          cext.Star == 1 && cext.OriginTile == A1 &&
                          links.Count == 1 && links[0].FromTile == A1 && links[0].ToTile == A2 &&
                          links[0].StrategyId == "grain_supply" &&
                          cb.BuildingAt(A2).ActionsLeft == 0 && cb.BuildingAt(A1).ActionsLeft == 1 &&
                          cb.Match.Hand.Count == 4;
            report.Expect(campOk,
                "[N10] I 05B 同排紧邻给养回归：A1 农场左/右邻 A2 兵营 → 4 主体 + 2 给养（来源分开），只扣兵营 1 次行动",
                $"play={cpr.Ok}/{cpr.Produced} base={(cbase != null ? cbase.Units : -1)} " +
                $"ext={(cext != null ? cext.Units + "@" + cext.OriginTile : "none")} links={links.Count} " +
                $"actions={cb.BuildingAt(A2)?.ActionsLeft}/{cb.BuildingAt(A1)?.ActionsLeft}");
        }

        // =================================================================
        // N11：数据校验反向验错（改坏字段必须红）
        // =================================================================
        private static void N11_ValidationReverse(CheckReport report, Ctx ctx)
        {
            bool positive = ctx.Cfg.Validate(ctx.Units, ctx.Statuses).Count == 0;
            bool retainReject = ValidateRejects(ctx, root =>
            {
                JVal.Dict(root, "hand")["retain_unused_normal_cards"] = false;
            }, "retain_unused_normal_cards");
            bool manualReject = ValidateRejects(ctx, root =>
            {
                JVal.Dict(root, "hand")["manual_discard"] = true;
            }, "manual_discard");
            bool openZeroReject = ValidateRejects(ctx, root =>
            {
                JVal.Dict(root, "hand")["opening_draw"] = 0;
            }, "hand 配置非法");
            bool roundZeroReject = ValidateRejects(ctx, root =>
            {
                JVal.Dict(root, "hand")["round_draw"] = 0;
            }, "hand 配置非法");
            bool buildInDeckReject = ValidateRejects(ctx, root =>
            {
                SetCardCount(root, "build_barracks", 1);
            }, "普通建造牌不得进入正式初始牌组");
            bool deckSizeReject = ValidateRejects(ctx, root =>
            {
                JVal.Dict(root, "deck")["size"] = 12;
            }, "deck.size");

            report.Expect(positive && retainReject && manualReject && openZeroReject && roundZeroReject &&
                          buildInDeckReject && deckSizeReject,
                "[N11] 数据校验反向验错：retain=false / manual_discard=true / opening_draw=0 / round_draw=0 / 建造牌进初始牌组 / deck.size 不一致 全部被拒",
                $"pos={positive} retain={retainReject} manual={manualReject} open0={openZeroReject} " +
                $"round0={roundZeroReject} build={buildInDeckReject} deckSize={deckSizeReject}");
        }

        // =================================================================
        // 工具
        // =================================================================
        private static BoardSession NewBoard(Ctx ctx, int seed, IDictionary<string, object> planningOverride = null,
            IReadOnlyList<DeckCardSpec> deck = null)
        {
            // CAMP_REFORGE_06B：正式开局为空盘；依赖过渡三建筑的 06A 规则断言用显式测试初态（字典副本）。
            PlanningConfig cfg = planningOverride != null
                ? PlanningConfig.FromDict(planningOverride, ctx.Units, new List<string>())
                : PlanningConfig.FromDict(TestLayouts.WithTransitionCamp(ctx.PlanningDict), ctx.Units, new List<string>());
            BoardSession b = BoardSession.Create(cfg, ctx.Units, ctx.ShellDict, ctx.LayoutDict, seed,
                new List<string>(), deck);
            b.BeginPlanning();
            return b;
        }

        private static CampaignSession MakeCampaign(Ctx ctx, int seed)
        {
            BattleArena arena = BattleArena.FromDict(ctx.LevelDict, ctx.ShellDict, ctx.LayoutDict,
                ctx.EncounterDict, ctx.Units, ctx.TuningDict);
            PlanningConfig testCfg = PlanningConfig.FromDict(
                TestLayouts.WithTransitionCamp(ctx.PlanningDict), ctx.Units, new List<string>());
            return new CampaignSession(ctx.Units, ctx.Rules, testCfg, arena, seed, false,
                -1.0, -1.0, ctx.TuningDict, ctx.Statuses, null, null, null, -1.0);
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

        private static bool ValidateRejects(Ctx ctx, Action<IDictionary<string, object>> mutate, string keyword)
        {
            IDictionary<string, object> copy = CloneDict(ctx.PlanningDict);
            mutate(copy);
            PlanningConfig cfg = PlanningConfig.FromDict(copy, ctx.Units, new List<string>());
            List<string> errors = cfg.Validate(ctx.Units, ctx.Statuses);
            return errors.Any(e => e.Contains(keyword, StringComparison.Ordinal));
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

        private static int CountId(List<string> list, string id)
        {
            int n = 0;
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i], id, StringComparison.Ordinal)) n += 1;
            return n;
        }

        private static string HandSig(PlanningMatch m)
        {
            var parts = new List<string>();
            foreach (CardInstance c in m.Hand)
                parts.Add($"{c.DefId}@{c.Star}{(c.Upgraded ? "+" : "")}#{c.Serial}");
            parts.Add($"cp={m.Cp}");
            parts.Add($"draw={m.DrawPile.Count}");
            parts.Add($"disc={m.Discard.Count}");
            parts.Add($"exh={m.Exhaust.Count}");
            return string.Join(";", parts);
        }

        /// <summary>手牌构成签名（与洗牌顺序 / 种子无关）：用于比较两个入口的规则一致性。</summary>
        private static string HandCompSig(PlanningMatch m)
        {
            var parts = new List<string>();
            foreach (CardInstance c in m.Hand)
                parts.Add($"{c.DefId}@{c.Star}{(c.Upgraded ? "+" : "")}{(c.FreeThisTurn ? "f" : "")}");
            parts.Sort(StringComparer.Ordinal);
            parts.Add($"cp={m.Cp}");
            parts.Add($"draw={m.DrawPile.Count}");
            parts.Add($"disc={m.Discard.Count}");
            parts.Add($"exh={m.Exhaust.Count}");
            parts.Add($"src={string.Join("/", m.HandSources.OrderBy(x => x, StringComparer.Ordinal))}");
            return string.Join(";", parts);
        }

        private static bool SameOrder(List<int> a, List<int> b)
        {
            if (a == null || b == null || a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static bool SameStrings(List<string> a, List<string> b)
        {
            if (a == null || b == null || a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (!string.Equals(a[i], b[i], StringComparison.Ordinal)) return false;
            return true;
        }

        private static int Total(PlanningMatch m)
        {
            return m.DrawPile.Count + m.Hand.Count + m.Discard.Count + m.Exhaust.Count + m.PowerZone.Count;
        }

        private static IDictionary<string, object> CloneDict(IDictionary<string, object> src)
        {
            var copy = new Dictionary<string, object>(StringComparer.Ordinal);
            if (src == null) return copy;
            foreach (var kv in src) copy[kv.Key] = CloneValue(kv.Value);
            return copy;
        }

        private static object CloneValue(object v)
        {
            if (v is IDictionary<string, object> d)
            {
                var copy = new Dictionary<string, object>(StringComparer.Ordinal);
                foreach (var kv in d) copy[kv.Key] = CloneValue(kv.Value);
                return copy;
            }
            if (v is List<object> list)
            {
                var copy = new List<object>(list.Count);
                foreach (object o in list) copy.Add(CloneValue(o));
                return copy;
            }
            return v;
        }

        private static IDictionary<string, object> FindLevelDict(IDictionary<string, object> levelsDict, string id)
        {
            List<object> list = JVal.List(levelsDict, "levels");
            if (list == null) return null;
            foreach (object o in list)
            {
                IDictionary<string, object> d = JVal.AsDict(o);
                if (d != null && JVal.Str(d, "id", "") == id) return d;
            }
            return list.Count > 0 ? JVal.AsDict(list[0]) : null;
        }
    }
}
