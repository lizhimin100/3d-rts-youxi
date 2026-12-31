using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 蓝图命令的失败原因码（CAMP_REFORGE_02）。
    /// 预览与执行共用同一份判定，界面/自检只读这些稳定字符串。
    /// </summary>
    public static class BlueprintReasons
    {
        public const string Ok = "ok";
        public const string EmptySlot = "empty_slot";
        public const string UnknownBlueprint = "unknown_blueprint";
        public const string NotOwned = "not_owned";
        public const string NotEquipped = "not_equipped";
        public const string NotPlanning = "not_planning";
        public const string UsesExhausted = "uses_exhausted";
        public const string IllegalTile = "illegal_tile";
        public const string WrongBuilding = "wrong_building";
        public const string MaxStar = "max_star";
        public const string CostMissing = "cost_missing";
        public const string NoCp = "no_cp";
        public const string BadSlot = "bad_slot";
        public const string Duplicate = "duplicate";
    }

    /// <summary>
    /// 蓝图正式配置（唯一数值来源 = planning.json › blueprints）。
    ///
    /// 口径：
    ///   · 固定 5 槽、每轮默认 1 次、首轮不再减免（BATON_06PD：所有蓝图自第 1 轮按基础费用实价扣费）；
    ///   · 蓝图身份 = 建筑稳定 id（复用已有建筑定义与费用映射）；
    ///   · 直接升星费用与所属蓝图新建基础费用相同：一律复用 <see cref="TryBaseCost"/>，
    ///     不维护第二份必须永远相等的正式费用（制作人 2026-12-17 拍板）。
    /// </summary>
    public sealed class BlueprintConfig
    {
        public bool Loaded;
        public int SlotCount = 5;
        public int UsesPerRound = 1;
        public int FirstRoundDiscount = 0;
        public readonly List<string> InitialLoadout = new List<string>();
        public readonly List<string> InitialOwned = new List<string>();
        public readonly Dictionary<string, int> Costs = new Dictionary<string, int>(StringComparer.Ordinal);

        public bool IsKnownBlueprint(string blueprintId)
        {
            return !string.IsNullOrEmpty(blueprintId) && Costs.ContainsKey(blueprintId);
        }

        public bool TryBaseCost(string blueprintId, out int cost)
        {
            if (IsKnownBlueprint(blueprintId))
            {
                cost = Costs[blueprintId];
                return cost >= 0;
            }
            cost = 0;
            return false;
        }

        /// <summary>直接升星费用：唯一真源 = 所属蓝图新建基础费用（同价规则，不另存字段）。</summary>
        public bool TryUpgradeCost(string blueprintId, out int cost)
        {
            return TryBaseCost(blueprintId, out cost);
        }

        public static BlueprintConfig FromDict(IDictionary<string, object> d, List<string> notes)
        {
            var cfg = new BlueprintConfig();
            if (d == null)
            {
                notes?.Add("缺少 blueprints（蓝图正式配置；旧夹具可无，正式数据必须有）");
                return cfg;
            }
            cfg.Loaded = true;
            cfg.SlotCount = JVal.Int(d, "slots", cfg.SlotCount);
            cfg.UsesPerRound = JVal.Int(d, "uses_per_round", cfg.UsesPerRound);
            cfg.FirstRoundDiscount = JVal.Int(d, "first_round_discount", cfg.FirstRoundDiscount);
            var loadout = JVal.StringArray(d, "initial_loadout");
            if (loadout != null) cfg.InitialLoadout.AddRange(loadout);
            var owned = JVal.StringArray(d, "initial_owned");
            if (owned != null) cfg.InitialOwned.AddRange(owned);
            var costs = JVal.Dict(d, "costs");
            if (costs != null)
            {
                foreach (var kv in costs)
                {
                    if (string.IsNullOrEmpty(kv.Key)) continue;
                    cfg.Costs[kv.Key] = JVal.ToInt(kv.Value, -1);
                }
            }
            return cfg;
        }

        public void Validate(PlanningConfig planning, List<string> errors)
        {
            if (!Loaded) return;
            if (SlotCount != 5) errors.Add($"blueprints.slots={SlotCount}，规格固定 5 槽");
            if (UsesPerRound < 1) errors.Add($"blueprints.uses_per_round={UsesPerRound} 必须 >= 1");
            if (FirstRoundDiscount < 0) errors.Add($"blueprints.first_round_discount={FirstRoundDiscount} 不能为负");
            if (InitialLoadout.Count != SlotCount)
                errors.Add($"blueprints.initial_loadout 必须正好 {SlotCount} 项（空槽用空串），现在是 {InitialLoadout.Count}");

            var seenSlots = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in InitialLoadout)
            {
                if (string.IsNullOrEmpty(id)) continue;
                if (!seenSlots.Add(id)) errors.Add($"blueprints.initial_loadout 重复装配：{id}");
                CheckBlueprintBuilding(planning, id, "initial_loadout", errors);
                if (!Costs.ContainsKey(id)) errors.Add($"blueprints.initial_loadout 的蓝图 {id} 缺基础费用");
            }

            var seenOwned = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in InitialOwned)
            {
                if (string.IsNullOrEmpty(id)) continue;
                if (!seenOwned.Add(id)) errors.Add($"blueprints.initial_owned 重复：{id}");
                CheckBlueprintBuilding(planning, id, "initial_owned", errors);
                if (!Costs.ContainsKey(id)) errors.Add($"blueprints.initial_owned 的蓝图 {id} 缺基础费用");
            }
            foreach (string id in seenSlots)
            {
                if (!seenOwned.Contains(id)) errors.Add($"blueprints.initial_loadout 含未拥有蓝图：{id}");
            }

            foreach (var kv in Costs)
            {
                CheckBlueprintBuilding(planning, kv.Key, "costs", errors);
                if (kv.Value < 0) errors.Add($"blueprints.costs.{kv.Key}={kv.Value} 不能为负");
            }
        }

        private static void CheckBlueprintBuilding(PlanningConfig planning, string id, string section, List<string> errors)
        {
            if (!planning.Buildings.TryGetValue(id, out BuildingDef def))
            {
                errors.Add($"blueprints.{section} 指向未定义建筑：{id}");
                return;
            }
            if (!def.Buildable) errors.Add($"blueprints.{section} 指向不可建造建筑：{id}");
        }
    }

    /// <summary>
    /// 远征级蓝图状态（拥有 + 五槽装配）。
    ///
    /// 生命周期与「建筑实体」「本轮使用次数」严格分开：
    ///   · 拥有 / 装配随 RunState 跨遭遇保留；新远征 = 新建 RunState 重置初始装配；
    ///   · 替换槽位不删除已拥有蓝图；不允许相同蓝图重复装配；
    ///   · 本类不记录每轮使用次数（那是 BoardSession 的轮次级账本）。
    /// </summary>
    public sealed class ExpeditionBlueprints
    {
        public readonly BlueprintConfig Config;
        private readonly List<string> _slots = new List<string>();
        private readonly List<string> _owned = new List<string>();

        public IReadOnlyList<string> Slots => _slots;
        public IReadOnlyList<string> Owned => _owned;

        private ExpeditionBlueprints(BlueprintConfig cfg)
        {
            Config = cfg ?? new BlueprintConfig();
        }

        /// <summary>新远征：按正式配置的初始拥有与初始装配建一份干净状态。</summary>
        public static ExpeditionBlueprints NewExpedition(BlueprintConfig cfg)
        {
            var state = new ExpeditionBlueprints(cfg);
            int slots = Math.Max(state.Config.SlotCount, 0);
            for (int i = 0; i < slots; i++)
            {
                string id = i < state.Config.InitialLoadout.Count ? state.Config.InitialLoadout[i] : "";
                state._slots.Add(id ?? "");
            }
            foreach (string id in state.Config.InitialOwned) state.AddOwnedInternal(id);
            foreach (string id in state._slots) state.AddOwnedInternal(id);
            return state;
        }

        public bool IsOwned(string blueprintId)
        {
            return !string.IsNullOrEmpty(blueprintId) && _owned.Contains(blueprintId);
        }

        public bool IsEquipped(string blueprintId) => SlotOf(blueprintId) >= 0;

        public int SlotOf(string blueprintId)
        {
            if (string.IsNullOrEmpty(blueprintId)) return -1;
            for (int i = 0; i < _slots.Count; i++)
            {
                if (string.Equals(_slots[i], blueprintId, StringComparison.Ordinal)) return i;
            }
            return -1;
        }

        /// <summary>最小拥有入口（未来宝箱/奖励只调它；本棒不做正式获得 UI）。</summary>
        public bool Grant(string blueprintId, out string reason)
        {
            if (!Config.IsKnownBlueprint(blueprintId))
            {
                reason = BlueprintReasons.UnknownBlueprint;
                return false;
            }
            AddOwnedInternal(blueprintId);
            reason = BlueprintReasons.Ok;
            return true;
        }

        public bool Grant(string blueprintId) => Grant(blueprintId, out _);

        /// <summary>装配到指定槽（会替换该槽原蓝图；原蓝图仍保留在拥有清单里）。</summary>
        public bool Equip(int slot, string blueprintId, out string reason)
        {
            if (slot < 0 || slot >= _slots.Count)
            {
                reason = BlueprintReasons.BadSlot;
                return false;
            }
            if (string.IsNullOrEmpty(blueprintId))
            {
                reason = BlueprintReasons.EmptySlot;
                return false;
            }
            if (!Config.IsKnownBlueprint(blueprintId))
            {
                reason = BlueprintReasons.UnknownBlueprint;
                return false;
            }
            if (!IsOwned(blueprintId))
            {
                reason = BlueprintReasons.NotOwned;
                return false;
            }
            if (SlotOf(blueprintId) >= 0)
            {
                reason = BlueprintReasons.Duplicate;
                return false;
            }
            _slots[slot] = blueprintId;
            reason = BlueprintReasons.Ok;
            return true;
        }

        public bool Equip(int slot, string blueprintId) => Equip(slot, blueprintId, out _);

        /// <summary>替换槽位（空串 = 清空该槽）；不会丢失任何已拥有蓝图。</summary>
        public bool Replace(int slot, string blueprintId, out string reason)
        {
            if (string.IsNullOrEmpty(blueprintId)) return Unequip(slot, out reason);
            return Equip(slot, blueprintId, out reason);
        }

        public bool Replace(int slot, string blueprintId) => Replace(slot, blueprintId, out _);

        public bool Unequip(int slot, out string reason)
        {
            if (slot < 0 || slot >= _slots.Count)
            {
                reason = BlueprintReasons.BadSlot;
                return false;
            }
            _slots[slot] = "";
            reason = BlueprintReasons.Ok;
            return true;
        }

        public bool Unequip(int slot) => Unequip(slot, out _);

        public ExpeditionBlueprints Clone()
        {
            var copy = new ExpeditionBlueprints(Config);
            copy._slots.AddRange(_slots);
            copy._owned.AddRange(_owned);
            return copy;
        }

        private void AddOwnedInternal(string blueprintId)
        {
            if (string.IsNullOrEmpty(blueprintId)) return;
            if (_owned.Contains(blueprintId)) return;
            _owned.Add(blueprintId);
        }
    }

    /// <summary>蓝图命令预览（只读判定结果；字段覆盖蓝图身份/目标格/新建或升星/星级/费用/剩余机会/原因）。</summary>
    public sealed class BlueprintPreview
    {
        public string OpKind => !Valid ? "INVALID" : Action == "upgrade" ? "UPGRADE" : "BUILD";
        public bool Valid;
        public string Reason = BlueprintReasons.Ok;
        public string BlueprintId = "";
        public int Slot = -1;
        public int Tile;
        /// <summary>build = 新建；upgrade = 直接升星；空串 = 非法目标。</summary>
        public string Action = "";
        public int CurrentStar;
        public int ResultStar;
        public int BaseCostCp;
        public int Discount;
        public int CostCp;
        public int CpNow;
        public int CpAfter;
        public int UsesRemaining;
        public int UsesRemainingAfter;
        public bool FirstRound;

        public bool IsBuild => string.Equals(Action, "build", StringComparison.Ordinal);
        public bool IsUpgrade => string.Equals(Action, "upgrade", StringComparison.Ordinal);
    }

    /// <summary>蓝图命令正式执行结果（失败时零扣费/零扣次/零棋盘变化）。</summary>
    public sealed class BlueprintResult
    {
        public bool Ok;
        public string Reason = BlueprintReasons.Ok;
        public string BlueprintId = "";
        public int Tile;
        public string Action = "";
        public int CurrentStar;
        public int ResultStar;
        public int BaseCostCp;
        public int CostCp;
        public int UsesRemaining;
        public int CpAfter;
    }

    /// <summary>
    /// 常驻蓝图栏单槽的只读快照（CAMP_REFORGE_06B）：槽位 / 装配 / 当前真实费用（含首轮优惠）/
    /// 本轮剩余次数 / 可用性与原因。界面与探针只读这一份，不在 GDScript 里重推费用或次数。
    /// </summary>
    public sealed class BlueprintSlotInfo
    {
        public int Slot;
        public string BlueprintId = "";
        public bool Empty;
        public bool Owned;
        public bool Equipped;
        public int BaseCostCp;
        public int Discount;
        public int CostCp;
        public int UsesMax;
        public int UsesRemaining;
        public bool FirstRound;
        public bool Planning;
        public bool CanUse;
        public bool CanAfford;
        public int DiscountAmount => BaseCostCp - CostCp;
        public bool IsDiscounted => DiscountAmount > 0;
        public string Reason = BlueprintReasons.EmptySlot;
    }

    /// <summary>蓝图拖拽的合法目标集合（与 EvaluateBlueprint 同一口径：空格新建 / 同名未满星直接升星）。</summary>
    public sealed class BlueprintTargets
    {
        public readonly List<int> Empty = new List<int>();
        public readonly List<int> Upgrade = new List<int>();
        public bool Any => Empty.Count > 0 || Upgrade.Count > 0;
    }
}
