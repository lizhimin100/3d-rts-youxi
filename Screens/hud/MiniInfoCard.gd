extends PanelContainer
## 职责：**翻牌式迷你情报卡**（BATON_7）。两种模式，一套场景：
##   · combat  —— 单位 / 防御塔：顶行「中文名 + 星级」、中央大图标、图标正下方血量、
##                底行左下攻击（红剑）/ 右下护甲（蓝盾）；
##   · building—— 棋盘建筑：顶行「建筑名 + 星级」、中央大图标、图标正下方居中暗金策略/光环签。
##                **绝不渲染血量 / 攻击 / 护甲**（节点可见性由 _apply_mode 唯一决定）。
## 属于：Screens/hud（样式全走 Content/ui/styles/mini_info_card_*.tres）
##
## 纪律：
##   · 文案 100% 来自 I18n（name_key / chip_key / desc_key）；本文件零写死中文；
##   · 数值只读调用方传入的字典，不查 Model、不重算星级；
##   · 尺寸 / 字号全读 juice_config.json 的 nested_tooltip 块（Juice.tt_*）；
##   · 每张卡自己就是悬停热区（管理器按 get_global_rect() 命中，不依赖 GUI 事件）。

signal card_hovered(card: Control)
signal card_unhovered(card: Control)
## BATON_D：卡内状态行 hover → 上层用「保留卡片」的方式打开连环说明。
signal status_hovered(rect: Rect2, payload: Dictionary)
signal status_unhovered

const STYLE_COMBAT := preload("res://Content/ui/styles/mini_info_card_combat.tres")
## BATON_E：状态网格（本体状态 → 金线 → 单位控制状态，每行 5 个）
const StatusGrid := preload("res://Screens/hud/status_grid.gd")
const STYLE_BUILDING := preload("res://Content/ui/styles/mini_info_card_building.tres")
const Juice := preload("res://Screens/world/art/juice_config.gd")

@onready var _name: Label = $Col/Head/Name
@onready var _count: Label = $Col/Head/Count
@onready var _star: Label = $Col/Head/Star
@onready var _art_well: PanelContainer = $Col/ArtWell
@onready var _art: TextureRect = $Col/ArtWell/Art
@onready var _hp_row: Control = $Col/HpRow
@onready var _hp: Label = $Col/HpRow/Hp
## BATON_11：人口权重（与血量并列；防御塔 / 建筑卡一律不显示）。
@onready var _pop: Control = $Col/HpRow/Pop
@onready var _pop_value: Label = $Col/HpRow/Pop/PopValue
@onready var _chip_row: Control = $Col/ChipRow
@onready var _chip: PanelContainer = $Col/ChipRow/Chip
@onready var _chip_text: Label = $Col/ChipRow/Chip/ChipText
@onready var _foot: Control = $Col/Foot
@onready var _atk: Control = $Col/Foot/Atk
@onready var _atk_value: Label = $Col/Foot/Atk/AtkValue
@onready var _armor: Control = $Col/Foot/Armor
@onready var _armor_value: Label = $Col/Foot/Armor/ArmorValue
## BATON_D：攻速（次/秒，1 位小数）与状态图标行。
@onready var _aspd: Control = $Col/Foot/Aspd
@onready var _aspd_value: Label = $Col/Foot/Aspd/AspdValue
@onready var _status_row: Control = $Col/StatusRow
@onready var _status_rail: Control = $Col/StatusRow/StatusRail

var _data: Dictionary = {}
var _mode := "combat"
var _index := -1
var _narrow := false
## BATON_E：运行期插入的状态网格（取代旧的单行徽章栏）。
var _status_grid: Control = null


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_PASS
	mouse_entered.connect(func() -> void: card_hovered.emit(self))
	mouse_exited.connect(func() -> void: card_unhovered.emit(self))
	_art.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
	_art.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
	if _status_rail != null:
		_status_rail.connect("badge_hovered", _on_status_badge_hovered)
		_status_rail.connect("badge_unhovered", _on_status_badge_unhovered)
	_build_status_grid()
	_apply_style()
	_apply_mode()


func setup(data: Dictionary, narrow: bool = false) -> void:
	_data = data
	_narrow = narrow
	_mode = String(data.get("mode", "combat"))
	_apply_style()
	_apply_text()
	_apply_mode()


## 状态网格插在 `StatusRow` 之前（也就是**数值区上方**），旧的单行徽章栏整条隐藏。
## 用运行期建节点而不是改 .tscn：徽章栏仍留给敌人列表等其它宿主复用。
func _build_status_grid() -> void:
	if _status_grid != null:
		return
	_status_grid = StatusGrid.new()
	_status_grid.name = "StatusGrid"
	# 挂在 StatusRow 里（那一行本来就排在 HpRow 之前）：旧的单行徽章栏留空不用，
	# 网格自己按"每行 5 个"换行 —— 行位顺序不变，BATON_D 的顺序断言仍然成立。
	var host: Control = _status_row if _status_row != null else ($Col as VBoxContainer)
	host.add_child(_status_grid)
	_status_grid.connect("badge_hovered", _on_status_badge_hovered)
	_status_grid.connect("badge_unhovered", _on_status_badge_unhovered)
	if _status_row != null:
		_status_row.visible = false


func _apply_style() -> void:
	var card_size := Juice.tt_card_size(_narrow)
	custom_minimum_size = card_size
	add_theme_stylebox_override("panel", STYLE_BUILDING if _mode == "building" else STYLE_COMBAT)
	_name.add_theme_font_size_override("font_size", Juice.tt_font("card_name", _narrow))
	_count.add_theme_font_size_override("font_size", Juice.tt_font("card_stat", _narrow) - 2)
	_star.add_theme_font_size_override("font_size", Juice.tt_font("card_star", _narrow))
	_chip_text.add_theme_font_size_override("font_size", Juice.tt_font("card_chip", _narrow))
	_atk_value.add_theme_font_size_override("font_size", Juice.tt_font("card_stat", _narrow))
	_armor_value.add_theme_font_size_override("font_size", Juice.tt_font("card_stat", _narrow))
	_aspd_value.add_theme_font_size_override("font_size", Juice.tt_font("card_stat", _narrow) - 1)
	_hp.add_theme_font_size_override("font_size", Juice.tt_font("card_stat", _narrow))
	_pop_value.add_theme_font_size_override("font_size", Juice.tt_font("card_stat", _narrow))
	var gap := Juice.tt_panel_gap() * 0.35
	($Col/Head as HBoxContainer).add_theme_constant_override("separation", int(gap))
	($Col/Foot as HBoxContainer).add_theme_constant_override("separation", int(gap))


func _apply_text() -> void:
	_name.text = _resolve_name()
	var star := int(_data.get("star", 0))
	_star.text = "%d★" % star if star > 0 else ""
	_star.visible = star > 0
	var count := int(_data.get("count", 0))
	_count.text = "×%d" % count
	_count.visible = count > 1
	var icon := String(_data.get("icon", ""))
	if not icon.is_empty() and ResourceLoader.exists(icon):
		_art.texture = load(icon) as Texture2D
	else:
		_art.texture = null
	var hp := int(_data.get("hp", 0))
	var hp_max := int(_data.get("hp_max", 0))
	if hp_max > 0 and hp_max != hp:
		_hp.text = "%d/%d" % [hp, hp_max]
	else:
		_hp.text = "%d" % hp
	_pop_value.text = "%d" % int(_data.get("pop", 0))
	var atk := float(_data.get("atk", 0))
	var atk_base := float(_data.get("atk_base", atk))
	var armor := float(_data.get("armor", 0))
	var armor_base := float(_data.get("armor_base", armor))
	var aspd := float(_data.get("aspd", 0))
	var aspd_base := float(_data.get("aspd_base", aspd))
	_atk_value.text = _fmt(atk)
	_atk_value.add_theme_color_override("font_color", Juice.status_stat_color(atk, atk_base))
	_armor_value.text = _fmt(armor)
	_armor_value.add_theme_color_override("font_color", Juice.status_stat_color(armor, armor_base))
	_aspd_value.text = "%.1f/s" % aspd
	_aspd_value.add_theme_color_override("font_color", Juice.status_stat_color(aspd, aspd_base))
	if _status_grid != null:
		_status_grid.call("apply",
			_data.get("statuses", []), _data.get("status_meta", {}),
			_data.get("control_statuses", []), bool(_data.get("status_immune", false)))
	var chip := _chip_text_of()
	_chip_text.text = chip
	_chip.visible = not chip.is_empty()
	_hp.tooltip_text = I18n.t("tooltip.card.hp")
	_pop_value.tooltip_text = I18n.t("tooltip.card.pop")
	_atk_value.tooltip_text = I18n.t("tooltip.card.atk")
	_armor_value.tooltip_text = I18n.t("tooltip.card.armor")
	_aspd_value.tooltip_text = I18n.t("tooltip.card.aspd")
	_name.tooltip_text = _name.text


func _resolve_name() -> String:
	var key := String(_data.get("name_key", ""))
	if not key.is_empty() and I18n.has(key):
		return I18n.tc(key, _vars())
	var literal := String(_data.get("name", ""))
	if not literal.is_empty():
		return literal
	return String(_data.get("id", ""))


func _chip_text_of() -> String:
	var key := String(_data.get("chip_key", ""))
	var vars: Dictionary = _data.get("chip_vars", {})
	if not key.is_empty() and I18n.has(key):
		return I18n.tc(key, vars)
	return String(_data.get("chip", ""))


func _vars() -> Dictionary:
	var v: Variant = _data.get("name_vars", {})
	return v if v is Dictionary else {}


## 战斗实体 vs 棋盘建筑：这里**唯一**决定血/攻/甲/人口的可见性。
func _apply_mode() -> void:
	var combat := _mode == "combat"
	_hp_row.visible = combat
	_foot.visible = combat
	_aspd.visible = combat
	var badges := int(_status_grid.call("badge_count")) if _status_grid != null else 0
	_status_row.visible = combat and badges > 0
	if _status_grid != null:
		_status_grid.visible = combat and badges > 0
	# 防御塔（pop_weight == 0）不显示"0 人口"；建筑卡同样严守无人口。
	_pop.visible = combat and int(_data.get("pop", 0)) > 0
	_chip_row.visible = not combat and not _chip_text.text.is_empty()
	_art_well.custom_minimum_size = Vector2(0, 52.0 if _narrow else 60.0)
	if not combat:
		# 建筑模式连隐藏节点里的旧数值也清掉：截图/自检扫整棵树时不会看到残留数字。
		_hp.text = ""
		_pop_value.text = ""
		_atk_value.text = ""
		_armor_value.text = ""
		_aspd_value.text = ""


## 建筑模式绝不渲染血/攻/甲：给自检/截图读的运行时读数（数可见的统计节点，不读源码）。
func visible_stat_nodes() -> int:
	var n := 0
	if _hp_row.is_visible_in_tree():
		n += 1
	if _atk.is_visible_in_tree():
		n += 1
	if _armor.is_visible_in_tree():
		n += 1
	return n


## 人口徽标是否真的显示 + 当前数值（--check 读它，避免只看节点存在）。
func pop_probe() -> String:
	return "pop=%s shown=%d" % [_pop_value.text, 1 if _pop.is_visible_in_tree() else 0]


func detail() -> Dictionary:
	var desc_key := String(_data.get("desc_key", ""))
	var desc := ""
	if not desc_key.is_empty() and I18n.has(desc_key):
		desc = I18n.tc(desc_key, _vars())
	var lines: Array = _data.get("detail_lines", [])
	return {
		"title": _name.text,
		"desc": desc,
		"lines": lines,
		"icon": String(_data.get("icon", "")),
		"star": int(_data.get("star", 0)),
	}


func set_index(i: int) -> void:
	_index = i
	name = "MiniInfoCard%d" % i


func index() -> int:
	return _index


func mode() -> String:
	return _mode


func probe_text() -> String:
	return "mode=%s stats=%d hp=%d atk=%d armor=%d aspd=%s chip=%d chip_text=%s name=%s star=%d pop=%s status=%d" % [
		_mode, visible_stat_nodes(),
		1 if _hp_row.is_visible_in_tree() else 0,
		1 if _atk.is_visible_in_tree() else 0,
		1 if _armor.is_visible_in_tree() else 0,
		_aspd_value.text,
		1 if _chip.visible else 0, _chip_text.text, _name.text, int(_data.get("star", 0)),
		_pop_value.text, int(_status_grid.call("badge_count")) if _status_grid != null else 0]


## 卡内状态徽章数（--check 读它）：本体段 + 单位控制段。
func status_count() -> int:
	return int(_status_grid.call("badge_count")) if _status_grid != null else 0


## BATON_E：状态网格读数（`hero=.. cc=.. rows=.. divider=.. immune=..`），--check / 截图读它。
func status_grid_probe() -> String:
	return String(_status_grid.call("probe_text")) if _status_grid != null else "grid=off"


## 卡内攻速读数（--check 直接比对格式化结果）。
func aspd_text() -> String:
	return _aspd_value.text


func _on_status_badge_hovered(rect: Rect2, payload: Dictionary) -> void:
	status_hovered.emit(rect, payload)


func _on_status_badge_unhovered() -> void:
	status_unhovered.emit()


func _fmt(v: Variant) -> String:
	var f := float(v)
	if absf(f - round(f)) < 0.001:
		return "%d" % int(round(f))
	return "%.1f" % f
