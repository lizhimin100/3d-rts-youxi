using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 《杀戮尖塔》式 Buff / Debuff 内核（2026-12-05 BATON_9 终版）。
    ///
    /// 与旧 `combat_state` 的分工：
    ///   · 旧条目（attack_up / armor_down …）只是**血条侧的红剑蓝盾简标**，数值修正 ±1；
    ///   · 本内核的 `family = "sts"` 条目是**本体级状态**：力量/敏捷按层数加算、虚弱/力竭/脆弱/易伤
    ///     按"持续回合数"倒计时，战斗里实时作用于**己方全部单兵与防御塔**。
    ///
    /// 数据纪律：
    ///   · 效果全部由 `status_effects.json` 的 `ops[]` 描述（stat_add / attack_mult / armor_mult /
    ///     damage_taken_mult / attack_interval_div），C# 只实现这几个**原子操作**；
    ///   · 新增一个状态 = 加一行 JSON + 组合已有 ops，不改任何战斗代码。
    ///
    /// 数学顺序（焊死，唯一实现）：
    ///   攻击：raw = max(0, base + strength)；力竭 → v = raw × 0.75，v &lt; 1 严格 0，否则四舍五入；
    ///   护甲：raw = max(0, base + dexterity)；脆弱 → v = raw × 0.75，v &lt; 1 严格 0，否则四舍五入；
    ///   伤害：eff_atk &lt;= 0 → 0；否则 max(1, eff_atk − eff_arm)；
    ///         易伤 → max(1, Round(base × 1.5))；
    ///   攻速：虚弱 → 攻击间隔 = base_interval / 0.75（连续值，不做取整）。
    /// </summary>
    public static class StatusFamilies
    {
        public const string Legacy = "";
        public const string Sts = "sts";
    }

    /// <summary>层数的语义（决定何时结算、是否留在身上）。</summary>
    public static class StatusStackModes
    {
        /// <summary>层数 = 数值加成，整场战斗常驻（力量 / 敏捷）。</summary>
        public const string Value = "value";
        /// <summary>层数 = 剩余回合数；每回合结束 -1，归零移除（虚弱 / 力竭 / 脆弱 / 易伤）。</summary>
        public const string Rounds = "rounds";
        /// <summary>
        /// 层数 = 数值加成，但**回合结束整条移除**（BATON_12 铁壁 / 重振）：
        /// 层数同时表达"强度"（+2 甲 = 2 层），持续只有 1 回合。
        /// 不能用 rounds 代替 —— 那会让 2 层变成"持续 2 回合"。
        /// </summary>
        public const string Round = "round";
        /// <summary>立即结算，不留在身上（lose_strength / lose_dexterity）。</summary>
        public const string Instant = "instant";
        /// <summary>下回合开始时结算，然后移除（next_turn_gain_* / next_turn_lose_*）。</summary>
        public const string NextTurn = "next_turn";

        public static bool IsValid(string v)
        {
            return v == Value || v == Rounds || v == Round || v == Instant || v == NextTurn;
        }
    }

    /// <summary>原子效果的操作名（唯一词表；新增状态只组合这些词）。</summary>
    public static class StatusOps
    {
        /// <summary>stat_add：给 stat（strength / dexterity）加 per_stack × 层数（可为负）。</summary>
        public const string StatAdd = "stat_add";
        /// <summary>attack_mult：攻击力乘 value（力竭 = 0.75，zero_below=1 时"不满 1 算 0"）。</summary>
        public const string AttackMult = "attack_mult";
        /// <summary>armor_mult：护甲乘 value（脆弱 = 0.75）。</summary>
        public const string ArmorMult = "armor_mult";
        /// <summary>damage_taken_mult：受到伤害乘 value（易伤 = 1.5）。</summary>
        public const string DamageTakenMult = "damage_taken_mult";
        /// <summary>attack_interval_div：攻击间隔 = base / value（虚弱 = 0.75 → 间隔 ×1.333）。</summary>
        public const string AttackIntervalDiv = "attack_interval_div";
        /// <summary>regen_per_sec：每秒回复 value × 层数 点生命（重振）。</summary>
        public const string RegenPerSec = "regen_per_sec";
        /// <summary>heal_mult：所有恢复效果额外 +value（重振 +50% = 0.5）。</summary>
        public const string HealMult = "heal_mult";

        public static bool IsValid(string op)
        {
            return op == StatAdd || op == AttackMult || op == ArmorMult ||
                   op == DamageTakenMult || op == AttackIntervalDiv ||
                   op == RegenPerSec || op == HealMult;
        }
    }

    /// <summary>一条原子效果（`status_effects.json` 的 ops[] 一行）。</summary>
    public sealed class StatusOp
    {
        public string Op = "";
        /// <summary>stat_add 专用：strength / dexterity。</summary>
        public string Stat = "";
        public double PerStack = 1.0;
        public double Value;
        /// <summary>&gt; 0 时启用"乘完低于该值严格算 0"（力竭/脆弱 = 1）。</summary>
        public double ZeroBelow;

        public bool IsValid(out string error)
        {
            error = "";
            if (!StatusOps.IsValid(Op)) { error = $"op={Op} 非法"; return false; }
            if (Op == StatusOps.StatAdd)
            {
                if (Stat != StatusStats.Strength && Stat != StatusStats.Dexterity)
                {
                    error = $"stat={Stat} 非法（strength/dexterity）";
                    return false;
                }
                if (Math.Abs(PerStack) < 1e-9) { error = "per_stack 不能为 0"; return false; }
            }
            else
            {
                if (Value <= 0.0) { error = $"{Op} 的 value 必须 > 0"; return false; }
                if (ZeroBelow < 0.0) { error = "zero_below 不能为负"; return false; }
            }
            return true;
        }
    }

    /// <summary>力量 / 敏捷的 stat 名（与 status id 同名，避免第二套词表）。</summary>
    public static class StatusStats
    {
        public const string Strength = "strength";
        public const string Dexterity = "dexterity";
    }

    /// <summary>
    /// 一具本体（玩家 / 敌人）身上的状态堆：层数、立即结算、下回合结算、回合结束倒计时。
    /// **唯一**运行时容器；单兵身上的状态只是部署时拍下的一份快照（见 BattleSim.SetStatuses）。
    /// </summary>
    public sealed class StatusStack
    {
        private readonly StatusCatalog _catalog;
        private readonly Dictionary<string, int> _stacks =
            new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly List<string> _order = new List<string>();

        public StatusStack(StatusCatalog catalog)
        {
            _catalog = catalog ?? StatusCatalog.Empty;
        }

        public int Count => _order.Count;

        public int Get(string id)
        {
            return !string.IsNullOrEmpty(id) && _stacks.TryGetValue(id, out int n) ? n : 0;
        }

        public bool Has(string id) => Get(id) != 0;

        /// <summary>
        /// 挂一条状态（唯一入口）。按 `stack_mode` 分流：
        ///   · instant  → 立即把 ops 结算进力量/敏捷，不留在身上；
        ///   · next_turn→ 留在身上，下回合开始结算；
        ///   · value    → 层数累加（可被 negative 扣成负值，0 不显示）；
        ///   · rounds   → 持续回合数累加（重复施加叠回合，不做上限截断）。
        /// 返回 false = 状态未注册 / 已禁用 / 层数为 0。
        /// </summary>
        public bool Apply(string id, int stacks)
        {
            if (string.IsNullOrEmpty(id) || stacks == 0) return false;
            StatusDef def = _catalog.Get(id);
            if (def == null || !def.Enabled || def.Family != StatusFamilies.Sts) return false;

            if (def.StackMode == StatusStackModes.Instant)
            {
                ApplyInstant(def, stacks);
                return true;
            }

            int n = Get(id);
            if (def.StackMode == StatusStackModes.Rounds)
            {
                // 持续回合数：至少 1 回合；重复施加叠回合。
                n = Math.Max(n, 0) + Math.Abs(stacks);
            }
            else
            {
                // value / next_turn：层数累加（力量可被扣成负值）。
                n += stacks;
            }
            if (!_stacks.ContainsKey(id)) _order.Add(id);
            _stacks[id] = n;
            if (n == 0) Remove(id);
            return true;
        }

        /// <summary>直接设层数（自检 / 存档恢复用；不做 instant 分流）。</summary>
        public void Set(string id, int stacks)
        {
            StatusDef def = _catalog.Get(id);
            if (def == null || !def.Enabled || def.Family != StatusFamilies.Sts) return;
            if (stacks == 0) { Remove(id); return; }
            if (!_stacks.ContainsKey(id)) _order.Add(id);
            _stacks[id] = stacks;
        }

        public bool Remove(string id)
        {
            if (!_stacks.Remove(id)) return false;
            _order.Remove(id);
            return true;
        }

        public void Clear()
        {
            _stacks.Clear();
            _order.Clear();
        }

        /// <summary>
        /// 回合开始：结算全部 `next_turn` 状态（获得/失去力量敏捷），然后移除它们。
        /// 调用时机 = 每轮规划开始（抽意图之前）。
        /// </summary>
        public void BeginRound()
        {
            var pending = new List<string>();
            for (int i = 0; i < _order.Count; i++)
            {
                StatusDef def = _catalog.Get(_order[i]);
                if (def != null && def.Family == StatusFamilies.Sts &&
                    def.StackMode == StatusStackModes.NextTurn)
                    pending.Add(_order[i]);
            }
            for (int i = 0; i < pending.Count; i++)
            {
                StatusDef def = _catalog.Get(pending[i]);
                int stacks = Get(pending[i]);
                if (def != null && stacks != 0) ApplyInstant(def, stacks);
                Remove(pending[i]);
            }
        }

        /// <summary>
        /// 回合结束：全部 `rounds` 状态层数 -1，归零移除。
        /// 调用时机 = 本轮战斗结算之后（下一轮规划之前）。
        /// </summary>
        public void EndRound()
        {
            var reachedZero = new List<string>();
            for (int i = 0; i < _order.Count; i++)
            {
                string id = _order[i];
                StatusDef def = _catalog.Get(id);
                if (def == null || def.Family != StatusFamilies.Sts) continue;
                if (def.StackMode == StatusStackModes.Round)
                {
                    // 单回合状态：不看层数，整条移除（铁壁 / 重振）。
                    reachedZero.Add(id);
                    continue;
                }
                if (def.StackMode != StatusStackModes.Rounds) continue;
                int n = Get(id) - 1;
                if (n <= 0) reachedZero.Add(id);
                else _stacks[id] = n;
            }
            for (int i = 0; i < reachedZero.Count; i++) Remove(reachedZero[i]);
        }

        /// <summary>快照（0 层绝不出现；顺序 = 施加顺序，界面按它排队画图标）。</summary>
        public List<ActiveStatus> Snapshot()
        {
            var list = new List<ActiveStatus>(_order.Count);
            for (int i = 0; i < _order.Count; i++)
            {
                int n = Get(_order[i]);
                if (n == 0) continue;
                list.Add(new ActiveStatus(_order[i], n));
            }
            return list;
        }

        /// <summary>调试文本：`strength×2,weak×1`（空 = "-"）。</summary>
        public string Describe()
        {
            var list = Snapshot();
            return StatusCatalog.Describe(list);
        }

        private void ApplyInstant(StatusDef def, int stacks)
        {
            for (int i = 0; i < def.Ops.Count; i++)
            {
                StatusOp op = def.Ops[i];
                if (op.Op != StatusOps.StatAdd) continue;
                int delta = (int)Math.Round(op.PerStack * stacks, MidpointRounding.AwayFromZero);
                if (delta == 0) continue;
                int n = Get(op.Stat) + delta;
                if (n == 0) Remove(op.Stat);
                else
                {
                    if (!_stacks.ContainsKey(op.Stat)) _order.Add(op.Stat);
                    _stacks[op.Stat] = n;
                }
            }
        }
    }

    /// <summary>
    /// 玩家本体（指挥官）的运行时状态容器。
    ///
    /// 玩家没有"血条实体"以外的战斗数据，但《杀戮尖塔》式 Buff/Debuff 必须挂在**本体**上，
    /// 所以这里只装一份 <see cref="StatusStack"/>：规划期可查看、开战部署时拍给全部己方单位/塔、
    /// 回合结束倒计时。
    /// </summary>
    public sealed class PlayerBodyState
    {
        public readonly StatusStack Statuses;

        public PlayerBodyState(StatusCatalog catalog)
        {
            Statuses = new StatusStack(catalog);
        }

        public void BeginRound() => Statuses.BeginRound();
        public void EndRound() => Statuses.EndRound();
        public List<ActiveStatus> Snapshot() => Statuses.Snapshot();
    }

    /// <summary>
    /// 一组状态的**数值投影**（给伤害/攻速/护甲计算用；不持有状态本身）。
    /// </summary>
    public struct StatusAggregate
    {
        public double Strength;
        public double Dexterity;
        /// <summary>是否带力竭（攻击 ×0.75）。</summary>
        public bool Exhausted;
        /// <summary>是否带脆弱（护甲 ×0.75）。</summary>
        public bool Frail;
        /// <summary>是否带易伤（受伤 ×1.5）。</summary>
        public bool Vulnerable;
        /// <summary>是否带虚弱（攻击间隔 ÷0.75）。</summary>
        public bool Weak;
        public double AttackMult;
        public double ArmorMult;
        public double DamageTakenMult;
        public double AttackIntervalDiv;
        public double AttackZeroBelow;
        public double ArmorZeroBelow;
        /// <summary>每秒回复（重振）；0 = 不回血。</summary>
        public double RegenPerSec;
        /// <summary>恢复效果加成（0.5 = +50%）；0 = 无加成。</summary>
        public double HealMult;
    }

    /// <summary>
    /// 聚合与数学（唯一实现）。**绝不允许 Screens 或第二份 C# 重算**。
    /// </summary>
    public static class StatusMath
    {
        public static readonly StatusAggregate Empty = new StatusAggregate
        {
            AttackMult = 1.0,
            ArmorMult = 1.0,
            DamageTakenMult = 1.0,
            AttackIntervalDiv = 1.0,
        };

        /// <summary>把一份状态快照投影成数值。</summary>
        public static StatusAggregate Aggregate(StatusCatalog catalog, IReadOnlyList<ActiveStatus> statuses)
        {
            StatusAggregate a = Empty;
            if (catalog == null || statuses == null || statuses.Count == 0) return a;

            for (int i = 0; i < statuses.Count; i++)
            {
                StatusDef def = catalog.Get(statuses[i].StatusId);
                if (def == null || !def.Enabled || def.Family != StatusFamilies.Sts) continue;
                int stacks = statuses[i].Stacks;
                if (stacks == 0) continue;
                for (int k = 0; k < def.Ops.Count; k++)
                {
                    StatusOp op = def.Ops[k];
                    switch (op.Op)
                    {
                        case StatusOps.StatAdd:
                            if (op.Stat == StatusStats.Strength)
                                a.Strength += op.PerStack * stacks;
                            else if (op.Stat == StatusStats.Dexterity)
                                a.Dexterity += op.PerStack * stacks;
                            break;
                        case StatusOps.AttackMult:
                            a.Exhausted = true;
                            a.AttackMult *= op.Value;
                            if (op.ZeroBelow > 0.0) a.AttackZeroBelow = op.ZeroBelow;
                            break;
                        case StatusOps.ArmorMult:
                            a.Frail = true;
                            a.ArmorMult *= op.Value;
                            if (op.ZeroBelow > 0.0) a.ArmorZeroBelow = op.ZeroBelow;
                            break;
                        case StatusOps.DamageTakenMult:
                            a.Vulnerable = true;
                            a.DamageTakenMult *= op.Value;
                            break;
                        case StatusOps.AttackIntervalDiv:
                            a.Weak = true;
                            a.AttackIntervalDiv *= op.Value;
                            break;
                        case StatusOps.RegenPerSec:
                            a.RegenPerSec += op.Value * stacks;
                            break;
                        case StatusOps.HealMult:
                            a.HealMult += op.Value * stacks;
                            break;
                    }
                }
            }
            return a;
        }

        /// <summary>攻击力：`raw = max(0, base + strength)`；力竭 → ×0.75，不满 1 严格 0。</summary>
        public static double EffectiveAttack(double baseAttack, in StatusAggregate a)
        {
            double raw = Math.Max(0.0, baseAttack + a.Strength);
            if (!a.Exhausted) return raw;
            double v = raw * (a.AttackMult > 0.0 ? a.AttackMult : 0.75);
            double floor = a.AttackZeroBelow > 0.0 ? a.AttackZeroBelow : 1.0;
            if (v < floor) return 0.0;
            return RoundToInt(v);
        }

        /// <summary>护甲：`raw = max(0, base + dexterity)`；脆弱 → ×0.75，不满 1 严格 0。</summary>
        public static double EffectiveArmor(double baseArmor, in StatusAggregate a)
        {
            double raw = Math.Max(0.0, baseArmor + a.Dexterity);
            if (!a.Frail) return raw;
            double v = raw * (a.ArmorMult > 0.0 ? a.ArmorMult : 0.75);
            double floor = a.ArmorZeroBelow > 0.0 ? a.ArmorZeroBelow : 1.0;
            if (v < floor) return 0.0;
            return RoundToInt(v);
        }

        /// <summary>
        /// 最终伤害（唯一公式）：
        ///   eff_atk &lt;= 0 → 0（1 攻哨塔力竭后彻底哑火，绝不触发保底 1 伤）；
        ///   base = max(1, eff_atk − eff_arm)；
        ///   易伤 → max(1, Round(base × 1.5))。
        /// </summary>
        public static double FinalDamage(double effectiveAttack, double effectiveArmor,
            bool vulnerable, double vulnerableMult = 1.5)
        {
            if (effectiveAttack <= 0.0) return 0.0;
            double baseDamage = Math.Max(1.0, effectiveAttack - effectiveArmor);
            if (!vulnerable) return baseDamage;
            double mult = vulnerableMult > 1.0 ? vulnerableMult : 1.5;
            return Math.Max(1.0, RoundToInt(baseDamage * mult));
        }

        /// <summary>攻击间隔：虚弱 → base / 0.75（连续值，不取整）。</summary>
        public static double AttackInterval(double baseInterval, in StatusAggregate a)
        {
            double baseValue = Math.Max(baseInterval, 0.05);
            if (!a.Weak) return baseValue;
            double div = a.AttackIntervalDiv > 0.0 ? a.AttackIntervalDiv : 0.75;
            return Math.Max(baseValue / div, 0.05);
        }

        /// <summary>四舍五入（AwayFromZero，与策划口径一致）。</summary>
        public static double RoundToInt(double v)
        {
            return Math.Round(v, MidpointRounding.AwayFromZero);
        }
    }
}
