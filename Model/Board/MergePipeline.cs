using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>一条合并指令（纯数据；由 <see cref="MergePipeline"/> 算，由 BoardSession 落）。</summary>
    public sealed class MergeInstruction
    {
        /// <summary>board（棋盘凑齐）/ stack（建造牌拍在已有建筑上升星）。</summary>
        public string Track = "stack";
        public string DefId = "";
        /// <summary>落子后的星级（星级相加，封顶 3）。</summary>
        public int NewStar = 2;
        /// <summary>保留下来的那一格（原地升星）。</summary>
        public int TargetTile;
        /// <summary>被吃掉、腾空的格子（当前星级相加规则下恒为空）。</summary>
        public readonly List<int> FreedTiles = new List<int>();
        /// <summary>
        /// 是否要发一张本轮免费的高星建造牌。**2026-12-05 BATON_4 起恒为 false**：
        /// 升星本身就是这张牌的收益，再送免费牌会形成无限白嫖链。
        /// </summary>
        public bool GrantFreeCard = false;
    }

    /// <summary>
    /// 建造升星流水线（**唯一实现**，2026-12-05 BATON_9「星级相加」）。
    ///
    /// 新公式（取代旧的"同名同星 2 合 1"）：
    ///   · 建造牌自带 `building_star`（默认 1★，未来升级卡可为 2★）；
    ///   · 落**空格** → 直接建 `building_star` 星；
    ///   · 落**同名未满星建筑** → 新星级 = min(3, 格子里已有星级 + 卡牌星级)
    ///     —— 1+1=2、2+1=3、1+2=3、2+2=3（封顶）；
    ///   · 落**已满 3★** → 拒绝（MAX_STAR_REACHED），不扣 CP、不丢牌。
    ///
    /// 「不再限制必须同星」是本次升级的核心：旧实现要求 `target.Star == card.Star`，
    /// 导致 2★ 建筑永远吃不到 1★ 建造牌，3★ 在实战里不可达。
    /// </summary>
    public static class MergePipeline
    {
        public const int MaxIterations = 16;

        /// <summary>
        /// 棋盘自动合并**永久停用**（两座同类建筑可以并存，每座都是策略牌落点）。
        /// 保留方法只为契约可读：星级相加是"建造牌落子"的判定，不是棋盘自动合并。
        /// </summary>
        public static MergeInstruction Plan(PlanningConfig cfg, IReadOnlyList<BoardBuilding> buildings)
        {
            _ = cfg;
            _ = buildings;
            return null;
        }

        /// <summary>
        /// 这张建造牌能不能拍在 `target` 上（同名 + 未满星）。**不再要求同星**。
        /// </summary>
        public static bool CanUpgrade(PlanningConfig cfg, BoardBuilding target, string defId, int cardStar)
        {
            if (cfg == null || target == null) return false;
            if (!string.Equals(target.DefId, defId, StringComparison.Ordinal)) return false;
            if (cardStar < 1) return false;
            return target.Star < cfg.MaxStar;
        }

        /// <summary>星级相加：min(max_star, 已有星级 + 卡牌星级)。</summary>
        public static int StarSum(PlanningConfig cfg, int tileStar, int cardStar)
        {
            int max = cfg != null ? cfg.MaxStar : 3;
            int sum = Math.Max(tileStar, 1) + Math.Max(cardStar, 1);
            return Math.Clamp(sum, 1, max);
        }

        /// <summary>落空格的星级 = 卡牌自带星级（封顶 max_star）。</summary>
        public static int StarForEmpty(PlanningConfig cfg, int cardStar)
        {
            int max = cfg != null ? cfg.MaxStar : 3;
            return Math.Clamp(cardStar, 1, max);
        }

        /// <summary>同名建筑是否已满星（给拒绝码 MAX_STAR_REACHED 用）。</summary>
        public static bool IsMaxStar(PlanningConfig cfg, BoardBuilding target)
        {
            return cfg != null && target != null && target.Star >= cfg.MaxStar;
        }

        /// <summary>
        /// 连环执行：反复 Plan → apply，直到没有可合并的组。
        /// （Plan 恒返回 null，保留给将来"棋盘自动合并"的可选扩展。）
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
