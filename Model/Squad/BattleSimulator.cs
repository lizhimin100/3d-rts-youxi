using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>100 局报告里的一行。</summary>
    public sealed class SimRow
    {
        public int Index;
        public int Seed;
        public string Outcome = "";
        public string OutcomeText = "";
        public double PlayerHp;
        public double EnemyHp;
        public double PlayerHpPct;
        public int PlayerUnits;
        public int EnemyUnits;
        public int PlayerUnitsLost;
        public int EnemyUnitsLost;
        public double PlayerDamage;
        public double EnemyDamage;
        public double DpsPerMember;
        public double Seconds;
        public int StuckEvents;
        public int CpLeft;
        public string TopReason = "";
        public int OverlapPairsMax;
        public double OverlapDepthMax;
        public double OverlapWorstTime = -1.0;
        public int OverlapWorstA = -1;
        public int OverlapWorstB = -1;
        public int OverlapPairsAfterMax;
        public double OverlapDepthAfterMax;
        public int OverlapAfterTicks;
        public double UnfiredEngagedSeconds;
        public double HeadingFlipsPerSec;
        public int Rounds;
        public double BaseDamageDealt;
        public int BerserkRounds;
        public int TieDiffRounds;
        public int MaxConcurrentPlayer;
        public int MaxConcurrentEnemy;
    }

    /// <summary>一批推演的汇总（--simulate 的返回）。</summary>
    public sealed class SimSummary
    {
        public bool Ok;
        public string ArenaId = "";
        public string ArenaName = "";
        public int Games;
        public int SeedBase;
        public int Wins;
        public int Losses;
        public int Draws;
        public double WinRate;
        public double AvgPlayerHp;
        public double AvgEnemyHp;
        public double AvgPlayerHpPct;
        public double AvgSeconds;
        public double AvgPlayerUnits;
        public double AvgEnemyUnits;
        public double AvgPlayerUnitsLost;
        public double AvgEnemyUnitsLost;
        public double AvgPlayerDps;
        public double AvgPlayerDpsPerMember;
        public double AvgPlayerDamage;
        public double AvgPathLength;
        public double AvgPathStraightRatio;
        public double AvgStuckEvents;
        public int TotalPlayerKills;
        public int TotalEnemyKills;
        public double AvgOverlapPairsMax;
        public double AvgOverlapDepthMaxMeters;
        public double AvgOverlapPairsAfterMax;
        public double AvgOverlapDepthAfterMaxMeters;
        public double AvgOverlapAfterTicks;
        public double AvgUnfiredEngagedSeconds;
        public double AvgHeadingFlipsPerSec;
        public double AvgRounds;
        public double RoundSecondsP50;
        public double RoundSecondsInBandRate;
        public double AvgRoundBaseDamage;
        public double BerserkRoundRate;
        public double TieDiffRoundRate;
        public int TotalRounds;
        public int TotalBerserkRounds;
        public int TotalTieDiffRounds;
        public double AvgPlayerBaseDamageDealt;
        /// <summary>敌方打出的基地伤害（只读观测；与 AvgPlayerBaseDamageDealt 同一口径）。</summary>
        public double AvgEnemyBaseDamageDealt;
        /// <summary>敌方每轮打出的基地伤害（AvgEnemyBaseDamageDealt / 总轮数）。</summary>
        public double AvgRoundEnemyBaseDamage;
        /// <summary>建造牌卡手：抽到几张 / 打不出去几张 / 比例。</summary>
        public int BuildCardsDrawn;
        public int BuildCardsStuck;
        public double BuildCardStuckRate;
        /// <summary>第 1~2 轮死手牌：抽到几张 / 其中一格都打不出去的几张 / 比例（2026-12-02）。</summary>
        public int EarlyCardsSeen;
        public int EarlyBricks;
        public double EarlyBrickRate;
        /// <summary>2 合 1 升星读数（2026-12-05 BATON_4）：整批对局累计升星次数 / 见过的最高建筑星级。</summary>
        public int TotalMergeUpgrades;
        public int MaxBuildingStar;
        /// <summary>单侧最大同时在场实体数（多局取最大）。</summary>
        public int MaxConcurrentPlayer;
        public int MaxConcurrentEnemy;
        public readonly Dictionary<int, int> RoundHistogram = new Dictionary<int, int>();
        public readonly Dictionary<string, int> ReviewCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        public readonly Dictionary<string, UnitStat> PlayerByUnit = new Dictionary<string, UnitStat>(StringComparer.Ordinal);
        public readonly Dictionary<string, UnitStat> EnemyByUnit = new Dictionary<string, UnitStat>(StringComparer.Ordinal);
        public readonly List<double> RoundSeconds = new List<double>();
        public readonly List<SimRow> Rows = new List<SimRow>();
        public readonly List<MatchResult> Samples = new List<MatchResult>();
        public readonly List<string> Errors = new List<string>();

        // ---- 2026-11-28 第 5 棒：多敌人本体 / 意图 / 分伤读数 ----
        /// <summary>base（基地对基地，旧关卡）/ enemies（敌人本体 + 意图 + 分伤）。</summary>
        public string Mode = "base";
        public int EnemyBodiesTotal;
        public double AvgEnemyBodiesKilled;
        public double AvgAllocationRounds;
        public double AvgAllocated;
        /// <summary>整场防御塔读数（第 6 棒）：立起总座数 / 有塔的轮次 / 被打掉的总座数 / 玩家侧塔数。</summary>
        public int TotalTowersSpawned;
        public int TowerRounds;
        public int TotalTowersKilled;
        public int TotalPlayerTowers;
        public double AvgTowersPerGame;
        public double TowerRoundRate;
        public double AvgTowersKilled;
        public double AvgBlockAbsorbed;
        /// <summary>每轮分伤点数的中位数（光点池规模）。</summary>
        public int PoolP50;
        public readonly Dictionary<string, int> IntentCounts = new Dictionary<string, int>(StringComparer.Ordinal);
    }

    /// <summary>
    /// 批量推演（--simulate）：每局独立种子，整局交给 <see cref="CampaignRun.Run"/>。
    ///
    /// 2026-11-27 关键改动：这里**不再有第二套规则**。以前 MatchRun 自己排波次、自己结算，
    /// 与新内核越漂越远；现在只做"多跑几次 + 聚合读数"，规则永远只有 CampaignRun 一份。
    /// 无头推演会跳过布阵倒计时（BattleSim.BeginFormation(0)），100 局零等待。
    /// </summary>
    public static class BattleSimulator
    {
        public static SimSummary Run(
            UnitCatalog units,
            CombatRules combat,
            PlanningConfig planning,
            BattleArena arena,
            int games,
            int seedBase,
            IDictionary<string, object> tuning = null,
            StatusCatalog statuses = null,
            EnemyCatalog enemies = null)
        {
            var summary = new SimSummary
            {
                ArenaId = arena != null ? arena.Id : "",
                ArenaName = arena != null ? arena.DisplayName : "",
                Games = Math.Max(1, Math.Min(games, 500)),
                SeedBase = seedBase,
            };
            if (arena == null)
            {
                summary.Ok = false;
                summary.Errors.Add("缺少战场数据");
                return summary;
            }
            // 本关配了敌人本体 → 走「本体 + 意图 + 分伤」；否则保持旧的基地对基地口径。
            bool enemyMode = enemies != null && enemies.Count > 0 &&
                             arena.Level != null && arena.Level.HasEnemies;
            summary.Mode = enemyMode ? "enemies" : "base";
            summary.EnemyBodiesTotal = enemyMode ? arena.Level.Enemies.Count : 0;

            var winSamples = new List<MatchResult>();
            var pools = new List<int>();
            double totalSeconds = 0.0;
            double totalMemberSeconds = 0.0;
            double totalPath = 0.0;
            double totalStraight = 0.0;
            int pathGames = 0;

            for (int i = 0; i < summary.Games; i++)
            {
                int seed = seedBase + i;
                MatchResult r;
                try
                {
                    CampaignResult cr = enemyMode
                        ? EnemyCampaign.Run(units, combat, planning,
                            arena.ShellDict, arena.LayoutDict, arena, arena.Level, enemies,
                            seed, tuning, statuses)
                        : CampaignRun.Run(units, combat, planning,
                            arena.ShellDict, arena.LayoutDict, arena, arena.Level, seed, tuning, statuses);
                    r = FromCampaign(cr, arena, seed);
                    if (enemyMode)
                    {
                        summary.AvgEnemyBodiesKilled += cr.EnemyBodiesKilled;
                        summary.AvgAllocationRounds += cr.AllocationRounds;
                        summary.AvgAllocated += cr.TotalAllocated;
                        summary.AvgBlockAbsorbed += cr.TotalBlockAbsorbed;
                        summary.TotalTowersSpawned += cr.TowersSpawned;
                        summary.TowerRounds += cr.TowerRounds;
                        summary.TotalTowersKilled += cr.TowersKilled;
                        summary.TotalPlayerTowers += cr.PlayerTowersSpawned;
                        foreach (int pool in cr.Pools) pools.Add(pool);
                        foreach (var kv in cr.IntentCounts)
                        {
                            summary.IntentCounts.TryGetValue(kv.Key, out int n);
                            summary.IntentCounts[kv.Key] = n + kv.Value;
                        }
                    }
                }
                catch (Exception e)
                {
                    summary.Ok = false;
                    summary.Errors.Add($"第 {i + 1} 局异常：{e.GetType().Name}: {e.Message}");
                    return summary;
                }

                summary.Wins += r.Outcome == "win" ? 1 : 0;
                summary.Losses += r.Outcome == "lose" ? 1 : 0;
                summary.Draws += r.Outcome == "draw" ? 1 : 0;
                summary.AvgPlayerHp += r.PlayerBaseHp;
                summary.AvgEnemyHp += r.EnemyBaseHp;
                summary.AvgPlayerHpPct += r.PlayerBaseHpStart > 0.0 ? r.PlayerBaseHp / r.PlayerBaseHpStart : 0.0;
                summary.AvgSeconds += r.Seconds;
                summary.AvgPlayerUnits += r.PlayerUnitsProduced;
                summary.AvgEnemyUnits += r.EnemyUnitsProduced;
                summary.AvgPlayerUnitsLost += r.PlayerUnitsLost;
                summary.AvgEnemyUnitsLost += r.EnemyUnitsLost;
                summary.AvgPlayerDamage += r.PlayerDamage;
                summary.AvgStuckEvents += r.StuckEvents;
                summary.AvgOverlapPairsMax += r.OverlapPairsMax;
                summary.AvgOverlapDepthMaxMeters += r.OverlapDepthMax * RtsUnits.R1;
                summary.AvgOverlapPairsAfterMax += r.OverlapPairsAfterMax;
                summary.AvgOverlapDepthAfterMaxMeters += r.OverlapDepthAfterMax * RtsUnits.R1;
                summary.AvgOverlapAfterTicks += r.OverlapAfterTicks;
                summary.AvgUnfiredEngagedSeconds += r.UnfiredEngagedSeconds;
                summary.AvgHeadingFlipsPerSec += r.HeadingFlipsPerSec;
                summary.TotalRounds += r.RoundsPlayed;
                summary.TotalBerserkRounds += r.BerserkRounds;
                summary.TotalTieDiffRounds += r.TieDiffRounds;
                summary.AvgPlayerBaseDamageDealt += r.PlayerBaseDamageDealt;
                summary.AvgEnemyBaseDamageDealt += r.EnemyBaseDamageDealt;
                summary.BuildCardsDrawn += r.BuildCardsDrawn;
                summary.BuildCardsStuck += r.BuildCardsStuck;
                summary.EarlyCardsSeen += r.EarlyCardsSeen;
                summary.EarlyBricks += r.EarlyBricks;
                summary.TotalMergeUpgrades += r.MergeUpgrades;
                if (r.MaxBuildingStar > summary.MaxBuildingStar)
                    summary.MaxBuildingStar = r.MaxBuildingStar;
                if (r.MaxConcurrentPlayer > summary.MaxConcurrentPlayer)
                    summary.MaxConcurrentPlayer = r.MaxConcurrentPlayer;
                if (r.MaxConcurrentEnemy > summary.MaxConcurrentEnemy)
                    summary.MaxConcurrentEnemy = r.MaxConcurrentEnemy;
                summary.RoundHistogram.TryGetValue(r.RoundsPlayed, out int roundCount);
                summary.RoundHistogram[r.RoundsPlayed] = roundCount + 1;
                summary.TotalPlayerKills += r.PlayerKills;
                summary.TotalEnemyKills += r.EnemyKills;
                totalSeconds += r.Seconds;
                foreach (var kv in r.PlayerByUnit) totalMemberSeconds += kv.Value.AliveSeconds;
                if (r.AvgPathLength > 0.0)
                {
                    totalPath += r.AvgPathLength;
                    totalStraight += r.AvgStraightLength;
                    pathGames += 1;
                }
                MergeUnits(summary.PlayerByUnit, r.PlayerByUnit);
                MergeUnits(summary.EnemyByUnit, r.EnemyByUnit);
                for (int q = 0; q < r.Rounds.Count; q++) summary.RoundSeconds.Add(r.Rounds[q].Seconds);
                foreach (string code in r.ReviewCodes)
                {
                    summary.ReviewCounts.TryGetValue(code, out int n);
                    summary.ReviewCounts[code] = n + 1;
                }

                summary.Rows.Add(new SimRow
                {
                    Index = i + 1,
                    Seed = seed,
                    Outcome = r.Outcome,
                    OutcomeText = r.OutcomeText,
                    PlayerHp = Math.Round(r.PlayerBaseHp),
                    EnemyHp = Math.Round(r.EnemyBaseHp),
                    PlayerHpPct = Math.Round((r.PlayerBaseHpStart > 0.0 ? r.PlayerBaseHp / r.PlayerBaseHpStart : 0.0) * 100.0),
                    PlayerUnits = r.PlayerUnitsProduced,
                    EnemyUnits = r.EnemyUnitsProduced,
                    PlayerUnitsLost = r.PlayerUnitsLost,
                    EnemyUnitsLost = r.EnemyUnitsLost,
                    PlayerDamage = Math.Round(r.PlayerDamage),
                    EnemyDamage = Math.Round(r.EnemyDamage),
                    DpsPerMember = Math.Round(DpsOf(r.PlayerByUnit), 2),
                    Seconds = r.Seconds,
                    StuckEvents = r.StuckEvents,
                    CpLeft = 0,
                    TopReason = r.TopReason,
                    OverlapPairsMax = r.OverlapPairsMax,
                    OverlapDepthMax = Math.Round(r.OverlapDepthMax * RtsUnits.R1, 3),
                    OverlapPairsAfterMax = r.OverlapPairsAfterMax,
                    OverlapDepthAfterMax = Math.Round(r.OverlapDepthAfterMax * RtsUnits.R1, 3),
                    OverlapAfterTicks = r.OverlapAfterTicks,
                    UnfiredEngagedSeconds = Math.Round(r.UnfiredEngagedSeconds, 1),
                    HeadingFlipsPerSec = r.HeadingFlipsPerSec,
                    Rounds = r.RoundsPlayed,
                    BaseDamageDealt = Math.Round(r.PlayerBaseDamageDealt, 1),
                    BerserkRounds = r.BerserkRounds,
                    TieDiffRounds = r.TieDiffRounds,
                    MaxConcurrentPlayer = r.MaxConcurrentPlayer,
                    MaxConcurrentEnemy = r.MaxConcurrentEnemy,
                });

                if (summary.Samples.Count < 3 && r.Outcome != "win") summary.Samples.Add(r);
                else if (winSamples.Count < 3 && r.Outcome == "win") winSamples.Add(r);
            }

            int nGames = summary.Games;
            summary.Ok = summary.Errors.Count == 0;
            summary.WinRate = Math.Round((double)summary.Wins / nGames * 1000.0) / 1000.0;
            summary.AvgPlayerHp = Round1(summary.AvgPlayerHp / nGames);
            summary.AvgEnemyHp = Round1(summary.AvgEnemyHp / nGames);
            summary.AvgPlayerHpPct = Math.Round(summary.AvgPlayerHpPct / nGames * 1000.0) / 10.0;
            summary.AvgSeconds = Round1(summary.AvgSeconds / nGames);
            summary.AvgPlayerUnits = Round1(summary.AvgPlayerUnits / nGames);
            summary.AvgEnemyUnits = Round1(summary.AvgEnemyUnits / nGames);
            summary.AvgPlayerUnitsLost = Round1(summary.AvgPlayerUnitsLost / nGames);
            summary.AvgEnemyUnitsLost = Round1(summary.AvgEnemyUnitsLost / nGames);
            summary.AvgPlayerDamage = Round1(summary.AvgPlayerDamage / nGames);
            summary.AvgStuckEvents = Round1(summary.AvgStuckEvents / nGames);
            summary.AvgOverlapPairsMax = Round1(summary.AvgOverlapPairsMax / nGames);
            summary.AvgOverlapDepthMaxMeters = Math.Round(summary.AvgOverlapDepthMaxMeters / nGames * 1000.0) / 1000.0;
            summary.AvgOverlapPairsAfterMax = Round1(summary.AvgOverlapPairsAfterMax / nGames);
            summary.AvgOverlapDepthAfterMaxMeters = Math.Round(summary.AvgOverlapDepthAfterMaxMeters / nGames * 1000.0) / 1000.0;
            summary.AvgOverlapAfterTicks = Round1(summary.AvgOverlapAfterTicks / nGames);
            summary.AvgUnfiredEngagedSeconds = Round1(summary.AvgUnfiredEngagedSeconds / nGames);
            summary.AvgHeadingFlipsPerSec = Math.Round(summary.AvgHeadingFlipsPerSec / nGames * 100.0) / 100.0;
            double totalBaseDealt = summary.AvgPlayerBaseDamageDealt;
            summary.AvgPlayerBaseDamageDealt = Round1(totalBaseDealt / nGames);
            summary.AvgEnemyBaseDamageDealt = Round1(summary.AvgEnemyBaseDamageDealt / nGames);
            summary.AvgRounds = Round1((double)summary.TotalRounds / nGames);
            summary.BuildCardStuckRate = summary.BuildCardsDrawn > 0
                ? Math.Round((double)summary.BuildCardsStuck / summary.BuildCardsDrawn * 1000.0) / 1000.0
                : 0.0;
            summary.EarlyBrickRate = summary.EarlyCardsSeen > 0
                ? Math.Round((double)summary.EarlyBricks / summary.EarlyCardsSeen * 1000.0) / 1000.0
                : 0.0;
            if (summary.RoundSeconds.Count > 0)
            {
                var sorted = new List<double>(summary.RoundSeconds);
                sorted.Sort();
                summary.RoundSecondsP50 = Round1(sorted[sorted.Count / 2]);
                BalanceBand.RoundSecondsBand(summary.Mode, out double secMin, out double secMax);
                int inBand = 0;
                foreach (double sec in sorted)
                    if (sec >= secMin && sec <= secMax) inBand += 1;
                summary.RoundSecondsInBandRate = Math.Round((double)inBand / sorted.Count * 1000.0) / 1000.0;
            }
            summary.AvgRoundBaseDamage = summary.TotalRounds > 0 ? Round1(totalBaseDealt / summary.TotalRounds) : 0.0;
            summary.AvgRoundEnemyBaseDamage = summary.TotalRounds > 0
                ? Round1(summary.AvgEnemyBaseDamageDealt / summary.TotalRounds) : 0.0;
            summary.BerserkRoundRate = summary.TotalRounds > 0
                ? Math.Round((double)summary.TotalBerserkRounds / summary.TotalRounds * 1000.0) / 1000.0
                : 0.0;
            summary.TieDiffRoundRate = summary.TotalRounds > 0
                ? Math.Round((double)summary.TotalTieDiffRounds / summary.TotalRounds * 1000.0) / 1000.0
                : 0.0;
            summary.AvgPlayerDps = totalSeconds > 1e-6
                ? Round1(summary.AvgPlayerDamage * nGames / totalSeconds) : 0.0;
            summary.AvgPlayerDpsPerMember = totalMemberSeconds > 1e-6
                ? Math.Round(SumDamage(summary.PlayerByUnit) / totalMemberSeconds * 100.0) / 100.0
                : 0.0;
            summary.AvgPathLength = pathGames > 0 ? Round1(totalPath / pathGames) : 0.0;
            if (pathGames > 0 && totalStraight > 1e-6)
                summary.AvgPathStraightRatio = Math.Round(totalPath / totalStraight * 1000.0) / 1000.0;

            // 多敌人本体读数（base 模式下保持 0，报告里不打印）。
            if (enemyMode)
            {
                summary.AvgEnemyBodiesKilled = Round1(summary.AvgEnemyBodiesKilled / nGames);
                summary.AvgAllocationRounds = Round1(summary.AvgAllocationRounds / nGames);
                summary.AvgAllocated = Round1(summary.AvgAllocated / nGames);
                summary.AvgBlockAbsorbed = Round1(summary.AvgBlockAbsorbed / nGames);
                summary.AvgTowersPerGame = Round1((double)summary.TotalTowersSpawned / nGames);
                summary.AvgTowersKilled = Round1((double)summary.TotalTowersKilled / nGames);
                summary.TowerRoundRate = summary.TotalRounds > 0
                    ? Math.Round((double)summary.TowerRounds / summary.TotalRounds * 1000.0) / 1000.0
                    : 0.0;
                if (pools.Count > 0)
                {
                    var sortedPools = new List<int>(pools);
                    sortedPools.Sort();
                    summary.PoolP50 = sortedPools[sortedPools.Count / 2];
                }
            }

            if (summary.Samples.Count < 3)
            {
                foreach (MatchResult r in winSamples)
                {
                    if (summary.Samples.Count >= 3) break;
                    summary.Samples.Add(r);
                }
            }
            return summary;
        }

        /// <summary>`CampaignResult` → 报告 DTO（**纯搬运，不重算任何规则**）。</summary>
        private static MatchResult FromCampaign(CampaignResult cr, BattleArena arena, int seed)
        {
            var r = new MatchResult
            {
                ArenaId = arena != null ? arena.Id : "",
                ArenaName = arena != null ? arena.DisplayName : "",
                Seed = seed,
                Outcome = cr.Outcome,
                OutcomeText = cr.OutcomeText,
                PlayerBaseHp = cr.PlayerBaseHp,
                EnemyBaseHp = cr.EnemyBaseHp,
                PlayerBaseHpStart = cr.PlayerBaseHpStart,
                EnemyBaseHpStart = cr.EnemyBaseHpStart,
                Seconds = cr.Seconds,
                PlayerUnitsProduced = cr.PlayerUnitsProduced,
                EnemyUnitsProduced = cr.EnemyUnitsSpawned,
                RoundsPlayed = cr.Rounds,
                BerserkRounds = cr.BerserkRounds,
                TieDiffRounds = cr.TieDiffRounds,
                PlayerBaseDamageDealt = cr.PlayerBaseDamageDealt,
                BuildCardsDrawn = cr.BuildCardsDrawn,
                BuildCardsStuck = cr.BuildCardsStuck,
                EarlyCardsSeen = cr.EarlyCardsSeen,
                EarlyBricks = cr.EarlyBricks,
                MergeUpgrades = cr.MergeUpgrades,
                MaxBuildingStar = cr.MaxBuildingStar,
                TopReason = cr.Outcome,
            };

            double path = 0.0;
            double straight = 0.0;
            int pathN = 0;
            var codes = new HashSet<string>(StringComparer.Ordinal);
            foreach (RoundResult rr in cr.RoundResults)
            {
                r.Rounds.Add(new MatchRound
                {
                    Label = rr.Label,
                    Seconds = rr.Seconds,
                    PlayerBaseHp = rr.PlayerBaseHpAfter,
                    EnemyBaseHp = rr.EnemyBaseHpAfter,
                    PlayerBaseDamage = rr.PlayerBaseDamageApplied,
                    EnemyBaseDamage = rr.EnemyBaseDamageApplied,
                    TieDiffUsed = rr.TieDiffUsed,
                    BerserkTriggered = rr.BerserkTriggered,
                    Stats = rr.Stats,
                });
                r.EnemyBaseDamageDealt += rr.EnemyBaseDamageApplied;
                if (rr.Stats != null)
                {
                    r.PlayerDamage += rr.Stats.PlayerDamage;
                    r.EnemyDamage += rr.Stats.EnemyDamage;
                    r.PlayerKills += rr.Stats.PlayerKills;
                    r.EnemyKills += rr.Stats.EnemyKills;
                    r.PlayerUnitsLost += rr.Stats.PlayerUnitsLost;
                    r.EnemyUnitsLost += rr.Stats.EnemyUnitsLost;
                    r.StuckEvents += rr.Stats.StuckEvents;
                    if (rr.Stats.OverlapPairsMax > r.OverlapPairsMax) r.OverlapPairsMax = rr.Stats.OverlapPairsMax;
                    if (rr.Stats.OverlapDepthMax > r.OverlapDepthMax) r.OverlapDepthMax = rr.Stats.OverlapDepthMax;
                    if (rr.Stats.OverlapPairsAfterMax > r.OverlapPairsAfterMax)
                        r.OverlapPairsAfterMax = rr.Stats.OverlapPairsAfterMax;
                    if (rr.Stats.OverlapDepthAfterMax > r.OverlapDepthAfterMax)
                        r.OverlapDepthAfterMax = rr.Stats.OverlapDepthAfterMax;
                    r.OverlapAfterTicks += rr.Stats.OverlapAfterTicks;
                    r.UnfiredEngagedSeconds += rr.Stats.UnfiredEngagedSeconds;
                    if (rr.Stats.MaxConcurrentPlayer > r.MaxConcurrentPlayer)
                        r.MaxConcurrentPlayer = rr.Stats.MaxConcurrentPlayer;
                    if (rr.Stats.MaxConcurrentEnemy > r.MaxConcurrentEnemy)
                        r.MaxConcurrentEnemy = rr.Stats.MaxConcurrentEnemy;
                    if (rr.Stats.AvgPathLength > 0.0)
                    {
                        path += rr.Stats.AvgPathLength;
                        straight += rr.Stats.AvgStraightLength;
                        pathN += 1;
                    }
                    MergeUnits(r.PlayerByUnit, rr.Stats.PlayerByUnit);
                    MergeUnits(r.EnemyByUnit, rr.Stats.EnemyByUnit);
                }
                if (rr.BerserkTriggered) codes.Add("berserk");
                if (rr.TieDiffUsed) codes.Add("tie_diff");
                if (rr.PlayerWiped) codes.Add("player_wiped");
                if (rr.EnemyWiped) codes.Add("enemy_wiped");
                foreach (string note in rr.Notes) if (r.Reviews.Count < 12) r.Reviews.Add(note);
            }
            if (cr.Outcome == "win") codes.Add("win");
            else if (cr.Outcome == "lose") codes.Add("lose");
            else codes.Add("draw");
            foreach (string c in codes) r.ReviewCodes.Add(c);
            if (pathN > 0)
            {
                r.AvgPathLength = Math.Round(path / pathN, 1);
                r.AvgStraightLength = Math.Round(straight / pathN, 1);
            }
            return r;
        }

        private static double Round1(double v) => Math.Round(v * 10.0) / 10.0;

        private static void MergeUnits(Dictionary<string, UnitStat> dst, Dictionary<string, UnitStat> src)
        {
            foreach (var kv in src)
            {
                if (!dst.TryGetValue(kv.Key, out UnitStat a))
                {
                    a = new UnitStat { UnitId = kv.Key };
                    dst[kv.Key] = a;
                }
                UnitStat b = kv.Value;
                a.Units += b.Units;
                a.Kills += b.Kills;
                a.Losses += b.Losses;
                a.Damage += b.Damage;
                a.AliveSeconds += b.AliveSeconds;
            }
        }

        private static double SumDamage(Dictionary<string, UnitStat> map)
        {
            double d = 0.0;
            foreach (var kv in map) d += kv.Value.Damage;
            return d;
        }

        private static double DpsOf(Dictionary<string, UnitStat> map)
        {
            double dmg = SumDamage(map);
            double sec = 0.0;
            foreach (var kv in map) sec += kv.Value.AliveSeconds;
            return sec > 1e-6 ? dmg / sec : 0.0;
        }
    }
}
