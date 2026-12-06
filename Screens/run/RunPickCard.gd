extends Button
## 职责：可选择的牌组卡位（商店删牌 / 营火锻造共用）—— 卡面 + 选中金框。
## 属于：Screens/run
## 纪律：卡面只读 RunCards 生成的 meta；这里不碰任何规则。

signal picked(deck_index: int)

const CARD_SCENE_PATH := "res://Screens/hud/" + "\u5361\u724c.tscn"

@onready var _slot: Control = %CardSlot
@onready var _selection: Panel = %Selection

var deck_index := -1
var _card: Control = null


func _ready() -> void:
	pressed.connect(func() -> void: picked.emit(deck_index))
	_selection.visible = false


func setup(meta: Dictionary, index: int, card_size: Vector2) -> void:
	deck_index = index
	custom_minimum_size = card_size + Vector2(16, 16)
	_card = (load(CARD_SCENE_PATH) as PackedScene).instantiate() as Control
	if _card == null:
		return
	_card.custom_minimum_size = card_size
	_slot.add_child(_card)
	_card.call("set_preview", true)
	_card.call("setup", meta)
	_card.mouse_filter = Control.MOUSE_FILTER_IGNORE


func set_selected(on: bool) -> void:
	_selection.visible = on
	modulate = Color(1, 1, 1, 1) if on else Color(0.92, 0.89, 0.83, 1)
	if on:
		var t := create_tween()
		t.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
		t.tween_property(self, "scale", Vector2(1.03, 1.03), 0.09)
	else:
		scale = Vector2.ONE


func is_selected() -> bool:
	return _selection.visible
