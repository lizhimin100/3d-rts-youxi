extends Control
## 职责：营地商店（6 张标价随机卡 + 删牌服务台）。
## 属于：Screens/run
## 纪律：买 / 删只发意图信号；扣钱、加牌、永久删除全部由 RunRoot 调 Model。

signal buy_requested(slot: int)
signal scroll_buy_requested(slot: int)
## BATON_E：2 个固定科技位（槽 1 通用 / 槽 2 单位）
signal tech_buy_requested(slot: int)
signal remove_requested
signal leave_requested

const TILE_SCENE := preload("res://Screens/run/ShopCardTile.tscn")
const SCROLL_ROW_SCENE := preload("res://Screens/run/ScrollShopRow.tscn")
const RunCards := preload("res://Screens/run/RunCards.gd")
const CARD_SIZE := Vector2(190, 312)

@onready var _title: Label = %Title
@onready var _subtitle: Label = %Subtitle
@onready var _stock_title: Label = %StockTitle
@onready var _grid: GridContainer = %StockGrid
@onready var _scroll_title: Label = %ScrollTitle
@onready var _scroll_shelf: VBoxContainer = %ScrollShelf
@onready var _scroll_empty: Label = %ScrollEmpty
@onready var _service_title: Label = %ServiceTitle
@onready var _service_desc: Label = %ServiceDesc
@onready var _remove_price: Label = %RemovePrice
@onready var _remove_btn: Button = %RemoveButton
@onready var _used_label: Label = %UsedLabel
@onready var _proceed: BaseButton = %ShopProceedArrow
@onready var _toast: Control = %Toast

var _tiles: Array[Control] = []
var _scroll_rows: Array[Control] = []
var _shop: Dictionary = {}
## BATON_E：科技货架（运行期搭在 StockVBox 里，2 行）
var _tech_title: Label = null
var _tech_shelf: VBoxContainer = null
var _tech_rows: Array[Control] = []
var _deck_count := 0
var _gold := 0


func _ready() -> void:
	_title.text = I18n.t("run.shop.title")
	_subtitle.text = I18n.t("run.shop.subtitle")
	_stock_title.text = I18n.t("run.shop.stock")
	_scroll_title.text = I18n.t("run.shop.scrolls")
	_scroll_empty.text = I18n.t("run.shop.scroll.empty")
	_service_title.text = I18n.t("run.shop.remove.title")
	_service_desc.text = I18n.t("run.shop.remove.desc")
	_remove_btn.text = I18n.t("run.shop.remove.button")
	_used_label.text = I18n.t("run.shop.remove.used")
	_remove_btn.pressed.connect(func() -> void: remove_requested.emit())
	_proceed.set_label(I18n.t("run.proceed.default"))
	_proceed.pressed.connect(func() -> void: leave_requested.emit())
	_build_tech_shelf()
	_toast.call("clear")


## 科技货架：标题 + 2 行（稀有度徽 / 名称 / 价格 / 购买）。空表时整段隐藏。
func _build_tech_shelf() -> void:
	if _tech_shelf != null:
		return
	var host := get_node_or_null("Body/StockPanel/StockVBox") as VBoxContainer
	if host == null:
		return
	_tech_title = Label.new()
	_tech_title.name = "TechTitle"
	_tech_title.text = I18n.t("run.shop.tech.title")
	_tech_title.add_theme_font_size_override("font_size", 18)
	host.add_child(_tech_title)
	_tech_shelf = VBoxContainer.new()
	_tech_shelf.name = "TechShelf"
	_tech_shelf.add_theme_constant_override("separation", 6)
	host.add_child(_tech_shelf)


func _rebuild_tech_shelf() -> void:
	if _tech_shelf == null:
		return
	for row in _tech_rows:
		if is_instance_valid(row):
			_tech_shelf.remove_child(row)
			row.queue_free()
	_tech_rows.clear()
	var rows: Array = _shop.get("techs", [])
	var shown := 0
	for i in range(rows.size()):
		var data: Dictionary = rows[i]
		var row := _tech_row(i, data)
		_tech_shelf.add_child(row)
		_tech_rows.append(row)
		shown += 1
	var empty := shown == 0
	if _tech_title != null:
		_tech_title.visible = not empty
		_tech_title.text = I18n.t("run.shop.tech.title") if not empty else I18n.t("run.shop.tech.empty")
		_tech_title.visible = not empty
	_tech_shelf.visible = not empty


func _tech_row(index: int, data: Dictionary) -> Control:
	var row := HBoxContainer.new()
	row.name = "ShopTech_%d" % index
	row.add_theme_constant_override("separation", 8)
	var tech_id := String(data.get("tech_id", ""))
	var rarity := String(data.get("rarity", "common"))
	var badge := Label.new()
	badge.text = "%s · %s" % [_rarity_text(rarity), I18n.t("tech." + tech_id + ".name")]
	badge.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	badge.add_theme_color_override("font_color", _rarity_color(rarity))
	row.add_child(badge)
	var price := Label.new()
	price.text = "%d" % int(data.get("price", 0))
	price.custom_minimum_size = Vector2(48, 0)
	price.horizontal_alignment = HORIZONTAL_ALIGNMENT_RIGHT
	price.add_theme_color_override("font_color", Color(0.96, 0.83, 0.45, 1.0))
	row.add_child(price)
	var btn := Button.new()
	btn.name = "TechBuy_%d" % index
	btn.text = I18n.t("run.shop.buy") if I18n.has("run.shop.buy") else "Buy"
	btn.disabled = bool(data.get("sold", false)) or _gold < int(data.get("price", 0))
	btn.pressed.connect(func() -> void: tech_buy_requested.emit(index))
	row.add_child(btn)
	if bool(data.get("sold", false)):
		badge.modulate = Color(0.6, 0.6, 0.6, 1.0)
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


func set_shop(info: Dictionary, planning: Dictionary, units_doc: Dictionary, all_vars: Dictionary,
		scroll_meta: Dictionary = {}) -> void:
	_shop = info.get("shop", {})
	_deck_count = int(info.get("deck_count", 0))
	_gold = int(info.get("gold", 0))
	var remove_price := int(_shop.get("remove_price", 0))
	var left := int(_shop.get("removals_left", 0))
	_remove_price.text = I18n.t("run.shop.remove.price", {"gold": remove_price})
	_remove_btn.disabled = left <= 0 or _deck_count <= 1
	_used_label.visible = left <= 0
	_rebuild(planning, units_doc, all_vars, scroll_meta)
	_rebuild_tech_shelf()


func _rebuild(planning: Dictionary, units_doc: Dictionary, all_vars: Dictionary,
		scroll_meta: Dictionary = {}) -> void:
	for tile in _tiles:
		if is_instance_valid(tile):
			tile.queue_free()
	_tiles.clear()
	var cards: Array = _shop.get("cards", [])
	for i in range(cards.size()):
		var row: Dictionary = cards[i]
		var card_id := String(row.get("card_id", ""))
		var tile: Control = TILE_SCENE.instantiate()
		tile.name = "ShopCard_%d" % i
		_grid.add_child(tile)
		var meta := RunCards.meta({
			"card_id": card_id,
			"upgraded": false,
			"rarity": String(row.get("rarity", "common")),
		}, planning, units_doc, all_vars)
		tile.call("setup", meta, i, int(row.get("price", 0)),
			bool(row.get("sold", false)), _gold >= int(row.get("price", 0)), CARD_SIZE)
		tile.connect("buy_requested", _on_buy)
		_tiles.append(tile)
	_rebuild_scrolls(scroll_meta)


func _rebuild_scrolls(scroll_meta: Dictionary) -> void:
	for row in _scroll_rows:
		if is_instance_valid(row):
			_scroll_shelf.remove_child(row)
			row.queue_free()
	_scroll_rows.clear()
	var scrolls: Array = _shop.get("scrolls", [])
	_scroll_empty.visible = scrolls.is_empty()
	for i in range(scrolls.size()):
		var row_data: Dictionary = scrolls[i]
		var row: Control = SCROLL_ROW_SCENE.instantiate()
		row.name = "ShopScroll_%d" % i
		_scroll_shelf.add_child(row)
		row.call("setup", i, String(row_data.get("scroll_id", "")), int(row_data.get("price", 0)),
			bool(row_data.get("sold", false)), _gold >= int(row_data.get("price", 0)), scroll_meta)
		row.connect("buy_requested", _on_scroll_buy)
		_scroll_rows.append(row)


func _on_buy(slot: int) -> void:
	buy_requested.emit(slot)


func _on_scroll_buy(slot: int) -> void:
	scroll_buy_requested.emit(slot)


func show_toast(text: String, hold: float = 0.0) -> void:
	if _toast != null and is_instance_valid(_toast):
		_toast.call("show_text", text, hold)


## BATON_05A：转场前强制收起商店飘字。
func force_clear_popups() -> void:
	if _toast != null and is_instance_valid(_toast) and _toast.has_method("clear"):
		_toast.call("clear")


func probe_text() -> String:
	var sold := 0
	for raw in _shop.get("cards", []):
		if bool((raw as Dictionary).get("sold", false)):
			sold += 1
	var scroll_sold := 0
	for raw in _shop.get("scrolls", []):
		if bool((raw as Dictionary).get("sold", false)):
			scroll_sold += 1
	var tech_sold := 0
	for raw in _shop.get("techs", []):
		if bool((raw as Dictionary).get("sold", false)):
			tech_sold += 1
	return "cards=%d sold=%d scrolls=%d scroll_sold=%d techs=%d tech_sold=%d gold=%d remove=%d left=%d" % [
		_tiles.size(), sold, _scroll_rows.size(), scroll_sold,
		_tech_rows.size(), tech_sold, _gold,
		int(_shop.get("remove_price", 0)), int(_shop.get("removals_left", 0))]
