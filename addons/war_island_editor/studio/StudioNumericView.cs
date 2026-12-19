#if TOOLS
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Godot;

namespace WarIsland.EditorStudio
{
    /// <summary>
    /// 数据表页（卡牌 / 单位与防御塔 / 建筑 / 策略 / 光环与状态）。
    ///
    /// 用 Godot 原生 <see cref="Tree"/> 做表：列宽可拖、行虚拟化、单元格原地编辑都由引擎负责；
    /// 我们只负责"把单元格绑定到 JSON / ui.csv 的那一个字段"，以及把非法值染红。
    ///
    /// 2026-12-05 BATON_6：
    ///   · 表头 / 按钮 / 属性标签 / 枚举下拉 **100% 中文**；英文只许出现在只读灰字「标识」列与
    ///     prog_ 前缀的"程序排查"灰条里（LabelAudit 会扫）；
    ///   · 枚举列在表里**只读显示中文**，改值必须走下方行编辑器的下拉（原始值与中文分离，杜绝手打 typo）；
    ///   · 策略页多一对「新增 / 删除」按钮（唯一允许增删行的表）。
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
        private Label _source;
        private Button _addRow;
        private Button _delRow;
        private string _sheetId = "";
        private string _filter = "";
        private int _sheetRows;

        // ---- 行编辑器 ----
        private PanelContainer _editorPanel;
        private Label _editorTitle;
        private Label _editorNote;
        private Label _editorId;
        private HFlowContainer _editorFields;
        /// <summary>表格列铺不完的“列表型编辑”（策略效果 / 建筑多策略勾选）。</summary>
        private VBoxContainer _editorExtra;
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
            head.CustomMinimumSize = new Vector2(0, 58);
            var h = StudioSkin.HBox(14);
            head.AddChild(h);
            var titles = StudioSkin.VBox(0);
            titles.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            _title = StudioSkin.Label("", StudioSkin.FontTitle, StudioSkin.Text);
            _title.Name = "sheet_title";
            _subtitle = StudioSkin.Caption("", StudioSkin.Sub);
            _subtitle.Name = "sheet_subtitle";
            titles.AddChild(_title);
            titles.AddChild(_subtitle);
            _source = StudioSkin.Caption("", StudioSkin.Dim);
            _source.Name = "prog_source";
            _source.Visible = false;   // 数据来源默认折叠：主界面只给中文
            titles.AddChild(_source);
            h.AddChild(titles);
            h.AddChild(StudioSkin.Spacer());

            var acts = StudioSkin.HBox(8);
            acts.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            _addRow = StudioSkin.Button("＋ 新增", StudioSkin.Green, 30);
            _addRow.Name = "btn_add_row";
            _addRow.TooltipText = "新增一条格子策略（只有策略页支持增删；其它页的条目由数据文件固定）";
            _addRow.Visible = false;
            _wires.Wire(_addRow, BaseButton.SignalName.Pressed, new Callable(this, MethodName.OnAddRowPressed));
            acts.AddChild(_addRow);
            _delRow = StudioSkin.Button("－ 删除当前行", StudioSkin.Red, 30);
            _delRow.Name = "btn_del_row";
            _delRow.TooltipText = "删除选中的格子策略（被建筑或卡牌引用时会拒绝删除）";
            _delRow.Visible = false;
            _wires.Wire(_delRow, BaseButton.SignalName.Pressed, new Callable(this, MethodName.OnDeleteRowPressed));
            acts.AddChild(_delRow);
            h.AddChild(acts);

            _hint = StudioSkin.Caption("", StudioSkin.Dim);
            _hint.HorizontalAlignment = HorizontalAlignment.Right;
            _hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _hint.CustomMinimumSize = new Vector2(360, 0);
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

            var footer = StudioSkin.PanelBox(StudioSkin.Bg, StudioSkin.StrokeSoft, 0, 20f, 3f);
            footer.CustomMinimumSize = new Vector2(0, 26);
            var hint = StudioSkin.Caption(
                "双击数字单元格直接改 · 枚举值请用下方「行编辑器」的下拉选择 · 红字 = 非法值（保存会被拦下）",
                StudioSkin.Dim);
            hint.Name = "sheet_footer";
            footer.AddChild(hint);
            AddChild(footer);
        }

        // ===================================================================
        // 行编辑器（选中一行才出现）
        // ===================================================================
        private Control BuildEditorPanel()
        {
            _editorPanel = StudioSkin.PanelBox(StudioSkin.Panel, StudioSkin.Stroke, 0, 16f, 6f);
            _editorPanel.Name = "row_editor";
            _editorPanel.CustomMinimumSize = new Vector2(0, 108);
            var v = StudioSkin.VBox(3);
            _editorPanel.AddChild(v);

            var head = StudioSkin.HBox(10);
            _editorTitle = StudioSkin.Label("行编辑器", StudioSkin.FontBody, StudioSkin.Gold);
            _editorTitle.Name = "row_editor_title";
            head.AddChild(_editorTitle);
            _editorNote = StudioSkin.Caption("选中一行后，这里出现名称 / 下拉 / 长文本 / 费用的编辑控件", StudioSkin.Dim);
            _editorNote.Name = "row_editor_note";
            _editorNote.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _editorNote.ClipText = true;
            head.AddChild(_editorNote);
            // 内部标识只放在这条灰字里（程序排查用，不参与"可见英文"扫描）。
            _editorId = StudioSkin.Caption("", StudioSkin.Dim);
            _editorId.Name = "prog_row_id";
            _editorId.ClipText = true;
            head.AddChild(_editorId);
            v.AddChild(head);

            _editorFields = new HFlowContainer();
            _editorFields.Name = "row_editor_fields";
            _editorFields.AddThemeConstantOverride("h_separation", 14);
            _editorFields.AddThemeConstantOverride("v_separation", 6);
            v.AddChild(_editorFields);
            _editorExtra = StudioSkin.VBox(4);
            _editorExtra.Name = "row_editor_extra";
            v.AddChild(_editorExtra);
            return _editorPanel;
        }

        private void OnRowSelected()
        {
            int row = SelectedRowIndex();
            if (row < 0) return;
            _selectedRow = row;
            BuildEditorFields();
            RefreshRowButtons();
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
            ClearContainer(_editorFields);
            ClearContainer(_editorExtra);
            if (_selectedRow < 0 || _selectedRow >= sheet.Rows.Count)
            {
                _editorTitle.Text = "行编辑器";
                _editorNote.Text = "选中一行后，这里出现名称 / 下拉 / 长文本 / 费用的编辑控件";
                _editorId.Text = "";
                return;
            }
            SheetRow row = sheet.Rows[_selectedRow];
            _editorTitle.Text = "行编辑器 · " + DisplayName(sheet, row);
            _editorNote.Text = sheet.Title + " · 第 " + (_selectedRow + 1) + " / " + sheet.Rows.Count
                + " 行 · 改动只进内存，点「保存全部」才落盘";
            _editorId.Text = "标识 " + row.Id;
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
            if (sheet.Id == "strategies") _editorExtra.AddChild(BuildStrategyEffectsEditor(row));
            if (sheet.Id == "buildings") _editorExtra.AddChild(BuildBuildingStrategiesEditor(row));
            _bindingEditor = false;
        }

        private static void ClearContainer(Node parent)
        {
            if (parent == null) return;
            foreach (Node child in parent.GetChildren())
            {
                parent.RemoveChild(child);
                child.QueueFree();
            }
        }

        /// <summary>一行的中文名（ui.csv 有就用中文，否则退回标识）。</summary>
        private static string DisplayName(Sheet sheet, SheetRow row)
        {
            string name = row.RefName;
            if (!string.IsNullOrEmpty(name) && name != row.Id) return name;
            if (sheet != null && (sheet.Id == "units" || sheet.Id == "buildings"))
                return row.Id;
            return row.Id;
        }

        private Control BuildEnumField(Sheet sheet, SheetRow row, TableColumn col)
        {
            var box = StudioSkin.VBox(1);
            var label = StudioSkin.Caption(col.Label + "（点开下拉选择）", StudioSkin.Sub);
            box.AddChild(label);
            var opt = new OptionButton
            {
                Name = "opt_" + col.Id,
                CustomMinimumSize = new Vector2(Math.Max(col.Width, 170f), 30),
                FocusMode = FocusModeEnum.None,
            };
            List<string> options = col.OptionList();
            string cur = row.Cell(col);
            for (int i = 0; i < options.Count; i++)
            {
                // 显示中文、metadata 存原始值：写入永远拿原始值，界面永远不会出现 strategy/build
                opt.AddItem(col.DisplayOf(options[i]), i);
                opt.SetItemMetadata(i, options[i]);
                if (options[i] == cur) opt.Selected = i;
            }
            if (cur.Length > 0 && options.IndexOf(cur) < 0)
            {
                // 磁盘上的值不在候选里：原样显示出来（红色），让制作人看见问题而不是被静默吞掉
                opt.AddItem(cur + "（未登记）", options.Count);
                opt.SetItemMetadata(options.Count, cur);
                opt.Selected = options.Count;
            }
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
            box.AddChild(StudioSkin.Caption(col.Label + "（改的是文案表里的中文）", StudioSkin.Sub));
            string cur = row.Cell(col);
            // 实时成品预览：与游戏运行时同一个解析器（Model/Text/TextTemplateResolver），
            // 用的是内存里的当前数值 —— 在单位表改一个血量，这里的 {hp} 立刻变。
            Label preview = null;
            if (col.TextKey != null)
            {
                preview = StudioSkin.Label("", StudioSkin.FontSmall, StudioSkin.Dim);
                preview.Name = "prog_preview_" + col.Id;
                preview.CustomMinimumSize = new Vector2(Math.Max(col.Width, 300f), 0);
                preview.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                preview.MaxLinesVisible = 2;
                preview.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            }
            if (col.Multiline)
            {
                var edit = new TextEdit
                {
                    Name = "txt_" + col.Id,
                    CustomMinimumSize = new Vector2(Math.Max(col.Width, 320f), 48),
                    WrapMode = TextEdit.LineWrappingMode.Boundary,
                    ScrollFitContentHeight = false,
                    Text = cur,
                    TooltipText = col.Hint,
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
                    CustomMinimumSize = new Vector2(Math.Max(col.Width, 200f), 30),
                    Text = cur,
                    TooltipText = col.Hint,
                };
                int rowIndex = _selectedRow;
                string columnId = col.Id;
                _fieldWires.Wire(edit, LineEdit.SignalName.TextSubmitted,
                    new StudioRelay { TextHandler = text => OnLineFieldSubmitted(text, rowIndex, columnId) }, "FireText");
                _fieldWires.Wire(edit, Control.SignalName.FocusExited,
                    new StudioRelay { Handler = () => OnLineFieldFocusExited(rowIndex, columnId) });
                box.AddChild(edit);
            }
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
            box.AddChild(StudioSkin.Caption("指挥点费用（0.." + (int)col.Max + "）", StudioSkin.Sub));
            var spin = new SpinBox
            {
                Name = "spin_" + col.Id,
                MinValue = col.Min,
                MaxValue = col.Max,
                Step = 1,
                Value = ParseOr(row.Cell(col), 0),
                CustomMinimumSize = new Vector2(120, 30),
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
        // 建筑：多策略勾选（主动 + 被动统一管理）
        // ===================================================================
        private Control BuildBuildingStrategiesEditor(SheetRow row)
        {
            StudioModel model = _root.Doc.Model;
            var box = StudioSkin.VBox(3);
            box.Name = "building_strategies_editor";
            var head = StudioSkin.HBox(8);
            head.AddChild(StudioSkin.Label("策略挂载（可多选）", StudioSkin.FontBody, StudioSkin.Gold));
            var hint = StudioSkin.Caption("主动策略决定可打哪张策略牌；被动策略自动生效", StudioSkin.Dim);
            hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            hint.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            head.AddChild(hint);
            box.AddChild(head);
            var flow = new HFlowContainer();
            flow.AddThemeConstantOverride("h_separation", 16);
            flow.AddThemeConstantOverride("v_separation", 4);
            List<string> mounted = model.BuildingStrategies(row.Id);
            List<string> ids = model.TileStrategyOptions();
            foreach (string sid in ids)
            {
                if (sid == StudioModel.TileStrategyNone) continue;
                var cb = new CheckBox
                {
                    Name = "mount_" + sid,
                    Text = model.StrategyName(sid),
                    ButtonPressed = mounted.Contains(sid),
                    FocusMode = FocusModeEnum.None,
                    CustomMinimumSize = new Vector2(112, 28),
                };
                cb.AddThemeFontSizeOverride("font_size", StudioSkin.FontBody);
                cb.TooltipText = model.EntityText("strategy." + sid + ".desc");
                string strategyId = sid;
                _fieldWires.Wire(cb, BaseButton.SignalName.Toggled,
                    new StudioRelay { BoolHandler = on => OnBuildingStrategyToggled(row, strategyId, on) }, "FireBool");
                flow.AddChild(cb);
            }
            box.AddChild(flow);
            return box;
        }

        private void OnBuildingStrategyToggled(SheetRow row, string strategyId, bool on)
        {
            if (_bindingEditor) return;
            string err = _root.Doc.Model.SetBuildingStrategy(row.Id, strategyId, on);
            if (err != null)
            {
                _root.SetStatus("拒绝修改：" + err, StudioSkin.Red);
                BuildEditorFields();
                return;
            }
            RefreshRowCells(Current, _selectedRow);
            _root.OnModelEdited();
            _root.SetStatus("已" + (on ? "挂载" : "摘掉") + "策略「"
                + _root.Doc.Model.StrategyName(strategyId) + "」（未保存）", StudioSkin.Gold);
            BuildEditorFields();
        }

        // ===================================================================
        // 策略：效果列表编辑（原子效果 ≥4 种，绝不写死只加兵）
        // ===================================================================
        private static readonly string[] EffectOps =
        {
            "bonus_spawn", "bonus_spawn_count", "external_add", "grant_capability", "grant_unit_buff",
            "range_add", "cp_bonus", "draw_bonus",
        };

        private Control BuildStrategyEffectsEditor(SheetRow row)
        {
            StudioModel model = _root.Doc.Model;
            var box = StudioSkin.VBox(4);
            box.Name = "strategy_effects_editor";
            var head = StudioSkin.HBox(8);
            head.AddChild(StudioSkin.Label("策略效果列表", StudioSkin.FontBody, StudioSkin.Gold));
            var hint = StudioSkin.Caption("每行一个原子效果；被动策略在触发时记账，主动策略给策略牌用", StudioSkin.Dim);
            hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            hint.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            head.AddChild(hint);
            box.AddChild(head);

            JNode arr = row.Node == null ? null : row.Node.Get("effects");
            int count = arr != null && arr.IsArray ? arr.Items.Count : 0;
            if (count == 0)
                box.AddChild(StudioSkin.Caption("（还没有效果；纯准入策略可以留空）", StudioSkin.Dim));
            var scroll = new ScrollContainer
            {
                Name = "strategy_effects_scroll",
                CustomMinimumSize = new Vector2(0, Math.Min(160, 34 + count * 34)),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            };
            var list = StudioSkin.VBox(4);
            list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            scroll.AddChild(list);
            for (int i = 0; i < count; i++)
            {
                JNode e = arr.Items[i];
                if (e == null || !e.IsObject) continue;
                list.AddChild(BuildEffectRow(row, i, e, model));
            }
            box.AddChild(scroll);

            var add = StudioSkin.Button("＋ 加一条效果", StudioSkin.Cyan, 28);
            add.Name = "btn_effect_add";
            _fieldWires.Wire(add, BaseButton.SignalName.Pressed,
                new StudioRelay { Handler = OnAddEffectPressed });
            var addRow = StudioSkin.HBox(8);
            addRow.AddChild(add);
            addRow.AddChild(StudioSkin.Spacer());
            box.AddChild(addRow);
            return box;
        }

        private Control BuildEffectRow(SheetRow row, int index, JNode e, StudioModel model)
        {
            var line = StudioSkin.HBox(8);
            string op = StrOf(e, "op");

            var opOpt = new OptionButton
            {
                Name = "effect_op_" + index,
                CustomMinimumSize = new Vector2(130, 30),
                FocusMode = FocusModeEnum.None,
            };
            for (int i = 0; i < EffectOps.Length; i++)
            {
                opOpt.AddItem(StudioZh.StrategyOpOf(EffectOps[i]), i);
                opOpt.SetItemMetadata(i, EffectOps[i]);
                if (EffectOps[i] == op) opOpt.Selected = i;
            }
            _fieldWires.Wire(opOpt, OptionButton.SignalName.ItemSelected,
                new StudioRelay { LongHandler = sel => OnEffectOpSelected(row, index, sel, opOpt) }, "FireLong");
            line.AddChild(opOpt);

            if (op == "grant_capability")
            {
                // CAMP_REFORGE_05B：被授予的正式能力（已注册主动策略，例如 fortify）。
                var capOpt = new OptionButton
                {
                    Name = "effect_capability_" + index,
                    CustomMinimumSize = new Vector2(150, 30),
                    FocusMode = FocusModeEnum.None,
                };
                List<string> caps = model.ActiveStrategyIds();
                string curCap = StrOf(e, "capability");
                for (int i = 0; i < caps.Count; i++)
                {
                    capOpt.AddItem(model.StrategyName(caps[i]), i);
                    capOpt.SetItemMetadata(i, caps[i]);
                    if (caps[i] == curCap) capOpt.Selected = i;
                }
                _fieldWires.Wire(capOpt, OptionButton.SignalName.ItemSelected,
                    new StudioRelay { LongHandler = sel => OnEffectCapabilitySelected(row, index, sel, capOpt) }, "FireLong");
                line.AddChild(capOpt);
            }
            if (op == "bonus_spawn" || op == "external_add" || op == "grant_capability")
            {
                var unit = new OptionButton
                {
                    Name = "effect_unit_" + index,
                    CustomMinimumSize = new Vector2(150, 30),
                    FocusMode = FocusModeEnum.None,
                };
                List<string> units = model.UnitIdsAll();
                string cur = StrOf(e, "unit_id");
                for (int i = 0; i < units.Count; i++)
                {
                    unit.AddItem(model.UnitName(units[i]), i);
                    unit.SetItemMetadata(i, units[i]);
                    if (units[i] == cur) unit.Selected = i;
                }
                _fieldWires.Wire(unit, OptionButton.SignalName.ItemSelected,
                    new StudioRelay { LongHandler = sel => OnEffectUnitSelected(row, index, sel, unit) }, "FireLong");
                line.AddChild(unit);
                AddStarSpins(line, row, index, e, "count");
            }
            else if (op == "bonus_spawn_count")
            {
                line.AddChild(StudioSkin.Caption("每次训练额外 +", StudioSkin.Sub));
                AddStarSpins(line, row, index, e, "count");
                line.AddChild(StudioSkin.Caption("层名（可空）", StudioSkin.Sub));
                var layer = new LineEdit
                {
                    Name = "effect_layer_" + index,
                    Text = StrOf(e, "layer"),
                    PlaceholderText = "可空（内部层名）",
                    CustomMinimumSize = new Vector2(110, 30),
                };
                _fieldWires.Wire(layer, LineEdit.SignalName.TextSubmitted,
                    new StudioRelay { TextHandler = text => OnEffectLayerSubmitted(row, index, text) }, "FireText");
                line.AddChild(layer);
            }
            else if (op == "grant_unit_buff")
            {
                var status = new OptionButton
                {
                    Name = "effect_status_" + index,
                    CustomMinimumSize = new Vector2(170, 30),
                    FocusMode = FocusModeEnum.None,
                };
                List<string> ids = model.AllStatusIds();
                string cur = StrOf(e, "status_id");
                for (int i = 0; i < ids.Count; i++)
                {
                    status.AddItem(model.StatusName(ids[i]), i);
                    status.SetItemMetadata(i, ids[i]);
                    if (ids[i] == cur) status.Selected = i;
                }
                _fieldWires.Wire(status, OptionButton.SignalName.ItemSelected,
                    new StudioRelay { LongHandler = sel => OnEffectStatusSelected(row, index, sel, status) }, "FireLong");
                line.AddChild(status);
                AddStarSpins(line, row, index, e, "stacks");
            }
            else if (op == "range_add")
            {
                line.AddChild(StudioSkin.Caption("远程射程 +", StudioSkin.Sub));
                AddStarSpins(line, row, index, e, "range_add");
            }
            else if (op == "cp_bonus" || op == "draw_bonus")
            {
                line.AddChild(StudioSkin.Caption(op == "cp_bonus" ? "额外 CP +" : "额外抽牌 +",
                    StudioSkin.Sub));
                AddStarSpins(line, row, index, e, "count");
            }

            var del = StudioSkin.Button("移除", StudioSkin.Red, 28);
            del.Name = "effect_del_" + index;
            _fieldWires.Wire(del, BaseButton.SignalName.Pressed,
                new StudioRelay { Handler = () => OnRemoveEffectPressed(index) });
            line.AddChild(del);
            line.AddChild(StudioSkin.Spacer());
            return line;
        }

        private SpinBox EffectSpin(string name, double min, double max, string text,
            Action<double> onChanged)
        {
            var spin = new SpinBox
            {
                Name = name,
                MinValue = min,
                MaxValue = max,
                Step = 1,
                Value = ParseOr(text, min),
                CustomMinimumSize = new Vector2(88, 30),
                AllowGreater = false,
                AllowLesser = false,
            };
            _fieldWires.Wire(spin, SpinBox.SignalName.ValueChanged,
                new StudioRelay { DoubleHandler = v => onChanged(v) }, "FireDouble");
            return spin;
        }

        /// <summary>
        /// BATON_B：一条效果的 1★/2★/3★ 三个独立数值框。
        /// 有三档表就逐档读；没有就先用标量把三档填成同一个值（第一次改动会写回 star_values）。
        /// </summary>
        private void AddStarSpins(HBoxContainer line, SheetRow row, int index, JNode e, string field)
        {
            JNode sv = e.Get("star_values");
            double scalar = ParseOr(StrOf(e, field), 1.0);
            double max = field == "range_add" ? 9999.0 : 99.0;
            for (int star = 0; star < 3; star++)
            {
                double v = scalar;
                if (sv != null && sv.IsArray && sv.Items.Count == 3 && sv.Items[star] != null)
                    v = ParseOr(sv.Items[star].AsString(), scalar);
                line.AddChild(StudioSkin.Caption((star + 1) + "★", StudioSkin.Sub));
                var spin = new SpinBox
                {
                    Name = "effect_star_" + index + "_" + star,
                    MinValue = 0,
                    MaxValue = max,
                    Step = 1,
                    Value = v,
                    CustomMinimumSize = new Vector2(76, 30),
                    AllowGreater = false,
                    AllowLesser = false,
                    TooltipText = "0 = 该星级不生效",
                };
                int si = star;
                _fieldWires.Wire(spin, SpinBox.SignalName.ValueChanged,
                    new StudioRelay { DoubleHandler = val => OnEffectStarChanged(row, index, si, val) },
                    "FireDouble");
                line.AddChild(spin);
            }
        }

        private static string StrOf(JNode node, string key)
        {
            JNode v = node == null ? null : node.Get(key);
            return v == null ? "" : v.AsString();
        }

        private void OnAddEffectPressed()
        {
            Sheet sheet = Current;
            if (sheet == null || _selectedRow < 0 || _selectedRow >= sheet.Rows.Count) return;
            SheetRow row = sheet.Rows[_selectedRow];
            int index;
            string err = _root.Doc.Model.AddStrategyEffect(row.Id, "bonus_spawn_count", out index);
            if (err != null) { _root.SetStatus("新增失败：" + err, StudioSkin.Red); return; }
            RefreshRowCells(sheet, _selectedRow);
            _root.OnModelEdited();
            _root.SetStatus("已加一条策略效果（未保存）", StudioSkin.Green);
            BuildEditorFields();
        }

        private void OnRemoveEffectPressed(int index)
        {
            Sheet sheet = Current;
            if (sheet == null || _selectedRow < 0 || _selectedRow >= sheet.Rows.Count) return;
            SheetRow row = sheet.Rows[_selectedRow];
            string err = _root.Doc.Model.RemoveStrategyEffect(row.Id, index);
            if (err != null) { _root.SetStatus("删除失败：" + err, StudioSkin.Red); return; }
            RefreshRowCells(sheet, _selectedRow);
            _root.OnModelEdited();
            _root.SetStatus("已移除一条策略效果（未保存）", StudioSkin.Gold);
            BuildEditorFields();
        }

        private void OnEffectOpSelected(SheetRow row, int index, long sel, OptionButton opt)
        {
            if (_bindingEditor) return;
            string value = (int)sel >= 0 && (int)sel < opt.ItemCount ? opt.GetItemMetadata((int)sel).AsString() : "";
            ApplyEffectEdit(row, index, "op", value, true);
        }

        private void OnEffectUnitSelected(SheetRow row, int index, long sel, OptionButton opt)
        {
            if (_bindingEditor) return;
            string value = (int)sel >= 0 && (int)sel < opt.ItemCount ? opt.GetItemMetadata((int)sel).AsString() : "";
            ApplyEffectEdit(row, index, "unit_id", value, false);
        }

        private void OnEffectCapabilitySelected(SheetRow row, int index, long sel, OptionButton opt)
        {
            if (_bindingEditor) return;
            string value = (int)sel >= 0 && (int)sel < opt.ItemCount ? opt.GetItemMetadata((int)sel).AsString() : "";
            ApplyEffectEdit(row, index, "capability", value, false);
        }

        private void OnEffectStatusSelected(SheetRow row, int index, long sel, OptionButton opt)
        {
            if (_bindingEditor) return;
            string value = (int)sel >= 0 && (int)sel < opt.ItemCount ? opt.GetItemMetadata((int)sel).AsString() : "";
            ApplyEffectEdit(row, index, "status_id", value, false);
        }

        private void OnEffectNumberChanged(SheetRow row, int index, string field, double value)
        {
            if (_bindingEditor) return;
            string raw = field == "range_add"
                ? value.ToString("0.###", CultureInfo.InvariantCulture)
                : ((int)Math.Round(value)).ToString(CultureInfo.InvariantCulture);
            ApplyEffectEdit(row, index, field, raw, false);
        }

        private void OnEffectLayerSubmitted(SheetRow row, int index, string text)
        {
            ApplyEffectEdit(row, index, "layer", text ?? "", false);
        }

        /// <summary>BATON_B：三档数值的单档写回（0 = 该档不生效）。</summary>
        private void OnEffectStarChanged(SheetRow row, int index, int starIndex, double value)
        {
            if (_bindingEditor) return;
            string raw = ((int)Math.Round(value)).ToString(CultureInfo.InvariantCulture);
            string err = _root.Doc.Model.SetStrategyStarValue(row.Id, index, starIndex, raw);
            if (err != null)
            {
                _root.SetStatus("拒绝修改：" + err, StudioSkin.Red);
                return;
            }
            RefreshRowCells(Current, _selectedRow);
            _root.OnModelEdited();
            _root.SetStatus("已改 " + (starIndex + 1) + "★ 策略值（未保存）", StudioSkin.Gold);
        }

        private void ApplyEffectEdit(SheetRow row, int index, string field, string value, bool rebuild)
        {
            string err = _root.Doc.Model.SetStrategyEffect(row.Id, index, field, value);
            if (err != null)
            {
                _root.SetStatus("拒绝修改：" + err, StudioSkin.Red);
                if (rebuild) BuildEditorFields();
                return;
            }
            RefreshRowCells(Current, _selectedRow);
            _root.OnModelEdited();
            _root.SetStatus("已改策略效果（未保存）", StudioSkin.Gold);
            if (rebuild) BuildEditorFields();
        }

        // ===================================================================
        // 行编辑器具名回调（信号参数在前、行号 + 列 id 在 relay 字段里）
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
            // 取 metadata 里的**原始值**，不取显示文字（中文只是给人看的）
            string pick = (int)index >= 0 && (int)index < opt.ItemCount
                ? opt.GetItemMetadata((int)index).AsString()
                : "";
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
            ApplyEdit(sheet, col, edit.Text, "文本", false);
            if (rowIndex >= 0 && rowIndex < sheet.Rows.Count)
            {
                Label preview = FieldOf<Label>("prog_preview_", colId);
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
            ApplyEdit(sheet, col, edit.Text, "文本");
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
            ApplyEdit(sheet, col, ((int)Math.Round(value)).ToString(CultureInfo.InvariantCulture), "费用");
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
            _root.SetStatus("已改「" + sheet.Title + " · " + DisplayName(sheet, row) + "」的" + col.Label
                + " → " + row.Cell(col) + "（未保存）", StudioSkin.Gold);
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
                    else if (col.Type == CellType.Enum) item.SetText(c, col.DisplayOf(text));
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
                Godot.GD.PushWarning("[Studio] 数据表不存在，忽略切换：" + sheetId);
                return;
            }
            _sheetId = sheetId;
            _selectedRow = -1;
            Rebuild();
            BuildEditorFields();
            RefreshRowButtons();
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

        /// <summary>只有"策略"页允许新增/删除行（其它页的条目由数据文件固定，乱加会让游戏校验红）。</summary>
        private bool CanEditRows => _sheetId == "strategies";

        private void RefreshRowButtons()
        {
            if (_addRow == null || _delRow == null) return;
            _addRow.Visible = CanEditRows;
            _delRow.Visible = CanEditRows;
            _delRow.Disabled = _selectedRow < 0;
        }

        private void OnAddRowPressed()
        {
            if (!CanEditRows) return;
            int index;
            string err = _root.Doc.Model.AddStrategy(out index);
            if (err != null)
            {
                _root.SetStatus("新增失败：" + err, StudioSkin.Red);
                return;
            }
            Rebuild();
            SelectRow(index);
            _root.SetStatus("已新增一条格子策略（记得填中文名与机制说明，再点保存）", StudioSkin.Green);
        }

        private void OnDeleteRowPressed()
        {
            if (!CanEditRows || _selectedRow < 0) return;
            Sheet sheet = Current;
            if (sheet == null || _selectedRow >= sheet.Rows.Count) return;
            string id = sheet.Rows[_selectedRow].Id;
            string err = _root.Doc.Model.RemoveStrategy(id);
            if (err != null)
            {
                _root.SetStatus("拒绝删除：" + err, StudioSkin.Red);
                return;
            }
            _selectedRow = -1;
            Rebuild();
            _root.SetStatus("已删除格子策略「" + _root.Doc.Model.StrategyName(id) + "」（未保存）", StudioSkin.Gold);
        }

        public void Rebuild()
        {
            Sheet sheet = Current;
            if (sheet == null || _tree == null) return;

            _title.Text = sheet.Title;
            _subtitle.Text = sheet.Subtitle + "　·　" + sheet.Rows.Count + " 行";
            _source.Text = "数据来源：" + sheet.Source;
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
                    string shown = col.Type == CellType.Enum ? col.DisplayOf(text) : text;
                    // 顺序要紧：Range 单元格的 SetRangeConfig 会把值重置成 0，
                    // 所以必须先配模式/区间，再把真值写进文本。
                    BindCell(item, c, col, text);
                    item.SetText(c, shown);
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
            RefreshRowButtons();
            _root?.UpdateStatus();
        }

        private static string HintFor(Sheet sheet)
        {
            if (sheet.Id == "cards") return "卡名与正文写进文案表 · 类型只能选 策略牌 / 建造牌 / 通用牌 · 费用 ≤ 本轮指挥点";
            if (sheet.Id == "units") return "改血量 / 攻击 / 护甲会自动重算三档星级 · 是防御塔时勾上「是防御塔」并填占地半径";
            if (sheet.Id == "buildings") return "棋盘建筑没有血量：本页只改名字 / 策略挂载 / 建筑介绍 · 多选策略在下方勾选";
            if (sheet.Id == "strategies") return "策略只讲机制；效果列表在下方逐条编辑；世界观风味写在「建筑介绍」";
            if (sheet.Id == "auras") return "状态 / 词条 / 格子加成的唯一文案入口：改完这里，游戏里的徽章与悬停说明同步变";
            return "";
        }

        private static bool Matches(Sheet sheet, SheetRow row, string filter)
        {
            var sb = new StringBuilder();
            sb.Append(row.Id).Append(' ').Append(row.RefName).Append(' ').Append(row.Tag).Append(' ').Append(row.EnemyId);
            foreach (TableColumn col in sheet.Columns)
            {
                string text = row.Cell(col);
                sb.Append(' ').Append(text);
                if (col.Type == CellType.Enum) sb.Append(' ').Append(col.DisplayOf(text));
            }
            return sb.ToString().ToLowerInvariant().Contains(filter);
        }

        private void BindCell(TreeItem item, int column, TableColumn col, string text)
        {
            switch (col.Type)
            {
                case CellType.Integer:
                case CellType.Float:
                {
                    // 空值（"—"）与只读展示词（「按建筑」）没有数字可调：用只读字符串格，别把 Range 滑杆画出来
                    if (text == "—" || text.Length == 0
                        || (col.IsDisplayOnlyText != null && col.IsDisplayOnlyText(text)))
                    {
                        item.SetCellMode(column, TreeItem.TreeCellMode.String);
                        item.SetEditable(column, false);
                        item.SetSelectable(column, true);
                        item.SetTooltipText(column, col.Label + "："
                            + (string.IsNullOrEmpty(col.Hint) ? "这一行没有固定数值（由别处配置决定）" : col.Hint));
                        break;
                    }
                    bool isInt = col.Type == CellType.Integer;
                    float step = isInt ? 1f : 0.1f;
                    float min = (float)Math.Max(col.Min, isInt ? 0 : 0);
                    item.SetCellMode(column, TreeItem.TreeCellMode.Range);
                    item.SetRangeConfig(column, min, MaxNumber, step, false);
                    item.SetEditable(column, true);
                    item.SetSelectable(column, true);
                    item.SetTooltipText(column, col.Label + (string.IsNullOrEmpty(col.Hint) ? "" : "：" + col.Hint));
                    break;
                }
                case CellType.Bool:
                    item.SetCellMode(column, TreeItem.TreeCellMode.Check);
                    item.SetEditable(column, true);
                    item.SetSelectable(column, true);
                    item.SetChecked(column, text == "1");
                    item.SetTooltipText(column, col.Label + (string.IsNullOrEmpty(col.Hint) ? "" : "：" + col.Hint));
                    break;
                case CellType.Enum:
                    // 枚举在表里**只读中文**：改值走行编辑器的下拉（下拉的 metadata 才是原始值）
                    item.SetCellMode(column, TreeItem.TreeCellMode.String);
                    item.SetEditable(column, false);
                    item.SetSelectable(column, true);
                    item.SetTooltipText(column, col.Label + "（原始值：" + text + "）"
                        + "　在下方「行编辑器」用下拉修改");
                    break;
                case CellType.NumArray:
                case CellType.Text:
                    item.SetCellMode(column, TreeItem.TreeCellMode.String);
                    item.SetEditable(column, true);
                    item.SetSelectable(column, true);
                    item.SetTooltipText(column, col.Label + (string.IsNullOrEmpty(col.Hint) ? "" : "：" + col.Hint));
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
            if (col.Type == CellType.Readonly || col.Type == CellType.Enum) return;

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
                string truth = row.Cell(col);
                item.SetText(column, col.Type == CellType.Enum ? col.DisplayOf(truth) : truth);
                if (col.Type == CellType.Bool) item.SetChecked(column, truth == "1");
                item.SetCustomColor(column, StudioSkin.Red);
                item.SetTooltipText(column, "✘ " + error);
                _root.SetStatus("拒绝编辑：" + error, StudioSkin.Red);
                return;
            }

            item.SetText(column, row.Cell(col));
            item.SetCustomColor(column, StudioSkin.Text);
            item.SetTooltipText(column, col.Label + (string.IsNullOrEmpty(col.Hint) ? "" : "：" + col.Hint));
            _root.OnModelEdited();
            _root.SetStatus("已改「" + sheet.Title + " · " + DisplayName(sheet, row) + "」的" + col.Label
                + " → " + row.Cell(col) + "（未保存）", StudioSkin.Gold);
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
            int extra = _editorExtra == null ? 0 : _editorExtra.GetChildCount();
            return "sheet=" + _sheetId + " row=" + _selectedRow + " fields=" + fields
                + " kinds=" + kinds + " extra=" + extra;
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
                    RefreshRowButtons();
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
                            : StudioSkin.Text;
                        item.SetCustomColor(c, okColor);
                        item.SetTooltipText(c, col.Label + (string.IsNullOrEmpty(col.Hint) ? "" : "：" + col.Hint)
                            + (col.Type == CellType.Enum ? "（原始值：" + text + "）" : ""));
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
            if (col.IsDisplayOnlyText != null && col.IsDisplayOnlyText(text)) return null;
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
