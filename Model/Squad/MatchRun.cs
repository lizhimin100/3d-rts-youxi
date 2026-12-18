using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>一局里的一轮（报告用 DTO，不含规则）。</summary>
    public sealed class MatchRound
    {
        public string Kind = "";
        public string Label = "";
        public double Seconds;
        public double PlayerBaseHp;
        public double EnemyBaseHp;
        /// <summary>本轮按幸存 pop_weight 打出的伤害（唯一扣血口径）。</summary>
        public double PlayerBaseDamage;
        public double EnemyBaseDamage;
        public bool TieDiffUsed;
        public bool BerserkTriggered;
        public BattleStats Stats;
    }

    /// <summary>
    /// 一局（单轮单场死斗循环）的战斗结果 —— **纯报告 DTO**。
    ///
    /// 2026-11-27：这里原本是"第二条规则实现"（MatchRun 自己排波次、自己结算），
    /// 与 CampaignRun 重复维护。现在它只剩数据结构：规则一律由 <see cref="CampaignRun"/> 跑，
    /// 这里只把 <see cref="CampaignResult"/> 摊平成推演报告要的字段。
    /// </summary>
    public sealed class MatchResult
    {
        public string ArenaId = "";
        public string ArenaName = "";
        public int Seed;
        public string Outcome = "";
        public string OutcomeText = "";
        public double PlayerBaseHp;
        public double EnemyBaseHp;
        public double PlayerBaseHpStart;
        public double EnemyBaseHpStart;
        public double Seconds;
        public int PlayerUnitsProduced;
        public int EnemyUnitsProduced;
        public int PlayerUnitsLost;
        public int EnemyUnitsLost;
        public double PlayerDamage;
        public double EnemyDamage;
        public int PlayerKills;
        public int EnemyKills;
        public int StuckEvents;
        public double PlayerBaseDamageDealt;
        /// <summary>敌方打出的基地伤害（只读观测：CAMP_REFORGE_04 后旧牌组火力下降，单轮可能只由敌方扣血）。</summary>
        public double EnemyBaseDamageDealt;
        public int RoundsPlayed;
        public int BerserkRounds;
        public int TieDiffRounds;
        public double AvgPathLength;
        public double AvgStraightLength;
        public int OverlapPairsMax;
        public double OverlapDepthMax;
        public int OverlapPairsAfterMax;
        public double OverlapDepthAfterMax;
        public int OverlapAfterTicks;
        public double UnfiredEngagedSeconds;
        public double HeadingFlipsPerSec;

        /// <summary>建造牌卡手：本局一共抽到几张建造牌 / 其中几张规划结束时还攥在手里。</summary>
        public int BuildCardsDrawn;
        public int BuildCardsStuck;

        /// <summary>第 1~2 轮抽到的牌数 / 其中"一格都打不出去"的死手牌数（2026-12-02）。</summary>
        public int EarlyCardsSeen;
        public int EarlyBricks;
        /// <summary>2 合 1 升星（2026-12-05 BATON_4）：本局升星次数 / 见过的最高建筑星级。</summary>
        public int MergeUpgrades;
        public int MaxBuildingStar;

        /// <summary>本局单侧最大同时在场实体数（跨轮取最大；塔也算实体）。</summary>
        public int MaxConcurrentPlayer;
        public int MaxConcurrentEnemy;

        public readonly List<MatchRound> Rounds = new List<MatchRound>();
        public readonly Dictionary<string, UnitStat> PlayerByUnit = new Dictionary<string, UnitStat>(StringComparer.Ordinal);
        public readonly Dictionary<string, UnitStat> EnemyByUnit = new Dictionary<string, UnitStat>(StringComparer.Ordinal);
        public readonly List<string> ReviewCodes = new List<string>();
        public readonly List<string> Reviews = new List<string>();
        public string TopReason = "";
    }
}
