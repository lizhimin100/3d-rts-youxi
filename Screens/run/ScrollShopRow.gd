extends Button
## 职责：商店「卷轴货架」的一行（图标 / 名称 / 标价 / 售罄态）。
## 属于：Screens/run
## 纪律：价格与售罄来自 RunState；这里只转发购买意图。

signal buy_requested(slot: int)

const EMPTY_ICON := "res://Content/ui/icons/icon_scroll_slot.svg"

@onready var _icon: TextureRect = %Icon
@onready var _name: Label = %Name
@onready var _price: Label = %Price

var slot := -1


func _ready() -> void:
	pressed.connect(func() -> void: buy_requested.emit(slot))


func setup(slot_index: int, scroll_id: String, price_value: int, sold: bool,
		affordable: bool, meta: Dictionary) -> void:
	slot = slot_index
	var info: Dictionary = meta.get(scroll_id, {})
	var icon_path := String(info.get("icon", ""))
	_icon.texture = load(icon_path) as Texture2D if ResourceLoader.exists(icon_path) \
		else load(EMPTY_ICON) as Texture2D
	_name.text = I18n.t(String(info.get("name_key", "scroll." + scroll_id + ".name")))
	_price.text = I18n.t("run.shop.scroll.sold") if sold else I18n.t("run.shop.scroll.price",
		{"gold": price_value})
	_price.add_theme_color_override("font_color",
		Color(0.851, 0.71, 0.361) if affordable else Color(0.69, 0.27, 0.20))
	disabled = sold
	modulate = Color(0.58, 0.54, 0.48, 0.85) if sold else Color.WHITE
	tooltip_text = I18n.t("run.shop.scroll.tip", {
		"name": _name.text,
		"desc": I18n.t(String(info.get("desc_key", "scroll." + scroll_id + ".desc"))),
	})
