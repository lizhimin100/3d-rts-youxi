using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>一条合并指令（纯数据；由 <see cref="MergePipeline"/> 算，由 BoardSession 落）。</summary>
    public sealed class MergeInstruction
    {
        /// <summary>board（棋盘凑齐 3 座）/ stack（手牌叠打到第 3 张）。</summary>
        public string Track = "board";
        public string DefId = "";
        /// <summary>合并后的星级（1 星合 2 星、2 星合 3 星）。</summary>
        public int NewStar = 2;
        /// <summary>保留下来的那一格（目标格永远保留）。</summary>
        public int TargetTile;
        /// <summary>被吃掉、腾空的格子（成为下一个优先填充位）。</summary>
        public readonly List<int> FreedTiles = new List<int>();
        /// <summary>是否要发一张本轮免费的高星建造牌。</summary>
        public bool GrantFreeCard = true;
    }

    /// <summary>
    /// 三合一流水线（**唯一实现**，两条轨道最后都落到这里）。
    ///
    /// 轨道 1（手牌叠打）：在场上已有同星同名建筑上再打 2 张 → 那 3 张凑齐，升一星；
    /// 轨道 2（棋盘凑齐）：棋盘上同名同星建筑总数达到 3 座（无论开局、落子还是升级）→ 升一星。
    ///
    /// 状态机口径：
    ///   · `Plan()` 是纯函数：只读棋盘，输出"该合哪三座"；
    ///   · 调用方执行后再次 `Plan()`，天然支持**连环三合一**（3×★1 → ★2，场上又凑出 3 座 ★2 → ★3）；
    ///   · 跨星级永不合并（1 星 + 2 星 不算 3 座），这是反向验错的第一条用例。
    /// </summary>
    public static class MergePipeline
    {
        public const int MaxIterations = 16;

        /// <summary>找出**下一组**该合并的建筑；没有 = null。</summary>
        public static MergeInstruction Plan(PlanningConfig cfg, IReadOnlyList<BoardBuilding> buildings)
        {
            if (cfg == null || buildings == null) return null;

            // 分组：defId@star → (tile 有序) 列表
            var groups = new Dictionary<string, List<BoardBuilding>>(StringComparer.Ordinal);
            for (int i = 0; i < buildings.Count; i++)
            {
                BoardBuilding b = buildings[i];
                if (b == null) continue;
                if (string.Equals(b.DefId, "keep", StringComparison.Ordinal)) continue;
                if (b.Star >= cfg.MaxStar) continue;          // 满星不再参与
                string key = b.DefId + "@" + b.Star;
                if (!groups.TryGetValue(key, out List<BoardBuilding> list))
                {
                    list = new List<BoardBuilding>();
                    groups[key] = list;
                }
                list.Add(b);
            }

            List<BoardBuilding> best = null;
            foreach (var kv in groups)
            {
                List<BoardBuilding> list = kv.Value;
                if (list.Count < cfg.MergeRequired) continue;
                list.Sort((a, b) => a.Tile.CompareTo(b.Tile));
                if (best == null || list[0].Tile < best[0].Tile) best = list;
            }
            if (best == null) return null;

            var ins = new MergeInstruction
            {
                Track = "board",
                DefId = best[0].DefId,
                NewStar = best[0].Star + 1,
                TargetTile = best[0].Tile,
            };
            for (int i = 1; i < cfg.MergeRequired && i < best.Count; i++)
            {
                ins.FreedTiles.Add(best[i].Tile);
            }
            return ins;
        }

        /// <summary>
        /// 轨道 1 的判定：`tile` 上的建筑能不能吃这张同名同星建造牌。
        /// 能 = 它还没满星、且本星级的叠打数还没到 `required - 1`。
        /// </summary>
        public static bool CanStack(PlanningConfig cfg, BoardBuilding target, string defId, int star)
        {
            if (cfg == null || target == null) return false;
            if (!string.Equals(target.DefId, defId, StringComparison.Ordinal)) return false;
            if (target.Star != star) return false;              // 跨星级不许叠
            if (target.Star >= cfg.MaxStar) return false;
            return target.Stack < cfg.MergeRequired - 1;
        }

        /// <summary>
        /// 叠打一张**之后**是否到点（返回 true = 该升星，调用方把 Star+1、Stack 归零并发免费牌）。
        ///
        /// 调用约定：调用前必须已经把这一张记进 `target.Stack`（所以判据是 `Stack >= required - 1`，
        /// 而不是再 +1 —— 之前的 `Stack + 1 >= required - 1` 会让**第一张**叠打就触发升星，
        /// 等于把"叠打 2 张"缩成"叠打 1 张"，与冻结口径不符）。
        /// </summary>
        public static bool StackCompletes(PlanningConfig cfg, BoardBuilding target)
        {
            if (cfg == null || target == null) return false;
            return target.Stack >= cfg.MergeRequired - 1;
        }

        /// <summary>
        /// 连环执行：反复 Plan → apply，直到没有可合并的组。
        /// `apply` 返回 false 表示这次没落成（例如目标格已被拆），直接停手避免死循环。
        /// </summary>
        public static List<MergeInstruction> Run(
            PlanningConfig cfg,
            IReadOnlyList<BoardBuilding> buildings,
            Func<MergeInstruction, bool> apply)
        {
            var done = new List<MergeInstruction>();
            for (int i = 0; i < MaxIterations; i++)
            {
                MergeInstruction ins = Plan(cfg, buildings);
                if (ins == null) break;
                if (apply == null || !apply(ins)) break;
                done.Add(ins);
            }
            return done;
        }
    }
}
