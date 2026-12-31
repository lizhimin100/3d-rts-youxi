using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// BATON_15：9 层 × 4 列多岔路有向无环图生成器（纯 C#，零 Godot）。
    ///
    /// 硬红线（<see cref="MapTopologyChecks"/> 会逐条反验）：
    ///   · 同 seed 稳定；不同 seed 走向不同；
    ///   · 每层 1..columns 个节点，第 1 层全普通战、第 8 层全营火、第 9 层唯一黑铁领主；
    ///   · 精英只在配置层段出现且相邻层不连续；商店 / 营火相邻层不连续；
    ///   · 任意两条边不交叉（源序号小者，目标序号不更大）；
    ///   · 0 孤立死路：非首层必有入边，非 Boss 必有出边，且全图从任一第 1 层节点可达 Boss。
    /// </summary>
    public static class MapGenerator
    {
        private const int SeedSalt = 0x4D41505F; // "MAP_"

        public static void Build(
            RunConfig cfg,
            int seed,
            IReadOnlyList<string> eventIds,
            List<RunNode> nodes)
        {
            nodes.Clear();
            RunMapGeneratorDef gen = cfg.Map.Generator;
            int layers = Math.Max(gen.Layers, 3);
            int columns = Math.Max(gen.Columns, 2);
            var rng = new Rng(seed ^ SeedSalt);

            // -----------------------------------------------------------------
            // ① 每层节点数：L1 2~3 / L2~L7 3~4 / L8 1~2 / L9 1
            // -----------------------------------------------------------------
            var counts = new int[layers + 1];
            counts[1] = Clamp(Range(rng, gen.StartNodes, 2, 3), 1, columns);
            for (int layer = 2; layer <= layers - 1; layer++)
            {
                bool preboss = layer == layers - 1;
                counts[layer] = Clamp(Range(rng, preboss ? gen.PrebossNodes : gen.MidNodes,
                    preboss ? 1 : 3, preboss ? 2 : 4), 1, columns);
            }
            counts[layers] = 1;

            // -----------------------------------------------------------------
            // ② 每层节点类型
            //    BATON_06B：chest_layers 是固定里程碑层（整层宝箱房），不参与随机权重与保底替换。
            // -----------------------------------------------------------------
            var chestLayers = new HashSet<int>(gen.ChestLayers);
            var types = new List<List<string>>(layers + 1);
            types.Add(new List<string>()); // index 0 unused
            types.Add(Fill(RunConfig.TypeBattle, counts[1]));
            for (int layer = 2; layer <= layers - 2; layer++)
            {
                types.Add(chestLayers.Contains(layer)
                    ? Fill(RunConfig.TypeChest, counts[layer])
                    : RollLayer(rng, gen, layer, counts[layer], types[layer - 1]));
            }
            types.Add(Fill(RunConfig.TypeCampfire, counts[layers - 1]));
            types.Add(Fill(RunConfig.TypeBoss, 1));

            // 全局保底：精英 / 商店 / 营火 / 事件 / 普通战 —— 缺什么补什么。
            EnsureSpecial(rng, gen, types, RunConfig.TypeElite);
            EnsureSpecial(rng, gen, types, RunConfig.TypeShop);
            EnsureSpecial(rng, gen, types, RunConfig.TypeCampfire);
            int eventWanted = Math.Min(2, Math.Max(1, eventIds != null ? eventIds.Count : 1));
            EnsureTypeCount(rng, types, RunConfig.TypeEvent, eventWanted);
            EnsureMidBattle(rng, types);

            // -----------------------------------------------------------------
            // ③ 建节点 + 关卡 / 事件绑定
            // -----------------------------------------------------------------
            var byLayer = new List<List<RunNode>>(layers + 1);
            for (int i = 0; i <= layers; i++) byLayer.Add(new List<RunNode>());

            for (int layer = 1; layer <= layers; layer++)
            {
                List<string> row = types[layer];
                for (int index = 0; index < row.Count; index++)
                {
                    string type = row[index];
                    var node = new RunNode
                    {
                        Id = nodes.Count,
                        Layer = layer,
                        Index = index,
                        Type = type,
                    };
                    if (type == RunConfig.TypeBattle)
                        node.LevelId = layer == 1
                            ? gen.StartLevels[index % Math.Max(gen.StartLevels.Count, 1)]
                            : gen.NormalLevel;
                    else if (type == RunConfig.TypeElite)
                        node.LevelId = gen.EliteLevels.Count > 0
                            ? gen.EliteLevels[rng.RangeInt(0, gen.EliteLevels.Count - 1)]
                            : gen.EliteLevel;
                    else if (type == RunConfig.TypeBoss)
                        node.LevelId = gen.BossLevels.Count > 0
                            ? gen.BossLevels[rng.RangeInt(0, gen.BossLevels.Count - 1)]
                            : gen.BossLevel;
                    nodes.Add(node);
                    byLayer[layer].Add(node);
                }
            }

            AssignEventIds(rng, nodes, eventIds);

            // -----------------------------------------------------------------
            // ④ 连边：单调切分，保证 0 交叉 + 全目标覆盖。
            //    对第 L 层源节点 i：目标区间 = [cuts[i], cuts[i+1]]。
            //    cuts 非递减 → 任意源 a<b 的目标都满足 target_a <= target_b。
            // -----------------------------------------------------------------
            for (int layer = 1; layer < layers; layer++)
            {
                List<RunNode> from = byLayer[layer];
                List<RunNode> to = byLayer[layer + 1];
                if (from.Count == 0 || to.Count == 0) continue;
                int n = from.Count;
                int m = to.Count;
                var cuts = new int[n + 1];
                cuts[0] = 0;
                cuts[n] = m - 1;
                for (int i = 1; i < n; i++) cuts[i] = rng.RangeInt(0, m - 1);
                Array.Sort(cuts);
                for (int i = 0; i < n; i++)
                {
                    int lo = cuts[i];
                    int hi = Math.Max(cuts[i + 1], lo);
                    for (int target = lo; target <= hi; target++)
                        from[i].Next.Add(to[target].Id);
                }
            }
        }

        // =====================================================================
        // 类型抽取
        // =====================================================================
        private static List<string> Fill(string type, int count)
        {
            var row = new List<string>(count);
            for (int i = 0; i < count; i++) row.Add(type);
            return row;
        }

        private static List<string> RollLayer(Rng rng, RunMapGeneratorDef gen, int layer,
            int count, List<string> previous)
        {
            bool prevElite = previous.Contains(RunConfig.TypeElite);
            bool prevShop = previous.Contains(RunConfig.TypeShop);
            bool prevCampfire = previous.Contains(RunConfig.TypeCampfire);
            int eliteMin = Math.Min(gen.EliteLayers[0], gen.EliteLayers[1]);
            int eliteMax = Math.Max(gen.EliteLayers[0], gen.EliteLayers[1]);
            bool eliteAllowed = layer >= eliteMin && layer <= eliteMax && !prevElite;
            var row = new List<string>(count);
            for (int i = 0; i < count; i++)
            {
                var weights = new double[5];
                weights[0] = Weight(gen, RunConfig.TypeBattle);
                weights[1] = eliteAllowed ? Weight(gen, RunConfig.TypeElite) : 0.0;
                weights[2] = prevShop ? 0.0 : Weight(gen, RunConfig.TypeShop);
                // 第 8 层全是营火：第 7 层（layers-2）绝不能再随机出营火，否则连层。
                weights[3] = (prevCampfire || layer >= gen.Layers - 2)
                    ? 0.0 : Weight(gen, RunConfig.TypeCampfire);
                weights[4] = Weight(gen, RunConfig.TypeEvent);
                int pick = rng.WeightedIndex(weights);
                row.Add(pick switch
                {
                    1 => RunConfig.TypeElite,
                    2 => RunConfig.TypeShop,
                    3 => RunConfig.TypeCampfire,
                    4 => RunConfig.TypeEvent,
                    _ => RunConfig.TypeBattle,
                });
            }
            return row;
        }

        private static double Weight(RunMapGeneratorDef gen, string type)
        {
            return gen.TypeWeights.TryGetValue(type, out double w) ? Math.Max(w, 0.0) : 0.0;
        }

        // =====================================================================
        // 保底修补（只替换中间层；绝不碰 L1 / L8 / L9）
        // =====================================================================
        private static void EnsureSpecial(Rng rng, RunMapGeneratorDef gen, List<List<string>> types, string type)
        {
            int layers = types.Count - 1;
            int eliteMin = Math.Min(gen.EliteLayers[0], gen.EliteLayers[1]);
            int eliteMax = Math.Max(gen.EliteLayers[0], gen.EliteLayers[1]);
            for (int layer = 2; layer <= layers - 2; layer++)
            {
                if (types[layer].Contains(type)) return;
            }

            var candidates = new List<int>();
            for (int layer = 2; layer <= layers - 2; layer++)
            {
                if (type == RunConfig.TypeElite && (layer < eliteMin || layer > eliteMax)) continue;
                if (type == RunConfig.TypeCampfire && layer > layers - 3) continue;
                if (types[layer].Contains(RunConfig.TypeChest)) continue;
                if (NeighborHas(types, layer, type)) continue;
                candidates.Add(layer);
            }
            if (candidates.Count == 0) return;
            int chosen = candidates[rng.RangeInt(0, candidates.Count - 1)];
            ReplaceOne(rng, types[chosen], type);
        }

        private static void EnsureTypeCount(Rng rng, List<List<string>> types, string type, int wanted)
        {
            int layers = types.Count - 1;
            int have = 0;
            for (int layer = 2; layer <= layers - 2; layer++)
                foreach (string t in types[layer]) if (t == type) have += 1;
            while (have < wanted)
            {
                var candidates = new List<int>();
                for (int layer = 2; layer <= layers - 2; layer++)
                {
                    if (types[layer].Contains(RunConfig.TypeChest)) continue;
                    foreach (string t in types[layer])
                    {
                        if (t != type)
                        {
                            candidates.Add(layer);
                            break;
                        }
                    }
                }
                if (candidates.Count == 0) return;
                int chosen = candidates[rng.RangeInt(0, candidates.Count - 1)];
                if (!ReplaceOne(rng, types[chosen], type)) return;
                have += 1;
            }
        }

        private static void EnsureMidBattle(Rng rng, List<List<string>> types)
        {
            int layers = types.Count - 1;
            for (int layer = 2; layer <= layers - 2; layer++)
            {
                if (types[layer].Contains(RunConfig.TypeBattle)) return;
            }
            var candidates = new List<int>();
            for (int layer = 2; layer <= layers - 2; layer++)
                if (!types[layer].Contains(RunConfig.TypeChest)) candidates.Add(layer);
            if (candidates.Count == 0) return;
            int chosen = candidates[rng.RangeInt(0, candidates.Count - 1)];
            ReplaceOne(rng, types[chosen], RunConfig.TypeBattle);
        }

        private static bool ReplaceOne(Rng rng, List<string> row, string type)
        {
            var candidates = new List<int>();
            for (int i = 0; i < row.Count; i++)
            {
                if (row[i] == RunConfig.TypeBattle && type != RunConfig.TypeBattle) candidates.Add(i);
            }
            if (candidates.Count == 0)
            {
                for (int i = 0; i < row.Count; i++)
                    if (row[i] != type && row[i] != RunConfig.TypeChest) candidates.Add(i);
            }
            if (candidates.Count == 0) return false;
            row[candidates[rng.RangeInt(0, candidates.Count - 1)]] = type;
            return true;
        }

        private static bool NeighborHas(List<List<string>> types, int layer, string type)
        {
            if (layer - 1 >= 1 && types[layer - 1].Contains(type)) return true;
            if (layer + 1 < types.Count && types[layer + 1].Contains(type)) return true;
            return false;
        }

        // =====================================================================
        // 事件 / 关卡
        // =====================================================================
        private static void AssignEventIds(Rng rng, List<RunNode> nodes, IReadOnlyList<string> eventIds)
        {
            var eventNodes = new List<RunNode>();
            foreach (RunNode node in nodes)
                if (node.Type == RunConfig.TypeEvent) eventNodes.Add(node);
            if (eventNodes.Count == 0 || eventIds == null || eventIds.Count == 0) return;

            var shuffled = new List<string>(eventIds);
            for (int i = shuffled.Count - 1; i > 0; i--)
            {
                int j = rng.RangeInt(0, i);
                (shuffled[i], shuffled[j]) = (shuffled[j], shuffled[i]);
            }
            for (int i = 0; i < eventNodes.Count; i++)
                eventNodes[i].EventId = shuffled[i % shuffled.Count];
        }

        private static int Range(Rng rng, int[] range, int fallbackMin, int fallbackMax)
        {
            if (range == null || range.Length != 2) return rng.RangeInt(fallbackMin, fallbackMax);
            int lo = Math.Min(range[0], range[1]);
            int hi = Math.Max(range[0], range[1]);
            return rng.RangeInt(lo, hi);
        }

        private static int Clamp(int v, int min, int max)
        {
            if (v < min) return min;
            return v > max ? max : v;
        }
    }
}
