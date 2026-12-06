extends HBoxContainer
## 职责：长局顶栏 / 战斗规划期的 3 个卷轴槽 + 使用 / 丢弃菜单。
## 属于：Screens/run
## 纪律：只读 RunInfo 的 scrolls 数组与 scrolls.json 的展示元数据；
##       使用 / 丢弃只发信号，真正扣卷轴与结算效果由 RunRoot 调 Model。

signal use_requested(slot: int)
signal discard_requested(slot: int)
signal menu_opened(slot: int)
signal menu_closed

const EMPTY_ICON := "res://Content/ui/icons/icon_scroll_slot.svg"

@onready var _slots: Array[Button] = [%ScrollSlot_0, %ScrollSlot_1, %ScrollSlot_2]
@onready var _icons: Array[TextureRect] = [%Icon0, %Icon1, %Icon2]
@onready var _menu: PanelContainer = %ScrollUseMenu
@onready var _menu_title: Label = %ScrollMenuTitle
@onready var _menu_desc: Label = %ScrollMenuDesc
@onready var _use_btn: Button = %ScrollUseButton
@onready var _discard_btn: Button = %ScrollDiscardButton
@onready var _menu_hint: Label = %ScrollMenuHint
@onready var _notice: Label = %ScrollNotice

var _scrolls: Array = []
var _meta: Dictionary = {}
var _slots_count := 3
var _can_use := false
var _use_hint := ""
var _open_slot := -1
var _notice_tween: Tween = null


func _ready() -> void:
	_use_btn.text = I18n.t("scroll.menu.use")
	_discard_btn.text = I18n.t("scroll.menu.discard")
	_menu_hint.text = ""
	_menu.visible = false
	_notice.visible = false
	for i in range(_slots.size()):
		var slot := i
		_slots[i].pressed.connect(func() -> void: _open_menu(slot))
		_slots[i].gui_input.connect(func(event: InputEvent) -> void: _on_slot_input(event, slot))
		_slots[i].mouse_entered.connect(func() -> void: _hover_slot(slot, true))
		_slots[i].mouse_exited.connect(func() -> void: _hover_slot(slot, false))
	_use_btn.pressed.connect(_on_use)
	_discard_btn.pressed.connect(_on_discard)


## scrolls = RunInfo.scrolls；meta = {id: {name_key, desc_key, icon}}。
func set_state(scrolls: Array, slots: int, meta: Dictionary, can_use: bool, use_hint: String) -> void:
	_scrolls = scrolls.duplicate()
	_meta = meta
	_slots_count = clampi(slots, 0, _slots.size())
	_can_use = can_use
	_use_hint = use_hint
	for i in range(_slots.size()):
		var btn := _slots[i]
		btn.visible = i < _slots_count
		if not btn.visible:
			continue
		var icon := _icons[i]
		if i < _scrolls.size():
			var id := String(_scrolls[i])
			var info: Dictionary = _meta.get(id, {})
			var icon_path := String(info.get("icon", ""))
			icon.texture = load(icon_path) as Texture2D if ResourceLoader.exists(icon_path) \
				else load(EMPTY_ICON) as Texture2D
			icon.modulate = Color(1, 1, 1, 1)
			btn.disabled = false
			btn.tooltip_text = I18n.t("scroll.slot.tip", {
				"name": I18n.t(String(info.get("name_key", "scroll." + id + ".name"))),
				"desc": I18n.t(String(info.get("desc_key", "scroll." + id + ".desc"))),
			})
			btn.mouse_default_cursor_shape = Control.CURSOR_POINTING_HAND
		else:
			icon.texture = load(EMPTY_ICON) as Texture2D
			icon.modulate = Color(1, 1, 1, 0.42)
			btn.disabled = true
			btn.tooltip_text = I18n.t("scroll.slot.empty")
			btn.mouse_default_cursor_shape = Control.CURSOR_ARROW
		if _open_slot == i:
			_refresh_menu()


func _on_slot_input(event: InputEvent, slot: int) -> void:
	if event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		if mb.pressed and mb.button_index == MOUSE_BUTTON_RIGHT:
			_open_menu(slot)
			accept_event()


func _open_menu(slot: int) -> void:
	if slot < 0 or slot >= _scrolls.size():
		return
	_open_slot = slot
	_menu.visible = true
	_refresh_menu()
	_position_menu()
	menu_opened.emit(slot)


func _refresh_menu() -> void:
	if _open_slot < 0 or _open_slot >= _scrolls.size():
		return
	var id := String(_scrolls[_open_slot])
	var info: Dictionary = _meta.get(id, {})
	_menu_title.text = I18n.t(String(info.get("name_key", "scroll." + id + ".name")))
	_menu_desc.text = I18n.t(String(info.get("desc_key", "scroll." + id + ".desc")))
	_use_btn.disabled = not _can_use
	_menu_hint.text = "" if _can_use else _use_hint
	# 刚改完 Label 文本时 autowrap 的"最小高度"用的是旧宽度（会算出一个 500+ 的空壳），
	# 必须等一帧、让容器按 300 宽重新排版后再定尺寸 —— 否则菜单下方会留一大块空面板。
	call_deferred("_fit_menu")


## 按当前内容把菜单收成最紧凑的高度，并重新贴回槽位下方（幂等，可反复调）。
func _fit_menu() -> void:
	if not _menu.visible:
		return
	_menu.size = _menu.get_combined_minimum_size()
	_position_menu()


func _position_menu() -> void:
	if _open_slot < 0 or _open_slot >= _slots.size():
		return
	var anchor := _slots[_open_slot]
	var pos := anchor.global_position + Vector2(0.0, anchor.size.y + 8.0)
	var vp := get_viewport_rect().size
	var msize := _menu.size
	pos.x = clampf(pos.x, 12.0, maxf(vp.x - msize.x - 12.0, 12.0))
	pos.y = clampf(pos.y, 12.0, maxf(vp.y - msize.y - 12.0, 12.0))
	_menu.position = pos


func _hover_slot(slot: int, inside: bool) -> void:
	if slot < 0 or slot >= _scrolls.size():
		return
	var btn := _slots[slot]
	btn.pivot_offset = btn.size * 0.5
	var t := create_tween().set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	t.tween_property(btn, "scale", Vector2.ONE * (1.07 if inside else 1.0), 0.1)


func _on_use() -> void:
	if _open_slot < 0 or not _can_use:
		return
	var slot := _open_slot
	close_menu()
	use_requested.emit(slot)


func _on_discard() -> void:
	if _open_slot < 0:
		return
	var slot := _open_slot
	close_menu()
	discard_requested.emit(slot)


func close_menu() -> void:
	var was_open := _menu.visible
	_open_slot = -1
	_menu.visible = false
	if was_open:
		menu_closed.emit()


func is_menu_open() -> bool:
	return _menu.visible


func flash(text: String) -> void:
	_notice.text = text
	_notice.visible = true
	_notice.modulate.a = 0.0
	_notice.position = get_global_rect().position + Vector2(0.0, size.y + 10.0)
	if _notice_tween != null and _notice_tween.is_valid():
		_notice_tween.kill()
	_notice_tween = create_tween()
	_notice_tween.tween_property(_notice, "modulate:a", 1.0, 0.12)
	_notice_tween.tween_interval(1.2)
	_notice_tween.tween_property(_notice, "modulate:a", 0.0, 0.28)
	_notice_tween.tween_callback(func() -> void: _notice.visible = false)


func debug_open(slot: int) -> void:
	_open_menu(slot)


func probe_text() -> String:
	return "slots=%d filled=%d menu=%d can_use=%d" % [
		_slots_count, mini(_scrolls.size(), _slots_count), 1 if _menu.visible else 0,
		1 if _can_use else 0]
