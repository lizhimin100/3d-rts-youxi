#if TOOLS
using System;
using System.Collections.Generic;
using System.Text;
using Godot;
using WarIsland.Model.Text;

namespace WarIsland.EditorStudio
{
    /// <summary>
    /// 工作区二：说明文案（卡牌 / 建筑 / 单位 / 敌人与意图 / 通用）。
    ///
    /// 一行 = 一条 ui.csv 记录，横向六列（与规格一一对应）：
    ///   text_key（只读）· 关联对象（只读）· 中文模板（多行）· 英文模板（多行）· 可引用变量芯片 · 实时成品预览
    ///
    /// 781 行不能一次全建：这里是**虚拟滚动**（只实现视口内的十来行），
    /// 编辑直接写进内存里的 CsvDoc，键入即脏、预览即变，点"保存全部"才落盘。
    /// </summary>
    [Tool]
    public partial class StudioTextView : VBoxContainer
    {
        private const float RowH = 112f;
        // 六列总宽 ≈1400：编辑器主屏（≈1500）与 1600×900 截图都能完整放下，
        // 不会把最右边的「英文预览」开关挤出可视区（宽度 = 列宽 + 5×8 间距 + 面板内边距）。
        private const float ContentW = 1435f;
        private const float ColKey = 190f;
        private const float ColEntity = 110f;
        private const float ColZh = 300f;
        private const float ColEn = 275f;
        private const float ColChips = 200f;
        private const float ColPreview = 320f;

        private StudioRoot _root;
        private ScrollContainer _scroll;
        private Control _content;
        private Label _stat;
        private CheckBox _showEn;
        private CheckBox _showKeys;
        private CheckBox _includeDev;
        private readonly List<TextRowWidget> _pool = new List<TextRowWidget>();
        private readonly List<TextRowInfo> _rows = new List<TextRowInfo>();
        private string _group = "card";
        private string _filter = "";
        private TextEdit _lastEdit;
        private string _lastEditLang = "zh";
        /// <summary>表头 / 滚动条这些"长命控件"的具名接线簿；行控件各有自己的一份。</summary>
        private readonly StudioWires _wires = new StudioWires();

        public override void _ExitTree()
        {
            foreach (TextRowWidget w in _pool) w.Wires.UnwireAll();
            _wires.UnwireAll();
            base._ExitTree();
        }

        public void Setup(StudioRoot root)
        {
            _root = root;
            Name = "text_view";
            AddThemeConstantOverride("separation", 0);
            SizeFlagsHorizontal = SizeFlags.ExpandFill;
            SizeFlagsVertical = SizeFlags.ExpandFill;

            var head = StudioSkin.PanelBox(StudioSkin.Bg, StudioSkin.StrokeSoft, 0, 20f, 6f);
            head.CustomMinimumSize = new Vector2(0, 52);
            var hv = StudioSkin.VBox(2);
            head.AddChild(hv);

            var h = StudioSkin.HBox(12);
            hv.AddChild(h);
            var hint = StudioSkin.Caption(
                "多行模板 · 变量用花括号插入 · 预览用的是内存里的当前值",
                StudioSkin.Dim);
            hint.TooltipText = "中文 / 英文模板都可以写多行；变量芯片点一下插到光标处。"
                + "预览用的是数据页内存里的当前值 —— 在单位页改一个血量，这里不用保存就立刻变。";
            hint.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            hint.AutowrapMode = TextServer.AutowrapMode.Off;
            hint.ClipText = true;
            hint.CustomMinimumSize = new Vector2(240, 0);
            h.AddChild(hint);
            _showKeys = new CheckBox
            {
                Text = "显示文案标识",
                ButtonPressed = false,
                FocusMode = FocusModeEnum.None,
                CustomMinimumSize = new Vector2(120, 0),
                TooltipText = "给程序排查用：显示每行文案的内部 key（默认隐藏）",
            };
            _showKeys.Name = "show_keys";
            _showKeys.AddThemeFontSizeOverride("font_size", StudioSkin.FontSmall);
            _wires.Wire(_showKeys, BaseButton.SignalName.Toggled,
                new StudioRelay { BoolHandler = OnShowKeysToggled }, "FireBool");
            h.AddChild(_showKeys);
            _includeDev = new CheckBox
            {
                Text = "含编辑器内部文案",
                ButtonPressed = false,
                FocusMode = FocusModeEnum.None,
                CustomMinimumSize = new Vector2(150, 0),
                TooltipText = "地图底壳编辑器 / 旧开发面板自己的提示文字，玩家看不到（默认不列）",
            };
            _includeDev.Name = "include_dev";
            _includeDev.AddThemeFontSizeOverride("font_size", StudioSkin.FontSmall);
            _wires.Wire(_includeDev, BaseButton.SignalName.Toggled,
                new StudioRelay { BoolHandler = OnIncludeDevToggled }, "FireBool");
            h.AddChild(_includeDev);
            _showEn = new CheckBox
            {
                Text = "英文预览",
                ButtonPressed = false,
                FocusMode = FocusModeEnum.None,
                CustomMinimumSize = new Vector2(96, 0),
            };
            _showEn.AddThemeFontSizeOverride("font_size", StudioSkin.FontSmall);
            _wires.Wire(_showEn, BaseButton.SignalName.Toggled,
                new StudioRelay { BoolHandler = OnShowEnToggled }, "FireBool");
            h.AddChild(_showEn);
            // 行数不进表头（表头只放"能干什么"），改由状态栏统一播报；表头少两个控件就不会被挤爆。
            _stat = StudioSkin.Caption("", StudioSkin.Sub);
            _stat.Visible = false;
            AddChild(head);

            var header = StudioSkin.PanelBox(StudioSkin.Card, StudioSkin.StrokeSoft, 0, 10f, 4f);
            header.CustomMinimumSize = new Vector2(0, 30);
            header.AddChild(BuildHeaderRow());
            AddChild(header);

            _scroll = new ScrollContainer
            {
                Name = "text_scroll",
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ExpandFill,
                HorizontalScrollMode = ScrollContainer.ScrollMode.Auto,
                VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
                FollowFocus = true,
            };
            AddChild(_scroll);
            _content = new Control
            {
                Name = "text_content",
                CustomMinimumSize = new Vector2(ContentW, 0),
                SizeFlagsVertical = SizeFlags.ExpandFill,
            };
            _scroll.AddChild(_content);
            // 滚动 / 尺寸变化用同一个具名方法（`_ => Relayout()` 这种 lambda 同样会留下弱句柄）。
            _wires.Wire(_scroll.GetVScrollBar(), Godot.Range.SignalName.ValueChanged,
                new StudioRelay { DoubleHandler = OnScrollValueChanged }, "FireDouble");
            _wires.Wire(_scroll.GetHScrollBar(), Godot.Range.SignalName.ValueChanged,
                new StudioRelay { DoubleHandler = OnScrollValueChanged }, "FireDouble");
            _wires.Wire(_scroll, Control.SignalName.Resized, new Callable(this, MethodName.OnScrollResized));
        }

        private void OnScrollValueChanged(double value)
        {
            _ = value;
            Relayout();
        }

        private void OnScrollResized() => Relayout();

        private Control BuildHeaderRow()
        {
            var h = StudioSkin.HBox(8);
            h.CustomMinimumSize = new Vector2(ContentW - 20f, 0);
            h.AddChild(HeaderCell("备注 / 文案标识（排查用）", ColKey, StudioSkin.Gold));
            h.AddChild(HeaderCell("关联对象", ColEntity, StudioSkin.Gold));
            h.AddChild(HeaderCell("中文模板", ColZh, StudioSkin.Gold));
            h.AddChild(HeaderCell("英文模板", ColEn, StudioSkin.Gold));
            h.AddChild(HeaderCell("可引用变量", ColChips, StudioSkin.Gold));
            h.AddChild(HeaderCell("实时成品预览", ColPreview, StudioSkin.Gold));
            return h;
        }

        private static Label HeaderCell(string text, float width, Color color)
        {
            var l = StudioSkin.Label(text, StudioSkin.FontSmall, color);
            l.CustomMinimumSize = new Vector2(width, 0);
            l.ClipText = true;
            return l;
        }

        private void OnShowEnToggled(bool on)
        {
            foreach (TextRowWidget w in _pool)
            {
                w.EnPreview.Visible = on && w.RowIndex >= 0;
            }
        }

        private void OnShowKeysToggled(bool on)
        {
            foreach (TextRowWidget w in _pool) w.KeyLabel.Visible = on && w.RowIndex >= 0;
        }

        private void OnIncludeDevToggled(bool on)
        {
            _ = on;
            Rebuild();
        }

        // ===================================================================
        // 数据 → 行
        // ===================================================================
        public void ShowGroup(string group)
        {
            if (!HasGroup(group))
            {
                Godot.GD.PushWarning("[Studio] 文案分组不存在，忽略切换：" + (group ?? "null"));
                return;
            }
            _group = group;
            Rebuild();
        }

        /// <summary>该分组是否是 <see cref="StudioModel.TextGroups"/> 注册过的真实分组。</summary>
        public bool HasGroup(string group)
        {
            if (string.IsNullOrEmpty(group)) return false;
            foreach (string[] g in StudioModel.TextGroups)
            {
                if (string.Equals(g[0], group, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        public void ApplyFilter(string text)
        {
            string t = text ?? "";
            if (_filter == t) return;
            _filter = t;
            Rebuild();
        }

        public void Rebuild()
        {
            if (_root == null) return;
            StudioModel model = _root.Doc.Model;
            _rows.Clear();
            string filter = _filter.Trim().ToLowerInvariant();
            var source = new List<TextRowInfo>();
            source.AddRange(model.TextRowsOf(_group));
            // 「界面文案」页默认只列玩家真会读到的运行时文案；编辑器内部提示是折叠项。
            if (_group == "general" && _includeDev != null && _includeDev.ButtonPressed)
                source.AddRange(model.TextRowsOf("dev"));
            foreach (TextRowInfo info in source)
            {
                if (filter.Length > 0 && !Matches(info, filter)) continue;
                _rows.Add(info);
            }
            _stat.Text = _rows.Count + " / " + source.Count + " 条";
            foreach (TextRowWidget w in _pool)
            {
                // 先断线，再摘节点，最后排队释放：控件池是复用的，漏一条就是"死委托 + 活按钮"。
                w.Wires.UnwireAll();
                if (w.Root.GetParent() == _content) _content.RemoveChild(w.Root);
                w.Root.QueueFree();
            }
            _pool.Clear();
            _content.CustomMinimumSize = new Vector2(ContentW, Math.Max(1, _rows.Count) * RowH);
            _content.Size = new Vector2(ContentW, Math.Max(1, _rows.Count) * RowH);
            Relayout();
        }

        private static bool Matches(TextRowInfo info, string filter)
        {
            return info.Key.ToLowerInvariant().Contains(filter)
                || info.EntityId.ToLowerInvariant().Contains(filter)
                || info.Zh.ToLowerInvariant().Contains(filter)
                || info.En.ToLowerInvariant().Contains(filter)
                || info.Note.ToLowerInvariant().Contains(filter);
        }

        private void EnsurePool(int count)
        {
            while (_pool.Count < count)
            {
                TextRowWidget w = CreateWidget();
                _pool.Add(w);
                _content.AddChild(w.Root);
            }
        }

        private void Relayout()
        {
            if (_scroll == null || _content == null) return;
            float scrollY = (float)_scroll.ScrollVertical;
            float viewH = Math.Max(_scroll.Size.Y, RowH);
            int first = Math.Max(0, (int)(scrollY / RowH) - 1);
            int visible = (int)(viewH / RowH) + 3;
            EnsurePool(visible);
            float width = Math.Max(ContentW, _scroll.Size.X - 2f);
            for (int k = 0; k < _pool.Count; k++)
            {
                TextRowWidget w = _pool[k];
                int index = first + k;
                if (index >= _rows.Count)
                {
                    w.Root.Visible = false;
                    w.RowIndex = -1;
                    continue;
                }
                w.Root.Visible = true;
                w.Root.Position = new Vector2(0, index * RowH);
                w.Root.Size = new Vector2(width, RowH);
                if (w.RowIndex != index) Bind(w, index);
            }
        }

        // ===================================================================
        // 行控件
        // ===================================================================
        private sealed class TextRowWidget
        {
            public PanelContainer Root;
            public Label KeyLabel;
            public Label NoteLabel;
            public Label EntityLabel;
            public TextEdit ZhEdit;
            public TextEdit EnEdit;
            public HFlowContainer Chips;
            public Button More;
            public PopupMenu ChipMenu;
            public Label ZhPreview;
            public Label EnPreview;
            public Label Badge;
            public int RowIndex = -1;
            public string Key = "";
            public string ChipOwner = "";
            public bool Binding;
            /// <summary>本行挂出去的全部具名接线；行被回收时必须先 UnwireAll。</summary>
            public readonly StudioWires Wires = new StudioWires();
            /// <summary>变量芯片是一次性控件（每次重绑都重建），单独一本账便于只清它们。</summary>
            public readonly StudioWires ChipWires = new StudioWires();
        }

        private TextRowWidget CreateWidget()
        {
            var w = new TextRowWidget();
            var panel = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
            panel.AddThemeStyleboxOverride("panel", StudioSkin.Box(StudioSkin.Panel, StudioSkin.StrokeSoft, 6, 1, 8f, 6f));
            w.Root = panel;

            var h = StudioSkin.HBox(8);
            panel.AddChild(h);

            var keyBox = StudioSkin.VBox(1);
            keyBox.CustomMinimumSize = new Vector2(ColKey, 0);
            w.KeyLabel = StudioSkin.Label("", StudioSkin.FontSmall, StudioSkin.Gold);
            w.KeyLabel.Name = "prog_key";
            w.KeyLabel.ClipText = true;
            w.KeyLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            w.KeyLabel.Visible = false;
            keyBox.AddChild(w.KeyLabel);
            w.NoteLabel = StudioSkin.Label("", 10, StudioSkin.Dim);
            w.NoteLabel.ClipText = true;
            keyBox.AddChild(w.NoteLabel);
            h.AddChild(keyBox);

            // 关联对象列：只放实体 id（没有关联就写 —）。状态徽章放到预览列下面。
            var entityBox = StudioSkin.VBox(1);
            entityBox.CustomMinimumSize = new Vector2(ColEntity, 0);
            entityBox.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            w.EntityLabel = StudioSkin.Label("", StudioSkin.FontSmall, StudioSkin.Cyan);
            w.EntityLabel.ClipText = true;
            w.EntityLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            entityBox.AddChild(w.EntityLabel);
            h.AddChild(entityBox);

            w.ZhEdit = MakeEditor(ColZh, "zh");
            w.Wires.Wire(w.ZhEdit, TextEdit.SignalName.TextChanged,
                new StudioRelay { Handler = () => OnZhTextChanged(w) });
            w.Wires.Wire(w.ZhEdit, Control.SignalName.FocusEntered,
                new StudioRelay { Handler = () => OnZhFocusEntered(w) });
            h.AddChild(w.ZhEdit);

            w.EnEdit = MakeEditor(ColEn, "en");
            w.Wires.Wire(w.EnEdit, TextEdit.SignalName.TextChanged,
                new StudioRelay { Handler = () => OnEnTextChanged(w) });
            w.Wires.Wire(w.EnEdit, Control.SignalName.FocusEntered,
                new StudioRelay { Handler = () => OnEnFocusEntered(w) });
            h.AddChild(w.EnEdit);

            var chipBox = StudioSkin.VBox(2);
            chipBox.CustomMinimumSize = new Vector2(ColChips, 0);
            w.Chips = new HFlowContainer();
            w.Chips.AddThemeConstantOverride("h_separation", 3);
            w.Chips.AddThemeConstantOverride("v_separation", 3);
            chipBox.AddChild(w.Chips);
            w.More = StudioSkin.Button("更多变量…", StudioSkin.Dim, 20);
            w.More.AddThemeFontSizeOverride("font_size", 10);
            w.More.Visible = false;
            w.Wires.Wire(w.More, BaseButton.SignalName.Pressed,
                new StudioRelay { Handler = () => OnChipMorePressed(w) });
            chipBox.AddChild(w.More);
            w.ChipMenu = new PopupMenu { Name = "chip_menu" };
            w.Wires.Wire(w.ChipMenu, PopupMenu.SignalName.IdPressed,
                new StudioRelay { LongHandler = id => OnChipPicked(w, id) }, "FireLong");
            chipBox.AddChild(w.ChipMenu);
            h.AddChild(chipBox);

            var previewBox = StudioSkin.VBox(1);
            previewBox.CustomMinimumSize = new Vector2(ColPreview, 0);
            w.ZhPreview = StudioSkin.Label("", StudioSkin.FontSmall, StudioSkin.Text);
            w.ZhPreview.Name = "prog_preview_zh";
            w.ZhPreview.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            w.ZhPreview.MaxLinesVisible = 3;
            w.ZhPreview.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            previewBox.AddChild(w.ZhPreview);
            w.EnPreview = StudioSkin.Label("", 10, StudioSkin.Dim);
            w.EnPreview.Name = "prog_preview_en";
            w.EnPreview.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            w.EnPreview.MaxLinesVisible = 2;
            w.EnPreview.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            previewBox.AddChild(w.EnPreview);
            w.Badge = StudioSkin.Label("", 10, StudioSkin.Dim);
            w.Badge.ClipText = true;
            previewBox.AddChild(w.Badge);
            h.AddChild(previewBox);

            return w;
        }

        private static TextEdit MakeEditor(float width, string lang)
        {
            var t = new TextEdit
            {
                CustomMinimumSize = new Vector2(width, 76),
                WrapMode = TextEdit.LineWrappingMode.Boundary,
                ScrollFitContentHeight = false,
                MouseDefaultCursorShape = Control.CursorShape.Ibeam,
                PlaceholderText = lang == "zh" ? "中文模板（可空行分段）" : "英文模板（可空行分段）",
            };
            t.AddThemeFontSizeOverride("font_size", StudioSkin.FontBody);
            t.AddThemeStyleboxOverride("normal", StudioSkin.Box(StudioSkin.CardDeep, StudioSkin.StrokeSoft, 5, 1, 6f, 4f));
            t.AddThemeStyleboxOverride("focus", StudioSkin.Box(StudioSkin.CardDeep, StudioSkin.Cyan, 5, 1, 6f, 4f));
            return t;
        }

        // ---- 行内具名回调（信号参数在前、Bind 参数在后）-------------------------
        private void OnZhTextChanged(TextRowWidget w) => OnEdited(w, w.ZhEdit, "zh");

        private void OnEnTextChanged(TextRowWidget w) => OnEdited(w, w.EnEdit, "en");

        private void OnZhFocusEntered(TextRowWidget w)
        {
            _lastEdit = w.ZhEdit;
            _lastEditLang = "zh";
        }

        private void OnEnFocusEntered(TextRowWidget w)
        {
            _lastEdit = w.EnEdit;
            _lastEditLang = "en";
        }

        private void OnChipMorePressed(TextRowWidget w)
        {
            if (w.ChipMenu == null || !GodotObject.IsInstanceValid(w.ChipMenu)) return;
            w.ChipMenu.Position = DisplayServer.MouseGetPosition();
            w.ChipMenu.Popup();
        }

        private void Bind(TextRowWidget w, int index)
        {
            TextRowInfo info = _rows[index];
            w.Binding = true;
            w.RowIndex = index;
            w.Key = info.Key;
            w.KeyLabel.Text = info.Key;
            w.KeyLabel.Visible = _showKeys != null && _showKeys.ButtonPressed;
            w.KeyLabel.TooltipText = info.Key + (info.Note.Length > 0 ? "\n" + info.Note : "");
            w.NoteLabel.Text = info.Note;
            w.EntityLabel.Text = info.EntityId.Length > 0 ? info.EntityKind + " · " + info.EntityId : "—";
            w.EntityLabel.TooltipText = w.EntityLabel.Text;
            w.ZhEdit.Text = info.Zh;
            w.EnEdit.Text = info.En;
            w.Binding = false;
            BuildChips(w, info);
            UpdatePreview(w, info);
            w.EnPreview.Visible = _showEn.ButtonPressed;
        }

        private void OnEdited(TextRowWidget w, TextEdit edit, string lang)
        {
            if (w.Binding || w.Key.Length == 0) return;
            string err = _root.Doc.Model.SetText(w.Key, lang, edit.Text);
            if (err != null)
            {
                _root.SetStatus("拒绝编辑：" + err, StudioSkin.Red);
                return;
            }
            TextRowInfo info = _root.Doc.Model.FindTextRow(w.Key);
            if (info != null)
            {
                if (lang == "zh") info.Zh = edit.Text;
                else info.En = edit.Text;
            }
            _root.OnModelEdited();
            _root.SetStatus("已改一条文案（未保存）", StudioSkin.Gold);
            if (info != null) UpdatePreview(w, info);
        }

        // ===================================================================
        // 变量芯片
        // ===================================================================
        private void BuildChips(TextRowWidget w, TextRowInfo info)
        {
            string owner = info.EntityKind + ":" + info.EntityId;
            if (w.ChipOwner == owner) return;
            w.ChipOwner = owner;
            // 芯片是一次性控件：先断它们自己的线，再摘节点（不许碰行文本框的接线）。
            w.ChipWires.UnwireAll();
            foreach (Node child in w.Chips.GetChildren())
            {
                w.Chips.RemoveChild(child);
                child.QueueFree();
            }
            w.ChipMenu.Clear();
            if (info.EntityKind.Length == 0)
            {
                w.More.Visible = false;
                var none = StudioSkin.Label("运行时注入", 10, StudioSkin.Dim);
                none.TooltipText = "通用界面文案的 {n} 之类的值由代码在运行时提供，这里不做红字校验。";
                w.Chips.AddChild(none);
                return;
            }
            List<TextContexts.VarChip> chips = _root.Doc.Model.ChipsFor(info.EntityKind, info.EntityId);
            int shown = 0;
            foreach (TextContexts.VarChip chip in chips)
            {
                if (shown < 6)
                {
                    w.Chips.AddChild(MakeChip(w, chip.Name, chip.Label + " = " + chip.Value));
                    shown++;
                }
                w.ChipMenu.AddItem("{" + chip.Name + "}  " + chip.Label + " = " + chip.Value);
                w.ChipMenu.SetItemMetadata(w.ChipMenu.ItemCount - 1, chip.Name);
            }
            w.More.Visible = chips.Count > 6;
            if (chips.Count == 0) w.Chips.AddChild(StudioSkin.Label("无可引用变量", 10, StudioSkin.Dim));
        }

        private Button MakeChip(TextRowWidget w, string name, string tip)
        {
            var b = new Button
            {
                Text = "{" + name + "}",
                TooltipText = tip + "\n点击插入到光标处；Ctrl+点击复制",
                FocusMode = FocusModeEnum.None,
                CustomMinimumSize = new Vector2(0, 19),
            };
            b.AddThemeFontSizeOverride("font_size", 10);
            b.AddThemeColorOverride("font_color", StudioSkin.Cyan);
            b.AddThemeStyleboxOverride("normal", StudioSkin.Box(new Color(0.30f, 0.63f, 1f, 0.12f), new Color(0.30f, 0.63f, 1f, 0.45f), 5, 1, 5f, 0f));
            b.AddThemeStyleboxOverride("hover", StudioSkin.Box(new Color(0.30f, 0.63f, 1f, 0.24f), StudioSkin.Cyan, 5, 1, 5f, 0f));
            w.ChipWires.Wire(b, BaseButton.SignalName.Pressed,
                new StudioRelay { Handler = () => OnChipPressed(w, name) });
            w.ChipWires.Wire(b, Control.SignalName.GuiInput,
                new StudioRelay { InputHandler = ev => OnChipGuiInput(ev, w, name) }, "FireInput");
            return b;
        }

        private void OnChipPressed(TextRowWidget w, string name) => InsertVariable(w, name);


        /// <summary>芯片上的 Ctrl+点击 = 复制 `{变量}`（普通点击仍走 pressed 插入）。</summary>
        private void OnChipGuiInput(InputEvent ev, TextRowWidget w, string name)
        {
            _ = w;
            if (ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left && mb.CtrlPressed)
            {
                DisplayServer.ClipboardSet("{" + name + "}");
                _root.SetStatus("已复制 {" + name + "} 到剪贴板", StudioSkin.Cyan);
            }
        }

        private void OnChipIdPressed(long id, TextRowWidget w) => OnChipPicked(w, id);

        private void OnChipPicked(TextRowWidget w, long id)
        {
            int index = (int)id;
            if (index < 0 || index >= w.ChipMenu.ItemCount) return;
            string name = w.ChipMenu.GetItemMetadata(index).AsString();
            InsertVariable(w, name);
        }

        private void InsertVariable(TextRowWidget w, string name)
        {
            TextEdit target = (_lastEdit != null && IsAncestorOf(_lastEdit)) ? _lastEdit : w.ZhEdit;
            target.InsertTextAtCaret("{" + name + "}");
            target.GrabFocus();
            _root.SetStatus("插入 {" + name + "}（" + (_lastEditLang == "en" ? "英文" : "中文") + " 模板）", StudioSkin.Cyan);
        }

        // ===================================================================
        // 预览
        // ===================================================================
        private void UpdatePreview(TextRowWidget w, TextRowInfo info)
        {
            PreviewResult zh = _root.Doc.Model.Preview(info.Key, "zh");
            PreviewResult en = _root.Doc.Model.Preview(info.Key, "en");
            if (zh.Error.Length > 0)
            {
                w.ZhPreview.Text = "⚠ " + zh.Error;
                w.ZhPreview.AddThemeColorOverride("font_color", StudioSkin.Gold);
                w.Badge.Text = "无关联实体";
                w.Badge.AddThemeColorOverride("font_color", StudioSkin.Gold);
            }
            else
            {
                bool bad = zh.Unknown.Count > 0 && !zh.RuntimeVars;
                w.ZhPreview.Text = zh.Text.Length == 0 ? "（空模板）" : zh.Text;
                w.ZhPreview.AddThemeColorOverride("font_color", bad ? StudioSkin.Red : StudioSkin.Text);
                w.ZhPreview.TooltipText = zh.Text;
                if (zh.RuntimeVars)
                {
                    w.Badge.Text = "运行时参数";
                    w.Badge.AddThemeColorOverride("font_color", StudioSkin.Dim);
                }
                else if (bad)
                {
                    w.Badge.Text = "✘ " + string.Join(", ", zh.Unknown.ToArray());
                    w.Badge.AddThemeColorOverride("font_color", StudioSkin.Red);
                }
                else if (zh.Used.Count > 0)
                {
                    w.Badge.Text = "✔ " + string.Join(", ", zh.Used.ToArray());
                    w.Badge.AddThemeColorOverride("font_color", StudioSkin.Green);
                }
                else
                {
                    w.Badge.Text = info.EntityKind.Length > 0 ? "静态文本" : "通用";
                    w.Badge.AddThemeColorOverride("font_color", StudioSkin.Dim);
                }
            }
            w.EnPreview.Text = en.Text;
            w.EnPreview.AddThemeColorOverride("font_color", en.Unknown.Count > 0 && !en.RuntimeVars ? StudioSkin.Red : StudioSkin.Dim);
            w.EnPreview.TooltipText = en.Text;
        }

        /// <summary>数值工作台改完一格后调用：把受影响的可见预览立刻重算。</summary>
        public void RefreshAllPreviews()
        {
            foreach (TextRowWidget w in _pool)
            {
                if (w.RowIndex < 0 || w.RowIndex >= _rows.Count) continue;
                UpdatePreview(w, _rows[w.RowIndex]);
            }
        }

        public void RefreshEntity(string kind, string id)
        {
            foreach (TextRowWidget w in _pool)
            {
                if (w.RowIndex < 0 || w.RowIndex >= _rows.Count) continue;
                TextRowInfo info = _rows[w.RowIndex];
                if (info.EntityKind == kind && info.EntityId == id) UpdatePreview(w, info);
            }
        }

        /// <summary>当前过滤后实际列出的行数（自检用：验证搜索真的在过滤）。</summary>
        public int ListedRows() => _rows.Count;

        /// <summary>截图/自检用：直接把列表滚到某个像素位置（验证虚拟滚动真的在复用行）。</summary>
        public void ForceScroll(int pixels)
        {
            if (_scroll == null) return;
            _scroll.ScrollVertical = pixels;
            Relayout();
        }

        /// <summary>探针：返回可见行数与首行 key（自检 / 截图核对用）。</summary>
        public string ProbeText()
        {
            int visible = 0;
            foreach (TextRowWidget w in _pool) if (w.Root.Visible) visible++;
            return string.Format("group={0} rows={1} visible={2} first='{3}' en={4}",
                _group, _rows.Count, visible, _rows.Count > 0 ? _rows[0].Key : "-", _showEn.ButtonPressed);
        }
    }
}
#endif
