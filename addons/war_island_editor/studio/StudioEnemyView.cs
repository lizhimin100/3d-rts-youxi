#if TOOLS
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Godot;

namespace WarIsland.EditorStudio
{
    /// <summary>
    /// 「敌人与意图」页 · **主从两级**编辑（2026-12-05 BATON_6）。
    ///
    /// 为什么必须是主从，而不是一张大表：
    ///   · 敌人是 **1~3 名本体**，每名都有自己的 intent_pool —— 混成一张表后，
    ///     "这条意图属于谁"只能靠 hashed 的 enemy_id 猜，制作人根本改不对；
    ///   · 一条意图是一组**结构化载荷**（兵种+数量+星级 / 塔+数量+星级 / 状态+层数），
    ///     塞进表格列只会变成"改第一条、其余看不见"的半成品。
    ///
    /// 布局（严格按需求）：
    ///   左列：敌人列表（中文名 + 本体血量 + 意图条数）
    ///   右上：当前敌人的中文名（name_key）/ 本体血量（max_hp）
    ///   右下：该敌人的意图池（新增 / 删除 / 上移 / 下移）+ 选中意图的结构化表单
    ///         · 定性图标多选（攻击 / 防御 / 强化 / 负面）
    ///         · 气泡简要对话文本（实时字数 + "别写数字"温和提醒）
    ///         · 悬停具体行动介绍（多行 + {变量} 实时替换预览）
    ///         · 出兵 / 立塔 / 状态 三组载荷（兵种、塔、状态全走中文下拉）
    ///
    /// 纪律：信号一律走 <see cref="StudioWires"/> + <see cref="StudioRelay"/> 具名接线，
    /// 不许 `Pressed +=` / `Callable.From(...)`（ManagedCallableMiddleman 根因）。
    /// </summary>
    [Tool]
    public partial class StudioEnemyView : VBoxContainer
    {
        private const float LeftWidth = 300f;
        private const float IntentListWidth = 300f;

        private StudioRoot _root;
        private Label _headTitle;
        private Label _headHint;

        // 左列
        private VBoxContainer _enemyList;
        private readonly List<Button> _enemyButtons = new List<Button>();

        // 右上：基础属性
        private Label _enemyTitle;
        private LineEdit _nameEdit;
        private SpinBox _hpMinSpin;
        private SpinBox _hpMaxSpin;
        private Label _hpRangeLabel;
        private Label _enemyKeys;
        /// <summary>BATON_14：失败气泡文本（头像裂开瞬间的遗言）。</summary>
        private LineEdit _defeatEdit;

        // 右下：意图池
        private Label _intentTitle;
        private VBoxContainer _intentList;
        private readonly List<Button> _intentButtons = new List<Button>();
        private Button _addIntent;
        private Button _delIntent;
        private Button _upIntent;
        private Button _downIntent;
        private ScrollContainer _formScroll;
        private VBoxContainer _form;

        // 表单里需要反复读写的控件
        private LineEdit _intentNameEdit;
        private TextEdit _bubbleEdit;
        private Label _bubbleCount;
        private Label _bubbleAdvice;
        private TextEdit _actionEdit;
        private Label _actionPreview;

        private int _enemyIndex = -1;
        private int _intentIndex = -1;
        private string _filter = "";
        private bool _binding;

        private readonly StudioWires _wires = new StudioWires();
        /// <summary>列表 / 表单里的"一次性控件"接线：重建前整体断开（防死委托）。</summary>
        private readonly StudioWires _rowWires = new StudioWires();

        public override void _ExitTree()
        {
            _rowWires.UnwireAll();
            _wires.UnwireAll();
            base._ExitTree();
        }

        private StudioModel Model => _root?.Doc?.Model;

        public void Setup(StudioRoot root)
        {
            _root = root;
            Name = "enemy_view";
            AddThemeConstantOverride("separation", 0);
            SizeFlagsHorizontal = SizeFlags.ExpandFill;
            SizeFlagsVertical = SizeFlags.ExpandFill;

            AddChild(BuildHead());

            var body = StudioSkin.HBox(0);
            body.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            body.SizeFlagsVertical = SizeFlags.ExpandFill;
            AddChild(body);

            body.AddChild(BuildEnemyColumn());
            body.AddChild(BuildDetailColumn());

            var footer = StudioSkin.PanelBox(StudioSkin.Bg, StudioSkin.StrokeSoft, 0, 20f, 3f);
            footer.CustomMinimumSize = new Vector2(0, 26);
            var foot = StudioSkin.Caption(
                "左选敌人 → 右上改本体 → 右下改它专属的意图池 · 气泡只写氛围、数值留给悬停行动 · 改动点「保存全部」才落盘",
                StudioSkin.Dim);
            foot.Name = "enemy_footer";
            footer.AddChild(foot);
            AddChild(footer);
        }

        private Control BuildHead()
        {
            var head = StudioSkin.PanelBox(StudioSkin.Bg, StudioSkin.StrokeSoft, 0, 20f, 6f);
            head.CustomMinimumSize = new Vector2(0, 54);
            var h = StudioSkin.HBox(14);
            head.AddChild(h);
            _headTitle = StudioSkin.Label("敌人与意图", StudioSkin.FontTitle, StudioSkin.Text);
            _headTitle.Name = "enemy_head";
            h.AddChild(_headTitle);
            h.AddChild(StudioSkin.Spacer());
            _headHint = StudioSkin.Caption("", StudioSkin.Dim);
            _headHint.HorizontalAlignment = HorizontalAlignment.Right;
            h.AddChild(_headHint);
            return head;
        }

        // ===================================================================
        // 左列：敌人列表
        // ===================================================================
        private Control BuildEnemyColumn()
        {
            var panel = StudioSkin.PanelBox(StudioSkin.Panel, StudioSkin.StrokeSoft, 0, 10f, 8f);
            panel.Name = "enemy_master";
            panel.CustomMinimumSize = new Vector2(LeftWidth, 0);
            var v = StudioSkin.VBox(6);
            panel.AddChild(v);
            var title = StudioSkin.Label("敌人列表", StudioSkin.FontBody, StudioSkin.Gold);
            title.Name = "enemy_master_title";
            v.AddChild(title);
            var sub = StudioSkin.Caption("选一名敌人，右下就是它专属的意图池", StudioSkin.Dim);
            sub.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            v.AddChild(sub);

            var scroll = new ScrollContainer
            {
                Name = "enemy_scroll",
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ExpandFill,
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            };
            v.AddChild(scroll);
            _enemyList = StudioSkin.VBox(4);
            _enemyList.Name = "enemy_list";
            _enemyList.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            scroll.AddChild(_enemyList);
            return panel;
        }

        // ===================================================================
        // 右侧：基础属性 + 意图池 + 表单
        // ===================================================================
        private Control BuildDetailColumn()
        {
            var col = StudioSkin.VBox(0);
            col.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            col.SizeFlagsVertical = SizeFlags.ExpandFill;
            col.AddChild(BuildBasicPanel());
            col.AddChild(BuildIntentArea());
            return col;
        }

        private Control BuildBasicPanel()
        {
            var panel = StudioSkin.PanelBox(StudioSkin.Panel, StudioSkin.StrokeSoft, 0, 14f, 8f);
            panel.Name = "enemy_basic";
            var v = StudioSkin.VBox(5);
            panel.AddChild(v);

            var head = StudioSkin.HBox(10);
            _enemyTitle = StudioSkin.Label("当前敌人", StudioSkin.FontTitle, StudioSkin.Gold);
            _enemyTitle.Name = "enemy_basic_title";
            head.AddChild(_enemyTitle);
            head.AddChild(StudioSkin.Spacer());
            _enemyKeys = StudioSkin.Caption("", StudioSkin.Dim);
            _enemyKeys.Name = "prog_enemy_keys";
            _enemyKeys.HorizontalAlignment = HorizontalAlignment.Right;
            _enemyKeys.ClipText = true;
            _enemyKeys.CustomMinimumSize = new Vector2(420, 0);
            _enemyKeys.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            head.AddChild(_enemyKeys);
            v.AddChild(head);

            var row = StudioSkin.HBox(18);
            v.AddChild(row);

            var nameBox = StudioSkin.VBox(2);
            nameBox.CustomMinimumSize = new Vector2(320, 0);
            nameBox.AddChild(StudioSkin.Caption("中文名（玩家在敌人舞台看到的那个名字）", StudioSkin.Sub));
            _nameEdit = new LineEdit
            {
                Name = "enemy_name_edit",
                CustomMinimumSize = new Vector2(300, 32),
                PlaceholderText = "例如：灰牙督军",
            };
            _wires.Wire(_nameEdit, LineEdit.SignalName.TextSubmitted,
                new StudioRelay { TextHandler = OnEnemyNameSubmitted }, "FireText");
            _wires.Wire(_nameEdit, Control.SignalName.FocusExited,
                new StudioRelay { Handler = OnEnemyNameFocusExited });
            nameBox.AddChild(_nameEdit);
            row.AddChild(nameBox);

            var hpBox = StudioSkin.VBox(2);
            hpBox.AddChild(StudioSkin.Caption("本体血量区间（每场在下限~上限之间随机）", StudioSkin.Sub));
            var hpRow = StudioSkin.HBox(6);
            _hpMinSpin = new SpinBox
            {
                Name = "enemy_hp_min_spin",
                MinValue = 1,
                MaxValue = 9999,
                Step = 1,
                AllowGreater = false,
                AllowLesser = false,
                CustomMinimumSize = new Vector2(96, 32),
            };
            _wires.Wire(_hpMinSpin, SpinBox.SignalName.ValueChanged,
                new StudioRelay { DoubleHandler = OnEnemyHpRangeChanged }, "FireDouble");
            hpRow.AddChild(_hpMinSpin);
            hpRow.AddChild(StudioSkin.Caption("~", StudioSkin.Sub));
            _hpMaxSpin = new SpinBox
            {
                Name = "enemy_hp_max_spin",
                MinValue = 1,
                MaxValue = 9999,
                Step = 1,
                AllowGreater = false,
                AllowLesser = false,
                CustomMinimumSize = new Vector2(96, 32),
            };
            _wires.Wire(_hpMaxSpin, SpinBox.SignalName.ValueChanged,
                new StudioRelay { DoubleHandler = OnEnemyHpRangeChanged }, "FireDouble");
            hpRow.AddChild(_hpMaxSpin);
            hpBox.AddChild(hpRow);
            _hpRangeLabel = StudioSkin.Caption("下限 ≤ 上限（写反会自动对调）", StudioSkin.Dim);
            _hpRangeLabel.Name = "prog_hp_range";
            hpBox.AddChild(_hpRangeLabel);
            row.AddChild(hpBox);

            var descBox = StudioSkin.VBox(2);
            descBox.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            descBox.AddChild(StudioSkin.Caption("身份说明（悬停敌人头像时显示）", StudioSkin.Sub));
            _descEdit = new TextEdit
            {
                Name = "enemy_desc_edit",
                CustomMinimumSize = new Vector2(320, 56),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                WrapMode = TextEdit.LineWrappingMode.Boundary,
                ScrollFitContentHeight = false,
            };
            _descEdit.AddThemeFontSizeOverride("font_size", StudioSkin.FontSmall);
            _wires.Wire(_descEdit, TextEdit.SignalName.TextChanged,
                new StudioRelay { Handler = OnEnemyDescChanged });
            descBox.AddChild(_descEdit);
            row.AddChild(descBox);

            // BATON_14：失败气泡文本（裂开瞬间的遗言）—— 单行中文输入，走具名绑定。
            var defeatBox = StudioSkin.VBox(2);
            defeatBox.AddChild(StudioSkin.Caption(
                "失败气泡文本（头像裂开时显示，1 句氛围台词，不要出现数字）", StudioSkin.Sub));
            _defeatEdit = new LineEdit
            {
                Name = "enemy_defeat_edit",
                CustomMinimumSize = new Vector2(620, 32),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                PlaceholderText = "例如：不……我的战利品……",
            };
            _wires.Wire(_defeatEdit, LineEdit.SignalName.TextSubmitted,
                new StudioRelay { TextHandler = OnEnemyDefeatSubmitted }, "FireText");
            _wires.Wire(_defeatEdit, Control.SignalName.FocusExited,
                new StudioRelay { Handler = OnEnemyDefeatFocusExited });
            defeatBox.AddChild(_defeatEdit);
            v.AddChild(defeatBox);
            return panel;
        }

        private Control BuildIntentArea()
        {
            var area = StudioSkin.HBox(0);
            area.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            area.SizeFlagsVertical = SizeFlags.ExpandFill;
            area.AddChild(BuildIntentColumn());
            area.AddChild(BuildFormColumn());
            return area;
        }

        private Control BuildIntentColumn()
        {
            var panel = StudioSkin.PanelBox(StudioSkin.Card, StudioSkin.StrokeSoft, 0, 10f, 8f);
            panel.Name = "enemy_intents";
            panel.CustomMinimumSize = new Vector2(IntentListWidth, 0);
            var v = StudioSkin.VBox(6);
            panel.AddChild(v);

            var head = StudioSkin.HBox(8);
            _intentTitle = StudioSkin.Label("意图池", StudioSkin.FontBody, StudioSkin.Gold);
            _intentTitle.Name = "enemy_intents_title";
            head.AddChild(_intentTitle);
            head.AddChild(StudioSkin.Spacer());
            v.AddChild(head);

            var actions = StudioSkin.HBox(6);
            _addIntent = StudioSkin.Button("＋ 新增", StudioSkin.Green, 28);
            _addIntent.Name = "btn_intent_add";
            _addIntent.TooltipText = "在池子末尾加一条新意图（自动配好文案 key 与默认中文）";
            _wires.Wire(_addIntent, BaseButton.SignalName.Pressed, new Callable(this, MethodName.OnAddIntentPressed));
            actions.AddChild(_addIntent);
            _delIntent = StudioSkin.Button("－ 删除", StudioSkin.Red, 28);
            _delIntent.Name = "btn_intent_del";
            _delIntent.TooltipText = "删掉选中的意图（至少保留一条）";
            _wires.Wire(_delIntent, BaseButton.SignalName.Pressed, new Callable(this, MethodName.OnDeleteIntentPressed));
            actions.AddChild(_delIntent);
            _upIntent = StudioSkin.Button("↑ 上移", StudioSkin.Sub, 28);
            _upIntent.Name = "btn_intent_up";
            _wires.Wire(_upIntent, BaseButton.SignalName.Pressed, new Callable(this, MethodName.OnMoveIntentUpPressed));
            actions.AddChild(_upIntent);
            _downIntent = StudioSkin.Button("↓ 下移", StudioSkin.Sub, 28);
            _downIntent.Name = "btn_intent_down";
            _wires.Wire(_downIntent, BaseButton.SignalName.Pressed, new Callable(this, MethodName.OnMoveIntentDownPressed));
            actions.AddChild(_downIntent);
            v.AddChild(actions);

            var scroll = new ScrollContainer
            {
                Name = "enemy_intent_scroll",
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ExpandFill,
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            };
            v.AddChild(scroll);
            _intentList = StudioSkin.VBox(4);
            _intentList.Name = "enemy_intent_list";
            _intentList.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            scroll.AddChild(_intentList);
            return panel;
        }

        private Control BuildFormColumn()
        {
            var panel = StudioSkin.PanelBox(StudioSkin.CardDeep, StudioSkin.StrokeSoft, 0, 0f, 0f);
            panel.Name = "enemy_form_panel";
            panel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            panel.SizeFlagsVertical = SizeFlags.ExpandFill;
            _formScroll = new ScrollContainer
            {
                Name = "enemy_form_scroll",
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ExpandFill,
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            };
            panel.AddChild(_formScroll);
            _form = StudioSkin.VBox(8);
            _form.Name = "enemy_form";
            _form.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _formScroll.AddChild(_form);
            return panel;
        }

        // ===================================================================
        // 数据 → 控件
        // ===================================================================
        public void Rebuild()
        {
            StudioModel model = Model;
            if (model == null) return;
            if (_enemyIndex < 0 && model.EnemyEntries.Count > 0) _enemyIndex = 0;
            if (_enemyIndex >= model.EnemyEntries.Count) _enemyIndex = model.EnemyEntries.Count - 1;
            EnemyEntry enemy = model.EnemyAt(_enemyIndex);
            if (enemy != null && _intentIndex >= enemy.Intents.Count) _intentIndex = enemy.Intents.Count - 1;
            if (enemy == null) _intentIndex = -1;
            RebuildEnemyList(model);
            RebuildBasic(enemy);
            RebuildIntentList(enemy);
            RebuildForm(enemy, model.IntentAt(enemy, _intentIndex));
            _headHint.Text = "共 " + model.EnemyEntries.Count + " 名敌人 · 当前 " + _intentTitle.Text;
        }

        public void ApplyFilter(string text)
        {
            string t = text ?? "";
            if (_filter == t) return;
            _filter = t;
            Rebuild();
        }

        private void RebuildEnemyList(StudioModel model)
        {
            _rowWires.UnwireOwner(_enemyList);
            ClearChildren(_enemyList);
            _enemyButtons.Clear();
            string filter = _filter.Trim().ToLowerInvariant();
            for (int i = 0; i < model.EnemyEntries.Count; i++)
            {
                EnemyEntry e = model.EnemyEntries[i];
                string name = model.EntityText(e.NameKey);
                if (name.Length == 0) name = e.Id;
                string hpText = e.HpMin == e.HpMax ? e.HpMin + " 血" : e.HpMin + "~" + e.HpMax + " 血";
                string line = name + "　本体 " + hpText + " · " + e.Intents.Count + " 条意图";
                if (filter.Length > 0 && !line.ToLowerInvariant().Contains(filter) && !e.Id.ToLowerInvariant().Contains(filter))
                    continue;
                var b = new Button
                {
                    Name = "enemy_" + e.Id,
                    Text = line,
                    ToggleMode = true,
                    FocusMode = FocusModeEnum.None,
                    Alignment = HorizontalAlignment.Left,
                    CustomMinimumSize = new Vector2(0, 44),
                    ClipText = true,
                    ButtonGroup = null,
                };
                b.AddThemeFontSizeOverride("font_size", StudioSkin.FontBody);
                b.AddThemeColorOverride("font_color", StudioSkin.Text);
                b.AddThemeColorOverride("font_pressed_color", StudioSkin.Gold);
                b.AddThemeStyleboxOverride("normal", StudioSkin.Box(StudioSkin.CardDeep, StudioSkin.StrokeSoft, 7, 1, 10f, 4f));
                b.AddThemeStyleboxOverride("hover", StudioSkin.Box(StudioSkin.Card, StudioSkin.Stroke, 7, 1, 10f, 4f));
                var sel = StudioSkin.Box(StudioSkin.Panel, StudioSkin.Gold, 7, 1, 10f, 4f);
                b.AddThemeStyleboxOverride("pressed", sel);
                b.AddThemeStyleboxOverride("hover_pressed", sel);
                int index = i;
                _rowWires.Wire(b, BaseButton.SignalName.Pressed,
                    new StudioRelay { Handler = () => SelectEnemy(index) });
                b.SetPressedNoSignal(i == _enemyIndex);
                _enemyList.AddChild(b);
                _enemyButtons.Add(b);
            }
            if (_enemyButtons.Count == 0)
                _enemyList.AddChild(StudioSkin.Caption("没有匹配的敌人", StudioSkin.Dim));
        }

        private void RebuildBasic(EnemyEntry enemy)
        {
            _binding = true;
            try
            {
                if (enemy == null)
                {
                    _enemyTitle.Text = "当前敌人（无）";
                    _nameEdit.Text = "";
                    _descEdit.Text = "";
                    if (_defeatEdit != null) _defeatEdit.Text = "";
                    _hpMinSpin.Value = 1;
                    _hpMaxSpin.Value = 1;
                    _hpRangeLabel.Text = "下限 ≤ 上限（写反会自动对调）";
                    _enemyKeys.Text = "";
                    _nameEdit.Editable = false;
                    _descEdit.Editable = false;
                    if (_defeatEdit != null) _defeatEdit.Editable = false;
                    _hpMinSpin.Editable = false;
                    _hpMaxSpin.Editable = false;
                    return;
                }
                StudioModel model = Model;
                string name = model.EntityText(enemy.NameKey);
                _enemyTitle.Text = "当前敌人 · " + (name.Length > 0 ? name : enemy.Id);
                _nameEdit.Editable = true;
                _descEdit.Editable = true;
                if (_defeatEdit != null) _defeatEdit.Editable = true;
                _hpMinSpin.Editable = true;
                _hpMaxSpin.Editable = true;
                _nameEdit.Text = name;
                _descEdit.Text = model.EntityText(enemy.DescKey);
                if (_defeatEdit != null) _defeatEdit.Text = model.EntityText(enemy.DefeatKey);
                _hpMinSpin.Value = enemy.HpMin;
                _hpMaxSpin.Value = enemy.HpMax;
                _hpRangeLabel.Text = "本场血量 " + enemy.HpMin + " ~ " + enemy.HpMax
                    + (enemy.HpMin == enemy.HpMax ? "（固定）" : "（随机）");
                _enemyKeys.Text = "标识 " + enemy.Id + "　·　名字 key " + enemy.NameKey
                    + "　·　说明 key " + (enemy.DescKey.Length > 0 ? enemy.DescKey : "（未配置）")
                    + "　·　失败 key " + (enemy.DefeatKey.Length > 0 ? enemy.DefeatKey : "（未配置）");
            }
            finally
            {
                _binding = false;
            }
        }

        private void RebuildIntentList(EnemyEntry enemy)
        {
            _rowWires.UnwireOwner(_intentList);
            ClearChildren(_intentList);
            _intentButtons.Clear();
            StudioModel model = Model;
            if (enemy == null)
            {
                _intentTitle.Text = "意图池（无）";
                _intentList.AddChild(StudioSkin.Caption("先在左边选一名敌人", StudioSkin.Dim));
                SetIntentButtonsEnabled(false);
                return;
            }
            _intentTitle.Text = "意图池 · " + enemy.Intents.Count + " 条";
            for (int i = 0; i < enemy.Intents.Count; i++)
            {
                IntentEntry it = enemy.Intents[i];
                var b = new Button
                {
                    Name = "intent_" + it.Id,
                    Text = (i + 1) + ". " + IntentSummary(model, it),
                    ToggleMode = true,
                    FocusMode = FocusModeEnum.None,
                    Alignment = HorizontalAlignment.Left,
                    CustomMinimumSize = new Vector2(0, 40),
                    ClipText = true,
                };
                b.AddThemeFontSizeOverride("font_size", StudioSkin.FontSmall);
                b.AddThemeColorOverride("font_color", StudioSkin.Text);
                b.AddThemeColorOverride("font_pressed_color", StudioSkin.Cyan);
                b.AddThemeStyleboxOverride("normal", StudioSkin.Box(StudioSkin.CardDeep, StudioSkin.StrokeSoft, 6, 1, 8f, 3f));
                b.AddThemeStyleboxOverride("hover", StudioSkin.Box(StudioSkin.Panel, StudioSkin.Stroke, 6, 1, 8f, 3f));
                var sel = StudioSkin.Box(StudioSkin.Card, StudioSkin.Cyan, 6, 1, 8f, 3f);
                b.AddThemeStyleboxOverride("pressed", sel);
                b.AddThemeStyleboxOverride("hover_pressed", sel);
                int index = i;
                _rowWires.Wire(b, BaseButton.SignalName.Pressed,
                    new StudioRelay { Handler = () => SelectIntent(index) });
                b.SetPressedNoSignal(i == _intentIndex);
                _intentList.AddChild(b);
                _intentButtons.Add(b);
            }
            if (enemy.Intents.Count == 0)
                _intentList.AddChild(StudioSkin.Caption("这名敌人还没有意图，点「＋ 新增」加一条", StudioSkin.Gold));
            SetIntentButtonsEnabled(true);
        }

        private void SetIntentButtonsEnabled(bool on)
        {
            if (_addIntent != null) _addIntent.Disabled = !on;
            bool has = on && _intentIndex >= 0;
            if (_delIntent != null) _delIntent.Disabled = !has;
            if (_upIntent != null) _upIntent.Disabled = !has;
            if (_downIntent != null) _downIntent.Disabled = !has;
        }

        /// <summary>意图一句话摘要：定性 + 载荷（中文名 ×数量 ★星级）。</summary>
        private static string IntentSummary(StudioModel model, IntentEntry intent)
        {
            var sb = new StringBuilder();
            string intentName = model.EntityText(intent.IntentNameKey);
            if (intentName.Length > 0) sb.Append(intentName).Append(" · ");
            JNode cats = intent.Node.Get("categories");
            if (cats != null && cats.IsArray && cats.Items.Count > 0)
            {
                var names = new List<string>();
                foreach (JNode c in cats.Items)
                {
                    if (c == null) continue;
                    names.Add(StudioZh.CategoryOf(c.AsString()));
                }
                sb.Append(string.Join("+", names)).Append(" · ");
            }
            var parts = new List<string>();
            JNode units = intent.Node.Get("spawn_units");
            if (units != null && units.IsArray)
            {
                foreach (JNode u in units.Items)
                {
                    if (u == null || !u.IsObject) continue;
                    string uid = StrOf(u, "unit_id");
                    parts.Add(model.UnitName(uid) + "×" + StrOf(u, "count") + "★" + StrOf(u, "star"));
                }
            }
            JNode towers = intent.Node.Get("spawn_towers");
            if (towers != null && towers.IsArray)
            {
                foreach (JNode t in towers.Items)
                {
                    if (t == null || !t.IsObject) continue;
                    parts.Add(model.UnitName(StrOf(t, "unit_id")) + "×" + StrOf(t, "count") + "★" + StrOf(t, "star"));
                }
            }
            JNode statuses = intent.Node.Get("apply_statuses");
            if (statuses != null && statuses.IsArray)
            {
                foreach (JNode s in statuses.Items)
                {
                    if (s == null || !s.IsObject) continue;
                    parts.Add(model.StatusName(StrOf(s, "status_id")) + "×" + StrOf(s, "stacks"));
                }
            }
            if (parts.Count == 0) sb.Append("纯氛围（无载荷）");
            else sb.Append(string.Join(" / ", parts));
            return sb.ToString();
        }

        private static string StrOf(JNode node, string key)
        {
            JNode v = node == null ? null : node.Get(key);
            return v == null ? "0" : v.AsString();
        }

        private static void ClearChildren(Node parent)
        {
            if (parent == null) return;
            foreach (Node child in parent.GetChildren())
            {
                parent.RemoveChild(child);
                child.QueueFree();
            }
        }

        // ===================================================================
        // 意图表单
        // ===================================================================
        private void RebuildForm(EnemyEntry enemy, IntentEntry intent)
        {
            _rowWires.UnwireOwner(_form);
            ClearChildren(_form);
            _intentNameEdit = null;
            _bubbleEdit = null;
            _bubbleCount = null;
            _bubbleAdvice = null;
            _actionEdit = null;
            _actionPreview = null;
            SetIntentButtonsEnabled(enemy != null);
            if (enemy == null)
            {
                _form.AddChild(StudioSkin.Label("左边先选一名敌人", StudioSkin.FontBody, StudioSkin.Dim));
                return;
            }
            if (intent == null)
            {
                _form.AddChild(StudioSkin.Label("这名敌人还没有意图 —— 点左侧「＋ 新增」建一条", StudioSkin.FontBody, StudioSkin.Dim));
                return;
            }
            BuildFormHeader(enemy, intent);
            BuildIntentNameBlock(enemy, intent);
            BuildCategoryBlock(enemy, intent);
            BuildBubbleBlock(enemy, intent);
            BuildActionBlock(enemy, intent);
            BuildPayloadBlock(enemy, intent);
            BuildRotationBlock(enemy, intent);
        }

        private void BuildFormHeader(EnemyEntry enemy, IntentEntry intent)
        {
            var box = StudioSkin.VBox(2);
            var title = StudioSkin.Label("意图编辑 · " + IntentSummary(Model, intent), StudioSkin.FontTitle, StudioSkin.Gold);
            title.Name = "enemy_form_title";
            box.AddChild(title);
            var key = StudioSkin.Caption("标识 " + intent.Id + "　·　名字 key " + intent.IntentNameKey
                + "　·　气泡 key " + intent.BubbleKey + "　·　行动 key " + intent.ActionKey,
                StudioSkin.Dim);
            key.Name = "prog_intent_keys";
            key.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            box.AddChild(key);
            _form.AddChild(box);
        }

        /// <summary>意图专有名字：与底层效果解耦，不同的敌人可以给同类强化起不同名字。</summary>
        private void BuildIntentNameBlock(EnemyEntry enemy, IntentEntry intent)
        {
            SectionPanel sec = Section("意图名称",
                "玩家在敌人气泡第一行看到的专有名字；和下面的效果彻底独立");
            var row = StudioSkin.HBox(10);
            _intentNameEdit = new LineEdit
            {
                Name = "intent_name_edit",
                Text = Model.EntityText(intent.IntentNameKey),
                PlaceholderText = "例如：铁壁誓言",
                CustomMinimumSize = new Vector2(300, 32),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
            };
            _rowWires.Wire(_intentNameEdit, LineEdit.SignalName.TextSubmitted,
                new StudioRelay { TextHandler = OnIntentNameSubmitted }, "FireText");
            _rowWires.Wire(_intentNameEdit, Control.SignalName.FocusExited,
                new StudioRelay { Handler = OnIntentNameFocusExited });
            row.AddChild(_intentNameEdit);
            row.AddChild(StudioSkin.Spacer());
            var key = StudioSkin.Caption("文案 key：" + intent.IntentNameKey, StudioSkin.Dim);
            key.Name = "prog_intent_name_key";
            row.AddChild(key);
            sec.Body.AddChild(row);
        }

        private SectionPanel Section(string title, string hint)
        {
            var panel = new SectionPanel();
            panel.Build(title, hint);
            _form.AddChild(panel);
            return panel;
        }

        /// <summary>一块"标题 + 说明 + 内容"的浅色分区（表单里反复出现）。</summary>
        private sealed partial class SectionPanel : PanelContainer
        {
            public VBoxContainer Body;
            public Label TitleLabel;
            public void Build(string title, string hint)
            {
                AddThemeStyleboxOverride("panel", StudioSkin.Box(StudioSkin.Panel, StudioSkin.StrokeSoft, 8, 1, 12f, 8f));
                var v = StudioSkin.VBox(6);
                AddChild(v);
                var head = StudioSkin.HBox(10);
                TitleLabel = StudioSkin.Label(title, StudioSkin.FontBody, StudioSkin.Text);
                head.AddChild(TitleLabel);
                if (!string.IsNullOrEmpty(hint))
                {
                    // 自动换行的 Label 最小宽度是 0；放进 HBox 必须显式抢剩余宽度，
                    // 否则它会被压成"一列字"（实测：整个 section 被撑到 1080 高）。
                    var h = StudioSkin.Caption(hint, StudioSkin.Dim);
                    h.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                    h.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                    h.CustomMinimumSize = new Vector2(200, 0);
                    head.AddChild(h);
                }
                v.AddChild(head);
                Body = StudioSkin.VBox(5);
                v.AddChild(Body);
            }
        }

        private void BuildCategoryBlock(EnemyEntry enemy, IntentEntry intent)
        {
            SectionPanel sec = Section("定性图标", "气泡下方显示 1~2 个小图标：攻击 / 防御 / 强化 / 负面");
            var row = StudioSkin.HBox(22);
            JNode cats = intent.Node.Get("categories");
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (cats != null && cats.IsArray)
            {
                foreach (JNode c in cats.Items) if (c != null) set.Add(c.AsString());
            }
            string[] all = { "attack", "defense", "buff", "debuff" };
            foreach (string cat in all)
            {
                var cb = new CheckBox
                {
                    Name = "cat_" + cat,
                    Text = StudioZh.CategoryOf(cat),
                    ButtonPressed = set.Contains(cat),
                    FocusMode = FocusModeEnum.None,
                    CustomMinimumSize = new Vector2(96, 28),
                };
                cb.AddThemeFontSizeOverride("font_size", StudioSkin.FontBody);
                string category = cat;
                _rowWires.Wire(cb, BaseButton.SignalName.Toggled,
                    new StudioRelay { BoolHandler = on => OnCategoryToggled(category, on) }, "FireBool");
                row.AddChild(cb);
            }
            var note = StudioSkin.Caption("（定性 ≠ 载荷：这里只决定图标，真正的兵/塔/状态在下面配）", StudioSkin.Dim);
            note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            note.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            note.CustomMinimumSize = new Vector2(200, 0);
            row.AddChild(note);
            sec.Body.AddChild(row);
        }

        private void BuildBubbleBlock(EnemyEntry enemy, IntentEntry intent)
        {
            SectionPanel sec = Section("气泡简要对话文本",
                "展示在敌人头像下的气泡里：只写氛围，1~2 行，不建议出现数字");
            _bubbleEdit = new TextEdit
            {
                Name = "bubble_edit",
                Editable = true,
                FocusMode = FocusModeEnum.All,
                MouseFilter = MouseFilterEnum.Stop,
                CustomMinimumSize = new Vector2(0, 56),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                WrapMode = TextEdit.LineWrappingMode.Boundary,
                ScrollFitContentHeight = false,
                Text = Model.EntityText(intent.BubbleKey),
            };
            _bubbleEdit.AddThemeFontSizeOverride("font_size", StudioSkin.FontBody);
            // TextChanged 实时写内存；FocusExited 再落一次，防止输入法最后一个组合字没触发变更。
            _rowWires.Wire(_bubbleEdit, TextEdit.SignalName.TextChanged,
                new StudioRelay { Handler = OnBubbleChanged });
            _rowWires.Wire(_bubbleEdit, Control.SignalName.FocusExited,
                new StudioRelay { Handler = OnBubbleFocusExited });
            sec.Body.AddChild(_bubbleEdit);

            var foot = StudioSkin.HBox(12);
            _bubbleCount = StudioSkin.Caption("", StudioSkin.Dim);
            _bubbleCount.Name = "bubble_count";
            foot.AddChild(_bubbleCount);
            _bubbleAdvice = StudioSkin.Caption("", StudioSkin.Gold);
            _bubbleAdvice.Name = "bubble_advice";
            _bubbleAdvice.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _bubbleAdvice.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _bubbleAdvice.CustomMinimumSize = new Vector2(240, 0);
            foot.AddChild(_bubbleAdvice);
            foot.AddChild(StudioSkin.Spacer());
            var key = StudioSkin.Caption("文案 key：" + intent.BubbleKey, StudioSkin.Dim);
            key.Name = "prog_bubble_key";
            foot.AddChild(key);
            sec.Body.AddChild(foot);
            RefreshBubbleMeters(intent, Model.EntityText(intent.BubbleKey));
        }

        private void BuildActionBlock(EnemyEntry enemy, IntentEntry intent)
        {
            SectionPanel sec = Section("悬停具体行动介绍",
                "鼠标悬停在气泡上时显示：这里才写具体数字，可点下方的变量芯片插入");
            _actionEdit = new TextEdit
            {
                Name = "action_edit",
                CustomMinimumSize = new Vector2(0, 76),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                WrapMode = TextEdit.LineWrappingMode.Boundary,
                ScrollFitContentHeight = false,
                Text = Model.EntityText(intent.ActionKey),
            };
            _actionEdit.AddThemeFontSizeOverride("font_size", StudioSkin.FontBody);
            _rowWires.Wire(_actionEdit, TextEdit.SignalName.TextChanged,
                new StudioRelay { Handler = OnActionChanged });
            sec.Body.AddChild(_actionEdit);

            // 变量芯片是"程序变量名"的辅助面板（{count} 这类名字不能翻），
            // 按约定整块命名为 prog_vars：可见英文残留扫描会跳过它。
            var chips = StudioSkin.HBox(6);
            chips.Name = "prog_vars";
            sec.Body.AddChild(chips);
            string[] vars = { "count", "unit_name", "units", "n", "tower_count", "tower_name", "status_name", "stacks" };
            foreach (string v in vars)
            {
                var chip = StudioSkin.Button("{" + v + "}", StudioSkin.Cyan, 22);
                chip.AddThemeFontSizeOverride("font_size", 10);
                chip.TooltipText = "点一下插入到光标处：" + VariableLabel(v);
                string name = v;
                _rowWires.Wire(chip, BaseButton.SignalName.Pressed,
                    new StudioRelay { Handler = () => InsertVariable(name) });
                chips.AddChild(chip);
            }
            chips.AddChild(StudioSkin.Spacer());
            var key = StudioSkin.Caption("文案 key：" + intent.ActionKey, StudioSkin.Dim);
            key.Name = "prog_action_key";
            chips.AddChild(key);

            _actionPreview = StudioSkin.Label("", StudioSkin.FontSmall, StudioSkin.Text);
            _actionPreview.Name = "prog_action_preview";
            _actionPreview.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _actionPreview.CustomMinimumSize = new Vector2(0, 20);
            sec.Body.AddChild(_actionPreview);
            RefreshActionPreview(intent);
        }

        private static string VariableLabel(string name)
        {
            switch (name)
            {
                case "count": return "第一条出兵载荷的人数";
                case "unit_name": return "第一条出兵载荷的兵种中文名";
                case "units": return "全部出兵：名 ×数、名 ×数";
                case "n": return "全部出兵的人数总和";
                case "tower_count": return "全部立塔载荷的座数";
                case "tower_name": return "第一条立塔载荷的塔名";
                case "status_name": return "第一条状态的中文名";
                case "stacks": return "第一条状态的层数";
                default: return name;
            }
        }

        private void BuildPayloadBlock(EnemyEntry enemy, IntentEntry intent)
        {
            BuildSpawnSection(intent, "units", "出兵配置", "兵种 / 数量 / 星级 —— 战斗里真正刷出来的兵");
            BuildSpawnSection(intent, "towers", "立塔配置", "防御塔 / 数量 / 星级 —— 防御载荷会在敌线立塔");
            BuildStatusSection(intent);
        }

        private void BuildSpawnSection(IntentEntry intent, string kind, string title, string hint)
        {
            bool towers = kind == "towers";
            string arrayKey = towers ? "spawn_towers" : "spawn_units";
            SectionPanel sec = Section(title, hint);
            JNode arr = intent.Node.Get(arrayKey);
            int count = arr != null && arr.IsArray ? arr.Items.Count : 0;
            StudioModel model = Model;
            List<string> options = towers ? model.TowerUnitIds() : model.SoldierUnitIds();
            for (int i = 0; i < count; i++)
            {
                JNode row = arr.Items[i];
                if (row == null || !row.IsObject) continue;
                var line = StudioSkin.HBox(10);
                int rowIndex = i;

                var opt = new OptionButton
                {
                    Name = "spawn_" + kind + "_unit_" + i,
                    CustomMinimumSize = new Vector2(170, 30),
                    FocusMode = FocusModeEnum.None,
                };
                string cur = StrOf(row, "unit_id");
                for (int k = 0; k < options.Count; k++)
                {
                    opt.AddItem(model.UnitName(options[k]), k);
                    opt.SetItemMetadata(k, options[k]);
                    if (options[k] == cur) opt.Selected = k;
                }
                if (cur.Length > 0 && !options.Contains(cur))
                {
                    opt.AddItem(cur + "（未登记）", options.Count);
                    opt.SetItemMetadata(options.Count, cur);
                    opt.Selected = options.Count;
                }
                _rowWires.Wire(opt, OptionButton.SignalName.ItemSelected,
                    new StudioRelay { LongHandler = idx => OnSpawnUnitSelected(kind, rowIndex, idx, opt) }, "FireLong");
                line.AddChild(opt);

                line.AddChild(StudioSkin.Caption("数量", StudioSkin.Sub));
                var spin = new SpinBox
                {
                    Name = "spawn_" + kind + "_count_" + i,
                    MinValue = 1,
                    MaxValue = 99,
                    Step = 1,
                    Value = ParseOr(StrOf(row, "count"), 1),
                    CustomMinimumSize = new Vector2(90, 30),
                    AllowGreater = false,
                    AllowLesser = false,
                };
                _rowWires.Wire(spin, SpinBox.SignalName.ValueChanged,
                    new StudioRelay { DoubleHandler = v => OnSpawnCountChanged(kind, rowIndex, v) }, "FireDouble");
                line.AddChild(spin);

                line.AddChild(StudioSkin.Caption("星级", StudioSkin.Sub));
                var star = new OptionButton
                {
                    Name = "spawn_" + kind + "_star_" + i,
                    CustomMinimumSize = new Vector2(96, 30),
                    FocusMode = FocusModeEnum.None,
                };
                for (int s = 1; s <= 3; s++)
                {
                    star.AddItem("★" + s, s);
                    star.SetItemMetadata(s - 1, s.ToString(CultureInfo.InvariantCulture));
                }
                int curStar = (int)ParseOr(StrOf(row, "star"), 1);
                star.Selected = Math.Clamp(curStar - 1, 0, 2);
                _rowWires.Wire(star, OptionButton.SignalName.ItemSelected,
                    new StudioRelay { LongHandler = idx => OnSpawnStarSelected(kind, rowIndex, idx) }, "FireLong");
                line.AddChild(star);

                var del = StudioSkin.Button("移除", StudioSkin.Red, 28);
                del.Name = "spawn_" + kind + "_del_" + i;
                _rowWires.Wire(del, BaseButton.SignalName.Pressed,
                    new StudioRelay { Handler = () => OnRemoveSpawn(kind, rowIndex) });
                line.AddChild(del);
                line.AddChild(StudioSkin.Spacer());
                sec.Body.AddChild(line);
            }
            if (count == 0)
                sec.Body.AddChild(StudioSkin.Caption(towers ? "（这条意图不立塔）" : "（这条意图不出兵）", StudioSkin.Dim));
            var add = StudioSkin.Button(towers ? "＋ 加一座塔" : "＋ 加一个兵种", StudioSkin.Cyan, 28);
            add.Name = "spawn_" + kind + "_add";
            _rowWires.Wire(add, BaseButton.SignalName.Pressed,
                new StudioRelay { Handler = () => OnAddSpawn(kind) });
            var addRow = StudioSkin.HBox(8);
            addRow.AddChild(add);
            addRow.AddChild(StudioSkin.Spacer());
            sec.Body.AddChild(addRow);
        }

        private void BuildStatusSection(IntentEntry intent)
        {
            SectionPanel sec = Section("状态附加配置",
                "力量 / 敏捷 / 虚弱 / 力竭 / 脆弱 / 易伤 / 临时得失；层数 1~99");
            StudioModel model = Model;
            List<string> ids = model.StatusIds();
            JNode arr = intent.Node.Get("apply_statuses");
            int count = arr != null && arr.IsArray ? arr.Items.Count : 0;
            for (int i = 0; i < count; i++)
            {
                JNode row = arr.Items[i];
                if (row == null || !row.IsObject) continue;
                var line = StudioSkin.HBox(10);
                int rowIndex = i;

                var status = new OptionButton
                {
                    Name = "status_" + i,
                    CustomMinimumSize = new Vector2(150, 30),
                    FocusMode = FocusModeEnum.None,
                };
                string cur = StrOf(row, "status_id");
                for (int k = 0; k < ids.Count; k++)
                {
                    status.AddItem(model.StatusDisplayName(ids[k]), k);
                    status.SetItemMetadata(k, ids[k]);
                    if (ids[k] == cur) status.Selected = k;
                }
                if (cur.Length > 0 && !ids.Contains(cur))
                {
                    status.AddItem(cur + "（未登记）", ids.Count);
                    status.SetItemMetadata(ids.Count, cur);
                    status.Selected = ids.Count;
                }
                _rowWires.Wire(status, OptionButton.SignalName.ItemSelected,
                    new StudioRelay { LongHandler = idx => OnStatusSelected(rowIndex, idx, status) }, "FireLong");
                line.AddChild(status);

                line.AddChild(StudioSkin.Caption("层数", StudioSkin.Sub));
                var stacks = new SpinBox
                {
                    Name = "status_stacks_" + i,
                    MinValue = 1,
                    MaxValue = 99,
                    Step = 1,
                    Value = ParseOr(StrOf(row, "stacks"), 1),
                    CustomMinimumSize = new Vector2(84, 30),
                    AllowGreater = false,
                    AllowLesser = false,
                };
                _rowWires.Wire(stacks, SpinBox.SignalName.ValueChanged,
                    new StudioRelay { DoubleHandler = v => OnStatusStacksChanged(rowIndex, v) }, "FireDouble");
                line.AddChild(stacks);

                line.AddChild(StudioSkin.Caption("作用对象", StudioSkin.Sub));
                var target = new OptionButton
                {
                    Name = "status_target_" + i,
                    CustomMinimumSize = new Vector2(120, 30),
                    FocusMode = FocusModeEnum.None,
                };
                target.AddItem(StudioZh.StatusTargetOf("enemy_army"), 0);
                target.SetItemMetadata(0, "enemy_army");
                target.AddItem(StudioZh.StatusTargetOf("player_army"), 1);
                target.SetItemMetadata(1, "player_army");
                target.Selected = StrOf(row, "target") == "player_army" ? 1 : 0;
                _rowWires.Wire(target, OptionButton.SignalName.ItemSelected,
                    new StudioRelay { LongHandler = idx => OnStatusTargetSelected(rowIndex, idx, target) }, "FireLong");
                line.AddChild(target);

                line.AddChild(StudioSkin.Caption("持续", StudioSkin.Sub));
                var scope = new OptionButton
                {
                    Name = "status_scope_" + i,
                    CustomMinimumSize = new Vector2(110, 30),
                    FocusMode = FocusModeEnum.None,
                };
                scope.AddItem(StudioZh.StatusScopeOf("this_round"), 0);
                scope.SetItemMetadata(0, "this_round");
                scope.AddItem(StudioZh.StatusScopeOf("next_round"), 1);
                scope.SetItemMetadata(1, "next_round");
                scope.Selected = StrOf(row, "scope") == "next_round" ? 1 : 0;
                _rowWires.Wire(scope, OptionButton.SignalName.ItemSelected,
                    new StudioRelay { LongHandler = idx => OnStatusScopeSelected(rowIndex, idx, scope) }, "FireLong");
                line.AddChild(scope);

                var del = StudioSkin.Button("移除", StudioSkin.Red, 28);
                del.Name = "status_del_" + i;
                _rowWires.Wire(del, BaseButton.SignalName.Pressed,
                    new StudioRelay { Handler = () => OnRemoveStatus(rowIndex) });
                line.AddChild(del);
                line.AddChild(StudioSkin.Spacer());
                sec.Body.AddChild(line);
            }
            if (count == 0) sec.Body.AddChild(StudioSkin.Caption("（这条意图不附加状态）", StudioSkin.Dim));
            var add = StudioSkin.Button("＋ 加一条状态", StudioSkin.Violet, 28);
            add.Name = "status_add";
            _rowWires.Wire(add, BaseButton.SignalName.Pressed,
                new StudioRelay { Handler = OnAddStatus });
            var addRow = StudioSkin.HBox(8);
            addRow.AddChild(add);
            addRow.AddChild(StudioSkin.Spacer());
            sec.Body.AddChild(addRow);
        }

        private void BuildRotationBlock(EnemyEntry enemy, IntentEntry intent)
        {
            SectionPanel sec = Section("轮换设置", "这条意图在池子里的抽取频率与跨轮成长（高级项，改错不会崩，只会难/易）");
            var line = StudioSkin.HBox(16);
            line.AddChild(NumberField("权重", "weight", intent, 0.0, 99.0, 0.1));
            line.AddChild(NumberField("最早出现轮", "min_round", intent, 0.0, 99.0, 1.0));
            line.AddChild(NumberField("冷却轮", "cooldown_rounds", intent, 0.0, 99.0, 1.0));
            line.AddChild(NumberField("每轮成长（人）", "count_bonus_per_round", intent, 0.0, 99.0, 0.5));
            line.AddChild(StudioSkin.Spacer());
            sec.Body.AddChild(line);
        }

        private Control NumberField(string label, string field, IntentEntry intent, double min, double max, double step)
        {
            var box = StudioSkin.VBox(2);
            box.AddChild(StudioSkin.Caption(label, StudioSkin.Sub));
            JNode v = intent.Node.Get(field);
            var spin = new SpinBox
            {
                Name = "rot_" + field,
                MinValue = min,
                MaxValue = max,
                Step = step,
                Value = v == null ? 0.0 : v.AsDouble(0.0),
                CustomMinimumSize = new Vector2(110, 30),
                AllowGreater = false,
                AllowLesser = false,
            };
            string key = field;
            _rowWires.Wire(spin, SpinBox.SignalName.ValueChanged,
                new StudioRelay { DoubleHandler = value => OnRotationChanged(key, value) }, "FireDouble");
            box.AddChild(spin);
            return box;
        }

        // ===================================================================
        // 选择 / 增删 / 排序
        // ===================================================================
        public void SelectEnemy(int index)
        {
            StudioModel model = Model;
            if (model == null || index < 0 || index >= model.EnemyEntries.Count) return;
            _enemyIndex = index;
            _intentIndex = model.EnemyEntries[index].Intents.Count > 0 ? 0 : -1;
            Rebuild();
        }

        public void SelectEnemyById(string id)
        {
            StudioModel model = Model;
            if (model == null) return;
            for (int i = 0; i < model.EnemyEntries.Count; i++)
            {
                if (model.EnemyEntries[i].Id == id) { SelectEnemy(i); return; }
            }
        }

        public void SelectIntent(int index)
        {
            EnemyEntry enemy = CurrentEnemy();
            if (enemy == null || index < 0 || index >= enemy.Intents.Count) return;
            _intentIndex = index;
            Rebuild();
        }

        private EnemyEntry CurrentEnemy() => Model?.EnemyAt(_enemyIndex);

        private void OnEnemyNameSubmitted(string text) => CommitEnemyName(text);

        private void OnEnemyNameFocusExited()
        {
            if (_nameEdit != null) CommitEnemyName(_nameEdit.Text);
        }

        private void CommitEnemyName(string text)
        {
            if (_binding) return;
            EnemyEntry enemy = CurrentEnemy();
            if (enemy == null) return;
            string err = Model.SetEnemyText(enemy.Id, "name", text);
            if (err != null) { _root.SetStatus("拒绝修改：" + err, StudioSkin.Red); return; }
            _root.OnModelEdited();
            _root.SetStatus("已改敌人中文名：" + text + "（未保存）", StudioSkin.Gold);
            RebuildEnemyList(Model);
            RebuildBasic(enemy);
            RebuildIntentList(enemy);
        }

        private void OnEnemyDescChanged()
        {
            if (_binding || _descEdit == null) return;
            EnemyEntry enemy = CurrentEnemy();
            if (enemy == null) return;
            string err = Model.SetEnemyText(enemy.Id, "desc", _descEdit.Text);
            if (err != null) { _root.SetStatus("拒绝修改：" + err, StudioSkin.Red); return; }
            _root.OnModelEdited();
            _root.SetStatus("已改敌人身份说明（未保存）", StudioSkin.Gold);
        }

        private void OnEnemyDefeatSubmitted(string text) => CommitEnemyDefeat(text);

        private void OnEnemyDefeatFocusExited()
        {
            if (_defeatEdit != null) CommitEnemyDefeat(_defeatEdit.Text);
        }

        private void CommitEnemyDefeat(string text)
        {
            if (_binding) return;
            EnemyEntry enemy = CurrentEnemy();
            if (enemy == null) return;
            string err = Model.SetEnemyText(enemy.Id, "defeat", text);
            if (err != null) { _root.SetStatus("拒绝修改：" + err, StudioSkin.Red); return; }
            _root.OnModelEdited();
            _root.SetStatus("已改失败气泡文本：" + text + "（未保存）", StudioSkin.Gold);
        }

        private void OnEnemyHpRangeChanged(double value)
        {
            if (_binding) return;
            EnemyEntry enemy = CurrentEnemy();
            if (enemy == null) return;
            string min = ((int)Math.Round(_hpMinSpin.Value)).ToString(CultureInfo.InvariantCulture);
            string max = ((int)Math.Round(_hpMaxSpin.Value)).ToString(CultureInfo.InvariantCulture);
            string err = Model.SetEnemyHpRange(enemy.Id, min, max);
            if (err != null) { _root.SetStatus("拒绝修改：" + err, StudioSkin.Red); RebuildBasic(enemy); return; }
            _root.OnModelEdited();
            _root.SetStatus("已改「" + Model.EntityText(enemy.NameKey) + "」本体血量 → "
                + enemy.HpMin + "~" + enemy.HpMax + "（未保存）", StudioSkin.Gold);
            RebuildEnemyList(Model);
            RebuildBasic(enemy);
        }

        private void OnCategoryToggled(string category, bool on)
        {
            if (_binding) return;
            EnemyEntry enemy = CurrentEnemy();
            if (enemy == null) return;
            string err = Model.SetIntentCategory(enemy.Id, _intentIndex, category, on);
            if (err != null) { _root.SetStatus("拒绝修改：" + err, StudioSkin.Red); return; }
            _root.OnModelEdited();
            _root.SetStatus("已" + (on ? "打开" : "取消") + "定性图标「" + StudioZh.CategoryOf(category) + "」（未保存）", StudioSkin.Gold);
            RebuildIntentList(enemy);
        }

        private void OnIntentNameSubmitted(string text) => CommitIntentName(text);

        private void OnIntentNameFocusExited()
        {
            if (_intentNameEdit != null) CommitIntentName(_intentNameEdit.Text);
        }

        private void CommitIntentName(string text)
        {
            if (_binding) return;
            EnemyEntry enemy = CurrentEnemy();
            IntentEntry intent = Model?.IntentAt(enemy, _intentIndex);
            if (intent == null) return;
            string err = Model.SetIntentText(enemy.Id, _intentIndex, "name", text);
            if (err != null) { _root.SetStatus("拒绝修改：" + err, StudioSkin.Red); return; }
            _root.OnModelEdited();
            _root.SetStatus("已改意图名称：" + text + "（未保存）", StudioSkin.Gold);
            RebuildIntentList(enemy);
        }

        private void OnBubbleChanged()
        {
            if (_binding || _bubbleEdit == null) return;
            EnemyEntry enemy = CurrentEnemy();
            IntentEntry intent = Model?.IntentAt(enemy, _intentIndex);
            if (intent == null) return;
            string err = Model.SetIntentText(enemy.Id, _intentIndex, "bubble", _bubbleEdit.Text);
            if (err != null) { _root.SetStatus("拒绝修改：" + err, StudioSkin.Red); return; }
            _root.OnModelEdited();
            RefreshBubbleMeters(intent, _bubbleEdit.Text);
            _root.SetStatus("已改气泡台词（未保存）", StudioSkin.Gold);
        }

        private void OnBubbleFocusExited()
        {
            if (_binding || _bubbleEdit == null) return;
            EnemyEntry enemy = CurrentEnemy();
            IntentEntry intent = Model?.IntentAt(enemy, _intentIndex);
            if (intent == null) return;
            string err = Model.SetIntentText(enemy.Id, _intentIndex, "bubble", _bubbleEdit.Text);
            if (err == null) _root.OnModelEdited();
        }

        private void OnActionChanged()
        {
            if (_binding || _actionEdit == null) return;
            EnemyEntry enemy = CurrentEnemy();
            IntentEntry intent = Model?.IntentAt(enemy, _intentIndex);
            if (intent == null) return;
            string err = Model.SetIntentText(enemy.Id, _intentIndex, "action", _actionEdit.Text);
            if (err != null) { _root.SetStatus("拒绝修改：" + err, StudioSkin.Red); return; }
            _root.OnModelEdited();
            RefreshActionPreview(intent);
            _root.SetStatus("已改悬停行动文案（未保存）", StudioSkin.Gold);
        }

        private void InsertVariable(string name)
        {
            if (_actionEdit == null) return;
            _actionEdit.InsertTextAtCaret("{" + name + "}");
            _actionEdit.GrabFocus();
            _root.SetStatus("已插入 {" + name + "}：" + VariableLabel(name), StudioSkin.Cyan);
        }

        private void RefreshBubbleMeters(IntentEntry intent, string text)
        {
            string t = text ?? "";
            int len = t.Replace("\n", "").Length;
            int digits = 0;
            foreach (char c in t) if (c >= '0' && c <= '9') digits++;
            if (_bubbleCount != null)
            {
                _bubbleCount.Text = "字数 " + len + " / 建议 ≤ 24　·　数字 " + digits + " 个"
                    + (digits > 0 ? "（气泡不写数字）" : "");
                _bubbleCount.AddThemeColorOverride("font_color",
                    len > 24 || digits > 0 ? StudioSkin.Gold : StudioSkin.Dim);
            }
            if (_bubbleAdvice != null)
            {
                string advice = Model == null ? "" : Model.IntentBubbleAdvice(intent.Owner == null ? "" : intent.Owner.Id, _intentIndex);
                if (advice.Length == 0 && len > 24) advice = "气泡建议不超过 24 字（现在放不下两行）";
                _bubbleAdvice.Text = advice;
            }
        }

        private void RefreshActionPreview(IntentEntry intent)
        {
            if (_actionPreview == null || Model == null) return;
            PreviewResult p = Model.IntentPreview(intent.Owner == null ? "" : intent.Owner.Id, _intentIndex);
            if (p.Error.Length > 0)
            {
                _actionPreview.Text = "悬停预览：" + p.Error;
                _actionPreview.AddThemeColorOverride("font_color", StudioSkin.Gold);
                return;
            }
            _actionPreview.Text = "悬停预览：" + (p.Text.Length == 0 ? "（空）" : p.Text);
            bool bad = p.Unknown.Count > 0;
            _actionPreview.AddThemeColorOverride("font_color", bad ? StudioSkin.Red : StudioSkin.Cyan);
            _actionPreview.TooltipText = bad
                ? "这些变量取不到值：" + string.Join(", ", p.Unknown.ToArray())
                : (p.Used.Count > 0 ? "用到变量：" + string.Join(", ", p.Used.ToArray()) : "静态文案");
        }

        private void OnAddIntentPressed()
        {
            EnemyEntry enemy = CurrentEnemy();
            if (enemy == null) return;
            int index;
            string err = Model.AddIntent(enemy.Id, out index);
            if (err != null) { _root.SetStatus("新增失败：" + err, StudioSkin.Red); return; }
            _intentIndex = index;
            _root.OnModelEdited();
            Rebuild();
            _root.SetStatus("已在「" + Model.EntityText(enemy.NameKey) + "」的池子里新增一条意图（未保存）", StudioSkin.Green);
        }

        private void OnDeleteIntentPressed()
        {
            EnemyEntry enemy = CurrentEnemy();
            if (enemy == null) return;
            int before = enemy.Intents.Count;
            string err = Model.RemoveIntent(enemy.Id, _intentIndex);
            if (err != null) { _root.SetStatus("拒绝删除：" + err, StudioSkin.Red); return; }
            _intentIndex = Math.Min(_intentIndex, enemy.Intents.Count - 1);
            _root.OnModelEdited();
            Rebuild();
            _root.SetStatus("已删除一条意图（" + before + " → " + enemy.Intents.Count + "，未保存）", StudioSkin.Gold);
        }

        private void OnMoveIntentUpPressed() => MoveIntent(-1);

        private void OnMoveIntentDownPressed() => MoveIntent(1);

        private void MoveIntent(int delta)
        {
            EnemyEntry enemy = CurrentEnemy();
            if (enemy == null) return;
            string err = Model.MoveIntent(enemy.Id, _intentIndex, delta);
            if (err != null) { _root.SetStatus("移动失败：" + err, StudioSkin.Red); return; }
            _intentIndex += delta;
            _root.OnModelEdited();
            Rebuild();
            _root.SetStatus("意图顺序已" + (delta < 0 ? "上移" : "下移") + "（未保存）", StudioSkin.Gold);
        }

        private void OnAddSpawn(string kind)
        {
            EnemyEntry enemy = CurrentEnemy();
            if (enemy == null) return;
            string err = Model.AddIntentSpawn(enemy.Id, _intentIndex, kind);
            if (err != null) { _root.SetStatus("新增失败：" + err, StudioSkin.Red); return; }
            _root.OnModelEdited();
            Rebuild();
            _root.SetStatus("已加一条" + (kind == "towers" ? "立塔" : "出兵") + "载荷（未保存）", StudioSkin.Green);
        }

        private void OnRemoveSpawn(string kind, int row)
        {
            EnemyEntry enemy = CurrentEnemy();
            if (enemy == null) return;
            string err = Model.RemoveIntentSpawn(enemy.Id, _intentIndex, kind, row);
            if (err != null) { _root.SetStatus("删除失败：" + err, StudioSkin.Red); return; }
            _root.OnModelEdited();
            Rebuild();
            _root.SetStatus("已移除一条载荷（未保存）", StudioSkin.Gold);
        }

        private void OnSpawnUnitSelected(string kind, int row, long index, OptionButton opt)
        {
            if (_binding) return;
            string value = opt.GetItemMetadata((int)index).AsString();
            EnemyEntry enemy = CurrentEnemy();
            if (enemy == null) return;
            string err = Model.SetIntentSpawn(enemy.Id, _intentIndex, kind, row, "unit", value);
            if (err != null) { _root.SetStatus("拒绝修改：" + err, StudioSkin.Red); return; }
            _root.OnModelEdited();
            Rebuild();
            _root.SetStatus("已改兵种 → " + Model.UnitName(value) + "（未保存）", StudioSkin.Gold);
        }

        private void OnSpawnCountChanged(string kind, int row, double value)
        {
            if (_binding) return;
            EnemyEntry enemy = CurrentEnemy();
            IntentEntry intent = Model?.IntentAt(enemy, _intentIndex);
            if (enemy == null || intent == null) return;
            string err = Model.SetIntentSpawn(enemy.Id, _intentIndex, kind, row, "count",
                ((int)Math.Round(value)).ToString(CultureInfo.InvariantCulture));
            if (err != null) { _root.SetStatus("拒绝修改：" + err, StudioSkin.Red); return; }
            _root.OnModelEdited();
            RefreshActionPreview(intent);
            RebuildIntentList(enemy);
            _root.SetStatus("已改数量 → " + (int)Math.Round(value) + "（未保存）", StudioSkin.Gold);
        }

        private void OnSpawnStarSelected(string kind, int row, long index)
        {
            if (_binding) return;
            EnemyEntry enemy = CurrentEnemy();
            if (enemy == null) return;
            string star = (index + 1).ToString(CultureInfo.InvariantCulture);
            string err = Model.SetIntentSpawn(enemy.Id, _intentIndex, kind, row, "star", star);
            if (err != null) { _root.SetStatus("拒绝修改：" + err, StudioSkin.Red); return; }
            _root.OnModelEdited();
            RebuildIntentList(enemy);
            _root.SetStatus("已改星级 → ★" + star + "（未保存）", StudioSkin.Gold);
        }

        private void OnAddStatus()
        {
            EnemyEntry enemy = CurrentEnemy();
            if (enemy == null) return;
            string err = Model.AddIntentStatus(enemy.Id, _intentIndex);
            if (err != null) { _root.SetStatus("新增失败：" + err, StudioSkin.Red); return; }
            _root.OnModelEdited();
            Rebuild();
            _root.SetStatus("已加一条状态载荷（未保存）", StudioSkin.Green);
        }

        private void OnRemoveStatus(int row)
        {
            EnemyEntry enemy = CurrentEnemy();
            if (enemy == null) return;
            string err = Model.RemoveIntentStatus(enemy.Id, _intentIndex, row);
            if (err != null) { _root.SetStatus("删除失败：" + err, StudioSkin.Red); return; }
            _root.OnModelEdited();
            Rebuild();
            _root.SetStatus("已移除一条状态载荷（未保存）", StudioSkin.Gold);
        }

        private void OnStatusSelected(int row, long index, OptionButton opt)
        {
            if (_binding) return;
            string value = opt.GetItemMetadata((int)index).AsString();
            EnemyEntry enemy = CurrentEnemy();
            if (enemy == null) return;
            string err = Model.SetIntentStatus(enemy.Id, _intentIndex, row, "status", value);
            if (err != null) { _root.SetStatus("拒绝修改：" + err, StudioSkin.Red); return; }
            _root.OnModelEdited();
            Rebuild();
            _root.SetStatus("已改状态 → " + Model.StatusName(value) + "（未保存）", StudioSkin.Gold);
        }

        private void OnStatusStacksChanged(int row, double value)
        {
            if (_binding) return;
            EnemyEntry enemy = CurrentEnemy();
            IntentEntry intent = Model?.IntentAt(enemy, _intentIndex);
            if (enemy == null || intent == null) return;
            string err = Model.SetIntentStatus(enemy.Id, _intentIndex, row, "stacks",
                ((int)Math.Round(value)).ToString(CultureInfo.InvariantCulture));
            if (err != null) { _root.SetStatus("拒绝修改：" + err, StudioSkin.Red); return; }
            _root.OnModelEdited();
            RefreshActionPreview(intent);
            RebuildIntentList(enemy);
            _root.SetStatus("已改状态层数 → " + (int)Math.Round(value) + "（未保存）", StudioSkin.Gold);
        }

        private void OnStatusTargetSelected(int row, long index, OptionButton opt)
        {
            if (_binding) return;
            string value = opt.GetItemMetadata((int)index).AsString();
            EnemyEntry enemy = CurrentEnemy();
            if (enemy == null) return;
            string err = Model.SetIntentStatus(enemy.Id, _intentIndex, row, "target", value);
            if (err != null) { _root.SetStatus("拒绝修改：" + err, StudioSkin.Red); return; }
            _root.OnModelEdited();
            _root.SetStatus("已改作用对象 → " + StudioZh.StatusTargetOf(value) + "（未保存）", StudioSkin.Gold);
        }

        private void OnStatusScopeSelected(int row, long index, OptionButton opt)
        {
            if (_binding) return;
            string value = opt.GetItemMetadata((int)index).AsString();
            EnemyEntry enemy = CurrentEnemy();
            if (enemy == null) return;
            string err = Model.SetIntentStatus(enemy.Id, _intentIndex, row, "scope", value);
            if (err != null) { _root.SetStatus("拒绝修改：" + err, StudioSkin.Red); return; }
            _root.OnModelEdited();
            _root.SetStatus("已改持续 → " + StudioZh.StatusScopeOf(value) + "（未保存）", StudioSkin.Gold);
        }

        private void OnRotationChanged(string field, double value)
        {
            if (_binding) return;
            EnemyEntry enemy = CurrentEnemy();
            if (enemy == null) return;
            string raw = value.ToString("0.###", CultureInfo.InvariantCulture);
            string err = Model.SetIntentNumber(enemy.Id, _intentIndex, field, raw);
            if (err != null) { _root.SetStatus("拒绝修改：" + err, StudioSkin.Red); return; }
            _root.OnModelEdited();
            _root.SetStatus("已改「" + RotationLabel(field) + "」 → " + raw + "（未保存）", StudioSkin.Gold);
        }

        private static string RotationLabel(string field)
        {
            switch (field)
            {
                case "weight": return "抽取权重";
                case "min_round": return "最早出现轮";
                case "cooldown_rounds": return "冷却轮";
                case "count_bonus_per_round": return "每轮成长";
                default: return field;
            }
        }

        private static double ParseOr(string text, double fallback)
        {
            double v;
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }

        // ===================================================================
        // 自检 / 截图探针
        // ===================================================================
        public int EnemyCount() => _enemyButtons.Count;

        public int IntentCount() => _intentButtons.Count;

        public string CurrentEnemyId() => CurrentEnemy() == null ? "" : CurrentEnemy().Id;

        public string CurrentIntentId()
        {
            IntentEntry it = Model?.IntentAt(CurrentEnemy(), _intentIndex);
            return it == null ? "" : it.Id;
        }

        /// <summary>一行探针：自检 / 截图 expect_state 读它。</summary>
        /// <summary>
        /// 布局探针：防止"表单被挤成一列字"回归。
        /// 判据：表单可视宽度 ≥ 600 且内容高度正常（自动换行的 Label 一旦最小宽度算成 0，
        /// 整块 section 会被撑到上千像素高 —— 2026-12-05 实测踩过）。
        /// </summary>
        public string LayoutProbe()
        {
            if (_formScroll == null || _form == null) return "FAIL form=null";
            float w = _form.Size.X;
            float h = _form.Size.Y;
            float sw = _formScroll.Size.X;
            bool ok = w >= 600f && sw >= 600f && h > 100f && h < 3000f;
            return (ok ? "PASS" : "FAIL") + " formW=" + (int)w + " scrollW=" + (int)sw + " formH=" + (int)h
                + " intentW=" + (int)(_intentList == null ? 0 : _intentList.Size.X);
        }

        public string ProbeText()
        {
            EnemyEntry enemy = CurrentEnemy();
            IntentEntry intent = Model?.IntentAt(enemy, _intentIndex);
            return "enemies=" + EnemyCount()
                + " enemy=" + (enemy == null ? "-" : enemy.Id)
                + " hp=" + (enemy == null ? 0 : enemy.MaxHp)
                + " hp_min=" + (enemy == null ? 0 : enemy.HpMin)
                + " hp_max=" + (enemy == null ? 0 : enemy.HpMax)
                + " intents=" + (enemy == null ? 0 : enemy.Intents.Count)
                + " intent=" + (CurrentIntentId().Length == 0 ? "-" : CurrentIntentId())
                + " intent_name=" + (intent == null || intent.IntentNameKey.Length == 0 ? "-" : intent.IntentNameKey)
                + " form=" + (_form == null ? 0 : _form.GetChildCount())
                + " bubble=" + (_bubbleEdit == null ? "-" : (_bubbleEdit.Editable ? "ok" : "readonly"))
                + " defeat_edit=" + (_defeatEdit == null ? "-" : (_defeatEdit.Editable ? "ok" : "readonly"))
                + " name_edit=" + (_intentNameEdit == null ? "-" : "ok")
                + " action=" + (_actionEdit == null ? "-" : "ok");
        }

        /// <summary>截图 / 自检：把气泡文本框当成真人一样改一次（走同一个 OnBubbleChanged 写回链）。</summary>
        public string ForceBubbleText(string text)
        {
            if (_bubbleEdit == null) return "FAIL 气泡输入框未建出来";
            _bubbleEdit.Text = text ?? "";
            OnBubbleChanged();
            EnemyEntry enemy = CurrentEnemy();
            IntentEntry intent = Model?.IntentAt(enemy, _intentIndex);
            if (intent == null) return "FAIL 没有选中意图";
            string read = Model.EntityText(intent.BubbleKey);
            return (read == (text ?? "") ? "PASS" : "FAIL") + " bubble=" + read;
        }

        /// <summary>截图 / 自检：把失败气泡输入框当成真人一样改一次（复用同一条写回链）。</summary>
        public string ForceDefeatText(string text)
        {
            if (_defeatEdit == null) return "FAIL 失败气泡输入框未建出来";
            _defeatEdit.Text = text ?? "";
            OnEnemyDefeatSubmitted(text ?? "");
            EnemyEntry enemy = CurrentEnemy();
            if (enemy == null) return "FAIL 没有选中敌人";
            string read = Model.EntityText(enemy.DefeatKey);
            return (read == (text ?? "") ? "PASS" : "FAIL") + " defeat=" + read;
        }

        /// <summary>截图 / 自检：把右下意图表单滚到指定比例（0 = 顶部，1 = 底部）。</summary>
        public string ForceFormScroll(double ratio)
        {
            if (_formScroll == null) return "FAIL 意图表单没有滚动容器";
            ScrollBar bar = _formScroll.GetVScrollBar();
            if (bar == null) return "FAIL 没有垂直滚动条";
            bar.Value = bar.MaxValue * Math.Clamp(ratio, 0.0, 1.0);
            return "PASS value=" + (int)bar.Value + " max=" + (int)bar.MaxValue;
        }

        /// <summary>截图 / 自检：通过两个 SpinBox 改血量区间，验证下限 ≤ 上限自动对调。</summary>
        public string ForceHpRange(int min, int max)
        {
            if (_hpMinSpin == null || _hpMaxSpin == null) return "FAIL 血量区间控件未建出来";
            _hpMinSpin.Value = min;
            _hpMaxSpin.Value = max;
            OnEnemyHpRangeChanged(0.0);
            EnemyEntry enemy = CurrentEnemy();
            if (enemy == null) return "FAIL 没有选中敌人";
            bool ok = enemy.HpMin >= 1 && enemy.HpMin <= enemy.HpMax;
            return (ok ? "PASS" : "FAIL") + " hp=" + enemy.HpMin + "~" + enemy.HpMax;
        }

        /// <summary>
        /// 主从页全遍历（自检用）：切敌人 → 切意图 → 勾图标 → 改数量 → 新增/上移/删除意图 → 复原。
        /// 全程只改内存、**不保存**；任何一步抛异常都会变成 FAIL 明细。
        /// </summary>
        public string RunEnemyTraversal()
        {
            var fails = new List<string>();
            int steps = 0;
            Action<string, Action> step = (name, act) =>
            {
                steps++;
                try { act(); }
                catch (Exception ex) { fails.Add(name + " → " + ex.GetType().Name + ": " + ex.Message); }
            };
            StudioModel model = Model;
            if (model == null || model.EnemyEntries.Count == 0)
                return "FAIL 没有敌人数据";

            int enemies = model.EnemyEntries.Count;
            for (int i = 0; i < enemies; i++)
            {
                int index = i;
                step("select enemy " + index, () => SelectEnemy(index));
                EnemyEntry enemy = model.EnemyAt(index);
                if (enemy == null) { fails.Add("enemy " + index + " 拿不到"); continue; }
                if (CurrentEnemyId() != enemy.Id) fails.Add("选中的敌人不是 " + enemy.Id);
                int intents = enemy.Intents.Count;
                for (int k = 0; k < intents; k++)
                {
                    int idx = k;
                    step("select intent " + index + "/" + idx, () => SelectIntent(idx));
                    if (_intentButtons.Count != intents) fails.Add("意图按钮数 " + _intentButtons.Count + " != " + intents);
                    if (_bubbleEdit == null || _actionEdit == null || _intentNameEdit == null)
                        fails.Add("意图表单没建出来（" + enemy.Id + "#" + idx + "）");
                    else if (!_bubbleEdit.Editable) fails.Add("气泡输入框是只读的（" + enemy.Id + "#" + idx + "）");
                    if (_defeatEdit == null || !_defeatEdit.Editable)
                        fails.Add("失败气泡输入框没建出来 / 只读（" + enemy.Id + "）");
                    if (_hpMinSpin == null || _hpMaxSpin == null)
                        fails.Add("血量区间控件没建出来（" + enemy.Id + "）");
                    if (_intentButtons.Count > idx && _intentButtons[idx].GetSignalConnectionList(BaseButton.SignalName.Pressed).Count != 1)
                        fails.Add("意图按钮 pressed 连接数异常（" + idx + "）");
                }
                if (_enemyButtons.Count != enemies) fails.Add("敌人按钮数 " + _enemyButtons.Count + " != " + enemies);
                if (index < _enemyButtons.Count
                    && _enemyButtons[index].GetSignalConnectionList(BaseButton.SignalName.Pressed).Count != 1)
                    fails.Add("敌人按钮 pressed 连接数异常（" + index + "）");
            }

            // 增删排序必须真的作用在数据上，并且能原样复原（不保存，纯内存）。
            // 注意：AddIntent/MoveIntent 会 RebuildEnemies 重建强类型对象，
            // 所以每一步都必须**按 id 重新取**，抱着旧引用只会读到"没变"的假象。
            step("select first enemy", () => SelectEnemy(0));
            EnemyEntry first = CurrentEnemy();
            string firstId = first == null ? "" : first.Id;
            if (first == null)
            {
                fails.Add("第一名敌人拿不到");
            }
            else
            {
                int before = first.Intents.Count;
                int created = -1;
                step("add intent", () =>
                {
                    string err = model.AddIntent(firstId, out created);
                    if (err != null) { fails.Add("新增意图失败：" + err); return; }
                    _intentIndex = created;
                    Rebuild();
                });
                step("added count", () =>
                {
                    EnemyEntry now = model.EnemyById(firstId);
                    int n = now == null ? -1 : now.Intents.Count;
                    if (n != before + 1) fails.Add("新增后意图数 " + n + " != " + (before + 1));
                });
                step("move up", () =>
                {
                    if (created > 0)
                    {
                        string err = model.MoveIntent(firstId, created, -1);
                        if (err != null) fails.Add("上移失败：" + err);
                        _intentIndex = created - 1;
                        Rebuild();
                    }
                });
                step("delete created", () =>
                {
                    EnemyEntry now = model.EnemyById(firstId);
                    IntentEntry pick = model.IntentAt(now, _intentIndex);
                    if (now == null || pick == null)
                    {
                        fails.Add("删除前找不到目标意图");
                        return;
                    }
                    int at = IndexOfIntent(now, pick.Id);
                    string err = model.RemoveIntent(firstId, at);
                    if (err != null) fails.Add("删除失败：" + err);
                    _intentIndex = 0;
                    Rebuild();
                });
                step("restored count", () =>
                {
                    EnemyEntry now = model.EnemyById(firstId);
                    int n = now == null ? -1 : now.Intents.Count;
                    if (n != before) fails.Add("复原后意图数 " + n + " != " + before);
                });
            }
            // BATON_10：真实 UI 路径 —— 像输入法一样改气泡文本，再恢复
            step("bubble edit path", () =>
            {
                EnemyEntry e0 = CurrentEnemy();
                IntentEntry it0 = Model?.IntentAt(e0, _intentIndex);
                if (it0 == null || _bubbleEdit == null)
                {
                    fails.Add("气泡输入框不可用");
                    return;
                }
                string original = Model.EntityText(it0.BubbleKey);
                string probe = ForceBubbleText("输入框写回测试");
                if (!probe.StartsWith("PASS", StringComparison.Ordinal)) fails.Add("气泡输入框写回失败：" + probe);
                ForceBubbleText(original);
            });
            // BATON_14：失败气泡真实 UI 路径 —— 写回 → 读回 → 恢复
            step("defeat edit path", () =>
            {
                EnemyEntry e0 = CurrentEnemy();
                if (e0 == null || _defeatEdit == null)
                {
                    fails.Add("失败气泡输入框不可用");
                    return;
                }
                string original = Model.EntityText(e0.DefeatKey);
                string probe = ForceDefeatText("失败台词写回测试");
                if (!probe.StartsWith("PASS", StringComparison.Ordinal)) fails.Add("失败气泡写回失败：" + probe);
                ForceDefeatText(original);
            });
            // 复原选择态，别让截图/后续检查停在临时状态
            step("final select", () => SelectEnemy(0));
            string head = fails.Count == 0 ? "PASS" : "FAIL";
            string detail = fails.Count == 0 ? "" : " " + string.Join(" | ", fails);
            EnemyEntry cur = CurrentEnemy();
            return head + " steps=" + steps + " enemies=" + enemies + " intents=" + IntentCount()
                + " hp=" + (cur == null ? 0 : cur.HpMin) + "~" + (cur == null ? 0 : cur.HpMax)
                + " sts=" + (model == null ? 0 : model.StsStatusIds().Count)
                + " wires=" + (_wires.Count + _rowWires.Count) + detail;
        }

        private static int IndexOfIntent(EnemyEntry enemy, string intentId)
        {
            for (int i = 0; i < enemy.Intents.Count; i++)
                if (enemy.Intents[i].Id == intentId) return i;
            return -1;
        }

        private TextEdit _descEdit;
    }
}
#endif
