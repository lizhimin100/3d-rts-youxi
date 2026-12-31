using System;
using System.Collections.Generic;
using Vec2 = System.Numerics.Vector2;

namespace WarIsland.Model
{
    public sealed record ProductionRow(PlannedSquad Squad, string Source, int Pass, int Vigor);

    public sealed class ProductionPreview
    {
        public bool Valid;
        public bool Complete;
        public int Tile;
        public string Building = "";
        /// <summary>来源建筑实例身份（0 = 空格 / 无建筑）。</summary>
        public int SourceBuildingId;
        /// <summary>发动建筑本轮剩余行动（预览只读，不扣）。</summary>
        public int ActionsLeft;
        public int ActionsMax;
        /// <summary>建筑还有行动可发动（无建筑 = true，交给其它原因判定）。</summary>
        public bool ActionOk = true;
        /// <summary>预览被拒时的细分原因（ok = 可执行）。</summary>
        public string Reason = "ok";
        public readonly List<ProductionRow> Rows = new();
    }

    /// <summary>建筑操作种类（预览与执行的唯一枚举表）。</summary>
    public static class BuildingOpKinds
    {
        public const string Move = "move";
        public const string Swap = "swap";
        public const string Merge = "merge";
    }

    /// <summary>建筑操作细分原因（界面按它选提示，不重推规则）。</summary>
    public static class BuildingOpReasons
    {
        public const string Ok = "ok";
        public const string NotPlanning = "not_planning";
        /// <summary>源格没有建筑。</summary>
        public const string NoSource = "no_source";
        /// <summary>目标格不存在 / 未激活。</summary>
        public const string NoTarget = "no_target";
        /// <summary>拖回原格 = 取消，不是失败。</summary>
        public const string SameTile = "same_tile";
        /// <summary>预览时的来源实例已经不是现在这一座。</summary>
        public const string StaleSource = "stale_source";
        /// <summary>预览时的目标实例已经不是现在这一座。</summary>
        public const string StaleTarget = "stale_target";
        /// <summary>来源建筑本轮没有行动。</summary>
        public const string NoAction = "no_action";
        /// <summary>交换目标的行动不足（整体失败，绝不只动一方）。</summary>
        public const string TargetNoAction = "target_no_action";
        /// <summary>同名合并的目标已满星（禁止合并，也不会偷偷转成交换）。</summary>
        public const string MaxStar = "max_star";
    }

    /// <summary>
    /// 建筑操作预览（移动 / 交换 / 同名合并）。**纯只读**：不碰棋盘、CP、手牌、行动、支援、部队、事件与随机。
    /// 界面拿它画目标高亮 / 结果星级 / 损失提示；正式执行重新核实，不盲信缓存。
    /// </summary>
    public sealed class BuildingOpPreview
    {
        public bool Valid;
        public string Op = "";
        public string Reason = BuildingOpReasons.Ok;
        public int FromTile;
        public int ToTile;
        /// <summary>来源建筑实例身份（预览时的真值；执行时回传它防过期）。</summary>
        public int FromId;
        /// <summary>目标建筑实例身份（空格 = 0）。</summary>
        public int ToId;
        public string FromDefId = "";
        public string ToDefId = "";
        public int FromStar;
        public int ToStar;
        /// <summary>操作后目标格建筑的星级（移动 = 0；交换 = 原目标星级；合并 = 合并结果）。</summary>
        public int ToStarAfter;
        /// <summary>合并后来源建筑退出棋盘（0 行动）。</summary>
        public int FromActions;
        public int ToActions;
        public int FromActionsAfter;
        public int ToActionsAfter;
        /// <summary>2★+2★ → 3★：星级相加超过上限，明确提示损失 1★ 投入。</summary>
        public bool LosesStar;
        /// <summary>
        /// CAMP_REFORGE_05B：操作后在候选位置上**受影响建筑的支援关系**（纯只读推演）。
        /// 拖动支援建筑时界面据此显示"移动后会支援哪座建筑 / 现在无合法目标"；
        /// 取消或变更候选格时重新求值，不改棋盘、不累计。
        /// </summary>
        public readonly List<SupportLink> SupportOut = new List<SupportLink>();
        /// <summary>被操作建筑是否带「同排紧邻」支援策略（无 SupportOut 时界面提示"当前无合法目标"）。</summary>
        public bool SupportCapable;

        public string Line() =>
            $"{(Valid ? "OK" : "NO")} {Op}@{FromTile}->{ToTile} reason={Reason} " +
            $"from#{FromId}★{FromStar}(a{FromActions}) to#{ToId}★{ToStar}(a{ToActions}) " +
            $"→★{ToStarAfter}" + (LosesStar ? " lose_star=1" : "");
    }

    /// <summary>建筑操作正式执行结果（失败 = 完整状态一致，零半完成）。</summary>
    public sealed class BuildingOpResult
    {
        public bool Ok;
        public string Op = "";
        public string Reason = BuildingOpReasons.Ok;
        public int FromTile;
        public int ToTile;
        public int FromId;
        public int ToId;
        /// <summary>操作后目标格建筑星级（移动 = 移动过来的星级；交换 = 原来源星级）。</summary>
        public int Star;
        public int ActionsLeft;

        public string Line() =>
            $"{(Ok ? "OK" : "NO")} {Op}@{FromTile}->{ToTile} reason={Reason} star={Star} actions={ActionsLeft}";
    }

    /// <summary>布局卡上的一个开局槽位（tile = 战术格，star = 开局星级）。</summary>
    /// <summary>BATON_09A D5：同名合并目标的预览（含 2★+2★→3★ 损失 1★ 警示）。</summary>
    public sealed class BuildingMergeTarget
    {
        public int Tile;
        public int StarAfter;
        public bool LosesStar;
    }

    /// <summary>BATON_09A D5：选中一座建筑后的全部合法目标（一次算好，界面只画不重推）。</summary>
    public sealed class BuildingSelectionTargets
    {
        public bool Valid;
        public bool HasAction;
        public int FromTile;
        public int ActionsLeft;
        public int Star;
        public string DefId = "";
        public readonly List<int> Moves = new List<int>();
        public readonly List<int> Swaps = new List<int>();
        public readonly List<BuildingMergeTarget> Merges = new List<BuildingMergeTarget>();
        public readonly List<int> Active = new List<int>();
        public readonly List<int> Overlap = new List<int>();

        public bool HasAnyTarget => Moves.Count > 0 || Swaps.Count > 0 || Merges.Count > 0 || Active.Count > 0;
    }

    /// <summary>BATON_09A D4：建筑主动行动执行结果。</summary>
    public sealed class BuildingActiveResult
    {
        public bool Ok;
        public string Reason = "ok";
        public int FromTile;
        public int ToTile;
        public string ActionId = "";
        public string StrategyId = "";
        public int GrantedInstanceId;
        public int ActionsLeft;
        public string Line() =>
            $"active:{ActionId}@{FromTile}->{ToTile}:{(Ok ? "ok" : Reason)} strat={StrategyId} inst={GrantedInstanceId} act={ActionsLeft}";
    }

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
        /// <summary>空格：新建对应建筑（1★）。</summary>
        public readonly List<int> Empty = new List<int>();
        /// <summary>同名 1★ / 2★ 建筑：直接星级相加升星（建筑实例与剩余行动数保持不变）。</summary>
        public readonly List<int> Stack = new List<int>();
        /// <summary>BATON_08：同名 3★ 建筑：本轮该建筑行动次数 +1（可叠加）。</summary>
        public readonly List<int> Empower = new List<int>();

        public bool Any => Empty.Count > 0 || Stack.Count > 0 || Empower.Count > 0;

        public string Describe() => $"empty={Empty.Count} stack={Stack.Count} empower={Empower.Count}";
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

        /// <summary>
        /// 局级卡牌效果接收端（BATON_12）：CampaignSession / EnemyCampaign 各注入一份。
        /// null = 纯棋盘自检（self/enemy 状态与扣血会被记成 skipped，不崩）。
        /// </summary>
        public ICardEffectSink Sink { get; set; }

        /// <summary>最近一次通用牌打出的原子效果日志（HUD/自检读）。</summary>
        public readonly List<string> LastCardEffectLog = new List<string>();

        /// <summary>tile → 建筑（唯一的建筑位置表；Plot 直接等于 tile，不再有第二套编号）。</summary>
        private readonly Dictionary<int, BoardBuilding> _byTile = new Dictionary<int, BoardBuilding>();
        /// <summary>建筑实例身份发号器（移动/交换/合并都不改身份）。</summary>
        private int _nextBuildingId = 1;
        /// <summary>本轮由 defense 卡产出的塔（每轮清空；塔不再从棋盘被动投射）。</summary>
        private readonly List<PlannedSquad> _towerSquads = new List<PlannedSquad>();
        private readonly List<string> _log = new List<string>();
        private readonly List<BoardEvent> _events = new List<BoardEvent>();

        /// <summary>CAMP_REFORGE_02：远征级蓝图拥有与装配（跨遭遇保留；由 RunState 或新远征默认状态提供）。</summary>
        public ExpeditionBlueprints Blueprints { get; private set; }
        /// <summary>本轮各已装配蓝图的剩余使用次数（按蓝图身份记账；BeginPlanning 重置为默认次数）。</summary>
        private readonly Dictionary<string, int> _blueprintUsesLeft = new Dictionary<string, int>(StringComparer.Ordinal);
        /// <summary>当前是否处于规划阶段（BeginPlanning 置真 / EndPlanning 置假）。</summary>
        private bool _planningActive;
        /// <summary>BATON_09A D2：持久地块级策略容器（新遭遇随新 BoardSession 创建而重置；跨规划轮保留；建筑移动/合并/升星不动它）。</summary>
        private readonly TileStrategyContainer _tileStrategies = new TileStrategyContainer();
        public TileStrategyContainer TileStrategyStore => _tileStrategies;
        /// <summary>D3：本轮已执行的正式征募次数（BeginPlanning 归零；仅真实产出的征募结算计入，回响 2 次计 2）。</summary>
        public int FormalRecruitsThisRound { get; private set; }
        /// <summary>D3：本轮已执行的正式工事次数（BeginPlanning 归零；不影响征募类首次/次数策略）。</summary>
        public int FormalFortifiesThisRound { get; private set; }
        /// <summary>最近一次 BeginPlanning 第 3 步重算合并策略的格数（探针只读）。</summary>
        public int LastMergedRecomputeCount { get; private set; }

        public int PlanningIndex => Match.PlanningIndex;
        /// <summary>当前是否处于规划阶段（BeginPlanning 置真 / EndPlanning 置假；蓝图与建筑操作的门禁）。</summary>
        public bool PlanningActive => _planningActive;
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

        private BoardSession(PlanningConfig cfg, UnitCatalog units, BoardArena arena, int seed,
            IReadOnlyList<DeckCardSpec> deck = null)
        {
            Cfg = cfg ?? throw new ArgumentNullException(nameof(cfg));
            Units = units ?? throw new ArgumentNullException(nameof(units));
            Arena = arena ?? throw new ArgumentNullException(nameof(arena));
            Match = new PlanningMatch(cfg, units, seed, deck);
            // BATON_08：独立蓝图系统退役 —— 活动棋盘不再装配 / 读取任何蓝图状态。
            Blueprints = null;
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
            List<string> notes,
            IReadOnlyList<DeckCardSpec> deck = null)
        {
            var arena = BoardArena.FromShell(shell, layout, notes);
            var session = new BoardSession(cfg, units, arena, seed, deck);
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

                var bb = NewBoardBuilding(tile, def.Id, Math.Clamp(sb.Star, 1, Cfg.MaxStar), "layout");
                _byTile[tile] = bb;
                Match.AddBuilding(tile, def.Id, bb.Star);
                _log.Add($"layout:{def.Id}@({sb.Col},{sb.Row})tile{tile}★{bb.Star}");
            }
        }

        /// <summary>
        /// 新建一座棋盘建筑（**唯一构造口**）：分配稳定实例身份 + 当轮 1 次行动。
        /// 移动/交换/合并只改 Tile 或移除对象，绝不重新分配身份。
        /// </summary>
        private BoardBuilding NewBoardBuilding(int tile, string defId, int star, string source)
        {
            return new BoardBuilding
            {
                Id = _nextBuildingId++,
                Tile = tile,
                DefId = defId,
                Star = star,
                Stack = 0,
                Source = source,
                ActionsLeft = BoardBuilding.ActionsPerRoundDefault,
                ActionsMax = BoardBuilding.ActionsPerRoundDefault,
            };
        }

        /// <summary>每轮开始：所有建筑恢复**默认 1 次**行动（不跨轮积累）。</summary>
        private void ResetBuildingActions()
        {
            foreach (BoardBuilding b in _byTile.Values)
            {
                if (b == null) continue;
                b.ActionsMax = BoardBuilding.ActionsPerRoundDefault;
                b.ActionsLeft = b.ActionsMax;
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
            var empower = new List<int>();
            foreach (BoardBuilding b in _byTile.Values)
            {
                if (!string.Equals(b.DefId, buildingDefId, StringComparison.Ordinal)) continue;
                // BATON_09 / BATON_08：同名 3★ → +1 行动；同名 1★/2★ → 星级相加。
                if (b.Star >= Cfg.MaxStar)
                {
                    empower.Add(b.Tile);
                    continue;
                }
                if (!MergePipeline.CanUpgrade(Cfg, b, buildingDefId, useStar)) continue;
                stacks.Add(b.Tile);
            }
            stacks.Sort((a, b) => Arena.OrderOf(a).CompareTo(Arena.OrderOf(b)));
            empower.Sort((a, b) => Arena.OrderOf(a).CompareTo(Arena.OrderOf(b)));
            targets.Stack.AddRange(stacks);
            targets.Empower.AddRange(empower);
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

        /// <summary>当前棋盘每格的策略加成账本（建筑绑定 + 地块绑定唯一合并口；征募与 HUD 都读这一份）。</summary>
        public Dictionary<int, CellBuff> CellBuffs(string trigger = TriggerBus.OnRecruit)
        {
            return TriggerBus.Evaluate(Cfg, Arena, new List<BoardBuilding>(_byTile.Values), trigger,
                _tileStrategies.All(Arena), FormalRecruitsThisRound);
        }

        public CellBuff BuffAt(int tile, string trigger = TriggerBus.OnRecruit)
        {
            var map = CellBuffs(trigger);
            return map.TryGetValue(tile, out CellBuff buff) ? buff : new CellBuff();
        }

        /// <summary>往某格放入一个持久地块策略实例（无上限、同名独立并存；参数非法则拒绝并返回 null）。</summary>
        public TileStrategyInstance AddTileStrategy(int tile, string strategyId, int star = 1,
            int? turnsRemaining = null, int? usesRemaining = null, string source = "card",
            string sourceBuilding = "", int targetTile = 0, string labelOverride = "")
        {
            if (tile <= 0 || !Arena.IsActive(tile)) return null;
            if (string.IsNullOrEmpty(strategyId) || !Cfg.TileStrategyTable.ContainsKey(strategyId)) return null;
            if (turnsRemaining.HasValue && turnsRemaining.Value < 1) return null;
            if (usesRemaining.HasValue && usesRemaining.Value < 1) return null;
            var inst = new TileStrategyInstance
            {
                Tile = tile,
                StrategyId = strategyId,
                Star = Math.Clamp(star, 1, Cfg.MaxStar),
                TurnsRemaining = turnsRemaining,
                UsesRemaining = usesRemaining,
                Source = string.IsNullOrEmpty(source) ? "card" : source,
                SourceBuilding = sourceBuilding ?? "",
                TargetTile = targetTile,
                LabelOverride = labelOverride ?? "",
            };
            _tileStrategies.Add(inst);
            _log.Add($"tile_strategy:+{strategyId}@{tile}#{inst.InstanceId}★{inst.Star}turns={(turnsRemaining.HasValue ? turnsRemaining.Value.ToString() : "inf")}uses={(usesRemaining.HasValue ? usesRemaining.Value.ToString() : "inf")}({inst.Source})");
            return inst;
        }

        public bool RemoveTileStrategy(int instanceId)
        {
            TileStrategyInstance old = _tileStrategies.Find(instanceId);
            bool ok = _tileStrategies.RemoveInstance(instanceId);
            if (ok && old != null)
                _log.Add($"tile_strategy:-{old.StrategyId}@{old.Tile}#{instanceId}(removed)");
            return ok;
        }

        public List<TileStrategyInstance> TileStrategiesAt(int tile) => _tileStrategies.At(tile);
        public List<TileStrategyInstance> AllTileStrategies() => _tileStrategies.All(Arena);

        /// <summary>
        /// D5 / D2：某格「当前生效策略」的统一合并视图（建筑绑定 + 地块绑定）——
        /// 图标墙、悬停策略列表、BattleLab PublicState 唯一读它。
        /// 顺序：建筑自身主动策略 → 建筑宿主被动（如【伐木】）→ 被动授予的主动资格（如【工事】）→ 地块绑定实例（每实例一条）。
        /// 建筑自身的【工事】与覆盖它的【工事】资格合并为一条（取最高有效档），保证伐木场自身悬停只显示干净的【伐木】+【工事】。
        /// </summary>
        public List<TileStrategyView> TileStrategyViews(int tile)
        {
            var result = new List<TileStrategyView>();
            if (tile <= 0 || !Arena.IsActive(tile)) return result;
            var listedNonTile = new HashSet<string>(StringComparer.Ordinal);
            BoardBuilding b = BuildingAt(tile);
            var allInst = _tileStrategies.All(Arena);
            _ = allInst;

            if (b != null && Cfg.Buildings.TryGetValue(b.DefId, out BuildingDef def))
            {
                // 1) 建筑自身主动策略
                for (int i = 0; i < def.ActiveStrategies.Count; i++)
                {
                    string sid = def.ActiveStrategies[i];
                    if (!listedNonTile.Add(sid)) continue;
                    Cfg.TileStrategyTable.TryGetValue(sid, out TileStrategyDef sdef);
                    int cnt = sid == TileStrategies.Fortify ? Math.Clamp(b.Star, 1, Cfg.MaxStar) : 0;
                    StrategyCapabilityGrant bg = BuffAt(tile).BestGrant(sid);
                    if (bg != null && bg.Count > cnt) cnt = bg.Count;
                    result.Add(new TileStrategyView
                    {
                        StrategyId = sid,
                        Label = sdef != null ? sdef.Label : sid,
                        Kind = "building_active",
                        SourceKind = "building",
                        Tile = tile,
                        SourceTile = b.Tile,
                        SourceBuilding = b.DefId,
                        SourceBuildingId = b.Id,
                        Star = Math.Clamp(b.Star, 1, Cfg.MaxStar),
                        Count = cnt,
                        IsActive = true,
                        Ready = true,
                        IconUnitId = sdef != null ? sdef.DisplayUnit : "",
                    });
                }

                // 2) 建筑宿主被动（【伐木】/【粮食给养】/【精钢锻造】/【指挥所】等）
                for (int i = 0; i < def.Strategies.Count; i++)
                {
                    string sid = def.Strategies[i];
                    if (!Cfg.TileStrategyTable.TryGetValue(sid, out TileStrategyDef sdef) || !sdef.IsPassive) continue;
                    if (!listedNonTile.Add(sid)) continue;
                    result.Add(new TileStrategyView
                    {
                        StrategyId = sid,
                        Label = sdef.Label,
                        Kind = "building_passive",
                        SourceKind = "building",
                        Tile = tile,
                        SourceTile = b.Tile,
                        SourceBuilding = b.DefId,
                        SourceBuildingId = b.Id,
                        Star = Math.Clamp(b.Star, 1, Cfg.MaxStar),
                        IsActive = false,
                        FirstPerRound = sdef.FirstPerRound,
                        Ready = !(sdef.FirstPerRound && FormalRecruitsThisRound > 0),
                        IconUnitId = sdef.DisplayUnit,
                    });
                }
            }

            // 3) 授予的主动资格（仅建筑被动来源 TileInstanceId==0；地块绑定来源在第 4 步按实例逐条列）
            CellBuff buff = BuffAt(tile);
            for (int i = 0; i < buff.CapabilityGrants.Count; i++)
            {
                StrategyCapabilityGrant g = buff.CapabilityGrants[i];
                if (g == null || g.TileInstanceId != 0) continue;
                if (listedNonTile.Contains(g.Capability)) continue;
                StrategyCapabilityGrant best = buff.BestGrant(g.Capability);
                if (best == null) continue;
                if (!listedNonTile.Add(g.Capability)) continue;
                Cfg.TileStrategyTable.TryGetValue(g.Capability, out TileStrategyDef sdef);
                result.Add(new TileStrategyView
                {
                    StrategyId = g.Capability,
                    Label = sdef != null && !string.IsNullOrEmpty(sdef.Label) ? sdef.Label : g.Capability,
                    Kind = "granted",
                    SourceKind = "building",
                    Tile = tile,
                    SourceTile = best.SourceTile,
                    SourceBuilding = best.SourceBuilding,
                    SourceBuildingId = best.SourceBuildingId,
                    Star = best.SourceStar,
                    Count = best.Count,
                    IsActive = true,
                    Ready = true,
                    IconUnitId = string.IsNullOrEmpty(best.UnitId) ? (sdef != null ? sdef.DisplayUnit : "") : best.UnitId,
                });
            }

            // 4) 地块绑定实例（同名/重复作为独立实例各列一条，各自带剩余轮数与次数）
            List<TileStrategyInstance> local = _tileStrategies.At(tile);
            for (int i = 0; i < local.Count; i++)
            {
                TileStrategyInstance inst = local[i];
                if (!inst.Alive) continue;
                if (!Cfg.TileStrategyTable.TryGetValue(inst.StrategyId, out TileStrategyDef sdef)) continue;
                bool isCapGrant = sdef.IsPassive && HasOp(sdef, StrategyOps.GrantCapability, inst.Star);
                result.Add(new TileStrategyView
                {
                    StrategyId = inst.StrategyId,
                    Label = string.IsNullOrEmpty(inst.LabelOverride) ? sdef.Label : inst.LabelOverride,
                    Kind = "tile_bound",
                    SourceKind = "tile",
                    Tile = tile,
                    SourceTile = inst.Tile,
                    SourceBuilding = inst.SourceBuilding,
                    InstanceId = inst.InstanceId,
                    Star = inst.Star,
                    Count = sdef.IsActive ? inst.Star : (isCapGrant ? inst.Star : 0),
                    IsActive = sdef.IsActive,
                    FirstPerRound = sdef.FirstPerRound,
                    Ready = !(sdef.FirstPerRound && FormalRecruitsThisRound > 0) &&
                            (inst.UsesRemaining == null || inst.UsesRemaining.Value > 0),
                    TurnsRemaining = inst.TurnsRemaining,
                    UsesRemaining = inst.UsesRemaining,
                    TargetTile = inst.TargetTile,
                    IconUnitId = string.IsNullOrEmpty(sdef.DisplayUnit) && isCapGrant ? FirstGrantUnit(sdef, inst.Star) : sdef.DisplayUnit,
                });
            }
            return result;
        }

        private static bool HasOp(TileStrategyDef sdef, string op, int star)
        {
            if (sdef == null) return false;
            IReadOnlyList<StrategyEffect> effects = sdef.EffectsOf(star);
            for (int i = 0; i < effects.Count; i++) if (effects[i].Op == op) return true;
            return false;
        }

        private static string FirstGrantUnit(TileStrategyDef sdef, int star)
        {
            if (sdef == null) return "";
            IReadOnlyList<StrategyEffect> effects = sdef.EffectsOf(star);
            for (int i = 0; i < effects.Count; i++)
                if (effects[i].Op == StrategyOps.GrantCapability && !string.IsNullOrEmpty(effects[i].UnitId))
                    return effects[i].UnitId;
            return "";
        }

        /// <summary>
        /// D5 悬停「计算后的生产结果预览」：按当前棋盘与本轮计数（含首征就绪与已消耗次数）推演在 `tile` 执行
        /// `command`（recruit / fortify）会产出的军团/塔列表。纯只读，不要求手牌里有这张牌，不扣任何状态。
        /// </summary>
        public List<PlannedSquad> PreviewCommandRows(int tile, string command)
        {
            var list = new List<PlannedSquad>();
            BoardBuilding b = BuildingAt(tile);
            if (b == null || string.IsNullOrEmpty(command)) return list;
            if (!Cfg.TileStrategyTable.TryGetValue(command, out TileStrategyDef sdef) || !sdef.IsActive) return list;
            var synthetic = new CardDef
            {
                Id = "__hover_" + command,
                CardType = CardKinds.Strategy,
                Kind = CardKind.Strategy,
                RequiredTileStrategy = command,
                Production = new CardProductionDef { Present = true, Mode = ProductionModes.Base },
            };
            if (!IsStrategyCell(tile, synthetic)) return list;
            var inst = new CardInstance { DefId = synthetic.Id, Star = 1 };
            ResolveProduction(inst, synthetic, new List<int> { tile }, row => list.Add(row.Squad), null);
            return list;
        }

        // -----------------------------------------------------------------
        // D4 主动建筑行动（消耗本建筑 1 次行动，授予目标格一个地块策略）
        // -----------------------------------------------------------------
        private List<int> ResolveActiveActionTargets(BuildingActiveActionDef aa, int fromTile)
        {
            var set = new HashSet<int>();
            var result = new List<int>();
            if (aa == null || fromTile <= 0 || !Arena.IsActive(fromTile)) return result;
            if (!Cfg.TileStrategyTable.ContainsKey(aa.StrategyId)) return result;
            string cap = aa.TargetCapability;
            if (aa.TargetScope == StrategyScopes.TargetedTile)
            {
                foreach (TacticalTile t in Arena.Tiles)
                {
                    if (t == null || !Arena.IsActive(t.Index)) continue;
                    if (!string.IsNullOrEmpty(cap))
                    {
                        BoardBuilding tb = BuildingAt(t.Index);
                        if (tb == null || !Cfg.Buildings.TryGetValue(tb.DefId, out BuildingDef bd) || !bd.HasCapability(cap))
                            continue;
                    }
                    if (set.Add(t.Index)) result.Add(t.Index);
                }
            }
            else
            {
                var pseudo = new TileStrategyDef
                {
                    TargetScope = aa.TargetScope,
                    TargetCapability = cap,
                };
                List<int> cells = TriggerBus.ResolveTargets(Cfg, Arena, new List<BoardBuilding>(_byTile.Values), fromTile, pseudo, 0);
                foreach (int c in cells) if (set.Add(c)) result.Add(c);
            }
            result.Sort((a, b) => Arena.OrderOf(a).CompareTo(Arena.OrderOf(b)));
            return result;
        }

        /// <summary>某建筑本轮当前可发动主动行动的所有合法目标格（去重、按棋盘序；非规划期/0 行动恒空）。</summary>
        public List<int> GetValidActiveTargets(int fromTile)
        {
            var merged = new HashSet<int>();
            var result = new List<int>();
            if (!_planningActive) return result;
            BoardBuilding b = BuildingAt(fromTile);
            if (b == null || b.ActionsLeft <= 0) return result;
            if (!Cfg.Buildings.TryGetValue(b.DefId, out BuildingDef def) || def.ActiveActions.Count == 0) return result;
            for (int i = 0; i < def.ActiveActions.Count; i++)
            {
                foreach (int t in ResolveActiveActionTargets(def.ActiveActions[i], fromTile))
                    if (merged.Add(t)) result.Add(t);
            }
            result.Sort((a, b2) => Arena.OrderOf(a).CompareTo(Arena.OrderOf(b2)));
            return result;
        }

        /// <summary>
        /// 正式执行一次建筑主动行动：先完整校验（规划期 / 建筑存在 / ≥1 行动 / 目标在合法清单内），
        /// 成功后写入地块策略实例并消耗发动建筑 1 次行动。失败 = 零副作用。
        /// </summary>
        public BuildingActiveResult ExecuteBuildingActive(int fromTile, int toTile, string actionId = "")
        {
            var r = new BuildingActiveResult { FromTile = fromTile, ToTile = toTile, ActionsLeft = ActionsLeftAt(fromTile) };
            if (!_planningActive) { r.Reason = BuildingOpReasons.NotPlanning; return r; }
            BoardBuilding b = BuildingAt(fromTile);
            if (b == null) { r.Reason = BuildingOpReasons.NoSource; return r; }
            if (b.ActionsLeft <= 0) { r.Reason = BuildingOpReasons.NoAction; return r; }
            if (!Cfg.Buildings.TryGetValue(b.DefId, out BuildingDef def) || def.ActiveActions.Count == 0)
            {
                r.Reason = "no_active_action";
                return r;
            }

            BuildingActiveActionDef chosen = null;
            for (int i = 0; i < def.ActiveActions.Count; i++)
            {
                BuildingActiveActionDef aa = def.ActiveActions[i];
                if (!string.IsNullOrEmpty(actionId) && !string.Equals(aa.Id, actionId, StringComparison.Ordinal)) continue;
                if (ResolveActiveActionTargets(aa, fromTile).Contains(toTile)) { chosen = aa; break; }
            }
            if (chosen == null)
            {
                r.Reason = "invalid_target";
                _log.Add($"building_active:{fromTile}->{toTile}=invalid_target");
                return r;
            }

            int star = chosen.GrantStar > 0 ? Math.Clamp(chosen.GrantStar, 1, Cfg.MaxStar) : Math.Clamp(b.Star, 1, Cfg.MaxStar);
            int? turns = chosen.GrantTurns > 0 ? (int?)chosen.GrantTurns : null;
            int? uses = chosen.GrantUses > 0 ? (int?)chosen.GrantUses : null;
            TileStrategyInstance inst = AddTileStrategy(toTile, chosen.StrategyId, star, turns, uses,
                source: "active_building", sourceBuilding: b.DefId, targetTile: toTile);
            if (inst == null)
            {
                r.Reason = "grant_failed";
                return r;
            }
            SpendBuildingAction(fromTile, "active:" + chosen.Id);
            r.Ok = true;
            r.Reason = "ok";
            r.ActionId = chosen.Id;
            r.StrategyId = chosen.StrategyId;
            r.GrantedInstanceId = inst.InstanceId;
            r.ActionsLeft = ActionsLeftAt(fromTile);
            _log.Add($"building_active:{b.DefId}@{fromTile}->{toTile}:{chosen.Id}→{chosen.StrategyId}#{inst.InstanceId}");
            return r;
        }

        // -----------------------------------------------------------------
        // D5 统一建筑选择（一次给齐移动/交换/合并/主动目标与重叠清单）
        // -----------------------------------------------------------------
        public BuildingSelectionTargets GetSelectionTargets(int fromTile)
        {
            var s = new BuildingSelectionTargets { FromTile = fromTile };
            BoardBuilding b = BuildingAt(fromTile);
            if (b == null || !_planningActive) return s;
            s.Valid = true;
            s.ActionsLeft = b.ActionsLeft;
            s.HasAction = b.ActionsLeft > 0;
            s.Star = b.Star;
            s.DefId = b.DefId;
            if (!s.HasAction) return s;

            foreach (TacticalTile tile in Arena.Tiles)
            {
                if (tile == null || !Arena.IsActive(tile.Index) || tile.Index == fromTile) continue;
                BuildingOpPreview pv = PreviewBuildingOp(fromTile, tile.Index, b.Id, 0);
                if (pv.Valid)
                {
                    switch (pv.Op)
                    {
                        case BuildingOpKinds.Move: s.Moves.Add(tile.Index); break;
                        case BuildingOpKinds.Swap: s.Swaps.Add(tile.Index); break;
                        case BuildingOpKinds.Merge:
                            s.Merges.Add(new BuildingMergeTarget { Tile = tile.Index, StarAfter = pv.ToStarAfter, LosesStar = pv.LosesStar });
                            break;
                    }
                }
            }
            s.Active.AddRange(GetValidActiveTargets(fromTile));
            var nonActiveTargets = new HashSet<int>(s.Moves);
            foreach (int t in s.Swaps) nonActiveTargets.Add(t);
            foreach (BuildingMergeTarget m in s.Merges) nonActiveTargets.Add(m.Tile);
            foreach (int t in s.Active) if (nonActiveTargets.Contains(t)) s.Overlap.Add(t);
            return s;
        }

        /// <summary>D3 BeginPlanning 第 2 步：09B 策略移动 / 旋转钩子的专用挂载点（09A 保持零行为）。</summary>
        private void RunRoundStartStrategyMotionHook()
        {
            // BATON_09B 在这里挂载「存活地块策略的跨行环绕 / 两格旋转」；09A 按 Non-Goals 保持零行为。
        }

        /// <summary>D3 BeginPlanning 第 3 步：重算建筑绑定 + 地块绑定合并策略。</summary>
        private void RecomputeMergedStrategies()
        {
            int n = 0;
            foreach (TacticalTile t in Arena.Tiles)
            {
                if (t == null || !Arena.IsActive(t.Index)) continue;
                TileStrategyViews(t.Index);
                n++;
            }
            LastMergedRecomputeCount = n;
        }

        /// <summary>
        /// 规划期「邻格光环预览」：邻格上真的给这一格记了账的建筑 / 地块策略来源（含空邻格上的地块绑定实例）。
        /// </summary>
        public List<NeighborContribution> NeighborContributions(int tile, string trigger = TriggerBus.OnRecruit)
        {
            var list = new List<NeighborContribution>();
            if (tile <= 0) return list;
            var buildings = new List<BoardBuilding>(_byTile.Values);
            var allInst = _tileStrategies.All(Arena);
            var seenFrom = new HashSet<int>();
            for (int dir = 0; dir < 8; dir++)
            {
                int n = Arena.Neighbor(tile, dir);
                if (n <= 0 || n == tile || !seenFrom.Add(n)) continue;
                BoardBuilding nb = BuildingAt(n);
                CellBuff delta = TriggerBus.Contribution(Cfg, Arena, buildings, n, tile, trigger, allInst, FormalRecruitsThisRound);
                bool touched = delta.UnitsAdd != 0 || Math.Abs(delta.RangeAdd) > 1e-9 ||
                               delta.Layers.Count > 0 || delta.UnitStatuses.Count > 0 ||
                               delta.TroopStatuses.Count > 0 || delta.TowerStatuses.Count > 0 ||
                               delta.CapabilityGrants.Count > 0 || delta.BonusSpawns.Count > 0;
                if (!touched) continue;
                var row = new NeighborContribution
                {
                    FromTile = n,
                    DefId = nb != null ? nb.DefId : "",
                    UnitsAdd = delta.UnitsAdd,
                    RangeAdd = delta.RangeAdd,
                };
                foreach (var kv in delta.Layers) row.Grant = string.IsNullOrEmpty(row.Grant) ? kv.Key : row.Grant;
                list.Add(row);
            }
            list.Sort((a, b) => Arena.OrderOf(a.FromTile).CompareTo(Arena.OrderOf(b.FromTile)));
            return list;
        }

        public List<NeighborContribution> NeighborContributionsForBuilding(int tile, string buildingDefId,
            int star = 1, string trigger = TriggerBus.OnRecruit)
        {
            var list = new List<NeighborContribution>();
            if (tile <= 0 || string.IsNullOrEmpty(buildingDefId)) return list;
            if (BuildingAt(tile) != null) return list;
            if (!Cfg.Buildings.ContainsKey(buildingDefId)) return list;
            var buildings = new List<BoardBuilding>(_byTile.Values);
            buildings.Add(new BoardBuilding
            {
                Id = -1,
                Tile = tile,
                DefId = buildingDefId,
                Star = Math.Clamp(star, 1, Cfg.MaxStar),
                ActionsMax = 1,
                ActionsLeft = 1,
            });
            List<SupportLink> links = TriggerBus.Links(Cfg, Arena, buildings, trigger, 0, _tileStrategies.All(Arena), FormalRecruitsThisRound);
            var bySource = new Dictionary<int, NeighborContribution>();
            for (int i = 0; i < links.Count; i++)
            {
                SupportLink link = links[i];
                if (link.ToTile != tile || link.FromTile == tile) continue;
                if (!bySource.TryGetValue(link.FromTile, out NeighborContribution row))
                {
                    row = new NeighborContribution { FromTile = link.FromTile, DefId = link.FromDef };
                    bySource[link.FromTile] = row;
                }
                for (int e = 0; e < link.Effects.Count; e++)
                {
                    StrategyEffect eff = link.Effects[e];
                    if (eff.Op == StrategyOps.ExternalAdd || eff.Op == StrategyOps.BonusSpawn)
                        row.UnitsAdd += eff.Count;
                    else if (eff.Op == StrategyOps.RangeAdd)
                        row.RangeAdd += eff.RangeAdd;
                    if (string.IsNullOrEmpty(row.Grant) && !string.IsNullOrEmpty(eff.Layer))
                        row.Grant = eff.Layer;
                }
            }
            foreach (NeighborContribution row in bySource.Values) list.Add(row);
            list.Sort((a, b) => Arena.OrderOf(a.FromTile).CompareTo(Arena.OrderOf(b.FromTile)));
            return list;
        }

        public List<SupportLink> AllSupportLinks(string trigger = TriggerBus.OnRecruit)
        {
            return TriggerBus.Links(Cfg, Arena, new List<BoardBuilding>(_byTile.Values), trigger,
                0, _tileStrategies.All(Arena), FormalRecruitsThisRound);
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
            // D3 BeginPlanning 严格时序（09B 预挂槽）：
            // 1) 先递减并移除到期轮数策略（打出轮算第 1 轮：1 轮在 R2 BeginPlanning 失效；2 轮在 R3 失效；EndPlanning 不减）。
            List<TileStrategyInstance> expired = _tileStrategies.TickTurnsAtPlanningStart();
            for (int i = 0; i < expired.Count; i++)
                _log.Add($"tile_strategy:expired_turn:{expired[i].StrategyId}@{expired[i].Tile}#{expired[i].InstanceId}");
            // 2) 09B 起始回合移动 / 旋转策略钩子槽（09A 空钩子，不实现 09B 内容）。
            RunRoundStartStrategyMotionHook();
            // 3) 重置本轮正式计数并重算建筑绑定 + 地块绑定合并策略。
            FormalRecruitsThisRound = 0;
            FormalFortifiesThisRound = 0;
            RecomputeMergedStrategies();

            ComputeCommandPost(out int capBonus, out int drawBonus, out int cpBonus);
            Match.CpCapBonus = capBonus;
            Match.ExtraDraw = drawBonus;

            Match.BeginPlanning();
            _planningActive = true;
            ResetBuildingActions();
            MergeCardsGranted = 0;
            _towerSquads.Clear();
            LastEconomyCp = MechanicBus.CollectCp(Cfg, new List<BoardBuilding>(_byTile.Values));
            if (LastEconomyCp > 0) Match.AddCp(LastEconomyCp);
            if (cpBonus > 0) Match.AddCp(cpBonus);
            _log.Add($"planning:{Match.PlanningIndex}:eco+{LastEconomyCp}" +
                     (cpBonus > 0 ? $":command+{cpBonus}(cap+{capBonus},draw+{drawBonus})" : ""));
        }

        // BATON_08：独立蓝图系统退役。下列方法仅作为旧调用点的兼容存根保留，
        // 活动运行时永不读取蓝图槽位 / 费用 / 次数 / 折扣；建造统一走手牌建造牌。

        /// <summary>BATON_08：旧蓝图绑定（已退役，恒拒绝且不改状态）。</summary>
        public bool BindBlueprints(ExpeditionBlueprints blueprints)
        {
            _ = blueprints;
            _log.Add("bind-blueprints:retired");
            return false;
        }

        /// <summary>BATON_08：返回某蓝图本轮剩余次数（已退役，恒 0）。</summary>
        public int BlueprintUsesRemaining(string blueprintId) => 0;

        /// <summary>BATON_08：旧蓝图栏单槽快照（已退役，恒空槽）。</summary>
        public BlueprintSlotInfo BlueprintSlot(int slot)
        {
            return new BlueprintSlotInfo
            {
                Slot = slot,
                BlueprintId = "",
                Empty = true,
                Reason = BlueprintReasons.EmptySlot,
            };
        }

        /// <summary>BATON_08：旧蓝图栏槽位列表（已退役，恒空）。</summary>
        public List<BlueprintSlotInfo> BlueprintSlots() => new List<BlueprintSlotInfo>();

        /// <summary>BATON_08：旧蓝图拖拽目标（已退役，恒空集合）。</summary>
        public BlueprintTargets BlueprintTargetsFor(string blueprintId) => new BlueprintTargets();

        /// <summary>BATON_08：旧蓝图预览（已退役，恒不可用）。</summary>
        public BlueprintPreview PreviewBlueprint(string blueprintId, int tile)
        {
            return new BlueprintPreview
            {
                BlueprintId = blueprintId ?? "",
                Tile = tile,
                Reason = BlueprintReasons.UnknownBlueprint,
                CpNow = Match.Cp,
                CpAfter = Match.Cp,
            };
        }

        /// <summary>BATON_08：旧蓝图执行（已退役，恒拒绝且零副作用；建造走手牌建造牌 PlaceBuild）。</summary>
        public BlueprintResult ExecuteBlueprint(string blueprintId, int tile)
        {
            BlueprintPreview p = PreviewBlueprint(blueprintId, tile);
            var result = new BlueprintResult
            {
                Ok = false,
                Reason = p.Reason,
                BlueprintId = p.BlueprintId,
                Tile = tile,
                CpAfter = Match.Cp,
            };
            _log.Add($"blueprint:{p.BlueprintId}@{tile}=retired");
            return result;
        }

        /// <summary>
        /// 指挥所钩子（BATON_12）：扫棋盘上所有带 `planning_start` 被动策略的建筑，
        /// 按**该格建筑星级**读 cp_bonus / draw_bonus 并累加。
        /// 数据驱动：这里不认识"城镇大厅"这个名字，只认识原子效果。
        /// </summary>
        private void ComputeCommandPost(out int capBonus, out int drawBonus, out int cpBonus)
        {
            capBonus = 0;
            drawBonus = 0;
            cpBonus = 0;
            foreach (BoardBuilding b in _byTile.Values)
            {
                if (!Cfg.Buildings.TryGetValue(b.DefId, out BuildingDef def)) continue;
                for (int i = 0; i < def.Strategies.Count; i++)
                {
                    if (!Cfg.TileStrategyTable.TryGetValue(def.Strategies[i], out TileStrategyDef sdef)) continue;
                    if (!sdef.IsPassive) continue;
                    if (!string.Equals(sdef.TriggerEvent, TriggerBus.PlanningStart, StringComparison.Ordinal)) continue;
                    IReadOnlyList<StrategyEffect> effects = sdef.EffectsOf(b.Star);
                    for (int k = 0; k < effects.Count; k++)
                    {
                        StrategyEffect e = effects[k];
                        if (e.Op == StrategyOps.CpBonus)
                        {
                            cpBonus += e.Count;
                            capBonus += e.Count;
                        }
                        else if (e.Op == StrategyOps.DrawBonus)
                        {
                            drawBonus += e.Count;
                        }
                    }
                }
            }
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

            // ① 同名建筑：BATON_08 三态 —— 1★/2★ 星级相加；3★ 本轮 +1 行动；异名拒绝。
            BoardBuilding existing = BuildingAt(tile);
            if (existing != null)
            {
                int cardStar = BuildStarOf(card, inst);
                if (!string.Equals(existing.DefId, card.Building, StringComparison.Ordinal))
                {
                    _log.Add($"build:{token}@{tile}=wrong_building({existing.DefId}★{existing.Star})");
                    return 0;
                }
                if (existing.Star >= Cfg.MaxStar)
                {
                    if (!Match.SpendCp(cost)) { _log.Add($"build:{token}=no_cp"); return 0; }
                    Match.RemoveFromHand(inst);
                    ConsumeAfterPlay(inst);
                    GrantBuildingActions(tile, 1);
                    _log.Add($"build_extra_action:{existing.DefId}@{tile}★{existing.Star}+1 (cp-{cost})");
                    return tile;
                }
                if (!MergePipeline.CanUpgrade(Cfg, existing, card.Building, cardStar))
                {
                    _log.Add($"build:{token}@{tile}=not_upgradeable({existing.DefId}★{existing.Star})");
                    return 0;
                }
                if (!Match.SpendCp(cost)) { _log.Add($"build:{token}=no_cp"); return 0; }
                Match.RemoveFromHand(inst);
                ConsumeAfterPlay(inst);
                int oldStar = existing.Star;
                existing.Stack = 0;
                existing.Star = MergePipeline.StarSum(Cfg, oldStar, cardStar);
                MergeUpgrades += 1;
                SyncPlanBuilding(existing);
                Emit("upgraded", tile, existing.DefId, existing.Star);
                _log.Add($"star_sum:{existing.DefId}@{tile}=★{oldStar}+★{cardStar}→★{existing.Star}");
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

            int builtStar = MergePipeline.StarForEmpty(Cfg, BuildStarOf(card, inst));
            var bb = NewBoardBuilding(tile, card.Building, builtStar, "build");
            _byTile[tile] = bb;
            Match.AddBuilding(tile, card.Building, bb.Star);
            _log.Add($"build:{card.Building}@{tile}★{bb.Star}{(inst.FreeThisTurn ? "(free)" : "")}");
            Emit("placed", tile, card.Building, bb.Star);
            return tile;
        }

        /// <summary>这张建造牌自带的建筑星级（卡面 building_star 与实例星级取较大者；+ 升级可覆盖卡面）。</summary>
        private static int BuildStarOf(CardDef card, CardInstance inst)
        {
            bool up = inst != null && inst.Upgraded;
            int fromCard = card != null ? card.BuildingStarOf(up) : 1;
            int fromInst = inst != null ? inst.Star : 1;
            return Math.Max(Math.Max(fromCard, fromInst), 1);
        }

        /// <summary>同 id 状态叠层（多座建筑的 grant_unit_buff 同时作用时相加）。</summary>
        private static void AddOrStackStatus(List<ActiveStatus> list, string id, int stacks)
        {
            if (string.IsNullOrEmpty(id) || stacks == 0) return;
            int idx = list.FindIndex(x => string.Equals(x.StatusId, id, StringComparison.Ordinal));
            if (idx < 0) list.Add(new ActiveStatus(id, stacks));
            else list[idx] = new ActiveStatus(id, list[idx].Stacks + stacks);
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
        /// <summary>
        /// 建筑 id → 建造牌 id（数据驱动：扫 cards 里 building 匹配的那张，不写死映射表）。
        /// </summary>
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

        /// <summary>两格互换（正式建筑操作：双方各消耗 1 次行动；任一方不足整体失败）。</summary>
        public bool Swap(int tileA, int tileB)
        {
            BuildingOpResult result = ExecuteBuildingOp(tileA, tileB);
            return result.Ok && string.Equals(result.Op, BuildingOpKinds.Swap, StringComparison.Ordinal);
        }

        // =================================================================
        // 建筑行动（CAMP_REFORGE_04）：行动绑定建筑实例，默认每轮 1 次
        // =================================================================
        /// <summary>某格建筑本轮剩余行动（空格 = 0）。</summary>
        public int ActionsLeftAt(int tile)
        {
            BoardBuilding b = BuildingAt(tile);
            return b != null ? b.ActionsLeft : 0;
        }

        /// <summary>某格建筑本轮行动上限（空格 = 0）。</summary>
        public int ActionsMaxAt(int tile)
        {
            BoardBuilding b = BuildingAt(tile);
            return b != null ? b.ActionsMax : 0;
        }

        /// <summary>这一格建筑现在还能不能主动发动（被动支援不看它）。</summary>
        public bool HasActionAt(int tile)
        {
            BoardBuilding b = BuildingAt(tile);
            return b != null && b.ActionsLeft > 0;
        }

        /// <summary>
        /// 消耗 1 次建筑行动（**唯一扣行动入口**）。0 次时返回 false 且不改状态。
        /// 只给"同一正式命令只扣一次"的调用点使用：多 spawn_entry / 额外生产 / 农场追加都不重复扣。
        /// </summary>
        public bool SpendBuildingAction(int tile, string why = "")
        {
            BoardBuilding b = BuildingAt(tile);
            if (b == null || b.ActionsLeft <= 0) return false;
            b.ActionsLeft -= 1;
            _log.Add($"action:-1:{b.DefId}@{tile}→{b.ActionsLeft}" + (string.IsNullOrEmpty(why) ? "" : $"({why})"));
            return true;
        }

        /// <summary>
        /// 本轮临时 +N 次行动（给后续命令 / 遗物留的最小能力；不跨轮积累，BeginPlanning 会重置回默认）。
        /// </summary>
        public bool GrantBuildingActions(int tile, int extra)
        {
            BoardBuilding b = BuildingAt(tile);
            if (b == null || extra <= 0) return false;
            b.ActionsLeft += extra;
            if (b.ActionsLeft > b.ActionsMax) b.ActionsMax = b.ActionsLeft;
            _log.Add($"action:+{extra}:{b.DefId}@{tile}→{b.ActionsLeft}");
            return true;
        }

        /// <summary>把某格建筑恢复成本轮上限（0 次 → 上限；不越过上限、不跨轮积累）。</summary>
        public bool RestoreBuildingActions(int tile)
        {
            BoardBuilding b = BuildingAt(tile);
            if (b == null) return false;
            b.ActionsLeft = Math.Max(b.ActionsMax, BoardBuilding.ActionsPerRoundDefault);
            _log.Add($"action:restore:{b.DefId}@{tile}→{b.ActionsLeft}");
            return true;
        }

        // =================================================================
        // 建筑移动 / 交换 / 同名合并（CAMP_REFORGE_04）
        // =================================================================
        /// <summary>
        /// 建筑操作预览（纯只读）：拖到空格 = 移动；拖到异名建筑 = 交换；拖到同名建筑 = 合并。
        /// 拖回原格 = 取消（SameTile，不是失败）。所有判定只在这里写一次，界面不重推。
        /// </summary>
        public BuildingOpPreview PreviewBuildingOp(int fromTile, int toTile, int fromId = 0, int toId = 0)
        {
            var p = new BuildingOpPreview { FromTile = fromTile, ToTile = toTile };
            if (!_planningActive)
            {
                p.Reason = BuildingOpReasons.NotPlanning;
                return p;
            }
            BoardBuilding from = BuildingAt(fromTile);
            if (from == null)
            {
                p.Reason = BuildingOpReasons.NoSource;
                return p;
            }
            p.FromId = from.Id;
            p.FromDefId = from.DefId;
            p.FromStar = from.Star;
            p.FromActions = from.ActionsLeft;
            p.FromActionsAfter = from.ActionsLeft;
            p.ToStarAfter = 0;
            if (fromId > 0 && fromId != from.Id)
            {
                p.Reason = BuildingOpReasons.StaleSource;
                return p;
            }
            if (fromTile == toTile)
            {
                p.Reason = BuildingOpReasons.SameTile;
                return p;
            }
            if (toTile <= 0 || !Arena.IsActive(toTile))
            {
                p.Reason = BuildingOpReasons.NoTarget;
                return p;
            }

            BoardBuilding to = BuildingAt(toTile);
            p.ToId = to != null ? to.Id : 0;
            if (toId > 0 && toId != p.ToId)
            {
                p.Reason = BuildingOpReasons.StaleTarget;
                return p;
            }
            if (from.ActionsLeft <= 0)
            {
                p.Reason = BuildingOpReasons.NoAction;
                return p;
            }

            if (to == null)
            {
                p.Op = BuildingOpKinds.Move;
                p.ToStarAfter = from.Star;
                p.FromActionsAfter = from.ActionsLeft - 1;
                p.Valid = true;
                p.Reason = BuildingOpReasons.Ok;
                FillSupportPreview(p);
                return p;
            }

            p.ToDefId = to.DefId;
            p.ToStar = to.Star;
            p.ToActions = to.ActionsLeft;
            p.ToActionsAfter = to.ActionsLeft;
            if (string.Equals(to.DefId, from.DefId, StringComparison.Ordinal))
            {
                if (to.Star >= Cfg.MaxStar)
                {
                    // 3★ 禁止参与同名合并；也**不许**偷偷降级成交换。
                    p.Reason = BuildingOpReasons.MaxStar;
                    return p;
                }
                p.Op = BuildingOpKinds.Merge;
                p.ToStarAfter = MergePipeline.StarSum(Cfg, to.Star, from.Star);
                p.LosesStar = to.Star + from.Star > Cfg.MaxStar;
                p.FromActionsAfter = 0;   // 移动方被合并退出棋盘
                p.Valid = true;
                p.Reason = BuildingOpReasons.Ok;
                FillSupportPreview(p);
                return p;
            }

            // 异名 = 交换：双方都必须至少有 1 次行动，否则整体失败。
            if (to.ActionsLeft <= 0)
            {
                p.Reason = BuildingOpReasons.TargetNoAction;
                return p;
            }
            p.Op = BuildingOpKinds.Swap;
            p.ToStarAfter = to.Star;
            p.FromActionsAfter = from.ActionsLeft - 1;
            p.ToActionsAfter = to.ActionsLeft - 1;
            p.Valid = true;
            p.Reason = BuildingOpReasons.Ok;
            FillSupportPreview(p);
            return p;
        }

        /// <summary>
        /// CAMP_REFORGE_05B：拖拽预览的**假设棋盘支援关系**（纯只读：克隆建筑列表，不碰真棋盘/行动/CP）。
        /// 只收"操作后位于目标格（交换时含两格）的建筑所发出的支援"；合并会改目标星级，按新星级求效果。
        /// </summary>
        private void FillSupportPreview(BuildingOpPreview p)
        {
            if (p == null || !p.Valid) return;
            BoardBuilding from = BuildingAt(p.FromTile);
            if (from == null) return;
            p.SupportCapable = DefHasAdjacentSupport(from.DefId);
            var clones = new List<BoardBuilding>();
            foreach (BoardBuilding b in _byTile.Values)
            {
                if (b != null) clones.Add(b.Clone());
            }
            BoardBuilding cFrom = null;
            BoardBuilding cTo = null;
            for (int i = 0; i < clones.Count; i++)
            {
                if (clones[i].Id == p.FromId) cFrom = clones[i];
                if (p.ToId > 0 && clones[i].Id == p.ToId) cTo = clones[i];
            }
            if (cFrom == null) return;
            switch (p.Op)
            {
                case BuildingOpKinds.Move:
                    cFrom.Tile = p.ToTile;
                    break;
                case BuildingOpKinds.Swap:
                    if (cTo == null) return;
                    cFrom.Tile = p.ToTile;
                    cTo.Tile = p.FromTile;
                    break;
                case BuildingOpKinds.Merge:
                    if (cTo == null) return;
                    cTo.Star = p.ToStarAfter;
                    clones.Remove(cFrom);
                    break;
                default:
                    return;
            }
            List<SupportLink> links = TriggerBus.Links(Cfg, Arena, clones, TriggerBus.OnRecruit);
            for (int i = 0; i < links.Count; i++)
            {
                SupportLink link = links[i];
                if (link.FromTile == p.ToTile ||
                    (p.Op == BuildingOpKinds.Swap && link.FromTile == p.FromTile))
                    p.SupportOut.Add(link);
            }
        }

        /// <summary>该建筑定义是否带「同排紧邻单格」支援策略（界面提示用；不读授予）。</summary>
        public bool DefHasAdjacentSupport(string defId)
        {
            if (string.IsNullOrEmpty(defId) || !Cfg.Buildings.TryGetValue(defId, out BuildingDef def)) return false;
            for (int i = 0; i < def.Strategies.Count; i++)
            {
                if (Cfg.TileStrategyTable.TryGetValue(def.Strategies[i], out TileStrategyDef s) &&
                    s.IsPassive && StrategyScopes.IsAdjacentScope(s.TargetScope))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// 建筑操作正式执行：先用与预览**同一份**判定重新核实当前状态（含实例身份），
        /// 再一次性落盘。失败 = 零变化（不扣行动、不移动、不产生事件）。
        /// </summary>
        public BuildingOpResult ExecuteBuildingOp(int fromTile, int toTile, int fromId = 0, int toId = 0)
        {
            BuildingOpPreview p = PreviewBuildingOp(fromTile, toTile, fromId, toId);
            var result = new BuildingOpResult
            {
                Op = p.Op,
                Reason = p.Reason,
                FromTile = fromTile,
                ToTile = toTile,
                FromId = p.FromId,
                ToId = p.ToId,
                Star = p.ToStarAfter,
                ActionsLeft = p.ToActionsAfter,
            };
            if (!p.Valid)
            {
                _log.Add($"building_op:{p.Op}@{fromTile}->{toTile}={p.Reason}");
                return result;
            }

            BoardBuilding from = BuildingAt(fromTile);
            BoardBuilding to = BuildingAt(toTile);
            if (from == null || from.Id != p.FromId)
            {
                result.Reason = BuildingOpReasons.StaleSource;
                return result;
            }
            if (p.ToId > 0 && (to == null || to.Id != p.ToId))
            {
                result.Reason = BuildingOpReasons.StaleTarget;
                return result;
            }

            switch (p.Op)
            {
                case BuildingOpKinds.Move:
                    _byTile.Remove(fromTile);
                    from.Tile = toTile;
                    _byTile[toTile] = from;
                    MovePlanBuilding(fromTile, toTile);
                    from.ActionsLeft = p.FromActionsAfter;
                    result.Star = from.Star;
                    result.ActionsLeft = from.ActionsLeft;
                    Emit("moved", toTile, from.DefId, from.Star);
                    _log.Add($"move:{from.DefId}#{from.Id}@{fromTile}->{toTile}:action-1");
                    break;

                case BuildingOpKinds.Swap:
                    if (to == null)
                    {
                        result.Reason = BuildingOpReasons.StaleTarget;
                        return result;
                    }
                    _byTile.Remove(fromTile);
                    _byTile.Remove(toTile);
                    from.Tile = toTile;
                    to.Tile = fromTile;
                    _byTile[toTile] = from;
                    _byTile[fromTile] = to;
                    SwapPlanBuildings(fromTile, toTile);
                    from.ActionsLeft = p.FromActionsAfter;
                    to.ActionsLeft = p.ToActionsAfter;
                    result.Star = from.Star;
                    result.ActionsLeft = from.ActionsLeft;
                    Emit("moved", toTile, from.DefId, from.Star);
                    Emit("moved", fromTile, to.DefId, to.Star);
                    _log.Add($"swap:{from.DefId}#{from.Id}@{fromTile}<->{to.DefId}#{to.Id}@{toTile}:action-1/action-1");
                    break;

                case BuildingOpKinds.Merge:
                    if (to == null)
                    {
                        result.Reason = BuildingOpReasons.StaleTarget;
                        return result;
                    }
                    // 移动方消耗 1 次行动后被吃掉；目标保留身份、星级结果与**剩余行动**。
                    from.ActionsLeft = Math.Max(from.ActionsLeft - 1, 0);
                    _byTile.Remove(fromTile);
                    to.Star = p.ToStarAfter;
                    to.Stack = 0;
                    Match.RemoveBuilding(fromTile);
                    SyncPlanBuilding(to);
                    MergeUpgrades += 1;
                    result.Star = to.Star;
                    result.ActionsLeft = to.ActionsLeft;
                    Emit("upgraded", toTile, to.DefId, to.Star);
                    Emit("merged_out", fromTile, from.DefId, from.Star);
                    _log.Add($"merge:{from.DefId}#{from.Id}@{fromTile}+★{from.Star}->#{to.Id}@{toTile}★{to.Star}" +
                             $":action-1 target_action={to.ActionsLeft}");
                    break;

                default:
                    result.Reason = BuildingOpReasons.NoSource;
                    return result;
            }

            result.Ok = true;
            result.Reason = BuildingOpReasons.Ok;
            return result;
        }

        /// <summary>移动后把规划块的位置一起搬过去（Match.Buildings 只做计数/快照）。</summary>
        private void MovePlanBuilding(int fromTile, int toTile)
        {
            PlanBuilding pb = Match.BuildingAt(fromTile);
            if (pb != null) pb.Plot = toTile;
        }

        /// <summary>交换后把两个规划块的位置互换。</summary>
        private void SwapPlanBuildings(int tileA, int tileB)
        {
            PlanBuilding a = Match.BuildingAt(tileA);
            PlanBuilding b = Match.BuildingAt(tileB);
            if (a != null) a.Plot = tileB;
            if (b != null) b.Plot = tileA;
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

            // BATON_F 诅咒 / 状态牌：占手牌，但永远打不出去（不扣 CP、不丢牌）。
            if (card.Unplayable) { check.Reason = TargetReasons.Unplayable; return check; }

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
                int cardStar = BuildStarOf(card, inst);
                check.CardStar = cardStar;
                if (here != null)
                {
                    check.TileStar = here.Star;
                    check.TileActions = here.ActionsLeft;
                    bool sameName = string.Equals(here.DefId, card.Building, StringComparison.Ordinal);
                    if (!sameName)
                    {
                        // 异名占用格：干净拒绝（零副作用、不扣 CP）。
                        check.Reason = TargetReasons.NotBuildingTile;
                        return check;
                    }
                    if (here.Star >= Cfg.MaxStar)
                    {
                        // BATON_08 第三态：同名 3★ → 本轮该建筑 +1 行动（合法目标，不是拒绝）。
                        check.Ok = true;
                        check.Reason = TargetReasons.Ok;
                        check.BuildOutcome = BuildOutcomes.ExtraAction;
                        check.UpgradeToStar = here.Star;
                        check.WillMaxStar = true;
                        check.AtMaxStar = true;
                        check.ActionsAfter = here.ActionsLeft + 1;
                        return check;
                    }
                    if (MergePipeline.CanUpgrade(Cfg, here, card.Building, cardStar))
                    {
                        // BATON_08 第二态：同名 1★/2★ → 星级相加升星；不消耗 / 不恢复已有行动数。
                        check.Ok = true;
                        check.Reason = TargetReasons.Ok;
                        check.BuildOutcome = BuildOutcomes.Upgrade;
                        check.UpgradeToStar = MergePipeline.StarSum(Cfg, here.Star, cardStar);
                        check.WillMaxStar = check.UpgradeToStar >= Cfg.MaxStar;
                        check.ActionsAfter = here.ActionsLeft;
                        return check;
                    }
                    check.Reason = TargetReasons.NotBuildingTile;
                    return check;
                }
                if (!CanPlaceAt(tile)) { check.Reason = TargetReasons.NotEmptyTile; return check; }
                // BATON_08 第一态：空格 → 新建 1★（新建筑本轮 1 次行动）。
                check.Ok = true;
                check.Reason = TargetReasons.Ok;
                check.BuildOutcome = BuildOutcomes.Build;
                check.UpgradeToStar = MergePipeline.StarForEmpty(Cfg, cardStar);
                check.WillMaxStar = check.UpgradeToStar >= Cfg.MaxStar;
                check.ActionsAfter = BoardBuilding.ActionsPerRoundDefault;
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
                    if (!HasActionForCard(tile, card)) { check.Reason = TargetReasons.NoAction; return check; }
                    check.Ok = true;
                    return check;

                case CardTargetModes.FriendlyRecruitTile:
                    // 旧口径（按 grants 标签）：只为老数据保留报错通道，新卡一律走 strategy_tile。
                    if (tile <= 0) { check.Reason = TargetReasons.NoTarget; return check; }
                    if (!IsRecruitCell(tile, card)) { check.Reason = TargetReasons.NotRecruitTile; return check; }
                    if (!HasActionForCard(tile, card)) { check.Reason = TargetReasons.NoAction; return check; }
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
        /// 这一格能不能接这张策略卡（**统一策略总线的唯一判定口**）：
        ///   ① 格子上有建筑；② 建筑挂了 `card.required_tile_strategy` 这条**主动**策略；
        ///   ③ 该策略接受这张卡的类型，且允许产出卡面写明的兵种（unit_ids 空 = 全允许）。
        /// 兵营接不了立塔牌、哨塔接不了训练牌，就是这个函数返回 false。
        ///
        /// CAMP_REFORGE_05A：`production.mode=base` 的通用命令**卡面没有兵种**，
        /// 这时只按 ①②③ 的"策略接受这类卡"放行 —— 产出兵种由落点建筑的 `base_production` 决定，
        /// 它与策略 `unit_ids` 的一致性由 <see cref="PlanningConfig.Validate"/> 兜住。
        /// </summary>
        public bool IsStrategyCell(int tile, CardDef card)
        {
            if (card == null || string.IsNullOrEmpty(card.RequiredTileStrategy)) return false;
            BoardBuilding b = BuildingAt(tile);
            if (b == null) return false;
            if (!Cfg.Buildings.TryGetValue(b.DefId, out BuildingDef def)) return false;
            string command = card.RequiredTileStrategy;
            if (!Cfg.TileStrategyTable.TryGetValue(command, out TileStrategyDef sdef)) return false;
            if (!sdef.IsActive) return false;
            // CAMP_REFORGE_05B：资格 = 建筑自身挂载的主动策略 **或** 本格收到的正式临时能力授予
            // （例如伐木场 → 目标产能建筑的临时工事）。两者走同一份判定：目标检查 / 唯一目标 /
            // 预览 / 出牌 / 推演 / 情报全部认它，绝不出现"UI 亮着但 Model 拒绝"。
            if (!def.HasTileStrategy(command) && !BuffAt(tile).HasGrantedCapability(command)) return false;
            if (!sdef.CardTypes.Contains(card.CardType)) return false;
            var unitIds = new List<string>();
            card.CollectUnitIds(unitIds, false);
            for (int i = 0; i < unitIds.Count; i++)
            {
                if (string.IsNullOrEmpty(unitIds[i])) continue;
                if (!sdef.AllowsUnit(unitIds[i])) return false;
            }
            return true;
        }

        // 未指向时只判可用性，不把多个建筑的产量叠在一张牌上。
        public int StrategyCells(CardDef card, out int onlyTile)
        {
            int count = 0;
            onlyTile = 0;
            foreach (BoardBuilding b in _byTile.Values)
                if (IsStrategyCell(b.Tile, card)) { count++; onlyTile = b.Tile; }
            if (count != 1) onlyTile = 0;
            return count;
        }

        /// <summary>
        /// 结构合法 **且** 建筑本轮还有行动的可发动格数（HUD 手牌可用性 / 拖牌预览读它）。
        /// 与 <see cref="StrategyCells"/> 的区别：后者是"这张牌在这张棋盘上有没有落点"（死手牌口径），
        /// 这里多问一句"现在还能不能发动"（行动耗尽只是本轮不可用，不是死牌）。
        /// </summary>
        public int AvailableStrategyCells(CardDef card, out int onlyTile)
        {
            int count = 0;
            onlyTile = 0;
            foreach (BoardBuilding b in _byTile.Values)
            {
                if (b.ActionsLeft <= 0) continue;
                if (!IsStrategyCell(b.Tile, card)) continue;
                count++;
                onlyTile = b.Tile;
            }
            if (count != 1) onlyTile = 0;
            return count;
        }

        /// <summary>产兵/立塔牌落到这一格时，建筑是否还有行动（非产兵牌恒 true）。</summary>
        private bool HasActionForCard(int tile, CardDef card)
        {
            if (card == null || !card.SpawnsEntities) return true;
            return HasActionAt(tile);
        }

        public ProductionPreview PreviewProduction(string token, int tile)
        {
            var result = new ProductionPreview { Tile = tile };
            BoardBuilding here = BuildingAt(tile);
            if (here != null)
            {
                result.SourceBuildingId = here.Id;
                result.ActionsLeft = here.ActionsLeft;
                result.ActionsMax = here.ActionsMax;
                result.ActionOk = here.ActionsLeft > 0;
            }
            if (tile <= 0)
            {
                result.Reason = TargetReasons.NoTarget;
                return result;
            }
            TargetCheck check = CheckTarget(token, tile);
            if (!check.Ok)
            {
                result.Reason = check.Reason;
                return result;
            }
            CardInstance inst = Match.InstanceOf(token);
            if (inst == null || inst.Token != token || !Cfg.Cards.TryGetValue(inst.DefId, out CardDef card)
                || !card.SpawnsEntities || !IsStrategyCell(tile, card))
                return result;
            result.Valid = true;
            result.Reason = TargetReasons.Ok;
            result.Building = BuildingAt(tile).DefId;
            ResolveProduction(inst, card, new List<int> { tile }, result.Rows.Add, null, new List<int>(), null);
            result.Complete = true;
            return result;
        }

        /// <summary>旧口径（friendly_recruit_tile）—— 已并入统一策略判定，只保留转发。</summary>
        public bool IsRecruitCell(int tile, CardDef card)
        {
            return IsStrategyCell(tile, card);
        }

        /// <summary>非 attack/defense 牌的"有建筑"落点：建造牌要能叠打。</summary>
        private bool IsBuildingCell(int tile, CardDef card, CardInstance inst)
        {
            BoardBuilding b = BuildingAt(tile);
            if (b == null) return false;
            if (card != null && card.Kind == CardKind.Build)
            {
                int cardStar = inst != null ? Math.Max(inst.Star, card.BuildingStar) : Math.Max(card.BuildingStar, 1);
                return MergePipeline.CanUpgrade(Cfg, b, card.Building, cardStar);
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
                    ApplyEnchantOnPlay(inst, result.Ok);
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
            ApplyEnchantOnPlay(inst, result.Ok);
            return result;
        }

        /// <summary>
        /// 打出成功后的附魔钩子（BATON_F）。回响在各自的"主效果"里展开（策略/通用各一处），
        /// 这里只处理**充能**：回复固定 CP，不越过本轮上限（StS 口径，不做超上限特例）。
        /// </summary>
        private void ApplyEnchantOnPlay(CardInstance inst, bool ok)
        {
            if (!ok || inst == null) return;
            if (!string.Equals(inst.EnchantEffect, EnchantmentEffects.Refund, StringComparison.Ordinal)) return;
            int n = Math.Max(inst.EnchantValue, 1);
            Match.AddCp(n);
            _log.Add($"enchant_refund:+{n}");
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
            if (card.Unplayable) return false;   // BATON_F 诅咒 / 状态牌：永远打不出去
            bool hasLegacy = false;
            StrategyDef s = null;
            if (!string.IsNullOrEmpty(card.Effect)) hasLegacy = Cfg.Strategies.TryGetValue(card.Effect, out s);
            if (!hasLegacy && card.OpsOf(inst.Upgraded).Count == 0)
            {
                _log.Add($"general:{card.Id}=no_effect({card.Effect})");
                return false;
            }
            int cost = Match.CostOf(inst);
            if (!Match.SpendCp(cost)) return false;
            Match.RemoveFromHand(inst);
            if (card.IsPower)
            {
                if (hasLegacy) Match.PowerMods.Apply(s);
                Match.ToPower(inst);
                if (card.Permanent) Match.PermanentPlayed.Add(card.Id);
                _log.Add($"power:{card.Effect}(×{Match.EffectiveTrainCountMult:0.##})");
            }
            else
            {
                // BATON_12：通用牌也可以 exhaust（战吼 / 震慑 / 黏液 → 废牌堆）。
                if (card.Exhaust) Match.ToExhaust(inst);
                else Match.ToDiscard(inst);
                if (hasLegacy) Match.Mods.Apply(s);
                _log.Add($"general:{card.Effect}");
            }

            // BATON_12：原子效果（回 CP / 抽牌 / 状态 / 扣血 / 常驻民兵）—— 唯一实现。
            // BATON_F：回响 = 主效果整段再触发 N 次（通用牌就是 ops 再跑一遍）。
            int generalPasses = string.Equals(inst.EnchantEffect, EnchantmentEffects.Echo, StringComparison.Ordinal)
                ? 1 + Math.Max(inst.EnchantValue, 1) : 1;
            LastCardEffectLog.Clear();
            for (int pass = 0; pass < generalPasses; pass++)
            {
                if (pass > 0) _log.Add($"enchant_echo:{card.Id}:#{pass + 1}");
                LastCardEffectLog.AddRange(CardEffectRuntime.ApplyGeneral(Match, card, inst.Upgraded, Sink));
            }
            for (int i = 0; i < LastCardEffectLog.Count; i++) _log.Add("fx:" + LastCardEffectLog[i]);

            // 打出自带废除（坚毅系列如果被写成通用牌也走这条）。
            ApplyAbolishAfterPlay(card, inst);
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
            // CAMP_REFORGE_04：建筑主动生产只在规划阶段成立（执行阶段连手牌都没有，这里防夹具绕过）。
            if (!_planningActive)
            {
                _log.Add($"activate:{token}=not_planning");
                return 0;
            }
            int cost = Match.CostOf(inst);
            if (Match.Cp < cost) { _log.Add($"activate:{token}=no_cp"); return 0; }

            var targets = new List<int>();
            if (tile > 0)
            {
                // 指向模式：只对这一格生效（拖到不匹配的地块必须落空，绝不"顺手"打到别处）。
                // CAMP_REFORGE_04：建筑本轮行动耗尽 → 拒绝（被动支援不在此列）。
                if (IsStrategyCell(tile, card) && HasActionAt(tile)) targets.Add(tile);
            }
            else
            {
                // 无指向（旧入口）：所有**还有行动**的匹配策略格，按棋盘序逐个发动。
                // 必须走 IsStrategyCell（与 CheckTarget 同一份判定），不能只看 active 策略 id，
                // 否则会绕过 unit_ids / 建筑类型等约束。
                foreach (BoardBuilding b in _byTile.Values)
                {
                    if (b.ActionsLeft <= 0) continue;
                    if (IsStrategyCell(b.Tile, card)) targets.Add(b.Tile);
                }
                targets.Sort((a, b) => Arena.OrderOf(a).CompareTo(Arena.OrderOf(b)));
            }
            if (targets.Count == 0)
            {
                bool hadCell = tile > 0 ? IsStrategyCell(tile, card) : StrategyCells(card, out _) > 0;
                _log.Add($"activate:{token}{(hadCell ? "=no_action" : "=no_cell")}");
                return 0;
            }

            // 先只读推演：真的会有产出，才一次性扣 CP / 手牌 / 建筑行动 / 策略次数与本轮计数（失败零变化、零事件）。
            var pending = new List<ProductionRow>();
            var usedSeq = new List<int>();
            var formalEvents = new List<KeyValuePair<int, string>>();
            ResolveProduction(inst, card, targets, pending.Add, null, usedSeq, formalEvents);
            if (pending.Count == 0)
            {
                _log.Add($"activate:{token}=no_production");
                return 0;
            }

            if (!Match.SpendCp(cost)) { _log.Add($"activate:{token}=no_cp"); return 0; }
            Match.RemoveFromHand(inst);
            ConsumeAfterPlay(inst);

            // 真账本落盘（仅扣 CP 成功后）：UsesRemaining 只按实际触发顺序减，减到 0 的实例当场移除。
            for (int i = 0; i < usedSeq.Count; i++)
            {
                int id = usedSeq[i];
                TileStrategyInstance ti = _tileStrategies.Find(id);
                if (ti == null || !ti.UsesRemaining.HasValue) continue;
                int left = ti.UsesRemaining.Value - 1;
                ti.UsesRemaining = left;
                _log.Add($"tile_strategy:use:{ti.StrategyId}@{ti.Tile}#{id}→{left}");
                if (left <= 0) _tileStrategies.RemoveInstance(id);
            }
            for (int i = 0; i < formalEvents.Count; i++)
            {
                string cmd = formalEvents[i].Value;
                if (string.Equals(cmd, TileStrategies.Fortify, StringComparison.Ordinal))
                    FormalFortifiesThisRound += 1;
                else if (string.Equals(cmd, TileStrategies.Recruit, StringComparison.Ordinal))
                    FormalRecruitsThisRound += 1;
            }

            int total = 0;
            var paidTiles = new HashSet<int>();
            for (int i = 0; i < pending.Count; i++)
            {
                ProductionRow row = pending[i];
                PlannedSquad sq = row.Squad;
                // 同一正式生产命令**每座发动建筑只扣 1 次行动** —— 多 spawn_entry / 额外生产 /
                // 农场追加 / 回响都算同一次命令，不重复扣。
                if (sq.SourceTile > 0 && paidTiles.Add(sq.SourceTile))
                    SpendBuildingAction(sq.SourceTile, "activate");
                if (sq.IsTower)
                {
                    _towerSquads.Add(sq);
                    _lastTowers += sq.Units;
                }
                else Match.Army.Add(sq);
                produced?.Add(sq);
                total += sq.Units;
            }

            // 打出自带废除（坚毅 / 坚毅+）：主效果结算完之后再动牌堆。
            ApplyAbolishAfterPlay(card, inst);
            // BATON_12「愤怒」：策略牌打出成功 → 局层通知持有 rage 的敌人。
            Sink?.OnStrategyPlayed();
            _log.Add($"activate:{card.Id}→{total}");
            return total;
        }

        // =================================================================
        // 正式生产（CAMP_REFORGE_05A）：预览与出牌共用的唯一实现
        // =================================================================
        /// <summary>
        /// **正式生产的唯一实现**（预览与正式出牌共用；CAMP_REFORGE_05A 建筑驱动生产）。
        ///
        /// 顺序（= 01_GAMEPLAY_SPEC §3 / 05A 任务书 §06）：
        ///   ① 读基础主体     —— 落点建筑 `base_production[command]` 按星级给兵种与人数（卡面不写死）；
        ///   ② 主体转换/替换   —— **命令**决定本次生产方式（base / convert / replace / add）；
        ///   ③ 首次主体效果   —— 活力 +N 只在本张牌第一遍兑现（回响第二遍不再领取）；
        ///   ④ 外部追加       —— 农场给养（固定步兵）/ 常驻词条 / 建筑被动额外兵种，一次征募各响应一次；
        ///   ⑤ 局部装备       —— 本格 buff 的状态与射程逐条挂上（塔不吃粮食层）；
        ///   ⑥ 结果锁定       —— 每条带上来源建筑实例、定义、生产时格子与星级（快照不可追溯改写）。
        ///
        /// **只读**：不改 CP / 手牌 / 行动 / 随机；预览传 `log = null` 就是"问一遍会产什么"。
        /// </summary>
        private void ResolveProduction(CardInstance inst, CardDef card, List<int> targets,
            Action<ProductionRow> emit, List<string> log,
            List<int> usedSeq = null, List<KeyValuePair<int, string>> formalEventsOut = null)
        {
            string token = inst.Token;
            string command = card.RequiredTileStrategy;
            bool isFortifyCommand = string.Equals(command, TileStrategies.Fortify, StringComparison.Ordinal);
            string mode = card.ProductionModeOf(inst.Upgraded);
            IReadOnlyList<ProductionEntry> cmdEntries = card.ProductionEntriesOf(inst.Upgraded);

            int vigorBonus = string.Equals(inst.EnchantEffect, EnchantmentEffects.Vigor, StringComparison.Ordinal)
                ? Math.Max(inst.EnchantValue, 1) : 0;
            int passes = string.Equals(inst.EnchantEffect, EnchantmentEffects.Echo, StringComparison.Ordinal)
                ? 1 + Math.Max(inst.EnchantValue, 1) : 1;

            // 局部模拟账本：多遍回响时次数用完 / 首征已触发对后续 pass 的预览也必须准确；
            // 真实实例只在 PlayActivate 扣费成功后按 usedSeq / formalEventsOut 落盘。
            var allTileInst = _tileStrategies.All(Arena);
            var simUses = new Dictionary<int, int>();
            foreach (TileStrategyInstance ti in allTileInst)
                if (ti.UsesRemaining.HasValue) simUses[ti.InstanceId] = ti.UsesRemaining.Value;
            var enabledIds = new HashSet<int>();
            int simRecruits = FormalRecruitsThisRound;

            for (int pass = 0; pass < passes; pass++)
            {
                if (pass > 0) log?.Add($"enchant_echo:{card.Id}:#{pass + 1}");
                foreach (int cell in targets)
                {
                    enabledIds.Clear();
                    foreach (TileStrategyInstance ti in allTileInst)
                    {
                        if (ti.UsesRemaining == null) { enabledIds.Add(ti.InstanceId); continue; }
                        if (simUses.TryGetValue(ti.InstanceId, out int u) && u > 0) enabledIds.Add(ti.InstanceId);
                    }
                    var buffs = TriggerBus.Evaluate(Cfg, Arena, new List<BoardBuilding>(_byTile.Values),
                        TriggerBus.OnRecruit, allTileInst, simRecruits, enabledIds);

                    BoardBuilding b = BuildingAt(cell);
                    if (b == null) continue;
                    CellBuff buff = buffs.TryGetValue(cell, out CellBuff cb) ? cb : new CellBuff();
                    int star = Math.Clamp(b.Star, 1, Cfg.MaxStar);

                    var rows = new List<PlannedSquad>();
                    string reason = BuildProductionRows(card, b, star, command, mode, cmdEntries,
                        pass == 0 ? vigorBonus : 0, buff, rows);
                    if (rows.Count == 0)
                    {
                        log?.Add($"activate:{token}=no_production({reason})");
                        continue;
                    }
                    bool towerOutput = true;
                    for (int i = 0; i < rows.Count; i++)
                    {
                        UnitDef u = Units.Get(rows[i].UnitId);
                        rows[i].IsTower = u != null && (u.IsTower || u.Static);
                        if (!rows[i].IsTower) towerOutput = false;
                    }

                    if (!towerOutput) AppendExternalAdds(rows, buff, b, cell, star, log, token);

                    for (int i = 0; i < rows.Count; i++)
                    {
                        PlannedSquad sq = rows[i];
                        UnitDef unit = Units.Get(sq.UnitId);
                        if (!sq.IsTower)
                        {
                            sq.UnitsAdd = buff.UnitsAdd;
                            if (unit != null && unit.Projectile) sq.RangeAdd = buff.RangeAdd;
                        }
                        foreach (StrategyUnitBuff st in buff.StatusesFor(sq.IsTower))
                            AddOrStackStatus(sq.Statuses, st.StatusId, st.Stacks);
                        int vigor = 0;
                        if (i == 0 && vigorBonus > 0 && pass == 0 && ProductionOrigins.IsBody(sq.Origin))
                            vigor = vigorBonus;
                        emit(new ProductionRow(sq, sq.Origin, pass, vigor));
                        log?.Add($"{(sq.IsTower ? "tower" : "spawn")}:{sq.Origin}:{sq.UnitId}@{cell}×{sq.Units}★{sq.Star}" +
                                 $"({b.DefId}#{b.Id})" +
                                 (sq.OriginBuildingId > 0 && sq.OriginBuildingId != b.Id
                                     ? $"[from {sq.OriginBuilding}#{sq.OriginBuildingId}@{sq.OriginTile}]" : "") +
                                 (sq.RangeAdd > 0.0 ? $"+{sq.RangeAdd:0}射程" : ""));
                    }

                    if (rows.Count > 0)
                    {
                        formalEventsOut?.Add(new KeyValuePair<int, string>(cell, command));
                        if (!isFortifyCommand) simRecruits += 1;
                        ConsumeSimUsesForCell(cell, towerOutput, allTileInst, simUses, usedSeq);
                    }
                }

                var powerBuffs = TriggerBus.Evaluate(Cfg, Arena, new List<BoardBuilding>(_byTile.Values),
                    TriggerBus.OnRecruit, allTileInst, simRecruits, enabledIds);
                if (Match.PowerMods.OnTrainBonus.Count > 0 && !IsTowerCommand(card, targets, command, powerBuffs))
                {
                    int star = 1;
                    int sourceTile = targets.Count > 0 ? targets[0] : 0;
                    for (int i = 0; i < targets.Count; i++)
                    {
                        BoardBuilding tb = BuildingAt(targets[i]);
                        if (tb != null) { star = Math.Clamp(tb.Star, 1, Cfg.MaxStar); break; }
                    }
                    for (int k = 0; k < Match.PowerMods.OnTrainBonus.Count; k++)
                    {
                        StrategyBonusSpawn extra = Match.PowerMods.OnTrainBonus[k];
                        UnitDef unit = Units.Get(extra.UnitId);
                        if (unit == null || !unit.Enabled) continue;
                        var squad = new PlannedSquad
                        {
                            UnitId = unit.Id,
                            Star = star,
                            SourceBuilding = "permanent",
                            SourceBuildingId = 0,
                            SourcePlot = 0,
                            SourceTile = sourceTile,
                            Units = Math.Max(extra.Count, 1),
                            IsTower = false,
                            Origin = ProductionOrigins.Permanent,
                            OriginBuilding = "permanent",
                            OriginBuildingId = 0,
                            OriginTile = sourceTile,
                        };
                        emit(new ProductionRow(squad, ProductionOrigins.Permanent, pass, 0));
                        log?.Add($"power_spawn:{unit.Id}×{squad.Units}★{star}(permanent)");
                    }
                }
            }   // end pass
        }

        private void ConsumeSimUsesForCell(int cell, bool towerOutput, List<TileStrategyInstance> allTileInst,
            Dictionary<int, int> simUses, List<int> usedSeq)
        {
            var buildings = new List<BoardBuilding>(_byTile.Values);
            for (int i = 0; i < allTileInst.Count; i++)
            {
                TileStrategyInstance inst = allTileInst[i];
                if (inst.UsesRemaining == null) continue;
                if (!simUses.TryGetValue(inst.InstanceId, out int cur) || cur <= 0) continue;
                if (!Cfg.TileStrategyTable.TryGetValue(inst.StrategyId, out TileStrategyDef sdef)) continue;
                if (!sdef.IsPassive || !string.Equals(sdef.TriggerEvent, TriggerBus.OnRecruit, StringComparison.Ordinal)) continue;
                if (!InstanceResolvesOnProduction(sdef, inst.Star, towerOutput)) continue;
                if (!TriggerBus.ResolveTargets(Cfg, Arena, buildings, inst.Tile, sdef, inst.TargetTile).Contains(cell)) continue;

                simUses[inst.InstanceId] = cur - 1;
                usedSeq?.Add(inst.InstanceId);
            }
        }

        private static bool InstanceResolvesOnProduction(TileStrategyDef sdef, int star, bool towerOutput)
        {
            IReadOnlyList<StrategyEffect> effects = sdef.EffectsOf(star);
            for (int i = 0; i < effects.Count; i++)
            {
                StrategyEffect e = effects[i];
                if (towerOutput)
                {
                    if (e.Op == StrategyOps.GrantUnitBuff &&
                        (sdef.TargetUnits == StrategyUnitFilters.Towers || sdef.TargetUnits == StrategyUnitFilters.All))
                        return true;
                }
                else
                {
                    if (e.Op == StrategyOps.ExternalAdd || e.Op == StrategyOps.BonusSpawn ||
                        e.Op == StrategyOps.BonusSpawnCount || e.Op == StrategyOps.RangeAdd)
                        return true;
                    if (e.Op == StrategyOps.GrantUnitBuff && sdef.TargetUnits != StrategyUnitFilters.Towers)
                        return true;
                }
            }
            return false;
        }

        /// <summary>
        /// ①②③ 基础主体 + 命令方式 + 首次主体效果（纯只读）。
        /// 返回 "" = 有产出；否则返回"为什么这一格产不出东西"的细分原因（预览与日志都读它）。
        /// </summary>
        private string BuildProductionRows(CardDef card, BoardBuilding b, int star, string command,
            string mode, IReadOnlyList<ProductionEntry> cmdEntries, int vigorAdd, CellBuff buff, List<PlannedSquad> rows)
        {
            if (!Cfg.Buildings.TryGetValue(b.DefId, out BuildingDef def)) return "building_unknown";
            BuildingBaseProduction baseProd = def.BaseProductionFor(command);
            string baseUnitId = "";
            int baseCount = 0;
            string baseOrigin = ProductionOrigins.Base;
            string originBuilding = b.DefId;
            int originBuildingId = b.Id;
            int originTile = b.Tile;
            if (baseProd != null)
            {
                baseUnitId = baseProd.UnitId;
                baseCount = Match.CountOf(baseProd.CountOf(star));
            }
            // CAMP_REFORGE_05B：临时能力授予也是正式基础产量来源（例如伐木场 → 临时工事）。
            // 同命令的"自身基础产量"与"授予档位"取**最高有效档位**（不累加、不增加行动）；
            // 同档优先保留自身基础产量，授予来源才记到 Origin* 上（与 SourceBuilding* 分开）。
            StrategyCapabilityGrant grant = buff != null ? buff.BestGrant(command) : null;
            if (grant != null)
            {
                int grantCount = Match.CountOf(grant.Count);
                if (baseProd == null || grantCount > baseCount)
                {
                    baseUnitId = grant.UnitId;
                    baseCount = grantCount;
                    baseOrigin = ProductionOrigins.GrantedFortify;
                    originBuilding = grant.SourceBuilding;
                    originBuildingId = grant.SourceBuildingId;
                    originTile = grant.SourceTile;
                }
            }
            if (string.IsNullOrEmpty(baseUnitId)) return $"no_base_production({command})";
            UnitDef baseUnit = Units.Get(baseUnitId);
            if (baseUnit == null || !baseUnit.Enabled) return $"base_unit_missing({baseUnitId})";
            if (baseCount < 1) return "base_count_zero";

            switch (mode)
            {
                case ProductionModes.Base:
                    rows.Add(NewProductionSquad(b, star, baseUnit.Id, baseCount, baseOrigin,
                        originBuilding, originBuildingId, originTile));
                    break;

                case ProductionModes.Convert:
                    // 完整转换：结果里**没有原主体**，人数用命令配置的数（不受原主体人数限制）。
                    for (int i = 0; i < cmdEntries.Count; i++)
                    {
                        ProductionEntry e = cmdEntries[i];
                        UnitDef unit = Units.Get(e.UnitId);
                        if (unit == null || !unit.Enabled) continue;
                        rows.Add(NewProductionSquad(b, e.Star > 0 ? e.Star : star, unit.Id,
                            Match.CountOf(e.Count), ProductionOrigins.Converted));
                    }
                    break;

                case ProductionModes.Replace:
                {
                    // 指定部分替换（等人数）：主体里最多换 N 名，换不动的那部分原样保留。
                    // 不足额时**如实只换得到的人数**，绝不因为"差几个"就自动补出额外单位。
                    int left = baseCount;
                    for (int i = 0; i < cmdEntries.Count && left > 0; i++)
                    {
                        ProductionEntry e = cmdEntries[i];
                        UnitDef unit = Units.Get(e.UnitId);
                        if (unit == null || !unit.Enabled) continue;
                        int take = Math.Min(Math.Max(Match.CountOf(e.Count), 1), left);
                        if (take <= 0) continue;
                        left -= take;
                        rows.Add(NewProductionSquad(b, e.Star > 0 ? e.Star : star, unit.Id, take,
                            ProductionOrigins.Replaced));
                    }
                    if (left > 0)
                        rows.Add(NewProductionSquad(b, star, baseUnit.Id, left, ProductionOrigins.ReplacedLeft,
                            originBuilding, originBuildingId, originTile));
                    break;
                }

                case ProductionModes.Add:
                    // 追加：原主体保留，另外加命令写明的单位（默认继承实际发动建筑星级）。
                    rows.Add(NewProductionSquad(b, star, baseUnit.Id, baseCount, baseOrigin,
                        originBuilding, originBuildingId, originTile));
                    for (int i = 0; i < cmdEntries.Count; i++)
                    {
                        ProductionEntry e = cmdEntries[i];
                        UnitDef unit = Units.Get(e.UnitId);
                        if (unit == null || !unit.Enabled) continue;
                        rows.Add(NewProductionSquad(b, e.Star > 0 ? e.Star : star, unit.Id,
                            Match.CountOf(e.Count), ProductionOrigins.CommandAdd));
                    }
                    break;

                default:
                    return $"bad_production_mode({mode})";
            }

            if (rows.Count == 0) return "empty_command_entries";

            // ③ 首次主体效果：活力 +N 只加在**第一条主体**上（外部追加不吃；回响第二遍不再领）。
            if (vigorAdd > 0 && ProductionOrigins.IsBody(rows[0].Origin))
                rows[0].Units = Math.Max(rows[0].Units + vigorAdd, 1);
            return "";
        }

        /// <summary>
        /// 新建一条生产结果（来源建筑实例 / 定义 / 生产时格子 / 星级全部当场快照）。
        /// `originBuilding* / originTile` 缺省 = 发动建筑本身；临时工事/农场给养等外部来源传真实来源。
        /// </summary>
        private PlannedSquad NewProductionSquad(BoardBuilding b, int star, string unitId, int units, string origin,
            string originBuilding = null, int originBuildingId = -1, int originTile = -1)
        {
            return new PlannedSquad
            {
                UnitId = unitId,
                Star = Math.Clamp(star, 1, Cfg.MaxStar),
                SourceBuilding = b.DefId,
                SourceBuildingId = b.Id,
                SourcePlot = b.Tile,
                SourceTile = b.Tile,
                Units = Math.Max(units, 1),
                Origin = origin,
                OriginBuilding = originBuilding ?? b.DefId,
                OriginBuildingId = originBuildingId >= 0 ? originBuildingId : b.Id,
                OriginTile = originTile >= 0 ? originTile : b.Tile,
            };
        }

        /// <summary>
        /// ④ 外部追加（CAMP_REFORGE_05A）：
        ///   · 农场给养（`external_add`）—— 固定步兵，来源 = **实际给账的那座农场**（实例 + 定义 + 格子）；
        ///   · 建筑被动额外兵种（`bonus_spawn`）—— 旧地面军团 / 箭术专精的实现保留，来源 = 本格建筑。
        /// 每个来源在**一次正式征募**里只追加一次（与主体有几条结果无关）。
        /// </summary>
        private void AppendExternalAdds(List<PlannedSquad> rows, CellBuff buff, BoardBuilding b,
            int cell, int star, List<string> log, string token)
        {
            for (int i = 0; i < buff.ExternalAdds.Count; i++)
            {
                StrategyExternalAdd add = buff.ExternalAdds[i];
                UnitDef unit = Units.Get(add.UnitId);
                if (unit == null || !unit.Enabled)
                {
                    log?.Add($"activate:{token}=external_unit_missing({add.UnitId})");
                    continue;
                }
                if (unit.IsTower || unit.Static) continue;   // 外部追加只追加兵，不追加塔
                var sq = new PlannedSquad
                {
                    UnitId = unit.Id,
                    Star = Math.Clamp(star, 1, Cfg.MaxStar),
                    // SourceBuilding 仍写"发动征募的那座建筑"（战斗光环按来源建筑取），
                    // Origin* 才记录"这份人数是谁给的"—— 两套口径都不丢。
                    SourceBuilding = b.DefId,
                    SourceBuildingId = b.Id,
                    SourcePlot = cell,
                    SourceTile = cell,
                    Units = Math.Max(add.Count, 1),
                    Origin = ProductionOrigins.ExternalFarm,
                    OriginBuilding = add.SourceBuilding,
                    OriginBuildingId = add.SourceBuildingId,
                    OriginTile = add.SourceTile,
                };
                rows.Add(sq);
                log?.Add($"external:{unit.Id}@{cell}×{sq.Units}★{star}" +
                         $"({add.SourceBuilding}#{add.SourceBuildingId}@{add.SourceTile})");
            }

            for (int k = 0; k < buff.BonusSpawns.Count; k++)
            {
                StrategyBonusSpawn extra = buff.BonusSpawns[k];
                UnitDef unit = Units.Get(extra.UnitId);
                if (unit == null || !unit.Enabled) continue;
                if (unit.IsTower || unit.Static) continue;   // 被动额外兵种只产兵
                var sq = NewProductionSquad(b, star, unit.Id, Math.Max(extra.Count, 1),
                    ProductionOrigins.StrategyBonus);
                rows.Add(sq);
                log?.Add($"bonus_spawn:{unit.Id}@{cell}×{sq.Units}★{star}({b.DefId}#{b.Id})");
            }
        }

        /// <summary>本次命令是不是"产塔的工事"（常驻额外兵与农场给养都不进工事）。</summary>
        private bool IsTowerCommand(CardDef card, List<int> targets, string command, Dictionary<int, CellBuff> buffs)
        {
            _ = card;
            for (int i = 0; i < targets.Count; i++)
            {
                BoardBuilding b = BuildingAt(targets[i]);
                if (b == null) continue;
                if (!Cfg.Buildings.TryGetValue(b.DefId, out BuildingDef def)) continue;
                BuildingBaseProduction baseProd = def.BaseProductionFor(command);
                if (baseProd != null)
                {
                    UnitDef unit = Units.Get(baseProd.UnitId);
                    if (unit != null && (unit.IsTower || unit.Static)) return true;
                }
                // 临时工事授予也属于"产塔的工事"（不给常驻额外兵 / 农场给养）。
                CellBuff buff = buffs != null && buffs.TryGetValue(b.Tile, out CellBuff cb) ? cb : null;
                StrategyCapabilityGrant grant = buff != null ? buff.BestGrant(command) : null;
                if (grant != null)
                {
                    UnitDef gu = Units.Get(grant.UnitId);
                    if (gu != null && (gu.IsTower || gu.Static)) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 打出自带废除（BATON_12）：random = 随机废除 1 张其他手牌；choose = 挂待选浮层。
        /// 0 张其他手牌时安全跳过（两张牌都不动）。
        /// </summary>
        private void ApplyAbolishAfterPlay(CardDef card, CardInstance inst)
        {
            string mode = card.AbolishOf(inst != null && inst.Upgraded);
            if (string.IsNullOrEmpty(mode)) return;
            if (mode == "random")
            {
                string removed = Match.AbolishRandom(inst);
                _log.Add($"abolish:random:{(string.IsNullOrEmpty(removed) ? "skip" : removed)}");
            }
            else if (mode == "choose")
            {
                bool handled = Match.BeginAbolishChoice(inst, card.Id);
                _log.Add($"abolish:choose:{(handled ? "ok" : "skip")}");
            }
        }

        public void EndPlanning()
        {
            // BATON_F + CAMP_REFORGE_06A：把 sink 交给牌桌结算「回合结束仍在手牌」的诅咒；
            // 未打出的手牌保留（只清临时费用/免费标志），不再统一弃牌。
            _planningActive = false;
            Match.EndPlanning(Sink);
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
                var au = new ArmyUnit
                {
                    UnitId = sq.UnitId,
                    Star = Math.Max(sq.Star, 1),
                    Count = Math.Max(sq.Units, 1),
                    SourceBuilding = sq.SourceBuilding,
                    SourceBuildingId = sq.SourceBuildingId,
                    SourceTile = sq.SourceTile,
                    RangeAdd = sq.RangeAdd,
                    UnitsAdd = sq.UnitsAdd,
                };
                au.Statuses.AddRange(sq.Statuses);
                plan.Units.Add(au);
            }

            // 防御塔：**只认本轮 defense 卡立起来的那些**（2026-12-02）。
            // 棋盘上的哨塔建筑本身不再每轮白送塔 —— 想有塔就得打 defense 卡。
            for (int i = 0; i < _towerSquads.Count; i++)
            {
                PlannedSquad sq = _towerSquads[i];
                var au = new ArmyUnit
                {
                    UnitId = sq.UnitId,
                    Star = Math.Max(sq.Star, 1),
                    Count = Math.Max(sq.Units, 1),
                    SourceBuilding = sq.SourceBuilding,
                    SourceTile = sq.SourceTile,
                };
                au.Statuses.AddRange(sq.Statuses);
                plan.Towers.Add(au);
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
                    int cells = StrategyCells(card, out _);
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
