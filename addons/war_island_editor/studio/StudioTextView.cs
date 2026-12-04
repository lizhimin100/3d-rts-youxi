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
        private readonly List<TextRowWidget> _pool = new List<TextRowWidget>();
        private readonly List<TextRowInfo> _rows = new List<TextRowInfo>();
        private string _group = "card";
        private string _filter = "";
        private TextEdit _lastEdit;
        private string _lastEditLang = "zh";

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
                "多行模板 · {变量} 点芯片插入（Ctrl+点击复制）· 预览用内存当前值",
                StudioSkin.Dim);
            hint.TooltipText = "中文 / 英文模板可直接写多行；{变量} 点右侧芯片插入（Ctrl+点击 = 复制到剪贴板）。"
                + "预览用的是数值工作台内存里的当前值 —— 在单位表改一个 hp，这里不用保存就立刻变。";
            hint.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            hint.AutowrapMode = TextServer.AutowrapMode.Off;
            hint.ClipText = true;
            hint.CustomMinimumSize = new Vector2(240, 0);
            h.AddChild(hint);
            _showEn = new CheckBox
            {
                Text = "英文预览",
                ButtonPressed = true,
                FocusMode = FocusModeEnum.None,
                CustomMinimumSize = new Vector2(96, 0),
            };
            _showEn.AddThemeFontSizeOverride("font_size", StudioSkin.FontSmall);
            _showEn.Toggled += OnShowEnToggled;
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
            _scroll.GetVScrollBar().ValueChanged += _ => Relayout();
            _scroll.GetHScrollBar().ValueChanged += _ => Relayout();
            _scroll.Resized += Relayout;
        }

        private Control BuildHeaderRow()
        {
            var h = StudioSkin.HBox(8);
            h.CustomMinimumSize = new Vector2(ContentW - 20f, 0);
            h.AddChild(HeaderCell("text_key（只读）", ColKey, StudioSkin.Gold));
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
            foreach (TextRowInfo info in model.TextRowsOf(_group))
            {
                if (filter.Length > 0 && !Matches(info, filter)) continue;
                _rows.Add(info);
            }
            _stat.Text = _rows.Count + " / " + model.TextRowsOf(_group).Count + " 条";
            foreach (TextRowWidget w in _pool)
            {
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
            w.KeyLabel.ClipText = true;
            w.KeyLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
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
            w.ZhEdit.TextChanged += () => OnEdited(w, w.ZhEdit, "zh");
            w.ZhEdit.FocusEntered += () => { _lastEdit = w.ZhEdit; _lastEditLang = "zh"; };
            h.AddChild(w.ZhEdit);

            w.EnEdit = MakeEditor(ColEn, "en");
            w.EnEdit.TextChanged += () => OnEdited(w, w.EnEdit, "en");
            w.EnEdit.FocusEntered += () => { _lastEdit = w.EnEdit; _lastEditLang = "en"; };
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
            w.More.Pressed += () => { if (w.ChipMenu != null) w.ChipMenu.Position = new Vector2I((int)DisplayServer.MouseGetPosition().X, (int)DisplayServer.MouseGetPosition().Y); w.ChipMenu?.Popup(); };
            chipBox.AddChild(w.More);
            w.ChipMenu = new PopupMenu { Name = "chip_menu" };
            chipBox.AddChild(w.ChipMenu);
            h.AddChild(chipBox);

            var previewBox = StudioSkin.VBox(1);
            previewBox.CustomMinimumSize = new Vector2(ColPreview, 0);
            w.ZhPreview = StudioSkin.Label("", StudioSkin.FontSmall, StudioSkin.Text);
            w.ZhPreview.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            w.ZhPreview.MaxLinesVisible = 3;
            w.ZhPreview.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            previewBox.AddChild(w.ZhPreview);
            w.EnPreview = StudioSkin.Label("", 10, StudioSkin.Dim);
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
                PlaceholderText = lang == "zh" ? "中文模板（可空行分段）" : "English template",
            };
            t.AddThemeFontSizeOverride("font_size", StudioSkin.FontBody);
            t.AddThemeStyleboxOverride("normal", StudioSkin.Box(StudioSkin.CardDeep, StudioSkin.StrokeSoft, 5, 1, 6f, 4f));
            t.AddThemeStyleboxOverride("focus", StudioSkin.Box(StudioSkin.CardDeep, StudioSkin.Cyan, 5, 1, 6f, 4f));
            return t;
        }

        private void Bind(TextRowWidget w, int index)
        {
            TextRowInfo info = _rows[index];
            w.Binding = true;
            w.RowIndex = index;
            w.Key = info.Key;
            w.KeyLabel.Text = info.Key;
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
            _root.SetStatus("已改文案 " + w.Key + "（未保存）", StudioSkin.Gold);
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
            foreach (Node child in w.Chips.GetChildren()) child.QueueFree();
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
            w.ChipMenu.IdPressed += id => OnChipPicked(w, id);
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
            b.Pressed += () => InsertVariable(w, name);
            b.GuiInput += ev =>
            {
                if (ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left && mb.CtrlPressed)
                {
                    DisplayServer.ClipboardSet("{" + name + "}");
                    _root.SetStatus("已复制 {" + name + "} 到剪贴板", StudioSkin.Cyan);
                }
            };
            return b;
        }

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
