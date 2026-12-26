extends Node3D
## 职责：**《青绿丘陵》战场舞台**（2026-12-12 G-2；2026-12-25 ENV_ART_REFORGE_01 环境重铸）——
##       战斗期唯一地面与摆件层。
## 属于：Screens/world/battle（表现层；由 `中立战斗场景.gd` 实例化，挂名 `terrain` 保持旧接口）
##
## 2026-12-25 换血（旧 崖壁/灌木/遗迹/ProcTree/ProcProp 全部退场，文件保留作回滚点）：
##   · 地面 = 一整块 PlaneMesh（Y=0）+ 迁移后的 `stage_ground.gdshader`（stage_mode = 1）：
##     Grass/Dry/Wet 三层 PBR；外翼伪坡地裸土、破损行军古道（Dry）、外圈低地湿土（Wet）；
##   · 岩石 = R01A（露头 Crown/Strike/Shoal 与 ROCK_B 在围合环上交替；单体 ROCK_A/C；
##             岩脚 Chip/Flake 碎石）—— 原点=地面，负 Y 埋入由模型自带，y 恒 0；
##   · 树木 = F00C（Oak/Fir）在外圈成簇，缩放 0.60~0.82 × tree_scale_mult；
##   · 草丛 = G01A 五变体 MultiMesh（EnvGrassField）：岩石/树根/战旗底座硬禁区；
##             战场矩形（中央作战带）只做**克制区**（低密度 + 小缩放），外圈/岩脚/树根成簇加密；
##   · 全部摆件只做视觉：没有任何物理体/导航体 —— 单兵寻路在 Model 的 XZ lane 里，
##     视觉与玩法同步 = 摆件硬隔离在行军带（|z| ≤ 10m）与战场矩形之外，零穿模/零卡位。
##
## 纪律（P0 / 战斗平地铁律）：
##   · **作战区必须 Y = 0 绝对平整**（`height_at()` 恒 0，Model 的平面假设不变）；
##   · 一切数值来自 `StageVariantConfig`（.tres）；本文件只留结构性规则常量；
##   · 半透明草/树/岩都在战场矩形之外；中央带只有克制短草 —— 1.72~1.75m 方块兵始终是画面主体。

## 地面整块尺寸的下限（米）：镜头拉到最远（wide 机位 ~110m）也不许露边。
const GROUND_MIN_W := 460.0
const GROUND_MIN_H := 340.0
## 行军带半宽（米）：单兵折排后最多铺到 |z| ≈ 8.6，这里留 1.4m 硬余量（岩/树绝不进带）。
const MARCH_HALF_Z := 10.0
## 每条部署线各两面阵营旗（沿用旧演武台的读法：玩家蓝 / 敌方红）。
const BANNER_PER_SIDE := 2
## F00C 树基准缩放区间（6.18~6.95m → 3.7~5.7m，微缩林带；再乘 variant.tree_scale_mult）。
const TREE_SCALE := Vector2(0.60, 0.82)
## 岩石/露头基准缩放区间（R01A 单体/组合再乘）。
const OUTCROP_SCALE := Vector2(0.86, 1.08)
## 围合环上两件露头之间的最小间距（米）：防叠模。
const RING_MIN_GAP := 4.2

var _rect := Rect2()
var _stage_rect := Rect2()
var _deploy_player := 0.0
var _deploy_enemy := 0.0
var _variant: StageVariantConfig = null
var _theme: StageThemeConfig = null
var _mat: ShaderMaterial = null

var _rocks := 0
var _pebbles := 0
var _trees := 0
var _grass := 0
var _grass_batches := 0
var _banners := 0
var _rock_nodes: Array[Node3D] = []
var _tree_nodes: Array[Node3D] = []
var _pebble_nodes: Array[Node3D] = []
var _grass_field: EnvGrassField = null
var _ring_back_x := 0.0
var _ring_front_x := 0.0
var _ring_side_z := 0.0
var _tree_back_x := 0.0
var _tree_front_x := 0.0
var _tree_side_z := 0.0
var _probe := "stage=0"


## ctx: rect / stage_rect / deploy_player / deploy_enemy / variant / battlefield
func build(ctx: Dictionary) -> void:
	_rect = ctx.get("rect", Rect2())
	_stage_rect = ctx.get("stage_rect", _rect)
	_deploy_player = float(ctx.get("deploy_player", _rect.position.x))
	_deploy_enemy = float(ctx.get("deploy_enemy", _rect.end.x))
	_variant = ctx.get("variant", null) as StageVariantConfig
	if _variant != null:
		_theme = _variant.theme
	_compute_rings()
	_build_ground()
	_build_banners()
	_build_rocks()
	_build_trees()
	_build_pebbles()
	_build_grass()
	preload("TableFrame.gd").new().build(self, _rect, true)
	_probe = "stage=1 mode=1 variant=%s shader=%d tex=%d rock=%d pebble=%d tree=%d grass=%d batches=%d banner=%d y=%.2f glued=no" % [
		_variant.variant_id if _variant != null else "-",
		1 if _mat != null else 0, _theme.texture_count() if _theme != null else 0,
		_rocks, _pebbles, _trees, _grass, _grass_batches, _banners, 0.0]
	print("[battle-stage] %s" % _probe)


# ===========================================================================
# 旧接口：单兵层 / 血条层 / 镜头都按 `height_at` 取地面高度
# ===========================================================================
## 作战区绝对平整：Model 的所有坐标都假设 Y = 0。
func height_at(_x: float, _z: float) -> float:
	return 0.0


func is_flat(_x: float, _z: float) -> bool:
	return true


## 自检/截图探针（`--check` 与 `--shot` 读它，不读源码）。
func probe() -> String:
	return _probe


## 规划期同款入口名：`演兵场.gd` 用 material_report；这里保持同名，上层零改动。
func material_report() -> String:
	return _probe


## 本场实际使用的变体 id（截图/自检读运行时真值）。
func variant_id() -> String:
	return _variant.variant_id if _variant != null else ""


func grass_field() -> EnvGrassField:
	return _grass_field


# ===========================================================================
# 围合环几何（世界米）：露头环贴战场外沿，树环再外扩一圈
# ===========================================================================
func _compute_rings() -> void:
	var back := _num("ring_back_m", 18.0)
	var front := _num("ring_front_m", 18.0)
	var side := _num("ring_side_m", 16.0)
	_ring_back_x = maxf(_deploy_player, _deploy_enemy) + back
	_ring_front_x = minf(_deploy_player, _deploy_enemy) - front
	_ring_side_z = side
	_tree_back_x = maxf(_deploy_player, _deploy_enemy) + _num("tree_ring_back_m", 28.0)
	_tree_front_x = minf(_deploy_player, _deploy_enemy) - _num("tree_ring_front_m", 28.0)
	_tree_side_z = _num("tree_ring_side_m", 22.0)


# ===========================================================================
# 地面：一整块 PlaneMesh（Y = 0）+ stage_ground.gdshader（stage_mode = 1）
# ===========================================================================
func _build_ground() -> void:
	var plane := PlaneMesh.new()
	plane.size = Vector2(
		maxf(_stage_rect.size.x + 240.0, GROUND_MIN_W),
		maxf(_stage_rect.size.y + 240.0, GROUND_MIN_H))
	var mi := MeshInstance3D.new()
	mi.name = "StageGround"
	mi.mesh = plane
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	mi.position = Vector3(_stage_rect.get_center().x, 0.0, _stage_rect.get_center().y)
	var base: Material = _theme.ground_material if _theme != null else null
	if base is ShaderMaterial:
		_mat = (base as ShaderMaterial).duplicate(true) as ShaderMaterial
	if _mat == null:
		var std := StandardMaterial3D.new()
		std.albedo_color = Color(0.30, 0.36, 0.24)
		std.roughness = 0.95
		std.specular_mode = BaseMaterial3D.SPECULAR_DISABLED
		mi.material_override = std
		push_warning("[battle-stage] stage_ground material missing")
	else:
		_apply_ground_uniforms()
		mi.material_override = _mat
	add_child(mi)


func _apply_ground_uniforms() -> void:
	if _mat == null:
		return
	_mat.set_shader_parameter("stage_mode", 1)
	_mat.set_shader_parameter("tile_size_m", _theme.tile_size_m if _theme != null else 7.0)
	_mat.set_shader_parameter("tex_tile_m", _theme.tex_tile_m if _theme != null else 4.0)
	var c := _rect.get_center()
	_mat.set_shader_parameter("stage_center", Vector2(c.x, c.y))
	_mat.set_shader_parameter("stage_half", Vector2(
		maxf(_rect.size.x * 0.5, 1.0), maxf(_rect.size.y * 0.5, 1.0)))
	# 6 张 PBR 贴图：主题级唯一真值（模板里已绑，这里再显式绑一次，
	# 让"换主题只换 .tres"在运行时也成立，不依赖模板被谁改过）。
	if _theme != null:
		_mat.set_shader_parameter("tex_grass_base", _theme.tex_grass_base)
		_mat.set_shader_parameter("tex_grass_orm", _theme.tex_grass_orm)
		_mat.set_shader_parameter("tex_dry_base", _theme.tex_dry_base)
		_mat.set_shader_parameter("tex_dry_orm", _theme.tex_dry_orm)
		_mat.set_shader_parameter("tex_wet_base", _theme.tex_wet_base)
		_mat.set_shader_parameter("tex_wet_orm", _theme.tex_wet_orm)
	if _variant != null:
		var overrides := _variant.ground_uniforms()
		for key in overrides:
			_mat.set_shader_parameter(StringName(String(key)), overrides[key])


# ===========================================================================
# 岩石：露头环（Crown/Strike/Shoal 与 ROCK_B 交替）+ 单体 ROCK_A/C + 岩脚碎石
# ===========================================================================
func _build_rocks() -> void:
	if _theme == null:
		return
	var holder := Node3D.new()
	holder.name = "Rocks"
	add_child(holder)
	var rng := _rng(11)
	var want := maxi(int(_num("outcrop_count", 9)), 0)
	# ① 露头环：前 / 后（沿 Z）+ 左右两翼（沿 X）三条边按 3:3:4 比例分
	var n_back := maxi(int(round(float(want) * 0.28)), 0)
	var n_front := maxi(int(round(float(want) * 0.28)), 0)
	var n_side := maxi(want - n_back - n_front, 0)
	var kinds: Array[PackedScene] = [_theme.prop_rock_outcrop_a, _theme.prop_rock_large,
		_theme.prop_rock_outcrop_b, _theme.prop_rock_large, _theme.prop_rock_outcrop_c]
	var k_i := 0
	# 敌方侧（屏幕右 / +X）
	k_i = _ring_line(holder, rng, kinds, k_i, n_back, _ring_back_x, true)
	# 玩家侧（屏幕左 / -X）
	k_i = _ring_line(holder, rng, kinds, k_i, n_front, _ring_front_x, true)
	# 两翼（屏幕上下沿 / ±Z）：每翼一半
	var n_top := int(ceil(float(n_side) * 0.5))
	var n_bottom := maxi(n_side - n_top, 0)
	# 两翼沿 X 从 player→enemy 拉开，避开四角（角上已有前后排）
	k_i = _ring_line_span(holder, rng, kinds, k_i, n_top, _ring_side_z, _ring_front_x + 3.0, _ring_back_x - 3.0, false)
	k_i = _ring_line_span(holder, rng, kinds, k_i, n_bottom, -_ring_side_z, _ring_front_x + 3.0, _ring_back_x - 3.0, false)

	# ② 单体岩 ROCK_A / ROCK_C：环带内随机（硬拒行军带与战场矩形内）
	var singles := maxi(int(_num("rock_count", 14)), 0)
	var made := 0
	var tries := singles * 24
	var i := 0
	while made < singles and i < tries:
		i += 1
		var p := _ring_sample(rng, 2.0, 5.0)
		if _blocked_for_prop(p, 1.5):
			continue
		var ps: PackedScene = _theme.prop_rock_small if rng.randf() < 0.55 else _theme.prop_rock_medium
		if ps == null:
			continue
		var inst := EnvReforge.place(holder, ps, p.x, p.y, rng.randf_range(0.0, 360.0),
			rng.randf_range(0.82, 1.08), "Rock_%d" % _rocks)
		if inst == null:
			continue
		_rock_nodes.append(inst)
		_rocks += 1
		made += 1


## 沿一条固定 X 的线（along_z=true，Z 跨度 ±ring_side）或固定 Z 的线（along_z=false，
## X 跨度 ring_front..ring_back）均匀摆露头，带轻微抖动。
func _ring_line(parent: Node3D, rng: RandomNumberGenerator, kinds: Array[PackedScene], k_start: int,
		count: int, fixed: float, along_z: bool) -> int:
	var from := 0.0
	var to := 0.0
	if along_z:
		from = -_ring_side_z + 1.5
		to = _ring_side_z - 1.5
	else:
		from = _ring_front_x + 3.0
		to = _ring_back_x - 3.0
	return _ring_line_span(parent, rng, kinds, k_start, count, fixed, from, to, along_z)


func _ring_line_span(parent: Node3D, rng: RandomNumberGenerator, kinds: Array[PackedScene],
		k_start: int, count: int, fixed: float, from: float, to: float, along_z: bool) -> int:
	if count <= 0 or kinds.is_empty() or absf(to - from) < 0.5:
		return k_start
	var span := to - from
	var step := span / float(count)
	var k := k_start
	for i in count:
		var t := from + step * (float(i) + 0.5) + rng.randf_range(-step * 0.18, step * 0.18)
		var p := Vector2(fixed + rng.randf_range(-1.6, 1.6), t) if along_z \
			else Vector2(t, fixed + rng.randf_range(-1.6, 1.6))
		var ps: PackedScene = kinds[k % kinds.size()]
		k += 1
		if ps == null:
			continue
		var inst := EnvReforge.place(parent, ps, p.x, p.y, rng.randf_range(0.0, 360.0),
			rng.randf_range(OUTCROP_SCALE.x, OUTCROP_SCALE.y), "Outcrop_%d" % _rocks)
		if inst == null:
			continue
		_rock_nodes.append(inst)
		_rocks += 1
	return k


# ===========================================================================
# 树：F00C Oak / Fir 在树环带成簇（外圈，不进战场矩形）
# ===========================================================================
func _build_trees() -> void:
	if _theme == null or (_theme.prop_tree_oak == null and _theme.prop_tree_fir == null):
		return
	var holder := Node3D.new()
	holder.name = "Trees"
	add_child(holder)
	var rng := _rng(37)
	var want := int(round(_num("tree_count", 16) * _num("tree_density", 1.0)))
	var mult := _num("tree_scale_mult", 1.0)
	var made := 0
	var tries := want * 30
	var i := 0
	var placed: Array[Vector2] = []
	while made < want and i < tries:
		i += 1
		var p := _tree_sample(rng)
		# 与已摆树的树干最小间距 2.6m（树冠可交叠成林，树干不叠）
		var too_close := false
		for q in placed:
			if q.distance_to(p) < 2.6:
				too_close = true
				break
		if too_close:
			continue
		var use_oak := rng.randf() < 0.55
		var ps: PackedScene = _theme.prop_tree_oak if use_oak else _theme.prop_tree_fir
		if ps == null:
			ps = _theme.prop_tree_fir if use_oak else _theme.prop_tree_oak
		if ps == null:
			continue
		var s := rng.randf_range(TREE_SCALE.x, TREE_SCALE.y) * mult
		var inst := EnvReforge.place(holder, ps, p.x, p.y, rng.randf_range(0.0, 360.0), s,
			"Tree_%d" % _trees)
		if inst == null:
			continue
		_tree_nodes.append(inst)
		placed.append(p)
		_trees += 1
		made += 1


# ===========================================================================
# 碎石：Chip / Flake —— 岩脚与树根附近 + 环带随机
# ===========================================================================
func _build_pebbles() -> void:
	if _theme == null:
		return
	var holder := Node3D.new()
	holder.name = "Pebbles"
	add_child(holder)
	var rng := _rng(59)
	var want := maxi(int(_num("pebble_count", 22)), 0)
	var made := 0
	var anchors: Array[Node3D] = []
	for n in _rock_nodes:
		anchors.append(n)
	for n in _tree_nodes:
		anchors.append(n)
	var i := 0
	var tries := want * 16
	while made < want and i < tries:
		i += 1
		var p := Vector2.ZERO
		if not anchors.is_empty() and rng.randf() < 0.62:
			var a := anchors[rng.randi_range(0, anchors.size() - 1)]
			var ang := rng.randf_range(0.0, TAU)
			var rad := rng.randf_range(1.7, 2.9)
			p = Vector2(a.position.x + cos(ang) * rad, a.position.z + sin(ang) * rad)
		else:
			p = _ring_sample(rng, 1.0, 4.0)
		if _blocked_for_prop(p, 0.5):
			continue
		var use_chip := rng.randf() < 0.5
		var ps: PackedScene = _theme.prop_rock_chip if use_chip else _theme.prop_rock_flake
		if ps == null:
			ps = _theme.prop_rock_flake if use_chip else _theme.prop_rock_chip
		if ps == null:
			continue
		var inst := EnvReforge.place(holder, ps, p.x, p.y, rng.randf_range(0.0, 360.0),
			rng.randf_range(0.85, 1.25), "Pebble_%d" % _pebbles)
		if inst == null:
			continue
		_pebble_nodes.append(inst)
		_pebbles += 1
		made += 1


# ===========================================================================
# 草丛：G01A 五变体 MultiMesh —— 战场矩形做克制区，环带/岩脚/树根成簇
# ===========================================================================
func _build_grass() -> void:
	if _theme == null or _theme.grass_variants.is_empty():
		return
	var field := EnvGrassField.new()
	field.name = "GrassField"
	field.variant_scenes = _theme.grass_variants
	field.grass_density_mult = _num("grass_density", 1.0)
	field.grass_scale_range = Vector2(0.92, 1.58)
	field.base_count = int(_num("grass_base_count", 900))
	field.cluster_count = int(_num("grass_cluster_count", 10))
	field.cluster_radius = 2.5
	field.seed_val = int(_num("scatter_seed", 20261212)) + 101
	field.restrain_density = 0.14
	field.restrain_scale = 0.60
	field.wind_strength = 0.05
	field.wind_speed = 1.3
	field.sway_height = 0.5
	field.grass_tint = Color(1, 1, 1)
	field.value_mult = 0.92
	field.cast_shadow = false
	var pad := 8.0
	field.area_rect = Rect2(_ring_front_x - pad, -(_ring_side_z + pad),
		(_ring_back_x + pad) - (_ring_front_x - pad), (_ring_side_z + pad) * 2.0)
	field.restrain_rects = [_rect.grow(0.5)]
	var excl: Array[Rect2] = []
	for n in _rock_nodes:
		if is_instance_valid(n):
			excl.append(EnvReforge.footprint_xz(n).grow(0.15))
	for n in _pebble_nodes:
		if is_instance_valid(n):
			excl.append(EnvReforge.footprint_xz(n).grow(0.10))
	for n in _tree_nodes:
		if is_instance_valid(n):
			var pp := (n as Node3D).position
			excl.append(Rect2(pp.x - 0.95, pp.z - 0.95, 1.9, 1.9))
	field.exclude_rects = excl
	var centers: Array[Vector2] = []
	for n in _rock_nodes:
		if is_instance_valid(n):
			centers.append(Vector2((n as Node3D).position.x, (n as Node3D).position.z))
	for n in _tree_nodes:
		if is_instance_valid(n):
			centers.append(Vector2((n as Node3D).position.x, (n as Node3D).position.z))
	field.cluster_centers = centers
	field.auto_build = false
	add_child(field)
	field.rebuild()
	_grass_field = field
	_grass = field.instance_count()
	_grass_batches = field.batch_count()


# ===========================================================================
# 阵营旗：两条部署线各两面（玩家蓝 / 敌方红），旗面绝不发光
# ===========================================================================
func _build_banners() -> void:
	var holder := Node3D.new()
	holder.name = "Banners"
	add_child(holder)
	var style: Dictionary = preload("res://Screens/world/art/juice_config.gd").config().table
	var pole := Color(style.walnut)
	for i in BANNER_PER_SIDE:
		var z := (-1.0 if i == 0 else 1.0) * float(style.lane_edge)
		_banner(holder, Vector3(_deploy_player+1.6, 0, z), pole, Color("#214E94"), -28)
		_banner(holder, Vector3(_deploy_enemy-1.6, 0, z), pole, Color("#A22C23"), 28)
		_banners += 2


func _banner(parent: Node3D, at: Vector3, pole_col: Color, cloth_col: Color, yaw_deg: float) -> void:
	var h := 3.55
	var w := 1.22
	var pm := MeshInstance3D.new()
	var cylinder := CylinderMesh.new()
	cylinder.top_radius = 0.07
	cylinder.bottom_radius = 0.10
	cylinder.height = h
	pm.mesh = cylinder
	var pmat := StandardMaterial3D.new()
	pmat.albedo_color = pole_col
	pmat.roughness = 0.85
	pmat.specular_mode = BaseMaterial3D.SPECULAR_DISABLED
	pm.material_override = pmat
	pm.position = at + Vector3(0.0, h * 0.5, 0.0)
	pm.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_ON
	parent.add_child(pm)

	var cm := MeshInstance3D.new()
	var cloth := QuadMesh.new()
	cloth.size = Vector2(w, h * 0.40)
	cm.mesh = cloth
	var cmat := StandardMaterial3D.new()
	cmat.albedo_color = cloth_col
	cmat.cull_mode = BaseMaterial3D.CULL_DISABLED
	cmat.roughness = 0.94
	cmat.specular_mode = BaseMaterial3D.SPECULAR_DISABLED
	cm.material_override = cmat
	cm.position = at + Vector3(0.0, h * 0.68, 0.0)
	cm.rotation_degrees = Vector3(0.0, yaw_deg, 0.0)
	cm.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	parent.add_child(cm)
	var brass := StandardMaterial3D.new()
	brass.albedo_color = Color("#D9B55C")
	brass.metallic = 0.47
	brass.roughness = 0.36
	brass.cull_mode = BaseMaterial3D.CULL_DISABLED
	for i in 3:
		var trim := MeshInstance3D.new()
		var applique := QuadMesh.new()
		applique.size = [Vector2(w,.085),Vector2(.38,.38),Vector2(w,.07)][i]
		applique.material = brass
		trim.mesh = applique
		trim.position = Vector3(0,[h*.18,0.0,-h*.16][i],.018)
		if i == 1:
			trim.rotation.z = PI/4
		cm.add_child(trim)
	var finial := MeshInstance3D.new()
	var cap := SphereMesh.new()
	cap.radius = .145
	cap.height = .34
	cap.radial_segments = 8
	cap.rings = 4
	cap.material = brass
	finial.mesh = cap
	finial.position.y = h*.32
	cm.add_child(finial)


# ===========================================================================
# 采样 / 禁区小工具
# ===========================================================================
## 硬禁区：整块战场矩形 + 行军带（±MARCH_HALF_Z）—— 任何"会挡路/会穿插"的东西都不进去。
func _banned_rect() -> Rect2:
	return _rect.grow(1.0)


func _banned_margin_rect(margin: float) -> Rect2:
	return _rect.grow(1.0 + margin)


## 该点是否不允许放摆件（战场矩形内 / 行军带 / 离树太近）。
func _blocked_for_prop(p: Vector2, margin: float) -> bool:
	if absf(p.y) < MARCH_HALF_Z + margin:
		return true
	if _banned_margin_rect(margin).has_point(p):
		return true
	for a in _rock_nodes:
		if Vector2(a.position.x, a.position.z).distance_to(p) < 1.9 + margin:
			return true
	for a in _tree_nodes:
		if Vector2(a.position.x, a.position.z).distance_to(p) < 1.6 + margin:
			return true
	return false


## 在围合环带（环线 ±band 米）上随机采样一点。
func _ring_sample(rng: RandomNumberGenerator, band_in: float, band_out: float) -> Vector2:
	var side := rng.randi_range(0, 3)
	var off := rng.randf_range(-band_in, band_out)
	match side:
		0:
			return Vector2(_ring_back_x + off, rng.randf_range(-_ring_side_z, _ring_side_z))
		1:
			return Vector2(_ring_front_x - off, rng.randf_range(-_ring_side_z, _ring_side_z))
		2:
			return Vector2(rng.randf_range(_ring_front_x, _ring_back_x), _ring_side_z + off)
		_:
			return Vector2(rng.randf_range(_ring_front_x, _ring_back_x), -_ring_side_z - off)


## 树环带采样：只落在战场矩形之外（树环更外扩）。近相机下沿（z > side+10）不种大树。
func _tree_sample(rng: RandomNumberGenerator) -> Vector2:
	for _k in 24:
		var side := rng.randi_range(0, 3)
		var px := 0.0
		var pz := 0.0
		match side:
			0:
				px = _tree_back_x + rng.randf_range(0.0, 14.0)
				pz = rng.randf_range(-_tree_side_z - 12.0, _tree_side_z + 12.0)
			1:
				px = _tree_front_x - rng.randf_range(0.0, 14.0)
				pz = rng.randf_range(-_tree_side_z - 12.0, _tree_side_z + 12.0)
			2:
				px = rng.randf_range(_tree_front_x, _tree_back_x)
				pz = _tree_side_z + rng.randf_range(0.0, 12.0)
			_:
				px = rng.randf_range(_tree_front_x, _tree_back_x)
				pz = -_tree_side_z - rng.randf_range(0.0, 12.0)
		# 硬性同步：只禁行军带（|z| ≤ MARCH_HALF_Z + 2），树可以长在战场纵深后方
		# （|z| ≥ tree_ring_side_m）当围合背景 —— 单位永远走不到那里。
		if absf(pz) < MARCH_HALF_Z + 2.0:
			continue
		# 前后两侧（X 环）已在战场矩形之外；保险再拒一次部署线包络。
		if px > _rect.position.x and px < _rect.end.x and absf(pz) < MARCH_HALF_Z + 4.0:
			continue
		return Vector2(px, pz)
	return Vector2(_tree_back_x + 6.0, rng.randf_range(-_tree_side_z, _tree_side_z))


## 变体数值读取：变体为空时退回到"中性默认"（不是调参，是兜底）。
func _num(key: String, fallback: float) -> float:
	if _variant == null:
		return fallback
	return float(_variant.get(key) if _variant.get(key) != null else fallback)


func _rng(salt: int) -> RandomNumberGenerator:
	var r := RandomNumberGenerator.new()
	r.seed = int(_num("scatter_seed", 20261212)) + salt
	return r
