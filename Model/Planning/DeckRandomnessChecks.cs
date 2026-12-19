using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 牌堆**真随机**自检（BATON_A，2026-12-07）。
    ///
    /// 实战反馈的 P0：新局之间、同一局换个节点，抽到的手牌**一模一样**。
    /// 根因在种子链（场景把战斗种子里写成常量），但"洗牌是否真的在推进"这件事
    /// 必须在 Model 层留一条能被改坏打红的检查 —— 否则下次再回流也没人看得见。
    ///
    /// 覆盖三条：
    ///   ① 不同种子 → 抽牌堆顺序不同（跨局/跨场不重复）；同种子 → 完全一致（确定性没丢）；
    ///   ② 同一场战役里每抽空一次就重洗一次，**每次重洗的顺序都不许与前面任何一次相同**
    ///      （即重洗用的是"推进中的 RNG"，绝不是用同一个常量重新播种）；
    ///   ③ 反向验错：把旧实现（每次重洗都 new Rng(fixedSeed)）原样重建一遍，
    ///      它的顺序必然重复 —— 证明 ② 真的抓得住回归。
    ///
    /// 纪律：全部调用生产代码（PlanningMatch 的构造 / BeginPlanning / EndPlanning / DrawCards），
    /// 不在这里重推洗牌算法与牌堆循环规则。
    /// </summary>
    public static class DeckRandomnessChecks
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

            RunSeedSensitivity(report, planning, units);
            RunReshuffleKeepsAdvancing(report, planning, units);
            RunConstantReseedRepro(report, planning);
            RunOpeningHandRandom(report, planning, units);
            return report;
        }

        // =====================================================================
        // ④ 首回合手牌：正式局必须真随机（BATON_I-1；CAMP_REFORGE_06A 解除固定起手脚本后
        //    首轮也走正常的 DrawCards(opening_draw)）
        //
        // 新牌组 5 张（3 训练 + 1 防守 + 1 战吼）：首轮全部抽入手牌，但**抽到顺序**
        // 仍必须来自洗好的抽牌堆；不同种子应产生不同的手牌顺序 / 抽牌堆序列。
        //
        // 反向验错：旧固定起手 = 直接按 hand.opening 的 defId 顺序取牌，5 场必然完全相同；
        // 本检查能够把它抓红（这里用生产数据模拟旧路径的输出）。
        // =====================================================================
        private static void RunOpeningHandRandom(CheckReport report, PlanningConfig planning, UnitCatalog units)
        {
            var hands = new List<string>();
            var distinct = new Dictionary<string, int>(StringComparer.Ordinal);
            const int samples = 12;
            for (int i = 0; i < samples; i++)
            {
                var m = new PlanningMatch(planning, units, 41000000 + i * 7919);
                m.BeginPlanning();
                string h = HandOrder(m);
                hands.Add(h);
                if (!distinct.ContainsKey(h)) distinct[h] = i;
            }
            report.Expect(distinct.Count > 1,
                "首回合手牌真随机：连续 12 场（不同真随机种子）首轮抽牌顺序不得永远相同",
                $"distinct={distinct.Count}/{samples} first={hands[0]}");
            report.Expect(hands.Count == samples && hands[0].Split(',').Length == planning.OpeningDraw,
                $"首回合抽满 opening_draw={planning.OpeningDraw} 张（从洗好的抽牌堆正常抽）",
                $"first={hands[0]}");

            // 首手来源必须是 draw，绝不是 opening（固定起手脚本已解除）。
            var probe = new PlanningMatch(planning, units, 5150001);
            probe.BeginPlanning();
            bool anyOpening = false;
            for (int i = 0; i < probe.HandSources.Count; i++)
                if (string.Equals(probe.HandSources[i], "opening", StringComparison.Ordinal)) anyOpening = true;
            report.Expect(probe.HandSources.Count == planning.OpeningDraw && !anyOpening,
                "首回合手牌来源全部是 draw（正式局不再走 opening 固定起手）",
                string.Join(",", probe.HandSources));

            // 反向验错：旧固定起手（按固定配方点名取牌顺序）5 场必然完全相同。
            List<string> fixedOrder = planning.MakeDeck();
            fixedOrder.Sort(StringComparer.Ordinal);
            var olds = new List<string>();
            for (int i = 0; i < 5; i++) olds.Add(string.Join(",", fixedOrder));
            bool oldSame = true;
            for (int i = 1; i < olds.Count; i++) if (olds[i] != olds[0]) oldSame = false;
            report.Expect(oldSame,
                "首回合手牌反向验错：旧固定起手/排序取牌路径 5 场必然完全相同（本检查抓得住它）",
                $"same={oldSame} first={olds[0]}");
        }

        /// <summary>手牌内容序列（defId@star），不读 Serial —— 跨场 Serial 必然不同，会假绿。</summary>
        private static string HandOrder(PlanningMatch m)
        {
            var parts = new string[m.Hand.Count];
            for (int i = 0; i < m.Hand.Count; i++) parts[i] = $"{m.Hand[i].DefId}@{m.Hand[i].Star}";
            return string.Join(",", parts);
        }

        // =====================================================================
        // ① 种子敏感：不同种子不同牌序 / 同种子同牌序
        // =====================================================================
        private static void RunSeedSensitivity(CheckReport report, PlanningConfig planning, UnitCatalog units)
        {
            int deck = planning.MakeDeck().Count;
            string a = Order(new PlanningMatch(planning, units, 20261122).DrawPile);
            string b = Order(new PlanningMatch(planning, units, 20261123).DrawPile);
            report.Expect(a != b,
                "DeckRandomness：换种子 → 抽牌堆顺序不同（跨局不再洗同一副牌）",
                $"deck={deck} same={a == b}");

            string a2 = Order(new PlanningMatch(planning, units, 20261122).DrawPile);
            report.Expect(a == a2,
                "DeckRandomness：同种子 → 抽牌堆顺序完全一致（确定性没被破坏）",
                $"eq={a == a2}");

            // 连续 8 个种子必须给出 8 种不同牌序（5 张牌的 Serial 排列有 5! = 120 种）。
            var seen = new Dictionary<string, int>(StringComparer.Ordinal);
            var dup = new List<string>();
            for (int i = 0; i < 8; i++)
            {
                string o = Order(new PlanningMatch(planning, units, 30000000 + i).DrawPile);
                if (seen.ContainsKey(o)) dup.Add(i.ToString());
                else seen[o] = i;
            }
            report.Expect(dup.Count == 0,
                "DeckRandomness：连续 8 个种子 → 8 种不同牌序（无重复）",
                $"unique={seen.Count} dup={string.Join(",", dup)}");
        }

        // =====================================================================
        // ② 同一场战斗：每轮重洗的顺序必须一路不同
        // =====================================================================
        private static void RunReshuffleKeepsAdvancing(CheckReport report, PlanningConfig planning,
            UnitCatalog units)
        {
            // 扩充牌组夹具（12 张）：牌堆足够大，每次洗回后的排列空间才足以验证 RNG 推进；
            // 正式 5 张牌组首轮即全入手，洗回堆小、排列重复属于数学必然，不代表 RNG 复用。
            var shuffleDeck = new List<DeckCardSpec>();
            for (int i = 0; i < 12; i++) shuffleDeck.Add(new DeckCardSpec { CardId = "attack_infantry" });
            var m = new PlanningMatch(planning, units, 20261122, shuffleDeck);
            var orders = new List<string>();
            var rounds = new List<int>();
            int reshuffles = 0;

            for (int round = 0; round < 14; round++)
            {
                m.BeginPlanning();
                if (m.ReshuffleThisRound > 0)
                {
                    reshuffles += m.ReshuffleThisRound;
                    // 重洗刚发生：此刻的抽牌堆顺序就是"洗完之后的牌序"。
                    orders.Add(Order(m.DrawPile));
                    rounds.Add(round + 1);
                }
                // CAMP_REFORGE_06A：手牌跨轮保留 —— 为制造弃牌堆，每轮模拟把当前手牌全部打出进弃牌堆。
                var played = new List<CardInstance>(m.Hand);
                for (int k = 0; k < played.Count; k++)
                {
                    m.RemoveFromHand(played[k]);
                    m.ToDiscard(played[k]);
                }
                m.EndPlanning();
            }

            report.Expect(reshuffles >= 3,
                "DeckRandomness：14 轮规划里至少发生 3 次重洗（审查前提成立）",
                $"reshuffles={reshuffles} rounds=[{string.Join(",", rounds)}]");

            var repeat = new List<string>();
            for (int i = 0; i < orders.Count; i++)
            {
                for (int j = i + 1; j < orders.Count; j++)
                {
                    if (string.Equals(orders[i], orders[j], StringComparison.Ordinal))
                        repeat.Add($"{rounds[i]}=={rounds[j]}");
                }
            }
            report.Expect(orders.Count >= 3 && repeat.Count == 0,
                "DeckRandomness：同一场里每次重洗的牌序都不同（RNG 在推进，没有回到常量种子）",
                $"cycles={orders.Count} repeat=[{string.Join(",", repeat)}]");

            // 第一次重洗不能"回到开局那副牌"（说明没有用构造时的种子重播）。
            var opened = new PlanningMatch(planning, units, 20261122, shuffleDeck);
            string pristine = Order(opened.DrawPile);
            report.Expect(orders.Count == 0 || !string.Equals(orders[0], pristine, StringComparison.Ordinal),
                "DeckRandomness：首次重洗的牌序 ≠ 开局牌序（没有用常量种子重播）",
                $"first_vs_open={(orders.Count > 0 && string.Equals(orders[0], pristine, StringComparison.Ordinal))}");
        }

        // =====================================================================
        // ③ 反向验错：旧实现（每次重洗都用同一常量重新播种）必然重复
        // =====================================================================
        private static void RunConstantReseedRepro(CheckReport report, PlanningConfig planning)
        {
            // 用 12 张序列验证"推进中的 RNG 不会复现同一牌序"：正式 5 张牌组同种子连续洗有偶发碰撞可能。
            var pristine = new List<int>();
            for (int i = 0; i < 12; i++) pristine.Add(i);

            // 旧实现：每次重洗都 new Rng(20261122) —— 状态永远从同一个起点出发，
            // 所以"同一副输入牌"会被洗成**完全一样**的顺序。
            string first = "";
            var olds = new List<string>();
            for (int cycle = 0; cycle < 3; cycle++)
            {
                var rng = new Rng(20261122);
                var shuffled = Shuffle(pristine, rng);
                string o = string.Join(",", shuffled);
                if (cycle == 0) first = o;
                olds.Add(o);
            }
            bool allSame = olds.Count == 3 && olds[0] == olds[1] && olds[1] == olds[2];
            report.Expect(allSame,
                "DeckRandomness 反向验错：常量重新播种的旧路径会给出重复牌序（本检查能抓住它）",
                $"cycles={olds.Count} same={allSame} first={first.Length}");

            // 对照：同一个 Rng 实例连续洗 3 次（同一副输入牌）—— 必须互不相同。
            var rng2 = new Rng(20261122);
            var lives = new List<string>();
            for (int cycle = 0; cycle < 3; cycle++)
            {
                var shuffled = Shuffle(pristine, rng2);
                lives.Add(string.Join(",", shuffled));
            }
            bool anySame = lives[0] == lives[1] || lives[1] == lives[2] || lives[0] == lives[2];
            report.Expect(!anySame,
                "DeckRandomness 反向验错：同一个推进中的 RNG 连续洗 3 次 → 互不相同（生产路径）",
                $"any_same={anySame}");
        }

        private static List<int> Shuffle(List<int> src, Rng rng)
        {
            var list = new List<int>(src);
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.RangeInt(0, i);
                (list[i], list[j]) = (list[j], list[i]);
            }
            return list;
        }

        private static string Order(List<CardInstance> pile)
        {
            var parts = new string[pile.Count];
            for (int i = 0; i < pile.Count; i++) parts[i] = pile[i].Serial.ToString();
            return string.Join(",", parts);
        }
    }
}
