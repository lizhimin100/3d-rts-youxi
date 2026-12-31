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

        /// <summary>
        /// 数值列里的**只读展示词**（CAMP_REFORGE_05B）：例如 `production.mode=base` 的
        /// 「每格产出」显示「按建筑」——人数由落点建筑决定，卡面没有固定数字。
        /// 命中它的单元格按只读文字渲染，不参与数字解析 / 区间校验 / 全表保存校验。
        /// </summary>
        public Func<string, bool> IsDisplayOnlyText;

        /// <summary>读单元格的显示文本（只读列也用它）。</summary>
        public Func<SheetRow, string> Read;

        /// <summary>写单元格；返回 null 表示成功，返回字符串表示拒绝的原因。</summary>
        public Func<SheetRow, string, string> Write;

        /// <summary>
        /// 枚举值的**显示翻译**（strategy → 策略）。null = 原样显示。
        /// 写入永远走原始值，本字段只影响"人看到什么"。
        /// </summary>
        public Func<string, string> Display;

        /// <summary>把原始枚举值翻成中文（未登记的原样返回）。</summary>
        public string DisplayOf(string value) => Display == null ? value : Display(value);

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
        /// <summary>文案列引用的一组 key（光环 / 状态 / 词条这类"一行两套 key"的行必须有）。</summary>
        public string NameKey = "";
        public string DescKey = "";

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
        /// <summary>只读灰字的"数据来源"（程序排查用；界面用 prog_ 前缀节点显示，不参与英文残留扫描）。</summary>
        public string Source = "";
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
    public sealed partial class StudioModel
    {
        /// <summary>工作台读写的数据文件（status_effects 只读：光环/状态下拉要从它取注册表）。</summary>
        public static readonly string[] JsonDocs =
        {
            "units", "planning", "enemies", "status_effects", "enchantments", "relics", "events",
        };

        private readonly Dictionary<string, string> _docPath = new Dictionary<string, string>();
        private readonly Dictionary<string, string> _docText = new Dictionary<string, string>();
        private readonly Dictionary<string, string> _docError = new Dictionary<string, string>();
        private readonly HashSet<string> _dirty = new HashSet<string>();

        public string RootDir = "";
        public JNode Units;
        public JNode Planning;
        public JNode Enemies;
        public JNode Statuses;
        /// <summary>BATON_F：统一附魔表（事件 / 遗物共用同一条 enchant_card）。</summary>
        public JNode Enchantments;
        /// <summary>BATON_F：遗物表（拾取效果是 pickup_ops）。</summary>
        public JNode Relics;
        /// <summary>BATON_F：第一层随机事件表。</summary>
        public JNode Events;
        public CsvDoc Csv;

        /// <summary>任何一次被接受的编辑都会 +1（UI 用它判断"要不要重算预览"）。</summary>
        public int Revision;

        public string LoadError = "";
        public int LoadWarnings;

        public readonly List<Sheet> Sheets = new List<Sheet>();
        public readonly List<TextRowInfo> TextRows = new List<TextRowInfo>();

        /// <summary>文案分组：[id, 中文名]。前 6 组是六大页签，最后一组是"其余界面文案"。</summary>
        public static readonly string[][] TextGroups =
        {
            new[] { "card", "卡牌文案" },
            new[] { "unit", "单位与防御塔文案" },
            new[] { "building", "建筑文案" },
            new[] { "strategy", "策略文案" },
            new[] { "enemy", "敌人与意图文案" },
            new[] { "aura", "状态与词条文案" },
            new[] { "general", "运行时界面文案" },
            new[] { "dev", "编辑器内部文案（玩家看不到）" },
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
                case "status_effects": return Path.Combine(RootDir, "Content", "data", "status_effects.json");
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
            Statuses = LoadJson("status_effects");
            Enchantments = LoadJson("enchantments");
            Relics = LoadJson("relics");
            Events = LoadJson("events");
            Csv = LoadCsv();
            if (Units == null || Planning == null || Enemies == null || Statuses == null ||
                Enchantments == null || Relics == null || Events == null || Csv == null)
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
                RebuildEnemies();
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
        /// 五张表全部建成功才替换 <see cref="Sheets"/>；任何一张失败 → 保留旧表（或空表）并把
        /// 具体表名写进 <see cref="LoadError"/>。这样"某张表挂了"永远不会伪装成"六张表都不存在"。
        /// </summary>
        private bool RebuildSheetsAtomic()
        {
            var built = new List<Sheet>();
            foreach (string id in SheetPageIds)
            {
                Sheet sheet;
                try
                {
                    sheet = id switch
                    {
                        "cards" => BuildCards(),
                        "units" => BuildUnits(),
                        "buildings" => BuildBuildings(),
                        "strategies" => BuildStrategies(),
                        "auras" => BuildAuras(),
                        // 没有构造器的 id 一律当"未实现的表"报错，绝不兜底成上一张表。
                        _ => null,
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

        /// <summary>阵型字段的原始契约值（下拉顺序：固守[tower 旧标识] → 近战 → 远程 → 攻城）。</summary>
        public static readonly string[] FormationTiers = { "tower", "melee", "ranged", "siege" };

        /// <summary>地块策略下拉里的"无"（只提供空间光环的建筑，例如农场）。</summary>
        public const string TileStrategyNone = "none";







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

        /// <summary>
        /// 建筑的第一条**主动**策略（BATON_9 起 `strategies` 是数组；
        /// 「主动策略」下拉只编辑这一条，被动策略原样保留，由多选面板管理）。
        /// </summary>
        public string FirstStrategyOf(JNode building)
        {
            JNode arr = building == null ? null : building.Get("strategies");
            if (arr == null || !arr.IsArray) return TileStrategyNone;
            foreach (JNode v in arr.Items)
            {
                if (v == null || v.Kind != JKind.String) continue;
                string id = v.AsString();
                if (id.Length > 0 && IsActiveStrategy(id)) return id;
            }
            return TileStrategyNone;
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
            Func<SheetRow, string, string> write, Func<string, string> display = null)
        {
            var cols = OptionListOf(options);
            var hint = new System.Text.StringBuilder("只能从下拉里选：");
            for (int i = 0; i < cols.Count; i++)
            {
                if (i > 0) hint.Append(" / ");
                hint.Append(display == null ? cols[i] : display(cols[i]));
            }
            return new TableColumn
            {
                Id = id,
                Label = label,
                Hint = hint.ToString(),
                Type = CellType.Enum,
                Width = width,
                DynamicOptions = options,
                Display = display,
                Read = read,
                Write = write,
            };
        }

        private static List<string> OptionListOf(Func<List<string>> options)
        {
            return options == null ? new List<string>() : (options() ?? new List<string>());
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
        /// 地块策略（BATON_9：建筑的 `strategies` 是数组，可能同时挂主动 + 被动）。
        /// 下拉只编辑**第一条主动策略**：`none` = 摘掉主动策略（被动策略原样保留）；
        /// 其它值必须是 planning.json 注册过的策略 id。
        /// </summary>
        private string WriteTileStrategy(JNode node, string text)
        {
            if (node == null) return "内部错误：没有目标节点";
            string v = (text ?? "").Trim();
            if (v.Length == 0) v = TileStrategyNone;
            string previous = FirstStrategyOf(node);
            JNode arr = node.Get("strategies");
            if (arr == null || !arr.IsArray)
            {
                arr = JNode.NewArray();
                node.Set("strategies", arr);
            }
            if (string.Equals(v, TileStrategyNone, StringComparison.Ordinal))
            {
                for (int i = arr.Items.Count - 1; i >= 0; i--)
                {
                    JNode it = arr.Items[i];
                    if (it == null || it.Kind != JKind.String) continue;
                    if (IsActiveStrategy(it.AsString())) arr.Items.RemoveAt(i);
                }
                if (arr.Items.Count == 0) node.Remove("strategies");
                MigrateBaseProduction(node, previous, TileStrategyNone);
                return null;
            }
            List<string> allowed = TileStrategyOptions();
            bool ok = false;
            foreach (string a in allowed)
            {
                if (string.Equals(a, v, StringComparison.Ordinal)) { ok = true; break; }
            }
            if (!ok) return "没注册过的地块策略：" + v + "（可选 " + string.Join(" / ", allowed) + "）";
            for (int i = 0; i < arr.Items.Count; i++)
            {
                JNode it = arr.Items[i];
                if (it != null && it.Kind == JKind.String && IsActiveStrategy(it.AsString()))
                {
                    arr.Items[i] = JNode.NewString(v);
                    MigrateBaseProduction(node, previous, v);
                    return null;
                }
            }
            arr.Items.Insert(0, JNode.NewString(v));
            MigrateBaseProduction(node, previous, v);
            return null;
        }

        /// <summary>
        /// CAMP_REFORGE_05A：换主动策略时把 `base_production[].command` 一起改名 ——
        /// 否则建筑会同时"挂新命令却没有产量"和"产量挂在已卸载的旧命令上"，保存必然被内核校验拒绝。
        /// 新策略不允许原来的兵种时，回落到该策略的 `display_unit`（数据自带代表兵种，不新造数值）。
        /// </summary>
        private void MigrateBaseProduction(JNode building, string fromCommand, string toCommand)
        {
            if (building == null || string.IsNullOrEmpty(fromCommand)) return;
            JNode rows = building.Get("base_production");
            if (rows == null || !rows.IsArray) return;
            for (int i = rows.Items.Count - 1; i >= 0; i--)
            {
                JNode row = rows.Items[i];
                if (row == null || !row.IsObject) continue;
                if (!string.Equals(Str(row, "command"), fromCommand, StringComparison.Ordinal)) continue;
                if (string.Equals(toCommand, TileStrategyNone, StringComparison.Ordinal))
                {
                    rows.Items.RemoveAt(i);
                    continue;
                }
                row.Set("command", JNode.NewString(toCommand));
                JNode entry = StrategyEntry(toCommand);
                if (entry == null) continue;
                if (!StrategyAllowsUnit(entry, Str(row, "unit_id")))
                {
                    string fallback = Str(entry, "display_unit");
                    if (fallback.Length > 0) row.Set("unit_id", JNode.NewString(fallback));
                }
            }
            if (rows.Items.Count == 0) building.Remove("base_production");
        }

        /// <summary>某条策略是否允许产出这个兵种（`unit_ids` 为空 = 不限制）。</summary>
        private static bool StrategyAllowsUnit(JNode strategyEntry, string unitId)
        {
            List<string> ids = StrList(strategyEntry, "unit_ids");
            if (ids.Count == 0) return true;
            foreach (string id in ids)
            {
                if (string.Equals(id, unitId, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        /// <summary>这条策略是不是主动策略（active 需策略牌发动；passive 自动生效）。</summary>
        public bool IsActiveStrategy(string id)
        {
            JNode e = StrategyEntry(id);
            return e != null && Str(e, "trigger_mode") == "active";
        }

        /// <summary>
        /// 「每格产出」列对 `production.mode=base` 通用命令的**只读展示词**（CAMP_REFORGE_05B）：
        /// 人数由落点建筑的基础产量按星级决定，卡面不写死 → 显示「按建筑」，不是数字字段。
        /// </summary>
        public const string SpawnByBuildingText = "按建筑";

        private static bool IsSpawnByBuildingCell(string text) =>
            string.Equals((text ?? "").Trim(), SpawnByBuildingText, StringComparison.Ordinal);

        private static string SpawnCountText(JNode card)
        {
            JNode entries = card == null ? null : card.Get("spawn_entries");
            if (entries != null && entries.IsArray && entries.Items.Count > 0)
            {
                JNode first = entries.Items[0];
                if (first != null && first.IsObject)
                    return first.Get("count") == null ? "—" : Num(first, "count");
            }
            // CAMP_REFORGE_05A/05B：mode=base 的通用命令卡面没有固定人数（由落点建筑决定）→
            // 显示只读文字「按建筑」，人数去建筑页的「基础产量」列改。其余命令读第一条 entries。
            JNode prod = card == null ? null : card.Get("production");
            if (prod == null || !prod.IsObject) return "—";
            if (Str(prod, "mode") == "base") return SpawnByBuildingText;
            JNode pe = prod.Get("entries");
            if (pe == null || !pe.IsArray || pe.Items.Count == 0) return "—";
            JNode p0 = pe.Items[0];
            return p0 == null || !p0.IsObject || p0.Get("count") == null ? "—" : Num(p0, "count");
        }

        private static string WriteSpawnCount(JNode card, string text)
        {
            JNode entries = card == null ? null : card.Get("spawn_entries");
            if (entries != null && entries.IsArray && entries.Items.Count > 0)
            {
                JNode first = entries.Items[0];
                if (first == null || !first.IsObject) return "spawn_entries[0] 不是对象";
                if (first.Get("count") == null) return "spawn_entries[0] 没有 count 字段";
                return WriteNum(first, "count", text);
            }
            JNode prod = card == null ? null : card.Get("production");
            if (prod == null || !prod.IsObject) return "这张卡没有 spawn_entries（建造/通用卡不产兵）";
            if (Str(prod, "mode") == "base")
            {
                // 单元格往返（读 → 写回同一串）必须放行，否则整张表永远"保存失败"。
                // 「按建筑」是只读展示词，不是可写数字；写回同一串视为无改动。
                string raw = (text ?? "").Trim();
                if (raw == "—" || IsSpawnByBuildingCell(raw)) return null;
                return "这张牌是通用命令：人数由落点建筑的 base_production 按星级决定，卡面不许写死";
            }
            JNode pe = prod.Get("entries");
            if (pe == null || !pe.IsArray || pe.Items.Count == 0) return "production.entries 是空的";
            JNode p0 = pe.Items[0];
            if (p0 == null || !p0.IsObject) return "production.entries[0] 不是对象";
            return WriteNum(p0, "count", text);
        }

        /// <summary>
        /// CAMP_REFORGE_05A：建筑的**基础产量**（`base_production[]`）在表格里的读写。
        /// 读：`recruit:步兵 4/5/6`；写允许只写三档 `4/5/6`，也允许带 `recruit:alliance_footman 4/5/6`。
        /// 只改被写的那几个字段，未知字段（note 等）原样保留。
        /// </summary>
        private string BaseProductionText(JNode building)
        {
            JNode rows = building == null ? null : building.Get("base_production");
            if (rows == null || !rows.IsArray || rows.Items.Count == 0) return "—";
            var parts = new List<string>();
            foreach (JNode row in rows.Items)
            {
                if (row == null || !row.IsObject) continue;
                JNode counts = row.Get("counts");
                var vals = new List<string>();
                if (counts != null && counts.IsArray)
                {
                    foreach (JNode c in counts.Items) vals.Add(c == null ? "0" : c.AsString());
                }
                parts.Add(Str(row, "command") + ":" + UnitName(Str(row, "unit_id")) + " " + string.Join("/", vals));
            }
            return parts.Count == 0 ? "—" : string.Join("；", parts);
        }

        private string WriteBaseProduction(JNode building, string text)
        {
            if (building == null) return "内部错误：没有目标节点";
            string raw = (text ?? "").Trim();
            // 单元格往返（读 → 原样写回）必须放行：没有基础产量的建筑读出来就是「—」。
            if (raw == "—") return null;
            if (raw.Length == 0) return "基础产量不能清空（建筑接得了牌就必须产得出东西）";
            JNode rows = building.Get("base_production");
            if (rows == null || !rows.IsArray || rows.Items.Count == 0)
                return "这条建筑还没有 base_production 行（先在 JSON 里加一条，再用本列改三档）";
            JNode row = rows.Items[0];
            if (row == null || !row.IsObject) return "base_production[0] 不是对象";
            string body = raw;
            int space = raw.LastIndexOf(' ');
            if (space > 0 && raw.Contains("/"))
            {
                string head = raw.Substring(0, space).Trim();
                body = raw.Substring(space + 1).Trim();
                int colon = head.IndexOf(':');
                if (colon > 0)
                {
                    string cmd = head.Substring(0, colon).Trim();
                    string unit = head.Substring(colon + 1).Trim();
                    if (!TileStrategyOptions().Contains(cmd)) return "没注册过的地块策略：" + cmd;
                    row.Set("command", JNode.NewString(cmd));
                    // 兵种列显示的是中文名：非 id 一律当"没改"（往返安全），真改请写 ASCII id。
                    if (unit.Length > 0 && UnitIdsAll().Contains(unit)) row.Set("unit_id", JNode.NewString(unit));
                }
            }
            string[] seg = body.Split('/');
            if (seg.Length != 3) return "必须写三档：4/5/6（1★/2★/3★）";
            JNode counts = JNode.NewArray();
            foreach (string s in seg)
            {
                if (!TryParseNumber(s.Trim(), out double v) || Math.Abs(v - Math.Round(v)) > 1e-9 || v < 1 || v > 12)
                    return "每一档必须是 1~12 的整数（当前 " + s + "）";
                counts.Items.Add(JNode.NewNumber(((int)Math.Round(v)).ToString(CultureInfo.InvariantCulture)));
            }
            row.Set("counts", counts);
            return null;
        }

        private static string ProductionJsonText(JNode card)
        {
            JNode prod = card == null ? null : card.Get("production");
            if (prod == null || prod.Kind == JKind.Null) return "";
            return JsonDom.Write(prod);
        }

        private static string WriteProductionJson(JNode card, string text)
        {
            if (card == null) return "内部错误：没有目标节点";
            string raw = (text ?? "").Trim();
            if (raw.Length == 0)
            {
                card.Remove("production");
                return null;
            }
            JNode parsed = JsonDom.Parse(raw, out string error);
            if (parsed == null) return "production JSON 解析失败：" + error;
            if (!parsed.IsObject) return "production 必须是 JSON 对象";
            card.Set("production", parsed);
            return null;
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
            string displayProbe = (text ?? "").Trim();
            if (col.IsDisplayOnlyText != null && col.IsDisplayOnlyText(displayProbe))
            {
                // 只读展示词（如「按建筑」）：不按数字解析；写回同一词等于无改动。
                string same = col.Read(sheet.Rows[rowIndex]) ?? "";
                if (string.Equals(same.Trim(), displayProbe, StringComparison.Ordinal)) return null;
            }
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

        private static readonly string[] EntitySuffixes = { ".desc", ".tip", ".name", ".text", ".hint", ".info" };

        /// <summary>
        /// 把 key 归到七个分组（六大页 + 其余界面文案），并解出关联实体 id。
        /// 顺序有意义：**先认特例**（card.badge.* 是词条、tile.layer.* 是光环），
        /// 再认大类前缀 —— 否则 card.badge.power 会被当成 "卡牌 power" 混进卡牌文案。
        /// </summary>
        private static void ClassifyKey(TextRowInfo info)
        {
            string k = info.Key;
            if (k.StartsWith("card.badge.", StringComparison.Ordinal))
            {
                info.Group = "aura";
                info.EntityKind = "keyword";
                info.EntityId = StripEntity(k.Substring(11));
            }
            else if (k.StartsWith("tile.layer.", StringComparison.Ordinal))
            {
                info.Group = "aura";
                info.EntityKind = "aura";
                info.EntityId = StripEntity(k.Substring(11));
            }
            else if (k.StartsWith("status.", StringComparison.Ordinal))
            {
                info.Group = "aura";
                info.EntityKind = "status";
                info.EntityId = StripEntity(k.Substring(7));
            }
            else if (k.StartsWith("strategy.", StringComparison.Ordinal))
            {
                info.Group = "strategy";
                info.EntityKind = "strategy";
                info.EntityId = StripEntity(k.Substring(9));
            }
            else if (k.StartsWith("card.", StringComparison.Ordinal))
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
            else if (k.StartsWith("shell.", StringComparison.Ordinal) || k.StartsWith("editor.", StringComparison.Ordinal))
            {
                // 地图底壳编辑器 / 旧开发面板自己的提示语：玩家永远看不到，
                // 默认折叠在「含编辑器内部文案」开关后面（不然 470 行噪音会淹掉真正的运行时文案）。
                info.Group = "dev";
                info.EntityKind = "";
                info.EntityId = "";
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
                    // BATON_5 起意图在每名敌人自己的 intent_pool 里（旧扁平 intents[] 只剩只读兼容）。
                    JNode arr = ArrayOf(Enemies, "enemies");
                    if (arr == null) return null;
                    foreach (JNode body in arr.Items)
                    {
                        if (body == null || !body.IsObject) continue;
                        JNode pool = body.Get("intent_pool");
                        if (pool == null || !pool.IsArray) pool = body.Get("intents");
                        if (pool == null || !pool.IsArray) continue;
                        foreach (JNode it in pool.Items)
                        {
                            if (it == null || !it.IsObject) continue;
                            string iid = it.Get("intent_id") != null ? it.Get("intent_id").AsString()
                                : (it.Get("id") != null ? it.Get("id").AsString() : "");
                            if (iid == id)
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

        /// <summary>卡牌第一段产出的兵种 id（production.entries[0] 优先；旧 spawn_entries / unit 兜底）。</summary>
        private static string CardSpawnUnitId(JNode card)
        {
            if (card == null) return "";
            JNode prod = card.Get("production");
            if (prod != null && prod.IsObject)
            {
                JNode prodEntries = prod.Get("entries");
                if (prodEntries != null && prodEntries.IsArray && prodEntries.Items.Count > 0)
                {
                    JNode first = prodEntries.Items[0];
                    if (first != null && first.IsObject)
                    {
                        JNode uid = first.Get("unit_id");
                        if (uid != null && uid.AsString().Length > 0) return uid.AsString();
                    }
                }
            }
            JNode entries = card.Get("spawn_entries");
            if (entries != null && entries.IsArray && entries.Items.Count > 0)
            {
                JNode first = entries.Items[0];
                if (first != null && first.IsObject)
                {
                    JNode uid = first.Get("unit_id");
                    if (uid != null && uid.AsString().Length > 0) return uid.AsString();
                }
            }
            JNode legacy = card.Get("unit");
            return legacy != null ? legacy.AsString() : "";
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
                string unitId = CardSpawnUnitId(node);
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
            if (kind == "card")
            {
                string uid = CardSpawnUnitId(node);
                if (uid.Length > 0)
                {
                    JNode u = FindById(ArrayOf(Units, "units"), uid);
                    if (u != null) related["unit"] = (IReadOnlyDictionary<string, object>)u.ToPlain();
                }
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

            // 策略 / 光环 / 状态 / 词条不是 JSON 实体（它们只有文案行），没有变量上下文：
            // 直接原样显示模板，别把"找不到实体"当成错误糊在制作人脸上。
            bool isPlainText = kind.Length == 0 || kind == "strategy" || kind == "aura" || kind == "status" || kind == "keyword";
            if (isPlainText)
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
        // 自检探针（工作台 RunTabTraversal 读这两行；只改内存，不落盘）
        // ===================================================================
        /// <summary>
        /// 气泡文本「编辑 → 读回 → CSV 重解析 → 恢复」无损往返。
        /// 覆盖三件事：输入框真的能写、写进的是 bubble_text_key 那一行、恢复后其余行逐字段不变。
        /// </summary>
        public string RunBubbleRoundTripProbe()
        {
            if (EnemyEntries.Count == 0) return "FAIL 没有敌人数据";
            EnemyEntry enemy = EnemyEntries[0];
            IntentEntry intent = IntentAt(enemy, 0);
            if (intent == null) return "FAIL 第一名敌人没有意图";
            if (string.IsNullOrEmpty(intent.BubbleKey)) return "FAIL 气泡 key 为空";
            string original = EntityText(intent.BubbleKey);
            string before = CsvSnapshot();
            string probe = "无损往返气泡测试";
            string err = SetIntentText(enemy.Id, 0, "bubble", probe);
            if (err != null) return "FAIL 写入被拒：" + err;
            string read = EntityText(intent.BubbleKey);
            CsvDoc reparsed = CsvDoc.Parse(Csv.Serialize());
            int zh = reparsed.Column("zh");
            CsvRecord rec = reparsed.Find(intent.BubbleKey);
            string back = rec == null || zh < 0 ? "" : rec.Get(zh);
            string err2 = SetIntentText(enemy.Id, 0, "bubble", original);
            string after = CsvSnapshot();
            bool ok = read == probe && back == probe && err2 == null && before == after;
            return (ok ? "PASS" : "FAIL")
                + " key=" + intent.BubbleKey
                + " read=" + (read == probe ? "ok" : "bad")
                + " reparse=" + (back == probe ? "ok" : "bad")
                + " restore=" + (err2 == null && before == after ? "ok" : "bad");
        }

        /// <summary>敌人页数据探针：血量区间 / 意图专有名字 / 气泡与行动文案 / 定性图标 / 12 种新状态。</summary>
        public string RunEnemyDataProbe()
        {
            var fails = new List<string>();
            int intents = 0;
            foreach (EnemyEntry e in EnemyEntries)
            {
                if (e.HpMin < 1) fails.Add(e.Id + " hp_min<1");
                if (e.HpMax < e.HpMin) fails.Add(e.Id + " hp_max<hp_min");
                if (string.IsNullOrEmpty(e.DefeatKey) || EntityText(e.DefeatKey).Trim().Length == 0)
                    fails.Add(e.Id + " 失败气泡为空");
                foreach (IntentEntry it in e.Intents)
                {
                    intents++;
                    if (string.IsNullOrEmpty(it.IntentNameKey)) fails.Add(e.Id + "/" + it.Id + " 缺名字 key");
                    else if (EntityText(it.IntentNameKey).Trim().Length == 0) fails.Add(e.Id + "/" + it.Id + " 名字为空");
                    if (string.IsNullOrEmpty(it.BubbleKey) || EntityText(it.BubbleKey).Trim().Length == 0)
                        fails.Add(e.Id + "/" + it.Id + " 气泡为空");
                    if (string.IsNullOrEmpty(it.ActionKey) || EntityText(it.ActionKey).Trim().Length == 0)
                        fails.Add(e.Id + "/" + it.Id + " 行动为空");
                    JNode cats = it.Node.Get("categories");
                    int n = cats != null && cats.IsArray ? cats.Items.Count : 0;
                    if (n < 1 || n > 2) fails.Add(e.Id + "/" + it.Id + " 定性图标=" + n);
                }
            }
            List<string> sts = StsStatusIds();
            if (sts.Count < 12) fails.Add("新状态只有 " + sts.Count + " 种（应为 12）");
            foreach (string key in new[] { "card.badge.strategy", "card.badge.exhaust", "card.badge.power" })
            {
                if (EntityText(key).Trim().Length == 0) fails.Add("缺词条 " + key);
                if (EntityText(key + ".desc").Trim().Length == 0) fails.Add("缺词条说明 " + key + ".desc");
            }
            return (fails.Count == 0 ? "PASS" : "FAIL")
                + " enemies=" + EnemyEntries.Count + " intents=" + intents + " statuses=" + sts.Count
                + (fails.Count == 0 ? "" : " " + string.Join(" | ", fails));
        }

        /// <summary>CSV 全表快照（key|zh|en|note），用于证明"恢复后其它行一个字段都没变"。</summary>
        private string CsvSnapshot()
        {
            if (Csv == null) return "";
            int zh = Csv.Column("zh");
            int en = Csv.Column("en");
            int note = Csv.Column("note");
            var sb = new StringBuilder();
            foreach (CsvRecord r in Csv.Records)
            {
                sb.Append(r.Get(0)).Append('|').Append(r.Get(zh)).Append('|')
                    .Append(r.Get(en)).Append('|').Append(r.Get(note)).Append('\n');
            }
            return sb.ToString();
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
                        if (col.IsDisplayOnlyText != null && col.IsDisplayOnlyText(text)) continue;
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

            // 策略表：触发 / 对象 / 原子效果逐条校验（效果不是表格列，必须在保存前补这一道）
            JNode strategyEntries = StrategyEntries();
            if (strategyEntries != null)
            {
                foreach (JNode entry in strategyEntries.Items)
                {
                    if (entry == null || !entry.IsObject) continue;
                    string sid = Str(entry, "id");
                    string triggerMode = Str(entry, "trigger_mode");
                    if (triggerMode != "active" && triggerMode != "passive")
                        errors.Add("策略 " + sid + " 的触发方式非法：" + triggerMode);
                    string scope = Str(entry, "target_scope");
                    bool scopeOk = false;
                    foreach (string s in StrategyScopeIds)
                        if (s == scope) { scopeOk = true; break; }
                    if (!scopeOk) errors.Add("策略 " + sid + " 的策略对象非法：" + scope);
                    // CAMP_REFORGE_05B / BATON_09A：same_row_adjacent 必填合法目标能力；
                    // 可选能力作用域允许留空（不限能力）或填合法能力；其余作用域不许写。
                    string capability = Str(entry, "target_capability");
                    if (scope == "same_row_adjacent")
                    {
                        bool capOk = false;
                        foreach (string c in StrategyCapabilityIds)
                        {
                            if (c.Length > 0 && c == capability) { capOk = true; break; }
                        }
                        if (!capOk) errors.Add("策略 " + sid + " 用同排紧邻单格时必须选一个合法目标能力：" + capability);
                    }
                    else if (AllowsOptionalTargetCapability(scope))
                    {
                        if (capability.Length > 0)
                        {
                            bool capOk = false;
                            foreach (string c in StrategyCapabilityIds)
                                if (c.Length > 0 && c == capability) { capOk = true; break; }
                            if (!capOk) errors.Add("策略 " + sid + " 的目标能力非法：" + capability);
                        }
                    }
                    else if (capability.Length > 0)
                    {
                        errors.Add("策略 " + sid + " 当前作用域不支持目标能力（当前 " + scope + "）");
                    }
                    JNode effects = entry.Get("effects");
                    if (effects != null && effects.IsArray)
                    {
                        for (int i = 0; i < effects.Items.Count; i++)
                            errors.AddRange(ValidateStrategyEffect(sid, i, effects.Items[i]));
                    }
                }
            }
            // 建筑挂载：引用的策略必须存在；上场建筑至少挂一条
            JNode buildingList = ArrayOf(Planning, "buildings");
            if (buildingList != null)
            {
                foreach (JNode b in buildingList.Items)
                {
                    if (b == null || !b.IsObject) continue;
                    string bid = Str(b, "id");
                    List<string> mounted = StrList(b, "strategies");
                    if (Str(b, "kind") != "keep" && mounted.Count == 0)
                        errors.Add("建筑 " + bid + " 至少挂一条策略");
                    foreach (string sid in mounted)
                        if (StrategyEntry(sid) == null) errors.Add("建筑 " + bid + " 挂着未注册的策略：" + sid);
                }
            }

            // 敌人主从页（不在 Sheets 里，单独校验）
            foreach (EnemyEntry enemy in EnemyEntries)
            {
                if (enemy.HpMin < 1) errors.Add("敌人 " + enemy.Id + " 的血量下限必须 ≥ 1");
                if (enemy.HpMax < enemy.HpMin) errors.Add("敌人 " + enemy.Id + " 的血量下限大于上限");
                if (enemy.Intents.Count == 0) errors.Add("敌人 " + enemy.Id + " 的意图池是空的（至少留一条）");
                for (int i = 0; i < enemy.Intents.Count; i++)
                {
                    IntentEntry it = enemy.Intents[i];
                    if (string.IsNullOrEmpty(it.Id)) errors.Add("敌人 " + enemy.Id + " 第 " + (i + 1) + " 条意图没有 intent_id");
                    if (string.IsNullOrEmpty(it.IntentNameKey)) errors.Add("意图 " + it.Id + " 没有专有名字 key");
                    if (string.IsNullOrEmpty(it.BubbleKey)) errors.Add("意图 " + it.Id + " 没有气泡文案 key");
                    if (string.IsNullOrEmpty(it.ActionKey)) errors.Add("意图 " + it.Id + " 没有悬停行动文案 key");
                    JNode cats = it.Node.Get("categories");
                    if (cats == null || !cats.IsArray || cats.Items.Count == 0)
                        errors.Add("意图 " + it.Id + " 没有任何定性图标（攻击/防御/强化/负面至少选一个）");
                    else if (cats.Items.Count > 2)
                        errors.Add("意图 " + it.Id + " 的定性图标最多 2 个（当前 " + cats.Items.Count + " 个）");
                    JNode statuses = it.Node.Get("apply_statuses");
                    if (statuses != null && statuses.IsArray)
                    {
                        foreach (JNode s in statuses.Items)
                        {
                            if (s == null || !s.IsObject) continue;
                            string sid = Str(s, "status_id");
                            string target = Str(s, "target");
                            if (!AllStatusIds().Contains(sid))
                            {
                                errors.Add("意图 " + it.Id + " 施加了未注册状态：" + sid);
                                continue;
                            }
                            bool debuff = StatusIsDebuff(sid);
                            if (debuff && target != "player_army")
                                errors.Add("意图 " + it.Id + " 的负面状态 " + sid + " 只能施加给玩家");
                            if (!debuff && target != "enemy_army")
                                errors.Add("意图 " + it.Id + " 的强化状态 " + sid + " 只能施加给自身");
                        }
                    }
                }
            }
            // 文案闭环：玩家会读到的每一段都必须有中文（与 --check 用同一张清单）
            foreach (string miss in MissingTexts()) errors.Add("文案缺口：" + miss);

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

        /// <summary>一条策略效果的保存前校验（与 Model 的 StrategyEffect.IsValid 同一口径）。</summary>
        private List<string> ValidateStrategyEffect(string strategyId, int index, JNode e)
        {
            var errors = new List<string>();
            string tag = "策略 " + strategyId + " 第 " + (index + 1) + " 条效果";
            if (e == null || !e.IsObject)
            {
                errors.Add(tag + " 不是对象");
                return errors;
            }
            string op = Str(e, "op");
            // BATON_B：有显式三档就按三档校验（0 = 该档不生效），没有才看标量字段。
            JNode sv = e.Get("star_values");
            bool hasStar = sv != null && sv.IsArray && sv.Items.Count == 3;
            if (hasStar)
            {
                bool any = false;
                for (int i = 0; i < 3; i++)
                {
                    if (!TryParseInt(sv.Items[i] == null ? "" : sv.Items[i].AsString(), out int v)
                        || v < -99 || v > 99)
                    {
                        errors.Add(tag + " 的 " + (i + 1) + "★ 值必须是 -99~99 的整数");
                        continue;
                    }
                    if (v != 0) any = true;
                    if ((op == "bonus_spawn" || op == "external_add" || op == "grant_capability"
                         || op == "grant_unit_buff") && v < 0)
                        errors.Add(tag + " 的 " + (i + 1) + "★ 值不能为负");
                }
                if (!any) errors.Add(tag + " 的三档值不能全为 0");
            }
            switch (op)
            {
                case "bonus_spawn":
                    if (!UnitIdsAll().Contains(Str(e, "unit_id"))) errors.Add(tag + " 的兵种未登记：" + Str(e, "unit_id"));
                    if (!hasStar && (!TryParseInt(Num(e, "count"), out int c) || c < 1 || c > 99))
                        errors.Add(tag + " 的数量必须是 1~99");
                    break;
                case "external_add":
                    // CAMP_REFORGE_05A：农场给养 = 固定兵种 + 固定人数（一次正式征募响应一次）。
                    if (!UnitIdsAll().Contains(Str(e, "unit_id"))) errors.Add(tag + " 的兵种未登记：" + Str(e, "unit_id"));
                    if (!hasStar && (!TryParseInt(Num(e, "count"), out int ea) || ea < 1 || ea > 99))
                        errors.Add(tag + " 的外部追加数量必须是 1~99");
                    break;
                case "grant_capability":
                    // CAMP_REFORGE_05B：临时能力授予 = 已注册主动策略 + 兵种 + 三档产量档位。
                    if (!ActiveStrategyIds().Contains(Str(e, "capability")))
                        errors.Add(tag + " 的能力不是已注册主动策略：" + Str(e, "capability"));
                    if (!UnitIdsAll().Contains(Str(e, "unit_id")))
                        errors.Add(tag + " 的兵种未登记：" + Str(e, "unit_id"));
                    if (!hasStar && (!TryParseInt(Num(e, "count"), out int gc) || gc < 1 || gc > 99))
                        errors.Add(tag + " 的三档产量必须是 1~99");
                    break;
                case "bonus_spawn_count":
                case "cp_bonus":
                case "draw_bonus":
                    if (!hasStar && (!TryParseInt(Num(e, "count"), out int n) || n == 0 || n < -99 || n > 99))
                        errors.Add(tag + " 的追加数必须是 -99~99 且不为 0");
                    break;
                case "grant_unit_buff":
                    if (!AllStatusIds().Contains(Str(e, "status_id"))) errors.Add(tag + " 的状态未登记：" + Str(e, "status_id"));
                    if (!hasStar && (!TryParseInt(Num(e, "stacks"), out int s) || s < 1 || s > 99))
                        errors.Add(tag + " 的层数必须是 1~99");
                    break;
                case "range_add":
                    if (!hasStar && (!TryParseNumber(Num(e, "range_add"), out double r)
                        || Math.Abs(r) < 1e-9 || Math.Abs(r) > 9999))
                        errors.Add(tag + " 的射程加成必须是 -9999~9999 且不为 0");
                    break;
                default:
                    errors.Add(tag + " 的 op 未登记：" + op);
                    break;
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
                        CheckKeyRef(list, csv, body, "name_key");
                        CheckKeyRef(list, csv, body, "i18n_name");   // 旧键兼容
                        CheckKeyRef(list, csv, body, "desc_key");
                        JNode intents = body.Get("intent_pool");
                        if (intents == null || !intents.IsArray) intents = body.Get("intents");
                        if (intents == null || !intents.IsArray) continue;
                        foreach (JNode it in intents.Items)
                        {
                            if (it == null || !it.IsObject) continue;
                            CheckKeyRef(list, csv, it, "bubble_text_key");
                            CheckKeyRef(list, csv, it, "action_desc_key");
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
                JNode root = RootOf(docId);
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
        /// <summary>文档 id → 内存里的根节点（SaveAll / SerializeDoc 共用）。</summary>
        private JNode RootOf(string docId)
        {
            switch (docId)
            {
                case "units": return Units;
                case "planning": return Planning;
                case "enemies": return Enemies;
                case "status_effects": return Statuses;
                case "enchantments": return Enchantments;
                case "relics": return Relics;
                case "events": return Events;
                default: return null;
            }
        }

        public string SerializeDoc(string docId)
        {
            JNode root = RootOf(docId);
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
