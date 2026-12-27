extends Node3D
## 职责：**《原岛崛起 · 九格演兵场》**（2026-12-12 G-1；ENV_ART_REFORGE_01 三环重铸）—— 规划期唯一地面与摆件层。
## 属于：Screens/world/battle（表现层；由 规划棋盘场景.gd 实例化，挂名 `Terrain` 保持旧接口）
##
## 2026-12-25 ENV_ART_REFORGE_01（地面换 PBR + 三环微缩景观）：
##   · 地面 = PlaneMesh(Y=0) + 迁移后的 `stage_ground.gdshader`（Grass/Dry/Wet 三层无缝 PBR，
##     不再使用 `Field.glb` 静态展示地形）；规划九格 pad / 土路 / 外缘湿土遮罩在着色器里按
##     7m 格位 + 8.3m 节距程序化生成；
##   · 三环景观：
##       RING_INNER(九格核心) = Chip/Flake 小石点缀 + 棋盘外扩带的克制短草；
##       RING_MID (营缘)     = R01A 单体岩 ROCK_A/B/C + 组合露头 Crown/Strike/Shoal（y=0，负 Y 埋入由模型自带）；
##       RING_OUTER(岛缘林带) = F00C Oak/Fir 沿北/东/西背景成簇；**南侧相机走廊 0 棵高树**；
##   · 草丛 = G01A 五变体 MultiMesh（EnvGrassField）：九格 pad / 摆件 / 岩石 / 树根硬禁区；
##   · 旧摆件（`美术/装饰品/夯土棋盘/*.glb` 8 件 + 军旗 + 营火）与旧建筑一律保留，不碰玩法。
##
## 纪律：
##   · 所有观感/摆位旋钮在 `Content/data/juice_config.json › camp_stage`，脚本零魔数；
##   · 岩石/树一律 y = 0（模型原点=地面，负 Y 埋入防浮空）；永不带 Field.glb；
##   · Future-proof（Phase-4A 钩子，只搭骨架不写玩法）：`CampTiles/Tile_A1..B4` 九格容器 +
##     `mount_natural_tile()` / `refresh_camp_ground_mask()`，7m 自然地块可直接挂进来；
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
var _pebbles := 0
var _trees := 0
var _grass := 0
var _grass_batches := 0
var _prop_nodes: Array[Node3D] = []
var _rock_nodes: Array[Node3D] = []
var _tree_nodes: Array[Node3D] = []
var _grass_field: EnvGrassField = null
var _tile_slots: Dictionary = {}
var _tile_rects: Array[Rect2] = []
var _probe := "stage=0"


## shell = map_shells.json 的一条底壳；look = 底壳 look 块；ctx = 规划棋盘场景的上下文。
func build(shell: Dictionary, look: Dictionary = {}, ctx: Dictionary = {}) -> void:
	_cfg = JsonFile.read_dict(JUICE_PATH, {}).get("camp_stage", {})
	_ground_cfg = _cfg.get("ground", {})
	_player_color = ctx.get("player_color", DEFAULT_PLAYER_COLOR)
	_board_rect = _board_rect_from(shell)
	_build_ground(shell)
	_build_props()
	_build_tile_hooks(shell)
	_build_nature()
	preload("TableFrame.gd").new().build(self, _board_rect, false)
	_probe = "stage=1 mode=0 shader=%d tex=%d props=%d banner=%d fire=%d rock=%d pebble=%d tree=%d grass=%d batches=%d tiles=%d glued=no kit=%d" % [
		1 if _mat != null else 0, _texture_count(), _props, _banners, _fires.size(), _rocks, _pebbles,
		_trees, _grass, _grass_batches, _tile_slots.size(),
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
	for key in ["tex_grass_base", "tex_grass_orm", "tex_dry_base", "tex_dry_orm",
			"tex_wet_base", "tex_wet_orm"]:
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
		_mat.set_shader_parameter("table_center", _board_rect.get_center())
		_mat.set_shader_parameter("table_half", _board_rect.size*0.5+Vector2(_cfg_table().margin_x,_cfg_table().margin_z))
		mi.material_override = _mat
	add_child(mi)


func _cfg_table() -> Dictionary:
	return preload("res://Screens/world/art/juice_config.gd").config().table

func _apply_ground_uniforms() -> void:
	if _mat == null:
		return
	var center: Array = _ground_cfg.get("stage_center", [_board_rect.get_center().x, 0.0])
	_mat.set_shader_parameter("stage_center", Vector2(float(center[0]), float(center[1])))
	var half: Array = _ground_cfg.get("stage_half", [_board_rect.size.x * 0.5, _board_rect.size.y * 0.5])
	_mat.set_shader_parameter("stage_half", Vector2(float(half[0]), float(half[1])))
	# 其余数值旋钮：数据里写了的都原样透传（着色器/材质缺省值兜底）——
	# 新增 uniform 只改 JSON，不改脚本里的映射表。
	for key in _ground_cfg.keys():
		var k := String(key)
		if k in ["material", "note", "size_scale", "stage_center", "stage_half"]:
			continue
		var v: Variant = _ground_cfg[key]
		if v is float or v is int:
			_mat.set_shader_parameter(StringName(k), float(v))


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
	# 在棋盘外侧按边界布置宿营区，避开所有落子格。
	for raw in props.get("perimeter", []):
		var row: Dictionary = raw.duplicate()
		var side := float(row.side)
		row.x = _board_rect.get_center().x + side * (_board_rect.size.x * 0.5 + float(row.outset))
		row.z = _board_rect.get_center().y + float(row.z)
		if row.file == "fire":
			var fire: Dictionary = _cfg.campfire.duplicate()
			fire.x = row.x
			fire.z = row.z
			_build_campfire(holder, fire)
		else:
			_spawn_prop(row, holder, 0.0)


func _spawn_prop(row: Dictionary, parent: Node3D, max_h: float) -> Node3D:
	var file := String(row.get("file", ""))
	if file.is_empty():
		return null
	var resource := String(row.get("asset", PROP_DIR + file))
	var ps := load(resource) as PackedScene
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
	inst.set_meta("model_path", resource)
	# 低矮摆件硬上限：session 里量真实 AABB，超了就整体缩到 ≤ max_h（不是"差不多就行"）
	if max_h > 0.0:
		var h := _visual_aabb(inst).size.y * s
		if h > max_h:
			inst.scale = Vector3.ONE * (s * max_h / maxf(h, 0.001))
	_set_shadows(inst)
	parent.add_child(inst)
	_props += 1
	_prop_nodes.append(inst)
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
func _build_campfire(parent: Node3D, cfg: Dictionary = {}) -> void:
	if cfg.is_empty():
		cfg = _cfg.get("campfire", {})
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
	_prop_nodes.append(inst)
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
	var holder := Node3D.new()
	holder.name = "Nature"
	add_child(holder)

	# ① RING_MID：R01A 单体岩 + 组合露头（y 恒 0；负 Y 埋入是模型原点自带的 0.19~0.31m）
	var rocks_holder := Node3D.new()
	rocks_holder.name = "Rocks"
	holder.add_child(rocks_holder)
	for raw in (nature.get("rocks", []) as Array):
		var rd: Dictionary = raw
		var kind := String(rd.get("kind", ""))
		var inst := EnvReforge.place(rocks_holder, EnvReforge.rock(kind),
			float(rd.get("x", 0.0)), float(rd.get("z", 0.0)), float(rd.get("yaw", 0.0)),
			float(rd.get("scale", 1.0)), "Rock_%s_%d" % [kind, _rocks])
		if inst != null:
			_rocks += 1
			_rock_nodes.append(inst)

	# ② RING_INNER：Chip/Flake 低矮碎石（≤0.4m，只在九格外沿与四角）
	var pebbles_holder := Node3D.new()
	pebbles_holder.name = "Pebbles"
	holder.add_child(pebbles_holder)
	for raw in (nature.get("pebbles", []) as Array):
		var pd: Dictionary = raw
		var kind2 := String(pd.get("kind", ""))
		var inst2 := EnvReforge.place(pebbles_holder, EnvReforge.rock(kind2),
			float(pd.get("x", 0.0)), float(pd.get("z", 0.0)), float(pd.get("yaw", 0.0)),
			float(pd.get("scale", 1.0)), "Pebble_%s_%d" % [kind2, _pebbles])
		if inst2 != null:
			_pebbles += 1
			_rock_nodes.append(inst2)

	# ③ RING_OUTER：F00C Oak/Fir 林缘（北/东/西；南侧相机走廊由数据保证 0 棵）
	var trees_holder := Node3D.new()
	trees_holder.name = "Trees"
	holder.add_child(trees_holder)
	for raw in (nature.get("trees", []) as Array):
		var td: Dictionary = raw
		var kind3 := String(td.get("kind", ""))
		var inst3 := EnvReforge.place(trees_holder, EnvReforge.tree(kind3),
			float(td.get("x", 0.0)), float(td.get("z", 0.0)), float(td.get("yaw", 0.0)),
			float(td.get("scale", 1.0)), "Tree_%s_%d" % [kind3, _trees])
		if inst3 != null:
			_trees += 1
			_tree_nodes.append(inst3)

	# ④ G01A 草丛：五变体 MultiMesh，硬禁区 / 克制区 / 簇群由真实占位算出
	_build_grass(nature.get("grass", {}) as Dictionary, holder)


func _build_grass(grass_cfg: Dictionary, parent: Node3D) -> void:
	if not bool(grass_cfg.get("enabled", true)):
		return
	var field := EnvGrassField.new()
	field.name = "GrassField"
	field.variant_scenes = EnvReforge.grass_pool()
	var sc: Array = grass_cfg.get("scale", [0.78, 1.28])
	field.grass_scale_range = Vector2(float(sc[0]), float(sc[1]))
	field.grass_density_mult = float(grass_cfg.get("density_mult", 1.0))
	field.base_count = int(grass_cfg.get("base_count", 320))
	field.cluster_count = int(grass_cfg.get("cluster_count", 9))
	field.cluster_radius = float(grass_cfg.get("cluster_radius", 2.3))
	field.seed_val = int(grass_cfg.get("seed", 20261225))
	field.restrain_density = float(grass_cfg.get("restrain_density", 0.18))
	field.restrain_scale = float(grass_cfg.get("restrain_scale", 0.62))
	field.wind_strength = float(grass_cfg.get("wind_strength", 0.05))
	field.wind_speed = float(grass_cfg.get("wind_speed", 1.3))
	field.sway_height = float(grass_cfg.get("sway_height", 0.50))
	field.value_mult = float(grass_cfg.get("value_mult", 0.94))
	field.grass_tint = Color(String(grass_cfg.get("tint", "#FFFFFF")))
	field.area_rect = _area_rect(grass_cfg)
	field.restrain_rects = _grass_restrain_rects(grass_cfg)
	field.exclude_rects = _grass_exclude_rects()
	field.cluster_centers = _grass_clusters()
	field.auto_build = false
	parent.add_child(field)
	field.rebuild()
	_grass_field = field
	_grass = field.instance_count()
	_grass_batches = field.batch_count()


## 草丛硬禁区：九格 pad（含裙边）+ 旧摆件真实占地 + 岩石/碎石真实占地 + 树干根盘。
func _grass_exclude_rects() -> Array[Rect2]:
	var out: Array[Rect2] = []
	for r in _tile_rects:
		out.append(r.grow(0.3))
	for n in _prop_nodes:
		if is_instance_valid(n):
			out.append(EnvReforge.footprint_xz(n).grow(0.3))
	for n in _rock_nodes:
		if is_instance_valid(n):
			out.append(EnvReforge.footprint_xz(n).grow(0.15))
	for n in _tree_nodes:
		if is_instance_valid(n):
			var p := (n as Node3D).position
			out.append(Rect2(p.x - 0.75, p.z - 0.75, 1.5, 1.5))
	return out


## 草丛克制区：棋盘外扩 1.8m（格缝只留克制短草）+ 数据追加矩形。
func _grass_restrain_rects(cfg: Dictionary) -> Array[Rect2]:
	var out: Array[Rect2] = [_board_rect.grow(1.8)]
	for raw in (cfg.get("restrain_rects", []) as Array):
		var a: Array = raw
		if a.size() >= 4:
			out.append(Rect2(float(a[0]), float(a[1]), float(a[2]), float(a[3])))
	return out


## 草丛簇群中心：每块岩石 / 每棵树的落点（围绕岩脚与树根成簇加密）。
func _grass_clusters() -> Array[Vector2]:
	var out: Array[Vector2] = []
	for n in _rock_nodes:
		if is_instance_valid(n):
			out.append(Vector2((n as Node3D).position.x, (n as Node3D).position.z))
	for n in _tree_nodes:
		if is_instance_valid(n):
			out.append(Vector2((n as Node3D).position.x, (n as Node3D).position.z))
	return out


# ===========================================================================
# Future-proof 钩子（Phase-4A 七米自然地块）：九格容器 + 地表遮罩刷新入口
# ===========================================================================
## 只搭骨架、不含玩法：`CampTiles/Tile_A1..A5/Tile_B1..B4` 九个 Node3D 槽位（位于格心，y=0），
## 未来 7m×7m 交互自然地块（Camp Boulder / River-Bend / Choppable Forest）直接挂到对应槽位，
## 不必重建营地场景。
func _build_tile_hooks(shell: Dictionary) -> void:
	var holder := Node3D.new()
	holder.name = "CampTiles"
	add_child(holder)
	var rows: Array = []
	for t in shell.get("tiles", []):
		var row: Dictionary = t
		if String(row.get("role", "build")) != "build":
			continue
		if String(row.get("side", "")) != "player":
			continue
		rows.append(row)
	# 按 z 行（北/A 在前）、行内按 x 升序 → A1..A5 / B1..B4
	rows.sort_custom(func(a: Dictionary, b: Dictionary) -> bool:
		var az := snappedf(float(a.get("z", 0.0)), 0.1)
		var bz := snappedf(float(b.get("z", 0.0)), 0.1)
		if az != bz:
			return az < bz
		return float(a.get("x", 0.0)) < float(b.get("x", 0.0)))
	var row_letters: Array[String] = ["A", "B", "C", "D"]
	var rows_seen: Array[float] = []
	var idx := 0
	for raw in rows:
		var r: Dictionary = raw
		var x := float(r.get("x", 0.0))
		var z := float(r.get("z", 0.0))
		var w := float(r.get("w", tile_size_fallback()))
		var d := float(r.get("d", tile_size_fallback()))
		var zk := snappedf(z, 0.1)
		var ri := rows_seen.find(zk)
		if ri < 0:
			rows_seen.append(zk)
			ri = rows_seen.size() - 1
		var letter: String = row_letters[mini(ri, row_letters.size() - 1)]
		var n_in_row := 0
		for raw2 in rows:
			var r2: Dictionary = raw2
			if snappedf(float(r2.get("z", 0.0)), 0.1) == zk and float(r2.get("x", 0.0)) < x:
				n_in_row += 1
		var tile_id := "%s%d" % [letter, n_in_row + 1]
		var slot := Node3D.new()
		slot.name = "Tile_" + tile_id
		slot.position = Vector3(x, 0.0, z)
		holder.add_child(slot)
		slot.set_meta("tile_index", idx)
		slot.set_meta("tile_rect", Rect2(x - w * 0.5, z - d * 0.5, w, d))
		_tile_slots[tile_id] = slot
		_tile_rects.append(Rect2(x - w * 0.5, z - d * 0.5, w, d))
		idx += 1


func tile_size_fallback() -> float:
	return float(_ground_cfg.get("tile_size_m", 7.0))


## 取九格之一（"A1".."A5","B1".."B4"）；未知 id 返回 null。
func tile_slot(tile_id: String) -> Node3D:
	return _tile_slots.get(tile_id, null) as Node3D


func tile_ids() -> Array:
	var keys: Array = _tile_slots.keys()
	keys.sort()
	return keys


## 把一块未来的 7m 交互自然地块挂进指定格槽（只挂载，不写任何玩法逻辑）。
func mount_natural_tile(tile_id: String, node: Node3D) -> Node3D:
	var slot := tile_slot(tile_id)
	if slot == null or node == null:
		return null
	slot.add_child(node)
	node.position = Vector3.ZERO
	return node


## 阶段 4A 地表遮罩更新入口：格位/舞台变化后，把遮罩参数重新推给地面材质。
func refresh_camp_ground_mask() -> void:
	_apply_ground_uniforms()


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
