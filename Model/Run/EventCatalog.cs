using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 一局事件 / 遗物的**原子效果**（BATON_F 统一词表）。
    ///
    /// 六个核心操作（Task Spec 点名的六条）：
    ///   · transform_card —— 指定 N 张牌变成同稀有度或更高的随机牌；
    ///   · modify_max_hp  —— 加/减本体生命上限（当前血夹在 1..上限）；
    ///   · add_curse      —— 往牌组塞一张诅咒；
    ///   · remove_card    —— 指定永久删 1 张（≥1 张时按张数选）；
    ///   · enchant_card   —— 指定牌刻附魔（<see cref="EnchantmentService"/> 唯一实现）；
    ///   · grant_tech     —— 解锁指定 / 随机可研究科技（严格前置 + 不重复）。
    ///
    /// 事件还需要的基础操作（heal / gold / add_card / add_relic / start_battle / lose_gold_all）
    /// 也走同一份结构，避免事件选项再长一堆平行字段。
    /// </summary>
    public static class EventOps
    {
        public const string TransformCard = "transform_card";
        public const string ModifyMaxHp = "modify_max_hp";
        public const string AddCurse = "add_curse";
        public const string RemoveCard = "remove_card";
        public const string EnchantCard = "enchant_card";
        public const string GrantTech = "grant_tech";

        public const string LoseHp = "lose_hp";
        public const string GainGold = "gain_gold";
        public const string LoseGold = "lose_gold";
        public const string LoseGoldAll = "lose_gold_all";
        public const string HealHp = "heal_hp";
        public const string AddCard = "add_card";
        public const string AddRelic = "add_relic";
        public const string StartBattle = "start_battle";

        public static readonly string[] All =
        {
            TransformCard, ModifyMaxHp, AddCurse, RemoveCard, EnchantCard, GrantTech,
            LoseHp, GainGold, LoseGold, LoseGoldAll, HealHp, AddCard, AddRelic, StartBattle,
        };

        public static bool IsValid(string op)
        {
            for (int i = 0; i < All.Length; i++)
                if (string.Equals(All[i], op, StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>这个 op 是否需要玩家先在牌组里挑牌（随机匹配型附魔不需要）。</summary>
        public static bool NeedsPick(string op)
        {
            return op == TransformCard || op == RemoveCard || op == EnchantCard;
        }

        public static bool NeedsPick(EventOpDef op)
        {
            if (op == null) return false;
            if (op.Op == EnchantCard) return op.Mode != EnchantmentService.ModeRandomMatching;
            return op.Op == TransformCard || op.Op == RemoveCard;
        }
    }

    public sealed class EventOpDef
    {
        public string Op = "";
        /// <summary>add_curse / add_card 的卡 id。</summary>
        public string CardId = "";
        /// <summary>enchant_card 的附魔 id。</summary>
        public string EnchantId = "";
        /// <summary>enchant_card / transform_card 的卡型过滤（空 = 不限）。</summary>
        public string CardTypeFilter = "";
        /// <summary>player_pick / random_matching / triggering_card。</summary>
        public string Mode = EnchantmentService.ModePlayerPick;
        /// <summary>grant_tech 的科技 id（空 = 随机一条当前可研究）。</summary>
        public string TechId = "";
        /// <summary>add_relic 的遗物 id（空 = 随机一件未拥有的遗物）。</summary>
        public string RelicId = "";
        /// <summary>add_relic 的最低稀有度（空 = 不限；rare / uncommon 用于"随机罕见遗物"）。</summary>
        public string RarityMin = "";
        /// <summary>数值：transform/remove 的 N，modify_max_hp 的增量，gold 的数量……</summary>
        public int Value;
        /// <summary>区间型数值（lose_hp / heal_hp）：min..max 由运行期 RNG 取。</summary>
        public int MinValue;
        public int MaxValue;
        /// <summary>start_battle 的触发概率（百分比 0..100）。</summary>
        public int Chance;
        /// <summary>start_battle：是否精英战。</summary>
        public bool Elite;
        /// <summary>start_battle：胜利额外金币。</summary>
        public int GoldReward;
        /// <summary>start_battle：胜利额外给一张随机稀有牌。</summary>
        public bool RareCard;

        public static EventOpDef Parse(IDictionary<string, object> row)
        {
            if (row == null) return null;
            var op = new EventOpDef
            {
                Op = JVal.Str(row, "op"),
                CardId = JVal.Str(row, "card_id"),
                EnchantId = JVal.Str(row, "enchant_id"),
                CardTypeFilter = JVal.Str(row, "card_type"),
                Mode = JVal.Str(row, "mode", EnchantmentService.ModePlayerPick),
                TechId = JVal.Str(row, "tech_id"),
                RelicId = JVal.Str(row, "relic_id"),
                RarityMin = JVal.Str(row, "rarity_min"),
                Value = JVal.Int(row, "value", 0),
                MinValue = JVal.Int(row, "min", 0),
                MaxValue = JVal.Int(row, "max", 0),
                Chance = JVal.Int(row, "chance", 0),
                Elite = JVal.Bool(row, "elite", false),
                GoldReward = JVal.Int(row, "gold", 0),
                RareCard = JVal.Bool(row, "rare_card", false),
            };
            if (string.IsNullOrEmpty(op.Op)) return null;
            return op;
        }

        /// <summary>结构校验（跨表引用由 RunState / EventCatalog.Validate 带目录再验）。</summary>
        public bool IsValid(out string error)
        {
            error = "";
            if (!EventOps.IsValid(Op)) { error = $"op={Op} 非法"; return false; }
            switch (Op)
            {
                case EventOps.TransformCard:
                    if (Value < 1) { error = "transform_card 的 value 必须 ≥ 1"; return false; }
                    if (!string.IsNullOrEmpty(CardTypeFilter) && !CardKinds.IsValid(CardTypeFilter))
                    { error = "transform_card 的 card_type 非法"; return false; }
                    break;
                case EventOps.ModifyMaxHp:
                    if (Value == 0) { error = "modify_max_hp 的 value 不能为 0"; return false; }
                    break;
                case EventOps.AddCurse:
                    if (string.IsNullOrEmpty(CardId)) { error = "add_curse 缺 card_id"; return false; }
                    break;
                case EventOps.RemoveCard:
                    if (Value < 1) { error = "remove_card 的 value 必须 ≥ 1"; return false; }
                    break;
                case EventOps.EnchantCard:
                    if (string.IsNullOrEmpty(EnchantId)) { error = "enchant_card 缺 enchant_id"; return false; }
                    if (!EnchantmentService.IsValidMode(Mode)) { error = $"enchant_card 的 mode={Mode} 非法"; return false; }
                    if (!string.IsNullOrEmpty(CardTypeFilter) && !CardKinds.IsValid(CardTypeFilter))
                    { error = "enchant_card 的 card_type 非法"; return false; }
                    break;
                case EventOps.GrantTech:
                    break; // tech_id 可空 = 随机
                case EventOps.LoseHp:
                case EventOps.HealHp:
                    if (MinValue < 0 || MaxValue < MinValue) { error = $"{Op} 的区间非法"; return false; }
                    break;
                case EventOps.GainGold:
                case EventOps.LoseGold:
                case EventOps.LoseGoldAll:
                    if (Value < 1) { error = $"{Op} 的 value 必须 ≥ 1"; return false; }
                    break;
                case EventOps.AddCard:
                    if (string.IsNullOrEmpty(CardId)) { error = "add_card 缺 card_id"; return false; }
                    break;
                case EventOps.AddRelic:
                    if (!string.IsNullOrEmpty(RarityMin) && !CardRarities.IsValid(RarityMin))
                    { error = "add_relic 的 rarity_min 非法"; return false; }
                    break;
                case EventOps.StartBattle:
                    if (Chance < 0 || Chance > 100) { error = "start_battle 的 chance 必须是 0..100"; return false; }
                    if (GoldReward < 0) { error = "start_battle 的 gold 不能为负"; return false; }
                    break;
            }
            return true;
        }
    }

    /// <summary>随机事件里的一个选项（数据驱动：收益 / 代价 / 抽卡 / 锻造 / 删牌全在 events.json）。</summary>
    public sealed class EventOptionDef
    {
        public string Id = "";
        public string LabelKey = "";
        public string ResultKey = "";

        // ---- 旧版平铺字段（BATON_15 五个事件仍在用，保持不变）----
        public int CostHp;
        public int CostGold;
        public int GainGold;
        public int HealHp;
        public int MaxHpGain;
        public string ScrollMode = "";
        public string ScrollId = "";
        public readonly List<string> ScrollPool = new List<string>();
        public string CardMode = "";
        public bool UpgradeCard;
        public bool RandomUpgradeCard;
        public bool RemoveCard;

        // ---- BATON_F：统一原子效果 ----
        public readonly List<EventOpDef> Ops = new List<EventOpDef>();

        /// <summary>需要玩家挑牌时，一次要挑几张（0 = 不需要挑）。</summary>
        public int PickCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Ops.Count; i++)
                {
                    EventOpDef op = Ops[i];
                    if (op.Op == EventOps.TransformCard) n += Math.Max(op.Value, 1);
                    else if (op.Op == EventOps.RemoveCard) n += Math.Max(op.Value, 1);
                    else if (op.Op == EventOps.EnchantCard && op.Mode != EnchantmentService.ModeRandomMatching) n += 1;
                }
                if (UpgradeCard) n += 1;
                if (RemoveCard) n += 1;
                return n;
            }
        }

        /// <summary>选牌器模式：forge（锻造预览）/ remove / transform / enchant。</summary>
        public string PickMode
        {
            get
            {
                for (int i = 0; i < Ops.Count; i++)
                {
                    if (Ops[i].Op == EventOps.EnchantCard && Ops[i].Mode != EnchantmentService.ModeRandomMatching)
                        return "enchant";
                }
                for (int i = 0; i < Ops.Count; i++)
                    if (Ops[i].Op == EventOps.TransformCard) return "transform";
                if (RemoveCard) return "remove";
                for (int i = 0; i < Ops.Count; i++)
                    if (Ops[i].Op == EventOps.RemoveCard) return "remove";
                return UpgradeCard ? "forge" : "";
            }
        }

        /// <summary>挑牌器要对哪些卡型开放（enchant / transform 的过滤；空 = 不限）。</summary>
        public string PickCardType
        {
            get
            {
                for (int i = 0; i < Ops.Count; i++)
                {
                    if ((Ops[i].Op == EventOps.EnchantCard || Ops[i].Op == EventOps.TransformCard) &&
                        !string.IsNullOrEmpty(Ops[i].CardTypeFilter))
                        return Ops[i].CardTypeFilter;
                }
                return "";
            }
        }

        public string PickEnchantId
        {
            get
            {
                for (int i = 0; i < Ops.Count; i++)
                    if (Ops[i].Op == EventOps.EnchantCard) return Ops[i].EnchantId;
                return "";
            }
        }

        public bool NeedsCardPick => PickCount > 0;

        /// <summary>
        /// BATON_06B：legacy 卡牌升级选项（upgrade_card / random_upgrade_card）。
        /// 字段保留用于旧数据 / 旧存档兼容解析，但不再进入正式选项列表（EventDef.Options）。
        /// </summary>
        public bool IsLegacyCardUpgrade => UpgradeCard || RandomUpgradeCard;
    }

    public sealed class EventDef
    {
        public string Id = "";
        public string TitleKey = "";
        public string DescKey = "";
        public string Art = "";
        /// <summary>正式生效的选项（BATON_06B 起不含 legacy 卡牌升级选项）。</summary>
        public readonly List<EventOptionDef> Options = new List<EventOptionDef>();
        /// <summary>BATON_06B：数据里仍带 legacy 升级标记、但已被移出正式流程的选项（仅作兼容与审计）。</summary>
        public readonly List<EventOptionDef> RetiredOptions = new List<EventOptionDef>();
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
                notes?.Add("events 为空");
                return catalog;
            }
            var rows = JVal.List(d, "events");
            if (rows == null)
            {
                notes?.Add("events 缺 events[]");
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
                    notes?.Add($"events：重复 id {def.Id}");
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
                        var ops = JVal.List(optRow, "ops");
                        if (ops != null)
                        {
                            foreach (object opRaw in ops)
                            {
                                EventOpDef op = EventOpDef.Parse(JVal.AsDict(opRaw));
                                if (op != null) opt.Ops.Add(op);
                            }
                        }
                        if (opt.IsLegacyCardUpgrade)
                            def.RetiredOptions.Add(opt);
                        else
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
            return Validate(scrolls, null, null, null);
        }

        /// <summary>
        /// 结构 + 跨表引用校验。带目录时逐条核对附魔 / 遗物 / 卡牌 / 科技 id 真的存在；
        /// 数据非法在 `--check` 就要红，不许运行时静默跳过。
        /// </summary>
        public List<string> Validate(ScrollCatalog scrolls, EnchantmentCatalog enchantments,
            RelicCatalog relics, PlanningConfig planning)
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
                foreach (EventOptionDef opt in def.RetiredOptions)
                {
                    string rtag = $"{def.Id}/{opt.Id}";
                    if (string.IsNullOrEmpty(opt.Id) || !seen.Add(opt.Id))
                        errors.Add($"events：{rtag} 的 option id 缺失或重复");
                    if (string.IsNullOrEmpty(opt.LabelKey) || string.IsNullOrEmpty(opt.ResultKey))
                        errors.Add($"events：{rtag}（legacy 升级项）缺 label_key / result_key");
                }
                foreach (EventOptionDef opt in def.Options)
                {
                    if (opt.IsLegacyCardUpgrade)
                    {
                        errors.Add($"events：{def.Id}/{opt.Id} 仍是卡牌升级选项（BATON_06B 起正式流程禁止 forge/upgrade）");
                        continue;
                    }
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

                    for (int i = 0; i < opt.Ops.Count; i++)
                    {
                        EventOpDef op = opt.Ops[i];
                        if (!op.IsValid(out string opError))
                        {
                            errors.Add($"events：{tag} 的 ops[{i}]：{opError}");
                            continue;
                        }
                        if (enchantments != null && op.Op == EventOps.EnchantCard &&
                            enchantments.Get(op.EnchantId) == null)
                            errors.Add($"events：{tag} 引用了不存在的附魔 {op.EnchantId}");
                        if (relics != null && op.Op == EventOps.AddRelic)
                        {
                            if (!string.IsNullOrEmpty(op.RelicId) && relics.Get(op.RelicId) == null)
                                errors.Add($"events：{tag} 引用了不存在的遗物 {op.RelicId}");
                            else if (string.IsNullOrEmpty(op.RelicId) && relics.All.Count == 0)
                                errors.Add($"events：{tag} 要随机遗物，但遗物表为空");
                        }
                        if (planning != null && (op.Op == EventOps.AddCurse || op.Op == EventOps.AddCard) &&
                            !planning.Cards.ContainsKey(op.CardId))
                            errors.Add($"events：{tag} 引用了不存在的卡牌 {op.CardId}");
                    }
                }
            }
            return errors;
        }
    }
}
