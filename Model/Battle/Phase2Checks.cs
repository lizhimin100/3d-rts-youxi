using System;
using System.Collections.Generic;
using System.Linq;

namespace WarIsland.Model
{
    /// <summary>自检结果（--check 的唯一读数口）。</summary>
    public sealed class CheckReport
    {
        public int Checks;
        public readonly List<string> Lines = new List<string>();
        public readonly List<string> Errors = new List<string>();
        public bool Ok => Errors.Count == 0;

        public void Pass(string line)
        {
            Checks += 1;
            Lines.Add("OK   " + line);
        }

        public void Fail(string line)
        {
            Checks += 1;
            Lines.Add("FAIL " + line);
            Errors.Add(line);
        }

        public void Expect(bool cond, string line, string detail = "")
        {
            if (cond) Pass(line + (string.IsNullOrEmpty(detail) ? "" : "  " + detail));
            else Fail(line + (string.IsNullOrEmpty(detail) ? "" : "  " + detail));
        }
    }

    /// <summary>
    /// Phase 2 规则自检（纯 Model，不依赖 Godot）。
    ///
    /// 覆盖 2026-11-27 冻结版的核心：
    ///   · units.json 的 pop_weight 单一字段（人口计数 + 扣血权重）；
    ///   · 只花 CP、**没有人口上限拦截**；
    ///   · (col,row) 棋盘 / 按列填满 / 开局 1 兵营 + 2 农场纵向夹心（棋盘外侧无 3D 基地）；
    ///   · 四条建筑联动：兵营授签 / 农场纵向增产 / 哨塔横向加射程 / 出生烙印；
    ///   · 三合一两条轨道（叠打 / 棋盘凑齐）+ 免费高星牌 + 特许落子权 + 跨轮转正；
    ///   · 结算不封顶（RESULT_01：有效战果 = 真实幸存人口全量）。
    /// 每条都能被"故意改坏"打红（反向验错在 Phase2Reverse 里逐条列）。
    /// </summary>
    public static class Phase2Checks
    {
        public static CheckReport Run(
            IDictionary<string, object> unitsDict,
            IDictionary<string, object> combatDict,
            IDictionary<string, object> planningDict,
            IDictionary<string, object> shellDict,
            IDictionary<string, object> layoutDict,
            IDictionary<string, object> levelsDict,
            IDictionary<string, object> tuningDict,
            string levelId,
            bool includeReverse = true)
        {
            var report = new CheckReport();
            var notes = new List<string>();

            var rules = CombatRules.FromDict(combatDict);
            var units = UnitCatalog.FromDict(unitsDict, rules, notes);
            var officialNotes = new List<string>();
            PlanningConfig officialPlanning = PlanningConfig.FromDict(planningDict, units, officialNotes);
            // CAMP_REFORGE_06B：正式数据是九格空盘开局；本专项依赖过渡三建筑的断言
            // 迁移为**显式测试初态**（克隆配置 + 写入 A2 兵营 / B1 农场 / A4 哨塔），不改正式数据。
            var planning = PlanningConfig.FromDict(TestLayouts.WithTransitionCamp(planningDict), units, notes);
            var levels = LevelSet.FromDict(levelsDict, units, notes);
            var tuning = BattleTuning.FromDict(tuningDict);

            // ---- 1. 规则表 ----
            var ruleErrors = new List<string>(notes);
            ruleErrors.AddRange(rules.Validate());
            report.Expect(ruleErrors.Count == 0, "4×4 克制表合法（4 攻击 / 4 护甲 / 16 格）",
                ruleErrors.Count == 0 ? $"stride={CombatRules.Stride}" : string.Join("; ", ruleErrors.Take(3)));

            report.Expect(!HasLegacyTypeValue(unitsDict) && !HasLegacyTypeValue(planningDict) &&
                          !HasLegacyTypeValue(levelsDict) && !HasLegacyTypeValue(combatDict),
                "全仓 JSON 的 armor_type/attack_type 不再出现 坚固甲/神圣甲/混乱/神力");

            // ---- 2. 兵种：pop_weight 是唯一权重字段 ----
            var unitErrors = units.Validate();
            report.Expect(unitErrors.Count == 0, "兵种数据合法（pop_weight / static / 4×4）",
                unitErrors.Count == 0 ? $"{units.All.Count} 个兵种" : string.Join("; ", unitErrors.Take(3)));

            bool anyLegacyField = ContainsKey(unitsDict, "pop_cost") || ContainsKey(unitsDict, "base_damage");
            report.Expect(!anyLegacyField, "units.json 不再有 pop_cost / base_damage（口径已并入 pop_weight）");

            UnitDef footman = units.Get("alliance_footman");
            report.Expect(footman != null && footman.PopWeightOf(1) == 2.0 && footman.PopWeightOf(2) == 2.0 && footman.PopWeightOf(3) == 2.0,
                "步兵 pop_weight 固定 2/2/2（1★/2★/3★ 同人口，逐星级数组结构保留）",
                footman != null ? $"{footman.PopWeightOf(1)}/{footman.PopWeightOf(2)}/{footman.PopWeightOf(3)}" : "missing");

            UnitDef tower = units.Get("watchtower_bolt");
            report.Expect(tower != null && tower.Static && tower.Projectile && Math.Abs(tower.MoveSpeed) < 1e-9 &&
                          tower.PopWeightOf(1) == 0.0 && tower.PopWeightOf(3) == 0.0,
                "哨塔实体：static + 投射物 + pop_weight 全 0（不占人口、不扣基地血）");

            // ---- 3. 规划表 ----
            var planErrors = planning.Validate(units);
            report.Expect(planErrors.Count == 0, "规划表合法（card_type/lifecycle/effects/开局预设）",
                planErrors.Count == 0 ? $"{planning.Cards.Count} 张卡" : string.Join("; ", planErrors.Take(3)));

            report.Expect(!ContainsKey(planningDict, "pop"), "planning.json 已删除 pop 段（人口上限拦截取消）");
            report.Expect(planning.Topology == Grid9Topology.TopologyId && planning.Cols == 5 && planning.Rows == 2,
                "棋盘是正式九格（A 排 5 列 + B 排 4 列，2 行）",
                $"{planning.Topology} {planning.Cols}×{planning.Rows}");

            // CAMP_REFORGE_06B：正式开局 = 九格空盘（board.start=[]）；过渡三建筑只在显式测试初态里出现。
            int officialStarts = officialPlanning.StartBuildings.Count;
            report.Expect(officialStarts == 0 && officialPlanning.Validate(units).Count == 0,
                "正式开局预设 = 九格空盘（board.start=[]，无 3D 基地、无预放建筑）",
                $"start={officialStarts} errors={officialPlanning.Validate(units).Count}");
            int keepCnt = 0, farmCnt = 0, producerCnt = 0, defenseCnt = 0;
            foreach (StartBuilding sb in planning.StartBuildings)
            {
                if (planning.Buildings.TryGetValue(sb.Building, out BuildingDef bd))
                {
                    if (bd.Kind == BuildingKinds.Keep) keepCnt += 1;
                    else if (bd.Tag == "farm") farmCnt += 1;
                    if (bd.Kind == BuildingKinds.Producer) producerCnt += 1;
                    if (bd.Kind == BuildingKinds.Defense) defenseCnt += 1;
                }
            }
            report.Expect(keepCnt == 0 && farmCnt == 1 && producerCnt == 1 && defenseCnt == 1,
                "显式测试初态（迁移自旧过渡开局）= 1 农场 + 1 兵营 + 1 哨塔（无 3D 基地）",
                $"{keepCnt}/{farmCnt}/{producerCnt}/{defenseCnt}");

            // ---- 4. 关卡 ----
            LevelDef level = levels.Get(levelId) ?? (levels.Levels.Count > 0 ? levels.Levels[0] : null);
            report.Expect(level != null, "找到关卡 " + levelId);
            if (level == null) return report;
            var levelErrors = level.Validate(units);
            report.Expect(levelErrors.Count == 0, "关卡合法（battlefield 部署线 / 波次 / 60 秒）",
                levelErrors.Count == 0 ? $"deploy {level.Battlefield.DeployPlayer}→{level.Battlefield.DeployEnemy}" : string.Join("; ", levelErrors.Take(3)));

            // ---- 5. 棋盘会话 ----
            BoardSession board = BoardSession.Create(planning, units, shellDict, layoutDict, 20261127, notes);
            board.BeginPlanning();
            var arena = board.Arena;
            report.Expect(arena.ColumnCount == planning.Cols && arena.RowCount == planning.Rows
                          && arena.TileCount == Grid9Topology.CellCount,
                "(col,row) 拓扑 = 九格（5 列 × 2 行 / 9 格）",
                $"{arena.ColumnCount}×{arena.RowCount} tiles={arena.TileCount}");

            int barracksTile = arena.TileAt(1, 0);
            var startDesc = new System.Text.StringBuilder();
            foreach (var rec in board.Log) startDesc.Append(rec).Append(' ');
            report.Expect(barracksTile > 0 && board.BuildingAt(barracksTile) != null &&
                          board.BuildingAt(barracksTile).DefId == "barracks",
                "兵营落在 A2 (1,0)",
                $"tile={barracksTile} log={startDesc}");
            report.Expect(board.BuildingAt(arena.TileAt(0, 1)) != null &&
                          board.BuildingAt(arena.TileAt(3, 0)) != null,
                "农场在 B1 (0,1)、哨塔在 A4 (3,0)（九格开局：三种地块策略齐备）");

            // CAMP_REFORGE_05B：同排紧邻左优先单格。正式过渡开局 A2 兵营 + B1 农场跨行不相邻 → 无给养。
            CellBuff barracksBuff = board.BuffAt(barracksTile);
            report.Expect(barracksBuff.UnitsAdd == 0 && barracksBuff.ExternalAdds.Count == 0,
                "过渡开局 B1 农场与 A2 兵营跨行不相邻（05B 同排紧邻）→ 兵营格无给养",
                barracksBuff.Describe());
            BuildingDef barracksDef = planning.Buildings["barracks"];
            report.Expect(barracksDef.HasTileStrategy(TileStrategies.Recruit),
                "兵营挂载主动策略 recruit（通用征募）");

            // 同排紧邻正向 + 跨行反向（用真实 TriggerBus 求值，不重推规则）。
            var farmList = new List<BoardBuilding>
            {
                new BoardBuilding { Tile = arena.TileAt(2, 0), DefId = "farm", Star = 1 },   // A3
                new BoardBuilding { Tile = barracksTile, DefId = "barracks", Star = 1 },       // A2
            };
            var farmBuffs = TriggerBus.Evaluate(planning, arena, farmList, TriggerBus.OnRecruit);
            int sameRowFood = farmBuffs.TryGetValue(barracksTile, out CellBuff hb) ? hb.UnitsAdd : 0;
            report.Expect(sameRowFood == 2, "同排紧邻（农场 A3 左邻兵营 A2）→ 给养外部追加 +2", $"units_add={sameRowFood}");
            var crossList = new List<BoardBuilding>
            {
                new BoardBuilding { Tile = arena.TileAt(0, 1), DefId = "farm", Star = 1 },     // B1
                new BoardBuilding { Tile = barracksTile, DefId = "barracks", Star = 1 },       // A2
            };
            var crossBuffs = TriggerBus.Evaluate(planning, arena, crossList, TriggerBus.OnRecruit);
            int crossFood = crossBuffs.TryGetValue(barracksTile, out CellBuff cbuff) ? cbuff.UnitsAdd : 0;
            report.Expect(crossFood == 0, "反向验错①：农场跨行相邻（B1→A2）不再触发粮食增产", $"units_add={crossFood}");

            // 2026-12-05 BATON_4：哨塔的「视野提升」光环已彻底删除 ——
            // 现在无论横邻还是纵邻，都不许给任何格子加射程（这条从"正向"翻成"反向验错"）。
            var towerList = new List<BoardBuilding>
            {
                new BoardBuilding { Tile = arena.TileAt(2, 0), DefId = "watchtower", Star = 1 },
                new BoardBuilding { Tile = barracksTile, DefId = "barracks", Star = 1 },
            };
            var towerBuffs = TriggerBus.Evaluate(planning, arena, towerList, TriggerBus.OnRecruit);
            double horizontalRange = towerBuffs.TryGetValue(barracksTile, out CellBuff tb) ? tb.RangeAdd : 0.0;
            report.Expect(Math.Abs(horizontalRange) < 1e-9,
                "哨塔无光环：横邻哨塔不再给任何格子加射程（旧 +100 已删）", $"range_add={horizontalRange:0}");

            var towerVert = new List<BoardBuilding>
            {
                new BoardBuilding { Tile = arena.TileAt(0, 1), DefId = "watchtower", Star = 1 },
                new BoardBuilding { Tile = barracksTile, DefId = "barracks", Star = 1 },
            };
            var towerVertBuffs = TriggerBus.Evaluate(planning, arena, towerVert, TriggerBus.OnRecruit);
            double verticalRange = towerVertBuffs.TryGetValue(barracksTile, out CellBuff tvb) ? tvb.RangeAdd : 0.0;
            report.Expect(Math.Abs(verticalRange) < 1e-9,
                "哨塔无光环：纵邻哨塔同样不加射程", $"range_add={verticalRange:0}");

            // ---- 6. 自由选格（2026-12-04 BATON_3：废除「按列从上到下填满」）----
            CardInstance barracksCard = board.Match.NewInstance("build_barracks", 1, false, false);
            board.Match.AddToHand(barracksCard);
            int cpBeforeBuild = board.Match.Cp;
            int noTile = board.PlaceBuild(barracksCard.Token, 0);
            report.Expect(noTile == 0, "反向验错③：建造牌不给格子（tile=0 空挥）被拒绝", $"ret={noTile}");
            report.Expect(board.Match.Cp == cpBeforeBuild, "被拒绝的落子不扣 CP", $"cp={board.Match.Cp}");

            int farTile = arena.TileAt(3, 1);
            BuildTargets farTargets = board.GetValidBuildTargets(barracksCard);
            report.Expect(farTargets.Empty.Contains(farTile) && farTargets.Empty.Count == board.EmptyTiles().Count,
                "GetValidBuildTargets：所有已解锁空格都进 EmptyBuildTiles",
                farTargets.Describe());

            int placed = board.PlaceBuild(barracksCard.Token, farTile);
            report.Expect(placed == farTile, "建造牌指哪建哪（落在最远端的 (4,3)，不再被顺位绑住）",
                $"tile={placed} want={farTile}");

            // ---- 7. 只吃 CP，没有人口上限 ----
            board.Match.AddToHand(board.Match.NewInstance("attack_infantry", 1, false, false));
            int cpBefore = board.Match.Cp;
            int men = board.PlayActivate("attack_infantry");
            report.Expect(men > 0 && board.Match.Cp == cpBefore - board.Cfg.Cards["attack_infantry"].CostCp,
                "进攻牌只扣 CP（没有任何人口上限拦截）", $"men={men} cp={board.Match.Cp}");
            report.Expect(board.Match.ArmyPop > 0, "进攻产出计入战场人口（pop_weight 计数）",
                $"pop={board.Match.ArmyPop}");

            // ---- 8. 2 合 1 · 轨道 1（手牌叠打 / 原地立刻升星） ----
            BoardSession stackBoard = BoardSession.Create(planning, units, shellDict, layoutDict, 7, new List<string>());
            stackBoard.BeginPlanning();
            int stackTile = stackBoard.BuildingAtColRow(1, 0) != null
                ? stackBoard.BuildingAtColRow(1, 0).Tile : 0;
            int starBefore = stackBoard.BuildingAt(stackTile) != null ? stackBoard.BuildingAt(stackTile).Star : 0;
            CardInstance c1 = stackBoard.Match.NewInstance("build_barracks", 1, false, false);
            stackBoard.Match.AddToHand(c1);
            int at1 = stackBoard.PlaceBuild(c1.Token, stackTile);
            BoardBuilding bb1 = stackBoard.BuildingAt(stackTile);
            int starAfter = bb1 != null ? bb1.Star : 0;
            report.Expect(at1 == stackTile && starBefore == 1 && starAfter == 2,
                "2 合 1 · 轨道 1：场上 1 座 ★1 + 手牌 1 张同名同星 → 原地立刻升到 ★2（无蓄力态）",
                $"tile={at1} star={starBefore}→{starAfter} stack={(bb1 != null ? bb1.Stack : -1)}");
            report.Expect(bb1 != null && bb1.Stack == 0 && stackBoard.Buildings.Count == 3,
                "2 合 1 不占新格：叠打后 Stack 归零、棋盘建筑数不变", $"n={stackBoard.Buildings.Count}");

            CardInstance freeCard = FindFree(stackBoard.Match.Hand);
            report.Expect(freeCard == null && stackBoard.MergeCardsGranted == 0,
                "2 合 1 不再返还免费高星牌（原地升星本身就是收益，杜绝白嫖循环）",
                freeCard != null ? freeCard.Token : $"granted={stackBoard.MergeCardsGranted}");

            // ---- 9. 2 合 1 · 轨道 2（棋盘凑齐两座）+ 不再连环刷牌 ----
            BoardSession mergeBoard = BoardSession.Create(planning, units, shellDict, layoutDict, 11, new List<string>());
            mergeBoard.BeginPlanning();
            int startBarracks = 0;
            foreach (BoardBuilding b in mergeBoard.Buildings)
                if (b.DefId == "barracks") startBarracks += 1;
            CardInstance c2 = mergeBoard.Match.NewInstance("build_barracks", 1, false, false);
            mergeBoard.Match.AddToHand(c2);
            BuildTargets mt = mergeBoard.GetValidBuildTargets(c2);
            int at2 = mt.Empty.Count > 0 ? mt.Empty[0] : 0;
            int placedAt2 = mergeBoard.PlaceBuild(c2.Token, at2);
            int barracksCount = 0;
            int star2 = 0;
            foreach (BoardBuilding b in mergeBoard.Buildings)
            {
                if (b.DefId != "barracks") continue;
                barracksCount += 1;
                if (b.Star == 2) star2 += 1;
            }
            report.Expect(startBarracks == 1 && placedAt2 > 0 && at2 > 0 &&
                          barracksCount == 2 && star2 == 0 && mergeBoard.MergeCardsGranted == 0,
                "2 合 1 只走手牌轨道：第二座兵营**可以共存**（不被棋盘自动合并吃掉产能格）",
                $"placed={placedAt2}/{at2} barracks={barracksCount} star2={star2} grant={mergeBoard.MergeCardsGranted}");

            // 跨星级不合并（纯流水线口径）：1★ + 2★ 永远不凑成一对
            var mixed = new List<BoardBuilding>
            {
                new BoardBuilding { Tile = 101, DefId = "barracks", Star = 1 },
                new BoardBuilding { Tile = 103, DefId = "barracks", Star = 2 },
            };
            report.Expect(MergePipeline.Plan(planning, mixed) == null,
                "反向验错④：同名但跨星级（1★ + 2★）**不**触发 2 合 1");

            // ---- 10. 免费牌：特许落子权 + 跨轮转正 ----
            BoardSession freeBoard = BoardSession.Create(planning, units, shellDict, layoutDict, 13, new List<string>());
            freeBoard.BeginPlanning();
            CardInstance f1 = freeBoard.Match.NewInstance("build_barracks", 2, true, true);
            freeBoard.Match.AddToHand(f1);
            int anywhere = arena.TileAt(3, 1);
            int freePlaced = freeBoard.PlaceBuild(f1.Token, anywhere);
            report.Expect(freePlaced == anywhere, "免费高星牌带特许落子权（可放任意已解锁空格）",
                $"tile={freePlaced} star={(freeBoard.BuildingAt(anywhere) != null ? freeBoard.BuildingAt(anywhere).Star : 0)}");

            BoardSession carryBoard = BoardSession.Create(planning, units, shellDict, layoutDict, 17, new List<string>());
            carryBoard.BeginPlanning();
            CardInstance f2 = carryBoard.Match.NewInstance("build_barracks", 2, true, true);
            int f2Serial = f2.Serial;
            carryBoard.Match.AddToHand(f2);
            bool freeBefore = carryBoard.Match.CostOf(f2) == 0;
            carryBoard.Match.EndPlanning();
            // CAMP_REFORGE_06A：未打出的免费牌跨轮保留（实例身份不变），只清理本轮临时免费标志。
            CardInstance normal = carryBoard.Match.Hand.Find(c => ReferenceEquals(c, f2));
            report.Expect(freeBefore && normal != null && normal.Serial == f2Serial &&
                          !normal.FreeThisTurn && !normal.FromMerge,
                "CAMP_REFORGE_06A：未打出的免费牌留在手牌，只剥离免费标志（实例身份保持）",
                normal != null ? $"serial={normal.Serial}/{f2Serial} free={normal.FreeThisTurn} m={normal.FromMerge}" : "none");
            report.Expect(normal != null && carryBoard.Match.CostOf(normal) ==
                          planning.CostForStar(planning.Cards["build_barracks"].CostCp, 2),
                "转正后按 star_cost_mult 变成正常高费牌",
                normal != null ? $"cost={carryBoard.Match.CostOf(normal)}" : "none");

            // ---- 11. 出生烙印（2026-12-02 口径：农场给兵加人、哨塔给远程加射程） ----
            BoardSession imprintBoard = BoardSession.Create(planning, units, shellDict, layoutDict, 19, new List<string>());
            imprintBoard.BeginPlanning();
            // 用"本轮免费高星牌"的特许落子权把射场直接放到 (1,2)：它横向贴着开局哨塔 (0,2)。
            // （不按列填满，避免顺位落子把三座哨塔凑成三合一，把开局哨塔吃掉。）
            CardInstance rangeCard = imprintBoard.Match.NewInstance("build_archery_range", 1, true, true);
            imprintBoard.Match.AddToHand(rangeCard);
            int rangeCell = imprintBoard.Arena.TileAt(1, 1);
            bool rangePlaced = imprintBoard.PlaceBuild(rangeCard.Token, rangeCell) > 0;

            int rangeTile = 0;
            var boardDesc = new System.Text.StringBuilder();
            foreach (BoardBuilding bb in imprintBoard.Buildings)
            {
                boardDesc.Append($"{bb.DefId}@({imprintBoard.Arena.ColumnOf(bb.Tile)},{imprintBoard.Arena.RowOf(bb.Tile)})★{bb.Star} ");
                if (bb.DefId == "archery_range") rangeTile = bb.Tile;
            }
            CellBuff rangeBuff = imprintBoard.BuffAt(rangeTile);
            imprintBoard.Match.AddToHand(imprintBoard.Match.NewInstance("ambush", 1, false, false));
            var produced = new List<PlannedSquad>();
            imprintBoard.PlayActivate("ambush", rangeTile, produced);
            // 2026-12-05 BATON_4：哨塔的「视野提升 +100 射程」已彻底删除。
            // 2026-12-18 CAMP_REFORGE_05A：靶场不再叠「箭术专精」，结果只由落点靶场基础产量决定。
            // BATON_05B：埋伏迁为「替换 2 名主体士兵为弩手」；1★ 靶场主体恰为 2 弩手 → 2 名 replaced、无剩余。
            // CAMP_REFORGE_05B：B2 靶场同排左邻 B1 农场（可征募能力）→ 给养另追加 2 名步兵；主体仍只有 2 弩手。
            PlannedSquad replacedRow = produced.Find(p => p.Origin == ProductionOrigins.Replaced);
            bool noVision = rangePlaced && replacedRow != null &&
                            produced.TrueForAll(p => Math.Abs(p.RangeAdd) < 1e-9) &&
                            replacedRow.UnitId == "alliance_crossbowman" && replacedRow.Units == 2 &&
                            replacedRow.Star == 1 &&
                            produced.TrueForAll(p => p.UnitId == "alliance_crossbowman" ||
                                (p.Origin == ProductionOrigins.ExternalFarm && p.UnitId == "alliance_footman" && p.Units == 2));
            report.Expect(noVision, "出生烙印：哨塔横邻无射程加成；埋伏在靶场 = 替换 2 弩手（同排农场另追加 2 步兵）",
                replacedRow != null
                    ? $"range_add={replacedRow.RangeAdd:0} men={replacedRow.Units} buff={rangeBuff.Describe()} board={boardDesc}"
                    : $"no squad board={boardDesc}");

            // 下一轮再测农场增产（本轮 3 CP 已花在射场 + 弩兵上）。
            imprintBoard.BeginPlanning();
            int imprintBarracksTile = 0;
            foreach (BoardBuilding bb in imprintBoard.Buildings)
                if (bb.DefId == "barracks") imprintBarracksTile = bb.Tile;
            // CAMP_REFORGE_05B：给养改同排紧邻单格 —— 在 A1 新建一座 1★ 农场（A1 右邻 A2 兵营合法）作为独立营地布局。
            CardInstance farmCard = imprintBoard.Match.NewInstance("build_farm", 1, false, false);
            imprintBoard.Match.AddToHand(farmCard);
            int sameRowFarmPlaced = imprintBoard.PlaceBuild(farmCard.Token, imprintBoard.Arena.TileAt(0, 0));
            var footmen = new List<PlannedSquad>();
            imprintBoard.Match.AddToHand(imprintBoard.Match.NewInstance("attack_infantry", 1, false, false));
            imprintBoard.PlayActivate("attack_infantry", imprintBarracksTile, footmen);
            // 2026-12-18 CAMP_REFORGE_05A：兵营基础主体 = 4 名步兵（旧：卡面 3 + 地面军团 2 = 5）；
            // 农场给养改为**独立外部追加**一条 2 名步兵（旧：并在同一条上 +2 人）。
            int farmRow = footmen.FindIndex(p => p.Origin == ProductionOrigins.ExternalFarm);
            bool farmBonus = sameRowFarmPlaced > 0 && footmen.Count >= 2 &&
                             footmen[0].Units == 4 && footmen[0].UnitsAdd == 2
                             && farmRow >= 0 && footmen[farmRow].Units == 2 &&
                             footmen[farmRow].UnitId == "alliance_footman";
            report.Expect(farmBonus, "出生烙印：兵营主体 4 名步兵 + 同排 A1 农场「粮食给养」外部追加 2 名（1★ 档，独立成条）",
                footmen.Count > 0
                    ? $"units={footmen[0].Units} layers={footmen[0].UnitsAdd} ext={(farmRow >= 0 ? footmen[farmRow].Units : -1)}"
                    : "no squad");

            // ---- 12. 结算不封顶（RESULT_01：不再套用 48 点固定上限） ----
            var applied = RoundResolver.Resolve(999.0, 0.0, 0, false);
            report.Expect(Math.Abs(applied.PlayerApplied - 999.0) < 1e-9,
                "单轮基地伤害按真实人口全量结算（cap=0 不封顶）", $"applied={applied.PlayerApplied:0.#}");
            var tie = RoundResolver.Resolve(30.0, 12.0, 0, true);
            report.Expect(Math.Abs(tie.PlayerApplied - 18.0) < 1e-9 && Math.Abs(tie.EnemyApplied) < 1e-9,
                "60 秒双方幸存 → 只扣差值");

            if (includeReverse)
            {
                report.Expect(ReverseRejectDuplicateCard(planningDict, units), "反向验错⑤：缺 card_type → 规划表校验必须报错");
                report.Expect(ReverseRejectStaticWeight(unitsDict, rules), "反向验错⑥：static 塔填非零 pop_weight → 兵种校验必须报错");
            }

            return report;
        }

        private static CardInstance FindFree(List<CardInstance> hand)
        {
            for (int i = 0; i < hand.Count; i++)
            {
                if (hand[i].FreeThisTurn) return hand[i];
            }
            return null;
        }

        private static bool ReverseRejectDuplicateCard(IDictionary<string, object> planningDict, UnitCatalog units)
        {
            var clone = CloneDict(planningDict);
            var cards = JVal.List(clone, "cards");
            if (cards != null && cards.Count > 0)
            {
                var first = JVal.AsDict(cards[0]);
                if (first != null) first["card_type"] = "nonsense";
            }
            var notes = new List<string>();
            var cfg = PlanningConfig.FromDict(clone, units, notes);
            return cfg.Validate(units).Count > 0 || notes.Count > 0;
        }

        private static bool ReverseRejectStaticWeight(IDictionary<string, object> unitsDict, CombatRules rules)
        {
            var clone = CloneDict(unitsDict);
            var units = JVal.List(clone, "units");
            if (units != null)
            {
                foreach (object o in units)
                {
                    var d = JVal.AsDict(o);
                    if (d == null) continue;
                    if (JVal.Bool(d, "static", false))
                    {
                        d["pop_weight"] = new List<object> { 5.0, 5.0, 5.0 };
                        break;
                    }
                }
            }
            var notes = new List<string>();
            var catalog = UnitCatalog.FromDict(clone, rules, notes);
            return catalog.Validate().Count > 0;
        }

        private static IDictionary<string, object> CloneDict(IDictionary<string, object> src)
        {
            // 只做浅层替换：验错只需要改一张卡/一个单位，改完就丢。
            var clone = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var kv in src) clone[kv.Key] = kv.Value;
            return clone;
        }

        private static bool HasLegacyTypeValue(IDictionary<string, object> d)
        {
            foreach (var kv in d)
            {
                if (kv.Value is string s)
                {
                    if (s == "坚固甲" || s == "神圣甲" || s == "混乱" || s == "神力") return true;
                }
                else if (kv.Value is IDictionary<string, object> child)
                {
                    if (HasLegacyTypeValue(child)) return true;
                }
                else if (kv.Value is List<object> list)
                {
                    foreach (object o in list)
                    {
                        if (o is IDictionary<string, object> cd && HasLegacyTypeValue(cd)) return true;
                    }
                }
            }
            return false;
        }

        private static bool ContainsKey(IDictionary<string, object> d, string key)
        {
            if (d == null) return false;
            if (d.ContainsKey(key)) return true;
            foreach (var kv in d)
            {
                if (kv.Value is IDictionary<string, object> child && ContainsKey(child, key)) return true;
                if (kv.Value is List<object> list)
                {
                    foreach (object o in list)
                    {
                        if (o is IDictionary<string, object> cd && ContainsKey(cd, key)) return true;
                    }
                }
            }
            return false;
        }
    }
}
