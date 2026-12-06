using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>一张卷轴（对标《杀戮尖塔》药水）：只存数据，效果由 RunState 唯一结算。</summary>
    public sealed class ScrollDef
    {
        public string Id = "";
        public string NameKey = "";
        public string DescKey = "";
        public string Icon = "";
        /// <summary>strength / iron_wall / cp / draw / vulnerable（见 <see cref="ScrollEffects"/>）。</summary>
        public string Effect = "";
        public int Amount;
    }

    public static class ScrollEffects
    {
        public const string Strength = "strength";
        public const string IronWall = "iron_wall";
        public const string Cp = "cp";
        public const string Draw = "draw";
        public const string Vulnerable = "vulnerable";

        public static bool IsKnown(string effect)
        {
            return effect == Strength || effect == IronWall || effect == Cp ||
                   effect == Draw || effect == Vulnerable;
        }
    }

    /// <summary>
    /// `Content/data/scrolls.json` 的解析结果（纯 C#，零 Godot）。
    /// 卷轴货架的数量 / 价格区间也在这里，避免第二份数值。
    /// </summary>
    public sealed class ScrollCatalog
    {
        public int ShopSlotsMin = 2;
        public int ShopSlotsMax = 3;
        public int ShopPriceMin = 50;
        public int ShopPriceMax = 65;
        public double ShopPriceJitter = 0.10;

        public readonly List<ScrollDef> All = new List<ScrollDef>();
        private readonly Dictionary<string, ScrollDef> _byId =
            new Dictionary<string, ScrollDef>(StringComparer.Ordinal);

        public static ScrollCatalog FromDict(IDictionary<string, object> d, List<string> notes)
        {
            var catalog = new ScrollCatalog();
            if (d == null)
            {
                notes.Add("scrolls 为空");
                return catalog;
            }
            var shop = JVal.Dict(d, "shop");
            if (shop != null)
            {
                catalog.ShopSlotsMin = JVal.Int(shop, "slots_min", catalog.ShopSlotsMin);
                catalog.ShopSlotsMax = JVal.Int(shop, "slots_max", catalog.ShopSlotsMax);
                catalog.ShopPriceMin = JVal.Int(shop, "price_min", catalog.ShopPriceMin);
                catalog.ShopPriceMax = JVal.Int(shop, "price_max", catalog.ShopPriceMax);
                catalog.ShopPriceJitter = JVal.Double(shop, "price_jitter", catalog.ShopPriceJitter);
            }
            else notes.Add("scrolls 缺 shop");

            var rows = JVal.List(d, "scrolls");
            if (rows == null)
            {
                notes.Add("scrolls 缺 scrolls[]");
                return catalog;
            }
            foreach (object raw in rows)
            {
                var row = JVal.AsDict(raw);
                if (row == null) continue;
                var def = new ScrollDef
                {
                    Id = JVal.Str(row, "id"),
                    NameKey = JVal.Str(row, "name_key"),
                    DescKey = JVal.Str(row, "desc_key"),
                    Icon = JVal.Str(row, "icon"),
                    Effect = JVal.Str(row, "effect"),
                    Amount = JVal.Int(row, "amount", 0),
                };
                if (string.IsNullOrEmpty(def.Id)) continue;
                if (catalog._byId.ContainsKey(def.Id))
                {
                    notes.Add($"scrolls：重复 id {def.Id}");
                    continue;
                }
                catalog._byId[def.Id] = def;
                catalog.All.Add(def);
            }
            return catalog;
        }

        public ScrollDef Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return _byId.TryGetValue(id, out ScrollDef def) ? def : null;
        }

        public List<string> Ids()
        {
            var ids = new List<string>(All.Count);
            foreach (ScrollDef def in All) ids.Add(def.Id);
            return ids;
        }

        public List<string> Validate()
        {
            var errors = new List<string>();
            if (All.Count < 5) errors.Add($"scrolls：至少需要 5 种卷轴（当前 {All.Count}）");
            if (ShopSlotsMin < 1 || ShopSlotsMax < ShopSlotsMin || ShopSlotsMax > All.Count)
                errors.Add($"scrolls：shop.slots=[{ShopSlotsMin},{ShopSlotsMax}] 非法");
            if (ShopPriceMin <= 0 || ShopPriceMax < ShopPriceMin)
                errors.Add($"scrolls：shop.price=[{ShopPriceMin},{ShopPriceMax}] 非法");
            if (ShopPriceJitter < 0.0 || ShopPriceJitter > 1.0)
                errors.Add($"scrolls：shop.price_jitter={ShopPriceJitter} 必须在 [0,1]");
            var seenEffects = new HashSet<string>(StringComparer.Ordinal);
            foreach (ScrollDef def in All)
            {
                if (string.IsNullOrEmpty(def.NameKey) || string.IsNullOrEmpty(def.DescKey))
                    errors.Add($"scrolls：{def.Id} 缺 name_key / desc_key");
                if (string.IsNullOrEmpty(def.Icon))
                    errors.Add($"scrolls：{def.Id} 缺 icon");
                if (!ScrollEffects.IsKnown(def.Effect))
                    errors.Add($"scrolls：{def.Id} 的 effect={def.Effect} 非法");
                else if (!seenEffects.Add(def.Effect))
                    errors.Add($"scrolls：effect={def.Effect} 重复（每种效果只该有一张经典卷轴）");
                if (def.Amount <= 0) errors.Add($"scrolls：{def.Id} 的 amount={def.Amount} 必须 > 0");
            }
            return errors;
        }
    }
}
