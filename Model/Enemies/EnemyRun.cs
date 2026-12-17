using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>关卡里的一条敌人编组（`levels.json` 的 `enemies[]`）。MaxHp&gt;0 时覆盖 enemies.json。</summary>
    public sealed class EnemySpawn
    {
        public string Id = "";
        public int MaxHp;
    }

    /// <summary>一名敌人本体的**运行时状态**（血量 / 格挡 / 本轮意图）。</summary>
    public sealed class EnemyBodyState
    {
        public EnemyBodyDef Def;
        public int MaxHp = 1;
        public int Hp = 1;
        /// <summary>本轮格挡（抵消结算分伤；每轮开始清零）。</summary>
        public int Block;
        public EnemyIntentPlan Intent;

        /// <summary>
        /// 本体级 Buff / Debuff（BATON_9）：力量/敏捷/虚弱/力竭/脆弱/易伤/下回合升降。
        /// 每轮开战部署时整份拍给该阵营全部单位与防御塔；回合结束在这里倒计时。
        /// </summary>
        public StatusStack Statuses;

        public readonly Dictionary<string, int> IntentUses =
            new Dictionary<string, int>(StringComparer.Ordinal);
        public readonly Dictionary<string, int> IntentLastRound =
            new Dictionary<string, int>(StringComparer.Ordinal);

        public string Id => Def != null ? Def.Id : "";
        public string I18nName => Def != null ? Def.I18nName : "";
        public string Portrait => Def != null ? Def.Portrait : "";
        public int Threat => Def != null ? Def.Threat : 1;
        public bool Alive => Hp > 0;
        public int BlockCap => Def != null ? Def.BlockCap : 99;
        public double HpRatio => MaxHp > 0 ? (double)Hp / MaxHp : 0.0;

        /// <summary>是否持有某条专属被动（plunder / rage / black_iron）。</summary>
        public bool HasPassive(string id) => Def != null && Def.HasPassive(id);
    }

    /// <summary>一条状态挂载（强化/负面都走这个结构）。</summary>
    public sealed class EnemyStatusApply
    {
        public string StatusId = "";
        public int Stacks = 1;
        /// <summary>来源敌人（报告/事件用）。</summary>
        public string SourceId = "";
        public string IntentId = "";
        /// <summary>
        /// 生效范围：`this_round`（只活到本轮战斗结束）/ `next_round`（下一轮才挂上）。
        /// BATON_I-1：`this_round` 的载荷必须在回合结束时**真的撤掉** ——
        /// 否则"掠夺战鼓"给的 Buff 会留到下一轮规划期（意图执行前）提前显示。
        /// </summary>
        public string Scope = "this_round";
    }

    /// <summary>
    /// 一座将要出现在**敌方阵线**的防御塔（2026-11-28 第 6 棒）。
    /// `OwnerId` 只用于 UI 说明"这座塔是哪名本体召来的"，**不参与任何伤害计算**
    /// （塔的血量与本体血量完全独立）。
    /// </summary>
    public sealed class EnemyTowerSpawn
    {
        public string Unit = "";
        public int Count = 1;
        public int Star = 1;
        public string OwnerId = "";
        public string IntentId = "";
    }

    /// <summary>
    /// 本轮的出兵/生效计划（<see cref="EnemyRun.BuildBattlePlan"/> 的产物）。
    /// 战斗层只消费这一份：出兵清单 → 一道波次；Towers → 战场上的塔实体；
    /// Buffs/Debuffs → 挂状态。
    /// </summary>
    public sealed class EnemyWavePlan
    {
        /// <summary>所有 attack 意图汇总出的混合部队（同名同星已合并）。</summary>
        public readonly List<WaveSquad> Squads = new List<WaveSquad>();
        public int TotalUnits;
        /// <summary>本轮要在战场立起的防御塔（每名本体的 defend 意图各一组）。</summary>
        public readonly List<EnemyTowerSpawn> Towers = new List<EnemyTowerSpawn>();
        /// <summary>塔的总座数（= Towers 的 Count 合计；HUD/自检/报告读它）。</summary>
        public int TowerCount;
        /// <summary>本轮要挂到**敌方部队**上的强化。</summary>
        public readonly List<EnemyStatusApply> Buffs = new List<EnemyStatusApply>();
        /// <summary>本轮要挂到**玩家部队**上的负面（只作展示；真正生效在下一轮规划开始）。</summary>
        public readonly List<EnemyStatusApply> Debuffs = new List<EnemyStatusApply>();
        /// <summary>本轮要向玩家弃牌堆塞的状态牌（黏液）。</summary>
        public readonly List<EnemyIntentCardInject> InjectCards = new List<EnemyIntentCardInject>();
        /// <summary>本轮因「掠夺」额外刷出的豺狼人掠夺者层数（= 上轮掠夺击杀数）。</summary>
        public int PlunderSpawned;
        /// <summary>
        /// 本轮敌人本体实际获得的格挡合计。**第 6 棒起恒为 0**：
        /// 格挡已经物理化成 <see cref="Towers"/>，本体血条上不再有隐形数字。
        /// 保留字段只为兼容旧报告。
        /// </summary>
        public int BlockGained;
    }

    /// <summary>
    /// 一条要演给玩家看的意图事件（战斗画面上的图标跳字/光效）。
    /// 唯一生产点：<see cref="EnemyRun"/>；唯一消费点：桥的 `CampaignDrainIntentFx`。
    /// </summary>
    public sealed class EnemyIntentEvent
    {
        /// <summary>attack / defend / buff / debuff。</summary>
        public string Kind = IntentTypes.Attack;
        public string EnemyId = "";
        public string NameKey = "";
        public string IntentId = "";
        public string TextKey = "";
        public string IconPath = "";
        public string Color = "#D9B55C";
        public int Value;
        public int Round;
    }

    /// <summary>
    /// 多敌人本体的**运行时聚合**（2026-11-28 第 5 棒）：
    ///   · 每轮规划开始时为每个存活本体抽一条意图（<see cref="RollIntents"/>）；
    ///   · 开战时把 attack 汇总成一道波次、把 defend 变成盾、buff/debuff 变成状态挂载；
    ///   · 战后分伤草稿（<see cref="BeginAllocation"/>）与确认（<see cref="ConfirmAllocation"/>）。
    ///
    /// 这个类**不碰 BattleSim**：它只产出"这一轮敌人要干什么"的数据，
    /// 真正把单兵放到战场上是 <see cref="CampaignSession"/> / <see cref="EnemyCampaign"/> 的事。
    /// </summary>
    public sealed class EnemyRun
    {
        public readonly EnemyCatalog Catalog;
        public readonly List<EnemyBodyState> Bodies = new List<EnemyBodyState>();
        /// <summary>当前轮次（-1 = 还没开过；<see cref="RollIntents"/> 后从 0 开始）。</summary>
        public int RoundIndex = -1;

        private readonly Rng _rng;
        /// <summary>
        /// 血量区间随机的派生流盐值（BATON_9）：HP  roll 用 seed ^ salt 的独立流，
        /// 不消耗意图 RNG —— 调 hp_min/hp_max 不会重排意图序列，推演调平与旧基线可比。
        /// </summary>
        private const int HpSeedSalt = 0x48505EED;
        private readonly List<EnemyStatusApply> _pendingBuffs = new List<EnemyStatusApply>();
        /// <summary>
        /// 本轮已真正落地的 `this_round` 本体 Buff（BATON_I-1）：回合结束必须撤掉。
        /// 为什么不能靠状态定义自己衰减：`plunder` 这类状态是 `value`（层数），
        /// <see cref="StatusStack.EndRound"/> 不会碰它 —— 生命周期只能由"范围"决定。
        /// </summary>
        private readonly List<EnemyStatusApply> _roundScopedBuffs = new List<EnemyStatusApply>();
        /// <summary>
        /// 待生效的玩家 Debuff（BATON_12 铁律）：敌方行动在**本轮战斗结束时**施加的负面，
        /// 必须等到**下一轮规划开始**才落到玩家本体上 —— 绝不在当前战斗结算里提前白扣 1 层。
        /// </summary>
        private readonly List<EnemyStatusApply> _pendingDebuffs = new List<EnemyStatusApply>();
        /// <summary>上一轮掠夺击杀累计（下回合刷出对应层数的豺狼人掠夺者，刷完清零）。</summary>
        private int _plunderPending;
        private readonly List<EnemyIntentEvent> _events = new List<EnemyIntentEvent>();

        /// <summary>战后的分伤草稿（null = 不在分伤态）。</summary>
        public DamageAllocation Draft { get; private set; }

        public int AliveCount { get; private set; }
        public int KilledCount { get; private set; }
        public int TotalHp { get; private set; }
        public int TotalMaxHp { get; private set; }
        public int TotalBlock { get; private set; }
        /// <summary>整场累计分配出去的点数（推演报告用）。</summary>
        public int TotalAllocated { get; private set; }
        /// <summary>整场累计被格挡吃掉的点数。</summary>
        public int TotalBlockAbsorbed { get; private set; }
        public bool AllDead => AliveCount <= 0;
        public bool PendingAllocation => Draft != null && Draft.Pending;

        public EnemyRun(EnemyCatalog catalog, IReadOnlyList<EnemySpawn> roster, int seed,
            StatusCatalog statusCatalog = null)
        {
            Catalog = catalog ?? EnemyCatalog.Empty;
            _rng = new Rng(seed);
            var hpRng = new Rng(seed ^ HpSeedSalt);
            StatusCatalog statuses = statusCatalog ?? StatusCatalog.Empty;
            if (roster == null) return;
            for (int i = 0; i < roster.Count; i++)
            {
                EnemySpawn sp = roster[i];
                if (sp == null || string.IsNullOrEmpty(sp.Id)) continue;
                EnemyBodyState body = Catalog.Spawn(sp.Id, sp.MaxHp, hpRng);
                if (body != null)
                {
                    if (body.Statuses == null) body.Statuses = new StatusStack(statuses);
                    Bodies.Add(body);
                }
            }
            Recompute();
        }

        public EnemyBodyState At(int index)
        {
            if (index < 0 || index >= Bodies.Count) return null;
            return Bodies[index];
        }

        /// <summary>敌人本轮出兵总人数（HUD/明牌用）。</summary>
        public int PlannedAttackUnits
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Bodies.Count; i++)
                {
                    EnemyBodyState b = Bodies[i];
                    if (b.Intent != null) n += b.Intent.AttackCount;
                }
                return n;
            }
        }

        // =================================================================
        // 规划：抽意图
        // =================================================================
        /// <summary>
        /// 每名本体回合开始：结算 `next_turn` 状态（下回合获得/失去力量敏捷）。
        /// 调用时机 = 每轮规划开始、抽意图之前。
        /// </summary>
        public void BeginRoundStatuses()
        {
            for (int i = 0; i < Bodies.Count; i++)
            {
                if (Bodies[i].Statuses != null) Bodies[i].Statuses.BeginRound();
            }
        }

        /// <summary>每名本体回合结束：先撤掉本轮开战挂上的本体 Buff，再让持续型 Debuff 层数 -1。</summary>
        public void EndRoundStatuses()
        {
            // BATON_I-1：`this_round` 的载荷在这里真正撤掉 —— 下一轮规划期的状态栏
            // （意图执行前）必须干净，绝不能看到上一轮战鼓留下的 Buff。
            for (int i = 0; i < _roundScopedBuffs.Count; i++)
            {
                EnemyStatusApply b = _roundScopedBuffs[i];
                EnemyBodyState body = FindBody(b.SourceId);
                if (body == null || body.Statuses == null) continue;
                body.Statuses.Remove(b.StatusId);
            }
            _roundScopedBuffs.Clear();
            for (int i = 0; i < Bodies.Count; i++)
            {
                if (Bodies[i].Statuses != null) Bodies[i].Statuses.EndRound();
            }
        }

        /// <summary>
        /// 把本轮意图里的状态载荷落到**本体**上（BATON_9 口径）：
        ///   · `enemy_army` → 发源敌人自己的 <see cref="EnemyBodyState.Statuses"/>；
        ///   · `player_army` → **不再在这里生效**（BATON_12：排队到下一轮规划开始，见
        ///     <see cref="FlushPendingDebuffs"/>）。
        /// 开战部署单位时再由 <see cref="AggregateStatuses"/> 拍给战场实体。
        /// </summary>
        public void ApplyIntentStatuses(PlayerBodyState player, EnemyWavePlan plan)
        {
            _ = player;
            if (plan == null) return;
            for (int i = 0; i < plan.Buffs.Count; i++)
            {
                EnemyStatusApply b = plan.Buffs[i];
                EnemyBodyState body = FindBody(b.SourceId);
                if (body == null || body.Statuses == null) continue;
                body.Statuses.Apply(b.StatusId, Math.Max(b.Stacks, 1));
                // BATON_I-1：凡是"开战这一刻"挂上的本体 Buff，都只活到本轮战斗结束。
                // `scope` 只决定**什么时候挂**（this_round = 本轮开战 / next_round = 下一轮开战），
                // 不决定活多久 —— 活多久由这里统一收口，否则战鼓 Buff 会漏到下一轮规划期。
                _roundScopedBuffs.Add(new EnemyStatusApply
                {
                    StatusId = b.StatusId,
                    Stacks = Math.Max(b.Stacks, 1),
                    SourceId = b.SourceId,
                    IntentId = b.IntentId,
                    Scope = b.Scope,
                });
            }
        }

        /// <summary>
        /// 敌方全体的状态合并（多本体时同 id 取**绝对值更大**的那一份，避免多 Boss 重复叠力量）。
        /// 返回给战场单位拍快照用。
        /// </summary>
        public List<ActiveStatus> AggregateStatuses()
        {
            var merged = new Dictionary<string, int>(StringComparer.Ordinal);
            var order = new List<string>();
            for (int i = 0; i < Bodies.Count; i++)
            {
                EnemyBodyState body = Bodies[i];
                if (!body.Alive || body.Statuses == null) continue;
                List<ActiveStatus> list = body.Statuses.Snapshot();
                for (int k = 0; k < list.Count; k++)
                {
                    string id = list[k].StatusId;
                    int n = list[k].Stacks;
                    if (!merged.TryGetValue(id, out int cur))
                    {
                        merged[id] = n;
                        order.Add(id);
                    }
                    else if (Math.Abs(n) > Math.Abs(cur))
                    {
                        merged[id] = n;
                    }
                }
            }
            var outList = new List<ActiveStatus>(order.Count);
            for (int i = 0; i < order.Count; i++)
            {
                int n = merged[order[i]];
                if (n != 0) outList.Add(new ActiveStatus(order[i], n));
            }
            return outList;
        }

        private EnemyBodyState FindBody(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < Bodies.Count; i++)
            {
                if (string.Equals(Bodies[i].Id, id, StringComparison.Ordinal)) return Bodies[i];
            }
            return null;
        }

        /// <summary>
        /// 每轮规划开始时调用：轮次 +1、清空本轮盾、为每个存活本体抽一条意图。
        /// **确定性**：同一个 seed + 同样的历史 = 同样的意图序列（推演可复现）。
        /// </summary>
        public void RollIntents()
        {
            RoundIndex += 1;
            for (int i = 0; i < Bodies.Count; i++)
            {
                EnemyBodyState b = Bodies[i];
                if (!b.Alive)
                {
                    b.Intent = null;
                    b.Block = 0;
                    continue;
                }
                // 格挡是"本轮"的：上一轮的盾不带过来。
                b.Block = 0;
                b.Intent = Pick(b);
            }
            Recompute();
        }

        private EnemyIntentPlan Pick(EnemyBodyState body)
        {
            EnemyBodyDef def = body.Def;
            if (def == null || def.Intents.Count == 0) return null;

            // BATON_12：有剧本就先按剧本拿候选（首回合必出 / 4 招循环），没有才走纯权重池。
            List<string> scripted = def.Script.Present ? def.Script.CandidatesAt(RoundIndex) : null;
            EnemyIntentDef chosen = null;
            if (scripted != null && scripted.Count > 0)
            {
                chosen = PickFromCandidates(body, def, scripted);
                if (chosen == null) chosen = PickWeighted(body, def);
            }
            else
            {
                chosen = PickWeighted(body, def);
            }

            if (chosen == null) return null;
            body.IntentUses.TryGetValue(chosen.Id, out int n);
            body.IntentUses[chosen.Id] = n + 1;
            body.IntentLastRound[chosen.Id] = RoundIndex;
            return BuildPlan(body, chosen);
        }

        /// <summary>剧本候选里挑一条：先过"可用性"（冷却/上限/轮次），再按权重抽。</summary>
        private EnemyIntentDef PickFromCandidates(EnemyBodyState body, EnemyBodyDef def, List<string> ids)
        {
            var pool = new List<EnemyIntentDef>();
            var weights = new List<double>();
            for (int i = 0; i < ids.Count; i++)
            {
                EnemyIntentDef it = def.Intent(ids[i]);
                if (it == null || !IsAvailable(body, it)) continue;
                pool.Add(it);
                weights.Add(Math.Max(it.Weight, 1.0));
            }
            if (pool.Count == 0)
            {
                // 剧本候选全被冷却挡住（例如"黏液不连续 + 撞击不连续 3 回合"同时成立）：
                // 不退化成"永远第一招"，而是挑**距上次最久**的那条 —— 既解开死锁，又尽量满足约束。
                EnemyIntentDef best = null;
                int bestGap = -1;
                for (int i = 0; i < ids.Count; i++)
                {
                    EnemyIntentDef it = def.Intent(ids[i]);
                    if (it == null || it.Weight <= 0.0) continue;
                    body.IntentUses.TryGetValue(it.Id, out int uses);
                    int gap = 9999;
                    if (uses > 0 && body.IntentLastRound.TryGetValue(it.Id, out int last)) gap = RoundIndex - last;
                    if (gap > bestGap) { bestGap = gap; best = it; }
                }
                return best;
            }
            int idx = _rng.WeightedIndex(weights.ToArray());
            return pool[Math.Clamp(idx, 0, pool.Count - 1)];
        }

        private bool IsAvailable(EnemyBodyState body, EnemyIntentDef it)
        {
            if (it.Weight <= 0.0) return false;
            if (RoundIndex < it.MinRound) return false;
            body.IntentUses.TryGetValue(it.Id, out int uses);
            if (it.OncePerBattle && uses > 0) return false;
            if (it.MaxUses > 0 && uses >= it.MaxUses) return false;
            if (uses > 0)
            {
                body.IntentLastRound.TryGetValue(it.Id, out int last);
                if (RoundIndex - last < it.CooldownRounds) return false;
            }
            return true;
        }

        /// <summary>纯权重池（无剧本 / 剧本被冷却全挡住时的兜底）。</summary>
        private EnemyIntentDef PickWeighted(EnemyBodyState body, EnemyBodyDef def)
        {
            var pool = new List<EnemyIntentDef>();
            var weights = new List<double>();
            for (int i = 0; i < def.Intents.Count; i++)
            {
                EnemyIntentDef it = def.Intents[i];
                if (!IsAvailable(body, it)) continue;
                pool.Add(it);
                weights.Add(it.Weight);
            }

            EnemyIntentDef chosen = null;
            if (pool.Count > 0)
            {
                int idx = _rng.WeightedIndex(weights.ToArray());
                chosen = pool[Math.Clamp(idx, 0, pool.Count - 1)];
            }
            else
            {
                // 全被冷却/上限挡住：退回"第一条 attack 意图"，保证永远出得了兵。
                for (int i = 0; i < def.Intents.Count; i++)
                {
                    if (IntentTypes.HasAttack(def.Intents[i].Type))
                    {
                        chosen = def.Intents[i];
                        break;
                    }
                }
                if (chosen == null) chosen = def.Intents[0];
            }
            return chosen;
        }

        private EnemyIntentPlan BuildPlan(EnemyBodyState body, EnemyIntentDef def)
        {
            IntentStyle style = Catalog.StyleOf(def.Type);
            var plan = new EnemyIntentPlan
            {
                IntentId = def.Id,
                IntentNameKey = def.IntentNameKey,
                Type = def.Type,
                TextKey = string.IsNullOrEmpty(def.TextKey) ? IntentTypes.DefaultTextKey(def.Type) : def.TextKey,
                DescKey = def.DescKey,
                IconPath = style.IconPath,
                Color = style.Color,
                BubbleTextKey = def.BubbleTextKey,
                ActionDescKey = def.ActionDescKey,
                TowerUnit = def.FirstTowerUnit,
            };
            for (int i = 0; i < def.Categories.Count; i++) plan.Categories.Add(def.Categories[i]);
            var names = new List<string>();
            // 跨轮成长：基础人数 + round(每意图成长率 × 轮次)，封顶 squad_count_cap。
            double rate = def.CountBonusPerRound >= 0.0 ? def.CountBonusPerRound : Math.Max(Catalog.CountBonusPerRound, 0.0);
            int grow = (int)Math.Round(rate * Math.Max(RoundIndex, 0));
            for (int i = 0; i < def.SpawnUnits.Count; i++)
            {
                EnemyIntentSpawn sq = def.SpawnUnits[i];
                int count = Math.Clamp(Math.Max(sq.Count, 1) + grow, 1, Math.Max(Catalog.SquadCountCap, 1));
                plan.Squads.Add(new WaveSquad { Unit = sq.UnitId, Count = count, Star = sq.Star });
                plan.SpawnUnits.Add(new EnemyIntentSpawn { UnitId = sq.UnitId, Count = count, Star = sq.Star });
                plan.AttackCount += count;
                names.Add($"{sq.UnitId}×{count}");
            }
            for (int i = 0; i < def.SpawnTowers.Count; i++)
            {
                EnemyIntentSpawn tw = def.SpawnTowers[i];
                plan.SpawnTowers.Add(new EnemyIntentSpawn
                {
                    UnitId = tw.UnitId,
                    Count = Math.Max(tw.Count, 1),
                    Star = Math.Clamp(tw.Star, 1, 3),
                });
                plan.TowerCount += Math.Max(tw.Count, 1);
            }
            for (int i = 0; i < def.ApplyStatuses.Count; i++)
            {
                EnemyIntentStatus st = def.ApplyStatuses[i];
                plan.ApplyStatuses.Add(new EnemyIntentStatus
                {
                    StatusId = st.StatusId,
                    Stacks = Math.Max(st.Stacks, 1),
                    Target = st.Target,
                    Scope = st.Scope,
                });
                if (st.Target == IntentTypes.TargetPlayerArmy)
                {
                    if (string.IsNullOrEmpty(plan.DebuffStatus))
                    {
                        plan.DebuffStatus = st.StatusId;
                        plan.DebuffStacks = Math.Max(st.Stacks, 1);
                    }
                }
                else if (string.IsNullOrEmpty(plan.BuffStatus))
                {
                    plan.BuffStatus = st.StatusId;
                    plan.BuffStacks = Math.Max(st.Stacks, 1);
                    plan.BuffScope = st.Scope;
                }
            }
            plan.Value = IntentTypes.ValueOf(def.Type, plan.AttackCount, plan.TowerCount,
                plan.BuffStacks, plan.DebuffStacks);
            plan.Params["n"] = plan.AttackCount;
            plan.Params["units"] = string.Join("、", names);
            plan.Params["block"] = plan.Block;
            plan.Params["towers"] = plan.TowerCount;
            plan.Params["tower_unit"] = plan.TowerUnit;
            plan.Params["status"] = plan.BuffStatus.Length > 0 ? plan.BuffStatus : plan.DebuffStatus;
            plan.Params["stacks"] = plan.BuffStacks > 0 ? plan.BuffStacks : plan.DebuffStacks;
            plan.Params["scope"] = plan.BuffScope == "next_round" ? "next_round" : "this_round";
            plan.Summary = $"{def.Type}:{plan.AttackCount}u/{plan.TowerCount}t/{plan.BuffStatus}x{plan.BuffStacks}" +
                           $"/{plan.DebuffStatus}x{plan.DebuffStacks}";
            return plan;
        }

        // =================================================================
        // 开战：汇总成一波 + 生效
        // =================================================================
        /// <summary>
        /// 开战时调用一次：把 attack 汇总成混合部队，把 defend 变成盾，buff/debuff 变成挂载。
        /// 同时把上一轮排队的 `next_round` 强化放进来（强化生效的那一帧就是这里）。
        /// </summary>
        public EnemyWavePlan BuildBattlePlan()
        {
            var plan = new EnemyWavePlan();
            // ① 上一轮"准备强化下轮部队"的 buff 现在生效。
            for (int i = 0; i < _pendingBuffs.Count; i++)
            {
                EnemyStatusApply b = _pendingBuffs[i];
                plan.Buffs.Add(b);
                _events.Add(new EnemyIntentEvent
                {
                    Kind = IntentTypes.Buff,
                    EnemyId = b.SourceId,
                    IntentId = b.IntentId,
                    Round = RoundIndex,
                });
            }
            _pendingBuffs.Clear();

            // ② 本轮各本体的意图。
            for (int i = 0; i < Bodies.Count; i++)
            {
                EnemyBodyState body = Bodies[i];
                if (!body.Alive || body.Intent == null) continue;
                EnemyIntentPlan it = body.Intent;

                if (IntentTypes.HasAttack(it.Type))
                {
                    for (int k = 0; k < it.Squads.Count; k++)
                    {
                        WaveSquad sq = it.Squads[k];
                        MergeSquad(plan.Squads, sq);
                        plan.TotalUnits += Math.Max(sq.Count, 1);
                    }
                }

                // 2026-11-28 第 6 棒：defend 不再往本体上写隐形格挡数字，
                // 而是在敌方阵线**真的立起 N 座塔**（有血有甲、会还击、会被打掉）。
                // 2026-12-05 BATON_5：载荷可以有多组（塔 id + 数量 + 星级），逐组立。
                if (it.SpawnTowers.Count > 0)
                {
                    int towerTotal = 0;
                    for (int k = 0; k < it.SpawnTowers.Count; k++)
                    {
                        EnemyIntentSpawn tw = it.SpawnTowers[k];
                        plan.Towers.Add(new EnemyTowerSpawn
                        {
                            Unit = tw.UnitId,
                            Count = Math.Max(tw.Count, 1),
                            Star = Math.Clamp(tw.Star, 1, 3),
                            OwnerId = body.Id,
                            IntentId = it.IntentId,
                        });
                        towerTotal += Math.Max(tw.Count, 1);
                    }
                    plan.TowerCount += towerTotal;
                    _events.Add(new EnemyIntentEvent
                    {
                        Kind = IntentTypes.Defend,
                        EnemyId = body.Id,
                        NameKey = body.I18nName,
                        IntentId = it.IntentId,
                        TextKey = it.TextKey,
                        IconPath = it.IconPath,
                        Color = it.Color,
                        Value = towerTotal,
                        Round = RoundIndex,
                    });
                }

                for (int k = 0; k < it.ApplyStatuses.Count; k++)
                {
                    EnemyIntentStatus st = it.ApplyStatuses[k];
                    if (st.Target == IntentTypes.TargetPlayerArmy)
                    {
                        // BATON_12 铁律：负面**先排队**，下一轮规划开始才落到玩家本体；
                        // plan.Debuffs 只作 HUD 明牌展示，ApplyToBattle 不再把它拍给当前战斗。
                        var deb = new EnemyStatusApply
                        {
                            StatusId = st.StatusId,
                            Stacks = Math.Max(st.Stacks, 1),
                            SourceId = body.Id,
                            IntentId = it.IntentId,
                            Scope = string.IsNullOrEmpty(st.Scope) ? "this_round" : st.Scope,
                        };
                        plan.Debuffs.Add(deb);
                        _pendingDebuffs.Add(deb);
                        _events.Add(new EnemyIntentEvent
                        {
                            Kind = IntentTypes.Debuff,
                            EnemyId = body.Id,
                            NameKey = body.I18nName,
                            IntentId = it.IntentId,
                            TextKey = it.TextKey,
                            IconPath = it.IconPath,
                            Color = it.Color,
                            Value = Math.Max(st.Stacks, 1),
                            Round = RoundIndex,
                        });
                        continue;
                    }
                    var apply = new EnemyStatusApply
                    {
                        StatusId = st.StatusId,
                        Stacks = Math.Max(st.Stacks, 1),
                        SourceId = body.Id,
                        IntentId = it.IntentId,
                        Scope = string.IsNullOrEmpty(st.Scope) ? "this_round" : st.Scope,
                    };
                    if (st.Scope == "next_round")
                    {
                        _pendingBuffs.Add(apply);
                    }
                    else
                    {
                        plan.Buffs.Add(apply);
                        _events.Add(new EnemyIntentEvent
                        {
                            Kind = IntentTypes.Buff,
                            EnemyId = body.Id,
                            NameKey = body.I18nName,
                            IntentId = it.IntentId,
                            TextKey = it.TextKey,
                            IconPath = it.IconPath,
                            Color = it.Color,
                            Value = apply.Stacks,
                            Round = RoundIndex,
                        });
                    }
                }

                // BATON_12：塞牌（黏液）—— 敌方行动的一部分，落到玩家弃牌堆。
                for (int k = 0; k < it.InjectCards.Count; k++)
                {
                    EnemyIntentCardInject inj = it.InjectCards[k];
                    if (string.IsNullOrEmpty(inj.CardId) || inj.Count <= 0) continue;
                    plan.InjectCards.Add(new EnemyIntentCardInject
                    {
                        CardId = inj.CardId,
                        Count = Math.Max(inj.Count, 1),
                    });
                }
            }

            // BATON_12「掠夺」：上轮带掠夺的单位击杀了 N 名非塔单位 → 本轮额外刷 N 名豺狼人掠夺者。
            if (_plunderPending > 0)
            {
                int n = Math.Clamp(_plunderPending, 0, Math.Max(Catalog.SquadCountCap, 1));
                if (n > 0)
                {
                    MergeSquad(plan.Squads, new WaveSquad { Unit = "bandit_plunderer", Count = n, Star = 1 });
                    plan.TotalUnits += n;
                    plan.PlunderSpawned = n;
                    _events.Add(new EnemyIntentEvent
                    {
                        Kind = IntentTypes.Buff,
                        IntentId = "plunder_spawn",
                        Round = RoundIndex,
                        Value = n,
                    });
                }
                _plunderPending = 0;
            }

            // BATON_12「黑铁」：持有者每回合战斗额外自动构筑 1 座黑铁之塔。
            bool blackIron = false;
            for (int i = 0; i < Bodies.Count; i++)
            {
                if (Bodies[i].Alive && Bodies[i].HasPassive(EnemyPassives.BlackIron)) { blackIron = true; break; }
            }
            if (blackIron)
            {
                plan.Towers.Add(new EnemyTowerSpawn
                {
                    Unit = "black_iron_tower",
                    Count = 1,
                    Star = 1,
                    OwnerId = "",
                    IntentId = "black_iron_auto",
                });
                plan.TowerCount += 1;
            }

            Recompute();
            return plan;
        }

        /// <summary>
        /// 下一轮规划开始时调用（BATON_12）：把敌方上一轮战斗里施加的 Debuff 真正挂到玩家本体。
        /// 返回挂上的条数（0 = 没有排队中的负面）。
        /// </summary>
        public int FlushPendingDebuffs(PlayerBodyState player)
        {
            if (player == null || _pendingDebuffs.Count == 0) return 0;
            int n = 0;
            for (int i = 0; i < _pendingDebuffs.Count; i++)
            {
                EnemyStatusApply d = _pendingDebuffs[i];
                if (string.IsNullOrEmpty(d.StatusId)) continue;
                if (player.Statuses.Apply(d.StatusId, Math.Max(d.Stacks, 1))) n += 1;
            }
            _pendingDebuffs.Clear();
            return n;
        }

        /// <summary>排队中的玩家负面条数（HUD「下回合生效」读数）。</summary>
        public int PendingDebuffCount => _pendingDebuffs.Count;

        /// <summary>掠夺积累：本轮战斗结算时由局层把"带掠夺的单位击杀非塔数"写进来。</summary>
        public void AddPlunderKills(int n)
        {
            if (n > 0) _plunderPending += n;
        }

        /// <summary>待刷出的掠夺层数（自检/报告读）。</summary>
        public int PendingPlunder => _plunderPending;

        /// <summary>
        /// 愤怒（BATON_12）：玩家规划期每打出 1 张 strategy 牌，持有者 +1 力量 + 下回合 -1 力量。
        /// 返回受影响的本体数。
        /// </summary>
        public int OnPlayerStrategyPlayed() => CardEffectRuntime.OnStrategyPlayed(this);

        private static void MergeSquad(List<WaveSquad> list, WaveSquad sq)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Unit, sq.Unit, StringComparison.Ordinal) && list[i].Star == sq.Star)
                {
                    list[i].Count += Math.Max(sq.Count, 1);
                    return;
                }
            }
            list.Add(new WaveSquad { Unit = sq.Unit, Count = Math.Max(sq.Count, 1), Star = sq.Star });
        }

        // =================================================================
        // 战后：分伤
        // =================================================================
        /// <summary>
        /// 进入分伤态。`pool` = 幸存单兵 pop_weight 合计（RESULT_01 起为完整真实人口，不再封顶）。
        /// 只剩 1 名存活敌人时**不再预填**（由玩家/自动分配显式写入）。
        /// </summary>
        public DamageAllocation BeginAllocation(int pool)
        {
            Recompute();
            if (AliveCount <= 0 || pool <= 0)
            {
                Draft = null;
                return null;
            }
            Draft = new DamageAllocation(pool, Bodies);
            if (Draft.Pool <= 0)
            {
                Draft = null;
                return null;
            }
            // 2026-12-05 BATON_8：**单敌也不再预填**。
            // 单/多敌必须共用同一套双模操作（框选光团 → 指敌人 / 敌人下方 [+] 分配），
            // 预填会让"光团"在单敌时全部变成已分配态，框选直接失去意义。
            return Draft;
        }

        /// <summary>确认分伤：先扣格挡再扣血；阵亡标记；随后清空全部本轮盾。</summary>
        public AllocationResult ConfirmAllocation()
        {
            if (Draft == null) return AllocationResult.Fail("no_draft");
            if (!Draft.Pending) return AllocationResult.Fail("already_confirmed");
            if (!Draft.Validate(out string reason)) return AllocationResult.Fail(reason);

            var res = new AllocationResult { Ok = true };
            for (int i = 0; i < Bodies.Count && i < Draft.Count; i++)
            {
                if (!Bodies[i].Alive) continue;
                if (Draft.Alloc[i] > 0) ApplyOne(res, i, Draft.Alloc[i]);
            }

            // 本轮的盾只保护本轮：分完就清。
            for (int i = 0; i < Bodies.Count; i++) Bodies[i].Block = 0;
            Draft.Pending = false;
            Recompute();
            return res;
        }

        /// <summary>
        /// BATON_14：**分批点杀**。只结算某一名敌人已锁定的那 N 颗，其余草稿保持可继续分配。
        /// 与 <see cref="ConfirmAllocation"/> 共用 <see cref="ApplyOne"/> —— 伤害规则只有一份。
        /// </summary>
        public AllocationResult ConfirmAllocationBatch(int index)
        {
            if (Draft == null) return AllocationResult.Fail("no_draft");
            if (!Draft.Pending) return AllocationResult.Fail("already_confirmed");
            if (index < 0 || index >= Draft.Count) return AllocationResult.Fail("bad_target");
            if (!Draft.Alive[index]) return AllocationResult.Fail("dead_target");
            int amount = Draft.Alloc[index];
            if (amount <= 0) return AllocationResult.Fail("nothing_assigned");
            // BATON_F_FIX：不再拦 `amount > Cap` —— 允许溢出击杀（多出来的伤害自然作废）。

            var res = new AllocationResult { Ok = true };
            ApplyOne(res, index, amount);
            Draft.ConsumeCommitted(index);
            // 这名敌人本轮的盾已被这轮光团打空（与本轮结束清盾同口径）。
            Bodies[index].Block = 0;
            // 同步草稿快照：已死的目标不能再被分，剩余可吸收上限按真实血量重算。
            EnemyBodyState body = Bodies[index];
            Draft.Alive[index] = body.Alive;
            Draft.Hp[index] = body.Hp;
            Draft.MaxHp[index] = body.MaxHp;
            Draft.Block[index] = body.Block;
            Draft.Cap[index] = body.Alive ? Math.Max(body.Hp, 0) + Math.Max(body.Block, 0) : 0;
            Recompute();
            return res;
        }

        /// <summary>把第 i 名敌人的 amount 点伤害落账（格挡优先 → 扣血 → 击杀事件）。</summary>
        private void ApplyOne(AllocationResult res, int i, int amount)
        {
            EnemyBodyState body = Bodies[i];
            if (body == null || !body.Alive || amount <= 0) return;
            int blockBefore = body.Block;
            int hpBefore = body.Hp;
            int absorb = Math.Min(blockBefore, amount);
            body.Block -= absorb;
            int hpLoss = amount - absorb;
            body.Hp = Math.Max(0, body.Hp - hpLoss);
            bool killed = body.Hp <= 0;
            if (killed) KilledCount += 1;
            TotalAllocated += amount;
            TotalBlockAbsorbed += absorb;
            res.TotalApplied += amount;
            if (killed) res.KilledCount += 1;
            res.Hits.Add(new AllocationHit(i, body.Id, amount, absorb, hpLoss,
                hpBefore, body.Hp, blockBefore, body.Block, killed));
            if (killed)
            {
                _events.Add(new EnemyIntentEvent
                {
                    Kind = "killed",
                    EnemyId = body.Id,
                    NameKey = body.I18nName,
                    Round = RoundIndex,
                    Value = amount,
                });
            }
        }

        /// <summary>
        /// 确定性 AI 分伤（无头/自动）：优先集火**残血**，同血量时优先**高威胁**。
        /// 返回与手动确认完全一样的结果结构（规则只有 ConfirmAllocation 一份）。
        /// </summary>
        public AllocationResult AutoAllocate()
        {
            if (Draft == null) return AllocationResult.Fail("no_draft");
            var order = new List<int>();
            for (int i = 0; i < Bodies.Count; i++) if (Bodies[i].Alive) order.Add(i);
            order.Sort((a, b) =>
            {
                int c = Bodies[a].Hp.CompareTo(Bodies[b].Hp);
                if (c != 0) return c;
                c = Bodies[b].Threat.CompareTo(Bodies[a].Threat);
                return c != 0 ? c : a.CompareTo(b);
            });
            for (int pass = 0; pass < order.Count + 1 && Draft.Remaining > 0; pass++)
            {
                bool moved = false;
                for (int k = 0; k < order.Count && Draft.Remaining > 0; k++)
                {
                    int i = order[k];
                    if (Draft.Alloc[i] >= Draft.Cap[i]) continue;
                    int before = Draft.Alloc[i];
                    // 自动分伤只喂到"致死阈值"，绝不溢出（溢出会让"扣血 = 分配 − 格挡"这条账对不上）。
                    Draft.TrySet(i, Math.Min(Draft.Cap[i], Draft.Alloc[i] + Draft.Remaining));
                    if (Draft.Alloc[i] != before) moved = true;
                }
                if (!moved) break;
            }
            return ConfirmAllocation();
        }

        /// <summary>把意图事件队列排空（战斗画面的一次性图标反馈）。</summary>
        public List<EnemyIntentEvent> DrainEvents()
        {
            var list = new List<EnemyIntentEvent>(_events);
            _events.Clear();
            return list;
        }

        /// <summary>
        /// 把本轮的 attack 汇总拼成**一道**波次（t=0）—— 多敌人出场也是同一批人一起列阵，
        /// 不是一波一波冲。没有出兵意图就返回空轮次（战斗里敌方 0 人 = 只放 buff/defend）。
        /// </summary>
        public static LevelRound MakeRound(EnemyWavePlan plan, string label)
        {
            var round = new LevelRound { Label = label ?? "" };
            if (plan == null || plan.TotalUnits <= 0) return round;
            var wave = new Wave { T = 0.0 };
            wave.Squads.AddRange(plan.Squads);
            round.Waves.Add(wave);
            return round;
        }

        /// <summary>
        /// 意图的"非出兵部分"在战斗开始时生效（唯一实现）：
        /// buff → 敌方全员挂状态；debuff → **不在这里生效**（BATON_12：下一轮规划开始才挂）。
        /// 数值全在 status_effects.json，这里不写第二份。
        /// </summary>
        public static void ApplyToBattle(BattleSim battle, EnemyWavePlan plan)
        {
            if (battle == null || plan == null) return;
            for (int i = 0; i < plan.Buffs.Count; i++)
            {
                EnemyStatusApply b = plan.Buffs[i];
                if (string.IsNullOrEmpty(b.StatusId)) continue;
                List<BattleUnit> enemies = battle.Survivors(1);
                for (int k = 0; k < enemies.Count; k++)
                    battle.ApplyStatus(enemies[k].Id, b.StatusId, Math.Max(b.Stacks, 1));
            }
        }

        private void Recompute()
        {
            int alive = 0, hp = 0, max = 0, block = 0;
            for (int i = 0; i < Bodies.Count; i++)
            {
                EnemyBodyState b = Bodies[i];
                if (b.Alive) alive += 1;
                hp += Math.Max(b.Hp, 0);
                max += Math.Max(b.MaxHp, 0);
                block += Math.Max(b.Block, 0);
            }
            AliveCount = alive;
            TotalHp = hp;
            TotalMaxHp = max;
            TotalBlock = block;
        }

        /// <summary>自检/探针用的一句话摘要。</summary>
        public string Describe()
        {
            var parts = new List<string>();
            for (int i = 0; i < Bodies.Count; i++)
            {
                EnemyBodyState b = Bodies[i];
                string it = b.Intent != null ? b.Intent.Type : "-";
                parts.Add($"{b.Id}:{b.Hp}/{b.MaxHp}+{b.Block}<{it}>");
            }
            return $"round={RoundIndex} alive={AliveCount} " + string.Join(" ", parts);
        }
    }
}
