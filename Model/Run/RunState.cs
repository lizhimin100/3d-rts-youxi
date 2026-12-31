using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>长局牌组里的一张牌：只存 card_id + 是否已锻造 + 附魔，战斗时再还原成 CardInstance。</summary>
    public sealed class RunCard
    {
        public string CardId = "";
        public bool Upgraded;
        /// <summary>附魔 id（BATON_F）：一张牌最多一个，跨战斗保留到本局结束。</summary>
        public string EnchantmentId = "";
    }

    /// <summary>路线图节点（运行期）。`Next` 只连向下一层，多岔路由 <see cref="MapGenerator"/> 生成。</summary>
    public sealed class RunNode
    {
        public int Id;
        public int Layer;
        public int Index;
        public string Type = "";
        /// <summary>配置里的关卡 id；`auto_normal` = 进节点时才从普通战池里挑。</summary>
        public string LevelId = "";
        /// <summary>真正打过的关卡（auto_normal 进节点时写死，地图读数也读它）。</summary>
        public string PlayedLevelId = "";
        /// <summary>event 节点在生成时绑定的 events.json id。</summary>
        public string EventId = "";
        public bool Completed;
        public readonly List<int> Next = new List<int>();
    }

    /// <summary>战后未领取的战利品（金币 + 三选一卡牌 + 卷轴）。</summary>
    public sealed class RunRewardPending
    {
        public int NodeId = -1;
        public string NodeType = "";
        public int Gold;
        public bool GoldClaimed;
        public bool Resolved;
        public bool Skipped;
        public string ChosenCardId = "";
        /// <summary>本场掉落的卷轴 id（空 = 没掉）。</summary>
        public string ScrollId = "";
        public bool ScrollClaimed;
        public readonly List<string> CardChoices = new List<string>();
    }

    public sealed class RunShopCard
    {
        public string CardId = "";
        public string Rarity = CardRarities.Common;
        public int Price;
        public bool Sold;
    }

    public sealed class RunShopScroll
    {
        public string ScrollId = "";
        public int Price;
        public bool Sold;
    }

    /// <summary>
    /// 商店里的一格**付费科技**（BATON_E）：槽 1 = 随机 `generic`，槽 2 = 随机 `unit`。
    /// 价格直接读 `techs.json` 的 `cost`（不在代码里另定一份价格表）。
    /// </summary>
    public sealed class RunShopTech
    {
        public string TechId = "";
        public string Rarity = TechRarities.Common;
        public int Price;
        public bool Sold;
    }

    public sealed class RunShopState
    {
        public int NodeId = -1;
        public readonly List<RunShopCard> Cards = new List<RunShopCard>();
        public readonly List<RunShopScroll> Scrolls = new List<RunShopScroll>();
        /// <summary>**2 个固定科技位**：槽 1 通用 / 槽 2 单位（各用一次独立随机，不吃牌组筛选）。</summary>
        public readonly List<RunShopTech> Techs = new List<RunShopTech>();
        public int RemovalsUsed;
    }

    public sealed class RunCampfireState
    {
        public int NodeId = -1;
        public bool Rested;
        /// <summary>BATON_06B legacy：旧存档/旧快照字段，保留兼容；正式流程不再锻造，恒为 false。</summary>
        public bool Forged;
        /// <summary>主行动二选一：**免费科研**（BATON_06B 起与休整互斥，不花钱）。</summary>
        public bool Researched;
        public string ResearchedTechId = "";
        /// <summary>最近一次休整真正恢复的血量（封顶后可能小于 heal_amount，0 = 满血时休整）。</summary>
        public int Healed;
        /// <summary>BATON_06B legacy：旧存档字段保留；恒为 ""。</summary>
        public string ForgedCardId = "";
        /// <summary>BATON_06B：工程整备（免费、不占行动）实际发生的装配变更次数。</summary>
        public int PrepActions;
    }

    /// <summary>
    /// BATON_08 宝箱房运行态：进入即得金币 + 建筑牌三选一（从可用 build_* 建筑牌中随机抽取，
    /// 允许重复出现；选中后直接加入远征牌组）。可跳过且不损失金币、不卡流程。
    /// </summary>
    public sealed class RunChestState
    {
        public int NodeId = -1;
        public int Gold;
        public bool GoldClaimed;
        /// <summary>建筑牌候选 id 列表（长度 = chest.building_card_choices，允许重复）。</summary>
        public readonly List<string> CardChoices = new List<string>();
        public string PickedCardId = "";
        public int PickedIndex = -1;
        /// <summary>已选牌或已跳过 / 已离场。</summary>
        public bool Resolved;
        public bool Skipped;
    }

    /// <summary>当前随机事件节点的运行态（快照由桥暴露给 EventScreen）。</summary>
    public sealed class RunEventState
    {
        public int NodeId = -1;
        public string EventId = "";
        public bool Resolved;
        public int ChosenOption = -1;
        public string ResultKey = "";
        public int ResultAmount;
        public string ResultCardId = "";
        public string ResultScrollId = "";
        /// <summary>本条结果实际命中的附魔 / 遗物 / 科技 / 诅咒（结果文案用，空 = 没有）。</summary>
        public string ResultEnchantId = "";
        public string ResultRelicId = "";
        public string ResultTechId = "";
        public string ResultCurseId = "";
        /// <summary>本选项是否排了一场战斗（`start_battle` 掷中）。</summary>
        public bool PendingBattle;
        public readonly Dictionary<string, int> Numbers =
            new Dictionary<string, int>(StringComparer.Ordinal);
    }

    /// <summary>
    /// 事件排出来的**额外战斗**（岔路追敌 / 黑铁巡逻硬闯）：不属于地图节点，
    /// 打赢后只发额外战利品，不打三选一、不推进层数。
    /// </summary>
    public sealed class RunQueuedBattle
    {
        public int NodeId = -1;
        public string LevelId = "";
        public bool Elite;
        public int GoldReward;
        public bool RareCard;
        public string SourceEventId = "";
    }

    /// <summary>给 UI 的只读牌组行（含升级态与全部卡面元数据；文案 key 由 ui.csv 解析）。</summary>
    public sealed class RunDeckRow
    {
        public int Index;
        public string CardId = "";
        public bool Upgraded;
        public bool CanUpgrade;
        public string Rarity = CardRarities.Common;
        public string CardType = "";
        public string Lifecycle = "";
        public bool Ethereal;
        public int CostCp;
        public int BuildingStar = 1;
        public string NameKey = "";
        public string DescKey = "";
        public string DisplayName = "";
        public string UnitId = "";
        public string BuildingId = "";
        public string Effect = "";
        public bool Permanent;
        public string TargetMode = "";
        /// <summary>BATON_F：附魔（飘带 + 悬停链式提示读它；数值真源仍是 enchantments.json）。</summary>
        public string EnchantmentId = "";
        public string EnchantmentNameKey = "";
        public string EnchantmentDescKey = "";
        public string EnchantmentIcon = "";
        public string EnchantmentEffect = "";
        public int EnchantmentValue;
        public int EnchantmentMin;
        public int EnchantmentMax = 2;
        /// <summary>不可打出（诅咒 / 状态牌）——界面置灰并解释原因。</summary>
        public bool Unplayable;
        public bool Curse;
    }

    public sealed class RunEnterResult
    {
        public bool Ok;
        public string Reason = "";
        public string Kind = "";
        public int NodeId = -1;
        public string NodeType = "";
        public string LevelId = "";
    }

    public sealed class RunActionResult
    {
        public bool Ok;
        public string Reason = "";
        public string CardId = "";
        public int Amount;
        public int Price;

        public static RunActionResult Fail(string reason)
        {
            return new RunActionResult { Ok = false, Reason = reason };
        }

        public static RunActionResult Success(string cardId = "", int amount = 0, int price = 0)
        {
            return new RunActionResult { Ok = true, Reason = "ok", CardId = cardId, Amount = amount, Price = price };
        }
    }

    /// <summary>
    /// 长局状态机（纯 C#，零 Godot）：
    ///   · 玩家 80/80、99 金、持久化牌组（含 `+` 升级态）、已走节点、删牌计数、可复现种子；
    ///   · 9 层 × 4 列多岔路 DAG + 战斗 / 精英 / 商店 / 营火 / 随机事件 / 关底 Boss；
    ///   · 3 槽卷轴背包（商店可买、战利品可捡、规划期可用、任意界面可丢）；
    ///   · 事件收益 / 代价全部在 <see cref="ChooseEventOption"/> 唯一结算；
    ///   · 战斗内塞入的临时牌与废除效果**只属于单场** —— 持久牌组只在战前被复制进战斗，战后从不回写。
    ///
    /// 铁律：这里不出现任何 UI / 引擎概念；界面只读属性、转发玩家选择。
    /// </summary>
    public sealed class RunState
    {
        public readonly RunConfig Config;
        public readonly PlanningConfig Planning;
        public readonly LevelSet Levels;
        public readonly ScrollCatalog ScrollDefs;
        public readonly EventCatalog EventDefs;
        public readonly int Seed;

        public int MaxHp { get; private set; }
        public int Hp { get; private set; }
        public int Gold { get; private set; }

        public int CurrentLayer { get; private set; }
        public int LayerReached { get; private set; }
        public int LayerCount { get; private set; }
        public int ActiveNodeId { get; private set; } = -1;
        /// <summary>最近一个完成的节点；下一层可选节点 = 它的 Next（多岔路必须按边走）。</summary>
        public int LastNodeId { get; private set; } = -1;

        public bool Finished { get; private set; }
        public bool Victory { get; private set; }

        public int RemovedCards { get; private set; }
        public int EnemiesDefeated { get; private set; }
        public int GoldEarned { get; private set; }

        public RunRewardPending PendingReward { get; private set; }
        public RunShopState Shop { get; private set; }
        public RunCampfireState Campfire { get; private set; }
        public RunChestState Chest { get; private set; }
        public RunEventState Event { get; private set; }

        /// <summary>连胜未掉卷轴的场数（普通战每场 +10% 递增掉率）。</summary>
        public int ScrollMissStreak { get; private set; }
        /// <summary>已入袋的卷轴（上限 Config.ScrollSlots）。</summary>
        public readonly List<string> Scrolls = new List<string>();
        public int ScrollSlots => Config.ScrollSlots;
        public bool ScrollSlotsFull => Scrolls.Count >= Math.Max(Config.ScrollSlots, 0);

        public readonly List<RunCard> Deck = new List<RunCard>();
        public readonly List<RunNode> Nodes = new List<RunNode>();

        // ---- BATON_E：付费科技（本局已研究 + 注册表）----
        /// <summary>科技注册表（桥在长局开局时挂上；空表 = 本局无科技）。</summary>
        public TechCatalog Techs { get; set; } = TechCatalog.Empty;
        /// <summary>本局已研究的科技 id（**只增不减**，跨节点保留）。</summary>
        public readonly List<string> ResearchedTechs = new List<string>();

        public bool HasTech(string techId)
        {
            return !string.IsNullOrEmpty(techId) && ResearchedTechs.Contains(techId);
        }

        /// <summary>当前可研究科技（营火付费研究的候选表）。</summary>
        public List<TechDef> EligibleTechs() => Techs.Eligible(ResearchedTechs);

        public TechDef EligibleTech(string techId)
        {
            TechDef def = Techs.Get(techId);
            return def != null && Techs.IsEligible(def, ResearchedTechs) ? def : null;
        }

        // ---- BATON_F：附魔 / 遗物 / 事件额外战斗 ----
        /// <summary>附魔注册表（桥在长局开局时挂上；空表 = 本局无附魔）。</summary>
        public EnchantmentCatalog Enchantments { get; set; } = EnchantmentCatalog.Empty;
        /// <summary>遗物注册表（桥在长局开局时挂上）。</summary>
        public RelicCatalog RelicDefs { get; set; } = RelicCatalog.Empty;
        /// <summary>本局已拾取的遗物（**只增不减**，同名不重复）。</summary>
        public readonly List<string> Relics = new List<string>();
        /// <summary>事件排出来的额外战斗（打完才能继续前进）。</summary>
        public RunQueuedBattle QueuedBattle { get; private set; }

        /// <summary>
        /// CAMP_REFORGE_02：本局远征的蓝图拥有与五槽装配。
        /// 生命周期 = 整场远征（跨遭遇保留）；新远征 = 新建 RunState，重置为初始装配。
        /// </summary>

        public bool HasRelic(string relicId)
        {
            return !string.IsNullOrEmpty(relicId) && Relics.Contains(relicId);
        }

        public RelicDef RelicFor(string relicId) => RelicDefs.Get(relicId);

        private readonly Rng _rng;

        private RunState(RunConfig config, PlanningConfig planning, LevelSet levels,
            ScrollCatalog scrolls, EventCatalog events, int seed)
        {
            Config = config ?? throw new ArgumentNullException(nameof(config));
            Planning = planning ?? throw new ArgumentNullException(nameof(planning));
            Levels = levels ?? throw new ArgumentNullException(nameof(levels));
            ScrollDefs = scrolls ?? ScrollCatalog.FromDict(null, new List<string>());
            EventDefs = events ?? EventCatalog.FromDict(null, new List<string>());
            Seed = seed;
            _rng = new Rng(seed);
            MaxHp = Math.Max(config.MaxHp, 1);
            Hp = Math.Min(Math.Max(config.StartHp, 1), MaxHp);
            Gold = Math.Max(config.StartGold, 0);
        }

        public static RunState Create(RunConfig config, PlanningConfig planning, LevelSet levels,
            ScrollCatalog scrolls, EventCatalog events, int seed)
        {
            var state = new RunState(config, planning, levels, scrolls, events, seed);
            state.BuildMap();
            state.BuildStartingDeck();
            return state;
        }

        // =================================================================
        // 构建
        // =================================================================
        private void BuildStartingDeck()
        {
            Deck.Clear();
            List<string> ids = Planning.MakeDeck();
            for (int i = 0; i < ids.Count; i++)
                Deck.Add(new RunCard { CardId = ids[i], Upgraded = false });
        }

        private void BuildMap()
        {
            Nodes.Clear();
            MapGenerator.Build(Config, Seed, EventDefs.Ids(), Nodes);
            LayerCount = 0;
            foreach (RunNode node in Nodes)
                LayerCount = Math.Max(LayerCount, node.Layer);
        }

        // =================================================================
        // 查询
        // =================================================================
        public RunNode NodeById(int id)
        {
            for (int i = 0; i < Nodes.Count; i++)
                if (Nodes[i].Id == id) return Nodes[i];
            return null;
        }

        public RunNode ActiveNode => NodeById(ActiveNodeId);
        public RunNode LastNode => NodeById(LastNodeId);
        public EventDef ActiveEventDef => Event != null ? EventDefs.Get(Event.EventId) : null;

        public bool IsBattleActive => ActiveNode != null && RunConfig.IsBattleType(ActiveNode.Type);

        /// <summary>当前可走的下一层节点（严格沿上一节点的 Next；起始层全部可选）。</summary>
        public List<RunNode> AvailableNodes()
        {
            var result = new List<RunNode>();
            if (Finished || ActiveNodeId >= 0 || QueuedBattle != null) return result;
            if (LastNodeId < 0)
            {
                foreach (RunNode node in Nodes)
                    if (node.Layer == 1 && !node.Completed) result.Add(node);
                return result;
            }
            RunNode last = NodeById(LastNodeId);
            if (last == null) return result;
            foreach (int id in last.Next)
            {
                RunNode node = NodeById(id);
                if (node != null && !node.Completed) result.Add(node);
            }
            return result;
        }

        public bool IsAvailable(int nodeId)
        {
            foreach (RunNode node in AvailableNodes())
                if (node.Id == nodeId) return true;
            return false;
        }

        /// <summary>"completed" / "available" / "current" / "locked"（地图只读这个）。</summary>
        public string NodeState(RunNode node)
        {
            if (node == null) return "locked";
            if (node.Completed) return "completed";
            if (node.Id == ActiveNodeId) return "current";
            return IsAvailable(node.Id) ? "available" : "locked";
        }

        /// <summary>
        /// 节点真正要打的关卡：固定关卡原样返回；`auto_normal` 从普通战池里挑一场本局还没打过的。
        /// 已进过节点（PlayedLevelId 非空）后永远返回那一场，保证读数和实际一致。
        /// </summary>
        public string ResolveNodeLevel(RunNode node)
        {
            if (node == null) return "";
            if (!string.IsNullOrEmpty(node.PlayedLevelId)) return node.PlayedLevelId;
            if (!string.IsNullOrEmpty(node.LevelId) && node.LevelId != "auto_normal") return node.LevelId;
            var used = new HashSet<string>(StringComparer.Ordinal);
            foreach (RunNode other in Nodes)
            {
                if (!other.Completed || !RunConfig.IsBattleType(other.Type)) continue;
                if (!string.IsNullOrEmpty(other.PlayedLevelId)) used.Add(other.PlayedLevelId);
            }
            foreach (string levelId in Config.Map.NormalPool)
                if (!used.Contains(levelId)) return levelId;
            return Config.Map.NormalPool.Count > 0 ? Config.Map.NormalPool[0] : "";
        }

        // =================================================================
        // 进入节点
        // =================================================================
        public RunEnterResult EnterNode(int nodeId)
        {
            if (!IsAvailable(nodeId))
                return new RunEnterResult { Ok = false, Reason = "node_locked", NodeId = nodeId };
            RunNode node = NodeById(nodeId);
            if (node == null)
                return new RunEnterResult { Ok = false, Reason = "node_missing", NodeId = nodeId };

            ActiveNodeId = node.Id;
            Chest = null;
            if (RunConfig.IsBattleType(node.Type))
            {
                node.PlayedLevelId = ResolveNodeLevel(node);
                return new RunEnterResult
                {
                    Ok = true,
                    Reason = "ok",
                    Kind = "battle",
                    NodeId = node.Id,
                    NodeType = node.Type,
                    LevelId = node.PlayedLevelId,
                };
            }
            if (node.Type == RunConfig.TypeShop)
            {
                Shop = BuildShop(node);
                return new RunEnterResult { Ok = true, Reason = "ok", Kind = "shop", NodeId = node.Id, NodeType = node.Type };
            }
            if (node.Type == RunConfig.TypeCampfire)
            {
                Campfire = new RunCampfireState { NodeId = node.Id };
                return new RunEnterResult { Ok = true, Reason = "ok", Kind = "campfire", NodeId = node.Id, NodeType = node.Type };
            }
            if (node.Type == RunConfig.TypeEvent)
            {
                Event = BuildEvent(node);
                return new RunEnterResult { Ok = true, Reason = "ok", Kind = "event", NodeId = node.Id, NodeType = node.Type };
            }
            if (node.Type == RunConfig.TypeChest)
            {
                Chest = BuildChest(node);
                return new RunEnterResult { Ok = true, Reason = "ok", Kind = "chest", NodeId = node.Id, NodeType = node.Type };
            }
            ActiveNodeId = -1;
            return new RunEnterResult { Ok = false, Reason = "node_unknown", NodeId = nodeId };
        }

        // =================================================================
        // 战斗结算
        // =================================================================
        /// <summary>
        /// 单场战斗结束。`outcome` 只认 "win"；其余一律按战败处理（玩家本体血量归零）。
        /// 胜利时普通/精英会生成待领取战利品；Boss 胜利直接结束长局。
        /// </summary>
        public RunActionResult BattleFinished(string outcome, int playerHp)
        {
            // BATON_F：事件排出来的额外战斗——不占地图节点，胜负只发额外战利品。
            if (QueuedBattle != null && ActiveNode == null)
                return FinishQueuedBattle(outcome, playerHp);

            RunNode node = ActiveNode;
            if (node == null || !RunConfig.IsBattleType(node.Type))
                return RunActionResult.Fail("no_battle_node");

            Hp = Clamp(playerHp, 0, MaxHp);
            LayerReached = Math.Max(LayerReached, node.Layer);
            ActiveNodeId = -1;
            PendingReward = null;
            Shop = null;
            Campfire = null;
            Event = null;

            if (outcome != "win")
            {
                Hp = 0;
                Finished = true;
                Victory = false;
                return RunActionResult.Success("", 0, 0);
            }

            node.Completed = true;
            LastNodeId = node.Id;
            CurrentLayer = Math.Max(CurrentLayer, node.Layer);
            EnemiesDefeated += 1;

            if (node.Type == RunConfig.TypeBoss)
            {
                Finished = true;
                Victory = true;
                return RunActionResult.Success("", 0, 0);
            }

            int[] range = node.Type == RunConfig.TypeElite ? Config.EliteGold : Config.NormalGold;
            int gold = range != null && range.Length == 2 ? _rng.RangeInt(range[0], range[1]) : 0;
            PendingReward = new RunRewardPending
            {
                NodeId = node.Id,
                NodeType = node.Type,
                Gold = gold,
            };
            PendingReward.CardChoices.AddRange(GenerateRewardChoices(node.Type));
            PendingReward.ScrollId = RollRewardScroll(node.Type);
            return RunActionResult.Success("", gold, 0);
        }

        /// <summary>
        /// 事件额外战斗的收尾（BATON_F）：赢了发额外金币 / 稀有牌，输了照常结束本局。
        /// 不走三选一、不推进层数 —— 它在事件节点已经完成之后才开打。
        /// </summary>
        private RunActionResult FinishQueuedBattle(string outcome, int playerHp)
        {
            RunQueuedBattle battle = QueuedBattle;
            QueuedBattle = null;
            Hp = Clamp(playerHp, 0, MaxHp);
            if (outcome != "win")
            {
                Hp = 0;
                Finished = true;
                Victory = false;
                return RunActionResult.Success("", 0, 0);
            }
            if (battle.GoldReward > 0)
            {
                Gold += battle.GoldReward;
                GoldEarned += battle.GoldReward;
            }
            string cardId = "";
            if (battle.RareCard)
            {
                var pool = new List<CardDef>();
                foreach (CardDef card in RewardPool())
                    if (card.RarityOf(false) == CardRarities.Rare) pool.Add(card);
                if (pool.Count == 0) pool = RewardPool();
                if (pool.Count > 0)
                {
                    CardDef pick = pool[_rng.RangeInt(0, pool.Count - 1)];
                    Deck.Add(new RunCard { CardId = pick.Id, Upgraded = false });
                    cardId = pick.Id;
                }
            }
            return RunActionResult.Success(cardId, battle.GoldReward, 0);
        }

        /// <summary>
        /// 卷轴掉率：普通战基础 40%，每漏掉一场 +10%（封顶 100%）；精英战固定 80%。
        /// 数值全部来自 run_config，规则只写这一份。
        /// </summary>
        private string RollRewardScroll(string nodeType)
        {
            if (Config.ScrollPool.Count == 0) return "";
            // 袋子已满就不再掉（避免战利品面板出现一个永远领不了、又卡住「继续前进」的卷轴）。
            if (ScrollSlotsFull) return "";
            double chance = nodeType == RunConfig.TypeElite
                ? Config.ScrollEliteChance
                : Config.ScrollBattleChance + Config.ScrollMissStep * Math.Max(ScrollMissStreak, 0);
            chance = Math.Min(Math.Max(chance, 0.0), 1.0);
            bool hit = _rng.NextFloat() < chance;
            if (!hit)
            {
                ScrollMissStreak += 1;
                return "";
            }
            ScrollMissStreak = 0;
            return Config.ScrollPool[_rng.RangeInt(0, Config.ScrollPool.Count - 1)];
        }

        /// <summary>领取本场卷轴并入袋（槽位来自 run_config；满槽则留在待领取）。</summary>
        public string ClaimRewardScroll()
        {
            if (PendingReward == null || PendingReward.ScrollClaimed) return "";
            string id = PendingReward.ScrollId ?? "";
            if (string.IsNullOrEmpty(id)) return "";
            if (ScrollSlotsFull) return "";
            PendingReward.ScrollClaimed = true;
            Scrolls.Add(id);
            return id;
        }

        /// <summary>领取战后金币；重复领取返回 0。返回本次真正加进钱包的数量。</summary>
        public int ClaimRewardGold()
        {
            if (PendingReward == null || PendingReward.GoldClaimed) return 0;
            PendingReward.GoldClaimed = true;
            Gold += PendingReward.Gold;
            GoldEarned += PendingReward.Gold;
            return PendingReward.Gold;
        }

        public RunActionResult ChooseRewardCard(int index)
        {
            if (PendingReward == null) return RunActionResult.Fail("no_reward");
            if (PendingReward.Resolved) return RunActionResult.Fail("reward_resolved");
            if (index < 0 || index >= PendingReward.CardChoices.Count) return RunActionResult.Fail("reward_index");
            string cardId = PendingReward.CardChoices[index];
            Deck.Add(new RunCard { CardId = cardId, Upgraded = false });
            PendingReward.Resolved = true;
            PendingReward.Skipped = false;
            PendingReward.ChosenCardId = cardId;
            return RunActionResult.Success(cardId);
        }

        /// <summary>
        /// BATON_05A（StS 奖励流）：跳过**只关闭选牌弹窗** —— 只记 Skipped，不置 Resolved、不入袋。
        /// 战利品页的「卡牌奖励」入口保持可点（可再次 ChooseRewardCard 选牌）；
        /// 真正离场时由 <see cref="LeaveReward"/> 清理未领奖励（未选则保持 Skipped 并清空 PendingReward）。
        /// </summary>
        public RunActionResult SkipRewardCards()
        {
            if (PendingReward == null) return RunActionResult.Fail("no_reward");
            if (PendingReward.Resolved) return RunActionResult.Fail("reward_resolved");
            PendingReward.Skipped = true;
            return RunActionResult.Success();
        }

        /// <summary>离开战利品弹窗：没领的金币自动进钱包，没抓的牌算跳过（绝不吞奖励）。</summary>
        public void LeaveReward()
        {
            if (PendingReward == null) return;
            if (!PendingReward.GoldClaimed) ClaimRewardGold();
            ClaimRewardScroll();
            if (!PendingReward.Resolved) SkipRewardCards();
            PendingReward = null;
        }

        // =================================================================
        // 卷轴（StS 药水）
        // =================================================================
        public ScrollDef ScrollDefFor(string id) => ScrollDefs.Get(id);

        /// <summary>把一张卷轴塞进背包；满槽 / 未知 id / 重复槽位上限都会失败。</summary>
        public bool GrantScroll(string scrollId)
        {
            if (ScrollDefs.Get(scrollId) == null) return false;
            if (ScrollSlotsFull) return false;
            Scrolls.Add(scrollId);
            return true;
        }

        /// <summary>
        /// 规划期使用一张卷轴（唯一结算口）。效果只写在这里，界面只转发 slot。
        /// `match / player / enemies` 是本场战斗的真实模型对象；`planning=false` 时拒绝。
        /// </summary>
        public RunActionResult UseScroll(int slot, PlanningMatch match, PlayerBodyState player,
            EnemyRun enemies, bool planning)
        {
            if (slot < 0 || slot >= Scrolls.Count) return RunActionResult.Fail("scroll_slot");
            string scrollId = Scrolls[slot];
            ScrollDef def = ScrollDefs.Get(scrollId);
            if (def == null) return RunActionResult.Fail("scroll_unknown");
            if (!planning) return RunActionResult.Fail("not_planning");

            int applied = def.Amount;
            switch (def.Effect)
            {
                case ScrollEffects.Strength:
                    if (player == null) return RunActionResult.Fail("no_player");
                    if (!player.Statuses.Apply("strength", def.Amount))
                        return RunActionResult.Fail("status_rejected");
                    break;
                case ScrollEffects.IronWall:
                    if (player == null) return RunActionResult.Fail("no_player");
                    if (!player.Statuses.Apply("iron_wall", def.Amount))
                        return RunActionResult.Fail("status_rejected");
                    break;
                case ScrollEffects.Cp:
                    if (match == null) return RunActionResult.Fail("no_match");
                    match.AddCp(def.Amount, true);
                    break;
                case ScrollEffects.Draw:
                    if (match == null) return RunActionResult.Fail("no_match");
                    if (match.Hand.Count >= match.Cfg.MaxHand) return RunActionResult.Fail("hand_full");
                    if (match.DrawPile.Count == 0 && match.Discard.Count == 0)
                        return RunActionResult.Fail("no_cards");
                    applied = match.DrawCards(def.Amount);
                    if (applied <= 0) return RunActionResult.Fail("no_cards");
                    break;
                case ScrollEffects.Fragile:
                    if (enemies == null) return RunActionResult.Fail("no_enemies");
                    int hit = 0;
                    foreach (EnemyBodyState body in enemies.Bodies)
                    {
                        if (body == null || !body.Alive || body.Statuses == null) continue;
                        if (body.Statuses.Apply("fragile", def.Amount)) hit += 1;
                    }
                    if (hit == 0) return RunActionResult.Fail("no_enemies");
                    break;
                default:
                    return RunActionResult.Fail("scroll_unknown");
            }

            Scrolls.RemoveAt(slot);
            return RunActionResult.Success(scrollId, applied);
        }

        /// <summary>丢弃一张卷轴（任意界面可用）。返回卷轴 id；空槽返回 ""。</summary>
        public string DiscardScroll(int slot)
        {
            if (slot < 0 || slot >= Scrolls.Count) return "";
            string id = Scrolls[slot];
            Scrolls.RemoveAt(slot);
            return id;
        }

        // =================================================================
        // 商店
        // =================================================================
        public int ShopRemovePrice => Config.RemoveBase + Config.RemoveIncrement * Math.Max(RemovedCards, 0);

        public int ShopRemovalsLeft => Shop == null ? 0 : Math.Max(Config.RemovePerVisit - Shop.RemovalsUsed, 0);

        private RunShopState BuildShop(RunNode node)
        {
            var state = new RunShopState { NodeId = node.Id };
            List<CardDef> pool = RewardPool();
            var chosen = new List<CardDef>();
            var typeCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            int want = Math.Min(Config.ShopSlots, pool.Count);
            while (chosen.Count < want)
            {
                CardDef card = PickShopCard(pool, chosen, typeCounts);
                if (card == null) break;
                int basePrice = Config.ShopPriceBase.TryGetValue(card.Rarity, out int p) ? p : 0;
                double factor = Config.ShopJitterMin
                    + _rng.NextFloat() * Math.Max(Config.ShopJitterMax - Config.ShopJitterMin, 0.0);
                state.Cards.Add(new RunShopCard
                {
                    CardId = card.Id,
                    Rarity = card.Rarity,
                    Price = RoundPrice(basePrice, factor),
                });
            }
            BuildShopScrolls(state);
            BuildShopTechs(state);
            return state;
        }

        private void BuildShopScrolls(RunShopState state)
        {
            if (ScrollDefs.All.Count == 0) return;
            int want = Math.Min(
                _rng.RangeInt(ScrollDefs.ShopSlotsMin, ScrollDefs.ShopSlotsMax),
                ScrollDefs.All.Count);
            var pool = new List<ScrollDef>(ScrollDefs.All);
            for (int i = pool.Count - 1; i > 0; i--)
            {
                int j = _rng.RangeInt(0, i);
                (pool[i], pool[j]) = (pool[j], pool[i]);
            }
            for (int i = 0; i < want; i++)
            {
                int basePrice = _rng.RangeInt(ScrollDefs.ShopPriceMin, ScrollDefs.ShopPriceMax);
                double factor = 1.0 + (_rng.NextFloat() * 2.0 - 1.0) * ScrollDefs.ShopPriceJitter;
                state.Scrolls.Add(new RunShopScroll
                {
                    ScrollId = pool[i].Id,
                    Price = RoundPrice(basePrice, factor),
                });
            }
        }

        /// <summary>
        /// **商店 2 个固定科技位**（BATON_E）：
        ///   · 槽 1 = 随机 `generic` 科技；槽 2 = 随机 `unit` 科技；
        ///   · 每槽各自一次独立随机（同一店两槽不会互相顶掉）；
        ///   · 只按"本局可研究"过滤，**不吃牌组筛选**；
        ///   · 该槽没有候选（例如整条链都研究完了）就留空，不硬塞。
        /// </summary>
        private void BuildShopTechs(RunShopState state)
        {
            if (Techs == null || Techs.Count == 0) return;
            var eligible = Techs.Eligible(ResearchedTechs);
            AddShopTech(state, eligible, TechCategories.Generic);
            AddShopTech(state, eligible, TechCategories.Unit);
        }

        private void AddShopTech(RunShopState state, List<TechDef> eligible, string category)
        {
            var pool = new List<TechDef>();
            for (int i = 0; i < eligible.Count; i++)
            {
                if (eligible[i].Category == category) pool.Add(eligible[i]);
            }
            if (pool.Count == 0) return;
            TechDef pick = pool[_rng.RangeInt(0, pool.Count - 1)];
            state.Techs.Add(new RunShopTech
            {
                TechId = pick.Id,
                Rarity = pick.Rarity,
                Price = Math.Max(pick.Cost, 0),
            });
        }

        /// <summary>买一格科技：先查资格（不重复研究），再扣金 —— 失败一个铜板都不扣。</summary>
        public RunActionResult BuyShopTech(int slot)
        {
            if (Shop == null) return RunActionResult.Fail("no_shop");
            if (slot < 0 || slot >= Shop.Techs.Count) return RunActionResult.Fail("slot");
            RunShopTech row = Shop.Techs[slot];
            if (row.Sold) return RunActionResult.Fail("sold");
            TechDef def = EligibleTech(row.TechId);
            if (def == null) return RunActionResult.Fail("tech_unavailable");
            if (Gold < row.Price) return RunActionResult.Fail("no_gold");
            Gold -= row.Price;
            row.Sold = true;
            ResearchedTechs.Add(def.Id);
            return RunActionResult.Success(def.Id, 0, row.Price);
        }

        private CardDef PickShopCard(List<CardDef> pool, List<CardDef> chosen, Dictionary<string, int> typeCounts)
        {
            string rarity = PickRarity(Config.ShopRarityWeights);
            var candidates = new List<CardDef>();
            var fallback = new List<CardDef>();
            foreach (CardDef card in pool)
            {
                if (chosen.Contains(card)) continue;
                fallback.Add(card);
                if (card.RarityOf(false) == rarity) candidates.Add(card);
            }
            if (candidates.Count == 0) candidates = fallback;
            if (candidates.Count == 0) return null;

            int minType = int.MaxValue;
            foreach (CardDef card in candidates)
            {
                typeCounts.TryGetValue(card.CardType, out int n);
                if (n < minType) minType = n;
            }
            var best = new List<CardDef>();
            foreach (CardDef card in candidates)
            {
                typeCounts.TryGetValue(card.CardType, out int n);
                if (n == minType) best.Add(card);
            }
            CardDef pick = best[_rng.RangeInt(0, best.Count - 1)];
            typeCounts.TryGetValue(pick.CardType, out int old);
            typeCounts[pick.CardType] = old + 1;
            chosen.Add(pick);
            return pick;
        }

        public RunActionResult BuyShopCard(int slot)
        {
            if (Shop == null) return RunActionResult.Fail("no_shop");
            if (slot < 0 || slot >= Shop.Cards.Count) return RunActionResult.Fail("slot");
            RunShopCard card = Shop.Cards[slot];
            if (card.Sold) return RunActionResult.Fail("sold");
            if (Gold < card.Price) return RunActionResult.Fail("no_gold");
            Gold -= card.Price;
            card.Sold = true;
            Deck.Add(new RunCard { CardId = card.CardId, Upgraded = false });
            return RunActionResult.Success(card.CardId, 0, card.Price);
        }

        /// <summary>买一卷卷轴：先查槽位，再扣金 —— 满槽时一个铜板都不扣。</summary>
        public RunActionResult BuyShopScroll(int slot)
        {
            if (Shop == null) return RunActionResult.Fail("no_shop");
            if (slot < 0 || slot >= Shop.Scrolls.Count) return RunActionResult.Fail("slot");
            RunShopScroll scroll = Shop.Scrolls[slot];
            if (scroll.Sold) return RunActionResult.Fail("sold");
            if (ScrollSlotsFull) return RunActionResult.Fail("scroll_slots_full");
            if (Gold < scroll.Price) return RunActionResult.Fail("no_gold");
            Gold -= scroll.Price;
            scroll.Sold = true;
            Scrolls.Add(scroll.ScrollId);
            return RunActionResult.Success(scroll.ScrollId, 0, scroll.Price);
        }

        public RunActionResult RemoveShopCard(int deckIndex)
        {
            if (Shop == null) return RunActionResult.Fail("no_shop");
            if (ShopRemovalsLeft <= 0) return RunActionResult.Fail("remove_used");
            if (deckIndex < 0 || deckIndex >= Deck.Count) return RunActionResult.Fail("deck_index");
            if (Deck.Count <= 1) return RunActionResult.Fail("last_card");
            int price = ShopRemovePrice;
            if (Gold < price) return RunActionResult.Fail("no_gold");
            string cardId = Deck[deckIndex].CardId;
            Gold -= price;
            Deck.RemoveAt(deckIndex);
            RemovedCards += 1;
            Shop.RemovalsUsed += 1;
            return RunActionResult.Success(cardId, 0, price);
        }

        public void LeaveShop()
        {
            if (Shop == null) return;
            CompleteActiveNode();
            Shop = null;
        }

        // =================================================================
        // 随机事件
        // =================================================================
        private RunEventState BuildEvent(RunNode node)
        {
            EventDef def = EventDefs.Get(node.EventId);
            if (def == null && EventDefs.All.Count > 0) def = EventDefs.All[0];
            return new RunEventState
            {
                NodeId = node.Id,
                EventId = def != null ? def.Id : "",
            };
        }

        /// <summary>
        /// 结算一个事件选项（唯一入口）。所有校验都在任何扣血 / 扣金之前完成；
        /// 需要挑牌的选项要求传 deckIndex（-1 = 先让界面弹选牌器）。
        /// </summary>
        public RunActionResult ChooseEventOption(int optionIndex, int deckIndex = -1)
        {
            var picks = new List<int>();
            if (deckIndex >= 0) picks.Add(deckIndex);
            return ChooseEventOption(optionIndex, picks);
        }

        /// <summary>
        /// 结算一个事件选项（多选版，BATON_F）：`transform_card` / `remove_card` 可以一次挑 N 张。
        /// 校验顺序固定：静态代价 → 挑牌（数量 / 范围 / 去重）→ 全部 ops 干跑 → 通过后才动状态。
        /// </summary>
        public RunActionResult ChooseEventOption(int optionIndex, IReadOnlyList<int> deckIndexes)
        {
            if (Event == null) return RunActionResult.Fail("no_event");
            if (Event.Resolved) return RunActionResult.Fail("event_resolved");
            EventDef def = EventDefs.Get(Event.EventId);
            if (def == null || optionIndex < 0 || optionIndex >= def.Options.Count)
                return RunActionResult.Fail("event_option");
            EventOptionDef opt = def.Options[optionIndex];

            // ---- ① 旧字段的静态代价（BATON_15 五个事件照旧）----
            if (opt.CostHp > 0 && Hp <= opt.CostHp) return RunActionResult.Fail("not_enough_hp");
            if (opt.CostGold > 0 && Gold < opt.CostGold) return RunActionResult.Fail("no_gold");
            if (!string.IsNullOrEmpty(opt.ScrollMode) && ScrollSlotsFull)
                return RunActionResult.Fail("scroll_slots_full");

            // ---- ② 挑牌：数量 / 范围 / 去重（新旧字段统一）----
            var picks = new List<int>();
            int needPicks = opt.PickCount;
            if (needPicks > 0)
            {
                if (deckIndexes == null) return RunActionResult.Fail("need_card");
                var seen = new HashSet<int>();
                for (int i = 0; i < deckIndexes.Count; i++)
                {
                    int idx = deckIndexes[i];
                    if (idx < 0 || idx >= Deck.Count) return RunActionResult.Fail("need_card");
                    if (!seen.Add(idx)) return RunActionResult.Fail("need_card");
                    picks.Add(idx);
                }
                if (picks.Count != needPicks) return RunActionResult.Fail("need_card");
            }

            // 旧字段（删牌）仍然只认第一张。
            // BATON_06B：卡牌升级（upgrade_card / random_upgrade_card）已从正式事件流程移除，
            // EventCatalog 会把这类选项放进 RetiredOptions，绝不进入 def.Options。
            int legacyIndex = picks.Count > 0 ? picks[0] : -1;
            if (opt.IsLegacyCardUpgrade) return RunActionResult.Fail("forge_removed");

            // ---- ③ 全部 ops 干跑：任何一条不满足都不改状态 ----
            string invalid = ValidateEventOps(opt, picks);
            if (!string.IsNullOrEmpty(invalid)) return RunActionResult.Fail(invalid);

            // ---- 以上全部校验通过，下面才真正改状态 ----
            var outcome = new EventApplyResult();
            if (opt.CostHp > 0)
            {
                Hp -= opt.CostHp;
                outcome.HpChanged -= opt.CostHp;
                outcome.CostHp += opt.CostHp;
            }
            if (opt.CostGold > 0)
            {
                Gold -= opt.CostGold;
                outcome.GoldDelta -= opt.CostGold;
                outcome.CostGold += opt.CostGold;
            }
            if (opt.GainGold > 0)
            {
                Gold += opt.GainGold;
                GoldEarned += opt.GainGold;
                outcome.GoldDelta += opt.GainGold;
            }
            if (opt.MaxHpGain > 0)
            {
                MaxHp += opt.MaxHpGain;
                outcome.MaxHpDelta += opt.MaxHpGain;
            }
            if (opt.HealHp > 0)
            {
                int healed = Math.Min(opt.HealHp, Math.Max(MaxHp - Hp, 0));
                Hp += healed;
                outcome.HpChanged += healed;
                outcome.Heal += healed;
            }

            string grantedScroll = "";
            if (!string.IsNullOrEmpty(opt.ScrollMode))
            {
                grantedScroll = PickEventScroll(opt);
                if (!string.IsNullOrEmpty(grantedScroll)) Scrolls.Add(grantedScroll);
            }
            if (!string.IsNullOrEmpty(opt.CardMode))
            {
                CardDef card = PickEventCard(opt.CardMode);
                if (card != null)
                {
                    Deck.Add(new RunCard { CardId = card.Id, Upgraded = false });
                    outcome.CardId = card.Id;
                }
            }
            if (opt.RemoveCard)
            {
                outcome.CardId = Deck[legacyIndex].CardId;
                Deck.RemoveAt(legacyIndex);
                RemovedCards += 1;
                outcome.Removed += 1;
            }

            ApplyEventOps(opt, picks, outcome);

            Event.Resolved = true;
            Event.ChosenOption = optionIndex;
            Event.ResultKey = opt.ResultKey;
            Event.ResultCardId = outcome.CardId;
            Event.ResultScrollId = grantedScroll;
            Event.ResultEnchantId = outcome.EnchantId;
            Event.ResultRelicId = outcome.RelicId;
            Event.ResultTechId = outcome.TechId;
            Event.ResultCurseId = outcome.CurseId;
            Event.ResultAmount = outcome.GoldDelta > 0 ? outcome.GoldDelta : Math.Abs(outcome.HpChanged);
            Event.Numbers["hp"] = outcome.HpChanged;
            Event.Numbers["gold"] = outcome.GoldDelta;
            Event.Numbers["max_hp"] = outcome.MaxHpDelta;
            Event.Numbers["heal"] = outcome.Heal;
            Event.Numbers["cost_hp"] = outcome.CostHp;
            Event.Numbers["cost_gold"] = outcome.CostGold;
            Event.Numbers["cards"] = outcome.Removed;
            return RunActionResult.Success(outcome.CardId, Event.ResultAmount, opt.CostGold);
        }

        /// <summary>结算过程中累积的结果（结果文案 / 快照都读这一份）。</summary>
        private sealed class EventApplyResult
        {
            public string CardId = "";
            public string EnchantId = "";
            public string RelicId = "";
            public string TechId = "";
            public string CurseId = "";
            public int HpChanged;
            public int GoldDelta;
            public int MaxHpDelta;
            public int Heal;
            public int CostHp;
            public int CostGold;
            public int Removed;
        }

        /// <summary>
        /// ops 干跑：按顺序模拟血量 / 上限 / 金币 / 牌组张数，任何一步越界就返回拒绝码。
        /// 血量代价一律按区间上限校验（实际掷点 ≤ 上限 → 应用时绝不会把玩家打到 0）。
        /// </summary>
        private string ValidateEventOps(EventOptionDef opt, List<int> picks)
        {
            if (opt.Ops.Count == 0) return "";
            int hp = Hp;
            int maxHp = MaxHp;
            int gold = Gold;
            int deckCount = Deck.Count;
            int pickCursor = 0;
            for (int i = 0; i < opt.Ops.Count; i++)
            {
                EventOpDef op = opt.Ops[i];
                switch (op.Op)
                {
                    case EventOps.TransformCard:
                        for (int k = 0; k < Math.Max(op.Value, 1); k++)
                        {
                            if (pickCursor >= picks.Count) return "need_card";
                            pickCursor += 1;
                        }
                        break;
                    case EventOps.RemoveCard:
                    {
                        int n = Math.Max(op.Value, 1);
                        if (deckCount - n <= 0) return "last_card";
                        deckCount -= n;
                        for (int k = 0; k < n; k++)
                        {
                            if (pickCursor >= picks.Count) return "need_card";
                            pickCursor += 1;
                        }
                        break;
                    }
                    case EventOps.EnchantCard:
                    {
                        if (op.Mode == EnchantmentService.ModeRandomMatching)
                        {
                            if (!HasEnchantTarget(op)) return "no_eligible_card";
                            break;
                        }
                        if (pickCursor >= picks.Count) return "need_card";
                        int idx = picks[pickCursor];
                        pickCursor += 1;
                        if (!CanEnchantAt(idx, op.EnchantId, out string reason)) return reason;
                        break;
                    }
                    case EventOps.ModifyMaxHp:
                        maxHp = Math.Max(1, maxHp + op.Value);
                        hp = Math.Min(hp, maxHp);
                        if (hp < 1) hp = 1;
                        break;
                    case EventOps.AddCurse:
                    {
                        CardDef curse = CardDefFor(op.CardId);
                        if (curse == null || !curse.Curse) return "curse_invalid";
                        deckCount += 1;
                        break;
                    }
                    case EventOps.GrantTech:
                        if (!string.IsNullOrEmpty(op.TechId))
                        {
                            if (EligibleTech(op.TechId) == null) return "tech_unavailable";
                        }
                        else if (EligibleTechs().Count == 0) return "tech_unavailable";
                        break;
                    case EventOps.AddRelic:
                        if (!string.IsNullOrEmpty(op.RelicId))
                        {
                            if (RelicDefs.Get(op.RelicId) == null) return "relic_unknown";
                            if (HasRelic(op.RelicId)) return "relic_owned";
                        }
                        else if (!HasRelicCandidate(op.RarityMin)) return "no_eligible_relic";
                        break;
                    case EventOps.LoseHp:
                    {
                        int amount = Math.Max(op.MaxValue, Math.Max(op.MinValue, 0));
                        if (hp - amount < 1) return "not_enough_hp";
                        hp -= amount;
                        break;
                    }
                    case EventOps.HealHp:
                        break;
                    case EventOps.GainGold:
                        gold += Math.Max(op.Value, 0);
                        break;
                    case EventOps.LoseGold:
                        if (gold < op.Value) return "no_gold";
                        gold -= op.Value;
                        break;
                    case EventOps.LoseGoldAll:
                        gold = Math.Max(gold - Math.Max(op.Value, 0), 0);
                        break;
                    case EventOps.AddCard:
                    {
                        CardDef addDef = CardDefFor(op.CardId);
                        if (addDef == null) return "card_unknown";
                        // BATON_08：普通建造牌重新进入牌组循环，事件加牌不再拦截。
                        deckCount += 1;
                        break;
                    }
                    case EventOps.StartBattle:
                        break;
                }
            }
            return "";
        }

        /// <summary>ops 真正落地（已通过 <see cref="ValidateEventOps"/>）。</summary>
        private void ApplyEventOps(EventOptionDef opt, List<int> picks, EventApplyResult outcome)
        {
            if (opt.Ops.Count == 0) return;
            int pickCursor = 0;
            for (int i = 0; i < opt.Ops.Count; i++)
            {
                EventOpDef op = opt.Ops[i];
                switch (op.Op)
                {
                    case EventOps.TransformCard:
                        for (int k = 0; k < Math.Max(op.Value, 1); k++)
                        {
                            if (pickCursor >= picks.Count) break;
                            TransformAt(picks[pickCursor], op.CardTypeFilter, outcome);
                            pickCursor += 1;
                        }
                        break;
                    case EventOps.RemoveCard:
                    {
                        int n = Math.Max(op.Value, 1);
                        var remove = new List<int>();
                        for (int k = 0; k < n && pickCursor < picks.Count; k++)
                        {
                            remove.Add(picks[pickCursor]);
                            pickCursor += 1;
                        }
                        remove.Sort();
                        for (int k = remove.Count - 1; k >= 0; k--)
                        {
                            if (remove[k] < 0 || remove[k] >= Deck.Count) continue;
                            outcome.CardId = Deck[remove[k]].CardId;
                            Deck.RemoveAt(remove[k]);
                            RemovedCards += 1;
                            outcome.Removed += 1;
                        }
                        break;
                    }
                    case EventOps.EnchantCard:
                    {
                        int idx;
                        if (op.Mode == EnchantmentService.ModeRandomMatching)
                        {
                            idx = PickRandomEnchantIndex(op);
                        }
                        else
                        {
                            if (pickCursor >= picks.Count) break;
                            idx = picks[pickCursor];
                            pickCursor += 1;
                        }
                        if (idx >= 0) AttachEnchantAt(idx, op.EnchantId, outcome);
                        break;
                    }
                    case EventOps.ModifyMaxHp:
                    {
                        MaxHp = Math.Max(1, MaxHp + op.Value);
                        Hp = Math.Clamp(Hp, 1, MaxHp);
                        outcome.MaxHpDelta += op.Value;
                        break;
                    }
                    case EventOps.AddCurse:
                        Deck.Add(new RunCard { CardId = op.CardId, Upgraded = false });
                        outcome.CurseId = op.CardId;
                        outcome.CardId = outcome.CardId == "" ? op.CardId : outcome.CardId;
                        break;
                    case EventOps.GrantTech:
                    {
                        string granted = GrantTechInternal(op.TechId);
                        if (!string.IsNullOrEmpty(granted)) outcome.TechId = granted;
                        break;
                    }
                    case EventOps.AddRelic:
                    {
                        string relicId = op.RelicId;
                        if (string.IsNullOrEmpty(relicId))
                        {
                            var pool = RelicCandidates(op.RarityMin);
                            if (pool.Count > 0) relicId = pool[_rng.RangeInt(0, pool.Count - 1)].Id;
                        }
                        if (!string.IsNullOrEmpty(relicId)) GrantRelicInternal(relicId, outcome);
                        break;
                    }
                    case EventOps.LoseHp:
                    {
                        int amount = RollRange(op.MinValue, op.MaxValue);
                        Hp = Math.Max(Hp - amount, 1);
                        outcome.HpChanged -= amount;
                        outcome.CostHp += amount;
                        break;
                    }
                    case EventOps.HealHp:
                    {
                        int amount = RollRange(op.MinValue, op.MaxValue);
                        int healed = Math.Min(amount, Math.Max(MaxHp - Hp, 0));
                        Hp += healed;
                        outcome.HpChanged += healed;
                        outcome.Heal += healed;
                        break;
                    }
                    case EventOps.GainGold:
                        Gold += Math.Max(op.Value, 0);
                        GoldEarned += Math.Max(op.Value, 0);
                        outcome.GoldDelta += Math.Max(op.Value, 0);
                        break;
                    case EventOps.LoseGold:
                        Gold = Math.Max(Gold - op.Value, 0);
                        outcome.GoldDelta -= op.Value;
                        outcome.CostGold += op.Value;
                        break;
                    case EventOps.LoseGoldAll:
                    {
                        int paid = Math.Min(Gold, Math.Max(op.Value, 0));
                        Gold -= paid;
                        outcome.GoldDelta -= paid;
                        outcome.CostGold += paid;
                        break;
                    }
                    case EventOps.AddCard:
                    {
                        CardDef card = CardDefFor(op.CardId);
                        if (card == null) break;
                        Deck.Add(new RunCard { CardId = card.Id, Upgraded = false });
                        outcome.CardId = card.Id;
                        break;
                    }
                    case EventOps.StartBattle:
                        RollQueuedBattle(op);
                        break;
                }
            }
        }

        private int RollRange(int min, int max)
        {
            int lo = Math.Max(min, 0);
            int hi = Math.Max(max, lo);
            return hi > lo ? _rng.RangeInt(lo, hi) : lo;
        }

        private static int RarityRank(string rarity)
        {
            switch (rarity)
            {
                case CardRarities.Rare: return 2;
                case CardRarities.Uncommon: return 1;
                default: return 0;
            }
        }

        /// <summary>指定牌变成"同稀有度或更高"的随机牌（新牌不继承锻造与附魔）。</summary>
        private void TransformAt(int index, string cardTypeFilter, EventApplyResult outcome)
        {
            if (index < 0 || index >= Deck.Count) return;
            RunCard old = Deck[index];
            CardDef oldDef = CardDefFor(old.CardId);
            int oldRank = oldDef != null ? RarityRank(oldDef.RarityOf(false)) : 0;
            var pool = new List<CardDef>();
            foreach (CardDef card in RewardPool())
            {
                if (!string.IsNullOrEmpty(cardTypeFilter) &&
                    !string.Equals(card.CardType, cardTypeFilter, StringComparison.Ordinal)) continue;
                if (RarityRank(card.RarityOf(false)) < oldRank) continue;
                pool.Add(card);
            }
            if (pool.Count == 0) return;
            CardDef pick = pool[_rng.RangeInt(0, pool.Count - 1)];
            Deck[index] = new RunCard { CardId = pick.Id, Upgraded = false };
            outcome.CardId = pick.Id;
        }

        /// <summary>这张牌能不能刻这条附魔（事件挑牌器 / 遗物随机匹配共用）。</summary>
        public bool CanEnchantAt(int index, string enchantId, out string reason)
        {
            reason = "";
            if (index < 0 || index >= Deck.Count) { reason = "deck_index"; return false; }
            RunCard card = Deck[index];
            return EnchantmentService.CanEnchant(Enchantments, enchantId, CardDefFor(card.CardId),
                !string.IsNullOrEmpty(card.EnchantmentId), out reason);
        }

        /// <summary>在牌组里随机挑一张能刻这条附魔的牌（`mode=random_matching`）。</summary>
        private int PickRandomEnchantIndex(EventOpDef op)
        {
            var pool = new List<int>();
            for (int i = 0; i < Deck.Count; i++)
            {
                if (!CanEnchantAt(i, op.EnchantId, out _)) continue;
                if (!string.IsNullOrEmpty(op.CardTypeFilter))
                {
                    CardDef def = CardDefFor(Deck[i].CardId);
                    if (def == null || !string.Equals(def.CardType, op.CardTypeFilter, StringComparison.Ordinal))
                        continue;
                }
                pool.Add(i);
            }
            if (pool.Count == 0) return -1;
            return pool[_rng.RangeInt(0, pool.Count - 1)];
        }

        /// <summary>是否存在可被这张附魔命中的牌（干跑用，**不掷随机**）。</summary>
        private bool HasEnchantTarget(EventOpDef op)
        {
            for (int i = 0; i < Deck.Count; i++)
            {
                if (!CanEnchantAt(i, op.EnchantId, out _)) continue;
                if (!string.IsNullOrEmpty(op.CardTypeFilter))
                {
                    CardDef def = CardDefFor(Deck[i].CardId);
                    if (def == null || !string.Equals(def.CardType, op.CardTypeFilter, StringComparison.Ordinal))
                        continue;
                }
                return true;
            }
            return false;
        }

        /// <summary>把附魔刻到指定牌上（唯一写入口；调用前已校验资格）。</summary>
        private void AttachEnchantAt(int index, string enchantId, EventApplyResult outcome)
        {
            if (!CanEnchantAt(index, enchantId, out _)) return;
            Deck[index].EnchantmentId = enchantId;
            outcome.EnchantId = enchantId;
        }

        /// <summary>解锁一条科技（指定或随机当前可研究）；返回真正解锁的 id。</summary>
        private string GrantTechInternal(string techId)
        {
            TechDef def;
            if (!string.IsNullOrEmpty(techId))
            {
                def = EligibleTech(techId);
                // 指定科技已研究 / 前置不满足 → 什么都不做；**绝不**回落到随机（那是另一种承诺）。
                if (def == null) return "";
            }
            else
            {
                List<TechDef> pool = EligibleTechs();
                if (pool.Count == 0) return "";
                def = pool[_rng.RangeInt(0, pool.Count - 1)];
            }
            if (def == null || ResearchedTechs.Contains(def.Id)) return "";
            ResearchedTechs.Add(def.Id);
            return def.Id;
        }

        /// <summary>
        /// 拾取遗物（唯一入口）：先入袋，再按 data 的 `pickup_ops` 走**事件同一套**原子效果。
        /// 同名遗物不重复拾取；未知 id 直接拒绝。
        /// </summary>
        public RunActionResult GrantRelic(string relicId)
        {
            var outcome = new EventApplyResult();
            string reason = GrantRelicInternal(relicId, outcome);
            if (!string.IsNullOrEmpty(reason)) return RunActionResult.Fail(reason);
            return RunActionResult.Success(relicId, 0, 0);
        }

        private string GrantRelicInternal(string relicId, EventApplyResult outcome)
        {
            RelicDef def = RelicDefs.Get(relicId);
            if (def == null) return "relic_unknown";
            if (HasRelic(relicId)) return "relic_owned";
            Relics.Add(relicId);
            outcome.RelicId = relicId;
            if (def.PickupOps.Count == 0) return "";
            var synthetic = new EventOptionDef();
            synthetic.Ops.AddRange(def.PickupOps);
            ApplyEventOps(synthetic, new List<int>(), outcome);
            return "";
        }

        /// <summary>未拥有的遗物里、稀有度 ≥ rarityMin 的那一批（空 = 不限）。</summary>
        private List<RelicDef> RelicCandidates(string rarityMin)
        {
            int floor = string.IsNullOrEmpty(rarityMin) ? 0 : RarityRank(rarityMin);
            var pool = new List<RelicDef>();
            foreach (RelicDef def in RelicDefs.All)
            {
                if (HasRelic(def.Id)) continue;
                if (RarityRank(def.Rarity) < floor) continue;
                pool.Add(def);
            }
            return pool;
        }

        private bool HasRelicCandidate(string rarityMin)
        {
            return RelicCandidates(rarityMin).Count > 0;
        }

        /// <summary>事件掷出额外战斗：写进 <see cref="QueuedBattle"/>，事件界面据此立刻开打。</summary>
        private void RollQueuedBattle(EventOpDef op)
        {
            int chance = Math.Clamp(op.Chance, 0, 100);
            if (chance <= 0) return;
            if (_rng.RangeInt(1, 100) > chance) return;
            string levelId;
            if (op.Elite && Config.Map.Generator.EliteLevels.Count > 0)
            {
                var elites = Config.Map.Generator.EliteLevels;
                levelId = elites[_rng.RangeInt(0, elites.Count - 1)];
            }
            else if (op.Elite && !string.IsNullOrEmpty(Config.Map.Generator.EliteLevel))
            {
                levelId = Config.Map.Generator.EliteLevel;
            }
            else
            {
                var pool = Config.Map.NormalPool;
                levelId = pool.Count > 0 ? pool[_rng.RangeInt(0, pool.Count - 1)] : "";
            }
            if (string.IsNullOrEmpty(levelId)) return;
            QueuedBattle = new RunQueuedBattle
            {
                NodeId = Event != null ? Event.NodeId : -1,
                LevelId = levelId,
                Elite = op.Elite,
                GoldReward = Math.Max(op.GoldReward, 0),
                RareCard = op.RareCard,
                SourceEventId = Event != null ? Event.EventId : "",
            };
            if (Event != null) Event.PendingBattle = true;
        }

        /// <summary>清空事件额外战斗（胜负已结算 / 玩家重开）。</summary>
        public void ClearQueuedBattle()
        {
            QueuedBattle = null;
            if (Event != null) Event.PendingBattle = false;
        }

        /// <summary>
        /// **自检导航专用**：把当前事件按"无事发生"记账并标记已结算，**不应用任何 ops**。
        /// 只给 <see cref="RunNavigator"/> 路过中间事件用 —— 避免导航顺手塞诅咒 / 排战斗，
        /// 也不让"三选一全是 ops"的事件把路径卡死。真正的选项结算仍只走 ChooseEventOption。
        /// </summary>
        public void SkipEventForNavigation()
        {
            if (Event == null) return;
            Event.Resolved = true;
            Event.ChosenOption = -1;
            Event.ResultKey = "run.event.skipped";
        }

        /// <summary>
        /// **自检钩子**：直接执行一条事件原子效果（不经事件节点）。
        /// 只给 `--check` 的边界用例用（生命上限下限 / 科技前置），真玩法只能走
        /// <see cref="ChooseEventOption(int, IReadOnlyList{int})"/>。
        /// </summary>
        public RunActionResult ApplyEventOpForCheck(EventOpDef op)
        {
            if (op == null) return RunActionResult.Fail("op_missing");
            if (!op.IsValid(out string error)) return RunActionResult.Fail(error);
            var synthetic = new EventOptionDef();
            synthetic.Ops.Add(op);
            var outcome = new EventApplyResult();
            ApplyEventOps(synthetic, new List<int>(), outcome);
            return RunActionResult.Success(outcome.CardId, outcome.GoldDelta, 0);
        }

        private string PickEventScroll(EventOptionDef opt)
        {
            var pool = new List<string>();
            if (opt.ScrollMode == "fixed")
            {
                if (ScrollDefs.Get(opt.ScrollId) != null) pool.Add(opt.ScrollId);
            }
            else if (opt.ScrollMode == "pool")
            {
                foreach (string id in opt.ScrollPool)
                    if (ScrollDefs.Get(id) != null) pool.Add(id);
            }
            else
            {
                pool.AddRange(ScrollDefs.Ids());
            }
            if (pool.Count == 0) return "";
            return pool[_rng.RangeInt(0, pool.Count - 1)];
        }

        private CardDef PickEventCard(string mode)
        {
            var pool = RewardPool();
            var candidates = new List<CardDef>();
            foreach (CardDef card in pool)
            {
                if (mode == "uncommon_or_rare")
                {
                    string rarity = card.RarityOf(false);
                    if (rarity == CardRarities.Uncommon || rarity == CardRarities.Rare)
                        candidates.Add(card);
                }
                else if (mode == "strategy")
                {
                    if (card.CardType == "strategy") candidates.Add(card);
                }
            }
            if (candidates.Count == 0) candidates = pool;
            if (candidates.Count == 0) return null;
            return candidates[_rng.RangeInt(0, candidates.Count - 1)];
        }

        public void LeaveEvent()
        {
            if (Event == null) return;
            if (!Event.Resolved) return;
            CompleteActiveNode();
            Event = null;
        }

        // =================================================================
        // 营火
        // =================================================================
        public int CampfireHealAmount =>
            (int)Math.Round(MaxHp * Config.RestRatio, MidpointRounding.AwayFromZero);

        /// <summary>
        /// 营火主行动是否已用掉（BATON_06B：休整 / 免费科研 二选一，互斥一次）。
        /// 工程整备不计入、不消耗行动，休整/科研前后都可使用。
        /// </summary>
        public bool CampfireActed => Campfire != null && (Campfire.Rested || Campfire.Researched);

        public RunActionResult RestAtCampfire()
        {
            if (Campfire == null) return RunActionResult.Fail("no_campfire");
            if (CampfireActed) return RunActionResult.Fail("campfire_done");
            int healed = Math.Min(CampfireHealAmount, Math.Max(MaxHp - Hp, 0));
            Hp += healed;
            Campfire.Rested = true;
            Campfire.Healed = healed;
            return RunActionResult.Success("", healed);
        }

        // BATON_06B：ForgeAtCampfire 已物理移除（卡牌升级退出正式玩法）。
        // 旧 RunCampfireState.Forged / ForgedCardId 字段仅作 schema 兼容保留，永不写入。

        /// <summary>
        /// **营火主行动之二：免费科研**（BATON_06B）：研究一条当前可研究的科技。
        /// 与休整严格二选一（研究完这一段营火主行动即结束），费用来自 `run_config.campfire.research_cost`（正式 = 0）。
        /// </summary>
        public RunActionResult ResearchAtCampfire(string techId)
        {
            if (Campfire == null) return RunActionResult.Fail("no_campfire");
            if (CampfireActed) return RunActionResult.Fail("campfire_done");
            TechDef def = EligibleTech(techId);
            if (def == null) return RunActionResult.Fail("tech_unavailable");
            int price = Math.Max(Config.CampfireResearchCost, 0);
            if (Gold < price) return RunActionResult.Fail("no_gold");
            Gold -= price;
            ResearchedTechs.Add(def.Id);
            Campfire.Researched = true;
            Campfire.ResearchedTechId = def.Id;
            return RunActionResult.Success(def.Id, 0, price);
        }

        public void LeaveCampfire()
        {
            if (Campfire == null) return;
            CompleteActiveNode();
            Campfire = null;
        }

        // =================================================================
        // BATON_08：宝箱房（固定里程碑层）—— 金币 + 建筑牌三选一（可跳过）
        // =================================================================
        /// <summary>BATON_09A：宝箱建筑牌候选与 CardPool.BuildCardCandidates 共用唯一实现（哨塔建造牌 camp_active=false 已被排除）。</summary>
        private List<CardDef> BuildingCardPool()
        {
            return CardPool.BuildCardCandidates(Planning);
        }

        private RunChestState BuildChest(RunNode node)
        {
            var state = new RunChestState { NodeId = node.Id };
            int[] range = Config.ChestGold;
            int gold = range != null && range.Length == 2
                ? _rng.RangeInt(Math.Max(range[0], 0), Math.Max(range[1], range[0]))
                : 0;

            // 建筑牌三选一：每格独立从可用 build_* 随机抽取（允许重复出现）。
            List<CardDef> pool = BuildingCardPool();
            int want = Math.Max(Config.BuildingCardChoices, 0);
            for (int i = 0; i < want && pool.Count > 0; i++)
            {
                CardDef pick = pool[_rng.RangeInt(0, pool.Count - 1)];
                state.CardChoices.Add(pick.Id);
            }
            if (state.CardChoices.Count == 0) state.Resolved = true;
            state.Gold = gold;
            ClaimChestGoldInternal(state);
            return state;
        }

        /// <summary>领取宝箱金币（进入宝箱房时已自动领取；重复调用返回 0）。</summary>
        public int ClaimChestGold()
        {
            if (Chest == null || Chest.GoldClaimed) return 0;
            return ClaimChestGoldInternal(Chest);
        }

        private int ClaimChestGoldInternal(RunChestState state)
        {
            state.GoldClaimed = true;
            if (state.Gold <= 0) return 0;
            Gold += state.Gold;
            GoldEarned += state.Gold;
            return state.Gold;
        }

        /// <summary>宝箱三选一：选一张建筑牌直接加入远征牌组。</summary>
        public RunActionResult ChooseChestCard(int index)
        {
            if (Chest == null) return RunActionResult.Fail("no_chest");
            if (Chest.Resolved) return RunActionResult.Fail("chest_resolved");
            if (Chest.CardChoices.Count == 0) return RunActionResult.Fail("no_card_available");
            if (index < 0 || index >= Chest.CardChoices.Count) return RunActionResult.Fail("chest_index");
            string id = Chest.CardChoices[index];
            if (!Planning.Cards.TryGetValue(id, out CardDef def)) return RunActionResult.Fail("card_unknown");
            Deck.Add(new RunCard { CardId = def.Id, Upgraded = false });
            Chest.PickedCardId = id;
            Chest.PickedIndex = index;
            Chest.Resolved = true;
            return RunActionResult.Success(id, index);
        }

        /// <summary>跳过宝箱建筑牌选择：不损失金币、不选牌，正常离场。</summary>
        public RunActionResult SkipChestCards()
        {
            if (Chest == null) return RunActionResult.Fail("no_chest");
            if (Chest.Resolved) return RunActionResult.Fail("chest_resolved");
            ClaimChestGold();
            Chest.Skipped = true;
            Chest.Resolved = true;
            return RunActionResult.Success("", 0);
        }

        /// <summary>离开宝箱房：金币自动入账；未选牌视为跳过（绝不卡流程）。</summary>
        public void LeaveChest()
        {
            if (Chest == null) return;
            ClaimChestGold();
            if (!Chest.Resolved)
            {
                Chest.Skipped = true;
                Chest.Resolved = true;
            }
            CompleteActiveNode();
            Chest = null;
        }

        /// <summary>
        /// **自检导航专用**：路过宝箱不吃金币、不拿牌、不消耗 RNG 后续影响，只按"已通过"记账并完成节点。
        /// </summary>
        public void SkipChestForNavigation()
        {
            if (Chest == null) return;
            Chest.GoldClaimed = true;
            Chest.Skipped = true;
            Chest.Resolved = true;
            CompleteActiveNode();
            Chest = null;
        }

        private void CompleteActiveNode()
        {
            RunNode node = ActiveNode;
            if (node == null) return;
            node.Completed = true;
            LastNodeId = node.Id;
            CurrentLayer = Math.Max(CurrentLayer, node.Layer);
            LayerReached = Math.Max(LayerReached, node.Layer);
            ActiveNodeId = -1;
        }

        // =================================================================
        // 卡池 / 牌组
        // =================================================================
        public CardDef CardDefFor(string cardId)
        {
            if (string.IsNullOrEmpty(cardId)) return null;
            Planning.Cards.TryGetValue(cardId, out CardDef def);
            return def;
        }

        /// <summary>
        /// 奖励池（CAMP_REFORGE_06B）：统一走 <see cref="CardPool.RewardCandidates"/> —— 排除普通建造牌
        /// （card_type=build，已退出正式获取渠道）、状态牌、诅咒牌、不可打出牌与已在初始牌组（count≠0）的牌。
        /// 战斗/精英三选一、商店货架、事件随机卡、转化、发现、额外战斗稀有牌全部共用这一份。
        /// </summary>
        public List<CardDef> RewardPool()
        {
            return CardPool.RewardCandidates(Planning.Cards.Values);
        }

        private List<string> GenerateRewardChoices(string nodeType)
        {
            Dictionary<string, double> weights = nodeType == RunConfig.TypeElite
                ? Config.EliteRarityWeights
                : Config.NormalRarityWeights;
            var pool = RewardPool();
            var chosen = new List<CardDef>();
            int want = Math.Min(Config.RewardChoices, pool.Count);
            var ids = new List<string>();
            while (ids.Count < want)
            {
                string rarity = PickRarity(weights);
                var candidates = new List<CardDef>();
                var fallback = new List<CardDef>();
                foreach (CardDef card in pool)
                {
                    if (chosen.Contains(card)) continue;
                    fallback.Add(card);
                    if (card.RarityOf(false) == rarity) candidates.Add(card);
                }
                if (candidates.Count == 0) candidates = fallback;
                if (candidates.Count == 0) break;
                CardDef pick = candidates[_rng.RangeInt(0, candidates.Count - 1)];
                chosen.Add(pick);
                ids.Add(pick.Id);
            }
            return ids;
        }

        private string PickRarity(Dictionary<string, double> weights)
        {
            var keys = CardRarities.All;
            var values = new double[keys.Length];
            for (int i = 0; i < keys.Length; i++)
                values[i] = weights != null && weights.TryGetValue(keys[i], out double w) ? w : 0.0;
            int index = _rng.WeightedIndex(values);
            if (index < 0 || index >= keys.Length) index = 0;
            return keys[index];
        }

        private static int RoundPrice(int basePrice, double factor)
        {
            return (int)Math.Round(basePrice * factor, MidpointRounding.AwayFromZero);
        }

        /// <summary>战斗前把持久牌组拍成 `card_id + upgraded` 列表（战斗只拿副本，战后不回写）。</summary>
        public List<DeckCardSpec> BattleDeck()
        {
            var list = new List<DeckCardSpec>(Deck.Count);
            foreach (RunCard card in Deck)
            {
                var spec = new DeckCardSpec { CardId = card.CardId, Upgraded = card.Upgraded };
                EnchantmentDef ench = Enchantments.Get(card.EnchantmentId);
                if (ench != null)
                {
                    spec.EnchantmentId = ench.Id;
                    spec.EnchantEffect = ench.Effect;
                    spec.EnchantValue = ench.Value;
                    spec.EnchantMin = ench.MinValue;
                    spec.EnchantMax = ench.MaxValue;
                    spec.EnchantNameKey = ench.NameKey;
                    spec.EnchantDescKey = ench.DescKey;
                    spec.EnchantIcon = ench.Icon;
                }
                list.Add(spec);
            }
            return list;
        }

        public List<RunDeckRow> DeckRows()
        {
            var rows = new List<RunDeckRow>(Deck.Count);
            for (int i = 0; i < Deck.Count; i++)
            {
                RunCard card = Deck[i];
                CardDef def = CardDefFor(card.CardId);
                var row = new RunDeckRow
                {
                    Index = i,
                    CardId = card.CardId,
                    Upgraded = card.Upgraded,
                    // BATON_06B：卡牌升级已退出正式玩法；字段保留（legacy 快照兼容），恒为 false。
                    CanUpgrade = false,
                    EnchantmentId = card.EnchantmentId ?? "",
                };
                EnchantmentDef ench = Enchantments.Get(card.EnchantmentId);
                if (ench != null)
                {
                    row.EnchantmentNameKey = ench.NameKey;
                    row.EnchantmentDescKey = ench.DescKey;
                    row.EnchantmentIcon = ench.Icon;
                    row.EnchantmentEffect = ench.Effect;
                    row.EnchantmentValue = ench.Value;
                    row.EnchantmentMin = ench.MinValue;
                    row.EnchantmentMax = ench.MaxValue;
                }
                if (def != null)
                {
                    row.Rarity = def.RarityOf(card.Upgraded);
                    row.CardType = def.CardType;
                    row.Lifecycle = def.Lifecycle;
                    row.Ethereal = def.Ethereal;
                    row.CostCp = def.CostCpOf(card.Upgraded);
                    row.BuildingStar = def.BuildingStarOf(card.Upgraded);
                    row.NameKey = def.NameKeyOf(card.Upgraded);
                    row.DescKey = def.DescKeyOf(card.Upgraded);
                    row.DisplayName = def.DisplayName;
                    row.UnitId = def.Unit;
                    row.BuildingId = def.Building;
                    row.Effect = def.Effect;
                    row.Permanent = def.Permanent;
                    row.TargetMode = def.TargetMode;
                    row.Unplayable = def.Unplayable;
                    row.Curse = def.Curse;
                }
                rows.Add(row);
            }
            return rows;
        }

        private static int Clamp(int v, int min, int max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }
}
