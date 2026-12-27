using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 卡面语义关键词的**唯一 id 词表**（BATON_05B）。
    /// 这里只认 6 个词：动作标签（征募 / 工事）与生产修饰（转换 / 替换 / 追加 / 回响）。
    /// 标题 / 定义文案在 `Content/i18n/ui.csv`；颜色与版式在 `juice_config.json › card_keywords`。
    /// </summary>
    public static class CardKeywordIds
    {
        public const string Recruit = "recruit";
        public const string Fortify = "fortify";
        public const string Convert = "convert";
        public const string Replace = "replace";
        public const string Append = "append";
        public const string Echo = "echo";

        public static readonly string[] All = { Recruit, Fortify, Convert, Replace, Append, Echo };

        public static bool IsValid(string id)
        {
            for (int i = 0; i < All.Length; i++)
                if (string.Equals(All[i], id, StringComparison.Ordinal)) return true;
            return false;
        }
    }

    /// <summary>
    /// 卡牌语义解析（BATON_05B）：**所有 "这张牌挂什么标签 / 有哪些关键词" 的判断只在这里**。
    ///   · 动作标签 `[征募]` / `[工事]` 来自 `required_tile_strategy`（只认策略牌且可打出）；
    ///   · 生产修饰 `转换 / 替换 / 追加` 来自 `production.mode`，**只用于征募牌**
    ///     （工事牌的 convert/replace/add 只是内部生产算法，不对外显示招募动词，
    ///     因为 ui.csv 的 kw_* 定义以"主体军团 / 士兵"为口径）；
    ///   · `回响` 来自当前牌实例的附魔效果（`echo`），由调用方传入，不是卡牌定义字段。
    /// 界面 / 桥 / 文案上下文都读这一份，禁止在 GDScript 里按 id 写特判。
    /// </summary>
    public static class CardSemantics
    {
        /// <summary>动作标签：recruit / fortify；不是策略牌 / 不可打出 / 其他策略 → ""。</summary>
        public static string ActionTagOf(string cardType, string requiredTileStrategy, bool unplayable)
        {
            if (unplayable || !string.Equals(cardType, CardKinds.Strategy, StringComparison.Ordinal)) return "";
            if (string.Equals(requiredTileStrategy, TileStrategies.Recruit, StringComparison.Ordinal))
                return CardKeywordIds.Recruit;
            if (string.Equals(requiredTileStrategy, TileStrategies.Fortify, StringComparison.Ordinal))
                return CardKeywordIds.Fortify;
            return "";
        }

        /// <summary>生产修饰关键词：convert / replace / append；仅征募牌；base 或无 = ""。</summary>
        public static string ModifierOf(string cardType, string requiredTileStrategy, bool unplayable,
            string productionMode)
        {
            if (ActionTagOf(cardType, requiredTileStrategy, unplayable) != CardKeywordIds.Recruit) return "";
            switch (productionMode ?? "")
            {
                case ProductionModes.Convert: return CardKeywordIds.Convert;
                case ProductionModes.Replace: return CardKeywordIds.Replace;
                case ProductionModes.Add: return CardKeywordIds.Append;
                default: return "";
            }
        }

        public static string ActionTagOf(CardDef card, bool upgraded = false)
        {
            if (card == null) return "";
            return ActionTagOf(card.CardType, card.RequiredTileStrategy, card.Unplayable);
        }

        public static string ModifierOf(CardDef card, bool upgraded = false)
        {
            if (card == null) return "";
            return ModifierOf(card.CardType, card.RequiredTileStrategy, card.Unplayable,
                card.ProductionModeOf(upgraded));
        }

        /// <summary>按展示顺序收集一张牌当前的关键词（去重）：动作标签 → 生产修饰 → 回响。</summary>
        public static void CollectKeywords(CardDef card, bool upgraded, string enchantEffect, List<string> into)
        {
            if (into == null) return;
            AddUnique(into, ActionTagOf(card, upgraded));
            AddUnique(into, ModifierOf(card, upgraded));
            if (string.Equals(enchantEffect, EnchantmentEffects.Echo, StringComparison.Ordinal))
                AddUnique(into, CardKeywordIds.Echo);
        }

        public static List<string> KeywordsOf(CardDef card, bool upgraded, string enchantEffect)
        {
            var list = new List<string>();
            CollectKeywords(card, upgraded, enchantEffect, list);
            return list;
        }

        private static void AddUnique(List<string> into, string keyword)
        {
            if (string.IsNullOrEmpty(keyword)) return;
            if (!into.Contains(keyword)) into.Add(keyword);
        }

        /// <summary>关键词标题的 i18n key：征募 / 工事复用策略名，其余用 kw_*_name。</summary>
        public static string NameKeyOf(string keyword)
        {
            switch (keyword)
            {
                case CardKeywordIds.Recruit: return "strategy.recruit";
                case CardKeywordIds.Fortify: return "strategy.fortify";
                case CardKeywordIds.Convert: return "kw_convert_name";
                case CardKeywordIds.Replace: return "kw_replace_name";
                case CardKeywordIds.Append: return "kw_append_name";
                case CardKeywordIds.Echo: return "kw_echo_name";
                default: return "";
            }
        }

        /// <summary>关键词定义的 i18n key（kw_*）。</summary>
        public static string DescKeyOf(string keyword)
        {
            return string.IsNullOrEmpty(keyword) ? "" : "kw_" + keyword;
        }
    }
}
