using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 防御塔专项标定（2026-12-04 BATON_3）——**「6 步兵 vs 2 哨塔」微模拟** + 塔数值闸门。
    ///
    /// 为什么单独一份：塔的定位是"实体化格挡"（磨残血、挡路线），不是"超模炮台"。
    /// 旧数据 1★ 哨塔 18 血 / 1 甲 + 壁垒塔 40 血 7 攻，会让 6 名 1★ 步兵（13 血 / 3 攻）
    /// **全灭且一座塔都拆不掉** —— 这是规则失真，不是玩家操作问题（零微操，玩家没有操作空间）。
    ///
    /// 本文件两条闸门：
    ///   ① 数据闸门：塔甲 / 塔血 / 星级档位必须落在标定区间（含反向验错）；
    ///   ② 微模拟闸门：6 步兵 vs 2 塔按正常布阵 + 开战流程自动打完，
    ///      **必须至少拆掉 1 座塔且步兵不全灭**（目标：全拆 2 座且有幸存）。
    ///
    /// 全部走真实代码（BattleSim / BattleSession.SpawnArmy / SpawnEnemyTowers），不在这里重推伤害公式。
    /// </summary>
    public static class BalanceChecks
    {
        /// <summary>1★ 哨塔的血量区间（BATON_12 制作人定稿 20 血：18~22 验收带）。</summary>
        public const int TowerHpMin = 18;
        public const int TowerHpMax = 22;
        /// <summary>单兵对塔的硬性战果：至少拆几座 / 步兵至少剩几个。</summary>
        public const int DuelMinTowersKilled = 1;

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
            var planning = PlanningConfig.FromDict(planningDict, units, notes);
            var levels = LevelSet.FromDict(levelsDict, units, notes);
            var tuning = BattleTuning.FromDict(tuningDict);
            StatusCatalog statuses = statusesDict != null
                ? StatusCatalog.FromDict(statusesDict, notes)
                : StatusCatalog.Empty;

            LevelDef level = levels.Get(levelId) ?? (levels.Levels.Count > 0 ? levels.Levels[0] : null);
            report.Expect(level != null, "塔标定：找到关卡 " + levelId);
            if (level == null) return report;

            var shell = shellsDict;
            var layout = layoutsDict;
            report.Expect(shell != null && layout != null, "塔标定：关卡 assembly 能取到底壳与布局卡");
            if (shell == null || layout == null) return report;

            var levelRow = FindLevelRow(levelsDict, level.Id);
            var arena = BattleArena.FromDict(levelRow, shell, layout, null, units, tuningDict);

            // ---- 1. 数据闸门：玩家塔 0 甲 / 血量落在标定区间 ----
            UnitDef tower = units.Get("watchtower_bolt");
            UnitDef arrow = units.Get("arrow_tower_bolt");
            UnitDef bulwark = units.Get("enemy_defense_tower");

            List<string> violations = TowerDataViolations(units, planning);
            report.Expect(violations.Count == 0, "塔数据：护甲 3 + 血量落在 1★ 18~22 区间 + 星级档位一致",
                violations.Count == 0 ? "watchtower/arrow/bulwark 全部达标" : string.Join("; ", violations));

            // 反向验错：故意把 1★ 护甲改回 1 → 闸门必须报出来（证明它真的在检查，不是空跑）。
            if (tower != null)
            {
                double origin = tower.Armor;
                tower.Armor = 1.0;
                bool caught = TowerDataViolations(units, planning).Count > 0;
                tower.Armor = origin;
                report.Expect(caught, "反向验错：塔护甲改成 1 会被塔数据闸门抓住", caught ? "" : "没报错");
            }

            report.Expect(tower != null && tower.Hp >= TowerHpMin && tower.Hp <= TowerHpMax,
                $"哨塔 1★ 血量在 {TowerHpMin}~{TowerHpMax}（当前 {(tower != null ? tower.Hp : 0):0}）");
            report.Expect(bulwark != null && bulwark.Armor <= 0.0 && bulwark.AttackDamage <= 5.0,
                "壁垒塔不再是 40 血 7 攻炮台（护甲 0 / 攻击 ≤ 5）",
                bulwark != null ? $"hp={bulwark.Hp:0} atk={bulwark.AttackDamage:0} armor={bulwark.Armor:0}" : "missing");
            _ = arrow;

            // ---- 2. 微模拟闸门：6 名 1★ 步兵 vs 2 座 1★ 哨塔 ----
            DuelOutcome duelTower = Duel(units, rules, planning, arena, level, tuning, statuses, "watchtower_bolt", 6101);
            report.Expect(duelTower.Valid, "6 步兵 vs 2 哨塔：战斗真的打起来了", duelTower.Describe());
            report.Expect(duelTower.Valid && duelTower.TowersKilled >= DuelMinTowersKilled && duelTower.InfantryAlive > 0,
                "6 步兵 vs 2 哨塔：步兵必须至少拆 1 座塔且不全灭（严禁 0 拆塔团灭）", duelTower.Describe());
            report.Expect(duelTower.Valid && duelTower.TowersKilled == 2 && duelTower.InfantryAlive > 0,
                "6 步兵 vs 2 哨塔（目标档）：全拆 2 座且留有幸存者", duelTower.Describe());

            // ---- 3. 微模拟闸门：6 名 1★ 步兵 vs 2 座蛮牙壁垒塔（敌方 defend 的物理形态）----
            DuelOutcome duelBulwark = Duel(units, rules, planning, arena, level, tuning, statuses, "enemy_defense_tower", 6203);
            report.Expect(duelBulwark.Valid && duelBulwark.TowersKilled >= 1 && duelBulwark.InfantryAlive > 0,
                "6 步兵 vs 2 壁垒塔：能吸收一波前排伤害，但不会团灭我方前排", duelBulwark.Describe());

            // ---- 4. 反向验错：把塔血改回 40 → 同一场微模拟必须变成"拆不动" ----
            if (bulwark != null)
            {
                double originHp = bulwark.Hp;
                double originAtk = bulwark.AttackDamage;
                bulwark.Hp = 40;
                bulwark.AttackDamage = 7;
                DuelOutcome fat = Duel(units, rules, planning, arena, level, tuning, statuses, "enemy_defense_tower", 6203);
                bulwark.Hp = originHp;
                bulwark.AttackDamage = originAtk;
                report.Expect(!fat.Valid || fat.TowersKilled < duelBulwark.TowersKilled || fat.InfantryAlive < duelBulwark.InfantryAlive,
                    "反向验错：40 血 7 攻的旧壁垒塔会让同一场微模拟明显变差（标定确实在起作用）",
                    "旧=" + fat.Describe() + " 新=" + duelBulwark.Describe());
            }

            _ = notes;
            return report;
        }

        /// <summary>
        /// 塔数值闸门的唯一实现（纯函数，便于反向验错）：
        ///   · 三种塔 1★ 护甲必须为 0（2★ 也 0，3★ 最多 1）；
        ///   · 玩家哨塔 1★ 血量落在 10~12；
        ///   · star_tiers 的 tower 行必须与「基础值 × 曲线」一致且严格递增。
        /// </summary>
        public static List<string> TowerDataViolations(UnitCatalog units, PlanningConfig planning)
        {
            var bad = new List<string>();
            if (units == null || planning == null) { bad.Add("缺少单位表或规划表"); return bad; }

            UnitDef tower = units.Get("watchtower_bolt");
            if (tower == null) bad.Add("units.json 缺 watchtower_bolt");
            else
            {
                if (Math.Abs(tower.Armor - 3.0) > 1e-9) bad.Add($"哨塔 1★ 护甲 {tower.Armor:0.#}（BATON_12 定稿必须 3）");
                if (tower.Hp < TowerHpMin || tower.Hp > TowerHpMax)
                    bad.Add($"哨塔 1★ 血量 {tower.Hp:0}（必须 {TowerHpMin}~{TowerHpMax}）");
            }

            UnitDef arrow = units.Get("arrow_tower_bolt");
            if (arrow != null && Math.Abs(arrow.Armor - 3.0) > 1e-9)
                bad.Add($"箭塔 1★ 护甲 {arrow.Armor:0.#}（BATON_12 定稿必须 3）");

            UnitDef bulwark = units.Get("enemy_defense_tower");
            if (bulwark == null) bad.Add("units.json 缺 enemy_defense_tower");
            else
            {
                if (bulwark.Armor > 0.0 + 1e-9) bad.Add($"壁垒塔 1★ 护甲 {bulwark.Armor:0.#}（必须 0）");
                if (bulwark.Hp > 36.0) bad.Add($"壁垒塔血量 {bulwark.Hp:0}（实体化格挡上限 36；旧 40 已作废）");
                if (bulwark.AttackDamage > 5.0) bad.Add($"壁垒塔攻击 {bulwark.AttackDamage:0}（不能当炮台，≤5；旧 7 已作废）");
            }

            if (tower != null && planning.StarTiers.TryGetValue("watchtower_bolt", out StarTierRow row))
            {
                if (row.Armor.Length >= 3 && (Math.Abs(row.Armor[0] - 3.0) > 1e-9 ||
                                              Math.Abs(row.Armor[1] - 3.0) > 1e-9 ||
                                              Math.Abs(row.Armor[2] - 4.0) > 1e-9))
                    bad.Add($"哨塔星级护甲 [{row.Armor[0]:0.#},{row.Armor[1]:0.#},{row.Armor[2]:0.#}]（必须 3/3/4）");
                if (row.Hp.Length >= 3 && !(row.Hp[0] < row.Hp[1] && row.Hp[1] < row.Hp[2]))
                    bad.Add($"哨塔星级血量 [{row.Hp[0]},{row.Hp[1]},{row.Hp[2]}] 不是严格递增");
            }
            else if (tower != null)
            {
                bad.Add("star_tiers 缺 watchtower_bolt 行");
            }
            return bad;
        }

        /// <summary>一场微模拟的结果（只存读数，不含规则）。</summary>
        private sealed class DuelOutcome
        {
            public bool Valid;
            public int InfantryAlive;
            public int TowersKilled;
            public int TowersTotal;
            public double Seconds;
            public string Describe() =>
                $"infantry={InfantryAlive}/6 towers_killed={TowersKilled}/{TowersTotal} t={Seconds:0.0}s";
        }

        /// <summary>
        /// 6 名 1★ 步兵（我方）对 2 座 1★ 塔（敌方阵线）。走真实布阵 + 解冻 + 自动死斗，
        /// 一直打到一方全灭或 45 秒上限；返回存活步兵数与拆除塔数。
        /// </summary>
        private static DuelOutcome Duel(
            UnitCatalog units, CombatRules rules, PlanningConfig planning, BattleArena arena,
            LevelDef level, BattleTuning tuning, StatusCatalog statuses,
            string towerUnit, int seed)
        {
            var result = new DuelOutcome { TowersTotal = 2 };
            if (arena == null || level == null) return result;

            var battle = new BattleSim(units, rules, arena, planning, seed, tuning, statuses);
            battle.SetBaseHp(level.PlayerBaseHp, level.EnemyBaseHp);
            battle.CollectHits = true;

            var plan = new ArmyPlan { Label = "duel6v2" };
            plan.Units.Add(new ArmyUnit
            {
                UnitId = "alliance_footman", Star = 1, Count = 6, SourceBuilding = "barracks",
            });

            int spawned;
            BattleSession.SpawnArmy(battle, plan, level, tuning, arena);
            var towerPlan = new EnemyWavePlan();
            towerPlan.Towers.Add(new EnemyTowerSpawn { Unit = towerUnit, Count = 2, Star = 1, OwnerId = "duel" });
            towerPlan.TowerCount = 2;
            int towers = BattleSession.SpawnEnemyTowers(battle, towerPlan, level, tuning, arena);
            result.TowersTotal = towers;

            int towerStart = 0;
            int infantryStart = 0;
            foreach (UnitView u in battle.View().Units)
            {
                if (u.Side == 0 && u.Alive && !u.IsTower) infantryStart += 1;
                if (u.Side == 1 && u.Alive && u.IsTower) towerStart += 1;
            }
            spawned = infantryStart;
            result.TowersTotal = Math.Max(towerStart, towers);
            if (spawned <= 0 || towerStart <= 0) return result;

            battle.BeginFormation(0.0);
            battle.Run(45.0);
            battle.Finish("time");

            foreach (UnitView u in battle.View().Units)
            {
                if (u.Side == 0 && u.Alive && !u.IsTower) result.InfantryAlive += 1;
            }
            result.TowersKilled = Math.Max(0, towerStart - CountAliveTowers(battle));
            result.Seconds = battle.Time;
            result.Valid = true;
            return result;
        }

        private static int CountAliveTowers(BattleSim battle)
        {
            int n = 0;
            foreach (UnitView u in battle.View().Units)
            {
                if (u.Side == 1 && u.Alive && u.IsTower) n += 1;
            }
            return n;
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
