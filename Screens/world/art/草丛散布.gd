@tool
class_name EnvGrassField
extends Node3D
## 职责：G01A 草丛 MultiMesh 合批散布（ENV_ART_REFORGE_01，2026-12-25）
## 属于：Screens/world/art（表现层；由 演兵场.gd / 战场丘陵.gd 实例化）
##
## 为什么是独立节点：
##   · 草丛是"成百上千个同款小模型"的典型场景 → 五个变体各一条 MultiMesh（最多 5 次合批绘制）；
##   · 空间规则（硬禁区 / 克制区 / 簇群）与观感旋钮全部是 @export —— 制作人可在 Inspector 直接调
##     `grass_density_mult` 与 `grass_scale_range`，不改任何代码；
##   · 风动走一份 `env_grass_wind.gdshader`（顶点色 × tint × value_mult，哑光不反光）。
##
## 空间语义（世界 XZ，米）：
##   · exclude_rects   ：**硬禁区** —— 建筑格 / 出兵通道 / 行军带 / 岩石与树根底座，绝不落草；
##   · restrain_rects  ：**克制区** —— 中央作战带 / 建筑周边，密度 ×restrain_density、缩放 ×restrain_scale；
##   · cluster_centers ：**簇群中心** —— 岩脚、树根、营缘、坡翼；每点 cluster_count 簇、半径 cluster_radius。
##
## 确定性：同 seed / 同矩形 / 同密度 → 逐实例完全一致（RandomNumberGenerator(seed)）。

const WIND_SHADER := "res://Content/art/\u7740\u8272\u5668/env_grass_wind.gdshader"
## 五个变体的默认抽取权重（Fan / Clover / Rush / Oat / Star）——顺序与 variant_scenes 对齐。
const VARIANT_WEIGHT := [0.26, 0.18, 0.16, 0.10, 0.30]

@export_group("pool")
## 草丛变体场景（G01A：Fan / Clover / Rush / Oat / Star；按此顺序对应权重表）。
@export var variant_scenes: Array[PackedScene] = []
@export_group("density")
## 全局密度倍率（制作人旋钮）。
@export_range(0.0, 4.0, 0.05) var grass_density_mult: float = 1.0
## 单簇缩放区间（等比；制作人旋钮）。
@export var grass_scale_range: Vector2 = Vector2(0.78, 1.28)
## 基础撒点数量（不含簇群；乘 grass_density_mult）。
@export var base_count: int = 320
## 每簇中心的簇数（乘 grass_density_mult）。
@export var cluster_count: int = 9
## 簇半径（米）。
@export var cluster_radius: float = 2.3
@export var seed_val: int = 20261225
@export_group("space")
## 撒点总范围（世界 XZ）。
@export var area_rect: Rect2 = Rect2(-112.0, -33.0, 78.0, 50.0)
## 硬禁区：绝不落草。
@export var exclude_rects: Array[Rect2] = []
## 克制区：密度与缩放打折。
@export var restrain_rects: Array[Rect2] = []
@export_range(0.0, 1.0, 0.01) var restrain_density: float = 0.22
@export_range(0.3, 1.0, 0.01) var restrain_scale: float = 0.72
## 簇群中心（世界 XZ）。
@export var cluster_centers: Array[Vector2] = []
@export_group("look")
@export var wind_strength: float = 0.05
@export var wind_speed: float = 1.3
@export var sway_height: float = 0.50
@export var grass_tint: Color = Color(1, 1, 1)
@export var value_mult: float = 0.94
## 草簇默认不投影：避免小叶片的碎影在地面打成高频麻点（只靠地面明暗压出落位感）。
@export var cast_shadow: bool = false
@export var auto_build: bool = true

var _built := false
var _instances := 0
var _batches := 0
var _excluded := 0
var _clustered := 0
## 全部落点（世界 XZ，与 MultiMesh 实例同序生成）：无头自检读它统计落位/禁区；
## 渲染器无关（dummy 渲染下 MultiMesh 实例矩阵不下发，但落点表永远真实）。
var _points: Array[Vector2] = []
var _probe := "grass=0"


func _ready() -> void:
	if auto_build and not _built:
		rebuild()


## 清空并重建（探针 / 自检 / 调参后重撒）。
func rebuild() -> void:
	for c in get_children():
		remove_child(c)
		c.queue_free()
	_instances = 0
	_batches = 0
	_excluded = 0
	_clustered = 0
	_points.clear()
	var scenes: Array = []
	for ps in variant_scenes:
		if ps != null:
			scenes.append(ps)
	if scenes.is_empty():
		_probe = "grass=0 batches=0"
		return
	var rng := RandomNumberGenerator.new()
	rng.seed = seed_val
	var lists: Array = []
	for _i in scenes.size():
		lists.append([])

	# --- ① 基础撒点：面积内均匀，禁区硬拒，克制区概率打折 + 缩小 ---
	var want := int(round(float(base_count) * maxf(grass_density_mult, 0.0)))
	var tries := 0
	var made := 0
	while made < want and tries < want * 10:
		tries += 1
		var x := rng.randf_range(area_rect.position.x, area_rect.end.x)
		var z := rng.randf_range(area_rect.position.y, area_rect.end.y)
		if _in_any(exclude_rects, x, z):
			_excluded += 1
			continue
		var restrained := _in_any(restrain_rects, x, z)
		if restrained and rng.randf() > restrain_density:
			continue
		var s := rng.randf_range(grass_scale_range.x, grass_scale_range.y)
		if restrained:
			s *= restrain_scale
		_push(lists, scenes.size(), rng, x, z, s)
		made += 1

	# --- ② 簇群：岩脚 / 树根 / 营缘 / 坡翼，半径内密度向外衰减 ---
	var per := int(round(float(cluster_count) * maxf(grass_density_mult, 0.0)))
	for raw in cluster_centers:
		var c: Vector2 = raw
		for _j in per:
			var ang := rng.randf_range(0.0, TAU)
			var rr := cluster_radius * sqrt(rng.randf()) * rng.randf_range(0.72, 1.0)
			var x2 := c.x + cos(ang) * rr
			var z2 := c.y + sin(ang) * rr
			if _in_any(exclude_rects, x2, z2):
				_excluded += 1
				continue
			if _in_any(restrain_rects, x2, z2) and rng.randf() > restrain_density:
				continue
			var s2 := rng.randf_range(grass_scale_range.x, grass_scale_range.y) * 1.06
			_push(lists, scenes.size(), rng, x2, z2, s2)
			_clustered += 1

	# --- ③ 每个变体一条 MultiMesh ---
	var mat := _wind_material()
	for v in scenes.size():
		var spots: Array = lists[v]
		if spots.is_empty():
			continue
		var ps := scenes[v] as PackedScene
		var inst: Node = ps.instantiate()
		var src_mi := _first_mesh_instance(inst)
		var mesh: Mesh = src_mi.mesh if src_mi != null else null
		inst.free()
		if mesh == null:
			continue
		var mm := MultiMesh.new()
		mm.transform_format = MultiMesh.TRANSFORM_3D
		mm.mesh = mesh
		mm.instance_count = spots.size()
		for i in spots.size():
			var sp: Array = spots[i]
			var basis := Basis(Vector3.UP, float(sp[3])).scaled(Vector3.ONE * float(sp[2]))
			mm.set_instance_transform(i, Transform3D(basis, Vector3(float(sp[0]), 0.0, float(sp[1]))))
		var mmi := MultiMeshInstance3D.new()
		mmi.name = "Grass_%d" % v
		mmi.multimesh = mm
		mmi.material_override = mat
		mmi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_ON if cast_shadow \
			else GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		add_child(mmi)
		_instances += spots.size()
		_batches += 1
	_built = true
	_probe = "grass=%d batches=%d excluded=%d clustered=%d" % [
		_instances, _batches, _excluded, _clustered]


## 运行时真值探针（--check / --shot 读它，不读源码）。
func probe() -> String:
	return _probe


func instance_count() -> int:
	return _instances


## 全部落点（Vector2 世界 XZ 数组；顺序 = 生成顺序）。
func instance_points() -> Array:
	return _points


func batch_count() -> int:
	return _batches


func _push(lists: Array, n: int, rng: RandomNumberGenerator, x: float, z: float, s: float) -> void:
	var v := _pick_variant(rng, n)
	(lists[v] as Array).append([x, z, s, rng.randf_range(0.0, TAU)])
	_points.append(Vector2(x, z))


func _pick_variant(rng: RandomNumberGenerator, n: int) -> int:
	var total := 0.0
	for i in n:
		total += float(VARIANT_WEIGHT[i]) if i < VARIANT_WEIGHT.size() else 0.2
	var roll := rng.randf() * total
	var acc := 0.0
	for i in n:
		acc += float(VARIANT_WEIGHT[i]) if i < VARIANT_WEIGHT.size() else 0.2
		if roll <= acc:
			return i
	return n - 1


func _wind_material() -> ShaderMaterial:
	var mat := ShaderMaterial.new()
	if ResourceLoader.exists(WIND_SHADER):
		mat.shader = load(WIND_SHADER) as Shader
	mat.set_shader_parameter("wind_strength", wind_strength)
	mat.set_shader_parameter("wind_speed", wind_speed)
	mat.set_shader_parameter("sway_height", sway_height)
	mat.set_shader_parameter("tint", grass_tint)
	mat.set_shader_parameter("value_mult", value_mult)
	return mat


func _first_mesh_instance(root: Node) -> MeshInstance3D:
	var stack: Array[Node] = [root]
	while not stack.is_empty():
		var n: Node = stack.pop_back()
		var mi := n as MeshInstance3D
		if mi != null and mi.mesh != null:
			return mi
		for c in n.get_children():
			stack.append(c)
	return null


func _in_any(list: Array[Rect2], x: float, z: float) -> bool:
	for r in list:
		if r.has_point(Vector2(x, z)):
			return true
	return false
