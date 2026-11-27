using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 脚本化规划器（--simulate 与自动对局用）。
    ///
    /// 它不是"聪明 AI"，只是一套**可复现的决策顺序**，用来证明规划规则能跑通：
    ///   免费高星牌（必须打）→ 兵营/农场/哨塔 → 征召 → 叠打升星 → 收手。
    /// 所有选择只依赖当前 BoardSession 状态与牌面，不读引擎时间/帧率。
    ///
    /// 2026-11-27：人口上限取消后，决策只看 CP 与"场上缺什么"；
    /// 叠打（轨道 1）在这里被显式使用 —— 没有它，三合一在推演里永远触发不了。
    /// </summary>
    public static class ScriptedPlanner
    {
        private sealed class Candidate
        {
            public double Score;
            public string Key = "";
            public Func<bool> Run;
        }

        public static void Plan(BoardSession board)
        {
            if (board == null) return;
            var blocked = new HashSet<string>(StringComparer.Ordinal);
            for (int guard = 0; guard < 96; guard++)
            {
                var list = BuildCandidates(board, blocked);
                if (list.Count == 0) return;
                list.Sort((a, b) =>
                {
                    int c = b.Score.CompareTo(a.Score);
                    if (c != 0) return c;
                    return string.CompareOrdinal(a.Key, b.Key);
                });

                bool acted = false;
                foreach (Candidate cand in list)
                {
                    if (cand.Run())
                    {
                        acted = true;
                        break;
                    }
                    blocked.Add(cand.Key);
                }
                if (!acted) return;
            }
        }

        private static List<Candidate> BuildCandidates(BoardSession board, HashSet<string> blocked)
        {
            var list = new List<Candidate>();
            PlanningMatch m = board.Match;
            PlanningConfig cfg = board.Cfg;

            int producers = m.CountKind(BuildingKinds.Producer);
            int farms = m.CountTag("farm");
            int defenses = m.CountKind(BuildingKinds.Defense);

            foreach (CardInstance inst in new List<CardInstance>(m.Hand))
            {
                if (inst == null) continue;
                string token = inst.Token;
                if (!cfg.Cards.TryGetValue(inst.DefId, out CardDef card)) continue;
                if (blocked.Contains("card:" + token)) continue;
                int cost = m.CostOf(inst);

                switch (card.Kind)
                {
                    case CardKind.Build:
                    {
                        if (m.Cp < cost) break;
                        double score;
                        if (inst.FreeThisTurn)
                        {
                            // 三合一产物：本轮不打就作废，优先级最高。
                            score = 300;
                        }
                        else if (card.Building == "barracks")
                        {
                            // 第 1 座兵营是刚需；第 2 座开始不如先把手牌变成兵（5 张/轮、12 CP）。
                            score = producers < 1 ? 128 : (producers < 2 ? 72 : 40);
                        }
                        else if (card.Building == "farm")
                        {
                            // 农场=增产（不是人口）：没有 2 座时最值钱；已经有了就先攒兵。
                            score = farms < 2 ? 120 : (farms < 4 ? 48 : 20);
                        }
                        else if (card.Building == "watchtower")
                        {
                            score = defenses < 1 ? 62 : 18;
                        }
                        else
                        {
                            score = 10;
                        }

                        int stackTile = FindStackTarget(board, inst);
                        string cid = token;
                        int st = stackTile;
                        list.Add(new Candidate
                        {
                            Score = score + (stackTile > 0 ? 12 : 0),
                            Key = "card:" + token,
                            Run = () => board.PlaceBuild(cid, st) > 0,
                        });
                        break;
                    }

                    case CardKind.Recruit:
                    {
                        if (m.Cp < cost) break;
                        UnitDef unit = m.Units.Get(card.Unit);
                        if (unit == null) break;
                        int owned = 0;
                        foreach (PlannedSquad s in m.Army)
                        {
                            if (s.UnitId == unit.Id) owned += Math.Max(s.Units, 1);
                        }
                        double score = unit.Projectile ? 92.0 : 96.0;
                        if (owned >= 24) score -= 18;
                        string cid = token;
                        list.Add(new Candidate
                        {
                            Score = score,
                            Key = "card:" + token,
                            Run = () => board.PlayTrain(cid) > 0,
                        });
                        break;
                    }

                    case CardKind.Strategy:
                    {
                        if (m.Cp < cost) break;
                        double score = m.Army.Count > 0 ? 62 : 0;
                        string cid = token;
                        list.Add(new Candidate
                        {
                            Score = score,
                            Key = "card:" + token,
                            Run = () => board.PlayStrategy(cid),
                        });
                        break;
                    }
                }
            }
            return list;
        }

        /// <summary>轨道 1：找一座能叠这张牌的建筑（同名、同星、没满、叠打位没到）。</summary>
        private static int FindStackTarget(BoardSession board, CardInstance inst)
        {
            string building = board.BuildingIdOf(inst);
            if (string.IsNullOrEmpty(building)) return 0;
            foreach (BoardBuilding b in board.Buildings)
            {
                if (MergePipeline.CanStack(board.Cfg, b, building, inst.Star)) return b.Tile;
            }
            return 0;
        }
    }
}
