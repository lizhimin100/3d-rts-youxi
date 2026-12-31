using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace WarIsland.Model
{
    /// <summary>
    /// BATON_15 地图拓扑守门员：随机 50 个 seed，逐条反验 9 层多岔路 DAG 的硬红线。
    /// 检查调用生产代码 <see cref="MapGenerator.Build"/>，不在这里重推任何拓扑公式。
    /// </summary>
    public static class MapTopologyChecks
    {
        private const int SeedCount = 50;
        private const int BaseSeed = 13013;

        public static CheckReport Run(RunConfig cfg, IReadOnlyList<string> eventIds)
        {
            var report = new CheckReport();
            if (cfg == null)
            {
                report.Fail("MapTopology：run_config 为空");
                return report;
            }
            var cfgErrors = cfg.Validate();
            report.Expect(cfgErrors.Count == 0, "MapTopology：run_config 结构合法",
                cfgErrors.Count > 0 ? cfgErrors[0] : "");

            RunMapGeneratorDef gen = cfg.Map.Generator;
            report.Expect(gen.Layers == 9 && gen.Columns == 4,
                "MapTopology：规格 = 9 层 × 4 列", $"layers={gen.Layers} columns={gen.Columns}");
            report.Expect(gen.EliteLayers != null && gen.EliteLayers[0] == 4 && gen.EliteLayers[1] == 7,
                "MapTopology：精英只允许第 4~7 层",
                gen.EliteLayers != null ? $"[{gen.EliteLayers[0]},{gen.EliteLayers[1]}]" : "null");

            int totalCross = 0;
            int totalIsolated = 0;
            int totalLayerTypeBad = 0;
            int totalRuleBad = 0;
            int totalEventBad = 0;
            int totalEdges = 0;
            var firstSignature = "";
            var signatures = new HashSet<string>(StringComparer.Ordinal);

            for (int k = 0; k < SeedCount; k++)
            {
                int seed = BaseSeed + k;
                var nodes = new List<RunNode>();
                MapGenerator.Build(cfg, seed, eventIds, nodes);
                var errors = new List<string>();
                int crossings = CheckCrossings(nodes, errors);
                int isolated = CheckConnectivity(nodes, errors);
                int layerTypeBad = CheckLayerTypes(nodes, seed, gen, errors);
                int ruleBad = CheckTypeRules(nodes, errors);
                int eventBad = CheckEvents(nodes, eventIds, errors);
                totalCross += crossings;
                totalIsolated += isolated;
                totalLayerTypeBad += layerTypeBad;
                totalRuleBad += ruleBad;
                totalEventBad += eventBad;
                totalEdges += CountEdges(nodes);

                string signature = Signature(nodes);
                if (k == 0) firstSignature = signature;
                signatures.Add(signature);

                if (errors.Count == 0)
                {
                    report.Pass($"MapTopology：seed={seed} nodes={nodes.Count} edges={CountEdges(nodes)} " +
                                "crossings=0 isolated=0 L1=battle L8=campfire L9=boss chest=layers");
                }
                else
                {
                    report.Fail($"MapTopology：seed={seed} → {errors[0]}（共 {errors.Count} 条）");
                }
            }

            report.Expect(totalCross == 0, "MapTopology：50 个种子 0 条交叉边", $"crossings={totalCross}");
            report.Expect(totalIsolated == 0, "MapTopology：50 个种子 0 个孤立 / 死路节点", $"isolated={totalIsolated}");
            report.Expect(totalLayerTypeBad == 0,
                "MapTopology：L1 全普通战 / L8 全营火 / L9 唯一黑铁领主 / chest_layers 整层宝箱", $"bad={totalLayerTypeBad}");
            report.Expect(totalRuleBad == 0,
                "MapTopology：精英 4~7 层且不连层 / 商店与营火不连层", $"bad={totalRuleBad}");
            report.Expect(totalEventBad == 0,
                "MapTopology：每个 ? 节点都绑定了 events.json 里的事件", $"bad={totalEventBad}");

            // 同 seed 稳定：连续生成两次必须逐字节同构。
            var a = new List<RunNode>();
            var b = new List<RunNode>();
            MapGenerator.Build(cfg, BaseSeed, eventIds, a);
            MapGenerator.Build(cfg, BaseSeed, eventIds, b);
            report.Expect(Signature(a) == Signature(b) && Signature(a) == firstSignature,
                "MapTopology：同 seed 生成结果稳定（可复现）");

            // 不同 seed 走向必须不同（50 个 seed 至少产出几十种拓扑）。
            report.Expect(signatures.Count >= 40,
                "MapTopology：不同 seed 走向足够分散", $"unique={signatures.Count}/{SeedCount}");

            report.Pass($"MapTopology：50 seeds / {totalEdges} edges / 0 crossing / 0 isolated " +
                        $"/ {signatures.Count} unique topologies");
            return report;
        }

        // =====================================================================
        // 逐条拓扑断言
        // =====================================================================
        private static int CheckCrossings(List<RunNode> nodes, List<string> errors)
        {
            int bad = 0;
            var byLayer = GroupByLayer(nodes);
            for (int layer = 1; layer < byLayer.Count - 1; layer++)
            {
                List<RunNode> from = byLayer[layer];
                List<RunNode> to = byLayer[layer + 1];
                var edges = new List<(int fromIndex, int toIndex)>();
                foreach (RunNode node in from)
                {
                    foreach (int targetId in node.Next)
                    {
                        RunNode target = Find(nodes, targetId);
                        if (target == null || target.Layer != layer + 1)
                        {
                            errors.Add($"layer {layer} → 非法目标 {targetId}");
                            bad += 1;
                            continue;
                        }
                        edges.Add((node.Index, target.Index));
                    }
                }
                edges.Sort((x, y) => x.fromIndex != y.fromIndex
                    ? x.fromIndex.CompareTo(y.fromIndex)
                    : x.toIndex.CompareTo(y.toIndex));
                for (int i = 0; i < edges.Count; i++)
                {
                    for (int j = i + 1; j < edges.Count; j++)
                    {
                        if (edges[i].fromIndex < edges[j].fromIndex &&
                            edges[i].toIndex > edges[j].toIndex)
                        {
                            errors.Add($"layer {layer}→{layer + 1} 交叉：" +
                                       $"{edges[i].fromIndex}->{edges[i].toIndex} vs " +
                                       $"{edges[j].fromIndex}->{edges[j].toIndex}");
                            bad += 1;
                        }
                    }
                }
            }
            return bad;
        }

        private static int CheckConnectivity(List<RunNode> nodes, List<string> errors)
        {
            int bad = 0;
            var incoming = new Dictionary<int, int>();
            foreach (RunNode node in nodes) incoming[node.Id] = 0;
            foreach (RunNode node in nodes)
            {
                if (node.Next.Count == 0 && node.Type != RunConfig.TypeBoss)
                {
                    errors.Add($"layer={node.Layer} index={node.Index} 是死路（无出边）");
                    bad += 1;
                }
                var seen = new HashSet<int>();
                foreach (int id in node.Next)
                {
                    if (!seen.Add(id))
                    {
                        errors.Add($"node {node.Id} 重复出边 → {id}");
                        bad += 1;
                    }
                    if (incoming.ContainsKey(id)) incoming[id] += 1;
                }
            }
            foreach (RunNode node in nodes)
            {
                if (node.Layer > 1 && incoming[node.Id] == 0)
                {
                    errors.Add($"layer={node.Layer} index={node.Index} 无入边（孤立）");
                    bad += 1;
                }
            }
            // 正向可达：从全部 L1 出发必须覆盖所有节点。
            var reachable = new HashSet<int>();
            var queue = new Queue<RunNode>();
            foreach (RunNode node in nodes)
                if (node.Layer == 1) { reachable.Add(node.Id); queue.Enqueue(node); }
            while (queue.Count > 0)
            {
                RunNode node = queue.Dequeue();
                foreach (int id in node.Next)
                {
                    RunNode target = Find(nodes, id);
                    if (target != null && reachable.Add(target.Id)) queue.Enqueue(target);
                }
            }
            foreach (RunNode node in nodes)
            {
                if (!reachable.Contains(node.Id))
                {
                    errors.Add($"node {node.Id} 从第 1 层不可达");
                    bad += 1;
                }
            }
            // 反向可达：所有节点都必须能走到 Boss。
            var canReachBoss = new HashSet<int>();
            var reverse = new Dictionary<int, List<int>>();
            foreach (RunNode node in nodes) reverse[node.Id] = new List<int>();
            foreach (RunNode node in nodes)
                foreach (int id in node.Next) reverse[id].Add(node.Id);
            var bossQueue = new Queue<RunNode>();
            foreach (RunNode node in nodes)
                if (node.Type == RunConfig.TypeBoss) { canReachBoss.Add(node.Id); bossQueue.Enqueue(node); }
            while (bossQueue.Count > 0)
            {
                RunNode node = bossQueue.Dequeue();
                foreach (int prevId in reverse[node.Id])
                {
                    if (canReachBoss.Add(prevId)) bossQueue.Enqueue(Find(nodes, prevId));
                }
            }
            foreach (RunNode node in nodes)
            {
                if (!canReachBoss.Contains(node.Id))
                {
                    errors.Add($"node {node.Id} 走不到 Boss");
                    bad += 1;
                }
            }
            return bad;
        }

        private static int CheckLayerTypes(List<RunNode> nodes, int seed, RunMapGeneratorDef gen, List<string> errors)
        {
            int bad = 0;
            var byLayer = GroupByLayer(nodes);
            if (byLayer.Count != 10)
            {
                errors.Add($"seed={seed} 层数={byLayer.Count - 1}，应为 9");
                return 1;
            }
            foreach (RunNode node in byLayer[1])
                if (node.Type != RunConfig.TypeBattle) { errors.Add($"L1 出现 {node.Type}"); bad += 1; }
            foreach (RunNode node in byLayer[8])
                if (node.Type != RunConfig.TypeCampfire) { errors.Add($"L8 出现 {node.Type}"); bad += 1; }
            int boss = byLayer[9].Count(n => n.Type == RunConfig.TypeBoss);
            if (boss != 1 || byLayer[9].Count != 1)
            {
                errors.Add($"L9 boss={boss} 节点数={byLayer[9].Count}（应唯一）");
                bad += 1;
            }
            else
            {
                bool bossInPool = false;
                if (gen.BossLevels.Count > 0)
                {
                    for (int bi = 0; bi < gen.BossLevels.Count; bi++)
                        if (gen.BossLevels[bi] == byLayer[9][0].LevelId) bossInPool = true;
                }
                else bossInPool = byLayer[9][0].LevelId == gen.BossLevel;
                if (!bossInPool)
                {
                    errors.Add($"L9 关卡={byLayer[9][0].LevelId}（应为配置的 Boss 关卡池）");
                    bad += 1;
                }
            }
            // BATON_06B：固定里程碑层整层宝箱；其它层零宝箱。
            for (int layer = 1; layer < byLayer.Count; layer++)
            {
                bool shouldChest = gen.ChestLayers != null && gen.ChestLayers.Contains(layer);
                foreach (RunNode node in byLayer[layer])
                {
                    if (shouldChest && node.Type != RunConfig.TypeChest)
                    {
                        errors.Add($"L{layer} 应为宝箱层，却出现 {node.Type}");
                        bad += 1;
                    }
                    if (!shouldChest && node.Type == RunConfig.TypeChest)
                    {
                        errors.Add($"L{layer} 不在 chest_layers 却出现宝箱");
                        bad += 1;
                    }
                }
            }
            return bad;
        }

        private static int CheckTypeRules(List<RunNode> nodes, List<string> errors)
        {
            int bad = 0;
            var byLayer = GroupByLayer(nodes);
            bool prevElite = false, prevShop = false, prevCampfire = false;
            for (int layer = 1; layer < byLayer.Count; layer++)
            {
                bool elite = byLayer[layer].Exists(n => n.Type == RunConfig.TypeElite);
                bool shop = byLayer[layer].Exists(n => n.Type == RunConfig.TypeShop);
                bool campfire = byLayer[layer].Exists(n => n.Type == RunConfig.TypeCampfire);
                if (elite && (layer < 4 || layer > 7))
                {
                    errors.Add($"L{layer} 出现精英（只允许 4~7）");
                    bad += 1;
                }
                if (elite && prevElite) { errors.Add($"L{layer} 与上一层连续出精英"); bad += 1; }
                if (shop && prevShop) { errors.Add($"L{layer} 与上一层连续出商店"); bad += 1; }
                if (campfire && prevCampfire) { errors.Add($"L{layer} 与上一层连续出营火"); bad += 1; }
                prevElite = elite;
                prevShop = shop;
                prevCampfire = campfire;
            }
            // 保底：一层至少要有可打的战斗（L2~L7），避免整条路绕过所有战斗。
            bool midBattle = false;
            for (int layer = 2; layer <= 7; layer++)
                if (byLayer[layer].Exists(n => n.Type == RunConfig.TypeBattle)) midBattle = true;
            if (!midBattle) { errors.Add("L2~L7 没有任何普通战"); bad += 1; }
            return bad;
        }

        private static int CheckEvents(List<RunNode> nodes, IReadOnlyList<string> eventIds, List<string> errors)
        {
            int bad = 0;
            int needed = eventIds != null && eventIds.Count > 0 ? 1 : 0;
            int eventNodes = 0;
            foreach (RunNode node in nodes)
            {
                if (node.Type != RunConfig.TypeEvent) continue;
                eventNodes += 1;
                if (needed > 0 && string.IsNullOrEmpty(node.EventId))
                {
                    errors.Add($"event 节点 {node.Id} 没有绑定事件 id");
                    bad += 1;
                }
            }
            if (eventNodes < needed)
            {
                errors.Add("地图没有任何 ? 随机事件节点");
                bad += 1;
            }
            return bad;
        }

        // =====================================================================
        // 工具
        // =====================================================================
        private static List<List<RunNode>> GroupByLayer(List<RunNode> nodes)
        {
            int layers = 0;
            foreach (RunNode node in nodes) layers = Math.Max(layers, node.Layer);
            var result = new List<List<RunNode>>(layers + 1);
            for (int i = 0; i <= layers; i++) result.Add(new List<RunNode>());
            foreach (RunNode node in nodes) result[node.Layer].Add(node);
            return result;
        }

        private static RunNode Find(List<RunNode> nodes, int id)
        {
            foreach (RunNode node in nodes)
                if (node.Id == id) return node;
            return null;
        }

        private static int CountEdges(List<RunNode> nodes)
        {
            int n = 0;
            foreach (RunNode node in nodes) n += node.Next.Count;
            return n;
        }

        private static string Signature(List<RunNode> nodes)
        {
            var sb = new StringBuilder();
            foreach (RunNode node in nodes)
            {
                sb.Append(node.Layer).Append(':').Append(node.Index).Append(':')
                    .Append(node.Type).Append(':').Append(node.LevelId).Append(':')
                    .Append(node.EventId).Append('=');
                sb.Append(string.Join(",", node.Next));
                sb.Append(';');
            }
            return sb.ToString();
        }
    }
}
