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
    ///   · 结算封顶。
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
            var planning = PlanningConfig.FromDict(planningDict, units, notes);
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
            report.Expect(footman != null && footman.PopWeightOf(1) == 1.0 && footman.PopWeightOf(3) == 4.0,
                "步兵 pop_weight 是 1/2/4（1→2→3 星）",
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
            report.Expect(planning.Cols == 6 && planning.Rows == 3, "棋盘是 6 列 × 3 行（(col,row) 二维）",
                $"{planning.Cols}×{planning.Rows}");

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
                "开局预设 = 1 农场 + 1 兵营 + 1 哨塔（无 3D 基地）",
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
            report.Expect(arena.ColumnCount == planning.Cols && arena.RowCount == planning.Rows,
                "(col,row) 拓扑 = 6×3", $"{arena.ColumnCount}×{arena.RowCount}");

            int barracksTile = arena.TileAt(0, 1);
            var startDesc = new System.Text.StringBuilder();
            foreach (var rec in board.Log) startDesc.Append(rec).Append(' ');
            report.Expect(barracksTile > 0 && board.BuildingAt(barracksTile) != null &&
                          board.BuildingAt(barracksTile).DefId == "barracks",
                "兵营落在 (0,1)",
                $"tile={barracksTile} log={startDesc}");
            report.Expect(board.BuildingAt(arena.TileAt(0, 0)) != null &&
                          board.BuildingAt(arena.TileAt(0, 2)) != null,
                "农场在 (0,0)、哨塔在 (0,2)（第 0 列一站齐三种地块策略）");

            // 粮食层数：纵向相邻的农场 → 兵营格 +1 人
            CellBuff barracksBuff = board.BuffAt(barracksTile);
            report.Expect(barracksBuff.UnitsAdd == 1 && barracksBuff.LayersOf("food") == 1,
                "农场纵向相邻 → 兵营格「粮食充足」×1（每张进攻牌 +1 人）",
                barracksBuff.Describe());
            BuildingDef barracksDef = planning.Buildings["barracks"];
            report.Expect(barracksDef.HasTileStrategy(TileStrategies.BarracksRecruit),
                "兵营本格授予 tile_strategy=barracks_recruit");

            // 纵向/横向的反向验错：农场只认纵向，哨塔只认横向
            var farmList = new List<BoardBuilding>
            {
                new BoardBuilding { Tile = arena.TileAt(1, 1), DefId = "farm", Star = 1 },
                new BoardBuilding { Tile = barracksTile, DefId = "barracks", Star = 1 },
            };
            var farmBuffs = TriggerBus.Evaluate(planning, arena, farmList, TriggerBus.OnRecruit);
            int horizontalFood = farmBuffs.TryGetValue(barracksTile, out CellBuff hb) ? hb.UnitsAdd : 0;
            report.Expect(horizontalFood == 0, "反向验错①：农场横向相邻**不**触发粮食增产", $"units_add={horizontalFood}");

            var towerList = new List<BoardBuilding>
            {
                new BoardBuilding { Tile = arena.TileAt(1, 1), DefId = "watchtower", Star = 1 },
                new BoardBuilding { Tile = barracksTile, DefId = "barracks", Star = 1 },
            };
            var towerBuffs = TriggerBus.Evaluate(planning, arena, towerList, TriggerBus.OnRecruit);
            double horizontalRange = towerBuffs.TryGetValue(barracksTile, out CellBuff tb) ? tb.RangeAdd : 0.0;
            report.Expect(Math.Abs(horizontalRange - 100.0) < 1e-9,
                "哨塔横向相邻 → 「视野提升」×1（远程射程 +100）", $"range_add={horizontalRange:0}");

            var towerVert = new List<BoardBuilding>
            {
                new BoardBuilding { Tile = arena.TileAt(0, 0), DefId = "watchtower", Star = 1 },
                new BoardBuilding { Tile = barracksTile, DefId = "barracks", Star = 1 },
            };
            var towerVertBuffs = TriggerBus.Evaluate(planning, arena, towerVert, TriggerBus.OnRecruit);
            double verticalRange = towerVertBuffs.TryGetValue(barracksTile, out CellBuff tvb) ? tvb.RangeAdd : 0.0;
            report.Expect(Math.Abs(verticalRange) < 1e-9, "反向验错②：哨塔纵向相邻**不**触发视野提升",
                $"range_add={verticalRange:0}");

            // ---- 6. 自由选格（2026-12-04 BATON_3：废除「按列从上到下填满」）----
            CardInstance barracksCard = board.Match.NewInstance("build_barracks", 1, false, false);
            board.Match.AddToHand(barracksCard);
            int cpBeforeBuild = board.Match.Cp;
            int noTile = board.PlaceBuild(barracksCard.Token, 0);
            report.Expect(noTile == 0, "反向验错③：建造牌不给格子（tile=0 空挥）被拒绝", $"ret={noTile}");
            report.Expect(board.Match.Cp == cpBeforeBuild, "被拒绝的落子不扣 CP", $"cp={board.Match.Cp}");

            int farTile = arena.TileAt(5, 2);
            BuildTargets farTargets = board.GetValidBuildTargets(barracksCard);
            report.Expect(farTargets.Empty.Contains(farTile) && farTargets.Empty.Count == board.EmptyTiles().Count,
                "GetValidBuildTargets：所有已解锁空格都进 EmptyBuildTiles",
                farTargets.Describe());

            int placed = board.PlaceBuild(barracksCard.Token, farTile);
            report.Expect(placed == farTile, "建造牌指哪建哪（落在最远端的 (5,2)，不再被顺位绑住）",
                $"tile={placed} want={farTile}");

            // ---- 7. 只吃 CP，没有人口上限 ----
            board.Match.AddToHand(board.Match.NewInstance("attack_infantry", 1, false, false));
            int cpBefore = board.Match.Cp;
            int men = board.PlayActivate("attack_infantry");
            report.Expect(men > 0 && board.Match.Cp == cpBefore - board.Cfg.Cards["attack_infantry"].CostCp,
                "进攻牌只扣 CP（没有任何人口上限拦截）", $"men={men} cp={board.Match.Cp}");
            report.Expect(board.Match.ArmyPop > 0, "进攻产出计入战场人口（pop_weight 计数）",
                $"pop={board.Match.ArmyPop}");

            // ---- 8. 三合一 · 轨道 1（手牌叠打） ----
            BoardSession stackBoard = BoardSession.Create(planning, units, shellDict, layoutDict, 7, new List<string>());
            stackBoard.BeginPlanning();
            int stackTile = stackBoard.BuildingAtColRow(0, 1) != null
                ? stackBoard.BuildingAtColRow(0, 1).Tile : 0;
            int starAfter = 1;
            for (int i = 0; i < planning.MergeRequired - 1; i++)
            {
                // 3 CP 经济：叠打一张兵营要 2 CP，一轮只够一次 —— 跨轮继续叠（真实玩法也是这么走的）。
                if (i > 0) stackBoard.BeginPlanning();
                CardInstance c = stackBoard.Match.NewInstance("build_barracks", 1, false, false);
                stackBoard.Match.AddToHand(c);
                int at = stackBoard.PlaceBuild(c.Token, stackTile);
                if (at <= 0) break;
                BoardBuilding bb = stackBoard.BuildingAt(stackTile);
                starAfter = bb != null ? bb.Star : 0;
            }
            report.Expect(starAfter == 2, "轨道 1：同格叠打 3 张同名同星建造牌 → 升到 2 星", $"star={starAfter}");
            CardInstance freeCard = FindFree(stackBoard.Match.Hand);
            report.Expect(freeCard != null && freeCard.Star == 2 && freeCard.FreeThisTurn,
                "三合一产物：本轮免费的 ★2 建造牌进入手牌",
                freeCard != null ? freeCard.Token : "none");

            // ---- 9. 三合一 · 轨道 2（棋盘凑齐）+ 连环 ----
            BoardSession mergeBoard = BoardSession.Create(planning, units, shellDict, layoutDict, 11, new List<string>());
            mergeBoard.BeginPlanning();
            for (int i = 0; i < planning.MergeRequired; i++)
            {
                // 每轮 3 CP 只够 1 座兵营（2 CP）—— 棋盘凑齐走三轮，与真实玩法一致。
                if (i > 0) mergeBoard.BeginPlanning();
                CardInstance c = mergeBoard.Match.NewInstance("build_barracks", 1, false, false);
                mergeBoard.Match.AddToHand(c);
                // 自由选格：每次都落到"当前第一个合法空格"，三座同名同星凑齐后由流水线合并。
                BuildTargets mt = mergeBoard.GetValidBuildTargets(c);
                int at = mt.Empty.Count > 0 ? mt.Empty[0] : 0;
                mergeBoard.PlaceBuild(c.Token, at);
            }
            int barracksCount = 0;
            int star2 = 0;
            foreach (BoardBuilding b in mergeBoard.Buildings)
            {
                if (b.DefId != "barracks") continue;
                barracksCount += 1;
                if (b.Star == 2) star2 += 1;
            }
            report.Expect(barracksCount == 2 && star2 == 1,
                "轨道 2：棋盘凑齐 3 座 ★1 → 合成 1 座 ★2（腾空 2 格）",
                $"barracks={barracksCount} star2={star2}");

            // 跨星级不合并（纯流水线口径）
            var mixed = new List<BoardBuilding>
            {
                new BoardBuilding { Tile = 101, DefId = "barracks", Star = 1 },
                new BoardBuilding { Tile = 102, DefId = "barracks", Star = 1 },
                new BoardBuilding { Tile = 103, DefId = "barracks", Star = 2 },
            };
            report.Expect(MergePipeline.Plan(planning, mixed) == null,
                "反向验错④：同名但跨星级（1/1/2）**不**触发三合一");

            // ---- 10. 免费牌：特许落子权 + 跨轮转正 ----
            BoardSession freeBoard = BoardSession.Create(planning, units, shellDict, layoutDict, 13, new List<string>());
            freeBoard.BeginPlanning();
            CardInstance f1 = freeBoard.Match.NewInstance("build_barracks", 2, true, true);
            freeBoard.Match.AddToHand(f1);
            int anywhere = arena.TileAt(5, 2);
            int freePlaced = freeBoard.PlaceBuild(f1.Token, anywhere);
            report.Expect(freePlaced == anywhere, "免费高星牌带特许落子权（可放任意已解锁空格）",
                $"tile={freePlaced} star={(freeBoard.BuildingAt(anywhere) != null ? freeBoard.BuildingAt(anywhere).Star : 0)}");

            BoardSession carryBoard = BoardSession.Create(planning, units, shellDict, layoutDict, 17, new List<string>());
            carryBoard.BeginPlanning();
            CardInstance f2 = carryBoard.Match.NewInstance("build_barracks", 2, true, true);
            carryBoard.Match.AddToHand(f2);
            carryBoard.Match.EndPlanning();
            CardInstance normal = null;
            foreach (CardInstance c in carryBoard.Match.DrawPile)
            {
                if (c.DefId == "build_barracks" && c.Star == 2 && !c.FreeThisTurn) { normal = c; break; }
            }
            report.Expect(normal != null, "未打出的免费牌在本轮结束时剥离免费标签（进弃牌堆）");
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
            int rangeCell = imprintBoard.Arena.TileAt(1, 2);
            bool rangePlaced = imprintBoard.PlaceBuild(rangeCard.Token, rangeCell) > 0;

            int rangeTile = 0;
            var boardDesc = new System.Text.StringBuilder();
            foreach (BoardBuilding bb in imprintBoard.Buildings)
            {
                boardDesc.Append($"{bb.DefId}@({imprintBoard.Arena.ColumnOf(bb.Tile)},{imprintBoard.Arena.RowOf(bb.Tile)})★{bb.Star} ");
                if (bb.DefId == "archery_range") rangeTile = bb.Tile;
            }
            CellBuff rangeBuff = imprintBoard.BuffAt(rangeTile);
            imprintBoard.Match.AddToHand(imprintBoard.Match.NewInstance("attack_crossbowman", 1, false, false));
            var produced = new List<PlannedSquad>();
            imprintBoard.PlayActivate("attack_crossbowman", rangeTile, produced);
            bool imprint = rangePlaced && produced.Count > 0 &&
                           produced.TrueForAll(p => Math.Abs(p.RangeAdd - 100.0) < 1e-9 && p.Units == 4);
            report.Expect(imprint, "出生烙印：哨塔横邻的射场产出的弩兵自带 +100 射程",
                produced.Count > 0
                    ? $"range_add={produced[0].RangeAdd:0} men={produced[0].Units} buff={rangeBuff.Describe()} board={boardDesc}"
                    : $"no squad board={boardDesc}");

            // 下一轮再测农场增产（本轮 3 CP 已花在射场 + 弩兵上）。
            imprintBoard.BeginPlanning();
            int imprintBarracksTile = 0;
            foreach (BoardBuilding bb in imprintBoard.Buildings)
                if (bb.DefId == "barracks") imprintBarracksTile = bb.Tile;
            var footmen = new List<PlannedSquad>();
            imprintBoard.Match.AddToHand(imprintBoard.Match.NewInstance("attack_infantry", 1, false, false));
            imprintBoard.PlayActivate("attack_infantry", imprintBarracksTile, footmen);
            bool farmBonus = footmen.Count > 0 && footmen[0].Units == 5 && footmen[0].UnitsAdd == 1;
            report.Expect(farmBonus, "出生烙印：农场 1 层粮食让每张进攻牌从 4 名变 5 名",
                footmen.Count > 0 ? $"units={footmen[0].Units} layers={footmen[0].UnitsAdd}" : "no squad");

            // ---- 12. 结算封顶 ----
            var applied = RoundResolver.Resolve(999.0, 0.0, tuning.BaseDamageCap, false);
            report.Expect(Math.Abs(applied.PlayerApplied - tuning.BaseDamageCap) < 1e-9,
                "单轮基地伤害封顶生效", $"cap={tuning.BaseDamageCap}");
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
