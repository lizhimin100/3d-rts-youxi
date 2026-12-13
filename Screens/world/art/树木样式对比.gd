extends Node3D
## 职责：**树木/岩石画风同屏对比台**（2026-12-12 Baton G-1，`--shot tree_style_compare`）。
## 属于：Screens/world/art（表现层；只在截图验收里用，不进正式局）
##
## 为什么要它：树冠从"柔化叶卡"换到"低模硬切块"是一次**画风决策**，
## 光看单棵会误判 —— 必须把新拷贝的联盟步兵、丘陵 GLB 树、两种程序化树和
## 程序化岩石放在**同一块新草地平面**、同一套布光/后期下同屏比。
##
## 纪律：
##   · 布光/天空/后期**复用** 战役环境.gd + map_shells.json 的规划 look（不另起一套）；
##   · 地面复用 stage_ground_hills_default.tres（4 通道舞台地面，stage_mode=1）；
##   · 只读资产，不改任何游戏状态；退出时由场景树统一释放。

const JsonFile := preload("res://Engine/util/json_file.gd")
const ENV_SCRIPT := "res://Screens/world/battle/\u6218\u5f79\u73af\u5883.gd"
const SHELLS_JSON := "res://Content/data/map_shells.json"
const GROUND_MAT := "res://Content/art/\u6750\u8d28/stage_ground_hills_default.tres"
const UNIT_PATH := "res://\u7f8e\u672f/\u5355\u4f4d/\u8054\u76df/\u6b65\u5175/\u65b9\u5757\u4eba_\u8054\u76df\u6b65\u5175.glb"
const PINE_PATH := "res://\u7f8e\u672f/\u88c5\u9970\u54c1/\u4e18\u9675/hills_tree_pine_a.glb"
const BROADLEAF_PATH := "res://\u7f8e\u672f/\u88c5\u9970\u54c1/\u4e18\u9675/hills_tree_broadleaf_b.glb"
const PLAYER_COLOR := Color(0.30, 0.62, 1.00)

## 展示序列：x 从 -10 到 +10，间隔 4m；y 一律 0（地面是平的）。
const SLOTS := [-10.0, -6.0, -2.0, 2.0, 6.0, 10.0]

var probe := "trees=0"

var _ground_mat: ShaderMaterial = null


func _ready() -> void:
	_build_environment()
	_build_ground()
	_build_exhibits()
	probe = "trees=2 proc_legacy=1 proc_lowpoly=1 rocks=1 units=1 ground=%d" % [
		1 if _ground_mat != null else 0]
	print("[tree-compare] %s" % probe)


func _build_environment() -> void:
	var doc := JsonFile.read_dict(SHELLS_JSON, {})
	var shells: Array = doc.get("shells", [])
	var look: Dictionary = {}
	if not shells.is_empty():
		look = ((shells[0] as Dictionary).get("look", {}) as Dictionary)
	var env_script := load(ENV_SCRIPT) as Script
	if env_script != null:
		(env_script.new() as Object).call("build", self, look)


func _build_ground() -> void:
	var base: Material = load(GROUND_MAT) if ResourceLoader.exists(GROUND_MAT) else null
	var plane := PlaneMesh.new()
	plane.size = Vector2(260.0, 160.0)
	var mi := MeshInstance3D.new()
	mi.name = "CompareGround"
	mi.mesh = plane
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	if base is ShaderMaterial:
		_ground_mat = (base as ShaderMaterial).duplicate(true) as ShaderMaterial
		# 对比台是"新草地平面"：把古道挪到画面外、岩石内径拉到远处，别抢主体
		_ground_mat.set_shader_parameter("stage_center", Vector2(0.0, 0.0))
		_ground_mat.set_shader_parameter("stage_half", Vector2(130.0, 80.0))
		_ground_mat.set_shader_parameter("road_strength", 0.0)
		_ground_mat.set_shader_parameter("dirt_patch_strength", 0.18)
		_ground_mat.set_shader_parameter("rock_inner_m", 70.0)
		mi.material_override = _ground_mat
	add_child(mi)


func _build_exhibits() -> void:
	var holder := Node3D.new()
	holder.name = "Exhibits"
	add_child(holder)
	# ① 新拷贝的联盟步兵（材质槽 主体 / team / team_trim）
	var unit := ArtKit.build_model(UNIT_PATH, 1.0)
	if unit != null:
		unit.name = "ShowUnit"
		unit.position = Vector3(SLOTS[0], 0.0, 0.0)
		ArtKit.apply_team_color(unit, PLAYER_COLOR)
		holder.add_child(unit)
		_add_label(holder, SLOTS[0], "UNIT", 2.2)
	# ② 丘陵 GLB 树（松 / 阔叶）
	_add_glb(holder, PINE_PATH, SLOTS[1], "PINE")
	_add_glb(holder, BROADLEAF_PATH, SLOTS[2], "BROADLEAF")
	# ③ 程序化树两种树冠模式（同 seed，保证骨架一模一样）
	_add_proc_tree(holder, SLOTS[3], ProcTree.CROWN_LEGACY_CARDS, "LEGACY")
	_add_proc_tree(holder, SLOTS[4], ProcTree.CROWN_LOWPOLY_FLAT_CLUSTERS, "LOWPOLY")
	# ④ 程序化岩石（新主题三色板）
	var rock := ProcProp.make_rock(20261212, 1.35)
	rock.position = Vector3(SLOTS[5], 0.0, 0.0)
	holder.add_child(rock)
	_add_label(holder, SLOTS[5], "ROCK", 1.5)
	# 相机：正对展示排，略高（58° 俯角的同族机位）
	var cam := Camera3D.new()
	cam.name = "CompareCamera"
	cam.fov = 40.0
	cam.current = true
	add_child(cam)
	cam.look_at_from_position(Vector3(0.0, 8.6, 25.0), Vector3(0.0, 2.1, 0.0), Vector3.UP)


func _add_glb(parent: Node3D, path: String, x: float, label: String) -> void:
	if not ResourceLoader.exists(path):
		push_warning("[tree-compare] missing " + path)
		return
	var ps := load(path) as PackedScene
	if ps == null:
		return
	var inst := ps.instantiate() as Node3D
	if inst == null:
		return
	inst.position = Vector3(x, 0.0, 0.0)
	parent.add_child(inst)
	_add_label(parent, x, label, 6.4)


func _add_proc_tree(parent: Node3D, x: float, crown_style: int, label: String) -> void:
	var def := {"id": "tree", "height": 5.2}
	var proc := {"seed": 4242, "scale": 1.0, "yaw": 0.5, "crown_style": crown_style}
	var tree := TreeLibrary.build_visual(def, proc)
	tree.position = Vector3(x, 0.0, 0.0)
	parent.add_child(tree)
	_add_label(parent, x, label, 6.4)


## 3D 世界里的标签（Label3D）：纯 ASCII，避免进 i18n 预算；只服务于对比截图。
func _add_label(parent: Node3D, x: float, text: String, y: float) -> void:
	var l := Label3D.new()
	l.text = text
	l.font_size = 64
	l.pixel_size = 0.006
	l.billboard = BaseMaterial3D.BILLBOARD_ENABLED
	l.no_depth_test = false
	l.modulate = Color(1.0, 0.97, 0.90, 1.0)
	l.outline_size = 18
	l.outline_modulate = Color(0.10, 0.09, 0.08, 1.0)
	l.position = Vector3(x, y, 0.0)
	parent.add_child(l)
