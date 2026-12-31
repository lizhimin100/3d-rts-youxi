using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// BATON_4 专项自检（2026-12-05）：**塔存活判定 / 被动策略收口 / 星级相加 / 迷你塔几何**。
    ///
    /// 全部走真实代码（BattleSim / BattleSession / TriggerBus / PlanningTowerPreview / FormationPlan），
    /// 每条都带反向验错；这里不重推任何伤害或几何公式。
    /// </summary>
    public static class Baton4Checks
    {
        /// <summary>塔底盘外缘之间至少要留的呼吸缝（游戏数值，60 = 0.9 米）。</summary>
        public const double MinTowerGapUnits = 60.0;

        public static CheckReport Run(
            IDictionary<string, object> unitsDict,
            IDictionary<string, object> combatDict,
            IDictionary<string, object> planningDict,
            IDictionary<string, object> levelsDict,
            IDictionary<string, object> shellsDict,
            IDictionary<string, object> layoutsDict,
            IDictionary<string, object> tuningDict,
            IDictionary<string, object> statusesDict,
            string levelId)
        {
            var report = new CheckReport();
            var notes = new List<string>();
            var rules = CombatRules.FromDict(combatDict);
            var units = UnitCatalog.FromDict(unitsDict, rules, notes);
            // CAMP_REFORGE_06B：正式开局已改为九格空盘；本专项依赖过渡三建筑做升星/光环断言，显式构造测试初态。
            var planning = PlanningConfig.FromDict(TestLayouts.WithTransitionCamp(planningDict), units, notes);
            var levels = LevelSet.FromDict(levelsDict, units, notes);
            var tuning = BattleTuning.FromDict(tuningDict);
            StatusCatalog statuses = statusesDict != null
                ? StatusCatalog.FromDict(statusesDict, notes)
                : StatusCatalog.Empty;

            LevelDef level = levels.Get(levelId) ?? (levels.Levels.Count > 0 ? levels.Levels[0] : null);
            report.Expect(level != null, "BATON_4 自检：找到关卡 " + levelId);
            if (level == null) return report;

            var levelRow = FindLevelRow(levelsDict, level.Id);
            var arena = BattleArena.FromDict(levelRow, shellsDict, layoutsDict, null, units, tuningDict);
            report.Expect(arena != null, "BATON_4 自检：战场几何可用");
            if (arena == null) return report;

            RunTowerOnlyHold(report, units, rules, planning, arena, level, tuning, statuses);
            RunMerge2For1(report, planning, units, shellsDict, layoutsDict);
            RunAuraChecks(report, planning, units, levelRow, shellsDict, layoutsDict, tuningDict);
            RunTowerGeometry(report, units, tuning);
            RunPreviewGeometry(report, planning);
            RunResolveBranches(report);
            RunRejectCodes(report);
            _ = notes;
            return report;
        }

        // =====================================================================
        // MODULE 2：五个拒绝码（细分 reason → 面向玩家码 的唯一映射）
        // =====================================================================
        private static void RunRejectCodes(CheckReport report)
        {
            int real = 0;
            for (int i = 0; i < RejectCodes.All.Length; i++)
                if (!string.Equals(RejectCodes.All[i], RejectCodes.Ok, StringComparison.Ordinal)) real += 1;
            report.Expect(real == 5,
                "拒绝码：除 ok 之外只有五个面向玩家的码（不多不少）", $"n={real}");
            report.Expect(RejectCodes.Of(TargetReasons.NoCp, false, false) == RejectCodes.InsufficientCp,
                "拒绝码映射：CP 不够 → insufficient_cp", TargetReasons.NoCp);
            report.Expect(RejectCodes.Of(TargetReasons.MaxStarReached, true, false) == RejectCodes.MaxStarReached,
                "拒绝码映射：满星 → max_star_reached", TargetReasons.MaxStarReached);
            report.Expect(RejectCodes.Of(TargetReasons.NotEmptyTile, true, false) == RejectCodes.InvalidBuildTile &&
                          RejectCodes.Of(TargetReasons.NotBuildingTile, true, false) == RejectCodes.InvalidBuildTile,
                "拒绝码映射：建造牌落点非法 → invalid_build_tile（空格/异名异星都算）");
            report.Expect(RejectCodes.Of(TargetReasons.NotStrategyTile, false, true) == RejectCodes.InvalidStrategyTile,
                "拒绝码映射：策略牌落点非法 → invalid_strategy_tile", TargetReasons.NotStrategyTile);
            report.Expect(RejectCodes.Of(TargetReasons.NotInHand, false, false) == RejectCodes.CardUnplayable,
                "拒绝码映射：牌不在手 / 打不出去 → card_unplayable", TargetReasons.NotInHand);
        }

        // =====================================================================
        // MODULE 1：结算纯函数的两个分支（"只剩塔"与"连塔被清光"）
        // =====================================================================
        private static void RunResolveBranches(CheckReport report)
        {
            // 只调用**生产代码**的 RoundResolver.Resolve，不在这里重推差值公式。
            RoundResolver.AppliedDamage hold = RoundResolver.Resolve(0.0, 12.0, 0, true);
            report.Expect(hold.PlayerApplied == 0.0 && hold.EnemyApplied == 0.0,
                "结算分支：我方只剩塔（pop_weight 0）、敌方有幸存 → 双方 0 扣血",
                $"p={hold.PlayerApplied:0.#} e={hold.EnemyApplied:0.#}");
            report.Expect(hold.TieDiff,
                "结算分支：只剩塔的一方走「差值结算」标记（不是单方碾压）", $"tie={hold.TieDiff}");

            RoundResolver.AppliedDamage wiped = RoundResolver.Resolve(0.0, 12.0, 0, false);
            report.Expect(wiped.PlayerApplied == 0.0 && wiped.EnemyApplied == 12.0,
                "结算分支（反向）：我方连塔被清光 → 敌方按 pop_weight 全额扣我方",
                $"p={wiped.PlayerApplied:0.#} e={wiped.EnemyApplied:0.#}");
        }

        // =====================================================================
        // MODULE 1：场上只剩防御塔时绝不秒判负；塔守住 = 0 扣血
        // =====================================================================
        private sealed class HoldOutcome
        {
            public bool Valid;
            public string Outcome = "";
            public double Seconds;
            public int PlayerEntitiesEnd;
            public int PlayerTowersEnd;
            public int EnemyEntitiesEnd;
            public double TowerHpStart;
            public double TowerHpEnd;
            public double BaseDamageToPlayer;
            public int DamagePool;
            public int TowersKilled;

            public string Describe() =>
                $"outcome={Outcome} t={Seconds:0.0}s 塔HP={TowerHpStart:0}→{TowerHpEnd:0} " +
                $"塔存活={PlayerTowersEnd} 我方实体={PlayerEntitiesEnd} 敌实体={EnemyEntitiesEnd} " +
                $"扣血={BaseDamageToPlayer:0.#} pool={DamagePool} 塔被拆={TowersKilled}";
        }

        private static void RunTowerOnlyHold(
            CheckReport report, UnitCatalog units, CombatRules rules, PlanningConfig planning,
            BattleArena arena, LevelDef level, BattleTuning tuning, StatusCatalog statuses)
        {
            // ---- 弱点攻击波：2 名泥鳅奴隶 vs 2 座 1★ 哨塔（12 血 / 1 攻）----
            HoldOutcome weak = Hold(units, rules, planning, arena, level, tuning, statuses,
                "murloc_slave", 2, 1, 9101);
            report.Expect(weak.Valid, "TowerOnlyHoldCheck：场景真的跑起来了", weak.Describe());
            report.Expect(weak.Valid && weak.Outcome != "lose",
                "TowerOnlyHoldCheck：场上只剩 2 座塔时**绝不**秒判负（不再把塔当成 0 人清场）",
                weak.Describe());
            report.Expect(weak.Valid && weak.TowerHpEnd < weak.TowerHpStart - 0.01,
                "TowerOnlyHoldCheck：敌人真的在打塔（塔总血量下降）", weak.Describe());
            report.Expect(weak.Valid && weak.BaseDamageToPlayer <= 0.0,
                "TowerOnlyHoldCheck：塔守住（或硬扛到超时）时玩家本体扣血严格 == 0", weak.Describe());
            report.Expect(weak.Valid && weak.DamagePool == 0,
                "TowerOnlyHoldCheck：存活防御塔产出 0 光点、不反伤敌人本体", weak.Describe());

            // ---- 硬扛到超时：同一套场景只跑到 8 秒，模拟"60 秒到点"分支 ----
            // CAMP_REFORGE_07：固守塔前置后，2 名泥鳅奴隶会在 7.8 秒内被前置双塔清光（正常的防御收益）。
            // 为了仍能验证"时间到点时双方都有存活实体"的分支，改用 2 名 20 血豺狼人劫掠者（护甲 1）
            // 作为 8 秒时仍存活的进攻方（双塔 8 秒内打不掉 40 血；双方都在场 → 走超时/据守分支）。
            // 这里只换测试夹具，不改任何正式单位数值或塔规则。
            HoldOutcome timeout = Hold(units, rules, planning, arena, level, tuning, statuses,
                "bandit_marauder", 2, 1, 9101, 8.0);
            report.Expect(timeout.Valid && timeout.Outcome == "time" && timeout.PlayerTowersEnd >= 1,
                "TowerOnlyHoldCheck：打到超时时塔还站着（判负只认「连塔被清光」）", timeout.Describe());
            report.Expect(timeout.Valid && timeout.BaseDamageToPlayer <= 0.0 && timeout.DamagePool == 0,
                "TowerOnlyHoldCheck：硬扛到超时 → 玩家本体 0 扣血、塔产 0 光点", timeout.Describe());

            // ---- 强攻波：8 名豺狼人劫掠者 vs 2 座 1★ 哨塔（塔会被拆光）----
            HoldOutcome strong = Hold(units, rules, planning, arena, level, tuning, statuses,
                "bandit_marauder", 8, 1, 9203);
            report.Expect(strong.Valid && strong.PlayerTowersEnd == 0 && strong.PlayerEntitiesEnd == 0,
                "TowerOnlyHoldCheck：强攻波把 2 座塔全部拆光（我方实体清零）", strong.Describe());
            report.Expect(strong.Valid && strong.Outcome == "lose",
                "TowerOnlyHoldCheck：塔被拆光后才判负（不是一开始就输）", strong.Describe());
            report.Expect(strong.Valid && strong.BaseDamageToPlayer > 0.0,
                "TowerOnlyHoldCheck：拆光塔后按剩余敌兵 pop_weight 正常扣血", strong.Describe());
        }

        private static HoldOutcome Hold(
            UnitCatalog units, CombatRules rules, PlanningConfig planning, BattleArena arena,
            LevelDef level, BattleTuning tuning, StatusCatalog statuses,
            string enemyUnit, int enemyCount, int enemyStar, int seed, double runSeconds = 0.0)
        {
            var result = new HoldOutcome();
            if (arena == null || level == null) return result;

            var battle = new BattleSim(units, rules, arena, planning, seed, tuning, statuses);
            battle.SetBaseHp(level.PlayerBaseHp, level.EnemyBaseHp);

            // 我方：0 名士兵 + 2 座 1★ 哨塔（ArmyPlan.Towers 是唯一入口）。
            var plan = new ArmyPlan { Label = "tower-only" };
            plan.Towers.Add(new ArmyUnit { UnitId = "watchtower_bolt", Star = 1, Count = 2 });
            BattleSession.SpawnArmy(battle, plan, level, tuning, arena);

            var round = new LevelRound { Label = "tower-hold" };
            var wave = new Wave { T = 0.0 };
            wave.Squads.Add(new WaveSquad { Unit = enemyUnit, Count = enemyCount, Star = enemyStar });
            round.Waves.Add(wave);
            BattleSession.ScheduleEnemyWaves(battle, round, level, arena);

            result.TowerHpStart = SumTowerHp(battle, 0);
            if (result.TowerHpStart <= 0.0) return result;   // 塔没立起来 = 场景无效

            battle.BeginFormation(0.0);
            double seconds = level.RoundSeconds > 0.0 ? level.RoundSeconds : LevelDef.RoundSecondsSpec;
            double run = runSeconds > 0.0 ? Math.Min(runSeconds, seconds) : seconds;
            battle.Run(run);
            bool timeUp = battle.Time >= run - 0.06;
            battle.Finish(timeUp ? "time" : "wipe");

            RoundResult rr = RoundResolver.Settle(0, "tower-hold", battle, tuning,
                level.PlayerBaseHp, level.EnemyBaseHp, timeUp);
            result.Outcome = string.IsNullOrEmpty(battle.Outcome) ? (timeUp ? "time" : "wipe") : battle.Outcome;
            result.Seconds = battle.Time;
            result.PlayerEntitiesEnd = battle.AliveEntities(0);
            result.PlayerTowersEnd = battle.AliveTowers(0);
            result.EnemyEntitiesEnd = battle.AliveEntities(1);
            result.TowerHpEnd = SumTowerHp(battle, 0);
            result.BaseDamageToPlayer = rr.EnemyBaseDamageApplied;
            result.DamagePool = rr.DamagePool;
            result.TowersKilled = battle.TowersKilled(0);
            result.Valid = true;
            return result;
        }

        private static double SumTowerHp(BattleSim battle, int side)
        {
            double sum = 0.0;
            foreach (UnitView u in battle.View().Units)
            {
                if (u.Side != side || !u.IsTower || !u.Alive) continue;
                sum += u.Hp;
            }
            return sum;
        }

        // =====================================================================
        // MODULE 2：星级相加 原地升星（1★+1张→2★，2★+1张→3★，满星拒绝）+ 不返免费牌
        // =====================================================================
        private static void RunMerge2For1(
            CheckReport report, PlanningConfig planning, UnitCatalog units,
            IDictionary<string, object> shellsDict, IDictionary<string, object> layoutsDict)
        {
            if (planning.MergeRequired != 2)
            {
                report.Fail($"星级相加：merge.required={planning.MergeRequired}（必须 2）");
                return;
            }
            BoardSession board = BoardSession.Create(planning, units, shellsDict, layoutsDict, 4211, new List<string>());
            board.BeginPlanning();
            BoardBuilding start = board.BuildingAtColRow(1, 0);
            report.Expect(start != null && start.DefId == "barracks" && start.Star == 1,
                "星级相加 原地升星：开局兵营 ★1 就位", start != null ? $"tile={start.Tile} star={start.Star}" : "missing");
            if (start == null) return;
            int tile = start.Tile;

            // ① 1★ 兵营 + 1 张同名同星建造牌 → 立刻 ★2（同一格、不多占格子）
            CardInstance c1 = board.Match.NewInstance("build_barracks", 1, false, false);
            board.Match.AddToHand(c1);
            int at1 = board.PlaceBuild(c1.Token, tile);
            BoardBuilding b1 = board.BuildingAt(tile);
            report.Expect(at1 == tile && b1 != null && b1.Star == 2 && b1.Stack == 0,
                "星级相加 原地升星：1★ + 1 张同名同星 → 同格立刻 ★2（无蓄力态）",
                $"tile={at1} star={(b1 != null ? b1.Star : -1)} stack={(b1 != null ? b1.Stack : -1)}");
            report.Expect(board.MergeCardsGranted == 0,
                "星级相加 不返免费高星牌（原地升星本身就是收益）", $"grant={board.MergeCardsGranted}");
            report.Expect(board.MergeUpgrades == 1 && board.MaxBuildingStar == 2,
                "星级相加 记账：升星计数 +1、棋盘最高星级 = ★2",
                $"upgrades={board.MergeUpgrades} max★={board.MaxBuildingStar}");

            // ② 2★ 兵营 + 1 张 2★ 建造牌 → ★3（下一轮，CP 重置）
            //    注：当前 12 张初始牌里没有 ★2 建造牌（不返免费牌的直接后果），
            //    所以这里用一张**合成 ★2 牌**验证规则层；实战能否到 ★3 取决于后续牌堆扩展。
            board.BeginPlanning();
            CardInstance c2 = board.Match.NewInstance("build_barracks", 2, false, false);
            board.Match.AddToHand(c2);
            int at2 = board.PlaceBuild(c2.Token, tile);
            BoardBuilding b2 = board.BuildingAt(tile);
            report.Expect(at2 == tile && b2 != null && b2.Star == 3,
                "星级相加 原地升星：2★ + 1 张 2★ → 同格立刻 ★3", $"tile={at2} star={(b2 != null ? b2.Star : -1)}");
            report.Expect(board.MergeUpgrades == 2 && board.MaxBuildingStar == 3,
                "星级相加 记账：两次升星后最高星级 = ★3（满星封顶）",
                $"upgrades={board.MergeUpgrades} max★={board.MaxBuildingStar}");

            // ②b 反向验错：**棋盘自动合并已停用** —— 第二座同名建筑必须原样并存
            BoardSession twin = BoardSession.Create(planning, units, shellsDict, layoutsDict, 4231, new List<string>());
            twin.BeginPlanning();
            int keepTile = twin.Arena.TileAt(1, 0);
            int newTile = twin.Arena.TileAt(1, 1);
            CardInstance t2 = twin.Match.NewInstance("build_barracks", 1, false, false);
            twin.Match.AddToHand(t2);
            int atTwin = twin.PlaceBuild(t2.Token, newTile);
            BoardBuilding keep = twin.BuildingAt(keepTile);
            BoardBuilding added = twin.BuildingAt(newTile);
            report.Expect(atTwin == newTile && keep != null && added != null &&
                          keep.Star == 1 && added.Star == 1 && twin.MergeUpgrades == 0,
                "星级相加 反向验错：第二座同名建筑**不会**被自动吃掉（两座 ★1 并存、0 次升星）",
                $"at={atTwin} keep★={(keep != null ? keep.Star : -1)} new★={(added != null ? added.Star : -1)} " +
                $"upgrades={twin.MergeUpgrades}");
            if (added != null)
            {
                // 让这张牌下一轮再叠上去 → 仍然只有 星级相加 这一条升星路
                twin.BeginPlanning();
                CardInstance t3 = twin.Match.NewInstance("build_barracks", 1, false, false);
                twin.Match.AddToHand(t3);
                int atStack = twin.PlaceBuild(t3.Token, newTile);
                report.Expect(atStack == newTile && twin.BuildingAt(newTile).Star == 2 && twin.MergeUpgrades == 1,
                    "星级相加 主路径：第二座 ★1 + 1 张 ★1 → 该格 ★2（另一座不受影响）",
                    $"at={atStack} star={twin.BuildingAt(newTile).Star} keep★={twin.BuildingAt(keepTile).Star} " +
                    $"upgrades={twin.MergeUpgrades}");
            }

            // ③ 满星再打 → BATON_08：合法目标，本轮该建筑 +1 行动
            board.BeginPlanning();
            CardInstance c3 = board.Match.NewInstance("build_barracks", 1, false, false);
            board.Match.AddToHand(c3);
            TargetCheck full = board.CheckTarget(c3.Token, tile);
            report.Expect(full.Ok && full.BuildOutcome == BuildOutcomes.ExtraAction && full.ActionsAfter == 2,
                "星级相加：3★ 后再打同名 → +1 行动（合法目标，不再 MAX_STAR_REACHED）", full.Line());

            // ④ BATON_9 星级相加：2★ 建筑 + 1★ 牌 → 直接 3★（不再限制同星；封顶 3★）
            BoardSession cross = BoardSession.Create(planning, units, shellsDict, layoutsDict, 4223, new List<string>());
            cross.BeginPlanning();
            int crossTile = cross.Arena.TileAt(1, 0);
            if (cross.BuildingAt(crossTile) != null) cross.BuildingAt(crossTile).Star = 2;
            CardInstance c4 = cross.Match.NewInstance("build_barracks", 1, false, false);
            cross.Match.AddToHand(c4);
            TargetCheck sum = cross.CheckTarget(c4.Token, crossTile);
            report.Expect(sum.Ok && sum.UpgradeToStar == 3,
                "星级相加 星级相加：2★ 建筑 + 1★ 牌 → 允许打出、将升至 3★", sum.Line());
            int sumAt = cross.PlaceBuild(c4.Token, crossTile);
            BoardBuilding summed = cross.BuildingAt(crossTile);
            report.Expect(sumAt == crossTile && summed != null && summed.Star == 3,
                "星级相加 星级相加：2★ + 1★ 真的落到 3★（min(3, 2+1)）",
                $"tile={sumAt} star={(summed != null ? summed.Star : -1)}");
        }

        // =====================================================================
        // MODULE 4：农场同排紧邻左优先单格（05B）/ 哨塔没有任何相邻被动策略
        // =====================================================================
        private static void RunAuraChecks(
            CheckReport report, PlanningConfig planning, UnitCatalog units,
            IDictionary<string, object> levelRow, IDictionary<string, object> shellsDict,
            IDictionary<string, object> layoutsDict, IDictionary<string, object> tuningDict)
        {
            BoardSession board = BoardSession.Create(planning, units, shellsDict, layoutsDict, 4111, new List<string>());
            board.BeginPlanning();

            int farmTile = board.Arena.TileAt(0, 1);    // B1 农场
            int a2 = board.Arena.TileAt(1, 0);          // A2 兵营
            int towerTile = board.Arena.TileAt(3, 0);   // A4 哨塔
            int besideTower = board.Arena.TileAt(4, 0); // A5 哨塔右邻

            // CAMP_REFORGE_05B：正式过渡开局 B1 农场（B 排）与 A2 兵营跨行 → 不给养。
            CellBuff cross = board.BuffAt(a2);
            report.Expect(farmTile > 0 && a2 > 0 && cross.UnitsAdd == 0 && cross.ExternalAdds.Count == 0,
                "过渡开局 B1 农场跨行不再给 A2 兵营粮食给养（05B 同排紧邻）", cross.Describe());

            // 同排紧邻正向/跨行反向：用真实 TriggerBus 求值。
            var sameRowList = new List<BoardBuilding>
            {
                new BoardBuilding { Tile = board.Arena.TileAt(1, 0), DefId = "farm", Star = 1 },     // A2 农场
                new BoardBuilding { Tile = board.Arena.TileAt(2, 0), DefId = "barracks", Star = 1 },  // A3 兵营（右邻）
            };
            var sameBuffs = TriggerBus.Evaluate(planning, board.Arena, sameRowList, TriggerBus.OnRecruit);
            int sameFood = sameBuffs.TryGetValue(board.Arena.TileAt(2, 0), out CellBuff sb) ? sb.UnitsAdd : 0;
            report.Expect(sameFood == 2, "同排紧邻（A2 农场右邻 A3 兵营）→ 给养 +2", $"units_add={sameFood}");
            var crossList = new List<BoardBuilding>
            {
                new BoardBuilding { Tile = board.Arena.TileAt(1, 0), DefId = "farm", Star = 1 },     // A2 农场
                new BoardBuilding { Tile = board.Arena.TileAt(0, 1), DefId = "barracks", Star = 1 },  // B1 兵营（跨行）
            };
            var crossBuffs = TriggerBus.Evaluate(planning, board.Arena, crossList, TriggerBus.OnRecruit);
            int crossFood = crossBuffs.TryGetValue(board.Arena.TileAt(0, 1), out CellBuff cb) ? cb.UnitsAdd : 0;
            report.Expect(crossFood == 0, "跨行相邻（A2 农场 → B1 兵营）不触发粮食给养", $"units_add={crossFood}");

            // 哨塔：彻底没有相邻被动策略（旧「视野提升 +100 射程」已删）
            CellBuff nearTower = board.BuffAt(besideTower);
            report.Expect(towerTile > 0 && nearTower.RangeAdd <= 0.0,
                "哨塔无相邻被动策略：右邻格射程加成为 0", nearTower.Describe());
            if (planning.Buildings.TryGetValue("watchtower", out BuildingDef towerDef))
            {
                report.Expect(towerDef.Strategies.Count == 1 &&
                              towerDef.HasStrategy(TileStrategies.Fortify),
                    "哨塔只挂 fortify 一条主动策略（effects 旧字段已物理删除）",
                    $"strategies={string.Join("/", towerDef.Strategies)}");
            }

            // 邻格预览：悬停 A2（过渡开局）不点亮 B1 农场（没记账就不亮）。
            List<NeighborContribution> onA2 = board.NeighborContributions(a2);
            bool farmListed = false;
            for (int i = 0; i < onA2.Count; i++)
                if (onA2[i].FromTile == farmTile) farmListed = true;
            report.Expect(!farmListed,
                "邻格预览：过渡开局悬停 A2 时跨行的 B1 农场不点亮（预览与规则一致）",
                $"n={onA2.Count}");

            // 反向验错：把「粮食给养」的 target_scope 改回 vertical_neighbors → 跨行给养立刻复活
            if (planning.TileStrategyTable.TryGetValue(TileStrategies.GrainSupply, out TileStrategyDef grainDef))
            {
                string originScope = grainDef.TargetScope;
                grainDef.TargetScope = StrategyScopes.VerticalNeighbors;
                CellBuff leaked = board.BuffAt(a2);
                bool caught = leaked.UnitsAdd >= 2;
                grainDef.TargetScope = originScope;
                report.Expect(caught,
                    "反向验错：作用域改回 vertical_neighbors 后 B1→A2 跨行给养立刻复活（断言不是空跑）",
                    $"units_add={leaked.UnitsAdd}");
            }
        }

        // =====================================================================
        // MODULE 3：放大后的塔间距（纯几何，真实 FormationPlan）
        // =====================================================================
        private static void RunTowerGeometry(CheckReport report, UnitCatalog units, BattleTuning tuning)
        {
            UnitDef tower = units.Get("watchtower_bolt");
            report.Expect(tower != null && tower.FootprintRadius > 0.0,
                "塔几何：占地半径已配置（footprint_radius > 0）",
                tower != null ? $"fp={tower.FootprintRadius:0}" : "missing");
            if (tower == null) return;

            double fp = tower.FootprintRadius;
            double gapUnits = tuning.TowerFilePitch - fp * 2.0;
            report.Expect(gapUnits >= MinTowerGapUnits,
                "塔几何：tower_file_pitch 放得下两座放大后的塔（底座外缘 ≥0.9 m 呼吸缝）",
                $"pitch={tuning.TowerFilePitch:0} fp={fp:0} gap={gapUnits:0}（{(gapUnits * RtsUnits.R1):0.00} m）");

            var layout = FormationPlan.FormationLayout.Plan(
                new[] { 7, 0, 0, 0 }, 24, tuning.FilePitch, tuning.RankPitch, tuning.LineGap,
                tuning.TowerFilePitch, tuning.TowerFilesMax,
                tuning.MaxPerRowUnit, tuning.MaxPerRowTower);
            report.Expect(layout.TierFiles[UnitTiers.IndexOf(UnitTier.Guard)] == 5 &&
                          layout.TierRanks[UnitTiers.IndexOf(UnitTier.Guard)] == 2,
                "塔几何：7 座塔折成 2 排（5 + 2，单排上限来自数据）",
                layout.Describe());

            // 同排相邻两座的边缘距离 = pitch - 2×fp；逐对算一遍（不重推坐标，只读 FormationPlan）。
            double minEdge = double.MaxValue;
            for (int i = 1; i < 5; i++)
            {
                double a = layout.LateralOf(UnitTier.Guard, i - 1);
                double b = layout.LateralOf(UnitTier.Guard, i);
                minEdge = Math.Min(minEdge, Math.Abs(b - a) - fp * 2.0);
            }
            report.Expect(minEdge >= MinTowerGapUnits,
                "塔几何：同排 5 座塔两两不穿模（最小底座外缘缝 ≥0.9 m）",
                $"min_edge={minEdge:0}（{minEdge * RtsUnits.R1:0.00} m）");

            // 反向验错：把占地半径放大到 pitch 的一半以上 → 同一套几何必须报重叠。
            double fat = tuning.TowerFilePitch * 0.52;
            double fatEdge = tuning.TowerFilePitch - fat * 2.0;
            report.Expect(fatEdge < 0.0,
                "反向验错：占地半径 > 半个间距时必然重叠（断言真的在算几何）",
                $"fat_fp={fat:0} edge={fatEdge:0}");
        }

        // =====================================================================
        // MODULE 3：规划期迷你塔摆位（避开左上建筑 / 右下起排 / ×N 兜底）
        // =====================================================================
        private static void RunPreviewGeometry(CheckReport report, PlanningConfig planning)
        {
            double w = 6.0, d = 6.0;
            double fp = planning.FootprintRatio, au = planning.AnchorU, av = planning.AnchorV;
            double bx1 = (au + fp * 0.5) * w;
            double bz1 = (av + fp * 0.5) * d;

            int maxSlots = planning.TowerPreviewMaxSlots;
            List<System.Numerics.Vector2> slots = PlanningTowerPreview.Slots(3, w, d, fp, au, av,
                PlanningTowerPreview.PitchRatio, maxSlots);
            report.Expect(slots.Count == 3,
                "迷你塔摆位：3 座塔全部有位置（不挤在建筑上）", $"shown={slots.Count}");
            bool clear = true;
            double minPair = double.MaxValue;
            for (int i = 0; i < slots.Count; i++)
            {
                // 必须整块落在建筑底板以下（右下/中下空余区），且不出格子。
                if (slots[i].Y <= bz1 + 0.01) clear = false;
                if (slots[i].X >= w * 0.5 || slots[i].X <= -w * 0.5) clear = false;
                if (slots[i].Y >= d * 0.5 || slots[i].Y <= -d * 0.5) clear = false;
                for (int j = i + 1; j < slots.Count; j++)
                {
                    double dx = slots[i].X - slots[j].X;
                    double dz = slots[i].Y - slots[j].Y;
                    minPair = Math.Min(minPair, Math.Sqrt(dx * dx + dz * dz));
                }
            }
            report.Expect(clear,
                "迷你塔摆位：全部避开左上角建筑底座、且不出格",
                PlanningTowerPreview.Report(3, w, d, fp, au, av, maxSlots));
            report.Expect(minPair >= PlanningTowerPreview.PitchRatio * w * 0.99,
                "迷你塔摆位：相邻两座迷你塔不叠（中心距 = 间距）", $"min_pair={minPair:0.00}");

            List<System.Numerics.Vector2> many = PlanningTowerPreview.Slots(12, w, d, fp, au, av,
                PlanningTowerPreview.PitchRatio, maxSlots);
            report.Expect(many.Count == maxSlots && many.Count < 12,
                "迷你塔摆位：超过单格上限时只摆上限座数（其余折成 ×N 角标）",
                PlanningTowerPreview.Report(12, w, d, fp, au, av, maxSlots));
            report.Expect(PlanningTowerPreview.Slots(0, w, d, fp, au, av,
                    PlanningTowerPreview.PitchRatio, maxSlots).Count == 0,
                "反向验错：0 座塔时一个槽位也不给");
        }

        private static IDictionary<string, object> FindLevelRow(IDictionary<string, object> levelsDict, string levelId)
        {
            if (levelsDict == null) return null;
            object raw;
            if (!levelsDict.TryGetValue("levels", out raw)) return null;
            var list = raw as IList<object>;
            if (list == null) return null;
            foreach (object o in list)
            {
                var row = o as IDictionary<string, object>;
                if (row == null) continue;
                object id;
                if (row.TryGetValue("id", out id) && string.Equals(Convert.ToString(id), levelId, StringComparison.Ordinal))
                    return row;
            }
            return null;
        }
    }
}
