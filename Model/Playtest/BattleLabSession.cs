using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>隔离对战实验室会话（MODULE_01/02）：唯一入口 = 正式 CampaignSession。</summary>
    public sealed class BattleLabSession
    {
        public const int MaxCommandsPerRound = 64;

        public readonly BattleLabWorld World;
        public readonly BattleLabConfig Config;
        public readonly BattleLabEncounterInfo Encounter;
        public readonly string Mode;
        public readonly string AssemblySource;
        public readonly bool AssemblyFallback;
        public readonly int Seed;
        public readonly int PlayerBaseHpMax;

        public readonly List<Dictionary<string, object>> Trace = new List<Dictionary<string, object>>();
        public readonly List<Dictionary<string, object>> Events = new List<Dictionary<string, object>>();
        public readonly Dictionary<string, bool> MechanicsObserved =
            new Dictionary<string, bool>(StringComparer.Ordinal);

        private CampaignSession _core;
        private bool _rewardAcked;
        private int _seq;
        private int _eventSeq;
        private int _logSeen;
        private int _deckEventSeen;
        private int _commandsThisRound;
        private int _actionTotal;
        private PublicState _cached;
        private PublicRoundSummary _lastRound;

        private BattleLabSession(BattleLabWorld world, BattleLabConfig config, BattleLabEncounterInfo encounter,
            string mode, string assemblySource, bool fallback, CampaignSession core, int playerBaseHpMax)
        {
            World = world;
            Config = config;
            Encounter = encounter;
            Mode = mode;
            AssemblySource = assemblySource;
            AssemblyFallback = fallback;
            Seed = config.Seed;
            PlayerBaseHpMax = playerBaseHpMax;
            _core = core;
            MechanicsObserved["farm_support"] = false;
            MechanicsObserved["blacksmith_support"] = false;
            MechanicsObserved["lumbermill_support"] = false;
            MechanicsObserved["fortification"] = false;
            MechanicsObserved["merge"] = false;
            MechanicsObserved["alert"] = false;
            MechanicsObserved["drummer_order"] = false;
            MechanicsObserved["slime_split"] = false;
            MechanicsObserved["reckless_cp_penalty"] = false;
            MechanicsObserved["summon"] = false;
            MechanicsObserved["bloodlust"] = false;
        }

        public CampaignSession Core => _core;
        public bool IsTerminal
        {
            get
            {
                string o = _core != null ? _core.Outcome : "";
                if (string.IsNullOrEmpty(o)) return false;
                if (o == "win") return _rewardAcked;
                return true;
            }
        }

        public bool RewardPending => _core != null && _core.Outcome == "win" && !_rewardAcked;
        public int CommandsThisRound => _commandsThisRound;
        public int ActionTotal => _actionTotal;

        // =================================================================
        // 创建 + 配置校验
        // =================================================================
        public static bool TryCreate(BattleLabWorld world, BattleLabConfig config,
            out BattleLabSession created, out List<string> errors)
        {
            created = null;
            errors = new List<string>();
            if (world == null)
            {
                errors.Add("实验室数据为空");
                return false;
            }
            if (world.LoadErrors.Count > 0)
            {
                errors.AddRange(world.LoadErrors);
                return false;
            }
            if (config == null)
            {
                errors.Add("实验室配置为空");
                return false;
            }
            string mode = string.IsNullOrEmpty(config.Mode) ? BattleLabModes.Watch1X : config.Mode;
            if (!BattleLabModes.IsValid(mode))
            {
                errors.Add("未知发射模式：" + mode);
                return false;
            }
            if (config.StartRound < 1 || config.StartRound > CampaignRun.MaxRounds)
            {
                errors.Add($"起始轮 {config.StartRound} 越界（1..{CampaignRun.MaxRounds}）");
                return false;
            }
            if (!world.TryResolveLevel(config.Encounter, out BattleLabEncounterInfo enc, out string lvErr))
            {
                errors.Add(lvErr);
                return false;
            }

            // 建筑配置校验：只能从正式可建造建筑定义里选，九格内不重复。
            var seenTiles = new HashSet<int>();
            var buildable = new HashSet<string>(StringComparer.Ordinal);
            foreach (BattleLabBuildingOption o in world.BuildableBuildings) buildable.Add(o.Id);
            foreach (LabBuildingConfig b in config.Buildings)
            {
                if (b == null) { errors.Add("建筑配置行空"); continue; }
                if (!Grid9Topology.IsLegalTile(b.Tile)) { errors.Add("非法格子 tile=" + b.Tile); continue; }
                if (!seenTiles.Add(b.Tile)) { errors.Add("同一格重复配置建筑：" + Grid9Topology.IdOf(b.Tile)); }
                if (!buildable.Contains(b.BuildingId ?? "")) { errors.Add("建筑不在正式可建造定义内：" + b.BuildingId); }
                if (b.Star < 1 || b.Star > world.PlanningBase.MaxStar)
                    errors.Add($"建筑星级 {b.Star} 越界（1..{world.PlanningBase.MaxStar}）");
            }

            // 军队配置校验：只用正式玩家单位 id / 合法人口权重。
            double totalPop = 0.0;
            var unitIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (BattleLabUnitOption o in world.PlayerUnits) unitIds.Add(o.Id);
            foreach (LabArmyConfig a in config.Army)
            {
                if (a == null) { errors.Add("军队配置行空"); continue; }
                if (!unitIds.Contains(a.UnitId ?? "")) { errors.Add("不是正式玩家可配置兵种：" + a.UnitId); continue; }
                if (a.Star < 1 || a.Star > 3) errors.Add($"兵种星级越界：{a.UnitId}★{a.Star}");
                if (a.Count < 1 || a.Count > 60) errors.Add($"兵种数量越界（1..60）：{a.UnitId}×{a.Count}");
                UnitDef def = world.Units.Get(a.UnitId);
                if (def != null) totalPop += def.PopWeightOf(a.Star) * Math.Max(a.Count, 0);
            }
            if (totalPop > 240.0) errors.Add($"测试军队总人口 {totalPop:0.#} 超过实验室诊断上限 240");

            // 状态配置校验：必须是正式注册状态。
            foreach (LabStatusConfig st in config.Statuses)
            {
                if (st == null) { errors.Add("状态配置行空"); continue; }
                if (!world.Statuses.IsValidId(st.StatusId ?? ""))
                    errors.Add("未知正式状态：" + st.StatusId);
                if (st.Stacks < 1 || st.Stacks > 99)
                    errors.Add($"状态层数越界（1..99）：{st.StatusId}×{st.Stacks}");
            }
            if (errors.Count > 0) return false;

            if (!world.TryBuildArena(enc, out BattleArena arena, out string asmSource, out bool fallback, out List<string> arenaErrors))
            {
                errors.AddRange(arenaErrors);
                return false;
            }

            // 隔离：只在内存副本上写 board.start，绝不改正式 planning 字典/文件。
            IDictionary<string, object> planningCopy = world.ClonePlanningWithStart(config.Buildings);
            var pnotes = new List<string>();
            PlanningConfig planning = PlanningConfig.FromDict(planningCopy, world.Units, pnotes);
            var pErr = new List<string>(pnotes);
            pErr.AddRange(planning.Validate(world.Units));
            if (pErr.Count > 0)
            {
                errors.AddRange(pErr);
                return false;
            }

            CampaignSession core = new CampaignSession(
                world.Units, world.Rules, planning, arena, config.Seed, false,
                -1.0, -1.0, world.TuningDict, world.Statuses, null, world.Enemies, null, -1.0);

            // 诊断用起始轮：让首轮 RollIntents 后 EnemyRun.RoundIndex = StartRound-1。
            if (core.HasEnemies && config.StartRound > 1)
                core.Enemies.RoundIndex = config.StartRound - 2;

            int hpMax = arena.Level != null ? (int)Math.Round(arena.Level.PlayerBaseHp) : (int)Math.Round(arena.PlayerBaseHp);
            var made = new BattleLabSession(world, config.Clone(), enc, mode, asmSource, fallback, core, hpMax);
            made.ApplyRoundStartSetup();
            made.RecordEvent("session_start", new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "encounter", enc.Code }, { "level_id", enc.LevelId },
                { "assembly_source", asmSource }, { "assembly_fallback", fallback },
                { "mode", mode }, { "seed", config.Seed }, { "start_round", config.StartRound },
                { "diagnostic_config_bypass", true },
                { "config_passed_cp", 0 },
                { "configured_buildings", config.Buildings.Count },
                { "configured_army_units", config.Army.Count },
                { "configured_statuses", config.Statuses.Count },
            });
            made._logSeen = core.Log.Count;
            made._deckEventSeen = 0;
            made.RecordEvent("round_started", new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "round", 1 }, { "cp", core.Match.Cp }, { "hand", core.Match.Hand.Count },
                { "enemy_round", core.Enemies != null ? core.Enemies.RoundIndex : -1 },
            });
            // 起始日志里的敌方惩罚 / 塞牌等被动也进结果事件。
            made.ParseNewLog(true);
            made._logSeen = core.Log.Count;
            made.ProcessDeckEvents();
            made._cached = null;
            created = made;
            errors.Clear();
            return true;
        }

        /// <summary>第 1 轮规划开始后：注入测试军队 / 测试状态（配置绕过，不扣 CP；之后规则全按正式）。</summary>
        private void ApplyRoundStartSetup()
        {
            _core.BeginPlanning();
            foreach (LabArmyConfig a in Config.Army)
            {
                UnitDef def = World.Units.Get(a.UnitId);
                if (def == null) continue;
                _core.Match.Army.Add(new PlannedSquad
                {
                    UnitId = a.UnitId,
                    Star = Math.Clamp(a.Star, 1, 3),
                    Units = Math.Max(a.Count, 1),
                    SourceBuilding = "",
                    SourceBuildingId = 0,
                    SourceTile = 0,
                    Origin = ProductionOrigins.Base,
                    OriginBuilding = "",
                    OriginBuildingId = 0,
                    OriginTile = 0,
                });
            }
            foreach (LabStatusConfig st in Config.Statuses)
                _core.Player.Statuses.Apply(st.StatusId, st.Stacks);
            _commandsThisRound = 0;
        }

        // =================================================================
        // 公开状态快照
        // =================================================================
        public PublicState State()
        {
            if (_cached != null) return _cached;
            CampaignInfo info = _core.State();
            var s = new PublicState
            {
                Mode = Mode,
                Profile = Config.Profile ?? "",
                EncounterCode = Encounter.Code,
                LevelId = Encounter.LevelId,
                DisplayName = Encounter.DisplayName,
                Seed = Seed,
                StartRound = Config.StartRound,
                PlanningIndex = info.PlanningIndex,
                RoundNumber = Math.Max(info.PlanningIndex, 1),
                EnemyRoundIndex = _core.HasEnemies && _core.Enemies != null ? _core.Enemies.RoundIndex : -1,
                Cp = info.Cp,
                CpStart = info.CpStart,
                CpCap = info.CpCap,
                CpCapBonus = info.CpCapBonus,
                ArmyPop = info.ArmyPop,
                ArmyUnits = info.ArmyUnits,
                LiveArmyPop = info.LiveArmyPop,
                PlannedTowers = info.PlannedTowers,
                HandCount = info.HandCount,
                DrawPile = info.DrawPile,
                DiscardPile = info.DiscardPile,
                HandMax = info.HandMax,
                OpeningDraw = info.OpeningDraw,
                RoundDraw = info.RoundDraw,
                PlayerBaseHp = info.PlayerBaseHp,
                PlayerBaseHpMax = PlayerBaseHpMax,
                EnemyTotalHp = _core.HasEnemies && _core.Enemies != null ? _core.Enemies.TotalHp : (int)Math.Round(info.EnemyBaseHp),
                EnemyTotalMaxHp = _core.HasEnemies && _core.Enemies != null ? _core.Enemies.TotalMaxHp : (int)Math.Round(info.EnemyBaseHp),
                Outcome = info.Outcome ?? "",
                DefeatRecord = info.DefeatRecord ?? "",
                RewardPending = RewardPending,
                Finished = IsTerminal,
                LastRound = _lastRound,
            };
            if (IsTerminal) s.Phase = "finished";
            else if (RewardPending) s.Phase = "reward";
            else s.Phase = _core.PhaseName;

            foreach (ActiveStatus st in info.PlayerStatuses)
                s.PlayerStatuses.Add(new PublicStatus { StatusId = st.StatusId, Stacks = st.Stacks });

            foreach (HandCardEntry c in info.HandCards)
            {
                var pc = new PublicHandCard
                {
                    Token = c.Token,
                    CardId = c.CardId,
                    DisplayName = c.DisplayName,
                    NameKey = c.NameKey,
                    DescKey = c.DescKey,
                    ResolvedText = World.ResolveCardDesc(c.CardId, c.Upgraded, out string resName, out string rNameKey, out string rDescKey),
                    CardType = c.CardType,
                    Lifecycle = c.Lifecycle,
                    Rarity = c.Rarity,
                    CostCp = c.CostCp,
                    Star = c.Star,
                    FreeThisTurn = c.FreeThisTurn,
                    Available = c.Available,
                    Reason = c.Reason,
                    Code = c.Code,
                    Units = c.Units,
                    Towers = c.Towers,
                    BuildingId = c.BuildingId,
                    TargetMode = c.TargetMode,
                    RequiredTileStrategy = c.RequiredTileStrategy,
                    StackTile = c.StackTile,
                    ActionTag = c.ActionTag,
                    EnchantmentId = c.EnchantmentId,
                };
                if (pc.DisplayName.Length == 0 && resName.Length > 0) pc.DisplayName = resName;
                if (pc.NameKey.Length == 0) pc.NameKey = rNameKey;
                if (pc.DescKey.Length == 0) pc.DescKey = rDescKey;
                pc.Keywords.AddRange(c.Keywords);
                s.HandCards.Add(pc);
            }

            s.FormalRecruitsThisRound = _core.Board.FormalRecruitsThisRound;
            s.FormalFortifiesThisRound = _core.Board.FormalFortifiesThisRound;
            foreach (Grid9Cell cell in Grid9Topology.Cells)
            {
                TileInfo ti = _core.TileDetails(cell.Tile);
                foreach (TileStrategyView v in ti.StrategyViews)
                {
                    s.TileStrategies.Add(new PublicTileStrategy
                    {
                        Tile = cell.Tile,
                        StrategyId = v.StrategyId ?? "",
                        Label = v.Label ?? "",
                        Kind = v.Kind ?? "",
                        SourceKind = v.SourceKind ?? "building",
                        SourceTile = v.SourceTile,
                        InstanceId = v.InstanceId,
                        Star = v.Star,
                        Count = v.Count,
                        IsActive = v.IsActive,
                        Ready = v.Ready,
                        FirstPerRound = v.FirstPerRound,
                        TurnsRemaining = v.TurnsRemaining.HasValue ? v.TurnsRemaining.Value : -1,
                        UsesRemaining = v.UsesRemaining.HasValue ? v.UsesRemaining.Value : -1,
                    });
                }
                var pb = new PublicBuilding
                {
                    Tile = cell.Tile,
                    CellId = cell.Id,
                    Col = cell.Col,
                    Row = cell.Row,
                    Active = ti.Active,
                    Empty = ti.Empty,
                    Placeable = ti.Placeable,
                    BuildingInstance = ti.BuildingInstance,
                    BuildingId = ti.BuildingId ?? "",
                    DisplayName = ti.BuildingName ?? "",
                    Star = ti.Star,
                    Stack = ti.Stack,
                    ActionsLeft = ti.ActionsLeft,
                    ActionsMax = ti.ActionsMax,
                    SupportCapable = ti.SupportCapable,
                    GarrisonUnits = ti.GarrisonUnits,
                };
                foreach (TileSupportLinkInfo link in ti.SupportLinks)
                {
                    if (link.Effects == null || link.Effects.Count == 0)
                    {
                        pb.SupportLinks.Add(new PublicSupportEffect
                        {
                            Direction = link.Direction,
                            OtherTile = link.OtherTile,
                            OtherCellId = link.OtherCellId ?? "",
                            OtherDef = link.OtherDef ?? "",
                            OtherStar = link.OtherStar,
                            StrategyId = link.StrategyId ?? "",
                            Capability = link.Capability ?? "",
                        });
                        continue;
                    }
                    foreach (TileSupportEffectInfo e in link.Effects)
                    {
                        pb.SupportLinks.Add(new PublicSupportEffect
                        {
                            Direction = link.Direction,
                            OtherTile = link.OtherTile,
                            OtherCellId = link.OtherCellId ?? "",
                            OtherDef = link.OtherDef ?? "",
                            OtherStar = link.OtherStar,
                            StrategyId = link.StrategyId ?? "",
                            Capability = link.Capability ?? "",
                            Op = e.Op ?? "",
                            UnitId = e.UnitId ?? "",
                            Count = e.Count,
                            StatusId = e.StatusId ?? "",
                            Stacks = e.Stacks,
                            Layer = e.Layer ?? "",
                        });
                    }
                }
                s.Buildings.Add(pb);
            }

            if (_core.HasEnemies && _core.Enemies != null)
            {
                for (int i = 0; i < _core.Enemies.Bodies.Count; i++)
                {
                    EnemyBodyState b = _core.Enemies.Bodies[i];
                    var pe = new PublicEnemy
                    {
                        Index = i,
                        Id = b.Id,
                        NameKey = b.I18nName ?? "",
                        DisplayName = World.ResolveEnemyName(b.Id, b.I18nName),
                        Hp = b.Hp,
                        MaxHp = b.MaxHp,
                        Block = b.Block,
                        Threat = b.Threat,
                        Alive = b.Alive,
                    };
                    EnemyIntentPlan ip = b.Intent;
                    if (ip != null)
                    {
                        var pi = new PublicEnemyIntent
                        {
                            IntentId = ip.IntentId ?? "",
                            IntentNameKey = ip.IntentNameKey ?? "",
                            ResolvedTitle = ResolveIntentTitle(ip),
                            Type = ip.Type ?? "",
                            AttackCount = ip.AttackCount,
                            TowerCount = ip.TowerCount,
                            Value = ip.Value ?? "",
                            Summary = ip.Summary ?? "",
                            BuffStatus = ip.BuffStatus ?? "",
                            BuffStacks = ip.BuffStacks,
                            BuffScope = ip.BuffScope ?? "",
                            DebuffStatus = ip.DebuffStatus ?? "",
                            DebuffStacks = ip.DebuffStacks,
                        };
                        pi.Categories.AddRange(ip.Categories);
                        foreach (EnemyIntentSpawn sp in ip.SpawnUnits)
                            pi.SpawnUnits.Add(new PublicEnemySpawn { UnitId = sp.UnitId, Count = sp.Count, Star = sp.Star });
                        foreach (EnemyIntentSpawn sp in ip.SpawnTowers)
                            pi.SpawnTowers.Add(new PublicEnemySpawn { UnitId = sp.UnitId, Count = sp.Count, Star = sp.Star });
                        foreach (EnemyIntentStatus st in ip.ApplyStatuses)
                            pi.ApplyStatuses.Add(new PublicEnemyStatusApply
                            {
                                StatusId = st.StatusId ?? "", Stacks = st.Stacks,
                                Target = st.Target ?? "", Scope = st.Scope ?? "this_round",
                            });
                        foreach (EnemyIntentCardInject inj in ip.InjectCards)
                            pi.InjectCards.Add(new PublicEnemyCardInject { CardId = inj.CardId ?? "", Count = inj.Count });
                        pe.Intent = pi;
                    }
                    if (b.Statuses != null)
                    {
                        foreach (ActiveStatus st in b.Statuses.SnapshotActive())
                            pe.Statuses.Add(new PublicEnemyStatus { StatusId = st.StatusId, Stacks = st.Stacks });
                    }
                    s.Enemies.Add(pe);
                }
            }

            if (info.Allocation != null)
            {
                PublicAllocation pa = s.Allocation;
                pa.Pending = info.Allocation.Pending;
                pa.Pool = info.Allocation.Pool;
                pa.Allocated = info.Allocation.Allocated;
                pa.Remaining = info.Allocation.Remaining;
                pa.CanConfirm = info.Allocation.CanConfirm;
                pa.Reason = info.Allocation.Reason ?? "ok";
                foreach (AllocationRowInfo r in info.Allocation.Rows)
                {
                    string nm = World.ResolveEnemyName(r.Id, r.NameKey);
                    pa.Rows.Add(new PublicAllocationRow
                    {
                        Index = r.Index,
                        Id = r.Id,
                        DisplayName = nm,
                        Amount = r.Amount,
                        Cap = r.Cap,
                        Hp = r.Hp,
                        MaxHp = r.MaxHp,
                        Block = r.Block,
                        Alive = r.Alive,
                        EffectiveAmount = r.EffectiveAmount,
                        PreviewHp = r.PreviewHp,
                        AlertActive = r.AlertActive,
                    });
                }
            }
            _cached = s;
            return s;
        }

        private string ResolveIntentTitle(EnemyIntentPlan ip)
        {
            string key = ip.IntentNameKey;
            if (string.IsNullOrEmpty(key)) return ip.IntentId ?? "";
            var ctx = new Dictionary<string, string>(StringComparer.Ordinal);
            if (ip.Params != null)
            {
                foreach (var kv in ip.Params)
                {
                    if (kv.Value != null) ctx[kv.Key] = kv.Value.ToString();
                }
            }
            string t = World.ResolveKey(key, ctx);
            return string.IsNullOrEmpty(t) ? key : t;
        }

        // =================================================================
        // 合法命令适配器
        // =================================================================
        public List<LabCommand> LegalCommands(PublicState s = null)
        {
            s = s ?? State();
            var list = new List<LabCommand>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            void Add(LabCommand c)
            {
                if (c == null) return;
                string key = c.Key();
                if (!seen.Add(key)) return;
                list.Add(c);
            }

            if (s.Phase == "finished") return list;
            if (s.Phase == "reward")
            {
                Add(new LabCommand
                {
                    Kind = LabCommandKinds.ContinueAfterReward,
                    Label = "确认战果并结束本局",
                });
                return list;
            }
            if (s.Phase == "allocation")
            {
                foreach (PublicAllocationRow r in s.Allocation.Rows)
                {
                    if (!r.Alive) continue;
                    Add(new LabCommand
                    {
                        Kind = LabCommandKinds.AllocateOrbs,
                        EnemyIndex = r.Index,
                        Amount = s.Allocation.Remaining,
                        Label = "把剩余 " + s.Allocation.Remaining + " 点全部砸向「" + r.DisplayName + "」",
                    });
                }
                if (s.Allocation.CanConfirm)
                {
                    Add(new LabCommand
                    {
                        Kind = LabCommandKinds.ConfirmAllocation,
                        Label = "确认分伤",
                    });
                }
                return list;
            }
            if (s.Phase != "planning") return list;
            if (!_core.Board.PlanningActive || _core.Executing || _core.AllocationPending || !string.IsNullOrEmpty(_core.Outcome))
                return list;

            // 2) 手牌：play_card / select_target（唯一判定 BoardSession.CheckTarget 同口径）
            foreach (PublicHandCard card in s.HandCards)
            {
                if (!card.Available) continue;
                if (!_core.Board.Cfg.Cards.TryGetValue(card.CardId, out CardDef def)) continue;
                if (def.Kind == CardKind.General)
                {
                    TargetCheck chk0 = _core.TargetOf(card.Token, 0);
                    if (chk0.Ok)
                    {
                        Add(new LabCommand
                        {
                            Kind = LabCommandKinds.PlayCard,
                            CardToken = card.Token,
                            CardId = card.CardId,
                            CardType = card.CardType,
                            ActionTag = card.ActionTag,
                            Role = card.RequiredTileStrategy,
                            Units = card.Units,
                            Towers = card.Towers,
                            Tile = 0,
                            CostCp = card.CostCp,
                            Label = "打出「" + card.DisplayName + "」（" + card.CostCp + " CP）",
                            PreviewText = chk0.Line(),
                        });
                    }
                    continue;
                }
                bool any = false;
                foreach (TacticalTile t in _core.Board.Arena.Tiles)
                {
                    if (t == null) continue;
                    TargetCheck chk = _core.TargetOf(card.Token, t.Index);
                    if (!chk.Ok) continue;
                    any = true;
                    int previewUnits = card.Units;
                    int previewTowers = card.Towers;
                    if (def.Kind == CardKind.Strategy)
                    {
                        // BATON_09A：命令附带的预期产出直接取 Model 真实产线预览（含伐木场按星级给塔数/执行建筑星级），界面与档案不重算。
                        ProductionPreview pp = _core.Board.PreviewProduction(card.Token, t.Index);
                        if (pp != null && pp.Valid && pp.Rows.Count > 0)
                        {
                            previewUnits = 0;
                            previewTowers = 0;
                            foreach (ProductionRow pr in pp.Rows)
                            {
                                if (pr == null || pr.Squad == null) continue;
                                if (pr.Squad.IsTower) previewTowers += pr.Squad.Units;
                                else previewUnits += pr.Squad.Units;
                            }
                        }
                    }
                    string cell = Grid9Topology.IdOf(t.Index);
                    string cardBKind = "";
                    if (def.Kind == CardKind.Build && World.PlanningBase.Buildings.TryGetValue(def.Building ?? "", out BuildingDef cbdef))
                        cardBKind = cbdef.Kind;
                    Add(new LabCommand
                    {
                        Kind = LabCommandKinds.SelectTarget,
                        CardToken = card.Token,
                        CardId = card.CardId,
                        CardType = card.CardType,
                        ActionTag = card.ActionTag,
                        Role = card.RequiredTileStrategy,
                        BuildingKind = cardBKind,
                        Units = previewUnits,
                        Towers = previewTowers,
                        Tile = t.Index,
                        CellId = cell,
                        CostCp = card.CostCp,
                        Star = chk.UpgradeToStar,
                        BuildingId = def.Kind == CardKind.Build ? def.Building : "",
                        BuildOutcome = chk.BuildOutcome ?? "",
                        Label = "打出「" + card.DisplayName + "」→ " + cell + "（" + card.CostCp + " CP）",
                        PreviewText = chk.Line(),
                    });
                }
                if (!any)
                {
                    TargetCheck chk0 = _core.TargetOf(card.Token, 0);
                    if (chk0.Ok)
                    {
                        Add(new LabCommand
                        {
                            Kind = LabCommandKinds.PlayCard,
                            CardToken = card.Token,
                            CardId = card.CardId,
                            CardType = card.CardType,
                            ActionTag = card.ActionTag,
                            Role = card.RequiredTileStrategy,
                            Units = card.Units,
                            Towers = card.Towers,
                            Tile = 0,
                            CostCp = card.CostCp,
                            Label = "打出「" + card.DisplayName + "」（" + card.CostCp + " CP）",
                            PreviewText = chk0.Line(),
                        });
                    }
                }
            }

            // 3) 建筑操作：move / swap / merge（唯一判定 CampaignSession.PreviewBuildingOp）
            var tilesOrdered = new List<int>();
            foreach (Grid9Cell cell in Grid9Topology.Cells) tilesOrdered.Add(cell.Tile);
            foreach (int from in tilesOrdered)
            {
                BoardBuilding fb = _core.Board.BuildingAt(from);
                if (fb == null) continue;
                string fromName = "";
                World.TryGetBuildingName(fb.DefId, out fromName);
                foreach (int to in tilesOrdered)
                {
                    if (to == from) continue;
                    BuildingOpPreview pv = _core.PreviewBuildingOp(from, to);
                    if (!pv.Valid) continue;
                    if (pv.Op != BuildingOpKinds.Move && pv.Op != BuildingOpKinds.Swap && pv.Op != BuildingOpKinds.Merge)
                        continue;
                    string toCell = Grid9Topology.IdOf(to);
                    string verb = pv.Op == BuildingOpKinds.Move ? "移动" : (pv.Op == BuildingOpKinds.Swap ? "交换" : "合并");
                    Add(new LabCommand
                    {
                        Kind = pv.Op,
                        Tile = from,
                        ToTile = to,
                        CellId = Grid9Topology.IdOf(from),
                        FromId = pv.FromId,
                        ToId = pv.ToId,
                        BuildingId = fb.DefId,
                        Star = pv.ToStarAfter,
                        SupportAfter = pv.SupportOut != null && pv.SupportOut.Count > 0,
                        SupportCountAfter = pv.SupportOut != null ? pv.SupportOut.Count : 0,
                        LosesStar = pv.LosesStar,
                        Label = verb + " " + fromName + " " + Grid9Topology.IdOf(from) + "→" + toCell +
                                (pv.Op == BuildingOpKinds.Merge ? "（升到 " + pv.ToStarAfter + " 星）" : ""),
                    });
                }
            }

            Add(new LabCommand
            {
                Kind = LabCommandKinds.EndPlanning,
                Label = "结束规划并结算战斗",
            });
            return list;
        }

        // =================================================================
        // 执行命令 + 事件追踪
        // =================================================================
        public Dictionary<string, object> Execute(LabCommand cmd)
        {
            var result = new Dictionary<string, object>(StringComparer.Ordinal);
            int roundNo = Math.Max(_core.Match.PlanningIndex, 1);
            int roundBefore = roundNo;
            int cpBefore = _core.Match.Cp;
            var actionsBefore = SnapshotActions();
            int armyBefore = _core.Match.Army.Count;
            int towersBefore = _core.Board.TowerSquads.Count;
            var aliveBefore = SnapshotEnemyAlive();
            int logBefore = _core.Log.Count;

            bool accepted = false;
            string reject = "";
            if (cmd == null)
            {
                reject = "null_command";
            }
            else
            {
                switch (cmd.Kind)
                {
                    case LabCommandKinds.Build:
                    case LabCommandKinds.StarUp:
                    {
                        // BATON_08：独立蓝命令已退役；建筑牌统一走手牌 PlayCard/SelectTarget。
                        accepted = false;
                        reject = "retired_command";
                        break;
                    }
                    case LabCommandKinds.PlayCard:
                    case LabCommandKinds.SelectTarget:
                    {
                        PlayResult r = _core.PlayCardAt(cmd.CardToken ?? "", cmd.Tile);
                        accepted = r.Ok;
                        reject = string.IsNullOrEmpty(r.Reason) ? (r.Code ?? "") : r.Reason;
                        break;
                    }
                    case LabCommandKinds.Move:
                    case LabCommandKinds.Swap:
                    case LabCommandKinds.Merge:
                    {
                        BuildingOpResult r = _core.ExecuteBuildingOp(cmd.Tile, cmd.ToTile, cmd.FromId, cmd.ToId);
                        accepted = r.Ok && string.Equals(r.Op, cmd.Kind, StringComparison.Ordinal);
                        reject = r.Ok ? ("op_mismatch_" + r.Op) : (r.Reason ?? "");
                        if (accepted && cmd.Kind == LabCommandKinds.Merge) MechanicsObserved["merge"] = true;
                        break;
                    }
                    case LabCommandKinds.EndPlanning:
                    {
                        if (_core.Board.PlanningActive && !_core.Executing && !_core.AllocationPending &&
                            string.IsNullOrEmpty(_core.Outcome))
                        {
                            accepted = true;
                            EndPlanningAndResolve(logBefore);
                        }
                        else
                        {
                            reject = "not_planning";
                        }
                        break;
                    }
                    case LabCommandKinds.AllocateOrbs:
                    {
                        if (_core.AllocationPending && cmd.EnemyIndex >= 0 && cmd.EnemyIndex < _core.Enemies.Bodies.Count)
                        {
                            EnemyBodyState body = _core.Enemies.Bodies[cmd.EnemyIndex];
                            if (body != null && body.Alive)
                            {
                                accepted = _core.AllocateDump(cmd.EnemyIndex);
                                reject = accepted ? "" : "allocation_rejected";
                                if (accepted)
                                {
                                    AllocationInfo ai = _core.State().Allocation;
                                    if (ai != null && ai.Rows != null && cmd.EnemyIndex < ai.Rows.Count && ai.Rows[cmd.EnemyIndex].AlertActive)
                                        MechanicsObserved["alert"] = true;
                                    RecordEvent("orbs_allocated", new Dictionary<string, object>(StringComparer.Ordinal)
                                    {
                                        { "enemy_index", cmd.EnemyIndex },
                                        { "amount", cmd.Amount },
                                        { "pool", ai != null ? ai.Pool : 0 },
                                        { "remaining", ai != null ? ai.Remaining : 0 },
                                    });
                                }
                            }
                            else reject = "dead_target";
                        }
                        else reject = "no_allocation_draft";
                        break;
                    }
                    case LabCommandKinds.ConfirmAllocation:
                    {
                        if (_core.AllocationPending)
                        {
                            AllocationInfo ai = _core.State().Allocation;
                            if (ai != null && ai.Rows != null)
                            {
                                foreach (AllocationRowInfo row in ai.Rows)
                                {
                                    if (row.Alive && row.Amount > 0 && row.AlertActive)
                                        MechanicsObserved["alert"] = true;
                                }
                            }
                            AllocationResult r = _core.ConfirmAllocation();
                            accepted = r.Ok;
                            reject = r.Ok ? "" : (r.Reason ?? "");
                            if (accepted)
                            {
                                RecordAllocationEvents(r, aliveBefore);
                                ParseNewLog(false);
                                if (_core.Outcome == "win")
                                {
                                    RecordEvent("reward_result", new Dictionary<string, object>(StringComparer.Ordinal)
                                    {
                                        { "status", "available" },
                                        { "source", "isolated_battle_lab" },
                                        { "note", "隔离对战实验室不接战役奖励池；仅确认战果。" },
                                    });
                                }
                                else if (string.IsNullOrEmpty(_core.Outcome))
                                {
                                    BeginNextPlanning();
                                }
                            }
                        }
                        else reject = "no_allocation_draft";
                        break;
                    }
                    case LabCommandKinds.ContinueAfterReward:
                    {
                        if (RewardPending)
                        {
                            _rewardAcked = true;
                            accepted = true;
                            RecordEvent("reward_result", new Dictionary<string, object>(StringComparer.Ordinal)
                            {
                                { "status", "continued" },
                                { "source", "isolated_battle_lab" },
                            });
                        }
                        else reject = "no_reward_pending";
                        break;
                    }
                    default:
                        reject = "unknown_command";
                        break;
                }
            }

            int cpAfter = _core.Match.Cp;
            int roundAfter = Math.Max(_core.Match.PlanningIndex, 1);
            if (accepted && cmd.Kind != LabCommandKinds.EndPlanning &&
                cmd.Kind != LabCommandKinds.AllocateOrbs &&
                cmd.Kind != LabCommandKinds.ConfirmAllocation &&
                cmd.Kind != LabCommandKinds.ContinueAfterReward)
            {
                _commandsThisRound += 1;
                _actionTotal += 1;
            }

            // 事件：命令结果
            RecordEvent("command_result", new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "command", cmd != null ? cmd.Kind : "" },
                { "command_key", cmd != null ? cmd.Key() : "" },
                { "command_label", cmd != null ? (cmd.Label ?? "") : "" },
                { "accepted", accepted },
                { "reason", reject ?? "" },
                { "reason_code", cmd != null ? (cmd.ReasonCode ?? "") : "" },
                { "profile", cmd != null ? (cmd.Profile ?? "") : "" },
            });

            if (accepted)
            {
                if (cmd.Kind == LabCommandKinds.EndPlanning)
                {
                    // EndPlanningAndResolve 已处理战斗事件；只补命令后的差额事件。
                    ParseNewLog(false);
                }
                else
                {
                    // 通用差额事件：CP / 建筑行动 / 手牌流转 / 产出 / 支援
                    RecordDiffEvents(cpBefore, actionsBefore, armyBefore, towersBefore, cmd);
                    ProcessDeckEvents();
                    ParseNewLog(false);
                }
            }
            else if (cmd != null && !string.IsNullOrEmpty(reject))
            {
                RecordEvent("command_rejected", new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "command", cmd.Kind }, { "reason", reject },
                });
            }

            var entry = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "seq", ++_seq },
                { "round", roundBefore },
                { "phase_before", roundNo == roundAfter ? "planning" : "planning" },
                { "profile", cmd != null ? (cmd.Profile ?? "") : "" },
                { "command_kind", cmd != null ? cmd.Kind : "" },
                { "command_key", cmd != null ? cmd.Key() : "" },
                { "command_label", cmd != null ? (cmd.Label ?? "") : "" },
                { "reason_code", cmd != null ? (cmd.ReasonCode ?? "") : "" },
                { "reason_text", cmd != null ? (cmd.ReasonText ?? "") : "" },
                { "accepted", accepted },
                { "reject_reason", reject ?? "" },
                { "cp_before", cpBefore },
                { "cp_after", cpAfter },
                { "actions_total", _actionTotal },
            };
            if (cmd != null && cmd.Alternatives.Count > 0)
            {
                var alts = new List<object>();
                foreach (string a in cmd.Alternatives) alts.Add(a);
                entry["alternatives"] = alts;
            }
            Trace.Add(entry);

            _cached = null;
            result["accepted"] = accepted;
            result["reason"] = reject ?? "";
            result["command"] = cmd != null ? cmd.Kind : "";
            result["command_key"] = cmd != null ? cmd.Key() : "";
            result["events"] = Events.Count;
            return result;
        }

        private void EndPlanningAndResolve(int logBefore)
        {
            _core.EndPlanning();
            _core.BeginRound();
            BattleSim battle = _core.Battle;
            bool enemyBonus = false;
            if (battle != null)
            {
                foreach (BattleUnit u in battle.Bodies)
                {
                    if (u != null && u.Side == 1 && u.TempAttackBonus > 0) { enemyBonus = true; break; }
                }
            }
            if (enemyBonus)
            {
                bool drummer = Encounter.EnemyIds.Contains("gnoll_drummer");
                if (drummer)
                {
                    MechanicsObserved["drummer_order"] = true;
                    RecordEvent("enemy_passive_trigger", new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        { "passive", "war_drum" }, { "note", "本轮敌方部队获得战鼓排序加攻" },
                    });
                }
                else
                {
                    RecordEvent("enemy_passive_trigger", new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        { "passive", "attack_bonus" },
                    });
                }
            }

            BattleView view = null;
            if (Mode == BattleLabModes.Watch1X)
            {
                if (battle != null)
                {
                    battle.SkipCountdown();
                    int guard = 0;
                    int limit = (int)Math.Ceiling(battle.TimeLimit / BattleSim.Dt) + 32;
                    while (!battle.Finished && guard++ < limit)
                        battle.Step(BattleSim.Dt);
                }
                _core.SettleRound();
            }
            else
            {
                view = _core.FastForwardCurrentBattleToSettlement();
            }
            _ = view;

            int split = battle != null ? battle.SplitSpawnedTotal : 0;
            if (split > 0)
            {
                MechanicsObserved["slime_split"] = true;
                RecordEvent("enemy_passive_trigger", new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "passive", "slime_split" }, { "spawned", split },
                });
            }

            int idx = _core.Rounds.Count - 1;
            RoundResult rr = idx >= 0 ? _core.Rounds[idx] : null;
            if (rr != null)
            {
                var lr = new PublicRoundSummary
                {
                    RoundNumber = rr.Index + 1,
                    Outcome = _core.Outcome ?? "",
                    PlayerSurvivors = rr.PlayerSurvivors,
                    EnemySurvivors = rr.EnemySurvivors,
                    PlayerBaseDamage = rr.PlayerBaseDamage,
                    EnemyBaseDamage = rr.EnemyBaseDamage,
                    PlayerBaseDamageApplied = rr.PlayerBaseDamageApplied,
                    EnemyBaseDamageApplied = rr.EnemyBaseDamageApplied,
                    Draw = rr.Draw,
                    BerserkTriggered = rr.BerserkTriggered,
                    TieDiffUsed = rr.TieDiffUsed,
                    Seconds = rr.Seconds,
                    PlayerUnitsLost = rr.Stats != null ? rr.Stats.PlayerUnitsLost : 0,
                    EnemyUnitsLost = rr.Stats != null ? rr.Stats.EnemyUnitsLost : 0,
                    PlayerUnitsSpawned = rr.Stats != null ? rr.Stats.PlayerUnitsSpawned : 0,
                    EnemyUnitsSpawned = rr.Stats != null ? rr.Stats.EnemyUnitsSpawned : 0,
                };
                lr.Notes.AddRange(rr.Notes);
                _lastRound = lr;

                var bd = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "round", lr.RoundNumber },
                    { "winner", rr.Winner ?? "" },
                    { "outcome", _core.Outcome ?? "" },
                    { "player_survivors", lr.PlayerSurvivors },
                    { "enemy_survivors", lr.EnemySurvivors },
                    { "player_base_damage", lr.PlayerBaseDamage },
                    { "enemy_base_damage", lr.EnemyBaseDamage },
                    { "player_base_damage_applied", lr.PlayerBaseDamageApplied },
                    { "enemy_base_damage_applied", lr.EnemyBaseDamageApplied },
                    { "draw", lr.Draw },
                    { "berserk", lr.BerserkTriggered },
                    { "tie_diff", lr.TieDiffUsed },
                    { "seconds", lr.Seconds },
                    { "player_units_lost", lr.PlayerUnitsLost },
                    { "enemy_units_lost", lr.EnemyUnitsLost },
                    { "player_units_spawned", lr.PlayerUnitsSpawned },
                    { "enemy_units_spawned", lr.EnemyUnitsSpawned },
                };
                RecordEvent("battle_outcome", bd);
                if (rr.EnemyBaseDamageApplied > 0.0)
                {
                    RecordEvent("player_core_damage", new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        { "round", lr.RoundNumber }, { "amount", rr.EnemyBaseDamageApplied },
                    });
                }
            }
            ParseNewLog(false);
            _ = logBefore;

            if (_core.AllocationPending)
            {
                _cached = null;
                return;
            }
            if (_core.Outcome == "win")
            {
                RecordEvent("reward_result", new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "status", "available" }, { "source", "isolated_battle_lab" },
                });
                _cached = null;
                return;
            }
            if (!string.IsNullOrEmpty(_core.Outcome))
            {
                _cached = null;
                return;
            }
            BeginNextPlanning();
        }

        private void BeginNextPlanning()
        {
            int logBefore = _core.Log.Count;
            _core.BeginPlanning();
            _commandsThisRound = 0;
            _deckEventSeen = 0;
            RecordEvent("round_started", new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "round", Math.Max(_core.Match.PlanningIndex, 1) },
                { "cp", _core.Match.Cp },
                { "hand", _core.Match.Hand.Count },
                { "enemy_round", _core.HasEnemies && _core.Enemies != null ? _core.Enemies.RoundIndex : -1 },
            });
            ParseNewLogFrom(logBefore);
            ProcessDeckEvents();
            _cached = null;
        }

        // =================================================================
        // 差额事件
        // =================================================================
        private Dictionary<int, int> SnapshotActions()
        {
            var d = new Dictionary<int, int>();
            foreach (Grid9Cell c in Grid9Topology.Cells) d[c.Tile] = _core.Board.ActionsLeftAt(c.Tile);
            return d;
        }

        private Dictionary<int, bool> SnapshotEnemyAlive()
        {
            var d = new Dictionary<int, bool>();
            if (_core.HasEnemies && _core.Enemies != null)
            {
                for (int i = 0; i < _core.Enemies.Bodies.Count; i++)
                    d[i] = _core.Enemies.Bodies[i].Alive;
            }
            return d;
        }

        private void RecordDiffEvents(int cpBefore, Dictionary<int, int> actionsBefore, int armyBefore, int towersBefore, LabCommand cmd)
        {
            int cpAfter = _core.Match.Cp;
            if (cpAfter != cpBefore)
            {
                RecordEvent("cp_change", new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "from", cpBefore }, { "to", cpAfter }, { "delta", cpAfter - cpBefore },
                });
            }
            foreach (Grid9Cell c in Grid9Topology.Cells)
            {
                int before = actionsBefore.TryGetValue(c.Tile, out int b) ? b : 0;
                int after = _core.Board.ActionsLeftAt(c.Tile);
                if (after != before)
                {
                    RecordEvent("building_action_change", new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        { "tile", c.Tile }, { "cell", c.Id }, { "from", before }, { "to", after },
                    });
                }
            }
            // 产出 / 支援 / 机制暴露
            if (_core.Match.Army.Count > armyBefore)
            {
                for (int i = armyBefore; i < _core.Match.Army.Count; i++)
                {
                    PlannedSquad sq = _core.Match.Army[i];
                    RecordEvent("unit_assembled", new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        { "unit", sq.UnitId }, { "star", sq.Star }, { "count", sq.Units },
                        { "source_building", sq.SourceBuilding ?? "" },
                        { "source_tile", sq.SourceTile },
                        { "origin", sq.Origin ?? "" },
                        { "origin_building", sq.OriginBuilding ?? "" },
                        { "is_tower", sq.IsTower },
                    });
                    bool farm = sq.Origin == ProductionOrigins.ExternalFarm ||
                                string.Equals(sq.OriginBuilding, "farm", StringComparison.Ordinal);
                    if (farm)
                    {
                        MechanicsObserved["farm_support"] = true;
                        RecordEvent("support_trigger", new Dictionary<string, object>(StringComparer.Ordinal)
                        {
                            { "support", "farm" }, { "unit", sq.UnitId }, { "count", sq.Units },
                            { "tile", sq.SourceTile },
                        });
                    }
                    bool lumber = sq.Origin == ProductionOrigins.GrantedFortify ||
                                  string.Equals(sq.OriginBuilding, "lumber_mill", StringComparison.Ordinal);
                    if (lumber)
                    {
                        MechanicsObserved["lumbermill_support"] = true;
                        RecordEvent("support_trigger", new Dictionary<string, object>(StringComparer.Ordinal)
                        {
                            { "support", "lumber_mill" }, { "unit", sq.UnitId }, { "count", sq.Units },
                            { "tile", sq.SourceTile },
                        });
                    }
                    if (sq.IsTower)
                    {
                        MechanicsObserved["fortification"] = true;
                        RecordEvent("support_trigger", new Dictionary<string, object>(StringComparer.Ordinal)
                        {
                            { "support", "fortification" }, { "unit", sq.UnitId }, { "count", sq.Units },
                            { "tile", sq.SourceTile },
                        });
                    }
                    bool blacksmith = sq.Statuses != null && sq.Statuses.Count > 0 &&
                        TileHasSupportIn(sq.SourceTile, "blacksmith");
                    if (blacksmith)
                    {
                        MechanicsObserved["blacksmith_support"] = true;
                        RecordEvent("support_trigger", new Dictionary<string, object>(StringComparer.Ordinal)
                        {
                            { "support", "blacksmith" }, { "unit", sq.UnitId }, { "count", sq.Units },
                            { "tile", sq.SourceTile },
                        });
                    }
                }
            }
            // 本轮立起的防御塔实体（正式 TowerSquads）：同样记产出 + 工事暴露 + 伐木场支援。
            int towersAfter = _core.Board.TowerSquads.Count;
            for (int i = towersBefore; i < towersAfter; i++)
            {
                PlannedSquad sq = _core.Board.TowerSquads[i];
                RecordEvent("unit_assembled", new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "unit", sq.UnitId }, { "star", sq.Star }, { "count", sq.Units },
                    { "source_building", sq.SourceBuilding ?? "" },
                    { "source_tile", sq.SourceTile },
                    { "origin", sq.Origin ?? "" },
                    { "origin_building", sq.OriginBuilding ?? "" },
                    { "is_tower", true },
                });
                MechanicsObserved["fortification"] = true;
                RecordEvent("support_trigger", new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "support", "fortification" }, { "unit", sq.UnitId }, { "count", sq.Units },
                    { "tile", sq.SourceTile },
                });
                bool lumberTower = sq.Origin == ProductionOrigins.GrantedFortify ||
                                   string.Equals(sq.OriginBuilding, "lumber_mill", StringComparison.Ordinal) ||
                                   TileHasSupportIn(sq.SourceTile, "lumber_mill");
                if (lumberTower)
                {
                    MechanicsObserved["lumbermill_support"] = true;
                    RecordEvent("support_trigger", new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        { "support", "lumber_mill" }, { "unit", sq.UnitId }, { "count", sq.Units },
                        { "tile", sq.SourceTile },
                    });
                }
            }
        }

        private bool TileHasSupportIn(int tile, string defId)
        {
            if (tile <= 0) return false;
            TileInfo ti = _core.TileDetails(tile);
            foreach (TileSupportLinkInfo link in ti.SupportLinks)
            {
                if (link.Direction == "in" && string.Equals(link.OtherDef, defId, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        private void ProcessDeckEvents()
        {
            IReadOnlyList<DeckEvent> evs = _core.Match.DeckEvents;
            if (evs == null) return;
            if (_deckEventSeen > evs.Count) _deckEventSeen = 0;
            for (int i = _deckEventSeen; i < evs.Count; i++)
            {
                DeckEvent e = evs[i];
                string kind = e.Kind == "draw" ? "card_draw"
                    : (e.Kind == "discard" ? "card_discard"
                    : (e.Kind == "exhaust" ? "card_exhaust" : "card_" + (e.Kind ?? "")));
                RecordEvent(kind, new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "count", Math.Max(e.Count, 0) }, { "hand_index", e.HandIndex },
                    { "draw_pile_after", e.DrawPileAfter },
                });
            }
            _deckEventSeen = evs.Count;
        }

        private void RecordAllocationEvents(AllocationResult res, Dictionary<int, bool> aliveBefore)
        {
            var hits = new List<object>();
            if (res != null && res.Hits != null)
            {
                foreach (AllocationHit h in res.Hits)
                {
                    hits.Add(new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        { "enemy_id", h.EnemyId }, { "hp_lost", h.HpLost },
                        { "block_absorbed", h.BlockAbsorbed }, { "killed", h.Killed },
                    });
                }
            }
            RecordEvent("allocation_result", new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "total_applied", res != null ? res.TotalApplied : 0 },
                { "ok", res != null && res.Ok },
                { "hits", hits },
            });
            if (_core.HasEnemies && _core.Enemies != null)
            {
                for (int i = 0; i < _core.Enemies.Bodies.Count; i++)
                {
                    EnemyBodyState b = _core.Enemies.Bodies[i];
                    bool wasAlive = aliveBefore.TryGetValue(i, out bool wa) && wa;
                    if (wasAlive && !b.Alive)
                    {
                        RecordEvent("enemy_death", new Dictionary<string, object>(StringComparer.Ordinal)
                        {
                            { "enemy_index", i }, { "enemy_id", b.Id },
                            { "name", World.ResolveEnemyName(b.Id, b.I18nName) },
                        });
                    }
                }
            }
        }

        private void ParseNewLog(bool sessionStart)
        {
            ParseNewLogFrom(_logSeen);
            _logSeen = _core.Log.Count;
            _ = sessionStart;
        }

        private void ParseNewLogFrom(int from)
        {
            IReadOnlyList<string> log = _core.Log;
            if (log == null) return;
            if (from < 0) from = 0;
            if (from > log.Count) from = 0;
            for (int i = from; i < log.Count; i++)
            {
                string line = log[i] ?? "";
                if (line.StartsWith("enemy-cp-penalty:", StringComparison.Ordinal))
                {
                    MechanicsObserved["reckless_cp_penalty"] = true;
                    RecordEvent("enemy_passive_trigger", new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        { "passive", "reckless" }, { "line", line },
                    });
                }
                else if (line.StartsWith("summon_minions:+", StringComparison.Ordinal))
                {
                    MechanicsObserved["summon"] = true;
                    RecordEvent("enemy_passive_trigger", new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        { "passive", "summon_minions" }, { "line", line },
                    });
                }
                else if (line.StartsWith("rage:+", StringComparison.Ordinal))
                {
                    MechanicsObserved["bloodlust"] = true;
                    RecordEvent("enemy_passive_trigger", new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        { "passive", "bloodlust" }, { "line", line },
                    });
                }
                else if (line.StartsWith("feed_on_war:+", StringComparison.Ordinal))
                {
                    RecordEvent("enemy_passive_trigger", new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        { "passive", "feed_on_war" }, { "line", line },
                    });
                }
                else if (line.StartsWith("robbery:stolen:", StringComparison.Ordinal))
                {
                    RecordEvent("enemy_passive_trigger", new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        { "passive", "robbery" }, { "line", line },
                    });
                }
                else if (line.StartsWith("robbery:refund:", StringComparison.Ordinal))
                {
                    RecordEvent("reward_result", new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        { "status", "refund" }, { "line", line }, { "source", "formal_robbery_rule" },
                    });
                }
                else if (line.StartsWith("inject:", StringComparison.Ordinal))
                {
                    RecordEvent("enemy_passive_trigger", new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        { "passive", "slime_card" }, { "line", line },
                    });
                }
                else if (line.StartsWith("plunder:+", StringComparison.Ordinal))
                {
                    RecordEvent("enemy_passive_trigger", new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        { "passive", "plunder" }, { "line", line },
                    });
                }
            }
        }

        private void RecordEvent(string kind, Dictionary<string, object> data)
        {
            var d = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "kind", kind },
                { "seq", ++_eventSeq },
                { "round", Math.Max(_core != null ? _core.Match.PlanningIndex : 1, 1) },
            };
            if (data != null)
            {
                foreach (var kv in data) d[kv.Key] = kv.Value;
            }
            Events.Add(d);
        }
    }
}
