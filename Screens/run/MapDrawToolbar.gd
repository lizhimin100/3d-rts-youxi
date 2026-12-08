extends Control
## 职责：路线图浮动画笔工具栏（画笔 / 橡皮擦 / 全部擦除）。
## 属于：Screens/run —— Godot 编辑器可编辑 .tscn，文案只走 ui.csv / I18n。
##
## 画笔与橡皮擦互斥；两者都关时地图回到普通导航（拖拽平移 / 点节点）。
## 右键单击也可一键退回导航（由 MapScreen 输入层调用 toggle_off）。

signal tool_changed(mode: int)
signal clear_requested()

const MODE_NONE := 0
const MODE_PEN := 1
const MODE_ERASER := 2

@onready var _pen: Button = %PenButton
@onready var _eraser: Button = %EraserButton
@onready var _clear: Button = %ClearButton

var _mode := MODE_NONE
var tool_probe := "tool=0 pen=0 eraser=0"


func _ready() -> void:
	_pen.toggled.connect(_on_pen_toggled)
	_eraser.toggled.connect(_on_eraser_toggled)
	_clear.pressed.connect(_on_clear_pressed)
	setup_texts()
	_update_probe()


func setup_texts() -> void:
	_pen.tooltip_text = I18n.t("run.map.draw.pen_tip")
	_eraser.tooltip_text = I18n.t("run.map.draw.eraser_tip")
	_clear.tooltip_text = I18n.t("run.map.draw.clear_tip")


func current_tool() -> int:
	return _mode


## 唯一入口：同步两个 toggle 的视觉态，绝不留下"两个都亮"。
func set_tool(mode: int) -> void:
	_mode = clampi(mode, MODE_NONE, MODE_ERASER)
	_pen.set_pressed_no_signal(_mode == MODE_PEN)
	_eraser.set_pressed_no_signal(_mode == MODE_ERASER)
	_update_probe()
	tool_changed.emit(_mode)


func toggle_off() -> void:
	if _mode != MODE_NONE:
		set_tool(MODE_NONE)


func _on_pen_toggled(pressed: bool) -> void:
	if pressed:
		set_tool(MODE_PEN)
	elif _mode == MODE_PEN:
		set_tool(MODE_NONE)


func _on_eraser_toggled(pressed: bool) -> void:
	if pressed:
		set_tool(MODE_ERASER)
	elif _mode == MODE_ERASER:
		set_tool(MODE_NONE)


func _on_clear_pressed() -> void:
	clear_requested.emit()


func _update_probe() -> void:
	tool_probe = "tool=%d pen=%d eraser=%d" % [_mode,
		1 if _pen != null and _pen.is_pressed() else 0,
		1 if _eraser != null and _eraser.is_pressed() else 0]
