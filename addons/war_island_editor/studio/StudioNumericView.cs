#if TOOLS
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Godot;

namespace WarIsland.EditorStudio
{
    /// <summary>
    /// 工作区一：数值表（卡牌 / 单位与塔 / 建筑 / 敌人与意图）。
    ///
    /// 用 Godot 原生 <see cref="Tree"/> 做表：列宽可拖、行虚拟化、单元格原地编辑都由引擎负责；
    /// 我们只负责"把单元格绑定到 JSON 的那一个字段"，以及把非法值染红。
    ///
    /// 2026-12-04 BATON_03B / 04：表格下面多了一条 **行编辑器**（选中一行才出现）——
    /// 枚举字段（card_type / formation_tier / tile_strategy）用真 <see cref="OptionButton"/>，
    /// 文案字段（名称 / 说明）用 <see cref="LineEdit"/> / <see cref="TextEdit"/>，
    /// CP 用 <see cref="SpinBox"/>。这样策划不用记值，也打不出 typo。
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

        // ---- 行编辑器 ----
        private PanelContainer _editorPanel;
        private Label _editorTitle;
        private Label _editorNote;
        private HFlowContainer _editorFields;
        private int _selectedRow = -1;
        private bool _bindingEditor;
        /// <summary>表格本身的具名接线（ItemEdited / ItemSelected）。</summary>
        private readonly StudioWires _wires = new StudioWires();
        /// <summary>行编辑器控件的具名接线：每次重建字段先整体断开，避免死委托留在旧控件上。</summary>
        private readonly StudioWires _fieldWires = new StudioWires();

        public override void _ExitTree()
        {
            _fieldWires.UnwireAll();
            _wires.UnwireAll();
            base._ExitTree();
        }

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
            _wires.Wire(_tree, Tree.SignalName.ItemEdited, new Callable(this, MethodName.OnItemEdited));
            _wires.Wire(_tree, Tree.SignalName.ItemSelected, new Callable(this, MethodName.OnRowSelected));
            AddChild(_tree);
            AddChild(BuildEditorPanel());

            var footer = StudioSkin.PanelBox(StudioSkin.Bg, StudioSkin.StrokeSoft, 0, 20f, 4f);
            footer.CustomMinimumSize = new Vector2(0, 26);
            footer.AddChild(StudioSkin.Caption(
                "双击数值单元格直接改 · 选中一行后在下方「行编辑器」改名称 / 下拉 / 长文本 / CP · 红字 = 非法值（保存会被拦下）",
                StudioSkin.Dim));
            AddChild(footer);
        }

        // ===================================================================
        // 行编辑器（选中一行才出现）
        // ===================================================================
        private Control BuildEditorPanel()
        {
            _editorPanel = StudioSkin.PanelBox(StudioSkin.Panel, StudioSkin.Stroke, 0, 16f, 6f);
            _editorPanel.Name = "row_editor";
            _editorPanel.CustomMinimumSize = new Vector2(0, 104);
            var v = StudioSkin.VBox(3);
            _editorPanel.AddChild(v);

            var head = StudioSkin.HBox(10);
            _editorTitle = StudioSkin.Label("行编辑器", StudioSkin.FontBody, StudioSkin.Gold);
            head.AddChild(_editorTitle);
            _editorNote = StudioSkin.Caption("选中一行后，这里出现名称 / 下拉 / 长文本 / CP 的编辑控件", StudioSkin.Dim);
            _editorNote.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _editorNote.ClipText = true;
            head.AddChild(_editorNote);
            v.AddChild(head);

            _editorFields = new HFlowContainer();
            _editorFields.Name = "row_editor_fields";
            _editorFields.AddThemeConstantOverride("h_separation", 14);
            _editorFields.AddThemeConstantOverride("v_separation", 6);
            v.AddChild(_editorFields);
            return _editorPanel;
        }

        private void OnRowSelected()
        {
            int row = SelectedRowIndex();
            if (row < 0) return;
            _selectedRow = row;
            BuildEditorFields();
        }

        private int SelectedRowIndex()
        {
            TreeItem item = _tree.GetSelected();
            if (item == null) return -1;
            Variant meta = item.GetMetadata(0);
            return meta.VariantType == Variant.Type.Int ? meta.AsInt32() : -1;
        }

        private void BuildEditorFields()
        {
            Sheet sheet = Current;
            if (sheet == null || _editorFields == null) return;
            // 先摘下来再 QueueFree：QueueFree 是**帧末**才删，只调它会让 GetChildCount()
            // 在同一帧里翻倍（截图探针会读到 fields=6 这种假读数）。
            _fieldWires.UnwireAll();
            foreach (Node child in _editorFields.GetChildren())
            {
                _editorFields.RemoveChild(child);
                child.QueueFree();
            }
            if (_selectedRow < 0 || _selectedRow >= sheet.Rows.Count)
            {
                _editorTitle.Text = "行编辑器";
                _editorNote.Text = "选中一行后，这里出现名称 / 下拉 / 长文本 / CP 的编辑控件";
                return;
            }
            SheetRow row = sheet.Rows[_selectedRow];
            _editorTitle.Text = "行编辑器 · " + row.Id;
            _editorNote.Text = sheet.Title + " · 第 " + (_selectedRow + 1) + " 行（改动只进内存，点「保存全部」才落盘）";
            _bindingEditor = true;
            foreach (TableColumn col in sheet.Columns)
            {
                if (col.Type == CellType.Enum)
                {
                    _editorFields.AddChild(BuildEnumField(sheet, row, col));
                }
                else if (col.Type == CellType.Text)
                {
                    _editorFields.AddChild(BuildTextField(sheet, row, col));
                }
                else if (col.Id == "cost")
                {
                    _editorFields.AddChild(BuildCostField(sheet, row, col));
                }
            }
            _bindingEditor = false;
        }

        private Control BuildEnumField(Sheet sheet, SheetRow row, TableColumn col)
        {
            var box = StudioSkin.VBox(1);
            var label = StudioSkin.Caption(col.Label + "（下拉）", StudioSkin.Sub);
            box.AddChild(label);
            var opt = new OptionButton
            {
                Name = "opt_" + col.Id,
                CustomMinimumSize = new Vector2(Math.Max(col.Width, 132f), 30),
                FocusMode = FocusModeEnum.None,
            };
            List<string> options = col.OptionList();
            string cur = row.Cell(col);
            for (int i = 0; i < options.Count; i++)
            {
                opt.AddItem(options[i], i);
                if (options[i] == cur) opt.Selected = i;
            }
            if (cur.Length > 0 && options.IndexOf(cur) < 0)
            {
                // 磁盘上的值不在候选里：原样显示出来（红色），让策划看见问题而不是被静默吞掉
                opt.AddItem(cur + "（未注册）", options.Count);
                opt.Selected = options.Count;
            }
            // 具名绑定：参数（行号 + 列 id）放在 StudioRelay 字段里，原生 Callable 指向它的具名方法；
            // Sheet / TableColumn 在回调里按当前表重新解析（它们不是 GodotObject，不塞 Variant）。
            int rowIndex = _selectedRow;
            string columnId = col.Id;
            _fieldWires.Wire(opt, OptionButton.SignalName.ItemSelected,
                new StudioRelay { LongHandler = index => OnEnumFieldSelected(index, rowIndex, columnId) }, "FireLong");
            box.AddChild(opt);
            return box;
        }

        private Control BuildTextField(Sheet sheet, SheetRow row, TableColumn col)
        {
            var box = StudioSkin.VBox(1);
            box.AddChild(StudioSkin.Caption(col.Label + "（ui.csv）", StudioSkin.Sub));
            string cur = row.Cell(col);
            // 实时成品预览：与「说明文案」工作区同一个解析器（Model/Text/TextTemplateResolver），
            // 用的是内存里的当前数值 —— 在单位表改一个 hp，这里的 {hp} 立刻变。
            Label preview = null;
            if (col.TextKey != null)
            {
                preview = StudioSkin.Label("", StudioSkin.FontSmall, StudioSkin.Dim);
                preview.Name = "preview_" + col.Id;
                preview.CustomMinimumSize = new Vector2(Math.Max(col.Width, 280f), 0);
                preview.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                preview.MaxLinesVisible = 2;
                preview.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            }
            if (col.Multiline)
            {
                var edit = new TextEdit
                {
                    Name = "txt_" + col.Id,
                    CustomMinimumSize = new Vector2(Math.Max(col.Width, 280f), 48),
                    WrapMode = TextEdit.LineWrappingMode.Boundary,
                    ScrollFitContentHeight = false,
                    Text = cur,
                };
                edit.AddThemeFontSizeOverride("font_size", StudioSkin.FontSmall);
                int rowIndex = _selectedRow;
                string columnId = col.Id;
                _fieldWires.Wire(edit, TextEdit.SignalName.TextChanged,
                    new StudioRelay { Handler = () => OnTextFieldChanged(rowIndex, columnId) });
                _fieldWires.Wire(edit, Control.SignalName.FocusExited,
                    new StudioRelay { Handler = () => OnTextFieldFocusExited(rowIndex, columnId) });
                box.AddChild(edit);
            }
            else
            {
                var edit = new LineEdit
                {
                    Name = "txt_" + col.Id,
                    CustomMinimumSize = new Vector2(Math.Max(col.Width, 180f), 30),
                    Text = cur,
                };
                int rowIndex = _selectedRow;
                string columnId = col.Id;
                _fieldWires.Wire(edit, LineEdit.SignalName.TextSubmitted,
                    new StudioRelay { TextHandler = text => OnLineFieldSubmitted(text, rowIndex, columnId) }, "FireText");
                _fieldWires.Wire(edit, Control.SignalName.FocusExited,
                    new StudioRelay { Handler = () => OnLineFieldFocusExited(rowIndex, columnId) });
                box.AddChild(edit);            }
            if (preview != null)
            {
                box.AddChild(preview);
                RefreshPreview(preview, col, row);
            }
            return box;
        }

        /// <summary>把一条文案的实时成品预览刷进 label（空模板 / 缺变量都有明确颜色）。</summary>
        private void RefreshPreview(Label label, TableColumn col, SheetRow row)
        {
            if (label == null || col.TextKey == null) return;
            string key = col.TextKey(row);
            PreviewResult p = _root.Doc.Model.Preview(key, "zh");
            if (p.Error.Length > 0)
            {
                label.Text = "预览：" + p.Error;
                label.AddThemeColorOverride("font_color", StudioSkin.Gold);
                return;
            }
            label.Text = "预览：" + (p.Text.Length == 0 ? "（空模板）" : p.Text);
            bool bad = p.Unknown.Count > 0 && !p.RuntimeVars;
            label.AddThemeColorOverride("font_color", bad ? StudioSkin.Red : StudioSkin.Dim);
            label.TooltipText = p.Used.Count > 0 ? "用到变量：" + string.Join(", ", p.Used.ToArray()) : "";
        }

        private Control BuildCostField(Sheet sheet, SheetRow row, TableColumn col)
        {
            var box = StudioSkin.VBox(1);
            box.AddChild(StudioSkin.Caption("CP 消耗（0.." + (int)col.Max + "）", StudioSkin.Sub));
            var spin = new SpinBox
            {
                Name = "spin_" + col.Id,
                MinValue = col.Min,
                MaxValue = col.Max,
                Step = 1,
                Value = ParseOr(row.Cell(col), 0),
                CustomMinimumSize = new Vector2(110, 30),
                AllowGreater = false,
                AllowLesser = false,
            };
            int spinRow = _selectedRow;
            string spinCol = col.Id;
            _fieldWires.Wire(spin, SpinBox.SignalName.ValueChanged,
                new StudioRelay { DoubleHandler = v => OnCostFieldChanged(v, spinRow, spinCol) }, "FireDouble");
            box.AddChild(spin);
            return box;
        }

        // ===================================================================
        // 行编辑器具名回调（信号参数在前、Bind 的「行号 + 列 id」在后）
        // ===================================================================
        private TableColumn ColumnById(Sheet sheet, string colId)
        {
            if (sheet == null || string.IsNullOrEmpty(colId)) return null;
            foreach (TableColumn c in sheet.Columns)
            {
                if (string.Equals(c.Id, colId, StringComparison.Ordinal)) return c;
            }
            return null;
        }

        private T FieldOf<T>(string prefix, string colId) where T : class
        {
            if (_editorFields == null || string.IsNullOrEmpty(colId)) return null;
            Node hit = _editorFields.FindChild(prefix + colId, true, false);
            return hit as T;
        }

        private void OnEnumFieldSelected(long index, int rowIndex, string colId)
        {
            if (_bindingEditor) return;
            Sheet sheet = Current;
            TableColumn col = ColumnById(sheet, colId);
            OptionButton opt = FieldOf<OptionButton>("opt_", colId);
            if (sheet == null || col == null || opt == null) return;
            _selectedRow = rowIndex;
            string pick = opt.GetItemText((int)index).Replace("（未注册）", "");
            ApplyEdit(sheet, col, pick, "下拉");
        }

        private void OnTextFieldChanged(int rowIndex, string colId)
        {
            if (_bindingEditor) return;
            Sheet sheet = Current;
            TableColumn col = ColumnById(sheet, colId);
            TextEdit edit = FieldOf<TextEdit>("txt_", colId);
            if (sheet == null || col == null || edit == null) return;
            _selectedRow = rowIndex;
            ApplyEdit(sheet, col, edit.Text, "说明", false);
            if (rowIndex >= 0 && rowIndex < sheet.Rows.Count)
            {
                Label preview = FieldOf<Label>("preview_", colId);
                if (preview != null) RefreshPreview(preview, col, sheet.Rows[rowIndex]);
            }
        }

        private void OnTextFieldFocusExited(int rowIndex, string colId)
        {
            Sheet sheet = Current;
            TableColumn col = ColumnById(sheet, colId);
            TextEdit edit = FieldOf<TextEdit>("txt_", colId);
            if (sheet == null || col == null || edit == null) return;
            _selectedRow = rowIndex;
            ApplyEdit(sheet, col, edit.Text, "说明");
        }

        private void OnLineFieldSubmitted(string text, int rowIndex, string colId)
        {
            Sheet sheet = Current;
            TableColumn col = ColumnById(sheet, colId);
            if (sheet == null || col == null) return;
            _selectedRow = rowIndex;
            ApplyEdit(sheet, col, text, "名称");
        }

        private void OnLineFieldFocusExited(int rowIndex, string colId)
        {
            Sheet sheet = Current;
            TableColumn col = ColumnById(sheet, colId);
            LineEdit edit = FieldOf<LineEdit>("txt_", colId);
            if (sheet == null || col == null || edit == null) return;
            _selectedRow = rowIndex;
            ApplyEdit(sheet, col, edit.Text, "名称");
        }

        private void OnCostFieldChanged(double value, int rowIndex, string colId)
        {
            if (_bindingEditor) return;
            Sheet sheet = Current;
            TableColumn col = ColumnById(sheet, colId);
            if (sheet == null || col == null) return;
            _selectedRow = rowIndex;
            ApplyEdit(sheet, col, ((int)Math.Round(value)).ToString(CultureInfo.InvariantCulture), "CP");
        }

        private static double ParseOr(string text, double fallback)
        {
            double v;
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }

        private void ApplyEdit(Sheet sheet, TableColumn col, string text, string what, bool refreshFields = true)
        {
            if (_selectedRow < 0 || _selectedRow >= sheet.Rows.Count) return;
            string error = _root.Doc.Model.SetCell(sheet.Id, _selectedRow, col.Id, text);
            SheetRow row = sheet.Rows[_selectedRow];
            if (error != null)
            {
                _root.SetStatus("拒绝编辑：" + error, StudioSkin.Red);
                if (refreshFields) BuildEditorFields();
                return;
            }
            RefreshRowCells(sheet, _selectedRow);
            _root.OnModelEdited();
            _root.SetStatus("已改 " + sheet.Title + " · " + row.Id + " · " + what + " → " + row.Cell(col) + "（未保存）",
                StudioSkin.Gold);
            _root.RefreshPreviewsForEntity(sheet.Id, row);
            if (refreshFields) BuildEditorFields();
        }

        /// <summary>把某一行的所有单元格文本重新对齐内存真值（不重建整表，保住滚动与选中）。</summary>
        private void RefreshRowCells(Sheet sheet, int rowIndex)
        {
            TreeItem rootItem = _tree.GetRoot();
            if (rootItem == null) return;
            SheetRow row = sheet.Rows[rowIndex];
            foreach (TreeItem item in rootItem.GetChildren())
            {
                Variant meta = item.GetMetadata(0);
                if (meta.VariantType != Variant.Type.Int || meta.AsInt32() != rowIndex) continue;
                for (int c = 0; c < sheet.Columns.Count; c++)
                {
                    TableColumn col = sheet.Columns[c];
                    string text = row.Cell(col);
                    if (col.Type == CellType.Bool) item.SetChecked(c, text == "1");
                    else item.SetText(c, text);
                }
                return;
            }
        }

        public void ShowSheet(string sheetId)
        {
            if (string.IsNullOrEmpty(sheetId)) return;
            if (!HasSheet(sheetId))
            {
                // 页签条与模型不同步时（例如磁盘上的表被删了），宁可停在当前页也不推空表。
                Godot.GD.PushWarning("[Studio] 数值表不存在，忽略切换：" + sheetId);
                return;
            }
            _sheetId = sheetId;
            _selectedRow = -1;
            Rebuild();
            BuildEditorFields();
        }

        /// <summary>该 id 在当前模型里是否有真实表（SelectSubTab 的守卫读它）。</summary>
        public bool HasSheet(string sheetId)
        {
            if (string.IsNullOrEmpty(sheetId)) return false;
            return _root != null && _root.Doc != null && _root.Doc.Model != null
                && _root.Doc.Model.SheetById(sheetId) != null;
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

            // 重建会清掉选中态：行编辑器跟着回到"请选一行"，避免对着旧行改新表。
            _selectedRow = -1;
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
            BuildEditorFields();
            _root?.UpdateStatus();
        }

        private static string HintFor(Sheet sheet)
        {
            if (sheet.Id == "cards") return "名称 → ui.csv · card_type 只能 strategy/build/general · cost_cp ≤ CP 上限 · spawn_count 读 spawn_entries";
            if (sheet.Id == "units") return "hp ≥ 1 · 改 hp/atk/armor 会自动重算 star_tiers 档位 · 塔勾 is_tower 并填占地半径（游戏数值）";
            if (sheet.Id == "buildings") return "棋盘建筑没有血：这里只改名称 / 地块策略 / 悬停说明 / 光环数值";
            if (sheet.Id == "enemies")
                return "一行 = 一条意图（每名敌人自己的 intent_pool）· 出兵/星级/塔数只改第一条载荷 · 气泡短句严禁数字";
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
                case CellType.Text:
                case CellType.Enum:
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
            if (rowIndex == _selectedRow) BuildEditorFields();
        }

        /// <summary>当前过滤后实际列出的行数（自检用：验证搜索真的在过滤）。</summary>
        public int ListedRows() => _sheetRows;

        /// <summary>自检 / 截图探针：行编辑器当前挂了多少个控件、选中了哪一行。</summary>
        public string EditorProbe()
        {
            int fields = _editorFields == null ? 0 : _editorFields.GetChildCount();
            var kinds = new StringBuilder();
            if (_editorFields != null)
            {
                foreach (Node c in _editorFields.GetChildren())
                {
                    if (kinds.Length > 0) kinds.Append(',');
                    var box = c as Control;
                    if (box == null) { kinds.Append('?'); continue; }
                    string kind = "?";
                    foreach (Node inner in box.GetChildren())
                    {
                        if (inner is OptionButton) kind = "option";
                        else if (inner is SpinBox) kind = "spin";
                        else if (inner is TextEdit) kind = "text";
                        else if (inner is LineEdit) kind = "line";
                    }
                    kinds.Append(kind);
                }
            }
            return "sheet=" + _sheetId + " row=" + _selectedRow + " fields=" + fields + " kinds=" + kinds;
        }

        /// <summary>自检用：按行下标选中一行（会触发 ItemSelected → 建行编辑器）。</summary>
        public void SelectRow(int rowIndex)
        {
            TreeItem rootItem = _tree.GetRoot();
            if (rootItem == null) return;
            foreach (TreeItem item in rootItem.GetChildren())
            {
                Variant meta = item.GetMetadata(0);
                if (meta.VariantType == Variant.Type.Int && meta.AsInt32() == rowIndex)
                {
                    item.Select(0);
                    _selectedRow = rowIndex;
                    BuildEditorFields();
                    return;
                }
            }
        }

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
                        Color okColor = col.Type == CellType.NumArray ? StudioSkin.Cyan
                            : col.Type == CellType.Enum ? StudioSkin.Gold
                            : col.Type == CellType.Text ? StudioSkin.Text
                            : StudioSkin.Text;
                        item.SetCustomColor(c, okColor);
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
            if (col.Type == CellType.Text) return null;
            if (col.Type == CellType.Enum)
            {
                if (string.IsNullOrEmpty(text)) return "必须选一个值";
                foreach (string opt in col.OptionList())
                {
                    if (string.Equals(opt, text, StringComparison.Ordinal)) return null;
                }
                return "不在下拉候选里：" + text;
            }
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
