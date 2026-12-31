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
const MAP_TYPES := ["battle", "elite", "shop", "campfire", "event", "chest", "boss"]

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
@onready var _draw_layer: Control = %DrawLayer
@onready var _toolbar: Control = get_node_or_null("MapDrawToolbar") as Control

var _info: Dictionary = {}
## BATON_15B：带 display 层级的节点行（available / reachable / completed / locked）。
var _rows: Array = []
var _nodes: Array[Control] = []
var _centers: Dictionary = {}
var _scroll := 0.0
var _scroll_target := 0.0
var _content_height := 1200.0
var _layout_dirty := true
## BATON_C：只在"打开地图 / 换层"时把当前层滚进视口；玩家自己滚过之后，
## 同层的刷新（买牌 / 顶栏变动）不许把视野拽回去。
var _focus_pending := true
var _user_moved := false
var _seed := 0

## 截图 / 自检读数（shot_runner 直接读场景属性）。
var map_probe := ""
var scroll_probe := ""
## BATON_C：长画布 / 画笔读数（shot_runner 与 check_all 直接读）。
var canvas_probe := ""
var draw_probe := ""
var focus_probe := ""

## BATON_C：run 级 UI 笔画状态（由 RunRoot 持有；新 run 才清空）。
var _draw_state: RefCounted = null
var _draw_style: Dictionary = {}
var _tool_mode := 0
var _drawing := false
var _current_stroke: PackedVector2Array = PackedVector2Array()
var _last_draw_point := Vector2.ZERO
var _panning := false
var _last_pan_pos := Vector2.ZERO
var _right_down := false
var _right_start := Vector2.ZERO
var _right_moved := false
## BATON_H2：只读浮层模式 —— 节点绝不接点击、画笔工具整组隐藏；
## 滚轮 / 拖拽浏览仍然保留（只读 = 能看能滚，不能跳走）。
var readonly := false


func _ready() -> void:
	set_process(false)
	resized.connect(_on_resized)
	_clip.gui_input.connect(_on_clip_gui_input)
	_clip.resized.connect(_on_resized)
	if _toolbar != null:
		_toolbar.connect("tool_changed", _on_tool_changed)
		_toolbar.connect("clear_requested", clear_drawings)
	_apply_visual_knobs()
	setup_texts()


func _apply_visual_knobs() -> void:
	# 羊皮纸压稳：底图整体收一点亮度/饱和度，让前景徽章与深墨虚线成为视觉主角。
	_parchment.modulate = Juice.map_parchment_tint()
	_vignette.modulate = Color(1, 1, 1, Juice.map_vignette_strength())
	# BATON_C：滚动速度与画笔配色/笔宽唯一真值在 juice_config.json。
	scroll_speed = Juice.map_scroll_speed()
	scroll_smooth = Juice.map_scroll_smooth()
	_draw_style = Juice.map_draw_style()
	_draw_layer.call("refresh", _draw_style)


## RunRoot 注入的本局笔画状态；关卡切换 / 地图重开都不换实例。
func setup_draw_state(state: RefCounted) -> void:
	_draw_state = state
	_draw_layer.call("setup", state)
	_update_probe()


## 只读浮层：节点不再可点、画笔工具整组收起；浏览（滚轮 / 拖拽）保持可用。
func set_readonly(on: bool) -> void:
	readonly = on
	if _toolbar != null:
		_toolbar.visible = not on
		if on:
			_toolbar.call("set_tool", 0)
	_tool_mode = 0
	_set_nodes_clickable(not on)
	_update_probe()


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
## focus=true 时（打开地图 / 换层）自动把当前层滚到视口中央；
## 同层内的数据刷新传 false，保住玩家已经滚到的阅读位置。
func set_map(info: Dictionary, focus: bool = true) -> void:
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
		node.mouse_filter = Control.MOUSE_FILTER_IGNORE if (_tool_mode != 0 or readonly) \
			else Control.MOUSE_FILTER_STOP
		_nodes.append(node)
	_layout_dirty = true
	if focus:
		_focus_pending = true
	_update_probe()
	call_deferred("_layout_nodes")


## 展示层级推导（只看拓扑，不改规则）：
##   completed = 已通关；current = **当前所在房间**（房间内打开只读地图时高亮）；
##   available = 当前可选；reachable = 从 current / available 沿 next 还能走到的节点（含岔路整条）；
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
		elif st == "current":
			display[id] = "current"
			# 房间内打开地图：当前节点的出边就是"前方可选分支"——
			# 规则层此刻还不会把它们标 available（玩家尚未离开房间），这里只做展示高亮。
			for next_raw in row.get("next", []):
				var next_id := int(next_raw)
				if not display.has(next_id) or String(display[next_id]) == "locked":
					display[next_id] = "available"
					queue.append(next_id)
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
	# 玩家还没自己滚过（或换分辨率前）时，重排完继续让当前层居中。
	if not _user_moved:
		_focus_pending = true
	call_deferred("_layout_nodes")


func _on_node_pressed(node_id: int) -> void:
	if readonly:
		return
	node_selected.emit(node_id)


func _clip_size() -> Vector2:
	return Vector2(maxf(_clip.size.x, 480.0), maxf(_clip.size.y, 360.0))


func _layout_nodes() -> void:
	if not _layout_dirty and not _focus_pending:
		return
	_layout_dirty = false
	if _nodes.is_empty():
		return
	var clip := _clip_size()
	var layers := maxi(int(_info.get("layers", 9)), 1)
	# BATON_C：长卷轴画布。当前 9 层 ≈ 1.85×视口高；层数涨到 15+ 时由
	# juice_config.map_canvas.layer_spacing 自动撑高，不再把整张图压进一屏。
	var viewport_h := get_viewport_rect().size.y
	_content_height = maxf(clip.y, Juice.map_canvas_height(viewport_h, layers))
	var spacing := (_content_height - top_padding - bottom_padding) / float(maxi(layers - 1, 1))
	spacing = maxf(spacing, 70.0)
	var jitter_y_safe := minf(jitter_y, spacing * 0.12)
	var by_layer: Dictionary = {}
	for raw in _info.get("nodes", []):
		var row: Dictionary = raw
		var layer := int(row.get("layer", 1))
		if not by_layer.has(layer):
			by_layer[layer] = []
		(by_layer[layer] as Array).append(row)
	var spread := clampf(Juice.map_column_spread(), 0.4, 1.0)
	var usable := (clip.x - side_padding * 2.0) * spread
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
	_draw_layer.size = Vector2(clip.x, _content_height)
	# 窗口变矮 / 层数变化后旧滚动值可能越界：先夹到合法区间再落位。
	_scroll = clampf(_scroll, 0.0, _max_scroll())
	_scroll_target = clampf(_scroll_target, 0.0, _max_scroll())
	if _focus_pending:
		_focus_pending = false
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
	var ratio := Juice.map_auto_center_ratio()
	var target := clampf(y - clip.y * ratio, 0.0, _max_scroll())
	focus_probe = "layer=%d y=%.0f target=%.1f max=%.1f" % [layer, y, target, _max_scroll()]
	return target


func _max_scroll() -> float:
	return maxf(_content_height - _clip_size().y, 0.0)


func _jitter(seed_value: int, amplitude: float) -> float:
	if amplitude <= 0.0:
		return 0.0
	var h := absi((seed_value * 1103515245 + 12345) ^ (seed_value >> 7))
	return (float(h % 1000) / 1000.0 * 2.0 - 1.0) * amplitude


## BATON_C 输入仲裁：
##   滚轮 / 右键拖 = 永远滚地图；左键 = 画笔 / 橡皮擦 / 空地平移（三态互斥）。
## 工具栏是 MapClip 的兄弟节点，按钮点击不会被这里吞掉。
func _on_clip_gui_input(event: InputEvent) -> void:
	if event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		var at := mb.position
		if mb.button_index == MOUSE_BUTTON_WHEEL_UP or mb.button_index == MOUSE_BUTTON_WHEEL_DOWN:
			if mb.pressed:
				_scroll_by(-scroll_speed if mb.button_index == MOUSE_BUTTON_WHEEL_UP else scroll_speed)
				accept_event()
			return
		if mb.button_index == MOUSE_BUTTON_RIGHT:
			if mb.pressed:
				_right_down = true
				_right_start = at
				_right_moved = false
			else:
				if _right_down and not _right_moved and _toolbar != null:
					_toolbar.call("toggle_off")
				_right_down = false
			return
		if mb.button_index == MOUSE_BUTTON_LEFT:
			if mb.pressed:
				if _tool_mode == 1:
					_drawing = true
					_current_stroke = PackedVector2Array()
					_append_draw_point(_content_point(at), true)
					accept_event()
				elif _tool_mode == 2:
					_drawing = true
					_last_draw_point = _content_point(at)
					_erase_at(_last_draw_point)
					accept_event()
				elif _is_empty_map_space(at):
					_panning = true
					_last_pan_pos = at
					# 起手在空地：拖过节点时把节点让开，否则 motion 会被节点吞掉、平移卡住。
					_set_nodes_clickable(false)
			else:
				if _drawing and _tool_mode == 1:
					_commit_stroke()
				if _drawing or _panning:
					_draw_layer.call("clear_overlay")
				if _panning:
					_set_nodes_clickable(_tool_mode == 0)
				_drawing = false
				_panning = false
			return
	if event is InputEventMouseMotion:
		var mm := event as InputEventMouseMotion
		var at := mm.position
		if _right_down:
			var dy := at.y - _right_start.y
			if absf(dy) > Juice.map_drag_deadzone():
				_right_moved = true
			if _right_moved:
				var amount := dy * Juice.map_drag_pan_scale() * Juice.map_right_drag_scale()
				_scroll_by(-amount)
				_right_start = at
				accept_event()
			return
		if _drawing and _tool_mode == 1:
			_append_draw_point(_content_point(at), false)
			accept_event()
			return
		if _drawing and _tool_mode == 2:
			var p := _content_point(at)
			_erase_between(_last_draw_point, p)
			_last_draw_point = p
			accept_event()
			return
		if _panning:
			var amount := (at.y - _last_pan_pos.y) * Juice.map_drag_pan_scale()
			_scroll_by(-amount)
			_last_pan_pos = at
			accept_event()


## 唯一滚动入口：滚轮 / 右键拖 / 左键拖都走这里，玩家一动就不再被自动居中拽走。
func _scroll_by(delta: float) -> void:
	_scroll_target = clampf(_scroll_target + delta, 0.0, _max_scroll())
	_user_moved = true
	set_process(true)


func _content_point(at: Vector2) -> Vector2:
	# MapClip 里的鼠标坐标 → 长画布坐标（DrawLayer 会把 position.y 设成 -scroll）。
	return at + Vector2(0.0, _scroll)


func _is_empty_map_space(at: Vector2) -> bool:
	for node in _nodes:
		if not is_instance_valid(node):
			continue
		if Rect2(node.position, node.size).has_point(at):
			return false
	return true


## 只有"导航态"才让节点接左键；画笔 / 橡皮擦 / 平移 / 只读浮层一律让开。
func _set_nodes_clickable(clickable: bool) -> void:
	var filter := Control.MOUSE_FILTER_STOP if (clickable and not readonly) \
		else Control.MOUSE_FILTER_IGNORE
	for node in _nodes:
		if is_instance_valid(node):
			node.mouse_filter = filter


func _append_draw_point(p: Vector2, force: bool) -> void:
	if not force and not _current_stroke.is_empty():
		if p.distance_to(_current_stroke[_current_stroke.size() - 1]) < Juice.map_min_point_step():
			return
	_current_stroke.append(p)
	# 边拖边看：未松手的折线先当预览画出来，松手才进 MapDrawState。
	_draw_layer.call("set_preview", _current_stroke)


func _commit_stroke() -> void:
	if _draw_state == null or _current_stroke.size() < 2:
		_current_stroke = PackedVector2Array()
		_draw_layer.call("clear_overlay")
		return
	_draw_state.call("add_stroke", _current_stroke, Juice.map_pen_color(), Juice.map_pen_width())
	_current_stroke = PackedVector2Array()
	_draw_layer.call("clear_overlay")
	_update_probe()


func _erase_at(p: Vector2) -> void:
	if _draw_state == null:
		return
	var radius := Juice.map_eraser_radius()
	_draw_state.call("erase_segment", p, p, radius)
	_draw_layer.call("set_eraser", p, radius)
	_update_probe()


## 快速拖动也要连续擦：按半径半步细分，避免中间跳过整条笔画。
func _erase_between(a: Vector2, b: Vector2) -> void:
	if _draw_state == null:
		return
	var radius := Juice.map_eraser_radius()
	var steps := maxi(1, int(ceil(a.distance_to(b) / maxf(radius * 0.5, 1.0))))
	for i in range(1, steps + 1):
		var p := a.lerp(b, float(i) / float(steps))
		_draw_state.call("erase_segment", a if i == 1 else p, p, radius)
	_draw_layer.call("set_eraser", b, radius)
	_update_probe()


func _on_tool_changed(mode: int) -> void:
	_tool_mode = clampi(mode, 0, 2)
	_drawing = false
	_panning = false
	_current_stroke = PackedVector2Array()
	# 画笔态下节点不再抢左键；关掉工具立刻恢复节点点击。
	_set_nodes_clickable(_tool_mode == 0)
	_draw_layer.call("clear_overlay")
	_update_probe()


func clear_drawings() -> void:
	if _draw_state != null:
		_draw_state.call("clear")
	_current_stroke = PackedVector2Array()
	_drawing = false
	_draw_layer.call("clear_overlay")
	_update_probe()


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
	# 笔画画布与节点共用同一个 scroll：永远 1:1 同步，不额外维护坐标。
	_draw_layer.position = Vector2(0.0, -_scroll)
	_draw_layer.queue_redraw()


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
	# BATON_D：Boss 节点的 z_index 必须恒 0（曾经抬头到 2，压过结算 / 奖励弹窗）。
	var boss_z := -1
	for n in _nodes:
		if not is_instance_valid(n):
			continue
		var raw_type: Variant = (n as Node).get("node_type")
		if raw_type != null and str(raw_type) == "boss":
			boss_z = (n as Control).z_index
	map_probe = "nodes=%d edges=%d available=%d completed=%d layer=%d layers=%d scroll=%.0f boss_z=%d readonly=%d" % [
		int((_info.get("nodes", []) as Array).size()), edges, available, completed,
		int(_info.get("layer", 0)), int(_info.get("layers", 9)), _scroll, boss_z,
		1 if readonly else 0]
	scroll_probe = "scroll=%.1f target=%.1f max=%.1f" % [_scroll, _scroll_target, _max_scroll()]
	canvas_probe = "content_h=%.0f clip_h=%.0f ratio=%.2f speed=%.0f max=%.0f" % [
		_content_height, _clip_size().y,
		_content_height / maxf(_clip_size().y, 1.0), scroll_speed, _max_scroll()]
	var dp := "strokes=0 points=0 rev=0"
	if _draw_state != null:
		dp = String(_draw_state.call("probe_text"))
	draw_probe = "tool=%d %s" % [_tool_mode, dp]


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
	_scroll_target = clampf(y - _clip_size().y * Juice.map_auto_center_ratio(), 0.0, _max_scroll())
	set_process(true)


## BATON_D 截图专用：滚到指定层并**锁住**（重排不再把镜头拉回当前层）。
func debug_pin_scroll_to_layer(layer: int) -> void:
	_user_moved = true
	_focus_pending = false
	debug_scroll_to_layer(layer)


# ===========================================================================
# BATON_C 自检 / 截图钩子：走与真实鼠标同一套 add_stroke / erase 代码路径。
# ===========================================================================
func debug_canvas() -> Dictionary:
	return {
		"content_height": _content_height,
		"clip_height": _clip_size().y,
		"viewport_height": get_viewport_rect().size.y,
		"scroll": _scroll,
		"scroll_target": _scroll_target,
		"max_scroll": _max_scroll(),
		"focus": focus_probe,
		"layers": int(_info.get("layers", 9)),
		"ratio": _content_height / maxf(_clip_size().y, 1.0),
		"draw_layer_h": _draw_layer.size.y,
		"tool": _tool_mode,
	}


func debug_set_tool(mode: int) -> void:
	if _toolbar != null:
		_toolbar.call("set_tool", clampi(mode, 0, 2))


func debug_tool() -> int:
	if _toolbar == null:
		return -1
	return int(_toolbar.call("current_tool"))


func debug_draw_stroke(points: Array) -> bool:
	if _draw_state == null:
		return false
	var pts := PackedVector2Array()
	for raw in points:
		pts.append(raw as Vector2)
	var ok := bool(_draw_state.call("add_stroke", pts, Juice.map_pen_color(), Juice.map_pen_width()))
	# 调试钩子也要刷新读数：否则截图配方的 strokes= 断言读到的是上一次的旧探针。
	_update_probe()
	return ok


## 截图：在当前**可见**区域画一条联盟蓝示例笔迹（点集走 MapDrawState 真通道）。
## 长卷轴下画布坐标 ≠ 屏幕坐标：先加上 _scroll，笔画才会落在取景框里，
## 而不是画到视口外面去（那样截图上等于没画）。
func debug_draw_sample() -> bool:
	var clip := _clip_size()
	var cy := _scroll + clip.y * 0.46
	var pts: Array = []
	for i in range(13):
		var t := float(i) / 12.0
		pts.append(Vector2(clip.x * (0.20 + t * 0.46),
			cy + sin(t * 6.2831853) * 46.0 + t * 18.0))
	return debug_draw_stroke(pts)


func debug_clear_drawings() -> void:
	clear_drawings()


func debug_draw_probe() -> String:
	_update_probe()
	return draw_probe
