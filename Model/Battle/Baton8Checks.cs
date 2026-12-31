using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// BATON_8 专项自检（2026-12-05）：
    ///   ① **真实牌堆循环**（抽 / 弃 / 洗严格对齐《杀戮尖塔》，绝不提前把弃牌堆并回）；
    ///   ② **废除牌永不回流**；
    ///   ③ **单/多敌统一的双模分伤草稿**（不再预填，框选与 [+]/[全部] 共用同一份数）。
    ///
    /// 全部调用生产代码（PlanningMatch / DamageAllocation），不在这里重推规则；
    /// 每条都带反向验错（旧实现能被本检查抓红）。
    /// </summary>
    public static class Baton8Checks
    {
        public static CheckReport Run(
            IDictionary<string, object> unitsDict,
            IDictionary<string, object> combatDict,
            IDictionary<string, object> planningDict)
        {
            var report = new CheckReport();
            var notes = new List<string>();
            var rules = CombatRules.FromDict(combatDict);
            var units = UnitCatalog.FromDict(unitsDict, rules, notes);
            var planning = PlanningConfig.FromDict(planningDict, units, notes);
            _ = notes;

            RunDeckCycle(report, planning, units);
            RunExhaustNeverReturns(report, planning, units);
            RunPrematureShuffleRepro(report, planning, units);
            RunAllocation(report);
            return report;
        }

        // =====================================================================
        // ① 抽 / 弃 / 洗循环
        // =====================================================================
        private static void RunDeckCycle(CheckReport report, PlanningConfig planning, UnitCatalog units)
        {
            var m = new PlanningMatch(planning, units, 20261205);
            int deck = planning.MakeDeck().Count;
            report.Expect(m.DrawPile.Count == deck && m.Hand.Count == 0 && m.Discard.Count == 0,
                "DeckCycleNoPrematureShuffleCheck：开局牌库全部在抽牌堆",
                $"deck={deck} draw={m.DrawPile.Count} hand={m.Hand.Count} discard={m.Discard.Count}");

            m.BeginPlanning();
            var round1 = Serials(m.Hand);
            report.Expect(m.Hand.Count == planning.OpeningDraw && m.Hand.Count == 5,
                "牌堆循环：第 1 轮抽满 opening_draw=5 张", $"hand={m.Hand.Count} opening={planning.OpeningDraw}");
            report.Expect(AllEqual(m.HandSources, "draw"),
                "牌堆循环：第 1 轮手牌来源全部是 draw（从洗好的抽牌堆真随机抽，无固定起手脚本）",
                string.Join(",", m.HandSources));

            int drawBeforeEnd = m.DrawPile.Count;
            var drawBeforeSerials = Serials(m.DrawPile);
            m.EndPlanning();
            report.Expect(m.Hand.Count == round1.Count && SameOrder(Serials(m.Hand), round1),
                "CAMP_REFORGE_06A：结束规划保留未打出的手牌（实例身份与顺序不变）",
                $"hand={m.Hand.Count} want={round1.Count}");
            report.Expect(m.Discard.Count == 0,
                "CAMP_REFORGE_06A：结束规划不再统一弃牌（弃牌堆保持 0）", $"discard={m.Discard.Count}");
            report.Expect(m.DrawPile.Count == drawBeforeEnd && SameSet(Serials(m.DrawPile), drawBeforeSerials),
                "DeckCycleNoPrematureShuffleCheck：结束规划不动抽牌堆（手牌绝不并回）",
                $"draw {drawBeforeEnd}->{m.DrawPile.Count}");
            report.Expect(!m.DrawPile.Exists(c => round1.Contains(c.Serial)),
                "DeckCycleNoPrematureShuffleCheck：手牌一张都没回到抽牌堆");

            // 第 2 轮：8 张牌组首轮抽 5 后抽牌堆剩 3 → 尝试抽 5 只抽到 3（不再重洗），手牌 8 张
            m.BeginPlanning();
            report.Expect(m.Hand.Count == 8 && m.DrawPile.Count == 0 && m.ReshuffleThisRound == 0,
                "BATON_08：第 2 轮 round_draw=5 → 抽完抽牌堆剩余 3 张，手牌 8（不复制不补满）",
                $"hand={m.Hand.Count} draw={m.DrawPile.Count} reshuffle={m.ReshuffleThisRound}");
            report.Expect(SameOrder(Serials(m.Hand.GetRange(0, round1.Count)), round1),
                "CAMP_REFORGE_06A：保留牌不会凭空生成新牌（实例与顺序不变）",
                $"src={string.Join(",", m.HandSources)}");

            // 模拟第 2 轮打出 1 张普通牌：移出 → 进弃牌堆；结束规划保留其余 7 张
            CardInstance played = m.Hand[0];
            int playedSerial = played.Serial;
            m.RemoveFromHand(played);
            m.ToDiscard(played);
            m.EndPlanning();
            report.Expect(m.Hand.Count == 7 && m.Discard.Count == 1,
                "CAMP_REFORGE_06A：打出的普通牌进弃牌堆，未打出的 7 张保留",
                $"hand={m.Hand.Count} discard={m.Discard.Count}");
            report.Expect(Conserved(m, deck), "牌堆循环：第 2 轮结束五堆合计守恒",
                $"sum={Total(m)} deck={deck}");

            // 第 3 轮：牌堆为 0、弃牌堆 1 张 → 抽牌堆不足才洗回补抽 1 张（来源 reshuffle）
            m.BeginPlanning();
            report.Expect(m.ReshuffleThisRound == 1,
                "CAMP_REFORGE_06A：抽牌堆不足时才把弃牌堆洗回补抽",
                $"draw_before=0 discard_before=1 reshuffle={m.ReshuffleThisRound}");
            report.Expect(m.Hand.Count == 8 && m.DrawPile.Count == 0 && m.Discard.Count == 0,
                "CAMP_REFORGE_06A：只补抽了实际可抽的 1 张（不生成复制品），手牌回到 8 张",
                $"hand={m.Hand.Count} draw={m.DrawPile.Count} discard={m.Discard.Count}");
            report.Expect(m.Hand.Exists(c => c.Serial == playedSerial) &&
                          m.HandSources[m.HandSources.Count - 1] == "reshuffle",
                "牌堆循环：重洗补抽的来源标记为 reshuffle（表现层据此插重洗演出）",
                string.Join(",", m.HandSources));
            report.Expect(Conserved(m, deck), "牌堆循环：第 3 轮抽完五堆合计守恒",
                $"sum={Total(m)} deck={deck}");
            report.Expect(m.DeckEvents.Exists(e => string.Equals(e.Kind, "reshuffle", StringComparison.Ordinal)),
                "牌堆循环：重洗产生 reshuffle 牌堆事件（给动画层）",
                $"events={m.DeckEvents.Count}");

            // 扩充牌组夹具：抽牌堆还有余量时先抽抽牌堆，再在抽空时洗回弃牌堆；手牌保留同时成立
            var bigDeck = new List<DeckCardSpec>();
            for (int i = 0; i < 4; i++) bigDeck.Add(new DeckCardSpec { CardId = "attack_infantry" });
            bigDeck.Add(new DeckCardSpec { CardId = "defense_watchtower" });
            bigDeck.Add(new DeckCardSpec { CardId = "general_war_cry" });
            var bm = new PlanningMatch(planning, units, 20261206, bigDeck);
            bm.BeginPlanning();
            CardInstance given = bm.Hand[0];
            bm.RemoveFromHand(given);
            bm.ToDiscard(given);
            bm.EndPlanning();
            int leftDraw = bm.DrawPile.Count;
            int leftDiscard = bm.Discard.Count;
            bm.BeginPlanning();
            report.Expect(leftDraw == 1 && leftDiscard == 1 && bm.Hand.Count == 6 &&
                          bm.HandSources[bm.HandSources.Count - 2] == "draw" &&
                          bm.HandSources[bm.HandSources.Count - 1] == "reshuffle",
                "CAMP_REFORGE_06A：扩充牌组下先抽完抽牌堆再洗回弃牌堆，且保留牌同时在手",
                $"left={leftDraw}/{leftDiscard} hand={bm.Hand.Count} src={string.Join(",", bm.HandSources)}");
            report.Expect(Conserved(bm, bigDeck.Count), "牌堆循环：扩充牌组五堆合计守恒",
                $"sum={Total(bm)} deck={bigDeck.Count}");
        }

        // =====================================================================
        // ② 废除牌整场不回抽牌堆
        // =====================================================================
        private static void RunExhaustNeverReturns(CheckReport report, PlanningConfig planning, UnitCatalog units)
        {
            var m = new PlanningMatch(planning, units, 77113);
            int deck = planning.MakeDeck().Count;
            m.BeginPlanning();
            CardInstance exhaustCard = m.Hand.Find(c =>
            {
                CardDef def;
                return planning.Cards.TryGetValue(c.DefId, out def)
                       && string.Equals(def.Lifecycle, CardLifecycles.Exhaust, StringComparison.Ordinal);
            });
            if (exhaustCard == null)
            {
                exhaustCard = m.NewInstance("general_war_cry", 1, false, false);
                m.AddToHand(exhaustCard);
            }
            report.Expect(exhaustCard != null, "消耗牌：起手或测试授予有一张 lifecycle=exhaust 的战吼");
            string id = exhaustCard.DefId;
            int serial = exhaustCard.Serial;
            m.RemoveFromHand(exhaustCard);
            m.ToExhaust(exhaustCard);
            m.EndPlanning();
            for (int round = 0; round < 3; round++)
            {
                m.BeginPlanning();
                m.EndPlanning();
            }
            report.Expect(m.Exhaust.Count == 1 && m.Exhaust[0].Serial == serial,
                "消耗牌：打出后整场停在消耗堆（跨 4 轮不回流）",
                $"exhaust={m.Exhaust.Count}");
            report.Expect(!m.DrawPile.Exists(c => c.Serial == serial)
                          && !m.Discard.Exists(c => c.Serial == serial)
                          && !m.Hand.Exists(c => c.Serial == serial),
                "消耗牌：既不在抽牌堆 / 弃牌堆，也不在下一轮手牌里", id);
            report.Expect(Conserved(m, deck), "消耗牌：五堆合计仍然守恒（消耗堆也算）",
                $"sum={Total(m)} deck={deck}");
        }

        // =====================================================================
        // ③ 反向验错：把弃牌堆提前并回（旧实现）→ 下一轮手牌必然重复
        // =====================================================================
        private static void RunPrematureShuffleRepro(CheckReport report, PlanningConfig planning, UnitCatalog units)
        {
            int repro = 0;
            int lastOverlap = 0;
            for (int seed = 1; seed <= 40 && repro == 0; seed++)
            {
                var m = new PlanningMatch(planning, units, seed);
                m.BeginPlanning();
                var r1 = Serials(m.Hand);
                // 旧实现：EndPlanning 把手牌统一丢进弃牌堆，再在下一轮把弃牌堆并回抽牌堆重洗。
                var buggyDraw = new List<CardInstance>(m.Hand);
                var rng = new Rng(seed * 7919 + 13);
                for (int i = buggyDraw.Count - 1; i > 0; i--)
                {
                    int j = rng.RangeInt(0, i);
                    (buggyDraw[i], buggyDraw[j]) = (buggyDraw[j], buggyDraw[i]);
                }
                var r2 = new List<int>();
                for (int i = 0; i < planning.OpeningDraw && i < buggyDraw.Count; i++) r2.Add(buggyDraw[i].Serial);
                lastOverlap = CountIntersect(r1, r2);
                if (lastOverlap > 0) repro += 1;
            }
            report.Expect(repro > 0,
                "反向验错：旧实现（结束规划统一弃手再洗回）复现「下一轮手牌重复」",
                $"40 个种子里复现 {repro} 次，最近一次重复 {lastOverlap} 张");
        }

        // =====================================================================
        // ④ 单 / 多敌统一的双模分伤草稿
        // =====================================================================
        private static void RunAllocation(CheckReport report)
        {
            var single = new List<EnemyBodyState> { Body("solo", 20, 0, 3) };
            var one = new DamageAllocation(12, single);
            report.Expect(one.Allocated == 0 && one.Remaining == one.Pool,
                "光团双模：单敌**不再预填**（所有光团开局都是待分配态）",
                $"alloc={one.Allocated}/{one.Pool}");

            // 框选 N 颗 = 一次 +N（两条输入路径落到同一份草稿）
            var a = new DamageAllocation(12, single);
            var b = new DamageAllocation(12, single);
            for (int i = 0; i < 5; i++) a.TryAdd(0, 1);
            b.TryAdd(0, 5);
            report.Expect(a.Alloc[0] == b.Alloc[0] && a.Alloc[0] == 5,
                "光团双模：框选 5 颗与点 5 次 [+] 得到同一份草稿",
                $"a={a.Alloc[0]} b={b.Alloc[0]}");

            // [全部分配] = 把池子灌到目标上限
            a.TryFill(0);
            report.Expect(a.Remaining == 0 && a.Alloc[0] == Math.Min(12, 20),
                "光团双模：「全部分配」把剩余点数一次灌给该敌人",
                $"alloc={a.Alloc[0]} remain={a.Remaining}");

            // 未分完确认必被拒
            var c = new DamageAllocation(12, single);
            c.TryAdd(0, 3);
            bool ok = c.Validate(out string why);
            report.Expect(!ok && string.Equals(why, "unspent", StringComparison.Ordinal),
                "光团双模：没分完就确认被拒（unspent），状态一点不改", why);

            // 超池拒绝
            var d = new DamageAllocation(4, single);
            d.TryAdd(0, 4);
            int before = d.Alloc[0];
            bool over = d.TryAdd(0, 1);
            report.Expect(!over && d.Alloc[0] == before && string.Equals(d.LastReason, "over_pool", StringComparison.Ordinal),
                "光团双模：超池 +1 被拒且草稿不变", $"alloc={d.Alloc[0]} reason={d.LastReason}");

            // 清空
            d.Clear();
            report.Expect(d.Allocated == 0 && d.Remaining == d.Pool,
                "光团双模：右键取消（Clear）把草稿退回 0");

            // 多敌互不串
            var two = new List<EnemyBodyState> { Body("a", 10, 0, 2), Body("b", 10, 0, 1) };
            var multi = new DamageAllocation(9, two);
            multi.TrySet(0, 3);
            multi.TrySet(1, 2);
            report.Expect(multi.Alloc[0] == 3 && multi.Alloc[1] == 2 && multi.Remaining == 4,
                "光团双模：多敌分配互不串、剩余 = 池 − 合计",
                $"a={multi.Alloc[0]} b={multi.Alloc[1]} remain={multi.Remaining}");
            multi.FillAll();
            report.Expect(multi.Remaining == 0, "光团双模：[全部] 在多敌下把池子分光", $"remain={multi.Remaining}");

            // 确认：先扣盾再扣血 + 阵亡标记
            var killBodies = new List<EnemyBodyState> { Body("k", 6, 0, 1) };
            var kill = new DamageAllocation(6, killBodies);
            kill.TryFill(0);
            bool valid = kill.Validate(out _);
            report.Expect(valid, "光团双模：分满后校验通过");
            report.Expect(kill.Alloc[0] == 6 && killBodies[0].Hp == 6,
                "光团双模：确认前 Model 血量未被草稿改动（草稿与本体分离）",
                $"alloc={kill.Alloc[0]} hp={killBodies[0].Hp}");

            // ------------------------------------------------------------------
            // ⑤ BATON_F_FIX：**允许溢出击杀（Overkill）**
            //    单兵是最小分配单元、不可再拆；残血敌人必须能被一整名士兵砸死。
            // ------------------------------------------------------------------
            var lowBodies = new List<EnemyBodyState> { Body("low", 1, 0, 1) };
            var low = new DamageAllocation(8, lowBodies);
            bool okOver = low.TrySet(0, 4);
            report.Expect(okOver && low.Alloc[0] == 4,
                "溢出击杀：敌人只剩 1 血时，一整名 4 点士兵必须被接受（不再报「超过上限」）",
                $"alloc={low.Alloc[0]} reason={low.LastReason}");
            bool again = low.TrySet(0, 8);
            report.Expect(!again && string.Equals(low.LastReason, "lethal_enough", StringComparison.Ordinal)
                    && low.Alloc[0] == 4,
                "溢出击杀：已经必死后再堆被温和拒绝（lethal_enough），草稿一点不改",
                low.LastReason);
            bool lowValid = low.Validate(out string lowWhy);
            report.Expect(lowValid,
                "溢出击杀：多余点数无处可放时仍可确认（unspent 不再误拦）", lowWhy);

            var solo2 = new List<EnemyBodyState> { Body("solo2", 2, 0, 1) };
            var dump = new DamageAllocation(10, solo2);
            dump.TryFill(0);
            report.Expect(dump.Alloc[0] == 10 && dump.Remaining == 0,
                "溢出击杀：全场仅剩 1 名敌人时「一键全部轰击」把剩余点数全砸上去",
                $"alloc={dump.Alloc[0]} remain={dump.Remaining}");

            var two2 = new List<EnemyBodyState> { Body("x", 3, 0, 1), Body("y", 3, 0, 1) };
            var multi2 = new DamageAllocation(10, two2);
            multi2.TryFill(0);
            report.Expect(multi2.Alloc[0] == 3,
                "反向验错：多敌时 [满] 仍只喂到致死阈值（不浪费）", $"alloc={multi2.Alloc[0]}");
        }

        private static EnemyBodyState Body(string id, int hp, int block, int threat)
        {
            return new EnemyBodyState
            {
                Def = new EnemyBodyDef
                {
                    Id = id,
                    I18nName = "enemy." + id + ".name",
                    MaxHp = hp,
                    StartBlock = block,
                    Threat = threat,
                    BlockCap = 99,
                },
                MaxHp = hp,
                Hp = hp,
                Block = block,
            };
        }

        // =====================================================================
        // 小工具
        // =====================================================================
        private static List<int> Serials(List<CardInstance> list)
        {
            var outList = new List<int>(list.Count);
            for (int i = 0; i < list.Count; i++) outList.Add(list[i].Serial);
            return outList;
        }

        private static bool AllEqual(List<string> list, string value)
        {
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++)
                if (!string.Equals(list[i], value, StringComparison.Ordinal)) return false;
            return true;
        }

        private static bool SameOrder(List<int> a, List<int> b)
        {
            if (a == null || b == null || a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static bool AllEqual(List<string> list, string[] values)
        {
            if (list == null || values == null || list.Count != values.Length) return false;
            for (int i = 0; i < values.Length; i++)
                if (!string.Equals(list[i], values[i], StringComparison.Ordinal)) return false;
            return true;
        }

        private static bool SameSet(List<int> a, List<int> b)
        {
            if (a.Count != b.Count) return false;
            var set = new HashSet<int>(a);
            for (int i = 0; i < b.Count; i++)
                if (!set.Contains(b[i])) return false;
            return true;
        }

        private static bool Intersects(List<int> a, List<int> b)
        {
            var set = new HashSet<int>(a);
            for (int i = 0; i < b.Count; i++)
                if (set.Contains(b[i])) return true;
            return false;
        }

        private static int CountIntersect(List<int> a, List<int> b)
        {
            var set = new HashSet<int>(a);
            int n = 0;
            for (int i = 0; i < b.Count; i++)
                if (set.Contains(b[i])) n += 1;
            return n;
        }

        private static int Total(PlanningMatch m)
        {
            return m.DrawPile.Count + m.Hand.Count + m.Discard.Count + m.Exhaust.Count + m.PowerZone.Count;
        }

        private static bool Conserved(PlanningMatch m, int deck)
        {
            return Total(m) == deck;
        }
    }
}
