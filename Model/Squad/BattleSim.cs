using System;
using System.Collections.Generic;
using Vec2 = System.Numerics.Vector2;

namespace WarIsland.Model
{
    /// <summary>
    /// 一名单兵（唯一的战斗实体）。
    ///
    /// 2026-11-25 Phase 3：`SquadMember` 已物理删除 —— 单兵制下一个实体就是一名士兵，
    /// 血量/冷却/索敌/位置全部直接落在本类上，不再有"队 → 成员"两级（那层壳只制造了
    /// `members[0]` 取值的样板代码与恒 0 的槽位误差指标）。
    /// </summary>
    internal sealed class BattleUnit
    {
        public int Id;
        public int Side;
        public UnitDef Def;
        public int Star;
        public double X;
        public double Z;
        public double Heading;
        public double Hp;
        public double HpMax;
        public double Speed;
        public double Radius;
        /// <summary>接触半径：阵型实际铺开半径 + 一个身位（比导航半径小，允许近战贴上来）。</summary>
        public double ContactRadius;
        public double MaxRange;
        public double MoveMult = 1.0;
        public double ArmorMult = 1.0;
        public double CritAdd;
        // ---- 2026-11-24：数据修饰器（ArmyPlan.Modifiers）与静止塔 ----
        /// <summary>攻击倍率（光环/遗物），只乘基础伤害。</summary>
        public double AttackMult = 1.0;
        /// <summary>额外护甲（光环），加在装甲值上。</summary>
        public double ArmorAdd;
        /// <summary>承伤倍率（减伤光环），&lt;1 = 更耐打。</summary>
        public double DamageTakenMult = 1.0;
        /// <summary>
        /// 无法选中（BATON_E 控制矩阵第 1 层）：任何索敌/技能/压制都不能把它当目标。
        /// 由控制内核（<see cref="ControlState"/>）维护，这里只做最热路径的缓存位。
        /// </summary>
        public bool Untargetable;
        /// <summary>
        /// **控制态**（BATON_E 五层矩阵的唯一运行时容器）：硬控/软控/压制/免疫/皮相状态全在这里。
        /// 只有它改速度倍率与技能可用性，别处不许再算一份。
        /// </summary>
        public readonly ControlState Control = new ControlState();
        /// <summary>**六段技能原子**的运行时（出生时建一次；被动已折成 <see cref="AtkFlat"/> 等）。</summary>
        public SkillRuntime Skills;
        /// <summary>被动平铺攻击加成（skills[].stat_mods 的 atk.flat）。</summary>
        public double AtkFlat;
        /// <summary>被动攻速/双速乘子（1 + attack_pct + dual_pct），与状态倍率相乘。</summary>
        public double AttackSpeedStaticMult = 1.0;

        // ---- 冲锋（骑士 2★「冲锋」）运行时 ----
        /// <summary>正在冲锋（位移类主动技能的执行期）。</summary>
        public bool Charging;
        public int ChargeTargetId = -1;
        public double ChargeElapsed;
        public SkillSlot ChargeSlot;
        /// <summary>静止实体（哨塔/箭塔）：不移动、invMass=0。</summary>
        public bool Static;
        /// <summary>这座塔是哪名敌人本体召来的（敌方塔非空；只喂 HUD，不参与伤害）。</summary>
        public string TowerOwner = "";

        public UnitOrder Order = UnitOrder.Hold;
        public double OrderX;
        public double OrderZ;
        /// <summary>本单兵当前锁定的敌方单兵 id（-1 = 没有）。战术追击目标，由指令/索敌维护。</summary>
        public int MoveTarget = -1;
        /// <summary>本单兵正在打的敌方单兵 id（-1 = 没有）。只由出手逻辑维护，用来拉弹道/朝向。</summary>
        public int AttackTarget = -1;
        /// <summary>攻击冷却（秒，模型时间）。</summary>
        public double Cd;
        public int AttackSequence;
        /// <summary>索敌节流（秒）：到点才重扫一次目标，避免每 tick 全表扫描。</summary>
        public double Retarget;

        public readonly List<Vec2> Path = new List<Vec2>();
        public int PathIndex;
        public double PathLength;
        public double Travelled;
        public double StuckTimer;
        public double StuckX;
        public double StuckZ;
        /// <summary>
        /// BATON_1 §2.2.3：脱困引导的剩余时间（秒）。&gt;0 时移动会叠一条确定性侧移，
        /// 由 <see cref="EscapeSide"/> 决定往左还是往右（按 id 奇偶分流，同 seed 必然同结果）。
        /// </summary>
        public double SpawnX, SpawnZ, StepX, StepZ;
        public int FlankTicks, StuckTicks, SeekTicks, Load;
        public double Escape;
        public int EscapeSide = 1;

        /// <summary>
        /// 攻击态质量锁定（2026-11-24 修正）：
        /// 只要射程内（R+4）有活目标，这名单兵 `invMass=0` —— **推不动，但仍按份额推别人**；
        /// 硬核在所有情况下生效。2026-11-22 的"整对跳过分离"已删除：那会让增援穿过正在对砍的人、
        /// 两个锁定单位叠在同一点，目标死后又一次性弹开。
        /// </summary>
        public bool Locked;
        /// <summary>
        /// 是否"正在打"（R+4 实际开火线，带 0.25 s 滞回）。**只在 Model 内部用**：
        /// 对外的动画驱动是 <see cref="State"/>（fight/march/hold/dead），不再暴露这个布尔。
        /// </summary>
        public bool Engaged;
        /// <summary>朝向反转计数：上一次转向的方向 / 连续转过多少 / 反转后累计多少。</summary>
        public int LastTurnSign;
        public double TurnAccum;
        public double FlipAccum;
        public double DamageDealt;
        public int Kills;
        public bool WasAlive = true;
        public double Age;

        public int SpawnTile;
        public string SourceBuilding = "";
        /// <summary>BATON_06PD：产出它的敌人本体 id（空 = 旧波次 / 玩家单位）。</summary>
        public string OwnerCore = "";
        /// <summary>BATON_06PD：本轮临时攻击加成（war_drum / bloodlust），随本轮战斗结束而消失。</summary>
        public int TempAttackBonus;
        /// <summary>BATON_06PD：是否启用史莱姆阵亡分裂链（仅本体持有 slime_split 时打开）。</summary>
        public bool SplitEnabled;
        public int SplitDepth;
        public bool SplitDone;
        /// <summary>出生烙印：产它的格子「粮食充足」层数（状态栏 well_fed 的层数来源）。</summary>
        public int SpawnUnitsAdd;
        /// <summary>出生烙印：产它的格子「视野提升」换算出的额外射程（游戏数值）。</summary>
        public double SpawnRangeAdd;
        /// <summary>外部挂载的状态（遗物/技能/测试钩子）；数据驱动算出来的状态不写这里。</summary>
        public readonly List<ActiveStatus> Statuses = new List<ActiveStatus>();
        /// <summary>单位自带天赋（`talents.json` 注册表；当前默认空表 = 天赋栏隐藏）。</summary>
        public readonly List<ActiveTalent> Talents = new List<ActiveTalent>();
        /// <summary>轮末清场：被抹掉的单兵不再参与任何结算，也不再出现在快照里。</summary>
        public bool Purged;
        /// <summary>本 tick 是否"想动"（卡住检测只看它，交战中原地对砍不算卡住）。</summary>
        public bool WantsMove;

        // ---- 2026-11-25 Phase 3：表现层状态契约 ----
        /// <summary>march / fight / hold / dead（见 <see cref="UnitStates"/>）。</summary>
        public string State = UnitStates.Hold;
        /// <summary>当前状态持续的模型时间（秒）。</summary>
        public double StateAge;
        /// <summary>本 tick 是否真的位移了（&gt; 1 cm）。</summary>
        public bool Moving;
        /// <summary>上一 tick 的坐标，只用于判定 <see cref="Moving"/>。</summary>
        public double LastX;
        public double LastZ;

        public bool Alive => WasAlive && !Purged && Hp > 0.0;
    }

    /// <summary>
    /// 一条击杀记录（BATON_12「掠夺」的唯一数据源）：谁杀的、杀的谁、死者是不是塔。
    /// 只在 <see cref="BattleSim"/> 的伤害落点写一次，不参与任何战斗数值。
    /// </summary>
    public sealed class BattleKill
    {
        public int KillerSide;
        public string KillerUnitId = "";
        /// <summary>凶手兵种是否带 `passive_trait=plunder`（掠夺）。</summary>
        public bool KillerPlunder;
        public string VictimUnitId = "";
        /// <summary>死者是不是防御塔（塔不计掠夺层数）。</summary>
        public bool VictimIsTower;
        /// <summary>BATON_06PD：凶手所属敌人本体 id（feed_on_war 只认自己本体小队的击杀）。</summary>
        public string KillerOwnerCore = "";
        /// <summary>BATON_06PD：死者阵营（0 玩家 / 1 敌人）—— 只统计击杀玩家士兵，不算塔。</summary>
        public int VictimSide;
        public double Time;
    }

    internal sealed class BattleShot
    {
        public int Side;
        public int SourceUnit;
        public int TargetUnit;
        public double X;
        public double Z;
        public double Speed;
        public double Damage;
        /// <summary>跳字反馈等级（暴击/克制 = 红，被抵抗 = 白，普通 = 常规）。</summary>
        public DamageFeedback Feedback;
        public bool Alive = true;
    }

    internal sealed class WaveEntry
    {
        public double T;
        public int Side;
        public int Tile;
        public Wave Wave;
        /// <summary>波次出生锚点（世界米）；0/0 表示回退到格子锚点。</summary>
        public double AnchorX;
        public double AnchorZ;
        public int DirX = 1;
        public bool UseLineAnchor;
    }

    /// <summary>
    /// 战斗内核（纯 C#，20Hz 固定步长）。
    ///
    /// 原子性（2026-11-22 起，2026-11-25 Phase 3 收尾）：
    ///   · **一个实体 = 一名独立单兵**：自己寻路、自己索敌、自己受击、自己死；
    ///     没有编制、没有阵型槽位、没有队内分散 AI，也**不再有成员列表**（`SquadMember` 已删除）；
    ///   · 对外只暴露 <see cref="UnitView"/>（位置/血量/State/StateAge/Moving）+ <see cref="HitEvent"/> 队列，
    ///     表现层不再需要按 `members[0]` 取值。
    ///
    /// 导航：
    ///   · 每名单兵沿 <see cref="RouteGraph"/> 规划的脊线路径推进，局部靠圆-圆分离避障；
    ///   · 进入攻击态（射程内有活目标）→ <see cref="BattleUnit.Locked"/> 置真，位置冻结、推不动；
    ///   · 建筑不参与寻路（设计口径），所以这里没有任何格子/占格查询。
    ///
    /// 坐标：
    ///   · 内部一律**游戏数值**（lane 坐标：X 沿战场、Y 横向）；
    ///   · 对外的 Add/Order/Pick/View 用**世界米**，由 <see cref="BattleArena"/> 唯一换算。
    /// </summary>
    public sealed class BattleSim
    {
        internal const double Dt = 0.05;
        private const double Eps = 1e-9;
        /// <summary>近战判定容差（游戏数值）：0.06 米。</summary>
        private const double RangeSlack = 4.0;
        /// <summary>
        /// 硬核系数在 `BattleTuning.HardCoreFactor`（默认 0.90），不再有 1.55。
        /// 1.55×身位和 经常大于近战射程（领主 vs 步兵 110.5 &gt; 99），是"够不着"的根因；
        /// 行军间距由 <see cref="FormationPlan.FilePitchDefault"/>（96）保证，碰撞只留一个半径。
        /// </summary>
        /// <summary>攻击态判定的额外容差（游戏数值）：0.12 米，射程边界不抖。</summary>
        private const double LockSlack = 8.0;
        /// <summary>攻击移动的最小索敌半径（游戏数值）= 9 米；远程按自身射程 ×1.6 放宽。</summary>
        private const double DetectRadius = 600.0;
        /// <summary>驻守时的自动索敌半径下限（游戏数值）= 7.5 米。</summary>
        private const double HoldDetectMin = 500.0;
        /// <summary>
        /// 重叠读数的固定标尺（0.90×身位和）。**不跟随配置变化**，
        /// 这样改前/改后的 overlap 指标是同一把尺子；正常贴身（d≈硬核）不算深叠。
        /// </summary>
        private const double MetricHardCoreFactor = 0.90;

        // =================================================================
        // BATON_1（2026-12-06）：推进节流 / 软分离 / 卡位脱困 —— 全部只调"怎么走"，
        // **不动任何单位数值**（血量/攻/甲/速/射程/占地一律仍只读 units.json）。
        // =================================================================
        /// <summary>
        /// 单帧最多补算多少个固定 tick。旧的 `guard &lt; 16` 允许一帧推进 0.8 秒模型时间，
        /// 配合倍速与卡顿会让战斗"跳帧式"往前窜；收到 6（=0.3 秒模型时间）后，
        /// 60fps×3 倍速只需要 3 个 tick/帧，永远够用。
        /// </summary>
        private const int MaxTicksPerFrame = 6;
        /// <summary>单次推进允许的最大真实 delta（秒）。UI 侧同样按 0.05 截断，两边口径一致。</summary>
        private const double MaxStepDelta = 0.05;
        /// <summary>友军软分离：每 tick 吃掉的重叠比例（硬分离之前的那一圈缓冲带）。</summary>
        private const double SoftSeparationGain = 0.18;
        /// <summary>判定"卡位"的观察窗口（秒）与窗口内允许的最小位移（游戏数值 = 1.5 厘米）。</summary>
        private const double StuckWindow = 0.4;
        /// <summary>脱困侧移持续多久（秒）与侧移量占步长的比例。</summary>
        private const double StuckEscapeSeconds = 0.25;
        private const double StuckEscapeRatio = 0.90;

        private readonly UnitCatalog _catalog;
        private readonly CombatRules _rules;
        private readonly BattleArena _arena;
        private readonly PlanningConfig _planning;
        private readonly BattleTuning _tuning;
        private readonly StatusCatalog _statuses;
        private readonly TalentCatalog _talents;
        private readonly Rng _rng;
        private readonly SquadRouteGraph _route;

        private readonly List<BattleUnit> _units = new List<BattleUnit>();
        private readonly List<BattleShot> _shots = new List<BattleShot>();
        /// <summary>本场击杀流水（BATON_12「掠夺」）；只增不减，结算后由局层读取。</summary>
        private readonly List<BattleKill> _kills = new List<BattleKill>();

        /// <summary>本场全部击杀（只读）。</summary>
        public IReadOnlyList<BattleKill> Kills => _kills;
        private readonly List<WaveEntry> _waves = new List<WaveEntry>();
        private int _nextWave;
        private int _nextSquadId = 1;

        private double _acc;
        private double _time;
        private double _playerBaseHp;
        private double _enemyBaseHp;
        private double _playerBaseHpMax;
        private double _enemyBaseHpMax;
        private double _playerDrainReduction;
        private double _enemyDrainReduction;
        private bool _finished;
        private string _outcome = "";
        private readonly BattleStats _stats = new BattleStats();
        private readonly RoundModifiers _playerMods = new RoundModifiers();
        // ---- BATON_E：付费科技（本局已研究的 id 集合；空 = 无科技）----
        private TechCatalog _techs = TechCatalog.Empty;
        private readonly HashSet<string> _researchedTechs = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>未研究的单位科技技能 id：这些技能在该局**整条不启用**（顶盾/民兵/箭术）。</summary>
        private readonly HashSet<string> _disabledSkillIds = new HashSet<string>(StringComparer.Ordinal);

        private readonly RoundModifiers _enemyMods = new RoundModifiers();
        private ArmyModifiers _playerArmyMods = new ArmyModifiers();
        /// <summary>
        /// 60 秒硬上限（BATON_E）：来自关卡 <see cref="LevelDef.RoundSeconds"/>，缺省
        /// <see cref="LevelDef.RoundSecondsSpec"/>。到点后的收场规则见 <see cref="CheckTimeLimit"/>。
        /// </summary>
        private double _timeLimit = LevelDef.RoundSecondsSpec;
        /// <summary>本场是否以"僵持"收场（到点时双方都还有活着的单位/塔）。</summary>
        private bool _draw;

        public BattleSim(UnitCatalog units, CombatRules rules, BattleArena arena, PlanningConfig planning, int seed,
            BattleTuning tuning = null, StatusCatalog statuses = null, TalentCatalog talents = null)
        {
            _catalog = units ?? throw new ArgumentNullException(nameof(units));
            _rules = rules ?? throw new ArgumentNullException(nameof(rules));
            _arena = arena ?? throw new ArgumentNullException(nameof(arena));
            _planning = planning;
            _tuning = tuning ?? new BattleTuning();
            _statuses = statuses ?? StatusCatalog.Empty;
            _talents = talents ?? TalentCatalog.Empty;
            _rng = new Rng(seed);
            _route = arena.Route;
            _playerBaseHp = Math.Max(arena.PlayerBaseHp, 0.0);
            _enemyBaseHp = Math.Max(arena.EnemyBaseHp, 0.0);
            _playerBaseHpMax = _playerBaseHp;
            _enemyBaseHpMax = _enemyBaseHp;
            if (arena.Level != null && arena.Level.RoundSeconds > 0.0)
                _timeLimit = arena.Level.RoundSeconds;
        }

        public BattleArena Arena => _arena;
        public UnitCatalog Units => _catalog;
        internal IReadOnlyList<BattleUnit> Bodies => _units;
        public double Time => _time;
        public bool Finished => _finished;
        public string Outcome => _outcome;

        /// <summary>
        /// 规划期陈列模式：整个 Step 直接不动（**关闭单位间物理推挤**），
        /// 位置只由 <see cref="AddUnitsAtTile"/> / <see cref="ArrangeTile"/> 的安全阵列区决定。
        /// 规划结束进战斗前必须置回 false。
        /// </summary>
        public bool PlanningMode;

        // =================================================================
        // 三段状态机（formation_countdown → combat_active → combat_settlement）
        //
        // 2026-11-27 冻结口径：
        //   · 战前布阵阶段**彻底冻结**（不推进模型时间、不移动、不索敌、不出手）；
        //   · 倒计时归零的同一帧全军解冻并同步冲锋；
        //   · 无头推演可以整体跳过倒计时（`SkipCountdown`），100 局不必等 3 秒 × 100。
        // =================================================================
        private string _phase = BattlePhases.CombatActive;
        /// <summary>是否已下发过"全军冲锋"（StartCombat 只接一次，重复调用无副作用）。</summary>
        private bool _started;
        private double _countdownLeft;
        private double _countdownTotal = BattleTuning.DefaultFormationSeconds;

        /// <summary>当前阶段（<see cref="BattlePhases"/>）。</summary>
        public string Phase => _phase;
        /// <summary>战前布阵倒计时剩余秒数（非倒计时阶段恒 0）。</summary>
        public double CountdownLeft => Math.Max(_countdownLeft, 0.0);
        public double CountdownTotal => _countdownTotal;
        /// <summary>是否处于"冻结"（布阵倒计时）阶段。</summary>
        public bool Frozen => _phase == BattlePhases.FormationCountdown;
        /// <summary>倒计时还剩几秒"整数跳"（3 → 2 → 1 → 0=开战），UI 直接读它。</summary>
        public int CountdownStep => _phase == BattlePhases.FormationCountdown
            ? Math.Max((int)Math.Ceiling(_countdownLeft - 1e-9), 0)
            : 0;

        // =================================================================
        // 时间倍率（1x / 2x）
        //
        // 玩家口径（2026-11-21）："战斗控制器预留时间倍率接口（支持 1x / 2x 倍速）"。
        // 实现口径：
        //   · 只改**推进速率**，不改任何数值（伤害 / 射程 / 抽血一律按模型时间算），
        //     所以 2x 与 1x 跑固定模型的最终结果**完全一致**，只是更快看完；
        //   · 固定步长 Dt 不变（20Hz 逻辑），倍率乘在 Step 的输入 delta 上 ——
        //     绝不把 Dt 乘大，否则碰撞/攻击节奏会变，等于换了一套物理。
        // =================================================================
        public const double TimeScaleMin = 1.0;
        /// <summary>
        /// 倍速上限 = 3（BATON_1：战斗 HUD 的离散档位是 [1,2,3]）。
        /// 只改"每帧推进多少模型时间"，固定步长 <see cref="Dt"/> 与全部战斗数值不动。
        /// </summary>
        public const double TimeScaleMax = 3.0;
        private double _timeScale = TimeScaleMin;

        public double TimeScale
        {
            get => _timeScale;
            set => _timeScale = Math.Max(TimeScaleMin, Math.Min(TimeScaleMax, value));
        }
        public BattleStats Stats => _stats;
        public int UnitCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _units.Count; i++) if (_units[i].Alive) n++;
                return n;
            }
        }

        public double PlayerBaseHp => Math.Max(_playerBaseHp, 0.0);
        public double EnemyBaseHp => Math.Max(_enemyBaseHp, 0.0);
        public double PlayerBaseHpMax => _playerBaseHpMax;
        public double EnemyBaseHpMax => _enemyBaseHpMax;

        // =================================================================
        // 伤害跳字事件队列（Phase 3 唯一增量契约）
        // =================================================================
        /// <summary>是否收集伤害事件。纯推演（BattleSession.Run）关掉它，省掉每场的对象分配。</summary>
        public bool CollectHits = true;
        /// <summary>队列硬上限：表现层一帧最多消费这么多，多出来的丢弃并计数。</summary>
        public const int HitQueueCap = 256;
        private readonly List<HitEvent> _hits = new List<HitEvent>();
        private int _hitsDropped;

        /// <summary>排空事件队列（每帧一次；返回的列表归调用方）。</summary>
        public List<HitEvent> DrainHits()
        {
            var list = new List<HitEvent>(_hits.Count);
            list.AddRange(_hits);
            _hits.Clear();
            return list;
        }

        /// <summary>被丢弃的事件数（队列溢出；只用于诊断，正常战斗应为 0）。</summary>
        public int HitsDropped => _hitsDropped;

        private void PushHit(BattleUnit source, BattleUnit target, double amount, DamageFeedback feedback, bool lethal)
        {
            if (!CollectHits || target == null) return;
            if (_hits.Count >= HitQueueCap) { _hitsDropped += 1; return; }
            Vec2 w = _arena.LaneToWorld(target.X, target.Z);
            _hits.Add(new HitEvent
            {
                SourceId = source != null ? source.Id : -1,
                SourceUnitId = source != null && source.Def != null ? source.Def.Id : "",
                SourceIsTower = source != null && source.Def != null && source.Def.IsTower,
                TargetId = target.Id,
                Amount = Round2(Math.Max(amount, 0.0)),
                Feedback = FeedbackName(feedback),
                X = w.X,
                Z = w.Y,
                Lethal = lethal,
                T = Round2(_time),
            });
        }

        /// <summary>跳字分级的稳定字符串（跨语言契约，表现层只认这四个）。</summary>
        public static string FeedbackName(DamageFeedback feedback)
        {
            switch (feedback)
            {
                case DamageFeedback.CritOrCounter: return "crit_or_counter";
                case DamageFeedback.Resisted: return "resisted";
                case DamageFeedback.Miss: return "miss";
                default: return "normal";
            }
        }

        public void SetBaseHp(double playerHp, double enemyHp)
        {
            SetBaseHp(playerHp, enemyHp, playerHp, enemyHp);
        }

        /// <summary>设置当前基地血与**血条上限**（跨轮时上限保持不变，否则血条永远满格）。</summary>
        public void SetBaseHp(double playerHp, double enemyHp, double playerMax, double enemyMax)
        {
            _playerBaseHp = Math.Max(playerHp, 0.0);
            _enemyBaseHp = Math.Max(enemyHp, 0.0);
            _playerBaseHpMax = Math.Max(playerMax, 1e-9);
            _enemyBaseHpMax = Math.Max(enemyMax, 1e-9);
        }

        public void SetDrainReduction(double player, double enemy)
        {
            _playerDrainReduction = Clamp01(player);
            _enemyDrainReduction = Clamp01(enemy);
        }

        /// <summary>
        /// **挂上本局已研究的科技**（BATON_E）：加成按四维 target_filter 命中单位后累加，
        /// 未研究的「单位科技」技能整条不启用。**必须在出兵之前调用**（每轮 StartRound 都调一次）。
        /// </summary>
        public void SetTechs(TechCatalog catalog, IEnumerable<string> researched)
        {
            _techs = catalog ?? TechCatalog.Empty;
            _researchedTechs.Clear();
            _disabledSkillIds.Clear();
            if (researched != null)
            {
                foreach (string id in researched)
                {
                    if (!string.IsNullOrEmpty(id)) _researchedTechs.Add(id);
                }
            }
            // 单位科技技能 = 未研究就不出现。
            for (int i = 0; i < _techs.All.Count; i++)
            {
                TechDef d = _techs.All[i];
                if (!d.IsUnitTech) continue;
                if (!_researchedTechs.Contains(d.Id)) _disabledSkillIds.Add(d.Id);
            }
        }

        /// <summary>本局已研究科技（只读，报告/自检读它）。</summary>
        public IReadOnlyCollection<string> ResearchedTechs => _researchedTechs;

        public void SetModifiers(RoundModifiers player, RoundModifiers enemy)
        {
            CopyMods(_playerMods, player);
            CopyMods(_enemyMods, enemy);
        }

        /// <summary>
        /// 灌入 ArmyPlan 的数据修饰器（光环/遗物）。战斗内核不认识建筑 id，
        /// 只按来源建筑 key 取一组乘数，落到每个单兵身上。
        /// </summary>
        public void SetArmyModifiers(ArmyModifiers mods)
        {
            _playerArmyMods = mods ?? new ArmyModifiers();
        }

        /// <summary>
        /// 本场是否以**僵持平局**收场（BATON_E，2026-12-11）：60 秒上限到点、双方都还有活着的实体
        /// （含 `is_tower` 的塔）。平局 = 0 光点、0 本体血、0 结算伤害。
        /// </summary>
        public bool Draw => _draw;
        /// <summary>本场时间上限（秒）—— 60 秒硬上限的唯一读数口。</summary>
        public double TimeLimit => _timeLimit;

        /// <summary>
        /// **狂暴已物理下线**（BATON_E 2026-12-11）。字段保留只为旧报告/旧存档字段兼容，
        /// 永远返回 false / -1 —— 60 秒到点不再是"狂暴加速"，而是僵持平局。
        /// </summary>
        public bool Berserk => false;
        public double BerserkAt => -1.0;

        /// <summary>
        /// 把当前策略加成重新灌到已经落地的小队上（即时出兵模式下，
        /// 玩家可能先出队再打策略牌；速度/护甲/暴击要立刻生效）。
        /// </summary>
        public void RefreshModifiers()
        {
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit s = _units[i];
                if (!s.Alive) continue;
                var mods = s.Side == 0 ? _playerMods : _enemyMods;
                s.MoveMult = mods.MoveMult > 0.0 ? mods.MoveMult : 1.0;
                s.ArmorMult = mods.ArmorMult > 0.0 ? mods.ArmorMult : 1.0;
                s.CritAdd = mods.CritAdd;
                s.Speed = s.Static ? 0.0 : RtsUnits.ToUnits(s.Def.MoveSpeed) * s.MoveMult;
            }
        }

        private static void CopyMods(RoundModifiers dst, RoundModifiers src)
        {
            dst.Reset();
            if (src == null) return;
            dst.MoveMult = src.MoveMult > 0.0 ? src.MoveMult : 1.0;
            dst.ArmorMult = src.ArmorMult > 0.0 ? src.ArmorMult : 1.0;
            dst.CritAdd = src.CritAdd;
            dst.Active.AddRange(src.Active);
        }

        // =================================================================
        // 出兵
        // =================================================================
        /// <summary>
        /// 生成**一名独立单兵**（世界米）。
        /// <paramref name="mods"/> = 该兵来源建筑的光环/遗物乘数；null = 无光环。
        /// </summary>
        public int AddUnit(int side, string unitId, int star, double worldX, double worldZ,
            string sourceBuilding = "", int spawnTile = 0, ModifierSet mods = null, double rangeAdd = 0.0,
            int unitsAdd = 0, string towerOwner = "", string ownerCore = "", int tempAttackBonus = 0,
            bool splitEnabled = false, int splitDepth = 0)
        {
            UnitDef def = _catalog.Get(unitId);
            if (def == null || !def.Enabled) return -1;

            var lane = _arena.WorldToLane(worldX, worldZ);
            double radius = def.NavRadius;
            lane = _route.ClampPoint(lane, radius);

            var unit = new BattleUnit
            {
                Id = _nextSquadId++,
                Side = side,
                Def = def,
                Star = Math.Max(star, 1),
                X = lane.X,
                Z = lane.Y,
                Heading = side == 0 ? 0.0 : Math.PI,
                Radius = radius,
                MaxRange = Math.Max(def.AttackRange + rangeAdd, 10.0),
                SpawnTile = spawnTile,
                SourceBuilding = sourceBuilding ?? "",
                SpawnRangeAdd = rangeAdd,
                SpawnUnitsAdd = Math.Max(unitsAdd, 0),
                Static = def.Static || def.IsTower,
                SpawnX = lane.X, SpawnZ = lane.Y,
                TowerOwner = towerOwner ?? "",
                OwnerCore = ownerCore ?? "",
                TempAttackBonus = tempAttackBonus,
                SplitEnabled = splitEnabled,
                SplitDepth = Math.Max(splitDepth, 0),
            };

            double starHp = _planning != null ? _planning.StarHpMult(unit.Star) : 1.0;
            var roundMods = side == 0 ? _playerMods : _enemyMods;
            unit.MoveMult = roundMods.MoveMult > 0.0 ? roundMods.MoveMult : 1.0;
            unit.ArmorMult = roundMods.ArmorMult > 0.0 ? roundMods.ArmorMult : 1.0;
            unit.CritAdd = roundMods.CritAdd;
            // 星级档位（2026-12-02）：3★ 通常 +1 护甲，与 star_tiers.armor_add 同源。
            if (_planning != null) unit.ArmorAdd += _planning.StarArmorAddOf(unit.Star);
            if (mods != null)
            {
                unit.AttackMult = mods.AttackMult > 0.0 ? mods.AttackMult : 1.0;
                unit.ArmorAdd = mods.ArmorAdd;
                unit.DamageTakenMult = mods.DamageTakenMult > 0.0 ? mods.DamageTakenMult : 1.0;
                unit.MoveMult *= mods.MoveMult > 0.0 ? mods.MoveMult : 1.0;
            }
            unit.Speed = unit.Static ? 0.0 : RtsUnits.ToUnits(def.MoveSpeed) * unit.MoveMult;

            // ---- BATON_E：六段技能原子（被动折算 + 主动运行时）----
            // 唯一入口：出生时建一次 SkillRuntime，被动立刻折成平铺/百分比（HP/攻/甲/射程/速度）。
            unit.Skills = new SkillRuntime(def.Skills, unit.Star, _disabledSkillIds);
            unit.AtkFlat = unit.Skills.AtkFlat;
            unit.ArmorAdd += unit.Skills.ArmorFlat;
            unit.AttackSpeedStaticMult = Math.Max(1.0 + unit.Skills.AttackPct + unit.Skills.DualPct, 0.0);
            if (!unit.Static)
            {
                double speedMult = 1.0 + unit.Skills.MovePct + unit.Skills.DualPct;
                unit.Speed = Math.Max(unit.Speed * (speedMult > 0.0 ? speedMult : 0.0), 0.0);
            }
            if (unit.Skills.GrantsStatusImmunity)
            {
                // 禁魔领域（全免疫）：出生即开，整场不结束；只对 suppression 无效。
                unit.Control.StatusImmune = true;
            }
            // 科技加成（只对己方）：四维 target_filter 命中才加，和技能被动走同一条加法。
            double techHp = 0.0, techAtk = 0.0, techArmor = 0.0, techRange = 0.0;
            double techMove = 0.0, techAtkPct = 0.0, techDual = 0.0;
            if (side == 0 && _techs.Count > 0 && _researchedTechs.Count > 0)
            {
                _techs.Accumulate(def, _researchedTechs,
                    ref techHp, ref techAtk, ref techArmor, ref techRange,
                    ref techMove, ref techAtkPct, ref techDual);
            }
            unit.AtkFlat += techAtk;
            unit.ArmorAdd += techArmor;
            unit.HpMax += techHp;
            if (!unit.Static)
            {
                double m = 1.0 + techMove + techDual;
                unit.Speed = Math.Max(unit.Speed * (m > 0.0 ? m : 0.0), 0.0);
            }
            unit.AttackSpeedStaticMult = Math.Max(
                unit.AttackSpeedStaticMult * (1.0 + techAtkPct + techDual), 0.0);
            unit.MaxRange = Math.Max(def.AttackRange + rangeAdd + unit.Skills.RangeFlat + techRange, 10.0);

            unit.ContactRadius = def.IsTower && def.FootprintRadius > 0.0
                ? Math.Max(UnitBody.BodyUnits(def), def.FootprintRadius)
                : UnitBody.BodyUnits(def);
            unit.HpMax = def.Hp * starHp + unit.Skills.HpFlat;
            unit.Hp = unit.HpMax;
            unit.Cd = _rng.NextFloat() * 0.3;
            unit.Retarget = _rng.NextFloat() * 0.2;
            unit.OrderX = unit.X;
            unit.OrderZ = unit.Z;
            unit.StuckX = unit.X;
            unit.StuckZ = unit.Z;
            unit.LastX = unit.X;
            unit.LastZ = unit.Z;

            _units.Add(unit);
            if (side == 0) _stats.PlayerUnitsSpawned += 1;
            else _stats.EnemyUnitsSpawned += 1;
            StatOf(side, def.Id).Units += 1;
            return unit.Id;
        }

        /// <summary>
        /// 在战术格子里产出 N 名单兵（规划期陈列的唯一入口）。
        ///
        /// 2026-11-27 冻结：位置不再"从格子右下角往后排队"（人数一多就出格 + 穿建筑），
        /// 而是交给 <see cref="TileFormation"/> 的**安全阵列区方阵**：
        ///   · 四边留 ≥10% 内边距，整块避开左上角建筑底座；
        ///   · 按 K 动态算行列（2×2 / 3×3 / 4×4…），全员真实落位；
        ///   · 每次加人都重排整格（老单位平滑微调、新单位填空槽），**绝不压缩数量**。
        /// </summary>
        public int AddUnitsAtTile(int side, string unitId, int star, int tileIndex,
            string sourceBuilding, int count, double rangeAdd = 0.0, int unitsAdd = 0)
        {
            Vec2 center = _arena.TileSpawnWorld(tileIndex);
            TacticalTile tile = _arena.Tile(tileIndex);
            int n = Math.Max(count, 1);
            List<Vec2> slots = TileSlots(n, tile);

            int made = 0;
            for (int i = 0; i < n && i < slots.Count; i++)
            {
                double x = center.X + slots[i].X;
                double z = center.Y + slots[i].Y;
                ModifierSet mods = side == 0 ? _playerArmyMods.ForSource(sourceBuilding, tileIndex) : null;
                int id = AddUnit(side, unitId, star, x, z, sourceBuilding, tileIndex, mods, rangeAdd, unitsAdd);
                if (id > 0) made += 1;
            }
            // 已有的人跟着新方阵一起微调（按 id 顺序占槽：老单位在上排、新兵落到后面的空槽）。
            ArrangeTile(tileIndex);
            return made;
        }

        /// <summary>一格内"安全阵列区"的本地坐标（米）。参数来自 planning.json 的 placement。</summary>
        private List<Vec2> TileSlots(int count, TacticalTile tile)
        {
            double w = tile != null && tile.Width > 0.0 ? tile.Width : 7.0;
            double d = tile != null && tile.Depth > 0.0 ? tile.Depth : 7.0;
            double fp = _planning != null ? _planning.FootprintRatio : 0.41;
            double au = _planning != null ? _planning.AnchorU : -0.26;
            double av = _planning != null ? _planning.AnchorV : -0.26;
            return TileFormation.Slots(count, w, d, fp, au, av);
        }

        /// <summary>
        /// 重排某一格里的**全部**己方待命单位（按 id 顺序占槽）。
        /// 只在规划期调用；战斗期位置由阵型/寻路负责，这里一进来就是错的。
        /// </summary>
        public int ArrangeTile(int tileIndex)
        {
            if (tileIndex <= 0) return 0;
            var list = new List<BattleUnit>();
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit s = _units[i];
                if (!s.Alive || s.Purged || s.Side != 0) continue;
                if (s.SpawnTile != tileIndex) continue;
                list.Add(s);
            }
            if (list.Count == 0) return 0;
            list.Sort((a, b) => a.Id.CompareTo(b.Id));

            Vec2 center = _arena.TileSpawnWorld(tileIndex);
            List<Vec2> slots = TileSlots(list.Count, _arena.Tile(tileIndex));
            int n = 0;
            for (int i = 0; i < list.Count && i < slots.Count; i++)
            {
                BattleUnit s = list[i];
                // 世界米 → lane（游戏数值）：BattleUnit 内部一律存 lane，别把米混进去。
                Vec2 lane = _arena.WorldToLane(center.X + slots[i].X, center.Y + slots[i].Y);
                lane = _route.ClampPoint(lane, s.Radius);
                s.X = s.SpawnX = lane.X;
                s.Z = s.SpawnZ = lane.Y;
                s.LastX = s.X;
                s.LastZ = s.Z;
                s.OrderX = s.X;
                s.OrderZ = s.Z;
                s.Path.Clear();
                s.PathIndex = 0;
                s.WantsMove = false;
                n += 1;
            }
            return n;
        }

        /// <summary>调试：前 n 个单位的指令/路径/速度读数。</summary>
        public string DebugUnits(int n = 6)
        {
            var parts = new List<string>();
            int k = 0;
            for (int i = 0; i < _units.Count && k < n; i++)
            {
                BattleUnit s = _units[i];
                if (!s.Alive) continue;
                parts.Add($"[{s.Id}/{s.Def.Id}/side{s.Side} ord={s.Order} path={s.Path.Count}@{s.PathIndex} " +
                          $"spd={s.Speed:0.0} mv={s.Moving} wants={s.WantsMove} lock={s.Locked} " +
                          $"x={s.X:0.0} tgt={s.MoveTarget}/{s.AttackTarget}]");
                k += 1;
            }
            return string.Join(" ", parts);
        }

        /// <summary>调试：某格前 n 个人的本地坐标（米，相对格中心）。</summary>
        public string TileLocalSample(int tileIndex, int n)
        {
            TacticalTile tile = _arena.Tile(tileIndex);
            Vec2 center = _arena.TileSpawnWorld(tileIndex);
            var parts = new List<string>();
            int k = 0;
            for (int i = 0; i < _units.Count && k < n; i++)
            {
                BattleUnit s = _units[i];
                if (!s.Alive || s.Side != 0 || s.SpawnTile != tileIndex) continue;
                parts.Add($"({s.X:0.0},{s.Z:0.0}→{s.X * RtsUnits.R1 + _arena.OriginX - center.X:0.00},{s.Z * RtsUnits.R1 + _arena.OriginZ - center.Y:0.00})");
                k += 1;
            }
            var cl = _arena.WorldToLane(center.X, center.Y);
            return $"cx={center.X:0.0} cz={center.Y:0.0} ox={_arena.OriginX:0.0} w={(tile != null ? tile.Width : -1):0.0} " +
                   $"lane_of_center={cl.X:0.0},{cl.Y:0.0} to_units_1={RtsUnits.ToUnits(1.0):0.000} r1={RtsUnits.R1} " +
                   string.Join(" ", parts);
        }

        /// <summary>探针：某一格的方阵读数（是否出格 / 是否压建筑 / 最小间距）。</summary>
        public string TileFormationReport(int tileIndex)
        {
            var list = new List<BattleUnit>();
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit s = _units[i];
                if (!s.Alive || s.Purged || s.Side != 0) continue;
                if (s.SpawnTile != tileIndex) continue;
                list.Add(s);
            }
            TacticalTile tile = _arena.Tile(tileIndex);
            double w = tile != null && tile.Width > 0.0 ? tile.Width : 7.0;
            double d = tile != null && tile.Depth > 0.0 ? tile.Depth : 7.0;
            double fp = _planning != null ? _planning.FootprintRatio : 0.41;
            double au = _planning != null ? _planning.AnchorU : -0.26;
            double av = _planning != null ? _planning.AnchorV : -0.26;
            Vec2 center = _arena.TileSpawnWorld(tileIndex);
            var local = new List<Vec2>();
            for (int i = 0; i < list.Count; i++)
            {
                local.Add(new Vec2((float)(list[i].X * RtsUnits.R1 + _arena.OriginX - center.X),
                    (float)(list[i].Z * RtsUnits.R1 + _arena.OriginZ - center.Y)));
            }
            return $"tile={tileIndex} " + TileFormation.Report(local, w, d, fp, au, av) +
                   $" scale={TileFormation.DisplayScale(list.Count):0.00}";
        }

        /// <summary>
        /// 轮末清场：把某一方的单兵整批抹掉。
        /// 与"打死"不同 —— 不计阵亡数、不进复盘统计，等价于"这一轮结束了"。
        /// </summary>
        public int PurgeSide(int side)
        {
            int n = 0;
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit s = _units[i];
                if (!s.WasAlive || s.Purged) continue;
                if (s.Side != side) continue;
                s.Purged = true;
                s.WasAlive = false;
                s.Hp = 0.0;
                s.MoveTarget = -1;
                s.Order = UnitOrder.Stop;
                s.Locked = false;
                s.Engaged = false;
                s.State = UnitStates.Dead;
                s.StateAge = 0.0;
                s.Path.Clear();
                n += 1;
            }
            if (n > 0)
            {
                for (int i = 0; i < _shots.Count; i++)
                {
                    if (_shots[i].Side == side) _shots[i].Alive = false;
                }
            }
            return n;
        }

        /// <summary>
        /// 前压/后撤：把某一方的单兵整体挪到指定世界点附近。
        /// CAMP_REFORGE_07 起用 <see cref="FormationPlan.FormationLayout"/>：
        /// 唯一顺序为固守→近战→远程→攻城，层内按生成顺序从上到下。
        /// </summary>
        public int StageSide(int side, double worldX, double worldZ)
        {
            var lane = _arena.WorldToLane(worldX, worldZ);
            int files = Math.Max(_tuning.MaxFiles, 2);
            int dirX = side == 0 ? -1 : 1;
            return StageSideLane(side, lane.X, dirX, files);
        }

        /// <summary>
        /// 确定性方阵（lane 坐标）：**固守 → 近战 → 远程 → 攻城 + 层内从上到下**。
        ///
        /// CAMP_REFORGE_07 口径：
        ///   · 大类与层级只认 <see cref="FormationPlan.TierOf"/>（基础人口 0 = 固守）；
        ///   · 空固守层不占位，纯进攻不会因空固守整体后移；其余进攻空层沿用旧兼容占位；
        ///   · 同层内按**生成顺序**从上到下，超宽才向自家后方折行；
        ///   · 间距由 file/rank pitch 定，严格按 R1 换成米，杜绝重叠。
        /// </summary>
        public int StageSideLane(int side, double frontX, int dirX, int files)
        {
            var units = new List<BattleUnit>();
            var tierCounts = new int[UnitTiers.Count];
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit s = _units[i];
                if (!s.Alive || s.Purged || s.Side != side) continue;
                units.Add(s);
                tierCounts[UnitTiers.IndexOf(FormationPlan.TierOf(s.Def))] += 1;
            }
            if (units.Count == 0) return 0;

            int f = Math.Max(files, 2);
            FormationPlan.FormationLayout layout = FormationPlan.FormationLayout.Plan(
                tierCounts, f, _tuning.FilePitch, _tuning.RankPitch, _tuning.LineGap,
                _tuning.TowerFilePitch, _tuning.TowerFilesMax,
                _tuning.MaxPerRowUnit, _tuning.MaxPerRowTower);
            var cursor = new int[UnitTiers.Count];
            int n = 0;
            for (int i = 0; i < units.Count; i++)
            {
                BattleUnit s = units[i];
                UnitTier tier = FormationPlan.TierOf(s.Def);
                int tierIdx = UnitTiers.IndexOf(tier);
                Vec2 lane = layout.Slot(frontX, 0.0, dirX, tier, cursor[tierIdx]++);
                lane = _route.ClampPoint(lane, s.Radius);
                s.X = s.SpawnX = lane.X;
                s.Z = s.SpawnZ = lane.Y;
                s.LastX = s.X;
                s.LastZ = s.Z;
                s.OrderX = s.X;
                s.OrderZ = s.Z;
                s.Path.Clear();
                s.PathIndex = 0;
                s.MoveTarget = -1;
                s.Locked = false;
                s.Engaged = false;
                s.LastTurnSign = 0;
                s.TurnAccum = 0.0;
                s.FlipAccum = 0.0;
                s.Heading = side == 0 ? 0.0 : Math.PI;
                s.StuckX = s.X;
                s.StuckZ = s.Z;
                s.StuckTimer = 0.0;
                s.Escape = 0.0;
                s.State = UnitStates.Hold;
                s.StateAge = 0.0;
                s.Moving = false;
                n += 1;
            }
            return n;
        }

        public void ScheduleWave(Wave wave, int side, int tileIndex)
        {
            ScheduleWaveAt(wave, side, tileIndex, 0.0);
        }

        /// <summary>
        /// 排一波敌人；<paramref name="offsetSeconds"/> 是"这个时空从第几秒开始"。
        /// 防守战排在 60s 之后时，波次时间不必改数据，只需要给一个 60 的偏移。
        /// </summary>
        public void ScheduleWaveAt(Wave wave, int side, int tileIndex, double offsetSeconds)
        {
            if (wave == null) return;
            _waves.Add(new WaveEntry
            {
                T = wave.T + Math.Max(offsetSeconds, 0.0),
                Side = side,
                Tile = tileIndex,
                Wave = wave,
            });
            SortWaves();
        }

        /// <summary>
        /// 按**部署线**（世界米）排一波敌人：不再依赖棋盘格子锚点。
        /// <paramref name="dirX"/> = 排队方向（向自家后方延伸，敌人 = +1）。
        /// </summary>
        public void ScheduleWaveAtLine(Wave wave, int side, double worldX, double worldZ, int dirX, double offsetSeconds)
        {
            if (wave == null) return;
            _waves.Add(new WaveEntry
            {
                T = wave.T + Math.Max(offsetSeconds, 0.0),
                Side = side,
                Wave = wave,
                AnchorX = worldX,
                AnchorZ = worldZ,
                DirX = dirX >= 0 ? 1 : -1,
                UseLineAnchor = true,
            });
            SortWaves();
        }

        private void SortWaves()
        {
            _waves.Sort((a, b) =>
            {
                int c = a.T.CompareTo(b.T);
                if (c != 0) return c;
                return a.Side.CompareTo(b.Side);
            });
        }

        // =================================================================
        // 指令（只接受小队 id）
        // =================================================================
        public bool OrderMove(int squadId, double worldX, double worldZ)
        {
            BattleUnit s = Find(squadId);
            if (s == null || !s.Alive) return false;
            var lane = _arena.WorldToLane(worldX, worldZ);
            s.Order = UnitOrder.Move;
            s.MoveTarget = -1;
            PlanPath(s, _route.ClampPoint(lane, s.Radius));
            return true;
        }

        public bool OrderAttackMove(int squadId, double worldX, double worldZ)
        {
            BattleUnit s = Find(squadId);
            if (s == null || !s.Alive) return false;
            var lane = _arena.WorldToLane(worldX, worldZ);
            s.Order = UnitOrder.AttackMove;
            s.MoveTarget = -1;
            PlanPath(s, _route.ClampPoint(lane, s.Radius));
            return true;
        }

        public bool OrderHold(int squadId)
        {
            BattleUnit s = Find(squadId);
            if (s == null || !s.Alive) return false;
            s.Order = UnitOrder.Hold;
            s.MoveTarget = -1;
            s.Path.Clear();
            s.PathIndex = 0;
            s.PathLength = 0.0;
            s.OrderX = s.X;
            s.OrderZ = s.Z;
            return true;
        }

        public bool OrderStop(int squadId)
        {
            BattleUnit s = Find(squadId);
            if (s == null || !s.Alive) return false;
            s.Order = UnitOrder.Stop;
            s.MoveTarget = -1;
            s.Path.Clear();
            s.PathIndex = 0;
            s.PathLength = 0.0;
            s.OrderX = s.X;
            s.OrderZ = s.Z;
            return true;
        }

        /// <summary>
        /// 直线行军（开阔战场专用）：不走脊线 A*，只在起点与终点之间放两个路点。
        /// 单轮死斗里双方都从部署线直接对冲，A* 的 1.26 m 走廊只会制造单列瓶颈。
        /// </summary>
        public bool OrderMarch(int squadId, double worldX, double worldZ)
        {
            BattleUnit s = Find(squadId);
            if (s == null || !s.Alive) return false;
            if (s.Static) return false;
            var lane = _arena.WorldToLane(worldX, worldZ);
            s.Order = UnitOrder.AttackMove;
            s.MoveTarget = -1;
            s.Path.Clear();
            s.PathIndex = 0;
            s.Path.Add(new Vec2((float)s.X, (float)s.Z));
            s.Path.Add(_route.ClampPoint(lane, s.Radius));
            s.PathLength = Dist(s.X, s.Z, s.Path[1].X, s.Path[1].Y);
            s.OrderX = s.Path[1].X;
            s.OrderZ = s.Path[1].Y;
            // 读数口径与 PlanPath 一致：直线行军的路径长度也要计入"平均路径/直线比"，
            // 否则推演报告里永远是 0（看起来像寻路没生效）。
            if (s.PathLength > 1e-6)
            {
                _stats.PlannedPathLength += s.PathLength;
                _stats.StraightLengthSum += s.PathLength;
                _stats.PathSamples += 1;
            }
            return true;
        }

        public bool OrderAttack(int squadId, int targetSquadId)
        {
            BattleUnit s = Find(squadId);
            BattleUnit t = Find(targetSquadId);
            if (s == null || !s.Alive || t == null || !t.Alive || t.Side == s.Side) return false;
            s.Order = UnitOrder.Attack;
            s.MoveTarget = t.Id;
            s.Path.Clear();
            s.PathIndex = 0;
            s.PathLength = 0.0;
            s.OrderX = t.X;
            s.OrderZ = t.Z;
            return true;
        }

        /// <summary>
        /// 玩家侧指令白名单 —— **2026-11-22 起是空的**。
        ///
        /// 玩家口径：「选中己方或敌人单位都不可操作，只显示它们的信息」。
        /// 于是集火也一起下线了：战斗里玩家只观察，推进 / 索敌 / 攻击全部由自动战斗负责。
        /// 其余指令（Move / AttackMove / Hold / Stop / Attack）仍然保留给 AI、波次与推演用，
        /// 只是**玩家拨不动** —— 拒绝发生在这一层，不在界面层假装禁用。
        /// </summary>
        public static bool IsPlayerMicroOrder(string order)
        {
            _ = order;
            return false;
        }

        /// <summary>玩家侧指令唯一入口：只接受 attack（集火），其它一律返回 0。</summary>
        public int OrderPlayerMany(IList<int> squadIds, string order, int targetSquadId)
        {
            if (!IsPlayerMicroOrder(order)) return 0;
            if (squadIds == null || squadIds.Count == 0) return 0;
            int ok = 0;
            for (int i = 0; i < squadIds.Count; i++)
            {
                BattleUnit s = Find(squadIds[i]);
                if (s == null || !s.Alive || s.Side != 0) continue;
                if (OrderAttack(s.Id, targetSquadId)) ok += 1;
            }
            return ok;
        }

        /// <summary>对一组小队下同一条指令（框选后的唯一入口）。</summary>
        public int OrderMany(IList<int> squadIds, string order, double worldX, double worldZ, int targetSquadId)
        {
            if (squadIds == null || squadIds.Count == 0) return 0;
            UnitOrder kind = UnitOrders.Parse(order);
            int ok = 0;
            for (int i = 0; i < squadIds.Count; i++)
            {
                bool r;
                switch (kind)
                {
                    case UnitOrder.Move: r = OrderMove(squadIds[i], worldX, worldZ); break;
                    case UnitOrder.AttackMove: r = OrderAttackMove(squadIds[i], worldX, worldZ); break;
                    case UnitOrder.Hold: r = OrderHold(squadIds[i]); break;
                    case UnitOrder.Stop: r = OrderStop(squadIds[i]); break;
                    case UnitOrder.Attack: r = OrderAttack(squadIds[i], targetSquadId); break;
                    default: r = false; break;
                }
                if (r) ok += 1;
            }
            return ok;
        }

        /// <summary>对一整边下达同一条指令（波次自动推进 / 推演用）。</summary>
        public int OrderSide(int side, string order, double worldX, double worldZ)
        {
            var ids = new List<int>();
            for (int i = 0; i < _units.Count; i++)
            {
                if (_units[i].Side == side && _units[i].Alive) ids.Add(_units[i].Id);
            }
            return OrderMany(ids, order, worldX, worldZ, -1);
        }

        public List<int> UnitIdsOfSide(int side)
        {
            var ids = new List<int>();
            for (int i = 0; i < _units.Count; i++)
            {
                if (_units[i].Side == side && _units[i].Alive) ids.Add(_units[i].Id);
            }
            return ids;
        }

        /// <summary>
        /// 按**走位线**取一方的单兵 id（"ranged" = 远程，"melee" = 近战）。
        /// 只用于自检/预设偏好，玩家拨不动。
        /// </summary>
        public List<int> UnitIdsOfLine(int side, string line)
        {
            var ids = new List<int>();
            bool wantRanged = string.Equals(line, "ranged", StringComparison.OrdinalIgnoreCase);
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit s = _units[i];
                if (s.Side != side || !s.Alive) continue;
                bool ranged = s.Def.AttackRange >= UnitDef.MeleeMaxRange;
                if (ranged == wantRanged) ids.Add(s.Id);
            }
            return ids;
        }

        /// <summary>调试/自检：读取一名单兵当前的脊线路径（lane 坐标）。</summary>
        public List<Vec2> DebugPath(int squadId)
        {
            BattleUnit s = Find(squadId);
            return s != null ? new List<Vec2>(s.Path) : new List<Vec2>();
        }

        public double DebugPathLength(int squadId)
        {
            BattleUnit s = Find(squadId);
            return s != null ? s.PathLength : 0.0;
        }

        // =================================================================
        // 选择（同样是队级）
        // =================================================================
        /// <summary>点选：命中一名单兵就选中它（side -1 = 不限）。</summary>
        public int PickUnit(double worldX, double worldZ, int side, double slackMeters = 0.4)
        {
            var lane = _arena.WorldToLane(worldX, worldZ);
            double slack = RtsUnits.ToUnits(Math.Max(slackMeters, 0.0));
            int best = -1;
            double bestD = double.MaxValue;
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit s = _units[i];
                if (!s.Alive || (side >= 0 && s.Side != side)) continue;
                double d = Dist(lane.X, lane.Y, s.X, s.Z);
                if (d > s.Radius + slack) continue;
                if (d < bestD)
                {
                    bestD = d;
                    best = s.Id;
                }
            }
            return best;
        }

        /// <summary>框选：单兵落在矩形内即入选（世界米）；选中只用于看信息，不下任何指令。</summary>
        public List<int> UnitsInRectWorld(double x0, double z0, double x1, double z1, int side)
        {
            double minX = Math.Min(x0, x1);
            double maxX = Math.Max(x0, x1);
            double minZ = Math.Min(z0, z1);
            double maxZ = Math.Max(z0, z1);
            var outIds = new List<int>();
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit s = _units[i];
                if (!s.Alive || (side >= 0 && s.Side != side)) continue;
                Vec2 w = _arena.LaneToWorld(s.X, s.Z);
                if (w.X < minX || w.X > maxX || w.Y < minZ || w.Y > maxZ) continue;
                outIds.Add(s.Id);
            }
            outIds.Sort();
            return outIds;
        }

        public bool IsAliveUnit(int squadId)
        {
            BattleUnit s = Find(squadId);
            return s != null && s.Alive;
        }

        // =================================================================
        // 推进
        // =================================================================
        public void Step(double dt)
        {
            if (_finished || dt <= 0.0) return;
            // 规划期：整个内核不动 —— 关闭单位间物理推挤，位置只由安全阵列区决定。
            if (PlanningMode) return;
            // 倍速只乘在"这一帧推进了多少模型时间"上；固定步长 Dt 与所有数值不动。
            //
            // BATON_1 §2.3：两道硬保护，杜绝"连点倍速/卡顿一帧把整场跑完"：
            //   ① 传入 delta 先截到 0.05s（与 UI 侧 minf(delta, 0.05) 同一口径）；
            //   ② 单帧最多补算 MaxTicksPerFrame(=6) 个 tick，超出的部分**丢弃**，
            //      绝不留下越滚越大的欠账（旧实现欠账会一直累积，表现为后半段突然飞快）。
            dt = Math.Min(dt, MaxStepDelta);
            _acc += dt * _timeScale;
            int guard = 0;
            while (_acc >= Dt - 1e-9 && !_finished && guard++ < MaxTicksPerFrame)
            {
                _acc -= Dt;
                Tick(Dt);
            }
            // 被上限截断后残留的欠账不许超过"一帧的补算量"，否则下一帧会连着补
            double cap = Dt * MaxTicksPerFrame;
            if (_acc > cap) _acc = cap;
        }

        /// <summary>无窗口推演：一次跑到 seconds（或基地被拆）。</summary>
        public BattleStats Run(double seconds)
        {
            _playerBaseHpMax = Math.Max(_playerBaseHpMax, _playerBaseHp);
            _enemyBaseHpMax = Math.Max(_enemyBaseHpMax, _enemyBaseHp);
            SpawnDueWaves(0.0);
            while (_time < seconds - Eps && !_finished)
            {
                Tick(Dt);
            }
            return _stats;
        }

        // =================================================================
        // 战前布阵（三段状态机的入口）
        // =================================================================
        /// <summary>
        /// 切进中立对战场景的**第 0 帧**调用：
        ///   ① 把所有还没出场的波次**一次性**落场（对手有多少出多少，不压缩）；
        ///   ② 敌我双方按确定性方阵站位（近战前排 / 远程后排、中轴向外对称、超宽折行）；
        ///   ③ 冻结全军（不推进模型时间、不移动、不索敌、不出手），开始倒计时。
        /// </summary>
        public void BeginFormation(double seconds = -1.0)
        {
            if (seconds < 0.0) seconds = _tuning != null ? _tuning.FormationSeconds : BattleTuning.DefaultFormationSeconds;
            SpawnAllPendingWaves();
            StageAllForBattle();
            _countdownTotal = Math.Max(seconds, 0.0);
            _countdownLeft = _countdownTotal;
            if (_countdownTotal <= Eps)
            {
                StartCombat();
                return;
            }
            _phase = BattlePhases.FormationCountdown;
            for (int i = 0; i < _units.Count; i++)
            {
                if (!_units[i].Alive) continue;
                _units[i].State = UnitStates.Hold;
                _units[i].StateAge = 0.0;
                _units[i].Moving = false;
            }
        }

        /// <summary>无头推演：跳过倒计时（100 局不必等 3 秒 × 100）。</summary>
        public void SkipCountdown()
        {
            if (_phase == BattlePhases.FormationCountdown) StartCombat();
        }

        /// <summary>倒计时归零那一帧：全军解冻 + 同步冲锋（同一帧下发，不许分批）。</summary>
        public void StartCombat()
        {
            _countdownLeft = 0.0;
            _phase = BattlePhases.CombatActive;
            // 注意：不能拿 Phase 当"是否已下发冲锋令"的哨兵 —— 战斗内核的默认阶段本来就是
            // combat_active（给不走布阵的旧路径用），那样 StartCombat 会立刻早退、全军原地不动。
            if (_started) return;
            _started = true;
            // 冲锋目标**保留各自的横向位置**：所有人朝同一个点走会把方阵挤成一条纵队
            // （那正是"一波一波冲、阵型散乱"的观感来源）。这里让每条纵列沿自己的 Z 平推，
            // 接敌时仍然是一条完整的横排。
            Battlefield bf = _arena.Level != null ? _arena.Level.Battlefield : new Battlefield();
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit s = _units[i];
                if (!s.Alive || s.Purged) continue;
                if (s.Static)
                {
                    OrderHold(s.Id);
                    continue;
                }
                double frontX = s.Side == 0 ? bf.DeployEnemy : bf.DeployPlayer;
                Vec2 goal = _arena.LaneToWorld(frontX, s.Z);
                OrderMarch(s.Id, goal.X, goal.Y);
            }
        }

        /// <summary>把所有还没出场的波次一次性落场（布阵阶段的第 ① 步）。</summary>
        public int SpawnAllPendingWaves()
        {
            int before = _units.Count;
            while (_nextWave < _waves.Count)
            {
                WaveEntry w = _waves[_nextWave];
                _nextWave += 1;
                SpawnWave(w);
            }
            return _units.Count - before;
        }

        /// <summary>敌我双方各摆一次确定性方阵（部署线取关卡 battlefield）。</summary>
        public void StageAllForBattle()
        {
            Battlefield bf = _arena.Level != null ? _arena.Level.Battlefield : new Battlefield();
            int files = FormationPlan.FilesForWidth(bf.Width, bf.Edge, _tuning.FilePitch, _tuning.MaxFiles);
            StageSideLane(0, bf.DeployPlayer, -1, files);
            StageSideLane(1, bf.DeployEnemy, 1, files);
        }

        private void Tick(double dt)
        {
            // 布阵倒计时：**只推进倒计时**。模型时间不动、位置不动、索敌/出手全不跑。
            if (_phase == BattlePhases.FormationCountdown)
            {
                _countdownLeft -= dt;
                if (_countdownLeft <= Eps) StartCombat();
                else UpdateStates(0.0);
                return;
            }
            if (_phase == BattlePhases.CombatSettlement) return;

            _time += dt;
            SpawnDueWaves(_time);
            UpdateControl(dt);

            IndexCrowd();
            UpdateOrders(dt);
            ResolveSeparation();
            UpdateAttacks(dt);
            // §2.1：这一帧刚被打死的目标，当帧就让追击者换人 —— 不留到下一 tick 才回头。
            ReacquireDeadTargets();
            UpdateShots(dt);
            UpdateRegen(dt);
            Cleanup();
            UpdateStats(dt);
            UpdateStates(dt);
            CheckAnnihilation();
            CheckTimeLimit();
            // 2026-11-24：基地血量不再由战场逐 tick 抽取；
            // 60 秒后由 RoundResolver 按幸存者 pop_weight 一次性结算。
            // 2026-12-11 BATON_E：60 秒到点且双方都还有人 → 僵持平局（见 CheckTimeLimit）。
        }

        /// <summary>
        /// 单兵状态机（**表现层唯一动画来源**）：dead &gt; fight &gt; march &gt; hold。
        /// `Moving` 用"本 tick 真的挪了 1 cm 以上"判定 —— 不用"有路径"，
        /// 因为被挤在原地推不动的单位有路径但没位移，播走路动画就是滑步。
        /// </summary>
        private void UpdateStates(double dt)
        {
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit s = _units[i];
                double moved = Dist(s.X, s.Z, s.LastX, s.LastZ);
                s.Moving = moved > 1.0;
                s.LastX = s.X;
                s.LastZ = s.Z;

                string next;
                if (!s.WasAlive) next = UnitStates.Dead;
                else if (s.Engaged) next = UnitStates.Fight;
                else if (s.WantsMove || s.Moving) next = UnitStates.March;
                else next = UnitStates.Hold;

                if (!string.Equals(s.State, next, StringComparison.Ordinal))
                {
                    s.State = next;
                    s.StateAge = 0.0;
                }
                else
                {
                    s.StateAge += dt;
                }
            }
        }

        /// <summary>
        /// 一方**连人带塔**全被清光才收场：
        ///   · 我方清场 → 立即结束（后面还有没有敌方波次都不影响结果）；
        ///   · 敌方清场 → 必须等**所有波次都已出场**，否则会把"下一波还没来"误判成胜利。
        ///
        /// 2026-12-05 BATON_4（P0 修复）：撤掉 BATON_03A 的「塔不算存活」特例。
        /// 旧逻辑在"场上只剩塔、没有非塔士兵"时直接判负 —— 玩家明明还有 2 座活塔，
        /// 却被当成 0 人清场，敌人顺势扣本体血，直接违背"防御塔 = 实体化格挡"。
        /// 新铁律：**任何 hp&gt;0 的实体（含 `is_tower`）都算这一方"还有人在场"**，
        /// 战斗必须打到一方连塔都没了、或 60 秒超时；塔的伤害豁免只发生在结算层
        /// （<see cref="SurvivorBaseDamage"/> 跳过塔），不发生在"是否被清场"的判定里。
        /// </summary>
        private void CheckAnnihilation()
        {
            if (_finished) return;
            if (_phase != BattlePhases.CombatActive) return;
            if (AliveEntities(0) == 0)
            {
                _outcome = "lose";
                _finished = true;
                return;
            }
            if (_nextWave >= _waves.Count && AliveEntities(1) == 0)
            {
                _outcome = "win";
                _finished = true;
            }
        }

        /// <summary>某一方还站着的实体数（**含防御塔**）—— "是否被清场"的唯一判据。</summary>
        public int AliveEntities(int side)
        {
            int n = 0;
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit s = _units[i];
                if (!s.Alive || s.Purged || s.Side != side) continue;
                n += 1;
            }
            return n;
        }

        /// <summary>某一方还站着的防御塔座数（自检/复盘读它，不进结算伤害）。</summary>
        public int AliveTowers(int side)
        {
            int n = 0;
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit s = _units[i];
                if (!s.Alive || s.Purged || s.Side != side) continue;
                if (s.Def != null && s.Def.IsTower) n += 1;
            }
            return n;
        }

        /// <summary>
        /// 60 秒硬上限（BATON_E 2026-12-11：狂暴段下线后的唯一时间收场）。
        ///
        /// 规则（唯一实现）：
        ///   · 到点时**双方都还有活着的实体（含塔）** → 僵持平局 `Draw`：
        ///     0 光点、0 本体血、0 结算伤害，回规划继续下一轮；
        ///   · 到点时只有一方还有实体（另一方连塔都没了）→ 按常规清场判胜负
        ///     （`CheckAnnihilation` 会先一步收场，这里只兜"波次未出完"的边角）。
        /// 这里**不改任何数值**，只是把"时间到"翻译成规则结论。
        /// </summary>
        private void CheckTimeLimit()
        {
            if (_finished) return;
            if (_phase != BattlePhases.CombatActive) return;
            if (_timeLimit <= 0.0) return;
            if (_time + Eps < _timeLimit) return;

            bool playerHolds = AliveEntities(0) > 0;
            bool enemyHolds = AliveEntities(1) > 0;
            if (playerHolds && enemyHolds)
            {
                _draw = true;
                _outcome = BattleOutcomes.Draw;
                _finished = true;
                return;
            }
            // 一方已经空了：仍然走清场口径，不制造"空局平局"。
            _outcome = playerHolds ? BattleOutcomes.Win : BattleOutcomes.Lose;
            _finished = true;
        }

        /// <summary>
        /// 45 秒狂暴：**已于 2026-12-11 BATON_E 物理下线**。
        /// 运行期不再有任何"攻速×N / 护甲归零"的加速段；60 秒到点走 <see cref="CheckTimeLimit"/>。
        /// </summary>

        // =================================================================
        // 控制态推进（BATON_E 五层矩阵）
        // =================================================================
        /// <summary>
        /// 每 tick 推进一次控制态：到点回收实例、把 `untargetable` 同步到最热路径的缓存位。
        ///
        /// 为什么单独一段：索敌（<see cref="CanTarget"/>）读的是 <see cref="BattleUnit.Untargetable"/>
        /// 这个布尔，而它的真源是 <see cref="ControlState.Instances"/> —— 只在这里同步一次，
        /// 避免每帧给每个单位做一次字符串扫描。
        /// </summary>
        private void UpdateControl(double dt)
        {
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit s = _units[i];
                if (!s.Alive) continue;
                s.Control.Tick(dt);
                s.Untargetable = s.Control.Untargetable;
                // 技能冷却/持续/蓄势：`movingFast` = 上一 tick 真的在移动（铁骑蓄势 = 连续移动口径，无高速阈值）。
                if (s.Skills != null)
                {
                    bool movingFast = s.Moving && s.Speed > 1e-9 && !s.Control.MovementBlocked;
                    s.Skills.Tick(dt, movingFast);
                }
            }
        }

        // =================================================================
        // 指令 → 移动
        // =================================================================
        // 桶按出生序填充，合并后按编号处理。
        private readonly Dictionary<(int,int),List<BattleUnit>> _grid = new();
        private readonly List<BattleUnit> _near = new();
        private double _cell;
        private (int,int) Cell(BattleUnit u) => ((int)Math.Floor(u.X/_cell),(int)Math.Floor(u.Z/_cell));

        private void IndexCrowd()
        {
            foreach (var bucket in _grid.Values) bucket.Clear();
            _cell = 1;
            foreach (var u in _units)
            {
                u.Load = 0;
                if (!u.Alive) continue;
                if (u.Static) { u.X = u.SpawnX; u.Z = u.SpawnZ; }
                u.StepX = u.X;
                u.StepZ = u.Z;
                _cell = Math.Max(_cell, u.ContactRadius * 2.5);
            }
            foreach (var u in _units)
            {
                if (!u.Alive) continue;
                var key = Cell(u);
                if (!_grid.TryGetValue(key,out var bucket)) _grid[key] = bucket = new();
                bucket.Add(u);
                if (!u.Static && !u.Def.Projectile && u.MoveTarget >= 0 && Find(u.MoveTarget) is BattleUnit target)
                    target.Load++;
            }
        }

        private void Gather(BattleUnit u)
        {
            _near.Clear();
            var (x,z) = Cell(u);
            for (int i=x-2;i<=x+2;i++)
                for (int j=z-2;j<=z+2;j++)
                    if (_grid.TryGetValue((i,j),out var bucket))
                        foreach (var v in bucket)
                            if (v!=u && v.Side==u.Side && Dist(u.X,u.Z,v.X,v.Z)<2.2*(u.ContactRadius+v.ContactRadius))
                                _near.Add(v);
            _near.Sort((a,b)=>a.Id.CompareTo(b.Id));
        }

        private void SeekLane(BattleUnit u, double detect)
        {
            if (u.Def.Projectile || u.Locked || (--u.SeekTicks>0 && u.MoveTarget>=0)) return;
            double best = double.MaxValue;
            BattleUnit chosen = null;
            double r = Math.Max(u.ContactRadius,1);
            foreach (var v in _units)
            {
                if (!CanTarget(u,v)) continue;
                double d = Dist(u.X,u.Z,v.X,v.Z);
                if (d>detect || d<Eps) continue;
                int cap = Math.Max(1,(int)(Math.PI*(v.ContactRadius+r)/(2*r)));
                int blocked = 0;
                foreach (var a in _near)
                    if (((a.X-u.X)*(v.X-u.X)+(a.Z-u.Z)*(v.Z-u.Z)) >
                        0.8*d*Dist(a.X,a.Z,u.X,u.Z)) blocked++;
                bool intercept = UnitCategories.IsGuard(v.Def) && Math.Abs(v.Z-u.Z)<v.ContactRadius+2*r;
                double score = d + r*(Math.Max(0,v.Load-cap) + blocked*0.7 - (intercept ? 3 : 0));
                if (score<best) { best=score; chosen=v; }
            }
            if (chosen==null) return;
            if (Find(u.MoveTarget) is BattleUnit prev && prev.Load>0) prev.Load--;
            u.MoveTarget=chosen.Id;
            chosen.Load++;
            u.SeekTicks=12;
        }

        private void Steer(BattleUnit u, ref double x, ref double z, double step)
        {
            BattleUnit blocker=null;
            double nearest=double.MaxValue;
            int left=0,right=0;
            foreach (var a in _near)
            {
                double dx=a.X-u.X, dz=a.Z-u.Z, d=Dist(a.X,a.Z,u.X,u.Z);
                if (x*dz-z*dx>0) left++; else right++;
                if ((!a.Static && !a.Engaged && u.StuckTicks==0) || d>=nearest ||
                    x*dx+z*dz<=0 || Math.Abs(x*dz-z*dx)>step*(u.ContactRadius+a.ContactRadius)) continue;
                blocker=a;
                nearest=d;
            }
            if (blocker==null || nearest<Eps) return;
            if (u.FlankTicks<=0)
            {
                double clearLeft=Math.Min(x>0?_arena.MaxY-u.Z:u.Z-_arena.MinY,z>0?u.X-_arena.MinX:_arena.MaxX-u.X);
                double clearRight=Math.Min(x>0?u.Z-_arena.MinY:_arena.MaxY-u.Z,z>0?_arena.MaxX-u.X:u.X-_arena.MinX);
                double bias=right-left + (Math.Min(clearLeft,_cell)-Math.Min(clearRight,_cell))/_cell;
                u.EscapeSide=Math.Abs(bias)>Eps ? Math.Sign(bias) : ((u.Id&1)==0 ? 1 : -1);
                u.FlankTicks=15;
            }
            double gain=(blocker.Static?1.65:1.1)+Math.Min(2,u.StuckTicks*0.12);
            double tangent=step*u.EscapeSide*gain/nearest;
            x-=(blocker.Z-u.Z)*tangent;
            z+=(blocker.X-u.X)*tangent;
        }

        private void UpdateOrders(double dt)
        {
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit s = _units[i];
                if (!s.Alive) continue;
                s.Age += dt;

                // §2.1：移动/转向**之前**先校验目标还有效；死了就这一帧换人并清干净旧轨迹。
                ReacquireFor(s);

                // BATON_E：冲锋（位移类主动技能）优先接管这一 tick 的移动与落地。
                if (!s.Static)
                {
                    Gather(s);
                    if (s.FlankTicks>0) s.FlankTicks--;
                    if (UpdateCharge(s, dt)) continue;
                }

                // Phase 1：先算"够不够得着"，再决定动不动。
                // hasFire = 实际开火线（R+4）；hasLock = 免推挤的滞回线（R+12）。
                // Locked 只对"正在追打"的 Attack/AttackMove 生效；Hold 靠 invMass=0.15 抗推。
                bool hasFire = HasTargetInRange(s, s.MaxRange + RangeSlack);
                bool hasLock = HasTargetInRange(s, s.MaxRange + RangeSlack + LockSlack);
                bool canLock = s.Order == UnitOrder.Attack || s.Order == UnitOrder.AttackMove;
                s.Engaged = hasFire || (s.Engaged && hasLock);
                // 质量锁定只认"真的够得着"（R+4）；R+12 只用于表现滞回。
                // 否则单位会停在 99~107 的锁定带里：有攻击态、却永远不进开火线。
                s.Locked = canLock && hasFire;
                double standOff = s.MaxRange * _tuning.StandOffRatio;

                // 静止塔：不移动、不追，只靠 UpdateAttacks 自动开火。
                if (s.Static)
                {
                    s.WantsMove = false;
                    continue;
                }

                switch (s.Order)
                {
                    case UnitOrder.Attack:
                    {
                        if (s.MoveTarget < 0) { s.Order = UnitOrder.Hold; s.WantsMove = false; break; }
                        BattleUnit t = Find(s.MoveTarget);
                        if (t == null || !t.Alive) { s.Order = UnitOrder.Hold; s.WantsMove = false; break; }
                        s.WantsMove = !s.Locked && !s.Control.MovementBlocked;
                        if (!s.Locked) MoveToward(s, t.X, t.Z, dt, standOff + TargetPad(t));
                        s.OrderX = t.X;
                        s.OrderZ = t.Z;
                        break;
                    }
                    case UnitOrder.AttackMove:
                    {
                        double detect = Math.Max(DetectRadius, s.MaxRange * 1.6);
                        SeekLane(s, detect);
                        if (s.MoveTarget < 0)
                        {
                            int near = NearestEnemyUnit(s, detect);
                            if (near >= 0) s.MoveTarget = near;
                        }
                        if (s.MoveTarget >= 0)
                        {
                            BattleUnit t = Find(s.MoveTarget);
                            if (t != null && t.Alive)
                            {
                                // 牵引绳：追出索敌圈就放弃，回去继续走脊线（否则会被远程风筝到天边）
                                double leash = detect * 1.25;
                                if (Dist(s.X, s.Z, t.X, t.Z) > leash)
                                {
                                    s.MoveTarget = -1;
                                }
                                else
                                {
                                    s.WantsMove = !s.Locked && !s.Control.MovementBlocked;
                                    if (!s.Locked) MoveToward(s, t.X, t.Z, dt, standOff + TargetPad(t));
                                    break;
                                }
                            }
                            else s.MoveTarget = -1;
                        }
                        s.WantsMove = !s.Locked && !s.Control.MovementBlocked;
                        if (!s.Locked) FollowPath(s, dt);
                        break;
                    }
                    case UnitOrder.Move:
                    {
                        s.WantsMove = !s.Locked && !s.Control.MovementBlocked;
                        if (!s.Locked) FollowPath(s, dt);
                        break;
                    }
                    case UnitOrder.Hold:
                    case UnitOrder.Stop:
                    default:
                    {
                        s.WantsMove = false;
                        // 驻守/待机（2026-12-04 BATON_04）：**全图自动索敌**。
                        //
                        // 旧口径只在 `max(500, R×1.25)` 的圈里找目标、且找到也不许移动，
                        // 于是行军到路点（FollowPath → Hold）的部队会停在原地：
                        //   · 圈外的塔（defend 意图立起来的 is_tower）永远够不着 → 每局拆塔 0 座；
                        //   · 圈内但出了开火线的目标，也只站着不靠近 → 60 秒空转到超时。
                        // 新不变式：**场上只要还有活着的敌对实体（含塔），移动单位就不许原地待命**。
                        // 够得着就站着打（远程不主动贴脸），够不着就转 Attack 追过去。
                        if (s.MoveTarget >= 0)
                        {
                            BattleUnit cur = Find(s.MoveTarget);
                            if (cur == null || !cur.Alive) s.MoveTarget = -1;
                        }
                        if (s.MoveTarget < 0)
                        {
                            double detect = Math.Max(HoldDetectMin, s.MaxRange * 1.25);
                            int near = NearestEnemyUnit(s, detect);
                            if (near < 0) near = NearestHostileGlobal(s);
                            if (near >= 0) s.MoveTarget = near;
                        }
                        if (s.MoveTarget >= 0)
                        {
                            BattleUnit t = Find(s.MoveTarget);
                            if (t != null && t.Alive &&
                                Dist(s.X, s.Z, t.X, t.Z) > s.MaxRange + RangeSlack + TargetPad(t))
                            {
                                // 出了开火线：转入追击。下一个 tick 由 Attack 分支推着走。
                                s.Order = UnitOrder.Attack;
                            }
                        }
                        break;
                    }
                }

                // §2.2.3 卡位脱困：想走但 0.4 秒内几乎没挪窝 → 给 0.25 秒确定性侧移。
                // 方向按 id 奇偶分流：同一片人墙里的人各往两边错开，不会整排同步死锁。
                // 只认"想走且没锁定"的单位 —— 原地对砍不算卡位。
                if (s.Escape > 0.0) s.Escape = Math.Max(0.0, s.Escape - dt);
                if (s.WantsMove && !s.Locked)
                {
                    s.StuckTimer += dt;
                    if (s.StuckTimer >= StuckWindow)
                    {
                        if (Dist(s.X, s.Z, s.StuckX, s.StuckZ) < 0.22 * s.Speed * s.StuckTimer)
                        {
                            s.Escape = StuckEscapeSeconds;
                            s.StuckTicks += (int)Math.Round(s.StuckTimer / dt);
                            s.SeekTicks = 0;
                        }
                        else s.StuckTicks = 0;
                        s.StuckTimer = 0.0;
                        s.StuckX = s.X;
                        s.StuckZ = s.Z;
                    }
                }
                else
                {
                    s.StuckTimer = 0.0;
                    s.StuckX = s.X;
                    s.StuckZ = s.Z;
                }

                // 面向目标：射程内优先看敌人，6° 死区与转速在 TurnToward 里。
                if (s.Engaged && s.MoveTarget >= 0)
                {
                    BattleUnit t = Find(s.MoveTarget);
                    if (t != null && t.Alive)
                        TurnToward(s, Math.Atan2(t.Z - s.Z, t.X - s.X), dt);
                }
            }
        }

        /// <summary>
        /// **冲锋**（骑士 2★「冲锋」，`targeted_charge`）：位移类主动技能的完整执行期。
        ///
        /// 规则：
        ///   · 朝目标加速突进（速度按经过时间线性爬升，上限 2×）；
        ///   · 撞进开火线 → 按**正式攻击伤害规则**结算（护甲 / 克制 / 状态都算），
        ///     额外 +bonus_flat 点攻击，并挂上控制效果（击晕 2s 来自数据表）；
        ///     叠「铁骑」蓄势时这一击 ×2，且只在这一刻消费一次；
        ///   · 被打断（硬控 / 沉默 / 定身 / 目标消失）→ 由控制矩阵把槽送进满 CD，这里只负责退出。
        ///
        /// 返回 true = 这一 tick 的移动/出手已被冲锋接管（调用方跳过常规指令分支）。
        /// </summary>
        private bool UpdateCharge(BattleUnit s, double dt)
        {
            if (s.Skills == null || s.Static) return false;

            if (s.Charging)
            {
                SkillSlot slot = s.ChargeSlot;
                BattleUnit t = Find(s.ChargeTargetId);
                if (slot == null || !slot.Active)
                {
                    // 被控制打断：控制矩阵已经写好满 CD，这里只退出。
                    s.Charging = false;
                    s.ChargeTargetId = -1;
                    s.ChargeSlot = null;
                    return true;
                }
                if (t == null || !t.Alive || !CanTarget(s, t))
                {
                    s.Charging = false;
                    s.ChargeTargetId = -1;
                    s.ChargeSlot = null;
                    s.Skills.FinishCharge(slot);
                    return true;
                }

                s.ChargeElapsed += dt;
                double ramp = 1.0 + Math.Min(s.ChargeElapsed / Math.Max(slot.Atom.Duration, 1e-6), 1.0);
                double d = Dist(s.X, s.Z, t.X, t.Z);
                double hitAt = s.MaxRange + RangeSlack + TargetPad(t);
                if (d <= hitAt + 4.0)
                {
                    // KNIGHT_01：撞击走**同一条**正式伤害公式（护甲 / 克制 / 状态都算），
                    // bonus_flat 作为「额外攻击点」在护甲前加入；蓄势 ×2 只在这一次兑现时消费。
                    bool impact = ComputeHit(s, t, slot.Atom.ChargeBonusFlat,
                        out DamageBreakdown br, out StatusAggregate _);
                    if (impact && br.Hit)
                    {
                        ApplyDamage(s, t, br.Damage, br.Feedback);
                        s.Skills.ConsumePendingMult();
                    }
                    ApplySkillControls(s, slot, t);
                    s.Skills.FinishCharge(slot);
                    s.Charging = false;
                    s.ChargeTargetId = -1;
                    s.ChargeSlot = null;
                    s.Cd = Math.Max(s.Cd, slot.Atom.Cooldown);
                    return true;
                }
                MoveToward(s, t.X, t.Z, dt, hitAt, ramp);
                return true;
            }

            SkillSlot ready = s.Skills.ReadyCharge();
            if (ready == null) return false;
            if (!s.Control.CanCastMovement(ready.Atom.CanBeSilenced)) return false;
            int tid = PickChargeTarget(s, ready);
            if (tid < 0) return false;
            s.Charging = true;
            s.ChargeTargetId = tid;
            s.ChargeElapsed = 0.0;
            s.ChargeSlot = ready;
            ready.Active = true;
            ready.ActiveLeft = Math.Max(ready.Atom.Duration, 0.5);
            return true;
        }

        /// <summary>
        /// **冲锋目标规则**（唯一实现）：
        ///   · 第 1 次施放（`cast_count == 0`）→ 当前锁定目标；没有就取最近的合法敌人；
        ///   · 第 2 次起 → 合法敌人里 **pop_weight 最大**，同权取 **current_hp 最低**（绝对值），
        ///     再同血取**距离最近**（id 作最终稳定序）。
        /// </summary>
        private int PickChargeTarget(BattleUnit s, SkillSlot slot)
        {
            if (slot.CastCount == 0)
            {
                if (s.AttackTarget >= 0)
                {
                    BattleUnit cur = Find(s.AttackTarget);
                    if (cur != null && CanTarget(s, cur)) return cur.Id;
                }
                if (s.MoveTarget >= 0)
                {
                    BattleUnit cur = Find(s.MoveTarget);
                    if (cur != null && CanTarget(s, cur)) return cur.Id;
                }
                return NearestHostileGlobal(s);
            }

            int best = -1;
            double bestPop = -1.0;
            double bestHp = double.MaxValue;
            double bestDist = double.MaxValue;
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit o = _units[i];
                if (!CanTarget(s, o)) continue;
                double pop = o.Def.PopWeightOf(o.Star);
                double hp = Math.Max(o.Hp, 0.0);
                double dist = Dist(s.X, s.Z, o.X, o.Z);
                bool better;
                if (pop > bestPop + 1e-9) better = true;
                else if (pop < bestPop - 1e-9) better = false;
                else if (hp < bestHp - 1e-9) better = true;
                else if (hp > bestHp + 1e-9) better = false;
                else if (dist < bestDist - 1e-9) better = true;
                else if (Math.Abs(dist - bestDist) <= 1e-9 && o.Id < best) better = true;
                else better = false;
                if (!better) continue;
                best = o.Id;
                bestPop = pop;
                bestHp = hp;
                bestDist = dist;
            }
            return best;
        }

        /// <summary>
        /// §2.1 杀敌当帧重索敌（唯一实现）。
        ///
        /// 旧行为：目标死掉以后，单位还会按**上一帧画好的路径/目的地**继续冲一截 ——
        /// 远程把近战正前方那个目标点掉时最明显：面前已经没人，兵还往前走一段才掉头。
        ///
        /// 新不变式：目标失效的那一刻（同一个 tick 内）就把这条追击关系彻底作废：
        ///   · `MoveTarget` / `AttackTarget` 清空；
        ///   · 旧路径点、旧 OrderX/OrderZ、卡位计时一起归零（本内核没有速度矢量，
        ///     所谓"过冲惯性"就是这三样东西）；
        ///   · 立刻做一次**全图**就近重索敌（存活的敌塔与非塔单位都是合法目标）。
        /// AttackMove 例外：它的路径是行军路线而不是追击路线，只丢目标、不改道。
        /// </summary>
        private void ReacquireFor(BattleUnit s)
        {
            if (s.AttackTarget >= 0)
            {
                BattleUnit ta = Find(s.AttackTarget);
                if (ta == null || !ta.Alive || ta.Purged) s.AttackTarget = -1;
            }
            if (s.MoveTarget < 0) return;
            BattleUnit t = Find(s.MoveTarget);
            if (t != null && t.Alive && !t.Purged) return;

            s.MoveTarget = -1;
            if (s.Order == UnitOrder.AttackMove)
            {
                // 行军路线保留；只在局部圈里重新挑一个目标（与 AttackMove 分支同一口径）
                int nm = NearestEnemyUnit(s, Math.Max(DetectRadius, s.MaxRange * 1.6));
                if (nm >= 0) s.MoveTarget = nm;
                return;
            }
            if (s.Order == UnitOrder.Move)
            {
                // 纯走位指令：目标死亡与它无关，路径照走
                return;
            }

            bool wasPursuit = s.Order == UnitOrder.Attack;
            s.Path.Clear();
            s.PathIndex = 0;
            s.PathLength = 0.0;
            s.OrderX = s.X;
            s.OrderZ = s.Z;
            s.StuckTimer = 0.0;
            s.StuckX = s.X;
            s.StuckZ = s.Z;
            s.Escape = 0.0;

            int near = NearestHostileGlobal(s);
            if (near >= 0) s.MoveTarget = near;
            else if (wasPursuit) s.Order = UnitOrder.Hold;
        }

        /// <summary>整表跑一遍 §2.1（每 tick 在出手结算之后调用一次）。</summary>
        private void ReacquireDeadTargets()
        {
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit s = _units[i];
                if (!s.Alive || s.Static) continue;
                ReacquireFor(s);
            }
        }

        /// <summary>给定半径内是否有活着的敌人 —— 开火判定与锁定滞回共用这一个扫描。</summary>
        private bool HasTargetInRange(BattleUnit s, double range)
        {
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit o = _units[i];
                if (!CanTarget(s, o)) continue;
                // 防御塔是大体积实体：射程按"边缘到边缘"量，否则近战永远够不着塔心。
                double r = range + TargetPad(o);
                double dx = o.X - s.X;
                double dz = o.Z - s.Z;
                if (dx * dx + dz * dz <= r * r) return true;
            }
            return false;
        }

        /// <summary>
        /// **能不能把这具实体当作敌方目标**（唯一实现，2026-12-11 BATON_E）。
        ///
        /// 三层闸：
        ///   ① 活着且未被清场；
        ///   ② 不在 `untargetable`（无法选中：连压制都不能选它）；
        ///   ③ 攻击面命中 —— 近战只打 ground、远程/塔打 ground+air、
        ///      `attack_plane_override` 按数据写死（例：联盟攻城车只打 ground）。
        /// 索敌/开火/驻守兜底全部走这里，禁止各处再写一遍。
        /// </summary>
        private static bool CanTarget(BattleUnit s, BattleUnit o)
        {
            if (s == null || o == null) return false;
            if (!o.Alive || o.Purged) return false;
            if (o.Side == s.Side) return false;
            if (o.Untargetable) return false;
            return TagMath.CanAttackPlane(s.Def, o.Def);
        }

        /// <summary>
        /// 目标实体的额外停火半径（游戏数值）：只有防御塔非 0（= 它的占地半径）。
        ///
        /// 没有这一项时，近战会按"到塔心 0.92×射程"停下 —— 恰好站进塔身模型里（穿模），
        /// 而且因为开火线按塔心算，视觉上像在塔内部砍空气。加上它以后，近战沿塔基外圈列阵。
        /// </summary>
        internal static double TargetPad(BattleUnit t)
        {
            if (t == null || t.Def == null || !t.Def.IsTower) return 0.0;
            return t.Def.FootprintRadius > 0.0 ? t.Def.FootprintRadius : 0.0;
        }

        private void FollowPath(BattleUnit s, double dt)
        {
            if (s.Path.Count == 0)
            {
                s.Order = UnitOrder.Hold;
                return;
            }
            if (s.PathIndex < 0) s.PathIndex = 0;
            if (s.PathIndex >= s.Path.Count) s.PathIndex = s.Path.Count - 1;

            double reach = Math.Max(s.Radius * 0.55, 45.0);
            Vec2 wp = s.Path[s.PathIndex];
            double d = Dist(s.X, s.Z, wp.X, wp.Y);
            int guard = 0;
            while (d <= reach && s.PathIndex < s.Path.Count - 1 && guard++ < 64)
            {
                s.PathIndex += 1;
                wp = s.Path[s.PathIndex];
                d = Dist(s.X, s.Z, wp.X, wp.Y);
            }
            if (s.PathIndex >= s.Path.Count - 1 && d <= reach)
            {
                s.Order = UnitOrder.Hold;
                s.WantsMove = false;
                s.OrderX = s.X;
                s.OrderZ = s.Z;
                return;
            }
            MoveToward(s, wp.X, wp.Y, dt);
        }

        /// <summary>
        /// 朝目标点走一步。
        /// <paramref name="stopDistance"/> = 停火线（打单位时传 0.92R；走路/追路径传 0）。
        /// 关键：步长裁到"剩余到停火线的距离"，**永不超过**，所以不会在射程边界上反复进出。
        /// 另外，任何一步都不许跨进别人（敌/友/塔）的硬核；被挡住时只保留切向分量。
        ///
        /// BATON_1 §2.2：这里补两层"绕过而不是死顶"的引导（都是位置级，不改任何单位数值）：
        ///   ① 脱困：<see cref="BattleUnit.Escape"/> 生效时叠一条按 id 奇偶分流的侧移；
        ///   ② 滑步：法向分量被完全吃掉（正对塔/人墙）时，补一条朝目标那一侧的切线。
        /// </summary>
        private void MoveToward(BattleUnit s, double tx, double tz, double dt, double stopDistance = 0.0,
            double speedScale = 1.0)
        {
            // BATON_E 控制矩阵：定身 / 硬控 / 压制 / 减速到 0 一律不移动（不做除法，也不发 NaN）。
            if (s.Static || s.Control.MovementBlocked) return;
            double dx = tx - s.X;
            double dz = tz - s.Z;
            double d = Math.Sqrt(dx * dx + dz * dz);
            if (d <= stopDistance + 0.5) return;
            double speed = s.Speed * s.Control.SafeMoveMult * (speedScale > 0.0 ? speedScale : 1.0);
            if (speed <= 0.0) return;
            double step = Math.Min(d - stopDistance, speed * dt);
            if (step <= 0.0) return;
            double stepX = dx / d * step;
            double stepZ = dz / d * step;

            // ① 脱困侧移：目标方向的左法线 × 确定性符号。
            // 不加这一条时，一整排人同时被同一个障碍挡住会保持完全对称，谁都不让谁。
            Steer(s, ref stepX, ref stepZ, step);
            if (s.Escape > 0.0)
            {
                double ex = -dz / d;
                double ez = dx / d;
                stepX += ex * step * StuckEscapeRatio * (double)s.EscapeSide;
                stepZ += ez * step * StuckEscapeRatio * (double)s.EscapeSide;
            }

            // 硬核阻挡：不许一步跨进任何单位的硬核。
            // 注意：这里**不再只挡敌人、也不再只挡 1.65 倍身位** —— 那是"近战够不着"的根因。
            // 顺带记下"挡得最狠"的那条法线，供下面的切线滑步选边。
            double blocked = 0.0;
            double bnX = 0.0;
            double bnZ = 0.0;
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit o = _units[i];
                if (o == s || !o.Alive) continue;
                // 只挡敌人：友军交给分离去挤。若连友军也挡，后排会被前排堵死在同一条路径点上。
                if (o.Side == s.Side && !o.Static) continue;
                double ex = s.X - o.X;
                double ez = s.Z - o.Z;
                double ed = Math.Sqrt(ex * ex + ez * ez);
                if (ed < 1e-6) continue;
                double hardCore = (s.ContactRadius + o.ContactRadius) * _tuning.HardCoreFactor;
                double afterX = s.X + stepX;
                double afterZ = s.Z + stepZ;
                double ad = Dist(afterX, afterZ, o.X, o.Z);
                if (ad >= hardCore || ad >= ed) continue;
                double nx = ex / ed;
                double nz = ez / ed;
                double dot = stepX * nx + stepZ * nz;
                if (dot < 0.0)
                {
                    stepX -= nx * dot;
                    stepZ -= nz * dot;
                    blocked += -dot;
                    bnX = nx;
                    bnZ = nz;
                }
            }

            // ② 切线滑步：正对障碍时法向被吃干净，投影后几乎不剩位移 —— 这正是
            // "顶着塔原地站住"的形态。补一条沿障碍圆、朝目标那一侧的切向分量，
            // 近战就会自然沿着塔基绕过去，而不是原地死顶。
            double afterLen = Math.Sqrt(stepX * stepX + stepZ * stepZ);
            if (blocked > 1e-6 && afterLen < step * 0.4)
            {
                double t1x = -bnZ;
                double t1z = bnX;
                double side = (t1x * dx + t1z * dz) >= 0.0 ? 1.0 : -1.0;
                double push = step * 0.85;
                stepX += t1x * side * push;
                stepZ += t1z * side * push;
            }

            double moved = Math.Sqrt(stepX * stepX + stepZ * stepZ);
            if (moved > step)
            {
                stepX *= step/moved;
                stepZ *= step/moved;
                moved = step;
            }
            s.X += stepX;
            s.Z += stepZ;
            s.Travelled += moved;
            _stats.ActualTravelled += moved;
            // 微小残余步长（< 2 cm）不驱动朝向，避免"原地抖头"。
            if (moved > 1.5)
            {
                double want = Math.Atan2(stepZ, stepX);
                TurnToward(s, want, dt);
            }
            ClampSquad(s);
        }

        private void TurnToward(BattleUnit s, double want, double dt)
        {
            double diff = NormalizeAngle(want - s.Heading);
            double dead = _tuning.FacingDeadzoneDeg * Math.PI / 180.0;
            // 6° 死区：差值在死区内完全不转。没有它，射程边界/微小残余步长会让模型来回甩头。
            if (Math.Abs(diff) <= dead) return;
            double maxTurn = _tuning.TurnRateDeg * Math.PI / 180.0 * dt;
            if (diff > maxTurn) diff = maxTurn;
            if (diff < -maxTurn) diff = -maxTurn;
            s.Heading = NormalizeAngle(s.Heading + diff);

            // 朝向反转计数（Phase 0 读数）：同向累计，反向时把累计弧长并入 FlipAccum；
            // 累计超过 34° 才记一次，过滤"贴着阈值左右各抖 1°"的微抖。
            if (Math.Abs(diff) > 1e-6)
            {
                int sign = diff > 0.0 ? 1 : -1;
                if (s.LastTurnSign != 0 && sign != s.LastTurnSign)
                {
                    s.FlipAccum += Math.Abs(s.TurnAccum);
                    if (s.FlipAccum > 0.6)
                    {
                        _stats.HeadingFlips += 1;
                        s.FlipAccum = 0.0;
                    }
                    s.TurnAccum = 0.0;
                }
                else
                {
                    s.TurnAccum += Math.Abs(diff);
                }
                s.LastTurnSign = sign;
            }
        }

        private void PlanPath(BattleUnit s, Vec2 target)
        {
            s.Path.Clear();
            s.PathIndex = 0;
            s.PathLength = 0.0;
            if (_route.Valid)
            {
                var path = _route.Plan(new Vec2((float)s.X, (float)s.Z), target);
                s.Path.AddRange(path);
            }
            else
            {
                s.Path.Add(new Vec2((float)s.X, (float)s.Z));
                s.Path.Add(target);
            }
            s.PathLength = _route.PathLength(s.Path);
            if (s.PathLength > 1e-6 && s.MoveTarget < 0)
            {
                _stats.PlannedPathLength += s.PathLength;
                _stats.StraightLengthSum += Dist(s.X, s.Z, target.X, target.Y);
                _stats.PathSamples += 1;
            }
        }

        // =================================================================
        // 避障 / 成员槽位
        // =================================================================
        /// <summary>
        /// Phase 0 读数：每 tick 在分离之前量一次"真实叠模"。
        /// deepPairs = 中心距 &lt; 0.5×0.90×身位和（半个人叠进去）；
        /// maxOverlap = 0.90×身位和 − 中心距（最大重叠深度，游戏数值）。
        /// </summary>
        private void MeasureOverlap(bool after)
        {
            int deepPairs = 0;
            double maxOverlap = 0.0;
            int worstA = -1;
            int worstB = -1;
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit a = _units[i];
                if (!a.Alive) continue;
                for (int j = i + 1; j < _units.Count; j++)
                {
                    BattleUnit b = _units[j];
                    if (!b.Alive) continue;
                    double hardCore = (a.ContactRadius + b.ContactRadius) * MetricHardCoreFactor;
                    double d = Dist(a.X, a.Z, b.X, b.Z);
                    if (d >= hardCore) continue;
                    double overlap = hardCore - d;
                    if (overlap > maxOverlap)
                    {
                        maxOverlap = overlap;
                        worstA = a.Id;
                        worstB = b.Id;
                    }
                    if (d < hardCore * 0.5) deepPairs += 1;
                }
            }
            if (after)
            {
                if (deepPairs > 0) _stats.OverlapAfterTicks += 1;
                if (deepPairs > _stats.OverlapPairsAfterMax) _stats.OverlapPairsAfterMax = deepPairs;
                if (maxOverlap > _stats.OverlapDepthAfterMax) _stats.OverlapDepthAfterMax = maxOverlap;
                return;
            }
            if (deepPairs > _stats.OverlapPairsMax) _stats.OverlapPairsMax = deepPairs;
            if (maxOverlap > _stats.OverlapDepthMax)
            {
                _stats.OverlapDepthMax = maxOverlap;
                _stats.OverlapWorstTime = Round2(_time);
                _stats.OverlapWorstA = worstA;
                _stats.OverlapWorstB = worstB;
            }
        }

        /// <summary>
        /// §2.2.1 友军软分离：中心距小于**双导航半径之和**（比硬核大一圈）时先平缓地让开。
        /// 硬分离（`ContactRadius × HardCoreFactor`）只在已经贴脸时救火；软分离负责
        /// "还没顶死就先松"，后排不会把前排一路拱进塔身。
        ///
        /// 只推「想走且没锁定」的单位：正在对砍的人一旦被队友推着挪位置，
        /// 对位会凭空换人（而且会让 Locked 的 invMass=0 形同虚设）。
        /// </summary>
        private void SoftSeparation()
        {
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit a = _units[i];
                if (!a.Alive || a.Static || a.Locked || !a.WantsMove) continue;
                double capA = a.Speed * Dt * 0.35;
                for (int j = i + 1; j < _units.Count; j++)
                {
                    BattleUnit b = _units[j];
                    if (!b.Alive || b.Static || b.Locked || !b.WantsMove) continue;
                    if (a.Side != b.Side) continue;
                    double dx = a.X - b.X;
                    double dz = a.Z - b.Z;
                    double min = a.Radius + b.Radius;
                    double d2 = dx * dx + dz * dz;
                    if (d2 >= min * min) continue;
                    double d = Math.Sqrt(d2);
                    if (d < 1e-6) continue;
                    double overlap = min - d;
                    double nx = dx / d;
                    double nz = dz / d;
                    // 每 tick 只吃掉一部分重叠，并且整体不超过各自"一步"的 0.35 —— 平滑，不弹射。
                    double pushA = Math.Min(overlap * SoftSeparationGain, capA);
                    double pushB = Math.Min(overlap * SoftSeparationGain, b.Speed * Dt * 0.35);
                    a.X += nx * pushA;
                    a.Z += nz * pushA;
                    b.X -= nx * pushB;
                    b.Z -= nz * pushB;
                }
            }
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit s = _units[i];
                if (s.Alive && !s.Static) ClampSquad(s);
            }
        }

        private void ResolveSeparation()
        {
            MeasureOverlap(false);
            // §2.2.1：硬分离之前先走一圈"友军软分离"（缓冲带在前，硬核只负责救火）
            SoftSeparation();
            var pushX = new double[_units.Count];
            var pushZ = new double[_units.Count];
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < pushX.Length; i++)
                {
                    pushX[i] = 0.0;
                    pushZ[i] = 0.0;
                }
                for (int i = 0; i < _units.Count; i++)
                {
                    BattleUnit a = _units[i];
                    if (!a.Alive) continue;
                    for (int j = i + 1; j < _units.Count; j++)
                    {
                        BattleUnit b = _units[j];
                        if (!b.Alive) continue;
                        double dx = a.X - b.X;
                        double dz = a.Z - b.Z;
                        double min = (a.ContactRadius + b.ContactRadius) * _tuning.HardCoreFactor;
                        double d2 = dx * dx + dz * dz;
                        if (d2 >= min * min) continue;
                        double d = Math.Sqrt(d2);
                        if (d < 1e-6)
                        {
                            double ang = (a.Id * 2.399963229728653 + b.Id * 0.7) % (Math.PI * 2.0);
                            dx = Math.Cos(ang);
                            dz = Math.Sin(ang);
                            d = 1.0;
                        }
                        double overlap = min - d;
                        double nx = dx / d;
                        double nz = dz / d;

                        // 质量分离（2026-11-24 唯一实现）：
                        // 攻击态/塔 invMass=0 → 自己推不动，但仍然按份额推别人；
                        // 两个都不可推时各让一半 —— 所以"锁定"再也不会变成"整对跳过、互相穿模"。
                        double invA = InvMass(a);
                        double invB = InvMass(b);
                        double sum = invA + invB;
                        if (sum <= 1e-9)
                        {
                            invA = a.Static ? 0 : 1;
                            invB = b.Static ? 0 : 1;
                            sum = invA + invB;
                            if (sum == 0) continue;
                        }
                        pushX[i] += nx * overlap * (invA / sum);
                        pushZ[i] += nz * overlap * (invA / sum);
                        pushX[j] -= nx * overlap * (invB / sum);
                        pushZ[j] -= nz * overlap * (invB / sum);
                    }
                }
                for (int i = 0; i < _units.Count; i++)
                {
                    BattleUnit s = _units[i];
                    if (!s.Alive) continue;
                    // 分离是"挤"，不是"弹射"：每 tick 最多挪 0.9 个身位/秒的速度
                    if (s.Static) continue;
                    double maxPush = Math.Max(s.Speed * Dt * 0.9, 6.0);
                    double len = Math.Sqrt(pushX[i] * pushX[i] + pushZ[i] * pushZ[i]);
                    if (len > maxPush && len > 1e-9)
                    {
                        double k = maxPush / len;
                        pushX[i] *= k;
                        pushZ[i] *= k;
                    }
                    s.X += pushX[i];
                    s.Z += pushZ[i];
                    ClampSquad(s);
                }
            }
            // 分离之后仍残留的深度重叠 = 玩家真正看到的叠模。
            foreach (var u in _units)
            {
                if (!u.Alive || u.Static) continue;
                double length = Dist(u.X,u.Z,u.StepX,u.StepZ);
                double limit = RtsUnits.ToUnits(u.Def.MoveSpeed)*Dt;
                if (length <= limit) continue;
                u.X = u.StepX + (u.X-u.StepX)*limit/length;
                u.Z = u.StepZ + (u.Z-u.StepZ)*limit/length;
            }
            MeasureOverlap(true);
        }

        /// <summary>
        /// 分离质量：攻击态 / 静止塔 = 0（推不动），驻守 = 0.15（很难推），行军 = 1。
        /// 注意这里返回的是 **invMass**（越小越难推），不是质量本身。
        /// </summary>
        private static double InvMass(BattleUnit s)
        {
            if (s.Static || s.Locked) return 0.0;
            if (s.Speed <= 1e-9) return 0.0;
            if (s.Order == UnitOrder.Hold || s.Order == UnitOrder.Stop) return 0.15;
            return 1.0;
        }

        // =================================================================
        // 出手 / 投射物
        // =================================================================
        private void UpdateAttacks(double dt)
        {
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit s = _units[i];
                if (!s.Alive) continue;
                // BATON_E：硬控 / 压制 / 缴械（攻击倍率被压到 ≤ 0）→ 攻击计时**暂停**，
                // 不扣 Cd、不出手，也绝不拿 0 做除数。
                if (s.Control.AttackBlocked) continue;
                // KNIGHT_01：冲锋接管期间不额外普攻 —— 一次冲锋只结算一次「撞击」，
                // 否则起手那一帧会同时打出普通攻击 + 撞击（重复结算 + 重复消费蓄势）。
                if (s.Charging) continue;
                if (s.Cd > 0.0) s.Cd -= dt;
                if (s.Retarget > 0.0) s.Retarget -= dt;
                else
                {
                    s.AttackTarget = FindTarget(s);
                    // 索敌节流：0.18~0.30 秒重扫一次。偏移量来自 id，保持确定性。
                    s.Retarget = 0.18 + ((s.Id * 7) % 5) * 0.03;
                }
                if (s.Cd > 0.0) continue;
                if (s.AttackTarget < 0) continue;
                BattleUnit ts = Find(s.AttackTarget);
                if (ts == null || !ts.Alive)
                {
                    s.AttackTarget = -1;
                    continue;
                }

                double d = Dist(s.X, s.Z, ts.X, ts.Z);
                double pad = TargetPad(ts);
                // Phase 0 读数：冷却已好、也进了攻击态，却因为距离不够打不出去。
                // 正常战斗应接近 0；停火线在开火线之外时它会持续上涨。
                if (s.Engaged && d > s.MaxRange + RangeSlack + pad)
                    _stats.UnfiredEngagedSeconds += dt;
                if (d > s.MaxRange + RangeSlack + pad) continue;

                // 红剑/蓝盾（以及任何 attack_add / armor_add 状态）在出手这一帧求值：
                // 状态数据只有 status_effects.json 一份，数值修正只有这一处加。
                // BATON_D：本体级 StS 状态（力量/敏捷 + 六对称百分比状态）也在这里一次性投影成数值。
                // KNIGHT_01：公式收进 ComputeHit（普通攻击与冲锋撞击共用），这里不再展开。
                s.AttackSequence++;
                bool hitOk = ComputeHit(s, ts, 0.0, out DamageBreakdown br, out StatusAggregate aggA);

                // BATON_E：狂暴段的"护甲归零 / 攻速×2"随机制一起删除，这里只保留纯状态修正。
                double cooldown = StatusMath.AttackInterval(s.Def.AttackCooldown, aggA);
                // 软控「减速」的攻击通道 + 被动攻速乘子：乘算、无下限；
                // ≤ 0 的情况已被 AttackBlocked 提前拦下（这里只保证不除 0）。
                double atkMult = s.Control.SafeAttackMult * (s.AttackSpeedStaticMult > 0.0 ? s.AttackSpeedStaticMult : 1.0);
                if (atkMult > 0.0 && Math.Abs(atkMult - 1.0) > 1e-9) cooldown /= atkMult;
                // 连射后的装填倍率（三连射 = 1.5）：只拉长冷却，不改单发伤害。
                double reloadMult = s.Skills != null ? s.Skills.ReloadMult() : 1.0;
                if (reloadMult > 1.0) cooldown *= reloadMult;

                // 胆怯把攻击打到 0：本次攻击严格 0 伤（不触发保底 1 伤），但仍然消耗一次冷却；
                // 这一下没有兑现，所以铁骑蓄势**不**被吃掉。
                if (!hitOk)
                {
                    CountFeedback(DamageFeedback.Normal, 0.0);
                    PushHit(s, ts, 0.0, DamageFeedback.Normal, false);
                    s.Cd = Math.Max(cooldown, 0.05);
                    continue;
                }

                if (br.Hit)
                {
                    // BATON_E：`burst_and_reload` —— 一次出手打 N 发，**总伤害均分**（余数给第一发）。
                    // 这样"三连射"是观感与命中次数，不改变这一轮的期望伤害总量。
                    int burst = s.Skills != null ? s.Skills.BurstCount() : 1;
                    if (burst < 1) burst = 1;
                    double per = Math.Floor(br.Damage / burst);
                    double remainder = br.Damage - per * burst;
                    for (int b = 0; b < burst; b++)
                    {
                        double part = per + (b == 0 ? remainder : 0.0);
                        if (part <= 0.0) continue;
                        if (s.Def.Projectile)
                        {
                            _shots.Add(new BattleShot
                            {
                                Side = s.Side,
                                SourceUnit = s.Id,
                                TargetUnit = ts.Id,
                                X = s.X,
                                Z = s.Z,
                                Speed = RtsUnits.ToUnits(s.Def.ProjectileSpeed > 0.0 ? s.Def.ProjectileSpeed : 26.0),
                                Damage = part,
                                Feedback = br.Feedback,
                            });
                        }
                        else
                        {
                            ApplyDamage(s, ts, part, br.Feedback);
                        }
                    }
                    // KNIGHT_01：这一击真的兑现了 → 现在才消耗铁骑蓄势（只吃一次）。
                    if (s.Skills != null) s.Skills.ConsumePendingMult();
                    // 命中后尝试触发 `on_first_hit` 主动技能（顶盾）；沉默/硬控时不能放。
                    TrySkillOnHit(s, ts);
                }
                else
                {
                    CountFeedback(DamageFeedback.Miss, 0.0);
                    PushHit(s, ts, 0.0, DamageFeedback.Miss, false);
                }
                s.Cd = Math.Max(cooldown, 0.05);
            }
        }

        /// <summary>
        /// 索敌（每 0.18~0.30 秒一次）：优先守住当前目标（只要还在开火线内），
        /// 否则扫最近的敌人（半径 = 自身射程 ×1.6）。返回单兵 id，-1 = 没有。
        /// </summary>
        private int FindTarget(BattleUnit s)
        {
            double scan = s.MaxRange * 1.6;
            if (s.AttackTarget >= 0)
            {
                BattleUnit t = Find(s.AttackTarget);
                if (t != null && t.Alive && Dist(s.X, s.Z, t.X, t.Z) <= s.MaxRange + RangeSlack + TargetPad(t))
                    return t.Id;
            }
            int best = -1;
            double bestD = scan;
            for (int q = 0; q < _units.Count; q++)
            {
                BattleUnit t = _units[q];
                if (!CanTarget(s, t)) continue;
                // 索敌距离也按边缘算：大体积的塔不会被"塔心稍远"误判出圈。
                double d = Math.Max(0.0, Dist(s.X, s.Z, t.X, t.Z) - TargetPad(t));
                if (d > bestD) continue;
                if (d < bestD - 1e-9 || (Math.Abs(d - bestD) <= 1e-9 && t.Id < best))
                {
                    bestD = d;
                    best = t.Id;
                }
            }
            return best;
        }

        /// <summary>
        /// 唯一伤害落点（近战直接结算 / 投射物命中都走这里）：
        /// 扣血 → 统计 → 击杀 → 压一条跳字事件。单兵制下一名士兵就是全部，没有成员层。
        /// </summary>
        private void ApplyDamage(BattleUnit source, BattleUnit target, double damage,
            DamageFeedback feedback = DamageFeedback.Normal)
        {
            if (damage <= 0.0 || target == null || !target.Alive) return;
            // BATON_E 周期格挡（顶盾）：受击侧的唯一减伤入口，小伤害归零 / 大伤害减固定值。
            if (target.Skills != null)
            {
                damage = target.Skills.MitigateIncoming(damage);
                if (damage <= 0.0)
                {
                    // 被格挡干净：仍然跳一次 0 字，让玩家看见"挡住了"。
                    PushHit(source, target, 0.0, feedback, false);
                    return;
                }
            }
            target.Hp -= damage;
            source.DamageDealt += damage;
            if (source.Side == 0) _stats.PlayerDamage += damage;
            else _stats.EnemyDamage += damage;
            StatOf(source.Side, source.Def.Id).Damage += damage;
            if (_stats.FirstContactSecond < 0.0) _stats.FirstContactSecond = Round2(_time);
            CountFeedback(feedback, damage);

            bool lethal = target.Hp <= 0.0;
            if (lethal)
            {
                source.Kills += 1;
                StatOf(source.Side, source.Def.Id).Kills += 1;
                if (source.Side == 0) _stats.PlayerKills += 1;
                else _stats.EnemyKills += 1;
                _kills.Add(new BattleKill
                {
                    KillerSide = source.Side,
                    KillerUnitId = source.Def.Id,
                    KillerPlunder = string.Equals(source.Def.PassiveTrait, UnitPassives.Plunder,
                        StringComparison.Ordinal),
                    VictimUnitId = target.Def.Id,
                    VictimIsTower = target.Def.IsTower,
                    KillerOwnerCore = source.OwnerCore ?? "",
                    VictimSide = target.Side,
                    Time = Round2(_time),
                });
                KillUnit(target);
            }
            PushHit(source, target, damage, feedback, lethal);
        }

        // =================================================================
        // BATON_E：技能原子 → 战斗结算的四个接缝（唯一实现）
        // =================================================================
        /// <summary>
        /// **唯一出手伤害计算**（普通攻击 / 冲锋撞击共用，KNIGHT_01）：
        ///   ① 基础攻 = 单位卡攻 × 星级档位 × 单位倍率 + 技能平铺；
        ///   ② 技能原子：蓄势倍率（只读，不消耗）+ 条件加伤；
        ///   ③ 状态投影：攻方 力量/愤怒/胆怯…，守方 坚硬/脆弱…；
        ///   ④ 4×4 减法公式（护甲 + 克制）+ 额外攻击点（冲锋撞击的 bonus_flat 走这一格）。
        /// 返回 false = 0 底线守卫（最终攻击 ≤ 0）：本次严格 0 伤，也**不算兑现**（蓄势不消耗）。
        /// </summary>
        private bool ComputeHit(BattleUnit s, BattleUnit ts, double extraAttackAdd,
            out DamageBreakdown br, out StatusAggregate aggA)
        {
            br = default;
            var listA = StatusesOf(s.Id);
            var listD = StatusesOf(ts.Id);
            aggA = StatusMath.Aggregate(_statuses, listA);
            StatusAggregate aggD = StatusMath.Aggregate(_statuses, listD);
            // 旧红剑/蓝盾（attack_up / armor_down …）的 ±1 修正照旧生效：
            // StS 状态的 attack_add / armor_add 恒为 0，两族状态各走各的通道，绝不重复计。
            double attackAdd = _statuses.SumAttackAdd(listA) + extraAttackAdd;
            double armorStatusAdd = _statuses.SumArmorAdd(listD);
            double baseAttack = s.Def.AttackDamage *
                                (_planning != null ? _planning.StarAttackMult(s.Star) : 1.0) * s.AttackMult
                                + s.AtkFlat + s.TempAttackBonus;
            baseAttack = ApplySkillAttackMods(s, ts, baseAttack);
            double effAttack = StatusMath.EffectiveAttack(baseAttack, aggA);
            if (effAttack <= 0.0) return false;

            double baseArmor = ts.Def.Armor * ts.ArmorMult + ts.ArmorAdd + armorStatusAdd;
            double effArmor = StatusMath.EffectiveArmor(baseArmor, aggD);

            var atk = new CombatAttacker
            {
                Damage = effAttack,
                Cooldown = s.Def.AttackCooldown,
                AttackType = s.Def.AttackType,
                Hit = s.Def.Hit,
                CritChance = s.Def.Crit + s.CritAdd,
                CritMultiplier = 0.0,
                ArmorPenFlat = s.Def.ArmorPenFlat,
                ArmorPenPct = s.Def.ArmorPenPct,
                AttackMult = 1.0,
                AttackAdd = attackAdd,
            };
            var def = new CombatDefender
            {
                Armor = effArmor,
                ArmorType = ts.Def.ArmorType,
                Dodge = ts.Def.Dodge,
                ArmorMult = 1.0,
                DamageTakenMult = ts.DamageTakenMult,
            };
            br = CombatCalculator.Compute(atk, def, _rules, _rng.NextFloat(), _rng.NextFloat());
            return true;
        }

        /// <summary>
        /// 出手前的技能修正：高速蓄势（铁骑 ×2，**只读不消耗**）+ 条件加伤（长枪 / 窃魔法刃）。
        /// 消耗点统一在"这一击真的兑现之后"（<see cref="SkillRuntime.ConsumePendingMult"/>）。
        /// </summary>
        private double ApplySkillAttackMods(BattleUnit s, BattleUnit ts, double baseAttack)
        {
            if (s.Skills == null) return baseAttack;
            double charge = s.Skills.PeekAttackMult();
            if (charge > 1.0) baseAttack *= charge;
            s.Skills.ConditionalBonus(ts.Def, out double flat, out double pct);
            if (Math.Abs(pct) > 1e-9) baseAttack *= 1.0 + pct;
            return baseAttack + flat;
        }

        /// <summary>
        /// 命中后尝试触发 `on_first_hit`（顶盾）：冷却好 + 没在持续 + 没被沉默/硬控时才立起来。
        /// </summary>
        private void TrySkillOnHit(BattleUnit s, BattleUnit target)
        {
            if (s == null || s.Skills == null || target == null) return;
            SkillSlot slot = s.Skills.TryTriggerOnHit(s.Control.CanCast(true));
            if (slot == null) return;
            ActivateSkill(s, slot, target);
        }

        /// <summary>
        /// 主动技能进入持续期：把第 4 段 `stat_mods` 里属于速度的项，与第 6 段 `control_effects`
        /// 一起翻译成**控制实例**（统一走 <see cref="ControlState"/>，不另开一套数值通道）。
        /// </summary>
        private void ActivateSkill(BattleUnit s, SkillSlot slot, BattleUnit target)
        {
            SkillAtom atom = slot.Atom;
            // 第 4 段：速度类 stat_mods → 减速实例（pct 为负 = 减速；factor = 1 + pct）。
            for (int i = 0; i < atom.StatMods.Count; i++)
            {
                SkillStatMod m = atom.StatMods[i];
                string channel;
                switch (m.Stat)
                {
                    case SkillStats.DualSpeed: channel = SlowChannels.DualSpeed; break;
                    case SkillStats.MoveSpeed: channel = SlowChannels.MoveSpeed; break;
                    case SkillStats.AttackSpeed: channel = SlowChannels.AttackSpeed; break;
                    default: continue;
                }
                double factor = 1.0 + m.Pct;
                if (factor < 0.0) factor = 0.0;
                var ci = new ControlInstance
                {
                    CcType = CcTypes.Slow,
                    SourceSkillId = atom.Id,
                    SourceUnitId = s.Id,
                    Duration = Math.Max(atom.Duration, 0.0),
                    Remaining = Math.Max(atom.Duration, 0.0),
                    Factor = factor,
                    Channel = channel,
                    VfxCue = atom.VfxOnTrigger,
                };
                s.Control.Apply(ci);
            }
            // 第 6 段：控制效果（对自身或目标，按 selector.relation 分流）。
            ApplySkillControls(s, slot, target);
        }

        /// <summary>把一条技能的 `control_effects` 落到"自己"或"目标"（复用五层矩阵的施加入口）。</summary>
        private void ApplySkillControls(BattleUnit s, SkillSlot slot, BattleUnit target)
        {
            SkillAtom atom = slot.Atom;
            if (atom.ControlEffects.Count == 0) return;
            string relation = atom.Selector.Relation;
            BattleUnit receiver = relation == UnitRelations.Self ? s : target;
            if (receiver == null || !receiver.Alive) return;
            for (int i = 0; i < atom.ControlEffects.Count; i++)
            {
                SkillControlEffect eff = atom.ControlEffects[i];
                var ci = new ControlInstance
                {
                    CcType = eff.CcType,
                    SourceSkillId = atom.Id,
                    SourceUnitId = s.Id,
                    Duration = eff.Duration,
                    Remaining = eff.Duration,
                    Factor = eff.CcType == CcTypes.Slow ? eff.Factor : 1.0,
                    Channel = eff.Channel,
                    VfxCue = atom.VfxOnTrigger,
                };
                ci.Skin.SkinId = eff.Skin.SkinId;
                ci.Skin.NameKey = eff.Skin.NameKey;
                ci.Skin.DescKey = eff.Skin.DescKey;
                ci.Skin.IconKey = eff.Skin.IconKey;
                ApplyControl(receiver.Id, ci);
            }
        }

        /// <summary>
        /// 每秒回血（BATON_12「重振」）：只读 status_effects.json 的 regen_per_sec / heal_mult，
        /// 不在这里写任何数值。层数 × 每秒回复 × dt × (1 + 恢复加成)，封顶 HpMax。
        /// 只治疗**还活着**的实体（塔也吃，因为"全军"包含塔）。
        /// </summary>
        private void UpdateRegen(double dt)
        {
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit s = _units[i];
                if (!s.Alive || s.Purged || s.Hp >= s.HpMax) continue;
                List<ActiveStatus> list = StatusesOf(s.Id);
                if (list.Count == 0) continue;
                StatusAggregate agg = StatusMath.Aggregate(_statuses, list);
                if (agg.RegenPerSec <= 0.0) continue;
                double heal = agg.RegenPerSec * dt * (1.0 + Math.Max(agg.HealMult, 0.0));
                if (heal <= 0.0) continue;
                s.Hp = Math.Min(s.Hp + heal, s.HpMax);
            }
        }

        private void UpdateShots(double dt)
        {
            for (int i = 0; i < _shots.Count; i++)
            {
                BattleShot p = _shots[i];
                if (!p.Alive) continue;
                BattleUnit ts = Find(p.TargetUnit);
                if (ts == null || !ts.Alive || ts.Side == p.Side)
                {
                    p.Alive = false;
                    continue;
                }
                double dx = ts.X - p.X;
                double dz = ts.Z - p.Z;
                double d = Math.Sqrt(dx * dx + dz * dz);
                double step = p.Speed * dt;
                double body = UnitBody.BodyUnits(ts.Def);
                if (d <= step + body)
                {
                    BattleUnit src = Find(p.SourceUnit);
                    if (src != null && src.Alive)
                    {
                        ApplyDamage(src, ts, p.Damage, p.Feedback);
                        TrySkillOnHit(src, ts);
                    }
                    p.Alive = false;
                }
                else if (d > 1e-6)
                {
                    p.X += dx / d * step;
                    p.Z += dz / d * step;
                }
            }
        }

        // =================================================================
        // 清点 / 基地 / 统计
        // =================================================================
        /// <summary>
        /// 阵亡唯一入口：置 dead、统计阵亡数、记兵种损失。
        /// 伤害落点（<see cref="ApplyDamage"/>）当场调用它，所以"打完这一帧就死"立刻生效，
        /// 快照里不会出现"血 0 但还活着"的一帧假象。
        /// </summary>
        private void KillUnit(BattleUnit u)
        {
            if (u == null || !u.WasAlive) return;
            u.Hp = 0.0;
            u.WasAlive = false;
            u.State = UnitStates.Dead;
            u.StateAge = 0.0;
            u.MoveTarget = -1;
            u.AttackTarget = -1;
            u.Locked = false;
            u.Engaged = false;
            u.Path.Clear();
            if (u.Side == 0) _stats.PlayerUnitsLost += 1;
            else _stats.EnemyUnitsLost += 1;
            StatOf(u.Side, u.Def.Id).Losses += 1;
            SplitOnDeath(u);
        }

        /// <summary>BATON_06PD：史莱姆分裂链的硬上限（单场战斗分裂出的子体总数 / 最大深度），防无限循环。</summary>
        private const int SplitMaxDepth = 8;
        private const int SplitSpawnCapPerBattle = 512;
        private int _splitSpawned;

        /// <summary>
        /// BATON_06PD 史莱姆分裂链（纯战场实体层）：只在阵亡单位携带 `split` 数据且所属本体启用
        /// `slime_split` 时触发；每个单位最多分裂一次（SplitDone），有硬深度/总数上限。
        /// 绝不创建新的敌人本体，也不碰 EnemyRun 的 Bodies。
        /// </summary>
        private void SplitOnDeath(BattleUnit u)
        {
            if (u == null || u.SplitDone) return;
            u.SplitDone = true;
            if (!u.SplitEnabled || u.Def == null || !u.Def.CanSplit) return;
            if (u.SplitDepth >= SplitMaxDepth) return;
            if (_splitSpawned >= SplitSpawnCapPerBattle) return;
            UnitDef childDef = _catalog.Get(u.Def.SplitUnitId);
            if (childDef == null || !childDef.Enabled) return;
            int count = Math.Min(Math.Max(u.Def.SplitCount, 0), SplitSpawnCapPerBattle - _splitSpawned);
            Vec2 centerWorld = _arena.LaneToWorld(u.X, u.Z);
            Vec2 goal = BaseWorld(u.Side);
            for (int k = 0; k < count; k++)
            {
                double ang = count > 1 ? (Math.PI * 2.0 * k / count) : 0.0;
                double off = Math.Max(u.Radius, 0.45);
                double wx = centerWorld.X + Math.Cos(ang) * off;
                double wz = centerWorld.Y + Math.Sin(ang) * off;
                int id = AddUnit(u.Side, childDef.Id, u.Star, wx, wz, "", 0, null, 0.0, 0, "",
                    u.OwnerCore ?? "", 0, true, u.SplitDepth + 1);
                if (id > 0)
                {
                    _splitSpawned += 1;
                    OrderMarch(id, goal.X, goal.Y);
                }
            }
        }

        /// <summary>BATON_06PD：某方仍存活的非塔单兵按敌人本体归属集合（reckless 只在自身小队幸存时触发）。</summary>
        public HashSet<string> SurvivingOwnerCores(int side)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit s = _units[i];
                if (!s.Alive || s.Side != side) continue;
                if (s.Def == null || s.Def.IsTower || s.Static) continue;
                if (!string.IsNullOrEmpty(s.OwnerCore)) set.Add(s.OwnerCore);
            }
            return set;
        }

        /// <summary>
        /// 兜底清点：只有"血量归零但没走 <see cref="KillUnit"/> 的路径"（例如外部直接改 Hp）
        /// 会落进这里；正常战斗的阵亡在伤害落点就统计完了。
        /// </summary>
        private void Cleanup()
        {
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit s = _units[i];
                if (!s.WasAlive || s.Purged || s.Hp > 0.0) continue;
                KillUnit(s);
            }
        }

        /// <summary>
        /// 跳字反馈计数（唯一入口）。暴击/克制 = 红，被抵抗 = 白，普通 = 常规，未命中 = 不跳字。
        /// 表现层只读这些计数与 <see cref="BattleShot.Feedback"/>，不自己查表。
        /// </summary>
        private void CountFeedback(DamageFeedback feedback, double damage)
        {
            switch (feedback)
            {
                case DamageFeedback.CritOrCounter:
                    _stats.FeedbackCritOrCounter += 1;
                    _stats.FeedbackCritDamage += damage;
                    break;
                case DamageFeedback.Resisted:
                    _stats.FeedbackResisted += 1;
                    _stats.FeedbackResistedDamage += damage;
                    break;
                case DamageFeedback.Miss:
                    _stats.FeedbackMiss += 1;
                    break;
                default:
                    _stats.FeedbackNormal += 1;
                    _stats.FeedbackNormalDamage += damage;
                    break;
            }
        }

        /// <summary>结算用：某一方还活着的单兵（不含被清场的）。</summary>
        internal List<BattleUnit> Survivors(int side)
        {
            var list = new List<BattleUnit>();
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit s = _units[i];
                if (!s.Alive || s.Purged || s.Side != side) continue;
                list.Add(s);
            }
            return list;
        }

        /// <summary>
        /// 某一方**当前实时存活人口**（BATON_I-1）：= 活着、能动、不是塔的实体
        /// `pop_weight[star]` 整数合计。与 <see cref="SurvivorBaseDamage"/> **同一口径**
        /// （同一条跳过规则、同一条取值入口），只是刻意分开命名：
        ///   · 人口 HUD 读它（战斗期实时扣减）；
        ///   · 结算光点总数 = 同一份名册 → 两者天然 100% 相等。
        /// </summary>
        public int LivePop(int side)
        {
            int sum = 0;
            List<BattleUnit> list = Survivors(side);
            for (int i = 0; i < list.Count; i++)
            {
                BattleUnit s = list[i];
                if (s.Static || s.Def.IsTower) continue;
                sum += s.Def.PopCountOf(s.Star);
            }
            return sum;
        }

        /// <summary>
        /// 幸存单位的 pop_weight 之和（结算唯一口径）。
        ///
        /// 2026-11-28 第 6 棒：**防御塔实体（`is_tower`）一律跳过** —— 不管它的 pop_weight
        /// 填了什么，塔都不进光点池、也不对敌人本体造成任何结算伤害。
        /// （`Static` 也继续跳过：那是"物理上不动"的上一道闸。）
        /// 正式结算（RESULT_01）不传 cap，按真实幸存人口全量返回。
        /// <paramref name="cap"/> &lt;= 0 表示不封顶（可选参数仅保留给显式约束调用方）。
        /// </summary>
        public double SurvivorBaseDamage(int side, int cap = 0)
        {
            // BATON_I-1：唯一实现 = LivePop（同一条跳过规则，绝不写第二份）。
            double sum = LivePop(side);
            if (cap > 0 && sum > cap) sum = cap;
            return sum;
        }

        /// <summary>主动结束（60 秒到点）：只置完成标记，不改基地血。</summary>
        public void Finish(string outcome = "")
        {
            if (_finished) return;
            _outcome = outcome ?? "";
            _finished = true;
            if (_phase == BattlePhases.CombatActive) _phase = BattlePhases.CombatSettlement;
        }

        private void UpdateStats(double dt)
        {
            int aliveP = 0, aliveE = 0;
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit s = _units[i];
                if (!s.Alive) continue;
                StatOf(s.Side, s.Def.Id).AliveSeconds += dt;
                if (s.Side == 0) aliveP += 1;
                else aliveE += 1;
            }
            // 单侧最大同时在场人数（--simulate 报告口径；塔也算实体，因为它是真实战场对象）。
            if (aliveP > _stats.MaxConcurrentPlayer) _stats.MaxConcurrentPlayer = aliveP;
            if (aliveE > _stats.MaxConcurrentEnemy) _stats.MaxConcurrentEnemy = aliveE;
        }

        private UnitStat StatOf(int side, string unitId)
        {
            var map = side == 0 ? _stats.PlayerByUnit : _stats.EnemyByUnit;
            if (!map.TryGetValue(unitId, out UnitStat stat))
            {
                stat = new UnitStat { UnitId = unitId };
                map[unitId] = stat;
            }
            return stat;
        }

        // =================================================================
        // 波次
        // =================================================================
        private void SpawnDueWaves(double t)
        {
            while (_nextWave < _waves.Count && t + Eps >= _waves[_nextWave].T)
            {
                WaveEntry w = _waves[_nextWave];
                _nextWave += 1;
                SpawnWave(w);
            }
        }

        private void SpawnWave(WaveEntry entry)
        {
            if (entry.Wave == null) return;
            Vec2 goal = BaseWorld(entry.Side);

            Vec2 anchor;
            int dirX;
            if (entry.UseLineAnchor)
            {
                anchor = _arena.WorldToLane(entry.AnchorX, entry.AnchorZ);
                dirX = entry.DirX;
            }
            else
            {
                Vec2 anchorWorld = _arena.TileSpawnWorld(entry.Tile);
                anchor = _arena.WorldToLane(anchorWorld.X, anchorWorld.Y);
                dirX = entry.Side == 0 ? -1 : 1;
            }

            // CAMP_REFORGE_07：敌我共用同一张固守/进攻层级表（纵深镜像由 dirX 决定）。
            int files = Math.Max(_tuning.MaxFiles, 2);
            var tierCounts = new int[UnitTiers.Count];
            foreach (WaveSquad ws in entry.Wave.Squads)
            {
                UnitDef def = _catalog.Get(ws.Unit);
                if (def == null || !def.Enabled) continue;
                tierCounts[UnitTiers.IndexOf(FormationPlan.TierOf(def))] += Math.Max(ws.Count, 1);
            }
            FormationPlan.FormationLayout layout = FormationPlan.FormationLayout.Plan(
                tierCounts, files, _tuning.FilePitch, _tuning.RankPitch, _tuning.LineGap,
                _tuning.TowerFilePitch, _tuning.TowerFilesMax,
                _tuning.MaxPerRowUnit, _tuning.MaxPerRowTower);
            var cursor = new int[UnitTiers.Count];

            foreach (WaveSquad ws in entry.Wave.Squads)
            {
                UnitDef def = _catalog.Get(ws.Unit);
                if (def == null || !def.Enabled) continue;
                int count = Math.Max(ws.Count, 1);
                UnitTier tier = FormationPlan.TierOf(def);
                int tierIdx = UnitTiers.IndexOf(tier);
                for (int k = 0; k < count; k++)
                {
                    Vec2 lane = layout.Slot(anchor.X, anchor.Y, dirX, tier, cursor[tierIdx]++);
                    Vec2 world = _arena.LaneToWorld(lane.X, lane.Y);
                    int id = AddUnit(entry.Side, def.Id, Math.Max(ws.Star, 1),
                        world.X, world.Y, "", entry.Tile, null, 0.0, 0, "",
                        ws.OwnerCore ?? "", ws.TempAttackBonus, ws.SplitEnabled, 0);
                    if (id >= 0) OrderMarch(id, goal.X, goal.Y);
                }
            }
        }

        /// <summary>某一方要推掉的敌方基地（世界米）。</summary>
        private Vec2 BaseWorld(int side)
        {
            double baseX = side == 0 ? _arena.EnemyBaseX : _arena.PlayerBaseX;
            return _arena.LaneToWorld(baseX, 0.0);
        }

        // =================================================================
        // 快照
        // =================================================================
        /// <summary>
        /// 给某名单兵挂一条状态（遗物/技能/测试钩子的唯一入口）。
        ///
        /// **非法 status_id 在这里被拦截**：未注册的 id 返回 false 且不改任何状态 ——
        /// 这是"表现层不许自己编状态"的最后一道闸（自检有反向用例）。
        /// </summary>
        public bool ApplyStatus(int unitId, string statusId, int stacks = 1)
        {
            if (!_statuses.IsValidId(statusId)) return false;
            BattleUnit unit = Find(unitId);
            if (unit == null) return false;
            // BATON_E：禁魔领域（全免疫）挡掉一切本体 Buff / Debuff。
            if (unit.Control.StatusImmune) return false;
            int n = Math.Max(stacks, 1);
            int idx = unit.Statuses.FindIndex(x =>
                string.Equals(x.StatusId, statusId, StringComparison.Ordinal));
            if (idx < 0) unit.Statuses.Add(new ActiveStatus(statusId, n));
            else if (n > unit.Statuses[idx].Stacks) unit.Statuses[idx] = new ActiveStatus(statusId, n);
            return true;
        }

        /// <summary>
        /// **自检钩子**：直接把某名单兵的血量改成指定值（只给 --check 的"重振回血"断言用）。
        /// 真玩法里血量只能由伤害落点改；这里不触发击杀/统计，避免污染战斗读数。
        /// </summary>
        public bool DebugSetHp(int unitId, double hp)
        {
            BattleUnit unit = Find(unitId);
            if (unit == null) return false;
            unit.Hp = Math.Max(0.0, Math.Min(hp, unit.HpMax));
            return true;
        }

        /// <summary>
        /// **自检钩子**：走真实阵亡路径（<see cref="KillUnit"/>，含史莱姆分裂链与击杀统计）杀死某名单兵。
        /// 只给 --check 的确定性被动断言使用；重复调用对已死单位幂等（不会二次分裂）。
        /// </summary>
        internal void DebugKill(int unitId)
        {
            BattleUnit unit = Find(unitId);
            if (unit != null) KillUnit(unit);
        }

        /// <summary>BATON_06PD：本场战斗已分裂出的子体总数（防无限循环上限读数）。</summary>
        internal int SplitSpawnedTotal => _splitSpawned;

        /// <summary>
        /// **整份替换**某名单兵身上的状态（BATON_9：本体状态每轮部署时拍快照的唯一入口）。
        /// 与 <see cref="ApplyStatus"/> 的"取较大层数"不同：这里层数就是本体此刻的真实值，
        /// 包括被扣成负数的力量。非法 id 直接跳过（不静默制造脏数据）。
        /// </summary>
        public bool SetStatuses(int unitId, IReadOnlyList<ActiveStatus> statuses)
        {
            BattleUnit unit = Find(unitId);
            if (unit == null) return false;
            unit.Statuses.Clear();
            if (unit.Control.StatusImmune) return true;   // 禁魔领域：本体状态一律挂不上
            if (statuses == null) return true;
            for (int i = 0; i < statuses.Count; i++)
            {
                ActiveStatus st = statuses[i];
                if (st.Stacks == 0 || !_statuses.IsValidId(st.StatusId)) continue;
                int idx = unit.Statuses.FindIndex(x =>
                    string.Equals(x.StatusId, st.StatusId, StringComparison.Ordinal));
                if (idx < 0) unit.Statuses.Add(st);
                else unit.Statuses[idx] = st;
            }
            return true;
        }

        /// <summary>
        /// **施加一条控制**（BATON_E 五层矩阵的唯一对外入口）：技能内核、遗物、自检钩子都走这里。
        /// 返回本次施加的结论（是否真的挂上 / 被免疫 / 叠加 / 刷新 / 打断哪类技能）。
        /// </summary>
        public ControlApplyResult ApplyControl(int unitId, ControlInstance inst)
        {
            BattleUnit unit = Find(unitId);
            if (unit == null || !unit.Alive) return default(ControlApplyResult);
            ControlApplyResult r = unit.Control.Apply(inst);
            unit.Untargetable = unit.Control.Untargetable;
            // 打断规则：硬控 / 沉默 / 定身（只打断位移类）→ 主动技能直接进满 CD，被动不动。
            if (r.InterruptActives && unit.Skills != null)
            {
                unit.Skills.Interrupt(r.InterruptMovementOnly);
            }
            return r;
        }

        /// <summary>
        /// 控制态读数（自检/截图读**运行时真值**，不读界面）：
        /// `cc=slow,stun mv=0.30 atk=0.60 root=0 hard=0 sup=0 immune=0`.
        /// </summary>
        public string ControlProbe(int unitId)
        {
            BattleUnit unit = Find(unitId);
            if (unit == null) return "cc=none";
            ControlState c = unit.Control;
            return $"cc={c.Describe()} mv={c.SafeMoveMult:0.00} atk={c.SafeAttackMult:0.00} " +
                   $"root={(c.Has(CcTypes.Root) ? 1 : 0)} hard={(c.HardLocked ? 1 : 0)} " +
                   $"sup={(c.Has(CcTypes.Suppression) ? 1 : 0)} immune={(c.StatusImmune ? 1 : 0)} " +
                   $"silence={(c.Silenced ? 1 : 0)} untargetable={(unit.Untargetable ? 1 : 0)}";
        }

        /// <summary>
        /// **自检钩子**：按给定"已施放次数"跑一次冲锋的目标选择（纯只读，不改任何运行时状态）。
        /// 0 = 第 1 次（当前/最近目标）；≥1 = 第 2 次起（pop_weight → 低血 → 近）。
        /// </summary>
        public int ChargeTargetProbe(int unitId, int castCount)
        {
            BattleUnit unit = Find(unitId);
            if (unit == null) return -1;
            var slot = new SkillSlot { CastCount = Math.Max(castCount, 0) };
            return PickChargeTarget(unit, slot);
        }

        /// <summary>
        /// 把一份本体状态快照铺到**某一方全部存活单兵**上（含防御塔）。
        /// 返回实际铺到的实体数（自检/日志读它）。
        /// </summary>
        public int SetStatusesForSide(int side, IReadOnlyList<ActiveStatus> statuses)
        {
            int n = 0;
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit s = _units[i];
                if (!s.Alive || s.Purged || s.Side != side) continue;
                SetStatuses(s.Id, statuses);
                n += 1;
            }
            return n;
        }

        /// <summary>
        /// 把本体状态**叠加**到某一方全部存活单兵上（BATON_9 每轮部署的唯一入口）。
        /// 与 <see cref="SetStatusesForSide"/> 的区别：建筑 grant_unit_buff 已经挂在单位身上，
        /// 本体状态必须与之相加（力量 +1 建筑 + 力量 +2 本体 = +3），不能整份覆盖。
        /// </summary>
        public int StampBodyStatuses(int side, IReadOnlyList<ActiveStatus> statuses)
        {
            int n = 0;
            if (statuses == null || statuses.Count == 0) return 0;
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit s = _units[i];
                if (!s.Alive || s.Purged || s.Side != side) continue;
                // BATON_E：禁魔领域免疫**本体级** Buff / Debuff（力量/敏捷/六对称状态都进不来）。
                if (s.Control.StatusImmune) continue;
                for (int k = 0; k < statuses.Count; k++)
                {
                    ActiveStatus st = statuses[k];
                    if (st.Stacks == 0 || !_statuses.IsValidId(st.StatusId)) continue;
                    int idx = s.Statuses.FindIndex(x =>
                        string.Equals(x.StatusId, st.StatusId, StringComparison.Ordinal));
                    if (idx < 0) s.Statuses.Add(st);
                    else s.Statuses[idx] = new ActiveStatus(st.StatusId, s.Statuses[idx].Stacks + st.Stacks);
                }
                n += 1;
            }
            return n;
        }

        /// <summary>
        /// 把控制态摊成情报卡能吃的一条一条（BATON_E）：皮相状态用 skin 的 key/图标，
        /// 普通单体控制用类型本身。**同一皮相 + 同一来源只出一条**（刷新不叠图标）。
        /// </summary>
        private static List<UnitCcView> BuildCcViews(ControlState c)
        {
            var list = new List<UnitCcView>(c.Instances.Count);
            for (int i = 0; i < c.Instances.Count; i++)
            {
                ControlInstance inst = c.Instances[i];
                list.Add(new UnitCcView
                {
                    Key = inst.DisplayKey,
                    CcType = inst.CcType,
                    IconKey = inst.IconKey,
                    Remaining = Round2(Math.Max(inst.Remaining, 0.0)),
                    IsSkin = !inst.Skin.IsEmpty,
                    Factor = inst.Factor,
                });
            }
            return list;
        }

        /// <summary>某一方当前的状态投影（自检读真实值，不读界面）。</summary>
        public StatusAggregate AggregateForSide(int side)
        {
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit s = _units[i];
                if (!s.Alive || s.Purged || s.Side != side) continue;
                return StatusMath.Aggregate(_statuses, StatusesOf(s.Id));
            }
            return StatusMath.Empty;
        }

        /// <summary>某名单兵当前的状态（快照，找不到人返回空表）。</summary>
        public List<ActiveStatus> StatusesOf(int unitId)
        {
            BattleUnit unit = Find(unitId);
            if (unit == null) return new List<ActiveStatus>();
            // BATON_E：禁魔领域（全免疫）→ 本体级状态整份不显示、也不生效。
            if (unit.Control.StatusImmune) return new List<ActiveStatus>();
            return StatusCatalog.Merge(
                _statuses.Evaluate(new StatusQuery
                {
                    Time = _time,
                    Berserk = false,
                    Side = unit.Side,
                    SpawnUnitsAdd = unit.SpawnUnitsAdd,
                    SpawnRangeAdd = unit.SpawnRangeAdd,
                }),
                unit.Statuses);
        }

        /// <summary>
        /// 给某名单兵授予一条**天赋**（遗物/成长/测试钩子的唯一入口）。
        ///
        /// 天赋与临时状态是两张表：天赋画在血条正下方的天赋栏，状态画在血条侧边。
        /// 未注册 / `enabled=false` 的 talent_id 返回 false 且不改任何状态 —— 自检有反向用例。
        /// </summary>
        public bool ApplyTalent(int unitId, string talentId, int stacks = 1)
        {
            if (!_talents.IsValidId(talentId)) return false;
            BattleUnit unit = Find(unitId);
            if (unit == null) return false;
            int n = Math.Max(stacks, 1);
            int idx = unit.Talents.FindIndex(x =>
                string.Equals(x.TalentId, talentId, StringComparison.Ordinal));
            if (idx < 0) unit.Talents.Add(new ActiveTalent(talentId, n));
            else if (n > unit.Talents[idx].Stacks) unit.Talents[idx] = new ActiveTalent(talentId, n);
            return true;
        }

        /// <summary>某名单兵当前的天赋（快照，找不到人返回空表 = 天赋栏隐藏）。</summary>
        public List<ActiveTalent> TalentsOf(int unitId)
        {
            BattleUnit unit = Find(unitId);
            return unit == null ? new List<ActiveTalent>() : new List<ActiveTalent>(unit.Talents);
        }

        /// <summary>
        /// 战斗快照（世界米）。一名单兵一条 <see cref="UnitView"/>，
        /// 动画只读 `State / StateAge / Moving`，跳字只读 <see cref="DrainHits"/>。
        /// </summary>
        public BattleView View()
        {
            var view = new BattleView
            {
                Time = Round2(_time),
                Finished = _finished,
                Outcome = _outcome,
                Phase = _phase,
                CountdownLeft = Round2(CountdownLeft),
                CountdownStep = CountdownStep,
                PlayerBaseHp = Math.Max(_playerBaseHp, 0.0),
                PlayerBaseHpMax = _playerBaseHpMax,
                EnemyBaseHp = Math.Max(_enemyBaseHp, 0.0),
                EnemyBaseHpMax = _enemyBaseHpMax,
                Stats = _stats,
            };
            var list = new List<UnitView>();
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit s = _units[i];
                if (!s.WasAlive || s.Purged) continue;
                Vec2 w = _arena.LaneToWorld(s.X, s.Z);
                // BATON_E：禁魔领域（全免疫）→ 本体级状态整段不显示（绝不画灰图标）。
                var statuses = s.Control.StatusImmune
                    ? new List<ActiveStatus>()
                    : StatusCatalog.Merge(
                        _statuses.Evaluate(new StatusQuery
                        {
                            Time = _time,
                            Berserk = false,
                            Side = s.Side,
                            SpawnUnitsAdd = s.SpawnUnitsAdd,
                            SpawnRangeAdd = s.SpawnRangeAdd,
                        }),
                        s.Statuses);
                var statusAgg = StatusMath.Aggregate(_statuses, statuses);
                // BATON_D：情报卡上色基准 = 不带任何状态加成的裸值（星级/单位倍率仍计入）。
                double baseAttack = s.Def.AttackDamage *
                                    (_planning != null ? _planning.StarAttackMult(s.Star) : 1.0) * s.AttackMult;
                double baseArmor = s.Def.Armor * s.ArmorMult + s.ArmorAdd;
                list.Add(new UnitView
                {
                    Statuses = statuses,
                    StatusText = StatusCatalog.Describe(statuses),
                    Talents = new List<ActiveTalent>(s.Talents),
                    TalentText = TalentCatalog.Describe(s.Talents),
                    Id = s.Id,
                    Side = s.Side,
                    UnitId = s.Def.Id,
                    DisplayName = s.Def.DisplayName,
                    Star = s.Star,
                    X = w.X,
                    Z = w.Y,
                    Heading = s.Heading,
                    Hp = Math.Max(s.Hp, 0.0),
                    MaxHp = s.HpMax,
                    Alive = s.Alive,
                    Order = UnitOrders.Name(s.Order),
                    TargetUnit = s.AttackTarget >= 0 ? s.AttackTarget : s.MoveTarget,
                    Radius = s.Radius * RtsUnits.R1,
                    MoveSpeed = s.Speed * RtsUnits.R1,
                    Kills = s.Kills,
                    DamageDealt = s.DamageDealt,
                    SpawnTile = s.SpawnTile,
                    SourceBuilding = s.SourceBuilding,
                    State = s.State,
                    StateAge = Round2(s.StateAge),
                    Moving = s.Moving,
                    Age = Round2(s.Age),
                    IsGuard = UnitCategories.IsGuard(s.Def),
                    Tier = UnitTiers.NameOf(FormationPlan.TierOf(s.Def)),
                    IsTower = s.Def.IsTower,
                    TowerOwner = s.TowerOwner,
                    BodyRadius = UnitBody.BodyMeters(s.Def),
                    AttackValue = StatusMath.EffectiveAttack(baseAttack, statusAgg) + _statuses.SumAttackAdd(statuses),
                    ArmorValue = StatusMath.EffectiveArmor(
                        baseArmor + _statuses.SumArmorAdd(statuses), statusAgg),
                    AttackRemaining = s.Cd,
                    AttackSequence = s.AttackSequence,
                    ActiveVfx = s.Skills?.Slots.Find(slot => slot.Active && !string.IsNullOrEmpty(slot.Atom.VfxWhileActive))?.Atom.VfxWhileActive ?? "",
                    Charging = s.Charging,
                    AttackCooldown = StatusMath.AttackInterval(s.Def.AttackCooldown, statusAgg),
                    BaseAttackValue = baseAttack,
                    BaseArmorValue = baseArmor,
                    BaseAttackCooldown = s.Def.AttackCooldown,
                    AttackRange = RtsUnits.ToMeters(s.MaxRange),
                    Projectile = s.Def.Projectile,
                    AttackTypeName = CombatTypes.AttackName(s.Def.AttackType),
                    ArmorTypeName = CombatTypes.ArmorName(s.Def.ArmorType),
                    ControlStatuses = BuildCcViews(s.Control),
                    StatusImmune = s.Control.StatusImmune,
                    ControlText = s.Control.Describe(),
                    MoveSpeedMult = s.Control.SafeMoveMult,
                    AttackSpeedMult = s.Control.SafeAttackMult,
                });
            }
            view.Units = list.ToArray();
            return view;
        }

        // =================================================================
        // 小工具
        // =================================================================
        private BattleUnit Find(int id)
        {
            for (int i = 0; i < _units.Count; i++)
            {
                if (_units[i].Id == id) return _units[i];
            }
            return null;
        }

        private bool AnyEnemyWithin(BattleUnit s, double radius)
        {
            double r2 = radius * radius;
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit o = _units[i];
                if (!CanTarget(s, o)) continue;
                double dx = o.X - s.X;
                double dz = o.Z - s.Z;
                if (dx * dx + dz * dz <= r2) return true;
            }
            return false;
        }

        private int NearestEnemyUnit(BattleUnit s, double radius)
        {
            int best = -1;
            double bestD = radius * radius;
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit o = _units[i];
                if (!CanTarget(s, o)) continue;
                double dx = o.X - s.X;
                double dz = o.Z - s.Z;
                double d2 = dx * dx + dz * dz;
                if (d2 > bestD) continue;
                if (d2 < bestD - 1e-9 || (Math.Abs(d2 - bestD) <= 1e-9 && o.Id < best))
                {
                    bestD = d2;
                    best = o.Id;
                }
            }
            return best;
        }

        /// <summary>
        /// 本轮**真的被打掉**的防御塔座数（2026-12-04 BATON_04）。
        ///
        /// 为什么不能读 <see cref="View"/>：阵亡实体在快照里会被剔除（`KillUnit` 把 `WasAlive`
        /// 置 false），所以"遍历快照数 !Alive 的塔"永远数到 0 —— 这正是"每局拆塔 0.0 座"
        /// 这个假读数的第二个根因。这里直接读实体表：`WasAlive=false 且 Purged=false` 就是
        /// 本场被打死的（轮末清场抹掉的会被打上 Purged，不算）。
        /// </summary>
        public int TowersKilled(int side)
        {
            int n = 0;
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit s = _units[i];
                if (s.Side != side || s.Def == null || !s.Def.IsTower) continue;
                if (s.WasAlive || s.Purged) continue;
                n += 1;
            }
            return n;
        }

        /// <summary>
        /// 全图最近敌对实体（**不限半径，含 is_tower 的塔**）。
        /// 2026-12-04 BATON_04 的唯一用途：待机单位在局部圈里找不到目标时兜底，
        /// 保证"场上还有敌人就绝不停在原地"。没有敌人返回 -1（不会空转）。
        /// </summary>
        private int NearestHostileGlobal(BattleUnit s)
        {
            int best = -1;
            double bestD = double.MaxValue;
            for (int i = 0; i < _units.Count; i++)
            {
                BattleUnit o = _units[i];
                if (!CanTarget(s, o)) continue;
                double dx = o.X - s.X;
                double dz = o.Z - s.Z;
                double d2 = dx * dx + dz * dz;
                if (d2 < bestD - 1e-9 || (Math.Abs(d2 - bestD) <= 1e-9 && o.Id < best))
                {
                    bestD = d2;
                    best = o.Id;
                }
            }
            return best;
        }

        private bool Engaged(BattleUnit a, BattleUnit b)
        {
            double reach = a.MaxRange * 1.02;
            double dx = a.X - b.X;
            double dz = a.Z - b.Z;
            return dx * dx + dz * dz <= reach * reach;
        }

        private void ClampSquad(BattleUnit s)
        {
            Vec2 p = _route.ClampPoint(new Vec2((float)s.X, (float)s.Z), s.Radius);
            s.X = p.X;
            s.Z = p.Y;
        }

        private static double Dist(double ax, double az, double bx, double bz)
        {
            double dx = bx - ax;
            double dz = bz - az;
            return Math.Sqrt(dx * dx + dz * dz);
        }

        private static double NormalizeAngle(double a)
        {
            while (a > Math.PI) a -= Math.PI * 2.0;
            while (a < -Math.PI) a += Math.PI * 2.0;
            return a;
        }

        private static double Clamp01(double v)
        {
            if (double.IsNaN(v) || v <= 0.0) return 0.0;
            return v >= 1.0 ? 1.0 : v;
        }

        private static double Round2(double v) => Math.Round(v * 100.0) / 100.0;
    }
}
