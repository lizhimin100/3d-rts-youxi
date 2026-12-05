#if TOOLS
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using WarIsland.Model.Text;

namespace WarIsland.EditorStudio
{
    /// <summary>数值单元格的类型（决定编辑控件与守卫）。</summary>
    public enum CellType
    {
        Readonly,
        Integer,
        Float,
        Bool,
        /// <summary>斜杠分隔的数值数组，例如 units.json 的 pop_weight "1/2/4"。</summary>
        NumArray,
        /// <summary>
        /// 文案单元格（2026-12-04 BATON_03B）：读写 `Content/i18n/ui.csv` 的 zh 列。
        /// 列自己不存字段 —— `TextKey` 决定它落在哪一行（例如 `card.attack_infantry`）。
        /// </summary>
        Text,
        /// <summary>枚举单元格：只允许 <see cref="TableColumn.Options"/> 里的值，写错直接拒绝。</summary>
        Enum,
    }

    /// <summary>一列的定义：怎么读、怎么写、合法区间。</summary>
    public sealed class TableColumn
    {
        public string Id = "";
        public string Label = "";
        public string Hint = "";
        public CellType Type = CellType.Readonly;
        public double Min = double.MinValue;
        public double Max = double.MaxValue;
        public float Width = 96f;

        /// <summary>枚举列的候选值（严格白名单，不许自由输入）。</summary>
        public List<string> Options = new List<string>();

        /// <summary>枚举列的**动态**候选值（地块策略要实时读 planning.json 的注册表）。</summary>
        public Func<List<string>> DynamicOptions;

        /// <summary>文案列的 ui.csv key（<c>{0}</c> = 行的实体 id；不含后缀时直接是名字行）。</summary>
        public Func<SheetRow, string> TextKey;

        /// <summary>文案列是否多行（行编辑器用 TextEdit，否则 LineEdit）。</summary>
        public bool Multiline;

        /// <summary>这一列写进哪个文档（空 = 表自己的 DocId；文案列写 "csv"）。</summary>
        public string WriteDoc = "";

        /// <summary>读单元格的显示文本（只读列也用它）。</summary>
        public Func<SheetRow, string> Read;

        /// <summary>写单元格；返回 null 表示成功，返回字符串表示拒绝的原因。</summary>
        public Func<SheetRow, string, string> Write;

        /// <summary>枚举列当前可选项（动态优先）。</summary>
        public List<string> OptionList()
        {
            if (DynamicOptions != null)
            {
                List<string> dyn = DynamicOptions();
                if (dyn != null) return dyn;
            }
            return Options;
        }
    }

    /// <summary>一张表里的一行（敌人意图行的 Node 是意图，Owner 是敌人本体）。</summary>
    public sealed class SheetRow
    {
        public JNode Node;
        public JNode Owner;
        public int Index;
        public int IntentIndex = -1;
        public string Id = "";
        public string RefName = "";
        public string Tag = "";
        public string EnemyId = "";

        public string Cell(TableColumn col)
        {
            if (col == null || col.Read == null) return "";
            return col.Read(this) ?? "";
        }
    }

    /// <summary>一张数值表。</summary>
    public sealed class Sheet
    {
        public string Id = "";
        public string Title = "";
        public string Subtitle = "";
        public string DocId = "";
        public List<TableColumn> Columns = new List<TableColumn>();
        public List<SheetRow> Rows = new List<SheetRow>();
    }

    /// <summary>文案行（ui.csv 的一行 + 归属分组 + 关联实体）。</summary>
    public sealed class TextRowInfo
    {
        public int RecordIndex;
        public string Key = "";
        public string Group = "general";
        public string EntityKind = "";
        public string EntityId = "";
        public string Label = "";
        public string Note = "";
        public string Zh = "";
        public string En = "";
    }

    /// <summary>一条文案的实时预览结果。</summary>
    public sealed class PreviewResult
    {
        public string Key = "";
        public string Text = "";
        public List<string> Unknown = new List<string>();
        public List<string> Used = new List<string>();
        public bool RuntimeVars;
        public string Error = "";
    }

    /// <summary>
    /// 数据工作台的**唯一数据层**：加载 / 内存修补 / 校验 / 无损写回。
    ///
    /// 铁律：
    ///   · 只改"被点的那一个字段"，其余字段（triggers / effects / model_path / axis_mask / tags / lifecycle …）原样保留；
    ///   · 写盘统一 2 空格缩进 + LF + UTF-8 原样中文；
    ///   · CSV 只重写被编辑过的行，表头/列序/行序/行尾风格一律不动；
    ///   · 任何非法数值（hp&lt;1 / atk&lt;0 / armor&lt;0 / cost&lt;0）都不许落盘。
    /// </summary>
    public sealed class StudioModel
    {
        public static readonly string[] JsonDocs = { "units", "planning", "enemies" };

        private readonly Dictionary<string, string> _docPath = new Dictionary<string, string>();
        private readonly Dictionary<string, string> _docText = new Dictionary<string, string>();
        private readonly Dictionary<string, string> _docError = new Dictionary<string, string>();
        private readonly HashSet<string> _dirty = new HashSet<string>();

        public string RootDir = "";
        public JNode Units;
        public JNode Planning;
        public JNode Enemies;
        public CsvDoc Csv;

        /// <summary>任何一次被接受的编辑都会 +1（UI 用它判断"要不要重算预览"）。</summary>
        public int Revision;

        public string LoadError = "";
        public int LoadWarnings;

        public readonly List<Sheet> Sheets = new List<Sheet>();
        public readonly List<TextRowInfo> TextRows = new List<TextRowInfo>();

        public static readonly string[][] TextGroups =
        {
            new[] { "card", "卡牌说明", "Card Descriptions" },
            new[] { "building", "建筑悬停提示", "Building Tooltips" },
            new[] { "unit", "单位信息", "Unit Texts" },
            new[] { "enemy", "敌人与意图提示", "Enemy & Intent Tooltips" },
            new[] { "general", "通用界面文案", "General UI Texts" },
        };

        public StudioModel()
        {
            RootDir = GuessRoot();
        }

        private static string GuessRoot()
        {
            try
            {
                string p = Godot.ProjectSettings.GlobalizePath("res://");
                if (!string.IsNullOrEmpty(p)) return p.TrimEnd('/', '\\');
            }
            catch (Exception)
            {
                // 非 Godot 进程（单元测试）走当前目录
            }
            return Directory.GetCurrentDirectory();
        }

        public string FilePath(string docId)
        {
            switch (docId)
            {
                case "units": return Path.Combine(RootDir, "Content", "data", "units.json");
                case "planning": return Path.Combine(RootDir, "Content", "data", "planning.json");
                case "enemies": return Path.Combine(RootDir, "Content", "data", "enemies.json");
                case "csv": return Path.Combine(RootDir, "Content", "i18n", "ui.csv");
                default: return Path.Combine(RootDir, "Content", "data", docId + ".json");
            }
        }

        // ===================================================================
        // 读
        // ===================================================================
        public bool LoadAll()
        {
            LoadError = "";
            LoadWarnings = 0;
            _dirty.Clear();
            _docText.Clear();
            Units = LoadJson("units");
            Planning = LoadJson("planning");
            Enemies = LoadJson("enemies");
            Csv = LoadCsv();
            if (Units == null || Planning == null || Enemies == null || Csv == null)
            {
                if (LoadError.Length == 0) LoadError = "加载失败";
                Sheets.Clear();
                return false;
            }
            // 2026-12-05：建表**原子化**。任何一张表抛异常都只让整次加载失败并写明是哪张表，
            // 绝不把 Sheets 清成空表再让 UI 去逐页签报"数值表不存在：units/buildings/…"。
            if (!RebuildSheetsAtomic()) return false;
            try
            {
                RebuildTextRows();
            }
            catch (Exception ex)
            {
                LoadError = "文案分组构建异常：" + ex.GetType().Name + "：" + ex.Message;
                Sheets.Clear();
                return false;
            }
            Revision++;
            return true;
        }

        private JNode LoadJson(string docId)
        {
            string path = FilePath(docId);
            if (!File.Exists(path))
            {
                LoadError = "找不到 " + path;
                return null;
            }
            string text = File.ReadAllText(path, new UTF8Encoding(false));
            _docText[docId] = text;
            string error;
            JNode root = JsonDom.Parse(text, out error);
            if (root == null)
            {
                LoadError = Path.GetFileName(path) + " 解析失败：" + error;
                _docError[docId] = error;
                return null;
            }
            _docError[docId] = "";
            return root;
        }

        private CsvDoc LoadCsv()
        {
            string path = FilePath("csv");
            if (!File.Exists(path))
            {
                LoadError = "找不到 " + path;
                return null;
            }
            string text = File.ReadAllText(path, new UTF8Encoding(false));
            _docText["csv"] = text;
            CsvDoc doc = CsvDoc.Parse(text);
            if (doc.Records.Count == 0 && doc.Header.Count == 0)
            {
                LoadError = "ui.csv 解析失败：" + doc.ParseError;
                return null;
            }
            if (doc.Column("zh") < 0 || doc.Column("en") < 0 || doc.Column("key") < 0)
            {
                LoadError = "ui.csv 表头必须包含 key,zh,en";
                return null;
            }
            return doc;
        }

        public bool IsDirty(string docId) => _dirty.Contains(docId);

        public bool Dirty => _dirty.Count > 0;

        public IEnumerable<string> DirtyDocs => _dirty;

        // ===================================================================
        // 数值表定义
        // ===================================================================
        private void RebuildSheets()
        {
            RebuildSheetsAtomic();
        }

        /// <summary>
        /// 四张表全部建成功才替换 <see cref="Sheets"/>；任何一张失败 → 保留旧表（或空表）并把
        /// 具体表名写进 <see cref="LoadError"/>。这样"某张表挂了"永远不会伪装成"四张表都不存在"。
        /// </summary>
        private bool RebuildSheetsAtomic()
        {
            var built = new List<Sheet>();
            foreach (string id in new[] { "cards", "units", "buildings", "enemies" })
            {
                Sheet sheet;
                try
                {
                    sheet = id switch
                    {
                        "cards" => BuildCards(),
                        "units" => BuildUnits(),
                        "buildings" => BuildBuildings(),
                        _ => BuildEnemies(),
                    };
                }
                catch (Exception ex)
                {
                    LoadError = "数值表构建异常：" + id + " → " + ex.GetType().Name + "：" + ex.Message;
                    Sheets.Clear();
                    return false;
                }
                if (sheet == null || string.IsNullOrEmpty(sheet.Id))
                {
                    LoadError = "数值表构建失败：" + id + " 返回空表";
                    Sheets.Clear();
                    return false;
                }
                built.Add(sheet);
            }
            Sheets.Clear();
            Sheets.AddRange(built);
            return true;
        }

        public Sheet SheetById(string id)
        {
            foreach (Sheet s in Sheets)
            {
                if (s.Id == id) return s;
            }
            return null;
        }

        private JNode ArrayOf(JNode root, string key)
        {
            JNode arr = root == null ? null : root.Get(key);
            return arr != null && arr.IsArray ? arr : null;
        }

        private static TableColumn ReadonlyCol(string id, string label, float width, Func<SheetRow, string> read)
        {
            return new TableColumn
            {
                Id = id,
                Label = label,
                Type = CellType.Readonly,
                Width = width,
                Read = read,
                Write = (row, text) => "只读列不可编辑",
            };
        }

        /// <summary>卡牌类型的唯一枚举（BATON_03A 冻结；工作台只许在这三个里选）。</summary>
        public static readonly string[] CardTypes = { "strategy", "build", "general" };

        /// <summary>阵型层级的唯一枚举（近战 → 远程 → 塔 → 攻城）。</summary>
        public static readonly string[] FormationTiers = { "melee", "ranged", "tower", "siege" };

        /// <summary>地块策略下拉里的"无"（只提供空间光环的建筑，例如农场）。</summary>
        public const string TileStrategyNone = "none";

        private Sheet BuildCards()
        {
            var sheet = new Sheet
            {
                Id = "cards",
                Title = "卡牌数值",
                Subtitle = "planning.json / cards + ui.csv（名称）",
                DocId = "planning",
            };
            sheet.Columns.Add(ReadonlyCol("id", "id", 168f, r => r.Id));
            sheet.Columns.Add(NameCol("name", "名称 (ui.csv)", 132f, "card"));
            sheet.Columns.Add(EnumCol("card_type", "card_type", 108f,
                () => new List<string>(CardTypes),
                r => r.Node.Get("card_type") != null ? r.Node.Get("card_type").AsString() : "",
                (r, v) => WriteEnum(r.Node, "card_type", v, CardTypes)));
            sheet.Columns.Add(IntCol("cost", "cost_cp", 88f, 0, CpCap,
                r => Num(r.Node, "cost_cp"),
                (r, v) => WriteNum(r.Node, "cost_cp", v)));
            sheet.Columns.Add(new TableColumn
            {
                Id = "spawn",
                Label = "spawn_count",
                Hint = "每格产出人数（读 spawn_entries[0].count）；建造/通用卡没有这个字段",
                Type = CellType.Integer,
                Min = 0,
                Width = 118f,
                Read = r => SpawnCountText(r.Node),
                Write = (r, v) => WriteSpawnCount(r.Node, v),
            });
            sheet.Columns.Add(IntCol("count", "count (牌堆份数)", 118f, 0, double.MaxValue,
                r => Num(r.Node, "count"),
                (r, v) => WriteNum(r.Node, "count", v)));
            sheet.Columns.Add(ReadonlyCol("lifecycle", "lifecycle", 96f,
                r => r.Node.Get("lifecycle") != null ? r.Node.Get("lifecycle").AsString() : "—"));

            JNode cards = ArrayOf(Planning, "cards");
            if (cards != null)
            {
                for (int i = 0; i < cards.Items.Count; i++)
                {
                    JNode node = cards.Items[i];
                    if (node == null || !node.IsObject) continue;
                    string id = node.Get("id") != null ? node.Get("id").AsString() : "card_" + i;
                    sheet.Rows.Add(new SheetRow
                    {
                        Node = node,
                        Owner = node,
                        Index = i,
                        Id = id,
                        RefName = ReferenceName(node, "card." + id),
                        Tag = node.Get("card_type") != null ? node.Get("card_type").AsString() : "",
                    });
                }
            }
            return sheet;
        }

        private Sheet BuildUnits()
        {
            var sheet = new Sheet
            {
                Id = "units",
                Title = "单位与防御塔",
                Subtitle = "units.json / units（含 is_tower 的塔）+ ui.csv（名称 / 说明）",
                DocId = "units",
            };
            sheet.Columns.Add(ReadonlyCol("id", "id", 168f, r => r.Id));
            sheet.Columns.Add(NameCol("name", "名称 (ui.csv)", 124f, "unit"));
            sheet.Columns.Add(UnitStatCol("hp", "hp", 72f, 1, r => "hp"));
            sheet.Columns.Add(UnitStatCol("atk", "atk", 72f, 0, r => "attack_damage"));
            sheet.Columns.Add(UnitStatCol("armor", "armor", 76f, 0, r => "armor"));
            sheet.Columns.Add(FloatCol("range", "range", 82f, 0, double.MaxValue,
                r => Num(r.Node, "attack_range"),
                (r, v) => WriteNum(r.Node, "attack_range", v)));
            sheet.Columns.Add(FloatCol("speed", "move_speed", 92f, 0, double.MaxValue,
                r => Num(r.Node, "move_speed"),
                (r, v) => WriteNum(r.Node, "move_speed", v)));
            sheet.Columns.Add(FloatCol("interval", "attack_cd", 86f, 0.05, double.MaxValue,
                r => Num(r.Node, "attack_cooldown"),
                (r, v) => WriteNum(r.Node, "attack_cooldown", v)));
            sheet.Columns.Add(new TableColumn
            {
                Id = "pop",
                Label = "pop_weight",
                Hint = "三个星级的入口权重，斜杠分隔：1/2/4（塔全 0）",
                Type = CellType.NumArray,
                Min = 0,
                Width = 108f,
                Read = r => NumArrayText(r.Node, "pop_weight"),
                Write = (r, text) => WriteNumArray(r.Node, "pop_weight", text, 3),
            });
            sheet.Columns.Add(EnumCol("tier", "formation_tier", 106f,
                () => new List<string>(FormationTiers),
                r => r.Node.Get("formation_tier") != null ? r.Node.Get("formation_tier").AsString() : "",
                (r, v) => WriteEnum(r.Node, "formation_tier", v, FormationTiers)));
            sheet.Columns.Add(new TableColumn
            {
                Id = "tower",
                Label = "is_tower",
                Hint = "勾上 = 塔：自动同步 static=true / move_speed=0 / pop_weight 全 0",
                Type = CellType.Bool,
                Width = 84f,
                Read = r => (BoolOf(r.Node, "is_tower") || BoolOf(r.Node, "static")) ? "1" : "0",
                Write = (r, text) => WriteTower(r.Node, text == "1"),
            });
            sheet.Columns.Add(new TableColumn
            {
                Id = "footprint",
                Label = "占地半径",
                Hint = "游戏数值（42 = 0.63 米）：防御塔的近战停火线按它外扩、塔与塔的间距也按它留缝；兵种留空或 0",
                Type = CellType.Float,
                Min = 0,
                Max = 200,
                Width = 104f,
                Read = r => Num(r.Node, "footprint_radius"),
                Write = (r, v) => WriteNum(r.Node, "footprint_radius", v),
            });
            sheet.Columns.Add(DescCol("desc", "说明 (ui.csv)", 260f, "unit", ".desc"));
            // 名称列已经读 ui.csv（= 以前"参考名"的位置），不再重复一列。

            JNode units = ArrayOf(Units, "units");
            if (units != null)
            {
                for (int i = 0; i < units.Items.Count; i++)
                {
                    JNode node = units.Items[i];
                    if (node == null || !node.IsObject) continue;
                    string id = node.Get("id") != null ? node.Get("id").AsString() : "unit_" + i;
                    sheet.Rows.Add(new SheetRow
                    {
                        Node = node,
                        Owner = node,
                        Index = i,
                        Id = id,
                        RefName = ReferenceName(node, "unit." + id),
                        Tag = node.Get("faction") != null ? node.Get("faction").AsString() : "",
                    });
                }
            }
            return sheet;
        }

        private Sheet BuildBuildings()
        {
            var sheet = new Sheet
            {
                Id = "buildings",
                Title = "建筑（棋盘）",
                Subtitle = "planning.json / buildings + ui.csv（名称 / 悬停说明）",
                DocId = "planning",
            };
            // 2026-12-04 BATON_04：**棋盘建筑没有 hp**（只有战场上的 is_tower 塔有血），
            // 所以这里彻底移除 hp / armor 两列 —— 生产者不再被一个改不动的数字误导。
            sheet.Columns.Add(ReadonlyCol("id", "id", 168f, r => r.Id));
            sheet.Columns.Add(NameCol("name", "名称 (ui.csv)", 124f, "building"));
            sheet.Columns.Add(EnumCol("strategy", "tile_strategy", 150f,
                TileStrategyOptions,
                r => r.Node.Get("tile_strategy") != null ? r.Node.Get("tile_strategy").AsString() : TileStrategyNone,
                (r, v) => WriteTileStrategy(r.Node, v)));
            sheet.Columns.Add(AuraCol("units_add", "aura: units_add", 126f, "units_add"));
            sheet.Columns.Add(AuraCol("range_add", "aura: range_add", 126f, "range_add"));
            sheet.Columns.Add(DescCol("desc", "悬停说明 (ui.csv)", 300f, "building", ".tip"));
            sheet.Columns.Add(ReadonlyCol("kind", "kind", 96f,
                r => r.Node.Get("kind") != null ? r.Node.Get("kind").AsString() : ""));

            JNode list = ArrayOf(Planning, "buildings");
            if (list != null)
            {
                for (int i = 0; i < list.Items.Count; i++)
                {
                    JNode node = list.Items[i];
                    if (node == null || !node.IsObject) continue;
                    string id = node.Get("id") != null ? node.Get("id").AsString() : "building_" + i;
                    sheet.Rows.Add(new SheetRow
                    {
                        Node = node,
                        Owner = node,
                        Index = i,
                        Id = id,
                        RefName = ReferenceName(node, "building." + id),
                        Tag = node.Get("kind") != null ? node.Get("kind").AsString() : "",
                    });
                }
            }
            return sheet;
        }

        /// <summary>planning.json 的 CP 上限（卡牌 cost 的硬上界）。</summary>
        public int CpCap
        {
            get
            {
                JNode cp = Planning == null ? null : Planning.Get("cp");
                if (cp == null) return 3;
                JNode cap = cp.Get("cap");
                if (cap == null) return 3;
                int v = cap.AsInt(3);
                return v > 0 ? v : 3;
            }
        }

        /// <summary>注册过的地块策略 id（+ 显式 "none"）。下拉与写入校验共用这一份。</summary>
        public List<string> TileStrategyOptions()
        {
            var list = new List<string> { TileStrategyNone };
            JNode table = Planning == null ? null : Planning.Get("tile_strategies");
            JNode entries = table == null ? null : table.Get("entries");
            if (entries != null && entries.IsArray)
            {
                foreach (JNode e in entries.Items)
                {
                    if (e == null || !e.IsObject) continue;
                    JNode id = e.Get("id");
                    if (id != null && id.AsString().Length > 0) list.Add(id.AsString());
                }
            }
            return list;
        }

        // ===================================================================
        // 列工厂（BATON_03B / 04：名称 / 说明 / 枚举 / 单位数值 + 星级同步）
        // ===================================================================
        /// <summary>名称列：直接读写 ui.csv 的 `<c>{kind}.{id}</c>`（中文列）。</summary>
        private TableColumn NameCol(string id, string label, float width, string kind)
        {
            return new TableColumn
            {
                Id = id,
                Label = label,
                Hint = "写 Content/i18n/ui.csv 的 " + kind + ".<id>（zh 列）；没有这行会自动补",
                Type = CellType.Text,
                Width = width,
                WriteDoc = "csv",
                TextKey = r => kind + "." + r.Id,
                Read = r => EntityText(kind + "." + r.Id),
                Write = (r, text) => WriteEntityText(kind + "." + r.Id, text),
            };
        }

        /// <summary>说明列：ui.csv 的 `<c>{kind}.{id}{suffix}</c>`（多行）。</summary>
        private TableColumn DescCol(string id, string label, float width, string kind, string suffix)
        {
            return new TableColumn
            {
                Id = id,
                Label = label,
                Hint = "写 Content/i18n/ui.csv 的 " + kind + ".<id>" + suffix + "（可写 {hp} / {atk} 变量）",
                Type = CellType.Text,
                Width = width,
                Multiline = true,
                WriteDoc = "csv",
                TextKey = r => kind + "." + r.Id + suffix,
                Read = r => EntityText(kind + "." + r.Id + suffix),
                Write = (r, text) => WriteEntityText(kind + "." + r.Id + suffix, text),
            };
        }

        /// <summary>枚举列：只允许白名单里的值（下拉的候选项与写入校验共用一份）。</summary>
        private TableColumn EnumCol(string id, string label, float width,
            Func<List<string>> options, Func<SheetRow, string> read,
            Func<SheetRow, string, string> write)
        {
            return new TableColumn
            {
                Id = id,
                Label = label,
                Hint = "只允许下拉里的值：" + string.Join(" / ", options()),
                Type = CellType.Enum,
                Width = width,
                DynamicOptions = options,
                Read = read,
                Write = write,
            };
        }

        /// <summary>单位基础数值列：写盘时自动同步 planning.json 的 star_tiers 字面档位表。</summary>
        private TableColumn UnitStatCol(string id, string label, float width, double min,
            Func<SheetRow, string> field)
        {
            return new TableColumn
            {
                Id = id,
                Label = label,
                Hint = "改这一格会自动重算 star_tiers 的 ★1/★2/★3 档位（round(基础 × 倍率)）",
                Type = id == "armor" ? CellType.Float : CellType.Integer,
                Min = min,
                Width = width,
                Read = r => Num(r.Node, field(r)),
                Write = (r, text) => WriteUnitStat(r, field(r), text),
            };
        }

        // ===================================================================
        // 文案读写（ui.csv）
        // ===================================================================
        /// <summary>读一条文案的中文列（没有这行返回空串，不抛错）。</summary>
        public string EntityText(string key)
        {
            if (Csv == null || string.IsNullOrEmpty(key)) return "";
            CsvRecord rec = Csv.Find(key);
            if (rec == null) return "";
            int zh = Csv.Column("zh");
            return zh >= 0 ? rec.Get(zh) : "";
        }

        /// <summary>
        /// 写一条文案的中文列；**没有这行就补一行**（zh/en 都给同一段文本，
        /// 保证落盘后 `--check` 的"两列齐全"不会红）。空文本不建新行。
        /// </summary>
        public string WriteEntityText(string key, string text)
        {
            if (Csv == null) return "ui.csv 未加载";
            if (string.IsNullOrEmpty(key)) return "内部错误：没有文案 key";
            string val = text ?? "";
            int zh = Csv.Column("zh");
            int en = Csv.Column("en");
            if (zh < 0 || en < 0) return "ui.csv 表头缺 zh/en 列";
            CsvRecord rec = Csv.Find(key);
            if (rec == null)
            {
                if (val.Trim().Length == 0) return null;
                rec = Csv.Ensure(key);
                rec.Set(zh, val);
                rec.Set(en, val);
                _dirty.Add("csv");
                Revision++;
                RebuildTextRows();
                return null;
            }
            rec.Set(zh, val);
            if (rec.Changed)
            {
                _dirty.Add("csv");
                Revision++;
            }
            TextRowInfo info = FindTextRow(key);
            if (info != null) info.Zh = val;
            return null;
        }

        /// <summary>枚举写入：值必须在白名单里，否则拒绝（杜绝手打 typo）。</summary>
        private static string WriteEnum(JNode node, string field, string text, string[] allowed)
        {
            if (node == null) return "内部错误：没有目标节点";
            string v = (text ?? "").Trim();
            bool ok = false;
            foreach (string a in allowed)
            {
                if (string.Equals(a, v, StringComparison.Ordinal)) { ok = true; break; }
            }
            if (!ok) return "只允许：" + string.Join(" / ", allowed) + "（收到 \"" + v + "\"）";
            node.Set(field, JNode.NewString(v));
            return null;
        }

        /// <summary>
        /// 地块策略：`none` = 删掉这个字段（只提供空间光环的建筑，例如农场）；
        /// 其它值必须是 planning.json 注册过的策略 id。
        /// </summary>
        private string WriteTileStrategy(JNode node, string text)
        {
            if (node == null) return "内部错误：没有目标节点";
            string v = (text ?? "").Trim();
            if (v.Length == 0) v = TileStrategyNone;
            if (string.Equals(v, TileStrategyNone, StringComparison.Ordinal))
            {
                node.Remove("tile_strategy");
                return null;
            }
            List<string> allowed = TileStrategyOptions();
            bool ok = false;
            foreach (string a in allowed)
            {
                if (string.Equals(a, v, StringComparison.Ordinal)) { ok = true; break; }
            }
            if (!ok) return "没注册过的地块策略：" + v + "（可选 " + string.Join(" / ", allowed) + "）";
            node.Set("tile_strategy", JNode.NewString(v));
            return null;
        }

        private static string SpawnCountText(JNode card)
        {
            JNode entries = card == null ? null : card.Get("spawn_entries");
            if (entries == null || !entries.IsArray || entries.Items.Count == 0) return "—";
            JNode first = entries.Items[0];
            if (first == null || !first.IsObject) return "—";
            return first.Get("count") == null ? "—" : Num(first, "count");
        }

        private static string WriteSpawnCount(JNode card, string text)
        {
            JNode entries = card == null ? null : card.Get("spawn_entries");
            if (entries == null || !entries.IsArray || entries.Items.Count == 0)
                return "这张卡没有 spawn_entries（建造/通用卡不产兵）";
            JNode first = entries.Items[0];
            if (first == null || !first.IsObject) return "spawn_entries[0] 不是对象";
            if (first.Get("count") == null) return "spawn_entries[0] 没有 count 字段";
            return WriteNum(first, "count", text);
        }

        // ===================================================================
        // 单位基础数值 + 星级档位自动同步（BATON_03B MODULE_2）
        // ===================================================================
        /// <summary>
        /// 改 hp / attack_damage / armor 时**顺手把 planning.json 的 star_tiers 字面表重算**，
        /// 保证 `--check` 的 <c>ValidateStarTiers</c> 永远不会因为策划改了一个基础值而红。
        ///
        /// 口径与 <c>PlanningConfig.ValidateStarTiers</c> 完全一致：
        ///   hp    = round(base × hp_mult[star])       （AwayFromZero）
        ///   atk   = round(base × atk_mult[star])      （本行有 attack_mult 就用本行）
        ///   armor = base + armor_add[star]
        /// 如果重算出来不再严格递增（例如 hp=1 会让 ★1/★2 都是 1），**拒绝这次编辑**并说明原因 ——
        /// 宁可让策划改大一点，也不许把一张"过不了校验"的表写进磁盘。
        /// </summary>
        private string WriteUnitStat(SheetRow row, string field, string text)
        {
            JNode node = row == null ? null : row.Node;
            if (node == null) return "内部错误：没有目标节点";
            string raw = (text ?? "").Trim();
            double v;
            if (!TryParseNumber(raw, out v)) return "不是合法数字：" + raw;
            if (string.Equals(field, "hp", StringComparison.Ordinal) && v < 1) return "hp 必须 ≥ 1";
            if (v < 0) return "不能为负：" + raw;

            double hp = string.Equals(field, "hp", StringComparison.Ordinal) ? v : NumOf(node, "hp");
            double atk = string.Equals(field, "attack_damage", StringComparison.Ordinal) ? v : NumOf(node, "attack_damage");
            double armor = string.Equals(field, "armor", StringComparison.Ordinal) ? v : NumOf(node, "armor");

            JNode tier = FindTierRow(row.Id);
            if (tier != null)
            {
                string why = CheckTierStrict(tier, hp, atk, armor);
                if (why != null) return why;
            }
            string err = WriteNum(node, field, raw);
            if (err != null) return err;
            if (tier != null)
            {
                ApplyTierRow(tier, hp, atk, armor);
                // 档位表在 planning.json 里：这一次编辑跨了两个文档，两个都要标记脏。
                _dirty.Add("planning");
            }
            return null;
        }

        private static double NumOf(JNode node, string field)
        {
            JNode v = node == null ? null : node.Get(field);
            if (v == null) return 0.0;
            double d;
            return double.TryParse(v.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : 0.0;
        }

        /// <summary>planning.json 的 star_tiers.tiers[] 里 unit_id == 该单位的那一行（没有返回 null）。</summary>
        private JNode FindTierRow(string unitId)
        {
            JNode tiers = Planning == null ? null : Planning.Get("star_tiers");
            JNode rows = tiers == null ? null : tiers.Get("tiers");
            if (rows == null || !rows.IsArray) return null;
            foreach (JNode r in rows.Items)
            {
                if (r == null || !r.IsObject) continue;
                JNode uid = r.Get("unit_id");
                if (uid != null && uid.AsString() == unitId) return r;
            }
            return null;
        }

        private double[] TierCurve(JNode starTiers, string key, double[] fallback)
        {
            JNode arr = starTiers == null ? null : starTiers.Get(key);
            var outv = new double[3];
            for (int i = 0; i < 3; i++)
            {
                double d = fallback[i];
                if (arr != null && arr.IsArray && i < arr.Items.Count)
                {
                    double parsed;
                    if (double.TryParse(arr.Items[i].Text, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
                        d = parsed;
                }
                outv[i] = d > 0.0 ? d : 1.0;
            }
            return outv;
        }

        private double[] TierArmorAdd(JNode starTiers)
        {
            var outv = new double[3];
            JNode arr = starTiers == null ? null : starTiers.Get("armor_add");
            for (int i = 0; i < 3; i++)
            {
                double d = 0.0;
                if (arr != null && arr.IsArray && i < arr.Items.Count)
                    double.TryParse(arr.Items[i].Text, NumberStyles.Float, CultureInfo.InvariantCulture, out d);
                outv[i] = d > 0.0 ? d : 0.0;
            }
            return outv;
        }

        /// <summary>按唯一公式算出三档（返回 hp[3] / atk[3] / armor[3]）。</summary>
        private void ComputeTiers(JNode tier, double hp, double atk, double armor,
            out int[] hpOut, out int[] atkOut, out double[] armorOut)
        {
            JNode starTiers = Planning == null ? null : Planning.Get("star_tiers");
            double[] hpMult = TierCurve(starTiers, "hp_mult", new[] { 1.0, 1.45, 2.0 });
            double[] atkMult = TierCurve(starTiers, "attack_mult", new[] { 1.0, 1.45, 2.0 });
            double[] armorAdd = TierArmorAdd(starTiers);
            // 本行专属攻击曲线（塔用它把 1 攻拉成 1/2/3）
            JNode rowAtk = tier == null ? null : tier.Get("attack_mult");
            if (rowAtk != null && rowAtk.IsArray)
            {
                for (int i = 0; i < 3 && i < rowAtk.Items.Count; i++)
                {
                    double d;
                    if (double.TryParse(rowAtk.Items[i].Text, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d > 0.0)
                        atkMult[i] = d;
                }
            }
            hpOut = new int[3];
            atkOut = new int[3];
            armorOut = new double[3];
            for (int i = 0; i < 3; i++)
            {
                hpOut[i] = (int)Math.Round(hp * hpMult[i], MidpointRounding.AwayFromZero);
                atkOut[i] = (int)Math.Round(atk * atkMult[i], MidpointRounding.AwayFromZero);
                armorOut[i] = armor + armorAdd[i];
            }
        }

        private string CheckTierStrict(JNode tier, double hp, double atk, double armor)
        {
            int[] hpOut, atkOut;
            double[] armorOut;
            ComputeTiers(tier, hp, atk, armor, out hpOut, out atkOut, out armorOut);
            if (!(hpOut[0] < hpOut[1] && hpOut[1] < hpOut[2]))
                return "基础 hp=" + hp + " 会让档位变成 " + hpOut[0] + "/" + hpOut[1] + "/" + hpOut[2]
                    + "（必须严格递增，请把 hp 调大一点）";
            if (!(atkOut[0] < atkOut[1] && atkOut[1] < atkOut[2]))
                return "基础 atk=" + atk + " 会让档位变成 " + atkOut[0] + "/" + atkOut[1] + "/" + atkOut[2]
                    + "（必须严格递增，请把 atk 调大一点）";
            if (armorOut[0] > armorOut[1] + 1e-9 || armorOut[1] > armorOut[2] + 1e-9)
                return "护甲档位会回退（" + armorOut[0] + "/" + armorOut[1] + "/" + armorOut[2] + "）";
            return null;
        }

        private void ApplyTierRow(JNode tier, double hp, double atk, double armor)
        {
            int[] hpOut, atkOut;
            double[] armorOut;
            ComputeTiers(tier, hp, atk, armor, out hpOut, out atkOut, out armorOut);
            SetIntArray(tier, "hp", hpOut);
            SetIntArray(tier, "attack", atkOut);
            SetDoubleArray(tier, "armor", armorOut);
        }

        private static void SetIntArray(JNode node, string key, int[] values)
        {
            JNode arr = node.Get(key);
            if (arr == null || !arr.IsArray)
            {
                arr = JNode.NewArray();
                node.Set(key, arr);
            }
            while (arr.Items.Count < values.Length) arr.Items.Add(JNode.NewNumber("0"));
            while (arr.Items.Count > values.Length) arr.Items.RemoveAt(arr.Items.Count - 1);
            for (int i = 0; i < values.Length; i++)
                arr.Items[i] = JNode.NewNumber(values[i].ToString(CultureInfo.InvariantCulture));
        }

        private static void SetDoubleArray(JNode node, string key, double[] values)
        {
            JNode arr = node.Get(key);
            if (arr == null || !arr.IsArray)
            {
                arr = JNode.NewArray();
                node.Set(key, arr);
            }
            while (arr.Items.Count < values.Length) arr.Items.Add(JNode.NewNumber("0.0"));
            while (arr.Items.Count > values.Length) arr.Items.RemoveAt(arr.Items.Count - 1);
            for (int i = 0; i < values.Length; i++)
            {
                // 护甲在 JSON 里统一保留一位小数（1.0 / 2.0），和现有表风格一致
                arr.Items[i] = JNode.NewNumber(values[i].ToString("0.0", CultureInfo.InvariantCulture));
            }
        }

        private TableColumn AuraCol(string id, string label, float width, string field)
        {
            return new TableColumn
            {
                Id = id,
                Label = label,
                Hint = "改的是 effects[0].effect." + field + "（建筑没有 effects 时只读）",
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
                    if (eff == null) return "该建筑没有 effects[0]，请先在 JSON 里建模";
                    if (eff.Get(field) == null) return "effects[0].effect 里没有 " + field;
                    return WriteNum(eff, field, v, true);
                },
            };
        }

        private static JNode FirstEffect(JNode building)
        {
            JNode effects = building == null ? null : building.Get("effects");
            if (effects == null || !effects.IsArray || effects.Items.Count == 0) return null;
            JNode first = effects.Items[0];
            if (first == null || !first.IsObject) return null;
            JNode eff = first.Get("effect");
            return eff != null && eff.IsObject ? eff : null;
        }

        /// <summary>
        /// 敌人与意图池（2026-12-05 BATON_5 结构）：**每名敌人拥有自己的 `intent_pool`**，
        /// 一行 = 一条意图。旧扁平表 `intents[]` 已物理消失，这里再读它就是空表 —— 那是
        /// "数值表不存在" 之后最容易被忽略的第二种数据错位。
        ///
        /// 载荷列（兵 / 塔 / 状态）**只读展示**：它由 spawn_units / spawn_towers / apply_statuses
        /// 三份数组拼出，真正的数值真源在数组里；可编辑的是数量、星级、权重与冷却。
        /// </summary>
        private Sheet BuildEnemies()
        {
            var sheet = new Sheet
            {
                Id = "enemies",
                Title = "敌人与意图池",
                Subtitle = "enemies.json / enemies[].intent_pool[]（一敌一池）",
                DocId = "enemies",
            };
            sheet.Columns.Add(ReadonlyCol("enemy_id", "enemy_id", 150f, r => r.EnemyId));
            sheet.Columns.Add(ReadonlyCol("ref", "参考名", 104f, r => r.RefName));
            sheet.Columns.Add(IntCol("max_hp", "max_hp", 74f, 1, double.MaxValue,
                r => Num(r.Owner, "max_hp"),
                (r, v) => WriteNum(r.Owner, "max_hp", v)));
            sheet.Columns.Add(ReadonlyCol("intent_id", "intent_id", 148f, r => r.Id));
            sheet.Columns.Add(ReadonlyCol("categories", "定性图标", 128f, r => CategoriesText(r.Node)));
            sheet.Columns.Add(ReadonlyCol("payload", "载荷（兵/塔/状态）", 300f, r => PayloadText(r.Node)));
            sheet.Columns.Add(IntCol("spawn_count", "出兵数①", 86f, 0, double.MaxValue,
                r => FirstSpawnText(r.Node, "spawn_units", "count"),
                (r, v) => WriteFirstSpawn(r.Node, "spawn_units", "count", v)));
            sheet.Columns.Add(IntCol("spawn_star", "星级①", 76f, 1, 9,
                r => FirstSpawnText(r.Node, "spawn_units", "star"),
                (r, v) => WriteFirstSpawn(r.Node, "spawn_units", "star", v)));
            sheet.Columns.Add(IntCol("tower_count", "塔数①", 76f, 0, double.MaxValue,
                r => FirstSpawnText(r.Node, "spawn_towers", "count"),
                (r, v) => WriteFirstSpawn(r.Node, "spawn_towers", "count", v)));
            sheet.Columns.Add(FloatCol("weight", "weight", 76f, 0, double.MaxValue,
                r => Num(r.Node, "weight"),
                (r, v) => WriteNum(r.Node, "weight", v)));
            sheet.Columns.Add(IntCol("cooldown", "冷却轮", 76f, 0, 99,
                r => Num(r.Node, "cooldown_rounds"),
                (r, v) => WriteNum(r.Node, "cooldown_rounds", v, true)));
            sheet.Columns.Add(FloatCol("growth", "每轮成长", 84f, 0, double.MaxValue,
                r => Num(r.Node, "count_bonus_per_round"),
                (r, v) => WriteNum(r.Node, "count_bonus_per_round", v, true)));
            sheet.Columns.Add(ReadonlyCol("bubble", "气泡短句（禁数字）", 220f, r => CsvText(r.Node, "bubble_text_key")));
            sheet.Columns.Add(ReadonlyCol("action", "悬停行动（可含变量）", 260f, r => CsvText(r.Node, "action_desc_key")));

            JNode enemies = ArrayOf(Enemies, "enemies");
            if (enemies != null)
            {
                for (int i = 0; i < enemies.Items.Count; i++)
                {
                    JNode body = enemies.Items[i];
                    if (body == null || !body.IsObject) continue;
                    string id = body.Get("id") != null ? body.Get("id").AsString() : "enemy_" + i;
                    string refName = ReferenceName(body, "enemy." + id + ".name");
                    // 新结构：intent_pool；旧键 intents 只作为"数据没迁移"的显式告警，不静默吃下。
                    JNode pool = body.Get("intent_pool");
                    if (pool == null || !pool.IsArray || pool.Items.Count == 0)
                    {
                        sheet.Rows.Add(new SheetRow
                        {
                            Node = body,
                            Owner = body,
                            Index = i,
                            IntentIndex = -1,
                            Id = "⚠ 缺 intent_pool",
                            EnemyId = id,
                            RefName = refName,
                            Tag = "—",
                        });
                        continue;
                    }
                    for (int k = 0; k < pool.Items.Count; k++)
                    {
                        JNode intent = pool.Items[k];
                        if (intent == null || !intent.IsObject) continue;
                        sheet.Rows.Add(new SheetRow
                        {
                            Node = intent,
                            Owner = body,
                            Index = i,
                            IntentIndex = k,
                            Id = intent.Get("intent_id") != null ? intent.Get("intent_id").AsString() : id + "#" + k,
                            EnemyId = id,
                            RefName = refName,
                            Tag = CategoriesText(intent),
                        });
                    }
                }
            }
            return sheet;
        }

        /// <summary>`categories` 的展示文本（`attack+defense`）；空表返回 `—`。</summary>
        private static string CategoriesText(JNode intent)
        {
            JNode cats = intent == null ? null : intent.Get("categories");
            if (cats == null || !cats.IsArray || cats.Items.Count == 0) return "—";
            var parts = new List<string>();
            foreach (JNode c in cats.Items)
            {
                if (c != null && c.Kind == JKind.String) parts.Add(c.AsString());
            }
            return parts.Count == 0 ? "—" : string.Join("+", parts);
        }

        /// <summary>把三类结构化载荷拼成一行人类可读文本（只读列，数值真源仍在数组里）。</summary>
        private static string PayloadText(JNode intent)
        {
            if (intent == null) return "—";
            var parts = new List<string>();
            JNode units = intent.Get("spawn_units");
            if (units != null && units.IsArray)
            {
                foreach (JNode u in units.Items)
                {
                    if (u == null || !u.IsObject) continue;
                    parts.Add("兵 " + NodeStr(u, "unit_id") + "×" + NodeInt(u, "count", 0) +
                              "★" + NodeInt(u, "star", 1));
                }
            }
            JNode towers = intent.Get("spawn_towers");
            if (towers != null && towers.IsArray)
            {
                foreach (JNode t in towers.Items)
                {
                    if (t == null || !t.IsObject) continue;
                    parts.Add("塔 " + NodeStr(t, "unit_id") + "×" + NodeInt(t, "count", 0) +
                              "★" + NodeInt(t, "star", 1));
                }
            }
            JNode statuses = intent.Get("apply_statuses");
            if (statuses != null && statuses.IsArray)
            {
                foreach (JNode s in statuses.Items)
                {
                    if (s == null || !s.IsObject) continue;
                    parts.Add("态 " + NodeStr(s, "status_id") + "×" + NodeInt(s, "stacks", 1) +
                              "@" + NodeStr(s, "target"));
                }
            }
            return parts.Count == 0 ? "（无载荷 · 纯氛围）" : string.Join(" / ", parts);
        }

        private static string NodeStr(JNode node, string key)
        {
            JNode v = node == null ? null : node.Get(key);
            return v == null ? "?" : v.AsString();
        }

        private static int NodeInt(JNode node, string key, int fallback)
        {
            JNode v = node == null ? null : node.Get(key);
            return v == null ? fallback : v.AsInt(fallback);
        }

        /// <summary>取载荷数组第一项的某个字段（多条目时只显示/编辑第一条，其余在载荷列可见）。</summary>
        private static string FirstSpawnText(JNode intent, string arrayKey, string field)
        {
            JNode arr = intent == null ? null : intent.Get(arrayKey);
            if (arr == null || !arr.IsArray || arr.Items.Count == 0) return "—";
            JNode first = arr.Items[0];
            return first == null ? "—" : Num(first, field);
        }

        private static string WriteFirstSpawn(JNode intent, string arrayKey, string field, string text)
        {
            if (intent == null) return "内部错误：没有目标节点";
            JNode arr = intent.Get(arrayKey);
            if (arr == null || !arr.IsArray || arr.Items.Count == 0)
                return "这条意图没有 " + arrayKey + "（要新增条目请直接改 JSON）";
            if (arr.Items.Count > 1)
                return "这条意图有 " + arr.Items.Count + " 条 " + arrayKey + "，工作台只改第一条（其余请改 JSON）";
            return WriteNum(arr.Items[0], field, text);
        }

        /// <summary>ui.csv 里这条 key 的中文（只读预览列）；缺 key 时把问题写在格子里而不是抛异常。</summary>
        private string CsvText(JNode node, string keyField)
        {
            JNode v = node == null ? null : node.Get(keyField);
            string key = v == null ? "" : v.AsString();
            if (string.IsNullOrEmpty(key)) return "⚠ 缺 " + keyField;
            CsvRecord rec = Csv == null ? null : Csv.Find(key);
            if (rec == null) return "⚠ ui.csv 没有 " + key;
            int col = Csv.Column("zh");
            if (col < 0) return "⚠ ui.csv 缺 zh 列";
            string text = rec.Get(col);
            return text.Length == 0 ? "⚠ 空文案 " + key : text;
        }

        // ===================================================================
        // 单元格读写
        // ===================================================================
        private TableColumn IntCol(string id, string label, float width, double min, double max,
            Func<SheetRow, string> read, Func<SheetRow, string, string> write)
        {
            return new TableColumn
            {
                Id = id,
                Label = label,
                Type = CellType.Integer,
                Min = min,
                Max = max,
                Width = width,
                Read = read,
                Write = write,
            };
        }

        private TableColumn FloatCol(string id, string label, float width, double min, double max,
            Func<SheetRow, string> read, Func<SheetRow, string, string> write)
        {
            return new TableColumn
            {
                Id = id,
                Label = label,
                Type = CellType.Float,
                Min = min,
                Max = max,
                Width = width,
                Read = read,
                Write = write,
            };
        }

        /// <summary>单元格提交入口：UI 与测试都走这里。</summary>
        public string SetCell(string sheetId, int rowIndex, string colId, string text)
        {
            Sheet sheet = SheetById(sheetId);
            if (sheet == null) return "没有这张表：" + sheetId;
            if (rowIndex < 0 || rowIndex >= sheet.Rows.Count) return "行越界";
            TableColumn col = null;
            foreach (TableColumn c in sheet.Columns)
            {
                if (c.Id == colId) { col = c; break; }
            }
            if (col == null) return "没有这一列：" + colId;
            if (col.Type == CellType.Readonly) return "只读列不可编辑";
            // 数值列先做区间守卫（UI 的 SpinBox/Range 已经夹过一次，这里是**唯一**的硬闸：
            // GDScript 自检、脚本批量改值都走 SetCell，绕不过去）。
            if (col.Type == CellType.Integer || col.Type == CellType.Float)
            {
                string probe = (text ?? "").Trim();
                double v;
                if (probe.Length > 0 && TryParseNumber(probe, out v))
                {
                    if (v < col.Min) return "必须 ≥ " + col.Min.ToString(CultureInfo.InvariantCulture) + "（当前 " + probe + "）";
                    if (v > col.Max) return "必须 ≤ " + col.Max.ToString(CultureInfo.InvariantCulture) + "（当前 " + probe + "）";
                    if (col.Type == CellType.Integer && Math.Abs(v - Math.Round(v)) > 1e-9)
                        return "必须是整数（当前 " + probe + "）";
                }
            }
            string err = col.Write(sheet.Rows[rowIndex], text ?? "");
            if (!string.IsNullOrEmpty(err)) return err;
            _dirty.Add(string.IsNullOrEmpty(col.WriteDoc) ? sheet.DocId : col.WriteDoc);
            Revision++;
            return null;
        }

        private static string Num(JNode node, string key)
        {
            JNode v = node == null ? null : node.Get(key);
            if (v == null || v.Kind == JKind.Null) return "";
            if (v.Kind == JKind.Number) return v.Text;
            return v.AsString();
        }

        private static bool BoolOf(JNode node, string key)
        {
            JNode v = node == null ? null : node.Get(key);
            return v != null && v.AsBool(false);
        }

        private static string NumArrayText(JNode node, string key)
        {
            JNode v = node == null ? null : node.Get(key);
            if (v == null || !v.IsArray) return "—";
            var sb = new StringBuilder();
            for (int i = 0; i < v.Items.Count; i++)
            {
                if (i > 0) sb.Append('/');
                sb.Append(v.Items[i] == null ? "0" : v.Items[i].Text);
            }
            return sb.ToString();
        }

        /// <summary>写数值，沿用原节点的小数样式（1.0 → 2 写成 2.0）。</summary>
        private static string WriteNum(JNode node, string key, string text, bool allowCreate = false)
        {
            if (node == null) return "内部错误：没有目标节点";
            string raw = (text ?? "").Trim();
            if (raw.Length == 0)
            {
                if (!allowCreate) return "不能留空（要删字段请直接改 JSON）";
            }
            double v;
            if (!TryParseNumber(raw, out v)) return "不是合法数字：" + raw;
            JNode old = node.Get(key);
            if (old != null && old.IsNumber && old.NumberHasDot && Math.Abs(v - Math.Round(v)) < 1e-9)
                node.Set(key, JNode.NewNumber(v.ToString("0.0", CultureInfo.InvariantCulture)));
            else
                node.Set(key, JNode.NewNumber(v));
            return null;
        }

        private static string WriteNumArray(JNode node, string key, string text, int expect)
        {
            if (node == null) return "内部错误：没有目标节点";
            string[] parts = (text ?? "").Split(new[] { '/', ',' }, StringSplitOptions.None);
            var values = new List<double>();
            foreach (string p in parts)
            {
                string s = p.Trim();
                if (s.Length == 0) continue;
                double v;
                if (!TryParseNumber(s, out v)) return "第 " + (values.Count + 1) + " 项不是数字：" + s;
                if (v < 0) return "不能为负：" + s;
                values.Add(v);
            }
            if (values.Count != expect) return "需要 " + expect + " 项（当前 " + values.Count + " 项）";
            JNode arr = node.Get(key);
            if (arr == null || !arr.IsArray)
            {
                arr = JNode.NewArray();
                node.Set(key, arr);
            }
            while (arr.Items.Count < values.Count) arr.Items.Add(JNode.NewNumber(0.0));
            while (arr.Items.Count > values.Count) arr.Items.RemoveAt(arr.Items.Count - 1);
            for (int i = 0; i < values.Count; i++)
            {
                JNode old = arr.Items[i];
                bool dot = old != null && old.NumberHasDot && Math.Abs(values[i] - Math.Round(values[i])) < 1e-9;
                arr.Items[i] = dot
                    ? JNode.NewNumber(values[i].ToString("0.0", CultureInfo.InvariantCulture))
                    : JNode.NewNumber(values[i]);
            }
            return null;
        }

        /// <summary>
        /// 塔开关：不只是改一个布尔 —— Model 的不变式要求
        /// is_tower=true ⇒ static=true ∧ move_speed=0 ∧ pop_weight 全 0，
        /// 所以这里一次把四个字段同步好，避免"勾一下就红一片"。
        /// </summary>
        private static string WriteTower(JNode node, bool tower)
        {
            if (node == null) return "内部错误：没有目标节点";
            node.Set("is_tower", JNode.NewBool(tower));
            node.Set("static", JNode.NewBool(tower));
            if (tower)
            {
                JNode speed = node.Get("move_speed");
                if (speed != null) node.Set("move_speed", JNode.NewNumber(speed.NumberHasDot ? "0.0" : "0"));
                JNode pop = node.Get("pop_weight");
                if (pop != null && pop.IsArray)
                {
                    for (int i = 0; i < pop.Items.Count; i++) pop.Items[i] = JNode.NewNumber("0");
                }
            }
            return null;
        }

        private static bool TryParseNumber(string raw, out double value)
        {
            value = 0;
            if (string.IsNullOrEmpty(raw)) return false;
            return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        // 2026-12-05 BATON_5：旧的 IntentValueText / WriteIntentValue 已随扁平 `intents[]`
        // （squads / block / buff / debuff 四套老字段）一起下线；载荷数值现在直接读写
        // spawn_units / spawn_towers 数组条目，见 FirstSpawnText / WriteFirstSpawn。

        /// <summary>
        /// 参考名：**优先 ui.csv 的 `<c>{kind}.{id}</c>`**（生产者改的就是它，表里必须看到真值），
        /// 没有这条文案才退回 JSON 的 display_name。
        /// </summary>
        private string ReferenceName(JNode node, string i18nKey)
        {
            CsvRecord rec = Csv == null ? null : Csv.Find(i18nKey);
            if (rec != null)
            {
                int zh = Csv.Column("zh");
                string v = rec.Get(zh);
                if (v.Length > 0) return v;
            }
            JNode name = node == null ? null : node.Get("display_name");
            if (name != null && name.Kind == JKind.String && name.Text.Length > 0) return name.Text;
            return node != null && node.Get("id") != null ? node.Get("id").AsString() : "";
        }

        /// <summary>某张表某一列的下拉候选（UI 画 OptionButton / 自检断言枚举用）。</summary>
        public List<string> OptionsFor(string sheetId, string colId)
        {
            Sheet sheet = SheetById(sheetId);
            if (sheet == null) return new List<string>();
            foreach (TableColumn c in sheet.Columns)
            {
                if (c.Id == colId) return c.OptionList();
            }
            return new List<string>();
        }

        // ===================================================================
        // 文案行
        // ===================================================================
        private void RebuildTextRows()
        {
            TextRows.Clear();
            if (Csv == null) return;
            int zh = Csv.Column("zh");
            int en = Csv.Column("en");
            int note = Csv.Column("note");
            for (int i = 0; i < Csv.Records.Count; i++)
            {
                CsvRecord rec = Csv.Records[i];
                if (rec.Cells.Count == 0) continue;
                string key = rec.Get(0);
                if (key.Length == 0) continue;
                var info = new TextRowInfo
                {
                    RecordIndex = i,
                    Key = key,
                    Zh = rec.Get(zh),
                    En = rec.Get(en),
                    Note = note >= 0 ? rec.Get(note) : "",
                };
                ClassifyKey(info);
                TextRows.Add(info);
            }
        }

        private static readonly string[] EntitySuffixes = { ".desc", ".tip", ".name", ".text", ".hint" };

        /// <summary>把 key 归到五个分组，并解出关联实体 id。</summary>
        private static void ClassifyKey(TextRowInfo info)
        {
            string k = info.Key;
            if (k.StartsWith("card.", StringComparison.Ordinal))
            {
                info.Group = "card";
                info.EntityKind = "card";
                info.EntityId = StripEntity(k.Substring(5));
            }
            else if (k.StartsWith("building.", StringComparison.Ordinal))
            {
                info.Group = "building";
                info.EntityKind = "building";
                info.EntityId = StripEntity(k.Substring(9));
            }
            else if (k.StartsWith("unit.", StringComparison.Ordinal))
            {
                info.Group = "unit";
                info.EntityKind = "unit";
                info.EntityId = StripEntity(k.Substring(5));
            }
            else if (k.StartsWith("enemy.", StringComparison.Ordinal))
            {
                info.Group = "enemy";
                info.EntityKind = "enemy";
                info.EntityId = StripEntity(k.Substring(6));
            }
            else if (k.StartsWith("intent.", StringComparison.Ordinal))
            {
                info.Group = "enemy";
                info.EntityKind = "intent";
                info.EntityId = StripEntity(k.Substring(7));
            }
            else
            {
                info.Group = "general";
                info.EntityKind = "";
                info.EntityId = "";
            }
            info.Label = info.EntityId.Length > 0 ? info.EntityKind + ":" + info.EntityId : "";
        }

        private static string StripEntity(string rest)
        {
            foreach (string suf in EntitySuffixes)
            {
                if (rest.EndsWith(suf, StringComparison.Ordinal)) return rest.Substring(0, rest.Length - suf.Length);
            }
            return rest;
        }

        public List<TextRowInfo> TextRowsOf(string group)
        {
            var list = new List<TextRowInfo>();
            foreach (TextRowInfo r in TextRows)
            {
                if (group == "all" || r.Group == group) list.Add(r);
            }
            return list;
        }

        /// <summary>改一条文案（中文或英文）。空模板不允许保存（--check 会红）。</summary>
        public string SetText(string key, string lang, string text)
        {
            if (Csv == null) return "ui.csv 未加载";
            CsvRecord rec = Csv.Find(key);
            if (rec == null) return "没有这一行：" + key;
            int col = Csv.Column(lang);
            if (col < 0) return "没有这一列语言：" + lang;
            rec.Set(col, text ?? "");
            if (rec.Changed)
            {
                _dirty.Add("csv");
                Revision++;
            }
            TextRowInfo info = FindTextRow(key);
            if (info != null)
            {
                if (lang == "zh") info.Zh = text ?? "";
                else if (lang == "en") info.En = text ?? "";
            }
            return null;
        }

        public TextRowInfo FindTextRow(string key)
        {
            foreach (TextRowInfo r in TextRows)
            {
                if (r.Key == key) return r;
            }
            return null;
        }

        /// <summary>补一条文案（zh/en 都给默认值，保证落盘后 --check 不会红）。</summary>
        public string AddTextKey(string key, string zh, string en)
        {
            if (Csv == null) return "ui.csv 未加载";
            if (Csv.Find(key) != null) return "key 已存在：" + key;
            CsvRecord rec = Csv.Ensure(key);
            int zhCol = Csv.Column("zh");
            int enCol = Csv.Column("en");
            rec.Set(zhCol, string.IsNullOrEmpty(zh) ? key : zh);
            rec.Set(enCol, string.IsNullOrEmpty(en) ? key : en);
            _dirty.Add("csv");
            Revision++;
            RebuildTextRows();
            return null;
        }

        // ===================================================================
        // 实体 / 变量上下文 / 预览
        // ===================================================================
        public JNode EntityNode(string kind, string id, out JNode owner)
        {
            owner = null;
            if (string.IsNullOrEmpty(id)) return null;
            switch (kind)
            {
                case "unit":
                {
                    JNode arr = ArrayOf(Units, "units");
                    return FindById(arr, id);
                }
                case "card":
                {
                    JNode arr = ArrayOf(Planning, "cards");
                    return FindById(arr, id);
                }
                case "building":
                {
                    JNode arr = ArrayOf(Planning, "buildings");
                    return FindById(arr, id);
                }
                case "enemy":
                {
                    JNode arr = ArrayOf(Enemies, "enemies");
                    return FindById(arr, id);
                }
                case "intent":
                {
                    JNode arr = ArrayOf(Enemies, "enemies");
                    if (arr == null) return null;
                    foreach (JNode body in arr.Items)
                    {
                        if (body == null || !body.IsObject) continue;
                        JNode intents = body.Get("intents");
                        if (intents == null || !intents.IsArray) continue;
                        foreach (JNode it in intents.Items)
                        {
                            if (it != null && it.Get("id") != null && it.Get("id").AsString() == id)
                            {
                                owner = body;
                                return it;
                            }
                        }
                    }
                    return null;
                }
            }
            return null;
        }

        private static JNode FindById(JNode arr, string id)
        {
            if (arr == null || !arr.IsArray) return null;
            foreach (JNode node in arr.Items)
            {
                if (node == null || !node.IsObject) continue;
                JNode idNode = node.Get("id");
                if (idNode != null && idNode.AsString() == id) return node;
            }
            return null;
        }

        /// <summary>
        /// 实体的变量上下文（喂给 TextTemplateResolver）。
        /// 卡牌会带上它产出的单位 / 建筑，意图会带上所属敌人 —— 这就是"跨字段引用"。
        /// </summary>
        public Dictionary<string, string> ContextFor(string kind, string id, out string error)
        {
            error = "";
            if (kind.Length == 0) return new Dictionary<string, string>();
            JNode ownerDummy;
            JNode node = EntityNode(kind, id, out ownerDummy);
            if (node == null)
            {
                error = "找不到实体 " + kind + ":" + id;
                return new Dictionary<string, string>();
            }
            var related = new Dictionary<string, IReadOnlyDictionary<string, object>>(StringComparer.Ordinal);
            if (kind == "card")
            {
                string unitId = node.Get("unit") != null ? node.Get("unit").AsString() : "";
                string buildingId = node.Get("building") != null ? node.Get("building").AsString() : "";
                if (unitId.Length > 0)
                {
                    JNode u = FindById(ArrayOf(Units, "units"), unitId);
                    if (u != null) related["unit"] = (IReadOnlyDictionary<string, object>)u.ToPlain();
                }
                if (buildingId.Length > 0)
                {
                    JNode b = FindById(ArrayOf(Planning, "buildings"), buildingId);
                    if (b != null) related["building"] = (IReadOnlyDictionary<string, object>)b.ToPlain();
                }
            }
            else if (kind == "intent" && ownerDummy != null)
            {
                related["enemy"] = (IReadOnlyDictionary<string, object>)ownerDummy.ToPlain();
            }
            return TextContexts.For(kind, (IReadOnlyDictionary<string, object>)node.ToPlain(), related);
        }

        /// <summary>UI 芯片栏用：当前实体真正可用的变量。</summary>
        public List<TextContexts.VarChip> ChipsFor(string kind, string id)
        {
            if (kind.Length == 0) return new List<TextContexts.VarChip>();
            JNode owner;
            JNode node = EntityNode(kind, id, out owner);
            if (node == null) return new List<TextContexts.VarChip>();
            var related = new Dictionary<string, IReadOnlyDictionary<string, object>>(StringComparer.Ordinal);
            if (kind == "card" && node.Get("unit") != null)
            {
                JNode u = FindById(ArrayOf(Units, "units"), node.Get("unit").AsString());
                if (u != null) related["unit"] = (IReadOnlyDictionary<string, object>)u.ToPlain();
            }
            if (kind == "card" && node.Get("building") != null)
            {
                JNode b = FindById(ArrayOf(Planning, "buildings"), node.Get("building").AsString());
                if (b != null) related["building"] = (IReadOnlyDictionary<string, object>)b.ToPlain();
            }
            if (kind == "intent" && owner != null) related["enemy"] = (IReadOnlyDictionary<string, object>)owner.ToPlain();
            return TextContexts.Chips(kind, (IReadOnlyDictionary<string, object>)node.ToPlain(), related);
        }

        /// <summary>
        /// 实时成品预览：模板里的 {变量} 用**内存里的当前数值**替换 ——
        /// 在数值工作台改一个数，这里立刻变（不用保存、不用重开）。
        /// </summary>
        public PreviewResult Preview(string key, string lang)
        {
            var result = new PreviewResult { Key = key };
            if (Csv == null)
            {
                result.Error = "ui.csv 未加载";
                return result;
            }
            CsvRecord rec = Csv.Find(key);
            if (rec == null)
            {
                result.Error = "没有这一行";
                return result;
            }
            int col = Csv.Column(lang);
            if (col < 0) col = Csv.Column("zh");
            string template = rec.Get(col);
            if (template.Length == 0)
            {
                result.Text = "";
                return result;
            }

            TextRowInfo info = FindTextRow(key);
            string kind = info == null ? "" : info.EntityKind;
            string id = info == null ? "" : info.EntityId;
            bool hasPlaceholder = template.IndexOf('{') >= 0;

            if (kind.Length == 0)
            {
                // 通用界面文案的 {n} 是**运行时注入**的（回合数/人数/价格…），编辑器不知道具体值，
                // 所以这里不做红字守卫，只把模板原样显示，并在 UI 上标一句"运行时注入"。
                result.RuntimeVars = hasPlaceholder;
                result.Text = template;
                result.Unknown.AddRange(TextTemplateResolver.Variables(template));
                return result;
            }

            string err;
            Dictionary<string, string> ctx = ContextFor(kind, id, out err);
            if (err.Length > 0)
            {
                result.Error = err;
                result.Text = template;
                return result;
            }
            TextResolveResult resolved = TextTemplateResolver.ResolveDetailed(template, ctx, true);
            result.Text = resolved.Text;
            result.Unknown.AddRange(resolved.Unknown);
            result.Used.AddRange(resolved.Used);
            return result;
        }

        // ===================================================================
        // 校验
        // ===================================================================
        /// <summary>保存前的硬校验：任何一条返回非空都不许落盘。</summary>
        public List<string> ValidateForSave()
        {
            var errors = new List<string>();
            foreach (Sheet sheet in Sheets)
            {
                foreach (SheetRow row in sheet.Rows)
                {
                    foreach (TableColumn col in sheet.Columns)
                    {
                        if (col.Type == CellType.Readonly || col.Type == CellType.Bool) continue;
                        if (col.Type == CellType.Text) continue;
                        if (col.Type == CellType.Enum)
                        {
                            string pick = col.Read(row) ?? "";
                            bool known = false;
                            foreach (string opt in col.OptionList())
                            {
                                if (string.Equals(opt, pick, StringComparison.Ordinal)) { known = true; break; }
                            }
                            if (!known) errors.Add(Describe(sheet, row, col) + " 不在下拉候选里：" + pick);
                            continue;
                        }
                        string text = col.Read(row) ?? "";
                        if (col.Type == CellType.NumArray)
                        {
                            if (text == "—") continue;
                            string[] parts = text.Split('/');
                            int bad = 0;
                            foreach (string p in parts)
                            {
                                double v;
                                if (!TryParseNumber(p.Trim(), out v) || v < 0) bad++;
                            }
                            if (bad > 0) errors.Add(Describe(sheet, row, col) + " 有 " + bad + " 项非法");
                            continue;
                        }
                        if (text.Length == 0 || text == "—") continue;
                        double value;
                        if (!TryParseNumber(text, out value))
                        {
                            errors.Add(Describe(sheet, row, col) + " 不是数字：" + text);
                            continue;
                        }
                        string guard = GuardValue(sheet, row, col, value);
                        if (guard != null) errors.Add(Describe(sheet, row, col) + " " + guard);
                    }
                }
            }

            // CSV 硬规则（与 --check 的"文案两列齐全、无重复 key"保持一致）
            if (Csv != null)
            {
                int zh = Csv.Column("zh");
                int en = Csv.Column("en");
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (CsvRecord rec in Csv.Records)
                {
                    string key = rec.Get(0);
                    if (key.Length == 0)
                    {
                        errors.Add("ui.csv 有空 key 行");
                        continue;
                    }
                    if (!seen.Add(key)) errors.Add("ui.csv 重复 key：" + key);
                    if (rec.Cells.Count < 3) errors.Add("ui.csv 列数不足：" + key);
                    if (rec.Get(zh).Trim().Length == 0) errors.Add("ui.csv 中文为空：" + key);
                    if (rec.Get(en).Trim().Length == 0) errors.Add("ui.csv 英文为空：" + key);
                }
            }
            return errors;
        }

        private static string Describe(Sheet sheet, SheetRow row, TableColumn col)
        {
            return sheet.Title + " · " + row.Id + " · " + col.Label;
        }

        private static string GuardValue(Sheet sheet, SheetRow row, TableColumn col, double value)
        {
            if (sheet.Id == "units" && col.Id == "hp" && value < 1) return "必须 ≥ 1（当前 " + value + "）";
            if (col.Id == "hp" && value < 1) return "必须 ≥ 1（当前 " + value + "）";
            if (col.Id == "max_hp" && value < 1) return "必须 ≥ 1（当前 " + value + "）";
            if (value < col.Min) return "必须 ≥ " + col.Min + "（当前 " + value + "）";
            if (value > col.Max) return "必须 ≤ " + col.Max + "（当前 " + value + "）";
            if (col.Type == CellType.Integer && Math.Abs(value - Math.Round(value)) > 1e-9) return "必须是整数（当前 " + value + "）";
            return null;
        }

        /// <summary>非阻塞的提醒：文案引用了不存在的变量、JSON 引用了不存在的文案 key。</summary>
        public List<string> Warnings()
        {
            var list = new List<string>();
            foreach (TextRowInfo row in TextRows)
            {
                if (row.EntityKind.Length == 0) continue;
                string err;
                ContextFor(row.EntityKind, row.EntityId, out err);
                if (err.Length > 0) continue;
                string lang = row.Zh.Length > 0 ? "zh" : "en";
                PreviewResult p = Preview(row.Key, lang);
                foreach (string unknown in p.Unknown)
                {
                    list.Add(row.Key + " 里的 {" + unknown + "} 找不到（" + row.EntityKind + ":" + row.EntityId + "）");
                }
            }
            CsvDoc csv = Csv;
            if (csv != null && Enemies != null)
            {
                JNode enemies = ArrayOf(Enemies, "enemies");
                if (enemies != null)
                {
                    foreach (JNode body in enemies.Items)
                    {
                        if (body == null || !body.IsObject) continue;
                        CheckKeyRef(list, csv, body, "i18n_name");
                        CheckKeyRef(list, csv, body, "desc_key");
                        JNode intents = body.Get("intents");
                        if (intents == null || !intents.IsArray) continue;
                        foreach (JNode it in intents.Items)
                        {
                            if (it == null || !it.IsObject) continue;
                            CheckKeyRef(list, csv, it, "text_key");
                            CheckKeyRef(list, csv, it, "desc_key");
                        }
                    }
                }
            }
            return list;
        }

        private static void CheckKeyRef(List<string> list, CsvDoc csv, JNode node, string field)
        {
            JNode v = node.Get(field);
            if (v == null || v.Kind != JKind.String) return;
            string key = v.Text;
            if (key.Length == 0) return;
            if (csv.Find(key) == null) list.Add(node.Get("id") is JNode idn ? idn.AsString() + " 的 " + field + " 引用不存在的 key：" + key : field + " 引用不存在的 key：" + key);
        }

        // ===================================================================
        // 写
        // ===================================================================
        /// <summary>写回所有被改过的文件。返回写入的绝对路径。</summary>
        public List<string> SaveAll()
        {
            var written = new List<string>();
            var utf8 = new UTF8Encoding(false);
            foreach (string docId in JsonDocs)
            {
                if (!_dirty.Contains(docId)) continue;
                JNode root = docId == "units" ? Units : docId == "planning" ? Planning : Enemies;
                if (root == null) continue;
                string path = FilePath(docId);
                string text = JsonDom.Write(root) + "\n";
                File.WriteAllText(path, text, utf8);
                written.Add(path);
            }
            if (_dirty.Contains("csv") && Csv != null)
            {
                string path = FilePath("csv");
                File.WriteAllText(path, Csv.Serialize(), utf8);
                written.Add(path);
            }
            _dirty.Clear();
            Revision++;
            return written;
        }

        /// <summary>当前内存里的 JSON 文本（测试用：不落盘也能比对"没暴露的字段还在不在"）。</summary>
        public string SerializeDoc(string docId)
        {
            JNode root = docId == "units" ? Units : docId == "planning" ? Planning : docId == "enemies" ? Enemies : null;
            return root == null ? "" : JsonDom.Write(root);
        }

        public string SerializeCsv()
        {
            return Csv == null ? "" : Csv.Serialize();
        }

        public string OriginalText(string docId)
        {
            string t;
            return _docText.TryGetValue(docId, out t) ? t : "";
        }
    }
}
#endif
