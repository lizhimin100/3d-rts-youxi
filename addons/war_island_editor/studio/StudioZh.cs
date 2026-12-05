#if TOOLS
using System;
using System.Collections.Generic;

namespace WarIsland.EditorStudio
{
    /// <summary>
    /// 工作台的**枚举中文对照表**（唯一实现）。
    ///
    /// 为什么单独一处：数据文件里的值是 ASCII（strategy / build / melee / attack…），
    /// 但制作人看到的必须是中文。以前枚举直接摊在表头和下拉里（"strategy" / "build"），
    /// 属于"英文表格暴露给策划"。这里集中做 值 → 中文 的映射，
    /// **写入永远写原始值**（下拉的 metadata 存 value，显示存中文），数据契约零变化。
    ///
    /// 未登记的枚举值一律原样返回（并染红提示"未登记的枚举"），
    /// 绝不静默吞掉 —— 新增枚举忘了登记时，界面上立刻能看见。
    /// </summary>
    public static class StudioZh
    {
        /// <summary>下拉里表示"没有 / 不设置"的那一项（显示用；写入时按列自己的规则处理）。</summary>
        public const string Unset = "（无）";

        private static readonly Dictionary<string, string> CardType = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "strategy", "策略" },
            { "build", "建造" },
            { "general", "通用" },
        };

        private static readonly Dictionary<string, string> Lifecycle = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "normal", "常规（用后进弃牌堆）" },
            { "exhaust", "消耗（用后离场）" },
            { "power", "永久（整场常驻）" },
        };

        private static readonly Dictionary<string, string> FormationTier = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "melee", "近战" },
            { "ranged", "远程" },
            { "tower", "防御塔" },
            { "siege", "攻城" },
        };

        private static readonly Dictionary<string, string> IntentCategory = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "attack", "攻击" },
            { "defense", "防御" },
            { "buff", "强化" },
            { "debuff", "负面" },
        };

        private static readonly Dictionary<string, string> StatusTarget = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "enemy_army", "敌方军队" },
            { "player_army", "玩家军队" },
        };

        private static readonly Dictionary<string, string> StatusScope = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "this_round", "本轮" },
            { "next_round", "下一轮" },
        };

        private static readonly Dictionary<string, string> Faction = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "alliance", "联盟" },
            { "bandit", "豺狼人" },
            { "murloc", "鱼人" },
        };

        private static readonly Dictionary<string, string> BuildingKind = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "keep", "主堡" },
            { "producer", "产兵建筑" },
            { "economy", "经济建筑" },
            { "defense", "防御建筑" },
        };

        private static readonly Dictionary<string, string> Evidence = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>卡牌类型：strategy → 策略。</summary>
        public static string CardTypeOf(string value) => Lookup(CardType, value);

        /// <summary>生命周期：normal / exhaust / power。</summary>
        public static string LifecycleOf(string value) => Lookup(Lifecycle, value);

        /// <summary>站位层级：melee 近战 / ranged 远程 / tower 防御塔 / siege 攻城。</summary>
        public static string FormationTierOf(string value) => Lookup(FormationTier, value);

        /// <summary>意图定性：attack 攻击 / defense 防御 / buff 强化 / debuff 负面。</summary>
        public static string CategoryOf(string value) => Lookup(IntentCategory, value);

        /// <summary>状态目标：enemy_army 敌方军队 / player_army 玩家军队。</summary>
        public static string StatusTargetOf(string value) => Lookup(StatusTarget, value);

        /// <summary>状态持续：this_round 本轮 / next_round 下一轮。</summary>
        public static string StatusScopeOf(string value) => Lookup(StatusScope, value);

        /// <summary>阵营：alliance 联盟 / bandit 豺狼人 / murloc 鱼人。</summary>
        public static string FactionOf(string value) => Lookup(Faction, value);

        /// <summary>建筑类型：keep 主堡 / producer 产兵建筑 / economy 经济建筑 / defense 防御建筑。</summary>
        public static string BuildingKindOf(string value) => Lookup(BuildingKind, value);

        /// <summary>是否登记过（自检用：未登记的枚举值会被界面染红）。</summary>
        public static bool IsKnownCategory(string value) => IntentCategory.ContainsKey(value ?? "");

        /// <summary>
        /// 把一批原始枚举值映射成"中文（原始值）"的提示串，只用于 tooltip / 只读展示。
        /// 例：["attack","buff"] → "攻击 / 强化"。
        /// </summary>
        public static string JoinOf(IEnumerable<string> values, Func<string, string> mapping)
        {
            if (values == null) return "—";
            var parts = new List<string>();
            foreach (string v in values)
            {
                if (string.IsNullOrEmpty(v)) continue;
                parts.Add(mapping == null ? v : mapping(v));
            }
            return parts.Count == 0 ? "—" : string.Join(" / ", parts);
        }

        private static string Lookup(Dictionary<string, string> table, string value)
        {
            if (string.IsNullOrEmpty(value)) return Unset;
            string zh;
            return table.TryGetValue(value, out zh) ? zh : value;
        }
    }
}
#endif
