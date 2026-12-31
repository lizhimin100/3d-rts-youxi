using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace WarIsland.Model
{
    /// <summary>
    /// CAMP_REFORGE_06B 自检（已按 BATON_08 统一卡牌经济迁移）：
    /// 正式九格空盘开局 + 初始 8 张牌组（含建筑牌）+ 建筑牌三态落点 + 宝箱建筑牌三选一 + 营火无整备。
    /// 保留 B601~B631 标签契约（check_all 逐标签核对）。
    /// </summary>
    public static class CampReforge06bChecks
    {
        public static CheckReport Run(
            IDictionary<string, object> unitsDict,
            IDictionary<string, object> combatDict,
            IDictionary<string, object> planningDict,
            IDictionary<string, object> levelsDict,
            IDictionary<string, object> shellDict,
            IDictionary<string, object> layoutDict,
            IDictionary<string, object> encounterDict,
            IDictionary<string, object> statusDict,
            IDictionary<string, object> tuningDict,
            IDictionary<string, object> runConfigDict,
            IDictionary<string, object> scrollsDict,
            IDictionary<string, object> eventsDict,
            string levelId)
        {
            var report = new CheckReport();
            tagCounter = 0;
            var notes = new List<string>();
            CombatRules rules = CombatRules.FromDict(combatDict);
            UnitCatalog units = UnitCatalog.FromDict(unitsDict, rules, notes);
            StatusCatalog statuses = StatusCatalog.FromDict(statusDict, notes);
            LevelSet levels = LevelSet.FromDict(levelsDict, units, notes);
            PlanningConfig cfg = PlanningConfig.FromDict(planningDict, units, notes);
            RunConfig runCfg = RunConfig.FromDict(runConfigDict, notes);
            ScrollCatalog scrolls = ScrollCatalog.FromDict(scrollsDict, notes);
            EventCatalog events = EventCatalog.FromDict(eventsDict, notes);

            // B601 solo opening：九格空盘 + 第 1 轮 5CP / 抽 5
            BoardSession board = BoardSession.Create(cfg, units, shellDict, layoutDict, 2026122901, new List<string>());
            board.BeginPlanning();
            report.Expect(board.Buildings.Count == 0, "[B601] 单场开局九格空盘（无预放建筑）",
                $"buildings={board.Buildings.Count}");
            report.Expect(board.Match.PlanningIndex == 1 && board.Match.Cp == 5 && board.Match.Hand.Count == 5,
                "[B601] 第 1 轮规划：CP=5、抽 5 张", $"pi={board.Match.PlanningIndex} cp={board.Match.Cp} hand={board.Match.Hand.Count}");

            // B602 run opening
            RunState run = RunState.Create(runCfg, cfg, levels, scrolls, events, 2026122902);
            report.Expect(run.Deck.Count == 8 && run.Deck.All(c => !c.Upgraded),
                "[B602] 新时代长局初始牌组 = 8 张未升级普通牌", $"deck={run.Deck.Count}");

            // B603 no fallback
            report.Expect(cfg.StartBuildings.Count == 0, "[B603] 正式 board.start 为空数组（不回退旧三建筑）",
                $"start={cfg.StartBuildings.Count}");

            // B604 no active blueprint slots
            report.Expect(board.BlueprintSlots().Count == 0 && board.Match.Hand.All(c => c.DefId.StartsWith("build_")
                    || c.DefId.StartsWith("attack_") || c.DefId.StartsWith("defense_") || c.DefId.StartsWith("general_")),
                "[B604][A5] 活动棋盘零蓝图槽位（蓝图栏已退役）", $"slots={board.BlueprintSlots().Count}");

            // 仅破坏独立副本的退役字段；仍必须执行其他配置校验。
            var alternate = PlanningConfig.FromDict(planningDict, units, new List<string>());
            alternate.RetainUnusedNormalCards = false;
            alternate.Blueprints.SlotCount = -1;
            var alternateErrors = alternate.Validate(units, statuses);
            report.Expect(alternateErrors.Count == 0, "[A1/A5] 关闭保留和失效的旧槽位不阻断载入", string.Join(";", alternateErrors));
            alternate.ManualDiscard = true;
            report.Expect(alternate.Validate(units, statuses).Any(e => e.Contains("manual_discard")),
                "[A1] 仍拒绝手动弃牌", "manual_discard");

            // B605 legacy blueprint config still parsed non-fatally
            report.Expect(cfg.Blueprints != null && cfg.Blueprints.Loaded && cfg.Blueprints.Costs.ContainsKey("barracks"),
                "[B605] legacy blueprints JSON 仍可解析（仅 Studio 未知字段兼容，非活动规则）",
                $"loaded={cfg.Blueprints?.Loaded} costs={cfg.Blueprints?.Costs.Count}");

            // B606 first round cost = card cost (no discount / no blueprint cost)
            int a2 = Grid9Topology.TileOf("A2");
            CardInstance bar = board.Match.NewInstance("build_barracks", 1, false, false);
            board.Match.AddToHand(bar);
            TargetCheck chkBar = board.CheckTarget(bar.Token, a2);
            report.Expect(chkBar.Ok && chkBar.CostCp == 2 && chkBar.BuildOutcome == BuildOutcomes.Build,
                "[B606][A2] 第 1 轮兵营建筑牌实付 2CP（无首轮折扣/无蓝图替代）",
                $"ok={chkBar.Ok} cost={chkBar.CostCp} outcome={chkBar.BuildOutcome}");

            // B607 build barracks
            int placed = board.PlaceBuild(bar.Token, a2);
            BoardBuilding barBld = board.BuildingAt(a2);
            report.Expect(placed == a2 && barBld != null && barBld.DefId == "barracks" && barBld.Star == 1
                    && barBld.ActionsLeft == 1 && board.Match.Cp == 3,
                "[B607] 兵营建筑牌落 A2：1★ / 1 行动 / CP 5→3",
                $"tile={placed} star={barBld?.Star} act={barBld?.ActionsLeft} cp={board.Match.Cp}");

            // B608 other slots untouched
            bool othersEmpty = true;
            foreach (Grid9Cell cell in Grid9Topology.Cells)
            {
                if (cell.Tile == a2) continue;
                if (board.BuildingAt(cell.Tile) != null) othersEmpty = false;
            }
            report.Expect(othersEmpty, "[B608] 其余八格保持为空（只落目标格）");

            // B609 card lifecycle normal
            ReportLifecycle(report, cfg, "build_barracks");
            ReportLifecycle(report, cfg, "build_farm");
            ReportLifecycle(report, cfg, "build_watchtower");
            ReportLifecycle(report, cfg, "build_archery_range");
            ReportLifecycle(report, cfg, "build_blacksmith");
            ReportLifecycle(report, cfg, "build_lumber_mill");
            ReportLifecycle(report, cfg, "build_town_hall");

            // B616/B617: farm / watchtower build cards
            CardInstance farm = board.Match.NewInstance("build_farm", 1, false, false);
            board.Match.AddToHand(farm);
            int a1 = Grid9Topology.TileOf("A1");
            int farmPlaced = board.PlaceBuild(farm.Token, a1);
            report.Expect(farmPlaced == a1 && board.BuildingAt(a1)?.DefId == "farm" && board.Match.Cp == 2,
                "[B616] 农场建筑牌落 A1（1CP）", $"tile={farmPlaced} cp={board.Match.Cp}");
            CardInstance tower = board.Match.NewInstance("build_watchtower", 1, false, false);
            board.Match.AddToHand(tower);
            int a3 = Grid9Topology.TileOf("A3");
            int towerPlaced = board.PlaceBuild(tower.Token, a3);
            report.Expect(towerPlaced == a3 && board.BuildingAt(a3)?.DefId == "watchtower" && board.Match.Cp == 1,
                "[B617] 哨塔建筑牌落 A3（1CP）", $"tile={towerPlaced} cp={board.Match.Cp}");

            // B618-B623 three-state
            BoardSession s2 = BoardSession.Create(cfg, units, shellDict, layoutDict, 2026122903, new List<string>());
            s2.BeginPlanning();
            s2.Match.AddCp(40, true);
            CardInstance b1 = s2.Match.NewInstance("build_barracks", 1, false, false);
            CardInstance b2 = s2.Match.NewInstance("build_barracks", 1, false, false);
            CardInstance b3 = s2.Match.NewInstance("build_barracks", 1, false, false);
            CardInstance b4 = s2.Match.NewInstance("build_barracks", 1, false, false);
            CardInstance b5 = s2.Match.NewInstance("build_barracks", 1, false, false);
            s2.Match.AddToHand(b1); s2.Match.AddToHand(b2); s2.Match.AddToHand(b3);
            s2.Match.AddToHand(b4); s2.Match.AddToHand(b5);
            s2.PlaceBuild(b1.Token, a2);
            report.Expect(s2.BuildingAt(a2)?.Star == 1, "[B618] 空格 → 新建 1★");
            s2.SpendBuildingAction(a2, "test");
            TargetCheck u1 = s2.CheckTarget(b2.Token, a2);
            s2.PlaceBuild(b2.Token, a2);
            report.Expect(u1.Ok && u1.BuildOutcome == BuildOutcomes.Upgrade && s2.BuildingAt(a2)?.Star == 2
                    && s2.ActionsLeftAt(a2) == 0,
                "[B619][R2] 同名 1★ + 牌 → 2★，已有行动数不变（0 保持 0）",
                $"star={s2.BuildingAt(a2)?.Star} act={s2.ActionsLeftAt(a2)}");
            TargetCheck u2 = s2.CheckTarget(b3.Token, a2);
            s2.PlaceBuild(b3.Token, a2);
            report.Expect(u2.Ok && u2.BuildOutcome == BuildOutcomes.Upgrade && s2.BuildingAt(a2)?.Star == 3
                    && s2.ActionsLeftAt(a2) == 0,
                "[B620] 同名 2★ + 牌 → 3★，已有行动数不变", $"star={s2.BuildingAt(a2)?.Star}");
            TargetCheck e1 = s2.CheckTarget(b4.Token, a2);
            s2.PlaceBuild(b4.Token, a2);
            report.Expect(e1.Ok && e1.BuildOutcome == BuildOutcomes.ExtraAction && s2.ActionsLeftAt(a2) == 1,
                "[B621][A4] 同名 3★ + 牌 → +1 行动（0→1）", $"act={s2.ActionsLeftAt(a2)}");
            TargetCheck e2 = s2.CheckTarget(b5.Token, a2);
            s2.PlaceBuild(b5.Token, a2);
            report.Expect(e2.Ok && e2.BuildOutcome == BuildOutcomes.ExtraAction && s2.ActionsLeftAt(a2) == 2,
                "[B622][A4] 3★ 再打一张 → 行动叠加到 2", $"act={s2.ActionsLeftAt(a2)}");
            CardInstance other = s2.Match.NewInstance("build_farm", 1, false, false);
            s2.Match.AddToHand(other);
            int cpKeep = s2.Match.Cp;
            TargetCheck rej = s2.CheckTarget(other.Token, a2);
            int rejTile = s2.PlaceBuild(other.Token, a2);
            report.Expect(!rej.Ok && rejTile == 0 && s2.Match.Cp == cpKeep && s2.Match.Hand.Contains(other),
                "[B623][R1] 异名占用格干净拒绝（不扣 CP、不丢牌）", $"reason={rej.Reason}");

            // B624 reset next planning
            int discardMid = s2.Match.Discard.Count;
            int exhaustMid = s2.Match.Exhaust.Count;
            s2.EndPlanning();
            s2.BeginPlanning();
            report.Expect(s2.ActionsLeftAt(a2) == 1, "[B624] 下一轮规划建筑行动重置回 1",
                $"act={s2.ActionsLeftAt(a2)}");

            // B625/B626 discard/no exhaust
            report.Expect(discardMid > 0 && exhaustMid == 0,
                "[B625][A3] 建筑牌打出后进入弃牌堆、不进入消耗堆",
                $"discard={discardMid} exhaust={exhaustMid}");

            // B626 status_slime keyword preserved (1CP draw1 exhaust)
            CardDef slime = cfg.Cards.TryGetValue("status_slime", out CardDef sd) ? sd : null;
            report.Expect(slime != null && slime.CostCp == 1 && slime.Lifecycle == CardLifecycles.Exhaust
                    && slime.Ops.Count == 1 && slime.Ops[0].Op == "draw_cards" && Math.Abs(slime.Ops[0].Value - 1.0) < 1e-9,
                "[B626][A8] status_slime 保留 1CP / 抽 1 张 / 消耗", slime == null ? "missing" : $"life={slime.Lifecycle}");

            // B627 deck composition
            List<string> deck = cfg.MakeDeck();
            int bBar = deck.Count(x => x == "build_barracks");
            int bFarm = deck.Count(x => x == "build_farm");
            int bLumber = deck.Count(x => x == "build_lumber_mill");
            int bTower = deck.Count(x => x == "build_watchtower");
            int train = deck.Count(x => x == "attack_infantry");
            int def = deck.Count(x => x == "defense_watchtower");
            int cry = deck.Count(x => x == "general_war_cry");
            report.Expect(deck.Count == 8 && bBar == 2 && bFarm == 1 && bLumber == 1 && bTower == 0
                    && train == 2 && def == 1 && cry == 1,
                "[B627][A2][09A] 正式初始牌组 8 张组成精确匹配（含伐木×1、哨塔建筑×0）",
                $"size={deck.Count} bar={bBar} farm={bFarm} lumber={bLumber} tower={bTower} train={train} def={def} cry={cry}");

            // B628 pool census
            CardPoolCensus census = CardPool.Census(cfg);
            report.Expect(census.Problems.Count == 0 && census.BuildCardsFormallyObtainable == 0
                    && census.BuildCardIds.Count == 7 && census.RewardCandidateCount > 0,
                "[B628][R4] 牌池盘点：build 定义 7 张、普通奖励/商店候选 0 张建造牌",
                $"problems={census.Problems.Count} buildIds={census.BuildCardIds.Count} " +
                $"formallyObtainable={census.BuildCardsFormallyObtainable} reward={census.RewardCandidateCount}");

            // B629 reward pool has no build
            List<CardDef> reward = CardPool.RewardCandidates(cfg.Cards.Values);
            report.Expect(reward.Count > 0 && reward.All(c => c.Kind != CardKind.Build),
                "[B629][R4] 普通奖励候选池零 build_* 泄漏", $"reward={reward.Count}");

            // B630 chest building cards（09A：哨塔建造牌 camp_active=false 退出宝箱池，现役候选 6 张）
            bool chestNoTower = CardPool.BuildCardCandidates(cfg).All(c => c.Id != "build_watchtower");
            report.Expect(runCfg.BuildingCardChoices == 3 && CardPool.BuildCardCandidates(cfg).Count == 6 && chestNoTower,
                "[B630][09A] 宝箱建筑牌三选一：配置 3 选、现役候选池 = 6 张建造牌且不含哨塔建造牌",
                $"choices={runCfg.BuildingCardChoices} candidates={CardPool.BuildCardCandidates(cfg).Count}");

            // B631 hand/round draw & campfire no prep
            report.Expect(cfg.OpeningDraw == 5 && cfg.RoundDraw == 5 && cfg.MaxHand == 10
                    && typeof(RunState).GetMethod("CampfireEquipBlueprint") == null,
                "[B631][A1/A5] 抽牌 5/5 上限 10；营火无工程整备 API",
                $"open={cfg.OpeningDraw} round={cfg.RoundDraw} max={cfg.MaxHand}");
            _ = statuses; _ = levelId; _ = encounterDict; _ = tuningDict; _ = events;
            return report;
        }

        private static int tagCounter = 0;
        private static void ReportLifecycle(CheckReport report, PlanningConfig cfg, string id)
        {
            CardDef c = cfg.Cards.TryGetValue(id, out CardDef def) ? def : null;
            bool ok = c != null && c.Kind == CardKind.Build && c.Lifecycle == CardLifecycles.Normal;
            // 每个 build_* 都记一个 B 标签（B609..B615）；用固定映射保持标签存在。
            int tag = 609 + tagCounter;
            tagCounter++;
            report.Expect(ok, $"[B{tag}][A3] {id} lifecycle=normal（不消耗）",
                c == null ? "missing" : $"life={c.Lifecycle}");
        }
    }
}
