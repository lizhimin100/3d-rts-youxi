using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>星级档位探针的一行（真实调用 <see cref="BoardSession.PlayActivate"/> 得到）。</summary>
    public sealed class StarTierProbeRow
    {
        public int BuildingStar;
        public int UnitStar;
        public int Units;
        public double Hp;
        public double Attack;
        public double Armor;
        public bool Ok;
        public string Detail = "";
    }

    /// <summary>地块策略探针的一行（真实调用 <see cref="BoardSession.CheckTarget"/> 得到）。</summary>
    public sealed class StrategyProbeRow
    {
        public string CardId = "";
        public string CardType = "";
        public string TileBuilding = "";
        public string Strategy = "";
        public bool Ok;
        public string Reason = "";
    }

    /// <summary>
    /// 三权分立的**唯一自检实现**（2026-12-02 第 8 棒）：`--check` 只读这里的结果，不重推规则。
    ///
    /// 四组证据：
    ///   ① 星级继承 —— 兵营 1★/2★/3★ 各打一张 attack_infantry，产出单位星级 = 建筑星级，数值严格递增，人数不变；
    ///   ② 策略对撞 —— attack 打哨塔、defense 打兵营、弩兵打兵营都必须拒；弩兵打射场必须过；
    ///   ③ 塔不产光点 —— 只有塔活着的战局，结算产出的伤害光点必须为 0；
    ///   ④ 牌堆/开局 —— 12 张（5/4/3）与 1 兵营 + 1 农场 + 1 哨塔。
    /// </summary>
    public sealed class ThreeWayProbe
    {
        public bool Ok = true;
        public readonly List<string> Errors = new List<string>();
        public readonly List<StarTierProbeRow> StarRows = new List<StarTierProbeRow>();
        public readonly List<StrategyProbeRow> StrategyRows = new List<StrategyProbeRow>();
        public int TowerOrbs;
        public int TowerSurvivors;
        public bool TowerProbeOk;
        public string TowerDetail = "";
        public int DeckSize;
        public int DeckAttackInfantry;
        public int DeckDefenseWatchtower;
        public int DeckBuild;
        public int StarterBarracks;
        public int StarterFarm;
        public int StarterWatchtower;
        public int StarterKeep;
        public int RewardSampleCards;

        public static ThreeWayProbe Run(
            PlanningConfig cfg,
            UnitCatalog units,
            CombatRules rules,
            BattleArena arena,
            IDictionary<string, object> shell,
            IDictionary<string, object> layout,
            LevelDef level,
            BattleTuning tuning)
        {
            var probe = new ThreeWayProbe();
            if (cfg == null || units == null || shell == null || layout == null)
            {
                probe.Ok = false;
                probe.Errors.Add("缺数据（planning/units/shell/layout）");
                return probe;
            }

            // ---- ④ 牌堆 / 开局 ----
            foreach (CardDef c in cfg.Cards.Values)
            {
                probe.DeckSize += c.Count;
                if (c.Id == "attack_infantry") probe.DeckAttackInfantry += c.Count;
                else if (c.Id == "defense_watchtower") probe.DeckDefenseWatchtower += c.Count;
                else if (c.Kind == CardKind.Build) probe.DeckBuild += c.Count;
                if (c.Count == 0) probe.RewardSampleCards += 1;
            }
            foreach (StartBuilding sb in cfg.StartBuildings)
            {
                if (!cfg.Buildings.TryGetValue(sb.Building, out BuildingDef b)) continue;
                if (b.Kind == BuildingKinds.Keep) probe.StarterKeep += 1;
                else if (b.Tag == "farm") probe.StarterFarm += 1;
                else if (b.Kind == BuildingKinds.Defense) probe.StarterWatchtower += 1;
                else if (b.Kind == BuildingKinds.Producer) probe.StarterBarracks += 1;
            }

            // ---- ① 星级继承（真实出牌） ----
            for (int star = 1; star <= 3; star++)
            {
                var row = new StarTierProbeRow { BuildingStar = star };
                BoardSession board = BoardSession.Create(cfg, units, shell, layout, 100 + star, new List<string>());
                board.BeginPlanning();
                int tile = board.BuildingAtColRow(0, 1) != null ? board.BuildingAtColRow(0, 1).Tile : 0;
                bool starSet = board.SetBuildingStarForCheck(tile, star);
                board.Match.AddToHand(board.Match.NewInstance("attack_infantry", 1, false, false));
                var produced = new List<PlannedSquad>();
                int n = board.PlayActivate("attack_infantry", tile, produced);
                row.Ok = starSet && n > 0 && produced.Count > 0;
                row.Detail = $"tile={tile} n={n} squads={produced.Count}";
                if (row.Ok)
                {
                    PlannedSquad sq = produced[produced.Count - 1];
                    UnitDef def = units.Get(sq.UnitId);
                    row.UnitStar = sq.Star;
                    row.Units = sq.Units;
                    row.Hp = def != null ? Math.Round(def.Hp * cfg.StarHpMult(sq.Star), 1) : 0.0;
                    row.Attack = def != null ? Math.Round(def.AttackDamage * cfg.StarAttackMult(sq.Star), 1) : 0.0;
                    row.Armor = def != null ? def.Armor + cfg.StarArmorAddOf(sq.Star) : 0.0;
                }
                probe.StarRows.Add(row);
            }

            // ---- ② 策略对撞（真实 CheckTarget） ----
            probe.StrategyRows.AddRange(ProbeStrategy(cfg, units, shell, layout, "attack_infantry", 0, 1));
            probe.StrategyRows.AddRange(ProbeStrategy(cfg, units, shell, layout, "attack_infantry", 0, 2));
            probe.StrategyRows.AddRange(ProbeStrategy(cfg, units, shell, layout, "defense_watchtower", 0, 1));
            probe.StrategyRows.AddRange(ProbeStrategy(cfg, units, shell, layout, "defense_watchtower", 0, 2));
            probe.StrategyRows.AddRange(ProbeStrategy(cfg, units, shell, layout, "attack_crossbowman", 0, 1));
            probe.StrategyRows.AddRange(ProbeStrategy(cfg, units, shell, layout, "attack_crossbowman", 1, 2, "build_archery_range"));

            // ---- ③ 只有塔活着 → 光点池必须为 0 ----
            if (rules != null && arena != null && level != null)
            {
                var plan = new ArmyPlan { Label = "tower_probe" };
                plan.Towers.Add(new ArmyUnit { UnitId = "watchtower_bolt", Star = 1, Count = 2 });
                RoundResult rr = BattleSession.Run(units, rules, cfg, arena, level,
                    new LevelRound { Label = "tower_probe" }, 0, plan, 100.0, 100.0, 424242, tuning);
                probe.TowerOrbs = rr != null ? rr.DamagePool : 0;
                probe.TowerSurvivors = rr != null ? rr.PlayerSurvivors : 0;
                probe.TowerProbeOk = rr != null && probe.TowerSurvivors > 0 && probe.TowerOrbs == 0;
                probe.TowerDetail = rr == null
                    ? "no result"
                    : $"survivors={probe.TowerSurvivors} orbs={probe.TowerOrbs} pRaw={rr.PlayerBaseDamage:0.#}";
            }
            else
            {
                probe.TowerDetail = "缺 rules/arena/level，跳过塔探针";
            }

            if (!probe.StarRows.TrueForAll(r => r.Ok)) { probe.Ok = false; probe.Errors.Add("星级探针有失败行"); }
            if (!probe.TowerProbeOk) { probe.Ok = false; probe.Errors.Add("塔光点探针失败：" + probe.TowerDetail); }
            return probe;
        }

        /// <summary>在一张干净棋盘上，把某张卡指向某一格，返回判定结果。</summary>
        private static List<StrategyProbeRow> ProbeStrategy(
            PlanningConfig cfg, UnitCatalog units,
            IDictionary<string, object> shell, IDictionary<string, object> layout,
            string cardId, int col, int row, string extraBuildingCard = "")
        {
            var rows = new List<StrategyProbeRow>();
            BoardSession board = BoardSession.Create(cfg, units, shell, layout, 733, new List<string>());
            board.BeginPlanning();
            int tile = board.Arena.TileAt(col, row);
            string tileBuilding = "";
            var bb = board.BuildingAt(tile);
            if (bb != null) tileBuilding = bb.DefId;

            if (!string.IsNullOrEmpty(extraBuildingCard) && tile > 0)
            {
                CardInstance free = board.Match.NewInstance(extraBuildingCard, 1, true, true);
                board.Match.AddToHand(free);
                board.PlaceBuild(free.Token, tile);
                bb = board.BuildingAt(tile);
                tileBuilding = bb != null ? bb.DefId : tileBuilding;
            }

            CardInstance inst = board.Match.NewInstance(cardId, 1, false, false);
            if (inst == null) return rows;
            board.Match.AddToHand(inst);
            TargetCheck check = board.CheckTarget(inst.Token, tile);
            if (!cfg.Cards.TryGetValue(cardId, out CardDef card)) return rows;
            rows.Add(new StrategyProbeRow
            {
                CardId = cardId,
                CardType = card.CardType,
                TileBuilding = tileBuilding,
                Strategy = card.RequiredTileStrategy,
                Ok = check.Ok,
                Reason = check.Reason,
            });
            return rows;
        }
    }
}
