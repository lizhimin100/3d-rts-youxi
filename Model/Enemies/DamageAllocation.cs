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

        public AllocationHit(int index, string enemyId, int requested, int blockAbsorbed, int hpLost,
            int hpBefore, int hpAfter, int blockBefore, int blockAfter, bool killed)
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
        }
    }

    /// <summary>确认分伤的结果（桥/自检/表现层唯一的读口）。</summary>
    public sealed class AllocationResult
    {
        public bool Ok;
        public string Reason = "ok";
        public int TotalApplied;
        public int KilledCount;
        public readonly List<AllocationHit> Hits = new List<AllocationHit>();

        public static AllocationResult Fail(string reason)
        {
            return new AllocationResult { Ok = false, Reason = reason ?? "rejected" };
        }
    }

    /// <summary>
    /// 战后「光点拖拽 / 点选 + 数字分配」的**唯一草稿**（2026-11-28 第 5 棒）。
    ///
    /// 为什么要 Model 侧草稿而不是界面自己算：
    ///   · 两条输入路径（拖光点 1 点 / 图标下 [−] n [+] [满]）必须共享同一份数，
    ///     否则"界面显示 5、Model 认为 3"这种漂移一定发生；
    ///   · 所有拒绝理由都在这里给（超分配 / 已阵亡 / 负数 / 没消耗完），
    ///     界面只把 reason 翻成一句 Toast，不重推规则。
    ///
    /// 不变式（自检逐条反着验）：
    ///   ① 任一敌人的分配 ∈ [0, Hp + Block]；
    ///   ② 全部敌人的分配之和 ≤ Pool（**绝不超额**）；
    ///   ③ 已阵亡的敌人分配恒为 0，且不许被设置；
    ///   ④ 确认时必须 `Remaining == 0`（要么分完，要么别确认）。
    /// </summary>
    public sealed class DamageAllocation
    {
        /// <summary>可用点数（已按"所有存活敌人最多能吸收多少"封顶）。</summary>
        public readonly int Pool;
        /// <summary>每个敌人的当前分配（下标 = 敌人本体在编组里的顺序）。</summary>
        public readonly int[] Alloc;
        /// <summary>每个敌人本轮最多能吸收多少（Hp + Block）。</summary>
        public readonly int[] Cap;
        public readonly bool[] Alive;
        public readonly string[] Ids;
        public readonly string[] NameKeys;
        public readonly int[] Hp;
        public readonly int[] MaxHp;
        public readonly int[] Block;
        public readonly int[] Threat;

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
        /// <summary>最近一次操作的原因（ok / over_pool / dead_target / negative / over_cap）。</summary>
        public string LastReason = "ok";

        public DamageAllocation(int pool, IReadOnlyList<EnemyBodyState> bodies)
        {
            int n = bodies != null ? bodies.Count : 0;
            Alloc = new int[n];
            Cap = new int[n];
            Alive = new bool[n];
            Ids = new string[n];
            NameKeys = new string[n];
            Hp = new int[n];
            MaxHp = new int[n];
            Block = new int[n];
            Threat = new int[n];
            int absorb = 0;
            for (int i = 0; i < n; i++)
            {
                EnemyBodyState b = bodies[i];
                Ids[i] = b.Def != null ? b.Def.Id : "";
                NameKeys[i] = b.Def != null ? b.Def.I18nName : "";
                Hp[i] = b.Hp;
                MaxHp[i] = b.MaxHp;
                Block[i] = b.Block;
                Threat[i] = b.Def != null ? b.Def.Threat : 1;
                Alive[i] = b.Alive;
                Cap[i] = b.Alive ? Math.Max(b.Hp, 0) + Math.Max(b.Block, 0) : 0;
                absorb += Cap[i];
            }
            // 过量伤害不结转：Pool 封顶在"场上敌人总共能吸收的点数"。
            Pool = Math.Max(0, Math.Min(pool, absorb));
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

        public int IndexOf(string enemyId)
        {
            for (int i = 0; i < Ids.Length; i++)
                if (string.Equals(Ids[i], enemyId, StringComparison.Ordinal)) return i;
            return -1;
        }

        /// <summary>
        /// 精确设置某个敌人的分配。任何一条不变式被破坏都**整笔拒绝**（不半生效）。
        /// </summary>
        public bool TrySet(int index, int amount)
        {
            if (index < 0 || index >= Alloc.Length) return Reject("bad_target");
            if (!Alive[index]) return Reject("dead_target");
            if (amount < 0) return Reject("negative");
            if (amount > Cap[index]) return Reject("over_cap");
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

        /// <summary>[满]：把这个敌人喂到"它本轮能吸收的上限 / 池子不够就喂到池子空"。</summary>
        public bool TryFill(int index)
        {
            if (index < 0 || index >= Alloc.Length) return Reject("bad_target");
            if (!Alive[index]) return Reject("dead_target");
            int want = Math.Min(Cap[index], Alloc[index] + Remaining);
            return TrySet(index, want);
        }

        /// <summary>把剩下的点数按顺序灌满所有存活敌人（仅 1 名敌人时等价于"一键确认"）。</summary>
        public void FillAll()
        {
            for (int i = 0; i < Alloc.Length && Remaining > 0; i++)
            {
                if (!Alive[i]) continue;
                TryFill(i);
            }
            // 池子比"全员可吸收"还多的情况不会发生（Pool 已封顶），这里只兜数值误差。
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

        /// <summary>确认前的完整校验（唯一实现，自检直接调它做反向验错）。</summary>
        public bool Validate(out string reason)
        {
            if (!AnyAlive) { reason = "no_target"; return false; }
            for (int i = 0; i < Alloc.Length; i++)
            {
                if (Alloc[i] < 0) { reason = "negative"; return false; }
                if (!Alive[i] && Alloc[i] > 0) { reason = "dead_target"; return false; }
                if (Alloc[i] > Cap[i]) { reason = "over_cap"; return false; }
            }
            if (Allocated > Pool) { reason = "over_pool"; return false; }
            if (Remaining != 0) { reason = "unspent"; return false; }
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
