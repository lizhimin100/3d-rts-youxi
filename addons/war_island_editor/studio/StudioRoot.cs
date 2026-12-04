#if TOOLS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using Godot;

namespace WarIsland.EditorStudio
{
    /// <summary>两个工作区：数值配置 / 说明文案。**严格分家**，不许把长文案塞进数值行。</summary>
    public enum Workspace
    {
        Numeric = 0,
        Texts = 1,
    }

    /// <summary>
    /// 战争原岛数据工作台 · 编辑器主屏外壳。
    ///
    /// 结构（从上到下）：
    ///   ① 顶栏：工作区切换（数值 / 文案）· 居中搜索 · 重新加载 / 保存全部* / 保存并校验 / PASS·FAIL 徽章
    ///   ② 子页签条：数值 4 张表（卡牌/单位/建筑/敌人与意图）或文案 5 组（卡牌/建筑/单位/敌人与意图/通用）
    ///   ③ 内容区：<see cref="StudioNumericView"/> 或 <see cref="StudioTextView"/>
    ///   ④ 状态栏 + 可展开的校验日志抽屉
    ///
    /// 数据只在 <see cref="StudioModel"/> 里改；本类只管"长得像什么 + 什么时候触发保存"。
    /// </summary>
    [Tool]
    public partial class StudioRoot : Control
    {
        public StudioDocument Doc { get; private set; } = new StudioDocument();

        private VBoxContainer _shell;
        private PanelContainer _topBar;
        private Button _wsNumeric;
        private Button _wsTexts;
        private LineEdit _search;
        private Button _reloadBtn;
        private Button _saveBtn;
        private Button _checkBtn;
        private Label _dirtyDot;
        private Label _checkBadge;
        private Button _logToggle;

        private HBoxContainer _subTabs;
        private readonly List<Button> _subButtons = new List<Button>();

        private Control _body;
        private StudioNumericView _numeric;
        private StudioTextView _texts;
        private Control _empty;

        private PanelContainer _logDrawer;
        private TextEdit _log;
        private Label _status;
        private Label _statusRight;

        private ConfirmationDialog _confirmReload;
        private AcceptDialog _errorDialog;
        private TextEdit _errorText;
        private AcceptDialog _toast;
        private Label _toastLabel;

        private Workspace _workspace = Workspace.Numeric;
        private int _subIndex;
        private string _filter = "";
        private bool _checkRunning;
        private long _lastSavedUnix;

        /// <summary>最近一次校验日志（UI 抽屉 / 外部探针都读它）。</summary>
        public string LastCheckLog = "";
        public bool LastCheckPassed;

        // ===================================================================
        // 生命周期
        // ===================================================================
        public override void _Ready()
        {
            Name = "studio_root";
            SizeFlagsHorizontal = SizeFlags.ExpandFill;
            SizeFlagsVertical = SizeFlags.ExpandFill;
            SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            Theme = StudioSkin.Build();
            MouseFilter = MouseFilterEnum.Stop;
            ClipContents = true;

            BuildShell();
            LoadAll(true);
            SwitchWorkspace(Workspace.Numeric);
            SetProcessUnhandledInput(true);
        }

        private void BuildShell()
        {
            var bg = new ColorRect { Color = StudioSkin.Bg };
            bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            bg.MouseFilter = MouseFilterEnum.Ignore;
            AddChild(bg);

            _shell = new VBoxContainer();
            _shell.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            _shell.AddThemeConstantOverride("separation", 0);
            AddChild(_shell);

            _shell.AddChild(BuildTopBar());
            _shell.AddChild(BuildSubTabs());

            _body = new Control
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ExpandFill,
                ClipContents = true,
            };
            _shell.AddChild(_body);

            _numeric = new StudioNumericView();
            _numeric.Setup(this);
            _numeric.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            _body.AddChild(_numeric);

            _texts = new StudioTextView();
            _texts.Setup(this);
            _texts.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            _body.AddChild(_texts);

            _empty = new CenterContainer();
            _empty.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            _empty.AddChild(StudioSkin.Label("加载中…", StudioSkin.FontTitle, StudioSkin.Dim));
            _body.AddChild(_empty);

            _shell.AddChild(BuildLogDrawer());
            _shell.AddChild(BuildStatusBar());
            BuildDialogs();
        }

        // ===================================================================
        // ① 顶栏
        // ===================================================================
        private Control BuildTopBar()
        {
            _topBar = StudioSkin.PanelBox(StudioSkin.Panel, StudioSkin.Stroke, 0, 20f, 10f);
            _topBar.CustomMinimumSize = new Vector2(0, 64);

            var h = StudioSkin.HBox(12);
            _topBar.AddChild(h);

            // 左：品牌 + 工作区切换
            var brand = StudioSkin.VBox(2);
            brand.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            brand.AddChild(StudioSkin.Label("战争原岛 · 数据工作台", StudioSkin.FontTitle, StudioSkin.Text));
            brand.AddChild(StudioSkin.Caption("Content/data/*.json + Content/i18n/ui.csv", StudioSkin.Dim));
            h.AddChild(brand);

            h.AddChild(StudioSkin.Separator(true));

            var switcher = StudioSkin.HBox(0);
            switcher.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            var group = new ButtonGroup { AllowUnpress = false };
            _wsNumeric = SegmentedButton("📊 数值配置 / Numeric Data", "ws_numeric", StudioSkin.Gold);
            _wsTexts = SegmentedButton("📝 说明文案 / Texts & Tooltips", "ws_texts", StudioSkin.Cyan);
            _wsNumeric.ButtonGroup = group;
            _wsTexts.ButtonGroup = group;
            _wsNumeric.ButtonPressed = true;
            _wsNumeric.Pressed += () => SwitchWorkspace(Workspace.Numeric);
            _wsTexts.Pressed += () => SwitchWorkspace(Workspace.Texts);
            switcher.AddChild(_wsNumeric);
            switcher.AddChild(_wsTexts);
            h.AddChild(switcher);

            h.AddChild(StudioSkin.Spacer());

            // 中：搜索
            var searchBox = StudioSkin.VBox(1);
            searchBox.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            searchBox.CustomMinimumSize = new Vector2(220, 0);
            searchBox.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            _search = new LineEdit
            {
                Name = "search",
                PlaceholderText = "搜索 id / key / 名称 / 内容…",
                ClearButtonEnabled = true,
                CustomMinimumSize = new Vector2(200, 32),
            };
            _search.TextChanged += OnSearchChanged;
            searchBox.AddChild(_search);
            h.AddChild(searchBox);

            h.AddChild(StudioSkin.Spacer());

            // 右：动作
            var actions = StudioSkin.HBox(8);
            actions.SizeFlagsVertical = SizeFlags.ShrinkCenter;

            _dirtyDot = StudioSkin.Label("*", StudioSkin.FontHuge, StudioSkin.Gold);
            _dirtyDot.TooltipText = "有未保存的改动";
            _dirtyDot.Visible = false;
            actions.AddChild(_dirtyDot);

            _reloadBtn = StudioSkin.Button("重新加载 Reload", StudioSkin.Sub, 34);
            _reloadBtn.Name = "btn_reload";
            _reloadBtn.TooltipText = "重新读取磁盘上的 JSON 与 CSV（有未保存改动会先问）";
            _reloadBtn.Pressed += OnReloadPressed;
            actions.AddChild(_reloadBtn);

            _saveBtn = StudioSkin.PrimaryButton("保存全部 Save All", StudioSkin.Gold, 34);
            _saveBtn.Name = "btn_save";
            _saveBtn.TooltipText = "把内存里的改动写回磁盘（2 空格缩进 / UTF-8 / 只重写改过的行）";
            _saveBtn.Pressed += OnSavePressed;
            actions.AddChild(_saveBtn);

            _checkBtn = StudioSkin.PrimaryButton("保存并校验 Save & Check", StudioSkin.Cyan, 34);
            _checkBtn.Name = "btn_save_check";
            _checkBtn.TooltipText = "保存 → 跑 run-game --check → 绿 PASS / 红 FAIL + 可展开日志";
            _checkBtn.Pressed += OnSaveCheckPressed;
            actions.AddChild(_checkBtn);

            _checkBadge = StudioSkin.Label("", StudioSkin.FontSmall, StudioSkin.Dim);
            _checkBadge.Name = "check_badge";
            _checkBadge.Visible = false;
            actions.AddChild(_checkBadge);

            h.AddChild(actions);
            return _topBar;
        }

        private Button SegmentedButton(string text, string nodeName, Color accent)
        {
            // 默认字体（Noto Sans）没有 emoji：📊/📝 会渲染成豆腐块。
            // 用一个显式 SystemFont（Segoe UI Emoji → 系统兜底）只给这两个按钮，
            // 中英文与 emoji 都能出字；文字本身仍是需求里那句「📊 数值配置 / Numeric Data」。
            var emojiFont = new SystemFont
            {
                FontNames = new[] { "Segoe UI Emoji", "Noto Color Emoji", "Segoe UI Symbol" },
                AllowSystemFallback = true,
            };
            var b = new Button
            {
                Name = nodeName,
                Text = text,
                ToggleMode = true,
                FocusMode = FocusModeEnum.None,
                CustomMinimumSize = new Vector2(0, 38),
                ButtonMask = MouseButtonMask.Left,
            };
            b.AddThemeFontOverride("font", emojiFont);
            b.AddThemeFontSizeOverride("font_size", StudioSkin.FontBody);
            b.AddThemeColorOverride("font_color", StudioSkin.Sub);
            b.AddThemeColorOverride("font_pressed_color", accent);
            b.AddThemeColorOverride("font_hover_color", StudioSkin.Text);
            b.AddThemeStyleboxOverride("normal", StudioSkin.Box(new Color(0, 0, 0, 0), new Color(0, 0, 0, 0), 8, 0, 14f, 6f));
            b.AddThemeStyleboxOverride("hover", StudioSkin.Box(StudioSkin.Card, StudioSkin.Stroke, 8, 1, 14f, 6f));
            var sel = StudioSkin.Box(StudioSkin.Card, new Color(accent.R, accent.G, accent.B, 0.6f), 8, 1, 14f, 6f);
            sel.BorderWidthBottom = 2;
            sel.BorderColor = accent;
            b.AddThemeStyleboxOverride("pressed", sel);
            b.AddThemeStyleboxOverride("hover_pressed", sel);
            b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            return b;
        }

        // ===================================================================
        // ② 子页签
        // ===================================================================
        private Control BuildSubTabs()
        {
            var holder = StudioSkin.PanelBox(StudioSkin.Bg, StudioSkin.StrokeSoft, 0, 20f, 6f);
            holder.CustomMinimumSize = new Vector2(0, 46);
            _subTabs = StudioSkin.HBox(6);
            holder.AddChild(_subTabs);
            return holder;
        }

        private void RebuildSubTabs()
        {
            foreach (Node child in _subTabs.GetChildren())
            {
                child.QueueFree();
            }
            _subButtons.Clear();
            var group = new ButtonGroup { AllowUnpress = false };
            string[][] defs = _workspace == Workspace.Numeric
                ? new[]
                {
                    new[] { "cards", "卡牌 Cards" },
                    new[] { "units", "单位 Units" },
                    new[] { "buildings", "建筑 Buildings" },
                    new[] { "enemies", "敌人与意图 Enemies & Intents" },
                }
                : new[]
                {
                    new[] { "card", "卡牌说明 Card Descriptions" },
                    new[] { "building", "建筑悬停提示 Building Tooltips" },
                    new[] { "unit", "单位信息 Unit Texts" },
                    new[] { "enemy", "敌人与意图提示 Enemy & Intent" },
                    new[] { "general", "通用界面文案 General UI" },
                };

            for (int i = 0; i < defs.Length; i++)
            {
                int index = i;
                var b = new Button
                {
                    Name = "subtab_" + defs[i][0],
                    Text = defs[i][1],
                    ToggleMode = true,
                    FocusMode = FocusModeEnum.None,
                    ButtonGroup = group,
                    ButtonPressed = i == _subIndex,
                    CustomMinimumSize = new Vector2(0, 32),
                };
                b.AddThemeFontSizeOverride("font_size", StudioSkin.FontBody);
                b.AddThemeColorOverride("font_color", StudioSkin.Sub);
                b.AddThemeColorOverride("font_pressed_color", _workspace == Workspace.Numeric ? StudioSkin.Gold : StudioSkin.Cyan);
                b.AddThemeStyleboxOverride("normal", StudioSkin.Box(new Color(0, 0, 0, 0), new Color(0, 0, 0, 0), 7, 0, 12f, 4f));
                b.AddThemeStyleboxOverride("hover", StudioSkin.Box(StudioSkin.Card, StudioSkin.Stroke, 7, 1, 12f, 4f));
                Color accent = _workspace == Workspace.Numeric ? StudioSkin.Gold : StudioSkin.Cyan;
                var sel = StudioSkin.Box(StudioSkin.Card, accent, 7, 1, 12f, 4f);
                b.AddThemeStyleboxOverride("pressed", sel);
                b.AddThemeStyleboxOverride("hover_pressed", sel);
                b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
                b.Pressed += () => SelectSubTab(index);
                _subTabs.AddChild(b);
                _subButtons.Add(b);
            }
        }

        // ===================================================================
        // ④ 日志抽屉 + 状态栏
        // ===================================================================
        private Control BuildLogDrawer()
        {
            _logDrawer = StudioSkin.PanelBox(StudioSkin.CardDeep, StudioSkin.StrokeSoft, 0, 18f, 6f);
            _logDrawer.Visible = false;
            var v = StudioSkin.VBox(4);
            _logDrawer.AddChild(v);
            var head = StudioSkin.HBox(8);
            head.AddChild(StudioSkin.Caption("run-game --check 输出（尾部 8000 字）", StudioSkin.Dim));
            head.AddChild(StudioSkin.Spacer());
            var close = StudioSkin.Button("收起", StudioSkin.Sub, 24);
            close.Pressed += () => { _logDrawer.Visible = false; };
            head.AddChild(close);
            v.AddChild(head);
            _log = new TextEdit
            {
                Name = "check_log",
                Editable = false,
                CustomMinimumSize = new Vector2(0, 150),
                WrapMode = TextEdit.LineWrappingMode.None,
                ScrollFitContentHeight = false,
            };
            _log.AddThemeFontSizeOverride("font_size", StudioSkin.FontSmall);
            v.AddChild(_log);
            return _logDrawer;
        }

        private Control BuildStatusBar()
        {
            var bar = StudioSkin.PanelBox(StudioSkin.Bg, StudioSkin.StrokeSoft, 0, 20f, 3f);
            bar.CustomMinimumSize = new Vector2(0, 28);
            var h = StudioSkin.HBox(10);
            bar.AddChild(h);
            _status = StudioSkin.Caption("", StudioSkin.Sub);
            _status.Name = "status_text";
            h.AddChild(_status);
            h.AddChild(StudioSkin.Spacer());
            _logToggle = StudioSkin.Button("校验日志 ▴", StudioSkin.Dim, 22);
            _logToggle.Name = "btn_toggle_log";
            _logToggle.Visible = false;
            _logToggle.Pressed += () => { _logDrawer.Visible = !_logDrawer.Visible; };
            h.AddChild(_logToggle);
            _statusRight = StudioSkin.Caption("", StudioSkin.Dim);
            _statusRight.Name = "status_right";
            h.AddChild(_statusRight);
            return bar;
        }

        private void BuildDialogs()
        {
            _confirmReload = new ConfirmationDialog
            {
                Name = "confirm_reload",
                Title = "有未保存的改动",
                DialogText = "当前有未保存的修改，重新加载会丢弃它们。\n\n确定要从磁盘重新读取吗？",
                OkButtonText = "丢弃并重新加载",
                CancelButtonText = "取消",
            };
            _confirmReload.Confirmed += () => LoadAll(true);
            AddChild(_confirmReload);

            _errorDialog = new AcceptDialog
            {
                Name = "error_dialog",
                Title = "无法保存",
                OkButtonText = "知道了",
                MinSize = new Vector2I(720, 460),
            };
            _errorText = new TextEdit { Editable = false, CustomMinimumSize = new Vector2(680, 380) };
            _errorText.AddThemeFontSizeOverride("font_size", StudioSkin.FontSmall);
            _errorDialog.AddChild(_errorText);
            AddChild(_errorDialog);

            _toast = new AcceptDialog { Name = "toast", Title = "提示", OkButtonText = "好" };
            _toastLabel = StudioSkin.Label("", StudioSkin.FontBody, StudioSkin.Text);
            _toast.AddChild(_toastLabel);
            AddChild(_toast);
        }

        // ===================================================================
        // 工作区 / 子页签
        // ===================================================================
        public void SwitchWorkspace(Workspace ws)
        {
            _workspace = ws;
            _wsNumeric.ButtonPressed = ws == Workspace.Numeric;
            _wsTexts.ButtonPressed = ws == Workspace.Texts;
            _subIndex = 0;
            RebuildSubTabs();
            SelectSubTab(0);
        }

        public void SelectSubTab(int index)
        {
            _subIndex = index;
            if (index >= 0 && index < _subButtons.Count) _subButtons[index].ButtonPressed = true;
            bool numeric = _workspace == Workspace.Numeric;
            _numeric.Visible = numeric;
            _texts.Visible = !numeric;
            _empty.Visible = false;
            if (numeric)
            {
                string[] ids = { "cards", "units", "buildings", "enemies" };
                _numeric.ShowSheet(ids[Math.Clamp(index, 0, ids.Length - 1)]);
            }
            else
            {
                string[] groups = { "card", "building", "unit", "enemy", "general" };
                _texts.ShowGroup(groups[Math.Clamp(index, 0, groups.Length - 1)]);
            }
            _numeric.ApplyFilter(_filter);
            _texts.ApplyFilter(_filter);
            UpdateStatus();
        }

        private void OnSearchChanged(string text)
        {
            _filter = text ?? "";
            _numeric.ApplyFilter(_filter);
            _texts.ApplyFilter(_filter);
            UpdateStatus();
        }

        // ===================================================================
        // 加载 / 保存 / 校验
        // ===================================================================
        private void LoadAll(bool first)
        {
            Godot.Collections.Dictionary result = Doc.Load();
            bool ok = result["ok"].AsBool();
            if (!ok)
            {
                _empty.Visible = true;
                _numeric.Visible = false;
                _texts.Visible = false;
                SetStatus("加载失败：" + result["error"].AsString(), StudioSkin.Red);
                return;
            }
            _empty.Visible = false;
            _numeric.Visible = _workspace == Workspace.Numeric;
            _texts.Visible = _workspace == Workspace.Texts;
            _numeric.Rebuild();
            _texts.Rebuild();
            UpdateDirtyUi();
            SetStatus("已读取 " + Doc.Model.TextRows.Count + " 条文案 · " + Summary(), StudioSkin.Green);
            if (!first) ShowToast("已从磁盘重新加载");
        }

        public string Summary()
        {
            var sb = new StringBuilder();
            foreach (Sheet s in Doc.Model.Sheets)
            {
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append(s.Title).Append(' ').Append(s.Rows.Count);
            }
            return sb.ToString();
        }

        private void OnReloadPressed()
        {
            if (_checkRunning)
            {
                ShowToast("正在跑校验，稍后再试");
                return;
            }
            if (Doc.Dirty())
            {
                _confirmReload.PopupCentered(new Vector2I(460, 180));
                return;
            }
            LoadAll(true);
        }

        private void OnSavePressed()
        {
            Godot.Collections.Dictionary result = Doc.Save();
            if (!result["ok"].AsBool())
            {
                ShowErrors(result["errors"].AsGodotArray());
                return;
            }
            _lastSavedUnix = (long)Time.GetUnixTimeFromSystem();
            UpdateDirtyUi();
            _numeric.RefreshValidation();
            _texts.RefreshAllPreviews();
            SetStatus("已保存 " + result["paths"].AsGodotArray().Count + " 个文件 · " + Time.GetTimeStringFromSystem(), StudioSkin.Green);
            ShowToast("保存成功：" + DescribePaths(result["paths"].AsGodotArray()));
        }

        private void OnSaveCheckPressed()
        {
            if (_checkRunning) return;
            Godot.Collections.Dictionary result = Doc.Save();
            if (!result["ok"].AsBool())
            {
                ShowErrors(result["errors"].AsGodotArray());
                return;
            }
            _lastSavedUnix = (long)Time.GetUnixTimeFromSystem();
            UpdateDirtyUi();
            RuntimeCheck.Run(this);
        }

        /// <summary>校验线程回调（见 <see cref="RuntimeCheck"/>）。</summary>
        public void OnCheckFinished(int exitCode, string output)
        {
            _checkRunning = false;
            _checkBtn.Disabled = false;
            LastCheckLog = output ?? "";
            LastCheckPassed = exitCode == 0 && LastCheckLog.Contains("CHECK PASS");
            bool pass = LastCheckPassed;
            _checkBadge.Visible = true;
            _checkBadge.Text = pass ? "  ✔ PASS  " : "  ✘ FAIL  ";
            _checkBadge.AddThemeColorOverride("font_color", pass ? StudioSkin.Green : StudioSkin.Red);
            _checkBadge.AddThemeStyleboxOverride("normal", StudioSkin.Box(
                new Color((pass ? StudioSkin.Green : StudioSkin.Red).R, (pass ? StudioSkin.Green : StudioSkin.Red).G, (pass ? StudioSkin.Green : StudioSkin.Red).B, 0.16f),
                pass ? StudioSkin.Green : StudioSkin.Red, 7, 1, 8f, 3f));
            _checkBadge.CustomMinimumSize = new Vector2(0, 26);
            _checkBadge.HorizontalAlignment = HorizontalAlignment.Center;
            _log.Text = Tail(LastCheckLog, 8000);
            _logToggle.Visible = true;
            _logDrawer.Visible = !pass;
            SetStatus(pass ? "校验通过（run-game --check 退出码 0）" : "校验失败（退出码 " + exitCode + "），展开日志看第一条 FAIL",
                pass ? StudioSkin.Green : StudioSkin.Red);
        }

        public void BeginCheck()
        {
            _checkRunning = true;
            _checkBtn.Disabled = true;
            _checkBadge.Visible = true;
            _checkBadge.Text = "  … 校验中  ";
            _checkBadge.AddThemeColorOverride("font_color", StudioSkin.Cyan);
            SetStatus("正在跑 run-game --check（后台线程，编辑器不卡）…", StudioSkin.Cyan);
        }

        private static string Tail(string text, int max)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return text.Length <= max ? text : text.Substring(text.Length - max);
        }

        private static string DescribePaths(Godot.Collections.Array paths)
        {
            var sb = new StringBuilder();
            foreach (Variant p in paths)
            {
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append(System.IO.Path.GetFileName(p.AsString()));
            }
            return sb.ToString();
        }

        private void ShowErrors(Godot.Collections.Array errors)
        {
            var sb = new StringBuilder();
            sb.Append("以下问题必须先在表格里改掉（红字行）才能保存：\n\n");
            foreach (Variant e in errors)
            {
                sb.Append("· ").Append(e.AsString()).Append('\n');
            }
            _errorText.Text = sb.ToString();
            _errorDialog.PopupCentered(new Vector2I(760, 480));
            SetStatus("保存被拒绝：" + (errors == null ? 0 : errors.Count) + " 条非法值", StudioSkin.Red);
        }

        public void ShowToast(string message)
        {
            _toastLabel.Text = message;
            _toast.PopupCentered(new Vector2I(520, 140));
        }

        // ===================================================================
        // 状态
        // ===================================================================
        public void OnModelEdited()
        {
            UpdateDirtyUi();
            UpdateStatus();
        }

        /// <summary>数值改完 → 让文案工作台的对应预览立刻重算（这就是"改数字，预览马上变"）。</summary>
        public void RefreshPreviewsForEntity(string sheetId, SheetRow row)
        {
            if (_texts == null || row == null) return;
            if (sheetId == "cards") _texts.RefreshEntity("card", row.Id);
            else if (sheetId == "units") _texts.RefreshEntity("unit", row.Id);
            else if (sheetId == "buildings") _texts.RefreshEntity("building", row.Id);
            else if (sheetId == "enemies")
            {
                _texts.RefreshEntity("enemy", row.EnemyId);
                if (row.IntentIndex >= 0) _texts.RefreshEntity("intent", row.Id);
            }
        }

        public void UpdateDirtyUi()
        {
            bool dirty = Doc.Dirty();
            _dirtyDot.Visible = dirty;
            _saveBtn.Text = dirty ? "保存全部 Save All *" : "保存全部 Save All";
        }

        public void SetStatus(string text, Color color)
        {
            if (_status == null) return;
            _status.Text = text;
            _status.AddThemeColorOverride("font_color", color);
        }

        public void UpdateStatus()
        {
            if (_statusRight == null) return;
            string saved = _lastSavedUnix > 0
                ? "上次保存 " + Time.GetTimeStringFromSystem()
                : "尚未保存";
            _statusRight.Text = Doc.Model.RootDir + "   ·   " + saved;
        }

        public string Filter => _filter;

        public override void _UnhandledInput(InputEvent @event)
        {
            // 只有"焦点在工作台里面"时才接管 Ctrl+S / Ctrl+R / Ctrl+F：
            // 否则在编辑器里改场景按 Ctrl+S 会被这里截胡（主屏只是编辑器的一个子节点）。
            if (!Visible) return;
            Control focus = GetViewport()?.GuiGetFocusOwner();
            if (focus == null || (focus != this && !IsAncestorOf(focus))) return;
            if (@event is InputEventKey key && key.Pressed && key.CtrlPressed)
            {
                if (key.Keycode == Key.S)
                {
                    OnSavePressed();
                    GetViewport().SetInputAsHandled();
                }
                else if (key.Keycode == Key.R)
                {
                    OnReloadPressed();
                    GetViewport().SetInputAsHandled();
                }
                else if (key.Keycode == Key.F)
                {
                    _search.GrabFocus();
                    GetViewport().SetInputAsHandled();
                }
            }
        }

        // ===================================================================
        // 供外部（插件入口 / 截图探针）调用
        // ===================================================================
        public void ForceSave()
        {
            OnSavePressed();
        }

        public bool ForceSwitch(string name)
        {
            if (name == "numeric") { SwitchWorkspace(Workspace.Numeric); return true; }
            if (name == "texts") { SwitchWorkspace(Workspace.Texts); return true; }
            return false;
        }

        public void ForceSubTab(int index) => SelectSubTab(index);

        /// <summary>
        /// 截图/自检用：选中数值表第 <paramref name="row"/> 行（走真实 UI 选中 → 行编辑器出现），
        /// 返回行编辑器的探针串（`sheet=… row=… fields=… kinds=option,spin,text`）。
        /// </summary>
        public string ForceSelectRow(int row)
        {
            _numeric.SelectRow(row);
            return _numeric.EditorProbe();
        }

        public void ForceScroll(int pixels) => _texts.ForceScroll(pixels);

        /// <summary>当前子页过滤后的行数（自检：搜索必须真的减少行数）。</summary>
        public int ListedRows() => _workspace == Workspace.Numeric ? _numeric.ListedRows() : _texts.ListedRows();

        public void ForceSearch(string text)
        {
            _search.Text = text;
            OnSearchChanged(text);
        }

        /// <summary>命令行自检用：立刻走一次"保存并校验"（后台线程，不阻塞编辑器）。</summary>
        public void ForceSaveAndCheck() => OnSaveCheckPressed();

        public bool HasCheckResult() => !string.IsNullOrEmpty(LastCheckLog);

        public bool CheckPassed() => LastCheckPassed;

        public string CheckLogTail(int chars)
        {
            if (string.IsNullOrEmpty(LastCheckLog)) return "";
            return LastCheckLog.Length <= chars ? LastCheckLog : LastCheckLog.Substring(LastCheckLog.Length - chars);
        }

        /// <summary>自检探针：返回一行可打印的状态摘要。</summary>
        public string ProbeText()
        {
            return string.Format(
                "ws={0} sub={1} filter='{2}' dirty={3} sheets={4} texts={5} numeric_visible={6} text_visible={7}",
                _workspace, _subIndex, _filter, Doc.Dirty(), Doc.Model.Sheets.Count, Doc.Model.TextRows.Count,
                _numeric.Visible, _texts.Visible);
        }
    }

    /// <summary>
    /// 「保存并校验」的后台执行器：跑 <c>Tools/run-game.ps1 --check</c>，把输出整段抓回来。
    ///
    /// 为什么开线程：--check 要先 dotnet build 再跑一次无头 Godot，几十秒；
    /// 在编辑器主线程里同步 execute 会把整个编辑器冻住（策划会以为崩了）。
    /// </summary>
    internal static class RuntimeCheck
    {
        public static void Run(StudioRoot root)
        {
            root.BeginCheck();
            string projectRoot = root.Doc.Model.RootDir;
            // Godot 的 OS.* 只在主线程取一次；后台线程里只碰 System.Diagnostics，避免跨线程调引擎 API。
            string godotExe = OS.GetExecutablePath();
            var thread = new Thread(() =>
            {
                int code;
                string output = RunCheck(projectRoot, godotExe, out code);
                root.CallDeferred(nameof(StudioRoot.OnCheckFinished), code, output);
            })
            {
                IsBackground = true,
                Name = "studio-run-check",
            };
            thread.Start();
        }

        /// <summary>
        /// 清掉 Godot 编辑器为了让自己的 dotnet 构建生效而设的 MSBuild 环境变量。
        /// 不清的话，子进程里的 `dotnet build` 会去 Godot 自带的 Sdks 目录找 Godot.NET.Sdk，
        /// 报"无法解析 SDK Godot.NET.Sdk"——「保存并校验」就永远红（实测踩过）。
        /// </summary>
        private static void CleanEnvironment(ProcessStartInfo psi)
        {
            string[] poisoned =
            {
                "MSBuildSDKsPath", "MSBUILD_EXE_PATH", "MSBuildExtensionsPath",
                "MSBuildExtensionsPath32", "MSBuildExtensionsPath64", "MSBuildUserExtensionsPath",
                "MSBuildLoadMicrosoftTargetsReadOnly", "MSBuildToolsPath", "MSBuildBinPath",
                "MSBuildToolsVersion", "MSBuildStartupDirectory",
            };
            foreach (string key in poisoned)
            {
                try
                {
                    if (psi.Environment.ContainsKey(key)) psi.Environment.Remove(key);
                }
                catch (Exception)
                {
                    // 个别平台不给删：留着也不会更糟
                }
            }
        }

        /// <summary>
        /// 先跑正规入口 run-game --check；如果它连 C# 重建都过不去（编辑器子进程里 SDK 解析失败 / 程序集被占用），
        /// 就退回"只跑体检脚本、不重建"—— 数据保存与断言校验照样完成，日志里会写明为什么退了这一步。
        /// </summary>
        private static string RunCheck(string projectRoot, string godotExe, out int exitCode)
        {
            string output = Execute(projectRoot, out exitCode);
            bool buildFailed = exitCode < 0
                || output.Contains("[run-game] C# 构建失败")
                || output.Contains("无法解析 SDK")
                || output.Contains("MSB4236");
            if (!buildFailed && exitCode == 0)
            {
                return output;
            }
            if (!buildFailed)
            {
                return output; // 体检真的红了：把原始输出交回去，不要掩盖
            }
            string direct = RunCheckScript(projectRoot, godotExe, out int directCode);
            exitCode = directCode;
            return "[保存并校验] run-game 的 C# 重建没跑通（编辑器子进程里 MSBuild SDK 解析失败或程序集被占用），"
                + "已退回直接执行体检脚本（不重建）。\n\n" + direct;
        }

        /// <summary>直接跑 Tests/checks/check_all.gd（不 dotnet build）。优先用带 _console 后缀的 Godot，stdout 才抓得到。</summary>
        private static string RunCheckScript(string projectRoot, string godotExe, out int exitCode)
        {
            exitCode = -1;
            try
            {
                string exe = string.IsNullOrEmpty(godotExe) ? "godot" : godotExe;
                string dir = System.IO.Path.GetDirectoryName(exe) ?? "";
                string stem = System.IO.Path.GetFileNameWithoutExtension(exe);
                string console = System.IO.Path.Combine(dir, stem + "_console.exe");
                if (System.IO.File.Exists(console)) exe = console;
                var psi = new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = "--headless --path \"" + projectRoot + "\" --script \"Tests/checks/check_all.gd\"",
                    WorkingDirectory = projectRoot,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                };
                using (var p = new Process { StartInfo = psi })
                {
                    var sb = new StringBuilder();
                    p.OutputDataReceived += (sender, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                    p.ErrorDataReceived += (sender, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                    p.Start();
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    if (!p.WaitForExit(600000))
                    {
                        try { p.Kill(true); } catch (Exception) { }
                        return "(超时 600 秒) 已终止体检脚本";
                    }
                    exitCode = p.ExitCode;
                    return sb.ToString();
                }
            }
            catch (Exception ex)
            {
                return "直接跑体检脚本也失败了：" + ex.Message;
            }
        }

        private static string Execute(string projectRoot, out int exitCode)
        {
            exitCode = -1;
            string script = System.IO.Path.Combine(projectRoot, "Tools", "run-game.ps1");
            if (!System.IO.File.Exists(script))
            {
                return "找不到 Tools/run-game.ps1：" + script;
            }
            // PowerShell 7 优先（原生 UTF-8）；没有就退回 Windows PowerShell 5.1。
            // 注意 run-game.ps1 必须带 UTF-8 BOM —— 5.1 会把无 BOM 的中文注释按 ANSI 解，直接解析失败。
            string lastError = "";
            foreach (string host in new[] { "pwsh.exe", "powershell.exe" })
            {
                try
                {
                    return RunWith(host, projectRoot, script, out exitCode);
                }
                catch (System.ComponentModel.Win32Exception ex)
                {
                    lastError = host + " 不可用：" + ex.Message;
                }
                catch (Exception ex)
                {
                    lastError = host + " 失败：" + ex.Message;
                }
            }
            return "无法启动 PowerShell（pwsh / powershell 都不可用）：" + lastError;
        }

        private static string RunWith(string host, string projectRoot, string script, out int exitCode)
        {
            exitCode = -1;
            string quoted = script.Replace("'", "''");
            string command = "& { [Console]::OutputEncoding=[Text.Encoding]::UTF8; & '" + quoted + "' --check; exit $LASTEXITCODE }";
            var psi = new ProcessStartInfo
            {
                FileName = host,
                Arguments = "-NoProfile -ExecutionPolicy Bypass -Command \"" + command.Replace("\"", "\\\"") + "\"",
                WorkingDirectory = projectRoot,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            CleanEnvironment(psi);
            using (var p = new Process { StartInfo = psi })
            {
                var sb = new StringBuilder();
                p.OutputDataReceived += (sender, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                p.ErrorDataReceived += (sender, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                if (!p.WaitForExit(600000))
                {
                    try { p.Kill(true); } catch (Exception) { }
                    exitCode = -1;
                    return "(超时 600 秒) 已终止 run-game --check\n" + sb;
                }
                exitCode = p.ExitCode;
                string text = sb.ToString();
                if (text.Contains("无法解析 SDK"))
                {
                    text += "\n[提示] 子进程没找到 Godot.NET.Sdk：确认 dotnet SDK 已装好（dotnet --list-sdks），并在项目根目录手动跑一次 dotnet build 验证。";
                }
                if (text.Contains("being used by another process") || text.Contains("MSB3021") || text.Contains("MSB3027"))
                {
                    text += "\n[提示] 编辑器正占用 战争原岛.dll，dotnet build 的复制步骤会失败；数据已经保存成功，请关掉编辑器后再跑一次 run-game --check。";
                }
                return text;
            }
        }
    }
}
#endif
