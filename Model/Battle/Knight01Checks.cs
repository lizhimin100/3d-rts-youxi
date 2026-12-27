using System;
using System.Collections.Generic;
using Vec2 = System.Numerics.Vector2;

namespace WarIsland.Model
{
    /// <summary>
    /// **KNIGHT_01 骑士统一验收**（K01~K18）。
    ///
    /// 玩家口径（制作人已拍板）：
    ///   · 正式身份 = `alliance_knight` / 骑士，全部正常生产入口只产这一个；
    ///   · 1★ 28 血 / 5 攻 / 2 甲重甲 / 5.4 移速 / 攻速 2.2 / 4 人口，2★/3★ 复用既有星级成长契约；
    ///   · 1★「铁骑」= +10% 移速 + 连续移动 1.5s 后下一击 ×2（**兑现后**消耗，无额外高速阈值）；
    ///   · 2★「冲锋」= 3s 突进 / 8s 冷却 / 撞上走**正式伤害公式** +2 攻击 + 晕 2s，蓄势只消费一次。
    ///
    /// 纪律：
    ///   · 全部走真实 Model 调用链（UnitCatalog / PlanningConfig / SkillRuntime / BattleSim）；
    ///   · 检查侧不重推伤害公式：所有伤害断言都是**两次真实战斗的读数对比**；
    ///   · 每条正向都配反向（把数据改回旧口径 / 把蓄势改坏，扫描器必须报红）。
    /// </summary>
    public static class Knight01Checks
    {
        public static CheckReport Run(
            IDictionary<string, object> unitsDict,
            IDictionary<string, object> combatDict,
            IDictionary<string, object> planningDict,
            IDictionary<string, object> levelsDict,
            IDictionary<string, object> shellDict,
            IDictionary<string, object> layoutDict,
            IDictionary<string, object> statusDict,
            IDictionary<string, object> tuningDict,
            string levelId)
        {
            var report = new CheckReport();
            var notes = new List<string>();
            CombatRules rules = CombatRules.FromDict(combatDict);
            UnitCatalog units = UnitCatalog.FromDict(unitsDict, rules, notes);
            PlanningConfig planning = PlanningConfig.FromDict(planningDict, units, notes);
            StatusCatalog statuses = StatusCatalog.FromDict(statusDict, notes);
            LevelSet levels = LevelSet.FromDict(levelsDict, units, notes);
            BattleTuning tuning = BattleTuning.FromDict(tuningDict);
            LevelDef level = levels.Get(levelId) ?? (levels.Levels.Count > 0 ? levels.Levels[0] : null);
            if (level == null)
            {
                report.Expect(false, "[K01] 找到关卡 " + levelId);
                return report;
            }
            var row = FindRow(levelsDict, "levels", level.Id);
            BattleArena arena = row != null
                ? BattleArena.FromDict(row, shellDict, layoutDict, null, units, tuningDict)
                : null;
            if (arena == null)
            {
                report.Expect(false, "[K01] 战场几何可用（arena == null）");
                return report;
            }

            var ctx = new Ctx
            {
                Units = units,
                Rules = rules,
                Planning = planning,
                Levels = levels,
                Level = level,
                Tuning = tuning,
                Statuses = statuses,
                Arena = arena,
                DeployP = level.Battlefield.DeployPlayer,
                DeployE = level.Battlefield.DeployEnemy,
                UnitsDict = unitsDict,
                PlanningDict = planningDict,
            };

            CheckIdentity(report, ctx);
            CheckStarTiers(report, ctx);
            CheckPopulation(report, ctx);
            CheckProduction(report, ctx);
            CheckLegacyKnight(report, ctx);
            CheckIronKnight(report, ctx);
            CheckCavalry(report, ctx);
            CheckSkillAtoms(report, ctx);
            CheckPendingRuntime(report, ctx);
            CheckAttackDoubling(report, ctx);
            CheckChargeImpact(report, ctx);
            CheckChargeCooldownAndStun(report, ctx);
            CheckChargeWithPending(report, ctx);
            CheckModelBinding(report, ctx);
            CheckReverse(report, ctx);
            return report;
        }

        private sealed class Ctx
        {
            public UnitCatalog Units;
            public CombatRules Rules;
            public PlanningConfig Planning;
            public LevelSet Levels;
            public LevelDef Level;
            public BattleTuning Tuning;
            public StatusCatalog Statuses;
            public BattleArena Arena;
            public double DeployP;
            public double DeployE;
            public IDictionary<string, object> UnitsDict;
            public IDictionary<string, object> PlanningDict;
        }

        private const string Knight = "alliance_knight";
        private const string RoyalKnight = "alliance_royal_knight";
        private const string IronKnight = "iron_knight";
        private const string Cavalry = "alliance_cavalry";

        // 0 甲 0 克制的靶子（普通打无甲 = 0）：蓄势 ×2 在这里是**严格 2 倍**。
        private const string PlainDummy = "alliance_militia";
        // 高血塔靶：够挨 4~5 下，用来看"第二下不再翻倍"。
        private const string TankDummy = "enemy_defense_tower";

        // =====================================================================
        // K01 正式身份与已批准数值
        // =====================================================================
        private static void CheckIdentity(CheckReport report, Ctx ctx)
        {
            UnitDef k = ctx.Units.Get(Knight);
            report.Expect(k != null && k.DisplayName == "骑士" && k.Faction == "alliance" && k.Enabled,
                "[K01] 正式骑士身份 = alliance_knight / 骑士 / alliance / enabled",
                k != null ? $"{k.DisplayName}/{k.Faction}/{k.Enabled}" : "missing");
            if (k == null) return;
            var issues = StatIssues(ctx.Units);
            report.Expect(issues.Count == 0,
                "[K01] 制作人已批准的四围落库（28 血 / 5 攻 / 2 甲重甲 / 5.4 移速 / 攻速 2.2）",
                string.Join(" ", issues));
            report.Expect(k.AttackRange == 105.0 && Math.Abs(k.BodyRadius - 0.55) < 1e-9,
                "[K01] 未指定属性按原值保留（射程 105 / 身位 0.55）",
                $"range={k.AttackRange} body={k.BodyRadius}");
            report.Expect(CombatTypes.ArmorName(k.ArmorType) == "重甲",
                "[K01] 护甲类型 = 重甲（4×4 克制表按重甲列结算）",
                CombatTypes.ArmorName(k.ArmorType));
        }

        /// <summary>四围扫描（正反两用）：返回空 = 与制作人定稿一致。</summary>
        private static List<string> StatIssues(UnitCatalog units)
        {
            var bad = new List<string>();
            UnitDef k = units.Get(Knight);
            if (k == null) { bad.Add("缺 alliance_knight"); return bad; }
            if (Math.Abs(k.Hp - 28.0) > 1e-9) bad.Add($"hp={k.Hp}(want 28)");
            if (Math.Abs(k.AttackDamage - 5.0) > 1e-9) bad.Add($"atk={k.AttackDamage}(want 5)");
            if (Math.Abs(k.Armor - 2.0) > 1e-9) bad.Add($"armor={k.Armor}(want 2)");
            if (CombatTypes.ArmorName(k.ArmorType) != "重甲") bad.Add("armor_type≠重甲");
            if (Math.Abs(k.MoveSpeed - 5.4) > 1e-9) bad.Add($"move={k.MoveSpeed}(want 5.4)");
            if (Math.Abs(k.AttackCooldown - 2.2) > 1e-9) bad.Add($"cd={k.AttackCooldown}(want 2.2)");
            return bad;
        }

        // =====================================================================
        // K02 星级档位：字面表 == round(基础 × 倍率)，且运行期 MaxHp 真按倍率走
        // =====================================================================
        private static void CheckStarTiers(CheckReport report, Ctx ctx)
        {
            List<string> tierErrors = ctx.Planning.ValidateStarTiers(ctx.Units);
            report.Expect(tierErrors.Count == 0,
                "[K02] 星级档位表自洽（roles ↔ tiers ↔ 基础×倍率 ↔ 严格递增）",
                tierErrors.Count > 0 ? tierErrors[0] : "");

            var bad = new List<string>();
            if (!ctx.Planning.StarRoles.TryGetValue("royal_knight", out string mapped) || mapped != Knight)
                bad.Add("roles.royal_knight=" + (mapped ?? "缺失"));
            if (!ctx.Planning.StarTiers.TryGetValue(Knight, out StarTierRow row))
            {
                bad.Add("tiers 缺 alliance_knight");
            }
            else
            {
                if (row.Role != "royal_knight") bad.Add("role=" + row.Role);
                if (row.Hp.Length != 3 || row.Hp[0] != 28 || row.Hp[1] != 41 || row.Hp[2] != 56)
                    bad.Add("hp=" + Join(row.Hp));
                if (row.Attack.Length != 3 || row.Attack[0] != 5 || row.Attack[1] != 7 || row.Attack[2] != 10)
                    bad.Add("atk=" + Join(row.Attack));
                if (row.Armor.Length != 3 || Math.Abs(row.Armor[0] - 2.0) > 1e-9
                    || Math.Abs(row.Armor[1] - 2.0) > 1e-9 || Math.Abs(row.Armor[2] - 3.0) > 1e-9)
                    bad.Add("armor=" + Join(row.Armor));
            }
            report.Expect(bad.Count == 0,
                "[K02] 骑士三档字面值 = 1★28/41/56 血 · 5/7/10 攻 · 2/2/3 甲（复用既有成长契约）",
                string.Join(" ", bad));

            // 运行期：真下场的 MaxHp 必须 = 基础 × 倍率（内核真乘的那一份），不是拍脑袋的第二份表。
            var hpBad = new List<string>();
            for (int star = 1; star <= 3; star++)
            {
                BattleSim b = NewBattle(ctx, ctx.Units, 9100 + star);
                Vec2 p = ctx.Arena.LaneToWorld(400.0, 0.0);
                int id = b.AddUnit(0, Knight, star, p.X, p.Y);
                double want = 28.0 * ctx.Planning.StarHpMult(star);
                double got = id > 0 ? b.View().Units[0].MaxHp : -1.0;
                if (Math.Abs(got - want) > 1e-6) hpBad.Add($"★{star} {got:0.##}≠{want:0.##}");
            }
            report.Expect(hpBad.Count == 0,
                "[K02] 运行期 1~3★ 最大生命 = 基础 28 × 正式星级倍率",
                string.Join(" ", hpBad));
        }

        // =====================================================================
        // K03 人口：所有星级固定 4
        // =====================================================================
        private static void CheckPopulation(CheckReport report, Ctx ctx)
        {
            UnitDef k = ctx.Units.Get(Knight);
            if (k == null) { report.Expect(false, "[K03] 骑士可读"); return; }
            var bad = new List<string>();
            for (int star = 1; star <= 3; star++)
            {
                if (Math.Abs(k.PopWeightOf(star) - 4.0) > 1e-9) bad.Add($"★{star}={k.PopWeightOf(star)}");
                if (k.PopCountOf(star) != 4) bad.Add($"★{star} count={k.PopCountOf(star)}");
            }
            report.Expect(bad.Count == 0, "[K03] 骑士人口 1~3★ 固定 4（实时兵力 + 分伤权重）",
                string.Join(" ", bad));
        }

        // =====================================================================
        // K04 生产入口：全部正常入口只产 alliance_knight
        // =====================================================================
        private static void CheckProduction(CheckReport report, Ctx ctx)
        {
            var bad = ScanForbiddenProduction(ctx.Planning, RoyalKnight, Cavalry);
            report.Expect(bad.Count == 0,
                "[K04] 正常卡池不再产旧骑士 / 普通骑兵（全部 spawn_entries 扫描）",
                string.Join(",", bad));

            var badKnight = new List<string>();
            foreach (var kv in ctx.Planning.Cards)
            {
                foreach (bool upgraded in new[] { false, true })
                {
                    // BATON_05B：卡牌产出统一读 ProductionEntriesOf（覆盖 production.entries 与旧 spawn_entries）。
                    var list = kv.Value.ProductionEntriesOf(upgraded);
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (list[i].UnitId != Knight) continue;
                        if (kv.Key != "charge") badKnight.Add($"意外来源 {kv.Key}");
                    }
                }
            }
            if (!ctx.Planning.Cards.TryGetValue("charge", out CardDef charge))
            {
                badKnight.Add("缺 charge 卡");
            }
            else
            {
                var baseEntries = charge.ProductionEntriesOf(false);
                var plusEntries = charge.ProductionEntriesOf(true);
                if (charge.ProductionModeOf(false) != ProductionModes.Replace)
                    badKnight.Add("mode=" + charge.ProductionModeOf(false));
                if (baseEntries.Count != 1 || baseEntries[0].UnitId != Knight || baseEntries[0].Count != 1)
                    badKnight.Add("base=" + Describe(charge, false));
                if (plusEntries.Count != 1 || plusEntries[0].UnitId != Knight || plusEntries[0].Count != 2)
                    badKnight.Add("plus=" + Describe(charge, true));
                if (charge.CostCpOf(false) != 2) badKnight.Add("cost=" + charge.CostCpOf(false));
            }
            report.Expect(badKnight.Count == 0,
                "[K04] 冲锋卡（含 + 版）是唯一的骑士生产入口（替换 1/2 名主体），且只产 alliance_knight",
                string.Join(" ", badKnight));
        }

        /// <summary>卡池扫描（正反两用）：返回所有"禁止出现的兵种"掉落点（production.entries 唯一口径）。</summary>
        private static List<string> ScanForbiddenProduction(PlanningConfig planning, params string[] forbidden)
        {
            var bad = new List<string>();
            foreach (var kv in planning.Cards)
            {
                foreach (bool upgraded in new[] { false, true })
                {
                    var list = kv.Value.ProductionEntriesOf(upgraded);
                    for (int i = 0; i < list.Count; i++)
                    {
                        for (int f = 0; f < forbidden.Length; f++)
                        {
                            if (list[i].UnitId == forbidden[f])
                                bad.Add($"{kv.Key}{(upgraded ? "+" : "")}->{list[i].UnitId}");
                        }
                    }
                }
            }
            return bad;
        }

        // =====================================================================
        // K05 旧 ID 兼容：定义 / 三围 / 图标 / 档位行 / 仍可下场
        // =====================================================================
        private static void CheckLegacyKnight(CheckReport report, Ctx ctx)
        {
            UnitDef r = ctx.Units.Get(RoyalKnight);
            var bad = new List<string>();
            if (r == null) bad.Add("缺定义");
            else
            {
                if (!r.Enabled) bad.Add("enabled=false");
                if (Math.Abs(r.Hp - 32.0) > 1e-9) bad.Add("hp=" + r.Hp);
                if (Math.Abs(r.AttackDamage - 3.0) > 1e-9) bad.Add("atk=" + r.AttackDamage);
                if (Math.Abs(r.Armor - 3.0) > 1e-9) bad.Add("armor=" + r.Armor);
                if (CombatTypes.ArmorName(r.ArmorType) != "重甲") bad.Add("armor_type≠重甲");
            }
            if (!ctx.Planning.StarTiers.TryGetValue(RoyalKnight, out StarTierRow row))
                bad.Add("缺档位行（情报卡 2★/3★ 会退回基础值）");
            else if (row.Role != "knight_legacy" || row.Hp[0] != 32 || row.Hp[2] != 64
                     || row.Attack[0] != 3 || row.Attack[2] != 6)
                bad.Add($"档位行={row.Role}/{Join(row.Hp)}/{Join(row.Attack)}");
            report.Expect(bad.Count == 0,
                "[K05] 旧 ID alliance_royal_knight 定义/三围/档位行完整保留（退出生产但兼容）",
                string.Join(" ", bad));

            BattleSim b = NewBattle(ctx, ctx.Units, 9201);
            Vec2 p = ctx.Arena.LaneToWorld(400.0, 0.0);
            int id = b.AddUnit(0, RoyalKnight, 1, p.X, p.Y);
            report.Expect(id > 0 && b.AliveEntities(0) == 1,
                "[K05] 旧 ID 仍可真实下场（legacy 存档 / 旧检查不被打破）", $"id={id}");
        }

        // =====================================================================
        // K06 敌方铁之骑士独立保留
        // =====================================================================
        private static void CheckIronKnight(CheckReport report, Ctx ctx)
        {
            UnitDef iron = ctx.Units.Get(IronKnight);
            var bad = new List<string>();
            if (iron == null) bad.Add("缺定义");
            else
            {
                if (iron.Faction != "bandit") bad.Add("faction=" + iron.Faction);
                if (!iron.Enabled) bad.Add("enabled=false");
                if (Math.Abs(iron.Hp - 30.0) > 1e-9) bad.Add("hp=" + iron.Hp);
                if (Math.Abs(iron.AttackDamage - 3.0) > 1e-9) bad.Add("atk=" + iron.AttackDamage);
                if (Math.Abs(iron.Armor - 2.0) > 1e-9) bad.Add("armor=" + iron.Armor);
            }
            report.Expect(bad.Count == 0,
                "[K06] 敌方铁之骑士独立保留（bandit / 30 血 / 3 攻 / 2 甲），未被骑士统一波及",
                string.Join(" ", bad));
            var leaked = ScanForbiddenProduction(ctx.Planning, IronKnight);
            report.Expect(leaked.Count == 0, "[K06] 铁之骑士不会被玩家卡池产出", string.Join(",", leaked));
        }

        // =====================================================================
        // K07 普通骑兵：保留历史定义，不进正常卡池
        // =====================================================================
        private static void CheckCavalry(CheckReport report, Ctx ctx)
        {
            UnitDef cav = ctx.Units.Get(Cavalry);
            report.Expect(cav != null && cav.Enabled && Math.Abs(cav.Hp - 18.0) < 1e-9,
                "[K07] 普通骑兵保留独立历史定义（18 血 / enabled）",
                cav != null ? $"hp={cav.Hp} enabled={cav.Enabled}" : "missing");
            var leaked = ScanForbiddenProduction(ctx.Planning, Cavalry);
            report.Expect(leaked.Count == 0, "[K07] 普通骑兵不进入正常卡池", string.Join(",", leaked));
        }

        // =====================================================================
        // K08 技能原子：铁骑（1★）/ 冲锋（2★）数值与形状
        // =====================================================================
        private static void CheckSkillAtoms(CheckReport report, Ctx ctx)
        {
            UnitDef k = ctx.Units.Get(Knight);
            if (k == null) { report.Expect(false, "[K08] 骑士技能可读"); return; }
            SkillAtom iron = k.SkillById("iron_cavalry");
            var bad = new List<string>();
            if (iron == null) bad.Add("缺 iron_cavalry");
            else
            {
                if (iron.UnlockStar != 1) bad.Add("iron unlock=" + iron.UnlockStar);
                if (iron.TriggerType != SkillTriggers.Always) bad.Add("iron trigger=" + iron.TriggerType);
                bool hasMove = false;
                for (int i = 0; i < iron.StatMods.Count; i++)
                {
                    if (iron.StatMods[i].Stat == SkillStats.MoveSpeed
                        && Math.Abs(iron.StatMods[i].Pct - 0.1) < 1e-9) hasMove = true;
                }
                if (!hasMove) bad.Add("iron 缺 move_speed +10%");
                if (!iron.HasMechanic(SkillMechanics.SpeedChargeBonus)) bad.Add("iron 缺 speed_charge_bonus");
                if (Math.Abs(iron.ChargeMinSeconds - 1.5) > 1e-9) bad.Add("min=" + iron.ChargeMinSeconds);
                if (Math.Abs(iron.ChargeMult - 2.0) > 1e-9) bad.Add("mult=" + iron.ChargeMult);
            }
            report.Expect(bad.Count == 0,
                "[K08] 1★ 铁骑 = 常驻被动 / +10% 移速 / 连续移动 1.5s 后下一击 ×2（无额外高速阈值）",
                string.Join(" ", bad));

            SkillAtom charge = k.SkillById("charge");
            var cbad = new List<string>();
            if (charge == null) cbad.Add("缺 charge");
            else
            {
                if (charge.UnlockStar != 2) cbad.Add("unlock=" + charge.UnlockStar);
                if (charge.TriggerType != SkillTriggers.ActiveAuto) cbad.Add("trigger=" + charge.TriggerType);
                if (Math.Abs(charge.Duration - 3.0) > 1e-9) cbad.Add("duration=" + charge.Duration);
                if (Math.Abs(charge.Cooldown - 8.0) > 1e-9) cbad.Add("cd=" + charge.Cooldown);
                if (!charge.MovementType) cbad.Add("movement_type=false");
                if (Math.Abs(charge.ChargeBonusFlat - 2.0) > 1e-9) cbad.Add("bonus=" + charge.ChargeBonusFlat);
                if (charge.ControlEffects.Count != 1) cbad.Add("cc=" + charge.ControlEffects.Count);
                else if (charge.ControlEffects[0].CcType != CcTypes.Stun
                         || Math.Abs(charge.ControlEffects[0].Duration - 2.0) > 1e-9)
                    cbad.Add($"cc={charge.ControlEffects[0].CcType}/{charge.ControlEffects[0].Duration}");
            }
            report.Expect(cbad.Count == 0,
                "[K08] 2★ 冲锋 = 3s 突进 / 8s 冷却 / 撞击 +2 攻击 / 眩晕 2s（全部来自数据）",
                string.Join(" ", cbad));

            // 1★ 没有冲锋槽，2★ 才有。
            var r1 = new SkillRuntime(k.Skills, 1);
            var r2 = new SkillRuntime(k.Skills, 2);
            bool locked1 = true;
            for (int i = 0; i < r1.Slots.Count; i++)
                if (r1.Slots[i].Atom.Id == "charge" && r1.IsUnlocked(r1.Slots[i])) locked1 = false;
            report.Expect(locked1 && r2.ReadyCharge() != null,
                "[K08] 冲锋只在 2★ 起出现（1★ 槽位锁定 / 2★ 冷却好即可起手）");
        }

        // =====================================================================
        // K09 蓄势运行时：未满足 / 满足 / 只读探测 / 消耗 / 重新积累
        // =====================================================================
        private static void CheckPendingRuntime(CheckReport report, Ctx ctx)
        {
            UnitDef k = ctx.Units.Get(Knight);
            if (k == null) { report.Expect(false, "[K09] 蓄势运行时可用"); return; }
            var rt = new SkillRuntime(k.Skills, 1);
            var bad = new List<string>();

            rt.Tick(1.4, true);
            if (rt.PeekAttackMult() > 1.0 + 1e-9) bad.Add("1.4s 就蓄势了");
            rt.Tick(0.2, true);
            if (Math.Abs(rt.PeekAttackMult() - 2.0) > 1e-9) bad.Add("1.6s 没蓄到 ×2");
            // 只读：连续探测不许消耗。
            if (Math.Abs(rt.PeekAttackMult() - 2.0) > 1e-9) bad.Add("Peek 第二次变了");
            rt.ConsumePendingMult();
            if (rt.PeekAttackMult() > 1.0 + 1e-9) bad.Add("Consume 后还有蓄势");
            // 重新积累：打断（不移动）一秒就清零。
            rt.Tick(1.0, true);
            rt.Tick(0.1, false);
            rt.Tick(0.9, true);
            if (rt.PeekAttackMult() > 1.0 + 1e-9) bad.Add("移动中断后仍在蓄");
            rt.Tick(0.7, true);
            if (Math.Abs(rt.PeekAttackMult() - 2.0) > 1e-9) bad.Add("重新积累失败");

            report.Expect(bad.Count == 0,
                "[K09] 蓄势：1.5s 才满足 / 探测只读 / 兑现消耗 / 中断清零后能重新积累",
                string.Join(" ", bad));
        }

        // =====================================================================
        // K10 普通攻击：未蓄势两下等值；蓄势后第一击 = 2×，第二击回落
        // =====================================================================
        private static void CheckAttackDoubling(CheckReport report, Ctx ctx)
        {
            // ① 0 甲 / 0 克制靶（民兵）：蓄势 ×2 是**严格 2 倍**。
            List<Hit> stillMilitia = BattleHits(ctx, ctx.Units, 9301, 1, Knight,
                ctx.DeployP, PlainDummy, ctx.DeployP + 80.0, 3.0, 1);
            List<Hit> walkMilitia = BattleHits(ctx, ctx.Units, 9302, 1, Knight,
                ctx.DeployP, PlainDummy, ctx.DeployE, 12.0, 1);
            report.Expect(stillMilitia.Count == 1 && walkMilitia.Count == 1
                          && Math.Abs(walkMilitia[0].Damage - 2.0 * stillMilitia[0].Damage) < 1e-6,
                "[K10] 蓄势满足：第一击严格 = 原地首击 ×2（0 甲 0 克制靶，同一条公式）",
                $"walk={DescribeHits(walkMilitia)} still={DescribeHits(stillMilitia)}");

            // ② 高血塔靶：第一击翻倍，第二击回落到未蓄势值（只吃一次）。
            List<Hit> stillTower = BattleHits(ctx, ctx.Units, 9303, 1, Knight,
                ctx.DeployP, TankDummy, ctx.DeployP + 80.0, 5.0, 1);
            List<Hit> walkTower = BattleHits(ctx, ctx.Units, 9304, 1, Knight,
                ctx.DeployP, TankDummy, ctx.DeployE, 16.0, 2);
            report.Expect(walkTower.Count >= 2 && stillTower.Count >= 1
                          && walkTower[0].Damage > walkTower[1].Damage + 1e-6
                          && Math.Abs(walkTower[1].Damage - stillTower[0].Damage) < 1e-6,
                "[K10] 蓄势只吃一次：第二击 = 原地普攻（未翻倍）",
                $"walk={DescribeHits(walkTower)} still={DescribeHits(stillTower)}");
        }

        // =====================================================================
        // K11 冲锋撞击：正式公式（护甲/克制）+ bonus_flat，只结算一次
        // =====================================================================
        private static void CheckChargeImpact(CheckReport report, Ctx ctx)
        {
            UnitDef k = ctx.Units.Get(Knight);
            SkillAtom charge = k != null ? k.SkillById("charge") : null;
            double bonus = charge != null ? charge.ChargeBonusFlat : 2.0;

            // 真口径：2★ 贴脸冲锋打民兵（0 甲 0 克制）。
            List<Hit> real = BattleHits(ctx, ctx.Units, 9401, 2, Knight,
                ctx.DeployP, PlainDummy, ctx.DeployP + 80.0, 1.0, 1);
            // 对照口径：同一份数据副本，只把冲锋锁到 3★ → 2★ 只能普攻。
            List<Hit> plain = BattleHits(ctx, UnitsWithoutCharge(ctx), 9402, 2, Knight,
                ctx.DeployP, PlainDummy, ctx.DeployP + 80.0, 1.0, 1);
            report.Expect(real.Count == 1 && plain.Count == 1
                          && Math.Abs((real[0].Damage - plain[0].Damage) - bonus) < 1e-6,
                "[K11] 冲锋撞击 = 正式普攻 + bonus_flat（同兵种 / 同靶 / 仅用数据副本锁冲锋对照）",
                $"charge={DescribeHits(real)} normal={DescribeHits(plain)} bonus={bonus:0.##}");

            // 护甲参与撞击结算：2 甲重甲靶的撞击必须低于 0 甲靶（旧实现完全绕过护甲时两者相等）。
            List<Hit> armored = BattleHits(ctx, ctx.Units, 9403, 2, Knight,
                ctx.DeployP, IronKnight, ctx.DeployP + 80.0, 1.0, 1);
            report.Expect(armored.Count == 1 && armored[0].Damage < real[0].Damage - 1e-6,
                "[K11] 撞击走 4×4 护甲 / 克制（重甲 2 甲靶 < 无甲靶）",
                $"armored={DescribeHits(armored)} plainTarget={DescribeHits(real)}");
        }

        // =====================================================================
        // K12 冲锋冷却与眩晕：撞击挂 2s 眩晕；两次撞击间隔 ≥ 8s
        // =====================================================================
        private static void CheckChargeCooldownAndStun(CheckReport report, Ctx ctx)
        {
            // 眩晕：撞击后立刻读目标的控制态（类型 + 剩余时长）。
            BattleSim stunBattle = NewBattle(ctx, ctx.Units, 9501);
            Vec2 kp = ctx.Arena.LaneToWorld(ctx.DeployP, 0.0);
            Vec2 tp = ctx.Arena.LaneToWorld(ctx.DeployP + 80.0, 0.0);
            stunBattle.AddUnit(0, Knight, 2, kp.X, kp.Y);
            int tid = stunBattle.AddUnit(1, TankDummy, 1, tp.X, tp.Y);
            for (int i = 0; i < 4; i++) stunBattle.Step(0.05);
            UnitView target = UnitOf(stunBattle, tid);
            double stunLeft = 0.0;
            string stunType = "";
            if (target != null)
            {
                for (int i = 0; i < target.ControlStatuses.Count; i++)
                {
                    if (target.ControlStatuses[i].CcType != CcTypes.Stun) continue;
                    stunLeft = Math.Max(stunLeft, target.ControlStatuses[i].Remaining);
                    stunType = target.ControlStatuses[i].CcType;
                }
            }
            report.Expect(stunType == CcTypes.Stun && stunLeft > 1.6 && stunLeft <= 2.0,
                "[K12] 冲锋撞上挂眩晕 2s（运行时剩余时长读数）",
                $"cc={stunType} left={stunLeft:0.00}");

            // 冷却：撞击之后那一下必须等到 8s 档（不是 2.2s 的普通攻速）。
            // 口径说明：冲锋撞击会把「冲锋槽冷却」和「本体出手冷却」一起压到 8s，
            // 所以这里量"两次出手的间隔"，落在 7.5~8.8s 就证明 8s 冷却真的生效。
            List<Hit> hits = BattleHits(ctx, ctx.Units, 9502, 2, Knight,
                ctx.DeployP, TankDummy, ctx.DeployP + 80.0, 12.0, 2);
            double gap = hits.Count >= 2 ? hits[1].Time - hits[0].Time : -1.0;
            report.Expect(hits.Count >= 2 && gap >= 7.5 && gap <= 8.8,
                "[K12] 冲锋冷却 8s 生效（撞击后的下一次出手间隔 ≥7.5s）",
                $"gap={gap:0.00}s hits={DescribeHits(hits)}");
        }

        // =====================================================================
        // K13 蓄势冲锋：撞死近处诱饵（未蓄势）→ 赶路攒满蓄势 → 撞远处目标（已蓄势）
        // =====================================================================
        private static void CheckChargeWithPending(CheckReport report, Ctx ctx)
        {
            // 测试专用数据副本：只把冲锋冷却压到 4s，让"第二次冲锋"发生在**仍在攻击距离外**的时刻。
            // 正式 units.json 的 8s 冷却不动；这里改的是检查内部的副本。
            UnitCatalog fastCharge = UnitsWithChargeCooldown(ctx, 4.0);
            BattleSim b = NewBattle(ctx, fastCharge, 9601);
            b.SetModifiers(new RoundModifiers { MoveMult = 0.6 }, new RoundModifiers());
            Vec2 kp = ctx.Arena.LaneToWorld(ctx.DeployP, 0.0);
            Vec2 bait = ctx.Arena.LaneToWorld(ctx.DeployP + 60.0, 0.0);
            Vec2 far = ctx.Arena.LaneToWorld(ctx.DeployE, 0.0);
            int kid = b.AddUnit(0, Knight, 2, kp.X, kp.Y);
            int baitId = b.AddUnit(1, PlainDummy, 1, bait.X, bait.Y);
            // 诱饵压到 1 血：保证"第一撞就清场"，从而进入"赶路蓄势"阶段。
            if (baitId > 0) b.DebugSetHp(baitId, 1.0);
            b.AddUnit(1, TankDummy, 1, far.X, far.Y);
            List<Hit> hits = CollectHits(b, kid, 20.0, 2);

            // 对照：同兵种无冲锋槽的普攻（远靶是塔 → 对照也用塔，护甲/克制自动抵消）。
            List<Hit> plain = BattleHits(ctx, UnitsWithoutCharge(ctx), 9602, 2, Knight,
                ctx.DeployP, TankDummy, ctx.DeployP + 80.0, 1.0, 1);
            double normalHit = plain.Count > 0 ? plain[0].Damage : -1.0;
            report.Expect(hits.Count >= 2 && Math.Abs((hits[1].Damage - hits[0].Damage) - normalHit) < 1e-6,
                "[K13] 蓄势冲锋：第二次撞击 = 未蓄势撞击 + 一次普攻（蓄势只消费一次）",
                $"hits={DescribeHitsFull(hits)} normal={normalHit:0.##}");
            report.Expect(hits.Count >= 2 && hits[0].Damage < hits[1].Damage - 1e-6,
                "[K13] 第一次撞击（诱饵）发生在蓄势之前：伤害明显低于带蓄势的第二次",
                $"first={Value(hits, 0):0.##} second={Value(hits, 1):0.##}");
        }

        // =====================================================================
        // K14 正式模型启用（数据侧开关；资源/动画由 --check 的 GDScript 侧验）
        // =====================================================================
        private static void CheckModelBinding(CheckReport report, Ctx ctx)
        {
            IDictionary<string, object> row = FindUnitRow(ctx.UnitsDict, Knight);
            var bad = new List<string>();
            if (row == null) bad.Add("units.json 缺 alliance_knight");
            else
            {
                if (!JVal.Bool(row, "render", false)) bad.Add("render=false");
                string path = JVal.Str(row, "model_path", "");
                if (!path.EndsWith("/units_reforge_02/alliance/knight.glb", StringComparison.Ordinal)) bad.Add("model_path=" + path);
                string icon = JVal.Str(row, "icon_path", "");
                IDictionary<string, object> royal = FindUnitRow(ctx.UnitsDict, RoyalKnight);
                string iconRoyal = royal != null ? JVal.Str(royal, "icon_path", "") : "";
                if (icon != "res://Content/art/图标/单位/knight.png") bad.Add("icon=" + icon);
                if (icon != iconRoyal) bad.Add("图标与旧骑士身份不一致");
            }
            report.Expect(bad.Count == 0,
                "[K14] 正式模型启用：render / knight.glb / knight.png（与旧 ID 同一身份图标）",
                string.Join(" ", bad));
        }

        // =====================================================================
        // K15 反向验错：把数据改回旧口径，扫描器必须报红
        // =====================================================================
        private static void CheckReverse(CheckReport report, Ctx ctx)
        {
            // R1：把冲锋卡的产出改回旧骑士 → 生产入口扫描必须抓到。
            IDictionary<string, object> planCopy = DeepCopyDict(ctx.PlanningDict);
            IDictionary<string, object> card = FindRowInList(planCopy, "cards", "charge");
            if (card != null)
            {
                SetFirstSpawnUnit(card, RoyalKnight);
                IDictionary<string, object> up = JVal.Dict(card, "upgrade");
                if (up != null) SetFirstSpawnUnit(up, RoyalKnight);
            }
            PlanningConfig brokenPlan = PlanningConfig.FromDict(planCopy, ctx.Units, new List<string>());
            List<string> caught = ScanForbiddenProduction(brokenPlan, RoyalKnight);
            report.Expect(card != null && caught.Count >= 1,
                "[K15] 反向验错：冲锋卡改回旧骑士时，生产入口检查必须报红",
                string.Join(",", caught));

            // R2：把骑士血量改回占位 18 → 四围扫描必须抓到。
            IDictionary<string, object> unitsCopy = DeepCopyDict(ctx.UnitsDict);
            IDictionary<string, object> krow = FindUnitRow(unitsCopy, Knight);
            if (krow != null) krow["hp"] = 18L;
            UnitCatalog brokenUnits = UnitCatalog.FromDict(unitsCopy, ctx.Rules, new List<string>());
            List<string> statCaught = StatIssues(brokenUnits);
            report.Expect(krow != null && statCaught.Count >= 1,
                "[K15] 反向验错：骑士血量改回 18 时，四围检查必须报红",
                string.Join(" ", statCaught));
        }

        // =====================================================================
        // 工具
        // =====================================================================
        private struct Hit
        {
            public double Damage;
            public double Time;
            public string Snapshot;
        }

        private static BattleSim NewBattle(Ctx ctx, UnitCatalog units, int seed)
        {
            var battle = new BattleSim(units, ctx.Rules, ctx.Arena, ctx.Planning, seed,
                ctx.Tuning, ctx.Statuses);
            battle.SetBaseHp(ctx.Level.PlayerBaseHp, ctx.Level.EnemyBaseHp);
            return battle;
        }

        /// <summary>开一场只有"一名攻方 + 一名靶子"的最小对局，返回攻方的出手读数。</summary>
        private static List<Hit> BattleHits(Ctx ctx, UnitCatalog units, int seed, int star,
            string attacker, double attackerLane, string defender, double defenderLane,
            double seconds, int maxHits)
        {
            BattleSim b = NewBattle(ctx, units, seed);
            Vec2 a = ctx.Arena.LaneToWorld(attackerLane, 0.0);
            Vec2 d = ctx.Arena.LaneToWorld(defenderLane, 0.0);
            int id = b.AddUnit(0, attacker, star, a.X, a.Y);
            b.AddUnit(1, defender, 1, d.X, d.Y);
            return CollectHits(b, id, seconds, maxHits);
        }

        /// <summary>
        /// 对照用数据副本：把 2★ 冲锋锁到 3★（只动数据副本，不动正式 units.json）。
        /// 用途：给"2★ 骑士"造一个**没有冲锋槽**的同兵种对照组，用来量出撞击里 +bonus 与蓄势的那一份。
        /// </summary>
        private static UnitCatalog UnitsWithoutCharge(Ctx ctx)
        {
            IDictionary<string, object> copy = DeepCopyDict(ctx.UnitsDict);
            IDictionary<string, object> row = FindUnitRow(copy, Knight);
            List<object> skills = row != null ? JVal.List(row, "skills") : null;
            if (skills != null)
            {
                for (int i = 0; i < skills.Count; i++)
                {
                    IDictionary<string, object> s = JVal.AsDict(skills[i]);
                    if (s != null && JVal.Str(s, "id", "") == "charge") s["unlock_star"] = 3L;
                }
            }
            return UnitCatalog.FromDict(copy, ctx.Rules, new List<string>());
        }

        /// <summary>
        /// 测试专用数据副本：把冲锋冷却改成 <paramref name="seconds"/>（正式数据不动）。
        /// 用途：让"第二次冲锋"落在仍在攻击距离外的时刻，才能干净地量出"蓄势 + 撞击"。
        /// </summary>
        private static UnitCatalog UnitsWithChargeCooldown(Ctx ctx, double seconds)
        {
            IDictionary<string, object> copy = DeepCopyDict(ctx.UnitsDict);
            IDictionary<string, object> row = FindUnitRow(copy, Knight);
            List<object> skills = row != null ? JVal.List(row, "skills") : null;
            if (skills != null)
            {
                for (int i = 0; i < skills.Count; i++)
                {
                    IDictionary<string, object> s = JVal.AsDict(skills[i]);
                    if (s == null || JVal.Str(s, "id", "") != "charge") continue;
                    IDictionary<string, object> timing = JVal.Dict(s, "timing");
                    if (timing != null) timing["cooldown"] = seconds;
                }
            }
            return UnitCatalog.FromDict(copy, ctx.Rules, new List<string>());
        }

        /// <summary>
        /// 按 0.05s 步进读"这名单位每次出手打出的伤害与时刻"（UnitView.DamageDealt 增量）。
        /// 用 Step 而不是 Run：Run 会触发关卡波次（SpawnDueWaves），检查要的是**干净的一对一**对局。
        /// </summary>
        private static List<Hit> CollectHits(BattleSim battle, int unitId, double seconds, int maxHits,
            double step = 0.05)
        {
            var hits = new List<Hit>();
            double last = DamageDealtOf(battle, unitId);
            double end = battle.Time + seconds;
            int guard = 0;
            while (battle.Time < end - 1e-9 && !battle.Finished && guard++ < 40000)
            {
                battle.Step(Math.Min(step, end - battle.Time));
                double now = DamageDealtOf(battle, unitId);
                if (now > last + 1e-9)
                {
                    hits.Add(new Hit
                    {
                        Damage = now - last,
                        Time = battle.Time,
                        Snapshot = RosterText(battle),
                    });
                    last = now;
                    if (hits.Count >= maxHits) break;
                }
            }
            return hits;
        }

        private static double DamageDealtOf(BattleSim battle, int unitId)
        {
            UnitView v = UnitOf(battle, unitId);
            return v != null ? v.DamageDealt : 0.0;
        }

        private static UnitView UnitOf(BattleSim battle, int unitId)
        {
            UnitView[] units = battle.View().Units;
            for (int i = 0; i < units.Length; i++)
                if (units[i].Id == unitId) return units[i];
            return null;
        }

        private static string Describe(IReadOnlyList<SpawnEntry> list)
        {
            var parts = new List<string>();
            for (int i = 0; i < list.Count; i++) parts.Add(list[i].UnitId + "×" + list[i].Count);
            return string.Join("+", parts);
        }

        private static string Describe(CardDef card, bool upgraded)
        {
            var parts = new List<string>();
            var list = card.ProductionEntriesOf(upgraded);
            for (int i = 0; i < list.Count; i++) parts.Add(list[i].Describe());
            return (card.ProductionModeOf(upgraded) + ":" + string.Join("+", parts)).TrimEnd(':');
        }

        private static string DescribeHits(List<Hit> hits)
        {
            var parts = new List<string>();
            for (int i = 0; i < hits.Count; i++) parts.Add($"{hits[i].Damage:0.##}@{hits[i].Time:0.0}s");
            return "[" + string.Join(",", parts) + "]";
        }

        private static string DescribeHitsFull(List<Hit> hits)
        {
            var parts = new List<string>();
            for (int i = 0; i < hits.Count; i++)
                parts.Add($"{hits[i].Damage:0.##}@{hits[i].Time:0.0}s{{{hits[i].Snapshot}}}");
            return "[" + string.Join(",", parts) + "]";
        }

        private static double Value(List<Hit> hits, int index)
        {
            return index >= 0 && index < hits.Count ? hits[index].Damage : 0.0;
        }

        /// <summary>诊断用：逐帧记录所有单位的掉血（`t=1.2 u#3(-9.25)`）。</summary>
        private static string RosterText(BattleSim battle)
        {
            UnitView[] units = battle.View().Units;
            var parts = new List<string>();
            for (int i = 0; i < units.Length; i++)
            {
                string cc = string.IsNullOrEmpty(units[i].ControlText) || units[i].ControlText == "-"
                    ? "" : "cc:" + units[i].ControlText;
                parts.Add($"#{units[i].Id}({units[i].UnitId})hp{units[i].Hp:0.#}{cc}");
            }
            return string.Join("|", parts);
        }

        private static string Join(int[] values)
        {
            var parts = new List<string>();
            for (int i = 0; i < values.Length; i++) parts.Add(values[i].ToString());
            return string.Join("/", parts);
        }

        private static string Join(double[] values)
        {
            var parts = new List<string>();
            for (int i = 0; i < values.Length; i++) parts.Add(values[i].ToString("0.#"));
            return string.Join("/", parts);
        }

        private static IDictionary<string, object> FindRow(IDictionary<string, object> doc, string arrayKey, string id)
        {
            return FindRowInList(doc, arrayKey, id);
        }

        private static IDictionary<string, object> FindRowInList(IDictionary<string, object> doc, string arrayKey,
            string id)
        {
            List<object> rows = JVal.List(doc, arrayKey);
            if (rows == null) return null;
            for (int i = 0; i < rows.Count; i++)
            {
                IDictionary<string, object> d = JVal.AsDict(rows[i]);
                if (d != null && JVal.Str(d, "id", "") == id) return d;
            }
            return null;
        }

        private static IDictionary<string, object> FindUnitRow(IDictionary<string, object> unitsDict, string id)
        {
            return FindRowInList(unitsDict, "units", id);
        }

        private static void SetFirstSpawnUnit(IDictionary<string, object> card, string unitId)
        {
            // BATON_05B：卡牌产出以 production.entries 为唯一口径；旧 spawn_entries 只作兜底。
            IDictionary<string, object> prod = JVal.Dict(card, "production");
            List<object> entries = prod != null ? JVal.List(prod, "entries") : null;
            if (entries == null || entries.Count == 0) entries = JVal.List(card, "spawn_entries");
            if (entries == null || entries.Count == 0) return;
            IDictionary<string, object> first = JVal.AsDict(entries[0]);
            if (first != null) first["unit_id"] = unitId;
        }

        private static IDictionary<string, object> DeepCopyDict(IDictionary<string, object> src)
        {
            if (src == null) return null;
            var dst = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var kv in src)
            {
                if (kv.Value is IDictionary<string, object> d) dst[kv.Key] = DeepCopyDict(d);
                else if (kv.Value is IEnumerable<object> list && !(kv.Value is string))
                {
                    var copy = new List<object>();
                    foreach (object o in list)
                    {
                        if (o is IDictionary<string, object> od) copy.Add(DeepCopyDict(od));
                        else if (o is IList<object> ol) copy.Add(DeepCopyList(ol));
                        else copy.Add(o);
                    }
                    dst[kv.Key] = copy;
                }
                else dst[kv.Key] = kv.Value;
            }
            return dst;
        }

        private static List<object> DeepCopyList(IList<object> src)
        {
            var copy = new List<object>();
            for (int i = 0; i < src.Count; i++)
            {
                if (src[i] is IDictionary<string, object> od) copy.Add(DeepCopyDict(od));
                else if (src[i] is IList<object> ol) copy.Add(DeepCopyList(ol));
                else copy.Add(src[i]);
            }
            return copy;
        }
    }
}
