using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>单兵指令（原子单位：一名单兵只能有一个指令）。</summary>
    public enum UnitOrder
    {
        None = 0,
        Move = 1,
        AttackMove = 2,
        Hold = 3,
        Attack = 4,
        Stop = 5,
    }

    public static class UnitOrders
    {
        public const string None = "none";
        public const string Move = "move";
        public const string AttackMove = "attack_move";
        public const string Hold = "hold";
        public const string Attack = "attack";
        public const string Stop = "stop";

        public static UnitOrder Parse(string name)
        {
            switch ((name ?? "").Trim().ToLowerInvariant())
            {
                case Move: return UnitOrder.Move;
                case AttackMove: return UnitOrder.AttackMove;
                case Hold: return UnitOrder.Hold;
                case Attack: return UnitOrder.Attack;
                case Stop: return UnitOrder.Stop;
                default: return UnitOrder.None;
            }
        }

        public static string Name(UnitOrder order)
        {
            switch (order)
            {
                case UnitOrder.Move: return Move;
                case UnitOrder.AttackMove: return AttackMove;
                case UnitOrder.Hold: return Hold;
                case UnitOrder.Attack: return Attack;
                case UnitOrder.Stop: return Stop;
                default: return None;
            }
        }
    }

    /// <summary>
    /// 单兵战斗状态（**表现层唯一动画驱动**，2026-11-25 Phase 3 冻结）。
    ///
    /// 口径：
    ///   · `march` —— 正在推进（有路径/追目标，且本 tick 真的挪了位置）；
    ///   · `fight` —— 射程内有活目标（R+4 进 / R+12 出，带滞回）；
    ///   · `hold`  —— 站着不动且没在打（驻守/等下一波）；
    ///   · `dead`  —— 已阵亡，本 tick 起不再参与任何结算。
    ///
    /// 为什么不给表现层留 `Engaged`：那是个布尔，进场/出场各抖一次就让动画闪一帧；
    /// `State + StateAge` 让表现层自己决定"稳定超过 0.15 秒才换动作"。
    /// </summary>
    public static class UnitStates
    {
        public const string March = "march";
        public const string Fight = "fight";
        public const string Hold = "hold";
        public const string Dead = "dead";
    }

    /// <summary>
    /// 战斗三段状态机（2026-11-27 冻结，**唯一时间轴**）：
    ///
    ///   `FormationCountdown`（战前布阵）——
    ///      第 0 帧把敌我**全部**参战单位一次性放到确定性方阵坐标（近战前排 / 远程后排、
    ///      中轴向外对称、超宽折行），然后**彻底冻结**移动/索敌/攻击，只播待机；
    ///   `CombatActive`（正式死斗）——
    ///      倒计时归零的同一帧全军解冻，同步冲锋/齐射；60 秒上限，45 秒狂暴；
    ///   `CombatSettlement`（结算）——
    ///      由 <see cref="RoundResolver"/> 按幸存 pop_weight 扣基地血。
    ///
    /// 为什么要显式状态而不是"spawn 完就开始跑"：老口径下敌人按波次时间陆续进场，
    /// 玩家看到的是"一波一波冲 + 阵型散乱"。冻结 + 一次性布阵把这两件事一起解决。
    /// </summary>
    public static class BattlePhases
    {
        public const string FormationCountdown = "formation_countdown";
        public const string CombatActive = "combat_active";
        public const string CombatSettlement = "combat_settlement";

        public static bool IsValid(string p)
        {
            return p == FormationCountdown || p == CombatActive || p == CombatSettlement;
        }
    }

    /// <summary>
    /// 一场战斗的结局词表（跨语言契约：`BattleView.Outcome` / `RoundResult` / HUD 横幅共用）。
    /// `Draw` = **僵持平局**（BATON_E 2026-12-11）：60 秒到点、双方都还有活着的单位或塔，
    /// 0 光点、0 本体血、0 结算伤害，回规划继续下一轮。
    /// </summary>
    public static class BattleOutcomes
    {
        public const string None = "";
        public const string Win = "win";
        public const string Lose = "lose";
        public const string Draw = "draw";
    }

    /// <summary>
    /// 一名独立单兵的快照（世界坐标，米）。
    /// </summary>
    /// <summary>
    /// 情报卡上的一条**控制/皮相状态**（BATON_E）：和本体 Buff/Debuff 分开两段画（中间一道金线）。
    /// 只带展示元数据，不带规则；规则在 <see cref="ControlState"/>。
    /// </summary>
    public sealed class UnitCcView
    {
        /// <summary>展示 key（皮相优先：skin_id；否则控制类型 stun/slow…）。</summary>
        public string Key = "";
        /// <summary>控制类型（stun/slow/root/suppression…）—— 界面据此分「硬控/软控」配色。</summary>
        public string CcType = "";
        /// <summary>图标 key（空 = 用类型默认图标）。</summary>
        public string IconKey = "";
        /// <summary>剩余秒数（悬停提示显示）。</summary>
        public double Remaining;
        /// <summary>是不是皮相状态（`true` = 包装过的减速，例如「雷霆一击」）。</summary>
        public bool IsSkin;
        /// <summary>减速倍率读数（非减速 = 1.0）。</summary>
        public double Factor = 1.0;
    }

    public sealed class UnitView
    {
        public int Id;
        public int Side;
        public string UnitId = "";
        public string DisplayName = "";
        public int Star;
        public double X;
        public double Z;
        public double Heading;
        public double Hp;
        public double MaxHp;
        public bool Alive = true;
        /// <summary>none / move / attack_move / hold / attack / stop。</summary>
        public string Order = UnitOrders.None;
        /// <summary>当前锁定的敌方单兵 id（-1 = 没有）。</summary>
        public int TargetUnit = -1;
        public double Radius;
        public double MoveSpeed;
        public int Kills;
        public double DamageDealt;
        public int SpawnTile;
        public string SourceBuilding = "";
        /// <summary>march / fight / hold / dead（见 <see cref="UnitStates"/>）。</summary>
        public string State = UnitStates.Hold;
        /// <summary>当前状态已持续的秒数（表现层用它做换动作防抖）。</summary>
        public double StateAge;
        /// <summary>本 tick 是否真的位移了（<see cref="BattleSim"/> 按 1 cm 阈值判定）。</summary>
        public bool Moving;
        /// <summary>出生到现在的模型时间（秒）。表现层用它排序落地动画。</summary>
        public double Age;
        /// <summary>
        /// 固守 / 进攻分类（CAMP_REFORGE_07 唯一口径：基础人口 = 0 → 固守，>0 → 进攻）。
        /// 由 Model 的 <see cref="UnitCategories.IsGuard"/> 计算后写入快照，表现层与探针不得再按 is_tower / ID 猜。
        /// </summary>
        public bool IsGuard;
        /// <summary>阵型层名（guard / melee / ranged / siege，来自 <see cref="FormationPlan.TierOf"/>）。</summary>
        public string Tier = UnitTiers.Melee;
        /// <summary>
        /// 这名单兵是不是**防御塔实体**（`units.json` 的 `is_tower`）。
        /// 表现层用它画"塔"的专属血条/命中特效、并在光点池里排除它；
        /// 规则层用它保证"塔不算人口、不进分伤、不参与格挡数字"。
        /// </summary>
        public bool IsTower;
        /// <summary>
        /// 这座塔是哪名敌人本体召来的（只有敌方塔非空）。**只用于 HUD 说明与复盘**，
        /// 不参与任何伤害计算：塔的血量与本体血量完全独立。
        /// </summary>
        public string TowerOwner = "";
        /// <summary>身位半径（米）—— 血条/落点圈按它算。</summary>
        public double BodyRadius = 0.45;
        /// <summary>攻击间隔（秒）—— 表现层按这个节拍重播攻击动作/弹道。</summary>
        public double AttackCooldown = 1.0;
        public double AttackRemaining;
        public int AttackSequence;
        public string ActiveVfx = "";
        public bool Charging;
        /// <summary>当前攻击力（低数值体系：基础 × 星级 × 倍率 + 状态加减）。信息面板只显示这个。</summary>
        public double AttackValue;
        /// <summary>当前护甲（基础 × 倍率 + 光环 + 状态加减）。</summary>
        public double ArmorValue;
        /// <summary>
        /// BATON_D：**没有状态加成**时的攻击力（星级/单位倍率已计入，状态与红剑不计）。
        /// 情报卡用它做"加成绿 / 削减红"的比较基准；规则结算不读它。
        /// </summary>
        public double BaseAttackValue;
        /// <summary>BATON_D：没有状态加成时的护甲（给情报卡上色用）。</summary>
        public double BaseArmorValue;
        /// <summary>BATON_D：没有状态加成时的攻击间隔（秒；给攻速读数上色用）。</summary>
        public double BaseAttackCooldown = 1.0;
        /// <summary>当前射程（**米**，供信息面板映射档位；严禁直接显示三位数原值）。</summary>
        public double AttackRange;
        /// <summary>近战 / 远程（信息面板显示"近战/远程"）。</summary>
        public bool Projectile;
        /// <summary>攻击类型名（普通/穿刺/魔法/攻城）—— 数据里的内容名，直接显示。</summary>
        public string AttackTypeName = "";
        /// <summary>护甲类型名（无甲/轻甲/中甲/重甲）。</summary>
        public string ArmorTypeName = "";
        /// <summary>
        /// 当前激活状态（只读）—— 数据驱动（status_effects.json）+ 外部挂载的合并结果。
        /// 表现层只按 `StatusId` 查展示元数据，**不许在这里判断规则**。
        /// </summary>
        public List<ActiveStatus> Statuses = new List<ActiveStatus>();
        /// <summary>调试用：`id×n,id×n`（空 = "-"）。</summary>
        public string StatusText = "-";
        /// <summary>
        /// 单位天赋（血条正下方「天赋栏」的唯一数据源）。当前阶段默认空表 → 整栏隐藏。
        /// 与 <see cref="Statuses"/> 是两张表：天赋长期、状态临时。
        /// </summary>
        public List<ActiveTalent> Talents = new List<ActiveTalent>();
        /// <summary>调试用：`id×n,id×n`（空 = "-"）。</summary>
        public string TalentText = "-";

        // ---- BATON_E（2026-12-11）：控制矩阵与全免疫 ----
        /// <summary>
        /// 单位专属的控制/皮相状态（情报卡第二段：本体状态之后，中间一道金线）。
        /// 顺序 = 施加顺序；皮相状态**同来源刷新只留 1 个图标**（由 ControlState 保证）。
        /// </summary>
        public List<UnitCcView> ControlStatuses = new List<UnitCcView>();
        /// <summary>禁魔领域（全免疫）：情报卡**整段隐藏**本体状态，不画灰色图标。</summary>
        public bool StatusImmune;
        /// <summary>控制态读数（调试/截图断言用）。</summary>
        public string ControlText = "-";
        /// <summary>当前移动倍率（≤ 0 = 定身）。</summary>
        public double MoveSpeedMult = 1.0;
        /// <summary>当前攻击倍率（≤ 0 = 缴械）。</summary>
        public double AttackSpeedMult = 1.0;
    }

    /// <summary>单个兵种在本次战斗里的统计（一名单兵 = 一个实体，不再有 Models/Squads 两级）。</summary>
    public sealed class UnitStat
    {
        public string UnitId = "";
        public int Units;
        public int Kills;
        public int Losses;
        public double Damage;
        /// <summary>该兵种所有单兵的存活秒数之和（算 DPS 的分母）。</summary>
        public double AliveSeconds;

        public double DpsPerUnit => AliveSeconds > 1e-6 ? Damage / AliveSeconds : 0.0;
    }

    /// <summary>一场战斗的统计（复盘 / 100 局聚合的唯一读数口）。</summary>
    public sealed class BattleStats
    {
        public double PlayerDamage;
        public double EnemyDamage;
        public int PlayerKills;
        public int EnemyKills;
        public int PlayerUnitsLost;
        public int EnemyUnitsLost;
        public int PlayerUnitsSpawned;
        public int EnemyUnitsSpawned;
        /// <summary>单侧最大同时在场实体数（2026-12-02：--simulate 报告"最大并发单位数"）。</summary>
        public int MaxConcurrentPlayer;
        public int MaxConcurrentEnemy;
        public int StuckEvents;
        public int Repaths;
        public double PlannedPathLength;
        public int PathSamples;
        /// <summary>规划时"起点→终点"的直线距离之和（和路径同一批样本）。</summary>
        public double StraightLengthSum;
        public double ActualTravelled;
        public double FirstContactSecond = -1.0;

        /// <summary>
        /// 同一 tick 内"深度重叠"（d &lt; 0.5×硬核）的对数峰值。
        /// 口径：出生/前压把多人放在同一点时，这个值会跳到几十；
        /// 正常接敌时单位贴身是允许的，但不应出现"半个人叠进去"的深度重叠。
        /// </summary>
        public int OverlapPairsMax;
        /// <summary>同一 tick 内的最大重叠深度（游戏数值，报告时 ×R1 换成米）。</summary>
        public double OverlapDepthMax;
        /// <summary>最大重叠发生的时刻 / 两个单位 id（诊断用）。</summary>
        public double OverlapWorstTime = -1.0;
        public int OverlapWorstA = -1;
        public int OverlapWorstB = -1;
        /// <summary>分离**之后**仍残留的深度重叠对数（这才是玩家真正看到的叠模）。</summary>
        public int OverlapPairsAfterMax;
        /// <summary>分离之后的最大重叠深度（游戏数值）。</summary>
        public double OverlapDepthAfterMax;
        /// <summary>分离之后仍有深度重叠的 tick 数（判断是"一瞬"还是"持续叠模"）。</summary>
        public int OverlapAfterTicks;
        /// <summary>
        /// "已进入攻击态、冷却已好、却因距离不够没打出去"的累计人·秒。
        /// 口径：`Cd &lt;= 0 &amp;&amp; Engaged &amp;&amp; 目标距离 &gt; MaxRange + RangeSlack`。
        /// 正常战斗应接近 0；正死区（1.02R 停火）会让它持续上涨。
        /// </summary>
        public double UnfiredEngagedSeconds;
        /// <summary>朝向左右反转次数（累计先转过 34° 才记一次，过滤微抖）。</summary>
        public int HeadingFlips;

        // ---- 2026-11-24：狂暴与跳字反馈 ----
        /// <summary>本场是否触发 45 秒狂暴。</summary>
        public bool BerserkTriggered;
        public double BerserkSecond = -1.0;
        /// <summary>跳字分级计数（暴击或克制 / 被抵抗 / 普通 / 未命中）。</summary>
        public int FeedbackCritOrCounter;
        public int FeedbackResisted;
        public int FeedbackNormal;
        public int FeedbackMiss;
        public double FeedbackCritDamage;
        public double FeedbackResistedDamage;
        public double FeedbackNormalDamage;

        public readonly Dictionary<string, UnitStat> PlayerByUnit = new Dictionary<string, UnitStat>(StringComparer.Ordinal);
        public readonly Dictionary<string, UnitStat> EnemyByUnit = new Dictionary<string, UnitStat>(StringComparer.Ordinal);

        public double AvgPathLength => PathSamples > 0 ? PlannedPathLength / PathSamples : 0.0;
        /// <summary>同一批路径的直线长度均值；AvgPathLength / 它 = 绕行比（脊线走廊 &gt; 1）。</summary>
        public double AvgStraightLength => PathSamples > 0 ? StraightLengthSum / PathSamples : 0.0;
    }

    /// <summary>整场战斗的快照（给 Screens 渲染）。</summary>
    public sealed class BattleView
    {
        public double Time;
        public bool Finished;
        public string Outcome = "";
        /// <summary>formation_countdown / combat_active / combat_settlement（见 <see cref="BattlePhases"/>）。</summary>
        public string Phase = BattlePhases.CombatActive;
        /// <summary>布阵倒计时剩余秒数（非倒计时恒 0）。</summary>
        public double CountdownLeft;
        /// <summary>倒计时整数跳（3 → 2 → 1 → 0 = 开战），HUD 直接拿来显示。</summary>
        public int CountdownStep;
        public double PlayerBaseHp;
        public double PlayerBaseHpMax;
        public double EnemyBaseHp;
        public double EnemyBaseHpMax;
        public UnitView[] Units = Array.Empty<UnitView>();
        public BattleStats Stats;
    }

    /// <summary>
    /// 一条伤害跳字事件（2026-11-25 Phase 3 的跨语言契约）。
    ///
    /// 唯一生产点：<see cref="BattleSim"/> 每次真正结算伤害（或未命中）时压入队列；
    /// 唯一消费点：ModelBridge 的 <c>BattleStep</c> 把队列排空成 GDScript 数组。
    /// 表现层只认 `feedback` 四个值 —— 不要自己按克制表重算颜色。
    /// </summary>
    public sealed class HitEvent
    {
        /// <summary>出手方单兵 id（CAMP_REFORGE_07：伤害来源可追溯；未知 = -1）。</summary>
        public int SourceId = -1;
        /// <summary>出手方单位定义 id（空 = 未知）。</summary>
        public string SourceUnitId = "";
        /// <summary>出手方是否为防御塔 / 固守实体。</summary>
        public bool SourceIsTower;
        /// <summary>被打的单兵 id。</summary>
        public int TargetId;
        /// <summary>实际伤害（未命中 = 0）。</summary>
        public double Amount;
        /// <summary>crit_or_counter / resisted / normal / miss。</summary>
        public string Feedback = "normal";
        /// <summary>命中位置（世界米）—— 表现层直接在上面飘字，不用再查单位。</summary>
        public double X;
        public double Z;
        /// <summary>这一下是否打死了目标。</summary>
        public bool Lethal;
        /// <summary>模型时间（秒）。</summary>
        public double T;
    }
}
