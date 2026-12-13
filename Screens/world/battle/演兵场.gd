extends Node3D
## 职责：**《夯土演兵场》**（2026-12-12 Baton G-1）—— 规划期唯一地面与摆件层。
## 属于：Screens/world/battle（表现层；由 规划棋盘场景.gd 实例化，挂名 `Terrain` 保持旧接口）
##
## 为什么替换旧的 战役地形.gd（高度场 + 图集 + 立体块）：
##   · 规划期三块战术区本来就是 Y=0 绝对平面，高度场只是给镜头"起伏好看"用的，
##     却被旧链路绑死了图集/zt 侧壁/装饰撒点 —— 想让地面换画风就得改网格生成器；
##   · 现在地面 = **一整块 PlaneMesh（Y=0）+ 4 通道舞台地面材质**（Content/art/材质/
##     stage_ground_planning.tres → stage_ground.gdshader），尺度仍按 7m 单格对齐；
##   · 棋盘交互/虚线/高亮/取景**一个都没动**：它们在上层 战役棋盘.gd / 战役镜头.gd 里，
##     这一层只提供 `height_at()`（恒 0）与地面视觉。
##
## 纪律：
##   · 所有观感/摆位旋钮在 `Content/data/juice_config.json › camp_stage`，脚本零魔数；
##   · 摆件全部引用 `res://美术/装饰品/夯土棋盘/*.glb`，每个是一个独立可手调节点；
##   · 近相机最下方（z ≥ bottom_band_z）只许 low_edge（高 ≤ 0.6m），绝不遮挡手牌；
##   · 旧 战役地形.gd / 岩石_场景.tscn 不删（只停用），回滚点还在。

const JsonFile := preload("res://Engine/util/json_file.gd")
const JUICE_PATH := "res://Content/data/juice_config.json"
## 中文路径在源码里用 \u 转义：i18n 预算按"CJK 字面量"计数（新文件必须 0 处）。
const PROP_DIR := "res://\u7f8e\u672f/\u88c5\u9970\u54c1/\u592f\u571f\u68cb\u76d8/"
const BANNER_SHADER_PATH := "res://Content/art/\u7740\u8272\u5668/banner_wind.gdshader"
const DEFAULT_PLAYER_COLOR := Color(0.30, 0.62, 1.00)
## 低矮摆件的硬上限（米）：写在代码里的是**规则**，不是观感 —— 高过它就是遮挡手牌。
const LOW_EDGE_MAX_H := 0.6

var _cfg: Dictionary = {}
var _ground_cfg: Dictionary = {}
var _mat: ShaderMaterial = null
var _board_rect := Rect2()
var _player_color := DEFAULT_PLAYER_COLOR
var _props := 0
var _banners := 0
var _fires: Array = []
var _fire_cfg: Dictionary = {}
var _rocks := 0
var _grass := 0
var _probe := "stage=0"


## shell = map_shells.json 的一条底壳；look = 底壳 look 块；ctx = 规划棋盘场景的上下文。
func build(shell: Dictionary, look: Dictionary = {}, ctx: Dictionary = {}) -> void:
	_cfg = JsonFile.read_dict(JUICE_PATH, {}).get("camp_stage", {})
	_ground_cfg = _cfg.get("ground", {})
	_player_color = ctx.get("player_color", DEFAULT_PLAYER_COLOR)
	_board_rect = _board_rect_from(shell)
	_build_ground(shell)
	_build_props()
	_build_nature()
	_probe = "stage=1 mode=0 shader=%d tex=%d props=%d banner=%d fire=%d rock=%d grass=%d kit=%d" % [
		1 if _mat != null else 0, _texture_count(), _props, _banners, _fires.size(), _rocks, _grass,
		1 if (_props >= 8 and _banners >= 1 and not _fires.is_empty()) else 0]
	print("[stage] %s" % _probe)


# ===========================================================================
# 旧接口：规划棋盘场景 / 单兵层 / 镜头都按 `height_at` 取地面高度
# ===========================================================================
func height_at(_x: float, _z: float) -> float:
	return 0.0


func is_flat(_x: float, _z: float) -> bool:
	return true


## 自检/截图探针（`--check` 与 `_visual_ok()` 读它，不读源码）
func material_report() -> String:
	return _probe


func probe() -> String:
	return _probe


func _texture_count() -> int:
	if _mat == null:
		return 0
	var n := 0
	for key in ["tex_grass", "tex_dirt", "tex_cracked", "tex_rock", "tex_road"]:
		if _mat.get_shader_parameter(StringName(key)) is Texture2D:
			n += 1
	return n


# ===========================================================================
# 地面：一整块 PlaneMesh（Y = 0）
# ===========================================================================
func _build_ground(shell: Dictionary) -> void:
	var size_d: Dictionary = shell.get("size", {})
	var shell_size := Vector2(float(size_d.get("x", 400.0)), float(size_d.get("z", 200.0)))
	var k := maxf(float(_ground_cfg.get("size_scale", 1.15)), 1.0)
	var plane := PlaneMesh.new()
	plane.size = shell_size * k
	var mi := MeshInstance3D.new()
	mi.name = "StageGround"
	mi.mesh = plane
	# 地面不投影（整片自遮挡只会把阴影预算吃光），但**接收**阴影
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	var path := String(_ground_cfg.get("material", ""))
	var base: Material = load(path) if ResourceLoader.exists(path) else null
	if base is ShaderMaterial:
		_mat = (base as ShaderMaterial).duplicate(true) as ShaderMaterial
	if _mat == null:
		# 兜底：材质丢了也要有地（不让玩家掉进虚空），但探针会报 shader=0
		var std := StandardMaterial3D.new()
		std.albedo_color = Color(0.36, 0.40, 0.29)
		std.roughness = 0.95
		mi.material_override = std
		push_warning("[stage] stage_ground material missing")
	else:
		_apply_ground_uniforms()
		mi.material_override = _mat
	add_child(mi)


func _apply_ground_uniforms() -> void:
	if _mat == null:
		return
	var center: Array = _ground_cfg.get("stage_center", [_board_rect.get_center().x, 0.0])
	_mat.set_shader_parameter("stage_center", Vector2(float(center[0]), float(center[1])))
	var half: Array = _ground_cfg.get("stage_half", [_board_rect.size.x * 0.5, _board_rect.size.y * 0.5])
	_mat.set_shader_parameter("stage_half", Vector2(float(half[0]), float(half[1])))
	for pair in [
		["stage_round", "stage_round"], ["edge_noise_m", "edge_noise_m"],
		["edge_soft_m", "edge_soft_m"], ["edge_darken", "edge_darken"],
		["cracked_strength", "cracked_strength"],
		["entry_road_strength", "entry_road_strength"],
		["cloud_shadow_strength", "cloud_shadow_strength"],
		["vignette_strength", "vignette_strength"],
		["albedo_gain", "albedo_gain"],
	]:
		var key := String((pair as Array)[0])
		if _ground_cfg.has(key):
			_mat.set_shader_parameter(StringName(String((pair as Array)[1])),
				float(_ground_cfg[key]))


## 棋盘矩形（世界 XZ）：只取 `role=build` 的格子，和取景/建造用的是同一批格。
func _board_rect_from(shell: Dictionary) -> Rect2:
	var min_p := Vector2(1e9, 1e9)
	var max_p := Vector2(-1e9, -1e9)
	var n := 0
	for t in shell.get("tiles", []):
		var row: Dictionary = t
		if String(row.get("role", "build")) != "build":
			continue
		# 只认**玩家侧**的 5×4：底壳里中立区/敌区也有 role=build 的格子，
		# 不筛 side 会把三块区并成一条 156m 长的大矩形，禁区全被它吃满。
		if String(row.get("side", "")) != "player":
			continue
		var x := float(row.get("x", 0.0))
		var z := float(row.get("z", 0.0))
		var hw := float(row.get("w", 7.0)) * 0.5
		var hd := float(row.get("d", 7.0)) * 0.5
		min_p = Vector2(minf(min_p.x, x - hw), minf(min_p.y, z - hd))
		max_p = Vector2(maxf(max_p.x, x + hw), maxf(max_p.y, z + hd))
		n += 1
	if n <= 0:
		return Rect2(Vector2(-90.5, -16.0), Vector2(40.2, 32.0))
	return Rect2(min_p, max_p - min_p)


# ===========================================================================
# 摆件：8 件《夯土棋盘》+ 军旗 + 营火
# ===========================================================================
func _build_props() -> void:
	var props: Dictionary = _cfg.get("props", {})
	var holder := Node3D.new()
	holder.name = "CampProps"
	add_child(holder)
	for row in (props.get("camp", []) as Array):
		_spawn_prop(row as Dictionary, holder, 0.0)
	for row in (props.get("fences", []) as Array):
		_spawn_prop(row as Dictionary, holder, 0.0)
	for row in (props.get("low_edge", []) as Array):
		_spawn_prop(row as Dictionary, holder, LOW_EDGE_MAX_H)
	_build_banner(holder)
	_build_campfire(holder)


func _spawn_prop(row: Dictionary, parent: Node3D, max_h: float) -> Node3D:
	var file := String(row.get("file", ""))
	if file.is_empty():
		return null
	var ps := load(PROP_DIR + file) as PackedScene
	if ps == null:
		push_warning("[stage] prop missing: " + file)
		return null
	var inst := ps.instantiate() as Node3D
	if inst == null:
		return null
	inst.name = "Camp_" + file.get_basename()
	inst.position = Vector3(float(row.get("x", 0.0)), 0.0, float(row.get("z", 0.0)))
	inst.rotation.y = deg_to_rad(float(row.get("yaw", 0.0)))
	var s := float(row.get("scale", 1.0))
	inst.scale = Vector3.ONE * s
	# 资产包材质层按 `model_path` 认资产（WarbandStyle 的 _base_name 读它）：
	# 直接 instantiate 不会自动带 meta，这里补上，军旗的 team / team_trim 才认得出自己。
	inst.set_meta("model_path", PROP_DIR + file)
	# 低矮摆件硬上限：session 里量真实 AABB，超了就整体缩到 ≤ max_h（不是"差不多就行"）
	if max_h > 0.0:
		var h := _visual_aabb(inst).size.y * s
		if h > max_h:
			inst.scale = Vector3.ONE * (s * max_h / maxf(h, 0.001))
	_set_shadows(inst)
	parent.add_child(inst)
	_props += 1
	return inst


## 军旗：先按资产包口径换阵营色，再给独立子节点 BannerCloth 挂风动 shader。
func _build_banner(parent: Node3D) -> void:
	var cfg: Dictionary = _cfg.get("banner", {})
	var inst := _spawn_named(cfg, parent, "CampBanner")
	if inst == null:
		return
	ArtKit.apply_team_color(inst, _player_color)
	var cloth_name := String(cfg.get("cloth_node", "BannerCloth"))
	var cloth := _find_by_name(inst, cloth_name)
	if cloth == null:
		push_warning("[stage] banner cloth node missing: " + cloth_name)
		return
	var shader_path := String(cfg.get("shader", BANNER_SHADER_PATH))
	var sh: Shader = null
	if ResourceLoader.exists(shader_path):
		sh = load(shader_path) as Shader
	if sh == null:
		return
	var mat := ShaderMaterial.new()
	mat.shader = sh
	mat.set_shader_parameter("albedo_color", _player_color)
	mat.set_shader_parameter("wind_strength", float(cfg.get("wind_strength", 0.10)))
	mat.set_shader_parameter("wind_speed", float(cfg.get("wind_speed", 1.7)))
	var mi := cloth as MeshInstance3D
	if mi == null:
		mi = _first_mesh(cloth)
	if mi != null and mi.mesh != null:
		var aabb := mi.mesh.get_aabb()
		mat.set_shader_parameter("cloth_top_y", aabb.end.y)
		mat.set_shader_parameter("cloth_height", maxf(aabb.size.y, 0.001))
		# 布面原材质若带贴图，保留它的花纹；纯色队旗则直接用阵营色
		var src := mi.get_surface_override_material(0)
		if src == null:
			src = mi.mesh.surface_get_material(0)
		if src is BaseMaterial3D and (src as BaseMaterial3D).albedo_texture != null:
			mat.set_shader_parameter("cloth_tex", (src as BaseMaterial3D).albedo_texture)
			mat.set_shader_parameter("use_cloth_tex", true)
		for i in mi.mesh.get_surface_count():
			mi.set_surface_override_material(i, mat)
		_banners += 1


## 营火：自发光压到柔和档 + 一盏不投影的暖光 + ≤20 颗火星。
func _build_campfire(parent: Node3D) -> void:
	var cfg: Dictionary = _cfg.get("campfire", {})
	var inst := _spawn_named(cfg, parent, "CampFire")
	if inst == null:
		return
	_fire_cfg = cfg
	_tune_glow(inst, float(cfg.get("glow_energy", 1.8)))
	var light := OmniLight3D.new()
	light.name = "FireLight"
	light.light_color = Color(String(cfg.get("light_color", "#FFB264")))
	light.light_energy = float(cfg.get("light_energy", 0.85))
	light.omni_range = float(cfg.get("light_range", 8.5))
	light.shadow_enabled = false
	light.position = Vector3(0.0, float(cfg.get("light_height", 0.95)), 0.0)
	inst.add_child(light)
	var sparks := _make_sparks(cfg)
	inst.add_child(sparks)
	_fires.append({"light": light, "base": float(cfg.get("light_energy", 0.85)),
		"hz": float(cfg.get("flicker_hz", 2.3)), "amp": float(cfg.get("flicker_amp", 0.18)),
		"t": 0.0})
	set_process(true)


func _spawn_named(cfg: Dictionary, parent: Node3D, node_name: String) -> Node3D:
	var row := cfg.duplicate()
	if not row.has("file"):
		return null
	var ps := load(PROP_DIR + String(row["file"])) as PackedScene
	if ps == null:
		push_warning("[stage] prop missing: " + String(row["file"]))
		return null
	var inst := ps.instantiate() as Node3D
	if inst == null:
		return null
	inst.name = node_name
	inst.position = Vector3(float(row.get("x", 0.0)), 0.0, float(row.get("z", 0.0)))
	inst.rotation.y = deg_to_rad(float(row.get("yaw", 0.0)))
	var s := float(row.get("scale", 1.0))
	inst.scale = Vector3.ONE * s
	inst.set_meta("model_path", PROP_DIR + String(row["file"]))
	_set_shadows(inst)
	parent.add_child(inst)
	_props += 1
	return inst


## 自发光槽：只改能量，不动颜色/贴图 —— 营火的暖光要"柔"，不许烧成白块。
func _tune_glow(root: Node, energy: float) -> void:
	var stack: Array[Node] = [root]
	while not stack.is_empty():
		var n: Node = stack.pop_back()
		for c in n.get_children():
			stack.append(c)
		var mi := n as MeshInstance3D
		if mi == null or mi.mesh == null:
			continue
		for i in mi.mesh.get_surface_count():
			var src := mi.get_surface_override_material(i)
			if src == null:
				src = mi.mesh.surface_get_material(i)
			if not (src is BaseMaterial3D):
				continue
			var nm := String((src as BaseMaterial3D).resource_name)
			if nm != "\u81ea\u53d1\u5149":
				continue
			var dup := (src as BaseMaterial3D).duplicate() as BaseMaterial3D
			dup.emission_enabled = true
			dup.emission_energy_multiplier = energy
			mi.set_surface_override_material(i, dup)


func _make_sparks(cfg: Dictionary) -> GPUParticles3D:
	var count := clampi(int(cfg.get("spark_count", 18)), 1, 20)
	var col := Color(String(cfg.get("spark_color", "#FF8A3C")))
	var p := GPUParticles3D.new()
	p.name = "Sparks"
	p.amount = count
	p.lifetime = float(cfg.get("spark_life", 2.4))
	p.preprocess = 1.2
	p.randomness = 0.6
	p.fixed_fps = 30
	p.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	var pm := ParticleProcessMaterial.new()
	pm.emission_shape = ParticleProcessMaterial.EMISSION_SHAPE_SPHERE
	pm.emission_sphere_radius = 0.30
	pm.direction = Vector3.UP
	pm.spread = 18.0
	var speed := float(cfg.get("spark_speed", 0.9))
	pm.initial_velocity_min = speed * 0.45
	pm.initial_velocity_max = speed
	pm.gravity = Vector3(0.0, 0.25, 0.0)
	pm.scale_min = 0.6
	pm.scale_max = 1.35
	var g := Gradient.new()
	g.set_color(0, Color(col.r, col.g, col.b, 1.0))
	g.set_color(1, Color(col.r, col.g * 0.7, col.b * 0.4, 0.0))
	var gt := GradientTexture1D.new()
	gt.gradient = g
	pm.color_ramp = gt
	p.process_material = pm
	var size := float(cfg.get("spark_size", 0.045))
	var sm := SphereMesh.new()
	sm.radius = size
	sm.height = size * 2.0
	sm.radial_segments = 6
	sm.rings = 3
	var spark_mat := StandardMaterial3D.new()
	spark_mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	spark_mat.albedo_color = col
	spark_mat.emission_enabled = true
	spark_mat.emission = col
	spark_mat.emission_energy_multiplier = 2.2
	spark_mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	spark_mat.blend_mode = BaseMaterial3D.BLEND_MODE_ADD
	sm.material = spark_mat
	p.draw_pass_1 = sm
	p.position = Vector3(0.0, 0.55, 0.0)
	return p


func _process(delta: float) -> void:
	if _fires.is_empty():
		return
	for item in _fires:
		var f: Dictionary = item
		f["t"] = float(f.get("t", 0.0)) + delta
		var t := float(f["t"])
		var hz := float(f.get("hz", 2.3))
		var amp := float(f.get("amp", 0.18))
		var base := float(f.get("base", 0.85))
		var k := 1.0 + sin(t * hz * TAU) * amp + sin(t * hz * 2.63 * TAU) * amp * 0.35
		var light := f.get("light") as OmniLight3D
		if light != null and is_instance_valid(light):
			light.light_energy = base * maxf(k, 0.05)


# ===========================================================================
# 自然物：岩石 / 草丛（只在外围与围栏脚下；棋盘与近相机带是硬禁区）
# ===========================================================================
func _build_nature() -> void:
	var nature: Dictionary = _cfg.get("nature", {})
	var banned: Array[Rect2] = [_board_rect.grow(6.0)]
	var band_z := float(nature.get("bottom_band_z", 16.5))
	var area_rock := _area_rect(nature.get("rock", {}))
	banned.append(Rect2(Vector2(area_rock.position.x - 10.0, band_z),
		Vector2(area_rock.size.x + 20.0, 40.0)))
	var holder := Node3D.new()
	holder.name = "Nature"
	add_child(holder)

	var rock_cfg: Dictionary = nature.get("rock", {})
	var rock_palette := ProcProp.rock_palette(
		Color(String(rock_cfg.get("base_color", "#2A2C2B"))),
		Color(String(rock_cfg.get("moss_color", "#556B3C"))),
		Color(String(rock_cfg.get("dirt_color", "#6A5638"))))
	var scale_r: Array = rock_cfg.get("scale", [0.55, 1.05])
	var mmi := RtsDecorLib.scatter(&"rock", area_rock, int(rock_cfg.get("count", 12)),
		int(rock_cfg.get("seed", 20261212)),
		Vector2(float(scale_r[0]), float(scale_r[1])), banned, holder, rock_palette)
	_rocks = mmi.multimesh.instance_count if mmi != null else 0

	var grass_cfg: Dictionary = nature.get("grass", {})
	var area_grass := _area_rect(grass_cfg)
	var scale_g: Array = grass_cfg.get("scale", [0.7, 1.15])
	var colors: Array = []
	for c in (grass_cfg.get("palette", []) as Array):
		colors.append(Color(String(c)))
	var grass_palette := {"colors": colors} if not colors.is_empty() else {}
	var gmm := RtsDecorLib.scatter(&"grass", area_grass, int(grass_cfg.get("count", 64)),
		int(grass_cfg.get("seed", 20261213)),
		Vector2(float(scale_g[0]), float(scale_g[1])), banned, holder, grass_palette)
	_grass = gmm.multimesh.instance_count if gmm != null else 0


## juice_config 里的 area = [x, z, w, h]（世界 XZ）
func _area_rect(cfg: Dictionary) -> Rect2:
	var a: Array = cfg.get("area", [-112.0, -33.0, 78.0, 50.0])
	if a.size() < 4:
		return Rect2(Vector2(-112.0, -33.0), Vector2(78.0, 50.0))
	return Rect2(Vector2(float(a[0]), float(a[1])), Vector2(float(a[2]), float(a[3])))


# ===========================================================================
# 小工具
# ===========================================================================
func _set_shadows(root: Node) -> void:
	var stack: Array[Node] = [root]
	while not stack.is_empty():
		var n: Node = stack.pop_back()
		var mi := n as MeshInstance3D
		if mi != null:
			mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_ON
		for c in n.get_children():
			stack.append(c)


func _find_by_name(root: Node, target: String) -> Node:
	var stack: Array[Node] = [root]
	while not stack.is_empty():
		var n: Node = stack.pop_back()
		if String(n.name) == target:
			return n
		for c in n.get_children():
			stack.append(c)
	return null


func _first_mesh(root: Node) -> MeshInstance3D:
	var stack: Array[Node] = [root]
	while not stack.is_empty():
		var n: Node = stack.pop_back()
		var mi := n as MeshInstance3D
		if mi != null and mi.mesh != null:
			return mi
		for c in n.get_children():
			stack.append(c)
	return null


## 组合 AABB（节点本地空间）：摆件高度校验用，量的是**真实网格**，不是猜的。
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
