extends Node3D
## 职责：**独立战斗地图的镜头**（2026-11-28 第 1 棒；2026-12-12 Baton G-2 重定机位）——
##       在 42° 俯角 / FOV 45° 的微缩舞台基调下，按**阵型包络框**定死默认距离，
##       平滑跟随交战质心，夹取不出版图，支持截图脚本的固定机位。
## 属于：Screens/world/battle（表现层）
##
## 为什么不再"装下整块战场"（G-2 的核心修正）：
##   · 旧实现把 42m × 68m 的整块演武台塞进一屏 → `_fit` ≈ 92m，默认再乘 0.72 ≈ 66m，
##     1.744m 高的标准步兵只有 **50~60px**，战场上挤成中间一小条蚂蚁；
##   · 真正需要"一眼看全"的是**双方折排的阵型包络框**（部署线间距 × 每排 10 兵 / 5 塔），
##     不是那块没人站的空地 —— 于是默认距离按包络框二分求解，实测落到 85~110px；
##   · 右侧 18%~20% 是敌人头像/气泡栏：取景盒**左右不对称**（left -0.90 / right 0.62），
##     包络框自动往左让位，战斗内容永远不会钻到面板底下；
##   · 相机距离 / 焦点偏移 / 安全盒全部来自 `battle.json › map.camera`（P0-8 观感旋钮）。

## 42° 俯角与 FOV 45°：微缩舞台视角基调，禁止随手改（改要改 battle.json 并重新量）。
## 2026-12-13 BATON_H1：标准机位额外读 juice_config.json 的 battle_framing 段
## （轻退倍率 / 塔顶探针高度 / 5% 安全边距），全部是观感旋钮。
const Juice := preload("res://Screens/world/art/juice_config.gd")
const PITCH_DEG := 42.0
const FOV := 45.0
const DIST_MIN := 9.0
const DIST_MAX := 46.0
const LERP_RATE := 4.5
## 自动跟随的闲置门限（秒）：玩家手动摆机位后 1.2s 内不抢镜头。
const FOLLOW_IDLE := 1.2
## 安全盒默认值：右侧 18%~19% 让给敌人栏（左右不对称是本项目的构图铁律）。
const SAFE_DEFAULT := {
	"left": -0.94, "right": 0.64, "top": 0.86, "bottom": -0.86,
}
## 单位像素高度目标带（1920×1080）：默认距离被硬夹在这一带里 —— 制作人的量体标准。
const UNIT_PX_MIN := 85.0
const UNIT_PX_MAX := 110.0
## 标准步兵世界高度（米）：单位像素高度的分母。真值来自 units.json 的 GLB，
## 由 `中立战斗场景.gd` 在 build 时量一次传进来；这里是兜底。
const UNIT_HEIGHT_FALLBACK := 1.744
## 2026-12-13 BATON_H1：战前巡礼 4 段的状态机刻度。
const INTRO_IDLE := 0
const INTRO_PLAYER := 1
const INTRO_PAN_ENEMY := 2
const INTRO_ENEMY := 3
const INTRO_PAN_BACK := 4
const INTRO_BATTLE := 5
const INTRO_DONE := 6

## 战前巡礼：敌方落到一半时通知场景放行敌方空降。
signal intro_enemy_drop
## 战前巡礼每进入一个新段（1 我方落位 / 2 拖向敌方 / 3 拉回我方 / 4 开战回位）。
signal intro_step(step: int)
signal intro_done

var camera: Camera3D = null

## 整块战场矩形（跟随夹取 / wide 取景 / 反着验错）。
var _rect := Rect2()
## 阵型包络框（默认机位必须装下它）。
var _envelope := Rect2()
var _focus := Vector3.ZERO
var _want_focus := Vector3.ZERO
var _dist := 40.0
var _want_dist := 40.0
## 整块战场装下距离（wide 上限）。
var _fit := 40.0
## 包络框装下距离（默认机位）。
var _env_fit := 40.0
var _yaw := 0.0
var _pitch := PITCH_DEG
var _fov := FOV
var _follow := Vector3.ZERO
var _has_follow := false
var _idle := 99.0
var _ready_done := false
var _safe: Dictionary = SAFE_DEFAULT.duplicate()
var _dist_max := DIST_MAX
var _focus_shift := 0.0
var _unit_h := UNIT_HEIGHT_FALLBACK
var _px_min := UNIT_PX_MIN
var _px_max := UNIT_PX_MAX
## 标准机位（几何解 × dist_scale，供巡礼结束后回位 / 截图与自检读）。
var _std_focus := Vector3.ZERO
var _std_dist := 40.0
## 2026-12-13 BATON_H1：塔顶探针（世界坐标，y = 塔顶高度）。
var _tower_probes: Array[Vector3] = []
## 真实实体站位（世界 XZ，y=0）：有它时取景按**点云**求距离，较早先的"矩形四角"更贴脸。
var _frame_points: Array[Vector3] = []
## 塔顶安全边距（占屏比；0.05 = 每边留 5%）。
var _tower_margin := 0.05
## 战前巡礼运行时。
var _intro_stage := INTRO_IDLE
var _intro_t := 0.0
var _intro_speed := 1.0
var _intro_player := Vector3.ZERO
var _intro_enemy := Vector3.ZERO
var _intro_from := Vector3.ZERO
var _intro_to := Vector3.ZERO
var _intro_from_dist := 40.0
var _intro_to_dist := 40.0
var _intro_hold_player := 0.70
var _intro_pan_enemy := 0.55
var _intro_hold_enemy := 0.70
var _intro_pan_back := 0.55
var _intro_battle := 0.45
var _intro_zoom := 0.84
var _intro_ease := 3.0
var _intro_grace := 0.12
var _intro_clock := 0.0
var _intro_z := 0.0
## 敌方空降在"移镜进度"的哪一拍放行（0.68 = 镜头快到位时砸下，到位即落地）。
var _intro_drop_ratio := 0.68
var _intro_dropped := false
var _intro_wait_signaled := false


func _ready() -> void:
	if camera == null:
		camera = Camera3D.new()
		camera.name = "BattleCamera"
		add_child(camera)
	camera.fov = _fov
	camera.near = 0.3
	camera.far = 620.0
	camera.current = true


## rect = 整块战场（世界 XZ）；envelope = 阵型包络框；center = 交战中心（世界 XZ）；
## cfg = battle.json › map.camera（可空，空则用本文件的规则默认）。
func setup(rect: Rect2, envelope: Rect2, center: Vector3, cfg: Dictionary = {},
		unit_height: float = UNIT_HEIGHT_FALLBACK) -> void:
	if camera == null:
		_ready()
	_rect = rect
	if envelope.size.x > 0.1 and envelope.size.y > 0.1:
		_envelope = envelope
	else:
		_envelope = rect
	_unit_h = unit_height if unit_height > 0.05 else UNIT_HEIGHT_FALLBACK
	_apply_config(cfg)
	_ready_done = true
	_intro_z = center.z
	_tower_margin = Juice.battle_framing_tower_safe_margin()
	_fit = _solve(_rect, [])["dist"]
	_recompute_standard()
	_dist = _std_dist
	_want_dist = _dist
	_focus = _std_focus
	_want_focus = _focus
	_apply()


## 2026-12-13 BATON_H1：真正的标准机位求解。
##   ① 包络框（**已含后排防御塔纵深**）必须完整落进安全盒；
##   ② 塔顶探针必须距屏幕四边 ≥ tower_safe_margin（默认 5%）且不钻右侧敌人栏；
##   ③ 满足①②后再轻退 `dist_scale`（1.05~1.08）—— 任务单的"仅轻微后退"。
## 像素带只作为**近界**（不许贴脸），不再把"装下塔群"的距离压回去。
func _recompute_standard() -> void:
	if not _frame_points.is_empty():
		_env_fit = _solve_points(_frame_points, _tower_probes)["dist"]
	else:
		_env_fit = _solve(_envelope, _tower_probes)["dist"]
	var banded := clampf(_env_fit, _dist_for_px(_px_max), _dist_for_px(_px_min))
	var d := maxf(_env_fit, banded) * Juice.battle_framing_dist_scale()
	_std_dist = clampf(d, DIST_MIN, _dist_max)
	var solved := _solve_points(_frame_points, _tower_probes) if not _frame_points.is_empty() \
		else _solve(_envelope, _tower_probes)
	_std_focus = Vector3(solved["focus_x"] + _focus_shift, 0.0, _intro_z)


## 点云取景：二分距离 + 二分横向焦点，要求每个真实实体都在安全盒里
## （塔顶探针再额外满足 5% 边距）。比"矩形四角"更贴合真实阵型，不会为整块空地白拉远。
func _solve_points(points: Array, probes: Array = []) -> Dictionary:
	if points.is_empty():
		return _solve(_envelope, probes)
	var lo := DIST_MIN
	var hi := _dist_max
	var best := {"dist": hi, "focus_x": 0.0, "ok": false}
	var min_x := 1e9
	var max_x := -1e9
	var min_z := 1e9
	var max_z := -1e9
	for raw in points:
		var p: Vector3 = raw
		min_x = minf(min_x, p.x)
		max_x = maxf(max_x, p.x)
		min_z = minf(min_z, p.z)
		max_z = maxf(max_z, p.z)
	var cz := (min_z + max_z) * 0.5
	for _i in 28:
		var mid := (lo + hi) * 0.5
		var fx := _center_fx_points(points, mid, cz, probes)
		if _fits_points(points, probes, mid, fx, cz):
			hi = mid
			best = {"dist": mid, "focus_x": fx, "ok": true}
		else:
			lo = mid
	return best


## 横向焦点：让点云 + 塔顶探针的 NDC 横向极值相对安全盒中点对称。
## 塔顶比地面点更靠近相机（俯角越小差得越多），必须一起参与居中，
## 否则"地面居中、塔顶偏出左边界"，机位会被迫多退 10%+。
func _center_fx_points(points: Array, dist: float, cz: float, probes: Array = []) -> float:
	var mid_ndc := (float(_safe["left"]) + float(_safe["right"])) * 0.5
	var lo := 1e9
	var hi := -1e9
	for raw in points:
		var p: Vector3 = raw
		lo = minf(lo, p.x)
		hi = maxf(hi, p.x)
	for rawp in probes:
		var pp: Vector3 = rawp
		lo = minf(lo, pp.x)
		hi = maxf(hi, pp.x)
	lo -= 60.0
	hi += 60.0
	for _i in 22:
		var fx := (lo + hi) * 0.5
		_place(Vector3(fx, 0.0, cz), dist)
		var mn := 1e9
		var mx := -1e9
		if camera != null:
			var vp := get_viewport()
			var vs := vp.get_visible_rect().size if vp != null else Vector2(1920, 1080)
			for raw2 in points:
				var p2: Vector3 = raw2
				var sp := camera.unproject_position(p2)
				var nx := sp.x / vs.x * 2.0 - 1.0
				mn = minf(mn, nx)
				mx = maxf(mx, nx)
			for rawp2 in probes:
				var pp2: Vector3 = rawp2
				var sp2 := camera.unproject_position(pp2)
				var nx2 := sp2.x / vs.x * 2.0 - 1.0
				mn = minf(mn, nx2)
				mx = maxf(mx, nx2)
		if mn > mx:
			return fx
		var centre := (mn + mx) * 0.5
		if centre > mid_ndc:
			lo = fx
		else:
			hi = fx
	return (lo + hi) * 0.5


## 点云/探针是否全部落在安全盒里（地面点用安全盒，塔顶探针用更严格的 5% 塔盒）。
func _fits_points(points: Array, probes: Array, dist: float, fx: float, cz: float) -> bool:
	_place(Vector3(fx, 0.0, cz), dist)
	if camera == null:
		return true
	var vp := get_viewport()
	if vp == null:
		return true
	var vs := vp.get_visible_rect().size
	if vs.x <= 1.0 or vs.y <= 1.0:
		return true
	for raw in points:
		var p: Vector3 = raw
		var sp := camera.unproject_position(p)
		var nx := sp.x / vs.x * 2.0 - 1.0
		var ny := 1.0 - sp.y / vs.y * 2.0
		if nx < float(_safe["left"]) or nx > float(_safe["right"]):
			return false
		if ny > float(_safe["top"]) or ny < float(_safe["bottom"]):
			return false
	var m := clampf(_tower_margin, 0.0, 0.20) * 2.0
	var px_min := -1.0 + m
	var px_max := minf(1.0 - m, float(_safe["right"]))
	var py_min := -1.0 + m
	var py_max := 1.0 - m
	for raw2 in probes:
		var p2: Vector3 = raw2
		var sp2 := camera.unproject_position(p2)
		var nx2 := sp2.x / vs.x * 2.0 - 1.0
		var ny2 := 1.0 - sp2.y / vs.y * 2.0
		if nx2 < px_min or nx2 > px_max or ny2 < py_min or ny2 > py_max:
			return false
	return true


## 目标像素高度对应的相机距离（std = 视口高）。
func _dist_for_px(px: float) -> float:
	var vp := get_viewport()
	var h := 1080.0
	if vp != null:
		h = maxf(vp.get_visible_rect().size.y, 1.0)
	return _unit_h * h / (2.0 * tan(deg_to_rad(_fov) * 0.5) * maxf(px, 1.0))


func _apply_config(cfg: Dictionary) -> void:
	if cfg.is_empty():
		return
	_fov = float(cfg.get("fov", FOV))
	_pitch = float(cfg.get("pitch_deg", PITCH_DEG))
	_safe = {
		"left": float(cfg.get("safe_left", SAFE_DEFAULT["left"])),
		"right": float(cfg.get("safe_right", SAFE_DEFAULT["right"])),
		"top": float(cfg.get("safe_top", SAFE_DEFAULT["top"])),
		"bottom": float(cfg.get("safe_bottom", SAFE_DEFAULT["bottom"])),
	}
	_dist_max = float(cfg.get("dist_max", DIST_MAX))
	_focus_shift = float(cfg.get("focus_shift", 0.0))
	_px_min = float(cfg.get("unit_px_min", UNIT_PX_MIN))
	_px_max = float(cfg.get("unit_px_max", UNIT_PX_MAX))
	if camera != null:
		camera.fov = _fov


## 换分辨率 / 换安全盒后重解机位（自检与制作人微调用，正式局只走 setup）。
func reframe() -> void:
	if not _ready_done:
		return
	_fit = _solve(_rect, [])["dist"]
	_recompute_standard()
	_want_dist = _std_dist
	_dist = _want_dist
	_want_focus = _std_focus
	snap()


## 2026-12-13 BATON_H1：用**真实出生后的阵型**刷新取景框与塔顶探针。
## points = 真实实体站位（世界 XZ，转成 Vector3(y=0)）；probes = 塔顶探针。
## 只在第一帧真实快照到达时调用一次（`中立战斗场景` 负责门禁）。
func set_envelope(env: Rect2, probes: Array = [], points: Array = []) -> void:
	_envelope = env
	_tower_probes.clear()
	for p in probes:
		if p is Vector3:
			_tower_probes.append(p)
	_frame_points.clear()
	for q in points:
		if q is Vector3:
			_frame_points.append(q)
	_recompute_standard()
	if _intro_stage == INTRO_IDLE:
		_want_dist = _std_dist
		_want_focus = _std_focus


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
		_want_dist = clampf(float(spec["dist"]), DIST_MIN, _dist_max)
	if spec.has("pitch"):
		_pitch = clampf(float(spec["pitch"]), 8.0, 82.0)
	if spec.has("yaw"):
		_yaw = deg_to_rad(float(spec["yaw"]))
	_want_focus = _clamp_focus(Vector3(fx, 0.0, fz))
	snap()


# ===========================================================================
# 取景求解：把矩形装进（不对称的）安全盒，返回距离 + 横向焦点
# ===========================================================================
## 二分距离：每个候选距离先解出"把矩形在屏幕上居中"的横向焦点，再真测四角 + 塔顶探针。
func _solve(rect: Rect2, probes: Array = []) -> Dictionary:
	if rect.size.x <= 0.1 or rect.size.y <= 0.1:
		return {"dist": 40.0, "focus_x": rect.get_center().x, "ok": false}
	var lo := DIST_MIN
	var hi := _dist_max
	var best := {"dist": hi, "focus_x": rect.get_center().x, "ok": false}
	for _i in 26:
		var mid := (lo + hi) * 0.5
		var fx := _center_fx(rect, mid)
		if _fits(rect, mid, fx, probes):
			hi = mid
			best = {"dist": mid, "focus_x": fx, "ok": true}
		else:
			lo = mid
	return best


## 解横向焦点：让四角在屏幕上的 NDC 极值相对安全盒中点对称。
## 为什么不能按 `depth = dist` 近似取中点：42° 俯角下，近边（z 大）的景深比远边小 5~7 米，
## 近角会被放大 —— 按中心近似会让近角顶出右边界，机位随后被迫多退 5 米（单位立刻变小）。
func _center_fx(rect: Rect2, dist: float) -> float:
	var mid_ndc := (float(_safe["left"]) + float(_safe["right"])) * 0.5
	var tan_h := tan(deg_to_rad(_fov) * 0.5) * _aspect()
	var lo := rect.position.x - 60.0
	var hi := rect.end.x + 60.0
	for _i in 22:
		var fx := (lo + hi) * 0.5
		var span := _ndc_span(rect, dist, fx, tan_h)
		var centre := (float(span[0]) + float(span[1])) * 0.5
		# centre 随 fx 单调递减：太靠左 → 把 fx 往右挪。
		if centre > mid_ndc:
			lo = fx
		else:
			hi = fx
	return (lo + hi) * 0.5


## 四角的 NDC 横向极值 [min, max]（解析式，不走 unproject；判定仍走 _fits）。
func _ndc_span(rect: Rect2, dist: float, focus_x: float, tan_h: float) -> Array:
	var mn := 1e9
	var mx := -1e9
	var pitch := deg_to_rad(_pitch)
	for z in [rect.position.y, rect.end.y]:
		var depth := dist - (float(z) - float(rect.get_center().y)) * cos(pitch)
		depth = maxf(depth, 0.5)
		for x in [rect.position.x, rect.end.x]:
			var nx := (float(x) - focus_x) / (depth * tan_h)
			mn = minf(mn, nx)
			mx = maxf(mx, nx)
	return [mn, mx]


func _fits(rect: Rect2, dist: float, focus_x: float, probes: Array = []) -> bool:
	_place(Vector3(focus_x, 0.0, rect.get_center().y), dist)
	if camera == null:
		return true
	var vp := get_viewport()
	if vp == null:
		return true
	var vs := vp.get_visible_rect().size
	if vs.x <= 1.0 or vs.y <= 1.0:
		return true
	var x0 := rect.position.x
	var x1 := rect.end.x
	var z0 := rect.position.y
	var z1 := rect.end.y
	for dx in [x0, x1]:
		for dz in [z0, z1]:
			var sp := camera.unproject_position(Vector3(dx, 0.0, dz))
			var nx := sp.x / vs.x * 2.0 - 1.0
			var ny := 1.0 - sp.y / vs.y * 2.0
			if nx < float(_safe["left"]) or nx > float(_safe["right"]):
				return false
			if ny > float(_safe["top"]) or ny < float(_safe["bottom"]):
				return false
	# 2026-12-13 BATON_H1：塔顶（世界 y = tower_top_height）必须留出 ≥5% 屏幕边距，
	# 且绝不钻进右侧 18% 的敌人头像栏。塔顶探针单独用更严格的"塔盒"判定。
	var m := clampf(_tower_margin, 0.0, 0.20) * 2.0
	var px_min := -1.0 + m
	var px_max := minf(1.0 - m, float(_safe["right"]))
	var py_min := -1.0 + m
	var py_max := 1.0 - m
	for raw in probes:
		var p: Vector3 = raw
		var sp2 := camera.unproject_position(p)
		var nx2 := sp2.x / vs.x * 2.0 - 1.0
		var ny2 := 1.0 - sp2.y / vs.y * 2.0
		if nx2 < px_min or nx2 > px_max or ny2 < py_min or ny2 > py_max:
			return false
	return true


func _aspect() -> float:
	var vp := get_viewport()
	if vp == null:
		return 16.0 / 9.0
	var vs := vp.get_visible_rect().size
	if vs.y <= 1.0:
		return 16.0 / 9.0
	return vs.x / vs.y


func _place(center: Vector3, dist: float) -> void:
	if camera == null:
		return
	var pitch := deg_to_rad(_pitch)
	camera.global_position = center + Vector3(sin(_yaw) * cos(pitch), sin(pitch), cos(_yaw) * cos(pitch)) * dist
	camera.look_at(center, Vector3.UP)


func _apply() -> void:
	_place(_focus, _dist)


func _process(delta: float) -> void:
	if not _ready_done or camera == null:
		return
	# 2026-12-13 BATON_H1：战前巡礼期间由状态机直接摆机位，不走平滑跟随。
	if _intro_stage != INTRO_IDLE and _intro_stage != INTRO_DONE:
		_process_intro(delta * maxf(_intro_speed, 0.01))
		return
	_idle += delta
	if _has_follow and _idle >= FOLLOW_IDLE:
		# 跟随时同样右让一步：交战质心落在屏幕中偏左，右侧栏不压人。
		var bias := _follow_bias()
		_want_focus = _clamp_focus(Vector3(_follow.x + bias, 0.0, _follow.z))
	_focus = _focus.lerp(_want_focus, 1.0 - exp(-LERP_RATE * delta))
	_dist = lerpf(_dist, _want_dist, 1.0 - exp(-LERP_RATE * delta))
	_apply()


# ===========================================================================
# 2026-12-13 BATON_H1：战前 4 段镜头巡礼
#   段 1 我方落位（0.70s）→ 段 2 拖向敌方 + 空降（0.55s 移镜 + 0.70s 落地）
#   → 段 3 拉回我方（0.55s）→ 段 4 开战回标准机位（0.45s，Cubic 缓动）。
#   所有时长/拉近倍率/缓动指数都来自 juice_config.json 的 battle_intro 段；
#   倍速（1x/2x/3x）通过 `set_intro_speed` 同步缩放；`intro_skip` 立刻回标准机位。
# ===========================================================================
func begin_intro(player_center: Vector3, enemy_center: Vector3, cfg: Dictionary = {}) -> bool:
	if not _ready_done or camera == null:
		return false
	_intro_hold_player = float(cfg.get("player_hold_sec", Juice.battle_intro_player_hold_sec()))
	_intro_pan_enemy = float(cfg.get("pan_to_enemy_sec", Juice.battle_intro_pan_to_enemy_sec()))
	_intro_hold_enemy = float(cfg.get("enemy_hold_sec", Juice.battle_intro_enemy_hold_sec()))
	_intro_pan_back = float(cfg.get("pan_back_sec", Juice.battle_intro_pan_back_sec()))
	_intro_battle = float(cfg.get("battle_settle_sec", Juice.battle_intro_battle_settle_sec()))
	_intro_zoom = float(cfg.get("intro_zoom", Juice.battle_intro_zoom()))
	_intro_ease = float(cfg.get("pan_ease_power", Juice.battle_intro_pan_ease_power()))
	_intro_grace = float(cfg.get("skip_grace_sec", Juice.battle_intro_skip_grace_sec()))
	_intro_drop_ratio = clampf(float(cfg.get("enemy_drop_pan_ratio", 0.68)), 0.2, 1.0)
	_intro_player = Vector3(player_center.x, 0.0, _intro_z)
	_intro_enemy = Vector3(enemy_center.x, 0.0, _intro_z)
	_intro_from = _intro_player
	_intro_to = _intro_player
	_intro_from_dist = maxf(_std_dist * _intro_zoom, DIST_MIN)
	_intro_to_dist = _intro_from_dist
	_focus = _intro_player
	_dist = _intro_from_dist
	_intro_stage = INTRO_PLAYER
	_intro_t = 0.0
	_intro_clock = 0.0
	_intro_dropped = false
	_apply()
	emit_signal("intro_step", 1)
	return true


func set_intro_speed(speed: float) -> void:
	_intro_speed = clampf(speed, 0.1, 6.0)


## 巡礼当前是否还在跑（截图/自检/输入拦截读它）。
func intro_active() -> bool:
	return _intro_stage != INTRO_IDLE and _intro_stage != INTRO_DONE


func intro_stage() -> int:
	return _intro_stage


## 巡礼是否已过"跳过宽限"（避免开战那一击把巡礼直接点掉）。
func intro_can_skip() -> bool:
	return intro_active() and _intro_clock >= _intro_grace


## 倒计时结束/正式开战：立刻进段 4，平滑 0.45s 回标准全景战斗机位。
func intro_to_standard() -> void:
	if not intro_active():
		return
	if _intro_stage == INTRO_BATTLE:
		return
	_intro_from = _focus
	_intro_from_dist = _dist
	_intro_to = _std_focus
	_intro_to_dist = _std_dist
	_intro_stage = INTRO_BATTLE
	_intro_t = 0.0
	emit_signal("intro_step", 4)


## 玩家按 Space / 点击：立刻快进到标准机位（不留半截运镜）。
func intro_skip() -> void:
	if not intro_active():
		return
	_intro_stage = INTRO_DONE
	_focus = _std_focus
	_dist = _std_dist
	_want_focus = _std_focus
	_want_dist = _std_dist
	_apply()
	emit_signal("intro_done")


func _process_intro(dt: float) -> void:
	_intro_t += dt
	_intro_clock += dt
	match _intro_stage:
		INTRO_PLAYER:
			var k := clampf(_intro_t / maxf(_intro_hold_player, 0.001), 0.0, 1.0)
			# 轻微推近：从 zoom×1.06 → zoom（体现手办质感）。
			var d := _intro_from_dist * lerpf(1.06, 1.0, _ease_cubic(k))
			# BATON_I-1：**每一帧都把 `_focus/_dist` 写成真实机位**。
			# 旧实现只写 camera 节点、`_focus` 一直停在段 1 的玩家半场 ——
			# 段 4 接管时从"玩家半场"重新插值，于是镜头被猛拽一下（实战反馈的抽搐）。
			_focus = _intro_player
			_dist = d
			_place(_focus, _dist)
			if k >= 1.0:
				_intro_from = _intro_player
				_intro_to = _intro_enemy
				_intro_from_dist = d
				_intro_to_dist = d
				_intro_stage = INTRO_PAN_ENEMY
				_intro_t = 0.0
				emit_signal("intro_step", 2)
		INTRO_PAN_ENEMY:
			var k2 := clampf(_intro_t / maxf(_intro_pan_enemy, 0.001), 0.0, 1.0)
			var e2 := _ease_cubic(k2)
			_focus = _intro_from.lerp(_intro_to, e2)
			_dist = lerpf(_intro_from_dist, _intro_to_dist, e2)
			_place(_focus, _dist)
			# "临近到达"就放敌方空降：镜头到位时正好砸地。
			if not _intro_dropped and k2 >= _intro_drop_ratio:
				_intro_dropped = true
				emit_signal("intro_enemy_drop")
			if k2 >= 1.0:
				_intro_stage = INTRO_ENEMY
				_intro_t = 0.0
		INTRO_ENEMY:
			var k3 := clampf(_intro_t / maxf(_intro_hold_enemy, 0.001), 0.0, 1.0)
			_focus = _intro_enemy
			_dist = _intro_to_dist
			_place(_focus, _dist)
			if k3 >= 1.0:
				_intro_from = _intro_enemy
				_intro_to = _intro_player
				_intro_stage = INTRO_PAN_BACK
				_intro_t = 0.0
				emit_signal("intro_step", 3)
		INTRO_PAN_BACK:
			var k4 := clampf(_intro_t / maxf(_intro_pan_back, 0.001), 0.0, 1.0)
			var e4 := _ease_cubic(k4)
			_focus = _intro_from.lerp(_intro_to, e4)
			_dist = lerpf(_intro_from_dist, _intro_to_dist, e4)
			_place(_focus, _dist)
			# 段 3 结束后原地等我方：真正的段 4 由 `intro_to_standard()` 在开战瞬间触发。
			if k4 >= 1.0 and not _intro_wait_signaled:
				_intro_wait_signaled = true
		INTRO_BATTLE:
			var k5 := clampf(_intro_t / maxf(_intro_battle, 0.001), 0.0, 1.0)
			var e5 := _ease_cubic(k5)
			_focus = _intro_from.lerp(_intro_to, e5)
			_dist = lerpf(_intro_from_dist, _intro_to_dist, e5)
			_place(_focus, _dist)
			if k5 >= 1.0:
				# BATON_I-1：交接帧**逐分量对齐**标准战斗机位 ——
				# 上一个状态写到哪里，下一个状态就从哪里开始，中间没有任何"重新插值"。
				_focus = _std_focus
				_dist = _std_dist
				_want_focus = _std_focus
				_want_dist = _std_dist
				_intro_stage = INTRO_DONE
				_idle = 0.0
				_apply()
				emit_signal("intro_done")


## Cubic ease-in-out（任务单指定的 Cubic 缓动）。
func _ease_cubic(k: float) -> float:
	var t := clampf(k, 0.0, 1.0)
	if t < 0.5:
		return 4.0 * t * t * t
	var u := -2.0 * t + 2.0
	return 1.0 - u * u * u * 0.5


## 跟随时的横向让位：安全盒中点（-0.14）× tan_h × 距离。
func _follow_bias() -> float:
	var mid_ndc := (float(_safe["left"]) + float(_safe["right"])) * 0.5
	return -mid_ndc * _dist * tan(deg_to_rad(_fov) * 0.5) * _aspect()


func follow_world(x: float, z: float) -> void:
	_follow = Vector3(x, 0.0, z)
	_has_follow = true


func stop_follow() -> void:
	_has_follow = false
	# 手动机位/截图机位要立刻生效：不把闲置计时留着，否则下一帧就又被跟随拉走。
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


## 单位像素高度（1920×1080 口径）：h / (2 · d · tan(fov/2)) × 视口高。
## 这是"缩成蚂蚁"的唯一判据 —— 截图/自检读它，不靠肉眼。
func unit_px() -> float:
	var vp := get_viewport()
	var h := 1080.0
	if vp != null:
		h = maxf(vp.get_visible_rect().size.y, 1.0)
	return _unit_h / (2.0 * maxf(_dist, 0.1) * tan(deg_to_rad(_fov) * 0.5)) * h


func framing_report() -> Dictionary:
	return {
		"dist": _want_dist,
		"dist_now": _dist,
		"focus_x": _want_focus.x,
		"focus_z": _want_focus.z,
		"focus_now_x": _focus.x,
		"focus_now_z": _focus.z,
		"pitch": _pitch,
		"fov": _fov,
		"fit": _fit,
		"env_fit": _env_fit,
		"unit_px": unit_px(),
		"unit_h": _unit_h,
		"safe": _safe.duplicate(),
		"envelope": [_envelope.position.x, _envelope.position.y, _envelope.size.x, _envelope.size.y],
		"rect": [_rect.position.x, _rect.position.y, _rect.size.x, _rect.size.y],
		"std_dist": _std_dist,
		"std_focus_x": _std_focus.x,
		"tower_margin": _tower_margin,
		"tower_probes": _tower_probes.size(),
		"intro_stage": _intro_stage,
	}


## 2026-12-13 BATON_H1：塔顶探针距屏幕四边的**最小安全边距**（占屏比，0.05 = 5%）。
## 自检/截图断言直接读它，不在检查里重推投影。
## 返回 `{probes, left, right, top, bottom, ok}`；没有探针时 ok=false、边距全 -1。
func tower_margin_report() -> Dictionary:
	var out := {
		"probes": _tower_probes.size(), "left": -1.0, "right": -1.0,
		"top": -1.0, "bottom": -1.0, "ok": false,
	}
	if camera == null or _tower_probes.is_empty():
		return out
	var vp := get_viewport()
	if vp == null:
		return out
	var vs := vp.get_visible_rect().size
	if vs.x <= 1.0 or vs.y <= 1.0:
		return out
	var left := 9.0
	var right := 9.0
	var top := 9.0
	var bottom := 9.0
	for p in _tower_probes:
		var sp := camera.unproject_position(p)
		var nx := sp.x / vs.x
		var ny := sp.y / vs.y
		left = minf(left, nx)
		right = minf(right, 1.0 - nx)
		top = minf(top, ny)
		bottom = minf(bottom, 1.0 - ny)
	out["left"] = left
	out["right"] = right
	out["top"] = top
	out["bottom"] = bottom
	var m := _tower_margin
	# 右边界额外不能钻进右侧敌人头像栏：safe_right(NDC) → 屏幕右侧占比。
	var ui_right := 1.0 - (float(_safe["right"]) + 1.0) * 0.5
	out["ok"] = left >= m and top >= m and bottom >= m and right >= ui_right
	return out


func battle_rect() -> Rect2:
	return _rect


## 探针（截图/自检一行读数）：`dist=23.4 px=97 env=… safe=…`
func probe() -> String:
	var fr := framing_report()
	var env: Array = fr["envelope"]
	return "dist=%.1f px=%.0f fit=%.1f envfit=%.1f focus=%.1f/%.1f env=%.0fx%.0f" % [
		float(fr["dist"]), float(fr["unit_px"]), float(fr["fit"]), float(fr["env_fit"]),
		float(fr["focus_x"]), float(fr["focus_z"]), float(env[2]), float(env[3])]
