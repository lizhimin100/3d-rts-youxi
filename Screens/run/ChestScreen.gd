extends Control
## 职责：宝箱房（BATON_08）—— 金币 + 建筑牌三选一（直接加入牌组，可跳过）。
## 属于：Screens/run
## 纪律：
##   · 只读 RunInfo 快照（chest）；规则（候选、加入牌组、跳过）全部由 RunRoot 调 Model；
##   · 只发意图信号：choice_requested / skip_requested / leave_requested；
##   · 文案全部走 I18n.t(key)，本文件零写死中文。

signal choice_requested(index: int)
signal skip_requested
signal leave_requested

@onready var _title: Label = %Title
@onready var _subtitle: Label = %Subtitle
@onready var _gold_label: Label = %GoldLabel
@onready var _hint_label: Label = %HintLabel
@onready var _choices_row: HBoxContainer = %ChoicesRow
@onready var _skip_btn: Button = %SkipButton
@onready var _result_label: Label = %ResultLabel
@onready var _proceed: BaseButton = %ChestProceedArrow
@onready var _toast: Control = %Toast

var _planning: Dictionary = {}
var _choice_btns: Array[Button] = []
var _open := false
var _gold := 0
var _choices: Array = []
var _picked_id := ""
var _resolved := false
var _skipped := false


func _ready() -> void:
	_title.text = I18n.t("run.chest.title")
	_subtitle.text = I18n.t("run.chest.subtitle")
	_skip_btn.text = I18n.t("run.chest.skip")
	_proceed.set_label(I18n.t("run.chest.continue"))
	_proceed.pressed.connect(func() -> void: leave_requested.emit())
	_skip_btn.pressed.connect(func() -> void: skip_requested.emit())
	_toast.call("clear")
	visible = false
	_result_label.visible = false


func _card_def(id: String) -> Dictionary:
	var cards: Variant = _planning.get("cards", [])
	if cards is Array:
		for raw in cards:
			if raw is Dictionary and String((raw as Dictionary).get("id", "")) == id:
				return raw
	return {}


func _card_name(id: String) -> String:
	var key := "card." + id
	return I18n.t(key) if I18n.has(key) else id


func _card_cost(id: String) -> int:
	var def := _card_def(id)
	return int(def.get("cost_cp", 0))


func _card_desc(id: String) -> String:
	var key := "card." + id + ".desc"
	return I18n.t(key) if I18n.has(key) else ""


func _card_icon(id: String) -> String:
	var def := _card_def(id)
	var path := String(def.get("icon_path", ""))
	if path.is_empty():
		var bid := String(def.get("building", ""))
		for raw in _planning.get("buildings", []):
			if raw is Dictionary and String((raw as Dictionary).get("id", "")) == bid:
				path = String((raw as Dictionary).get("icon_path", ""))
				break
	return path


## RunRoot 注入：RunInfo 快照 + planning.json（卡面名称 / 图标 / 费用 / 描述）。
func set_chest(info: Dictionary, planning: Dictionary) -> void:
	_planning = planning if planning != null else {}
	var chest: Variant = info.get("chest", null)
	if chest == null or not (chest is Dictionary):
		_open = false
		visible = false
		return
	var c: Dictionary = chest
	_open = true
	visible = true
	_gold = int(c.get("gold", 0))
	_choices = c.get("choices", []) if c.get("choices", []) is Array else []
	_picked_id = String(c.get("picked_card_id", ""))
	_resolved = bool(c.get("resolved", false))
	_skipped = bool(c.get("skipped", false))
	_render()


func _render() -> void:
	_gold_label.text = I18n.t("run.chest.gold", {"gold": _gold})
	_proceed.set_arrow_enabled(_resolved)
	if _resolved:
		_choices_row.visible = false
		_skip_btn.visible = false
		_hint_label.text = ""
		_result_label.visible = true
		if not _picked_id.is_empty():
			_result_label.text = I18n.t("run.chest.picked", {"name": _card_name(_picked_id)})
		elif _skipped:
			_result_label.text = I18n.t("run.chest.skipped")
		else:
			_result_label.text = I18n.t("run.chest.exhausted")
		return
	_result_label.visible = false
	_choices_row.visible = true
	_skip_btn.visible = true
	_skip_btn.disabled = false
	_hint_label.text = I18n.t("run.chest.draft_hint") if not _choices.is_empty() \
		else I18n.t("run.chest.exhausted")
	_rebuild_choices()


func _rebuild_choices() -> void:
	for child in _choices_row.get_children():
		_choices_row.remove_child(child)
		child.queue_free()
	_choice_btns.clear()
	for i in range(_choices.size()):
		var tile := _make_choice_tile(i, String(_choices[i]))
		_choices_row.add_child(tile)
		_choice_btns.append(tile)


func _make_choice_tile(index: int, id: String) -> Button:
	var btn := Button.new()
	btn.name = "ChestChoice_%d" % index
	btn.custom_minimum_size = Vector2(320, 330)
	btn.focus_mode = Control.FOCUS_NONE
	btn.text = ""
	for pair in [["normal", "card_build_normal.tres"], ["hover", "card_build_hover.tres"],
			["pressed", "card_build_hover.tres"]]:
		var path := "res://Content/ui/styles/" + String(pair[1])
		if ResourceLoader.exists(path):
			btn.add_theme_stylebox_override(String(pair[0]), load(path) as StyleBox)
	btn.tooltip_text = I18n.t("run.chest.choice", {"name": _card_name(id)})
	btn.pressed.connect(func() -> void: choice_requested.emit(index))

	var box := VBoxContainer.new()
	box.name = "TileBox"
	box.mouse_filter = Control.MOUSE_FILTER_IGNORE
	box.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	box.offset_left = 18.0
	box.offset_top = 16.0
	box.offset_right = -18.0
	box.offset_bottom = -16.0
	box.add_theme_constant_override("separation", 8)
	btn.add_child(box)

	var icon_center := CenterContainer.new()
	icon_center.mouse_filter = Control.MOUSE_FILTER_IGNORE
	box.add_child(icon_center)
	var icon_path := _card_icon(id)
	if not icon_path.is_empty() and ResourceLoader.exists(icon_path):
		var icon := TextureRect.new()
		icon.name = "Icon"
		icon.custom_minimum_size = Vector2(96, 96)
		icon.texture = load(icon_path) as Texture2D
		icon.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
		icon.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
		icon.mouse_filter = Control.MOUSE_FILTER_IGNORE
		icon_center.add_child(icon)

	var name_label := Label.new()
	name_label.name = "Name"
	name_label.text = _card_name(id)
	name_label.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	name_label.mouse_filter = Control.MOUSE_FILTER_IGNORE
	name_label.add_theme_font_size_override("font_size", 24)
	name_label.add_theme_color_override("font_color", Color(0.96, 0.86, 0.62, 1.0))
	box.add_child(name_label)

	var cost_label := Label.new()
	cost_label.name = "Cost"
	cost_label.text = I18n.t("run.chest.cost", {"n": _card_cost(id)})
	cost_label.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	cost_label.mouse_filter = Control.MOUSE_FILTER_IGNORE
	cost_label.add_theme_font_size_override("font_size", 16)
	cost_label.add_theme_color_override("font_color", Color(0.85, 0.72, 0.42, 1.0))
	box.add_child(cost_label)

	var desc_label := Label.new()
	desc_label.name = "Desc"
	desc_label.text = _card_desc(id)
	desc_label.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	desc_label.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	desc_label.mouse_filter = Control.MOUSE_FILTER_IGNORE
	desc_label.add_theme_font_size_override("font_size", 14)
	desc_label.add_theme_color_override("font_color", Color(0.78, 0.73, 0.64, 1.0))
	desc_label.size_flags_vertical = Control.SIZE_EXPAND_FILL
	box.add_child(desc_label)
	return btn


func show_toast(text: String, hold: float = 0.0) -> void:
	if _toast != null and is_instance_valid(_toast):
		_toast.call("show_text", text, hold)


func force_clear_popups() -> void:
	if _toast != null and is_instance_valid(_toast) and _toast.has_method("clear"):
		_toast.call("clear")


func probe_text() -> String:
	return "open=%d gold=%d choices=%d picked=%s resolved=%d skipped=%d" % [
		1 if visible else 0, _gold, _choices.size(), _picked_id,
		1 if _resolved else 0, 1 if _skipped else 0]
