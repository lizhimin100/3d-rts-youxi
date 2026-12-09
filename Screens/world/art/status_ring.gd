extends Node3D
## 职责：战斗单位 / 防御塔脚下的**六色状态环**（BATON_D）——头顶零图标，状态只在地面读。
## 属于：Screens/world/art（表现层；由 单兵层.gd 为每条存活单位挂一枚）
##
## 口径：
##   · 增益（愤怒/坚硬/狂怒）画**内环**，负面（胆怯/脆弱/虚弱）画**外环**，两圈同心不打架；
##   · 同一侧有多个状态时：每 `status_ring_cycle_seconds` 秒**呼吸式切换**颜色
##     （不是混色 —— 混色会变成谁也认不出的第四种颜色）；
##   · 与 RA2 星徽共存：星徽在单位正前方 0.42m，状态环半径更大，互不覆盖；
##   · 半径/宽度/透明度/脉冲/颜色全部来自 juice_config.json 的 status_ring 段。

const Juice := preload("res://Screens/world/art/juice_config.gd")
const SEGMENTS := 36

## 环网格缓存：同半径同线宽的环只建一次（几十个单位共用一份 ArrayMesh）。
static var _mesh_cache: Dictionary = {}

var _buffs: Array[String] = []
var _debuffs: Array[String] = []
var _inner: MeshInstance3D = null
var _outer: MeshInstance3D = null
var _t := 0.0
var _sig := ""


func _ready() -> void:
	set_process(false)
	visible = false


## buffs / debuffs = 状态 id 列表（已按显示顺序）。
func setup(buffs: Array, debuffs: Array) -> void:
	var nb: Array[String] = []
	for b in buffs:
		nb.append(String(b))
	var nd: Array[String] = []
	for d in debuffs:
		nd.append(String(d))
	var sig := ",".join(nb) + "|" + ",".join(nd)
	if sig == _sig:
		return
	_sig = sig
	_buffs = nb
	_debuffs = nd
	var any := not (_buffs.is_empty() and _debuffs.is_empty())
	visible = any
	set_process(any)
	if any:
		_ensure_nodes()
		_apply_now()


func _ensure_nodes() -> void:
	if _inner == null and not _buffs.is_empty():
		_inner = _make_ring(false)
		add_child(_inner)
	if _outer == null and not _debuffs.is_empty():
		_outer = _make_ring(true)
		add_child(_outer)


func _make_ring(outer: bool) -> MeshInstance3D:
	var mi := MeshInstance3D.new()
	mi.name = "OuterRing" if outer else "InnerRing"
	var r := Juice.status_ring_radius(outer)
	var w := Juice.status_ring_width()
	mi.mesh = _annulus(r, w)
	mi.position.y = 0.012 if not outer else 0.010
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	var m := StandardMaterial3D.new()
	m.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	m.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	m.cull_mode = BaseMaterial3D.CULL_DISABLED
	m.depth_draw_mode = BaseMaterial3D.DEPTH_DRAW_OPAQUE_ONLY
	m.specular_mode = BaseMaterial3D.SPECULAR_DISABLED
	m.albedo_color = Color(1, 1, 1, 0)
	mi.material_override = m
	return mi


## 圆环网格（半径 r、线宽 w），36 段。缓存键含两位小数，避免浮点抖动打爆缓存。
static func _annulus(r: float, w: float) -> ArrayMesh:
	var key := "%.2f_%.2f" % [r, w]
	if _mesh_cache.has(key):
		return _mesh_cache[key] as ArrayMesh
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var r0 := maxf(r - w * 0.5, 0.01)
	var r1 := r + w * 0.5
	for i in SEGMENTS:
		var a0 := TAU * float(i) / float(SEGMENTS)
		var a1 := TAU * float(i + 1) / float(SEGMENTS)
		var p0 := Vector3(cos(a0) * r0, 0.0, sin(a0) * r0)
		var p1 := Vector3(cos(a1) * r0, 0.0, sin(a1) * r0)
		var p2 := Vector3(cos(a1) * r1, 0.0, sin(a1) * r1)
		var p3 := Vector3(cos(a0) * r1, 0.0, sin(a0) * r1)
		_tri(st, p0, p1, p2)
		_tri(st, p0, p2, p3)
	var mesh := st.commit()
	_mesh_cache[key] = mesh
	return mesh


static func _tri(st: SurfaceTool, a: Vector3, b: Vector3, c: Vector3) -> void:
	st.set_normal(Vector3.UP)
	st.add_vertex(a)
	st.set_normal(Vector3.UP)
	st.add_vertex(b)
	st.set_normal(Vector3.UP)
	st.add_vertex(c)


func _process(delta: float) -> void:
	_t += delta
	_apply_now()


func _apply_now() -> void:
	if _inner != null and is_instance_valid(_inner):
		_paint(_inner, _buffs, false)
	if _outer != null and is_instance_valid(_outer):
		_paint(_outer, _debuffs, true)


## 呼吸式轮换：整段保持一个颜色，换色前先把透明度压到 0 再抬起（不做颜色插值）。
func _paint(mi: MeshInstance3D, ids: Array[String], outer: bool) -> void:
	if ids.is_empty():
		mi.visible = false
		return
	mi.visible = true
	var cycle := maxf(Juice.status_ring_cycle_seconds(), 0.2)
	var idx := int(_t / cycle) % ids.size()
	var f := fmod(_t, cycle) / cycle
	var breathe := 1.0
	if f > 0.82:
		breathe = clampf(1.0 - (f - 0.82) / 0.18, 0.0, 1.0)
	elif f < 0.18:
		breathe = clampf(f / 0.18, 0.0, 1.0)
	var pulse := 1.0
	var hz := Juice.status_ring_pulse_hz()
	if hz > 0.0:
		var wave := 0.5 + 0.5 * sin(_t * TAU * hz)
		pulse = lerpf(Juice.status_ring_pulse_min(), 1.0, wave)
	var col := Juice.status_ring_color(ids[idx], "#FFFFFF")
	var alpha := Juice.status_ring_alpha(outer) * breathe * pulse
	var mat := mi.material_override as StandardMaterial3D
	if mat != null:
		mat.albedo_color = Color(col.r, col.g, col.b, clampf(alpha, 0.0, 1.0))


## 调试读数：`inner=anger,frenzy outer=weak`（截图/自检用）。
func probe_text() -> String:
	return "inner=%s outer=%s" % [",".join(_buffs), ",".join(_debuffs)]
