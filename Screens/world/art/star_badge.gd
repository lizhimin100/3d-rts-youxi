extends RefCounted
## 职责：**地面星徽**的唯一画法（2026-12-08 BATON_B，红警风）。
## 属于：Screens/world/art（表现层）
##
## 口径：
##   · 1★ = 不画（新兵底座保持干净）；
##   · 2★ = 一枚银金色 V（chevron），平面贴地；
##   · 3★ = 一枚金色五角星，平面贴地；
##   · 单位/建筑**模型本身不随星级变形**，星级只靠这枚地面徽章读出来。
##
## 纪律：几何与颜色全部来自 juice_config.json 的 star_flash 段（尺寸/颜色/抬升），
##       这里不写死任何观感数值；不碰战斗数值，也不参与任何规则判定。

const Juice := preload("res://Screens/world/art/juice_config.gd")


## 造一枚星徽（Node3D；1★ 返回空节点，调用方不用判空）。
## `size` = 徽章外接圆直径（米）；`lift` 省略时读 juice 配置。
static func make(star: int, size: float, lift: float = -1.0) -> Node3D:
	var root := Node3D.new()
	root.name = "StarBadge"
	root.set_meta("star", star)
	if star < 2:
		return root
	var s := maxf(size, 0.05)
	var y := lift if lift >= 0.0 else Juice.star_badge_lift()
	var mesh := chevron_mesh(s) if star == 2 else star_mesh(s)
	# 深色底衬：草地/沙地上都能读清轮廓（比描边便宜，且不受光照影响）。
	var under := MeshInstance3D.new()
	under.name = "Under"
	under.mesh = mesh
	under.material_override = _mat(Juice.star_badge_shadow_color(), 0.0, 0.0, 0.55)
	under.scale = Vector3(1.18, 1.0, 1.18)
	under.position.y = y
	under.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	root.add_child(under)
	# 主徽章：2★ 银金、3★ 金；自发光保证在阴影里也亮。
	var top := MeshInstance3D.new()
	top.name = "Face"
	top.mesh = mesh
	var col := Juice.star_badge_chevron_color() if star == 2 else Juice.star_badge_star_color()
	top.material_override = _mat(col, 1.0, 0.35, 0.95)
	top.position.y = y + 0.006
	top.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	root.add_child(top)
	return root


static func _mat(col: Color, emission: float, energy: float, alpha: float) -> StandardMaterial3D:
	var m := StandardMaterial3D.new()
	m.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	m.albedo_color = Color(col.r, col.g, col.b, alpha)
	m.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	m.cull_mode = BaseMaterial3D.CULL_DISABLED
	m.depth_draw_mode = BaseMaterial3D.DEPTH_DRAW_OPAQUE_ONLY
	m.no_depth_test = false
	m.specular_mode = BaseMaterial3D.SPECULAR_DISABLED
	if emission > 0.0:
		m.emission_enabled = true
		m.emission = col
		m.emission_energy_multiplier = energy
	return m


## 2★ V 徽：两条粗臂在下方交汇，开口朝上（屏幕上方 = -Z）。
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
	_tri(st, Vector3(p0.x, 0.0, p0.y), Vector3(p1.x, 0.0, p1.y), Vector3(p2.x, 0.0, p2.y))
	_tri(st, Vector3(p0.x, 0.0, p0.y), Vector3(p2.x, 0.0, p2.y), Vector3(p3.x, 0.0, p3.y))


## 3★ 五角星：10 个顶点（外/内半径交替），从正上方起笔，扇形三角化。
static func star_mesh(size: float) -> ArrayMesh:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var r_out := size * 0.5
	var r_in := r_out * 0.44
	var center := Vector3.ZERO
	var pts: Array[Vector3] = []
	for i in 10:
		var ang := -PI * 0.5 + TAU * float(i) / 10.0
		var r := r_out if (i % 2) == 0 else r_in
		pts.append(Vector3(cos(ang) * r, 0.0, sin(ang) * r))
	for i in 10:
		_tri(st, center, pts[i], pts[(i + 1) % 10])
	return st.commit()


static func _tri(st: SurfaceTool, a: Vector3, b: Vector3, c: Vector3) -> void:
	st.set_normal(Vector3.UP)
	st.add_vertex(a)
	st.set_normal(Vector3.UP)
	st.add_vertex(b)
	st.set_normal(Vector3.UP)
	st.add_vertex(c)
