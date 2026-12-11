using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>科技稀有度（common / uncommon / rare）。</summary>
    public static class TechRarities
    {
        public const string Common = "common";
        public const string Uncommon = "uncommon";
        public const string Rare = "rare";

        public static bool IsValid(string v)
        {
            return v == Common || v == Uncommon || v == Rare;
        }

        public static string List() => "common/uncommon/rare";
    }

    /// <summary>科技分类：通用（12 条叠层链） / 单位专属（3 条）。</summary>
    public static class TechCategories
    {
        public const string Generic = "generic";
        public const string Unit = "unit";

        public static bool IsValid(string v) => v == Generic || v == Unit;
    }

    /// <summary>
    /// **一条付费科技**（`Content/data/techs.json` 的一行，BATON_E）。
    ///
    /// 与技能原子共用同一套东西：
    ///   · 目标筛选走 <see cref="TargetFilter"/>（四维标签，`["ally","melee"]` 这种写法）；
    ///   · 加成走 <see cref="SkillStatMod"/>（平铺/百分比，属性词表与技能一致）。
    /// 所以"近战加攻"和"某个技能加攻"是同一条加法，不存在两套数值通道。
    /// </summary>
    public sealed class TechDef
    {
        public string Id = "";
        public string NameKey = "";
        public string DescKey = "";
        public string Rarity = TechRarities.Common;
        public string Category = TechCategories.Generic;
        public int Cost;
        /// <summary>前置科技 id（空 = 无前置）。</summary>
        public string Prereq = "";
        public readonly TargetFilter TargetFilter = new TargetFilter { Relation = UnitRelations.Ally };
        public readonly List<SkillStatMod> Mods = new List<SkillStatMod>();

        public bool IsUnitTech => Category == TechCategories.Unit;

        public bool Validate(out string error)
        {
            error = "";
            if (string.IsNullOrEmpty(Id)) { error = "缺 id"; return false; }
            if (string.IsNullOrEmpty(NameKey)) { error = "缺 name_key（文案只走 ui.csv）"; return false; }
            if (!TechRarities.IsValid(Rarity)) { error = $"rarity={Rarity} 非法（{TechRarities.List()}）"; return false; }
            if (!TechCategories.IsValid(Category)) { error = $"category={Category} 非法"; return false; }
            if (Cost < 0) { error = $"cost={Cost} 不能为负"; return false; }
            if (!TargetFilter.Validate(out string ferr)) { error = $"target_filter：{ferr}"; return false; }
            for (int i = 0; i < Mods.Count; i++)
            {
                if (!Mods[i].Validate(out string merr)) { error = $"stat_mods[{i}]：{merr}"; return false; }
            }
            return true;
        }
    }

    /// <summary>
    /// 科技注册表（唯一解析 / 校验 / 资格判定 / 加成汇总）。
    /// </summary>
    public sealed class TechCatalog
    {
        public static readonly TechCatalog Empty = new TechCatalog();

        private readonly List<TechDef> _ordered = new List<TechDef>();
        private readonly Dictionary<string, TechDef> _byId = new Dictionary<string, TechDef>(StringComparer.Ordinal);

        public IReadOnlyList<TechDef> All => _ordered;
        public int Count => _ordered.Count;

        public TechDef Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return _byId.TryGetValue(id, out TechDef d) ? d : null;
        }

        public static TechCatalog FromDict(IDictionary<string, object> doc, List<string> notes)
        {
            var cat = new TechCatalog();
            if (doc == null)
            {
                notes?.Add("techs 配置为空");
                return cat;
            }
            var rows = JVal.List(doc, "techs");
            if (rows == null)
            {
                notes?.Add("techs 缺 techs 数组");
                return cat;
            }
            foreach (object o in rows)
            {
                var d = JVal.AsDict(o);
                if (d == null) continue;
                var def = new TechDef
                {
                    Id = JVal.Str(d, "id", ""),
                    NameKey = JVal.Str(d, "name_key", ""),
                    DescKey = JVal.Str(d, "desc_key", ""),
                    Rarity = JVal.Str(d, "rarity", TechRarities.Common),
                    Category = JVal.Str(d, "category", TechCategories.Generic),
                    Cost = JVal.Int(d, "cost", 0),
                    Prereq = JVal.Str(d, "prereq", ""),
                };
                var filter = JVal.Dict(d, "target_filter");
                if (filter != null)
                {
                    def.TargetFilter.Relation = JVal.Str(filter, "relation", UnitRelations.Ally);
                    AddAll(def.TargetFilter.Natures, JVal.StringArray(filter, "natures"));
                    AddAll(def.TargetFilter.Planes, JVal.StringArray(filter, "planes"));
                    AddAll(def.TargetFilter.Roles, JVal.StringArray(filter, "roles"));
                }
                var mods = JVal.List(d, "stat_mods");
                if (mods != null)
                {
                    foreach (object mo in mods)
                    {
                        var md = JVal.AsDict(mo);
                        if (md == null) continue;
                        def.Mods.Add(new SkillStatMod
                        {
                            Stat = JVal.Str(md, "stat", ""),
                            Flat = JVal.Double(md, "flat", 0.0),
                            Pct = JVal.Double(md, "pct", 0.0),
                        });
                    }
                }
                if (string.IsNullOrEmpty(def.Id)) continue;
                if (cat._byId.ContainsKey(def.Id))
                {
                    notes?.Add($"科技 id 重复：{def.Id}（后一条覆盖前一条）");
                    cat._ordered.Remove(cat._byId[def.Id]);
                }
                cat._byId[def.Id] = def;
                cat._ordered.Add(def);
            }
            return cat;
        }

        public List<string> Validate()
        {
            var errors = new List<string>();
            if (_ordered.Count == 0)
            {
                errors.Add("techs 一条都没配");
                return errors;
            }
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (TechDef d in _ordered)
            {
                if (!d.Validate(out string err)) errors.Add($"科技 {d.Id}：{err}");
                if (!ids.Add(d.Id)) errors.Add($"科技 id 重复：{d.Id}");
                if (!string.IsNullOrEmpty(d.Prereq) && Get(d.Prereq) == null)
                    errors.Add($"科技 {d.Id} 的前置 {d.Prereq} 不存在");
                // 前置环：沿链走一圈不许回到自己。
                string cur = d.Prereq;
                int guard = 0;
                while (!string.IsNullOrEmpty(cur) && guard++ < 16)
                {
                    if (string.Equals(cur, d.Id, StringComparison.Ordinal))
                    {
                        errors.Add($"科技 {d.Id} 的前置链成环");
                        break;
                    }
                    TechDef next = Get(cur);
                    cur = next != null ? next.Prereq : "";
                }
            }
            return errors;
        }

        /// <summary>
        /// **资格判定（唯一实现）**：`(本局未研究) 且 (无前置 或 前置已研究)`。
        /// </summary>
        public bool IsEligible(TechDef def, ICollection<string> researched)
        {
            if (def == null) return false;
            bool has = researched != null && researched.Contains(def.Id);
            if (has) return false;
            if (string.IsNullOrEmpty(def.Prereq)) return true;
            return researched != null && researched.Contains(def.Prereq);
        }

        /// <summary>全部当前可研究的科技（营火三选一的「付费研究」列表就是这样来的）。</summary>
        public List<TechDef> Eligible(ICollection<string> researched)
        {
            var list = new List<TechDef>();
            for (int i = 0; i < _ordered.Count; i++)
            {
                if (IsEligible(_ordered[i], researched)) list.Add(_ordered[i]);
            }
            return list;
        }

        /// <summary>
        /// **科技加成的唯一汇总**：给定单位是否命中某条科技的四维过滤器 → 累加 stat_mods。
        /// </summary>
        public void Accumulate(UnitDef unit, ICollection<string> researched,
            ref double hpFlat, ref double atkFlat, ref double armorFlat, ref double rangeFlat,
            ref double movePct, ref double attackPct, ref double dualPct)
        {
            if (unit == null || researched == null || researched.Count == 0) return;
            for (int i = 0; i < _ordered.Count; i++)
            {
                TechDef d = _ordered[i];
                if (!researched.Contains(d.Id)) continue;
                if (!TagMath.Matches(unit, d.TargetFilter, UnitRelations.Ally)) continue;
                for (int k = 0; k < d.Mods.Count; k++)
                {
                    SkillStatMod m = d.Mods[k];
                    switch (m.Stat)
                    {
                        case SkillStats.Hp: hpFlat += m.Flat; break;
                        case SkillStats.Atk: atkFlat += m.Flat; break;
                        case SkillStats.Armor: armorFlat += m.Flat; break;
                        case SkillStats.Range: rangeFlat += m.Flat; break;
                        case SkillStats.MoveSpeed: movePct += m.Pct; break;
                        case SkillStats.AttackSpeed: attackPct += m.Pct; break;
                        case SkillStats.DualSpeed: dualPct += m.Pct; break;
                    }
                }
            }
        }

        /// <summary>某个技能 id 是不是"单位科技"（是 → 没研究就不启用该技能）。</summary>
        public bool IsUnitTechSkill(string skillId, out string techId)
        {
            techId = "";
            for (int i = 0; i < _ordered.Count; i++)
            {
                TechDef d = _ordered[i];
                if (!d.IsUnitTech) continue;
                if (!string.Equals(d.Id, skillId, StringComparison.Ordinal)) continue;
                techId = d.Id;
                return true;
            }
            return false;
        }

        private static void AddAll(List<string> dst, string[] src)
        {
            if (src == null) return;
            for (int i = 0; i < src.Length; i++)
            {
                string v = (src[i] ?? "").Trim();
                if (v.Length > 0) dst.Add(v);
            }
        }
    }
}
