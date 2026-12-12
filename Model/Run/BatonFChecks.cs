using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// BATON_F 专项自检（纯 Model，零 Godot）：
    ///   · 五条核心附魔（回响 / 活力 / 轻便 / 充能 / 混沌）逐条走真实 BoardSession；
    ///   · **双来源**：事件 `enchant_card` 与遗物 `pickup_ops` 都能把附魔刻到同一张牌上，并带进战斗；
    ///   · 六条事件原子操作（transform / max_hp / curse / remove / enchant / tech）+ 事件额外战斗；
    ///   · 第一层 6 个联盟事件 × 全部选项都能结算。
    /// 每条断言都调真实代码；反向用例（少选牌 / 重复附魔 / 上限压到 0）单独列。
    /// </summary>
    public static class BatonFChecks
    {
        private const int SeedStart = 17000;
        private const int SeedTries = 240;

        public static CheckReport Run(
            RunConfig cfg,
            PlanningConfig planning,
            LevelSet levels,
            ScrollCatalog scrolls,
            EventCatalog events,
            EnchantmentCatalog enchants,
            RelicCatalog relics,
            UnitCatalog units,
            TechCatalog techs,
            IDictionary<string, object> shell,
            IDictionary<string, object> layout)
        {
            var report = new CheckReport();
            if (cfg == null || planning == null || levels == null || scrolls == null ||
                events == null || enchants == null || relics == null || units == null ||
                shell == null || layout == null)
            {
                report.Fail("BatonFChecks：依赖数据缺失");
                return report;
            }

            CheckCatalogs(report, planning, scrolls, events, enchants, relics);
            CheckEnchantmentProbes(report, planning, units, shell, layout, enchants);
            CheckDualSource(report, cfg, planning, levels, scrolls, events, enchants, relics);
            CheckEventOps(report, cfg, planning, levels, scrolls, events, enchants, relics, techs,
                units, shell, layout);
            CheckNewEventOptions(report, cfg, planning, levels, scrolls, events, enchants, relics);
            report.Pass("BatonFChecks：附魔 / 遗物 / 事件原子效果 / 第一层联盟事件全部通过");
            return report;
        }

        // =================================================================
        // 目录：五附魔 / 遗物 / 事件跨表引用
        // =================================================================
        private static void CheckCatalogs(CheckReport report, PlanningConfig planning,
            ScrollCatalog scrolls, EventCatalog events, EnchantmentCatalog enchants, RelicCatalog relics)
        {
            List<string> enchantErrors = enchants.Validate();
            report.Expect(enchantErrors.Count == 0, "附魔表：5 条核心附魔结构合法",
                enchantErrors.Count > 0 ? enchantErrors[0] : $"n={enchants.Count}");

            string[] required =
            {
                "ench_echo", "ench_vigor", "ench_lightweight", "ench_refund", "ench_chaos",
            };
            foreach (string id in required)
                report.Expect(enchants.Get(id) != null, "附魔表：存在 " + id);

            EnchantmentDef vigor = enchants.Get("ench_vigor");
            report.Expect(vigor != null && vigor.Value == 4 && vigor.Allows("strategy") &&
                          !vigor.Allows("general"),
                "附魔表：活力 = 策略牌 +4（只给策略牌）",
                vigor != null ? $"value={vigor.Value}" : "missing");

            EnchantmentDef chaos = enchants.Get("ench_chaos");
            report.Expect(chaos != null && chaos.MinValue == 0 && chaos.MaxValue == 2,
                "附魔表：混沌区间 0~2",
                chaos != null ? $"{chaos.MinValue}..{chaos.MaxValue}" : "missing");

            List<string> relicErrors = relics.Validate();
            report.Expect(relicErrors.Count == 0, "遗物表：结构合法（拾取 ops 不需要挑牌）",
                relicErrors.Count > 0 ? relicErrors[0] : $"n={relics.Count}");
            RelicDef seal = relics.Get("relic_veteran_seal");
            report.Expect(seal != null && seal.PickupOps.Count == 1 &&
                          seal.PickupOps[0].Op == EventOps.EnchantCard &&
                          seal.PickupOps[0].Mode == EnchantmentService.ModeRandomMatching,
                "遗物表：老兵印记 = 拾取时随机刻【轻便】的 enchant_card",
                seal != null ? $"ops={seal.PickupOps.Count}" : "missing");

            List<string> eventErrors = events.Validate(scrolls, enchants, relics, planning);
            report.Expect(eventErrors.Count == 0, "事件表：11 个事件结构 + 跨表引用合法",
                eventErrors.Count > 0 ? eventErrors[0] : $"n={events.All.Count}");

            string[] newEvents =
            {
                "event_fork_road", "event_roadside_recruiter", "event_ancient_banner",
                "event_deserter_campfire", "event_black_iron_peddler", "event_black_iron_patrol",
            };
            foreach (string id in newEvents)
            {
                EventDef def = events.Get(id);
                report.Expect(def != null && def.Options.Count == 3, "第一层联盟事件：" + id + " 三选一",
                    def != null ? $"n={def.Options.Count}" : "missing");
            }

            // 狂怒改版：2 层 / + 版 3 层，且不再残留旧的力量命名碰撞。
            CardDef fury = planning.Cards.TryGetValue("general_fury", out CardDef f) ? f : null;
            bool furyOk = fury != null && fury.Ops.Count == 1 &&
                          fury.Ops[0].StatusId == "frenzy" && fury.Ops[0].Stacks == 2 &&
                          fury.HasUpgrade && fury.Upgrade.Ops.Count == 1 &&
                          fury.Upgrade.Ops[0].StatusId == "frenzy" && fury.Upgrade.Ops[0].Stacks == 3;
            report.Expect(furyOk, "狂怒：2 层狂怒状态（+ 版 3 层），旧力量命名已移除",
                fury != null ? $"ops={fury.Ops.Count}" : "missing");

            // 两张诅咒：不可打出。
            CardDef heavy = planning.Cards.TryGetValue("curse_heavy_memory", out CardDef h) ? h : null;
            CardDef shackle = planning.Cards.TryGetValue("curse_iron_shackle", out CardDef s) ? s : null;
            report.Expect(heavy != null && heavy.Unplayable && heavy.Curse && !heavy.HasCurseHandEnd,
                "诅咒：沉重记忆 = 不可打出、无回合末惩罚");
            report.Expect(shackle != null && shackle.Unplayable && shackle.Curse &&
                          shackle.CurseHandEndMode == "lose_hp" && shackle.CurseHandEndValue == 1,
                "诅咒：黑铁枷锁 = 回合末仍在手牌失 1 血（价值来自数据）",
                shackle != null ? shackle.CurseHandEndMode : "missing");
            report.Expect(planning.Cards.ContainsKey("recruiter"), "事件奖励牌：征募官已定义");
        }

        // =================================================================
        // 五附魔：真实棋盘
        // =================================================================
        private static void CheckEnchantmentProbes(CheckReport report, PlanningConfig planning,
            UnitCatalog units, IDictionary<string, object> shell, IDictionary<string, object> layout,
            EnchantmentCatalog enchants)
        {
            int plain = PlayAttack(planning, units, shell, layout, 17101, null, enchants, out int plainCost);
            int echo = PlayAttack(planning, units, shell, layout, 17102, "ench_echo", enchants, out int echoCost);
            report.Expect(echo == plain * 2 && echoCost == plainCost,
                "附魔·回响：策略牌主效果整段再触发 1 次（产出翻倍、费用不变）",
                $"plain={plain} echo={echo}");

            int vigor = PlayAttack(planning, units, shell, layout, 17103, "ench_vigor", enchants, out int vigorCost);
            report.Expect(vigor == plain + 4 && vigorCost == plainCost,
                "附魔·活力：策略牌产出数量额外 +4",
                $"plain={plain} vigor={vigor}");

            CheckLightweight(report, planning, units, shell, layout, enchants);
            CheckRefund(report, planning, units, shell, layout, enchants);
            CheckChaos(report, planning, units, shell, layout, enchants);
            CheckGeneralEcho(report, planning, units, shell, layout, enchants);
        }

        private static BoardSession MakeBoard(PlanningConfig planning, UnitCatalog units,
            IDictionary<string, object> shell, IDictionary<string, object> layout, int seed,
            IReadOnlyList<DeckCardSpec> deck)
        {
            var board = BoardSession.Create(planning, units, shell, layout, seed, new List<string>(), deck);
            board.BeginPlanning();
            board.Match.DrawCards(planning.MaxHand);
            return board;
        }

        private static DeckCardSpec Spec(PlanningConfig planning, string cardId, string enchantId,
            EnchantmentCatalog enchants)
        {
            _ = planning;
            var spec = new DeckCardSpec { CardId = cardId };
            EnchantmentDef def = enchants != null ? enchants.Get(enchantId) : null;
            if (def != null)
            {
                spec.EnchantmentId = def.Id;
                spec.EnchantEffect = def.Effect;
                spec.EnchantValue = def.Value;
                spec.EnchantMin = def.MinValue;
                spec.EnchantMax = def.MaxValue;
                spec.EnchantNameKey = def.NameKey;
                spec.EnchantDescKey = def.DescKey;
            }
            return spec;
        }

        private static int PlayAttack(PlanningConfig planning, UnitCatalog units,
            IDictionary<string, object> shell, IDictionary<string, object> layout, int seed,
            string enchantId, EnchantmentCatalog enchants, out int cost)
        {
            var board = MakeBoard(planning, units, shell, layout, seed, new[]
            {
                Spec(planning, "attack_infantry", enchantId, enchants),
            });
            CardInstance inst = board.Match.InstanceOf("attack_infantry");
            if (inst == null) { cost = -1; return -1; }
            cost = board.Match.CostOf(inst);
            if (!planning.Cards.TryGetValue("attack_infantry", out CardDef card)) return -1;
            int tile = RecruitTile(board, card);
            if (tile <= 0) return -1;
            PlayResult res = board.PlayAt(inst.Token, tile);
            return res.Ok ? res.Produced : -1;
        }

        private static int RecruitTile(BoardSession board, CardDef card)
        {
            foreach (BoardBuilding b in board.Buildings)
                if (board.IsStrategyCell(b.Tile, card)) return b.Tile;
            return 0;
        }

        private static void CheckLightweight(CheckReport report, PlanningConfig planning, UnitCatalog units,
            IDictionary<string, object> shell, IDictionary<string, object> layout, EnchantmentCatalog enchants)
        {
            var plain = MakeBoard(planning, units, shell, layout, 17111, new[]
            {
                Spec(planning, "attack_infantry", null, null),
            });
            var light = MakeBoard(planning, units, shell, layout, 17112, new[]
            {
                Spec(planning, "attack_infantry", "ench_lightweight", enchants),
            });
            CardInstance a = plain.Match.InstanceOf("attack_infantry");
            CardInstance b = light.Match.InstanceOf("attack_infantry");
            if (a == null || b == null)
            {
                report.Fail("附魔·轻便：牌没抽到手");
                return;
            }
            int baseCost = plain.Match.CostOf(a);
            int reduced = light.Match.CostOf(b);
            report.Expect(reduced == Math.Max(baseCost - 1, 0) && b.Enchanted,
                "附魔·轻便：CP 费用永久 -1（最低 0）",
                $"{baseCost}->{reduced}");
        }

        private static void CheckRefund(CheckReport report, PlanningConfig planning, UnitCatalog units,
            IDictionary<string, object> shell, IDictionary<string, object> layout, EnchantmentCatalog enchants)
        {
            var board = MakeBoard(planning, units, shell, layout, 17121, new[]
            {
                Spec(planning, "general_horn", "ench_refund", enchants),
            });
            CardInstance inst = board.Match.InstanceOf("general_horn");
            if (inst == null)
            {
                report.Fail("附魔·充能：号角长鸣没抽到手");
                return;
            }
            int before = board.Match.Cp;
            int cost = board.Match.CostOf(inst);
            PlayResult res = board.PlayAt(inst.Token, 0);
            int expected = Math.Min(before - cost + 1, board.Match.EffectiveCpCap);
            report.Expect(res.Ok && board.Match.Cp == expected,
                "附魔·充能：打出后回复 1 点 CP",
                $"cp={before}->{board.Match.Cp} cost={cost}");
        }

        private static void CheckChaos(CheckReport report, PlanningConfig planning, UnitCatalog units,
            IDictionary<string, object> shell, IDictionary<string, object> layout, EnchantmentCatalog enchants)
        {
            var board = MakeBoard(planning, units, shell, layout, 17131, new[]
            {
                Spec(planning, "attack_infantry", "ench_chaos", enchants),
            });
            CardInstance inst = board.Match.InstanceOf("attack_infantry");
            if (inst == null)
            {
                report.Fail("附魔·混沌：牌没抽到手");
                return;
            }
            int cost = board.Match.CostOf(inst);
            report.Expect(inst.CostOverride >= 0 && inst.CostOverride <= 2 && cost == inst.CostOverride,
                "附魔·混沌：抽到手时费用在 0~2 之间定一次",
                $"override={inst.CostOverride} cost={cost}");
            report.Expect(board.Match.Actions.Count > 0 && board.Match.Actions.Exists(x => x.StartsWith("enchant_chaos:", StringComparison.Ordinal)),
                "附魔·混沌：摇费用写进牌桌流水（可复盘）");
        }

        private static void CheckGeneralEcho(CheckReport report, PlanningConfig planning, UnitCatalog units,
            IDictionary<string, object> shell, IDictionary<string, object> layout, EnchantmentCatalog enchants)
        {
            var plain = MakeBoard(planning, units, shell, layout, 17141, new[]
            {
                Spec(planning, "general_intimidate", null, enchants),
            });
            var echo = MakeBoard(planning, units, shell, layout, 17142, new[]
            {
                Spec(planning, "general_intimidate", "ench_echo", enchants),
            });
            var plainSink = new ProbeSink();
            var echoSink = new ProbeSink();
            plain.Sink = plainSink;
            echo.Sink = echoSink;
            CardInstance a = plain.Match.InstanceOf("general_intimidate");
            CardInstance b = echo.Match.InstanceOf("general_intimidate");
            if (a == null || b == null)
            {
                report.Fail("附魔·回响（通用牌）：震慑没抽到手");
                return;
            }
            plain.PlayAt(a.Token, 0);
            echo.PlayAt(b.Token, 0);
            report.Expect(plainSink.EnemyStacks > 0 && echoSink.EnemyStacks == plainSink.EnemyStacks * 2,
                "附魔·回响：通用牌的 ops 也整段再跑一遍",
                $"plain={plainSink.EnemyStacks} echo={echoSink.EnemyStacks}");
        }

        // =================================================================
        // 双来源：事件 + 遗物
        // =================================================================
        private static void CheckDualSource(CheckReport report, RunConfig cfg, PlanningConfig planning,
            LevelSet levels, ScrollCatalog scrolls, EventCatalog events, EnchantmentCatalog enchants,
            RelicCatalog relics)
        {
            int seed = FindSeedWithEvent(cfg, planning, levels, scrolls, events, enchants, relics,
                "event_black_iron_peddler");
            if (seed < 0)
            {
                report.Fail("双来源：找不到黑铁商人事件种子");
                return;
            }
            RunState run = NewRun(cfg, planning, levels, scrolls, events, enchants, relics, seed);
            RunNode node = EnterEvent(run, "event_black_iron_peddler");
            if (node == null)
            {
                report.Fail("双来源：无法进入黑铁商人事件");
                return;
            }
            int index = FirstEnchantable(run, "ench_echo", "strategy");
            if (index < 0)
            {
                report.Fail("双来源：牌组里没有可刻回响的策略牌");
                return;
            }
            RunActionResult res = run.ChooseEventOption(0, new List<int> { index });
            bool attached = res.Ok && run.Deck[index].EnchantmentId == "ench_echo" &&
                            run.Event.ResultEnchantId == "ench_echo";
            bool curseAdded = HasCard(run, "curse_iron_shackle");
            report.Expect(attached && curseAdded,
                "双来源·事件：黑铁商人=pick 一张牌刻【回响】+ 塞入【黑铁枷锁】",
                $"ok={res.Ok} reason={res.Reason} enchant={run.Deck[index].EnchantmentId}");

            // 同一张牌进战斗：附魔快照必须跟着走。
            List<DeckCardSpec> deck = run.BattleDeck();
            bool snapshot = false;
            foreach (DeckCardSpec spec in deck)
                if (spec.EnchantmentId == "ench_echo" && spec.EnchantEffect == "echo") snapshot = true;
            report.Expect(snapshot, "双来源·事件：附魔带进战斗副本（DeckCardSpec 快照）");

            // 再来一局：遗物走同一条 enchant_card。
            RunState relicRun = NewRun(cfg, planning, levels, scrolls, events, enchants, relics, seed + 1);
            RunActionResult relic = relicRun.GrantRelic("relic_veteran_seal");
            int enchanted = CountEnchanted(relicRun, "ench_lightweight");
            bool relicPersist = false;
            foreach (DeckCardSpec spec in relicRun.BattleDeck())
                if (spec.EnchantmentId == "ench_lightweight" &&
                    spec.EnchantEffect == EnchantmentEffects.Lightweight) relicPersist = true;
            report.Expect(relic.Ok && relicRun.HasRelic("relic_veteran_seal") && enchanted == 1 && relicPersist,
                "双来源·遗物：老兵印记拾取 → 随机策略牌刻【轻便】→ 带进战斗",
                $"ok={relic.Ok} enchanted={enchanted}");
            report.Expect(!relicRun.GrantRelic("relic_veteran_seal").Ok,
                "双来源·遗物：同名遗物不重复拾取");

            // 同一张牌不能刻第二个附魔。
            int again = FirstEnchantedIndex(relicRun);
            bool doubleBlocked = again >= 0 &&
                                 !relicRun.CanEnchantAt(again, "ench_refund", out string reason) &&
                                 reason == "already_enchanted";
            report.Expect(doubleBlocked, "双来源：一张牌最多一个附魔（第二个被拒）",
                again >= 0 ? "index=" + again : "no_enchanted");
        }

        private static int FirstEnchantedIndex(RunState run)
        {
            for (int i = 0; i < run.Deck.Count; i++)
                if (!string.IsNullOrEmpty(run.Deck[i].EnchantmentId)) return i;
            return -1;
        }

        // =================================================================
        // 六条事件原子操作
        // =================================================================
        private static void CheckEventOps(CheckReport report, RunConfig cfg, PlanningConfig planning,
            LevelSet levels, ScrollCatalog scrolls, EventCatalog events, EnchantmentCatalog enchants,
            RelicCatalog relics, TechCatalog techs, UnitCatalog units,
            IDictionary<string, object> shell, IDictionary<string, object> layout)
        {
            CheckTransform(report, cfg, planning, levels, scrolls, events, enchants, relics);
            CheckRemoveCard(report, cfg, planning, levels, scrolls, events, enchants, relics);
            CheckMaxHpAndCurse(report, cfg, planning, levels, scrolls, events, enchants, relics,
                units, shell, layout);
            CheckGrantTech(report, cfg, planning, levels, scrolls, events, enchants, relics, techs);
            CheckEventBattle(report, cfg, planning, levels, scrolls, events, enchants, relics);
        }

        private static void CheckTransform(CheckReport report, RunConfig cfg, PlanningConfig planning,
            LevelSet levels, ScrollCatalog scrolls, EventCatalog events, EnchantmentCatalog enchants,
            RelicCatalog relics)
        {
            int seed = FindSeedWithEvent(cfg, planning, levels, scrolls, events, enchants, relics,
                "event_deserter_campfire");
            if (seed < 0) { report.Fail("事件 op·transform：找不到逃兵事件种子"); return; }
            RunState run = NewRun(cfg, planning, levels, scrolls, events, enchants, relics, seed);
            RunNode node = EnterEvent(run, "event_deserter_campfire");
            if (node == null) { report.Fail("事件 op·transform：无法进入逃兵事件"); return; }

            // 少选一张 → 必须拒绝且 0 变化。
            int goldBefore = run.Gold;
            int countBefore = run.Deck.Count;
            RunActionResult shortPick = run.ChooseEventOption(0, new List<int> { 0 });
            report.Expect(!shortPick.Ok && shortPick.Reason == "need_card" &&
                          run.Gold == goldBefore && run.Deck.Count == countBefore && !run.Event.Resolved,
                "事件 op·transform：少选牌被拒且不改状态", shortPick.Reason);

            int rank0 = RarityRankOf(run, run.Deck[0].CardId);
            int rank1 = RarityRankOf(run, run.Deck[1].CardId);
            RunActionResult res = run.ChooseEventOption(0, new List<int> { 0, 1 });
            bool ok = res.Ok && run.Deck.Count == countBefore;
            int new0 = ok ? RarityRankOf(run, run.Deck[0].CardId) : -1;
            int new1 = ok ? RarityRankOf(run, run.Deck[1].CardId) : -1;
            report.Expect(ok && new0 >= rank0 && new1 >= rank1,
                "事件 op·transform：指定 2 张变成同稀有度或更高",
                $"{rank0}->{new0} / {rank1}->{new1}");
        }

        private static void CheckRemoveCard(CheckReport report, RunConfig cfg, PlanningConfig planning,
            LevelSet levels, ScrollCatalog scrolls, EventCatalog events, EnchantmentCatalog enchants,
            RelicCatalog relics)
        {
            int seed = FindSeedWithEvent(cfg, planning, levels, scrolls, events, enchants, relics,
                "event_deserter_campfire");
            if (seed < 0) { report.Fail("事件 op·remove：找不到逃兵事件种子"); return; }
            RunState run = NewRun(cfg, planning, levels, scrolls, events, enchants, relics, seed);
            RunNode node = EnterEvent(run, "event_deserter_campfire");
            if (node == null) { report.Fail("事件 op·remove：无法进入逃兵事件"); return; }
            int countBefore = run.Deck.Count;
            int goldBefore = run.Gold;
            string removedId = run.Deck[0].CardId;
            RunActionResult res = run.ChooseEventOption(1, new List<int> { 0 });
            report.Expect(res.Ok && run.Deck.Count == countBefore - 1 &&
                          run.Gold == goldBefore - 35 && run.RemovedCards >= 1 &&
                          run.Event.ResultCardId == removedId,
                "事件 op·remove_card：付 35 金指定删 1 张（永久）",
                $"deck={countBefore}->{run.Deck.Count} gold={goldBefore}->{run.Gold}");
        }

        private static void CheckMaxHpAndCurse(CheckReport report, RunConfig cfg, PlanningConfig planning,
            LevelSet levels, ScrollCatalog scrolls, EventCatalog events, EnchantmentCatalog enchants,
            RelicCatalog relics, UnitCatalog units, IDictionary<string, object> shell,
            IDictionary<string, object> layout)
        {
            int seed = FindSeedWithEvent(cfg, planning, levels, scrolls, events, enchants, relics,
                "event_ancient_banner");
            if (seed < 0) { report.Fail("事件 op·max_hp：找不到战旗事件种子"); return; }
            RunState run = NewRun(cfg, planning, levels, scrolls, events, enchants, relics, seed);
            RunNode node = EnterEvent(run, "event_ancient_banner");
            if (node == null) { report.Fail("事件 op·max_hp：无法进入战旗事件"); return; }

            int index = FirstEnchantable(run, "ench_vigor", "strategy");
            if (index < 0) { report.Fail("事件 op·enchant：没有可刻活力的策略牌"); return; }
            int maxBefore = run.MaxHp;
            int hpBefore = run.Hp;
            RunActionResult res = run.ChooseEventOption(0, new List<int> { index });
            bool enchantOk = run.Deck[index].EnchantmentId == "ench_vigor";
            report.Expect(res.Ok && enchantOk && run.MaxHp == maxBefore - 6 &&
                          run.Hp == Math.Min(hpBefore, maxBefore - 6),
                "事件 op·enchant_card + modify_max_hp：刻【活力】并失去 6 点上限（当前血同步压低）",
                $"max={maxBefore}->{run.MaxHp} hp={hpBefore}->{run.Hp} reason={res.Reason} " +
                $"picks={index} need={run.ActiveEventDef?.Options[0].PickCount}");

            // 下限守卫：连砍上限也只到 1，当前血严格 ≥ 1。
            var clampRun = NewRun(cfg, planning, levels, scrolls, events, enchants, relics, seed + 2);
            clampRun.ApplyEventOpForCheck(new EventOpDef { Op = EventOps.LoseHp, MinValue = 79, MaxValue = 79 });
            clampRun.ApplyEventOpForCheck(new EventOpDef { Op = EventOps.ModifyMaxHp, Value = -1000 });
            report.Expect(clampRun.MaxHp == 1 && clampRun.Hp == 1,
                "事件 op·modify_max_hp：上限最低 1、当前血夹在 1..上限",
                $"max={clampRun.MaxHp} hp={clampRun.Hp}");

            // 诅咒：加入牌库 → 战斗中不可打出；黑铁枷锁回合末失 1 血。
            var curseRun = NewRun(cfg, planning, levels, scrolls, events, enchants, relics, seed + 3);
            curseRun.ApplyEventOpForCheck(new EventOpDef { Op = EventOps.AddCurse, CardId = "curse_iron_shackle" });
            report.Expect(HasCard(curseRun, "curse_iron_shackle"),
                "事件 op·add_curse：诅咒进入持久牌库");

            CheckCurseInBattle(report, planning, units, shell, layout);
        }

        /// <summary>诅咒在战斗里的两条规矩：不可打出 + 回合末留在手牌失 1 血。</summary>
        private static void CheckCurseInBattle(CheckReport report, PlanningConfig planning,
            UnitCatalog units, IDictionary<string, object> shell, IDictionary<string, object> layout)
        {
            var deck = new List<DeckCardSpec>
            {
                new DeckCardSpec { CardId = "curse_iron_shackle" },
                new DeckCardSpec { CardId = "attack_infantry" },
            };
            var board = BoardSession.Create(planning, units, shell, layout, 17151, new List<string>(), deck);
            board.BeginPlanning();
            board.Match.DrawCards(planning.MaxHand);
            CardInstance curse = board.Match.InstanceOf("curse_iron_shackle");
            if (curse == null)
            {
                report.Fail("诅咒：黑铁枷锁没抽到手（无法验证不可打出）");
                return;
            }
            TargetCheck check = board.CheckTarget(curse.Token, 0);
            report.Expect(!check.Ok && check.Reason == TargetReasons.Unplayable,
                "诅咒：黑铁枷锁不可打出（CheckTarget = unplayable）", check.Reason);

            var sink = new ProbeSink();
            board.Sink = sink;
            board.EndPlanning();
            report.Expect(sink.HpLost == 1,
                "诅咒：回合结束仍在手牌 → 玩家本体失 1 血", $"hp_lost={sink.HpLost}");

            // 沉重记忆没有回合末惩罚：换一张验证不会误伤。
            var deck2 = new List<DeckCardSpec>
            {
                new DeckCardSpec { CardId = "curse_heavy_memory" },
                new DeckCardSpec { CardId = "attack_infantry" },
            };
            var board2 = BoardSession.Create(planning, units, shell, layout, 17152, new List<string>(), deck2);
            board2.BeginPlanning();
            board2.Match.DrawCards(planning.MaxHand);
            var sink2 = new ProbeSink();
            board2.Sink = sink2;
            board2.EndPlanning();
            report.Expect(sink2.HpLost == 0,
                "诅咒：沉重记忆只占手牌、不失血", $"hp_lost={sink2.HpLost}");
        }

        private static void CheckGrantTech(CheckReport report, RunConfig cfg, PlanningConfig planning,
            LevelSet levels, ScrollCatalog scrolls, EventCatalog events, EnchantmentCatalog enchants,
            RelicCatalog relics, TechCatalog techs)
        {
            int seed = SeedStart + 7;
            RunState run = NewRun(cfg, planning, levels, scrolls, events, enchants, relics, seed);
            run.Techs = techs ?? TechCatalog.Empty;
            List<TechDef> eligible = run.EligibleTechs();
            if (eligible.Count == 0)
            {
                report.Expect(false, "事件 op·grant_tech：没有可研究科技（数据缺失）");
                return;
            }
            string want = eligible[0].Id;
            run.ApplyEventOpForCheck(new EventOpDef { Op = EventOps.GrantTech, TechId = want });
            report.Expect(run.HasTech(want), "事件 op·grant_tech：指定科技被解锁", want);
            int beforeDup = run.ResearchedTechs.Count;
            run.ApplyEventOpForCheck(new EventOpDef { Op = EventOps.GrantTech, TechId = want });
            report.Expect(run.ResearchedTechs.Count == beforeDup,
                "事件 op·grant_tech：不重复解锁同一科技", $"n={run.ResearchedTechs.Count}");
            int before = run.ResearchedTechs.Count;
            run.ApplyEventOpForCheck(new EventOpDef { Op = EventOps.GrantTech });
            report.Expect(run.ResearchedTechs.Count == before + 1,
                "事件 op·grant_tech：空 tech_id = 随机一条当前可研究");
        }

        private static void CheckEventBattle(CheckReport report, RunConfig cfg, PlanningConfig planning,
            LevelSet levels, ScrollCatalog scrolls, EventCatalog events, EnchantmentCatalog enchants,
            RelicCatalog relics)
        {
            int seed = FindSeedWithEvent(cfg, planning, levels, scrolls, events, enchants, relics,
                "event_fork_road");
            if (seed < 0) { report.Fail("事件 op·battle：找不到岔路事件种子"); return; }
            RunState run = NewRun(cfg, planning, levels, scrolls, events, enchants, relics, seed);
            RunNode node = EnterEvent(run, "event_fork_road");
            if (node == null) { report.Fail("事件 op·battle：无法进入岔路事件"); return; }
            int goldBefore = run.Gold;
            RunActionResult res = run.ChooseEventOption(2);
            report.Expect(res.Ok && run.QueuedBattle != null && run.Event.PendingBattle &&
                          !string.IsNullOrEmpty(run.QueuedBattle.LevelId),
                "事件 op·start_battle：向右追敌 → 排入随机小怪战斗",
                run.QueuedBattle != null ? run.QueuedBattle.LevelId : "none");
            run.LeaveEvent();
            report.Expect(run.AvailableNodes().Count == 0,
                "事件战斗未打完时，大地图不放出下一层节点");
            run.BattleFinished("win", run.Hp);
            report.Expect(run.QueuedBattle == null && run.Gold == goldBefore + 40 &&
                          run.AvailableNodes().Count > 0,
                "事件战斗胜利：额外 +40 金、清空队列、恢复前进",
                $"gold={goldBefore}->{run.Gold}");

            int eliteSeed = FindSeedWithEvent(cfg, planning, levels, scrolls, events, enchants, relics,
                "event_black_iron_patrol");
            if (eliteSeed < 0) { report.Fail("事件 op·battle：找不到黑铁巡逻种子"); return; }
            RunState elite = NewRun(cfg, planning, levels, scrolls, events, enchants, relics, eliteSeed);
            EnterEvent(elite, "event_black_iron_patrol");
            int eliteGold = elite.Gold;
            int deckBefore = elite.Deck.Count;
            elite.ChooseEventOption(2);
            bool eliteQueued = elite.QueuedBattle != null && elite.QueuedBattle.Elite &&
                               elite.QueuedBattle.GoldReward == 75 && elite.QueuedBattle.RareCard;
            elite.LeaveEvent();
            elite.BattleFinished("win", elite.Hp);
            bool gotRare = elite.Deck.Count > deckBefore &&
                           RarityRankOf(elite, elite.Deck[elite.Deck.Count - 1].CardId) == 2;
            report.Expect(eliteQueued && elite.Gold == eliteGold + 75 && gotRare,
                "事件战斗·精英：硬闯 → 75 金 + 一张随机稀有牌",
                $"queued={eliteQueued} deck={deckBefore}->{elite.Deck.Count}");
        }

        // =================================================================
        // 6 个新事件 × 全部选项
        // =================================================================
        private static void CheckNewEventOptions(CheckReport report, RunConfig cfg, PlanningConfig planning,
            LevelSet levels, ScrollCatalog scrolls, EventCatalog events, EnchantmentCatalog enchants,
            RelicCatalog relics)
        {
            string[] ids =
            {
                "event_fork_road", "event_roadside_recruiter", "event_ancient_banner",
                "event_deserter_campfire", "event_black_iron_peddler", "event_black_iron_patrol",
            };
            foreach (string eventId in ids)
            {
                EventDef def = events.Get(eventId);
                if (def == null) continue;
                int seed = FindSeedWithEvent(cfg, planning, levels, scrolls, events, enchants, relics, eventId);
                if (seed < 0)
                {
                    report.Fail($"联盟事件：{eventId} 在 {SeedTries} 个 seed 里都没出现");
                    continue;
                }
                for (int optionIndex = 0; optionIndex < def.Options.Count; optionIndex++)
                {
                    EventOptionDef opt = def.Options[optionIndex];
                    RunState run = NewRun(cfg, planning, levels, scrolls, events, enchants, relics, seed);
                    RunNode node = EnterEvent(run, eventId);
                    if (node == null)
                    {
                        report.Fail($"联盟事件：{eventId}/{opt.Id} 无法进入");
                        continue;
                    }
                    var picks = CollectPicks(run, opt);
                    if (opt.NeedsCardPick && picks.Count != opt.PickCount)
                    {
                        report.Fail($"联盟事件：{eventId}/{opt.Id} 凑不齐 {opt.PickCount} 张可挑牌");
                        continue;
                    }
                    RunActionResult res = run.ChooseEventOption(optionIndex, picks);
                    report.Expect(res.Ok && run.Event != null && run.Event.Resolved &&
                                  !string.IsNullOrEmpty(run.Event.ResultKey),
                        $"联盟事件：{eventId}/{opt.Id} 可结算",
                        res.Ok ? $"picks={picks.Count}" : res.Reason);
                }
            }
        }

        private static List<int> CollectPicks(RunState run, EventOptionDef opt)
        {
            var picks = new List<int>();
            for (int i = 0; i < opt.PickCount; i++)
            {
                int idx = -1;
                for (int k = 0; k < run.Deck.Count; k++)
                {
                    if (picks.Contains(k)) continue;
                    RunCard card = run.Deck[k];
                    CardDef def = run.CardDefFor(card.CardId);
                    if (def == null || def.Unplayable) continue;
                    if (!string.IsNullOrEmpty(opt.PickCardType) &&
                        !string.Equals(def.CardType, opt.PickCardType, StringComparison.Ordinal)) continue;
                    if (opt.PickMode == "enchant" &&
                        !run.CanEnchantAt(k, opt.PickEnchantId, out _)) continue;
                    idx = k;
                    break;
                }
                if (idx < 0) break;
                picks.Add(idx);
            }
            return picks;
        }

        // =================================================================
        // 工具
        // =================================================================
        private sealed class ProbeSink : ICardEffectSink
        {
            public int HpLost;
            public int EnemyStacks;
            public int SelfStacks;

            public void OnPlayerHpLost(int amount) { HpLost += amount; }
            public void OnSelfStatus(string statusId, int stacks) { SelfStacks += stacks; }
            public void OnEnemyStatus(string statusId, int stacks) { EnemyStacks += stacks; }
            public void OnStrategyPlayed() { }
        }

        private static RunState NewRun(RunConfig cfg, PlanningConfig planning, LevelSet levels,
            ScrollCatalog scrolls, EventCatalog events, EnchantmentCatalog enchants, RelicCatalog relics, int seed)
        {
            RunState run = RunState.Create(cfg, planning, levels, scrolls, events, seed);
            run.Enchantments = enchants;
            run.RelicDefs = relics;
            return run;
        }

        private static int FindSeedWithEvent(RunConfig cfg, PlanningConfig planning, LevelSet levels,
            ScrollCatalog scrolls, EventCatalog events, EnchantmentCatalog enchants, RelicCatalog relics,
            string eventId)
        {
            for (int i = 0; i < SeedTries; i++)
            {
                int seed = SeedStart + i;
                RunState run = NewRun(cfg, planning, levels, scrolls, events, enchants, relics, seed);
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
            if (entered == null || run.Event == null) return null;
            return entered;
        }

        private static int FirstEnchantable(RunState run, string enchantId, string cardType)
        {
            for (int i = 0; i < run.Deck.Count; i++)
            {
                if (!run.CanEnchantAt(i, enchantId, out _)) continue;
                CardDef def = run.CardDefFor(run.Deck[i].CardId);
                if (def == null) continue;
                if (!string.IsNullOrEmpty(cardType) &&
                    !string.Equals(def.CardType, cardType, StringComparison.Ordinal)) continue;
                return i;
            }
            return -1;
        }

        private static int CountEnchanted(RunState run, string enchantId)
        {
            int n = 0;
            foreach (RunCard card in run.Deck)
                if (card.EnchantmentId == enchantId) n += 1;
            return n;
        }

        private static bool HasCard(RunState run, string cardId)
        {
            foreach (RunCard card in run.Deck)
                if (string.Equals(card.CardId, cardId, StringComparison.Ordinal)) return true;
            return false;
        }

        private static int RarityRankOf(RunState run, string cardId)
        {
            CardDef def = run.CardDefFor(cardId);
            if (def == null) return -1;
            switch (def.RarityOf(false))
            {
                case CardRarities.Rare: return 2;
                case CardRarities.Uncommon: return 1;
                default: return 0;
            }
        }
    }
}
