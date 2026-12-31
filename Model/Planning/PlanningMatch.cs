using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 牌堆里的一张**牌实例**（不是卡的定义）。
    ///
    /// 为什么需要实例：三合一产出的牌是"★2 兵营、本轮免费、带特许落子权"，
    /// 而 card 定义里只有"★1 兵营、3 CP"。同一个 defId 在同一时刻可以有
    /// 不同星级 / 免费状态的两个副本，所以手牌必须是实例列表而不是字符串列表。
    ///
    /// `Token` 是给 UI / 桥用的稳定标识：普通牌就是 defId（老调用点不用改），
    /// 特殊牌才带后缀（`@2` 星级、`+f` 本轮免费、`#n` 序号）。
    /// </summary>
    public sealed class CardInstance
    {
        public string DefId = "";
        public int Star = 1;
        /// <summary>锻造 `+` 升级态（BATON_12 数据就绪；第 13 棒营火锻造点亮）。</summary>
        public bool Upgraded;
        /// <summary>本轮免费（三合一产物）：不打就作废，打出去 0 CP。</summary>
        public bool FreeThisTurn;
        /// <summary>三合一产物：收牌时要走"剥离免费标签 → 正常高费牌"的通道。</summary>
        public bool FromMerge;
        public int Serial;

        // ---- BATON_F 附魔快照（来自 DeckCardSpec；一张卡最多一个附魔）----
        public string EnchantId = "";
        /// <summary>effect 词表值：echo / vigor / lightweight / refund / chaos。</summary>
        public string EnchantEffect = "";
        public int EnchantValue;
        public int EnchantMin;
        public int EnchantMax = 2;
        public string EnchantNameKey = "";
        public string EnchantDescKey = "";
        public string EnchantIcon = "";
        /// <summary>混沌：本回合现摇出来的绝对费用（-1 = 不覆盖）。</summary>
        public int CostOverride = -1;

        public bool Enchanted => !string.IsNullOrEmpty(EnchantId);

        public string Token => BuildToken(DefId, Star, FreeThisTurn, FromMerge, Serial, Upgraded, EnchantId);

        public static string BuildToken(string defId, int star, bool free, bool fromMerge, int serial,
            bool upgraded = false, string enchantId = "")
        {
            string enchPart = string.IsNullOrEmpty(enchantId) ? "" : "~" + enchantId;
            if (!free && !fromMerge && star <= 1 && !upgraded && string.IsNullOrEmpty(enchPart))
                return defId ?? "";
            string starPart = star > 1 ? "@" + star.ToString() : "";
            string freePart = free ? "+f" : "";
            string upPart = upgraded ? "+" : "";
            return $"{defId}{upPart}{starPart}{freePart}{enchPart}#{serial}";
        }

        public CardInstance Clone()
        {
            return new CardInstance
            {
                DefId = DefId,
                Star = Star,
                Upgraded = Upgraded,
                FreeThisTurn = FreeThisTurn,
                FromMerge = FromMerge,
                Serial = Serial,
                EnchantId = EnchantId,
                EnchantEffect = EnchantEffect,
                EnchantValue = EnchantValue,
                EnchantMin = EnchantMin,
                EnchantMax = EnchantMax,
                EnchantNameKey = EnchantNameKey,
                EnchantDescKey = EnchantDescKey,
                EnchantIcon = EnchantIcon,
                CostOverride = CostOverride,
            };
        }
    }

    /// <summary>
    /// 待选废除（BATON_12）：`坚毅+` 打出后，玩家要从手牌里**指定** 1 张移入废牌堆。
    ///
    /// 唯一生产点 = <see cref="PlanningMatch.BeginAbolishChoice"/>；
    /// 界面只读 <see cref="Tokens"/> 画选择条，点一张调 <see cref="PlanningMatch.ChooseAbolish"/>。
    /// 0 张 = 直接跳过；1 张 = 自动废除（不弹浮层）—— 这两条都在 Model 里判，界面不写特例。
    /// </summary>
    public sealed class HandChoiceState
    {
        public string SourceCardId = "";
        public string Reason = "abolish";
        public readonly List<string> Tokens = new List<string>();
        public readonly List<string> CardIds = new List<string>();
    }

    /// <summary>
    /// 牌堆流水事件（只给表现层播动画用，不参与规则）。
    ///
    /// 为什么要事件而不是让界面自己猜：抽牌是**原子**的（一次抽 5 张，中途可能洗一次），
    /// 界面要按"这张牌是从抽牌堆来的，还是重洗之后才抽到的"决定飞牌时机 ——
    /// 只有 Model 知道真实的抽牌顺序。
    /// </summary>
    public sealed class DeckEvent
    {
        /// <summary>draw / reshuffle / discard / exhaust。</summary>
        public string Kind = "";
        /// <summary>reshuffle = 洗回来的张数；discard = 弃掉的张数；其余 1。</summary>
        public int Count;
        /// <summary>draw 事件 = 这张牌落在手牌的第几位；reshuffle = 洗牌时手牌已有几张。</summary>
        public int HandIndex = -1;
        /// <summary>事件发生后抽牌堆的张数。</summary>
        public int DrawPileAfter;
    }

    /// <summary>棋盘上的一座建筑（不是场上单位）。</summary>
    public sealed class PlanBuilding
    {
        public int Plot;
        public string DefId = "";
        /// <summary>1 / 2 / 3 星（三合一的唯一产物）。</summary>
        public int Star = 1;
        /// <summary>
        /// 本星级下已"叠打"进来的同名同星建造牌数（0 = 还没有人叠）。
        /// 叠到 `merge.required - 1` 张就升一星并把 Stack 归零。
        /// </summary>
        public int Stack;
    }

    /// <summary>规划阶段产出的一批兵（还没落到战场）。一批 = 一座建筑产出的 N 名单兵。</summary>
    public sealed class PlannedSquad
    {
        public string UnitId = "";
        public int Star = 1;
        public string SourceBuilding = "";
        /// <summary>
        /// 生产时来源建筑的**实例身份**（CAMP_REFORGE_04）：移动/交换/合并之后仍指回当初那一座；
        /// 原格重建同类建筑不会把旧军团错误归属给新建筑。
        /// </summary>
        public int SourceBuildingId;
        public int SourcePlot;
        public int SourceTile;
        /// <summary>这一批出几名独立单兵（卡面 spawn_entries + 本格粮食层数，再乘「加快训练」）。</summary>
        public int Units = 1;
        /// <summary>出生烙印：本格「视野提升」层数换算出的额外射程（游戏数值，非远程恒 0）。</summary>
        public double RangeAdd;
        /// <summary>出生烙印：本格「粮食充足」层数（只用于状态栏显示 well_fed 的层数）。</summary>
        public int UnitsAdd;
        /// <summary>true = 这一批是防御塔实体（defense 卡产出）：静止、不占人口、不进光点池。</summary>
        public bool IsTower;
        /// <summary>
        /// 建筑被动策略给这批单位挂的状态（grant_unit_buff：护甲/攻速/力量…）。
        /// 开战落地时与本体状态合并（<see cref="BattleSim.StampBodyStatuses"/>）。
        /// </summary>
        public readonly List<ActiveStatus> Statuses = new List<ActiveStatus>();

        // ---- CAMP_REFORGE_05A：生产结果的来源口径（预览 / 正式生产 / 快照读同一份）----
        /// <summary>
        /// 这条结果是怎么来的（<see cref="ProductionOrigins"/>）：
        /// base / converted / replaced / replaced_left / command_add / external_farm / permanent / strategy_bonus。
        /// **外部追加与主体必须分开**，否则玩家读不出"6 名步兵里哪 4 名是兵营、哪 2 名是农场"。
        /// </summary>
        public string Origin = ProductionOrigins.Base;
        /// <summary>
        /// 真正的**来源建筑定义**（外部追加时 = 农场；主体 = 发动生产的那座建筑）。
        /// 与 <see cref="SourceBuilding"/> 的区别：SourceBuilding 是战斗光环口径的"产兵建筑"，
        /// 这里保留"这份人数是谁给的"这一层快照。
        /// </summary>
        public string OriginBuilding = "";
        /// <summary>真正的来源建筑**实例身份**（0 = 非建筑来源，如常驻词条）。</summary>
        public int OriginBuildingId;
        /// <summary>真正的来源建筑**生产时格子**（外部追加 = 农场所在格）。</summary>
        public int OriginTile;

        public bool IsExternal => Origin == ProductionOrigins.ExternalFarm ||
                                  Origin == ProductionOrigins.Permanent ||
                                  Origin == ProductionOrigins.StrategyBonus;
    }

    /// <summary>本轮生效的策略加成。</summary>
    public sealed class RoundModifiers
    {
        public double MoveMult = 1.0;
        public double ArmorMult = 1.0;
        public double CritAdd;
        /// <summary>本回合征召牌产出数量倍率（只在本回合内有效）。</summary>
        public double TrainCountMult = 1.0;
        /// <summary>打过的策略牌名字（给 HUD 显示"本回合生效中"）。</summary>
        public readonly List<string> Active = new List<string>();
        /// <summary>
        /// 常驻「每次训练额外产 X 名 Y」（BATON_12 全面动员）：不是 per-cell 账，而是整场全局。
        /// 与 <see cref="Active"/> 一样属于 power 词条，只是效果是产兵。
        /// </summary>
        public readonly List<StrategyBonusSpawn> OnTrainBonus = new List<StrategyBonusSpawn>();

        public void Reset()
        {
            MoveMult = 1.0;
            ArmorMult = 1.0;
            CritAdd = 0.0;
            TrainCountMult = 1.0;
            Active.Clear();
            OnTrainBonus.Clear();
        }

        /// <summary>叠加一条常驻产兵（同兵种累加）。</summary>
        public void AddOnTrainBonus(string unitId, int count)
        {
            if (string.IsNullOrEmpty(unitId) || count <= 0) return;
            StrategyBonusSpawn hit = OnTrainBonus.Find(x =>
                string.Equals(x.UnitId, unitId, StringComparison.Ordinal));
            if (hit == null) OnTrainBonus.Add(new StrategyBonusSpawn { UnitId = unitId, Count = count });
            else hit.Count += count;
        }

        public void Apply(StrategyDef s)
        {
            if (s == null) return;
            if (s.MoveMult > 0.0) MoveMult *= s.MoveMult;
            if (s.ArmorMult > 0.0) ArmorMult *= s.ArmorMult;
            CritAdd += s.CritAdd;
            if (s.TrainCountMult > 0.0) TrainCountMult *= s.TrainCountMult;
            Active.Add(s.DisplayName);
        }

        /// <summary>一条产兵指令本回合产几名（向上取整；「加快训练」只乘人数，不乘条目数）。</summary>
        public int CountOf(int baseCount)
        {
            double raw = Math.Max(baseCount, 1) * (TrainCountMult > 0.0 ? TrainCountMult : 1.0);
            return Math.Max(1, (int)Math.Ceiling(raw - 1e-9));
        }

        /// <summary>这张卡本回合的总人数（= 各 spawn_entries 逐条取整后求和）。</summary>
        public int UnitsOf(CardDef card)
        {
            if (card == null) return 0;
            int n = 0;
            for (int i = 0; i < card.SpawnEntries.Count; i++) n += CountOf(card.SpawnEntries[i].Count);
            return n;
        }
    }

    /// <summary>规划阶段的一次快照（给复盘 / 推演行看）。</summary>
    public sealed class PlanningSnapshot
    {
        public int CpStart;
        public int CpLeft;
        /// <summary>战场人口（pop_weight 合计）。没有上限，只做读数。</summary>
        public int ArmyPop;
        public int Buildings;
        public int Barracks;
        public int Farms;
        public int Towers;
        public int ArmyModels;
        public int ArmyCards;
        public readonly List<string> Army = new List<string>();
        public readonly List<string> Actions = new List<string>();
        public readonly List<string> Strategies = new List<string>();
    }

    /// <summary>
    /// 一场比赛的规划状态：建筑、牌堆、手牌、CP、训练出来的部队。
    ///
    /// 2026-11-27 冻结：
    ///   · **没有人口上限**：出牌只花 CP。pop_weight 只做战场计数与扣血权重；
    ///   · 手牌/牌堆/弃牌堆都是 <see cref="CardInstance"/>（三合一要带星级与免费标签）；
    ///   · 建筑/空间效果全部委托 <see cref="BoardSession"/> + <see cref="TriggerBus"/>。
    /// </summary>
    public sealed class PlanningMatch
    {
        public readonly PlanningConfig Cfg;
        public readonly UnitCatalog Units;
        public readonly List<PlanBuilding> Buildings = new List<PlanBuilding>();
        public readonly List<CardInstance> DrawPile = new List<CardInstance>();
        public readonly List<CardInstance> Discard = new List<CardInstance>();
        public readonly List<CardInstance> Exhaust = new List<CardInstance>();
        /// <summary>
        /// **常驻区（power）**：打出的永久词条牌停在这里 —— 不进弃牌堆、不进消耗堆、不洗回抽牌堆。
        /// 生命周期 = 整场战役（同一个 PlanningMatch）；换一局 = 新建会话，自然清空。
        /// </summary>
        public readonly List<CardInstance> PowerZone = new List<CardInstance>();
        /// <summary>
        /// 永久牌（`permanent`）打出的记录：卡 id 顺序 = 打出顺序。
        /// 棋盘常驻徽标读它；牌本身同样停在 <see cref="PowerZone"/>（不进任何牌堆区）。
        /// </summary>
        public readonly List<string> PermanentPlayed = new List<string>();
        public readonly List<CardInstance> Hand = new List<CardInstance>();
        public readonly List<PlannedSquad> Army = new List<PlannedSquad>();
        /// <summary>本轮生效（每轮 <see cref="BeginPlanning"/> 清空）。</summary>
        public readonly RoundModifiers Mods = new RoundModifiers();
        /// <summary>常驻生效（power 词条；**跨轮不清**，只随整场战役结束消失）。</summary>
        public readonly RoundModifiers PowerMods = new RoundModifiers();
        public readonly List<string> Actions = new List<string>();
        /// <summary>
        /// 本轮的牌堆流水（draw / reshuffle / discard / exhaust），**每轮 BeginPlanning 清空**。
        /// 表现层只读它决定「这张牌从抽牌堆飞入」还是「先播重洗再飞入」。
        /// </summary>
        public readonly List<DeckEvent> DeckEvents = new List<DeckEvent>();
        /// <summary>
        /// 每张手牌的来源：`draw`（从抽牌堆抽到）/ `reshuffle`（这一张是重洗弃牌堆之后才抽到的）。
        /// 长度 = Hand.Count；CAMP_REFORGE_06A 起未打出的手牌跨轮保留，对应来源条目保持不变。
        /// </summary>
        public readonly List<string> HandSources = new List<string>();
        /// <summary>本轮抽牌过程中触发过几次「弃牌堆洗回抽牌堆」。</summary>
        public int ReshuffleThisRound { get; private set; }
        /// <summary>整场累计重洗次数（推演/自检读它）。</summary>
        public int ReshuffleTotal { get; private set; }

        public int PlanningIndex { get; private set; }
        public int Cp { get; private set; }
        public int CpAtStart { get; private set; }

        /// <summary>
        /// 指挥所（城镇大厅）给的 CP 上限加成（BATON_12）：1★ +1 / 2★ +1 / 3★ +2。
        /// 每轮规划开始前由 BoardSession 现算并写入，抽牌/回 CP 都读 <see cref="EffectiveCpCap"/>。
        /// </summary>
        public int CpCapBonus { get; set; }
        /// <summary>指挥所给的额外抽牌（2★/3★ 各 +1）。</summary>
        public int ExtraDraw { get; set; }
        /// <summary>本轮真实 CP 上限（基础 cap + 指挥所）。</summary>
        public int EffectiveCpCap => Math.Max(Cfg.CpCap + CpCapBonus, 1);

        /// <summary>待选废除（null = 没有浮层）。</summary>
        public HandChoiceState PendingChoice { get; private set; }

        /// <summary>
        /// 即时出兵（规划期就在格子里陈列的兵）占的战场人口。
        /// 它们不进 <see cref="Army"/>（已经落地了），但计数要算上，否则 HUD 读数是假的。
        /// </summary>
        public int ExtraPop { get; private set; }

        /// <summary>
        /// 下回合少抽的牌数（BATON_F 黑铁枷锁等诅咒在回合结束仍留在手牌时累计）。
        /// 只影响**下一次** BeginPlanning，抽完即清零。
        /// </summary>
        public int PendingDrawPenalty { get; private set; }

        private readonly Rng _rng;
        private int _serial;
        /// <summary>CAMP_REFORGE_06A：同一 PlanningIndex 内 EndPlanning 幂等（避免重复触发诅咒末结算）。</summary>
        private int _lastEndedPlanningIndex = -1;

        /// <summary>
        /// `deck == null` → 用 planning.json › cards[].count 定义的正式初始牌组（CAMP_REFORGE_06A：5 张）；
        /// `deck != null` → 用宿主给的副本（长局持久牌组 / 已锻造 `+` 态），
        /// 空列表就是空牌组（不偷偷回退到初始牌组）。
        /// 首轮起手与后续抽牌走同一条 DrawCards 路径（真随机，无固定起手脚本）。
        /// </summary>
        public PlanningMatch(PlanningConfig cfg, UnitCatalog units, int seed,
            IReadOnlyList<DeckCardSpec> deck = null)
        {
            Cfg = cfg ?? throw new ArgumentNullException(nameof(cfg));
            Units = units ?? throw new ArgumentNullException(nameof(units));
            _rng = new Rng(seed);

            if (deck == null)
            {
                foreach (CardInstance c in BuildStartingDeck()) DrawPile.Add(c);
            }
            else
            {
                for (int i = 0; i < deck.Count; i++)
                {
                    DeckCardSpec spec = deck[i];
                    if (spec == null || string.IsNullOrEmpty(spec.CardId)) continue;
                    if (!Cfg.Cards.ContainsKey(spec.CardId)) continue;
                    DrawPile.Add(new CardInstance
                    {
                        DefId = spec.CardId,
                        Star = 1,
                        Upgraded = spec.Upgraded,
                        Serial = ++_serial,
                        EnchantId = spec.EnchantmentId,
                        EnchantEffect = spec.EnchantEffect,
                        EnchantValue = spec.EnchantValue,
                        EnchantMin = spec.EnchantMin,
                        EnchantMax = spec.EnchantMax,
                        EnchantNameKey = spec.EnchantNameKey,
                        EnchantDescKey = spec.EnchantDescKey,
                        EnchantIcon = spec.EnchantIcon,
                    });
                }
            }
            Shuffle(DrawPile);
        }

        /// <summary>
        /// 长局开局前用持久牌组替换整副牌（只在 <see cref="BeginPlanning"/> 之前调用）。
        /// 抽牌堆 / 弃牌堆 / 手牌 / 废牌堆 / 常驻区全部清空，按 specs 重建后重洗；
        /// **空列表 = 真空牌组**，绝不静默回退到初始 12 张。
        /// </summary>
        public void ReplaceDeck(IReadOnlyList<DeckCardSpec> deck)
        {
            DrawPile.Clear();
            Discard.Clear();
            Exhaust.Clear();
            PowerZone.Clear();
            Hand.Clear();
            PermanentPlayed.Clear();
            HandSources.Clear();
            DeckEvents.Clear();
            _lastEndedPlanningIndex = -1;
            _serial = 0;
            if (deck == null) return;
            for (int i = 0; i < deck.Count; i++)
            {
                DeckCardSpec spec = deck[i];
                if (spec == null || string.IsNullOrEmpty(spec.CardId)) continue;
                if (!Cfg.Cards.ContainsKey(spec.CardId)) continue;
                DrawPile.Add(new CardInstance
                {
                    DefId = spec.CardId,
                    Star = 1,
                    Upgraded = spec.Upgraded,
                    Serial = ++_serial,
                    EnchantId = spec.EnchantmentId,
                    EnchantEffect = spec.EnchantEffect,
                    EnchantValue = spec.EnchantValue,
                    EnchantMin = spec.EnchantMin,
                    EnchantMax = spec.EnchantMax,
                    EnchantNameKey = spec.EnchantNameKey,
                    EnchantDescKey = spec.EnchantDescKey,
                    EnchantIcon = spec.EnchantIcon,
                });
            }
            Shuffle(DrawPile);
        }

        private List<CardInstance> BuildStartingDeck()
        {
            var list = new List<CardInstance>();
            List<string> ids = Cfg.MakeDeck();
            for (int i = 0; i < ids.Count; i++)
            {
                list.Add(new CardInstance { DefId = ids[i], Star = 1, Serial = ++_serial });
            }
            return list;
        }

        // =================================================================
        // 阶段
        // =================================================================
        public void BeginPlanning()
        {
            PlanningIndex += 1;
            CpAtStart = PlanningIndex == 1 ? Cfg.CpStart : Cfg.CpPerPlanning;
            if (CpAtStart > EffectiveCpCap) CpAtStart = EffectiveCpCap;
            Cp = CpAtStart;

            Army.Clear();
            Mods.Reset();
            Actions.Clear();
            DeckEvents.Clear();
            ReshuffleThisRound = 0;
            ExtraPop = 0;
            PendingChoice = null;
            int drawPenalty = Math.Max(PendingDrawPenalty, 0);
            PendingDrawPenalty = 0;

            // CAMP_REFORGE_06A：Hand / HandSources 跨规划回合保留（旧「兜底弃手」「固定起手脚本」已解除）。
            // 首轮尝试抽 opening_draw 张，后续每轮尝试抽 round_draw 张；
            // DrawCards 自己按手牌空位 / 实际可抽牌数执行，抽牌堆不足才洗回弃牌堆，无牌可抽正常结束。
            int baseDraw = PlanningIndex == 1 ? Cfg.OpeningDraw : Cfg.RoundDraw;
            DrawCards(Math.Max(0, baseDraw + Math.Max(ExtraDraw, 0) - drawPenalty));
            if (drawPenalty > 0) Actions.Add($"draw_penalty:{drawPenalty}");
        }

        /// <summary>
        /// 收规划（CAMP_REFORGE_06A）：
        ///   ① 先结算"回合结束仍在手牌"的诅咒惩罚（每条诅咒只算一次，同一 PlanningIndex 幂等）；
        ///   ② **不再统一弃掉普通手牌** —— 未打出的手牌全部保留（实例身份 / 永久升级 / 附魔 / 来源不变）；
        ///   ③ 只清理本轮临时效果：免费标志（FreeThisTurn）、三合一标记（FromMerge）、混沌现摇费用（CostOverride）。
        ///
        /// 打出的牌已在出牌当刻按各自生命周期进弃牌堆 / 废除堆 / 常驻区（<see cref="BoardSession"/> 唯一入口）；
        /// 抽牌堆不足时才在下一轮 <see cref="DrawCards"/> 里把弃牌堆洗回补抽（严禁在结束规划时并回）。
        /// </summary>
        public void EndPlanning()
        {
            EndPlanning(null);
        }

        /// <summary>
        /// 结束规划并结算诅咒末惩罚（BATON_F，CAMP_REFORGE_06A 保留）：
        ///   · lose_hp     —— 通过 sink 把伤害打到玩家本体（棋盘层不认识血量）；
        ///   · draw_penalty—— 记进 <see cref="PendingDrawPenalty"/>，下一轮抽牌时扣。
        /// 惩罚只按本次结束规划时的手牌算一次；随后保留手牌（只清临时费用/免费标志），不弃牌。
        /// </summary>
        public void EndPlanning(ICardEffectSink sink)
        {
            if (_lastEndedPlanningIndex == PlanningIndex) return;
            _lastEndedPlanningIndex = PlanningIndex;
            ApplyCurseHandEnd(sink);
            ApplyEtherealAndRetain();
            ClearTemporaryHandState();
        }

        /// <summary>
        /// BATON_08：结束规划时处理「虚无」(ethereal) 与全局「保留」开关。
        ///   · 带 ethereal 且仍在手牌的牌 → 移入消耗堆（不放回手牌 / 弃牌堆，不论全局保留开关）；
        ///   · 全局 retain_unused_normal_cards == false 时：其余手牌里带 retain 的留下，其余进弃牌堆；
        ///   · 全局 retain_unused_normal_cards == true 时：其余手牌全部留下（保留字段留待未来翻转，不渲染徽章）。
        /// </summary>
        private void ApplyEtherealAndRetain()
        {
            for (int i = Hand.Count - 1; i >= 0; i--)
            {
                CardInstance inst = Hand[i];
                if (inst == null) continue;
                if (!Cfg.Cards.TryGetValue(inst.DefId, out CardDef def)) continue;
                if (def.Ethereal)
                {
                    RemoveFromHand(inst);
                    ToExhaust(inst);
                    Actions.Add($"ethereal:{def.Id}");
                    continue;
                }
                if (!Cfg.RetainUnusedNormalCards && !def.Retain)
                {
                    RemoveFromHand(inst);
                    ToDiscard(inst);
                    Actions.Add($"discard_end:{def.Id}");
                }
            }
        }

        /// <summary>
        /// 结束规划时清理本轮明确到期的临时状态；牌本身留在手牌里（CAMP_REFORGE_06A RULE B）。
        /// 保留牌不会重新触发「抽到效果」（ApplyOnDraw 只在 DrawCards 新抽到时调用）。
        /// </summary>
        private void ClearTemporaryHandState()
        {
            for (int i = 0; i < Hand.Count; i++)
            {
                CardInstance inst = Hand[i];
                if (inst == null) continue;
                if (!inst.FreeThisTurn && !inst.FromMerge && inst.CostOverride < 0) continue;
                inst.FreeThisTurn = false;
                inst.FromMerge = false;
                inst.CostOverride = -1;
                Actions.Add($"temp_cleared:{inst.DefId}");
            }
        }

        private void ApplyCurseHandEnd(ICardEffectSink sink)
        {
            int hpLoss = 0;
            int drawPenalty = 0;
            for (int i = 0; i < Hand.Count; i++)
            {
                CardInstance inst = Hand[i];
                if (inst == null) continue;
                if (!Cfg.Cards.TryGetValue(inst.DefId, out CardDef def)) continue;
                if (!def.HasCurseHandEnd) continue;
                if (def.CurseHandEndMode == "lose_hp")
                {
                    hpLoss += def.CurseHandEndValue;
                    Actions.Add($"curse_hand_end:{def.Id}:hp-{def.CurseHandEndValue}");
                }
                else if (def.CurseHandEndMode == "draw_penalty")
                {
                    drawPenalty += def.CurseHandEndValue;
                    Actions.Add($"curse_hand_end:{def.Id}:draw-{def.CurseHandEndValue}");
                }
            }
            if (hpLoss > 0) sink?.OnPlayerHpLost(hpLoss);
            if (drawPenalty > 0) PendingDrawPenalty += drawPenalty;
        }

        // =================================================================
        // 手牌 / 牌堆
        // =================================================================
        /// <summary>
        /// 抽牌（唯一实现，CAMP_REFORGE_06A）：
        ///   · 逐张从 `DrawPile` 顶部抽进 `Hand`，不超过手牌上限 `MaxHand`（满手即停，不吞牌）；
        ///   · **只有抽牌堆空了、且还要继续抽**时，才把 `Discard` 全部洗回 `DrawPile`，
        ///     记一次 `reshuffle` 事件（表现层据此播重洗演出），然后继续抽；
        ///   · 两边都空 → 正常结束（不复制、不强制补满）。
        ///   · 只对新抽到的牌调用 ApplyOnDraw；跨轮保留的牌不会再次触发抽到效果。
        /// </summary>
        public int DrawCards(int n)
        {
            int drawn = 0;
            // 本批抽牌里"重洗发生在第几张之前"：>= 它的手牌都标记成 reshuffle
            // （表现层据此先播重洗演出，再把剩下的牌一张张飞出来）。
            int reshuffleAt = -1;
            for (int i = 0; i < n && Hand.Count < Cfg.MaxHand; i++)
            {
                if (DrawPile.Count == 0)
                {
                    if (Discard.Count == 0) break;
                    int back = Discard.Count;
                    DrawPile.AddRange(Discard);
                    Discard.Clear();
                    Shuffle(DrawPile);
                    ReshuffleThisRound += 1;
                    ReshuffleTotal += 1;
                    reshuffleAt = Hand.Count;
                    DeckEvents.Add(new DeckEvent
                    {
                        Kind = "reshuffle",
                        Count = back,
                        HandIndex = Hand.Count,
                        DrawPileAfter = DrawPile.Count,
                    });
                    Actions.Add($"reshuffle:{back}->draw");
                }
                if (DrawPile.Count == 0) break;
                CardInstance inst = DrawPile[0];
                DrawPile.RemoveAt(0);
                Hand.Add(inst);
                ApplyOnDraw(inst);
                string source = reshuffleAt >= 0 && Hand.Count - 1 >= reshuffleAt ? "reshuffle" : "draw";
                HandSources.Add(source);
                DeckEvents.Add(new DeckEvent
                {
                    Kind = "draw",
                    Count = 1,
                    HandIndex = Hand.Count - 1,
                    DrawPileAfter = DrawPile.Count,
                });
                drawn++;
            }
            return drawn;
        }

        /// <summary>
        /// 抽到手牌的**唯一钩子**（BATON_F）：混沌附魔在这里现摇本回合费用。
        /// 所有新抽到的牌（首轮 / 后续 / 重洗补抽）都走它；跨轮保留牌不调用，临时费用由 EndPlanning 清理。
        /// </summary>
        private void ApplyOnDraw(CardInstance inst)
        {
            if (inst == null) return;
            inst.CostOverride = -1;
            if (!string.Equals(inst.EnchantEffect, EnchantmentEffects.Chaos, StringComparison.Ordinal)) return;
            int lo = Math.Max(inst.EnchantMin, 0);
            int hi = Math.Max(inst.EnchantMax, lo);
            inst.CostOverride = _rng.RangeInt(lo, hi);
            Actions.Add($"enchant_chaos:{inst.DefId}={inst.CostOverride}");
        }

        private void Shuffle(List<CardInstance> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = _rng.RangeInt(0, i);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        // =================================================================
        // 查询
        // =================================================================
        /// <summary>手牌里有这张牌（按 token 或者按 defId 都能查到）。</summary>
        public bool HasCard(string tokenOrDefId)
        {
            return InstanceOf(tokenOrDefId) != null;
        }

        public CardInstance InstanceOf(string tokenOrDefId)
        {
            if (string.IsNullOrEmpty(tokenOrDefId)) return null;
            for (int i = 0; i < Hand.Count; i++)
            {
                if (string.Equals(Hand[i].Token, tokenOrDefId, StringComparison.Ordinal)) return Hand[i];
            }
            for (int i = 0; i < Hand.Count; i++)
            {
                if (string.Equals(Hand[i].DefId, tokenOrDefId, StringComparison.Ordinal)) return Hand[i];
            }
            return null;
        }

        public BuildingDef DefOf(PlanBuilding b)
        {
            if (b == null) return null;
            Cfg.Buildings.TryGetValue(b.DefId, out BuildingDef def);
            return def;
        }

        public int CountTag(string tag)
        {
            int n = 0;
            foreach (var b in Buildings)
            {
                var def = DefOf(b);
                if (def != null && def.Tag == tag) n++;
            }
            return n;
        }

        public int CountKind(string kind)
        {
            int n = 0;
            foreach (var b in Buildings)
            {
                var def = DefOf(b);
                if (def != null && def.Kind == kind) n++;
            }
            return n;
        }

        /// <summary>战场人口（pop_weight 合计，含已落地的即时出兵）。**没有上限**。</summary>
        public int ArmyPop
        {
            get
            {
                int pop = ExtraPop;
                for (int i = 0; i < Army.Count; i++)
                {
                    PlannedSquad sq = Army[i];
                    UnitDef def = Units.Get(sq.UnitId);
                    if (def == null) continue;
                    pop += def.PopCountOf(sq.Star) * Math.Max(sq.Units, 1);
                }
                return pop;
            }
        }

        public int FirstFreePlot()
        {
            var used = new HashSet<int>();
            foreach (var b in Buildings) used.Add(b.Plot);
            for (int i = 0; i < Cfg.Cols * Cfg.Rows; i++)
            {
                if (!used.Contains(i)) return i;
            }
            return -1;
        }

        public PlanBuilding BuildingAt(int plot)
        {
            foreach (var b in Buildings)
            {
                if (b.Plot == plot) return b;
            }
            return null;
        }

        /// <summary>拆掉一个规划块；返回是否真的移除了。</summary>
        public bool RemoveBuilding(int plot)
        {
            for (int i = 0; i < Buildings.Count; i++)
            {
                if (Buildings[i].Plot != plot) continue;
                Buildings.RemoveAt(i);
                Actions.Add($"remove@{plot}");
                return true;
            }
            return false;
        }

        // =================================================================
        // 手牌 / 钱包 / 建筑的原子操作（BoardSession 是唯一编排者）
        // =================================================================
        public bool SpendCp(int amount)
        {
            if (amount < 0) return false;
            if (Cp < amount) return false;
            Cp -= amount;
            return true;
        }

        /// <summary>
        /// 加 CP。默认受本轮上限约束；卷轴「急行」允许当回合临时超上限（StS 药水口径），
        /// 由 <paramref name="allowOverflow"/> 显式开启。
        /// </summary>
        public void AddCp(int amount, bool allowOverflow = false)
        {
            if (amount <= 0) return;
            Cp = allowOverflow ? Cp + amount : Math.Min(Cp + amount, EffectiveCpCap);
        }

        /// <summary>BATON_06PD：敌方「肆意妄为」等施加于下一轮规划的 CP 扣减（已由 EnemyRun 封顶不叠加）。</summary>
        public void ApplyCpPenalty(int amount)
        {
            if (amount > 0) Cp = Math.Max(0, Cp - amount);
        }

        /// <summary>
        /// 随机废除（坚毅）：从手牌里随机挑一张**不是刚打出的那张**移入废牌堆。
        /// 返回被废除的 token（"" = 没有其他手牌，安全跳过）。
        /// </summary>
        public string AbolishRandom(CardInstance exclude)
        {
            var pool = new List<CardInstance>();
            for (int i = 0; i < Hand.Count; i++)
            {
                if (exclude != null && ReferenceEquals(Hand[i], exclude)) continue;
                pool.Add(Hand[i]);
            }
            if (pool.Count == 0) return "";
            CardInstance pick = pool[_rng.RangeInt(0, pool.Count - 1)];
            string token = pick.Token;
            RemoveFromHand(pick);
            ToExhaust(pick);
            Actions.Add($"abolish_random:{pick.DefId}");
            return token;
        }

        /// <summary>
        /// 指定废除（坚毅+）：把可选清单挂成待选态。
        ///   0 张 → 直接跳过（返回 false，不产生浮层）；
        ///   1 张 → 自动废除（返回 true，但 <see cref="PendingChoice"/> 仍为 null）；
        ///   ≥2 张 → 生成浮层，等 <see cref="ChooseAbolish"/>。
        /// 返回 true = 这次废除已经处理完（自动或已挂浮层）。
        /// </summary>
        public bool BeginAbolishChoice(CardInstance exclude, string sourceCardId)
        {
            var pool = new List<CardInstance>();
            for (int i = 0; i < Hand.Count; i++)
            {
                if (exclude != null && ReferenceEquals(Hand[i], exclude)) continue;
                pool.Add(Hand[i]);
            }
            if (pool.Count == 0)
            {
                Actions.Add("abolish_choose:skip_empty");
                return false;
            }
            if (pool.Count == 1)
            {
                CardInstance only = pool[0];
                string token = only.Token;
                RemoveFromHand(only);
                ToExhaust(only);
                Actions.Add($"abolish_choose:auto:{only.DefId}");
                _ = token;
                return true;
            }
            PendingChoice = new HandChoiceState { SourceCardId = sourceCardId ?? "" };
            for (int i = 0; i < pool.Count; i++)
            {
                PendingChoice.Tokens.Add(pool[i].Token);
                PendingChoice.CardIds.Add(pool[i].DefId);
            }
            Actions.Add($"abolish_choose:open:{pool.Count}");
            return true;
        }

        /// <summary>浮层里点了一张：移入废牌堆并关闭浮层。token 不在清单里 → 拒绝（不改状态）。</summary>
        public bool ChooseAbolish(string token)
        {
            if (PendingChoice == null || string.IsNullOrEmpty(token)) return false;
            int idx = PendingChoice.Tokens.IndexOf(token);
            if (idx < 0) return false;
            CardInstance inst = InstanceOf(token);
            if (inst == null) return false;
            RemoveFromHand(inst);
            ToExhaust(inst);
            Actions.Add($"abolish_choose:{inst.DefId}");
            PendingChoice = null;
            return true;
        }

        /// <summary>向弃牌堆塞一张状态牌（黏液）：不进奖励池，只在本场循环里恶心玩家。</summary>
        public int AddCardToDiscard(string defId, int count)
        {
            if (string.IsNullOrEmpty(defId) || count <= 0) return 0;
            int made = 0;
            for (int i = 0; i < count; i++)
            {
                var inst = new CardInstance { DefId = defId, Star = 1, Serial = ++_serial };
                Discard.Add(inst);
                made += 1;
            }
            if (made > 0)
            {
                Actions.Add($"inject_discard:{defId}x{made}");
                DeckEvents.Add(new DeckEvent
                {
                    Kind = "discard", Count = made, HandIndex = -1, DrawPileAfter = DrawPile.Count,
                });
            }
            return made;
        }

        public void RemoveFromHand(CardInstance inst)
        {
            if (inst == null) return;
            for (int i = 0; i < Hand.Count; i++)
            {
                if (ReferenceEquals(Hand[i], inst))
                {
                    Hand.RemoveAt(i);
                    // CAMP_REFORGE_06A：来源记录与手牌一一对应 —— 移走手牌时同步移除同位置来源，
                    // 保留牌原有来源不会错位到别的牌上。
                    if (i < HandSources.Count) HandSources.RemoveAt(i);
                    return;
                }
            }
        }

        public void ToDiscard(CardInstance inst)
        {
            if (inst == null) return;
            Discard.Add(inst);
            DeckEvents.Add(new DeckEvent
            {
                Kind = "discard", Count = 1, HandIndex = -1, DrawPileAfter = DrawPile.Count,
            });
        }

        public void ToExhaust(CardInstance inst)
        {
            if (inst == null) return;
            Exhaust.Add(inst);
            DeckEvents.Add(new DeckEvent
            {
                Kind = "exhaust", Count = 1, HandIndex = -1, DrawPileAfter = DrawPile.Count,
            });
        }

        /// <summary>
        /// 打出 power 词条：牌停进常驻区（**不进弃牌堆 / 消耗堆 / 抽牌堆**），
        /// 效果记进 <see cref="PowerMods"/>，跨轮一直生效。
        /// </summary>
        public void ToPower(CardInstance inst)
        {
            if (inst == null) return;
            PowerZone.Add(inst);
            Actions.Add($"power:{inst.DefId}");
        }

        /// <summary>本轮 + 常驻的征召倍率（唯一读数口：界面与内核都读它，不各自相乘）。</summary>
        public double EffectiveTrainCountMult =>
            (Mods.TrainCountMult > 0.0 ? Mods.TrainCountMult : 1.0) *
            (PowerMods.TrainCountMult > 0.0 ? PowerMods.TrainCountMult : 1.0);

        /// <summary>
        /// 一条产兵指令此刻产几名：先乘本轮倍率，再乘常驻（power）倍率。
        /// 内核产兵只走这一处 —— 不许在别处再乘一次。
        /// </summary>
        public int CountOf(int baseCount)
        {
            int n = Mods.CountOf(baseCount);
            if (PowerMods.TrainCountMult > 0.0 && Math.Abs(PowerMods.TrainCountMult - 1.0) > 1e-9)
            {
                double raw = Math.Max(n, 1) * PowerMods.TrainCountMult;
                n = Math.Max(1, (int)Math.Ceiling(raw - 1e-9));
            }
            return n;
        }

        public void AddToHand(CardInstance inst)
        {
            if (inst == null) return;
            if (Hand.Count >= Cfg.MaxHand)
            {
                // 手牌满了：三合一产物 / 外部发牌不能凭空消失，直接进弃牌堆（并记一条日志给复盘）。
                Actions.Add($"merge_card_overflow:{inst.DefId}@{inst.Star}");
                Discard.Add(inst);
                return;
            }
            Hand.Add(inst);
            // 来源记录与手牌一一对应（外部发牌 / 三合一返牌按 draw 口径记，不影响 HUD 的雷洗演出判定）。
            HandSources.Add("draw");
        }

        public CardInstance NewInstance(string defId, int star, bool free, bool fromMerge, bool upgraded = false)
        {
            return new CardInstance
            {
                DefId = defId,
                Star = Math.Max(star, 1),
                Upgraded = upgraded,
                FreeThisTurn = free,
                FromMerge = fromMerge,
                Serial = ++_serial,
            };
        }

        public PlanBuilding AddBuilding(int plot, string defId, int star)
        {
            var pb = new PlanBuilding
            {
                Plot = plot,
                DefId = defId,
                Star = Math.Clamp(star, 1, Cfg.MaxStar),
                Stack = 0,
            };
            Buildings.Add(pb);
            return pb;
        }

        /// <summary>
        /// 某张建造牌此刻的真实费用（免费牌 = 0；高星牌按 star_cost_mult 抬价；+ 升级可覆盖基础费用）。
        /// BATON_F：轻便 = 基础费用 -N（最低 0）；混沌 = 本回合现摇的绝对费用（抽到时已算好）。
        /// </summary>
        public int CostOf(CardInstance inst)
        {
            if (inst == null) return 0;
            if (inst.FreeThisTurn) return 0;
            if (!Cfg.Cards.TryGetValue(inst.DefId, out CardDef card)) return 0;
            int baseCost = EnchantmentService.LightweightCost(card.CostCpOf(inst.Upgraded),
                inst.EnchantEffect, inst.EnchantValue);
            int cost = Cfg.CostForStar(baseCost, inst.Star);
            if (inst.CostOverride >= 0) return inst.CostOverride;
            return cost;
        }

        // =================================================================
        // 快照
        // =================================================================
        public PlanningSnapshot Snapshot()
        {
            var snap = new PlanningSnapshot
            {
                CpStart = CpAtStart,
                CpLeft = Cp,
                ArmyPop = ArmyPop,
                Buildings = Buildings.Count,
                Barracks = CountKind(BuildingKinds.Producer),
                Farms = CountTag("farm"),
                Towers = CountKind(BuildingKinds.Defense),
            };
            var groups = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var s in Army)
            {
                int men = Math.Max(s.Units, 1);
                snap.ArmyModels += men;
                snap.ArmyCards += 1;
                string key = $"{s.UnitId}★{s.Star}";
                groups.TryGetValue(key, out int n);
                groups[key] = n + men;
            }
            foreach (var kv in groups) snap.Army.Add($"{kv.Key}×{kv.Value}");
            snap.Actions.AddRange(Actions);
            snap.Strategies.AddRange(Mods.Active);
            return snap;
        }
    }
}
