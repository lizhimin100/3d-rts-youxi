using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>路线图上的一个节点定义（`run_config.json › map.layers[].nodes[]`）。</summary>
    public sealed class RunNodeDef
    {
        public string Type = "";
        /// <summary>battle / elite / boss 的关卡 id；`auto_normal` = 从 normal_pool 里挑本局还没打过的普通战。</summary>
        public string LevelId = "";
    }

    public sealed class RunLayerDef
    {
        public int Layer;
        public readonly List<RunNodeDef> Nodes = new List<RunNodeDef>();
    }

    public sealed class RunMapDef
    {
        public readonly List<RunLayerDef> Layers = new List<RunLayerDef>();
        public readonly List<string> NormalPool = new List<string>();
    }

    /// <summary>
    /// BATON_13 长局经济 / 奖励 / 商店 / 营火 / 路线拓扑的**唯一数值源**。
    ///
    /// 纪律：
    ///   · 全部来自 `Content/data/run_config.json`，C# 只解析、不写第二份数值；
    ///   · 卡池与牌组来自 `planning.json`（本文件不抄卡表）；
    ///   · 关卡存在性由 <see cref="ValidateLevels"/> 对着 LevelSet 核对。
    /// </summary>
    public sealed class RunConfig
    {
        public const string TypeBattle = "battle";
        public const string TypeElite = "elite";
        public const string TypeShop = "shop";
        public const string TypeCampfire = "campfire";
        public const string TypeBoss = "boss";

        public int MaxHp = 80;
        public int StartHp = 80;
        public int StartGold = 99;

        public int[] NormalGold = { 23, 30 };
        public int[] EliteGold = { 42, 52 };
        public int RewardChoices = 3;

        // BATON_14：卷轴掉落（本棒只做数据槽 + 入袋接口；效果与顶栏 3 槽留到第 15 棒）。
        public double ScrollBattleChance = 0.40;
        public double ScrollEliteChance = 0.80;
        public double ScrollMissStep = 0.10;
        public int ScrollSlots = 3;
        public readonly List<string> ScrollPool = new List<string>();

        public readonly Dictionary<string, double> NormalRarityWeights = DefaultWeights(70.0, 25.0, 5.0);
        public readonly Dictionary<string, double> EliteRarityWeights = DefaultWeights(25.0, 50.0, 25.0);
        public readonly Dictionary<string, double> ShopRarityWeights = DefaultWeights(60.0, 30.0, 10.0);

        public int ShopSlots = 6;
        public readonly Dictionary<string, int> ShopPriceBase = DefaultPrices();
        public double ShopJitterMin = 0.85;
        public double ShopJitterMax = 1.15;

        public int RemoveBase = 50;
        public int RemoveIncrement = 25;
        public int RemovePerVisit = 1;

        public double RestRatio = 0.30;

        public readonly RunMapDef Map = new RunMapDef();

        public static bool IsBattleType(string type)
        {
            return type == TypeBattle || type == TypeElite || type == TypeBoss;
        }

        public static bool IsKnownType(string type)
        {
            return IsBattleType(type) || type == TypeShop || type == TypeCampfire;
        }

        private static Dictionary<string, double> DefaultWeights(double common, double uncommon, double rare)
        {
            return new Dictionary<string, double>(StringComparer.Ordinal)
            {
                { CardRarities.Common, common },
                { CardRarities.Uncommon, uncommon },
                { CardRarities.Rare, rare },
            };
        }

        private static Dictionary<string, int> DefaultPrices()
        {
            return new Dictionary<string, int>(StringComparer.Ordinal)
            {
                { CardRarities.Common, 55 },
                { CardRarities.Uncommon, 80 },
                { CardRarities.Rare, 120 },
            };
        }

        public static RunConfig FromDict(IDictionary<string, object> d, List<string> notes)
        {
            var cfg = new RunConfig();
            if (d == null)
            {
                notes.Add("run_config 为空");
                return cfg;
            }

            var player = JVal.Dict(d, "player");
            if (player != null)
            {
                cfg.MaxHp = JVal.Int(player, "max_hp", cfg.MaxHp);
                cfg.StartHp = JVal.Int(player, "hp", cfg.StartHp);
                cfg.StartGold = JVal.Int(player, "gold", cfg.StartGold);
            }
            else notes.Add("run_config 缺 player");

            var rewards = JVal.Dict(d, "rewards");
            if (rewards != null)
            {
                var gold = JVal.Dict(rewards, "gold");
                if (gold != null)
                {
                    cfg.NormalGold = JVal.IntArray(gold, "battle", 2) ?? cfg.NormalGold;
                    cfg.EliteGold = JVal.IntArray(gold, "elite", 2) ?? cfg.EliteGold;
                }
                else notes.Add("run_config 缺 rewards.gold");
                cfg.RewardChoices = JVal.Int(rewards, "choice_count", cfg.RewardChoices);
                var weights = JVal.Dict(rewards, "rarity_weights");
                if (weights != null)
                {
                    ReadWeights(JVal.Dict(weights, "battle"), cfg.NormalRarityWeights);
                    ReadWeights(JVal.Dict(weights, "elite"), cfg.EliteRarityWeights);
                }
                else notes.Add("run_config 缺 rewards.rarity_weights");
                var scroll = JVal.Dict(rewards, "scroll");
                if (scroll != null)
                {
                    cfg.ScrollBattleChance = JVal.Double(scroll, "battle_chance", cfg.ScrollBattleChance);
                    cfg.ScrollEliteChance = JVal.Double(scroll, "elite_chance", cfg.ScrollEliteChance);
                    cfg.ScrollMissStep = JVal.Double(scroll, "miss_step", cfg.ScrollMissStep);
                    cfg.ScrollSlots = JVal.Int(scroll, "slots", cfg.ScrollSlots);
                    var pool = JVal.StringArray(scroll, "pool");
                    if (pool != null) cfg.ScrollPool.AddRange(pool);
                }
                else notes.Add("run_config 缺 rewards.scroll");
            }
            else notes.Add("run_config 缺 rewards");

            var shop = JVal.Dict(d, "shop");
            if (shop != null)
            {
                cfg.ShopSlots = JVal.Int(shop, "card_slots", cfg.ShopSlots);
                var prices = JVal.Dict(shop, "price_base");
                if (prices != null)
                {
                    foreach (string rarity in CardRarities.All)
                        cfg.ShopPriceBase[rarity] = JVal.Int(prices, rarity, cfg.ShopPriceBase[rarity]);
                }
                else notes.Add("run_config 缺 shop.price_base");
                double[] jitter = JVal.DoubleArray(shop, "price_jitter", 2);
                if (jitter != null)
                {
                    cfg.ShopJitterMin = jitter[0];
                    cfg.ShopJitterMax = jitter[1];
                }
                ReadWeights(JVal.Dict(shop, "rarity_weights"), cfg.ShopRarityWeights);
                cfg.RemoveBase = JVal.Int(shop, "remove_base", cfg.RemoveBase);
                cfg.RemoveIncrement = JVal.Int(shop, "remove_increment", cfg.RemoveIncrement);
                cfg.RemovePerVisit = JVal.Int(shop, "remove_per_visit", cfg.RemovePerVisit);
            }
            else notes.Add("run_config 缺 shop");

            var campfire = JVal.Dict(d, "campfire");
            if (campfire != null)
            {
                cfg.RestRatio = JVal.Double(campfire, "rest_ratio", cfg.RestRatio);
            }
            else notes.Add("run_config 缺 campfire");

            var map = JVal.Dict(d, "map");
            if (map != null)
            {
                var pool = JVal.StringArray(map, "normal_pool");
                if (pool != null) cfg.Map.NormalPool.AddRange(pool);
                var layers = JVal.List(map, "layers");
                if (layers != null)
                {
                    foreach (object raw in layers)
                    {
                        var row = JVal.AsDict(raw);
                        if (row == null) continue;
                        var layer = new RunLayerDef { Layer = JVal.Int(row, "layer", 0) };
                        var nodes = JVal.List(row, "nodes");
                        if (nodes != null)
                        {
                            foreach (object nodeRaw in nodes)
                            {
                                var nodeRow = JVal.AsDict(nodeRaw);
                                if (nodeRow == null) continue;
                                layer.Nodes.Add(new RunNodeDef
                                {
                                    Type = JVal.Str(nodeRow, "type"),
                                    LevelId = JVal.Str(nodeRow, "level"),
                                });
                            }
                        }
                        cfg.Map.Layers.Add(layer);
                    }
                }
                if (cfg.Map.Layers.Count == 0) notes.Add("run_config 缺 map.layers");
            }
            else notes.Add("run_config 缺 map");

            cfg.Map.Layers.Sort((a, b) => a.Layer.CompareTo(b.Layer));
            return cfg;
        }

        private static void ReadWeights(IDictionary<string, object> d, Dictionary<string, double> into)
        {
            if (d == null) return;
            foreach (string rarity in CardRarities.All)
                into[rarity] = JVal.Double(d, rarity, into[rarity]);
        }

        /// <summary>结构 / 经济校验（不含关卡存在性）。</summary>
        public List<string> Validate()
        {
            var errors = new List<string>();
            if (MaxHp <= 0) errors.Add($"run_config：max_hp={MaxHp} 必须 > 0");
            if (StartHp <= 0 || StartHp > MaxHp) errors.Add($"run_config：hp={StartHp} 必须在 1..{MaxHp}");
            if (StartGold < 0) errors.Add($"run_config：gold={StartGold} 不能为负");
            if (NormalGold == null || NormalGold.Length != 2 || NormalGold[0] > NormalGold[1] || NormalGold[0] < 0)
                errors.Add("run_config：rewards.gold.battle 必须是 [min,max] 且 0 ≤ min ≤ max");
            if (EliteGold == null || EliteGold.Length != 2 || EliteGold[0] > EliteGold[1] || EliteGold[0] < 0)
                errors.Add("run_config：rewards.gold.elite 必须是 [min,max] 且 0 ≤ min ≤ max");
            if (RewardChoices < 1) errors.Add("run_config：choice_count 必须 ≥ 1");
            if (ScrollBattleChance < 0.0 || ScrollBattleChance > 1.0)
                errors.Add($"run_config：rewards.scroll.battle_chance={ScrollBattleChance} 必须在 [0,1]");
            if (ScrollEliteChance < 0.0 || ScrollEliteChance > 1.0)
                errors.Add($"run_config：rewards.scroll.elite_chance={ScrollEliteChance} 必须在 [0,1]");
            if (ScrollMissStep < 0.0 || ScrollMissStep > 1.0)
                errors.Add($"run_config：rewards.scroll.miss_step={ScrollMissStep} 必须在 [0,1]");
            if (ScrollSlots < 0) errors.Add("run_config：rewards.scroll.slots 不能为负");
            if (ScrollPool.Count == 0) errors.Add("run_config：rewards.scroll.pool 不能为空");
            ValidateWeights(errors, "rewards.rarity_weights.battle", NormalRarityWeights);
            ValidateWeights(errors, "rewards.rarity_weights.elite", EliteRarityWeights);
            ValidateWeights(errors, "shop.rarity_weights", ShopRarityWeights);
            if (ShopSlots < 1) errors.Add("run_config：shop.card_slots 必须 ≥ 1");
            foreach (string rarity in CardRarities.All)
            {
                if (!ShopPriceBase.TryGetValue(rarity, out int price) || price <= 0)
                    errors.Add($"run_config：shop.price_base.{rarity} 必须 > 0");
            }
            if (ShopJitterMin <= 0.0 || ShopJitterMax < ShopJitterMin)
                errors.Add($"run_config：price_jitter=[{ShopJitterMin},{ShopJitterMax}] 非法");
            if (RemoveBase < 0) errors.Add("run_config：remove_base 不能为负");
            if (RemoveIncrement < 0) errors.Add("run_config：remove_increment 不能为负");
            if (RemovePerVisit < 1) errors.Add("run_config：remove_per_visit 必须 ≥ 1");
            if (RestRatio <= 0.0 || RestRatio > 1.0) errors.Add("run_config：rest_ratio 必须在 (0,1]");

            if (Map.Layers.Count == 0)
            {
                errors.Add("run_config：map.layers 为空");
                return errors;
            }
            int lastLayer = 0;
            var seenLayers = new HashSet<int>();
            foreach (RunLayerDef layer in Map.Layers)
            {
                if (layer.Layer <= lastLayer) errors.Add($"run_config：layer={layer.Layer} 不是严格递增");
                lastLayer = layer.Layer;
                if (!seenLayers.Add(layer.Layer)) errors.Add($"run_config：layer={layer.Layer} 重复");
                if (layer.Nodes.Count == 0) errors.Add($"run_config：layer={layer.Layer} 没有节点");
                foreach (RunNodeDef node in layer.Nodes)
                {
                    if (!IsKnownType(node.Type))
                    {
                        errors.Add($"run_config：layer={layer.Layer} 节点 type={node.Type} 非法");
                        continue;
                    }
                    if (IsBattleType(node.Type) && string.IsNullOrEmpty(node.LevelId))
                        errors.Add($"run_config：layer={layer.Layer} 的 {node.Type} 节点缺 level");
                    if ((node.Type == TypeShop || node.Type == TypeCampfire) && !string.IsNullOrEmpty(node.LevelId))
                        errors.Add($"run_config：layer={layer.Layer} 的 {node.Type} 节点不该带 level");
                }
            }
            bool hasAuto = false;
            foreach (RunLayerDef layer in Map.Layers)
                foreach (RunNodeDef node in layer.Nodes)
                    if (node.LevelId == "auto_normal") hasAuto = true;
            if (hasAuto && Map.NormalPool.Count == 0)
                errors.Add("run_config：auto_normal 需要 map.normal_pool");
            return errors;
        }

        private static void ValidateWeights(List<string> errors, string label, Dictionary<string, double> weights)
        {
            double total = 0.0;
            foreach (string rarity in CardRarities.All)
            {
                if (!weights.TryGetValue(rarity, out double w) || w < 0.0)
                {
                    errors.Add($"run_config：{label}.{rarity} 缺失或为负");
                    continue;
                }
                total += w;
            }
            if (total <= 0.0) errors.Add($"run_config：{label} 权重合计必须 > 0");
        }

        /// <summary>关卡存在性校验（路线引用的 level_id 必须能在 levels.json 找到）。</summary>
        public List<string> ValidateLevels(LevelSet levels)
        {
            var errors = new List<string>();
            if (levels == null) return errors;
            foreach (RunLayerDef layer in Map.Layers)
            {
                foreach (RunNodeDef node in layer.Nodes)
                {
                    if (!IsBattleType(node.Type)) continue;
                    if (node.LevelId == "auto_normal") continue;
                    if (levels.Get(node.LevelId) == null)
                        errors.Add($"run_config：layer={layer.Layer} 引用了不存在的关卡 {node.LevelId}");
                }
            }
            foreach (string levelId in Map.NormalPool)
            {
                if (levels.Get(levelId) == null)
                    errors.Add($"run_config：normal_pool 引用了不存在的关卡 {levelId}");
            }
            return errors;
        }
    }
}
