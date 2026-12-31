#if TOOLS
using System;
using System.Collections.Generic;
using Godot;
using WarIsland.Model;

namespace WarIsland.EditorStudio
{
    /// <summary>
    /// 数据工作台 · 「对战实验室」页（BATON_07A）。
    /// 只做三件事：收集隔离配置、转发正式 Model 命令/运行器、展示公开状态与追踪。
    /// 不写任何战斗/规划公式；不改正式 Content 数据；不读写正式存档。
    /// </summary>
    public partial class StudioBattleLabView : Control
    {
        private const string DataDir = "res://Content/data/";

        private StudioRoot _root;
        private readonly StudioWires _wires = new StudioWires();

        private BattleLabWorld _world;
        private BattleLabSession _session;
        private List<LabCommand> _legal = new List<LabCommand>();
        private Dictionary<string, object> _lastReport;
        private readonly List<LabArmyConfig> _army = new List<LabArmyConfig>();
        private readonly List<LabStatusConfig> _statuses = new List<LabStatusConfig>();

        private OptionButton _encounterOpt;
        private OptionButton _roundOpt;
        private LineEdit _seedEdit;
        private OptionButton _modeOpt;
        private OptionButton _profileOpt;
        private readonly List<OptionButton> _cellBuildingOpts = new List<OptionButton>();
        private readonly List<OptionButton> _cellStarOpts = new List<OptionButton>();
        private OptionButton _armyUnitOpt;
        private SpinBox _armyCountSpin;
        private OptionButton _armyStarOpt;
        private Label _armyLabel;
        private OptionButton _statusOpt;
        private SpinBox _statusStacksSpin;
        private Label _statusesLabel;
        private OptionButton _legalOpt;
        private TextEdit _stateText;
        private TextEdit _traceText;
        private TextEdit _compareText;
        private TextEdit _reasonText;
        private Label _statusLabel;
        private bool _built;

        public void Setup(StudioRoot root)
        {
            _root = root;
        }

        public override void _Ready()
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill;
            SizeFlagsVertical = SizeFlags.ExpandFill;
            BuildUi();
        }

        public override void _ExitTree()
        {
            _wires.UnwireAll();
            base._ExitTree();
        }

        private void WireBtn(Button btn, Callable call)
        {
            _wires.Wire(btn, BaseButton.SignalName.Pressed, call);
        }

        private void BuildUi()
        {
            if (_built) return;
            _built = true;
            var bg = new ColorRect { Color = StudioSkin.Bg };
            bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            bg.MouseFilter = MouseFilterEnum.Ignore;
            AddChild(bg);

            var margin = StudioSkin.Margin(new HBoxContainer(), 14, 10, 14, 10);
            margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            AddChild(margin);
            var split = margin.GetChild(0) as HBoxContainer;
            if (split != null)
            {
                split.AddThemeConstantOverride("separation", 12);
                split.AddChild(BuildLeft());
                split.AddChild(BuildRight());
            }
        }

        private Control BuildLeft()
        {
            var scroll = new ScrollContainer
            {
                CustomMinimumSize = new Vector2(680, 0),
                SizeFlagsHorizontal = SizeFlags.Fill,
                SizeFlagsVertical = SizeFlags.ExpandFill,
            };
            var box = StudioSkin.VBox(8);
            box.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            scroll.AddChild(box);

            box.AddChild(StudioSkin.Label("对战实验室（隔离会话 · 复用正式规则内核）", StudioSkin.FontTitle, StudioSkin.Text));
            box.AddChild(StudioSkin.Caption("配置绕过只发生在配置阶段：开战后 CP/行动/建筑牌/卡牌/战斗/分伤/奖励全按正式规则", StudioSkin.Dim));

            var row1 = StudioSkin.HBox(8);
            _encounterOpt = new OptionButton { Name = "lab_encounter", CustomMinimumSize = new Vector2(220, 32) };
            row1.AddChild(_encounterOpt);
            _roundOpt = new OptionButton { Name = "lab_start_round", CustomMinimumSize = new Vector2(110, 32) };
            row1.AddChild(_roundOpt);
            _seedEdit = new LineEdit { Name = "lab_seed", PlaceholderText = "种子（整数）", Text = "20261228", CustomMinimumSize = new Vector2(130, 32) };
            row1.AddChild(_seedEdit);
            box.AddChild(row1);

            var row2 = StudioSkin.HBox(8);
            row2.AddChild(StudioSkin.Label("发射模式", StudioSkin.FontSmall, StudioSkin.Sub));
            _modeOpt = new OptionButton { Name = "lab_mode", CustomMinimumSize = new Vector2(200, 32) };
            _modeOpt.AddItem("观战（正式逐帧）");
            _modeOpt.AddItem("跳过战斗（正式快进）");
            _modeOpt.AddItem("仅结算（正式结果）");
            _modeOpt.Selected = 2;
            row2.AddChild(_modeOpt);
            row2.AddChild(StudioSkin.Label("行为档案", StudioSkin.FontSmall, StudioSkin.Sub));
            _profileOpt = new OptionButton { Name = "lab_profile", CustomMinimumSize = new Vector2(170, 32) };
            _profileOpt.AddItem("手动配置");
            foreach (string pname in BattleLabProfiles.AllNames)
                _profileOpt.AddItem(BattleLabProfiles.DisplayName(pname));
            _profileOpt.Selected = 0;
            row2.AddChild(_profileOpt);
            box.AddChild(row2);

            box.AddChild(StudioSkin.Caption("玩家侧 · 正式九格营地与测试军队（配置不扣 CP；仅第 1 轮作为测试初态注入）", StudioSkin.Sub));
            var grid = new GridContainer { Columns = 3 };
            grid.AddThemeConstantOverride("h_separation", 8);
            grid.AddThemeConstantOverride("v_separation", 4);
            for (int i = 0; i < Grid9Topology.Cells.Length; i++)
            {
                Grid9Cell cell = Grid9Topology.Cells[i];
                var cellRow = StudioSkin.HBox(4);
                var cellLbl = StudioSkin.Label(cell.Id, StudioSkin.FontSmall, StudioSkin.Gold);
                cellLbl.CustomMinimumSize = new Vector2(24, 0);
                cellRow.AddChild(cellLbl);
                var bOpt = new OptionButton { CustomMinimumSize = new Vector2(128, 30) };
                bOpt.AddItem("空地");
                _cellBuildingOpts.Add(bOpt);
                cellRow.AddChild(bOpt);
                var sOpt = new OptionButton { CustomMinimumSize = new Vector2(74, 30) };
                sOpt.AddItem("1 星");
                sOpt.AddItem("2 星");
                sOpt.AddItem("3 星");
                _cellStarOpts.Add(sOpt);
                cellRow.AddChild(sOpt);
                grid.AddChild(cellRow);
            }
            box.AddChild(grid);

            var armyRow = StudioSkin.HBox(6);
            _armyUnitOpt = new OptionButton { Name = "lab_army_unit", CustomMinimumSize = new Vector2(150, 30) };
            armyRow.AddChild(_armyUnitOpt);
            _armyCountSpin = new SpinBox { MinValue = 1, MaxValue = 60, Value = 4, CustomMinimumSize = new Vector2(74, 30) };
            armyRow.AddChild(_armyCountSpin);
            _armyStarOpt = new OptionButton { CustomMinimumSize = new Vector2(72, 30) };
            _armyStarOpt.AddItem("1 星");
            _armyStarOpt.AddItem("2 星");
            _armyStarOpt.AddItem("3 星");
            armyRow.AddChild(_armyStarOpt);
            var addArmy = StudioSkin.Button("添加兵种", StudioSkin.Cyan, 30);
            WireBtn(addArmy, new Callable(this, MethodName.OnAddArmyPressed));
            armyRow.AddChild(addArmy);
            var clearArmy = StudioSkin.Button("清空军队", StudioSkin.Sub, 30);
            WireBtn(clearArmy, new Callable(this, MethodName.OnClearArmyPressed));
            armyRow.AddChild(clearArmy);
            box.AddChild(armyRow);
            _armyLabel = StudioSkin.Label("当前测试军队：无", StudioSkin.FontSmall, StudioSkin.Dim);
            box.AddChild(_armyLabel);

            var stRow = StudioSkin.HBox(6);
            _statusOpt = new OptionButton { Name = "lab_status", CustomMinimumSize = new Vector2(170, 30) };
            _statusOpt.AddItem("无");
            stRow.AddChild(_statusOpt);
            _statusStacksSpin = new SpinBox { MinValue = 1, MaxValue = 99, Value = 1, CustomMinimumSize = new Vector2(74, 30) };
            stRow.AddChild(_statusStacksSpin);
            var addStatus = StudioSkin.Button("添加状态", StudioSkin.Cyan, 30);
            WireBtn(addStatus, new Callable(this, MethodName.OnAddStatusPressed));
            stRow.AddChild(addStatus);
            var clearStatus = StudioSkin.Button("清空状态", StudioSkin.Sub, 30);
            WireBtn(clearStatus, new Callable(this, MethodName.OnClearStatusPressed));
            stRow.AddChild(clearStatus);
            box.AddChild(stRow);
            _statusesLabel = StudioSkin.Label("当前测试状态：无", StudioSkin.FontSmall, StudioSkin.Dim);
            box.AddChild(_statusesLabel);

            var actions = StudioSkin.HBox(8);
            var apply = StudioSkin.PrimaryButton("应用配置并重置实验室", StudioSkin.Gold);
            apply.Name = "lab_btn_apply";
            WireBtn(apply, new Callable(this, MethodName.OnApplyPressed));
            actions.AddChild(apply);
            var replay = StudioSkin.Button("重放同种子", StudioSkin.Cyan, 34);
            WireBtn(replay, new Callable(this, MethodName.OnReplayPressed));
            actions.AddChild(replay);
            var reset = StudioSkin.Button("重置实验室", StudioSkin.Sub, 34);
            WireBtn(reset, new Callable(this, MethodName.OnResetPressed));
            actions.AddChild(reset);
            box.AddChild(actions);

            var actions2 = StudioSkin.HBox(8);
            var auto = StudioSkin.PrimaryButton("按所选档案自动演练一局", StudioSkin.Green);
            WireBtn(auto, new Callable(this, MethodName.OnAutoPressed));
            actions2.AddChild(auto);
            var cmp = StudioSkin.Button("对比四档案摘要", StudioSkin.Violet, 34);
            WireBtn(cmp, new Callable(this, MethodName.OnComparePressed));
            actions2.AddChild(cmp);
            box.AddChild(actions2);

            var actions3 = StudioSkin.HBox(8);
            var expH = StudioSkin.Button("导出人读追踪", StudioSkin.Sub, 32);
            WireBtn(expH, new Callable(this, MethodName.OnExportHumanPressed));
            actions3.AddChild(expH);
            var expJ = StudioSkin.Button("导出机器追踪", StudioSkin.Sub, 32);
            WireBtn(expJ, new Callable(this, MethodName.OnExportJsonPressed));
            actions3.AddChild(expJ);
            box.AddChild(actions3);

            _statusLabel = StudioSkin.Caption("尚未创建隔离会话", StudioSkin.Dim);
            box.AddChild(_statusLabel);

            var cmdRow = StudioSkin.HBox(6);
            cmdRow.AddChild(StudioSkin.Label("合法命令", StudioSkin.FontSmall, StudioSkin.Sub));
            _legalOpt = new OptionButton { Name = "lab_legal", SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(260, 30) };
            cmdRow.AddChild(_legalOpt);
            var exec = StudioSkin.Button("执行所选命令", StudioSkin.Gold, 30);
            WireBtn(exec, new Callable(this, MethodName.OnExecPressed));
            cmdRow.AddChild(exec);
            var endBtn = StudioSkin.Button("结束规划并结算", StudioSkin.Gold, 30);
            WireBtn(endBtn, new Callable(this, MethodName.OnEndPlanningPressed));
            cmdRow.AddChild(endBtn);
            box.AddChild(cmdRow);
            return scroll;
        }

        private Control BuildRight()
        {
            var right = StudioSkin.VBox(6);
            right.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            right.SizeFlagsVertical = SizeFlags.ExpandFill;

            right.AddChild(StudioSkin.Caption("公开状态（仅玩家可见信息）", StudioSkin.Sub));
            _stateText = NewReadOnlyEdit("lab_state_text", 210);
            right.AddChild(_stateText);

            right.AddChild(StudioSkin.Caption("动作 / 理由追踪", StudioSkin.Sub));
            _traceText = NewReadOnlyEdit("lab_trace_text", 170);
            right.AddChild(_traceText);

            right.AddChild(StudioSkin.Caption("失败原因与诊断", StudioSkin.Sub));
            _reasonText = NewReadOnlyEdit("lab_reason_text", 70);
            right.AddChild(_reasonText);

            right.AddChild(StudioSkin.Caption("档案摘要对比", StudioSkin.Sub));
            _compareText = NewReadOnlyEdit("lab_compare_text", 130);
            right.AddChild(_compareText);
            return right;
        }

        private static TextEdit NewReadOnlyEdit(string name, int height)
        {
            var e = new TextEdit
            {
                Name = name,
                Editable = false,
                CustomMinimumSize = new Vector2(0, height),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                WrapMode = TextEdit.LineWrappingMode.None,
            };
            e.AddThemeFontSizeOverride("font_size", StudioSkin.FontSmall);
            return e;
        }

        // =================================================================
        // 数据装载
        // =================================================================
        private static Dictionary<string, object> LoadJson(string fileName)
        {
            string text = Godot.FileAccess.GetFileAsString(DataDir + fileName);
            Variant parsed = Json.ParseString(text);
            if (parsed.VariantType != Variant.Type.Dictionary) return new Dictionary<string, object>(StringComparer.Ordinal);
            return ToPlain(parsed) as Dictionary<string, object> ?? new Dictionary<string, object>(StringComparer.Ordinal);
        }

        private static object ToPlain(Variant v)
        {
            switch (v.VariantType)
            {
                case Variant.Type.Dictionary:
                {
                    var d = new Dictionary<string, object>(StringComparer.Ordinal);
                    foreach (var k in v.AsGodotDictionary().Keys)
                        d[k.ToString()] = ToPlain(v.AsGodotDictionary()[k]);
                    return d;
                }
                case Variant.Type.Array:
                {
                    var arr = v.AsGodotArray();
                    var l = new List<object>(arr.Count);
                    for (int i = 0; i < arr.Count; i++) l.Add(ToPlain(arr[i]));
                    return l;
                }
                case Variant.Type.String:
                case Variant.Type.StringName:
                case Variant.Type.NodePath:
                    return v.ToString();
                case Variant.Type.Int:
                    return v.AsInt64();
                case Variant.Type.Float:
                    return v.AsDouble();
                case Variant.Type.Bool:
                    return v.AsBool();
                case Variant.Type.Nil:
                    return null;
                default:
                    return v.ToString();
            }
        }

        private static Dictionary<string, string> LoadTexts()
        {
            var outDict = new Dictionary<string, string>(StringComparer.Ordinal);
            var f = Godot.FileAccess.Open("res://Content/i18n/ui.csv", Godot.FileAccess.ModeFlags.Read);
            if (f == null) return outDict;
            f.GetCsvLine();
            while (!f.EofReached())
            {
                string[] row = f.GetCsvLine();
                if (row.Length >= 2 && !string.IsNullOrEmpty(row[0])) outDict[row[0]] = row[1];
            }
            f.Close();
            return outDict;
        }

        private bool EnsureWorld()
        {
            if (_world != null) return true;
            var errors = new List<string>();
            _world = BattleLabWorld.Load(
                LoadJson("units.json"), LoadJson("combat.json"), LoadJson("planning.json"),
                LoadJson("levels.json"), LoadJson("map_shells.json"), LoadJson("player_layouts.json"),
                LoadJson("enemy_encounters.json"), LoadJson("battle.json"), LoadJson("status_effects.json"),
                LoadJson("enemies.json"), LoadTexts(), errors);
            PopulateOptions();
            return _world.LoadErrors.Count == 0;
        }

        private void PopulateOptions()
        {
            _encounterOpt.Clear();
            foreach (BattleLabEncounterInfo e in _world.Encounters)
                _encounterOpt.AddItem(e.DisplayName);
            if (_encounterOpt.ItemCount == 0) _encounterOpt.AddItem("无可用遭遇");
            _encounterOpt.Selected = 0;

            _roundOpt.Clear();
            for (int i = 1; i <= CampaignRun.MaxRounds; i++) _roundOpt.AddItem("第 " + i + " 轮");
            _roundOpt.Selected = 0;

            for (int i = 0; i < _cellBuildingOpts.Count; i++)
            {
                OptionButton opt = _cellBuildingOpts[i];
                opt.Clear();
                opt.AddItem("空地");
                foreach (BattleLabBuildingOption b in _world.BuildableBuildings) opt.AddItem(b.DisplayName);
                opt.Selected = 0;
            }
            _armyUnitOpt.Clear();
            foreach (BattleLabUnitOption u in _world.PlayerUnits) _armyUnitOpt.AddItem(u.DisplayName);
            if (_armyUnitOpt.ItemCount == 0) _armyUnitOpt.AddItem("无可用兵种");
            _armyUnitOpt.Selected = 0;
            _statusOpt.Clear();
            _statusOpt.AddItem("无");
            foreach (BattleLabStatusOption s in _world.StatusOptions) _statusOpt.AddItem(s.DisplayName);
            _statusOpt.Selected = 0;
        }

        private BattleLabEncounterInfo SelectedEncounter()
        {
            int idx = _encounterOpt.Selected;
            if (_world == null || idx < 0 || idx >= _world.Encounters.Count) return null;
            return _world.Encounters[idx];
        }

        private BattleLabConfig BuildConfig(string profileName)
        {
            var cfg = new BattleLabConfig
            {
                Encounter = SelectedEncounter() != null ? SelectedEncounter().Code : "W01",
                StartRound = Math.Clamp(_roundOpt.Selected + 1, 1, CampaignRun.MaxRounds),
                Seed = ParseSeed(),
                Mode = ModeOfIndex(_modeOpt.Selected),
                Profile = profileName ?? "",
            };
            for (int i = 0; i < _cellBuildingOpts.Count; i++)
            {
                int bi = _cellBuildingOpts[i].Selected;
                if (bi <= 0) continue;
                int buildIdx = bi - 1;
                if (buildIdx < 0 || buildIdx >= _world.BuildableBuildings.Count) continue;
                cfg.Buildings.Add(new LabBuildingConfig
                {
                    Tile = Grid9Topology.Cells[i].Tile,
                    BuildingId = _world.BuildableBuildings[buildIdx].Id,
                    Star = Math.Clamp(_cellStarOpts[i].Selected + 1, 1, 3),
                });
            }
            foreach (LabArmyConfig a in _army) cfg.Army.Add(a.Clone());
            foreach (LabStatusConfig s in _statuses) cfg.Statuses.Add(s.Clone());
            return cfg;
        }

        private static string ModeOfIndex(int index)
        {
            if (index == 0) return BattleLabModes.Watch1X;
            if (index == 1) return BattleLabModes.SkipBattle;
            return BattleLabModes.ResolveOnly;
        }

        private string SelectedProfile()
        {
            int idx = _profileOpt.Selected;
            if (idx <= 0 || idx > BattleLabProfiles.AllNames.Length) return "";
            return BattleLabProfiles.AllNames[idx - 1];
        }

        private int ParseSeed()
        {
            if (int.TryParse((_seedEdit.Text ?? "").Trim(), out int seed)) return seed;
            return 20261228;
        }

        // =================================================================
        // 按钮回调（具名方法）
        // =================================================================
        private void OnAddArmyPressed()
        {
            if (!EnsureWorld()) return;
            int idx = _armyUnitOpt.Selected;
            if (idx < 0 || idx >= _world.PlayerUnits.Count) return;
            _army.Add(new LabArmyConfig
            {
                UnitId = _world.PlayerUnits[idx].Id,
                Count = Math.Max(1, (int)_armyCountSpin.Value),
                Star = Math.Clamp(_armyStarOpt.Selected + 1, 1, 3),
            });
            RefreshConfigLabels();
            SetStatus("已添加测试兵种", StudioSkin.Green);
        }

        private void OnClearArmyPressed()
        {
            _army.Clear();
            RefreshConfigLabels();
            SetStatus("已清空测试军队", StudioSkin.Dim);
        }

        private void OnAddStatusPressed()
        {
            if (!EnsureWorld()) return;
            int idx = _statusOpt.Selected;
            if (idx <= 0 || idx - 1 >= _world.StatusOptions.Count) return;
            _statuses.Add(new LabStatusConfig
            {
                StatusId = _world.StatusOptions[idx - 1].Id,
                Stacks = Math.Max(1, (int)_statusStacksSpin.Value),
            });
            RefreshConfigLabels();
            SetStatus("已添加测试状态", StudioSkin.Green);
        }

        private void OnClearStatusPressed()
        {
            _statuses.Clear();
            RefreshConfigLabels();
            SetStatus("已清空测试状态", StudioSkin.Dim);
        }

        private void RefreshConfigLabels()
        {
            if (_armyLabel != null)
            {
                if (_army.Count == 0) _armyLabel.Text = "当前测试军队：无";
                else
                {
                    var parts = new List<string>();
                    foreach (LabArmyConfig a in _army)
                    {
                        string nm = a.UnitId;
                        if (_world != null && _world.Units.Get(a.UnitId) != null) nm = _world.Units.Get(a.UnitId).DisplayName;
                        parts.Add(nm + "×" + a.Count + "（" + a.Star + " 星）");
                    }
                    _armyLabel.Text = "当前测试军队：" + string.Join("、", parts);
                }
            }
            if (_statusesLabel != null)
            {
                if (_statuses.Count == 0) _statusesLabel.Text = "当前测试状态：无";
                else
                {
                    var parts = new List<string>();
                    foreach (LabStatusConfig s in _statuses)
                    {
                        string nm = s.StatusId;
                        if (_world != null)
                        {
                            foreach (BattleLabStatusOption o in _world.StatusOptions)
                                if (o.Id == s.StatusId) { nm = o.DisplayName; break; }
                        }
                        parts.Add(nm + "×" + s.Stacks);
                    }
                    _statusesLabel.Text = "当前测试状态：" + string.Join("、", parts);
                }
            }
        }

        private void OnApplyPressed()
        {
            ApplySession(SelectedProfile());
        }

        private void OnReplayPressed()
        {
            ApplySession(SelectedProfile());
            SetStatus("已按同种子重建会话", StudioSkin.Cyan);
        }

        private void OnResetPressed()
        {
            _session = null;
            _legal = new List<LabCommand>();
            _lastReport = null;
            _legalOpt.Clear();
            _stateText.Text = "";
            _traceText.Text = "";
            _reasonText.Text = "";
            _compareText.Text = "";
            SetStatus("实验室已重置", StudioSkin.Dim);
        }

        private void ApplySession(string profileName)
        {
            if (!EnsureWorld())
            {
                _stateText.Text = "正式数据装载失败，无法创建实验室会话。";
                SetStatus("正式数据装载失败", StudioSkin.Red);
                return;
            }
            BattleLabConfig cfg = BuildConfig(profileName);
            if (!BattleLabSession.TryCreate(_world, cfg, out BattleLabSession s, out List<string> errors))
            {
                _session = null;
                _legal = new List<LabCommand>();
                _legalOpt.Clear();
                _stateText.Text = "配置被拒绝：\n" + string.Join("\n", errors);
                _traceText.Text = "";
                _reasonText.Text = "";
                SetStatus("配置被拒绝，详见右侧状态区", StudioSkin.Red);
                return;
            }
            _session = s;
            _lastReport = null;
            _traceText.Text = "";
            _reasonText.Text = "";
            SetStatus("已创建隔离会话", StudioSkin.Green);
            RefreshFromSession();
        }

        private void OnExecPressed()
        {
            if (_session == null)
            {
                SetStatus("请先应用配置创建会话", StudioSkin.Red);
                return;
            }
            int idx = _legalOpt.Selected;
            if (idx < 0 || idx >= _legal.Count) return;
            var res = _session.Execute(_legal[idx]);
            bool ok = res.TryGetValue("accepted", out object o) && o is bool b && b;
            SetStatus(ok ? "命令已执行" : "命令被正式规则拒绝", ok ? StudioSkin.Green : StudioSkin.Red);
            RefreshFromSession();
        }

        private void OnEndPlanningPressed()
        {
            if (_session == null)
            {
                SetStatus("请先应用配置创建会话", StudioSkin.Red);
                return;
            }
            foreach (LabCommand c in _legal)
            {
                if (c.Kind == LabCommandKinds.EndPlanning)
                {
                    var res = _session.Execute(c);
                    bool ok = res.TryGetValue("accepted", out object o) && o is bool b && b;
                    SetStatus(ok ? "已结束规划并结算" : "无法结束规划", ok ? StudioSkin.Green : StudioSkin.Red);
                    RefreshFromSession();
                    return;
                }
            }
            SetStatus("当前没有可用的结束规划命令", StudioSkin.Red);
        }

        private void OnAutoPressed()
        {
            if (!EnsureWorld()) return;
            string profileName = SelectedProfile();
            if (string.IsNullOrEmpty(profileName))
            {
                SetStatus("请先在行为档案里选择一个档案", StudioSkin.Red);
                return;
            }
            BattleLabConfig cfg = BuildConfig(profileName);
            string cmd = "workbench-lab --profile=" + profileName + " --encounter=" + cfg.Encounter + " --seed=" + cfg.Seed;
            Dictionary<string, object> report = PlaytestRunner.Run(_world, profileName, new List<string> { cfg.Encounter },
                1, cfg.Seed, cmd, "workbench", "workbench-live", cfg);
            _lastReport = report;
            ShowReport(report, false);
            SetStatus("已按所选档案完成一局演练", StudioSkin.Green);
        }

        private void OnComparePressed()
        {
            if (!EnsureWorld()) return;
            BattleLabEncounterInfo enc = SelectedEncounter();
            if (enc == null) { SetStatus("没有可选遭遇", StudioSkin.Red); return; }
            BattleLabConfig cfg = BuildConfig("");
            cfg.Mode = BattleLabModes.ResolveOnly;
            Dictionary<string, object> report = PlaytestRunner.Run(_world, PlaytestRunner.AllProfiles,
                new List<string> { enc.Code }, 2, ParseSeed(), "workbench-lab --profile=all", "workbench", "workbench-live", cfg);
            _lastReport = report;
            ShowComparison(report);
            SetStatus("已生成四档案摘要对比", StudioSkin.Green);
        }

        private void OnExportHumanPressed()
        {
            try
            {
                string path = ExportDir() + "ui_human_" + Time.GetDatetimeStringFromSystem().Replace(":", "").Replace("-", "").Replace(" ", "_").Replace(".", "") + ".md";
                string text = BuildHumanExport();
                var f = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Write);
                if (f != null) { f.StoreString(text); f.Close(); }
                SetStatus("已导出人读追踪", StudioSkin.Green);
            }
            catch (Exception)
            {
                SetStatus("导出失败", StudioSkin.Red);
            }
        }

        private void OnExportJsonPressed()
        {
            try
            {
                string path = ExportDir() + "ui_raw_" + Time.GetDatetimeStringFromSystem().Replace(":", "").Replace("-", "").Replace(" ", "_").Replace(".", "") + ".json";
                object payload;
                if (_lastReport != null)
                {
                    payload = _lastReport;
                }
                else if (_session != null)
                {
                    var d = new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        { "schema_version", PlaytestRunner.SchemaVersion },
                        { "mode", _session.Mode },
                        { "encounter", _session.Encounter.Code },
                        { "seed", _session.Seed },
                        { "state", BattleLabJson.StateToDict(_session.State()) },
                        { "trace", _session.Trace },
                        { "events", _session.Events },
                    };
                    payload = d;
                }
                else
                {
                    SetStatus("没有可导出的会话或报告", StudioSkin.Red);
                    return;
                }
                string json = Json.Stringify(ToGodot(payload));
                var f = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Write);
                if (f != null) { f.StoreString(json); f.Close(); }
                SetStatus("已导出机器追踪", StudioSkin.Green);
            }
            catch (Exception)
            {
                SetStatus("导出失败", StudioSkin.Red);
            }
        }

        private static string ExportDir()
        {
            string abs = ProjectSettings.GlobalizePath("res://.artifacts/07a/");
            DirAccess.MakeDirRecursiveAbsolute(abs);
            return abs;
        }

        private void SetStatus(string text, Color color)
        {
            if (_statusLabel == null) return;
            _statusLabel.Text = text;
            _statusLabel.AddThemeColorOverride("font_color", color);
        }

        // =================================================================
        // 显示
        // =================================================================
        private void RefreshFromSession()
        {
            if (_session == null) return;
            PublicState s = _session.State();
            _legal = _session.LegalCommands(s);
            _legalOpt.Clear();
            foreach (LabCommand c in _legal) _legalOpt.AddItem(c.Label);
            if (_legalOpt.ItemCount > 0) _legalOpt.Selected = 0;
            _stateText.Text = FormatState(s);
            _traceText.Text = FormatSessionTrace(_session);
            _reasonText.Text = s.Outcome.Length > 0
                ? ("结果：" + s.Outcome + (s.DefeatRecord.Length > 0 ? "\n" + s.DefeatRecord : ""))
                : "尚未结算";
        }

        private static string FormatState(PublicState s)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("遭遇 ").Append(s.DisplayName).Append("（").Append(s.EncounterCode).Append("） · 第 ").Append(s.RoundNumber).Append(" 轮\n");
            sb.Append("阶段 ").Append(s.Phase).Append(" · 结果 ").Append(string.IsNullOrEmpty(s.Outcome) ? "未定" : s.Outcome)
              .Append(" · 种子 ").Append(s.Seed).Append("\n");
            sb.Append("CP ").Append(s.Cp).Append(" / ").Append(s.CpCap + s.CpCapBonus).Append(" · 编成人口 ").Append(s.ArmyPop)
              .Append(" · 兵力 ").Append(s.ArmyUnits).Append(" · 我方核心 ").Append(s.PlayerBaseHp.ToString("0.#")).Append("/")
              .Append(s.PlayerBaseHpMax).Append(" · 敌方本体总血 ").Append(s.EnemyTotalHp).Append("/").Append(s.EnemyTotalMaxHp).Append("\n");
            sb.Append("手牌：");
            if (s.HandCards.Count == 0) sb.Append("无");
            foreach (PublicHandCard c in s.HandCards)
                sb.Append("「").Append(c.DisplayName).Append("」").Append(c.CostCp).Append("CP").Append(c.Available ? "" : "（不可用）").Append(" ");
            sb.Append("\n建筑：");
            foreach (PublicBuilding b in s.Buildings)
            {
                if (b.Empty) continue;
                sb.Append(b.CellId).Append(" ").Append(b.DisplayName).Append(" ").Append(b.Star).Append("星 行动").Append(b.ActionsLeft).Append("/").Append(b.ActionsMax).Append("；");
            }
            sb.Append("\n敌方本体（从上到下）：");
            foreach (PublicEnemy e in s.Enemies)
            {
                if (!e.Alive) continue;
                sb.Append(e.DisplayName).Append(" 血").Append(e.Hp).Append("/").Append(e.MaxHp);
                if (e.Intent != null) sb.Append(" 意图「").Append(e.Intent.ResolvedTitle).Append("」").Append(e.Intent.Value);
                sb.Append("；");
            }
            sb.Append("\n");
            if (s.Allocation != null && s.Allocation.Pending)
            {
                sb.Append("分伤草稿：池 ").Append(s.Allocation.Pool).Append(" 余 ").Append(s.Allocation.Remaining).Append("；");
                foreach (PublicAllocationRow r in s.Allocation.Rows)
                    if (r.Alive) sb.Append(r.DisplayName).Append(" 血").Append(r.Hp).Append(r.AlertActive ? "（警觉）" : "").Append("；");
                sb.Append("\n");
            }
            if (s.LastRound != null)
            {
                sb.Append("上一轮：我方幸存 ").Append(s.LastRound.PlayerSurvivors).Append(" · 敌方幸存 ").Append(s.LastRound.EnemySurvivors)
                  .Append(" · 我方承伤 ").Append(s.LastRound.EnemyBaseDamageApplied.ToString("0.#"))
                  .Append(" · 输出 ").Append(s.LastRound.PlayerBaseDamageApplied.ToString("0.#"))
                  .Append(" · 秒 ").Append(s.LastRound.Seconds.ToString("0.#")).Append("\n");
            }
            return sb.ToString();
        }

        private static string FormatSessionTrace(BattleLabSession session)
        {
            var sb = new System.Text.StringBuilder();
            foreach (Dictionary<string, object> e in session.Trace)
            {
                sb.Append("#").Append(ObjStr(e, "seq")).Append(" 第").Append(ObjStr(e, "round")).Append("轮 ")
                  .Append(ObjStr(e, "command_key")).Append(" ")
                  .Append(ObjBool(e, "accepted") ? "接受" : "拒绝(" + ObjStr(e, "reject_reason") + ")")
                  .Append(" · ").Append(ObjStr(e, "reason_code")).Append("：").Append(ObjStr(e, "reason_text")).Append("\n");
            }
            return sb.ToString();
        }

        private static string ObjStr(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.TryGetValue(key, out object v) || v == null) return "";
            return v.ToString();
        }

        private static bool ObjBool(Dictionary<string, object> d, string key)
        {
            return d != null && d.TryGetValue(key, out object v) && v is bool b && b;
        }

        private void ShowReport(Dictionary<string, object> report, bool append)
        {
            if (!(report.TryGetValue("profiles", out object po) && po is Dictionary<string, object> profiles) || profiles.Count == 0)
            {
                _stateText.Text = "报告为空";
                return;
            }
            foreach (var kv in profiles)
            {
                if (!(kv.Value is Dictionary<string, object> pr)) continue;
                if (pr.TryGetValue("games", out object go) && go is List<object> games && games.Count > 0 &&
                    games[0] is Dictionary<string, object> g)
                {
                    _traceText.Text = FormatGameTrace(g);
                    _reasonText.Text = "结果：" + ObjStr(g, "outcome") + "\n失败归因：" + ObjStr(g, "primary_failure") +
                                       " " + ObjStr(g, "failure_categories");
                    string stateText = g.TryGetValue("state", out object st) ? ObjStr(g, "state") : "";
                    _stateText.Text = "档案：" + kv.Key + "\n" + stateText;
                }
            }
            ShowSummary(report);
        }

        private void ShowSummary(Dictionary<string, object> report)
        {
            if (!(report.TryGetValue("profiles", out object po) && po is Dictionary<string, object> profiles))
                return;
            var sb = new System.Text.StringBuilder();
            foreach (var kv in profiles)
            {
                if (!(kv.Value is Dictionary<string, object> pr)) continue;
                var spec = pr.TryGetValue("spec", out object sp) ? sp as Dictionary<string, object> : null;
                var summary = pr.TryGetValue("summary", out object su) ? su as Dictionary<string, object> : null;
                if (summary == null) continue;
                var outcome = summary.TryGetValue("outcome", out object oo) ? oo as Dictionary<string, object> : null;
                var action = summary.TryGetValue("action_behavior", out object ao) ? ao as Dictionary<string, object> : null;
                string disp = spec != null ? ObjStr(spec, "display_name") : kv.Key;
                sb.Append(disp).Append("（").Append(kv.Key).Append("）：胜 ").Append(outcome != null ? ObjStr(outcome, "wins") : "0")
                  .Append("/").Append(outcome != null ? ObjStr(outcome, "games") : "0")
                  .Append(" 承伤 ").Append(outcome != null ? ObjStr(outcome, "player_core_damage_total_avg") : "0")
                  .Append(" 轮 ").Append(outcome != null ? ObjStr(outcome, "rounds_avg") : "0")
                  .Append(" 未用CP ").Append(action != null ? ObjStr(action, "unused_cp_per_round_avg") : "0")
                  .Append(" 重复序列 ").Append(action != null ? ObjStr(action, "repeated_sequence_ratio") : "0")
                  .Append(" 支援 ").Append(action != null ? ObjStr(action, "support_uses") : "0")
                  .Append(" 合并 ").Append(action != null ? ObjStr(action, "merge_uses") : "0").Append("\n");
            }
            _compareText.Text = sb.ToString();
        }

        private void ShowComparison(Dictionary<string, object> report)
        {
            ShowSummary(report);
            var sb = new System.Text.StringBuilder(_compareText.Text);
            if (report.TryGetValue("comparison", out object co) && co is Dictionary<string, object> cmp)
            {
                sb.Append("全部档案收敛：").Append(ObjBool(cmp, "all_profiles_converged") ? "是" : "否")
                  .Append("；相同轮次动作率 ").Append(ObjStr(cmp, "all_profiles_converged_rate")).Append("\n");
            }
            var firstProfile = FirstProfile(report);
            if (firstProfile != null) _traceText.Text = FormatGameTrace(firstProfile);
        }

        private static Dictionary<string, object> FirstProfile(Dictionary<string, object> report)
        {
            if (!(report.TryGetValue("profiles", out object po) && po is Dictionary<string, object> profiles)) return null;
            foreach (var kv in profiles)
            {
                if (kv.Value is Dictionary<string, object> pr &&
                    pr.TryGetValue("games", out object go) && go is List<object> games && games.Count > 0 &&
                    games[0] is Dictionary<string, object> g)
                    return g;
            }
            return null;
        }

        private static string FormatGameTrace(Dictionary<string, object> game)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("结果：").Append(ObjStr(game, "outcome")).Append("；轮数 ").Append(ObjStr(game, "rounds"))
              .Append("；承伤 ").Append(ObjStr(game, "player_core_damage_total")).Append("\n");
            if (game.TryGetValue("trace", out object tr) && tr is List<object> trace)
            {
                foreach (object o in trace)
                {
                    if (!(o is Dictionary<string, object> td)) continue;
                    sb.Append("#").Append(ObjStr(td, "seq")).Append(" 第").Append(ObjStr(td, "round")).Append("轮 ")
                      .Append(ObjStr(td, "command_key")).Append(" ")
                      .Append(ObjBool(td, "accepted") ? "接受" : "拒绝(" + ObjStr(td, "reject_reason") + ")")
                      .Append(" · ").Append(ObjStr(td, "reason_code")).Append("：").Append(ObjStr(td, "reason_text")).Append("\n");
                }
            }
            return sb.ToString();
        }

        private string BuildHumanExport()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("# 对战实验室 · 人读追踪");
            sb.AppendLine();
            sb.AppendLine("> behavioral diagnostic profile；不是真人；不产出平衡裁决。");
            sb.AppendLine();
            if (_session != null)
            {
                PublicState s = _session.State();
                sb.AppendLine("遭遇：" + s.DisplayName + "；种子：" + s.Seed + "；阶段：" + s.Phase);
                sb.AppendLine();
                sb.AppendLine(FormatState(s));
                sb.AppendLine("## 动作追踪");
                sb.AppendLine(FormatSessionTrace(_session));
            }
            if (_lastReport != null && _lastReport.TryGetValue("profiles", out object po2) &&
                po2 is Dictionary<string, object> prof2)
            {
                sb.AppendLine("## 最近一次运行摘要");
                foreach (var kv in prof2) sb.AppendLine("- " + kv.Key);
            }
            return sb.ToString();
        }

        private static Variant ToGodot(object v)
        {
            if (v == null) return Variant.From((string)null);
            if (v is string s) return Variant.From(s);
            if (v is bool b) return Variant.From(b);
            if (v is int i) return Variant.From(i);
            if (v is long l) return Variant.From(l);
            if (v is double d) return Variant.From(d);
            if (v is float f) return Variant.From((double)f);
            if (v is Dictionary<string, object> dict)
            {
                var gd = new Godot.Collections.Dictionary();
                foreach (var kv in dict) gd[kv.Key] = ToGodot(kv.Value);
                return Variant.From(gd);
            }
            if (v is List<object> list)
            {
                var ga = new Godot.Collections.Array();
                foreach (object o in list) ga.Add(ToGodot(o));
                return Variant.From(ga);
            }
            if (v is System.Collections.IDictionary idict)
            {
                var gd = new Godot.Collections.Dictionary();
                foreach (System.Collections.DictionaryEntry kv in idict) gd[kv.Key.ToString()] = ToGodot(kv.Value);
                return Variant.From(gd);
            }
            if (v is System.Collections.IEnumerable en && !(v is string))
            {
                var ga = new Godot.Collections.Array();
                foreach (object o in en) ga.Add(ToGodot(o));
                return Variant.From(ga);
            }
            return Variant.From(v.ToString());
        }

        // =================================================================
        // 自检探针（headless 调用）
        // =================================================================
        public string ProbeText()
        {
            bool worldOk = EnsureWorld();
            return string.Format("PASS world={0} encounters={1} buildings={2} units={3} statuses={4} session={5}",
                worldOk, _world != null ? _world.Encounters.Count : 0,
                _world != null ? _world.BuildableBuildings.Count : 0,
                _world != null ? _world.PlayerUnits.Count : 0,
                _world != null ? _world.StatusOptions.Count : 0,
                _session != null ? "active" : "none");
        }

        /// <summary>无头自检：用 UI 视图形状创建 W01 隔离会话并执行一条正式命令。</summary>
        public string RunSelfCheck()
        {
            if (!EnsureWorld()) return "FAIL world_load";
            var cfg = BattleLabConfig.DefaultFor("W01", 20261228);
            cfg.Mode = BattleLabModes.ResolveOnly;
            if (!BattleLabSession.TryCreate(_world, cfg, out BattleLabSession s, out List<string> errors))
                return "FAIL create: " + string.Join("; ", errors);
            List<LabCommand> legal = s.LegalCommands(s.State());
            LabCommand end = null;
            foreach (LabCommand c in legal) if (c.Kind == LabCommandKinds.EndPlanning) { end = c; break; }
            if (end == null) return "FAIL no_end_planning";
            var res = s.Execute(end);
            bool ok = res.TryGetValue("accepted", out object o) && o is bool b && b;
            PublicState st = s.State();
            return ok && st.LastRound != null
                ? "PASS session=isolated outcome=" + st.Outcome + " events=" + s.Events.Count + " trace=" + s.Trace.Count
                : "FAIL execute";
        }
    }
}
#endif
