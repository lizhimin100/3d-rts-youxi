extends Node3D
## 职责：**战役垂直切片的会话协调器**（2026-11-28 第 1 棒重构）——
##       持有 Model 会话 / HUD / 手牌 / 转场，按阶段实例化**两张独立 3D 场景**：
##         · 规划期 → `规划棋盘场景.tscn`（草地 + 纯 6×3 沙盘 + 建筑 + 微缩方阵）
##         · 战斗期 → `中立战斗场景.tscn`（紧凑灰褐沙石演武台 + 单兵层 + 战斗镜头）
##       规划 ↔ 战斗之间用 `场景转场.tscn` 的黑金幕布遮住换场景的那一帧。
## 属于：Screens/world/battle（表现层根节点）
##
## 纪律：
##   · 玩法规则全部在 Model（C#）：这里只传世界米、调 BattleStep、读快照；
##   · 场景切换只有一个入口（`_swap_to_battle` / `_swap_to_planning`），
##     由转场在最不透明时回调 —— 画面不跳帧，输入也不会穿透；
##   · 棋盘外侧不再有 3D 基地实体：玩家本体血量只看顶左 HUD；
##   · 相机三阶段规则在各自的场景脚本里（规划 `战役镜头.gd` / 战斗 `战斗镜头.gd`）。

const JsonFile := preload("res://Engine/util/json_file.gd")
## 表现调参（顿帧 / 连珠 / 光团手感）：只读观感，不碰规则
const Juice := preload("res://Screens/world/art/juice_config.gd")
const TooltipData := preload("res://Screens/hud/TooltipData.gd")
## BATON_A：真随机种子的唯一来源（交互局取熵；test_mode 走确定值）
const SeedSource := preload("res://Screens/run/seed_source.gd")

const PLANNING_SCENE := "res://Screens/world/battle/" + "\u89c4\u5212\u68cb\u76d8\u573a\u666f.tscn"
const BATTLE_SCENE := "res://Screens/world/battle/" + "\u4e2d\u7acb\u6218\u6597\u573a\u666f.tscn"
const BLOOD_PATH := "res://Screens/world/units/" + "\u5355\u4f4d\u8840\u6761.gd"
const HUD_SCENE := "res://Screens/hud/" + "\u6218\u5f79HUD.tscn"
const COUNTDOWN_SCENE := "res://Screens/hud/" + "\u6218\u6597\u5012\u8ba1\u65f6.tscn"
const TRANSITION_SCENE := "res://Screens/hud/" + "\u573a\u666f\u8f6c\u573a.tscn"
## 第 5 棒：敌人本体栏 / 意图浮窗 / 结算分伤面板 / 光点动效层。
## 第 6 棒起敌人本体栏**不再是独立全屏层**（它内嵌在 `战役HUD.tscn` 顶栏 Z4 里），
## 这里只保留另外三个需要独立 CanvasLayer 层级的场景。
const ALLOC_PANEL_SCENE := "res://Screens/hud/" + "\u7ed3\u7b97\u5206\u4f24\u9762\u677f.tscn"
const ORB_LAYER_SCENE := "res://Screens/hud/" + "\u5149\u70b9\u52a8\u6548\u5c42.tscn"

const UNITS_JSON := "res://Content/data/units.json"
const COMBAT_JSON := "res://Content/data/combat.json"
const PLANNING_JSON := "res://Content/data/planning.json"
const LEVELS_JSON := "res://Content/data/levels.json"
const SHELLS_JSON := "res://Content/data/map_shells.json"
const LAYOUTS_JSON := "res://Content/data/player_layouts.json"
const ENCOUNTERS_JSON := "res://Content/data/enemy_encounters.json"
const BATTLE_JSON := "res://Content/data/battle.json"
const STATUS_JSON := "res://Content/data/status_effects.json"
const TALENTS_JSON := "res://Content/data/talents.json"
const ENEMIES_JSON := "res://Content/data/enemies.json"

const DEFAULT_LEVEL := "level_asm_even_four__gnoll_press"

## 截图/调试可指定关卡（BATON_12）：`set_requested_level()` 在 _ready 之前由 shot_runner 注入。
var _requested_level := ""
## BATON_13 长局上下文（由 RunRoot 在 add_child 之前注入；单场调试时全部保持关闭）。
var _run_active := false
var _run_hp := 80
var _run_hp_max := 80
var _run_gold := 0
var _run_layer := 1
var _run_layers := 9
var _run_deck_rows: Array = []
var _run_host: Node = null
var _run_reported := false
const PLAYER_COLOR := Color(0.30, 0.62, 1.00)
const ENEMY_COLOR := Color(1.00, 0.32, 0.26)
const TILE_PICK_SLACK := 0.35
## 格子详情悬停去抖（秒）：指针在一格上停够这么久才弹浮窗（2026-11-28 第 6 棒）
const HOVER_DEBOUNCE := 0.12

## 单场时长（秒）。--phase-seconds=N 可以缩短（截图/自检用，正式局必须 60）。
const ROUND_SECONDS := 60.0

## BATON_1 §2.3：战斗倍速**只许是这三个离散档位**，切换只能是"下一档"，
## 绝不做 `speed *= 2` 这种叠乘（连点几下会叠到 32 倍，一帧就把整场跑完）。
const TIME_SCALES: Array[float] = [1.0, 2.0, 3.0]

## 单帧喂给 C# 内核的最大真实 delta（秒）：与 Model 的 MaxStepDelta 同一口径。
## 卡顿帧（掉帧到 2fps）也只会推进 0.05 秒模型时间，绝不会"一跳一大段"。
const MAX_STEP_DELTA := 0.05

# --- 对外可断言的状态（screens.json / 自检直接读这些属性）---
var phase_name := "planning"
var round_kind := ""
var status_text := ""
var last_order := ""
var selected_count := 0
var time_scale := 1.0
var board_cols := 0
var board_rows := 0
var board_tiles := 0
var built_count := 0
var armed_card := ""
var model_instances := 0
## 1 = 场上真的有 GLB 实例（0 = 退回占位/没模型）
var real_models := 0
var phase_left := 0.0
var round_index := 0
var live_units := 0
var army_units := 0
var player_hp := 0.0
var enemy_hp := 0.0
var space_probe := ""
var terrain_probe := ""
var board_probe := ""
var anim_report := ""
var visual_probe := ""
var planning_probe := ""
## 头顶接口探针：`talent_chips=0 combat_badges=0`（空态必须全 0）
var status_chips := 0
var talent_chips := 0
var combat_badges := 0
var unit_iface_probe := ""
## 当前 3D 场景：planning / battle；转场是否在播
var scene_probe := ""
var transition_probe := ""
## 规划期点选格子的只读详情探针：`tile=8 col=0 row=1 empty=0 star=1 units=4`
var tile_probe := ""
## 敌人本体栏探针：`n=3 hp=29 block=0 intents=attack,defend,buff alloc=off(0/0)`
var enemy_probe := ""
## 右侧敌人舞台砸落探针：`drop=1 crack=1 bubble=1 single=1`（截图/自检读它）
var enemy_drop_probe := ""
## BATON_9：本体状态图标读数（pstat=玩家本体图标数 / estat=敌人本体图标数），截图与自检共用。
var sts_probe := "pstat=0 estat=0"
## 分伤面板探针：`on pool=9 remain=4 drag=0`
var alloc_probe := ""
## 分伤阶段累计确认次数（截图/自检断言"真点了一次确认"）
var alloc_confirms := 0
## 场上防御塔实体数（`is_tower`；玩家+敌人合计）：截图/自检断言"塔真的立起来了"
var tower_units := 0
## 玩家侧 / 敌方侧塔数
var tower_units_player := 0
var tower_units_enemy := 0

var _mdl: RefCounted = null
var _handle := 0
var _seed := 20261122

var _units_doc: Dictionary = {}
var _unit_defs: Dictionary = {}
## 兵种 id → 显示名（敌人意图浮窗里的"豺狼人战士 ×6"用它）
var _unit_names: Dictionary = {}
var _combat: Dictionary = {}
var _planning: Dictionary = {}
var _levels: Dictionary = {}
var _shells: Dictionary = {}
var _layouts: Dictionary = {}
var _encounters: Dictionary = {}
var _tuning: Dictionary = {}
var _status_doc: Dictionary = {}
var _status_meta: Dictionary = {}
var _talent_doc: Dictionary = {}
var _talent_meta: Dictionary = {}
var _enemies_doc: Dictionary = {}
## 文案模板的 {变量} 上下文：kind -> id -> {变量名: 当前值}（与编辑器预览同一份实现）
var _text_vars: Dictionary = {}
var _level: Dictionary = {}
var _shell: Dictionary = {}
var _layout: Dictionary = {}
var _encounter: Dictionary = {}
var _board_theme: Dictionary = {}
var _look: Dictionary = {}
var _tile_spec: Dictionary = {}
var _building_defs: Dictionary = {}
var _card_meta: Dictionary = {}

var _arena: Dictionary = {}
var _state: Dictionary = {}
var _view: Dictionary = {}
var _selected: Array = []
var _selected_tile := 0
var _hud_tick := 0.0
var _round_seconds := ROUND_SECONDS
var _switching := false
## 正在"收牌"（点了结束规划 → 等 HUD 把手牌全部飞进弃牌堆 → 回执才换场）
var _closing := false
## 收牌兜底秒表（HUD 万一没回执也不能把玩家永远卡在规划画面）
var _close_watchdog := 0.0

var _planning_scene: Node3D = null
var _battle_scene: Node3D = null
var _active_scene := ""

var _hud: Control = null
## BATON_7：连环可移入悬浮说明引擎（HUD 里唯一实例；这里只做数据拼装与冲突避让）
var _tooltip: Control = null
## 连环说明探针（截图/自检读）：open=1 mode=chain src=tile ...
var tooltip_probe := ""
## BATON_11：战斗期单体聚焦卡的真实字段（人口数据链验收用）
var focus_card_probe := ""
## 当前打开了连环说明的棋盘格（0 = 没有）
var _chain_tile := 0
## 战斗期单体聚焦的 unit id（-1 = 没有）
var _focus_unit := -1
## 说明引擎的数据上下文：unit_defs / star_tiers / status_meta
var _chain_ctx: Dictionary = {}
var _blood: Control = null
var _countdown: Control = null
var _transition: Control = null
## 第 5 棒：敌人本体栏 / 分伤面板 / 光点层（同一个 CanvasLayer，层级靠 z_index）
var _enemy_bar: Control = null
var _alloc_panel: Control = null
var _orb_layer: Control = null
## 确认结算后光点还在飞：这期间面板收起、别再刷新池子
var _alloc_striking := false
## 只允许进一次分伤态（防止 _finish_round 被多调一次多扣一次血）
var _alloc_entered := false
## 收场那一刻幸存单兵的屏幕坐标（结算会清场，光点必须用清场前的位置升起）
var _pending_orb_points: Array = []
## 确认分伤后的新快照：等光点撞完再换上去（否则血条比光点先掉）
var _pending_state: Dictionary = {}
## 框选矩形正在拉（松开时要区分"框选"与"单击空白取消"）
var _alloc_boxing := false
## 每名敌人还差几颗光团落地 + 这一轮的真实战果（逐颗扣血/裂开的数据源）
var _hit_rows: Dictionary = {}
## 顿帧令牌：多次顿帧重叠时只有最后一次负责恢复
var _hitstop_token := 0
## 「所有光团都分完 → 自动轰击」是否已由玩家操作触发（调试钩子/自动 AI 不触发）
var _alloc_auto_armed := false
## 光团层运行时读数（截图/自检读它：orbs / assigned / sel / box / striking）
var alloc_orb_probe := ""
## BATON_11：结算过渡读数 —— `phase=morph orbs=N` → `phase=allocation ...`
var orb_morph_probe := ""
## BATON_11：敌方反击读数 —— `state=charge/raid/done hits=n/total hp=x->y`
var loss_raid_probe := ""
## BATON_11：单兵层结算读数（morphing / held / towers / deaths_since）
var settle_morph_probe := ""
## BATON_11：头像连击归位读数（截图/自检读）
var avatar_return_probe := ""
## 化身光团过渡是否正在播
var _settling_morph := false
## 截图钩子：化光过渡停在中间帧（等 debug_release_morph 才进分伤）
var _debug_morph_hold := false
## 敌方反击是否正在播
var _loss_active := false
var _loss_hits := 0
var _loss_total := 0
var _loss_hp_from := 0.0
var _loss_hp_to := 0.0
## BATON_14：本场结算是否真的播过头像裂开（决定收尾前要不要等遗言停留）。
var _enemy_shattered_this_round := false
var _player_shattered_this_round := false
## 敌人裂开 / 遗言气泡运行时读数（截图/自检读）。
var enemy_shatter_probe := ""

## 战前布阵倒计时的读数（截图/自检直接断言这两个）
var battle_phase := ""
var countdown_step := 0

var _drag_from := Vector2.ZERO
var _dragging := false
var _hover_tile := 0
var _fatal_layer: CanvasLayer = null

# --- 格子详情：悬停（去抖 0.12s）+ 点击锁定（2026-11-28 第 6 棒）---
## 指针当前压着的格子（0 = 没压着）
var _hover_tile_id := 0
## 指针在这一格上已经停了多久（秒）
var _hover_timer := 0.0
## 浮窗当前显示的格子（0 = 没开）
var _inspector_tile := 0
## 是否是"点出来的"（true = 锁定，指针移开也不收；空白/Esc/拿牌才收）
var _inspector_locked := false
## 指针当前位置（屏幕像素）。**只从真实输入事件更新** ——
## `get_viewport().get_mouse_position()` 在无头/注入输入的测试里永远是 (0,0)，
## 靠它做悬停判定会导致"自检永远悬停不到格子"。所以这里自己记一份。
var _mouse_pos := Vector2.ZERO
## 探针：hover=1 lock=1 tile=8（截图/自检读它，证明浮窗真的跟着悬停走）
var tile_hover_probe := ""

# --- 手牌 / 动画运行时可断言读数 ---
var hand_count := 0
## 规划期已立起来的塔座数（defense 卡产出；screens.json 的断言读它）
var planned_towers := 0
var draw_count := 0
var discard_count := 0
var hand_probe := ""
var aim_probe := ""
## 建造牌双色高亮探针（`aim=1 empty=18 stack=1 hover=8 neighbor=2 add=1+0`），截图/自检读它。
var build_aim_probe := ""
## 规划期迷你防御塔探针（BATON_4）：`towers=N tiles=K badges=B spawned=S`
var mini_tower_probe := ""
## 第一座迷你塔的世界坐标/缩放（截图断言"真的站在格子里"）
var mini_tower_first := ""
## 出牌被拒飘字探针（ActionToast）：`visible=1 hold=... text=...`
var toast_probe := ""
## 塔实际渲染倍率探针（BATON_4）：`scale=0.270 base=0.270 model_scale=0.180`
var tower_scale_probe := ""
var tracer_probe := ""
var tracer_min_y := 999.0
var tracer_peak_y := -999.0
var merge_fx_serial := 0
var _merge_fx_tile := 0


func _ready() -> void:
	set_process(true)
	_round_seconds = _read_phase_seconds()
	# BATON_A：单场调试入口（--squad / --battle / 直接跑场景）也必须是真随机；
	# 长局战斗的种子已经在 set_run_context 里定死，这里不覆盖。
	if not App.test_mode and not _run_active:
		_seed = SeedSource.entropy()
	print("[battle] phase_seconds=%.1f seed=%d user_args=%s" % [
		_round_seconds, _seed, str(OS.get_cmdline_user_args())])
	if not _load_data():
		return
	_build_hud()
	_enter_planning_scene()
	_refresh(true)
	_maybe_play_enemy_drop()


## 2026-12-05 BATON_5：**只在整场战斗第 1 回合**播一次敌人砸落；后续回合只刷新气泡。
## 舞台自己记 `_dropped`，重复调用是安全的空操作。
func _maybe_play_enemy_drop() -> void:
	if _enemy_bar == null or not is_instance_valid(_enemy_bar):
		return
	if phase_name != "planning" or round_index != 0:
		return
	if _enemy_bar.has_method("play_drop"):
		_enemy_bar.call("play_drop")


## --phase-seconds=N（只在 test/shot 模式下有意义；正式局恒为 60）
func _read_phase_seconds() -> float:
	for a in OS.get_cmdline_user_args():
		if a.begins_with("--phase-seconds="):
			var v := float(a.substr("--phase-seconds=".length()))
			if v > 1.0 and v <= 600.0:
				return v
	return ROUND_SECONDS


# ===========================================================================
# 数据 / 会话
# ===========================================================================
func _load_data() -> bool:
	var bridge_sc := load("res://Game/adapters/bridge.gd")
	if bridge_sc == null:
		_fatal("bridge script missing")
		return false
	_mdl = bridge_sc.call("get_bridge") as RefCounted
	if _mdl == null:
		_fatal("ModelBridge unavailable (C# not built?)")
		return false

	_units_doc = JsonFile.read_dict(UNITS_JSON, {})
	_combat = JsonFile.read_dict(COMBAT_JSON, {})
	_planning = JsonFile.read_dict(PLANNING_JSON, {})
	_levels = JsonFile.read_dict(LEVELS_JSON, {})
	_shells = JsonFile.read_dict(SHELLS_JSON, {})
	_layouts = JsonFile.read_dict(LAYOUTS_JSON, {})
	_encounters = JsonFile.read_dict(ENCOUNTERS_JSON, {})
	_tuning = JsonFile.read_dict(BATTLE_JSON, {})
	_status_doc = JsonFile.read_dict(STATUS_JSON, {})
	_status_meta = _build_status_meta(_status_doc)
	_talent_doc = JsonFile.read_dict(TALENTS_JSON, {})
	_talent_meta = _build_talent_meta(_talent_doc)
	_enemies_doc = JsonFile.read_dict(ENEMIES_JSON, {})
	for u in _units_doc.get("units", []):
		var row: Dictionary = u
		_unit_defs[String(row.get("id", ""))] = row
		_unit_names[String(row.get("id", ""))] = String(row.get("display_name", row.get("id", "")))
	for b in _planning.get("buildings", []):
		var row2: Dictionary = b
		_building_defs[String(row2.get("id", ""))] = row2
	for c in _planning.get("cards", []):
		var card: Dictionary = c
		_card_meta[String(card.get("id", ""))] = card
	_build_text_vars()
	_chain_ctx = {
		"unit_defs": _unit_defs,
		"star_tiers": _star_tier_map(),
		"status_meta": _status_meta,
	}

	if _units_doc.is_empty() or _combat.is_empty() or _planning.is_empty() or _levels.is_empty():
		_fatal("Content/data tables missing")
		return false

	_level = _pick_level()
	if _level.is_empty():
		_fatal("no level with assembly")
		return false
	var asm: Dictionary = _level.get("assembly", {})
	_shell = _find_row(_shells, "shells", String(asm.get("shell", "")))
	var layout := _find_row(_layouts, "layouts", String(asm.get("player_layout", "")))
	var encounter := _find_row(_encounters, "encounters", String(asm.get("enemy_encounter", "")))
	if _shell.is_empty() or layout.is_empty() or encounter.is_empty():
		_fatal("assembly cards missing")
		return false
	_encounter = encounter
	_board_theme = (_shell.get("board", {}) as Dictionary).get("theme", {})
	_look = _shell.get("look", {})
	_tile_spec = RtsTileSpec.spec_from(_planning)
	_layout = layout
	return _new_session()


func _new_session() -> bool:
	var res: Dictionary = _mdl.call("CampaignNew",
		_units_doc, _combat, _planning, _level, _shell, _layout, _encounter, _tuning,
		_status_doc, _seed, true, _talent_doc, _enemies_doc)
	if not bool(res.get("ok", false)):
		var errs: Array = res.get("errors", [])
		var text := "session failed"
		if not errs.is_empty():
			text += ": " + String(errs[0])
		_fatal(text)
		return false
	_handle = int(res.get("handle", 0))
	_arena = res.get("arena", {})
	if _run_active and _handle > 0:
		var loadout: Dictionary = _mdl.call("CampaignApplyRunLoadout", _handle,
			_run_deck_rows, _run_hp, _run_hp_max)
		if not bool(loadout.get("ok", false)):
			_fatal("run loadout failed")
			return false
	_mdl.call("CampaignBeginPlanning", _handle)
	_state = _mdl.call("CampaignInfo", _handle)
	_view = _mdl.call("BattleSnapshot", _handle)
	phase_name = "planning"
	round_kind = ""
	round_index = 0
	phase_left = _round_seconds
	_closing = false
	_close_watchdog = 0.0
	_selected.clear()
	_selected_tile = 0
	last_order = ""
	armed_card = ""
	_alloc_entered = false
	_alloc_striking = false
	alloc_confirms = 0
	_settling_morph = false
	_loss_active = false
	_loss_hits = 0
	_loss_total = 0
	orb_morph_probe = ""
	loss_raid_probe = ""
	settle_morph_probe = ""
	_debug_morph_hold = false
	if _orb_layer != null and is_instance_valid(_orb_layer):
		_orb_layer.call("clear")
	return true


func set_requested_level(level_id: String) -> void:
	_requested_level = level_id


## BATON_13：长局开局上下文 —— 必须在 add_child（_ready）之前调用。
## 只带「关卡 + 持久牌组副本 + 本体血量/上限 + 展示用金币/层数」；战后由 host 结算。
func set_run_context(level_id: String, hp: int, hp_max: int, deck_rows: Array, gold: int,
		layer: int, layers: int, host: Node) -> void:
	_requested_level = level_id
	_run_active = true
	_run_hp = hp
	_run_hp_max = maxi(hp_max, 1)
	_run_deck_rows = deck_rows.duplicate(true)
	_run_gold = gold
	_run_layer = layer
	_run_layers = maxi(layers, 1)
	_run_host = host
	_run_reported = false
	if battle_seed > 0:
		_seed = battle_seed
	elif not App.test_mode:
		_seed = SeedSource.entropy()


func is_run_battle() -> bool:
	return _run_active


## BATON_15：长局顶栏卷轴要用同一个战斗会话 handle 结算规划期效果。
func campaign_handle() -> int:
	return _handle


## BATON_15B：战斗规划期顶栏金币旁的 3 个卷轴槽宿主 —— RunRoot 把**唯一**那组卷轴栏
## 临时挂到这里（同一份节点，不复制第二组），退出战斗再挂回长局顶栏。
func scroll_host() -> Control:
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("scroll_slot_host"):
		return _hud.call("scroll_slot_host") as Control
	return null


## HUD 的「查看完整牌组」按钮读这一份（RunState 快照里的持久牌组行）。
func run_deck_cards() -> Array:
	return _run_deck_rows


func _pick_level() -> Dictionary:
	var want := DEFAULT_LEVEL if _requested_level.is_empty() else _requested_level
	# 单场调试入口：`--level=<id>` 直接指定遭遇战（--battle / --squad 走这条）。
	if _requested_level.is_empty() and App.has_arg_prefix("--level="):
		var arg_level := App.arg("--level", "")
		if not arg_level.is_empty():
			want = arg_level
	var found := _find_row(_levels, "levels", want)
	if not found.is_empty() and not (found.get("assembly", {}) as Dictionary).is_empty():
		return found
	for row in _levels.get("levels", []):
		var lv: Dictionary = row
		if not (lv.get("assembly", {}) as Dictionary).is_empty():
			return lv
	return {}


func _find_row(doc: Dictionary, key: String, id: String) -> Dictionary:
	for row in doc.get(key, []):
		var d: Dictionary = row
		if String(d.get("id", "")) == id:
			return d
	return {}


# ===========================================================================
# HUD / 两层 3D 场景
# ===========================================================================
func _build_hud() -> void:
	var canvas := CanvasLayer.new()
	canvas.name = "HUDLayer"
	canvas.layer = 1
	add_child(canvas)
	_blood = Control.new()
	_blood.name = "UnitBlood"
	_blood.set_script(load(BLOOD_PATH) as Script)
	canvas.add_child(_blood)
	var hud_packed := load(HUD_SCENE) as PackedScene
	if hud_packed == null:
		_fatal("HUD scene missing: " + HUD_SCENE)
		return
	_hud = hud_packed.instantiate() as Control
	_hud.name = "BattleHUD"
	canvas.add_child(_hud)
	if _hud.has_method("tooltip_manager"):
		_tooltip = _hud.call("tooltip_manager") as Control
	var cd_packed := load(COUNTDOWN_SCENE) as PackedScene
	if cd_packed != null:
		_countdown = cd_packed.instantiate() as Control
		_countdown.name = "BattleCountdown"
		canvas.add_child(_countdown)
	# 敌人本体栏：**已经嵌在统一顶栏的 Z4 槽位里**（2026-11-28 第 6 棒），
	# 所以不再单独实例化一个全屏层 —— 从 HUD 拿同一份引用即可。
	if _hud.has_method("enemy_bar"):
		_enemy_bar = _hud.call("enemy_bar") as Control
	if _enemy_bar != null:
		_enemy_bar.connect("allocate_requested", _on_alloc_step)
		_enemy_bar.connect("fill_requested", _on_alloc_fill)
		_enemy_bar.connect("confirm_requested", _confirm_allocation)
		_enemy_bar.connect("avatar_clicked", _on_enemy_avatar_clicked)
		_enemy_bar.connect("enemy_chain_requested", _on_enemy_chain_requested)
		_enemy_bar.connect("enemy_chain_left", _on_enemy_chain_left)
		if _enemy_bar.has_method("set_chain_context"):
			_enemy_bar.call("set_chain_context", _chain_ctx)
		if _enemy_bar.has_method("set_text_vars"):
			_enemy_bar.call("set_text_vars", _text_vars)
		if _enemy_bar.has_method("setup_bubble"):
			_enemy_bar.call("setup_bubble", _enemies_doc.get("category_visuals", {}))
	# 结算分伤面板（下方居中；只有 allocation 态显示）
	var alloc_packed := load(ALLOC_PANEL_SCENE) as PackedScene
	if alloc_packed != null:
		_alloc_panel = alloc_packed.instantiate() as Control
		_alloc_panel.name = "AllocPanel"
		canvas.add_child(_alloc_panel)
	# 光点动效层（最上层，不挡输入）
	var orb_packed := load(ORB_LAYER_SCENE) as PackedScene
	if orb_packed != null:
		_orb_layer = orb_packed.instantiate() as Control
		_orb_layer.name = "OrbLayer"
		canvas.add_child(_orb_layer)
	# 转场遮罩：独立 CanvasLayer（最高层），吃掉幕布期间的输入
	var trans_layer := CanvasLayer.new()
	trans_layer.name = "TransitionLayer"
	trans_layer.layer = 4
	add_child(trans_layer)
	var tr_packed := load(TRANSITION_SCENE) as PackedScene
	if tr_packed != null:
		_transition = tr_packed.instantiate() as Control
		_transition.name = "SceneTransition"
		trans_layer.add_child(_transition)


## 每帧检查指针是否压在右侧敌人头像上：不依赖 GUI 的 mouse_entered（快速划过也不会漏）。
func _update_enemy_hover() -> void:
	if _enemy_bar == null or not is_instance_valid(_enemy_bar) or _tooltip == null:
		return
	if _switching or _closing or _handle == 0 or phase_name == "result":
		return
	if not bool(_tooltip.call("is_open")) and _card_busy():
		return
	var p: Vector2 = _tooltip.call("mouse_position")
	if p.x < 0.0 and p.y < 0.0:
		return
	var idx := int(_enemy_bar.call("slot_under", p))
	if idx < 0:
		return
	var rect: Rect2 = _enemy_bar.call("avatar_rect_at", idx)
	var payload: Dictionary = _enemy_bar.call("chain_payload_at", idx)
	if rect.size.x <= 0.0 or payload.is_empty():
		return
	# 已经开着同一名敌人：仍然把最新的头像矩形喂回去（砸落/缩格后锚点会动，面板要跟着走）。
	_on_enemy_chain_requested(rect, payload)


## 右侧敌人头像被悬停：把格子点击浮窗收掉，再把连环说明交给 HUD。
func _on_enemy_chain_requested(rect: Rect2, payload: Dictionary) -> void:
	if _hud == null or not is_instance_valid(_hud) or payload.is_empty():
		return
	if _inspector_tile > 0:
		_close_inspector()
	_chain_tile = 0
	_hud.call("show_enemy_chain", payload, rect)


func _on_enemy_chain_left() -> void:
	# 关闭由管理器自己的宽限 + 桥接决定（离开头像直接进 Level 1 时不能立刻关）
	pass


## 单位卡的 {变量}：在 TextContext 的基础上，把 hp/atk/armor/star 覆盖成**当前星级**的数值，
## 让 unit.<id>.desc 里的数字和卡片上的数字一致（星级表是 planning.json 的字面真值）。
func _unit_card_vars(uid: String, star: int) -> Dictionary:
	var bucket: Dictionary = _text_vars.get("unit", {})
	var base: Dictionary = bucket.get(uid, {})
	var v := base.duplicate()
	var st: Dictionary = TooltipData.stat_at(uid, maxi(star, 1), _unit_defs, _chain_ctx.get("star_tiers", {}))
	v["hp"] = int(st.get("hp", 0))
	v["atk"] = int(st.get("atk", 0))
	v["armor"] = float(st.get("armor", 0.0))
	v["star"] = maxi(star, 1)
	return v


func _enter_planning_scene() -> void:
	_free_battle_scene()
	if _planning_scene != null and is_instance_valid(_planning_scene):
		_planning_scene.queue_free()
	var packed := load(PLANNING_SCENE) as PackedScene
	if packed == null:
		_fatal("planning scene missing")
		return
	_planning_scene = packed.instantiate() as Node3D
	_planning_scene.name = "PlanningBoard"
	add_child(_planning_scene)
	_planning_scene.call("build", {
		"arena": _arena,
		"shell": _shell,
		"look": _look,
		"board_theme": _board_theme,
		"tile_spec": _tile_spec,
		"unit_defs": _unit_defs,
		"building_defs": _building_defs,
		"player_color": PLAYER_COLOR,
		"enemy_color": ENEMY_COLOR,
	})
	_active_scene = "planning"


func _enter_battle_scene() -> void:
	if _planning_scene != null and is_instance_valid(_planning_scene):
		_planning_scene.queue_free()
	_planning_scene = null
	_free_battle_scene()
	var packed := load(BATTLE_SCENE) as PackedScene
	if packed == null:
		_fatal("battle scene missing")
		return
	_battle_scene = packed.instantiate() as Node3D
	_battle_scene.name = "NeutralBattle"
	add_child(_battle_scene)
	_battle_scene.call("build", {
		"arena": _arena,
		"battle_map": _tuning.get("map", {}),
		"battlefield": _level.get("battlefield", {}),
		"shell_size": _shell.get("size", {}),
		"r1": float(_mdl.call("R1")),
		"unit_defs": _unit_defs,
	})
	_active_scene = "battle"


func _free_battle_scene() -> void:
	if _battle_scene != null and is_instance_valid(_battle_scene):
		_battle_scene.queue_free()
	_battle_scene = null


## 当前场景的地面高度函数（血条贴地唯一入口；两个场景的地形节点同名 `height_at`）。
func _active_ground() -> Callable:
	var scene: Node = null
	if _active_scene == "planning":
		scene = _planning_scene
	elif _active_scene == "battle":
		scene = _battle_scene
	if scene == null or not is_instance_valid(scene):
		return Callable()
	var terrain: Variant = scene.get("terrain")
	if terrain == null or not is_instance_valid(terrain):
		return Callable()
	return Callable(terrain, "height_at")


## 转场：幕布压下来 → 最不透明时换场景 → 淡出。`mid` 里做真正的切换。
func _play_transition(mid: Callable) -> void:
	if _transition == null or not is_instance_valid(_transition):
		mid.call()
		return
	_switching = true
	if not _transition.is_connected("covered", _on_transition_covered):
		_transition.connect("covered", _on_transition_covered)
	_transition.call("play", mid)


func _on_transition_covered() -> void:
	# 幕布到顶的同一帧：换场景、列阵就位（mid 在 play() 里紧跟着调用）。
	pass


# ===========================================================================
# 每帧
# ===========================================================================
func _process(delta: float) -> void:
	if _handle == 0:
		return
	_tick_closing(delta)
	if phase_name == "battle" and not _switching:
		# §2.3：真实 delta 必须先截断再喂内核 —— 与 Model 的 MaxStepDelta 同一口径。
		# 卡顿帧（delta 0.4s）只推进 0.05s 模型时间，不会再"跳帧式前进"。
		var step: Dictionary = _mdl.call("BattleStep", _handle, minf(delta, MAX_STEP_DELTA))
		if _battle_scene != null and is_instance_valid(_battle_scene):
			_battle_scene.call("push_hits", step.get("events", []))
		_view = _mdl.call("BattleSnapshot", _handle)
		battle_phase = String(_view.get("phase", ""))
		countdown_step = int(_view.get("countdown_step", 0))
		# §2.3：倒计时**只认 Model 时间**（单一真源）。
		# 旧实现自己跑一只 `phase_left -= delta * time_scale` 的表，与内核那只表在
		# 卡顿帧 / 切倍速 / 掉帧时会越差越远；差到 60 秒时这里 `phase_left <= 0`
		# 就把还在打的战斗直接推进结算 —— 玩家看到的就是"战斗被跳过"。
		if battle_phase == "combat_active":
			phase_left = maxf(_round_seconds - float(step.get("time", 0.0)), 0.0)
		# 只有正式交战才自动跟随；倒计时/结算保持固定机位（否则截图机位会被拉走）
		if battle_phase == "combat_active" and _battle_scene != null and is_instance_valid(_battle_scene):
			_battle_scene.call("follow_friend_centroid", _view)
		if phase_left <= 0.0 or bool(_view.get("finished", false)):
			_finish_round()
	_hud_tick += delta
	_update_enemy_hover()
	_update_tile_hover(delta)
	_update_battle_focus(delta)
	_refresh(false)


# ===========================================================================
# 格子详情：悬停去抖 + 点击锁定（2026-11-28 第 6 棒）
# ===========================================================================
## 每帧只做两件事：① 指针压着哪一格；② 停够 0.12s 就弹浮窗。
## 一旦"拿起牌 / 开战 / 换场景"，浮窗立刻收 —— 绝不让它挡着瞄准。
func _update_tile_hover(delta: float) -> void:
	if _active_scene != "planning" or phase_name != "planning" or _switching or _handle == 0:
		_reset_hover()
		if _inspector_tile > 0:
			_close_inspector()
		_chain_tile = 0
		return
	# 拿牌（单击选中 或 拖动）→ 立刻收浮窗并解除锁定：牌才是这一帧的主角
	if _card_busy():
		_reset_hover()
		if _inspector_tile > 0:
			_close_inspector()
		_chain_tile = 0
		return
	var pos := _mouse_pos
	var tile := _tile_at_screen(pos)
	# ① 鼠标压在连环说明面板上：保持链路，绝不把它当成棋盘 hover 重新 picking。
	if _tooltip != null and is_instance_valid(_tooltip) and bool(_tooltip.call("is_open")):
		if bool(_tooltip.call("pointer_in_hot")):
			if String(_tooltip.call("current_source")) == "tile" and tile > 0 \
					and int(_tooltip.call("source_tile")) == tile:
				_tooltip.call("keep_alive")
			return
		# ② 同一格：哪怕指针短暂掠过桥接带外侧，也续命（格子里"建筑左上角 vs 空地"不闪切）
		if String(_tooltip.call("current_source")) == "tile" and tile > 0 \
				and int(_tooltip.call("source_tile")) == tile:
			_tooltip.call("keep_alive")
	if tile <= 0:
		_reset_hover()
		# 悬停预览的连环说明交给管理器宽限关闭；点击锁定的旧浮窗照旧"点空白才收"。
		if _inspector_tile > 0 and not _inspector_locked:
			_close_inspector()
		return
	if tile != _hover_tile_id:
		_hover_tile_id = tile
		_hover_timer = 0.0
	_hover_timer += delta
	if _inspector_locked:
		# 已锁定：悬停不抢锁（换格要点一下才换，避免手抖把锁定的格换掉）
		return
	if _hover_timer + 1e-6 < HOVER_DEBOUNCE:
		return
	if tile == _inspector_tile:
		tile_hover_probe = "hover=1 lock=0 tile=%d" % tile
		return
	_show_tile_chain(tile)


func _reset_hover() -> void:
	_hover_tile_id = 0
	_hover_timer = 0.0
	tile_hover_probe = "hover=0 lock=%d tile=%d" % [1 if _inspector_locked else 0, _inspector_tile]


## 浮窗显示某一格。`lock=true` = 点击锁定（指针移开也不收）。
func _show_inspector(tile: int, lock: bool) -> void:
	if tile <= 0 or _handle == 0:
		return
	_inspector_tile = tile
	_inspector_locked = lock
	if _planning_scene != null and is_instance_valid(_planning_scene):
		_planning_scene.call("set_selected_tile", tile)
		_planning_scene.call("set_aim_tile", 0, "none")
	var info: Dictionary = _mdl.call("CampaignTileInfo", _handle, tile)
	if _hud != null and is_instance_valid(_hud):
		_hud.call("show_tile_detail", info, screen_pos_of_tile(tile))
	tile_probe = "tile=%d col=%d row=%d empty=%d star=%d units=%d placeable=%d" % [
		int(info.get("tile", 0)), int(info.get("col", -1)), int(info.get("row", -1)),
		1 if bool(info.get("empty", true)) else 0, int(info.get("star", 0)),
		int(info.get("garrison_total", 0)), 1 if bool(info.get("placeable", false)) else 0]
	tile_hover_probe = "hover=%d lock=%d tile=%d" % [0 if lock else 1, 1 if lock else 0, tile]


func _close_inspector() -> void:
	_inspector_tile = 0
	_inspector_locked = false
	_selected_tile = 0
	tile_probe = ""
	tile_hover_probe = ""
	if _planning_scene != null and is_instance_valid(_planning_scene):
		_planning_scene.call("set_selected_tile", 0)
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("hide_tile_detail"):
		_hud.call("hide_tile_detail")


## 手上有牌吗（单击选中 或 拖动 或 旧式武装建造）？—— 有的话浮窗一律让位。
## 牌堆检视弹窗开着也算"忙"：模态期间棋盘悬停与锁定浮窗全部让位。
## 悬停格子 → 连环说明（BATON_7）。纯空格只给 Level 1 轻量提示；有建筑给 Level 1 + Level 2。
func _show_tile_chain(tile: int) -> void:
	if _hud == null or not is_instance_valid(_hud) or _handle == 0 or tile <= 0:
		return
	var payload := tile_chain_payload(tile)
	if payload.is_empty():
		return
	var center := screen_pos_of_tile(tile)
	if center.x < 0.0:
		return
	_chain_tile = tile
	var anchor := Rect2(center - Vector2(72.0, 46.0), Vector2(144.0, 92.0))
	_hud.call("show_tile_chain", payload, anchor)
	tile_hover_probe = "hover=1 lock=0 tile=%d chain=1" % tile


## 棋盘格的说明数据（全部来自 Model 的 CampaignTileInfo / CampaignNeighborPreview，只读）。
func tile_chain_payload(tile: int) -> Dictionary:
	var info: Dictionary = _mdl.call("CampaignTileInfo", _handle, tile)
	if info.is_empty() or not bool(info.get("ok", false)):
		return {}
	if bool(info.get("empty", true)):
		return _empty_tile_payload(tile, info)
	return _building_tile_payload(tile, info)


func _building_tile_payload(tile: int, info: Dictionary) -> Dictionary:
	var bid := String(info.get("building", ""))
	var bdef: Dictionary = _building_defs.get(bid, {})
	var star := int(info.get("star", 0))
	var strategies: Array = info.get("tags", [])
	var strategy := String(info.get("tile_strategy", ""))
	var blocks: Array = []
	var strat_lines: Array[String] = []
	for raw in strategies:
		var sid := String(raw)
		if sid.is_empty() or not I18n.has("strategy." + sid + ".desc"):
			continue
		var line := "%s：%s" % [I18n.t("strategy." + sid), I18n.t("strategy." + sid + ".desc")]
		if not strat_lines.has(line):
			strat_lines.append(line)
	if strat_lines.is_empty() and not strategy.is_empty() and I18n.has("strategy." + strategy + ".desc"):
		strat_lines.append(I18n.t("strategy." + strategy + ".desc"))
	var strat_text := "\n".join(strat_lines) if not strat_lines.is_empty() else I18n.t("tooltip.tile.no_strategy")
	blocks.append({"header_key": "tooltip.tile.strategy_title", "text": strat_text})
	var rows: Array = []
	var layers: Dictionary = info.get("layers", {})
	for grant in layers.keys():
		var n := int(layers[grant])
		if n <= 0:
			continue
		var key := "tile.layer." + String(grant)
		rows.append({
			"name": I18n.t(key) if I18n.has(key) else String(grant),
			"stacks": n,
			"desc": I18n.t(key + ".desc") if I18n.has(key + ".desc") else "",
			"tone": "buff",
		})
	blocks.append({"header_key": "tooltip.tile.aura_title", "rows": rows,
		"empty_key": "tooltip.tile.no_aura"})
	var live: Array[String] = []
	var ua := int(info.get("units_add", 0))
	if ua > 0:
		live.append(I18n.t("tile.stat.units", {"n": ua}))
	var ra := int(round(float(info.get("range_add", 0.0))))
	if ra > 0:
		live.append(I18n.t("tile.stat.range", {"n": ra}))
	var garrison := int(info.get("garrison_total", 0))
	if garrison > 0:
		live.append(I18n.t("tile.stat.garrison", {"n": garrison}))
	if not live.is_empty():
		blocks.append({"header_key": "tooltip.tile.live_title", "text": "\n".join(live)})
	var cards: Array = []
	cards.append(_building_card(bid, star, strategy, bdef))
	var uid := _output_unit_of(bid)
	if not uid.is_empty():
		cards.append(TooltipData.unit_card(uid, maxi(star, 1), 0, _unit_defs,
			_chain_ctx.get("star_tiers", {}), _unit_card_vars(uid, star)))
	var sub := ""
	var sub_vars := {"star": star}
	var sub_strategy := strategy
	if sub_strategy.is_empty() and not strategies.is_empty():
		sub_strategy = String(strategies[0])
	if not sub_strategy.is_empty() and I18n.has("strategy." + sub_strategy):
		sub_vars["strategy"] = I18n.t("strategy." + sub_strategy)
		sub = I18n.t("tooltip.tile.building_subtitle", sub_vars)
	return {
		"source": "tile",
		"dir": 0,
		"tile": tile,
		"title_key": "building." + bid,
		"title": String(bdef.get("display_name", bid)),
		"title_vars": {},
		"subtitle": sub,
		"l1_blocks": blocks,
		"l2_title_key": "tooltip.tile.l2_title",
		"l2_cards": cards,
		"l2_notes": [],
	}


func _building_card(bid: String, star: int, strategy: String, bdef: Dictionary) -> Dictionary:
	var chip_key := "tooltip.building.no_chip"
	var chip_vars := {}
	var lines: Array = [I18n.t("tooltip.building.star", {"star": star})]
	# BATON_10：建筑卡只列策略名（极简）；机制细节留给 Level 1 的策略说明。
	for sid in (bdef.get("strategies", []) as Array):
		var sid_text := String(sid)
		if not I18n.has("strategy." + sid_text):
			continue
		var sd := _strategy_def(sid_text)
		var passive := String(sd.get("trigger_mode", "")) == "passive"
		var key := "tooltip.building.passive" if passive else "tooltip.building.strategy"
		lines.append(I18n.t(key, {"name": I18n.t("strategy." + sid_text)}))
		if chip_key == "tooltip.building.no_chip":
			chip_key = "strategy." + sid_text
	if not strategy.is_empty() and I18n.has("strategy." + strategy) and chip_key == "tooltip.building.no_chip":
		chip_key = "strategy." + strategy
	return {
		"mode": "building",
		"id": bid,
		"name_key": "building." + bid,
		"name": String(bdef.get("display_name", bid)),
		"name_vars": text_vars("building", bid),
		"icon": String(bdef.get("icon_path", "")),
		"star": star,
		"chip_key": chip_key,
		"chip_vars": chip_vars,
		"desc_key": "building." + bid + ".tip",
		"detail_lines": lines,
	}


## 策略表查一行（BATON_9：建筑只存 strategies[]，效果全在 tile_strategies）。
func _strategy_def(sid: String) -> Dictionary:
	if sid.is_empty():
		return {}
	var table: Dictionary = _planning.get("tile_strategies", {})
	for row in table.get("entries", []):
		var d: Dictionary = row
		if String(d.get("id", "")) == sid:
			return d
	return {}


## 建筑对应的代表单位（纯展示）：优先策略表的 display_unit，其次被动 bonus_spawn。
func _output_unit_of(bid: String) -> String:
	var bdef: Dictionary = _building_defs.get(bid, {})
	var trains: Array = bdef.get("trains", [])
	if not trains.is_empty():
		return String(trains[0])
	# 先看被动策略的额外兵种（地面军团 / 箭术专精），再退回主动策略的代表单位。
	for sid in (bdef.get("strategies", []) as Array):
		var sd := _strategy_def(String(sid))
		if String(sd.get("trigger_mode", "")) != "passive":
			continue
		for eff in (sd.get("effects", []) as Array):
			var op := String((eff as Dictionary).get("op", ""))
			var uid := String((eff as Dictionary).get("unit_id", ""))
			if op == "bonus_spawn" and not uid.is_empty():
				return uid
	for sid2 in (bdef.get("strategies", []) as Array):
		var sd2 := _strategy_def(String(sid2))
		var du := String(sd2.get("display_unit", ""))
		if not du.is_empty():
			return du
	return ""


## 纯空格：只给 Level 1（空格状态 + 相邻可用光环预览），不堆 Level 2。
func _empty_tile_payload(tile: int, info: Dictionary) -> Dictionary:
	var placeable := bool(info.get("placeable", false))
	var rows: Array = []
	var preview: Dictionary = _mdl.call("CampaignNeighborPreview", _handle, tile)
	for row in preview.get("tiles", []):
		var d: Dictionary = row
		var grant := String(d.get("grant", ""))
		if grant.is_empty():
			continue
		var key := "tile.layer." + grant
		var n := int(d.get("units_add", 0)) + int(d.get("range_add", 0))
		rows.append({
			"name": I18n.t(key) if I18n.has(key) else grant,
			"stacks": maxi(n, 1),
			"desc": I18n.t(key + ".desc") if I18n.has(key + ".desc") else "",
			"tone": "buff",
		})
	return {
		"source": "tile",
		"dir": 0,
		"tile": tile,
		"title_key": "tile.empty",
		"title": I18n.t("tile.empty"),
		"title_vars": {},
		"l1_blocks": [
			{"header_key": "tooltip.tile.empty_title",
				"text": I18n.t("tile.placeable") if placeable else I18n.t("tile.not_placeable")},
			{"header_key": "tooltip.tile.aura_title", "rows": rows,
				"empty_key": "tooltip.tile.no_aura"},
		],
		"l2_cards": [],
		"l2_notes": [],
	}


# ===========================================================================
# 战斗期单体聚焦（BATON_7）：鼠标下是哪一名单兵/塔 → MiniInfoCard + 旁侧详述
# ===========================================================================
## 只在不拖牌、不和说明面板抢指针时拾取；拾取用 Model 的 BattlePickWorld（side=-1 = 不限阵营）。
func _update_battle_focus(delta: float) -> void:
	if _active_scene != "battle" or phase_name != "battle" or _switching or _handle == 0:
		_focus_unit = -1
		return
	if _card_busy():
		_focus_unit = -1
		return
	if _tooltip != null and is_instance_valid(_tooltip) and bool(_tooltip.call("is_open")):
		if bool(_tooltip.call("pointer_in_hot")):
			return
		if String(_tooltip.call("current_source")) == "battle":
			# 已经开着的单体聚焦交给宽限关闭；指针移到别的实体上才换人
			pass
	# 指针位置优先读说明引擎自己记的那一份：Control 吃掉 unhandled_input 时 _mouse_pos 会停旧值。
	var pos := _mouse_pos
	if _tooltip != null and is_instance_valid(_tooltip):
		var mp: Vector2 = _tooltip.call("mouse_position")
		if mp.x > 0.0 or mp.y > 0.0:
			pos = mp
	if pos.x <= 0.0 and pos.y <= 0.0:
		return
	# 先用屏幕空间最近邻（与血条同一个 unproject，塔/单位都成立），再退回地面拾取。
	var id := _pick_unit_screen(pos)
	if id <= 0:
		var g := ground_at_screen(pos)
		id = int(_mdl.call("BattlePickWorld", _handle, g.x, g.z, -1, 1.1))
	if id <= 0:
		_focus_unit = -1
		return
	if id == _focus_unit:
		return
	if not _show_focus_for(id):
		_focus_unit = -1


func _show_focus_for(unit_id: int) -> bool:
	var row := _unit_row(unit_id)
	if row.is_empty() or not bool(row.get("alive", true)):
		return false
	var anchor := _focus_anchor(row)
	if anchor.size.x <= 0.0:
		return false
	var uid := String(row.get("unit_id", ""))
	var def: Dictionary = _unit_defs.get(uid, {})
	var star := maxi(int(row.get("star", 1)), 1)
	var hp := int(row.get("hp", 0))
	var hp_max := maxi(int(row.get("max_hp", 1)), 1)
	var atk := int(round(float(row.get("attack_value", 0.0))))
	var armor := float(row.get("armor_value", 0.0))
	var is_tower := bool(row.get("is_tower", false))
	var vars := _unit_card_vars(uid, star)
	var card := {
		"mode": "combat",
		"id": uid,
		"name_key": "unit." + uid,
		"name": String(row.get("display_name", uid)),
		"name_vars": vars,
		"icon": String(def.get("icon_path", "")),
		"star": star,
		"count": 0,
		"hp": hp,
		"hp_max": hp_max,
		"atk": atk,
		"armor": armor,
		"pop": _unit_pop_weight(row),
		"is_tower": is_tower,
		"desc_key": "unit." + uid + ".desc",
		"detail_lines": [],
	}
	var lines: Array = []
	lines.append(I18n.t("tooltip.focus.stats", {"hp": hp, "max": hp_max, "atk": atk, "armor": armor}))
	lines.append(I18n.t("tooltip.focus.tower") if is_tower else I18n.t("tooltip.focus.unit"))
	var statuses: Array = row.get("statuses", [])
	if statuses.is_empty():
		lines.append(I18n.t("tooltip.focus.no_status"))
	else:
		for raw in statuses:
			var st: Dictionary = raw
			var sid := String(st.get("id", ""))
			var n := int(st.get("stacks", 1))
			var meta: Dictionary = _status_meta.get(sid, {})
			var nm := String(meta.get("name", sid))
			lines.append("%s ×%d" % [nm, n] if n > 1 else nm)
	var detail := {
		"title_key": "unit." + uid,
		"title": String(row.get("display_name", uid)),
		"desc_key": "unit." + uid + ".desc",
		"desc_vars": vars,
		"lines": lines,
	}
	if _hud == null or not is_instance_valid(_hud):
		return false
	_hud.call("show_battle_focus", card, detail, anchor)
	_focus_unit = unit_id
	focus_card_probe = "id=%s star=%d pop=%d tower=%d" % [
		uid, star, int(card.get("pop", 0)), 1 if is_tower else 0]
	return true


## 屏幕空间最近邻：指针离哪名单兵/塔的头顶锚点最近（阈值按视口等比，40px @1080）。
## 与 单位血条.gd 用同一个 unproject_position，不新增规则，只做表现层命中。
func _pick_unit_screen(pos: Vector2) -> int:
	var cam := _active_camera()
	if cam == null:
		return -1
	var limit := 46.0 * maxf(get_viewport().get_visible_rect().size.y / 1080.0, 0.6)
	var best := -1
	var best_d := limit
	for raw in _view.get("units", []):
		var row: Dictionary = raw
		if not bool(row.get("alive", true)):
			continue
		var wp := Vector3(float(row.get("x", 0.0)), 0.8, float(row.get("z", 0.0)))
		if cam.is_position_behind(wp):
			continue
		var sp := cam.unproject_position(wp)
		var d := sp.distance_to(pos)
		if d < best_d:
			best_d = d
			best = int(row.get("id", -1))
	return best


func _unit_row(unit_id: int) -> Dictionary:
	for raw in _view.get("units", []):
		var row: Dictionary = raw
		if int(row.get("id", -1)) == unit_id:
			return row
	return {}


## 单位世界坐标 → 屏幕热区（以脚下为锚，外扩到身高；镜头背后直接放弃）。
func _focus_anchor(row: Dictionary) -> Rect2:
	var cam := _active_camera()
	if cam == null:
		return Rect2()
	var wp := Vector3(float(row.get("x", 0.0)), 0.9, float(row.get("z", 0.0)))
	if cam.is_position_behind(wp):
		return Rect2()
	var sp := cam.unproject_position(wp)
	return Rect2(sp - Vector2(34.0, 46.0), Vector2(68.0, 92.0))


func _close_tooltips(immediate: bool = true) -> void:
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("close_tooltips"):
		_hud.call("close_tooltips", immediate)
	_chain_tile = 0
	_focus_unit = -1


func _card_busy() -> bool:
	if armed_card != "":
		return true
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("is_card_busy"):
		if bool(_hud.call("is_card_busy")):
			return true
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("is_modal_open"):
		return bool(_hud.call("is_modal_open"))
	return false


## 牌堆检视（**只读**）：kind = draw / discard / exhaust。
## 桥按稳定展示序排好抽牌堆（防剧透），这里只做转发，不碰任何牌堆状态。
func pile_cards(kind: String) -> Dictionary:
	if _handle == 0 or _mdl == null:
		return {"ok": false}
	var data: Dictionary = _mdl.call("CampaignPiles", _handle)
	if not bool(data.get("ok", false)):
		return {"ok": false}
	var key := "draw"
	match kind:
		"discard":
			key = "discard"
		"exhaust":
			key = "exhaust"
	return {
		"ok": true,
		"kind": kind,
		"rows": data.get(key, []),
		"shuffled": kind == "draw" and bool(data.get("draw_shuffled", false)),
	}


## 截图钩子：往手牌里发一张指定定义的牌（奖励池里的 general / power 样例也能进手牌）。
func debug_grant_card(card_id: String) -> bool:
	if _handle == 0 or _mdl == null:
		return false
	var res: Dictionary = _mdl.call("CampaignDebugGrantCard", _handle, card_id)
	if not bool(res.get("ok", false)):
		return false
	_state = _mdl.call("CampaignInfo", _handle)
	_hand_sig_reset()
	_refresh(true)
	text_probes()
	return true


## BATON_9 截图钩子：给玩家/敌人本体挂一条 StS 状态（strength / weak / vulnerable …），
## 立刻刷新 HUD、敌人舞台与战场单位的头顶图标。正式玩法不会调它。
func debug_sts_preview(owner: String, status_id: String, stacks: int = 2) -> bool:
	if _handle == 0 or _mdl == null:
		return false
	var res: Dictionary = _mdl.call("CampaignDebugStatus", _handle, owner, status_id, stacks)
	if not bool(res.get("ok", false)):
		return false
	_state = _mdl.call("CampaignInfo", _handle)
	_view = _mdl.call("BattleSnapshot", _handle)
	_refresh(true)
	text_probes()
	return true


## 截图钩子：弹一条指定拒绝码的飘字（真实表现链：ActionToast + CP 闪红）。
func debug_show_reject(code: String) -> bool:
	if _hud == null or not is_instance_valid(_hud) or not _hud.has_method("debug_reject"):
		return false
	_hud.call("debug_reject", code)
	text_probes()
	return true


## 截图钩子：立刻收起牌堆检视弹窗（等价于按 Esc / 点遮罩 / 点关闭按钮）。
func debug_close_pile_viewer() -> bool:
	if _hud == null or not is_instance_valid(_hud) or not _hud.has_method("close_pile_viewer"):
		return false
	var ok := bool(_hud.call("close_pile_viewer"))
	_refresh(true)
	text_probes()
	return ok


# ===========================================================================
# 阶段切换（唯一入口）
# ===========================================================================
## 收牌最长时间：超过它无论 HUD 有没有回执都强行换场（防御"await 挂死"）
const CLOSE_WATCHDOG := 1.6


## HUD 的【结束规划】按钮只调这一个（= 请求收牌 → 收完再换场）。
func request_end_planning() -> void:
	begin_execution()


## 规划 → 战斗。**两段式**（2026-11-29 第 7 棒）：
## ① 立刻锁死规划：`phase_name = "battle"` + `_switching = true`，HUD 收到这次刷新后
##    开始把手牌一张张飞进弃牌堆（玩家看到的是"牌在收"）；
## ② HUD 等**所有牌落定 + 0.10s 拍**后回调 `confirm_end_planning()`，这时才压幕布换场。
## 不变式：幕布绝不会在还有牌飞在半空时压下来；空手走短拍，不会卡住。
func begin_execution() -> bool:
	if _handle == 0 or phase_name != "planning" or _switching or _closing:
		return false
	cancel_arm()
	cancel_selected_card()
	set_aim_tile(0, "none")
	_clear_tile_detail()
	_close_tooltips(true)
	phase_name = "battle"
	round_kind = "battle"
	status_text = ""
	_closing = true
	_close_watchdog = CLOSE_WATCHDOG
	_switching = true
	_refresh(true)
	# 没有 HUD（纯逻辑测试 / 无头推演）时没人接"收牌"这活，直接开门
	if _hud == null or not is_instance_valid(_hud) or not _hud.has_method("begin_end_planning"):
		confirm_end_planning()
	return true


## HUD 回执：手牌已经全部落进弃牌堆（或本来就是空手），现在才真正换场。
## 幂等：`_closing` 一置 false，重复回执 / 兜底秒表都变成空操作。
func confirm_end_planning() -> void:
	if not _closing:
		return
	_closing = false
	_close_watchdog = 0.0
	if _handle == 0:
		_switching = false
		return
	_switching = false
	_play_transition(func() -> void: _swap_to_battle())


## 收牌阶段的兜底推进（`_process` 里每帧调）：兜底秒表归零就强行确认。
func _tick_closing(delta: float) -> void:
	if not _closing:
		return
	_close_watchdog -= delta
	if _close_watchdog <= 0.0:
		push_warning("[battle] discard hand timeout, forcing scene switch")
		confirm_end_planning()


func _swap_to_battle() -> void:
	_close_tooltips(true)
	if _handle == 0:
		_switching = false
		return
	_mdl.call("CampaignEndPlanning", _handle)
	_mdl.call("CampaignBeginRound", _handle)
	_state = _mdl.call("CampaignInfo", _handle)
	_view = _mdl.call("BattleSnapshot", _handle)
	round_index = int(_state.get("round_index", 0))
	phase_left = _round_seconds
	battle_phase = String(_view.get("phase", ""))
	countdown_step = int(_view.get("countdown_step", 0))
	# 进战斗不继承规划期的选中（否则倒计时画面会挂着一块信息面板）
	_selected.clear()
	_selected_tile = 0
	_enter_battle_scene()
	_switching = false
	_play_intent_fx()
	_refresh(true)
## 本轮打完：结算 → 胜负就进 result；有分伤草稿就进 DamageAllocation；否则回规划重打。
## BATON_11：`animate=true` 时先播"幸存者原地化光团"（胜）或"敌方光团反击玩家头像"（败），
## 演完才进分伤 / 回规划；`animate=false` 是调试快进路径（不演过渡，直接换态）。
func _finish_round(animate: bool = true) -> void:
	if _switching:
		return
	_switching = true
	# 清场之前先把双方的屏幕位置抓下来 —— 光团要从"他们站的地方"升起来。
	_pending_orb_points = _survivor_screen_points()
	var loss_points := _enemy_raid_screen_points()
	var loss_hp_before := float(_view.get("player_hp", 0.0))
	var player_holds := _alive_entity_count(0) > 0
	var loss_wave := (not player_holds) and not loss_points.is_empty()
	# 结算前把现役记录全部标成"结算保留"：Model 清场后不再触发倒地/淡出。
	if _battle_scene != null and is_instance_valid(_battle_scene):
		_battle_scene.call("hold_on_settle")
	_mdl.call("CampaignSettleRound", _handle)
	_state = _mdl.call("CampaignInfo", _handle)
	_view = _mdl.call("BattleSnapshot", _handle)
	round_kind = "done"
	phase_left = 0.0
	var outcome := String(_state.get("outcome", ""))
	var alloc: Dictionary = _state.get("allocation", {})
	if animate and loss_wave:
		# 我方连人带塔被清光、敌方还有非塔幸存者：先演对称反击，绝不静默扣血。
		_start_loss_raid(loss_points, loss_hp_before)
		return
	if animate and bool(alloc.get("pending", false)) and not _alloc_entered \
			and not _pending_orb_points.is_empty():
		_alloc_entered = true
		_start_win_morph()
		return
	if outcome != "":
		_switching = false
		_enter_result()
		return
	if bool(alloc.get("pending", false)) and not _alloc_entered:
		_alloc_entered = true
		_switching = false
		_enter_allocation()
		return
	_switching = false
	status_text = I18n.t("battle.round.next", {"n": int(_state.get("round_index", 0)) + 1})
	_refresh(true)
	_play_transition(func() -> void: _swap_to_planning())


## 胜方：幸存非塔单兵原地化光团（3D 冻结/收缩/渐隐 + UI 光团同步浮现），
## 过渡结束后才把分伤界面铺开（光团不重新生成，避免"消失再出现"）。
func _start_win_morph() -> void:
	_settling_morph = true
	var points := _pending_orb_points
	var dur := Juice.settle_orb_emerge_duration()
	if _orb_layer != null and is_instance_valid(_orb_layer) and not points.is_empty():
		_orb_layer.call("spawn", points, Juice.morph_gold_color())
	if _battle_scene != null and is_instance_valid(_battle_scene):
		_battle_scene.call("begin_settle_morph", 0, true, dur)
	_pending_orb_points = []
	orb_morph_probe = "phase=morph orbs=%d dur=%.2f" % [points.size(), dur]
	_refresh(true)
	await get_tree().create_timer(dur, true, false, true).timeout
	while _debug_morph_hold:
		await get_tree().create_timer(0.1, true, false, true).timeout
	_settling_morph = false
	_switching = false
	_enter_allocation()


## 截图/自检钩子：把化光过渡停在当前帧（模型仍在、光团已浮现），直到 release。
func debug_hold_morph() -> bool:
	if not _settling_morph or _battle_scene == null or not is_instance_valid(_battle_scene):
		return false
	_debug_morph_hold = true
	_battle_scene.call("debug_pause_morph")
	return true


func debug_release_morph() -> void:
	_debug_morph_hold = false
	if _battle_scene != null and is_instance_valid(_battle_scene):
		_battle_scene.call("debug_resume_morph")


## 败方：敌方幸存非塔单位化身暗红光团 → 蓄力 → 错峰拖尾弧线飞撞左上角玩家头像。
## 每颗命中由 HUD 演（抖动/闪红/粒子/大号红字/血条实时扣减）；全部撞完停顿后
## 再切下一轮规划（若血量归零则进入战败结算）。
func _start_loss_raid(points: Array, hp_before: float) -> void:
	_loss_active = true
	_loss_hits = 0
	_loss_total = _sum_counts(points)
	_loss_hp_from = hp_before
	_loss_hp_to = float(_view.get("player_hp", 0.0))
	var dur := Juice.settle_orb_emerge_duration()
	var target := Vector2(96.0, 64.0)
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("player_avatar_rect"):
		var ar: Rect2 = _hud.call("player_avatar_rect")
		if ar.size.x > 0.0:
			target = ar.get_center()
	if _orb_layer != null and is_instance_valid(_orb_layer):
		_orb_layer.call("spawn_raid", points, target, Juice.morph_raid_color())
	if _battle_scene != null and is_instance_valid(_battle_scene):
		_battle_scene.call("begin_settle_morph", 1, false, dur)
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("set_hp_preview"):
		_hud.call("set_hp_preview", hp_before)
	loss_raid_probe = "state=charge orbs=%d hits=0/%d hp=%.0f->%.0f" % [
		points.size(), _loss_total, _loss_hp_from, _loss_hp_to]
	_refresh(true)
	await get_tree().create_timer(dur, true, false, true).timeout
	if _orb_layer == null or not is_instance_valid(_orb_layer):
		_on_loss_raid_done()
		return
	loss_raid_probe = "state=raid orbs=%d hits=0/%d hp=%.0f->%.0f" % [
		points.size(), _loss_total, _loss_hp_from, _loss_hp_to]
	_orb_layer.call("raid_run", Callable(self, "_on_loss_orb_hit"), Callable(self, "_on_loss_raid_done"))


## 一颗暗红光团命中玩家头像：预览血量 -1 + 头像完整受击反馈。
func _on_loss_orb_hit(n: int) -> void:
	if not _loss_active:
		return
	_loss_hits = n
	var hp_now := maxf(_loss_hp_from - float(n), _loss_hp_to)
	if _hud != null and is_instance_valid(_hud):
		if _hud.has_method("set_hp_preview"):
			_hud.call("set_hp_preview", hp_now)
		if _hud.has_method("player_avatar_hit_fx"):
			_hud.call("player_avatar_hit_fx", 1)
		if hp_now <= 0.0 and not _player_shattered_this_round:
			_player_shattered_this_round = true
			if _hud.has_method("player_avatar_shatter"):
				_hud.call("player_avatar_shatter")
			_hitstop(Juice.alloc_hitstop_big_sec())
	loss_raid_probe = "state=raid orbs=%d hits=%d/%d hp=%.0f->%.0f shatter=%d" % [
		_loss_total, _loss_hits, _loss_total, hp_now, _loss_hp_to,
		1 if _player_shattered_this_round else 0]
	_refresh(true)


## 全部暗红光团撞完 + settle 停顿：回到规划，或（血量归零）进入战败结算。
func _on_loss_raid_done() -> void:
	_loss_active = false
	if _orb_layer != null and is_instance_valid(_orb_layer):
		_orb_layer.call("clear")
	_switching = false
	loss_raid_probe = "state=done hits=%d/%d hp=%.0f->%.0f shatter=%d" % [
		_loss_hits, _loss_total, _loss_hp_from, _loss_hp_to,
		1 if _player_shattered_this_round else 0]
	var lethal := String(_state.get("outcome", "")) != "" \
		or float(_view.get("player_hp", 0.0)) <= 0.0
	if lethal:
		if not _player_shattered_this_round and _hud != null and is_instance_valid(_hud) \
				and _hud.has_method("player_avatar_shatter"):
			_player_shattered_this_round = true
			_hud.call("player_avatar_shatter")
		if _player_shattered_this_round:
			await get_tree().create_timer(Juice.settle_enemy_defeat_hold_sec(),
				true, false, true).timeout
		if _battle_scene != null and is_instance_valid(_battle_scene):
			_battle_scene.call("end_settle_hold", Juice.settle_unit_clear_fade_sec())
		_player_shattered_this_round = false
		if _hud != null and is_instance_valid(_hud) and _hud.has_method("clear_hp_preview"):
			_hud.call("clear_hp_preview")
		_enter_result()
		return
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("clear_hp_preview"):
		_hud.call("clear_hp_preview")
	status_text = I18n.t("battle.round.next", {"n": int(_state.get("round_index", 0)) + 1})
	_refresh(true)
	_play_transition(func() -> void: _swap_to_planning())


## 敌方幸存非塔单兵的屏幕坐标 + 它要化成的光团数（玩家战败反击演出用）。
func _enemy_raid_screen_points() -> Array:
	var out: Array = []
	var cam := _active_camera()
	if cam == null:
		return out
	for raw in _view.get("units", []):
		var u: Dictionary = raw
		if int(u.get("side", 0)) != 1:
			continue
		if not bool(u.get("alive", true)):
			continue
		if bool(u.get("is_tower", false)):
			continue
		var weight := _unit_pop_weight(u)
		if weight <= 0:
			continue
		var wp := Vector3(float(u.get("x", 0.0)), 1.10, float(u.get("z", 0.0)))
		if cam.is_position_behind(wp):
			continue
		out.append({"pos": cam.unproject_position(wp), "count": weight})
	return out


## 某一方还站着的实体数（含防御塔）——"我方场上是否还有人"的唯一判据。
func _alive_entity_count(side: int) -> int:
	var n := 0
	for raw in _view.get("units", []):
		var u: Dictionary = raw
		if int(u.get("side", 0)) != side:
			continue
		if bool(u.get("alive", true)):
			n += 1
	return n


func _sum_counts(points: Array) -> int:
	var n := 0
	for p in points:
		n += maxi(int((p as Dictionary).get("count", 0)), 1)
	return n


func _enter_result() -> void:
	_close_tooltips(true)
	phase_name = "result"
	status_text = _result_text()
	_alloc_entered = false
	# 结算收尾：此刻才统一清场（幸存模型凯旋发光 → 淡出）。
	if _battle_scene != null and is_instance_valid(_battle_scene):
		_battle_scene.call("end_settle_hold", Juice.settle_unit_clear_fade_sec())
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("clear_hp_preview"):
		_hud.call("clear_hp_preview")
	_refresh(true)
	if _run_active and not _run_reported and _run_host != null and is_instance_valid(_run_host):
		_run_reported = true
		var outcome := String(_state.get("outcome", ""))
		var hp := int(round(float(_view.get("player_hp", 0.0))))
		_run_host.call_deferred("on_battle_finished", outcome, hp)


# ===========================================================================
# 战后分伤（DamageAllocation 子阶段）
#   打赢 → 幸存单兵化成光点聚到池子 → 拖拽/数字分配 → 确认 → 光点撞头像扣血
# ===========================================================================
func _enter_allocation() -> void:
	_close_tooltips(true)
	phase_name = "allocation"
	_alloc_striking = false
	_alloc_auto_armed = false
	status_text = ""
	_refresh(true)
	var alloc: Dictionary = _state.get("allocation", {})
	# 2026-12-05 BATON_8：幸存单兵**原地**化作悬停金色光团（不再汇总到底部池子）。
	# BATON_11：胜利过渡已在 morph 开始时 spawn 过同一批光团 —— 这里只在"还没生成"时补，
	# 绝不能再 spawn 一次（spawn 会先 clear，光团会凭空消失一帧）。
	if _orb_layer != null and is_instance_valid(_orb_layer):
		if not _pending_orb_points.is_empty():
			_orb_layer.call("spawn", _pending_orb_points)
		_pending_orb_points = []
		_sync_allocation_orbs()
		orb_morph_probe = "phase=allocation %s" % String(_orb_layer.call("probe_text"))
	status_text = I18n.t("battle.alloc.begin", {"pool": int(alloc.get("pool", 0))})
	_refresh(true)


## 幸存我方单兵的屏幕坐标 + 该单兵要化成几颗光点（2026-11-28 第 6 棒）。
##
## 口径（**唯一**）：
##   · **防御塔（`is_tower`）不化光点** —— 塔是物理障碍，不是"打出去的能量"；
##   · 一名单兵化出 `pop_weight[star]` 颗光点（1 星 1 颗 / 2 星 2 颗 / 3 星 4 颗）；
##   · 坐标是**清场前**的世界位置投影（结算会抹掉实体，光点必须从他们站的地方升起）。
func _survivor_screen_points() -> Array:
	var out: Array = []
	var cam := _active_camera()
	if cam == null:
		return out
	for s in _view.get("units", []):
		var u: Dictionary = s
		if int(u.get("side", 0)) != 0:
			continue
		if not bool(u.get("alive", true)):
			continue
		if bool(u.get("is_tower", false)):
			continue
		var weight := _unit_pop_weight(u)
		if weight <= 0:
			continue
		out.append({
			"pos": cam.unproject_position(
				Vector3(float(u.get("x", 0.0)), 1.10, float(u.get("z", 0.0)))),
			"count": weight,
		})
	return out


## 一名单兵的 pop_weight（光点颗数）。数据来自 units.json，界面不自己猜。
func _unit_pop_weight(u: Dictionary) -> int:
	var def: Dictionary = _unit_defs.get(String(u.get("unit_id", "")), {})
	var arr: Array = def.get("pop_weight", [])
	if arr.is_empty():
		return 0
	var idx := clampi(int(u.get("star", 1)) - 1, 0, arr.size() - 1)
	return maxi(int(round(float(arr[idx]))), 0)


## 拖光点 / [−][+] 的唯一入口：单笔 ±1（Model 拒绝时只弹一句，不改状态）
func _on_alloc_step(index: int, delta: int) -> void:
	if phase_name != "allocation" or _alloc_striking:
		return
	if delta < 0 and _alloc_amount(index) <= 0:
		return
	var res: Dictionary = _mdl.call("CampaignAllocateAdd", _handle, index, delta)
	if not bool(res.get("ok", false)):
		status_text = I18n.t("battle.reason." + String(res.get("reason", "blocked")))
	_state = _mdl.call("CampaignInfo", _handle)
	_arm_allocation_auto()
	_refresh(true)


## [全砸]：把这个敌人喂满后**立刻发射**（BATON_14 模式 B）；index < 0 = 灌满全部再齐射。
func _on_alloc_fill(index: int) -> void:
	if phase_name != "allocation" or _alloc_striking:
		return
	if index < 0:
		var all_res: Dictionary = _mdl.call("CampaignAllocateAll", _handle)
		if not bool(all_res.get("ok", false)):
			status_text = I18n.t("battle.reason." + String(all_res.get("reason", "blocked")))
		_state = _mdl.call("CampaignInfo", _handle)
		_refresh(true)
		_confirm_allocation()
		return
	var res: Dictionary = _mdl.call("CampaignAllocateFill", _handle, index)
	if not bool(res.get("ok", false)):
		status_text = I18n.t("battle.reason." + String(res.get("reason", "blocked")))
		_state = _mdl.call("CampaignInfo", _handle)
		_refresh(true)
		return
	_state = _mdl.call("CampaignInfo", _handle)
	_refresh(true)
	_fire_target(index)


## 2026-12-05 BATON_8：分伤输入全部收口在这里（只有 allocation 态会进）。
##   · 左键拖拽空白 = RTS 框选（半透明暗金矩形）
##   · 左键单击光团 = 单选；双击 = 全选；Shift = 追加
##   · 选中后移动 = 动态贝塞尔瞄准箭头；左键点敌人头像/区域 = 把这批光团打给它
##   · 右键 = 取消选择；没有选择时右键 = 清空整份草稿（所有光团退回待分配）
func _allocation_input(event: InputEvent) -> void:
	if _alloc_striking:
		return
	if _orb_layer == null or not is_instance_valid(_orb_layer):
		return
	if event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		if mb.button_index == MOUSE_BUTTON_RIGHT and mb.pressed:
			if int(_orb_layer.call("selected_count")) > 0:
				_orb_layer.call("clear_selection")
				_clear_aim()
			else:
				_mdl.call("CampaignAllocateClear", _handle)
				_state = _mdl.call("CampaignInfo", _handle)
				_refresh(true)
			return
		if mb.button_index != MOUSE_BUTTON_LEFT:
			return
		if mb.pressed:
			if mb.double_click:
				var all := int(_orb_layer.call("select_all"))
				if all > 0:
					_begin_aim(mb.position)
				return
			var picked := int(_orb_layer.call("pick_at", mb.position))
			if picked >= 0:
				_orb_layer.call("select_orb", picked, not mb.shift_pressed)
				_begin_aim(mb.position)
				return
			_alloc_boxing = true
			_orb_layer.call("begin_box", mb.position)
			return
		if _alloc_boxing:
			_alloc_boxing = false
			var rect: Rect2 = _orb_layer.call("end_box")
			if rect.size.length() < 10.0:
				_orb_layer.call("clear_selection")
				_clear_aim()
			else:
				_orb_layer.call("select_rect", rect, mb.shift_pressed)
				_orb_layer.call("keep_box", rect)
				_begin_aim(mb.position)
			return
		var slot := _slot_at_screen(mb.position)
		if slot >= 0 and int(_orb_layer.call("selected_count")) > 0:
			# 鼠标松开落在敌人格（头像热区之外的血条/名字）也立刻发射，
			# 与头像点击走同一条零延迟入口；框选松手不会走到这里。
			_on_enemy_avatar_clicked(slot)
		return
	if event is InputEventMouseMotion:
		var mm := event as InputEventMouseMotion
		if _alloc_boxing:
			_orb_layer.call("update_box", mm.position)
			return
		if int(_orb_layer.call("selected_count")) > 0:
			var slot2 := _slot_at_screen(mm.position)
			_orb_layer.call("aim", true, mm.position, slot2 >= 0)
			_set_aim_target(slot2)


## 截图钩子：摆出"RTS 框选 + 瞄准箭头"的姿态（走的是输入同一条公开函数，不改 Model）。
## 框选矩形会留下淡金色"选区余晖"，与箭头、敌人分配器可以同屏。
func debug_alloc_box_select() -> bool:
	if phase_name != "allocation" or _alloc_striking:
		return false
	if _orb_layer == null or not is_instance_valid(_orb_layer):
		return false
	var b: Rect2 = _orb_layer.call("bounds")
	if b.size.x <= 1.0 and b.size.y <= 1.0:
		return false
	var from := b.position - Vector2(110.0, 90.0)
	var to := b.end + Vector2(110.0, 90.0)
	var rect := Rect2(from, to - from).abs()
	_orb_layer.call("begin_box", from)
	_orb_layer.call("update_box", to)
	_orb_layer.call("end_box")
	var n := int(_orb_layer.call("select_rect", rect, false))
	if n <= 0:
		return false
	_orb_layer.call("keep_box", rect)
	var aim_to := Vector2(to.x, to.y)
	if _enemy_bar != null and is_instance_valid(_enemy_bar):
		var c: Vector2 = _enemy_bar.call("slot_center", 0)
		if c.x >= 0.0:
			aim_to = c
	_orb_layer.call("aim", true, aim_to, true)
	_set_aim_target(0)
	alloc_orb_probe = String(_orb_layer.call("probe_text"))
	return true


## BATON_14 Mode A：左键点敌人头像 = 把当前选中/已锁定的这 N 颗**立刻发射**。
## 防呆：目标只剩 cap 空间时只发射装得下的颗数，多余光团留在原地继续选，
##      绝不把整批吞掉（点完必须零延迟开火，不允许等移开/等 0.55s 自动确认）。
func _on_enemy_avatar_clicked(index: int) -> void:
	if phase_name != "allocation" or _alloc_striking:
		return
	var alloc: Dictionary = _state.get("allocation", {})
	var amount := _alloc_amount(index)
	var row := _alloc_row(index)
	if row.is_empty() or not bool(row.get("alive", false)):
		return
	var cap_left := maxi(int(row.get("cap", 0)) - amount, 0)
	var remaining := int(alloc.get("remaining", 0))
	var selected := int(_orb_layer.call("selected_count")) if _orb_layer != null else 0
	var want := mini(mini(selected, cap_left), remaining)
	if want > 0:
		var add: Dictionary = _mdl.call("CampaignAllocateAdd", _handle, index, want)
		if not bool(add.get("ok", false)):
			status_text = I18n.t("battle.reason." + String(add.get("reason", "blocked")))
			_state = _mdl.call("CampaignInfo", _handle)
			_refresh(true)
			return
		_state = _mdl.call("CampaignInfo", _handle)
		_sync_allocation_orbs()
		_refresh(true)
	# 已锁定的这 N 颗立即点火；没有可发射的点数时保持原地待命（不误触别的分支）。
	if _alloc_amount(index) > 0:
		_fire_target(index)


func _alloc_row(index: int) -> Dictionary:
	var alloc: Dictionary = _state.get("allocation", {})
	for r in alloc.get("rows", []):
		var row: Dictionary = r
		if int(row.get("index", -1)) == index:
			return row
	return {}


## 分批点杀：只把这一名敌人已锁定的光团发射出去（Model 立即落账，UI 按撞击逐颗扣血）。
func _fire_target(index: int) -> bool:
	if phase_name != "allocation" or _alloc_striking:
		return false
	if _alloc_amount(index) <= 0:
		return false
	var res: Dictionary = _mdl.call("CampaignConfirmAllocationBatch", _handle, index)
	if not bool(res.get("ok", false)):
		status_text = I18n.t("battle.reason." + String(res.get("reason", "blocked")))
		_state = _mdl.call("CampaignInfo", _handle)
		_refresh(true)
		return false
	alloc_confirms += 1
	_alloc_auto_armed = false
	_pending_state = res.get("info", {})
	_alloc_striking = true
	_hit_rows.clear()
	_fill_hit_rows(res.get("applied", []))
	_clear_aim()
	if _enemy_bar != null and is_instance_valid(_enemy_bar):
		_enemy_bar.call("begin_strike_lock")
	_refresh(true)
	if _orb_layer != null and is_instance_valid(_orb_layer):
		_orb_layer.call("strike", Callable(self, "_on_orb_hit"),
			Callable(self, "_after_allocation"), [index])
	else:
		_after_allocation()
	return true


## 把 Model 的 applied 行转成"每颗光团该扣多少"的运行计划。
func _fill_hit_rows(applied: Array) -> void:
	for raw in applied:
		var h: Dictionary = raw
		var idx := int(h.get("index", -1))
		if idx < 0:
			continue
		var hp_lost := int(h.get("hp_lost", 0))
		_hit_rows[idx] = {
			"requested": int(h.get("requested", 0)),
			"left": int(h.get("requested", 0)),
			"hp_lost": hp_lost,
			"hp_left": hp_lost,
			"block_absorbed": int(h.get("block_absorbed", 0)),
			"killed": bool(h.get("killed", false)),
		}


func _begin_aim(pos: Vector2) -> void:
	if _orb_layer == null:
		return
	var slot := _slot_at_screen(pos)
	_orb_layer.call("aim", true, pos, slot >= 0)
	_set_aim_target(slot)


func _clear_aim() -> void:
	if _orb_layer != null and is_instance_valid(_orb_layer):
		_orb_layer.call("aim", false, Vector2.ZERO, false)
	_set_aim_target(-1)


func _set_aim_target(index: int) -> void:
	if _enemy_bar != null and is_instance_valid(_enemy_bar):
		_enemy_bar.call("set_aim_target", index)


## 每 0.1s 刷新时，把 Model 的分配数反向同步成"哪几颗光团已锁定"（界面不维护第二份数）。
func _sync_allocation_orbs() -> void:
	if _orb_layer == null or not is_instance_valid(_orb_layer) or _alloc_striking:
		return
	var rows: Array = _state.get("allocation", {}).get("rows", [])
	_orb_layer.call("sync_rows", rows)
	var map := {}
	for r in rows:
		var d: Dictionary = r
		var idx := int(d.get("index", -1))
		if idx < 0 or not bool(d.get("alive", true)):
			continue
		var c := Vector2(-1, -1)
		if _enemy_bar != null and is_instance_valid(_enemy_bar):
			c = _enemy_bar.call("slot_center", idx)
		if c.x >= 0.0:
			map[idx] = c
	_orb_layer.call("set_targets", map)
	alloc_orb_probe = String(_orb_layer.call("probe_text"))


## 所有光团都分配完 → 自动轰击（"一键速通"）。只由玩家操作触发，调试钩子不触发。
func _arm_allocation_auto() -> void:
	_alloc_auto_armed = true
	_try_auto_confirm()


func _try_auto_confirm() -> void:
	if not _alloc_auto_armed or _alloc_striking or phase_name != "allocation":
		return
	var alloc: Dictionary = _state.get("allocation", {})
	if int(alloc.get("remaining", 0)) > 0:
		return
	_alloc_auto_armed = false
	var wait: float = Juice.alloc_auto_confirm_sec()
	if wait <= 0.0:
		_confirm_allocation()
		return
	await get_tree().create_timer(wait, true, false, true).timeout
	if phase_name == "allocation" and not _alloc_striking:
		_confirm_allocation()


func _slot_at_screen(pos: Vector2) -> int:
	if _enemy_bar == null or not is_instance_valid(_enemy_bar):
		return -1
	# 分伤时用"整格"命中（头像 / 血条 / 名字 / 分配条都算指向这名敌人）
	if phase_name == "allocation" and _enemy_bar.has_method("slot_under_cell"):
		return int(_enemy_bar.call("slot_under_cell", pos))
	return int(_enemy_bar.call("slot_at_screen", pos))


func _alloc_amount(index: int) -> int:
	var alloc: Dictionary = _state.get("allocation", {})
	for r in alloc.get("rows", []):
		var row: Dictionary = r
		if int(row.get("index", -1)) == index:
			return int(row.get("amount", 0))
	return 0


## 确认轰击：Model 先校验（超分配 / 已阵亡 / 没分完一律拒绝），通过才演连珠。
## 血条在**第一颗**光团命中那一帧才换快照 —— 因果顺序必须是"撞到 → 掉血"。
func _confirm_allocation() -> void:
	if phase_name != "allocation" or _alloc_striking:
		return
	var res: Dictionary = _mdl.call("CampaignConfirmAllocation", _handle)
	if not bool(res.get("ok", false)):
		status_text = I18n.t("battle.reason." + String(res.get("reason", "blocked")))
		_refresh(true)
		return
	alloc_confirms += 1
	_alloc_auto_armed = false
	_pending_state = res.get("info", {})
	_alloc_striking = true
	_hit_rows.clear()
	_fill_hit_rows(res.get("applied", []))
	_clear_aim()
	if _enemy_bar != null and is_instance_valid(_enemy_bar):
		_enemy_bar.call("begin_strike_lock")
	_refresh(true)                       # 状态条/分配条此刻收起，光团开始蓄力
	if _orb_layer != null and is_instance_valid(_orb_layer):
		_orb_layer.call("strike", Callable(self, "_on_orb_hit"), Callable(self, "_after_allocation"))
	else:
		_after_allocation()


## 每颗光团命中：音画同步扣 1 点 display_hp + 白血追赶条 + 跳跃字。
## 不在这里换整份 Model 快照 —— 撞到几颗就扣几点，最后一颗才裂开头像。
func _on_orb_hit(index: int) -> void:
	if index < 0:
		return
	var row: Dictionary = _hit_rows.get(index, {})
	if row.is_empty():
		return
	var first := int(row.get("left", 1)) >= int(row.get("requested", 1))
	row["left"] = int(row.get("left", 1)) - 1
	var display := 0
	var did_damage := false
	if int(row.get("hp_left", 0)) > 0:
		row["hp_left"] = int(row.get("hp_left", 0)) - 1
		did_damage = true
		if _enemy_bar != null and is_instance_valid(_enemy_bar):
			display = int(_enemy_bar.call("orb_damage", index, 1))
			_enemy_bar.call("hit_tick", index)
	_hit_rows[index] = row
	if _enemy_bar == null or not is_instance_valid(_enemy_bar):
		return
	# 第一颗撞上给"重接触"（大闪/大爆裂），但不把整段伤害提前结算；
	# 连珠余势只做轻反馈，顿帧只留给第一击与击杀瞬间。
	if first:
		_hitstop(Juice.alloc_hitstop_sec())
		_enemy_bar.call("hit", index, 0, int(row.get("block_absorbed", 0)), false)
	elif not did_damage:
		_enemy_bar.call("orb_hit", index)
	if did_damage and display <= 0 and bool(row.get("killed", false)):
		_enemy_bar.call("shatter", index, _defeat_text(index))
		_enemy_shattered_this_round = true
		_hitstop(Juice.alloc_hitstop_big_sec())
	if _enemy_bar.has_method("shatter_probe"):
		enemy_shatter_probe = String(_enemy_bar.call("shatter_probe"))


func _defeat_text(index: int) -> String:
	var enemies: Array = _state.get("enemies", [])
	if index < 0 or index >= enemies.size():
		return ""
	var key := String((enemies[index] as Dictionary).get("defeat_bubble_key", ""))
	if key.is_empty():
		return ""
	return I18n.t(key)


## 真·顿帧：整帧冻结一小段（用忽略 time_scale 的计时器计时，保证时长精确）。
func _hitstop(sec: float) -> void:
	if sec <= 0.0:
		return
	_hitstop_token += 1
	var my := _hitstop_token
	Engine.time_scale = Juice.alloc_hitstop_scale()
	await get_tree().create_timer(sec, true, false, true).timeout
	if my == _hitstop_token:
		Engine.time_scale = 1.0


## 一批光团落定：换上新快照，解锁血条；还有剩余点数就留在分伤态继续点杀，
## 否则进入收尾（若有裂开/遗言，先停 enemy_defeat_hold_sec 再弹结果/战利品）。
func _after_allocation() -> void:
	_alloc_striking = false
	_alloc_auto_armed = false
	Engine.time_scale = 1.0
	if _enemy_bar != null and is_instance_valid(_enemy_bar):
		_enemy_bar.call("end_strike_lock")
	if not _pending_state.is_empty():
		_state = _pending_state
		_pending_state = {}
		_view = _mdl.call("BattleSnapshot", _handle)
	var alloc: Dictionary = _state.get("allocation", {})
	var remaining := int(alloc.get("remaining", 0))
	var pending := bool(alloc.get("pending", false))
	var outcome := String(_state.get("outcome", ""))
	if outcome != "" or not pending or remaining <= 0:
		await _finalize_settlement()
		return
	# 分批点杀继续：光团不重建、不消失；清掉这次的选择，让玩家接着框/点下一只。
	if _orb_layer != null and is_instance_valid(_orb_layer):
		_orb_layer.call("clear_selection")
	_clear_aim()
	_sync_allocation_orbs()
	_refresh(true)


## 收尾：遗言停留 → 统一清场幸存模型 → 下一轮 / 结果。
func _finalize_settlement() -> void:
	if _enemy_shattered_this_round or _player_shattered_this_round:
		await get_tree().create_timer(Juice.settle_enemy_defeat_hold_sec(),
			true, false, true).timeout
	if _battle_scene != null and is_instance_valid(_battle_scene):
		_battle_scene.call("end_settle_hold", Juice.settle_unit_clear_fade_sec())
	_enemy_shattered_this_round = false
	_alloc_entered = false
	if String(_state.get("outcome", "")) != "":
		_enter_result()
		return
	if _orb_layer != null and is_instance_valid(_orb_layer):
		_orb_layer.call("clear")
	status_text = I18n.t("battle.round.next", {"n": int(_state.get("round_index", 0)) + 1})
	_refresh(true)
	_play_transition(func() -> void: _swap_to_planning())


## 战斗开场那一下的意图图标反馈（盾 / 强化 / 负面）。
func _play_intent_fx() -> void:
	if _enemy_bar == null or not is_instance_valid(_enemy_bar):
		return
	var fx: Dictionary = _mdl.call("CampaignDrainIntentFx", _handle)
	for e in fx.get("events", []):
		var ev: Dictionary = e
		var idx := _enemy_index(String(ev.get("enemy_id", "")))
		if idx >= 0:
			_enemy_bar.call("flash_intent", idx, ev)


func _enemy_index(enemy_id: String) -> int:
	var enemies: Array = _state.get("enemies", [])
	for i in enemies.size():
		var e: Dictionary = enemies[i]
		if String(e.get("id", "")) == enemy_id:
			return i
	return -1


func _swap_to_planning() -> void:
	_close_tooltips(true)
	if _handle == 0:
		_switching = false
		return
	_mdl.call("CampaignBeginPlanning", _handle)
	_state = _mdl.call("CampaignInfo", _handle)
	_view = _mdl.call("BattleSnapshot", _handle)
	phase_name = "planning"
	round_kind = ""
	round_index = int(_state.get("round_index", 0))
	phase_left = _round_seconds
	_closing = false
	_close_watchdog = 0.0
	_selected.clear()
	armed_card = ""
	_selected_tile = 0
	_alloc_entered = false
	_alloc_striking = false
	_loss_active = false
	_settling_morph = false
	_debug_morph_hold = false
	_loss_hits = 0
	_loss_total = 0
	_enemy_shattered_this_round = false
	_player_shattered_this_round = false
	if _orb_layer != null and is_instance_valid(_orb_layer):
		_orb_layer.call("clear")
	_enter_planning_scene()
	_switching = false
	_refresh(true)
	_maybe_play_enemy_drop()


func _result_text() -> String:
	var outcome := String(_state.get("outcome", ""))
	var has_enemies := not (_state.get("enemies", []) as Array).is_empty()
	if outcome == "win":
		return I18n.t("battle.result.win_enemies") if has_enemies else I18n.t("battle.result.win")
	if outcome == "lose":
		return I18n.t("battle.result.lose")
	if outcome == "draw":
		return I18n.t("battle.result.draw")
	return I18n.t("battle.result.timeout")


# ===========================================================================
# 刷新 / 探针
# ===========================================================================
func _refresh(force: bool) -> void:
	selected_count = _selected.size()
	player_hp = float(_view.get("player_hp", 0.0))
	enemy_hp = float(_view.get("enemy_hp", 0.0))
	army_units = int(_state.get("army_units", 0))
	round_index = int(_state.get("round_index", 0))
	live_units = 0
	tower_units = 0
	tower_units_player = 0
	tower_units_enemy = 0
	for _sq in _view.get("units", []):
		live_units += 1
		var _u: Dictionary = _sq
		if bool(_u.get("is_tower", false)) and bool(_u.get("alive", true)):
			tower_units += 1
			if int(_u.get("side", 0)) == 0:
				tower_units_player += 1
			else:
				tower_units_enemy += 1
	built_count = (_arena.get("player_buildings", []) as Array).size()

	var active_camera: Camera3D = null
	if _active_scene == "planning" and _planning_scene != null and is_instance_valid(_planning_scene):
		# 迷你防御塔：先同步摆位，再刷新（塔层自己按签名差量增删）。
		_planning_scene.call("set_tower_marks", _state.get("planned_tower_marks", []))
		_planning_scene.call("refresh", _view, _selected)
		mini_tower_probe = String(_planning_scene.call("mini_tower_text"))
		mini_tower_first = String(_planning_scene.call("mini_tower_first"))
		model_instances = int(_planning_scene.call("model_instance_count"))
		space_probe = String(_planning_scene.call("space_text"))
		terrain_probe = String(_planning_scene.call("terrain_text"))
		board_probe = String(_planning_scene.call("board_text"))
		aim_probe = String(_planning_scene.call("aim_text"))
		anim_report = String(_planning_scene.call("anim_text"))
		tracer_probe = String(_planning_scene.call("tracer_text"))
		tracer_min_y = float(_planning_scene.call("tracer_min_y"))
		tracer_peak_y = float(_planning_scene.call("tracer_peak_y"))
		active_camera = _planning_scene.get("camera").get("camera")
	elif _active_scene == "battle" and _battle_scene != null and is_instance_valid(_battle_scene):
		_battle_scene.call("refresh", _view, _selected)
		model_instances = int(_battle_scene.call("model_instance_count"))
		anim_report = String(_battle_scene.call("anim_text"))
		tracer_probe = String(_battle_scene.call("tracer_text"))
		tracer_min_y = float(_battle_scene.call("tracer_min_y"))
		tracer_peak_y = float(_battle_scene.call("tracer_peak_y"))
		tower_scale_probe = String(_battle_scene.call("tower_text"))
		terrain_probe = String(_battle_scene.call("terrain_text"))
		settle_morph_probe = String(_battle_scene.call("settle_morph_text"))
		active_camera = _battle_scene.get("camera").get("camera")
	real_models = 1 if model_instances > 0 else 0

	if _blood != null and is_instance_valid(_blood):
		# 血条的贴地口径与模型一致：两个场景都用自己地形节点的 height_at（切场景时自动换）。
		_blood.call("set_ground", _active_ground())
		_blood.call("set_defs", _unit_defs)
		_blood.call("set_view", _view, active_camera, _selected, _status_meta, _talent_meta)
		status_chips = int(_blood.call("chip_count"))
		talent_chips = int(_blood.call("talent_count"))
		combat_badges = int(_blood.call("badge_count"))
		unit_iface_probe = String(_blood.call("iface_probe"))
	if _countdown != null and is_instance_valid(_countdown):
		_countdown.call("update_state", String(_view.get("phase", "")),
			int(_view.get("countdown_step", 0)), float(_view.get("countdown_left", 0.0)))
	_refresh_enemies()
	if _hud != null and is_instance_valid(_hud):
		if force or _hud_tick >= 0.1:
			_hud.call("refresh", _state, _view, phase_name, phase_left, _selected.size(), _extra_hud())
			_hud_tick = 0.0
	text_probes()
	visual_probe = "space[%s] terrain[%s] board[%s] visual_ok=%d" % [
		space_probe, terrain_probe, board_probe, 1 if _visual_ok() else 0]
	if phase_name == "planning" and _planning_scene != null and is_instance_valid(_planning_scene):
		var fm: Dictionary = _planning_scene.call("framing_measure", _hud_rects())
		var fr: Dictionary = fm.get("framing", {})
		planning_probe = "all_18=%d bad_zone=%d overlap=%d aim=%d corners=%d dist=%.1f dz=%.1f" % [
			1 if bool(fm.get("ok", false)) else 0, int(fm.get("bad_zone", -1)),
			int(fm.get("bad_overlap", -1)), int(fm.get("bad_aim", -1)),
			1 if bool(fm.get("corners_on_ground", false)) else 0,
			float(fr.get("dist", 0.0)), float(fr.get("dz", 0.0))]


## 纯文本探针（每帧刷，很便宜）：场景/转场/手牌。
func text_probes() -> void:
	hand_count = int(_state.get("hand_count", 0))
	planned_towers = int(_state.get("planned_towers", 0))
	draw_count = int(_state.get("draw_pile", 0))
	discard_count = int(_state.get("discard_pile", 0))
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("probe_text"):
		hand_probe = String(_hud.call("probe_text"))
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("toast_probe"):
		toast_probe = String(_hud.call("toast_probe"))
	scene_probe = "active=%s switching=%d" % [_active_scene, 1 if _switching else 0]
	if _transition != null and is_instance_valid(_transition):
		transition_probe = String(_transition.call("probe"))
	# BATON_9：本体状态图标读数必须在 HUD / 敌人舞台都吃进最新快照之后再读。
	var pstat := 0
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("player_status_count"):
		pstat = int(_hud.call("player_status_count"))
	var estat := 0
	if _enemy_bar != null and is_instance_valid(_enemy_bar) and _enemy_bar.has_method("status_count_at"):
		estat = int(_enemy_bar.call("status_count_at", 0))
	sts_probe = "pstat=%d estat=%d" % [pstat, estat]


## 右侧敌人舞台的"安全底边"：右下角按钮群（结束规划/弃牌堆/倍速）真实顶边 - 8px。
## 按钮群在 VBox 里是底对齐，面板本身 256px 高但上半是空气 —— 按面板矩形算会白白缩掉舞台。
func _enemy_safe_bottom() -> float:
	var y: float = get_viewport().get_visible_rect().size.y - 12.0
	if _hud == null or not is_instance_valid(_hud):
		return y
	for n in ["EndTurnPanel", "DiscardDock", "SpeedButton", "RestartButton"]:
		var c := _hud.find_child(String(n), true, false) as Control
		if c != null and c.is_visible_in_tree():
			y = minf(y, c.get_global_rect().position.y - 8.0)
	return y


## 敌人本体栏 / 分伤面板 / 光点层的一次性同步（三态共用同一份 InfoDict）。
func _refresh_enemies() -> void:
	var enemies: Array = _state.get("enemies", [])
	var alloc: Dictionary = _state.get("allocation", {})
	if _tooltip != null and is_instance_valid(_tooltip):
		tooltip_probe = String(_tooltip.call("probe_text"))
	if _enemy_bar != null and is_instance_valid(_enemy_bar):
		_enemy_bar.call("set_enemies_cache", enemies)
		if _enemy_bar.has_method("set_safe_bottom"):
			_enemy_bar.call("set_safe_bottom", _enemy_safe_bottom())
		_enemy_bar.call("set_unit_names", _unit_names)
		# 光团已经在飞：分配条/确认键立刻收起（它们只属于"还在分配"的那一态）
		_enemy_bar.call("apply", enemies, alloc, "allocation_strike" if _alloc_striking else phase_name)
		enemy_probe = String(_enemy_bar.call("probe_text"))
		if _enemy_bar.has_method("drop_probe"):
			enemy_drop_probe = String(_enemy_bar.call("drop_probe"))
		if _enemy_bar.has_method("shatter_probe"):
			enemy_shatter_probe = String(_enemy_bar.call("shatter_probe"))
	if _alloc_panel != null and is_instance_valid(_alloc_panel):
		var panel_phase := phase_name
		if _alloc_striking:
			panel_phase = "allocation_strike"
		elif phase_name == "allocation" and not bool(alloc.get("pending", false)):
			panel_phase = "battle"
		_alloc_panel.call("apply", alloc, panel_phase)
		alloc_probe = String(_alloc_panel.call("probe_text"))
		if panel_phase == "allocation":
			_sync_allocation_orbs()


func _visual_ok() -> bool:
	if _active_scene != "planning":
		# 战斗地图的验收只看"平整 + 有兵 + 有石台"，草地探针不适用
		return terrain_probe.contains("flat=1") and model_instances > 0
	if not terrain_probe.contains("shader=1") or not terrain_probe.contains("tex=4"):
		return false
	if not terrain_probe.contains("atlas=2") or terrain_probe.contains("matmap=0"):
		return false
	if not board_probe.contains("ok=1"):
		return false
	if space_probe.contains("n=0"):
		return true
	return space_probe.contains("space_ok=1")


func _intent_text() -> String:
	var name := String(_encounter.get("faction_display", _encounter.get("display_name", "")))
	if phase_name == "result":
		return I18n.t("battle.intent.done", {"name": name})
	return I18n.t("battle.intent.short", {"name": name, "n": _wave_count(round_index)})


func _intent_icons() -> Array:
	var out: Array = []
	if phase_name == "result":
		return out
	var counts := {}
	var order: Array[String] = []
	var enemies: Array = _state.get("enemies", [])
	if not enemies.is_empty():
		# 多敌人本体：明牌 = 各本体 attack 意图的出兵清单（和战斗里真正出场的一模一样）
		for e in enemies:
			var it: Dictionary = (e as Dictionary).get("intent", {})
			for sq in it.get("squads", []):
				var sid := String((sq as Dictionary).get("unit", ""))
				if sid.is_empty():
					continue
				if not counts.has(sid):
					counts[sid] = 0
					order.append(sid)
				counts[sid] = int(counts[sid]) + int((sq as Dictionary).get("count", 0))
	else:
		var rounds: Array = _level.get("rounds", [])
		if rounds.is_empty():
			return out
		var row: Dictionary = rounds[mini(round_index, rounds.size() - 1)]
		for w in row.get("enemy_waves", []):
			for sq in (w as Dictionary).get("squads", []):
				var sid2 := String((sq as Dictionary).get("unit", ""))
				if sid2.is_empty():
					continue
				if not counts.has(sid2):
					counts[sid2] = 0
					order.append(sid2)
				counts[sid2] = int(counts[sid2]) + int((sq as Dictionary).get("count", 0))
	order.sort_custom(func(a, b): return int(counts[a]) > int(counts[b]))
	for i in mini(order.size(), 3):
		var uid := order[i]
		var def: Dictionary = _unit_defs.get(uid, {})
		out.append({
			"unit": uid,
			"name": String(def.get("display_name", uid)),
			"count": int(counts[uid]),
			"icon": String(def.get("icon_path", "")),
		})
	return out


func _wave_count(index: int) -> int:
	var enemies: Array = _state.get("enemies", [])
	if not enemies.is_empty():
		var total := 0
		for e in enemies:
			total += int(((e as Dictionary).get("intent", {}) as Dictionary).get("attack_count", 0))
		return total
	var rows: Array = _arena.get("rounds", [])
	if rows.is_empty():
		return 0
	var row: Dictionary = rows[mini(index, rows.size() - 1)]
	var n := 0
	for w in row.get("waves", []):
		n += int((w as Dictionary).get("count", 0))
	return n


## 选中单位的信息（**只读**）：血量/攻击/护甲用具体数字，移速/射程/攻速在 HUD 里映射档位。
func _selected_info() -> Dictionary:
	if _selected.is_empty():
		return {}
	var sid := int(_selected[0])
	for s in _view.get("units", []):
		var sq: Dictionary = s
		if int(sq.get("id", 0)) != sid:
			continue
		var uid := String(sq.get("unit_id", ""))
		var def: Dictionary = _unit_defs.get(uid, {})
		var unit_name_key := "unit." + uid
		return {
			"unit_id": uid,
			"name": I18n.t(unit_name_key) if I18n.has(unit_name_key) else String(def.get("display_name", sq.get("display_name", ""))),
			"side": int(sq.get("side", 0)),
			"hp": float(sq.get("hp", 0.0)),
			"max_hp": float(sq.get("max_hp", 1.0)),
			"max": float(sq.get("max_hp", 1.0)),
			"damage": float(sq.get("attack_value", def.get("attack_damage", 0.0))),
			"cooldown": float(sq.get("attack_cooldown", def.get("attack_cooldown", 1.0))),
			"armor": float(sq.get("armor_value", def.get("armor", 0.0))),
			"move_speed": float(sq.get("move_speed", 0.0)),
			"range_m": float(sq.get("attack_range_m", 0.0)),
			"projectile": bool(sq.get("projectile", def.get("projectile", false))),
			"attack_type": String(sq.get("attack_type_name", def.get("attack_type", ""))),
			"armor_type": String(sq.get("armor_type_name", def.get("armor_type", ""))),
			"state": String(sq.get("state", "hold")),
			"state_age": float(sq.get("state_age", 0.0)),
			"star": int(sq.get("star", 1)),
			"statuses": sq.get("statuses", []),
			"status_text": String(sq.get("status_text", "-")),
			"talents": sq.get("talents", []),
			"talent_text": String(sq.get("talent_text", "-")),
		}
	return {}


func _extra_hud() -> Dictionary:
	return {
		"selected_info": _selected_info(),
		"hand_cards": _state.get("hand_cards", []),
		"army_pop": int(_state.get("army_pop", 0)),
		"merge_cards": int(_state.get("merge_cards", 0)),
		"enemy_comp": _state.get("enemy_comp", []),
		"battle_phase": battle_phase,
		"countdown_step": countdown_step,
		"cards": _card_meta,
		"units": _unit_defs,
		"buildings": _building_defs,
		"strategies": _planning.get("strategies", {}),
		"gold": _run_gold if _run_active else 0,
		"run_active": _run_active,
		"run_gold": _run_gold,
		"run_layer": _run_layer,
		"run_layers": _run_layers,
		"run_deck_rows": _run_deck_rows,
		"train_count_mult": float(_state.get("train_count_mult", 1.0)),
		"intent": _intent_text(),
		"intent_icons": _intent_icons(),
		"last_order": last_order,
		"armed_card": armed_card,
		"next_fill_tile": int(_state.get("next_fill_tile", 0)),
		"next_fill_col": int(_state.get("next_fill_col", -1)),
		"next_fill_row": int(_state.get("next_fill_row", -1)),
		"round_index": round_index,
		"time_scale": time_scale,
		"status": status_text,
		"model_instances": model_instances,
		"board_tiles": board_tiles,
		"merge_fx": _merge_fx_dict(),
		"status_meta": _status_meta,
		"talent_meta": _talent_meta,
		"text_vars": _text_vars,
		"scene": _active_scene,
	}


## 星级字面档位表（planning.json › star_tiers.tiers）→ unit_id → 行。
## 这张表由 Model 的 --check 逐行核对等于 round(base × 曲线)，所以 UI 直接读它不算重推规则。
func _star_tier_map() -> Dictionary:
	var out := {}
	var table: Dictionary = _planning.get("star_tiers", {})
	for row in table.get("tiers", []):
		var d: Dictionary = row
		var uid := String(d.get("unit_id", ""))
		if not uid.is_empty():
			out[uid] = d
	return out


# ===========================================================================
# 文案变量上下文（与编辑器「说明文案」工作台共用 Model/Text/TextContexts.cs）
# ===========================================================================
## 一次算好全部实体的 {变量}，HUD/浮窗只做查表 —— 每帧零重算。
## 卡牌自动带上它产出的单位/建筑；意图自动带上所属敌人（跨字段引用靠这个）。
func _build_text_vars() -> void:
	_text_vars = {"card": {}, "unit": {}, "building": {}, "enemy": {}, "intent": {}}
	for row in _units_doc.get("units", []):
		var u: Dictionary = row
		var uid := String(u.get("id", ""))
		if uid.is_empty():
			continue
		_text_vars["unit"][uid] = _mdl.call("TextContext", "unit", u, {})
	for row in _planning.get("buildings", []):
		var b: Dictionary = row
		var bid := String(b.get("id", ""))
		if bid.is_empty():
			continue
		_text_vars["building"][bid] = _mdl.call("TextContext", "building", b, {})
	for row in _planning.get("cards", []):
		var c: Dictionary = row
		var cid := String(c.get("id", ""))
		if cid.is_empty():
			continue
		var related := {}
		# 2026-12-04 BATON_1：卡牌的产出单位在 spawn_entries[0].unit_id（旧 `unit` 字段已删）。
		# 不补这一步，卡面里的 {hp}/{atk}/{unit.name} 全是空 —— 玩家看到的是一张没有数值的卡。
		var unit_id := String(c.get("unit", ""))
		if unit_id.is_empty():
			var ents: Array = c.get("spawn_entries", [])
			if not ents.is_empty() and ents[0] is Dictionary:
				unit_id = String((ents[0] as Dictionary).get("unit_id", ""))
		if not unit_id.is_empty() and _unit_defs.has(unit_id):
			related["unit"] = _unit_defs[unit_id]
		var building_id := String(c.get("building", ""))
		if not building_id.is_empty() and _building_defs.has(building_id):
			related["building"] = _building_defs[building_id]
		_text_vars["card"][cid] = _mdl.call("TextContext", "card", c, related)
	for row in _enemies_doc.get("enemies", []):
		var e: Dictionary = row
		var eid := String(e.get("id", ""))
		if eid.is_empty():
			continue
		_text_vars["enemy"][eid] = _mdl.call("TextContext", "enemy", e, {})
		# 2026-12-05 BATON_6：意图在每名敌人自己的 intent_pool 里（BATON_5 结构），
		# id 字段是 intent_id。旧键 intents / id 只作老存档兜底 —— 读错键的后果是
		# 意图变量表整块为空，{weight}/{count} 全部原样留在气泡悬停里。
		var pool: Array = e.get("intent_pool", [])
		if pool.is_empty():
			pool = e.get("intents", [])
		for it in pool:
			var intent: Dictionary = it
			var iid := String(intent.get("intent_id", intent.get("id", "")))
			if iid.is_empty():
				continue
			_text_vars["intent"][iid] = _mdl.call("TextContext", "intent", intent, {"enemy": e})


## HUD/浮窗取变量：找不到就给空字典（模板里的 {x} 会原样保留，不会崩）。
func text_vars(kind: String, id: String) -> Dictionary:
	var bucket: Dictionary = _text_vars.get(kind, {})
	return bucket.get(id, {})


func _build_status_meta(doc: Dictionary) -> Dictionary:
	var out := {}
	var order := 0
	for row in doc.get("statuses", []):
		var d: Dictionary = row
		var sid := String(d.get("id", ""))
		if sid.is_empty():
			continue
		# i18n_desc 是可选项：缺省时**不许**拿空 key 去查表（会刷 [I18n] 缺 key 错误）。
		var name_key := String(d.get("i18n_name", ""))
		var desc_key := String(d.get("i18n_desc", ""))
		out[sid] = {
			"name": I18n.t(name_key) if not name_key.is_empty() else sid,
			"desc": I18n.t(desc_key) if not desc_key.is_empty() else "",
			"badge_color": String(d.get("badge_color", "#3A2E24")),
			"border_color": String(d.get("border_color", "#C9A75A")),
			"is_debuff": bool(d.get("is_debuff", false)),
			"show_stacks": bool(d.get("show_stacks", false)),
			"icon_path": String(d.get("icon_path", "")),
			"enabled": bool(d.get("enabled", true)),
			"kind": String(d.get("kind", "")),
			"combat_slot": String(d.get("combat_slot", "")),
			"polarity": String(d.get("polarity", "")),
			# BATON_9：StS 六状态的挂载层 / 计数方式 / 是否画在头顶（0 层仍由界面过滤）。
			"family": String(d.get("family", "combat_state")),
			"stack_mode": String(d.get("stack_mode", "value")),
			"display_on_unit": bool(d.get("display_on_unit", false)),
			"order": order,
		}
		order += 1
	return out


func _build_talent_meta(doc: Dictionary) -> Dictionary:
	var out := {}
	for row in doc.get("talents", []):
		var d: Dictionary = row
		var tid := String(d.get("id", ""))
		if tid.is_empty():
			continue
		out[tid] = {
			"name": I18n.t(String(d.get("i18n_name", ""))),
			"badge_color": String(d.get("badge_color", "#3A2E24")),
			"border_color": String(d.get("border_color", "#C9A75A")),
			"is_debuff": bool(d.get("is_debuff", false)),
			"show_stacks": false,
			"icon_path": String(d.get("icon_path", "")),
			"enabled": bool(d.get("enabled", true)),
		}
	return out


func _merge_fx_dict() -> Dictionary:
	var screen := Vector2.ZERO
	if _merge_fx_tile > 0:
		screen = screen_pos_of_tile(_merge_fx_tile)
	return {"serial": merge_fx_serial, "tile": _merge_fx_tile, "screen": screen}


# ===========================================================================
# 输入
# ===========================================================================
func _unhandled_input(event: InputEvent) -> void:
	if _handle == 0:
		return
	# 分伤态：战场输入全部走双模分配（框选 / 箭头 / 右键取消），不再选格子/拖牌
	if phase_name == "allocation":
		_allocation_input(event)
		return
	if event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		_mouse_pos = mb.position
		if mb.button_index == MOUSE_BUTTON_WHEEL_UP and mb.pressed:
			_zoom(1.0 / 1.14)
			return
		if mb.button_index == MOUSE_BUTTON_WHEEL_DOWN and mb.pressed:
			_zoom(1.14)
			return
		if mb.button_index == MOUSE_BUTTON_LEFT:
			if mb.pressed:
				_drag_from = mb.position
				_dragging = false
			else:
				_finish_left(mb.position)
			return
		if mb.button_index == MOUSE_BUTTON_RIGHT and mb.pressed:
			_right_click(mb.position)
			return
	if event is InputEventMouseMotion:
		var mm := event as InputEventMouseMotion
		_mouse_pos = mm.position
		if mm.button_mask & MOUSE_BUTTON_MASK_LEFT:
			if mm.position.distance_to(_drag_from) > 6.0:
				_dragging = true
		if armed_card != "" and _planning_scene != null:
			var g: Vector3 = _planning_scene.call("ground_at_screen", mm.position)
			_hover_tile = int(_planning_scene.call("tile_at", g.x, g.z))
			_planning_scene.call("set_hover_tile", _hover_tile)
		return
	if event is InputEventKey:
		var k := event as InputEventKey
		if not k.pressed or k.echo:
			return
		match k.keycode:
			KEY_1:
				set_time_scale(1.0)
			KEY_2:
				set_time_scale(2.0)
			KEY_3:
				set_time_scale(3.0)
			KEY_SPACE:
				select_all_squads()
			KEY_ESCAPE:
				if _has_selected_card():
					cancel_selected_card()
				elif armed_card != "":
					cancel_arm()
				else:
					_clear_tile_detail()
					_close_tooltips(true)
			KEY_ENTER:
				begin_execution()


## 顿帧改的是全局 Engine.time_scale：节点被释放时必须复位，否则整局都会变慢。
func _exit_tree() -> void:
	Engine.time_scale = 1.0


func _zoom(factor: float) -> void:
	if _active_scene == "planning" and _planning_scene != null:
		_planning_scene.get("camera").call("zoom_by", factor)
	elif _active_scene == "battle" and _battle_scene != null:
		_battle_scene.get("camera").call("zoom_by", factor)


func _finish_left(pos: Vector2) -> void:
	# ① 单击选中的手牌（单击吸附模式）：再点一次落点/判定线 = 出牌
	if _has_selected_card():
		if bool(_hud.call("commit_selected_card", pos)):
			_dragging = false
			return
		# 点在不合法处：取消并回弹（StS 手感）
		cancel_selected_card()
		_dragging = false
		return
	# ② 建造牌已武装（旧入口 / 三合一）
	if armed_card != "":
		var tile := _tile_at_screen(pos)
		print("[battle] build click pos=%s tile=%d" % [str(pos), tile])
		if tile > 0:
			_build_at(tile)
		_dragging = false
		return
	# ③ 战斗期拖框选（只读信息）
	if _dragging and _active_scene == "battle":
		box_select_screen(Rect2(_drag_from, pos - _drag_from).abs())
		_dragging = false
		return
	# ④ 规划期：点格子看详情；点空白关浮窗
	if _active_scene == "planning":
		var tile2 := _tile_at_screen(pos)
		if tile2 > 0:
			select_tile(tile2)
		else:
			_clear_tile_detail()
			pick_at_screen(pos)
		return
	pick_at_screen(pos)


func _right_click(pos: Vector2) -> void:
	if _has_selected_card():
		cancel_selected_card()
		return
	if armed_card != "":
		cancel_arm()
		return
	pick_at_screen(pos)
	status_text = ""


func _has_selected_card() -> bool:
	return _hud != null and is_instance_valid(_hud) and _hud.has_method("has_selected_card") \
		and bool(_hud.call("has_selected_card"))


func _tile_at_screen(pos: Vector2) -> int:
	if _active_scene == "planning" and _planning_scene != null:
		var hit: Dictionary = _planning_scene.call("aim_tile_at_screen", pos)
		return int(hit.get("tile", 0))
	return 0


func ground_at_screen(pos: Vector2) -> Vector3:
	if _active_scene == "planning" and _planning_scene != null:
		return _planning_scene.call("ground_at_screen", pos)
	if _active_scene == "battle" and _battle_scene != null and is_instance_valid(_battle_scene):
		return _battle_scene.call("ground_at_screen", pos)
	return Vector3.ZERO


func tile_at(x: float, z: float) -> int:
	if _active_scene == "planning" and _planning_scene != null:
		return int(_planning_scene.call("tile_at", x, z))
	return 0


func pick_at_screen(pos: Vector2) -> void:
	var p := ground_at_screen(pos)
	var id := int(_mdl.call("BattlePickWorld", _handle, p.x, p.z, 0, 0.8))
	_selected.clear()
	if id > 0:
		_selected.append(id)
		# 点击也是"单体聚焦"的入口（与悬停共用同一张情报卡，不附带格子外围信息）
		if phase_name == "battle" and _active_scene == "battle":
			_show_focus_for(id)


func box_select_screen(rect: Rect2) -> void:
	_selected.clear()
	var cam: Camera3D = _active_camera()
	if cam == null:
		return
	for s in _view.get("units", []):
		var sq: Dictionary = s
		if int(sq.get("side", 0)) != 0:
			continue
		var sp := cam.unproject_position(Vector3(float(sq.get("x", 0.0)), 1.0, float(sq.get("z", 0.0))))
		if rect.has_point(sp):
			_selected.append(int(sq.get("id", 0)))


func select_all_squads() -> void:
	_selected.clear()
	for s in _view.get("units", []):
		var sq: Dictionary = s
		if int(sq.get("side", 0)) == 0:
			_selected.append(int(sq.get("id", 0)))


func clear_selection() -> void:
	_selected.clear()


func context_order_screen(_pos: Vector2, _world: Vector3) -> void:
	status_text = ""


func order_selected(_order: String, _world: Vector3 = Vector3.ZERO, _target: int = -1) -> void:
	status_text = ""


# ===========================================================================
# 格子详情（规划期：悬停预览 0.12s / 左键锁定）
# ===========================================================================
func select_tile(tile: int) -> void:
	if _active_scene != "planning" or _handle == 0 or tile <= 0:
		return
	_show_inspector(tile, true)


func _clear_tile_detail() -> void:
	_close_inspector()


func tile_info(tile: int) -> Dictionary:
	if _handle == 0:
		return {}
	return _mdl.call("CampaignTileInfo", _handle, tile)


# ===========================================================================
# 手牌 / 点击吸附（HUD 转发）
# ===========================================================================
func cancel_selected_card() -> void:
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("cancel_selected_card"):
		_hud.call("cancel_selected_card")
	set_aim_tile(0, "none")


func _active_camera() -> Camera3D:
	if _active_scene == "planning" and _planning_scene != null and is_instance_valid(_planning_scene):
		return _planning_scene.get("camera").get("camera")
	if _active_scene == "battle" and _battle_scene != null and is_instance_valid(_battle_scene):
		return _battle_scene.get("camera").get("camera")
	return null


# ===========================================================================
# 屏幕坐标（截图/自检）
# ===========================================================================
func screen_pos_of_enemy() -> Vector2:
	if _active_scene == "battle" and _battle_scene != null:
		return _battle_scene.call("screen_pos_of_enemy", _view)
	return Vector2(-1.0, -1.0)


# ===========================================================================
# 截图/自检钩子（只加速，不绕规则）
# ===========================================================================
## 把本轮战斗**真跑**到收场（BattleStep 一步一步推进，不跳过结算公式），
## 若我方幸存不足 min_survivors 就用真实出兵接口补几名，保证一定进得了分伤态。
## `animate=true` 时保留 BATON_11 的"化光团"过渡（截图用）；默认快进直接换态（历史配方不变）。
func debug_finish_battle(min_survivors: int = 3, animate: bool = false,
		cam_dist: float = 0.0, cam_pitch: float = 0.0) -> bool:
	if _handle == 0 or phase_name != "battle":
		return false
	var guard := 0
	while not bool(_view.get("finished", false)) and guard < 900:
		_mdl.call("BattleStep", _handle, 0.1)
		_view = _mdl.call("BattleSnapshot", _handle)
		guard += 1
	var alive := 0
	var px := 0.0
	var pz := 0.0
	var found := false
	for s in _view.get("units", []):
		var u: Dictionary = s
		if int(u.get("side", 0)) != 0 or not bool(u.get("alive", true)):
			continue
		alive += 1
		if not found:
			px = float(u.get("x", 0.0))
			pz = float(u.get("z", 0.0))
			found = true
	if alive < min_survivors:
		if not found:
			px = (float(_arena.get("player_zone_x", -32.0)) + float(_arena.get("enemy_zone_x", 32.0))) * 0.5
		for i in (min_survivors - alive):
			_mdl.call("BattleSpawn", _handle, 0, "alliance_footman", 1, px + (i + 1) * 1.2, pz)
		_view = _mdl.call("BattleSnapshot", _handle)
	if animate and _battle_scene != null and is_instance_valid(_battle_scene):
		# 化光过渡需要真实 3D 模型：先把"补出来的幸存者"刷进单兵层，
		# 让模型与 `_survivor_screen_points` 的位置一一对应（否则场上只有敌军模型可化）。
		_battle_scene.call("refresh", _view, _selected)
		if cam_dist > 0.0:
			# 机位必须在抓屏幕点之前落定，否则光团会用旧机位投影、与模型错位。
			_battle_scene.call("apply_shot_camera",
				{"focus_battle": true, "dist": cam_dist, "pitch": cam_pitch}, _view)
	_finish_round(animate)
	if animate:
		return _settling_morph
	return phase_name == "allocation"


## 截图钩子：规划期 → 打完起手三张征召 → 收规划开战 → 快进到收场 → 进分伤态。
## 全走真实接口（train_card / _swap_to_battle / debug_finish_battle），只省掉转场动画与等待
## （转场是纯表现，跳过它不改变任何规则状态）。`animate=true` 保留胜方化身光团过渡。
func debug_enter_allocation(animate: bool = false) -> bool:
	if _handle == 0 or phase_name != "planning":
		return false
	for cid in ["attack_infantry", "attack_infantry", "ambush"]:
		train_card(cid)
	cancel_arm()
	cancel_selected_card()
	phase_name = "battle"
	round_kind = "battle"
	_swap_to_battle()
	if phase_name != "battle":
		return false
	# 单敌收敛后（BATON_5）敌方波次更厚，3 张起手牌会被清光 → 结算直接判负、进不了分伤。
	# 截图钩子补 8 名 3★ 步兵：保证"打赢 + 有幸存"，才能演分伤光点（只影响这张截图）。
	for i in 8:
		_mdl.call("BattleSpawn", _handle, 0, "alliance_footman", 3, -34.0 + float(i) * 1.2, 0.0)
	_view = _mdl.call("BattleSnapshot", _handle)
	return debug_finish_battle(3, animate)


## BATON_11 截图钩子：胜方幸存者**原地化身金色光团**的过渡帧（真实状态机，只是不等待）。
func debug_enter_orb_morph() -> bool:
	return debug_enter_allocation(true)


## BATON_14 截图钩子：少量幸存者结算（模型与光团都看得清），用于"保留实体发光"验收。
func debug_enter_settle_few(_cam_dist: float = 10.0, _cam_pitch: float = 28.0) -> bool:
	if _handle == 0 or phase_name != "planning":
		return false
	cancel_arm()
	cancel_selected_card()
	set_aim_tile(0, "none")
	_clear_tile_detail()
	_close_tooltips(true)
	phase_name = "battle"
	round_kind = "battle"
	_swap_to_battle()
	if phase_name != "battle":
		return false
	var mid_x := (float(_arena.get("player_zone_x", -60.0))
		+ float(_arena.get("enemy_zone_x", 0.0))) * 0.5
	for i in 3:
		_mdl.call("BattleSpawn", _handle, 0, "alliance_footman", 1, mid_x + float(i - 1) * 1.4, 0.0)
	_view = _mdl.call("BattleSnapshot", _handle)
	# 真跑到收场 + 补足 3 名幸存者（与 debug_finish_battle 同一口径）
	var guard := 0
	while not bool(_view.get("finished", false)) and guard < 900:
		_mdl.call("BattleStep", _handle, 0.1)
		_view = _mdl.call("BattleSnapshot", _handle)
		guard += 1
	var alive := 0
	for raw in _view.get("units", []):
		var u: Dictionary = raw
		if int(u.get("side", 0)) == 0 and bool(u.get("alive", true)):
			alive += 1
	if alive < 3:
		for i in (3 - alive):
			_mdl.call("BattleSpawn", _handle, 0, "alliance_footman", 1,
				mid_x + float(i) * 1.4, 0.0)
		_view = _mdl.call("BattleSnapshot", _handle)
	if _battle_scene != null and is_instance_valid(_battle_scene):
		_battle_scene.call("refresh", _view, _selected)
	_finish_round(true)
	return _settling_morph


## BATON_11 截图钩子（同步版）：把真实战斗推进到收场 → 真结算 → 化光 Tween 同步推进到
## `progress` 秒并暂停。截图准备期间无论 IO 多慢，画面都停在"模型聚光收缩 + 光团浮现"的中间帧。
func debug_enter_orb_morph_frame(progress: float = 0.12) -> bool:
	if _handle == 0 or phase_name != "planning":
		return false
	for cid in ["attack_infantry", "attack_infantry", "ambush"]:
		train_card(cid)
	cancel_arm()
	cancel_selected_card()
	phase_name = "battle"
	round_kind = "battle"
	_swap_to_battle()
	if phase_name != "battle":
		return false
	for i in 8:
		_mdl.call("BattleSpawn", _handle, 0, "alliance_footman", 3, -34.0 + float(i) * 1.2, 0.0)
	_view = _mdl.call("BattleSnapshot", _handle)
	var guard := 0
	while not bool(_view.get("finished", false)) and guard < 900:
		_mdl.call("BattleStep", _handle, 0.1)
		_view = _mdl.call("BattleSnapshot", _handle)
		guard += 1
	var alive := 0
	var px := 0.0
	var pz := 0.0
	var found := false
	var cx := 0.0
	var cz := 0.0
	var cn := 0
	for raw in _view.get("units", []):
		var u: Dictionary = raw
		if int(u.get("side", 0)) != 0 or not bool(u.get("alive", true)):
			continue
		alive += 1
		cx += float(u.get("x", 0.0))
		cz += float(u.get("z", 0.0))
		cn += 1
		if not found:
			px = float(u.get("x", 0.0))
			pz = float(u.get("z", 0.0))
			found = true
	if alive < 3:
		for i in (3 - alive):
			_mdl.call("BattleSpawn", _handle, 0, "alliance_footman", 1, px + (i + 1) * 1.2, pz)
		_view = _mdl.call("BattleSnapshot", _handle)
	# 真实 3D 模型先就位，再抓屏幕点 / 结算 / 化光
	if _battle_scene != null and is_instance_valid(_battle_scene):
		_battle_scene.call("refresh", _view, _selected)
	_pending_orb_points = _survivor_screen_points()
	var n := _pending_orb_points.size()
	if _battle_scene != null and is_instance_valid(_battle_scene):
		_battle_scene.call("hold_on_settle")
	_mdl.call("CampaignSettleRound", _handle)
	_state = _mdl.call("CampaignInfo", _handle)
	_view = _mdl.call("BattleSnapshot", _handle)
	round_kind = "done"
	phase_left = 0.0
	_switching = true
	_settling_morph = true
	var dur := Juice.settle_orb_emerge_duration()
	if _orb_layer != null and is_instance_valid(_orb_layer):
		_orb_layer.call("spawn", _pending_orb_points, Juice.morph_gold_color())
	if _battle_scene != null and is_instance_valid(_battle_scene):
		_battle_scene.call("begin_settle_morph", 0, true, dur)
		_battle_scene.call("debug_step_morph", progress)
		# 截图取景：对准幸存者簇，别让大横幅挡住化光中间帧。
		if cn > 0:
			_battle_scene.call("apply_shot_camera",
				{"focus": [cx / float(cn), cz / float(cn)], "dist": 14.0, "pitch": 30.0}, _view)
	_pending_orb_points = []
	orb_morph_probe = "phase=morph orbs=%d dur=%.2f" % [n, dur]
	_refresh(true)
	# 刷新会把"开战 / 阶段横幅"重新播出来 —— 截图钩子在刷新之后再收掉它们。
	if _hud != null and is_instance_valid(_hud):
		var banner := _hud.find_child("PhaseBanner", true, false) as Control
		if banner != null:
			banner.visible = false
		# 缎带是横幅里独立布局的 PanelContainer：父节点 visible 被重播时，单独再收一次。
		var ribbon := _hud.find_child("Ribbon", true, false) as Control
		if ribbon != null:
			ribbon.visible = false
	if _countdown != null and is_instance_valid(_countdown):
		_countdown.visible = false
	return true


## BATON_11 截图/自检钩子：真实"玩家战败反击"流 —— 不拖任何牌直接开战，
## 我方场上 0 实体 → 列阵结束瞬间被清场 → 敌方幸存者化身暗红光团飞撞左上角头像。
func debug_enter_loss_raid() -> bool:
	if _handle == 0 or phase_name != "planning":
		return false
	cancel_arm()
	cancel_selected_card()
	set_aim_tile(0, "none")
	_clear_tile_detail()
	_close_tooltips(true)
	phase_name = "battle"
	round_kind = "battle"
	_swap_to_battle()
	if phase_name != "battle":
		return false
	var guard := 0
	while not bool(_view.get("finished", false)) and guard < 900:
		_mdl.call("BattleStep", _handle, 0.1)
		_view = _mdl.call("BattleSnapshot", _handle)
		guard += 1
	if not bool(_view.get("finished", false)):
		return false
	_finish_round(true)
	# 截图/自检时这场战斗是瞬时快进的：把仍在播的入场横幅收掉，画面等价于真实战斗 10 秒后的状态。
	if _hud != null and is_instance_valid(_hud):
		var banner := _hud.find_child("PhaseBanner", true, false) as Control
		if banner != null:
			banner.visible = false
		var ribbon := _hud.find_child("Ribbon", true, false) as Control
		if ribbon != null:
			ribbon.visible = false
	if _countdown != null and is_instance_valid(_countdown):
		_countdown.visible = false
	return _loss_active


## BATON_11 截图/自检钩子：连续 10 次受击后，敌我头像是否 100% 归位。
## 走真实的 EnemyStageCell.orb_hit 与 HUD.player_avatar_hit_fx；返回归位是否成功。
func debug_avatar_shake_storm(ticks: int = 10) -> bool:
	if _enemy_bar == null or not is_instance_valid(_enemy_bar):
		return false
	if _hud == null or not is_instance_valid(_hud):
		return false
	avatar_return_probe = "pending"
	for _i in maxi(ticks, 1):
		_enemy_bar.call("orb_hit", 0)
		_hud.call("player_avatar_hit_fx", 1)
	await get_tree().create_timer(0.8, true, false, true).timeout
	return debug_avatar_return_check()


## 同步读取敌我头像当前偏移并写探针（截图第二拍 / --check 用；不做任何动画）。
func debug_avatar_return_check() -> bool:
	if _enemy_bar == null or not is_instance_valid(_enemy_bar):
		return false
	if _hud == null or not is_instance_valid(_hud):
		return false
	var eo := float(_enemy_bar.call("avatar_offset", 0))
	var po := float(_hud.call("player_avatar_offset"))
	var ok := eo >= 0.0 and po >= 0.0 and eo < 0.01 and po < 0.01
	avatar_return_probe = "enemy_off=%.4f player_off=%.4f %s" % [
		eo, po, "PASS" if ok else "FAIL"]
	return ok


## 把点数尽量平均地撒给所有存活敌人（截图要看"多目标撞击"，而且必须刚好分完）。
func debug_allocate_spread() -> bool:
	if phase_name != "allocation" or _alloc_striking:
		return false
	var alloc: Dictionary = _state.get("allocation", {})
	var left := int(alloc.get("remaining", 0))
	var rows: Array = []
	for r in alloc.get("rows", []):
		if bool((r as Dictionary).get("alive", false)):
			rows.append(r)
	if rows.is_empty():
		return false
	var amounts := {}
	for r in rows:
		amounts[int((r as Dictionary).get("index", -1))] = int((r as Dictionary).get("amount", 0))
	var guard := 0
	while left > 0 and guard < 128:
		guard += 1
		var moved := false
		for r in rows:
			if left <= 0:
				break
			var idx := int((r as Dictionary).get("index", -1))
			if int(amounts.get(idx, 0)) >= int((r as Dictionary).get("cap", 0)):
				continue
			var res: Dictionary = _mdl.call("CampaignAllocateAdd", _handle, idx, 1)
			if bool(res.get("ok", false)):
				amounts[idx] = int(amounts.get(idx, 0)) + 1
				left -= 1
				moved = true
		if not moved:
			break
	_state = _mdl.call("CampaignInfo", _handle)
	_refresh(true)
	return true


## 把剩下的点数整团灌给存活敌人（为了截"预分配状态"这一帧）。
func debug_allocate_all() -> bool:
	if phase_name != "allocation" or _alloc_striking:
		return false
	_mdl.call("CampaignAllocateAll", _handle)
	_state = _mdl.call("CampaignInfo", _handle)
	_refresh(true)
	return true


## 截图钩子：把右侧敌人舞台的砸落演出倒回起点再播一次（纯表现，不动规则状态）。
func debug_enemy_drop() -> bool:
	if _enemy_bar == null or not is_instance_valid(_enemy_bar):
		return false
	if not _enemy_bar.has_method("debug_replay_drop"):
		return false
	var ok := bool(_enemy_bar.call("debug_replay_drop"))
	enemy_drop_probe = String(_enemy_bar.call("drop_probe"))
	return ok


## BATON_14 截图钩子：分完 → 确认齐射 → 把白血追赶条定格在"主条已缩、残条未落"的瞬间。
func debug_alloc_strike_trail_frame() -> bool:
	if phase_name != "allocation" or _alloc_striking:
		return false
	if not debug_allocate_spread():
		return false
	if _enemy_bar != null and is_instance_valid(_enemy_bar):
		_enemy_bar.call("debug_hold_trail", true)
	_confirm_allocation()
	return alloc_confirms > 0


## BATON_14 截图钩子：把最低血量敌人一口气喂满并立刻点杀（分批点杀的真实路径）。
func debug_alloc_kill_lowest() -> bool:
	if phase_name != "allocation" or _alloc_striking:
		return false
	var best := -1
	var best_hp := 1 << 30
	for raw in _state.get("allocation", {}).get("rows", []):
		var row: Dictionary = raw
		if not bool(row.get("alive", false)):
			continue
		if int(row.get("hp", 0)) < best_hp:
			best_hp = int(row.get("hp", 0))
			best = int(row.get("index", -1))
	if best < 0:
		return false
	var res: Dictionary = _mdl.call("CampaignAllocateFill", _handle, best)
	if not bool(res.get("ok", false)):
		status_text = I18n.t("battle.reason." + String(res.get("reason", "blocked")))
		return false
	_state = _mdl.call("CampaignInfo", _handle)
	_refresh(true)
	return _fire_target(best)


func debug_raid_probe() -> String:
	return loss_raid_probe


func debug_shatter_probe() -> String:
	return enemy_shatter_probe


## BATON_14 截图钩子：玩家战败反击 + 定格玩家白血追赶条。
func debug_enter_loss_raid_trail_frame() -> bool:
	var ok := debug_enter_loss_raid()
	if ok and _hud != null and is_instance_valid(_hud) and _hud.has_method("debug_hold_hp_trail"):
		_hud.call("debug_hold_hp_trail", true)
	return ok


## 只分掉一部分（前两名各拿 1/3），池子里留着光点 —— 截图要看"预分配 + 池子还有余量"。
func debug_allocate_partial() -> bool:
	if phase_name != "allocation" or _alloc_striking:
		return false
	var alloc: Dictionary = _state.get("allocation", {})
	var give := maxi(int(alloc.get("remaining", 0)) / 3, 1)
	var touched := 0
	for r in alloc.get("rows", []):
		if touched >= 2:
			break
		var row: Dictionary = r
		if not bool(row.get("alive", false)):
			continue
		var cur := int(row.get("amount", 0))
		var want := mini(cur + give, int(row.get("cap", 0)))
		_mdl.call("CampaignAllocate", _handle, int(row.get("index", -1)), want)
		touched += 1
	_state = _mdl.call("CampaignInfo", _handle)
	_refresh(true)
	return true


## 截图钩子：在战场上立 N 座敌方防御塔（走生产路径，只是绕开意图抽取）。
func debug_spawn_enemy_towers(n: int = 2) -> bool:
	if _handle == 0:
		return false
	var res: Dictionary = _mdl.call("CampaignSpawnEnemyTowers", _handle, n)
	if not bool(res.get("ok", false)):
		status_text = String(res.get("error", "spawn failed"))
		return false
	_view = _mdl.call("BattleSnapshot", _handle)
	_refresh(true)
	return true


## 截图钩子：把战斗镜头对准某一方的塔群（side 0 = 我方 / 1 = 敌方）。
## 返回一句话，便于截图日志定位问题。
func debug_focus_towers(side: int, dist: float = 24.0, pitch: float = 34.0) -> String:
	var c := Vector3.ZERO
	var n := 0
	for s in _view.get("units", []):
		var u: Dictionary = s
		if not bool(u.get("is_tower", false)):
			continue
		if int(u.get("side", 0)) != side:
			continue
		c += Vector3(float(u.get("x", 0.0)), 0.0, float(u.get("z", 0.0)))
		n += 1
	if n == 0:
		return "no_tower_units"
	if _battle_scene == null or not is_instance_valid(_battle_scene):
		return "no_battle_scene(active=%s)" % _active_scene
	c /= float(n)
	apply_shot_camera({"focus": [c.x, c.z], "dist": dist, "pitch": pitch})
	return "ok side=%d n=%d focus=%.1f,%.1f" % [side, n, c.x, c.z]


func debug_focus_enemy_towers(dist: float = 24.0, pitch: float = 34.0) -> String:
	return debug_focus_towers(1, dist, pitch)


## 截图钩子：重播一次「真·重洗」演出（弃牌堆一整叠卡背灌回抽牌堆 + 抽牌堆弹跳）。
## 纯表现，不改任何牌堆状态 —— 真正的触发由 Model 的 reshuffle 事件决定（见 hand_sources）。
func debug_reshuffle_show() -> bool:
	if _hud == null or not is_instance_valid(_hud) or not _hud.has_method("replay_reshuffle"):
		return false
	var ok := bool(_hud.call("replay_reshuffle"))
	_refresh(true)
	return ok


## 截图钩子：重播一次阶段横幅（纯表现，不改任何状态）。
func debug_phase_banner(phase: String = "planning") -> bool:
	if _hud == null or not is_instance_valid(_hud) or not _hud.has_method("replay_banner"):
		return false
	return bool(_hud.call("replay_banner", phase))


## 截图钩子：规划期直接悬停到某一格（走与真实鼠标同一条连环说明入口）。
func debug_hover_tile(tile: int) -> bool:
	if tile <= 0:
		return false
	var pos := screen_pos_of_tile(tile)
	if pos.x < 0.0:
		return false
	_mouse_pos = pos
	_hover_tile_id = tile
	_hover_timer = HOVER_DEBOUNCE
	_show_tile_chain(tile)
	return _tooltip != null and bool(_tooltip.call("is_open"))


## 截图/自检钩子：直接打开某一格的连环说明（仍然只读 Model 数据）。
func debug_hover_tile_chain(tile: int) -> bool:
	return debug_hover_tile(tile)


## 截图/自检钩子：直接打开第 index 名敌人的连环说明（rect 与数据都取真实运行时）。
func debug_hover_enemy(index: int = 0) -> bool:
	if _enemy_bar == null or not is_instance_valid(_enemy_bar):
		return false
	var rect: Rect2 = _enemy_bar.call("avatar_rect_at", index)
	var payload: Dictionary = _enemy_bar.call("chain_payload_at", index)
	if rect.size.x <= 0.0 or payload.is_empty():
		return false
	_on_enemy_chain_requested(rect, payload)
	return true


## 截图/自检钩子：对场上第一座防御塔打开单体聚焦（塔与兵走同一条表现链）。
func debug_hover_tower() -> bool:
	for raw in _view.get("units", []):
		var row: Dictionary = raw
		if bool(row.get("is_tower", false)) and bool(row.get("alive", true)):
			return _show_focus_for(int(row.get("id", -1)))
	return false


## 截图/自检钩子：对场上第一名我方单兵打开单体聚焦（MiniInfoCard + 旁侧详述）。
func debug_hover_unit() -> bool:
	for raw in _view.get("units", []):
		var row: Dictionary = raw
		if int(row.get("side", 0)) == 0 and bool(row.get("alive", true)):
			return _show_focus_for(int(row.get("id", -1)))
	return false


## 截图/自检钩子：从规划期真出一次兵、开战并快进到 combat_active（战斗期单体聚焦用）。
## 仍走真实接口（train_card / _swap_to_battle / BattleStep），只是省掉倒计时与接敌的等待。
func debug_enter_battle_units() -> bool:
	if _handle == 0 or phase_name != "planning":
		return false
	train_card("attack_infantry")
	cancel_arm()
	cancel_selected_card()
	phase_name = "battle"
	round_kind = "battle"
	_swap_to_battle()
	if _active_scene != "battle":
		return false
	for _i in 400:
		_mdl.call("BattleStep", _handle, 0.05)
		_view = _mdl.call("BattleSnapshot", _handle)
		battle_phase = String(_view.get("phase", ""))
		if battle_phase == "combat_active":
			break
	phase_left = _round_seconds
	_refresh(true)
	var alive := 0
	for raw in _view.get("units", []):
		var row: Dictionary = raw
		if int(row.get("side", 0)) == 0 and bool(row.get("alive", true)):
			alive += 1
	return battle_phase == "combat_active" and alive > 0


func spawn_enemy_demo() -> void:
	if _handle == 0:
		return
	var x := (float(_arena.get("player_zone_x", -32.0)) + float(_arena.get("enemy_zone_x", 32.0))) * 0.5
	_mdl.call("BattleSpawn", _handle, 1, "bandit_marauder", 1, x, 0.0)
	_view = _mdl.call("BattleSnapshot", _handle)
	select_all_squads()
	_refresh(true)


func screen_pos_of_friend_unit() -> Vector2:
	if _active_scene == "battle" and _battle_scene != null:
		return _battle_scene.call("screen_pos_of_friend_unit", _view)
	# 规划期：点格子里的第一个我方单兵（训练牌预览）
	var cam := _active_camera()
	if cam == null:
		return Vector2(-1.0, -1.0)
	for s in _view.get("units", []):
		var sq: Dictionary = s
		if int(sq.get("side", 1)) != 0:
			continue
		var p := Vector3(float(sq.get("x", 0.0)), 0.0, float(sq.get("z", 0.0)))
		return cam.unproject_position(p + Vector3(0.0, 0.7, 0.0))
	return Vector2(-1.0, -1.0)


func screen_pos_of_tile(tile: int) -> Vector2:
	if _active_scene == "planning" and _planning_scene != null:
		return _planning_scene.call("screen_pos_of_tile", tile)
	return Vector2(-1.0, -1.0)


## 某格建筑的屏幕包围盒（悬停稳定性自检；没有模型返回空）。
func building_screen_rect(tile: int) -> Rect2:
	if _active_scene == "planning" and _planning_scene != null:
		return _planning_scene.call("building_screen_rect", tile)
	return Rect2()


func screen_pos_of_next_fill() -> Vector2:
	if _active_scene == "planning" and _planning_scene != null:
		return _planning_scene.call("screen_pos_of_next_fill", int(_state.get("next_fill_tile", 0)))
	return Vector2(-1.0, -1.0)


## 右侧敌人舞台的实测矩形（头像 / 血条 / 气泡），--check 用。
func enemy_stage_rects() -> Dictionary:
	if _enemy_bar == null or not is_instance_valid(_enemy_bar):
		return {}
	if not _enemy_bar.has_method("rects"):
		return {}
	return _enemy_bar.call("rects")


func enemy_stage_layout_report() -> String:
	if _enemy_bar == null or not is_instance_valid(_enemy_bar):
		return ""
	if not _enemy_bar.has_method("layout_report"):
		return ""
	return String(_enemy_bar.call("layout_report"))


## 规划期 18 个可建格的屏幕包围盒（外扩半格），用于"敌人舞台 0 压棋盘"的硬校验。
func board_screen_rect() -> Rect2:
	if _active_scene != "planning":
		return Rect2()
	var first := true
	var r := Rect2()
	for row in _shell.get("tiles", []):
		var d: Dictionary = row
		if String(d.get("side", "")) != "player" or String(d.get("role", "")) != "build":
			continue
		var p := screen_pos_of_tile(int(d.get("index", -1)))
		if p.x < 0.0:
			continue
		if first:
			r = Rect2(p, Vector2.ZERO)
			first = false
		else:
			r = r.expand(p)
	if first:
		return Rect2()
	return r.grow(46.0)


# ===========================================================================
# 截图机位
# ===========================================================================
func apply_shot_camera(spec: Dictionary) -> void:
	if _active_scene == "planning" and _planning_scene != null:
		_planning_scene.call("apply_shot_camera", spec)
	elif _active_scene == "battle" and _battle_scene != null:
		_battle_scene.call("apply_shot_camera", spec, _view)


func _battle_centroid() -> Vector3:
	if _active_scene == "battle" and _battle_scene != null:
		return _battle_scene.call("battle_centroid", _view)
	return Vector3.ZERO


# ===========================================================================
# 规划期 6×3 单屏全显探针（--check / 验收报告的唯一入口）
# ===========================================================================
func planning_framing_probe(w: int, h: int, force: Dictionary = {}) -> Dictionary:
	if _planning_scene == null or not is_instance_valid(_planning_scene):
		return {"ok": false, "error": "no_planning_scene"}
	return await _planning_scene.call("planning_framing_probe", w, h, force, _hud_rects())


func _framing_measure() -> Dictionary:
	if _planning_scene == null or not is_instance_valid(_planning_scene):
		return {"ok": false, "error": "no_planning_scene"}
	return _planning_scene.call("framing_measure", _hud_rects())


func _hud_rects() -> Array:
	var out: Array = []
	if _hud == null or not is_instance_valid(_hud):
		return out
	for n in ["TopBar", "BottomLeftPanel", "CpCrest", "BottomRightPanel", "HandArea", "UnitInfo", "TileDetail"]:
		var c := _hud.find_child(String(n), true, false) as Control
		if c != null and c.is_visible_in_tree():
			out.append(c.get_global_rect())
	# 敌人本体栏已经嵌在顶栏 Z4 里（顶栏整体已经算过一遍），这里只补它的 Slot 明细，
	# 取景求解器才知道"右上角这几个圆头像也不能压棋盘"。
	if _enemy_bar != null and is_instance_valid(_enemy_bar) and _enemy_bar.is_visible_in_tree():
		for slot in _enemy_bar.find_children("Slot*", "Control", true, false):
			var c2 := slot as Control
			if c2 != null and c2.is_visible_in_tree():
				out.append(c2.get_global_rect())
	return out


# ===========================================================================
# 拖拽出牌：屏幕 → 格子 / 规则判定 / 唯一执行口
# ===========================================================================
func aim_tile_at_screen(pos: Vector2) -> Dictionary:
	if _handle == 0:
		return {"tile": 0, "x": 0.0, "z": 0.0}
	if _active_scene == "planning" and _planning_scene != null:
		return _planning_scene.call("aim_tile_at_screen", pos)
	return {"tile": 0, "x": 0.0, "z": 0.0}


func target_check(token: String, tile: int) -> Dictionary:
	if _handle == 0:
		return {"ok": false, "reason": "not_in_hand", "code": "card_unplayable", "mode": "none_global"}
	return _mdl.call("CampaignTargetCheck", _handle, token, tile)


## ---- 截图/自检读数（BATON_12）----
var enemy_count: int:
	get:
		return (_state.get("enemies", []) as Array).size()


var picker_probe: String:
	get:
		return String(_hud.call("picker_probe")) if _hud != null else "open=0 chips=0"


var permanent_probe: String:
	get:
		return String(_hud.call("permanent_probe")) if _hud != null else "badges=0"


## 截图/调试：塞一张**已锻造 +** 的卡进手牌（坚毅+ 的指定废除浮层要用）。
func debug_grant_card_plus(card_id: String) -> bool:
	if _handle == 0:
		return false
	var res: Dictionary = _mdl.call("CampaignDebugGrantCardPlus", _handle, card_id)
	if bool(res.get("ok", false)):
		_state = res
		_hand_sig_reset()
		_refresh(true)
		text_probes()
	return bool(res.get("ok", false))


## 截图/调试：强制进入分伤态（3 史莱姆分配器同屏的验收）。
func debug_allocation(pool: int) -> bool:
	if _handle == 0:
		return false
	var res: Dictionary = _mdl.call("CampaignDebugAllocation", _handle, pool)
	if bool(res.get("ok", false)):
		_state = res
		_view = _mdl.call("BattleSnapshot", _handle)
	return bool(res.get("ok", false))


func _hand_sig_reset() -> void:
	if _hud != null:
		_hud.call("reset_hand_sig")


## 指定废除（BATON_12）：浮层点一张 → Model 移入废牌堆 → 立刻刷新快照。
func abolish_choose(token: String) -> Dictionary:
	if _handle == 0:
		return {"ok": false}
	var res: Dictionary = _mdl.call("CampaignAbolishChoose", _handle, token)
	if bool(res.get("ok", false)):
		_state = res
		_view = _mdl.call("BattleSnapshot", _handle)
		status_text = I18n.t("hand_picker.done")
		_hand_sig_reset()
		_refresh(true)
		text_probes()
	return res


func play_card_at(token: String, tile: int) -> Dictionary:
	if _handle == 0 or phase_name != "planning":
		return {"ok": false, "play": {"ok": false, "reason": "not_in_hand", "code": "card_unplayable"}}
	var res: Dictionary = _mdl.call("CampaignPlayAt", _handle, token, tile)
	var play: Dictionary = res.get("play", {})
	if not bool(play.get("ok", false)):
		status_text = I18n.t("battle.reject." + String(play.get("code", "card_unplayable")))
		return res
	_state = res
	_arena = _mdl.call("BattleArenaInfo", _handle)
	if _planning_scene != null and is_instance_valid(_planning_scene):
		_planning_scene.call("update_arena", _arena)
	_drain_board_events()
	_view = _mdl.call("BattleSnapshot", _handle)
	var produced := int(play.get("produced", 0))
	if produced > 0:
		_select_newest(produced)
		status_text = I18n.t("battle.spawned", {"n": produced})
	elif String(play.get("kind", "")) == "build":
		status_text = I18n.t("battle.play.done", {"tile": int(play.get("tile", 0))})
	else:
		status_text = I18n.t("battle.strategy.done")
	_refresh(true)
	return res


func set_aim_tile(tile: int, state: String) -> void:
	if _planning_scene != null and is_instance_valid(_planning_scene):
		_planning_scene.call("set_aim_tile", tile, state)


## 建造牌双色高亮（2026-12-04 BATON_3）：拿 Model 的合法落点，交给棋盘层画。
## token = 手牌实例标识；`hover_tile` 命中空格时顺带问一次邻格光环预览。
func set_build_aim(token: String, hover_tile: int) -> void:
	if _planning_scene == null or not is_instance_valid(_planning_scene) or _handle == 0:
		return
	var packed: Dictionary = _mdl.call("CampaignBuildTargets", _handle, token)
	var empty: Array = packed.get("empty", [])
	var stack: Array = packed.get("stack", [])
	var preview: Dictionary = {}
	if hover_tile > 0 and empty.has(hover_tile):
		preview = _mdl.call("CampaignNeighborPreview", _handle, hover_tile)
	_planning_scene.call("set_build_aim", empty, stack, hover_tile, preview)
	build_aim_probe = build_aim_text()


func clear_build_aim() -> void:
	if _planning_scene != null and is_instance_valid(_planning_scene):
		_planning_scene.call("clear_build_aim")
	build_aim_probe = build_aim_text()


## 探针（截图 / --check）：建造牌高亮当前画了多少格。
func build_aim_text() -> String:
	if _planning_scene == null or not is_instance_valid(_planning_scene):
		return "aim=0 empty=0 stack=0 hover=0 neighbor=0 add=0+0"
	return String(_planning_scene.call("build_aim_text"))


func preview_draw_flight(count: int = 0) -> void:
	if _hud != null and is_instance_valid(_hud):
		_hud.call("preview_draw_flight", count)


func preview_merge_grant() -> void:
	if _hud == null or not is_instance_valid(_hud):
		return
	var tile := _merge_fx_tile if _merge_fx_tile > 0 else 8
	_hud.call("preview_merge_grant", screen_pos_of_tile(tile))


## 截图/自检钩子：给前两名我方单兵挂上红剑/裂盾 + 一条示例天赋，验证头顶接口。
## 只在测试里调；正式玩法不会自己亮（状态 trigger=manual，天赋默认空）。
func preview_unit_interface() -> bool:
	if _handle == 0:
		return false
	var ids: Array = []
	for s in _view.get("units", []):
		var sq: Dictionary = s
		if int(sq.get("side", 0)) == 0:
			ids.append(int(sq.get("id", 0)))
	if ids.is_empty():
		return false
	var ok1 := bool(_mdl.call("BattleApplyStatus", _handle, int(ids[0]), "attack_up", 1))
	var ok2 := bool(_mdl.call("BattleApplyStatus", _handle, int(ids[0]), "armor_up", 1))
	var ok3 := false
	if ids.size() > 1:
		ok3 = bool(_mdl.call("BattleApplyStatus", _handle, int(ids[1]), "attack_down", 1))
		_mdl.call("BattleApplyStatus", _handle, int(ids[1]), "armor_down", 1)
	var ok4 := bool(_mdl.call("BattleApplyTalent", _handle, int(ids[0]), "talent_veteran", 1))
	_view = _mdl.call("BattleSnapshot", _handle)
	_refresh(true)
	return ok1 and ok2 and ok3 and ok4


func _drain_board_events() -> Array:
	if _planning_scene == null or not is_instance_valid(_planning_scene):
		return []
	var packed: Dictionary = _mdl.call("CampaignBoardEvents", _handle)
	var events: Array = packed.get("events", [])
	for e in events:
		var ev: Dictionary = e
		if String(ev.get("kind", "")) == "upgraded":
			merge_fx_serial += 1
			_merge_fx_tile = int(ev.get("tile", 0))
	if not events.is_empty():
		_planning_scene.call("push_board_events", events)
	return events


func _select_newest(n: int) -> void:
	_selected.clear()
	var units: Array = _view.get("units", [])
	var start := maxi(units.size() - n, 0)
	for i in range(start, units.size()):
		var sq: Dictionary = units[i]
		if int(sq.get("side", 0)) == 0:
			_selected.append(int(sq.get("id", 0)))


# ===========================================================================
# 规划动作（HUD / 截图脚本调）
# ===========================================================================
func arm_build(card_id: String) -> void:
	if phase_name != "planning":
		status_text = I18n.t("battle.only_planning")
		return
	if armed_card == card_id:
		cancel_arm()
		return
	armed_card = card_id
	# 2026-12-04 BATON_3：武装建造牌也走**同一份** Model 落点（空格 / 同名同星叠合），
	# 不再从 `CampaignPlaceableTiles` 另取一份"所有空格"来画单色高亮。
	set_build_aim(card_id, 0)
	status_text = ""


func cancel_arm() -> void:
	armed_card = ""
	_hover_tile = 0
	clear_build_aim()
	status_text = ""


func _armed_is_free() -> bool:
	for row in _state.get("hand_cards", []):
		var c: Dictionary = row
		if String(c.get("token", "")) == armed_card:
			return bool(c.get("free_this_turn", false))
	return false


func _build_at(tile: int) -> void:
	var res: Dictionary = _mdl.call("CampaignBuild", _handle, armed_card, tile)
	if not bool(res.get("built", false)):
		status_text = I18n.t("battle.build.failed")
		return
	_state = res
	_arena = _mdl.call("BattleArenaInfo", _handle)
	if _planning_scene != null and is_instance_valid(_planning_scene):
		_planning_scene.call("update_arena", _arena)
	_view = _mdl.call("BattleSnapshot", _handle)
	_drain_board_events()
	var nm := armed_card
	for b in _planning.get("buildings", []):
		var row: Dictionary = b
		for c in _planning.get("cards", []):
			var card: Dictionary = c
			if String(card.get("id", "")) == armed_card and String(card.get("building", "")) == String(row.get("id", "")):
				nm = String(row.get("display_name", nm))
	status_text = I18n.t("battle.build.done", {"name": nm, "tile": tile})
	cancel_arm()
	_refresh(true)


func train_card(card_id: String) -> void:
	if phase_name != "planning":
		status_text = I18n.t("battle.only_planning")
		return
	var res: Dictionary = _mdl.call("CampaignTrain", _handle, card_id)
	if not bool(res.get("ok", false)):
		status_text = String(res.get("error", ""))
		return
	var n := int(res.get("produced", 0))
	if n <= 0:
		var reason := "ok"
		for c in res.get("train_cards", []):
			var card: Dictionary = c
			if String(card.get("card_id", "")) == card_id:
				reason = String(card.get("reason", "ok"))
				break
		status_text = I18n.t("battle.reason." + reason)
		return
	_state = res
	_view = _mdl.call("BattleSnapshot", _handle)
	_selected.clear()
	var units: Array = _view.get("units", [])
	var start := maxi(units.size() - n, 0)
	for i in range(start, units.size()):
		var sq: Dictionary = units[i]
		if int(sq.get("side", 0)) == 0:
			_selected.append(int(sq.get("id", 0)))
	status_text = I18n.t("battle.spawned", {"n": n})
	_refresh(true)


func play_strategy(card_id: String) -> void:
	if phase_name != "planning":
		status_text = I18n.t("battle.only_planning")
		return
	var res: Dictionary = _mdl.call("CampaignStrategy", _handle, card_id)
	_state = res
	status_text = I18n.t("battle.strategy.done") if bool(res.get("played", false)) else I18n.t("battle.reason.no_cp")
	_refresh(true)


## 倍速唯一入口：任意输入先**吸附到最近的合法档位**（TIME_SCALES），再问 Model 生效值。
## 这样无论界面传 1.0/2.0/3.0、还是有人手贱传 32.0，落到的都只可能是三档之一。
func set_time_scale(scale: float) -> void:
	if _handle == 0:
		return
	time_scale = float(_mdl.call("BattleSetTimeScale", _handle, _snap_time_scale(scale)))
	status_text = I18n.t("battle.speed", {"x": "%.0f" % time_scale})


## 点一下倍速 = 往后走一档（1→2→3→1）。HUD 按钮与快捷键都只走这里。
func cycle_time_scale() -> void:
	var idx := 0
	var best := 1e20
	for i in TIME_SCALES.size():
		var d: float = absf(TIME_SCALES[i] - time_scale)
		if d < best:
			best = d
			idx = i
	set_time_scale(TIME_SCALES[(idx + 1) % TIME_SCALES.size()])


func _snap_time_scale(scale: float) -> float:
	var snapped := TIME_SCALES[0]
	var best := 1e20
	for v in TIME_SCALES:
		var d: float = absf(v - scale)
		if d < best:
			best = d
			snapped = v
	return snapped


func restart() -> void:
	if _run_active:
		if _run_host != null and is_instance_valid(_run_host):
			_run_host.call("on_battle_restart_requested")
		return
	if _handle > 0:
		_mdl.call("CampaignFree", _handle)
	_handle = 0
	# BATON_A：重开必须换一副新牌（交互局取新熵；test_mode 保持确定 +1）。
	_seed = SeedSource.next(_seed, App.test_mode)
	if not _new_session():
		return
	_enter_planning_scene()
	_refresh(true)


# ===========================================================================
# 失败提示
# ===========================================================================
func _fatal(text: String) -> void:
	push_error("[battle] " + text)
	print("BATTLE FAIL " + text)
	_handle = 0
	if _fatal_layer != null:
		return
	_fatal_layer = CanvasLayer.new()
	_fatal_layer.layer = 5
	add_child(_fatal_layer)
	var label := Label.new()
	label.text = I18n.t("battle.no_handle") + "\n" + text
	label.set_anchors_preset(Control.PRESET_CENTER)
	label.offset_left = -460
	label.offset_right = 460
	label.offset_top = -60
	label.offset_bottom = 90
	label.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	label.add_theme_font_size_override("font_size", 18)
	label.add_theme_color_override("font_color", Color(0.95, 0.55, 0.45))
	_fatal_layer.add_child(label)
