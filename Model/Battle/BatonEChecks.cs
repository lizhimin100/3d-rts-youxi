using System;
using System.Collections.Generic;
using Vec2 = System.Numerics.Vector2;

namespace WarIsland.Model
{
    /// <summary>
    /// **BATON_E 专项自检**（2026-12-11）：60 秒僵持平局 / 四维标签 / 三阶控制矩阵 /
    /// 六段技能原子 / 付费科技 双入口。
    ///
    /// 纪律（与其它 baton 自检一致）：
    ///   · 全部调用生产代码（BattleSim / ControlState / SkillRuntime / TechCatalog / RunState）；
    ///   · 每条都带**反向验错**（把规则改坏必须打红）；
    ///   · 这里不重推任何公式 —— 只喂数据、读运行时真值。
    /// </summary>
    public static class BatonEChecks
    {
        public static CheckReport Run(
            IDictionary<string, object> unitsDict,
            IDictionary<string, object> combatDict,
            IDictionary<string, object> planningDict,
            IDictionary<string, object> levelsDict,
            IDictionary<string, object> shellsDict,
            IDictionary<string, object> layoutsDict,
            IDictionary<string, object> tuningDict,
            IDictionary<string, object> statusesDict,
            IDictionary<string, object> techsDict,
            IDictionary<string, object> runConfigDict,
            IDictionary<string, object> scrollsDict,
            IDictionary<string, object> eventsDict,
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
            var techs = techsDict != null ? TechCatalog.FromDict(techsDict, notes) : TechCatalog.Empty;

            report.Expect(units.Validate().Count == 0, "BATON_E：units.json 结构合法（含四维标签 / 六段技能）",
                units.Validate().Count > 0 ? units.Validate()[0] : "");
            var techErrors = techs.Validate();
            report.Expect(techErrors.Count == 0, "BATON_E：techs.json 结构合法（15 条 / 前置链无环）",
                techErrors.Count > 0 ? techErrors[0] : "");
            report.Expect(techs.Count == 15, "BATON_E：付费科技正好 15 条（12 通用 + 3 单位）", $"count={techs.Count}");

            RunDraw(report, units, rules, planning, levels, levelsDict, shellsDict, layoutsDict, tuningDict, statuses, levelId);
            RunFourDimTags(report, units);
            RunControlMatrix(report, units);
            RunSkillAtoms(report, units);
            RunTechs(report, units, techs, planning, levels, runConfigDict, scrollsDict, eventsDict, notes);
            RunChargeTargeting(report, units, rules, planning, levels, levelsDict, shellsDict, layoutsDict, tuningDict, statuses, levelId);
            _ = notes;
            return report;
        }

        // =====================================================================
        // ① 60 秒僵持平局（0 光点 / 0 本体血 / 无狂暴）
        // =====================================================================
        private static void RunDraw(CheckReport report, UnitCatalog units, CombatRules rules,
            PlanningConfig planning, LevelSet levels, IDictionary<string, object> levelsDict,
            IDictionary<string, object> shells, IDictionary<string, object> layouts,
            IDictionary<string, object> tuningDict, StatusCatalog statuses, string levelId)
        {
            var tuning = BattleTuning.FromDict(tuningDict);
            LevelDef level = levels.Get(levelId) ?? (levels.Levels.Count > 0 ? levels.Levels[0] : null);
            if (level == null) { report.Expect(false, "BATON_E 平局：找到关卡 " + levelId); return; }
            BattleArena arena = ArenaFor(level, units, levelsDict, shells, layouts, tuningDict);
            if (arena == null) { report.Expect(false, "BATON_E 平局：战场几何可用"); return; }

            var battle = new BattleSim(units, rules, arena, planning, 7701, tuning, statuses);
            battle.SetBaseHp(level.PlayerBaseHp, level.EnemyBaseHp);
            Vec2 p0 = arena.TileSpawnWorld(0);
            Vec2 e0 = arena.LaneToWorld(level.Battlefield.DeployEnemy, 0.0);
            // 双方各 1 名皇家骑士：3 攻 vs 3 甲 → 每 2.2 秒 1 点，60 秒打不死（真僵持）。
            int pid = battle.AddUnit(0, "alliance_royal_knight", 1, p0.X, p0.Y);
            int eid = battle.AddUnit(1, "alliance_royal_knight", 1, e0.X, e0.Y);
            battle.BeginFormation(0.0);
            battle.Run(61.0);

            report.Expect(battle.Draw && battle.Outcome == BattleOutcomes.Draw,
                "BATON_E 平局：60 秒到点双方仍有活实体 → Draw", $"outcome={battle.Outcome} t={battle.Time:0.0}");
            report.Expect(!battle.Berserk, "BATON_E 平局：狂暴段已下线（Berserk 恒 false）");
            report.Expect(battle.AliveEntities(0) > 0 && battle.AliveEntities(1) > 0,
                "BATON_E 平局：双方实体都还在（不是清场）",
                $"{battle.AliveEntities(0)}/{battle.AliveEntities(1)}");

            RoundResult rr = RoundResolver.Settle(0, "draw", battle, tuning,
                level.PlayerBaseHp, level.EnemyBaseHp, true);
            report.Expect(rr.Draw && rr.PlayerBaseDamageApplied <= 1e-9 && rr.EnemyBaseDamageApplied <= 1e-9,
                "BATON_E 平局：0 光点 / 0 本体血", $"{rr.PlayerBaseDamageApplied:0.#}/{rr.EnemyBaseDamageApplied:0.#}");
            report.Expect(rr.DamagePool == 0, "BATON_E 平局：DamagePool = 0（不进分伤）", $"pool={rr.DamagePool}");

            // 反向验错：一方真的死了就不能叫平局。
            var rev = new BattleSim(units, rules, arena, planning, 7702, tuning, statuses);
            rev.SetBaseHp(level.PlayerBaseHp, level.EnemyBaseHp);
            int p2 = rev.AddUnit(0, "alliance_royal_knight", 1, p0.X, p0.Y);
            int e2 = rev.AddUnit(1, "alliance_royal_knight", 1, e0.X, e0.Y);
            rev.DebugSetHp(e2, 1.0);
            rev.BeginFormation(0.0);
            rev.Run(61.0);
            report.Expect(!rev.Draw, "BATON_E 反向验错：一方被打死时不允许判平局",
                $"draw={rev.Draw} outcome={rev.Outcome}");
        }

        // =====================================================================
        // ② 四维标签 + 攻击面覆盖
        // =====================================================================
        private static void RunFourDimTags(CheckReport report, UnitCatalog units)
        {
            UnitDef tower = units.Get("watchtower_bolt");
            report.Expect(tower != null && tower.HasNature(UnitNatures.Structure) && !tower.HasNature(UnitNatures.Ward),
                "BATON_E 四维①：防御塔带 structure（不是空、不是 ward）",
                tower != null ? string.Join("|", tower.Tags) : "missing");

            UnitDef siege = units.Get("alliance_siege_engine");
            UnitDef archer = units.Get("alliance_archer");
            var airOnly = new UnitDef { Id = "probe_air" };
            airOnly.Planes.Add(CombatPlanes.Air);
            bool siegeHitsAir = siege != null && TagMath.CanAttackPlane(siege, airOnly);
            bool archerHitsAir = archer != null && TagMath.CanAttackPlane(archer, airOnly);
            report.Expect(siege != null && !siegeHitsAir && archerHitsAir,
                "BATON_E 四维③：攻城车 ground-only 打不到空中，弓箭手（远程）能打空中",
                $"siege={siegeHitsAir} archer={archerHitsAir}");

            UnitDef footman = units.Get("alliance_footman");
            var air = new UnitDef { Id = "probe_air2" };
            air.Planes.Add(CombatPlanes.Air);
            report.Expect(footman != null && !TagMath.CanAttackPlane(footman, air),
                "BATON_E 四维③：近战默认只打地面");

            // 破法者：对「有魔法池」与「召唤物」都加伤，对普通步兵不加。
            UnitDef spell = units.Get("alliance_spellbreaker");
            UnitDef shaman = units.Get("bandit_chief");
            var summon = new UnitDef { Id = "probe_summon" };
            summon.Tags.Add(UnitNatures.Biological);
            summon.Tags.Add(UnitNatures.Summon);
            summon.Planes.Add(CombatPlanes.Ground);
            double f1 = 0, p1 = 0, f2 = 0, p2 = 0, f3 = 0, p3 = 0;
            if (spell != null)
            {
                var rt = new SkillRuntime(spell.Skills, 1);
                rt.ConditionalBonus(shaman, out f1, out p1);
                rt.ConditionalBonus(summon, out f2, out p2);
                rt.ConditionalBonus(footman, out f3, out p3);
            }
            report.Expect(f1 > 0.0 && f2 > 0.0 && Math.Abs(f3) < 1e-9,
                "BATON_E 窃魔法刃：max_mana>0 与 summon 都加伤，普通兵不加",
                $"mana={f1} summon={f2} plain={f3}");

            // 召唤物必须同时保留基性质 + summon。
            report.Expect(summon.HasNature(UnitNatures.Biological) && summon.IsSummon,
                "BATON_E 四维①：召唤物 = 基性质 + summon（不是二选一）");

            // 过滤器（科技 / 技能共用）唯一实现：ally + melee 命中步兵，不命中弓箭手。
            var meleeFilter = new TargetFilter { Relation = UnitRelations.Ally };
            meleeFilter.Roles.Add(CombatRoles.Melee);
            bool footmanHit = TagMath.Matches(footman, meleeFilter, UnitRelations.Ally);
            bool archerHit = TagMath.Matches(archer, meleeFilter, UnitRelations.Ally);
            report.Expect(footmanHit && !archerHit,
                "BATON_E 四维：ally+melee 过滤器命中步兵 / 不命中弓箭手", $"foot={footmanHit} arch={archerHit}");
        }

        // =====================================================================
        // ③ 三阶控制矩阵：乘算无下限 / 时长叠加与刷新 / 打断满 CD / 免疫
        // =====================================================================
        private static void RunControlMatrix(CheckReport report, UnitCatalog units)
        {
            // ---- 减速乘算、无下限、零安全 ----
            var c = new ControlState();
            c.Apply(Slow("sk_a", 0.5, 2.0));
            c.Apply(Slow("sk_b", 0.5, 2.0));
            report.Expect(Math.Abs(c.ChannelMult(SlowChannels.DualSpeed) - 0.25) < 1e-9,
                "BATON_E 软控：同通道减速乘算（0.5×0.5=0.25，无下限夹）",
                c.ChannelMult(SlowChannels.DualSpeed).ToString("0.000"));
            report.Expect(Math.Abs(c.SafeMoveMult - 0.25) < 1e-9 && !c.MovementBlocked,
                "BATON_E 软控：0.25 倍率仍然能走（不是定身）");

            var zero = new ControlState();
            zero.Apply(Slow("sk_zero", 0.0, 1.0));
            report.Expect(!double.IsNaN(zero.SafeMoveMult) && zero.SafeMoveMult == 0.0 && zero.MovementBlocked,
                "BATON_E 零安全：移动倍率 ≤ 0 → 定身，且不产生 NaN",
                zero.SafeMoveMult.ToString("0.###"));
            var zeroAtk = new ControlState();
            zeroAtk.Apply(SlowAttack("sk_zero_atk", 0.0, 1.0));
            report.Expect(zeroAtk.AttackBlocked && zeroAtk.SafeAttackMult == 0.0,
                "BATON_E 零安全：攻击倍率 ≤ 0 → 缴械（暂停攻击计时，不除零）");

            // ---- 时长叠加 vs 刷新 ----
            var dur = new ControlState();
            dur.Apply(Stun("skill_x", 2.0));
            var addRes = dur.Apply(Stun("skill_y", 3.0));
            ControlInstance inst = dur.Instances[0];
            report.Expect(addRes.DurationAdded && Math.Abs(inst.Remaining - 5.0) < 1e-9,
                "BATON_E 时长叠加：同类型不同 source_skill_id → 时长相加（2+3=5）",
                inst.Remaining.ToString("0.0"));
            var refRes = dur.Apply(Stun("skill_x", 4.0));
            inst = dur.Instances[0];
            report.Expect(refRes.Refreshed && Math.Abs(inst.Remaining - 5.0) < 1e-9 && dur.Instances.Count == 1,
                "BATON_E 刷新：同类型同来源 → max(existing,new)，不自我叠加",
                $"{inst.Remaining:0.0} n={dur.Instances.Count}");

            // ---- 皮相状态：同来源刷新只留 1 图标 ----
            var skin = new ControlState();
            skin.Apply(Slow("thunder", 0.7, 2.0, "thunder_clap"));
            skin.Apply(Slow("thunder", 0.7, 4.0, "thunder_clap"));
            ControlInstance sk = skin.Instances[0];
            report.Expect(skin.Instances.Count == 1 && Math.Abs(sk.Remaining - 4.0) < 1e-9 && sk.Skin.SkinId == "thunder_clap",
                "BATON_E 皮相：同来源重复施加刷新时长且只保留 1 个图标",
                $"n={skin.Instances.Count} left={sk.Remaining:0.0}");
            skin.Apply(Slow("other_source", 0.8, 2.0, "thunder_clap"));
            report.Expect(skin.Instances.Count == 2,
                "BATON_E 皮相：不同 source_skill_id 各自一个图标（不合并）", $"n={skin.Instances.Count}");

            // ---- 硬控打断主动技能 → 满 CD ----
            UnitDef footman = units.Get("alliance_footman");
            SkillAtom shield = footman != null ? footman.SkillById("tech_infantry_shield") : null;
            if (shield == null)
            {
                report.Expect(false, "BATON_E 打断：找得到步兵「顶盾」技能");
            }
            else
            {
                var rt = new SkillRuntime(new List<SkillAtom> { shield }, 1);
                SkillSlot slot = rt.TryTriggerOnHit(true);
                report.Expect(slot != null && slot.Active, "BATON_E 打断：顶盾先能立起来");
                rt.Interrupt(false);
                report.Expect(!rt.Slots[0].Active && Math.Abs(rt.Slots[0].CdLeft - shield.Cooldown) < 1e-9,
                    "BATON_E 打断：硬控打断顶盾 → 直接进满 CD（5 秒）",
                    $"cd={rt.Slots[0].CdLeft:0.0}");

                // 沉默：可沉默技能（顶盾）挡住；不可沉默被动（三连射 / 长枪）照旧。
                var ctrl = new ControlState();
                ctrl.Apply(Silence("sil_probe", 3.0));
                bool shieldCastable = ctrl.CanCast(shield.CanBeSilenced);
                UnitDef xbow = units.Get("alliance_crossbowman");
                SkillAtom triple = xbow != null ? xbow.SkillById("triple_shot") : null;
                UnitDef pike = units.Get("alliance_pikeman");
                SkillAtom spear = pike != null ? pike.SkillById("long_spear") : null;
                bool tripleCastable = ctrl.CanCast(triple != null && triple.CanBeSilenced);
                bool spearCastable = ctrl.CanCast(spear != null && spear.CanBeSilenced);
                report.Expect(!shieldCastable && tripleCastable && spearCastable,
                    "BATON_E 沉默：挡顶盾（can_be_silenced=true），不挡三连射/长枪武器（false）",
                    $"shield={shieldCastable} triple={tripleCastable} spear={spearCastable}");
            }

            // ---- 禁魔领域：吃压制，不吃眩晕/愤怒/胆怯 ----
            var golem = new ControlState { StatusImmune = true };
            ControlApplyResult rStun = golem.Apply(Stun("probe_stun", 2.0));
            ControlApplyResult rSup = golem.Apply(Suppression("probe_sup", 2.0));
            report.Expect(rStun.BlockedByImmunity && !rStun.Applied,
                "BATON_E 禁魔领域：眩晕被完全免疫（不是灰图标）");
            report.Expect(rSup.Applied && golem.HardLocked,
                "BATON_E 禁魔领域：压制穿透免疫并锁死移动/攻击/技能");

            // 本体级状态（力量/愤怒/胆怯）同样被禁魔领域挡住。
            var golemUnit = units.Get("alliance_golem");
            var golemRt = golemUnit != null ? new SkillRuntime(golemUnit.Skills, 1) : null;
            report.Expect(golemRt != null && golemRt.GrantsStatusImmunity,
                "BATON_E 禁魔傀儡：数据驱动的 status_immunity 在出生时开闸");
        }

        // =====================================================================
        // ④ 六段技能原子：8 个联盟单位全部配置齐
        // =====================================================================
        private static void RunSkillAtoms(CheckReport report, UnitCatalog units)
        {
            string[] required = { "alliance_footman", "alliance_pikeman", "alliance_crossbowman", "alliance_archer",
                "alliance_spellbreaker", "alliance_golem", "alliance_knight", "alliance_militia" };
            int ok = 0;
            for (int i = 0; i < required.Length; i++)
            {
                UnitDef u = units.Get(required[i]);
                if (u != null && u.Skills.Count > 0) ok += 1;
            }
            report.Expect(ok == required.Length,
                "BATON_E 技能原子：8 个联盟单位全部由 skills[] 配置（无 if id 分支）", $"{ok}/{required.Length}");

            UnitDef xbow = units.Get("alliance_crossbowman");
            report.Expect(xbow != null && Math.Abs(xbow.ArmorPenFlat) < 1e-9,
                "BATON_E 数值：弩手 legacy 破甲 armor_pen_flat 已归零",
                xbow != null ? xbow.ArmorPenFlat.ToString("0.##") : "missing");

            UnitDef footman = units.Get("alliance_footman");
            SkillAtom shield = footman != null ? footman.SkillById("tech_infantry_shield") : null;
            report.Expect(shield != null && shield.TriggerType == SkillTriggers.OnFirstHit &&
                          Math.Abs(shield.Duration - 6.0) < 1e-9 && Math.Abs(shield.Cooldown - 5.0) < 1e-9 &&
                          shield.CanBeSilenced && shield.HasMechanic(SkillMechanics.PeriodicHitBlock) &&
                          shield.BlockEvery == 3,
                "BATON_E 顶盾：on_first_hit / 6s / CD 5s / 可沉默 / 每 3 次格挡",
                shield != null ? shield.TriggerType : "missing");

            // 周期格挡：每第 3 次受击，≤4 → 0；>4 → 减 3。
            if (shield != null)
            {
                var rt = new SkillRuntime(new List<SkillAtom> { shield }, 1);
                rt.TryTriggerOnHit(true);
                double d1 = rt.MitigateIncoming(2.0);
                double d2 = rt.MitigateIncoming(2.0);
                double d3 = rt.MitigateIncoming(2.0);
                double d4 = rt.MitigateIncoming(9.0);
                report.Expect(Math.Abs(d1 - 2.0) < 1e-9 && Math.Abs(d2 - 2.0) < 1e-9 &&
                              Math.Abs(d3 - 0.0) < 1e-9 && Math.Abs(d4 - 9.0) < 1e-9,
                    "BATON_E 顶盾：第 3 次受击把 ≤4 的伤害归零，第 4 次起重新计数",
                    $"{d1}/{d2}/{d3}/{d4}");
            }

            UnitDef knight = units.Get("alliance_knight");
            SkillAtom charge = knight != null ? knight.SkillById("charge") : null;
            report.Expect(charge != null && charge.UnlockStar == 2 &&
                          charge.MovementType && charge.HasMechanic(SkillMechanics.TargetedCharge) &&
                          charge.ControlEffects.Count == 1 && charge.ControlEffects[0].CcType == CcTypes.Stun,
                "BATON_E 冲锋：2★ 解锁 / 位移类 / 撞击挂眩晕（来自 control_effects 数据）");

            // 1★ 骑士没有冲锋槽位（2★ 才解锁）。
            if (knight != null && charge != null)
            {
                var r1 = new SkillRuntime(knight.Skills, 1);
                var r2 = new SkillRuntime(knight.Skills, 2);
                bool locked1 = true;
                for (int i = 0; i < r1.Slots.Count; i++)
                    if (r1.Slots[i].Atom.Id == "charge" && r1.IsUnlocked(r1.Slots[i])) locked1 = false;
                report.Expect(locked1 && r2.ReadyCharge() != null,
                    "BATON_E 冲锋：1★ 不出现槽位，2★ 冷却好就能起手");
            }
        }

        // =====================================================================
        // ⑤ 科技：资格 / 前置 / 无重复 / 商店 2 位 / 营火付费研究
        // =====================================================================
        private static void RunTechs(CheckReport report, UnitCatalog units, TechCatalog techs,
            PlanningConfig planning, LevelSet levels, IDictionary<string, object> runConfigDict,
            IDictionary<string, object> scrollsDict, IDictionary<string, object> eventsDict,
            List<string> notes)
        {
            var none = new List<string>();
            report.Expect(techs.Get("iron_sword") != null && techs.Get("mithril_sword") != null,
                "BATON_E 科技：通用链 common→rare 注册齐全");
            report.Expect(!techs.IsEligible(techs.Get("steel_sword"), none),
                "BATON_E 科技：前置没研究时 steel_sword 不可研究（资格 = 前置已研究）");
            var afterIron = new List<string> { "iron_sword" };
            report.Expect(techs.IsEligible(techs.Get("steel_sword"), afterIron) &&
                          !techs.IsEligible(techs.Get("iron_sword"), afterIron),
                "BATON_E 科技：研究 iron_sword 后 steel_sword 解锁，且 iron_sword 本身不再出现（去重）");

            // 四维 target_filter：近战攻只加步兵，不加弓箭手。
            double hp = 0, atk = 0, armor = 0, range = 0, mv = 0, ap = 0, dp = 0;
            var researched = new List<string> { "iron_sword" };
            techs.Accumulate(units.Get("alliance_footman"), researched, ref hp, ref atk, ref armor, ref range, ref mv, ref ap, ref dp);
            double footAtk = atk;
            hp = atk = armor = range = mv = ap = dp = 0;
            techs.Accumulate(units.Get("alliance_archer"), researched, ref hp, ref atk, ref armor, ref range, ref mv, ref ap, ref dp);
            report.Expect(footAtk > 0.0 && Math.Abs(atk) < 1e-9,
                "BATON_E 科技：近战攻科技只加近战（步兵 +1 / 弓箭手 0）", $"foot={footAtk} archer={atk}");

            // 单位科技 = 技能开关：没研究就不启用。
            UnitDef footman = units.Get("alliance_footman");
            var disabled = new HashSet<string>(StringComparer.Ordinal) { "tech_infantry_shield" };
            var off = new SkillRuntime(footman.Skills, 1, disabled);
            var on = new SkillRuntime(footman.Skills, 1);
            report.Expect(off.Slots.Count == 0 && on.Slots.Count > 0,
                "BATON_E 单位科技：没研究「顶盾」时那条技能整条不存在",
                $"off={off.Slots.Count} on={on.Slots.Count}");

            // 商店 2 个固定科技位 + 营火付费研究（用真实 RunState）。
            var cfg = RunConfig.FromDict(runConfigDict, notes);
            var scrolls = ScrollCatalog.FromDict(scrollsDict, notes);
            var events = EventCatalog.FromDict(eventsDict, notes);
            RunState run = RunState.Create(cfg, planning, levels, scrolls, events, 424242);
            run.Techs = techs;

            // 沿真实出边走到商店（直接 EnterNode 非相邻节点会被拒，商店就不会被构建）。
            RunNode shopNode = RunNavigator.NavigateTo(run, IsShopNode, 60);
            report.Expect(shopNode != null && run.Shop != null, "BATON_E 科技：沿真实路线抵达营地商店",
                shopNode != null ? $"layer={shopNode.Layer}" : "不可达");

            if (shopNode != null && run.Shop != null)
            {
                int slots = run.Shop.Techs.Count;
                bool genericOk = false;
                bool unitOk = false;
                if (run.Shop != null && run.Shop.Techs.Count >= 1)
                {
                    TechDef d0 = techs.Get(run.Shop.Techs[0].TechId);
                    genericOk = d0 != null && d0.Category == TechCategories.Generic;
                    if (run.Shop.Techs.Count >= 2)
                    {
                        TechDef d1 = techs.Get(run.Shop.Techs[1].TechId);
                        unitOk = d1 != null && d1.Category == TechCategories.Unit;
                    }
                }
                report.Expect(slots == 2 && genericOk && unitOk,
                    "BATON_E 商店：2 个固定科技位（槽 1 通用 / 槽 2 单位）",
                    $"slots={slots} generic={genericOk} unit={unitOk}");
                string tid = slots > 0 ? run.Shop.Techs[0].TechId : "";
                RunActionResult buy = run.BuyShopTech(0);
                report.Expect(buy.Ok && run.HasTech(tid),
                    "BATON_E 商店：买下科技立即写入本局已研究", tid);
                report.Expect(!run.BuyShopTech(0).Ok,
                    "BATON_E 反向验错：同一格不能买第二次（sold）");
                run.LeaveShop();
            }

            RunNode fireNode = RunNavigator.NavigateTo(run, IsCampfireNode, 60);
            report.Expect(fireNode != null && run.Campfire != null, "BATON_E 科技：沿真实路线抵达营火",
                fireNode != null ? $"layer={fireNode.Layer}" : "不可达");
            if (fireNode != null && run.Campfire != null)
            {
                List<TechDef> options = run.EligibleTechs();
                report.Expect(options.Count > 0, "BATON_E 营火：付费研究候选表非空", $"n={options.Count}");
                string pick = "";
                for (int i = 0; i < options.Count; i++)
                    if (string.IsNullOrEmpty(options[i].Prereq)) { pick = options[i].Id; break; }
                if (string.IsNullOrEmpty(pick) && options.Count > 0) pick = options[0].Id;
                int goldBefore = run.Gold;
                RunActionResult res = run.ResearchAtCampfire(pick);
                report.Expect(res.Ok && res.Price == 0 && run.HasTech(pick) && run.Gold == goldBefore,
                    "BATON_06B 营火：免费科研（不扣金）并写入已研究", $"{pick} gold {goldBefore}->{run.Gold} price={res.Price}");
                report.Expect(!run.ResearchAtCampfire(pick).Ok,
                    "BATON_E 反向验错：营火一次只能做一件事（研究后不能再研究）");
                report.Expect(!run.RestAtCampfire().Ok,
                    "BATON_E 反向验错：研究占用了营火主行动，休整被拒");
                run.LeaveCampfire();
            }
        }

        // =====================================================================
        // ⑥ 冲锋 AI 目标规则（第 1 次最近 / 第 2 次起 pop_weight → 低血 → 近）
        // =====================================================================
        private static void RunChargeTargeting(CheckReport report, UnitCatalog units, CombatRules rules,
            PlanningConfig planning, LevelSet levels, IDictionary<string, object> levelsDict,
            IDictionary<string, object> shells, IDictionary<string, object> layouts,
            IDictionary<string, object> tuningDict, StatusCatalog statuses, string levelId)
        {
            var tuning = BattleTuning.FromDict(tuningDict);
            LevelDef level = levels.Get(levelId) ?? (levels.Levels.Count > 0 ? levels.Levels[0] : null);
            if (level == null) { report.Expect(false, "BATON_E 冲锋 AI：找到关卡"); return; }
            BattleArena arena = ArenaFor(level, units, levelsDict, shells, layouts, tuningDict);
            if (arena == null) { report.Expect(false, "BATON_E 冲锋 AI：战场几何可用"); return; }

            var battle = new BattleSim(units, rules, arena, planning, 9911, tuning, statuses);
            battle.SetBaseHp(level.PlayerBaseHp, level.EnemyBaseHp);
            Vec2 p0 = arena.TileSpawnWorld(0);
            Vec2 far = arena.LaneToWorld(level.Battlefield.DeployEnemy, 0.0);
            int kid = battle.AddUnit(0, "alliance_knight", 2, p0.X, p0.Y);
            // A：低人口(1★ 哨兵 = 1) / 低血 6/12；先只放 A，第 1 次冲锋必然选它（当前/最近目标）。
            int a = battle.AddUnit(1, "bandit_sentry", 1, far.X, far.Y);
            battle.DebugSetHp(a, 6.0);
            int first = battle.ChargeTargetProbe(kid, 0);
            // 再放 B：高人口(1★ 掠夺者 = 3) / 8/22，第 2 次起应当越过近处低血 A 去挑 B。
            int b = battle.AddUnit(1, "bandit_plunderer", 1, far.X, far.Y + 6.0);
            battle.DebugSetHp(b, 8.0);
            int second = battle.ChargeTargetProbe(kid, 1);
            report.Expect(first == a, "BATON_E 冲锋 AI：第 1 次取当前/最近目标",
                $"first={first} (near={a})");
            report.Expect(second == b, "BATON_E 冲锋 AI：第 2 次起取 pop_weight 最高（3 > 1）",
                $"second={second} (far/heavy={b})");

            // 同 pop_weight 时取 current_hp 最低：把 B 降血再挑。
            battle.DebugSetHp(b, 5.0);
            int tie = battle.ChargeTargetProbe(kid, 1);
            report.Expect(tie == b, "BATON_E 冲锋 AI：同 pop 取 current_hp 更低者", $"{tie} (b hp=5)");

            // 反向验错：把 A 的血压到 1，B 恢复 22 —— 若规则只看血量就会错，必须仍按 pop 选 B。
            battle.DebugSetHp(a, 1.0);
            battle.DebugSetHp(b, 22.0);
            int again = battle.ChargeTargetProbe(kid, 1);
            report.Expect(again == b, "BATON_E 反向验错：低血但低 pop 的 A 不会被第 2 次冲锋优先",
                $"again={again}");
        }

        // =====================================================================
        // 工具
        // =====================================================================
        private static bool IsShopNode(RunNode n) => n != null && n.Type == RunConfig.TypeShop;
        private static bool IsCampfireNode(RunNode n) => n != null && n.Type == RunConfig.TypeCampfire;

        private static ControlInstance Slow(string source, double factor, double seconds, string skin = "")
        {
            var c = new ControlInstance
            {
                CcType = CcTypes.Slow,
                SourceSkillId = source,
                Duration = seconds,
                Remaining = seconds,
                Factor = factor,
                Channel = SlowChannels.DualSpeed,
            };
            if (!string.IsNullOrEmpty(skin)) c.Skin.SkinId = skin;
            return c;
        }

        private static ControlInstance SlowAttack(string source, double factor, double seconds)
        {
            return new ControlInstance
            {
                CcType = CcTypes.Slow,
                SourceSkillId = source,
                Duration = seconds,
                Remaining = seconds,
                Factor = factor,
                Channel = SlowChannels.AttackSpeed,
            };
        }

        private static ControlInstance Stun(string source, double seconds)
        {
            return new ControlInstance
            {
                CcType = CcTypes.Stun,
                SourceSkillId = source,
                Duration = seconds,
                Remaining = seconds,
            };
        }

        private static ControlInstance Silence(string source, double seconds)
        {
            return new ControlInstance
            {
                CcType = CcTypes.Silence,
                SourceSkillId = source,
                Duration = seconds,
                Remaining = seconds,
            };
        }

        private static ControlInstance Suppression(string source, double seconds)
        {
            return new ControlInstance
            {
                CcType = CcTypes.Suppression,
                SourceSkillId = source,
                Duration = seconds,
                Remaining = seconds,
            };
        }

        private static BattleArena ArenaFor(LevelDef level, UnitCatalog units,
            IDictionary<string, object> levelsDict, IDictionary<string, object> shells,
            IDictionary<string, object> layouts, IDictionary<string, object> tuningDict)
        {
            var levelRow = FindRow(levelsDict, "levels", level.Id);
            return levelRow == null ? null : BattleArena.FromDict(levelRow, shells, layouts, null, units, tuningDict);
        }

        private static IDictionary<string, object> FindRow(IDictionary<string, object> doc, string arrayKey, string id)
        {
            if (doc == null) return null;
            var rows = JVal.List(doc, arrayKey);
            if (rows == null) return null;
            foreach (object o in rows)
            {
                var d = JVal.AsDict(o);
                if (d == null) continue;
                if (string.Equals(JVal.Str(d, "id", ""), id, StringComparison.Ordinal)) return d;
            }
            return null;
        }
    }
}
