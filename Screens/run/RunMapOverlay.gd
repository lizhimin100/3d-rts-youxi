extends Control
## 职责：任意节点房间常驻的**只读大地图浮层**（半透明暗色遮罩 + 完整大地图 + 空白处/按钮/Esc 关闭）。
## 属于：Screens/run
## 纪律：
##   · 复用 `MapScreen.tscn`（同一套节点 / 连线 / 羊皮纸），不另画一张"简化地图"；
##   · **严格只读**：MapScreen 进入 readonly 后节点一律不接点击（滚轮 / 拖拽浏览保留）；
##   · 尺寸 / 遮罩透明度 / 开合时长全部读 juice_config.json › run_map_overlay；
##   · 关闭只发 `closed` 信号；暂停 / 恢复由 RunRoot 统一负责（战斗内打开时暂停战斗）。

signal closed

const Juice := preload("res://Screens/world/art/juice_config.gd")

@onready var _dim: Panel = %Dim
@onready var _frame: PanelContainer = %Frame
@onready var _map: Control = %OverlayMap
@onready var _title: Label = %Title
@onready var _readonly_tag: Label = %ReadonlyTag
@onready var _hint: Label = %Hint
@onready var _close_btn: Button = %CloseButton

var _open := false
var _tween: Tween = null


func _ready() -> void:
	visible = false
	mouse_filter = Control.MOUSE_FILTER_STOP
	_dim.mouse_filter = Control.MOUSE_FILTER_STOP
	_title.text = I18n.t("run.map.overlay.title")
	_readonly_tag.text = I18n.t("run.map.overlay.readonly")
	_hint.text = I18n.t("run.map.overlay.hint")
	_close_btn.text = "\u00d7"
	_close_btn.tooltip_text = I18n.t("run.map.overlay.close")
	_dim.gui_input.connect(_on_dim_input)
	_close_btn.pressed.connect(close)
	_map.call("set_readonly", true)
	_map.call("setup_texts")
	resized.connect(_layout_frame)


func is_open() -> bool:
	return _open


## info = RunInfo 快照；打开时把地图焦点放到玩家当前层。
func open(info: Dictionary) -> void:
	_open = true
	visible = true
	modulate.a = 0.0
	_layout_frame()
	_map.call("set_readonly", true)
	_map.call("set_map", info, true)
	if _tween != null and _tween.is_valid():
		_tween.kill()
	_tween = create_tween()
	_tween.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	_tween.tween_property(self, "modulate:a", 1.0, Juice.map_overlay_open_sec())


## 平滑关闭：播完淡出再隐藏，绝不把遮罩留在屏幕上。
func close() -> void:
	if not _open:
		return
	_open = false
	if _tween != null and _tween.is_valid():
		_tween.kill()
	_tween = create_tween()
	_tween.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	_tween.tween_property(self, "modulate:a", 0.0, Juice.map_overlay_close_sec())
	_tween.tween_callback(_finish_close)


func _finish_close() -> void:
	visible = false
	modulate.a = 1.0
	closed.emit()


## 点击遮罩空白处 = 关闭（Frame 自己是 STOP，点地图内部不会冒泡到这里）。
func _on_dim_input(event: InputEvent) -> void:
	if not _open:
		return
	if event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		if mb.pressed and mb.button_index == MOUSE_BUTTON_LEFT:
			close()
			accept_event()


## M / Esc：浮层自己收键（战斗内 RunRoot 被暂停，收不到输入；本层 process_mode=ALWAYS）。
func _unhandled_input(event: InputEvent) -> void:
	if not _open:
		return
	if event is InputEventKey:
		var k := event as InputEventKey
		if not k.pressed or k.echo:
			return
		if k.keycode == KEY_M or k.keycode == KEY_ESCAPE:
			close()
			get_viewport().set_input_as_handled()


## 浮层尺寸：视口 × 比例，四周留出可点击关闭的暗色空白；最小 720×560。
func _layout_frame() -> void:
	if _frame == null:
		return
	var vp := get_viewport_rect().size
	var margin := Juice.map_overlay_margin()
	var want := Vector2(
		maxf(vp.x * Juice.map_overlay_width_ratio() - margin, 720.0),
		maxf(vp.y * Juice.map_overlay_height_ratio() - margin, 560.0))
	_frame.custom_minimum_size = want
	_dim.modulate.a = Juice.map_overlay_dim_alpha()


func probe_text() -> String:
	var mp := ""
	var current := -1
	if _map != null and is_instance_valid(_map):
		mp = str(_map.get("map_probe"))
		var info: Variant = _map.get("_info")
		if info is Dictionary:
			var active := int((info as Dictionary).get("active_node", -1))
			if active >= 0 and debug_node_display(active) == "current":
				current = active
	return "open=%d readonly=%d current=%d cur=%d frame=%d,%d map={%s}" % [
		1 if _open else 0, 1 if bool(_map.get("readonly")) else 0, current,
		1 if current >= 0 else 0,
		int(_frame.size.x), int(_frame.size.y), mp]


## 自检钩子：滚到某一层并锁住（只改取景，不动任何状态；验收"能看到关底 Boss 路线"）。
func debug_scroll_to_layer(layer: int) -> void:
	if _map != null and is_instance_valid(_map):
		_map.call("debug_pin_scroll_to_layer", layer)


## 自检钩子：浮层里地图节点的真实展示层级（证明当前节点被高亮）。
func debug_node_display(node_id: int) -> String:
	if _map == null or not is_instance_valid(_map):
		return ""
	for raw in _map.call("debug_nodes"):
		var row: Dictionary = raw
		if int(row.get("id", -1)) == node_id:
			return str(row.get("display", ""))
	return ""
