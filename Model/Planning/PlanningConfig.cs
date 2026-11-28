using System;
using System.Collections.Generic;

namespace WarIsland.Model
{
    /// <summary>
    /// 卡牌大类（2026-11-27 冻结版）：由 JSON 的 `card_type` 驱动。
    ///   · Recruit  —— 征召：在带目标标签的格子上产兵，循环回牌堆；
    ///   · Build    —— 建造：落到空格（或叠打同星同名建筑），Exhaust；
    ///   · Strategy —— 策略：只影响本轮；
    ///   · General  —— 通用/英雄，预留（当前没有牌）。
    /// `Train` 是 Recruit 的历史别名，保留只为不让老调用点炸掉。
    /// </summary>
    public enum CardKind
    {
        Build = 0,
        Recruit = 1,
        Strategy = 2,
        General = 3,
        Train = Recruit,
    }

    /// <summary>
    /// 卡牌生命周期（唯一枚举，由 JSON 的 `lifecycle` 驱动）：
    ///   · normal              —— 打出后进弃牌堆，本轮结束洗回牌堆；
    ///   · exhaust             —— 打出即移出本局（建造牌）；
    ///   · power_persist       —— 打出后常驻（预留：装备/遗物）；
    ///   · temp_free_this_turn —— 本轮免费且带特许落子权；没打出则在收牌时剥离免费标签。
    /// </summary>
    public static class CardLifecycles
    {
        public const string Normal = "normal";
        public const string Exhaust = "exhaust";
        public const string PowerPersist = "power_persist";
        public const string TempFreeThisTurn = "temp_free_this_turn";

        public static bool IsValid(string v)
        {
            return v == Normal || v == Exhaust || v == PowerPersist || v == TempFreeThisTurn;
        }
    }

    /// <summary>
    /// 建筑大类。规则只认 kind，不认具体 id：
    ///   · Producer：征召牌产兵的落点（tag 再细分步兵/远程）；
    ///   · Economy：规划期产 CP；
    ///   · Support：光环（空间邻接/跨格加成）；
    ///   · Defense：战斗场景投射实体塔。
    /// </summary>
    public static class BuildingKinds
    {
        public const string Keep = "keep";
        public const string Producer = "producer";
        public const string Economy = "economy";
        public const string Support = "support";
        public const string Defense = "defense";

        public static bool IsValid(string kind)
        {
            return kind == Keep || kind == Producer || kind == Economy || kind == Support || kind == Defense;
        }
    }

    /// <summary>
    /// 一条建筑效果（Trigger & Effect 的唯一数据形态）。
    ///
    /// 它不是"行为代码"，只是"在某时机、向某个作用域、按某个轴，给格子记几层账"：
    ///   · trigger     —— on_recruit / on_build / planning_end / battle_start；
    ///   · scope       —— self（本格）/ neighbors（按 axis 取邻格）；
    ///   · axis        —— vertical（同列邻行）/ horizontal（同行邻列）/ all（四邻）；
    ///   · grant       —— 记账的层名（food / vision / 任意字符串），HUD 与规则都读它；
    ///   · effect      —— 每层提供的原子数值：units_add（征召人数）/ range_add（射程游戏数值）。
    ///
    /// 星级缩放走 `per_star`：不写就恒等于 1 层（1/2/3 星一样）。
    /// </summary>
    public sealed class BuildingEffect
    {
        public string Id = "";
        public string Trigger = TriggerBus.OnRecruit;
        public string Grant = "";
        public string Scope = "neighbors";
        public string Axis = AxisNames.Vertical;
        public int Radius = 1;
        public bool IncludeSelf;
        public int UnitsAdd;
        public double RangeAdd;
        public bool RangedOnly;
        public double[] PerStar = { 1.0, 1.0, 1.0 };

        public double LayersOf(int star)
        {
            if (PerStar == null || PerStar.Length == 0) return 1.0;
            int i = star - 1;
            if (i < 0) i = 0;
            if (i >= PerStar.Length) i = PerStar.Length - 1;
            return PerStar[i] > 0.0 ? PerStar[i] : 0.0;
        }
    }

    /// <summary>经济建筑：每次规划开始额外产 CP。</summary>
    public sealed class BuildingEconomy
    {
        public int[] CpPerPlanning = { 0, 0, 0 };

        public int CpOf(int star)
        {
            if (CpPerPlanning == null || CpPerPlanning.Length == 0) return 0;
            int i = star - 1;
            if (i < 0) i = 0;
            if (i >= CpPerPlanning.Length) i = CpPerPlanning.Length - 1;
            return CpPerPlanning[i] > 0 ? CpPerPlanning[i] : 0;
        }
    }

    /// <summary>防御建筑：每场战斗投射几台什么实体塔、放在哪。</summary>
    public sealed class BuildingDefense
    {
        public string Unit = "";
        public int CountPerBuilding = 1;
        /// <summary>flank（部署线后方两翼）/ center（部署线后方中间）。</summary>
        public string Anchor = "flank";
    }

    public sealed class BuildingDef
    {
        public string Id = "";
        public string DisplayName = "";
        /// <summary>keep / producer / economy / support / defense（<see cref="BuildingKinds"/>）。</summary>
        public string Kind = "";
        /// <summary>大类下的细分：base / farm / infantry / ranged / economy / forge / tower。</summary>
        public string Tag = "";
        public double Armor;
        public int ArmorType;
        public double Hp;
        public bool Buildable;
        public List<string> Trains = new List<string>();
        /// <summary>本格赋予的标签（例如兵营 → recruit）：征召牌按标签找落点。</summary>
        public List<string> Grants = new List<string>();
        /// <summary>Trigger & Effect 数据（农场增产 / 哨塔视野 / 未来光环）。</summary>
        public List<BuildingEffect> Effects = new List<BuildingEffect>();

        public BuildingEconomy Economy;
        public BuildingDefense Defense;

        public bool HasGrant(string tag)
        {
            for (int i = 0; i < Grants.Count; i++)
            {
                if (string.Equals(Grants[i], tag, StringComparison.Ordinal)) return true;
            }
            return false;
        }
    }

    public sealed class CardDef
    {
        public string Id = "";
        public string DisplayName = "";
        public CardKind Kind;
        /// <summary>原始 card_type 串（recruit/build/strategy/general），给 UI 与自检看。</summary>
        public string CardType = "";
        /// <summary>normal / exhaust / power_persist / temp_free_this_turn。</summary>
        public string Lifecycle = CardLifecycles.Normal;
        public string Building = "";
        public string Unit = "";
        /// <summary>征召牌匹配的格子标签（2026-11-27 由 building_tag 改名：规则认"格子有标签"，不认建筑 id）。</summary>
        public string TargetTag = "recruit";
        /// <summary>
        /// 拖拽出牌的目标模式（<see cref="CardTargetModes"/>）。**必填**，缺了就报错：
        /// 界面按它决定走"轨道 A（拖出判定线）"还是"轨道 B（贝塞尔瞄准格子）"。
        /// </summary>
        public string TargetMode = "";
        /// <summary>
        /// 本轮免费牌（三合一产物）生效时的目标模式覆盖；空 = 沿用 <see cref="TargetMode"/>。
        /// 例：普通建造牌是 `none_global`（自动顺位），免费高星牌是 `empty_build_tile`（任意空格）。
        /// </summary>
        public string TargetModeFree = "";
        public string Effect = "";
        public int CostCp;
        /// <summary>卡组里的副本数（一张卡 = 几张牌）。</summary>
        public int Count = 1;
        /// <summary>一张征召牌在**每个**匹配格子上产几名独立单兵。</summary>
        public int Units = 1;
        /// <summary>per_cell（每个匹配格各产，默认）/ split（总数分摊）。</summary>
        public string UnitsMode = "per_cell";

        public bool PerCell => UnitsMode != "split";

        /// <summary>Exhaust 由 lifecycle 派生（数据只有一处真源）。</summary>
        public bool Exhaust => Lifecycle == CardLifecycles.Exhaust;
        /// <summary>本轮免费牌（三合一的产物）。</summary>
        public bool TempFree => Lifecycle == CardLifecycles.TempFreeThisTurn;
    }

    public sealed class StrategyDef
    {
        public string Id = "";
        public string DisplayName = "";
        public double MoveMult = 1.0;
        public double ArmorMult = 1.0;
        public double CritAdd;
        /// <summary>本回合征召牌产出数量的倍率（只乘在征召牌上，不跨回合）。</summary>
        public double TrainCountMult = 1.0;
    }

    /// <summary>棋盘开局预设：按 (col,row) 指定，role=keep 的那条落在主堡格上。</summary>
    public sealed class StartBuilding
    {
        public string Building = "";
        public int Col = -1;
        public int Row = -1;
        /// <summary>keep = 主堡格；空 = 普通可建造格。</summary>
        public string Role = "";
        public int Star = 1;

        public bool IsKeep => string.Equals(Role, "keep", StringComparison.Ordinal);
    }

    /// <summary>
    /// planning.json 的装载与校验（2026-11-27 冻结版）。
    ///
    /// 口径：
    ///   · 短局只消耗 CP，**没有人口上限拦截**；单位权重只在 units.json 的 pop_weight；
    ///   · 建造牌 lifecycle=exhaust（打出即移出本局），征召/策略 normal（循环）；
    ///   · 建筑效果全部是数据（grants + effects），结算走 <see cref="TriggerBus"/>/<see cref="MechanicBus"/>；
    ///   · 三合一走 <see cref="MergePipeline"/>，产物是本轮免费高星建造牌。
    /// </summary>
    public sealed class PlanningConfig
    {
        /// <summary>
        /// 2026-11-27 StS 口径：每轮固定 3 CP，不跨轮结余。
        /// `CpStart` 必须等于 `CpPerPlanning`（首轮也一样），`CpCap` = 3。
        /// </summary>
        public int CpStart = 3;
        public int CpPerPlanning = 3;
        public int CpCap = 3;

        public int Draw = 5;
        public int MaxHand = 10;
        public List<string> OpeningHand = new List<string>();

        public int MergeRequired = 3;
        public int MaxStar = 3;
        /// <summary>
        /// 三合一产物剥离免费标签后的费用倍率（按星级取）。
        /// 1 CP 卡 → ★2/★3 = 2/2；2 CP 兵营 → ★2/★3 = 3/3（再高也封顶到 <see cref="CpCap"/>）。
        /// </summary>
        public double[] StarCostMult = { 1.0, 1.6, 2.4 };

        public double[] StarAttack = { 1.0, 1.35, 1.8 };
        public double[] StarHp = { 1.0, 1.4, 2.0 };
        public double[] StarPop = { 1.0, 1.4, 2.0 };

        public int Cols = 6;
        public int Rows = 3;
        public List<StartBuilding> StartBuildings = new List<StartBuilding>();

        // ---- 建筑落位（表现层规格，但安全阵列区要读它避开底座）----
        /// <summary>建筑底座水平占地 / 单格边长（合法 0.38~0.44）。</summary>
        public double FootprintRatio = 0.41;
        /// <summary>底座中心相对格中心的本地方向偏移（以格边长为单位）。</summary>
        public double AnchorU = -0.26;
        public double AnchorV = -0.26;

        /// <summary>(dCol,dRow) 偏移表：vertical / horizontal / all。邻接查询的唯一数据源。</summary>
        public readonly Dictionary<string, List<int[]>> Axes = new Dictionary<string, List<int[]>>(StringComparer.Ordinal);

        public readonly Dictionary<string, BuildingDef> Buildings = new Dictionary<string, BuildingDef>(StringComparer.Ordinal);
        public readonly Dictionary<string, CardDef> Cards = new Dictionary<string, CardDef>(StringComparer.Ordinal);
        public readonly Dictionary<string, StrategyDef> Strategies = new Dictionary<string, StrategyDef>(StringComparer.Ordinal);

        /// <summary>全局机制（遗物/被动）：只有数据，不进代码分支。</summary>
        public readonly List<MechanicDef> Mechanics = new List<MechanicDef>();

        public double StarAttackMult(int star) => Pick(StarAttack, star);
        public double StarHpMult(int star) => Pick(StarHp, star);
        public double StarPopMult(int star) => Pick(StarPop, star);

        /// <summary>
        /// 这张牌**此刻**生效的目标模式：本轮免费牌走 `target_mode_when_free` 覆盖，其余走 `target_mode`。
        /// 界面只读它 —— 不许按卡牌 id 写特判。
        /// </summary>
        public string TargetModeOf(CardDef card, bool freeThisTurn)
        {
            if (card == null) return "";
            if (freeThisTurn && !string.IsNullOrEmpty(card.TargetModeFree)) return card.TargetModeFree;
            return card.TargetMode;
        }

        /// <summary>
        /// 高星建造牌的正常费用（三合一产物剥离免费标签后用）。
        ///
        /// **死牌保护**：结果一律封顶在 <see cref="CpCap"/>（3 CP）。
        /// 3 能量下永远打得出去 —— 哪怕制作人把 star_cost_mult 调成 9 倍，
        /// 校验层（<see cref="Validate"/>）与这里双保险，绝不产生"永远打不出"的废牌。
        /// </summary>
        public int CostForStar(int baseCost, int star)
        {
            double mult = 1.0;
            if (StarCostMult != null && StarCostMult.Length > 0)
            {
                int i = Math.Max(star, 1) - 1;
                if (i >= StarCostMult.Length) i = StarCostMult.Length - 1;
                mult = StarCostMult[i] > 0.0 ? StarCostMult[i] : 1.0;
            }
            int cost = Math.Max((int)Math.Round(baseCost * mult), baseCost);
            if (CpCap > 0 && cost > CpCap) cost = CpCap;
            return Math.Max(cost, 0);
        }

        private static double Pick(double[] arr, int star)
        {
            if (arr == null || arr.Length == 0) return 1.0;
            int i = star - 1;
            if (i < 0) i = 0;
            if (i >= arr.Length) i = arr.Length - 1;
            return arr[i] > 0.0 ? arr[i] : 1.0;
        }

        /// <summary>牌堆初始内容：每个 card.count = 牌堆里的副本数。</summary>
        public List<string> MakeDeck()
        {
            var deck = new List<string>();
            foreach (var c in Cards.Values)
            {
                for (int i = 0; i < Math.Max(c.Count, 1); i++) deck.Add(c.Id);
            }
            deck.Sort(StringComparer.Ordinal);
            return deck;
        }

        /// <summary>某条轴的偏移表；未知轴退化成四邻。</summary>
        public List<int[]> AxisOf(string axis)
        {
            if (!string.IsNullOrEmpty(axis) && Axes.TryGetValue(axis, out List<int[]> list)) return list;
            if (Axes.TryGetValue(AxisNames.All, out List<int[]> all)) return all;
            return new List<int[]> { new[] { 0, -1 }, new[] { 0, 1 }, new[] { -1, 0 }, new[] { 1, 0 } };
        }

        public static PlanningConfig FromDict(IDictionary<string, object> d, UnitCatalog units, List<string> notes)
        {
            var cfg = new PlanningConfig();
            if (d == null)
            {
                notes.Add("planning 配置为空");
                return cfg;
            }

            var cp = JVal.Dict(d, "cp");
            if (cp != null)
            {
                cfg.CpStart = JVal.Int(cp, "start", cfg.CpStart);
                cfg.CpPerPlanning = JVal.Int(cp, "per_planning", cfg.CpPerPlanning);
                cfg.CpCap = JVal.Int(cp, "cap", cfg.CpCap);
            }
            else notes.Add("缺少 cp");

            var hand = JVal.Dict(d, "hand");
            if (hand != null)
            {
                cfg.Draw = JVal.Int(hand, "draw", cfg.Draw);
                cfg.MaxHand = JVal.Int(hand, "max", cfg.MaxHand);
                var opening = JVal.StringArray(hand, "opening");
                if (opening != null) cfg.OpeningHand.AddRange(opening);
            }
            else notes.Add("缺少 hand");

            var merge = JVal.Dict(d, "merge");
            if (merge != null)
            {
                cfg.MergeRequired = JVal.Int(merge, "required", cfg.MergeRequired);
                cfg.MaxStar = JVal.Int(merge, "max_star", cfg.MaxStar);
                var mult = JVal.DoubleArray(merge, "star_cost_mult", 3);
                if (mult != null) cfg.StarCostMult = mult;
            }

            var star = JVal.Dict(d, "star");
            if (star != null)
            {
                var a = JVal.DoubleArray(star, "attack_mult", 3);
                if (a != null) cfg.StarAttack = a;
                var h = JVal.DoubleArray(star, "hp_mult", 3);
                if (h != null) cfg.StarHp = h;
                var p = JVal.DoubleArray(star, "pop_mult", 3);
                if (p != null) cfg.StarPop = p;
            }
            else notes.Add("缺少 star");

            // ---- 轴表（先装载：棋盘邻接与建筑效果都要用）----
            var axes = JVal.Dict(d, "axes");
            if (axes != null)
            {
                foreach (var kv in axes)
                {
                    if (kv.Value is not List<object>) continue;
                    var rows = JVal.AsList(kv.Value);
                    if (rows == null) continue;
                    var list = new List<int[]>();
                    foreach (object o in rows)
                    {
                        var pair = JVal.AsList(o);
                        if (pair == null || pair.Count < 2) continue;
                        list.Add(new[] { JVal.ToInt(pair[0], 0), JVal.ToInt(pair[1], 0) });
                    }
                    if (list.Count > 0) cfg.Axes[kv.Key] = list;
                }
            }
            if (!cfg.Axes.ContainsKey(AxisNames.Vertical))
                cfg.Axes[AxisNames.Vertical] = new List<int[]> { new[] { 0, -1 }, new[] { 0, 1 } };
            if (!cfg.Axes.ContainsKey(AxisNames.Horizontal))
                cfg.Axes[AxisNames.Horizontal] = new List<int[]> { new[] { -1, 0 }, new[] { 1, 0 } };
            if (!cfg.Axes.ContainsKey(AxisNames.All))
                cfg.Axes[AxisNames.All] = new List<int[]> { new[] { 0, -1 }, new[] { 0, 1 }, new[] { -1, 0 }, new[] { 1, 0 } };

            var board = JVal.Dict(d, "board");
            if (board != null)
            {
                cfg.Cols = JVal.Int(board, "cols", cfg.Cols);
                cfg.Rows = JVal.Int(board, "rows", cfg.Rows);
                var start = JVal.List(board, "start");
                if (start != null)
                {
                    foreach (var item in start)
                    {
                        var sd = JVal.AsDict(item);
                        if (sd == null) continue;
                        cfg.StartBuildings.Add(new StartBuilding
                        {
                            Building = JVal.Str(sd, "building", ""),
                            Col = JVal.Int(sd, "col", -1),
                            Row = JVal.Int(sd, "row", -1),
                            Role = JVal.Str(sd, "role", ""),
                            Star = Math.Max(JVal.Int(sd, "star", 1), 1),
                        });
                    }
                }
            }
            else notes.Add("缺少 board");

            var placement = JVal.Dict(d, "placement");
            if (placement != null)
            {
                cfg.FootprintRatio = JVal.Double(placement, "footprint_ratio", cfg.FootprintRatio);
                cfg.AnchorU = JVal.Double(placement, "anchor_u", cfg.AnchorU);
                cfg.AnchorV = JVal.Double(placement, "anchor_v", cfg.AnchorV);
            }

            var buildings = JVal.List(d, "buildings");
            if (buildings == null)
            {
                notes.Add("缺少 buildings");
            }
            else
            {
                foreach (var item in buildings)
                {
                    var bd = JVal.AsDict(item);
                    if (bd == null) continue;
                    var b = new BuildingDef
                    {
                        Id = JVal.Str(bd, "id", ""),
                        DisplayName = JVal.Str(bd, "display_name", ""),
                        Kind = JVal.Str(bd, "kind", ""),
                        Tag = JVal.Str(bd, "tag", ""),
                        Armor = JVal.Double(bd, "armor", 0.0),
                        Hp = JVal.Double(bd, "hp", 0.0),
                        Buildable = JVal.Bool(bd, "buildable", false),
                    };
                    string armorName = JVal.Str(bd, "armor_type", "重甲");
                    b.ArmorType = CombatTypes.TryParseArmor(armorName, out int ar) ? ar : -1;
                    var trains = JVal.StringArray(bd, "trains");
                    if (trains != null) b.Trains.AddRange(trains);
                    var grants = JVal.StringArray(bd, "grants");
                    if (grants != null) b.Grants.AddRange(grants);

                    var effects = JVal.List(bd, "effects");
                    if (effects != null)
                    {
                        foreach (object eo in effects)
                        {
                            var ed = JVal.AsDict(eo);
                            if (ed == null) continue;
                            var eff = new BuildingEffect
                            {
                                Id = JVal.Str(ed, "id", ""),
                                Trigger = JVal.Str(ed, "trigger", TriggerBus.OnRecruit),
                                Grant = JVal.Str(ed, "grant", ""),
                                Scope = JVal.Str(ed, "scope", "neighbors"),
                                Axis = JVal.Str(ed, "axis", AxisNames.Vertical),
                                Radius = JVal.Int(ed, "radius", 1),
                                IncludeSelf = JVal.Bool(ed, "include_self", false),
                            };
                            var body = JVal.Dict(ed, "effect");
                            if (body != null)
                            {
                                eff.UnitsAdd = JVal.Int(body, "units_add", 0);
                                eff.RangeAdd = JVal.Double(body, "range_add", 0.0);
                                eff.RangedOnly = JVal.Bool(body, "ranged_only", false);
                            }
                            var per = JVal.DoubleArray(ed, "per_star", 3);
                            if (per != null) eff.PerStar = per;
                            b.Effects.Add(eff);
                        }
                    }

                    var eco = JVal.Dict(bd, "economy");
                    if (eco != null)
                    {
                        b.Economy = new BuildingEconomy();
                        var cps = JVal.DoubleArray(eco, "cp_per_planning", 3);
                        if (cps != null)
                        {
                            b.Economy.CpPerPlanning = new int[cps.Length];
                            for (int i = 0; i < cps.Length; i++)
                                b.Economy.CpPerPlanning[i] = (int)Math.Round(cps[i]);
                        }
                    }

                    var def = JVal.Dict(bd, "defense");
                    if (def != null)
                    {
                        b.Defense = new BuildingDefense
                        {
                            Unit = JVal.Str(def, "unit", ""),
                            CountPerBuilding = JVal.Int(def, "count_per_building", 1),
                            Anchor = JVal.Str(def, "anchor", "flank"),
                        };
                    }

                    if (cfg.Buildings.ContainsKey(b.Id))
                        notes.Add($"建筑 id 重复：{b.Id}（后一条会覆盖前一条）");
                    cfg.Buildings[b.Id] = b;
                }
            }

            var strategies = JVal.Dict(d, "strategies");
            if (strategies != null)
            {
                foreach (var kv in strategies)
                {
                    var sd = JVal.AsDict(kv.Value);
                    if (sd == null) continue;
                    cfg.Strategies[kv.Key] = new StrategyDef
                    {
                        Id = kv.Key,
                        DisplayName = JVal.Str(sd, "display_name", kv.Key),
                        MoveMult = JVal.Double(sd, "move_mult", 1.0),
                        ArmorMult = JVal.Double(sd, "armor_mult", 1.0),
                        CritAdd = JVal.Double(sd, "crit_add", 0.0),
                        TrainCountMult = JVal.Double(sd, "train_count_mult", 1.0),
                    };
                }
            }

            var cards = JVal.List(d, "cards");
            if (cards == null)
            {
                notes.Add("缺少 cards");
            }
            else
            {
                foreach (var item in cards)
                {
                    var cd = JVal.AsDict(item);
                    if (cd == null) continue;
                    string cardType = JVal.Str(cd, "card_type", JVal.Str(cd, "kind", ""));
                    var c = new CardDef
                    {
                        Id = JVal.Str(cd, "id", ""),
                        DisplayName = JVal.Str(cd, "display_name", ""),
                        CardType = cardType,
                        Lifecycle = JVal.Str(cd, "lifecycle", CardLifecycles.Normal),
                        Building = JVal.Str(cd, "building", ""),
                        Unit = JVal.Str(cd, "unit", ""),
                        // 兼容旧字段：tag → building_tag → target_tag
                        TargetTag = JVal.Str(cd, "target_tag",
                            JVal.Str(cd, "building_tag", JVal.Str(cd, "tag", "recruit"))),
                        TargetMode = JVal.Str(cd, "target_mode", ""),
                        TargetModeFree = JVal.Str(cd, "target_mode_when_free", ""),
                        Effect = JVal.Str(cd, "effect", ""),
                        CostCp = JVal.Int(cd, "cost_cp", 0),
                        Count = JVal.Int(cd, "count", 1),
                        Units = JVal.Int(cd, "units", 1),
                        UnitsMode = JVal.Str(cd, "units_mode", "per_cell"),
                    };
                    switch (cardType)
                    {
                        case "build": c.Kind = CardKind.Build; break;
                        case "recruit":
                        case "train": c.Kind = CardKind.Recruit; break;
                        case "strategy": c.Kind = CardKind.Strategy; break;
                        case "general": c.Kind = CardKind.General; break;
                        default:
                            c.Kind = (CardKind)(-1);
                            notes.Add($"卡 {c.Id}：card_type={cardType} 非法（recruit/build/strategy/general）");
                            break;
                    }
                    if (!CardLifecycles.IsValid(c.Lifecycle))
                        notes.Add($"卡 {c.Id}：lifecycle={c.Lifecycle} 非法（normal/exhaust/power_persist/temp_free_this_turn）");
                    if (cfg.Cards.ContainsKey(c.Id))
                        notes.Add($"卡 id 重复：{c.Id}（后一条会覆盖前一条）");
                    cfg.Cards[c.Id] = c;
                }
            }

            var mechanics = JVal.List(d, "mechanics");
            if (mechanics != null)
            {
                foreach (var item in mechanics)
                {
                    var md = JVal.AsDict(item);
                    if (md == null) continue;
                    if (!JVal.Bool(md, "enabled", true)) continue;
                    cfg.Mechanics.Add(MechanicBus.ParseDef(md, notes));
                }
            }

            _ = units;
            return cfg;
        }

        public List<string> Validate(UnitCatalog units)
        {
            var errors = new List<string>();

            if (CpStart < 0 || CpPerPlanning < 0 || CpCap <= 0)
                errors.Add($"cp 配置非法（start={CpStart} per={CpPerPlanning} cap={CpCap}）");
            if (CpStart > CpCap || CpPerPlanning > CpCap)
                errors.Add($"cp start/per 不能超过 cap（{CpStart}/{CpPerPlanning} > {CpCap}）");
            // 不跨轮结余：每轮都是"从 per_planning 满血开局"，首轮没有额外起手费。
            if (CpStart != CpPerPlanning)
                errors.Add($"cp.start={CpStart} 必须等于 cp.per_planning={CpPerPlanning}（3 CP 经济不跨轮结余）");
            if (Draw < 1 || MaxHand < Draw)
                errors.Add($"hand 配置非法（draw={Draw} max={MaxHand}）");

            if (MergeRequired != 3)
                errors.Add($"merge.required={MergeRequired}，规格是 3 合 1");
            if (MaxStar != 3)
                errors.Add($"merge.max_star={MaxStar}，规格是满 3 星");
            if (StarAttack == null || StarAttack.Length != 3 || StarHp == null || StarHp.Length != 3 ||
                StarPop == null || StarPop.Length != 3)
                errors.Add("star 三个倍率数组都必须是 3 项（1/2/3 星）");
            else if (Math.Abs(StarAttack[0] - 1.0) > 1e-9 || Math.Abs(StarHp[0] - 1.0) > 1e-9)
                errors.Add("1 星倍率必须是 1.0（新造出来不该有隐藏加成）");
            if (StarCostMult == null || StarCostMult.Length != 3 || StarCostMult[0] < 1.0)
                errors.Add("merge.star_cost_mult 必须是 3 项且首项 >= 1.0");

            if (Cols < 1 || Cols > 12) errors.Add($"board.cols={Cols} 越界（1..12）");
            if (FootprintRatio < 0.38 || FootprintRatio > 0.44)
                errors.Add($"placement.footprint_ratio={FootprintRatio} 越界（0.38..0.44）");
            if (Rows != 3) errors.Add($"board.rows={Rows}，冻结规格是每列 3 格");

            // 开局预设（2026-11-28 第 1 棒）：**纯 6×3 棋盘内 1 兵营 + 2 农场**。
            // 棋盘外侧不再有 3D 基地实体；主堡格只作为基地血量锚点留在底壳数据里。
            int startBases = 0, startFarms = 0, startProducers = 0;
            var usedCells = new HashSet<string>(StringComparer.Ordinal);
            foreach (var sb in StartBuildings)
            {
                if (!Buildings.TryGetValue(sb.Building, out BuildingDef b))
                {
                    errors.Add($"开局建筑 {sb.Building} 未定义");
                    continue;
                }
                if (b.Kind == BuildingKinds.Keep) { startBases += 1; }
                else if (b.Tag == "farm") startFarms += 1;
                if (b.Kind == BuildingKinds.Producer) startProducers += 1;

                if (sb.IsKeep) continue;
                if (sb.Col < 0 || sb.Col >= Cols || sb.Row < 0 || sb.Row >= Rows)
                    errors.Add($"开局建筑 {sb.Building} 的 (col,row)=({sb.Col},{sb.Row}) 越界");
                else if (!usedCells.Add($"{sb.Col},{sb.Row}"))
                    errors.Add($"开局建筑 ({sb.Col},{sb.Row}) 重复");
            }
            if (startBases != 0)
                errors.Add($"开局不该再有 3D 基地（kind=keep）开局建筑，现在是 {startBases}");
            if (startFarms != 2 || startProducers != 1)
                errors.Add($"开局预设必须是 2 农场 + 1 产兵建筑（纯 6×3 棋盘内），现在是 {startFarms}/{startProducers}");

            foreach (var kv in Buildings)
            {
                var b = kv.Value;
                if (string.IsNullOrEmpty(b.Id)) errors.Add("建筑缺 id");
                if (string.IsNullOrEmpty(b.Tag)) errors.Add($"建筑 {b.Id} 缺 tag");
                if (!BuildingKinds.IsValid(b.Kind))
                    errors.Add($"建筑 {b.Id} 的 kind={b.Kind} 非法（keep/producer/economy/support/defense）");
                if (!CombatTypes.IsValidArmor(b.ArmorType))
                    errors.Add($"建筑 {b.Id} 的 armor_type 非法");
                if (b.Hp <= 0.0) errors.Add($"建筑 {b.Id} 的 hp<=0");
                if (b.Kind == BuildingKinds.Producer && b.Trains.Count == 0)
                    errors.Add($"产兵建筑 {b.Id} 的 trains 为空");
                if (b.Kind != BuildingKinds.Producer && b.Trains.Count > 0)
                    errors.Add($"非产兵建筑 {b.Id} 不该有 trains");
                foreach (var uid in b.Trains)
                {
                    if (units == null || units.Get(uid) == null)
                        errors.Add($"建筑 {b.Id} trains → 未定义单位 {uid}");
                }
                foreach (var g in b.Grants)
                {
                    if (string.IsNullOrWhiteSpace(g)) errors.Add($"建筑 {b.Id} 的 grants 里有空标签");
                }
                foreach (BuildingEffect e in b.Effects)
                {
                    if (!TriggerBus.IsValidTrigger(e.Trigger))
                        errors.Add($"建筑 {b.Id} 效果 {e.Id} 的 trigger={e.Trigger} 非法");
                    if (e.Scope != "self" && e.Scope != "neighbors")
                        errors.Add($"建筑 {b.Id} 效果 {e.Id} 的 scope={e.Scope} 非法（self/neighbors）");
                    if (e.Scope == "neighbors" &&
                        e.Axis != AxisNames.Vertical && e.Axis != AxisNames.Horizontal && e.Axis != AxisNames.All)
                        errors.Add($"建筑 {b.Id} 效果 {e.Id} 的 axis={e.Axis} 非法（vertical/horizontal/all）");
                    if (e.Radius < 0 || e.Radius > 3)
                        errors.Add($"建筑 {b.Id} 效果 {e.Id} 的 radius={e.Radius} 越界（0..3）");
                    if (string.IsNullOrWhiteSpace(e.Grant))
                        errors.Add($"建筑 {b.Id} 效果 {e.Id} 缺 grant（层名）");
                    if (e.UnitsAdd == 0 && Math.Abs(e.RangeAdd) < 1e-9)
                        errors.Add($"建筑 {b.Id} 效果 {e.Id} 没有任何原子数值（units_add / range_add）");
                }
                if (b.Economy != null)
                {
                    if (b.Kind != BuildingKinds.Economy)
                        errors.Add($"建筑 {b.Id} 有 economy 但 kind={b.Kind}（应为 economy）");
                    foreach (int v in b.Economy.CpPerPlanning)
                        if (v < 0 || v > 6) errors.Add($"建筑 {b.Id} 的 economy.cp_per_planning={v} 越界（0..6）");
                }
                if (b.Defense != null)
                {
                    if (b.Kind != BuildingKinds.Defense)
                        errors.Add($"建筑 {b.Id} 有 defense 但 kind={b.Kind}（应为 defense）");
                    UnitDef tower = units != null ? units.Get(b.Defense.Unit) : null;
                    if (tower == null) errors.Add($"建筑 {b.Id} 的 defense.unit={b.Defense.Unit} 未定义");
                    else if (!tower.Static) errors.Add($"建筑 {b.Id} 的 defense.unit={b.Defense.Unit} 不是 static 单位");
                    if (b.Defense.CountPerBuilding < 1 || b.Defense.CountPerBuilding > 4)
                        errors.Add($"建筑 {b.Id} 的 defense.count_per_building={b.Defense.CountPerBuilding} 越界（1..4）");
                    if (b.Defense.Anchor != "flank" && b.Defense.Anchor != "center")
                        errors.Add($"建筑 {b.Id} 的 defense.anchor={b.Defense.Anchor} 非法（flank/center）");
                }
            }

            var seenCards = new HashSet<string>(StringComparer.Ordinal);
            int buildCards = 0, recruitCards = 0, strategyCards = 0, deckSize = 0;
            foreach (var kv in Cards)
            {
                var c = kv.Value;
                if (string.IsNullOrEmpty(c.Id)) errors.Add("卡缺 id");
                if (!seenCards.Add(c.Id)) errors.Add($"卡 {c.Id} 重复");
                if (string.IsNullOrWhiteSpace(c.DisplayName)) errors.Add($"卡 {c.Id} 缺 display_name");
                if (c.Count < 1) errors.Add($"卡 {c.Id} 的 count<1");
                if (c.CostCp < 0) errors.Add($"卡 {c.Id} 的 cost_cp<0");
                // 3 CP 经济：单张牌的费用不能超过一轮的全部能量（否则抽到就是死牌）。
                if (CpCap > 0 && c.CostCp > CpCap)
                    errors.Add($"卡 {c.Id} 的 cost_cp={c.CostCp} 超过单轮 CP 上限 {CpCap}（会变成死牌）");
                if (!CardLifecycles.IsValid(c.Lifecycle)) errors.Add($"卡 {c.Id} 的 lifecycle 非法");
                // 拖拽出牌的目标模式：必须是 4 个合法枚举之一（缺省也算错 —— 界面不许猜）。
                if (!CardTargetModes.IsValid(c.TargetMode))
                {
                    errors.Add($"卡 {c.Id} 的 target_mode='{c.TargetMode}' 非法（必须是 {CardTargetModes.List()}）");
                }
                if (!string.IsNullOrEmpty(c.TargetModeFree) && !CardTargetModes.IsValid(c.TargetModeFree))
                {
                    errors.Add($"卡 {c.Id} 的 target_mode_when_free='{c.TargetModeFree}' 非法（必须是 {CardTargetModes.List()}）");
                }
                else if (!string.IsNullOrEmpty(c.TargetModeFree) && c.Kind != CardKind.Build)
                {
                    errors.Add($"卡 {c.Id} 写了 target_mode_when_free，但它不是建造牌（本轮免费牌只会是建造牌）");
                }
                if (c.Kind == CardKind.Recruit && c.TargetMode != CardTargetModes.FriendlyRecruitTile)
                {
                    errors.Add($"征召牌 {c.Id} 的 target_mode 必须是 {CardTargetModes.FriendlyRecruitTile}（要指向兵营格）");
                }
                if (c.Kind == CardKind.Build && c.TargetMode == CardTargetModes.FriendlyRecruitTile)
                {
                    errors.Add($"建造牌 {c.Id} 不能用 {CardTargetModes.FriendlyRecruitTile}（那是征召牌的落点口径）");
                }
                if ((int)c.Kind < 0)
                {
                    errors.Add($"卡 {c.Id} 的 card_type 非法");
                    continue;
                }
                deckSize += Math.Max(c.Count, 1);

                switch (c.Kind)
                {
                    case CardKind.Build:
                        buildCards++;
                        if (!Buildings.TryGetValue(c.Building, out BuildingDef bdef))
                        {
                            errors.Add($"建造牌 {c.Id} → 未定义建筑 {c.Building}");
                        }
                        else if (!bdef.Buildable)
                        {
                            errors.Add($"建造牌 {c.Id} → 建筑 {c.Building} 不可建造");
                        }
                        if (c.Lifecycle != CardLifecycles.Exhaust)
                            errors.Add($"建造牌 {c.Id} 必须 lifecycle=exhaust（打出即移出本局）");
                        // 死牌保护（反向验错靶子）：任意星级的恢复费用都必须 ≤ 单轮 CP 上限。
                        for (int star = 1; star <= Math.Max(MaxStar, 1); star++)
                        {
                            int restored = CostForStar(c.CostCp, star);
                            if (CpCap > 0 && restored > CpCap)
                                errors.Add($"建造牌 {c.Id} 的 ★{star} 恢复费用 {restored} 超过 CP 上限 {CpCap}（死牌）");
                        }
                        break;

                    case CardKind.Recruit:
                        recruitCards++;
                        if (units == null || units.Get(c.Unit) == null)
                            errors.Add($"征召牌 {c.Id} → 未定义单位 {c.Unit}");
                        else if (!units.Get(c.Unit).Enabled)
                            errors.Add($"征召牌 {c.Id} → 单位 {c.Unit} 已禁用");
                        if (string.IsNullOrEmpty(c.TargetTag))
                        {
                            errors.Add($"征召牌 {c.Id} 缺 target_tag（按格子标签产兵）");
                        }
                        else
                        {
                            int granted = 0;
                            foreach (var bd in Buildings.Values)
                            {
                                if (bd.HasGrant(c.TargetTag)) granted++;
                            }
                            if (granted == 0)
                            {
                                errors.Add($"征召牌 {c.Id} 的 target_tag={c.TargetTag} 没有任何建筑授予");
                            }
                            bool trains = false;
                            foreach (var bd in Buildings.Values)
                            {
                                if (bd.HasGrant(c.TargetTag) && bd.Trains.Contains(c.Unit)) trains = true;
                            }
                            if (!trains)
                                errors.Add($"征召牌 {c.Id} → 授予 {c.TargetTag} 的建筑都不训练 {c.Unit}");
                        }
                        if (c.Lifecycle != CardLifecycles.Normal && c.Lifecycle != CardLifecycles.TempFreeThisTurn)
                            errors.Add($"征召牌 {c.Id} 必须循环（lifecycle=normal）");
                        if (c.Units < 1 || c.Units > 12)
                            errors.Add($"征召牌 {c.Id} 的 units={c.Units} 越界（1..12 名单兵）");
                        if (c.UnitsMode != "per_cell" && c.UnitsMode != "per_building" && c.UnitsMode != "split")
                            errors.Add($"征召牌 {c.Id} 的 units_mode={c.UnitsMode} 非法（per_cell/split）");
                        break;

                    case CardKind.Strategy:
                        strategyCards++;
                        if (!Strategies.ContainsKey(c.Effect))
                            errors.Add($"策略牌 {c.Id} → 未定义策略 {c.Effect}");
                        if (c.Lifecycle != CardLifecycles.Normal)
                            errors.Add($"策略牌 {c.Id} 必须循环（lifecycle=normal）");
                        break;

                    case CardKind.General:
                        errors.Add($"通用牌 {c.Id} 尚未实现（当前允许的类型但禁止上牌）");
                        break;
                }
            }

            foreach (var kv in Strategies)
            {
                if (kv.Value.TrainCountMult < 1.0 || kv.Value.TrainCountMult > 3.0)
                    errors.Add($"策略 {kv.Key} 的 train_count_mult={kv.Value.TrainCountMult} 越界（1.0..3.0）");
            }

            if (buildCards == 0) errors.Add("没有建造牌");
            if (recruitCards == 0) errors.Add("没有征召牌");
            if (deckSize < Draw)
                errors.Add($"牌堆只有 {deckSize} 张，少于每轮抽牌数 {Draw}");

            // 起手牌：必须真实存在，且副本数够
            var openingCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var id in OpeningHand)
            {
                if (!Cards.ContainsKey(id))
                {
                    errors.Add($"起手牌 {id} 未定义");
                    continue;
                }
                openingCounts.TryGetValue(id, out int n);
                openingCounts[id] = n + 1;
            }
            foreach (var kv in openingCounts)
            {
                if (kv.Value > Cards[kv.Key].Count)
                    errors.Add($"起手牌 {kv.Key} 要 {kv.Value} 张，但卡组只有 {Cards[kv.Key].Count} 张");
            }
            if (OpeningHand.Count > MaxHand)
                errors.Add($"起手牌 {OpeningHand.Count} 张超过手牌上限 {MaxHand}");

            // 机制总线：数据驱动定义必须自洽
            errors.AddRange(MechanicBus.Validate(Mechanics));
            return errors;
        }
    }
}
