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
    /// 一条**外部追加**（CAMP_REFORGE_05A）：某座建筑在"征募瞬间"给这一格追加固定兵种与人数。
    ///
    /// 与 <see cref="StrategyBonusSpawn"/> 的区别：外部追加**不是主体的一部分** ——
    /// 不参与主体转换 / 替换 / 首次主体翻倍，也不会把已有结果里的骑士 / 弩手 / 塔变多。
    /// 农场给养就是这一条（1★/2★/3★ = 2/3/4 名步兵，一次正式征募响应一次）。
    /// 来源建筑（实例身份 + 定义 + 生产时格子）必须一起记账，快照才能追溯。
    /// </summary>
    public sealed class StrategyExternalAdd
    {
        public string UnitId = "";
        public int Count = 1;
        /// <summary>给账的建筑定义 id（农场 = farm）。</summary>
        public string SourceBuilding = "";
        /// <summary>给账的建筑实例身份（0 = 未绑定，快照会如实记 0）。</summary>
        public int SourceBuildingId;
        /// <summary>给账建筑所在的格子（生产时快照）。</summary>
        public int SourceTile;
    }

    /// <summary>
    /// 一个格子在**某个触发时机**累积到的所有建筑加成（出生烙印的唯一来源）。
    ///
    /// 为什么要有它：农场给养、兵营军团、将来的铁匠铺护甲，本质都是
    /// "策略总线在征募瞬间给这一格记的一笔账"。把它们收成一张 per-tile 的账本，
    /// 征召瞬间一次性写进单位实例，战斗里就不再算任何建筑距离。
    /// </summary>
    /// <summary>
    /// 一条**临时能力授予**（CAMP_REFORGE_05B，`grant_capability`）：
    /// 某座支援建筑在征募/工事时机把「可执行某条主动命令」的资格记到目标格，
    /// 并带上按来源星级解析后的基础产量档位（例如伐木场 3★ → 临时工事 3 座简易哨塔）。
    /// 来源实例身份一起记账，情报能说清"这份临时工事是谁给的"。
    /// </summary>
    public sealed class StrategyCapabilityGrant
    {
        /// <summary>被授予的主动策略 id（= 命令，例如 fortify）。</summary>
        public string Capability = "";
        public string UnitId = "";
        /// <summary>该命令在此来源星级下的基础产量档位（例如 1/2/3 座哨塔）。</summary>
        public int Count = 1;
        public string SourceBuilding = "";
        public int SourceBuildingId;
        public int SourceTile;
        public int SourceStar = 1;
        /// <summary>0 = 建筑被动 grant_capability 授予；>0 = 来自某地块绑定主动策略实例（InstanceId）。</summary>
        public int TileInstanceId;
    }

    /// <summary>
    /// 一条**正式支援关系**（CAMP_REFORGE_05B）：某座建筑的被动策略在触发时机把效果记到了哪一格。
    /// 由 <see cref="TriggerBus.Links"/> 统一求出；产线求值、格子情报与拖拽预览共用同一份。
    /// </summary>
    public sealed class SupportLink
    {
        public int FromTile;
        public string FromDef = "";
        public int FromStar = 1;
        public int ToTile;
        public string ToDef = "";
        public int ToStar = 1;
        public string StrategyId = "";
        public string StrategyLabel = "";
        public string TargetCapability = "";
        /// <summary>building / tile（来源是建筑绑定策略还是地块绑定实例）。</summary>
        public string SourceKind = "building";
        /// <summary>来源地块实例 id（SourceKind=tile 时有效；0 = 非实例）。</summary>
        public int SourceInstanceId;
        /// <summary>按来源星级解析后的效果清单（只读副本）。</summary>
        public readonly List<StrategyEffect> Effects = new List<StrategyEffect>();
    }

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
        /// <summary>
        /// 本格在征募瞬间吃到的**外部追加**（CAMP_REFORGE_05A：农场上限给养）。
        /// 一次正式征募只响应每一条一次 —— 与结果有几条无关。
        /// </summary>
        public readonly List<StrategyExternalAdd> ExternalAdds = new List<StrategyExternalAdd>();
        /// <summary>本格产出的单位要挂的状态（铁匠铺护甲 +1 这类，原子效果）。</summary>
        public readonly List<StrategyUnitBuff> UnitStatuses = new List<StrategyUnitBuff>();
        /// <summary>只给**训练出的兵**的状态（BATON_12：铁匠铺「本行训练单位」）。</summary>
        public readonly List<StrategyUnitBuff> TroopStatuses = new List<StrategyUnitBuff>();
        /// <summary>只给**防御塔**的状态（BATON_12：伐木场「本行防御塔」）。</summary>
        public readonly List<StrategyUnitBuff> TowerStatuses = new List<StrategyUnitBuff>();
        /// <summary>
        /// CAMP_REFORGE_05B：本格在触发时机收到的**临时能力授予**（伐木场 → 临时工事）。
        /// 只是资格与档位账本：不写进建筑基础定义、不额外给建筑行动、不参与资格递归。
        /// </summary>
        public readonly List<StrategyCapabilityGrant> CapabilityGrants = new List<StrategyCapabilityGrant>();

        /// <summary>某条能力在本格收到的**最高有效档位**授予（同档按来源格序取先者；没有 = null）。</summary>
        public StrategyCapabilityGrant BestGrant(string capability)
        {
            if (string.IsNullOrEmpty(capability)) return null;
            StrategyCapabilityGrant best = null;
            for (int i = 0; i < CapabilityGrants.Count; i++)
            {
                StrategyCapabilityGrant g = CapabilityGrants[i];
                if (g == null || !string.Equals(g.Capability, capability, StringComparison.Ordinal)) continue;
                if (best == null || g.Count > best.Count ||
                    (g.Count == best.Count && g.SourceTile < best.SourceTile))
                    best = g;
            }
            return best;
        }

        public bool HasGrantedCapability(string capability) => BestGrant(capability) != null;

        /// <summary>某条能力在本格的最高有效档位（没有 = 0）。</summary>
        public int GrantedCount(string capability)
        {
            StrategyCapabilityGrant g = BestGrant(capability);
            return g != null ? g.Count : 0;
        }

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
            // 临时能力授予：同一来源只留最高档（不重复加）；不同来源各留一条，聚合时再取最高有效档。
            for (int i = 0; i < other.CapabilityGrants.Count; i++)
            {
                StrategyCapabilityGrant src = other.CapabilityGrants[i];
                StrategyCapabilityGrant hit = CapabilityGrants.Find(x =>
                    string.Equals(x.Capability, src.Capability, StringComparison.Ordinal) &&
                    x.SourceBuildingId == src.SourceBuildingId && x.SourceTile == src.SourceTile);
                if (hit == null)
                {
                    CapabilityGrants.Add(new StrategyCapabilityGrant
                    {
                        Capability = src.Capability,
                        UnitId = src.UnitId,
                        Count = src.Count,
                        SourceBuilding = src.SourceBuilding,
                        SourceBuildingId = src.SourceBuildingId,
                        SourceTile = src.SourceTile,
                        SourceStar = src.SourceStar,
                        TileInstanceId = src.TileInstanceId,
                    });
                }
                else if (src.Count > hit.Count)
                {
                    hit.Count = src.Count;
                    hit.UnitId = src.UnitId;
                    hit.SourceStar = src.SourceStar;
                }
            }
            // 外部追加按"来源建筑实例"逐条合并（同一座农场只算一份；不同农场各算一份）。
            for (int i = 0; i < other.ExternalAdds.Count; i++)
            {
                StrategyExternalAdd src = other.ExternalAdds[i];
                StrategyExternalAdd hit = ExternalAdds.Find(x =>
                    string.Equals(x.UnitId, src.UnitId, StringComparison.Ordinal) &&
                    x.SourceBuildingId == src.SourceBuildingId && x.SourceTile == src.SourceTile);
                if (hit == null)
                {
                    ExternalAdds.Add(new StrategyExternalAdd
                    {
                        UnitId = src.UnitId,
                        Count = src.Count,
                        SourceBuilding = src.SourceBuilding,
                        SourceBuildingId = src.SourceBuildingId,
                        SourceTile = src.SourceTile,
                    });
                }
                else hit.Count += src.Count;
            }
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
            for (int i = 0; i < ExternalAdds.Count; i++)
                parts.Add($"外+{ExternalAdds[i].Count}{ExternalAdds[i].UnitId}@{ExternalAdds[i].SourceBuilding}");
            for (int i = 0; i < UnitStatuses.Count; i++)
                parts.Add($"{UnitStatuses[i].StatusId}×{UnitStatuses[i].Stacks}");
            for (int i = 0; i < CapabilityGrants.Count; i++)
                parts.Add($"授予{CapabilityGrants[i].Capability}×{CapabilityGrants[i].Count}@{CapabilityGrants[i].SourceBuilding}");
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
        /// 求当前棋盘上每一格的被动策略加成 + 地块绑定策略授予（建筑绑定 + 地块绑定统一真源）。
        /// <paramref name="trigger"/> 决定哪些被动策略生效（征募用 on_recruit）。
        /// 本方法**纯只读**：绝不修改任何 TileStrategyInstance 的轮数或次数（预览安全）。
        /// </summary>
        public static Dictionary<int, CellBuff> Evaluate(
            PlanningConfig cfg,
            BoardArena arena,
            IReadOnlyList<BoardBuilding> buildings,
            string trigger,
            IReadOnlyList<TileStrategyInstance> tileStrategies = null,
            int formalRecruitsThisRound = 0,
            ICollection<int> enabledTileInstanceIds = null)
        {
            var map = new Dictionary<int, CellBuff>();
            if (cfg == null || buildings == null) return map;

            foreach (BoardBuilding b in buildings)
            {
                if (b == null) continue;
                if (!cfg.Buildings.TryGetValue(b.DefId, out BuildingDef def)) continue;

                CellBuff self = BuffAt(map, b.Tile);
                for (int i = 0; i < def.Strategies.Count; i++) self.Tags.Add(def.Strategies[i]);

                for (int i = 0; i < def.Strategies.Count; i++)
                {
                    if (!cfg.TileStrategyTable.TryGetValue(def.Strategies[i], out TileStrategyDef sdef)) continue;
                    if (!sdef.IsPassive) continue;
                    if (!string.Equals(sdef.TriggerEvent, trigger, StringComparison.Ordinal)) continue;
                    if (sdef.FirstPerRound && formalRecruitsThisRound > 0) continue;

                    List<int> cells = ResolveTargets(cfg, arena, buildings, b.Tile, sdef, 0);
                    for (int c = 0; c < cells.Count; c++)
                        ApplyEffects(BuffAt(map, cells[c]), sdef, b.Star, b.DefId, b.Id, b.Tile, 0);
                }
            }

            if (tileStrategies != null)
            {
                foreach (TileStrategyInstance inst in tileStrategies)
                {
                    if (!IsTileInstanceEnabled(inst, enabledTileInstanceIds)) continue;
                    if (!cfg.TileStrategyTable.TryGetValue(inst.StrategyId, out TileStrategyDef sdef)) continue;
                    if (sdef.FirstPerRound && formalRecruitsThisRound > 0) continue;
                    string srcDef = string.IsNullOrEmpty(inst.SourceBuilding) ? "tile_strategy" : inst.SourceBuilding;

                    if (sdef.IsPassive)
                    {
                        BuffAt(map, inst.Tile).Tags.Add(sdef.Id);
                        if (!string.Equals(sdef.TriggerEvent, trigger, StringComparison.Ordinal)) continue;
                        List<int> cells = ResolveTargets(cfg, arena, buildings, inst.Tile, sdef, inst.TargetTile);
                        for (int c = 0; c < cells.Count; c++)
                            ApplyEffects(BuffAt(map, cells[c]), sdef, inst.Star, srcDef, -inst.InstanceId, inst.Tile, inst.InstanceId);
                    }
                    else if (sdef.IsActive)
                    {
                        // 地块绑定的主动策略实例：向目标格登记主动命令资格（BestGrant 取最高档，不给额外行动）。
                        List<int> cells = ResolveTargets(cfg, arena, buildings, inst.Tile, sdef, inst.TargetTile);
                        string unitId = GrantUnitOf(sdef);
                        foreach (int tc in cells)
                        {
                            CellBuff tb = BuffAt(map, tc);
                            tb.Tags.Add(sdef.Id);
                            AddGrant(tb, sdef.Id, unitId, Math.Max(inst.Star, 1), srcDef, -inst.InstanceId, inst.Tile, inst.Star, inst.InstanceId);
                        }
                    }
                }
            }
            return map;
        }

        private static bool IsTileInstanceEnabled(TileStrategyInstance inst, ICollection<int> enabledIds)
        {
            if (inst == null || inst.Tile <= 0 || string.IsNullOrEmpty(inst.StrategyId)) return false;
            if (inst.UsesRemaining.HasValue && inst.UsesRemaining.Value <= 0) return false;
            if (enabledIds != null && !enabledIds.Contains(inst.InstanceId)) return false;
            return true;
        }

        private static string GrantUnitOf(TileStrategyDef sdef)
        {
            if (sdef == null) return "";
            if (!string.IsNullOrEmpty(sdef.DisplayUnit)) return sdef.DisplayUnit;
            for (int i = 0; i < sdef.UnitIds.Count; i++)
                if (!string.IsNullOrEmpty(sdef.UnitIds[i])) return sdef.UnitIds[i];
            return "";
        }

        /// <summary>
        /// 正式支援关系清单（建筑对建筑 + 地块绑定实例对建筑；自环与非占用目标格不进建筑支援链，
        /// 空格 / 本格的【工事】指示由 Evaluate 的 CapabilityGrants / Tags 与 TileStrategyViews 表达）。
        /// </summary>
        public static List<SupportLink> Links(
            PlanningConfig cfg,
            BoardArena arena,
            IReadOnlyList<BoardBuilding> buildings,
            string trigger,
            int onlyFromTile = 0,
            IReadOnlyList<TileStrategyInstance> tileStrategies = null,
            int formalRecruitsThisRound = 0,
            ICollection<int> enabledTileInstanceIds = null)
        {
            var links = new List<SupportLink>();
            if (cfg == null || arena == null || buildings == null) return links;

            foreach (BoardBuilding b in buildings)
            {
                if (b == null || b.Tile <= 0) continue;
                if (onlyFromTile > 0 && b.Tile != onlyFromTile) continue;
                if (!cfg.Buildings.TryGetValue(b.DefId, out BuildingDef def)) continue;
                for (int i = 0; i < def.Strategies.Count; i++)
                {
                    if (!cfg.TileStrategyTable.TryGetValue(def.Strategies[i], out TileStrategyDef sdef)) continue;
                    if (!sdef.IsPassive) continue;
                    if (!string.Equals(sdef.TriggerEvent, trigger, StringComparison.Ordinal)) continue;
                    if (sdef.FirstPerRound && formalRecruitsThisRound > 0) continue;
                    List<int> targets = ResolveTargets(cfg, arena, buildings, b.Tile, sdef, 0);
                    for (int t = 0; t < targets.Count; t++)
                    {
                        if (targets[t] == b.Tile) continue;   // 建筑对自身格不算跨建筑支援链
                        BoardBuilding to = FindBuilding(buildings, targets[t]);
                        if (to == null) continue;
                        var link = new SupportLink
                        {
                            FromTile = b.Tile,
                            FromDef = b.DefId,
                            FromStar = b.Star,
                            ToTile = to.Tile,
                            ToDef = to.DefId,
                            ToStar = to.Star,
                            StrategyId = sdef.Id,
                            StrategyLabel = sdef.Label,
                            TargetCapability = sdef.TargetCapability,
                            SourceKind = "building",
                            SourceInstanceId = 0,
                        };
                        IReadOnlyList<StrategyEffect> effects = sdef.EffectsOf(b.Star);
                        for (int e = 0; e < effects.Count; e++) link.Effects.Add(effects[e]);
                        links.Add(link);
                    }
                }
            }

            if (tileStrategies != null)
            {
                foreach (TileStrategyInstance inst in tileStrategies)
                {
                    if (!IsTileInstanceEnabled(inst, enabledTileInstanceIds)) continue;
                    if (onlyFromTile > 0 && inst.Tile != onlyFromTile) continue;
                    if (!cfg.TileStrategyTable.TryGetValue(inst.StrategyId, out TileStrategyDef sdef)) continue;
                    if (!sdef.IsPassive) continue;
                    if (!string.Equals(sdef.TriggerEvent, trigger, StringComparison.Ordinal)) continue;
                    if (sdef.FirstPerRound && formalRecruitsThisRound > 0) continue;
                    List<int> targets = ResolveTargets(cfg, arena, buildings, inst.Tile, sdef, inst.TargetTile);
                    for (int t = 0; t < targets.Count; t++)
                    {
                        BoardBuilding to = FindBuilding(buildings, targets[t]);
                        if (to == null) continue;
                        var link = new SupportLink
                        {
                            FromTile = inst.Tile,
                            FromDef = inst.SourceBuilding ?? "",
                            FromStar = inst.Star,
                            ToTile = to.Tile,
                            ToDef = to.DefId,
                            ToStar = to.Star,
                            StrategyId = sdef.Id,
                            StrategyLabel = string.IsNullOrEmpty(inst.LabelOverride) ? sdef.Label : inst.LabelOverride,
                            TargetCapability = sdef.TargetCapability,
                            SourceKind = "tile",
                            SourceInstanceId = inst.InstanceId,
                        };
                        IReadOnlyList<StrategyEffect> effects = sdef.EffectsOf(inst.Star);
                        for (int e = 0; e < effects.Count; e++) link.Effects.Add(effects[e]);
                        links.Add(link);
                    }
                }
            }

            links.Sort((x, y) =>
            {
                int c = arena.OrderOf(x.FromTile).CompareTo(arena.OrderOf(y.FromTile));
                if (c != 0) return c;
                c = arena.OrderOf(x.ToTile).CompareTo(arena.OrderOf(y.ToTile));
                if (c != 0) return c;
                c = string.CompareOrdinal(x.StrategyId, y.StrategyId);
                if (c != 0) return c;
                return x.SourceInstanceId.CompareTo(y.SourceInstanceId);
            });
            return links;
        }

        public static List<int> ResolveTargets(
            PlanningConfig cfg,
            BoardArena arena,
            IReadOnlyList<BoardBuilding> buildings,
            BoardBuilding from,
            TileStrategyDef sdef)
        {
            return from == null
                ? new List<int>()
                : ResolveTargets(cfg, arena, buildings, from.Tile, sdef, 0);
        }

        /// <summary>
        /// 一条策略（建筑绑定或地块绑定）的**目标格清单唯一判定口**。
        /// 锚点统一为 fromTile（建筑格 / 实例宿主格）；targetTile 供 targeted_tile 显式指定目标使用。
        ///   · self / self_only → 本格；
        ///   · same_row_adjacent → 同排左右紧邻左优先单格（必须满足 target_capability，R1 原样保留）；
        ///   · same_row_both_adjacent → 同排左右紧邻两格（cap 空 = 两格都覆盖，含空格；cap 非空 = 按能力筛建筑）；
        ///   · self_and_same_row_both_adjacent → 本格 + 左右紧邻格（cap 空 = 全部覆盖，含空格与自身）；
        ///   · same_row_leftmost / same_row_rightmost → 同排除本格外最左 / 最右合法格（取 1 格）；
        ///   · same_row_all → 同排除本格外全部合法格；
        ///   · cross_neighbors → 错位跨行直接邻居（A 排 ↔ 半格错位的 B 排；不含同排左右）；
        ///   · targeted_tile → 显式 targetTile（未给时回落 fromTile）。
        /// </summary>
        public static List<int> ResolveTargets(
            PlanningConfig cfg,
            BoardArena arena,
            IReadOnlyList<BoardBuilding> buildings,
            int fromTile,
            TileStrategyDef sdef,
            int targetTile = 0)
        {
            var list = new List<int>();
            if (cfg == null || arena == null || sdef == null || fromTile <= 0 || !arena.IsActive(fromTile)) return list;
            string scope = sdef.TargetScope;
            string cap = sdef.TargetCapability;

            if (scope == StrategyScopes.SameRowAdjacent)
            {
                int[] candidates = { Grid9Topology.Left(fromTile), Grid9Topology.Right(fromTile) };
                for (int i = 0; i < candidates.Length; i++)
                {
                    int t = candidates[i];
                    if (t <= 0 || t == fromTile || !arena.IsActive(t)) continue;
                    if (!MatchesCapability(cfg, buildings, t, cap)) continue;
                    list.Add(t);
                    break;
                }
                return list;
            }

            if (scope == StrategyScopes.TargetedTile)
            {
                int tt = targetTile > 0 ? targetTile : fromTile;
                if (tt > 0 && arena.IsActive(tt) && MatchesCapability(cfg, buildings, tt, cap)) list.Add(tt);
                return list;
            }

            if (scope == StrategyScopes.SameRowLeftmost || scope == StrategyScopes.SameRowRightmost)
            {
                int row = arena.RowOf(fromTile);
                if (row < 0) return list;
                bool leftmost = scope == StrategyScopes.SameRowLeftmost;
                for (int step = 0; step < Grid9Topology.MaxCols; step++)
                {
                    int col = leftmost ? step : Grid9Topology.MaxCols - 1 - step;
                    int t = arena.TileAt(col, row);
                    if (t <= 0 || t == fromTile || !arena.IsActive(t)) continue;
                    if (!MatchesCapability(cfg, buildings, t, cap)) continue;
                    list.Add(t);
                    break;
                }
                return list;
            }

            foreach (int t in ScopeCells(cfg, arena, fromTile, scope))
            {
                if (MatchesCapability(cfg, buildings, t, cap)) list.Add(t);
            }
            return list;
        }

        private static bool MatchesCapability(PlanningConfig cfg, IReadOnlyList<BoardBuilding> buildings, int tile, string cap)
        {
            if (string.IsNullOrEmpty(cap)) return true;
            BoardBuilding target = FindBuilding(buildings, tile);
            if (target == null) return false;
            if (!cfg.Buildings.TryGetValue(target.DefId, out BuildingDef def)) return false;
            // 只读目标建筑固有能力（装载时派生），绝不读临时授予 → 无递归。
            return def.HasCapability(cap);
        }

        private static BoardBuilding FindBuilding(IReadOnlyList<BoardBuilding> buildings, int tile)
        {
            if (buildings == null) return null;
            for (int i = 0; i < buildings.Count; i++)
            {
                BoardBuilding b = buildings[i];
                if (b != null && b.Tile == tile) return b;
            }
            return null;
        }

        /// <summary>
        /// 单点贡献：`fromTile` 上的建筑 / 地块绑定实例在 `trigger` 时给 `toTile` 记了哪些账。
        /// 与 Evaluate 共用同一份 ResolveTargets + ApplyEffects（含 FirstPerRound 就绪条件）。
        /// </summary>
        public static CellBuff Contribution(
            PlanningConfig cfg,
            BoardArena arena,
            IReadOnlyList<BoardBuilding> buildings,
            int fromTile,
            int toTile,
            string trigger,
            IReadOnlyList<TileStrategyInstance> tileStrategies = null,
            int formalRecruitsThisRound = 0)
        {
            var buff = new CellBuff();
            if (cfg == null || arena == null || buildings == null ||
                fromTile <= 0 || toTile <= 0 || fromTile == toTile)
                return buff;

            BoardBuilding b = FindBuilding(buildings, fromTile);
            if (b != null && cfg.Buildings.TryGetValue(b.DefId, out BuildingDef def))
            {
                for (int i = 0; i < def.Strategies.Count; i++)
                {
                    if (!cfg.TileStrategyTable.TryGetValue(def.Strategies[i], out TileStrategyDef sdef)) continue;
                    if (!sdef.IsPassive) continue;
                    if (!string.Equals(sdef.TriggerEvent, trigger, StringComparison.Ordinal)) continue;
                    if (sdef.FirstPerRound && formalRecruitsThisRound > 0) continue;
                    List<int> cells = ResolveTargets(cfg, arena, buildings, b.Tile, sdef, 0);
                    if (!cells.Contains(toTile)) continue;
                    ApplyEffects(buff, sdef, b.Star, b.DefId, b.Id, b.Tile, 0);
                }
            }

            if (tileStrategies != null)
            {
                foreach (TileStrategyInstance inst in tileStrategies)
                {
                    if (!IsTileInstanceEnabled(inst, null) || inst.Tile != fromTile) continue;
                    if (!cfg.TileStrategyTable.TryGetValue(inst.StrategyId, out TileStrategyDef sdef)) continue;
                    if (!sdef.IsPassive || !string.Equals(sdef.TriggerEvent, trigger, StringComparison.Ordinal)) continue;
                    if (sdef.FirstPerRound && formalRecruitsThisRound > 0) continue;
                    List<int> cells = ResolveTargets(cfg, arena, buildings, inst.Tile, sdef, inst.TargetTile);
                    if (!cells.Contains(toTile)) continue;
                    string srcDef = string.IsNullOrEmpty(inst.SourceBuilding) ? "tile_strategy" : inst.SourceBuilding;
                    ApplyEffects(buff, sdef, inst.Star, srcDef, -inst.InstanceId, inst.Tile, inst.InstanceId);
                }
            }
            return buff;
        }

        /// <summary>
        /// 作用域 → 几何目标格清单（不含 target_capability 筛选；能力筛选由 ResolveTargets 统一叠加）。
        /// same_row_adjacent 必须走 ResolveTargets（左优先单格）故这里返回空；cross_neighbors = 错位跨行直接邻居。
        /// </summary>
        public static List<int> ScopeCells(PlanningConfig cfg, BoardArena arena, int tile, string scope)
        {
            var list = new List<int>();
            if (tile <= 0 || arena == null || !arena.IsActive(tile)) return list;

            if (scope == StrategyScopes.Self || scope == StrategyScopes.SelfOnly || scope == StrategyScopes.TargetedTile)
            {
                list.Add(tile);
                return list;
            }
            if (scope == StrategyScopes.SameRowAdjacent) return list;

            if (scope == StrategyScopes.SameRow)
            {
                int row = arena.RowOf(tile);
                if (row < 0) return list;
                int cols = cfg != null && cfg.Cols > 0 ? cfg.Cols : Grid9Topology.MaxCols;
                for (int col = 0; col < cols; col++)
                {
                    int t = arena.TileAt(col, row);
                    if (t > 0 && arena.IsActive(t)) list.Add(t);
                }
                return list;
            }
            if (scope == StrategyScopes.SameRowBothAdjacent)
            {
                AddIfActive(list, arena, Grid9Topology.Left(tile));
                AddIfActive(list, arena, Grid9Topology.Right(tile));
                SortByOrder(arena, list);
                return list;
            }
            if (scope == StrategyScopes.SelfAndSameRowBothAdjacent)
            {
                AddIfActive(list, arena, tile);
                AddIfActive(list, arena, Grid9Topology.Left(tile));
                AddIfActive(list, arena, Grid9Topology.Right(tile));
                SortByOrder(arena, list);
                return list;
            }
            if (scope == StrategyScopes.SameRowLeftmost ||
                scope == StrategyScopes.SameRowRightmost ||
                scope == StrategyScopes.SameRowAll)
            {
                int row = arena.RowOf(tile);
                if (row < 0) return list;
                bool leftmost = scope != StrategyScopes.SameRowRightmost;
                for (int step = 0; step < Grid9Topology.MaxCols; step++)
                {
                    int col = leftmost ? step : Grid9Topology.MaxCols - 1 - step;
                    int t = arena.TileAt(col, row);
                    if (t <= 0 || t == tile || !arena.IsActive(t)) continue;
                    list.Add(t);
                    if (scope != StrategyScopes.SameRowAll) break;
                }
                SortByOrder(arena, list);
                return list;
            }
            if (scope == StrategyScopes.CrossNeighbors)
            {
                foreach (int n in Grid9Topology.CrossNeighbors(tile)) AddIfActive(list, arena, n);
                SortByOrder(arena, list);
                return list;
            }

            string axis = StrategyScopes.AxisOf(scope);
            if (string.IsNullOrEmpty(axis)) return list;
            foreach (int n in Neighbors(cfg, arena, tile, axis, 1))
                if (n > 0 && n != tile && arena.IsActive(n)) list.Add(n);
            SortByOrder(arena, list);
            return list;
        }

        private static void AddIfActive(List<int> list, BoardArena arena, int tile)
        {
            if (tile > 0 && arena.IsActive(tile) && !list.Contains(tile)) list.Add(tile);
        }

        private static void SortByOrder(BoardArena arena, List<int> list)
        {
            list.Sort((a, b) => arena.OrderOf(a).CompareTo(arena.OrderOf(b)));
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

        private static void ApplyEffects(CellBuff buff, TileStrategyDef sdef, int star,
            string sourceDef, int sourceId, int sourceTile, int tileInstanceId)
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
                    case StrategyOps.ExternalAdd:
                        // 外部追加：每个独立实例各记一条来源账（SourceId 用实例唯一负数 id，永不互相吞并）。
                        buff.ExternalAdds.Add(new StrategyExternalAdd
                        {
                            UnitId = e.UnitId,
                            Count = Math.Max(e.Count, 1),
                            SourceBuilding = sourceDef ?? "",
                            SourceBuildingId = sourceId,
                            SourceTile = sourceTile,
                        });
                        buff.UnitsAdd += e.Count;
                        if (!string.IsNullOrEmpty(e.Layer))
                        {
                            buff.Layers.TryGetValue(e.Layer, out int extN);
                            buff.Layers[e.Layer] = extN + e.Count;
                        }
                        break;
                    case StrategyOps.GrantCapability:
                        AddGrant(buff, e.Capability, e.UnitId, Math.Max(e.Count, 1),
                            sourceDef, sourceId, sourceTile, star, tileInstanceId);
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
                        // planning_start 的 CP / 抽牌钩子由 BoardSession 规划开始直接读策略表处理。
                        break;
                }
            }
        }

        private static void AddGrant(CellBuff buff, string capability, string unitId, int count,
            string sourceDef, int sourceId, int sourceTile, int star, int tileInstanceId)
        {
            if (buff == null || string.IsNullOrEmpty(capability)) return;
            buff.CapabilityGrants.Add(new StrategyCapabilityGrant
            {
                Capability = capability,
                UnitId = unitId ?? "",
                Count = Math.Max(count, 1),
                SourceBuilding = sourceDef ?? "",
                SourceBuildingId = sourceId,
                SourceTile = sourceTile,
                SourceStar = Math.Max(star, 1),
                TileInstanceId = tileInstanceId,
            });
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

        /// <summary>某格是否挂载/吃到某个策略（主动/被动/地块绑定都算；格子详情与自检读它）。</summary>
        public static bool CellHasTag(
            PlanningConfig cfg, BoardArena arena, IReadOnlyList<BoardBuilding> buildings, int tile, string tag,
            IReadOnlyList<TileStrategyInstance> tileStrategies = null)
        {
            var map = Evaluate(cfg, arena, buildings, OnRecruit, tileStrategies);
            return map.TryGetValue(tile, out CellBuff buff) && buff.HasTag(tag);
        }
    }
}
