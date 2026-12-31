using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// BATON_09A D2：持久地块策略容器里的**一条独立策略实例**。
    ///
    /// 与「建筑绑定策略」的区别：
    ///   · 建筑绑定策略来自 BuildingDef.Strategies，每次按当前建筑位置 / 星级实时求值，随建筑移动、交换、合并、升星；
    ///   · 本实例绑定在**格子（Tile）**上：建筑移动 / 交换 / 合并 / 升星都不带走它；
    ///     空格也能持有它并显示图标；新建筑进入该格立即吃到它的效果。
    ///
    /// 生命周期（D3）：
    ///   · TurnsRemaining：null = 本场常驻；N = 打出当轮算第 1 轮，在**下一次规划开始 BeginPlanning** 减 1，
    ///     减到 ≤0 移除（1 轮 → R2 BeginPlanning 失效；2 轮 → R3 BeginPlanning 失效；EndPlanning 不减，战斗期仍可见）。
    ///   · UsesRemaining：null = 次数不限；N = 只在真正触发并结算出效果时减 1（移动 / 交换 / 升星 / 合并 / 空格静置 /
    ///     预览取消 / 对征募类策略而言的工事都不减；回响执行 2 次正式征募减 2 次）。
    /// </summary>
    public sealed class TileStrategyInstance
    {
        public int InstanceId;
        /// <summary>策略宿主格（图标挂在哪一格、作用域锚点在哪一格）。</summary>
        public int Tile;
        /// <summary>策略表 id（planning.json › tile_strategies.entries[].id）。</summary>
        public string StrategyId = "";
        /// <summary>解析三档 star_values / EffectsOf 用的星级档位（1..3）。</summary>
        public int Star = 1;
        public int? TurnsRemaining;
        public int? UsesRemaining;
        /// <summary>来源类别（card / active_building / test / debug 等）。</summary>
        public string Source = "card";
        /// <summary>来源建筑定义 id（由建筑主动行动授予时填发动建筑；卡牌直接授予可空）。</summary>
        public string SourceBuilding = "";
        /// <summary>targeted_tile 作用域的显式目标格（0 = 未指定，回落宿主格）。</summary>
        public int TargetTile;
        /// <summary>可选自定义显示名（空 = 用策略表 label）。</summary>
        public string LabelOverride = "";

        public TileStrategyInstance Clone() => new TileStrategyInstance
        {
            InstanceId = InstanceId,
            Tile = Tile,
            StrategyId = StrategyId,
            Star = Star,
            TurnsRemaining = TurnsRemaining,
            UsesRemaining = UsesRemaining,
            Source = Source,
            SourceBuilding = SourceBuilding,
            TargetTile = TargetTile,
            LabelOverride = LabelOverride,
        };

        public bool Alive => UsesRemaining == null || UsesRemaining.Value > 0;
    }

    /// <summary>
    /// BATON_09A D2：地块级持久策略容器（由 BoardSession 持有）。
    ///   · 无数量上限（不截断、不挤掉旧实例）；
    ///   · 同名 / 重复策略作为独立实例并存，各自记剩余轮数与剩余次数；
    ///   · 新遭遇（新 BoardSession）重置为空；同一遭遇跨规划轮保留；
    ///   · 本类只存实例与轮数/次数账本，效果结算统一走 TriggerBus / BoardSession 唯一总线。
    /// </summary>
    public sealed class TileStrategyContainer
    {
        private readonly Dictionary<int, List<TileStrategyInstance>> _byTile =
            new Dictionary<int, List<TileStrategyInstance>>();
        private int _nextInstanceId = 1;

        public int Count
        {
            get
            {
                int n = 0;
                foreach (var kv in _byTile) n += kv.Value.Count;
                return n;
            }
        }

        public void Clear()
        {
            _byTile.Clear();
            _nextInstanceId = 1;
        }

        /// <summary>往某格放入一个独立实例（不设上限；InstanceId 自动分配唯一值）。返回实例本体。</summary>
        public TileStrategyInstance Add(TileStrategyInstance inst)
        {
            if (inst == null || inst.Tile <= 0) return null;
            if (inst.InstanceId <= 0)
            {
                inst.InstanceId = _nextInstanceId++;
            }
            else if (inst.InstanceId >= _nextInstanceId)
            {
                _nextInstanceId = inst.InstanceId + 1;
            }
            if (!_byTile.TryGetValue(inst.Tile, out List<TileStrategyInstance> list))
            {
                list = new List<TileStrategyInstance>();
                _byTile[inst.Tile] = list;
            }
            list.Add(inst);
            return inst;
        }

        public bool RemoveInstance(int instanceId)
        {
            foreach (var kv in _byTile)
            {
                int idx = kv.Value.FindIndex(x => x != null && x.InstanceId == instanceId);
                if (idx >= 0)
                {
                    kv.Value.RemoveAt(idx);
                    return true;
                }
            }
            return false;
        }

        public TileStrategyInstance Find(int instanceId)
        {
            foreach (var kv in _byTile)
            {
                TileStrategyInstance hit = kv.Value.Find(x => x != null && x.InstanceId == instanceId);
                if (hit != null) return hit;
            }
            return null;
        }

        public int CountAt(int tile)
        {
            return _byTile.TryGetValue(tile, out List<TileStrategyInstance> list) ? list.Count : 0;
        }

        /// <summary>某格全部实例（插入序；返回副本列表防止遍历期间外部增删）。</summary>
        public List<TileStrategyInstance> At(int tile)
        {
            return _byTile.TryGetValue(tile, out List<TileStrategyInstance> list)
                ? new List<TileStrategyInstance>(list)
                : new List<TileStrategyInstance>();
        }

        /// <summary>全部实例（按格子在传入 arena 的棋盘序 + 插入序稳定排列）。</summary>
        public List<TileStrategyInstance> All(BoardArena arena = null)
        {
            var result = new List<TileStrategyInstance>();
            foreach (var kv in _byTile)
            {
                foreach (TileStrategyInstance inst in kv.Value)
                    if (inst != null) result.Add(inst);
            }
            result.Sort((a, b) =>
            {
                int oa = arena != null ? arena.OrderOf(a.Tile) : a.Tile;
                int ob = arena != null ? arena.OrderOf(b.Tile) : b.Tile;
                if (oa != ob) return oa.CompareTo(ob);
                return a.InstanceId.CompareTo(b.InstanceId);
            });
            return result;
        }

        /// <summary>
        /// D3 BeginPlanning 第 1 步：递减有轮数限制的实例，移除减到 ≤0 的实例；
        /// 返回被移除的实例快照列表（供日志/探针核对，不改其它实例）。
        /// </summary>
        public List<TileStrategyInstance> TickTurnsAtPlanningStart()
        {
            var removed = new List<TileStrategyInstance>();
            var keys = new List<int>(_byTile.Keys);
            foreach (int tile in keys)
            {
                List<TileStrategyInstance> list = _byTile[tile];
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    TileStrategyInstance inst = list[i];
                    if (inst == null) { list.RemoveAt(i); continue; }
                    if (inst.TurnsRemaining.HasValue)
                    {
                        int left = inst.TurnsRemaining.Value - 1;
                        if (left <= 0)
                        {
                            removed.Add(inst.Clone());
                            list.RemoveAt(i);
                            continue;
                        }
                        inst.TurnsRemaining = left;
                    }
                }
                if (list.Count == 0) _byTile.Remove(tile);
            }
            return removed;
        }
    }

    /// <summary>
    /// 某格「当前生效策略」的统一只读视图条目（建筑绑定 + 地块绑定合并后的单一读法）。
    /// 图标墙（4×2）、格子悬停策略列表、BattleLab PublicState、自检都读这一份，不各自拼装。
    /// </summary>
    public sealed class TileStrategyView
    {
        public string StrategyId = "";
        /// <summary>数据表 label（界面优先用 strategy.&lt;id&gt; 的 I18n 文案；动态/自定义策略用 Label）。</summary>
        public string Label = "";
        /// <summary>building_passive / building_active / granted / tile_bound。</summary>
        public string Kind = "";
        /// <summary>building / tile。</summary>
        public string SourceKind = "building";
        public int Tile;
        public int SourceTile;
        public string SourceBuilding = "";
        public int SourceBuildingId;
        /// <summary>tile_bound 实例唯一 id（非 tile_bound = 0）。</summary>
        public int InstanceId;
        /// <summary>授予类主动命令（工事等）的解析档位（1/2/3；非档位类为 0）。</summary>
        public int Count;
        public int Star = 1;
        /// <summary>是否属于主动指令类策略（如 recruit / fortify）。</summary>
        public bool IsActive;
        /// <summary>是否每轮首次正式征募被动（first_per_round）。</summary>
        public bool FirstPerRound;
        /// <summary>顺序被动（first_per_round）当前是否就绪（非顺序被动恒 true）。</summary>
        public bool Ready = true;
        public int? TurnsRemaining;
        public int? UsesRemaining;
        public int TargetTile;
        public string IconUnitId = "";

        public TileStrategyView Clone() => (TileStrategyView)MemberwiseClone();
    }
}
