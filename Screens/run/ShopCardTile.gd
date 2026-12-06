extends Button
## 职责：商店货架上的一个卡位（卡面 + 暗金价格牌 + 售罄态）。
## 属于：Screens/run
## 纪律：价格与是否售罄来自 RunState；这里只转发购买意图，不扣钱。

signal buy_requested(slot: int)

const CARD_SCENE_PATH := "res://Screens/hud/" + "\u5361\u724c.tscn"
const STYLE_DIR := "res://Content/ui/styles/"

@onready var _slot: Control = %CardSlot
@onready var _price_plate: PanelContainer = %PricePlate
@onready var _price: Label = %Price
@onready var _sold: Label = %SoldLabel

var slot := -1
var price := 0
var sold := false
var affordable := true


func _ready() -> void:
	pressed.connect(func() -> void: buy_requested.emit(slot))


func setup(meta: Dictionary, slot_index: int, price_value: int, is_sold: bool, can_afford: bool, card_size: Vector2) -> void:
	slot = slot_index
	price = price_value
	sold = is_sold
	affordable = can_afford
	custom_minimum_size = card_size + Vector2(10, 62)
	var card: Control = (load(CARD_SCENE_PATH) as PackedScene).instantiate()
	card.custom_minimum_size = card_size
	_slot.add_child(card)
	card.call("set_preview", true)
	card.call("setup", meta)
	# 点击必须落在整张卡位按钮上（卡面只做显示，不抢鼠标）。
	card.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_price.text = I18n.t("run.shop.price", {"gold": price})
	_price.add_theme_color_override("font_color",
		Color(0.953, 0.906, 0.808) if affordable else Color(0.69, 0.27, 0.20))
	_sold.text = I18n.t("run.shop.sold")
	_sold.visible = sold
	_price.visible = not sold
	disabled = sold
	modulate = Color(0.62, 0.58, 0.52, 0.85) if sold else Color.WHITE
	if sold:
		card.modulate = Color(0.5, 0.47, 0.43, 0.8)
	tooltip_text = I18n.t("run.shop.sold_tip") if sold else I18n.t("run.shop.buy_tip")
