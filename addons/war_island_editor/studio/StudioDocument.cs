#if TOOLS
using System;
using System.Collections.Generic;
using Godot;
using WarIsland.Model.Text;

namespace WarIsland.EditorStudio
{
    /// <summary>
    /// 数据工作台的 **Godot 门面**：把 <see cref="StudioModel"/> 的纯 C# 能力摊成 Variant 字典。
    ///
    /// 谁在用：
    ///   · 编辑器主屏的 <see cref="StudioRoot"/>（C# 直接用 Model，不绕门面）；
    ///   · <c>Tests/checks/check_all.gd</c> 的往返测试（GDScript 经 load().new() 拿到它）。
    ///
    /// 纪律：门面里**不写业务**，只做转发与装箱；所有判断都在 <see cref="StudioModel"/> / Model/Text。
    /// </summary>
    [GlobalClass]
    public partial class StudioDocument : RefCounted
    {
        public StudioModel Model = new StudioModel();

        /// <summary>测试用：把根目录指到临时夹具（.test_profile/…），别碰真实 Content。</summary>
        public void SetRoot(string root)
        {
            if (!string.IsNullOrEmpty(root)) Model.RootDir = root.Replace("\\", "/").TrimEnd('/');
        }

        public string RootPath() => Model.RootDir;

        public Godot.Collections.Dictionary Load()
        {
            bool ok = Model.LoadAll();
            return new Godot.Collections.Dictionary
            {
                { "ok", ok },
                { "error", Model.LoadError },
                { "revision", Model.Revision },
                { "sheets", SheetIds() },
                { "text_rows", Model.TextRows.Count },
            };
        }

        public Godot.Collections.Array SheetIds()
        {
            var arr = new Godot.Collections.Array();
            foreach (Sheet s in Model.Sheets) arr.Add(s.Id);
            return arr;
        }

        /// <summary>一张表的列定义（UI 画表头 / 测试断言列存在）。</summary>
        public Godot.Collections.Array Columns(string sheetId)
        {
            var arr = new Godot.Collections.Array();
            Sheet sheet = Model.SheetById(sheetId);
            if (sheet == null) return arr;
            foreach (TableColumn c in sheet.Columns)
            {
                var options = new Godot.Collections.Array();
                if (c.Type == CellType.Enum)
                {
                    foreach (string o in c.OptionList()) options.Add(o);
                }
                arr.Add(new Godot.Collections.Dictionary
                {
                    { "id", c.Id },
                    { "label", c.Label },
                    { "type", c.Type.ToString() },
                    { "min", c.Min },
                    { "max", c.Max },
                    { "multiline", c.Multiline },
                    { "options", options },
                });
            }
            return arr;
        }

        /// <summary>枚举列的候选值（测试断言"卡牌类型只有三个、地块策略来自注册表"）。</summary>
        public Godot.Collections.Array Options(string sheetId, string colId)
        {
            var arr = new Godot.Collections.Array();
            foreach (string o in Model.OptionsFor(sheetId, colId)) arr.Add(o);
            return arr;
        }

        /// <summary>读一条 ui.csv 文案（测试断言"改完名称真的落到了 csv"）。</summary>
        public string EntityText(string key) => Model.EntityText(key);

        /// <summary>star_tiers 里某个兵种的档位行（测试断言"改基础值后档位自动重算"）。</summary>
        public Godot.Collections.Dictionary StarTier(string unitId)
        {
            var d = new Godot.Collections.Dictionary();
            JNode root = Model.Planning;
            JNode tiers = root == null ? null : root.Get("star_tiers");
            JNode rows = tiers == null ? null : tiers.Get("tiers");
            if (rows == null || !rows.IsArray) return d;
            foreach (JNode r in rows.Items)
            {
                if (r == null || !r.IsObject) continue;
                JNode uid = r.Get("unit_id");
                if (uid == null || uid.AsString() != unitId) continue;
                d["role"] = r.Get("role") != null ? r.Get("role").AsString() : "";
                d["hp"] = Numbers(r.Get("hp"));
                d["attack"] = Numbers(r.Get("attack"));
                d["armor"] = Numbers(r.Get("armor"));
                return d;
            }
            return d;
        }

        private static Godot.Collections.Array Numbers(JNode arr)
        {
            var list = new Godot.Collections.Array();
            if (arr == null || !arr.IsArray) return list;
            foreach (JNode n in arr.Items) list.Add(n.AsDouble(0.0));
            return list;
        }

        /// <summary>一张表的行（id / 参考名 / 每个单元格的显示文本）。</summary>
        public Godot.Collections.Array Rows(string sheetId)
        {
            var arr = new Godot.Collections.Array();
            Sheet sheet = Model.SheetById(sheetId);
            if (sheet == null) return arr;
            for (int i = 0; i < sheet.Rows.Count; i++)
            {
                SheetRow row = sheet.Rows[i];
                var cells = new Godot.Collections.Dictionary();
                foreach (TableColumn c in sheet.Columns) cells[c.Id] = row.Cell(c);
                arr.Add(new Godot.Collections.Dictionary
                {
                    { "index", i },
                    { "id", row.Id },
                    { "ref", row.RefName },
                    { "tag", row.Tag },
                    { "enemy_id", row.EnemyId },
                    { "intent_index", row.IntentIndex },
                    { "cells", cells },
                });
            }
            return arr;
        }

        /// <summary>按 id 找行下标（测试与 UI 的"定位到某一行"都走它）。</summary>
        public int RowIndex(string sheetId, string id)
        {
            Sheet sheet = Model.SheetById(sheetId);
            if (sheet == null) return -1;
            for (int i = 0; i < sheet.Rows.Count; i++)
            {
                if (sheet.Rows[i].Id == id) return i;
            }
            return -1;
        }

        /// <summary>写一个单元格。<paramref name="row"/> 可以是行下标，也可以是 id（字符串）。</summary>
        public Godot.Collections.Dictionary SetCell(string sheetId, Variant row, string colId, string text)
        {
            int index = ResolveRow(sheetId, row);
            if (index < 0) return Fail("找不到行：" + row.ToString());
            string err = Model.SetCell(sheetId, index, colId, text);
            return err == null
                ? new Godot.Collections.Dictionary { { "ok", true }, { "error", "" }, { "revision", Model.Revision } }
                : Fail(err);
        }

        public Godot.Collections.Dictionary Cell(string sheetId, Variant row, string colId)
        {
            int index = ResolveRow(sheetId, row);
            Sheet sheet = Model.SheetById(sheetId);
            if (index < 0 || sheet == null || index >= sheet.Rows.Count) return Fail("找不到行");
            foreach (TableColumn c in sheet.Columns)
            {
                if (c.Id == colId) return new Godot.Collections.Dictionary { { "ok", true }, { "text", sheet.Rows[index].Cell(c) } };
            }
            return Fail("没有这一列");
        }

        private int ResolveRow(string sheetId, Variant row)
        {
            if (row.VariantType == Variant.Type.String) return RowIndex(sheetId, row.AsString());
            if (row.VariantType == Variant.Type.Int) return row.AsInt32();
            return -1;
        }

        /// <summary>改一条文案（lang = zh / en）。</summary>
        public Godot.Collections.Dictionary SetText(string key, string lang, string text)
        {
            string err = Model.SetText(key, lang, text);
            return err == null
                ? new Godot.Collections.Dictionary { { "ok", true }, { "error", "" }, { "revision", Model.Revision } }
                : Fail(err);
        }

        public Godot.Collections.Dictionary AddTextKey(string key, string zh, string en)
        {
            string err = Model.AddTextKey(key, zh, en);
            return err == null
                ? new Godot.Collections.Dictionary { { "ok", true }, { "error", "" } }
                : Fail(err);
        }

        /// <summary>取一条文案（lang = zh / en；缺列回退中文）。</summary>
        public Godot.Collections.Dictionary Text(string key, string lang)
        {
            if (Model.Csv == null) return Fail("ui.csv 未加载");
            CsvRecord rec = Model.Csv.Find(key);
            if (rec == null) return Fail("没有这一行：" + key);
            int col = Model.Csv.Column(lang);
            if (col < 0) col = Model.Csv.Column("zh");
            var d = new Godot.Collections.Dictionary { { "ok", true }, { "text", rec.Get(col) }, { "zh", rec.Get(Model.Csv.Column("zh")) }, { "en", rec.Get(Model.Csv.Column("en")) } };
            return d;
        }

        /// <summary>文案行清单（可按分组过滤：card / building / unit / enemy / general / all）。</summary>
        public Godot.Collections.Array TextRows(string group = "all")
        {
            var arr = new Godot.Collections.Array();
            foreach (TextRowInfo r in Model.TextRowsOf(group))
            {
                arr.Add(new Godot.Collections.Dictionary
                {
                    { "key", r.Key },
                    { "group", r.Group },
                    { "entity_kind", r.EntityKind },
                    { "entity_id", r.EntityId },
                    { "label", r.Label },
                    { "zh", r.Zh },
                    { "en", r.En },
                    { "note", r.Note },
                });
            }
            return arr;
        }

        /// <summary>实时成品预览（用**内存里的当前数值**替换 {变量}，带缺变量清单）。</summary>
        public Godot.Collections.Dictionary Preview(string key, string lang = "zh")
        {
            PreviewResult p = Model.Preview(key, lang);
            var unknown = new Godot.Collections.Array();
            foreach (string u in p.Unknown) unknown.Add(u);
            var used = new Godot.Collections.Array();
            foreach (string u in p.Used) used.Add(u);
            return new Godot.Collections.Dictionary
            {
                { "ok", p.Error.Length == 0 },
                { "error", p.Error },
                { "text", p.Text },
                { "unknown", unknown },
                { "used", used },
                { "runtime_vars", p.RuntimeVars },
            };
        }

        /// <summary>实体可引用变量芯片。</summary>
        public Godot.Collections.Array Chips(string kind, string id)
        {
            var arr = new Godot.Collections.Array();
            foreach (TextContexts.VarChip chip in Model.ChipsFor(kind, id))
            {
                arr.Add(new Godot.Collections.Dictionary
                {
                    { "name", chip.Name },
                    { "label", chip.Label },
                    { "value", chip.Value },
                });
            }
            return arr;
        }

        /// <summary>实体变量上下文（测试断言"改了 hp，上下文立刻变"用）。</summary>
        public Godot.Collections.Dictionary Context(string kind, string id)
        {
            string err;
            Dictionary<string, string> ctx = Model.ContextFor(kind, id, out err);
            var d = new Godot.Collections.Dictionary();
            foreach (var kv in ctx) d[kv.Key] = kv.Value;
            d["__error"] = err;
            return d;
        }

        /// <summary>保存前硬校验：任何一条都不许落盘。</summary>
        public Godot.Collections.Dictionary Validate()
        {
            var errors = new Godot.Collections.Array();
            foreach (string e in Model.ValidateForSave()) errors.Add(e);
            var warnings = new Godot.Collections.Array();
            foreach (string w in Model.Warnings()) warnings.Add(w);
            return new Godot.Collections.Dictionary
            {
                { "ok", errors.Count == 0 },
                { "errors", errors },
                { "warnings", warnings },
            };
        }

        /// <summary>写回。校验不过就直接拒绝（返回 ok=false + errors）。</summary>
        public Godot.Collections.Dictionary Save()
        {
            List<string> errors = Model.ValidateForSave();
            if (errors.Count > 0)
            {
                var arr = new Godot.Collections.Array();
                foreach (string e in errors) arr.Add(e);
                return new Godot.Collections.Dictionary { { "ok", false }, { "errors", arr }, { "paths", new Godot.Collections.Array() } };
            }
            List<string> paths = Model.SaveAll();
            var okArr = new Godot.Collections.Array();
            foreach (string p in paths) okArr.Add(p);
            return new Godot.Collections.Dictionary
            {
                { "ok", true },
                { "errors", new Godot.Collections.Array() },
                { "paths", okArr },
                { "dirty", Model.Dirty },
            };
        }

        /// <summary>内存里的 JSON / CSV 文本（测试：比对未暴露字段是否原样保留）。</summary>
        public string Serialize(string docId)
        {
            return docId == "csv" ? Model.SerializeCsv() : Model.SerializeDoc(docId);
        }

        /// <summary>读盘上的原始文本（测试：比对"没动过的字节"）。</summary>
        public string Original(string docId)
        {
            return Model.OriginalText(docId);
        }


        // ===================================================================
        // 敌人主从页（BATON_6）：GDScript 自检读这里
        // ===================================================================
        /// <summary>全部敌人：id / 中文名 / 本体血量 / 名字 key / 意图条数。</summary>
        public Godot.Collections.Array Enemies()
        {
            var arr = new Godot.Collections.Array();
            foreach (EnemyEntry e in Model.EnemyEntries)
            {
                arr.Add(new Godot.Collections.Dictionary
                {
                    { "id", e.Id },
                    { "name", Model.EntityText(e.NameKey) },
                    { "name_key", e.NameKey },
                    { "desc_key", e.DescKey },
                    { "max_hp", e.MaxHp },
                    { "hp_min", e.HpMin },
                    { "hp_max", e.HpMax },
                    { "faction", e.Faction },
                    { "intents", e.Intents.Count },
                });
            }
            return arr;
        }

        /// <summary>某名敌人的意图池：结构化载荷 + 两套文案 + 悬停行动的真实预览。</summary>
        public Godot.Collections.Array Intents(string enemyId)
        {
            var arr = new Godot.Collections.Array();
            EnemyEntry enemy = Model.EnemyById(enemyId);
            if (enemy == null) return arr;
            for (int i = 0; i < enemy.Intents.Count; i++)
            {
                IntentEntry it = enemy.Intents[i];
                var units = new Godot.Collections.Array();
                foreach (JNode u in ArrayItems(it.Node, "spawn_units"))
                {
                    units.Add(new Godot.Collections.Dictionary
                    {
                        { "unit_id", StrOf(u, "unit_id") },
                        { "count", IntOf(u, "count", 0) },
                        { "star", IntOf(u, "star", 1) },
                    });
                }
                var towers = new Godot.Collections.Array();
                foreach (JNode t in ArrayItems(it.Node, "spawn_towers"))
                {
                    towers.Add(new Godot.Collections.Dictionary
                    {
                        { "unit_id", StrOf(t, "unit_id") },
                        { "count", IntOf(t, "count", 0) },
                        { "star", IntOf(t, "star", 1) },
                    });
                }
                var statuses = new Godot.Collections.Array();
                foreach (JNode s in ArrayItems(it.Node, "apply_statuses"))
                {
                    statuses.Add(new Godot.Collections.Dictionary
                    {
                        { "status_id", StrOf(s, "status_id") },
                        { "stacks", IntOf(s, "stacks", 1) },
                        { "target", StrOf(s, "target") },
                        { "scope", StrOf(s, "scope") },
                    });
                }
                PreviewResult preview = Model.IntentPreview(enemyId, i);
                arr.Add(new Godot.Collections.Dictionary
                {
                    { "index", i },
                    { "id", it.Id },
                    { "intent_name_key", it.IntentNameKey },
                    { "intent_name", Model.EntityText(it.IntentNameKey) },
                    { "categories", CategoriesText(it.Node) },
                    { "bubble_key", it.BubbleKey },
                    { "bubble", Model.EntityText(it.BubbleKey) },
                    { "action_key", it.ActionKey },
                    { "action", Model.EntityText(it.ActionKey) },
                    { "preview", preview.Text },
                    { "preview_unknown", Join(preview.Unknown) },
                    { "units", units },
                    { "towers", towers },
                    { "statuses", statuses },
                });
            }
            return arr;
        }

        /// <summary>六页 + 敌人意图的文案需求清单（闭环自检的唯一真源）。</summary>
        public Godot.Collections.Array TextNeeds()
        {
            var arr = new Godot.Collections.Array();
            foreach (TextNeed n in Model.TextNeeds())
            {
                arr.Add(new Godot.Collections.Dictionary
                {
                    { "group", n.Group },
                    { "entity_id", n.EntityId },
                    { "name_key", n.NameKey },
                    { "desc_key", n.DescKey },
                    { "tip_key", n.TipKey },
                    { "usage", n.Usage },
                    { "page", n.Page },
                });
            }
            return arr;
        }

        /// <summary>文案缺口清单（空数组 = 100% 闭环）。</summary>
        public Godot.Collections.Array MissingTexts()
        {
            var arr = new Godot.Collections.Array();
            foreach (string miss in Model.MissingTexts()) arr.Add(miss);
            return arr;
        }

        /// <summary>新增一条格子策略（策略页的「＋ 新增」走这里）。返回新行下标。</summary>
        public Godot.Collections.Dictionary AddStrategy()
        {
            int index;
            string err = Model.AddStrategy(out index);
            return err == null
                ? new Godot.Collections.Dictionary { { "ok", true }, { "index", index } }
                : Fail(err);
        }

        /// <summary>删除一条格子策略（被引用时会拒绝）。</summary>
        public Godot.Collections.Dictionary RemoveStrategy(string id)
        {
            string err = Model.RemoveStrategy(id);
            return err == null
                ? new Godot.Collections.Dictionary { { "ok", true } }
                : Fail(err);
        }

        /// <summary>改敌人本体血量（单值；自检兼容入口）。</summary>
        public Godot.Collections.Dictionary SetEnemyHp(string enemyId, string text)
        {
            string err = Model.SetEnemyHp(enemyId, text);
            return err == null
                ? new Godot.Collections.Dictionary { { "ok", true }, { "error", "" } }
                : Fail(err);
        }

        /// <summary>改敌人血量区间（hp_min ~ hp_max；写反自动对调）。</summary>
        public Godot.Collections.Dictionary SetEnemyHpRange(string enemyId, string min, string max)
        {
            string err = Model.SetEnemyHpRange(enemyId, min, max);
            return err == null
                ? new Godot.Collections.Dictionary { { "ok", true }, { "error", "" } }
                : Fail(err);
        }

        /// <summary>改意图名字 / 气泡 / 行动文本（which = name / bubble / action）。</summary>
        public Godot.Collections.Dictionary SetIntentText(string enemyId, int index, string which, string text)
        {
            string err = Model.SetIntentText(enemyId, index, which, text);
            return err == null
                ? new Godot.Collections.Dictionary { { "ok", true }, { "error", "" } }
                : Fail(err);
        }

        /// <summary>建筑挂载 / 摘掉一条策略（工作台多选）。</summary>
        public Godot.Collections.Dictionary SetBuildingStrategy(string buildingId, string strategyId, bool on)
        {
            string err = Model.SetBuildingStrategy(buildingId, strategyId, on);
            return err == null
                ? new Godot.Collections.Dictionary { { "ok", true }, { "error", "" } }
                : Fail(err);
        }

        /// <summary>加一条策略效果（返回下标）。</summary>
        public Godot.Collections.Dictionary AddStrategyEffect(string strategyId, string op)
        {
            int index;
            string err = Model.AddStrategyEffect(strategyId, op, out index);
            return err == null
                ? new Godot.Collections.Dictionary { { "ok", true }, { "index", index } }
                : Fail(err);
        }

        public Godot.Collections.Dictionary RemoveStrategyEffect(string strategyId, int index)
        {
            string err = Model.RemoveStrategyEffect(strategyId, index);
            return err == null
                ? new Godot.Collections.Dictionary { { "ok", true } }
                : Fail(err);
        }

        public Godot.Collections.Dictionary SetStrategyEffect(string strategyId, int index, string field, string value)
        {
            string err = Model.SetStrategyEffect(strategyId, index, field, value);
            return err == null
                ? new Godot.Collections.Dictionary { { "ok", true } }
                : Fail(err);
        }

        /// <summary>BATON_B：写一条效果的某一档星级值（starIndex 0..2 = 1★/2★/3★）。</summary>
        public Godot.Collections.Dictionary SetStrategyStarValue(string strategyId, int index,
            int starIndex, string value)
        {
            string err = Model.SetStrategyStarValue(strategyId, index, starIndex, value);
            return err == null
                ? new Godot.Collections.Dictionary { { "ok", true } }
                : Fail(err);
        }

        /// <summary>气泡编辑写回无损探针（内存）。</summary>
        public string RunBubbleRoundTrip() => Model.RunBubbleRoundTripProbe();

        /// <summary>敌人数值 / 新状态 / 词条骨架探针。</summary>
        public string RunEnemyDataProbe() => Model.RunEnemyDataProbe();

        /// <summary>意图状态下拉可选的 12 种新 Buff/Debuff。</summary>
        public Godot.Collections.Array StsStatusIds()
        {
            var arr = new Godot.Collections.Array();
            foreach (string id in Model.StsStatusIds()) arr.Add(id);
            return arr;
        }

        /// <summary>改敌人中文名（写 ui.csv）。</summary>
        public Godot.Collections.Dictionary SetEnemyName(string enemyId, string text)
        {
            string err = Model.SetEnemyText(enemyId, "name", text);
            return err == null
                ? new Godot.Collections.Dictionary { { "ok", true }, { "error", "" } }
                : Fail(err);
        }

        /// <summary>新增一条意图（返回新下标；用于"新增 → 保存 → 还原"的往返用例）。</summary>
        public Godot.Collections.Dictionary AddIntent(string enemyId)
        {
            int index;
            string err = Model.AddIntent(enemyId, out index);
            return err == null
                ? new Godot.Collections.Dictionary { { "ok", true }, { "index", index } }
                : Fail(err);
        }

        public Godot.Collections.Dictionary RemoveIntent(string enemyId, int index)
        {
            string err = Model.RemoveIntent(enemyId, index);
            return err == null
                ? new Godot.Collections.Dictionary { { "ok", true } }
                : Fail(err);
        }

        /// <summary>改一条出兵/立塔载荷的数值（往返用例：改数量 → 保存 → 检查 JSON）。</summary>
        public Godot.Collections.Dictionary SetIntentSpawn(string enemyId, int index, string kind, int row,
            string field, string value)
        {
            string err = Model.SetIntentSpawn(enemyId, index, kind, row, field, value);
            return err == null
                ? new Godot.Collections.Dictionary { { "ok", true } }
                : Fail(err);
        }

        /// <summary>勾/取消一个定性图标。</summary>
        public Godot.Collections.Dictionary SetIntentCategory(string enemyId, int index, string category, bool on)
        {
            string err = Model.SetIntentCategory(enemyId, index, category, on);
            return err == null
                ? new Godot.Collections.Dictionary { { "ok", true } }
                : Fail(err);
        }

        private static IEnumerable<JNode> ArrayItems(JNode node, string key)
        {
            var list = new List<JNode>();
            JNode arr = node == null ? null : node.Get(key);
            if (arr == null || !arr.IsArray) return list;
            foreach (JNode item in arr.Items) if (item != null && item.IsObject) list.Add(item);
            return list;
        }

        private static string StrOf(JNode node, string key)
        {
            JNode v = node == null ? null : node.Get(key);
            return v == null ? "" : v.AsString();
        }

        private static int IntOf(JNode node, string key, int fallback)
        {
            JNode v = node == null ? null : node.Get(key);
            return v == null ? fallback : v.AsInt(fallback);
        }

        private static string CategoriesText(JNode intent)
        {
            JNode cats = intent == null ? null : intent.Get("categories");
            if (cats == null || !cats.IsArray) return "";
            var parts = new List<string>();
            foreach (JNode c in cats.Items)
                if (c != null) parts.Add(c.AsString());
            return string.Join("+", parts);
        }

        private static string Join(List<string> values)
        {
            return values == null || values.Count == 0 ? "" : string.Join(",", values);
        }

        public bool Dirty() => Model.Dirty;

        public int Revision() => Model.Revision;

        private static Godot.Collections.Dictionary Fail(string message)
        {
            return new Godot.Collections.Dictionary { { "ok", false }, { "error", message } };
        }
    }
}
#endif
