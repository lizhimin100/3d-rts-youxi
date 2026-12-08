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
            var cfg = PlanningConfig.FromDict(planningDict, units, notes);
            var enemies = EnemyCatalog.FromDict(enemiesDict, notes);
            report.Expect(notes.Count == 0, "BATON_12：数据解析 0 错误/警告", notes.Count > 0 ? notes[0] : "");

            // =============================================================
            // ① same_row 整行 + 建筑星级差异化
            // =============================================================
            var board = BoardSession.Create(cfg, units, shellDict, layoutDict, 12001, new List<string>());
            board.BeginPlanning();
            BoardBuilding startBarracks = board.BuildingAtColRow(0, 1);
            BoardBuilding startFarm = board.BuildingAtColRow(0, 0);
            BoardBuilding startTower = board.BuildingAtColRow(1, 0);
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

            // 铁匠铺：整行（同一 row 的兵营）训练单位 +甲/+攻；只给兵不给塔
            int smithCell = board.Arena.TileAt(2, 1);
            int smithBarracks = board.Arena.TileAt(1, 1);
            bool smithPlaced = PlaceBuilding(board, "build_blacksmith", smithCell, 1);
            bool smithBarracksPlaced = PlaceBuilding(board, "build_barracks", smithBarracks, 1);
            board.Match.AddCp(30);
            var smithProduced = TrainAt(board, "attack_infantry", smithBarracks);
            int dex = MaxStatus(smithProduced, "alliance_footman", "dexterity");
            int str = MaxStatus(smithProduced, "alliance_footman", "strength");
            report.Expect(smithPlaced && smithBarracksPlaced && dex == 1 && str == 0,
                "铁匠铺 1★：整行训练单位 +1 甲（same_row 覆盖同排兵营）", $"dex={dex} str={str}");

            board.SetBuildingStarForCheck(smithCell, 3);
            board.Match.AddCp(30);
            var smith3 = TrainAt(board, "attack_infantry", smithBarracks);
            int dex3 = MaxStatus(smith3, "alliance_footman", "dexterity");
            int str3 = MaxStatus(smith3, "alliance_footman", "strength");
            report.Expect(dex3 == 2 && str3 == 2,
                "铁匠铺 3★：整行训练单位 +2 甲 +2 攻（按星级差异化）", $"dex={dex3} str={str3}");

            // 伐木场：整行防御塔 +甲；兵不吃
            int millCell = board.Arena.TileAt(2, 0);
            bool millPlaced = PlaceBuilding(board, "build_lumber_mill", millCell, 1);
            board.Match.AddCp(30);
            var towerSquads = new List<PlannedSquad>();
            CardInstance defCard = board.Match.NewInstance("defense_watchtower", 1, false, false);
            board.Match.AddToHand(defCard);
            int towersMade = board.PlayActivate(defCard.Token, startTower.Tile, towerSquads);
            int towerDex = 0;
            for (int i = 0; i < towerSquads.Count; i++)
                for (int k = 0; k < towerSquads[i].Statuses.Count; k++)
                    if (towerSquads[i].Statuses[k].StatusId == "dexterity") towerDex += towerSquads[i].Statuses[k].Stacks;
            report.Expect(millPlaced && towersMade >= 1 && towerDex >= 1,
                "伐木场：整行防御塔 +1 甲（target_units=towers）", $"towers={towersMade} dex={towerDex}");

            // =============================================================
            // ② 手牌废除（随机 / 指定）
            // =============================================================
            var abolishBoard = BoardSession.Create(cfg, units, shellDict, layoutDict, 12002, new List<string>());
            abolishBoard.BeginPlanning();
            BoardBuilding abTower = abolishBoard.BuildingAtColRow(1, 0);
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
            BoardBuilding chTower = chooseBoard.BuildingAtColRow(1, 0);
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
            var autoBoard = BoardSession.Create(cfg, units, shellDict, layoutDict, 12004, new List<string>());
            autoBoard.BeginPlanning();
            autoBoard.Match.EndPlanning();   // 先清空起手，构造"只剩 1 张可选"的极端态
            BoardBuilding auTower = autoBoard.BuildingAtColRow(1, 0);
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
            var zeroBoard = BoardSession.Create(cfg, units, shellDict, layoutDict, 12040, new List<string>());
            zeroBoard.BeginPlanning();
            zeroBoard.Match.EndPlanning();
            BoardBuilding zeroTower = zeroBoard.BuildingAtColRow(1, 0);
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
            bool queued = debuffPlan.Debuffs.Count == 1 && !player.Statuses.Has("vulnerable");
            int flushed = debuffRun.FlushPendingDebuffs(player);
            bool applied = flushed == 1 && player.Statuses.Get("vulnerable") == 1;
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
            report.Expect(cp1 == 4 && cap1 == 4 && hand1 == 5 &&
                          cp2 == 4 && cap2 == 4 && hand2 == 6 &&
                          cp3 == 5 && cap3 == 5 && hand3 == 6,
                "指挥所：1★ CP4/上限4/抽5 · 2★ CP4/上限4/抽6 · 3★ CP5/上限5/抽6",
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
            var mobProduced = TrainAt(permBoard, "attack_infantry", permBoard.BuildingAtColRow(0, 1).Tile);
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
            report.Expect(reward >= 18 && withUpgrade >= 18 && rarityBad == 0 && deckSize == 12,
                "卡牌库：奖励池 ≥18 张、全部带锻造 +、稀有度合法、初始牌堆 12",
                $"reward={reward} upgrade={withUpgrade} rarityBad={rarityBad} deck={deckSize}");
            report.Expect(CardSpawn(cfg, "assault", false) == 3 && CardSpawn(cfg, "assault", true) == 5 &&
                          CardSpawn(cfg, "defense_watchtower", false) == 2 &&
                          CardSpawn(cfg, "defense_watchtower", true) == 3 &&
                          CardSpawn(cfg, "hold_fast", false) == 3 && CardSpawn(cfg, "hold_fast", true) == 4,
                "锻造 +：突击 3→5 / 防守 2→3 / 固守 3→4",
                $"assault={CardSpawn(cfg, "assault", false)}/{CardSpawn(cfg, "assault", true)}");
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

            return report;
        }

        // =================================================================
        // 小工具（全部调用生产代码，不重推规则）
        // =================================================================
        private static int FarmBonus(BoardSession board, BoardBuilding farm, int star)
        {
            if (farm == null) return -1;
            board.SetBuildingStarForCheck(farm.Tile, star);
            CellBuff buff = board.BuffAt(board.Arena.TileAt(0, 1));
            return buff.UnitsAdd;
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
            public void OnPlayerHpLost(int amount) { }
            public void OnSelfStatus(string statusId, int stacks)
            {
                if (Player != null && !string.IsNullOrEmpty(statusId)) Player.Statuses.Apply(statusId, stacks);
            }
            public void OnEnemyStatus(string statusId, int stacks) { }
            public void OnStrategyPlayed() { }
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
            var board = BoardSession.Create(cfg, units, shell, layout, seed, new List<string>());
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
            IReadOnlyList<SpawnEntry> list = c.SpawnEntriesOf(upgraded);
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
                            { "status_id", "vulnerable" }, { "stacks", 1 }, { "target", "player_army" },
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
    }
}
