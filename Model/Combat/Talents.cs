using System;
using System.Collections.Generic;
using System.Globalization;

namespace WarIsland.Model
{
    /// <summary>
    /// 一条「单位天赋」的数据定义（`Content/data/talents.json` 的一行）。
    ///
    /// 设计口径（2026-11-28 第 1 棒）：
    ///   · **天赋 ≠ 临时 Buff**。天赋是单位自带的长期特性（老兵 / 破甲专精 …），
    ///     画在血条正下方的「天赋栏」；临时战斗状态（红剑/蓝盾）画在血条侧边。
    ///   · 当前阶段全单位天赋列表 **默认为空**（`talents.json` 的 talents 只放注册表，
    ///     正式数据留空 / 示例条 `enabled=false`），所以天赋栏默认整栏隐藏；
    ///   · 制作人加天赋 = 加一行 JSON；代码只认 id，不写任何 `if (talentId == "...")`。
    /// </summary>
    public sealed class TalentDef
    {
        public string Id = "";
        public string I18nName = "";
        public string IconPath = "";
        public string BadgeColor = "#3A2E24";
        public string BorderColor = "#C9A75A";
        /// <summary>正面/负面（只影响描边粗细与排序，不影响数值）。</summary>
        public bool IsDebuff;
        public bool Enabled = true;
        public string Note = "";
    }

    /// <summary>单位身上一条已授予的天赋（只读快照：id + 层数）。</summary>
    public readonly struct ActiveTalent
    {
        public readonly string TalentId;
        public readonly int Stacks;

        public ActiveTalent(string id, int stacks)
        {
            TalentId = id ?? "";
            Stacks = stacks > 0 ? stacks : 1;
        }
    }

    /// <summary>
    /// 天赋注册表（`talents.json` 的唯一解析与校验实现）。
    ///
    /// 表现层只读 `TalentDef` 的展示字段（图标/颜色/文案 key），**不许自己编天赋**；
    /// 未注册的 id 在 <see cref="BattleSim.ApplyTalent"/> 被拦截（--check 有反向用例）。
    /// </summary>
    public sealed class TalentCatalog
    {
        public static readonly TalentCatalog Empty = new TalentCatalog();

        private readonly List<TalentDef> _ordered = new List<TalentDef>();
        private readonly Dictionary<string, TalentDef> _byId =
            new Dictionary<string, TalentDef>(StringComparer.Ordinal);

        public IReadOnlyList<TalentDef> All => _ordered;
        public int Count => _ordered.Count;

        public TalentDef Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return _byId.TryGetValue(id, out TalentDef d) ? d : null;
        }

        /// <summary>非法 talent_id 的唯一拦截口。</summary>
        public bool IsValidId(string id)
        {
            TalentDef d = Get(id);
            return d != null && d.Enabled;
        }

        public static TalentCatalog FromDict(IDictionary<string, object> doc, List<string> notes)
        {
            var cat = new TalentCatalog();
            if (doc == null)
            {
                // 天赋表是**可选**的：旧关卡/旧测试不传它就等于"全员无天赋"，
                // 这不算配置错误（天赋栏整栏隐藏就是合法状态）。
                return cat;
            }
            var rows = JVal.List(doc, "talents");
            if (rows == null)
            {
                notes?.Add("talents 缺 talents 数组");
                return cat;
            }
            foreach (object o in rows)
            {
                var d = JVal.AsDict(o);
                if (d == null) continue;
                var def = new TalentDef
                {
                    Id = JVal.Str(d, "id", ""),
                    I18nName = JVal.Str(d, "i18n_name", ""),
                    IconPath = JVal.Str(d, "icon_path", ""),
                    BadgeColor = JVal.Str(d, "badge_color", "#3A2E24"),
                    BorderColor = JVal.Str(d, "border_color", "#C9A75A"),
                    IsDebuff = JVal.Bool(d, "is_debuff", false),
                    Enabled = JVal.Bool(d, "enabled", true),
                    Note = JVal.Str(d, "note", ""),
                };
                if (string.IsNullOrEmpty(def.Id)) continue;
                if (cat._byId.ContainsKey(def.Id))
                {
                    notes?.Add($"天赋 id 重复：{def.Id}（后一条覆盖前一条）");
                    cat._ordered.Remove(cat._byId[def.Id]);
                }
                cat._byId[def.Id] = def;
                cat._ordered.Add(def);
            }
            return cat;
        }

        /// <summary>数据自检：id / 文案 key / 颜色语法 / 图标路径。</summary>
        public List<string> Validate()
        {
            var errors = new List<string>();
            // 空注册表是合法状态（当前阶段全单位无天赋 → 天赋栏隐藏），不报错。
            foreach (TalentDef d in _ordered)
            {
                if (string.IsNullOrWhiteSpace(d.Id)) errors.Add("天赋缺 id");
                if (string.IsNullOrWhiteSpace(d.I18nName))
                    errors.Add($"天赋 {d.Id} 缺 i18n_name（文案只走 ui.csv）");
                if (!IsHexColor(d.BadgeColor)) errors.Add($"天赋 {d.Id} 的 badge_color='{d.BadgeColor}' 不是 #RRGGBB");
                if (!IsHexColor(d.BorderColor)) errors.Add($"天赋 {d.Id} 的 border_color='{d.BorderColor}' 不是 #RRGGBB");
                if (!string.IsNullOrEmpty(d.IconPath) && !d.IconPath.StartsWith("res://", StringComparison.Ordinal))
                    errors.Add($"天赋 {d.Id} 的 icon_path 必须是 res:// 路径");
            }
            return errors;
        }

        private static bool IsHexColor(string s)
        {
            if (string.IsNullOrEmpty(s) || s[0] != '#') return false;
            string body = s.Substring(1);
            if (body.Length != 6 && body.Length != 8) return false;
            for (int i = 0; i < body.Length; i++)
            {
                char c = body[i];
                bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!ok) return false;
            }
            return true;
        }

        /// <summary>调试/报告：`id×n,id×n`；空表返回 "-"。</summary>
        public static string Describe(IReadOnlyList<ActiveTalent> list)
        {
            if (list == null || list.Count == 0) return "-";
            var parts = new List<string>();
            for (int i = 0; i < list.Count; i++)
                parts.Add(list[i].Stacks > 1 ? $"{list[i].TalentId}x{list[i].Stacks}" : list[i].TalentId);
            return string.Join(",", parts);
        }

        /// <summary>
        /// 合并"同名天赋"（同 id 取较大层数，不重复画两个圈）。
        /// </summary>
        public static List<ActiveTalent> Merge(List<ActiveTalent> a, List<ActiveTalent> b)
        {
            var list = a != null ? new List<ActiveTalent>(a) : new List<ActiveTalent>();
            if (b == null || b.Count == 0) return list;
            for (int i = 0; i < b.Count; i++)
            {
                ActiveTalent x = b[i];
                int idx = list.FindIndex(y => string.Equals(y.TalentId, x.TalentId, StringComparison.Ordinal));
                if (idx < 0) list.Add(x);
                else if (x.Stacks > list[idx].Stacks) list[idx] = x;
            }
            return list;
        }

        /// <summary>#RRGGBB → 0~1 分量（桥接层直接用，不在 GDScript 重写）。</summary>
        public static bool TryParseHex(string s, out double r, out double g, out double b, out double a)
        {
            r = g = b = 0.0;
            a = 1.0;
            if (!IsHexColor(s)) return false;
            string body = s.Substring(1);
            r = int.Parse(body.Substring(0, 2), NumberStyles.HexNumber) / 255.0;
            g = int.Parse(body.Substring(2, 2), NumberStyles.HexNumber) / 255.0;
            b = int.Parse(body.Substring(4, 2), NumberStyles.HexNumber) / 255.0;
            if (body.Length == 8) a = int.Parse(body.Substring(6, 2), NumberStyles.HexNumber) / 255.0;
            return true;
        }
    }
}
