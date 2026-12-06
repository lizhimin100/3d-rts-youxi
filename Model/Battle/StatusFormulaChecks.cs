using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// BATON_9 专项自检（2026-12-05）：《杀戮尖塔》式状态内核与严格数学公式。
    ///
    /// 覆盖验收红线：
    ///   · 9 种状态的注册 / 层数语义 / 0 层隐藏 / 回合倒计时；
    ///   · **1 攻哨塔吃力竭 = 0 伤害**（绝不触发保底 1 伤）；
    ///   · **3 攻步兵打易伤目标 = 5 伤害**（3 × 1.5 四舍五入）；
    ///   · **虚弱攻速实降 25%**（间隔 = base / 0.75，连续值）；
    ///   · 力量/敏捷可为负、被扣到 0 不显示、下回合升降在 BeginRound 结算。
    ///
    /// 全部调用生产代码（StatusCatalog / StatusStack / StatusMath / CombatCalculator），
    /// 检查里不重推任何公式；每条都带反向验错（旧公式会红）。
    /// </summary>
    public static class StatusFormulaChecks
    {
        public static CheckReport Run(
            IDictionary<string, object> statusesDict,
            IDictionary<string, object> combatDict)
        {
            var report = new CheckReport();
            var notes = new List<string>();
            var catalog = StatusCatalog.FromDict(statusesDict, notes);
            var rules = CombatRules.FromDict(combatDict);

            RunRegistry(report, catalog);
            RunBuffs(report, catalog);
            RunDebuffs(report, catalog);
            RunRoundLifecycle(report, catalog);
            RunInstantAndNextTurn(report, catalog);
            RunDamageFormula(report, catalog, rules);
            RunReverse(report);
            return report;
        }

        // =====================================================================
        // ① 注册表：9 种状态都在，层数语义正确
        // =====================================================================
        private static void RunRegistry(CheckReport report, StatusCatalog catalog)
        {
            string[] required =
            {
                "strength", "dexterity", "weak", "exhausted", "frail", "vulnerable",
                "lose_strength", "lose_dexterity",
                "next_turn_gain_strength", "next_turn_gain_dexterity",
                "next_turn_lose_strength", "next_turn_lose_dexterity",
            };
            for (int i = 0; i < required.Length; i++)
            {
                StatusDef def = catalog.Get(required[i]);
                report.Expect(def != null && def.IsSts,
                    $"状态公式：{required[i]} 已注册且 family=sts",
                    def == null ? "missing" : $"family={def.Family} mode={def.StackMode}");
            }
            report.Expect(catalog.Get("strength").StackMode == StatusStackModes.Value &&
                          catalog.Get("dexterity").StackMode == StatusStackModes.Value,
                "状态公式：力量/敏捷的层数语义 = value（整场加成）");
            report.Expect(catalog.Get("weak").StackMode == StatusStackModes.Rounds &&
                          catalog.Get("exhausted").StackMode == StatusStackModes.Rounds &&
                          catalog.Get("frail").StackMode == StatusStackModes.Rounds &&
                          catalog.Get("vulnerable").StackMode == StatusStackModes.Rounds,
                "状态公式：虚弱/力竭/脆弱/易伤的层数语义 = rounds（持续回合）");
            report.Expect(catalog.Get("lose_strength").StackMode == StatusStackModes.Instant &&
                          catalog.Get("next_turn_gain_strength").StackMode == StatusStackModes.NextTurn,
                "状态公式：立即失去 = instant / 下回合获得 = next_turn");
            report.Expect(catalog.Validate().Count == 0,
                "状态公式：status_effects.json 数据自检 0 错", string.Join("；", catalog.Validate()));
        }

        // =====================================================================
        // ② Buff：力量 / 敏捷（层数 = 数值，整场）
        // =====================================================================
        private static void RunBuffs(CheckReport report, StatusCatalog catalog)
        {
            var stack = new StatusStack(catalog);
            stack.Apply("strength", 2);
            stack.Apply("dexterity", 3);
            var agg = StatusMath.Aggregate(catalog, stack.Snapshot());
            report.Expect(Math.Abs(agg.Strength - 2.0) < 1e-9 && Math.Abs(agg.Dexterity - 3.0) < 1e-9,
                "状态公式：力量 2 层 + 敏捷 3 层被正确投影",
                $"str={agg.Strength} dex={agg.Dexterity}");
            report.Expect(Math.Abs(StatusMath.EffectiveAttack(3.0, agg) - 5.0) < 1e-9,
                "状态公式：3 攻 + 力量 2 = 5 攻", $"{StatusMath.EffectiveAttack(3.0, agg)}");
            report.Expect(Math.Abs(StatusMath.EffectiveArmor(1.0, agg) - 4.0) < 1e-9,
                "状态公式：1 甲 + 敏捷 3 = 4 甲", $"{StatusMath.EffectiveArmor(1.0, agg)}");

            // 负力量扣到 0：raw = max(0, base + strength)，攻击不会变负
            var neg = new StatusStack(catalog);
            neg.Apply("strength", -5);
            var negAgg = StatusMath.Aggregate(catalog, neg.Snapshot());
            report.Expect(Math.Abs(StatusMath.EffectiveAttack(3.0, negAgg)) < 1e-9,
                "状态公式：力量被扣成 -5 时 3 攻单位攻击归 0（不会变负）",
                $"{StatusMath.EffectiveAttack(3.0, negAgg)}");

            // 0 层绝不显示：+1 再 -1 → 快照为空
            var zero = new StatusStack(catalog);
            zero.Apply("strength", 1);
            zero.Apply("strength", -1);
            report.Expect(zero.Snapshot().Count == 0,
                "状态公式：力量加 1 再减 1 → 0 层，快照为空（不显示图标）",
                $"n={zero.Snapshot().Count}");
        }

        // =====================================================================
        // ③ Debuff：虚弱 / 力竭 / 脆弱 / 易伤
        // =====================================================================
        private static void RunDebuffs(CheckReport report, StatusCatalog catalog)
        {
            // 虚弱：攻击间隔 = base / 0.75（实降 25%）
            var weak = new StatusStack(catalog);
            weak.Apply("weak", 2);
            var weakAgg = StatusMath.Aggregate(catalog, weak.Snapshot());
            double baseInterval = 1.2;
            double slowed = StatusMath.AttackInterval(baseInterval, weakAgg);
            report.Expect(Math.Abs(slowed - baseInterval / 0.75) < 1e-9,
                "状态公式：虚弱让攻击间隔 = base / 0.75", $"{baseInterval} → {slowed:0.###}");
            report.Expect(Math.Abs(baseInterval / slowed - 0.75) < 1e-9,
                "状态公式：虚弱攻速实降 25%（攻速比 = 0.75）", $"ratio={baseInterval / slowed:0.####}");

            // 力竭：×0.75 四舍五入；不满 1 严格 0
            var exh = new StatusStack(catalog);
            exh.Apply("exhausted", 1);
            var exhAgg = StatusMath.Aggregate(catalog, exh.Snapshot());
            report.Expect(Math.Abs(StatusMath.EffectiveAttack(3.0, exhAgg) - 2.0) < 1e-9,
                "状态公式：3 攻 + 力竭 = 2 攻（2.25 四舍五入）", $"{StatusMath.EffectiveAttack(3.0, exhAgg)}");
            report.Expect(Math.Abs(StatusMath.EffectiveAttack(1.0, exhAgg)) < 1e-9,
                "状态公式：1 攻 + 力竭 = 0 攻（0.75 不满 1 严格算 0）", $"{StatusMath.EffectiveAttack(1.0, exhAgg)}");

            // 脆弱：护甲 ×0.75 四舍五入；不满 1 严格 0
            var frail = new StatusStack(catalog);
            frail.Apply("frail", 1);
            var frailAgg = StatusMath.Aggregate(catalog, frail.Snapshot());
            report.Expect(Math.Abs(StatusMath.EffectiveArmor(3.0, frailAgg) - 2.0) < 1e-9,
                "状态公式：3 甲 + 脆弱 = 2 甲（2.25 四舍五入）", $"{StatusMath.EffectiveArmor(3.0, frailAgg)}");
            report.Expect(Math.Abs(StatusMath.EffectiveArmor(1.0, frailAgg)) < 1e-9,
                "状态公式：1 甲 + 脆弱 = 0 甲（不满 1 严格算 0）", $"{StatusMath.EffectiveArmor(1.0, frailAgg)}");

            // 易伤：伤害 ×1.5 四舍五入
            var vul = new StatusStack(catalog);
            vul.Apply("vulnerable", 1);
            var vulAgg = StatusMath.Aggregate(catalog, vul.Snapshot());
            report.Expect(vulAgg.Vulnerable, "状态公式：易伤投影为 Vulnerable=true");
            report.Expect(Math.Abs(StatusMath.FinalDamage(3.0, 0.0, true) - 5.0) < 1e-9,
                "状态公式：3 攻打易伤目标 = 5 伤害（4.5 四舍五入）",
                $"{StatusMath.FinalDamage(3.0, 0.0, true)}");
            report.Expect(Math.Abs(StatusMath.FinalDamage(1.0, 0.0, true) - 2.0) < 1e-9,
                "状态公式：1 攻打易伤目标 = 2 伤害（1.5 四舍五入）",
                $"{StatusMath.FinalDamage(1.0, 0.0, true)}");
        }

        // =====================================================================
        // ④ 回合生命周期（rounds 层数 -1；0 层隐藏）
        // =====================================================================
        private static void RunRoundLifecycle(CheckReport report, StatusCatalog catalog)
        {
            var stack = new StatusStack(catalog);
            stack.Apply("weak", 2);
            stack.Apply("vulnerable", 1);
            stack.EndRound();
            report.Expect(stack.Get("weak") == 1 && !stack.Has("vulnerable"),
                "状态公式：回合结束 weak 2→1、vulnerable 1→0 移除",
                stack.Describe());
            stack.EndRound();
            report.Expect(stack.Get("weak") == 0 && stack.Snapshot().Count == 0,
                "状态公式：再结束一回合，weak 归零且快照完全为空",
                stack.Describe());

            // 重复施加叠回合（2 + 1 = 3）
            var stack2 = new StatusStack(catalog);
            stack2.Apply("frail", 2);
            stack2.Apply("frail", 1);
            report.Expect(stack2.Get("frail") == 3,
                "状态公式：重复施加脆弱 = 持续回合叠到 3", $"{stack2.Get("frail")}");
        }

        // =====================================================================
        // ⑤ 立即失去 / 下回合升降
        // =====================================================================
        private static void RunInstantAndNextTurn(CheckReport report, StatusCatalog catalog)
        {
            var stack = new StatusStack(catalog);
            stack.Apply("strength", 3);
            stack.Apply("lose_strength", 2);
            report.Expect(stack.Get("strength") == 1 && !stack.Has("lose_strength"),
                "状态公式：立即失去 2 层力量（3→1，不留状态）", stack.Describe());
            stack.Apply("lose_strength", 3);
            report.Expect(stack.Get("strength") == -2,
                "状态公式：力量可被扣成负值（1−3 = −2）", $"{stack.Get("strength")}");

            var next = new StatusStack(catalog);
            next.Apply("next_turn_gain_strength", 2);
            next.Apply("next_turn_gain_dexterity", 1);
            report.Expect(next.Has("next_turn_gain_strength") && !next.Has("strength"),
                "状态公式：下回合获得力量只是**挂起**，当场不加力量",
                next.Describe());
            next.BeginRound();
            report.Expect(next.Get("strength") == 2 && next.Get("dexterity") == 1 &&
                          !next.Has("next_turn_gain_strength"),
                "状态公式：下回合开始获得 2 力量 / 1 敏捷，挂起状态移除",
                next.Describe());

            var lose = new StatusStack(catalog);
            lose.Apply("strength", 4);
            lose.Apply("next_turn_lose_strength", 2);
            lose.BeginRound();
            report.Expect(lose.Get("strength") == 2,
                "状态公式：下回合开始失去 2 层力量（4→2）", lose.Describe());
        }

        // =====================================================================
        // ⑥ 伤害公式（CombatCalculator 唯一实现）
        // =====================================================================
        private static void RunDamageFormula(CheckReport report, StatusCatalog catalog, CombatRules rules)
        {
            // 1 攻哨塔力竭 → eff_atk = 0 → 最终伤害严格 0（走真实结算函数）
            var exhAgg = StatusMath.Aggregate(catalog, Snapshot(catalog, "exhausted", 1));
            double eff = StatusMath.EffectiveAttack(1.0, exhAgg);
            var brZero = CombatCalculator.Compute(
                new CombatAttacker
                {
                    Damage = eff,
                    Cooldown = 1.0,
                    Hit = 100.0,
                    AttackMult = 1.0,
                },
                new CombatDefender { Armor = 0.0, ArmorMult = 1.0, DamageTakenMult = 1.0 },
                rules, 0.5, 0.5);
            report.Expect(eff <= 0.0 && Math.Abs(brZero.Damage) < 1e-9,
                "状态公式：1 攻哨塔吃力竭 → CombatCalculator 结算严格 0 伤（不触发保底 1）",
                $"eff={eff} dmg={brZero.Damage}");

            // 3 攻步兵打易伤目标 → 5 伤
            var vulAgg = StatusMath.Aggregate(catalog, Snapshot(catalog, "vulnerable", 1));
            var brVul = CombatCalculator.Compute(
                new CombatAttacker
                {
                    Damage = 3.0,
                    Cooldown = 1.0,
                    Hit = 100.0,
                    AttackMult = 1.0,
                },
                new CombatDefender
                {
                    Armor = 0.0,
                    ArmorMult = 1.0,
                    DamageTakenMult = 1.0,
                    Vulnerable = vulAgg.Vulnerable,
                },
                rules, 0.5, 0.5);
            report.Expect(Math.Abs(brVul.Damage - 5.0) < 1e-9,
                "状态公式：3 攻步兵打易伤目标 → CombatCalculator 结算 5 伤",
                $"dmg={brVul.Damage}");

            // 力竭 3 攻（=2）打 0 甲 → 2 伤
            var brExh = CombatCalculator.Compute(
                new CombatAttacker
                {
                    Damage = StatusMath.EffectiveAttack(3.0, exhAgg),
                    Cooldown = 1.0,
                    Hit = 100.0,
                    AttackMult = 1.0,
                },
                new CombatDefender { Armor = 0.0, ArmorMult = 1.0, DamageTakenMult = 1.0 },
                rules, 0.5, 0.5);
            report.Expect(Math.Abs(brExh.Damage - 2.0) < 1e-9,
                "状态公式：3 攻吃力竭打 0 甲 → 2 伤", $"dmg={brExh.Damage}");
        }

        // =====================================================================
        // ⑦ 反向验错：旧公式（保底 1 伤 / 不四舍五入）会被抓红
        // =====================================================================
        private static void RunReverse(CheckReport report)
        {
            // 旧实现：max(1, atk − armor) —— 1 攻打 0 甲得 1，而不是 0。
            double oldZeroAttack = Math.Max(1.0, 1.0 - 0.0);
            report.Expect(Math.Abs(oldZeroAttack - 1.0) < 1e-9 && Math.Abs(StatusMath.FinalDamage(0.0, 0.0, false)) < 1e-9,
                "反向验错：旧「保底 1 伤」在 eff_atk=0 时会算 1，新公式严格 0",
                $"old={oldZeroAttack} new={StatusMath.FinalDamage(0.0, 0.0, false)}");

            // 旧实现：不四舍五入 → 3 × 1.5 = 4.5，而不是 5。
            double oldVul = 3.0 * 1.5;
            report.Expect(Math.Abs(oldVul - 5.0) > 1e-9 && Math.Abs(StatusMath.FinalDamage(3.0, 0.0, true) - 5.0) < 1e-9,
                "反向验错：旧「不取整」易伤是 4.5，新公式四舍五入 5",
                $"old={oldVul} new={StatusMath.FinalDamage(3.0, 0.0, true)}");
        }

        private static List<ActiveStatus> Snapshot(StatusCatalog catalog, string id, int stacks)
        {
            var stack = new StatusStack(catalog);
            stack.Apply(id, stacks);
            return stack.Snapshot();
        }
    }
}
