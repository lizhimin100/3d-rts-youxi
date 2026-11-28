using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 战斗规则（从 Content/data/combat.json 装入）。
    ///
    /// **两套伤害模型，唯一实现在 <see cref="CombatCalculator"/>**：
    ///   · `subtract`（2026-11-28 默认）—— 低数值减法：
    ///         max(1, 攻击 − 有效护甲 + 克制加减)
    ///     克制表退化成 **整数加减**（+2/+1/0/-1/-2），暴击/闪避由数据开关关闭；
    ///   · `six_step`（旧口径，保留）—— 连乘公式 + 4×4 倍率克制表。
    ///
    /// 规格常数（--check 钉死）：
    ///   · R1 = 0.015 米 / 游戏数值；
    ///   · 护甲系数 0.06（只服务六步公式）；
    ///   · 负甲承伤上限 3 倍（只服务六步公式）；
    ///   · 暴击默认 2 倍；
    ///   · 命中基准 100；
    ///   · 减法保底伤害 ≥ 1。
    /// 4×4 克制表是**内容**，只有 JSON 一份；C# 不写第二份表。
    /// </summary>
    public sealed class CombatRules
    {
        public const int Stride = 4;
        public const double SpecR1 = 0.015;
        public const double SpecArmorScale = 0.06;
        public const double SpecNegativeArmorCap = 3.0;
        public const double SpecCritMultiplier = 2.0;
        public const double SpecHitBase = 100.0;
        public const double SpecMinDamage = 1.0;

        /// <summary>低数值减法（默认）。</summary>
        public const string ModelSubtract = "subtract";
        /// <summary>六步连乘（旧口径）。</summary>
        public const string ModelSixStep = "six_step";

        public const string CounterAdd = "add";
        public const string CounterMultiply = "multiply";

        public double R1 = SpecR1;
        public double HitBase = SpecHitBase;
        public double ArmorScale = SpecArmorScale;
        public double NegativeArmorCap = SpecNegativeArmorCap;
        public double CritMultiplier = SpecCritMultiplier;

        /// <summary>subtract / six_step（见类注释）。</summary>
        public string DamageModel = ModelSubtract;
        /// <summary>暴击开关：前期默认关闭，中后期/遗物再打开。</summary>
        public bool CritEnabled = false;
        /// <summary>闪避开关：前期默认关闭（不做 miss），中后期再打开。</summary>
        public bool DodgeEnabled = false;
        /// <summary>add / multiply（对应两套伤害模型）。</summary>
        public string CounterMode = CounterAdd;
        /// <summary>减法保底伤害（规格 1）。</summary>
        public double MinDamage = SpecMinDamage;

        /// <summary>4 个伤害类型名（顺序即行序）。</summary>
        public string[] AttackNames = (string[])CombatTypes.AttackNames.Clone();

        /// <summary>4 个护甲类型名（顺序即列序）。</summary>
        public string[] ArmorNames = (string[])CombatTypes.ArmorNames.Clone();

        /// <summary>扁平 4×4 表：row = 伤害类型，col = 护甲类型。</summary>
        public double[] CounterTable;

        private readonly List<string> _parseNotes = new List<string>();

        public bool HasTable => CounterTable != null && CounterTable.Length == Stride * Stride;

        public static CombatRules FromDict(IDictionary<string, object> d)
        {
            var r = new CombatRules();
            if (d == null)
            {
                r._parseNotes.Add("combat 配置为空");
                return r;
            }

            r.R1 = JVal.Double(d, "r1", SpecR1);
            r.HitBase = JVal.Double(d, "hit_base", SpecHitBase);
            r.ArmorScale = JVal.Double(d, "armor_scale", SpecArmorScale);
            r.NegativeArmorCap = JVal.Double(d, "negative_armor_cap", SpecNegativeArmorCap);
            r.CritMultiplier = JVal.Double(d, "crit_multiplier", SpecCritMultiplier);
            r.DamageModel = JVal.Str(d, "damage_model", ModelSubtract);
            r.CritEnabled = JVal.Bool(d, "crit_enabled", false);
            r.DodgeEnabled = JVal.Bool(d, "dodge_enabled", false);
            r.CounterMode = JVal.Str(d, "counter_mode",
                r.DamageModel == ModelSubtract ? CounterAdd : CounterMultiply);
            r.MinDamage = JVal.Double(d, "min_damage", SpecMinDamage);

            var at = JVal.StringArray(d, "attack_types");
            if (at != null) r.AttackNames = at;
            else r._parseNotes.Add($"缺少 attack_types（{CombatTypes.AttackCount} 个伤害类型名）");

            var ar = JVal.StringArray(d, "armor_types");
            if (ar != null) r.ArmorNames = ar;
            else r._parseNotes.Add($"缺少 armor_types（{CombatTypes.ArmorCount} 个护甲类型名）");

            var rows = JVal.List(d, "counter_table");
            if (rows == null)
            {
                r._parseNotes.Add("缺少 counter_table");
            }
            else if (rows.Count != Stride)
            {
                r._parseNotes.Add($"counter_table 行数 {rows.Count} != {Stride}（4×4）");
            }
            else
            {
                var table = new double[Stride * Stride];
                bool ok = true;
                for (int i = 0; i < Stride && ok; i++)
                {
                    var cols = JVal.AsList(rows[i]);
                    if (cols == null || cols.Count != Stride)
                    {
                        r._parseNotes.Add($"counter_table 第 {i} 行不是 {Stride} 列");
                        ok = false;
                        break;
                    }
                    for (int j = 0; j < Stride; j++)
                    {
                        double v = JVal.ToDouble(cols[j], double.NaN);
                        if (double.IsNaN(v))
                        {
                            r._parseNotes.Add($"counter_table[{i}][{j}] 不是数字");
                            ok = false;
                            break;
                        }
                        table[i * Stride + j] = v;
                    }
                }
                if (ok) r.CounterTable = table;
            }
            return r;
        }

        /// <summary>结构性校验 + 规格常数校验。返回空数组 = 合法。</summary>
        public List<string> Validate()
        {
            var errors = new List<string>(_parseNotes);

            if (DamageModel != ModelSubtract && DamageModel != ModelSixStep)
                errors.Add($"damage_model={DamageModel} 非法（subtract / six_step）");
            if (CounterMode != CounterAdd && CounterMode != CounterMultiply)
                errors.Add($"counter_mode={CounterMode} 非法（add / multiply）");
            if (Math.Abs(R1 - SpecR1) > 1e-12)
                errors.Add($"r1={R1}，规格要求 {SpecR1}（距离铁律不许改）");
            if (Math.Abs(HitBase - SpecHitBase) > 1e-9)
                errors.Add($"hit_base={HitBase}，规格要求 {SpecHitBase}");
            if (Math.Abs(ArmorScale - SpecArmorScale) > 1e-12)
                errors.Add($"armor_scale={ArmorScale}，规格要求 {SpecArmorScale}");
            if (Math.Abs(NegativeArmorCap - SpecNegativeArmorCap) > 1e-12)
                errors.Add($"negative_armor_cap={NegativeArmorCap}，规格要求 {SpecNegativeArmorCap}");
            if (Math.Abs(CritMultiplier - SpecCritMultiplier) > 1e-9)
                errors.Add($"crit_multiplier={CritMultiplier}，规格默认 {SpecCritMultiplier}");
            if (Math.Abs(MinDamage - SpecMinDamage) > 1e-9)
                errors.Add($"min_damage={MinDamage}，规格要求 {SpecMinDamage}（打中至少 1 点）");

            if (AttackNames == null || AttackNames.Length != CombatTypes.AttackCount)
            {
                errors.Add($"attack_types 必须是 {CombatTypes.AttackCount} 个");
            }
            else
            {
                for (int i = 0; i < AttackNames.Length; i++)
                {
                    if (AttackNames[i] != CombatTypes.AttackNames[i])
                        errors.Add($"attack_types[{i}]={AttackNames[i]}，规定顺序是 {CombatTypes.AttackNames[i]}（表行序不许重排）");
                }
                for (int i = 0; i < CombatTypes.LegacyAttackNames.Length; i++)
                {
                    string legacy = CombatTypes.LegacyAttackNames[i];
                    for (int j = 0; j < AttackNames.Length; j++)
                    {
                        if (AttackNames[j] == legacy)
                            errors.Add($"attack_types 仍包含已废弃类型「{legacy}」（2026-11-24 起只允许 4 类）");
                    }
                }
            }

            if (ArmorNames == null || ArmorNames.Length != CombatTypes.ArmorCount)
            {
                errors.Add($"armor_types 必须是 {CombatTypes.ArmorCount} 个");
            }
            else
            {
                for (int i = 0; i < ArmorNames.Length; i++)
                {
                    if (ArmorNames[i] != CombatTypes.ArmorNames[i])
                        errors.Add($"armor_types[{i}]={ArmorNames[i]}，规定顺序是 {CombatTypes.ArmorNames[i]}（表列序不许重排）");
                }
                for (int i = 0; i < CombatTypes.LegacyArmorNames.Length; i++)
                {
                    string legacy = CombatTypes.LegacyArmorNames[i];
                    for (int j = 0; j < ArmorNames.Length; j++)
                    {
                        if (ArmorNames[j] == legacy)
                            errors.Add($"armor_types 仍包含已废弃类型「{legacy}」（2026-11-24 起只允许 4 类）");
                    }
                }
            }

            if (!HasTable)
            {
                if (CounterTable != null && CounterTable.Length != Stride * Stride)
                    errors.Add($"counter_table 长度 {CounterTable.Length} != {Stride * Stride}");
            }
            else if (CounterMode == CounterAdd)
            {
                // 加减表：必须是 -5..+5 的整数（低数值体系里 +2 已经是"天克"）
                for (int i = 0; i < CounterTable.Length; i++)
                {
                    double v = CounterTable[i];
                    if (double.IsNaN(v) || double.IsInfinity(v) || v < -5.0 || v > 5.0
                        || Math.Abs(v - Math.Round(v)) > 1e-9)
                    {
                        errors.Add($"counter_table[{i / Stride}][{i % Stride}]={v} 非法" +
                                   "（加减模式要求 -5..+5 的整数）");
                        break;
                    }
                }
            }
            else
            {
                for (int i = 0; i < CounterTable.Length; i++)
                {
                    double v = CounterTable[i];
                    if (double.IsNaN(v) || double.IsInfinity(v) || v <= 0.0 || v > 5.0)
                    {
                        errors.Add($"counter_table[{i / Stride}][{i % Stride}]={v} 越界（应在 0~5）");
                        break;
                    }
                }
            }
            return errors;
        }

        /// <summary>克制倍率（六步公式）：越界夹紧；表无效时返回 1.0。</summary>
        public double Counter(int attackType, int armorType)
        {
            if (!HasTable) return 1.0;
            int row = CombatTypes.ClampAttack(attackType);
            int col = CombatTypes.ClampArmor(armorType);
            return CounterTable[row * Stride + col];
        }

        /// <summary>克制加减（减法公式）：四舍五入成整数；表无效时返回 0。</summary>
        public int CounterBonusOf(int attackType, int armorType)
        {
            if (!HasTable) return 0;
            int row = CombatTypes.ClampAttack(attackType);
            int col = CombatTypes.ClampArmor(armorType);
            return (int)Math.Round(CounterTable[row * Stride + col]);
        }

        public string AttackName(int index) =>
            AttackNames != null && index >= 0 && index < AttackNames.Length ? AttackNames[index] : CombatTypes.AttackName(index);

        public string ArmorName(int index) =>
            ArmorNames != null && index >= 0 && index < ArmorNames.Length ? ArmorNames[index] : CombatTypes.ArmorName(index);
    }
}
