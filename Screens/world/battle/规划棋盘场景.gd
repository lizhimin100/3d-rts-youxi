extends Node3D
## 职责：**规划棋盘场景**（独立 3D 场景，2026-11-28 第 1 棒）——
##       草地地形 + 纯 5×4 沙盘 + 建筑 + 待命微缩方阵 + 规划期固定机位。
## 属于：Screens/battle（表现层；由 战役战场.gd 实例化/释放）
##
## 纪律：
##   · 这个场景**只负责规划期**：不跑战斗、不读回合、不碰 Model 会话；
##   · 棋盘外侧不再有 3D 基地实体：开局只有兵营 + 2 农场，主堡格只留在底壳数据里当血量锚点；
##   · 取景是"20 格几何中心 + 安全区二分"，唯一实现在这里（战役镜头.gd 只管机位数学）；
##   · 地面/棋盘/建筑/单位全部走既有表现层脚本，不复制第二套画法。

const ENV_PATH := "res://Screens/world/battle/" + "\u6218\u5f79\u73af\u5883.gd"
## 2026-12-12 Baton G-1：《夯土演兵场》原地替换旧高度场（旧 战役地形.gd 保留不删）。
## 节点名仍叫 Terrain、接口仍是 height_at / material_report —— 上层零改动。
const TERRAIN_PATH := "res://Screens/world/battle/" + "\u6f14\u5175\u573a.gd"
const BOARD_PATH := "res://Screens/world/battle/" + "\u6218\u5f79\u68cb\u76d8.gd"
const BUILDINGS_PATH := "res://Screens/world/battle/" + "\u6218\u5f79\u5efa\u7b51\u5c42.gd"
const CAMERA_PATH := "res://Screens/world/battle/" + "\u6218\u5f79\u955c\u5934.gd"
const UNIT_LAYER_PATH := "res://Screens/world/units/" + "\u5355\u5175\u5c42.gd"
## 规划期迷你防御塔（2026-12-05 BATON_4）：格子里的"已构筑塔"表现层
const TOWER_LAYER_PATH := "res://Screens/world/battle/" + "\u89c4\u5212\u5854\u5c42.gd"

const TILE_PICK_SLACK := 0.35
const PLAN_RECT_PAD := 0.2
const PLAN_TOP_PROBE_H := 7.4
const PLAN_TOP_MARGIN := 0.995
const PLAN_FOCUS_ITERS := 6

var terrain: Node3D = null
var board: Node3D = null
var buildings: Node3D = null
var units: Node3D = null
var mini_towers: Node3D = null
var camera: Node3D = null

var _arena: Dictionary = {}
var _shell: Dictionary = {}
var _look: Dictionary = {}
var _board_theme: Dictionary = {}
var _tile_spec: Dictionary = {}
## 规划期应有格子数（= Model 给的玩家 build 格；正式九格 = 9）。取景断言读它，不在检查里写死。
var _expected_tiles := 9
## planning.json › board.framing（俯角 / 安全区 / 塔顶探针）。
var _framing: Dictionary = {}


func build(ctx: Dictionary) -> void:
	_arena = ctx.get("arena", {})
	_shell = ctx.get("shell", {})
	_look = ctx.get("look", {})
	_board_theme = ctx.get("board_theme", {})
	_tile_spec = ctx.get("tile_spec", {})
	_expected_tiles = maxi(int(ctx.get("expected_tiles", 9)), 1)
	_framing = ctx.get("framing", {})
	var env: RefCounted = (load(ENV_PATH) as Script).new()
	env.call("build", self, _look)

	terrain = Node3D.new()
	terrain.name = "Terrain"
	terrain.set_script(load(TERRAIN_PATH) as Script)
	add_child(terrain)
	terrain.call("build", _shell, _look, ctx)

	board = Node3D.new()
	board.name = "Board"
	board.set_script(load(BOARD_PATH) as Script)
	add_child(board)
	board.call("set_arena", _arena, _board_theme, _tile_spec, _look)

	buildings = Node3D.new()
	buildings.name = "Buildings"
	buildings.set_script(load(BUILDINGS_PATH) as Script)
	add_child(buildings)
	buildings.call("configure", ctx.get("building_defs", {}),
		ctx.get("player_color", Color(0.30, 0.62, 1.00)),
		ctx.get("enemy_color", Color(1.00, 0.32, 0.26)), _tile_spec)
	buildings.call("set_arena", _arena)

	units = Node3D.new()
	units.name = "UnitLayer"
	units.set_script(load(UNIT_LAYER_PATH) as Script)
	add_child(units)
	units.call("configure", ctx.get("unit_defs", {}))
	units.call("set_ground", Callable(terrain, "height_at"))
	units.call("set_arena", _arena)
	units.call("set_display_mode", true)

	# 迷你防御塔层：只画"打出哨塔策略后格子里真的立起来的塔"（位置由 Model 算）。
	mini_towers = Node3D.new()
	mini_towers.name = "MiniTowers"
	mini_towers.set_script(load(TOWER_LAYER_PATH) as Script)
	add_child(mini_towers)
	mini_towers.call("configure", ctx.get("unit_defs", {}))
	mini_towers.call("set_ground", Callable(terrain, "height_at"))

	camera = Node3D.new()
	camera.name = "Camera"
	camera.set_script(load(CAMERA_PATH) as Script)
	add_child(camera)
	camera.call("setup", _arena, playfield_rect())
	camera.call("apply_phase", "planning", true)


# ===========================================================================
# 每帧 / 外部刷新
# ===========================================================================
func refresh(view: Dictionary, selected: Array, status_meta: Dictionary = {}) -> void:
	if units != null and is_instance_valid(units):
		units.call("update_view", view, selected, Vector3.ZERO, false, status_meta)


func update_arena(arena: Dictionary) -> void:
	_arena = arena
	if buildings != null and is_instance_valid(buildings):
		buildings.call("set_arena", _arena)
		buildings.call("rebuild")
	if board != null and is_instance_valid(board):
		board.call("set_arena", _arena, _board_theme, _tile_spec, _look)
		board.call("set_armed", false, [])


# ===========================================================================
# 输入辅助：屏幕 → 地面 / 格子
# ===========================================================================
func ground_at_screen(pos: Vector2) -> Vector3:
	var cam: Camera3D = camera.get("camera")
	if cam == null:
		return Vector3.ZERO
	var from := cam.project_ray_origin(pos)
	var dir := cam.project_ray_normal(pos)
	if absf(dir.y) < 0.00001:
		return Vector3(from.x, 0.0, from.z)
	var t := -from.y / dir.y
	var p := from + dir * maxf(t, 0.0)
	var y := 0.0
	if terrain != null and is_instance_valid(terrain):
		y = float(terrain.call("height_at", p.x, p.z))
	return Vector3(p.x, y, p.z)


func tile_at(x: float, z: float) -> int:
	for t in _arena.get("tiles", []):
		var d: Dictionary = t
		if String(d.get("side", "player")) != "player" or String(d.get("role", "build")) != "build":
			continue
		var hw := float(d.get("w", 4.0)) * 0.5 + TILE_PICK_SLACK
		var hd := float(d.get("d", 4.0)) * 0.5 + TILE_PICK_SLACK
		if absf(x - float(d.get("x", 0.0))) <= hw and absf(z - float(d.get("z", 0.0))) <= hd:
			return int(d.get("index", 0))
	return 0


func aim_tile_at_screen(pos: Vector2) -> Dictionary:
	# ① 指向建筑模型（哪怕是屋顶）→ 就是它脚下的格；避免射线穿到模型背后的格子造成闪切。
	if buildings != null and is_instance_valid(buildings) and camera != null:
		var bt := int(buildings.call("tile_under_screen", camera.get("camera"), pos))
		if bt > 0:
			var row := _tile_of(bt)
			return {"tile": bt, "x": float(row.get("x", 0.0)), "z": float(row.get("z", 0.0))}
	# ② 指向空地 → 原来的地面射线
	var g := ground_at_screen(pos)
	var t := tile_at(g.x, g.z)
	return {"tile": t, "x": g.x, "z": g.z}


## 某格建筑的屏幕包围盒（棋盘连环说明的自检/截图用）。
func building_screen_rect(tile: int) -> Rect2:
	if buildings == null or not is_instance_valid(buildings) or camera == null:
		return Rect2()
	return buildings.call("screen_rect_of_tile", camera.get("camera"), tile)


func screen_pos_of_tile(tile: int) -> Vector2:
	var cam: Camera3D = camera.get("camera")
	if cam == null:
		return Vector2(-1.0, -1.0)
	var row := _tile_of(tile)
	if row.is_empty():
		return Vector2(-1.0, -1.0)
	var p := Vector3(float(row.get("x", 0.0)), 0.0, float(row.get("z", 0.0)))
	return cam.unproject_position(p + Vector3(0.0, 0.9, 0.0))


func screen_pos_of_next_fill(tile: int) -> Vector2:
	var cam: Camera3D = camera.get("camera")
	if cam == null or tile <= 0:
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
# 棋盘/建筑/单位表现接口（HUD/截图脚本调）
# ===========================================================================
func set_aim_tile(tile: int, state: String) -> void:
	if board != null and is_instance_valid(board):
		board.call("set_aim_tile", tile, state)


func set_armed(on: bool, free_tiles: Array) -> void:
	if board != null and is_instance_valid(board):
		board.call("set_armed", on, free_tiles)


## 建造牌双色高亮（2026-12-04 BATON_3）：空格新建 / 同名同星叠合 / 悬停邻格光环。
## 规划期迷你防御塔：Model 的 `planned_tower_marks`（世界米）原样交给塔层。
func set_tower_marks(marks: Array) -> void:
	if mini_towers != null and is_instance_valid(mini_towers):
		mini_towers.call("set_marks", marks)


func clear_tower_marks() -> void:
	if mini_towers != null and is_instance_valid(mini_towers):
		mini_towers.call("clear")


func mini_tower_text() -> String:
	if mini_towers != null and is_instance_valid(mini_towers):
		return String(mini_towers.call("probe_text"))
	return "towers=0 tiles=0 badges=0 spawned=0"


func mini_tower_first() -> String:
	if mini_towers != null and is_instance_valid(mini_towers):
		return String(mini_towers.call("first_line"))
	return "key=none"


func set_build_aim(empty: Array, stack: Array, hover: int, preview: Dictionary = {}, empower: Array = []) -> void:
	if board != null and is_instance_valid(board):
		board.call("set_build_aim", empty, stack, hover, preview, empower)


func clear_build_aim() -> void:
	if board != null and is_instance_valid(board):
		board.call("clear_build_aim")


## CAMP_REFORGE_04：建筑拖动高亮（移动=绿 / 交换=蓝 / 合并=金 / 非法=红）。
func set_building_aim(from_tile: int, to_tile: int, op: String, valid: bool,
		star_after: int = 0, lose: bool = false) -> void:
	if board != null and is_instance_valid(board):
		board.call("set_building_aim", from_tile, to_tile, op, valid, star_after, lose)


func clear_building_aim() -> void:
	if board != null and is_instance_valid(board):
		board.call("clear_building_aim")


func building_aim_text() -> String:
	if board != null and is_instance_valid(board):
		return String(board.call("building_aim_report"))
	return "from=0 to=0 op=none valid=0"


## BATON_09A：统一建筑选择目标高亮（数据全部来自 Model CampaignSelectionTargets）。
func set_building_selection(data: Dictionary) -> void:
	if board != null and is_instance_valid(board):
		board.call("set_building_selection", data)


func clear_building_selection() -> void:
	if board != null and is_instance_valid(board):
		board.call("clear_building_selection")


func selection_marker_screen_pos(tile: int, overlap: bool) -> Vector2:
	if board == null or not is_instance_valid(board) or camera == null:
		return Vector2(-1.0, -1.0)
	var cam: Camera3D = camera.get("camera")
	if cam == null:
		return Vector2(-1.0, -1.0)
	var w: Vector3 = board.call("selection_marker_world_pos", tile, overlap)
	if w == Vector3.INF:
		return Vector2(-1.0, -1.0)
	return cam.unproject_position(w)


func building_selection_text() -> String:
	if board != null and is_instance_valid(board):
		return String(board.call("selection_ops_report"))
	return "sel=0 on=0 act_left=0 move=0 swap=0 merge=0 merge_warn=0 active=0 overlap=0 gold=0 dashed=0 arrows=0 converge=0 crosshair=0 warn_ring=0"


## CAMP_REFORGE_04：建筑行动标记探针（由建筑层在每次 rebuild 时量）。
func action_text() -> String:
	if buildings != null and is_instance_valid(buildings):
		return String(buildings.call("action_report"))
	return "ready=0 spent=0 extra=0"


## 探针：`aim=1 empty=18 stack=1 hover=8 neighbor=2 add=1+0`
func build_aim_text() -> String:
	return String(board.call("build_aim_report")) if board != null else "aim=0 empty=0 stack=0 hover=0 neighbor=0 add=0+0"


func set_hover_tile(tile: int) -> void:
	if board != null and is_instance_valid(board):
		board.call("set_hover_tile", tile)


## 点选格子的金色选择框（格子详情的视觉锚点；0 = 取消）。
func set_selected_tile(tile: int) -> void:
	if board != null and is_instance_valid(board):
		board.call("set_selected_tile", tile)


func push_board_events(events: Array) -> void:
	if buildings != null and is_instance_valid(buildings):
		buildings.call("push_board_events", events)


# ===========================================================================
# 探针
# ===========================================================================
func space_text() -> String:
	return String(buildings.call("measure_text")) if buildings != null else "n=0 space_ok=0"


## BATON_B：规划期建筑星徽探针（`badge2=2 badge3=1`）。
func star_badge_text() -> String:
	return String(buildings.call("star_badge_report")) if buildings != null else "badge2=0 badge3=0"


func terrain_text() -> String:
	return String(terrain.call("material_report")) if terrain != null else "shader=0 tex=0 atlas=0 matmap=0 contrast=0.00 detail=0.00"


func board_text() -> String:
	return String(board.call("look_report")) if board != null else "alpha=0 tone=0 dash=0/0 line_a=0 ok=0"


func aim_text() -> String:
	return String(board.call("aim_report")) if board != null else "tile=0 state=none ring=0"


func anim_text() -> String:
	return String(units.call("anim_report")) if units != null else "units=0 bone=0 drop=0 atk=0 jump=0 jumps=0"


## 按兵种 id 读运行时真值（KNIGHT_01 截图/自检：上场的是谁、有没有模型）。
func unit_kind_text(uid: String) -> String:
	return String(units.call("kind_report", uid)) if units != null else uid + " total=0 model=0 anim=0 state=- landed=0"


func tracer_text() -> String:
	return String(units.call("tracer_report")) if units != null else "live=0"


func tracer_min_y() -> float:
	return float(units.call("tracer_min_y")) if units != null else 999.0


func tracer_peak_y() -> float:
	return float(units.call("tracer_peak_y")) if units != null else -999.0


func model_instance_count() -> int:
	return int(units.call("model_instance_count")) if units != null else 0


# ===========================================================================
# 取景（唯一实现：18 格几何中心 + 安全区二分 + 与 HUD 零重叠验证）
# ===========================================================================
func planning_framing_probe(w: int, h: int, force: Dictionary, hud_rects: Array,
		hud_source: Object = null) -> Dictionary:
	var win := get_window()
	var old := win.size
	win.size = Vector2i(w, h)
	await get_tree().process_frame
	await get_tree().process_frame
	# BATON_B：HUD 矩形必须在**新分辨率生效后**再取一次。调用方传进来的那份是旧布局
	#（1600×720 时逻辑视口是 2400×1080，手牌高度和 1920 完全不同），拿旧值验重叠会假红。
	var rects := hud_rects
	if hud_source != null and is_instance_valid(hud_source) and hud_source.has_method("_hud_rects"):
		rects = hud_source.call("_hud_rects")
	if camera == null:
		return {"ok": false, "error": "no_camera"}
	# BATON_F_FIX：机位要按"顶栏底边"重解一次 —— 顶栏高度是数据/场景决定的，
	# 不在检查里写死；这里把真实 HUD 的顶栏底边（NDC）先推给机位再开量。
	var hud_top := -1.0
	var hud_top_px := -1.0
	if hud_source != null and is_instance_valid(hud_source):
		if hud_source.has_method("_hud_top_ndc"):
			hud_top = float(hud_source.call("_hud_top_ndc"))
		if hud_source.has_method("_hud_top_bar_bottom"):
			hud_top_px = float(hud_source.call("_hud_top_bar_bottom"))
	if hud_top > -1.0:
		camera.call("set_hud_top_ndc", hud_top)
	if force.is_empty():
		camera.call("apply_phase", "planning", true)
	else:
		camera.call("stop_follow")
		if force.has("raw_dist"):
			camera.call("set_distance_raw", float(force.get("raw_dist", 130.0)))
		else:
			camera.call("set_distance", float(force.get("dist", 30.0)))
		camera.call("set_focus_world", float(force.get("x", -66.25)), float(force.get("z", 0.0)))
	camera.call("snap")
	var report := framing_measure(rects, hud_top_px)
	report["w"] = w
	report["h"] = h
	win.size = old
	await get_tree().process_frame
	return report


## BATON_F_FIX：把"顶栏底边"推给机位（NDC）。变了才重解规划机位（10Hz 刷新里基本是空操作）。
## 这是"最上一行建筑顶部与顶栏之间留 28~40px"的唯一驱动口。
func sync_hud_top_ndc(v: float) -> bool:
	if camera == null:
		return false
	if not bool(camera.call("set_hud_top_ndc", v)):
		return false
	camera.call("apply_phase", "planning", true)
	camera.call("snap")
	return true


## 反向验错专用：临时改"塔尖↔顶栏"的呼吸像素并重解机位（自检证明断言可被打红）。
## 正式玩法只从 `planning.json › board.framing.roof_clear_px` 取值，入口碰不到这里。
func set_roof_clear_px(v: float) -> void:
	if camera == null:
		return
	camera.call("set_roof_clear_px", v)
	camera.call("apply_phase", "planning", true)
	camera.call("snap")


## 当前呼吸像素读数（自检读它，不在检查里重写）。
func roof_clear_px() -> float:
	return float(camera.call("roof_clear_px")) if camera != null else -1.0


## 量一次（不改窗口、不动机位）：`planning_probe` 与 `planning_framing_probe` 共用。
## `hud_top_px` = 顶栏底边像素（<0 = 未知）；给了就顺带量出"塔尖 ↔ 顶栏底边"的净空。
func framing_measure(hud_rects: Array, hud_top_px: float = -1.0) -> Dictionary:
	if camera == null or not is_instance_valid(camera):
		return {"ok": false, "error": "no_camera"}
	var vp := get_viewport().get_visible_rect().size
	var cam: Camera3D = camera.get("camera")
	var zone: Dictionary = camera.call("planning_safe_zone")
	var zx := float(zone.get("x", 0.88))
	var zt := float(zone.get("top", 0.72))
	var zb := float(zone.get("bottom", -0.36))
	var top_h := float(camera.call("planning_top_probe_h"))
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
	var corners_ok := corners_on_ground(cam, vp)
	var ratio_w := (ndc_max.x - ndc_min.x) * 0.5
	var ratio_h := (ndc_max.y - ndc_min.y) * 0.5
	var sym_x := absf(ndc_min.x + ndc_max.x)
	var safe_h := (zt - zb) * 0.5
	var fill_x := ratio_w / maxf(zx, 1e-4)
	var fill_y := ratio_h / maxf(safe_h, 1e-4)
	# BATON_F_FIX：最上一行建筑**塔尖**投影到屏幕的像素 y（越小越靠上）。
	var roof_top_px := (1.0 - roof_ndc_max) * 0.5 * vp.y
	var roof_clear_px := roof_top_px - hud_top_px if hud_top_px >= 0.0 else -1.0
	return {
		"ok": tiles == _expected_tiles and bad_corner == 0 and bad_zone == 0 and bad_overlap == 0 and bad_aim == 0 and corners_ok,
		"vp": vp,
		"tiles": tiles,
		"expected_tiles": _expected_tiles,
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
		"roof_top_px": roof_top_px,
		"roof_clear_px": roof_clear_px,
		"hud_top_px": hud_top_px,
		"corners_on_ground": corners_ok,
		"framing": camera.call("framing_report"),
	}


func corners_on_ground(cam: Camera3D, vp: Vector2) -> bool:
	var size_d: Dictionary = _shell.get("size", {})
	var hx := float(size_d.get("x", 400.0)) * 0.5
	var hz := float(size_d.get("z", 200.0)) * 0.5
	for p in [Vector2(0, 0), Vector2(vp.x, 0), Vector2(0, vp.y), Vector2(vp.x, vp.y)]:
		var g := ground_at_screen(p)
		if absf(g.x) > hx or absf(g.z) > hz:
			return false
	return true


func apply_shot_camera(spec: Dictionary) -> void:
	if camera == null:
		return
	camera.call("stop_follow")
	if bool(spec.get("wide", false)):
		camera.call("frame_wide", playfield_rect())
	if spec.has("pitch"):
		camera.call("set_pitch_deg", float(spec["pitch"]))
	var fx := float(_arena.get("player_zone_x", -32.0))
	var fz := 0.0
	if spec.has("focus_tile"):
		var row := _tile_of(int(spec["focus_tile"]))
		fx = float(row.get("x", fx))
		fz = float(row.get("z", fz))
	elif spec.has("focus"):
		var arr: Array = spec["focus"]
		if arr.size() >= 2:
			fx = float(arr[0])
			fz = float(arr[1])
	if spec.has("dist"):
		camera.call("set_distance", float(spec["dist"]))
	camera.call("set_focus_world", fx, fz)
	camera.call("snap")


func playfield_rect() -> Rect2:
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
