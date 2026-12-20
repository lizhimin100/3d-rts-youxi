using System;
using System.Collections.Generic;
using Vec2 = System.Numerics.Vector2;

namespace WarIsland.Model
{
    /// <summary>
    /// 单场战斗（BattleSession）—— 一轮一个实例，输入 ArmyPlan，输出 RoundResult。
    ///
    /// 与棋盘**不共享坐标/实体**：战场是 levels.json 的 battlefield 矩形，
    /// 双方从各自部署线直接对冲（March → Engage），不读格子、不建建筑。
    ///
    /// 唯一的战斗内核仍然是 <see cref="BattleSim"/>：
    ///   · 这里只做"把 ArmyPlan 摆到部署线 + 排敌方波次 + 45 秒狂暴 + 60 秒结算"；
    ///   · 伤害/克制/分离/朝向全部在内核里，不在这里重写。
    /// </summary>
    public static class BattleSession
    {
        public static RoundResult Run(
            UnitCatalog units,
            CombatRules rules,
            PlanningConfig planning,
            BattleArena arena,
            LevelDef level,
            LevelRound round,
            int roundIndex,
            ArmyPlan plan,
            double playerBaseHp,
            double enemyBaseHp,
            int seed,
            BattleTuning tuning,
            StatusCatalog statuses = null)
        {
            if (units == null) throw new ArgumentNullException(nameof(units));
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            if (planning == null) throw new ArgumentNullException(nameof(planning));
            if (arena == null) throw new ArgumentNullException(nameof(arena));
            if (level == null) throw new ArgumentNullException(nameof(level));
            tuning = tuning ?? new BattleTuning();
            plan = plan ?? new ArmyPlan();

            var battle = new BattleSim(units, rules, arena, planning, seed, tuning, statuses);
            battle.SetBaseHp(playerBaseHp, enemyBaseHp);
            battle.SetArmyModifiers(plan.Modifiers);
            SpawnArmy(battle, plan, level, tuning, arena);
            ScheduleEnemyWaves(battle, round, level, arena);
            // 无头推演：布阵倒计时整体跳过（100 局不必等 3 秒 × 100），但阵型照摆。
            battle.BeginFormation(0.0);

            double seconds = level.RoundSeconds > 0.0 ? level.RoundSeconds : LevelDef.RoundSecondsSpec;
            battle.Run(seconds);
            bool timeUp = battle.Time >= seconds - 0.06;
            battle.Finish(timeUp ? "time" : "wipe");
            return RoundResolver.Settle(roundIndex, round != null ? round.Label : "", battle,
                tuning, playerBaseHp, enemyBaseHp, timeUp);
        }

        /// <summary>
        /// 把 ArmyPlan 摆到玩家部署线（CAMP_REFORGE_07：**固守 → 近战 → 远程 → 攻城**）：
        ///   · 分类和层级一律走 <see cref="FormationPlan.TierOf"/>，这里不按列表/IsTower 另排；
        ///   · 同一层内按**激活顺序从上到下**，超宽向自家后方折排；
        ///   · 敌我共用同一份布局，只由 dirX 镜像。只写位置与指令，不改任何战斗数值。
        /// </summary>
        public static void SpawnArmy(
            BattleSim battle,
            ArmyPlan plan,
            LevelDef level,
            BattleTuning tuning,
            BattleArena arena)
        {
            if (battle == null || plan == null || level == null || arena == null) return;
            tuning = tuning ?? new BattleTuning();
            Battlefield bf = level.Battlefield ?? new Battlefield();
            UnitCatalog units = battle.Units;

            int files = FormationPlan.FilesForWidth(bf.Width, bf.Edge, tuning.FilePitch, tuning.MaxFiles);
            double frontX = bf.DeployPlayer;
            double frontZ = 0.0;
            int dirX = -1; // 玩家排向自家后方（-X）延伸

            var tierCounts = new int[UnitTiers.Count];
            foreach (ArmyUnit u in plan.Units)
            {
                UnitDef def = units.Get(u.UnitId);
                if (def == null || !def.Enabled) continue;
                tierCounts[UnitTiers.IndexOf(FormationPlan.TierOf(def))] += Math.Max(u.Count, 1);
            }
            foreach (ArmyUnit t in plan.Towers)
            {
                UnitDef def = units.Get(t.UnitId);
                if (def == null || !def.Enabled) continue;
                tierCounts[UnitTiers.IndexOf(FormationPlan.TierOf(def))] += Math.Max(t.Count, 1);
            }
            FormationPlan.FormationLayout layout = FormationPlan.FormationLayout.Plan(
                tierCounts, files, tuning.FilePitch, tuning.RankPitch, tuning.LineGap,
                tuning.TowerFilePitch, tuning.TowerFilesMax,
                tuning.MaxPerRowUnit, tuning.MaxPerRowTower);

            var cursor = new int[UnitTiers.Count];
            Vec2 goal = arena.LaneToWorld(bf.DeployEnemy, 0.0);

            foreach (ArmyUnit u in plan.Units)
            {
                UnitDef def = units.Get(u.UnitId);
                if (def == null || !def.Enabled) continue;
                UnitTier tier = FormationPlan.TierOf(def);
                int tierIdx = UnitTiers.IndexOf(tier);
                int count = Math.Max(u.Count, 1);
                ModifierSet mods = plan.Modifiers.ForSource(u.SourceBuilding, u.SourceTile);
                for (int k = 0; k < count; k++)
                {
                    int slot = cursor[tierIdx]++;
                    Vec2 lane = layout.Slot(frontX, frontZ, dirX, tier, slot);
                    Vec2 world = arena.LaneToWorld(lane.X, lane.Y);
                    int id = battle.AddUnit(0, def.Id, u.Star, world.X, world.Y,
                        u.SourceBuilding, u.SourceTile, mods, u.RangeAdd, u.UnitsAdd);
                    if (id > 0)
                    {
                        ApplyUnitStatuses(battle, id, u.Statuses);
                        battle.OrderMarch(id, goal.X, goal.Y);
                    }
                }
            }

            // 防御塔 / 固守实体：由唯一分类入口落到最前层，静止、可被摧毁、不贡献基地伤害。
            // 层内同样按激活顺序从上到下；不再摆两翼（两翼会落在敌人行军带之外）。
            foreach (ArmyUnit t in plan.Towers)
            {
                UnitDef def = units.Get(t.UnitId);
                if (def == null || !def.Enabled || !def.Static) continue;
                UnitTier tier = FormationPlan.TierOf(def);
                int count = Math.Max(t.Count, 1);
                ModifierSet mods = plan.Modifiers.ForSource(t.SourceBuilding, t.SourceTile);
                for (int k = 0; k < count; k++)
                {
                    int slot = cursor[UnitTiers.IndexOf(tier)]++;
                    Vec2 lane = layout.Slot(frontX, frontZ, dirX, tier, slot);
                    Vec2 world = arena.LaneToWorld(lane.X, lane.Y);
                    int id = battle.AddUnit(0, def.Id, t.Star, world.X, world.Y,
                        t.SourceBuilding, t.SourceTile, mods);
                    if (id > 0)
                    {
                        ApplyUnitStatuses(battle, id, t.Statuses);
                        battle.OrderHold(id);
                    }
                }
            }
        }

        /// <summary>把一轮的敌方波次排到敌方部署线（直线对冲，不走脊线）。</summary>
        public static void ScheduleEnemyWaves(BattleSim battle, LevelRound round, LevelDef level, BattleArena arena)
        {
            if (battle == null || round == null || level == null || arena == null) return;
            Battlefield bf = level.Battlefield ?? new Battlefield();
            Vec2 enemyFront = arena.LaneToWorld(bf.DeployEnemy, 0.0);
            for (int wi = 0; wi < round.Waves.Count; wi++)
                battle.ScheduleWaveAtLine(round.Waves[wi], 1, enemyFront.X, enemyFront.Y, 1, 0.0);
        }

        /// <summary>
        /// **敌方防御塔实体化**（2026-11-28 第 6 棒）：`defend` 意图不再给敌人本体加隐形格挡数字，
        /// 而是在敌方阵线前方真的立起 N 座塔。
        ///
        /// 纪律：
        ///   · 塔只按 `is_tower=true` 的单位生成，位置在敌线朝战场中心一侧（真的挡在兵线前面）；
        ///   · 生成后立刻 `OrderHold`：塔永远不移动，只在自己的射程里还击；
        ///   · 塔是**每轮重置**的战场实体 —— 打掉不影响棋盘建筑，下一轮建筑还在就再立一遍；
        ///   · 结算层（<see cref="BattleSim.SurvivorBaseDamage"/>）无条件跳过塔，
        ///     所以"塔活着"永远不会变成对敌人本体的伤害。
        /// 返回真正立起来的座数。
        /// </summary>
        public static int SpawnEnemyTowers(
            BattleSim battle,
            EnemyWavePlan plan,
            LevelDef level,
            BattleTuning tuning,
            BattleArena arena)
        {
            if (battle == null || plan == null || plan.Towers.Count == 0 || level == null || arena == null) return 0;
            tuning = tuning ?? new BattleTuning();
            Battlefield bf = level.Battlefield ?? new Battlefield();
            UnitCatalog units = battle.Units;
            int files = FormationPlan.FilesForWidth(bf.Width, bf.Edge, tuning.FilePitch, tuning.MaxFiles);
            double flankZ = Math.Max(files * 0.5 - 1.0, 1.0) * tuning.FilePitch * 0.5;
            int made = 0;
            int k = 0;
            foreach (EnemyTowerSpawn t in plan.Towers)
            {
                UnitDef def = units.Get(t.Unit);
                if (def == null || !def.Enabled || !def.Static || !def.IsTower) continue;
                int count = Math.Max(t.Count, 1);
                for (int n = 0; n < count; n++)
                {
                    int sideSign = (k % 2 == 0) ? 1 : -1;
                    int rank = k / 2;
                    // 敌线在 +X，朝战场中心是 -X：塔站在自家阵线前面一点，形成一道物理屏障。
                    double x = bf.DeployEnemy - (rank + 1) * tuning.RankPitch;
                    double z = sideSign * (flankZ + rank * tuning.FilePitch);
                    Vec2 world = arena.LaneToWorld(x, z);
                    // 塔带上"谁召来的"（只用于 HUD/复盘；塔血量与本体血量完全独立）。
                    int id = battle.AddUnit(1, def.Id, Math.Clamp(t.Star, 1, 3), world.X, world.Y,
                        "", 0, null, 0.0, 0, t.OwnerId);
                    if (id > 0)
                    {
                        battle.OrderHold(id);
                        made += 1;
                    }
                    k += 1;
                }
            }
            return made;
        }

        /// <summary>
        /// 把建筑被动策略授予的单位状态（grant_unit_buff）挂到刚生成的实体上。
        /// 之后 <see cref="BattleSim.StampBodyStatuses"/> 再把本体状态叠加上去。
        /// </summary>
        private static void ApplyUnitStatuses(BattleSim battle, int unitId, IReadOnlyList<ActiveStatus> statuses)
        {
            if (battle == null || statuses == null) return;
            for (int i = 0; i < statuses.Count; i++)
            {
                if (statuses[i].Stacks == 0) continue;
                battle.ApplyStatus(unitId, statuses[i].StatusId, statuses[i].Stacks);
            }
        }
    }
}
