extends Control
## 职责：状态徽章栏（BATON_D）——玩家**横向**贴在血条下方；敌人**竖向**贴在头像左侧。
## 属于：Screens/hud（可编辑场景 `状态徽章栏.tscn`，玩家 / 敌人共用）
##
## 口径：
##   · 只画 family=sts 且 display_on_unit=true 的状态；0 层绝不出现；
##   · 竖向时**每列最多 max_per_column 个**（默认 4）；超出的自动向**左**开第二列，
##     高度永不超过 4 格，所以绝不会向下压到下一位敌人；
##   · 徽章位置按"最右列固定"计算：列数增长只向左扩，已存在的列不跳位；
##   · 施加瞬间（新状态 / 层数上涨）触发：徽章弹入 1.6→1.0、飘字 `+愤怒`、
##     目标头像专属迸发（由 status_fx 播，参数全在 juice_config）；
##   · 悬停任何徽章 → 发 badge_hovered(rect, payload)，由上层交给连环提示引擎。

signal badge_hovered(rect: Rect2, payload: Dictionary)
signal badge_unhovered
signal status_gained(status_id: String, stacks: int)

const Juice := preload("res://Screens/world/art/juice_config.gd")
const BADGE_SCENE := preload("res://Screens/hud/status_badge.tscn")
const StatusFx := preload("res://Screens/hud/status_fx.gd")
const TooltipData := preload("res://Screens/hud/TooltipData.gd")

## true = 竖向列（敌人）；false = 横向行（玩家 / 单体）。
@export var vertical := false
## 每列上限；<=0 时读 juice_config.status_ui.badge_max_per_column。
@export var max_per_column := 0
## 徽章像素尺寸；<=0 时读 juice_config。
@export var badge_px := 0.0
## false = 只排版不播施加演出（情报卡内部用，避免在浮层里炸特效）。
@export var play_fx := true

var _items: Array[Dictionary] = []
var _badges: Array[Control] = []
var _sig := ""
var _meta: Dictionary = {}
## 迸发锚点（头像 / 徽章本身）；由宿主注入。
var _fx_anchor: Control = null


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	visible = false


func set_fx_anchor(node: Control) -> void:
	_fx_anchor = node


func _px() -> float:
	return badge_px if badge_px > 0.0 else Juice.status_badge_px()


func _per_column() -> int:
	return max_per_column if max_per_column > 0 else Juice.status_badge_max_per_column()


## rows = [{id, stacks}]；meta = id → 展示元数据。返回画出的徽章数。
func apply(rows: Array, meta: Dictionary) -> int:
	_meta = meta
	var list: Array[Dictionary] = []
	for raw in rows:
		var st: Dictionary = raw
		var id := String(st.get("id", st.get("status_id", "")))
		var n := int(st.get("stacks", 0))
		if id.is_empty() or n == 0:
			continue
		var m: Dictionary = meta.get(id, {})
		if m.is_empty():
			continue
		if String(m.get("family", "")) != "sts":
			continue
		if not bool(m.get("display_on_unit", false)):
			continue
		list.append({"id": id, "n": n})

	var sig := ""
	for it in list:
		sig += "%s:%d," % [String(it.get("id", "")), int(it.get("n", 0))]
	if sig == _sig:
		return _badges.size()
	var prev := {}
	for it in _items:
		prev[String(it.get("id", ""))] = int(it.get("n", 0))
	_items = list
	_sig = sig
	_rebuild(prev)
	return _badges.size()


func _rebuild(prev: Dictionary) -> void:
	for b in _badges:
		if is_instance_valid(b):
			b.queue_free()
	_badges.clear()
	var px := _px()
	var gap := Juice.status_badge_gap()
	var per := _per_column()
	var n := _items.size()
	if n == 0:
		custom_minimum_size = Vector2.ZERO
		size = Vector2.ZERO
		visible = false
		return

	var cols := 1 if not vertical else int(ceil(float(n) / float(maxi(per, 1))))
	var rows := n if not vertical else mini(n, maxi(per, 1))
	var width := 0.0
	var height := 0.0
	if vertical:
		width = float(cols) * px + float(maxi(cols - 1, 0)) * gap
		height = float(rows) * px + float(maxi(rows - 1, 0)) * gap
	else:
		width = float(n) * px + float(maxi(n - 1, 0)) * gap
		height = px

	for i in n:
		var it: Dictionary = _items[i]
		var id := String(it.get("id", ""))
		var stacks := int(it.get("n", 1))
		var m: Dictionary = _meta.get(id, {})
		var badge := BADGE_SCENE.instantiate() as Control
		badge.name = "Badge_%s" % id
		add_child(badge)
		var enriched := m.duplicate()
		enriched["id"] = id
		badge.call("apply", enriched, stacks, px)
		var pos := Vector2.ZERO
		if vertical:
			var c := int(i / maxi(per, 1))
			var r := int(i % maxi(per, 1))
			pos = Vector2(float(cols - 1 - c) * (px + gap), float(r) * (px + gap))
		else:
			pos = Vector2(float(i) * (px + gap), 0.0)
		badge.position = pos
		badge.connect("badge_hovered", _on_badge_hovered.bind(id, stacks))
		badge.connect("badge_unhovered", _on_badge_unhovered)
		_badges.append(badge)

		if int(prev.get(id, 0)) < stacks:
			badge.call("pop_in")
			if play_fx:
				_play_gain_fx(id, stacks, bool(m.get("is_debuff", false)), badge)

	custom_minimum_size = Vector2(width, height)
	size = Vector2(width, height)
	visible = true


## 新状态 / 层数上涨：飘字 + 六状态专属迸发（锚点由宿主给，默认自己）。
func _play_gain_fx(id: String, stacks: int, debuff: bool, badge: Control) -> void:
	var color := Juice.status_color(id, "#FFFFFF")
	_float_text("+%s" % _status_name(id), color, badge)
	status_gained.emit(id, stacks)
	if _fx_anchor == null or not is_instance_valid(_fx_anchor):
		return
	var host: Node = _fx_anchor.get_parent()
	if not (host is Control):
		host = self
	var host_rect: Rect2 = (host as Control).get_global_rect()
	var center: Vector2 = _fx_anchor.get_global_rect().get_center() - host_rect.position
	StatusFx.burst(host, id, center, debuff)


func _float_text(text: String, color: Color, badge: Control) -> void:
	var label := Label.new()
	label.text = text
	label.mouse_filter = Control.MOUSE_FILTER_IGNORE
	label.z_index = 20
	label.add_theme_font_size_override("font_size", Juice.status_float_size())
	label.add_theme_color_override("font_color", color)
	label.add_theme_color_override("font_outline_color", Color(0.05, 0.04, 0.03, 0.95))
	label.add_theme_constant_override("outline_size", Juice.status_float_outline())
	label.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	var w := maxf(float(Juice.status_float_size()) * 4.0, 80.0)
	label.size = Vector2(w, float(Juice.status_float_size()) * 1.5)
	label.position = badge.position + Vector2(badge.size.x * 0.5 - w * 0.5, -label.size.y * 0.4)
	add_child(label)
	var sec := Juice.status_float_sec()
	var tw := create_tween().set_parallel(true)
	tw.tween_property(label, "position:y", label.position.y - Juice.status_float_rise_px(), sec) \
		.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
	tw.tween_property(label, "modulate:a", 0.0, sec * 0.5).set_delay(sec * 0.5)
	tw.chain().tween_callback(label.queue_free)


func _status_name(id: String) -> String:
	var key := "status." + id + ".name"
	return I18n.t(key) if I18n.has(key) else id


func _on_badge_hovered(rect: Rect2, id: String, stacks: int) -> void:
	badge_hovered.emit(rect, status_payload(id, stacks, _meta, -1 if vertical else 1))


func _on_badge_unhovered() -> void:
	badge_unhovered.emit()


## 状态 → 连环提示 payload（徽章 / 情报卡状态行共用，唯一实现）。
static func status_payload(id: String, stacks: int, meta: Dictionary, dir: int = 1) -> Dictionary:
	var m: Dictionary = meta.get(id, {})
	var nm := String(m.get("name", ""))
	if nm.is_empty():
		nm = I18n.t("status." + id + ".name") if I18n.has("status." + id + ".name") else id
	var row := TooltipData.status_row(id, stacks, "", meta)
	var note := TooltipData.status_note(id, stacks, "", meta)
	return {
		"source": "status",
		"dir": dir,
		"title_key": "status." + id + ".name",
		"title": nm,
		"subtitle": I18n.t("tooltip.status.stacks", {"n": stacks}),
		"l1_blocks": [
			{"header_key": "tooltip.status.now", "rows": [row], "empty_key": "tooltip.focus.no_status"},
		],
		"l2_title_key": "tooltip.status.detail_title",
		"l2_cards": [],
		"l2_notes": [note],
	}


## 当前画出的徽章数（0 = 整栏隐藏）。
func badge_count() -> int:
	return _badges.size()


## 兼容旧探针命名。
func count() -> int:
	return badge_count()


## 运行时读数（--check / 截图）：`badges=.. cols=.. rows=.. vertical=.. ids=..`
func probe_text() -> String:
	var per := maxi(_per_column(), 1)
	var n := _badges.size()
	# 横向：n 列 1 行；竖向：每列 per 个，超出向左开列。
	var cols := n if not vertical else int(ceil(float(n) / float(per)))
	var rows := 1 if not vertical else mini(n, per)
	var ids: Array[String] = []
	for b in _badges:
		if is_instance_valid(b):
			ids.append(String(b.call("probe")))
	return "badges=%d cols=%d rows=%d vertical=%d ids=%s" % [
		n, cols, rows, 1 if vertical else 0, ",".join(ids)]


## 徽章矩形（截图/自检防重叠用；未布局时返回空）。
func badge_rects() -> Array[Rect2]:
	var out: Array[Rect2] = []
	for b in _badges:
		if is_instance_valid(b):
			out.append((b as Control).get_global_rect())
	return out
