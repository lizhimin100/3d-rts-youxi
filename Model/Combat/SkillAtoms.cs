using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// **技能触发类型**（六段技能原子 · 第 1 段 `trigger_and_invalidation`）。
    /// </summary>
    public static class SkillTriggers
    {
        /// <summary>常驻被动：出生即生效，整场不结束（长枪武器 / 箭术训练 / 民兵训练）。</summary>
        public const string Always = "always";
        /// <summary>首次出手命中后激活；冷却结束后可**再次**由命中触发（顶盾）。</summary>
        public const string OnFirstHit = "on_first_hit";
        /// <summary>每次出手都触发（保留位，当前数据未用）。</summary>
        public const string OnAttack = "on_attack";
        /// <summary>自动主动：满足条件（星级/目标/冷却）时自行施放（冲锋）。</summary>
        public const string ActiveAuto = "active_auto";

        public static bool IsValid(string v)
        {
            return v == Always || v == OnFirstHit || v == OnAttack || v == ActiveAuto;
        }

        public static string List() => "always/on_first_hit/on_attack/active_auto";
    }

    /// <summary>六段技能原子 · 第 4 段 `stat_mods` 的合法属性名。</summary>
    public static class SkillStats
    {
        public const string Hp = "hp";
        public const string Atk = "atk";
        public const string Armor = "armor";
        public const string Range = "range";
        public const string MoveSpeed = "move_speed";
        public const string AttackSpeed = "attack_speed";
        /// <summary>双速：移动 + 攻击同时生效（顶盾压的就是这一条）。</summary>
        public const string DualSpeed = "dual_speed";

        public static bool IsValid(string v)
        {
            return v == Hp || v == Atk || v == Armor || v == Range ||
                   v == MoveSpeed || v == AttackSpeed || v == DualSpeed;
        }

        public static string List() => "hp/atk/armor/range/move_speed/attack_speed/dual_speed";
    }

    /// <summary>六段技能原子 · 第 5 段 `mechanics` 的合法组件名。</summary>
    public static class SkillMechanics
    {
        /// <summary>周期格挡：每 N 次受击，小伤害归零、大伤害减固定值（顶盾）。</summary>
        public const string PeriodicHitBlock = "periodic_hit_block";
        /// <summary>连射与装填：一次攻击打出 N 发，然后冷却 ×reload_mult（三连射）。</summary>
        public const string BurstAndReload = "burst_and_reload";
        /// <summary>高速蓄势：连续高速移动 ≥ min_seconds，下一次攻击 ×mult（铁骑）。</summary>
        public const string SpeedChargeBonus = "speed_charge_bonus";
        /// <summary>冲锋：朝目标加速突进，撞上时加伤 + 控制（骑士 2★）。</summary>
        public const string TargetedCharge = "targeted_charge";
        /// <summary>条件加伤：目标满足条件时额外伤害（长枪 / 窃魔法刃）。</summary>
        public const string ConditionalBonusDamage = "conditional_bonus_damage";
        /// <summary>状态免疫（禁魔领域）：挡掉一切本体 Buff/Debuff 与常规硬软控。</summary>
        public const string StatusImmunity = "status_immunity";

        public static bool IsValid(string v)
        {
            return v == PeriodicHitBlock || v == BurstAndReload || v == SpeedChargeBonus ||
                   v == TargetedCharge || v == ConditionalBonusDamage || v == StatusImmunity;
        }

        public static string List()
        {
            return "periodic_hit_block/burst_and_reload/speed_charge_bonus/targeted_charge/conditional_bonus_damage/status_immunity";
        }
    }

    /// <summary>条件加伤的判定词表（数据里写字符串，Model 只实现这几个）。</summary>
    public static class SkillConditions
    {
        /// <summary>目标移动速度 &gt; value（长枪武器打骑兵）。</summary>
        public const string TargetSpeedGt = "target_speed_gt";
        /// <summary>目标有魔法池 **或** 带 summon 标签（窃魔法刃）。</summary>
        public const string TargetManaOrSummon = "target_has_mana_or_summon";

        public static bool IsValid(string v)
        {
            return v == TargetSpeedGt || v == TargetManaOrSummon;
        }

        public static string List() => "target_speed_gt/target_has_mana_or_summon";
    }

    /// <summary>一条平铺/百分比属性修正（第 4 段的一行）。</summary>
    public sealed class SkillStatMod
    {
        public string Stat = "";
        public double Flat;
        /// <summary>百分比修正（0.2 = +20%；-0.5 = -50%）。与 flat 同时给时先乘后加。</summary>
        public double Pct;

        public bool Validate(out string error)
        {
            error = "";
            if (!SkillStats.IsValid(Stat)) { error = $"stat={Stat} 非法（{SkillStats.List()}）"; return false; }
            if (Math.Abs(Flat) < 1e-9 && Math.Abs(Pct) < 1e-9) { error = "flat 与 pct 不能同时为 0"; return false; }
            if (Pct < -1.0 || Pct > 5.0) { error = $"pct={Pct} 越界（-1..5）"; return false; }
            return true;
        }
    }

    /// <summary>一条控制效果（第 6 段）：控制类型 + 时长 + 可选的皮相包装。</summary>
    public sealed class SkillControlEffect
    {
        public string CcType = "";
        public double Duration;
        /// <summary>减速通道（仅 slow 有效）。</summary>
        public string Channel = SlowChannels.MoveSpeed;
        /// <summary>减速倍率（0.6 = 乘 0.6）。</summary>
        public double Factor = 1.0;
        public readonly SkinnedStatus Skin = new SkinnedStatus();

        public bool Validate(out string error)
        {
            error = "";
            if (!CcTypes.IsValid(CcType)) { error = $"cc={CcType} 非法（{CcTypes.List()}）"; return false; }
            if (Duration <= 0.0) { error = "duration 必须 > 0"; return false; }
            if (CcType == CcTypes.Slow)
            {
                if (!SlowChannels.IsValid(Channel)) { error = $"channel={Channel} 非法"; return false; }
                if (Factor <= 0.0 || Factor > 1.0) { error = $"factor={Factor} 越界（(0,1]）"; return false; }
            }
            if (!Skin.IsEmpty)
            {
                if (string.IsNullOrEmpty(Skin.NameKey)) { error = "skin_id 给了但缺 name_key"; return false; }
            }
            return true;
        }
    }

    /// <summary>
    /// **六段技能原子**（2026-12-11 BATON_E）：`units.json › units[].skills[]` 的一行。
    ///
    /// 六段：① trigger_and_invalidation ② target_selector ③ timing
    ///       ④ stat_mods ⑤ mechanics ⑥ control_effects（+ 轻量 vfx_hooks）。
    ///
    /// 纪律：`Model/` 只实现这六段里**列出的原子组件**；任何"某个单位特殊"的分支都写回数据。
    /// </summary>
    public sealed class SkillAtom
    {
        public string Id = "";
        public string NameKey = "";
        public string DescKey = "";
        /// <summary>解锁星级（1 = 天生；2 = 2★ 解锁）。</summary>
        public int UnlockStar = 1;

        // ---- ① 触发与失效 ----
        public string TriggerType = SkillTriggers.Always;
        public bool CanBeSilenced = true;
        public int ManaCost;
        /// <summary>失效条件：被打断即进满 CD（这里只记录退款比例，默认 0）。</summary>
        public double InterruptCdRefundPct;
        /// <summary>主动技能是不是"位移类"（定身会打断它，冲锋 = true）。</summary>
        public bool MovementType;

        // ---- ② 目标选择（复用四维过滤器） ----
        public readonly TargetFilter Selector = new TargetFilter { Relation = UnitRelations.Self };
        public int TargetCount = 1;

        // ---- ③ 时机 ----
        public double Duration;
        public double Cooldown;

        // ---- ④⑤⑥ ----
        public readonly List<SkillStatMod> StatMods = new List<SkillStatMod>();
        public readonly List<string> Mechanics = new List<string>();
        public readonly List<SkillControlEffect> ControlEffects = new List<SkillControlEffect>();

        // ---- 机制参数（按 mechanic 名分组；0 = 未配） ----
        public int BlockEvery;
        public double BlockSmallCap;
        public double BlockReduce;
        public int BurstCount;
        public double ReloadMult = 1.0;
        public double ChargeMinSeconds;
        public double ChargeMult = 1.0;
        public double ChargeBonusFlat;
        public string Condition = "";
        public double ConditionValue;
        public double ConditionalBonusFlat;
        public double ConditionalBonusPct;

        // ---- 轻量 VFX 钩子（只是 3D 提示名；Model 零 Godot） ----
        public string VfxOnTrigger = "";
        public string VfxWhileActive = "";
        public string VfxOnExpire = "";

        public bool IsPassive => TriggerType == SkillTriggers.Always;
        public bool IsActive => !IsPassive;
        public bool HasMechanic(string name) => Mechanics.Contains(name);

        public bool Validate(out string error)
        {
            error = "";
            if (string.IsNullOrEmpty(Id)) { error = "缺 id"; return false; }
            if (!SkillTriggers.IsValid(TriggerType)) { error = $"trigger.type={TriggerType} 非法"; return false; }
            if (UnlockStar < 1 || UnlockStar > 3) { error = $"unlock_star={UnlockStar} 越界（1..3）"; return false; }
            if (!Selector.Validate(out string ferr)) { error = $"target：{ferr}"; return false; }
            if (IsActive)
            {
                if (Duration < 0.0) { error = "duration 不能为负"; return false; }
                if (Cooldown < 0.0) { error = "cooldown 不能为负"; return false; }
            }
            for (int i = 0; i < StatMods.Count; i++)
            {
                if (!StatMods[i].Validate(out string serr)) { error = $"stat_mods[{i}]：{serr}"; return false; }
            }
            for (int i = 0; i < Mechanics.Count; i++)
            {
                if (!SkillMechanics.IsValid(Mechanics[i])) { error = $"mechanics[{i}]={Mechanics[i]} 非法"; return false; }
            }
            if (HasMechanic(SkillMechanics.PeriodicHitBlock))
            {
                if (BlockEvery < 1) { error = "periodic_hit_block 缺 every（≥1）"; return false; }
            }
            if (HasMechanic(SkillMechanics.BurstAndReload))
            {
                if (BurstCount < 2) { error = "burst_and_reload 的 burst_count 必须 ≥ 2"; return false; }
                if (ReloadMult < 1.0) { error = "burst_and_reload 的 reload_mult 必须 ≥ 1"; return false; }
            }
            if (HasMechanic(SkillMechanics.SpeedChargeBonus))
            {
                if (ChargeMinSeconds <= 0.0) { error = "speed_charge_bonus 缺 min_seconds"; return false; }
                if (ChargeMult <= 0.0) { error = "speed_charge_bonus 缺 mult"; return false; }
            }
            if (HasMechanic(SkillMechanics.ConditionalBonusDamage))
            {
                if (!SkillConditions.IsValid(Condition)) { error = $"condition={Condition} 非法"; return false; }
            }
            for (int i = 0; i < ControlEffects.Count; i++)
            {
                if (!ControlEffects[i].Validate(out string cerr)) { error = $"control_effects[{i}]：{cerr}"; return false; }
            }
            if (ManaCost < 0) { error = "mana_cost 不能为负"; return false; }
            if (InterruptCdRefundPct < 0.0 || InterruptCdRefundPct > 1.0)
            {
                error = $"interrupt_cd_refund_pct={InterruptCdRefundPct} 越界（0..1）";
                return false;
            }
            return true;
        }
    }

    /// <summary>技能注册表：`units.json › units[].skills[]` 的解析与自检。</summary>
    public static class SkillAtomParser
    {
        public static SkillAtom Parse(IDictionary<string, object> d)
        {
            if (d == null) return null;
            var a = new SkillAtom
            {
                Id = JVal.Str(d, "id", ""),
                NameKey = JVal.Str(d, "name_key", ""),
                DescKey = JVal.Str(d, "desc_key", ""),
                UnlockStar = Math.Max(JVal.Int(d, "unlock_star", 1), 1),
            };

            var trigger = JVal.Dict(d, "trigger");
            if (trigger != null)
            {
                a.TriggerType = JVal.Str(trigger, "type", SkillTriggers.Always);
                // 被动永远不可沉默；主动默认可沉默，可用数据覆盖（长枪 / 三连射这类被动写 false）。
                a.CanBeSilenced = JVal.Bool(trigger, "can_be_silenced", a.TriggerType != SkillTriggers.Always);
                a.ManaCost = JVal.Int(trigger, "mana_cost", 0);
            }
            else
            {
                a.CanBeSilenced = false;
            }

            var target = JVal.Dict(d, "target");
            if (target != null)
            {
                a.Selector.Relation = JVal.Str(target, "relation", UnitRelations.Self);
                AddAll(a.Selector.Natures, JVal.StringArray(target, "natures"));
                AddAll(a.Selector.Planes, JVal.StringArray(target, "planes"));
                AddAll(a.Selector.Roles, JVal.StringArray(target, "roles"));
                a.TargetCount = Math.Max(JVal.Int(target, "count", 1), 1);
            }

            var timing = JVal.Dict(d, "timing");
            if (timing != null)
            {
                a.Duration = JVal.Double(timing, "duration", 0.0);
                a.Cooldown = JVal.Double(timing, "cooldown", 0.0);
                a.InterruptCdRefundPct = JVal.Double(timing, "interrupt_cd_refund_pct", 0.0);
                a.MovementType = JVal.Bool(timing, "movement_type", false);
            }

            var mods = JVal.List(d, "stat_mods");
            if (mods != null)
            {
                foreach (object o in mods)
                {
                    var md = JVal.AsDict(o);
                    if (md == null) continue;
                    a.StatMods.Add(new SkillStatMod
                    {
                        Stat = JVal.Str(md, "stat", ""),
                        Flat = JVal.Double(md, "flat", 0.0),
                        Pct = JVal.Double(md, "pct", 0.0),
                    });
                }
            }

            var mechanics = JVal.List(d, "mechanics");
            if (mechanics != null)
            {
                foreach (object o in mechanics)
                {
                    var mc = JVal.AsDict(o);
                    if (mc == null) continue;
                    string type = JVal.Str(mc, "type", "");
                    if (type.Length == 0) continue;
                    a.Mechanics.Add(type);
                    switch (type)
                    {
                        case SkillMechanics.PeriodicHitBlock:
                            a.BlockEvery = JVal.Int(mc, "every", 1);
                            a.BlockSmallCap = JVal.Double(mc, "small_cap", 0.0);
                            a.BlockReduce = JVal.Double(mc, "reduce", 0.0);
                            break;
                        case SkillMechanics.BurstAndReload:
                            a.BurstCount = JVal.Int(mc, "burst_count", 1);
                            a.ReloadMult = JVal.Double(mc, "reload_mult", 1.0);
                            break;
                        case SkillMechanics.SpeedChargeBonus:
                            a.ChargeMinSeconds = JVal.Double(mc, "min_seconds", 0.0);
                            a.ChargeMult = JVal.Double(mc, "mult", 1.0);
                            a.ChargeBonusFlat = JVal.Double(mc, "bonus_flat", 0.0);
                            break;
                        case SkillMechanics.ConditionalBonusDamage:
                            a.Condition = JVal.Str(mc, "condition", "");
                            a.ConditionValue = JVal.Double(mc, "value", 0.0);
                            a.ConditionalBonusFlat = JVal.Double(mc, "bonus_flat", 0.0);
                            a.ConditionalBonusPct = JVal.Double(mc, "bonus_pct", 0.0);
                            break;
                        case SkillMechanics.TargetedCharge:
                            a.ChargeBonusFlat = JVal.Double(mc, "bonus_flat", a.ChargeBonusFlat);
                            break;
                    }
                }
            }

            var ccs = JVal.List(d, "control_effects");
            if (ccs != null)
            {
                foreach (object o in ccs)
                {
                    var cd = JVal.AsDict(o);
                    if (cd == null) continue;
                    var eff = new SkillControlEffect
                    {
                        CcType = JVal.Str(cd, "cc", ""),
                        Duration = JVal.Double(cd, "duration", 0.0),
                        Channel = JVal.Str(cd, "channel", SlowChannels.MoveSpeed),
                        Factor = JVal.Double(cd, "factor", 1.0),
                    };
                    var skin = JVal.Dict(cd, "skin");
                    if (skin != null)
                    {
                        eff.Skin.SkinId = JVal.Str(skin, "skin_id", "");
                        eff.Skin.NameKey = JVal.Str(skin, "name_key", "");
                        eff.Skin.DescKey = JVal.Str(skin, "desc_key", "");
                        eff.Skin.IconKey = JVal.Str(skin, "icon_key", "");
                    }
                    a.ControlEffects.Add(eff);
                }
            }

            var vfx = JVal.Dict(d, "vfx_hooks");
            if (vfx != null)
            {
                a.VfxOnTrigger = JVal.Str(vfx, "on_trigger", "");
                a.VfxWhileActive = JVal.Str(vfx, "while_active", "");
                a.VfxOnExpire = JVal.Str(vfx, "on_expire", "");
            }
            return a;
        }

        private static void AddAll(List<string> dst, string[] src)
        {
            if (src == null) return;
            for (int i = 0; i < src.Length; i++)
            {
                string v = (src[i] ?? "").Trim();
                if (v.Length > 0) dst.Add(v);
            }
        }
    }

    /// <summary>
    /// 一个技能槽的运行时状态（冷却 / 持续 / 计数）。
    /// </summary>
    public sealed class SkillSlot
    {
        public SkillAtom Atom;
        public bool Active;
        public double ActiveLeft;
        /// <summary>冷却剩余（秒）。打断时直接置满 CD（无可选退款时）。</summary>
        public double CdLeft;
        /// <summary>被格挡 / 连射 / 蓄势的计数器。</summary>
        public int HitCounter;
        public int BurstLeft;
        /// <summary>高速移动累计秒数（speed_charge_bonus）。</summary>
        public double HighSpeedSeconds;
        /// <summary>下一次攻击的蓄势倍率（1 = 无）。</summary>
        public double PendingMult = 1.0;
        /// <summary>冲锋已施放次数（AI 选目标规则：第 1 次 / 第 2 次起）。</summary>
        public int CastCount;
        /// <summary>本轮已经触发过 on_first_hit（用来区分"等冷却重触发"）。</summary>
        public bool FirstHitUsed;
    }
}
