extends Node3D
## 职责：**规划期格子里的迷你防御塔**（2026-12-05 BATON_4）。
## 属于：Screens/world/battle（表现层）
##
## 为什么单独一层：
##   · 棋盘建筑层只画"格子左上角的哨塔建筑本体"，塔是**战场实体**（开战才由 ArmyPlan 立起来），
##     两层职责不同，不能混在一起；
##   · 玩家打出「哨塔策略」的瞬间必须立刻看见"这一格已经构筑了几座塔"，
##     否则规划期的"建塔"没有反馈 —— 这是本层的唯一职责。
##
## 纪律：
##   · 位置 / 序号 / `×N` 角标全部来自 Model（`BoardSession.TowerPreviewMarks` → 世界米），
##     这里**不自己算格子几何**、不判断"该摆几座"；
##   · 模型只走 units.json 的 model_path（真实 GLB），缩放 = model_scale × 塔体型倍率 × 规划期迷你比例，
##     全部来自数据（juice_config.json 的 tower 段）；
##   · 新出现的塔带一次"落位弹跳"；切开战 / 新回合清空时整层淡出清掉。

const Juice := preload("res://Screens/world/art/juice_config.gd")
const PLAYER_COLOR := Color(0.36, 0.62, 0.98)

var _defs: Dictionary = {}
var _ground: Callable = Callable()
var _built: Dictionary = {}          # "tile:index" -> record
var _marks: Array = []
var _last_sig := ""
var _spawned_total := 0


func configure(unit_defs: Dictionary) -> void:
	_defs = unit_defs


func set_ground(fn: Callable) -> void:
	_ground = fn


## 同步一次摆位清单（Model 每帧给同一份；签名不变就完全不动）。
func set_marks(marks: Array) -> void:
	_marks = marks
	var sig := _signature(marks)
	if sig == _last_sig:
		return
	_last_sig = sig
	var live := {}
	for m in marks:
		var row: Dictionary = m
		var key := "%d:%d" % [int(row.get("tile", 0)), int(row.get("index", 0))]
		live[key] = true
		if _built.has(key):
			var rec0: Dictionary = _built[key]
			_update_badge(rec0, int(row.get("badge", 0)))
			continue
		_built[key] = _make(row)
	for key in _built.keys():
		if live.has(key):
			continue
		var rec1: Dictionary = _built[key]
		_retire(rec1)
		_built.erase(key)


func clear() -> void:
	for key in _built.keys():
		var rec: Dictionary = _built[key]
		_retire(rec)
	_built.clear()
	_marks = []
	_last_sig = ""


func _signature(marks: Array) -> String:
	var parts := PackedStringArray()
	for m in marks:
		var row: Dictionary = m
		parts.append("%d/%d/%s/%.2f/%.2f/%d" % [
			int(row.get("tile", 0)), int(row.get("index", 0)), String(row.get("unit_id", "")),
			float(row.get("x", 0.0)), float(row.get("z", 0.0)), int(row.get("badge", 0))])
	return "|".join(parts)


func _make(row: Dictionary) -> Dictionary:
	var unit_id := String(row.get("unit_id", ""))
	var def: Dictionary = _defs.get(unit_id, {})
	var x := float(row.get("x", 0.0))
	var z := float(row.get("z", 0.0))
	var y := _h(x, z)

	var root := Node3D.new()
	root.name = "MiniTower_%d_%d" % [int(row.get("tile", 0)), int(row.get("index", 0))]
	root.position = Vector3(x, y, z)
	add_child(root)

	var rec := {"root": root, "model": null, "badge": null, "badge_n": 0}
	var path := String(def.get("model_path", ""))
	if path.is_empty() or not ResourceLoader.exists(path):
		return rec
	var scale := float(def.get("model_scale", 1.0)) * Juice.tower_visual_scale() * Juice.tower_planning_scale()
	var model: Node3D = ArtKit.build_model(path, scale, Vector3(0.9, 1.4, 0.9))
	if model == null:
		return rec
	_hide_helper_meshes(model)
	ArtKit.apply_team_color(model, PLAYER_COLOR)
	root.add_child(model)
	rec["model"] = model

	# 落位弹跳：从 0.35 m 高处落下 + 压扁回弹（0.26s），只播一次，不打断后续刷新。
	root.position.y = y + 0.35
	var t := create_tween().set_parallel(true)
	t.set_trans(Tween.TRANS_QUAD)
	t.tween_property(root, "position:y", y, 0.26).set_ease(Tween.EASE_IN)
	t.tween_callback(func() -> void: _squash(root, model))
	_spawned_total += 1

	_update_badge(rec, int(row.get("badge", 0)))
	return rec


func _squash(root: Node3D, model: Node3D) -> void:
	if not is_instance_valid(root) or not is_instance_valid(model):
		return
	var base := model.scale
	model.scale = Vector3(base.x * 1.06, base.y * 0.90, base.z * 1.06)
	var t := create_tween()
	t.set_trans(Tween.TRANS_BACK).set_ease(Tween.EASE_OUT)
	t.tween_property(model, "scale", base, 0.18)


## `×N` 数量角标（超出排布上限时挂在最后那一座迷你塔头顶）。
func _update_badge(rec: Dictionary, n: int) -> void:
	if int(rec.get("badge_n", 0)) == n:
		return
	rec["badge_n"] = n
	var root: Node3D = rec.get("root", null)
	if root == null or not is_instance_valid(root):
		return
	var lbl: Label3D = rec.get("badge", null)
	if n <= 1:
		if lbl != null and is_instance_valid(lbl):
			lbl.visible = false
		return
	if lbl == null or not is_instance_valid(lbl):
		lbl = Label3D.new()
		lbl.billboard = BaseMaterial3D.BILLBOARD_ENABLED
		lbl.no_depth_test = true
		lbl.font_size = 44
		lbl.outline_size = 10
		lbl.pixel_size = 0.0072
		lbl.modulate = Juice.tower_badge_color()
		lbl.outline_modulate = Color(0.06, 0.05, 0.04, 0.92)
		lbl.position = Vector3(0.0, 1.85, 0.0)
		root.add_child(lbl)
		rec["badge"] = lbl
	lbl.text = "×%d" % n
	lbl.visible = true


func _retire(rec: Dictionary) -> void:
	var root: Node3D = rec.get("root", null)
	if root == null or not is_instance_valid(root):
		return
	var t := create_tween()
	t.tween_property(root, "scale", Vector3(0.01, 0.01, 0.01), 0.14)
	t.tween_callback(func() -> void:
		if is_instance_valid(root):
			root.queue_free())


func _hide_helper_meshes(root: Node) -> void:
	for c in root.get_children():
		if String(c.name).begins_with("ground_ref"):
			if c is Node3D:
				(c as Node3D).visible = false
			continue
		_hide_helper_meshes(c)


func _h(x: float, z: float) -> float:
	if _ground.is_valid():
		return float(_ground.call(x, z))
	return 0.0


# ===========================================================================
# 探针（截图 / 自检读运行时真值 —— 不读配置、不读源码）
# ===========================================================================
## `towers=N tiles=K badges=B spawned=S`；另附第一座的屏幕读数用 `first_line()`。
func probe_text() -> String:
	var tiles := {}
	var badges := 0
	var live := 0
	for key in _built.keys():
		var rec: Dictionary = _built[key]
		var root: Node3D = rec.get("root", null)
		if root == null or not is_instance_valid(root) or not root.visible:
			continue
		live += 1
		var parts := String(key).split(":")
		tiles[int(parts[0])] = true
		if int(rec.get("badge_n", 0)) > 1:
			badges += 1
	return "towers=%d tiles=%d badges=%d spawned=%d" % [live, tiles.size(), badges, _spawned_total]


## 第一座迷你塔的世界坐标与高度（截图断言"真的站在格子里"）。
func first_line() -> String:
	for key in _built.keys():
		var rec: Dictionary = _built[key]
		var root: Node3D = rec.get("root", null)
		if root == null or not is_instance_valid(root):
			continue
		var model: Node3D = rec.get("model", null)
		var scale := Vector3.ZERO
		if model != null and is_instance_valid(model):
			scale = model.scale
		return "key=%s x=%.2f y=%.2f z=%.2f scale=%.3f" % [String(key), root.position.x,
			root.position.y, root.position.z, scale.y]
	return "key=none"
