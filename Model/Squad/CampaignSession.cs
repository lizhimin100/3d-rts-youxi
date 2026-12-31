using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>一张手牌（给 UI 画卡 + 可用性原因）。征召/建造/策略都用它。</summary>
    public sealed class HandCardEntry
    {
        /// <summary>手牌实例标识（普通牌就是 card_id；三合一产物带 @星级/+f/#序号）。</summary>
        public string Token = "";
        public string CardId = "";
        public string DisplayName = "";
        /// <summary>卡名 i18n key（BATON_12：新卡只写 key，界面走 ui.csv）。</summary>
        public string NameKey = "";
        public string DescKey = "";
        public string Rarity = "common";
        public bool Permanent;
        public bool Upgraded;
        /// <summary>打出自带废除："" / random / choose。</summary>
        public string Abolish = "";
        /// <summary>strategy / build / general（三类；兵/塔由兵种本身决定）。</summary>
        public string CardType = "";
        /// <summary>normal / exhaust / power / temp_free_this_turn。</summary>
        public string Lifecycle = "";
        public bool Ethereal;
        public string UnitId = "";
        public string UnitName = "";
        /// <summary>strategy 卡要求的落点策略（HUD 用来解释"为什么不能打在这"）。</summary>
        public string RequiredTileStrategy = "";
        /// <summary>立塔策略卡会立起的塔座数（卡面读数）。</summary>
        public int Towers;
        public string BuildingId = "";
        /// <summary>旧字段（grants 标签），只给老界面兜底。</summary>
        public string TargetTag = "";
        /// <summary>这张牌此刻生效的拖拽目标模式（已按 free_this_turn 走过 when_free 覆盖）。</summary>
        public string TargetMode = "";
        public int Star = 1;
        public int CostCp;
        /// <summary>这张牌现在打出去会产几名单兵（已含粮食层数与「加快训练」倍率）。</summary>
        public int Units;
        public int Cells;
        public bool InHand = true;
        public bool Available;
        public bool FreeThisTurn;
        public string Reason = "ok";
        /// <summary>面向玩家的拒绝码（<see cref="RejectCodes"/>）；available 时恒为 "ok"。</summary>
        public string Code = "ok";
        /// <summary>空 = 普通落子；非空 = 叠打目标格（轨道 1）。</summary>
        public int StackTile;

        /// <summary>BATON_05B：动作标签 recruit / fortify（空 = 无独立标签）；由 CardSemantics 唯一解析。</summary>
        public string ActionTag = "";
        /// <summary>BATON_05B：当前实例的语义关键词（去重，展示顺序：动作标签 → 转换/替换/追加 → 回响）。</summary>
        public readonly List<string> Keywords = new List<string>();

        // ---- BATON_F 附魔（卡面飘带 + 悬停链式提示）----
        public string EnchantmentId = "";
        public string EnchantNameKey = "";
        public string EnchantDescKey = "";
        public string EnchantIcon = "";
        public string EnchantEffect = "";
    }

    /// <summary>规划/执行阶段的会话快照（UI 只读这个 + BattleView）。</summary>
    public sealed class CampaignInfo
    {
        /// <summary>planning / executing / result。</summary>
        public string Phase = "planning";
        /// <summary>"" = 还没开打；battle = 正在打本轮；done = 本轮已结算。</summary>
        public string RoundKind = "";
        public int RoundIndex;
        public int PlanningIndex;
        public int Cp;
        public int CpStart;
        public int CpCap;
        /// <summary>指挥所给的 CP 上限加成（BATON_12）；真实上限 = CpCap + CpCapBonus。</summary>
        public int CpCapBonus;
        /// <summary>指挥所给的额外抽牌。</summary>
        public int ExtraDraw;
        /// <summary>战场人口（pop_weight 合计，= 本轮编成）。**没有上限**，只做读数。</summary>
        public int ArmyPop;
        /// <summary>
        /// **实时存活人口**（BATON_I-1）：战斗期每阵亡 1 名非塔单兵立刻减少；
        /// 结算瞬间 == 可分伤光点总数（同一份名册、同一条口径）。
        /// </summary>
        public int LiveArmyPop;
        public int ArmyUnits;
        /// <summary>本轮 defense 卡已经立起来的塔座数（规划期读数；塔不再由棋盘被动投射）。</summary>
        public int PlannedTowers;
        /// <summary>
        /// 规划期迷你防御塔摆位（2026-12-05 BATON_4）：每座塔一条世界坐标，
        /// 表现层照着在格子里立小模型；`Badge &gt; 0` 的那一座挂 `×N` 角标。
        /// </summary>
        public readonly List<TowerPreviewMark> PlannedTowerMarks = new List<TowerPreviewMark>();
        /// <summary>强制顺次填充格：tile / col / row（0 / -1 = 棋盘已满）。</summary>
        public int NextFillTile;
        public int NextFillCol;
        public int NextFillRow;
        /// <summary>本轮的免费高星建造牌张数（三合一产物）。</summary>
        public int MergeCards;
        public double TrainCountMult = 1.0;
        public int DrawPile;
        public int DiscardPile;
        public int HandCount;
        /// <summary>第 2 轮起每轮尝试抽几张（planning.json › hand.round_draw，CAMP_REFORGE_06A）。</summary>
        public int RoundDraw;
        /// <summary>手牌上限（planning.json › hand.max）。</summary>
        public int HandMax;
        /// <summary>首轮抽几张（planning.json › hand.opening_draw）。</summary>
        public int OpeningDraw;
        /// <summary>未打出的普通手牌跨规划回合保留（planning.json › hand.retain_unused_normal_cards，06A 恒为 true）。</summary>
        public bool RetainUnusedNormalCards = true;
        /// <summary>是否提供手动弃牌（planning.json › hand.manual_discard，06A 恒为 false）。</summary>
        public bool ManualDiscard;
        /// <summary>本轮抽牌途中触发过几次「弃牌堆洗回抽牌堆」（表现层据此播重洗演出）。</summary>
        public int ReshuffleThisRound;
        /// <summary>每张手牌的来源（draw / reshuffle；原样沿用上一次抽到时的来源），与 <see cref="Hand"/> 一一对应。</summary>
        public readonly List<string> HandSources = new List<string>();
        public int RoundsPlayed;
        /// <summary>
        /// 最近一轮是否是**僵持平局**（BATON_E）：60 秒到点、双方仍有活着的单位或塔。
        /// 表现层读到它在结算后播「平局」横幅，然后照常回规划继续下一轮。
        /// </summary>
        public bool LastRoundDraw;
        public string Outcome = "";
        public double PlayerBaseHp;
        public double EnemyBaseHp;
        public string DefeatRecord = "";
        /// <summary>敌方意图/状态（明牌；只有兵种/人数/定位，不给战力数字）。</summary>
        public readonly List<string> EnemyComp = new List<string>();
        /// <summary>
        /// 玩家本体的 Buff / Debuff（BATON_9）。规划期/战斗期都可查看；
        /// 开战时这一份会整份拍给己方全部单位与防御塔。
        /// </summary>
        public readonly List<ActiveStatus> PlayerStatuses = new List<ActiveStatus>();
        /// <summary>敌人本体（1~3 名；空 = 本关没有敌人本体，走旧的基地对基地口径）。</summary>
        public readonly List<EnemyBodyInfo> Enemies = new List<EnemyBodyInfo>();
        /// <summary>战后分伤草稿（null = 不在分伤态）。</summary>
        public AllocationInfo Allocation;
        public readonly List<string> Hand = new List<string>();
        public readonly List<HandCardEntry> HandCards = new List<HandCardEntry>();
        /// <summary>永久牌（BATON_12）：打出的卡 id，顺序 = 打出顺序（棋盘常驻徽标读它）。</summary>
        public readonly List<string> PermanentCards = new List<string>();
        /// <summary>待选废除（BATON_12）：null = 没有浮层；否则玩家必须点一张。</summary>
        public AbolishChoiceInfo AbolishChoice;
        public readonly List<string> Log = new List<string>();
    }

    /// <summary>指定废除浮层的只读快照（token / 卡 id 一一对应）。</summary>
    public sealed class AbolishChoiceInfo
    {
        public string SourceCardId = "";
        public readonly List<string> Tokens = new List<string>();
        public readonly List<string> CardIds = new List<string>();
    }

    /// <summary>一名敌人本体的只读快照（敌人本体栏的唯一数据源）。</summary>
    public sealed class EnemyBodyInfo
    {
        public int Index;
        public string Id = "";
        /// <summary>名字的 i18n key；界面用 I18n.t(name_key) 取，不读中文字面量。</summary>
        public string NameKey = "";
        public string Portrait = "";
        public string Faction = "";
        public string DescKey = "";
        /// <summary>失败气泡台词 key（BATON_14：头像裂开瞬间的遗言）。</summary>
        public string DefeatBubbleKey = "";
        public int Hp;
        public int MaxHp;
        public int Block;
        public int BlockCap;
        public int Threat;
        public bool Alive = true;
        /// <summary>本轮意图（阵亡后为 null）。</summary>
        public EnemyIntentPlan Intent;
        // 只读意图摘要，使用本轮已展开的载荷，不参与生成和结算。
        public int AttackPopulation;
        public int FortificationCount;
        public bool MagicRanged;
        /// <summary>本体级 Buff / Debuff（BATON_9，规划期/战斗期都可查看）。</summary>
        public readonly List<ActiveStatus> Statuses = new List<ActiveStatus>();
    }

    /// <summary>分伤面板里的一行（数字分配器的唯一数据源）。</summary>
    public sealed class AllocationRowInfo
    {
        public int Index;
        public string Id = "";
        public string NameKey = "";
        public int Amount;
        /// <summary>本轮最多能吸收多少（Hp + Block）。</summary>
        public int Cap;
        public int Hp;
        public int MaxHp;
        public int Block;
        public bool Alive = true;
        /// <summary>BATON_06PD：当前分配经被动（alert 等）减伤后的实际生效伤害（分配器预览用）。</summary>
        public int EffectiveAmount;
        /// <summary>BATON_06PD：当前分配下该敌人的预览剩余血量（扣格挡 → 扣有效伤害）。</summary>
        public int PreviewHp;
        /// <summary>BATON_06PD：该敌人本轮是否仍受 alert 减伤（确认提交前恒真，预览/取消不消耗）。</summary>
        public bool AlertActive;
    }

    /// <summary>战后分伤快照（草稿 + 可用点数 + 最近一次拒绝原因）。</summary>
    public sealed class AllocationInfo
    {
        public bool Pending;
        public int Pool;
        public int Allocated;
        public int Remaining;
        /// <summary>
        /// BATON_F_FIX：现在能不能按【确认轰击】—— 点数分完了，或每个活敌人都已经必死
        /// （多余点数无处可用，允许把剩下的直接作废）。界面拿它决定按钮禁用态。
        /// </summary>
        public bool CanConfirm;
        /// <summary>ok / over_pool / dead_target / negative / lethal_enough / unspent / no_target。</summary>
        public string Reason = "ok";
        public readonly List<AllocationRowInfo> Rows = new List<AllocationRowInfo>();
    }

    /// <summary>格子详情（规划期点击格子浮窗的唯一数据源，只读）。</summary>
    public sealed class TileInfo
    {
        public int Tile;
        public int Col;
        public int Row;
        public bool Active;
        public bool Empty = true;
        public bool Placeable;
        public bool NextFill;
        public string BuildingId = "";
        /// <summary>建筑实例身份（CAMP_REFORGE_04；0 = 空格）。</summary>
        public int BuildingInstance;
        /// <summary>本轮剩余 / 上限行动（空格 = 0）。</summary>
        public int ActionsLeft;
        public int ActionsMax;
        public string BuildingName = "";
        public string BuildingKind = "";
        /// <summary>本格授予的地块策略（barracks_recruit / watchtower_defense / archery_recruit）。</summary>
        public string TileStrategy = "";
        /// <summary>九格身份（A1..B4；非法格为空）。</summary>
        public string CellId = "";
        /// <summary>CAMP_REFORGE_05B：本格的正式支援关系（我支援谁 / 谁支援我，含解析后的实际效果）。</summary>
        public readonly List<TileSupportLinkInfo> SupportLinks = new List<TileSupportLinkInfo>();
        /// <summary>BATON_09A D5：本格统一合并后的策略列表（建筑绑定 + 地块绑定，供图标墙与悬停读取）。</summary>
        public readonly List<TileStrategyView> StrategyViews = new List<TileStrategyView>();
        /// <summary>BATON_09A：本格地块绑定实例数（不含建筑绑定）。</summary>
        public int TileBoundCount;
        public int FormalRecruitsThisRound;
        public int FormalFortifiesThisRound;
        /// <summary>BATON_09A D5：本格当前生产命令的计算后预览（先产出入/座数再列策略）。</summary>
        public readonly List<TileProductionSummaryRow> ProductionRows = new List<TileProductionSummaryRow>();
        /// <summary>本格建筑是否带「同排紧邻单格」支援策略（无支援对象时界面可提示"当前无合法目标"）。</summary>
        public bool SupportCapable;
        public int Star;
        public int Stack;
        public int UnitsAdd;
        public double RangeAdd;
        /// <summary>层名 → 层数（food / vision / …）。</summary>
        public readonly Dictionary<string, int> Layers = new Dictionary<string, int>(StringComparer.Ordinal);
        public readonly List<string> Tags = new List<string>();
        public readonly List<TileGarrison> Garrison = new List<TileGarrison>();
        public int GarrisonUnits;
    }

    /// <summary>格子上待命的一批单位（按兵种聚合）。</summary>
    /// <summary>格子生产预览汇总行（按命令 + 兵种 + 星级聚合；人数/座数来自 Model 真产线预览，界面不重算）。</summary>
    public sealed class TileProductionSummaryRow
    {
        public string Command = "";
        public string UnitId = "";
        public string DisplayName = "";
        public int Star = 1;
        public int Units;
        public bool IsTower;
    }

    public sealed class TileGarrison
    {
        public string UnitId = "";
        public string DisplayName = "";
        public int Count;
        public int Star;
    }

    /// <summary>
    /// 一条支援关系的只读情报（CAMP_REFORGE_05B）：`direction` = out（本格支援对面）/ in（对面支援本格）。
    /// 效果是按来源星级解析后的真实数值，界面只做 I18n 排版，不重算。
    /// </summary>
    public sealed class TileSupportLinkInfo
    {
        public string Direction = "out";
        public int OtherTile;
        public string OtherCellId = "";
        public string OtherDef = "";
        public int OtherStar = 1;
        public string StrategyId = "";
        public string Capability = "";
        public readonly List<TileSupportEffectInfo> Effects = new List<TileSupportEffectInfo>();
    }

    /// <summary>支援关系里的一条解析后效果（字段与 StrategyEffect 同口径）。</summary>
    public sealed class TileSupportEffectInfo
    {
        public string Op = "";
        public string UnitId = "";
        public int Count;
        public string StatusId = "";
        public int Stacks;
        public string Capability = "";
        public string Layer = "";
    }

    /// <summary>
    /// 一局战役的"规划 + 单场战斗"会话（UI 的唯一入口）。
    ///
    /// 2026-11-27 冻结后规则全部下沉：
    ///   · 规划/建造/升星/征召 → <see cref="BoardSession"/>（按列填满 / 叠打 / 三合一 / 出生烙印）；
    ///   · 三段状态机（布阵倒计时 → 死斗 → 结算）→ <see cref="BattleSim"/>；
    ///   · 幸存 pop_weight 结算 → <see cref="RoundResolver"/>。
    ///
    /// 这个类只做三件事：把 UI 的调用翻译成上面三层的调用、维护"每轮开场重建战斗内核"的会话状态、
    /// 组装只读快照。它**不写任何战斗/规划公式**。
    /// </summary>
    public sealed class CampaignSession : ICardEffectSink
    {
        public readonly BattleArena Arena;
        public readonly BoardSession Board;
        /// <summary>当前这一场的战斗内核（每轮新建，避免 finished/time/stats 跨轮残留）。</summary>
        public BattleSim Battle { get; private set; }
        public readonly bool InstantTrain;
        public readonly BattleTuning Tuning;
        /// <summary>状态注册表（status_effects.json）：战斗内核每条快照都用它求值。</summary>
        public readonly StatusCatalog Statuses;
        /// <summary>天赋注册表（talents.json）：默认空表；只影响头顶天赋栏与 ApplyTalent 校验。</summary>
        public readonly TalentCatalog Talents;
        /// <summary>
        /// **玩家本体**（BATON_9）：力量/敏捷/虚弱/力竭/脆弱/易伤与下回合升降都挂在这里。
        /// 每轮开战部署时整份拍给己方全部单位与防御塔；回合结束倒计时。
        /// </summary>
        public readonly PlayerBodyState Player;
        /// <summary>
        /// 敌人本体聚合（2026-11-28 第 5 棒）。**null = 本关没有敌人本体**，
        /// 走旧的"基地血对基地血"口径（level_1 这类旧关卡照旧能跑）。
        /// </summary>
        public readonly EnemyRun Enemies;
        /// <summary>上一轮的敌人本体阵容（分伤草稿用：只读，不参与规则）。</summary>
        public EnemyRun EnemyRun => Enemies;

        private readonly UnitCatalog _units;
        private readonly CombatRules _rules;
        private readonly PlanningConfig _planning;
        private readonly int _seed;
        private double _playerHpMax;
        private readonly double _enemyHpMax;

        public PlanningMatch Match => Board.Match;

        private readonly List<string> _log = new List<string>();
        private readonly List<RoundResult> _roundResults = new List<RoundResult>();
        private ArmyPlan _plan = new ArmyPlan();
        private double _playerHp;
        private double _enemyHp;
        private bool _executing;
        private bool _settled = true;
        private int _roundIndex = -1;
        private string _outcome = "";
        /// <summary>上一轮结算打出的分伤点数（0 = 这轮没打出去）。</summary>
        private int _lastPool;
        /// <summary>清场前定格的实时存活人口（BATON_I-1：分伤期 HUD 与光点总数同源）。</summary>
        private int _lastLivePop;
        /// <summary>
        /// 上一轮是否**僵持平局**（BATON_E）：60 秒到点、双方都还有活着的单位或塔。
        /// 平局轮次不改基地血、不产生光点、也不结束远征 —— 表现层据此播「平局」横幅后回规划。
        /// </summary>
        private bool _lastRoundDraw;
        /// <summary>最近一次确认分伤的战报摘要（表现层跳字用）。</summary>
        private string _allocSummary = "";
        /// <summary>BATON_E：本局已研究的付费科技（每轮开战前灌给新的 BattleSim）。</summary>
        private TechCatalog _techs = TechCatalog.Empty;
        private readonly List<string> _researchedTechs = new List<string>();

        public CampaignSession(
            UnitCatalog units,
            CombatRules rules,
            PlanningConfig planning,
            BattleArena arena,
            int seed,
            bool instantTrain,
            double playerBaseHp = -1.0,
            double enemyBaseHp = -1.0,
            IDictionary<string, object> tuning = null,
            StatusCatalog statuses = null,
            TalentCatalog talents = null,
            EnemyCatalog enemyCatalog = null,
            IReadOnlyList<DeckCardSpec> deck = null,
            double playerBaseHpMax = -1.0)
        {
            Arena = arena ?? throw new ArgumentNullException(nameof(arena));
            InstantTrain = instantTrain;
            Tuning = BattleTuning.FromDict(tuning);
            Statuses = statuses ?? StatusCatalog.Empty;
            Talents = talents ?? TalentCatalog.Empty;
            Player = new PlayerBodyState(Statuses);

            var notes = new List<string>();
            Board = BoardSession.Create(planning, units, arena.ShellDict, arena.LayoutDict, seed, notes, deck);
            Board.Sink = this;
            _log.AddRange(notes);

            _units = units;
            _rules = rules;
            _planning = planning;
            _seed = seed;
            _playerHp = playerBaseHp >= 0.0 ? playerBaseHp : arena.PlayerBaseHp;
            _enemyHp = enemyBaseHp >= 0.0 ? enemyBaseHp : arena.EnemyBaseHp;
            // 长局（BATON_13）：本体上限由 RunState 的 max_hp 决定，绝不因为"带伤进战斗"把上限缩小。
            _playerHpMax = playerBaseHpMax >= 0.0
                ? Math.Max(playerBaseHpMax, _playerHp)
                : Math.Max(_playerHp, arena.Level != null ? arena.Level.PlayerBaseHp : _playerHp);
            _enemyHpMax = Math.Max(_enemyHp, arena.Level != null ? arena.Level.EnemyBaseHp : _enemyHp);

            // 敌人本体：只有关卡带 enemies 编组 + 注册表可用时才启用。
            if (enemyCatalog != null && arena.Level != null && arena.Level.HasEnemies)
            {
                Enemies = new EnemyRun(enemyCatalog, arena.Level.Enemies, seed ^ 0x6C8E9CF5, Statuses);
                if (Enemies.Bodies.Count > 0)
                {
                    _enemyHp = Enemies.TotalHp;
                    _enemyHpMax = Math.Max(Enemies.TotalMaxHp, 1);
                    _log.Add($"enemies:{Enemies.Bodies.Count}:hp={Enemies.TotalHp}");
                }
            }

            Battle = NewPlanningBattle();
            SyncArenaBuildings();
        }

        /// <summary>
        /// BATON_13：长局开局装填（必须在第一次 <see cref="BeginPlanning"/> 之前调用）。
        /// 把持久牌组复制进本场牌堆，并用 RunState 的本体血量/上限覆盖关卡默认值。
        /// 战斗内的黏液 / 废除 / 升级都只活在这份副本里，绝不回写持久牌组。
        /// </summary>
        public void ApplyRunLoadout(IReadOnlyList<DeckCardSpec> deck, double playerHp, double playerHpMax)
        {
            if (deck != null) Board.Match.ReplaceDeck(deck);
            if (playerHp >= 0.0) _playerHp = playerHp;
            if (playerHpMax >= 0.0) _playerHpMax = Math.Max(playerHpMax, _playerHp);
            if (Battle != null) Battle.SetBaseHp(_playerHp, _enemyHp, _playerHpMax, _enemyHpMax);
            _log.Add($"run-loadout:deck={Match.DrawPile.Count}:hp={_playerHp:0}/{_playerHpMax:0}");
        }

        /// <summary>本关是否走"多敌人本体"口径。</summary>
        /// <summary>BATON_06PD：本场可被「抢劫」的玩家金币（由长局/调用方同步；独立对战默认 0）。</summary>
        public int PlayerGold { get; private set; }
        /// <summary>BATON_06PD：本场已领取的强盗退赃金币（精确等于实际被偷金额）。</summary>
        public int RobberyRefundClaimed { get; private set; }
        /// <summary>BATON_06PD：当前待领取退赃（打败强盗本体后生成）。</summary>
        public int RobberyRefundReady => Enemies != null ? Enemies.RobberyRefundReady : 0;
        /// <summary>BATON_06PD：同步玩家当前金币（长局开战前调用；抢劫最多偷到 0 为止）。</summary>
        public void SetPlayerGold(int gold)
        {
            PlayerGold = Math.Max(0, gold);
            if (Enemies != null) Enemies.SetPlayerGold(PlayerGold);
        }

        public bool HasEnemies => Enemies != null && Enemies.Bodies.Count > 0;
        /// <summary>敌人本体是否全部阵亡（**整场胜利的唯一判据**）。</summary>
        public bool AllEnemiesDead => HasEnemies && Enemies.AllDead;
        /// <summary>分伤草稿是否还挂着（确认后转 false）。</summary>
        public bool AllocationPending => Enemies != null && Enemies.PendingAllocation;
        /// <summary>当前阶段：allocation / executing / planning（UI 只读这个，不自己推）。</summary>
        public string PhaseName
        {
            get
            {
                if (AllocationPending) return "allocation";
                return _executing ? "executing" : "planning";
            }
        }

        // 结算会清场，先交出最后一帧供光团定位。倒计时不推进模拟时间。
        public BattleView FastForwardCurrentBattleToSettlement()
        {
            if (!_executing || _settled || Battle.Finished ||
                (!Battle.Frozen && Battle.Phase != BattlePhases.CombatActive)) return null;
            Battle.SkipCountdown();
            int limit = (int)Math.Ceiling(Battle.TimeLimit / BattleSim.Dt) + 16;
            while (!Battle.Finished && limit-- > 0) Battle.Step(BattleSim.Dt);
            if (!Battle.Finished) throw new InvalidOperationException("战斗未在时限内结算");
            var final = Battle.View();
            Battle.DrainHits();
            SettleRound();
            return final;
        }

        public bool Executing => _executing;
        public IReadOnlyList<string> Log => _log;
        /// <summary>"" = 规划中；battle = 本轮战斗中；done = 本轮已结算。</summary>
        public string RoundKind { get; private set; } = "";
        public int RoundIndex => _roundIndex;
        public string Outcome => _outcome;
        public IReadOnlyList<RoundResult> Rounds => _roundResults;
        public string DefeatRecord { get; private set; } = "";

        /// <summary>
        /// 规划期的战斗内核：**整场冻结**（PlanningMode=true），只用来在格子里陈列、
        /// 让玩家看到"这一格现在站了多少人"。它不会推进、不会互相推挤。
        /// </summary>
        private BattleSim NewPlanningBattle()
        {
            var battle = new BattleSim(_units, _rules, Arena, _planning, _seed ^ 0x5F3759DF, Tuning, Statuses, Talents);
            battle.PlanningMode = true;
            battle.SetBaseHp(_playerHp, _enemyHp, _playerHpMax, _enemyHpMax);
            return battle;
        }

        // =================================================================
        // 规划
        // =================================================================
        public void BeginPlanning()
        {
            // 上一轮的分伤没确认就跑下一轮？先让确定性 AI 收尾（无头/自动模式走这条），
            // 绝不把"没分完的伤害"吞掉 —— 规则上分伤必须结清才能进下一轮。
            if (AllocationPending) AutoConfirmAllocation();
            _executing = false;
            _settled = true;
            RoundKind = "";
            _lastPool = 0;
            _lastLivePop = 0;
            Board.BeginPlanning();
            // BATON_06PD reckless：上一轮强盗本体小队打掉玩家血 → 下一轮规划 CP -1（不叠加）。
            if (Enemies != null)
            {
                int cpPenalty = Enemies.ConsumeCpPenalty();
                if (cpPenalty > 0)
                {
                    Board.Match.ApplyCpPenalty(cpPenalty);
                    _log.Add($"enemy-cp-penalty:{cpPenalty}");
                }
            }
            _plan = new ArmyPlan();
            Battle = NewPlanningBattle();
            Battle.SetArmyModifiers(_plan.Modifiers);
            // 每轮规划开始：先结算"下回合获得/失去力量敏捷"，再抽意图（明牌）。
            Player.BeginRound();
            if (Enemies != null)
            {
                // BATON_12：上一轮战斗结束时敌方施加的负面，**现在**才挂到玩家本体。
                int flushed = Enemies.FlushPendingDebuffs(Player);
                if (flushed > 0) _log.Add($"enemy-debuff:applied:{flushed}");
                Enemies.BeginRoundStatuses();
                Enemies.RollIntents();
            }
            _log.Add($"planning:{Match.PlanningIndex}:eco+{Board.LastEconomyCp}");
            if (Enemies != null) _log.Add("enemy-intents:" + Enemies.Describe());
        }

        /// <summary>
        /// 打一张 attack/defense 牌。即时模式下产出的每一批立刻落到对应格子的安全阵列区（表现层预览）；
        /// 真正的军队在每轮开场由 ArmyPlan 统一落地（**塔不预览**：它是本场战斗实体，开战时才立起来）。
        /// `tile = 0` = 老口径（所有带匹配 tile_strategy 的格子各产一批）；`tile &gt; 0` = 只对拖到的这一格生效。
        /// </summary>
        public int PlayActivateCard(string token, int tile = 0)
        {
            if (_executing) return 0;
            var produced = new List<PlannedSquad>();
            int n = Board.PlayActivate(token, tile, produced);
            if (InstantTrain && n > 0)
            {
                Battle.PlanningMode = true;
                for (int i = 0; i < produced.Count; i++)
                {
                    PlannedSquad sq = produced[i];
                    if (sq.IsTower) continue;          // 塔进战场由 SpawnArmy 统一摆位，规划期不预览
                    int cell = sq.SourceTile;
                    if (cell <= 0) continue;
                    Battle.AddUnitsAtTile(0, sq.UnitId, sq.Star, cell, sq.SourceBuilding,
                        Math.Max(sq.Units, 1), sq.RangeAdd, sq.UnitsAdd);
                }
            }
            _log.Add($"activate:{token}->{n}");
            return n;
        }

        /// <summary>
        /// 拖拽出牌的**唯一执行口**（界面松手只调这一个）。
        /// 先问 <see cref="BoardSession.CheckTarget"/>，不合法就直接返回原因，**一帧状态都不改**。
        /// </summary>
        public bool CanStartCardDrag => !_executing && !AllocationPending && Board.PlanningActive && _outcome == "";

        public PlayResult PlayCardAt(string token, int tile)
        {
            if (!CanStartCardDrag)
            {
                return new PlayResult { Token = token ?? "", Reason = TargetReasons.NotInHand, Tile = tile };
            }
            int armyBefore = Match.Army.Count;
            int towersBefore = Board.TowerSquads.Count;
            PlayResult result = Board.PlayAt(token, tile);
            if (!result.Ok) return result;

            // 即时模式：新产出的每一批立刻落到目标格的安全阵列区（表现层预览；塔不预览）。
            if (InstantTrain && Match.Army.Count > armyBefore)
            {
                Battle.PlanningMode = true;
                for (int i = armyBefore; i < Match.Army.Count; i++)
                {
                    PlannedSquad sq = Match.Army[i];
                    if (sq.IsTower || sq.SourceTile <= 0) continue;
                    Battle.AddUnitsAtTile(0, sq.UnitId, sq.Star, sq.SourceTile, sq.SourceBuilding,
                        Math.Max(sq.Units, 1), sq.RangeAdd, sq.UnitsAdd);
                }
            }
            _ = towersBefore;
            SyncArenaBuildings();
            _log.Add($"play:{token}@{result.Tile}<{result.Mode}>kind={result.Kind} " +
                     $"produced={result.Produced} towers={result.Towers}");
            return result;
        }

        /// <summary>只读判定（拖动时每帧问，绝不改状态）：这一格能不能打这张牌。</summary>
        public TargetCheck TargetOf(string token, int tile)
        {
            if (_executing)
            {
                return new TargetCheck { Token = token ?? "", Tile = tile, Reason = TargetReasons.NotInHand };
            }
            return Board.CheckTarget(token, tile);
        }

        /// <summary>
        /// 打一张建造牌到**指定格**（2026-12-04 BATON_3：建造牌必须指哪建哪）。
        /// tile = 0 / 非空格 / 异名异星建筑格 → 直接失败，不扣 CP 不丢牌。
        /// 合法落点清单走 <see cref="BoardSession.GetValidBuildTargets"/>（HUD 高亮读同一份）。
        /// </summary>
        public bool PlayBuildCardAt(string token, int tileIndex)
        {
            if (_executing) return false;
            int tile = Board.PlaceBuild(token, tileIndex);
            if (tile <= 0) return false;
            SyncArenaBuildings();
            _log.Add($"build:{token}@{tile}");
            return true;
        }

        /// <summary>
        /// BATON_08：独立蓝图系统退役。保留签名供旧调用点兼容，不再绑定 / 读取任何蓝图状态。
        /// </summary>
        public bool ApplyRunBlueprints(ExpeditionBlueprints blueprints)
        {
            _ = blueprints;
            _log.Add("run-blueprints:retired");
            return true;
        }

        /// <summary>BATON_08：旧蓝图栏 5 槽快照（已退役，恒空）。</summary>
        public List<BlueprintSlotInfo> BlueprintSlots() => new List<BlueprintSlotInfo>();

        /// <summary>BATON_08：旧蓝图拖拽目标（已退役，恒空）。</summary>
        public BlueprintTargets BlueprintTargetsFor(string blueprintId) => new BlueprintTargets();

        /// <summary>BATON_08：旧蓝图预览（已退役，恒不可用）。</summary>
        public BlueprintPreview PreviewBlueprint(string blueprintId, int tile)
        {
            return Board.PreviewBlueprint(blueprintId, tile);
        }

        /// <summary>BATON_08：旧蓝图执行（已退役，恒拒绝且零副作用）。</summary>
        public BlueprintResult ExecuteBlueprintAt(string blueprintId, int tile)
        {
            return Board.ExecuteBlueprint(blueprintId, tile);
        }

        /// <summary>拆除：空出的格子成为下一个顺次填充位。</summary>
        public bool DemolishBuilding(int tile)
        {
            if (_executing) return false;
            bool ok = Board.Demolish(tile);
            if (ok) SyncArenaBuildings();
            return ok;
        }

        /// <summary>
        /// CAMP_REFORGE_04 建筑操作预览（只读）：移动 / 交换 / 同名合并的唯一判定口。
        /// 非规划阶段一律拒绝（NotPlanning），不碰任何状态。
        /// </summary>
        public BuildingOpPreview PreviewBuildingOp(int fromTile, int toTile, int fromId = 0, int toId = 0)
        {
            if (_executing)
            {
                return new BuildingOpPreview
                {
                    FromTile = fromTile,
                    ToTile = toTile,
                    Reason = BuildingOpReasons.NotPlanning,
                };
            }
            return Board.PreviewBuildingOp(fromTile, toTile, fromId, toId);
        }

        /// <summary>
        /// CAMP_REFORGE_04 建筑操作正式执行：重新核实当前棋盘/身份/行动，一次落盘。
        /// 失败 = 零变化；成功后同步战场建筑账本（表现层据此重建）。
        /// </summary>
        public BuildingOpResult ExecuteBuildingOp(int fromTile, int toTile, int fromId = 0, int toId = 0)
        {
            if (_executing)
            {
                return new BuildingOpResult
                {
                    FromTile = fromTile,
                    ToTile = toTile,
                    Reason = BuildingOpReasons.NotPlanning,
                };
            }
            BuildingOpResult result = Board.ExecuteBuildingOp(fromTile, toTile, fromId, toId);
            if (result.Ok)
            {
                SyncArenaBuildings();
                _log.Add($"building-op:{result.Line()}");
            }
            return result;
        }

        /// <summary>BATON_09A D4：建筑主动行动合法目标格（转发 BoardSession.GetValidActiveTargets，执行期恒空）。</summary>
        public List<int> GetValidActiveTargets(int fromTile)
        {
            if (_executing) return new List<int>();
            return Board.GetValidActiveTargets(fromTile);
        }

        /// <summary>BATON_09A D4：执行建筑主动行动（转发 BoardSession.ExecuteBuildingActive，消耗 1 次建筑行动）。</summary>
        public BuildingActiveResult ExecuteBuildingActive(int fromTile, int toTile, string actionId = "")
        {
            if (_executing)
            {
                return new BuildingActiveResult
                {
                    Ok = false,
                    Reason = BuildingOpReasons.NotPlanning,
                    FromTile = fromTile,
                    ToTile = toTile,
                };
            }
            BuildingActiveResult r = Board.ExecuteBuildingActive(fromTile, toTile, actionId);
            if (r.Ok)
            {
                SyncArenaBuildings();
                _log.Add("building-active:" + r.Line());
            }
            return r;
        }

        /// <summary>BATON_09A D5：统一建筑选择目标（一次给齐移动/交换/合并/主动/重叠；执行期恒空有效位）。</summary>
        public BuildingSelectionTargets GetSelectionTargets(int fromTile)
        {
            if (_executing) return new BuildingSelectionTargets { FromTile = fromTile };
            return Board.GetSelectionTargets(fromTile);
        }

        /// <summary>
        /// **把本局已研究的科技灌进战役**（BATON_E）：长局每进一场战斗前调一次；
        /// 科技只影响**己方**单位（`side == 0`），敌我数值不对称由 tag 过滤天然保证。
        /// </summary>
        public void SetTechs(TechCatalog catalog, IEnumerable<string> researched)
        {
            _techs = catalog ?? TechCatalog.Empty;
            _researchedTechs.Clear();
            if (researched != null)
            {
                foreach (string id in researched)
                {
                    if (!string.IsNullOrEmpty(id)) _researchedTechs.Add(id);
                }
            }
            // 已经建好的 Battle（同轮重开）也要立刻同步。
            if (Battle != null) Battle.SetTechs(_techs, _researchedTechs);
        }

        /// <summary>收规划：把 Army 固化成 ArmyPlan（军队在每轮开场统一落地）。</summary>
        public void EndPlanning(bool spawnArmy = true)
        {
            _ = spawnArmy;
            Board.EndPlanning();
            _plan = Board.BuildArmyPlan();
            Battle.SetModifiers(Match.Mods, null);
            Battle.SetArmyModifiers(_plan.Modifiers);
            _log.Add($"planning:end army={_plan.UnitCount} towers={_plan.Towers.Count}");
        }

        // =================================================================
        // 执行：**每轮一场**（三段状态机）
        // =================================================================
        /// <summary>开打本轮（第 N 轮的第一场，也是唯一一场）。</summary>
        public void BeginRound()
        {
            if (_settled) _roundIndex += 1;
            StartRound(Math.Max(_roundIndex, 0), "battle");
        }

        /// <summary>结算本轮：扣基地血、清场、给出胜负；下一轮请先 <see cref="BeginPlanning"/>。</summary>
        public void SettleRound()
        {
            // BATON_12「掠夺」：结算前先把本场击杀流水读走 —— 带掠夺的单位每杀 1 名非塔单位计 1 层。
            CollectPlunderKills();
            if (!_settled) SettleCurrent(true);
            Battle.PurgeSide(1);
            Battle.PurgeSide(0);
            _executing = false;
            RoundKind = "done";
            _log.Add("round:settled");

            // BATON_9：回合结束 = 持续型 Debuff 层数 -1（虚弱/力竭/脆弱/易伤）。
            // 力量/敏捷是整场 Buff，不倒计时；下回合增减在 BeginPlanning 结算。
            Player.EndRound();
            if (Enemies != null) Enemies.EndRoundStatuses();

            // 打赢了（有幸存 + 至少 1 名存活敌人本体）→ 进入 DamageAllocation 子阶段。
            if (HasEnemies && _outcome == "" && _lastPool > 0 && Enemies.AliveCount > 0)
            {
                DamageAllocation draft = Enemies.BeginAllocation(_lastPool);
                if (draft != null)
                {
                    RoundKind = "allocation";
                    _log.Add($"allocation:begin:pool={draft.Pool}:alive={Enemies.AliveCount}" +
                             $":prefilled=none");
                }
            }
            // BATON_06PD summon_minions：本轮结算完再召唤（不影响已结算的本轮军队，下一轮正常组装）。
            if (HasEnemies)
            {
                int summoned = Enemies.ResolveRoundEnd();
                if (summoned > 0) _log.Add($"summon_minions:+{summoned}");
            }
        }

        // =================================================================
        // 战后分伤（DamageAllocation 子阶段）
        // =================================================================
        /// <summary>
        /// 掠夺层数结算（BATON_12）：本场击杀流水里，凶手带 `plunder` 且死者**不是塔**的，
        /// 每 1 名计 1 层；层数进 EnemyRun，下一轮 BuildBattlePlan 会额外刷出等量豺狼人掠夺者。
        /// 防御塔明确排除（塔是格挡的物理形态，不是"人"）。
        /// </summary>
        private void CollectPlunderKills()
        {
            if (!HasEnemies || Battle == null) return;
            int plunder = CountPlunderKills(Battle.Kills);
            if (plunder > 0)
            {
                Enemies.AddPlunderKills(plunder);
                _log.Add($"plunder:+{plunder}");
            }
        }

        /// <summary>
        /// 掠夺计数的唯一规则：凶手是敌方（side=1）且带掠夺被动，死者**不是防御塔**，每名计 1 层。
        /// 抽成静态函数只为让 `--check` 能用构造出来的击杀流水反着验（塔必须被排除）。
        /// </summary>
        internal static int CountPlunderKills(IReadOnlyList<BattleKill> kills)
        {
            if (kills == null) return 0;
            int n = 0;
            for (int i = 0; i < kills.Count; i++)
            {
                BattleKill k = kills[i];
                if (k.KillerSide != 1 || !k.KillerPlunder || k.VictimIsTower) continue;
                n += 1;
            }
            return n;
        }

        /// <summary>指定废除浮层是否挂着（界面据此弹 HandCardPicker）。</summary>
        public bool AbolishChoicePending => Match.PendingChoice != null;

        /// <summary>浮层里点一张：移入废牌堆（唯一入口）。</summary>
        public bool ChooseAbolish(string token) => Match.ChooseAbolish(token);

        // ---- ICardEffectSink：局级卡牌效果（BATON_12）----
        void ICardEffectSink.OnPlayerHpLost(int amount)
        {
            if (amount <= 0) return;
            _playerHp = Math.Max(0.0, _playerHp - amount);
            _log.Add($"player-hp:-{amount}→{_playerHp:0.#}");
        }

        void ICardEffectSink.OnSelfStatus(string statusId, int stacks)
        {
            if (string.IsNullOrEmpty(statusId) || stacks == 0) return;
            Player.Statuses.Apply(statusId, stacks);
            _log.Add($"self-status:{statusId}x{stacks}");
        }

        void ICardEffectSink.OnEnemyStatus(string statusId, int stacks)
        {
            if (string.IsNullOrEmpty(statusId) || stacks == 0 || Enemies == null) return;
            int n = 0;
            for (int i = 0; i < Enemies.Bodies.Count; i++)
            {
                EnemyBodyState b = Enemies.Bodies[i];
                if (!b.Alive || b.Statuses == null) continue;
                if (b.Statuses.Apply(statusId, stacks)) n += 1;
            }
            _log.Add($"enemy-status:{statusId}x{stacks}→{n}");
        }

        void ICardEffectSink.OnStrategyPlayed()
        {
            if (Enemies == null) return;
            int raged = Enemies.OnPlayerStrategyPlayed();
            if (raged > 0) _log.Add($"rage:+{raged}");
        }
        /// <summary>分伤草稿（null = 不在分伤态）。表现层只读这一份。</summary>
        public DamageAllocation AllocationDraft => Enemies != null ? Enemies.Draft : null;

        /// <summary>
        /// **截图/自检专用**：不经战斗直接挂一张分伤草稿（真实 <see cref="EnemyRun.BeginAllocation"/>），
        /// 让 3 敌同场的分配器与光团有一个可操作的真实状态。正式玩法只从战斗收场进入分伤。
        /// </summary>
        public bool DebugEnterAllocation(int pool)
        {
            if (!HasEnemies || Enemies.AliveCount == 0) return false;
            if (pool <= 0) pool = 8;
            _lastPool = pool;
            _lastLivePop = Battle != null ? Battle.LivePop(0) : 0;
            DamageAllocation draft = Enemies.BeginAllocation(pool);
            if (draft == null) return false;
            RoundKind = "allocation";
            _log.Add($"debug:allocation:pool={pool}:alive={Enemies.AliveCount}");
            return true;
        }

        public bool AllocateSet(int index, int amount)
        {
            DamageAllocation d = AllocationDraft;
            return d != null && d.TrySet(index, amount);
        }

        public bool AllocateAdd(int index, int delta)
        {
            DamageAllocation d = AllocationDraft;
            return d != null && d.TryAdd(index, delta);
        }

        /// <summary>[满]：把这个敌人喂到上限（池子不够就喂到池子空）。</summary>
        public bool AllocateFill(int index)
        {
            DamageAllocation d = AllocationDraft;
            return d != null && d.TryFill(index);
        }

        /// <summary>
        /// BATON_H1：「全部分配」—— 目标存活就把**剩余全部点数**无条件堆给它（允许任意溢出）。
        /// 界面不得再做 min(remaining, hp) 截断；规则只在 <see cref="DamageAllocation.TryDump"/> 一处。
        /// </summary>
        public bool AllocateDump(int index)
        {
            DamageAllocation d = AllocationDraft;
            return d != null && d.TryDump(index);
        }

        /// <summary>把剩下的点数据灌满所有存活敌人（"整团"拖拽也走这条）。</summary>
        public void AllocateFillAll()
        {
            AllocationDraft?.FillAll();
        }

        public void AllocateClear()
        {
            AllocationDraft?.Clear();
        }

        /// <summary>确认结算：先扣格挡再扣血 → 阵亡标记 → 全灭即整场胜利。</summary>
        public AllocationResult ConfirmAllocation()
        {
            if (!HasEnemies || Enemies.Draft == null) return AllocationResult.Fail("no_draft");
            AllocationResult res = Enemies.ConfirmAllocation();
            return ApplyAllocationResult(res, "confirm");
        }

        /// <summary>BATON_14：只结算某一名敌人已锁定的那批光团（点敌即炸 / 全砸）。</summary>
        public AllocationResult ConfirmAllocationBatch(int index)
        {
            if (!HasEnemies || Enemies.Draft == null) return AllocationResult.Fail("no_draft");
            AllocationResult res = Enemies.ConfirmAllocationBatch(index);
            return ApplyAllocationResult(res, "batch");
        }

        /// <summary>
        /// 无头/自动：确定性 AI 瞬时分完（优先集火残血 + 高威胁），零 UI 等待。
        /// 与手动确认共用 <see cref="EnemyRun.ConfirmAllocation"/> 这一份规则。
        /// </summary>
        public AllocationResult AutoConfirmAllocation()
        {
            if (!HasEnemies || Enemies.Draft == null) return AllocationResult.Fail("no_draft");
            AllocationResult res = Enemies.AutoAllocate();
            return ApplyAllocationResult(res, "auto");
        }

        private AllocationResult ApplyAllocationResult(AllocationResult res, string via)
        {
            if (res == null || !res.Ok)
            {
                _log.Add($"allocation:reject:{res?.Reason ?? "null"}");
                return res ?? AllocationResult.Fail("null");
            }
            _enemyHp = Enemies.TotalHp;
            RoundKind = "allocated";
            var parts = new List<string>();
            for (int i = 0; i < res.Hits.Count; i++)
            {
                AllocationHit h = res.Hits[i];
                parts.Add($"{h.EnemyId}-{h.HpLost}" + (h.BlockAbsorbed > 0 ? $"(盾{h.BlockAbsorbed})" : "") +
                          (h.Killed ? "!" : ""));
            }
            _allocSummary = $"{via}:{res.TotalApplied}@[" + string.Join(",", parts) + "]";
            _log.Add("allocation:" + _allocSummary);
            // BATON_06PD robbery：击败强盗本体 → 精确退赃（专用战后奖励行）。
            if (Enemies.RobberyRefundReady > 0)
            {
                int refund = Enemies.ClaimRobberyRefund();
                if (refund > 0)
                {
                    PlayerGold += refund;
                    RobberyRefundClaimed += refund;
                    _log.Add($"robbery:refund:{refund}");
                }
            }
            if (Enemies.AllDead)
            {
                _outcome = "win";
                _log.Add("outcome:win:all-enemy-bodies-dead");
            }
            return res;
        }

        /// <summary>最近一次确认分伤的战报（表现层跳字 / 自检读）。</summary>
        public string AllocationSummary => _allocSummary;

        private void StartRound(int index, string kind)
        {
            _executing = true;
            _settled = false;
            _roundIndex = index;
            RoundKind = kind;

            // 每轮开场：新建一份战斗内核（不继承上一场的 finished/time/stats），
            // 棋盘建筑与基地血保留；部队由 ArmyPlan 重新落地。
            Battle = new BattleSim(_units, _rules, Arena, _planning, _seed ^ (0x5F3759DF + index * 7919), Tuning, Statuses, Talents);
            // BATON_E：科技必须在出兵之前挂上（部队在本函数之后才落场）。
            Battle.SetTechs(_techs, _researchedTechs);
            Battle.PlanningMode = false;
            _plan = Board.BuildArmyPlan();
            Battle.SetModifiers(Match.Mods, null);
            Battle.SetArmyModifiers(_plan.Modifiers);
            Battle.SetBaseHp(_playerHp, _enemyHp, _playerHpMax, _enemyHpMax);

            LevelDef level = Arena.Level ?? new LevelDef();

            EnemyWavePlan intentPlan = null;
            LevelRound round;
            if (HasEnemies)
            {
                // 多敌人本体：敌方本轮出兵 = 所有 attack 意图的汇总（一道波次，t=0）。
                // defend → 战场立塔；buff/debuff → **落到本体状态栈**（BATON_9）。
                // BATON_06PD robbery：把当前玩家金币喂给组装层（进攻军队才偷，最多 10 且不为负）。
                Enemies.SetPlayerGold(PlayerGold);
                intentPlan = Enemies.BuildBattlePlan(PlayerGold);
                if (Enemies.LastStolenGold > 0)
                {
                    PlayerGold = Math.Max(0, PlayerGold - Enemies.LastStolenGold);
                    _log.Add($"robbery:stolen:{Enemies.LastStolenGold}");
                }
                // BATON_12：敌方行动里的「塞牌」（黏液）落到玩家弃牌堆 —— 不进奖励池，只在本场循环。
                if (intentPlan.InjectCards.Count > 0)
                {
                    for (int i = 0; i < intentPlan.InjectCards.Count; i++)
                    {
                        EnemyIntentCardInject inj = intentPlan.InjectCards[i];
                        int made = Match.AddCardToDiscard(inj.CardId, inj.Count);
                        if (made > 0) _log.Add($"inject:{inj.CardId}x{made}");
                    }
                }
                Enemies.ApplyIntentStatuses(Player, intentPlan);
                round = EnemyRun.MakeRound(intentPlan, $"第 {index + 1} 轮");
            }
            else
            {
                round = level.Rounds.Count > 0
                    ? level.Rounds[Math.Min(index, level.Rounds.Count - 1)]
                    : new LevelRound { Label = $"第 {index + 1} 轮" };
            }

            BattleSession.SpawnArmy(Battle, _plan, level, Tuning, Arena);
            BattleSession.ScheduleEnemyWaves(Battle, round, level, Arena);

            // 敌方防御塔实体化（defend 意图的物理形态）：必须在 ScheduleEnemyWaves 之后、
            // BeginFormation 之前立好，这样第 0 帧的列阵快照里就已经有塔。
            int towerCount = intentPlan != null
                ? BattleSession.SpawnEnemyTowers(Battle, intentPlan, level, Tuning, Arena)
                : 0;

            // BATON_9 铁律：本体状态在**部署这一刻**整份拍给己方全部存活单位与防御塔。
            // 必须在 BeginFormation 之前 —— 第 0 帧的列阵快照就要带着图标与数值。
            int playerStamped = Battle.StampBodyStatuses(0, Player.Snapshot());

            // 第 0 帧：一次性全部落场 + 敌我确定性方阵 + 冻结 + 倒计时。
            Battle.BeginFormation(Tuning.FormationSeconds);

            // 敌方本体状态必须**在 BeginFormation 之后**才拍：敌方波次是在 BeginFormation 的
            // `SpawnAllPendingWaves()` 里才真正落场的，之前 `_units` 里一个敌兵都没有，
            // 早拍就是对着空列表调用 —— 返回 0，意图 buff（力量/愤怒…）永远上不了战场。
            // 拍完立刻就是同一帧的列阵快照，观感与"部署即带图标"没有区别。
            int enemyStamped = HasEnemies ? Battle.StampBodyStatuses(1, Enemies.AggregateStatuses()) : 0;

            _log.Add($"round:begin{index + 1}:{kind}:army={_plan.UnitCount}:towers={_plan.Towers.Count}" +
                     $":formation={Tuning.FormationSeconds:0.#}s");
            if (intentPlan != null)
                _log.Add($"round:intent:units={intentPlan.TotalUnits}:towers={towerCount}" +
                         $":buffs={intentPlan.Buffs.Count}:debuffs={intentPlan.Debuffs.Count}");
            _log.Add($"round:status:player=[{Player.Statuses.Describe()}]" +
                     $":stamped={playerStamped}+{enemyStamped}");
        }

        private void SettleCurrent(bool timeUp)
        {
            if (_settled) return;
            LevelDef level = Arena.Level ?? new LevelDef();
            LevelRound round = level.Rounds.Count > 0
                ? level.Rounds[Math.Min(Math.Max(_roundIndex, 0), level.Rounds.Count - 1)]
                : new LevelRound { Label = $"第 {_roundIndex + 1} 轮" };
            bool up = timeUp && Battle.Time >= level.RoundSeconds - 0.06;
            RoundResult rr = RoundResolver.Settle(Math.Max(_roundIndex, 0), round.Label, Battle, Tuning,
                _playerHp, _enemyHp, up);
            // BATON_I-1：清场（PurgeSide）之前先把实时人口定格 —— 分伤期 HUD 继续显示这个数，
            // 它必须与随后生成的"可分配光点总数"严格一致。
            _lastLivePop = Battle.LivePop(0);
            _playerHp = rr.PlayerBaseHpAfter;
            if (HasEnemies)
            {
                // 敌人本体的血由 EnemyRun 承载：结算只产出"可分伤点数"，不扣敌基地血。
                _lastPool = rr.DamagePool;
                rr.EnemyBaseHpAfter = _enemyHp;
                rr.Notes.Add($"可分伤点数 {rr.DamagePool}（幸存单兵 pop_weight 合计）");
            }
            else
            {
                _enemyHp = rr.EnemyBaseHpAfter;
            }
            if (HasEnemies)
            {
                // BATON_06PD feed_on_war：真实击杀流水（只认本本体小队击杀玩家非塔士兵）。
                int fed = Enemies.RecordKills(Battle.Kills);
                if (fed > 0) _log.Add($"feed_on_war:+{fed}");
                // BATON_06PD reckless：仅当本轮敌方对玩家本体实际造成 >0 伤害且该本体小队仍存活。
                int reckless = Enemies.NotifyRoundOutcome(rr.EnemyBaseDamageApplied > 0.0 ? 1 : 0,
                    Battle.SurvivingOwnerCores(1));
                if (reckless > 0) _log.Add($"reckless:triggered:{reckless}");
            }
            _roundResults.Add(rr);
            _lastRoundDraw = rr.Draw;
            Battle.SetBaseHp(_playerHp, _enemyHp, _playerHpMax, _enemyHpMax);
            Battle.Finish(up ? "time" : "wipe");
            _settled = true;
            _log.Add($"round:settle{rr.Index + 1}:{rr.PlayerBaseDamageApplied:0.#}/{rr.EnemyBaseDamageApplied:0.#}");

            if (HasEnemies)
            {
                // 多敌人本体：赢 = 所有本体血量归零（只能在分伤确认后达成），输 = 我方基地被破。
                if (_playerHp <= 0.0)
                {
                    _outcome = "lose";
                    DefeatRecord = BuildDefeatRecord(rr);
                }
            }
            else
            {
                if (_playerHp <= 0.0 && _enemyHp <= 0.0) _outcome = "draw";
                else if (_enemyHp <= 0.0) _outcome = "win";
                else if (_playerHp <= 0.0) _outcome = "lose";
                if (_outcome == "lose")
                    DefeatRecord = BuildDefeatRecord(rr);
            }
        }

        private static string BuildDefeatRecord(RoundResult rr)
        {
            var killers = new List<string>();
            if (rr.Stats != null)
            {
                var rows = new List<KeyValuePair<string, int>>();
                foreach (var kv in rr.Stats.EnemyByUnit)
                    if (kv.Value.Kills > 0) rows.Add(new KeyValuePair<string, int>(kv.Key, kv.Value.Kills));
                rows.Sort((a, b) => b.Value.CompareTo(a.Value));
                for (int i = 0; i < rows.Count && i < 3; i++) killers.Add($"{rows[i].Key}（{rows[i].Value} 杀）");
            }
            string fatal = rr.EnemyFatalUnits.Count > 0 ? string.Join("、", rr.EnemyFatalUnits) : "（无幸存单位）";
            return $"败于第 {rr.Index + 1} 轮；敌方主力击杀：{(killers.Count > 0 ? string.Join("、", killers) : "（无）")}；" +
                   $"致命扣血：{fatal}，扣 {rr.EnemyBaseDamageApplied:0.#} 点。";
        }

        /// <summary>
        /// 自检/截图钩子：把棋盘建筑（含 SetBuildingStarForCheck 改过的星级）同步进 Arena。
        /// 正式玩法不需要调它 —— 正常流程在每次规划结束/开局时已经同步。
        /// </summary>
        public void SyncArenaForCheck() => SyncArenaBuildings();

        /// <summary>把棋盘建筑同步到 BattleArena（3D 表现层按 arena.player_buildings 渲染）。</summary>
        private void SyncArenaBuildings()
        {
            Arena.PlayerBuildings.Clear();
            foreach (BoardBuilding b in Board.Buildings)
            {
                Arena.PlayerBuildings.Add(new ArenaBuilding
                {
                    Tile = b.Tile,
                    Side = RegionKinds.Player,
                    DefId = b.DefId,
                    Star = b.Star,
                    Id = b.Id,
                    ActionsLeft = b.ActionsLeft,
                    ActionsMax = b.ActionsMax,
                });
            }
            Arena.PlayerBuildings.Sort((a, b) => a.Tile.CompareTo(b.Tile));
        }

        // =================================================================
        // 快照
        // =================================================================
        /// <summary>
        /// 格子详情（2026-11-28 第 1 棒）：规划期点击任意战术格，浮窗只读这一份。
        ///
        /// 口径：
        ///   · 坐标 / 建筑 / 星级 / 叠打 / 空格可落子 —— 全部来自 <see cref="BoardSession"/>；
        ///   · 空间加成 / 出生烙印 —— 来自 <see cref="BoardSession.BuffAt"/>（TriggerBus 实时求值，
        ///     不在这里重算粮食/视野规则）；
        ///   · 待命单位 —— 来自 <see cref="PlanningMatch.Army"/> 的 SourceTile 聚合，不读表现层。
        /// </summary>
        public TileInfo TileDetails(int tile)
        {
            var info = new TileInfo { Tile = tile };
            TacticalTile t = Board.Arena.Tile(tile);
            if (t == null) return info;
            info.Active = Board.Arena.IsActive(tile);
            info.CellId = Grid9Topology.IdOf(tile);
            info.Col = Board.Arena.ColumnOf(tile);
            info.Row = Board.Arena.RowOf(tile);
            info.NextFill = Board.NextFillTile() == tile;
            info.Placeable = Board.CanPlaceAt(tile) || Board.CanPlaceAt(tile, true);

            BoardBuilding b = Board.BuildingAt(tile);
            if (b != null)
            {
                info.Empty = false;
                info.BuildingId = b.DefId;
                info.BuildingInstance = b.Id;
                info.ActionsLeft = b.ActionsLeft;
                info.ActionsMax = b.ActionsMax;
                info.Star = b.Star;
                info.Stack = b.Stack;
                info.SupportCapable = Board.DefHasAdjacentSupport(b.DefId);
                if (Board.Cfg.Buildings.TryGetValue(b.DefId, out BuildingDef def))
                {
                    info.BuildingName = def.DisplayName;
                    info.BuildingKind = def.Kind;
                    info.TileStrategy = def.TileStrategy;
                    if (!string.IsNullOrEmpty(def.TileStrategy)) info.Tags.Add(def.TileStrategy);
                }
            }

            info.StrategyViews.AddRange(Board.TileStrategyViews(tile));
            info.TileBoundCount = Board.TileStrategiesAt(tile).Count;
            info.FormalRecruitsThisRound = Board.FormalRecruitsThisRound;
            info.FormalFortifiesThisRound = Board.FormalFortifiesThisRound;
            AppendProductionSummary(info, Board.PreviewCommandRows(tile, TileStrategies.Recruit), TileStrategies.Recruit);
            AppendProductionSummary(info, Board.PreviewCommandRows(tile, TileStrategies.Fortify), TileStrategies.Fortify);

            CellBuff buff = Board.BuffAt(tile);
            info.UnitsAdd = buff.UnitsAdd;
            info.RangeAdd = buff.RangeAdd;
            foreach (var kv in buff.Layers) info.Layers[kv.Key] = kv.Value;
            foreach (string tag in buff.Tags) info.Tags.Add(tag);

            // 待命单位：同名同星合成一行（浮窗只关心"这格有谁、几个"）
            var index = new Dictionary<string, TileGarrison>(StringComparer.Ordinal);
            for (int i = 0; i < Match.Army.Count; i++)
            {
                PlannedSquad sq = Match.Army[i];
                if (sq.SourceTile != tile) continue;
                string key = sq.UnitId + "#" + Math.Max(sq.Star, 1);
                if (!index.TryGetValue(key, out TileGarrison row))
                {
                    row = new TileGarrison
                    {
                        UnitId = sq.UnitId,
                        DisplayName = Board.Units.Get(sq.UnitId) != null
                            ? Board.Units.Get(sq.UnitId).DisplayName
                            : sq.UnitId,
                        Star = Math.Max(sq.Star, 1),
                    };
                    index[key] = row;
                    info.Garrison.Add(row);
                }
                row.Count += Math.Max(sq.Units, 1);
                info.GarrisonUnits += Math.Max(sq.Units, 1);
            }
            info.Garrison.Sort((x, y) =>
            {
                int c = y.Count.CompareTo(x.Count);
                return c != 0 ? c : string.CompareOrdinal(x.UnitId, y.UnitId);
            });

            // CAMP_REFORGE_05B：正式支援关系（产线同源 TriggerBus.Links；我支援谁 / 谁支援我；自环只列一次）。
            if (b != null)
            {
                List<SupportLink> links = Board.AllSupportLinks();
                for (int i = 0; i < links.Count; i++)
                {
                    SupportLink link = links[i];
                    if (link.FromTile == tile && link.ToTile != tile)
                        AddSupportLinkInfo(info, link, "out", link.ToTile, link.ToDef, link.ToStar);
                    if (link.ToTile == tile)
                        AddSupportLinkInfo(info, link, "in", link.FromTile, link.FromDef, link.FromStar);
                }
            }
            return info;
        }

        private void AppendProductionSummary(TileInfo info, List<PlannedSquad> squads, string command)
        {
            if (squads == null || squads.Count == 0) return;
            foreach (PlannedSquad sq in squads)
            {
                if (sq == null || sq.Units <= 0) continue;
                TileProductionSummaryRow row = info.ProductionRows.Find(x =>
                    string.Equals(x.Command, command, StringComparison.Ordinal) &&
                    string.Equals(x.UnitId, sq.UnitId, StringComparison.Ordinal) &&
                    x.Star == sq.Star);
                if (row == null)
                {
                    UnitDef ud = Board.Units.Get(sq.UnitId);
                    row = new TileProductionSummaryRow
                    {
                        Command = command,
                        UnitId = sq.UnitId,
                        Star = Math.Max(sq.Star, 1),
                        IsTower = sq.IsTower,
                        DisplayName = ud != null ? ud.DisplayName : sq.UnitId,
                    };
                    info.ProductionRows.Add(row);
                }
                row.Units += sq.Units;
            }
        }

        private static void AddSupportLinkInfo(TileInfo info, SupportLink link, string direction,
            int otherTile, string otherDef, int otherStar)
        {
            var row = new TileSupportLinkInfo
            {
                Direction = direction,
                OtherTile = otherTile,
                OtherCellId = Grid9Topology.IdOf(otherTile),
                OtherDef = otherDef ?? "",
                OtherStar = otherStar,
                StrategyId = link.StrategyId ?? "",
                Capability = link.TargetCapability ?? "",
            };
            for (int i = 0; i < link.Effects.Count; i++)
            {
                StrategyEffect e = link.Effects[i];
                row.Effects.Add(new TileSupportEffectInfo
                {
                    Op = e.Op ?? "",
                    UnitId = e.UnitId ?? "",
                    Count = e.Count,
                    StatusId = e.StatusId ?? "",
                    Stacks = e.Stacks,
                    Capability = e.Capability ?? "",
                    Layer = e.Layer ?? "",
                });
            }
            info.SupportLinks.Add(row);
        }

        public CampaignInfo State()
        {
            var state = new CampaignInfo
            {
                Phase = PhaseName,
                RoundKind = RoundKind,
                PlanningIndex = Match.PlanningIndex,
                Cp = Match.Cp,
                CpStart = Match.CpAtStart,
                CpCap = Board.Cfg.CpCap,
                CpCapBonus = Match.CpCapBonus,
                ExtraDraw = Match.ExtraDraw,
                ArmyPop = Match.ArmyPop,
                LiveArmyPop = _executing && Battle != null ? Battle.LivePop(0) : _lastLivePop,
                ArmyUnits = _plan != null && _plan.UnitCount > 0 ? _plan.UnitCount : ArmyCount(),
                PlannedTowers = Math.Max(_plan != null ? _plan.Towers.Count : 0, Board.TowerSquads.Count),
                NextFillTile = Board.NextFillTile(),
                NextFillCol = Board.NextFillCol,
                NextFillRow = Board.NextFillRow,
                MergeCards = Board.MergeCardsGranted,
                RoundIndex = Math.Max(_roundIndex, 0),
                TrainCountMult = Match.EffectiveTrainCountMult,
                DrawPile = Match.DrawPile.Count,
                DiscardPile = Match.Discard.Count,
                HandCount = Match.Hand.Count,
                RoundDraw = Board.Cfg.RoundDraw,
                HandMax = Board.Cfg.MaxHand,
                OpeningDraw = Board.Cfg.OpeningDraw,
                RetainUnusedNormalCards = Board.Cfg.RetainUnusedNormalCards,
                ManualDiscard = Board.Cfg.ManualDiscard,
                ReshuffleThisRound = Match.ReshuffleThisRound,
                RoundsPlayed = _roundResults.Count,
                LastRoundDraw = _lastRoundDraw,
                Outcome = _outcome,
                PlayerBaseHp = _playerHp,
                EnemyBaseHp = _enemyHp,
                DefeatRecord = DefeatRecord,
            };

            // 规划期才需要迷你塔（开战后塔由战场实体接管；新回合清空重算）。
            if (state.Phase == "planning") state.PlannedTowerMarks.AddRange(Board.TowerPreviewMarks());
            state.PlayerStatuses.AddRange(Player.Snapshot());

            for (int i = 0; i < Match.Hand.Count; i++)
            {
                CardInstance inst = Match.Hand[i];
                if (!Board.Cfg.Cards.TryGetValue(inst.DefId, out CardDef card)) continue;
                state.Hand.Add(inst.Token);
                int cells = 0;
                int towers = 0;
                int units = 0;
                string previewUnit = "";
                if (card.SpawnsEntities)
                {
                    // 行动耗尽只是"本轮不可用"，不是死牌：手牌灰态按**可用格**算。
                    cells = Board.AvailableStrategyCells(card, out int onlyTile);
                    if (onlyTile > 0)
                    {
                        foreach (ProductionRow row in Board.PreviewProduction(inst.Token, onlyTile).Rows)
                        {
                            units += row.Squad.Units;
                            if (row.Squad.IsTower) towers += row.Squad.Units;
                            if (previewUnit.Length == 0 &&
                                row.Squad.Origin == ProductionOrigins.Base)
                                previewUnit = row.Squad.UnitId;
                        }
                    }
                }
                // CAMP_REFORGE_05A：卡面不再写死兵种 —— 塔/兵按**真实预览**判（预览切出来的就是真会产出的）。
                if (towers > 0) units = towers;

                var entry = new HandCardEntry
                {
                    Token = inst.Token,
                    CardId = card.Id,
                    DisplayName = card.DisplayName,
                    NameKey = card.NameKeyOf(inst.Upgraded),
                    DescKey = card.DescKeyOf(inst.Upgraded),
                    Rarity = card.RarityOf(inst.Upgraded),
                    Permanent = card.Permanent,
                    Upgraded = inst.Upgraded,
                    Abolish = card.AbolishOf(inst.Upgraded),
                    CardType = card.CardType,
                    Lifecycle = card.Lifecycle,
                    Ethereal = card.Ethereal,
                    UnitId = previewUnit.Length > 0 ? previewUnit : card.Unit,
                    UnitName = Board.Units.Get(previewUnit.Length > 0 ? previewUnit : card.Unit) != null
                        ? Board.Units.Get(previewUnit.Length > 0 ? previewUnit : card.Unit).DisplayName
                        : (previewUnit.Length > 0 ? previewUnit : card.Unit),
                    RequiredTileStrategy = card.RequiredTileStrategy,
                    Towers = towers,
                    BuildingId = card.Building,
                    TargetMode = Board.Cfg.TargetModeOf(card, inst.FreeThisTurn),
                    Star = inst.Star,
                    CostCp = Match.CostOf(inst),
                    Units = units,
                    Cells = cells,
                    FreeThisTurn = inst.FreeThisTurn,
                    Available = true,
                    Reason = "ok",
                    StackTile = FindStackTile(inst),
                    EnchantmentId = inst.EnchantId,
                    EnchantNameKey = inst.EnchantNameKey,
                    EnchantDescKey = inst.EnchantDescKey,
                    EnchantIcon = inst.EnchantIcon,
                    EnchantEffect = inst.EnchantEffect,
                };
                // BATON_05B：标签与关键词只走 Model 语义解析；界面不按 id / 文案猜。
                entry.ActionTag = CardSemantics.ActionTagOf(card, inst.Upgraded);
                CardSemantics.CollectKeywords(card, inst.Upgraded, inst.EnchantEffect, entry.Keywords);

                if (card.Unplayable) { entry.Available = false; entry.Reason = "unplayable"; }
                else if (Match.Cp < entry.CostCp) { entry.Available = false; entry.Reason = "no_cp"; }
                else if (card.SpawnsEntities && cells <= 0)
                {
                    entry.Available = false;
                    entry.Reason = "no_cell";
                }
                else if (card.Kind == CardKind.Build && !Board.GetValidBuildTargets(card.Building, inst.Star, inst.FreeThisTurn).Any)
                {
                    // 棋盘既没有空格、也没有同名同星未满建筑 → 这张建造牌当前真的打不出去。
                    entry.Available = false;
                    entry.Reason = TargetReasons.NotEmptyTile;
                }
                entry.Code = entry.Available
                    ? RejectCodes.Ok
                    : RejectCodes.Of(entry.Reason, card.Kind == CardKind.Build, card.Kind == CardKind.Strategy);
                state.HandCards.Add(entry);
            }
            // 手牌来源（draw / reshuffle）：Model 与 Hand 一一对应；跨轮保留的牌沿用原来源。
            // 表现层据此只给新抽到的牌播飞入 / 重洗演出，保留牌不会重复触发。
            if (Match.HandSources.Count == Match.Hand.Count) state.HandSources.AddRange(Match.HandSources);
            else for (int i = 0; i < Match.Hand.Count; i++) state.HandSources.Add("draw");

            CollectEnemyComp(state);
            CollectEnemies(state);
            CollectAllocation(state);
            state.PermanentCards.AddRange(Match.PermanentPlayed);
            if (Match.PendingChoice != null)
            {
                state.AbolishChoice = new AbolishChoiceInfo { SourceCardId = Match.PendingChoice.SourceCardId };
                state.AbolishChoice.Tokens.AddRange(Match.PendingChoice.Tokens);
                state.AbolishChoice.CardIds.AddRange(Match.PendingChoice.CardIds);
            }
            state.Log.AddRange(_log);
            return state;
        }

        /// <summary>敌人本体快照（敌人本体栏的唯一数据源，规划/战斗/结算三态都是这一份）。</summary>
        private void CollectEnemies(CampaignInfo state)
        {
            if (!HasEnemies) return;
            for (int i = 0; i < Enemies.Bodies.Count; i++)
            {
                EnemyBodyState b = Enemies.Bodies[i];
                var row = new EnemyBodyInfo
                {
                    Index = i,
                    Id = b.Id,
                    NameKey = b.I18nName,
                    Portrait = b.Portrait,
                    Faction = b.Def != null ? b.Def.Faction : "",
                    DescKey = b.Def != null ? b.Def.DescKey : "",
                    DefeatBubbleKey = b.Def != null ? b.Def.DefeatBubbleKey : "",
                    Hp = b.Hp,
                    MaxHp = b.MaxHp,
                    Block = b.Block,
                    BlockCap = b.BlockCap,
                    Threat = b.Threat,
                    Alive = b.Alive,
                    Intent = b.Intent,
                };
                if (b.Intent != null)
                {
                    foreach (var group in b.Intent.SpawnUnits)
                    {
                        // 小型史莱姆按实体数展示，仍按原攻击载荷参战。
                        if (group.UnitId == "small_slime") row.FortificationCount += group.Count;
                        else if (_units.Get(group.UnitId) is UnitDef unit)
                        {
                            row.AttackPopulation += group.Count * unit.PopCountOf(group.Star);
                            row.MagicRanged |= unit.Projectile && unit.AttackType == (int)AttackType.Magic;
                        }
                    }
                    foreach (var group in b.Intent.SpawnTowers)
                        row.FortificationCount += group.Count;
                }
                // BATON_F_FIX：敌人本体栏只吃**已生效**状态（`SnapshotActive` 跳过 next_turn 这类
                // 计划态）—— 意图里的增益/减益载荷到此为止，绝不会提前混进状态栏。
                if (b.Statuses != null) row.Statuses.AddRange(b.Statuses.SnapshotActive());
                state.Enemies.Add(row);
            }
        }

        /// <summary>分伤草稿快照（含每一行的可吸收上限 —— 数字分配器的 [满] 靠它）。</summary>
        private void CollectAllocation(CampaignInfo state)
        {
            DamageAllocation d = AllocationDraft;
            if (d == null) return;
            var info = new AllocationInfo
            {
                Pending = d.Pending,
                Pool = d.Pool,
                Allocated = d.Allocated,
                Remaining = d.Remaining,
                CanConfirm = d.CanConfirm,
                Reason = d.LastReason,
            };
            for (int i = 0; i < d.Count; i++)
            {
                info.Rows.Add(new AllocationRowInfo
                {
                    Index = i,
                    Id = d.Ids[i],
                    NameKey = d.NameKeys[i],
                    Amount = d.Alloc[i],
                    Cap = d.Cap[i],
                    Hp = d.Hp[i],
                    MaxHp = d.MaxHp[i],
                    Block = d.Block[i],
                    Alive = d.Alive[i],
                    EffectiveAmount = d.EffectiveAlloc(i),
                    PreviewHp = d.PreviewHpAfter(i),
                    AlertActive = d.AlertActive[i],
                });
            }
            state.Allocation = info;
        }

        private int FindStackTile(CardInstance inst)
        {
            string building = Board.BuildingIdOf(inst);
            if (string.IsNullOrEmpty(building)) return 0;
            foreach (BoardBuilding b in Board.Buildings)
            {
                if (MergePipeline.CanUpgrade(Board.Cfg, b, building, inst.Star)) return b.Tile;
            }
            return 0;
        }

        /// <summary>敌方本轮出兵构成（明牌）：兵种 + 人数 + 定位，**不给战力数字**。</summary>
        private void CollectEnemyComp(CampaignInfo state)
        {
            var order = new List<string>();
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            if (HasEnemies)
            {
                // 多敌人本体：明牌 = 本轮所有 attack 意图的出兵清单（和战斗里真正出场的一致）。
                for (int i = 0; i < Enemies.Bodies.Count; i++)
                {
                    EnemyIntentPlan it = Enemies.Bodies[i].Intent;
                    if (it == null || !IntentTypes.HasAttack(it.Type)) continue;
                    for (int k = 0; k < it.Squads.Count; k++)
                    {
                        WaveSquad sq = it.Squads[k];
                        if (string.IsNullOrEmpty(sq.Unit)) continue;
                        if (!counts.ContainsKey(sq.Unit)) order.Add(sq.Unit);
                        counts.TryGetValue(sq.Unit, out int n);
                        counts[sq.Unit] = n + Math.Max(sq.Count, 1);
                    }
                }
            }
            else
            {
                LevelDef legacy = Arena.Level;
                if (legacy == null || legacy.Rounds.Count == 0) return;
                LevelRound round = legacy.Rounds[Math.Min(Math.Max(_roundIndex, 0), legacy.Rounds.Count - 1)];
                foreach (Wave w in round.Waves)
                {
                    foreach (WaveSquad sq in w.Squads)
                    {
                        if (!counts.ContainsKey(sq.Unit)) order.Add(sq.Unit);
                        counts.TryGetValue(sq.Unit, out int n);
                        counts[sq.Unit] = n + Math.Max(sq.Count, 1);
                    }
                }
            }
            foreach (string id in order)
            {
                UnitDef def = Board.Units.Get(id);
                string name = def != null ? def.DisplayName : id;
                string role = def != null && def.Projectile ? "远程" : "近战";
                string armor = def != null ? CombatTypes.ArmorName(def.ArmorType) : "";
                state.EnemyComp.Add($"{name}×{counts[id]}（{role}·{armor}）");
            }
        }

        private int ArmyCount()
        {
            int n = 0;
            for (int i = 0; i < Match.Army.Count; i++) n += Math.Max(Match.Army[i].Units, 1);
            return n;
        }

        public List<int> FreePlayerTiles() => Board.PlaceableTiles();

        /// <summary>当前手牌里有没有本轮免费的高星牌（HUD 高亮用）。</summary>
        public bool HasFreeCard()
        {
            for (int i = 0; i < Match.Hand.Count; i++)
            {
                if (Match.Hand[i].FreeThisTurn) return true;
            }
            return false;
        }
    }
}
