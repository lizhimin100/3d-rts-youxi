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

    /// <summary>路线图节点（运行期）。`Next` 只连向下一层，所有相邻层两两可达。</summary>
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
        public bool Completed;
        public readonly List<int> Next = new List<int>();
    }

    /// <summary>战后未领取的战利品（金币 + 三选一卡牌）。</summary>
    public sealed class RunRewardPending
    {
        public int NodeId = -1;
        public string NodeType = "";
        public int Gold;
        public bool GoldClaimed;
        public bool Resolved;
        public bool Skipped;
        public string ChosenCardId = "";
        /// <summary>本场掉落的卷轴 id（空 = 没掉；BATON_14 数据槽，效果留第 15 棒）。</summary>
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

    public sealed class RunShopState
    {
        public int NodeId = -1;
        public readonly List<RunShopCard> Cards = new List<RunShopCard>();
        public int RemovalsUsed;
    }

    public sealed class RunCampfireState
    {
        public int NodeId = -1;
        public bool Rested;
        public bool Forged;
        /// <summary>最近一次休整真正恢复的血量（封顶后可能小于 heal_amount，0 = 满血时休整）。</summary>
        public int Healed;
        public string ForgedCardId = "";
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
    /// BATON_13 长局状态机（纯 C#，零 Godot）：
    ///   · 玩家 80/80、99 金、持久化牌组（含 `+` 升级态）、已走节点、删牌计数、可复现种子；
    ///   · 7 层微缩路线图 + 战斗 / 精英 / 商店 / 营火 / 关底 Boss；
    ///   · 战斗内塞入的临时牌与废除效果**只属于单场** —— 持久牌组只在战前被复制进战斗，战后从不回写。
    ///
    /// 铁律：这里不出现任何 UI / 引擎概念；界面只读属性、转发玩家选择。
    /// </summary>
    public sealed class RunState
    {
        public readonly RunConfig Config;
        public readonly PlanningConfig Planning;
        public readonly LevelSet Levels;
        public readonly int Seed;

        public int MaxHp { get; private set; }
        public int Hp { get; private set; }
        public int Gold { get; private set; }

        public int CurrentLayer { get; private set; }
        public int LayerReached { get; private set; }
        public int LayerCount { get; private set; }
        public int ActiveNodeId { get; private set; } = -1;

        public bool Finished { get; private set; }
        public bool Victory { get; private set; }

        public int RemovedCards { get; private set; }
        public int EnemiesDefeated { get; private set; }
        public int GoldEarned { get; private set; }

        public RunRewardPending PendingReward { get; private set; }
        public RunShopState Shop { get; private set; }
        public RunCampfireState Campfire { get; private set; }

        /// <summary>连胜未掉卷轴的场数（BATON_14：普通战每场 +10% 递增掉率）。</summary>
        public int ScrollMissStreak { get; private set; }
        /// <summary>已入袋的卷轴（上限 Config.ScrollSlots；效果留第 15 棒）。</summary>
        public readonly List<string> Scrolls = new List<string>();
        public int ScrollSlots => Config.ScrollSlots;

        public readonly List<RunCard> Deck = new List<RunCard>();
        public readonly List<RunNode> Nodes = new List<RunNode>();

        private readonly Rng _rng;

        private RunState(RunConfig config, PlanningConfig planning, LevelSet levels, int seed)
        {
            Config = config ?? throw new ArgumentNullException(nameof(config));
            Planning = planning ?? throw new ArgumentNullException(nameof(planning));
            Levels = levels ?? throw new ArgumentNullException(nameof(levels));
            Seed = seed;
            _rng = new Rng(seed);
            MaxHp = Math.Max(config.MaxHp, 1);
            Hp = Math.Min(Math.Max(config.StartHp, 1), MaxHp);
            Gold = Math.Max(config.StartGold, 0);
        }

        public static RunState Create(RunConfig config, PlanningConfig planning, LevelSet levels, int seed)
        {
            var state = new RunState(config, planning, levels, seed);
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
            var previous = new List<RunNode>();
            foreach (RunLayerDef layerDef in Config.Map.Layers)
            {
                var current = new List<RunNode>();
                for (int i = 0; i < layerDef.Nodes.Count; i++)
                {
                    RunNodeDef def = layerDef.Nodes[i];
                    var node = new RunNode
                    {
                        Id = Nodes.Count,
                        Layer = layerDef.Layer,
                        Index = i,
                        Type = def.Type,
                        LevelId = def.LevelId,
                    };
                    Nodes.Add(node);
                    current.Add(node);
                    LayerCount = Math.Max(LayerCount, node.Layer);
                }
                foreach (RunNode from in previous)
                {
                    foreach (RunNode to in current)
                        from.Next.Add(to.Id);
                }
                previous = current;
            }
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

        public bool IsBattleActive => ActiveNode != null && RunConfig.IsBattleType(ActiveNode.Type);

        /// <summary>当前可走的下一层节点（Finished / 已进节点时为 0 条）。</summary>
        public List<RunNode> AvailableNodes()
        {
            var result = new List<RunNode>();
            if (Finished || ActiveNodeId >= 0) return result;
            int nextLayer = CurrentLayer + 1;
            if (nextLayer < 1) nextLayer = 1;
            foreach (RunNode node in Nodes)
                if (node.Layer == nextLayer && !node.Completed)
                    result.Add(node);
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

            if (outcome != "win")
            {
                Hp = 0;
                Finished = true;
                Victory = false;
                return RunActionResult.Success("", 0, 0);
            }

            node.Completed = true;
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
        /// BATON_14 卷轴掉率：普通战基础 40%，每漏掉一场 +10%（封顶 100%）；
        /// 精英战固定 80%。数值全部来自 run_config，规则只写这一份。
        /// </summary>
        private string RollRewardScroll(string nodeType)
        {
            if (Config.ScrollPool.Count == 0) return "";
            // 袋子已满就不再掉（避免战利品面板出现一个永远领不了、又卡住「继续前进」的卷轴）。
            if (Scrolls.Count >= Math.Max(Config.ScrollSlots, 0)) return "";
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

        /// <summary>领取本场卷轴并入袋（槽位写死来自 run_config；满槽则留在待领取）。</summary>
        public string ClaimRewardScroll()
        {
            if (PendingReward == null || PendingReward.ScrollClaimed) return "";
            string id = PendingReward.ScrollId ?? "";
            if (string.IsNullOrEmpty(id)) return "";
            if (Scrolls.Count >= Math.Max(Config.ScrollSlots, 0)) return "";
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
            return state;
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
        // 营火
        // =================================================================
        public int CampfireHealAmount =>
            (int)Math.Round(MaxHp * Config.RestRatio, MidpointRounding.AwayFromZero);

        public RunActionResult RestAtCampfire()
        {
            if (Campfire == null) return RunActionResult.Fail("no_campfire");
            if (Campfire.Rested || Campfire.Forged) return RunActionResult.Fail("campfire_done");
            int healed = Math.Min(CampfireHealAmount, Math.Max(MaxHp - Hp, 0));
            Hp += healed;
            Campfire.Rested = true;
            Campfire.Healed = healed;
            return RunActionResult.Success("", healed);
        }

        public RunActionResult ForgeAtCampfire(int deckIndex)
        {
            if (Campfire == null) return RunActionResult.Fail("no_campfire");
            if (Campfire.Rested || Campfire.Forged) return RunActionResult.Fail("campfire_done");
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
