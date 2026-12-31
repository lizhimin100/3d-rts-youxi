using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 卡牌原子效果的**运行期接收端**（BATON_12）。
    ///
    /// 为什么需要它：CP / 抽牌 / 常驻产兵属于 <see cref="PlanningMatch"/>，BoardSession 自己能做；
    /// 但"给玩家本体挂状态""给敌人挂状态""扣基地血"属于**一局战役**（CampaignSession / EnemyCampaign），
    /// 棋盘层不许认识它们。所以棋盘只负责把这几类效果转给 sink，由局层决定怎么落地。
    /// </summary>
    public interface ICardEffectSink
    {
        /// <summary>玩家基地失去生命（奉献）。</summary>
        void OnPlayerHpLost(int amount);
        /// <summary>给玩家本体挂一条状态（力量/铁壁/重振/下回合失去力量…）。</summary>
        void OnSelfStatus(string statusId, int stacks);
        /// <summary>给全部存活敌人本体挂一条状态（震慑 → 虚弱）。</summary>
        void OnEnemyStatus(string statusId, int stacks);
        /// <summary>一张 strategy 牌打出成功（愤怒：持有者 +1 力量 + 下回合 -1）。</summary>
        void OnStrategyPlayed();
    }

    /// <summary>
    /// 卡牌原子效果的唯一落地实现（BATON_12）。
    ///
    /// 分工：
    ///   · 本类的 <see cref="ApplyMatchOps"/> 只做**牌桌级**效果（回 CP / 抽牌 / 常驻产兵 / 训练倍率）；
    ///   · 局级效果（self_status / enemy_status / lose_hp）转给 <see cref="ICardEffectSink"/>；
    ///   · 两条路径都返回人读日志，`--check` 与复盘直接读它，不重推规则。
    /// </summary>
    public static class CardEffectRuntime
    {
        /// <summary>
        /// 应用一张通用牌的原子效果（打出成功后调用一次）。
        /// 返回每条效果的日志；没有 sink 时，局级效果会记 `skipped`（纯棋盘自检可接受）。
        /// </summary>
        public static List<string> ApplyGeneral(
            PlanningMatch match, CardDef card, bool upgraded, ICardEffectSink sink)
        {
            var log = new List<string>();
            if (match == null || card == null) return log;
            IReadOnlyList<CardEffectOp> ops = card.OpsOf(upgraded);
            for (int i = 0; i < ops.Count; i++)
            {
                CardEffectOp op = ops[i];
                switch (op.Op)
                {
                    case CardEffectOps.GainCp:
                    {
                        int n = op.StacksOrValue;
                        match.AddCp(n);
                        log.Add($"gain_cp:{n}");
                        break;
                    }
                    case CardEffectOps.DrawCards:
                    {
                        int n = op.StacksOrValue;
                        int drawn = match.DrawCards(n);
                        log.Add($"draw_cards:{drawn}/{n}");
                        break;
                    }
                    case CardEffectOps.PermanentMilitia:
                    {
                        int n = op.StacksOrValue;
                        match.PowerMods.AddOnTrainBonus("alliance_militia", n);
                        log.Add($"permanent_militia:{n}");
                        break;
                    }
                    case CardEffectOps.TrainCountMult:
                    {
                        match.PowerMods.TrainCountMult *= op.Value > 0.0 ? op.Value : 1.0;
                        log.Add($"train_count_mult:{op.Value:0.##}");
                        break;
                    }
                    case CardEffectOps.SelfStatus:
                    {
                        if (sink != null)
                        {
                            sink.OnSelfStatus(op.StatusId, Math.Max(op.Stacks, 1));
                            log.Add($"self_status:{op.StatusId}x{op.Stacks}");
                        }
                        else log.Add($"self_status:{op.StatusId}=skipped");
                        break;
                    }
                    case CardEffectOps.EnemyStatus:
                    {
                        if (sink != null)
                        {
                            sink.OnEnemyStatus(op.StatusId, Math.Max(op.Stacks, 1));
                            log.Add($"enemy_status:{op.StatusId}x{op.Stacks}");
                        }
                        else log.Add($"enemy_status:{op.StatusId}=skipped");
                        break;
                    }
                    case CardEffectOps.LoseHp:
                    {
                        int n = op.StacksOrValue;
                        if (sink != null)
                        {
                            sink.OnPlayerHpLost(n);
                            log.Add($"lose_hp:{n}");
                        }
                        else log.Add($"lose_hp:{n}=skipped");
                        break;
                    }
                    default:
                        log.Add($"op_unknown:{op.Op}");
                        break;
                }
            }
            return log;
        }

        /// <summary>
        /// 策略牌打出后的全局钩子（BATON_12「愤怒」）：
        /// 每打出 1 张 strategy 牌，持有 rage 被动的存活敌人本体 +1 力量，并挂"下回合失去 1 点力量"。
        /// 返回受影响的本体数（0 = 场上没有愤怒持有者）。
        /// </summary>
        public static int OnStrategyPlayed(EnemyRun enemies)
        {
            if (enemies == null) return 0;
            int hit = 0;
            for (int i = 0; i < enemies.Bodies.Count; i++)
            {
                EnemyBodyState body = enemies.Bodies[i];
                if (!body.Alive) continue;
                bool touched = false;
                if (body.HasPassive(EnemyPassives.Rage) && body.Statuses != null)
                {
                    body.Statuses.Apply("strength", 1);
                    body.Statuses.Apply("next_turn_lose_strength", 1);
                    touched = true;
                }
                // BATON_06PD bloodlust：仅当正式类目 = Strategy 的牌被打出时触发；
                // 只累计「本轮临时力量」，绝不写进永久本体状态（回合结束由 EnemyRun.EndRoundStatuses 清零）。
                if (body.HasPassive(EnemyPassives.Bloodlust))
                {
                    body.BloodlustThisRound += Math.Max(enemies.Catalog.BloodlustStrengthPerStrategy, 0);
                    touched = true;
                }
                if (touched) hit += 1;
            }
            return hit;
        }
    }
}
