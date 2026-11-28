extends Control
## 职责：**战后分伤面板**（DamageAllocation 的唯一操作口）——
##       屏幕下方居中：标题 + 「剩余可分配伤害 N」+ 光点槽（可按住拖出光点）+ 整团/确认按钮。
##       拖拽与点选**共享 Model 的同一份草稿**：面板只发请求，数字由 InfoDict 回来。
## 属于：Screens/hud（屏幕像素层）
##
## 纪律：
##   · 布局/配色在 `结算分伤面板.tscn`；本脚本只写数字与可用性；
##   · 「确认结算」在还有剩余点数时**置灰**（Model 也会拒绝 unspent，双保险）；
##   · 光点本体画在 `光点动效层`（同一套暖金色），这里只提供槽位矩形与拖拽输入。

signal allocate_requested(index: int, delta: int)
signal fill_requested(index: int)
signal confirm_requested
signal drag_changed(active: bool, from: Vector2, to: Vector2, valid: bool)

@onready var _plate: PanelContainer = $Plate
@onready var _head: Label = $Plate/VBox/Head
@onready var _pool_value: Label = $Plate/VBox/PoolRow/PoolValue
@onready var _pool_unit: Label = $Plate/VBox/PoolRow/PoolUnit
@onready var _orbs: Control = $Plate/VBox/Orbs
@onready var _hint: Label = $Plate/VBox/Hint
@onready var _whole: Button = $Plate/VBox/Buttons/AllocWhole
@onready var _confirm: Button = $Plate/VBox/Buttons/AllocConfirm

## 由战役战场注入：屏幕坐标 → 敌人本体下标（-1 = 没指着谁）。
var _slot_at: Callable = Callable()
var _dragging := false
var _remaining := 0
var _pool := 0
var _probe := "off"


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	visible = false
	_head.text = I18n.t("alloc.title")
	_whole.text = I18n.t("alloc.whole")
	_confirm.text = I18n.t("alloc.confirm")
	_pool_unit.text = I18n.t("alloc.unit")
	_whole.pressed.connect(func() -> void: fill_requested.emit(-1))
	_confirm.pressed.connect(func() -> void: confirm_requested.emit())
	_orbs.gui_input.connect(_on_orbs_input)
	_orbs.mouse_filter = Control.MOUSE_FILTER_STOP


func setup(slot_at: Callable) -> void:
	_slot_at = slot_at


## 每帧（10Hz）由战役战场推一份状态进来。
func apply(allocation: Dictionary, phase: String) -> void:
	var pending := phase == "allocation" and bool(allocation.get("pending", false))
	visible = pending
	if not pending:
		if _dragging:
			_cancel_drag()
		_probe = "off"
		return
	_pool = int(allocation.get("pool", 0))
	_remaining = int(allocation.get("remaining", 0))
	_pool_value.text = str(_remaining)
	_pool_value.add_theme_color_override("font_color",
		Color(1.0, 0.86, 0.52, 1.0) if _remaining > 0 else Color(0.55, 0.52, 0.46, 1.0))
	_confirm.disabled = _remaining > 0
	_hint.text = I18n.t("alloc.hint.spent") if _remaining <= 0 else I18n.t("alloc.hint.drag")
	_probe = "on pool=%d remain=%d drag=%d" % [_pool, _remaining, 1 if _dragging else 0]


func probe_text() -> String:
	return _probe


## 光点槽的屏幕矩形（光点层按它摆待分配光点）。
func orbs_rect() -> Rect2:
	if not visible:
		return Rect2()
	return _orbs.get_global_rect()


func pool_center() -> Vector2:
	var r := orbs_rect()
	return r.get_center() if r.size.x > 0.0 else Vector2(-1, -1)


func remaining() -> int:
	return _remaining


# ===========================================================================
# 拖拽：按住光点槽 → 拉出瞄准线 → 松手在某个敌人头像上即 +1
# （Godot 在按下后会把后续 motion 都送给这个控件，所以拖到面板外也收得到）
# ===========================================================================
func _on_orbs_input(event: InputEvent) -> void:
	if not visible:
		return
	if event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		if mb.button_index != MOUSE_BUTTON_LEFT:
			return
		if mb.pressed:
			if _remaining <= 0:
				return
			_dragging = true
			var from := _orbs.get_global_rect().get_center()
			drag_changed.emit(true, from, mb.global_position, _target_at(mb.global_position) >= 0)
			accept_event()
		else:
			if not _dragging:
				return
			var idx := _target_at(mb.global_position)
			_dragging = false
			drag_changed.emit(false, Vector2.ZERO, Vector2.ZERO, false)
			if idx >= 0:
				allocate_requested.emit(idx, 1)
			accept_event()
	elif event is InputEventMouseMotion and _dragging:
		var mm := event as InputEventMouseMotion
		var idx := _target_at(mm.global_position)
		drag_changed.emit(true, _orbs.get_global_rect().get_center(), mm.global_position, idx >= 0)
		accept_event()


func _target_at(pos: Vector2) -> int:
	if not _slot_at.is_valid():
		return -1
	return int(_slot_at.call(pos))


func _cancel_drag() -> void:
	_dragging = false
	drag_changed.emit(false, Vector2.ZERO, Vector2.ZERO, false)
