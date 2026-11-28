extends Node3D
## 职责：**独立战斗地图的地形**（2026-11-28 第 1 棒）—— 一块绝对平整（Y = 0）的
##       灰褐沙石演武台：石砖台面 + 厚侧壁 + 外围暗土裙边 + 石栏 + 两侧战旗。
## 属于：Screens/world/battle（表现层）
##
## 纪律：
##   · **作战区必须 Y = 0 绝对平整**（`height_at()` 恒 0，与 Model 的平面假设一致）；
##   · 视觉与规划草地明确区分：暖灰褐石面 + 石栏 + 战旗，一眼就知道"换了战场"；
##   · 台面比镜头能看到的范围再大一圈，四周有暗土裙边 —— 任何合法机位都不露虚空；
##   · 所有观感参数来自 `battle.json` 的 `map` 块，代码里不写死颜色/尺寸。

const RAIL_POST_STEP := 6.0

var _rect := Rect2()
var _map: Dictionary = {}
var _plateau_y := 0.0
var _rails := 0
var _banners := 0
var _posts := 0
var _probe := "flat=0 rails=0 banners=0"


## rect = 演武台可玩矩形（世界 XZ）；map = battle.json 的 map 块。
func build(rect: Rect2, map: Dictionary) -> void:
	_rect = rect
	_map = map
	_build_plateau()
	_build_skirt()
	_build_ring()
	_build_rails()
	_build_banners()
	_probe = "flat=1 y=%.2f rails=%d posts=%d banners=%d" % [_plateau_y, _rails, _posts, _banners]
	print("[battle-terrain] %s" % _probe)


## 作战区绝对平整：Model 的所有坐标都假设 Y = 0。
func height_at(_x: float, _z: float) -> float:
	return 0.0


func probe() -> String:
	return _probe


func _c(key: String, fallback: String) -> Color:
	return Color(String(_map.get(key, fallback)))


# ===========================================================================
# 台面：一块有厚度的石台（顶面 + 四壁 + 底面）
# ===========================================================================
func _build_plateau() -> void:
	var x0 := _rect.position.x
	var x1 := _rect.end.x
	var z0 := _rect.position.y
	var z1 := _rect.end.y
	var thickness := float(_map.get("thickness", 2.4))
	var top := _c("top_color", "#B8AD98")
	var side := _c("side_color", "#4A3C2E")
	var grout := Color(0.58, 0.54, 0.48)

	# 用 Array 而不是 Packed*：Packed 数组在函数参数里是**值传递**，
	# 传进 _quad_y/_wall 里 append 只会改副本（AGENTS.md 的同类坑）。
	var verts: Array = []
	var normals: Array = []
	var colors: Array = []
	var indices: Array = []
	# 顶点色是**乘法系数**（1.0 附近），颜色交给 albedo_color + 贴图；
	# 直接把 sRGB 主题色当顶点色会与贴图相乘两次，整块台面会黑成一片。
	var sl := Color(1.0, 0.96, 0.90)
	var gl := grout
	var bl := Color(0.58, 0.54, 0.50)

	# 顶面：先铺一层"砖缝底色"，再按 3.6m 石砖逐块内缩铺石板。
	# 这样远看是整块演武台、近看能数出石砖 —— 与规划期的草地一眼区分。
	_quad_y(verts, normals, colors, indices, x0, z0, x1, z1, 0.0, gl)
	var cell := float(_map.get("stone_cell_m", 3.6))
	var inset := clampf(float(_map.get("stone_inset_m", 0.10)), 0.02, cell * 0.3)
	var nx := maxi(int(ceil((x1 - x0) / cell)), 1)
	var nz := maxi(int(ceil((z1 - z0) / cell)), 1)
	var step_x := (x1 - x0) / float(nx)
	var step_z := (z1 - z0) / float(nz)
	for ix in nx:
		for iz in nz:
			var cx0 := x0 + float(ix) * step_x + inset
			var cx1 := x0 + float(ix + 1) * step_x - inset
			var cz0 := z0 + float(iz) * step_z + inset
			var cz1 := z0 + float(iz + 1) * step_z - inset
			# 每块微差 ±6%（棋盘式石砖的读法：不靠贴图也数得清）
			var h := float((ix * 73856093) ^ (iz * 19349663)) * 0.0000001
			var k := 0.93 + fmod(absf(h), 1.0) * 0.12
			var c := Color(0.90 * k, 0.96 * k, 1.06 * k, 1.0)
			_quad_y(verts, normals, colors, indices, cx0, cz0, cx1, cz1, 0.012, c)

	# 四壁
	_wall(verts, normals, colors, indices, Vector3(x0, 0, z0), Vector3(x1, 0, z0), thickness, sl, Vector3.FORWARD, bl)
	_wall(verts, normals, colors, indices, Vector3(x1, 0, z0), Vector3(x1, 0, z1), thickness, sl, Vector3.RIGHT, bl)
	_wall(verts, normals, colors, indices, Vector3(x1, 0, z1), Vector3(x0, 0, z1), thickness, sl, Vector3.BACK, bl)
	_wall(verts, normals, colors, indices, Vector3(x0, 0, z1), Vector3(x0, 0, z0), thickness, sl, Vector3.LEFT, bl)

	var arrays: Array = []
	arrays.resize(Mesh.ARRAY_MAX)
	arrays[Mesh.ARRAY_VERTEX] = PackedVector3Array(verts)
	arrays[Mesh.ARRAY_NORMAL] = PackedVector3Array(normals)
	arrays[Mesh.ARRAY_COLOR] = PackedColorArray(colors)
	arrays[Mesh.ARRAY_INDEX] = PackedInt32Array(indices)
	var mesh := ArrayMesh.new()
	mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arrays)
	var mat := _stone_material(top)
	mat.vertex_color_use_as_albedo = true
	mat.vertex_color_is_srgb = false
	mesh.surface_set_material(0, mat)
	var mi := MeshInstance3D.new()
	mi.name = "Plateau"
	mi.mesh = mesh
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_ON
	add_child(mi)
	_plateau_y = 0.0
	print("[battle-terrain] plateau verts=%d idx=%d aabb=%s" % [
		verts.size(), indices.size(), str(mesh.get_aabb())])


## 一个朝上的水平四边形（两条三角形），顶点色统一。
func _quad_y(verts: Array, normals: Array,
		colors: Array, indices: Array,
		x0: float, z0: float, x1: float, z1: float, y: float, col: Color) -> void:
	var base := verts.size()
	verts.append(Vector3(x0, y, z0))
	verts.append(Vector3(x1, y, z0))
	verts.append(Vector3(x1, y, z1))
	verts.append(Vector3(x0, y, z1))
	for i in 4:
		normals.append(Vector3.UP)
		colors.append(col)
	# Godot 正面 = 顺时针：俯视时 左上→右上→右下 才是 +Y 面。
	indices.append_array([base + 0, base + 1, base + 2, base + 0, base + 2, base + 3])


func _wall(verts: Array, normals: Array, colors: Array,
		indices: Array, a: Vector3, b: Vector3, depth: float,
		top_col: Color, normal: Vector3, bottom_col: Color) -> void:
	var base := verts.size()
	var down := Vector3(0.0, -depth, 0.0)
	verts.append(a)
	verts.append(b)
	verts.append(b + down)
	verts.append(a + down)
	for i in 4:
		normals.append(normal)
	colors.append(top_col)
	colors.append(top_col)
	colors.append(bottom_col)
	colors.append(bottom_col)
	indices.append_array([base + 0, base + 1, base + 2, base + 0, base + 2, base + 3])


## 石面材质：裂纹泥地贴图三平面铺 + 顶点色染色（灰褐石面，与规划草地明确区分）。
func _stone_material(tint: Color) -> StandardMaterial3D:
	var m := StandardMaterial3D.new()
	m.albedo_texture = _stone_texture()
	m.uv1_triplanar = true
	m.uv1_scale = Vector3(0.20, 0.20, 0.20)
	m.albedo_color = tint
	m.vertex_color_use_as_albedo = true
	m.vertex_color_is_srgb = false
	m.roughness = float(_map.get("roughness", 0.96))
	m.metallic = 0.0
	m.specular_mode = BaseMaterial3D.SPECULAR_DISABLED
	return m


## 程序化石面：细砂噪点 + 少量深色斑点 + 低频暖冷起伏。
## 为什么不用现成贴图：裂纹泥地是棕色、rock_albedo 是黑线稿，
## 两者在大面积台地上不是"灰褐石砖"而是"巧克力"或"涂鸦"。
## 128×128 运行时生成一次，成本可忽略，且完全由 map 数据控制色调。
func _stone_texture() -> ImageTexture:
	var n := 128
	var img := Image.create(n, n, false, Image.FORMAT_RGB8)
	var rng := RandomNumberGenerator.new()
	rng.seed = 20261128
	for y in n:
		for x in n:
			var u := float(x) / float(n)
			var v := float(y) / float(n)
			var low := sin(u * 6.283 * 2.0 + 1.3) * 0.020 + sin(v * 6.283 * 3.0) * 0.016
			var grain := rng.randf_range(-0.045, 0.045)
			var k := 0.72 + low + grain
			if rng.randf() < 0.018:
				k -= 0.12
			img.set_pixel(x, y, Color(k, k * 0.985, k * 0.95))
	return ImageTexture.create_from_image(img)


# ===========================================================================
# 外围暗土裙边：台面之外永远有地，任何机位都不露虚空
# ===========================================================================
func _build_skirt() -> void:
	var size := float(_map.get("skirt_size_m", 160.0))
	var plane := PlaneMesh.new()
	plane.size = Vector2(size, size)
	var mi := MeshInstance3D.new()
	mi.name = "Skirt"
	mi.mesh = plane
	var m := StandardMaterial3D.new()
	m.albedo_color = _c("skirt_color", "#463C31")
	m.roughness = 1.0
	m.specular_mode = BaseMaterial3D.SPECULAR_DISABLED
	mi.material_override = m
	mi.position = Vector3(_rect.get_center().x, -float(_map.get("thickness", 2.4)) + 0.02,
		_rect.get_center().y)
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(mi)


## 台面中央的演武圈：两条同心细环 + 十字刻线，读作"演武场"而不是荒地。
func _build_ring() -> void:
	var c := _rect.get_center()
	var radius := minf(_rect.size.x, _rect.size.y) * 0.23
	var col := _c("ring_color", "#B7A585")
	col.a = 0.09
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	_flat_ring(st, c.x, c.y, radius, radius - 0.22, 0.02, col)
	_flat_ring(st, c.x, c.y, radius * 0.52, radius * 0.52 - 0.12, 0.02, col)
	_flat_band(st, c.x, c.y, radius, 0.07, 0.02, col)
	var mi := MeshInstance3D.new()
	mi.name = "DuelRing"
	mi.mesh = st.commit()
	mi.material_override = _unshaded()
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(mi)


# ===========================================================================
# 石栏：四边矮石条 + 等距石柱（简洁环境框定）
# ===========================================================================
func _build_rails() -> void:
	var h := float(_map.get("rail_height_m", 1.15))
	var w := float(_map.get("rail_width_m", 0.95))
	var gap := float(_map.get("rail_gap_m", 2.2))
	var col := _c("rail_color", "#7C7365")
	var cap_col := _c("rail_cap_color", "#A79A82")
	var x0 := _rect.position.x - gap
	var x1 := _rect.end.x + gap
	var z0 := _rect.position.y - gap
	var z1 := _rect.end.y + gap
	var holder := Node3D.new()
	holder.name = "Rails"
	add_child(holder)
	_add_box(holder, Vector3((x0 + x1) * 0.5, h * 0.5, z0), Vector3(x1 - x0, h, w), col)
	_add_box(holder, Vector3((x0 + x1) * 0.5, h * 0.5, z1), Vector3(x1 - x0, h, w), col)
	_add_box(holder, Vector3(x0, h * 0.5, (z0 + z1) * 0.5), Vector3(w, h, z1 - z0), col)
	_add_box(holder, Vector3(x1, h * 0.5, (z0 + z1) * 0.5), Vector3(w, h, z1 - z0), col)
	# 柱头压条（亮一档，读得出"石栏"而不是"四面墙"）
	_add_box(holder, Vector3((x0 + x1) * 0.5, h + 0.08, z0), Vector3(x1 - x0, 0.16, w * 1.25), cap_col)
	_add_box(holder, Vector3((x0 + x1) * 0.5, h + 0.08, z1), Vector3(x1 - x0, 0.16, w * 1.25), cap_col)
	_add_box(holder, Vector3(x0, h + 0.08, (z0 + z1) * 0.5), Vector3(w * 1.25, 0.16, z1 - z0), cap_col)
	_add_box(holder, Vector3(x1, h + 0.08, (z0 + z1) * 0.5), Vector3(w * 1.25, 0.16, z1 - z0), cap_col)
	_rails = 4
	var nx := int(ceil((x1 - x0) / RAIL_POST_STEP))
	var nz := int(ceil((z1 - z0) / RAIL_POST_STEP))
	for i in nx + 1:
		var x := lerpf(x0, x1, float(i) / float(maxi(nx, 1)))
		_add_box(holder, Vector3(x, (h + 0.55) * 0.5, z0), Vector3(0.55, h + 0.55, 0.55), col)
		_add_box(holder, Vector3(x, (h + 0.55) * 0.5, z1), Vector3(0.55, h + 0.55, 0.55), col)
		_posts += 2
	for j in nz + 1:
		var z := lerpf(z0, z1, float(j) / float(maxi(nz, 1)))
		_add_box(holder, Vector3(x0, (h + 0.55) * 0.5, z), Vector3(0.55, h + 0.55, 0.55), col)
		_add_box(holder, Vector3(x1, (h + 0.55) * 0.5, z), Vector3(0.55, h + 0.55, 0.55), col)
		_posts += 2


# ===========================================================================
# 战旗：两侧各 3 面（玩家蓝 / 敌方红），旗面是双面 quad，迎镜头
# ===========================================================================
func _build_banners() -> void:
	var count := int(_map.get("banner_count", 3))
	var h := float(_map.get("banner_height_m", 5.2))
	var w := float(_map.get("banner_width_m", 2.2))
	var pole_col := _c("banner_pole_color", "#2B2620")
	var player_col := _c("banner_player_color", "#3F7FD0")
	var enemy_col := _c("banner_enemy_color", "#C74436")
	var holder := Node3D.new()
	holder.name = "Banners"
	add_child(holder)
	var z0 := _rect.position.y
	var z1 := _rect.end.y
	for i in count:
		var t := (float(i) + 1.0) / (float(count) + 1.0)
		var z := lerpf(z0 + _rect.size.y * 0.16, z1 - _rect.size.y * 0.16, t)
		_banner(holder, Vector3(_rect.position.x - 1.6, 0.0, z), h, w, pole_col, player_col, 90.0)
		_banner(holder, Vector3(_rect.end.x + 1.6, 0.0, z), h, w, pole_col, enemy_col, -90.0)
		_banners += 2


func _banner(parent: Node3D, at: Vector3, h: float, w: float,
		pole_col: Color, cloth_col: Color, yaw_deg: float) -> void:
	var pole := CylinderMesh.new()
	pole.top_radius = 0.07
	pole.bottom_radius = 0.10
	pole.height = h
	var pm := MeshInstance3D.new()
	pm.mesh = pole
	var pmat := StandardMaterial3D.new()
	pmat.albedo_color = pole_col
	pmat.roughness = 0.8
	pm.material_override = pmat
	pm.position = at + Vector3(0.0, h * 0.5, 0.0)
	parent.add_child(pm)

	var cloth := QuadMesh.new()
	cloth.size = Vector2(w, h * 0.42)
	var cm := MeshInstance3D.new()
	cm.mesh = cloth
	var cmat := StandardMaterial3D.new()
	cmat.albedo_color = cloth_col
	cmat.cull_mode = BaseMaterial3D.CULL_DISABLED
	cmat.roughness = 0.92
	cmat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	cm.material_override = cmat
	cm.position = at + Vector3(0.0, h * 0.70, 0.0)
	cm.rotation_degrees = Vector3(0.0, yaw_deg, 0.0)
	parent.add_child(cm)


# ===========================================================================
# 小工具
# ===========================================================================
func _add_box(parent: Node3D, center: Vector3, size: Vector3, col: Color) -> void:
	var box := BoxMesh.new()
	box.size = size
	var mi := MeshInstance3D.new()
	mi.mesh = box
	var m := StandardMaterial3D.new()
	m.albedo_color = col
	m.roughness = 0.94
	m.specular_mode = BaseMaterial3D.SPECULAR_DISABLED
	mi.material_override = m
	mi.position = center
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_ON
	parent.add_child(mi)


func _unshaded() -> StandardMaterial3D:
	var m := StandardMaterial3D.new()
	m.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	m.vertex_color_use_as_albedo = true
	m.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	m.cull_mode = BaseMaterial3D.CULL_DISABLED
	return m


func _flat_ring(st: SurfaceTool, x: float, z: float, r_out: float, r_in: float,
		y: float, col: Color) -> void:
	var seg := 64
	for i in seg:
		var a0 := TAU * float(i) / float(seg)
		var a1 := TAU * float(i + 1) / float(seg)
		var o0 := Vector3(x + cos(a0) * r_out, y, z + sin(a0) * r_out)
		var o1 := Vector3(x + cos(a1) * r_out, y, z + sin(a1) * r_out)
		var i0 := Vector3(x + cos(a0) * r_in, y, z + sin(a0) * r_in)
		var i1 := Vector3(x + cos(a1) * r_in, y, z + sin(a1) * r_in)
		_tri(st, o0, o1, i1, col)
		_tri(st, o0, i1, i0, col)


func _flat_band(st: SurfaceTool, x: float, z: float, radius: float, width: float,
		y: float, col: Color) -> void:
	_flat_ring(st, x, z, radius, radius - width, y, col)


func _tri(st: SurfaceTool, a: Vector3, b: Vector3, c: Vector3, col: Color) -> void:
	st.set_color(col)
	st.set_normal(Vector3.UP)
	st.add_vertex(a)
	st.set_color(col)
	st.set_normal(Vector3.UP)
	st.add_vertex(b)
	st.set_color(col)
	st.set_normal(Vector3.UP)
	st.add_vertex(c)
