using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 一轮战斗的结果（双场景之间**唯一**的战果交换物）。
    /// 不含坐标、不含实体引用：只有幸存数、基地伤害、狂暴/差值结算标记与死因。
    /// </summary>
    public sealed class RoundResult
    {
        public int Index;
        public string Label = "";
        public double Seconds;
        public int PlayerSurvivors;
        public int EnemySurvivors;
        /// <summary>按幸存单位 pop_weight 算出的"应扣伤害"（真实幸存人口全量，不封顶）。</summary>
        public double PlayerBaseDamage;
        public double EnemyBaseDamage;
        /// <summary>实际落到基地血上的伤害（差值结算后可能小于应扣）。</summary>
        public double PlayerBaseDamageApplied;
        public double EnemyBaseDamageApplied;
        public double PlayerBaseHpBefore;
        public double EnemyBaseHpBefore;
        public double PlayerBaseHpAfter;
        public double EnemyBaseHpAfter;
        public bool BerserkTriggered;
        public double BerserkSecond = -1.0;
        /// <summary>60 秒到点时双方都还有幸存者 → 走差值结算。</summary>
        public bool TieDiffUsed;
        /// <summary>
        /// **僵持平局**（BATON_E 2026-12-11）：60 秒上限到点、双方都还有活着的实体（含塔）。
        /// 平局轮次 0 光点、0 本体血、0 结算伤害，回规划继续下一轮 —— 不结束远征。
        /// </summary>
        public bool Draw;
        public bool PlayerWiped;
        public bool EnemyWiped;
        public BattleStats Stats;
        /// <summary>
        /// 战后可分伤的点数（2026-11-28 第 5 棒）：= 幸存单兵 pop_weight 合计
        /// （双方都有幸存时按差值），也就是"光点池"里有多少颗光点。
        /// 只有配置了敌人本体的关卡会消费它；旧口径（基地对基地）不看这个字段。
        /// </summary>
        public int DamagePool;

        /// <summary>敌方幸存单位中，真正把基地血打穿的那几个（战败简报用）。</summary>
        public readonly List<string> EnemyFatalUnits = new List<string>();
        public readonly List<string> Notes = new List<string>();

        public string Winner
        {
            get
            {
                if (PlayerBaseDamageApplied > EnemyBaseDamageApplied) return "player";
                if (EnemyBaseDamageApplied > PlayerBaseDamageApplied) return "enemy";
                return "draw";
            }
        }
    }

    /// <summary>
    /// 单轮结算（唯一实现）：60 秒到点或一方全灭后，按幸存单位的 pop_weight 扣基地血。
    ///
    /// 规则（2026-11-24 冻结；2026-12-16 RESULT_01 修订）：
    ///   · 只有一方有幸存 → 该方按幸存单位 pop_weight 之和扣对方；
    ///   · 双方都有幸存（极端 60 秒）→ 按两边总和**差值**扣少的一方（相等不扣）；
    ///   · 双方都没有 → 0 / 0；
    ///   · 有效战果 = 真实幸存人口全量：**取消 48 点固定上限**（`settle.base_damage_cap`
    ///     保留在数据里但不再作用于正式战果结算；塔仍跳过，平局仍 0）。
    /// </summary>
    public static class RoundResolver
    {
        public readonly struct AppliedDamage
        {
            public readonly double PlayerApplied;
            public readonly double EnemyApplied;
            public readonly bool TieDiff;

            public AppliedDamage(double player, double enemy, bool tieDiff)
            {
                PlayerApplied = player;
                EnemyApplied = enemy;
                TieDiff = tieDiff;
            }
        }

        /// <summary>
        /// 纯函数结算（唯一口径，检查/推演共用）：
        ///   · `bothSurvived` = **双方都还有存活实体（含防御塔）**：
        ///       - 两边都有非塔 pop_weight → 只扣差值（相等不扣）；
        ///       - 任一方 pop_weight 为 0（场上只剩塔）→ 该方"顶住了"，**双方都不扣血**
        ///         （2026-12-05 BATON_4：塔是实体化格挡，硬扛到超时 = 0 扣血，也不反伤敌人）；
        ///   · 一方已被清场（连塔都没了）→ 只有幸存方的非塔 pop_weight 扣对方；
        ///   · 可选 `cap` 参数仅供调用方显式约束（&lt;=0 不封顶）；正式结算固定传 0（RESULT_01）。
        /// </summary>
        public static AppliedDamage Resolve(double playerRaw, double enemyRaw, int cap, bool bothSurvived)
        {
            double p = Math.Max(playerRaw, 0.0);
            double e = Math.Max(enemyRaw, 0.0);
            if (cap > 0)
            {
                if (p > cap) p = cap;
                if (e > cap) e = cap;
            }
            if (bothSurvived)
            {
                if (p <= 0.0 || e <= 0.0) return new AppliedDamage(0.0, 0.0, true);
                double diff = Math.Abs(p - e);
                return p > e
                    ? new AppliedDamage(diff, 0.0, true)
                    : (e > p ? new AppliedDamage(0.0, diff, true) : new AppliedDamage(0.0, 0.0, true));
            }
            return new AppliedDamage(p, e, false);
        }

        public static RoundResult Settle(
            int index,
            string label,
            BattleSim battle,
            BattleTuning tuning,
            double playerBaseHpBefore,
            double enemyBaseHpBefore,
            bool timeUp)
        {
            var r = new RoundResult
            {
                Index = index,
                Label = label ?? "",
                Seconds = battle != null ? Math.Round(battle.Time * 10.0) / 10.0 : 0.0,
                PlayerBaseHpBefore = playerBaseHpBefore,
                EnemyBaseHpBefore = enemyBaseHpBefore,
                PlayerBaseHpAfter = playerBaseHpBefore,
                EnemyBaseHpAfter = enemyBaseHpBefore,
                Stats = battle != null ? battle.Stats : null,
            };
            if (battle == null) return r;

            r.PlayerSurvivors = battle.Survivors(0).Count;
            r.EnemySurvivors = battle.Survivors(1).Count;
            r.PlayerWiped = r.PlayerSurvivors == 0;
            r.EnemyWiped = r.EnemySurvivors == 0;
            r.BerserkTriggered = battle.Berserk;
            r.BerserkSecond = battle.BerserkAt;

            // BATON_E：僵持平局是**独立分支**，绝不落进"差值结算"。
            // 平局 = 0 光点 / 0 本体血 / 0 结算伤害；塔与幸存者都照旧算"这一方还站着"。
            if (battle.Draw)
            {
                r.Draw = true;
                r.PlayerSurvivors = battle.Survivors(0).Count;
                r.EnemySurvivors = battle.Survivors(1).Count;
                r.PlayerBaseDamage = 0.0;
                r.EnemyBaseDamage = 0.0;
                r.PlayerBaseDamageApplied = 0.0;
                r.EnemyBaseDamageApplied = 0.0;
                r.TieDiffUsed = false;
                r.DamagePool = 0;
                r.Notes.Add($"60 秒僵持平局：双方各剩 {r.PlayerSurvivors}/{r.EnemySurvivors} 个实体" +
                            $"（含塔），0 光点 / 0 本体血");
                r.EnemyBaseHpAfter = Math.Max(enemyBaseHpBefore, 0.0);
                r.PlayerBaseHpAfter = Math.Max(playerBaseHpBefore, 0.0);
                return r;
            }


            // RESULT_01：有效战果 = 真实幸存人口全量，不再套用 settle.base_damage_cap。
            double pRaw = battle.SurvivorBaseDamage(0);
            double eRaw = battle.SurvivorBaseDamage(1);
            r.PlayerBaseDamage = pRaw;
            r.EnemyBaseDamage = eRaw;

            // 2026-12-05 BATON_4：「双方还有没有人在场上」按**实体**算（含 is_tower 的塔），
            // 与"有没有非塔 pop_weight"分开 —— 只剩塔的一方不算被清场，也不吃扣血。
            bool playerHolds = r.PlayerSurvivors > 0;
            bool enemyHolds = r.EnemySurvivors > 0;
            bool bothSurvived = playerHolds && enemyHolds;
            var applied = Resolve(pRaw, eRaw, 0, bothSurvived);
            r.PlayerBaseDamageApplied = applied.PlayerApplied;
            r.EnemyBaseDamageApplied = applied.EnemyApplied;
            r.TieDiffUsed = applied.TieDiff;
            // 光点池 = 这一轮"打出去"的伤害点数（有敌人本体的关卡拿它做分伤预算）。
            r.DamagePool = (int)Math.Round(Math.Max(applied.PlayerApplied, 0.0));

            if (bothSurvived)
            {
                if (pRaw <= 0.0 || eRaw <= 0.0)
                {
                    // 只剩防御塔的一方 = 硬扛住了：血量 0 扣，也不反伤对手。
                    r.Notes.Add($"塔群据守：我方非塔 pop_weight {pRaw:0.#} / 敌方 {eRaw:0.#}，" +
                                $"双方本体 0 扣血（存活塔 {CountTowers(battle, 0)} 座）");
                }
                else if (pRaw > eRaw)
                    r.Notes.Add($"60 秒双方均有幸存：{pRaw:0.#} vs {eRaw:0.#}，差值 {applied.PlayerApplied:0.#} 扣敌方基地");
                else if (eRaw > pRaw)
                {
                    r.Notes.Add($"60 秒双方均有幸存：{pRaw:0.#} vs {eRaw:0.#}，差值 {applied.EnemyApplied:0.#} 扣我方基地");
                    CollectEnemyFatalUnits(battle, r);
                }
                else
                {
                    r.Notes.Add($"60 秒双方幸存 pop_weight 相等（{pRaw:0.#}），本轮不扣血");
                }
            }
            else if (pRaw > 0.0)
            {
                r.Notes.Add($"敌方全灭：{r.PlayerSurvivors} 名幸存，扣敌方基地 {pRaw:0.#}");
            }
            else if (eRaw > 0.0)
            {
                r.Notes.Add($"我方全灭（连塔一起被清光）：{r.EnemySurvivors} 名幸存，扣我方基地 {eRaw:0.#}");
                CollectEnemyFatalUnits(battle, r);
            }
            else if (!playerHolds && !enemyHolds)
            {
                r.Notes.Add("双方都被清光（含塔）：本轮不扣血");
            }
            else
            {
                r.Notes.Add($"双方都没有非塔幸存者（存活塔 {CountTowers(battle, 0)}/{CountTowers(battle, 1)} 座）：本轮不扣血");
            }

            r.EnemyBaseHpAfter = Math.Max(enemyBaseHpBefore - r.PlayerBaseDamageApplied, 0.0);
            r.PlayerBaseHpAfter = Math.Max(playerBaseHpBefore - r.EnemyBaseDamageApplied, 0.0);
            if (timeUp && !r.TieDiffUsed) r.Notes.Add("60 秒到点，按幸存者结算");
            return r;
        }

        /// <summary>某一方还站着的防御塔座数（塔是实体，结算口径要能单独读它）。</summary>
        private static int CountTowers(BattleSim battle, int side)
        {
            if (battle == null) return 0;
            int n = 0;
            List<BattleUnit> list = battle.Survivors(side);
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Def != null && list[i].Def.IsTower) n += 1;
            }
            return n;
        }

        private static void CollectEnemyFatalUnits(BattleSim battle, RoundResult r)
        {
            r.EnemyFatalUnits.Clear();
            List<BattleUnit> list = battle.Survivors(1);
            list.Sort((a, b) => b.Def.PopWeightOf(b.Star).CompareTo(a.Def.PopWeightOf(a.Star)));
            foreach (BattleUnit s in list)
            {
                double dmg = s.Def.PopWeightOf(s.Star);
                if (dmg <= 0.0) continue;
                r.EnemyFatalUnits.Add($"{s.Def.DisplayName}★{s.Star}({dmg:0.#})");
                if (r.EnemyFatalUnits.Count >= 6) break;
            }
        }
    }
}
