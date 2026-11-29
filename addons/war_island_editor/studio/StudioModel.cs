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

        /// <summary>读单元格的显示文本（只读列也用它）。</summary>
        public Func<SheetRow, string> Read;

        /// <summary>写单元格；返回 null 表示成功，返回字符串表示拒绝的原因。</summary>
        public Func<SheetRow, string, string> Write;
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
                return false;
            }
            RebuildSheets();
            RebuildTextRows();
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
            Sheets.Clear();
            Sheets.Add(BuildCards());
            Sheets.Add(BuildUnits());
            Sheets.Add(BuildBuildings());
            Sheets.Add(BuildEnemies());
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

        private Sheet BuildCards()
        {
            var sheet = new Sheet
            {
                Id = "cards",
                Title = "卡牌数值",
                Subtitle = "planning.json / cards",
                DocId = "planning",
            };
            sheet.Columns.Add(ReadonlyCol("id", "id", 176f, r => r.Id));
            sheet.Columns.Add(ReadonlyCol("ref", "参考名", 128f, r => r.RefName));
            sheet.Columns.Add(ReadonlyCol("type", "card_type", 96f, r => r.Tag));
            sheet.Columns.Add(IntCol("cost", "cost (CP)", 88f, 0, double.MaxValue,
                r => Num(r.Node, "cost_cp"),
                (r, v) => WriteNum(r.Node, "cost_cp", v)));
            sheet.Columns.Add(IntCol("units", "spawn_count (units)", 140f, 0, double.MaxValue,
                r => Num(r.Node, "units"),
                (r, v) => WriteNum(r.Node, "units", v)));
            sheet.Columns.Add(IntCol("count", "count (牌堆份数)", 124f, 0, double.MaxValue,
                r => Num(r.Node, "count"),
                (r, v) => WriteNum(r.Node, "count", v)));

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
                Title = "单位数值",
                Subtitle = "units.json / units",
                DocId = "units",
            };
            sheet.Columns.Add(ReadonlyCol("id", "id", 176f, r => r.Id));
            sheet.Columns.Add(ReadonlyCol("ref", "参考名", 128f, r => r.RefName));
            sheet.Columns.Add(IntCol("hp", "hp", 84f, 1, double.MaxValue,
                r => Num(r.Node, "hp"),
                (r, v) => WriteNum(r.Node, "hp", v)));
            sheet.Columns.Add(IntCol("atk", "atk", 84f, 0, double.MaxValue,
                r => Num(r.Node, "attack_damage"),
                (r, v) => WriteNum(r.Node, "attack_damage", v)));
            sheet.Columns.Add(FloatCol("armor", "armor", 84f, 0, double.MaxValue,
                r => Num(r.Node, "armor"),
                (r, v) => WriteNum(r.Node, "armor", v)));
            sheet.Columns.Add(new TableColumn
            {
                Id = "pop",
                Label = "pop_weight",
                Hint = "三个星级的入口权重，斜杠分隔：1/2/4",
                Type = CellType.NumArray,
                Min = 0,
                Width = 120f,
                Read = r => NumArrayText(r.Node, "pop_weight"),
                Write = (r, text) => WriteNumArray(r.Node, "pop_weight", text, 3),
            });
            sheet.Columns.Add(new TableColumn
            {
                Id = "tower",
                Label = "is_tower",
                Hint = "勾上 = 塔：自动同步 static=true / move_speed=0 / pop_weight 全 0",
                Type = CellType.Bool,
                Width = 92f,
                Read = r => (BoolOf(r.Node, "is_tower") || BoolOf(r.Node, "static")) ? "1" : "0",
                Write = (r, text) => WriteTower(r.Node, text == "1"),
            });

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
                Title = "建筑数值",
                Subtitle = "planning.json / buildings",
                DocId = "planning",
            };
            sheet.Columns.Add(ReadonlyCol("id", "id", 176f, r => r.Id));
            sheet.Columns.Add(ReadonlyCol("ref", "参考名", 128f, r => r.RefName));
            sheet.Columns.Add(ReadonlyCol("tier", "star/tier", 88f, r => "1"));
            sheet.Columns.Add(IntCol("hp", "hp", 84f, 1, double.MaxValue,
                r => Num(r.Node, "hp"),
                (r, v) => WriteNum(r.Node, "hp", v)));
            sheet.Columns.Add(FloatCol("armor", "armor", 84f, 0, double.MaxValue,
                r => Num(r.Node, "armor"),
                (r, v) => WriteNum(r.Node, "armor", v)));
            sheet.Columns.Add(AuraCol("units_add", "aura: units_add", 132f, "units_add"));
            sheet.Columns.Add(AuraCol("range_add", "aura: range_add", 132f, "range_add"));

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

        private Sheet BuildEnemies()
        {
            var sheet = new Sheet
            {
                Id = "enemies",
                Title = "敌人与意图",
                Subtitle = "enemies.json / enemies[].intents[]",
                DocId = "enemies",
            };
            sheet.Columns.Add(ReadonlyCol("enemy_id", "enemy_id", 168f, r => r.EnemyId));
            sheet.Columns.Add(ReadonlyCol("ref", "参考名", 112f, r => r.RefName));
            sheet.Columns.Add(IntCol("max_hp", "max_hp", 86f, 1, double.MaxValue,
                r => Num(r.Owner, "max_hp"),
                (r, v) => WriteNum(r.Owner, "max_hp", v)));
            sheet.Columns.Add(ReadonlyCol("intent_index", "intent_index", 100f, r => r.IntentIndex < 0 ? "—" : r.IntentIndex.ToString(CultureInfo.InvariantCulture)));
            sheet.Columns.Add(ReadonlyCol("intent_type", "intent_type", 116f, r => r.Tag));
            sheet.Columns.Add(IntCol("intent_value", "intent_numeric_value", 150f, 0, double.MaxValue,
                r => IntentValueText(r.Node),
                (r, v) => WriteIntentValue(r.Node, v)));
            sheet.Columns.Add(FloatCol("weight", "weight", 84f, 0, double.MaxValue,
                r => Num(r.Node, "weight"),
                (r, v) => WriteNum(r.Node, "weight", v)));

            JNode enemies = ArrayOf(Enemies, "enemies");
            if (enemies != null)
            {
                for (int i = 0; i < enemies.Items.Count; i++)
                {
                    JNode body = enemies.Items[i];
                    if (body == null || !body.IsObject) continue;
                    string id = body.Get("id") != null ? body.Get("id").AsString() : "enemy_" + i;
                    string refName = ReferenceName(body, "enemy." + id + ".name");
                    JNode intents = body.Get("intents");
                    if (intents == null || !intents.IsArray || intents.Items.Count == 0)
                    {
                        sheet.Rows.Add(new SheetRow
                        {
                            Node = body,
                            Owner = body,
                            Index = i,
                            IntentIndex = -1,
                            Id = id,
                            EnemyId = id,
                            RefName = refName,
                            Tag = "—",
                        });
                        continue;
                    }
                    for (int k = 0; k < intents.Items.Count; k++)
                    {
                        JNode intent = intents.Items[k];
                        if (intent == null || !intent.IsObject) continue;
                        sheet.Rows.Add(new SheetRow
                        {
                            Node = intent,
                            Owner = body,
                            Index = i,
                            IntentIndex = k,
                            Id = intent.Get("id") != null ? intent.Get("id").AsString() : id + "#" + k,
                            EnemyId = id,
                            RefName = refName,
                            Tag = intent.Get("type") != null ? intent.Get("type").AsString() : "",
                        });
                    }
                }
            }
            return sheet;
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
            string err = col.Write(sheet.Rows[rowIndex], text ?? "");
            if (!string.IsNullOrEmpty(err)) return err;
            _dirty.Add(sheet.DocId);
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

        private static string IntentValueText(JNode intent)
        {
            if (intent == null) return "—";
            JNode squads = intent.Get("squads");
            if (squads != null && squads.IsArray && squads.Items.Count > 0)
            {
                JNode first = squads.Items[0];
                if (first != null && first.Get("count") != null) return Num(first, "count");
            }
            if (intent.Get("towers") != null) return Num(intent, "towers");
            if (intent.Get("block") != null) return Num(intent, "block");
            JNode buff = intent.Get("buff");
            if (buff != null && buff.Get("stacks") != null) return Num(buff, "stacks");
            JNode debuff = intent.Get("debuff");
            if (debuff != null && debuff.Get("stacks") != null) return Num(debuff, "stacks");
            return "—";
        }

        private static string WriteIntentValue(JNode intent, string text)
        {
            if (intent == null) return "内部错误：没有目标节点";
            JNode squads = intent.Get("squads");
            if (squads != null && squads.IsArray && squads.Items.Count > 0)
            {
                JNode first = squads.Items[0];
                if (first != null && first.Get("count") != null) return WriteNum(first, "count", text);
            }
            if (intent.Get("towers") != null) return WriteNum(intent, "towers", text);
            if (intent.Get("block") != null) return WriteNum(intent, "block", text);
            JNode buff = intent.Get("buff");
            if (buff != null && buff.Get("stacks") != null) return WriteNum(buff, "stacks", text);
            JNode debuff = intent.Get("debuff");
            if (debuff != null && debuff.Get("stacks") != null) return WriteNum(debuff, "stacks", text);
            return "这条意图没有可编辑的数值字段";
        }

        /// <summary>参考名：优先 JSON 的 display_name，其次 ui.csv 的中文名。</summary>
        private string ReferenceName(JNode node, string i18nKey)
        {
            JNode name = node == null ? null : node.Get("display_name");
            if (name != null && name.Kind == JKind.String && name.Text.Length > 0) return name.Text;
            CsvRecord rec = Csv == null ? null : Csv.Find(i18nKey);
            if (rec != null)
            {
                int zh = Csv.Column("zh");
                string v = rec.Get(zh);
                if (v.Length > 0) return v;
            }
            return node != null && node.Get("id") != null ? node.Get("id").AsString() : "";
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
