extends Node3D
## 职责：**《青绿丘陵》战场舞台**（2026-12-12 Baton G-2）—— 战斗期唯一地面与摆件层。
## 属于：Screens/world/battle（表现层；由 `中立战斗场景.gd` 实例化，挂名 `terrain` 保持旧接口）
##
## 为什么原地替换旧的 战斗地形.gd（石砖演武台 + 石栏 + 战旗）：
##   · 旧台面是"灰褐石砖台地"，与规划期的青绿草地是两套画风，换场景像换了个游戏；
##   · 现在地面 = **一整块 PlaneMesh（Y = 0）+ 4 通道舞台地面材质（stage_mode = 1）**，
##     与规划校场共用同一份 `stage_ground.gdshader`，只有模式与 uniform 不同；
##   · 崖壁 / 灌木 / 树 / 遗迹全部来自 `StageThemeConfig` 的摆件池，撒点种子与密度来自
##     `StageVariantConfig` —— 换天气只换 .tres，本文件一行不动。
##
## 纪律（P0 / 战斗平地铁律）：
##   · **作战区必须 Y = 0 绝对平整**（`height_at()` 恒 0，Model 的平面假设不变）；
##   · 崖壁底部延展到 y = -0.30m（资产自带），直接坐在 y = 0 的地面上 → 任何机位都没有接缝；
##   · 近相机下沿（|z| ≥ bush_edge_z）只许摆 `hills_bush_low`（高 0.76m ≤ 0.8m），绝不挡兵；
##   · 树 / 岩石 / 草丛只在围合环与行军带之外撒点，**严禁侵入出生排与寻路区**；
##   · 所有观感数字来自 .tres，本文件只有"规则常量"（低矮件高度上限 / 环带间距）。

## 摆件/撒点全部走全局类名（TreeLibrary / ProcProp / RtsDecorLib / ProcTree）——
## 中文路径不写进 `preload()`：硬路径检查读的是字面量，`\u` 转义在那里会被当成真的路径。

## 低矮摆件的硬上限（米）：写在代码里的是**规则**，不是观感 —— 高过它就是遮挡战场。
const BUSH_MAX_H := 0.8
## 地面整块尺寸的下限（米）：镜头拉到最远（wide 机位 ~110m）也不许露边。
const GROUND_MIN_W := 460.0
const GROUND_MIN_H := 340.0
## 围合环上每段平均多长（米）：摆件按段均匀分布 + 抖动，不排队列。
const RING_SEG_M := 11.0
## 行军带半宽（米）：单兵折排后最多铺到 |z| ≈ 8.6，这里留 1.4m 硬余量。
const MARCH_HALF_Z := 10.0
## 每条部署线各两面阵营旗（沿用旧演武台的读法：玩家蓝 / 敌方红）。
const BANNER_PER_SIDE := 2

var _rect := Rect2()
var _stage_rect := Rect2()
var _deploy_player := 0.0
var _deploy_enemy := 0.0
var _variant: StageVariantConfig = null
var _theme: StageThemeConfig = null
var _mat: ShaderMaterial = null

var _cliffs := 0
var _bushes := 0
var _trees := 0
var _ruins := 0
var _rocks := 0
var _grass := 0
var _banners := 0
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
	_build_ground()
	_build_cliffs()
	_build_bushes()
	_build_nature()
	_build_ruins()
	_build_banners()
	_probe = "stage=1 mode=1 variant=%s shader=%d tex=%d cliff=%d bush=%d tree=%d ruin=%d rock=%d grass=%d banner=%d y=%.2f" % [
		_variant.variant_id if _variant != null else "-",
		1 if _mat != null else 0, _theme.texture_count() if _theme != null else 0,
		_cliffs, _bushes, _trees, _ruins, _rocks, _grass, _banners, 0.0]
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
		# 兜底：材质丢了也要有地（不让玩家掉进虚空），但探针会报 shader=0。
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
	# 模式与尺度：战斗丘陵 = 1；平铺周期跟着主题（唯一真源 7m 单格）。
	_mat.set_shader_parameter("stage_mode", 1)
	_mat.set_shader_parameter("tile_size_m", _theme.tile_size_m if _theme != null else 7.0)
	# 舞台中心/半尺寸 = 战场矩形（rock 的径向兜底与土斑尺度都按它算）。
	var c := _rect.get_center()
	_mat.set_shader_parameter("stage_center", Vector2(c.x, c.y))
	_mat.set_shader_parameter("stage_half", Vector2(
		maxf(_rect.size.x * 0.5, 1.0), maxf(_rect.size.y * 0.5, 1.0)))
	# 5 张底材：主题级唯一真值（模板里已绑，这里再显式绑一次，
	# 让"换主题只换 .tres"在运行时也成立，不依赖模板被谁改过）。
	if _theme != null:
		_mat.set_shader_parameter("tex_grass", _theme.tex_grass)
		_mat.set_shader_parameter("tex_dirt", _theme.tex_dirt)
		_mat.set_shader_parameter("tex_cracked", _theme.tex_cracked)
		_mat.set_shader_parameter("tex_rock", _theme.tex_rock)
		_mat.set_shader_parameter("tex_road", _theme.tex_road)
	if _variant != null:
		var overrides := _variant.ground_uniforms()
		for key in overrides:
			_mat.set_shader_parameter(StringName(String(key)), overrides[key])


# ===========================================================================
# 崖壁围合：敌方侧 / 玩家侧 / 左右两翼，底部坐在 y = 0
# ===========================================================================
func _build_cliffs() -> void:
	if _theme == null:
		return
	if _theme.prop_cliff_large == null and _theme.prop_cliff_medium == null:
		return
	var holder := Node3D.new()
	holder.name = "Cliffs"
	add_child(holder)
	var back := _deploy_enemy + _num("cliff_ring_back", 17.0)
	var front := _deploy_player - _num("cliff_ring_front", 30.0)
	var side := _num("cliff_ring_side", 26.0)
	var rng := _rng(0)
	# ① 敌方侧（屏幕右侧）：巨崖成排 —— 既是围合，也是右侧敌人栏的沉稳背景板。
	_ring_row(holder, _theme.prop_cliff_large, back, side,
		int(_num("cliff_large_count", 10)), rng, true)
	# ② 玩家侧（屏幕左侧）：中崖稀疏一圈（镜头很少看它，但绝不许露空）。
	_ring_row(holder, _theme.prop_cliff_medium, front, side,
		int(_num("cliff_medium_count", 6)), rng, true)
	# ③ 左右两翼：整条地平线必须被崖壁封死（"四角不露空"的根）。
	var row_n := maxi(int(ceil((back - front) / RING_SEG_M)), 4)
	_ring_row(holder, _theme.prop_cliff_large, -side, 0.0, row_n, rng, false, front, back)
	_ring_row(holder, _theme.prop_cliff_large, side, 0.0, row_n, rng, false, front, back)


## 沿一条线摆一排崖壁。`along_z` = true：沿 Z 摆（X 固定 = fixed，Z 范围 ±half）；
## 否则沿 X 摆（Z 固定 = fixed，X 范围 [span_from, span_to]）。
func _ring_row(parent: Node3D, scene: PackedScene, fixed: float, half: float, count: int,
		rng: RandomNumberGenerator, along_z: bool,
		span_from: float = 0.0, span_to: float = 0.0) -> void:
	if scene == null or count <= 0:
		return
	var from := -half
	var to := half
	if not along_z:
		from = span_from
		to = span_to
	if absf(to - from) < 0.1:
		return
	var step := (to - from) / float(count)
	for i in count:
		var inst := scene.instantiate() as Node3D
		if inst == null:
			continue
		inst.name = "Cliff_%d" % i
		var t := from + step * (float(i) + 0.5) + rng.randf_range(-step * 0.22, step * 0.22)
		# 崖壁的"长轴"是本地 X：沿 Z 摆时必须转 90°，否则会横着插进战场。
		var yaw := 90.0 if along_z else 0.0
		yaw += rng.randf_range(-8.0, 8.0)
		var s := rng.randf_range(0.88, 1.08)
		inst.rotation_degrees = Vector3(0.0, yaw, 0.0)
		inst.scale = Vector3(s, s, s)
		# 底部延展到 -0.30m（资产自带）→ 直接坐在 y = 0：既没有缝也不会浮空。
		inst.position = Vector3(fixed, 0.0, t) if along_z else Vector3(t, 0.0, fixed)
		_shadows(inst, true)
		_tint(inst, _num("cliff_tint", 0.64))
		parent.add_child(inst)
		_cliffs += 1


## 崖壁压暗：`hills_cliff_*` 自带材质偏亮偏绿，直接摆进画面会抢主体；
## 逐表面 duplicate 并乘一个明度倍率（不改资产、不改贴图，只改这一场的观感）。
func _tint(root: Node, k: float) -> void:
	if k >= 0.999 or k <= 0.05:
		return
	var stack: Array[Node] = [root]
	while not stack.is_empty():
		var n: Node = stack.pop_back()
		var mi := n as MeshInstance3D
		if mi != null and mi.mesh != null:
			for i in mi.mesh.get_surface_count():
				var src := mi.get_surface_override_material(i)
				if src == null:
					src = mi.mesh.surface_get_material(i)
				if not (src is BaseMaterial3D):
					continue
				var dup := (src as BaseMaterial3D).duplicate() as BaseMaterial3D
				dup.albedo_color = Color(dup.albedo_color.r * k, dup.albedo_color.g * k,
					dup.albedo_color.b * k, dup.albedo_color.a)
				mi.set_surface_override_material(i, dup)
		for c in n.get_children():
			stack.append(c)


# ===========================================================================
# 近相机下沿：低矮灌木（高 <= 0.8m，绝不挡兵）
# ===========================================================================
func _build_bushes() -> void:
	if _theme == null or _theme.prop_bush_low == null:
		return
	var holder := Node3D.new()
	holder.name = "Bushes"
	add_child(holder)
	var edge := _num("bush_edge_z", 11.0)
	var rng := _rng(71)
	var lo := _rect.position.x - 6.0
	var hi := _rect.end.x + 6.0
	for i in int(_num("bush_count", 10)):
		var inst := _theme.prop_bush_low.instantiate() as Node3D
		if inst == null:
			continue
		inst.name = "Bush_%d" % i
		# |z| 一律在 edge 之外：单兵永远走不到那里，视觉上只是画面下沿的点缀。
		var z := edge + rng.randf_range(0.4, 6.0)
		if rng.randf() < 0.42:
			z = -z
		inst.position = Vector3(rng.randf_range(lo, hi), 0.0, z)
		inst.rotation_degrees = Vector3(0.0, rng.randf_range(0.0, 360.0), 0.0)
		var s := rng.randf_range(0.9, 1.55)
		inst.scale = Vector3(s, s, s)
		# 硬上限：量真实 AABB，超了就整体缩到 <= BUSH_MAX_H（不是"差不多就行"）。
		var h := _visual_aabb(inst).size.y * s
		if h > BUSH_MAX_H:
			var k := BUSH_MAX_H / maxf(h, 0.001)
			inst.scale = Vector3(s * k, s * k, s * k)
		_shadows(inst, false)
		holder.add_child(inst)
		_bushes += 1


# ===========================================================================
# 树 / 岩石 / 草丛：只在行军带之外撒点（banned 矩形兜底）
# ===========================================================================
func _build_nature() -> void:
	var holder := Node3D.new()
	holder.name = "Nature"
	add_child(holder)
	var banned := _banned_rects()
	_build_trees(holder, banned)
	_build_scatter(holder, banned)


func _build_scatter(parent: Node3D, banned: Array[Rect2]) -> void:
	var seed_val := int(_num("scatter_seed", 20261212))
	# ① 岩石：只铺崖脚环带（主题三色板），绝不进战场。
	var rock_pal := {}
	if _theme != null:
		rock_pal = ProcProp.rock_palette(_theme.rock_base, _theme.rock_moss, _theme.rock_dirt)
	var side := _num("cliff_ring_side", 26.0)
	var ring := _ring_band(side + 18.0)
	var rock_banned: Array[Rect2] = banned.duplicate()
	rock_banned.append(Rect2(_rect.position - Vector2(side - 2.0, side - 2.0),
		_rect.size + Vector2(side - 2.0, side - 2.0) * 2.0))
	var mmi := RtsDecorLib.scatter(&"rock", ring, int(_num("rock_count", 16)), seed_val + 11,
		Vector2(0.55, 1.15), rock_banned, parent, rock_pal)
	_rocks = mmi.multimesh.instance_count if mmi != null else 0
	# ② 草丛：战场外侧与两条部署线之外（深草层次），行军带仍然禁止。
	var colors: Array = []
	if _theme != null:
		for c in _theme.grass_tint_palette:
			colors.append(c)
	var grass_pal := {"colors": colors} if not colors.is_empty() else {}
	var grass_area := Rect2(_rect.position - Vector2(side, side),
		_rect.size + Vector2(side, side) * 2.0)
	var gmm := RtsDecorLib.scatter(&"grass", grass_area,
		int(round(72.0 * _num("tree_density", 1.0))), seed_val + 23,
		Vector2(0.75, 1.3), banned, parent, grass_pal)
	_grass = gmm.multimesh.instance_count if gmm != null else 0


func _build_trees(parent: Node3D, banned: Array[Rect2]) -> void:
	if _theme == null:
		return
	var seed_val := int(_num("scatter_seed", 20261212))
	var density := _num("tree_density", 1.0)
	var side := _num("cliff_ring_side", 26.0)
	var back := _deploy_enemy + _num("cliff_ring_back", 17.0)
	var front := _deploy_player - _num("cliff_ring_front", 30.0)
	var rng := _rng(37)
	var want := int(round(26.0 * density))
	var made := 0
	var tries := want * 16
	var i := 0
	while made < want and i < tries:
		i += 1
		var x := 0.0
		var z := 0.0
		if rng.randf() < 0.55:
			# 后方 / 前方崖壁的背后：只做"地平线不露空"的兜底。
			z = rng.randf_range(-side - 20.0, side + 20.0)
			x = rng.randf_range(back + 2.0, back + 16.0) if rng.randf() < 0.5 \
				else rng.randf_range(front - 16.0, front - 2.0)
		else:
			# 两翼：|z| 超出围合环，任何机位都压不到战场。
			x = rng.randf_range(front - 8.0, back + 8.0)
			z = rng.randf_range(side + 3.0, side + 22.0) if rng.randf() < 0.5 \
				else rng.randf_range(-side - 22.0, -side - 3.0)
		if _in_any(banned, x, z):
			continue
		var scene: PackedScene = _theme.prop_tree_pine if rng.randf() < 0.5 \
			else _theme.prop_tree_broadleaf
		var tree: Node3D = null
		if scene != null:
			tree = scene.instantiate() as Node3D
		if tree == null:
			# 制作人 G-1 拍板的默认树型：ProcTree(LOWPOLY_FLAT_CLUSTERS)。
			tree = TreeLibrary.build_visual({"id": "tree", "height": rng.randf_range(4.4, 5.6)}, {
				"seed": int(rng.randi() & 0xFFFF),
				"scale": rng.randf_range(0.86, 1.16),
				"yaw": rng.randf_range(0.0, TAU),
				"crown_style": ProcTree.CROWN_LOWPOLY_FLAT_CLUSTERS,
			})
		if tree == null:
			continue
		tree.name = "Tree_%d" % made
		tree.position = Vector3(x, 0.0, z)
		tree.rotation_degrees = Vector3(0.0, rng.randf_range(0.0, 360.0), 0.0)
		_shadows(tree, true)
		parent.add_child(tree)
		made += 1
	_trees = made


## 遗迹里程碑：只在前景侧翼（玩家侧）摆 2~3 组，压住画面下沿的重量。
func _build_ruins() -> void:
	if _theme == null or _theme.prop_ruin_milestone == null:
		return
	var count := int(_num("ruin_count", 0))
	if count <= 0:
		return
	var holder := Node3D.new()
	holder.name = "Ruins"
	add_child(holder)
	var rng := _rng(53)
	for i in count:
		var inst := _theme.prop_ruin_milestone.instantiate() as Node3D
		if inst == null:
			continue
		inst.name = "Ruin_%d" % i
		var t := float(i) / float(maxi(count - 1, 1))
		var z := lerpf(-10.5, 10.5, t) + rng.randf_range(-0.8, 0.8)
		inst.position = Vector3(_deploy_player - rng.randf_range(3.5, 6.5), 0.0, z)
		inst.rotation_degrees = Vector3(0.0, rng.randf_range(-40.0, 40.0), 0.0)
		var s := rng.randf_range(1.0, 1.45)
		inst.scale = Vector3(s, s, s)
		_shadows(inst, true)
		holder.add_child(inst)
		_ruins += 1


# ===========================================================================
# 阵营旗：两条部署线各两面（玩家蓝 / 敌方红），旗面绝不发光
# ===========================================================================
func _build_banners() -> void:
	var holder := Node3D.new()
	holder.name = "Banners"
	add_child(holder)
	var player_col := Color(0.30, 0.62, 1.00)
	var enemy_col := Color(1.00, 0.32, 0.26)
	var pole := Color(0.16, 0.14, 0.12)
	for i in BANNER_PER_SIDE:
		var t := (float(i) + 1.0) / float(BANNER_PER_SIDE + 1)
		var z := lerpf(_rect.position.y + _rect.size.y * 0.30,
			_rect.end.y - _rect.size.y * 0.30, t)
		_banner(holder, Vector3(_deploy_player - 2.4, 0.0, z), pole, player_col, 90.0)
		_banner(holder, Vector3(_deploy_enemy + 2.4, 0.0, z), pole, enemy_col, -90.0)
		_banners += 2


func _banner(parent: Node3D, at: Vector3, pole_col: Color, cloth_col: Color, yaw_deg: float) -> void:
	var h := 5.4
	var w := 2.4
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
	# 旗面**不做自发光**（Glow 阈值 1.20 下会烧成白块），靠漫反射读阵营色。
	cm.material_override = cmat
	cm.position = at + Vector3(0.0, h * 0.68, 0.0)
	cm.rotation_degrees = Vector3(0.0, yaw_deg, 0.0)
	cm.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	parent.add_child(cm)


# ===========================================================================
# 小工具
# ===========================================================================
## 撒点禁区：整块行军带（两条部署线之间 + 折排纵深余量）。绝不许有东西长在里面。
func _banned_rects() -> Array[Rect2]:
	var x0 := minf(_deploy_player, _deploy_enemy) - 10.0
	var x1 := maxf(_deploy_player, _deploy_enemy) + 10.0
	var out: Array[Rect2] = []
	out.append(Rect2(Vector2(x0, -MARCH_HALF_Z), Vector2(x1 - x0, MARCH_HALF_Z * 2.0)))
	return out


## 围合环带的外框（内圈由 banned 挡住）：以战场矩形为中心外扩 outer 米。
func _ring_band(outer: float) -> Rect2:
	return Rect2(_rect.position - Vector2(outer, outer),
		_rect.size + Vector2(outer, outer) * 2.0)


func _in_any(list: Array[Rect2], x: float, z: float) -> bool:
	for r in list:
		if r.has_point(Vector2(x, z)):
			return true
	return false


## 变体数值读取：变体为空时退回到"中性默认"（不是调参，是兜底）。
func _num(key: String, fallback: float) -> float:
	if _variant == null:
		return fallback
	return float(_variant.get(key) if _variant.get(key) != null else fallback)


func _rng(salt: int) -> RandomNumberGenerator:
	var r := RandomNumberGenerator.new()
	r.seed = int(_num("scatter_seed", 20261212)) + salt
	return r


func _shadows(root: Node, on: bool) -> void:
	var mode := GeometryInstance3D.SHADOW_CASTING_SETTING_ON if on \
		else GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	var stack: Array[Node] = [root]
	while not stack.is_empty():
		var n: Node = stack.pop_back()
		var mi := n as MeshInstance3D
		if mi != null:
			mi.cast_shadow = mode
		for c in n.get_children():
			stack.append(c)


## 组合 AABB（节点本地空间）：低矮摆件的高度校验用，量的是**真实网格**，不是猜的。
func _visual_aabb(root: Node) -> AABB:
	var acc := AABB()
	var has := false
	var stack: Array = [[root, Transform3D.IDENTITY]]
	while not stack.is_empty():
		var item: Array = stack.pop_back()
		var n: Node = item[0]
		var xf: Transform3D = item[1]
		var n3 := n as Node3D
		if n3 != null and n != root:
			xf = xf * n3.transform
		var mi := n as MeshInstance3D
		if mi != null and mi.mesh != null:
			var box := _xf_aabb(xf, mi.mesh.get_aabb())
			acc = acc.merge(box) if has else box
			has = true
		for c in n.get_children():
			stack.append([c, xf])
	return acc


func _xf_aabb(xf: Transform3D, box: AABB) -> AABB:
	var out := AABB()
	var first := true
	for i in 8:
		var p := box.position + Vector3(
			box.size.x if (i & 1) != 0 else 0.0,
			box.size.y if (i & 2) != 0 else 0.0,
			box.size.z if (i & 4) != 0 else 0.0)
		var w := xf * p
		if first:
			out = AABB(w, Vector3.ZERO)
			first = false
		else:
			var lo := Vector3(minf(out.position.x, w.x), minf(out.position.y, w.y),
				minf(out.position.z, w.z))
			var hi := Vector3(maxf(out.end.x, w.x), maxf(out.end.y, w.y),
				maxf(out.end.z, w.z))
			out = AABB(lo, hi - lo)
	return out
