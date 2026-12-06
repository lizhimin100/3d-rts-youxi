extends SceneTree
## QA：打印每座建筑当前实际使用的模型 / 材质 / 三角面 / LOD 档位。
## 用法：
##   godot --headless --path . --script Tools/检查建筑资产.gd
##   godot --headless --path . --script Tools/检查建筑资产.gd -- --id=watchtower
##
## 2026-12-06 BATON_1 重写：旧版读 `UnitTable.build_units()` + `UnitDef`（C# 迁移前的
## GDScript 卡体系，已物理删除），整个脚本 Parse Error。现在唯一数值源是
## `Content/data/planning.json` 的 `buildings[]`，这里直接用 JSON 解析读。
## 只做只读探针，不改任何数据。

const PLANNING_PATH := "res://Content/data/planning.json"
## 铁誓资产包的材质名（数一数还有多少面在用旧图集材质）
const 包材质名: Array[String] = ["team", "team_trim", "主体", "自发光"]


func _init() -> void:
	var 只看 := ""
	for a in OS.get_cmdline_user_args():
		var s := String(a)
		if s.begins_with("--id="):
			只看 = s.substr(5)
	var 楼表 := _读建筑表()
	if 楼表.is_empty():
		print("[建筑检查] 读不到建筑表：", PLANNING_PATH)
		quit(1)
		return
	var 总数 := 0
	for d in 楼表:
		var id := String(d.get("id", ""))
		if not 只看.is_empty() and id != 只看:
			continue
		_查一座(d)
		总数 += 1
	print("——————————————————————————————")
	print("[建筑检查] 共 %d 座；铁誓资产包材质出现次数 = %d" % [总数, _数包材质(楼表, 只看)])
	quit()


## 读 `planning.json` → `buildings[]`；解析失败返回空数组（绝不抛错中断）。
func _读建筑表() -> Array:
	if not FileAccess.file_exists(PLANNING_PATH):
		return []
	var 文本 := FileAccess.get_file_as_string(PLANNING_PATH)
	var 数据: Variant = JSON.parse_string(文本)
	if 数据 is not Dictionary:
		return []
	var 楼: Variant = (数据 as Dictionary).get("buildings", [])
	return 楼 if 楼 is Array else []


func _查一座(d: Dictionary) -> void:
	var id := String(d.get("id", "?"))
	print("——————————————————————————————")
	print("[建筑检查] %s（%s）" % [String(d.get("display_name", id)), id])
	var 路径 := String(d.get("model_path", ""))
	var 比例 := float(d.get("model_scale", 1.0))
	print("    model_path   = ", 路径)
	print("    model_scale  = ", 比例)
	# 这几项在建筑表里是可选的（缺就打印 "-"，别让探针因为缺字段崩掉）
	print("    footprint    = ", _可选(d, "footprint"))
	print("    height       = ", _可选(d, "height"))
	print("    body_radius  = ", _可选(d, "body_radius"),
		"  selection_radius = ", _可选(d, "selection_radius"))
	if 路径.is_empty():
		print("    （没有 model_path，跳过模型统计）")
		return
	if not ResourceLoader.exists(路径):
		print("    ✗ 模型文件不存在：", 路径)
		return
	var shell: Node3D = ModelFactory.load_model(路径, 比例)
	if shell == null:
		print("    ✗ load_model 返回 null")
		return
	var meshes := _网格(shell)
	print("    LOD 档位     = ", _lod档位(shell))
	print("    网格数       = ", meshes.size(), "  三角面 = ", ModelFactory.count_triangles(shell))
	print("    材质名       = ", _材质名(meshes))
	shell.queue_free()


func _可选(d: Dictionary, 键: String) -> String:
	if not d.has(键):
		return "-"
	return str(d.get(键))


func _网格(root: Node) -> Array[MeshInstance3D]:
	var out: Array[MeshInstance3D] = []
	if root == null:
		return out
	var 栈: Array[Node] = [root]
	while not 栈.is_empty():
		var n: Node = 栈.pop_back()
		if n is MeshInstance3D:
			out.append(n as MeshInstance3D)
		for c in n.get_children():
			栈.append(c)
	return out


## `模型工厂.load_model` 会把多档 LOD 收进一个叫 `LOD组` 的子节点；没有就是单档。
func _lod档位(shell: Node3D) -> int:
	if shell == null:
		return 0
	var g := shell.get_node_or_null("LOD组")
	if g == null:
		return 1
	return g.get_child_count()


func _材质名(meshes: Array[MeshInstance3D]) -> Array[String]:
	var names: Array[String] = []
	for mi in meshes:
		if mi.mesh == null:
			continue
		for i in mi.mesh.get_surface_count():
			var m: Material = mi.get_active_material(i)
			var nm := "?"
			if m != null:
				nm = String(m.resource_name)
				if nm.is_empty() and not m.resource_path.is_empty():
					nm = m.resource_path.get_file().get_basename()
			if not names.has(nm):
				names.append(nm)
	return names


func _数包材质(楼表: Array, 只看: String) -> int:
	var n := 0
	for d in 楼表:
		var dd: Dictionary = d
		if not 只看.is_empty() and String(dd.get("id", "")) != 只看:
			continue
		var 路径 := String(dd.get("model_path", ""))
		if 路径.is_empty() or not ResourceLoader.exists(路径):
			continue
		var shell: Node3D = ModelFactory.load_model(路径, float(dd.get("model_scale", 1.0)))
		for mi in _网格(shell):
			if mi.mesh == null:
				continue
			for i in mi.mesh.get_surface_count():
				var m: Material = mi.get_active_material(i)
				if m == null:
					continue
				if 包材质名.has(String(m.resource_name)):
					n += 1
		shell.queue_free()
	return n
