using System;
using System.Collections.Generic;
using Vec2 = System.Numerics.Vector2;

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
    /// 建造牌此刻的**两类合法落点**（2026-12-04 BATON_3：建造牌 = 实体落子，指哪建哪）。
    ///
    ///   · <see cref="Empty"/>      —— 已解锁的空战术格：在这一格新建对应建筑（当前牌星级）；
    ///   · <see cref="Stack"/>      —— 同名同星、未满星的已有建筑：打上去触发叠打合星。
    ///
    /// 界面只读这一份（不许在 GDScript 里重推"哪格能建"），--simulate 的 AI 也从这里挑目标。
    /// </summary>
    public sealed class BuildTargets
    {
        public readonly List<int> Empty = new List<int>();
        public readonly List<int> Stack = new List<int>();

        public bool Any => Empty.Count > 0 || Stack.Count > 0;

        public string Describe() => $"empty={Empty.Count} stack={Stack.Count}";
    }

    /// <summary>
    /// 棋盘会话（BoardSession）—— 规划期的唯一编排者。
    ///
    /// 负责：
    ///   · CP / 手牌 / 建筑（委托 <see cref="PlanningMatch"/>，不写第二份钱包）；
    ///   · **自由选格落子**（2026-12-04 BATON_3：任意已解锁空格；或同名同星建筑格叠打）
    ///     + 手牌叠打 + 特许落子权；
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
        /// <summary>本轮由 defense 卡产出的塔（每轮清空；塔不再从棋盘被动投射）。</summary>
        private readonly List<PlannedSquad> _towerSquads = new List<PlannedSquad>();
        private readonly List<string> _log = new List<string>();
        private readonly List<BoardEvent> _events = new List<BoardEvent>();

        public int PlanningIndex => Match.PlanningIndex;
        public int LastEconomyCp { get; private set; }
        public IReadOnlyList<string> Log => _log;

        /// <summary>最近一次合并产生的免费牌数量（续跑自检 / HUD 提示用）。</summary>
        public int MergeCardsGranted { get; private set; }

        /// <summary>
        /// 整场累计的**升星次数**（2 合 1：手牌叠打 + 棋盘合并两条轨道都算）。
        ///
        /// 为什么单独计数：`MergeCardsGranted` 恒为 0 之后，"到底有没有真的升过星"
        /// 就没有读数了 —— 推演报告与自检必须能看见"2 合 1 在真实对局里触发了几次"，
        /// 否则永远分不清"规则没生效"和"没人升星"。
        /// </summary>
        public int MergeUpgrades { get; private set; }

        /// <summary>棋盘上的最高建筑星级（0 = 一座建筑都没有）。</summary>
        public int MaxBuildingStar
        {
            get
            {
                int best = 0;
                foreach (BoardBuilding b in _byTile.Values)
                {
                    if (b == null) continue;
                    if (b.Star > best) best = b.Star;
                }
                return best;
            }
        }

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
        /// 这一格能不能落子（**棋盘级**：只问"是不是已解锁空格"）。
        ///
        /// 2026-12-04 BATON_3 起建造牌不再按列填满 —— <paramref name="privileged"/> 仅为兼容旧调用保留，
        /// 语义已统一成"任意已解锁空格"。真正区分"这张牌能不能打"的是
        /// <see cref="CheckTarget"/> / <see cref="GetValidBuildTargets"/>。
        /// </summary>
        public bool CanPlaceAt(int tile, bool privileged = false)
        {
            _ = privileged;
            if (tile <= 0 || !Arena.IsActive(tile)) return false;
            return !_byTile.ContainsKey(tile);
        }

        /// <summary>UI 高亮：规划期所有已解锁空格都可以建（老入口，语义 = 全部空格）。</summary>
        public List<int> PlaceableTiles(bool privileged = false)
        {
            _ = privileged;
            var all = Arena.EmptyTiles(_byTile.Keys);
            all.Sort((a, b) => Arena.OrderOf(a).CompareTo(Arena.OrderOf(b)));
            return all;
        }

        /// <summary>
        /// **建造牌的两类合法落点**（界面高亮 / AI 选点 / 自检共用这一个入口）：
        /// 空格清单 + 可叠打（同名同星未满）建筑清单，都按棋盘顺序排好。
        /// </summary>
        public BuildTargets GetValidBuildTargets(CardInstance inst)
        {
            var targets = new BuildTargets();
            if (inst == null) return targets;
            if (!Cfg.Cards.TryGetValue(inst.DefId, out CardDef card) || card.Kind != CardKind.Build) return targets;
            return GetValidBuildTargets(card.Building, inst.Star, inst.FreeThisTurn);
        }

        /// <summary>按建筑 id + 星级取合法落点（HUD 只有卡 id 时也能问）。</summary>
        public BuildTargets GetValidBuildTargets(string buildingDefId, int star, bool freeThisTurn = false)
        {
            var targets = new BuildTargets();
            if (string.IsNullOrEmpty(buildingDefId)) return targets;

            List<int> empties = Arena.EmptyTiles(_byTile.Keys);
            empties.Sort((a, b) => Arena.OrderOf(a).CompareTo(Arena.OrderOf(b)));
            targets.Empty.AddRange(empties);

            int useStar = Math.Clamp(star, 1, Cfg.MaxStar);
            var stacks = new List<int>();
            foreach (BoardBuilding b in _byTile.Values)
            {
                if (!MergePipeline.CanStack(Cfg, b, buildingDefId, useStar)) continue;
                stacks.Add(b.Tile);
            }
            stacks.Sort((a, b) => Arena.OrderOf(a).CompareTo(Arena.OrderOf(b)));
            targets.Stack.AddRange(stacks);
            _ = freeThisTurn;   // 特许落子权已并入"任意空格"，保留参数只为调用点可读
            return targets;
        }

        /// <summary>按卡牌 id 取合法落点（当前手牌里同 id 的第一张；找不到返回空清单）。</summary>
        public BuildTargets GetValidBuildTargetsForCard(string cardId)
        {
            foreach (CardInstance inst in Match.Hand)
            {
                if (string.Equals(inst.DefId, cardId, StringComparison.Ordinal)) return GetValidBuildTargets(inst);
            }
            if (Cfg.Cards.TryGetValue(cardId ?? "", out CardDef card) && card.Kind == CardKind.Build)
                return GetValidBuildTargets(card.Building, 1, false);
            return new BuildTargets();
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

        /// <summary>
        /// 规划期「邻格光环预览」的唯一数据源：四邻里**真的给了这一格加成**的建筑，
        /// 以及每座建筑各记了什么账（农场只作用上下格，所以悬停左右格时农场不出现）。
        /// </summary>
        public List<NeighborContribution> NeighborContributions(int tile, string trigger = TriggerBus.OnRecruit)
        {
            var list = new List<NeighborContribution>();
            if (tile <= 0) return list;
            var buildings = new List<BoardBuilding>(_byTile.Values);
            for (int dir = 0; dir < 4; dir++)
            {
                int n = Arena.Neighbor(tile, dir);
                if (n <= 0) continue;
                BoardBuilding nb = BuildingAt(n);
                if (nb == null) continue;
                CellBuff delta = TriggerBus.Contribution(Cfg, Arena, buildings, n, tile, trigger);
                bool touched = delta.UnitsAdd != 0 || Math.Abs(delta.RangeAdd) > 1e-9 || delta.Layers.Count > 0;
                if (!touched) continue;
                var row = new NeighborContribution
                {
                    FromTile = n,
                    DefId = nb.DefId,
                    UnitsAdd = delta.UnitsAdd,
                    RangeAdd = delta.RangeAdd,
                };
                foreach (var kv in delta.Layers) row.Grant = string.IsNullOrEmpty(row.Grant) ? kv.Key : row.Grant;
                list.Add(row);
            }
            list.Sort((a, b) => Arena.OrderOf(a.FromTile).CompareTo(Arena.OrderOf(b.FromTile)));
            return list;
        }

        /// <summary>
        /// 本轮 defense 卡立起来的**迷你防御塔摆位**（规划期表现层的唯一数据源）。
        ///
        /// 塔是真实战场实体（开战才立起来），但玩家在规划期必须看得见"这一格已经构筑了几座塔"。
        /// 位置全部走 <see cref="PlanningTowerPreview"/>（避开左上角建筑底座、右下角起排、超上限给 ×N 角标）；
        /// 界面只按这份清单画模型，不自己算格子几何。
        /// </summary>
        public List<TowerPreviewMark> TowerPreviewMarks()
        {
            var marks = new List<TowerPreviewMark>();
            if (_towerSquads.Count == 0) return marks;

            // 同一格可能打了多张立塔牌：先按格聚合，再统一排位（保证"整齐排列"而不是各排各的）。
            var byTile = new Dictionary<int, List<PlannedSquad>>();
            for (int i = 0; i < _towerSquads.Count; i++)
            {
                PlannedSquad sq = _towerSquads[i];
                if (sq.SourceTile <= 0 || sq.Units <= 0) continue;
                if (!byTile.TryGetValue(sq.SourceTile, out List<PlannedSquad> group))
                {
                    group = new List<PlannedSquad>();
                    byTile[sq.SourceTile] = group;
                }
                group.Add(sq);
            }

            var tiles = new List<int>(byTile.Keys);
            tiles.Sort((a, b) => Arena.OrderOf(a).CompareTo(Arena.OrderOf(b)));
            foreach (int tile in tiles)
            {
                TacticalTile t = Arena.Tile(tile);
                double w = t != null && t.Width > 0.0 ? t.Width : 6.0;
                double d = t != null && t.Depth > 0.0 ? t.Depth : 6.0;
                var group = byTile[tile];

                int total = 0;
                string unitId = "";
                int star = 1;
                for (int i = 0; i < group.Count; i++)
                {
                    total += Math.Max(group[i].Units, 1);
                    if (string.IsNullOrEmpty(unitId)) unitId = group[i].UnitId;
                    star = Math.Max(star, group[i].Star);
                }
                if (total <= 0) continue;

                List<Vec2> slots = PlanningTowerPreview.Slots(total, w, d,
                    Cfg.FootprintRatio, Cfg.AnchorU, Cfg.AnchorV,
                    PlanningTowerPreview.PitchRatio, Cfg.TowerPreviewMaxSlots);
                int shown = Math.Min(total, slots.Count);
                int overflow = total - shown;
                // 本地米 → 世界米：TacticalTile.ToWorld 是唯一换算（格子可能带 Yaw）。
                for (int i = 0; i < shown; i++)
                {
                    Vec2 world = t != null ? t.ToWorld(slots[i]) : slots[i];
                    // 超上限：最后一座的角标写**本格塔总数**（×N），一眼读出"这格一共 N 座"。
                    int badge = (overflow > 0 && i == shown - 1) ? total : 0;
                    marks.Add(new TowerPreviewMark
                    {
                        Tile = tile,
                        Index = i,
                        UnitId = unitId,
                        Star = star,
                        X = world.X,
                        Z = world.Y,
                        Badge = badge,
                    });
                }
            }
            return marks;
        }

        // =================================================================
        // 规划操作
        // =================================================================
        public void BeginPlanning()
        {
            Match.BeginPlanning();
            MergeCardsGranted = 0;
            _towerSquads.Clear();
            LastEconomyCp = MechanicBus.CollectCp(Cfg, new List<BoardBuilding>(_byTile.Values));
            if (LastEconomyCp > 0) Match.AddCp(LastEconomyCp);
            _log.Add($"planning:{Match.PlanningIndex}:eco+{LastEconomyCp}");
        }

        /// <summary>本轮由 defense 卡立起来的塔（只读；BuildArmyPlan 与自检读它）。</summary>
        public IReadOnlyList<PlannedSquad> TowerSquads => _towerSquads;

        /// <summary>
        /// 打建造牌（token = 手牌实例标识；tile = **玩家点中的那一格**）。
        ///
        /// 2026-12-04 BATON_3 新契约（废除"按列自动填满"）：
        ///   ① tile 上是**同名同星、未满星**的建筑 → 叠打（轨道 1），不占新格子；
        ///   ② tile 是**任意已解锁空格** → 在该格新建对应建筑（当前牌星级）；
        ///   ③ tile=0 / 棋盘外 / 异名异星建筑 / 满星建筑 → 一律拒绝（不扣 CP、不丢牌）。
        /// 合法落点清单见 <see cref="GetValidBuildTargets"/>，界面高亮与 AI 选点都读它。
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
            if (tile <= 0) { _log.Add($"build:{token}=no_target"); return 0; }

            int cost = Match.CostOf(inst);
            if (Match.Cp < cost) { _log.Add($"build:{token}=no_cp"); return 0; }

            // ① 叠打：显式点到已有同星同名建筑上
            BoardBuilding existing = BuildingAt(tile);
            if (existing != null)
            {
                if (!MergePipeline.CanStack(Cfg, existing, card.Building, inst.Star))
                {
                    _log.Add($"build:{token}@{tile}=not_stackable({existing.DefId}★{existing.Star})");
                    return 0;
                }
                if (!Match.SpendCp(cost)) { _log.Add($"build:{token}=no_cp"); return 0; }
                Match.RemoveFromHand(inst);
                ConsumeAfterPlay(inst);
                existing.Stack += 1;
                _log.Add($"stack:{inst.DefId}@{tile}({existing.Stack}/{Math.Max(Cfg.MergeRequired - 1, 1)})");
                if (MergePipeline.StackCompletes(Cfg, existing))
                {
                    // 2 合 1：这张牌 + 格子里的同名同星建筑 → **原地立刻升星**，不返免费牌。
                    //
                    // 结算口径（2026-12-05 BATON_4，唯一一份）：
                    //   · 升星本身就是这张牌的收益 —— 再返一张「新星级」的免费牌 = 白送一座高星建筑，
                    //     而且会形成「2×N★ → 1×N+1★ + 1×免费 N+1★ → 再落一张 → 又 2×N+1★」的白嫖链；
                    //   · 因此 `MergeCardsGranted` 恒为 0；★2 牌的唯一来源是奖励池 / 后续牌堆扩展
                    //     （当前 12 张初始牌里没有 ★2 建造牌，实战最高只到 ★2 —— 这是内容缺口，不是规则缺口，
                    //      规则层「2★ + 2★ → 3★」由 Baton4Checks 用一张 ★2 牌直接验证）。
                    existing.Stack = 0;
                    existing.Star = Math.Min(existing.Star + 1, Cfg.MaxStar);
                    MergeUpgrades += 1;
                    SyncPlanBuilding(existing);
                    Emit("upgraded", tile, existing.DefId, existing.Star);
                    _log.Add($"merge(stack):{existing.DefId}@{tile}=★{existing.Star}");
                }
                RunMergePipeline();
                return tile;
            }

            if (!CanPlaceAt(tile))
            {
                _log.Add($"build:{token}@{tile}=blocked");
                return 0;
            }
            if (!Match.SpendCp(cost)) { _log.Add($"build:{token}=no_cp"); return 0; }

            Match.RemoveFromHand(inst);
            ConsumeAfterPlay(inst);

            var bb = new BoardBuilding
            {
                Tile = tile,
                DefId = card.Building,
                Star = Math.Clamp(inst.Star, 1, Cfg.MaxStar),
                Stack = 0,
                Source = "build",
            };
            _byTile[tile] = bb;
            Match.AddBuilding(tile, card.Building, bb.Star);
            _log.Add($"build:{card.Building}@{tile}★{bb.Star}{(inst.FreeThisTurn ? "(free)" : "")}");
            Emit("placed", tile, card.Building, bb.Star);
            RunMergePipeline();
            return tile;
        }

        private void ConsumeAfterPlay(CardInstance inst)
        {
            if (Cfg.Cards.TryGetValue(inst.DefId, out CardDef card) && card.Exhaust) Match.ToExhaust(inst);
            else if (card != null && card.IsPower) Match.ToPower(inst);
            else Match.ToDiscard(inst);
        }

        /// <summary>
        /// 连环合并（2 合 1）：反复跑 <see cref="MergePipeline.Plan"/> 直到没有可合的组。
        /// 每次合并腾空来源格、原位升星。**棋盘轨道当前恒返回 null**（见 <see cref="MergePipeline.Plan"/>），
        /// 所以这里只作为"若将来重新开启棋盘合并"的落点保留；返牌恒为 false。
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
                MergeUpgrades += 1;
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
                _log.Add($"merge(board):{target.DefId}@{ins.TargetTile}=★{target.Star}");
                if (ins.GrantFreeCard) GrantMergeCard(target.DefId, target.Star);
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

        /// <summary>
        /// **自检钩子**：直接把某一格的建筑改成指定星级（1..3）。
        /// 只给 `--check` 的"星级档位"断言用 —— 真玩法里星级只能靠三合一提。
        /// </summary>
        public bool SetBuildingStarForCheck(int tile, int star)
        {
            BoardBuilding b = BuildingAt(tile);
            if (b == null) return false;
            b.Star = Math.Clamp(star, 1, Cfg.MaxStar);
            SyncPlanBuilding(b);
            return true;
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
        /// 返回值同时带细分原因 `Reason` 与面向玩家的拒绝码 `Code`（<see cref="RejectCodes"/>）。
        /// </summary>
        public TargetCheck CheckTarget(string token, int tile)
        {
            TargetCheck check = CheckTargetCore(token, tile);
            check.Code = check.Ok
                ? RejectCodes.Ok
                : RejectCodes.Of(check.Reason,
                    string.Equals(check.Kind, CardKinds.Build, StringComparison.Ordinal),
                    string.Equals(check.Kind, CardKinds.Strategy, StringComparison.Ordinal));
            return check;
        }

        private TargetCheck CheckTargetCore(string token, int tile)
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

            // 建造牌 = 实体落子（2026-12-04 BATON_3）：**必须给出一格**。
            //   空格（已解锁）       → 新建；
            //   同名同星、未满星建筑 → 叠打；
            //   其余（tile=0 / 异名 / 异星 / 满星 / 未解锁）→ 拒绝。
            // 这一条优先于 data 里的 target_mode：即使老数据写成 none_global，也不许"空挥自动顺位"。
            // 例外：`any_building_tile` 是"只许点建筑"的探针/单体效果口径，仍走下面的 switch。
            if (card.Kind == CardKind.Build && check.Mode != CardTargetModes.AnyBuildingTile)
            {
                if (tile <= 0) { check.Reason = TargetReasons.NoTarget; return check; }
                BoardBuilding here = BuildingAt(tile);
                if (here != null)
                {
                    if (MergePipeline.CanStack(Cfg, here, card.Building, inst.Star))
                    {
                        check.Ok = true;
                        check.Reason = TargetReasons.Ok;
                    }
                    else if (string.Equals(here.DefId, card.Building, StringComparison.Ordinal) &&
                             here.Star >= Cfg.MaxStar)
                    {
                        // 同名同星、但已经 3★ —— 要给玩家一个明确的"已满星"，而不是含糊的"这格不行"。
                        check.Reason = TargetReasons.MaxStarReached;
                    }
                    else
                    {
                        check.Reason = TargetReasons.NotBuildingTile;
                    }
                    return check;
                }
                if (!CanPlaceAt(tile)) { check.Reason = TargetReasons.NotEmptyTile; return check; }
                check.Ok = true;
                check.Reason = TargetReasons.Ok;
                return check;
            }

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
                    if (CanPlaceAt(tile, inst.FreeThisTurn))
                    {
                        check.Ok = true;
                        check.Reason = TargetReasons.Ok;
                        return check;
                    }
                    check.Reason = TargetReasons.NotEmptyTile;
                    return check;

                case CardTargetModes.StrategyTile:
                    if (tile <= 0) { check.Reason = TargetReasons.NoTarget; return check; }
                    if (!IsStrategyCell(tile, card)) { check.Reason = TargetReasons.NotStrategyTile; return check; }
                    check.Ok = true;
                    return check;

                case CardTargetModes.FriendlyRecruitTile:
                    // 旧口径（按 grants 标签）：只为老数据保留报错通道，新卡一律走 strategy_tile。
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

        /// <summary>
        /// 这一格能不能接这张 attack/defense 卡（**三权分立第三权的唯一判定口**）：
        ///   ① 格子上有建筑；② 建筑的 tile_strategy == 卡面的 required_tile_strategy；
        ///   ③ 策略表里这条策略接受这张卡的类型，且允许产出它 spawn_entries 里的兵种。
        /// 任何一条不满足都判假 —— 兵营接不了 defense 卡、哨塔接不了 attack 卡，就是这个函数返回 false。
        /// </summary>
        public bool IsStrategyCell(int tile, CardDef card)
        {
            if (card == null || string.IsNullOrEmpty(card.RequiredTileStrategy)) return false;
            BoardBuilding b = BuildingAt(tile);
            if (b == null) return false;
            if (!Cfg.Buildings.TryGetValue(b.DefId, out BuildingDef def)) return false;
            if (!def.HasTileStrategy(card.RequiredTileStrategy)) return false;
            if (!Cfg.TileStrategyTable.TryGetValue(card.RequiredTileStrategy, out TileStrategyDef sdef)) return false;
            if (!sdef.CardTypes.Contains(card.CardType)) return false;
            for (int i = 0; i < card.SpawnEntries.Count; i++)
            {
                if (!Cfg.StrategyAllows(card.RequiredTileStrategy, card.SpawnEntries[i].UnitId)) return false;
            }
            return true;
        }

        /// <summary>
        /// 这张 attack/defense 牌**此刻**打出去会产出多少（HUD 卡面读数，与 PlayActivate 同一口径）：
        /// `yield` = 兵的人数 + 塔的座数；`cells` = 能接这张牌的地块数；`towers` = 其中的塔座数。
        /// </summary>
        public int PreviewYield(CardDef card, out int cells, out int towers)
        {
            cells = 0;
            towers = 0;
            if (card == null || !card.SpawnsEntities) return 0;
            var buffs = CellBuffs();
            int total = 0;
            foreach (BoardBuilding b in _byTile.Values)
            {
                if (!IsStrategyCell(b.Tile, card)) continue;
                cells += 1;
                CellBuff buff = buffs.TryGetValue(b.Tile, out CellBuff cb) ? cb : new CellBuff();
                for (int i = 0; i < card.SpawnEntries.Count; i++)
                {
                    SpawnEntry entry = card.SpawnEntries[i];
                    UnitDef unit = Units.Get(entry.UnitId);
                    if (unit == null || !unit.Enabled) continue;
                    bool isTower = unit.IsTower || unit.Static;
                    int men = Match.CountOf(entry.Count);
                    if (!isTower) men = Math.Max(men + buff.UnitsAdd, 1);
                    else towers += men;
                    total += men;
                }
            }
            return total;
        }

        /// <summary>旧口径（grants 标签 + trains）—— 只服务 friendly_recruit_tile 的兼容数据。</summary>
        public bool IsRecruitCell(int tile, CardDef card)
        {
            if (card == null) return false;
            BoardBuilding b = BuildingAt(tile);
            if (b == null) return false;
            if (!Cfg.Buildings.TryGetValue(b.DefId, out BuildingDef def)) return false;
            if (!def.HasGrant("recruit")) return false;
            for (int i = 0; i < card.SpawnEntries.Count; i++)
            {
                if (!def.Trains.Contains(card.SpawnEntries[i].UnitId)) return false;
            }
            return true;
        }

        /// <summary>非 attack/defense 牌的"有建筑"落点：建造牌要能叠打。</summary>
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
        /// 这是界面的唯一出牌入口；旧的 PlaceBuild / PlayActivate / PlayTactic 仍保留给推演与自检。
        /// </summary>
        public PlayResult PlayAt(string token, int tile)
        {
            var result = new PlayResult { Token = token ?? "" };
            TargetCheck check = CheckTarget(token, tile);
            result.Mode = check.Mode;
            result.CostCp = check.CostCp;
            result.Code = check.Ok ? RejectCodes.Ok : check.Code;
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
                case CardKind.Strategy:
                    result.Tile = tile;
                    result.Produced = PlayActivate(token, tile);
                    result.Towers = _lastTowers;
                    break;
                case CardKind.General:
                    result.Ok = PlayGeneralCard(token);
                    result.Tile = tile;
                    result.Reason = result.Ok ? TargetReasons.Ok : TargetReasons.NoCp;
                    result.Code = result.Ok ? RejectCodes.Ok : RejectCodes.InsufficientCp;
                    return result;
                default:
                    result.Reason = TargetReasons.Blocked;
                    result.Code = RejectCodes.CardUnplayable;
                    return result;
            }

            result.Ok = card.Kind == CardKind.Build
                ? result.Tile > 0
                : result.Produced > 0;
            result.Reason = result.Ok ? TargetReasons.Ok : TargetReasons.Blocked;
            result.Code = result.Ok
                ? RejectCodes.Ok
                : RejectCodes.Of(result.Reason, card.Kind == CardKind.Build, card.Kind == CardKind.Strategy);
            return result;
        }

        /// <summary>最近一次 PlayActivate 里塔的座数（PlayResult.Towers 用；只在同一线程内读）。</summary>
        private int _lastTowers;

        public bool PlayTactic(string token) => PlayGeneralCard(token);

        /// <summary>
        /// 通用牌的唯一打出入口（2026-12-03 三类卡）：
        ///   · `lifecycle=power`  —— 效果进 <see cref="PlanningMatch.PowerMods"/>（跨轮常驻），
        ///                           牌进常驻区，**不进弃牌堆 / 消耗堆 / 抽牌堆**；
        ///   · `lifecycle=normal` —— 效果进 <see cref="PlanningMatch.Mods"/>（只影响本轮），牌进弃牌堆。
        /// 两种情况都必须先扣 CP，再改状态（失败绝不改状态）。
        /// </summary>
        private bool PlayGeneralCard(string token)
        {
            CardInstance inst = Match.InstanceOf(token);
            if (inst == null) return false;
            if (!Cfg.Cards.TryGetValue(inst.DefId, out CardDef card) || card.Kind != CardKind.General) return false;
            if (!Cfg.Strategies.TryGetValue(card.Effect, out StrategyDef s))
            {
                _log.Add($"general:{card.Id}=no_effect({card.Effect})");
                return false;
            }
            int cost = Match.CostOf(inst);
            if (!Match.SpendCp(cost)) return false;
            Match.RemoveFromHand(inst);
            if (card.IsPower)
            {
                Match.PowerMods.Apply(s);
                Match.ToPower(inst);
                _log.Add($"power:{card.Effect}(×{Match.EffectiveTrainCountMult:0.##})");
            }
            else
            {
                Match.ToDiscard(inst);
                Match.Mods.Apply(s);
                _log.Add($"general:{card.Effect}");
            }
            return true;
        }

        /// <summary>
        /// **attack / defense 卡的唯一激活口**（三权分立的两权在这里交汇）：
        ///   ① 目标格 = 拖到的那一格，或（tile=0 时）所有**带匹配 tile_strategy** 的格子；
        ///   ② 每格按卡面 `spawn_entries` 逐条产出；**星级一律继承落点建筑**（1★→1★、2★→2★、3★→3★）；
        ///   ③ 非塔单位吃本格「粮食充足」层数（每层 +1 人）；**塔不吃**（defense 卡只按卡面座数立塔）；
        ///   ④ 远程单位吃本格「视野提升」层数（射程 += 层数×100），写进 PlannedSquad；
        ///   ⑤ 塔进 <see cref="_towerSquads"/>（本轮战场实体），兵进 Match.Army。
        /// 返回产出人数 + 塔座数（表现层用来打"召唤 x 名 / 立 x 座"）。
        /// </summary>
        public int PlayActivate(string token, int tile = 0, List<PlannedSquad> produced = null)
        {
            _lastTowers = 0;
            CardInstance inst = Match.InstanceOf(token);
            if (inst == null) { _log.Add($"activate:{token}=not_in_hand"); return 0; }
            if (!Cfg.Cards.TryGetValue(inst.DefId, out CardDef card) || !card.SpawnsEntities)
            {
                _log.Add($"activate:{token}=not_spawn_card");
                return 0;
            }
            int cost = Match.CostOf(inst);
            if (Match.Cp < cost) { _log.Add($"activate:{token}=no_cp"); return 0; }

            var targets = new List<int>();
            if (tile > 0)
            {
                // 指向模式：只对这一格生效（拖到不匹配的地块必须落空，绝不"顺手"打到别处）。
                if (IsStrategyCell(tile, card)) targets.Add(tile);
            }
            else
            {
                foreach (BoardBuilding b in _byTile.Values)
                {
                    if (!Cfg.Buildings.TryGetValue(b.DefId, out BuildingDef def)) continue;
                    if (!def.HasTileStrategy(card.RequiredTileStrategy)) continue;
                    targets.Add(b.Tile);
                }
                targets.Sort((a, b) => Arena.OrderOf(a).CompareTo(Arena.OrderOf(b)));
            }
            if (targets.Count == 0) { _log.Add($"activate:{token}=no_cell"); return 0; }

            if (!Match.SpendCp(cost)) { _log.Add($"activate:{token}=no_cp"); return 0; }
            Match.RemoveFromHand(inst);
            ConsumeAfterPlay(inst);

            var buffs = CellBuffs();
            int total = 0;
            foreach (int cell in targets)
            {
                BoardBuilding b = BuildingAt(cell);
                if (b == null) continue;
                CellBuff buff = buffs.TryGetValue(cell, out CellBuff cb) ? cb : new CellBuff();
                int star = Math.Clamp(b.Star, 1, Cfg.MaxStar);   // 三权分立：星级只由建筑决定
                for (int i = 0; i < card.SpawnEntries.Count; i++)
                {
                    SpawnEntry entry = card.SpawnEntries[i];
                    UnitDef unit = Units.Get(entry.UnitId);
                    if (unit == null || !unit.Enabled)
                    {
                        _log.Add($"activate:{token}=unit_missing({entry.UnitId})");
                        continue;
                    }
                    bool isTower = unit.IsTower || unit.Static;
                    // 塔：只按卡面座数；兵：卡面人数 + 粮食层数。
                    int men = Match.CountOf(entry.Count);
                    if (!isTower) men = Math.Max(men + buff.UnitsAdd, 1);
                    double rangeAdd = unit.Projectile ? buff.RangeAdd : 0.0;

                    var squad = new PlannedSquad
                    {
                        UnitId = unit.Id,
                        Star = star,
                        SourceBuilding = b.DefId,
                        SourcePlot = cell,
                        SourceTile = cell,
                        Units = men,
                        RangeAdd = rangeAdd,
                        UnitsAdd = isTower ? 0 : buff.UnitsAdd,
                        IsTower = isTower,
                    };
                    if (isTower)
                    {
                        _towerSquads.Add(squad);
                        _lastTowers += men;
                        _log.Add($"tower:{unit.Id}@{cell}×{men}★{star}({b.DefId})");
                    }
                    else
                    {
                        Match.Army.Add(squad);
                        _log.Add($"spawn:{unit.Id}@{cell}×{men}★{star}({b.DefId})" +
                                 (buff.UnitsAdd > 0 ? $"({buff.Describe()})" : "") +
                                 (rangeAdd > 0.0 ? $"+{rangeAdd:0}射程" : ""));
                    }
                    produced?.Add(squad);
                    total += men;
                }
            }
            _log.Add($"activate:{card.Id}→{total}");
            return total;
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

            // 防御塔：**只认本轮 defense 卡立起来的那些**（2026-12-02）。
            // 棋盘上的哨塔建筑本身不再每轮白送塔 —— 想有塔就得打 defense 卡。
            for (int i = 0; i < _towerSquads.Count; i++)
            {
                PlannedSquad sq = _towerSquads[i];
                plan.Towers.Add(new ArmyUnit
                {
                    UnitId = sq.UnitId,
                    Star = Math.Max(sq.Star, 1),
                    Count = Math.Max(sq.Units, 1),
                    SourceBuilding = sq.SourceBuilding,
                    SourceTile = sq.SourceTile,
                });
            }

            MechanicBus.ApplyPlanningEnd(Cfg, Arena, new List<BoardBuilding>(_byTile.Values), plan.Modifiers);
            return plan;
        }

        /// <summary>
        /// 手牌里"在这个棋盘上一格都打不出去"的张数（**不含"CP 不够"** —— 那是经济问题，不是死牌）。
        /// 口径：attack/defense 卡没有任何匹配 tile_strategy 的格子；建造牌既没有顺位空格、也没有可叠打目标。
        /// 推演报告里的"第 1~2 轮死手牌率"就读它（建设出牌顺序正确时应当为 0）。
        /// </summary>
        public int CountBrickHand()
        {
            int n = 0;
            foreach (CardInstance inst in Match.Hand)
            {
                if (!Cfg.Cards.TryGetValue(inst.DefId, out CardDef card)) continue;
                if (card.SpawnsEntities)
                {
                    PreviewYield(card, out int cells, out int _);
                    if (cells <= 0) n += 1;
                    continue;
                }
                if (card.Kind == CardKind.Build)
                {
                    // 新契约：有空格就能建、有同名同星未满建筑就能叠；两者都没有才是死牌。
                    if (!GetValidBuildTargets(inst).Any) n += 1;
                }
            }
            return n;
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
