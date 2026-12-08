extends Node3D
## 职责：**独立战斗地图的镜头**（2026-11-28 第 1 棒）—— 在一张紧凑演武场内
##       平滑跟随交战质心、夹取不出版图、支持截图脚本的固定机位。
## 属于：Screens/world/battle（表现层）
##
## 与规划镜头（战役镜头.gd）分家的原因：
##   · 规划镜头解的是"20 格贴满安全区"的固定构图，还带主堡/黄金区分支；
##   · 战斗镜头只需要"装下这块 60m 演武场 + 跟随打成一团的人"，逻辑少一半，
##     而且两张地图的尺寸/中心完全不同 —— 硬塞进一个脚本只会到处 if(phase)。

const PITCH_DEG := 42.0
const FOV := 45.0
const DIST_MIN := 9.0
const DIST_MAX := 160.0
const LERP_RATE := 5.0
const MARGIN_X := 0.94
const MARGIN_TOP := 0.82
const MARGIN_BOTTOM := -0.82
const FOLLOW_IDLE := 1.2

var camera: Camera3D = null

var _rect := Rect2()
var _focus := Vector3.ZERO
var _want_focus := Vector3.ZERO
var _dist := 40.0
var _want_dist := 40.0
var _fit := 40.0
var _yaw := 0.0
var _pitch := PITCH_DEG
var _follow := Vector3.ZERO
var _has_follow := false
var _idle := 99.0
var _ready_done := false


func _ready() -> void:
	if camera == null:
		camera = Camera3D.new()
		camera.name = "BattleCamera"
		add_child(camera)
	camera.fov = FOV
	camera.near = 0.3
	camera.far = 500.0
	camera.current = true


## rect = 演武场可玩矩形（世界 XZ）；center = 交战中心（世界 XZ）。
func setup(rect: Rect2, center: Vector3) -> void:
	if camera == null:
		_ready()
	_rect = rect
	_ready_done = true
	_fit = _fit_distance(rect)
	# 默认机位比"装下整块演武场"更近一档：玩家一进战场就看得到人，
	# 想看全景再滚轮拉远（上限仍是 _fit）。
	_dist = _fit * 0.72
	_want_dist = _dist
	_focus = center
	_want_focus = center
	_apply()


func apply_shot(spec: Dictionary, battle_centroid: Vector3) -> void:
	stop_follow()
	if bool(spec.get("wide", false)):
		_want_dist = _fit
	var fx := battle_centroid.x
	var fz := battle_centroid.z
	if spec.has("focus_battle"):
		fx = battle_centroid.x
		fz = battle_centroid.z
	elif spec.has("focus"):
		var arr: Array = spec["focus"]
		if arr.size() >= 2:
			fx = float(arr[0])
			fz = float(arr[1])
	if spec.has("dist"):
		_want_dist = clampf(float(spec["dist"]), DIST_MIN, DIST_MAX)
	if spec.has("pitch"):
		_pitch = clampf(float(spec["pitch"]), 8.0, 82.0)
	if spec.has("yaw"):
		_yaw = deg_to_rad(float(spec["yaw"]))
	_want_focus = _clamp_focus(Vector3(fx, 0.0, fz))
	snap()


func _fit_distance(rect: Rect2) -> float:
	if rect.size.x <= 0.1 or rect.size.y <= 0.1:
		return 40.0
	var center := Vector3(rect.position.x + rect.size.x * 0.5, 0.0,
		rect.position.y + rect.size.y * 0.5)
	var hw := rect.size.x * 0.5
	var hd := rect.size.y * 0.5
	var probes: Array[Vector3] = []
	for dx in [-1.0, 0.0, 1.0]:
		for dz in [-1.0, 0.0, 1.0]:
			if dx == 0.0 and dz == 0.0:
				continue
			probes.append(Vector3(center.x + hw * dx, 0.0, center.z + hd * dz))
	var lo := DIST_MIN
	var hi := DIST_MAX
	for _i in 24:
		var mid := (lo + hi) * 0.5
		if _fits(center, probes, mid):
			hi = mid
		else:
			lo = mid
	return clampf(hi, DIST_MIN, DIST_MAX)


func _fits(focus: Vector3, probes: Array[Vector3], dist: float) -> bool:
	_place(focus, dist)
	var vp := get_viewport()
	if vp == null or camera == null:
		return true
	var vs := vp.get_visible_rect().size
	if vs.x <= 1.0 or vs.y <= 1.0:
		return true
	for p in probes:
		var sp := camera.unproject_position(p)
		var nx := sp.x / vs.x * 2.0 - 1.0
		var ny := 1.0 - sp.y / vs.y * 2.0
		if absf(nx) > MARGIN_X or ny > MARGIN_TOP or ny < MARGIN_BOTTOM:
			return false
	return true


func _place(center: Vector3, dist: float) -> void:
	var pitch := deg_to_rad(_pitch)
	camera.global_position = center + Vector3(sin(_yaw) * cos(pitch), sin(pitch), cos(_yaw) * cos(pitch)) * dist
	camera.look_at(center, Vector3.UP)


func _apply() -> void:
	_place(_focus, _dist)


func _process(delta: float) -> void:
	if not _ready_done or camera == null:
		return
	_idle += delta
	if _has_follow and _idle >= FOLLOW_IDLE:
		_want_focus = _clamp_focus(Vector3(_follow.x, 0.0, _follow.z))
	_focus = _focus.lerp(_want_focus, 1.0 - exp(-LERP_RATE * delta))
	_dist = lerpf(_dist, _want_dist, 1.0 - exp(-LERP_RATE * delta))
	_apply()


func follow_world(x: float, z: float) -> void:
	_follow = Vector3(x, 0.0, z)
	_has_follow = true


func stop_follow() -> void:
	_has_follow = false
	# 手动机位/截图机位要立刻生效：不把闲置计时留着，否则下一帧就又被跟随拉走
	_idle = 0.0


func zoom_by(factor: float) -> void:
	_idle = 0.0
	_want_dist = clampf(_want_dist * factor, DIST_MIN, maxf(_fit * 1.15, DIST_MIN + 1.0))


func set_distance(d: float) -> void:
	_want_dist = clampf(d, DIST_MIN, DIST_MAX)
	_dist = _want_dist


func set_focus_world(x: float, z: float) -> void:
	_idle = 0.0
	_want_focus = _clamp_focus(Vector3(x, 0.0, z))


func snap() -> void:
	_focus = _want_focus
	_dist = _want_dist
	_apply()


func _clamp_focus(p: Vector3) -> Vector3:
	if _rect.size.x <= 0.0 or _rect.size.y <= 0.0:
		return p
	var inset := 2.0
	return Vector3(
		clampf(p.x, _rect.position.x + inset, _rect.end.x - inset),
		0.0,
		clampf(p.z, _rect.position.y + inset, _rect.end.y - inset))


func framing_report() -> Dictionary:
	return {
		"dist": _want_dist,
		"focus_x": _want_focus.x,
		"focus_z": _want_focus.z,
		"pitch": _pitch,
		"fov": FOV,
		"fit": _fit,
	}


func battle_rect() -> Rect2:
	return _rect
