using System;
using System.Collections.Generic;
using System.Linq;
using Vec2 = System.Numerics.Vector2;

namespace WarIsland.Model
{
    /// <summary>
    /// CAMP_REFORGE_07 专项自检：固守分类 / 双方前置布阵 / 真实防御 / 战斗回归。
    /// 所有断言调用生产代码（UnitCategories / FormationPlan / BattleSession / BattleSim /
    /// RoundResolver / CampaignSession / BoardSession），期望仅作独立已知字面量，不重写公式。
    /// 隔离数据只存在于内存（合成 UnitDef / 配置字典副本），绝不写回 Content/data。
    /// </summary>
    public static class CampReforge07Checks
    {
        private const int A1 = 2, A2 = 3, A3 = 4, A4 = 5, A5 = 6, B1 = 7, B2 = 8, B3 = 9, B4 = 10;

        public static CheckReport Run(
            IDictionary<string, object> unitsDict,
            IDictionary<string, object> combatDict,
            IDictionary<string, object> planningDict,
            IDictionary<string, object> levelsDict,
            IDictionary<string, object> shellDict,
            IDictionary<string, object> layoutDict,
            IDictionary<string, object> encounterDict,
            IDictionary<string, object> statusDict,
            IDictionary<string, object> tuningDict,
            IDictionary<string, object> enemiesDict,
            IDictionary<string, object> runConfigDict,
            string levelId)
        {
            var report = new CheckReport();
            var notes = new List<string>();
            var rules = CombatRules.FromDict(combatDict);
            var statuses = StatusCatalog.FromDict(statusDict, notes);
            var units = UnitCatalog.FromDict(unitsDict, rules, notes);
            var cfg = PlanningConfig.FromDict(planningDict, units, notes);
            var levels = LevelSet.FromDict(levelsDict, units, notes);
            var level = levels.Get(levelId) ?? levels.Levels.FirstOrDefault();
            IDictionary<string, object> levelRow = FindLevelRow(levelsDict, levelId);
            if (level == null || levelRow == null)
            {
                report.Expect(false, "[G701] 找到正式关卡 " + levelId, "missing");
                return report;
            }
            var arena = BattleArena.FromDict(levelRow, shellDict, layoutDict, encounterDict, units, tuningDict);
            if (arena == null)
            {
                report.Expect(false, "[G701] 战场几何可构造", "arena=null");
                return report;
            }
            var ctx = new Ctx
            {
                Rules = rules, Statuses = statuses, Units = units, Cfg = cfg,
                Levels = levels, Level = level, LevelRow = levelRow,
                PlanningDict = planningDict, TuningDict = tuningDict,
                UnitsDict = unitsDict, EnemiesDict = enemiesDict,
                ShellDict = shellDict, LayoutDict = layoutDict, EncounterDict = encounterDict,
                Arena = arena, Tuning = BattleTuning.FromDict(tuningDict),
            };

            Safe(report, "G701", () => G701_FormalCensus(report, ctx));
            Safe(report, "G702", () => G702_GuardTowerInvariant(report, ctx));
            Safe(report, "G703", () => G703_IsolatedSemantics(report));
            Safe(report, "G704", () => G704_PlayerFrontOrder(report, ctx));
            Safe(report, "G705", () => G705_EnemyMirror(report, ctx));
            Safe(report, "G706", () => G706_ActivationOrder(report, ctx));
            Safe(report, "G707", () => G707_SevenTowersWrap(report, ctx));
            Safe(report, "G708", () => G708_FourteenUnitsWrap(report, ctx));
            Safe(report, "G709", () => G709_NoGuardKeepsOffenseDepth(report, ctx));
            Safe(report, "G710", () => G710_PureTowerSpawn(report, ctx));
            Safe(report, "G711", () => G711_RecruitFortifyToBattle(report, ctx));
            Safe(report, "G712", () => G712_LumberTempFortifyBattle(report, ctx));
            Safe(report, "G713", () => G713_HoldFastBaseAndPlus(report, ctx));
            Safe(report, "G714", () => G714_EnemyDefendIntentTowerFront(report, ctx));
            Safe(report, "G715", () => G715_TowerContactDamageDeath(report, ctx));
            Safe(report, "G716", () => G716_TowerRangeHonesty(report, ctx));
            Safe(report, "G717", () => G717_TowerDeathReleasesTarget(report, ctx));
            Safe(report, "G718", () => G718_FrontTowersDoNotBlockOwnMelee(report, ctx));
            Safe(report, "G719", () => G719_OnlyPlayerTowersContinue(report, ctx));
            Safe(report, "G720", () => G720_OnlyEnemyTowersContinue(report, ctx));
            Safe(report, "G721", () => G721_BothOnlyTowersTimeDraw(report, ctx));
            Safe(report, "G722", () => G722_ZeroPopGuardNoPool(report, ctx));
            Safe(report, "G723", () => G723_KnightProjectileRegression(report, ctx));
            Safe(report, "G724", () => G724_Determinism(report, ctx));
            Safe(report, "G725", () => G725_EntryConsistency(report, ctx));
            Safe(report, "G729", () => SkipBattleParityCheck(report, ctx));
            Safe(report, "07B", () => CrowdSteeringHighDensityCheck(report, ctx));
            Safe(report, "G726", () => G726_06BRegression(report, ctx));
            return report;
        }

        // =================================================================
        // G701~G703：正式固守分类 + 隔离语义
        // =================================================================
        private static void G701_FormalCensus(CheckReport report, Ctx ctx)
        {
            var bad = new List<string>();
            foreach (UnitDef u in ctx.Units.All)
            {
                bool wantGuard = u.BasePopulation <= 1e-9;
                bool gotGuard = UnitCategories.IsGuard(u);
                UnitTier wantTier = wantGuard ? UnitTier.Guard
                    : (u.Tier == UnitTier.Guard ? UnitTier.Melee : u.Tier);
                if (gotGuard != wantGuard) bad.Add($"{u.Id}:{UnitCategories.Describe(u)}≠pop{u.PopWeightOf(1)}");
                if (FormationPlan.TierOf(u) != wantTier) bad.Add($"{u.Id}:tier={UnitTiers.NameOf(FormationPlan.TierOf(u))} want {UnitTiers.NameOf(wantTier)}");
            }
            var guards = ctx.Units.All.Where(UnitCategories.IsGuard).Select(u => u.Id).OrderBy(x => x, StringComparer.Ordinal).ToList();
            // BATON_06PD：新增第一章单位（含 0 人口 mini_slime）→ 固守 = 4 塔 + mini_slime（基础人口 0）。
            bool towerSet = guards.Count == 5 && guards.Contains("watchtower_bolt") && guards.Contains("arrow_tower_bolt")
                && guards.Contains("enemy_defense_tower") && guards.Contains("black_iron_tower")
                && guards.Contains("mini_slime");
            report.Expect(bad.Count == 0 && towerSet,
                "[G701] 正式单位全量分类（基础人口=0 固守，>0 进攻；43 个定义逐一检查）",
                $"units={ctx.Units.All.Count} guards=[{string.Join(",", guards)}] bad=[{string.Join(" ", bad.Take(6))}]");
            int positive = ctx.Units.All.Count(UnitCategories.IsOffense);
            int zero = ctx.Units.All.Count(UnitCategories.IsGuard);
            report.Expect(positive == 38 && zero == 5,
                "[G701] 正式人口盘点：进攻 38 种 / 固守 5 种（不使用剩余人口、名称或临时战果）",
                $"offense={positive} guard={zero} total={ctx.Units.All.Count}");
        }

        private static void G702_GuardTowerInvariant(CheckReport report, Ctx ctx)
        {
            var bad = new List<string>();
            int towerCount = 0;
            foreach (UnitDef u in ctx.Units.All)
            {
                if (u.IsTower)
                {
                    towerCount += 1;
                    if (!UnitCategories.IsGuard(u) || FormationPlan.TierOf(u) != UnitTier.Guard) bad.Add("tower_not_guard:" + u.Id);
                    if (u.FootprintRadius <= 0.0 || !u.Static || u.PopWeightOf(1) > 1e-9) bad.Add("tower_geometry:" + u.Id);
                }
                else if (u.BasePopulation > 1e-9)
                {
                    if (UnitCategories.IsGuard(u) || FormationPlan.TierOf(u) == UnitTier.Guard) bad.Add("offense_as_guard:" + u.Id);
                }
            }
            report.Expect(towerCount == 4 && bad.Count == 0,
                "[G702] 全部现役 IsTower 归入固守；所有正人口进攻单位不误归固守；塔仍保有 footprint/static/0 人口语义",
                $"towers={towerCount} bad=[{string.Join(",", bad.Take(8))}]");
        }

        private static void G703_IsolatedSemantics(CheckReport report)
        {
            var guardNotTower = new UnitDef
            {
                Id = "synthetic_guard_blocker", Enabled = true, Static = true, IsTower = false,
                PopWeight = new[] { 0.0, 0.0, 0.0 }, FormationTierName = UnitTiers.Tower,
                AttackDamage = 1.0, AttackRange = 100.0, AttackCooldown = 1.0, Hp = 10.0,
            };
            var towerWithPop = new UnitDef
            {
                Id = "synthetic_positive_pop_tower_illegal", Enabled = true, Static = true, IsTower = true,
                PopWeight = new[] { 2.0, 2.0, 2.0 }, FormationTierName = UnitTiers.Tower,
                AttackDamage = 1.0, AttackRange = 100.0, AttackCooldown = 1.0, Hp = 10.0,
            };
            bool guard = UnitCategories.IsGuard(guardNotTower) && !guardNotTower.IsTower
                         && FormationPlan.TierOf(guardNotTower) == UnitTier.Guard && guardNotTower.Static;
            bool towerPop = !UnitCategories.IsGuard(towerWithPop) && UnitCategories.IsOffense(towerWithPop)
                            && towerWithPop.IsTower;
            report.Expect(guard && towerPop,
                "[G703] 隔离定义：固守分类 ≠ IsTower（非塔零人口可归固守；带正人口的 IsTower 定义也不被人口分类吞成固守）",
                $"zeroPopNonTower={UnitCategories.Describe(guardNotTower)}/IsTower={guardNotTower.IsTower}/tier={UnitTiers.NameOf(FormationPlan.TierOf(guardNotTower))} " +
                $"positivePopTower={UnitCategories.Describe(towerWithPop)}/IsTower={towerWithPop.IsTower}");
        }

        // =================================================================
        // G704~G705：玩家 / 敌方镜像前置
        // =================================================================
        private static void G704_PlayerFrontOrder(CheckReport report, Ctx ctx)
        {
            var plan = new ArmyPlan { Label = "G704_player" };
            plan.Towers.Add(new ArmyUnit { UnitId = "watchtower_bolt", Count = 1, Star = 1 });
            plan.Units.Add(new ArmyUnit { UnitId = "alliance_footman", Count = 1, Star = 1 });
            plan.Units.Add(new ArmyUnit { UnitId = "alliance_archer", Count = 1, Star = 1 });
            BattleSim b = NewBattle(ctx, 707041);
            BattleSession.SpawnArmy(b, plan, ctx.Level, ctx.Tuning, ctx.Arena);
            UnitView guard = One(b, 0, "watchtower_bolt");
            UnitView melee = One(b, 0, "alliance_footman");
            UnitView ranged = One(b, 0, "alliance_archer");
            bool ok = guard != null && melee != null && ranged != null
                      && guard.X > melee.X && melee.X > ranged.X;
            report.Expect(ok,
                "[G704] 己方 1 塔 + 近战 + 远程：固守塔在最前（面向敌军 X 最大）",
                $"guardX={M(guard?.X)} meleeX={M(melee?.X)} rangedX={M(ranged?.X)}");
        }

        private static void G705_EnemyMirror(CheckReport report, Ctx ctx)
        {
            var plan = new ArmyPlan { Label = "G705_enemy" };
            plan.Units.Add(new ArmyUnit { UnitId = "alliance_footman", Count = 1, Star = 1 });
            var round = new LevelRound { Label = "enemy-mirror" };
            var wave = new Wave { T = 0.0 };
            wave.Squads.Add(new WaveSquad { Unit = "alliance_footman", Count = 1, Star = 1 });
            wave.Squads.Add(new WaveSquad { Unit = "alliance_archer", Count = 1, Star = 1 });
            round.Waves.Add(wave);
            BattleSim b = NewBattle(ctx, 707051);
            BattleSession.SpawnArmy(b, plan, ctx.Level, ctx.Tuning, ctx.Arena);
            BattleSession.ScheduleEnemyWaves(b, round, ctx.Level, ctx.Arena);
            var towerPlan = new EnemyWavePlan();
            towerPlan.Towers.Add(new EnemyTowerSpawn { Unit = "enemy_defense_tower", Count = 1, Star = 1 });
            towerPlan.TowerCount = 1;
            BattleSession.SpawnEnemyTowers(b, towerPlan, ctx.Level, ctx.Tuning, ctx.Arena);
            b.BeginFormation(0.0);
            UnitView guard = One(b, 1, "enemy_defense_tower");
            UnitView melee = One(b, 1, "alliance_footman");
            UnitView ranged = One(b, 1, "alliance_archer");
            bool ok = guard != null && melee != null && ranged != null
                      && guard.X < melee.X && melee.X < ranged.X;
            report.Expect(ok,
                "[G705] 敌方相同组合镜像：面向玩家最前（X 最小）→ 敌军固守塔 → 近战 → 远程",
                $"guardX={M(guard?.X)} meleeX={M(melee?.X)} rangedX={M(ranged?.X)}");
        }

        private static void G706_ActivationOrder(CheckReport report, Ctx ctx)
        {
            var planA = new ArmyPlan { Label = "G706_a" };
            planA.Units.Add(new ArmyUnit { UnitId = "alliance_siege_engine", Count = 1 });
            planA.Units.Add(new ArmyUnit { UnitId = "alliance_crossbowman", Count = 1 });
            planA.Units.Add(new ArmyUnit { UnitId = "alliance_footman", Count = 1 });
            planA.Towers.Add(new ArmyUnit { UnitId = "watchtower_bolt", Count = 1 });
            var planB = new ArmyPlan { Label = "G706_b" };
            planB.Towers.Add(new ArmyUnit { UnitId = "watchtower_bolt", Count = 1 });
            planB.Units.Add(new ArmyUnit { UnitId = "alliance_footman", Count = 1 });
            planB.Units.Add(new ArmyUnit { UnitId = "alliance_crossbowman", Count = 1 });
            planB.Units.Add(new ArmyUnit { UnitId = "alliance_siege_engine", Count = 1 });
            BattleSim ba = NewBattle(ctx, 707061);
            BattleSim bb = NewBattle(ctx, 707062);
            BattleSession.SpawnArmy(ba, planA, ctx.Level, ctx.Tuning, ctx.Arena);
            BattleSession.SpawnArmy(bb, planB, ctx.Level, ctx.Tuning, ctx.Arena);
            bool orderA = One(ba, 0, "watchtower_bolt").X > One(ba, 0, "alliance_footman").X
                          && One(ba, 0, "alliance_footman").X > One(ba, 0, "alliance_crossbowman").X
                          && One(ba, 0, "alliance_crossbowman").X > One(ba, 0, "alliance_siege_engine").X;
            bool orderB = One(bb, 0, "watchtower_bolt").X > One(bb, 0, "alliance_footman").X
                          && One(bb, 0, "alliance_footman").X > One(bb, 0, "alliance_crossbowman").X
                          && One(bb, 0, "alliance_crossbowman").X > One(bb, 0, "alliance_siege_engine").X;
            // 同层激活顺序仍然保留：两近战后出的排在后面（Z 更大），即便另一场的跨层顺序相反。
            var p1 = new ArmyPlan { Label = "G706_same_a" };
            p1.Units.Add(new ArmyUnit { UnitId = "alliance_footman", Count = 1 });
            p1.Units.Add(new ArmyUnit { UnitId = "alliance_cavalry", Count = 1 });
            var p2 = new ArmyPlan { Label = "G706_same_b" };
            p2.Units.Add(new ArmyUnit { UnitId = "alliance_cavalry", Count = 1 });
            p2.Units.Add(new ArmyUnit { UnitId = "alliance_footman", Count = 1 });
            BattleSim s1 = NewBattle(ctx, 707063); BattleSim s2 = NewBattle(ctx, 707064);
            BattleSession.SpawnArmy(s1, p1, ctx.Level, ctx.Tuning, ctx.Arena);
            BattleSession.SpawnArmy(s2, p2, ctx.Level, ctx.Tuning, ctx.Arena);
            bool sameA = One(s1, 0, "alliance_footman").Z < One(s1, 0, "alliance_cavalry").Z;
            bool sameB = One(s2, 0, "alliance_cavalry").Z < One(s2, 0, "alliance_footman").Z;
            report.Expect(orderA && orderB && sameA && sameB,
                "[G706] 交换出牌顺序两场：各兵种仍落各自正式层（固守最前），同层激活先到先上",
                $"orderA={orderA} orderB={orderB} sameA={sameA} sameB={sameB}");
        }

        // =================================================================
        // G707~G710：折排 / 无塔 / 纯塔
        // =================================================================
        private static void G707_SevenTowersWrap(CheckReport report, Ctx ctx)
        {
            var plan = new ArmyPlan { Label = "G707" };
            plan.Towers.Add(new ArmyUnit { UnitId = "watchtower_bolt", Count = 7, Star = 1 });
            plan.Units.Add(new ArmyUnit { UnitId = "alliance_footman", Count = 1, Star = 1 });
            plan.Units.Add(new ArmyUnit { UnitId = "alliance_crossbowman", Count = 1, Star = 1 });
            BattleSim b = NewBattle(ctx, 707071);
            BattleSession.SpawnArmy(b, plan, ctx.Level, ctx.Tuning, ctx.Arena);
            var towers = b.View().Units.Where(u => u.Side == 0 && u.IsTower).OrderBy(u => u.Id).ToList();
            var melee = One(b, 0, "alliance_footman");
            UnitDef def = ctx.Units.Get("watchtower_bolt");
            double frontX = towers.Count > 0 ? towers[0].X : 0.0;
            int row1 = towers.Count(t => Math.Abs(t.X - frontX) < 1e-4);
            int row2 = towers.Count(t => t.X < frontX - 1.0);
            double backGapX = 0.0;
            if (towers.Count == 7)
            {
                var r1 = towers.Take(5).ToList();
                var r2 = towers.Skip(5).ToList();
                backGapX = Math.Abs((r1[0].X - r2[0].X) * RtsUnits.R1 * RtsUnits.ToUnits(1.0) - ctx.Tuning.TowerFilePitch);
                // 直接用游戏数值：世界米 / R1。上面保持简单，不改 R1。
                backGapX = Math.Abs((r1[0].X - r2[0].X) / RtsUnits.R1 - ctx.Tuning.TowerFilePitch);
            }
            double minEdge = double.MaxValue;
            for (int i = 1; i < 5 && towers.Count == 7; i++)
            {
                double dx = (towers[i].X - towers[i - 1].X) / RtsUnits.R1;
                double dz = (towers[i].Z - towers[i - 1].Z) / RtsUnits.R1;
                double dist = Math.Sqrt(dx * dx + dz * dz);
                minEdge = Math.Min(minEdge, dist - def.FootprintRadius * 2.0);
            }
            bool ok = towers.Count == 7 && towers.Select(t => t.Id).Distinct().Count() == 7
                      && row1 == 5 && row2 == 2 && backGapX < 1e-3
                      && towers.All(t => t.X > melee.X) && minEdge >= 0.0 && def.FootprintRadius > 0.0;
            report.Expect(ok,
                "[G707] 7 座塔真实生成 7 个独立实体、5+2 折排、两排都处于进攻单位之前，实际底座不重叠",
                $"entities={towers.Count} row1={row1} row2={row2} backGapUnits={backGapX:0.##} minEdgeUnits={minEdge:0.##} guardFrontX={M(frontX)} meleeX={M(melee?.X)}");
        }

        private static void G708_FourteenUnitsWrap(CheckReport report, Ctx ctx)
        {
            var plan = new ArmyPlan { Label = "G708" };
            plan.Units.Add(new ArmyUnit { UnitId = "alliance_footman", Count = 14, Star = 1 });
            plan.Units.Add(new ArmyUnit { UnitId = "alliance_crossbowman", Count = 3, Star = 1 });
            BattleSim b = NewBattle(ctx, 707081);
            BattleSession.SpawnArmy(b, plan, ctx.Level, ctx.Tuning, ctx.Arena);
            var foot = b.View().Units.Where(u => u.Side == 0 && u.UnitId == "alliance_footman").OrderBy(u => u.Id).ToList();
            var ranged = b.View().Units.Where(u => u.Side == 0 && u.UnitId == "alliance_crossbowman").ToList();
            int firstRow = foot.Count(f => Math.Abs(f.X - foot[0].X) < 1e-4);
            int secondRow = foot.Count(f => f.X < foot[0].X - 1.0);
            double backDelta = foot.Count == 14 ? (foot[0].X - foot[10].X) / RtsUnits.R1 : -1.0;
            bool ok = foot.Count == 14 && foot.Select(f => f.Id).Distinct().Count() == 14
                      && firstRow == 10 && secondRow == 4 && Math.Abs(backDelta - ctx.Tuning.RankPitch) < 0.02
                      && ranged.Count == 3 && ranged.All(r => r.X < foot[13].X);
            report.Expect(ok,
                "[G708] 14 名普通单位真实生成 14 个实体，10+4 折排且不压缩不丢失；远程在近战之后",
                $"foot={foot.Count} rows={firstRow}+{secondRow} backDelta={backDelta:0.##} ranged={ranged.Count} rangedX={M(ranged.FirstOrDefault()?.X)} lastMeleeX={M(foot.LastOrDefault()?.X)}");
        }

        private static void G709_NoGuardKeepsOffenseDepth(CheckReport report, Ctx ctx)
        {
            var plan = new ArmyPlan { Label = "G709" };
            plan.Units.Add(new ArmyUnit { UnitId = "alliance_footman", Count = 1 });
            plan.Units.Add(new ArmyUnit { UnitId = "alliance_archer", Count = 1 });
            plan.Units.Add(new ArmyUnit { UnitId = "alliance_siege_engine", Count = 1 });
            BattleSim b = NewBattle(ctx, 707091);
            BattleSession.SpawnArmy(b, plan, ctx.Level, ctx.Tuning, ctx.Arena);
            UnitView melee = One(b, 0, "alliance_footman");
            UnitView ranged = One(b, 0, "alliance_archer");
            UnitView siege = One(b, 0, "alliance_siege_engine");
            double deployX = ctx.Arena.LaneToWorld(ctx.Level.Battlefield.DeployPlayer, 0.0).X;
            double gap = (melee.X - ranged.X) / RtsUnits.R1;
            double side = (ranged.X - siege.X) / RtsUnits.R1;
            bool ok = Math.Abs(melee.X - deployX) < 1e-4
                      && Math.Abs(gap - (ctx.Tuning.RankPitch + ctx.Tuning.LineGap)) < 0.02
                      && Math.Abs(side - ctx.Tuning.RankPitch) < 0.02;
            report.Expect(ok,
                "[G709] 无固守单位：空固守层占 0 排，近战仍在原部署线（不整体后移）；近战→远程保留 line_gap，远程→攻城沿用 rank_pitch",
                $"meleeDeployDelta={((melee.X - deployX) / RtsUnits.R1):0.##} meleeToRanged={gap:0.##} rangedToSiege={side:0.##}");
        }

        private static void G710_PureTowerSpawn(CheckReport report, Ctx ctx)
        {
            var plan = new ArmyPlan { Label = "G710" };
            plan.Towers.Add(new ArmyUnit { UnitId = "watchtower_bolt", Count = 3, Star = 1 });
            plan.Towers.Add(new ArmyUnit { UnitId = "arrow_tower_bolt", Count = 4, Star = 1 });
            BattleSim b = NewBattle(ctx, 707101);
            BattleSession.SpawnArmy(b, plan, ctx.Level, ctx.Tuning, ctx.Arena);
            var towers = b.View().Units.Where(u => u.Side == 0 && u.IsTower).ToList();
            int watch = towers.Count(t => t.UnitId == "watchtower_bolt");
            int arrow = towers.Count(t => t.UnitId == "arrow_tower_bolt");
            report.Expect(towers.Count == 7 && watch == 3 && arrow == 4 && b.LivePop(0) == 0,
                "[G710] 纯塔阵型 3+4 混合：真实生成 7 座独立塔、LivePop=0，不丢失不合并",
                $"entities={towers.Count} watch={watch} arrow={arrow} livePop={b.LivePop(0)}");
        }

        // =================================================================
        // G711~G714：正式生产链路 / 临时工事 / 固守卡 / 敌方意图
        // =================================================================
        private static void G711_RecruitFortifyToBattle(CheckReport report, Ctx ctx)
        {
            CampaignSession s = NewCampaign(ctx, 2026120711, ctx.PlanningDict);
            CardInstance barCard = s.Match.NewInstance("build_barracks", 1, false, false);
            CardInstance towerCard = s.Match.NewInstance("build_watchtower", 1, false, false);
            s.Match.AddToHand(barCard);
            s.Match.AddToHand(towerCard);
            PlayResult rb = s.PlayCardAt(barCard.Token, A2);
            PlayResult rt = s.PlayCardAt(towerCard.Token, A4);
            CardInstance train = FindDef(s.Match.Hand, "attack_infantry");
            if (train == null) { train = s.Match.NewInstance("attack_infantry", 1, false, false); s.Match.AddToHand(train); }
            CardInstance defend = FindDef(s.Match.Hand, "defense_watchtower");
            if (defend == null) { defend = s.Match.NewInstance("defense_watchtower", 1, false, false); s.Match.AddToHand(defend); }
            PlayResult pTrain = s.PlayCardAt(train.Token, A2);
            PlayResult pDef = s.PlayCardAt(defend.Token, A4);
            s.EndPlanning();
            s.BeginRound();
            var units = s.Battle.View().Units.Where(u => u.Side == 0).ToList();
            var towers = units.Where(u => u.IsTower).ToList();
            var foot = units.Where(u => u.UnitId == "alliance_footman").ToList();
            double frontDeployX = ctx.Arena.LaneToWorld(ctx.Level.Battlefield.DeployPlayer, 0).X;
            bool ok = rb.Ok && rt.Ok && pTrain != null && pTrain.Ok && pTrain.Produced == 4
                      && pDef != null && pDef.Ok && pDef.Towers == 1
                      && foot.Count == 4 && towers.Count == 1 && towers[0].X > foot[0].X
                      && Math.Abs(towers[0].X - frontDeployX) < 1e-4;
            report.Expect(ok,
                "[G711] 正式兵营训练 + 哨塔防守从规划真实转换进入战斗：4 步兵 + 1 座前置固守塔，塔在部署线最前",
                $"builds={rb.Ok}/{rt.Ok} train={pTrain?.Produced} defTowers={pDef?.Towers} foot={foot.Count} tower={towers.Count} towerX={M(towers.FirstOrDefault()?.X)} footX={M(foot.FirstOrDefault()?.X)}");
        }

        private static void G712_LumberTempFortifyBattle(CheckReport report, Ctx ctx)
        {
            IDictionary<string, object> planDict = CampPlan(ctx,
                new StartSpec("lumber_mill", 0, 0, 3),   // A1 ★3
                new StartSpec("barracks", 1, 0, 2));      // A2 ★2
            CampaignSession s = NewCampaign(ctx, 2026120712, planDict);
            CardInstance def = FindDef(s.Match.Hand, "defense_watchtower");
            PlayResult play = def != null ? s.PlayCardAt(def.Token, A2) : null;
            bool temp = play != null && play.Ok && play.Produced == 3 && play.Towers == 3;
            s.EndPlanning();
            s.BeginRound();
            var towers = s.Battle.View().Units.Where(u => u.Side == 0 && u.IsTower).ToList();
            var foot = s.Battle.View().Units.Where(u => u.Side == 0 && !u.IsTower).ToList();
            bool ok = temp && towers.Count == 3 && towers.All(t => t.UnitId == "watchtower_bolt" && t.Star == 2)
                      && foot.Count == 0
                      && (foot.Count == 0 || towers.All(t => t.X > foot[0].X));
            report.Expect(ok,
                "[G712] 3★伐木场支援 2★兵营临时工事：正式产出 3 座 ★2 哨塔并进入同一前置布阵（非绕开阵型）",
                $"play={play?.Ok}/{play?.Towers} battleTowers={towers.Count} stars=[{string.Join(",", towers.Select(t => t.Star))}]");
        }

        private static void G713_HoldFastBaseAndPlus(CheckReport report, Ctx ctx)
        {
            IDictionary<string, object> planDict = CampPlan(ctx, new StartSpec("watchtower", 3, 0, 1)); // A4
            var details = new List<string>();
            var counts = new List<int>();
            foreach (bool upgraded in new[] { false, true })
            {
                CampaignSession s = NewCampaign(ctx, upgraded ? 2026120714 : 2026120713, planDict);
                CardInstance card = s.Match.NewInstance("hold_fast", 1, false, false, upgraded);
                s.Match.AddToHand(card);
                PlayResult play = s.PlayCardAt(card.Token, A4);
                s.EndPlanning();
                s.BeginRound();
                var arrows = s.Battle.View().Units.Where(u => u.Side == 0 && u.IsTower && u.UnitId == "arrow_tower_bolt").ToList();
                var foot = s.Battle.View().Units.Where(u => u.Side == 0 && !u.IsTower).ToList();
                bool front = foot.Count == 0 || arrows.All(t => t.X > foot.Min(f => f.X));
                bool one = play.Ok && arrows.Count == (upgraded ? 4 : 3) && front;
                if (!one) counts.Add(-1); else counts.Add(arrows.Count);
                details.Add($"{(upgraded ? "+" : "普通")}:{play.Ok}/{play.Produced}→实体{arrows.Count}");
            }
            report.Expect(counts.Count == 2 && counts[0] == 3 && counts[1] == 4,
                "[G713] hold_fast 普通版 / 升级版沿用正式数值：分别真实生成 3 / 4 座 arrow_tower_bolt，全部站固守最前",
                string.Join(" ", details));
        }

        private static void G714_EnemyDefendIntentTowerFront(CheckReport report, Ctx ctx)
        {
            var notes = new List<string>();
            EnemyCatalog cat = EnemyCatalog.FromDict(ctx.EnemiesDict, notes);
            var roster = new List<EnemySpawn> { new EnemySpawn { Id = "gnoll_warlord" } };
            var run = new EnemyRun(cat, roster, 2026120714, ctx.Statuses);
            EnemyWavePlan plan = null;
            for (int i = 0; i < 48 && plan == null; i++)
            {
                run.RollIntents();
                EnemyWavePlan p = run.BuildBattlePlan();
                if (p != null && p.TowerCount > 0) plan = p;
            }
            bool intentOk = plan != null && plan.TowerCount == 2
                            && plan.Towers.Any(t => t.Unit == "enemy_defense_tower" && t.Count == 2)
                            && plan.Squads.Any(q => q.Unit == "bandit_marauder");
            if (!intentOk)
            {
                report.Expect(false, "[G714] 敌方正式防御意图生成塔", "48 轮内未抽到含塔意图");
                return;
            }
            var playerPlan = new ArmyPlan { Label = "G714_player" };
            playerPlan.Units.Add(new ArmyUnit { UnitId = "alliance_footman", Count = 10, Star = 1 });
            BattleSim b = NewBattle(ctx, 2026120715);
            BattleSession.SpawnArmy(b, playerPlan, ctx.Level, ctx.Tuning, ctx.Arena);
            LevelRound round = EnemyRun.MakeRound(plan, "G714");
            BattleSession.ScheduleEnemyWaves(b, round, ctx.Level, ctx.Arena);
            int made = BattleSession.SpawnEnemyTowers(b, plan, ctx.Level, ctx.Tuning, ctx.Arena);
            b.BeginFormation(0.0);
            var view = b.View().Units.Where(u => u.Side == 1).ToList();
            var towers = view.Where(u => u.IsTower).ToList();
            var soldiers = view.Where(u => !u.IsTower).ToList();
            double frontDeployX = ctx.Arena.LaneToWorld(ctx.Level.Battlefield.DeployEnemy, 0).X;
            bool ok = made == 2 && towers.Count == 2 && soldiers.Count >= 10
                      && towers.All(t => t.X < soldiers.Min(s => s.X))
                      && towers.All(t => Math.Abs(t.X - frontDeployX) < 1e-4);
            report.Expect(ok,
                "[G714] 正式 gnoll_warlord 防御意图（warlord_bulwark）产出 2 座 enemy_defense_tower，全部位于敌线最前、敌军近战之后方镜像",
                $"made={made} towers={towers.Count} enemySoldiers={soldiers.Count} towerX={M(towers.FirstOrDefault()?.X)} minSoldierX={M(soldiers.MinBy(s => s.X)?.X)} deployX={M(frontDeployX)}");
        }

        // =================================================================
        // G715~G718：真实伤害 / 射程 / 拆塔释放 / 不堵塞
        // =================================================================
        private static void G715_TowerContactDamageDeath(CheckReport report, Ctx ctx)
        {
            var playerPlan = new ArmyPlan { Label = "G715" };
            playerPlan.Units.Add(new ArmyUnit { UnitId = "alliance_cavalry", Count = 4, Star = 1 });
            var towerPlan = new EnemyWavePlan();
            towerPlan.Towers.Add(new EnemyTowerSpawn { Unit = "enemy_defense_tower", Count = 2, Star = 1 });
            towerPlan.TowerCount = 2;
            BattleSim b = NewBattle(ctx, 707151);
            BattleSession.SpawnArmy(b, playerPlan, ctx.Level, ctx.Tuning, ctx.Arena);
            BattleSession.SpawnEnemyTowers(b, towerPlan, ctx.Level, ctx.Tuning, ctx.Arena);
            b.BeginFormation(0.0);
            var towerIds = new HashSet<int>(b.View().Units.Where(u => u.Side == 1 && u.IsTower).Select(u => u.Id));
            var hits = StepCollect(b, 60.0);
            var towerHits = hits.Where(h => h.Amount > 0.0 && towerIds.Contains(h.TargetId)).ToList();
            BattleKill firstTowerDeath = b.Kills.FirstOrDefault(k => k.VictimIsTower);
            var sources = towerHits.Select(h => h.SourceUnitId).Distinct().ToList();
            bool ok = firstTowerDeath != null && towerHits.Count >= 1
                      && towerHits.All(h => h.SourceUnitId == "alliance_cavalry")
                      && sources.Contains("alliance_cavalry")
                      && b.AliveTowers(1) == 0 && b.Outcome == BattleOutcomes.Win;
            report.Expect(ok,
                "[G715] 4 骑士正式接敌敌方 2 塔：首次命中/承伤/伤害来源/拆塔均真实；塔生命归零后才移除",
                $"hits={hits.Count} towerHits={towerHits.Count} firstTowerHitT={towerHits.FirstOrDefault()?.T:0.##} sources=[{string.Join(",", sources)}] towerDeathT={firstTowerDeath?.Time:0.##} aliveEnemyTowers={b.AliveTowers(1)} outcome={b.Outcome}");
        }

        private static void G716_TowerRangeHonesty(CheckReport report, Ctx ctx)
        {
            // 射程内：1 座哨塔 vs 1 名近身范围边缘内的劫掠者，4.5 秒内必有一次真实开火。
            UnitDef towerDef = ctx.Units.Get("watchtower_bolt");
            BattleSim inRange = NewBattle(ctx, 707161);
            Vec2 tp = ctx.Arena.LaneToWorld(ctx.Level.Battlefield.DeployPlayer, 0.0);
            Vec2 ep = ctx.Arena.LaneToWorld(ctx.Level.Battlefield.DeployPlayer + 500.0, 0.0);
            int towerId = inRange.AddUnit(0, "watchtower_bolt", 1, tp.X, tp.Y);
            inRange.AddUnit(1, "bandit_marauder", 1, ep.X, ep.Y);
            var inHits = StepCollect(inRange, 4.5);
            double dealtIn = inRange.View().Units.FirstOrDefault(u => u.Id == towerId)?.DamageDealt ?? 0.0;
            var towerFired = inHits.Where(h => h.SourceUnitId == "watchtower_bolt" && h.Amount > 0.0).ToList();
            // 射程外：同一座塔，敌人距塔 1500 游戏数值（> 900 射程），1 秒内不得产生任何塔伤害。
            BattleSim outRange = NewBattle(ctx, 707162);
            Vec2 far = ctx.Arena.LaneToWorld(ctx.Level.Battlefield.DeployPlayer + 1500.0, 0.0);
            int towerId2 = outRange.AddUnit(0, "watchtower_bolt", 1, tp.X, tp.Y);
            outRange.AddUnit(1, "bandit_marauder", 1, far.X, far.Y);
            var outHits = StepCollect(outRange, 1.0);
            double dealtOut = outRange.View().Units.FirstOrDefault(u => u.Id == towerId2)?.DamageDealt ?? 0.0;
            bool ok = towerDef != null && inRange.Time <= 4.51
                      && towerFired.Count >= 1 && dealtIn > 0.0
                      && dealtOut <= 1e-9 && outHits.All(h => h.SourceUnitId != "watchtower_bolt");
            report.Expect(ok,
                "[G716] 固守塔射程诚实：射程内真实开火并造成伤害；射程外 1 秒内零伤害、无虚假攻击事件",
                $"inRangeFires={towerFired.Count} dealtIn={dealtIn:0.#} outDealt={dealtOut:0.#} rangeUnits={towerDef?.AttackRange}");
        }

        private static void G717_TowerDeathReleasesTarget(CheckReport report, Ctx ctx)
        {
            var playerPlan = new ArmyPlan { Label = "G717" };
            playerPlan.Units.Add(new ArmyUnit { UnitId = "alliance_cavalry", Count = 4, Star = 1 });
            var towerPlan = new EnemyWavePlan();
            towerPlan.Towers.Add(new EnemyTowerSpawn { Unit = "enemy_defense_tower", Count = 2, Star = 1 });
            towerPlan.TowerCount = 2;
            BattleSim b = NewBattle(ctx, 707171);
            BattleSession.SpawnArmy(b, playerPlan, ctx.Level, ctx.Tuning, ctx.Arena);
            BattleSession.SpawnEnemyTowers(b, towerPlan, ctx.Level, ctx.Tuning, ctx.Arena);
            b.BeginFormation(0.0);
            var towerIds = new HashSet<int>(b.View().Units.Where(u => u.Side == 1 && u.IsTower).Select(u => u.Id));
            var hits = StepCollect(b, 60.0);
            BattleKill firstDeath = b.Kills.Where(k => k.VictimIsTower).OrderBy(k => k.Time).FirstOrDefault();
            bool noHitsAfterAllDead = firstDeath == null ? false : !hits.Any(h => h.Amount > 0 && towerIds.Contains(h.TargetId) && h.T > firstDeath.Time + 0.06);
            var survivors = b.View().Units.Where(u => u.Side == 0 && u.Alive && !u.IsTower).ToList();
            var livingTargets = b.View().Units.Where(u => u.Side == 1 && u.Alive).Select(u => u.Id).ToList();
            bool released = firstDeath != null && noHitsAfterAllDead && b.AliveTowers(1) == 0
                            && survivors.Count == 4 && livingTargets.Count == 0 && b.Outcome == BattleOutcomes.Win;
            report.Expect(released,
                "[G717] 塔死亡后空间与目标释放：无后续伤害落到已移除实体；存活骑士重新索敌/推进至收场，不滞留旧目标",
                $"firstDeathT={firstDeath?.Time:0.##} postDeathTowerHits={hits.Count(h => h.Amount > 0 && towerIds.Contains(h.TargetId) && firstDeath != null && h.T > firstDeath.Time + 0.06)} survivors={survivors.Count} enemyAlive={livingTargets.Count} outcome={b.Outcome}");
        }

        private static void G718_FrontTowersDoNotBlockOwnMelee(CheckReport report, Ctx ctx)
        {
            var plan = new ArmyPlan { Label = "G718" };
            plan.Units.Add(new ArmyUnit { UnitId = "alliance_footman", Count = 10, Star = 1 });
            plan.Towers.Add(new ArmyUnit { UnitId = "watchtower_bolt", Count = 4, Star = 1 });
            var round = new LevelRound { Label = "G718" };
            var wave = new Wave { T = 0.0 };
            wave.Squads.Add(new WaveSquad { Unit = "bandit_marauder", Count = 4, Star = 1 });
            round.Waves.Add(wave);
            BattleSim b = NewBattle(ctx, 707181);
            BattleSession.SpawnArmy(b, plan, ctx.Level, ctx.Tuning, ctx.Arena);
            BattleSession.ScheduleEnemyWaves(b, round, ctx.Level, ctx.Arena);
            b.BeginFormation(0.0);
            double startMinFootX = b.View().Units.Where(u => u.Side == 0 && u.UnitId == "alliance_footman").Min(u => u.X);
            var hits = StepCollect(b, 60.0);
            var view = b.View();
            var aliveFoot = view.Units.Where(u => u.Side == 0 && u.UnitId == "alliance_footman" && u.Alive).ToList();
            var aliveTowers = view.Units.Where(u => u.Side == 0 && u.IsTower && u.Alive).ToList();
            double endMinFootX = aliveFoot.Count > 0 ? aliveFoot.Min(u => u.X) : startMinFootX;
            bool ok = aliveFoot.Count >= 8 && aliveTowers.Count == 4 && b.Outcome == BattleOutcomes.Win
                      && hits.Any(h => h.SourceUnitId == "alliance_footman" && h.Amount > 0)
                      && b.Stats.OverlapPairsAfterMax == 0 && b.Stats.OverlapAfterTicks == 0
                      && endMinFootX > startMinFootX + 1.0;
            report.Expect(ok,
                "[G718] 前排 4 塔 + 10 近战：己方近战正常越过塔群接敌输出，无永久堵塞、零严重重叠、塔群保留，战斗正常收场",
                $"aliveFoot={aliveFoot.Count} aliveTowers={aliveTowers.Count} minFootX={startMinFootX:0.0}→{endMinFootX:0.0} overlapAfter={b.Stats.OverlapPairsAfterMax}/{b.Stats.OverlapAfterTicks} outcome={b.Outcome}");
        }

        // =================================================================
        // G719~G722：纯塔 / 双方纯塔平局 / 零人口战果
        // =================================================================
        private static void G719_OnlyPlayerTowersContinue(CheckReport report, Ctx ctx)
        {
            var plan = new ArmyPlan { Label = "G719" };
            plan.Towers.Add(new ArmyUnit { UnitId = "watchtower_bolt", Count = 2, Star = 1 });
            var round = new LevelRound { Label = "G719" };
            var wave = new Wave { T = 0.0 };
            wave.Squads.Add(new WaveSquad { Unit = "bandit_scout", Count = 2, Star = 1 });
            round.Waves.Add(wave);
            BattleSim b = NewBattle(ctx, 707191);
            BattleSession.SpawnArmy(b, plan, ctx.Level, ctx.Tuning, ctx.Arena);
            BattleSession.ScheduleEnemyWaves(b, round, ctx.Level, ctx.Arena);
            b.BeginFormation(0.0);
            var hits = StepCollect(b, 60.0);
            bool ok = b.Outcome == BattleOutcomes.Win && b.AliveTowers(0) == 2
                      && b.AliveEntities(1) == 0 && b.Kills.Count >= 1
                      && b.LivePop(0) == 0;
            report.Expect(ok,
                "[G719] 只剩己方 2 塔（其余 0 人，实时人口 0）：战斗不提前结束，塔真实开火清光敌军后按拆光判胜",
                $"outcome={b.Outcome} t={b.Time:0.##} aliveTowers={b.AliveTowers(0)} enemyAlive={b.AliveEntities(1)} kills={b.Kills.Count} livePop={b.LivePop(0)}");
        }

        private static void G720_OnlyEnemyTowersContinue(CheckReport report, Ctx ctx)
        {
            var plan = new ArmyPlan { Label = "G720" };
            plan.Units.Add(new ArmyUnit { UnitId = "alliance_militia", Count = 1, Star = 1 });
            var towerPlan = new EnemyWavePlan();
            towerPlan.Towers.Add(new EnemyTowerSpawn { Unit = "enemy_defense_tower", Count = 2, Star = 1 });
            towerPlan.TowerCount = 2;
            BattleSim b = NewBattle(ctx, 707201);
            BattleSession.SpawnArmy(b, plan, ctx.Level, ctx.Tuning, ctx.Arena);
            BattleSession.SpawnEnemyTowers(b, towerPlan, ctx.Level, ctx.Tuning, ctx.Arena);
            b.BeginFormation(0.0);
            var hits = StepCollect(b, 60.0);
            bool ok = b.Outcome == BattleOutcomes.Lose && b.AliveTowers(1) == 2
                      && b.AliveEntities(0) == 0 && b.Kills.Count >= 1
                      && hits.Any(h => h.SourceUnitId == "enemy_defense_tower" && h.Amount > 0);
            report.Expect(ok,
                "[G720] 只剩敌方 2 塔：战斗继续，敌方塔真实输出清光玩家民兵，玩家连塔被清光后才判负",
                $"outcome={b.Outcome} t={b.Time:0.##} aliveEnemyTowers={b.AliveTowers(1)} playerAlive={b.AliveEntities(0)} kills={b.Kills.Count}");
        }

        private static void G721_BothOnlyTowersTimeDraw(CheckReport report, Ctx ctx)
        {
            var plan = new ArmyPlan { Label = "G721" };
            plan.Towers.Add(new ArmyUnit { UnitId = "watchtower_bolt", Count = 1, Star = 1 });
            var towerPlan = new EnemyWavePlan();
            towerPlan.Towers.Add(new EnemyTowerSpawn { Unit = "enemy_defense_tower", Count = 1, Star = 1 });
            towerPlan.TowerCount = 1;
            BattleSim b = NewBattle(ctx, 707211);
            BattleSession.SpawnArmy(b, plan, ctx.Level, ctx.Tuning, ctx.Arena);
            BattleSession.SpawnEnemyTowers(b, towerPlan, ctx.Level, ctx.Tuning, ctx.Arena);
            b.BeginFormation(0.0);
            StepCollect(b, 60.0);
            RoundResult rr = RoundResolver.Settle(0, "G721", b, ctx.Tuning, 48, 48, true);
            bool ok = b.Time >= 59.99 && b.Outcome == BattleOutcomes.Draw && b.Draw
                      && b.AliveEntities(0) == 1 && b.AliveEntities(1) == 1
                      && rr.Draw && rr.DamagePool == 0 && rr.PlayerBaseDamageApplied == 0
                      && rr.EnemyBaseDamageApplied == 0 && rr.PlayerBaseHpAfter == 48 && rr.EnemyBaseHpAfter == 48;
            report.Expect(ok,
                "[G721] 双方各剩 1 塔僵持至 60 秒：正式平局、0 战果、双方本体血量不变，不生成额外光点",
                $"t={b.Time:0.##} outcome={b.Outcome} draw={rr.Draw} pool={rr.DamagePool} hp={rr.PlayerBaseHpAfter:0}/{rr.EnemyBaseHpAfter:0} towers={b.AliveEntities(0)}/{b.AliveEntities(1)}");
        }

        private static void G722_ZeroPopGuardNoPool(CheckReport report, Ctx ctx)
        {
            // 正人口幸存 + 零人口固守同时存在：结算池只计入进攻单位人口（1★ 步兵=2）。
            BattleSim mixed = NewBattle(ctx, 707221);
            Vec2 p = ctx.Arena.LaneToWorld(ctx.Level.Battlefield.DeployPlayer, 0.0);
            mixed.AddUnit(0, "alliance_footman", 1, p.X, p.Y);
            mixed.AddUnit(0, "watchtower_bolt", 1, p.X, p.Y);
            mixed.AddUnit(0, "arrow_tower_bolt", 1, p.X, p.Y);
            mixed.BeginFormation(0.0);
            RoundResult mixR = RoundResolver.Settle(0, "G722", mixed, ctx.Tuning, 48, 48, false);
            // 纯塔幸存：战果池严格 0、不反伤。
            BattleSim pure = NewBattle(ctx, 707222);
            pure.AddUnit(0, "watchtower_bolt", 1, p.X, p.Y);
            pure.AddUnit(0, "arrow_tower_bolt", 1, p.X, p.Y);
            pure.BeginFormation(0.0);
            RoundResult pureR = RoundResolver.Settle(0, "G722", pure, ctx.Tuning, 48, 48, true);
            bool ok = Math.Abs(mixed.SurvivorBaseDamage(0) - 2.0) < 1e-9
                      && Math.Abs(mixR.PlayerBaseDamage - 2.0) < 1e-9
                      && Math.Abs(mixR.PlayerBaseDamageApplied - 2.0) < 1e-9
                      && pure.SurvivorBaseDamage(0) == 0.0 && pureR.DamagePool == 0
                      && pureR.PlayerBaseDamageApplied == 0.0 && pure.AliveTowers(0) == 2;
            report.Expect(ok,
                "[G722] 零人口固守幸存不增加基础人口/光点/战果：1 步兵 + 2 塔池=2；纯塔池=0；进攻单位原战果不变",
                $"mixedRaw={mixed.SurvivorBaseDamage(0):0.#} mixedApplied={mixR.PlayerBaseDamageApplied:0.#} pureRaw={pure.SurvivorBaseDamage(0):0.#} purePool={pureR.DamagePool}");
        }

        // =================================================================
        // G723~G726：骑士 / 投射物 / 确定性 / 入口一致 / 06B 回归
        // =================================================================
        private static void G723_KnightProjectileRegression(CheckReport report, Ctx ctx)
        {
            UnitDef knightDef = ctx.Units.Get("alliance_knight");
            bool skill2 = knightDef != null && new SkillRuntime(knightDef.Skills, 2).ReadyCharge() != null;
            var plan = new ArmyPlan { Label = "G723" };
            plan.Units.Add(new ArmyUnit { UnitId = "alliance_knight", Count = 2, Star = 2 });
            plan.Units.Add(new ArmyUnit { UnitId = "alliance_crossbowman", Count = 3, Star = 1 });
            var round = new LevelRound { Label = "G723" };
            var wave = new Wave { T = 0.0 };
            wave.Squads.Add(new WaveSquad { Unit = "bandit_marauder", Count = 4, Star = 1 });
            wave.Squads.Add(new WaveSquad { Unit = "bandit_chief", Count = 2, Star = 1 });
            round.Waves.Add(wave);
            BattleSim b = NewBattle(ctx, 707231);
            BattleSession.SpawnArmy(b, plan, ctx.Level, ctx.Tuning, ctx.Arena);
            BattleSession.ScheduleEnemyWaves(b, round, ctx.Level, ctx.Arena);
            b.BeginFormation(0.0);
            var hits = StepCollect(b, 60.0);
            int knightHits = hits.Count(h => h.SourceUnitId == "alliance_knight" && h.Amount > 0);
            int projectileHits = hits.Count(h => h.SourceUnitId == "alliance_crossbowman" && h.Amount > 0);
            bool finished = b.Finished && !string.IsNullOrEmpty(b.Outcome);
            bool kills = b.Kills.Count >= 1;
            report.Expect(skill2 && finished && kills && knightHits >= 1 && projectileHits >= 1,
                "[G723] 骑士 2★ 冲锋槽在线 + 近战与弩手投射物在同一正式战斗内造成真实伤害、产生击杀并正常收场",
                $"skill2={skill2} finished={finished} outcome={b.Outcome} t={b.Time:0.##} knightHits={knightHits} crossbowHits={projectileHits} kills={b.Kills.Count}");
        }

        private static void G724_Determinism(CheckReport report, Ctx ctx)
        {
            var plan = new ArmyPlan { Label = "G724" };
            plan.Units.Add(new ArmyUnit { UnitId = "alliance_footman", Count = 8, Star = 1 });
            plan.Units.Add(new ArmyUnit { UnitId = "alliance_archer", Count = 4, Star = 1 });
            plan.Towers.Add(new ArmyUnit { UnitId = "watchtower_bolt", Count = 2, Star = 1 });
            var round = new LevelRound { Label = "G724" };
            var wave = new Wave { T = 0.0 };
            wave.Squads.Add(new WaveSquad { Unit = "bandit_marauder", Count = 4, Star = 1 });
            round.Waves.Add(wave);
            string sig1 = RunDeterministic(ctx, plan, round, 2026120724);
            string sig2 = RunDeterministic(ctx, plan, round, 2026120724);
            string sig3 = RunDeterministic(ctx, plan, round, 2026120725);
            bool same = sig1 == sig2 && sig1.Length > 12;
            bool different = sig1 != sig3;
            report.Expect(same && different,
                "[G724] 同正式输入 + 固定测试种子重复运行 2 次结果逐事件完全一致；换种子产生不同过程（不写死正式局种子）",
                $"sameSeedEqual={same} diffSeedDifferent={different} sig1={sig1.Substring(0, Math.Min(46, sig1.Length))}");
        }

        private static void G725_EntryConsistency(CheckReport report, Ctx ctx)
        {
            var plan = new ArmyPlan { Label = "G725" };
            plan.Towers.Add(new ArmyUnit { UnitId = "watchtower_bolt", Count = 2, Star = 1 });
            plan.Units.Add(new ArmyUnit { UnitId = "alliance_footman", Count = 2, Star = 1 });
            plan.Units.Add(new ArmyUnit { UnitId = "alliance_archer", Count = 1, Star = 1 });
            BattleSim fresh = NewBattle(ctx, 707251);
            BattleSession.SpawnArmy(fresh, plan, ctx.Level, ctx.Tuning, ctx.Arena);
            string want = PositionSig(fresh, 0);
            // 战前重新布阵：先整体挪走，再走唯一 StageAllForBattle。
            fresh.StageSide(0, ctx.Arena.LaneToWorld(ctx.Level.Battlefield.DeployPlayer - 700.0, 0.0).X, 0.0);
            fresh.StageAllForBattle();
            string restaged = PositionSig(fresh, 0);
            // 直接再调用一次也必须幂等。
            fresh.StageAllForBattle();
            string again = PositionSig(fresh, 0);
            // 波次出生随后由 BeginFormation 全量列阵，也必须落到同一前置层级。
            var wavePlan = new ArmyPlan { Label = "G725_wave" };
            var round = new LevelRound { Label = "G725_wave" };
            var wave = new Wave { T = 0.0 };
            wave.Squads.Add(new WaveSquad { Unit = "bandit_marauder", Count = 2, Star = 1 });
            round.Waves.Add(wave);
            BattleSim wb = NewBattle(ctx, 707252);
            BattleSession.SpawnArmy(wb, wavePlan, ctx.Level, ctx.Tuning, ctx.Arena);
            BattleSession.ScheduleEnemyWaves(wb, round, ctx.Level, ctx.Arena);
            wb.BeginFormation(0.0);
            var enemies = wb.View().Units.Where(u => u.Side == 1 && u.UnitId == "bandit_marauder").ToList();
            bool ok = want == restaged && restaged == again && enemies.Count == 2;
            report.Expect(ok,
                "[G725] 战前重新布阵与重复列阵幂等；玩家生成、波次生成和自动推演共用同一分层规则（位置签名一致）",
                $"spawn={want} restaged={restaged} again={again} waveEnemies={enemies.Count}");
        }

        private static void G726_06BRegression(CheckReport report, Ctx ctx)
        {
            BoardSession b = BoardSession.Create(ctx.Cfg, ctx.Units, ctx.ShellDict, ctx.LayoutDict, 2026120726, new List<string>());
            b.BeginPlanning();
            bool empty = ctx.Cfg.StartBuildings.Count == 0 && b.Buildings.Count == 0 && b.EmptyTiles().Count == 9;
            CardInstance barCard = b.Match.NewInstance("build_barracks", 1, false, false);
            b.Match.AddToHand(barCard);
            int builtAt = b.PlaceBuild(barCard.Token, A2);
            var handBefore = b.Match.Hand.Select(c => c.Token).ToList();
            int cpBefore = b.Match.Cp;
            b.EndPlanning();
            b.BeginPlanning();
            var handAfter = b.Match.Hand.Select(c => c.Token).ToList();
            bool retained = handBefore.SequenceEqual(handAfter.Take(handBefore.Count));
            BoardBuilding built = b.BuildingAt(A2);
            bool persisted = built != null && built.DefId == "barracks" && built.Star == 1 && b.Match.Cp == 5;
            bool ok = empty && builtAt == A2 && cpBefore == 3 && retained && persisted;
            report.Expect(ok,
                "[G726] BATON_08 回归：正式九格空盘 + 手牌兵营牌 2CP 新建兵营；跨轮普通手牌实例原样保留（token 相同），已建建筑保留",
                $"empty={empty} at={builtAt} hand={handBefore.Count}->{handAfter.Count} retained={retained} persisted={persisted} cp={b.Match.Cp}");
        }

        // =================================================================
        // 工具：构造 / 真实推进 / 快照
        // =================================================================
        private sealed class Ctx
        {
            public CombatRules Rules;
            public StatusCatalog Statuses;
            public UnitCatalog Units;
            public PlanningConfig Cfg;
            public LevelSet Levels;
            public LevelDef Level;
            public IDictionary<string, object> LevelRow;
            public IDictionary<string, object> PlanningDict;
            public IDictionary<string, object> TuningDict;
            public IDictionary<string, object> UnitsDict;
            public IDictionary<string, object> EnemiesDict;
            public IDictionary<string, object> ShellDict;
            public IDictionary<string, object> LayoutDict;
            public IDictionary<string, object> EncounterDict;
            public BattleArena Arena;
            public BattleTuning Tuning;
        }

        private sealed class StartSpec
        {
            public string Building; public int Col; public int Row; public int Star;
            public StartSpec(string building, int col, int row, int star = 1)
            { Building = building; Col = col; Row = row; Star = Math.Clamp(star, 1, 3); }
        }

        private static bool CombatPhaseCardRejectionCheck(CampaignSession s)
        {
            int cp = s.Match.Cp;
            var tokens = s.Match.Hand.Select(c=>c.Token).ToArray();
            return !s.CanStartCardDrag && tokens.Length>0 && !s.PlayCardAt(tokens[0],A2).Ok
                && cp==s.Match.Cp && tokens.SequenceEqual(s.Match.Hand.Select(c=>c.Token));
        }

        private static void SkipBattleParityCheck(CheckReport report, Ctx ctx)
        {
            var catalog=EnemyCatalog.FromDict(ctx.EnemiesDict,new List<string>());
            foreach (int ticks in new[]{0, 1})
            {
                CampaignSession Start()
                {
                    var s=new CampaignSession(ctx.Units,ctx.Rules,ctx.Cfg,ctx.Arena,70729,false,
                        tuning:ctx.TuningDict,statuses:ctx.Statuses,enemyCatalog:catalog);
                    s.BeginPlanning();
                    var bc = s.Match.NewInstance("build_barracks", 1, false, false);
                    s.Match.AddToHand(bc);
                    s.PlayCardAt(bc.Token, A2);
                    var tc = FindDef(s.Match.Hand, "attack_infantry");
                    if (tc == null) { tc = s.Match.NewInstance("attack_infantry", 1, false, false); s.Match.AddToHand(tc); }
                    s.PlayCardAt(tc.Token,A2);
                    s.EndPlanning();
                    s.BeginRound();
                    if (ticks > 0)
                    {
                        // 首轮意图可能仅加状态。无对手时首帧即终局，无法检验战斗中途跳过。
                        if (s.Battle.AliveEntities(1) == 0)
                        {
                            var p = ctx.Arena.LaneToWorld(ctx.Level.Battlefield.DeployEnemy, 0);
                            s.Battle.AddUnit(1, "bandit_marauder", 1, p.X, p.Y);
                        }
                        s.Battle.SkipCountdown();
                        s.Battle.Step(BattleSim.Dt);
                        if (s.Battle.Finished) throw new InvalidOperationException("G730 缺少战斗中途样本");
                    }
                    return s;
                }
                var a=Start();
                var b=Start();
                bool rejected=CombatPhaseCardRejectionCheck(b);
                for (int i=0;i<1500 && !a.Battle.Finished;i++) a.Battle.Step(BattleSim.Dt);
                var normal=a.Battle.View();
                a.SettleRound();
                var fast=b.FastForwardCurrentBattleToSettlement();
                string Sig(BattleView v) => string.Join("|",v.Units.Where(u=>u.Alive).Select(u=>$"{u.Id}/{u.UnitId}/{u.Side}/{u.X:R}/{u.Z:R}/{u.Hp:R}/{u.DamageDealt:R}"));
                bool same=fast!=null && fast.Finished && normal.Outcome==fast.Outcome && normal.Time==fast.Time
                    && Sig(normal)==Sig(fast) && b.FastForwardCurrentBattleToSettlement()==null && b.Rounds.Count==1
                    && a.State().LiveArmyPop==b.State().LiveArmyPop && a.Rounds[0].DamagePool==b.Rounds[0].DamagePool
                    && a.AllocationPending==b.AllocationPending && a.Rounds[0].PlayerBaseHpAfter==b.Rounds[0].PlayerBaseHpAfter;
                report.Expect(rejected && CombatPhaseCardRejectionCheck(b),"[G729] CombatPhaseCardRejectionCheck",$"ticks={ticks} phase={b.PhaseName}");
                report.Expect(same,"[G730] SkipBattleParityCheck",$"ticks={ticks} outcome={normal.Outcome} pop={a.State().LiveArmyPop} pool={a.Rounds[0].DamagePool} same={same}");
            }
        }

        private static void CrowdSteeringHighDensityCheck(CheckReport report, Ctx ctx)
        {
            (string trace, int stuck, int flank, int rear, double drift, double damage, double incoming, int cycles, double min, bool valid) Run()
            {
                var b = NewBattle(ctx, 707182);
                var plan = new ArmyPlan();
                plan.Units.Add(new ArmyUnit { UnitId = "alliance_footman", Count = 24, Star = 1 });
                plan.Towers.Add(new ArmyUnit { UnitId = "watchtower_bolt", Count = 3, Star = 1 });
                BattleSession.SpawnArmy(b, plan, ctx.Level, ctx.Tuning, ctx.Arena);
                var round = new LevelRound();
                var wave = new Wave();
                wave.Squads.Add(new WaveSquad { Unit = "bandit_marauder", Count = 24, Star = 1 });
                wave.Squads.Add(new WaveSquad { Unit = "watchtower_bolt", Count = 3, Star = 1 });
                round.Waves.Add(wave);
                BattleSession.ScheduleEnemyWaves(b, round, ctx.Level, ctx.Arena);
                b.BeginFormation(0);
                var start = b.Bodies.ToDictionary(u => u.Id, u => (u.X,u.Z));
                var sample = new Dictionary<int,(double X,double Z)>(start);
                var rear = b.Bodies.Where(u => !u.Static && u.Side == 0).OrderByDescending(u => u.X).Skip(10).ToList();
                var flank = new SortedSet<int>();
                var trace = new System.Text.StringBuilder();
                int stuck = 0;
                double drift = 0, min = 1, incoming = 0;
                bool valid = rear.Count == 14 && b.Bodies.Count >= 52;
                var hits = new List<HitEvent>();
                for (int tick=1; tick<=1201 && !b.Finished; tick++)
                {
                    b.Step(0.05);
                    hits.AddRange(b.DrainHits());
                    foreach (var u in b.Bodies.Where(u => u.Alive))
                    {
                        trace.Append($"{u.Id}/{u.X:R}/{u.Z:R}/{u.Hp:R}/{u.AttackTarget};");
                        valid &= u.X >= ctx.Arena.MinX && u.X <= ctx.Arena.MaxX && u.Z >= ctx.Arena.MinY && u.Z <= ctx.Arena.MaxY;
                        var p = start[u.Id];
                        if (u.Static) drift = Math.Max(drift, Math.Abs(u.X-p.X)+Math.Abs(u.Z-p.Z));
                        if (rear.Contains(u) && Math.Abs(u.Z-p.Z)>2*u.ContactRadius) flank.Add(u.Id);
                        if (tick%8 == 0)
                        {
                            var q = sample[u.Id];
                            if (u.WantsMove && !u.Locked && Math.Sqrt(Math.Pow(u.X-q.X,2)+Math.Pow(u.Z-q.Z,2)) < 0.22*u.Speed*0.4) stuck++;
                            sample[u.Id]=(u.X,u.Z);
                        }
                        foreach (var v in b.Bodies)
                            if (v.Alive && v.Id>u.Id)
                                min=Math.Min(min,Math.Sqrt(Math.Pow(u.X-v.X,2)+Math.Pow(u.Z-v.Z,2))/(u.ContactRadius+v.ContactRadius));
                    }
                }
                var towers=b.Bodies.Where(u=>u.Static).Select(u=>u.Id).ToList();
                incoming=hits.Where(h=>towers.Contains(h.TargetId)).Sum(h=>h.Amount);
                var firing=hits.Where(h=>h.SourceIsTower && h.Amount>0).ToList();
                return (trace.ToString(),stuck,flank.Count,rear.Count(u=>u.DamageDealt>0),drift,firing.Sum(h=>h.Amount),incoming,
                    firing.GroupBy(h=>h.SourceId).Select(g=>g.Count()).DefaultIfEmpty().Max(),min,valid && b.Finished && b.Stats.OverlapAfterTicks==0);
            }
            var a=Run();
            bool same=a==Run();
            string detail=$"stuck={a.stuck} flank={a.flank} rear={a.rear} drift={a.drift} dealt={a.damage} incoming={a.incoming} cycles={a.cycles} min={a.min:F4} valid={a.valid} same={same}";
            report.Expect(same && a.valid && a.min>=0.55 && a.rear>0 && a.flank>0 && a.incoming>0,"[G727] CrowdSteeringHighDensityCheck",detail);
            report.Expect(a.drift==0 && a.cycles>=3 && a.damage>0,"[G728] StaticTowerImmobilityCheck",detail);
        }

        private static BattleSim NewBattle(Ctx ctx, int seed)
        {
            var b = new BattleSim(ctx.Units, ctx.Rules, ctx.Arena, ctx.Cfg, seed, ctx.Tuning, ctx.Statuses);
            b.SetBaseHp(1000.0, 1000.0);
            b.CollectHits = true;
            return b;
        }

        private static UnitView One(BattleSim b, int side, string unitId) =>
            b.View().Units.FirstOrDefault(u => u.Side == side && u.UnitId == unitId && u.Alive);

        private static List<HitEvent> StepCollect(BattleSim b, double seconds)
        {
            var list = new List<HitEvent>();
            double end = b.Time + seconds;
            int guard = 0;
            while (b.Time < end - 1e-9 && !b.Finished && guard++ < 40000)
            {
                b.Step(0.05);
                list.AddRange(b.DrainHits());
            }
            return list;
        }

        private static string M(double? meters) => meters.HasValue ? meters.Value.ToString("0.###") + "m" : "none";

        private static string RunDeterministic(Ctx ctx, ArmyPlan source, LevelRound round, int seed)
        {
            var plan = new ArmyPlan { Label = source.Label };
            foreach (ArmyUnit u in source.Units) plan.Units.Add(new ArmyUnit { UnitId = u.UnitId, Count = u.Count, Star = u.Star });
            foreach (ArmyUnit t in source.Towers) plan.Towers.Add(new ArmyUnit { UnitId = t.UnitId, Count = t.Count, Star = t.Star });
            BattleSim b = NewBattle(ctx, seed);
            BattleSession.SpawnArmy(b, plan, ctx.Level, ctx.Tuning, ctx.Arena);
            BattleSession.ScheduleEnemyWaves(b, round, ctx.Level, ctx.Arena);
            b.BeginFormation(0.0);
            var hits = StepCollect(b, 60.0);
            var units = b.View().Units.OrderBy(u => u.Id).Select(u => $"{u.Id}:{u.UnitId}:{u.Alive}:{u.Hp:0.###}:{u.X:0.####}:{u.Z:0.####}");
            var kills = b.Kills.Select(k => $"{k.Time:0.##}:{k.KillerUnitId}>{k.VictimUnitId}");
            return $"{b.Outcome}|{b.Time:0.##}|{string.Join(";", hits.Select(h => $"{h.T:0.##}:{h.SourceUnitId}>{h.TargetId}:{h.Amount:0.##}"))}|{string.Join(";", kills)}|{string.Join(";", units)}";
        }

        private static string PositionSig(BattleSim b, int side)
        {
            return string.Join("|", b.View().Units.Where(u => u.Side == side).OrderBy(u => u.Id)
                .Select(u => $"{u.UnitId}@{u.X:0.####},{u.Z:0.####}"));
        }

        private static IDictionary<string, object> CampPlan(Ctx ctx, params StartSpec[] starts)
        {
            IDictionary<string, object> copy = TestLayouts.CloneDict(ctx.PlanningDict);
            IDictionary<string, object> board = JVal.Dict(copy, "board");
            if (board == null) { board = new Dictionary<string, object>(StringComparer.Ordinal); copy["board"] = board; }
            var rows = new List<object>();
            foreach (StartSpec s in starts)
            {
                rows.Add(new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "building", s.Building }, { "col", s.Col }, { "row", s.Row }, { "star", s.Star },
                });
            }
            board["start"] = rows;
            return copy;
        }

        private static CampaignSession NewCampaign(Ctx ctx, int seed, IDictionary<string, object> planningDict)
        {
            var notes = new List<string>();
            PlanningConfig cfg = ReferenceEquals(planningDict, ctx.PlanningDict)
                ? ctx.Cfg : PlanningConfig.FromDict(planningDict, ctx.Units, notes);
            var s = new CampaignSession(ctx.Units, ctx.Rules, cfg, ctx.Arena, seed, false,
                -1.0, -1.0, ctx.TuningDict, ctx.Statuses, null, null, null, -1.0);
            s.BeginPlanning();
            return s;
        }

        private static CardInstance FindDef(List<CardInstance> hand, string defId) =>
            hand.FirstOrDefault(c => string.Equals(c.DefId, defId, StringComparison.Ordinal));

        private static IDictionary<string, object> FindLevelRow(IDictionary<string, object> levelsDict, string id)
        {
            List<object> list = JVal.List(levelsDict, "levels");
            if (list == null) return null;
            foreach (object o in list)
            {
                IDictionary<string, object> d = JVal.AsDict(o);
                if (d != null && JVal.Str(d, "id", "") == id) return d;
            }
            return null;
        }

        private static void Safe(CheckReport report, string tag, Action action)
        {
            try { action(); }
            catch (Exception ex)
            {
                string where = "";
                foreach (string line in (ex.StackTrace ?? "").Split('\n'))
                    if (line.Contains("CampReforge07Checks.cs")) { where = line.Trim(); break; }
                report.Expect(false, $"[{tag}] 检查执行异常（真实代码抛错）", ex.GetType().Name + ": " + ex.Message + " @ " + where);
            }
        }
    }
}
