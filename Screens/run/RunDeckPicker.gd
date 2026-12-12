extends Control
## 职责：可选择的完整牌组网格（商店删牌 / 营火锻造）—— 复用同一份卡面。
## 属于：Screens/run
## 纪律：只做选择与确认；真正删牌 / 锻造由 RunRoot 调 Model。

signal card_confirmed(deck_index: int)
## BATON_F：多选（变化 2 张 / 连删）——一次把所有牌组下标交回。
signal cards_confirmed(deck_indexes: Array)
signal selection_changed(index: int)
signal closed

const PICK_SCENE := preload("res://Screens/run/RunPickCard.tscn")
const RunCards := preload("res://Screens/run/RunCards.gd")
const Juice := preload("res://Screens/world/art/juice_config.gd")
const CARD_SIZE := Vector2(168, 284)

@onready var _dim: Panel = %Dim
@onready var _window: PanelContainer = %Window
@onready var _title: Label = %Title
@onready var _count: Label = %Count
@onready var _close_btn: Button = %CloseButton
@onready var _scroll: ScrollContainer = %Scroll
@onready var _grid: GridContainer = %Grid
@onready var _empty: Label = %EmptyLabel
@onready var _hint: Label = %Hint
@onready var _confirm: Button = %ConfirmButton
@onready var _cancel: Button = %CancelButton

var _mode := "remove"
var _rows: Array = []
var _selected := -1
var _cards: Array[Control] = []
var _open := false
var _tween: Tween = null
## BATON_F 多选：需要挑几张、已选下标（按点选顺序）、卡型过滤与附魔 id。
var _need := 1
var _picked: Array = []
var _filter_type := ""
var _enchant_id := ""


func _ready() -> void:
	visible = false
	_dim.gui_input.connect(_on_dim_input)
	_close_btn.pressed.connect(close)
	_cancel.pressed.connect(close)
	_confirm.pressed.connect(_on_confirm)
	_empty.text = I18n.t("run.picker.empty")
	_confirm.disabled = true
	_dim.modulate.a = Juice.run_dim_alpha()


func is_open() -> bool:
	return _open


## mode = remove / forge / enchant / transform；rows = RunState.RunDeck 行（带 index / can_upgrade）。
## BATON_F：pick_count > 1 = 多选（按点选顺序回传）；filter_type / enchant_id 只用于筛选可挑的牌。
func open(mode: String, rows: Array, planning: Dictionary, units_doc: Dictionary, all_vars: Dictionary,
		pick_count: int = 1, filter_type: String = "", enchant_id: String = "") -> void:
	_mode = mode
	_need = maxi(pick_count, 1)
	_filter_type = filter_type
	_enchant_id = enchant_id
	_picked.clear()
	_rows = []
	for raw in rows:
		var row: Dictionary = raw
		if mode == "forge" and not bool(row.get("can_upgrade", false)):
			continue
		if not filter_type.is_empty() and String(row.get("card_type", "")) != filter_type:
			continue
		if mode == "enchant":
			if bool(row.get("unplayable", false)) or String(row.get("enchantment_id", "")) != "":
				continue
		_rows.append(row)
	_selected = -1
	_open = true
	visible = true
	_title.text = I18n.t("run.picker.title." + mode)
	_update_count()
	_hint.text = I18n.t("run.picker.hint." + mode)
	_confirm.text = I18n.t("run.picker.confirm." + mode)
	_cancel.text = I18n.t("run.common.cancel")
	_close_btn.text = I18n.t("run.common.close")
	_confirm.disabled = true
	_rebuild(planning, units_doc, all_vars)
	_scroll.scroll_vertical = 0
	_play_open()


func _update_count() -> void:
	if _need > 1:
		_count.text = I18n.t("run.picker.need_more", {"n": maxi(_need - _picked.size(), 0)})
	else:
		_count.text = I18n.t("run.picker.count", {"n": _rows.size()})


func _rebuild(planning: Dictionary, units_doc: Dictionary, all_vars: Dictionary) -> void:
	for card in _cards:
		if is_instance_valid(card):
			card.queue_free()
	_cards.clear()
	for i in range(_rows.size()):
		var row: Dictionary = _rows[i]
		var pick: Control = PICK_SCENE.instantiate()
		pick.name = "PickerCard_%d" % i
		_grid.add_child(pick)
		var meta := RunCards.meta(row, planning, units_doc, all_vars)
		pick.call("setup", meta, i, CARD_SIZE)
		pick.connect("picked", _on_picked)
		_cards.append(pick)
	_empty.visible = _rows.is_empty()
	_scroll.visible = not _rows.is_empty()
	_hint.visible = not _rows.is_empty()


func _on_picked(index: int) -> void:
	if _need > 1:
		var deck_index := int((_rows[index] as Dictionary).get("index", -1))
		if deck_index < 0:
			return
		if _picked.has(deck_index):
			_picked.erase(deck_index)
		elif _picked.size() < _need:
			_picked.append(deck_index)
		for i in range(_cards.size()):
			_cards[i].call("set_selected", _picked.has(int((_rows[i] as Dictionary).get("index", -1))))
		_confirm.disabled = _picked.size() != _need
		_update_count()
		selection_changed.emit(index)
		return
	_selected = index
	for i in range(_cards.size()):
		_cards[i].call("set_selected", i == _selected)
	selection_changed.emit(index)
	# 锻造：点一张就直接进入「原卡 → + 卡」对比确认窗（营火需求就是点选后立刻预览）。
	if _mode == "forge":
		_on_confirm()
		return
	_confirm.disabled = false


func _on_confirm() -> void:
	if _need > 1:
		if _picked.size() != _need:
			return
		var picked := _picked.duplicate()
		# 按牌组顺序回传，规则层不依赖点选顺序（除非将来有"按顺序"语义）。
		picked.sort()
		cards_confirmed.emit(picked)
		close()
		return
	if _selected < 0 or _selected >= _rows.size():
		return
	var row: Dictionary = _rows[_selected]
	var deck_index := int(row.get("index", -1))
	if deck_index < 0:
		return
	card_confirmed.emit(deck_index)
	close()


func close() -> void:
	if not _open:
		return
	_open = false
	if _tween != null and _tween.is_valid():
		_tween.kill()
	_tween = create_tween()
	_tween.tween_property(self, "modulate:a", 0.0, Juice.run_overlay_fade_out())
	_tween.tween_callback(_finish_close)


func _finish_close() -> void:
	visible = false
	modulate.a = 1.0
	if _window != null:
		_window.scale = Vector2.ONE
	closed.emit()


func _play_open() -> void:
	modulate.a = 0.0
	_window.pivot_offset = _window.size * 0.5
	_window.scale = Vector2.ONE * 0.96
	if _tween != null and _tween.is_valid():
		_tween.kill()
	_tween = create_tween().set_parallel(true)
	_tween.tween_property(self, "modulate:a", 1.0, Juice.run_overlay_fade_in())
	_tween.tween_property(_window, "scale", Vector2.ONE, Juice.run_overlay_fade_in())


func _on_dim_input(event: InputEvent) -> void:
	if event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		if mb.pressed and mb.button_index == MOUSE_BUTTON_LEFT:
			accept_event()
			close()


func _input(event: InputEvent) -> void:
	if not _open:
		return
	if event is InputEventKey:
		var k := event as InputEventKey
		if k.pressed and not k.echo and k.keycode == KEY_ESCAPE:
			get_viewport().set_input_as_handled()
			close()


func probe_text() -> String:
	return "open=%d mode=%s cards=%d selected=%d need=%d picked=%d" % [
		1 if _open else 0, _mode, _cards.size(), _selected, _need, _picked.size()]
