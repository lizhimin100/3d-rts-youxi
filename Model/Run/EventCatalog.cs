using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>随机事件里的一个选项（数据驱动：收益 / 代价 / 抽卡 / 锻造 / 删牌全在 events.json）。</summary>
    public sealed class EventOptionDef
    {
        public string Id = "";
        public string LabelKey = "";
        public string ResultKey = "";

        public int CostHp;
        public int CostGold;
        public int GainGold;
        public int HealHp;
        public int MaxHpGain;

        /// <summary>"" / random（全部卷轴）/ fixed（scroll_id）/ pool（scroll_pool 里随机）。</summary>
        public string ScrollMode = "";
        public string ScrollId = "";
        public readonly List<string> ScrollPool = new List<string>();

        /// <summary>"" / uncommon_or_rare / strategy。</summary>
        public string CardMode = "";
        /// <summary>需要玩家从牌组里挑一张牌来锻造（会先弹选牌器）。</summary>
        public bool UpgradeCard;
        /// <summary>随机升级牌组里一张未升级卡牌（不弹选牌器）。</summary>
        public bool RandomUpgradeCard;
        /// <summary>需要玩家从牌组里挑一张牌移除（会先弹选牌器）。</summary>
        public bool RemoveCard;

        public bool NeedsCardPick => UpgradeCard || RemoveCard;
        public string PickMode => UpgradeCard ? "forge" : (RemoveCard ? "remove" : "");
    }

    public sealed class EventDef
    {
        public string Id = "";
        public string TitleKey = "";
        public string DescKey = "";
        public string Art = "";
        public readonly List<EventOptionDef> Options = new List<EventOptionDef>();
    }

    /// <summary>`Content/data/events.json` 的解析结果（纯 C#，零 Godot）。</summary>
    public sealed class EventCatalog
    {
        public readonly List<EventDef> All = new List<EventDef>();
        private readonly Dictionary<string, EventDef> _byId =
            new Dictionary<string, EventDef>(StringComparer.Ordinal);

        public static EventCatalog FromDict(IDictionary<string, object> d, List<string> notes)
        {
            var catalog = new EventCatalog();
            if (d == null)
            {
                notes.Add("events 为空");
                return catalog;
            }
            var rows = JVal.List(d, "events");
            if (rows == null)
            {
                notes.Add("events 缺 events[]");
                return catalog;
            }
            foreach (object raw in rows)
            {
                var row = JVal.AsDict(raw);
                if (row == null) continue;
                var def = new EventDef
                {
                    Id = JVal.Str(row, "id"),
                    TitleKey = JVal.Str(row, "title_key"),
                    DescKey = JVal.Str(row, "desc_key"),
                    Art = JVal.Str(row, "art"),
                };
                if (string.IsNullOrEmpty(def.Id)) continue;
                if (catalog._byId.ContainsKey(def.Id))
                {
                    notes.Add($"events：重复 id {def.Id}");
                    continue;
                }
                var options = JVal.List(row, "options");
                if (options != null)
                {
                    foreach (object optRaw in options)
                    {
                        var optRow = JVal.AsDict(optRaw);
                        if (optRow == null) continue;
                        var opt = new EventOptionDef
                        {
                            Id = JVal.Str(optRow, "id"),
                            LabelKey = JVal.Str(optRow, "label_key"),
                            ResultKey = JVal.Str(optRow, "result_key"),
                            CostHp = JVal.Int(optRow, "cost_hp", 0),
                            CostGold = JVal.Int(optRow, "cost_gold", 0),
                            GainGold = JVal.Int(optRow, "gain_gold", 0),
                            HealHp = JVal.Int(optRow, "heal_hp", 0),
                            MaxHpGain = JVal.Int(optRow, "max_hp_gain", 0),
                            ScrollMode = JVal.Str(optRow, "scroll_mode"),
                            ScrollId = JVal.Str(optRow, "scroll_id"),
                            CardMode = JVal.Str(optRow, "card_mode"),
                            UpgradeCard = JVal.Bool(optRow, "upgrade_card"),
                            RandomUpgradeCard = JVal.Bool(optRow, "random_upgrade_card"),
                            RemoveCard = JVal.Bool(optRow, "remove_card"),
                        };
                        var pool = JVal.StringArray(optRow, "scroll_pool");
                        if (pool != null) opt.ScrollPool.AddRange(pool);
                        def.Options.Add(opt);
                    }
                }
                catalog._byId[def.Id] = def;
                catalog.All.Add(def);
            }
            return catalog;
        }

        public EventDef Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return _byId.TryGetValue(id, out EventDef def) ? def : null;
        }

        public List<string> Ids()
        {
            var ids = new List<string>(All.Count);
            foreach (EventDef def in All) ids.Add(def.Id);
            return ids;
        }

        public List<string> Validate(ScrollCatalog scrolls)
        {
            var errors = new List<string>();
            if (All.Count < 5) errors.Add($"events：至少需要 5 个随机事件（当前 {All.Count}）");
            foreach (EventDef def in All)
            {
                if (string.IsNullOrEmpty(def.TitleKey) || string.IsNullOrEmpty(def.DescKey))
                    errors.Add($"events：{def.Id} 缺 title_key / desc_key");
                if (string.IsNullOrEmpty(def.Art))
                    errors.Add($"events：{def.Id} 缺 art");
                if (def.Options.Count < 2 || def.Options.Count > 3)
                    errors.Add($"events：{def.Id} 必须有 2~3 个选项（当前 {def.Options.Count}）");
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (EventOptionDef opt in def.Options)
                {
                    string tag = $"{def.Id}/{opt.Id}";
                    if (string.IsNullOrEmpty(opt.Id) || !seen.Add(opt.Id))
                        errors.Add($"events：{tag} 的 option id 缺失或重复");
                    if (string.IsNullOrEmpty(opt.LabelKey) || string.IsNullOrEmpty(opt.ResultKey))
                        errors.Add($"events：{tag} 缺 label_key / result_key");
                    if (opt.CostHp < 0 || opt.CostGold < 0 || opt.GainGold < 0 ||
                        opt.HealHp < 0 || opt.MaxHpGain < 0)
                        errors.Add($"events：{tag} 的代价 / 收益不能为负");
                    if (opt.ScrollMode == "fixed")
                    {
                        if (string.IsNullOrEmpty(opt.ScrollId))
                            errors.Add($"events：{tag} 的 scroll_mode=fixed 但缺 scroll_id");
                        else if (scrolls != null && scrolls.Get(opt.ScrollId) == null)
                            errors.Add($"events：{tag} 引用了不存在的卷轴 {opt.ScrollId}");
                    }
                    else if (opt.ScrollMode == "pool")
                    {
                        if (opt.ScrollPool.Count == 0)
                            errors.Add($"events：{tag} 的 scroll_mode=pool 但 scroll_pool 为空");
                        else if (scrolls != null)
                        {
                            foreach (string id in opt.ScrollPool)
                                if (scrolls.Get(id) == null)
                                    errors.Add($"events：{tag} 引用了不存在的卷轴 {id}");
                        }
                    }
                    else if (opt.ScrollMode != "" && opt.ScrollMode != "random")
                        errors.Add($"events：{tag} 的 scroll_mode={opt.ScrollMode} 非法");
                    if (opt.CardMode != "" && opt.CardMode != "uncommon_or_rare" && opt.CardMode != "strategy")
                        errors.Add($"events：{tag} 的 card_mode={opt.CardMode} 非法");
                    if (opt.UpgradeCard && opt.RemoveCard)
                        errors.Add($"events：{tag} 不能同时要求锻造与删牌");
                }
            }
            return errors;
        }
    }
}
