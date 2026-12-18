using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 正式九格营地拓扑（CAMP_REFORGE_03）—— **格子身份 / 坐标 / 邻接的唯一真源**。
    ///
    /// 形状（上 5 下 4，错开半格）：
    ///   A1  A2  A3  A4  A5
    ///     B1  B2  B3  B4
    ///
    /// 稳定身份与默认空间顺序：A1 → A2 → A3 → A4 → A5 → B1 → B2 → B3 → B4。
    /// 内部 tile 索引沿用正式底壳编号：A1..A5 = 2..6，B1..B4 = 7..10（1 仍是主堡格）。
    ///
    /// 邻接（无向，共 15 条边）：
    ///   · 同排：A1-A2-A3-A4-A5、B1-B2-B3-B4；
    ///   · 跨行：B1↔A1,A2；B2↔A2,A3；B3↔A3,A4；B4↔A4,A5。
    ///
    /// 表现层只消费 Model 给的 arena.tiles 坐标；不许在 GDScript 复制这里的相邻公式。
    /// </summary>
    public sealed class Grid9Cell
    {
        public string Id = "";
        public int Tile;
        /// <summary>0 = A 排（上排 5 格），1 = B 排（下排 4 格）。</summary>
        public int Row;
        /// <summary>排内列号：A 0..4 / B 0..3。</summary>
        public int Col;
    }

    public static class Grid9Topology
    {
        public const string TopologyId = "grid9";
        public const int CellCount = 9;
        public const int MaxCols = 5;
        public const int RowCount = 2;
        public const int FirstTile = 2;
        public const int LastTile = 10;
        public const int KeepTile = 1;
        public const int EdgeCount = 15;
        public const int RowA = 0;
        public const int RowB = 1;

        public static readonly Grid9Cell[] Cells =
        {
            new Grid9Cell { Id = "A1", Tile = 2, Row = RowA, Col = 0 },
            new Grid9Cell { Id = "A2", Tile = 3, Row = RowA, Col = 1 },
            new Grid9Cell { Id = "A3", Tile = 4, Row = RowA, Col = 2 },
            new Grid9Cell { Id = "A4", Tile = 5, Row = RowA, Col = 3 },
            new Grid9Cell { Id = "A5", Tile = 6, Row = RowA, Col = 4 },
            new Grid9Cell { Id = "B1", Tile = 7, Row = RowB, Col = 0 },
            new Grid9Cell { Id = "B2", Tile = 8, Row = RowB, Col = 1 },
            new Grid9Cell { Id = "B3", Tile = 9, Row = RowB, Col = 2 },
            new Grid9Cell { Id = "B4", Tile = 10, Row = RowB, Col = 3 },
        };

        private static readonly Dictionary<int, Grid9Cell> CellByTile = BuildCellByTile();
        private static readonly Dictionary<string, Grid9Cell> CellById = BuildCellById();

        private static Dictionary<int, Grid9Cell> BuildCellByTile()
        {
            var d = new Dictionary<int, Grid9Cell>();
            foreach (Grid9Cell c in Cells) d[c.Tile] = c;
            return d;
        }

        private static Dictionary<string, Grid9Cell> BuildCellById()
        {
            var d = new Dictionary<string, Grid9Cell>(StringComparer.Ordinal);
            foreach (Grid9Cell c in Cells) d[c.Id] = c;
            return d;
        }

        public static bool IsLegalTile(int tile) => CellByTile.ContainsKey(tile);

        public static bool IsLegalId(string id)
        {
            return !string.IsNullOrEmpty(id) && CellById.ContainsKey(id);
        }

        public static Grid9Cell CellOfTile(int tile)
        {
            return CellByTile.TryGetValue(tile, out Grid9Cell c) ? c : null;
        }

        public static Grid9Cell CellOfId(string id)
        {
            return !string.IsNullOrEmpty(id) && CellById.TryGetValue(id, out Grid9Cell c) ? c : null;
        }

        public static string IdOf(int tile)
        {
            Grid9Cell c = CellOfTile(tile);
            return c != null ? c.Id : "";
        }

        public static int TileOf(string id)
        {
            Grid9Cell c = CellOfId(id);
            return c != null ? c.Tile : 0;
        }

        public static int RowOf(int tile)
        {
            Grid9Cell c = CellOfTile(tile);
            return c != null ? c.Row : -1;
        }

        public static int ColOf(int tile)
        {
            Grid9Cell c = CellOfTile(tile);
            return c != null ? c.Col : -1;
        }

        /// <summary>(col,row) → tile；A 行 5 列 / B 行 4 列，越界或不存在返回 0。</summary>
        public static int TileAt(int col, int row)
        {
            if (row == RowA)
                return col >= 0 && col < 5 ? FirstTile + col : 0;
            if (row == RowB)
                return col >= 0 && col < 4 ? 7 + col : 0;
            return 0;
        }

        /// <summary>默认空间顺序：0..8（A1..B4）；非法格返回 int.MaxValue。</summary>
        public static int OrderOf(int tile)
        {
            Grid9Cell c = CellOfTile(tile);
            if (c == null) return int.MaxValue;
            return c.Row == RowA ? c.Col : 5 + c.Col;
        }

        /// <summary>同排左邻（不存在返回 0）。</summary>
        public static int Left(int tile)
        {
            Grid9Cell c = CellOfTile(tile);
            if (c == null || c.Col <= 0) return 0;
            return TileAt(c.Col - 1, c.Row);
        }

        /// <summary>同排右邻（不存在返回 0）。</summary>
        public static int Right(int tile)
        {
            Grid9Cell c = CellOfTile(tile);
            if (c == null) return 0;
            int maxCol = c.Row == RowA ? 4 : 3;
            return c.Col >= maxCol ? 0 : TileAt(c.Col + 1, c.Row);
        }

        /// <summary>跨行直接邻居（B col c ↔ A col c / A col c+1），返回顺序 = 默认棋盘序。</summary>
        public static List<int> CrossNeighbors(int tile)
        {
            var list = new List<int>();
            Grid9Cell c = CellOfTile(tile);
            if (c == null) return list;
            if (c.Row == RowA)
            {
                if (c.Col > 0 && c.Col - 1 < 4) list.Add(TileAt(c.Col - 1, RowB));
                if (c.Col < 4) list.Add(TileAt(c.Col, RowB));
            }
            else
            {
                list.Add(TileAt(c.Col, RowA));
                list.Add(TileAt(c.Col + 1, RowA));
            }
            list.RemoveAll(t => t <= 0);
            list.Sort((a, b) => OrderOf(a).CompareTo(OrderOf(b)));
            return list;
        }

        /// <summary>全部直接邻居（同排左右 + 跨行），按默认棋盘序稳定返回。</summary>
        public static List<int> Neighbors(int tile)
        {
            var list = new List<int>();
            if (!IsLegalTile(tile)) return list;
            int l = Left(tile);
            int r = Right(tile);
            if (l > 0) list.Add(l);
            if (r > 0) list.Add(r);
            list.AddRange(CrossNeighbors(tile));
            list.Sort((a, b) => OrderOf(a).CompareTo(OrderOf(b)));
            return list;
        }

        /// <summary>按轴取 1 步邻居（Vertical = 跨行；Horizontal = 同排左右；All = 全部直接邻居）。</summary>
        public static List<int> NeighborsByAxis(int tile, AxisMask mask)
        {
            var list = new List<int>();
            if (!IsLegalTile(tile)) return list;
            if ((mask & AxisMask.Horizontal) != 0)
            {
                int l = Left(tile);
                int r = Right(tile);
                if (l > 0) list.Add(l);
                if (r > 0) list.Add(r);
            }
            if ((mask & AxisMask.Vertical) != 0)
                list.AddRange(CrossNeighbors(tile));
            list.Sort((a, b) => OrderOf(a).CompareTo(OrderOf(b)));
            return list;
        }

        /// <summary>真实邻接步数（BFS；非法格 / 不连通返回 -1）。</summary>
        public static int Steps(int fromTile, int toTile, AxisMask mask = AxisMask.All)
        {
            if (!IsLegalTile(fromTile) || !IsLegalTile(toTile) || mask == AxisMask.None) return -1;
            if (fromTile == toTile) return 0;
            var seen = new HashSet<int> { fromTile };
            var queue = new Queue<KeyValuePair<int, int>>();
            queue.Enqueue(new KeyValuePair<int, int>(fromTile, 0));
            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                foreach (int n in NeighborsByAxis(cur.Key, mask))
                {
                    if (n == toTile) return cur.Value + 1;
                    if (!seen.Add(n)) continue;
                    queue.Enqueue(new KeyValuePair<int, int>(n, cur.Value + 1));
                }
            }
            return -1;
        }

        /// <summary>全部无向边（每条只出现一次，a &lt; b），恰好 15 条。</summary>
        public static List<KeyValuePair<int, int>> Edges()
        {
            var edges = new List<KeyValuePair<int, int>>();
            var seen = new HashSet<long>();
            foreach (Grid9Cell c in Cells)
            {
                foreach (int n in Neighbors(c.Tile))
                {
                    int a = Math.Min(c.Tile, n);
                    int b = Math.Max(c.Tile, n);
                    long key = ((long)a << 32) ^ (uint)b;
                    if (!seen.Add(key)) continue;
                    edges.Add(new KeyValuePair<int, int>(a, b));
                }
            }
            edges.Sort((x, y) =>
            {
                int c = OrderOf(x.Key).CompareTo(OrderOf(y.Key));
                return c != 0 ? c : OrderOf(x.Value).CompareTo(OrderOf(y.Value));
            });
            return edges;
        }

        /// <summary>校验正式九格几何：9 格身份齐全、同排等距、B 排相对 A 排右移半距且居中、尺寸不缩小、间隙 ≥ 1m。</summary>
        public static void ValidateGeometry(IReadOnlyList<TacticalTile> tiles, List<string> errors)
        {
            if (errors == null) return;
            if (tiles == null || tiles.Count != CellCount)
            {
                errors.Add($"棋盘应为 {CellCount} 个正式格，现在 {tiles?.Count ?? 0}");
                if (tiles == null) return;
            }
            var byTile = new Dictionary<int, TacticalTile>();
            foreach (TacticalTile t in tiles)
            {
                if (t == null) continue;
                if (!IsLegalTile(t.Index))
                {
                    errors.Add($"棋盘出现非正式格 tile={t.Index}");
                    continue;
                }
                if (!byTile.TryAdd(t.Index, t)) errors.Add($"棋盘格子 {t.Index} 重复");
            }
            foreach (Grid9Cell c in Cells)
            {
                if (!byTile.ContainsKey(c.Tile)) errors.Add($"棋盘缺正式格 {c.Id}（tile={c.Tile}）");
            }
            if (byTile.Count != CellCount) return;

            TacticalTile[] rowA = new TacticalTile[5];
            TacticalTile[] rowB = new TacticalTile[4];
            for (int i = 0; i < 5; i++) rowA[i] = byTile[TileAt(i, RowA)];
            for (int i = 0; i < 4; i++) rowB[i] = byTile[TileAt(i, RowB)];

            // 尺寸不得缩小（正式物理尺寸 7.0m × 7.0m）。
            foreach (TacticalTile t in tiles)
            {
                if (t == null) continue;
                if (t.Width < 7.0 - 1e-6 || t.Depth < 7.0 - 1e-6)
                    errors.Add($"格子 {t.Index} 尺寸被缩小（{t.Width:0.##}×{t.Depth:0.##}，规格 >= 7×7）");
            }

            double aZ = rowA[0].Z;
            double bZ = rowB[0].Z;
            foreach (TacticalTile t in rowA)
            {
                if (Math.Abs(t.Z - aZ) > 0.01) errors.Add($"A 排格子不在同一行（tile={t.Index} z={t.Z:0.##}）");
            }
            foreach (TacticalTile t in rowB)
            {
                if (Math.Abs(t.Z - bZ) > 0.01) errors.Add($"B 排格子不在同一行（tile={t.Index} z={t.Z:0.##}）");
            }
            if (aZ >= bZ) errors.Add($"A 排应在 B 排上方（A z={aZ:0.##}，B z={bZ:0.##}）");

            double pitch = rowA[1].X - rowA[0].X;
            if (pitch < 8.3 - 1e-6) errors.Add($"A 排中心距被缩小（{pitch:0.##}m，规格 >= 8.3m）");
            for (int i = 1; i < 5; i++)
            {
                double dx = rowA[i].X - rowA[i - 1].X;
                if (Math.Abs(dx - pitch) > 0.01)
                    errors.Add($"A 排格距不均（{dx:0.##} vs {pitch:0.##}）");
            }
            for (int i = 0; i < 4; i++)
            {
                double mid = (rowA[i].X + rowA[i + 1].X) * 0.5;
                if (Math.Abs(rowB[i].X - mid) > 0.02)
                    errors.Add($"B{i + 1} 未错开半格（x={rowB[i].X:0.##}，期望 {mid:0.##}）");
                double bPitch = i > 0 ? rowB[i].X - rowB[i - 1].X : pitch;
                if (Math.Abs(bPitch - pitch) > 0.01)
                    errors.Add($"B 排格距不均（{bPitch:0.##} vs {pitch:0.##}）");
            }
            double aCenter = (rowA[0].X + rowA[4].X) * 0.5;
            double bCenter = (rowB[0].X + rowB[3].X) * 0.5;
            if (Math.Abs(aCenter - bCenter) > 0.02)
                errors.Add($"B 排未与 A 排居中对齐（A={aCenter:0.##} B={bCenter:0.##}）");
        }
    }
}
