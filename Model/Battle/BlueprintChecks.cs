using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// BATON_08 统一卡牌经济 + 建筑牌三态 + 双邻格支援专项自检（取代旧独立蓝图专项）。
    /// </summary>
    public static class BlueprintChecks
    {
        public static CheckReport Run(
            IDictionary<string, object> unitsDict,
            IDictionary<string, object> combatDict,
            IDictionary<string, object> planningDict,
            IDictionary<string, object> levelsDict,
            IDictionary<string, object> shellDict,
            IDictionary<string, object> layoutDict,
            IDictionary<string, object> encounterDict,
            IDictionary<string, object> enemiesDict,
            IDictionary<string, object> statusDict,
            IDictionary<string, object> tuningDict,
            IDictionary<string, object> runConfigDict,
            IDictionary<string, object> scrollsDict,
            IDictionary<string, object> eventsDict,
            string levelId)
        {
            var report = new CheckReport();
            var notes = new List<string>();
            CombatRules rules = CombatRules.FromDict(combatDict);
            UnitCatalog units = UnitCatalog.FromDict(unitsDict, rules, notes);
            PlanningConfig cfg = PlanningConfig.FromDict(planningDict, units, notes);
            report.Expect(notes.Count == 0, "[08] 正式 planning 配置装载零告警",
                notes.Count == 0 ? "ok" : string.Join("; ", notes.GetRange(0, Math.Min(3, notes.Count))));

            // ---------------------------------------------------------
            // A1/A2/A3 经济与初始牌组
            // ---------------------------------------------------------
            report.Expect(cfg.CpStart == 5 && cfg.CpPerPlanning == 5 && cfg.CpCap == 5,
                "[08][A1] 基准 CP = 5/5/5（不跨轮结余）",
                $"start={cfg.CpStart} per={cfg.CpPerPlanning} cap={cfg.CpCap}");
            report.Expect(cfg.OpeningDraw == 5 && cfg.RoundDraw == 5 && cfg.MaxHand == 10
                    && cfg.RetainUnusedNormalCards,
                "[08][A1] hand：opening_draw=5 / round_draw=5 / max=10 / retain_unused_normal_cards=true",
                $"open={cfg.OpeningDraw} round={cfg.RoundDraw} max={cfg.MaxHand} retain={cfg.RetainUnusedNormalCards}");

            List<string> deck = cfg.MakeDeck();
            int barracks = CountOf(deck, "build_barracks");
            int farm = CountOf(deck, "build_farm");
            int tower = CountOf(deck, "build_watchtower");
            int lumber = CountOf(deck, "build_lumber_mill");
            int train = CountOf(deck, "attack_infantry");
            int defend = CountOf(deck, "defense_watchtower");
            int warCry = CountOf(deck, "general_war_cry");
            bool deckOk = deck.Count == 8 && barracks == 2 && farm == 1 && lumber == 1 && tower == 0
                && train == 2 && defend == 1 && warCry == 1;
            report.Expect(deckOk, "[08][A2][09A] 初始牌组 8 张 = 兵营×2 + 农场×1 + 伐木场×1 + 训练×2 + 防守×1 + 战吼×1（哨塔建造牌=0）",
                $"size={deck.Count} bar={barracks} farm={farm} lumber={lumber} tower={tower} train={train} def={defend} warcry={warCry}");

            bool costsOk = Card(cfg, "build_barracks")?.CostCp == 2
                && Card(cfg, "build_farm")?.CostCp == 1
                && Card(cfg, "build_watchtower")?.CostCp == 1
                && Card(cfg, "attack_infantry")?.CostCp == 1
                && Card(cfg, "defense_watchtower")?.CostCp == 1
                && Card(cfg, "general_war_cry")?.CostCp == 1;
            bool otherCostsUntouched = Card(cfg, "build_archery_range")?.CostCp == 2
                && Card(cfg, "build_blacksmith")?.CostCp == 1
                && Card(cfg, "build_lumber_mill")?.CostCp == 1
                && Card(cfg, "build_town_hall")?.CostCp == 2;
            report.Expect(costsOk && otherCostsUntouched,
                "[08][A2] 费用：兵营 2CP（其余建筑牌维持原价；农场/伐木/训练/防守/战吼 1CP）",
                $"bar={Card(cfg, "build_barracks")?.CostCp} farm={Card(cfg, "build_farm")?.CostCp} " +
                $"tower={Card(cfg, "build_watchtower")?.CostCp} arch={Card(cfg, "build_archery_range")?.CostCp} " +
                $"smith={Card(cfg, "build_blacksmith")?.CostCp} mill={Card(cfg, "build_lumber_mill")?.CostCp} " +
                $"hall={Card(cfg, "build_town_hall")?.CostCp}");

            bool lifecycleOk = true;
            foreach (string bid in new[] { "build_barracks", "build_farm", "build_watchtower",
                "build_archery_range", "build_blacksmith", "build_lumber_mill", "build_town_hall" })
            {
                CardDef c = Card(cfg, bid);
                if (c == null || c.Lifecycle != CardLifecycles.Normal) lifecycleOk = false;
            }
            report.Expect(lifecycleOk, "[08][A3] 全部 7 张 build_* 卡 lifecycle=normal（打出进弃牌堆，不废除）");
            report.Expect(Card(cfg, "status_slime") != null && Card(cfg, "status_slime").CostCp == 1
                    && Card(cfg, "status_slime").Lifecycle == CardLifecycles.Exhaust
                    && Card(cfg, "status_slime").Ops.Count == 1 && Card(cfg, "status_slime").Ops[0].Op == "draw_cards"
                    && Math.Abs(Card(cfg, "status_slime").Ops[0].Value - 1.0) < 1e-9,
                "[08][A8] status_slime 保留 1CP / 抽 1 张 / 消耗（exhaust）",
                Card(cfg, "status_slime") == null ? "missing" :
                    $"cp={Card(cfg, "status_slime").CostCp} life={Card(cfg, "status_slime").Lifecycle} " +
                    $"ops={Card(cfg, "status_slime").Ops.Count}");

            // ---------------------------------------------------------
            // A4 / R1 / R2 三态落点（真实 BoardSession）
            // ---------------------------------------------------------
            BoardSession board = BoardSession.Create(cfg, units, shellDict, layoutDict, 2026122901, new List<string>());
            board.BeginPlanning();
            report.Expect(board.Match.PlanningIndex == 1 && board.Match.Cp == 5,
                "[08][A1] 第 1 轮规划开局 5 CP（无蓝图预扣）", $"cp={board.Match.Cp} hand={board.Match.Hand.Count}");
            report.Expect(board.Match.Hand.Count == 5, "[08][A1] 首轮抽 5 张", $"hand={board.Match.Hand.Count}");
            // 测试夹具：移除起手可能自带的建筑牌，避免同名 token 复用让 InstanceOf 指向旧副本。
            for (int hi = board.Match.Hand.Count - 1; hi >= 0; hi--)
            {
                if (board.Match.Hand[hi].DefId.StartsWith("build_", StringComparison.Ordinal))
                    board.Match.RemoveFromHand(board.Match.Hand[hi]);
            }
            board.Match.AddCp(40, true);
            int cp0 = board.Match.Cp;

            CardInstance c1 = board.Match.NewInstance("build_barracks", 1, false, false);
            board.Match.AddToHand(c1);
            int a2 = Grid9Topology.TileOf("A2");
            int a3 = Grid9Topology.TileOf("A3");
            TargetCheck chkBuild = board.CheckTarget(c1.Token, a2);
            bool buildChk = chkBuild.Ok && chkBuild.BuildOutcome == BuildOutcomes.Build
                && chkBuild.ActionsAfter == 1 && chkBuild.CostCp == 2;
            int built = board.PlaceBuild(c1.Token, a2);
            BoardBuilding b = board.BuildingAt(a2);
            bool state1 = built == a2 && b != null && b.Star == 1 && b.ActionsLeft == 1
                && board.Match.Cp == cp0 - 2 && !board.Match.Hand.Contains(c1)
                && board.Match.Discard.Contains(c1) && !board.Match.Exhaust.Contains(c1);
            report.Expect(buildChk && state1,
                "[08][A4.1] 空格落建筑牌 → 新建 1★、1 行动、扣 2CP、卡进弃牌堆（不消耗）",
                $"ok={chkBuild.Ok} outcome={chkBuild.BuildOutcome} tile={built} star={b?.Star} act={b?.ActionsLeft} " +
                $"cp={board.Match.Cp} discard={board.Match.Discard.Contains(c1)} exhaust={board.Match.Exhaust.Contains(c1)}");

            board.SpendBuildingAction(a2, "test");
            CardInstance c2 = board.Match.NewInstance("build_barracks", 1, false, false);
            board.Match.AddToHand(c2);
            TargetCheck chkUp = board.CheckTarget(c2.Token, a2);
            int cpBeforeUp = board.Match.Cp;
            int upTile = board.PlaceBuild(c2.Token, a2);
            b = board.BuildingAt(a2);
            bool state2 = upTile == a2 && b != null && b.Star == 2 && b.ActionsLeft == 0
                && board.Match.Cp == cpBeforeUp - 2 && !board.Match.Exhaust.Contains(c2);
            report.Expect(chkUp.Ok && chkUp.BuildOutcome == BuildOutcomes.Upgrade && chkUp.UpgradeToStar == 2 && state2,
                "[08][A4.2/R2] 同名 1★ + 牌 → 2★；已有 0 行动保持不变（不消耗不恢复）",
                $"ok={chkUp.Ok} outcome={chkUp.BuildOutcome} star={b?.Star} act={b?.ActionsLeft}");

            CardInstance c3 = board.Match.NewInstance("build_barracks", 1, false, false);
            board.Match.AddToHand(c3);
            TargetCheck chkUp3 = board.CheckTarget(c3.Token, a2);
            board.PlaceBuild(c3.Token, a2);
            b = board.BuildingAt(a2);
            report.Expect(chkUp3.Ok && chkUp3.BuildOutcome == BuildOutcomes.Upgrade && chkUp3.UpgradeToStar == 3
                    && b != null && b.Star == 3 && b.ActionsLeft == 0,
                "[08][A4.2] 同名 2★ + 牌 → 3★；行动仍保持 0",
                $"outcome={chkUp3.BuildOutcome} star={b?.Star} act={b?.ActionsLeft}");

            CardInstance c4 = board.Match.NewInstance("build_barracks", 1, false, false);
            board.Match.AddToHand(c4);
            TargetCheck chkExtra = board.CheckTarget(c4.Token, a2);
            board.PlaceBuild(c4.Token, a2);
            int act1 = board.ActionsLeftAt(a2);
            CardInstance c5 = board.Match.NewInstance("build_barracks", 1, false, false);
            board.Match.AddToHand(c5);
            TargetCheck chkExtra2 = board.CheckTarget(c5.Token, a2);
            board.PlaceBuild(c5.Token, a2);
            int act2 = board.ActionsLeftAt(a2);
            report.Expect(chkExtra.Ok && chkExtra.BuildOutcome == BuildOutcomes.ExtraAction && chkExtra.ActionsAfter == 1
                    && chkExtra2.Ok && chkExtra2.BuildOutcome == BuildOutcomes.ExtraAction && chkExtra2.ActionsAfter == 2
                    && act1 == 1 && act2 == 2,
                "[08][A4.3] 同名 3★ + 牌 → 本轮 +1 行动（0→1；再打一张叠加到 2）",
                $"outcome={chkExtra.BuildOutcome}/{chkExtra2.BuildOutcome} act={act1}->{act2}");

            CardInstance farmCard = board.Match.NewInstance("build_farm", 1, false, false);
            board.Match.AddToHand(farmCard);
            int cpBeforeReject = board.Match.Cp;
            TargetCheck chkReject = board.CheckTarget(farmCard.Token, a2);
            int rejectTile = board.PlaceBuild(farmCard.Token, a2);
            report.Expect(!chkReject.Ok && chkReject.Reason == TargetReasons.NotBuildingTile && rejectTile == 0
                    && board.Match.Cp == cpBeforeReject && board.Match.Hand.Contains(farmCard)
                    && board.BuildingAt(a2) != null && board.BuildingAt(a2).Star == 3,
                "[08][R1] 异名占用格：CheckTarget 拒绝 + PlaceBuild 零副作用（不扣 CP、不丢牌）",
                $"ok={chkReject.Ok} reason={chkReject.Reason} cp={board.Match.Cp} hand={board.Match.Hand.Contains(farmCard)}");

            board.EndPlanning();
            board.BeginPlanning();
            report.Expect(board.ActionsLeftAt(a2) == 1,
                "[08][A4.3] 下一轮规划开始：建筑行动重置回 1（不跨轮累积）",
                $"act={board.ActionsLeftAt(a2)}");

            board.Match.AddCp(20, true);
            CardInstance c6 = board.Match.NewInstance("build_barracks", 1, false, false);
            board.Match.AddToHand(c6);
            BuildTargets targets = board.GetValidBuildTargets(c6);
            bool targetsOk = targets.Empty.Count > 0 && targets.Empower.Contains(a2) && targets.Stack.Count == 0;
            bool a1Empty = targets.Empty.Contains(Grid9Topology.TileOf("A1"));
            bool a3Empty = targets.Empty.Contains(a3);
            report.Expect(targetsOk && a1Empty && a3Empty,
                "[08][A4] GetValidBuildTargets：空格→Empty；同名 3★→Empower；1★/2★→Stack",
                $"empty={targets.Empty.Count} stack={targets.Stack.Count} empower={targets.Empower.Count}");

            // ---------------------------------------------------------
            // D6 虚无 / 保留
            // ---------------------------------------------------------
            PlanningConfig cfgEth = PlanningConfig.FromDict(planningDict, units, new List<string>());
            CardDef cryDef = Card(cfgEth, "general_war_cry");
            if (cryDef != null) cryDef.Ethereal = true;
            BoardSession ethBoard = BoardSession.Create(cfgEth, units, shellDict, layoutDict, 2026122902, new List<string>());
            ethBoard.BeginPlanning();
            CardInstance ethCard = ethBoard.Match.NewInstance("general_war_cry", 1, false, false);
            ethBoard.Match.AddToHand(ethCard);
            ethBoard.EndPlanning();
            report.Expect(!ethBoard.Match.Hand.Contains(ethCard) && ethBoard.Match.Exhaust.Contains(ethCard)
                    && !ethBoard.Match.Discard.Contains(ethCard),
                "[08][A8] 虚无(ethereal)：结束规划仍在手牌 → 移入消耗堆（非弃牌堆）",
                $"hand={ethBoard.Match.Hand.Contains(ethCard)} exh={ethBoard.Match.Exhaust.Contains(ethCard)}");

            PlanningConfig cfgRet = PlanningConfig.FromDict(planningDict, units, new List<string>());
            cfgRet.RetainUnusedNormalCards = false;
            CardDef keepDef = Card(cfgRet, "attack_infantry");
            if (keepDef != null) keepDef.Retain = true;
            BoardSession retBoard = BoardSession.Create(cfgRet, units, shellDict, layoutDict, 2026122903, new List<string>());
            retBoard.BeginPlanning();
            CardInstance keepCard = retBoard.Match.NewInstance("attack_infantry", 1, false, false);
            CardInstance dropCard = retBoard.Match.NewInstance("defense_watchtower", 1, false, false);
            retBoard.Match.AddToHand(keepCard);
            retBoard.Match.AddToHand(dropCard);
            retBoard.EndPlanning();
            report.Expect(retBoard.Match.Hand.Contains(keepCard) && retBoard.Match.Discard.Contains(dropCard),
                "[08][D6] 全局 retain=false 时：retain 牌留手，普通牌进弃牌堆",
                $"keep={retBoard.Match.Hand.Contains(keepCard)} drop={retBoard.Match.Discard.Contains(dropCard)}");

            // ---------------------------------------------------------
            // A7 伐木场双邻格 vs 农场左优先单格
            // ---------------------------------------------------------
            var lumberRows = new[]
            {
                new[] { "barracks", "0", "1" },
                new[] { "lumber_mill", "1", "1" },
                new[] { "archery_range", "2", "1" },
            };
            PlanningConfig cfgLumber = PlanningConfig.FromDict(
                TestLayouts.WithStart(planningDict, lumberRows), units, new List<string>());
            BoardSession lumberBoard = BoardSession.Create(cfgLumber, units, shellDict, layoutDict, 2026122904, new List<string>());
            int b1 = Grid9Topology.TileOf("B1");
            int b2 = Grid9Topology.TileOf("B2");
            int b3 = Grid9Topology.TileOf("B3");
            List<SupportLink> lumberLinks = lumberBoard.AllSupportLinks(TriggerBus.OnRecruit).FindAll(
                l => l.StrategyId == "lumber_fortify");
            bool leftLink = false;
            bool rightLink = false;
            foreach (SupportLink l in lumberLinks)
            {
                if (l.FromTile == b2 && l.ToTile == b1) leftLink = true;
                if (l.FromTile == b2 && l.ToTile == b3) rightLink = true;
            }
            CellBuff buffB1 = lumberBoard.BuffAt(b1, TriggerBus.OnRecruit);
            CellBuff buffB3 = lumberBoard.BuffAt(b3, TriggerBus.OnRecruit);
            bool grantsOk = buffB1.HasGrantedCapability(TileStrategies.Fortify)
                && buffB3.HasGrantedCapability(TileStrategies.Fortify);
            report.Expect(leftLink && rightLink && lumberLinks.Count == 2 && grantsOk,
                "[08][A7] 伐木场 lumber_fortify 双邻格：左右产能建筑同时获得工事资格",
                $"links={lumberLinks.Count} left={leftLink} right={rightLink} " +
                $"b1={buffB1.HasGrantedCapability(TileStrategies.Fortify)} b3={buffB3.HasGrantedCapability(TileStrategies.Fortify)}");

            var farmRows = new[]
            {
                new[] { "barracks", "0", "1" },
                new[] { "farm", "1", "1" },
                new[] { "barracks", "2", "1" },
            };
            PlanningConfig cfgFarm = PlanningConfig.FromDict(
                TestLayouts.WithStart(planningDict, farmRows), units, new List<string>());
            BoardSession farmBoard = BoardSession.Create(cfgFarm, units, shellDict, layoutDict, 2026122905, new List<string>());
            List<SupportLink> farmLinks = farmBoard.AllSupportLinks(TriggerBus.OnRecruit).FindAll(
                l => l.StrategyId == "grain_supply");
            bool singleLeft = farmLinks.Count == 1 && farmLinks[0].FromTile == b2 && farmLinks[0].ToTile == b1;
            report.Expect(singleLeft,
                "[08][A7] 农场 grain_supply 保持左优先单格（只支援 B1，不支援 B3）",
                farmLinks.Count == 1 ? $"from={farmLinks[0].FromTile} to={farmLinks[0].ToTile}" : $"links={farmLinks.Count}");

            _ = levelId;
            _ = levelsDict;
            _ = encounterDict;
            _ = enemiesDict;
            _ = statusDict;
            _ = tuningDict;
            _ = runConfigDict;
            _ = scrollsDict;
            _ = eventsDict;
            return report;
        }

        private static CardDef Card(PlanningConfig cfg, string id)
        {
            if (cfg == null || string.IsNullOrEmpty(id)) return null;
            return cfg.Cards.TryGetValue(id, out CardDef c) ? c : null;
        }

        private static int CountOf(List<string> list, string id)
        {
            int n = 0;
            if (list != null)
                for (int i = 0; i < list.Count; i++)
                    if (string.Equals(list[i], id, StringComparison.Ordinal)) n++;
            return n;
        }
    }
}
