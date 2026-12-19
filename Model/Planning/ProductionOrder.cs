using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 正式生产命令的四种方式（CAMP_REFORGE_05A 的唯一词表）。
    ///
    /// 口径（01_GAMEPLAY_SPEC §3 与 05A 任务书一致）：
    ///   · <see cref="Base"/>    普通征募 / 普通工事 —— 产出 = **落点建筑**按星级给出的基础主体；
    ///   · <see cref="Convert"/> 完整转换 —— 主体整体变成命令写明的兵种与人数（结果里没有原主体）；
    ///   · <see cref="Replace"/> 指定部分替换 —— 等人数替换掉主体里最多 N 名，剩下的主体保留；
    ///   · <see cref="Add"/>     追加 —— 原主体保留，另外加命令写明的单位。
    ///
    /// **建筑决定基础生产内容，命令决定本次生产方式**：
    /// 训练 / 防守两张通用牌只写 `"mode": "base"`，一个数字都不写死。
    /// </summary>
    public static class ProductionModes
    {
        public const string Base = "base";
        public const string Convert = "convert";
        public const string Replace = "replace";
        public const string Add = "add";

        public static readonly string[] All = { Base, Convert, Replace, Add };

        public static bool IsValid(string m)
        {
            for (int i = 0; i < All.Length; i++)
                if (string.Equals(All[i], m, StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>这条命令方式要不要写 entries（base 不许写；其余三种必须写）。</summary>
        public static bool NeedsEntries(string m) => m != Base;
    }

    /// <summary>
    /// 一条生产结果的**来源口径**（预览、正式生产、快照、面板读同一套字符串）。
    ///
    /// 必须区分"主体 / 替换后的主体 / 命令追加 / 外部追加" —— 否则玩家看不出这 6 名步兵里
    /// 哪 4 名是兵营给的、哪 2 名是农场给的；回响、快照与后续支援也无从追溯。
    /// </summary>
    public static class ProductionOrigins
    {
        /// <summary>落点建筑的基础主体（普通征募 / 工事）。</summary>
        public const string Base = "base";
        /// <summary>完整转换后的主体（命令写明的兵种与人数）。</summary>
        public const string Converted = "converted";
        /// <summary>被替换成目标兵种的那一部分主体。</summary>
        public const string Replaced = "replaced";
        /// <summary>替换之后**保留下来**的原主体。</summary>
        public const string ReplacedLeft = "replaced_left";
        /// <summary>命令追加（主体保留 + 额外增加）。</summary>
        public const string CommandAdd = "command_add";
        /// <summary>外部追加：农场给养（固定步兵，一次正式征募响应一次）。</summary>
        public const string ExternalFarm = "external_farm";
        /// <summary>外部追加：常驻词条的"每次训练额外产 X"（全面动员）。</summary>
        public const string Permanent = "permanent";
        /// <summary>外部追加：建筑被动策略的固定额外兵种（旧地面军团 / 箭术专精的实现保留）。</summary>
        public const string StrategyBonus = "strategy_bonus";
        /// <summary>
        /// CAMP_REFORGE_05B：由**其他建筑的临时能力授予**产出的基础主体（伐木场 → 临时工事）。
        /// `OriginBuilding*` 记授予来源（伐木场），`SourceBuilding*` 仍是实际发动命令的产能建筑。
        /// </summary>
        public const string GrantedFortify = "granted_fortify";

        /// <summary>这条结果算不算"主体"（吃首次主体效果；外部追加不算）。</summary>
        public static bool IsBody(string origin)
        {
            return origin == Base || origin == Converted || origin == Replaced || origin == ReplacedLeft;
        }
    }

    /// <summary>
    /// 命令级的一条产出（`cards[].production.entries[]`，也可出现在 `upgrade.production`）。
    /// `Star = 0` = 继承实际发动建筑的星级；显式值 = 按命令配置。
    /// </summary>
    public sealed class ProductionEntry
    {
        public string UnitId = "";
        public int Count = 1;
        public int Star;

        public string Describe() => $"{UnitId}×{Count}" + (Star > 0 ? $"★{Star}" : "");
    }

    /// <summary>
    /// 卡牌的生产命令（`cards[].production`）—— **卡面不写死人数**，只写"这次怎么产"。
    /// 缺这个对象 = 旧卡：按 `spawn_entries` 当"完整转换"处理（人数一个不改地迁移）。
    /// </summary>
    public sealed class CardProductionDef
    {
        public bool Present;
        /// <summary>base / convert / replace / add（<see cref="ProductionModes"/>）。</summary>
        public string Mode = ProductionModes.Base;
        public readonly List<ProductionEntry> Entries = new List<ProductionEntry>();

        public string Describe()
        {
            if (Entries.Count == 0) return Mode;
            var parts = new List<string>();
            for (int i = 0; i < Entries.Count; i++) parts.Add(Entries[i].Describe());
            return Mode + ":" + string.Join("+", parts);
        }
    }

    /// <summary>
    /// 建筑的基础产量（`buildings[].base_production[]`）—— **建筑决定基础生产内容**的唯一真源。
    ///
    /// 一条 = 某条主动命令（tile strategy id，例如 recruit / fortify）在该建筑上的
    /// 1★/2★/3★ 基础兵种与人数。数值只写 `Content/data/planning.json`，代码只读。
    /// </summary>
    public sealed class BuildingBaseProduction
    {
        /// <summary>接受哪条主动策略命令（recruit / fortify …）。</summary>
        public string Command = "";
        public string UnitId = "";
        /// <summary>1★ / 2★ / 3★ 的基础人数（三档独立，不是倍率）。</summary>
        public int[] Counts = { 0, 0, 0 };

        public int CountOf(int star)
        {
            if (Counts == null || Counts.Length == 0) return 0;
            int i = Math.Clamp(star, 1, Counts.Length) - 1;
            return Counts[i];
        }

        public string Describe() => $"{Command}:{UnitId}×{string.Join("/", Counts)}";
    }
}
