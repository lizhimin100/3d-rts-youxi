using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>一条分伤落点的结果（先扣格挡，再扣血）。</summary>
    public readonly struct AllocationHit
    {
        public readonly int Index;
        public readonly string EnemyId;
        public readonly int Requested;
        public readonly int BlockAbsorbed;
        public readonly int HpLost;
        public readonly int HpBefore;
        public readonly int HpAfter;
        public readonly int BlockBefore;
        public readonly int BlockAfter;
        public readonly bool Killed;
        /// <summary>BATON_06PD：经 alert 等被动减伤后真正生效的伤害（commit 后用）。</summary>
        public readonly int Effective;

        public AllocationHit(int index, string enemyId, int requested, int blockAbsorbed, int hpLost,
            int hpBefore, int hpAfter, int blockBefore, int blockAfter, bool killed, int effective = 0)
        {
            Index = index;
            EnemyId = enemyId ?? "";
            Requested = requested;
            BlockAbsorbed = blockAbsorbed;
            HpLost = hpLost;
            HpBefore = hpBefore;
            HpAfter = hpAfter;
            BlockBefore = blockBefore;
            BlockAfter = blockAfter;
            Killed = killed;
            Effective = effective;
        }
    }

    /// <summary>确认分伤的结果（桥/自检/表现层唯一的读口）。</summary>
    public sealed class AllocationResult
    {
        public bool Ok;
        public string Reason = "ok";
        public int TotalApplied;
        public int KilledCount;
        /// <summary>BATON_06PD：Boss 阵亡时被连带击溃的其余敌人本体数（summon_minions 溃散）。</summary>
        public int RoutedMinions;
        public readonly List<AllocationHit> Hits = new List<AllocationHit>();

        public static AllocationResult Fail(string reason)
        {
            return new AllocationResult { Ok = false, Reason = reason ?? "rejected" };
        }
    }

    /// <summary>
    /// 战后「光点拖拽 / 点选 + 数字分配」的**唯一草稿**（2026-11-28 第 5 棒；
    /// 2026-12-12 BATON_F_FIX 改成**允许溢出击杀 Overkill**）。
    ///
    /// 为什么要 Model 侧草稿而不是界面自己算：
    ///   · 两条输入路径（拖光点 1 点 / 图标下 [−] n [+] [满]）必须共享同一份数，
    ///     否则"界面显示 5、Model 认为 3"这种漂移一定发生；
    ///   · 所有拒绝理由都在这里给（已致死 / 已阵亡 / 负数 / 超池），
    ///     界面只把 reason 翻成一句 Toast，不重推规则。
    ///
    /// 不变式（自检逐条反着验）：
    ///   ① **允许溢出击杀**：只要这名敌人还没被凑够致死伤（`Alloc &lt; Cap`），
    ///      就必须无条件接受任意更大的分配 —— 单兵是最小分配单元、不可再拆，
    ///      残血 1~5 HP 的敌人也必须能被一整名士兵砸死。旧版的 `amount &gt; Cap` 直接
    ///      拒绝，导致"剩 1 血反而谁也派不上去"，这是本次修的那条真 bug；
    ///   ② 只有当 `Alloc &gt;= Cap`（已经必死）时，才以 `lethal_enough` 温和拒绝继续堆叠；
    ///   ③ 全部敌人的分配之和 ≤ Pool（**绝不超额**）；
    ///   ④ 已阵亡的敌人分配恒为 0，且不许被设置；
    ///   ⑤ 确认时要么点数分完，要么**每个存活敌人都已经够了**（剩下的点数无处可用）。
    /// </summary>
    public sealed class DamageAllocation
    {
        /// <summary>可用点数（= 幸存单兵 pop_weight 合计；不再按敌人可吸收量封顶 —— 溢出击杀允许）。</summary>
        public readonly int Pool;
        /// <summary>每个敌人的当前分配（下标 = 敌人本体在编组里的顺序）。</summary>
        public readonly int[] Alloc;
        /// <summary>每个敌人**致死阈值**（Hp + Block）：达到即"已经够了"，再堆就是浪费。</summary>
        public readonly int[] Cap;
        public readonly bool[] Alive;
        public readonly string[] Ids;
        public readonly string[] NameKeys;
        public readonly int[] Hp;
        public readonly int[] MaxHp;
        public readonly int[] Block;
        public readonly int[] Threat;
        /// <summary>BATON_06PD：alert 被动是否对本轮草稿生效（只读预览副本；确认提交才由 EnemyRun 消耗本体 Alert）。</summary>
        public readonly bool[] AlertActive;
        public readonly double AlertMult;

        public int Allocated { get; private set; }
        public int Remaining => Pool - Allocated;
        /// <summary>草稿里还有没发射的分配（分批点杀时用来判断是否真的收尾）。</summary>
        public bool HasDraftPoints
        {
            get
            {
                for (int i = 0; i < Alloc.Length; i++) if (Alloc[i] > 0) return true;
                return false;
            }
        }
        /// <summary>草稿还在（确认后置 false）。</summary>
        public bool Pending = true;
        /// <summary>最近一次操作的原因（ok / over_pool / dead_target / negative / lethal_enough）。</summary>
        public string LastReason = "ok";

        public DamageAllocation(int pool, IReadOnlyList<EnemyBodyState> bodies, double alertMult = 0.5)
        {
            int n = bodies != null ? bodies.Count : 0;
            AlertMult = alertMult;
            Alloc = new int[n];
            Cap = new int[n];
            Alive = new bool[n];
            Ids = new string[n];
            NameKeys = new string[n];
            Hp = new int[n];
            MaxHp = new int[n];
            Block = new int[n];
            Threat = new int[n];
            AlertActive = new bool[n];
            for (int i = 0; i < n; i++)
            {
                EnemyBodyState b = bodies[i];
                AlertActive[i] = b.Alive && b.HasPassive(EnemyPassives.Alert) && !b.AlertConsumed;
                Ids[i] = b.Def != null ? b.Def.Id : "";
                NameKeys[i] = b.Def != null ? b.Def.I18nName : "";
                Hp[i] = b.Hp;
                MaxHp[i] = b.MaxHp;
                Block[i] = b.Block;
                Threat[i] = b.Def != null ? b.Def.Threat : 1;
                Alive[i] = b.Alive;
                Cap[i] = b.Alive ? Math.Max(b.Hp, 0) + Math.Max(b.Block, 0) : 0;
                // alert：致死阈值按「先 50% 减伤」折算所需原始分配额，[满]/自动分配才能真正打死。
                if (AlertActive[i] && AlertMult > 0.0 && Cap[i] > 0)
                    Cap[i] = (int)Math.Ceiling(Cap[i] / AlertMult);
            }
            // BATON_F_FIX：**不再**把池子压到"敌人总共能吸收的点数"。
            // 单兵不可拆，压下去就会出现"1 血敌人 + 全体 4 点光点 = 一个也派不上"的死局。
            // 溢出的部分在确认时自然作废（伤害不结转），这才是 Overkill 的正确口径。
            Pool = Math.Max(0, pool);
        }

        public int Count => Alloc.Length;
        public bool AnyAlive
        {
            get
            {
                for (int i = 0; i < Alive.Length; i++) if (Alive[i]) return true;
                return false;
            }
        }

        /// <summary>存活敌人数（[满] / 一键全部轰击的分支依据）。</summary>
        public int AliveCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Alive.Length; i++) if (Alive[i]) n += 1;
                return n;
            }
        }

        /// <summary>这一名敌人是否已经"必死"（分配 ≥ 致死阈值）。</summary>
        public bool IsLethal(int index)
        {
            if (index < 0 || index >= Alloc.Length) return false;
            return Alive[index] && Alloc[index] >= Cap[index];
        }

        /// <summary>所有存活敌人都已经够了（再分就是纯浪费）。</summary>
        public bool AllLethal()
        {
            bool any = false;
            for (int i = 0; i < Alloc.Length; i++)
            {
                if (!Alive[i]) continue;
                any = true;
                if (Alloc[i] < Cap[i]) return false;
            }
            return any;
        }

        /// <summary>现在能不能确认：点数分完了，或者每个活敌人都已经够了。</summary>
        public bool CanConfirm => AnyAlive && (Remaining <= 0 || AllLethal());

        public int IndexOf(string enemyId)
        {
            for (int i = 0; i < Ids.Length; i++)
                if (string.Equals(Ids[i], enemyId, StringComparison.Ordinal)) return i;
            return -1;
        }

        /// <summary>
        /// 精确设置某个敌人的分配。任何一条不变式被破坏都**整笔拒绝**（不半生效）。
        /// **允许溢出**：只要原来还没够（`Alloc &lt; Cap`），比致死阈值更大的值也接受。
        /// </summary>
        public bool TrySet(int index, int amount)
        {
            if (index < 0 || index >= Alloc.Length) return Reject("bad_target");
            if (!Alive[index]) return Reject("dead_target");
            if (amount < 0) return Reject("negative");
            // 已经够了：只有"撤减"才允许，继续往上堆 = 浪费（温和提示，不是报错拦截）。
            if (amount > Alloc[index] && Alloc[index] >= Cap[index]) return Reject("lethal_enough");
            int next = Allocated - Alloc[index] + amount;
            if (next > Pool) return Reject("over_pool");
            Alloc[index] = amount;
            Allocated = next;
            LastReason = "ok";
            return true;
        }

        /// <summary>± 一颗光点（-1 撤一颗）。</summary>
        public bool TryAdd(int index, int delta)
        {
            if (index < 0 || index >= Alloc.Length) return Reject("bad_target");
            return TrySet(index, Alloc[index] + delta);
        }

        /// <summary>
        /// [满]：把这个敌人喂到"致死阈值 / 池子不够就喂到池子空"。
        /// **只剩 1 名存活敌人时 = 一键全部轰击**：把剩下所有点数都砸上去（允许大量溢出）。
        /// </summary>
        public bool TryFill(int index)
        {
            if (index < 0 || index >= Alloc.Length) return Reject("bad_target");
            if (!Alive[index]) return Reject("dead_target");
            if (Alloc[index] >= Cap[index] && AliveCount > 1) return Reject("lethal_enough");
            int want = AliveCount <= 1
                ? Alloc[index] + Remaining
                : Math.Min(Cap[index], Alloc[index] + Remaining);
            return TrySet(index, want);
        }

        /// <summary>
        /// BATON_H1：「全部分配」的唯一 Model 入口。
        /// 只要目标**当前仍存活**，就把草稿里**全部剩余点数**无条件堆给它 ——
        /// 不看致死阈值（Cap）、不做 `min(remaining, hp)` 截断、不做任何溢出拦截。
        /// 单兵是不可再拆的最小分配单元，"多出来的伤害自然作废"是设计允许的口径
        /// （与 <see cref="EnemyRun.ConfirmAllocationBatch"/> 的 Overkill 落账完全一致）。
        /// 目标已阵亡 → `dead_target`；点数已经分完 → 幂等成功（没有可再堆的点）。
        /// </summary>
        public bool TryDump(int index)
        {
            if (index < 0 || index >= Alloc.Length) return Reject("bad_target");
            if (!Alive[index]) return Reject("dead_target");
            if (Remaining <= 0)
            {
                LastReason = "ok";
                return true;
            }
            int next = Allocated - Alloc[index] + Alloc[index] + Remaining;
            Alloc[index] += Remaining;
            Allocated = next;
            LastReason = "ok";
            return true;
        }

        /// <summary>把剩下的点数按顺序灌满所有存活敌人（仅 1 名敌人时等价于"一键确认"）。</summary>
        public void FillAll()
        {
            for (int i = 0; i < Alloc.Length && Remaining > 0; i++)
            {
                if (!Alive[i]) continue;
                TryFill(i);
            }
        }

        /// <summary>清空全部草稿（退回未分配）。</summary>
        public void Clear()
        {
            for (int i = 0; i < Alloc.Length; i++) Alloc[i] = 0;
            Allocated = 0;
            LastReason = "ok";
        }

        /// <summary>
        /// BATON_14：把某个敌人已锁定的这 N 颗**立刻消费掉**（分批点杀）。
        /// 口径：`Allocated` 是"已承诺点数"累计（含已发射），所以只清草稿、不减累计；
        /// 剩余点数 = Pool − Allocated 不变，别的敌人还可以继续分。
        /// 返回本次消费掉的颗数（0 = 没有可发射的草稿）。
        /// </summary>
        public int ConsumeCommitted(int index)
        {
            if (index < 0 || index >= Alloc.Length) return 0;
            int amount = Alloc[index];
            if (amount <= 0) return 0;
            Alloc[index] = 0;
            LastReason = "ok";
            if (Remaining <= 0 && !HasDraftPoints) Pending = false;
            return amount;
        }

        /// <summary>BATON_06PD：alert 减伤后的有效伤害（只读预览；不改 AlertActive / 本体 Alert 消耗）。</summary>
        public int EffectiveDamage(int index, int amount)
        {
            if (amount <= 0) return 0;
            if (index >= 0 && index < AlertActive.Length && AlertActive[index])
                return (int)Math.Ceiling(amount * AlertMult);
            return amount;
        }

        /// <summary>当前草稿分配给第 i 名敌人的**实际生效**伤害（UI 预览用）。</summary>
        public int EffectiveAlloc(int index)
        {
            if (index < 0 || index >= Alloc.Length) return 0;
            return EffectiveDamage(index, Alloc[index]);
        }

        /// <summary>第 i 名敌人在当前草稿下的预览血量（扣格挡 → 扣有效伤害；只读）。</summary>
        public int PreviewHpAfter(int index)
        {
            if (index < 0 || index >= Alloc.Length) return 0;
            int eff = EffectiveAlloc(index);
            int absorb = Math.Min(Block[index], eff);
            return Math.Max(0, Hp[index] - (eff - absorb));
        }

        /// <summary>确认前的完整校验（唯一实现，自检直接调它做反向验错）。</summary>
        public bool Validate(out string reason)
        {
            if (!AnyAlive) { reason = "no_target"; return false; }
            for (int i = 0; i < Alloc.Length; i++)
            {
                if (Alloc[i] < 0) { reason = "negative"; return false; }
                if (!Alive[i] && Alloc[i] > 0) { reason = "dead_target"; return false; }
            }
            if (Allocated > Pool) { reason = "over_pool"; return false; }
            // BATON_F_FIX：允许溢出击杀，也允许"剩下的点数无处可放"：
            // 只要每个活敌人都已经够了，就视为有效收尾（多余点数自然作废）。
            if (Remaining != 0 && !AllLethal()) { reason = "unspent"; return false; }
            reason = "ok";
            return true;
        }

        private bool Reject(string reason)
        {
            LastReason = reason;
            return false;
        }
    }
}
