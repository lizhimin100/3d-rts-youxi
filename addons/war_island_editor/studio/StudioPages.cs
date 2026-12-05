#if TOOLS
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using WarIsland.Model.Text;

namespace WarIsland.EditorStudio
{
    /// <summary>一名敌人（主从页的左列 + 右侧基础属性）。</summary>
    public sealed class EnemyEntry
    {
        public JNode Node;
        public string Id = "";
        public string NameKey = "";
        public string DescKey = "";
        public string Faction = "";
        public int MaxHp;
        /// <summary>该敌人**专属**的意图池（顺序 = JSON 里的顺序，可上移/下移）。</summary>
        public readonly List<IntentEntry> Intents = new List<IntentEntry>();
    }

    /// <summary>一条意图（主从页右下角的池子条目）。</summary>
    public sealed class IntentEntry
    {
        public JNode Node;
        public EnemyEntry Owner;
        public string Id = "";
        public string BubbleKey = "";
        public string ActionKey = "";
    }

    /// <summary>
    /// 一条"玩家会读到、因此必须有中文"的文案需求。
    /// 六大页签 + 敌人意图的文案闭环检查、光环页的行数据，都读这一张清单（唯一真源）。
    /// </summary>
    public sealed class TextNeed
    {
        /// <summary>unit / building / card / strategy / aura / status / keyword / enemy / intent。</summary>
        public string Group = "";
        public string EntityId = "";
        /// <summary>短文本 key（名字 / 气泡台词）；空 = 这一类不需要。</summary>
        public string NameKey = "";
        /// <summary>长文本 key（说明 / 悬停行动）。</summary>
        public string DescKey = "";
        /// <summary>附加 key（卡牌悬停）。</summary>
        public string TipKey = "";
        /// <summary>给制作人看的"用在哪"。</summary>
        public string Usage = "";
        /// <summary>归属页签 id。</summary>
        public string Page = "";
    }

    /// <summary>
    /// 六大页签的**表与行**（2026-12-05 BATON_6 分家）：卡牌 / 单位与防御塔 / 建筑 / 策略 / 光环与状态。
    /// 敌人与意图是主从页（<see cref="EnemyEntry"/>），界面文案是通用列表 —— 两种都不是表格，不在这里建表。
    ///
    /// 纪律：本文件只做"数据 ⇄ 表格行"的映射与字段级写入；
    /// 界面（长什么样）一律在 StudioNumericView / StudioEnemyView / StudioTextView 里。
    /// </summary>
    public sealed partial class StudioModel
    {
        /// <summary>五张可编辑的表格页（顺序 = 页签顺序的前五位）。</summary>
        public static readonly string[] SheetPageIds = { "cards", "units", "buildings", "strategies", "auras" };

        /// <summary>六个数据/文案页 + 一个"其余界面文案"页（页签顺序的唯一真源）。</summary>
        public static readonly string[][] Pages =
        {
            new[] { "cards", "卡牌" },
            new[] { "units", "单位与防御塔" },
            new[] { "buildings", "建筑" },
            new[] { "strategies", "策略" },
            new[] { "enemies", "敌人与意图" },
            new[] { "auras", "光环与状态" },
            new[] { "general", "界面文案" },
        };

        /// <summary>敌人主从页的数据（每次 LoadAll 重建）。</summary>
        public readonly List<EnemyEntry> EnemyEntries = new List<EnemyEntry>();

        // ===================================================================
        // 列工厂
        // ===================================================================
        /// <summary>文案列：key 由行决定（aura 这种"一个 id 两套 key"的行必须有自定义 key）。</summary>
        private TableColumn TextCol(string id, string label, float width, Func<SheetRow, string> key, bool multiline,
            string hint)
        {
            return new TableColumn
            {
                Id = id,
                Label = label,
                Hint = hint,
                Type = CellType.Text,
                Width = width,
                Multiline = multiline,
                WriteDoc = "csv",
                TextKey = key,
                Read = r => EntityText(key(r)),
                Write = (r, text) => WriteEntityText(key(r), text),
            };
        }

        /// <summary>只读中文列（数值集合拼成一句话给制作人看）。</summary>
        private static TableColumn InfoCol(string id, string label, float width, Func<SheetRow, string> read, string hint = "")
        {
            return new TableColumn
            {
                Id = id,
                Label = label,
                Hint = hint,
                Type = CellType.Readonly,
                Width = width,
                Read = read,
                Write = (r, text) => "只读列不可编辑",
            };
        }

        // ===================================================================
        // ① 卡牌
        // ===================================================================
        private Sheet BuildCards()
        {
            var sheet = new Sheet
            {
                Id = "cards",
                Title = "卡牌",
                Subtitle = "卡名 / 类型 / 指挥点 / 每格产出 / 牌库份数 / 卡面正文 / 悬停提示",
                Source = "planning.json › cards　+　ui.csv › card.*",
                DocId = "planning",
            };
            sheet.Columns.Add(ReadonlyCol("id", "标识", 148f, r => r.Id));
            sheet.Columns.Add(TextCol("name", "卡名", 132f, r => "card." + r.Id, false,
                "写 ui.csv 的 card.<id>；玩家看到的卡牌标题就是它"));
            sheet.Columns.Add(EnumCol("card_type", "类型", 96f,
                () => new List<string>(CardTypes),
                r => Str(r.Node, "card_type"),
                (r, v) => WriteEnum(r.Node, "card_type", v, CardTypes),
                StudioZh.CardTypeOf));
            sheet.Columns.Add(IntCol("cost", "指挥点费用", 96f, 0, CpCap,
                r => Num(r.Node, "cost_cp"),
                (r, v) => WriteNum(r.Node, "cost_cp", v)));
            sheet.Columns.Add(new TableColumn
            {
                Id = "spawn",
                Label = "每格产出",
                Hint = "每打出一张产几人 / 几座塔（读 spawn_entries 第一项）；建造卡与通用卡没有这个字段",
                Type = CellType.Integer,
                Min = 0,
                Width = 96f,
                Read = r => SpawnCountText(r.Node),
                Write = (r, v) => WriteSpawnCount(r.Node, v),
            });
            sheet.Columns.Add(IntCol("count", "牌库份数", 92f, 0, double.MaxValue,
                r => Num(r.Node, "count"),
                (r, v) => WriteNum(r.Node, "count", v)));
            sheet.Columns.Add(EnumCol("lifecycle", "生命周期", 150f,
                () => new List<string> { "normal", "exhaust", "power" },
                r => Str(r.Node, "lifecycle"),
                (r, v) => WriteEnum(r.Node, "lifecycle", v, new[] { "normal", "exhaust", "power" }),
                StudioZh.LifecycleOf));
            sheet.Columns.Add(TextCol("desc", "卡面正文", 260f, r => "card." + r.Id + ".desc", true,
                "卡面下半段正文（多行）；可写 {units} / {towers} / {cost} 等变量"));
            sheet.Columns.Add(TextCol("tip", "悬停提示", 260f, r => "card." + r.Id + ".tip", true,
                "鼠标悬停卡牌时的补充说明；可写 {units_add} / {hp} 等变量"));

            JNode cards = ArrayOf(Planning, "cards");
            if (cards != null)
            {
                for (int i = 0; i < cards.Items.Count; i++)
                {
                    JNode node = cards.Items[i];
                    if (node == null || !node.IsObject) continue;
                    string id = Str(node, "id");
                    if (id.Length == 0) id = "card_" + i;
                    sheet.Rows.Add(new SheetRow
                    {
                        Node = node,
                        Owner = node,
                        Index = i,
                        Id = id,
                        RefName = EntityText("card." + id),
                        Tag = StudioZh.CardTypeOf(Str(node, "card_type")),
                    });
                }
            }
            return sheet;
        }

        // ===================================================================
        // ② 单位与防御塔
        // ===================================================================
        private Sheet BuildUnits()
        {
            var sheet = new Sheet
            {
                Id = "units",
                Title = "单位与防御塔",
                Subtitle = "血量 / 攻击 / 护甲（自动同步三档星级）/ 射程 / 移速 / 攻速 / 人口权重 / 站位 / 占地 / 情报卡说明",
                Source = "units.json › units　+　ui.csv › unit.*",
                DocId = "units",
            };
            sheet.Columns.Add(ReadonlyCol("id", "标识", 160f, r => r.Id));
            sheet.Columns.Add(TextCol("name", "中文名", 116f, r => "unit." + r.Id, false,
                "写 ui.csv 的 unit.<id>；技能栏 / 情报卡 / 气泡里的兵种名都用它"));
            sheet.Columns.Add(UnitStatCol("hp", "血量", 72f, 1, r => "hp"));
            sheet.Columns.Add(UnitStatCol("atk", "攻击", 72f, 0, r => "attack_damage"));
            sheet.Columns.Add(UnitStatCol("armor", "护甲", 72f, 0, r => "armor"));
            sheet.Columns.Add(FloatCol("range", "射程", 82f, 0, double.MaxValue,
                r => Num(r.Node, "attack_range"),
                (r, v) => WriteNum(r.Node, "attack_range", v)));
            sheet.Columns.Add(FloatCol("speed", "移速", 78f, 0, double.MaxValue,
                r => Num(r.Node, "move_speed"),
                (r, v) => WriteNum(r.Node, "move_speed", v)));
            sheet.Columns.Add(FloatCol("interval", "攻击间隔", 88f, 0.05, double.MaxValue,
                r => Num(r.Node, "attack_cooldown"),
                (r, v) => WriteNum(r.Node, "attack_cooldown", v)));
            sheet.Columns.Add(new TableColumn
            {
                Id = "pop",
                Label = "人口权重",
                Hint = "三个星级各占多少权重，斜杠分隔：1/2/4（防御塔全 0）",
                Type = CellType.NumArray,
                Min = 0,
                Width = 96f,
                Read = r => NumArrayText(r.Node, "pop_weight"),
                Write = (r, text) => WriteNumArray(r.Node, "pop_weight", text, 3),
            });
            sheet.Columns.Add(EnumCol("tier", "站位层级", 100f,
                () => new List<string>(FormationTiers),
                r => Str(r.Node, "formation_tier"),
                (r, v) => WriteEnum(r.Node, "formation_tier", v, FormationTiers),
                StudioZh.FormationTierOf));
            sheet.Columns.Add(new TableColumn
            {
                Id = "tower",
                Label = "是防御塔",
                Hint = "勾上 = 塔：自动同步 静止 / 移速 0 / 人口权重全 0",
                Type = CellType.Bool,
                Width = 84f,
                Read = r => (BoolOf(r.Node, "is_tower") || BoolOf(r.Node, "static")) ? "1" : "0",
                Write = (r, text) => WriteTower(r.Node, text == "1"),
            });
            sheet.Columns.Add(new TableColumn
            {
                Id = "footprint",
                Label = "占地半径",
                Hint = "游戏数值（42 = 0.63 米）：防御塔的近战停火线按它外扩，塔与塔的间距也按它留缝",
                Type = CellType.Float,
                Min = 0,
                Max = 200,
                Width = 92f,
                Read = r => Num(r.Node, "footprint_radius"),
                Write = (r, v) => WriteNum(r.Node, "footprint_radius", v),
            });
            sheet.Columns.Add(TextCol("desc", "迷你情报卡说明", 300f, r => "unit." + r.Id + ".desc", true,
                "选中单位时情报卡里的详细说明；可写 {hp} / {atk} / {armor} / {attack_range} 等变量"));

            JNode units = ArrayOf(Units, "units");
            if (units != null)
            {
                for (int i = 0; i < units.Items.Count; i++)
                {
                    JNode node = units.Items[i];
                    if (node == null || !node.IsObject) continue;
                    string id = Str(node, "id");
                    if (id.Length == 0) id = "unit_" + i;
                    bool tower = BoolOf(node, "is_tower") || BoolOf(node, "static");
                    sheet.Rows.Add(new SheetRow
                    {
                        Node = node,
                        Owner = node,
                        Index = i,
                        Id = id,
                        RefName = EntityText("unit." + id),
                        Tag = tower ? "防御塔" : StudioZh.FactionOf(Str(node, "faction")),
                    });
                }
            }
            return sheet;
        }

        // ===================================================================
        // ③ 建筑（严守无血量）
        // ===================================================================
        private Sheet BuildBuildings()
        {
            var sheet = new Sheet
            {
                Id = "buildings",
                Title = "建筑",
                Subtitle = "建筑名 / 归属策略 / 光环数值 / 建筑介绍（棋盘建筑没有血量，本页也绝不出现血量）",
                Source = "planning.json › buildings　+　ui.csv › building.*",
                DocId = "planning",
            };
            sheet.Columns.Add(ReadonlyCol("id", "标识", 150f, r => r.Id));
            sheet.Columns.Add(TextCol("name", "建筑名", 116f, r => "building." + r.Id, false,
                "写 ui.csv 的 building.<id>；格子悬停标题与建筑面板都用它"));
            sheet.Columns.Add(EnumCol("strategy", "归属策略", 156f,
                TileStrategyOptions,
                r => Str(r.Node, "tile_strategy").Length > 0 ? Str(r.Node, "tile_strategy") : TileStrategyNone,
                (r, v) => WriteTileStrategy(r.Node, v),
                StrategyDisplay));
            sheet.Columns.Add(AuraCol2("units_add", "光环：产兵 +", 108f, "units_add"));
            sheet.Columns.Add(AuraCol2("range_add", "光环：射程 +", 108f, "range_add"));
            sheet.Columns.Add(TextCol("desc", "建筑介绍", 320f, r => "building." + r.Id + ".tip", true,
                "格子悬停时的一句话介绍：世界观风味 + 它提供哪条策略 / 哪层光环；可写 {units_add} / {range_add}"));
            sheet.Columns.Add(InfoCol("trains", "可训练单位", 180f, r => TrainsText(r.Node),
                "只读：来自建筑自己的 trains 列表（改它在 JSON）"));
            sheet.Columns.Add(InfoCol("kind", "建筑类型", 92f, r => StudioZh.BuildingKindOf(Str(r.Node, "kind"))));

            JNode list = ArrayOf(Planning, "buildings");
            if (list != null)
            {
                for (int i = 0; i < list.Items.Count; i++)
                {
                    JNode node = list.Items[i];
                    if (node == null || !node.IsObject) continue;
                    string id = Str(node, "id");
                    if (id.Length == 0) id = "building_" + i;
                    sheet.Rows.Add(new SheetRow
                    {
                        Node = node,
                        Owner = node,
                        Index = i,
                        Id = id,
                        RefName = EntityText("building." + id),
                        Tag = StudioZh.BuildingKindOf(Str(node, "kind")),
                    });
                }
            }
            return sheet;
        }

        /// <summary>建筑的效果数值列（建筑没有 effects 时显示 — 且拒绝写入）。</summary>
        private TableColumn AuraCol2(string id, string label, float width, string field)
        {
            return new TableColumn
            {
                Id = id,
                Label = label,
                Hint = "改的是「本建筑产生的光环效果」的 " + field + "；没有 effects 的建筑为空",
                Type = CellType.Integer,
                Min = 0,
                Width = width,
                Read = r =>
                {
                    JNode eff = FirstEffect(r.Node);
                    return eff == null || eff.Get(field) == null ? "—" : Num(eff, field);
                },
                Write = (r, v) =>
                {
                    JNode eff = FirstEffect(r.Node);
                    if (eff == null) return "这座建筑没有光环效果（effects 为空），请在 JSON 里建模";
                    if (eff.Get(field) == null) return "这座建筑的光环里没有 " + field;
                    return WriteNum(eff, field, v, true);
                },
            };
        }

        /// <summary>建筑 trains → "步兵 / 枪兵 / 骑兵"（只读）。</summary>
        private string TrainsText(JNode building)
        {
            JNode trains = building == null ? null : building.Get("trains");
            if (trains == null || !trains.IsArray || trains.Items.Count == 0) return "—";
            var names = new List<string>();
            foreach (JNode t in trains.Items)
            {
                string uid = t == null ? "" : t.AsString();
                if (uid.Length == 0) continue;
                names.Add(UnitName(uid));
            }
            return names.Count == 0 ? "—" : string.Join(" / ", names);
        }

        // ===================================================================
        // ④ 策略（格子策略：纯机制，与建筑介绍彻底解耦）
        // ===================================================================
        private Sheet BuildStrategies()
        {
            var sheet = new Sheet
            {
                Id = "strategies",
                Title = "策略",
                Subtitle = "格子策略清单：中文名 / 纯机制说明 / 接受哪种卡 / 允许产出的兵种 / 挂在哪座建筑上",
                Source = "planning.json › tile_strategies.entries　+　ui.csv › strategy.*",
                DocId = "planning",
            };
            sheet.Columns.Add(ReadonlyCol("id", "标识", 160f, r => r.Id));
            sheet.Columns.Add(new TableColumn
            {
                Id = "name",
                Label = "策略名",
                Hint = "写 ui.csv 的 strategy.<id>，同时同步 JSON 的 label（两处永远一致）",
                Type = CellType.Text,
                Width = 132f,
                WriteDoc = "csv",
                TextKey = r => "strategy." + r.Id,
                Read = r => StrategyName(r.Id),
                Write = (r, text) => WriteStrategyName(r, text),
            });
            sheet.Columns.Add(TextCol("desc", "纯机制说明", 360f, r => "strategy." + r.Id + ".desc", true,
                "只讲机制（能收哪类卡、产出什么），不写世界观风味；风味属于「建筑介绍」"));
            sheet.Columns.Add(InfoCol("cards", "接受的卡类型", 130f, r => StudioZh.JoinOf(StrList(r.Node, "card_types"), StudioZh.CardTypeOf)));
            sheet.Columns.Add(InfoCol("units", "允许产出的兵种", 220f, r => UnitsOfList(r.Node)));
            sheet.Columns.Add(InfoCol("buildings", "挂载建筑", 150f, r => BuildingsOfStrategy(r.Id)));

            JNode entries = StrategyEntries();
            if (entries != null)
            {
                for (int i = 0; i < entries.Items.Count; i++)
                {
                    JNode node = entries.Items[i];
                    if (node == null || !node.IsObject) continue;
                    string id = Str(node, "id");
                    if (id.Length == 0) id = "strategy_" + i;
                    sheet.Rows.Add(new SheetRow
                    {
                        Node = node,
                        Owner = node,
                        Index = i,
                        Id = id,
                        RefName = StrategyName(id),
                        Tag = StudioZh.JoinOf(StrList(node, "card_types"), StudioZh.CardTypeOf),
                    });
                }
            }
            return sheet;
        }

        private JNode StrategyEntries()
        {
            JNode table = Planning == null ? null : Planning.Get("tile_strategies");
            JNode entries = table == null ? null : table.Get("entries");
            return entries != null && entries.IsArray ? entries : null;
        }

        /// <summary>策略的中文名：优先 ui.csv，没有才用 JSON 的 label。</summary>
        public string StrategyName(string id)
        {
            if (string.IsNullOrEmpty(id)) return "";
            string zh = EntityText("strategy." + id);
            if (zh.Length > 0) return zh;
            JNode entry = StrategyEntry(id);
            JNode label = entry == null ? null : entry.Get("label");
            return label == null ? id : label.AsString();
        }

        private JNode StrategyEntry(string id)
        {
            JNode entries = StrategyEntries();
            if (entries == null) return null;
            foreach (JNode e in entries.Items)
            {
                if (e != null && e.IsObject && Str(e, "id") == id) return e;
            }
            return null;
        }

        /// <summary>策略名的写入：ui.csv 与 JSON 的 label 一起改，杜绝"界面显示 A、JSON 里是 B"。</summary>
        private string WriteStrategyName(SheetRow row, string text)
        {
            string id = row == null ? "" : row.Id;
            string val = (text ?? "").Trim();
            if (val.Length == 0) return "策略名不能为空";
            string err = WriteEntityText("strategy." + id, val);
            if (err != null) return err;
            JNode entry = row == null ? null : row.Node;
            if (entry == null) return "内部错误：没有策略节点";
            entry.Set("label", JNode.NewString(val));
            _dirty.Add("planning");
            return null;
        }

        private string BuildingsOfStrategy(string strategyId)
        {
            JNode list = ArrayOf(Planning, "buildings");
            if (list == null) return "—";
            var names = new List<string>();
            foreach (JNode b in list.Items)
            {
                if (b == null || !b.IsObject) continue;
                if (Str(b, "tile_strategy") != strategyId) continue;
                names.Add(EntityText("building." + Str(b, "id")));
            }
            return names.Count == 0 ? "—" : string.Join(" / ", names);
        }

        private string UnitsOfList(JNode node)
        {
            List<string> ids = StrList(node, "unit_ids");
            if (ids.Count == 0) return "—";
            var names = new List<string>();
            foreach (string uid in ids) names.Add(UnitName(uid));
            return string.Join(" / ", names);
        }

        private static List<string> StrList(JNode node, string field)
        {
            var list = new List<string>();
            JNode arr = node == null ? null : node.Get(field);
            if (arr == null || !arr.IsArray) return list;
            foreach (JNode v in arr.Items)
            {
                if (v != null && v.Kind == JKind.String && v.AsString().Length > 0) list.Add(v.AsString());
            }
            return list;
        }

        /// <summary>兵种 / 塔的中文名（ui.csv 优先，回退 display_name，再回退 id）。</summary>
        public string UnitName(string id)
        {
            if (string.IsNullOrEmpty(id)) return "";
            string zh = EntityText("unit." + id);
            if (zh.Length > 0) return zh;
            JNode node = FindById(ArrayOf(Units, "units"), id);
            JNode dn = node == null ? null : node.Get("display_name");
            return dn == null ? id : dn.AsString();
        }

        /// <summary>状态下拉 / 名称用的中文名。</summary>
        public string StatusName(string id)
        {
            if (string.IsNullOrEmpty(id)) return "";
            string zh = EntityText("status." + id + ".name");
            return zh.Length > 0 ? zh : id;
        }

        /// <summary>下拉显示：none →（不提供策略）；策略 id → 中文策略名。</summary>
        private string StrategyDisplay(string value)
        {
            if (string.IsNullOrEmpty(value) || value == TileStrategyNone) return "（不提供策略）";
            return StrategyName(value);
        }

        // ===================================================================
        // ⑤ 光环与状态词条
        // ===================================================================
        private Sheet BuildAuras()
        {
            var sheet = new Sheet
            {
                Id = "auras",
                Title = "光环与状态",
                Subtitle = "格子光环 / 单位状态 / 卡牌词条：中文名 + 详细说明（这里是它们唯一的编辑入口）",
                Source = "status_effects.json › statuses　+　planning.json › buildings.effects　+　ui.csv",
                DocId = "csv",
            };
            sheet.Columns.Add(InfoCol("cat", "分类", 96f, r => r.Tag));
            sheet.Columns.Add(TextCol("name", "中文名", 150f, r => r.NameKey, false,
                "玩家在状态徽章 / 格子详情里看到的那几个字"));
            sheet.Columns.Add(TextCol("desc", "详细说明", 520f, r => r.DescKey, true,
                "补全「它到底做什么、数值怎么来」；可写 {n} / {units_add} 等变量"));
            sheet.Columns.Add(InfoCol("usage", "用在哪", 260f, r => r.RefName));
            sheet.Columns.Add(ReadonlyCol("id", "标识", 130f, r => r.Id));

            foreach (TextNeed need in TextNeeds())
            {
                if (need.Group != "aura" && need.Group != "status" && need.Group != "keyword") continue;
                sheet.Rows.Add(new SheetRow
                {
                    Node = null,
                    Index = sheet.Rows.Count,
                    Id = need.EntityId,
                    NameKey = need.NameKey,
                    DescKey = need.DescKey,
                    RefName = need.Usage,
                    Tag = need.Group == "aura" ? "格子光环" : need.Group == "status" ? "单位状态" : "卡牌词条",
                });
            }
            return sheet;
        }

        // ===================================================================
        // 敌人民（主从页）
        // ===================================================================
        /// <summary>重建敌人主从数据；顺带把 id / key 缓存到强类型对象上（界面不碰 JSON 细节）。</summary>
        private void RebuildEnemies()
        {
            EnemyEntries.Clear();
            JNode enemies = ArrayOf(Enemies, "enemies");
            if (enemies == null) return;
            foreach (JNode body in enemies.Items)
            {
                if (body == null || !body.IsObject) continue;
                var entry = new EnemyEntry
                {
                    Node = body,
                    Id = Str(body, "id"),
                    NameKey = Str(body, "name_key"),
                    DescKey = Str(body, "desc_key"),
                    Faction = Str(body, "faction"),
                    MaxHp = NodeInt(body, "max_hp", 1),
                };
                if (entry.NameKey.Length == 0) entry.NameKey = "enemy." + entry.Id + ".name";
                JNode pool = body.Get("intent_pool");
                if (pool == null || !pool.IsArray) pool = body.Get("intents");   // 旧键只读兼容
                if (pool != null && pool.IsArray)
                {
                    foreach (JNode it in pool.Items)
                    {
                        if (it == null || !it.IsObject) continue;
                        entry.Intents.Add(new IntentEntry
                        {
                            Node = it,
                            Owner = entry,
                            Id = Str(it, "intent_id").Length > 0 ? Str(it, "intent_id") : Str(it, "id"),
                            BubbleKey = Str(it, "bubble_text_key"),
                            ActionKey = Str(it, "action_desc_key"),
                        });
                    }
                }
                EnemyEntries.Add(entry);
            }
        }

        public EnemyEntry EnemyAt(int index)
        {
            return index >= 0 && index < EnemyEntries.Count ? EnemyEntries[index] : null;
        }

        public EnemyEntry EnemyById(string id)
        {
            foreach (EnemyEntry e in EnemyEntries)
                if (e.Id == id) return e;
            return null;
        }

        public IntentEntry IntentAt(EnemyEntry enemy, int index)
        {
            return enemy != null && index >= 0 && index < enemy.Intents.Count ? enemy.Intents[index] : null;
        }

        /// <summary>改敌人的中文名 / 悬停说明（写 ui.csv 的 name_key / desc_key）。</summary>
        public string SetEnemyText(string enemyId, string field, string text)
        {
            EnemyEntry enemy = EnemyById(enemyId);
            if (enemy == null) return "找不到敌人：" + enemyId;
            string key = StrEqual(field, "desc") ? enemy.DescKey : enemy.NameKey;
            if (string.IsNullOrEmpty(key)) return "这名敌人没有配 " + field + " 的文案 key";
            if (StrEqual(field, "name") && (text ?? "").Trim().Length == 0) return "中文名不能为空";
            return WriteEntityText(key, text);
        }

        /// <summary>改敌人本体血量（max_hp，整数 ≥ 1）。</summary>
        public string SetEnemyHp(string enemyId, string text)
        {
            EnemyEntry enemy = EnemyById(enemyId);
            if (enemy == null) return "找不到敌人：" + enemyId;
            string raw = (text ?? "").Trim();
            double v;
            if (!TryParseNumber(raw, out v)) return "不是合法数字：" + raw;
            if (v < 1) return "本体血量必须 ≥ 1（当前 " + raw + "）";
            if (Math.Abs(v - Math.Round(v)) > 1e-9) return "本体血量必须是整数（当前 " + raw + "）";
            string err = WriteNum(enemy.Node, "max_hp", raw);
            if (err != null) return err;
            enemy.MaxHp = (int)Math.Round(v);
            MarkEnemiesDirty();
            return null;
        }

        /// <summary>改意图的轮换数值：weight / cooldown_rounds / count_bonus_per_round / min_round。</summary>
        public string SetIntentNumber(string enemyId, int index, string field, string text)
        {
            IntentEntry intent = IntentAt(EnemyById(enemyId), index);
            if (intent == null) return "找不到这条意图";
            string raw = (text ?? "").Trim();
            double v;
            if (!TryParseNumber(raw, out v)) return "不是合法数字：" + raw;
            if (v < 0) return "不能为负（当前 " + raw + "）";
            if (field == "cooldown_rounds" || field == "min_round")
            {
                if (Math.Abs(v - Math.Round(v)) > 1e-9) return "必须是整数（当前 " + raw + "）";
            }
            string err = WriteNum(intent.Node, field, raw, true);
            if (err != null) return err;
            MarkEnemiesDirty();
            return null;
        }

        /// <summary>改意图的气泡台词 / 悬停行动文案（写 ui.csv）。</summary>
        public string SetIntentText(string enemyId, int index, string which, string text)
        {
            IntentEntry intent = IntentAt(EnemyById(enemyId), index);
            if (intent == null) return "找不到这条意图";
            string key = StrEqual(which, "action") ? intent.ActionKey : intent.BubbleKey;
            if (string.IsNullOrEmpty(key)) return "这条意图没有配 " + which + " 的文案 key";
            return WriteEntityText(key, text);
        }

        /// <summary>勾选 / 取消一个定性图标（attack / defense / buff / debuff）。</summary>
        public string SetIntentCategory(string enemyId, int index, string category, bool on)
        {
            IntentEntry intent = IntentAt(EnemyById(enemyId), index);
            if (intent == null) return "找不到这条意图";
            if (!StrEqual(category, "attack") && !StrEqual(category, "defense")
                && !StrEqual(category, "buff") && !StrEqual(category, "debuff"))
                return "未知的定性枚举：" + category;
            JNode arr = intent.Node.Get("categories");
            if (arr == null || !arr.IsArray)
            {
                if (!on) return null;
                arr = JNode.NewArray();
                intent.Node.Set("categories", arr);
            }
            int at = -1;
            for (int i = 0; i < arr.Items.Count; i++)
            {
                if (arr.Items[i] != null && arr.Items[i].AsString() == category) { at = i; break; }
            }
            if (on && at < 0) arr.Items.Add(JNode.NewString(category));
            else if (!on && at >= 0) arr.Items.RemoveAt(at);
            else return null;
            MarkEnemiesDirty();
            return null;
        }

        /// <summary>改一条出兵 / 立塔载荷：field = unit（兵种 id）/ count / star。</summary>
        public string SetIntentSpawn(string enemyId, int index, string kind, int row, string field, string text)
        {
            IntentEntry intent = IntentAt(EnemyById(enemyId), index);
            if (intent == null) return "找不到这条意图";
            string arrayKey = StrEqual(kind, "towers") ? "spawn_towers" : "spawn_units";
            JNode arr = intent.Node.Get(arrayKey);
            if (arr == null || !arr.IsArray || row < 0 || row >= arr.Items.Count) return "找不到第 " + (row + 1) + " 条载荷";
            JNode item = arr.Items[row];
            if (item == null || !item.IsObject) return "载荷条目不是对象";
            if (StrEqual(field, "unit"))
            {
                string uid = (text ?? "").Trim();
                if (uid.Length == 0) return "兵种不能为空";
                List<string> allowed = StrEqual(kind, "towers") ? TowerUnitIds() : SoldierUnitIds();
                if (!allowed.Contains(uid)) return "不是可用的" + (StrEqual(kind, "towers") ? "防御塔" : "兵种") + "：" + uid;
                item.Set("unit_id", JNode.NewString(uid));
            }
            else if (StrEqual(field, "count"))
            {
                string raw = (text ?? "").Trim();
                double v;
                if (!TryParseNumber(raw, out v)) return "不是合法数字：" + raw;
                if (v < 1) return "数量必须 ≥ 1（当前 " + raw + "）";
                if (Math.Abs(v - Math.Round(v)) > 1e-9) return "数量必须是整数（当前 " + raw + "）";
                item.Set("count", JNode.NewNumber(raw));
            }
            else if (StrEqual(field, "star"))
            {
                string raw = (text ?? "").Trim();
                double v;
                if (!TryParseNumber(raw, out v)) return "不是合法数字：" + raw;
                if (v < 1 || v > 3) return "星级只能是 1 / 2 / 3（当前 " + raw + "）";
                item.Set("star", JNode.NewNumber(raw));
            }
            else return "未知的载荷字段：" + field;
            MarkEnemiesDirty();
            return null;
        }

        /// <summary>给意图加一条出兵 / 立塔载荷（默认第一个可用兵种 / 塔，数量 1，1 星）。</summary>
        public string AddIntentSpawn(string enemyId, int index, string kind)
        {
            IntentEntry intent = IntentAt(EnemyById(enemyId), index);
            if (intent == null) return "找不到这条意图";
            string arrayKey = StrEqual(kind, "towers") ? "spawn_towers" : "spawn_units";
            List<string> allowed = StrEqual(kind, "towers") ? TowerUnitIds() : SoldierUnitIds();
            if (allowed.Count == 0) return (StrEqual(kind, "towers") ? "units.json 里没有塔" : "units.json 里没有兵");
            JNode arr = intent.Node.EnsureArray(arrayKey);
            var obj = JNode.NewObject();
            obj.Set("unit_id", JNode.NewString(allowed[0]));
            obj.Set("count", JNode.NewNumber("1"));
            obj.Set("star", JNode.NewNumber("1"));
            arr.Items.Add(obj);
            MarkEnemiesDirty();
            return null;
        }

        /// <summary>删掉一条出兵 / 立塔载荷（最后一条也允许删 —— 纯氛围意图就是空载荷）。</summary>
        public string RemoveIntentSpawn(string enemyId, int index, string kind, int row)
        {
            IntentEntry intent = IntentAt(EnemyById(enemyId), index);
            if (intent == null) return "找不到这条意图";
            string arrayKey = StrEqual(kind, "towers") ? "spawn_towers" : "spawn_units";
            JNode arr = intent.Node.Get(arrayKey);
            if (arr == null || !arr.IsArray || row < 0 || row >= arr.Items.Count) return "找不到第 " + (row + 1) + " 条载荷";
            arr.Items.RemoveAt(row);
            MarkEnemiesDirty();
            return null;
        }

        /// <summary>改一条状态附加：field = status / stacks / target / scope。</summary>
        public string SetIntentStatus(string enemyId, int index, int row, string field, string text)
        {
            IntentEntry intent = IntentAt(EnemyById(enemyId), index);
            if (intent == null) return "找不到这条意图";
            JNode arr = intent.Node.Get("apply_statuses");
            if (arr == null || !arr.IsArray || row < 0 || row >= arr.Items.Count) return "找不到第 " + (row + 1) + " 条状态";
            JNode item = arr.Items[row];
            if (item == null || !item.IsObject) return "状态条目不是对象";
            string val = (text ?? "").Trim();
            if (StrEqual(field, "status"))
            {
                if (!StatusIds().Contains(val)) return "没注册过的状态：" + val;
                item.Set("status_id", JNode.NewString(val));
            }
            else if (StrEqual(field, "target"))
            {
                if (!StrEqual(val, "enemy_army") && !StrEqual(val, "player_army")) return "目标只允许敌方军队 / 玩家军队";
                item.Set("target", JNode.NewString(val));
            }
            else if (StrEqual(field, "scope"))
            {
                if (!StrEqual(val, "this_round") && !StrEqual(val, "next_round")) return "持续只允许本轮 / 下一轮";
                item.Set("scope", JNode.NewString(val));
            }
            else if (StrEqual(field, "stacks"))
            {
                double v;
                if (!TryParseNumber(val, out v)) return "不是合法数字：" + val;
                if (v < 1) return "层数必须 ≥ 1（当前 " + val + "）";
                if (Math.Abs(v - Math.Round(v)) > 1e-9) return "层数必须是整数（当前 " + val + "）";
                item.Set("stacks", JNode.NewNumber(val));
            }
            else return "未知的状态字段：" + field;
            MarkEnemiesDirty();
            return null;
        }

        public string AddIntentStatus(string enemyId, int index)
        {
            IntentEntry intent = IntentAt(EnemyById(enemyId), index);
            if (intent == null) return "找不到这条意图";
            List<string> ids = StatusIds();
            if (ids.Count == 0) return "status_effects.json 里没有状态";
            JNode arr = intent.Node.EnsureArray("apply_statuses");
            var obj = JNode.NewObject();
            obj.Set("status_id", JNode.NewString(ids[0]));
            obj.Set("stacks", JNode.NewNumber("1"));
            obj.Set("target", JNode.NewString("enemy_army"));
            obj.Set("scope", JNode.NewString("this_round"));
            arr.Items.Add(obj);
            MarkEnemiesDirty();
            return null;
        }

        public string RemoveIntentStatus(string enemyId, int index, int row)
        {
            IntentEntry intent = IntentAt(EnemyById(enemyId), index);
            if (intent == null) return "找不到这条意图";
            JNode arr = intent.Node.Get("apply_statuses");
            if (arr == null || !arr.IsArray || row < 0 || row >= arr.Items.Count) return "找不到第 " + (row + 1) + " 条状态";
            arr.Items.RemoveAt(row);
            MarkEnemiesDirty();
            return null;
        }

        /// <summary>新建一条意图（默认攻击载荷 + 自动生成两套文案 key 与默认中文）。返回新意图下标。</summary>
        public string AddIntent(string enemyId, out int newIndex)
        {
            newIndex = -1;
            EnemyEntry enemy = EnemyById(enemyId);
            if (enemy == null) return "找不到敌人：" + enemyId;
            JNode pool = enemy.Node.Get("intent_pool");
            if (pool == null || !pool.IsArray)
            {
                pool = JNode.NewArray();
                enemy.Node.Set("intent_pool", pool);
            }
            // 1) 生成一个不重名的 id
            int n = enemy.Intents.Count + 1;
            string id = enemyId + "_intent" + n.ToString(CultureInfo.InvariantCulture);
            while (HasIntentId(enemy, id))
            {
                n++;
                id = enemyId + "_intent" + n.ToString(CultureInfo.InvariantCulture);
            }
            // 2) 默认载荷：第一个可用兵种 ×4
            List<string> soldiers = SoldierUnitIds();
            var obj = JNode.NewObject();
            obj.Set("intent_id", JNode.NewString(id));
            var cats = JNode.NewArray();
            cats.Items.Add(JNode.NewString("attack"));
            obj.Set("categories", cats);
            obj.Set("weight", JNode.NewNumber("1.0"));
            var units = JNode.NewArray();
            if (soldiers.Count > 0)
            {
                var u = JNode.NewObject();
                u.Set("unit_id", JNode.NewString(soldiers[0]));
                u.Set("count", JNode.NewNumber("4"));
                u.Set("star", JNode.NewNumber("1"));
                units.Items.Add(u);
            }
            obj.Set("spawn_units", units);
            obj.Set("spawn_towers", JNode.NewArray());
            obj.Set("apply_statuses", JNode.NewArray());
            string bubbleKey = "enemy." + enemyId + ".bubble." + id;
            string actionKey = "enemy." + enemyId + ".action." + id;
            obj.Set("bubble_text_key", JNode.NewString(bubbleKey));
            obj.Set("action_desc_key", JNode.NewString(actionKey));
            obj.Set("count_bonus_per_round", JNode.NewNumber("0.0"));
            pool.Items.Add(obj);

            // 3) 两套默认文案（气泡严禁数字；行动带变量）
            EnsureDefaultText(bubbleKey, "敌军阵中传来一阵躁动。", "A stir runs through the enemy ranks.",
                "敌人意图气泡（新意图）");
            EnsureDefaultText(actionKey,
                soldiers.Count > 0 ? "部署 {count} 名{unit_name}。" : "什么也不做，只是挑衅。",
                soldiers.Count > 0 ? "Deploy {count} {unit_name}." : "Nothing happens.",
                "敌人意图悬停行动（新意图）");

            MarkEnemiesDirty();
            RebuildEnemies();
            EnemyEntry again = EnemyById(enemyId);
            newIndex = again == null ? -1 : again.Intents.Count - 1;
            return null;
        }

        /// <summary>删除一条意图（同时删掉它的两套文案行？**不删** —— 文案可能被别处引用，只留空行）。</summary>
        public string RemoveIntent(string enemyId, int index)
        {
            EnemyEntry enemy = EnemyById(enemyId);
            if (enemy == null) return "找不到敌人：" + enemyId;
            JNode pool = enemy.Node.Get("intent_pool");
            if (pool == null || !pool.IsArray || index < 0 || index >= pool.Items.Count) return "找不到第 " + (index + 1) + " 条意图";
            if (pool.Items.Count <= 1) return "至少保留一条意图：全删光的敌人在战斗里抽不出行动";
            pool.Items.RemoveAt(index);
            MarkEnemiesDirty();
            RebuildEnemies();
            return null;
        }

        /// <summary>上移 / 下移一条意图（delta = -1 / +1）。</summary>
        public string MoveIntent(string enemyId, int index, int delta)
        {
            EnemyEntry enemy = EnemyById(enemyId);
            if (enemy == null) return "找不到敌人：" + enemyId;
            JNode pool = enemy.Node.Get("intent_pool");
            if (pool == null || !pool.IsArray) return "这名敌人没有意图池";
            int to = index + delta;
            if (index < 0 || index >= pool.Items.Count) return "找不到第 " + (index + 1) + " 条意图";
            if (to < 0 || to >= pool.Items.Count) return "已经在" + (delta < 0 ? "最前" : "最后") + "了";
            JNode item = pool.Items[index];
            pool.Items.RemoveAt(index);
            pool.Items.Insert(to, item);
            MarkEnemiesDirty();
            RebuildEnemies();
            return null;
        }

        /// <summary>意图悬停行动的**实时预览**（与运行时 EnemyStageCell 同一组变量）。</summary>
        public PreviewResult IntentPreview(string enemyId, int index)
        {
            var result = new PreviewResult();
            IntentEntry intent = IntentAt(EnemyById(enemyId), index);
            if (intent == null)
            {
                result.Error = "找不到这条意图";
                return result;
            }
            result.Key = intent.ActionKey;
            if (string.IsNullOrEmpty(intent.ActionKey))
            {
                result.Error = "这条意图没有配悬停行动文案 key";
                return result;
            }
            string template = EntityText(intent.ActionKey);
            if (template.Length == 0)
            {
                result.Error = "ui.csv 里没有 " + intent.ActionKey + " 的中文";
                return result;
            }
            TextResolveResult resolved = TextTemplateResolver.ResolveDetailed(template, IntentVars(intent), true);
            result.Text = resolved.Text;
            result.Unknown.AddRange(resolved.Unknown);
            result.Used.AddRange(resolved.Used);
            return result;
        }

        /// <summary>气泡台词的温和提醒：出现阿拉伯数字就提示"气泡建议不写具体数字"。</summary>
        public string IntentBubbleAdvice(string enemyId, int index)
        {
            IntentEntry intent = IntentAt(EnemyById(enemyId), index);
            if (intent == null) return "";
            string text = EntityText(intent.BubbleKey);
            int digits = 0;
            foreach (char c in text) if (c >= '0' && c <= '9') digits++;
            if (digits > 0) return "气泡建议不写具体数字（现在有 " + digits + " 个数字）";
            return "";
        }

        /// <summary>运行时变量的唯一事实来源（与 Screens/hud/EnemyStageCell.gd 的 _action_text 对齐）。</summary>
        public Dictionary<string, string> IntentVars(IntentEntry intent)
        {
            var vars = new Dictionary<string, string>(StringComparer.Ordinal);
            if (intent == null) return vars;
            JNode node = intent.Node;
            vars["weight"] = NumTextOf(node, "weight");
            vars["cooldown_rounds"] = NumTextOf(node, "cooldown_rounds");
            vars["enemy_name"] = intent.Owner == null ? "" : EntityText(intent.Owner.NameKey);

            JNode units = node.Get("spawn_units");
            if (units != null && units.IsArray && units.Items.Count > 0)
            {
                JNode first = units.Items[0];
                string uid = first == null ? "" : Str(first, "unit_id");
                vars["unit_name"] = UnitName(uid);
                vars["count"] = first == null ? "0" : NumTextOf(first, "count");
                var names = new List<string>();
                int total = 0;
                foreach (JNode u in units.Items)
                {
                    if (u == null) continue;
                    int c = u.Get("count") == null ? 0 : u.Get("count").AsInt(0);
                    names.Add(UnitName(Str(u, "unit_id")) + " ×" + c.ToString(CultureInfo.InvariantCulture));
                    total += c;
                }
                vars["units"] = string.Join("、", names);
                vars["n"] = total.ToString(CultureInfo.InvariantCulture);
            }
            JNode towers = node.Get("spawn_towers");
            if (towers != null && towers.IsArray && towers.Items.Count > 0)
            {
                JNode first = towers.Items[0];
                vars["tower_name"] = first == null ? "" : UnitName(Str(first, "unit_id"));
                int total = 0;
                foreach (JNode t in towers.Items)
                    if (t != null && t.Get("count") != null) total += t.Get("count").AsInt(0);
                vars["tower_count"] = total.ToString(CultureInfo.InvariantCulture);
                vars["towers"] = total.ToString(CultureInfo.InvariantCulture);
            }
            JNode statuses = node.Get("apply_statuses");
            if (statuses != null && statuses.IsArray && statuses.Items.Count > 0)
            {
                JNode first = statuses.Items[0];
                vars["status_name"] = first == null ? "" : StatusName(Str(first, "status_id"));
                vars["stacks"] = first == null ? "1" : NumTextOf(first, "stacks");
            }
            if (intent.Owner != null) vars["enemy.max_hp"] = intent.Owner.MaxHp.ToString(CultureInfo.InvariantCulture);
            return vars;
        }

        private static string NumTextOf(JNode node, string field)
        {
            JNode v = node == null ? null : node.Get(field);
            if (v == null) return "0";
            return v.Kind == JKind.Number ? v.Text : v.AsString();
        }

        private bool HasIntentId(EnemyEntry enemy, string id)
        {
            foreach (IntentEntry it in enemy.Intents)
                if (it.Id == id) return true;
            return false;
        }

        private void MarkEnemiesDirty()
        {
            _dirty.Add("enemies");
            Revision++;
        }

        /// <summary>units.json 里的非塔兵种（中文下拉的数据源）。</summary>
        public List<string> SoldierUnitIds()
        {
            var list = new List<string>();
            JNode units = ArrayOf(Units, "units");
            if (units == null) return list;
            foreach (JNode u in units.Items)
            {
                if (u == null || !u.IsObject) continue;
                if (BoolOf(u, "is_tower") || BoolOf(u, "static")) continue;
                string id = Str(u, "id");
                if (id.Length > 0) list.Add(id);
            }
            return list;
        }

        /// <summary>units.json 里的塔类（中文下拉的数据源）。</summary>
        public List<string> TowerUnitIds()
        {
            var list = new List<string>();
            JNode units = ArrayOf(Units, "units");
            if (units == null) return list;
            foreach (JNode u in units.Items)
            {
                if (u == null || !u.IsObject) continue;
                if (!BoolOf(u, "is_tower") && !BoolOf(u, "static")) continue;
                string id = Str(u, "id");
                if (id.Length > 0) list.Add(id);
            }
            return list;
        }

        /// <summary>status_effects.json 里已启用的状态 id。</summary>
        public List<string> StatusIds()
        {
            var list = new List<string>();
            JNode table = Statuses == null ? null : Statuses.Get("statuses");
            if (table == null || !table.IsArray) return list;
            foreach (JNode s in table.Items)
            {
                if (s == null || !s.IsObject) continue;
                JNode enabledNode = s.Get("enabled");
                if (enabledNode != null && !enabledNode.AsBool(true)) continue;
                string id = Str(s, "id");
                if (id.Length > 0) list.Add(id);
            }
            return list;
        }

        // ===================================================================
        // 文案需求清单（六页 + 敌人意图的闭环真源）
        // ===================================================================
        /// <summary>全部"玩家会读到、因此必须有中文"的文案 key。</summary>
        public List<TextNeed> TextNeeds()
        {
            var list = new List<TextNeed>();
            // ① 单位与防御塔
            JNode units = ArrayOf(Units, "units");
            if (units != null)
            {
                foreach (JNode u in units.Items)
                {
                    if (u == null || !u.IsObject) continue;
                    string id = Str(u, "id");
                    bool tower = BoolOf(u, "is_tower") || BoolOf(u, "static");
                    list.Add(Need("unit", id, "unit." + id, "unit." + id + ".desc", "",
                        tower ? "防御塔：名字 + 情报卡说明" : "兵种：名字 + 情报卡说明", "units"));
                }
            }
            // ② 建筑
            JNode buildings = ArrayOf(Planning, "buildings");
            if (buildings != null)
            {
                foreach (JNode b in buildings.Items)
                {
                    if (b == null || !b.IsObject) continue;
                    string id = Str(b, "id");
                    list.Add(Need("building", id, "building." + id, "building." + id + ".tip", "",
                        "建筑名 + 格子悬停介绍", "buildings"));
                }
            }
            // ③ 卡牌
            JNode cards = ArrayOf(Planning, "cards");
            if (cards != null)
            {
                foreach (JNode c in cards.Items)
                {
                    if (c == null || !c.IsObject) continue;
                    string id = Str(c, "id");
                    list.Add(Need("card", id, "card." + id, "card." + id + ".desc", "card." + id + ".tip",
                        "卡名 + 卡面正文 + 悬停提示", "cards"));
                }
            }
            // ④ 策略
            JNode strategies = StrategyEntries();
            if (strategies != null)
            {
                foreach (JNode s in strategies.Items)
                {
                    if (s == null || !s.IsObject) continue;
                    string id = Str(s, "id");
                    list.Add(Need("strategy", id, "strategy." + id, "strategy." + id + ".desc", "",
                        "格子策略：名字 + 纯机制说明", "strategies"));
                }
            }
            // ⑤ 格子光环（数据驱动：建筑 effects[].grant）
            foreach (AuraNeed aura in AuraNeeds())
                list.Add(Need("aura", aura.Id, aura.NameKey, aura.DescKey, "", aura.Usage, "auras"));
            // ⑥ 单位状态
            JNode statuses = Statuses == null ? null : Statuses.Get("statuses");
            if (statuses != null && statuses.IsArray)
            {
                foreach (JNode s in statuses.Items)
                {
                    if (s == null || !s.IsObject) continue;
                    string id = Str(s, "id");
                    string nameKey = Str(s, "i18n_name");
                    if (nameKey.Length == 0) nameKey = "status." + id + ".name";
                    JNode debuffNode = s.Get("is_debuff");
                    bool debuff = debuffNode != null && debuffNode.AsBool(false);
                    list.Add(Need("status", id, nameKey, "status." + id + ".desc", "",
                        (debuff ? "负面状态" : "强化状态") + "：徽章名 + 详细说明", "auras"));
                }
            }
            // ⑦ 卡牌词条（卡面顶饰）
            list.Add(Need("keyword", "power", "card.badge.power", "card.badge.power.desc", "",
                "永久词条（power）的卡面顶饰名 + 说明", "auras"));
            list.Add(Need("keyword", "free", "card.badge.free", "card.badge.free.desc", "",
                "免费牌的角标名 + 说明", "auras"));
            // ⑧ 敌人 + 意图
            foreach (EnemyEntry e in EnemyEntries)
            {
                list.Add(Need("enemy", e.Id, e.NameKey, e.DescKey, "",
                    "敌人名 + 敌人悬停说明", "enemies"));
                foreach (IntentEntry it in e.Intents)
                {
                    list.Add(Need("intent", e.Id + " / " + it.Id, it.BubbleKey, it.ActionKey, "",
                        "气泡台词（禁数字）+ 悬停行动（可带变量）", "enemies"));
                }
            }
            return list;
        }

        /// <summary>文案闭环检查：返回每条缺口的人类可读描述（空数组 = 100% 闭环）。</summary>
        public List<string> MissingTexts()
        {
            var missing = new List<string>();
            if (Csv == null)
            {
                missing.Add("ui.csv 未加载");
                return missing;
            }
            int zh = Csv.Column("zh");
            foreach (TextNeed need in TextNeeds())
            {
                CheckNeed(missing, need, "名称", need.NameKey, zh, true);
                CheckNeed(missing, need, "说明", need.DescKey, zh, true);
                if (need.TipKey.Length > 0) CheckNeed(missing, need, "悬停", need.TipKey, zh, true);
            }
            return missing;
        }

        private void CheckNeed(List<string> missing, TextNeed need, string slot, string key, int zhCol, bool required)
        {
            string who = need.Group + ":" + need.EntityId + " 的" + slot;
            if (string.IsNullOrEmpty(key))
            {
                if (required) missing.Add(who + " 没有配文案 key");
                return;
            }
            CsvRecord rec = Csv.Find(key);
            if (rec == null)
            {
                missing.Add(who + " 缺 ui.csv 行：" + key);
                return;
            }
            if (zhCol < 0)
            {
                missing.Add("ui.csv 缺 zh 列");
                return;
            }
            if (rec.Get(zhCol).Trim().Length == 0) missing.Add(who + " 的中文为空：" + key);
        }

        private static TextNeed Need(string group, string id, string nameKey, string descKey, string tipKey,
            string usage, string page)
        {
            return new TextNeed
            {
                Group = group,
                EntityId = id,
                NameKey = nameKey ?? "",
                DescKey = descKey ?? "",
                TipKey = tipKey ?? "",
                Usage = usage,
                Page = page,
            };
        }

        /// <summary>格子光环：从建筑的 effects[].grant 里现数（新加一个 grant，光环页会自动多一行）。</summary>
        public List<AuraNeed> AuraNeeds()
        {
            var seen = new Dictionary<string, string>(StringComparer.Ordinal);
            JNode buildings = ArrayOf(Planning, "buildings");
            if (buildings != null)
            {
                foreach (JNode b in buildings.Items)
                {
                    if (b == null || !b.IsObject) continue;
                    string bid = Str(b, "id");
                    JNode effects = b.Get("effects");
                    if (effects == null || !effects.IsArray) continue;
                    foreach (JNode e in effects.Items)
                    {
                        if (e == null || !e.IsObject) continue;
                        string grant = Str(e, "grant");
                        if (grant.Length == 0) continue;
                        string where = "建筑「" + EntityText("building." + bid) + "」的格子光环";
                        string prev;
                        seen[grant] = seen.TryGetValue(grant, out prev) && prev.Length > 0 ? prev + " / " + where : where;
                    }
                }
            }
            var list = new List<AuraNeed>();
            foreach (var kv in seen)
            {
                list.Add(new AuraNeed
                {
                    Id = kv.Key,
                    NameKey = "tile.layer." + kv.Key,
                    DescKey = "tile.layer." + kv.Key + ".desc",
                    Usage = kv.Value,
                });
            }
            list.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            return list;
        }

        /// <summary>新增一条格子策略（只有策略页允许加行）。返回新行下标。
        public string AddStrategy(out int newIndex)
        {
            newIndex = -1;
            if (Planning == null) return "planning.json 未加载";
            JNode table = Planning.EnsureObject("tile_strategies");
            JNode entries = table.Get("entries");
            if (entries == null || !entries.IsArray)
            {
                entries = JNode.NewArray();
                table.Set("entries", entries);
            }
            int n = entries.Items.Count + 1;
            string id = "new_strategy_" + n.ToString(CultureInfo.InvariantCulture);
            while (StrategyEntry(id) != null)
            {
                n++;
                id = "new_strategy_" + n.ToString(CultureInfo.InvariantCulture);
            }
            var obj = JNode.NewObject();
            obj.Set("id", JNode.NewString(id));
            obj.Set("label", JNode.NewString("新策略"));
            var cats = JNode.NewArray();
            cats.Items.Add(JNode.NewString("strategy"));
            obj.Set("card_types", cats);
            obj.Set("unit_ids", JNode.NewArray());
            entries.Items.Add(obj);
            EnsureDefaultText("strategy." + id, "新策略", "New Strategy", "格子策略名（新增）");
            EnsureDefaultText("strategy." + id + ".desc",
                "只接受指定类型的策略卡；产出由建筑星级决定。请在这里写清「能收哪类卡、产出什么」。",
                "Accepts only the listed strategy cards; output scales with tile star level.",
                "格子策略机制说明（新增）");
            _dirty.Add("planning");
            Revision++;
            if (!RebuildSheetsAtomic()) return LoadError;
            newIndex = entries.Items.Count - 1;
            return null;
        }

        /// <summary>删除一条格子策略；被建筑或卡牌引用时**拒绝**（删了游戏立刻跑不起来）。</summary>
        public string RemoveStrategy(string id)
        {
            if (string.IsNullOrEmpty(id)) return "没有选中策略";
            if (id == TileStrategyNone) return "不能删除「无策略」这个占位项";
            JNode entry = StrategyEntry(id);
            if (entry == null) return "找不到策略：" + id;
            var used = new List<string>();
            JNode buildings = ArrayOf(Planning, "buildings");
            if (buildings != null)
            {
                foreach (JNode b in buildings.Items)
                {
                    if (b != null && b.IsObject && Str(b, "tile_strategy") == id)
                        used.Add("建筑 " + Str(b, "id"));
                }
            }
            JNode cards = ArrayOf(Planning, "cards");
            if (cards != null)
            {
                foreach (JNode c in cards.Items)
                {
                    if (c != null && c.IsObject && Str(c, "required_tile_strategy") == id)
                        used.Add("卡牌 " + Str(c, "id"));
                }
            }
            if (used.Count > 0)
                return "还有 " + used.Count + " 处在用它（" + string.Join(" / ", used) + "），先把归属改掉再删";
            JNode entries = StrategyEntries();
            if (entries == null) return "没有策略表";
            entries.Items.Remove(entry);
            _dirty.Add("planning");
            Revision++;
            if (!RebuildSheetsAtomic()) return LoadError;
            return null;
        }

        // ===================================================================
        // 小工具
        // ===================================================================
        /// <summary>取字符串成员（不存在 / 非字符串 → 空串，绝不返回 "?" 这种占位符）。</summary>
        private static string Str(JNode node, string key)
        {
            JNode v = node == null ? null : node.Get(key);
            return v == null ? "" : v.AsString();
        }

        private static bool StrEqual(string a, string b) => string.Equals(a, b, StringComparison.Ordinal);

        /// <summary>补一条默认文案（已存在就保持原样）。</summary>
        public bool EnsureDefaultText(string key, string zh, string en, string note)
        {
            if (Csv == null || string.IsNullOrEmpty(key)) return false;
            CsvRecord rec = Csv.Find(key);
            int zhCol = Csv.Column("zh");
            int enCol = Csv.Column("en");
            int noteCol = Csv.Column("note");
            if (rec != null)
            {
                if (zhCol >= 0 && rec.Get(zhCol).Trim().Length == 0 && !string.IsNullOrEmpty(zh))
                {
                    rec.Set(zhCol, zh);
                    if (enCol >= 0 && rec.Get(enCol).Trim().Length == 0) rec.Set(enCol, string.IsNullOrEmpty(en) ? zh : en);
                    if (rec.Changed) { _dirty.Add("csv"); Revision++; }
                    return true;
                }
                return false;
            }
            rec = Csv.Ensure(key);
            if (zhCol >= 0) rec.Set(zhCol, string.IsNullOrEmpty(zh) ? key : zh);
            if (enCol >= 0) rec.Set(enCol, string.IsNullOrEmpty(en) ? zh : en);
            if (noteCol >= 0) rec.Set(noteCol, note ?? "");
            _dirty.Add("csv");
            Revision++;
            RebuildTextRows();
            return true;
        }
    }

    /// <summary>一条格子光环（名字 key / 说明 key / 谁产生的）。</summary>
    public sealed class AuraNeed
    {
        public string Id = "";
        public string NameKey = "";
        public string DescKey = "";
        public string Usage = "";
    }
}
#endif
