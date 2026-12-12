extends Node3D
## 职责：**独立的中立战斗场景**（2026-11-28 第 1 棒）—— 紧凑沙石演武台 + 单兵层 + 战斗镜头。
## 属于：Screens/battle（表现层；由 战役战场.gd 在开战时实例化）
##
## 与规划棋盘场景彻底分家：
##   · 这里是**另一张地图**（灰褐石台 + 石栏 + 战旗），不是把规划镜头挪过去；
##   · 作战区 Y = 0 绝对平整、四周无虚空；场地按 `levels.json` 的 battlefield 收紧；
##   · 只画单兵，不画棋盘/建筑，也不跑规则（规则全在 Model）。

const ENV_PATH := "res://Screens/world/battle/" + "\u6218\u5f79\u73af\u5883.gd"
const TERRAIN_PATH := "res://Screens/world/battle/" + "\u6218\u6597\u5730\u5f62.gd"
const CAMERA_PATH := "res://Screens/world/battle/" + "\u6218\u6597\u955c\u5934.gd"
const UNIT_LAYER_PATH := "res://Screens/world/units/" + "\u5355\u5175\u5c42.gd"

## 台面相对"演出矩形"外扩（米）：镜头夹在演出矩形里，台面再大一圈，任何机位都不露边。
const PLATEAU_PAD := 12.0
## 演出矩形相对部署线外扩（米）：给两翼战旗/侧移留空间。
const STAGE_PAD := 9.0
## 战斗镜头能看到的纵深外扩（米）。
const CAMERA_PAD_Z := 4.0

var terrain: Node3D = null
var units: Node3D = null
var camera: Node3D = null

var _arena: Dictionary = {}
var _map: Dictionary = {}
var _battlefield: Dictionary = {}
var _shell_size := Vector2(400.0, 200.0)
var _origin := Vector2(-200.0, 0.0)
var _r1 := 0.0
var _battle_rect := Rect2()
var _stage_rect := Rect2()


func build(ctx: Dictionary) -> void:
	_arena = ctx.get("arena", {})
	_map = ctx.get("battle_map", {})
	_battlefield = ctx.get("battlefield", {})
	_r1 = float(ctx.get("r1", 0.0))
	var size: Dictionary = ctx.get("shell_size", {})
	_shell_size = Vector2(float(size.get("x", 400.0)), float(size.get("z", 200.0)))
	_origin = Vector2(-_shell_size.x * 0.5, 0.0)
	_compute_rects()

	var env: RefCounted = (load(ENV_PATH) as Script).new()
	env.call("build", self, _map.get("look", {}))

	terrain = Node3D.new()
	terrain.name = "BattleTerrain"
	terrain.set_script(load(TERRAIN_PATH) as Script)
	add_child(terrain)
	terrain.call("build", _stage_rect, _map)

	units = Node3D.new()
	units.name = "UnitLayer"
	units.set_script(load(UNIT_LAYER_PATH) as Script)
	add_child(units)
	units.call("configure", ctx.get("unit_defs", {}))
	units.call("set_ground", Callable(terrain, "height_at"))
	units.call("set_arena", _arena)
	units.call("set_display_mode", false)

	camera = Node3D.new()
	camera.name = "Camera"
	camera.set_script(load(CAMERA_PATH) as Script)
	add_child(camera)
	# 中点必须在 **lane 空间** 先平均再换世界米：
	# 先换米再平均会把原点偏移也平均一次（-200 变成 -100），镜头会跑到 92m 外。
	var mid_lane := (float(_battlefield.get("deploy_player", 12000.0))
		+ float(_battlefield.get("deploy_enemy", 13600.0))) * 0.5
	var mid_x := _lane_to_world(mid_lane)
	camera.call("setup", _battle_rect, Vector3(mid_x, 0.0, 0.0))


## 世界 X = 原点 + lane × R1（与 Model 的 LaneToWorld 同一口径；R1 由场景协调器从桥传进来）。
func _lane_to_world(lane_x: float) -> float:
	return _origin.x + lane_x * _r1


func _compute_rects() -> void:
	var dp := _lane_to_world(float(_battlefield.get("deploy_player", 12000.0)))
	var de := _lane_to_world(float(_battlefield.get("deploy_enemy", 13600.0)))
	var width_m := float(_battlefield.get("width", 4000.0)) * _r1
	var x0 := minf(dp, de) - STAGE_PAD
	var x1 := maxf(dp, de) + STAGE_PAD
	var z0 := -width_m * 0.5 - CAMERA_PAD_Z
	var z1 := width_m * 0.5 + CAMERA_PAD_Z
	_stage_rect = Rect2(Vector2(x0 - PLATEAU_PAD, z0 - PLATEAU_PAD),
		Vector2((x1 - x0) + PLATEAU_PAD * 2.0, (z1 - z0) + PLATEAU_PAD * 2.0))
	_battle_rect = Rect2(Vector2(x0, z0), Vector2(x1 - x0, z1 - z0))


func refresh(view: Dictionary, selected: Array, status_meta: Dictionary = {}) -> void:
	if units != null and is_instance_valid(units):
		units.call("update_view", view, selected, Vector3.ZERO, false, status_meta)


## BATON_B / BATON_F_FIX2：战前 3 秒倒计时内，2★/3★ 单位整军齐闪（1★ 不闪）。
## **调用门禁**：必须等 `all_units_landed()` 为 true 后才能调（双方最后一名入场单位落地）。
func flash_starred_units(stagger: float = -1.0) -> int:
	if units == null or not is_instance_valid(units) or not units.has_method("flash_starred_units"):
		return 0
	return int(units.call("flash_starred_units", stagger))


## BATON_F_FIX2：本场入场空降是否全部落地（`all_units_landed`）。
func all_units_landed() -> bool:
	if units == null or not is_instance_valid(units) or not units.has_method("all_units_landed"):
		return true
	return bool(units.call("all_units_landed"))


## BATON_F_FIX2：还在半空/排队落地的单位数（0 = 全员落地）。
func pending_drop_count() -> int:
	if units == null or not is_instance_valid(units) or not units.has_method("pending_drop_count"):
		return 0
	return int(units.call("pending_drop_count"))


## 探针：`badge2=3 badge3=1 flash=4`。
func star_probe() -> String:
	return String(units.call("star_probe")) if units != null and is_instance_valid(units) else "badge2=0 badge3=0 flash=0"


## 伤害跳字：Model 每帧排空的事件队列原样转给单兵层（颜色由 feedback 决定）。
func push_hits(events: Array) -> void:
	if units != null and is_instance_valid(units):
		units.call("push_hits", events)


# ===========================================================================
# BATON_11：结算过渡（幸存者原地化光团 / 塔原地矗立，严禁死亡动画）
# ===========================================================================
func hold_on_settle() -> void:
	if units != null and is_instance_valid(units):
		units.call("hold_on_settle")


func begin_settle_morph(side: int, gold: bool, duration: float = -1.0) -> int:
	if units == null or not is_instance_valid(units):
		return 0
	return int(units.call("begin_settle_morph", side, gold, duration))


## 结算收尾统一清场：把 `hold_on_settle` 保留下来的模型/光团一起淡出。
##
## 2026-12-06 BATON_1：`战役战场.gd` 三处 `_battle_scene.call("end_settle_hold", fade)`
## 一直没有对应实现 —— 收尾时必报 `Invalid call. Nonexistent function 'end_settle_hold'`，
## 冻结状态也释放不掉（下一轮开战前残留光团）。这里补上转发层。
## 幂等：单兵层内部用 `settle_cleared` 去重，重复调用不崩、不叠 Tween。
func end_settle_hold(fade_sec: float = -1.0) -> void:
	if units == null or not is_instance_valid(units):
		return
	if not units.has_method("end_settle_hold"):
		return
	units.call("end_settle_hold", fade_sec)


# ===========================================================================
# BATON_2：5 段式结算 —— 幸存者名册 / 升空 / 化光收缩 / 升空后投影点 / 聚光色
#   全部转发给单兵层；防御塔的排除规则在单兵层里（is_tower / pop_weight 0）。
# ===========================================================================
func settle_survivors(side: int) -> Array:
	if units == null or not is_instance_valid(units) or not units.has_method("settle_survivors"):
		return []
	var out: Variant = units.call("settle_survivors", side)
	return out if out is Array else []


func begin_settle_ascend(uids: Array, height: float, dur: float, stagger: float) -> int:
	if units == null or not is_instance_valid(units) or not units.has_method("begin_settle_ascend"):
		return 0
	return int(units.call("begin_settle_ascend", uids, height, dur, stagger))


func begin_settle_shrink(uids: Array, dur: float = -1.0) -> int:
	if units == null or not is_instance_valid(units) or not units.has_method("begin_settle_shrink"):
		return 0
	return int(units.call("begin_settle_shrink", uids, dur))


func settle_ascend_points(uids: Array) -> Array:
	if units == null or not is_instance_valid(units) or not units.has_method("settle_ascend_points"):
		return []
	var out: Variant = units.call("settle_ascend_points", uids)
	return out if out is Array else []


func set_settle_color(side: int, color: Color) -> void:
	if units == null or not is_instance_valid(units) or not units.has_method("set_settle_color"):
		return
	units.call("set_settle_color", side, color)


func settle_morph_text() -> String:
	return String(units.call("settle_report")) if units != null else "morphing=0 held=0 towers=0 deaths_since=0"


func debug_pause_morph() -> void:
	if units != null and is_instance_valid(units):
		units.call("debug_pause_morph")


func debug_resume_morph() -> void:
	if units != null and is_instance_valid(units):
		units.call("debug_resume_morph")


func debug_step_morph(sec: float) -> void:
	if units != null and is_instance_valid(units):
		units.call("debug_step_morph", sec)


func set_time_paused(_paused: bool) -> void:
	# 站位保留：倒计时/结算期由 Model 冻结，场景不自己停动画（表现层仍要播待机）。
	pass


# ===========================================================================
# 屏幕 → 世界（战斗地面恒 Y=0；点选单位/截图都要用）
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
	return Vector3(p.x, 0.0, p.z)


# ===========================================================================
# 镜头 / 截图
# ===========================================================================
func follow_friend_centroid(view: Dictionary) -> void:
	var sum := Vector3.ZERO
	var n := 0
	for s in view.get("units", []):
		var sq: Dictionary = s
		if int(sq.get("side", 0)) != 0:
			continue
		sum += Vector3(float(sq.get("x", 0.0)), 0.0, float(sq.get("z", 0.0)))
		n += 1
	if n == 0:
		camera.call("stop_follow")
		return
	var c := sum / float(n)
	camera.call("follow_world", c.x, c.z)


func battle_centroid(view: Dictionary) -> Vector3:
	var hot := Vector3.ZERO
	var hot_n := 0
	var all := Vector3.ZERO
	var all_n := 0
	for s in view.get("units", []):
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
	return Vector3(_battle_rect.get_center().x, 0.0, 0.0)


func apply_shot_camera(spec: Dictionary, view: Dictionary) -> void:
	if camera == null:
		return
	camera.call("apply_shot", spec, battle_centroid(view))
func camera_report() -> Dictionary:
	return camera.call("framing_report") if camera != null else {}


func battle_rect() -> Rect2:
	return _battle_rect


func stage_rect() -> Rect2:
	return _stage_rect


# ===========================================================================
# 屏幕坐标（截图配方用）
# ===========================================================================
func screen_pos_of_friend_unit(view: Dictionary) -> Vector2:
	return _screen_pos_of_side(view, 0)


func screen_pos_of_enemy(view: Dictionary) -> Vector2:
	var cam: Camera3D = camera.get("camera")
	if cam == null:
		return Vector2(-1.0, -1.0)
	var vp := get_viewport().get_visible_rect().size
	var center := vp * 0.5
	var best := Vector2(-1.0, -1.0)
	var best_d := 1e12
	for s in view.get("units", []):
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


func _screen_pos_of_side(view: Dictionary, side: int) -> Vector2:
	var cam: Camera3D = camera.get("camera")
	if cam == null:
		return Vector2(-1.0, -1.0)
	var vp := get_viewport().get_visible_rect().size
	var center := vp * 0.5
	var best := Vector2(-1.0, -1.0)
	var best_d := 1e12
	var fallback := Vector2(-1.0, -1.0)
	for s in view.get("units", []):
		var sq: Dictionary = s
		if int(sq.get("side", 1)) != side:
			continue
		if float(sq.get("hp", 0.0)) <= 0.0:
			continue
		var p := Vector3(float(sq.get("x", 0.0)), 0.0, float(sq.get("z", 0.0)))
		var sp := cam.unproject_position(p + Vector3(0.0, 0.7, 0.0))
		if fallback.x < 0.0:
			fallback = sp
		# 只挑真的落在画面里的（截图的相机可能刚跟上，队尾还在画外）
		if sp.x < 12.0 or sp.y < 12.0 or sp.x > vp.x - 12.0 or sp.y > vp.y - 12.0:
			continue
		var d := sp.distance_squared_to(center)
		if d < best_d:
			best_d = d
			best = sp
	return best if best.x >= 0.0 else fallback


# ===========================================================================
# 探针
# ===========================================================================
func anim_text() -> String:
	return String(units.call("anim_report")) if units != null else "units=0 bone=0 drop=0 atk=0 jump=0 jumps=0"


func tracer_text() -> String:
	return String(units.call("tracer_report")) if units != null else "live=0"


## 塔的实际渲染倍率（截图/自检读运行时真值，不读数据推算）。
func tower_text() -> String:
	return String(units.call("tower_report")) if units != null else "scale=0 base=0 model_scale=0"


func tracer_min_y() -> float:
	return float(units.call("tracer_min_y")) if units != null else 999.0


func tracer_peak_y() -> float:
	return float(units.call("tracer_peak_y")) if units != null else -999.0


func model_instance_count() -> int:
	return int(units.call("model_instance_count")) if units != null else 0


func terrain_text() -> String:
	return String(terrain.call("probe")) if terrain != null else "flat=0"
