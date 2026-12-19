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

        /// <summary>
        /// 这张策略牌现在能打出去的**第一个**格子（按棋盘稳定序）。
        /// 为什么要自己挑：<see cref="BoardSession.AvailableStrategyCells"/> 只在"恰好一格"时给 tile，
        /// 而有 2 座产能建筑时那是 0 —— 旧 AI 靠卡面 spawn_entries 猜兵种，05A 起必须落到真实格子上取预览。
        /// </summary>
        private static int FirstAvailableCell(BoardSession board, CardDef card)
        {
            int best = 0;
            int bestOrder = int.MaxValue;
            foreach (BoardBuilding b in board.Buildings)
            {
                if (b == null || !board.HasActionAt(b.Tile)) continue;
                if (!board.IsStrategyCell(b.Tile, card)) continue;
                int order = board.Arena.OrderOf(b.Tile);
                if (order < bestOrder) { bestOrder = order; best = b.Tile; }
            }
            return best;
        }

        private static List<Candidate> BuildCandidates(BoardSession board, HashSet<string> blocked)
        {
            var list = new List<Candidate>();
            PlanningMatch m = board.Match;
            PlanningConfig cfg = board.Cfg;

            int producers = m.CountKind(BuildingKinds.Producer);
            int farms = m.CountTag("farm");
            int defenses = m.CountKind(BuildingKinds.Defense);
            // 3 CP 经济（2026-11-27）：一轮最多三张牌，所以"先出兵还是先投资"是唯一决策。
            // 场上还没有兵时，把最后一格能量花在建筑上等于本轮回合白送 —— 建筑分要打折。
            int menSoFar = 0;
            foreach (PlannedSquad s in m.Army) menSoFar += Math.Max(s.Units, 1);

            foreach (CardInstance inst in new List<CardInstance>(m.Hand))
            {
                if (inst == null) continue;
                string token = inst.Token;
                if (!cfg.Cards.TryGetValue(inst.DefId, out CardDef card)) continue;
                if (card.Unplayable) continue;   // 诅咒 / 状态牌：不占推演决策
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
                            // 第 2 座兵营 = 同一张征召牌在 2 格各产一批，1 CP 变两倍兵 —— 3 CP 经济下最值钱。
                            score = producers < 2 ? 200 : 55;
                        }
                        else if (card.Building == "farm")
                        {
                            // 农场是"每格多 1 人"，不是人口上限；3 座之内都还在增益区。
                            score = farms < 3 ? 125 : 40;
                        }
                        else if (card.Building == "watchtower")
                        {
                            // 哨塔建筑 = 立塔策略卡的落点（本身不白送塔）。**每一格都让"立塔牌"
                            // 多立 1 座**（PlayActivate 会把匹配格全点一遍），所以第 2 座仍然值钱：
                            // 3 CP 经济下"一张牌立 2 座塔"是纯收益，不能让它卡在手里。
                            score = defenses < 2 ? 140 : 25;
                        }
                        else
                        {
                            score = 10;
                        }
                        // 花光最后一格能量且场上还没兵 → 折价（先保证本轮回合有战斗力）。
                        if (menSoFar == 0 && m.Cp - cost <= 0) score *= 0.25;

                        // 2026-12-04 BATON_3：建造牌必须给具体格子 —— 目标从 Model 的
                        // GetValidBuildTargets 里挑（叠合优先，其次贴建筑吃光环）。
                        BuildTargets targets = board.GetValidBuildTargets(inst);
                        if (!targets.Any) break;
                        int st = ChooseBuildTarget(board, targets, card.Building);
                        if (st <= 0) break;
                        bool completes = CompletesMerge(board, st);
                        string cid = token;
                        int chosen = st;
                        list.Add(new Candidate
                        {
                            Score = score + (completes ? 40 : (board.BuildingAt(st) != null ? 12 : 0)),
                            Key = "card:" + token,
                            Run = () => board.PlaceBuild(cid, chosen) > 0,
                        });
                        break;
                    }

                    case CardKind.Strategy:
                    {
                        if (m.Cp < cost) break;
                        // CAMP_REFORGE_05A：卡面不再写死兵种 / 座数 —— 到**真实预览**里取一个可发动格，
                        // 按预览结果判断这是"立塔牌"还是"产兵牌"（不在 AI 里重推生产公式）。
                        // 注意：有 2 座以上产能建筑时"唯一格"是 0，所以这里自己挑**第一个**可发动格。
                        int pick = FirstAvailableCell(board, card);
                        if (pick <= 0) break;
                        ProductionPreview preview = board.PreviewProduction(inst.Token, pick);
                        if (!preview.Valid || preview.Rows.Count == 0) break;
                        bool towerOnly = true;
                        UnitDef lead = null;
                        foreach (ProductionRow row in preview.Rows)
                        {
                            if (!row.Squad.IsTower) towerOnly = false;
                            if (lead == null && row.Squad.Origin == ProductionOrigins.Base)
                                lead = m.Units.Get(row.Squad.UnitId);
                        }
                        if (towerOnly)
                        {
                            // 立塔不产光点，只在"场上还没塔"时值钱（第 2 座之后打折）。
                            int towers = board.TowerSquads.Count;
                            double towerScore = towers < 1 ? 90.0 : 30.0;
                            string tid = token;
                            list.Add(new Candidate
                            {
                                Score = towerScore,
                                Key = "card:" + token,
                                Run = () => board.PlayActivate(tid) > 0,
                            });
                            break;
                        }
                        // 产兵牌：只看主体第一条兵种的线（近战先手弱一点，远程射程 850 先手更强）。
                        if (lead == null) break;
                        int owned = 0;
                        foreach (PlannedSquad s in m.Army)
                        {
                            if (s.UnitId == lead.Id) owned += Math.Max(s.Units, 1);
                        }
                        // 产兵牌是唯一"立刻变成战斗力"的牌；场上兵已经够多时把它让给别的牌。
                        double score = lead.Projectile ? 104.0 : 100.0;
                        if (owned >= 24) score -= 25;
                        string cid = token;
                        list.Add(new Candidate
                        {
                            Score = score,
                            Key = "card:" + token,
                            Run = () => board.PlayActivate(cid) > 0,
                        });
                        break;
                    }

                    case CardKind.General:
                    {
                        if (m.Cp < cost) break;
                        // 通用牌：power（整场常驻）优先；单轮效果只在场上已有兵时值钱。
                        double score = card.IsPower ? (m.PowerZone.Count < 3 ? 150 : 0)
                                                    : (m.Army.Count > 0 ? 62 : 0);
                        string cid = token;
                        list.Add(new Candidate
                        {
                            Score = score,
                            Key = "card:" + token,
                            Run = () => board.PlayAt(cid, 0).Ok,
                        });
                        break;
                    }
                }
            }

            // CAMP_REFORGE_06B：正式九格空盘开局 —— 蓝图是正式建筑入口（初始牌组没有普通建造牌也要先建营地）。
            // 只走正式蓝图命令（BlueprintSlots / BlueprintTargetsFor / PreviewBlueprint / ExecuteBlueprint），
            // 首轮 0 费来自正式 first_round_discount，不是测试注入的免费建筑。
            if (cfg.Blueprints != null && cfg.Blueprints.Loaded)
            {
                foreach (BlueprintSlotInfo slot in board.BlueprintSlots())
                {
                    if (slot == null || slot.Empty || !slot.Owned || !slot.Planning) continue;
                    if (slot.UsesRemaining <= 0) continue;
                    if (slot.CostCp > m.Cp) continue;
                    string bpId = slot.BlueprintId;
                    if (blocked.Contains("bp:" + bpId)) continue;
                    double score;
                    if (slot.CostCp <= 0)
                    {
                        // 免费机会（首轮优惠 / 0 费）：一定用掉，优先级高于出牌。
                        if (bpId == "barracks") score = producers < 2 ? 300 : 60;
                        else if (bpId == "farm") score = farms < 3 ? 210 : 40;
                        else if (bpId == "watchtower") score = defenses < 2 ? 230 : 40;
                        else score = 50;
                    }
                    else
                    {
                        // 要花 CP：只在"没它对应的牌就打不出去"时优先，其余让位给部队牌（保留既有测试目的）。
                        if (bpId == "barracks") score = producers == 0 ? 400 : 18;
                        else if (bpId == "watchtower") score = defenses == 0 ? 350 : 14;
                        else if (bpId == "farm") score = producers == 0 ? 30 : 12;
                        else score = 10;
                    }
                    if (menSoFar == 0 && m.Cp - slot.CostCp <= 0 && score < 300) score *= 0.6;

                    BlueprintTargets targets = board.BlueprintTargetsFor(bpId);
                    if (!targets.Any) continue;
                    int tile;
                    bool upgrade = false;
                    if (targets.Empty.Count > 0)
                    {
                        tile = ChooseBlueprintBuildTile(board, targets.Empty, bpId);
                    }
                    else if (targets.Upgrade.Count > 0)
                    {
                        tile = targets.Upgrade[0];
                        upgrade = true;
                    }
                    else
                    {
                        continue;
                    }
                    if (tile <= 0) continue;
                    BlueprintPreview pv = board.PreviewBlueprint(bpId, tile);
                    if (!pv.Valid) continue;
                    string bid = bpId;
                    int chosen = tile;
                    list.Add(new Candidate
                    {
                        Score = score + (upgrade ? 20 : 0),
                        Key = "bp:" + bpId,
                        Run = () => board.ExecuteBlueprint(bid, chosen).Ok,
                    });
                }
            }
            return list;
        }

        /// <summary>蓝图新建落点（纯决策口径）：优先贴已有建筑；农场优先贴同排兵营以吃到左优先给养。</summary>
        private static int ChooseBlueprintBuildTile(BoardSession board, List<int> empties, string buildingId)
        {
            if (empties == null || empties.Count == 0) return 0;
            int best = empties[0];
            int bestScore = -1;
            foreach (int t in empties)
            {
                int score = 0;
                for (int dir = 0; dir < 4; dir++)
                {
                    int n = board.Arena.Neighbor(t, dir);
                    BoardBuilding nb = n > 0 ? board.BuildingAt(n) : null;
                    if (nb == null) continue;
                    score += nb.DefId == "farm" || nb.DefId == "watchtower" ? 3 : 1;
                }
                if (string.Equals(buildingId, "farm", StringComparison.Ordinal))
                {
                    int left = Grid9Topology.Left(t);
                    int right = Grid9Topology.Right(t);
                    BoardBuilding lb = left > 0 ? board.BuildingAt(left) : null;
                    BoardBuilding rb = right > 0 ? board.BuildingAt(right) : null;
                    if (rb != null && rb.DefId == "barracks") score += 6;
                    if (lb != null && lb.DefId == "barracks") score += 4;
                }
                if (score > bestScore)
                {
                    bestScore = score;
                    best = t;
                }
            }
            return best;
        }

        /// <summary>
        /// 从合法落点里挑一格（纯决策口径，不是规则）：
        ///   ① **先扩产能格**：有空格就落新建筑 —— 多一座兵营 = 每张策略牌多产一批兵，
        ///      这比把 1 座兵营升到 2★ 更值（2026-12-05 BATON_4：2 合 1 只剩手牌轨道，
        ///      两座同类建筑可以共存，所以"铺第二座"是合法且最赚的走法）；
        ///      空格内部按"四邻已有建筑最多"排序（农场纵邻 +1 人）。
        ///   ② 没有空格了才考虑叠打（同名同星原地升星）。
        ///   ③ 全平手时取棋盘序最前的一格（可复现，不依赖字典顺序）。
        /// </summary>
        private static int ChooseBuildTarget(BoardSession board, BuildTargets targets, string buildingId)
        {
            // 哨塔：已经有 1 座时，第二张哨塔建造牌**原地升星**（2★ 哨塔让立塔牌产出 2★ 塔），
            // 而不是再开一格 —— 多开一格会让每张立塔牌再多立 1 座塔（产能翻倍，容易过强）。
            if (string.Equals(buildingId, "watchtower", StringComparison.Ordinal) &&
                board.Match.CountKind(BuildingKinds.Defense) >= 1 && targets.Stack.Count > 0)
                return targets.Stack[0];

            if (targets.Empty.Count == 0) return targets.Stack.Count > 0 ? targets.Stack[0] : 0;

            int best = targets.Empty[0];
            int bestScore = -1;
            foreach (int t in targets.Empty)
            {
                int score = 0;
                for (int dir = 0; dir < 4; dir++)
                {
                    int n = board.Arena.Neighbor(t, dir);
                    BoardBuilding nb = n > 0 ? board.BuildingAt(n) : null;
                    if (nb == null) continue;
                    score += nb.DefId == "farm" || nb.DefId == "watchtower" ? 3 : 1;
                }
                if (score > bestScore)
                {
                    bestScore = score;
                    best = t;
                }
            }
            return best;
        }

        /// <summary>这一格再叠一张是否就升星（叠打轨道 1 的"凑满"判据）。</summary>
        private static bool CompletesMerge(BoardSession board, int tile)
        {
            BoardBuilding b = board.BuildingAt(tile);
            if (b == null) return false;
            return b.Stack + 1 >= board.Cfg.MergeRequired - 1;
        }
    }
}
