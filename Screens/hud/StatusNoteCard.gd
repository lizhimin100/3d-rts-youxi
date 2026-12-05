extends PanelContainer
## 职责：**状态说明卡**（BATON_7 连环说明 Level 2 里的强化 / 负面条目）。
##       一张卡 = 一条状态：图标 + 中文名 + 层数 + 一句说明；悬停由管理器按矩形命中后开 Level 3。
## 属于：Screens/hud（样式 Content/ui/styles/status_note_card.tres）
##
## 纪律：文案 100% 来自 I18n；本文件零写死中文；数值（层数）只显示调用方给的数。

signal card_hovered(card: Control)
signal card_unhovered(card: Control)

const Juice := preload("res://Screens/world/art/juice_config.gd")

@onready var _icon: TextureRect = $Row/Icon
@onready var _name: Label = $Row/Col/Top/Name
@onready var _stacks: Label = $Row/Col/Top/Stacks
@onready var _desc: Label = $Row/Col/Desc
@onready var _target: Label = $Row/Col/Target

var _data: Dictionary = {}
var _index := -1
var _narrow := false


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_PASS
	mouse_entered.connect(func() -> void: card_hovered.emit(self))
	mouse_exited.connect(func() -> void: card_unhovered.emit(self))


func setup(data: Dictionary, narrow: bool = false) -> void:
	_data = data
	_narrow = narrow
	var card_w := Juice.tt_card_size(narrow).x
	var h := Juice.tt_status_note_h(narrow)
	custom_minimum_size = Vector2(card_w, h)
	size = Vector2(card_w, h)
	_name.add_theme_font_size_override("font_size", Juice.tt_font("status_note", narrow))
	_desc.add_theme_font_size_override("font_size", Juice.tt_font("status_note", narrow) - 2)
	_target.add_theme_font_size_override("font_size", Juice.tt_font("status_note", narrow) - 2)
	_name.text = _resolve_name()
	_stacks.text = "×%d" % int(data.get("stacks", 1))
	_stacks.visible = int(data.get("stacks", 1)) > 1
	_desc.text = String(data.get("desc", ""))
	var icon := String(data.get("icon", ""))
	_icon.texture = (load(icon) as Texture2D) if not icon.is_empty() and ResourceLoader.exists(icon) else null
	var tone := String(data.get("tone", "buff"))
	_name.theme_type_variation = &"BuffText" if tone == "buff" else (&"DebuffText" if tone == "debuff" else &"StatusName")
	var target := String(data.get("target", ""))
	_target.text = target
	_target.visible = not target.is_empty()
	_name.tooltip_text = _name.text


func _resolve_name() -> String:
	var key := String(_data.get("name_key", ""))
	if not key.is_empty() and I18n.has(key):
		return I18n.t(key)
	return String(_data.get("name", _data.get("id", "")))


func set_index(i: int) -> void:
	_index = i
	name = "StatusNoteCard%d" % i


func index() -> int:
	return _index


func detail() -> Dictionary:
	return {"title": _name.text, "desc": String(_data.get("desc", "")), "lines": [], "icon": String(_data.get("icon", ""))}


func probe_text() -> String:
	return "name=%s stacks=%d tone=%s" % [_name.text, int(_data.get("stacks", 1)), String(_data.get("tone", "buff"))]
