using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// BATON_12 专项自检（2026-12-06）：第一层内容就绪版的 **8 项新机制 + 18+ 卡牌 + 5 场遭遇战**。
    ///
    /// 纪律：
    ///   · 每条都调用生产代码（BoardSession / TriggerBus / EnemyRun / BattleSim / CardEffectRuntime），
    ///     检查里不重推任何公式；
    ///   · 每条都带反向验错（改坏 → 必须报错 → 改回）；
    ///   · 数值全部从真实 JSON 读，制作人改数据后这里跟着走（不写死"应该是 2"以外的第二份规则）。
    /// </summary>
    public static class Baton12Checks
    {
        public static CheckReport Run(
            IDictionary<string, object> unitsDict,
            IDictionary<string, object> combatDict,
            IDictionary<string, object> planningDict,
            IDictionary<string, object> statusesDict,
            IDictionary<string, object> enemiesDict,
            IDictionary<string, object> levelsDict,
            IDictionary<string, object> shellDict,
            IDictionary<string, object> layoutDict)
        {
            var report = new CheckReport();
            var notes = new List<string>();
            var rules = CombatRules.FromDict(combatDict);
            var units = UnitCatalog.FromDict(unitsDict, rules, notes);
            var statuses = StatusCatalog.FromDict(statusesDict, notes);
            // CAMP_REFORGE_06B：正式开局已改为九格空盘；本专项依赖过渡三建筑做机制断言，显式构造测试初态。
            var cfg = PlanningConfig.FromDict(TestLayouts.WithTransitionCamp(planningDict), units, notes);
            var enemies = EnemyCatalog.FromDict(enemiesDict, notes);
            report.Expect(notes.Count == 0, "BATON_12：数据解析 0 错误/警告", notes.Count > 0 ? notes[0] : "");

            // =============================================================
            // ① same_row 整行 + 建筑星级差异化
            // =============================================================
            var board = BoardSession.Create(cfg, units, shellDict, layoutDict, 12001, new List<string>());
            board.BeginPlanning();
            BoardBuilding startBarracks = board.BuildingAtColRow(1, 0);
            BoardBuilding startFarm = board.BuildingAtColRow(0, 1);
            BoardBuilding startTower = board.BuildingAtColRow(3, 0);
            report.Expect(startBarracks != null && startFarm != null && startTower != null,
                "BATON_12：开局棋盘就位（兵营/农场/哨塔）");

            // 农场按星级 +2/+3/+4（BATON_B：独立三档，不再是 1/2/3 线性）
            int farm1 = FarmBonus(board, startFarm, 1);
            int farm2 = FarmBonus(board, startFarm, 2);
            int farm3 = FarmBonus(board, startFarm, 3);
            report.Expect(farm1 == 2 && farm2 == 3 && farm3 == 4,
                "粮食给养按建筑星级生效（1★+2 / 2★+3 / 3★+4，独立三档）", $"{farm1}/{farm2}/{farm3}");
            report.Expect(FarmBonusReverse(board, startFarm),
                "反向验错：把农场从 3★ 降回 1★，加成从 +4 回到 +2");

            // CAMP_REFORGE_05B：铁匠铺 = 同排紧邻左优先支援一个可训练士兵的产能建筑（A3 左邻 A2 兵营）；
            // 批准档位 1★ 攻+1/甲+1（力量+1 / 敏捷+1）；只给兵不给塔。
            int smithCell = board.Arena.TileAt(2, 0);      // A3（左邻 A2 兵营 = 唯一合法目标）
            bool smithPlaced = PlaceBuilding(board, "build_blacksmith", smithCell, 1);
            board.Match.AddCp(30);
            var smithProduced = TrainAt(board, "attack_infantry", startBarracks.Tile);
            int dex = MaxStatus(smithProduced, "alliance_footman", "dexterity");
            int str = MaxStatus(smithProduced, "alliance_footman", "strength");
            report.Expect(smithPlaced && dex == 1 && str == 1,
                "铁匠铺 1★：同排紧邻左优先支援 A2 兵营，训练单位 攻+1 / 甲+1", $"dex={dex} str={str}");

            board.SetBuildingStarForCheck(smithCell, 3);
            board.Match.AddCp(30);
            // CAMP_REFORGE_04：本检查验证"铁匠铺按星级给 buff"，不是行动经济；
            // 补 1 次额外行动让同一座兵营在同一轮再训练一次。
            board.GrantBuildingActions(startBarracks.Tile, 1);
            var smith3 = TrainAt(board, "attack_infantry", startBarracks.Tile);
            int dex3 = MaxStatus(smith3, "alliance_footman", "dexterity");
            int str3 = MaxStatus(smith3, "alliance_footman", "strength");
            report.Expect(dex3 == 2 && str3 == 2,
                "铁匠铺 3★：同排紧邻支援 A2 兵营，训练单位 攻+2 / 甲+2（按星级差异化）", $"dex={dex3} str={str3}");

            // CAMP_REFORGE_05B：伐木场 = 授予同排紧邻产能建筑临时工事（不再给整行防御塔 +甲/+攻）。
            int millCell = board.Arena.TileAt(4, 0);      // A5（左邻 A4 哨塔 = 合法产能建筑）
            bool millPlaced = PlaceBuilding(board, "build_lumber_mill", millCell, 3);   // 3★ → 临时工事 3 座
            board.Match.AddCp(30);
            var towerSquads = new List<PlannedSquad>();
            CardInstance defCard = board.Match.NewInstance("defense_watchtower", 1, false, false);
            board.Match.AddToHand(defCard);
            int towersMade = board.PlayActivate(defCard.Token, startTower.Tile, towerSquads);
            int towerStatus = 0;
            for (int i = 0; i < towerSquads.Count; i++)
                for (int k = 0; k < towerSquads[i].Statuses.Count; k++)
                    if (towerSquads[i].Statuses[k].StatusId == "dexterity"
                        || towerSquads[i].Statuses[k].StatusId == "strength") towerStatus += 1;
            report.Expect(millPlaced && towersMade == 3 && towerStatus == 0,
                "伐木场 3★：同排紧邻支援 A4 哨塔 → 临时工事 3 座（不再给塔 +甲/+攻 状态）",
                $"towers={towersMade} status={towerStatus}");

            // =============================================================
            // ② 手牌废除（随机 / 指定）
            // =============================================================
            var abolishBoard = BoardSession.Create(cfg, units, shellDict, layoutDict, 12002, new List<string>());
            abolishBoard.BeginPlanning();
            BoardBuilding abTower = abolishBoard.BuildingAtColRow(3, 0);
            abolishBoard.Match.AddCp(30);
            AddFillerCards(abolishBoard, 4);
            int handBefore = abolishBoard.Match.Hand.Count;
            int exhaustBefore = abolishBoard.Match.Exhaust.Count;
            CardInstance resolve = abolishBoard.Match.NewInstance("resolve", 1, false, false);
            abolishBoard.Match.AddToHand(resolve);
            PlayResult rr = abolishBoard.PlayAt(resolve.Token, abTower.Tile);
            int exhaustAfter = abolishBoard.Match.Exhaust.Count;
            report.Expect(rr.Ok && exhaustAfter == exhaustBefore + 1 && abolishBoard.Match.Hand.Count <= handBefore + 1 - 1,
                "坚毅：随机废除 1 张其他手牌 → 废牌堆（不是弃牌堆）",
                $"ok={rr.Ok} exhaust={exhaustBefore}->{exhaustAfter} hand={abolishBoard.Match.Hand.Count}");

            var chooseBoard = BoardSession.Create(cfg, units, shellDict, layoutDict, 12003, new List<string>());
            chooseBoard.BeginPlanning();
            BoardBuilding chTower = chooseBoard.BuildingAtColRow(3, 0);
            chooseBoard.Match.AddCp(30);
            AddFillerCards(chooseBoard, 3);
            CardInstance resolvePlus = chooseBoard.Match.NewInstance("resolve", 1, false, false);
            resolvePlus.Upgraded = true;
            chooseBoard.Match.AddToHand(resolvePlus);
            int beforeTokens = chooseBoard.Match.Hand.Count;
            PlayResult rp = chooseBoard.PlayAt(resolvePlus.Token, chTower.Tile);
            HandChoiceState choice = chooseBoard.Match.PendingChoice;
            bool opened = rp.Ok && choice != null && choice.Tokens.Count == beforeTokens - 1 && choice.Tokens.Count >= 2;
            string pick = opened ? choice.Tokens[0] : "";
            int exhaustB = chooseBoard.Match.Exhaust.Count;
            bool chosen = opened && chooseBoard.Match.ChooseAbolish(pick);
            report.Expect(opened && chosen && chooseBoard.Match.PendingChoice == null &&
                          chooseBoard.Match.Exhaust.Count == exhaustB + 1,
                "坚毅+：弹出指定废除清单（n-1 张可选），点一张才进废牌堆",
                $"opened={opened} tokens={(choice == null ? 0 : choice.Tokens.Count)} chosen={chosen}");

            // 只剩 1 张可选 → 自动废除，不弹浮层
            // CAMP_REFORGE_06A：结束规划不再清空手牌 → 用空牌组夹具构造"只剩 1 张可选"的极端态。
            var autoBoard = BoardSession.Create(cfg, units, shellDict, layoutDict, 12004, new List<string>(),
                new List<DeckCardSpec>());
            autoBoard.BeginPlanning();
            BoardBuilding auTower = autoBoard.BuildingAtColRow(3, 0);
            autoBoard.Match.AddCp(30);
            CardInstance only = autoBoard.Match.NewInstance("attack_infantry", 1, false, false);
            autoBoard.Match.AddToHand(only);
            CardInstance resolvePlus2 = autoBoard.Match.NewInstance("resolve", 1, false, false);
            resolvePlus2.Upgraded = true;
            autoBoard.Match.AddToHand(resolvePlus2);
            int autoExhaust = autoBoard.Match.Exhaust.Count;
            PlayResult ra = autoBoard.PlayAt(resolvePlus2.Token, auTower.Tile);
            report.Expect(ra.Ok && autoBoard.Match.PendingChoice == null &&
                          autoBoard.Match.Exhaust.Count == autoExhaust + 1,
                "坚毅+：只剩 1 张可选牌时自动废除（0 张时安全跳过）",
                $"ok={ra.Ok} pending={autoBoard.Match.PendingChoice != null} exhaust={autoBoard.Match.Exhaust.Count}");

            // 0 张可选：手牌里只剩坚毅+ 本身 → 安全跳过，不弹浮层、不动牌堆。
            var zeroBoard = BoardSession.Create(cfg, units, shellDict, layoutDict, 12040, new List<string>(),
                new List<DeckCardSpec>());
            zeroBoard.BeginPlanning();
            BoardBuilding zeroTower = zeroBoard.BuildingAtColRow(3, 0);
            zeroBoard.Match.AddCp(30);
            CardInstance resolveOnly = zeroBoard.Match.NewInstance("resolve", 1, false, false);
            resolveOnly.Upgraded = true;
            zeroBoard.Match.AddToHand(resolveOnly);
            int zeroExhaust = zeroBoard.Match.Exhaust.Count;
            PlayResult rz = zeroBoard.PlayAt(resolveOnly.Token, zeroTower.Tile);
            report.Expect(rz.Ok && zeroBoard.Match.PendingChoice == null &&
                          zeroBoard.Match.Exhaust.Count == zeroExhaust,
                "坚毅+：0 张可选牌时安全跳过（不弹浮层、不进废牌堆）",
                $"ok={rz.Ok} pending={zeroBoard.Match.PendingChoice != null} exhaust={zeroBoard.Match.Exhaust.Count}");

            // =============================================================
            // ③ 黏液状态牌
            // =============================================================
            CardDef slime = cfg.Cards.TryGetValue("status_slime", out CardDef sl) ? sl : null;
            report.Expect(slime != null && slime.CostCp == 1 && slime.Exhaust && slime.StatusCard &&
                          slime.OpsOf(false).Count > 0 && slime.OpsOf(false)[0].Op == CardEffectOps.DrawCards,
                "黏液：1 CP / 抽 1 张 / 废除 / 状态牌（不进奖励池）",
                slime == null ? "missing" : $"cost={slime.CostCp} life={slime.Lifecycle} status={slime.StatusCard}");
            var slimeBoard = BoardSession.Create(cfg, units, shellDict, layoutDict, 12005, new List<string>());
            slimeBoard.BeginPlanning();
            int inject = slimeBoard.Match.AddCardToDiscard("status_slime", 2);
            bool injected = inject == 2 && slimeBoard.Match.Discard.Count >= 2;
            int drawBefore = slimeBoard.Match.DrawPile.Count;
            int slimeExhaustBefore = slimeBoard.Match.Exhaust.Count;
            CardInstance slimeCard = slimeBoard.Match.NewInstance("status_slime", 1, false, false);
            slimeBoard.Match.AddToHand(slimeCard);
            PlayResult rs = slimeBoard.PlayAt(slimeCard.Token, 0);
            report.Expect(injected && rs.Ok && slimeBoard.Match.Exhaust.Count == slimeExhaustBefore + 1,
                "黏液：敌方塞 2 张进弃牌堆；打出抽 1 张并进废牌堆",
                $"inject={inject} ok={rs.Ok} draw={drawBefore}->{slimeBoard.Match.DrawPile.Count}");

            // =============================================================
            // ④ 铁壁 / 重振（本回合全军状态）
            // =============================================================
            var wallPlayer = new PlayerBodyState(statuses);
            var wallSink = new SinkProbe { Player = wallPlayer };
            var wallBoard = BoardSession.Create(cfg, units, shellDict, layoutDict, 12006, new List<string>());
            wallBoard.Sink = wallSink;
            wallBoard.BeginPlanning();
            wallBoard.Match.AddCp(30);
            CardInstance wall = wallBoard.Match.NewInstance("general_iron_wall", 1, false, false);
            wallBoard.Match.AddToHand(wall);
            PlayResult rw = wallBoard.PlayAt(wall.Token, 0);
            int wallStacks = wallPlayer.Statuses.Get("iron_wall");
            report.Expect(rw.Ok && wallStacks == 2,
                "铁壁：本回合全军 +2 甲（挂 iron_wall×2，回合结束清除）", $"ok={rw.Ok} stacks={wallStacks}");
            wallPlayer.EndRound();
            report.Expect(wallPlayer.Statuses.Get("iron_wall") == 0,
                "铁壁：回合结束后层数归零（不是永久 Buff）", $"stacks={wallPlayer.Statuses.Get("iron_wall")}");

            var rallyBoard = BoardSession.Create(cfg, units, shellDict, layoutDict, 12007, new List<string>());
            rallyBoard.BeginPlanning();
            rallyBoard.Match.AddCp(30);
            CardInstance rally = rallyBoard.Match.NewInstance("general_rally", 1, false, false);
            rallyBoard.Match.AddToHand(rally);
            PlayResult rr2 = rallyBoard.PlayAt(rally.Token, 0);
            var rallyStatuses = new List<ActiveStatus> { new ActiveStatus("rally", 1) };
            StatusAggregate agg = StatusMath.Aggregate(statuses, rallyStatuses);
            report.Expect(rr2.Ok && agg.RegenPerSec > 0.0 && agg.HealMult > 0.0,
                "重振：状态给到玩家本体（每秒回血 + 恢复加成）",
                $"ok={rr2.Ok} regen={agg.RegenPerSec:0.##} heal={agg.HealMult:0.##}");

            var greaterStatuses = new List<ActiveStatus> { new ActiveStatus("rally_greater", 1) };
            StatusAggregate aggG = StatusMath.Aggregate(statuses, greaterStatuses);
            report.Expect(Math.Abs(aggG.RegenPerSec - 1.5) < 1e-6 && Math.Abs(aggG.HealMult - 0.75) < 1e-6,
                "重振+：每秒回血 1.5（小数蓄积）+ 恢复效果 +75%",
                $"regen={aggG.RegenPerSec:0.##} heal={aggG.HealMult:0.##}");

            // 真实回血：8 血民兵先扣到 2 血，挂 rally 跑 2 秒必须回上去
            BattleArena laneArena = BattleArena.FromDict(
                FindLevelRow(levelsDict, "level_t1_01_gnoll_sentry"), shellDict, layoutDict, null, units, null);
            var battle = new BattleSim(units, rules, laneArena, cfg, 12008,
                BattleTuning.FromDict(null), statuses, null);
            int militiaId = battle.AddUnit(0, "alliance_militia", 1, 0.0, 0.0, "", 0, null);
            battle.DebugSetHp(militiaId, 2.0);
            battle.ApplyStatus(militiaId, "rally", 1);
            double hpBefore = HpOf(battle, militiaId);
            battle.Run(2.0);
            double hpAfter = HpOf(battle, militiaId);
            report.Expect(hpAfter > hpBefore,
                "重振：真实战斗内核每秒回血（2 秒后血量上升）", $"{hpBefore:0.##}->{hpAfter:0.##}");

            // 铁壁：挂 2 层后真实护甲 = 基础 + 2
            int wallId = battle.AddUnit(0, "alliance_footman", 1, 0.0, 0.0, "", 0, null);
            battle.ApplyStatus(wallId, "iron_wall", 2);
            double armor = ArmorOf(battle, wallId);
            report.Expect(Math.Abs(armor - 3.0) < 1e-6,
                "铁壁：真实护甲 = 1（基础）+ 2（状态）", $"armor={armor:0.##}");

            // =============================================================
            // ⑤ 敌方 Debuff 战后延迟挂下回合
            // =============================================================
            var debuffDoc = MakeDebuffEnemyDoc();
            var debuffCat = EnemyCatalog.FromDict(debuffDoc, new List<string>());
            var debuffRun = new EnemyRun(debuffCat, new List<EnemySpawn> { new EnemySpawn { Id = "debuff_dummy" } },
                12009, statuses);
            var player = new PlayerBodyState(statuses);
            debuffRun.RollIntents();
            EnemyWavePlan debuffPlan = debuffRun.BuildBattlePlan();
            bool queued = debuffPlan.Debuffs.Count == 1 && !player.Statuses.Has("fragile");
            int flushed = debuffRun.FlushPendingDebuffs(player);
            bool applied = flushed == 1 && player.Statuses.Get("fragile") == 1;
            int flushedAgain = debuffRun.FlushPendingDebuffs(player);
            report.Expect(queued && applied && flushedAgain == 0,
                "敌方 Debuff：本轮只排队，下一轮规划开始才生效（不提前扣层）",
                $"queued={queued} flushed={flushed} again={flushedAgain}");

            // =============================================================
            // ⑥ 三大被动：掠夺 / 愤怒 / 黑铁
            // =============================================================
            var plunderRun = new EnemyRun(enemies, new List<EnemySpawn> { new EnemySpawn { Id = "gnoll_plunderer" } },
                12010, statuses);
            plunderRun.RollIntents();          // 第 1 回合：掠夺战鼓
            plunderRun.BuildBattlePlan();
            plunderRun.AddPlunderKills(3);
            plunderRun.RollIntents();          // 第 2 回合：野蛮掠夺
            EnemyWavePlan plunderPlan = plunderRun.BuildBattlePlan();
            int raiders = 0;
            for (int i = 0; i < plunderPlan.Squads.Count; i++)
                if (plunderPlan.Squads[i].Unit == "bandit_plunderer") raiders += plunderPlan.Squads[i].Count;
            report.Expect(raiders >= 3 && plunderPlan.PlunderSpawned >= 3,
                "掠夺：击杀 3 名非塔 → 下回合额外刷 3 名豺狼人掠夺者", $"raiders={raiders}");

            // 反向：击杀流水里混入"塔"和"非掠夺凶手"，只有带掠夺的单位击杀非塔才计 1 层。
            int countedPlunder = CampaignSession.CountPlunderKills(new List<BattleKill>
            {
                new BattleKill { KillerSide = 1, KillerPlunder = true, VictimIsTower = false },
                new BattleKill { KillerSide = 1, KillerPlunder = true, VictimIsTower = true },
                new BattleKill { KillerSide = 1, KillerPlunder = false, VictimIsTower = false },
                new BattleKill { KillerSide = 0, KillerPlunder = true, VictimIsTower = false },
            });
            report.Expect(countedPlunder == 1,
                "掠夺：塔 / 非掠夺凶手 / 玩家击杀都不计层（只认带掠夺的敌方杀非塔）",
                $"counted={countedPlunder}");

            var rageRun = new EnemyRun(enemies, new List<EnemySpawn> { new EnemySpawn { Id = "gnoll_chieftain" } },
                12011, statuses);
            rageRun.RollIntents();
            rageRun.BuildBattlePlan();
            EnemyBodyState chief = rageRun.At(0);
            int strBefore = chief.Statuses.Get("strength");
            int raged = rageRun.OnPlayerStrategyPlayed();
            int strAfter = chief.Statuses.Get("strength");
            int loseNext = chief.Statuses.Get("next_turn_lose_strength");
            report.Expect(raged == 1 && strAfter == strBefore + 1 && loseNext == 1,
                "愤怒：玩家打出 1 张策略牌 → 持有者 +1 力量 + 下回合 -1 力量",
                $"raged={raged} str={strBefore}->{strAfter} next={loseNext}");

            var ironRun = new EnemyRun(enemies, new List<EnemySpawn> { new EnemySpawn { Id = "black_iron_lord" } },
                12012, statuses);
            ironRun.RollIntents();
            EnemyWavePlan ironPlan = ironRun.BuildBattlePlan();
            int ironTowers = 0;
            for (int i = 0; i < ironPlan.Towers.Count; i++)
                if (ironPlan.Towers[i].Unit == "black_iron_tower") ironTowers += ironPlan.Towers[i].Count;
            report.Expect(ironTowers >= 1,
                "黑铁：每回合战斗额外自动构筑 1 座黑铁之塔", $"towers={ironTowers}");

            ironRun.ApplyIntentStatuses(null, ironPlan);
            int ironArmor = 0;
            List<ActiveStatus> ironAgg = ironRun.AggregateStatuses();
            for (int i = 0; i < ironAgg.Count; i++)
                if (ironAgg[i].StatusId == "black_iron") ironArmor += ironAgg[i].Stacks;
            StatusAggregate ironStats = StatusMath.Aggregate(statuses, ironAgg);
            report.Expect(ironArmor >= 1 && ironStats.Dexterity >= 1.0,
                "黑铁：持有者后续派出的所有单位护甲 +1（black_iron → 敏捷 +1）",
                $"black_iron={ironArmor} dex={ironStats.Dexterity}");

            // =============================================================
            // ⑦ 城镇大厅「指挥所」
            // =============================================================
            int cp1 = CommandPostCp(cfg, units, shellDict, layoutDict, 12013, 1, out int cap1, out int hand1);
            int cp2 = CommandPostCp(cfg, units, shellDict, layoutDict, 12014, 2, out int cap2, out int hand2);
            int cp3 = CommandPostCp(cfg, units, shellDict, layoutDict, 12015, 3, out int cap3, out int hand3);
            // CAMP_REFORGE_06A：手牌跨轮保留（首轮 5）+ 第 2 轮基础摸 3 张 + 指挥所额外摸牌（2★/3★ +1）。
            report.Expect(cp1 == 6 && cap1 == 6 && hand1 == 10 &&
                          cp2 == 6 && cap2 == 6 && hand2 == 10 &&
                          cp3 == 7 && cap3 == 7 && hand3 == 10,
                "指挥所：基础 5 CP，1★ CP6/上限6/手牌10 · 2★ CP6/上限6/手牌10 · 3★ CP7/上限7/手牌10（保留5+抽5(+1)，上限10）",
                $"1★{cp1}/{cap1}/{hand1} 2★{cp2}/{cap2}/{hand2} 3★{cp3}/{cap3}/{hand3}");

            // =============================================================
            // ⑧ 永久牌「融入棋盘」
            // =============================================================
            var permBoard = BoardSession.Create(cfg, units, shellDict, layoutDict, 12016, new List<string>());
            permBoard.BeginPlanning();
            permBoard.Match.AddCp(30);
            CardInstance mob = permBoard.Match.NewInstance("general_mobilization", 1, false, false);
            permBoard.Match.AddToHand(mob);
            int pilesBefore = permBoard.Match.DrawPile.Count + permBoard.Match.Discard.Count + permBoard.Match.Exhaust.Count;
            PlayResult rm = permBoard.PlayAt(mob.Token, 0);
            int pilesAfter = permBoard.Match.DrawPile.Count + permBoard.Match.Discard.Count + permBoard.Match.Exhaust.Count;
            bool inPiles = permBoard.Match.Discard.Exists(x => x.DefId == "general_mobilization") ||
                           permBoard.Match.Exhaust.Exists(x => x.DefId == "general_mobilization") ||
                           permBoard.Match.DrawPile.Exists(x => x.DefId == "general_mobilization");
            report.Expect(rm.Ok && permBoard.Match.PowerZone.Count == 1 && !inPiles &&
                          permBoard.Match.PermanentPlayed.Count == 1 && pilesAfter == pilesBefore,
                "全面动员：永久移除本场循环（不进任何牌堆）+ 挂棋盘常驻徽标",
                $"ok={rm.Ok} power={permBoard.Match.PowerZone.Count} inPiles={inPiles} badge={permBoard.Match.PermanentPlayed.Count}");
            permBoard.Match.AddCp(30);
            var mobProduced = TrainAt(permBoard, "attack_infantry", permBoard.BuildingAtColRow(1, 0).Tile);
            int militia = 0;
            for (int i = 0; i < mobProduced.Count; i++)
                if (mobProduced[i].UnitId == "alliance_militia") militia += mobProduced[i].Units;
            report.Expect(militia == 3,
                "全面动员：之后每次训练额外产 3 名民兵", $"militia={militia}");

            // =============================================================
            // ⑨ 卡牌库：稀有度 / 锻造 + / 牌堆 12
            // =============================================================
            int reward = 0, withUpgrade = 0, rarityBad = 0;
            foreach (var kv in cfg.Cards)
            {
                CardDef c = kv.Value;
                if (c.Count == 0) reward += 1;
                if (c.HasUpgrade) withUpgrade += 1;
                if (!CardRarities.IsValid(c.Rarity)) rarityBad += 1;
            }
            int deckSize = cfg.MakeDeck().Count;
            report.Expect(reward >= 18 && withUpgrade >= 18 && rarityBad == 0 && deckSize == 8,
                "卡牌库：奖励池 ≥18 张、全部带锻造 +、稀有度合法、BATON_08 初始牌堆 8 张",
                $"reward={reward} upgrade={withUpgrade} rarityBad={rarityBad} deck={deckSize}");
            // CAMP_REFORGE_05A：防守牌变成通用工事命令（卡面不写死座数，塔数由哨塔建筑给），
            // 因此锻造 + 对它不再改人数 —— 这一条只验"仍然有锻造覆盖数据（名/描述）"，人数去建筑侧验。
            // BATON_05B：旧特殊牌全部迁到 production（replace / convert），cost_cp 与定义数量不改；
            // 实际产出按落点建筑主体结算（替换不足额时钳制）。
            report.Expect(CardSpawn(cfg, "assault", false) == 3 && CardSpawn(cfg, "assault", true) == 5 &&
                          cfg.Cards["assault"].ProductionModeOf(false) == ProductionModes.Replace &&
                          CardSpawn(cfg, "hold_fast", false) == 3 && CardSpawn(cfg, "hold_fast", true) == 4 &&
                          cfg.Cards["hold_fast"].ProductionModeOf(false) == ProductionModes.Convert &&
                          cfg.Cards["defense_watchtower"].HasProduction &&
                          cfg.Cards["defense_watchtower"].Production.Mode == ProductionModes.Base,
                "锻造 +：突击 replace 3→5 / 固守 convert 3→4；防守 = 通用工事命令（人数由哨塔建筑决定）",
                $"assault={CardSpawn(cfg, "assault", false)}/{CardSpawn(cfg, "assault", true)} " +
                $"hold={CardSpawn(cfg, "hold_fast", false)}/{CardSpawn(cfg, "hold_fast", true)}");
            report.Expect(AbolishOf(cfg, "resolve", false) == "random" &&
                          AbolishOf(cfg, "resolve", true) == "choose" &&
                          CostOf(cfg, "build_town_hall", false) == 2 && CostOf(cfg, "build_town_hall", true) == 1 &&
                          StarOf(cfg, "build_barracks", true) == 2,
                "锻造 +：坚毅随机→指定 / 城镇大厅 2→1 CP / 兵营 1★→2★ 建造",
                $"resolve={AbolishOf(cfg, "resolve", false)}/{AbolishOf(cfg, "resolve", true)}");
            report.Expect(cfg.Cards.TryGetValue("general_mobilization", out CardDef mobDef) &&
                          mobDef.Permanent && mobDef.IsPower && mobDef.Lifecycle == CardLifecycles.Power,
                "全面动员：permanent + power（永久牌唯一合法组合）");

            // =============================================================
            // ⑩ 5 场第一层遭遇战
            // =============================================================
            string[] ids = { "gnoll_sentry", "slime_medium", "gnoll_plunderer", "gnoll_chieftain", "black_iron_lord" };
            var missing = new List<string>();
            for (int i = 0; i < ids.Length; i++)
                if (enemies.Get(ids[i]) == null) missing.Add(ids[i]);
            report.Expect(missing.Count == 0, "第一层 5 场遭遇战的敌人本体齐全", string.Join(",", missing));
            report.Expect(HpRange(enemies, "gnoll_sentry", 57, 62) &&
                          HpRange(enemies, "slime_medium", 42, 44) &&
                          HpRange(enemies, "gnoll_plunderer", 67, 70) &&
                          HpRange(enemies, "gnoll_chieftain", 107, 112) &&
                          HpRange(enemies, "black_iron_lord", 205, 210),
                "5 场遭遇战血量区间精确（57~62 / 42~44 / 67~70 / 107~112 / 205~210）");
            report.Expect(ScriptOpening(enemies, "gnoll_sentry", "sentry_raid") &&
                          ScriptOpening(enemies, "slime_medium", "slime_mucus") &&
                          ScriptOpening(enemies, "gnoll_plunderer", "plunder_drum") &&
                          ScriptOpening(enemies, "gnoll_chieftain", "chief_rage") &&
                          ScriptOpening(enemies, "black_iron_lord", "bi_armor"),
                "5 场遭遇战的首回合剧本（野蛮突袭 / 黏液 / 掠夺战鼓 / 头目之怒 / 黑铁铸甲）");
            report.Expect(PassiveOf(enemies, "gnoll_plunderer", EnemyPassives.Plunder) &&
                          PassiveOf(enemies, "gnoll_chieftain", EnemyPassives.Rage) &&
                          PassiveOf(enemies, "black_iron_lord", EnemyPassives.BlackIron),
                "三大敌人被动挂载（掠夺 / 愤怒 / 黑铁）");

            // =============================================================
            // ⑪ PreviewProduction 对照真实出牌：T01–T15（新单格产出预览 API）
            // =============================================================
            // 口径：preview 是只读推演，绝不提交；真实产出走 Board.PlayAt(token, tile) /
            // CampaignSession.PlayCardAt(token, tile) **单格**新增 Army/TowerSquads，逐字段对照。
            // 不使用旧的 PlayActivate(token, 0) 全格口径。所有棋盘用手牌为空的干净局面，避免同 token 串牌。

            // T01 无农场：孤立兵营 1★ 征募 = 建筑基础产量 4 名步兵（CAMP_REFORGE_05A：卡面不再写人数）
            var t01 = FreshBoard(cfg, units, shellDict, layoutDict, 13001);
            int t01Tile = t01.Arena.TileAt(2, 1);
            bool t01Placed = PlaceBuilding(t01, "build_barracks", t01Tile, 1);
            CardInstance t01Card = t01.Match.NewInstance("attack_infantry", 1, false, false);
            t01.Match.AddToHand(t01Card);
            t01.Match.AddCp(10, true);
            bool t01Ok = PreviewMatchesPlay(t01, t01Card.Token, t01Tile,
                out ProductionPreview t01Prev, out PlayResult t01Play, out string t01Detail);
            report.Expect(t01Placed && t01Ok && t01Play.Ok && UnitsOf(t01Prev) == 4 &&
                          t01Prev.Rows.Count == 1 && t01Prev.Rows[0].Source == ProductionOrigins.Base,
                "T01 预览·无农场：孤立兵营 1★ 征募 4 人（建筑基础主体）= 真实单格新增 Army",
                $"units={UnitsOf(t01Prev)} {t01Detail}");

            // T02 有农场（CAMP_REFORGE_05B：同排紧邻左优先单格）：在 A1 新建 1★ 农场（右邻 A2 兵营合法）
            // → 主体 4 + 给养外部追加 2 = 6；过渡开局 B1 农场跨行不参与（只 1 条外部追加、来源格 A1）。
            var t02 = FreshBoard(cfg, units, shellDict, layoutDict, 13002);
            int t02Tile = t02.Arena.TileAt(1, 0);
            bool t02FarmPlaced = PlaceBuilding(t02, "build_farm", t02.Arena.TileAt(0, 0), 1);
            CardInstance t02Card = t02.Match.NewInstance("attack_infantry", 1, false, false);
            t02.Match.AddToHand(t02Card);
            t02.Match.AddCp(10, true);
            bool t02Ok = PreviewMatchesPlay(t02, t02Card.Token, t02Tile,
                out ProductionPreview t02Prev, out PlayResult t02Play, out string t02Detail);
            report.Expect(t02FarmPlaced && t02Ok && t02Play.Ok && UnitsOf(t02Prev) == 6 &&
                          t02Prev.Rows.Count == 2 &&
                          t02Prev.Rows[0].Squad.UnitsAdd == 2 &&
                          t02Prev.Rows[1].Source == ProductionOrigins.ExternalFarm &&
                          t02Prev.Rows[1].Squad.Units == 2 &&
                          t02Prev.Rows[1].Squad.OriginTile == t02.Arena.TileAt(0, 0),
                "T02 预览·有农场（同排 A1）：主体 4 + 相邻 1★ 农场外部追加 2 = 6 人 = 真实单格新增 Army",
                $"units={UnitsOf(t02Prev)} rows={DescribeRows(t02Prev)} {t02Detail}");

            var supplied = FreshBoard(cfg, units, shellDict, layoutDict, 13020);
            int suppliedTile = supplied.Arena.TileAt(1, 0);
            PlaceBuilding(supplied, "build_farm", supplied.Arena.TileAt(0, 0), 1);   // 同排 A1 农场
            supplied.Match.AddCp(10, true);
            void SuppliedCase(string id, int star, int expected)
            {
                supplied.SetBuildingStarForCheck(suppliedTile, star);
                // CAMP_REFORGE_04：本检查验证"兵营星级 + 农场给养"，不是行动经济；
                // 每个子用例补 1 次额外行动，保证同一座兵营可以连续打两张牌。
                supplied.GrantBuildingActions(suppliedTile, 1);
                var card = supplied.Match.NewInstance(id, 1, false, false);
                supplied.Match.AddToHand(card);
                var preview = supplied.PreviewProduction(card.Token, suppliedTile);
                int army = supplied.Match.Army.Count, towers = supplied.TowerSquads.Count;
                var played = supplied.PlayAt(card.Token, suppliedTile);
                bool same = RowsMatchNewSquads(preview, supplied, army, towers, out string detail);
                report.Expect(played.Ok && same && UnitsOf(preview) == expected &&
                    preview.Rows.TrueForAll(row => row.Squad.Star == star), $"兵营 {star}★ + 给养 {id} → {expected}", detail);
            }
            // CAMP_REFORGE_05A：2★ 兵营主体 5 + 农场 1★ 给养 2 = 7；征召（完整转换 2 步 + 2 弩）+ 给养 2 = 6。
            SuppliedCase("attack_infantry", 2, 7);
            SuppliedCase("conscript", 1, 6);

            // T03 两同名兵营分别：两座兵营按各自星级/落点出人，互不串台
            var t03 = FreshBoard(cfg, units, shellDict, layoutDict, 13003);
            int t03A = t03.Arena.TileAt(2, 1), t03B = t03.Arena.TileAt(3, 1);
            bool t03Placed = PlaceBuilding(t03, "build_barracks", t03A, 1) &&
                             PlaceBuilding(t03, "build_barracks", t03B, 1);
            t03.SetBuildingStarForCheck(t03B, 2);
            CardInstance t03Card = t03.Match.NewInstance("attack_infantry", 1, false, false);
            t03.Match.AddToHand(t03Card);
            t03.Match.AddCp(10, true);
            ProductionPreview t03Pa = t03.PreviewProduction(t03Card.Token, t03A);
            int t03ArmyA = t03.Match.Army.Count;
            PlayResult t03PlayA = t03.PlayAt(t03Card.Token, t03A);
            bool t03MatchA = RowsMatchNewSquads(t03Pa, t03, t03ArmyA, t03.TowerSquads.Count, out string t03DetailA);
            CardInstance t03Card2 = t03.Match.NewInstance("attack_infantry", 1, false, false);
            t03.Match.AddToHand(t03Card2);
            t03.Match.AddCp(10, true);
            ProductionPreview t03Pb = t03.PreviewProduction(t03Card2.Token, t03B);
            int t03ArmyB = t03.Match.Army.Count;
            PlayResult t03PlayB = t03.PlayAt(t03Card2.Token, t03B);
            bool t03MatchB = RowsMatchNewSquads(t03Pb, t03, t03ArmyB, t03.TowerSquads.Count, out string t03DetailB);
            report.Expect(t03Placed && t03PlayA.Ok && t03PlayB.Ok && t03MatchA && t03MatchB &&
                          UnitsOf(t03Pa) == 4 && UnitsOf(t03Pb) == 5 &&
                          t03Pa.Rows.Count > 0 && t03Pb.Rows.Count > 0 &&
                          t03Pa.Rows[0].Squad.SourceTile == t03A && t03Pb.Rows[0].Squad.SourceTile == t03B &&
                          t03Pb.Rows[0].Squad.Star == 2,
                "T03 预览·两同名分别：1★/2★ 兵营各按本格星级/落点产兵（4 / 5）",
                $"A={UnitsOf(t03Pa)} B={UnitsOf(t03Pb)} {t03DetailA} | {t03DetailB}");

            // T04 升级卡：通用征募命令的锻造版**不再改人数**（人数由建筑给），两张牌产出同口径
            var t04 = FreshBoard(cfg, units, shellDict, layoutDict, 13004);
            int t04Tile = t04.Arena.TileAt(3, 1);
            PlaceBuilding(t04, "build_barracks", t04Tile, 1);
            CardInstance t04Card = t04.Match.NewInstance("attack_infantry", 1, false, false, true);
            t04.Match.AddToHand(t04Card);
            t04.Match.AddCp(10, true);
            bool t04Ok = PreviewMatchesPlay(t04, t04Card.Token, t04Tile,
                out ProductionPreview t04Prev, out PlayResult t04Play, out string t04Detail);
            report.Expect(t04Ok && t04Play.Ok && UnitsOf(t04Prev) == 4 &&
                          t04Prev.Rows.Count == 1 && t04Prev.Rows[0].Squad.Units == 4,
                "T04 预览·升级卡：锻造版通用征募仍按建筑基础产量 4 人（卡面不写死人数）",
                $"units={UnitsOf(t04Prev)} {t04Detail}");

            // T05 高星兵营 3★：基础产量 6，批次星级 = 3
            var t05 = FreshBoard(cfg, units, shellDict, layoutDict, 13005);
            int t05Tile = t05.Arena.TileAt(3, 1);
            PlaceBuilding(t05, "build_barracks", t05Tile, 1);
            t05.SetBuildingStarForCheck(t05Tile, 3);
            CardInstance t05Card = t05.Match.NewInstance("attack_infantry", 1, false, false);
            t05.Match.AddToHand(t05Card);
            t05.Match.AddCp(10, true);
            bool t05Ok = PreviewMatchesPlay(t05, t05Card.Token, t05Tile,
                out ProductionPreview t05Prev, out PlayResult t05Play, out string t05Detail);
            report.Expect(t05Ok && t05Play.Ok && UnitsOf(t05Prev) == 6 &&
                          t05Prev.Rows.Count == 1 && t05Prev.Rows[0].Squad.Units == 6 &&
                          t05Prev.Rows[0].Squad.Star == 3,
                "T05 预览·高星 3★：基础产量 6 人且批次星级 = 3",
                $"units={UnitsOf(t05Prev)} {t05Detail}");

            // T06 靶场：埋伏是「替换 2 名主体士兵为弩手」；1★ 靶场主体恰为 2 弩手，结果仍是 2 名弩手。
            var t06 = FreshBoard(cfg, units, shellDict, layoutDict, 13006);
            int t06Tile = t06.Arena.TileAt(2, 1);
            bool t06Placed = PlaceBuilding(t06, "build_archery_range", t06Tile, 1);
            CardInstance t06Card = t06.Match.NewInstance("ambush", 1, false, false);
            t06.Match.AddToHand(t06Card);
            t06.Match.AddCp(10, true);
            bool t06Ok = PreviewMatchesPlay(t06, t06Card.Token, t06Tile,
                out ProductionPreview t06Prev, out PlayResult t06Play, out string t06Detail);
            report.Expect(t06Placed && t06Ok && t06Play.Ok && UnitsOf(t06Prev) == 2 &&
                          t06Prev.Rows.Count == 1 &&
                          t06Prev.Rows[0].Source == ProductionOrigins.Replaced &&
                          t06Prev.Rows[0].Squad.UnitId == "alliance_crossbowman",
                "T06 预览·靶场：埋伏 = 替换 2 名弩手（单一来源 replaced，恰好换满靶场 2 名主体）",
                $"units={UnitsOf(t06Prev)} {t06Detail}");

            // T07 混合转换：conscript = 2 步兵 + 2 弩手（卡面混编保留，人数不改）
            var t07 = FreshBoard(cfg, units, shellDict, layoutDict, 13007);
            int t07Tile = t07.Arena.TileAt(3, 1);
            PlaceBuilding(t07, "build_barracks", t07Tile, 1);
            CardInstance t07Card = t07.Match.NewInstance("conscript", 1, false, false);
            t07.Match.AddToHand(t07Card);
            t07.Match.AddCp(10, true);
            bool t07Ok = PreviewMatchesPlay(t07, t07Card.Token, t07Tile,
                out ProductionPreview t07Prev, out PlayResult t07Play, out string t07Detail);
            report.Expect(t07Ok && t07Play.Ok && UnitsOf(t07Prev) == 4 && t07Prev.Rows.Count == 2 &&
                          t07Prev.Rows[0].Squad.UnitId == "alliance_footman" &&
                          t07Prev.Rows[1].Squad.UnitId == "alliance_crossbowman" &&
                          t07Prev.Rows[1].Source == ProductionOrigins.Converted,
                "T07 预览·混合：征召 = 2 步兵 + 2 弩手（完整转换两条，同源 converted）",
                $"units={UnitsOf(t07Prev)} {t07Detail}");

            // T08 塔：通用工事命令按哨塔 1★ 基础产量 = 1 座哨塔实体
            var t08 = FreshBoard(cfg, units, shellDict, layoutDict, 13008);
            int t08Tile = t08.Arena.TileAt(3, 0);
            CardInstance t08Card = t08.Match.NewInstance("defense_watchtower", 1, false, false);
            t08.Match.AddToHand(t08Card);
            t08.Match.AddCp(10, true);
            bool t08Ok = PreviewMatchesPlay(t08, t08Card.Token, t08Tile,
                out ProductionPreview t08Prev, out PlayResult t08Play, out string t08Detail);
            report.Expect(t08Ok && t08Play.Ok && t08Play.Towers == 1 && TowersOf(t08Prev) == 1 &&
                          t08Prev.Rows.Count == 1 && t08Prev.Rows[0].Squad.IsTower &&
                          t08Prev.Rows[0].Source == ProductionOrigins.Base,
                "T08 预览·塔：哨塔 1★ 工事 = 1 座实体 = 真实单格新增 TowerSquads",
                $"towers={TowersOf(t08Prev)} {t08Detail}");

            // T09a 回响：整段主效果跑两遍，Pass = 0/0/1/1，10 人
            var t09e = FreshBoard(cfg, units, shellDict, layoutDict, 13009);
            int t09eTile = t09e.Arena.TileAt(3, 1);
            PlaceBuilding(t09e, "build_barracks", t09eTile, 1);
            CardInstance t09Echo = t09e.Match.NewInstance("attack_infantry", 1, false, false);
            t09Echo.EnchantId = "ench_echo";
            t09Echo.EnchantEffect = "echo";
            t09Echo.EnchantValue = 1;
            t09e.Match.AddToHand(t09Echo);
            t09e.Match.AddCp(10, true);
            bool t09eOk = PreviewMatchesPlay(t09e, t09Echo.Token, t09eTile,
                out ProductionPreview t09ePrev, out PlayResult t09ePlay, out string t09eDetail);
            bool t09ePass = t09ePrev.Rows.Count == 2 &&
                            t09ePrev.Rows[0].Pass == 0 && t09ePrev.Rows[1].Pass == 1;

            // T09b 活力：第一批次 +4（Vigor=4），卡 7 + 地面军团 2 = 9
            var t09v = FreshBoard(cfg, units, shellDict, layoutDict, 13010);
            int t09vTile = t09v.Arena.TileAt(3, 1);
            PlaceBuilding(t09v, "build_barracks", t09vTile, 1);
            CardInstance t09Vigor = t09v.Match.NewInstance("attack_infantry", 1, false, false);
            t09Vigor.EnchantId = "ench_vigor";
            t09Vigor.EnchantEffect = "vigor";
            t09Vigor.EnchantValue = 4;
            t09v.Match.AddToHand(t09Vigor);
            t09v.Match.AddCp(10, true);
            bool t09vOk = PreviewMatchesPlay(t09v, t09Vigor.Token, t09vTile,
                out ProductionPreview t09vPrev, out PlayResult t09vPlay, out string t09vDetail);

            // T09c 常驻：全面动员后每次训练额外 3 民兵（Source=permanent）
            var t09p = FreshBoard(cfg, units, shellDict, layoutDict, 13011);
            int t09pTile = t09p.Arena.TileAt(3, 1);
            PlaceBuilding(t09p, "build_barracks", t09pTile, 1);
            CardInstance t09Mob = t09p.Match.NewInstance("general_mobilization", 1, false, false);
            t09p.Match.AddToHand(t09Mob);
            t09p.Match.AddCp(10, true);
            PlayResult t09MobPlay = t09p.PlayAt(t09Mob.Token, 0);
            CardInstance t09Perm = t09p.Match.NewInstance("attack_infantry", 1, false, false);
            t09p.Match.AddToHand(t09Perm);
            t09p.Match.AddCp(10, true);
            bool t09pOk = PreviewMatchesPlay(t09p, t09Perm.Token, t09pTile,
                out ProductionPreview t09pPrev, out PlayResult t09pPlay, out string t09pDetail);
            bool t09pPermanent = false;
            for (int i = 0; i < t09pPrev.Rows.Count; i++)
                if (t09pPrev.Rows[i].Source == "permanent" &&
                    t09pPrev.Rows[i].Squad.UnitId == "alliance_militia" &&
                    t09pPrev.Rows[i].Squad.Units == 3) t09pPermanent = true;
            report.Expect(t09eOk && t09ePlay.Ok && UnitsOf(t09ePrev) == 8 && t09ePass &&
                          t09vOk && t09vPlay.Ok && UnitsOf(t09vPrev) == 8 &&
                          t09vPrev.Rows.Count > 0 && t09vPrev.Rows[0].Vigor == 4 &&
                          t09vPrev.Rows[0].Squad.Units == 8 &&
                          t09MobPlay.Ok && t09pOk && t09pPlay.Ok && UnitsOf(t09pPrev) == 7 && t09pPermanent,
                "T09 预览·回响/活力/常驻：两遍主体 4+4 共 8 · 活力 +4 共 8 · 常驻 +3 民兵共 7",
                $"echo={UnitsOf(t09ePrev)}/{t09eDetail} vigor={UnitsOf(t09vPrev)}/{t09vDetail} " +
                $"permanent={UnitsOf(t09pPrev)}/{t09pDetail}");

            // T10 非法：无目标 / 无 CP → 预览 invalid 且状态不变，真实出牌同样被拒
            var t10 = FreshBoard(cfg, units, shellDict, layoutDict, 13012);
            int t10Tile = t10.Arena.TileAt(3, 1);
            PlaceBuilding(t10, "build_barracks", t10Tile, 1);
            CardInstance t10Card = t10.Match.NewInstance("attack_infantry", 1, false, false);
            t10.Match.AddToHand(t10Card);
            string t10StampTile = StateStamp(t10);
            ProductionPreview t10NoTile = t10.PreviewProduction(t10Card.Token, 0);
            bool t10TileState = StateStamp(t10) == t10StampTile;
            while (t10.Match.SpendCp(1)) { }
            string t10StampCp = StateStamp(t10);
            ProductionPreview t10NoCp = t10.PreviewProduction(t10Card.Token, t10Tile);
            bool t10CpState = StateStamp(t10) == t10StampCp;
            PlayResult t10Rej = t10.PlayAt(t10Card.Token, t10Tile);
            bool t10RejState = StateStamp(t10) == t10StampCp;
            report.Expect(!t10NoTile.Valid && !t10NoTile.Complete && t10NoTile.Rows.Count == 0 &&
                          !t10NoCp.Valid && t10NoCp.Rows.Count == 0 &&
                          t10TileState && t10CpState && !t10Rej.Ok && t10RejState,
                "T10 预览·非法：无目标/无 CP 都不产出且状态不变，真实出牌同样被拒",
                $"noTile valid={t10NoTile.Valid} rows={t10NoTile.Rows.Count}; " +
                $"noCp valid={t10NoCp.Valid} cp={t10.Match.Cp} tileState={t10TileState} cpState={t10CpState} " +
                $"rej={t10Rej.Line()} rejState={t10RejState}");

            // T11 反复预览状态全不变（含牌堆随机事件）：与未预览的同种子棋盘逐步对照
            var deck11 = new List<DeckCardSpec>();
            for (int i = 0; i < 3; i++) deck11.Add(new DeckCardSpec { CardId = "attack_infantry" });
            deck11.Add(new DeckCardSpec { CardId = "resolve" });
            for (int i = 0; i < 6; i++) deck11.Add(new DeckCardSpec { CardId = "attack_infantry" });
            var t11a = BoardSession.Create(cfg, units, shellDict, layoutDict, 13013,
                new List<string>(), deck11);
            var t11b = BoardSession.Create(cfg, units, shellDict, layoutDict, 13013,
                new List<string>(), deck11);
            t11a.BeginPlanning();
            t11b.BeginPlanning();
            int t11aTile = t11a.Arena.TileAt(3, 1), t11bTile = t11b.Arena.TileAt(3, 1);
            PlaceBuilding(t11a, "build_barracks", t11aTile, 1);
            PlaceBuilding(t11b, "build_barracks", t11bTile, 1);
            string t11Start = StateStamp(t11a);
            bool t11SameStart = t11Start == StateStamp(t11b);
            CardInstance t11Card = t11a.Match.InstanceOf("attack_infantry");
            string t11Token = t11Card != null ? t11Card.Token : "";
            ProductionPreview t11First = t11a.PreviewProduction(t11Token, t11aTile);
            bool t11Deterministic = true;
            for (int i = 0; i < 30; i++)
                if (DescribeRows(t11a.PreviewProduction(t11Token, t11aTile)) != DescribeRows(t11First))
                    t11Deterministic = false;
            int t11ExhaustBefore = t11a.Match.Exhaust.Count;
            CardInstance t11Resolve = t11a.Match.InstanceOf("resolve");
            string t11ResolveToken = t11Resolve != null ? t11Resolve.Token : "";
            if (!string.IsNullOrEmpty(t11ResolveToken))
                for (int i = 0; i < 10; i++)
                    t11a.PreviewProduction(t11ResolveToken, t11a.Arena.TileAt(3, 0));
            bool t11NoAbolish = t11a.Match.Exhaust.Count == t11ExhaustBefore;
            bool t11Unchanged = StateStamp(t11a) == t11Start;
            t11a.Match.DrawCards(2);
            t11b.Match.DrawCards(2);
            bool t11RngSame = HandTokens(t11a) == HandTokens(t11b);
            report.Expect(t11SameStart && t11Deterministic && t11NoAbolish && t11Unchanged && t11RngSame,
                "T11 预览·反复幂等：30 次预览不改状态/不触发废除/不吞 RNG（抽牌与对照桌一致）",
                $"startSame={t11SameStart} deterministic={t11Deterministic} noAbolish={t11NoAbolish} " +
                $"unchanged={t11Unchanged} rngSame={t11RngSame}");

            // T12 取消后打一次：反复预览但不出牌，真正出牌一次只产一份
            var t12 = FreshBoard(cfg, units, shellDict, layoutDict, 13014);
            int t12Tile = t12.Arena.TileAt(3, 1);
            PlaceBuilding(t12, "build_barracks", t12Tile, 1);
            CardInstance t12Card = t12.Match.NewInstance("attack_infantry", 1, false, false);
            t12.Match.AddToHand(t12Card);
            t12.Match.AddCp(10, true);
            var onceSink = new SinkProbe();
            t12.Sink = onceSink;
            int expectedCp = t12.Match.Cp - t12.Match.CostOf(t12Card);
            int t12ArmyBefore = t12.Match.Army.Count;
            ProductionPreview t12Prev = t12.PreviewProduction(t12Card.Token, t12Tile);
            for (int i = 0; i < 8; i++) t12.PreviewProduction(t12Card.Token, t12Tile); // 悬停/取消
            bool t12CancelClean = t12.Match.Army.Count == t12ArmyBefore && onceSink.Strategies == 0 && onceSink.Lost == 0;
            int t12TowerBefore = t12.TowerSquads.Count;
            PlayResult t12Play = t12.PlayAt(t12Card.Token, t12Tile);
            bool t12Once = RowsMatchNewSquads(t12Prev, t12, t12ArmyBefore, t12TowerBefore, out string t12Detail);
            report.Expect(t12CancelClean && t12Play.Ok && t12Once && t12.Match.Cp == expectedCp && onceSink.Strategies == 1 && onceSink.Lost == 0 && UnitsOf(t12Prev) == 4,
                "T12 预览·取消后打一次：连续预览不出兵，出牌一次只产一份 4 人",
                $"units={UnitsOf(t12Prev)} cancelClean={t12CancelClean} {t12Detail}");

            // T13 同 ID 升级/非升级：两张同 defId 各自预览并对照真实产出
            var t13 = FreshBoard(cfg, units, shellDict, layoutDict, 13015);
            int t13Tile = t13.Arena.TileAt(3, 1);
            PlaceBuilding(t13, "build_barracks", t13Tile, 1);
            CardInstance t13Plain = t13.Match.NewInstance("attack_infantry", 1, false, false, false);
            CardInstance t13Up = t13.Match.NewInstance("attack_infantry", 1, false, false, true);
            t13.Match.AddToHand(t13Plain);
            t13.Match.AddToHand(t13Up);
            t13.Match.AddCp(10, true);
            ProductionPreview t13p = t13.PreviewProduction(t13Plain.Token, t13Tile);
            ProductionPreview t13u = t13.PreviewProduction(t13Up.Token, t13Tile);
            int t13Army0 = t13.Match.Army.Count;
            PlayResult t13PlayP = t13.PlayAt(t13Plain.Token, t13Tile);
            bool t13MatchP = RowsMatchNewSquads(t13p, t13, t13Army0, t13.TowerSquads.Count, out string t13DetailP);
            t13.Match.AddCp(10, true);
            // CAMP_REFORGE_04：本检查验证"同 ID 升级/非升级卡面差异"，不是行动经济；
            // 补 1 次额外行动让同一座兵营连续打两张牌。
            t13.GrantBuildingActions(t13Tile, 1);
            int t13Army1 = t13.Match.Army.Count;
            PlayResult t13PlayU = t13.PlayAt(t13Up.Token, t13Tile);
            bool t13MatchU = RowsMatchNewSquads(t13u, t13, t13Army1, t13.TowerSquads.Count, out string t13DetailU);
            report.Expect(t13PlayP.Ok && t13PlayU.Ok && t13MatchP && t13MatchU &&
                          UnitsOf(t13p) == 4 && UnitsOf(t13u) == 4 &&
                          t13p.Rows.Count > 0 && t13u.Rows.Count > 0 &&
                          t13p.Rows[0].Squad.Units == 4 && t13u.Rows[0].Squad.Units == 4,
                "T13 预览·同 ID 升级/非升级：两张都按建筑基础产量 4（通用命令不吃卡面人数），互不串牌",
                $"plain={UnitsOf(t13p)} up={UnitsOf(t13u)} {t13DetailP} | {t13DetailU}");

            // T14 正式入口：CampaignSession.State() 的手牌读数走 PreviewProduction；PlayCardAt 单格对照
            BattleArena t14Arena = BattleArena.FromDict(
                FindLevelRow(levelsDict, "level_t1_01_gnoll_sentry"), shellDict, layoutDict, null, units, null);
            var t14 = new CampaignSession(units, rules, cfg, t14Arena, 13016, false,
                -1.0, -1.0, null, statuses, null, null, new List<DeckCardSpec>(), -1.0);
            t14.BeginPlanning();
            t14.Match.AddCp(10, true);
            // CAMP_REFORGE_05B：同排紧邻给养 —— 先在 A1 建 1★ 农场，A2 兵营才会吃到 2 名给养。
            CardInstance t14Farm = t14.Match.NewInstance("build_farm", 1, false, false);
            t14.Match.AddToHand(t14Farm);
            t14.Board.PlaceBuild(t14Farm.Token, t14.Board.Arena.TileAt(0, 0));
            CardInstance t14Card = t14.Match.NewInstance("attack_infantry", 1, false, false);
            t14.Match.AddToHand(t14Card);
            CampaignInfo t14Info = t14.State();
            HandCardEntry t14Entry = null;
            for (int i = 0; i < t14Info.HandCards.Count; i++)
                if (t14Info.HandCards[i].Token == t14Card.Token) { t14Entry = t14Info.HandCards[i]; break; }
            int t14Tile = t14.Board.Arena.TileAt(1, 0);
            ProductionPreview t14Prev = t14.Board.PreviewProduction(t14Card.Token, t14Tile);
            int t14ArmyBefore = t14.Match.Army.Count;
            int t14TowerBefore = t14.Board.TowerSquads.Count;
            PlayResult t14Play = t14.PlayCardAt(t14Card.Token, t14Tile);
            string t14Detail = "";
            bool t14Match = t14Entry != null && RowsMatchNewSquads(
                t14Prev, t14.Board, t14ArmyBefore, t14TowerBefore, out t14Detail);
            report.Expect(t14Match && t14Play.Ok && t14Entry.Units == UnitsOf(t14Prev) &&
                          t14Entry.Cells == 1 && UnitsOf(t14Prev) == 6,
                "T14 正式入口：State() 手牌 Units 由预览给出（A2 兵营 4 + 同排 A1 农场给养 2 = 6），PlayCardAt 单格产出逐字段对照",
                $"entryUnits={(t14Entry == null ? -1 : t14Entry.Units)} cells={(t14Entry == null ? -1 : t14Entry.Cells)} " +
                $"preview={UnitsOf(t14Prev)} {t14Detail}");

            // T15 故意篡改负例：改坏预览 1 人必须被对照判红；改回即恢复。另验预览实时读建筑星级。
            var t15 = FreshBoard(cfg, units, shellDict, layoutDict, 13017);
            int t15Tile = t15.Arena.TileAt(3, 1);
            PlaceBuilding(t15, "build_barracks", t15Tile, 1);
            CardInstance t15Card = t15.Match.NewInstance("attack_infantry", 1, false, false);
            t15.Match.AddToHand(t15Card);
            t15.Match.AddCp(10, true);
            int t15Base = UnitsOf(t15.PreviewProduction(t15Card.Token, t15Tile));
            t15.SetBuildingStarForCheck(t15Tile, 3);
            int t15Star3 = UnitsOf(t15.PreviewProduction(t15Card.Token, t15Tile));
            t15.SetBuildingStarForCheck(t15Tile, 1);
            int t15RestoredStar = UnitsOf(t15.PreviewProduction(t15Card.Token, t15Tile));
            ProductionPreview t15Good = t15.PreviewProduction(t15Card.Token, t15Tile);
            int t15ArmyBefore = t15.Match.Army.Count;
            PlayResult t15Play = t15.PlayAt(t15Card.Token, t15Tile);
            bool t15GoodMatch = RowsMatchNewSquads(t15Good, t15, t15ArmyBefore,
                t15.TowerSquads.Count, out _);
            t15Good.Rows[0].Squad.Units += 1;                       // 故意篡改
            bool t15BadMatch = RowsMatchNewSquads(t15Good, t15, t15ArmyBefore,
                t15.TowerSquads.Count, out _);
            t15Good.Rows[0].Squad.Units -= 1;                       // 改回
            bool t15Restored = RowsMatchNewSquads(t15Good, t15, t15ArmyBefore,
                t15.TowerSquads.Count, out string t15RestoredDetail);
            report.Expect(t15Play.Ok && t15Base == 4 && t15Star3 == 6 && t15RestoredStar == 4 &&
                          t15GoodMatch && !t15BadMatch && t15Restored,
                "T15 故意篡改负例：预览改坏 1 人必红、改回即绿；星级 1★/3★/1★ = 4/6/4",
                $"star={t15Base}/{t15Star3}/{t15RestoredStar} good={t15GoodMatch} " +
                $"tampered={t15BadMatch} restored={t15Restored} {t15RestoredDetail}");

            return report;
        }

        // =================================================================
        // 小工具（全部调用生产代码，不重推规则）
        // =================================================================
        private static int FarmBonus(BoardSession board, BoardBuilding farm, int star)
        {
            // CAMP_REFORGE_05B：给养按同排紧邻左优先单格 —— 用真实 TriggerBus 在「A1 农场 + A2 兵营」上求值。
            if (farm == null) return -1;
            var list = new List<BoardBuilding>
            {
                new BoardBuilding { Tile = board.Arena.TileAt(0, 0), DefId = "farm", Star = star },
                new BoardBuilding { Tile = board.Arena.TileAt(1, 0), DefId = "barracks", Star = 1 },
            };
            var map = TriggerBus.Evaluate(board.Cfg, board.Arena, list, TriggerBus.OnRecruit);
            return map.TryGetValue(board.Arena.TileAt(1, 0), out CellBuff buff) ? buff.UnitsAdd : 0;
        }

        private static bool FarmBonusReverse(BoardSession board, BoardBuilding farm)
        {
            int high = FarmBonus(board, farm, 3);
            int low = FarmBonus(board, farm, 1);
            return high == 4 && low == 2;
        }

        private static bool PlaceBuilding(BoardSession board, string cardId, int tile, int star)
        {
            if (tile <= 0) return false;
            CardInstance inst = board.Match.NewInstance(cardId, star, false, false);
            board.Match.AddToHand(inst);
            board.Match.AddCp(30);
            return board.PlaceBuild(inst.Token, tile) > 0;
        }

        private static List<PlannedSquad> TrainAt(BoardSession board, string cardId, int tile)
        {
            var produced = new List<PlannedSquad>();
            CardInstance inst = board.Match.NewInstance(cardId, 1, false, false);
            board.Match.AddToHand(inst);
            board.PlayActivate(inst.Token, tile, produced);
            return produced;
        }

        /// <summary>某一批产出里指定兵种吃到的最大状态层数（主兵 + 被动额外兵各算一份，不重复累加）。</summary>
        private static int MaxStatus(List<PlannedSquad> squads, string unitId, string statusId)
        {
            int best = 0;
            for (int i = 0; i < squads.Count; i++)
            {
                if (squads[i].UnitId != unitId) continue;
                for (int k = 0; k < squads[i].Statuses.Count; k++)
                    if (squads[i].Statuses[k].StatusId == statusId)
                        best = Math.Max(best, squads[i].Statuses[k].Stacks);
            }
            return best;
        }

        private static void AddFillerCards(BoardSession board, int n)
        {
            for (int i = 0; i < n; i++)
                board.Match.AddToHand(board.Match.NewInstance("attack_infantry", 1, false, false));
        }

        /// <summary>局级效果接收端（与 CampaignSession 同一接口）：把 self_status 挂到玩家本体。</summary>
        private sealed class SinkProbe : ICardEffectSink
        {
            public PlayerBodyState Player;
            public int Strategies, Lost;
            public void OnPlayerHpLost(int amount) { Lost += amount; }
            public void OnSelfStatus(string statusId, int stacks)
            {
                if (Player != null && !string.IsNullOrEmpty(statusId)) Player.Statuses.Apply(statusId, stacks);
            }
            public void OnEnemyStatus(string statusId, int stacks) { }
            public void OnStrategyPlayed() { Strategies++; }
        }

        private static IDictionary<string, object> FindLevelRow(IDictionary<string, object> levelsDict, string id)
        {
            List<object> rows = JVal.List(levelsDict, "levels");
            if (rows == null) return null;
            for (int i = 0; i < rows.Count; i++)
            {
                var row = JVal.AsDict(rows[i]);
                if (row != null && JVal.Str(row, "id", "") == id) return row;
            }
            return rows.Count > 0 ? JVal.AsDict(rows[0]) : null;
        }

        private static double HpOf(BattleSim battle, int id)
        {
            UnitView[] list = battle.View().Units;
            for (int i = 0; i < list.Length; i++) if (list[i].Id == id) return list[i].Hp;
            return -1.0;
        }

        private static double ArmorOf(BattleSim battle, int id)
        {
            UnitView[] list = battle.View().Units;
            for (int i = 0; i < list.Length; i++) if (list[i].Id == id) return list[i].ArmorValue;
            return -1.0;
        }

        private static int CommandPostCp(PlanningConfig cfg, UnitCatalog units,
            IDictionary<string, object> shell, IDictionary<string, object> layout,
            int seed, int star, out int cap, out int hand)
        {
            // 用 12 张扩充牌组让第 2 轮有足够可抽牌，才能观测到指挥所的额外抽牌（06A 保留手牌后
            // 正式 5 张牌组首轮即全入手，第 2 轮抽牌堆为 0、额外抽牌无从体现）。
            var postDeck = new List<DeckCardSpec>();
            for (int i = 0; i < 12; i++) postDeck.Add(new DeckCardSpec { CardId = "attack_infantry" });
            var board = BoardSession.Create(cfg, units, shell, layout, seed, new List<string>(), postDeck);
            board.BeginPlanning();
            int tile = board.Arena.TileAt(4, 0);
            PlaceBuilding(board, "build_town_hall", tile, 1);
            BoardBuilding hall = board.BuildingAt(tile);
            if (hall != null) board.SetBuildingStarForCheck(tile, star);
            board.BeginPlanning();
            cap = board.Match.EffectiveCpCap;
            hand = board.Match.Hand.Count;
            return board.Match.Cp;
        }

        private static int CardSpawn(PlanningConfig cfg, string id, bool upgraded)
        {
            if (!cfg.Cards.TryGetValue(id, out CardDef c)) return -1;
            // BATON_05B：卡牌产出数量唯一读取口 = ProductionEntriesOf（含升级覆盖；旧 spawn_entries 已迁空）。
            IReadOnlyList<ProductionEntry> list = c.ProductionEntriesOf(upgraded);
            int n = 0;
            for (int i = 0; i < list.Count; i++) n += list[i].Count;
            return n;
        }

        private static string AbolishOf(PlanningConfig cfg, string id, bool upgraded)
        {
            return cfg.Cards.TryGetValue(id, out CardDef c) ? c.AbolishOf(upgraded) : "";
        }

        private static int CostOf(PlanningConfig cfg, string id, bool upgraded)
        {
            return cfg.Cards.TryGetValue(id, out CardDef c) ? c.CostCpOf(upgraded) : -1;
        }

        private static int StarOf(PlanningConfig cfg, string id, bool upgraded)
        {
            return cfg.Cards.TryGetValue(id, out CardDef c) ? c.BuildingStarOf(upgraded) : -1;
        }

        private static bool HpRange(EnemyCatalog cat, string id, int lo, int hi)
        {
            EnemyBodyDef d = cat.Get(id);
            return d != null && d.HpMin == lo && d.HpMax == hi;
        }

        private static bool ScriptOpening(EnemyCatalog cat, string id, string firstIntent)
        {
            EnemyBodyDef d = cat.Get(id);
            return d != null && d.Script.Opening.Count > 0 && d.Script.Opening[0] == firstIntent;
        }

        private static bool PassiveOf(EnemyCatalog cat, string id, string passive)
        {
            EnemyBodyDef d = cat.Get(id);
            return d != null && d.HasPassive(passive);
        }

        /// <summary>一条只用于"延迟 Debuff"断言的最小敌人数据（脆弱 1 层打玩家）。</summary>
        private static IDictionary<string, object> MakeDebuffEnemyDoc()
        {
            var intent = new Dictionary<string, object>
            {
                { "intent_id", "debuff_test" },
                { "intent_name_key", "enemy.gnoll_sentry.intent.raid" },
                { "categories", new List<object> { "debuff" } },
                { "weight", 1.0 },
                { "apply_statuses", new List<object>
                    {
                        new Dictionary<string, object>
                        {
                            { "status_id", "fragile" }, { "stacks", 1 }, { "target", "player_army" },
                        },
                    }
                },
                { "bubble_text_key", "enemy.gnoll_sentry.bubble.raid" },
                { "action_desc_key", "enemy.gnoll_sentry.action.raid" },
            };
            var body = new Dictionary<string, object>
            {
                { "id", "debuff_dummy" },
                { "name_key", "enemy.gnoll_sentry.name" },
                { "desc_key", "enemy.gnoll_sentry.desc" },
                { "faction", "bandit" },
                { "icon_path", "res://Content/ui/icons/enemy_gnoll_sentry.svg" },
                { "hp_min", 20 }, { "hp_max", 20 },
                { "intent_pool", new List<object> { intent } },
            };
            return new Dictionary<string, object>
            {
                { "category_visuals", new Dictionary<string, object>() },
                { "intent_visuals", new Dictionary<string, object>() },
                { "enemies", new List<object> { body } },
            };
        }

        // =================================================================
        // PreviewProduction 对照工具（T01–T15；只读预览 vs 真实单格出牌）
        // =================================================================

        /// <summary>干净手牌局面：空牌组 + 不走起手，避免同 token 的起手牌串台。</summary>
        private static BoardSession FreshBoard(PlanningConfig cfg, UnitCatalog units,
            IDictionary<string, object> shell, IDictionary<string, object> layout, int seed)
        {
            var board = BoardSession.Create(cfg, units, shell, layout, seed,
                new List<string>(), new List<DeckCardSpec>());
            board.BeginPlanning();
            return board;
        }

        private static int UnitsOf(ProductionPreview p)
        {
            if (p == null) return -1;
            int n = 0;
            for (int i = 0; i < p.Rows.Count; i++) n += p.Rows[i].Squad.Units;
            return n;
        }

        private static int TowersOf(ProductionPreview p)
        {
            if (p == null) return -1;
            int n = 0;
            for (int i = 0; i < p.Rows.Count; i++)
                if (p.Rows[i].Squad.IsTower) n += p.Rows[i].Squad.Units;
            return n;
        }

        private static string DescribeRows(ProductionPreview p)
        {
            if (p == null) return "<null>";
            var parts = new List<string>();
            for (int i = 0; i < p.Rows.Count; i++)
            {
                ProductionRow r = p.Rows[i];
                parts.Add($"{r.Source}#{r.Pass}:{r.Squad.UnitId}x{r.Squad.Units}s{r.Squad.Star}" +
                          (r.Squad.IsTower ? "T" : "") + (r.Vigor > 0 ? "v" + r.Vigor : ""));
            }
            return "[" + string.Join(" ", parts) + "]";
        }

        /// <summary>预览行逐字段 == 真实出牌后新增的 Army/TowerSquads（按 IsTower 分流，保持原顺序）。</summary>
        private static bool SquadEq(PlannedSquad a, PlannedSquad b)
        {
            if (a == null || b == null) return false;
            if (a.UnitId != b.UnitId || a.Star != b.Star || a.Units != b.Units ||
                a.IsTower != b.IsTower || a.SourceBuilding != b.SourceBuilding ||
                a.SourcePlot != b.SourcePlot || a.SourceTile != b.SourceTile ||
                a.UnitsAdd != b.UnitsAdd || Math.Abs(a.RangeAdd - b.RangeAdd) > 1e-9) return false;
            if (a.Statuses.Count != b.Statuses.Count) return false;
            for (int i = 0; i < a.Statuses.Count; i++)
                if (a.Statuses[i].StatusId != b.Statuses[i].StatusId ||
                    a.Statuses[i].Stacks != b.Statuses[i].Stacks) return false;
            return true;
        }

        /// <summary> armyBefore/towersBefore = 出牌前的计数；对照出牌后新增的那一段。</summary>
        private static bool RowsMatchNewSquads(ProductionPreview p, BoardSession board,
            int armyBefore, int towersBefore, out string detail)
        {
            var previewArmy = new List<PlannedSquad>();
            var previewTowers = new List<PlannedSquad>();
            for (int i = 0; i < p.Rows.Count; i++)
                (p.Rows[i].Squad.IsTower ? previewTowers : previewArmy).Add(p.Rows[i].Squad);
            int actualArmy = board.Match.Army.Count - armyBefore;
            int actualTowers = board.TowerSquads.Count - towersBefore;
            bool ok = p.Valid && p.Complete &&
                      previewArmy.Count == actualArmy && previewTowers.Count == actualTowers;
            if (ok)
                for (int i = 0; i < previewArmy.Count; i++)
                    ok &= SquadEq(previewArmy[i], board.Match.Army[armyBefore + i]);
            if (ok)
                for (int i = 0; i < previewTowers.Count; i++)
                    ok &= SquadEq(previewTowers[i], board.TowerSquads[towersBefore + i]);
            detail = $"rows={DescribeRows(p)} army={previewArmy.Count}/{actualArmy} " +
                     $"tower={previewTowers.Count}/{actualTowers}";
            return ok;
        }

        /// <summary>先只读预览，再走真实单格出牌 Board.PlayAt，交付新增 Army/TowerSquads 对照。</summary>
        private static bool PreviewMatchesPlay(BoardSession board, string token, int tile,
            out ProductionPreview preview, out PlayResult play, out string detail)
        {
            detail = "";
            preview = board.PreviewProduction(token, tile);
            int armyBefore = board.Match.Army.Count;
            int towersBefore = board.TowerSquads.Count;
            play = board.PlayAt(token, tile);
            return play.Ok && RowsMatchNewSquads(preview, board, armyBefore, towersBefore, out detail);
        }

        private static string HandTokens(BoardSession b)
        {
            var tokens = new List<string>();
            for (int i = 0; i < b.Match.Hand.Count; i++) tokens.Add(b.Match.Hand[i].Token);
            return string.Join(",", tokens);
        }

        /// <summary>一次快照：CP/手牌/三堆/已产 Army 与塔/日志与洗牌计数，验预览绝不改状态。</summary>
        private static string StateStamp(BoardSession b)
        {
            return $"cp={b.Match.Cp}|hand={HandTokens(b)}" +
                   $"|draw={b.Match.DrawPile.Count}|discard={b.Match.Discard.Count}" +
                   $"|exhaust={b.Match.Exhaust.Count}|army={b.Match.Army.Count}" +
                   $"|tower={b.TowerSquads.Count}|act={b.Match.Actions.Count}" +
                   $"|deckEv={b.Match.DeckEvents.Count}" +
                   $"|reshuffle={b.Match.ReshuffleThisRound}/{b.Match.ReshuffleTotal}";
        }
    }
}
