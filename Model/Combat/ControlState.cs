using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// **控制与状态类型词表**（2026-12-11 BATON_E，五层优先级金字塔）。
    ///
    /// 优先级从高到低（高者吃低者，不可逆）：
    ///   1. `untargetable`（无法选中）—— 谁都不能把它当目标（连压制也选不中）；
    ///   2. `suppression`（压制）—— **穿透一切免疫**（含傀儡的禁魔领域），锁移动/攻击/技能并打断主动技能；
    ///   3. `status_immunity`（禁魔领域 / 全免疫）—— 挡掉全部本体 Buff/Debuff、魔法技能、
    ///      常规硬控、常规软控；只对 `suppression` 无效；
    ///   4. **硬控**：stun / polymorph / knockup / freeze / petrify —— 锁移动/攻击/技能，
    ///      打断**所有**主动技能（含进行中的顶盾 / 冲锋），**绝不**打断被动；
    ///   5. **软控**：
    ///      · `slow`（减速：move_speed / attack_speed / dual_speed 三通道，**乘算、无下限**；
    ///        最终移动倍率 ≤ 0 → 定身；攻击倍率 ≤ 0 → 缴械，绝不除以 0）；
    ///      · `silence`（沉默）—— 只挡 `can_be_silenced == true` 的技能；
    ///      · `root`（定身）—— 锁移动、打断/阻断"位移类"主动技能（冲锋），
    ///        但允许原地普攻与原地主动技能（顶盾）。
    /// </summary>
    public static class CcTypes
    {
        public const string Untargetable = "untargetable";
        public const string Suppression = "suppression";
        public const string StatusImmunity = "status_immunity";

        public const string Stun = "stun";
        public const string Polymorph = "polymorph";
        public const string Knockup = "knockup";
        public const string Freeze = "freeze";
        public const string Petrify = "petrify";

        public const string Slow = "slow";
        public const string Silence = "silence";
        public const string Root = "root";

        public static bool IsHard(string v)
        {
            return v == Stun || v == Polymorph || v == Knockup || v == Freeze || v == Petrify;
        }

        public static bool IsSoft(string v)
        {
            return v == Slow || v == Silence || v == Root;
        }

        public static bool IsValid(string v)
        {
            return v == Untargetable || v == Suppression || v == StatusImmunity ||
                   IsHard(v) || IsSoft(v);
        }

        public static string List()
        {
            return "untargetable/suppression/status_immunity/stun/polymorph/knockup/freeze/petrify/slow/silence/root";
        }
    }

    /// <summary>减速的三个通道（对应四维标签里的三条速度轴）。</summary>
    public static class SlowChannels
    {
        public const string MoveSpeed = "move_speed";
        public const string AttackSpeed = "attack_speed";
        /// <summary>双速：同时压移动与攻击（顶盾就是这一条）。</summary>
        public const string DualSpeed = "dual_speed";

        public static bool IsValid(string v)
        {
            return v == MoveSpeed || v == AttackSpeed || v == DualSpeed;
        }
    }

    /// <summary>
    /// **皮相状态**（Buff Skin，BATON_E）：把一条通用控制包装成有名字/图标的状态。
    /// 例：`雷霆一击` 包一条 `dual_speed` 减速 —— 数值仍是减速，界面显示的是「雷霆一击」。
    ///
    /// 同一 `skin_id` + 同一 `source_skill_id` 重复施加 = **刷新时长、保留 1 个图标**；
    /// 不同 `source_skill_id` = 各自一个图标，数值**乘算叠加**。
    /// </summary>
    public sealed class SkinnedStatus
    {
        public string SkinId = "";
        /// <summary>文案 key（走 `Content/i18n/ui.csv`，界面不写死中文）。</summary>
        public string NameKey = "";
        public string DescKey = "";
        public string IconKey = "";

        public bool IsEmpty => string.IsNullOrEmpty(SkinId);
    }

    /// <summary>
    /// 一条**控制实例**（不是状态定义，而是"某次施加"的运行时记录）。
    ///
    /// `SourceSkillId` 是时长叠加规则的唯一依据（同类型不同来源 = 叠加时长；
    /// 同类型同来源 = 刷新到 max(existing,new)，绝不自我叠加）。
    /// </summary>
    public sealed class ControlInstance
    {
        public string CcType = "";
        /// <summary>施加者技能 id（`units.json` 的 `skills[].id`）；空 = 无法追溯来源的脚本施加。</summary>
        public string SourceSkillId = "";
        /// <summary>施加者实体 id（报告/自检用）。</summary>
        public int SourceUnitId = -1;
        public double Remaining;
        public double Duration;
        /// <summary>减速倍率：0.7 = 移动/攻速乘 0.7（负 30%）。</summary>
        public double Factor = 1.0;
        /// <summary>减速通道（move_speed / attack_speed / dual_speed）。</summary>
        public string Channel = SlowChannels.MoveSpeed;
        /// <summary>皮相（可为空）。</summary>
        public readonly SkinnedStatus Skin = new SkinnedStatus();
        /// <summary>落地特效提示（`vfx_hooks.on_trigger` 的 3D 提示名；Model 不认识 Godot）。</summary>
        public string VfxCue = "";

        public ControlInstance Clone()
        {
            var c = new ControlInstance
            {
                CcType = CcType,
                SourceSkillId = SourceSkillId,
                SourceUnitId = SourceUnitId,
                Remaining = Remaining,
                Duration = Duration,
                Factor = Factor,
                Channel = Channel,
                VfxCue = VfxCue,
            };
            c.Skin.SkinId = Skin.SkinId;
            c.Skin.NameKey = Skin.NameKey;
            c.Skin.DescKey = Skin.DescKey;
            c.Skin.IconKey = Skin.IconKey;
            return c;
        }

        /// <summary>界面上的一条状态（皮相优先，否则用控制类型本身）。</summary>
        public string DisplayKey => Skin.IsEmpty ? CcType : Skin.SkinId;
        public string IconKey => Skin.IsEmpty ? "" : Skin.IconKey;
    }

    /// <summary>
    /// 一次施加的结论（给技能内核/表现层用）。
    /// </summary>
    public struct ControlApplyResult
    {
        /// <summary>是否真的挂上了（被免疫 / 非法类型 = false）。</summary>
        public bool Applied;
        /// <summary>是否被 `status_immunity` 挡下（免疫读数）。</summary>
        public bool BlockedByImmunity;
        /// <summary>是否叠加了时长（同类型不同来源）。</summary>
        public bool DurationAdded;
        /// <summary>是否刷新（同类型同来源）。</summary>
        public bool Refreshed;
        /// <summary>要不要打断主动技能（硬控 / 沉默 / 定身对位移技能）。</summary>
        public bool InterruptActives;
        /// <summary>只打断"位移类"主动技能（root）。</summary>
        public bool InterruptMovementOnly;
    }

    /// <summary>
    /// **一具实体的控制态**（唯一运行时容器）。
    ///
    /// 数值合成规则（焊死）：
    ///   · 同通道减速 **乘算、无下限**：`mult = Π(instance.Factor)`；
    ///   · 最终移动倍率 ≤ 0 → 定身（movement 完全停），**不做除法**；
    ///   · 最终攻击倍率 ≤ 0 → 缴械（攻击计时暂停），**绝不除以 0**；
    ///   · 皮相不同来源各自一条实例 → 各画一个图标，乘算叠加。
    /// </summary>
    public sealed class ControlState
    {
        /// <summary>全部在身上的控制实例（顺序 = 施加顺序，界面按它排队画图标）。</summary>
        public readonly List<ControlInstance> Instances = new List<ControlInstance>();

        /// <summary>永久/半永久旋转开关：全免疫（禁魔领域）。</summary>
        public bool StatusImmune;
        /// <summary>无法选中（可由技能临时给，也可由 `untargetable` 实例维护）。</summary>
        public bool Untargetable;

        /// <summary>最近一次施加的结论（报告/自检读它）。</summary>
        public ControlApplyResult LastApply;

        /// <summary>
        /// 施加一条控制（**唯一入口**）。规则见 <see cref="CcTypes"/> 的注释与
        /// <see cref="ApplyRules"/>；`interrupt_cd_refund_pct` 由技能内核处理。
        /// </summary>
        public ControlApplyResult Apply(ControlInstance inst)
        {
            var result = default(ControlApplyResult);
            if (inst == null || !CcTypes.IsValid(inst.CcType) || inst.Remaining <= 0.0) return result;

            // ① 压制穿透一切免疫；"挂免疫本身"也不该被自己的免疫挡住。
            if (inst.CcType != CcTypes.Suppression && inst.CcType != CcTypes.StatusImmunity && StatusImmune)
            {
                result.BlockedByImmunity = true;
                LastApply = result;
                return result;
            }

            // ② untargetable 是"持续型开关"，不叠加时长，按 max 刷新。
            if (inst.CcType == CcTypes.Untargetable)
            {
                Untargetable = true;
                result.Applied = true;
            }
            // status_immunity（禁魔领域）也是一条持续型实例：挂上时开闸，到期自动关。
            if (inst.CcType == CcTypes.StatusImmunity) StatusImmune = true;

            // ③ 找同类型实例，套用时叠加/刷新规则。
            //
            // 数值类软控（slow）**按来源分实例**：不同来源各自一条 → 乘算叠加、各画一个图标；
            // 同来源 → 刷新（一条）。非数值类（硬控 / silence / root / suppression）按**类型**合并：
            // 不同来源叠时长、同来源刷新。
            bool numeric = string.Equals(inst.CcType, CcTypes.Slow, StringComparison.Ordinal);
            ControlInstance same = null;
            for (int i = 0; i < Instances.Count; i++)
            {
                if (!string.Equals(Instances[i].CcType, inst.CcType, StringComparison.Ordinal)) continue;
                if (numeric && !string.Equals(Instances[i].SourceSkillId, inst.SourceSkillId,
                        StringComparison.Ordinal)) continue;
                same = Instances[i];
                break;
            }
            if (same == null)
            {
                Instances.Add(inst.Clone());
                result.Applied = true;
            }
            else if (!string.Equals(same.SourceSkillId, inst.SourceSkillId, StringComparison.Ordinal))
            {
                if (numeric)
                {
                    // 数值类不同来源根本走不到这里（上面已经过滤），保底新开一条照样乘算。
                    Instances.Add(inst.Clone());
                    result.Applied = true;
                }
                else
                {
                    // 同类型、不同来源 → 时长相加（两条都压在身上）。
                    same.Remaining += inst.Remaining;
                    same.Duration += inst.Duration;
                    result.DurationAdded = true;
                    result.Applied = true;
                }
            }
            else
            {
                // 同类型、同来源 → 刷新到 max(existing,new)，绝不自我叠加。
                same.Remaining = Math.Max(same.Remaining, inst.Remaining);
                same.Duration = Math.Max(same.Duration, inst.Duration);
                result.Refreshed = true;
                result.Applied = true;
            }

            // ④ 打断结论。
            if (CcTypes.IsHard(inst.CcType))
            {
                result.InterruptActives = true;
            }
            else if (inst.CcType == CcTypes.Silence)
            {
                result.InterruptActives = true;   // 只对 can_be_silenced 的技能生效（技能内核过滤）
            }
            else if (inst.CcType == CcTypes.Root)
            {
                result.InterruptActives = true;
                result.InterruptMovementOnly = true;
            }

            LastApply = result;
            return result;
        }

        /// <summary>到点回收 + 清掉过期实例（每 tick 一次）。</summary>
        public void Tick(double dt)
        {
            if (Instances.Count == 0) return;
            for (int i = 0; i < Instances.Count; i++)
            {
                Instances[i].Remaining -= dt;
            }
            for (int i = Instances.Count - 1; i >= 0; i--)
            {
                if (Instances[i].Remaining > 1e-9) continue;
                if (string.Equals(Instances[i].CcType, CcTypes.Untargetable, StringComparison.Ordinal))
                    Untargetable = false;
                if (string.Equals(Instances[i].CcType, CcTypes.StatusImmunity, StringComparison.Ordinal))
                    StatusImmune = false;
                Instances.RemoveAt(i);
            }
        }

        public bool Has(string ccType)
        {
            for (int i = 0; i < Instances.Count; i++)
            {
                if (string.Equals(Instances[i].CcType, ccType, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        /// <summary>硬控（或压制）在不在身上：锁移动 / 攻击 / 技能。</summary>
        public bool HardLocked
        {
            get
            {
                for (int i = 0; i < Instances.Count; i++)
                {
                    string t = Instances[i].CcType;
                    if (CcTypes.IsHard(t) || t == CcTypes.Suppression) return true;
                }
                return false;
            }
        }

        /// <summary>道法/物理位移被锁（硬控 / 定身 / 压制；减速到 0 另算）。</summary>
        public bool MovementBlocked
        {
            get
            {
                if (HardLocked) return true;
                for (int i = 0; i < Instances.Count; i++)
                {
                    if (string.Equals(Instances[i].CcType, CcTypes.Root, StringComparison.Ordinal)) return true;
                }
                return MoveSpeedMultOf(1.0) <= 1e-9;
            }
        }

        /// <summary>攻击被锁（硬控 / 压制 / 攻击倍率被压到 ≤ 0 = 缴械）。</summary>
        public bool AttackBlocked
        {
            get
            {
                if (HardLocked) return true;
                return AttackSpeedMultOf(1.0) <= 1e-9;
            }
        }

        /// <summary>读**某条通道**的乘算总倍率（无下限；只按通道取）。</summary>
        public double ChannelMult(string channel)
        {
            double mult = 1.0;
            for (int i = 0; i < Instances.Count; i++)
            {
                ControlInstance c = Instances[i];
                if (!string.Equals(c.CcType, CcTypes.Slow, StringComparison.Ordinal)) continue;
                bool hit = string.Equals(c.Channel, channel, StringComparison.Ordinal) ||
                           string.Equals(c.Channel, SlowChannels.DualSpeed, StringComparison.Ordinal);
                if (!hit) continue;
                double f = c.Factor;
                if (double.IsNaN(f) || f < 0.0) f = 0.0;
                mult *= f;
            }
            return mult;
        }

        /// <summary>
        /// 移动倍率（乘算、无下限）：**不夹 0**，定身判定交给 <see cref="MovementBlocked"/>。
        /// 调用方若要一个能乘的数，用 <see cref="SafeMoveMult"/>。
        /// </summary>
        public double MoveSpeedMultOf(double baseMult) => baseMult * ChannelMult(SlowChannels.MoveSpeed);

        /// <summary>攻击倍率（乘算、无下限）。</summary>
        public double AttackSpeedMultOf(double baseMult) => baseMult * ChannelMult(SlowChannels.AttackSpeed);

        /// <summary>移动倍率的安全读数：≤ 0 时返回 0（调用方据此停走，不做除法）。</summary>
        public double SafeMoveMult => Math.Max(ChannelMult(SlowChannels.MoveSpeed), 0.0);

        /// <summary>攻击倍率的安全读数：≤ 0 时返回 0（调用方据此停手，不做除法）。</summary>
        public double SafeAttackMult => Math.Max(ChannelMult(SlowChannels.AttackSpeed), 0.0);

        /// <summary>沉默在不在身上。</summary>
        public bool Silenced => Has(CcTypes.Silence);

        /// <summary>
        /// 一个技能此刻能不能放：
        ///   · 硬控 / 压制 → 一律不能（主动技能被锁）；
        ///   · 沉默 → 只有 `can_be_silenced == false` 的技能能放（被动永远不在此列）。
        /// </summary>
        public bool CanCast(bool canBeSilenced)
        {
            if (HardLocked) return false;
            if (canBeSilenced && Silenced) return false;
            return true;
        }

        /// <summary>位移类主动技能能不能放（定身 / 硬控 / 压制会挡住冲锋）。</summary>
        public bool CanCastMovement(bool canBeSilenced)
        {
            if (!CanCast(canBeSilenced)) return false;
            return !MovementBlocked;
        }

        /// <summary>界面读数：`stunx1.0,慢速(雷霆一击),silence`（顺序 = 施加顺序）。</summary>
        public string Describe()
        {
            if (Instances.Count == 0) return "-";
            var parts = new List<string>(Instances.Count);
            for (int i = 0; i < Instances.Count; i++)
            {
                parts.Add(Instances[i].DisplayKey);
            }
            return string.Join(",", parts);
        }

        /// <summary>清场（新一场战斗重用时）。</summary>
        public void Clear()
        {
            Instances.Clear();
            StatusImmune = false;
            Untargetable = false;
            LastApply = default(ControlApplyResult);
        }
    }
}
