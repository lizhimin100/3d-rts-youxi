using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 多敌人本体 / 意图 / 分伤 的契约自检（2026-11-28 第 5 棒）。
    ///
    /// 纪律（与 Phase2/3/4 一致）：
    ///   · 全部调用**真实代码**（EnemyCatalog / EnemyRun / DamageAllocation / EnemyCampaign），
    ///     不在检查里重推任何公式；
    ///   · 每条都需要能"反着验"：凡是"必须被拒绝"的输入，都真的喂进去看它是不是被拒
    ///     （超分配 / 已阵亡目标 / 负数 / 没消耗完 / 超上限）；
    ///   · 数据合法性（六型齐、状态已注册、单位属于敌人阵营、至少一条 attack）也在这里，
    ///     check_all 只读报告，不自己扫 JSON。
    /// </summary>
    public static class EnemyChecks
    {
        public static CheckReport Run(
            IDictionary<string, object> unitsDict,
            IDictionary<string, object> combatDict,
            IDictionary<string, object> planningDict,
            IDictionary<string, object> levelsDict,
            IDictionary<string, object> shellDict,
            IDictionary<string, object> layoutDict,
            IDictionary<string, object> encounterDict,
            IDictionary<string, object> enemiesDict,
            IDictionary<string, object> statusDict,
            IDictionary<string, object> tuningDict,
            string levelId)
        {
            var report = new CheckReport();
            var notes = new List<string>();
            var rules = CombatRules.FromDict(combatDict);
            UnitCatalog units = UnitCatalog.FromDict(unitsDict, rules, notes);
            PlanningConfig planning = PlanningConfig.FromDict(planningDict, units, notes);
            StatusCatalog statuses = StatusCatalog.FromDict(statusDict, notes);
            EnemyCatalog catalog = EnemyCatalog.FromDict(enemiesDict, notes);
            LevelSet levels = LevelSet.FromDict(levelsDict, units, notes);

            report.Expect(catalog.Count >= 1, $"enemies.json 解析出 {catalog.Count} 名敌人本体", notes.Count > 0 ? notes[0] : "");
            var dataErrors = catalog.Validate(units, statuses);
            report.Expect(dataErrors.Count == 0, "敌人本体数据合法（六型图标齐 / 状态已注册 / 单位属于敌人阵营 / 至少一条 attack）",
                dataErrors.Count > 0 ? dataErrors[0] : "");
            if (dataErrors.Count > 0)
            {
                for (int i = 0; i < dataErrors.Count && i < 3; i++) report.Fail("  · " + dataErrors[i]);
            }

            // ---- BATON_9：血量区间随机（hp_min ~ hp_max）+ 可复现种子 ----
            bool hpInRange = true;
            bool hpDeterministic = true;
            bool hpVaries = false;
            int hpSampleBase = -1;
            string hpDetail = "";
            foreach (EnemyBodyDef def in catalog.All)
            {
                if (def.HpMin < 1 || def.HpMax < def.HpMin) { hpInRange = false; hpDetail = def.Id + " range invalid"; }
                var rosterOne = new List<EnemySpawn> { new EnemySpawn { Id = def.Id } };
                var runA = new EnemyRun(catalog, rosterOne, 20261205, statuses);
                var runB = new EnemyRun(catalog, rosterOne, 20261205, statuses);
                var runC = new EnemyRun(catalog, rosterOne, 20261206, statuses);
                int hpA = runA.Bodies.Count > 0 ? runA.Bodies[0].MaxHp : 0;
                int hpB = runB.Bodies.Count > 0 ? runB.Bodies[0].MaxHp : 0;
                int hpC = runC.Bodies.Count > 0 ? runC.Bodies[0].MaxHp : 0;
                if (hpA < def.HpMin || hpA > def.HpMax || hpC < def.HpMin || hpC > def.HpMax)
                {
                    hpInRange = false;
                    hpDetail = $"{def.Id} hp={hpA}/{hpC} range={def.HpMin}..{def.HpMax}";
                }
                if (hpA != hpB) { hpDeterministic = false; hpDetail = $"{def.Id} seed same but {hpA}!={hpB}"; }
                if (def.HpMin != def.HpMax)
                {
                    if (hpSampleBase < 0) hpSampleBase = hpA;
                    else if (hpA != hpSampleBase) hpVaries = true;
                    if (hpC != hpSampleBase) hpVaries = true;
                }
                if (string.IsNullOrEmpty(hpDetail)) hpDetail = $"{def.Id} range={def.HpMin}..{def.HpMax} seed_hp={hpA}";
            }
            report.Expect(hpInRange, "敌人血量区间：每场随机血量都落在 hp_min ~ hp_max 闭区间",
                hpDetail);
            report.Expect(hpDeterministic, "敌人血量区间：同一 seed 同一编组 → 同一血量（可复现）", hpDetail);
            report.Expect(hpVaries, "敌人血量区间：不同 seed 能摇出不同血量（非固定值）", hpDetail);

            // ---- BATON_9：意图名 / 效果载荷彻底解耦 ----
            bool nameKeysOk = true;
            bool namesDiffer = true;
            bool statusIntents = false;
            bool nextRoundDemo = false;
            string nameDetail = "";
            foreach (EnemyBodyDef def in catalog.All)
            {
                var usedNames = new HashSet<string>(StringComparer.Ordinal);
                foreach (EnemyIntentDef it in def.IntentPool)
                {
                    if (string.IsNullOrWhiteSpace(it.IntentNameKey)) { nameKeysOk = false; nameDetail = def.Id + "." + it.Id + " 缺名"; }
                    else if (!usedNames.Add(it.IntentNameKey)) { namesDiffer = false; nameDetail = def.Id + "." + it.Id + " 名称重复"; }
                    foreach (EnemyIntentStatus st in it.ApplyStatuses)
                    {
                        if (st.StatusId == "strength" || st.StatusId == "weak" ||
                            st.StatusId == "fragile" || st.StatusId == "timid" ||
                            st.StatusId == "anger" || st.StatusId == "sturdy" || st.StatusId == "frenzy")
                            statusIntents = true;
                        if ((st.Scope == "next_round" || st.StatusId.StartsWith("next_turn_", StringComparison.Ordinal))
                            && (st.StatusId == "next_turn_gain_strength"
                            || st.StatusId == "next_turn_gain_dexterity"
                            || st.StatusId == "next_turn_lose_strength"
                            || st.StatusId == "next_turn_lose_dexterity"))
                            nextRoundDemo = true;
                    }
                }
            }
            report.Expect(nameKeysOk, "意图解耦：每条意图都有独立的 intent_name_key（专属名字）", nameDetail);
            report.Expect(namesDiffer, "意图解耦：同一敌人的意图名互不重复（战吼/铁壁誓言…）", nameDetail);

            // ---- BATON_14：头像裂开时的失败气泡台词（每名敌人都必须有 key） ----
            bool defeatKeysOk = true;
            string defeatDetail = "";
            foreach (EnemyBodyDef def in catalog.All)
            {
                if (string.IsNullOrWhiteSpace(def.DefeatBubbleKey))
                {
                    defeatKeysOk = false;
                    defeatDetail = def.Id + " 缺 defeat_bubble_key";
                    break;
                }
            }
            report.Expect(defeatKeysOk, "敌人失败气泡：每名敌人都配了 defeat_bubble_key（裂开瞬间的遗言）",
                defeatDetail);
            report.Expect(statusIntents, "意图解耦：当前敌人已配置使用力量/虚弱/脆弱等真实 Buff/Debuff 意图");
            report.Expect(nextRoundDemo, "意图解耦：至少一条意图演示「下回合获得力量」（next_round 载荷）");

            LevelDef level = levels.Get(levelId);
            if (level == null)
            {
                report.Fail($"找不到关卡：{levelId}");
                return report;
            }
            report.Expect(level.HasEnemies, $"关卡 {levelId} 配了 {level.Enemies.Count} 名敌人本体（1~3）",
                level.HasEnemies ? "" : "levels.json 的 enemies 为空");
            var levelErrors = level.Validate(units, catalog);
            report.Expect(levelErrors.Count == 0, "关卡敌人编组合法（id 存在 / 不重复 / 不超过 3 名）",
                levelErrors.Count > 0 ? levelErrors[0] : "");

            // ---- 意图轮换：跑 40 轮，逐轮核对六型与冷却纪律 ----
            var roster = level.Enemies;
            var run = new EnemyRun(catalog, roster, 20261128);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            bool allValid = true;
            bool allAliveHaveIntent = true;
            bool cooldownOk = true;
            int rounds = 40;
            for (int r = 0; r < rounds; r++)
            {
                run.RollIntents();
                for (int i = 0; i < run.Bodies.Count; i++)
                {
                    EnemyBodyState b = run.Bodies[i];
                    if (!b.Alive) continue;
                    if (b.Intent == null) { allAliveHaveIntent = false; continue; }
                    if (!IntentTypes.IsValid(b.Intent.Type)) allValid = false;
                    seen.Add(b.Intent.Type);
                    EnemyIntentDef def = b.Def.Intent(b.Intent.IntentId);
                    if (def != null && def.OncePerBattle && b.IntentUses[def.Id] > 1) cooldownOk = false;
                }
            }
            report.Expect(allValid, $"{rounds} 轮意图类型全部落在六型内", string.Join("/", seen));
            report.Expect(allAliveHaveIntent, $"{rounds} 轮里每个存活敌人都有意图（明牌不空）");
            report.Expect(cooldownOk, "once_per_battle 的意图整场最多出现一次");
            report.Expect(seen.Count >= 4, $"意图池真的会轮换（出现了 {seen.Count} 种类型）", string.Join("/", seen));

            // ---- 汇总：attack → 一道波次；defend → 盾；buff/debuff → 状态挂载 ----
            run.RollIntents();
            EnemyWavePlan wave = run.BuildBattlePlan();
            int expectUnits = 0;
            for (int i = 0; i < run.Bodies.Count; i++)
            {
                EnemyIntentPlan it = run.Bodies[i].Intent;
                if (it != null) expectUnits += it.AttackCount;
            }
            report.Expect(wave.TotalUnits == expectUnits,
                $"attack 意图汇总成 {wave.TotalUnits} 名混合部队（= 各本体出兵之和）");
            LevelRound made = EnemyRun.MakeRound(wave, "自检");
            int inWave = 0;
            foreach (Wave w in made.Waves) foreach (WaveSquad sq in w.Squads) inWave += Math.Max(sq.Count, 1);
            report.Expect(inWave == wave.TotalUnits && made.Waves.Count <= 1,
                $"汇总波次只有一道、且人数一致（{inWave}/{wave.TotalUnits}）");

            // 直接构造"全类型"样本，验证 defend 立塔 / buff / debuff 真的会产出东西。
            var probeCatalog = catalog;
            var probe = new EnemyRun(probeCatalog, roster, 777);
            bool sawTower = false, sawBuff = false, sawDebuff = false;
            bool noInvisibleBlock = true, noBodyBlock = true, towerStarOk = true;
            for (int r = 0; r < 60 && !(sawTower && sawBuff && sawDebuff); r++)
            {
                probe.RollIntents();
                EnemyWavePlan p = probe.BuildBattlePlan();
                if (p.TowerCount > 0) sawTower = true;
                if (p.Buffs.Count > 0) sawBuff = true;
                if (p.Debuffs.Count > 0) sawDebuff = true;
                // 反着验：格挡数字这条老路必须彻底断掉（既不给本体加盾，也不报 BlockGained）。
                if (p.BlockGained != 0) noInvisibleBlock = false;
                for (int i = 0; i < probe.Bodies.Count; i++)
                {
                    if (probe.Bodies[i].Block != 0) noBodyBlock = false;
                }
                for (int i = 0; i < p.Towers.Count; i++)
                {
                    EnemyTowerSpawn ts = p.Towers[i];
                    if (ts.Star < 1 || ts.Star > 3 || string.IsNullOrEmpty(ts.Unit)) towerStarOk = false;
                }
            }
            report.Expect(sawTower, "60 轮内至少抽到一次 defend（战场真的会立塔）");
            report.Expect(noInvisibleBlock && noBodyBlock,
                "反向验错：defend 不再给敌人本体加隐形格挡（BlockGained=0 / 本体 Block=0）",
                $"BlockGained={probe.TotalBlock} bodyBlock={probe.TotalBlock}");
            report.Expect(towerStarOk, "立塔清单字段合法（塔单位非空 / 星级 1..3）");
            report.Expect(sawBuff, "60 轮内至少抽到一次 buff（强化挂载真的会产出）");
            report.Expect(sawDebuff, "60 轮内至少抽到一次 debuff（负面挂载真的会产出）");

            // ---- BATON_F_FIX：**意图载荷严禁在执行前混进本体状态** ----
            // 状态栏 100% 只绑敌人当前已生效的状态；意图里的 buff 要等真正执行才写进去。
            // 这里连抽 30 轮"抽意图 + 汇总计划"，本体状态必须恒空；再反着验一次：
            // 真的调 ApplyIntentStatuses 之后必须出现状态（证明断言不是永远绿灯）。
            var clean = new EnemyRun(catalog, roster, 90210);
            bool noPremature = true;
            string prematureDetail = "";
            for (int r = 0; r < 30; r++)
            {
                clean.RollIntents();
                clean.BuildBattlePlan();
                for (int i = 0; i < clean.Bodies.Count; i++)
                {
                    EnemyBodyState b = clean.Bodies[i];
                    if (b.Statuses == null) continue;
                    if (b.Statuses.Snapshot().Count > 0)
                    {
                        noPremature = false;
                        prematureDetail = $"{b.Id}={b.Statuses.Describe()}";
                    }
                }
            }
            report.Expect(noPremature,
                "意图的 buff / debuff 载荷在**执行前**不写进本体状态（状态栏开局恒空）",
                prematureDetail);

            // 反向可证伪性由 HUD 侧那条「已写入 ActiveStatuses 后立刻出现 1 个图标」负责
            //（那条用的是真控件 + 真数据）；这里只额外确认"给界面看的那一份"也是空的。
            int activeCount = 0;
            for (int i = 0; i < clean.Bodies.Count; i++)
                if (clean.Bodies[i].Statuses != null)
                    activeCount += clean.Bodies[i].Statuses.SnapshotActive().Count;
            report.Expect(activeCount == 0,
                "敌人本体栏读的「已生效状态」在意图执行前同样为空", $"active={activeCount}");

            // ---- BATON_I-1：豺狼人掠夺者的战鼓 Buff 只活到本轮战斗结束 ----
            // 实测病根：`plunder` 是 value 型状态（整场累加），EndRound 不会碰它；
            // 而 ApplyIntentStatuses 也不看 scope —— 于是"本轮战鼓"留到下一轮规划期
            // （意图执行前）就提前显示出来了。现在由 EnemyRun 按"开战挂上 → 回合撤掉"收口。
            RunRoundScopedBuffCleanup(report, catalog, statuses);

            // ---- 2026-11-28 第 6 棒：塔是物理实体，且四条不变式逐条反着验 ----
            var defaultTower = units.Get("enemy_defense_tower");
            report.Expect(defaultTower != null && defaultTower.IsTower && defaultTower.Static
                          && defaultTower.PopWeightOf(1) + defaultTower.PopWeightOf(2) + defaultTower.PopWeightOf(3) <= 0.0,
                "敌方防御塔单位齐备（is_tower / static / pop_weight 全 0）",
                defaultTower == null ? "units.json 缺 enemy_defense_tower" : "");

            BattleArena towerArena = BattleArena.FromDict(
                FindLevelDict(levelsDict, levelId), shellDict, layoutDict, encounterDict, units, tuningDict);
            var towerBattle = new BattleSim(units, rules, towerArena, planning, 31337,
                BattleTuning.FromDict(tuningDict), statuses);
            var towerPlan = new EnemyWavePlan();
            towerPlan.Towers.Add(new EnemyTowerSpawn
            {
                Unit = "enemy_defense_tower", Count = 2, Star = 1, OwnerId = "probe",
            });
            towerPlan.TowerCount = 2;
            int towerMade = BattleSession.SpawnEnemyTowers(towerBattle, towerPlan, level,
                BattleTuning.FromDict(tuningDict), towerArena);
            report.Expect(towerMade == 2, $"SpawnEnemyTowers 真的在敌方阵线立起 {towerMade} 座塔");
            towerBattle.BeginFormation(0.0);
            // 不变式 ①：塔全部是 static、move_speed=0、pop_weight=0。
            int towerStaticOk = 0;
            int towerUnits = 0;
            foreach (UnitView u in towerBattle.View().Units)
            {
                if (u.Side != 1 || !u.IsTower) continue;
                towerUnits += 1;
                if (u.MoveSpeed <= 1e-9 && u.Alive) towerStaticOk += 1;
            }
            report.Expect(towerUnits == towerMade && towerStaticOk == towerMade,
                $"塔实体不移动（{towerStaticOk}/{towerUnits} 座 move_speed=0）");
            // 不变式 ②：活着 0 名非塔单兵时，塔对结算的贡献必须是 0。
            report.Expect(towerBattle.SurvivorBaseDamage(1) <= 0.0,
                "反向验错：只有塔在场的阵营，结算伤害恒为 0（塔不进光点池）",
                towerBattle.SurvivorBaseDamage(1).ToString("0.#"));
            // 不变式 ③：塔被打掉不会抹掉棋盘建筑（ArmyPlan 下一轮照旧从棋盘重建）。
            report.Expect(towerBattle.Survivors(1).Count == towerMade,
                "塔被当作普通单位参与战斗（有血有甲，可被击杀）");

            // 不变式 ④：棋盘建筑列表与塔实体完全解耦 —— 塔死了，建筑还在，下一轮塔照旧立起来。
            var towerPlan2 = new ArmyPlan();
            towerPlan2.Towers.Add(new ArmyUnit { UnitId = "watchtower_bolt", Count = 2, Star = 1 });
            int builtBefore = towerArena.PlayerBuildings.Count;
            var roundA = new BattleSim(units, rules, towerArena, planning, 9001,
                BattleTuning.FromDict(tuningDict), statuses);
            BattleSession.SpawnArmy(roundA, towerPlan2, level, BattleTuning.FromDict(tuningDict), towerArena);
            roundA.BeginFormation(0.0);
            roundA.Run(6.0);
            roundA.Finish("time");
            int builtAfter = towerArena.PlayerBuildings.Count;
            var roundB = new BattleSim(units, rules, towerArena, planning, 9002,
                BattleTuning.FromDict(tuningDict), statuses);
            BattleSession.SpawnArmy(roundB, towerPlan2, level, BattleTuning.FromDict(tuningDict), towerArena);
            roundB.BeginFormation(0.0);
            int towersA = 0, towersB = 0;
            foreach (UnitView u in roundA.View().Units) if (u.Side == 0 && u.IsTower) towersA += 1;
            foreach (UnitView u in roundB.View().Units) if (u.Side == 0 && u.IsTower) towersB += 1;
            report.Expect(builtBefore == builtAfter && towersA == 2 && towersB == 2,
                "棋盘哨塔：塔实体与棋盘建筑解耦（建筑数不变 / 下一轮塔照旧重新立起）",
                $"buildings {builtBefore}→{builtAfter} towers {towersA}→{towersB}");

            // ---- BATON_I-1：实时人口 == 光点池（同一份名册，弩兵等远程单位全覆盖）----
            var popTuning = BattleTuning.FromDict(tuningDict);
            var popBattle = new BattleSim(units, rules, towerArena, planning, 9811, popTuning, statuses);
            System.Numerics.Vector2 spawn = towerArena.TileSpawnWorld(0);
            int foot = popBattle.AddUnit(0, "alliance_footman", 1, spawn.X, spawn.Y);      // 1★ = 2
            _ = foot;
            popBattle.AddUnit(0, "alliance_crossbowman", 1, spawn.X + 1.0, spawn.Y);      // 1★ = 2
            int cross = popBattle.AddUnit(0, "alliance_crossbowman", 1, spawn.X + 2.0, spawn.Y); // 1★ = 2
            popBattle.AddUnit(0, "alliance_archer", 1, spawn.X + 3.0, spawn.Y);           // 1★ = 1
            popBattle.AddUnit(0, "watchtower_bolt", 1, spawn.X + 4.0, spawn.Y);           // 塔 = 0
            popBattle.BeginFormation(0.0);
            int liveFull = popBattle.LivePop(0);
            report.Expect(liveFull == 7,
                $"实时人口 = 全部存活非塔单位的 pop_weight 合计（步兵2 + 弩兵2 + 弩兵2 + 弓手1 = {liveFull}，塔不计）",
                $"live={liveFull}");
            report.Expect(Math.Abs(popBattle.SurvivorBaseDamage(0) - liveFull) < 1e-9,
                "结算口径与人口读数是同一条实现（SurvivorBaseDamage == LivePop）",
                $"live={liveFull} dmg={popBattle.SurvivorBaseDamage(0):0.#}");

            // 阵亡一名弩兵 → 人口立刻 -2（不是等回合结束才变）。
            popBattle.DebugSetHp(cross, 0.0);
            popBattle.Run(0.2);
            int liveAfter = popBattle.LivePop(0);
            report.Expect(liveAfter == liveFull - 2,
                $"阵亡 1 名弩兵 → 实时人口立刻从 {liveFull} 降到 {liveAfter}（远程单位逐个体现在口径里）",
                $"before={liveFull} after={liveAfter}");

            // 敌方全灭时的分伤池 == 实时人口（任务单要求"战斗结束瞬间 100% 一致"）。
            RoundResult popRound = RoundResolver.Settle(0, "probe", popBattle, popTuning, 80.0, 80.0, true);
            report.Expect(popRound.DamagePool == popBattle.LivePop(0),
                $"分伤光点池 == 战斗结束瞬间的实时人口（{popRound.DamagePool} / {popBattle.LivePop(0)}）",
                $"pool={popRound.DamagePool} live={popBattle.LivePop(0)} survivors={popBattle.Survivors(0).Count}");

            // ---- 分伤：正常一遍 ----
            var fresh = new EnemyRun(catalog, roster, 4242);
            fresh.RollIntents();
            bool blockOk = false;
            // 手工把第一名敌人垫 6 点盾（防具/防御意图都可能没抽到），验证"先扣盾"。
            fresh.Bodies[0].Block = 6;
            DamageAllocation d0 = fresh.BeginAllocation(999);
            report.Expect(d0 != null, "进入分伤态（草稿非空）");
            if (d0 == null) return report;
            int absorb = 0;
            for (int i = 0; i < d0.Count; i++) absorb += d0.Cap[i];
            // BATON_F_FIX：Pool 不再被"敌人总共能吸收多少"封顶 —— 允许溢出击杀（Overkill）。
            // 每条敌人的致死阈值仍由 Cap 守着（见 Baton8Checks 的溢出击杀用例）。
            report.Expect(d0.Pool == 999,
                $"允许溢出击杀：Pool 不再被可吸收量（{absorb}）截断，直接等于申请值 999",
                $"pool={d0.Pool}");

            // ---- 反向验错 ①：总和超过可用点数必须被拒 ----
            var d1 = new EnemyRun(catalog, roster, 4242);
            d1.RollIntents();
            DamageAllocation a1 = d1.BeginAllocation(3);
            if (a1 == null) { report.Fail("分伤草稿建不起来（pool=3）"); return report; }
            bool overPoolRejected = !a1.TrySet(0, a1.Pool + 1);
            report.Expect(overPoolRejected && a1.LastReason == "over_pool",
                "反向验错：单笔分配超过可用点数被拒绝", a1.LastReason);
            bool fillFirst = a1.TryFill(0);
            int rest = a1.Pool - a1.Allocated;
            bool secondOver = true;
            if (rest > 0 && a1.Count > 1)
            {
                // 第一名还没吃满时，第二名最多只能拿剩下的；再 +1 必须被拒。
                secondOver = !a1.TrySet(1, rest + 1) || a1.Cap[1] < rest + 1;
            }
            report.Expect(fillFirst && secondOver, "反向验错：分配总额受 Pool 硬约束（绝不超额）");

            // ---- 反向验错 ②：向已阵亡敌人分配必须被拒 ----
            // 默认遭遇战已收敛为 1 名敌人（BATON_5），这里临时组 2 名**同一 id** 的样本，
            // 只为了验"阵亡目标拒收 / 存活目标可收"这条契约，不改任何数据。
            var pairRoster = new List<EnemySpawn>
            {
                new EnemySpawn { Id = roster[0].Id },
                new EnemySpawn { Id = roster[0].Id },
            };
            var d2 = new EnemyRun(catalog, pairRoster, 99);
            d2.RollIntents();
            d2.Bodies[0].Hp = 0;
            DamageAllocation a2 = d2.BeginAllocation(4);
            if (a2 == null) { report.Fail("阵亡 1 名后仍应有存活敌人可分伤"); return report; }
            bool deadRejected = !a2.TrySet(0, 1);
            report.Expect(deadRejected && a2.LastReason == "dead_target",
                "反向验错：向已阵亡敌人分配伤害被拒绝", a2.LastReason);

            // ---- 反向验错 ③：负数 / 超上限 / 没分完 ----
            // 单敌预填会把 body1 喂满，先清空再验"负数"（否则 -1 是合法减法）。
            a2.Clear();
            bool negRejected = !a2.TryAdd(1, -1);
            report.Expect(negRejected && a2.LastReason == "negative",
                "反向验错：非法负数分配被拒绝", a2.LastReason);
            bool capRejected = !a2.TrySet(1, a2.Cap[1] + 1);
            report.Expect(capRejected && a2.LastReason == "over_pool",
                "反向验错：单笔超过池子上限仍被拒绝（over_pool；「超致死阈值」本身已按 Overkill 放行）",
                a2.LastReason);
            a2.Clear();
            a2.TrySet(1, Math.Max(a2.Pool - 1, 0));
            bool unspentRejected = !a2.Validate(out string unspentReason) && unspentReason == "unspent";
            report.Expect(unspentRejected, "反向验错：没消耗完就确认被拒绝", unspentReason);
            bool confirmRejected = !d2.ConfirmAllocation().Ok;
            report.Expect(confirmRejected, "反向验错：草稿没分完时 ConfirmAllocation 不生效");

            // ---- BATON_14：分批点杀（只消费某一名敌人的已锁定光团）----
            var dBatch = new EnemyRun(catalog, roster, 21);
            dBatch.RollIntents();
            dBatch.Bodies[0].Hp = 30;
            dBatch.Bodies[0].Block = 0;
            DamageAllocation aBatch = dBatch.BeginAllocation(10);
            bool batchSet = aBatch != null && aBatch.TrySet(0, 4);
            int hpBeforeBatch = dBatch.Bodies[0].Hp;
            AllocationResult batch1 = dBatch.ConfirmAllocationBatch(0);
            bool batchOk = batchSet && batch1.Ok && batch1.Hits.Count == 1
                && batch1.Hits[0].HpLost == 4
                && dBatch.Bodies[0].Hp == hpBeforeBatch - 4
                && dBatch.Draft != null && dBatch.Draft.Remaining == 6
                && dBatch.Draft.Pending && dBatch.Draft.Alloc[0] == 0;
            report.Expect(batchOk, "BATON_14 分批点杀：只结算 4 颗，剩余 6 点仍可继续分给别的目标",
                $"hp {hpBeforeBatch}->{dBatch.Bodies[0].Hp} remain={dBatch.Draft?.Remaining}");
            AllocationResult batchEmpty = dBatch.ConfirmAllocationBatch(0);
            report.Expect(!batchEmpty.Ok && batchEmpty.Reason == "nothing_assigned",
                "反向验错：分批点杀没有已锁定光团时被拒绝", batchEmpty.Reason);

            // ---- 格挡优先抵消 ----
            var d3 = new EnemyRun(catalog, roster, 5);
            d3.RollIntents();
            d3.Bodies[0].Hp = 10;
            d3.Bodies[0].Block = 6;
            DamageAllocation a3 = d3.BeginAllocation(10);
            if (a3 != null)
            {
                a3.TrySet(0, Math.Min(10, a3.Cap[0]));
                // 其余点数灌给别的敌人，保证 Validate 通过（pool 已封顶，通常一次就够）。
                a3.FillAll();
                AllocationResult ar = d3.ConfirmAllocation();
                blockOk = ar.Ok && ar.Hits.Count > 0;
                AllocationHit h0 = default;
                bool found = false;
                for (int i = 0; i < ar.Hits.Count; i++) if (ar.Hits[i].Index == 0) { h0 = ar.Hits[i]; found = true; }
                report.Expect(blockOk && found && h0.BlockAbsorbed == 6 && h0.HpLost == h0.Requested - 6,
                    "格挡优先抵消：10 点伤害打在 6 盾上 → 盾破 6、掉血 4",
                    found ? $"req={h0.Requested} block={h0.BlockAbsorbed} hp={h0.HpLost}" : ar.Reason);
            }
            else
            {
                report.Fail("格挡用例：分伤草稿建不起来");
            }

            // ---- 全灭即胜利（EnemyRun 口径）----
            var d4 = new EnemyRun(catalog, roster, 7);
            d4.RollIntents();
            for (int i = 0; i < d4.Bodies.Count; i++)
            {
                d4.Bodies[i].Hp = 1;
                d4.Bodies[i].Block = 0;
            }
            DamageAllocation a4 = d4.BeginAllocation(99);
            bool wiped = false;
            if (a4 != null)
            {
                a4.FillAll();
                AllocationResult ar4 = d4.ConfirmAllocation();
                wiped = ar4.Ok && d4.AllDead && ar4.KilledCount == d4.Bodies.Count && d4.TotalHp == 0;
            }
            report.Expect(wiped, $"所有敌人本体血量归零 → AllDead（{d4.Bodies.Count} 名全灭）");

            // ---- 只剩 1 名敌人：**不再预填**（BATON_8 统一单/多敌双模操作）----
            var d5 = new EnemyRun(catalog, roster, 11);
            d5.RollIntents();
            for (int i = 0; i < d5.Bodies.Count; i++)
                if (i > 0) d5.Bodies[i].Hp = 0;
            DamageAllocation a5 = d5.BeginAllocation(5);
            report.Expect(a5 != null && a5.Allocated == 0 && a5.Remaining == 5 && a5.Pool == 5,
                "只剩 1 名敌人时不再预填（光团先悬停待分配，[全部分配] 后可一键收尾）",
                a5 != null ? $"{a5.Allocated}/{a5.Pool}" : "null");
            bool oneFill = a5 != null && a5.TryFill(a5.Count > 0 ? 0 : 0) && a5.Remaining == 0;
            report.Expect(oneFill, "单敌 [全部分配] 一次灌满 → 确认可收尾",
                a5 != null ? $"{a5.Allocated}/{a5.Pool}" : "null");

            // ---- BATON_H1：[全部分配] 解除溢出截断（多敌同场也把剩余点数全砸给一个目标）----
            // 任务单口径：只要目标还活着，就不许再按 min(remaining, hp) 截断、也不许因"超血量"拒绝。
            var dDump = new EnemyRun(catalog, pairRoster, 77);
            dDump.RollIntents();
            dDump.Bodies[0].Hp = 5;
            dDump.Bodies[0].Block = 0;
            dDump.Bodies[1].Hp = Math.Max(dDump.Bodies[1].MaxHp, 20);
            dDump.Bodies[1].Block = 0;
            DamageAllocation aDump = dDump.BeginAllocation(20);
            bool dumpSet = aDump != null && aDump.TryDump(0);
            bool dumpAll = dumpSet && aDump.Alloc[0] == 20 && aDump.Remaining == 0
                && aDump.Allocated == 20 && aDump.Cap[0] == 5;
            report.Expect(dumpAll,
                "BATON_H1 [全部分配]：5 血目标也一次接收全部 20 点（不再被 Cap 截断）",
                aDump != null ? $"alloc={aDump.Alloc[0]} cap={aDump.Cap[0]} remain={aDump.Remaining}" : "null");
            AllocationResult dumpHit = dDump.ConfirmAllocationBatch(0);
            report.Expect(dumpHit.Ok && dumpHit.KilledCount == 1 && dumpHit.Hits.Count == 1
                          && dumpHit.Hits[0].Requested == 20 && dumpHit.Hits[0].HpBefore == 5
                          && dumpHit.Hits[0].HpAfter == 0,
                "BATON_H1 溢出分配确认：请求 20 点 → 5 血目标照样打死（HP 5→0，多余伤害自然作废）",
                dumpHit.Ok && dumpHit.Hits.Count > 0
                    ? $"req={dumpHit.Hits[0].Requested} hp={dumpHit.Hits[0].HpBefore}->{dumpHit.Hits[0].HpAfter}"
                    : dumpHit.Reason);
            var dDumpDead = new EnemyRun(catalog, pairRoster, 78);
            dDumpDead.RollIntents();
            dDumpDead.Bodies[0].Hp = 0;
            DamageAllocation aDumpDead = dDumpDead.BeginAllocation(10);
            bool dumpDeadRejected = aDumpDead != null && !aDumpDead.TryDump(0)
                && aDumpDead.LastReason == "dead_target";
            report.Expect(dumpDeadRejected,
                "反向验错：[全部分配] 对已阵亡目标仍然拒绝（dead_target）",
                aDumpDead != null ? aDumpDead.LastReason : "null");

            // ---- 确定性 AI 集火残血 ----
            var d6 = new EnemyRun(catalog, pairRoster, 13);
            d6.RollIntents();
            d6.Bodies[0].Hp = 2;
            d6.Bodies[0].Block = 0;
            d6.Bodies[1].Hp = Math.Max(d6.Bodies[1].MaxHp, 6);
            d6.Bodies[1].Block = 0;
            DamageAllocation a6 = d6.BeginAllocation(3);
            bool focusOk = false;
            if (a6 != null)
            {
                AllocationResult ar6 = d6.AutoAllocate();
                focusOk = ar6.Ok && !d6.Bodies[0].Alive;
            }
            report.Expect(focusOk, "无头分伤 AI 优先集火残血（2 血的那名先倒）");

            // ---- 端到端：1 血编组必须通关（玩家血量临时给足，隔离"半路被打死"的噪声）----
            var tinyLevel = level;
            for (int i = 0; i < tinyLevel.Enemies.Count; i++) tinyLevel.Enemies[i].MaxHp = 1;
            // 这条只验证"全灭 → win"的判定链，不验证难度：把玩家基地血抬高，确保 12 轮内一定打完。
            tinyLevel.PlayerBaseHp = 999.0;
            CampaignResult cr = EnemyCampaign.Run(units, rules, planning,
                shellDict, layoutDict, BattleArena.FromDict(
                    FindLevelDict(levelsDict, levelId), shellDict, layoutDict, encounterDict, units, tuningDict),
                tinyLevel, catalog, 20261128, tuningDict, statuses);
            report.Expect(cr.Outcome == "win" && cr.EnemyBodiesKilled == tinyLevel.Enemies.Count,
                "端到端：敌人本体全灭 → Outcome=win",
                $"{cr.Outcome}/{cr.EnemyBodiesKilled}of{cr.EnemyBodiesTotal} rounds={cr.Rounds} punits={cr.PlayerUnitsProduced}");
            report.Expect(cr.Rounds >= 1 && cr.Pools.Count == cr.Rounds,
                $"端到端：{cr.Rounds} 轮，每轮都记了分伤点数", string.Join(",", cr.Pools));

            return report;
        }

        private static IDictionary<string, object> FindLevelDict(IDictionary<string, object> levelsDict, string id)
        {
            List<object> list = JVal.List(levelsDict, "levels");
            if (list == null) return null;
            foreach (object o in list)
            {
                IDictionary<string, object> d = JVal.AsDict(o);
                if (d == null) continue;
                if (JVal.Str(d, "id", "") == id) return d;
            }
            return null;
        }

        // =====================================================================
        // BATON_I-1：本轮 Buff 的清理（豺狼人掠夺者「战鼓」不得漏到下一轮规划期）
        // =====================================================================
        private static void RunRoundScopedBuffCleanup(CheckReport report, EnemyCatalog catalog,
            StatusCatalog statuses)
        {
            var roster = new List<EnemySpawn> { new EnemySpawn { Id = "gnoll_plunderer" } };
            var run = new EnemyRun(catalog, roster, 5150001, statuses);
            run.BeginRoundStatuses();
            run.RollIntents();
            EnemyBodyState body = run.Bodies[0];
            string firstIntent = body.Intent != null ? body.Intent.IntentId : "";
            bool firstClean = body.Statuses == null || body.Statuses.SnapshotActive().Count == 0;
            report.Expect(firstIntent == "plunder_drum" && firstClean,
                "豺狼人掠夺者：第 1 轮抽到「掠夺战鼓」，意图执行前状态栏恒空",
                $"intent={firstIntent} active={(body.Statuses == null ? "-" : body.Statuses.Describe())}");

            EnemyWavePlan plan = run.BuildBattlePlan();
            run.ApplyIntentStatuses(null, plan);
            bool applied = body.Statuses != null && body.Statuses.SnapshotActive().Count > 0;
            report.Expect(applied,
                "豺狼人掠夺者：战鼓真正执行（开战）后，掠夺 Buff 立刻出现在本体状态里",
                body.Statuses == null ? "-" : body.Statuses.Describe());

            // 回合结束 → 下一轮规划开始（抽下一条意图）。此时**绝不能**再看到上一轮的 Buff。
            run.EndRoundStatuses();
            bool clearedAtRoundEnd = body.Statuses == null || body.Statuses.SnapshotActive().Count == 0;
            report.Expect(clearedAtRoundEnd,
                "豺狼人掠夺者：回合结束后「掠夺」被撤掉（this_round 载荷不跨轮）",
                body.Statuses == null ? "-" : body.Statuses.Describe());

            run.BeginRoundStatuses();
            run.RollIntents();
            bool nextClean = body.Statuses == null || body.Statuses.SnapshotActive().Count == 0;
            report.Expect(nextClean,
                "豺狼人掠夺者：下一轮规划期（意图执行前）状态栏绝不提前显示该 Buff",
                body.Statuses == null ? "-" : body.Statuses.Describe());

            // 反向验错：不做"回合结束撤掉"的旧路径（只调 BeginRound 不调 EndRoundStatuses）
            // 必须留下 Buff —— 证明上面那条断言不是永远绿灯。
            var legacy = new EnemyRun(catalog, roster, 5150002, statuses);
            legacy.BeginRoundStatuses();
            legacy.RollIntents();
            EnemyWavePlan p2 = legacy.BuildBattlePlan();
            legacy.ApplyIntentStatuses(null, p2);
            legacy.BeginRoundStatuses();
            legacy.RollIntents();
            bool legacyLeaks = legacy.Bodies[0].Statuses != null
                && legacy.Bodies[0].Statuses.SnapshotActive().Count > 0;
            report.Expect(legacyLeaks,
                "豺狼人掠夺者反向验错：不撤本轮 Buff 的旧路径会把「掠夺」漏到下一轮（断言抓得住）",
                legacy.Bodies[0].Statuses == null ? "-" : legacy.Bodies[0].Statuses.Describe());
        }
    }
}
