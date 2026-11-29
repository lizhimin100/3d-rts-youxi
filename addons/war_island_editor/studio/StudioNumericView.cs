#if TOOLS
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Godot;

namespace WarIsland.EditorStudio
{
    /// <summary>
    /// 工作区一：数值表（卡牌 / 单位 / 建筑 / 敌人与意图）。
    ///
    /// 用 Godot 原生 <see cref="Tree"/> 做表：列宽可拖、行虚拟化、单元格原地编辑都由引擎负责；
    /// 我们只负责"把单元格绑定到 JSON 的那一个字段"，以及把非法值染红。
    /// </summary>
    [Tool]
    public partial class StudioNumericView : VBoxContainer
    {
        private const float MaxNumber = 999999f;

        private StudioRoot _root;
        private Tree _tree;
        private Label _title;
        private Label _subtitle;
        private Label _hint;
        private string _sheetId = "";
        private string _filter = "";
        private int _sheetRows;

        public void Setup(StudioRoot root)
        {
            _root = root;
            Name = "numeric_view";
            AddThemeConstantOverride("separation", 0);
            SizeFlagsHorizontal = SizeFlags.ExpandFill;
            SizeFlagsVertical = SizeFlags.ExpandFill;

            var head = StudioSkin.PanelBox(StudioSkin.Bg, StudioSkin.StrokeSoft, 0, 20f, 6f);
            head.CustomMinimumSize = new Vector2(0, 52);
            var h = StudioSkin.HBox(14);
            head.AddChild(h);
            var titles = StudioSkin.VBox(0);
            titles.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            _title = StudioSkin.Label("", StudioSkin.FontTitle, StudioSkin.Text);
            _subtitle = StudioSkin.Caption("", StudioSkin.Dim);
            titles.AddChild(_title);
            titles.AddChild(_subtitle);
            h.AddChild(titles);
            h.AddChild(StudioSkin.Spacer());
            _hint = StudioSkin.Caption("", StudioSkin.Dim);
            _hint.HorizontalAlignment = HorizontalAlignment.Right;
            _hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _hint.CustomMinimumSize = new Vector2(420, 0);
            h.AddChild(_hint);
            AddChild(head);

            _tree = new Tree
            {
                Name = "numeric_tree",
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ExpandFill,
                HideRoot = true,
                ColumnTitlesVisible = true,
                SelectMode = Tree.SelectModeEnum.Row,
                AllowReselect = true,
                ScrollHorizontalEnabled = true,
                ScrollVerticalEnabled = true,
                FocusMode = FocusModeEnum.None,
            };
            _tree.AddThemeStyleboxOverride("panel", StudioSkin.Box(StudioSkin.CardDeep, StudioSkin.StrokeSoft, 0, 0, 0f, 0f));
            _tree.AddThemeStyleboxOverride("title_button_normal", StudioSkin.Box(StudioSkin.Card, StudioSkin.StrokeSoft, 0, 0, 10f, 6f));
            _tree.AddThemeColorOverride("title_button_font_color", StudioSkin.Sub);
            _tree.AddThemeFontSizeOverride("title_button_font_size", StudioSkin.FontSmall);
            _tree.AddThemeConstantOverride("draw_guides", 1);
            _tree.AddThemeConstantOverride("v_separation", 6);
            _tree.ItemEdited += OnItemEdited;
            AddChild(_tree);

            var footer = StudioSkin.PanelBox(StudioSkin.Bg, StudioSkin.StrokeSoft, 0, 20f, 4f);
            footer.CustomMinimumSize = new Vector2(0, 26);
            footer.AddChild(StudioSkin.Caption(
                "双击数值单元格直接改 · 红字 = 非法值（保存会被拦下） · id / 参考名 / 类型 只读", StudioSkin.Dim));
            AddChild(footer);
        }

        public void ShowSheet(string sheetId)
        {
            _sheetId = sheetId;
            Rebuild();
        }

        public void ApplyFilter(string text)
        {
            if (_filter == (text ?? "")) return;
            _filter = text ?? "";
            Rebuild();
        }

        private Sheet Current => _root?.Doc?.Model?.SheetById(_sheetId);

        public void Rebuild()
        {
            Sheet sheet = Current;
            if (sheet == null || _tree == null) return;

            _title.Text = sheet.Title;
            _subtitle.Text = sheet.Subtitle + "   ·   " + sheet.Rows.Count + " 行";
            _hint.Text = HintFor(sheet);

            _tree.Clear();
            _tree.Columns = sheet.Columns.Count;
            for (int c = 0; c < sheet.Columns.Count; c++)
            {
                TableColumn col = sheet.Columns[c];
                _tree.SetColumnTitle(c, col.Label);
                _tree.SetColumnCustomMinimumWidth(c, (int)col.Width);
                _tree.SetColumnExpand(c, col.Id == sheet.Columns[sheet.Columns.Count - 1].Id);
                _tree.SetColumnClipContent(c, true);
                _tree.SetColumnTitleAlignment(c, HorizontalAlignment.Left);
            }

            TreeItem rootItem = _tree.CreateItem();
            string filter = _filter.Trim().ToLowerInvariant();
            _sheetRows = 0;
            for (int i = 0; i < sheet.Rows.Count; i++)
            {
                SheetRow row = sheet.Rows[i];
                if (filter.Length > 0 && !Matches(sheet, row, filter)) continue;
                TreeItem item = _tree.CreateItem(rootItem);
                item.SetMetadata(0, i);
                for (int c = 0; c < sheet.Columns.Count; c++)
                {
                    TableColumn col = sheet.Columns[c];
                    string text = row.Cell(col);
                    // 顺序要紧：Range 单元格的 SetRangeConfig 会把值重置成 0，
                    // 所以必须先配模式/区间，再把真值写进文本。
                    BindCell(item, c, col, text);
                    item.SetText(c, text);
                    if (col.Type == CellType.Readonly && c > 0) item.SetCustomColor(c, StudioSkin.Sub);
                }
                if (_sheetRows % 2 == 1)
                {
                    for (int c = 0; c < sheet.Columns.Count; c++) item.SetCustomBgColor(c, StudioSkin.RowAlt);
                }
                _sheetRows++;
            }
            RefreshValidation();
            _root?.UpdateStatus();
        }

        private static string HintFor(Sheet sheet)
        {
            if (sheet.Id == "cards") return "cost = 出牌消耗 CP；spawn_count（JSON 里叫 units）= 每格产出人数；count = 牌堆份数";
            if (sheet.Id == "units") return "hp ≥ 1 · atk / armor ≥ 0 · pop_weight 三个星级用 / 分隔";
            if (sheet.Id == "buildings") return "aura 两列改的是 effects[0].effect（没有 effects 的建筑只读）";
            return "intent_numeric_value 会自动落到这条意图真实携带的字段（squads / towers / block / stacks）";
        }

        private static bool Matches(Sheet sheet, SheetRow row, string filter)
        {
            var sb = new StringBuilder();
            sb.Append(row.Id).Append(' ').Append(row.RefName).Append(' ').Append(row.Tag).Append(' ').Append(row.EnemyId);
            foreach (TableColumn col in sheet.Columns) sb.Append(' ').Append(row.Cell(col));
            return sb.ToString().ToLowerInvariant().Contains(filter);
        }

        private void BindCell(TreeItem item, int column, TableColumn col, string text)
        {
            switch (col.Type)
            {
                case CellType.Integer:
                case CellType.Float:
                {
                    bool isInt = col.Type == CellType.Integer;
                    float step = isInt ? 1f : 0.1f;
                    float min = (float)Math.Max(col.Min, isInt ? 0 : 0);
                    item.SetCellMode(column, TreeItem.TreeCellMode.Range);
                    item.SetRangeConfig(column, min, MaxNumber, step, false);
                    item.SetEditable(column, true);
                    item.SetSelectable(column, true);
                    item.SetTooltipText(column, col.Label + (string.IsNullOrEmpty(col.Hint) ? "" : "\n" + col.Hint));
                    break;
                }
                case CellType.Bool:
                    item.SetCellMode(column, TreeItem.TreeCellMode.Check);
                    item.SetEditable(column, true);
                    item.SetSelectable(column, true);
                    item.SetChecked(column, text == "1");
                    item.SetTooltipText(column, col.Label + (string.IsNullOrEmpty(col.Hint) ? "" : "\n" + col.Hint));
                    break;
                case CellType.NumArray:
                    item.SetCellMode(column, TreeItem.TreeCellMode.String);
                    item.SetEditable(column, true);
                    item.SetSelectable(column, true);
                    item.SetTooltipText(column, col.Label + (string.IsNullOrEmpty(col.Hint) ? "" : "\n" + col.Hint));
                    break;
                default:
                    item.SetCellMode(column, TreeItem.TreeCellMode.String);
                    item.SetEditable(column, false);
                    item.SetSelectable(column, true);
                    break;
            }
        }

        private void OnItemEdited()
        {
            Sheet sheet = Current;
            TreeItem item = _tree.GetEdited();
            if (sheet == null || item == null) return;
            int column = _tree.GetEditedColumn();
            if (column < 0 || column >= sheet.Columns.Count) return;
            TableColumn col = sheet.Columns[column];
            if (col.Type == CellType.Readonly) return;

            Variant meta = item.GetMetadata(0);
            int rowIndex = meta.VariantType == Variant.Type.Int ? meta.AsInt32() : -1;
            if (rowIndex < 0 || rowIndex >= sheet.Rows.Count) return;

            string text;
            if (col.Type == CellType.Bool)
            {
                text = item.IsChecked(column) ? "1" : "0";
            }
            else if (col.Type == CellType.Integer || col.Type == CellType.Float)
            {
                double v = item.GetRange(column);
                text = col.Type == CellType.Integer
                    ? ((long)Math.Round(v)).ToString(CultureInfo.InvariantCulture)
                    : v.ToString("0.##", CultureInfo.InvariantCulture);
            }
            else
            {
                text = item.GetText(column);
            }

            string error = _root.Doc.Model.SetCell(sheet.Id, rowIndex, col.Id, text);
            SheetRow row = sheet.Rows[rowIndex];
            if (error != null)
            {
                // 拒绝：把单元格改回内存里的真值，并把原因写在 tooltip 里
                item.SetText(column, row.Cell(col));
                if (col.Type == CellType.Bool) item.SetChecked(column, row.Cell(col) == "1");
                item.SetCustomColor(column, StudioSkin.Red);
                item.SetTooltipText(column, "✘ " + error);
                _root.SetStatus("拒绝编辑：" + error, StudioSkin.Red);
                return;
            }

            item.SetText(column, row.Cell(col));
            item.SetCustomColor(column, StudioSkin.Text);
            item.SetTooltipText(column, col.Label + (string.IsNullOrEmpty(col.Hint) ? "" : "\n" + col.Hint));
            _root.OnModelEdited();
            _root.SetStatus("已改 " + sheet.Title + " · " + row.Id + " · " + col.Label + " → " + row.Cell(col) + "（未保存）", StudioSkin.Gold);
            _root.RefreshPreviewsForEntity(sheet.Id, row);
        }

        /// <summary>当前过滤后实际列出的行数（自检用：验证搜索真的在过滤）。</summary>
        public int ListedRows() => _sheetRows;

        /// <summary>重新扫一遍：非法值染红 + tooltip 写明原因（保存前的可视化守卫）。</summary>
        public void RefreshValidation()
        {
            Sheet sheet = Current;
            if (sheet == null || _tree == null) return;
            TreeItem rootItem = _tree.GetRoot();
            if (rootItem == null) return;
            foreach (TreeItem item in rootItem.GetChildren())
            {
                Variant meta = item.GetMetadata(0);
                int rowIndex = meta.VariantType == Variant.Type.Int ? meta.AsInt32() : -1;
                if (rowIndex < 0 || rowIndex >= sheet.Rows.Count) continue;
                SheetRow row = sheet.Rows[rowIndex];
                for (int c = 0; c < sheet.Columns.Count; c++)
                {
                    TableColumn col = sheet.Columns[c];
                    if (col.Type == CellType.Readonly || col.Type == CellType.Bool) continue;
                    string text = row.Cell(col);
                    string problem = CheckCell(col, text);
                    if (problem == null)
                    {
                        item.SetCustomColor(c, col.Type == CellType.NumArray ? StudioSkin.Cyan : StudioSkin.Text);
                        item.SetTooltipText(c, col.Label + (string.IsNullOrEmpty(col.Hint) ? "" : "\n" + col.Hint));
                    }
                    else
                    {
                        item.SetCustomColor(c, StudioSkin.Red);
                        item.SetTooltipText(c, "✘ " + problem);
                    }
                }
            }
        }

        private static string CheckCell(TableColumn col, string text)
        {
            if (string.IsNullOrEmpty(text) || text == "—") return null;
            if (col.Type == CellType.NumArray)
            {
                string[] parts = text.Split('/');
                foreach (string p in parts)
                {
                    double v;
                    if (!double.TryParse(p.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) || v < 0)
                        return "每一项都必须是非负数字：" + text;
                }
                if (parts.Length != 3) return "必须正好 3 项（1/2/3 星）：" + text;
                return null;
            }
            double value;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return "不是数字：" + text;
            if (value < col.Min) return "必须 ≥ " + col.Min + "（当前 " + text + "）";
            if (col.Type == CellType.Integer && Math.Abs(value - Math.Round(value)) > 1e-9) return "必须是整数：" + text;
            return null;
        }
    }
}
#endif
