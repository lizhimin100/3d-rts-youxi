using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>一张手牌（给 UI 画卡 + 可用性原因）。征召/建造/策略都用它。</summary>
    public sealed class HandCardEntry
    {
        /// <summary>手牌实例标识（普通牌就是 card_id；三合一产物带 @星级/+f/#序号）。</summary>
        public string Token = "";
        public string CardId = "";
        public string DisplayName = "";
        /// <summary>recruit / build / strategy / general。</summary>
        public string CardType = "";
        /// <summary>normal / exhaust / power_persist / temp_free_this_turn。</summary>
        public string Lifecycle = "";
        public string UnitId = "";
        public string UnitName = "";
        public string BuildingId = "";
        public string TargetTag = "";
        /// <summary>这张牌此刻生效的拖拽目标模式（已按 free_this_turn 走过 when_free 覆盖）。</summary>
        public string TargetMode = "";
        public int Star = 1;
        public int CostCp;
        /// <summary>这张牌现在打出去会产几名单兵（已含粮食层数与「加快训练」倍率）。</summary>
        public int Units;
        public int Cells;
        public bool InHand = true;
        public bool Available;
        public bool FreeThisTurn;
        public string Reason = "ok";
        /// <summary>空 = 普通落子；非空 = 叠打目标格（轨道 1）。</summary>
        public int StackTile;
    }

    /// <summary>规划/执行阶段的会话快照（UI 只读这个 + BattleView）。</summary>
    public sealed class CampaignInfo
    {
        /// <summary>planning / executing / result。</summary>
        public string Phase = "planning";
        /// <summary>"" = 还没开打；battle = 正在打本轮；done = 本轮已结算。</summary>
        public string RoundKind = "";
        public int RoundIndex;
        public int PlanningIndex;
        public int Cp;
        public int CpStart;
        public int CpCap;
        /// <summary>战场人口（pop_weight 合计）。**没有上限**，只做读数。</summary>
        public int ArmyPop;
        public int ArmyUnits;
        /// <summary>强制顺次填充格：tile / col / row（0 / -1 = 棋盘已满）。</summary>
        public int NextFillTile;
        public int NextFillCol;
        public int NextFillRow;
        /// <summary>本轮的免费高星建造牌张数（三合一产物）。</summary>
        public int MergeCards;
        public double TrainCountMult = 1.0;
        public int DrawPile;
        public int DiscardPile;
        public int HandCount;
        public int RoundsPlayed;
        public string Outcome = "";
        public double PlayerBaseHp;
        public double EnemyBaseHp;
        public string DefeatRecord = "";
        /// <summary>本轮敌方出兵构成（明牌；只有兵种/人数/定位，不给战力数字）。</summary>
        public readonly List<string> EnemyComp = new List<string>();
        public readonly List<string> Hand = new List<string>();
        public readonly List<HandCardEntry> HandCards = new List<HandCardEntry>();
        public readonly List<string> Log = new List<string>();
    }

    /// <summary>
    /// 一局战役的"规划 + 单场战斗"会话（UI 的唯一入口）。
    ///
    /// 2026-11-27 冻结后规则全部下沉：
    ///   · 规划/建造/升星/征召 → <see cref="BoardSession"/>（按列填满 / 叠打 / 三合一 / 出生烙印）；
    ///   · 三段状态机（布阵倒计时 → 死斗 → 结算）→ <see cref="BattleSim"/>；
    ///   · 幸存 pop_weight 结算 → <see cref="RoundResolver"/>。
    ///
    /// 这个类只做三件事：把 UI 的调用翻译成上面三层的调用、维护"每轮开场重建战斗内核"的会话状态、
    /// 组装只读快照。它**不写任何战斗/规划公式**。
    /// </summary>
    public sealed class CampaignSession
    {
        public readonly BattleArena Arena;
        public readonly BoardSession Board;
        /// <summary>当前这一场的战斗内核（每轮新建，避免 finished/time/stats 跨轮残留）。</summary>
        public BattleSim Battle { get; private set; }
        public readonly bool InstantTrain;
        public readonly BattleTuning Tuning;
        /// <summary>状态注册表（status_effects.json）：战斗内核每条快照都用它求值。</summary>
        public readonly StatusCatalog Statuses;

        private readonly UnitCatalog _units;
        private readonly CombatRules _rules;
        private readonly PlanningConfig _planning;
        private readonly int _seed;
        private readonly double _playerHpMax;
        private readonly double _enemyHpMax;

        public PlanningMatch Match => Board.Match;

        private readonly List<string> _log = new List<string>();
        private readonly List<RoundResult> _roundResults = new List<RoundResult>();
        private ArmyPlan _plan = new ArmyPlan();
        private double _playerHp;
        private double _enemyHp;
        private bool _executing;
        private bool _settled = true;
        private int _roundIndex = -1;
        private string _outcome = "";

        public CampaignSession(
            UnitCatalog units,
            CombatRules rules,
            PlanningConfig planning,
            BattleArena arena,
            int seed,
            bool instantTrain,
            double playerBaseHp = -1.0,
            double enemyBaseHp = -1.0,
            IDictionary<string, object> tuning = null,
            StatusCatalog statuses = null)
        {
            Arena = arena ?? throw new ArgumentNullException(nameof(arena));
            InstantTrain = instantTrain;
            Tuning = BattleTuning.FromDict(tuning);
            Statuses = statuses ?? StatusCatalog.Empty;

            var notes = new List<string>();
            Board = BoardSession.Create(planning, units, arena.ShellDict, arena.LayoutDict, seed, notes);
            _log.AddRange(notes);

            _units = units;
            _rules = rules;
            _planning = planning;
            _seed = seed;
            _playerHp = playerBaseHp >= 0.0 ? playerBaseHp : arena.PlayerBaseHp;
            _enemyHp = enemyBaseHp >= 0.0 ? enemyBaseHp : arena.EnemyBaseHp;
            _playerHpMax = Math.Max(_playerHp, arena.Level != null ? arena.Level.PlayerBaseHp : _playerHp);
            _enemyHpMax = Math.Max(_enemyHp, arena.Level != null ? arena.Level.EnemyBaseHp : _enemyHp);

            Battle = NewPlanningBattle();
            SyncArenaBuildings();
        }

        public bool Executing => _executing;
        public IReadOnlyList<string> Log => _log;
        /// <summary>"" = 规划中；battle = 本轮战斗中；done = 本轮已结算。</summary>
        public string RoundKind { get; private set; } = "";
        public int RoundIndex => _roundIndex;
        public string Outcome => _outcome;
        public IReadOnlyList<RoundResult> Rounds => _roundResults;
        public string DefeatRecord { get; private set; } = "";

        /// <summary>
        /// 规划期的战斗内核：**整场冻结**（PlanningMode=true），只用来在格子里陈列、
        /// 让玩家看到"这一格现在站了多少人"。它不会推进、不会互相推挤。
        /// </summary>
        private BattleSim NewPlanningBattle()
        {
            var battle = new BattleSim(_units, _rules, Arena, _planning, _seed ^ 0x5F3759DF, Tuning, Statuses);
            battle.PlanningMode = true;
            battle.SetBaseHp(_playerHp, _enemyHp, _playerHpMax, _enemyHpMax);
            return battle;
        }

        // =================================================================
        // 规划
        // =================================================================
        public void BeginPlanning()
        {
            _executing = false;
            _settled = true;
            RoundKind = "";
            Board.BeginPlanning();
            _plan = new ArmyPlan();
            Battle = NewPlanningBattle();
            Battle.SetArmyModifiers(_plan.Modifiers);
            _log.Add($"planning:{Match.PlanningIndex}:eco+{Board.LastEconomyCp}");
        }

        /// <summary>
        /// 打一张征召牌。即时模式下产出的每批立刻落到对应格子的安全阵列区（表现层预览）；
        /// 真正的军队在每轮开场由 ArmyPlan 统一落地。
        /// `tile = 0` = 老口径（所有带标签的格子各产一批）；`tile &gt; 0` = 只对拖到的这一格生效。
        /// </summary>
        public int PlayTrainCard(string token, int tile = 0)
        {
            if (_executing) return 0;
            var produced = new List<PlannedSquad>();
            int n = Board.PlayTrain(token, tile, produced);
            if (InstantTrain && n > 0)
            {
                Battle.PlanningMode = true;
                for (int i = 0; i < produced.Count; i++)
                {
                    PlannedSquad sq = produced[i];
                    int cell = sq.SourceTile;
                    if (cell <= 0) continue;
                    Battle.AddUnitsAtTile(0, sq.UnitId, sq.Star, cell, sq.SourceBuilding,
                        Math.Max(sq.Units, 1), sq.RangeAdd, sq.UnitsAdd);
                }
            }
            _log.Add($"train:{token}->{n}");
            return n;
        }

        /// <summary>
        /// 拖拽出牌的**唯一执行口**（界面松手只调这一个）。
        /// 先问 <see cref="BoardSession.CheckTarget"/>，不合法就直接返回原因，**一帧状态都不改**。
        /// </summary>
        public PlayResult PlayCardAt(string token, int tile)
        {
            if (_executing)
            {
                return new PlayResult { Token = token ?? "", Reason = TargetReasons.NotInHand, Tile = tile };
            }
            int armyBefore = Match.Army.Count;
            PlayResult result = Board.PlayAt(token, tile);
            if (!result.Ok) return result;

            // 即时模式：新产出的每一批立刻落到目标格的安全阵列区（表现层预览）。
            if (InstantTrain && Match.Army.Count > armyBefore)
            {
                Battle.PlanningMode = true;
                for (int i = armyBefore; i < Match.Army.Count; i++)
                {
                    PlannedSquad sq = Match.Army[i];
                    if (sq.SourceTile <= 0) continue;
                    Battle.AddUnitsAtTile(0, sq.UnitId, sq.Star, sq.SourceTile, sq.SourceBuilding,
                        Math.Max(sq.Units, 1), sq.RangeAdd, sq.UnitsAdd);
                }
            }
            SyncArenaBuildings();
            _log.Add($"play:{token}@{result.Tile}<{result.Mode}>kind={result.Kind} produced={result.Produced}");
            return result;
        }

        /// <summary>只读判定（拖动时每帧问，绝不改状态）：这一格能不能打这张牌。</summary>
        public TargetCheck TargetOf(string token, int tile)
        {
            if (_executing)
            {
                return new TargetCheck { Token = token ?? "", Tile = tile, Reason = TargetReasons.NotInHand };
            }
            return Board.CheckTarget(token, tile);
        }

        /// <summary>打一张建造牌。tile=0 = 按列顺序自动挑下一个填充位（或自动叠打）。</summary>
        public bool PlayBuildCardAt(string token, int tileIndex)
        {
            if (_executing) return false;
            int tile = Board.PlaceBuild(token, tileIndex);
            if (tile <= 0) return false;
            SyncArenaBuildings();
            _log.Add($"build:{token}@{tile}");
            return true;
        }

        public bool PlayBuildCard(string token) => PlayBuildCardAt(token, 0);

        /// <summary>拆除：空出的格子成为下一个顺次填充位。</summary>
        public bool DemolishBuilding(int tile)
        {
            if (_executing) return false;
            bool ok = Board.Demolish(tile);
            if (ok) SyncArenaBuildings();
            return ok;
        }

        /// <summary>收规划：把 Army 固化成 ArmyPlan（军队在每轮开场统一落地）。</summary>
        public void EndPlanning(bool spawnArmy = true)
        {
            _ = spawnArmy;
            Board.EndPlanning();
            _plan = Board.BuildArmyPlan();
            Battle.SetModifiers(Match.Mods, null);
            Battle.SetArmyModifiers(_plan.Modifiers);
            _log.Add($"planning:end army={_plan.UnitCount} towers={_plan.Towers.Count}");
        }

        // =================================================================
        // 执行：**每轮一场**（三段状态机）
        // =================================================================
        /// <summary>开打本轮（第 N 轮的第一场，也是唯一一场）。</summary>
        public void BeginRound()
        {
            if (_settled) _roundIndex += 1;
            StartRound(Math.Max(_roundIndex, 0), "battle");
        }

        /// <summary>结算本轮：扣基地血、清场、给出胜负；下一轮请先 <see cref="BeginPlanning"/>。</summary>
        public void SettleRound()
        {
            if (!_settled) SettleCurrent(true);
            Battle.PurgeSide(1);
            Battle.PurgeSide(0);
            _executing = false;
            RoundKind = "done";
            _log.Add("round:settled");
        }

        private void StartRound(int index, string kind)
        {
            _executing = true;
            _settled = false;
            _roundIndex = index;
            RoundKind = kind;

            // 每轮开场：新建一份战斗内核（不继承上一场的 finished/time/stats），
            // 棋盘建筑与基地血保留；部队由 ArmyPlan 重新落地。
            Battle = new BattleSim(_units, _rules, Arena, _planning, _seed ^ (0x5F3759DF + index * 7919), Tuning, Statuses);
            Battle.PlanningMode = false;
            _plan = Board.BuildArmyPlan();
            Battle.SetModifiers(Match.Mods, null);
            Battle.SetArmyModifiers(_plan.Modifiers);
            Battle.SetBaseHp(_playerHp, _enemyHp, _playerHpMax, _enemyHpMax);

            LevelDef level = Arena.Level ?? new LevelDef();
            BattleSession.SpawnArmy(Battle, _plan, level, Tuning, Arena);
            LevelRound round = level.Rounds.Count > 0
                ? level.Rounds[Math.Min(index, level.Rounds.Count - 1)]
                : new LevelRound { Label = $"第 {index + 1} 轮" };
            BattleSession.ScheduleEnemyWaves(Battle, round, level, Arena);

            // 第 0 帧：一次性全部落场 + 敌我确定性方阵 + 冻结 + 倒计时。
            Battle.BeginFormation(Tuning.FormationSeconds);

            _log.Add($"round:begin{index + 1}:{kind}:army={_plan.UnitCount}:towers={_plan.Towers.Count}" +
                     $":formation={Tuning.FormationSeconds:0.#}s");
        }

        private void SettleCurrent(bool timeUp)
        {
            if (_settled) return;
            LevelDef level = Arena.Level ?? new LevelDef();
            LevelRound round = level.Rounds.Count > 0
                ? level.Rounds[Math.Min(Math.Max(_roundIndex, 0), level.Rounds.Count - 1)]
                : new LevelRound { Label = $"第 {_roundIndex + 1} 轮" };
            bool up = timeUp && Battle.Time >= level.RoundSeconds - 0.06;
            RoundResult rr = RoundResolver.Settle(Math.Max(_roundIndex, 0), round.Label, Battle, Tuning,
                _playerHp, _enemyHp, up);
            _roundResults.Add(rr);
            _playerHp = rr.PlayerBaseHpAfter;
            _enemyHp = rr.EnemyBaseHpAfter;
            Battle.SetBaseHp(_playerHp, _enemyHp, _playerHpMax, _enemyHpMax);
            Battle.Finish(up ? "time" : "wipe");
            _settled = true;
            _log.Add($"round:settle{rr.Index + 1}:{rr.PlayerBaseDamageApplied:0.#}/{rr.EnemyBaseDamageApplied:0.#}");

            if (_playerHp <= 0.0 && _enemyHp <= 0.0) _outcome = "draw";
            else if (_enemyHp <= 0.0) _outcome = "win";
            else if (_playerHp <= 0.0) _outcome = "lose";
            if (_outcome == "lose")
                DefeatRecord = BuildDefeatRecord(rr);
        }

        private static string BuildDefeatRecord(RoundResult rr)
        {
            var killers = new List<string>();
            if (rr.Stats != null)
            {
                var rows = new List<KeyValuePair<string, int>>();
                foreach (var kv in rr.Stats.EnemyByUnit)
                    if (kv.Value.Kills > 0) rows.Add(new KeyValuePair<string, int>(kv.Key, kv.Value.Kills));
                rows.Sort((a, b) => b.Value.CompareTo(a.Value));
                for (int i = 0; i < rows.Count && i < 3; i++) killers.Add($"{rows[i].Key}（{rows[i].Value} 杀）");
            }
            string fatal = rr.EnemyFatalUnits.Count > 0 ? string.Join("、", rr.EnemyFatalUnits) : "（无幸存单位）";
            return $"败于第 {rr.Index + 1} 轮；敌方主力击杀：{(killers.Count > 0 ? string.Join("、", killers) : "（无）")}；" +
                   $"致命扣血：{fatal}，扣 {rr.EnemyBaseDamageApplied:0.#} 点。";
        }

        /// <summary>把棋盘建筑同步到 BattleArena（3D 表现层按 arena.player_buildings 渲染）。</summary>
        private void SyncArenaBuildings()
        {
            Arena.PlayerBuildings.Clear();
            foreach (BoardBuilding b in Board.Buildings)
            {
                Arena.PlayerBuildings.Add(new ArenaBuilding
                {
                    Tile = b.Tile,
                    Side = RegionKinds.Player,
                    DefId = b.DefId,
                    Star = b.Star,
                });
            }
            Arena.PlayerBuildings.Sort((a, b) => a.Tile.CompareTo(b.Tile));
        }

        // =================================================================
        // 快照
        // =================================================================
        public CampaignInfo State()
        {
            var state = new CampaignInfo
            {
                Phase = _executing ? "executing" : "planning",
                RoundKind = RoundKind,
                PlanningIndex = Match.PlanningIndex,
                Cp = Match.Cp,
                CpStart = Match.CpAtStart,
                CpCap = Board.Cfg.CpCap,
                ArmyPop = Match.ArmyPop,
                ArmyUnits = _plan != null && _plan.UnitCount > 0 ? _plan.UnitCount : ArmyCount(),
                NextFillTile = Board.NextFillTile(),
                NextFillCol = Board.NextFillCol,
                NextFillRow = Board.NextFillRow,
                MergeCards = Board.MergeCardsGranted,
                RoundIndex = Math.Max(_roundIndex, 0),
                TrainCountMult = Match.Mods.TrainCountMult,
                DrawPile = Match.DrawPile.Count,
                DiscardPile = Match.Discard.Count,
                HandCount = Match.Hand.Count,
                RoundsPlayed = _roundResults.Count,
                Outcome = _outcome,
                PlayerBaseHp = _playerHp,
                EnemyBaseHp = _enemyHp,
                DefeatRecord = DefeatRecord,
            };

            var buffs = Board.CellBuffs();
            for (int i = 0; i < Match.Hand.Count; i++)
            {
                CardInstance inst = Match.Hand[i];
                if (!Board.Cfg.Cards.TryGetValue(inst.DefId, out CardDef card)) continue;
                state.Hand.Add(inst.Token);
                int cells = 0;
                if (card.Kind == CardKind.Recruit)
                {
                    foreach (BoardBuilding b in Board.Buildings)
                    {
                        if (!Board.Cfg.Buildings.TryGetValue(b.DefId, out BuildingDef bd)) continue;
                        if (bd.HasGrant(card.TargetTag) && bd.Trains.Contains(card.Unit)) cells += 1;
                    }
                }
                int units = card.Kind == CardKind.Recruit ? Match.Mods.UnitsOf(card) : 0;
                if (cells > 0)
                {
                    int extra = 0;
                    foreach (BoardBuilding b in Board.Buildings)
                    {
                        if (!Board.Cfg.Buildings.TryGetValue(b.DefId, out BuildingDef bd)) continue;
                        if (!bd.HasGrant(card.TargetTag) || !bd.Trains.Contains(card.Unit)) continue;
                        if (buffs.TryGetValue(b.Tile, out CellBuff cb)) extra += cb.UnitsAdd;
                    }
                    units += extra;
                }

                var entry = new HandCardEntry
                {
                    Token = inst.Token,
                    CardId = card.Id,
                    DisplayName = card.DisplayName,
                    CardType = card.CardType,
                    Lifecycle = card.Lifecycle,
                    UnitId = card.Unit,
                    UnitName = Board.Units.Get(card.Unit) != null ? Board.Units.Get(card.Unit).DisplayName : card.Unit,
                    BuildingId = card.Building,
                    TargetTag = card.TargetTag,
                    TargetMode = Board.Cfg.TargetModeOf(card, inst.FreeThisTurn),
                    Star = inst.Star,
                    CostCp = Match.CostOf(inst),
                    Units = units,
                    Cells = cells,
                    FreeThisTurn = inst.FreeThisTurn,
                    Available = true,
                    Reason = "ok",
                    StackTile = FindStackTile(inst),
                };

                if (Match.Cp < entry.CostCp) { entry.Available = false; entry.Reason = "no_cp"; }
                else if (card.Kind == CardKind.Recruit && cells <= 0)
                {
                    entry.Available = false;
                    entry.Reason = "no_cell";
                }
                state.HandCards.Add(entry);
            }

            CollectEnemyComp(state);
            state.Log.AddRange(_log);
            return state;
        }

        private int FindStackTile(CardInstance inst)
        {
            string building = Board.BuildingIdOf(inst);
            if (string.IsNullOrEmpty(building)) return 0;
            foreach (BoardBuilding b in Board.Buildings)
            {
                if (MergePipeline.CanStack(Board.Cfg, b, building, inst.Star)) return b.Tile;
            }
            return 0;
        }

        /// <summary>敌方本轮出兵构成（明牌）：兵种 + 人数 + 定位，**不给战力数字**。</summary>
        private void CollectEnemyComp(CampaignInfo state)
        {
            LevelDef level = Arena.Level;
            if (level == null || level.Rounds.Count == 0) return;
            LevelRound round = level.Rounds[Math.Min(Math.Max(_roundIndex, 0), level.Rounds.Count - 1)];
            var order = new List<string>();
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (Wave w in round.Waves)
            {
                foreach (WaveSquad sq in w.Squads)
                {
                    if (!counts.ContainsKey(sq.Unit)) order.Add(sq.Unit);
                    counts.TryGetValue(sq.Unit, out int n);
                    counts[sq.Unit] = n + Math.Max(sq.Count, 1);
                }
            }
            foreach (string id in order)
            {
                UnitDef def = Board.Units.Get(id);
                string name = def != null ? def.DisplayName : id;
                string role = def != null && def.Projectile ? "远程" : "近战";
                string armor = def != null ? CombatTypes.ArmorName(def.ArmorType) : "";
                state.EnemyComp.Add($"{name}×{counts[id]}（{role}·{armor}）");
            }
        }

        private int ArmyCount()
        {
            int n = 0;
            for (int i = 0; i < Match.Army.Count; i++) n += Math.Max(Match.Army[i].Units, 1);
            return n;
        }

        public List<int> FreePlayerTiles() => Board.PlaceableTiles();

        /// <summary>当前手牌里有没有本轮免费的高星牌（HUD 高亮用）。</summary>
        public bool HasFreeCard()
        {
            for (int i = 0; i < Match.Hand.Count; i++)
            {
                if (Match.Hand[i].FreeThisTurn) return true;
            }
            return false;
        }
    }
}
