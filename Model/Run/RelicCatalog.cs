using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 遗物（`Content/data/relics.json`）：整局常驻的被动收藏品。
    ///
    /// BATON_F 口径：遗物**也能附魔**——拾取时走与事件完全相同的 `enchant_card` 原子效果
    /// （<see cref="EventOpDef"/>），不允许第二套写法。
    /// </summary>
    public sealed class RelicDef
    {
        public string Id = "";
        public string NameKey = "";
        public string DescKey = "";
        public string Icon = "";
        public string Rarity = CardRarities.Common;
        /// <summary>拾取时立刻结算的原子效果（与事件 ops 同一份词表）。</summary>
        public readonly List<EventOpDef> PickupOps = new List<EventOpDef>();
        public string Note = "";
    }

    public sealed class RelicCatalog
    {
        public static readonly RelicCatalog Empty = new RelicCatalog();

        public readonly List<RelicDef> All = new List<RelicDef>();
        private readonly Dictionary<string, RelicDef> _byId =
            new Dictionary<string, RelicDef>(StringComparer.Ordinal);

        public int Count => All.Count;

        public static RelicCatalog FromDict(IDictionary<string, object> d, List<string> notes)
        {
            var catalog = new RelicCatalog();
            if (d == null) return catalog;
            var rows = JVal.List(d, "relics");
            if (rows == null)
            {
                notes?.Add("relics 缺 relics[]");
                return catalog;
            }
            foreach (object raw in rows)
            {
                var row = JVal.AsDict(raw);
                if (row == null) continue;
                var def = new RelicDef
                {
                    Id = JVal.Str(row, "id"),
                    NameKey = JVal.Str(row, "name_key"),
                    DescKey = JVal.Str(row, "desc_key"),
                    Icon = JVal.Str(row, "icon"),
                    Rarity = CardRarities.Normalize(JVal.Str(row, "rarity", CardRarities.Common)),
                    Note = JVal.Str(row, "note"),
                };
                if (string.IsNullOrEmpty(def.Id)) continue;
                if (catalog._byId.ContainsKey(def.Id))
                {
                    notes?.Add($"relics：重复 id {def.Id}");
                    continue;
                }
                var ops = JVal.List(row, "pickup_ops");
                if (ops != null)
                {
                    foreach (object opRaw in ops)
                    {
                        EventOpDef op = EventOpDef.Parse(JVal.AsDict(opRaw));
                        if (op != null) def.PickupOps.Add(op);
                    }
                }
                catalog._byId[def.Id] = def;
                catalog.All.Add(def);
            }
            return catalog;
        }

        public RelicDef Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return _byId.TryGetValue(id, out RelicDef def) ? def : null;
        }

        public List<string> Ids()
        {
            var ids = new List<string>(All.Count);
            foreach (RelicDef def in All) ids.Add(def.Id);
            return ids;
        }

        public List<string> Validate()
        {
            var errors = new List<string>();
            foreach (RelicDef def in All)
            {
                if (string.IsNullOrEmpty(def.NameKey) || string.IsNullOrEmpty(def.DescKey))
                    errors.Add($"relics：{def.Id} 缺 name_key / desc_key");
                if (!CardRarities.IsValid(def.Rarity))
                    errors.Add($"relics：{def.Id} 的 rarity={def.Rarity} 非法");
                for (int i = 0; i < def.PickupOps.Count; i++)
                {
                    EventOpDef op = def.PickupOps[i];
                    if (!op.IsValid(out string error))
                        errors.Add($"relics：{def.Id} 的 pickup_ops[{i}]：{error}");
                    else if (EventOps.NeedsPick(op))
                        errors.Add($"relics：{def.Id} 的 pickup_ops[{i}] 需要玩家挑牌（遗物拾取必须自动结算）");
                    else if (op.Op == EventOps.StartBattle)
                        errors.Add($"relics：{def.Id} 的 pickup_ops[{i}] 不许排战斗（遗物没有战斗入口）");
                }
            }
            return errors;
        }
    }
}
