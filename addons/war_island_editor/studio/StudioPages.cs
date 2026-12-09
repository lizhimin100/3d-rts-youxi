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
        /// <summary>失败气泡台词 key（BATON_14：头像裂开瞬间的遗言）。</summary>
        public string DefeatKey = "";
        public string Faction = "";
        public int MaxHp;
        /// <summary>本场最大血量的随机闭区间（BATON_9：hp_min ~ hp_max）。</summary>
        public int HpMin;
        public int HpMax;
        /// <summary>该敌人**专属**的意图池（顺序 = JSON 里的顺序，可上移/下移）。</summary>
        public readonly List<IntentEntry> Intents = new List<IntentEntry>();
    }

    /// <summary>一条意图（主从页右下角的池子条目）。</summary>
    public sealed class IntentEntry
    {
        public JNode Node;
        public EnemyEntry Owner;
        public string Id = "";
        /// <summary>意图专有名字 key（与底层 effect 解耦；BATON_9）。</summary>
        public string IntentNameKey = "";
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
        /// <summary>页内中文分类标签（状态与词条页直接用这个，不再从英文 group 猜）。</summary>
        public string Tag = "";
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
            sheet.Columns.Add(EnumCol("rarity", "稀有度", 96f,
                () => new List<string> { "common", "uncommon", "rare" },
                r =>
                {
                    string v = Str(r.Node, "rarity");
                    return v.Length == 0 ? "common" : v;
                },
                (r, v) => WriteEnum(r.Node, "rarity", v, new[] { "common", "uncommon", "rare" }),
                StudioZh.CardRarityOf));
            sheet.Columns.Add(new TableColumn
            {
                Id = "upgrade",
                Label = "锻造升级",
                Hint = "锻造 + 的覆盖字段（JSON）：cost_cp / building_star / spawn_entries / ops / abolish / name_key / desc_key；留空 = 无升级",
                Type = CellType.Text,
                Multiline = true,
                Width = 260f,
                Read = r => UpgradeJsonText(r.Node),
                Write = (r, text) => WriteUpgrade(r.Node, text),
            });
            sheet.Columns.Add(InfoCol("upgrade_info", "升级摘要", 200f, r => UpgradeInfoText(r.Node),
                "从 upgrade 对象拼出的人读摘要：+CP / ★星级 / 产出 / ops / 废除；无升级显示「—」"));
            sheet.Columns.Add(TextCol("desc", "卡面正文", 260f, r => "card." + r.Id + ".desc", true,
                "卡面下半段正文（多行）；可写 {count} / {unit} / {unit_name} / {cost}"));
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
        // ① 卡牌 upgrade 工具（锻造 + 覆盖字段的读写与摘要）
        // ===================================================================
        /// <summary>upgrade 单元格显示文本：存在的对象序列化成紧凑单行 JSON；无 → 空串。</summary>
        private static string UpgradeJsonText(JNode card)
        {
            JNode up = card == null ? null : card.Get("upgrade");
            if (up == null || up.Kind == JKind.Null) return "";
            return JsonDom.Write(up);
        }

        /// <summary>
        /// 写 upgrade：纯空白 → 移除该键（无升级）；否则必须解析成 JSON **对象** 才落盘。
        /// 返回非空字符串 = 拒绝原因（表格写回机制）。
        /// </summary>
        private static string WriteUpgrade(JNode card, string text)
        {
            if (card == null) return "内部错误：没有目标节点";
            string raw = (text ?? "").Trim();
            if (raw.Length == 0)
            {
                card.Remove("upgrade");
                return null;
            }
            JNode parsed = JsonDom.Parse(raw, out string error);
            if (parsed == null) return "upgrade JSON 解析失败：" + error;
            if (!parsed.IsObject) return "upgrade 必须是 JSON 对象";
            card.Set("upgrade", parsed);
            return null;
        }

        /// <summary>
        /// 只读摘要：把 upgrade 对象的常见字段拼成一句人读文本
        /// （+CP · ★星级 · 产出 · ops · 废除）；无升级 → 「—」。
        /// </summary>
        private static string UpgradeInfoText(JNode card)
        {
            JNode up = card == null ? null : card.Get("upgrade");
            if (up == null || !up.IsObject) return "—";
            var parts = new List<string>();

            JNode cost = up.Get("cost_cp");
            if (cost != null && cost.Kind != JKind.Null)
                parts.Add("+" + Num(up, "cost_cp") + " CP");

            JNode star = up.Get("building_star");
            if (star != null && star.Kind != JKind.Null)
                parts.Add("★" + Num(up, "building_star"));

            JNode spawn = up.Get("spawn_entries");
            if (spawn != null && spawn.IsArray)
            {
                foreach (JNode s in spawn.Items)
                {
                    if (s == null || !s.IsObject) continue;
                    string unit = Str(s, "unit_id");
                    string count = Num(s, "count");
                    parts.Add((count.Length == 0 ? "?" : count) + "×" + (unit.Length == 0 ? "?" : unit));
                }
            }

            JNode ops = up.Get("ops");
            if (ops != null && ops.IsArray)
            {
                foreach (JNode o in ops.Items)
                {
                    if (o == null || !o.IsObject) continue;
                    string opName = Str(o, "op");
                    if (opName.Length == 0) continue;
                    var seg = new StringBuilder(opName);
                    string status = Str(o, "status_id");
                    if (status.Length > 0) seg.Append(':').Append(status);
                    string val = Num(o, "value");
                    if (val.Length > 0 && val != "0") seg.Append('+').Append(val);
                    string stacks = Num(o, "stacks");
                    if (stacks.Length > 0 && stacks != "1") seg.Append('+').Append(stacks);
                    parts.Add(seg.ToString());
                }
            }

            JNode abolish = up.Get("abolish");
            if (abolish != null && abolish.Kind == JKind.String && abolish.AsString().Length > 0)
                parts.Add("废除:" + abolish.AsString());

            return parts.Count == 0 ? "—" : string.Join(" · ", parts);
        }

        // ===================================================================
        // ② 单位与防御塔（表定义）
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
                Subtitle = "建筑名 / 主动策略 / 全部策略挂载 / 被动效果 / 建筑介绍（棋盘建筑没有血量，本页也绝不出现血量）",
                Source = "planning.json › buildings　+　ui.csv › building.*",
                DocId = "planning",
            };
            sheet.Columns.Add(ReadonlyCol("id", "标识", 150f, r => r.Id));
            sheet.Columns.Add(TextCol("name", "建筑名", 116f, r => "building." + r.Id, false,
                "写 ui.csv 的 building.<id>；格子悬停标题与建筑面板都用它"));
            sheet.Columns.Add(EnumCol("strategy", "主动策略", 156f,
                TileStrategyOptions,
                r => FirstStrategyOf(r.Node),
                (r, v) => WriteTileStrategy(r.Node, v),
                StrategyDisplay));
            sheet.Columns.Add(InfoCol("all_strategies", "全部策略", 168f, r => BuildingStrategiesText(r.Node),
                "只读：主动 + 被动全部挂载；在下方「行编辑器」里勾选增删"));
            sheet.Columns.Add(InfoCol("passive", "被动效果", 240f, r => PassiveEffectsText(r.Node),
                "只读：被动策略在触发时实际产生什么"));
            sheet.Columns.Add(TextCol("desc", "建筑介绍", 320f, r => "building." + r.Id + ".tip", true,
                "两句话：世界观风味 + 它提供哪条策略。不写数值表"));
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

        /// <summary>建筑挂载的全部策略中文名（主动 + 被动，按 JSON 顺序）。</summary>
        private string BuildingStrategiesText(JNode building)
        {
            List<string> ids = StrList(building, "strategies");
            if (ids.Count == 0) return "—";
            var names = new List<string>();
            foreach (string sid in ids) names.Add(StrategyName(sid));
            return string.Join(" / ", names);
        }

        /// <summary>被动策略的实际效果摘要（只列 passive，主动策略不在这里）。</summary>
        private string PassiveEffectsText(JNode building)
        {
            List<string> ids = StrList(building, "strategies");
            var parts = new List<string>();
            foreach (string sid in ids)
            {
                JNode entry = StrategyEntry(sid);
                if (entry == null || Str(entry, "trigger_mode") != "passive") continue;
                parts.Add(StrategyName(sid) + "：" + EffectsText(entry));
            }
            return parts.Count == 0 ? "—" : string.Join(" / ", parts);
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
                Subtitle = "全游戏策略（主动 + 被动）：中文名 / 触发方式 / 策略对象 / 效果列表 / 极简机制说明",
                Source = "planning.json › tile_strategies.entries　+　ui.csv › strategy.*",
                DocId = "planning",
            };
            sheet.Columns.Add(ReadonlyCol("id", "标识", 150f, r => r.Id));
            sheet.Columns.Add(new TableColumn
            {
                Id = "name",
                Label = "策略名",
                Hint = "写 ui.csv 的 strategy.<id>，同时同步 JSON 的 label（两处永远一致）",
                Type = CellType.Text,
                Width = 126f,
                WriteDoc = "csv",
                TextKey = r => "strategy." + r.Id,
                Read = r => StrategyName(r.Id),
                Write = (r, text) => WriteStrategyName(r, text),
            });
            sheet.Columns.Add(EnumCol("trigger", "触发方式", 112f,
                () => new List<string> { "active", "passive" },
                r => Str(r.Node, "trigger_mode"),
                (r, v) => WriteEnum(r.Node, "trigger_mode", v, new[] { "active", "passive" }),
                StudioZh.TriggerModeOf));
            sheet.Columns.Add(EnumCol("scope", "策略对象", 130f,
                StrategyScopeOptions,
                r => Str(r.Node, "target_scope"),
                (r, v) => WriteEnum(r.Node, "target_scope", v, StrategyScopeIds),
                StudioZh.StrategyScopeOf));
            sheet.Columns.Add(InfoCol("cards", "接受的卡类型", 118f, r => StudioZh.JoinOf(StrList(r.Node, "card_types"), StudioZh.CardTypeOf)));
            sheet.Columns.Add(InfoCol("effects", "策略效果", 260f, r => EffectsText(r.Node)));
            sheet.Columns.Add(TextCol("desc", "极简机制说明", 330f, r => "strategy." + r.Id + ".desc", true,
                "一句直给机制；不写世界观风味（风味属于「建筑介绍」）"));
            sheet.Columns.Add(InfoCol("buildings", "挂载建筑", 140f, r => BuildingsOfStrategy(r.Id)));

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

        /// <summary>策略对象的契约值（顺序 = 下拉顺序，写入永远写原始值）。BATON_12 增加 same_row。</summary>
        public static readonly string[] StrategyScopeIds =
        {
            "self", "vertical_neighbors", "horizontal_neighbors", "cross_neighbors", "same_row",
        };

        private static List<string> StrategyScopeOptions() => new List<string>(StrategyScopeIds);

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
                if (!StrList(b, "strategies").Contains(strategyId)) continue;
                names.Add(EntityText("building." + Str(b, "id")));
            }
            return names.Count == 0 ? "—" : string.Join(" / ", names);
        }

        /// <summary>策略效果的只读摘要（走统一原子效果总线，不在 UI 里重算）。</summary>
        private string EffectsText(JNode node)
        {
            JNode arr = node == null ? null : node.Get("effects");
            if (arr == null || !arr.IsArray || arr.Items.Count == 0) return "—";
            var parts = new List<string>();
            foreach (JNode e in arr.Items)
            {
                if (e == null || !e.IsObject) continue;
                parts.Add(EffectText(e));
            }
            return parts.Count == 0 ? "—" : string.Join(" / ", parts);
        }

        /// <summary>单条原子效果 → 一句中文（全部 op 覆盖，未知 op 原样显示并带警示）。</summary>
        public string EffectText(JNode e)
        {
            if (e == null) return "—";
            string op = Str(e, "op");
            string val = StarValueText(e);
            switch (op)
            {
                case "bonus_spawn":
                    return "额外训练 " + UnitName(Str(e, "unit_id")) + " ×" + val;
                case "bonus_spawn_count":
                {
                    string layer = Str(e, "layer");
                    string suffix = layer.Length > 0 ? "（层：" + LayerName(layer) + "）" : "";
                    return "每次训练额外 +" + val + " 名" + suffix;
                }
                case "grant_unit_buff":
                    return "产出单位获得 " + StatusName(Str(e, "status_id")) + " ×" + val;
                case "range_add":
                    return "远程射程 +" + val;
                case "cp_bonus":
                    return "规划期额外 +" + val + " CP";
                case "draw_bonus":
                    return "规划期额外抽 " + val + " 张";
                default:
                    return "⚠ 未登记效果：" + op;
            }
        }

        /// <summary>
        /// 一条效果的数值展示：有三档表就显示 `v1/v2/v3`（并在前面标注 1★/2★/3★），
        /// 没有就显示标量。工作台与建筑页摘要共用这一份，不在两个地方各拼一次。
        /// </summary>
        public string StarValueText(JNode e)
        {
            JNode sv = e == null ? null : e.Get("star_values");
            if (sv != null && sv.IsArray && sv.Items.Count == 3)
            {
                var parts = new List<string>();
                foreach (JNode it in sv.Items) parts.Add(it == null ? "0" : it.AsString());
                return string.Join("/", parts) + "（1★/2★/3★）";
            }
            string op = Str(e, "op");
            if (op == "grant_unit_buff") return Num(e, "stacks");
            if (op == "range_add") return Num(e, "range_add");
            return Num(e, "count");
        }

        /// <summary>格子层名的中文（优先 ui.csv 的 tile.layer.*，没有就原样）。</summary>
        public string LayerName(string layer)
        {
            if (string.IsNullOrEmpty(layer)) return "";
            string zh = EntityText("tile.layer." + layer);
            return zh.Length > 0 ? zh : layer;
        }

        // ===================================================================
        // 策略 / 建筑的可写操作（工作台「策略」「建筑」页共用）
        // ===================================================================
        /// <summary>改策略的触发方式 / 策略对象（原始契约值，白名单校验）。</summary>
        public string SetStrategyEnum(string strategyId, string field, string text)
        {
            JNode entry = StrategyEntry(strategyId);
            if (entry == null) return "找不到策略：" + strategyId;
            string v = (text ?? "").Trim();
            if (field == "trigger_mode")
            {
                string err = WriteEnum(entry, "trigger_mode", v, new[] { "active", "passive" });
                if (err != null) return err;
            }
            else if (field == "target_scope")
            {
                string err = WriteEnum(entry, "target_scope", v, StrategyScopeIds);
                if (err != null) return err;
            }
            else return "未知的策略字段：" + field;
            MarkPlanningDirty();
            return null;
        }

        /// <summary>给策略加一条效果（默认值能直接通过 Model 校验）。返回新下标。</summary>
        public string AddStrategyEffect(string strategyId, string op, out int newIndex)
        {
            newIndex = -1;
            JNode entry = StrategyEntry(strategyId);
            if (entry == null) return "找不到策略：" + strategyId;
            if (!IsKnownOp(op)) return "未登记的效果：" + op;
            JNode arr = entry.EnsureArray("effects");
            var obj = JNode.NewObject();
            obj.Set("op", JNode.NewString(op));
            if (op == "bonus_spawn")
            {
                List<string> units = SoldierUnitIds();
                obj.Set("unit_id", JNode.NewString(units.Count > 0 ? units[0] : "alliance_footman"));
                obj.Set("count", JNode.NewNumber("1"));
            }
            else if (op == "bonus_spawn_count")
            {
                obj.Set("count", JNode.NewNumber("1"));
            }
            else if (op == "grant_unit_buff")
            {
                obj.Set("status_id", JNode.NewString("strength"));
                obj.Set("stacks", JNode.NewNumber("1"));
            }
            else if (op == "range_add")
            {
                obj.Set("range_add", JNode.NewNumber("100"));
            }
            else if (op == "cp_bonus" || op == "draw_bonus")
            {
                obj.Set("count", JNode.NewNumber("1"));
            }
            arr.Items.Add(obj);
            MarkPlanningDirty();
            newIndex = arr.Items.Count - 1;
            return null;
        }

        public string RemoveStrategyEffect(string strategyId, int index)
        {
            JNode entry = StrategyEntry(strategyId);
            if (entry == null) return "找不到策略：" + strategyId;
            JNode arr = entry.Get("effects");
            if (arr == null || !arr.IsArray || index < 0 || index >= arr.Items.Count) return "找不到第 " + (index + 1) + " 条效果";
            arr.Items.RemoveAt(index);
            MarkPlanningDirty();
            return null;
        }

        /// <summary>改一条效果的字段：op / unit_id / count / status_id / stacks / range_add / layer。</summary>
        public string SetStrategyEffect(string strategyId, int index, string field, string text)
        {
            JNode entry = StrategyEntry(strategyId);
            if (entry == null) return "找不到策略：" + strategyId;
            JNode arr = entry.Get("effects");
            if (arr == null || !arr.IsArray || index < 0 || index >= arr.Items.Count) return "找不到第 " + (index + 1) + " 条效果";
            JNode item = arr.Items[index];
            if (item == null || !item.IsObject) return "效果条目不是对象";
            string val = (text ?? "").Trim();
            if (field == "op")
            {
                if (!IsKnownOp(val)) return "未登记的效果：" + val;
                item.Set("op", JNode.NewString(val));
                EnsureEffectDefaults(item, val);
            }
            else if (field == "unit_id")
            {
                if (!UnitIdsAll().Contains(val)) return "不是可用单位：" + val;
                item.Set("unit_id", JNode.NewString(val));
            }
            else if (field == "status_id")
            {
                if (!AllStatusIds().Contains(val)) return "没注册过的状态：" + val;
                item.Set("status_id", JNode.NewString(val));
            }
            else if (field == "count")
            {
                if (!TryParseNumber(val, out double n) || Math.Abs(n - Math.Round(n)) > 1e-9 || n < 1 || n > 99)
                    return "数量必须是 1~99 的整数（当前 " + val + "）";
                item.Set("count", JNode.NewNumber(((int)Math.Round(n)).ToString(CultureInfo.InvariantCulture)));
            }
            else if (field == "stacks")
            {
                if (!TryParseNumber(val, out double n) || Math.Abs(n - Math.Round(n)) > 1e-9 || n < 1 || n > 99)
                    return "层数必须是 1~99 的整数（当前 " + val + "）";
                item.Set("stacks", JNode.NewNumber(((int)Math.Round(n)).ToString(CultureInfo.InvariantCulture)));
            }
            else if (field == "range_add")
            {
                if (!TryParseNumber(val, out double n) || n <= 0 || n > 9999)
                    return "射程加成必须 > 0（当前 " + val + "）";
                item.Set("range_add", JNode.NewNumber(n));
            }
            else if (field == "layer")
            {
                if (val.Length == 0) item.Remove("layer");
                else item.Set("layer", JNode.NewString(val));
            }
            else return "未知的效果字段：" + field;
            MarkPlanningDirty();
            return null;
        }

        /// <summary>
        /// BATON_B：写一条效果的**某一档星级值**（0 = 该档不生效）。
        /// 首次写入时从标量字段种出三档表（`[v, v, v]`），之后只改对应档 —— 工作台的三颗星就是这么来的。
        /// </summary>
        public string SetStrategyStarValue(string strategyId, int index, int starIndex, string text)
        {
            JNode entry = StrategyEntry(strategyId);
            if (entry == null) return "找不到策略：" + strategyId;
            JNode arr = entry.Get("effects");
            if (arr == null || !arr.IsArray || index < 0 || index >= arr.Items.Count)
                return "找不到第 " + (index + 1) + " 条效果";
            JNode item = arr.Items[index];
            if (item == null || !item.IsObject) return "效果条目不是对象";
            if (starIndex < 0 || starIndex > 2) return "星级必须是 1★/2★/3★";
            string val = (text ?? "").Trim();
            if (!TryParseNumber(val, out double n) || Math.Abs(n - Math.Round(n)) > 1e-9 || n < 0 || n > 99)
                return "星级值必须是 0~99 的整数（0 = 该档不生效，当前 " + val + "）";

            JNode sv = item.Get("star_values");
            if (sv == null || !sv.IsArray || sv.Items.Count != 3)
            {
                string op = Str(item, "op");
                string field = op == "grant_unit_buff" ? "stacks" : (op == "range_add" ? "range_add" : "count");
                double seed = 1.0;
                TryParseNumber(Str(item, field), out seed);
                sv = JNode.NewArray();
                for (int i = 0; i < 3; i++)
                    sv.Items.Add(JNode.NewNumber(((int)Math.Round(seed)).ToString(CultureInfo.InvariantCulture)));
                item.Set("star_values", sv);
            }
            sv.Items[starIndex] = JNode.NewNumber(((int)Math.Round(n)).ToString(CultureInfo.InvariantCulture));
            MarkPlanningDirty();
            return null;
        }

        private static bool IsKnownOp(string op)
        {
            return op == "bonus_spawn" || op == "bonus_spawn_count"
                || op == "grant_unit_buff" || op == "range_add"
                || op == "cp_bonus" || op == "draw_bonus";
        }

        private static void EnsureEffectDefaults(JNode item, string op)
        {
            if (op == "bonus_spawn")
            {
                if (item.Get("unit_id") == null) item.Set("unit_id", JNode.NewString("alliance_footman"));
                if (item.Get("count") == null) item.Set("count", JNode.NewNumber("1"));
            }
            else if (op == "bonus_spawn_count")
            {
                if (item.Get("count") == null) item.Set("count", JNode.NewNumber("1"));
            }
            else if (op == "grant_unit_buff")
            {
                if (item.Get("status_id") == null) item.Set("status_id", JNode.NewString("strength"));
                if (item.Get("stacks") == null) item.Set("stacks", JNode.NewNumber("1"));
            }
            else if (op == "range_add")
            {
                if (item.Get("range_add") == null) item.Set("range_add", JNode.NewNumber("100"));
            }
            else if (op == "cp_bonus" || op == "draw_bonus")
            {
                if (item.Get("count") == null) item.Set("count", JNode.NewNumber("1"));
            }
        }

        /// <summary>某座建筑当前挂载的策略 id（界面勾选框读它）。</summary>
        public List<string> BuildingStrategies(string buildingId)
        {
            return StrList(FindById(ArrayOf(Planning, "buildings"), buildingId), "strategies");
        }

        /// <summary>建筑挂载 / 摘掉一条策略（多选；写的是 strategies[] 数组，不碰别的策略）。</summary>
        public string SetBuildingStrategy(string buildingId, string strategyId, bool on)
        {
            JNode building = FindById(ArrayOf(Planning, "buildings"), buildingId);
            if (building == null) return "找不到建筑：" + buildingId;
            if (string.IsNullOrEmpty(strategyId) || StrategyEntry(strategyId) == null) return "找不到策略：" + strategyId;
            JNode arr = building.Get("strategies");
            if (arr == null || !arr.IsArray)
            {
                if (!on) return null;
                arr = JNode.NewArray();
                building.Set("strategies", arr);
            }
            int at = -1;
            for (int i = 0; i < arr.Items.Count; i++)
            {
                JNode it = arr.Items[i];
                if (it != null && it.Kind == JKind.String && it.AsString() == strategyId) { at = i; break; }
            }
            if (on && at < 0) arr.Items.Add(JNode.NewString(strategyId));
            else if (!on && at >= 0) arr.Items.RemoveAt(at);
            else return null;
            if (arr.Items.Count == 0) building.Remove("strategies");
            MarkPlanningDirty();
            return null;
        }

        private void MarkPlanningDirty()
        {
            _dirty.Add("planning");
            Revision++;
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
                Title = "状态与词条",
                Subtitle = "强化 / 负面 / 格子加成 / 核心词条：中文名 + 一句极简说明（唯一编辑入口）",
                Source = "status_effects.json › statuses　+　ui.csv",
                DocId = "csv",
            };
            sheet.Columns.Add(InfoCol("cat", "分类", 104f, r => r.Tag));
            sheet.Columns.Add(TextCol("name", "中文名", 150f, r => r.NameKey, false,
                "玩家在状态徽章 / 格子详情 / 卡面角标上看到的那几个字"));
            sheet.Columns.Add(TextCol("desc", "极简说明", 520f, r => r.DescKey, true,
                "一句直给机制；不写世界观套话"));
            sheet.Columns.Add(InfoCol("usage", "用在哪", 240f, r => r.RefName));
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
                    Tag = need.Tag.Length > 0 ? need.Tag
                        : need.Group == "aura" ? "格子加成"
                        : need.Group == "status" ? "单位状态" : "核心词条",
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
                int legacyHp = NodeInt(body, "max_hp", 1);
                int hpMax = Math.Max(NodeInt(body, "hp_max", legacyHp), 1);
                int hpMin = Math.Max(NodeInt(body, "hp_min", hpMax), 1);
                if (hpMin > hpMax)
                {
                    int swap = hpMin;
                    hpMin = hpMax;
                    hpMax = swap;
                }
                var entry = new EnemyEntry
                {
                    Node = body,
                    Id = Str(body, "id"),
                    NameKey = Str(body, "name_key"),
                    DescKey = Str(body, "desc_key"),
                    DefeatKey = Str(body, "defeat_bubble_key"),
                    Faction = Str(body, "faction"),
                    HpMin = hpMin,
                    HpMax = hpMax,
                    MaxHp = hpMax,
                };
                if (entry.NameKey.Length == 0) entry.NameKey = "enemy." + entry.Id + ".name";
                if (entry.DefeatKey.Length == 0) entry.DefeatKey = "enemy." + entry.Id + ".defeat";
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
                            IntentNameKey = Str(it, "intent_name_key"),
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
            string key = StrEqual(field, "desc") ? enemy.DescKey
                : StrEqual(field, "defeat") ? enemy.DefeatKey
                : enemy.NameKey;
            if (string.IsNullOrEmpty(key)) return "这名敌人没有配 " + field + " 的文案 key";
            if ((StrEqual(field, "name") || StrEqual(field, "defeat"))
                && (text ?? "").Trim().Length == 0) return "中文名 / 失败台词不能为空";
            return WriteEntityText(key, text);
        }

        /// <summary>
        /// 改敌人本体的血量区间（hp_min ~ hp_max）。
        /// 自动校验：两端都 ≥ 1、都是整数；写反了自动对调，绝不把非法区间写进 JSON。
        /// </summary>
        public string SetEnemyHpRange(string enemyId, string minText, string maxText)
        {
            EnemyEntry enemy = EnemyById(enemyId);
            if (enemy == null) return "找不到敌人：" + enemyId;
            if (!TryParseInt(minText, out int min)) return "血量下限不是整数：" + minText;
            if (!TryParseInt(maxText, out int max)) return "血量上限不是整数：" + maxText;
            if (min < 1) return "血量下限必须 ≥ 1（当前 " + min + "）";
            if (max < 1) return "血量上限必须 ≥ 1（当前 " + max + "）";
            if (min > max)
            {
                int swap = min;
                min = max;
                max = swap;
            }
            enemy.Node.Set("hp_min", JNode.NewNumber(min.ToString(CultureInfo.InvariantCulture)));
            enemy.Node.Set("hp_max", JNode.NewNumber(max.ToString(CultureInfo.InvariantCulture)));
            enemy.HpMin = min;
            enemy.HpMax = max;
            enemy.MaxHp = max;
            MarkEnemiesDirty();
            return null;
        }

        /// <summary>兼容旧自检：把区间收成固定血量。</summary>
        public string SetEnemyHp(string enemyId, string text)
        {
            return SetEnemyHpRange(enemyId, text, text);
        }

        private static bool TryParseInt(string raw, out int value)
        {
            value = 0;
            string s = (raw ?? "").Trim();
            if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) return false;
            if (Math.Abs(d - Math.Round(d)) > 1e-9) return false;
            value = (int)Math.Round(d);
            return true;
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

        /// <summary>改意图的专有名字 / 气泡台词 / 悬停行动文案（都写 ui.csv）。</summary>
        public string SetIntentText(string enemyId, int index, string which, string text)
        {
            IntentEntry intent = IntentAt(EnemyById(enemyId), index);
            if (intent == null) return "找不到这条意图";
            string key = StrEqual(which, "name") ? intent.IntentNameKey
                : StrEqual(which, "action") ? intent.ActionKey
                : intent.BubbleKey;
            if (string.IsNullOrEmpty(key)) return "这条意图没有配 " + which + " 的文案 key";
            if (StrEqual(which, "name") && (text ?? "").Trim().Length == 0) return "意图名称不能为空";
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
                if (!AllStatusIds().Contains(val)) return "没注册过的状态：" + val;
                item.Set("status_id", JNode.NewString(val));
                // 负面只能给玩家、强化只能给自己人：切状态时顺手把目标改到合法一侧，
                // 避免制作人配出「给敌军上虚弱」这种 --check 必红的组合。
                bool debuff = StatusIsDebuff(val);
                item.Set("target", JNode.NewString(debuff ? "player_army" : "enemy_army"));
                if (debuff) item.Set("scope", JNode.NewString("this_round"));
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
            string nameKey = "enemy." + enemyId + ".intent." + id;
            string bubbleKey = "enemy." + enemyId + ".bubble." + id;
            string actionKey = "enemy." + enemyId + ".action." + id;
            obj.Set("intent_name_key", JNode.NewString(nameKey));
            obj.Set("bubble_text_key", JNode.NewString(bubbleKey));
            obj.Set("action_desc_key", JNode.NewString(actionKey));
            obj.Set("count_bonus_per_round", JNode.NewNumber("0.0"));
            pool.Items.Add(obj);

            // 3) 三套默认文案（名字 / 无数字气泡 / 带变量的行动）
            EnsureDefaultText(nameKey, "新招", "New Move", "敌人意图专有名字（新意图）");
            EnsureDefaultText(bubbleKey, "敌军阵中传来一阵躁动。", "A stir runs through the enemy ranks.",
                "敌人意图气泡（新意图）");
            EnsureDefaultText(actionKey,
                soldiers.Count > 0 ? "派出 {count} 名{unit_name}。" : "按兵不动。",
                soldiers.Count > 0 ? "Sends {count} {unit_name}." : "Holds position.",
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
            vars["intent_name"] = EntityText(intent.IntentNameKey);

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
            // BATON_12：黏液意图没有出兵载荷，{count} 读"塞进弃牌堆的张数"。
            JNode injects = node.Get("add_cards_to_discard");
            if (injects != null && injects.IsArray && injects.Items.Count > 0)
            {
                int total = 0;
                foreach (JNode inj in injects.Items)
                    if (inj != null && inj.Get("count") != null) total += inj.Get("count").AsInt(0);
                if (!vars.ContainsKey("count")) vars["count"] = total.ToString(CultureInfo.InvariantCulture);
                vars["card_count"] = total.ToString(CultureInfo.InvariantCulture);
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

        /// <summary>status_effects.json 里已启用的全部状态 id（含旧版战斗简标）。</summary>
        public List<string> AllStatusIds()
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

        /// <summary>
        /// 新 Buff/Debuff（family=sts）的 id，按设计顺序排：
        /// 力量 / 敏捷 / 六对称状态（愤怒·坚硬·狂怒 / 胆怯·脆弱·虚弱）
        /// / 失去力量 / 失去敏捷 / 下回合四种。
        /// 意图「施加状态」下拉只列这一份；旧版战斗简标不进意图池。
        /// </summary>
        public List<string> StsStatusIds()
        {
            string[] preferred =
            {
                "strength", "dexterity",
                "anger", "sturdy", "frenzy", "timid", "fragile", "weak",
                "lose_strength", "lose_dexterity",
                "next_turn_gain_strength", "next_turn_gain_dexterity",
                "next_turn_lose_strength", "next_turn_lose_dexterity",
            };
            var available = new List<string>();
            JNode table = Statuses == null ? null : Statuses.Get("statuses");
            if (table != null && table.IsArray)
            {
                foreach (JNode s in table.Items)
                {
                    if (s == null || !s.IsObject) continue;
                    JNode enabledNode = s.Get("enabled");
                    if (enabledNode != null && !enabledNode.AsBool(true)) continue;
                    if (Str(s, "family") != "sts") continue;
                    string id = Str(s, "id");
                    if (id.Length > 0) available.Add(id);
                }
            }
            var list = new List<string>();
            foreach (string id in preferred)
                if (available.Contains(id)) list.Add(id);
            foreach (string id in available)
                if (!list.Contains(id)) list.Add(id);
            return list;
        }

        /// <summary>兼容旧调用：意图状态下拉 = 新 Buff/Debuff 12 种。</summary>
        public List<string> StatusIds() => StsStatusIds();

        /// <summary>某个状态是不是负面（读 status_effects.json 的 is_debuff）。</summary>
        public bool StatusIsDebuff(string id)
        {
            JNode table = Statuses == null ? null : Statuses.Get("statuses");
            if (table == null || !table.IsArray) return false;
            foreach (JNode s in table.Items)
            {
                if (s == null || !s.IsObject || Str(s, "id") != id) continue;
                JNode d = s.Get("is_debuff");
                return d != null && d.AsBool(false);
            }
            return false;
        }

        /// <summary>状态下拉的中文显示：基础名 + 一句效果提示（六对称状态全部标注百分比）。</summary>
        public string StatusDisplayName(string id)
        {
            string name = StatusName(id);
            switch (id)
            {
                case "anger": return name + "（攻击 +30%）";
                case "sturdy": return name + "（护甲 +30%）";
                case "frenzy": return name + "（攻速 +60%）";
                case "timid": return name + "（攻击 -25%）";
                case "fragile": return name + "（护甲 -25%）";
                case "weak": return name + "（攻速 -50%）";
                default: return name;
            }
        }

        /// <summary>任何单位的 id（策略「额外出兵」下拉；塔也在内，泛化不写死）。</summary>
        public List<string> UnitIdsAll()
        {
            var list = new List<string>();
            JNode units = ArrayOf(Units, "units");
            if (units == null) return list;
            foreach (JNode u in units.Items)
            {
                if (u == null || !u.IsObject) continue;
                string id = Str(u, "id");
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
            // ⑤ 格子加成（数据驱动：被动策略的 bonus_spawn_count 层）
            foreach (AuraNeed aura in AuraNeeds())
                list.Add(Need("aura", aura.Id, aura.NameKey, aura.DescKey, "", aura.Usage, "auras", "格子加成"));
            // ⑥ 单位状态（新 StS 12 种 + 旧版战斗简标，全部列出）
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
                    bool sts = Str(s, "family") == "sts";
                    string tag = sts ? (debuff ? "负面状态" : "强化状态") : "旧版战斗简标";
                    list.Add(Need("status", id, nameKey, "status." + id + ".desc", "",
                        (debuff ? "负面状态" : "强化状态") + "：徽章名 + 极简说明", "auras", tag));
                }
            }
            // ⑦ 核心词条（卡面顶饰 / 卡牌类型）
            list.Add(Need("keyword", "strategy", "card.badge.strategy", "card.badge.strategy.desc", "",
                "策略牌：卡面类型徽章悬停说明", "auras", "核心词条"));
            list.Add(Need("keyword", "exhaust", "card.badge.exhaust", "card.badge.exhaust.desc", "",
                "废除：卡面顶饰名 + 说明", "auras", "核心词条"));
            list.Add(Need("keyword", "power", "card.badge.power", "card.badge.power.desc", "",
                "永久：卡面顶饰名 + 说明", "auras", "核心词条"));
            list.Add(Need("keyword", "free", "card.badge.free", "card.badge.free.desc", "",
                "免费：卡面角标名 + 说明", "auras", "核心词条"));
            // ⑧ 敌人 + 意图
            foreach (EnemyEntry e in EnemyEntries)
            {
                list.Add(Need("enemy", e.Id, e.NameKey, e.DescKey, "",
                    "敌人名 + 敌人悬停说明", "enemies"));
                list.Add(Need("enemy_defeat", e.Id, e.DefeatKey, "", "",
                    "头像裂开时的失败台词（1 句，禁数字）", "enemies"));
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
                if (need.DescKey.Length > 0 || need.Group != "enemy_defeat")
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
            string usage, string page, string tag = "")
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
                Tag = tag ?? "",
            };
        }

        /// <summary>
        /// 格子加成：BATON_9 起不再有独立系统，而是建筑**被动策略**的产物。
        /// 这里把被动策略产出的格子层（粮食给养）列出来，保证文案页能编辑它；
        /// 地面军团 / 箭术专精属于训练触发，不产生格子层，所以不进这一页。
        /// </summary>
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
                    foreach (string sid in StrList(b, "strategies"))
                    {
                        JNode entry = StrategyEntry(sid);
                        if (entry == null || Str(entry, "trigger_mode") != "passive") continue;
                        JNode effects = entry.Get("effects");
                        bool spawnCount = false;
                        if (effects != null && effects.IsArray)
                        {
                            foreach (JNode e in effects.Items)
                            {
                                if (e != null && e.IsObject && Str(e, "op") == "bonus_spawn_count") spawnCount = true;
                            }
                        }
                        // BATON_12：按星级的效果表（grain_supply 等）也要进「格子加成」清单。
                        JNode byStar = entry.Get("effects_by_star");
                        if (!spawnCount && byStar != null && byStar.IsArray)
                        {
                            foreach (JNode bucket in byStar.Items)
                            {
                                if (bucket == null || !bucket.IsArray) continue;
                                foreach (JNode e in bucket.Items)
                                {
                                    if (e != null && e.IsObject && Str(e, "op") == "bonus_spawn_count")
                                    {
                                        spawnCount = true;
                                        break;
                                    }
                                }
                                if (spawnCount) break;
                            }
                        }
                        if (!spawnCount) continue;
                        string layer = sid == "grain_supply" ? "food" : sid;
                        string where = "建筑「" + EntityText("building." + bid) + "」的被动策略：" + StrategyName(sid);
                        string prev;
                        seen[layer] = seen.TryGetValue(layer, out prev) && prev.Length > 0 ? prev + " / " + where : where;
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
            obj.Set("trigger_mode", JNode.NewString("active"));
            obj.Set("target_scope", JNode.NewString("self"));
            var cats = JNode.NewArray();
            cats.Items.Add(JNode.NewString("strategy"));
            obj.Set("card_types", cats);
            obj.Set("effects", JNode.NewArray());
            entries.Items.Add(obj);
            EnsureDefaultText("strategy." + id, "新策略", "New Strategy", "策略名（新增）");
            EnsureDefaultText("strategy." + id + ".desc",
                "本格可发动对应策略牌。",
                "Accepts the matching strategy cards.",
                "策略极简机制说明（新增）");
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
                    if (b != null && b.IsObject && StrList(b, "strategies").Contains(id))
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
