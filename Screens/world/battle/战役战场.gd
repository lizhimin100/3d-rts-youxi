extends Node3D
## 职责：**战役垂直切片的总装配与调度**——读数据、建会话、建 3D 世界，
##       跑「规划 → 单场死斗 → 幸存 base_damage 结算 → 下一轮规划」直到一方基地归零。
## 属于：Screens/world/battle（表现层根节点）
##
## 纪律（与本项目内核分工一致）：
##   · 玩法规则全部在 Model（C#）：这里只传世界米、调 BattleStep、读 BattleSnapshot；
##   · 玩家**只观察不下令**：选中只读信息，没有任何指令入口；
##   · 每轮只有一场战斗；战果由 RoundResolver 按幸存 base_damage 结算，
##     回到规划后可以继续打牌/建造/升星（每轮重规划，不是"规划一次连打两场"）；
##   · 相机三阶段规则写在 战役镜头.gd（唯一实现），这里只切阶段。

const JsonFile := preload("res://Engine/util/json_file.gd")

## 中文目录/文件名不写进字符串字面量（i18n 预算按"含中文的字面量"计数）。
const UNIT_LAYER_PATH := "res://Screens/world/units/" + "\u5355\u5175\u5c42.gd"
const BLOOD_PATH := "res://Screens/world/units/" + "\u5355\u4f4d\u8840\u6761.gd"
## HUD 是**可编辑场景**（.tscn）：制作人直接开它调布局，脚本只绑引用/写文本/播动画。
const HUD_SCENE := "res://Screens/hud/" + "\u6218\u5f79HUD.tscn"
## 战前布阵倒计时（可编辑 .tscn）：3 → 2 → 1 → 开战！
const COUNTDOWN_SCENE := "res://Screens/hud/" + "\u6218\u6597\u5012\u8ba1\u65f6.tscn"
const CAMERA_PATH := "res://Screens/world/battle/" + "\u6218\u5f79\u955c\u5934.gd"
const BOARD_PATH := "res://Screens/world/battle/" + "\u6218\u5f79\u68cb\u76d8.gd"
const BUILDINGS_PATH := "res://Screens/world/battle/" + "\u6218\u5f79\u5efa\u7b51\u5c42.gd"
const TERRAIN_PATH := "res://Screens/world/battle/" + "\u6218\u5f79\u5730\u5f62.gd"

const UNITS_JSON := "res://Content/data/units.json"
const COMBAT_JSON := "res://Content/data/combat.json"
const PLANNING_JSON := "res://Content/data/planning.json"
const LEVELS_JSON := "res://Content/data/levels.json"
const SHELLS_JSON := "res://Content/data/map_shells.json"
const LAYOUTS_JSON := "res://Content/data/player_layouts.json"
const ENCOUNTERS_JSON := "res://Content/data/enemy_encounters.json"
const BATTLE_JSON := "res://Content/data/battle.json"
const STATUS_JSON := "res://Content/data/status_effects.json"

const DEFAULT_LEVEL := "level_asm_even_four__gnoll_press"
const PLAYER_COLOR := Color(0.30, 0.62, 1.00)
const ENEMY_COLOR := Color(1.00, 0.32, 0.26)
const TILE_PICK_SLACK := 0.35

## 单场时长（秒）。--phase-seconds=N 可以缩短（截图/自检用，正式局必须 60）。
const ROUND_SECONDS := 60.0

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
## 1 = 场上真的有 GLB 实例（0 = 退回占位/没模型）；截图与自检读这个，别读具体数量。
var real_models := 0
var phase_left := 0.0
var round_index := 0
## 场上还活着的单位数（双方、当前时空）—— 截图/自检可以拿它断言"画面里真的有人"。
var live_units := 0
var army_units := 0
var player_hp := 0.0
var enemy_hp := 0.0
## 实测探针（截图断言的唯一入口）：都是"量出来的世界尺寸/绑定状态"，不是读配置。
##   space_probe   = 建筑占地比例 / 左上偏移 / 朝向 / 是否越格
##   terrain_probe = 地形材质到底绑了几张贴图、mat_map 多大、对比放大多少
##   board_probe   = 棋盘色层的透明度与双色微差（决定"透不透底 / 数不数得清格子"）
var space_probe := ""
var terrain_probe := ""
var board_probe := ""
## 单兵层动画探针（--shot 的读数）：units/bone/drop/atk/jump/jumps
var anim_report := ""
## 三者的合并判据：截图配方只断言这一条（`["visual_probe", "visual_ok=1"]`），
## 详细数值同时出现在同一行里，报告直接抄它。
var visual_probe := ""
## 规划期取景探针（每帧刷新的字符串）：`all_18=1 bad_zone=0 overlap=0 aim=0 corners=1 dist=.. dz=..`
var planning_probe := ""
## 场上画出来的状态圆标数（截图断言用；0 = 这一帧没有单位带状态）
var status_chips := 0

var _mdl: RefCounted = null
var _handle := 0
var _seed := 20261122

var _units_doc: Dictionary = {}
var _unit_defs: Dictionary = {}
var _combat: Dictionary = {}
var _planning: Dictionary = {}
var _levels: Dictionary = {}
var _shells: Dictionary = {}
var _layouts: Dictionary = {}
var _encounters: Dictionary = {}
var _tuning: Dictionary = {}
var _status_doc: Dictionary = {}
var _status_meta: Dictionary = {}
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
var _order_point := Vector3.ZERO
var _has_order := false
var _hud_tick := 0.0

var _camera: Node3D = null
var _terrain: Node3D = null
var _board: Node3D = null
var _buildings: Node3D = null
var _squad_layer: Node3D = null
var _hud: Control = null
var _blood: Control = null
var _countdown: Control = null
## 战前布阵倒计时的读数（截图/自检直接断言这两个）
var battle_phase := ""
var countdown_step := 0

var _drag_from := Vector2.ZERO
var _dragging := false
var _hover_tile := 0
var _fatal_layer: CanvasLayer = null
var _round_seconds := ROUND_SECONDS

# --- 第 2 棒：拖拽出牌的运行时可断言读数（截图/自检直接读这些，不读配置） ---
## 手牌张数 / 抽牌堆 / 弃牌堆（HUD 同步过来的真实值）
var hand_count := 0
var draw_count := 0
var discard_count := 0
## 手牌层探针：`cards=5 drag=0 line=778 aim=B ... legal=1`
var hand_probe := ""
## 3D 瞄准探针：`tile=8 state=legal ring=1`
var aim_probe := ""
## 远程弹道探针：`live=<在飞> min_y=<最近 2.5s 最低> peak_y=<最高>`（"贴地亮条"的运行时证据）
var tracer_probe := ""
## 同上，拆成数值字段：截图配方能用 `>=N` 直接断言"箭一直在空中"。
var tracer_min_y := 999.0
var tracer_peak_y := -999.0
## 三合一返牌事件序号（>0 = 本轮已经合过牌，HUD 用它触发金光飞入）
var merge_fx_serial := 0
var _merge_fx_tile := 0


func _ready() -> void:
	set_process(true)
	_round_seconds = _read_phase_seconds()
	print("[battle] phase_seconds=%.1f user_args=%s" % [_round_seconds, str(OS.get_cmdline_user_args())])
	if not _load_data():
		return
	_build_world()
	_refresh(true)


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
	for u in _units_doc.get("units", []):
		var row: Dictionary = u
		_unit_defs[String(row.get("id", ""))] = row
	for b in _planning.get("buildings", []):
		var row: Dictionary = b
		_building_defs[String(row.get("id", ""))] = row
	# 手牌区要画"建造 / 训练 / 策略"三类牌；Model 的 train_cards 只含训练牌，
	# 所以建造/策略的显示名与价格从规划表直读（同一份数据，不另存一份文案）。
	for c in _planning.get("cards", []):
		var card: Dictionary = c
		_card_meta[String(card.get("id", ""))] = card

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
	# 观感（布光/棋盘色层/地形染色）与建筑落位规格都从数据来，代码里不写死
	_look = _shell.get("look", {})
	_tile_spec = RtsTileSpec.spec_from(_planning)

	# 注意：**不要把缩短后的时长写回关卡** —— 关卡的 round_seconds 是规则真源，
	# 波次时间（0..60）要按它校验；--phase-seconds 只改"表现层这一场跑多久"。
	_layout = layout
	return _new_session()


func _new_session() -> bool:
	var res: Dictionary = _mdl.call("CampaignNew",
		_units_doc, _combat, _planning, _level, _shell, _layout, _encounter, _tuning, _status_doc,
		_seed, true)
	if not bool(res.get("ok", false)):
		var errs: Array = res.get("errors", [])
		var text := "session failed"
		if not errs.is_empty():
			text += ": " + String(errs[0])
		_fatal(text)
		return false
	_handle = int(res.get("handle", 0))
	_arena = res.get("arena", {})
	_mdl.call("CampaignBeginPlanning", _handle)
	_state = _mdl.call("CampaignInfo", _handle)
	_view = _mdl.call("BattleSnapshot", _handle)
	phase_name = "planning"
	round_kind = ""
	round_index = 0
	phase_left = _round_seconds
	_selected.clear()
	_has_order = false
	last_order = ""
	armed_card = ""
	return true


func _pick_level() -> Dictionary:
	var found := _find_row(_levels, "levels", DEFAULT_LEVEL)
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
# 3D 世界
# ===========================================================================
func _build_world() -> void:
	_build_environment()
	# 地形（真实高度场网格 + 地块侧壁 + 装饰）
	_terrain = Node3D.new()
	_terrain.name = "Terrain"
	_terrain.set_script(load(TERRAIN_PATH) as Script)
	add_child(_terrain)
	_terrain.call("build", _shell, _look)
	var ground := Callable(_terrain, "height_at")

	# 棋盘
	_board = Node3D.new()
	_board.name = "Board"
	_board.set_script(load(BOARD_PATH) as Script)
	add_child(_board)
	_board.call("set_arena", _arena, _board_theme, _tile_spec, _look)
	board_cols = 6
	board_rows = 3
	board_tiles = 18

	# 建筑
	_buildings = Node3D.new()
	_buildings.name = "Buildings"
	_buildings.set_script(load(BUILDINGS_PATH) as Script)
	add_child(_buildings)
	_buildings.call("configure", _building_defs, PLAYER_COLOR, ENEMY_COLOR, _tile_spec)
	_buildings.call("set_arena", _arena)

	# 单兵层（真实 GLB + 错峰空降 + 行走/攻击动画）
	_squad_layer = Node3D.new()
	_squad_layer.name = "UnitLayer"
	_squad_layer.set_script(load(UNIT_LAYER_PATH) as Script)
	add_child(_squad_layer)
	_squad_layer.call("configure", _unit_defs)
	_squad_layer.call("set_ground", ground)
	_squad_layer.call("set_arena", _arena)

	# 镜头（夹取范围 = 三块势力区域外包矩形，不是底壳尺寸）
	_camera = Node3D.new()
	_camera.name = "Camera"
	_camera.set_script(load(CAMERA_PATH) as Script)
	add_child(_camera)
	_camera.call("setup", _arena, _playfield_rect())

	# HUD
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

	# 倒计时（独立可编辑场景；盖在 HUD 之上，但不吃鼠标）
	var cd_packed := load(COUNTDOWN_SCENE) as PackedScene
	if cd_packed != null:
		_countdown = cd_packed.instantiate() as Control
		_countdown.name = "BattleCountdown"
		canvas.add_child(_countdown)


# ===========================================================================
# 布光 / 天空 / 雾（观感参数全在 shell 的 look 块里，不在代码里写死）
# ===========================================================================
#
# 目标平台是 Steam + 低中端手机，所以这里**只用最便宜的那一档**：
# 一张程序天空 + 一盏主方向光（软阴影）+ 一盏冷色补光 + 极轻的距离雾。
# 明确不开：SSAO / SSIL / SSR / SDFGI / 体积雾 / Glow —— 这几样在手机上不是"贵"，是"跑不动"。
func _build_environment() -> void:
	var look := _look
	var env := Environment.new()
	var sky_mat := ProceduralSkyMaterial.new()
	var sky: Dictionary = look.get("sky", {})
	sky_mat.sky_top_color = _hex(sky, "top", "#6E9BCB")
	sky_mat.sky_horizon_color = _hex(sky, "horizon", "#DCE4E6")
	sky_mat.ground_bottom_color = _hex(sky, "ground", "#8C8676")
	sky_mat.ground_horizon_color = _hex(sky, "horizon", "#DCE4E6")
	sky_mat.sky_energy_multiplier = float(sky.get("energy", 0.9))
	var sky_res := Sky.new()
	sky_res.sky_material = sky_mat
	env.background_mode = Environment.BG_SKY
	env.sky = sky_res
	var amb: Dictionary = look.get("ambient", {})
	env.ambient_light_source = Environment.AMBIENT_SOURCE_SKY
	env.ambient_light_sky_contribution = 0.9
	env.ambient_light_color = _hex(amb, "color", "#BFD0DF")
	env.ambient_light_energy = float(amb.get("energy", 0.62))
	# 色调映射：ACES（轻量且不洗白），对比/饱和只微调 —— 低饱和度才是"沙盘"而不是"糖水片"
	var tm: Dictionary = look.get("tonemap", {})
	env.tonemap_mode = Environment.TONE_MAPPER_AGX \
		if String(tm.get("mode", "aces")) == "agx" else Environment.TONE_MAPPER_ACES
	env.tonemap_exposure = float(tm.get("exposure", 1.0))
	env.tonemap_white = float(tm.get("white", 1.0))
	env.adjustment_enabled = true
	env.adjustment_contrast = float(tm.get("contrast", 1.05))
	env.adjustment_saturation = float(tm.get("saturation", 1.04))
	env.adjustment_brightness = 1.0
	# 距离雾：只用来柔化地图最远那圈边缘。
	# **必须用深度模式**：指数雾在 60m 处就吃掉三成对比度，整片战场会发白发灰
	# （2026-11-22 的实测色：近处 113,136,69 → 60m 处 163,184,139）。
	# 深度模式 + begin/end，战场近处零影响，只把 120m 以外的树林与地块边缘按曲线淡出去。
	var fog: Dictionary = look.get("fog", {})
	env.fog_enabled = true
	env.fog_light_color = _hex(fog, "color", "#C8D4DC")
	if String(fog.get("mode", "depth")) == "depth":
		env.fog_mode = Environment.FOG_MODE_DEPTH
		env.fog_depth_begin = float(fog.get("begin", 120.0))
		env.fog_depth_end = float(fog.get("end", 440.0))
		env.fog_depth_curve = float(fog.get("curve", 1.6))
		env.fog_density = 1.0
	else:
		env.fog_mode = Environment.FOG_MODE_EXPONENTIAL
		env.fog_density = float(fog.get("density", 0.0026))
	env.fog_sky_affect = 0.15
	# 高开销特效全部明确关闭（截图验收与自检都会核这几项）
	env.ssao_enabled = false
	env.ssil_enabled = false
	env.ssr_enabled = false
	env.sdfgi_enabled = false
	env.volumetric_fog_enabled = false
	env.glow_enabled = false
	var we := WorldEnvironment.new()
	we.name = "Env"
	we.environment = env
	add_child(we)

	# 主方向光：暖色、约 50° 俯角、侧前方打光（把建筑立面和地块厚度照出层次）
	var sun_k: Dictionary = look.get("sun", {})
	var sun := DirectionalLight3D.new()
	sun.name = "Sun"
	sun.rotation_degrees = Vector3(float(sun_k.get("pitch_deg", -50.0)),
		float(sun_k.get("yaw_deg", -56.0)), 0.0)
	sun.light_color = _hex(sun_k, "color", "#FFE9C9")
	sun.light_energy = float(sun_k.get("energy", 1.28))
	sun.shadow_enabled = bool(sun_k.get("shadow", true))
	sun.shadow_blur = float(sun_k.get("shadow_blur", 1.25))
	sun.light_angular_distance = float(sun_k.get("angular_distance", 0.7))
	sun.directional_shadow_mode = DirectionalLight3D.SHADOW_PARALLEL_2_SPLITS
	sun.directional_shadow_max_distance = 260.0
	add_child(sun)

	# 补光：冷色、不投影（阴影里有蓝，不会死黑）
	var fill_k: Dictionary = look.get("fill", {})
	var fill := DirectionalLight3D.new()
	fill.name = "Fill"
	fill.rotation_degrees = Vector3(float(fill_k.get("pitch_deg", -34.0)),
		float(fill_k.get("yaw_deg", 128.0)), 0.0)
	fill.light_color = _hex(fill_k, "color", "#9CBCE8")
	fill.light_energy = float(fill_k.get("energy", 0.26))
	fill.shadow_enabled = false
	add_child(fill)


func _hex(d: Dictionary, key: String, fallback: String) -> Color:
	var v := String(d.get(key, fallback))
	return Color(v) if not v.is_empty() else Color(fallback)


## 战场可玩范围 = 三块势力区域多边形的外包矩形（世界米）。
## 镜头夹取、截图取景都以它为准；底壳比它大一大圈，就是为了让这圈外面还有地。
func _playfield_rect() -> Rect2:
	var min_x := 1e9
	var max_x := -1e9
	var min_z := 1e9
	var max_z := -1e9
	var regions: Dictionary = _shell.get("regions", {})
	for kind in ["player", "neutral", "enemy"]:
		for row in (regions.get(kind, []) as Array):
			if row is Array and (row as Array).size() >= 2:
				min_x = minf(min_x, float(row[0]))
				max_x = maxf(max_x, float(row[0]))
				min_z = minf(min_z, float(row[1]))
				max_z = maxf(max_z, float(row[1]))
	if min_x > max_x:
		return Rect2(Vector2(float(_arena.get("min_x", -104.0)), float(_arena.get("min_z", -22.0))),
			Vector2(float(_arena.get("max_x", 104.0)) - float(_arena.get("min_x", -104.0)),
				float(_arena.get("max_z", 22.0)) - float(_arena.get("min_z", -22.0))))
	return Rect2(Vector2(min_x, min_z), Vector2(max_x - min_x, max_z - min_z))


# ===========================================================================
# 每帧
# ===========================================================================
func _process(delta: float) -> void:
	if _handle == 0:
		return
	if phase_name == "battle":
		var step: Dictionary = _mdl.call("BattleStep", _handle, minf(delta, 0.1))
		# 伤害跳字：Model 每帧把队列排空一次，这里原样丢给表现层（不重算颜色）
		_squad_layer.call("push_hits", step.get("events", []))
		_view = _mdl.call("BattleSnapshot", _handle)
		battle_phase = String(_view.get("phase", ""))
		countdown_step = int(_view.get("countdown_step", 0))
		# 60 秒只从正式交战开始算：布阵倒计时（3 秒）不占战斗时长。
		if battle_phase == "combat_active":
			phase_left -= delta * time_scale
		_feed_camera_follow()
		if phase_left <= 0.0 or bool(_view.get("finished", false)):
			_finish_round()
	_hud_tick += delta
	_refresh(false)


## 把"我方小队质心"喂给镜头：60 秒自动战斗里玩家不操作时，镜头自己跟上去。
func _feed_camera_follow() -> void:
	var sum := Vector3.ZERO
	var n := 0
	for s in _view.get("units", []):
		var sq: Dictionary = s
		if int(sq.get("side", 0)) != 0:
			continue
		sum += Vector3(float(sq.get("x", 0.0)), 0.0, float(sq.get("z", 0.0)))
		n += 1
	if n == 0:
		_camera.call("stop_follow")
		return
	var c := sum / float(n)
	_camera.call("follow_world", c.x, c.z)


## 本轮打完：结算（幸存 base_damage 扣基地）→ 决出胜负就进 result，
## 没决出来就回 planning 重新打牌（**每轮重规划**，这是 Phase 3 的循环口径）。
func _finish_round() -> void:
	_mdl.call("CampaignSettleRound", _handle)
	_state = _mdl.call("CampaignInfo", _handle)
	_view = _mdl.call("BattleSnapshot", _handle)
	round_kind = "done"
	phase_left = 0.0
	if String(_state.get("outcome", "")) != "":
		phase_name = "result"
		status_text = _result_text()
		_camera.call("apply_phase", "result")
		_refresh(true)
		return
	_mdl.call("CampaignBeginPlanning", _handle)
	_state = _mdl.call("CampaignInfo", _handle)
	_view = _mdl.call("BattleSnapshot", _handle)
	phase_name = "planning"
	round_kind = ""
	round_index = int(_state.get("round_index", 0))
	phase_left = _round_seconds
	_selected.clear()
	armed_card = ""
	status_text = I18n.t("battle.round.next", {"n": round_index + 1})
	_camera.call("apply_phase", "planning")
	_refresh(true)


func _result_text() -> String:
	if enemy_hp <= 0.0 and player_hp > 0.0:
		return I18n.t("battle.result.win")
	if player_hp <= 0.0 and enemy_hp > 0.0:
		return I18n.t("battle.result.lose")
	if player_hp <= 0.0 and enemy_hp <= 0.0:
		return I18n.t("battle.result.draw")
	return I18n.t("battle.result.timeout")


func _refresh(force: bool) -> void:
	selected_count = _selected.size()
	player_hp = float(_view.get("player_hp", 0.0))
	enemy_hp = float(_view.get("enemy_hp", 0.0))
	army_units = int(_state.get("army_units", 0))
	round_index = int(_state.get("round_index", 0))
	live_units = 0
	for _sq in _view.get("units", []):
		live_units += 1
	built_count = (_arena.get("player_buildings", []) as Array).size()

	if _squad_layer != null and is_instance_valid(_squad_layer):
		_squad_layer.call("set_display_mode", phase_name == "planning")
		_squad_layer.call("update_view", _view, _selected, _order_point, _has_order)
		model_instances = int(_squad_layer.call("model_instance_count"))
		real_models = 1 if model_instances > 0 else 0
	if _blood != null and is_instance_valid(_blood):
		_blood.call("set_view", _view, _camera.get("camera"), _selected, _status_meta)
		status_chips = int(_blood.call("chip_count"))
	if _countdown != null and is_instance_valid(_countdown):
		_countdown.call("update_state", String(_view.get("phase", "")),
			int(_view.get("countdown_step", 0)), float(_view.get("countdown_left", 0.0)))
	if _hud != null and is_instance_valid(_hud):
		if force or _hud_tick >= 0.1:
			_hud.call("refresh", _state, _view, phase_name, phase_left, _selected.size(), _extra_hud())
			_hud_tick = 0.0
	# 探针每帧刷新（重建建筑/换阶段后立刻可断言，不用等下一次 force）
	if _buildings != null and is_instance_valid(_buildings):
		space_probe = String(_buildings.call("measure_text"))
	if _terrain != null and is_instance_valid(_terrain):
		terrain_probe = String(_terrain.call("material_report"))
	if _board != null and is_instance_valid(_board):
		board_probe = String(_board.call("look_report"))
		aim_probe = String(_board.call("aim_report"))
	if _squad_layer != null and is_instance_valid(_squad_layer):
		anim_report = String(_squad_layer.call("anim_report"))
		tracer_probe = String(_squad_layer.call("tracer_report"))
		tracer_min_y = float(_squad_layer.call("tracer_min_y"))
		tracer_peak_y = float(_squad_layer.call("tracer_peak_y"))
	hand_count = int(_state.get("hand_count", 0))
	draw_count = int(_state.get("draw_pile", 0))
	discard_count = int(_state.get("discard_pile", 0))
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("probe_text"):
		hand_probe = String(_hud.call("probe_text"))
	visual_probe = "space[%s] terrain[%s] board[%s] visual_ok=%d" % [
		space_probe, terrain_probe, board_probe, 1 if _visual_ok() else 0]
	if phase_name == "planning":
		var fm: Dictionary = _framing_measure()
		var fr: Dictionary = fm.get("framing", {})
		planning_probe = "all_18=%d bad_zone=%d overlap=%d aim=%d corners=%d dist=%.1f dz=%.1f" % [
			1 if bool(fm.get("ok", false)) else 0, int(fm.get("bad_zone", -1)),
			int(fm.get("bad_overlap", -1)), int(fm.get("bad_aim", -1)),
			1 if bool(fm.get("corners_on_ground", false)) else 0,
			float(fr.get("dist", 0.0)), float(fr.get("dz", 0.0))]


## 三条探针同时成立才算过：
##   space  —— 占地 38~44% / 左上偏移 / 正面朝镜头 / 不越格（空场时 n=0 不算错）
##   terrain —— 真的绑上了着色器 + 4 张底材 + 2 张图集 + 非零 mat_map
##   board  —— 半透明、双色差在 6~10%、有软边
func _visual_ok() -> bool:
	if not terrain_probe.contains("shader=1") or not terrain_probe.contains("tex=4"):
		return false
	if not terrain_probe.contains("atlas=2") or terrain_probe.contains("matmap=0"):
		return false
	if not board_probe.contains("ok=1"):
		return false
	if space_probe.contains("n=0"):
		return true
	return space_probe.contains("space_ok=1")


## 顶部敌方意图栏：告诉玩家"这一场要面对什么"，而不是让他拖镜头去偷看。
## 顶部敌方意图栏：**明牌**告诉玩家这一轮面对什么（兵种 + 人数 + 定位），不显战力数字。
func _intent_text() -> String:
	var name := String(_encounter.get("faction_display", _encounter.get("display_name", "")))
	if phase_name == "result":
		return I18n.t("battle.intent.done", {"name": name})
	return I18n.t("battle.intent.short", {"name": name, "n": _wave_count(round_index)})


## 顶部敌方出兵图标条（最多 3 个兵种，按人数降序）：`[{unit, name, count, icon}]`。
## 数据源是关卡 rounds[].enemy_waves[].squads（明牌），不读任何战斗快照。
func _intent_icons() -> Array:
	var out: Array = []
	if phase_name == "result":
		return out
	var rounds: Array = _level.get("rounds", [])
	if rounds.is_empty():
		return out
	var row: Dictionary = rounds[mini(round_index, rounds.size() - 1)]
	var counts := {}
	var order: Array[String] = []
	for w in row.get("enemy_waves", []):
		for sq in (w as Dictionary).get("squads", []):
			var sid := String((sq as Dictionary).get("unit", ""))
			if sid.is_empty():
				continue
			if not counts.has(sid):
				counts[sid] = 0
				order.append(sid)
			counts[sid] = int(counts[sid]) + int((sq as Dictionary).get("count", 0))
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


## 第 n 轮（0 起）的敌军总人数。关卡 rounds 不够长时按最后一轮重复。
func _wave_count(index: int) -> int:
	var rows: Array = _arena.get("rounds", [])
	if rows.is_empty():
		return 0
	var row: Dictionary = rows[mini(index, rows.size() - 1)]
	var n := 0
	# ArenaInfoDict 的 rounds 已经压平成 `waves[{t,count}]`（不再有 squads 明细）
	for w in row.get("waves", []):
		n += int((w as Dictionary).get("count", 0))
	return n


## 选中单位的信息（**只读**，HUD 用它显示"这是谁"，不提供任何操作）。
func _selected_info() -> Dictionary:
	if _selected.is_empty():
		return {}
	var sid := int(_selected[0])
	for s in _view.get("units", []):
		var sq: Dictionary = s
		if int(sq.get("id", 0)) != sid:
			continue
		var def: Dictionary = _unit_defs.get(String(sq.get("unit_id", "")), {})
		return {
			"name": String(def.get("display_name", sq.get("display_name", ""))),
			"side": int(sq.get("side", 0)),
			"hp": float(sq.get("hp", 0.0)),
			"max_hp": float(sq.get("max_hp", 1.0)),
			"max": float(sq.get("max_hp", 1.0)),
			"damage": float(def.get("attack_damage", 0.0)),
			"cooldown": float(def.get("attack_cooldown", 1.0)),
			"armor": float(def.get("armor", 0.0)),
			"state": String(sq.get("state", "hold")),
			"state_age": float(sq.get("state_age", 0.0)),
			"star": int(sq.get("star", 1)),
			"statuses": sq.get("statuses", []),
			"status_text": String(sq.get("status_text", "-")),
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
		"gold": 0,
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
	}


## 状态展示元数据（id → {name, badge_color, border_color, is_debuff, show_stacks, icon_path}）。
## 文案走 i18n_name 的 key；颜色只做语法透传（Color() 解析），HUD 不再自己配色。
## 状态**规则**不在这里 —— 只有这张表（表现）与 Model 的 StatusCatalog（求值）。
func _build_status_meta(doc: Dictionary) -> Dictionary:
	var out := {}
	for row in doc.get("statuses", []):
		var d: Dictionary = row
		var sid := String(d.get("id", ""))
		if sid.is_empty():
			continue
		out[sid] = {
			"name": I18n.t(String(d.get("i18n_name", ""))),
			"badge_color": String(d.get("badge_color", "#3A2E24")),
			"border_color": String(d.get("border_color", "#C9A75A")),
			"is_debuff": bool(d.get("is_debuff", false)),
			"show_stacks": bool(d.get("show_stacks", false)),
			"icon_path": String(d.get("icon_path", "")),
			"enabled": bool(d.get("enabled", true)),
		}
	return out


## 三合一返牌：把"哪一格合的"投影成屏幕点，HUD 用它做金光飞入的起点。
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
	if event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		if mb.button_index == MOUSE_BUTTON_WHEEL_UP and mb.pressed:
			_camera.call("zoom_by", 1.0 / 1.14)
			return
		if mb.button_index == MOUSE_BUTTON_WHEEL_DOWN and mb.pressed:
			_camera.call("zoom_by", 1.14)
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
		if mm.button_mask & MOUSE_BUTTON_MASK_LEFT:
			if mm.position.distance_to(_drag_from) > 6.0:
				_dragging = true
		if armed_card != "":
			var g := ground_at_screen(mm.position)
			_hover_tile = tile_at(g.x, g.z)
			_board.call("set_hover_tile", _hover_tile)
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
			KEY_SPACE:
				select_all_squads()
			KEY_ESCAPE:
				cancel_arm()
			KEY_ENTER:
				begin_execution()


func _finish_left(pos: Vector2) -> void:
	if armed_card != "":
		var g := ground_at_screen(pos)
		var tile := tile_at(g.x, g.z)
		print("[battle] build click pos=%s world=%s tile=%d" % [str(pos), str(g), tile])
		if tile > 0:
			_build_at(tile)
		return
	if _dragging:
		box_select_screen(Rect2(_drag_from, pos - _drag_from).abs())
		_dragging = false
		return
	pick_at_screen(pos)


## 右键：**什么都不做**。2026-11-22 玩家口径「选中己方或敌人单位都不可操作，只显示信息」，
## 所以这里没有集火、没有移动、没有停火 —— 唯一保留的是"点一下看它是谁"。
func _right_click(pos: Vector2) -> void:
	pick_at_screen(pos)
	status_text = ""


func ground_at_screen(pos: Vector2) -> Vector3:
	var cam: Camera3D = _camera.get("camera")
	if cam == null:
		return Vector3.ZERO
	var from := cam.project_ray_origin(pos)
	var dir := cam.project_ray_normal(pos)
	if absf(dir.y) < 0.00001:
		return Vector3(from.x, 0.0, from.z)
	var t := -from.y / dir.y
	var p := from + dir * maxf(t, 0.0)
	var y := 0.0
	if _terrain != null and is_instance_valid(_terrain):
		y = float(_terrain.call("height_at", p.x, p.z))
	return Vector3(p.x, y, p.z)


## 屏幕点 → 战术格子序号（0 = 没点到）。格子在数据里都是轴对齐矩形。
func tile_at(x: float, z: float) -> int:
	for t in _arena.get("tiles", []):
		var d: Dictionary = t
		var hw := float(d.get("w", 4.0)) * 0.5 + TILE_PICK_SLACK
		var hd := float(d.get("d", 4.0)) * 0.5 + TILE_PICK_SLACK
		if absf(x - float(d.get("x", 0.0))) <= hw and absf(z - float(d.get("z", 0.0))) <= hd:
			return int(d.get("index", 0))
	return 0


func pick_at_screen(pos: Vector2) -> void:
	var p := ground_at_screen(pos)
	var id := int(_mdl.call("BattlePickWorld", _handle, p.x, p.z, 0, 0.8))
	_selected.clear()
	if id > 0:
		_selected.append(id)


func box_select_screen(rect: Rect2) -> void:
	_selected.clear()
	var cam: Camera3D = _camera.get("camera")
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


## 兼容旧调用：现在一律拒绝（Model 侧 `IsPlayerMicroOrder` 恒 false）。
func context_order_screen(_pos: Vector2, _world: Vector3) -> void:
	status_text = ""


## 兼容旧调用：玩家指令通道已下线，永远返回 0 条回执。
func order_selected(_order: String, _world: Vector3 = Vector3.ZERO, _target: int = -1) -> void:
	status_text = ""


## 截图/自检用：**屏幕上最靠中间**的那支敌方小队的屏幕坐标。
## 只挑投影后真的落在视口里的队 —— 否则右键会点到画面外（相机在攻防阶段会跟着我方走）。
func screen_pos_of_enemy() -> Vector2:
	var cam: Camera3D = _camera.get("camera")
	if cam == null:
		return Vector2(-1.0, -1.0)
	var vp := get_viewport().get_visible_rect().size
	var center := vp * 0.5
	var best := Vector2(-1.0, -1.0)
	var best_d := 1e12
	for s in _view.get("units", []):
		var sq: Dictionary = s
		if int(sq.get("side", 0)) != 1:
			continue
		var sp := cam.unproject_position(Vector3(float(sq.get("x", 0.0)), 1.0, float(sq.get("z", 0.0))))
		if sp.x < 8.0 or sp.y < 8.0 or sp.x > vp.x - 8.0 or sp.y > vp.y - 8.0:
			continue
		var d := sp.distance_squared_to(center)
		if d < best_d:
			best_d = d
			best = sp
	return best


## 截图/自检用：在战场中间放一支敌方小队（验证"右键集火"真的点到敌人）。
## 同时全选我方小队 —— 截图脚本的执行顺序是"先放敌人、后全选、再右键"，
## 把选择一起做掉，右键才有可下令的队（这是测试辅助，不是玩法入口）。
func spawn_enemy_demo() -> void:
	if _handle == 0:
		return
	var x := (float(_arena.get("player_zone_x", -32.0)) + float(_arena.get("enemy_zone_x", 32.0))) * 0.5
	_mdl.call("BattleSpawn", _handle, 1, "bandit_marauder", 1, x, 0.0)
	_view = _mdl.call("BattleSnapshot", _handle)
	select_all_squads()
	_refresh(true)


## 截图/自检用固定机位：
##   { "focus_tile": 8 }  盯住某一格；{ "focus": [x, z] } 盯住世界点；
##   { "dist": 26 }       机位距离；
##   { "wide": true }     先放开夹取范围（验收"整张图有没有露出图外虚空"用）。
## 会关掉自动跟随，保证连拍两张是同一个构图。
func apply_shot_camera(spec: Dictionary) -> void:
	if _camera == null:
		return
	_camera.call("stop_follow")
	if bool(spec.get("wide", false)):
		_camera.call("frame_wide", _playfield_rect())
	if spec.has("pitch"):
		_camera.call("set_pitch_deg", float(spec["pitch"]))
	var fx := float(_arena.get("player_zone_x", -32.0))
	var fz := 0.0
	if spec.has("focus_battle"):
		# 跟着"真正在打的那一坨"取景：取所有激活单位（双方）的质心。
		# 写死坐标在 60 秒自动战斗里必然飘掉 —— 接敌点每局都不一样。
		var c := _battle_centroid()
		fx = c.x
		fz = c.z
	elif spec.has("focus_tile"):
		var row := _tile_of(int(spec["focus_tile"]))
		fx = float(row.get("x", fx))
		fz = float(row.get("z", fz))
	elif spec.has("focus"):
		var arr: Array = spec["focus"]
		if arr.size() >= 2:
			fx = float(arr[0])
			fz = float(arr[1])
	if spec.has("dist"):
		_camera.call("set_distance", float(spec["dist"]))
	_camera.call("set_focus_world", fx, fz)
	_camera.call("snap")


## 交战质心（截图取景用）：优先取"正在打的那一坨"，没有交战的单位才退回全体质心。
## 不这么做的话，进攻战里镜头会被后面还在行军的波次拉到大空地上（画面上只剩草）。
func _battle_centroid() -> Vector3:
	var hot := Vector3.ZERO
	var hot_n := 0
	var all := Vector3.ZERO
	var all_n := 0
	for s in _view.get("units", []):
		var sq: Dictionary = s
		var p := Vector3(float(sq.get("x", 0.0)), 0.0, float(sq.get("z", 0.0)))
		all += p
		all_n += 1
		if String(sq.get("state", "")) == "fight":
			hot += p
			hot_n += 1
	if hot_n > 0:
		return hot / float(hot_n)
	if all_n > 0:
		return all / float(all_n)
	return Vector3(float(_arena.get("player_zone_x", -32.0)), 0.0, 0.0)


## 截图/自检用：**下一个顺次填充格**中心的屏幕坐标（-1,-1 = 棋盘满了 / 没相机）。
## 只用来把"真点一下格子"落到正确位置 —— 落子规则仍然由 Model 判定，界面不做例外。
## 截图/自检用：**我方第一名活着的单兵**的屏幕坐标（-1,-1 = 场上没人）。
## 点它 = 点一个真的单位（不是点空地），用来验"选中只弹只读信息"。
func screen_pos_of_friend_unit() -> Vector2:
	var cam: Camera3D = _camera.get("camera")
	if cam == null:
		return Vector2(-1.0, -1.0)
	for s in _view.get("units", []):
		var sq: Dictionary = s
		if int(sq.get("side", 1)) != 0:
			continue
		var p := Vector3(float(sq.get("x", 0.0)), 0.0, float(sq.get("z", 0.0)))
		return cam.unproject_position(p + Vector3(0.0, 0.7, 0.0))
	return Vector2(-1.0, -1.0)


## 截图/自检用：指定格子中心的屏幕坐标（-1,-1 = 没相机 / 没这格）。
func screen_pos_of_tile(tile: int) -> Vector2:
	var cam: Camera3D = _camera.get("camera")
	if cam == null:
		return Vector2(-1.0, -1.0)
	var row := _tile_of(tile)
	if row.is_empty():
		return Vector2(-1.0, -1.0)
	var p := Vector3(float(row.get("x", 0.0)), 0.0, float(row.get("z", 0.0)))
	# 抬到单位胸口高度，点选更容易落在人身上
	return cam.unproject_position(p + Vector3(0.0, 0.9, 0.0))


func screen_pos_of_next_fill() -> Vector2:
	var cam: Camera3D = _camera.get("camera")
	if cam == null:
		return Vector2(-1.0, -1.0)
	var tile := int(_state.get("next_fill_tile", 0))
	if tile <= 0:
		return Vector2(-1.0, -1.0)
	var row := _tile_of(tile)
	if row.is_empty():
		return Vector2(-1.0, -1.0)
	var p := Vector3(float(row.get("x", 0.0)), 0.0, float(row.get("z", 0.0)))
	return cam.unproject_position(p)


func _tile_of(index: int) -> Dictionary:
	for t in _arena.get("tiles", []):
		var row: Dictionary = t
		if int(row.get("index", 0)) == index:
			return row
	return {}


# ===========================================================================
# 规划期 6×3 单屏全显探针（--check / 验收报告的唯一入口）
# ===========================================================================
## 在**真实窗口尺寸**下量四件事（全部走真实代码，不读常量、不重推公式）：
##   ① 18 个战术格的四角投影 100% 落在屏幕内，且落在 HUD 让出的黄金可视区（±0.90 / -0.40~+0.74）；
##   ② 与 HUD 四个贴边面板的矩形**零重叠**（拿节点的 get_global_rect 实测）；
##   ③ 每格中心点回打 Raycast，`aim_tile_at_screen` 必须命中同一格（换机位后瞄准仍准）；
##   ④ 屏幕四角射线都落在底壳地表范围内（不露虚空）。
## 返回 `{ ok, w, h, tiles, bad_corner, bad_zone, bad_overlap, bad_aim, corners_on_ground, ... }`。
func planning_framing_probe(w: int, h: int, force: Dictionary = {}) -> Dictionary:
	var win := get_window()
	var old := win.size
	win.size = Vector2i(w, h)
	await get_tree().process_frame
	await get_tree().process_frame
	if _camera == null:
		return {"ok": false, "error": "no_camera"}
	if force.is_empty():
		_camera.call("apply_phase", "planning", true)
	else:
		# 反向验错用：强行给一个错机位（贴脸 / 瞄错点），探针必须判红。
		_camera.call("stop_follow")
		if force.has("raw_dist"):
			# 绕开"最大拉远 = 一个区"的夹取，专门验"拉太远 → 撑满断言必须判红"
			_camera.call("set_distance_raw", float(force.get("raw_dist", 130.0)))
		else:
			_camera.call("set_distance", float(force.get("dist", 30.0)))
		_camera.call("set_focus_world", float(force.get("x", -72.5)), float(force.get("z", 0.0)))
	_camera.call("snap")
	var report := _framing_measure()
	report["w"] = w
	report["h"] = h
	win.size = old
	await get_tree().process_frame
	return report


## 只量一次（不改窗口、不动机位）：`planning_probe` 与 `planning_framing_probe` 共用这一份。
func _framing_measure() -> Dictionary:
	if _camera == null or not is_instance_valid(_camera):
		return {"ok": false, "error": "no_camera"}
	var vp := get_viewport().get_visible_rect().size
	var cam: Camera3D = _camera.get("camera")
	var zone: Dictionary = _camera.call("planning_safe_zone")
	var zx := float(zone.get("x", 0.88))
	var zt := float(zone.get("top", 0.72))
	var zb := float(zone.get("bottom", -0.36))
	var hud_rects := _hud_rects()
	var top_h := float(_camera.call("planning_top_probe_h"))
	var roof_ndc_max := -2.0
	var tiles := 0
	var bad_corner := 0
	var bad_zone := 0
	var bad_overlap := 0
	var bad_aim := 0
	var ndc_min := Vector2(2.0, 2.0)
	var ndc_max := Vector2(-2.0, -2.0)
	for t in _arena.get("tiles", []):
		var row: Dictionary = t
		if String(row.get("side", "")) != "player" or String(row.get("role", "")) != "build":
			continue
		tiles += 1
		var tx := float(row.get("x", 0.0))
		var tz := float(row.get("z", 0.0))
		var hw := float(row.get("w", 1.0)) * 0.5
		var hd := float(row.get("d", 1.0)) * 0.5
		var ty := float(row.get("terrain_y", 0.0))
		# 屋顶探针只用**格心**：塔只能建在格心附近，用角点算塔顶会平白多要 0.2 NDC
		roof_ndc_max = maxf(roof_ndc_max,
			1.0 - cam.unproject_position(Vector3(tx, ty + top_h, tz)).y / vp.y * 2.0)
		for dx in [-1.0, 1.0]:
			for dz in [-1.0, 1.0]:
				var sp := cam.unproject_position(Vector3(tx + hw * dx, ty, tz + hd * dz))
				if sp.x < 0.0 or sp.y < 0.0 or sp.x > vp.x or sp.y > vp.y:
					bad_corner += 1
				var nx := sp.x / vp.x * 2.0 - 1.0
				var ny := 1.0 - sp.y / vp.y * 2.0
				ndc_min = Vector2(minf(ndc_min.x, nx), minf(ndc_min.y, ny))
				ndc_max = Vector2(maxf(ndc_max.x, nx), maxf(ndc_max.y, ny))
				if absf(nx) > zx or ny > zt or ny < zb:
					bad_zone += 1
				for r in hud_rects:
					if (r as Rect2).has_point(sp):
						bad_overlap += 1
		var hit: Dictionary = aim_tile_at_screen(cam.unproject_position(Vector3(tx, ty + 0.9, tz)))
		if int(hit.get("tile", 0)) != int(row.get("index", 0)):
			bad_aim += 1
	var corners_ok := _corners_on_ground(cam, vp)
	# —— 构图量化（2026-11-27 第 4 棒新增）：三个数就是验收表的三个列 ——
	#   ratio_w / ratio_h = 18 格在屏幕上的宽/高占比（NDC 全幅 = 2，所以差值乘 0.5）；
	#   sym_x            = |min_x + max_x|，0 = 严格左右居中（<= 0.06 视为居中）；
	#   fill             = 相对安全区的填充率，1.0 = 刚好贴边；max(fill_x, fill_y) 就是"先贴边轴"。
	var ratio_w := (ndc_max.x - ndc_min.x) * 0.5
	var ratio_h := (ndc_max.y - ndc_min.y) * 0.5
	var sym_x := absf(ndc_min.x + ndc_max.x)
	var safe_h := (zt - zb) * 0.5
	var fill_x := ratio_w / maxf(zx, 1e-4)
	var fill_y := ratio_h / maxf(safe_h, 1e-4)
	var report := {
		"ok": tiles == 18 and bad_corner == 0 and bad_zone == 0 and bad_overlap == 0 and bad_aim == 0 and corners_ok,
		"vp": vp,
		"tiles": tiles,
		"bad_corner": bad_corner,
		"bad_zone": bad_zone,
		"bad_overlap": bad_overlap,
		"bad_aim": bad_aim,
		"ndc_min": ndc_min,
		"ndc_max": ndc_max,
		"ratio_w": ratio_w,
		"ratio_h": ratio_h,
		"sym_x": sym_x,
		"fill_x": fill_x,
		"fill_y": fill_y,
		"fill": maxf(fill_x, fill_y),
		"lead_axis": "x" if fill_x >= fill_y else "y",
		"roof_ndc_max": roof_ndc_max,
		"corners_on_ground": corners_ok,
		"framing": _camera.call("framing_report"),
	}
	return report


## HUD 四个贴边面板的真实矩形（节点名是契约；改名要同步这里与 战役HUD.tscn）。
func _hud_rects() -> Array:
	var out: Array = []
	if _hud == null or not is_instance_valid(_hud):
		return out
	for n in ["TopBar", "BottomLeftPanel", "BottomRightPanel", "HandArea", "UnitInfo"]:
		var c := _hud.find_child(String(n), true, false) as Control
		if c != null and c.is_visible_in_tree():
			out.append(c.get_global_rect())
	return out


## 屏幕四角：从相机打射线落到地面，必须仍在底壳地表范围内（否则就是"露出虚空"）。
func _corners_on_ground(cam: Camera3D, vp: Vector2) -> bool:
	var size_d: Dictionary = _shell.get("size", {})
	var hx := float(size_d.get("x", 400.0)) * 0.5
	var hz := float(size_d.get("z", 200.0)) * 0.5
	for p in [Vector2(0, 0), Vector2(vp.x, 0), Vector2(0, vp.y), Vector2(vp.x, vp.y)]:
		var g := ground_at_screen(p)
		if absf(g.x) > hx or absf(g.z) > hz:
			return false
	return true


# ===========================================================================
# 拖拽出牌（第 2 棒）：屏幕 → 格子 / 规则判定 / 唯一执行口
# ===========================================================================
## 屏幕点 → 战术格子（射线打在真实地形高度上，不是拍平的地板）。
## 返回 `{ tile, x, z }`，tile=0 = 没指到任何格子（空白/棋盘外）。
func aim_tile_at_screen(pos: Vector2) -> Dictionary:
	if _handle == 0:
		return {"tile": 0, "x": 0.0, "z": 0.0}
	var g := ground_at_screen(pos)
	var t := tile_at(g.x, g.z)
	return {"tile": t, "x": g.x, "z": g.z}


## 只读判定：这张牌能不能打在这一格（唯一真源 = Model 的 CheckTarget）。
func target_check(token: String, tile: int) -> Dictionary:
	if _handle == 0:
		return {"ok": false, "reason": "not_in_hand", "mode": "none_global"}
	return _mdl.call("CampaignTargetCheck", _handle, token, tile)


## 松手出牌：界面唯一调用口。失败**不改状态**（Model 里先 CheckTarget 再动手）。
func play_card_at(token: String, tile: int) -> Dictionary:
	if _handle == 0 or phase_name != "planning":
		return {"ok": false, "play": {"ok": false, "reason": "not_in_hand"}}
	var res: Dictionary = _mdl.call("CampaignPlayAt", _handle, token, tile)
	var play: Dictionary = res.get("play", {})
	if not bool(play.get("ok", false)):
		status_text = I18n.t("battle.reason." + String(play.get("reason", "blocked")))
		return res
	_state = res
	_arena = _mdl.call("BattleArenaInfo", _handle)
	_buildings.call("set_arena", _arena)
	_buildings.call("rebuild")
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


## 瞄准高亮：把"这一格现在合不合法"画到 3D 棋盘上（唯一实现在 战役棋盘.gd）。
func set_aim_tile(tile: int, state: String) -> void:
	if _board != null and is_instance_valid(_board):
		_board.call("set_aim_tile", tile, state)


## 截图用：重播一次抽牌飞行（纯表现，不动任何规则状态）。
func preview_draw_flight(count: int = 0) -> void:
	if _hud != null and is_instance_valid(_hud):
		_hud.call("preview_draw_flight", count)


## 截图用：重播一次"三合一返牌金光"——起点取兵营格的 3D 投影点（和真实触发时同一个坐标）。
func preview_merge_grant() -> void:
	if _hud == null or not is_instance_valid(_hud):
		return
	var tile := _merge_fx_tile if _merge_fx_tile > 0 else 8
	_hud.call("preview_merge_grant", screen_pos_of_tile(tile))


## 排空建筑事件队列，并把"升星/落子"转给建筑层；三合一还额外记一个序号给 HUD 打金光。
func _drain_board_events() -> Array:
	if _buildings == null or not is_instance_valid(_buildings):
		return []
	var packed: Dictionary = _mdl.call("CampaignBoardEvents", _handle)
	var events: Array = packed.get("events", [])
	for e in events:
		var ev: Dictionary = e
		if String(ev.get("kind", "")) == "upgraded":
			merge_fx_serial += 1
			_merge_fx_tile = int(ev.get("tile", 0))
	if not events.is_empty():
		_buildings.call("push_board_events", events)
	return events


## 选中刚产出的 n 名单兵（只读信息面板用；没有任何指令入口）。
func _select_newest(n: int) -> void:
	_selected.clear()
	var units: Array = _view.get("units", [])
	var start := maxi(units.size() - n, 0)
	for i in range(start, units.size()):
		var sq: Dictionary = units[i]
		if int(sq.get("side", 0)) == 0:
			_selected.append(int(sq.get("id", 0)))


# ===========================================================================
# 规划动作（HUD / 截图脚本调这些）
# ===========================================================================
func arm_build(card_id: String) -> void:
	if phase_name != "planning":
		status_text = I18n.t("battle.only_planning")
		return
	if armed_card == card_id:
		cancel_arm()
		return
	armed_card = card_id
	# 三合一产物带**特许落子权**：本轮可放任意已解锁空格（规则在 Model，界面只问一次）。
	_board.call("set_armed", true, _mdl.call("CampaignPlaceableTiles", _handle, _armed_is_free()))
	status_text = ""


func cancel_arm() -> void:
	armed_card = ""
	_hover_tile = 0
	_board.call("set_armed", false, [])
	status_text = ""


## 当前待落子的牌是不是"本轮免费的高星牌"（读 Model 的 hand_cards，不自己推规则）。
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
	_buildings.call("set_arena", _arena)
	_buildings.call("rebuild")
	_view = _mdl.call("BattleSnapshot", _handle)
	# 建筑事件（placed / upgraded / merged_out）→ 直接转给建筑层；"天降落子 / 升星金光"挂这里
	_drain_board_events()
	var name := armed_card
	for b in _planning.get("buildings", []):
		var row: Dictionary = b
		for c in _planning.get("cards", []):
			var card: Dictionary = c
			if String(card.get("id", "")) == armed_card and String(card.get("building", "")) == String(row.get("id", "")):
				name = String(row.get("display_name", name))
	status_text = I18n.t("battle.build.done", {"name": name, "tile": tile})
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


func begin_execution() -> void:
	if _handle == 0 or phase_name != "planning":
		return
	cancel_arm()
	set_aim_tile(0, "none")
	_mdl.call("CampaignEndPlanning", _handle)
	_mdl.call("CampaignBeginRound", _handle)
	_state = _mdl.call("CampaignInfo", _handle)
	phase_name = "battle"
	round_kind = "battle"
	round_index = int(_state.get("round_index", 0))
	phase_left = _round_seconds
	_view = _mdl.call("BattleSnapshot", _handle)
	status_text = ""
	_camera.call("apply_phase", "battle")
	_refresh(true)


func set_time_scale(scale: float) -> void:
	if _handle == 0:
		return
	time_scale = float(_mdl.call("BattleSetTimeScale", _handle, scale))
	status_text = I18n.t("battle.speed", {"x": "%.0f" % time_scale})


func restart() -> void:
	if _handle > 0:
		_mdl.call("CampaignFree", _handle)
	_handle = 0
	_seed += 1
	if not _new_session():
		return
	_buildings.call("set_arena", _arena)
	_buildings.call("rebuild")
	_board.call("set_arena", _arena, _board_theme, _tile_spec, _look)
	_squad_layer.call("set_arena", _arena)
	_camera.call("apply_phase", "planning", true)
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
