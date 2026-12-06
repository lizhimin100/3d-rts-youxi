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
    /// 为什么要有它：农场给养、兵营军团、将来的铁匠铺护甲，本质都是
    /// "策略总线在征募瞬间给这一格记的一笔账"。把它们收成一张 per-tile 的账本，
    /// 征召瞬间一次性写进单位实例，战斗里就不再算任何建筑距离。
    /// </summary>
    public sealed class CellBuff
    {
        /// <summary>层名 → 层数（兼容旧 HUD 读数；新策略体系下通常为空）。</summary>
        public readonly Dictionary<string, int> Layers = new Dictionary<string, int>(StringComparer.Ordinal);
        /// <summary>本格挂载的策略 id（主动 + 被动；格子详情与悬停说明读它）。</summary>
        public readonly HashSet<string> Tags = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>每张训练牌在本格额外产几名（粮食给养 / bonus_spawn_count 等策略的汇总）。</summary>
        public int UnitsAdd;
        /// <summary>本格产出的远程单位额外射程（游戏数值）。</summary>
        public double RangeAdd;
        /// <summary>本格每次训练额外生成的固定兵种（地面军团 / 箭术专精…）。</summary>
        public readonly List<StrategyBonusSpawn> BonusSpawns = new List<StrategyBonusSpawn>();
        /// <summary>本格产出的单位要挂的状态（铁匠铺护甲 +1 这类，原子效果）。</summary>
        public readonly List<StrategyUnitBuff> UnitStatuses = new List<StrategyUnitBuff>();
        /// <summary>只给**训练出的兵**的状态（BATON_12：铁匠铺「本行训练单位」）。</summary>
        public readonly List<StrategyUnitBuff> TroopStatuses = new List<StrategyUnitBuff>();
        /// <summary>只给**防御塔**的状态（BATON_12：伐木场「本行防御塔」）。</summary>
        public readonly List<StrategyUnitBuff> TowerStatuses = new List<StrategyUnitBuff>();

        /// <summary>某个产出物该吃哪一份状态（兵 = 通用 + 兵专属；塔 = 通用 + 塔专属）。</summary>
        public IEnumerable<StrategyUnitBuff> StatusesFor(bool isTower)
        {
            for (int i = 0; i < UnitStatuses.Count; i++) yield return UnitStatuses[i];
            var list = isTower ? TowerStatuses : TroopStatuses;
            for (int i = 0; i < list.Count; i++) yield return list[i];
        }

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
            for (int i = 0; i < other.BonusSpawns.Count; i++)
            {
                StrategyBonusSpawn src = other.BonusSpawns[i];
                StrategyBonusSpawn hit = BonusSpawns.Find(x =>
                    string.Equals(x.UnitId, src.UnitId, StringComparison.Ordinal));
                if (hit == null) BonusSpawns.Add(new StrategyBonusSpawn { UnitId = src.UnitId, Count = src.Count });
                else hit.Count += src.Count;
            }
            for (int i = 0; i < other.UnitStatuses.Count; i++)
            {
                StrategyUnitBuff src = other.UnitStatuses[i];
                StrategyUnitBuff hit = UnitStatuses.Find(x =>
                    string.Equals(x.StatusId, src.StatusId, StringComparison.Ordinal));
                if (hit == null) UnitStatuses.Add(new StrategyUnitBuff { StatusId = src.StatusId, Stacks = src.Stacks });
                else hit.Stacks += src.Stacks;
            }
            MergeStatuses(TroopStatuses, other.TroopStatuses);
            MergeStatuses(TowerStatuses, other.TowerStatuses);
        }

        private static void MergeStatuses(List<StrategyUnitBuff> into, List<StrategyUnitBuff> from)
        {
            for (int i = 0; i < from.Count; i++)
            {
                StrategyUnitBuff src = from[i];
                StrategyUnitBuff hit = into.Find(x =>
                    string.Equals(x.StatusId, src.StatusId, StringComparison.Ordinal));
                if (hit == null) into.Add(new StrategyUnitBuff { StatusId = src.StatusId, Stacks = src.Stacks });
                else hit.Stacks += src.Stacks;
            }
        }

        public string Describe()
        {
            var parts = new List<string>();
            foreach (var kv in Layers) parts.Add($"{kv.Key}×{kv.Value}");
            if (UnitsAdd != 0) parts.Add($"+{UnitsAdd}人");
            if (Math.Abs(RangeAdd) > 1e-9) parts.Add($"+{RangeAdd:0}射程");
            for (int i = 0; i < BonusSpawns.Count; i++)
                parts.Add($"+{BonusSpawns[i].Count}{BonusSpawns[i].UnitId}");
            for (int i = 0; i < UnitStatuses.Count; i++)
                parts.Add($"{UnitStatuses[i].StatusId}×{UnitStatuses[i].Stacks}");
            return parts.Count > 0 ? string.Join("/", parts) : "-";
        }
    }

    /// <summary>
    /// Trigger & Effect 总线（2026-12-05 BATON_9 统一策略版）。
    ///
    /// 唯一链路：
    ///   planning.json 的 buildings[].strategies → tile_strategies.entries[].effects（只有数据）
    ///     → <see cref="Evaluate"/> 在触发时机把**被动策略效果**记到目标格（<see cref="CellBuff"/>）
    ///     → 训练时 <see cref="BoardSession.PlayActivate"/> 一次读走（额外兵种 / 人数 / 单位状态 / 射程）
    ///     → 战斗内核只认单位自己的数值，**不认识任何建筑、也不算距离**。
    ///
    /// 旧「光环（Aura）」独立分支已物理删除：被动策略就是唯一的光环实现。
    /// 加建筑/加被动策略只改 JSON；要加新原子效果才动 <see cref="StrategyOps"/>。
    /// </summary>
    public static class TriggerBus
    {
        public const string OnRecruit = "on_recruit";
        public const string OnBuild = "on_build";
        public const string PlanningStart = "planning_start";
        public const string PlanningEnd = "planning_end";
        public const string BattleStart = "battle_start";

        public static bool IsValidTrigger(string t)
        {
            return t == OnRecruit || t == OnBuild || t == PlanningStart ||
                   t == PlanningEnd || t == BattleStart;
        }

        /// <summary>
        /// 求当前棋盘上每一格的被动策略加成。
        /// <paramref name="trigger"/> 决定哪些被动策略生效（训练用 on_recruit）。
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
                for (int i = 0; i < def.Strategies.Count; i++) self.Tags.Add(def.Strategies[i]);

                for (int i = 0; i < def.Strategies.Count; i++)
                {
                    if (!cfg.TileStrategyTable.TryGetValue(def.Strategies[i], out TileStrategyDef sdef)) continue;
                    if (!sdef.IsPassive) continue;
                    if (!string.Equals(sdef.TriggerEvent, trigger, StringComparison.Ordinal)) continue;

                    List<int> cells = ScopeCells(cfg, arena, b.Tile, sdef.TargetScope);
                    for (int c = 0; c < cells.Count; c++)
                        ApplyEffects(BuffAt(map, cells[c]), sdef, b.Star);
                }
            }
            return map;
        }

        /// <summary>
        /// 单点贡献：`fromTile` 上的建筑在 `trigger` 时给 `toTile` 记了哪些账（没有 = 空 CellBuff）。
        /// 规划期的「邻格效果预览」只点亮**真的给了我加成**的那几格。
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

            for (int i = 0; i < def.Strategies.Count; i++)
            {
                if (!cfg.TileStrategyTable.TryGetValue(def.Strategies[i], out TileStrategyDef sdef)) continue;
                if (!sdef.IsPassive) continue;
                if (!string.Equals(sdef.TriggerEvent, trigger, StringComparison.Ordinal)) continue;
                List<int> cells = ScopeCells(cfg, arena, fromTile, sdef.TargetScope);
                if (!cells.Contains(toTile)) continue;
                ApplyEffects(buff, sdef, b.Star);
            }
            return buff;
        }

        /// <summary>作用域 → 目标格清单（self = 本格；same_row = 整行全宽；其余走棋盘二维邻接）。</summary>
        public static List<int> ScopeCells(PlanningConfig cfg, BoardArena arena, int tile, string scope)
        {
            var list = new List<int>();
            if (tile <= 0 || arena == null) return list;
            if (scope == StrategyScopes.Self)
            {
                list.Add(tile);
                return list;
            }
            if (scope == StrategyScopes.SameRow)
            {
                // BATON_12：整行 = 该建筑所在 row 的全部格子（含本格），按列序返回。
                int row = arena.RowOf(tile);
                if (row < 0) return list;
                int cols = cfg != null && cfg.Cols > 0 ? cfg.Cols : 6;
                for (int col = 0; col < cols; col++)
                {
                    int t = arena.TileAt(col, row);
                    if (t > 0) list.Add(t);
                }
                return list;
            }
            string axis = StrategyScopes.AxisOf(scope);
            if (string.IsNullOrEmpty(axis)) return list;
            list.AddRange(Neighbors(cfg, arena, tile, axis, 1));
            list.RemoveAll(x => x <= 0 || x == tile);
            return list;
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

        private static void ApplyEffects(CellBuff buff, TileStrategyDef sdef, int star)
        {
            if (buff == null || sdef == null) return;
            IReadOnlyList<StrategyEffect> effects = sdef.EffectsOf(star);
            for (int i = 0; i < effects.Count; i++)
            {
                StrategyEffect e = effects[i];
                switch (e.Op)
                {
                    case StrategyOps.BonusSpawnCount:
                        buff.UnitsAdd += e.Count;
                        if (!string.IsNullOrEmpty(e.Layer))
                        {
                            buff.Layers.TryGetValue(e.Layer, out int layerN);
                            buff.Layers[e.Layer] = layerN + e.Count;
                        }
                        break;
                    case StrategyOps.BonusSpawn:
                        buff.BonusSpawns.Add(new StrategyBonusSpawn { UnitId = e.UnitId, Count = e.Count });
                        break;
                    case StrategyOps.GrantUnitBuff:
                        AddStatus(buff, sdef.TargetUnits, e.StatusId, e.Stacks);
                        break;
                    case StrategyOps.RangeAdd:
                        buff.RangeAdd += e.RangeAdd;
                        break;
                    case StrategyOps.CpBonus:
                    case StrategyOps.DrawBonus:
                        // 指挥所是"规划开始"的钩子，由 BoardSession 直接读策略表；
                        // 这里不做 per-cell 记账（它不属于任何一个格子的产出）。
                        break;
                }
            }
        }

        private static void AddStatus(CellBuff buff, string targetUnits, string statusId, int stacks)
        {
            var row = new StrategyUnitBuff { StatusId = statusId, Stacks = stacks };
            switch (targetUnits)
            {
                case StrategyUnitFilters.Troops: buff.TroopStatuses.Add(row); break;
                case StrategyUnitFilters.Towers: buff.TowerStatuses.Add(row); break;
                default: buff.UnitStatuses.Add(row); break;
            }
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

        /// <summary>某格是否挂载某个策略（主动/被动都算；格子详情与自检读它）。</summary>
        public static bool CellHasTag(
            PlanningConfig cfg, BoardArena arena, IReadOnlyList<BoardBuilding> buildings, int tile, string tag)
        {
            var map = Evaluate(cfg, arena, buildings, OnRecruit);
            return map.TryGetValue(tile, out CellBuff buff) && buff.HasTag(tag);
        }
    }
}
