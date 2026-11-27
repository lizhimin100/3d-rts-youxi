using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 机制触发时机（全局机制用；建筑效果走 <see cref="TriggerBus"/> 的同名时机）。
    /// 新增卡牌/遗物只加数据，不加 if 分支。
    /// </summary>
    public static class MechanicTriggers
    {
        public const string OnBuild = TriggerBus.OnBuild;
        public const string PlanningEnd = TriggerBus.PlanningEnd;
        public const string BattleStart = TriggerBus.BattleStart;
        public const string OnUnitSpawn = "on_unit_spawn";
        public const string OnKill = "on_kill";
        public const string RoundEnd = "round_end";

        public static bool IsValid(string t)
        {
            return t == OnBuild || t == PlanningEnd || t == BattleStart ||
                   t == OnUnitSpawn || t == OnKill || t == RoundEnd;
        }
    }

    /// <summary>
    /// 一个原子效果：只有"乘/加"两种运算，没有行为代码。
    /// 将来加遗物/策略牌，只需要在数据里组合这些原子。
    /// </summary>
    public sealed class MechanicEffect
    {
        public double AttackMult = 1.0;
        public double ArmorAdd;
        public double MoveMult = 1.0;
        public double DamageTakenMult = 1.0;

        public bool IsIdentity =>
            Math.Abs(AttackMult - 1.0) < 1e-9 &&
            Math.Abs(ArmorAdd) < 1e-9 &&
            Math.Abs(MoveMult - 1.0) < 1e-9 &&
            Math.Abs(DamageTakenMult - 1.0) < 1e-9;

        public ModifierSet ToModifierSet()
        {
            return new ModifierSet
            {
                AttackMult = AttackMult > 0.0 ? AttackMult : 1.0,
                ArmorAdd = ArmorAdd,
                MoveMult = MoveMult > 0.0 ? MoveMult : 1.0,
                DamageTakenMult = DamageTakenMult > 0.0 ? DamageTakenMult : 1.0,
            };
        }
    }

    /// <summary>机制定义：触发时机 + 来源（kind/tag）+ 作用域 + 原子效果。来源只写大类，不写建筑 id。</summary>
    public sealed class MechanicDef
    {
        public string Id = "";
        public string Trigger = MechanicTriggers.PlanningEnd;
        public string SourceKind = "";
        public string SourceTag = "";
        /// <summary>army / adjacent / column / self（只有 army 当前实现）。</summary>
        public string Scope = "army";
        public int Radius = 1;
        public MechanicEffect Effect = new MechanicEffect();
        public string Note = "";
    }

    /// <summary>
    /// 机制总线 —— **全局**数据修饰器的唯一入口。
    ///
    /// 与 <see cref="TriggerBus"/> 的分工（别混）：
    ///   · TriggerBus   —— 建筑给的**格子账本**（粮食层数 / 视野层数），征召瞬间烙印到单位上；
    ///   · MechanicBus  —— 全局被动（遗物/关卡规则），按 trigger 乘到整支军队的修饰器上。
    /// 两个都不认识具体建筑 id，也都不会在战斗里算距离。
    /// </summary>
    public static class MechanicBus
    {
        public static MechanicDef ParseDef(IDictionary<string, object> d, List<string> notes)
        {
            var def = new MechanicDef();
            if (d == null) return def;
            def.Id = JVal.Str(d, "id", "");
            def.Trigger = JVal.Str(d, "trigger", MechanicTriggers.PlanningEnd);
            def.SourceKind = JVal.Str(d, "source_kind", "");
            def.SourceTag = JVal.Str(d, "source_tag", "");
            def.Scope = JVal.Str(d, "scope", "army");
            def.Radius = JVal.Int(d, "radius", 1);
            def.Note = JVal.Str(d, "note", "");
            var eff = JVal.Dict(d, "effect");
            if (eff != null)
            {
                def.Effect.AttackMult = JVal.Double(eff, "attack_mult", 1.0);
                def.Effect.ArmorAdd = JVal.Double(eff, "armor_add", 0.0);
                def.Effect.MoveMult = JVal.Double(eff, "move_mult", 1.0);
                def.Effect.DamageTakenMult = JVal.Double(eff, "damage_taken_mult", 1.0);
            }
            if (notes != null && !MechanicTriggers.IsValid(def.Trigger))
                notes.Add($"机制 {def.Id} 的 trigger={def.Trigger} 非法");
            return def;
        }

        public static List<string> Validate(List<MechanicDef> defs)
        {
            var errors = new List<string>();
            if (defs == null) return errors;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (MechanicDef d in defs)
            {
                if (string.IsNullOrEmpty(d.Id)) errors.Add("机制缺 id");
                else if (!seen.Add(d.Id)) errors.Add($"机制 id 重复：{d.Id}");
                if (!MechanicTriggers.IsValid(d.Trigger))
                    errors.Add($"机制 {d.Id} 的 trigger={d.Trigger} 非法");
                if (d.Scope != "army" && d.Scope != "adjacent" && d.Scope != "column" && d.Scope != "self")
                    errors.Add($"机制 {d.Id} 的 scope={d.Scope} 非法（army/adjacent/column/self）");
                if (d.Radius < 0 || d.Radius > 3)
                    errors.Add($"机制 {d.Id} 的 radius={d.Radius} 越界（0..3）");
                if (d.Effect == null) errors.Add($"机制 {d.Id} 缺 effect");
                else if (d.Effect.AttackMult <= 0.0 || d.Effect.MoveMult <= 0.0 || d.Effect.DamageTakenMult <= 0.0)
                    errors.Add($"机制 {d.Id} 的倍率必须 > 0");
            }
            return errors;
        }

        /// <summary>规划结束：把 trigger=planning_end 的全局机制乘进军队修饰器。</summary>
        public static void ApplyPlanningEnd(
            PlanningConfig cfg,
            BoardArena arena,
            IReadOnlyList<BoardBuilding> buildings,
            ArmyModifiers into)
        {
            if (into == null || cfg == null) return;
            _ = arena;
            _ = buildings;
            foreach (MechanicDef m in cfg.Mechanics)
            {
                if (m.Trigger != MechanicTriggers.PlanningEnd) continue;
                if (m.Effect == null || m.Effect.IsIdentity) continue;
                if (m.Scope == "army") into.Global.Multiply(m.Effect.ToModifierSet());
            }
        }

        /// <summary>战斗开场才生效的机制（遗物/关卡规则），由 ArmyPlan 组装时统一问一次。</summary>
        public static void ApplyBattleStart(PlanningConfig cfg, ArmyModifiers into)
        {
            if (into == null || cfg == null) return;
            foreach (MechanicDef m in cfg.Mechanics)
            {
                if (m.Trigger != MechanicTriggers.BattleStart) continue;
                if (m.Effect == null || m.Effect.IsIdentity) continue;
                if (m.Scope == "army") into.Global.Multiply(m.Effect.ToModifierSet());
            }
        }

        /// <summary>经济建筑每轮产出的 CP（规划期唯一入口）。</summary>
        public static int CollectCp(PlanningConfig cfg, IReadOnlyList<BoardBuilding> buildings)
        {
            int cp = 0;
            if (cfg == null || buildings == null) return cp;
            foreach (BoardBuilding b in buildings)
            {
                if (!cfg.Buildings.TryGetValue(b.DefId, out BuildingDef def)) continue;
                if (def.Kind != BuildingKinds.Economy || def.Economy == null) continue;
                cp += def.Economy.CpOf(b.Star);
            }
            return cp;
        }
    }
}
