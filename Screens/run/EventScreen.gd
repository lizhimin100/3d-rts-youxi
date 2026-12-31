extends Control
## 职责：随机事件界面（左插图槽位 + 右极简情景短述 + 2~3 个选择按钮 + 结果反馈
##       + BATON_H2 选项悬停说明：关联卡牌实景预览 + 机制词条解释）。
## 属于：Screens/run
## 纪律：
##   · 文案 100% 走 ui.csv；插图槽位来自 events.json 的 art 路径；
##   · 点击只发信号，真正扣血 / 扣金 / 给卷轴 / 删牌由 RunRoot 调 Model；
##   · 悬停说明**绝不复读按钮文案**：只旁显「选项真正关联的卡牌」与「命中的机制关键词」；
##     两者都没有（纯加减血量 / 金币）时，不弹任何气泡；
##   · 卡牌预览直接实例化现有的 `卡牌.tscn`（同一套卡面），词条直读 `KeywordDict`
##     （状态表 / 附魔表 / 卡牌徽章文案），本文件不写死任何游戏文案。

signal option_chosen(index: int)
signal continue_requested

const OPTION_SCENE := preload("res://Screens/run/EventOption.tscn")
const CARD_SCENE_PATH := "res://Screens/hud/" + "\u5361\u724c.tscn"
const RunCards := preload("res://Screens/run/RunCards.gd")
const KeywordDict := preload("res://Screens/run/KeywordDict.gd")
const Juice := preload("res://Screens/world/art/juice_config.gd")
const PANEL_STYLE := "res://Content/ui/styles/run_panel.tres"

@onready var _title: Label = %Title
@onready var _desc: Label = %Desc
@onready var _art: TextureRect = %Art
@onready var _option_list: VBoxContainer = %OptionList
@onready var _result_panel: PanelContainer = %ResultPanel
@onready var _result_title: Label = %ResultTitle
@onready var _result_text: Label = %ResultText
@onready var _proceed: BaseButton = %EventProceedArrow
@onready var _notice: Label = %Notice

var _event: Dictionary = {}
var _options: Array[Control] = []
var _leaving := false

## 事件数据：RunRoot 注入的同一份 events.json + 卡面资料（用于旁显卡牌实景）。
var _events_doc: Dictionary = {}
var _planning: Dictionary = {}
var _units_doc: Dictionary = {}
var _all_vars: Dictionary = {}
var _event_def: Dictionary = {}

## 悬停说明（运行期搭：内容完全是动态的，只有外壳与样式固定）。
var _tip: PanelContainer = null
var _tip_card_box: VBoxContainer = null
var _tip_card_title: Label = null
var _tip_card_row: HBoxContainer = null
var _tip_kw_box: VBoxContainer = null
var _tip_kw_title: Label = null
var _tip_kw_rows: VBoxContainer = null
var _tip_tween: Tween = null
var _tip_hover := -1
## 自检 / 截图读数：tip=1 opt=0 cards=1 kws=2
var event_tip_probe := "tip=0 opt=-1 cards=0 kws=0"


func _ready() -> void:
	_proceed.set_label(I18n.t("run.proceed.default"))
	_result_title.text = I18n.t("run.event.result.title")
	_proceed.pressed.connect(_on_continue)
	_notice.text = ""
	_result_panel.visible = false
	_build_tip()


func _on_continue() -> void:
	if _leaving:
		return
	_leaving = true
	var tween := create_tween()
	tween.tween_property(self, "modulate:a", 0.0, 0.16)
	tween.tween_callback(func() -> void:
		_leaving = false
		modulate.a = 1.0
		continue_requested.emit())


## RunRoot 注入：事件快照 + 卡面资料 + events.json（选项的 ops / 卡牌 id 真源）。
func set_event(info: Dictionary, planning: Dictionary, units: Dictionary, vars: Dictionary,
		events_doc: Dictionary = {}) -> void:
	_planning = planning
	_units_doc = units
	_all_vars = vars
	_events_doc = events_doc
	_event = info.get("event", {})
	_event_def = _find_event_def(String(_event.get("event_id", "")))
	_rebuild()


func refresh(info: Dictionary) -> void:
	_event = info.get("event", {})
	if _event.is_empty():
		return
	_event_def = _find_event_def(String(_event.get("event_id", "")))
	if bool(_event.get("resolved", false)):
		_show_result()
	else:
		_rebuild()


func _find_event_def(event_id: String) -> Dictionary:
	if event_id.is_empty():
		return {}
	for raw in _events_doc.get("events", []):
		var row: Dictionary = raw
		if String(row.get("id", "")) == event_id:
			return row
	return {}


func _rebuild() -> void:
	_hide_tip()
	_notice.text = ""
	_result_panel.visible = false
	_option_list.visible = true
	_clear_options()
	if _event.is_empty():
		return
	_title.text = I18n.t(String(_event.get("title_key", "")))
	_desc.text = I18n.t(String(_event.get("desc_key", "")))
	var art_path := String(_event.get("art", ""))
	_art.texture = load(art_path) as Texture2D if ResourceLoader.exists(art_path) else null
	var options: Array = _event.get("options", [])
	for i in range(options.size()):
		var row: Dictionary = options[i]
		var btn: Control = OPTION_SCENE.instantiate()
		btn.name = "EventOption_%d" % i
		_option_list.add_child(btn)
		btn.call("setup", i, I18n.t(String(row.get("label_key", ""))))
		btn.connect("option_pressed", _on_option_pressed)
		btn.connect("option_hovered", _on_option_hover)
		_options.append(btn)
	_proceed.set_arrow_enabled(false)


func _clear_options() -> void:
	for btn in _options:
		if is_instance_valid(btn):
			_option_list.remove_child(btn)
			btn.queue_free()
	_options.clear()


func _on_option_pressed(index: int) -> void:
	_hide_tip()
	_notice.text = ""
	option_chosen.emit(index)


func _show_result() -> void:
	_hide_tip()
	_option_list.visible = false
	_result_panel.visible = true
	_result_text.text = I18n.t(String(_event.get("result_key", "")), _result_params())
	_proceed.set_arrow_enabled(true)
	_notice.text = ""


# ===========================================================================
# BATON_H2 选项悬停说明（去重复读 + 卡牌实景 + 机制词条）
# ===========================================================================
func _build_tip() -> void:
	if _tip != null:
		return
	_tip = PanelContainer.new()
	_tip.name = "EventHoverTip"
	_tip.visible = false
	_tip.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_tip.z_index = 60
	if ResourceLoader.exists(PANEL_STYLE):
		_tip.add_theme_stylebox_override("panel", load(PANEL_STYLE) as StyleBox)
	add_child(_tip)
	var margin := MarginContainer.new()
	margin.name = "TipMargin"
	margin.mouse_filter = Control.MOUSE_FILTER_IGNORE
	var pad := int(round(Juice.event_tip_pad()))
	for side in ["margin_left", "margin_top", "margin_right", "margin_bottom"]:
		margin.add_theme_constant_override(side, pad)
	_tip.add_child(margin)
	var root := HBoxContainer.new()
	root.name = "TipRow"
	root.mouse_filter = Control.MOUSE_FILTER_IGNORE
	root.add_theme_constant_override("separation", int(round(Juice.event_tip_gap())))
	margin.add_child(root)

	_tip_card_box = VBoxContainer.new()
	_tip_card_box.name = "TipCardBox"
	_tip_card_box.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_tip_card_box.add_theme_constant_override("separation", 6)
	root.add_child(_tip_card_box)
	_tip_card_title = Label.new()
	_tip_card_title.name = "TipCardTitle"
	_tip_card_title.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_tip_card_title.text = I18n.t("run.event.tip.cards")
	_tip_card_title.add_theme_font_size_override("font_size", Juice.event_tip_title_size())
	_tip_card_title.add_theme_color_override("font_color", Color(0.851, 0.71, 0.361, 1))
	_tip_card_box.add_child(_tip_card_title)
	_tip_card_row = HBoxContainer.new()
	_tip_card_row.name = "TipCardRow"
	_tip_card_row.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_tip_card_row.add_theme_constant_override("separation", int(round(Juice.event_tip_gap() * 0.5)))
	_tip_card_box.add_child(_tip_card_row)

	_tip_kw_box = VBoxContainer.new()
	_tip_kw_box.name = "TipKeywordBox"
	_tip_kw_box.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_tip_kw_box.add_theme_constant_override("separation", 6)
	root.add_child(_tip_kw_box)
	_tip_kw_title = Label.new()
	_tip_kw_title.name = "TipKeywordTitle"
	_tip_kw_title.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_tip_kw_title.text = I18n.t("run.event.tip.keywords")
	_tip_kw_title.add_theme_font_size_override("font_size", Juice.event_tip_title_size())
	_tip_kw_title.add_theme_color_override("font_color", Color(0.851, 0.71, 0.361, 1))
	_tip_kw_box.add_child(_tip_kw_title)
	_tip_kw_rows = VBoxContainer.new()
	_tip_kw_rows.name = "TipKeywordRows"
	_tip_kw_rows.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_tip_kw_rows.add_theme_constant_override("separation", 8)
	_tip_kw_box.add_child(_tip_kw_rows)


func _on_option_hover(index: int, on: bool) -> void:
	if not on:
		if _tip_hover == index:
			_hide_tip()
		return
	if bool(_event.get("resolved", false)):
		return
	_show_tip(index)


func _show_tip(index: int) -> void:
	if index < 0 or index >= _options.size():
		return
	var card_ids := _option_card_ids(index)
	var keyword_text := _option_scan_text(index, card_ids)
	var keywords := KeywordDict.scan(keyword_text)
	# 既无关联卡牌、也无机制关键词：不弹无意义的重复气泡。
	if card_ids.is_empty() and keywords.is_empty():
		_hide_tip()
		return
	_tip_hover = index
	_purge_children(_tip_card_row)
	_purge_children(_tip_kw_rows)
	_fill_tip_cards(card_ids)
	_fill_tip_keywords(keywords, mini(card_ids.size(), Juice.event_tip_card_col_max()))
	_tip_card_box.visible = not card_ids.is_empty()
	_tip_kw_box.visible = not keywords.is_empty()
	_tip.visible = true
	_tip.modulate.a = 0.0
	_tip.reset_size()
	var want := _tip.get_combined_minimum_size()
	_tip.size = want
	_place_tip(_options[index])
	if _tip_tween != null and _tip_tween.is_valid():
		_tip_tween.kill()
	_tip_tween = create_tween()
	_tip_tween.tween_property(_tip, "modulate:a", 1.0, Juice.event_tip_fade_sec())
	event_tip_probe = "tip=1 opt=%d cards=%d kws=%d ids=%s" % [
		index, card_ids.size(), keywords.size(), ",".join(PackedStringArray(card_ids))]


## BATON_05A：转场前强制收起事件悬停说明 / 提示气泡。
func force_clear_popups() -> void:
	_hide_tip()


func _hide_tip() -> void:
	_tip_hover = -1
	event_tip_probe = "tip=0 opt=-1 cards=0 kws=0"
	if _tip == null or not is_instance_valid(_tip):
		return
	_tip.visible = false
	if _tip_tween != null and _tip_tween.is_valid():
		_tip_tween.kill()


## 选项真正关联的卡牌 id：只认 events.json 里带具体 card_id 的 add_card / add_curse。
## BATON_06B：按 option id 对齐原始事件定义（legacy 升级选项已退役，不再用下标硬对）。
func _option_card_ids(index: int) -> Array:
	var ids: Array = []
	var options: Array = _event.get("options", [])
	if index < 0 or index >= options.size():
		return ids
	var opt_id := String((options[index] as Dictionary).get("id", ""))
	var opt: Dictionary = {}
	for raw_def in _event_def.get("options", []):
		if raw_def is Dictionary and String((raw_def as Dictionary).get("id", "")) == opt_id:
			opt = raw_def
			break
	if opt.is_empty():
		return ids
	for raw in opt.get("ops", []):
		var op: Dictionary = raw
		var kind := String(op.get("op", ""))
		if kind != "add_card" and kind != "add_curse":
			continue
		var cid := String(op.get("card_id", ""))
		if cid.is_empty() or ids.has(cid):
			continue
		ids.append(cid)
	return ids


## 扫描文本 = 选项按钮文案 + 关联卡牌的**效果描述**。
## 刻意不扫卡名：`黑铁枷锁` 里含「黑铁」二字，会把名字里的字误当成机制词条。
func _option_scan_text(index: int, card_ids: Array) -> String:
	var parts: Array[String] = []
	var options: Array = _event.get("options", [])
	if index >= 0 and index < options.size():
		parts.append(I18n.t(String((options[index] as Dictionary).get("label_key", ""))))
	for cid in card_ids:
		var meta := _card_meta(String(cid))
		parts.append(String(meta.get("desc", "")))
	return " ".join(PackedStringArray(parts))


func _card_meta(card_id: String) -> Dictionary:
	return RunCards.meta(RunCards.row(_planning, card_id, false), _planning, _units_doc, _all_vars)


func _fill_tip_cards(card_ids: Array) -> void:
	var size := Juice.event_tip_card_size()
	var limit := mini(card_ids.size(), Juice.event_tip_card_col_max())
	for i in range(limit):
		var holder := Control.new()
		holder.name = "TipCardSlot_%d" % i
		holder.custom_minimum_size = size
		holder.mouse_filter = Control.MOUSE_FILTER_IGNORE
		_tip_card_row.add_child(holder)
		var card: Control = (load(CARD_SCENE_PATH) as PackedScene).instantiate() as Control
		card.name = "TipCard_%d" % i
		holder.add_child(card)
		card.call("set_preview", true)
		card.mouse_filter = Control.MOUSE_FILTER_IGNORE
		card.custom_minimum_size = size
		card.size = size
		card.call("setup", _card_meta(String(card_ids[i])))
		card.set_anchors_and_offsets_preset(Control.PRESET_TOP_LEFT, Control.PRESET_MODE_MINSIZE)


func _fill_tip_keywords(keywords: Array, card_count: int) -> void:
	var cards_w := 0.0
	if card_count > 0:
		cards_w = Juice.event_tip_card_size().x * float(card_count) \
			+ Juice.event_tip_gap() * 0.5 * float(card_count - 1) + Juice.event_tip_gap()
	var desc_w := maxf(Juice.event_tip_max_width() - cards_w - Juice.event_tip_pad() * 2.0, 180.0)
	for raw in keywords:
		var row: Dictionary = raw
		var box := VBoxContainer.new()
		box.name = "TipKw_" + String(row.get("id", ""))
		box.mouse_filter = Control.MOUSE_FILTER_IGNORE
		box.add_theme_constant_override("separation", 2)
		_tip_kw_rows.add_child(box)
		var name_label := Label.new()
		name_label.mouse_filter = Control.MOUSE_FILTER_IGNORE
		name_label.text = String(row.get("name", ""))
		name_label.add_theme_font_size_override("font_size", Juice.event_tip_title_size())
		name_label.add_theme_color_override("font_color", Color(0.96, 0.83, 0.45, 1))
		box.add_child(name_label)
		var desc_label := Label.new()
		desc_label.mouse_filter = Control.MOUSE_FILTER_IGNORE
		desc_label.text = String(row.get("desc", ""))
		desc_label.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		desc_label.custom_minimum_size = Vector2(desc_w, 0)
		desc_label.add_theme_font_size_override("font_size", Juice.event_tip_body_size())
		desc_label.add_theme_color_override("font_color", Color(0.88, 0.82, 0.71, 1))
		box.add_child(desc_label)


## 自适应位置：优先放选项右侧；越界翻到左侧；最后夹进屏幕安全边距。
func _place_tip(anchor: Control) -> void:
	var vp := get_viewport_rect().size
	var margin := Juice.event_tip_screen_margin()
	var tip_size := _tip.size
	var ar := anchor.get_global_rect()
	var x := ar.end.x + 12.0
	if x + tip_size.x > vp.x - margin:
		x = ar.position.x - 12.0 - tip_size.x
	x = clampf(x, margin, maxf(vp.x - tip_size.x - margin, margin))
	var y := clampf(ar.position.y, 100.0, maxf(vp.y - tip_size.y - margin, margin))
	_tip.position = Vector2(x, y)


func _purge_children(parent: Node) -> void:
	if parent == null:
		return
	for child in parent.get_children():
		parent.remove_child(child)
		child.queue_free()


# ===========================================================================
# 结果文案 / 探针
# ===========================================================================
func _result_params() -> Dictionary:
	var nums: Dictionary = _event.get("numbers", {})
	var max_hp := int(nums.get("max_hp", 0))
	var params := {
		"gold": maxi(int(nums.get("gold", 0)), 0),
		"hp": absi(int(nums.get("hp", 0))),
		"heal": maxi(int(nums.get("heal", 0)), 0),
		"max_hp": absi(max_hp),
		"max_hp_up": maxi(max_hp, 0),
		"max_hp_down": absi(mini(max_hp, 0)),
		"cost_hp": maxi(int(nums.get("cost_hp", 0)), 0),
		"cost_gold": maxi(int(nums.get("cost_gold", 0)), 0),
		"name": "",
		"scroll": "",
		"card": "",
		"enchant": "",
		"relic": "",
		"tech": "",
	}
	var card_id := String(_event.get("result_card_id", ""))
	var curse_id := String(_event.get("result_curse_id", ""))
	if not card_id.is_empty():
		params["name"] = I18n.t("card." + card_id)
		params["card"] = params["name"]
	elif not curse_id.is_empty():
		params["name"] = I18n.t("card." + curse_id)
		params["card"] = params["name"]
	var scroll_id := String(_event.get("result_scroll_id", ""))
	if not scroll_id.is_empty():
		params["scroll"] = I18n.t("scroll." + scroll_id + ".name")
	var enchant_id := String(_event.get("result_enchant_id", ""))
	if not enchant_id.is_empty():
		params["enchant"] = I18n.t("enchant." + enchant_id.trim_prefix("ench_") + ".name")
	var relic_id := String(_event.get("result_relic_id", ""))
	if not relic_id.is_empty():
		params["relic"] = I18n.t("relic." + relic_id.trim_prefix("relic_") + ".name")
	var tech_id := String(_event.get("result_tech_id", ""))
	if not tech_id.is_empty():
		params["tech"] = I18n.t("tech." + tech_id + ".name")
	return params


func show_notice(text: String) -> void:
	_notice.text = text


func is_resolved() -> bool:
	return bool(_event.get("resolved", false))


func probe_text() -> String:
	return "event=%s resolved=%d options=%d result=%s tip=%d" % [
		String(_event.get("event_id", "")),
		1 if bool(_event.get("resolved", false)) else 0,
		_options.size(), String(_event.get("result_key", "")), _tip_hover + 1]


func tip_probe() -> String:
	return event_tip_probe


func debug_choose(index: int) -> void:
	_on_option_pressed(index)


## 截图 / 自检钩子：点亮某个选项的悬停说明（与真实鼠标悬停走同一条代码）。
func debug_hover_option(index: int, on: bool = true) -> void:
	_on_option_hover(index, on)


## 截图钩子：返回说明气泡里第一张卡与全部词条文本（用于断言"没有复读按钮文案"）。
func debug_tip_texts() -> Dictionary:
	var out := {"card": "", "keyword": "", "desc": "", "keywords": []}
	var card_row := _tip_card_row
	if card_row != null and card_row.get_child_count() > 0:
		var holder: Node = card_row.get_child(0)
		if holder.get_child_count() > 0:
			var card: Control = holder.get_child(0) as Control
			if card != null and card.has_method("title_visual_probe"):
				out["card"] = String(card.call("title_visual_probe"))
	var names: Array = []
	if _tip_kw_rows != null:
		for box in _tip_kw_rows.get_children():
			if box.get_child_count() >= 2:
				var nm := String((box.get_child(0) as Label).text)
				names.append(nm)
				if String(out["keyword"]).is_empty():
					out["keyword"] = nm
					out["desc"] = String((box.get_child(1) as Label).text)
	out["keywords"] = names
	return out
