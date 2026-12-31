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
            // CAMP_REFORGE_06B：正式开局已改为九格空盘；本专项依赖过渡三建筑做统一策略断言，显式构造测试初态。
            var cfg = PlanningConfig.FromDict(TestLayouts.WithTransitionCamp(planningDict), units, notes);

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
            int grainAdd = grain == null ? 0 : FirstExternal(grain, 1);
            report.Expect(grain != null && grain.IsPassive && grain.TargetScope == StrategyScopes.SameRowAdjacent
                          && grain.TargetCapability == BuildingCapabilities.Recruit && grainAdd == 2,
                "统一策略：粮食给养 = 被动/同排紧邻左优先/目标可征募/1★ 外部追加 2 名步兵",
                grain == null ? "missing" : $"scope={grain.TargetScope}/{grain.TargetCapability} ext={grainAdd}");
            TileStrategyDef forgeDef = cfg.TileStrategyTable.TryGetValue("blacksmith_forge", out TileStrategyDef fg) ? fg : null;
            TileStrategyDef lumber = cfg.TileStrategyTable.TryGetValue("lumber_fortify", out TileStrategyDef lm) ? lm : null;
            report.Expect(forgeDef != null && forgeDef.TargetScope == StrategyScopes.SameRowAdjacent &&
                          forgeDef.TargetCapability == BuildingCapabilities.Troops &&
                          lumber != null && lumber.TargetScope == StrategyScopes.SelfAndSameRowBothAdjacent &&
                          string.IsNullOrEmpty(lumber.TargetCapability) &&
                          FirstGrant(lumber, 1) == 1 && FirstGrant(lumber, 3) == 3,
                "统一策略：铁匠铺=同排紧邻(可训练士兵) / 伐木场【伐木】=自身+同排紧邻(不限能力) 授予工事 1/2/3",
                $"forge={(forgeDef == null ? "missing" : forgeDef.TargetScope + "/" + forgeDef.TargetCapability)} " +
                $"lumber={(lumber == null ? "missing" : lumber.TargetScope + "/" + lumber.TargetCapability)}");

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
            // CAMP_REFORGE_05A：兵营不再挂「地面军团」—— 基础产量写进 base_production（4/5/6），
            // 旧策略定义仍留在策略表里只为兼容读取，任何建筑都不再挂载它。
            report.Expect(barracksDef.HasStrategy("recruit") && !barracksDef.HasStrategy("ground_legion")
                          && farmDef.HasStrategy("grain_supply")
                          && towerDef.HasStrategy("fortify")
                          && barracksDef.BaseProductionFor(TileStrategies.Recruit) != null
                          && barracksDef.BaseProductionFor(TileStrategies.Recruit).CountOf(1) == 4,
                "统一策略：兵营=征募 + 基础产量 4/5/6 / 农场=粮食给养 / 哨塔=工事",
                $"base={barracksDef.BaseProductionFor(TileStrategies.Recruit)?.Describe()}");

            // CAMP_REFORGE_05B：同排紧邻左优先单格 —— 过渡开局 B1 农场右邻 B2 是空格 → 不支援任何建筑；
            // 在 A1 新建一座同排农场后，它右邻 A2 兵营 = 唯一合法目标（给养 +2）。
            List<SupportLink> defaultLinks = TriggerBus.Links(cfg, board.Arena,
                new List<BoardBuilding>(board.Buildings), TriggerBus.OnRecruit);
            bool defaultNoSupply = defaultLinks.TrueForAll(l => l.FromTile != farm.Tile);
            board.Match.AddCp(20);
            CardInstance farmCard = board.Match.NewInstance("build_farm", 1, false, false);
            board.Match.AddToHand(farmCard);
            int sameRowFarmTile = board.PlaceBuild(farmCard.Token, board.Arena.TileAt(0, 0));   // A1
            var withFarm = new List<BoardBuilding>(board.Buildings);
            var sameLinks = TriggerBus.Links(cfg, board.Arena, withFarm, TriggerBus.OnRecruit);
            SupportLink grainLink = sameLinks.Find(l => l.FromTile == sameRowFarmTile);
            report.Expect(defaultNoSupply && sameRowFarmTile == board.Arena.TileAt(0, 0) &&
                          grainLink != null && grainLink.ToTile == barracks.Tile &&
                          grainLink.StrategyId == "grain_supply",
                "统一策略：粮食给养同排紧邻左优先（过渡开局 B1 无目标；A1 农场右邻 A2 兵营）",
                $"sameRowFarm={sameRowFarmTile} target={(grainLink == null ? 0 : grainLink.ToTile)}");

            // 反着验：弩兵训练牌能落兵营（旧「兵营只能出近战」的固定兵种池已废除）。
            CardInstance cb = board.Match.NewInstance("ambush", 1, false, false);
            board.Match.AddToHand(cb);
            TargetCheck cbBarracks = board.CheckTarget(cb.Token, barracks.Tile);
            TargetCheck cbTower = board.CheckTarget(cb.Token, tower.Tile);
            report.Expect(cbBarracks.Ok && !cbTower.Ok,
                "统一策略：弩兵训练牌可落兵营（招到通用征募），但仍不能落哨塔",
                $"barracks={cbBarracks.Ok}/{cbBarracks.Reason} tower={cbTower.Ok}/{cbTower.Reason}");

            // 真实征募：兵营基础主体 4 步兵 + 同排 A1 农场给养外部追加 2（1★ 档）= 6 人，全部 ★1，来源=兵营。
            board.Match.AddCp(20);
            CardInstance inf = board.Match.NewInstance("attack_infantry", 1, false, false);
            board.Match.AddToHand(inf);
            var produced = new List<PlannedSquad>();
            int men = board.PlayActivate(inf.Token, barracks.Tile, produced);
            int bodyMen = 0, farmMen = 0, starBad = 0;
            foreach (PlannedSquad sq in produced)
            {
                if (sq.Star != 1) starBad += 1;
                if (ProductionOrigins.IsBody(sq.Origin)) bodyMen += sq.Units;
                if (sq.Origin == ProductionOrigins.ExternalFarm && sq.UnitId == "alliance_footman")
                    farmMen += sq.Units;
            }
            report.Expect(men == 6 && bodyMen == 4 && farmMen == 2 && starBad == 0,
                "统一策略：兵营打 1 张训练牌 = 主体 4 步兵 + 同排农场给养 2 步兵 = 6 人，全部 ★1",
                $"men={men} body={bodyMen} farm={farmMen} starBad={starBad}");

            // ---- ③ 统一星级继承：把兵营提到 ★3，主体与外部追加都必须 ★3 ----
            board.Match.AddCp(20);
            board.SetBuildingStarForCheck(barracks.Tile, 3);
            // CAMP_REFORGE_04：本检查验证"星级继承"，不是行动经济 —— 给兵营补 1 次额外行动，
            // 让同一座建筑在同一轮再征募一次（正式规则的 GrantBuildingActions，不是绕过）。
            board.GrantBuildingActions(barracks.Tile, 1);
            CardInstance inf3 = board.Match.NewInstance("attack_infantry", 1, false, false);
            board.Match.AddToHand(inf3);
            var produced3 = new List<PlannedSquad>();
            int men3 = board.PlayActivate(inf3.Token, barracks.Tile, produced3);
            int star3Bad = 0;
            foreach (PlannedSquad sq in produced3)
                if (sq.Star != 3) star3Bad += 1;
            report.Expect(men3 == 8 && produced3.Count == 2 && star3Bad == 0,
                "统一策略：★3 兵营 = 主体 6 + 同排 A1 农场给养 2（农场仍 1★）= 8 人；星级继承 —— 主体与外部追加一律 ★3",
                $"men={men3} squads={produced3.Count} starBad={star3Bad}");

            // ---- ④ 靶场：同一张训练牌落在这里产弩手（基础产量 2/3/4），不再叠箭术专精 ----
            board.Match.AddCp(20);
            int archTile = board.Arena.TileAt(2, 0);
            CardInstance archCard = board.Match.NewInstance("build_archery_range", 1, false, false);
            board.Match.AddToHand(archCard);
            int built = board.PlaceBuild(archCard.Token, archTile);
            BoardBuilding range = board.BuildingAt(archTile);
            BuildingDef rangeDef = range == null ? null : cfg.Buildings[range.DefId];
            report.Expect(built == archTile && range != null && range.DefId == "archery_range"
                          && rangeDef != null && rangeDef.HasStrategy("recruit")
                          && !rangeDef.HasStrategy("archery_mastery")
                          && rangeDef.BaseProductionFor(TileStrategies.Recruit).CountOf(1) == 2,
                "统一策略：靶场落子成功，只挂征募 + 基础产量 2/3/4 名弩手",
                $"built={built}/{archTile} def={(range == null ? "null" : range.DefId)}");

            board.Match.AddCp(20);
            board.GrantBuildingActions(archTile, 1);   // 只验产出，不验行动经济
            CardInstance inf5 = board.Match.NewInstance("attack_infantry", 1, false, false);
            board.Match.AddToHand(inf5);
            var producedR = new List<PlannedSquad>();
            int menR = board.PlayActivate(inf5.Token, archTile, producedR);
            int crossbow = 0;
            foreach (PlannedSquad sq in producedR)
                if (sq.UnitId == "alliance_crossbowman") crossbow += sq.Units;
            report.Expect(menR == 2 && producedR.Count == 1 && crossbow == 2,
                "统一策略：靶场打 1 张训练牌 = 2 名弩手（建筑决定基础生产内容）",
                $"men={menR} squads={producedR.Count} crossbow={crossbow}");

            // ---- ⑤ 泛化能力：只加数据（不改引擎）就能获得「附加护甲 + 外部追加」 ----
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
            // CAMP_REFORGE_05A：外部追加只认 external_add（固定兵种 + 固定人数），不再往主体上加人数。
            forge.Effects.Add(new StrategyEffect
            {
                Op = StrategyOps.ExternalAdd,
                UnitId = "alliance_footman",
                Count = 1,
            });
            cfg.TileStrategyTable[forge.Id] = forge;
            cfg.Buildings["barracks"].Strategies.Add(forge.Id);

            var board2 = BoardSession.Create(cfg, units, shellDict, layoutDict, 9102, new List<string>());
            board2.BeginPlanning();
            BoardBuilding barracks2 = board2.BuildingAtColRow(1, 0);
            board2.Match.AddCp(20);
            // CAMP_REFORGE_05B：给养按同排紧邻 —— 在 A1 建一座农场，才能让 A2 兵营吃到 2 名给养。
            CardInstance farm2 = board2.Match.NewInstance("build_farm", 1, false, false);
            board2.Match.AddToHand(farm2);
            board2.PlaceBuild(farm2.Token, board2.Arena.TileAt(0, 0));
            CardInstance inf4 = board2.Match.NewInstance("attack_infantry", 1, false, false);
            board2.Match.AddToHand(inf4);
            var produced4 = new List<PlannedSquad>();
            int men4 = board2.PlayActivate(inf4.Token, barracks2.Tile, produced4);
            PlannedSquad baseSquad = null;
            int external = 0;
            foreach (PlannedSquad sq in produced4)
            {
                if (sq.UnitId != "alliance_footman") continue;
                if (ProductionOrigins.IsBody(sq.Origin) && sq.Units == 4) baseSquad = sq;
                if (sq.IsExternal) external += sq.Units;
            }
            int dex = 0;
            if (baseSquad != null)
            {
                foreach (ActiveStatus st in baseSquad.Statuses)
                    if (st.StatusId == "dexterity") dex += st.Stacks;
            }
            // 主体 4 + 同排农场给养 2 + forge_test 外部追加 1 = 7。
            report.Expect(men4 == 7 && baseSquad != null && dex == 2 && external == 3,
                "统一策略：新增 grant_unit_buff / external_add 只改数据就生效（7 人 = 主体 4 + 农场 2 + 夹具 1 / 敏捷 2）",
                $"men={men4} base={(baseSquad == null ? 0 : baseSquad.Units)} ext={external} dex={dex}");

            // 反向验错：把策略从建筑上摘掉，加成必须立刻消失（证明不是硬编码在兵营里）。
            cfg.Buildings["barracks"].Strategies.Remove(forge.Id);
            var board3 = BoardSession.Create(cfg, units, shellDict, layoutDict, 9103, new List<string>());
            board3.BeginPlanning();
            BoardBuilding barracks3 = board3.BuildingAtColRow(1, 0);
            board3.Match.AddCp(20);
            CardInstance farm3 = board3.Match.NewInstance("build_farm", 1, false, false);
            board3.Match.AddToHand(farm3);
            board3.PlaceBuild(farm3.Token, board3.Arena.TileAt(0, 0));
            CardInstance inf6 = board3.Match.NewInstance("attack_infantry", 1, false, false);
            board3.Match.AddToHand(inf6);
            var produced5 = new List<PlannedSquad>();
            int men5 = board3.PlayActivate(inf6.Token, barracks3.Tile, produced5);
            report.Expect(men5 == 6, "反向验错：摘掉 forge_test 后加成立刻消失（回到 6 人 = 主体 4 + 同排给养 2）", $"men={men5}");

            return report;
        }

        /// <summary>CAMP_REFORGE_05A：这条策略在该星级外部追加几名（external_add 的固定人数）。</summary>
        private static int FirstExternal(TileStrategyDef def, int star)
        {
            if (def == null) return 0;
            IReadOnlyList<StrategyEffect> effects = def.EffectsOf(star);
            foreach (StrategyEffect e in effects)
                if (e.Op == StrategyOps.ExternalAdd) return e.Count;
            return 0;
        }

        /// <summary>CAMP_REFORGE_05B：这条策略在该星级授予的临时能力档位（grant_capability 的三档产量）。</summary>
        private static int FirstGrant(TileStrategyDef def, int star)
        {
            if (def == null) return -1;
            IReadOnlyList<StrategyEffect> effects = def.EffectsOf(star);
            foreach (StrategyEffect e in effects)
                if (e.Op == StrategyOps.GrantCapability) return e.Count;
            return -1;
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
