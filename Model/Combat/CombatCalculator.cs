using System;

namespace WarIsland.Model
{
    /// <summary>攻方一次出手的输入（纯数据）。</summary>
    public struct CombatAttacker
    {
        /// <summary>单次基础伤害（未乘暴击/护甲/克制）。</summary>
        public double Damage;

        /// <summary>攻击间隔（秒），只给期望 DPS 用。</summary>
        public double Cooldown;

        /// <summary>伤害类型下标（0..3）。</summary>
        public int AttackType;

        /// <summary>命中（百分数，基准 100）。</summary>
        public double Hit;

        /// <summary>暴击率（0..1，不是百分数）。</summary>
        public double CritChance;

        /// <summary>暴击倍率；&lt;=0 时用规则默认（2 倍）。</summary>
        public double CritMultiplier;

        /// <summary>固定护甲穿透（先乘百分比，再减固定值）。</summary>
        public double ArmorPenFlat;

        /// <summary>百分比护甲穿透（0..1）。</summary>
        public double ArmorPenPct;

        /// <summary>攻击倍率（星级/策略）；&lt;=0 视为 1（默认结构体不写也不该变成 0 伤）。</summary>
        public double AttackMult;

        /// <summary>攻击状态加减值（红剑/破剑）：低数值体系里直接加在攻击上。</summary>
        public double AttackAdd;
    }

    /// <summary>防方一次承伤的输入（纯数据）。</summary>
    public struct CombatDefender
    {
        /// <summary>基础护甲（可以是负数：负甲增伤）。</summary>
        public double Armor;

        /// <summary>护甲类型下标（0..3）。</summary>
        public int ArmorType;

        /// <summary>闪避（百分数，基准 0）。</summary>
        public double Dodge;

        /// <summary>护甲倍率（策略“坚壁”）；&lt;=0 视为 1。</summary>
        public double ArmorMult;

        /// <summary>最终承伤倍率（遗物/减法光环）；&lt;=0 视为 1。</summary>
        public double DamageTakenMult;

        /// <summary>
        /// 易伤（BATON_9）：`final = max(1, Round(base × 1.5))`。
        /// 与 <see cref="DamageTakenMult"/> 分开：易伤走"四舍五入 + 保底 1"的 StS 口径，
        /// 遗物乘区仍然是连续值。
        /// </summary>
        public bool Vulnerable;
    }

    /// <summary>一次结算的完整拆解（给 UI / 检查 / 复盘看，不用再反推）。</summary>
    public struct DamageBreakdown
    {
        public bool Hit;
        public double HitChance;
        public bool Crit;
        public double EffectiveArmor;
        /// <summary>六步公式的护甲承伤系数；减法公式恒为 1（读数兼容用）。</summary>
        public double ArmorTaken;
        /// <summary>旧口径的克制倍率（减法公式下恒为 1，读数兼容用）。</summary>
        public double Counter;
        /// <summary>减法公式的克制加减值（-5..+5）；六步公式下恒为 0。</summary>
        public int CounterBonus;
        public double Damage;
        /// <summary>跳字反馈等级：暴击/克制 = 红，被抵抗 = 白，普通 = 常规色。</summary>
        public DamageFeedback Feedback;

        /// <summary>跨语言 key（normal / crit_or_counter / resisted / miss）。</summary>
        public string FeedbackKey => CombatTypes.FeedbackKey(Feedback);
    }

    /// <summary>
    /// 6 步伤害结算 —— **全游戏唯一实现**（2026-11-21 规格，2026-11-24 收成 4×4）。
    ///
    /// 2026-11-28 第 1 棒：默认切换为**低数值减法**（`damage_model = subtract`）：
    ///   基础伤害 = max(min_damage, 攻击 + 攻击状态 − 有效护甲 + 克制加减)
    /// 六步公式保留为 `six_step` 分支（老存档 / 老检查 / 将来高数值模式仍可用），
    /// 两套公式都在这一个函数里，**绝不允许 Screens 或第二份 C# 再算一遍**。
    ///
    /// 减法分支的顺序：
    ///   1) 命中（`dodge_enabled=false` 时恒定命中）；
    ///   2) 暴击（`crit_enabled=false` 时永不暴击）；
    ///   3) 有效护甲 = 基础护甲 × 护甲倍率 × (1 - 百分比穿透) - 固定穿透；
    ///   4) 克制加减 = counter_table[row][col]（JSON 里就是 -2..+2 的整数）；
    ///   5) 伤害 = max(1, 攻击 − 有效护甲 + 克制加减)，再乘攻击/承伤倍率；
    ///   6) 跳字分级：克制 &gt; 0 红字、&lt; 0 白字。
    ///
    /// 六步分支保持原样：
    ///   命中 → 暴击 → 有效护甲 → 护甲承伤 1/(1+甲×0.06) → 克制倍率 → 连乘。
    ///
    /// 纯函数：随机数由调用方传入 [0,1)，同输入必然同输出。
    /// </summary>
    public static class CombatCalculator
    {
        /// <summary>命中率：MAX(命中 - 闪避, 0) / 100，夹到 [0,1]。</summary>
        public static double HitChance(double hit, double dodge)
        {
            double raw = (hit - dodge) / 100.0;
            if (double.IsNaN(raw) || raw <= 0.0) return 0.0;
            return raw >= 1.0 ? 1.0 : raw;
        }

        /// <summary>有效护甲 = 基础护甲 × (1 - 百分比穿透) - 固定穿透。</summary>
        public static double EffectiveArmor(double baseArmor, double penPct, double penFlat)
        {
            double pct = Clamp01(penPct);
            double flat = penFlat > 0.0 ? penFlat : 0.0;
            return baseArmor * (1.0 - pct) - flat;
        }

        /// <summary>
        /// 护甲承伤比例（**六步公式专用**）：
        ///   &gt;=0：1/(1 + 有效护甲×0.06)（永远小于等于 1，不会变成 0）；
        ///   &lt;0 ：MIN(1 - 有效护甲×0.06, 3)（负甲最多 3 倍）。
        /// 减法公式不用它，但桥接读数仍返回它（保持旧探针字段可读）。
        /// </summary>
        public static double ArmorDamageTaken(double effectiveArmor, CombatRules rules)
        {
            if (double.IsNaN(effectiveArmor)) return 1.0;
            double scale = rules != null && rules.ArmorScale > 0.0 ? rules.ArmorScale : CombatRules.SpecArmorScale;
            if (effectiveArmor >= 0.0)
                return 1.0 / (1.0 + effectiveArmor * scale);

            double cap = rules != null && rules.NegativeArmorCap > 0.0
                ? rules.NegativeArmorCap
                : CombatRules.SpecNegativeArmorCap;
            double taken = 1.0 - effectiveArmor * scale;
            return taken < cap ? taken : cap;
        }

        /// <summary>克制倍率（六步公式；表无效时返回 1.0，不把坏数据变成 0 伤）。</summary>
        public static double CounterMultiplier(CombatRules rules, int attackType, int armorType)
        {
            return rules != null ? rules.Counter(attackType, armorType) : 1.0;
        }

        /// <summary>克制加减值（减法公式；表无效时返回 0）。</summary>
        public static int CounterBonus(CombatRules rules, int attackType, int armorType)
        {
            return rules != null ? rules.CounterBonusOf(attackType, armorType) : 0;
        }

        /// <summary>暴击倍率：攻方没写就用规则默认（2 倍）。</summary>
        public static double CritMultiplierOf(in CombatAttacker attacker, CombatRules rules)
        {
            if (attacker.CritMultiplier > 0.0) return attacker.CritMultiplier;
            return rules != null && rules.CritMultiplier > 0.0
                ? rules.CritMultiplier
                : CombatRules.SpecCritMultiplier;
        }

        /// <summary>这一场是否走低数值减法（规则空 = 规格默认，True）。</summary>
        public static bool IsSubtract(CombatRules rules)
        {
            return rules == null || rules.DamageModel == CombatRules.ModelSubtract;
        }

        /// <summary>一次结算（按当前伤害模型的顺序）。rollHit / rollCrit ∈ [0,1)。</summary>
        public static DamageBreakdown Compute(
            in CombatAttacker attacker,
            in CombatDefender defender,
            CombatRules rules,
            double rollHit,
            double rollCrit)
        {
            var br = new DamageBreakdown();
            bool subtract = IsSubtract(rules);

            // 1) 命中：闪避开关关掉时恒定命中（低数值期不做 miss，避免"空砍"读不懂）
            bool dodgeOn = rules == null || rules.DodgeEnabled;
            br.HitChance = dodgeOn ? HitChance(attacker.Hit, defender.Dodge) : 1.0;
            double rHit = ClampRoll(rollHit);
            br.Hit = dodgeOn ? (br.HitChance >= 1.0 || rHit < br.HitChance) : true;

            // 2) 暴击（没命中 / 开关关掉都不判）
            bool critOn = rules != null && rules.CritEnabled;
            double critChance = Clamp01(attacker.CritChance);
            double rCrit = ClampRoll(rollCrit);
            br.Crit = critOn && br.Hit && rCrit < critChance;
            double critMult = br.Crit ? CritMultiplierOf(attacker, rules) : 1.0;

            // 3) 有效护甲
            double armorMult = defender.ArmorMult > 0.0 ? defender.ArmorMult : 1.0;
            br.EffectiveArmor = EffectiveArmor(defender.Armor * armorMult, attacker.ArmorPenPct, attacker.ArmorPenFlat);

            double attackMult = attacker.AttackMult > 0.0 ? attacker.AttackMult : 1.0;
            double takenMult = defender.DamageTakenMult > 0.0 ? defender.DamageTakenMult : 1.0;
            double baseDamage = attacker.Damage > 0.0 ? attacker.Damage : 0.0;

            if (subtract)
            {
                // 4) 克制加减（JSON 里的整数表，正 = 克制、负 = 被抵抗）
                br.CounterBonus = CounterBonus(rules, attacker.AttackType, defender.ArmorType);
                br.Counter = 1.0;
                br.ArmorTaken = 1.0;

                // 5) 跳字反馈：在命中/克制都算完之后定级（减法是加/减值，不是倍率）
                if (!br.Hit) br.Feedback = DamageFeedback.Miss;
                else if (br.Crit || br.CounterBonus > 0) br.Feedback = DamageFeedback.CritOrCounter;
                else if (br.CounterBonus < 0) br.Feedback = DamageFeedback.Resisted;
                else br.Feedback = DamageFeedback.Normal;

                if (!br.Hit)
                {
                    br.Damage = 0.0;
                    return br;
                }
                if (baseDamage <= 0.0)
                {
                    // BATON_9：eff_atk = 0（力竭把 1 攻打成 0）→ 本次攻击**严格 0 伤害**，
                    // 绝不走 max(1, …) 的保底。这是「1 攻哨塔吃力竭彻底哑火」的红线。
                    br.Damage = 0.0;
                    return br;
                }
                double minDamage = rules != null && rules.MinDamage > 0 ? rules.MinDamage : 1.0;
                // BATON_9 公式铁律：base = max(1, eff_atk + 旧红剑修正 − eff_arm + 克制加减)。
                // 克制加减是 2026-11-24 冻结的核心规则（combat.json counter_table）；
                // BATON_9 只焊状态运算顺序（力量/力竭/脆弱/易伤），不废除克制。
                double raw = baseDamage + attacker.AttackAdd - br.EffectiveArmor + br.CounterBonus;
                double baseDmg = Math.Max(minDamage, raw);
                if (defender.Vulnerable)
                    baseDmg = Math.Max(minDamage, StatusMath.RoundToInt(baseDmg * 1.5));
                double dmg = baseDmg * critMult * attackMult * takenMult;
                if (double.IsNaN(dmg) || dmg < 0.0) dmg = 0.0;
                // 保底：任何倍率都不许把"打中了"变成 0
                if (br.Hit && dmg < minDamage) dmg = minDamage;
                br.Damage = dmg;
                return br;
            }

            // ---- 六步公式（旧口径，保留） ----
            br.ArmorTaken = ArmorDamageTaken(br.EffectiveArmor, rules);
            br.Counter = CounterMultiplier(rules, attacker.AttackType, defender.ArmorType);
            br.CounterBonus = 0;

            if (!br.Hit) br.Feedback = DamageFeedback.Miss;
            else if (br.Crit || br.Counter > 1.0 + 1e-9) br.Feedback = DamageFeedback.CritOrCounter;
            else if (br.Counter < 1.0 - 1e-9) br.Feedback = DamageFeedback.Resisted;
            else br.Feedback = DamageFeedback.Normal;

            if (!br.Hit)
            {
                br.Damage = 0.0;
                return br;
            }
            double dmg6 = baseDamage * critMult * br.ArmorTaken * br.Counter * attackMult * takenMult;
            if (double.IsNaN(dmg6) || dmg6 < 0.0) dmg6 = 0.0;
            br.Damage = dmg6;
            return br;
        }

        /// <summary>期望单次伤害（纯数学；和 Compute 同一套分支）。</summary>
        public static double ExpectedDamage(
            in CombatAttacker attacker,
            in CombatDefender defender,
            CombatRules rules)
        {
            bool dodgeOn = rules == null || rules.DodgeEnabled;
            double hitChance = dodgeOn ? HitChance(attacker.Hit, defender.Dodge) : 1.0;
            if (hitChance <= 0.0) return 0.0;

            bool critOn = rules != null && rules.CritEnabled;
            double critChance = critOn ? Clamp01(attacker.CritChance) : 0.0;
            double critMult = CritMultiplierOf(attacker, rules);
            double critFactor = 1.0 + critChance * (critMult - 1.0);

            double armorMult = defender.ArmorMult > 0.0 ? defender.ArmorMult : 1.0;
            double effectiveArmor = EffectiveArmor(defender.Armor * armorMult, attacker.ArmorPenPct, attacker.ArmorPenFlat);
            double attackMult = attacker.AttackMult > 0.0 ? attacker.AttackMult : 1.0;
            double takenMult = defender.DamageTakenMult > 0.0 ? defender.DamageTakenMult : 1.0;
            double baseDamage = attacker.Damage > 0.0 ? attacker.Damage : 0.0;
            if (baseDamage <= 0.0) return 0.0;

            if (IsSubtract(rules))
            {
                double minDamage = rules != null && rules.MinDamage > 0 ? rules.MinDamage : 1.0;
                double raw = baseDamage + attacker.AttackAdd - effectiveArmor
                    + CounterBonus(rules, attacker.AttackType, defender.ArmorType);
                double baseDmg = Math.Max(minDamage, raw);
                if (defender.Vulnerable)
                    baseDmg = Math.Max(minDamage, StatusMath.RoundToInt(baseDmg * 1.5));
                double dmg = baseDmg * critFactor * attackMult * takenMult;
                if (double.IsNaN(dmg) || dmg < 0.0) return 0.0;
                return Math.Max(dmg, minDamage);
            }

            double armorTaken = ArmorDamageTaken(effectiveArmor, rules);
            double counter = CounterMultiplier(rules, attacker.AttackType, defender.ArmorType);
            double dmg6 = baseDamage * hitChance * critFactor * armorTaken * counter * attackMult * takenMult;
            if (double.IsNaN(dmg6) || dmg6 < 0.0) return 0.0;
            return dmg6;
        }

        /// <summary>期望 DPS = 期望单次伤害 / 攻击间隔（间隔下限 0.05 秒）。</summary>
        public static double ExpectedDps(
            in CombatAttacker attacker,
            in CombatDefender defender,
            CombatRules rules)
        {
            double cd = attacker.Cooldown > 0.05 ? attacker.Cooldown : 0.05;
            return ExpectedDamage(attacker, defender, rules) / cd;
        }

        /// <summary>一次结算里“护甲实际减伤百分比”（负数 = 增伤），给 UI 显示用（六步口径）。</summary>
        public static double MitigationPercent(double effectiveArmor, CombatRules rules)
        {
            return (1.0 - ArmorDamageTaken(effectiveArmor, rules)) * 100.0;
        }

        private static double Clamp01(double v)
        {
            if (double.IsNaN(v) || v <= 0.0) return 0.0;
            return v >= 1.0 ? 1.0 : v;
        }

        private static double ClampRoll(double v)
        {
            if (double.IsNaN(v) || v <= 0.0) return 0.0;
            return v >= 0.999999999 ? 0.999999999 : v;
        }
    }
}
