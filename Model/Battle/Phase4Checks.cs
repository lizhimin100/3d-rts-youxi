using System;
using System.Collections.Generic;
using System.Linq;

namespace WarIsland.Model
{
    /// <summary>
    /// Phase 4 规则自检（纯 Model，不依赖 Godot）—— **拖拽出牌 + 目标模式**的验收靶子。
    ///
    /// 覆盖 2026-11-27 第 2 棒的核心：
    ///   · 每张卡的 `target_mode` 必须是 4 个合法枚举之一，且与 card_type 自洽；
    ///   · `friendly_recruit_tile` 打到**不带「征召训练」标签**的格子（空位 / 农场）必须被拒；
    ///   · CP 不足时**任何**出牌指令都必须被拒，且**不消耗卡牌**（手牌数、弃牌堆、棋盘全不变）；
    ///   · 合法落点真的生效（兵营格 3 名 / 建造牌顺位 / 特许落子 / 叠打通道）。
    ///
    /// 每条都配"反着验"：故意喂非法输入 → 必须报错。绝不允许"0 条断言算通过"。
    /// </summary>
    public static class Phase4Checks
    {
        public static CheckReport Run(
            IDictionary<string, object> unitsDict,
            IDictionary<string, object> combatDict,
            IDictionary<string, object> planningDict,
            IDictionary<string, object> shellDict,
            IDictionary<string, object> layoutDict,
            string levelId)
        {
            var report = new CheckReport();
            var notes = new List<string>();
            var rules = CombatRules.FromDict(combatDict);
            var units = UnitCatalog.FromDict(unitsDict, rules, notes);
            // CAMP_REFORGE_06B：正式开局已改为九格空盘；本出牌契约自检需要开局兵营/农场/哨塔，显式构造测试初态。
            var planning = PlanningConfig.FromDict(TestLayouts.WithTransitionCamp(planningDict), units, notes);
            _ = levelId;

            // ---- 1. 数据：所有卡的 target_mode 都是合法枚举 ----
            var badMode = new List<string>();
            var missingMode = new List<string>();
            foreach (var kv in planning.Cards)
            {
                CardDef c = kv.Value;
                if (string.IsNullOrEmpty(c.TargetMode)) missingMode.Add(c.Id);
                else if (!CardTargetModes.IsValid(c.TargetMode)) badMode.Add($"{c.Id}={c.TargetMode}");
                if (!string.IsNullOrEmpty(c.TargetModeFree) && !CardTargetModes.IsValid(c.TargetModeFree))
                    badMode.Add($"{c.Id}.when_free={c.TargetModeFree}");
            }
            report.Expect(missingMode.Count == 0,
                "每张卡都声明了 target_mode（数据驱动，界面不猜）",
                missingMode.Count == 0 ? $"{planning.Cards.Count} 张卡" : "缺：" + string.Join(",", missingMode));
            report.Expect(badMode.Count == 0,
                "所有 target_mode / target_mode_when_free 都是合法枚举（" + CardTargetModes.List() + "）",
                badMode.Count == 0 ? "0 个非法值" : string.Join("; ", badMode));

            // 反向验错：故意塞一个非法枚举 → Validate 必须报错
            CardDef farmCard = planning.Cards.TryGetValue("build_farm", out CardDef fc) ? fc : null;
            if (farmCard != null)
            {
                string origin = farmCard.TargetMode;
                farmCard.TargetMode = "drag_anywhere";
                bool caught = planning.Validate(units).Any(e => e.Contains("target_mode") && e.Contains("build_farm"));
                farmCard.TargetMode = origin;
                report.Expect(caught, "反向验错：target_mode 写成非法值会被 Validate 抓住", caught ? "" : "没报错");
            }

            // ---- 2. 语义：attack/defense 卡指向"带地块策略"的格子，建造牌全局/空格 ----
            CardDef attack = planning.Cards.TryGetValue("attack_infantry", out CardDef rc) ? rc : null;
            report.Expect(attack != null && attack.TargetMode == CardTargetModes.StrategyTile,
                "进攻牌 target_mode = strategy_tile",
                attack != null ? attack.TargetMode : "missing");
            CardDef defense = planning.Cards.TryGetValue("defense_watchtower", out CardDef dc) ? dc : null;
            report.Expect(defense != null && defense.TargetMode == CardTargetModes.StrategyTile,
                "防守牌 target_mode = strategy_tile",
                defense != null ? defense.TargetMode : "missing");
            report.Expect(farmCard != null && farmCard.TargetMode == CardTargetModes.EmptyBuildTile &&
                          (farmCard.TargetModeFree.Length == 0 ||
                           farmCard.TargetModeFree == CardTargetModes.EmptyBuildTile),
                "建造牌 target_mode = empty_build_tile（指哪建哪；BATON_9 起免费牌不再单独写 when_free，空=跟随）",
                farmCard != null ? $"{farmCard.TargetMode}/{farmCard.TargetModeFree}" : "missing");

            // ---- 3. 棋盘夹具 ----
            BoardSession board = BoardSession.Create(planning, units, shellDict, layoutDict, 20261127, new List<string>());
            board.BeginPlanning();

            int barracksTile = board.Arena.TileAt(1, 0);
            int farmTile = board.Arena.TileAt(0, 1);
            int emptyTile = board.NextFillTile();
            report.Expect(barracksTile > 0 && farmTile > 0 && emptyTile > 0,
                "夹具就绪：兵营格 / 农场格 / 下一个空位都能定位",
                $"barracks={barracksTile} farm={farmTile} empty={emptyTile}");

            // ---- 4. attack 牌的目标判定（含反向验错：策略不匹配必须拒）----
            CardInstance hand = board.Match.InstanceOf("attack_infantry");
            if (hand == null)
            {
                hand = board.Match.NewInstance("attack_infantry", 1, false, false);
                board.Match.AddToHand(hand);
            }
            report.Expect(hand != null, "起手或测试授予有进攻牌（attack_infantry）");
            if (hand == null) return report;

            TargetCheck onBarracks = board.CheckTarget(hand.Token, barracksTile);
            report.Expect(onBarracks.Ok && onBarracks.Mode == CardTargetModes.StrategyTile,
                "进攻牌指向兵营格 → 合法", onBarracks.Line());

            TargetCheck onFarm = board.CheckTarget(hand.Token, farmTile);
            report.Expect(!onFarm.Ok && onFarm.Reason == TargetReasons.NotStrategyTile,
                "反向验错：进攻牌指向农场格（不给兵营策略）→ 拒绝", onFarm.Line());

            TargetCheck onEmpty = board.CheckTarget(hand.Token, emptyTile);
            report.Expect(!onEmpty.Ok && onEmpty.Reason == TargetReasons.NotStrategyTile,
                "反向验错：进攻牌指向空位 → 拒绝", onEmpty.Line());

            int towerTile = board.Arena.TileAt(3, 0);
            TargetCheck onTower = board.CheckTarget(hand.Token, towerTile);
            report.Expect(!onTower.Ok && onTower.Reason == TargetReasons.NotStrategyTile,
                "反向验错 A：attack 牌打到哨塔格（watchtower_defense）→ 拒绝", onTower.Line());

            CardInstance defenseCard = board.Match.InstanceOf("defense_watchtower");
            if (defenseCard == null)
            {
                defenseCard = board.Match.NewInstance("defense_watchtower", 1, false, false);
                board.Match.AddToHand(defenseCard);
            }
            TargetCheck defenseOnBarracks = defenseCard != null
                ? board.CheckTarget(defenseCard.Token, barracksTile) : new TargetCheck();
            report.Expect(defenseCard != null && !defenseOnBarracks.Ok &&
                          defenseOnBarracks.Reason == TargetReasons.NotStrategyTile,
                "反向验错 A：defense 牌打到兵营格（barracks_recruit）→ 拒绝", defenseOnBarracks.Line());
            TargetCheck defenseOnTower = defenseCard != null
                ? board.CheckTarget(defenseCard.Token, towerTile) : new TargetCheck();
            report.Expect(defenseOnTower.Ok,
                "defense 牌指向哨塔格 → 合法（塔只能由防守卡立起来）", defenseOnTower.Line());

            // 弩兵卡（BATON_9 通用征募）：兵营上必须过、射场上也必须过 ——
            // 「兵营只能出近战 / 靶场只能出远程」的固定兵种池限制已废除。
            CardDef crossbow = planning.Cards.TryGetValue("attack_crossbowman", out CardDef cc) ? cc : null;
            if (crossbow != null)
            {
                CardInstance crossInst = board.Match.NewInstance("attack_crossbowman", 1, false, false);
                board.Match.AddToHand(crossInst);
                TargetCheck crossOnBarracks = board.CheckTarget(crossInst.Token, barracksTile);
                report.Expect(crossOnBarracks.Ok,
                    "通用征募：弩兵卡打到兵营格 → 合法（recruit 不限兵种）", crossOnBarracks.Line());

                CardInstance rangeCard = board.Match.NewInstance("build_archery_range", 1, true, true);
                board.Match.AddToHand(rangeCard);
                int rangeCell = board.Arena.TileAt(1, 1);
                bool rangeOk = board.PlaceBuild(rangeCard.Token, rangeCell) > 0;
                TargetCheck crossOnRange = board.CheckTarget(crossInst.Token, rangeCell);
                report.Expect(rangeOk && crossOnRange.Ok,
                    "弩兵卡打到射场格 → 合法（同一份通用 recruit）", crossOnRange.Line());
            }

            TargetCheck noTile = board.CheckTarget(hand.Token, 0);
            report.Expect(!noTile.Ok && noTile.Reason == TargetReasons.NoTarget,
                "反向验错：指向牌松手时没落在任何格子 → 拒绝", noTile.Line());

            // 真打一次到非法格：状态必须一动不动
            int cpBefore = board.Match.Cp;
            int handBefore = board.Match.Hand.Count;
            int discardBefore = board.Match.Discard.Count;
            int armyBefore = board.Match.Army.Count;
            PlayResult denied = board.PlayAt(hand.Token, farmTile);
            report.Expect(!denied.Ok && denied.Reason == TargetReasons.NotStrategyTile,
                "反向验错：PlayAt 到农场格 → 被 Model 拒绝", denied.Line());
            report.Expect(board.Match.Cp == cpBefore && board.Match.Hand.Count == handBefore &&
                          board.Match.Discard.Count == discardBefore && board.Match.Army.Count == armyBefore,
                "被拒的那一次出牌没有副作用（CP / 手牌 / 弃牌堆 / 军队全不变）",
                $"cp={board.Match.Cp}/{cpBefore} hand={board.Match.Hand.Count}/{handBefore}");

            // ---- 5. 合法进攻：只对这一格生效，产出 = 兵营基础主体 4（过渡开局 B1 农场跨行不算同排给养，05B）----
            PlayResult ok = board.PlayAt(hand.Token, barracksTile);
            int produced = ok.Produced;
            report.Expect(ok.Ok && produced == 4 && ok.Towers == 0,
                "进攻牌落到兵营格 → 产出 4 名（兵营基础主体 4；过渡开局 B1 农场跨行无给养）", ok.Line());

            // ---- 6. CP 不足：任何出牌都必须被拒且不消耗卡牌 ----
            BoardSession brokeBoard = CreateBrokeBoard(planning, units, shellDict, layoutDict);
            CardInstance brokeHand = brokeBoard.Match.InstanceOf("attack_infantry");
            int brokeBarracks = brokeBoard.Arena.TileAt(1, 0);
            int brokeHandCount = brokeBoard.Match.Hand.Count;
            int brokeDiscard = brokeBoard.Match.Discard.Count;
            TargetCheck brokeCheck = brokeBoard.CheckTarget(brokeHand.Token, brokeBarracks);
            report.Expect(!brokeCheck.Ok && brokeCheck.Reason == TargetReasons.NoCp,
                "反向验错：CP=0 时进攻牌的目标判定返回 no_cp", brokeCheck.Line());
            PlayResult brokePlay = brokeBoard.PlayAt(brokeHand.Token, brokeBarracks);
            report.Expect(!brokePlay.Ok && brokeBoard.Match.Hand.Count == brokeHandCount &&
                          brokeBoard.Match.Discard.Count == brokeDiscard && brokeBoard.Match.Cp == 0,
                "反向验错：CP 不足时出牌被拒，手牌一张不少、弃牌堆不涨",
                $"hand={brokeBoard.Match.Hand.Count}/{brokeHandCount} discard={brokeBoard.Match.Discard.Count}");

            // 建造牌在 CP=0 时同样被拒，且棋盘不长建筑
            // 起手牌里未必有 build_farm（开局固定起手是 build_barracks）：先按 defId 找，
            // 找不到就现发一张 —— 否则 InstanceOf 返回 null 会让整段反向验错直接崩掉。
            CardInstance brokeBuild = brokeBoard.Match.InstanceOf("build_farm");
            if (brokeBuild == null)
            {
                brokeBuild = brokeBoard.Match.NewInstance("build_farm", 1, false, false);
                brokeBoard.Match.AddToHand(brokeBuild);
            }
            int buildingsBefore = brokeBoard.Buildings.Count;
            // 给一个**真实空位**，让拒绝原因只剩"CP 不足"（而不是"没给格子"）。
            var brokeEmpties = brokeBoard.Arena.EmptyTiles(new HashSet<int>(brokeBoard.OccupiedTiles()));
            int brokeTarget = brokeEmpties.Count > 0 ? brokeEmpties[0] : 0;
            bool buildDenied = !brokeBoard.PlayAt(brokeBuild.Token, brokeTarget).Ok;
            report.Expect(brokeBuild != null && buildDenied && brokeBoard.Buildings.Count == buildingsBefore,
                "反向验错：CP 不足时建造牌也被拒，棋盘不多一座建筑",
                $"buildings={brokeBoard.Buildings.Count}/{buildingsBefore}");

            // ---- 7. 建造牌：自由选格 + 叠打通道（2026-12-04 BATON_3）----
            BoardSession buildBoard = BoardSession.Create(planning, units, shellDict, layoutDict, 31, new List<string>());
            buildBoard.BeginPlanning();
            int buildBarracksTile = buildBoard.Arena.TileAt(1, 0);
            int buildingsOnBoard = buildBoard.Buildings.Count;

            // 叠打通道：拖到同名未满星建筑格 → 合法，且真的叠进去（不新占格子）
            CardInstance stackProbe = buildBoard.Match.NewInstance("build_barracks", 1, false, false);
            buildBoard.Match.AddToHand(stackProbe);
            TargetCheck stackTileCheck = buildBoard.CheckTarget(stackProbe.Token, buildBarracksTile);
            report.Expect(stackTileCheck.Ok && stackTileCheck.Mode == CardTargetModes.EmptyBuildTile,
                "叠打通道：建造牌拖到同名未满星建筑格 → 合法", stackTileCheck.Line());

            // 空格：任意已解锁空格都合法（不再是"只有顺位那一格"）
            var buildEmpties = buildBoard.Arena.EmptyTiles(new HashSet<int>(buildBoard.OccupiedTiles()));
            int farBuild = 0;
            for (int i = 0; i < buildEmpties.Count; i++)
            {
                if (buildEmpties[i] != buildBoard.NextFillTile()) { farBuild = buildEmpties[i]; break; }
            }
            TargetCheck farBuildCheck = buildBoard.CheckTarget(stackProbe.Token, farBuild);
            report.Expect(farBuild > 0 && farBuildCheck.Ok,
                "反向验错解除：非顺位空格现在也能建（自由选格）", farBuildCheck.Line());

            BuildTargets bt = buildBoard.GetValidBuildTargets(stackProbe);
            report.Expect(bt.Stack.Contains(buildBarracksTile) && bt.Empty.Contains(farBuild),
                "GetValidBuildTargets 同时给出 EmptyBuildTiles 与 StackMergeTiles", bt.Describe());

            // 反向验错：异名建筑格 / 满星建筑格 / 棋盘外 一律拒绝
            int farmCell = buildBoard.Arena.TileAt(0, 1);
            TargetCheck onFarmBuild = buildBoard.CheckTarget(stackProbe.Token, farmCell);
            report.Expect(!onFarmBuild.Ok && onFarmBuild.Reason == TargetReasons.NotBuildingTile,
                "反向验错：建造牌打到异名建筑（农场）格 → 拒绝", onFarmBuild.Line());

            BoardBuilding maxStar = buildBoard.BuildingAt(buildBarracksTile);
            int savedStar = maxStar != null ? maxStar.Star : 1;
            if (maxStar != null) maxStar.Star = planning.MaxStar;
            TargetCheck onMaxStar = buildBoard.CheckTarget(stackProbe.Token, buildBarracksTile);
            if (maxStar != null) maxStar.Star = savedStar;
            report.Expect(onMaxStar.Ok && onMaxStar.BuildOutcome == BuildOutcomes.ExtraAction &&
                          onMaxStar.ActionsAfter == maxStar.ActionsLeft + 1,
                "满星建筑格 = 第三态：合法目标，本轮该建筑 +1 行动", onMaxStar.Line());

            TargetCheck noBuildTile = buildBoard.CheckTarget(stackProbe.Token, 0);
            report.Expect(!noBuildTile.Ok && noBuildTile.Reason == TargetReasons.NoTarget,
                "反向验错：建造牌松手时没落在格子上 → 拒绝（空挥不生效）", noBuildTile.Line());

            int stackAt = buildBoard.PlaceBuild(stackProbe.Token, buildBarracksTile);
            BoardBuilding stacked = buildBoard.BuildingAt(buildBarracksTile);
            report.Expect(stackAt == buildBarracksTile && stacked != null && stacked.Star == 2 && stacked.Stack == 0 &&
                          buildBoard.Buildings.Count == buildingsOnBoard,
                "2 合 1 真的原地升星（★1 → ★2，Stack 归零，棋盘不多一格）",
                $"tile={stackAt} star={(stacked != null ? stacked.Star : -1)} stack={(stacked != null ? stacked.Stack : -1)} n={buildBoard.Buildings.Count}");

            // 3 CP 经济：上一步叠打已经花掉 2 CP，这一轮只剩 1 —— 换一块新棋盘验"指哪建哪"（保持真规则，不改钱）。
            BoardSession placeBoard = BoardSession.Create(planning, units, shellDict, layoutDict, 37, new List<string>());
            placeBoard.BeginPlanning();
            // CAMP_REFORGE_06A：普通建造牌不在正式起手 —— 专项夹具显式授予测试牌。
            CardInstance placeCard = placeBoard.Match.NewInstance("build_barracks", 1, false, false);
            placeBoard.Match.AddToHand(placeCard);
            int placeFar = 0;
            if (placeCard != null)
            {
                BuildTargets pt = placeBoard.GetValidBuildTargets(placeCard);
                // 挑一个"不是第一格"的空位，证明落点由玩家决定而不是顺位决定
                placeFar = pt.Empty.Count > 1 ? pt.Empty[pt.Empty.Count - 1] : (pt.Empty.Count > 0 ? pt.Empty[0] : 0);
            }
            PlayResult placed = placeCard != null
                ? placeBoard.PlayAt(placeCard.Token, placeFar)
                : new PlayResult { Reason = TargetReasons.NotInHand };
            report.Expect(placed.Ok && placed.Tile == placeFar && placeFar != placeBoard.NextFillTile(),
                "建造牌指哪建哪：PlayAt 接受任一空格（测试点故意不选顺位格）",
                $"tile={placed.Tile} want={placeFar} next={placeBoard.NextFillTile()} cp={placeBoard.Match.Cp}");

            // ---- 8. 2 合 1 原地升星：农场两张牌 → ★2，不返免费牌；满星后再打给 MAX_STAR_REACHED ----
            BoardSession freeBoard = BoardSession.Create(planning, units, shellDict, layoutDict, 41, new List<string>());
            freeBoard.BeginPlanning();
            int freeFarm = freeBoard.Arena.TileAt(0, 1);
            CardInstance farm1 = freeBoard.Match.NewInstance("build_farm", 1, false, false);
            freeBoard.Match.AddToHand(farm1);
            int farmAt1 = freeBoard.PlaceBuild(farm1.Token, freeFarm);
            BoardBuilding farmAfter = freeBoard.BuildingAt(freeFarm);
            report.Expect(farmAt1 == freeFarm && farmAfter != null && farmAfter.Star == 2,
                "2 合 1：农场格打 1 张同名同星建造牌 → 立刻 ★2（1 CP 就能升星）",
                $"tile={farmAt1} star={(farmAfter != null ? farmAfter.Star : -1)}");
            report.Expect(FindFree(freeBoard.Match.Hand) == null && freeBoard.MergeCardsGranted == 0,
                "2 合 1 后手牌里**没有**免费高星牌（不再返还，杜绝白嫖循环）",
                $"grant={freeBoard.MergeCardsGranted}");

            if (farmAfter != null) farmAfter.Star = planning.MaxStar;   // 自检钩子：直接推到满星
            CardInstance farm2 = freeBoard.Match.NewInstance("build_farm", planning.MaxStar, false, false);
            freeBoard.Match.AddToHand(farm2);
            TargetCheck onMax = freeBoard.CheckTarget(farm2.Token, freeFarm);
            report.Expect(onMax.Ok && onMax.BuildOutcome == BuildOutcomes.ExtraAction,
                "满星农场格 = 第三态：合法目标，本轮 +1 行动", onMax.Line());

            // ---- 8b. 拒绝码总表：五种码严格区分（界面只按码选文案）----
            report.Expect(RejectCodes.All.Length == 6 &&
                          RejectCodes.Of(TargetReasons.NoCp, true, false) == RejectCodes.InsufficientCp &&
                          RejectCodes.Of(TargetReasons.NotEmptyTile, true, false) == RejectCodes.InvalidBuildTile &&
                          RejectCodes.Of(TargetReasons.MaxStarReached, true, false) == RejectCodes.MaxStarReached &&
                          RejectCodes.Of(TargetReasons.NotStrategyTile, false, true) == RejectCodes.InvalidStrategyTile &&
                          RejectCodes.Of(TargetReasons.NotInHand, false, false) == RejectCodes.CardUnplayable,
                "拒绝码映射：CP 不足 / 落点非法 / 已满星 / 策略格不对 / 打不出去 五类严格区分");

            // ---- 9. any_building_tile 的活证据（夹具卡：只在这里塞，不进正式牌堆）----
            var probeCfg = PlanningConfig.FromDict(TestLayouts.WithTransitionCamp(planningDict), units, new List<string>());
            probeCfg.Cards["probe_stack_any"] = new CardDef
            {
                Id = "probe_stack_any",
                DisplayName = "probe",
                Kind = CardKind.Build,
                CardType = "build",
                Lifecycle = CardLifecycles.Normal,
                Building = "barracks",
                TargetMode = CardTargetModes.AnyBuildingTile,
                CostCp = 1,
                Count = 1,
            };
            BoardSession probeBoard = BoardSession.Create(probeCfg, units, shellDict, layoutDict, 53, new List<string>());
            probeBoard.BeginPlanning();
            int probeBarracks = probeBoard.Arena.TileAt(1, 0);
            int probeEmpty = probeBoard.NextFillTile();
            CardInstance probe = probeBoard.Match.NewInstance("probe_stack_any", 1, false, false);
            probeBoard.Match.AddToHand(probe);
            TargetCheck anyBuildingOk = probeBoard.CheckTarget(probe.Token, probeBarracks);
            report.Expect(anyBuildingOk.Ok && anyBuildingOk.Mode == CardTargetModes.AnyBuildingTile,
                "any_building_tile：指向己方建筑格 → 合法", anyBuildingOk.Line());
            TargetCheck anyBuildingNo = probeBoard.CheckTarget(probe.Token, probeEmpty);
            report.Expect(!anyBuildingNo.Ok && anyBuildingNo.Reason == TargetReasons.NotBuildingTile,
                "反向验错：any_building_tile 指向空格 → 拒绝", anyBuildingNo.Line());

            // ---- 10. 枚举表自身 ----
            report.Expect(CardTargetModes.All.Length == 5 &&
                          CardTargetModes.IsValid(CardTargetModes.NoneGlobal) &&
                          CardTargetModes.IsValid(CardTargetModes.StrategyTile) &&
                          CardTargetModes.IsValid(CardTargetModes.FriendlyRecruitTile) &&
                          CardTargetModes.IsValid(CardTargetModes.EmptyBuildTile) &&
                          CardTargetModes.IsValid(CardTargetModes.AnyBuildingTile) &&
                          !CardTargetModes.IsValid("") && !CardTargetModes.IsValid("NONE_GLOBAL"),
                "目标模式枚举恰好 5 个、大小写敏感", string.Join(",", CardTargetModes.All));
            report.Expect(CardTargetModes.NeedsTile(CardTargetModes.StrategyTile) &&
                          !CardTargetModes.NeedsTile(CardTargetModes.NoneGlobal),
                "needs_tile 口径：指向牌要格子，全局牌不要");

            return report;
        }

        private static BoardSession CreateBrokeBoard(
            PlanningConfig planning, UnitCatalog units,
            IDictionary<string, object> shellDict, IDictionary<string, object> layoutDict)
        {
            // 夹具：把 CP 打到 0（不改数据文件，只改这一份内存配置）
            var broke = new PlanningConfig
            {
                CpStart = 0,
                CpPerPlanning = 0,
                CpCap = planning.CpCap,
                OpeningDraw = planning.OpeningDraw,
                RoundDraw = planning.RoundDraw,
                MaxHand = planning.MaxHand,
                RetainUnusedNormalCards = planning.RetainUnusedNormalCards,
                ManualDiscard = planning.ManualDiscard,
                MergeRequired = planning.MergeRequired,
                MaxStar = planning.MaxStar,
                StarCostMult = planning.StarCostMult,
                StarAttack = planning.StarAttack,
                StarHp = planning.StarHp,
                StarPop = planning.StarPop,
                StarArmorAdd = planning.StarArmorAdd,
                Cols = planning.Cols,
                Rows = planning.Rows,
                FootprintRatio = planning.FootprintRatio,
                AnchorU = planning.AnchorU,
                AnchorV = planning.AnchorV,
            };
            foreach (var kv in planning.Axes) broke.Axes[kv.Key] = kv.Value;
            foreach (var kv in planning.Buildings) broke.Buildings[kv.Key] = kv.Value;
            foreach (var kv in planning.Cards) broke.Cards[kv.Key] = kv.Value;
            foreach (var kv in planning.Strategies) broke.Strategies[kv.Key] = kv.Value;
            foreach (var kv in planning.TileStrategyTable) broke.TileStrategyTable[kv.Key] = kv.Value;
            foreach (var kv in planning.StarRoles) broke.StarRoles[kv.Key] = kv.Value;
            foreach (var kv in planning.StarTiers) broke.StarTiers[kv.Key] = kv.Value;
            broke.StartBuildings.AddRange(planning.StartBuildings);

            BoardSession board = BoardSession.Create(broke, units, shellDict, layoutDict, 97, new List<string>());
            board.BeginPlanning();
            return board;
        }

        private static CardInstance FindFree(List<CardInstance> hand)
        {
            for (int i = 0; i < hand.Count; i++)
            {
                if (hand[i].FreeThisTurn) return hand[i];
            }
            return null;
        }
    }
}
