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
## Mode A 的第二种手感：单击拾起一颗光点（`active=true` 时它会跟着指针走）
signal carry_changed(active: bool, pos: Vector2, valid: bool)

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
var _pressed_at := Vector2.ZERO
var _carry := false
var _carry_pos := Vector2.ZERO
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
	# 拾取态要跟着指针走，所以必须收全局输入（Orbs 只在指针压着它时才有事件）
	set_process_input(true)


func setup(slot_at: Callable) -> void:
	_slot_at = slot_at


## 每帧（10Hz）由战役战场推一份状态进来。
func apply(allocation: Dictionary, phase: String) -> void:
	var pending := phase == "allocation" and bool(allocation.get("pending", false))
	visible = pending
	if not pending:
		if _dragging:
			_cancel_drag()
		if _carry:
			_cancel_carry()
		_probe = "off"
		return
	_pool = int(allocation.get("pool", 0))
	_remaining = int(allocation.get("remaining", 0))
	# 2026-12-05 BATON_5：场上只剩 1 名敌人时，点数已由 Model 预填满、分配器整块隐藏，
	# 主按钮直接变「轰击」——一键收尾，不再让玩家面对多余的多敌加减按钮。
	var alive := 0
	for r in allocation.get("rows", []):
		if bool((r as Dictionary).get("alive", false)):
			alive += 1
	var single := alive == 1
	# 单敌时 remaining 恒为 0（已全部预分配）；再显示「剩余伤害 0 点」会让人以为没伤害。
	# 改成「锁定伤害 N 点」，N = 已经灌给唯一敌人的点数。
	if single:
		_head.text = I18n.t("alloc.title.single")
		_pool_value.text = str(int(allocation.get("allocated", 0)))
	else:
		_head.text = I18n.t("alloc.title")
		_pool_value.text = str(_remaining)
	_pool_value.add_theme_color_override("font_color",
		Color(1.0, 0.86, 0.52, 1.0) if (single or _remaining > 0) else Color(0.55, 0.52, 0.46, 1.0))
	_confirm.disabled = _remaining > 0
	# 单敌：池子已预填满，「整团」也是多余按钮 —— 一起收掉，只留一个「轰击」。
	_whole.visible = not single
	if single:
		_confirm.text = I18n.t("alloc.confirm_single")
		_hint.text = I18n.t("alloc.hint.single")
	else:
		_confirm.text = I18n.t("alloc.confirm")
		_hint.text = I18n.t("alloc.hint.spent") if _remaining <= 0 else I18n.t("alloc.hint.drag")
	# 点数见底时手里的光点也自动消散（不然会捏着一颗不存在的点）
	if _carry and _remaining <= 0:
		_cancel_carry()
	_probe = "on pool=%d remain=%d drag=%d carry=%d" % [
		_pool, _remaining, 1 if _dragging else 0, 1 if _carry else 0]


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
## 拖拽：按住光点槽 → 拉出瞄准线 → 松手在某个敌人头像上即 +1。
## **点选**：原地按下又原地松开（位移 < 8px）→ 拾起一颗光点跟着指针，
## 再点敌人头像投出去（Esc/右键/点空白取消）。两条路都只发 `allocate_requested`，
## 数字永远由 Model 的同一份草稿决定。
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
			_pressed_at = mb.global_position
			var from := _orbs.get_global_rect().get_center()
			drag_changed.emit(true, from, mb.global_position, _target_at(mb.global_position) >= 0)
			accept_event()
		else:
			if not _dragging:
				return
			_dragging = false
			drag_changed.emit(false, Vector2.ZERO, Vector2.ZERO, false)
			var idx := _target_at(mb.global_position)
			var moved := mb.global_position.distance_to(_pressed_at)
			if idx >= 0:
				# Shift = 整团：把剩余点数一次灌给这名敌人（与 [满] 同一条 Model 入口）
				if mb.shift_pressed or Input.is_key_pressed(KEY_SHIFT):
					fill_requested.emit(idx)
				else:
					allocate_requested.emit(idx, 1)
			elif moved < 8.0:
				# 原地单击 = 拾起（Mode A 的第二种手感）
				_begin_carry(mb.global_position)
			accept_event()
	elif event is InputEventMouseMotion and _dragging:
		var mm := event as InputEventMouseMotion
		var idx := _target_at(mm.global_position)
		drag_changed.emit(true, _orbs.get_global_rect().get_center(), mm.global_position, idx >= 0)
		accept_event()


## 拾取态：全局收输入（指针已经离开 Orbs 了，只有 _input 还能收到）。
func _input(event: InputEvent) -> void:
	if not _carry:
		return
	if event is InputEventMouseMotion:
		var mm := event as InputEventMouseMotion
		_carry_pos = mm.position
		carry_changed.emit(true, _carry_pos, _target_at(_carry_pos) >= 0)
		return
	if event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		if mb.button_index == MOUSE_BUTTON_RIGHT and mb.pressed:
			_cancel_carry()
			get_viewport().set_input_as_handled()
			return
		if mb.button_index == MOUSE_BUTTON_LEFT and mb.pressed:
			var idx := _target_at(mb.position)
			if idx >= 0:
				_cancel_carry()
				if Input.is_key_pressed(KEY_SHIFT):
					fill_requested.emit(idx)
				else:
					allocate_requested.emit(idx, 1)
			else:
				_cancel_carry()
			get_viewport().set_input_as_handled()
		return
	if event is InputEventKey:
		var k := event as InputEventKey
		if k.pressed and k.keycode == KEY_ESCAPE:
			_cancel_carry()
			get_viewport().set_input_as_handled()


func _begin_carry(pos: Vector2) -> void:
	if _remaining <= 0:
		return
	_carry = true
	_carry_pos = pos
	carry_changed.emit(true, pos, _target_at(pos) >= 0)


func _cancel_carry() -> void:
	if not _carry:
		return
	_carry = false
	carry_changed.emit(false, Vector2.ZERO, false)


func is_carrying() -> bool:
	return _carry


func _target_at(pos: Vector2) -> int:
	if not _slot_at.is_valid():
		return -1
	return int(_slot_at.call(pos))


func _cancel_drag() -> void:
	_dragging = false
	drag_changed.emit(false, Vector2.ZERO, Vector2.ZERO, false)
