using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 《杀戮尖塔》式意图的**六种类型**（2026-11-28 第 5 棒冻结）。
    ///
    /// 只认这六个词，不许自造同义词（"技能/战术/召唤/施法"一律不认）：
    ///   · `attack`        —— 派兵进攻（本轮出兵清单 + 总人数）；
    ///   · `defend`        —— 获得格挡，抵消结算伤害（只加盾不出兵）；
    ///   · `buff`          —— 强化（本轮或下轮的攻击/护甲强化，**可以纯强化不出兵**）；
    ///   · `debuff`        —— 施加负面（向玩家部队挂负面状态，走统一状态总线）；
    ///   · `attack_buff`   —— 复合：既出兵又强化；
    ///   · `attack_defend` —— 复合：既出兵又格挡。
    ///
    /// 为什么用"能力位"而不是 `switch(type)` 遍地开花：表现层、结算、自检三处都要问
    /// "这条意图出兵吗 / 加盾吗 / 有强化吗"，只有这里回答一次。
    /// </summary>
    public static class IntentTypes
    {
        public const string Attack = "attack";
        public const string Defend = "defend";
        public const string Buff = "buff";
        public const string Debuff = "debuff";
        public const string AttackBuff = "attack_buff";
        public const string AttackDefend = "attack_defend";

        // ---- 2026-12-05 BATON_5：**定性图标枚举**（气泡里的 1~2 个小图标）----
        // 与六型不是同一套词：六型是"能力位"（defend / attack_defend），
        // 定性枚举是"玩家看到的四类"（attack / defense / buff / debuff）。
        // 一条意图可以同时有 attack + defense 两个定性图标。
        public const string CategoryAttack = "attack";
        public const string CategoryDefense = "defense";
        public const string CategoryBuff = "buff";
        public const string CategoryDebuff = "debuff";

        public static readonly string[] Categories =
        {
            CategoryAttack, CategoryDefense, CategoryBuff, CategoryDebuff,
        };

        /// <summary>状态载荷的目标：敌方部队（强化）/ 玩家部队（削弱）。</summary>
        public const string TargetEnemyArmy = "enemy_army";
        public const string TargetPlayerArmy = "player_army";

        public static bool IsValidCategory(string c)
        {
            for (int i = 0; i < Categories.Length; i++)
                if (string.Equals(Categories[i], c, StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>数据里的合法类型（顺序 = 文档/自检的展示顺序）。</summary>
        public static readonly string[] All =
        {
            Attack, Defend, Buff, Debuff, AttackBuff, AttackDefend,
        };

        public static bool IsValid(string type)
        {
            for (int i = 0; i < All.Length; i++)
                if (string.Equals(All[i], type, StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>这条意图会不会出兵（attack / attack_buff / attack_defend）。</summary>
        public static bool HasAttack(string type)
        {
            return type == Attack || type == AttackBuff || type == AttackDefend;
        }

        /// <summary>这条意图会不会给自己/友方加格挡（defend / attack_defend）。</summary>
        public static bool HasDefend(string type)
        {
            return type == Defend || type == AttackDefend;
        }

        /// <summary>这条意图会不会强化（buff / attack_buff）。</summary>
        public static bool HasBuff(string type)
        {
            return type == Buff || type == AttackBuff;
        }

        /// <summary>这条意图会不会施加负面（debuff）。</summary>
        public static bool HasDebuff(string type)
        {
            return type == Debuff;
        }

        /// <summary>纯强化/纯格挡/纯负面（一格兵都不出）。</summary>
        public static bool IsPureUtility(string type)
        {
            return !HasAttack(type);
        }

        /// <summary>
        /// 标题行模板的默认 key（`intent.type.*.text`）。
        /// 数据里的 `text_key` 可以覆盖它 —— 但**不许在代码里拼中文**。
        /// </summary>
        public static string DefaultTextKey(string type)
        {
            switch (type)
            {
                case Attack: return "intent.attack.text";
                case Defend: return "intent.defend.text";
                case Buff: return "intent.buff.text";
                case Debuff: return "intent.debuff.text";
                case AttackBuff: return "intent.attack_buff.text";
                case AttackDefend: return "intent.attack_defend.text";
                default: return "intent.attack.text";
            }
        }

        /// <summary>
        /// 意图图标旁那个数字的口径（表现层只读它，不自己猜）。
        /// 2026-11-28 第 6 棒：`defend` 的数字 = **战场上要立几座塔**（不再等于格挡点数）。
        /// </summary>
        public static string ValueOf(string type, int attackCount, int towerCount, int buffStacks, int debuffStacks)
        {
            switch (type)
            {
                case Attack: return attackCount.ToString();
                case Defend: return towerCount.ToString();
                case Buff: return "+" + buffStacks;
                case Debuff: return "×" + debuffStacks;
                case AttackBuff: return attackCount + "/+" + buffStacks;
                case AttackDefend: return attackCount + "/" + towerCount;
                default: return attackCount.ToString();
            }
        }
    }

    /// <summary>
    /// 意图图标的展示元数据（`enemies.json` 的 `intent_visuals`）。
    /// 表现层只按 `type` 查这张表 —— 不许在 GDScript 里 switch 类型选图标。
    /// </summary>
    public sealed class IntentStyle
    {
        public string Type = IntentTypes.Attack;
        public string IconPath = "";
        public string Color = "#D9B55C";
        public string LabelKey = "";
    }

    /// <summary>
    /// 一条**已确定**的本轮意图（快照，给 UI 与战斗用）。
    /// 六型的能力位由 <see cref="IntentTypes"/> 判定；这里只装数据。
    /// </summary>
    public sealed class EnemyIntentPlan
    {
        public string IntentId = "";
        /// <summary>
        /// 意图的专有名字 i18n key（「战吼」「铁壁誓言」…）。与 effects 完全解耦：
        /// 气泡短句讲氛围、详细行动讲数值，这一条只在悬停标题/日志里出现。
        /// </summary>
        public string IntentNameKey = "";
        public string Type = IntentTypes.Attack;
        public string TextKey = "";
        public string DescKey = "";
        public string IconPath = "";
        public string Color = "#D9B55C";

        // ---- 2026-12-05 BATON_5：结构化载荷 + 定性枚举 + 两套文案 key ----
        /// <summary>气泡里的定性图标（1~2 个）：attack/defense/buff/debuff。</summary>
        public readonly List<string> Categories = new List<string>();
        /// <summary>气泡短句 key（无数字）。</summary>
        public string BubbleTextKey = "";
        /// <summary>悬停详细行动 key（含 {变量}）。</summary>
        public string ActionDescKey = "";
        /// <summary>本轮出兵载荷（已按轮次成长算好人数）。</summary>
        public readonly List<EnemyIntentSpawn> SpawnUnits = new List<EnemyIntentSpawn>();
        /// <summary>本轮立塔载荷（塔 id + 座数 + 星级）。</summary>
        public readonly List<EnemyIntentSpawn> SpawnTowers = new List<EnemyIntentSpawn>();
        /// <summary>本轮状态载荷（状态 id + 层数 + 目标）。</summary>
        public readonly List<EnemyIntentStatus> ApplyStatuses = new List<EnemyIntentStatus>();
        /// <summary>本轮向玩家弃牌堆塞的状态牌（BATON_12 黏液）。</summary>
        public readonly List<EnemyIntentCardInject> InjectCards = new List<EnemyIntentCardInject>();

        /// <summary>本轮出兵清单（attack / attack_buff / attack_defend 非空）。</summary>
        public readonly List<WaveSquad> Squads = new List<WaveSquad>();
        /// <summary>出兵总人数（= Squads 的 count 合计）。</summary>
        public int AttackCount;
        /// <summary>
        /// 本轮获得的格挡点数。**2026-11-28 第 6 棒起恒为 0**：
        /// 格挡不再是敌人本体血条上的隐形数字，而是战场上的**塔实体**（见 <see cref="TowerCount"/>）。
        /// 字段保留只为兼容旧快照，界面**不许**再画它。
        /// </summary>
        public int Block;
        /// <summary>格挡给谁：self / ally_lowest（旧口径，保留兼容）。</summary>
        public string BlockTarget = "self";
        /// <summary>本轮要在战场立起几座防御塔（defend / attack_defend 专用；0 = 不立）。</summary>
        public int TowerCount;
        /// <summary>立哪种塔（`units.json` 的 `is_tower=true` 单位）。</summary>
        public string TowerUnit = "";
        /// <summary>强化状态 id（status_effects.json）+ 层数 + 生效范围。</summary>
        public string BuffStatus = "";
        public int BuffStacks;
        /// <summary>this_round / next_round。</summary>
        public string BuffScope = "this_round";
        /// <summary>施加给玩家的负面状态 id + 层数。</summary>
        public string DebuffStatus = "";
        public int DebuffStacks;

        /// <summary>图标旁的数字文本（`6` / `5` / `+2` / `×2` / `6/+1`）。</summary>
        public string Value = "";
        /// <summary>标题行模板的占位参数（n / units / block / status / stacks / scope）。</summary>
        public readonly Dictionary<string, object> Params = new Dictionary<string, object>(StringComparer.Ordinal);
        /// <summary>非本地化摘要（日志 / 自检 / 推演报告用，不画在界面上）。</summary>
        public string Summary = "";
    }
}
