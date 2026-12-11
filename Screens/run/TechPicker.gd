extends Control
## 职责：营火「付费研究」的科技选择器（BATON_E）。
## 属于：Screens/run
## 纪律：只负责列表与选择；扣金 / 前置校验 / 已研究去重全部由 RunRoot 调 Model 完成。
##
## 节点全部在 `_ready()` 里按数据搭出来（同一个 `.tscn` 可复用），
## 样式只用现有 theme 的默认样式，不新增 `Content/ui/styles/` 语义。

signal tech_picked(tech_id: String)
signal closed

const PANEL_MIN := Vector2(720, 520)
const PANEL_STYLE := preload("res://Content/ui/styles/event_panel.tres")
const BTN_N := preload("res://Content/ui/styles/btn_gold_normal.tres")
const BTN_H := preload("res://Content/ui/styles/btn_gold_hover.tres")
const BTN_P := preload("res://Content/ui/styles/btn_gold_pressed.tres")
const BTN_D := preload("res://Content/ui/styles/btn_dark_disabled.tres")
const TEXT_MAIN := Color(0.95, 0.91, 0.83, 1.0)
const TEXT_DIM := Color(0.78, 0.73, 0.64, 1.0)
const TEXT_GOLD := Color(0.96, 0.83, 0.45, 1.0)

var _list: VBoxContainer
var _title: Label
var _close: Button
var _options: Array = []
var _gold := 0


func _ready() -> void:
	anchor_right = 1.0
	anchor_bottom = 1.0
	mouse_filter = Control.MOUSE_FILTER_STOP
	_build()
	visible = false


func _build() -> void:
	var dim := ColorRect.new()
	dim.color = Color(0.03, 0.028, 0.024, 0.72)
	dim.anchor_right = 1.0
	dim.anchor_bottom = 1.0
	add_child(dim)

	var center := CenterContainer.new()
	center.anchor_right = 1.0
	center.anchor_bottom = 1.0
	add_child(center)

	var panel := PanelContainer.new()
	panel.custom_minimum_size = PANEL_MIN
	panel.add_theme_stylebox_override("panel", PANEL_STYLE)
	center.add_child(panel)

	var outer := MarginContainer.new()
	for side in ["left", "right", "top", "bottom"]:
		outer.add_theme_constant_override("margin_" + side, 18)
	panel.add_child(outer)

	var col := VBoxContainer.new()
	col.add_theme_constant_override("separation", 10)
	outer.add_child(col)

	_title = Label.new()
	_title.text = I18n.t("run.campfire.tech.title")
	_title.horizontal_alignment = HORIZONTAL_ALIGNMENT_LEFT
	_title.add_theme_font_size_override("font_size", 24)
	_title.add_theme_color_override("font_color", TEXT_GOLD)
	col.add_child(_title)

	var hint := Label.new()
	hint.text = I18n.t("run.campfire.tech.desc")
	hint.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	hint.add_theme_color_override("font_color", TEXT_DIM)
	hint.add_theme_font_size_override("font_size", 15)
	col.add_child(hint)

	var scroll := ScrollContainer.new()
	scroll.size_flags_vertical = Control.SIZE_EXPAND_FILL
	scroll.custom_minimum_size = Vector2(0, 280)
	col.add_child(scroll)

	_list = VBoxContainer.new()
	_list.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_list.add_theme_constant_override("separation", 6)
	scroll.add_child(_list)

	_close = Button.new()
	_close.text = I18n.t("run.common.cancel")
	_close.add_theme_stylebox_override("normal", BTN_N)
	_close.add_theme_stylebox_override("hover", BTN_H)
	_close.add_theme_stylebox_override("pressed", BTN_P)
	_close.add_theme_stylebox_override("disabled", BTN_D)
	_close.add_theme_color_override("font_color", TEXT_MAIN)
	_close.custom_minimum_size = Vector2(0, 44)
	_close.pressed.connect(func() -> void:
		visible = false
		closed.emit())
	col.add_child(_close)


## options = [{tech_id, name_key, desc_key, rarity, category, price, prereq}]
func open(options: Array, gold: int) -> void:
	_options = options
	_gold = gold
	_rebuild()
	visible = true


func _rebuild() -> void:
	if _list == null:
		return
	for c in _list.get_children():
		_list.remove_child(c)
		c.queue_free()
	for i in range(_options.size()):
		_list.add_child(_row(i, _options[i]))
	if _options.is_empty():
		var empty := Label.new()
		empty.text = I18n.t("run.shop.tech.empty")
		empty.add_theme_color_override("font_color", TEXT_DIM)
		_list.add_child(empty)


func _row(index: int, opt: Dictionary) -> Control:
	var row := HBoxContainer.new()
	row.add_theme_constant_override("separation", 10)

	var badge := Label.new()
	badge.text = "%s · %s" % [_rarity_text(String(opt.get("rarity", "common"))),
		I18n.t("tech." + String(opt.get("tech_id", "")) + ".name")]
	badge.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	badge.add_theme_color_override("font_color", _rarity_color(String(opt.get("rarity", "common"))))
	badge.add_theme_font_size_override("font_size", 17)
	row.add_child(badge)

	var price := Label.new()
	price.text = "%d" % int(opt.get("price", 0))
	price.custom_minimum_size = Vector2(48, 0)
	price.horizontal_alignment = HORIZONTAL_ALIGNMENT_RIGHT
	price.add_theme_color_override("font_color", TEXT_GOLD)
	price.add_theme_font_size_override("font_size", 17)
	row.add_child(price)

	var btn := Button.new()
	btn.text = I18n.t("run.campfire.tech.button")
	btn.disabled = _gold < int(opt.get("price", 0))
	btn.name = "TechPick_%d" % index
	btn.add_theme_stylebox_override("normal", BTN_N)
	btn.add_theme_stylebox_override("hover", BTN_H)
	btn.add_theme_stylebox_override("pressed", BTN_P)
	btn.add_theme_stylebox_override("disabled", BTN_D)
	btn.add_theme_color_override("font_color", TEXT_MAIN)
	btn.custom_minimum_size = Vector2(112, 40)
	var tech_id := String(opt.get("tech_id", ""))
	btn.pressed.connect(func() -> void:
		visible = false
		tech_picked.emit(tech_id))
	row.add_child(btn)
	return row


func _rarity_text(rarity: String) -> String:
	match rarity:
		"rare": return "★3"
		"uncommon": return "★2"
		_: return "★1"


func _rarity_color(rarity: String) -> Color:
	match rarity:
		"rare": return Color(0.98, 0.78, 0.38, 1.0)
		"uncommon": return Color(0.62, 0.80, 0.98, 1.0)
		_: return Color(0.86, 0.86, 0.83, 1.0)


func probe_text() -> String:
	return "picker=%d options=%d gold=%d" % [1 if visible else 0, _options.size(), _gold]
