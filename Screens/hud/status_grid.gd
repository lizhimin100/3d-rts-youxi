extends VBoxContainer
## 职责：情报卡里的**状态网格**（BATON_E）—— 自动换行、每行最多 5 个图标。
## 属于：Screens/hud
##
## 口径：
##   · 两段：**本体（英雄）状态在前** → 一道细金线 → **单位专属（控制 / 皮相）状态在后**；
##   · 段内每行最多 `columns`（默认 5）个，超出自动换行；
##   · `status_immunity`（禁魔领域）：本体状态**整段隐藏**，连灰图标都不画（只留单位自己的控制段）；
##   · 所有徽章可悬停 → 发 `badge_hovered(rect, payload)`，由上层交给连环提示；
##   · 本脚本不认任何具体状态名：图标 / 名称 / 是否负面全来自传入的 meta。

signal badge_hovered(rect: Rect2, payload: Dictionary)
signal badge_unhovered

const BADGE_SCENE := preload("res://Screens/hud/status_badge.tscn")
const Juice := preload("res://Screens/world/art/juice_config.gd")
const StatusRail := preload("res://Screens/hud/status_rail.gd")

## 每行最多几个图标（制作人：5）。
@export var columns := 5

var _grid_hero: GridContainer
var _divider: ColorRect
var _grid_cc: GridContainer
var _hero_n := 0
var _cc_n := 0
var _immune := false


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	if _grid_hero != null:
		return
	add_theme_constant_override("separation", int(Juice.status_badge_gap() * 0.6))
	_grid_hero = _make_grid()
	add_child(_grid_hero)
	_divider = ColorRect.new()
	_divider.name = "StatusDivider"
	_divider.color = Color(0.98, 0.84, 0.46, 0.85)
	_divider.custom_minimum_size = Vector2(0, 2)
	_divider.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_divider.visible = false
	add_child(_divider)
	_grid_cc = _make_grid()
	add_child(_grid_cc)


func _make_grid() -> GridContainer:
	var g := GridContainer.new()
	g.columns = maxi(columns, 1)
	g.add_theme_constant_override("h_separation", int(Juice.status_badge_gap()))
	g.add_theme_constant_override("v_separation", int(Juice.status_badge_gap()))
	g.mouse_filter = Control.MOUSE_FILTER_IGNORE
	return g


## 重画两段。hero_rows = [{id, stacks}]；cc_rows = 桥给的 control_statuses。
## 返回画出的徽章总数（0 = 整块隐藏）。
func apply(hero_rows: Array, hero_meta: Dictionary, cc_rows: Array, immune: bool) -> int:
	if _grid_hero == null:
		_ready()
	_immune = immune
	_clear(_grid_hero)
	_clear(_grid_cc)
	_hero_n = 0
	_cc_n = 0

	# 第一段：本体状态（禁魔领域 → 整段隐藏，不画灰图标）。
	if not immune:
		for raw in hero_rows:
			var st: Dictionary = raw
			var id := String(st.get("id", st.get("status_id", "")))
			var n := int(st.get("stacks", 0))
			if id.is_empty() or n == 0:
				continue
			var m: Dictionary = hero_meta.get(id, {})
			if m.is_empty():
				continue
			# 与旧徽章栏同一口径：只画 sts 且 display_on_unit。
			if String(m.get("family", "")) != "sts" or not bool(m.get("display_on_unit", false)):
				continue
			_add_badge(_grid_hero, id, n, m.duplicate(), StatusRail.status_payload(id, n, hero_meta, 1))
			_hero_n += 1

	# 第二段：单位专属控制 / 皮相状态。
	for raw in cc_rows:
		var c: Dictionary = raw
		var key := String(c.get("key", ""))
		if key.is_empty():
			continue
		var meta := _cc_meta(c)
		var payload := _cc_payload(key, c, meta)
		_add_badge(_grid_cc, key, 1, meta, payload)
		_cc_n += 1

	_grid_hero.visible = _hero_n > 0
	_grid_cc.visible = _cc_n > 0
	_divider.visible = _hero_n > 0 and _cc_n > 0
	visible = _hero_n > 0 or _cc_n > 0
	return _hero_n + _cc_n


func _clear(grid: GridContainer) -> void:
	if grid == null:
		return
	for child in grid.get_children():
		grid.remove_child(child)
		child.queue_free()


func _add_badge(grid: GridContainer, id: String, stacks: int, meta: Dictionary, payload: Dictionary) -> void:
	var badge := BADGE_SCENE.instantiate() as Control
	badge.name = "Badge_%s" % id
	grid.add_child(badge)
	var enriched := meta.duplicate()
	enriched["id"] = id
	badge.call("apply", enriched, stacks, Juice.status_badge_px())
	badge.connect("badge_hovered", func(rect: Rect2) -> void: badge_hovered.emit(rect, payload))
	badge.connect("badge_unhovered", func() -> void: badge_unhovered.emit())


## 控制/皮相状态 → 徽章元数据（名称与图标都走数据 + I18n）。
func _cc_meta(c: Dictionary) -> Dictionary:
	var key := String(c.get("key", ""))
	var cc := String(c.get("cc_type", ""))
	var icon_key := String(c.get("icon_key", ""))
	if icon_key.is_empty():
		icon_key = "status_" + cc
	var path := "res://Content/ui/icons/%s.svg" % icon_key
	var name_key := "skill.%s.name" % key
	var name := I18n.t(name_key) if I18n.has(name_key) else (
		I18n.t("status." + cc + ".name") if I18n.has("status." + cc + ".name") else key)
	return {
		"name": name,
		"name_key": name_key,
		"icon_path": path,
		"is_debuff": cc != "untargetable",
		"family": "cc",
		"display_on_unit": true,
		"cc_type": cc,
		"remaining": float(c.get("remaining", 0.0)),
	}


func _cc_payload(key: String, c: Dictionary, meta: Dictionary) -> Dictionary:
	var cc := String(c.get("cc_type", ""))
	var desc_key := "skill.%s.desc" % key
	var desc := I18n.t(desc_key) if I18n.has(desc_key) else ""
	var rows: Array = []
	if desc.is_empty():
		rows.append({"key": "", "text": cc})
	else:
		rows.append({"key": desc_key, "text": desc})
	return {
		"source": "cc",
		"dir": 1,
		"title_key": String(meta.get("name_key", "")),
		"title": String(meta.get("name", key)),
		"subtitle": "%.1fs" % float(c.get("remaining", 0.0)),
		"l1_blocks": [{"header_key": "battle.info.cc_hard", "rows": rows, "empty_key": ""}],
		"l2_title_key": "tooltip.status.detail_title",
		"l2_cards": [],
		"l2_notes": [],
	}


func badge_count() -> int:
	return _hero_n + _cc_n


func hero_count() -> int:
	return _hero_n


func cc_count() -> int:
	return _cc_n


## 运行时读数（--check / 截图）：`hero=.. cc=.. rows=.. divider=.. immune=..`
func probe_text() -> String:
	var n := _hero_n + _cc_n
	var rows := 0
	if n > 0:
		rows = int(ceil(float(_hero_n) / float(maxi(columns, 1)))) \
			+ int(ceil(float(_cc_n) / float(maxi(columns, 1))))
	return "hero=%d cc=%d rows=%d divider=%d immune=%d cols=%d" % [
		_hero_n, _cc_n, rows, 1 if (_divider != null and _divider.visible) else 0,
		1 if _immune else 0, columns]
