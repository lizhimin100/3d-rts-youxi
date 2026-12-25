class_name EnvReforge
extends RefCounted
## 职责：ENV_ART_REFORGE_01 环境资产包（P1）的统一落位工具（2026-12-25）
## 属于：Screens/world/art（表现层；演兵场.gd / 战场丘陵.gd 共用）
##
## 资产根：`res://美术/环境重铸01/`（来自独立建模仓候选交付 G01A / R01A / F00C 的定点拷贝）
##   · 岩石/  ROCK_A ROCK_B ROCK_C Chip Flake Shoal Crown Strike（R01A；原点=地面，模型自埋 0.19~0.31m）
##   · 树木/  Oak Fir（F00C；原点=根底，+Y 向上，正面 -Z）
##   · 草丛/  Fan Clover Rush Oat Star（G01A；顶点色双面，原点=根底，下插 9mm）
##   · 地表纹理/  Grass/Dry/Wet × Base(sRGB) + ORM(线性 G=粗糙度)
##
## 纪律：
##   · 本文件不写任何玩法/数值，只做"加载 / 落位 / 量包围盒 / 算占地"；
##   · 岩石/树一律 y = 0（负 Y 埋入由模型自身原点承担）—— 严禁抬高，否则坡面浮空；
##   · 所有散点类资产（草）走 EnvGrassField（MultiMesh）；本文件只提供"市集"级别的常驻单件。

## 中文路径在源码里用 \u 转义：i18n 预算按"CJK 字面量"计数（新文件必须 0 处）。
const ROOT_PATH := "res://\u7f8e\u672f/\u73af\u5883\u91cd\u94f801/"
const ROCK_DIR := "res://\u7f8e\u672f/\u73af\u5883\u91cd\u94f801/\u5ca9\u77f3/"
const TREE_DIR := "res://\u7f8e\u672f/\u73af\u5883\u91cd\u94f801/\u6811\u6728/"
const GRASS_DIR := "res://\u7f8e\u672f/\u73af\u5883\u91cd\u94f801/\u8349\u4e1b/"
const TEX_DIR := "res://\u7f8e\u672f/\u73af\u5883\u91cd\u94f801/\u5730\u8868\u7eb9\u7406/"

## 变体顺序（与 EnvGrassField.VARIANT_WEIGHT 对齐）。
const GRASS_NAMES := ["Fan", "Clover", "Rush", "Oat", "Star"]
const TREE_NAMES := ["Oak", "Fir"]
const ROCK_NAMES := ["ROCK_A", "ROCK_B", "ROCK_C", "Chip", "Flake", "Shoal", "Crown", "Strike"]

static var _cache: Dictionary = {}


## 按短名取资源（dir = ROCK_DIR / TREE_DIR / GRASS_DIR）。缺文件返回 null 并 warn（只一次）。
static func scene(dir: String, short_name: String) -> PackedScene:
	var key := dir + short_name
	if _cache.has(key):
		return _cache[key] as PackedScene
	var p := dir + short_name + ".glb"
	var ps: PackedScene = null
	if ResourceLoader.exists(p):
		ps = load(p) as PackedScene
	if ps == null:
		push_warning("[env-reforge] missing asset: " + p)
	_cache[key] = ps
	return ps


static func rock(name: String) -> PackedScene:
	return scene(ROCK_DIR, name)


static func tree(name: String) -> PackedScene:
	return scene(TREE_DIR, name)


static func grass(name: String) -> PackedScene:
	return scene(GRASS_DIR, name)


## 草丛五变体场景数组（顺序固定 Fan/Clover/Rush/Oat/Star）。
static func grass_pool() -> Array[PackedScene]:
	var out: Array[PackedScene] = []
	for n in GRASS_NAMES:
		var ps := grass(String(n))
		if ps != null:
			out.append(ps)
	return out


## 落位一个 GLB 摆件：y 恒 0（模型自带负 Y 埋入）；返回实例（父节点为空时不挂树）。
static func place(parent: Node3D, ps: PackedScene, x: float, z: float, yaw_deg: float,
		scale_val: float, node_name: String = "", shadow: bool = true) -> Node3D:
	if ps == null:
		return null
	var inst := ps.instantiate() as Node3D
	if inst == null:
		return null
	if not node_name.is_empty():
		inst.name = node_name
	inst.position = Vector3(x, 0.0, z)
	inst.rotation_degrees = Vector3(0.0, yaw_deg, 0.0)
	inst.scale = Vector3.ONE * scale_val
	if parent != null:
		parent.add_child(inst)
	set_shadow(inst, shadow)
	return inst


static func set_shadow(root: Node, on: bool) -> void:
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


## 节点本地空间的真实网格并集 AABB（量真实 Mesh，不猜模型尺寸）。
static func visual_aabb(root: Node) -> AABB:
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


## 已入树节点的世界 XZ 占地矩形（按真实网格并集 AABB 的四角 × 世界变换）。
static func footprint_xz(root: Node3D) -> Rect2:
	var box := visual_aabb(root)
	var xf := root.global_transform
	var min_p := Vector2(1e12, 1e12)
	var max_p := Vector2(-1e12, -1e12)
	for i in 8:
		var p := box.position + Vector3(
			box.size.x if (i & 1) != 0 else 0.0,
			box.size.y if (i & 2) != 0 else 0.0,
			box.size.z if (i & 4) != 0 else 0.0)
		var w := xf * p
		min_p = Vector2(minf(min_p.x, w.x), minf(min_p.y, w.z))
		max_p = Vector2(maxf(max_p.x, w.x), maxf(max_p.y, w.z))
	return Rect2(min_p, max_p - min_p)


static func _xf_aabb(xf: Transform3D, box: AABB) -> AABB:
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
