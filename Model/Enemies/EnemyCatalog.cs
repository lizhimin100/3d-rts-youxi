using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 敌人本体专属被动（`enemies.json › passives[]`，BATON_12 唯一词表）。
    ///   · plunder    —— 带掠夺的单位每击杀 1 名非塔单位，下回合额外刷 1 名豺狼人掠夺者；
    ///   · rage       —— 玩家规划期每打出 1 张 strategy 牌，持有者 +1 力量并挂下回合 -1 力量；
    ///   · black_iron —— 黑铁铸甲（状态）+ 每回合自动多立 1 座黑铁之塔。
    /// </summary>
    public static class EnemyPassives
    {
        public const string Plunder = "plunder";
        public const string Rage = "rage";
        public const string BlackIron = "black_iron";
        // ---- BATON_06PD 第一章 10 个被动（与旧 3 个并存；旧敌人数据继续兼容）----
        public const string Alert = "alert";
        public const string FeedOnWar = "feed_on_war";
        public const string WarDrum = "war_drum";
        public const string Robbery = "robbery";
        public const string Reckless = "reckless";
        public const string RegularArmy = "regular_army";
        public const string SlimeSplit = "slime_split";
        public const string SlimeCard = "slime_card";
        public const string SummonMinions = "summon_minions";
        public const string Bloodlust = "bloodlust";

        public static readonly string[] All =
        {
            Plunder, Rage, BlackIron,
            Alert, FeedOnWar, WarDrum, Robbery, Reckless,
            RegularArmy, SlimeSplit, SlimeCard, SummonMinions, Bloodlust,
        };

        public static bool IsValid(string v)
        {
            for (int i = 0; i < All.Length; i++)
                if (string.Equals(All[i], v, StringComparison.Ordinal)) return true;
            return false;
        }
    }

    /// <summary>
    /// 意图剧本的一步（BATON_12）：本回合可以从 `any_of` 里按权重挑一条。
    /// 单元素 = 固定招式；多元素 = 带约束的随机（冷却仍由意图自身的 cooldown_rounds 兜底）。
    /// </summary>
    public sealed class EnemyScriptStep
    {
        public readonly List<string> AnyOf = new List<string>();
    }

    /// <summary>
    /// 敌人意图剧本（`enemies.json › script`）：前 N 回合固定起手，之后按 cycle 循环。
    ///
    /// 为什么需要它：制作人给的 5 场遭遇战是**写死的节奏**（首回合必出某招、之后按 4 招循环），
    /// 纯权重抽取无法保证"首回合必出 / 每 4 回合重复一次战吼"。剧本只负责"这一回合该出哪几条"，
    /// 具体权重/冷却仍在意图池里，两者不打架。
    /// </summary>
    public sealed class EnemyIntentScript
    {
        /// <summary>第 1~N 回合的固定起手（顺序 = 回合序）。</summary>
        public readonly List<string> Opening = new List<string>();
        /// <summary>起手之后的循环步（空 = 起手打完就回落到权重池）。</summary>
        public readonly List<EnemyScriptStep> Cycle = new List<EnemyScriptStep>();

        public bool Present => Opening.Count > 0 || Cycle.Count > 0;

        /// <summary>第 roundIndex（0 基）回合的候选意图 id；空 = 不在剧本覆盖范围。</summary>
        public List<string> CandidatesAt(int roundIndex)
        {
            var list = new List<string>();
            if (roundIndex < 0) return list;
            if (roundIndex < Opening.Count)
            {
                if (!string.IsNullOrEmpty(Opening[roundIndex])) list.Add(Opening[roundIndex]);
                return list;
            }
            if (Cycle.Count == 0) return list;
            EnemyScriptStep step = Cycle[(roundIndex - Opening.Count) % Cycle.Count];
            for (int i = 0; i < step.AnyOf.Count; i++)
                if (!string.IsNullOrEmpty(step.AnyOf[i])) list.Add(step.AnyOf[i]);
            return list;
        }
    }

    /// <summary>
    /// 一名敌人本体的**数据定义**（`enemies.json` 的一行）。运行时血/盾在 <see cref="EnemyBodyState"/>。
    ///
    /// 2026-12-05 BATON_5 起口径：
    ///   · 每名敌人拥有**自己的意图池**（`intent_pool`），不再把所有人的意图混成一张全局表；
    ///   · 每条意图 = 结构化行动载荷（出兵 / 立塔 / 挂状态）+ 定性图标枚举 + 两套文案 key；
    ///   · 想做新 Boss = 加一行 JSON；想做新招式 = 往它的池子里加一条 —— 代码一行不改。
    /// </summary>
    public sealed class EnemyBodyDef
    {
        public string Id = "";
        /// <summary>名字的 i18n key（`enemy.xxx.name`）；界面用 I18n.t 取，不读中文字面量。</summary>
        public string I18nName = "";
        /// <summary>悬停说明的 i18n key（这名敌人是谁）。</summary>
        public string DescKey = "";
        /// <summary>失败气泡台词 key（BATON_14：头像裂开瞬间替换意图气泡，停留后弹战利品）。</summary>
        public string DefeatBubbleKey = "";
        public string Faction = "";
        /// <summary>圆形头像 SVG（Content/ui/icons/enemy_*.svg）。</summary>
        public string Portrait = "";
        public int MaxHp = 20;
        /// <summary>
        /// 本场最大血量的**随机闭区间**（BATON_9）。`hp_min == hp_max` 即固定血量 Boss；
        /// 旧数据只写 `max_hp` 时两者都回退成它（兼容旧存档/旧关卡覆盖）。
        /// 真值：<see cref="EnemyCatalog.Spawn"/> 用可复现种子在 [HpMin, HpMax] 里取。
        /// </summary>
        public int HpMin = 20;
        public int HpMax = 20;
        public int StartBlock;
        /// <summary>格挡上限（旧口径保留：defend 已物理化成塔）。</summary>
        public int BlockCap = 99;
        /// <summary>威胁度（推演 AI / 集火顺序用；越大越优先）。</summary>
        public int Threat = 1;
        /// <summary>这名敌人**专属**的意图池（轮换抽取）。</summary>
        public readonly List<EnemyIntentDef> IntentPool = new List<EnemyIntentDef>();
        /// <summary>专属被动（旧：掠夺 / 愤怒 / 黑铁；BATON_06PD：第一章 10 个被动）。</summary>
        public readonly List<string> Passives = new List<string>();
        /// <summary>BATON_06PD：Boss 半血二阶段框架（占位，不锁血；0 = 无）。</summary>
        public double Phase2HpRatio;
        /// <summary>意图剧本（首回合必出 + 后续循环）；空 = 纯权重抽取。</summary>
        public EnemyIntentScript Script = new EnemyIntentScript();

        public bool HasPassive(string id)
        {
            for (int i = 0; i < Passives.Count; i++)
                if (string.Equals(Passives[i], id, StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>旧代码读 `Intents`：同一个池子的只读视图，避免两处维护。</summary>
        public IReadOnlyList<EnemyIntentDef> Intents => IntentPool;

        public EnemyIntentDef Intent(string id)
        {
            for (int i = 0; i < IntentPool.Count; i++)
                if (string.Equals(IntentPool[i].Id, id, StringComparison.Ordinal)) return IntentPool[i];
            return null;
        }
    }

    /// <summary>一条结构化出兵/立塔载荷：兵种 id + 数量 + 星级（唯一数值真源）。</summary>
    public sealed class EnemyIntentSpawn
    {
        public string UnitId = "";
        public int Count = 1;
        public int Star = 1;
    }

    /// <summary>
    /// 一条结构化状态载荷：`status_effects.json` 的 id + 层数 + 目标。
    /// 目标只认 `enemy_army`（强化自己人）/ `player_army`（削弱玩家）。
    /// </summary>
    public sealed class EnemyIntentStatus
    {
        public string StatusId = "";
        public int Stacks = 1;
        public string Target = IntentTypes.TargetEnemyArmy;
        /// <summary>this_round / next_round（只对强化有意义；负面恒为立即生效）。</summary>
        public string Scope = "this_round";
    }

    /// <summary>一条"向玩家弃牌堆塞牌"载荷（BATON_12 黏液）。</summary>
    public sealed class EnemyIntentCardInject
    {
        public string CardId = "";
        public int Count = 1;
    }

    /// <summary>
    /// 一条意图的**数据定义**（轮换池里的一张牌）。
    /// 机制由载荷决定（出兵 / 立塔 / 挂状态），`categories` 只负责"给玩家看的定性图标"。
    /// </summary>
    public sealed class EnemyIntentDef
    {
        public string Id = "";
        /// <summary>
        /// 意图的**专有名字** i18n key（如「战吼」「铁壁誓言」，BATON_9）。
        /// 与底层 effects 完全解耦：不同敌人复用同一套载荷，也能各自起名。
        /// </summary>
        public string IntentNameKey = "";
        /// <summary>
        /// 旧口径的六型标签（attack/defend/buff/debuff/attack_buff/attack_defend）。
        /// **由载荷自动推导**，只用于推演统计与战斗开场跳字；界面定性一律读 <see cref="Categories"/>。
        /// </summary>
        public string Type = IntentTypes.Attack;
        /// <summary>定性图标枚举（1~2 个）：attack / defense / buff / debuff。</summary>
        public readonly List<string> Categories = new List<string>();
        /// <summary>攻击载荷：明确拆成 兵种 id + 数量 + 星级。</summary>
        public readonly List<EnemyIntentSpawn> SpawnUnits = new List<EnemyIntentSpawn>();
        /// <summary>防御载荷：明确拆成 防御塔 id + 数量 + 星级。</summary>
        public readonly List<EnemyIntentSpawn> SpawnTowers = new List<EnemyIntentSpawn>();
        /// <summary>状态载荷：状态 id + 层数 + 目标。</summary>
        public readonly List<EnemyIntentStatus> ApplyStatuses = new List<EnemyIntentStatus>();
        /// <summary>塞牌载荷（BATON_12）：向玩家弃牌堆塞状态牌（黏液）。</summary>
        public readonly List<EnemyIntentCardInject> InjectCards = new List<EnemyIntentCardInject>();
        /// <summary>气泡里的定性短句 key（纯氛围，**严禁数字/兵种名**）。</summary>
        public string BubbleTextKey = "";
        /// <summary>悬停详细行动 key（支持 {unit_name}/{count}/{tower_name}/{tower_count}）。</summary>
        public string ActionDescKey = "";
        /// <summary>旧字段名（旧浮窗的"风味说明"）：与 action_desc_key 同一份文案。</summary>
        public string DescKey => ActionDescKey;
        /// <summary>抽取权重（&lt;= 0 = 永不抽到）。</summary>
        public double Weight = 1.0;
        /// <summary>标题行模板 key（旧口径；空 = 按类型取默认）。</summary>
        public string TextKey = "";
        /// <summary>最早能在第几轮出现（0 = 开场就能抽）。</summary>
        public int MinRound;
        /// <summary>连着用过之后至少隔几轮才能再抽（1 = 不隔）。</summary>
        public int CooldownRounds = 1;
        /// <summary>整场只来一次（大招）。</summary>
        public bool OncePerBattle;
        /// <summary>整场上限（0 = 不限）。</summary>
        public int MaxUses;
        /// <summary>这条意图的出兵人数跨轮成长（人/轮）。&lt; 0 = 用全局 `scaling`。</summary>
        public double CountBonusPerRound = -1.0;

        public int TotalUnits
        {
            get
            {
                int n = 0;
                for (int i = 0; i < SpawnUnits.Count; i++) n += Math.Max(SpawnUnits[i].Count, 1);
                return n;
            }
        }

        public int TowerCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < SpawnTowers.Count; i++) n += Math.Max(SpawnTowers[i].Count, 1);
                return n;
            }
        }

        /// <summary>第一条立塔载荷的塔 id（战斗层按组立塔，UI 说明也读它）。</summary>
        public string FirstTowerUnit =>
            SpawnTowers.Count > 0 ? SpawnTowers[0].UnitId : "";

        /// <summary>由载荷推导六型（不读 JSON 里的 type，避免"配了攻击却没兵"的假数据）。</summary>
        public string ResolveType()
        {
            bool atk = SpawnUnits.Count > 0;
            bool def = SpawnTowers.Count > 0;
            bool buf = false;
            bool deb = InjectCards.Count > 0;
            for (int i = 0; i < ApplyStatuses.Count; i++)
            {
                if (ApplyStatuses[i].Target == IntentTypes.TargetPlayerArmy) deb = true;
                else buf = true;
            }
            if (atk && def) return IntentTypes.AttackDefend;
            if (atk && buf) return IntentTypes.AttackBuff;
            if (atk) return IntentTypes.Attack;
            if (def) return IntentTypes.Defend;
            if (buf) return IntentTypes.Buff;
            if (deb) return IntentTypes.Debuff;
            return IntentTypes.Attack;
        }
    }

    /// <summary>定性意图图标的展示元数据（`enemies.json` 的 `category_visuals`）。</summary>
    public sealed class IntentCategoryStyle
    {
        public string Category = IntentTypes.CategoryAttack;
        public string IconPath = "";
        public string Color = "#D9B55C";
        public string LabelKey = "";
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
        private readonly Dictionary<string, IntentCategoryStyle> _categories =
            new Dictionary<string, IntentCategoryStyle>(StringComparer.Ordinal);

        public IReadOnlyList<EnemyBodyDef> All => _ordered;
        public int Count => _ordered.Count;

        /// <summary>敌方规模的跨轮成长（`enemies.json` 的 `scaling.per_round_count_bonus`）。</summary>
        public double CountBonusPerRound;
        // ---- BATON_06PD 第一章被动的可调参数（`enemies.json › passive_params`，缺省 = 规格基线）----
        public double AlertDamageMult = 0.5;
        public int FeedOnWarBonusPerKill = 1;
        public string FeedOnWarUnitId = "bandit_plunderer";
        public int WarDrumAttackBonus = 2;
        public int RobberyGoldCap = 10;
        public int RecklessCpPenalty = 1;
        public int RecklessStarBonus = 1;
        public int RecklessStarCap = 3;
        public int RegularArmyTwoStarRound = 3;
        public int RegularArmyThreeStarRound = 5;
        public int SlimeCardCount = 2;
        public int SummonMaxCores = 5;
        public int SummonEveryRounds = 2;
        public int SummonStartRound = 2;
        public int SummonCount = 1;
        public string SummonMinionId = "bandit_robber";
        public int BloodlustStrengthPerStrategy = 2;
        /// <summary>单条出兵清单的人数上限（防止成长后把战场塞爆）。</summary>
        public int SquadCountCap = 24;

        public EnemyBodyDef Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return _byId.TryGetValue(id, out EnemyBodyDef d) ? d : null;
        }

        /// <summary>意图图标/颜色（旧六型；未配置时给暗金兜底，绝不返回 null）。</summary>
        public IntentStyle StyleOf(string type)
        {
            if (!string.IsNullOrEmpty(type) && _styles.TryGetValue(type, out IntentStyle s)) return s;
            return new IntentStyle { Type = type ?? "", IconPath = "", Color = "#D9B55C" };
        }

        /// <summary>定性图标（attack / defense / buff / debuff）；未配置给暗金兜底。</summary>
        public IntentCategoryStyle CategoryStyleOf(string category)
        {
            if (!string.IsNullOrEmpty(category) && _categories.TryGetValue(category, out IntentCategoryStyle s)) return s;
            return new IntentCategoryStyle { Category = category ?? "", IconPath = "", Color = "#D9B55C" };
        }

        public IReadOnlyDictionary<string, IntentCategoryStyle> CategoryStyles => _categories;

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
            var categories = JVal.Dict(doc, "category_visuals");
            if (categories != null)
            {
                foreach (var kv in categories)
                {
                    var cd = JVal.AsDict(kv.Value);
                    if (cd == null) continue;
                    cat._categories[kv.Key] = new IntentCategoryStyle
                    {
                        Category = kv.Key,
                        IconPath = JVal.Str(cd, "icon", ""),
                        Color = JVal.Str(cd, "color", "#D9B55C"),
                        LabelKey = JVal.Str(cd, "label_key", ""),
                    };
                }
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
            var pp = JVal.Dict(doc, "passive_params");
            if (pp != null)
            {
                cat.AlertDamageMult = Math.Clamp(JVal.Double(pp, "alert_damage_mult", cat.AlertDamageMult), 0.0, 1.0);
                cat.FeedOnWarBonusPerKill = Math.Max(JVal.Int(pp, "feed_on_war_bonus_per_kill", cat.FeedOnWarBonusPerKill), 0);
                cat.FeedOnWarUnitId = JVal.Str(pp, "feed_on_war_unit", cat.FeedOnWarUnitId);
                cat.WarDrumAttackBonus = Math.Max(JVal.Int(pp, "war_drum_attack_bonus", cat.WarDrumAttackBonus), 0);
                cat.RobberyGoldCap = Math.Max(JVal.Int(pp, "robbery_gold_cap", cat.RobberyGoldCap), 0);
                cat.RecklessCpPenalty = Math.Max(JVal.Int(pp, "reckless_cp_penalty", cat.RecklessCpPenalty), 0);
                cat.RecklessStarBonus = Math.Max(JVal.Int(pp, "reckless_star_bonus", cat.RecklessStarBonus), 0);
                cat.RecklessStarCap = Math.Clamp(JVal.Int(pp, "reckless_star_cap", cat.RecklessStarCap), 1, 3);
                cat.RegularArmyTwoStarRound = Math.Max(JVal.Int(pp, "regular_army_round_2star", cat.RegularArmyTwoStarRound), 1);
                cat.RegularArmyThreeStarRound = Math.Max(JVal.Int(pp, "regular_army_round_3star", cat.RegularArmyThreeStarRound), cat.RegularArmyTwoStarRound);
                cat.SlimeCardCount = Math.Max(JVal.Int(pp, "slime_card_count", cat.SlimeCardCount), 0);
                cat.SummonMaxCores = Math.Max(JVal.Int(pp, "summon_max_cores", cat.SummonMaxCores), 1);
                cat.SummonEveryRounds = Math.Max(JVal.Int(pp, "summon_every_rounds", cat.SummonEveryRounds), 1);
                cat.SummonStartRound = Math.Max(JVal.Int(pp, "summon_start_round", cat.SummonStartRound), 1);
                cat.SummonCount = Math.Max(JVal.Int(pp, "summon_count", cat.SummonCount), 1);
                cat.SummonMinionId = JVal.Str(pp, "summon_minion_id", cat.SummonMinionId);
                cat.BloodlustStrengthPerStrategy = Math.Max(JVal.Int(pp, "bloodlust_strength_per_strategy", cat.BloodlustStrengthPerStrategy), 0);
            }
            foreach (object o in rows)
            {
                var d = JVal.AsDict(o);
                if (d == null) continue;
                var def = new EnemyBodyDef
                {
                    Id = JVal.Str(d, "id", ""),
                    // 2026-12-05 BATON_5 口径：name_key / icon_path；旧键 i18n_name / portrait 仍可读，
                    // 方便旧存档与别的分支平滑迁移（数据里只保留新键一份，不做双写）。
                    I18nName = JVal.Str(d, "name_key", JVal.Str(d, "i18n_name", "")),
                    DescKey = JVal.Str(d, "desc_key", ""),
                    DefeatBubbleKey = JVal.Str(d, "defeat_bubble_key", ""),
                    Faction = JVal.Str(d, "faction", ""),
                    Portrait = JVal.Str(d, "icon_path", JVal.Str(d, "portrait", "")),
                    MaxHp = Math.Max(JVal.Int(d, "max_hp", 20), 1),
                    StartBlock = Math.Max(JVal.Int(d, "start_block", 0), 0),
                    BlockCap = Math.Max(JVal.Int(d, "block_cap", 99), 0),
                    Threat = Math.Max(JVal.Int(d, "threat", 1), 1),
                };
                // BATON_9：血量区间。只写 max_hp 的旧数据 → min == max（固定血量）。
                def.HpMin = Math.Max(JVal.Int(d, "hp_min", def.MaxHp), 1);
                def.HpMax = Math.Max(JVal.Int(d, "hp_max", def.MaxHp), 1);
                if (def.HpMax < def.HpMin)
                {
                    int swap = def.HpMin;
                    def.HpMin = def.HpMax;
                    def.HpMax = swap;
                    notes?.Add($"敌人 {def.Id} 的 hp_min > hp_max（已自动对调）");
                }
                def.MaxHp = def.HpMax;
                var intents = JVal.List(d, "intent_pool");
                if (intents != null)
                {
                    foreach (object io in intents)
                    {
                        var idict = JVal.AsDict(io);
                        if (idict == null) continue;
                        def.IntentPool.Add(ParseIntent(idict));
                    }
                }
                var passives = JVal.StringArray(d, "passives");
                if (passives != null) def.Passives.AddRange(passives);
                var phase2 = JVal.Dict(d, "phase2");
                if (phase2 != null)
                {
                    def.Phase2HpRatio = Math.Clamp(JVal.Double(phase2, "hp_ratio", 0.0), 0.0, 1.0);
                }
                def.Script = ParseScript(JVal.Dict(d, "script"));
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

        private static EnemyIntentScript ParseScript(IDictionary<string, object> d)
        {
            var script = new EnemyIntentScript();
            if (d == null) return script;
            var opening = JVal.StringArray(d, "opening");
            if (opening != null) script.Opening.AddRange(opening);
            var cycle = JVal.List(d, "cycle");
            if (cycle != null)
            {
                foreach (object o in cycle)
                {
                    var step = new EnemyScriptStep();
                    var list = JVal.AsList(o);
                    if (list != null)
                    {
                        // 数组 = 本回合的候选集（按权重挑一条）
                        foreach (object io in list)
                        {
                            string s = io as string ?? "";
                            if (!string.IsNullOrEmpty(s)) step.AnyOf.Add(s);
                        }
                    }
                    else
                    {
                        // 裸字符串 = 固定招式
                        string s = o as string ?? "";
                        if (!string.IsNullOrEmpty(s)) step.AnyOf.Add(s);
                    }
                    script.Cycle.Add(step);
                }
            }
            return script;
        }

        private static EnemyIntentDef ParseIntent(IDictionary<string, object> d)
        {
            var it = new EnemyIntentDef
            {
                Id = JVal.Str(d, "intent_id", JVal.Str(d, "id", "")),
                IntentNameKey = JVal.Str(d, "intent_name_key", ""),
                BubbleTextKey = JVal.Str(d, "bubble_text_key", ""),
                ActionDescKey = JVal.Str(d, "action_desc_key", ""),
                Weight = JVal.Double(d, "weight", 1.0),
                TextKey = JVal.Str(d, "text_key", ""),
                MinRound = Math.Max(JVal.Int(d, "min_round", 0), 0),
                CooldownRounds = Math.Max(JVal.Int(d, "cooldown_rounds", 1), 1),
                OncePerBattle = JVal.Bool(d, "once_per_battle", false),
                MaxUses = Math.Max(JVal.Int(d, "max_uses", 0), 0),
                CountBonusPerRound = JVal.Double(d, "count_bonus_per_round", -1.0),
            };
            var cats = JVal.List(d, "categories");
            if (cats != null)
            {
                foreach (object c in cats)
                {
                    string s = c as string ?? "";
                    if (!string.IsNullOrEmpty(s) && !it.Categories.Contains(s)) it.Categories.Add(s);
                }
            }
            ParseSpawns(JVal.List(d, "spawn_units"), it.SpawnUnits, "unit_id");
            ParseSpawns(JVal.List(d, "spawn_towers"), it.SpawnTowers, "unit_id");
            var statuses = JVal.List(d, "apply_statuses");
            if (statuses != null)
            {
                foreach (object so in statuses)
                {
                    var sd = JVal.AsDict(so);
                    if (sd == null) continue;
                    it.ApplyStatuses.Add(new EnemyIntentStatus
                    {
                        StatusId = JVal.Str(sd, "status_id", ""),
                        Stacks = Math.Max(JVal.Int(sd, "stacks", 1), 1),
                        Target = JVal.Str(sd, "target", IntentTypes.TargetEnemyArmy),
                        Scope = JVal.Str(sd, "scope", "this_round"),
                    });
                }
            }
            var injects = JVal.List(d, "add_cards_to_discard");
            if (injects != null)
            {
                foreach (object io in injects)
                {
                    var id = JVal.AsDict(io);
                    if (id == null) continue;
                    it.InjectCards.Add(new EnemyIntentCardInject
                    {
                        CardId = JVal.Str(id, "card_id", ""),
                        Count = Math.Max(JVal.Int(id, "count", 1), 1),
                    });
                }
            }
            // 六型必须在**全部载荷解析完之后**推导（黏液只有塞牌载荷，先算会退化成 attack）。
            it.Type = it.ResolveType();
            return it;
        }

        private static void ParseSpawns(IReadOnlyList<object> rows, List<EnemyIntentSpawn> into, string idKey)
        {
            if (rows == null) return;
            foreach (object ro in rows)
            {
                var rd = JVal.AsDict(ro);
                if (rd == null) continue;
                into.Add(new EnemyIntentSpawn
                {
                    UnitId = JVal.Str(rd, idKey, JVal.Str(rd, "unit", "")),
                    Count = Math.Max(JVal.Int(rd, "count", 1), 1),
                    Star = Math.Clamp(JVal.Int(rd, "star", 1), 1, 3),
                });
            }
        }

        /// <summary>
        /// 数据自检（--check 调用真实代码）：结构化载荷 / 定性枚举 / 两套文案 key / 单位存在且属于敌阵营。
        /// 任何一条不成立都返回错误文本。
        /// </summary>
        public List<string> Validate(UnitCatalog units, StatusCatalog statuses)
        {
            var errors = new List<string>();
            if (_ordered.Count == 0) errors.Add("enemies 一条都没配");
            if (_styles.Count == 0) errors.Add("enemies 缺 intent_visuals");
            if (_categories.Count == 0) errors.Add("enemies 缺 category_visuals（气泡定性图标无处取）");
            for (int i = 0; i < IntentTypes.Categories.Length; i++)
            {
                string c = IntentTypes.Categories[i];
                if (!_categories.ContainsKey(c))
                    errors.Add($"category_visuals 缺 {c}（气泡定性图标四类必须齐）");
                else if (string.IsNullOrEmpty(_categories[c].IconPath))
                    errors.Add($"category_visuals.{c} 缺 icon");
                else if (!_categories[c].IconPath.StartsWith("res://", StringComparison.Ordinal))
                    errors.Add($"category_visuals.{c}.icon 必须是 res:// 路径");
                else if (string.IsNullOrEmpty(_categories[c].LabelKey))
                    errors.Add($"category_visuals.{c} 缺 label_key");
            }
            for (int i = 0; i < IntentTypes.All.Length; i++)
            {
                string t = IntentTypes.All[i];
                if (!_styles.ContainsKey(t))
                    errors.Add($"intent_visuals 缺类型 {t}（六型必须齐）");
            }

            var seenIntent = new HashSet<string>(StringComparer.Ordinal);
            foreach (EnemyBodyDef def in _ordered)
            {
                if (string.IsNullOrWhiteSpace(def.Id)) errors.Add("敌人本体缺 id");
                if (string.IsNullOrWhiteSpace(def.I18nName))
                    errors.Add($"敌人 {def.Id} 缺 name_key（界面文案只走 ui.csv）");
                if (string.IsNullOrWhiteSpace(def.DescKey))
                    errors.Add($"敌人 {def.Id} 缺 desc_key");
                if (string.IsNullOrWhiteSpace(def.DefeatBubbleKey))
                    errors.Add($"敌人 {def.Id} 缺 defeat_bubble_key（BATON_14 裂开瞬间的失败台词）");
                if (string.IsNullOrWhiteSpace(def.Portrait))
                    errors.Add($"敌人 {def.Id} 缺 icon_path（圆形头像 SVG）");
                else if (!def.Portrait.StartsWith("res://", StringComparison.Ordinal))
                    errors.Add($"敌人 {def.Id} 的 icon_path 必须是 res:// 路径");
                if (def.MaxHp <= 0) errors.Add($"敌人 {def.Id} 的血量必须 > 0");
                if (def.HpMin > def.HpMax)
                    errors.Add($"敌人 {def.Id} 的 hp_min={def.HpMin} > hp_max={def.HpMax}");
                if (def.HpMin < 1)
                    errors.Add($"敌人 {def.Id} 的 hp_min 必须 ≥ 1");
                if (def.StartBlock > def.BlockCap)
                    errors.Add($"敌人 {def.Id} 的 start_block={def.StartBlock} 超过 block_cap={def.BlockCap}");
                if (units != null && !string.IsNullOrEmpty(def.Faction) && units.GetFaction(def.Faction) == null)
                    errors.Add($"敌人 {def.Id} 的 faction={def.Faction} 未定义");
                if (def.IntentPool.Count == 0)
                {
                    errors.Add($"敌人 {def.Id} 的意图池是空的（永远不出兵）");
                    continue;
                }
                double attackWeight = 0.0;
                foreach (EnemyIntentDef it in def.IntentPool)
                {
                    string tag = $"{def.Id}.{it.Id}";
                    if (string.IsNullOrWhiteSpace(it.Id)) errors.Add($"敌人 {def.Id} 有意图缺 intent_id");
                    else if (!seenIntent.Add(tag)) errors.Add($"意图 id 重复：{tag}");
                    if (string.IsNullOrWhiteSpace(it.IntentNameKey))
                        errors.Add($"{tag} 缺 intent_name_key（每条意图都要有专有名字）");
                    if (it.Weight <= 0.0)
                        errors.Add($"{tag} 的 weight 必须 > 0（想停用就删掉或设 enabled）");
                    if (string.IsNullOrWhiteSpace(it.BubbleTextKey))
                        errors.Add($"{tag} 缺 bubble_text_key（气泡短句只走 ui.csv）");
                    if (string.IsNullOrWhiteSpace(it.ActionDescKey))
                        errors.Add($"{tag} 缺 action_desc_key（悬停详细行动只走 ui.csv）");
                    if (it.Categories.Count == 0)
                        errors.Add($"{tag} 的 categories 不能为空（玩家要看到定性图标）");
                    else if (it.Categories.Count > 2)
                        errors.Add($"{tag} 的 categories 最多 2 个（气泡只放 1~2 个小图标）");
                    foreach (string c in it.Categories)
                    {
                        if (!IntentTypes.IsValidCategory(c))
                            errors.Add($"{tag} 的 categories 出现非法枚举 {c}（" +
                                       string.Join("/", IntentTypes.Categories) + "）");
                    }
                    // 定性枚举必须和结构化载荷一致 —— 不许"画着攻击却一格兵都不出"。
                    bool expectAttack = it.SpawnUnits.Count > 0;
                    bool expectDefense = it.SpawnTowers.Count > 0;
                    bool expectBuff = false;
                    bool expectDebuff = it.InjectCards.Count > 0;
                    for (int s = 0; s < it.ApplyStatuses.Count; s++)
                    {
                        if (it.ApplyStatuses[s].Target == IntentTypes.TargetPlayerArmy) expectDebuff = true;
                        else expectBuff = true;
                    }
                    CheckCategory(it, tag, IntentTypes.CategoryAttack, expectAttack, errors);
                    CheckCategory(it, tag, IntentTypes.CategoryDefense, expectDefense, errors);
                    CheckCategory(it, tag, IntentTypes.CategoryBuff, expectBuff, errors);
                    CheckCategory(it, tag, IntentTypes.CategoryDebuff, expectDebuff, errors);

                    if (it.SpawnUnits.Count == 0 && it.SpawnTowers.Count == 0 &&
                        it.ApplyStatuses.Count == 0 && it.InjectCards.Count == 0)
                        errors.Add($"{tag} 什么载荷都没有（不出兵 / 不立塔 / 不挂状态 / 不塞牌）");
                    if (IntentTypes.HasAttack(it.Type))
                        attackWeight += it.Weight;

                    foreach (EnemyIntentSpawn sq in it.SpawnUnits)
                    {
                        UnitDef u = units != null ? units.Get(sq.UnitId) : null;
                        if (u == null)
                        {
                            errors.Add($"{tag} 引用了未定义单位 {sq.UnitId}");
                            continue;
                        }
                        if (!u.Enabled) errors.Add($"{tag} 引用了已禁用单位 {sq.UnitId}");
                        if (!string.IsNullOrEmpty(def.Faction) && u.Faction != def.Faction)
                            errors.Add($"{tag} 的 {sq.UnitId} 不属于敌人阵营 {def.Faction}");
                        if (sq.Count < 1 || sq.Count > 24)
                            errors.Add($"{tag} 的 {sq.UnitId} count={sq.Count} 越界（1..24 名单兵）");
                        if (sq.Star < 1 || sq.Star > 3)
                            errors.Add($"{tag} 的 {sq.UnitId} star={sq.Star} 越界（1..3）");
                    }
                    foreach (EnemyIntentSpawn tw in it.SpawnTowers)
                    {
                        UnitDef u = units != null ? units.Get(tw.UnitId) : null;
                        if (u == null)
                        {
                            errors.Add($"{tag} 的 spawn_towers 引用了未定义塔 {tw.UnitId}");
                            continue;
                        }
                        if (!u.IsTower) errors.Add($"{tag} 的 {tw.UnitId} 没有 is_tower=true");
                        if (u.Static != true) errors.Add($"{tag} 的 {tw.UnitId} 必须 static=true");
                        if (tw.Count < 1 || tw.Count > 6)
                            errors.Add($"{tag} 的 {tw.UnitId} count={tw.Count} 越界（1..6 座）");
                    }
                    foreach (EnemyIntentStatus st in it.ApplyStatuses)
                    {
                        if (string.IsNullOrEmpty(st.StatusId))
                        {
                            errors.Add($"{tag} 有状态载荷缺 status_id");
                            continue;
                        }
                        if (statuses != null && !statuses.IsValidId(st.StatusId))
                        {
                            errors.Add($"{tag} 的 status_id={st.StatusId} 未在 status_effects.json 注册");
                            continue;
                        }
                        bool isDebuff = statuses != null && statuses.Get(st.StatusId) != null &&
                                        statuses.Get(st.StatusId).IsDebuff;
                        bool toPlayer = st.Target == IntentTypes.TargetPlayerArmy;
                        if (!toPlayer && st.Target != IntentTypes.TargetEnemyArmy)
                            errors.Add($"{tag} 的 status.target='{st.Target}' 非法（" +
                                       $"{IntentTypes.TargetEnemyArmy}/{IntentTypes.TargetPlayerArmy}）");
                        if (toPlayer && !isDebuff)
                            errors.Add($"{tag} 的 {st.StatusId} 不是负面状态（is_debuff=false），不能施加给玩家");
                        if (!toPlayer && isDebuff)
                            errors.Add($"{tag} 的 {st.StatusId} 是负面状态，不能强化敌方部队");
                        if (toPlayer && st.Scope != "this_round")
                            errors.Add($"{tag} 的负面状态 scope 只能是 this_round");
                        if (!toPlayer && st.Scope != "this_round" && st.Scope != "next_round")
                            errors.Add($"{tag} 的 status.scope='{st.Scope}' 非法（this_round/next_round）");
                    }
                }
                if (attackWeight <= 0.0)
                    errors.Add($"敌人 {def.Id} 的意图池里没有任何攻击载荷（永远不出兵，玩家赢不了）");

                // BATON_12：专属被动 + 意图剧本自洽。
                var seenPassive = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < def.Passives.Count; i++)
                {
                    string p = def.Passives[i];
                    if (!EnemyPassives.IsValid(p))
                        errors.Add($"敌人 {def.Id} 的 passives[{i}]='{p}' 非法（{string.Join("/", EnemyPassives.All)}）");
                    else if (!seenPassive.Add(p))
                        errors.Add($"敌人 {def.Id} 的被动 {p} 重复");
                }
                if (def.Script.Present)
                {
                    for (int i = 0; i < def.Script.Opening.Count; i++)
                    {
                        if (def.Intent(def.Script.Opening[i]) == null)
                            errors.Add($"敌人 {def.Id} 的 script.opening[{i}]={def.Script.Opening[i]} 不在意图池里");
                    }
                    for (int i = 0; i < def.Script.Cycle.Count; i++)
                    {
                        EnemyScriptStep step = def.Script.Cycle[i];
                        if (step.AnyOf.Count == 0)
                            errors.Add($"敌人 {def.Id} 的 script.cycle[{i}] 是空的");
                        for (int k = 0; k < step.AnyOf.Count; k++)
                        {
                            if (def.Intent(step.AnyOf[k]) == null)
                                errors.Add($"敌人 {def.Id} 的 script.cycle[{i}] 引用了池外意图 {step.AnyOf[k]}");
                        }
                    }
                }
            }
            return errors;
        }

        private static void CheckCategory(EnemyIntentDef it, string tag, string category,
            bool present, List<string> errors)
        {
            bool listed = it.Categories.Contains(category);
            if (present && !listed)
                errors.Add($"{tag} 有{category}载荷却没有 {category} 定性图标");
            if (!present && listed)
                errors.Add($"{tag} 标了 {category} 定性图标但没有对应载荷");
        }

        /// <summary>
        /// 按 id 组一名运行时本体（找不到定义返回 null）。
        /// BATON_9：不传 <paramref name="maxHpOverride"/> 时，用可复现种子在
        /// `[hp_min, hp_max]` 闭区间取本场最大血量（同一场战役 seed → 同一血量）。
        /// </summary>
        public EnemyBodyState Spawn(string id, int maxHpOverride, Rng rng = null)
        {
            EnemyBodyDef def = Get(id);
            if (def == null) return null;
            int max;
            if (maxHpOverride > 0) max = maxHpOverride;
            else if (rng != null) max = rng.RangeInt(def.HpMin, def.HpMax);
            else max = def.HpMax;
            max = Math.Max(max, 1);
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
