using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>长局牌组里的一张牌：只存 card_id + 是否已锻造，战斗时再还原成 CardInstance。</summary>
    public sealed class RunCard
    {
        public string CardId = "";
        public bool Upgraded;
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
        public bool Forged;
        /// <summary>第三选：**付费研究**（BATON_E）。与休整/锻造三选一。</summary>
        public bool Researched;
        public string ResearchedTechId = "";
        /// <summary>最近一次休整真正恢复的血量（封顶后可能小于 heal_amount，0 = 满血时休整）。</summary>
        public int Healed;
        public string ForgedCardId = "";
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
        public readonly Dictionary<string, int> Numbers =
            new Dictionary<string, int>(StringComparer.Ordinal);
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
            if (Finished || ActiveNodeId >= 0) return result;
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

        public RunActionResult SkipRewardCards()
        {
            if (PendingReward == null) return RunActionResult.Fail("no_reward");
            if (PendingReward.Resolved) return RunActionResult.Fail("reward_resolved");
            PendingReward.Resolved = true;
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
            if (Event == null) return RunActionResult.Fail("no_event");
            if (Event.Resolved) return RunActionResult.Fail("event_resolved");
            EventDef def = EventDefs.Get(Event.EventId);
            if (def == null || optionIndex < 0 || optionIndex >= def.Options.Count)
                return RunActionResult.Fail("event_option");
            EventOptionDef opt = def.Options[optionIndex];

            if (opt.CostHp > 0 && Hp <= opt.CostHp) return RunActionResult.Fail("not_enough_hp");
            if (opt.CostGold > 0 && Gold < opt.CostGold) return RunActionResult.Fail("no_gold");
            if (opt.RemoveCard && Deck.Count <= 1) return RunActionResult.Fail("last_card");
            if (opt.NeedsCardPick)
            {
                if (deckIndex < 0 || deckIndex >= Deck.Count) return RunActionResult.Fail("need_card");
                RunCard card = Deck[deckIndex];
                if (opt.UpgradeCard)
                {
                    if (card.Upgraded) return RunActionResult.Fail("already_upgraded");
                    CardDef cdef = CardDefFor(card.CardId);
                    if (cdef == null || !cdef.HasUpgrade) return RunActionResult.Fail("no_upgrade");
                }
            }
            string grantedScroll = "";
            if (!string.IsNullOrEmpty(opt.ScrollMode) && ScrollSlotsFull)
                return RunActionResult.Fail("scroll_slots_full");

            // ---- 以上全部校验通过，下面才真正改状态 ----
            int hpChanged = 0;
            if (opt.CostHp > 0)
            {
                Hp -= opt.CostHp;
                hpChanged -= opt.CostHp;
            }
            if (opt.CostGold > 0) Gold -= opt.CostGold;
            if (opt.GainGold > 0)
            {
                Gold += opt.GainGold;
                GoldEarned += opt.GainGold;
            }
            if (opt.MaxHpGain > 0) MaxHp += opt.MaxHpGain;
            if (opt.HealHp > 0)
            {
                int healed = Math.Min(opt.HealHp, Math.Max(MaxHp - Hp, 0));
                Hp += healed;
                hpChanged += healed;
            }

            string resultCardId = "";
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
                    resultCardId = card.Id;
                }
            }
            if (opt.UpgradeCard)
            {
                Deck[deckIndex].Upgraded = true;
                resultCardId = Deck[deckIndex].CardId;
            }
            else if (opt.RandomUpgradeCard)
            {
                int index = PickRandomUpgradableIndex();
                if (index >= 0)
                {
                    Deck[index].Upgraded = true;
                    resultCardId = Deck[index].CardId;
                }
            }
            else if (opt.RemoveCard)
            {
                resultCardId = Deck[deckIndex].CardId;
                Deck.RemoveAt(deckIndex);
                RemovedCards += 1;
            }

            Event.Resolved = true;
            Event.ChosenOption = optionIndex;
            Event.ResultKey = opt.ResultKey;
            Event.ResultCardId = resultCardId;
            Event.ResultScrollId = grantedScroll;
            Event.ResultAmount = opt.GainGold > 0 ? opt.GainGold : Math.Abs(hpChanged);
            Event.Numbers["hp"] = hpChanged;
            Event.Numbers["gold"] = opt.GainGold - opt.CostGold;
            Event.Numbers["max_hp"] = opt.MaxHpGain;
            Event.Numbers["heal"] = opt.HealHp;
            Event.Numbers["cost_hp"] = opt.CostHp;
            Event.Numbers["cost_gold"] = opt.CostGold;
            return RunActionResult.Success(resultCardId, Event.ResultAmount, opt.CostGold);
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

        private int PickRandomUpgradableIndex()
        {
            var indexes = new List<int>();
            for (int i = 0; i < Deck.Count; i++)
            {
                if (Deck[i].Upgraded) continue;
                CardDef def = CardDefFor(Deck[i].CardId);
                if (def != null && def.HasUpgrade) indexes.Add(i);
            }
            if (indexes.Count == 0) return -1;
            return indexes[_rng.RangeInt(0, indexes.Count - 1)];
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

        /// <summary>营火是否已经用掉了这一次选择（休整 / 锻造 / 付费研究 三选一）。</summary>
        public bool CampfireActed => Campfire != null && (Campfire.Rested || Campfire.Forged || Campfire.Researched);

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

        public RunActionResult ForgeAtCampfire(int deckIndex)
        {
            if (Campfire == null) return RunActionResult.Fail("no_campfire");
            if (CampfireActed) return RunActionResult.Fail("campfire_done");
            if (deckIndex < 0 || deckIndex >= Deck.Count) return RunActionResult.Fail("deck_index");
            RunCard card = Deck[deckIndex];
            if (card.Upgraded) return RunActionResult.Fail("already_upgraded");
            CardDef def = CardDefFor(card.CardId);
            if (def == null || !def.HasUpgrade) return RunActionResult.Fail("no_upgrade");
            card.Upgraded = true;
            Campfire.Forged = true;
            Campfire.ForgedCardId = card.CardId;
            return RunActionResult.Success(card.CardId);
        }

        /// <summary>
        /// **营火第三选：付费研究**（BATON_E）：花金币研究一条当前可研究的科技。
        /// 与休整 / 锻造严格三选一（研究完这一段营火就结束），且前置链必须已满足。
        /// </summary>
        public RunActionResult ResearchAtCampfire(string techId)
        {
            if (Campfire == null) return RunActionResult.Fail("no_campfire");
            if (CampfireActed) return RunActionResult.Fail("campfire_done");
            TechDef def = EligibleTech(techId);
            if (def == null) return RunActionResult.Fail("tech_unavailable");
            int price = Math.Max(def.Cost, 0);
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

        /// <summary>奖励池 = planning.json 里 count=0 且不是状态牌的卡（黏液永不被奖励）。</summary>
        public List<CardDef> RewardPool()
        {
            var pool = new List<CardDef>();
            foreach (CardDef card in Planning.Cards.Values)
            {
                if (card == null || card.StatusCard || card.Count != 0) continue;
                pool.Add(card);
            }
            pool.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            return pool;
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
                list.Add(new DeckCardSpec { CardId = card.CardId, Upgraded = card.Upgraded });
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
                    CanUpgrade = !card.Upgraded && def != null && def.HasUpgrade,
                };
                if (def != null)
                {
                    row.Rarity = def.RarityOf(card.Upgraded);
                    row.CardType = def.CardType;
                    row.Lifecycle = def.Lifecycle;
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
