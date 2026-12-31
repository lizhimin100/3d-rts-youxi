using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 卡牌大类（2026-12-03 BATON_03A：**只剩三类**，由 JSON 的 `card_type` 驱动）。
    ///   · Strategy —— 策略：在带某个 tile_strategy 的格子上按 spawn_entries 产实体；
    ///                 产兵还是产塔由**兵种自己**（units.json 的 is_tower）决定，卡面不再分 attack/defense；
    ///   · Build    —— 建造：落到空格（或叠打同星同名建筑），Exhaust；
    ///   · General  —— 通用：必须显式挂一个已定义的效果；带 `lifecycle=power` 时是**永久词条**。
    /// 旧的 attack / defense / tactic / recruit / train / strategy 六个词已物理删除（2026-12-03），不留别名。
    /// </summary>
    public enum CardKind
    {
        Build = 0,
        Strategy = 1,
        General = 2,
    }

    /// <summary>
    /// `card_type` 字符串 ↔ <see cref="CardKind"/> 的唯一映射（三类，别处不许再写 switch）。
    /// </summary>
    public static class CardKinds
    {
        public const string Strategy = "strategy";
        public const string Build = "build";
        public const string General = "general";

        public static readonly string[] All = { Strategy, Build, General };

        public static bool IsValid(string t)
        {
            for (int i = 0; i < All.Length; i++)
                if (string.Equals(All[i], t, StringComparison.Ordinal)) return true;
            return false;
        }

        public static bool TryParse(string t, out CardKind kind)
        {
            kind = CardKind.Build;
            switch ((t ?? "").Trim())
            {
                case Strategy: kind = CardKind.Strategy; return true;
                case Build: kind = CardKind.Build; return true;
                case General: kind = CardKind.General; return true;
                default: return false;
            }
        }

        public static string NameOf(CardKind kind)
        {
            switch (kind)
            {
                case CardKind.Strategy: return Strategy;
                case CardKind.Build: return Build;
                case CardKind.General: return General;
                default: return "";
            }
        }

        /// <summary>是不是"按地块策略产实体（兵/塔）"的牌。</summary>
        public static bool SpawnsEntities(CardKind kind) => kind == CardKind.Strategy;
    }

    /// <summary>
    /// 一条产兵指令：`{ unit_id, count }`。
    /// 一张 attack/defense 卡可以有多条（混合编组），人数**只**由卡面决定，
    /// 星级由落点建筑决定，光环（粮食）只在每条的人口数上做加法。
    /// </summary>
    public sealed class SpawnEntry
    {
        public string UnitId = "";
        public int Count = 1;
    }

    /// <summary>
    /// 卡牌生命周期（唯一枚举，由 JSON 的 `lifecycle` 驱动）：
    ///   · normal              —— 打出后进弃牌堆，本轮结束洗回牌堆；
    ///   · exhaust             —— 打出即移出本局（建造牌）；
    ///   · power               —— 打出后常驻整场战役：效果跨轮生效，
    ///                            牌**不进弃牌堆、不进消耗堆、不洗回抽牌堆**（BATON_03A）；
    ///   · temp_free_this_turn —— 本轮免费且带特许落子权；没打出则在收牌时剥离免费标签。
    /// </summary>
    public static class CardLifecycles
    {
        public const string Normal = "normal";
        public const string Exhaust = "exhaust";
        public const string Power = "power";
        public const string TempFreeThisTurn = "temp_free_this_turn";

        public static bool IsValid(string v)
        {
            return v == Normal || v == Exhaust || v == Power || v == TempFreeThisTurn;
        }
    }

    /// <summary>
    /// 建筑大类。规则只认 kind，不认具体 id：
    ///   · Producer：征召牌产兵的落点（tag 再细分步兵/远程）；
    ///   · Economy：规划期产 CP；
    ///   · Support：光环（空间邻接/跨格加成）；
    ///   · Defense：战斗场景投射实体塔。
    /// </summary>
    public static class BuildingKinds
    {
        public const string Keep = "keep";
        public const string Producer = "producer";
        public const string Economy = "economy";
        public const string Support = "support";
        public const string Defense = "defense";

        public static bool IsValid(string kind)
        {
            return kind == Keep || kind == Producer || kind == Economy || kind == Support || kind == Defense;
        }
    }

    /// <summary>
    /// 策略的触发方式（BATON_9 统一策略总线）：
    ///   · `active`  —— 主动：必须打出匹配的策略牌才发动（征募 / 工事）；
    ///   · `passive` —— 被动：自动持续生效（粮食给养 / 地面军团 / 箭术专精）。
    /// 旧「光环（Aura）」概念已物理删除：被动策略就是唯一的光环实现。
    /// </summary>
    public static class StrategyTriggerModes
    {
        public const string Active = "active";
        public const string Passive = "passive";

        public static bool IsValid(string v) => v == Active || v == Passive;
    }

    /// <summary>
    /// 策略对象（作用域）。**只认棋盘二维方向**，与 AxisMask 同源，禁止用一维序号 ±1 推邻。
    /// </summary>
    public static class StrategyScopes
    {
        public const string Self = "self";
        /// <summary>BATON_09A：self 的等价别名（D4 列表写作 self_only，两者解析结果一致）。</summary>
        public const string SelfOnly = "self_only";
        public const string VerticalNeighbors = "vertical_neighbors";
        public const string HorizontalNeighbors = "horizontal_neighbors";
        /// <summary>跨行错位相邻（九格棋盘 A 排与错开半格的 B 排之间；仅对面一排的直接邻居，不含同排左右）。</summary>
        public const string CrossNeighbors = "cross_neighbors";
        /// <summary>整行（含本格；05B 起无正式策略挂载，语义独立保留）。</summary>
        public const string SameRow = "same_row";
        /// <summary>同排紧邻单格、左优先（农场 / 铁匠铺 R1 铁律：必填 target_capability）。</summary>
        public const string SameRowAdjacent = "same_row_adjacent";
        /// <summary>同排紧邻左右两格（不含本格）；填 target_capability 时按能力筛，留空则覆盖左右全部已激活格。</summary>
        public const string SameRowBothAdjacent = "same_row_both_adjacent";
        /// <summary>自身 + 同排左紧邻 + 同排右紧邻（BATON_09A 伐木场【伐木】：不含 target_capability 限制，覆盖空格）。</summary>
        public const string SelfAndSameRowBothAdjacent = "self_and_same_row_both_adjacent";
        /// <summary>同排最左合法目标格（不含本格，取 1 格；target_capability 可空 = 任意已激活格）。</summary>
        public const string SameRowLeftmost = "same_row_leftmost";
        /// <summary>同排最右合法目标格（不含本格，取 1 格；target_capability 可空 = 任意已激活格）。</summary>
        public const string SameRowRightmost = "same_row_rightmost";
        /// <summary>同排全部合法目标格（不含本格；与含本格的旧 same_row 区分）。</summary>
        public const string SameRowAll = "same_row_all";
        /// <summary>玩家显式指定的目标格（主动建筑行动 / 指定格策略牌；targetTile 参数给出）。</summary>
        public const string TargetedTile = "targeted_tile";

        public static bool IsValid(string v)
        {
            return v == Self || v == SelfOnly ||
                   v == VerticalNeighbors || v == HorizontalNeighbors ||
                   v == CrossNeighbors || v == SameRow ||
                   v == SameRowAdjacent || v == SameRowBothAdjacent ||
                   v == SelfAndSameRowBothAdjacent ||
                   v == SameRowLeftmost || v == SameRowRightmost || v == SameRowAll ||
                   v == TargetedTile;
        }

        /// <summary>05B 旧「同排紧邻」族（target_capability 必填的单格/双格）；不含新作用域。</summary>
        public static bool IsAdjacentScope(string v) => v == SameRowAdjacent || v == SameRowBothAdjacent;

        /// <summary>是否强制要求非空合法 target_capability（目前仅 same_row_adjacent 单格左优先）。</summary>
        public static bool RequiresTargetCapability(string v) => v == SameRowAdjacent;

        /// <summary>允许写 target_capability 做目标建筑筛选的作用域（留空 = 不按能力筛选）。</summary>
        public static bool AllowsTargetCapability(string v)
        {
            return v == SameRowAdjacent || v == SameRowBothAdjacent ||
                   v == SelfAndSameRowBothAdjacent ||
                   v == SameRowLeftmost || v == SameRowRightmost || v == SameRowAll ||
                   v == CrossNeighbors || v == TargetedTile;
        }

        /// <summary>作用域 → 棋盘轴向（self / same_row / 精确作用域返回空，由 ScopeCells / ResolveTargets 处理）。</summary>
        public static string AxisOf(string scope)
        {
            switch (scope)
            {
                case VerticalNeighbors: return AxisNames.Vertical;
                case HorizontalNeighbors: return AxisNames.Horizontal;
                case CrossNeighbors: return AxisNames.Vertical;
                default: return "";
            }
        }
    }

    public static class BuildingCapabilities
    {
        /// <summary>合法产能建筑：至少有 1 条主动策略能按基础产量产出已启用单位。</summary>
        public const string Producer = "producer";
        /// <summary>可征募：挂载主动策略 recruit 且有基础产量（农场给养的目标）。</summary>
        public const string Recruit = "recruit";
        /// <summary>可训练进攻士兵：主动策略的基础产量里含非塔已启用兵种（铁匠铺装备的目标）。</summary>
        public const string Troops = "troops";
        /// <summary>可工事：主动策略的基础产量能产出防御塔（哨塔自身；临时工事走同名字符串的授予）。</summary>
        public const string Fortify = "fortify";

        public static readonly string[] TargetFilters = { Producer, Recruit, Troops, Fortify };

        public static bool IsValidTargetFilter(string c)
        {
            for (int i = 0; i < TargetFilters.Length; i++)
                if (string.Equals(TargetFilters[i], c, StringComparison.Ordinal)) return true;
            return false;
        }
    }

    /// <summary>被动策略作用到哪些单位（BATON_12）：troops = 只给训练出的兵，towers = 只给防御塔。</summary>
    public static class StrategyUnitFilters
    {
        public const string All = "all";
        public const string Troops = "troops";
        public const string Towers = "towers";

        public static bool IsValid(string v) => v == All || v == Troops || v == Towers;
    }

    /// <summary>策略效果的原子操作（唯一词表）。</summary>
    public static class StrategyOps
    {
        /// <summary>额外生成指定兵种（bonus_spawn：unit_id + count）。</summary>
        public const string BonusSpawn = "bonus_spawn";
        /// <summary>本格每次部署的每个兵种条目 +count 人（bonus_spawn_count）。</summary>
        public const string BonusSpawnCount = "bonus_spawn_count";
        /// <summary>
        /// 外部追加（CAMP_REFORGE_05A）：**固定兵种 + 固定人数**，一次正式征募响应一次。
        /// 与 `bonus_spawn_count` 的区别：它不往任何已有结果上加人数，也不会把骑士/弩手/塔变多 ——
        /// 农场给养就是这条（1★/2★/3★ = 2/3/4 名步兵）。
        /// </summary>
        public const string ExternalAdd = "external_add";
        /// <summary>
        /// 授予临时能力（CAMP_REFORGE_05B）：给目标格记一条「可执行某条主动命令」的临时资格，
        /// 三档值 = 该命令按来源星级给出的基础产量档位（例如伐木场授予临时工事 1/2/3 座简易哨塔）。
        /// 只是资格与档位，不额外给行动、不写进建筑基础定义。
        /// </summary>
        public const string GrantCapability = "grant_capability";
        /// <summary>给本格产出的单位挂状态（grant_unit_buff：status_id + stacks）。</summary>
        public const string GrantUnitBuff = "grant_unit_buff";
        /// <summary>本格产出的远程单位额外射程（range_add）。</summary>
        public const string RangeAdd = "range_add";
        /// <summary>规划开始：CP 上限 +count，并立刻回 count 点 CP（城镇大厅「指挥所」）。</summary>
        public const string CpBonus = "cp_bonus";
        /// <summary>规划开始：每轮额外抽 count 张（城镇大厅 2★/3★）。</summary>
        public const string DrawBonus = "draw_bonus";

        public static bool IsValid(string op)
        {
            return op == BonusSpawn || op == BonusSpawnCount || op == GrantUnitBuff ||
                   op == RangeAdd || op == CpBonus || op == DrawBonus || op == ExternalAdd ||
                   op == GrantCapability;
        }
    }

    /// <summary>
    /// 一条策略效果（`planning.json › tile_strategies.entries[].effects[]` 的一行）。
    /// **绝不写死"只能加兵"**：任何新组合都是数据，引擎只认识这几个原子操作。
    /// </summary>
    public sealed class StrategyEffect
    {
        public string Op = "";
        public string UnitId = "";
        public int Count;
        public string StatusId = "";
        public int Stacks = 1;
        public double RangeAdd;
        /// <summary>CAMP_REFORGE_05B：`grant_capability` 授予的能力名（= 被授予的主动策略 id，例如 fortify）。</summary>
        public string Capability = "";
        /// <summary>可选：把这次加成同时记进旧 HUD 的「格子层」读数（如粮食给养 → layer=food）。</summary>
        public string Layer = "";
        /// <summary>
        /// 2026-12-08 BATON_B：**显式 1★/2★/3★ 三档值**（长度 3）。
        /// 非空时按建筑星级取值，覆盖 Count / Stacks / RangeAdd 里的标量 ——
        /// 这就是"独立三档"的唯一真源，代码里不再做任何线性乘法。
        /// 0 = 该星级不生效（用于"2★ 才多送一条状态"这类阶梯）。
        /// </summary>
        public double[] StarValues;

        public bool HasStarValues => StarValues != null && StarValues.Length == 3;

        /// <summary>某星级下这一档的原始值（没有三档表时回落标量）。</summary>
        public double ValueOf(int star)
        {
            if (!HasStarValues) return ScalarValue;
            int i = Math.Clamp(star, 1, 3) - 1;
            return StarValues[i];
        }

        /// <summary>标量字段（按 op 选 Count / Stacks / RangeAdd）。</summary>
        public double ScalarValue
        {
            get
            {
                switch (Op)
                {
                    case StrategyOps.GrantUnitBuff: return Stacks;
                    case StrategyOps.RangeAdd: return RangeAdd;
                    default: return Count;
                }
            }
        }

        /// <summary>该星级是否真的产生效果（三档值为 0 = 这一档不挂这条效果）。</summary>
        public bool ActiveAt(int star) => !HasStarValues || Math.Abs(ValueOf(star)) > 1e-9;

        /// <summary>把三档值解析成一条"该星级可直接执行"的效果副本（不改原对象）。</summary>
        public StrategyEffect ResolvedFor(int star)
        {
            if (!HasStarValues) return this;
            var copy = new StrategyEffect
            {
                Op = Op,
                UnitId = UnitId,
                Count = Count,
                StatusId = StatusId,
                Stacks = Stacks,
                RangeAdd = RangeAdd,
                Capability = Capability,
                Layer = Layer,
                StarValues = StarValues,
            };
            double v = ValueOf(star);
            switch (Op)
            {
                case StrategyOps.GrantUnitBuff:
                    copy.Stacks = (int)Math.Round(v);
                    break;
                case StrategyOps.RangeAdd:
                    copy.RangeAdd = v;
                    break;
                default:
                    copy.Count = (int)Math.Round(v);
                    break;
            }
            return copy;
        }

        public bool IsValid(out string error)
        {
            error = "";
            if (!StrategyOps.IsValid(Op)) { error = $"op={Op} 非法"; return false; }
            if (StarValues != null && StarValues.Length != 3)
            {
                error = $"star_values 必须是 3 项（1★/2★/3★），现在是 {StarValues.Length} 项";
                return false;
            }
            if (HasStarValues)
            {
                for (int i = 0; i < 3; i++)
                {
                    if (StarValues[i] < 0.0) { error = $"star_values[{i + 1}★] 不能为负"; return false; }
                    if (StarValues[i] > 9999.0) { error = $"star_values[{i + 1}★] 过大"; return false; }
                }
            }
            switch (Op)
            {
                case StrategyOps.BonusSpawn:
                    if (string.IsNullOrEmpty(UnitId)) { error = "bonus_spawn 缺 unit_id"; return false; }
                    if (!HasStarValues && Count < 1) { error = "bonus_spawn 的 count 必须 ≥ 1"; return false; }
                    if (HasStarValues && StarValues[0] < 1.0 && StarValues[1] < 1.0 && StarValues[2] < 1.0)
                    { error = "bonus_spawn 的 star_values 不能三档全为 0"; return false; }
                    break;
                case StrategyOps.BonusSpawnCount:
                    if (!HasStarValues && Count == 0) { error = "bonus_spawn_count 的 count 不能为 0"; return false; }
                    if (HasStarValues && StarValues[0] == 0.0 && StarValues[1] == 0.0 && StarValues[2] == 0.0)
                    { error = "bonus_spawn_count 的 star_values 不能三档全为 0"; return false; }
                    break;
                case StrategyOps.ExternalAdd:
                    if (string.IsNullOrEmpty(UnitId)) { error = "external_add 缺 unit_id"; return false; }
                    if (!HasStarValues && Count < 1) { error = "external_add 的 count 必须 ≥ 1"; return false; }
                    if (HasStarValues && StarValues[0] < 1.0 && StarValues[1] < 1.0 && StarValues[2] < 1.0)
                    { error = "external_add 的 star_values 不能三档全为 0"; return false; }
                    break;
                case StrategyOps.GrantCapability:
                    if (string.IsNullOrEmpty(Capability)) { error = "grant_capability 缺 capability"; return false; }
                    if (string.IsNullOrEmpty(UnitId)) { error = "grant_capability 缺 unit_id"; return false; }
                    if (!HasStarValues && Count < 1) { error = "grant_capability 的 count 必须 ≥ 1"; return false; }
                    if (HasStarValues && StarValues[0] < 1.0 && StarValues[1] < 1.0 && StarValues[2] < 1.0)
                    { error = "grant_capability 的 star_values 不能三档全为 0"; return false; }
                    break;
                case StrategyOps.GrantUnitBuff:
                    if (string.IsNullOrEmpty(StatusId)) { error = "grant_unit_buff 缺 status_id"; return false; }
                    if (!HasStarValues && Stacks < 1) { error = "grant_unit_buff 的 stacks 必须 ≥ 1"; return false; }
                    if (HasStarValues && StarValues[0] < 1.0 && StarValues[1] < 1.0 && StarValues[2] < 1.0)
                    { error = "grant_unit_buff 的 star_values 不能三档全为 0"; return false; }
                    break;
                case StrategyOps.RangeAdd:
                    if (!HasStarValues && Math.Abs(RangeAdd) < 1e-9) { error = "range_add 不能为 0"; return false; }
                    if (HasStarValues && Math.Abs(StarValues[0]) < 1e-9 && Math.Abs(StarValues[1]) < 1e-9
                        && Math.Abs(StarValues[2]) < 1e-9)
                    { error = "range_add 的 star_values 不能三档全为 0"; return false; }
                    break;
                case StrategyOps.CpBonus:
                case StrategyOps.DrawBonus:
                    if (!HasStarValues && Count < 1) { error = $"{Op} 的 count 必须 ≥ 1"; return false; }
                    if (HasStarValues && StarValues[0] < 1.0 && StarValues[1] < 1.0 && StarValues[2] < 1.0)
                    { error = $"{Op} 的 star_values 不能三档全为 0"; return false; }
                    break;
            }
            return true;
        }
    }

    /// <summary>被动策略记到格子上的账：额外兵种 / 数量加成 / 单位状态 / 射程。</summary>
    public sealed class StrategyBonusSpawn
    {
        public string UnitId = "";
        public int Count = 1;
    }

    public sealed class StrategyUnitBuff
    {
        public string StatusId = "";
        public int Stacks = 1;
    }

    /// <summary>经济建筑：每次规划开始额外产 CP。</summary>
    public sealed class BuildingEconomy
    {
        public int[] CpPerPlanning = { 0, 0, 0 };

        public int CpOf(int star)
        {
            if (CpPerPlanning == null || CpPerPlanning.Length == 0) return 0;
            int i = star - 1;
            if (i < 0) i = 0;
            if (i >= CpPerPlanning.Length) i = CpPerPlanning.Length - 1;
            return CpPerPlanning[i] > 0 ? CpPerPlanning[i] : 0;
        }
    }

    /// <summary>
    /// 建筑格授予的**地块策略**（三权分立里的第三权）：
    /// 卡只写"我需要哪条策略"，建筑只写"我提供哪条策略"，两边在
    /// <see cref="BoardSession.CheckTarget"/> 里对撞 —— 代码里没有 `if (buildingId == ...)`。
    /// </summary>
    public static class TileStrategies
    {
        /// <summary>通用征募：所有产能建筑共同挂载，任何训练牌都能落在它上面。</summary>
        public const string Recruit = "recruit";
        /// <summary>工事：哨塔挂载，立塔策略牌的落点。</summary>
        public const string Fortify = "fortify";
        /// <summary>粮食给养（被动，正上/正下格）。</summary>
        public const string GrainSupply = "grain_supply";
        /// <summary>地面军团（被动，本格每次训练额外产步兵）。</summary>
        public const string GroundLegion = "ground_legion";
        /// <summary>箭术专精（被动，本格每次训练额外产弩手）。</summary>
        public const string ArcheryMastery = "archery_mastery";
    }

    /// <summary>
    /// BATON_09A D4 建筑主动行动定义（planning.json › buildings[].active_actions[] 的一行）：
    /// 建筑有 ≥1 剩余行动时可对合法目标格发动，消耗 1 次建筑行动并生成一个 TileStrategyInstance。
    /// </summary>
    public sealed class BuildingActiveActionDef
    {
        public string Id = "";
        /// <summary>授予的地块策略 id（必须存在于 tile_strategies.entries）。</summary>
        public string StrategyId = "";
        /// <summary>合法目标作用域（targeted_tile / self / cross_neighbors / same_row_* 等，走 TriggerBus.ResolveTargets）。</summary>
        public string TargetScope = StrategyScopes.TargetedTile;
        /// <summary>可选目标建筑能力筛选（留空 = 不限能力）。</summary>
        public string TargetCapability = "";
        /// <summary>授予实例的星级档：0 = 跟随发动建筑星级；1..3 = 固定档位。</summary>
        public int GrantStar;
        /// <summary>授予实例持续轮数：0 = 本场常驻（TurnsRemaining=null）；>0 = 轮数。</summary>
        public int GrantTurns;
        /// <summary>授予实例可用次数：0 = 不限次数（UsesRemaining=null）；>0 = 次数。</summary>
        public int GrantUses;
        public string Label = "";

        public BuildingActiveActionDef Clone() => new BuildingActiveActionDef
        {
            Id = Id,
            StrategyId = StrategyId,
            TargetScope = TargetScope,
            TargetCapability = TargetCapability,
            GrantStar = GrantStar,
            GrantTurns = GrantTurns,
            GrantUses = GrantUses,
            Label = Label,
        };
    }

    public sealed class BuildingDef
    {
        public string Id = "";
        public string DisplayName = "";
        /// <summary>keep / producer / economy / support / defense（<see cref="BuildingKinds"/>）。</summary>
        public string Kind = "";
        /// <summary>大类下的细分：base / farm / infantry / ranged / economy / forge / tower。</summary>
        public string Tag = "";
        /// <summary>
        /// 本建筑挂载的**全部策略**（主动 + 被动），唯一真源（BATON_9）。
        /// 旧 `tile_strategy` / `grants` / `effects` 三套字段已物理删除。
        /// </summary>
        public readonly List<string> Strategies = new List<string>();
        /// <summary>其中的主动策略 id（解析时从 <see cref="Strategies"/> 派生，只读）。</summary>
        public readonly List<string> ActiveStrategies = new List<string>();
        /// <summary>
        /// 第一条主动策略 id（格子详情 / 工作台的要位显示用）。
        /// **不是第二份真源**：解析时由 <see cref="Strategies"/> + 策略表派生；没有主动策略 = ""。
        /// </summary>
        public string TileStrategy = "";
        public double Armor;
        public int ArmorType;
        public double Hp;
        public bool Buildable;
        /// <summary>
        /// BATON_09A D4：建筑声明的主动行动（可选；不进入手牌/策略牌 required_tile_strategy 系统）。
        /// 每次执行消耗本建筑 1 次行动，按 target_scope 解析合法目标格并授予一个地块策略实例。
        /// </summary>
        public readonly List<BuildingActiveActionDef> ActiveActions = new List<BuildingActiveActionDef>();

        public BuildingEconomy Economy;

        /// <summary>
        /// CAMP_REFORGE_05A：本建筑的**基础产量**（`base_production[]`，每座建筑按主动命令各一条）。
        /// 口径：建筑决定基础生产内容，卡牌只决定"这次怎么产"。解析与校验见
        /// <see cref="PlanningConfig.Validate"/>；读数只经 <see cref="BaseProductionFor"/>。
        /// </summary>
        public readonly List<BuildingBaseProduction> BaseProduction = new List<BuildingBaseProduction>();

        /// <summary>某条主动命令（tile strategy id）在本建筑上的基础产量；没有 = null（不可按该命令生产）。</summary>
        public BuildingBaseProduction BaseProductionFor(string command)
        {
            if (string.IsNullOrEmpty(command)) return null;
            for (int i = 0; i < BaseProduction.Count; i++)
            {
                BuildingBaseProduction row = BaseProduction[i];
                if (row != null && string.Equals(row.Command, command, StringComparison.Ordinal)) return row;
            }
            return null;
        }

        /// <summary>
        /// CAMP_REFORGE_05B：建筑的**固有正式能力**（<see cref="BuildingCapabilities"/>），
        /// 装载时由「主动策略 + base_production + 兵种定义」派生，只读。
        /// 临时授予的能力不进这里（不落基础定义、不参与资格递归）。
        /// </summary>
        public readonly HashSet<string> Capabilities = new HashSet<string>(StringComparer.Ordinal);

        public bool HasCapability(string capability)
        {
            return !string.IsNullOrEmpty(capability) && Capabilities.Contains(capability);
        }

        /// <summary>本建筑是否挂载了某条主动策略（策略牌落点判定的唯一入口）。</summary>
        public bool HasTileStrategy(string strategy)
        {
            if (string.IsNullOrEmpty(strategy)) return false;
            for (int i = 0; i < ActiveStrategies.Count; i++)
                if (string.Equals(ActiveStrategies[i], strategy, StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>本建筑是否挂载了某条策略（主动/被动都算）。</summary>
        public bool HasStrategy(string strategy)
        {
            if (string.IsNullOrEmpty(strategy)) return false;
            for (int i = 0; i < Strategies.Count; i++)
                if (string.Equals(Strategies[i], strategy, StringComparison.Ordinal)) return true;
            return false;
        }
    }

    public sealed class CardDef
    {
        public string Id = "";
        public string DisplayName = "";
        /// <summary>
        /// 卡名的 i18n key（`card.&lt;id&gt;`）。BATON_12 起新卡只写 key，
        /// `display_name` 只作编辑器兜底 —— 玩家看到的标题一律走 ui.csv。
        /// </summary>
        public string NameKey = "";
        /// <summary>卡面正文 i18n key（`card.&lt;id&gt;.desc`）。</summary>
        public string DescKey = "";
        /// <summary>悬停补充 i18n key（`card.&lt;id&gt;.tip`）。</summary>
        public string TipKey = "";
        /// <summary>稀有度：common / uncommon / rare（<see cref="CardRarities"/>）。</summary>
        public string Rarity = CardRarities.Common;
        public CardKind Kind;
        /// <summary>原始 card_type 串（strategy/build/general），给 UI 与自检看。</summary>
        public string CardType = "";
        /// <summary>normal / exhaust / power / temp_free_this_turn。</summary>
        public string Lifecycle = CardLifecycles.Normal;
        public string Building = "";
        /// <summary>strategy 卡的落点要求：必须与格子建筑的 <see cref="BuildingDef.TileStrategy"/> 相同。</summary>
        public string RequiredTileStrategy = "";
        /// <summary>
        /// strategy 卡的产出清单（唯一真源）：每条 = 一个兵种 + 数量。
        /// 一张牌可以混编（例如 2 步兵 + 1 弩兵），人数不做任何压缩。
        /// </summary>
        public readonly List<SpawnEntry> SpawnEntries = new List<SpawnEntry>();

        /// <summary>
        /// CAMP_REFORGE_05A：生产命令（`production`）。
        ///   · 缺省（null）= 旧卡：`spawn_entries` 当"完整转换"读，人数一个不改；
        ///   · 有值 = 按 <see cref="CardProductionDef.Mode"/> 决定本次生产方式（base / convert / replace / add）。
        /// 卡面**不许**再写死"训练固定 N 名步兵 / 立固定 N 座塔"，人数由落点建筑给。
        /// </summary>
        public CardProductionDef Production;

        /// <summary>这张牌有没有显式生产命令（没有 = 旧 spawn_entries 完整转换口径）。</summary>
        public bool HasProduction => Production != null && Production.Present;

        /// <summary>本次出牌的生产方式（唯一读取口；旧卡回落完整转换）。</summary>
        public string ProductionModeOf(bool upgraded)
        {
            CardProductionDef p = ProductionOf(upgraded);
            if (p != null && p.Present) return p.Mode;
            return ProductionModes.Convert;
        }

        /// <summary>本次出牌的命令级产出条目（旧卡回落 `spawn_entries`）。</summary>
        public IReadOnlyList<ProductionEntry> ProductionEntriesOf(bool upgraded)
        {
            CardProductionDef p = ProductionOf(upgraded);
            if (p != null && p.Present) return p.Entries;
            return LegacyEntriesOf(upgraded);
        }

        private CardProductionDef ProductionOf(bool upgraded)
        {
            if (upgraded && HasUpgrade && Upgrade.Production != null && Upgrade.Production.Present)
                return Upgrade.Production;
            return Production;
        }

        /// <summary>旧口径：`spawn_entries` 逐条当作"完整转换"的目标（人数与旧数据完全一致）。</summary>
        private IReadOnlyList<ProductionEntry> LegacyEntriesOf(bool upgraded)
        {
            IReadOnlyList<SpawnEntry> src = SpawnEntriesOf(upgraded);
            if (src.Count == 0) return Array.Empty<ProductionEntry>();
            var list = new List<ProductionEntry>(src.Count);
            for (int i = 0; i < src.Count; i++)
                list.Add(new ProductionEntry { UnitId = src[i].UnitId, Count = src[i].Count, Star = 0 });
            return list;
        }

        /// <summary>卡面与命令里出现过的全部兵种（落点判定 / 塔兵分流校验读它）。</summary>
        public void CollectUnitIds(List<string> into, bool upgraded)
        {
            if (into == null) return;
            IReadOnlyList<SpawnEntry> spawn = SpawnEntriesOf(upgraded);
            for (int i = 0; i < spawn.Count; i++) into.Add(spawn[i].UnitId);
            CardProductionDef p = ProductionOf(upgraded);
            if (p != null && p.Present)
            {
                for (int i = 0; i < p.Entries.Count; i++) into.Add(p.Entries[i].UnitId);
            }
        }

        /// <summary>
        /// 这张 strategy 卡产出的是不是**防御塔**（由 units.json 的 `is_tower` 决定，载入时算好）。
        /// 卡面不再用 attack/defense 区分兵与塔 —— 三类卡里只有 strategy，塔/兵是兵种自己的属性。
        /// </summary>
        public bool TowerCard;

        /// <summary>卡面总人数 = spawn_entries 的 count 之和（不含光环层数）。</summary>
        public int Units
        {
            get
            {
                int n = 0;
                for (int i = 0; i < SpawnEntries.Count; i++) n += Math.Max(SpawnEntries[i].Count, 0);
                return n;
            }
        }

        /// <summary>第一条产出的兵种（UI 图标/文案的默认值；混合编组时只作代表）。</summary>
        public string Unit => SpawnEntries.Count > 0 ? SpawnEntries[0].UnitId : "";

        /// <summary>
        /// 拖拽出牌的目标模式（<see cref="CardTargetModes"/>）。**必填**，缺了就报错：
        /// 界面按它决定走"轨道 A（拖出判定线）"还是"轨道 B（贝塞尔瞄准格子）"。
        /// </summary>
        public string TargetMode = "";
        /// <summary>
        /// 本轮免费牌（三合一产物）生效时的目标模式覆盖；空 = 沿用 <see cref="TargetMode"/>。
        /// 2026-12-04 BATON_3 起建造牌两种情形都是 `empty_build_tile`（空格新建 / 同名同星叠打）。
        /// </summary>
        public string TargetModeFree = "";
        /// <summary>general 卡指向 strategies 表的条目 id（power 词条也走同一张表）。</summary>
        public string Effect = "";
        public int CostCp;
        /// <summary>
        /// 建造牌自带的建筑星级（BATON_9，默认 1★；未来营火/锻造升级后可为 2★）。
        /// 落空格 → 直接建这个星级；落同名未满建筑 → **星级相加** min(3, tile + card)。
        /// </summary>
        public int BuildingStar = 1;
        /// <summary>卡组里的副本数（一张卡 = 几张牌；0 = 只存在于奖励池，不进初始牌堆）。</summary>
        public int Count = 1;
        /// <summary>
        /// BATON_09A D1：是否属于「现役营地建筑牌」（默认 true）。
        /// false = 已从现役营地建筑牌与宝箱三选一池退役，但定义保留供显式测试夹具/显式授予使用。
        /// </summary>
        public bool CampActive = true;

        /// <summary>
        /// 永久牌（BATON_12「融入棋盘」）：打出后移出本场循环、挂棋盘常驻徽标。
        /// 数据上必须同时 `lifecycle=power`（效果走常驻修饰器），校验层卡死。
        /// </summary>
        public bool Permanent;
        /// <summary>
        /// 打出自带废除："" / random（随机废除 1 张其他手牌）/ choose（玩家指定 1 张）。
        /// 坚毅 = random，坚毅+ = choose。
        /// </summary>
        public string Abolish = "";
        /// <summary>通用牌的原子效果（唯一数值载荷，见 <see cref="CardEffectOps"/>）。</summary>
        public readonly List<CardEffectOp> Ops = new List<CardEffectOp>();
        /// <summary>锻造 `+` 的覆盖字段（数据就绪，第 13 棒营火锻造消费）。</summary>
        public CardUpgradeDef Upgrade;
        /// <summary>
        /// 状态牌（BATON_12「黏液」）：由敌方行动塞进弃牌堆，**不进任何奖励池**、不进初始牌堆。
        /// </summary>
        public bool StatusCard;

        /// <summary>
        /// 不可打出（BATON_F 诅咒）：占手牌、不花 CP；<see cref="BoardSession.CheckTarget"/> 直接拒绝。
        /// 诅咒只能靠事件塞入、靠商店付费移除，不进任何奖励池。
        /// </summary>
        public bool Unplayable;

        /// <summary>诅咒标记（不进奖励池、不可附魔；事件 `add_curse` 只接受这一类）。</summary>
        public bool Curse;

        /// <summary>BATON_08「虚无」：结束规划时若仍在手牌，移入消耗堆（不放回手牌/弃牌堆）。</summary>
        public bool Ethereal;
        /// <summary>BATON_08「保留」：全局 retain_unused_normal_cards=false 时仍留在手牌。</summary>
        public bool Retain;

        /// <summary>回合结束仍在手牌时的惩罚类型："" / lose_hp / draw_penalty。</summary>
        public string CurseHandEndMode = "";
        /// <summary>惩罚数值（lose_hp = 失血点；draw_penalty = 下回合少抽张数）。</summary>
        public int CurseHandEndValue;

        public bool HasCurseHandEnd => !string.IsNullOrEmpty(CurseHandEndMode) && CurseHandEndValue > 0;

        public bool HasUpgrade => Upgrade != null && Upgrade.Present;

        /// <summary>Exhaust 由 lifecycle 派生（数据只有一处真源）。</summary>
        public bool Exhaust => Lifecycle == CardLifecycles.Exhaust;
        /// <summary>永久词条（power）：打出后跨轮常驻，且不进入任何牌堆区。</summary>
        public bool IsPower => Lifecycle == CardLifecycles.Power || Permanent;
        /// <summary>本轮免费牌（三合一的产物）。</summary>
        public bool TempFree => Lifecycle == CardLifecycles.TempFreeThisTurn;
        /// <summary>是不是"按地块策略产实体"的牌（strategy）。</summary>
        public bool SpawnsEntities => CardKinds.SpawnsEntities(Kind);

        // ---- 升级覆盖的唯一读取口（BATON_12）：任何地方都不许自己写 if (upgraded) ----
        public string NameKeyOf(bool upgraded) =>
            upgraded && HasUpgrade && !string.IsNullOrEmpty(Upgrade.NameKey) ? Upgrade.NameKey : NameKey;

        public string DescKeyOf(bool upgraded) =>
            upgraded && HasUpgrade && !string.IsNullOrEmpty(Upgrade.DescKey) ? Upgrade.DescKey : DescKey;

        public int CostCpOf(bool upgraded) =>
            upgraded && HasUpgrade && Upgrade.CostCp >= 0 ? Upgrade.CostCp : CostCp;

        public int BuildingStarOf(bool upgraded) =>
            upgraded && HasUpgrade && Upgrade.BuildingStar >= 1 ? Upgrade.BuildingStar : BuildingStar;

        public string AbolishOf(bool upgraded) =>
            upgraded && HasUpgrade && !string.IsNullOrEmpty(Upgrade.Abolish) ? Upgrade.Abolish : Abolish;

        public IReadOnlyList<SpawnEntry> SpawnEntriesOf(bool upgraded) =>
            upgraded && HasUpgrade && Upgrade.SpawnEntries.Count > 0 ? Upgrade.SpawnEntries : SpawnEntries;

        /// <summary>
        /// 这张牌当前版本的第一项产出兵种（BATON_05B）：`production.entries[0]`（含铸造覆盖），
        /// 旧 `spawn_entries` 兜底；`mode=base` 的通用命令（没有 entries）返回 ""，由落点建筑决定。
        /// </summary>
        public string PrimaryUnitIdOf(bool upgraded)
        {
            IReadOnlyList<ProductionEntry> entries = ProductionEntriesOf(upgraded);
            return entries.Count > 0 ? entries[0].UnitId : "";
        }

        public IReadOnlyList<CardEffectOp> OpsOf(bool upgraded) =>
            upgraded && HasUpgrade && Upgrade.Ops.Count > 0 ? Upgrade.Ops : Ops;

        public string RarityOf(bool upgraded) =>
            upgraded && HasUpgrade && !string.IsNullOrEmpty(Upgrade.Rarity) ? Upgrade.Rarity : Rarity;
    }

    public sealed class StrategyDef
    {
        public string Id = "";
        public string DisplayName = "";
        public double MoveMult = 1.0;
        public double ArmorMult = 1.0;
        public double CritAdd;
        /// <summary>本回合征召牌产出数量的倍率（只乘在征召牌上，不跨回合）。</summary>
        public double TrainCountMult = 1.0;
    }

    /// <summary>
    /// 字面星级档位表的一行（role → unit + 三个星级的 hp/atk/armor）。
    /// 它不是第二份规则：<see cref="PlanningConfig.Validate"/> 会逐项核对它等于
    /// `round(units.json 基础值 × star_tiers.*_mult)`，对不上直接打红。
    /// </summary>
    public sealed class StarTierRow
    {
        public string Role = "";
        public string UnitId = "";
        public int[] Hp = new int[3];
        public int[] Attack = new int[3];
        public double[] Armor = new double[3];
        /// <summary>
        /// 本行专属的攻击曲线（可选，null = 用 star_tiers.attack_mult 全局曲线）。
        /// 给"基础攻击只有 1"的塔留一条能严格递增的档位（1 → 2 → 3），
        /// 同时保持"字面表 == round(base × 曲线)"这条唯一不变式。
        /// </summary>
        public double[] AttackMult;
    }

    /// <summary>
    /// 地块策略定义（JSON 的 tile_strategies.entries[]）—— **统一策略总线**（BATON_9）。
    ///
    /// 一条策略 = 策略对象（target_scope）+ 触发方式（trigger_mode）+ 策略效果（effects）：
    ///   · active：卡牌带着 `required_tile_strategy` 打到本格才发动（征募 / 工事）；
    ///   · passive：自动把 effects 记到目标格的账本上（粮食给养 / 地面军团 / 箭术专精）。
    /// </summary>
    public sealed class TileStrategyDef
    {
        public string Id = "";
        public string Label = "";
        /// <summary>active / passive（<see cref="StrategyTriggerModes"/>）。</summary>
        public string TriggerMode = StrategyTriggerModes.Active;
        /// <summary>self / vertical_neighbors / horizontal_neighbors / cross_neighbors / same_row / same_row_adjacent。</summary>
        public string TargetScope = StrategyScopes.Self;
        /// <summary>
        /// CAMP_REFORGE_05B：`same_row_adjacent` 的合法目标能力筛选（<see cref="BuildingCapabilities"/>）。
        /// 必填于 same_row_adjacent，其余作用域留空。
        /// </summary>
        public string TargetCapability = "";
        /// <summary>被动策略的触发时机：on_train（本格每次训练）/ on_build / planning_end。</summary>
        public string TriggerEvent = TriggerBus.OnRecruit;
        /// <summary>接受哪些 card_type（主动策略用；被动策略为空）。</summary>
        public readonly List<string> CardTypes = new List<string>();
        /// <summary>允许产出的兵种 id；**空 = 不限制**（征募对所有训练牌开放）。</summary>
        public readonly List<string> UnitIds = new List<string>();
        /// <summary>格子详情/悬停卡的代表兵种（纯展示；不影响产出规则）。</summary>
        public string DisplayUnit = "";
        /// <summary>策略效果列表（原子操作；`effects_by_star` 缺省时的兜底）。</summary>
        public readonly List<StrategyEffect> Effects = new List<StrategyEffect>();
        /// <summary>
        /// 按建筑星级取的效果表（BATON_12，长度 3 = 1★/2★/3★）。
        /// 空 = 用 <see cref="Effects"/>；非空 = **完全替换**（每颗星自己一份完整清单）。
        /// 给粮食给养 / 地面军团 / 箭术专精 / 铁匠铺 / 伐木场 / 城镇大厅用。
        /// </summary>
        public readonly List<List<StrategyEffect>> EffectsByStar = new List<List<StrategyEffect>>();
        /// <summary>本策略作用到哪些单位：all / troops / towers（BATON_12）。</summary>
        public string TargetUnits = StrategyUnitFilters.All;
        /// <summary>
        /// BATON_09A：每轮首次正式征募触发（D3 顺序触发语义）。
        /// 仅被动策略可用；BoardSession.FormalRecruitsThisRound == 0 时才生效与就绪。
        /// </summary>
        public bool FirstPerRound;

        /// <summary>三档解析缓存（1★/2★/3★；配置装载后不可变，缓存安全）。</summary>
        private readonly List<StrategyEffect>[] _resolvedByStar = new List<StrategyEffect>[3];

        public bool IsActive => TriggerMode == StrategyTriggerModes.Active;
        public bool IsPassive => TriggerMode == StrategyTriggerModes.Passive;

        /// <summary>是否用了显式三档（`effects[].star_values`）。</summary>
        public bool HasStarValues
        {
            get
            {
                for (int i = 0; i < Effects.Count; i++)
                    if (Effects[i].HasStarValues) return true;
                return false;
            }
        }

        /// <summary>
        /// 某颗星生效的效果清单（唯一读取口）。
        ///   · `effects_by_star` 非空 → 旧口径，整份替换；
        ///   · 否则 `effects[]` 里带 `star_values` 的条目按星级解析（0 = 该档不生效）；
        ///   · 都没有 → 标量 `effects[]`。
        /// </summary>
        public IReadOnlyList<StrategyEffect> EffectsOf(int star)
        {
            if (EffectsByStar.Count > 0)
            {
                int i0 = Math.Clamp(star, 1, 3) - 1;
                if (i0 >= EffectsByStar.Count) i0 = EffectsByStar.Count - 1;
                return EffectsByStar[i0];
            }
            if (!HasStarValues) return Effects;
            int si = Math.Clamp(star, 1, 3) - 1;
            if (_resolvedByStar[si] == null)
            {
                var list = new List<StrategyEffect>();
                for (int i = 0; i < Effects.Count; i++)
                {
                    StrategyEffect e = Effects[i];
                    if (!e.ActiveAt(star)) continue;
                    list.Add(e.ResolvedFor(star));
                }
                _resolvedByStar[si] = list;
            }
            return _resolvedByStar[si];
        }

        /// <summary>允许产出某兵种（空 unit_ids = 全部允许）。</summary>
        public bool AllowsUnit(string unitId)
        {
            if (UnitIds.Count == 0) return true;
            for (int i = 0; i < UnitIds.Count; i++)
                if (string.Equals(UnitIds[i], unitId, StringComparison.Ordinal)) return true;
            return false;
        }
    }

    /// <summary>棋盘开局预设：按 (col,row) 指定，role=keep 的那条落在主堡格上。</summary>
    public sealed class StartBuilding
    {
        public string Building = "";
        public int Col = -1;
        public int Row = -1;
        /// <summary>keep = 主堡格；空 = 普通可建造格。</summary>
        public string Role = "";
        public int Star = 1;

        public bool IsKeep => string.Equals(Role, "keep", StringComparison.Ordinal);
    }

    /// <summary>
    /// planning.json 的装载与校验（2026-11-27 冻结版）。
    ///
    /// 口径：
    ///   · 短局只消耗 CP，**没有人口上限拦截**；单位权重只在 units.json 的 pop_weight；
    ///   · 建造牌 lifecycle=exhaust（打出即移出本局），征召/策略 normal（循环）；
    ///   · 建筑效果全部是数据（grants + effects），结算走 <see cref="TriggerBus"/>/<see cref="MechanicBus"/>；
    ///   · 三合一走 <see cref="MergePipeline"/>，产物是本轮免费高星建造牌。
    /// </summary>
    public sealed class PlanningConfig
    {
        /// <summary>
        /// BATON_06PD：每轮基础 5 CP，不跨轮结余（5 是基础值，城镇大厅通过 CpCapBonus 抬高有效上限）。
        /// `CpStart` 必须等于 `CpPerPlanning`（首轮也一样）；`CpCap` = 5。
        /// </summary>
        public int CpStart = 5;
        public int CpPerPlanning = 5;
        public int CpCap = 5;

        // ---- CAMP_REFORGE_06A（2026-12-19）：手牌与牌堆循环正式口径（数值唯一真源 = planning.json › hand / deck）----
        /// <summary>首轮规划开始时尝试抽几张（hand.opening_draw）。</summary>
        public int OpeningDraw = 5;
        /// <summary>第 2 轮起每轮规划开始时尝试抽几张（hand.round_draw；BATON_08 = 5）。</summary>
        public int RoundDraw = 5;
        public int MaxHand = 10;
        /// <summary>未打出的普通手牌跨规划回合保留（hand.retain_unused_normal_cards；06A 正式口径恒为 true）。</summary>
        public bool RetainUnusedNormalCards = true;
        /// <summary>手动弃牌（hand.manual_discard；06A 不提供，恒为 false）。</summary>
        public bool ManualDiscard;
        /// <summary>planning.json › deck.size 的声明值（-1 = 未写）；Validate 会核对它等于 cards[].count 之和。</summary>
        public int DeckSizeDeclared = -1;

        public int MergeRequired = 3;
        public int MaxStar = 3;
        /// <summary>
        /// 三合一产物剥离免费标签后的费用倍率（按星级取）。
        /// 1 CP 卡 → ★2/★3 = 2/2；2 CP 兵营 → ★2/★3 = 3/3（再高也封顶到 <see cref="CpCap"/>）。
        /// </summary>
        public double[] StarCostMult = { 1.0, 1.6, 2.4 };

        /// <summary>
        /// 建筑星级 → 产出单位/塔的数值档位（2026-12-02 第 8 棒）。
        /// `StarHp/StarAttack/StarPop` 是规则内核真正乘的倍率，`StarArmorAdd` 是加算护甲；
        /// `StarTiers` 是 JSON 里那张**字面档位表**（给策划/UI/自检读），
        /// <see cref="Validate"/> 会逐行核对"字面表 == round(base × 倍率)"且严格递增。
        /// </summary>
        public double[] StarAttack = { 1.0, 1.45, 2.0 };
        public double[] StarHp = { 1.0, 1.45, 2.0 };
        public double[] StarPop = { 1.0, 1.4, 2.0 };
        public double[] StarArmorAdd = { 0.0, 0.0, 1.0 };

        /// <summary>角色名（infantry/spearman/cavalry/crossbowman/archer/ranger/tower）→ 兵种 id。</summary>
        public readonly Dictionary<string, string> StarRoles = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>字面档位表：unit_id → (hp[3], atk[3], armor[3])。</summary>
        public readonly Dictionary<string, StarTierRow> StarTiers = new Dictionary<string, StarTierRow>(StringComparer.Ordinal);

        /// <summary>地块策略表：strategy id → 定义（label / 接受哪些卡类型 / 允许产出的兵种）。</summary>
        public readonly Dictionary<string, TileStrategyDef> TileStrategyTable =
            new Dictionary<string, TileStrategyDef>(StringComparer.Ordinal);

        /// <summary>棋盘拓扑 id（唯一正式拓扑 = grid9：上 A1..A5 + 下 B1..B4 错位九格）。</summary>
        public string Topology = Grid9Topology.TopologyId;
        /// <summary>逻辑列数（A 排 5 列；B 排 4 列居中错开半格）。</summary>
        public int Cols = 5;
        /// <summary>逻辑行数（0 = A 排，1 = B 排）。</summary>
        public int Rows = 2;
        public List<StartBuilding> StartBuildings = new List<StartBuilding>();

        /// <summary>CAMP_REFORGE_02 蓝图正式配置（5 槽 / 每轮次数 / 首轮减费 / 基础费用）。</summary>
        public BlueprintConfig Blueprints = new BlueprintConfig();

        // ---- 建筑落位（表现层规格，但安全阵列区要读它避开底座）----
        /// <summary>建筑底座水平占地 / 单格边长（合法 0.38~0.44）。</summary>
        public double FootprintRatio = 0.41;
        /// <summary>底座中心相对格中心的本地方向偏移（以格边长为单位）。</summary>
        public double AnchorU = -0.26;
        public double AnchorV = -0.26;

        /// <summary>
        /// 规划期一格最多摆几座**迷你防御塔**（多出来的由 Model 折算成 `×N` 角标）。
        /// 这是棋盘表现规则（不是手感参数）：3 座是一眼能读清的上限，超过就用角标兜住。
        /// </summary>
        public int TowerPreviewMaxSlots = 3;

        /// <summary>(dCol,dRow) 偏移表：vertical / horizontal / all。邻接查询的唯一数据源。</summary>
        public readonly Dictionary<string, List<int[]>> Axes = new Dictionary<string, List<int[]>>(StringComparer.Ordinal);

        public readonly Dictionary<string, BuildingDef> Buildings = new Dictionary<string, BuildingDef>(StringComparer.Ordinal);
        public readonly Dictionary<string, CardDef> Cards = new Dictionary<string, CardDef>(StringComparer.Ordinal);
        public readonly Dictionary<string, StrategyDef> Strategies = new Dictionary<string, StrategyDef>(StringComparer.Ordinal);

        /// <summary>全局机制（遗物/被动）：只有数据，不进代码分支。</summary>
        public readonly List<MechanicDef> Mechanics = new List<MechanicDef>();

        public double StarAttackMult(int star) => Pick(StarAttack, star);
        public double StarHpMult(int star) => Pick(StarHp, star);
        public double StarPopMult(int star) => Pick(StarPop, star);

        /// <summary>星级加算护甲（3★ 通常 +1）。越界/负数按 0 处理。</summary>
        public double StarArmorAddOf(int star)
        {
            if (StarArmorAdd == null || StarArmorAdd.Length == 0) return 0.0;
            int i = Math.Max(star, 1) - 1;
            if (i < 0) i = 0;
            if (i >= StarArmorAdd.Length) i = StarArmorAdd.Length - 1;
            return StarArmorAdd[i] > 0.0 ? StarArmorAdd[i] : 0.0;
        }

        /// <summary>某块地（建筑定义）授予的策略 id；不给就是空。</summary>
        public string TileStrategyOf(BuildingDef b) => b != null ? b.TileStrategy : "";

        /// <summary>某个 strategy 允许产出的兵种（unit_ids 为空 = 不限制）。</summary>
        public bool StrategyAllows(string strategy, string unitId)
        {
            if (!TileStrategyTable.TryGetValue(strategy ?? "", out TileStrategyDef def)) return false;
            return def.AllowsUnit(unitId);
        }

        /// <summary>某格建筑挂载的某条策略定义（找不到 = null）。</summary>
        public TileStrategyDef StrategyOf(BuildingDef b, string strategyId)
        {
            if (b == null || string.IsNullOrEmpty(strategyId) || !b.HasStrategy(strategyId)) return null;
            return TileStrategyTable.TryGetValue(strategyId, out TileStrategyDef def) ? def : null;
        }

        /// <summary>
        /// 这张牌**此刻**生效的目标模式：本轮免费牌走 `target_mode_when_free` 覆盖，其余走 `target_mode`。
        /// 界面只读它 —— 不许按卡牌 id 写特判。
        /// </summary>
        public string TargetModeOf(CardDef card, bool freeThisTurn)
        {
            if (card == null) return "";
            if (freeThisTurn && !string.IsNullOrEmpty(card.TargetModeFree)) return card.TargetModeFree;
            return card.TargetMode;
        }

        /// <summary>
        /// 高星建造牌的正常费用（三合一产物剥离免费标签后用）。
        ///
        /// **死牌保护**：结果一律封顶在 <see cref="CpCap"/>（3 CP）。
        /// 3 能量下永远打得出去 —— 哪怕制作人把 star_cost_mult 调成 9 倍，
        /// 校验层（<see cref="Validate"/>）与这里双保险，绝不产生"永远打不出"的废牌。
        /// </summary>
        public int CostForStar(int baseCost, int star)
        {
            double mult = 1.0;
            if (StarCostMult != null && StarCostMult.Length > 0)
            {
                int i = Math.Max(star, 1) - 1;
                if (i >= StarCostMult.Length) i = StarCostMult.Length - 1;
                mult = StarCostMult[i] > 0.0 ? StarCostMult[i] : 1.0;
            }
            int cost = Math.Max((int)Math.Round(baseCost * mult), baseCost);
            if (CpCap > 0 && cost > CpCap) cost = CpCap;
            return Math.Max(cost, 0);
        }

        private static double Pick(double[] arr, int star)
        {
            if (arr == null || arr.Length == 0) return 1.0;
            int i = star - 1;
            if (i < 0) i = 0;
            if (i >= arr.Length) i = arr.Length - 1;
            return arr[i] > 0.0 ? arr[i] : 1.0;
        }

        /// <summary>牌堆初始内容：每个 card.count = 牌堆里的副本数（count=0 的样例卡不进堆；CAMP_REFORGE_06A 正式初始 5 张）。</summary>
        public List<string> MakeDeck()
        {
            var deck = new List<string>();
            foreach (var c in Cards.Values)
            {
                for (int i = 0; i < c.Count; i++) deck.Add(c.Id);
            }
            deck.Sort(StringComparer.Ordinal);
            return deck;
        }

        /// <summary>某条轴的偏移表；未知轴退化成四邻。</summary>
        public List<int[]> AxisOf(string axis)
        {
            if (!string.IsNullOrEmpty(axis) && Axes.TryGetValue(axis, out List<int[]> list)) return list;
            if (Axes.TryGetValue(AxisNames.All, out List<int[]> all)) return all;
            return new List<int[]> { new[] { 0, -1 }, new[] { 0, 1 }, new[] { -1, 0 }, new[] { 1, 0 } };
        }

        public static PlanningConfig FromDict(IDictionary<string, object> d, UnitCatalog units, List<string> notes)
        {
            var cfg = new PlanningConfig();
            if (d == null)
            {
                notes.Add("planning 配置为空");
                return cfg;
            }

            var cp = JVal.Dict(d, "cp");
            if (cp != null)
            {
                cfg.CpStart = JVal.Int(cp, "start", cfg.CpStart);
                cfg.CpPerPlanning = JVal.Int(cp, "per_planning", cfg.CpPerPlanning);
                cfg.CpCap = JVal.Int(cp, "cap", cfg.CpCap);
            }
            else notes.Add("缺少 cp");

            var hand = JVal.Dict(d, "hand");
            if (hand != null)
            {
                cfg.OpeningDraw = JVal.Int(hand, "opening_draw", cfg.OpeningDraw);
                cfg.RoundDraw = JVal.Int(hand, "round_draw", cfg.RoundDraw);
                cfg.MaxHand = JVal.Int(hand, "max", cfg.MaxHand);
                cfg.RetainUnusedNormalCards = JVal.Bool(hand, "retain_unused_normal_cards", cfg.RetainUnusedNormalCards);
                cfg.ManualDiscard = JVal.Bool(hand, "manual_discard", cfg.ManualDiscard);
            }
            else notes.Add("缺少 hand");

            var deckSpec = JVal.Dict(d, "deck");
            if (deckSpec != null && deckSpec.ContainsKey("size"))
                cfg.DeckSizeDeclared = JVal.Int(deckSpec, "size", -1);

            var merge = JVal.Dict(d, "merge");
            if (merge != null)
            {
                cfg.MergeRequired = JVal.Int(merge, "required", cfg.MergeRequired);
                cfg.MaxStar = JVal.Int(merge, "max_star", cfg.MaxStar);
                var mult = JVal.DoubleArray(merge, "star_cost_mult", 3);
                if (mult != null) cfg.StarCostMult = mult;
            }

            // 仅兼容历史数据；缺少旧块不产生正式数据告警。
            cfg.Blueprints = BlueprintConfig.FromDict(JVal.Dict(d, "blueprints"), null);

            // ---- 星级档位（2026-12-02：star_tiers 是唯一真源；旧的 star 段已删除）----
            var tiers = JVal.Dict(d, "star_tiers");
            if (tiers != null)
            {
                var a = JVal.DoubleArray(tiers, "attack_mult", 3);
                if (a != null) cfg.StarAttack = a;
                var h = JVal.DoubleArray(tiers, "hp_mult", 3);
                if (h != null) cfg.StarHp = h;
                var p = JVal.DoubleArray(tiers, "pop_mult", 3);
                if (p != null) cfg.StarPop = p;
                var ar = JVal.DoubleArray(tiers, "armor_add", 3);
                if (ar != null) cfg.StarArmorAdd = ar;

                var roles = JVal.Dict(tiers, "roles");
                if (roles != null)
                {
                    foreach (var kv in roles)
                        cfg.StarRoles[kv.Key] = kv.Value as string ?? "";
                }

                var rows = JVal.List(tiers, "tiers");
                if (rows != null)
                {
                    foreach (object o in rows)
                    {
                        var rd = JVal.AsDict(o);
                        if (rd == null) continue;
                        var row = new StarTierRow
                        {
                            Role = JVal.Str(rd, "role", ""),
                            UnitId = JVal.Str(rd, "unit_id", ""),
                        };
                        var hp = JVal.IntArray(rd, "hp", 3);
                        if (hp != null) row.Hp = hp;
                        var atk = JVal.IntArray(rd, "attack", 3);
                        if (atk != null) row.Attack = atk;
                        var arm = JVal.DoubleArray(rd, "armor", 3);
                        if (arm != null) row.Armor = arm;
                        var rowAtkMult = JVal.DoubleArray(rd, "attack_mult", 3);
                        if (rowAtkMult != null) row.AttackMult = rowAtkMult;
                        if (!string.IsNullOrEmpty(row.UnitId)) cfg.StarTiers[row.UnitId] = row;
                    }
                }
            }
            else notes.Add("缺少 star_tiers（星级档位表的唯一真源）");

            // ---- 地块策略表 ----
            var strat = JVal.Dict(d, "tile_strategies");
            if (strat != null)
            {
                var entries = JVal.List(strat, "entries");
                if (entries != null)
                {
                    foreach (object o in entries)
                    {
                        var ed = JVal.AsDict(o);
                        if (ed == null) continue;
                        var def = new TileStrategyDef
                        {
                            Id = JVal.Str(ed, "id", ""),
                            Label = JVal.Str(ed, "label", ""),
                            TriggerMode = JVal.Str(ed, "trigger_mode", StrategyTriggerModes.Active),
                            TargetScope = JVal.Str(ed, "target_scope", StrategyScopes.Self),
                            TargetCapability = JVal.Str(ed, "target_capability", ""),
                            TriggerEvent = JVal.Str(ed, "trigger_event", TriggerBus.OnRecruit),
                            DisplayUnit = JVal.Str(ed, "display_unit", ""),
                            TargetUnits = JVal.Str(ed, "target_units", StrategyUnitFilters.All),
                            FirstPerRound = JVal.Bool(ed, "first_per_round", false),
                        };
                        var cts = JVal.StringArray(ed, "card_types");
                        if (cts != null) def.CardTypes.AddRange(cts);
                        var uids = JVal.StringArray(ed, "unit_ids");
                        if (uids != null) def.UnitIds.AddRange(uids);
                        var effs = JVal.List(ed, "effects");
                        if (effs != null) ParseStrategyEffects(effs, def.Effects);
                        // BATON_12：按建筑星级的效果表（1★/2★/3★ 各一份完整清单）。
                        var byStar = JVal.List(ed, "effects_by_star");
                        if (byStar != null)
                        {
                            foreach (object so in byStar)
                            {
                                var list = JVal.AsList(so);
                                var bucket = new List<StrategyEffect>();
                                if (list != null) ParseStrategyEffects(list, bucket);
                                def.EffectsByStar.Add(bucket);
                            }
                        }
                        if (!string.IsNullOrEmpty(def.Id)) cfg.TileStrategyTable[def.Id] = def;
                    }
                }
            }
            else notes.Add("缺少 tile_strategies（卡牌落点策略表）");

            // ---- 轴表（先装载：棋盘邻接与建筑效果都要用）----
            var axes = JVal.Dict(d, "axes");
            if (axes != null)
            {
                foreach (var kv in axes)
                {
                    if (kv.Value is not List<object>) continue;
                    var rows = JVal.AsList(kv.Value);
                    if (rows == null) continue;
                    var list = new List<int[]>();
                    foreach (object o in rows)
                    {
                        var pair = JVal.AsList(o);
                        if (pair == null || pair.Count < 2) continue;
                        list.Add(new[] { JVal.ToInt(pair[0], 0), JVal.ToInt(pair[1], 0) });
                    }
                    if (list.Count > 0) cfg.Axes[kv.Key] = list;
                }
            }
            if (!cfg.Axes.ContainsKey(AxisNames.Vertical))
                cfg.Axes[AxisNames.Vertical] = new List<int[]> { new[] { 0, -1 }, new[] { 0, 1 } };
            if (!cfg.Axes.ContainsKey(AxisNames.Horizontal))
                cfg.Axes[AxisNames.Horizontal] = new List<int[]> { new[] { -1, 0 }, new[] { 1, 0 } };
            if (!cfg.Axes.ContainsKey(AxisNames.All))
                cfg.Axes[AxisNames.All] = new List<int[]> { new[] { 0, -1 }, new[] { 0, 1 }, new[] { -1, 0 }, new[] { 1, 0 } };

            var board = JVal.Dict(d, "board");
            if (board != null)
            {
                cfg.Topology = JVal.Str(board, "topology", cfg.Topology);
                cfg.Cols = JVal.Int(board, "cols", cfg.Cols);
                cfg.Rows = JVal.Int(board, "rows", cfg.Rows);
                var start = JVal.List(board, "start");
                if (start != null)
                {
                    foreach (var item in start)
                    {
                        var sd = JVal.AsDict(item);
                        if (sd == null) continue;
                        cfg.StartBuildings.Add(new StartBuilding
                        {
                            Building = JVal.Str(sd, "building", ""),
                            Col = JVal.Int(sd, "col", -1),
                            Row = JVal.Int(sd, "row", -1),
                            Role = JVal.Str(sd, "role", ""),
                            Star = Math.Max(JVal.Int(sd, "star", 1), 1),
                        });
                    }
                }
            }
            else notes.Add("缺少 board");

            var placement = JVal.Dict(d, "placement");
            if (placement != null)
            {
                cfg.FootprintRatio = JVal.Double(placement, "footprint_ratio", cfg.FootprintRatio);
                cfg.AnchorU = JVal.Double(placement, "anchor_u", cfg.AnchorU);
                cfg.AnchorV = JVal.Double(placement, "anchor_v", cfg.AnchorV);
                cfg.TowerPreviewMaxSlots = JVal.Int(placement, "tower_preview_max_slots", cfg.TowerPreviewMaxSlots);
            }

            var buildings = JVal.List(d, "buildings");
            if (buildings == null)
            {
                notes.Add("缺少 buildings");
            }
            else
            {
                foreach (var item in buildings)
                {
                    var bd = JVal.AsDict(item);
                    if (bd == null) continue;
                    var b = new BuildingDef
                    {
                        Id = JVal.Str(bd, "id", ""),
                        DisplayName = JVal.Str(bd, "display_name", ""),
                        Kind = JVal.Str(bd, "kind", ""),
                        Tag = JVal.Str(bd, "tag", ""),
                        Armor = JVal.Double(bd, "armor", 0.0),
                        Hp = JVal.Double(bd, "hp", 0.0),
                        Buildable = JVal.Bool(bd, "buildable", false),
                    };
                    string armorName = JVal.Str(bd, "armor_type", "重甲");
                    b.ArmorType = CombatTypes.TryParseArmor(armorName, out int ar) ? ar : -1;

                    // BATON_9：建筑只挂**策略 id**；旧 tile_strategy / grants / effects 三段已删除。
                    var strategyIds = JVal.StringArray(bd, "strategies");
                    if (strategyIds != null) b.Strategies.AddRange(strategyIds);
                    var activeActs = JVal.List(bd, "active_actions");
                    if (activeActs != null)
                    {
                        foreach (object ao in activeActs)
                        {
                            var ad = JVal.AsDict(ao);
                            if (ad == null) continue;
                            b.ActiveActions.Add(new BuildingActiveActionDef
                            {
                                Id = JVal.Str(ad, "id", ""),
                                StrategyId = JVal.Str(ad, "strategy_id", ""),
                                TargetScope = JVal.Str(ad, "target_scope", StrategyScopes.TargetedTile),
                                TargetCapability = JVal.Str(ad, "target_capability", ""),
                                GrantStar = JVal.Int(ad, "grant_star", 0),
                                GrantTurns = JVal.Int(ad, "grant_turns", 0),
                                GrantUses = JVal.Int(ad, "grant_uses", 0),
                                Label = JVal.Str(ad, "label", ""),
                            });
                        }
                    }
                    string legacyStrategy = JVal.Str(bd, "tile_strategy", "");
                    if (b.Strategies.Count == 0 && !string.IsNullOrEmpty(legacyStrategy))
                    {
                        // 解析期迁移（唯一允许的旧字段回退）：旧单策略 → strategies[0]。
                        b.Strategies.Add(legacyStrategy);
                        notes.Add($"建筑 {b.Id} 仍用旧 tile_strategy={legacyStrategy}（已迁移为 strategies[0]，请改 JSON）");
                    }
                    if (bd.ContainsKey("effects") || bd.ContainsKey("grants") || bd.ContainsKey("trains"))
                        notes.Add($"建筑 {b.Id} 仍写着 effects/grants/trains（旧光环字段已废除，请迁到 tile_strategies.effects）");

                    // CAMP_REFORGE_05A：建筑的基础产量（建筑决定基础生产内容）。
                    var baseProd = JVal.List(bd, "base_production");
                    if (baseProd != null) ParseBaseProduction(baseProd, b.BaseProduction, notes, b.Id);

                    var eco = JVal.Dict(bd, "economy");
                    if (eco != null)
                    {
                        b.Economy = new BuildingEconomy();
                        var cps = JVal.DoubleArray(eco, "cp_per_planning", 3);
                        if (cps != null)
                        {
                            b.Economy.CpPerPlanning = new int[cps.Length];
                            for (int i = 0; i < cps.Length; i++)
                                b.Economy.CpPerPlanning[i] = (int)Math.Round(cps[i]);
                        }
                    }

                    var def = JVal.Dict(bd, "defense");
                    if (def != null)
                    {
                        // 2026-12-02：棋盘不再被动投射塔（塔由 defense 卡的 spawn_entries 决定），
                        // 旧字段留着只为了让老数据报出来而不是静默失效。
                        notes.Add($"建筑 {b.Id} 仍写着 defense 段：塔已改由 defense 卡的 spawn_entries 产出，这段会被忽略");
                    }

                    if (cfg.Buildings.ContainsKey(b.Id))
                        notes.Add($"建筑 id 重复：{b.Id}（后一条会覆盖前一条）");
                    cfg.Buildings[b.Id] = b;
                }
            }

            // 派生主动策略清单（唯一真源 = strategies + tile_strategies.entries[].trigger_mode）。
            foreach (var kv in cfg.Buildings)
            {
                BuildingDef bd = kv.Value;
                for (int i = 0; i < bd.Strategies.Count; i++)
                {
                    string sid = bd.Strategies[i];
                    if (!cfg.TileStrategyTable.TryGetValue(sid, out TileStrategyDef sdef))
                    {
                        notes.Add($"建筑 {bd.Id} 挂了未定义的策略 {sid}");
                        continue;
                    }
                    if (sdef.IsActive) bd.ActiveStrategies.Add(sid);
                }
                bd.TileStrategy = bd.ActiveStrategies.Count > 0 ? bd.ActiveStrategies[0] : "";
                ComputeBuildingCapabilities(bd, units);
            }

            var strategies = JVal.Dict(d, "strategies");
            if (strategies != null)
            {
                foreach (var kv in strategies)
                {
                    var sd = JVal.AsDict(kv.Value);
                    if (sd == null) continue;
                    cfg.Strategies[kv.Key] = new StrategyDef
                    {
                        Id = kv.Key,
                        DisplayName = JVal.Str(sd, "display_name", kv.Key),
                        MoveMult = JVal.Double(sd, "move_mult", 1.0),
                        ArmorMult = JVal.Double(sd, "armor_mult", 1.0),
                        CritAdd = JVal.Double(sd, "crit_add", 0.0),
                        TrainCountMult = JVal.Double(sd, "train_count_mult", 1.0),
                    };
                }
            }

            var cards = JVal.List(d, "cards");
            if (cards == null)
            {
                notes.Add("缺少 cards");
            }
            else
            {
                foreach (var item in cards)
                {
                    var cd = JVal.AsDict(item);
                    if (cd == null) continue;
                    string cardType = JVal.Str(cd, "card_type", JVal.Str(cd, "kind", ""));
                    var c = new CardDef
                    {
                        Id = JVal.Str(cd, "id", ""),
                        DisplayName = JVal.Str(cd, "display_name", ""),
                        NameKey = JVal.Str(cd, "name_key", ""),
                        DescKey = JVal.Str(cd, "desc_key", ""),
                        TipKey = JVal.Str(cd, "tip_key", ""),
                        Rarity = CardRarities.Normalize(JVal.Str(cd, "rarity", CardRarities.Common)),
                        CardType = cardType,
                        Lifecycle = JVal.Str(cd, "lifecycle", CardLifecycles.Normal),
                        Building = JVal.Str(cd, "building", ""),
                        RequiredTileStrategy = JVal.Str(cd, "required_tile_strategy", ""),
                        TargetMode = JVal.Str(cd, "target_mode", ""),
                        TargetModeFree = JVal.Str(cd, "target_mode_when_free", ""),
                        Effect = JVal.Str(cd, "effect", ""),
                        CostCp = JVal.Int(cd, "cost_cp", 0),
                        BuildingStar = Math.Clamp(JVal.Int(cd, "building_star", 1), 1, 3),
                        Count = JVal.Int(cd, "count", 1),
                        CampActive = JVal.Bool(cd, "camp_active", true),
                        Permanent = JVal.Bool(cd, "permanent", false),
                        Abolish = JVal.Str(cd, "abolish", ""),
                        StatusCard = JVal.Bool(cd, "status_card", false),
                        Unplayable = JVal.Bool(cd, "unplayable", false),
                        Curse = JVal.Bool(cd, "curse", false),
                        Ethereal = JVal.Bool(cd, "ethereal", false),
                        Retain = JVal.Bool(cd, "retain", false),
                    };
                    var curseEnd = JVal.Dict(cd, "curse_hand_end");
                    if (curseEnd != null)
                    {
                        c.CurseHandEndMode = JVal.Str(curseEnd, "mode", "");
                        c.CurseHandEndValue = JVal.Int(curseEnd, "value", 0);
                    }
                    var entries = JVal.List(cd, "spawn_entries");
                    if (entries != null) ParseSpawnEntries(entries, c.SpawnEntries);
                    c.Production = ParseProduction(JVal.Dict(cd, "production"));
                    var ops = JVal.List(cd, "ops");
                    if (ops != null) ParseCardOps(ops, c.Ops);
                    c.Upgrade = ParseUpgrade(cd);
                    // 旧字段 unit/units 只做搬迁提示，不再静默兼容（否则会悄悄少出兵）。
                    if (JVal.Str(cd, "unit", "").Length > 0 || cd.ContainsKey("units"))
                        notes.Add($"卡 {c.Id} 仍在用旧字段 unit/units：请改成 spawn_entries[]");
                    if (!CardKinds.TryParse(cardType, out CardKind kind))
                    {
                        c.Kind = (CardKind)(-1);
                        notes.Add($"卡 {c.Id}：card_type={cardType} 非法（{string.Join("/", CardKinds.All)}）");
                    }
                    else
                    {
                        c.Kind = kind;
                    }
                    // 兵/塔不再由 card_type 区分：只看它产出的兵种自己（units.json 的 is_tower）。
                    // CAMP_REFORGE_05A：命令级 entries 同样参与判定（`production.mode=base` 时卡面没有兵种，
                    // 塔/兵由落点建筑的基础产量决定，正式生产时按解析出的兵种判）。
                    var unitIds = new List<string>();
                    c.CollectUnitIds(unitIds, false);
                    // CAMP_REFORGE_05A：mode=base 的通用命令卡面**没有兵种** —— 按"哪些建筑为这条命令
                    // 提供基础产量"派生代表兵种，否则塔/兵分流（阵位分层、牌堆构成）会被误判成"产兵牌"。
                    if (unitIds.Count == 0 && c.Production != null && c.Production.Present &&
                        c.Production.Mode == ProductionModes.Base && !string.IsNullOrEmpty(c.RequiredTileStrategy))
                    {
                        foreach (BuildingDef bd in cfg.Buildings.Values)
                        {
                            BuildingBaseProduction bp = bd.BaseProductionFor(c.RequiredTileStrategy);
                            if (bp != null && !string.IsNullOrEmpty(bp.UnitId)) unitIds.Add(bp.UnitId);
                        }
                    }
                    int towers = 0, troops = 0;
                    foreach (string uid in unitIds)
                    {
                        UnitDef spawnUnit = units != null ? units.Get(uid) : null;
                        if (spawnUnit == null) continue;
                        if (spawnUnit.IsTower) towers += 1;
                        else troops += 1;
                    }
                    c.TowerCard = towers > 0;
                    if (towers > 0 && troops > 0)
                        notes.Add($"卡 {c.Id} 的 spawn_entries/production 同时产塔和产兵：阵位分层无法判定，必须拆成两张卡");
                    if (!CardLifecycles.IsValid(c.Lifecycle))
                        notes.Add($"卡 {c.Id}：lifecycle={c.Lifecycle} 非法（normal/exhaust/power/temp_free_this_turn）");
                    if (cfg.Cards.ContainsKey(c.Id))
                        notes.Add($"卡 id 重复：{c.Id}（后一条会覆盖前一条）");
                    cfg.Cards[c.Id] = c;
                }
            }

            var mechanics = JVal.List(d, "mechanics");
            if (mechanics != null)
            {
                foreach (var item in mechanics)
                {
                    var md = JVal.AsDict(item);
                    if (md == null) continue;
                    if (!JVal.Bool(md, "enabled", true)) continue;
                    cfg.Mechanics.Add(MechanicBus.ParseDef(md, notes));
                }
            }

            _ = units;
            return cfg;
        }

        /// <summary>
        /// CAMP_REFORGE_05B：由「主动策略 + base_production + 兵种定义」派生建筑的固有正式能力。
        /// 纯数据推导，不认建筑 id；只读自身配置，不看任何临时授予。
        /// </summary>
        private static void ComputeBuildingCapabilities(BuildingDef bd, UnitCatalog units)
        {
            if (bd == null) return;
            bd.Capabilities.Clear();
            for (int i = 0; i < bd.ActiveStrategies.Count; i++)
            {
                string cmd = bd.ActiveStrategies[i];
                BuildingBaseProduction bp = bd.BaseProductionFor(cmd);
                if (bp == null) continue;
                UnitDef u = units != null ? units.Get(bp.UnitId) : null;
                if (u == null || !u.Enabled) continue;
                bd.Capabilities.Add(BuildingCapabilities.Producer);
                if (string.Equals(cmd, TileStrategies.Recruit, StringComparison.Ordinal))
                    bd.Capabilities.Add(BuildingCapabilities.Recruit);
                if (u.IsTower || u.Static)
                    bd.Capabilities.Add(BuildingCapabilities.Fortify);
                else
                    bd.Capabilities.Add(BuildingCapabilities.Troops);
            }
        }

        /// <summary>解析 effects[]（基础效果与 effects_by_star 的分桶共用同一段）。</summary>
        private static void ParseStrategyEffects(IReadOnlyList<object> rows, List<StrategyEffect> into)
        {
            foreach (object eo in rows)
            {
                var edd = JVal.AsDict(eo);
                if (edd == null) continue;
                var eff = new StrategyEffect
                {
                    Op = JVal.Str(edd, "op", ""),
                    UnitId = JVal.Str(edd, "unit_id", ""),
                    Count = JVal.Int(edd, "count", 0),
                    StatusId = JVal.Str(edd, "status_id", ""),
                    Stacks = Math.Max(JVal.Int(edd, "stacks", 1), 1),
                    RangeAdd = JVal.Double(edd, "range_add", 0.0),
                    Capability = JVal.Str(edd, "capability", ""),
                    Layer = JVal.Str(edd, "layer", ""),
                };
                // BATON_B：显式三档 [1★, 2★, 3★]（长度不对留给 Validate 报错，这里原样收下）。
                var sv = JVal.List(edd, "star_values");
                if (sv != null)
                {
                    eff.StarValues = new double[sv.Count];
                    for (int i = 0; i < sv.Count; i++) eff.StarValues[i] = JVal.ToDouble(sv[i], 0.0);
                }
                into.Add(eff);
            }
        }

        /// <summary>解析卡牌原子效果（cards[].ops / upgrade.ops 共用）。</summary>
        private static void ParseCardOps(IReadOnlyList<object> rows, List<CardEffectOp> into)
        {
            foreach (object oo in rows)
            {
                var od = JVal.AsDict(oo);
                if (od == null) continue;
                into.Add(new CardEffectOp
                {
                    Op = JVal.Str(od, "op", ""),
                    StatusId = JVal.Str(od, "status_id", ""),
                    Value = JVal.Double(od, "value", 0.0),
                    Stacks = Math.Max(JVal.Int(od, "stacks", 1), 1),
                    Target = JVal.Str(od, "target", "enemy_army"),
                });
            }
        }

        private static void ParseSpawnEntries(IReadOnlyList<object> rows, List<SpawnEntry> into)
        {
            foreach (object eo in rows)
            {
                var ed = JVal.AsDict(eo);
                if (ed == null) continue;
                into.Add(new SpawnEntry
                {
                    UnitId = JVal.Str(ed, "unit_id", ""),
                    Count = JVal.Int(ed, "count", 1),
                });
            }
        }

        private static CardUpgradeDef ParseUpgrade(IDictionary<string, object> cd)
        {
            var up = JVal.Dict(cd, "upgrade");
            if (up == null) return null;
            var def = new CardUpgradeDef
            {
                Present = true,
                NameKey = JVal.Str(up, "name_key", ""),
                DescKey = JVal.Str(up, "desc_key", ""),
                CostCp = JVal.Int(up, "cost_cp", -1),
                BuildingStar = JVal.Int(up, "building_star", -1),
                Abolish = JVal.Str(up, "abolish", ""),
                Rarity = JVal.Str(up, "rarity", ""),
            };
            var entries = JVal.List(up, "spawn_entries");
            if (entries != null) ParseSpawnEntries(entries, def.SpawnEntries);
            var ops = JVal.List(up, "ops");
            if (ops != null) ParseCardOps(ops, def.Ops);
            def.Production = ParseProduction(JVal.Dict(up, "production"));
            return def;
        }

        /// <summary>
        /// `buildings[].base_production[]` 的唯一解析口（建筑决定基础生产内容）。
        /// 一条 = { command, unit_id, counts[3] }；`counts` 缺省时尝试 `count` 标量铺满三档。
        /// </summary>
        private static void ParseBaseProduction(IReadOnlyList<object> rows, List<BuildingBaseProduction> into,
            List<string> notes, string buildingId)
        {
            foreach (object ro in rows)
            {
                var rd = JVal.AsDict(ro);
                if (rd == null) continue;
                var row = new BuildingBaseProduction
                {
                    Command = JVal.Str(rd, "command", ""),
                    UnitId = JVal.Str(rd, "unit_id", ""),
                };
                var counts = JVal.IntArray(rd, "counts", 3);
                if (counts != null)
                {
                    row.Counts = counts;
                }
                else
                {
                    int one = JVal.Int(rd, "count", 0);
                    row.Counts = new[] { one, one, one };
                    if (one > 0)
                        notes.Add($"建筑 {buildingId} 的 base_production 用标量 count={one}（已铺满三档，请写成 counts[3]）");
                }
                into.Add(row);
            }
        }

        /// <summary>`cards[].production` / `upgrade.production` 的唯一解析口（命令决定生产方式）。</summary>
        private static CardProductionDef ParseProduction(IDictionary<string, object> pd)
        {
            if (pd == null) return null;
            var def = new CardProductionDef
            {
                Present = true,
                Mode = JVal.Str(pd, "mode", ProductionModes.Base),
            };
            var entries = JVal.List(pd, "entries");
            if (entries != null)
            {
                foreach (object eo in entries)
                {
                    var ed = JVal.AsDict(eo);
                    if (ed == null) continue;
                    def.Entries.Add(new ProductionEntry
                    {
                        UnitId = JVal.Str(ed, "unit_id", ""),
                        Count = JVal.Int(ed, "count", 1),
                        Star = JVal.Int(ed, "star", 0),
                    });
                }
            }
            return def;
        }


        /// <summary>这张牌有没有任何可被执行的生产载荷（`spawn_entries` 或 `production`，含锻造 + 的覆盖）。</summary>
        private static bool HasAnyProduction(CardDef c)
        {
            if (c == null) return false;
            if (c.SpawnEntries.Count > 0) return true;
            if (c.Production != null && c.Production.Present) return true;
            return c.HasUpgrade && c.Upgrade.Production != null && c.Upgrade.Production.Present;
        }

        /// <summary>
        /// CAMP_REFORGE_05A：卡牌生产命令的逐项校验（**数据非法必须在 --check 红，不许运行时静默跳过**）。
        ///   · mode 必须是 base / convert / replace / add；
        ///   · base 不许写 entries（人数由建筑给）；convert / replace / add 必须写 entries；
        ///   · 每条 entry 的兵种必须存在、启用、人数 1..12、星级 0..3（0 = 继承建筑星级）；
        ///   · 兵种必须在 `required_tile_strategy` 允许的 unit_ids 里；
        ///   · 一张牌不许混产塔和兵；
        ///   · 命令必须至少有一座建筑真的给了 `base_production`，否则这张牌"看着能打却产不出东西"。
        /// </summary>
        private List<string> ValidateCardProduction(CardDef c, UnitCatalog units)
        {
            var errors = new List<string>();
            var defs = new List<CardProductionDef>();
            if (c.Production != null && c.Production.Present) defs.Add(c.Production);
            if (c.HasUpgrade && c.Upgrade.Production != null && c.Upgrade.Production.Present)
                defs.Add(c.Upgrade.Production);

            foreach (CardProductionDef p in defs)
            {
                string tag = ReferenceEquals(p, c.Production) ? "production" : "upgrade.production";
                if (!ProductionModes.IsValid(p.Mode))
                {
                    errors.Add($"卡 {c.Id} 的 {tag}.mode='{p.Mode}' 非法（{string.Join("/", ProductionModes.All)}）");
                    continue;
                }
                if (!ProductionModes.NeedsEntries(p.Mode) && p.Entries.Count > 0)
                    errors.Add($"卡 {c.Id} 的 {tag}.mode=base 不该写 entries（人数由建筑 base_production 决定）");
                if (ProductionModes.NeedsEntries(p.Mode) && p.Entries.Count == 0)
                    errors.Add($"卡 {c.Id} 的 {tag}.mode={p.Mode} 必须写 entries");
                bool anyTower = false, anyTroop = false;
                for (int i = 0; i < p.Entries.Count; i++)
                {
                    ProductionEntry e = p.Entries[i];
                    if (string.IsNullOrEmpty(e.UnitId))
                    {
                        errors.Add($"卡 {c.Id} 的 {tag}.entries[{i}] 缺 unit_id");
                        continue;
                    }
                    UnitDef u = units != null ? units.Get(e.UnitId) : null;
                    if (u == null) { errors.Add($"卡 {c.Id} 的 {tag}.entries[{i}] → 未定义单位 {e.UnitId}"); continue; }
                    if (!u.Enabled) errors.Add($"卡 {c.Id} 的 {tag}.entries[{i}] → 单位 {e.UnitId} 已禁用");
                    if (e.Count < 1 || e.Count > 12)
                        errors.Add($"卡 {c.Id} 的 {tag}.entries[{i}].count={e.Count} 越界（1..12）");
                    if (e.Star < 0 || e.Star > MaxStar)
                        errors.Add($"卡 {c.Id} 的 {tag}.entries[{i}].star={e.Star} 越界（0 = 继承建筑星级，或 1..{MaxStar}）");
                    if (u.IsTower) anyTower = true; else anyTroop = true;
                    if (!string.IsNullOrEmpty(c.RequiredTileStrategy) &&
                        TileStrategyTable.ContainsKey(c.RequiredTileStrategy) &&
                        !StrategyAllows(c.RequiredTileStrategy, e.UnitId))
                        errors.Add($"卡 {c.Id} 的 {tag} 里 {e.UnitId} 不在策略 {c.RequiredTileStrategy} 允许的 unit_ids 里");
                }
                if (anyTower && anyTroop)
                    errors.Add($"卡 {c.Id} 的 {tag} 同时产塔和产兵；阵位分层无法判定，必须拆成两张卡");
            }

            // 通用命令（mode=base）必须有建筑真的给基础产量，否则是"看着能打、落地无产出"的死牌。
            if (c.Kind == CardKind.Strategy && !string.IsNullOrEmpty(c.RequiredTileStrategy))
            {
                bool servedByBase = false;
                foreach (BuildingDef bd in Buildings.Values)
                {
                    if (bd.BaseProductionFor(c.RequiredTileStrategy) != null) { servedByBase = true; break; }
                }
                bool baseMode = (c.Production != null && c.Production.Present && c.Production.Mode == ProductionModes.Base);
                if (baseMode && !servedByBase)
                    errors.Add($"卡 {c.Id} 是 mode=base 的通用命令，但没有任何建筑为 {c.RequiredTileStrategy} 提供 base_production");
            }
            return errors;
        }

        /// <summary>
        /// CAMP_REFORGE_05B：`grant_capability` 的跨表校验（被授予能力必须是已注册的主动策略；
        /// 兵种必须存在、启用，且被该主动策略的 unit_ids 允许）。同一策略里重复写同一能力报错。
        /// </summary>
        private void ValidateCapabilityGrant(string strategyId, StrategyEffect e, UnitCatalog units,
            System.Collections.Generic.HashSet<string> seen, List<string> errors)
        {
            if (e == null || e.Op != StrategyOps.GrantCapability) return;
            string tag = $"被动策略 {strategyId} 的 grant_capability";
            if (!TileStrategyTable.TryGetValue(e.Capability, out TileStrategyDef grant))
            {
                errors.Add($"{tag} 指向未注册的策略能力：{e.Capability}");
                return;
            }
            if (!grant.IsActive)
                errors.Add($"{tag} 只能授予主动策略（{e.Capability} 是 {grant.TriggerMode}）");
            if (!seen.Add(e.Capability))
                errors.Add($"{tag} 重复授予同一能力：{e.Capability}");
            UnitDef u = units != null ? units.Get(e.UnitId) : null;
            if (u == null) errors.Add($"{tag} 的兵种未定义：{e.UnitId}");
            else if (!u.Enabled) errors.Add($"{tag} 的兵种已禁用：{e.UnitId}");
            else if (!grant.AllowsUnit(e.UnitId))
                errors.Add($"{tag} 的 {e.UnitId} 不在策略 {e.Capability} 允许的 unit_ids 里");
        }

        private bool HasMechanic(string id)
        {
            for (int i = 0; i < Mechanics.Count; i++)
                if (string.Equals(Mechanics[i].Id, id, StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>
        /// 星级档位表自洽性（唯一校验点）：
        ///   ① 角色表里每个 role 都要在 tiers 里有一行，且 unit_id 与 roles 一致；
        ///   ② 每行的 hp/attack/armor 必须等于 `round(units.json 基础值 × star_tiers 倍率)`（AwayFromZero）；
        ///   ③ 每个角色的 hp/attack 必须**严格递增**（1★ &lt; 2★ &lt; 3★），护甲不许回退。
        /// 反着验：把任意一行的 3★ 血改小 → 这里报"严格递增"；把 2★ 攻改成基础值 → 报"与倍率不一致"。
        /// </summary>
        public List<string> ValidateStarTiers(UnitCatalog units)
        {
            var errors = new List<string>();
            if (units == null) return errors;

            foreach (var kv in StarRoles)
            {
                string role = kv.Key;
                string unitId = kv.Value;
                UnitDef u = units.Get(unitId);
                if (u == null) { errors.Add($"star_tiers.roles.{role}={unitId} 未定义"); continue; }
                if (!StarTiers.ContainsKey(unitId))
                    errors.Add($"star_tiers 缺 {role}（{unitId}）的档位行");
            }

            foreach (var kv in StarTiers)
            {
                StarTierRow row = kv.Value;
                UnitDef u = units.Get(kv.Key);
                if (u == null) { errors.Add($"star_tiers.tiers 里的 {kv.Key} 未定义"); continue; }
                if (string.IsNullOrEmpty(row.Role))
                    errors.Add($"star_tiers.tiers[{kv.Key}] 缺 role");
                else if (StarRoles.TryGetValue(row.Role, out string mapped) && mapped != kv.Key)
                    errors.Add($"star_tiers.tiers[{kv.Key}] 的 role={row.Role} 在 roles 表里映射到 {mapped}");

                for (int i = 0; i < 3; i++)
                {
                    int star = i + 1;
                    int wantHp = (int)Math.Round(u.Hp * Pick(StarHp, star), MidpointRounding.AwayFromZero);
                    double[] atkCurve = row.AttackMult ?? StarAttack;
                    int wantAtk = (int)Math.Round(u.AttackDamage * Pick(atkCurve, star), MidpointRounding.AwayFromZero);
                    double wantArmor = u.Armor + StarArmorAddOf(star);
                    if (row.Hp[i] != wantHp)
                        errors.Add($"{kv.Key} ★{star} 血={row.Hp[i]}，按倍率应为 {wantHp}");
                    if (row.Attack[i] != wantAtk)
                        errors.Add($"{kv.Key} ★{star} 攻={row.Attack[i]}，按{(row.AttackMult != null ? "本行" : "全局")}倍率应为 {wantAtk}");
                    if (Math.Abs(row.Armor[i] - wantArmor) > 1e-9)
                        errors.Add($"{kv.Key} ★{star} 甲={row.Armor[i]}，按基础+加算应为 {wantArmor}");
                }
                if (!(row.Hp[0] < row.Hp[1] && row.Hp[1] < row.Hp[2]))
                    errors.Add($"{kv.Key} 的 hp 档位没有严格递增（{row.Hp[0]}/{row.Hp[1]}/{row.Hp[2]}）");
                if (!(row.Attack[0] < row.Attack[1] && row.Attack[1] < row.Attack[2]))
                    errors.Add($"{kv.Key} 的 attack 档位没有严格递增（{row.Attack[0]}/{row.Attack[1]}/{row.Attack[2]}）");
                if (row.Armor[0] > row.Armor[1] + 1e-9 || row.Armor[1] > row.Armor[2] + 1e-9)
                    errors.Add($"{kv.Key} 的护甲档位回退了（{row.Armor[0]}/{row.Armor[1]}/{row.Armor[2]}）");
            }
            return errors;
        }

        public List<string> Validate(UnitCatalog units) => Validate(units, null);

        public List<string> Validate(UnitCatalog units, StatusCatalog statuses)
        {
            var errors = new List<string>();

            if (CpStart < 0 || CpPerPlanning < 0 || CpCap <= 0)
                errors.Add($"cp 配置非法（start={CpStart} per={CpPerPlanning} cap={CpCap}）");
            if (CpStart > CpCap || CpPerPlanning > CpCap)
                errors.Add($"cp start/per 不能超过 cap（{CpStart}/{CpPerPlanning} > {CpCap}）");
            // 不跨轮结余：每轮都是"从 per_planning 满血开局"，首轮没有额外起手费。
            if (CpStart != CpPerPlanning)
                errors.Add($"cp.start={CpStart} 必须等于 cp.per_planning={CpPerPlanning}（CP 经济不跨轮结余）");
            if (OpeningDraw < 1 || RoundDraw < 1 || MaxHand < Math.Max(OpeningDraw, RoundDraw))
                errors.Add($"hand 配置非法（opening_draw={OpeningDraw} round_draw={RoundDraw} max={MaxHand}）");
            // 保留开关允许两种取值；当前发行数据的默认值由起手契约单独验证。
            if (ManualDiscard)
                errors.Add("hand.manual_discard 必须为 false（CAMP_REFORGE_06A 不提供手动弃牌）");
            // 旧蓝图仅供兼容，不再以槽位、费用或次数阻止载入。

            if (MergeRequired != 2)
                errors.Add($"merge.required={MergeRequired}，规格是 2 合 1（2026-12-05 BATON_4 起原地升星）");
            if (MaxStar != 3)
                errors.Add($"merge.max_star={MaxStar}，规格是满 3 星");
            if (StarAttack == null || StarAttack.Length != 3 || StarHp == null || StarHp.Length != 3 ||
                StarPop == null || StarPop.Length != 3 || StarArmorAdd == null || StarArmorAdd.Length != 3)
                errors.Add("star_tiers 的四个数组（hp_mult / attack_mult / pop_mult / armor_add）都必须是 3 项（1/2/3 星）");
            else if (Math.Abs(StarAttack[0] - 1.0) > 1e-9 || Math.Abs(StarHp[0] - 1.0) > 1e-9 ||
                     Math.Abs(StarPop[0] - 1.0) > 1e-9)
                errors.Add("1 星倍率必须是 1.0（新造出来不该有隐藏加成）");
            if (StarCostMult == null || StarCostMult.Length != 3 || StarCostMult[0] < 1.0)
                errors.Add("merge.star_cost_mult 必须是 3 项且首项 >= 1.0");
            errors.AddRange(ValidateStarTiers(units));

            if (Cols < 1 || Cols > 12) errors.Add($"board.cols={Cols} 越界（1..12）");
            if (FootprintRatio < 0.38 || FootprintRatio > 0.44)
                errors.Add($"placement.footprint_ratio={FootprintRatio} 越界（0.38..0.44）");
            if (TowerPreviewMaxSlots < 1 || TowerPreviewMaxSlots > PlanningTowerPreview.MaxSlots)
                errors.Add($"placement.tower_preview_max_slots={TowerPreviewMaxSlots} 越界（1..{PlanningTowerPreview.MaxSlots}）");
            // 2026-12-17 CAMP_REFORGE_03：正式棋盘 = 九格（A 排 5 格 + B 排 4 格，居中错位半格）。
            if (Topology != Grid9Topology.TopologyId)
                errors.Add($"board.topology='{Topology}' 非法（正式拓扑 = {Grid9Topology.TopologyId}）");
            if (Cols != 5 || Rows != 2)
                errors.Add($"board 正式规格是九格（A 排 5 列 + B 排 4 列，共 2 行），现在是 cols={Cols} rows={Rows}");

            // 开局预设（CAMP_REFORGE_06B）：正式九格空盘开局 = board.start=[]（允许空数组 / 不写）。
            // 若显式写了开局条目（仅测试夹具 / 历史兼容），仍逐条校验：不能回退 keep、不能越界 / 重复 / 未定义。
            int startBases = 0, startEntries = 0;
            var usedCells = new HashSet<string>(StringComparer.Ordinal);
            foreach (var sb in StartBuildings)
            {
                if (!Buildings.TryGetValue(sb.Building, out BuildingDef b))
                {
                    errors.Add($"开局建筑 {sb.Building} 未定义");
                    continue;
                }
                if (b.Kind == BuildingKinds.Keep) { startBases += 1; continue; }
                if (!sb.IsKeep && !b.Buildable)
                    errors.Add($"开局建筑 {sb.Building} 不可建造（buildable=false）");
                if (sb.IsKeep) continue;
                if (Grid9Topology.TileAt(sb.Col, sb.Row) == 0)
                    errors.Add($"开局建筑 {sb.Building} 的 (col,row)=({sb.Col},{sb.Row}) 不在九格正式拓扑内");
                else if (!usedCells.Add($"{sb.Col},{sb.Row}"))
                    errors.Add($"开局建筑 ({sb.Col},{sb.Row}) 重复");
                startEntries += 1;
            }
            if (startBases != 0)
                errors.Add($"开局不该再有 3D 基地（kind=keep）开局建筑，现在是 {startBases}");
            if (startEntries > Grid9Topology.CellCount)
                errors.Add($"开局建筑数量 {startEntries} 超过九格上限 {Grid9Topology.CellCount}");

            foreach (var kv in Buildings)
            {
                var b = kv.Value;
                if (string.IsNullOrEmpty(b.Id)) errors.Add("建筑缺 id");
                if (string.IsNullOrEmpty(b.Tag)) errors.Add($"建筑 {b.Id} 缺 tag");
                if (!BuildingKinds.IsValid(b.Kind))
                    errors.Add($"建筑 {b.Id} 的 kind={b.Kind} 非法（keep/producer/economy/support/defense）");
                if (!CombatTypes.IsValidArmor(b.ArmorType))
                    errors.Add($"建筑 {b.Id} 的 armor_type 非法");
                if (b.Hp <= 0.0) errors.Add($"建筑 {b.Id} 的 hp<=0");
                if (b.Strategies.Count == 0 && b.Kind != BuildingKinds.Keep)
                    errors.Add($"建筑 {b.Id} 没挂任何策略（strategies 为空）");
                for (int i = 0; i < b.Strategies.Count; i++)
                {
                    string sid = b.Strategies[i];
                    if (string.IsNullOrWhiteSpace(sid))
                        errors.Add($"建筑 {b.Id} 的 strategies 里有空 id");
                    else if (!TileStrategyTable.ContainsKey(sid))
                        errors.Add($"建筑 {b.Id} 的策略 {sid} 不在 tile_strategies.entries 里");
                }
                // 产能建筑/防御建筑必须至少有一条**主动**策略，否则它永远接不了牌。
                if ((b.Kind == BuildingKinds.Producer || b.Kind == BuildingKinds.Defense) &&
                    b.ActiveStrategies.Count == 0)
                    errors.Add($"{b.Kind} 建筑 {b.Id} 没有主动策略（永远接不了策略牌）");
                // CAMP_REFORGE_05A：每条主动命令都必须有基础产量（建筑决定基础生产内容）。
                // 缺一条 = 这张通用命令牌落到它身上会"看着合法却产不出东西"，必须在 --check 红。
                for (int i = 0; i < b.ActiveStrategies.Count; i++)
                {
                    string cmd = b.ActiveStrategies[i];
                    if (b.BaseProductionFor(cmd) == null)
                        errors.Add($"建筑 {b.Id} 的主动策略 {cmd} 没有 base_production（接得了牌却产不出兵/塔）");
                }
                for (int i = 0; i < b.BaseProduction.Count; i++)
                {
                    BuildingBaseProduction bp = b.BaseProduction[i];
                    if (string.IsNullOrEmpty(bp.Command))
                        errors.Add($"建筑 {b.Id} 的 base_production[{i}] 缺 command");
                    else if (!b.HasTileStrategy(bp.Command))
                        errors.Add($"建筑 {b.Id} 的 base_production[{i}].command={bp.Command} 不是本建筑的主动策略");
                    if (string.IsNullOrEmpty(bp.UnitId))
                    {
                        errors.Add($"建筑 {b.Id} 的 base_production[{i}] 缺 unit_id");
                    }
                    else
                    {
                        UnitDef bu = units != null ? units.Get(bp.UnitId) : null;
                        if (bu == null) errors.Add($"建筑 {b.Id} 的 base_production[{i}] → 未定义单位 {bp.UnitId}");
                        else if (!bu.Enabled) errors.Add($"建筑 {b.Id} 的 base_production[{i}] → 单位 {bp.UnitId} 已禁用");
                        else if (!string.IsNullOrEmpty(bp.Command) && TileStrategyTable.ContainsKey(bp.Command) &&
                                 !StrategyAllows(bp.Command, bp.UnitId))
                            errors.Add($"建筑 {b.Id} 的基础产量 {bp.UnitId} 不在策略 {bp.Command} 允许的 unit_ids 里");
                    }
                    if (bp.Counts == null || bp.Counts.Length != 3)
                    {
                        errors.Add($"建筑 {b.Id} 的 base_production[{i}].counts 必须是 3 档（1★/2★/3★）");
                    }
                    else
                    {
                        for (int s = 0; s < bp.Counts.Length; s++)
                        {
                            if (bp.Counts[s] < 1 || bp.Counts[s] > 12)
                                errors.Add($"建筑 {b.Id} 的 base_production[{i}].counts[{s + 1}★]={bp.Counts[s]} 越界（1..12）");
                        }
                    }
                }
                if (b.Kind != BuildingKinds.Producer && b.Kind != BuildingKinds.Defense &&
                    b.ActiveStrategies.Count > 0)
                    errors.Add($"非产能/防御建筑 {b.Id} 不该挂主动策略（{string.Join("/", b.ActiveStrategies)}）");
                var seenActiveIds = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < b.ActiveActions.Count; i++)
                {
                    BuildingActiveActionDef aa = b.ActiveActions[i];
                    if (string.IsNullOrWhiteSpace(aa.Id) || !seenActiveIds.Add(aa.Id))
                        errors.Add($"建筑 {b.Id} 的 active_actions[{i}] id 为空或重复（{aa.Id}）");
                    if (string.IsNullOrEmpty(aa.StrategyId) || !TileStrategyTable.ContainsKey(aa.StrategyId))
                        errors.Add($"建筑 {b.Id} 主动行动 {aa.Id} 的 strategy_id 不在策略表（{aa.StrategyId}）");
                    if (!StrategyScopes.IsValid(aa.TargetScope))
                        errors.Add($"建筑 {b.Id} 主动行动 {aa.Id} 的 target_scope={aa.TargetScope} 非法");
                    if (!string.IsNullOrEmpty(aa.TargetCapability) &&
                        !BuildingCapabilities.IsValidTargetFilter(aa.TargetCapability))
                        errors.Add($"建筑 {b.Id} 主动行动 {aa.Id} 的 target_capability={aa.TargetCapability} 非法");
                    if (aa.GrantStar < 0 || aa.GrantStar > MaxStar || aa.GrantTurns < 0 || aa.GrantUses < 0)
                        errors.Add($"建筑 {b.Id} 主动行动 {aa.Id} 的 grant_star/grant_turns/grant_uses 越界（须 ≥0，grant_star ≤ {MaxStar}）");
                }
                if (b.Economy != null)
                {
                    if (b.Kind != BuildingKinds.Economy)
                        errors.Add($"建筑 {b.Id} 有 economy 但 kind={b.Kind}（应为 economy）");
                    foreach (int v in b.Economy.CpPerPlanning)
                        if (v < 0 || v > 6) errors.Add($"建筑 {b.Id} 的 economy.cp_per_planning={v} 越界（0..6）");
                }
            }

            // 策略表：触发方式 / 作用域 / 效果 / 卡类型全部自洽。
            foreach (var kv in TileStrategyTable)
            {
                TileStrategyDef s = kv.Value;
                if (!StrategyTriggerModes.IsValid(s.TriggerMode))
                    errors.Add($"策略 {kv.Key} 的 trigger_mode='{s.TriggerMode}' 非法（active/passive）");
                if (!StrategyScopes.IsValid(s.TargetScope))
                    errors.Add($"策略 {kv.Key} 的 target_scope='{s.TargetScope}' 非法（self/self_only/vertical_neighbors/horizontal_neighbors/cross_neighbors/same_row/same_row_adjacent/same_row_both_adjacent/self_and_same_row_both_adjacent/same_row_leftmost/same_row_rightmost/same_row_all/targeted_tile）");
                if (s.FirstPerRound && !s.IsPassive)
                    errors.Add($"策略 {kv.Key} 的 first_per_round 只能用于被动策略");
                if (s.IsActive)
                {
                    if (s.CardTypes.Count == 0)
                        errors.Add($"主动策略 {kv.Key} 没有声明接受哪些 card_type");
                    for (int i = 0; i < s.CardTypes.Count; i++)
                    {
                        if (!CardKinds.IsValid(s.CardTypes[i]))
                            errors.Add($"主动策略 {kv.Key} 的 card_types 含非法值 {s.CardTypes[i]}");
                    }
                    if (s.Effects.Count > 0 || s.EffectsByStar.Count > 0)
                        errors.Add($"主动策略 {kv.Key} 不该带 effects（主动策略的产出由卡牌 spawn_entries 决定）");
                    if (s.TargetScope != StrategyScopes.Self && s.TargetScope != StrategyScopes.SelfOnly)
                        errors.Add($"主动策略 {kv.Key} 的 target_scope 必须是 self / self_only");
                }
                else
                {
                    if (!TriggerBus.IsValidTrigger(s.TriggerEvent))
                        errors.Add($"被动策略 {kv.Key} 的 trigger_event='{s.TriggerEvent}' 非法");
                    if (s.Effects.Count == 0 && s.EffectsByStar.Count == 0)
                        errors.Add($"被动策略 {kv.Key} 没有 effects（等于什么都不做）");
                    for (int i = 0; i < s.Effects.Count; i++)
                    {
                        if (!s.Effects[i].IsValid(out string effError))
                            errors.Add($"被动策略 {kv.Key} 的 effects[{i}]：{effError}");
                    }
                    // BATON_12：按星级的效果表必须正好 3 档，且每一档至少一条合法效果。
                    if (s.EffectsByStar.Count > 0 && s.EffectsByStar.Count != 3)
                        errors.Add($"被动策略 {kv.Key} 的 effects_by_star 必须是 3 档（1★/2★/3★），现在是 {s.EffectsByStar.Count}");
                    for (int star = 0; star < s.EffectsByStar.Count; star++)
                    {
                        var bucket = s.EffectsByStar[star];
                        if (bucket.Count == 0)
                            errors.Add($"被动策略 {kv.Key} 的 effects_by_star[{star + 1}★] 是空的");
                        for (int i = 0; i < bucket.Count; i++)
                        {
                            if (!bucket[i].IsValid(out string effError))
                                errors.Add($"被动策略 {kv.Key} 的 effects_by_star[{star + 1}★][{i}]：{effError}");
                        }
                    }
                    // BATON_B：显式三档 —— 每颗星都要有至少一条生效效果，且解析后的值必须合法。
                    if (s.HasStarValues)
                    {
                        for (int star = 1; star <= 3; star++)
                        {
                            IReadOnlyList<StrategyEffect> resolved = s.EffectsOf(star);
                            if (resolved.Count == 0)
                                errors.Add($"被动策略 {kv.Key} 的 {star}★ 档没有任何生效效果（star_values 全 0？）");
                            for (int i = 0; i < resolved.Count; i++)
                            {
                                if (!resolved[i].IsValid(out string effError))
                                    errors.Add($"被动策略 {kv.Key} 的 {star}★ 解析后 effects[{i}]：{effError}");
                            }
                        }
                    }
                    if (s.CardTypes.Count > 0)
                        errors.Add($"被动策略 {kv.Key} 不该写 card_types（它不接受卡牌）");
                    // BATON_09A：same_row_adjacent 仍强制要求合法 target_capability（R1 农场/铁匠铺左优先单格）；
                    // 双邻 / 自身+双邻 / 最左 / 最右 / 同排全部 / 跨行错位相邻可选填 target_capability（空 = 不按能力筛）；
                    // 其余作用域（self / same_row / targeted_tile 等）不许写 target_capability。
                    if (StrategyScopes.RequiresTargetCapability(s.TargetScope))
                    {
                        if (!BuildingCapabilities.IsValidTargetFilter(s.TargetCapability))
                            errors.Add($"策略 {kv.Key} 的 target_scope={s.TargetScope} 必须写合法 target_capability" +
                                       $"（{string.Join("/", BuildingCapabilities.TargetFilters)}），现在是 '{s.TargetCapability}'");
                    }
                    else if (!string.IsNullOrEmpty(s.TargetCapability))
                    {
                        if (!StrategyScopes.AllowsTargetCapability(s.TargetScope))
                            errors.Add($"策略 {kv.Key} 只有 same_row_adjacent / same_row_both_adjacent 才写 target_capability（当前作用域 {s.TargetScope} 不支持 target_capability）");
                        else if (!BuildingCapabilities.IsValidTargetFilter(s.TargetCapability))
                            errors.Add($"策略 {kv.Key} 的 target_scope={s.TargetScope} 必须写合法 target_capability" +
                                       $"（{string.Join("/", BuildingCapabilities.TargetFilters)}），现在是 '{s.TargetCapability}'");
                    }
                    // grant_capability：被授予的能力必须是一条真实存在的**主动策略**，且允许产出它带的兵种。
                    var seenGrant = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
                    for (int i = 0; i < s.Effects.Count; i++)
                        ValidateCapabilityGrant(kv.Key, s.Effects[i], units, seenGrant, errors);
                    for (int star = 0; star < s.EffectsByStar.Count; star++)
                        for (int i = 0; i < s.EffectsByStar[star].Count; i++)
                            ValidateCapabilityGrant(kv.Key, s.EffectsByStar[star][i], units, seenGrant, errors);
                }
                if (!StrategyUnitFilters.IsValid(s.TargetUnits))
                    errors.Add($"策略 {kv.Key} 的 target_units='{s.TargetUnits}' 非法（all/troops/towers）");
                if (s.TargetUnits != StrategyUnitFilters.All && s.IsActive)
                    errors.Add($"主动策略 {kv.Key} 不该写 target_units（它只负责准入）");
                if ((s.TargetScope == StrategyScopes.SameRow || StrategyScopes.IsAdjacentScope(s.TargetScope)) && s.IsActive)
                    errors.Add($"主动策略 {kv.Key} 不能用 {s.TargetScope}（同排被动只给被动策略）");
            }

            var seenCards = new HashSet<string>(StringComparer.Ordinal);
            int buildCards = 0, troopDecks = 0, towerDecks = 0, generalCards = 0, deckSize = 0;
            foreach (var kv in Cards)
            {
                var c = kv.Value;
                if (string.IsNullOrEmpty(c.Id)) errors.Add("卡缺 id");
                if (!seenCards.Add(c.Id)) errors.Add($"卡 {c.Id} 重复");
                if (string.IsNullOrWhiteSpace(c.DisplayName)) errors.Add($"卡 {c.Id} 缺 display_name");
                if (c.Count < 0) errors.Add($"卡 {c.Id} 的 count<0（0 = 只在奖励池，不进初始牌堆）");
                if (c.CostCp < 0) errors.Add($"卡 {c.Id} 的 cost_cp<0");
                if (c.BuildingStar < 1 || c.BuildingStar > MaxStar)
                    errors.Add($"卡 {c.Id} 的 building_star={c.BuildingStar} 越界（1..{MaxStar}）");
                // 3 CP 经济：单张牌的费用不能超过一轮的全部能量（否则抽到就是死牌）。
                if (CpCap > 0 && c.CostCp > CpCap)
                    errors.Add($"卡 {c.Id} 的 cost_cp={c.CostCp} 超过单轮 CP 上限 {CpCap}（会变成死牌）");
                if (!CardLifecycles.IsValid(c.Lifecycle)) errors.Add($"卡 {c.Id} 的 lifecycle 非法");
                if (!CardRarities.IsValid(c.Rarity))
                    errors.Add($"卡 {c.Id} 的 rarity={c.Rarity} 非法（common/uncommon/rare）");
                if (c.Abolish != "" && c.Abolish != "random" && c.Abolish != "choose")
                    errors.Add($"卡 {c.Id} 的 abolish={c.Abolish} 非法（空/random/choose）");
                // 诅咒 / 状态牌（BATON_F）：不可打出 → 只能是一张没有产出、没有建筑、没有目标格的通用牌；
                // 且不许出现在初始牌堆里（count 必须是 0，只能由事件塞入）。
                if (c.Curse && !c.Unplayable)
                    errors.Add($"诅咒 {c.Id} 必须 unplayable=true（否则玩家能白打掉它）");
                if (c.Unplayable)
                {
                    if (c.Kind != CardKind.General)
                        errors.Add($"不可打出的牌 {c.Id} 必须是 general（诅咒/状态牌）");
                    if (c.SpawnsEntities || !string.IsNullOrEmpty(c.Building))
                        errors.Add($"不可打出的牌 {c.Id} 不许有 spawn_entries / building");
                    if (c.Count > 0)
                        errors.Add($"不可打出的牌 {c.Id} 的 count 必须是 0（只能由事件塞入牌组）");
                }
                if (!string.IsNullOrEmpty(c.CurseHandEndMode) &&
                    c.CurseHandEndMode != "lose_hp" && c.CurseHandEndMode != "draw_penalty")
                    errors.Add($"卡 {c.Id} 的 curse_hand_end.mode={c.CurseHandEndMode} 非法（lose_hp/draw_penalty）");
                if (!string.IsNullOrEmpty(c.CurseHandEndMode) && c.CurseHandEndValue < 1)
                    errors.Add($"卡 {c.Id} 的 curse_hand_end.value 必须 ≥ 1");
                // 永久牌：必须 power（不进任何牌堆区），且必须有可常驻的效果。
                if (c.Permanent && c.Lifecycle != CardLifecycles.Power)
                    errors.Add($"永久牌 {c.Id} 的 lifecycle 必须是 power（现在是 {c.Lifecycle}）");
                // 原子效果（BATON_12）：每条都要合法，状态类必须能在 status_effects.json 里找到。
                for (int i = 0; i < c.Ops.Count; i++)
                {
                    if (!c.Ops[i].IsValid(out string opError))
                    {
                        errors.Add($"卡 {c.Id} 的 ops[{i}]：{opError}");
                        continue;
                    }
                    if (statuses != null && !string.IsNullOrEmpty(c.Ops[i].StatusId) &&
                        !statuses.IsValidId(c.Ops[i].StatusId))
                        errors.Add($"卡 {c.Id} 的 ops[{i}] 引用了未注册状态 {c.Ops[i].StatusId}");
                }
                // 锻造升级：只校验"写了的那部分"，没写的沿用基础卡。
                if (c.Upgrade != null && c.Upgrade.Present)
                {
                    CardUpgradeDef up = c.Upgrade;
                    if (up.CostCp >= 0 && up.CostCp > CpCap)
                        errors.Add($"卡 {c.Id} 的 upgrade.cost_cp={up.CostCp} 超过 CP 上限 {CpCap}");
                    if (up.BuildingStar > MaxStar)
                        errors.Add($"卡 {c.Id} 的 upgrade.building_star={up.BuildingStar} 越界（1..{MaxStar}）");
                    if (!string.IsNullOrEmpty(up.Abolish) && up.Abolish != "random" && up.Abolish != "choose")
                        errors.Add($"卡 {c.Id} 的 upgrade.abolish={up.Abolish} 非法（空/random/choose）");
                    if (!string.IsNullOrEmpty(up.Rarity) && !CardRarities.IsValid(up.Rarity))
                        errors.Add($"卡 {c.Id} 的 upgrade.rarity={up.Rarity} 非法");
                    for (int i = 0; i < up.SpawnEntries.Count; i++)
                    {
                        SpawnEntry e = up.SpawnEntries[i];
                        if (units != null && units.Get(e.UnitId) == null)
                            errors.Add($"卡 {c.Id} 的 upgrade.spawn_entries[{i}] 引用了未定义单位 {e.UnitId}");
                        if (e.Count < 1 || e.Count > 12)
                            errors.Add($"卡 {c.Id} 的 upgrade.spawn_entries[{i}].count={e.Count} 越界（1..12）");
                    }
                    for (int i = 0; i < up.Ops.Count; i++)
                    {
                        if (!up.Ops[i].IsValid(out string opError))
                            errors.Add($"卡 {c.Id} 的 upgrade.ops[{i}]：{opError}");
                        else if (statuses != null && !string.IsNullOrEmpty(up.Ops[i].StatusId) &&
                                 !statuses.IsValidId(up.Ops[i].StatusId))
                            errors.Add($"卡 {c.Id} 的 upgrade.ops[{i}] 引用了未注册状态 {up.Ops[i].StatusId}");
                    }
                }
                // 拖拽出牌的目标模式：必须是合法枚举之一（缺省也算错 —— 界面不许猜）。
                if (!CardTargetModes.IsValid(c.TargetMode))
                {
                    errors.Add($"卡 {c.Id} 的 target_mode='{c.TargetMode}' 非法（必须是 {CardTargetModes.List()}）");
                }
                if (!string.IsNullOrEmpty(c.TargetModeFree) && !CardTargetModes.IsValid(c.TargetModeFree))
                {
                    errors.Add($"卡 {c.Id} 的 target_mode_when_free='{c.TargetModeFree}' 非法（必须是 {CardTargetModes.List()}）");
                }
                else if (!string.IsNullOrEmpty(c.TargetModeFree) && c.Kind != CardKind.Build)
                {
                    errors.Add($"卡 {c.Id} 写了 target_mode_when_free，但它不是建造牌（本轮免费牌只会是建造牌）");
                }
                if ((int)c.Kind < 0)
                {
                    errors.Add($"卡 {c.Id} 的 card_type 非法");
                    continue;
                }
                if (!CardKinds.IsValid(c.CardType) || CardKinds.NameOf(c.Kind) != c.CardType)
                    errors.Add($"卡 {c.Id} 的 card_type 与解析结果不一致（{c.CardType} / {c.Kind}）");
                deckSize += c.Count;

                if (c.SpawnsEntities)
                {
                    // 计数口径 = **副本数**（count），不是卡定义数：队列里实际有几张牌。
                    if (c.TowerCard) towerDecks += c.Count; else troopDecks += c.Count;
                    if (c.TargetMode != CardTargetModes.StrategyTile)
                    {
                        errors.Add($"{c.CardType} 牌 {c.Id} 的 target_mode 必须是 " +
                                   $"{CardTargetModes.StrategyTile}（要指向带 required_tile_strategy 的格子）");
                    }
                    if (string.IsNullOrEmpty(c.RequiredTileStrategy))
                    {
                        errors.Add($"{c.CardType} 牌 {c.Id} 缺 required_tile_strategy（地块策略是唯一落点口径）");
                    }
                    else
                    {
                        if (!TileStrategyTable.TryGetValue(c.RequiredTileStrategy, out TileStrategyDef sdef))
                            errors.Add($"{c.CardType} 牌 {c.Id} 的 required_tile_strategy={c.RequiredTileStrategy} 不在策略表里");
                        else if (!sdef.CardTypes.Contains(c.CardType))
                            errors.Add($"{c.CardType} 牌 {c.Id} 挂在 {c.RequiredTileStrategy} 上，但那条策略不接受 {c.CardType}");
                        int granted = 0;
                        foreach (var bd in Buildings.Values)
                            if (bd.HasTileStrategy(c.RequiredTileStrategy)) granted++;
                        if (granted == 0)
                            errors.Add($"{c.CardType} 牌 {c.Id} 的 required_tile_strategy={c.RequiredTileStrategy} 没有任何建筑授予");
                    }
                    if (c.SpawnEntries.Count == 0 && !HasAnyProduction(c))
                    {
                        errors.Add($"{c.CardType} 牌 {c.Id} 缺 spawn_entries / production（产不出任何东西）");
                    }
                    for (int i = 0; i < c.SpawnEntries.Count; i++)
                    {
                        SpawnEntry e = c.SpawnEntries[i];
                        if (string.IsNullOrEmpty(e.UnitId))
                        {
                            errors.Add($"{c.CardType} 牌 {c.Id} 的 spawn_entries[{i}] 缺 unit_id");
                            continue;
                        }
                        UnitDef u = units != null ? units.Get(e.UnitId) : null;
                        if (u == null) { errors.Add($"{c.CardType} 牌 {c.Id} → 未定义单位 {e.UnitId}"); continue; }
                        if (!u.Enabled) errors.Add($"{c.CardType} 牌 {c.Id} → 单位 {e.UnitId} 已禁用");
                        if (e.Count < 1 || e.Count > 12)
                            errors.Add($"{c.CardType} 牌 {c.Id} 的 spawn_entries[{i}].count={e.Count} 越界（1..12）");
                        // 兵/塔不再由卡类型区分（三类卡里只有 strategy），但一张牌**不能混产**：
                        // 布阵分层与「塔不进光点池」都要靠这个布尔判定。
                        if (u.IsTower != c.TowerCard)
                            errors.Add($"{c.CardType} 牌 {c.Id} 同时产塔和产兵（{e.UnitId}）；阵位分层无法判定，必须拆成两张卡");
                        if (!string.IsNullOrEmpty(c.RequiredTileStrategy) &&
                            !StrategyAllows(c.RequiredTileStrategy, e.UnitId) && TileStrategyTable.ContainsKey(c.RequiredTileStrategy))
                            errors.Add($"{c.CardType} 牌 {c.Id} 的 {e.UnitId} 不在策略 {c.RequiredTileStrategy} 允许的 unit_ids 里");
                    }
                    if (c.Lifecycle != CardLifecycles.Normal && c.Lifecycle != CardLifecycles.Exhaust &&
                        c.Lifecycle != CardLifecycles.TempFreeThisTurn)
                        errors.Add($"{c.CardType} 牌 {c.Id} 必须 normal / exhaust / temp_free_this_turn（BATON_12：征召可废除）");
                    if (c.SpawnEntries.Count > 0 && (c.Units < 1 || c.Units > 12))
                        errors.Add($"{c.CardType} 牌 {c.Id} 的 spawn_entries 总人数={c.Units} 越界（1..12）");
                    // CAMP_REFORGE_05A：生产命令（命令决定本次生产方式）逐项校验。
                    errors.AddRange(ValidateCardProduction(c, units));
                }
                else
                {
                    switch (c.Kind)
                    {
                        case CardKind.Build:
                            buildCards += c.Count;
                            if (!Buildings.TryGetValue(c.Building, out BuildingDef bdef))
                            {
                                errors.Add($"建造牌 {c.Id} → 未定义建筑 {c.Building}");
                            }
                            else if (!bdef.Buildable)
                            {
                                errors.Add($"建造牌 {c.Id} → 建筑 {c.Building} 不可建造");
                            }
                            if (c.Lifecycle != CardLifecycles.Normal)
                                errors.Add($"建造牌 {c.Id} 必须 lifecycle=normal（BATON_08：打出后进入弃牌堆，不再废除）");
                            if (c.TargetMode == CardTargetModes.FriendlyRecruitTile ||
                                c.TargetMode == CardTargetModes.StrategyTile)
                                errors.Add($"建造牌 {c.Id} 不能用 {c.TargetMode}（那是策略卡的落点口径）");
                            // 死牌保护（反向验错靶子）：任意星级的恢复费用都必须 ≤ 单轮 CP 上限。
                            for (int star = 1; star <= Math.Max(MaxStar, 1); star++)
                            {
                                int restored = CostForStar(c.CostCp, star);
                                if (CpCap > 0 && restored > CpCap)
                                    errors.Add($"建造牌 {c.Id} 的 ★{star} 恢复费用 {restored} 超过 CP 上限 {CpCap}（死牌）");
                            }
                            break;

                        case CardKind.General:
                            generalCards++;
                            // 通用牌：必须显式挂一个已定义的效果（legacy strategies 或 BATON_12 的 ops），否则就是死牌。
                            // BATON_F：诅咒 / 状态牌是"不可打出"的牌，效果就是占手牌，不要求 effect/ops。
                            bool hasOps = c.Ops.Count > 0 || (c.HasUpgrade && c.Upgrade.Ops.Count > 0);
                            if (!c.Unplayable && string.IsNullOrEmpty(c.Effect) && !hasOps)
                                errors.Add($"通用牌 {c.Id} 必须显式写 effect 或 ops（不许空牌）");
                            else if (!string.IsNullOrEmpty(c.Effect) && c.IsPower && !Strategies.ContainsKey(c.Effect))
                                errors.Add($"power 牌 {c.Id} 的 effect='{c.Effect}' 不在 strategies 里（常驻效果只能走这张表）");
                            else if (!string.IsNullOrEmpty(c.Effect) && !c.IsPower &&
                                     !Strategies.ContainsKey(c.Effect) && !HasMechanic(c.Effect))
                                errors.Add($"通用牌 {c.Id} 的 effect='{c.Effect}' 既不在 strategies 也不在 mechanics 里（死牌）");
                            if (c.SpawnEntries.Count > 0)
                                errors.Add($"通用牌 {c.Id} 不该有 spawn_entries（它不产实体）");
                            if (c.StatusCard && c.Count > 0)
                                errors.Add($"状态牌 {c.Id} 的 count 必须为 0（不进初始牌堆）");
                            if (c.IsPower)
                            {
                                if (c.TargetMode != CardTargetModes.NoneGlobal)
                                    errors.Add($"power 牌 {c.Id} 必须 target_mode={CardTargetModes.NoneGlobal}（常驻效果不指格子）");
                                if (c.Count > 0 && string.IsNullOrEmpty(c.Effect) && !hasOps)
                                    errors.Add($"power 牌 {c.Id} 没有可生效的常驻效果");
                            }
                            else if (c.Lifecycle != CardLifecycles.Normal && c.Lifecycle != CardLifecycles.Exhaust)
                            {
                                // BATON_12：通用牌可以是 normal（回弃牌堆）或 exhaust（战吼/震慑/黏液 → 废牌堆）。
                                errors.Add($"通用牌 {c.Id} 只有 normal / exhaust / power 三种生命周期");
                            }
                            break;
                    }
                }
            }

            foreach (var kv in Strategies)
            {
                if (kv.Value.TrainCountMult < 1.0 || kv.Value.TrainCountMult > 3.0)
                    errors.Add($"战术 {kv.Key} 的 train_count_mult={kv.Value.TrainCountMult} 越界（1.0..3.0）");
            }

            // CAMP_REFORGE_06A：正式初始牌组 = 只读 cards[].count（MakeDeck）。
            //   · 普通建造牌（kind=build）不进入初始牌组，但定义 / 建造功能 / 测试调用必须保留（count=0）；
            //   · 仍须有可产兵 / 可立塔的策略牌与至少一张建造牌定义；具体份数以数据为准，不在此写死档位。
            int buildDefs = 0;
            foreach (var kv in Cards) if (kv.Value.Kind == CardKind.Build) buildDefs += 1;
            // BATON_08：普通建造牌重新进入正式初始牌组 / 奖励循环（不再强制 count=0）。
            _ = buildCards;
            if (buildDefs == 0) errors.Add("缺少建造牌定义（建造功能与后续迁移数据必须保留）");
            if (troopDecks == 0) errors.Add("没有产兵策略牌（strategy）");
            if (towerDecks == 0) errors.Add("没有立塔策略牌（strategy）");
            if (deckSize < OpeningDraw)
                errors.Add($"牌堆只有 {deckSize} 张，少于首轮抽牌数 {OpeningDraw}");
            if (DeckSizeDeclared >= 0 && DeckSizeDeclared != deckSize)
                errors.Add($"deck.size={DeckSizeDeclared} 与实际初始牌堆份数之和 {deckSize} 不一致");
            _ = generalCards;

            // 机制总线：数据驱动定义必须自洽
            errors.AddRange(MechanicBus.Validate(Mechanics));
            return errors;
        }
    }
}
