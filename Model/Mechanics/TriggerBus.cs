using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 邻接轴（位标志）。语义**只认棋盘二维坐标**：
    ///   · Vertical   —— 同列、相邻行（上下）；
    ///   · Horizontal —— 同行、相邻列（左右）。
    /// 这是 `GetNeighbors(col, row, AxisMask)` 的唯一参数类型；
    /// 严禁用一维 tile 序号 ±1 推相邻（那会把列尾接到下一列首）。
    /// </summary>
    [Flags]
    public enum AxisMask
    {
        None = 0,
        Vertical = 1,
        Horizontal = 2,
        All = Vertical | Horizontal,
    }

    /// <summary>轴的名字（JSON 里写的就是这三个串）。</summary>
    public static class AxisNames
    {
        public const string Vertical = "vertical";
        public const string Horizontal = "horizontal";
        public const string All = "all";

        public static AxisMask Parse(string name)
        {
            switch ((name ?? "").Trim().ToLowerInvariant())
            {
                case Vertical: return AxisMask.Vertical;
                case Horizontal: return AxisMask.Horizontal;
                case All: return AxisMask.All;
                default: return AxisMask.None;
            }
        }

        public static bool IsValid(string name)
        {
            return name == Vertical || name == Horizontal || name == All;
        }
    }

    /// <summary>
    /// 一个格子在**某个触发时机**累积到的所有建筑加成（出生烙印的唯一来源）。
    ///
    /// 为什么要有它：农场增产、哨塔视野、将来的铁匠铺光环，本质都是
    /// "邻格给我记了几层账"。把它们收成一张 per-tile 的账本，
    /// 征召瞬间一次性写进单位实例，战斗里就不再算任何建筑距离。
    /// </summary>
    public sealed class CellBuff
    {
        /// <summary>层名 → 层数（food / vision / …）。HUD 与自检直接读这个。</summary>
        public readonly Dictionary<string, int> Layers = new Dictionary<string, int>(StringComparer.Ordinal);
        /// <summary>本格拥有的标签（例如兵营授予的 recruit）。</summary>
        public readonly HashSet<string> Tags = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>每张征召牌在本格额外产几名（粮食充足 ×1/层）。</summary>
        public int UnitsAdd;
        /// <summary>本格产出的远程单位额外射程（游戏数值；视野提升 ×100/层）。</summary>
        public double RangeAdd;

        public int LayersOf(string grant)
        {
            return Layers.TryGetValue(grant ?? "", out int n) ? n : 0;
        }

        public bool HasTag(string tag) => !string.IsNullOrEmpty(tag) && Tags.Contains(tag);

        public void Merge(CellBuff other)
        {
            if (other == null) return;
            UnitsAdd += other.UnitsAdd;
            RangeAdd += other.RangeAdd;
            foreach (var kv in other.Layers)
            {
                Layers.TryGetValue(kv.Key, out int n);
                Layers[kv.Key] = n + kv.Value;
            }
            foreach (string t in other.Tags) Tags.Add(t);
        }

        public string Describe()
        {
            var parts = new List<string>();
            foreach (var kv in Layers) parts.Add($"{kv.Key}×{kv.Value}");
            if (UnitsAdd != 0) parts.Add($"+{UnitsAdd}人");
            if (Math.Abs(RangeAdd) > 1e-9) parts.Add($"+{RangeAdd:0}射程");
            return parts.Count > 0 ? string.Join("/", parts) : "-";
        }
    }

    /// <summary>
    /// Trigger & Effect 总线（2026-11-27 冻结）。
    ///
    /// 唯一链路：
    ///   planning.json 的 buildings[].grants / buildings[].effects   ← 只有数据
    ///     → <see cref="Evaluate"/> 在触发时机把"层"记到格子上（<see cref="CellBuff"/>）
    ///     → 征召时 <see cref="Imprint"/> 一次写进 PlannedSquad / ArmyUnit（出生烙印）
    ///     → 战斗内核只认单位自己的数值，**不认识任何建筑、也不算距离**。
    ///
    /// 加建筑/加遗物只改 JSON，不改这里；要加新原子效果才动 <see cref="CellBuff"/> 的字段。
    /// </summary>
    public static class TriggerBus
    {
        public const string OnRecruit = "on_recruit";
        public const string OnBuild = "on_build";
        public const string PlanningEnd = "planning_end";
        public const string BattleStart = "battle_start";

        public static bool IsValidTrigger(string t)
        {
            return t == OnRecruit || t == OnBuild || t == PlanningEnd || t == BattleStart;
        }

        /// <summary>
        /// 求当前棋盘上每一格的加成。
        /// <paramref name="trigger"/> 决定哪些效果生效（征召用 on_recruit；建造后用 on_build）。
        /// </summary>
        public static Dictionary<int, CellBuff> Evaluate(
            PlanningConfig cfg,
            BoardArena arena,
            IReadOnlyList<BoardBuilding> buildings,
            string trigger)
        {
            var map = new Dictionary<int, CellBuff>();
            if (cfg == null || buildings == null) return map;

            foreach (BoardBuilding b in buildings)
            {
                if (!cfg.Buildings.TryGetValue(b.DefId, out BuildingDef def)) continue;

                CellBuff self = BuffAt(map, b.Tile);
                for (int i = 0; i < def.Grants.Count; i++) self.Tags.Add(def.Grants[i]);

                for (int i = 0; i < def.Effects.Count; i++)
                {
                    BuildingEffect e = def.Effects[i];
                    if (e.Trigger != trigger) continue;
                    double layers = e.LayersOf(b.Star);
                    if (layers <= 0.0) continue;

                    if (e.Scope == "self")
                    {
                        ApplyLayers(self, e, layers);
                        continue;
                    }
                    if (e.IncludeSelf) ApplyLayers(self, e, layers);

                    foreach (int tile in Neighbors(cfg, arena, b.Tile, e.Axis, Math.Max(e.Radius, 1)))
                    {
                        if (tile == b.Tile) continue;
                        ApplyLayers(BuffAt(map, tile), e, layers);
                    }
                }
            }
            return map;
        }

        /// <summary>
        /// 单点贡献：`fromTile` 上的建筑在 `trigger` 时给 `toTile` 记了哪些账（没有 = 空 CellBuff）。
        ///
        /// 唯一用途是规划期的「邻格光环预览」：只点亮**真的给了我加成**的那几格 ——
        /// 农场只作用上下格，悬停左右格时就不会亮（2026-12-05 BATON_4 光环大扫除）。
        /// 与 <see cref="Evaluate"/> 共用同一份数据与同一套 axis/radius 判定，不写第二份规则。
        /// </summary>
        public static CellBuff Contribution(
            PlanningConfig cfg,
            BoardArena arena,
            IReadOnlyList<BoardBuilding> buildings,
            int fromTile,
            int toTile,
            string trigger)
        {
            var buff = new CellBuff();
            if (cfg == null || arena == null || buildings == null ||
                fromTile <= 0 || toTile <= 0 || fromTile == toTile)
                return buff;

            BoardBuilding b = null;
            for (int i = 0; i < buildings.Count; i++)
            {
                if (buildings[i] != null && buildings[i].Tile == fromTile) { b = buildings[i]; break; }
            }
            if (b == null || !cfg.Buildings.TryGetValue(b.DefId, out BuildingDef def)) return buff;

            for (int i = 0; i < def.Effects.Count; i++)
            {
                BuildingEffect e = def.Effects[i];
                if (e.Trigger != trigger) continue;
                double layers = e.LayersOf(b.Star);
                if (layers <= 0.0) continue;
                if (string.Equals(e.Scope, "self", StringComparison.Ordinal)) continue;
                List<int> cells = Neighbors(cfg, arena, fromTile, e.Axis, Math.Max(e.Radius, 1));
                if (!cells.Contains(toTile)) continue;
                ApplyLayers(buff, e, layers);
            }
            return buff;
        }

        /// <summary>`GetNeighbors(col,row,AxisMask)` 的棋盘层入口（带半径）。</summary>
        public static List<int> Neighbors(PlanningConfig cfg, BoardArena arena, int tile, string axis, int radius)
        {
            var list = new List<int>();
            if (arena == null || tile <= 0) return list;
            int col = arena.ColumnOf(tile);
            int row = arena.RowOf(tile);
            if (col < 0 || row < 0) return list;
            AxisMask mask = AxisNames.Parse(axis);
            if (mask == AxisMask.None) return list;
            for (int r = 1; r <= Math.Max(radius, 1); r++)
            {
                list.AddRange(arena.GetNeighbors(col, row, mask, r));
            }
            return list;
        }

        private static void ApplyLayers(CellBuff buff, BuildingEffect e, double layers)
        {
            if (buff == null || e == null) return;
            if (!string.IsNullOrEmpty(e.Grant))
            {
                buff.Layers.TryGetValue(e.Grant, out int n);
                buff.Layers[e.Grant] = n + (int)Math.Round(layers);
            }
            if (e.UnitsAdd != 0) buff.UnitsAdd += (int)Math.Round(e.UnitsAdd * layers);
            if (Math.Abs(e.RangeAdd) > 1e-9) buff.RangeAdd += e.RangeAdd * layers;
        }

        public static CellBuff BuffAt(Dictionary<int, CellBuff> map, int tile)
        {
            if (!map.TryGetValue(tile, out CellBuff buff))
            {
                buff = new CellBuff();
                map[tile] = buff;
            }
            return buff;
        }

        /// <summary>某格是否带某个标签（征召落点判定的唯一入口）。</summary>
        public static bool CellHasTag(
            PlanningConfig cfg, BoardArena arena, IReadOnlyList<BoardBuilding> buildings, int tile, string tag)
        {
            var map = Evaluate(cfg, arena, buildings, OnRecruit);
            return map.TryGetValue(tile, out CellBuff buff) && buff.HasTag(tag);
        }
    }
}
