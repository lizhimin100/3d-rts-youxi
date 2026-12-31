using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 自检 / 调试用的真实路径导航：只沿 RunNode.Next 走，绝不跳过可达性。
    /// 中间节点按正常规则结算（战斗直接胜、商店/营火离场、事件选一个无代价选项）。
    /// </summary>
    public static class RunNavigator
    {
        /// <summary>从当前可选节点出发，BFS 找一条通往目标节点的路径；空 = 不可达。</summary>
        public static List<int> FindPath(RunState run, Func<RunNode, bool> match)
        {
            var result = new List<int>();
            if (run == null || match == null) return result;
            var starts = run.AvailableNodes();
            foreach (RunNode start in starts)
            {
                var path = new List<int>();
                if (Dfs(run, start, match, new HashSet<int>(), path)) return path;
            }
            return result;
        }

        private static bool Dfs(RunState run, RunNode node, Func<RunNode, bool> match,
            HashSet<int> seen, List<int> path)
        {
            if (node == null || !seen.Add(node.Id)) return false;
            path.Add(node.Id);
            if (match(node)) return true;
            foreach (int nextId in node.Next)
            {
                RunNode next = run.NodeById(nextId);
                if (next == null) continue;
                if (Dfs(run, next, match, seen, path)) return true;
            }
            path.RemoveAt(path.Count - 1);
            return false;
        }

        /// <summary>沿真实边走到目标节点并进入它；中间节点自动按规则结算。返回被进入的目标节点。</summary>
        public static RunNode NavigateTo(RunState run, Func<RunNode, bool> match, int hp = 80)
        {
            int guard = 0;
            while (run != null && !run.Finished && guard++ < 32)
            {
                List<int> path = FindPath(run, match);
                if (path.Count == 0) return null;
                for (int i = 0; i < path.Count; i++)
                {
                    RunNode node = run.NodeById(path[i]);
                    if (node == null) return null;
                    if (i == path.Count - 1)
                    {
                        RunEnterResult enter = run.EnterNode(node.Id);
                        return enter.Ok && run.ActiveNodeId == node.Id ? node : null;
                    }
                    ResolveIntermediate(run, node, hp);
                }
            }
            return null;
        }

        /// <summary>中间节点：只做“离场”所需的最小合法结算，不改变测试目标。</summary>
        public static void ResolveIntermediate(RunState run, RunNode node, int hp = 80)
        {
            if (run == null || node == null) return;
            if (RunConfig.IsBattleType(node.Type))
            {
                run.EnterNode(node.Id);
                run.BattleFinished("win", Math.Max(hp, 1));
                run.ClaimRewardGold();
                run.SkipRewardCards();
                // 导航只求通过：战利品卷轴也不自动入袋，避免污染后续断言。
                if (run.PendingReward != null)
                {
                    run.PendingReward.ScrollId = "";
                    run.PendingReward.ScrollClaimed = true;
                }
                run.LeaveReward();
                return;
            }
            if (node.Type == RunConfig.TypeShop)
            {
                run.EnterNode(node.Id);
                run.LeaveShop();
                return;
            }
            if (node.Type == RunConfig.TypeCampfire)
            {
                run.EnterNode(node.Id);
                run.LeaveCampfire();
                return;
            }
            if (node.Type == RunConfig.TypeChest)
            {
                // BATON_06B：路过宝箱只按"已通过"记账（不吃金币/不拿蓝图，避免污染其它专项的基线）。
                run.EnterNode(node.Id);
                run.SkipChestForNavigation();
                return;
            }
            if (node.Type == RunConfig.TypeEvent)
            {
                run.EnterNode(node.Id);
                // BATON_F：中间事件不替玩家做任何选择（附魔 / 诅咒 / 战斗都不许被导航"顺手"结算）。
                run.SkipEventForNavigation();
                run.LeaveEvent();
            }
        }

        /// <summary>
        /// 挑一个不会改状态、也不需要挑牌的选项（导航用）。
        /// BATON_F：新事件的"三选一"里常有附魔 / 遗物 / 战斗 / 变化 2 张——
        /// 导航只认**没有 ops** 的纯离开项，避免中途把事件卡成"已进入未结算"。
        /// </summary>
        public static int SafeEventOption(EventDef def)
        {
            if (def == null) return -1;
            for (int i = 0; i < def.Options.Count; i++)
            {
                EventOptionDef opt = def.Options[i];
                if (opt.Ops.Count > 0) continue;
                if (opt.CostHp > 0 || opt.CostGold > 0) continue;
                if (!string.IsNullOrEmpty(opt.CardMode) || !string.IsNullOrEmpty(opt.ScrollMode)) continue;
                if (opt.IsLegacyCardUpgrade || opt.RemoveCard) continue;
                if (opt.NeedsCardPick) continue;
                return i;
            }
            return def.Options.Count > 0 ? def.Options.Count - 1 : -1;
        }
    }
}
