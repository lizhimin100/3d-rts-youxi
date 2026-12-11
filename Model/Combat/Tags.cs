using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// **统一四维标签体系**（2026-12-11 BATON_E）。
    ///
    /// 单位身份、普攻选面、技能目标匹配、科技目标匹配**共用这一套词表与过滤器**，
    /// 不允许任何地方再写 `if (unit.Id == "alliance_footman")` 这种硬编码分支。
    ///
    /// 四个维度：
    ///   ① **性质 Nature（多选数组）**：biological / summon / mechanical / structure / ward
    ///      —— 一个实体可以同时是「生物 + 召唤物」。防御塔**必须**带 `structure`（不是空、不是 ward）。
    ///   ② **关系 Relation（动态）**：enemy / ally / self / neutral —— 由施法者与目标的阵营实时推导。
    ///   ③ **战斗面 Plane**：ground / air / ethereal —— 单位自身占一个面；攻击能打到哪几个面由
    ///      **默认规则 + `attack_plane_override`** 决定（近战只打地面，远程/塔打地面+空中）。
    ///   ④ **职能 Role**：melee / ranged / tower —— 由 `formation_tier` / `is_tower` 推导，不再单独存。
    /// </summary>
    public static class UnitNatures
    {
        public const string Biological = "biological";
        public const string Summon = "summon";
        public const string Mechanical = "mechanical";
        public const string Structure = "structure";
        public const string Ward = "ward";

        public static bool IsValid(string v)
        {
            return v == Biological || v == Summon || v == Mechanical || v == Structure || v == Ward;
        }

        public static string List() => "biological/summon/mechanical/structure/ward";
    }

    public static class UnitRelations
    {
        public const string Enemy = "enemy";
        public const string Ally = "ally";
        public const string Self = "self";
        public const string Neutral = "neutral";

        public static bool IsValid(string v)
        {
            return v == Enemy || v == Ally || v == Self || v == Neutral;
        }

        public static string List() => "enemy/ally/self/neutral";
    }

    public static class CombatPlanes
    {
        public const string Ground = "ground";
        public const string Air = "air";
        public const string Ethereal = "ethereal";

        public static bool IsValid(string v)
        {
            return v == Ground || v == Air || v == Ethereal;
        }

        public static string List() => "ground/air/ethereal";
    }

    public static class CombatRoles
    {
        public const string Melee = "melee";
        public const string Ranged = "ranged";
        public const string Tower = "tower";

        public static bool IsValid(string v)
        {
            return v == Melee || v == Ranged || v == Tower;
        }

        public static string List() => "melee/ranged/tower";
    }

    /// <summary>
    /// 一个**目标过滤器**：四维条件的交集（空数组 = 该维不设限）。
    ///
    /// 唯一用途：普攻选面（`attack_plane_override` 走 <see cref="UnitDef.AttackPlanes"/>）、
    /// 技能目标（`skills[].target_selector`）、科技目标（`techs[].target_filter`）。
    /// 三者读的是同一份匹配函数，禁止各写一份。
    /// </summary>
    public sealed class TargetFilter
    {
        /// <summary>性质（多选，空 = 全部）。</summary>
        public readonly List<string> Natures = new List<string>();
        /// <summary>关系（enemy/ally/self/neutral；默认 enemy）。</summary>
        public string Relation = UnitRelations.Enemy;
        /// <summary>战斗面（多选，空 = 全部）。</summary>
        public readonly List<string> Planes = new List<string>();
        /// <summary>职能（多选，空 = 全部）。</summary>
        public readonly List<string> Roles = new List<string>();

        public static TargetFilter EnemyAll()
        {
            return new TargetFilter { Relation = UnitRelations.Enemy };
        }

        /// <summary>数据自检：词表 + relation 合法性。</summary>
        public bool Validate(out string error)
        {
            error = "";
            for (int i = 0; i < Natures.Count; i++)
            {
                if (!UnitNatures.IsValid(Natures[i])) { error = $"nature={Natures[i]} 非法（{UnitNatures.List()}）"; return false; }
            }
            for (int i = 0; i < Planes.Count; i++)
            {
                if (!CombatPlanes.IsValid(Planes[i])) { error = $"plane={Planes[i]} 非法（{CombatPlanes.List()}）"; return false; }
            }
            for (int i = 0; i < Roles.Count; i++)
            {
                if (!CombatRoles.IsValid(Roles[i])) { error = $"role={Roles[i]} 非法（{CombatRoles.List()}）"; return false; }
            }
            if (!UnitRelations.IsValid(Relation)) { error = $"relation={Relation} 非法（{UnitRelations.List()}）"; return false; }
            return true;
        }

        public string Describe()
        {
            string n = Natures.Count > 0 ? string.Join("|", Natures) : "any";
            string p = Planes.Count > 0 ? string.Join("|", Planes) : "any";
            string r = Roles.Count > 0 ? string.Join("|", Roles) : "any";
            return $"{Relation}/{n}/{p}/{r}";
        }
    }

    /// <summary>
    /// 四维标签的**唯一匹配实现**（单位身份 / 普攻选面 / 技能目标 / 科技目标共用）。
    ///
    /// 纪律：任何"这个技能能不能打到它 / 这条科技加不加它"的问题都必须走这里。
    /// </summary>
    public static class TagMath
    {
        /// <summary>阵营关系（self 优先于 ally）。</summary>
        public static string RelationOf(int sourceSide, int targetSide)
        {
            if (sourceSide < 0 || targetSide < 0) return UnitRelations.Neutral;
            if (sourceSide == targetSide) return UnitRelations.Ally;
            return UnitRelations.Enemy;
        }

        /// <summary>某个过滤器是否命中这个目标（不含"谁打谁"的阵营判定，调用方先给 relation）。</summary>
        public static bool Matches(UnitDef target, TargetFilter filter, string relation)
        {
            if (target == null) return false;
            if (filter == null) return relation == UnitRelations.Enemy;
            if (!string.Equals(filter.Relation, relation, StringComparison.Ordinal)) return false;

            if (filter.Natures.Count > 0)
            {
                bool ok = false;
                for (int i = 0; i < filter.Natures.Count; i++)
                {
                    if (target.HasNature(filter.Natures[i])) { ok = true; break; }
                }
                if (!ok) return false;
            }
            if (filter.Planes.Count > 0)
            {
                bool ok = false;
                for (int i = 0; i < filter.Planes.Count; i++)
                {
                    if (target.HasPlane(filter.Planes[i])) { ok = true; break; }
                }
                if (!ok) return false;
            }
            if (filter.Roles.Count > 0)
            {
                bool ok = false;
                for (int i = 0; i < filter.Roles.Count; i++)
                {
                    if (string.Equals(target.Role, filter.Roles[i], StringComparison.Ordinal)) { ok = true; break; }
                }
                if (!ok) return false;
            }
            return true;
        }

        /// <summary>关系为 enemy 的匹配（普攻索敌用，最热路径）。</summary>
        public static bool MatchesEnemy(UnitDef target, TargetFilter filter)
        {
            return Matches(target, filter, UnitRelations.Enemy);
        }

        /// <summary>
        /// 攻击面判定（默认规则的唯一实现）：
        ///   近战 → 只打 ground；远程 / 塔 → ground + air；有 `attack_plane_override` 时按覆盖写死。
        /// 这里的"攻击面"已经包含在 <see cref="UnitDef.AttackPlanes"/> 里，这个方法只是可读的包装。
        /// </summary>
        public static bool CanAttackPlane(UnitDef attacker, UnitDef target)
        {
            if (attacker == null || target == null) return false;
            for (int i = 0; i < attacker.AttackPlanes.Count; i++)
            {
                if (target.HasPlane(attacker.AttackPlanes[i])) return true;
            }
            return false;
        }
    }
}
