extends Control
## 职责：魔兽羊皮纸风 × 杀戮尖塔美感的 9 层多岔路大地图（滚动 / 虚线 / 节点 / 图例）。
## 属于：Screens/run
## 纪律：节点位置只是表现；可达性 / 已通关 / 当前层全部来自 RunState 快照。
##       底图 / 卷轴轴头 / 节点剪影 / 蜡封全部是 Content/ui/textures/map 的可换图槽位；
##       底图色调、暗角、虚线粗细与弧度、抖动幅度都是本脚本的导出属性，制作人可在编辑器直接调。

signal node_selected(node_id: int)

const Juice := preload("res://Screens/world/art/juice_config.gd")
const NODE_SCENE := preload("res://Screens/run/RunMapNode.tscn")
const MAP_ICON_DIR := "res://Content/ui/textures/map/"
const MAP_TYPES := ["battle", "elite", "shop", "campfire", "event", "boss"]

## 布局参数（编辑器可调）；对比度 / 透明度 / 虚线宽色 / 底托描边一律读
## `juice_config.json` 的 `map_visual` 段 —— 本脚本不写死任何观感数值。
@export var jitter_x := 24.0
@export var jitter_y := 14.0
@export var column_spread := 0.82
@export var layer_spacing := 128.0
@export var top_padding := 76.0
@export var bottom_padding := 66.0
@export var side_padding := 82.0
@export var scroll_speed := 260.0
@export var scroll_smooth := 11.0

@onready var _parchment: TextureRect = %Parchment
@onready var _vignette: TextureRect = %Vignette
@onready var _clip: Control = %MapClip
@onready var _lines: Control = %MapLines
@onready var _title: Label = %Title
@onready var _subtitle: Label = %Subtitle
@onready var _hint: Label = %Hint
@onready var _legend: VBoxContainer = %LegendRows

var _info: Dictionary = {}
## BATON_15B：带 display 层级的节点行（available / reachable / completed / locked）。
var _rows: Array = []
var _nodes: Array[Control] = []
var _centers: Dictionary = {}
var _scroll := 0.0
var _scroll_target := 0.0
var _content_height := 1200.0
var _layout_dirty := true
var _seed := 0

## 截图 / 自检读数（shot_runner 直接读场景属性）。
var map_probe := ""
var scroll_probe := ""


func _ready() -> void:
	set_process(false)
	resized.connect(_on_resized)
	_clip.gui_input.connect(_on_clip_gui_input)
	_clip.resized.connect(_on_resized)
	_apply_visual_knobs()
	setup_texts()


func _apply_visual_knobs() -> void:
	# 羊皮纸压稳：底图整体收一点亮度/饱和度，让前景徽章与深墨虚线成为视觉主角。
	_parchment.modulate = Juice.map_parchment_tint()
	_vignette.modulate = Color(1, 1, 1, Juice.map_vignette_strength())


func setup_texts() -> void:
	_title.text = I18n.t("run.map.title")
	_hint.text = I18n.t("run.map.hint")
	var legend_title := get_node_or_null("%LegendTitle") as Label
	if legend_title != null:
		legend_title.text = I18n.t("run.map.legend.title")
	_fill_legend()
	if not _info.is_empty():
		set_map(_info)


func _fill_legend() -> void:
	if _legend == null:
		return
	var rows := _legend.get_children()
	for i in range(mini(MAP_TYPES.size(), rows.size())):
		var row: Node = rows[i]
		var type := String(MAP_TYPES[i])
		var icon := row.get_node_or_null("Icon") as TextureRect
		var label := row.get_node_or_null("Label") as Label
		if icon != null:
			var path := MAP_ICON_DIR + "node_" + type + ".svg"
			if not ResourceLoader.exists(path):
				path = "res://Content/ui/icons/run_node_" + type + ".svg"
			if ResourceLoader.exists(path):
				icon.texture = load(path) as Texture2D
		if label != null:
			label.text = I18n.t("run.map.type." + type)


## info = RunInfo 快照（nodes / layer / layers / available / seed）。
func set_map(info: Dictionary) -> void:
	_info = info
	_seed = int(info.get("seed", 0))
	_clear_nodes()
	var layers := maxi(int(info.get("layers", 9)), 1)
	var layer := maxi(int(info.get("layer", 0)), 0)
	_subtitle.text = I18n.t("run.map.progress", {
		"layer": clampi(layer + 1, 1, layers),
		"layers": layers,
	})
	_rows = _rows_with_display(info.get("nodes", []))
	for raw in _rows:
		var row: Dictionary = raw
		var node: Control = NODE_SCENE.instantiate()
		node.name = "RunNode_%d" % int(row.get("id", 0))
		_clip.add_child(node)
		node.call("setup", row, MAP_ICON_DIR + "node_" + String(row.get("type", "battle")) + ".svg",
			-1.0)
		node.connect("node_pressed", _on_node_pressed)
		_nodes.append(node)
	_layout_dirty = true
	_update_probe()
	call_deferred("_layout_nodes", true)


## 展示层级推导（只看拓扑，不改规则）：
##   completed = 已通关；available = 当前可选；
##   reachable = 从任一 available 沿 next 还能走到的节点（含岔路整条）；
##   locked    = 已错过的分支 / 更深但当前走不到的节点。
func _rows_with_display(nodes: Array) -> Array:
	var by_id: Dictionary = {}
	var display: Dictionary = {}
	var queue: Array = []
	for raw in nodes:
		var row: Dictionary = raw
		var id := int(row.get("id", -1))
		by_id[id] = row
		var st := String(row.get("state", "locked"))
		if st == "completed":
			display[id] = "completed"
		elif st == "available":
			display[id] = "available"
			queue.append(id)
	var guard := 0
	while not queue.is_empty() and guard < 512:
		guard += 1
		var id := int(queue.pop_front())
		var row: Dictionary = by_id.get(id, {})
		for next_raw in row.get("next", []):
			var to_id := int(next_raw)
			if display.has(to_id):
				continue
			display[to_id] = "reachable"
			queue.append(to_id)
	var out: Array = []
	for raw in nodes:
		var row: Dictionary = raw
		var id := int(row.get("id", -1))
		var copy := row.duplicate()
		copy["display"] = String(display.get(id, "locked"))
		out.append(copy)
	return out


func _clear_nodes() -> void:
	for node in _nodes:
		if is_instance_valid(node):
			_clip.remove_child(node)
			node.queue_free()
	_nodes.clear()
	_centers.clear()


func _on_resized() -> void:
	_layout_dirty = true
	call_deferred("_layout_nodes", false)


func _on_node_pressed(node_id: int) -> void:
	node_selected.emit(node_id)


func _clip_size() -> Vector2:
	return Vector2(maxf(_clip.size.x, 480.0), maxf(_clip.size.y, 360.0))


func _layout_nodes(focus_layer: bool) -> void:
	if not _layout_dirty and not focus_layer:
		return
	_layout_dirty = false
	if _nodes.is_empty():
		return
	var clip := _clip_size()
	var layers := maxi(int(_info.get("layers", 9)), 1)
	# 1920×1080 下让 9 层完整进画；窗口更矮时自动恢复可滚动（spacing 不小于 70）。
	var fit := (clip.y - top_padding - bottom_padding) / float(maxi(layers - 1, 1))
	var spacing := minf(layer_spacing, maxf(fit, 70.0))
	_content_height = maxf(clip.y, top_padding + bottom_padding + float(layers - 1) * spacing)
	var jitter_y_safe := minf(jitter_y, spacing * 0.12)
	var by_layer: Dictionary = {}
	for raw in _info.get("nodes", []):
		var row: Dictionary = raw
		var layer := int(row.get("layer", 1))
		if not by_layer.has(layer):
			by_layer[layer] = []
		(by_layer[layer] as Array).append(row)
	var usable := (clip.x - side_padding * 2.0) * column_spread
	var left := (clip.x - usable) * 0.5
	for layer in by_layer.keys():
		var rows: Array = by_layer[layer]
		rows.sort_custom(func(a: Dictionary, b: Dictionary) -> bool:
			return int(a.get("index", 0)) < int(b.get("index", 0)))
		var count := rows.size()
		var slot_w := usable / float(maxi(count, 1))
		for i in range(count):
			var row: Dictionary = rows[i]
			var id := int(row.get("id", -1))
			var type := String(row.get("type", "battle"))
			var x := left + slot_w * (float(i) + 0.5)
			var t := float(int(layer) - 1) / float(maxi(layers - 1, 1))
			var y := _content_height - bottom_padding - t * (_content_height - top_padding - bottom_padding)
			if type != "boss":
				x += _jitter(seed_value() + id * 7919 + 13, jitter_x)
				y += _jitter(seed_value() + id * 104729 + 7, jitter_y_safe)
			_centers[id] = Vector2(x, y)
	if focus_layer:
		_scroll_target = _focus_scroll()
		if absf(_scroll_target - _scroll) > 0.5:
			set_process(true)
	_apply_scroll()
	_update_probe()


func _focus_scroll() -> float:
	var clip := _clip_size()
	var layers := maxi(int(_info.get("layers", 9)), 1)
	var layer := clampi(int(_info.get("layer", 0)) + 1, 1, layers)
	var t := float(layer - 1) / float(maxi(layers - 1, 1))
	var y := _content_height - bottom_padding - t * (_content_height - top_padding - bottom_padding)
	return clampf(y - clip.y * 0.5, 0.0, _max_scroll())


func _max_scroll() -> float:
	return maxf(_content_height - _clip_size().y, 0.0)


func _jitter(seed_value: int, amplitude: float) -> float:
	if amplitude <= 0.0:
		return 0.0
	var h := absi((seed_value * 1103515245 + 12345) ^ (seed_value >> 7))
	return (float(h % 1000) / 1000.0 * 2.0 - 1.0) * amplitude


func _on_clip_gui_input(event: InputEvent) -> void:
	if event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		if not mb.pressed:
			return
		if mb.button_index == MOUSE_BUTTON_WHEEL_UP:
			_scroll_target = clampf(_scroll_target - scroll_speed, 0.0, _max_scroll())
			set_process(true)
			accept_event()
		elif mb.button_index == MOUSE_BUTTON_WHEEL_DOWN:
			_scroll_target = clampf(_scroll_target + scroll_speed, 0.0, _max_scroll())
			set_process(true)
			accept_event()


func _process(delta: float) -> void:
	var next := lerpf(_scroll, _scroll_target, 1.0 - exp(-scroll_smooth * delta))
	if absf(next - _scroll_target) < 0.15:
		next = _scroll_target
		set_process(false)
	if absf(next - _scroll) < 0.01:
		return
	_scroll = next
	_apply_scroll()
	_update_probe()


func _apply_scroll() -> void:
	for node in _nodes:
		if not is_instance_valid(node):
			continue
		var id := int(node.get("node_id"))
		if not _centers.has(id):
			continue
		var center: Vector2 = _centers[id]
		var s := node.custom_minimum_size
		node.position = center - s * 0.5 - Vector2(0.0, _scroll)
		node.size = s
	_lines.set_graph(_rows, _centers, _scroll, Juice.map_path_style())


func _update_probe() -> void:
	var available := 0
	var completed := 0
	var edges := 0
	for raw in _info.get("nodes", []):
		var row: Dictionary = raw
		if String(row.get("state", "")) == "available":
			available += 1
		if bool(row.get("completed", false)):
			completed += 1
		edges += int((row.get("next", []) as Array).size())
	map_probe = "nodes=%d edges=%d available=%d completed=%d layer=%d layers=%d scroll=%.0f" % [
		int((_info.get("nodes", []) as Array).size()), edges, available, completed,
		int(_info.get("layer", 0)), int(_info.get("layers", 9)), _scroll]
	scroll_probe = "scroll=%.1f target=%.1f max=%.1f" % [_scroll, _scroll_target, _max_scroll()]


func seed_value() -> int:
	return _seed


func probe_text() -> String:
	return map_probe


## 自检专用：把每个节点**真实生效**的透明度 / 底托 / 描边读出来（改配置立刻反映）。
func debug_nodes() -> Array:
	var out: Array = []
	for node in _nodes:
		if is_instance_valid(node) and node.has_method("debug_visual"):
			out.append(node.call("debug_visual"))
	return out


## 自检 / 截图专用：节点在 MapClip 里的屏幕中心（已含滚动偏移）。
func debug_node_pos(id: int) -> Vector2:
	if not _centers.has(id):
		return Vector2(-1, -1)
	return _centers[id] - Vector2(0.0, _scroll)


## 自检专用：虚线层真实生效的宽 / 透明度读数。
func line_style_probe() -> String:
	if _lines == null or not _lines.has_method("style_probe"):
		return ""
	return String(_lines.call("style_probe"))


## 截图专用：把地图滚到某一层（不改变任何规则状态）。
func debug_scroll_to_layer(layer: int) -> void:
	var layers := maxi(int(_info.get("layers", 9)), 1)
	var t := float(clampi(layer, 1, layers) - 1) / float(maxi(layers - 1, 1))
	var y := _content_height - bottom_padding - t * (_content_height - top_padding - bottom_padding)
	_scroll_target = clampf(y - _clip_size().y * 0.5, 0.0, _max_scroll())
	set_process(true)
