using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>布局卡上的一个开局槽位（tile = 战术格，star = 开局星级）。</summary>
    public sealed class BoardLayoutSlot
    {
        public int Tile;
        public string DefId = "";
        public int Star = 1;
    }

    /// <summary>
    /// 棋盘上发生的一件事（表现层契约）。
    ///
    /// 口径：只有三个 kind ——
    ///   · `placed`   —— 建造牌落位成功（`Star` = 这张牌自带星级）；
    ///   · `upgraded` —— 三合一升星（`Star` = 新星级，最高 3）；
    ///   · `merged_out` —— 被吃掉的那一格腾空（表现层播"吸走"）。
    /// 格子坐标一次给全：`Col/Row` 是 (cols × rows) 的逻辑坐标，`Tile` 是底壳物理编号。
    /// </summary>
    public sealed class BoardEvent
    {
        public string Kind = "";
        public int Tile;
        public int Col;
        public int Row;
        public string DefId = "";
        public int Star;
        public int PlanningIndex;
    }

    /// <summary>
    /// 棋盘会话（BoardSession）—— 规划期的唯一编排者。
    ///
    /// 负责：
    ///   · CP / 手牌 / 建筑（委托 <see cref="PlanningMatch"/>，不写第二份钱包）；
    ///   · **按列填满**落子（每列 rows 格，填满才开下一列）+ 手牌叠打 + 特许落子权；
    ///   · 三合一交给 <see cref="MergePipeline"/>（两条轨道都收口在那里）；
    ///   · 建筑效果交给 <see cref="TriggerBus"/>（征召瞬间烙印，战斗里不再算距离）；
    ///   · 产出一份 <see cref="ArmyPlan"/>，不碰任何战斗实体/坐标。
    ///
    /// 不负责：战斗（BattleSession）、表现（Screens）。
    /// </summary>
    public sealed class BoardSession
    {
        public readonly PlanningConfig Cfg;
        public readonly UnitCatalog Units;
        public readonly BoardArena Arena;
        public readonly PlanningMatch Match;

        /// <summary>tile → 建筑（唯一的建筑位置表；Plot 直接等于 tile，不再有第二套编号）。</summary>
        private readonly Dictionary<int, BoardBuilding> _byTile = new Dictionary<int, BoardBuilding>();
        private readonly List<string> _log = new List<string>();
        private readonly List<BoardEvent> _events = new List<BoardEvent>();

        public int PlanningIndex => Match.PlanningIndex;
        public int LastEconomyCp { get; private set; }
        public IReadOnlyList<string> Log => _log;

        /// <summary>最近一次合并产生的免费牌数量（续跑自检 / HUD 提示用）。</summary>
        public int MergeCardsGranted { get; private set; }

        /// <summary>排空建筑事件队列（UI 每帧调一次）。</summary>
        public List<BoardEvent> DrainEvents()
        {
            var list = new List<BoardEvent>(_events.Count);
            list.AddRange(_events);
            _events.Clear();
            return list;
        }

        /// <summary>下一个必须填的格子坐标；0 / -1 = 棋盘满了。</summary>
        public int NextFillTile() => Arena.NextFillTile(_byTile.Keys);
        public int NextFillCol => NextFillTile() > 0 ? Arena.ColumnOf(NextFillTile()) : -1;
        public int NextFillRow => NextFillTile() > 0 ? Arena.RowOf(NextFillTile()) : -1;

        private void Emit(string kind, int tile, string defId, int star)
        {
            _events.Add(new BoardEvent
            {
                Kind = kind,
                Tile = tile,
                Col = Arena.ColumnOf(tile),
                Row = Arena.RowOf(tile),
                DefId = defId ?? "",
                Star = star,
                PlanningIndex = Match.PlanningIndex,
            });
        }

        private BoardSession(PlanningConfig cfg, UnitCatalog units, BoardArena arena, int seed)
        {
            Cfg = cfg ?? throw new ArgumentNullException(nameof(cfg));
            Units = units ?? throw new ArgumentNullException(nameof(units));
            Arena = arena ?? throw new ArgumentNullException(nameof(arena));
            Match = new PlanningMatch(cfg, units, seed);
        }

        /// <summary>
        /// 从底壳 + 布局卡建棋盘会话。**开局建筑的真源是 planning.json 的 board.start（col,row）**；
        /// 布局卡的 slots 只用于交叉校验（不一致会在 --check 里报出来）。
        /// </summary>
        public static BoardSession Create(
            PlanningConfig cfg,
            UnitCatalog units,
            IDictionary<string, object> shell,
            IDictionary<string, object> layout,
            int seed,
            List<string> notes)
        {
            var arena = BoardArena.FromShell(shell, layout, notes);
            var session = new BoardSession(cfg, units, arena, seed);
            session.LoadStartBuildings(notes);
            return session;
        }

        private void LoadStartBuildings(List<string> notes)
        {
            // 布局卡只用来确认"这些格子是激活的"，建筑布置一律按 planning.json 的 (col,row)。
            foreach (StartBuilding sb in Cfg.StartBuildings)
            {
                if (!Cfg.Buildings.TryGetValue(sb.Building, out BuildingDef def))
                {
                    notes?.Add($"开局建筑 {sb.Building} 未定义");
                    continue;
                }

                int tile;
                if (sb.IsKeep)
                {
                    tile = Arena.KeepTile;
                    if (tile <= 0)
                    {
                        notes?.Add("底壳没有主堡格（role=keep），开局基地无处安放");
                        continue;
                    }
                }
                else
                {
                    tile = Arena.TileAt(sb.Col, sb.Row);
                    if (tile <= 0)
                    {
                        notes?.Add($"开局建筑 {sb.Building} 的 (col,row)=({sb.Col},{sb.Row}) 在底壳上不存在或未激活");
                        continue;
                    }
                }
                if (_byTile.ContainsKey(tile)) continue;

                var bb = new BoardBuilding
                {
                    Tile = tile,
                    DefId = def.Id,
                    Star = Math.Clamp(sb.Star, 1, Cfg.MaxStar),
                    Stack = 0,
                    Source = "layout",
                };
                _byTile[tile] = bb;
                Match.AddBuilding(tile, def.Id, bb.Star);
                _log.Add($"layout:{def.Id}@({sb.Col},{sb.Row})tile{tile}★{bb.Star}");
            }
        }

        // =================================================================
        // 查询
        // =================================================================
        public IReadOnlyCollection<BoardBuilding> Buildings => _byTile.Values;

        public BoardBuilding BuildingAt(int tile)
        {
            return _byTile.TryGetValue(tile, out BoardBuilding b) ? b : null;
        }

        public BoardBuilding BuildingAtColRow(int col, int row) => BuildingAt(Arena.TileAt(col, row));

        public HashSet<int> OccupiedTiles() => new HashSet<int>(_byTile.Keys);

        public List<int> EmptyTiles() => Arena.EmptyTiles(_byTile.Keys);

        /// <summary>
        /// 这一格能不能落子。
        /// <paramref name="privileged"/> = 三合一产物（特许落子权）：本轮无视按列填满，任意已解锁空格。
        /// </summary>
        public bool CanPlaceAt(int tile, bool privileged = false)
        {
            if (tile <= 0 || !Arena.IsActive(tile)) return false;
            if (_byTile.ContainsKey(tile)) return false;
            if (privileged) return true;
            return tile == NextFillTile();
        }

        /// <summary>UI 高亮：严格模式下只有"下一个填充位"可点；特许牌可点所有空格。</summary>
        public List<int> PlaceableTiles(bool privileged = false)
        {
            if (privileged)
            {
                var all = Arena.EmptyTiles(_byTile.Keys);
                all.Sort((a, b) => Arena.OrderOf(a).CompareTo(Arena.OrderOf(b)));
                return all;
            }
            var list = new List<int>();
            int next = NextFillTile();
            if (next > 0) list.Add(next);
            return list;
        }

        /// <summary>当前棋盘每格的建筑加成账本（征召 + HUD 读的都是这一份）。</summary>
        public Dictionary<int, CellBuff> CellBuffs(string trigger = TriggerBus.OnRecruit)
        {
            return TriggerBus.Evaluate(Cfg, Arena, new List<BoardBuilding>(_byTile.Values), trigger);
        }

        public CellBuff BuffAt(int tile, string trigger = TriggerBus.OnRecruit)
        {
            var map = CellBuffs(trigger);
            return map.TryGetValue(tile, out CellBuff buff) ? buff : new CellBuff();
        }

        // =================================================================
        // 规划操作
        // =================================================================
        public void BeginPlanning()
        {
            Match.BeginPlanning();
            MergeCardsGranted = 0;
            LastEconomyCp = MechanicBus.CollectCp(Cfg, new List<BoardBuilding>(_byTile.Values));
            if (LastEconomyCp > 0) Match.AddCp(LastEconomyCp);
            _log.Add($"planning:{Match.PlanningIndex}:eco+{LastEconomyCp}");
        }

        /// <summary>
        /// 打建造牌（token = 手牌实例标识）。
        ///
        /// 两条落子路径（顺序固定，先叠打后放置）：
        ///   ① tile 上已有**同名同星未满**的建筑 → 叠打（轨道 1），不占新格子；
        ///   ② 否则落到 next-fill（严格），或免费高星牌的任意空格（特许落子权）。
        /// 返回实际落位/被叠打的格子（0 = 失败，原因写日志）。
        /// </summary>
        public int PlaceBuild(string token, int tile = 0)
        {
            CardInstance inst = Match.InstanceOf(token);
            if (inst == null) { _log.Add($"build:{token}=not_in_hand"); return 0; }
            if (!Cfg.Cards.TryGetValue(inst.DefId, out CardDef card) || card.Kind != CardKind.Build)
            {
                _log.Add($"build:{token}=not_build");
                return 0;
            }

            int cost = Match.CostOf(inst);
            if (Match.Cp < cost) { _log.Add($"build:{token}=no_cp"); return 0; }

            // ① 叠打：显式点到已有同星同名建筑上
            if (tile > 0)
            {
                BoardBuilding existing = BuildingAt(tile);
                if (existing != null && MergePipeline.CanStack(Cfg, existing, card.Building, inst.Star))
                {
                    if (!Match.SpendCp(cost)) { _log.Add($"build:{token}=no_cp"); return 0; }
                    Match.RemoveFromHand(inst);
                    ConsumeAfterPlay(inst);
                    existing.Stack += 1;
                    _log.Add($"stack:{inst.DefId}@{tile}({existing.Stack}/{Cfg.MergeRequired - 1})");
                    if (MergePipeline.StackCompletes(Cfg, existing))
                    {
                        existing.Stack = 0;
                        existing.Star = Math.Min(existing.Star + 1, Cfg.MaxStar);
                        SyncPlanBuilding(existing);
                        Emit("upgraded", tile, existing.DefId, existing.Star);
                        GrantMergeCard(existing.DefId, existing.Star);
                        _log.Add($"merge(stack):{existing.DefId}@{tile}=★{existing.Star}");
                    }
                    RunMergePipeline();
                    return tile;
                }
            }

            int target = tile > 0 ? tile : NextFillTile();
            if (target <= 0) { _log.Add($"build:{token}=full"); return 0; }
            bool privileged = inst.FreeThisTurn;
            if (!CanPlaceAt(target, privileged))
            {
                _log.Add($"build:{token}@{target}=blocked(need={NextFillTile()})");
                return 0;
            }
            if (!Match.SpendCp(cost)) { _log.Add($"build:{token}=no_cp"); return 0; }

            Match.RemoveFromHand(inst);
            ConsumeAfterPlay(inst);

            var bb = new BoardBuilding
            {
                Tile = target,
                DefId = card.Building,
                Star = Math.Clamp(inst.Star, 1, Cfg.MaxStar),
                Stack = 0,
                Source = "build",
            };
            _byTile[target] = bb;
            Match.AddBuilding(target, card.Building, bb.Star);
            _log.Add($"build:{card.Building}@{target}★{bb.Star}{(privileged ? "(privileged)" : "")}");
            Emit("placed", target, card.Building, bb.Star);
            RunMergePipeline();
            return target;
        }

        private void ConsumeAfterPlay(CardInstance inst)
        {
            if (Cfg.Cards.TryGetValue(inst.DefId, out CardDef card) && card.Exhaust) Match.ToExhaust(inst);
            else Match.ToDiscard(inst);
        }

        /// <summary>
        /// 连环三合一：反复跑 <see cref="MergePipeline.Plan"/> 直到没有可合的组。
        /// 每次合并都会腾空来源格 + 发一张本轮免费高星建造牌。
        /// </summary>
        private void RunMergePipeline()
        {
            var snapshot = new List<BoardBuilding>(_byTile.Values);
            MergePipeline.Run(Cfg, snapshot, ins =>
            {
                BoardBuilding target = BuildingAt(ins.TargetTile);
                if (target == null) return false;
                target.Star = Math.Min(ins.NewStar, Cfg.MaxStar);
                target.Stack = 0;
                SyncPlanBuilding(target);
                Emit("upgraded", ins.TargetTile, target.DefId, target.Star);
                foreach (int freed in ins.FreedTiles)
                {
                    BoardBuilding gone = BuildingAt(freed);
                    if (gone == null) continue;
                    _byTile.Remove(freed);
                    Match.RemoveBuilding(freed);
                    Emit("merged_out", freed, gone.DefId, gone.Star);
                    _log.Add($"merge:free@{freed}");
                }
                GrantMergeCard(target.DefId, target.Star);
                _log.Add($"merge(board):{target.DefId}@{ins.TargetTile}=★{target.Star}");
                snapshot = new List<BoardBuilding>(_byTile.Values);
                return true;
            });
        }

        /// <summary>
        /// 发一张本轮免费的高星建造牌。
        ///
        /// **入参必须是卡牌 id，不是建筑 id**：三合一事件里手里拿的是 `BoardBuilding.DefId = "barracks"`，
        /// 而手牌实例的 `DefId` 必须是 `build_barracks` —— 否则这张牌进手牌后 `InstanceOf` 找不到，
        /// 玩家会看到一张"打不出去的返牌"。所以这里统一过一道 <see cref="CardIdForBuilding"/>。
        /// </summary>
        private void GrantMergeCard(string buildingDefId, int star)
        {
            if (star <= 1) return;
            string cardId = CardIdForBuilding(buildingDefId);
            if (string.IsNullOrEmpty(cardId))
            {
                _log.Add($"merge_card_missing:{buildingDefId}");
                return;
            }
            CardInstance free = Match.NewInstance(cardId, star, true, true);
            Match.AddToHand(free);
            MergeCardsGranted += 1;
            _log.Add($"merge_card:{free.Token}");
        }

        /// <summary>建筑 id → 建造牌 id（数据驱动：扫 cards 里 building 匹配的那张，不写死映射表）。</summary>
        public string CardIdForBuilding(string buildingDefId)
        {
            if (string.IsNullOrEmpty(buildingDefId)) return "";
            foreach (var kv in Cfg.Cards)
            {
                CardDef c = kv.Value;
                if (c.Kind == CardKind.Build && string.Equals(c.Building, buildingDefId, StringComparison.Ordinal))
                    return c.Id;
            }
            return "";
        }

        private void SyncPlanBuilding(BoardBuilding bb)
        {
            PlanBuilding pb = Match.BuildingAt(bb.Tile);
            if (pb == null)
            {
                Match.AddBuilding(bb.Tile, bb.DefId, bb.Star);
                return;
            }
            pb.Star = bb.Star;
        }

        /// <summary>拆除/铲除：把格子清空（默认不返还 CP）。空出来的格子自然成为下一个填充位。</summary>
        public bool Demolish(int tile)
        {
            BoardBuilding b = BuildingAt(tile);
            if (b == null) return false;
            if (string.Equals(b.DefId, "keep", StringComparison.Ordinal)) return false;
            _byTile.Remove(tile);
            Match.RemoveBuilding(tile);
            _log.Add($"demolish:{b.DefId}@{tile}");
            return true;
        }

        /// <summary>两格互换：冻结版**默认禁止**（保留钩子只为将来遗物，当前恒 false）。</summary>
        public bool Swap(int tileA, int tileB)
        {
            _ = tileA;
            _ = tileB;
            return false;
        }

        /// <summary>卡 → 建筑 id（`build_barracks` → `barracks`）。叠打/三合一都按建筑 id 比。</summary>
        public string BuildingIdOf(CardInstance inst)
        {
            if (inst == null) return "";
            return Cfg.Cards.TryGetValue(inst.DefId, out CardDef card) ? card.Building : "";
        }

        // =================================================================
        // 拖拽出牌的唯一判定口（《杀戮尖塔》双轨：轨道 A 全局 / 轨道 B 指向）
        // =================================================================
        /// <summary>这张手牌实例此刻生效的目标模式（免费高星牌会自动走 when_free 覆盖）。</summary>
        public string TargetModeOf(CardInstance inst)
        {
            if (inst == null) return "";
            Cfg.Cards.TryGetValue(inst.DefId, out CardDef card);
            return Cfg.TargetModeOf(card, inst.FreeThisTurn);
        }

        /// <summary>
        /// **能不能把这张牌打在这一格**（界面每一次拖动/松手都只问这一处）。
        ///
        /// 判定顺序固定：在手 → CP → 目标模式。
        /// `tile = 0` 只对 `none_global` 合法（= 自动顺位）；指向牌必须给出真实格子。
        /// </summary>
        public TargetCheck CheckTarget(string token, int tile)
        {
            var check = new TargetCheck { Token = token ?? "", Tile = tile };
            CardInstance inst = Match.InstanceOf(token);
            if (inst == null) { check.Reason = TargetReasons.NotInHand; return check; }
            if (!Cfg.Cards.TryGetValue(inst.DefId, out CardDef card)) { check.Reason = TargetReasons.NotInHand; return check; }

            check.CardId = card.Id;
            check.Kind = card.CardType;
            check.Mode = Cfg.TargetModeOf(card, inst.FreeThisTurn);
            check.CostCp = Match.CostOf(inst);
            check.Privileged = inst.FreeThisTurn;

            if (!CardTargetModes.IsValid(check.Mode)) { check.Reason = TargetReasons.Blocked; return check; }
            if (Match.Cp < check.CostCp) { check.Reason = TargetReasons.NoCp; return check; }

            switch (check.Mode)
            {
                case CardTargetModes.NoneGlobal:
                    // 不指格子 = 自动顺位，永远合法；指了格子就得真的是这张牌的落点
                    // （同名同星建筑 → 叠打；下一个顺位空格 → 落子），否则松手会"看着合法却打不出去"。
                    if (tile <= 0) { check.Ok = true; check.Reason = TargetReasons.Ok; return check; }
                    if (BuildingAt(tile) != null)
                    {
                        if (IsBuildingCell(tile, card, inst)) { check.Ok = true; check.Reason = TargetReasons.Ok; return check; }
                        check.Reason = TargetReasons.NotBuildingTile;
                        return check;
                    }
                    if (card.Kind == CardKind.Strategy || CanPlaceAt(tile, inst.FreeThisTurn))
                    {
                        check.Ok = true;
                        check.Reason = TargetReasons.Ok;
                        return check;
                    }
                    check.Reason = TargetReasons.NotEmptyTile;
                    return check;

                case CardTargetModes.FriendlyRecruitTile:
                    if (tile <= 0) { check.Reason = TargetReasons.NoTarget; return check; }
                    if (!IsRecruitCell(tile, card)) { check.Reason = TargetReasons.NotRecruitTile; return check; }
                    check.Ok = true;
                    return check;

                case CardTargetModes.EmptyBuildTile:
                    if (tile <= 0) { check.Reason = TargetReasons.NoTarget; return check; }
                    if (!CanPlaceAt(tile, true)) { check.Reason = TargetReasons.NotEmptyTile; return check; }
                    check.Ok = true;
                    return check;

                case CardTargetModes.AnyBuildingTile:
                    if (tile <= 0) { check.Reason = TargetReasons.NoTarget; return check; }
                    if (!IsBuildingCell(tile, card, inst)) { check.Reason = TargetReasons.NotBuildingTile; return check; }
                    check.Ok = true;
                    return check;
            }
            check.Reason = TargetReasons.Blocked;
            return check;
        }

        /// <summary>这一格是不是"己方带目标标签、且真的训练该兵种"的征召格。</summary>
        public bool IsRecruitCell(int tile, CardDef card)
        {
            if (card == null) return false;
            BoardBuilding b = BuildingAt(tile);
            if (b == null) return false;
            if (!Cfg.Buildings.TryGetValue(b.DefId, out BuildingDef def)) return false;
            return def.HasGrant(card.TargetTag) && def.Trains.Contains(card.Unit);
        }

        /// <summary>非征召牌的"有建筑"落点：建造牌要能叠打，策略牌只要有建筑。</summary>
        private bool IsBuildingCell(int tile, CardDef card, CardInstance inst)
        {
            BoardBuilding b = BuildingAt(tile);
            if (b == null) return false;
            if (card != null && card.Kind == CardKind.Build)
            {
                return MergePipeline.CanStack(Cfg, b, card.Building, inst != null ? inst.Star : 1);
            }
            return true;
        }

        /// <summary>
        /// 统一出牌：先 <see cref="CheckTarget"/> 再动手，失败**绝不改状态**（不扣 CP、不丢牌）。
        /// 这是界面的唯一出牌入口；旧的 PlaceBuild / PlayTrain / PlayStrategy 仍保留给推演与自检。
        /// </summary>
        public PlayResult PlayAt(string token, int tile)
        {
            var result = new PlayResult { Token = token ?? "" };
            TargetCheck check = CheckTarget(token, tile);
            result.Mode = check.Mode;
            result.CostCp = check.CostCp;
            if (!check.Ok) { result.Reason = check.Reason; return result; }

            CardInstance inst = Match.InstanceOf(token);
            if (inst == null) { result.Reason = TargetReasons.NotInHand; return result; }
            Cfg.Cards.TryGetValue(inst.DefId, out CardDef card);
            if (card == null) { result.Reason = TargetReasons.NotInHand; return result; }
            result.Kind = card.CardType;

            switch (card.Kind)
            {
                case CardKind.Build:
                    result.Tile = PlaceBuild(token, tile);
                    break;
                case CardKind.Recruit:
                    result.Tile = tile;
                    result.Produced = PlayTrain(token, tile);
                    break;
                case CardKind.Strategy:
                    result.Ok = PlayStrategyCard(token);
                    result.Tile = tile;
                    result.Reason = result.Ok ? TargetReasons.Ok : TargetReasons.NoCp;
                    return result;
                default:
                    result.Reason = TargetReasons.Blocked;
                    return result;
            }

            result.Ok = card.Kind == CardKind.Build
                ? result.Tile > 0
                : result.Produced > 0;
            result.Reason = result.Ok ? TargetReasons.Ok : TargetReasons.Blocked;
            return result;
        }

        public bool PlayStrategy(string token) => PlayStrategyCard(token);

        private bool PlayStrategyCard(string token)
        {
            CardInstance inst = Match.InstanceOf(token);
            if (inst == null) return false;
            if (!Cfg.Cards.TryGetValue(inst.DefId, out CardDef card) || card.Kind != CardKind.Strategy) return false;
            int cost = Match.CostOf(inst);
            if (!Match.SpendCp(cost)) return false;
            Match.RemoveFromHand(inst);
            Match.ToDiscard(inst);
            if (Cfg.Strategies.TryGetValue(card.Effect, out StrategyDef s)) Match.Mods.Apply(s);
            _log.Add($"strategy:{card.Effect}");
            return true;
        }

        /// <summary>
        /// 征召牌（出生烙印的唯一落点）：
        ///   ① 找出所有**带 target_tag 标签**的格子（兵营授予 recruit）；`tile &gt; 0` 时只认这一格；
        ///   ② 每个格子的 `units` = 卡面 units + 本格粮食层数，再乘「加快训练」；
        ///   ③ 远程单位立刻吃本格视野层数（射程 += 层数×100），写进 PlannedSquad；
        ///   ④ 星级继承建筑星级。
        /// 这里产出的数字就是战场上的真实人数 —— 绝不做任何数量压缩。
        /// </summary>
        public int PlayTrain(string token, int tile = 0, List<PlannedSquad> produced = null)
        {
            CardInstance inst = Match.InstanceOf(token);
            if (inst == null) { _log.Add($"train:{token}=not_in_hand"); return 0; }
            if (!Cfg.Cards.TryGetValue(inst.DefId, out CardDef card) || card.Kind != CardKind.Recruit)
            {
                _log.Add($"train:{token}=not_recruit");
                return 0;
            }
            UnitDef unit = Units.Get(card.Unit);
            if (unit == null || !unit.Enabled) { _log.Add($"train:{token}=unit_disabled"); return 0; }
            int cost = Match.CostOf(inst);
            if (Match.Cp < cost) { _log.Add($"train:{token}=no_cp"); return 0; }

            var targets = new List<int>();
            if (tile > 0)
            {
                // 指向模式：只对这一格生效（拖到农场/空格必须落空，绝不"顺手"打到兵营）。
                if (IsRecruitCell(tile, card)) targets.Add(tile);
            }
            else
            {
                foreach (BoardBuilding b in _byTile.Values)
                {
                    if (!Cfg.Buildings.TryGetValue(b.DefId, out BuildingDef def)) continue;
                    if (!def.HasGrant(card.TargetTag)) continue;
                    if (!def.Trains.Contains(card.Unit)) continue;
                    targets.Add(b.Tile);
                }
                targets.Sort((a, b) => Arena.OrderOf(a).CompareTo(Arena.OrderOf(b)));
            }
            if (targets.Count == 0) { _log.Add($"train:{token}=no_cell"); return 0; }

            if (!Match.SpendCp(cost)) { _log.Add($"train:{token}=no_cp"); return 0; }
            Match.RemoveFromHand(inst);
            ConsumeAfterPlay(inst);

            var buffs = CellBuffs();
            int baseUnits = Match.Mods.UnitsOf(card);
            int n = 0;
            foreach (int cell in targets)
            {
                BoardBuilding b = BuildingAt(cell);
                if (b == null) continue;
                CellBuff buff = buffs.TryGetValue(cell, out CellBuff cb) ? cb : new CellBuff();
                int men = Math.Max(baseUnits + buff.UnitsAdd, 1);
                double rangeAdd = unit.Projectile ? buff.RangeAdd : 0.0;

                var squad = new PlannedSquad
                {
                    UnitId = unit.Id,
                    Star = b.Star,
                    SourceBuilding = b.DefId,
                    SourcePlot = cell,
                    SourceTile = cell,
                    Units = men,
                    RangeAdd = rangeAdd,
                    UnitsAdd = buff.UnitsAdd,
                };
                Match.Army.Add(squad);
                produced?.Add(squad);
                n += men;
                _log.Add($"recruit:{unit.Id}@{tile}×{men}{(buff.UnitsAdd > 0 ? $"({buff.Describe()})" : "")}" +
                         (rangeAdd > 0.0 ? $"+{rangeAdd:0}射程" : ""));
            }
            _log.Add($"train:{unit.Id}x{n}");
            return n;
        }

        public void EndPlanning()
        {
            Match.EndPlanning();
            _log.Add("planning:end");
        }

        // =================================================================
        // 产出 ArmyPlan
        // =================================================================
        public ArmyPlan BuildArmyPlan()
        {
            var plan = new ArmyPlan { Label = $"plan{Match.PlanningIndex}" };
            for (int i = 0; i < Match.Army.Count; i++)
            {
                PlannedSquad sq = Match.Army[i];
                plan.Units.Add(new ArmyUnit
                {
                    UnitId = sq.UnitId,
                    Star = Math.Max(sq.Star, 1),
                    Count = Math.Max(sq.Units, 1),
                    SourceBuilding = sq.SourceBuilding,
                    SourceTile = sq.SourceTile,
                    RangeAdd = sq.RangeAdd,
                    UnitsAdd = sq.UnitsAdd,
                });
            }

            // 防御建筑 → 实体塔（不进 Units，不贡献基地伤害）
            foreach (BoardBuilding b in _byTile.Values)
            {
                if (!Cfg.Buildings.TryGetValue(b.DefId, out BuildingDef def)) continue;
                if (def.Kind != BuildingKinds.Defense || def.Defense == null) continue;
                plan.Towers.Add(new ArmyUnit
                {
                    UnitId = def.Defense.Unit,
                    Star = b.Star,
                    Count = Math.Max(def.Defense.CountPerBuilding, 1),
                    SourceBuilding = def.Id,
                    SourceTile = b.Tile,
                });
            }

            MechanicBus.ApplyPlanningEnd(Cfg, Arena, new List<BoardBuilding>(_byTile.Values), plan.Modifiers);
            return plan;
        }

        public string DebugLine()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append($"plan{Match.PlanningIndex} cp={Match.Cp}/{Cfg.CpCap} pop={Match.ArmyPop} ");
            sb.Append($"buildings={_byTile.Count} army={Match.Army.Count} next={NextFillTile()}");
            return sb.ToString();
        }
    }
}
