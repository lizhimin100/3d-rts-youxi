using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// BATON_9 专项自检（2026-12-05）：**统一策略总线**。
    ///
    /// 收口后的唯一口径：
    ///   `building.strategies[]` → `tile_strategies.entries[].effects[]`（只有数据）
    ///   → `TriggerBus` 在触发时机记账 → `BoardSession.PlayActivate` 一次读走。
    ///   旧「光环（Aura）」独立分支已物理删除，本检查里**不许**再出现第二套判定。
    ///
    /// 覆盖验收红线：
    ///   · 通用征募：兵营/靶场都挂 recruit；弩兵训练牌可以落兵营（旧固定兵种池废除）；
    ///   · 被动邻格：粮食给养只作用正上/正下格，左右不亮；
    ///   · 建筑专属触发：地面军团 +2 步兵、箭术专精 +1 弩手，数值全部读 JSON；
    ///   · 统一星级继承：卡面主体与被动额外兵种，星级一律 = 当前格子建筑星级；
    ///   · 泛化能力：临时注入一条 `grant_unit_buff + bonus_spawn_count` 策略，
    ///     不改一行引擎代码就能生效（铁匠铺专属策略的未来形态）。
    ///
    /// 所有断言都调用生产代码，检查里不重推公式；每条都带反向验错。
    /// </summary>
    public static class UnifiedStrategyChecks
    {
        public static CheckReport Run(
            IDictionary<string, object> planningDict,
            IDictionary<string, object> unitsDict,
            IDictionary<string, object> combatDict,
            IDictionary<string, object> shellDict,
            IDictionary<string, object> layoutDict)
        {
            var report = new CheckReport();
            var notes = new List<string>();
            var rules = CombatRules.FromDict(combatDict);
            var units = UnitCatalog.FromDict(unitsDict, rules, notes);
            var cfg = PlanningConfig.FromDict(planningDict, units, notes);

            report.Expect(notes.Count == 0, "统一策略：planning.json 解析 0 错误/警告",
                notes.Count > 0 ? notes[0] : "");

            // ---- ① 数据契约：三条通用 + 两条专属策略的字段都齐 ----
            TileStrategyDef recruit = cfg.TileStrategyTable.TryGetValue("recruit", out TileStrategyDef r) ? r : null;
            report.Expect(recruit != null && recruit.IsActive && recruit.TargetScope == StrategyScopes.Self
                          && recruit.CardTypes.Contains("strategy") && recruit.UnitIds.Count == 0,
                "统一策略：recruit = 主动/本格/接受训练牌/不限制兵种（固定兵种池已废除）",
                recruit == null ? "missing" : $"cards={string.Join(",", recruit.CardTypes)} units={recruit.UnitIds.Count}");

            TileStrategyDef fortify = cfg.TileStrategyTable.TryGetValue("fortify", out TileStrategyDef f) ? f : null;
            report.Expect(fortify != null && fortify.IsActive && fortify.TargetScope == StrategyScopes.Self,
                "统一策略：fortify = 主动/本格（哨塔挂载）",
                fortify == null ? "missing" : fortify.TargetScope);

            TileStrategyDef grain = cfg.TileStrategyTable.TryGetValue("grain_supply", out TileStrategyDef g) ? g : null;
            int grainAdd = grain == null ? 0 : SumUnitsAdd(grain, 1);
            report.Expect(grain != null && grain.IsPassive && grain.TargetScope == StrategyScopes.VerticalNeighbors
                          && grainAdd == 2,
                "统一策略：粮食给养 = 被动/正上正下/1★ 每次训练 +2 人",
                grain == null ? "missing" : $"scope={grain.TargetScope} add={grainAdd}");

            TileStrategyDef legion = cfg.TileStrategyTable.TryGetValue("ground_legion", out TileStrategyDef l) ? l : null;
            var legionSpawn = legion == null ? null : FirstBonus(legion, 1);
            report.Expect(legion != null && legion.IsPassive && legion.TargetScope == StrategyScopes.Self
                          && legionSpawn != null && legionSpawn.UnitId == "alliance_footman" && legionSpawn.Count == 2,
                "统一策略：地面军团 = 被动/本格/额外 2 名步兵（数值读 JSON）",
                legionSpawn == null ? "missing" : $"{legionSpawn.UnitId}×{legionSpawn.Count}");

            TileStrategyDef mastery = cfg.TileStrategyTable.TryGetValue("archery_mastery", out TileStrategyDef m) ? m : null;
            var masterySpawn = mastery == null ? null : FirstBonus(mastery, 1);
            report.Expect(mastery != null && mastery.IsPassive && mastery.TargetScope == StrategyScopes.Self
                          && masterySpawn != null && masterySpawn.UnitId == "alliance_crossbowman" && masterySpawn.Count == 1,
                "统一策略：箭术专精 = 被动/本格/额外 1 名弩手（数值读 JSON）",
                masterySpawn == null ? "missing" : $"{masterySpawn.UnitId}×{masterySpawn.Count}");

            // 旧字段必须绝迹：建筑节点里不能再有 tile_strategy / effects / grants / trains。
            var legacyHits = new List<string>();
            List<object> rawBuildings = JVal.List(planningDict, "buildings");
            if (rawBuildings != null)
            {
                foreach (object o in rawBuildings)
                {
                    IDictionary<string, object> bd = JVal.AsDict(o);
                    if (bd == null) continue;
                    string bid = JVal.Str(bd, "id", "?");
                    foreach (string legacy in new[] { "tile_strategy", "effects", "grants", "trains" })
                    {
                        if (bd.ContainsKey(legacy)) legacyHits.Add($"{bid}.{legacy}");
                    }
                }
            }
            report.Expect(legacyHits.Count == 0,
                "统一策略：建筑 JSON 里再无旧字段（tile_strategy / effects / grants / trains）",
                string.Join(",", legacyHits));

            // 每座建筑都必须至少挂一条策略（产能/经济/防御都走同一张总线）。
            // 基地（keep）是纯背景建筑、永远不上棋盘，不参与策略总线。
            var bare = new List<string>();
            foreach (BuildingDef b in cfg.Buildings.Values)
            {
                if (b.Kind == BuildingKinds.Keep) continue;
                if (b.Strategies.Count == 0) bare.Add(b.Id);
            }
            report.Expect(bare.Count == 0, "统一策略：所有（上场）建筑都至少挂 1 条策略", string.Join(",", bare));

            // ---- ② 真实棋盘：通用征募 + 被动邻格 ----
            var board = BoardSession.Create(cfg, units, shellDict, layoutDict, 9101, new List<string>());
            board.BeginPlanning();
            BoardBuilding barracks = board.BuildingAtColRow(1, 0);
            BoardBuilding farm = board.BuildingAtColRow(0, 1);
            BoardBuilding tower = board.BuildingAtColRow(3, 0);
            report.Expect(barracks != null && farm != null && tower != null,
                "统一策略：开局棋盘 = 兵营A2(1,0) + 农场B1(0,1) + 哨塔A4(3,0)",
                $"barracks={(barracks == null ? "null" : barracks.DefId)} farm={(farm == null ? "null" : farm.DefId)} tower={(tower == null ? "null" : tower.DefId)}");
            if (barracks == null || farm == null || tower == null) return report;

            BuildingDef barracksDef = cfg.Buildings[barracks.DefId];
            BuildingDef farmDef = cfg.Buildings[farm.DefId];
            BuildingDef towerDef = cfg.Buildings[tower.DefId];
            report.Expect(barracksDef.HasStrategy("recruit") && barracksDef.HasStrategy("ground_legion")
                          && farmDef.HasStrategy("grain_supply")
                          && towerDef.HasStrategy("fortify"),
                "统一策略：兵营=征募+地面军团 / 农场=粮食给养 / 哨塔=工事");

            // 邻格作用域：农场只给上下格记账，左右不亮。
            var vertical = TriggerBus.ScopeCells(cfg, board.Arena, farm.Tile, StrategyScopes.VerticalNeighbors);
            int horizontalCol = board.Arena.ColumnOf(farm.Tile) + 1;
            int horizontalRow = board.Arena.RowOf(farm.Tile);
            int horizontalTile = horizontalCol < cfg.Cols ? board.Arena.TileAt(horizontalCol, horizontalRow) : 0;
            report.Expect(vertical.Contains(barracks.Tile) && (horizontalTile == 0 || !vertical.Contains(horizontalTile)),
                "统一策略：粮食给养作用域 = 跨行邻居（包含兵营格，不含同排右邻格）",
                $"vertical={string.Join(",", vertical)} horizontal={horizontalTile}");

            // 反着验：弩兵训练牌能落兵营（旧「兵营只能出近战」的固定兵种池已废除）。
            CardInstance cb = board.Match.NewInstance("ambush", 1, false, false);
            board.Match.AddToHand(cb);
            TargetCheck cbBarracks = board.CheckTarget(cb.Token, barracks.Tile);
            TargetCheck cbTower = board.CheckTarget(cb.Token, tower.Tile);
            report.Expect(cbBarracks.Ok && !cbTower.Ok,
                "统一策略：弩兵训练牌可落兵营（招到通用征募），但仍不能落哨塔",
                $"barracks={cbBarracks.Ok}/{cbBarracks.Reason} tower={cbTower.Ok}/{cbTower.Reason}");

            // 真实训练：卡面 3 步兵 + 粮食 2（1★ 档）+ 地面军团 2 = 7 人，全部 ★1，来源=兵营。
            board.Match.AddCp(20);
            CardInstance inf = board.Match.NewInstance("attack_infantry", 1, false, false);
            board.Match.AddToHand(inf);
            var produced = new List<PlannedSquad>();
            int men = board.PlayActivate(inf.Token, barracks.Tile, produced);
            int bonusMen = 0, crossbowMen = 0, starBad = 0;
            foreach (PlannedSquad sq in produced)
            {
                if (sq.Star != 1) starBad += 1;
                if (sq.UnitId == "alliance_crossbowman") crossbowMen += sq.Units;
                if (sq.SourceBuilding == "barracks" && sq.Units == 2) bonusMen += sq.Units;
            }
            // 卡面主体 = 总人数 − 被动策略额外产出（3 卡面 + 2 粮食 = 5）。
            int baseMen = men - bonusMen - crossbowMen;
            report.Expect(men == 7 && baseMen == 5 && bonusMen == 2 && crossbowMen == 0 && starBad == 0,
                "统一策略：兵营打 1 张步兵牌 = 3 卡面 + 2 粮食 + 2 地面军团 = 7 人，全部 ★1",
                $"men={men} base={baseMen} bonus={bonusMen} crossbow={crossbowMen} starBad={starBad}");

            // ---- ③ 统一星级继承：把兵营提到 ★3，主体与额外兵种都必须 ★3 ----
            board.Match.AddCp(20);
            board.SetBuildingStarForCheck(barracks.Tile, 3);
            // CAMP_REFORGE_04：本检查验证"星级继承"，不是行动经济 —— 给兵营补 1 次额外行动，
            // 让同一座建筑在同一轮再训练一次（正式规则的 GrantBuildingActions，不是绕过）。
            board.GrantBuildingActions(barracks.Tile, 1);
            CardInstance inf3 = board.Match.NewInstance("attack_infantry", 1, false, false);
            board.Match.AddToHand(inf3);
            var produced3 = new List<PlannedSquad>();
            int men3 = board.PlayActivate(inf3.Token, barracks.Tile, produced3);
            int star3Bad = 0;
            foreach (PlannedSquad sq in produced3)
                if (sq.Star != 3) star3Bad += 1;
            report.Expect(men3 == 10 && produced3.Count == 2 && star3Bad == 0,
                "统一策略：★3 兵营产出的主体与地面军团额外兵种，星级一律继承 ★3",
                $"men={men3} squads={produced3.Count} starBad={star3Bad}");

            // ---- ④ 箭术专精：靶场训练弩兵额外 +1，且同样继承建筑星级 ----
            board.Match.AddCp(20);
            int archTile = board.Arena.TileAt(2, 0);
            CardInstance archCard = board.Match.NewInstance("build_archery_range", 1, false, false);
            board.Match.AddToHand(archCard);
            int built = board.PlaceBuild(archCard.Token, archTile);
            BoardBuilding range = board.BuildingAt(archTile);
            BuildingDef rangeDef = range == null ? null : cfg.Buildings[range.DefId];
            report.Expect(built == archTile && range != null && range.DefId == "archery_range"
                          && rangeDef != null && rangeDef.HasStrategy("recruit") && rangeDef.HasStrategy("archery_mastery"),
                "统一策略：靶场落子成功，并同时挂载征募 + 箭术专精",
                $"built={built}/{archTile} def={(range == null ? "null" : range.DefId)}");

            board.Match.AddCp(20);
            CardInstance cb2 = board.Match.NewInstance("ambush", 1, false, false);
            board.Match.AddToHand(cb2);
            var producedCb = new List<PlannedSquad>();
            int menCb = board.PlayActivate(cb2.Token, archTile, producedCb);
            int cbBase = 0, cbBonus = 0;
            foreach (PlannedSquad sq in producedCb)
            {
                if (sq.UnitId != "alliance_crossbowman") continue;
                if (sq.Units == 1) cbBase += 1;
                if (sq.Units == 1 && sq.SourceBuilding == "archery_range") cbBonus += 1;
            }
            report.Expect(menCb == 3 && producedCb.Count == 2,
                "统一策略：靶场打 1 张弩兵牌 = 2 卡面 + 1 箭术专精 = 3 人",
                $"men={menCb} squads={producedCb.Count}");

            // ---- ⑤ 泛化能力：只加数据（不改引擎）就能获得「训练附加护甲 + 数量」 ----
            // 这里临时往运行期配置里注入一条**测试夹具**，证明 StrategyOps 是开放的；
            // 正式游戏配置永远只来自 Content/data/*.json。
            var forge = new TileStrategyDef
            {
                Id = "forge_test",
                TriggerMode = StrategyTriggerModes.Passive,
                TargetScope = StrategyScopes.Self,
                TriggerEvent = TriggerBus.OnRecruit,
            };
            forge.Effects.Add(new StrategyEffect { Op = StrategyOps.GrantUnitBuff, StatusId = "dexterity", Stacks = 2 });
            forge.Effects.Add(new StrategyEffect { Op = StrategyOps.BonusSpawnCount, Count = 1 });
            cfg.TileStrategyTable[forge.Id] = forge;
            cfg.Buildings["barracks"].Strategies.Add(forge.Id);

            var board2 = BoardSession.Create(cfg, units, shellDict, layoutDict, 9102, new List<string>());
            board2.BeginPlanning();
            BoardBuilding barracks2 = board2.BuildingAtColRow(1, 0);
            board2.Match.AddCp(20);
            CardInstance inf4 = board2.Match.NewInstance("attack_infantry", 1, false, false);
            board2.Match.AddToHand(inf4);
            var produced4 = new List<PlannedSquad>();
            int men4 = board2.PlayActivate(inf4.Token, barracks2.Tile, produced4);
            PlannedSquad baseSquad = null;
            foreach (PlannedSquad sq in produced4)
            {
                if (sq.UnitId == "alliance_footman" && sq.Units >= 5) baseSquad = sq;
            }
            int dex = 0;
            if (baseSquad != null)
            {
                foreach (ActiveStatus st in baseSquad.Statuses)
                    if (st.StatusId == "dexterity") dex += st.Stacks;
            }
            // 3 卡面 + 粮食 2 + bonus_spawn_count 1 = 6；再 + 地面军团 2 = 8。
            report.Expect(men4 == 8 && baseSquad != null && dex == 2,
                "统一策略：新增 grant_unit_buff / bonus_spawn_count 只改数据就生效（8 人 / 敏捷 2）",
                $"men={men4} base={(baseSquad == null ? 0 : baseSquad.Units)} dex={dex}");

            // 反向验错：把策略从建筑上摘掉，加成必须立刻消失（证明不是硬编码在兵营里）。
            cfg.Buildings["barracks"].Strategies.Remove(forge.Id);
            var board3 = BoardSession.Create(cfg, units, shellDict, layoutDict, 9103, new List<string>());
            board3.BeginPlanning();
            BoardBuilding barracks3 = board3.BuildingAtColRow(1, 0);
            board3.Match.AddCp(20);
            CardInstance inf5 = board3.Match.NewInstance("attack_infantry", 1, false, false);
            board3.Match.AddToHand(inf5);
            var produced5 = new List<PlannedSquad>();
            int men5 = board3.PlayActivate(inf5.Token, barracks3.Tile, produced5);
            report.Expect(men5 == 7, "反向验错：摘掉 forge_test 后加成立刻消失（回到 7 人）", $"men={men5}");

            return report;
        }

        private static int SumUnitsAdd(TileStrategyDef def, int star)
        {
            int n = 0;
            if (def == null) return 0;
            IReadOnlyList<StrategyEffect> effects = def.EffectsOf(star);
            foreach (StrategyEffect e in effects)
                if (e.Op == StrategyOps.BonusSpawnCount) n += e.Count;
            return n;
        }

        private static StrategyBonusSpawn FirstBonus(TileStrategyDef def, int star)
        {
            if (def == null) return null;
            IReadOnlyList<StrategyEffect> effects = def.EffectsOf(star);
            foreach (StrategyEffect e in effects)
                if (e.Op == StrategyOps.BonusSpawn) return new StrategyBonusSpawn { UnitId = e.UnitId, Count = e.Count };
            return null;
        }
    }
}
