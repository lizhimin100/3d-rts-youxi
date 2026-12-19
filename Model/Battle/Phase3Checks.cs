using System;
using System.Collections.Generic;
using System.Linq;

namespace WarIsland.Model
{
    /// <summary>
    /// 战斗节奏的健康区间（2026-11-25 Phase 3 冻结口径，2026-11-27 沿用）。
    ///
    /// 为什么把它做成"可被反向验错的纯函数"：
    ///   · 区间本身是**规则**（狂暴只做肉盾局兜底，不能变成每轮必经）；
    ///   · 一个只在报告里打印数字的脚本没法证明自己没瞎；
    ///   · 所以这里既给 --check 用（喂明显越界的读数必须 FAIL），
    ///     也给 --simulate 用（100 局真读数做参考）。
    /// </summary>
    public static class BalanceBand
    {
        /// <summary>
        /// 狂暴率区间：**2026-12-11 BATON_E 起作废**（狂暴段整块下线，读数恒 0）。
        /// 保留常量只为旧报告字段兼容，<see cref="Violations"/> 不再判它。
        /// </summary>
        public const double BerserkRateMin = 0.0;
        public const double BerserkRateMax = 1.0;
        public const double WinRateMin = 0.45;
        public const double WinRateMax = 0.55;
        /// <summary>
        /// 平均轮数（2026-11-27 重标定 3~5 → 3~6）：
        /// 3 CP 经济下每轮兵力只有 6→12→18 的爬坡，单轮基地伤害降到 3~6 点，
        /// 20 点基地血自然要 5 轮上下才打完；上限放到 6 是为了兜住"拖到 12 轮僵持"的真问题，
        /// 而不是把健康读数判红。
        /// </summary>
        public const double AvgRoundsMin = 3.0;
        public const double AvgRoundsMax = 6.0;
        /// <summary>
        /// 单轮"自然分出胜负"的目标秒数区间（2026-11-27 重标定 25~40 → 18~34）。
        /// 3 CP 经济把双方规模压到 6~18 名单兵，接敌后 18~25 秒就能分出胜负；
        /// 下限 18 兜"一接敌就秒崩"，上限 34 兜"打到狂暴还没死完"。
        /// </summary>
        public const double RoundSecondsMin = 18.0;
        public const double RoundSecondsMax = 34.0;
        /// <summary>
        /// **敌人本体模式的单轮秒数区间（2026-11-28 第 5 棒）**：8~26 秒。
        ///
        /// 为什么和基地对基地不同：一轮的时长 ≈ 接敌 4.4s + 敌方总血量 / 我方 DPS。
        /// 旧口径靠"第 6 轮 35 人的波次"把单轮拉到 20 秒；改成 1~3 名敌人本体后，
        /// 敌方规模由意图池决定（为了 50% 胜率只能到 10~18 人），单轮自然落在 10~16 秒。
        /// 这个区间的语义没变 —— 下限兜"一接敌就秒崩"，上限兜"打到狂暴还没死完"。
        /// 想验证旧口径仍用 <see cref="RoundSecondsMin"/> / <see cref="RoundSecondsMax"/>。
        /// </summary>
        public const double EnemyRoundSecondsMin = 8.0;
        public const double EnemyRoundSecondsMax = 26.0;

        /// <summary>按模式取单轮秒数区间（base / enemies）。</summary>
        public static void RoundSecondsBand(string mode, out double min, out double max)
        {
            if (string.Equals(mode, "enemies", StringComparison.Ordinal))
            {
                min = EnemyRoundSecondsMin;
                max = EnemyRoundSecondsMax;
            }
            else
            {
                min = RoundSecondsMin;
                max = RoundSecondsMax;
            }
        }

        /// <summary>返回违例描述（空 = 全部在区间内）。</summary>
        /// <remarks>
        /// <paramref name="berserkRate"/> **不再参与判定**（BATON_E 2026-12-11：狂暴段下线，
        /// 60 秒到点改为僵持平局）。参数保留只为旧调用点与旧报告字段不用改签名。
        /// </remarks>
        public static List<string> Violations(double berserkRate, double winRate,
            double avgRounds, double avgRoundSeconds, string mode = "base")
        {
            _ = berserkRate;
            RoundSecondsBand(mode, out double secMin, out double secMax);
            var list = new List<string>();
            if (winRate < WinRateMin || winRate > WinRateMax)
                list.Add($"胜率 {winRate:0.###} 不在 {WinRateMin}..{WinRateMax}");
            if (avgRounds < AvgRoundsMin || avgRounds > AvgRoundsMax)
                list.Add($"平均轮数 {avgRounds:0.##} 不在 {AvgRoundsMin}..{AvgRoundsMax}");
            if (avgRoundSeconds < secMin || avgRoundSeconds > secMax)
                list.Add($"单轮秒数 {avgRoundSeconds:0.#} 不在 {secMin}..{secMax}");
            return list;
        }
    }

    /// <summary>
    /// Phase 3 契约自检（纯 Model）——覆盖 2026-11-27 冻结的三段状态机与表现层契约。
    ///
    /// 覆盖：
    ///   · 阶段枚举 / 倒计时**冻结**（位移 0、伤害 0） / 归零同一帧全军解冻；
    ///   · 确定性方阵（近战在前、远程在后、中轴对称、不重叠、超宽折行）；
    ///   · "第 0 帧一次性全部落场"（不再一波一波冲）；
    ///   · 格子安全阵列区（不出格、不压建筑）；
    ///   · 伤害跳字队列 / 建筑事件队列；
    ///   · 配平带反向验错。
    /// </summary>
    public static class Phase3Checks
    {
        /// <summary>
        /// 参数顺序与桥的 <c>Phase3SelfCheck</c> 一致：
        /// units / combat / planning / **shell** / **layout** / levels / tuning / levelId。
        /// </summary>
        public static CheckReport Run(
            IDictionary<string, object> unitsDict,
            IDictionary<string, object> combatDict,
            IDictionary<string, object> planningDict,
            IDictionary<string, object> shellDict,
            IDictionary<string, object> layoutDict,
            IDictionary<string, object> levelsDict,
            IDictionary<string, object> tuningDict,
            string levelId)
        {
            var report = new CheckReport();
            var notes = new List<string>();
            var rules = CombatRules.FromDict(combatDict);
            var units = UnitCatalog.FromDict(unitsDict, rules, notes);
            // CAMP_REFORGE_06B：正式开局已改为九格空盘；本契约自检需要一座开局兵营，显式构造测试初态。
            var planning = PlanningConfig.FromDict(TestLayouts.WithTransitionCamp(planningDict), units, notes);
            var levels = LevelSet.FromDict(levelsDict, units, notes);
            var tuning = BattleTuning.FromDict(tuningDict);

            LevelDef level = levels.Get(levelId) ?? (levels.Levels.Count > 0 ? levels.Levels[0] : null);
            report.Expect(level != null, "Phase3：找到关卡 " + levelId);
            if (level == null) return report;

            var levelRow = FindRow(levelsDict, "levels", level.Id);
            _ = levelRow;
            var shell = shellDict;
            var layout = layoutDict;
            report.Expect(shell != null && layout != null, "Phase3：关卡 assembly 能取到底壳与布局卡");
            if (shell == null || layout == null) return report;

            var arena = BattleArena.FromDict(levelRow, shell, layout, null, units, tuningDict);
            report.Expect(arena != null && arena.Route != null && arena.Route.Valid, "Phase3：战场脊线可用");

            // ---- 1. 阶段枚举 ----
            report.Expect(BattlePhases.IsValid(BattlePhases.FormationCountdown) &&
                          BattlePhases.IsValid(BattlePhases.CombatActive) &&
                          BattlePhases.IsValid(BattlePhases.CombatSettlement),
                "Phase3：三段状态机枚举齐全（布阵倒计时 / 死斗 / 结算）");
            report.Expect(!BattlePhases.IsValid("attack_round"), "Phase3：旧的攻防轮阶段名已不存在");

            // ---- 2. 倒计时冻结 ----
            var plan0 = BuildPlan(null, units, planning, arena);
            var battle = NewBattle(units, rules, planning, arena, level, tuning, 424242);
            BattleSession.SpawnArmy(battle, plan0, level, tuning, arena);
            BattleSession.ScheduleEnemyWaves(battle, level.Rounds[0], level, arena);
            var before = Snapshot(battle);
            battle.BeginFormation(3.0);
            report.Expect(battle.Phase == BattlePhases.FormationCountdown && battle.Frozen,
                "Phase3：BeginFormation 后进入 formation_countdown（全军冻结）",
                $"phase={battle.Phase}");
            report.Expect(Math.Abs(battle.CountdownLeft - 3.0) < 1e-6 && battle.CountdownStep == 3,
                "Phase3：倒计时从 3 秒开始（UI 读 countdown_step=3）",
                $"left={battle.CountdownLeft:0.00} step={battle.CountdownStep}");

            double movedDuringCountdown = 0.0;
            for (int i = 0; i < 40; i++) battle.Step(0.05);      // 2 秒
            movedDuringCountdown = TotalDisplacement(battle, before);
            report.Expect(movedDuringCountdown < 1e-6,
                "反向验错①：formation_countdown 期间**任何单位不得位移**",
                $"moved={movedDuringCountdown:0.0000}");
            report.Expect(Math.Abs(battle.Stats.PlayerDamage) < 1e-9 && Math.Abs(battle.Stats.EnemyDamage) < 1e-9,
                "反向验错②：formation_countdown 期间**不得产生伤害**",
                $"dmg={battle.Stats.PlayerDamage:0.#}/{battle.Stats.EnemyDamage:0.#}");
            report.Expect(battle.Phase == BattlePhases.FormationCountdown && battle.CountdownStep == 1,
                "Phase3：倒计时按模型时间推进（2 秒后 step=1）", $"step={battle.CountdownStep}");

            // ---- 3. 归零解冻 ----
            for (int i = 0; i < 30; i++) battle.Step(0.05);      // 再 1.5 秒 → 已开战
            report.Expect(battle.Phase == BattlePhases.CombatActive, "Phase3：倒计时归零 → combat_active",
                $"phase={battle.Phase} t={battle.Time:0.00}");
            double movedAfter = 0.0;
            for (int i = 0; i < 20; i++) battle.Step(0.05);
            movedAfter = TotalDisplacement(battle, before);
            report.Expect(movedAfter > 0.5, "Phase3：解冻后全军推进（同一帧下发，不是分批出发）",
                $"moved={movedAfter:0.0} 游戏数值");

            // ---- 4. 第 0 帧一次性落场 ----
            var battle2 = NewBattle(units, rules, planning, arena, level, tuning, 99);
            LevelRound round0 = level.Rounds[0];
            BattleSession.SpawnArmy(battle2, plan0, level, tuning, arena);
            BattleSession.ScheduleEnemyWaves(battle2, round0, level, arena);
            int expectedEnemy = 0;
            foreach (Wave w in round0.Waves)
                foreach (WaveSquad sq in w.Squads) expectedEnemy += Math.Max(sq.Count, 1);
            battle2.BeginFormation(3.0);
            int spawnedEnemy = CountSide(battle2, 1);
            report.Expect(spawnedEnemy == expectedEnemy,
                "Phase3：敌方**全部**参战单位在第 0 帧一次性落场（不再一波一波冲）",
                $"{spawnedEnemy}/{expectedEnemy} 名");

            // ---- 5. 确定性方阵 ----
            var plan = BuildPlan(board: null, units, planning, arena);
            var battle3 = NewBattle(units, rules, planning, arena, level, tuning, 7);
            BattleSession.SpawnArmy(battle3, plan, level, tuning, arena);
            BattleSession.ScheduleEnemyWaves(battle3, round0, level, arena);
            battle3.BeginFormation(3.0);
            var geom = FormationGeometry(battle3, arena);
            report.Expect(geom.MeleeFrontOfRanged, "Phase3：近战在前排、远程在后排（按是否有投射物分类）",
                $"meleeX={geom.MeleeX:0} rangedX={geom.RangedX:0}");
            report.Expect(geom.Symmetric, "Phase3：同排从中轴向两侧对称排开",
                $"zCentroid={geom.ZCentroid:0.0}");
            report.Expect(geom.MinDistance >= geom.NeedDistance * 0.9,
                "Phase3：阵位之间按 R1 留足间距，没有重叠",
                $"min={geom.MinDistance:0.00}m need={geom.NeedDistance:0.00}m " +
                $"melee={geom.MeleeX:0} ranged={geom.RangedX:0} files={geom.Files} meleeRanks={geom.MeleeRanks} " +
                $"worst={geom.Worst}");
            report.Expect(geom.Ranks >= 1 && geom.PlayerCount == plan.UnitCount,
                "Phase3：全员真实落位（绝不压缩数量）",
                $"场上 {geom.PlayerCount}/{plan.UnitCount} 名");

            // ---- 6. 格子安全阵列区 ----
            var board = BoardSession.Create(planning, units, shell, layout, 5, new List<string>());
            board.BeginPlanning();
            int barracksTile = board.BuildingAtColRow(0, 1) != null ? board.BuildingAtColRow(0, 1).Tile : 0;
            report.Expect(barracksTile > 0, "Phase3：开局兵营在 (0,1)");
            var battle4 = NewBattle(units, rules, planning, arena, level, tuning, 5);
            battle4.PlanningMode = true;
            string probe = "inside=0 overlap=1 n=0 pitch=0.00";
            for (int batch = 0; batch < 4; batch++)
            {
                battle4.AddUnitsAtTile(0, "alliance_footman", 1, barracksTile, "barracks", 4);
                probe = battle4.TileFormationReport(barracksTile);
            }
            var dbg = new List<string> { "[" + battle4.TileLocalSample(barracksTile, 6) + "]" };
            report.Expect(probe.Contains("inside=1") && probe.Contains("overlap=0"),
                "Phase3：同格叠 16 人仍全部落在安全阵列区内（不出格、不压建筑）",
                probe + " 样本=" + string.Join("", dbg));
            report.Expect(!probe.Contains("n=0"), "Phase3：格子探针真的读到人", probe);

            // ---- 7. 跳字 / 建筑事件 ----
            var battle5 = NewBattle(units, rules, planning, arena, level, tuning, 1234);
            BattleSession.SpawnArmy(battle5, plan, level, tuning, arena);
            BattleSession.ScheduleEnemyWaves(battle5, round0, level, arena);
            battle5.BeginFormation(0.0);
            int hits = 0;
            for (int i = 0; i < 400 && hits == 0; i++)
            {
                battle5.Step(0.05);
                hits += battle5.DrainHits().Count;
            }
            double px = 0, ex = 0; int pn = 0, en = 0;
            foreach (UnitView u in battle5.View().Units)
            {
                if (!u.Alive) continue;
                if (u.Side == 0) { px += u.X; pn += 1; } else { ex += u.X; en += 1; }
            }
            report.Expect(hits > 0, "Phase3：伤害跳字队列真的有事件（表现层唯一来源）",
                $"hits={hits} phase={battle5.Phase} t={battle5.Time:0.0} units={pn}/{en} " +
                $"avgx={(pn > 0 ? px / pn : 0):0.0}/{(en > 0 ? ex / en : 0):0.0} " +
                $"deploy={level.Battlefield.DeployPlayer:0}/{level.Battlefield.DeployEnemy:0} " +
                $"dmg={battle5.Stats.PlayerDamage:0.#}/{battle5.Stats.EnemyDamage:0.#} " +
                battle5.DebugUnits(3));

            int placedEvents = 0;
            BoardSession eventBoard = BoardSession.Create(planning, units, shell, layout, 3, new List<string>());
            eventBoard.BeginPlanning();
            CardInstance c = eventBoard.Match.NewInstance("build_farm", 1, false, false);
            eventBoard.Match.AddToHand(c);
            // BATON_3：建造牌必须给具体格子（不再按列自动顺位）。
            BuildTargets ct = eventBoard.GetValidBuildTargets(c);
            eventBoard.PlaceBuild(c.Token, ct.Empty.Count > 0 ? ct.Empty[0] : 0);
            foreach (BoardEvent e in eventBoard.DrainEvents())
            {
                if (e.Kind == "placed") placedEvents += 1;
            }
            report.Expect(placedEvents == 1, "Phase3：建筑事件队列产出 placed（表现层天降落子的唯一来源）",
                $"placed={placedEvents}");

            // ---- 8. 配平带反向验错 ----
            report.Expect(BalanceBand.Violations(0.22, 0.50, 4.0, 32.0).Count == 0,
                "Phase3：配平带在目标读数上通过（0 违例）");
            report.Expect(BalanceBand.Violations(0.9, 0.02, 12.0, 60.0).Count >= 3,
                "反向验错③：明显越界的读数必须被判违例（配平带不是摆设）");

            _ = notes;
            return report;
        }

        private static BattleSim NewBattle(UnitCatalog units, CombatRules rules, PlanningConfig planning,
            BattleArena arena, LevelDef level, BattleTuning tuning, int seed)
        {
            var battle = new BattleSim(units, rules, arena, planning, seed, tuning);
            battle.SetBaseHp(level.PlayerBaseHp, level.EnemyBaseHp);
            battle.CollectHits = true;
            return battle;
        }

        /// <summary>一份固定的"规划产物"：兵营产 6 步兵 + 6 弩兵（3 星 2 组），用来验阵型。</summary>
        private static ArmyPlan BuildPlan(BoardSession board, UnitCatalog units, PlanningConfig planning, BattleArena arena)
        {
            _ = board;
            _ = planning;
            _ = arena;
            var plan = new ArmyPlan { Label = "phase3" };
            plan.Units.Add(new ArmyUnit { UnitId = "alliance_footman", Star = 1, Count = 6, SourceBuilding = "barracks" });
            plan.Units.Add(new ArmyUnit { UnitId = "alliance_crossbowman", Star = 1, Count = 6, SourceBuilding = "barracks" });
            return plan;
        }

        private static int CountSide(BattleSim battle, int side)
        {
            int n = 0;
            foreach (UnitView u in battle.View().Units)
            {
                if (u.Side == side && u.Alive) n += 1;
            }
            return n;
        }

        private static Dictionary<int, (double x, double z)> Snapshot(BattleSim battle)
        {
            var map = new Dictionary<int, (double, double)>();
            foreach (UnitView u in battle.View().Units)
            {
                map[u.Id] = (u.X, u.Z);
            }
            return map;
        }

        private static double TotalDisplacement(BattleSim battle, Dictionary<int, (double x, double z)> before)
        {
            double sum = 0.0;
            foreach (UnitView u in battle.View().Units)
            {
                if (!before.TryGetValue(u.Id, out (double x, double z) p)) continue;
                double dx = u.X - p.x;
                double dz = u.Z - p.z;
                sum += Math.Sqrt(dx * dx + dz * dz);
            }
            return sum;
        }

        private sealed class Geo
        {
            public bool MeleeFrontOfRanged = true;
            public double MeleeX;
            public double RangedX;
            public bool Symmetric = true;
            public double ZCentroid;
            public double MinDistance = double.MaxValue;
            public double NeedDistance;
            public int Ranks;
            public int Files;
            public int MeleeRanks;
            public string Worst = "";
            public int PlayerCount;
        }

        /// <summary>阵型几何读数（全是量出来的世界米，不读配置）。</summary>
        private static Geo FormationGeometry(BattleSim battle, BattleArena arena)
        {
            var g = new Geo();
            UnitView[] all = battle.View().Units;
            var melee = new List<UnitView>();
            var ranged = new List<UnitView>();
            var mine = new List<UnitView>();
            foreach (UnitView u in all)
            {
                if (!u.Alive) continue;
                if (u.Side == 0) mine.Add(u);
                UnitDef def = battle.Units.Get(u.UnitId);
                if (def == null) continue;
                if (def.Projectile) ranged.Add(u);
                else melee.Add(u);
            }
            g.PlayerCount = mine.Count;
            g.MeleeX = melee.Count > 0 ? melee.Average(u => u.X) : 0.0;
            g.RangedX = ranged.Count > 0 ? ranged.Average(u => u.X) : 0.0;
            // 玩家在 -X 侧，向 +X 打；近战在前 = 近战的 X 更大。
            g.MeleeFrontOfRanged = melee.Count == 0 || ranged.Count == 0 || g.MeleeX > g.RangedX + 1e-6;

            double zSum = 0.0;
            foreach (UnitView u in mine) zSum += u.Z;
            g.ZCentroid = mine.Count > 0 ? zSum / mine.Count : 0.0;
            g.Symmetric = Math.Abs(g.ZCentroid) < 1.0;   // 1 米容差（中轴两侧对称）

            double need = 0.0;
            for (int i = 0; i < all.Length; i++)
            {
                if (!all[i].Alive) continue;
                UnitDef a = battle.Units.Get(all[i].UnitId);
                if (a == null) continue;
                double ra = UnitBody.BodyUnits(a);
                if (ra > need) need = ra;
            }
            // 全部换成**世界米**再比：View 给的 X/Z 是米，BodyUnits 给的却是游戏数值。
            g.NeedDistance = RtsUnits.ToMeters(need * 2.0);
            for (int i = 0; i < all.Length; i++)
            {
                if (!all[i].Alive) continue;
                for (int j = i + 1; j < all.Length; j++)
                {
                    if (!all[j].Alive) continue;
                    double dx = all[i].X - all[j].X;
                    double dz = all[i].Z - all[j].Z;
                    double d = Math.Sqrt(dx * dx + dz * dz);
                    if (d < g.MinDistance)
                    {
                        g.MinDistance = d;
                        g.Worst = $"{all[i].Side}:{all[i].UnitId}@{all[i].X:0.0},{all[i].Z:0.0} " +
                                  $"{all[j].Side}:{all[j].UnitId}@{all[j].X:0.0},{all[j].Z:0.0}";
                    }
                }
            }
            if (g.MinDistance > 1e6) g.MinDistance = 0.0;

            g.Files = FormationPlan.FilesForWidth(
                battle.Arena.Level.Battlefield.Width, battle.Arena.Level.Battlefield.Edge,
                battle.Arena.Level != null ? 96.0 : 96.0, 24);
            g.MeleeRanks = FormationPlan.Ranks(melee.Count, Math.Max(g.Files, 2));
            var zs = new HashSet<int>();
            foreach (UnitView u in mine) zs.Add((int)Math.Round(u.Z * RtsUnits.R1 * 10.0));
            g.Ranks = Math.Max(zs.Count, 1);
            _ = arena;
            return g;
        }

        private static IDictionary<string, object> FindRow(IDictionary<string, object> doc, string key, string id)
        {
            var list = JVal.List(doc, key);
            if (list == null) return null;
            foreach (object o in list)
            {
                var d = JVal.AsDict(o);
                if (d == null) continue;
                if (JVal.Str(d, "id", "") == id) return d;
            }
            return null;
        }
    }
}
