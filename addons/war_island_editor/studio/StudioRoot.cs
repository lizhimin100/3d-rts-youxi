#if TOOLS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using Godot;

namespace WarIsland.EditorStudio
{
    /// <summary>页签的三种内容形态：数据表 / 敌人主从 / 通用文案列表。</summary>
    public enum PageKind
    {
        Table = 0,
        Enemy = 1,
        Texts = 2,
        Lab = 3,
    }

    /// <summary>一个页签：id（稳定契约）/ 中文标签 / 内容形态。</summary>
    public sealed class PageDef
    {
        public string Id = "";
        public string Label = "";
        public PageKind Kind;

        public PageDef(string id, string label, PageKind kind)
        {
            Id = id;
            Label = label;
            Kind = kind;
        }
    }

    /// <summary>
    /// 战争原岛数据工作台 · 编辑器主屏外壳（2026-12-05 BATON_6 全面翻新）。
    ///
    /// 结构（从上到下）：
    ///   ① 顶栏：品牌 · 居中搜索 · 未保存提示 · 重新加载 / 保存全部 / 保存并运行校验 · 结果徽章
    ///   ② 页签条：六个数据/文案页 + 一个「界面文案」兜底页（**全部中文**）
    ///   ③ 内容区：数据表（卡牌/单位与塔/建筑/策略/状态与词条）· 敌人主从页 · 通用文案列表
    ///   ④ 状态栏 + 可展开的校验日志抽屉
    ///
    /// 纪律：本类只管"长得像什么 + 什么时候保存"；数据一律进 <see cref="StudioModel"/>。
    /// 信号接线一律走 <see cref="StudioWires"/> 的具名 Callable / StudioRelay —— 不许 lambda 绑信号。
    /// </summary>
    [Tool]
    public partial class StudioRoot : Control
    {
        /// <summary>七个页签（顺序 = 页签条顺序；六个数据页在前，"界面文案"兜底页在最后）。</summary>
        public static readonly PageDef[] PageDefs =
        {
            new PageDef("cards", "卡牌", PageKind.Table),
            new PageDef("units", "单位与防御塔", PageKind.Table),
            new PageDef("buildings", "建筑", PageKind.Table),
            new PageDef("strategies", "策略", PageKind.Table),
            new PageDef("enemies", "敌人与意图", PageKind.Enemy),
            new PageDef("auras", "状态与词条", PageKind.Table),
            new PageDef("general", "界面文案", PageKind.Texts),
            new PageDef("battle_lab", "对战实验室", PageKind.Lab),
        };

        public StudioDocument Doc { get; private set; } = new StudioDocument();

        private VBoxContainer _shell;
        private PanelContainer _topBar;
        private LineEdit _search;
        private Button _reloadBtn;
        private Button _saveBtn;
        private Button _checkBtn;
        private Label _dirtyDot;
        private Label _checkBadge;
        private Button _logToggle;

        private HBoxContainer _subTabs;
        private readonly List<Button> _subButtons = new List<Button>();
        /// <summary>与 _subButtons 一一对应的页签 id（cards/units/…）。</summary>
        private readonly List<string> _subKeys = new List<string>();
        /// <summary>
        /// 具名信号接线簿：本类所有手动 Connect 都登记在这里。
        /// 重建页签 / 退出场景树时逐个断开 —— C# 委托比原生节点先死就是 ManagedCallableMiddleman。
        /// </summary>
        private readonly StudioWires _wires = new StudioWires();
        /// <summary>最近一次 LoadAll 是否成功：失败时必须让"加载失败"页一直可见。</summary>
        private bool _loadOk;

        private Control _body;
        private StudioNumericView _numeric;
        private StudioEnemyView _enemy;
        private StudioTextView _texts;
        private StudioBattleLabView _lab;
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

        private int _tabIndex;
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
            SelectTab(0);
            SetProcessUnhandledInput(true);
        }

        /// <summary>
        /// 退出场景树：把本类接过的信号全部断掉再放手。
        /// 顺序很重要 —— 编辑器关闭主屏时「原生节点先 free、C# 对象后被 GC」，
        /// 不断线就会在下一次插件重载时点出 delegate_handle.value is null。
        /// </summary>
        public override void _ExitTree()
        {
            _wires.UnwireAll();
            base._ExitTree();
        }

        /// <summary>唯一的接线口（禁止用 += 直接绑委托 / 匿名闭包，见 StudioWires）。</summary>
        private void Wire(GodotObject owner, StringName signal, Callable call) => _wires.Wire(owner, signal, call);

        /// <summary>参数化接线（原生 Callable 指向 relay 的具名方法，参数在 relay 字段里）。</summary>
        private void Wire(GodotObject owner, StringName signal, StudioRelay relay) => _wires.Wire(owner, signal, relay);

        /// <summary>自检探针：当前还挂着的具名接线数。</summary>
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

            _enemy = new StudioEnemyView();
            _enemy.Setup(this);
            _enemy.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            _body.AddChild(_enemy);

            _texts = new StudioTextView();
            _texts.Setup(this);
            _texts.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            _body.AddChild(_texts);

            _lab = new StudioBattleLabView();
            _lab.Setup(this);
            _lab.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            _body.AddChild(_lab);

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

            var brand = StudioSkin.VBox(2);
            brand.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            brand.AddChild(StudioSkin.Label("战争原岛 · 数据工作台", StudioSkin.FontTitle, StudioSkin.Text));
            brand.AddChild(StudioSkin.Caption("七大数据页 · 改动只进内存，点保存才落盘", StudioSkin.Dim));
            h.AddChild(brand);

            h.AddChild(StudioSkin.Separator(true));

            var searchBox = StudioSkin.VBox(1);
            searchBox.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            searchBox.CustomMinimumSize = new Vector2(240, 0);
            searchBox.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            _search = new LineEdit
            {
                Name = "search",
                PlaceholderText = "搜索：标识 / 中文名 / 文案内容…",
                ClearButtonEnabled = true,
                CustomMinimumSize = new Vector2(220, 32),
            };
            Wire(_search, LineEdit.SignalName.TextChanged, new Callable(this, MethodName.OnSearchChanged));
            searchBox.AddChild(_search);
            h.AddChild(searchBox);

            var actions = StudioSkin.HBox(8);
            actions.SizeFlagsVertical = SizeFlags.ShrinkCenter;

            _dirtyDot = StudioSkin.Label("● 有未保存改动", StudioSkin.FontSmall, StudioSkin.Gold);
            _dirtyDot.Name = "dirty_dot";
            _dirtyDot.Visible = false;
            actions.AddChild(_dirtyDot);

            _reloadBtn = StudioSkin.Button("重新加载", StudioSkin.Sub, 34);
            _reloadBtn.Name = "btn_reload";
            _reloadBtn.TooltipText = "重新读取磁盘上的数据与文案（有未保存改动会先问）";
            Wire(_reloadBtn, BaseButton.SignalName.Pressed, new Callable(this, MethodName.OnReloadPressed));
            actions.AddChild(_reloadBtn);

            _saveBtn = StudioSkin.PrimaryButton("保存全部", StudioSkin.Gold, 34);
            _saveBtn.Name = "btn_save";
            _saveBtn.TooltipText = "把内存里的改动写回 JSON 与文案表（只重写改过的行，换行保持 LF）";
            Wire(_saveBtn, BaseButton.SignalName.Pressed, new Callable(this, MethodName.OnSavePressed));
            actions.AddChild(_saveBtn);

            _checkBtn = StudioSkin.PrimaryButton("保存并运行校验", StudioSkin.Cyan, 34);
            _checkBtn.Name = "btn_save_check";
            _checkBtn.TooltipText = "保存 → 跑一遍全项目体检 → 绿「通过」/ 红「未通过」+ 可展开日志";
            Wire(_checkBtn, BaseButton.SignalName.Pressed, new Callable(this, MethodName.OnSaveCheckPressed));
            actions.AddChild(_checkBtn);

            _checkBadge = StudioSkin.Label("", StudioSkin.FontSmall, StudioSkin.Dim);
            _checkBadge.Name = "check_badge";
            _checkBadge.Visible = false;
            actions.AddChild(_checkBadge);

            h.AddChild(actions);
            return _topBar;
        }

        // ===================================================================
        // ② 页签条
        // ===================================================================
        private Control BuildSubTabs()
        {
            var holder = StudioSkin.PanelBox(StudioSkin.Bg, StudioSkin.StrokeSoft, 0, 20f, 6f);
            holder.CustomMinimumSize = new Vector2(0, 46);
            _subTabs = StudioSkin.HBox(6);
            _subTabs.Name = "tab_strip";
            holder.AddChild(_subTabs);
            return holder;
        }

        private void RebuildSubTabs()
        {
            if (_subTabs == null || !GodotObject.IsInstanceValid(_subTabs)) return;

            // ① 先把"上一代"按钮从树上摘下来、断掉按下状态，再排队释放。
            for (int i = 0; i < _subButtons.Count; i++)
            {
                Button old = _subButtons[i];
                if (old == null || !GodotObject.IsInstanceValid(old)) continue;
                old.SetPressedNoSignal(false);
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
            for (int i = 0; i < PageDefs.Length; i++)
            {
                PageDef def = PageDefs[i];
                var b = new Button
                {
                    Name = "subtab_" + def.Id,
                    Text = def.Label,
                    ToggleMode = true,
                    FocusMode = FocusModeEnum.None,
                    ButtonGroup = group,
                    CustomMinimumSize = new Vector2(0, 32),
                };
                b.AddThemeFontSizeOverride("font_size", StudioSkin.FontBody);
                b.AddThemeColorOverride("font_color", StudioSkin.Sub);
                b.AddThemeColorOverride("font_pressed_color", StudioSkin.Gold);
                b.AddThemeStyleboxOverride("normal", StudioSkin.Box(new Color(0, 0, 0, 0), new Color(0, 0, 0, 0), 7, 0, 12f, 4f));
                b.AddThemeStyleboxOverride("hover", StudioSkin.Box(StudioSkin.Card, StudioSkin.Stroke, 7, 1, 12f, 4f));
                var sel = StudioSkin.Box(StudioSkin.Card, StudioSkin.Gold, 7, 1, 12f, 4f);
                b.AddThemeStyleboxOverride("pressed", sel);
                b.AddThemeStyleboxOverride("hover_pressed", sel);
                b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
                // **按 tabId 路由，不按数组下标**：页签条重建后下标会全变，id 才是稳定契约。
                string tabId = def.Id;
                Wire(b, BaseButton.SignalName.Pressed,
                    new StudioRelay { Handler = () => OnTabPressedById(tabId) });
                b.SetPressedNoSignal(i == 0);
                _subTabs.AddChild(b);
                _subButtons.Add(b);
                _subKeys.Add(def.Id);
            }
        }

        /// <summary>页签按钮的唯一回调入口：入参是页签 id，不是下标。</summary>
        private void OnTabPressedById(string tabId)
        {
            if (_subTabs == null || !GodotObject.IsInstanceValid(_subTabs)) return;
            int index = _subKeys.IndexOf(tabId ?? "");
            if (index < 0)
            {
                GD.PushWarning("[Studio] 过期页签按钮被忽略：" + (tabId ?? "null"));
                return;
            }
            SelectTab(index);
        }

        // ===================================================================
        // ③ 日志抽屉 + 状态栏 + 弹窗
        // ===================================================================
        private Control BuildLogDrawer()
        {
            _logDrawer = StudioSkin.PanelBox(StudioSkin.CardDeep, StudioSkin.StrokeSoft, 0, 18f, 6f);
            _logDrawer.Visible = false;
            var v = StudioSkin.VBox(4);
            _logDrawer.AddChild(v);
            var head = StudioSkin.HBox(8);
            head.AddChild(StudioSkin.Caption("一键校验输出（末尾 8000 字）", StudioSkin.Dim));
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
            _statusRight.Name = "prog_path";
            h.AddChild(_statusRight);
            return bar;
        }

        private void BuildDialogs()
        {
            _confirmReload = new ConfirmationDialog
            {
                Name = "confirm_reload",
                Title = "有未保存的改动",
                DialogText = "当前有未保存的修改，重新加载会丢弃它们。确定要从磁盘重新读取吗？",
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
        // 具名回调（全部经 Wire 接线；这里只有方法，没有 lambda 绑定信号）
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
        // 页签切换
        // ===================================================================
        /// <summary>
        /// 切换页签的唯一入口。**任何输入都不许抛异常**：
        ///   · 视图还没建好 → 记告警后安全返回；
        ///   · 列表为空 → 先尝试重建一次；
        ///   · index 越界 → 夹到 [0, count-1] 并告警；
        ///   · 目标按钮实例已释放 → 回退到首个有效页签；
        ///   · 页签对应的数据表不存在 → 停在"加载失败/空数据"页，不硬切。
        /// </summary>
        public void SelectTab(int index)
        {
            if (_numeric == null || _enemy == null || _texts == null || _empty == null
                || !GodotObject.IsInstanceValid(_numeric) || !GodotObject.IsInstanceValid(_enemy)
                || !GodotObject.IsInstanceValid(_texts) || !GodotObject.IsInstanceValid(_empty))
            {
                GD.PushWarning("[Studio] SelectTab(" + index + ") 早于视图构建，已安全忽略");
                return;
            }

            if (_subButtons.Count == 0) RebuildSubTabs();
            if (_subButtons.Count == 0)
            {
                GD.PushWarning("[Studio] SelectTab(" + index + ") 没有可用页签");
                SetStatus("页签尚未就绪，已忽略切换请求", StudioSkin.Red);
                return;
            }

            int count = _subButtons.Count;
            int safe = Math.Clamp(index, 0, count - 1);
            if (safe != index)
                GD.PushWarning("[Studio] SelectTab(" + index + ") 越界，已回退到 " + safe + "（0.." + (count - 1) + "）");

            Button target = _subButtons[safe];
            if (target == null || !GodotObject.IsInstanceValid(target) || target.GetParent() != _subTabs)
            {
                GD.PushWarning("[Studio] SelectTab(" + safe + ") 的目标按钮已失效，重建页签条");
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

            _tabIndex = safe;
            if (!target.ButtonPressed) target.SetPressedNoSignal(true);

            PageDef def = safe < PageDefs.Length ? PageDefs[safe] : PageDefs[0];
            _numeric.Visible = def.Kind == PageKind.Table;
            _enemy.Visible = def.Kind == PageKind.Enemy;
            _texts.Visible = def.Kind == PageKind.Texts;
            if (_lab != null) _lab.Visible = def.Kind == PageKind.Lab;

            // 加载失败时，"加载失败"页必须一直可见 —— 切页签不许把它藏掉。
            if (!_loadOk)
            {
                _empty.Visible = true;
                UpdateStatus();
                return;
            }
            _empty.Visible = false;

            try
            {
                switch (def.Kind)
                {
                    case PageKind.Table:
                        if (!_numeric.HasSheet(def.Id))
                        {
                            string fallback = FirstAvailableSheet();
                            GD.PushError("[Studio] 数据表不存在：" + def.Id + "（回退到 " + fallback + "）");
                            SetStatus("数据表不存在：" + def.Id + "（已回退到 " + fallback + "）", StudioSkin.Red);
                            if (string.IsNullOrEmpty(fallback)) return;
                            def = PageDefs[0];
                        }
                        _numeric.ShowSheet(def.Id);
                        _numeric.ApplyFilter(_filter);
                        break;
                    case PageKind.Enemy:
                        _enemy.ApplyFilter(_filter);
                        _enemy.Rebuild();
                        break;
                    case PageKind.Lab:
                        break;
                    default:
                        _texts.ShowGroup("general");
                        _texts.ApplyFilter(_filter);
                        break;
                }
            }
            catch (Exception ex)
            {
                // 兜底：视图刷新里的任何意外都只降级成状态栏红字，绝不把异常抛回编辑器主循环。
                GD.PushError("[Studio] 切换页签失败 " + def.Id + "：" + ex);
                SetStatus("切换页签失败：" + ex.Message, StudioSkin.Red);
            }
            UpdateStatus();
        }

        /// <summary>兼容旧入口：numeric → 第一页，texts → 界面文案页。</summary>
        public bool ForceSwitch(string name)
        {
            if (name == "numeric") { SelectTab(0); return true; }
            if (name == "texts")
            {
                for (int i = 0; i < PageDefs.Length; i++)
                    if (PageDefs[i].Id == "general") { SelectTab(i); return true; }
                return false;
            }
            if (name == "battle_lab" || name == "lab")
            {
                for (int i = 0; i < PageDefs.Length; i++)
                    if (PageDefs[i].Id == "battle_lab") { SelectTab(i); return true; }
                return false;
            }
            return false;
        }

        /// <summary>模型里真实存在的第一张数据表 id（缺表时的自愈落点）；一张都没有返回空串。</summary>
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
            _enemy.ApplyFilter(_filter);
            _texts.ApplyFilter(_filter);
            UpdateStatus();
        }

        // ===================================================================
        // 加载 / 保存 / 校验
        // ===================================================================
        private void LoadAll(bool first)
        {
            if (_numeric == null || _enemy == null || _texts == null || _empty == null || _lab == null
                || !GodotObject.IsInstanceValid(_numeric) || !GodotObject.IsInstanceValid(_enemy)
                || !GodotObject.IsInstanceValid(_texts) || !GodotObject.IsInstanceValid(_lab))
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
                _loadOk = false;
                _empty.Visible = true;
                _numeric.Visible = false;
                _enemy.Visible = false;
                _texts.Visible = false;
                if (_lab != null) _lab.Visible = false;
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
                _enemy.Visible = false;
                _texts.Visible = false;
                if (_lab != null) _lab.Visible = false;
                SetStatus("加载失败：" + result["error"].AsString(), StudioSkin.Red);
                return;
            }
            _empty.Visible = false;
            _numeric.Rebuild();
            _enemy.Rebuild();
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
            sb.Append(" · 敌人 ").Append(Doc.Model.EnemyEntries.Count);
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
            _checkBadge.Text = pass ? "  ✔ 通过  " : "  ✘ 未通过  ";
            _checkBadge.AddThemeColorOverride("font_color", pass ? StudioSkin.Green : StudioSkin.Red);
            _checkBadge.AddThemeStyleboxOverride("normal", StudioSkin.Box(
                new Color((pass ? StudioSkin.Green : StudioSkin.Red).R, (pass ? StudioSkin.Green : StudioSkin.Red).G,
                    (pass ? StudioSkin.Green : StudioSkin.Red).B, 0.16f),
                pass ? StudioSkin.Green : StudioSkin.Red, 7, 1, 8f, 3f));
            _checkBadge.CustomMinimumSize = new Vector2(0, 26);
            _checkBadge.HorizontalAlignment = HorizontalAlignment.Center;
            _log.Text = Tail(LastCheckLog, 8000);
            _logToggle.Visible = true;
            _logDrawer.Visible = !pass;
            SetStatus(pass ? "校验通过（退出码 0）" : "校验失败（退出码 " + exitCode + "），展开日志看第一条失败项",
                pass ? StudioSkin.Green : StudioSkin.Red);
        }

        public void BeginCheck()
        {
            _checkRunning = true;
            _checkBtn.Disabled = true;
            _checkBadge.Visible = true;
            _checkBadge.Text = "  … 校验中  ";
            _checkBadge.AddThemeColorOverride("font_color", StudioSkin.Cyan);
            SetStatus("正在后台跑全项目校验（编辑器不卡）…", StudioSkin.Cyan);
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

        /// <summary>数值改完 → 让文案页 / 敌人页的对应预览立刻重算。</summary>
        public void RefreshPreviewsForEntity(string sheetId, SheetRow row)
        {
            if (row == null) return;
            if (_texts != null)
            {
                _texts.RefreshEntity("card", row.Id);
                _texts.RefreshEntity("unit", row.Id);
                _texts.RefreshEntity("building", row.Id);
            }
            if (_enemy != null && (sheetId == "units" || sheetId == "auras")) _enemy.Rebuild();
        }

        public void UpdateDirtyUi()
        {
            bool dirty = Doc.Dirty();
            _dirtyDot.Visible = dirty;
            _saveBtn.Text = dirty ? "保存全部 ●" : "保存全部";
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
            string saved = _lastSavedUnix > 0 ? "上次保存 " + Time.GetTimeStringFromSystem() : "尚未保存";
            _statusRight.Text = saved + "　·　" + Doc.Model.RootDir;
        }

        public string Filter => _filter;

        public override void _UnhandledInput(InputEvent @event)
        {
            // 只有"焦点在工作台里面"时才接管 Ctrl+S / Ctrl+R / Ctrl+F。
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
        // 供外部（插件入口 / 截图探针 / 自检）调用
        // ===================================================================
        public void ForceSave()
        {
            OnSavePressed();
        }

        public void ForceSubTab(int index) => SelectTab(index);

        public int SubTabCount() => _subButtons.Count;

        /// <summary>页签 id 串（自检断言用）：cards,units,buildings,strategies,enemies,auras,general。</summary>
        public string SubTabKeys() => string.Join(",", _subKeys);

        /// <summary>当前选中的页签 id（越界/空列表返回空串）。</summary>
        public string CurrentSubKey() => _tabIndex >= 0 && _tabIndex < _subKeys.Count ? _subKeys[_tabIndex] : "";

        public string ForceSelectRow(int row)
        {
            _numeric.SelectRow(row);
            return _numeric.EditorProbe();
        }

        public void ForceScroll(int pixels) => _texts.ForceScroll(pixels);

        public void ForceSearch(string text)
        {
            _search.Text = text;
            OnSearchChanged(text);
        }

        /// <summary>当前页过滤后的行数（自检：搜索必须真的减少行数）。</summary>
        public int ListedRows()
        {
            PageDef def = PageDefs[Math.Clamp(_tabIndex, 0, PageDefs.Length - 1)];
            if (def.Kind == PageKind.Table) return _numeric.ListedRows();
            if (def.Kind == PageKind.Enemy) return _enemy.EnemyCount();
            return _texts.ListedRows();
        }

        /// <summary>敌人主从页探针（截图 expect_state / 自检读它）。</summary>
        public string EnemyProbe() => _enemy.ProbeText();

        /// <summary>对战实验室探针（截图/自检读它）。</summary>
        public string LabProbe() => _lab != null ? _lab.ProbeText() : "FAIL no_lab";

        /// <summary>对战实验室无头冒烟：按工作台视图形状建 W01 会话并执行一条正式命令。</summary>
        public string RunLabSmoke() => _lab != null ? _lab.RunSelfCheck() : "FAIL no_lab";

        /// <summary>布局探针（截图排查用）：敌人页各控件的真实像素尺寸。</summary>
        public string LayoutProbe() => _enemy.LayoutProbe();

        public void ForceSelectEnemy(int index)
        {
            if (index >= 0) _enemy.SelectEnemy(index);
        }

        public void ForceSelectEnemyById(string id) => _enemy.SelectEnemyById(id ?? "");

        public void ForceSelectIntent(int index) => _enemy.SelectIntent(index);

        public int EnemyButtonCount() => _enemy.EnemyCount();

        public int IntentButtonCount() => _enemy.IntentCount();

        public string CurrentEnemyId() => _enemy.CurrentEnemyId();

        public string CurrentIntentId() => _enemy.CurrentIntentId();

        public string RunEnemyTraversal() => _enemy.RunEnemyTraversal();

        /// <summary>截图 / 自检：从两个血量输入框改区间（走真实 UI 路径）。</summary>
        public string ForceEnemyHpRange(int min, int max) => _enemy.ForceHpRange(min, max);

        /// <summary>截图 / 自检：像真人一样改气泡文本框（走 TextChanged 写回链）。</summary>
        public string ForceEnemyBubble(string text) => _enemy.ForceBubbleText(text);

        /// <summary>BATON_14：像真人一样改失败气泡文本（头像裂开遗言）。</summary>
        public string ForceEnemyDefeat(string text) => _enemy.ForceDefeatText(text);

        /// <summary>截图 / 自检：把意图表单滚到指定比例（0 顶部 / 1 底部）。</summary>
        public string ForceEnemyFormScroll(double ratio) => _enemy.ForceFormScroll(ratio);

        /// <summary>气泡编辑写回无损探针。</summary>
        public string RunBubbleRoundTrip() => Doc.Model.RunBubbleRoundTripProbe();

        /// <summary>敌人数值 / 新状态 / 词条骨架探针。</summary>
        public string RunEnemyDataProbe() => Doc.Model.RunEnemyDataProbe();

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
        /// Invalid call. Nonexistent String constructor. / 全空的假象。
        /// **只要改了 host 依赖的公开方法（名字/签名），必须同时改这里和两个 .gd 宿主。**
        /// </summary>
        public string StudioApiVersion() => "baton14-2026-12-06";

        /// <summary>自检探针：返回一行可打印的状态摘要。</summary>
        public string ProbeText()
        {
            return string.Format(
                "tab={0} filter='{1}' dirty={2} sheets={3} texts={4} enemies={5} numeric_visible={6} enemy_visible={7} text_visible={8}",
                CurrentSubKey(), _filter, Doc.Dirty(), Doc.Model.Sheets.Count, Doc.Model.TextRows.Count,
                Doc.Model.EnemyEntries.Count, _numeric.Visible, _enemy.Visible, _texts.Visible);
        }

        // ===================================================================
        // 自检：页签全遍历 + 可见英文残留扫描
        // ===================================================================
        /// <summary>
        /// 无头全遍历自检：七个页签 × 空筛选/有筛选/重载 全切一遍，敌人主从页再做一遍
        /// 「切敌人 → 切意图 → 增删排序复原」，每一步都**真发 pressed 信号**。
        ///
        /// 为什么写在 C# 里：崩溃点就在本类与三个 View，只有在这里跑才能真正覆盖生命周期守卫；
        /// GDScript 侧只负责读这一行报告并以 PASS 前缀断言。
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

            if (_numeric == null || _enemy == null || _texts == null || _lab == null)
                return "FAIL 视图未构建（_numeric/_enemy/_texts/_lab 为 null）";

            int count = _subButtons.Count;
            if (count != PageDefs.Length) fails.Add("页签数 " + count + " != " + PageDefs.Length);
            string[] wantKeys = new string[PageDefs.Length];
            for (int i = 0; i < PageDefs.Length; i++) wantKeys[i] = PageDefs[i].Id;
            if (SubTabKeys() != string.Join(",", wantKeys)) fails.Add("页签 id 串不符：" + SubTabKeys());

            var auditBad = new List<string>();
            for (int i = 0; i < count; i++)
            {
                int index = i;
                step("tab " + index, () =>
                {
                    Button btn = _subButtons[index];
                    int links = btn.GetSignalConnectionList(BaseButton.SignalName.Pressed).Count;
                    if (links != 1) fails.Add("页签 " + index + " pressed 连接数=" + links + "（应为 1）");
                    // 真点：pressed → OnTabPressedById → SelectTab
                    btn.EmitSignal(BaseButton.SignalName.Pressed);
                    if (_tabIndex != index) fails.Add("页签 " + index + " 未生效（_tabIndex=" + _tabIndex + "）");
                    string want = PageDefs[index].Id;
                    if (CurrentSubKey() != want) fails.Add("页签 id=" + CurrentSubKey() + "，期望 " + want);
                    PageKind kind = PageDefs[index].Kind;
                    bool numeric = kind == PageKind.Table;
                    bool enemy = kind == PageKind.Enemy;
                    bool texts = kind == PageKind.Texts;
                    bool lab = kind == PageKind.Lab;
                    if (_numeric.Visible != numeric || _enemy.Visible != enemy || _texts.Visible != texts || _lab.Visible != lab)
                        fails.Add("页签 " + want + " 可见视图不对（numeric=" + _numeric.Visible
                            + " enemy=" + _enemy.Visible + " texts=" + _texts.Visible
                            + " lab=" + _lab.Visible + "）");
                    if (_empty.Visible) fails.Add("页签 " + want + " 仍显示空态");
                    // 每一页都必须在"真的显示出来"之后做一次可见文案扫描
                    string audit = VisibleTextAudit();
                    if (!audit.StartsWith("PASS", StringComparison.Ordinal)) auditBad.Add(want + "：" + audit);
                });
            }

            // 越界必须夹紧而不是抛异常
            step("oob -1", () =>
            {
                SelectTab(-1);
                if (_tabIndex != 0) fails.Add("越界 -1 没回到 0（" + _tabIndex + "）");
            });
            step("oob 99", () =>
            {
                SelectTab(99);
                if (_tabIndex != count - 1) fails.Add("越界 99 没夹到末页（" + _tabIndex + "）");
            });

            // 空筛选：每个页签都必须在"0 行"状态下切一遍
            step("filter-empty", () => ForceSearch("__no_such_row_zz__"));
            for (int i = 0; i < count; i++)
            {
                int index = i;
                step("empty tab " + index, () =>
                {
                    _subButtons[index].EmitSignal(BaseButton.SignalName.Pressed);
                    if (_tabIndex != index) fails.Add("空筛选下页签 " + index + " 未生效");
                });
            }
            step("filter-restore", () =>
            {
                ForceSearch("");
                SelectTab(0);
                if (ListedRows() <= 0) fails.Add("清空筛选后卡牌页仍 0 行");
            });

            // 非空筛选：筛完只剩少量行时逐页签切换
            step("filter-tower", () => ForceSearch("塔"));
            for (int i = 0; i < count; i++)
            {
                int index = i;
                step("filtered tab " + index, () =>
                {
                    _subButtons[index].EmitSignal(BaseButton.SignalName.Pressed);
                    if (_tabIndex != index) fails.Add("筛选后页签 " + index + " 未生效");
                });
            }
            step("filter-restore2", () => ForceSearch(""));

            // 敌人主从页：切敌人 / 切意图 / 增删排序复原（全内存，不保存）
            step("enemy traversal", () =>
            {
                SelectTab(4);
                string report = _enemy.RunEnemyTraversal();
                if (!report.StartsWith("PASS", StringComparison.Ordinal)) fails.Add("敌人主从遍历：" + report);
                _enemy.Rebuild();
            });
            // BATON_10：气泡编辑写回无损 + 敌人数值/新状态/词条骨架完整
            string bubbleProbe = "";
            string enemyDataProbe = "";
            step("bubble roundtrip", () =>
            {
                bubbleProbe = Doc.Model.RunBubbleRoundTripProbe();
                if (!bubbleProbe.StartsWith("PASS", StringComparison.Ordinal)) fails.Add("气泡写回：" + bubbleProbe);
            });
            step("enemy data probe", () =>
            {
                enemyDataProbe = Doc.Model.RunEnemyDataProbe();
                if (!enemyDataProbe.StartsWith("PASS", StringComparison.Ordinal)) fails.Add("敌人数据：" + enemyDataProbe);
            });

            // 重载数据后再切一遍（这次覆盖"模型重建 + 页签条重建"）
            step("reload", () => LoadAll(true));
            step("after-reload first", () => SelectTab(0));
            step("after-reload last", () => SelectTab(count - 1));
            step("back to cards", () => SelectTab(0));

            if (auditBad.Count > 0) fails.Add("可见英文残留：" + string.Join(" | ", auditBad));
            string head = fails.Count == 0 ? "PASS" : "FAIL";
            string detail = fails.Count == 0 ? "" : " " + string.Join(" | ", fails);
            return head + " steps=" + steps + " tabs=" + count + " enemies=" + _enemy.EnemyCount()
                + " bubble=" + (bubbleProbe.StartsWith("PASS", StringComparison.Ordinal) ? "PASS" : "FAIL")
                + " enemy_data=" + (enemyDataProbe.StartsWith("PASS", StringComparison.Ordinal) ? "PASS" : "FAIL")
                + " wires=" + _wires.Count + detail;
        }

        /// <summary>
        /// 可见 UI 文案的英文残留扫描（2026-12-05 BATON_6）。
        ///
        /// 规则：只扫**当前可见**的 Label / 按钮 / 勾选框 / 下拉项 / 输入框提示 / 表头；
        /// 节点名以 prog_ 开头的子树（只读灰字的"程序排查"栏）整棵跳过；
        /// tooltip 不计入（悬停才出现，属于辅助栏）。
        /// 任何 2 个以上连续英文字母都算残留，白名单只有 CP / R1 两个既是术语、又无处可翻的词。
        /// </summary>
        public string VisibleTextAudit()
        {
            var bad = new List<string>();
            int scanned = 0;
            ScanVisible(this, bad, ref scanned);
            if (bad.Count == 0) return "PASS scanned=" + scanned;
            return "FAIL scanned=" + scanned + " " + string.Join(" | ", bad.GetRange(0, Math.Min(bad.Count, 10)).ToArray());
        }

        private static readonly HashSet<string> AllowedAscii = new HashSet<string>(StringComparer.Ordinal)
        {
            "CP", "R1",
        };

        private static void ScanVisible(Node node, List<string> bad, ref int scanned)
        {
            if (node == null) return;
            string name = node.Name.ToString();
            if (name.StartsWith("prog_", StringComparison.Ordinal)) return;   // 程序排查灰条：整棵跳过
            var control = node as Control;
            if (control != null && !control.IsVisibleInTree()) return;

            if (node is Label label) CheckText(label.Text, "标签 " + name, bad, ref scanned);
            else if (node is CheckBox check) CheckText(check.Text, "勾选框 " + name, bad, ref scanned);
            else if (node is OptionButton opt)
            {
                for (int i = 0; i < opt.ItemCount; i++) CheckText(opt.GetItemText(i), "下拉 " + name, bad, ref scanned);
            }
            else if (node is Button btn) CheckText(btn.Text, "按钮 " + name, bad, ref scanned);
            else if (node is LineEdit line) CheckText(line.PlaceholderText, "输入提示 " + name, bad, ref scanned);
            else if (node is TextEdit edit) CheckText(edit.PlaceholderText, "多行提示 " + name, bad, ref scanned);
            else if (node is Tree tree)
            {
                for (int c = 0; c < tree.Columns; c++) CheckText(tree.GetColumnTitle(c), "表头 " + name, bad, ref scanned);
            }

            foreach (Node child in node.GetChildren()) ScanVisible(child, bad, ref scanned);
        }

        private static void CheckText(string text, string where, List<string> bad, ref int scanned)
        {
            if (string.IsNullOrEmpty(text)) return;
            scanned++;
            string word = ForeignWord(text);
            if (word != null) bad.Add(where + "「" + text + "」含英文 " + word);
        }

        /// <summary>找第一个"不是白名单术语"的连续英文词（≥2 个字母）；没有返回 null。</summary>
        private static string ForeignWord(string text)
        {
            int i = 0;
            int n = text.Length;
            while (i < n)
            {
                char c = text[i];
                bool asciiLetter = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
                if (!asciiLetter) { i++; continue; }
                int start = i;
                while (i < n)
                {
                    char d = text[i];
                    bool letter = (d >= 'a' && d <= 'z') || (d >= 'A' && d <= 'Z');
                    if (!letter) break;
                    i++;
                }
                string word = text.Substring(start, i - start);
                if (word.Length >= 2 && !AllowedAscii.Contains(word)) return word;
            }
            return null;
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
