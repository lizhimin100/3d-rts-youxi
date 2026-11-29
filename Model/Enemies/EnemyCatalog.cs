using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 一名敌人本体的**数据定义**（`enemies.json` 的一行）。运行时血/盾在 <see cref="EnemyBodyState"/>。
    ///
    /// 纪律：这张表里没有任何"某个敌人专属"的字段。想做新 Boss = 加一行 JSON；
    /// 想做新招式 = 往它的 `intents` 里加一条 —— 代码一行不改。
    /// </summary>
    public sealed class EnemyBodyDef
    {
        public string Id = "";
        /// <summary>名字的 i18n key（`enemy.xxx.name`）；界面用 I18n.t 取，不读中文字面量。</summary>
        public string I18nName = "";
        /// <summary>悬停说明的 i18n key（这名敌人是谁）。</summary>
        public string DescKey = "";
        public string Faction = "";
        /// <summary>圆形头像 SVG（Content/ui/icons/enemy_*.svg）。</summary>
        public string Portrait = "";
        public int MaxHp = 20;
        public int StartBlock;
        /// <summary>格挡上限（防御意图不能把盾叠到天上）。</summary>
        public int BlockCap = 99;
        /// <summary>威胁度（推演 AI / 集火顺序用；越大越优先）。</summary>
        public int Threat = 1;
        public readonly List<EnemyIntentDef> Intents = new List<EnemyIntentDef>();

        public EnemyIntentDef Intent(string id)
        {
            for (int i = 0; i < Intents.Count; i++)
                if (string.Equals(Intents[i].Id, id, StringComparison.Ordinal)) return Intents[i];
            return null;
        }
    }

    /// <summary>一条意图的**数据定义**（轮换池里的一张牌）。</summary>
    public sealed class EnemyIntentDef
    {
        public string Id = "";
        /// <summary>六型之一（见 <see cref="IntentTypes"/>）。</summary>
        public string Type = IntentTypes.Attack;
        /// <summary>抽取权重（&lt;= 0 = 永不抽到，用来做"临时停用"）。</summary>
        public double Weight = 1.0;
        public readonly List<WaveSquad> Squads = new List<WaveSquad>();
        /// <summary>
        /// **已废弃但保留**（2026-11-28 第 6 棒）：`defend` 不再往敌人本体上写一个隐形数字，
        /// 而是改成在战场上**真的立起 N 座防御塔**（见 <see cref="TowerCount"/>）。
        /// 这个字段现在只用来给旧数据做兼容校验 —— 任何意图把它配成 &gt; 0 都会被 Validate 拒掉。
        /// </summary>
        public int Block;
        public string BlockTarget = "self";
        /// <summary>
        /// `defend` / `attack_defend` 在战场上部署的**防御塔数量**（0 = 不立塔）。
        /// 塔是物理实体：有血有甲、会远程还击、会被打掉；它是"格挡"的可视化本体，
        /// 而不是敌人血条上的一串隐形数字。
        /// </summary>
        public int TowerCount;
        /// <summary>立哪种塔（`units.json` 的 id；必须 `is_tower=true`）。</summary>
        public string TowerUnit = "enemy_defense_tower";
        /// <summary>塔的星级（1..3；影响血量倍率）。</summary>
        public int TowerStar = 1;
        public string BuffStatus = "";
        public int BuffStacks = 1;
        /// <summary>this_round / next_round。</summary>
        public string BuffScope = "this_round";
        public string DebuffStatus = "";
        public int DebuffStacks = 1;
        /// <summary>标题行模板 key（空 = 按类型取默认）。</summary>
        public string TextKey = "";
        /// <summary>悬停详细说明 key（必填：界面上不许出现硬编码中文）。</summary>
        public string DescKey = "";
        /// <summary>最早能在第几轮出现（0 = 开场就能抽）。</summary>
        public int MinRound;
        /// <summary>连着用过之后至少隔几轮才能再抽（1 = 不隔）。</summary>
        public int CooldownRounds = 1;
        /// <summary>整场只来一次（大招）。</summary>
        public bool OncePerBattle;
        /// <summary>整场上限（0 = 不限）。</summary>
        public int MaxUses;
        /// <summary>
        /// 这条意图的出兵人数跨轮成长（人/轮）。&lt; 0 = 用 enemies.json 的全局 `scaling` 值。
        /// 为什么按意图分开配：精英（萨满）不能和杂兵同速膨胀，否则第 4 轮满场法师直接劝退。
        /// </summary>
        public double CountBonusPerRound = -1.0;

        public int TotalUnits
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Squads.Count; i++) n += Math.Max(Squads[i].Count, 1);
                return n;
            }
        }
    }

    /// <summary>
    /// 敌人本体注册表（`Content/data/enemies.json` 的唯一解析口）。
    /// </summary>
    public sealed class EnemyCatalog
    {
        public static readonly EnemyCatalog Empty = new EnemyCatalog();

        private readonly List<EnemyBodyDef> _ordered = new List<EnemyBodyDef>();
        private readonly Dictionary<string, EnemyBodyDef> _byId =
            new Dictionary<string, EnemyBodyDef>(StringComparer.Ordinal);
        private readonly Dictionary<string, IntentStyle> _styles =
            new Dictionary<string, IntentStyle>(StringComparer.Ordinal);

        public IReadOnlyList<EnemyBodyDef> All => _ordered;
        public int Count => _ordered.Count;

        /// <summary>
        /// 敌方规模的跨轮成长（`enemies.json` 的 `scaling.per_round_count_bonus`）：
        /// 每条出兵清单的人数 = 基础 + round(该值 × 轮次)。0 = 不成长。
        /// 为什么放数据：短局只有 3 CP，玩家兵力涨得慢；敌方波次必须按轮次爬坡，
        /// 否则第 4 轮起就是"12 打 8"的送分局。代码里不写 if(round &gt; 2)。
        /// </summary>
        public double CountBonusPerRound;
        /// <summary>单条出兵清单的人数上限（防止成长后把战场塞爆）。</summary>
        public int SquadCountCap = 24;

        public EnemyBodyDef Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return _byId.TryGetValue(id, out EnemyBodyDef d) ? d : null;
        }

        /// <summary>意图图标/颜色（未配置时给一个暗金兜底，绝不返回 null）。</summary>
        public IntentStyle StyleOf(string type)
        {
            if (!string.IsNullOrEmpty(type) && _styles.TryGetValue(type, out IntentStyle s)) return s;
            return new IntentStyle { Type = type ?? "", IconPath = "", Color = "#D9B55C" };
        }

        public static EnemyCatalog FromDict(IDictionary<string, object> doc, List<string> notes)
        {
            var cat = new EnemyCatalog();
            if (doc == null)
            {
                notes?.Add("enemies 配置为空");
                return cat;
            }
            var visuals = JVal.Dict(doc, "intent_visuals");
            if (visuals != null)
            {
                foreach (var kv in visuals)
                {
                    var vd = JVal.AsDict(kv.Value);
                    if (vd == null) continue;
                    cat._styles[kv.Key] = new IntentStyle
                    {
                        Type = kv.Key,
                        IconPath = JVal.Str(vd, "icon", ""),
                        Color = JVal.Str(vd, "color", "#D9B55C"),
                        LabelKey = JVal.Str(vd, "label_key", ""),
                    };
                }
            }
            else
            {
                notes?.Add("enemies 缺 intent_visuals（意图图标会空）");
            }

            var rows = JVal.List(doc, "enemies");
            if (rows == null)
            {
                notes?.Add("enemies 缺 enemies 数组");
                return cat;
            }
            var scaling = JVal.Dict(doc, "scaling");
            if (scaling != null)
            {
                cat.CountBonusPerRound = Math.Max(JVal.Double(scaling, "per_round_count_bonus", 0.0), 0.0);
                cat.SquadCountCap = Math.Clamp(JVal.Int(scaling, "squad_count_cap", 24), 1, 24);
            }
            foreach (object o in rows)
            {
                var d = JVal.AsDict(o);
                if (d == null) continue;
                var def = new EnemyBodyDef
                {
                    Id = JVal.Str(d, "id", ""),
                    I18nName = JVal.Str(d, "i18n_name", ""),
                    DescKey = JVal.Str(d, "desc_key", ""),
                    Faction = JVal.Str(d, "faction", ""),
                    Portrait = JVal.Str(d, "portrait", ""),
                    MaxHp = Math.Max(JVal.Int(d, "max_hp", 20), 1),
                    StartBlock = Math.Max(JVal.Int(d, "start_block", 0), 0),
                    BlockCap = Math.Max(JVal.Int(d, "block_cap", 99), 0),
                    Threat = Math.Max(JVal.Int(d, "threat", 1), 1),
                };
                var intents = JVal.List(d, "intents");
                if (intents != null)
                {
                    foreach (object io in intents)
                    {
                        var idict = JVal.AsDict(io);
                        if (idict == null) continue;
                        def.Intents.Add(ParseIntent(idict));
                    }
                }
                if (string.IsNullOrEmpty(def.Id)) continue;
                if (cat._byId.ContainsKey(def.Id))
                {
                    notes?.Add($"敌人本体 id 重复：{def.Id}（后一条覆盖前一条）");
                    cat._ordered.Remove(cat._byId[def.Id]);
                }
                cat._byId[def.Id] = def;
                cat._ordered.Add(def);
            }
            return cat;
        }

        private static EnemyIntentDef ParseIntent(IDictionary<string, object> d)
        {
            var it = new EnemyIntentDef
            {
                Id = JVal.Str(d, "id", ""),
                Type = JVal.Str(d, "type", IntentTypes.Attack),
                Weight = JVal.Double(d, "weight", 1.0),
                Block = Math.Max(JVal.Int(d, "block", 0), 0),
                BlockTarget = JVal.Str(d, "block_target", "self"),
                TowerCount = Math.Max(JVal.Int(d, "towers", 0), 0),
                TowerUnit = JVal.Str(d, "tower_unit", "enemy_defense_tower"),
                TowerStar = Math.Clamp(JVal.Int(d, "tower_star", 1), 1, 3),
                TextKey = JVal.Str(d, "text_key", ""),
                DescKey = JVal.Str(d, "desc_key", ""),
                MinRound = Math.Max(JVal.Int(d, "min_round", 0), 0),
                CooldownRounds = Math.Max(JVal.Int(d, "cooldown_rounds", 1), 1),
                OncePerBattle = JVal.Bool(d, "once_per_battle", false),
                MaxUses = Math.Max(JVal.Int(d, "max_uses", 0), 0),
                CountBonusPerRound = JVal.Double(d, "count_bonus_per_round", -1.0),
            };
            var squads = JVal.List(d, "squads");
            if (squads != null)
            {
                foreach (object so in squads)
                {
                    var sd = JVal.AsDict(so);
                    if (sd == null) continue;
                    it.Squads.Add(new WaveSquad
                    {
                        Unit = JVal.Str(sd, "unit", ""),
                        Count = Math.Max(JVal.Int(sd, "count", 1), 1),
                        Star = Math.Clamp(JVal.Int(sd, "star", 1), 1, 3),
                    });
                }
            }
            var buff = JVal.Dict(d, "buff");
            if (buff != null)
            {
                it.BuffStatus = JVal.Str(buff, "status", "");
                it.BuffStacks = Math.Max(JVal.Int(buff, "stacks", 1), 1);
                it.BuffScope = JVal.Str(buff, "scope", "this_round");
            }
            var debuff = JVal.Dict(d, "debuff");
            if (debuff != null)
            {
                it.DebuffStatus = JVal.Str(debuff, "status", "");
                it.DebuffStacks = Math.Max(JVal.Int(debuff, "stacks", 1), 1);
            }
            return it;
        }

        /// <summary>
        /// 数据自检（--check 调用真实代码）：单位存在且属于敌人阵营、状态已注册、
        /// 六型齐全、文案 key 齐、颜色语法对。任何一条不成立都返回错误文本。
        /// </summary>
        public List<string> Validate(UnitCatalog units, StatusCatalog statuses)
        {
            var errors = new List<string>();
            if (_ordered.Count == 0) errors.Add("enemies 一条都没配");
            if (_styles.Count == 0) errors.Add("enemies 缺 intent_visuals");
            for (int i = 0; i < IntentTypes.All.Length; i++)
            {
                string t = IntentTypes.All[i];
                if (!_styles.ContainsKey(t))
                    errors.Add($"intent_visuals 缺类型 {t}（六型必须齐）");
                else if (string.IsNullOrEmpty(_styles[t].IconPath))
                    errors.Add($"intent_visuals.{t} 缺 icon");
                else if (!_styles[t].IconPath.StartsWith("res://", StringComparison.Ordinal))
                    errors.Add($"intent_visuals.{t}.icon 必须是 res:// 路径");
            }

            var seenIntent = new HashSet<string>(StringComparer.Ordinal);
            foreach (EnemyBodyDef def in _ordered)
            {
                if (string.IsNullOrWhiteSpace(def.Id)) errors.Add("敌人本体缺 id");
                if (string.IsNullOrWhiteSpace(def.I18nName))
                    errors.Add($"敌人 {def.Id} 缺 i18n_name（界面文案只走 ui.csv）");
                if (string.IsNullOrWhiteSpace(def.DescKey))
                    errors.Add($"敌人 {def.Id} 缺 desc_key");
                if (string.IsNullOrWhiteSpace(def.Portrait))
                    errors.Add($"敌人 {def.Id} 缺 portrait（圆形头像 SVG）");
                else if (!def.Portrait.StartsWith("res://", StringComparison.Ordinal))
                    errors.Add($"敌人 {def.Id} 的 portrait 必须是 res:// 路径");
                if (def.MaxHp <= 0) errors.Add($"敌人 {def.Id} 的 max_hp 必须 > 0");
                if (def.BlockCap < 0) errors.Add($"敌人 {def.Id} 的 block_cap 必须 >= 0");
                if (def.StartBlock > def.BlockCap)
                    errors.Add($"敌人 {def.Id} 的 start_block={def.StartBlock} 超过 block_cap={def.BlockCap}");
                if (units != null && !string.IsNullOrEmpty(def.Faction) && units.GetFaction(def.Faction) == null)
                    errors.Add($"敌人 {def.Id} 的 faction={def.Faction} 未定义");
                if (def.Intents.Count == 0)
                {
                    errors.Add($"敌人 {def.Id} 一条意图都没有（永远不出兵）");
                    continue;
                }
                double attackWeight = 0.0;
                foreach (EnemyIntentDef it in def.Intents)
                {
                    string tag = $"{def.Id}.{it.Id}";
                    if (string.IsNullOrWhiteSpace(it.Id)) errors.Add($"敌人 {def.Id} 有意图缺 id");
                    else if (!seenIntent.Add(tag)) errors.Add($"意图 id 重复：{tag}");
                    if (!IntentTypes.IsValid(it.Type))
                        errors.Add($"{tag} 的 type='{it.Type}' 非法（" +
                                   string.Join("/", IntentTypes.All) + "）");
                    if (it.Weight <= 0.0)
                        errors.Add($"{tag} 的 weight 必须 > 0（想停用就删掉或设 enabled）");
                    if (string.IsNullOrWhiteSpace(it.DescKey))
                        errors.Add($"{tag} 缺 desc_key（悬停说明只走 ui.csv）");
                    if (it.Block < 0) errors.Add($"{tag} 的 block 不能为负");
                    if (it.BlockTarget != "self" && it.BlockTarget != "ally_lowest")
                        errors.Add($"{tag} 的 block_target='{it.BlockTarget}' 非法（self/ally_lowest）");
                    // 2026-11-28 第 6 棒：defend 的物理形态 = 战场防御塔，**不再**给本体加隐形数字。
                    if (it.Block > 0)
                        errors.Add($"{tag} 配了 block={it.Block}（已废弃）：defend 改为在战场立塔，" +
                                   "请改用 towers + tower_unit");
                    if (IntentTypes.HasDefend(it.Type))
                    {
                        if (it.TowerCount <= 0)
                            errors.Add($"{tag} 是 {it.Type} 但 towers<=0（防御意图必须在战场立塔）");
                        else
                        {
                            UnitDef tower = units != null ? units.Get(it.TowerUnit) : null;
                            if (tower == null)
                                errors.Add($"{tag} 的 tower_unit={it.TowerUnit} 未定义");
                            else if (!tower.IsTower)
                                errors.Add($"{tag} 的 tower_unit={it.TowerUnit} 没有 is_tower=true");
                            else if (tower.Static != true)
                                errors.Add($"{tag} 的 tower_unit={it.TowerUnit} 必须 static=true");
                        }
                    }
                    else if (it.TowerCount > 0)
                    {
                        errors.Add($"{tag} 是 {it.Type}（不防御）却配了 towers（只有 defend/attack_defend 能立塔）");
                    }
                    if (IntentTypes.HasBuff(it.Type))
                    {
                        if (string.IsNullOrEmpty(it.BuffStatus))
                            errors.Add($"{tag} 是 {it.Type} 但没配 buff.status");
                        else if (statuses != null && !statuses.IsValidId(it.BuffStatus))
                            errors.Add($"{tag} 的 buff.status={it.BuffStatus} 未在 status_effects.json 注册");
                        if (it.BuffScope != "this_round" && it.BuffScope != "next_round")
                            errors.Add($"{tag} 的 buff.scope='{it.BuffScope}' 非法（this_round/next_round）");
                    }
                    if (!IntentTypes.HasBuff(it.Type) && !string.IsNullOrEmpty(it.BuffStatus))
                        errors.Add($"{tag} 是 {it.Type} 却配了 buff（只有 buff/attack_buff 能强化）");
                    if (IntentTypes.HasDebuff(it.Type))
                    {
                        if (string.IsNullOrEmpty(it.DebuffStatus))
                            errors.Add($"{tag} 是 debuff 但没配 debuff.status");
                        else if (statuses != null && !statuses.IsValidId(it.DebuffStatus))
                            errors.Add($"{tag} 的 debuff.status={it.DebuffStatus} 未在 status_effects.json 注册");
                        else if (statuses != null && !statuses.Get(it.DebuffStatus).IsDebuff)
                            errors.Add($"{tag} 的 debuff.status={it.DebuffStatus} 不是负面状态（is_debuff=false）");
                    }
                    if (!IntentTypes.HasDebuff(it.Type) && !string.IsNullOrEmpty(it.DebuffStatus))
                        errors.Add($"{tag} 是 {it.Type} 却配了 debuff");
                    if (IntentTypes.HasAttack(it.Type))
                    {
                        if (it.Squads.Count == 0) errors.Add($"{tag} 是 {it.Type} 但没有 squads（出兵意图必须给清单）");
                        attackWeight += it.Weight;
                    }
                    else if (it.Squads.Count > 0)
                    {
                        errors.Add($"{tag} 是 {it.Type}（不出兵）却配了 squads");
                    }
                    foreach (WaveSquad sq in it.Squads)
                    {
                        UnitDef u = units != null ? units.Get(sq.Unit) : null;
                        if (u == null)
                        {
                            errors.Add($"{tag} 引用了未定义单位 {sq.Unit}");
                            continue;
                        }
                        if (!u.Enabled) errors.Add($"{tag} 引用了已禁用单位 {sq.Unit}");
                        if (!string.IsNullOrEmpty(def.Faction) && u.Faction != def.Faction)
                            errors.Add($"{tag} 的 {sq.Unit} 不属于敌人阵营 {def.Faction}");
                        if (sq.Count < 1 || sq.Count > 24)
                            errors.Add($"{tag} 的 {sq.Unit} count={sq.Count} 越界（1..24 名单兵）");
                    }
                }
                if (attackWeight <= 0.0)
                    errors.Add($"敌人 {def.Id} 的意图池里没有任何 attack（永远不出兵，玩家赢不了）");
            }
            return errors;
        }

        /// <summary>按 id 组一名运行时本体（找不到定义返回 null）。</summary>
        public EnemyBodyState Spawn(string id, int maxHpOverride)
        {
            EnemyBodyDef def = Get(id);
            if (def == null) return null;
            int max = maxHpOverride > 0 ? maxHpOverride : def.MaxHp;
            return new EnemyBodyState
            {
                Def = def,
                MaxHp = max,
                Hp = max,
                Block = Math.Min(def.StartBlock, Math.Max(def.BlockCap, 0)),
            };
        }
    }
}
