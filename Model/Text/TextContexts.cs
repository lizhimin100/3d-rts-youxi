using System;
using System.Collections.Generic;
using System.Globalization;

namespace WarIsland.Model.Text
{
    /// <summary>
    /// 实体 → 模板变量字典（**唯一实现**）。
    ///
    /// 为什么集中在一处：运行时 HUD 与编辑器「说明文案」的实时预览必须算出**同一组变量**，
    /// 否则策划在编辑器里看到的成品和玩家在游戏里看到的不一样（这类 bug 最难查）。
    ///
    /// 输入是 JSON 行的纯 .NET 形态（string / double / long / bool / List&lt;object&gt; / Dictionary&lt;string,object&gt;），
    /// 不依赖 Godot，也不依赖编辑器那套 JSON DOM。
    /// </summary>
    public static class TextContexts
    {
        /// <summary>实体种类：unit / card / building / enemy / intent。</summary>
        public static readonly string[] Kinds = { "unit", "card", "building", "enemy", "intent" };

        /// <summary>给 UI 用的变量芯片（名字 + 中文说明）。</summary>
        public sealed class VarChip
        {
            public string Name = "";
            public string Label = "";
            public string Value = "";
        }

        /// <summary>
        /// 取某个实体的变量表。<paramref name="related"/> 是关联实体（卡牌 → 它产出的单位/建筑；意图 → 它的敌人）。
        /// </summary>
        public static Dictionary<string, string> For(
            string kind,
            IReadOnlyDictionary<string, object> row,
            IReadOnlyDictionary<string, IReadOnlyDictionary<string, object>> related = null)
        {
            var ctx = new Dictionary<string, string>(StringComparer.Ordinal);
            if (row == null) return ctx;

            // ① 先把这一行里所有标量字段按原名放进去（{hp} / {attack_damage} / {cost_cp} 直接可用）
            foreach (var kv in row)
            {
                string s = ScalarText(kv.Value);
                if (s != null) ctx[kv.Key] = s;
            }
            // 名字别名
            if (row.ContainsKey("display_name")) ctx["name"] = Str(row, "display_name");
            if (row.ContainsKey("i18n_name")) ctx["name_key"] = Str(row, "i18n_name");

            switch (kind)
            {
                case "unit":
                    UnitAliases(ctx, row);
                    break;
                case "card":
                    CardAliases(ctx, row, related);
                    break;
                case "building":
                    BuildingAliases(ctx, row);
                    break;
                case "enemy":
                    EnemyAliases(ctx, row);
                    break;
                case "intent":
                    IntentAliases(ctx, row, related);
                    break;
            }
            return ctx;
        }

        /// <summary>该实体当前可用的变量芯片（按业务优先级排，只列真的存在的）。</summary>
        public static List<VarChip> Chips(
            string kind,
            IReadOnlyDictionary<string, object> row,
            IReadOnlyDictionary<string, IReadOnlyDictionary<string, object>> related = null)
        {
            var ctx = For(kind, row, related);
            var chips = new List<VarChip>();
            foreach (string name in Preferred(kind))
            {
                string value;
                if (!ctx.TryGetValue(name, out value)) continue;
                chips.Add(new VarChip { Name = name, Label = Label(kind, name), Value = value });
            }
            return chips;
        }

        /// <summary>变量名对应的中文说明（UI 芯片 / 文档都用这一张表）。</summary>
        public static string Label(string kind, string name)
        {
            string key = kind + "." + name;
            string label;
            if (Labels.TryGetValue(key, out label)) return label;
            if (Labels.TryGetValue(name, out label)) return label;
            return name;
        }

        /// <summary>芯片展示顺序（也是"这个实体能引用哪些变量"的权威清单）。</summary>
        public static IEnumerable<string> Preferred(string kind)
        {
            switch (kind)
            {
                case "unit":
                    return new[]
                    {
                        "hp", "atk", "armor", "attack_cooldown", "attack_range", "move_speed",
                        "pop_weight", "hit", "dodge", "crit", "is_tower", "star",
                    };
                case "card":
                    return new[]
                    {
                        "cost", "count", "count2", "value2", "unit", "star", "card_type", "lifecycle", "copies",
                        "unit.hp", "unit.atk", "unit.armor", "hp", "armor",
                    };
                case "building":
                    return new[]
                    {
                        "hp", "armor", "star", "tier", "aura_value", "effect_value",
                        "units_add", "range_add", "tag",
                    };
                case "enemy":
                    return new[]
                    {
                        "max_hp", "threat", "block_cap", "start_block", "intent_count", "faction",
                    };
                case "intent":
                    return new[]
                    {
                        "intent_type", "count", "n", "tower_count", "stacks",
                        "buff_stacks", "debuff_stacks", "weight", "enemy.max_hp", "enemy.name",
                    };
                default:
                    return new[] { "id", "name" };
            }
        }

        // ===================================================================
        // 各实体别名
        // ===================================================================
        private static void UnitAliases(Dictionary<string, string> ctx, IReadOnlyDictionary<string, object> row)
        {
            Put(ctx, "atk", NumText(row, "attack_damage"));
            Put(ctx, "damage", NumText(row, "attack_damage"));
            Put(ctx, "pop_weight", NumText(row, "pop_weight"));
            var pop = Arr(row, "pop_weight");
            if (pop != null)
            {
                for (int i = 0; i < pop.Count && i < 3; i++)
                    ctx["pop_weight_" + (i + 1)] = ScalarText(pop[i]) ?? "0";
            }
            bool tower = BoolOf(row, "is_tower") || BoolOf(row, "static");
            ctx["is_tower"] = tower ? "1" : "0";
            if (!ctx.ContainsKey("star")) ctx["star"] = "1";
        }

        private static void CardAliases(
            Dictionary<string, string> ctx,
            IReadOnlyDictionary<string, object> row,
            IReadOnlyDictionary<string, IReadOnlyDictionary<string, object>> related)
        {
            Put(ctx, "cost", NumText(row, "cost_cp"));

            // BATON_05B：卡面人数统一从**生产命令**读：
            //   · production.entries[0/1].count（convert / replace / add，正式迁移后的唯一口径）；
            //   · mode=base 的通用命令没有固定人数（由落点建筑 base_production 决定）→ 不写死；
            //   · 旧 spawn_entries 只作兼容兜底（迁移前数据 / 外部夹具）。
            // {count} = 第一项，{count2} = 第二项（混编如「征召」：2 步兵 + 2 弩手）。
            string spawn = ProductionCountText(row, 0);
            string second = ProductionCountText(row, 1);
            if (spawn != null)
            {
                ctx["spawn_count"] = spawn;
                ctx["units"] = spawn;
                ctx["towers"] = spawn;   // 立塔卡的模板一直用 {towers}
                // BATON_10：卡面正文统一写「训练出 {count} 名」——{count} 指**每格产出人数**，
                // 牌堆份数只留给 {copies}（旧口径把 {count} 当份数，会让正文显示 5 名）。
                ctx["count"] = spawn;
            }
            if (second != null) ctx["count2"] = second;
            Put(ctx, "copies", NumText(row, "count"));
            if (!ctx.ContainsKey("count")) Put(ctx, "count", NumText(row, "count"));
            if (!ctx.ContainsKey("star")) ctx["star"] = "1";

            // BATON_12：通用牌的 ops[] 原子效果给卡面提供 {stacks}/{value}/{value2}/{count}。
            // 第一条 ops 是这张牌的主效果（战吼 +1 / 铁壁 2 / 号角 3 …）；第二条的数值给 {value2}
            //（奉献：失去 2 点生命，获得 2/3 点指挥点）。
            object opsRaw;
            if (row.TryGetValue("ops", out opsRaw) && opsRaw is IList<object> ops && ops.Count > 0)
            {
                var op0 = ops[0] as IReadOnlyDictionary<string, object>;
                if (op0 != null)
                {
                    string stacks = op0.ContainsKey("stacks") ? NumText(op0, "stacks") : null;
                    string value = op0.ContainsKey("value") ? NumText(op0, "value") : null;
                    if (!string.IsNullOrEmpty(stacks)) ctx["stacks"] = stacks;
                    if (!string.IsNullOrEmpty(value))
                    {
                        ctx["value"] = value;
                        if (!ctx.ContainsKey("stacks")) ctx["stacks"] = value;
                        // 没有 spawn_entries 的牌（号角/动员/奉献）用第一条效果的数值填 {count}。
                        if (!ctx.ContainsKey("spawn_count") && (!ctx.ContainsKey("count") || ctx["count"] == "0"))
                            ctx["count"] = value;
                    }
                }
                if (ops.Count > 1)
                {
                    var op1 = ops[1] as IReadOnlyDictionary<string, object>;
                    if (op1 != null)
                    {
                        string value2 = op1.ContainsKey("value") ? NumText(op1, "value") : null;
                        if (string.IsNullOrEmpty(value2) && op1.ContainsKey("stacks"))
                            value2 = NumText(op1, "stacks");
                        Put(ctx, "value2", value2);
                    }
                }
            }

            // BATON_05B：语义元数据（由 Model/Planning/CardSemantics.cs 唯一解析）：
            // 动作标签（recruit / fortify）与招募修饰（convert / replace / append）。
            // 界面只读这两个字段，不按卡牌 id / 文案猜测；回响由实例附魔另行追加。
            string cardType = Str(row, "card_type");
            string required = Str(row, "required_tile_strategy");
            bool unplayable = BoolOf(row, "unplayable");
            string actionTag = CardSemantics.ActionTagOf(cardType, required, unplayable);
            if (!string.IsNullOrEmpty(actionTag)) ctx["action_tag"] = actionTag;
            IReadOnlyDictionary<string, object> prod = Obj(row, "production");
            string mode = prod != null ? Str(prod, "mode") : "";
            if (string.IsNullOrEmpty(mode) && row.ContainsKey("spawn_entries") && Arr(row, "spawn_entries") != null)
                mode = ProductionModes.Convert;   // 旧 spawn_entries 卡 = 完整转换
            if (!string.IsNullOrEmpty(mode)) ctx["production_mode"] = mode;
            string modifier = CardSemantics.ModifierOf(cardType, required, unplayable, mode);
            if (!string.IsNullOrEmpty(modifier))
            {
                string kws = string.IsNullOrEmpty(actionTag) ? modifier : actionTag + "," + modifier;
                ctx["keywords"] = kws;
            }
            else if (!string.IsNullOrEmpty(actionTag))
            {
                ctx["keywords"] = actionTag;
            }

            IReadOnlyDictionary<string, object> unit;
            if (related != null && related.TryGetValue("unit", out unit) && unit != null)
            {
                Put(ctx, "unit.hp", NumText(unit, "hp"));
                Put(ctx, "unit.atk", NumText(unit, "attack_damage"));
                Put(ctx, "unit.armor", NumText(unit, "armor"));
                Put(ctx, "unit.attack_cooldown", NumText(unit, "attack_cooldown"));
                Put(ctx, "unit.attack_range", NumText(unit, "attack_range"));
                Put(ctx, "unit.name", Str(unit, "display_name"));
                // BATON_10：卡面正文统一写「训练出 {count} 名{unit}」。
                Put(ctx, "unit", Str(unit, "display_name"));
                Put(ctx, "unit_name", Str(unit, "display_name"));
                // 卡牌说明里 {hp} 指"这张牌产出的单位"，{atk} 同理（与建筑的 {hp} 不冲突：一张牌只可能是其中一类）
                if (!ctx.ContainsKey("hp")) Put(ctx, "hp", NumText(unit, "hp"));
                if (!ctx.ContainsKey("atk")) Put(ctx, "atk", NumText(unit, "attack_damage"));
                if (!ctx.ContainsKey("armor")) Put(ctx, "armor", NumText(unit, "armor"));
            }

            IReadOnlyDictionary<string, object> building;
            if (related != null && related.TryGetValue("building", out building) && building != null)
            {
                Put(ctx, "building.hp", NumText(building, "hp"));
                Put(ctx, "building.armor", NumText(building, "armor"));
                Put(ctx, "building.name", Str(building, "display_name"));
                if (!ctx.ContainsKey("hp")) Put(ctx, "hp", NumText(building, "hp"));
                if (!ctx.ContainsKey("armor")) Put(ctx, "armor", NumText(building, "armor"));
            }
        }

        /// <summary>
        /// 卡牌第 <paramref name="index"/> 项生产数量（BATON_05B）：`production.entries[index].count`。
        /// `mode=base` 的通用命令由落点建筑决定人数 → 返回 null；旧 `spawn_entries` 只作兼容兜底。
        /// </summary>
        private static string ProductionCountText(IReadOnlyDictionary<string, object> row, int index)
        {
            if (row == null) return null;
            object prodRaw;
            if (row.TryGetValue("production", out prodRaw))
            {
                var prod = prodRaw as IReadOnlyDictionary<string, object>;
                if (prod != null)
                {
                    string mode = Str(prod, "mode") ?? "";
                    if (string.Equals(mode, ProductionModes.Base, StringComparison.Ordinal)) return null;
                    var entries = Arr(prod, "entries");
                    if (entries != null && index >= 0 && index < entries.Count)
                    {
                        var entry = entries[index] as IReadOnlyDictionary<string, object>;
                        if (entry != null) return NumText(entry, "count");
                    }
                    return null;
                }
            }
            var list = Arr(row, "spawn_entries");
            if (list != null && index >= 0 && index < list.Count)
            {
                var entry = list[index] as IReadOnlyDictionary<string, object>;
                if (entry != null) return NumText(entry, "count");
            }
            return null;
        }

        /// <summary>
        /// BATON_05B：把 `upgrade{}` 的覆盖字段叠到卡牌行上（文本上下文 / 升级版卡面用）。
        /// 例如突击+ 的 `upgrade.production.entries[0].count=5` 会覆盖基础的 3，
        /// 这样 `{count}` 在普通版与锻造版卡面上都显示真实值。只做浅拷贝，不改原字典。
        /// </summary>
        public static Dictionary<string, object> WithUpgrade(IReadOnlyDictionary<string, object> row)
        {
            var d = new Dictionary<string, object>(StringComparer.Ordinal);
            if (row == null) return d;
            foreach (var kv in row) d[kv.Key] = kv.Value;
            object upRaw;
            if (!row.TryGetValue("upgrade", out upRaw)) return d;
            var up = upRaw as IReadOnlyDictionary<string, object>;
            if (up == null) return d;
            string[] keys =
            {
                "production", "spawn_entries", "ops", "cost_cp", "building_star",
                "abolish", "rarity", "lifecycle", "required_tile_strategy", "target_mode",
            };
            for (int i = 0; i < keys.Length; i++)
            {
                object v;
                if (up.TryGetValue(keys[i], out v)) d[keys[i]] = v;
            }
            // production 与 spawn_entries 是同一份产出的两种写法：升级版写了哪一种，另一种就失效。
            if (up.ContainsKey("production") && !up.ContainsKey("spawn_entries")) d.Remove("spawn_entries");
            if (up.ContainsKey("spawn_entries") && !up.ContainsKey("production")) d.Remove("production");
            return d;
        }

        private static void BuildingAliases(Dictionary<string, string> ctx, IReadOnlyDictionary<string, object> row)
        {
            ctx["star"] = "1";
            ctx["tier"] = "1";
            var effects = Arr(row, "effects");
            string aura = null;
            if (effects != null && effects.Count > 0)
            {
                var first = effects[0] as IReadOnlyDictionary<string, object>;
                if (first != null)
                {
                    var eff = Obj(first, "effect");
                    if (eff != null)
                    {
                        foreach (string key in new[] { "units_add", "range_add", "attack_add", "armor_add", "damage_taken_mult", "hp_add" })
                        {
                            string v = NumText(eff, key);
                            if (v == null) continue;
                            ctx[key] = v;
                            if (aura == null) aura = v;
                        }
                    }
                }
            }
            ctx["aura_value"] = aura ?? "0";
            ctx["effect_value"] = aura ?? "0";
            var defense = Obj(row, "defense");
            if (defense != null) Put(ctx, "defense_count", NumText(defense, "count_per_building"));
        }

        private static void EnemyAliases(Dictionary<string, string> ctx, IReadOnlyDictionary<string, object> row)
        {
            // BATON_5 起意图在每名敌人自己的 intent_pool 里；旧扁平 intents 只作兜底。
            var intents = Arr(row, "intent_pool");
            if (intents == null) intents = Arr(row, "intents");
            ctx["intent_count"] = intents != null ? intents.Count.ToString(CultureInfo.InvariantCulture) : "0";
        }

        /// <summary>
        /// 意图变量表（2026-12-05 BATON_6 切到结构化载荷）。
        ///
        /// 口径必须与运行时 Screens/hud/EnemyStageCell.gd 的 _action_text 一致：
        ///   · {count} = **第一条**出兵载荷的人数（不是总和）；
        ///   · {n} = 全部出兵载荷的人数总和；
        ///   · {tower_count} / {towers} = 全部立塔载荷座数之和；
        ///   · {stacks} = 第一条状态载荷的层数。
        /// 兵种 / 塔 / 状态的中文名由调用方（HUD / 工作台）另外查表补 —— 本类没有目录。
        /// 旧字段 squads / towers / buff / debuff 保留只读兜底，老数据不至于全空。
        /// </summary>
        private static void IntentAliases(
            Dictionary<string, string> ctx,
            IReadOnlyDictionary<string, object> row,
            IReadOnlyDictionary<string, IReadOnlyDictionary<string, object>> related)
        {
            var units = Arr(row, "spawn_units");
            var towers = Arr(row, "spawn_towers");
            var statuses = Arr(row, "apply_statuses");
            var squads = Arr(row, "squads");

            int firstCount = 0;
            int agentTotal = 0;
            string firstUnit = null;
            if (units != null && units.Count > 0)
            {
                var first = units[0] as IReadOnlyDictionary<string, object>;
                if (first != null)
                {
                    firstCount = (int)Math.Round(Num(first, "count", 0));
                    firstUnit = Str(first, "unit_id");
                }
                foreach (var u in units)
                {
                    var rowUnit = u as IReadOnlyDictionary<string, object>;
                    if (rowUnit != null) agentTotal += (int)Math.Round(Num(rowUnit, "count", 0));
                }
            }
            else if (squads != null && squads.Count > 0)
            {
                var first = squads[0] as IReadOnlyDictionary<string, object>;
                if (first != null)
                {
                    firstCount = (int)Math.Round(Num(first, "count", 0));
                    firstUnit = Str(first, "unit");
                }
                foreach (var s in squads)
                {
                    var sq = s as IReadOnlyDictionary<string, object>;
                    if (sq != null) agentTotal += (int)Math.Round(Num(sq, "count", 0));
                }
            }
            // BATON_12：黏液意图没有出兵载荷，{count} 读"塞进弃牌堆的张数"。
            if ((units == null || units.Count == 0) && (squads == null || squads.Count == 0))
            {
                var injects = Arr(row, "add_cards_to_discard");
                if (injects != null && injects.Count > 0)
                {
                    int total = 0;
                    foreach (var inj in injects)
                    {
                        var rowInj = inj as IReadOnlyDictionary<string, object>;
                        if (rowInj != null) total += (int)Math.Round(Num(rowInj, "count", 0));
                    }
                    firstCount = total;
                    agentTotal = total;
                }
            }
            ctx["count"] = firstCount.ToString(CultureInfo.InvariantCulture);
            ctx["n"] = agentTotal.ToString(CultureInfo.InvariantCulture);
            ctx["squad_total"] = agentTotal.ToString(CultureInfo.InvariantCulture);
            if (!string.IsNullOrEmpty(firstUnit))
            {
                ctx["squad_unit"] = firstUnit;
                ctx["unit_id"] = firstUnit;
            }

            int towerTotal = 0;
            if (towers != null)
            {
                foreach (var t in towers)
                {
                    var rowTower = t as IReadOnlyDictionary<string, object>;
                    if (rowTower != null) towerTotal += (int)Math.Round(Num(rowTower, "count", 0));
                }
            }
            if (towerTotal == 0 && NumText(row, "towers") != null)
                towerTotal = (int)Math.Round(Num(row, "towers", 0));
            ctx["tower_count"] = towerTotal.ToString(CultureInfo.InvariantCulture);
            ctx["towers"] = towerTotal.ToString(CultureInfo.InvariantCulture);

            int stacks = 0;
            if (statuses != null && statuses.Count > 0)
            {
                var first = statuses[0] as IReadOnlyDictionary<string, object>;
                if (first != null)
                {
                    stacks = (int)Math.Round(Num(first, "stacks", 1));
                    ctx["stacks"] = stacks.ToString(CultureInfo.InvariantCulture);
                    Put(ctx, "status_id", Str(first, "status_id"));
                }
                foreach (var s in statuses)
                {
                    var rowStatus = s as IReadOnlyDictionary<string, object>;
                    if (rowStatus == null) continue;
                    bool debuffSide = string.Equals(Str(rowStatus, "target"), "player_army", StringComparison.Ordinal);
                    string id = Str(rowStatus, "status_id");
                    if (debuffSide)
                    {
                        Put(ctx, "debuff_status", id);
                        Put(ctx, "debuff_stacks", NumText(rowStatus, "stacks"));
                    }
                    else
                    {
                        Put(ctx, "buff_status", id);
                        Put(ctx, "buff_stacks", NumText(rowStatus, "stacks"));
                    }
                }
            }
            else
            {
                var buff = Obj(row, "buff");
                if (buff != null)
                {
                    Put(ctx, "buff_status", Str(buff, "status"));
                    Put(ctx, "buff_stacks", NumText(buff, "stacks"));
                }
                var debuff = Obj(row, "debuff");
                if (debuff != null)
                {
                    Put(ctx, "debuff_status", Str(debuff, "status"));
                    Put(ctx, "debuff_stacks", NumText(debuff, "stacks"));
                }
            }

            // 六型由载荷推导（与 Model/Enemies/EnemyCatalog.ResolveType 同一口径），
            // 不再读 JSON 的 type —— 新数据根本没有这个字段。
            bool atk = (units != null && units.Count > 0) || (squads != null && squads.Count > 0);
            bool def = towers != null && towers.Count > 0;
            bool buf = false;
            bool deb = false;
            if (statuses != null)
            {
                foreach (var s in statuses)
                {
                    var rowStatus = s as IReadOnlyDictionary<string, object>;
                    if (rowStatus == null) continue;
                    if (string.Equals(Str(rowStatus, "target"), "player_army", StringComparison.Ordinal)) deb = true;
                    else buf = true;
                }
            }
            string type = atk && def ? "attack_defend"
                : atk && buf ? "attack_buff"
                : atk ? "attack"
                : def ? "defend"
                : buf ? "buff"
                : deb ? "debuff"
                : Str(row, "type");
            Put(ctx, "intent_type", type);
            Put(ctx, "type", type);

            string primary = null;
            if (firstCount > 0) primary = firstCount.ToString(CultureInfo.InvariantCulture);
            else if (towerTotal > 0) primary = towerTotal.ToString(CultureInfo.InvariantCulture);
            else if (ctx.ContainsKey("block")) primary = ctx["block"];
            else if (stacks > 0) primary = stacks.ToString(CultureInfo.InvariantCulture);
            else if (ctx.ContainsKey("buff_stacks")) primary = ctx["buff_stacks"];
            else if (ctx.ContainsKey("debuff_stacks")) primary = ctx["debuff_stacks"];
            ctx["intent_value"] = primary ?? "0";

            IReadOnlyDictionary<string, object> enemy;
            if (related != null && related.TryGetValue("enemy", out enemy) && enemy != null)
            {
                Put(ctx, "enemy.max_hp", NumText(enemy, "max_hp"));
                Put(ctx, "enemy.threat", NumText(enemy, "threat"));
                Put(ctx, "enemy.name", Str(enemy, "i18n_name"));
            }
        }

        // ===================================================================
        // 小工具
        // ===================================================================
        private static void Put(Dictionary<string, string> ctx, string key, string value)
        {
            if (value == null) return;
            ctx[key] = value;
        }

        private static bool BoolOf(IReadOnlyDictionary<string, object> row, string key)
        {
            object v;
            if (row == null || !row.TryGetValue(key, out v)) return false;
            if (v is bool b) return b;
            string s = v as string;
            return s != null && (s == "true" || s == "1");
        }

        private static string Str(IReadOnlyDictionary<string, object> row, string key)
        {
            object v;
            if (row == null || !row.TryGetValue(key, out v) || v == null) return null;
            var s = v as string;
            if (s != null) return s;
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        private static double Num(IReadOnlyDictionary<string, object> row, string key, double fallback)
        {
            object v;
            if (row == null || !row.TryGetValue(key, out v) || v == null) return fallback;
            return ToDouble(v, fallback);
        }

        private static double ToDouble(object v, double fallback = 0.0)
        {
            if (v is double d) return d;
            if (v is int i) return i;
            if (v is long l) return l;
            if (v is float f) return f;
            if (v is decimal m) return (double)m;
            if (v is bool b) return b ? 1.0 : 0.0;
            string s = v as string;
            double parsed;
            if (s != null && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) return parsed;
            return fallback;
        }

        /// <summary>数值字段 → 文案（整数不带小数点）；数组取第一项；不是数值则返回 null。</summary>
        private static string NumText(IReadOnlyDictionary<string, object> row, string key)
        {
            object v;
            if (row == null || !row.TryGetValue(key, out v) || v == null) return null;
            var list = v as IList<object>;
            if (list != null)
            {
                if (list.Count == 0) return null;
                return TextTemplateResolver.FormatNumber(ToDouble(list[0]));
            }
            if (v is string s)
            {
                double parsed;
                if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
                    return TextTemplateResolver.FormatNumber(parsed);
                return null;
            }
            if (v is bool) return null;
            return TextTemplateResolver.FormatNumber(ToDouble(v));
        }

        private static string ScalarText(object v)
        {
            if (v == null) return null;
            if (v is string s) return s;
            if (v is bool b) return b ? "true" : "false";
            if (v is double d) return TextTemplateResolver.FormatNumber(d);
            if (v is int || v is long || v is float || v is decimal) return TextTemplateResolver.FormatNumber(ToDouble(v));
            return null; // 数组/字典不进标量表，避免出现 "[...]" 这种鬼东西
        }

        private static IList<object> Arr(IReadOnlyDictionary<string, object> row, string key)
        {
            object v;
            if (row == null || !row.TryGetValue(key, out v)) return null;
            return v as IList<object>;
        }

        private static IReadOnlyDictionary<string, object> Obj(IReadOnlyDictionary<string, object> row, string key)
        {
            object v;
            if (row == null || !row.TryGetValue(key, out v)) return null;
            return v as IReadOnlyDictionary<string, object>;
        }

        private static readonly Dictionary<string, string> Labels = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // 通用
            { "id", "标识" }, { "name", "名称" }, { "name_key", "名字 key" },
            // 单位
            { "unit.hp", "血量" }, { "unit.atk", "攻击" }, { "unit.armor", "护甲" },
            { "unit.attack_cooldown", "攻击间隔" }, { "unit.attack_range", "射程（游戏数值）" },
            { "unit.name", "单位名" },
            { "hp", "血量" }, { "atk", "攻击" }, { "damage", "攻击" }, { "armor", "护甲" },
            { "attack_cooldown", "攻击间隔" }, { "attack_range", "射程（游戏数值）" },
            { "move_speed", "移速" }, { "pop_weight", "人口权重（1 星）" },
            { "pop_weight_1", "人口权重 1 星" }, { "pop_weight_2", "人口权重 2 星" }, { "pop_weight_3", "人口权重 3 星" },
            { "hit", "命中" }, { "dodge", "闪避" }, { "crit", "暴击" }, { "is_tower", "是否塔" },
            // 卡牌
            { "cost", "费用 CP" }, { "cost_cp", "费用 CP" }, { "spawn_count", "每格产出人数" },
            { "count", "每格产出人数" }, { "count2", "第二项产出人数" }, { "value2", "第二效果数值" },
            { "copies", "牌堆份数" }, { "units", "每格产出人数" },
            { "unit", "产出兵种名" }, { "unit_name", "产出兵种名" }, { "star", "星级" },
            { "card_type", "卡牌类型" }, { "lifecycle", "生命周期" },
            // 建筑
            { "tier", "层级" }, { "aura_value", "光环数值" }, { "effect_value", "效果数值" },
            { "units_add", "产兵加成" }, { "range_add", "射程加成" }, { "attack_add", "攻击加成" },
            { "armor_add", "护甲加成" }, { "tag", "标签" }, { "defense_count", "守备单位数" },
            // 敌人
            { "max_hp", "最大血量" }, { "threat", "威胁值" }, { "block_cap", "格挡上限" },
            { "start_block", "初始格挡" }, { "intent_count", "意图数" }, { "faction", "阵营" },
            // 意图
            { "intent_type", "意图类型" }, { "type", "意图类型" }, { "intent_value", "意图主数值" },
            { "n", "出兵总数" }, { "stacks", "状态层数" }, { "status_id", "状态 id" }, { "unit_id", "兵种 id" },
            { "tower_count", "立塔数" }, { "block", "格挡点数" }, { "weight", "抽中权重" },
            { "buff_status", "强化状态" }, { "buff_stacks", "强化层数" },
            { "debuff_status", "负面状态" }, { "debuff_stacks", "负面层数" },
            { "squad_total", "出兵总数" }, { "squad_unit", "出兵单位" },
            { "enemy.max_hp", "敌人最大血量" }, { "enemy.threat", "敌人威胁值" }, { "enemy.name", "敌人名" },
        };
    }
}
