using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 附魔效果词表（`Content/data/enchantments.json › enchantments[].effect` 的唯一合法值）。
    ///
    /// 口径（BATON_F）：附魔 = 卡牌的 `+` 之外**第二条**强化通道，只改这张卡既有的原子行为，
    /// **不新增一张卡**、不写第二份规则；事件 / 遗物 / 营火全走同一个 <see cref="EnchantmentService"/>。
    /// </summary>
    public static class EnchantmentEffects
    {
        /// <summary>回响：打出后主效果额外再触发 1 次。</summary>
        public const string Echo = "echo";
        /// <summary>活力：策略牌产出的兵 / 塔数量额外 +N。</summary>
        public const string Vigor = "vigor";
        /// <summary>轻便：本牌 CP 费用永久 -N（最低 0）。</summary>
        public const string Lightweight = "lightweight";
        /// <summary>充能：打出本牌后回复 N 点 CP。</summary>
        public const string Refund = "refund";
        /// <summary>混沌：每次抽到手牌时，本回合 CP 费用在 [min,max] 之间随机。</summary>
        public const string Chaos = "chaos";

        public static readonly string[] All = { Echo, Vigor, Lightweight, Refund, Chaos };

        public static bool IsValid(string v)
        {
            for (int i = 0; i < All.Length; i++)
                if (string.Equals(All[i], v, StringComparison.Ordinal)) return true;
            return false;
        }
    }

    /// <summary>一条附魔定义（`enchantments.json` 的一行）。</summary>
    public sealed class EnchantmentDef
    {
        public string Id = "";
        public string NameKey = "";
        public string DescKey = "";
        public string Icon = "";
        /// <summary><see cref="EnchantmentEffects"/> 之一。</summary>
        public string Effect = "";
        /// <summary>数值载荷：echo 的次数 / vigor 的 +N / lightweight 的 -N / refund 的 +N。</summary>
        public int Value = 1;
        /// <summary>chaos 的下限 / 上限（闭区间）。</summary>
        public int MinValue;
        public int MaxValue = 2;
        public string Rarity = CardRarities.Common;
        /// <summary>掉落权重（事件随机 / 遗物随机命中时用）。</summary>
        public double Weight = 1.0;
        /// <summary>允许刻上的卡型（空 = 三类通用）；写 strategy 就只给策略牌。</summary>
        public readonly List<string> CardTypes = new List<string>();

        public bool Allows(string cardType)
        {
            if (CardTypes.Count == 0) return true;
            for (int i = 0; i < CardTypes.Count; i++)
                if (string.Equals(CardTypes[i], cardType, StringComparison.Ordinal)) return true;
            return false;
        }

        public bool IsValid(out string error)
        {
            error = "";
            if (string.IsNullOrEmpty(Id)) { error = "附魔缺 id"; return false; }
            if (!EnchantmentEffects.IsValid(Effect)) { error = $"附魔 {Id} 的 effect={Effect} 非法"; return false; }
            if (string.IsNullOrEmpty(NameKey) || string.IsNullOrEmpty(DescKey))
            {
                error = $"附魔 {Id} 缺 name_key / desc_key";
                return false;
            }
            if (!CardRarities.IsValid(Rarity)) { error = $"附魔 {Id} 的 rarity={Rarity} 非法"; return false; }
            switch (Effect)
            {
                case EnchantmentEffects.Echo:
                case EnchantmentEffects.Vigor:
                case EnchantmentEffects.Lightweight:
                case EnchantmentEffects.Refund:
                    if (Value < 1) { error = $"附魔 {Id} 的 value 必须 ≥ 1"; return false; }
                    break;
                case EnchantmentEffects.Chaos:
                    if (MinValue < 0 || MaxValue < MinValue || MaxValue > 3)
                    {
                        error = $"附魔 {Id} 的混沌区间非法（{MinValue}..{MaxValue}）";
                        return false;
                    }
                    break;
            }
            for (int i = 0; i < CardTypes.Count; i++)
                if (!CardKinds.IsValid(CardTypes[i]))
                {
                    error = $"附魔 {Id} 的 card_types 含非法卡型 {CardTypes[i]}";
                    return false;
                }
            if (Weight < 0.0) { error = $"附魔 {Id} 的 weight<0"; return false; }
            return true;
        }
    }

    /// <summary>`Content/data/enchantments.json` 的解析结果（纯 C#，零 Godot）。</summary>
    public sealed class EnchantmentCatalog
    {
        public static readonly EnchantmentCatalog Empty = new EnchantmentCatalog();

        public readonly List<EnchantmentDef> All = new List<EnchantmentDef>();
        private readonly Dictionary<string, EnchantmentDef> _byId =
            new Dictionary<string, EnchantmentDef>(StringComparer.Ordinal);

        public int Count => All.Count;

        public static EnchantmentCatalog FromDict(IDictionary<string, object> d, List<string> notes)
        {
            var catalog = new EnchantmentCatalog();
            if (d == null)
            {
                notes?.Add("enchantments 为空");
                return catalog;
            }
            var rows = JVal.List(d, "enchantments");
            if (rows == null)
            {
                notes?.Add("enchantments 缺 enchantments[]");
                return catalog;
            }
            foreach (object raw in rows)
            {
                var row = JVal.AsDict(raw);
                if (row == null) continue;
                var def = new EnchantmentDef
                {
                    Id = JVal.Str(row, "id"),
                    NameKey = JVal.Str(row, "name_key"),
                    DescKey = JVal.Str(row, "desc_key"),
                    Icon = JVal.Str(row, "icon"),
                    Effect = JVal.Str(row, "effect"),
                    Value = JVal.Int(row, "value", 1),
                    MinValue = JVal.Int(row, "min", 0),
                    MaxValue = JVal.Int(row, "max", 2),
                    Rarity = CardRarities.Normalize(JVal.Str(row, "rarity", CardRarities.Common)),
                    Weight = JVal.Double(row, "weight", 1.0),
                };
                string[] types = JVal.StringArray(row, "card_types");
                if (types != null) def.CardTypes.AddRange(types);
                if (string.IsNullOrEmpty(def.Id)) continue;
                if (catalog._byId.ContainsKey(def.Id))
                {
                    notes?.Add($"enchantments：重复 id {def.Id}");
                    continue;
                }
                catalog._byId[def.Id] = def;
                catalog.All.Add(def);
            }
            return catalog;
        }

        public EnchantmentDef Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return _byId.TryGetValue(id, out EnchantmentDef def) ? def : null;
        }

        public List<string> Ids()
        {
            var ids = new List<string>(All.Count);
            foreach (EnchantmentDef def in All) ids.Add(def.Id);
            return ids;
        }

        public List<string> Validate()
        {
            var errors = new List<string>();
            if (All.Count < 5) errors.Add($"enchantments：五条核心附魔必须全部就位（当前 {All.Count}）");
            string[] required =
            {
                "ench_echo", "ench_vigor", "ench_lightweight", "ench_refund", "ench_chaos",
            };
            foreach (string id in required)
                if (Get(id) == null) errors.Add($"enchantments：缺核心附魔 {id}");
            foreach (EnchantmentDef def in All)
                if (!def.IsValid(out string error)) errors.Add("enchantments：" + error);
            return errors;
        }
    }

    /// <summary>
    /// 统一附魔服务（BATON_F）：**事件与遗物共用同一份原子效果**。
    ///
    /// 这里只放"规则形状 + 查询"，真正改牌组数据的入口在 <see cref="RunState"/>（唯一写入口）；
    /// 战斗里读的是卡实例上的附魔快照（<see cref="CardInstance"/>），不再去查第二份表。
    /// </summary>
    public static class EnchantmentService
    {
        public const string ModePlayerPick = "player_pick";
        public const string ModeRandomMatching = "random_matching";
        public const string ModeTriggeringCard = "triggering_card";

        public static bool IsValidMode(string mode)
        {
            return mode == ModePlayerPick || mode == ModeRandomMatching || mode == ModeTriggeringCard;
        }

        /// <summary>
        /// 这张卡能不能刻这条附魔（一张卡最多一个附魔；状态牌 / 诅咒不可刻）。
        /// 返回 false 时 <paramref name="reason"/> 是给界面翻译的拒绝码。
        /// </summary>
        public static bool CanEnchant(EnchantmentCatalog catalog, string enchantId, CardDef card,
            bool alreadyEnchanted, out string reason)
        {
            reason = "";
            EnchantmentDef def = catalog != null ? catalog.Get(enchantId) : null;
            if (def == null) { reason = "enchant_unknown"; return false; }
            if (card == null) { reason = "card_unknown"; return false; }
            if (alreadyEnchanted) { reason = "already_enchanted"; return false; }
            if (card.StatusCard || card.Curse) { reason = "not_enchantable"; return false; }
            if (!def.Allows(card.CardType)) { reason = "card_type_filtered"; return false; }
            return true;
        }

        /// <summary>轻便：基础费用 -N，最低 0（星级倍率在外层再乘）。</summary>
        public static int LightweightCost(int baseCost, string effect, int value)
        {
            if (!string.Equals(effect, EnchantmentEffects.Lightweight, StringComparison.Ordinal)) return baseCost;
            return Math.Max(baseCost - Math.Max(value, 1), 0);
        }

        /// <summary>混沌：每次抽到手牌时现摇一个 0..max 的费用。</summary>
        public static int RollChaosCost(EnchantmentDef def, Rng rng)
        {
            if (def == null || rng == null) return 0;
            int lo = Math.Max(def.MinValue, 0);
            int hi = Math.Max(def.MaxValue, lo);
            return rng.RangeInt(lo, hi);
        }

        /// <summary>按权重挑一条可刻在这张卡上的附魔（事件 `mode=random_matching` 用）。</summary>
        public static EnchantmentDef PickWeighted(EnchantmentCatalog catalog, CardDef card, Rng rng)
        {
            if (catalog == null || rng == null || catalog.All.Count == 0) return null;
            var pool = new List<EnchantmentDef>();
            var weights = new List<double>();
            foreach (EnchantmentDef def in catalog.All)
            {
                if (card != null && !def.Allows(card.CardType)) continue;
                pool.Add(def);
                weights.Add(Math.Max(def.Weight, 0.0));
            }
            if (pool.Count == 0) return null;
            int index = rng.WeightedIndex(weights.ToArray());
            if (index < 0 || index >= pool.Count) index = 0;
            return pool[index];
        }
    }
}
