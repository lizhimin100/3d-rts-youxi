using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// **一具实体的技能运行时**（2026-12-11 BATON_E）。
    ///
    /// 只做四件事：
    ///   ① 出生时把 `always` 被动折算成平铺/百分比修正（由 BattleSim 读一次）；
    ///   ② 每 tick 推进冷却与持续（`Tick`）；
    ///   ③ 出手/受击时给出"这次打几下 / 这一下乘多少 / 这一下被打掉多少"（纯函数）；
    ///   ④ 被控制打断时把主动技能送进**满冷**（`Interrupt`）。
    ///
    /// 纪律：这里不认任何单位 id，全部读 <see cref="SkillAtom"/> 的六段数据。
    /// </summary>
    public sealed class SkillRuntime
    {
        public readonly List<SkillSlot> Slots = new List<SkillSlot>();
        public readonly int Star;

        // ---- 出生时折算的被动修正（BattleSim 在 AddUnit 里读一次）----
        public double HpFlat;
        public double AtkFlat;
        public double ArmorFlat;
        public double RangeFlat;
        public double MovePct;
        public double AttackPct;
        public double DualPct;
        /// <summary>禁魔领域（全免疫）：出生即开。</summary>
        public bool GrantsStatusImmunity;

        /// <param name="disabledSkillIds">
        /// 未研究的**单位科技技能 id**（BATON_E）：这些技能整条不出现（不折叠被动、不进槽位），
        /// 因为「顶盾 / 民兵训练 / 箭术训练」是付费科技解锁的，不是天生就有。
        /// </param>
        public SkillRuntime(IEnumerable<SkillAtom> atoms, int star, ICollection<string> disabledSkillIds = null)
        {
            Star = Math.Max(star, 1);
            if (atoms == null) return;
            foreach (SkillAtom a in atoms)
            {
                if (a == null) continue;
                if (disabledSkillIds != null && disabledSkillIds.Contains(a.Id)) continue;
                var slot = new SkillSlot { Atom = a };
                Slots.Add(slot);
                if (!a.IsPassive) continue;
                if (a.UnlockStar > Star) continue;
                FoldPassive(a);
            }
        }

        private void FoldPassive(SkillAtom a)
        {
            for (int i = 0; i < a.StatMods.Count; i++)
            {
                SkillStatMod m = a.StatMods[i];
                switch (m.Stat)
                {
                    case SkillStats.Hp: HpFlat += m.Flat; break;
                    case SkillStats.Atk: AtkFlat += m.Flat; break;
                    case SkillStats.Armor: ArmorFlat += m.Flat; break;
                    case SkillStats.Range: RangeFlat += m.Flat; break;
                    case SkillStats.MoveSpeed: MovePct += m.Pct; break;
                    case SkillStats.AttackSpeed: AttackPct += m.Pct; break;
                    case SkillStats.DualSpeed: DualPct += m.Pct; break;
                }
            }
            if (a.HasMechanic(SkillMechanics.StatusImmunity)) GrantsStatusImmunity = true;
        }

        /// <summary>某个槽是否对本星级生效（2★ 冲锋在 1★ 时不存在）。</summary>
        public bool IsUnlocked(SkillSlot slot) => slot.Atom.UnlockStar <= Star;

        /// <summary>
        /// 每 tick 推进：冷却倒计时、持续到期、连续移动蓄势累计。
        /// <paramref name="movingFast"/> = 本 tick 是否在真的移动（铁骑蓄势的判定输入；
        /// 规则口径是**连续移动**，不额外要求"高速"阈值）。
        /// </summary>
        public void Tick(double dt, bool movingFast)
        {
            for (int i = 0; i < Slots.Count; i++)
            {
                SkillSlot s = Slots[i];
                if (!IsUnlocked(s)) continue;
                if (s.CdLeft > 0.0) s.CdLeft = Math.Max(s.CdLeft - dt, 0.0);
                if (s.Active)
                {
                    s.ActiveLeft -= dt;
                    if (s.ActiveLeft <= 1e-9)
                    {
                        s.Active = false;
                        s.ActiveLeft = 0.0;
                        if (s.Atom.Cooldown > 0.0) s.CdLeft = s.Atom.Cooldown;
                    }
                }
                // 高速蓄势：连续满足阈值就累计，中断即清零。
                if (s.Atom.HasMechanic(SkillMechanics.SpeedChargeBonus))
                {
                    if (movingFast) s.HighSpeedSeconds += dt;
                    else s.HighSpeedSeconds = 0.0;
                    if (s.HighSpeedSeconds + 1e-9 >= s.Atom.ChargeMinSeconds)
                        s.PendingMult = s.Atom.ChargeMult;
                }
            }
        }

        /// <summary>
        /// 出手命中后尝试触发 `on_first_hit` 主动技能（顶盾）：
        ///   · 已在持续中 → 不重复（刷新交给冷却）；
        ///   · 冷却未好 → 不触发；
        ///   · 被沉默 / 硬控 → 不能放（`canCast` 由 BattleSim 用控制态算好传进来）。
        /// 返回 true = 这一次真的把盾立起来了。
        /// </summary>
        public SkillSlot TryTriggerOnHit(bool canCast)
        {
            if (!canCast) return null;
            for (int i = 0; i < Slots.Count; i++)
            {
                SkillSlot s = Slots[i];
                if (!IsUnlocked(s)) continue;
                if (!string.Equals(s.Atom.TriggerType, SkillTriggers.OnFirstHit, StringComparison.Ordinal)) continue;
                if (s.Active || s.CdLeft > 0.0) continue;
                s.Active = true;
                s.ActiveLeft = s.Atom.Duration;
                s.FirstHitUsed = true;
                s.HitCounter = 0;
                return s;
            }
            return null;
        }

        /// <summary>
        /// 被打断（硬控 / 沉默 / 定身）：
        ///   · 只打断主动技能，**绝不**碰被动；
        ///   · `movementOnly` = true（定身）时只打断"位移类"主动（冲锋），顶盾照旧；
        ///   · 打断后**直接进满 CD**；`interrupt_cd_refund_pct > 0` 时才退一部分。
        /// 返回被打断的槽数。
        /// </summary>
        public int Interrupt(bool movementOnly)
        {
            int n = 0;
            for (int i = 0; i < Slots.Count; i++)
            {
                SkillSlot s = Slots[i];
                if (!IsUnlocked(s) || s.Atom.IsPassive || !s.Active) continue;
                if (movementOnly && !s.Atom.MovementType) continue;
                s.Active = false;
                s.ActiveLeft = 0.0;
                double refund = s.Atom.InterruptCdRefundPct;
                double cd = s.Atom.Cooldown * (1.0 - (refund > 0.0 ? refund : 0.0));
                s.CdLeft = Math.Max(cd, 0.0);
                n += 1;
            }
            return n;
        }

        /// <summary>这个槽的减伤/增伤是否生效（`Active` 或被动）。</summary>
        public bool IsLive(SkillSlot s)
        {
            if (!IsUnlocked(s)) return false;
            return s.Atom.IsPassive || s.Active;
        }

        /// <summary>
        /// **周期格挡**（顶盾）：受击计数 +1，每到第 N 次：
        ///   伤害 ≤ cap → 归零；否则扣 reduce（纯整数语义）。
        /// 没有生效中的盾 → 原样返回。
        /// </summary>
        public double MitigateIncoming(double damage)
        {
            for (int i = 0; i < Slots.Count; i++)
            {
                SkillSlot s = Slots[i];
                if (!IsLive(s) || !s.Atom.HasMechanic(SkillMechanics.PeriodicHitBlock)) continue;
                s.HitCounter += 1;
                if (s.Atom.BlockEvery <= 0 || s.HitCounter % s.Atom.BlockEvery != 0) continue;
                if (damage <= s.Atom.BlockSmallCap) return 0.0;
                double v = damage - s.Atom.BlockReduce;
                return v > 0.0 ? v : 0.0;
            }
            return damage;
        }

        /// <summary>
        /// 取"下一次攻击的蓄势倍率"（铁骑）：**只读**，不清零。
        /// 为什么拆成两段（KNIGHT_01）：制作人口径是「攻击**实际兑现后**消耗蓄势」——
        /// 出手前先探一次算出这一击的伤害，等这一下真的打到人（伤害进 ApplyDamage）
        /// 再调 <see cref="ConsumePendingMult"/> 清账；0 底线守卫 / 未命中的那一下不该吃蓄势。
        /// </summary>
        public double PeekAttackMult()
        {
            double mult = 1.0;
            for (int i = 0; i < Slots.Count; i++)
            {
                SkillSlot s = Slots[i];
                if (!IsLive(s) || !s.Atom.HasMechanic(SkillMechanics.SpeedChargeBonus)) continue;
                if (s.PendingMult > 1.0) mult *= s.PendingMult;
            }
            return mult;
        }

        /// <summary>
        /// **唯一消耗点**：攻击兑现后清掉蓄势（顺带把连续移动计时归零，需要再走满 min_seconds 才重新蓄）。
        /// 保证一次蓄势只吃一次（普通攻击与冲锋撞击都不许重复消费）。
        /// </summary>
        public void ConsumePendingMult()
        {
            for (int i = 0; i < Slots.Count; i++)
            {
                SkillSlot s = Slots[i];
                if (!IsLive(s) || !s.Atom.HasMechanic(SkillMechanics.SpeedChargeBonus)) continue;
                s.PendingMult = 1.0;
                s.HighSpeedSeconds = 0.0;
            }
        }

        /// <summary>这次攻击要打几发（三连射 = 3；没有该机制 = 1）。</summary>
        public int BurstCount()
        {
            for (int i = 0; i < Slots.Count; i++)
            {
                SkillSlot s = Slots[i];
                if (!IsLive(s) || !s.Atom.HasMechanic(SkillMechanics.BurstAndReload)) continue;
                return Math.Max(s.Atom.BurstCount, 1);
            }
            return 1;
        }

        /// <summary>连射之后的装填倍率（三连射 = 1.5；没有该机制 = 1）。</summary>
        public double ReloadMult()
        {
            for (int i = 0; i < Slots.Count; i++)
            {
                SkillSlot s = Slots[i];
                if (!IsLive(s) || !s.Atom.HasMechanic(SkillMechanics.BurstAndReload)) continue;
                return Math.Max(s.Atom.ReloadMult, 1.0);
            }
            return 1.0;
        }

        /// <summary>
        /// 条件加伤（长枪武器 / 窃魔法刃）：**唯一实现**。返回额外平铺伤害 + 额外百分比。
        /// 条件判定只认 <see cref="SkillConditions"/> 的三个词。
        /// </summary>
        public void ConditionalBonus(UnitDef target, out double flat, out double pct)
        {
            flat = 0.0;
            pct = 0.0;
            if (target == null) return;
            for (int i = 0; i < Slots.Count; i++)
            {
                SkillSlot s = Slots[i];
                if (!IsLive(s) || !s.Atom.HasMechanic(SkillMechanics.ConditionalBonusDamage)) continue;
                bool hit;
                switch (s.Atom.Condition)
                {
                    case SkillConditions.TargetSpeedGt:
                        hit = target.MoveSpeed > s.Atom.ConditionValue + 1e-9;
                        break;
                    case SkillConditions.TargetManaOrSummon:
                        hit = target.HasMana || target.IsSummon;
                        break;
                    default:
                        hit = false;
                        break;
                }
                if (!hit) continue;
                flat += s.Atom.ConditionalBonusFlat;
                pct += s.Atom.ConditionalBonusPct;
            }
        }

        /// <summary>有没有可用的冲锋槽（2★ 解锁 + 冷却已好）。</summary>
        public SkillSlot ReadyCharge()
        {
            for (int i = 0; i < Slots.Count; i++)
            {
                SkillSlot s = Slots[i];
                if (!IsUnlocked(s)) continue;
                if (!string.Equals(s.Atom.TriggerType, SkillTriggers.ActiveAuto, StringComparison.Ordinal)) continue;
                if (!s.Atom.HasMechanic(SkillMechanics.TargetedCharge)) continue;
                if (s.Active || s.CdLeft > 0.0) continue;
                return s;
            }
            return null;
        }

        /// <summary>冲锋落地后：记一次施放、进满 CD、退出持续。</summary>
        public void FinishCharge(SkillSlot s)
        {
            if (s == null) return;
            s.CastCount += 1;
            s.Active = false;
            s.ActiveLeft = 0.0;
            s.CdLeft = Math.Max(s.Atom.Cooldown, 0.0);
        }

        /// <summary>调试读数：`shield=on/2.3s/burst=3/charge=1`（截图/自检读运行时真值）。</summary>
        public string Describe()
        {
            if (Slots.Count == 0) return "-";
            var parts = new List<string>(Slots.Count);
            for (int i = 0; i < Slots.Count; i++)
            {
                SkillSlot s = Slots[i];
                if (!IsUnlocked(s))
                {
                    parts.Add($"{s.Atom.Id}:locked");
                    continue;
                }
                string st = s.Active ? $"on/{s.ActiveLeft:0.0}s" : $"cd/{s.CdLeft:0.0}s";
                parts.Add($"{s.Atom.Id}:{st}");
            }
            return string.Join(",", parts);
        }
    }
}
