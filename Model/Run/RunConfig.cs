using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 9 层 × 4 列多岔路地图的**生成参数**（`run_config.json › map.generator`）。
    /// 结构红线（层数、列数、精英层范围、关底层）写在这里，具体走向由 seed 决定。
    /// </summary>
    public sealed class RunMapGeneratorDef
    {
        public int Layers = 9;
        public int Columns = 4;
        public int[] StartNodes = { 2, 3 };
        public int[] MidNodes = { 3, 4 };
        public int[] PrebossNodes = { 1, 2 };
        public int[] EliteLayers = { 4, 7 };
        /// <summary>BATON_06B：固定里程碑层（整层为宝箱房）；空 = 无宝箱层（旧配置兼容）。</summary>
        public readonly List<int> ChestLayers = new List<int>();

        public string NormalLevel = "auto_normal";
        public string EliteLevel = "";
        public string BossLevel = "";
        /// <summary>BATON_06PD：第一章多精英遭遇池（非空时精英节点从池中确定性抽取；EliteLevel 作旧字段兼容）。</summary>
        public readonly List<string> EliteLevels = new List<string>();
        /// <summary>BATON_06PD：第一章多 Boss 遭遇池（非空时关底节点从池中确定性抽取；BossLevel 作旧字段兼容）。</summary>
        public readonly List<string> BossLevels = new List<string>();
        public readonly List<string> StartLevels = new List<string>();
        public readonly Dictionary<string, double> TypeWeights = DefaultWeights();

        public static Dictionary<string, double> DefaultWeights()
        {
            return new Dictionary<string, double>(StringComparer.Ordinal)
            {
                { RunConfig.TypeBattle, 46.0 },
                { RunConfig.TypeElite, 16.0 },
                { RunConfig.TypeShop, 12.0 },
                { RunConfig.TypeCampfire, 12.0 },
                { RunConfig.TypeEvent, 22.0 },
            };
        }
    }

    /// <summary>路线图定义：普通战池 + 生成器参数（旧的固定 layers[] 已退役）。</summary>
    public sealed class RunMapDef
    {
        public readonly RunMapGeneratorDef Generator = new RunMapGeneratorDef();
        public readonly List<string> NormalPool = new List<string>();
    }

    /// <summary>
    /// 长局经济 / 奖励 / 商店 / 营火 / 路线拓扑的**唯一数值源**。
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
        public const string TypeEvent = "event";
        public const string TypeChest = "chest";
        public const string TypeBoss = "boss";

        public int MaxHp = 80;
        public int StartHp = 80;
        public int StartGold = 99;

        public int[] NormalGold = { 23, 30 };
        public int[] EliteGold = { 42, 52 };
        public int RewardChoices = 3;

        // BATON_14：卷轴掉落（BATON_15 起真正可用 / 可买 / 可丢）。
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
        /// <summary>BATON_06B：营火科研费用（正式数据 = 0，免费科研）。</summary>
        public int CampfireResearchCost = 0;

        // BATON_08：宝箱房奖励（金币 + 建筑牌 N 选 1；允许重复、可跳过；无蓝图库耗尽兜底）。
        public int[] ChestGold = { 18, 26 };
        public int BuildingCardChoices = 3;

        public readonly RunMapDef Map = new RunMapDef();

        public static bool IsBattleType(string type)
        {
            return type == TypeBattle || type == TypeElite || type == TypeBoss;
        }

        public static bool IsKnownType(string type)
        {
            return IsBattleType(type) || type == TypeShop || type == TypeCampfire ||
                   type == TypeEvent || type == TypeChest;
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
                cfg.CampfireResearchCost = JVal.Int(campfire, "research_cost", cfg.CampfireResearchCost);
            }
            else notes.Add("run_config 缺 campfire");

            var chest = JVal.Dict(d, "chest");
            if (chest != null)
            {
                cfg.ChestGold = JVal.IntArray(chest, "gold", 2) ?? cfg.ChestGold;
                cfg.BuildingCardChoices = JVal.Int(chest, "building_card_choices", cfg.BuildingCardChoices);
            }
            else notes.Add("run_config 缺 chest");

            var map = JVal.Dict(d, "map");
            if (map != null)
            {
                var pool = JVal.StringArray(map, "normal_pool");
                if (pool != null) cfg.Map.NormalPool.AddRange(pool);
                var gen = JVal.Dict(map, "generator");
                if (gen != null)
                {
                    RunMapGeneratorDef g = cfg.Map.Generator;
                    g.Layers = JVal.Int(gen, "layers", g.Layers);
                    g.Columns = JVal.Int(gen, "columns", g.Columns);
                    g.StartNodes = JVal.IntArray(gen, "start_nodes", 2) ?? g.StartNodes;
                    g.MidNodes = JVal.IntArray(gen, "mid_nodes", 2) ?? g.MidNodes;
                    g.PrebossNodes = JVal.IntArray(gen, "preboss_nodes", 2) ?? g.PrebossNodes;
                    g.EliteLayers = JVal.IntArray(gen, "elite_layers", 2) ?? g.EliteLayers;
                    int[] chestLayers = JVal.IntArray(gen, "chest_layers");
                    if (chestLayers != null)
                    {
                        g.ChestLayers.Clear();
                        for (int i = 0; i < chestLayers.Length; i++) g.ChestLayers.Add(chestLayers[i]);
                    }
                    g.NormalLevel = JVal.Str(gen, "normal_level", g.NormalLevel);
                    g.EliteLevel = JVal.Str(gen, "elite_level", g.EliteLevel);
                    g.BossLevel = JVal.Str(gen, "boss_level", g.BossLevel);
                    var elites = JVal.StringArray(gen, "elite_levels");
                    if (elites != null) g.EliteLevels.AddRange(elites);
                    var bosses = JVal.StringArray(gen, "boss_levels");
                    if (bosses != null) g.BossLevels.AddRange(bosses);
                    var starts = JVal.StringArray(gen, "start_levels");
                    if (starts != null) g.StartLevels.AddRange(starts);
                    var tw = JVal.Dict(gen, "weights");
                    if (tw != null)
                    {
                        foreach (string type in new[] { TypeBattle, TypeElite, TypeShop, TypeCampfire, TypeEvent })
                            g.TypeWeights[type] = JVal.Double(tw, type, g.TypeWeights[type]);
                    }
                    else notes.Add("run_config 缺 map.generator.weights");
                }
                else notes.Add("run_config 缺 map.generator");
            }
            else notes.Add("run_config 缺 map");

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
            if (CampfireResearchCost < 0) errors.Add("run_config：campfire.research_cost 不能为负");
            if (ChestGold == null || ChestGold.Length != 2 || ChestGold[0] > ChestGold[1] || ChestGold[0] < 0)
                errors.Add("run_config：chest.gold 必须是 [min,max] 且 0 ≤ min ≤ max");
            if (BuildingCardChoices < 1) errors.Add("run_config：chest.building_card_choices 必须 ≥ 1");

            RunMapGeneratorDef g = Map.Generator;
            if (g.Layers < 3) errors.Add("run_config：map.generator.layers 必须 ≥ 3");
            if (g.Columns < 2) errors.Add("run_config：map.generator.columns 必须 ≥ 2");
            ValidateRange(errors, "start_nodes", g.StartNodes, 1, g.Columns);
            ValidateRange(errors, "mid_nodes", g.MidNodes, 1, g.Columns);
            ValidateRange(errors, "preboss_nodes", g.PrebossNodes, 1, g.Columns);
            if (g.EliteLayers == null || g.EliteLayers.Length != 2 ||
                g.EliteLayers[0] < 1 || g.EliteLayers[1] > g.Layers ||
                g.EliteLayers[0] > g.EliteLayers[1])
                errors.Add("run_config：map.generator.elite_layers 必须是 [min,max] 且落在层数内");
            if (string.IsNullOrEmpty(g.EliteLevel))
                errors.Add("run_config：map.generator.elite_level 不能为空");
            var seenChestLayers = new HashSet<int>();
            foreach (int layer in g.ChestLayers)
            {
                if (layer < 2 || layer > g.Layers - 2)
                    errors.Add($"run_config：map.generator.chest_layers 的 {layer} 必须在 2..{g.Layers - 2}（不占首层 / 战前营火层 / Boss 层）");
                if (!seenChestLayers.Add(layer))
                    errors.Add($"run_config：map.generator.chest_layers 重复 {layer}");
            }
            if (string.IsNullOrEmpty(g.BossLevel))
                errors.Add("run_config：map.generator.boss_level 不能为空");
            if (g.StartLevels.Count == 0)
                errors.Add("run_config：map.generator.start_levels 不能为空");
            double total = 0.0;
            foreach (string type in new[] { TypeBattle, TypeElite, TypeShop, TypeCampfire, TypeEvent })
            {
                if (!g.TypeWeights.TryGetValue(type, out double w) || w < 0.0)
                {
                    errors.Add($"run_config：map.generator.weights.{type} 缺失或为负");
                    continue;
                }
                total += w;
            }
            if (total <= 0.0) errors.Add("run_config：map.generator.weights 合计必须 > 0");
            return errors;
        }

        private static void ValidateRange(List<string> errors, string label, int[] range, int min, int max)
        {
            if (range == null || range.Length != 2 || range[0] < min || range[1] > max || range[0] > range[1])
                errors.Add($"run_config：map.generator.{label} 必须是 [{min},{max}] 内的 [min,max]");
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

        /// <summary>关卡存在性校验（生成器引用的 level_id 必须能在 levels.json 找到）。</summary>
        public List<string> ValidateLevels(LevelSet levels)
        {
            var errors = new List<string>();
            if (levels == null) return errors;
            RunMapGeneratorDef g = Map.Generator;
            foreach (string levelId in g.StartLevels)
            {
                if (levels.Get(levelId) == null)
                    errors.Add($"run_config：start_levels 引用了不存在的关卡 {levelId}");
            }
            if (g.NormalLevel != "auto_normal" && levels.Get(g.NormalLevel) == null)
                errors.Add($"run_config：normal_level 引用了不存在的关卡 {g.NormalLevel}");
            if (levels.Get(g.EliteLevel) == null)
                errors.Add($"run_config：elite_level 引用了不存在的关卡 {g.EliteLevel}");
            if (levels.Get(g.BossLevel) == null)
                errors.Add($"run_config：boss_level 引用了不存在的关卡 {g.BossLevel}");
            foreach (string levelId in g.EliteLevels)
            {
                if (levels.Get(levelId) == null)
                    errors.Add($"run_config：elite_levels 引用了不存在的关卡 {levelId}");
            }
            foreach (string levelId in g.BossLevels)
            {
                if (levels.Get(levelId) == null)
                    errors.Add($"run_config：boss_levels 引用了不存在的关卡 {levelId}");
            }
            foreach (string levelId in Map.NormalPool)
            {
                if (levels.Get(levelId) == null)
                    errors.Add($"run_config：normal_pool 引用了不存在的关卡 {levelId}");
            }
            if (g.NormalLevel == "auto_normal" && Map.NormalPool.Count == 0)
                errors.Add("run_config：auto_normal 需要 map.normal_pool");
            return errors;
        }
    }
}
