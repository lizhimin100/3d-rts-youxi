extends Control
## 职责：7 层微缩路线图（节点 + 暗金路径连线 + 状态高亮）。
## 属于：Screens/run
## 纪律：节点位置只是表现；可达性 / 已通关 / 当前层全部来自 RunState 快照。

signal node_selected(node_id: int)

const NODE_SCENE := preload("res://Screens/run/RunMapNode.tscn")
const ICON_DIR := "res://Content/ui/icons/"

@onready var _nodes_root: Control = %Nodes
@onready var _title: Label = %Title
@onready var _subtitle: Label = %Subtitle
@onready var _hint: Label = %Hint
@onready var _legend: HBoxContainer = %Legend

var _info: Dictionary = {}
var _nodes: Array[Control] = []
var _centers: Dictionary = {}
var _layout_dirty := true


func _ready() -> void:
	set_process(false)
	resized.connect(_on_resized)
	setup_texts()


func _on_resized() -> void:
	_layout_dirty = true
	call_deferred("_layout_nodes")


func setup_texts() -> void:
	_title.text = I18n.t("run.map.title")
	_hint.text = I18n.t("run.map.hint")
	_fill_legend()


func _fill_legend() -> void:
	if _legend == null:
		return
	var types := ["battle", "elite", "shop", "campfire", "boss"]
	var labels := _legend.get_children()
	for i in range(mini(types.size(), labels.size())):
		var row: Node = labels[i]
		var icon := row.get_node_or_null("Icon") as TextureRect
		var label := row.get_node_or_null("Label") as Label
		if icon != null:
			var path := ICON_DIR + "run_node_" + String(types[i]) + ".svg"
			if ResourceLoader.exists(path):
				icon.texture = load(path) as Texture2D
		if label != null:
			label.text = I18n.t("run.map.type." + String(types[i]))


## info = RunInfo 快照（nodes / layer / layers / available）。
func set_map(info: Dictionary) -> void:
	_info = info
	_clear_nodes()
	var layers := maxi(int(info.get("layers", 7)), 1)
	var layer := maxi(int(info.get("layer", 0)), 0)
	_subtitle.text = I18n.t("run.map.progress", {
		"layer": clampi(layer + 1, 1, layers),
		"layers": layers,
	})
	for raw in info.get("nodes", []):
		var row: Dictionary = raw
		var node: Control = NODE_SCENE.instantiate()
		node.name = "RunNode_%d" % int(row.get("id", 0))
		_nodes_root.add_child(node)
		var node_type := String(row.get("type", "battle"))
		node.call("setup", row, ICON_DIR + "run_node_" + node_type + ".svg")
		node.connect("node_pressed", _on_node_pressed)
		_nodes.append(node)
	_layout_dirty = true
	call_deferred("_layout_nodes")
	queue_redraw()


func _clear_nodes() -> void:
	for node in _nodes:
		if is_instance_valid(node):
			# 先摘出树再排队释放：否则旧节点姓名会占位一帧，新节点被改名成 @Button@N。
			_nodes_root.remove_child(node)
			node.queue_free()
	_nodes.clear()
	_centers.clear()


func _on_node_pressed(node_id: int) -> void:
	node_selected.emit(node_id)


func _map_rect() -> Rect2:
	var w := maxf(size.x, 900.0)
	var h := maxf(size.y, 640.0)
	return Rect2(150.0, 120.0, maxf(w - 300.0, 420.0), maxf(h - 216.0, 380.0))


func _layout_nodes() -> void:
	if not _layout_dirty:
		return
	_layout_dirty = false
	if _nodes.is_empty():
		return
	var rect := _map_rect()
	var layers := maxi(int(_info.get("layers", 7)), 1)
	var by_layer: Dictionary = {}
	for raw in _info.get("nodes", []):
		var row: Dictionary = raw
		var layer := int(row.get("layer", 1))
		if not by_layer.has(layer):
			by_layer[layer] = []
		(by_layer[layer] as Array).append(row)
	for layer in by_layer.keys():
		var rows: Array = by_layer[layer]
		rows.sort_custom(func(a: Dictionary, b: Dictionary) -> bool:
			return int(a.get("index", 0)) < int(b.get("index", 0)))
		var t := float(int(layer) - 1) / float(maxi(layers - 1, 1))
		var y := lerpf(rect.end.y - 52.0, rect.position.y + 52.0, t)
		var count := rows.size()
		for i in range(count):
			var row: Dictionary = rows[i]
			var x := rect.position.x + rect.size.x * 0.5
			if count > 1:
				x += (float(i) - 0.5) * rect.size.x * 0.22
			_centers[int(row.get("id", -1))] = Vector2(x, y)
			var node := _node_for_id(int(row.get("id", -1)))
			if node != null:
				var s := node.custom_minimum_size
				node.position = Vector2(x, y) - s * 0.5
				node.size = s
	queue_redraw()


func _node_for_id(id: int) -> Control:
	if id < 0 or id >= _nodes.size():
		return null
	for node in _nodes:
		if int(node.get("node_id")) == id:
			return node
	return null


func _draw() -> void:
	# 背景在根节点自绘：这样连线与层号一定在背景之上、节点控件之下。
	draw_rect(Rect2(Vector2.ZERO, size), Color(0.043, 0.035, 0.027, 1))
	if _centers.is_empty():
		return
	var rect := _map_rect()
	var font := ThemeDB.fallback_font
	for raw in _info.get("nodes", []):
		var from: Dictionary = raw
		var from_id := int(from.get("id", -1))
		if not _centers.has(from_id):
			continue
		for next_id in from.get("next", []):
			var to_id := int(next_id)
			if not _centers.has(to_id):
				continue
			var a: Vector2 = _centers[from_id]
			var b: Vector2 = _centers[to_id]
			var color := _path_color(from_id, to_id)
			draw_line(a, b, Color(0.851, 0.71, 0.361, 0.16), 10.0, true)
			draw_line(a, b, color, 3.0, true)
	# 左侧层号（纯数字，不进 ui.csv）
	var layers := maxi(int(_info.get("layers", 7)), 1)
	for i in range(layers):
		var t := float(i) / float(maxi(layers - 1, 1))
		var y := lerpf(rect.end.y - 52.0, rect.position.y + 52.0, t)
		draw_string(font, Vector2(58.0, y + 7.0), str(i + 1),
			HORIZONTAL_ALIGNMENT_RIGHT, 58.0, 20, Color(0.851, 0.71, 0.361, 0.95))


func _path_color(from_id: int, to_id: int) -> Color:
	var from_state := ""
	var to_state := ""
	for raw in _info.get("nodes", []):
		var row: Dictionary = raw
		if int(row.get("id", -1)) == from_id:
			from_state = String(row.get("state", ""))
		if int(row.get("id", -1)) == to_id:
			to_state = String(row.get("state", ""))
	if from_state == "completed" and to_state != "locked":
		return Color(0.851, 0.71, 0.361, 0.8)
	if to_state == "available":
		return Color(0.851, 0.71, 0.361, 0.6)
	return Color(0.55, 0.45, 0.28, 0.52)


func probe_text() -> String:
	var available := 0
	for raw in _info.get("nodes", []):
		if String((raw as Dictionary).get("state", "")) == "available":
			available += 1
	return "nodes=%d available=%d layer=%d layers=%d" % [
		_nodes.size(), available, int(_info.get("layer", 0)), int(_info.get("layers", 7))]
