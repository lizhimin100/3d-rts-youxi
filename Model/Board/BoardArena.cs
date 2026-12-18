using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 棋盘上的一座建筑（tile 为当前位置；star 由三合一提，stack 记叠打进度）。
    ///
    /// CAMP_REFORGE_04：建筑行动绑定**实例**（<see cref="Id"/>），不绑定格子或建筑类型。
    ///   · 默认每轮 1 次行动，跨轮恢复、不累积；
    ///   · 移动 / 交换 / 作为同名合并的移动方消耗 1 次；
    ///   · 升星（含直接升星）保留原对象与剩余行动，不扣也不恢复；
    ///   · 行动耗尽不影响被动支援与被动策略。
    /// </summary>
    public sealed class BoardBuilding
    {
        /// <summary>每轮默认行动次数（唯一默认值；额外行动走 BoardSession.GrantBuildingActions）。</summary>
        public const int ActionsPerRoundDefault = 1;

        /// <summary>稳定实例身份（BoardSession 单调分配；移动/交换/合并都不改，0 = 未登记）。</summary>
        public int Id;
        public int Tile;
        public string DefId = "";
        public int Star = 1;
        /// <summary>本星级下已叠打进来的同名同星建造牌数（到 `required-1` 就升星）。</summary>
        public int Stack;
        /// <summary>layout（开局预设）/ build（规划期打牌）/ blueprint（蓝图）/ test（自检）。</summary>
        public string Source = "build";
        /// <summary>本轮剩余行动（0 = 已行动；被动支援仍然有效）。</summary>
        public int ActionsLeft = ActionsPerRoundDefault;
        /// <summary>本轮可恢复到的行动数（默认 1；额外行动抬高，跨轮重置回默认）。</summary>
        public int ActionsMax = ActionsPerRoundDefault;

        public BoardBuilding Clone()
        {
            return new BoardBuilding
            {
                Id = Id,
                Tile = Tile,
                DefId = DefId,
                Star = Star,
                Stack = Stack,
                Source = Source,
                ActionsLeft = ActionsLeft,
                ActionsMax = ActionsMax,
            };
        }
    }

    /// <summary>
    /// 棋盘拓扑（BoardArena）—— **只管空间，不管规则**。
    ///
    /// 口径（CAMP_REFORGE_03 正式九格）：
    ///   · 形状 = 上排 A1..A5（5 格）+ 下排 B1..B4（4 格，居中错开半格）；
    ///   · 身份 / 顺序 / 邻接 / 坐标全部来自 <see cref="Grid9Topology"/>（Model 唯一真源）；
    ///   · 坐标从底壳 tiles 读入（米），本层按正式拓扑整理成 A1→B4 的稳定顺序；
    ///   · 邻接查询：同排左右 + 跨行邻居；走真实邻接，不用一维 tile ±1 推邻；
    ///   · 不读 Godot，不写世界坐标换算，不复制邻接公式到表现层。
    /// </summary>
    public sealed class BoardArena
    {
        /// <summary>玩家可建造格（A1..B4 稳定顺序，共 9 格）。</summary>
        public readonly List<TacticalTile> Tiles = new List<TacticalTile>();
        /// <summary>逻辑列号（0..4）与行号（0 = A 排 / 1 = B 排）；仅做查询索引，不是坐标公式。</summary>
        public readonly List<int> Columns = new List<int>();
        public readonly List<int> Rows = new List<int>();
        public readonly List<string> Notes = new List<string>();

        private readonly Dictionary<int, int> _tileToCol = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _tileToRow = new Dictionary<int, int>();
        private readonly Dictionary<long, int> _cellToTile = new Dictionary<long, int>();
        private readonly Dictionary<int, TacticalTile> _tileByIndex = new Dictionary<int, TacticalTile>();
        private readonly HashSet<int> _active = new HashSet<int>();

        public int KeepTile;
        /// <summary>规则钩子：允许自由选格（遗物/策略牌将来打破列顺序）。</summary>
        public bool AllowFreePlacement;
        /// <summary>规则钩子：允许两格互换。</summary>
        public bool AllowSwap;

        public int ColumnCount => Grid9Topology.MaxCols;
        public int RowCount => Grid9Topology.RowCount;
        public int TileCount => Tiles.Count;

        public static BoardArena FromShell(
            IDictionary<string, object> shell,
            IDictionary<string, object> layout,
            List<string> notes)
        {
            var arena = new BoardArena();
            if (notes != null) arena.Notes.AddRange(notes);
            for (int i = 0; i < Grid9Topology.MaxCols; i++) arena.Columns.Add(i);
            for (int i = 0; i < Grid9Topology.RowCount; i++) arena.Rows.Add(i);
            if (shell == null)
            {
                arena.Notes.Add("棋盘缺底壳（shell）");
                return arena;
            }

            var active = new HashSet<int>();
            if (layout != null)
            {
                var raw = JVal.List(layout, "active_tiles");
                if (raw != null)
                {
                    foreach (object o in raw)
                    {
                        int t = JVal.ToInt(o, 0);
                        if (t > 0) active.Add(t);
                    }
                }
            }

            var tiles = JVal.List(shell, "tiles");
            if (tiles == null)
            {
                arena.Notes.Add("底壳没有 tiles");
                return arena;
            }

            var byIndex = new Dictionary<int, TacticalTile>();
            foreach (object o in tiles)
            {
                var td = JVal.AsDict(o);
                if (td == null) continue;
                var t = new TacticalTile
                {
                    Index = JVal.Int(td, "index", 0),
                    Side = JVal.Str(td, "side", RegionKinds.Player),
                    Role = JVal.Str(td, "role", "build"),
                    X = JVal.Double(td, "x", 0.0),
                    Z = JVal.Double(td, "z", 0.0),
                    Width = JVal.Double(td, "w", 6.0),
                    Depth = JVal.Double(td, "d", 6.0),
                    YawDeg = JVal.Double(td, "yaw", 0.0),
                    TerrainY = JVal.Double(td, "terrain_y", 0.0),
                };
                if (t.Side != RegionKinds.Player) continue;
                if (t.Role == "keep")
                {
                    if (arena.KeepTile == 0) arena.KeepTile = t.Index;
                    continue;
                }
                if (t.Role != "build") continue;
                if (!Grid9Topology.IsLegalTile(t.Index))
                {
                    arena.Notes.Add($"底壳含非正式玩家格 tile={t.Index}（九格营地只允许 {Grid9Topology.FirstTile}..{Grid9Topology.LastTile}）");
                    continue;
                }
                if (!byIndex.TryAdd(t.Index, t))
                    arena.Notes.Add($"底壳格子 {t.Index} 重复");
            }

            // 按正式拓扑稳定顺序（A1..A5 → B1..B4）装载；未激活 / 缺失都记入 Notes 由 Validate 拦住。
            foreach (Grid9Cell cell in Grid9Topology.Cells)
            {
                if (!byIndex.TryGetValue(cell.Tile, out TacticalTile t))
                {
                    arena.Notes.Add($"底壳缺少正式格 {cell.Id}（tile={cell.Tile}）");
                    continue;
                }
                if (active.Count > 0 && !active.Contains(t.Index))
                {
                    arena.Notes.Add($"正式格 {cell.Id}（tile={t.Index}）未在布局卡激活");
                    continue;
                }
                arena.Tiles.Add(t);
                arena._active.Add(t.Index);
                arena._tileByIndex[t.Index] = t;
                arena._tileToCol[t.Index] = cell.Col;
                arena._tileToRow[t.Index] = cell.Row;
                arena._cellToTile[Key(cell.Col, cell.Row)] = t.Index;
            }

            if (arena.Tiles.Count == 0) arena.Notes.Add("棋盘没有玩家可建造格（九格未配置/未激活？）");
            if (arena.KeepTile == 0) arena.Notes.Add("棋盘没有主堡格（role=keep）");
            return arena;
        }

        private static long Key(int col, int row) => ((long)col << 32) ^ (uint)row;

        public bool IsActive(int tile) => _active.Contains(tile);

        public TacticalTile Tile(int index)
        {
            return _tileByIndex.TryGetValue(index, out TacticalTile t) ? t : null;
        }

        public int ColumnOf(int tile) => _active.Contains(tile) ? Grid9Topology.ColOf(tile) : -1;
        public int RowOf(int tile) => _active.Contains(tile) ? Grid9Topology.RowOf(tile) : -1;

        /// <summary>格子在正式拓扑里的稳定排序键（A1=0 .. B4=8）。</summary>
        public int OrderOf(int tile)
        {
            if (!_active.Contains(tile)) return int.MaxValue;
            return Grid9Topology.OrderOf(tile);
        }

        /// <summary>
        /// 直接邻居（兼容旧 4 向枚举调用）：按稳定棋盘序返回第 dir 个直接邻居；
        /// 不存在或越界返回 0。九格营地每格最多 4 个直接邻居（端点 2 个 / 下排端 3 个）。
        /// </summary>
        public int Neighbor(int tile, int dir)
        {
            if (!_active.Contains(tile) || dir < 0) return 0;
            List<int> list = NeighborsOf(tile);
            return dir < list.Count ? list[dir] : 0;
        }

        /// <summary>(col,row) 处的格子序号；不存在 / 未激活返回 0。</summary>
        public int TileAt(int col, int row)
        {
            if (!_cellToTile.TryGetValue(Key(col, row), out int tile)) return 0;
            return _active.Contains(tile) ? tile : 0;
        }

        /// <summary>
        /// 唯一邻接查询（按真实邻接步数）：
        ///   · Vertical   = 跨行相邻（A↔B）；
        ///   · Horizontal = 同排左右相邻；
        ///   · All        = 全部直接相邻（跨行 + 同排）；
        /// radius > 1 时沿同一种边 BFS 走真实邻接步数（不按坐标直线猜）。
        /// 结果按默认棋盘序稳定返回，不含自身与重复格。
        /// </summary>
        public List<int> GetNeighbors(int col, int row, AxisMask mask, int radius = 1)
        {
            var list = new List<int>();
            int tile = TileAt(col, row);
            if (tile <= 0 || mask == AxisMask.None) return list;
            return NeighborsOf(tile, mask, radius);
        }

        public List<int> NeighborsOf(int tile, AxisMask mask = AxisMask.All, int radius = 1)
        {
            var result = new List<int>();
            if (!_active.Contains(tile) || mask == AxisMask.None) return result;
            int maxStep = Math.Max(radius, 1);
            var seen = new HashSet<int> { tile };
            var frontier = new List<int> { tile };
            for (int step = 1; step <= maxStep && frontier.Count > 0; step++)
            {
                var next = new List<int>();
                foreach (int cur in frontier)
                {
                    foreach (int n in Grid9Topology.NeighborsByAxis(cur, mask))
                    {
                        if (!_active.Contains(n) || !seen.Add(n)) continue;
                        result.Add(n);
                        next.Add(n);
                    }
                }
                frontier = next;
            }
            result.Sort((a, b) => OrderOf(a).CompareTo(OrderOf(b)));
            return result;
        }

        /// <summary>某个格子 (col,row) 的坐标；调试/自检用。</summary>
        public bool ColRowOf(int tile, out int col, out int row)
        {
            col = ColumnOf(tile);
            row = RowOf(tile);
            return col >= 0 && row >= 0;
        }

        /// <summary>逻辑坐标偏移；越界/不存在返回 0（仅用于兼容旧调用，不参与正式邻接）。</summary>
        public int Offset(int tile, int dCol, int dRow)
        {
            int c = ColumnOf(tile);
            int r = RowOf(tile);
            if (c < 0 || r < 0) return 0;
            return TileAt(c + dCol, r + dRow);
        }

        /// <summary>真实邻接最短步数（BFS）；非法/不连通返回 int.MaxValue。</summary>
        public int Manhattan(int a, int b)
        {
            if (!_active.Contains(a) || !_active.Contains(b)) return int.MaxValue;
            int steps = Grid9Topology.Steps(a, b);
            return steps < 0 ? int.MaxValue : steps;
        }

        /// <summary>当前第一个应该填的格子（默认空间顺序 A1→A2→…→B4，跳过已占/未激活）。0 = 满了。</summary>
        public int NextFillTile(ICollection<int> occupied)
        {
            foreach (Grid9Cell cell in Grid9Topology.Cells)
            {
                if (!_active.Contains(cell.Tile)) continue;
                if (occupied != null && occupied.Contains(cell.Tile)) continue;
                return cell.Tile;
            }
            return 0;
        }

        public List<int> EmptyTiles(ICollection<int> occupied)
        {
            var list = new List<int>();
            foreach (Grid9Cell cell in Grid9Topology.Cells)
            {
                if (!_active.Contains(cell.Tile)) continue;
                if (occupied != null && occupied.Contains(cell.Tile)) continue;
                list.Add(cell.Tile);
            }
            return list;
        }

        public List<string> Validate()
        {
            var errors = new List<string>();
            errors.AddRange(Notes);
            if (Tiles.Count == 0) return errors;

            Grid9Topology.ValidateGeometry(Tiles, errors);
            if (RowCount != Grid9Topology.RowCount || ColumnCount != Grid9Topology.MaxCols)
                errors.Add($"棋盘逻辑规模应为 {Grid9Topology.MaxCols} 列 × {Grid9Topology.RowCount} 行（A排5+B排4），现在 {ColumnCount}×{RowCount}");

            var seen = new HashSet<int>();
            foreach (TacticalTile t in Tiles)
            {
                if (!seen.Add(t.Index))
                    errors.Add($"棋盘格子 {t.Index} 重复");
                if (t.Side != RegionKinds.Player)
                    errors.Add($"棋盘格子 {t.Index} 不是玩家侧");
                if (t.Index == KeepTile)
                    errors.Add($"主堡格 {t.Index} 不该出现在可建造列表里");
            }
            return errors;
        }
    }
}
