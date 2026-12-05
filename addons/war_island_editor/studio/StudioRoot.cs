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
        /// <summary>与 <see cref="_subButtons"/> 一一对应的页签 id（cards/units/... 或 card/building/...）。</summary>
        private readonly List<string> _subKeys = new List<string>();
        /// <summary>
        /// 具名信号接线簿：本类所有手动 `Connect` 都登记在这里。
        /// 重建页签 / 退出场景树时逐个断开 —— C# 委托比原生节点先死就是 `ManagedCallableMiddleman`。
        /// </summary>
        private readonly StudioWires _wires = new StudioWires();
        /// <summary>工作区切换的重入闸：`ButtonPressed` 赋值也会发 pressed，没有它会递归重建。</summary>
        private bool _switchingWorkspace;
        /// <summary>最近一次 LoadAll 是否成功：失败时必须让"加载失败"页一直可见。</summary>
        private bool _loadOk;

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

        /// <summary>
        /// 退出场景树：把本类接过的信号全部断掉再放手。
        /// 顺序很重要 —— 编辑器关闭主屏时 `_root` 是「原生节点先 free、C# 对象后被 GC」，
        /// 不断线就会在下一次插件重载时点出 `delegate_handle.value is null`。
        /// </summary>
        public override void _ExitTree()
        {
            _wires.UnwireAll();
            base._ExitTree();
        }

        /// <summary>唯一的接线口（禁止用 `+=` 直接绑委托 / 匿名闭包，见 <see cref="StudioWires"/>）。</summary>
        private void Wire(GodotObject owner, StringName signal, Callable call) => _wires.Wire(owner, signal, call);

        /// <summary>参数化接线（原生 Callable 指向 relay 的具名方法，参数在 relay 字段里）。</summary>
        private void Wire(GodotObject owner, StringName signal, StudioRelay relay) => _wires.Wire(owner, signal, relay);

        /// <summary>自检探针：当前还挂着的具名接线数（页面正常运行时应当是确定的非负值）。</summary>
        public int WireCount() => _wires.Count;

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
            // 先置按下态再接线：`ButtonPressed = true` 本身会发 pressed，
            // 先接线后赋值会在 _Ready 里白跑一次 SwitchWorkspace（递归闸能挡住，但没必要）。
            _wsNumeric.ButtonPressed = true;
            Wire(_wsNumeric, BaseButton.SignalName.Pressed, new Callable(this, MethodName.OnWorkspaceNumericPressed));
            Wire(_wsTexts, BaseButton.SignalName.Pressed, new Callable(this, MethodName.OnWorkspaceTextsPressed));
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
            Wire(_search, LineEdit.SignalName.TextChanged, new Callable(this, MethodName.OnSearchChanged));
            searchBox.AddChild(_search);            h.AddChild(searchBox);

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
            Wire(_reloadBtn, BaseButton.SignalName.Pressed, new Callable(this, MethodName.OnReloadPressed));
            actions.AddChild(_reloadBtn);

            _saveBtn = StudioSkin.PrimaryButton("保存全部 Save All", StudioSkin.Gold, 34);
            _saveBtn.Name = "btn_save";
            _saveBtn.TooltipText = "把内存里的改动写回磁盘（2 空格缩进 / UTF-8 / 只重写改过的行）";
            Wire(_saveBtn, BaseButton.SignalName.Pressed, new Callable(this, MethodName.OnSavePressed));
            actions.AddChild(_saveBtn);

            _checkBtn = StudioSkin.PrimaryButton("保存并校验 Save & Check", StudioSkin.Cyan, 34);
            _checkBtn.Name = "btn_save_check";
            _checkBtn.TooltipText = "保存 → 跑 run-game --check → 绿 PASS / 红 FAIL + 可展开日志";
            Wire(_checkBtn, BaseButton.SignalName.Pressed, new Callable(this, MethodName.OnSaveCheckPressed));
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
            if (_subTabs == null || !GodotObject.IsInstanceValid(_subTabs)) return;

            // ① 先把"上一代"按钮从树上摘下来、断掉按下状态，再排队释放。
            //    只调 QueueFree 是不够的：它帧末才删，本帧里旧按钮仍是 _subTabs 的子节点，
            //    旧回调捕获的 index 还能被点中（= 崩溃报告里那条 lines 322 → 427 的路径）。
            for (int i = 0; i < _subButtons.Count; i++)
            {
                Button old = _subButtons[i];
                if (old == null || !GodotObject.IsInstanceValid(old)) continue;
                old.SetPressedNoSignal(false);
                // 先断线再摘节点：具名 Callable 也要走这一步，否则旧按钮的委托会活过它的原生节点。
                _wires.UnwireOwner(old);
            }
            foreach (Node child in _subTabs.GetChildren())
            {
                _subTabs.RemoveChild(child);
                child.QueueFree();
            }
            // ② 三个容器必须**同帧**清空：按钮 / id / 页面映射，任何一个落后都会产生悬挂 index。
            _subButtons.Clear();
            _subKeys.Clear();

            var group = new ButtonGroup { AllowUnpress = false };
            string[][] defs = _workspace == Workspace.Numeric
                ? new[]
                {
                    new[] { "cards", "卡牌 Cards" },
                    new[] { "units", "单位与防御塔 Units & Towers" },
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

            int want = Mathf.Clamp(_subIndex, 0, defs.Length - 1);
            for (int i = 0; i < defs.Length; i++)
            {
                var b = new Button
                {
                    Name = "subtab_" + defs[i][0],
                    Text = defs[i][1],
                    ToggleMode = true,
                    FocusMode = FocusModeEnum.None,
                    ButtonGroup = group,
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
                // **按 tabId 路由，不按数组下标**：页签条重建后下标会全变，
                // 而卡片 id（cards/units/…）才是稳定契约。
                // 参数进 StudioRelay（原生 Callable 指向它的具名 Fire()），不做闭包接线。
                string tabId = defs[i][0];
                Wire(b, BaseButton.SignalName.Pressed,
                    new StudioRelay { Handler = () => OnSubTabPressedById(tabId) });
                b.SetPressedNoSignal(i == want);
                _subTabs.AddChild(b);
                _subButtons.Add(b);
                _subKeys.Add(defs[i][0]);
            }
        }

        /// <summary>
        /// 页签按钮的唯一回调入口：入参是**页签 id**（cards / units / …），不是下标。
        /// 上一代残留按钮的 id 在当前列表里找不到 → 静默丢弃，绝不把死下标传下去。
        /// </summary>
        private void OnSubTabPressedById(string tabId)
        {
            if (_subTabs == null || !GodotObject.IsInstanceValid(_subTabs)) return;
            int index = _subKeys.IndexOf(tabId ?? "");
            if (index < 0)
            {
                GD.PushWarning("[Studio] 过期页签按钮被忽略：" + (tabId ?? "null"));
                return;
            }
            SelectSubTab(index);
        }

        /// <summary>工作区切换按钮（具名方法，见 <see cref="Wire"/>；禁止 lambda 绑定）。</summary>
        private void OnWorkspaceNumericPressed() => SwitchWorkspace(Workspace.Numeric);

        private void OnWorkspaceTextsPressed() => SwitchWorkspace(Workspace.Texts);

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
            Wire(close, BaseButton.SignalName.Pressed, new Callable(this, MethodName.OnLogCollapsePressed));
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
            Wire(_logToggle, BaseButton.SignalName.Pressed, new Callable(this, MethodName.OnLogTogglePressed));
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
            Wire(_confirmReload, ConfirmationDialog.SignalName.Confirmed,
                new Callable(this, MethodName.OnConfirmReloadConfirmed));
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
        // 具名回调（全部经 Wire 接线；这里**只有方法**，没有 lambda）
        // ===================================================================
        private void OnLogCollapsePressed()
        {
            if (_logDrawer != null && GodotObject.IsInstanceValid(_logDrawer)) _logDrawer.Visible = false;
        }

        private void OnLogTogglePressed()
        {
            if (_logDrawer == null || !GodotObject.IsInstanceValid(_logDrawer)) return;
            _logDrawer.Visible = !_logDrawer.Visible;
        }

        private void OnConfirmReloadConfirmed() => LoadAll(true);

        // ===================================================================
        // 工作区 / 子页签
        // ===================================================================
        public void SwitchWorkspace(Workspace ws)
        {
            // `ButtonPressed = true` 会发 pressed（Godot 4 的 BaseButton 语义），
            // 而两个切换按钮的 pressed 又指回本函数 —— 没有这道闸就是无限递归。
            if (_switchingWorkspace) return;
            if (_wsNumeric == null || _wsTexts == null
                || !GodotObject.IsInstanceValid(_wsNumeric) || !GodotObject.IsInstanceValid(_wsTexts))
            {
                GD.PushWarning("[Studio] SwitchWorkspace 早于顶栏构建，已忽略 " + ws);
                return;
            }
            _switchingWorkspace = true;
            try
            {
                _workspace = ws;
                _wsNumeric.SetPressedNoSignal(ws == Workspace.Numeric);
                _wsTexts.SetPressedNoSignal(ws == Workspace.Texts);
                _subIndex = 0;
                RebuildSubTabs();
                SelectSubTab(0);
            }
            finally
            {
                _switchingWorkspace = false;
            }
        }

        /// <summary>
        /// 切换子页签的唯一入口。**任何输入都不许抛异常**：
        ///   · 视图还没建好（早于 _Ready）→ 记告警后安全返回；
        ///   · 列表为空 → 先尝试重建一次；
        ///   · index 越界 → 夹到 [0, count-1] 并告警；
        ///   · 目标按钮实例已释放/已被替换 → 回退到首个有效页签；
        ///   · 目标面板 id 在模型里不存在 → 停在"加载失败/空数据"页，不硬切。
        /// </summary>
        public void SelectSubTab(int index)
        {
            if (_numeric == null || _texts == null || _empty == null
                || !GodotObject.IsInstanceValid(_numeric) || !GodotObject.IsInstanceValid(_texts)
                || !GodotObject.IsInstanceValid(_empty))
            {
                GD.PushWarning("[Studio] SelectSubTab(" + index + ") 早于视图构建，已安全忽略");
                return;
            }

            if (_subButtons.Count == 0) RebuildSubTabs();
            if (_subButtons.Count == 0)
            {
                GD.PushWarning("[Studio] SelectSubTab(" + index + ") 没有可用子页签");
                SetStatus("子页签尚未就绪，已忽略切换请求", StudioSkin.Red);
                return;
            }

            int count = _subButtons.Count;
            int safe = Math.Clamp(index, 0, count - 1);
            if (safe != index)
                GD.PushWarning("[Studio] SelectSubTab(" + index + ") 越界，已回退到 " + safe + "（0.." + (count - 1) + "）");

            Button target = _subButtons[safe];
            if (target == null || !GodotObject.IsInstanceValid(target) || target.GetParent() != _subTabs)
            {
                // 按钮实例失效：重建一次再取；仍失败就回退首个页签。
                GD.PushWarning("[Studio] SelectSubTab(" + safe + ") 的目标按钮已失效，重建页签条");
                RebuildSubTabs();
                safe = Math.Clamp(index, 0, Math.Max(_subButtons.Count - 1, 0));
                target = _subButtons.Count > 0 ? _subButtons[safe] : null;
                if (target == null || !GodotObject.IsInstanceValid(target) || target.GetParent() != _subTabs)
                {
                    GD.PushError("[Studio] 页签条重建后仍无有效按钮，已放弃本次切换");
                    SetStatus("页签重建失败：目标按钮无效", StudioSkin.Red);
                    return;
                }
            }

            _subIndex = safe;
            if (!target.ButtonPressed) target.SetPressedNoSignal(true);

            bool numeric = _workspace == Workspace.Numeric;
            _numeric.Visible = numeric;
            _texts.Visible = !numeric;

            // 加载失败时，"加载失败"页必须一直可见 —— 切页签不许把它藏掉。
            if (!_loadOk)
            {
                _empty.Visible = true;
                UpdateStatus();
                return;
            }
            _empty.Visible = false;

            string[] ids = numeric
                ? new[] { "cards", "units", "buildings", "enemies" }
                : new[] { "card", "building", "unit", "enemy", "general" };
            string want = ids[Math.Clamp(safe, 0, ids.Length - 1)];
            try
            {
                if (numeric)
                {
                    if (!_numeric.HasSheet(want))
                    {
                        // 自愈：页签 id 与模型不同步时（改了数据 schema / 旧 DLL），
                        // 退回模型里真实存在的第一张表，而不是把工作区停成空白。
                        string fallback = FirstAvailableSheet();
                        GD.PushError("[Studio] 数值表不存在：" + want + "（回退到 " + fallback + "）");
                        SetStatus("数值表不存在：" + want + "（已回退到 " + fallback + "）", StudioSkin.Red);
                        if (string.IsNullOrEmpty(fallback)) return;
                        want = fallback;
                    }
                    _numeric.ShowSheet(want);
                }
                else
                {
                    if (!_texts.HasGroup(want))
                    {
                        GD.PushError("[Studio] 文案分组不存在：" + want);
                        SetStatus("文案分组不存在：" + want + "（已停在当前页）", StudioSkin.Red);
                        return;
                    }
                    _texts.ShowGroup(want);
                }
                _numeric.ApplyFilter(_filter);
                _texts.ApplyFilter(_filter);
            }
            catch (Exception ex)
            {
                // 兜底：视图刷新里的任何意外都只降级成状态栏红字，绝不把异常抛回编辑器主循环。
                GD.PushError("[Studio] 切换页签失败 " + want + "：" + ex);
                SetStatus("切换页签失败：" + ex.Message, StudioSkin.Red);
            }
            UpdateStatus();
        }

        /// <summary>模型里真实存在的第一张数值表 id（缺表时的自愈落点）；一张都没有返回空串。</summary>
        private string FirstAvailableSheet()
        {
            if (Doc == null || Doc.Model == null) return "";
            foreach (Sheet s in Doc.Model.Sheets)
            {
                if (s != null && !string.IsNullOrEmpty(s.Id) && _numeric.HasSheet(s.Id)) return s.Id;
            }
            return "";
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
            if (_numeric == null || _texts == null || _empty == null
                || !GodotObject.IsInstanceValid(_numeric) || !GodotObject.IsInstanceValid(_texts))
            {
                GD.PushWarning("[Studio] LoadAll 早于视图构建，已忽略");
                return;
            }
            Godot.Collections.Dictionary result;
            try
            {
                result = Doc.Load();
            }
            catch (Exception ex)
            {
                // 兜底：服务层任何未捕获异常都降级成"加载失败"空态，绝不把编辑器主循环带崩。
                _loadOk = false;
                _empty.Visible = true;
                _numeric.Visible = false;
                _texts.Visible = false;
                GD.PushError("[Studio] 加载抛出异常：" + ex);
                SetStatus("加载抛出异常：" + ex.Message, StudioSkin.Red);
                return;
            }
            bool ok = result["ok"].AsBool();
            _loadOk = ok;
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

        public int SubTabCount() => _subButtons.Count;

        /// <summary>当前工作区的页签 id 串（自检断言用）：`cards,units,buildings,enemies`。</summary>
        public string SubTabKeys() => string.Join(",", _subKeys);

        /// <summary>当前选中的页签 id（越界/空列表返回空串）。</summary>
        public string CurrentSubKey() => _subIndex >= 0 && _subIndex < _subKeys.Count ? _subKeys[_subIndex] : "";

        /// <summary>
        /// 无头全遍历自检：两个工作区 × 全部子页签 × 空筛选/筛选后/重载 三种状态，逐个真切。
        ///
        /// 为什么写在 C# 里：崩溃点就在本类，只有在这里跑才能真正覆盖 `SelectSubTab` 的守卫；
        /// GDScript 侧只负责读这一行报告并以 `PASS` 前缀断言。任何一步抛异常都会被就地捕获、
        /// 记成 FAIL 明细，**不会**把编辑器主循环带崩。
        /// </summary>
        public string RunTabTraversal()
        {
            var fails = new List<string>();
            int steps = 0;
            Action<string, Action> step = (name, act) =>
            {
                steps++;
                try { act(); }
                catch (Exception ex) { fails.Add(name + " → " + ex.GetType().Name + ": " + ex.Message); }
            };

            if (_numeric == null || _texts == null)
                return "FAIL 视图未构建（_numeric/_texts 为 null）";

            foreach (Workspace ws in new[] { Workspace.Numeric, Workspace.Texts })
            {
                // 真发工作区按钮的 pressed（不是直接调 SwitchWorkspace）：
                // 具名 Callable 一旦失效，这一步就切不过去，下面立刻 FAIL。
                step("switch " + ws, () =>
                {
                    Button wsBtn = ws == Workspace.Numeric ? _wsNumeric : _wsTexts;
                    if (wsBtn == null || !GodotObject.IsInstanceValid(wsBtn))
                    {
                        fails.Add(ws + " 工作区按钮不存在");
                        return;
                    }
                    if (wsBtn.GetSignalConnectionList(BaseButton.SignalName.Pressed).Count != 1)
                        fails.Add(ws + " 工作区按钮 pressed 连接数=" +
                                  wsBtn.GetSignalConnectionList(BaseButton.SignalName.Pressed).Count + "（应为 1）");
                    wsBtn.EmitSignal(BaseButton.SignalName.Pressed);
                    if (_workspace != ws) fails.Add(ws + " 工作区按钮没把工作区切过去（" + _workspace + "）");
                });
                int count = _subButtons.Count;
                if (count <= 0)
                {
                    fails.Add(ws + " 页签数为 0");
                    continue;
                }
                string[] expect = ws == Workspace.Numeric
                    ? new[] { "cards", "units", "buildings", "enemies" }
                    : new[] { "card", "building", "unit", "enemy", "general" };
                for (int i = 0; i < count; i++)
                {
                    int index = i;
                    step(ws + " sub " + index, () =>
                    {
                        Button btn = _subButtons[index];
                        // ① 连接表必须恰好 1 条：重复连接 = 上一代 lambda 没断干净；
                        //    0 条 = 委托已经死了（就是 `delegate_handle.value is null` 的前兆）。
                        int links = btn.GetSignalConnectionList(BaseButton.SignalName.Pressed).Count;
                        if (links != 1) fails.Add(ws + " sub " + index + " pressed 连接数=" + links + "（应为 1）");
                        // ② 真点一次：pressed → OnSubTabPressedById(tabId) → SelectSubTab。
                        btn.EmitSignal(BaseButton.SignalName.Pressed);
                        if (_subIndex != index) fails.Add(ws + " sub " + index + " 未生效（_subIndex=" + _subIndex + "）");
                        if (index < expect.Length && CurrentSubKey() != expect[index])
                            fails.Add(ws + " sub " + index + " id=" + CurrentSubKey() + "，期望 " + expect[index]);
                        bool numeric = ws == Workspace.Numeric;
                        if (_numeric.Visible != numeric || _texts.Visible == numeric)
                            fails.Add(ws + " sub " + index + " 可见视图不对（numeric=" + _numeric.Visible + "）");
                        if (_empty.Visible) fails.Add(ws + " sub " + index + " 仍显示空态");
                    });
                }
                // 越界：必须夹紧而不是抛异常
                step(ws + " oob -1", () =>
                {
                    SelectSubTab(-1);
                    if (_subIndex != 0) fails.Add(ws + " 越界 -1 没回到 0（" + _subIndex + "）");
                });
                step(ws + " oob 99", () =>
                {
                    SelectSubTab(99);
                    if (_subIndex != count - 1) fails.Add(ws + " 越界 99 没夹到末页（" + _subIndex + "）");
                });
                // 空筛选：每个页签都必须在"0 行"状态下切一遍
                step(ws + " filter-empty", () => ForceSearch("__no_such_row_zz__"));
                for (int i = 0; i < count; i++)
                {
                    int index = i;
                    step(ws + " empty sub " + index, () =>
                    {
                        _subButtons[index].EmitSignal(BaseButton.SignalName.Pressed);
                        if (_subIndex != index) fails.Add(ws + " empty sub " + index + " 未生效");
                    });
                }
                step(ws + " filter-restore", () =>
                {
                    ForceSearch("");
                    if (ListedRows() <= 0) fails.Add(ws + " 清空筛选后仍 0 行");
                });
                // 非空筛选（tower）：模拟"筛完只剩少量行"时逐页签切换
                step(ws + " filter-tower", () => ForceSearch("tower"));
                for (int i = 0; i < count; i++)
                {
                    int index = i;
                    step(ws + " filtered sub " + index, () =>
                    {
                        _subButtons[index].EmitSignal(BaseButton.SignalName.Pressed);
                        if (_subIndex != index) fails.Add(ws + " filtered sub " + index + " 未生效");
                    });
                }
                step(ws + " filter-restore2", () => ForceSearch(""));
                // 重载数据后再切一遍（这次只切首/末页，覆盖"模型重建 + 页签条重建"）
                step(ws + " reload", () => LoadAll(true));
                step(ws + " after-reload first", () => SelectSubTab(0));
                step(ws + " after-reload last", () => SelectSubTab(_subButtons.Count - 1));
            }

            step("final numeric", () => SwitchWorkspace(Workspace.Numeric));
            string head = fails.Count == 0 ? "PASS" : "FAIL";
            string detail = fails.Count == 0 ? "" : " " + string.Join(" | ", fails);
            return head + " steps=" + steps + " tabs=" + _subButtons.Count + " wires=" + _wires.Count + detail;
        }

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

        /// <summary>
        /// 宿主（plugin.gd / studio_host.gd）挂载前先比对这串版本号：
        /// DLL 过期时宿主会直接显示"请先 dotnet build"，而不是把旧 UI 挂上来再刷
        /// `Invalid call. Nonexistent 'String' constructor.` / 四张表全空的假象。
        /// **只要改了 host 依赖的公开方法（名字/签名），必须同时改这里和两个 .gd 宿主。**
        /// </summary>
        public string StudioApiVersion() => "baton5-2026-12-05";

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
