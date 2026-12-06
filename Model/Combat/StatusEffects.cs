using System;
using System.Collections.Generic;
using System.Globalization;

namespace WarIsland.Model
{
    /// <summary>
    /// 一条「单位状态」的数据定义（`Content/data/status_effects.json` 的一行）。
    ///
    /// 设计口径（2026-11-27）：
    ///   · **表现层不许硬编码状态逻辑**：图标/颜色/是否负面/是否显示层数全在这条数据里；
    ///   · 状态什么时候生效也走数据：`apply.trigger` 只有三种，规则实现只有一份
    ///     （<see cref="StatusCatalog.Evaluate"/>）；
    ///   · 制作人加一个 Buff = 加一行 JSON；删一个 = 删一行；不需要改任何代码。
    ///
    /// 触发词表：
    ///   · `berserk`     —— 战斗进入狂暴段（45 秒，真值在 battle.json 的 tuning）；`stacks` 固定；
    ///   · `battle_time` —— 战斗计时 ≥ `at_seconds`；`stacks` 固定；
    ///   · `spawn_stat`  —— 出生烙印：该单兵的 `units_add` / `range_add` ≥ `min`；
    ///                      `stacks=field` 取原值，`stacks=field_div` 取 值/divisor；
    ///   · `always`      —— 恒真（给"测试标记 / 常驻光环"用）；
    ///   · `manual`      —— 只能由 <see cref="BattleSim.ApplyStatus"/> 显式挂上
    ///                      （红剑/蓝盾这类战斗状态标签；求值阶段永不自作主张亮）。
    ///
    /// 展示口径（2026-11-28 第 1 棒）：
    ///   · `kind = ""`          —— 信息面板条目（旧圆标数据，不再画在血条下）；
    ///   · `kind = "combat_state"` —— 血条侧边的战斗状态简标；
    ///     用 `combat_slot = attack / armor` + `polarity = up / down` 选图标。
    /// </summary>
    public sealed class StatusDef
    {
        public string Id = "";
        public string I18nName = "";
        public string IconPath = "";
        public string BadgeColor = "#3A2E24";
        public string BorderColor = "#C9A75A";
        public bool IsDebuff;
        public bool ShowStacks;
        public bool Enabled = true;
        /// <summary>展示分类："" / combat_state（见类注释）。</summary>
        public string Kind = "";
        /// <summary>combat_state 专用：attack / armor。</summary>
        public string CombatSlot = "";
        /// <summary>combat_state 专用：up / down。</summary>
        public string Polarity = "";
        /// <summary>附加攻击（红剑 +1 / 破剑 -1）；0 = 纯展示。</summary>
        public double AttackAdd;
        /// <summary>附加护甲（蓝盾 +1 / 裂盾 -1）；0 = 纯展示。</summary>
        public double ArmorAdd;

        /// <summary>berserk / battle_time / spawn_stat / always / manual（见类注释）。</summary>
        public string Trigger = "";
        /// <summary>spawn_stat 读哪个烙印字段：units_add / range_add。</summary>
        public string Field = "";
        public string Sides = "both";
        public double AtSeconds = -1.0;
        public double Min = 1.0;
        public double Divisor = 1.0;
        public int Stacks = 1;
        /// <summary>层数取"烙印字段原值"（true）还是固定 <see cref="Stacks"/>（false）。</summary>
        public bool StacksFromField;

        // ---- 2026-12-05 BATON_9：《杀戮尖塔》式状态 ----
        /// <summary>"" = 旧 combat_state；"sts" = 本体级 Buff/Debuff（见 StatusKernel）。</summary>
        public string Family = StatusFamilies.Legacy;
        /// <summary>value / rounds / instant / next_turn（仅 family=sts 有效）。</summary>
        public string StackMode = StatusStackModes.Value;
        /// <summary>原子效果表（唯一数值载荷）。</summary>
        public readonly List<StatusOp> Ops = new List<StatusOp>();
        /// <summary>是否画在**单位血条旁侧**（本体状态部署到单兵后照样可见）。</summary>
        public bool DisplayOnUnit;

        public bool IsSts => Family == StatusFamilies.Sts;
    }

    /// <summary>单位身上一条**已激活**的状态（只读快照：id + 层数）。</summary>
    public readonly struct ActiveStatus
    {
        public readonly string StatusId;
        public readonly int Stacks;

        public ActiveStatus(string id, int stacks)
        {
            StatusId = id ?? "";
            Stacks = stacks;
        }
    }

    /// <summary>求值输入：一条单兵此刻的"时间 + 阵营 + 出生烙印"。</summary>
    public struct StatusQuery
    {
        public double Time;
        public bool Berserk;
        public int Side;
        public double SpawnUnitsAdd;
        public double SpawnRangeAdd;
    }

    /// <summary>
    /// 状态注册表（`status_effects.json` 的唯一解析与求值实现）。
    ///
    /// 纪律：这里只做"数据 → 该不该亮 / 亮几层"，不碰任何表现（颜色只做语法校验）。
    /// </summary>
    public sealed class StatusCatalog
    {
        public static readonly StatusCatalog Empty = new StatusCatalog();

        private readonly List<StatusDef> _ordered = new List<StatusDef>();
        private readonly Dictionary<string, StatusDef> _byId =
            new Dictionary<string, StatusDef>(StringComparer.Ordinal);

        public IReadOnlyList<StatusDef> All => _ordered;
        public int Count => _ordered.Count;

        public StatusDef Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return _byId.TryGetValue(id, out StatusDef d) ? d : null;
        }

        /// <summary>非法 status_id 的唯一拦截口：未注册的 id 一律返回 false。</summary>
        public bool IsValidId(string id) => Get(id) != null;

        public static StatusCatalog FromDict(IDictionary<string, object> doc, List<string> notes)
        {
            var cat = new StatusCatalog();
            if (doc == null)
            {
                notes?.Add("status_effects 配置为空");
                return cat;
            }
            var rows = JVal.List(doc, "statuses");
            if (rows == null)
            {
                notes?.Add("status_effects 缺 statuses 数组");
                return cat;
            }
            foreach (object o in rows)
            {
                var d = JVal.AsDict(o);
                if (d == null) continue;
                var def = new StatusDef
                {
                    Id = JVal.Str(d, "id", ""),
                    I18nName = JVal.Str(d, "i18n_name", ""),
                    IconPath = JVal.Str(d, "icon_path", ""),
                    BadgeColor = JVal.Str(d, "badge_color", "#3A2E24"),
                    BorderColor = JVal.Str(d, "border_color", "#C9A75A"),
                    IsDebuff = JVal.Bool(d, "is_debuff", false),
                    ShowStacks = JVal.Bool(d, "show_stacks", false),
                    Enabled = JVal.Bool(d, "enabled", true),
                    Kind = JVal.Str(d, "kind", ""),
                    CombatSlot = JVal.Str(d, "combat_slot", ""),
                    Polarity = JVal.Str(d, "polarity", ""),
                    Family = JVal.Str(d, "family", StatusFamilies.Legacy),
                    StackMode = JVal.Str(d, "stack_mode", StatusStackModes.Value),
                    DisplayOnUnit = JVal.Bool(d, "display_on_unit", false),
                };
                var ops = JVal.List(d, "ops");
                if (ops != null)
                {
                    foreach (object oo in ops)
                    {
                        var od = JVal.AsDict(oo);
                        if (od == null) continue;
                        def.Ops.Add(new StatusOp
                        {
                            Op = JVal.Str(od, "op", ""),
                            Stat = JVal.Str(od, "stat", ""),
                            PerStack = JVal.Double(od, "per_stack", 1.0),
                            Value = JVal.Double(od, "value", 0.0),
                            ZeroBelow = JVal.Double(od, "zero_below", 0.0),
                        });
                    }
                }
                var apply = JVal.Dict(d, "apply");
                if (apply != null)
                {
                    def.Trigger = JVal.Str(apply, "trigger", "");
                    def.Field = JVal.Str(apply, "field", "");
                    def.Sides = JVal.Str(apply, "sides", "both");
                    def.AtSeconds = JVal.Double(apply, "at_seconds", -1.0);
                    def.Min = JVal.Double(apply, "min", 1.0);
                    def.Divisor = JVal.Double(apply, "divisor", 1.0);
                    def.Stacks = Math.Max(JVal.Int(apply, "stacks", 1), 1);
                    def.StacksFromField = JVal.Str(apply, "stacks", "").StartsWith("field", StringComparison.Ordinal);
                    if (def.StacksFromField) def.Stacks = 1;
                    def.AttackAdd = JVal.Double(apply, "attack_add", 0.0);
                    def.ArmorAdd = JVal.Double(apply, "armor_add", 0.0);
                }
                if (string.IsNullOrEmpty(def.Id)) continue;
                if (cat._byId.ContainsKey(def.Id))
                {
                    notes?.Add($"状态 id 重复：{def.Id}（后一条覆盖前一条）");
                    cat._ordered.Remove(cat._byId[def.Id]);
                }
                cat._byId[def.Id] = def;
                cat._ordered.Add(def);
            }
            return cat;
        }

        /// <summary>数据自检：id / 文案 key / 颜色语法 / 触发词表 / 层数字段。</summary>
        public List<string> Validate()
        {
            var errors = new List<string>();
            if (_ordered.Count == 0) errors.Add("status_effects 一条都没配");
            foreach (StatusDef d in _ordered)
            {
                if (string.IsNullOrWhiteSpace(d.Id)) errors.Add("状态缺 id");
                if (string.IsNullOrWhiteSpace(d.I18nName))
                    errors.Add($"状态 {d.Id} 缺 i18n_name（文案只走 ui.csv）");
                if (!IsHexColor(d.BadgeColor)) errors.Add($"状态 {d.Id} 的 badge_color='{d.BadgeColor}' 不是 #RRGGBB");
                if (!IsHexColor(d.BorderColor)) errors.Add($"状态 {d.Id} 的 border_color='{d.BorderColor}' 不是 #RRGGBB");
                if (d.Sides != "both" && d.Sides != "player" && d.Sides != "enemy")
                    errors.Add($"状态 {d.Id} 的 apply.sides={d.Sides} 非法（both/player/enemy）");
                if (d.Family != StatusFamilies.Legacy && d.Family != StatusFamilies.Sts)
                    errors.Add($"状态 {d.Id} 的 family='{d.Family}' 非法（空 / sts）");
                if (d.IsSts)
                {
                    // ── StS 本体状态：manual + 合法 stack_mode + 至少一条合法原子效果 ──
                    if (d.Trigger != "manual")
                        errors.Add($"StS 状态 {d.Id} 的 apply.trigger 必须是 manual（只由 Model 显式赋予）");
                    if (!StatusStackModes.IsValid(d.StackMode))
                        errors.Add($"StS 状态 {d.Id} 的 stack_mode='{d.StackMode}' 非法（value/rounds/round/instant/next_turn）");
                    if (d.Kind == "combat_state")
                        errors.Add($"StS 状态 {d.Id} 不该带 kind=combat_state（它画在血条旁侧的通用状态位）");
                    if (d.Ops.Count == 0)
                        errors.Add($"StS 状态 {d.Id} 缺 ops（至少一条原子效果）");
                    for (int i = 0; i < d.Ops.Count; i++)
                    {
                        if (!d.Ops[i].IsValid(out string opError))
                            errors.Add($"StS 状态 {d.Id} 的 ops[{i}]：{opError}");
                    }
                    if (d.StackMode != StatusStackModes.Instant && !d.ShowStacks)
                        errors.Add($"StS 状态 {d.Id} 的 show_stacks 必须为 true（层数就是它的读数）");
                }
                else if (d.Ops.Count > 0)
                {
                    errors.Add($"旧状态 {d.Id} 写了 ops，但 family 不是 sts（别把两套状态混在一起）");
                }
                if (d.Kind != "" && d.Kind != "combat_state")
                    errors.Add($"状态 {d.Id} 的 kind='{d.Kind}' 非法（空 / combat_state）");
                if (d.Kind == "combat_state")
                {
                    if (d.IsSts)
                        errors.Add($"状态 {d.Id} 既是 sts 又是 combat_state（只能二选一）");
                    if (d.CombatSlot != "attack" && d.CombatSlot != "armor")
                        errors.Add($"状态 {d.Id} 的 combat_slot='{d.CombatSlot}' 非法（attack/armor）");
                    if (d.Polarity != "up" && d.Polarity != "down")
                        errors.Add($"状态 {d.Id} 的 polarity='{d.Polarity}' 非法（up/down）");
                    if (d.Trigger != "manual")
                        errors.Add($"状态 {d.Id} 是 combat_state，apply.trigger 必须是 manual（只由 Model 显式赋予）");
                }
                if (Math.Abs(d.AttackAdd) > 5.0 || Math.Abs(d.ArmorAdd) > 5.0)
                    errors.Add($"状态 {d.Id} 的 attack_add/armor_add 越界（±5 以内，低数值体系）");
                switch (d.Trigger)
                {
                    case "berserk":
                    case "always":
                    case "manual":
                        break;
                    case "battle_time":
                        if (d.AtSeconds <= 0.0)
                            errors.Add($"状态 {d.Id} 的 battle_time 触发缺 at_seconds");
                        break;
                    case "spawn_stat":
                        if (d.Field != "units_add" && d.Field != "range_add")
                            errors.Add($"状态 {d.Id} 的 spawn_stat.field={d.Field} 非法（units_add/range_add）");
                        if (d.Divisor <= 0.0)
                            errors.Add($"状态 {d.Id} 的 divisor 必须 > 0");
                        break;
                    default:
                        errors.Add($"状态 {d.Id} 的 apply.trigger='{d.Trigger}' 非法" +
                                   "（berserk/battle_time/spawn_stat/always/manual）");
                        break;
                }
                if (!string.IsNullOrEmpty(d.IconPath) && !d.IconPath.StartsWith("res://", StringComparison.Ordinal))
                    errors.Add($"状态 {d.Id} 的 icon_path 必须是 res:// 路径");
            }
            return errors;
        }

        /// <summary>
        /// 求值（唯一实现）：给定一条单兵此刻的时间/阵营/烙印，返回该亮的全部状态。
        /// 顺序=数据表顺序（制作人改 JSON 的顺序就是圆标的排列顺序）。
        /// </summary>
        public List<ActiveStatus> Evaluate(StatusQuery q)
        {
            var list = new List<ActiveStatus>();
            for (int i = 0; i < _ordered.Count; i++)
            {
                StatusDef d = _ordered[i];
                if (!d.Enabled) continue;
                if (!SideMatches(d.Sides, q.Side)) continue;
                int stacks = 0;
                switch (d.Trigger)
                {
                    case "berserk":
                        if (q.Berserk) stacks = Math.Max(d.Stacks, 1);
                        break;
                    case "battle_time":
                        if (q.Time + 1e-6 >= d.AtSeconds) stacks = Math.Max(d.Stacks, 1);
                        break;
                    case "spawn_stat":
                    {
                        double v = d.Field == "range_add" ? q.SpawnRangeAdd : q.SpawnUnitsAdd;
                        if (v + 1e-6 < d.Min) break;
                        stacks = d.StacksFromField
                            ? Math.Max(1, (int)Math.Round(v / Math.Max(d.Divisor, 1e-6)))
                            : Math.Max(d.Stacks, 1);
                        break;
                    }
                    case "always":
                        stacks = Math.Max(d.Stacks, 1);
                        break;
                }
                if (stacks > 0) list.Add(new ActiveStatus(d.Id, stacks));
            }
            return list;
        }

        /// <summary>
        /// 战斗数值修正：把一组**已激活**状态里的 attack_add / armor_add 累加起来。
        /// 唯一消费点是 BattleSim 的伤害结算（红剑/蓝盾不只是图标，也真的改数值）。
        /// </summary>
        public double SumAttackAdd(IReadOnlyList<ActiveStatus> statuses)
        {
            if (statuses == null) return 0.0;
            double sum = 0.0;
            for (int i = 0; i < statuses.Count; i++)
            {
                StatusDef d = Get(statuses[i].StatusId);
                if (d != null && d.Enabled) sum += d.AttackAdd * Math.Max(statuses[i].Stacks, 1);
            }
            return sum;
        }

        public double SumArmorAdd(IReadOnlyList<ActiveStatus> statuses)
        {
            if (statuses == null) return 0.0;
            double sum = 0.0;
            for (int i = 0; i < statuses.Count; i++)
            {
                StatusDef d = Get(statuses[i].StatusId);
                if (d != null && d.Enabled) sum += d.ArmorAdd * Math.Max(statuses[i].Stacks, 1);
            }
            return sum;
        }

        /// <summary>合并"算出来的状态"与"外部挂上去的状态"（同 id 取较大层数，不重复画两个圈）。</summary>
        public static List<ActiveStatus> Merge(List<ActiveStatus> computed, List<ActiveStatus> applied)
        {
            if (applied == null || applied.Count == 0) return computed ?? new List<ActiveStatus>();
            var list = computed != null ? new List<ActiveStatus>(computed) : new List<ActiveStatus>();
            for (int i = 0; i < applied.Count; i++)
            {
                ActiveStatus a = applied[i];
                int idx = list.FindIndex(x => string.Equals(x.StatusId, a.StatusId, StringComparison.Ordinal));
                if (idx < 0) list.Add(a);
                else if (a.Stacks > list[idx].Stacks) list[idx] = a;
            }
            return list;
        }

        private static bool SideMatches(string sides, int side)
        {
            if (sides == "player") return side == 0;
            if (sides == "enemy") return side != 0;
            return true;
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

        /// <summary>给 UI 用的十六进制归一（#RGB → 报错，不做隐式扩展）。</summary>
        public static string NormalizeHex(string s)
        {
            return string.IsNullOrEmpty(s) ? "#3A2E24" : s.ToUpperInvariant();
        }

        /// <summary>调试/报告用：把一条状态写成 `id×n`。</summary>
        public static string Describe(IReadOnlyList<ActiveStatus> list)
        {
            if (list == null || list.Count == 0) return "-";
            var parts = new List<string>();
            for (int i = 0; i < list.Count; i++)
                parts.Add(list[i].Stacks > 1 ? $"{list[i].StatusId}x{list[i].Stacks}" : list[i].StatusId);
            return string.Join(",", parts);
        }

        /// <summary>把 #RRGGBB 转成 0~1 的分量（桥接层给 HUD 用；不在 GDScript 里再写一份解析）。</summary>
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
