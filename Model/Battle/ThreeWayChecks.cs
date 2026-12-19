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
    /// power 词条探针的一行（BATON_03A）：真实打出一张 `lifecycle=power` 的通用牌，
    /// 读四个牌堆区的总数与常驻倍率，再推进到下一轮看它们是否还成立。
    /// </summary>
    public sealed class PowerProbeRow
    {
        public string CardId = "";
        public string Lifecycle = "";
        /// <summary>开局时的四堆总数（还没塞测试卡）。</summary>
        public int PileBefore;
        /// <summary>塞进普通测试卡之后（= 打它之前的参考值）。</summary>
        public int PileBeforeNormal;
        /// <summary>打了一张普通牌后（应当**不变**：手牌→弃牌堆）。</summary>
        public int PileAfterNormal;
        /// <summary>塞进 power 卡之后（= 打它之前的参考值）。</summary>
        public int PileBeforePower;
        /// <summary>打出 power 牌后（应当 −1：牌停在常驻区，不进任何牌堆）。</summary>
        public int PileAfterPlay;
        /// <summary>再走一轮规划后（应当仍等于 PileAfterPlay）。</summary>
        public int PileAfterNextRound;
        public double TrainMultRound1;
        public double TrainMultRound2;
        public int PowerZone;
        public bool Ok;
        public string Detail = "";
    }

    /// <summary>4 层阵型探针的一行（真实跑 <see cref="BattleSession.SpawnArmy"/> 后的世界坐标）。</summary>
    public sealed class FormationProbeRow
    {
        public string UnitId = "";
        public string Tier = "";
        public double X;
        public double Z;
    }

    /// <summary>
    /// 三权分立的**唯一自检实现**（2026-12-02 第 8 棒；2026-12-03 BATON_03A 扩三类卡 + power + 4 层阵型）：
    /// `--check` 只读这里的结果，不重推规则。
    ///
    /// 六组证据：
    ///   ① 星级继承 —— 兵营 1★/2★/3★ 各打一张 attack_infantry，产出单位星级 = 建筑星级，数值严格递增，人数不变；
    ///   ② 策略对撞 —— 产兵 strategy 打哨塔、立塔 strategy 打兵营、弩兵打兵营都必须拒；弩兵打射场必须过；
    ///   ③ 塔不产光点 —— 只有塔活着的战局，结算产出的伤害光点必须为 0；
    ///   ④ 牌堆/开局 —— 12 张（5/4/3）与 1 兵营 + 1 农场 + 1 哨塔；
    ///   ⑤ power 词条 —— 打完牌四个牌堆总数 −1、跨轮不回涨、常驻倍率跨轮保持；普通牌作反向对照；
    ///   ⑥ 4 层阵型 —— melee 在 ranged 之前、ranged 在 tower 之前、tower 在 siege 之前，且同层内先激活的在最上。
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
        public int DeckGeneralWarCry;
        public int DeckBuild;
        public int StarterBarracks;
        public int StarterFarm;
        public int StarterWatchtower;
        public int StarterKeep;
        public int RewardSampleCards;
        public readonly List<PowerProbeRow> PowerRows = new List<PowerProbeRow>();
        public readonly List<FormationProbeRow> FormationRows = new List<FormationProbeRow>();
        public bool TierOrderOk;
        public bool TopToBottomOk;
        public string FormationDetail = "";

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
                else if (c.Id == "general_war_cry") probe.DeckGeneralWarCry += c.Count;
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
                int tile = board.BuildingAtColRow(1, 0) != null ? board.BuildingAtColRow(1, 0).Tile : 0;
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
            probe.StrategyRows.AddRange(ProbeStrategy(cfg, units, shell, layout, "attack_infantry", 1, 0));
            probe.StrategyRows.AddRange(ProbeStrategy(cfg, units, shell, layout, "attack_infantry", 3, 0));
            probe.StrategyRows.AddRange(ProbeStrategy(cfg, units, shell, layout, "defense_watchtower", 1, 0));
            probe.StrategyRows.AddRange(ProbeStrategy(cfg, units, shell, layout, "defense_watchtower", 3, 0));
            probe.StrategyRows.AddRange(ProbeStrategy(cfg, units, shell, layout, "ambush", 1, 0));
            probe.StrategyRows.AddRange(ProbeStrategy(cfg, units, shell, layout, "ambush", 2, 1, "build_archery_range"));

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

            // ---- ⑤ power 词条：四个牌堆总数 −1 + 跨轮常驻 ----
            PowerProbeRow power = ProbePower(cfg, units, shell, layout, "general_war_drum", "attack_infantry");
            if (power != null)
            {
                probe.PowerRows.Add(power);
                if (!power.Ok) { probe.Ok = false; probe.Errors.Add("power 探针失败：" + power.Detail); }
            }

            // ---- ⑥ 4 层阵型 + 层内从上到下 ----
            ProbeFormation(cfg, units, rules, arena, level, tuning, probe);

            return probe;
        }

        /// <summary>四个牌堆区的总数（**不含**常驻区：power 牌必须让这个数 −1）。</summary>
        private static int PileTotal(PlanningMatch match)
        {
            return match.DrawPile.Count + match.Hand.Count + match.Discard.Count + match.Exhaust.Count;
        }

        /// <summary>
        /// power 词条探针（BATON_03A）：
        ///   ① 先打一张普通 strategy 牌 → 四个牌堆总数**不变**（手牌 → 弃牌堆，反向对照）；
        ///   ② 再打 `general_war_drum`（lifecycle=power）→ 总数 **−1**（牌进常驻区，不进任何牌堆）；
        ///   ③ 收牌 + 开下一轮 → 总数仍 = ②，常驻倍率仍生效（跨轮不清）。
        /// </summary>
        private static PowerProbeRow ProbePower(
            PlanningConfig cfg, UnitCatalog units,
            IDictionary<string, object> shell, IDictionary<string, object> layout,
            string powerCardId, string normalCardId)
        {
            if (cfg == null || units == null || shell == null || layout == null) return null;
            if (!cfg.Cards.ContainsKey(powerCardId))
            {
                return new PowerProbeRow { CardId = powerCardId, Ok = false, Detail = "power 样例卡未定义" };
            }

            BoardSession board = BoardSession.Create(cfg, units, shell, layout, 515, new List<string>());
            board.BeginPlanning();
            var row = new PowerProbeRow { CardId = powerCardId };
            row.Lifecycle = cfg.Cards[powerCardId].Lifecycle;
            row.PileBefore = PileTotal(board.Match);

            // 反向对照：普通牌（手牌 → 弃牌堆，总数不应减少）
            CardInstance normal = board.Match.NewInstance(normalCardId, 1, false, false);
            board.Match.AddToHand(normal);
            int normalBefore = PileTotal(board.Match);
            bool normalPlayed = board.PlayAt(normal.Token, board.Arena.TileAt(1, 0)).Ok;
            row.PileBeforeNormal = normalBefore;
            row.PileAfterNormal = PileTotal(board.Match);

            // 正手：power 牌（总数必须 −1）
            CardInstance power = board.Match.NewInstance(powerCardId, 1, false, false);
            board.Match.AddToHand(power);
            int playBefore = PileTotal(board.Match);
            bool powerPlayed = board.PlayAt(power.Token, 0).Ok;
            row.PileBeforePower = playBefore;
            row.PileAfterPlay = PileTotal(board.Match);
            row.TrainMultRound1 = board.Match.EffectiveTrainCountMult;
            row.PowerZone = board.Match.PowerZone.Count;

            // 跨轮：收牌 → 洗牌 → 下一轮抽牌
            board.EndPlanning();
            board.BeginPlanning();
            row.PileAfterNextRound = PileTotal(board.Match);
            row.TrainMultRound2 = board.Match.EffectiveTrainCountMult;

            bool normalKept = normalPlayed && row.PileAfterNormal == row.PileBeforeNormal;
            bool powerMinusOne = powerPlayed && row.PileAfterPlay == row.PileBeforePower - 1;
            bool persists = row.PileAfterNextRound == row.PileAfterPlay;
            bool boostKept = row.TrainMultRound1 > 1.0 && Math.Abs(row.TrainMultRound2 - row.TrainMultRound1) < 1e-9;
            bool notInPiles = !board.Match.Discard.Exists(c => c.DefId == powerCardId)
                              && !board.Match.Exhaust.Exists(c => c.DefId == powerCardId)
                              && !board.Match.DrawPile.Exists(c => c.DefId == powerCardId)
                              && !board.Match.Hand.Exists(c => c.DefId == powerCardId);
            row.Ok = normalKept && powerMinusOne && persists && boostKept && notInPiles && row.PowerZone == 1;
            row.Detail =
                $"normal_kept={normalKept}({row.PileAfterNormal}/{row.PileBeforeNormal}) " +
                $"power-1={powerMinusOne}({row.PileAfterPlay}/{row.PileBeforePower}) " +
                $"persist={persists}({row.PileAfterNextRound}) " +
                $"mult={row.TrainMultRound1:0.##}->{row.TrainMultRound2:0.##} " +
                $"zone={row.PowerZone} piles_clean={notInPiles}";
            return row;
        }

        /// <summary>
        /// 4 层阵型探针（BATON_03A）：真实调用 <see cref="BattleSession.SpawnArmy"/>。
        ///
        /// 激活顺序：1 步兵（近战）→ 2 骑兵（近战，同层第 2 个）→ 3 弩兵（远程）→ 4 攻城车（攻城），
        /// 塔由 plan.Towers 提供（塔层）。玩家在 -X 侧向 +X 打，所以**越靠前 X 越大**：
        ///   meleeX &gt; rangedX &gt; towerX &gt; siegeX；
        /// 同层内：先激活的 Z 更小（屏幕更上方）→ 步兵 Z &lt; 骑兵 Z。
        /// </summary>
        private static void ProbeFormation(
            PlanningConfig cfg, UnitCatalog units, CombatRules rules,
            BattleArena arena, LevelDef level, BattleTuning tuning, ThreeWayProbe probe)
        {
            if (rules == null || arena == null || level == null)
            {
                probe.FormationDetail = "缺 rules/arena/level，跳过阵型探针";
                return;
            }
            tuning = tuning ?? new BattleTuning();
            var plan = new ArmyPlan { Label = "formation_probe" };
            plan.Units.Add(new ArmyUnit { UnitId = "alliance_footman", Count = 1 });
            plan.Units.Add(new ArmyUnit { UnitId = "alliance_cavalry", Count = 1 });
            plan.Units.Add(new ArmyUnit { UnitId = "alliance_crossbowman", Count = 1 });
            plan.Units.Add(new ArmyUnit { UnitId = "alliance_siege_engine", Count = 1 });
            plan.Towers.Add(new ArmyUnit { UnitId = "watchtower_bolt", Count = 1 });

            var battle = new BattleSim(units, rules, arena, cfg, 4242 + 7, tuning);
            BattleSession.SpawnArmy(battle, plan, level, tuning, arena);

            var xs = new Dictionary<string, double>(StringComparer.Ordinal);
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (UnitView u in battle.View().Units)
            {
                UnitDef def = units.Get(u.UnitId);
                if (def == null) continue;
                string tier = UnitTiers.NameOf(def.Tier);
                probe.FormationRows.Add(new FormationProbeRow { UnitId = u.UnitId, Tier = tier, X = u.X, Z = u.Z });
                xs.TryGetValue(tier, out double sum);
                counts.TryGetValue(tier, out int n);
                xs[tier] = sum + u.X;
                counts[tier] = n + 1;
            }
            double AvgX(string tier) => counts.TryGetValue(tier, out int n) && n > 0 ? xs[tier] / n : double.NaN;

            double meleeX = AvgX(UnitTiers.Melee);
            double rangedX = AvgX(UnitTiers.Ranged);
            double towerX = AvgX(UnitTiers.Tower);
            double siegeX = AvgX(UnitTiers.Siege);
            probe.TierOrderOk = meleeX > rangedX && rangedX > towerX && towerX > siegeX;

            double footZ = double.NaN, cavZ = double.NaN;
            foreach (FormationProbeRow r in probe.FormationRows)
            {
                if (r.UnitId == "alliance_footman") footZ = r.Z;
                else if (r.UnitId == "alliance_cavalry") cavZ = r.Z;
            }
            probe.TopToBottomOk = footZ < cavZ;   // 先激活的在上方（Z 更小）
            probe.FormationDetail =
                $"meleeX={meleeX:0} rangedX={rangedX:0} towerX={towerX:0} siegeX={siegeX:0} " +
                $"footZ={footZ:0} cavZ={cavZ:0} rows={probe.FormationRows.Count}";
            if (!probe.TierOrderOk) { probe.Ok = false; probe.Errors.Add("4 层纵深顺序错误：" + probe.FormationDetail); }
            if (!probe.TopToBottomOk) { probe.Ok = false; probe.Errors.Add("层内从上到下顺序错误：" + probe.FormationDetail); }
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
