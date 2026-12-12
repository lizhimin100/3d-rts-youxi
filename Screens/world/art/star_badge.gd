extends Node3D
## 职责：**星级角标**的唯一画法（2026-12-12 BATON_F_FIX：红警 2 风格 · 画面右下角）。
## 属于：Screens/world/art（表现层）
##
## 口径：
##   · 1★ = 不画（新兵身上保持干净）；
##   · 2★ = 一枚银金色 V（chevron）；3★ = 一枚金色五角星；
##   · 单位/建筑**模型本身不随星级变形**，星级只靠这枚角标读出来。
##
## 为什么不再"贴地挂在模型本地 +Z 0.42m"：
##   本地偏移会跟着实体朝向一起转 —— 单位一转身，角标就跑到身后/脚底被躯干盖住。
## 现在改成**相机朝向的屏幕右下角锚定**（等价于任务单的方案 A）：
##   ① 几何画在 **XY 平面**（法线 +Z），材质开 `billboard_mode = BILLBOARD_ENABLED`
##       → 无论实体朝哪、镜头在哪，它永远正面朝向相机、屏幕上永远正着；
##   ② 每帧把自身放到「锚点世界坐标 + 相机右轴 × Δx − 相机上轴 × Δy」，
##      Δ 由**像素**换算成米（按当前距离与 FOV 反解），所以右下角偏移不随缩放漂移；
##   ③ 材质开 `no_depth_test` + 高 `render_priority`，绝不被模型躯干遮挡；
##   ④ 比例按距离反解 → 角标在屏幕上恒定像素大小，拉远拉近都一样清楚。
##
## 纪律：几何与颜色全部来自 juice_config.json 的 star_flash 段（像素尺寸/偏移/颜色），
##       这里不写死任何观感数值；不碰战斗数值，也不参与任何规则判定。

const Juice := preload("res://Screens/world/art/juice_config.gd")
const SELF_PATH := "res://Screens/world/art/star_badge.gd"
## 几何在**单位尺寸**下建模（外接圆直径 1.0 米），由 `scale` 换算成屏幕像素。
const MESH_SPAN := 1.0

## 屏幕外接圆直径（像素）。
var _px := 28.0
## 相对锚点的屏幕偏移（像素，+y = 屏幕下方）。
var _offset_px := Vector2(18.0, 10.0)
## 跟随锚点（null = 用 `_world` 固定坐标）。
var _anchor: Node3D = null
var _anchor_offset := Vector3.ZERO
var _world := Vector3.ZERO


## 造一枚角标（Node3D；1★ 返回空节点，调用方不用判空）。
## `size_px` = 角标在屏幕上的外接圆直径（像素）；`offset_px` 省略时读 juice 配置。
static func make(star: int, size_px: float, offset_px: Vector2 = Vector2.INF) -> Node3D:
	if star < 2:
		var empty := Node3D.new()
		empty.name = "StarBadge"
		empty.set_meta("star", star)
		return empty
	var script := load(SELF_PATH) as Script
	var root := script.new() as Node3D
	root.name = "StarBadge"
	root.call("setup", star, size_px, offset_px)
	return root


## 屏幕像素尺寸（直径）。<=0 时读 juice_config。
func _px_of(size_px: float) -> float:
	return size_px if size_px > 0.0 else Juice.star_badge_px_unit()


func setup(star: int, size_px: float, offset_px: Vector2 = Vector2.INF) -> void:
	set_meta("star", star)
	_px = maxf(_px_of(size_px), 4.0)
	_offset_px = offset_px if offset_px != Vector2.INF else Juice.star_badge_offset_px()
	var mesh: ArrayMesh = chevron_mesh(MESH_SPAN) if star == 2 else star_mesh(MESH_SPAN)
	# 深色底衬：草地/沙地上都能读清轮廓（比描边便宜，且不受光照影响）。
	var under := MeshInstance3D.new()
	under.name = "Under"
	under.mesh = mesh
	under.material_override = _mat(Juice.star_badge_shadow_color(), 0.0, 0.0, 0.55)
	under.scale = Vector3(1.18, 1.18, 1.0)
	under.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(under)
	# 主角标：2★ 银金、3★ 金；自发光保证在阴影里也亮。
	var top := MeshInstance3D.new()
	top.name = "Face"
	top.mesh = mesh
	var col := Juice.star_badge_chevron_color() if star == 2 else Juice.star_badge_star_color()
	top.material_override = _mat(col, 1.0, 0.35, 0.95)
	top.position = Vector3(0.0, 0.0, 0.004)
	top.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(top)
	_refresh()


## 绑一个"跟着走"的世界锚点（单位 / 建筑底座）；不绑 = 原地不动。
func bind_anchor(anchor: Node3D, world_offset: Vector3 = Vector3.ZERO) -> void:
	_anchor = anchor
	_anchor_offset = world_offset
	_refresh()


## 不跟节点时直接给一个世界锚点（建筑按格子中心铺）。
func set_world_anchor(p: Vector3) -> void:
	_anchor = null
	_world = p
	_refresh()


func _ready() -> void:
	set_process(true)


func _process(_delta: float) -> void:
	_refresh()


## 每帧：按相机右轴/上轴把角标摆到锚点的**画面右下角**，并把尺寸压成恒定像素。
func _refresh() -> void:
	var cam := get_viewport().get_camera_3d() if is_inside_tree() else null
	if cam == null:
		return
	var base := _anchor_point()
	var to := base - cam.global_position
	var dist := to.length()
	if dist < 0.05:
		return
	var vp := get_viewport().get_visible_rect().size
	if vp.y < 1.0:
		return
	var half_fov := tan(deg_to_rad(clampf(cam.fov, 1.0, 179.0)) * 0.5)
	var px_per_m := (vp.y * 0.5) / maxf(half_fov * dist, 1e-4)
	var basis := cam.global_transform.basis
	# 屏幕右 = +X，屏幕下 = −Y：把像素偏移反解成世界米。
	var off := basis.x * (_offset_px.x / px_per_m) - basis.y * (_offset_px.y / px_per_m)
	global_position = base + off
	var s := _px / (px_per_m * MESH_SPAN)
	scale = Vector3(s, s, s)


func _anchor_point() -> Vector3:
	if _anchor != null and is_instance_valid(_anchor):
		return _anchor.global_position + _anchor_offset
	return _world


static func _mat(col: Color, emission: float, energy: float, alpha: float) -> StandardMaterial3D:
	var m := StandardMaterial3D.new()
	m.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	m.albedo_color = Color(col.r, col.g, col.b, alpha)
	m.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	m.cull_mode = BaseMaterial3D.CULL_DISABLED
	m.depth_draw_mode = BaseMaterial3D.DEPTH_DRAW_OPAQUE_ONLY
	# 永远正面朝相机；永远压在模型之上（不被躯干/建筑挡住）。
	m.billboard_mode = BaseMaterial3D.BILLBOARD_ENABLED
	m.no_depth_test = true
	m.render_priority = 8
	m.specular_mode = BaseMaterial3D.SPECULAR_DISABLED
	if emission > 0.0:
		m.emission_enabled = true
		m.emission = col
		m.emission_energy_multiplier = energy
	return m


## 2★ V 徽：两条粗臂在下方交汇，开口朝上（XY 平面，+Y = 屏幕上方）。
static func chevron_mesh(size: float) -> ArrayMesh:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var h := size * 0.5
	var w := size * 0.5
	var thick := size * 0.20
	var tip := Vector2(0.0, h * 0.62)
	_arm(st, tip, Vector2(-w, -h * 0.72), thick)
	_arm(st, tip, Vector2(w, -h * 0.72), thick)
	return st.commit()


static func _arm(st: SurfaceTool, a: Vector2, b: Vector2, thick: float) -> void:
	var dir := (b - a)
	if dir.length() < 1e-5:
		return
	dir = dir.normalized()
	var n := Vector2(-dir.y, dir.x) * thick * 0.5
	var p0 := a + n
	var p1 := b + n
	var p2 := b - n
	var p3 := a - n
	_tri(st, Vector3(p0.x, p0.y, 0.0), Vector3(p1.x, p1.y, 0.0), Vector3(p2.x, p2.y, 0.0))
	_tri(st, Vector3(p0.x, p0.y, 0.0), Vector3(p2.x, p2.y, 0.0), Vector3(p3.x, p3.y, 0.0))


## 3★ 五角星：10 个顶点（外/内半径交替），尖角朝上，扇形三角化。
static func star_mesh(size: float) -> ArrayMesh:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var r_out := size * 0.5
	var r_in := r_out * 0.44
	var center := Vector3.ZERO
	var pts: Array[Vector3] = []
	for i in 10:
		var ang := PI * 0.5 + TAU * float(i) / 10.0
		var r := r_out if (i % 2) == 0 else r_in
		pts.append(Vector3(cos(ang) * r, sin(ang) * r, 0.0))
	for i in 10:
		_tri(st, center, pts[i], pts[(i + 1) % 10])
	return st.commit()


static func _tri(st: SurfaceTool, a: Vector3, b: Vector3, c: Vector3) -> void:
	st.set_normal(Vector3(0.0, 0.0, 1.0))
	st.add_vertex(a)
	st.set_normal(Vector3(0.0, 0.0, 1.0))
	st.add_vertex(b)
	st.set_normal(Vector3(0.0, 0.0, 1.0))
	st.add_vertex(c)
