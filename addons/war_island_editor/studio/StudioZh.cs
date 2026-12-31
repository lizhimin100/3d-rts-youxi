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
            { "strategy", "策略牌" },
            { "build", "建筑牌" },
            { "general", "通用牌" },
        };

        private static readonly Dictionary<string, string> Lifecycle = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "normal", "常规（用后进弃牌堆）" },
            { "exhaust", "消耗（用后移入消耗堆）" },
            { "power", "常驻（整场常驻）" },
        };

        private static readonly Dictionary<string, string> CardRarity = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "common", "普通" },
            { "uncommon", "罕见" },
            { "rare", "稀有" },
        };

        private static readonly Dictionary<string, string> FormationTier = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "melee", "近战" },
            { "ranged", "远程" },
            { "tower", "固守（旧标识）" },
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
            { "enemy_army", "自身" },
            { "player_army", "玩家" },
        };

        private static readonly Dictionary<string, string> StatusScope = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "this_round", "本轮" },
            { "next_round", "下回合" },
        };

        private static readonly Dictionary<string, string> TriggerMode = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "active", "主动发动" },
            { "passive", "自动生效" },
        };

        private static readonly Dictionary<string, string> StrategyScope = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "self", "仅本格" },
            { "self_only", "仅自身格（self_only）" },
            { "vertical_neighbors", "上下相邻格" },
            { "horizontal_neighbors", "左右相邻格" },
            { "cross_neighbors", "跨行错位相邻格" },
            { "same_row", "整行（同排全部格）" },
            { "same_row_adjacent", "同排紧邻单格（左优先）" },
            { "same_row_both_adjacent", "同排紧邻双格（左右同时）" },
            { "self_and_same_row_both_adjacent", "自身与同排左右紧邻格" },
            { "same_row_leftmost", "同排最左目标格" },
            { "same_row_rightmost", "同排最右目标格" },
            { "same_row_all", "同排全部目标格（不含自身）" },
            { "targeted_tile", "指定目标格" },
        };

        /// <summary>同排紧邻作用域的合法目标能力（CAMP_REFORGE_05B）。</summary>
        private static readonly Dictionary<string, string> StrategyCapability = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "producer", "合法产能建筑" },
            { "recruit", "可征募建筑" },
            { "troops", "可训练进攻士兵的建筑" },
            { "fortify", "可工事建筑" },
        };

        private static readonly Dictionary<string, string> StrategyOp = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "bonus_spawn", "额外出兵" },
            { "bonus_spawn_count", "追加产出数" },
            { "external_add", "外部追加固定兵（一次征募一次）" },
            { "grant_capability", "授予临时能力（三档产量）" },
            { "grant_unit_buff", "赋予状态" },
            { "range_add", "追加射程" },
            { "cp_bonus", "CP 上限/当前 +N" },
            { "draw_bonus", "额外抽牌" },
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

        /// <summary>卡牌稀有度：common 普通 / uncommon 罕见 / rare 稀有（奖励池权重用）。</summary>
        public static string CardRarityOf(string value) => Lookup(CardRarity, value);

        /// <summary>站位层级：melee 近战 / ranged 远程 / tower 防御塔 / siege 攻城。</summary>
        public static string FormationTierOf(string value) => Lookup(FormationTier, value);

        /// <summary>意图定性：attack 攻击 / defense 防御 / buff 强化 / debuff 负面。</summary>
        public static string CategoryOf(string value) => Lookup(IntentCategory, value);

        /// <summary>状态目标：enemy_army 敌方军队 / player_army 玩家军队。</summary>
        public static string StatusTargetOf(string value) => Lookup(StatusTarget, value);

        /// <summary>状态持续：this_round 本轮 / next_round 下回合。</summary>
        public static string StatusScopeOf(string value) => Lookup(StatusScope, value);

        /// <summary>策略触发：active 主动发动 / passive 自动生效。</summary>
        public static string TriggerModeOf(string value) => Lookup(TriggerMode, value);

        /// <summary>策略对象：本格 / 上下 / 左右 / 十字 / 整行 / 同排紧邻。</summary>
        public static string StrategyScopeOf(string value) => Lookup(StrategyScope, value);

        /// <summary>目标能力：合法产能 / 可征募 / 可训练士兵 / 可工事（空 = 无）。</summary>
        public static string StrategyCapabilityOf(string value) => Lookup(StrategyCapability, value);

        /// <summary>策略原子效果：额外出兵 / 追加产出数 / 外部追加 / 授予临时能力 / 赋予状态 / 追加射程。</summary>
        public static string StrategyOpOf(string value) => Lookup(StrategyOp, value);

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
