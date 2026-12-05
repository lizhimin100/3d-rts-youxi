using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>一条合并指令（纯数据；由 <see cref="MergePipeline"/> 算，由 BoardSession 落）。</summary>
    public sealed class MergeInstruction
    {
        /// <summary>board（棋盘上凑齐 2 座）/ stack（手牌叠打 1 张到同名同星建筑上）。</summary>
        public string Track = "board";
        public string DefId = "";
        /// <summary>合并后的星级（1 星合 2 星、2 星合 3 星）。</summary>
        public int NewStar = 2;
        /// <summary>保留下来的那一格（被点中的 / 最先落子的那一格原地升星）。</summary>
        public int TargetTile;
        /// <summary>被吃掉、腾空的格子（成为下一个优先填充位）。</summary>
        public readonly List<int> FreedTiles = new List<int>();
        /// <summary>
        /// 是否要发一张本轮免费的高星建造牌。
        ///
        /// **2026-12-05 BATON_4 起恒为 false**：2 合 1 是"原地升星"，升星本身就是这张牌的收益；
        /// 再送一张免费高星牌会形成「2×N★ → 1×N+1★ + 1×免费 N+1★ → 再落一张 → 又 2×N+1★」的
        /// 无限白嫖链（不花 CP、不吃牌堆就能一路滚到 3★）。字段保留只为契约可读，
        /// 任何调用方都不许把它当开关用。
        ///
        /// 代价（已知内容缺口）：初始 12 张牌里没有 ★2 建造牌，所以实战最高只到 ★2；
        /// 规则层「2★ + 2★ → 3★」是通的（Baton4Checks 用一张 ★2 牌直接验证），
        /// 要让 ★3 进实战，应在奖励池/牌堆里补一张 ★2 建造牌（留待后续棒次，本棒不动牌堆）。
        /// </summary>
        public bool GrantFreeCard = false;
    }

    /// <summary>
    /// 合并流水线（**唯一实现**，两条轨道最后都落到这里）。
    ///
    /// 2026-12-05 BATON_4：**三合一正式降为「2 合 1」**（`planning.json` 的 merge.required = 2）。
    ///   · 轨道 1（手牌叠打 / 主路径）：场上已有 1 座同名同星未满建筑 → 手牌拍 1 张同名同星建造牌
    ///     → **原地立刻升一星**（1★+1★→2★、2★+2★→3★）。没有"叠打 1/2 没反应"的蓄力态。
    ///   · 轨道 2（棋盘凑齐）：棋盘上同名同星建筑达到 2 座 → 用最先落子的那一格升星，另一格腾空。
    ///   · 两条轨道都不再发免费高星牌（见 <see cref="MergeInstruction.GrantFreeCard"/> 的注释）。
    ///
    /// 状态机口径：
    ///   · `Plan()` 是纯函数：只读棋盘，输出"该合哪两座"；
    ///   · 调用方执行后再次 `Plan()`，天然支持**连环合并**（2×★1 → ★2，场上又凑出 2 座 ★2 → ★3）；
    ///   · 跨星级永不合并（1 星 + 2 星 不算 2 座），这是反向验错的第一条用例。
    /// </summary>
    public static class MergePipeline
    {
        public const int MaxIterations = 16;

        /// <summary>
        /// 找出**下一组**该合并的建筑；没有 = null。
        ///
        /// **2026-12-05 BATON_4：棋盘自动合并已停用（恒返回 null）。**
        ///
        /// 为什么：把门槛降到 2 后，"棋盘上两座同名同星"会自动合成一座 —— 这等于
        /// 玩家刚花 2 CP 造的第二座兵营当场被吃掉（或者反过来吞掉老的那座），
        /// 阵地上永远只有 1 座产兵格，而"每座兵营 = 一张策略牌的落点"是兵力翻倍的主路径。
        /// 2 合 1 只保留**手牌拍在已有建筑上**这一条轨道（原地升星），
        /// 多座同类建筑可以共存 —— 这正是"2 合 1"的语义，也堵死了白嫖链。
        /// </summary>
        public static MergeInstruction Plan(PlanningConfig cfg, IReadOnlyList<BoardBuilding> buildings)
        {
            _ = cfg;
            _ = buildings;
            return null;
        }

        /// <summary>
        /// 轨道 1 的判定：`tile` 上的建筑能不能吃这张同名同星建造牌。
        /// 能 = 它还没满星、且本星级的叠打数还没到 `required - 1`。
        /// required = 2 时，任何一座同名同星未满建筑都是合法叠合点（拍 1 张就升星）。
        /// </summary>
        public static bool CanStack(PlanningConfig cfg, BoardBuilding target, string defId, int star)
        {
            if (cfg == null || target == null) return false;
            if (!string.Equals(target.DefId, defId, StringComparison.Ordinal)) return false;
            if (target.Star != star) return false;              // 跨星级不许叠
            if (target.Star >= cfg.MaxStar) return false;
            return target.Stack < cfg.MergeRequired - 1;
        }

        /// <summary>
        /// 叠打一张**之后**是否到点（返回 true = 该原地升星，调用方把 Star+1、Stack 归零）。
        /// 调用约定：调用前必须已经把这一张记进 `target.Stack`（判据是 `Stack >= required - 1`）。
        /// required = 2 时 => 拍下第 1 张就立刻升星（不再有中间蓄力态）。
        /// </summary>
        public static bool StackCompletes(PlanningConfig cfg, BoardBuilding target)
        {
            if (cfg == null || target == null) return false;
            return target.Stack >= cfg.MergeRequired - 1;
        }

        /// <summary>
        /// 连环执行：反复 Plan → apply，直到没有可合并的组。
        /// `apply` 返回 false 表示这次没落成（例如目标格已被拆），直接停手避免死循环。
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
