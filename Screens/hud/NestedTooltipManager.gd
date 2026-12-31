extends Control
## 职责：**连环可移入悬浮说明引擎**（BATON_7 的唯一实现）。
##       Level 0（触发源）→ Level 1（主说明列）→ Level 2（迷你情报卡 / 状态说明列）→ Level 3（详述浮窗）。
##       鼠标离开当前热区后开始宽限倒计时；宽限内进入任意已展开面板（含面板之间的隐形桥接带）
##       就取消倒计时、保持链路存活；离开全部热区超时才整栈淡化关闭。
## 属于：Screens/hud（挂在 CampaignHUD 的**高层信息槽**：z_index 高于棋盘/手牌/敌人/意图提示，
##       低于 DeckPileViewer 与将来的系统菜单 —— 后两者的 z_index 必须比本文件高）。
##
## 纪律：
##   · 文案 100% 来自 I18n（title_key / header_key / text_key / desc_key / name_key）；本文件零写死中文；
##   · 宽限 / 桥接 / 淡入淡出 / 安全边距 / 各层宽度 / 卡片尺寸与字号**全部**读 juice_config.json；
##   · 只做表现：不查 Model、不推规则、不改任何游戏状态；打开/关闭都不影响回合与卡牌；
##   · 版式的唯一入口是 place_for_viewport()（纯几何），自检直接对同一个函数验 0 越界。
##
## 对外：
##   open_chain(payload, anchor) / open_focus(card, detail, anchor) / close_all(immediate) / force_close()
##   set_pin / toggle_pin / is_open / pointer_in_hot / keep_alive / tick(dt)
##   probe_text / panel_rects / card_rects / l1_text / l3_text
## payload（全部 key 驱动，调用方只拼数据）：
##   { source, dir(-1/0/1), pin, tile, title_key|title, title_vars, subtitle_key|subtitle,
##     l1_blocks:[{header_key|header, text_key|text, text_vars, rows:[{name,stacks,desc,tone}], empty_key}],
##     l2_title_key|l2_title, l2_cards:[card data], l2_notes:[status data] }

const MiniCardScene := preload("res://Screens/hud/MiniInfoCard.tscn")
const StatusCardScene := preload("res://Screens/hud/StatusNoteCard.tscn")
const ChipStyle := preload("res://Content/ui/styles/mini_info_card_chip.tres")
const Juice := preload("res://Screens/world/art/juice_config.gd")

@onready var _l1: PanelContainer = $Level1
@onready var _l1_body: VBoxContainer = $Level1/L1Body
@onready var _l2: PanelContainer = $Level2
@onready var _l2_col: VBoxContainer = $Level2/L2Col
@onready var _l2_title: Label = $Level2/L2Col/L2Title
@onready var _l2_grid: GridContainer = $Level2/L2Col/L2Grid
@onready var _l3: PanelContainer = $Level3
@onready var _l3_col: VBoxContainer = $Level3/L3Col
@onready var _l3_title: Label = $Level3/L3Col/L3Title
@onready var _l3_desc: Label = $Level3/L3Col/L3Desc
@onready var _l3_stats: VBoxContainer = $Level3/L3Col/L3Stats
@onready var _focus: PanelContainer = $Focus
@onready var _focus_row: HBoxContainer = $Focus/FocusRow
@onready var _focus_slot: Control = $Focus/FocusRow/FocusCardSlot
@onready var _focus_col: VBoxContainer = $Focus/FocusRow/FocusCol
@onready var _focus_title: Label = $Focus/FocusRow/FocusCol/FocusTitle
@onready var _focus_desc: Label = $Focus/FocusRow/FocusCol/FocusDesc
@onready var _focus_stats: VBoxContainer = $Focus/FocusRow/FocusCol/FocusStats

var _open := false
var _mode := "chain"
var _source := ""
var _sig := 0
var _anchor := Rect2()
var _dir := 0
var _placed_dir := -1
var _pin := false
var _mouse := Vector2(-10000.0, -10000.0)
var _grace_left := 0.0
var _narrow := false
var _tags: Array[Label] = []
var _active_tag := -1
var _cards: Array[Control] = []
var _l3_index := -1
var _l3_rect := Rect2()
var _l3_bridge := Rect2()
var _payload: Dictionary = {}
var _opens := 0
var _closed_serial := 0
var _l3_serial := 0
var _close_tween: Tween = null
var _fade_tweens: Dictionary = {}
var _char_cache: Dictionary = {}


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	_l1.mouse_filter = Control.MOUSE_FILTER_STOP
	_l2.mouse_filter = Control.MOUSE_FILTER_STOP
	_l3.mouse_filter = Control.MOUSE_FILTER_STOP
	_focus.mouse_filter = Control.MOUSE_FILTER_STOP
	_hide_all()
	set_process(false)


func _input(event: InputEvent) -> void:
	if event is InputEventMouseMotion:
		_mouse = (event as InputEventMouseMotion).position
		if _open and not _pin and not _in_hot(_mouse):
			force_close()
	elif event is InputEventMouseButton:
		_mouse = (event as InputEventMouseButton).position
		if event.pressed and event.button_index == MOUSE_BUTTON_LEFT and not _pin:
			force_close()


func _process(delta: float) -> void:
	tick(delta)


# ===========================================================================
# 打开 / 关闭
# ===========================================================================
func open_chain(payload: Dictionary, anchor: Rect2) -> void:
	_refresh_viewport()
	var sig := payload.hash()
	if _open and _mode == "chain" and _sig == sig:
		# 同一份内容重复请求（棋盘每帧 hover）：不重建、不闪切。
		# 只有锚点真的移动了（相机推拉 > 2px）才重新摆位。
		var moved := absf(_anchor.position.x - anchor.position.x) > 2.0 \
			or absf(_anchor.position.y - anchor.position.y) > 2.0
		_anchor = anchor
		if moved:
			_place_chain()
			_reposition_l3()
		keep_alive()
		return
	_cancel_close()
	_hide_level3(true)
	_clear_chain_nodes()
	_payload = payload
	_source = String(payload.get("source", ""))
	_dir = int(payload.get("dir", 0))
	_pin = bool(payload.get("pin", false))
	_anchor = anchor
	_sig = sig
	_mode = "chain"
	_focus.visible = false
	_rebuild_l1()
	_rebuild_l2()
	_rebuild_l3_empty()
	_place_chain()
	_open = true
	_opens += 1
	_grace_left = Juice.tt_grace()
	set_process(true)
	_show_panel(_l1)
	if _l2.visible:
		_show_panel(_l2)


func open_focus(card: Dictionary, detail: Dictionary, anchor: Rect2) -> void:
	if _open:
		close_all(true)
	_cancel_close()
	_refresh_viewport()
	_mode = "focus"
	_source = "battle"
	_payload = {}
	_anchor = anchor
	_dir = 0
	_pin = false
	_clear_focus()
	_clear_chain_nodes()
	_l1.visible = false
	_l2.visible = false
	_l3.visible = false
	var node := MiniCardScene.instantiate() as Control
	_focus_slot.add_child(node)
	node.call("setup", card, _narrow)
	# BATON_D：卡内状态行 hover → 保留卡片的连环说明（不关聚焦卡）。
	if node.has_signal("status_hovered"):
		node.connect("status_hovered", _on_focus_status_hovered)
	if node.has_signal("status_unhovered"):
		node.connect("status_unhovered", _on_focus_status_unhovered)
	node.set("size", Juice.tt_card_size(_narrow))
	_focus_slot.custom_minimum_size = Juice.tt_card_size(_narrow)
	var dw := Juice.tt_focus_detail_width()
	_focus_col.custom_minimum_size.x = dw
	_focus_title.text = _resolve(detail, "title_key", "title")
	_focus_title.add_theme_font_size_override("font_size", Juice.tt_font("l3_title", _narrow))
	var desc := _resolve(detail, "desc_key", "desc", detail.get("desc_vars", {}))
	_focus_desc.text = _wrap(desc, dw, "TooltipBody", "l3_body")
	_focus_desc.add_theme_font_size_override("font_size", Juice.tt_font("l3_body", _narrow))
	_focus_desc.add_theme_constant_override("line_spacing", Juice.tt_line_spacing())
	_fill_detail_lines(_focus_stats, detail.get("lines", []), dw)
	var need := _focus.get_combined_minimum_size()
	_focus.size = need
	_focus.position = _place_beside(_focus.size, _anchor, _anchor, 0)
	_open = true
	_opens += 1
	_grace_left = Juice.tt_grace()
	set_process(true)
	_show_panel(_focus)


# ===========================================================================
# BATON_D：聚焦卡 + 状态说明（focus_chain）
#   卡片不消失，状态的一级/二级说明贴在卡片旁边；指针回到卡片本体只收起说明。
# ===========================================================================
func open_status_beside(payload: Dictionary, anchor: Rect2) -> void:
	if not _open or _mode != "focus":
		open_chain(payload, anchor)
		return
	_refresh_viewport()
	_cancel_close()
	_hide_level3(true)
	_clear_chain_nodes()
	_payload = payload
	_source = "status"
	_sig = payload.hash()
	_dir = 0
	_anchor = anchor
	_mode = "focus_chain"
	_rebuild_l1()
	_rebuild_l2()
	_rebuild_l3_empty()
	_place_focus_chain()
	_open = true
	_opens += 1
	_grace_left = Juice.tt_grace()
	set_process(true)
	_show_panel(_l1)
	if _l2.visible:
		_show_panel(_l2)


## 说明面板贴着聚焦卡：优先放左边，放不下换右边；二级再往外排一层。
func _place_focus_chain() -> void:
	var vp := _viewport()
	var m := Juice.tt_safe_margin()
	var gap := Juice.tt_panel_gap()
	var fr := _focus.get_global_rect()
	var l1_size := _l1.size
	var x := fr.position.x - gap - l1_size.x
	if x < m:
		x = fr.end.x + gap
	x = clampf(x, m, maxf(m, vp.x - m - l1_size.x))
	var y := clampf(fr.position.y, m, maxf(m, vp.y - m - l1_size.y))
	_l1.position = Vector2(x, y)
	if not _l2.visible:
		return
	var l2_size := _l2.size
	var l2_x := x - gap - l2_size.x if x < fr.position.x else x + l1_size.x + gap
	l2_x = clampf(l2_x, m, maxf(m, vp.x - m - l2_size.x))
	var l2_y := clampf(y, m, maxf(m, vp.y - m - l2_size.y))
	_l2.position = Vector2(l2_x, l2_y)


func _on_focus_status_hovered(rect: Rect2, payload: Dictionary) -> void:
	open_status_beside(payload, rect)


func _on_focus_status_unhovered() -> void:
	# 关闭交给 tick 的宽限：指针还在卡片上就保留卡片，只收说明。
	pass


## 收掉说明、保留聚焦卡（指针回到卡片本体）。
func _back_to_focus() -> void:
	_hide_level3(true)
	_clear_chain_nodes()
	_l1.visible = false
	_mode = "focus"
	_grace_left = Juice.tt_grace()


func close_all(immediate: bool = false) -> void:
	if not _open and not _visible_any():
		return
	_open = false
	_l3_index = -1
	_l3_rect = Rect2()
	_l3_bridge = Rect2()
	set_process(false)
	_cancel_close()
	if immediate:
		_hide_all()
		return
	_closed_serial += 1
	var serial := _closed_serial
	var tw := create_tween()
	tw.set_parallel(true)
	for n in [_l1, _l2, _l3, _focus]:
		if n.visible:
			tw.tween_property(n, "modulate:a", 0.0, Juice.tt_fade_out())
	tw.chain().tween_callback(func() -> void:
		if serial == _closed_serial:
			_hide_all())
	_close_tween = tw


## 强交互瞬间让路：拖牌 / 开牌堆弹窗 / 切阶段 —— **零延迟**清空并关闭整栈。
func force_close() -> void:
	close_all(true)


func set_pin(on: bool) -> void:
	_pin = on
	if _pin:
		keep_alive()


func toggle_pin() -> void:
	set_pin(not _pin)


func is_open() -> bool:
	return _open


func current_source() -> String:
	return _source


func current_mode() -> String:
	return _mode


## 当前指针（屏幕坐标）。3D 悬停源若被 Control 吃掉 unhandled_input，就读这一份。
func mouse_position() -> Vector2:
	return _mouse


## 指针是不是压在"这一栈自己"的热区里（含桥接带）。
## 3D 棋盘/战斗单位的每帧拾取用它避让：鼠标在说明面板上时不要重新 picking。
func pointer_in_hot() -> bool:
	return _open and _in_hot(_mouse)


## 触发源仍然被指着时续命（棋盘每帧调；避免"格子边缘略微出框"导致误关）。
func keep_alive() -> void:
	if _open:
		_grace_left = Juice.tt_grace()


# ===========================================================================
# 每帧：宽限 / 桥接 / Level 3
# ===========================================================================
func tick(delta: float) -> void:
	if not _open:
		return
	var p := _mouse
	if _pin:
		_grace_left = Juice.tt_grace()
		_sync_level3(p)
		return
	# BATON_D：聚焦卡 + 状态说明 —— 说明面板吃掉宽限；回到卡片本体只收说明。
	if _mode == "focus_chain":
		var on_chain := (_l1.visible and _l1.get_global_rect().has_point(p)) \
			or (_l2.visible and _l2.get_global_rect().has_point(p)) \
			or (_l3.visible and _l3.get_global_rect().has_point(p)) \
			or _l3_bridge.has_point(p)
		if on_chain:
			_grace_left = Juice.tt_grace()
			_sync_level3(p)
			return
		_grace_left -= maxf(delta, 0.0)
		if _grace_left > 0.0:
			return
		if _focus.visible and _focus.get_global_rect().has_point(p):
			_back_to_focus()
		else:
			close_all(false)
		return
	if _in_hot(p):
		_grace_left = Juice.tt_grace()
		_sync_level3(p)
		return
	_maybe_close_level3(p)
	_grace_left -= maxf(delta, 0.0)
	if _grace_left <= 0.0:
		close_all(false)


## Level 3：进入任意迷你卡/状态卡 → 打开它的详述；移回 Level 1 → 平滑收起；进入 L3 本身保持。
func _sync_level3(p: Vector2) -> void:
	if not _tags.is_empty():
		_sync_tag(p)
		return
	if _l3.visible and (_l3.get_global_rect().has_point(p) or _l3_bridge.has_point(p)):
		return
	var idx := _card_at(p)
	if idx >= 0:
		if idx != _l3_index:
			_open_level3(idx)
		return
	_maybe_close_level3(p)


func _maybe_close_level3(p: Vector2) -> void:
	if _l3_index < 0:
		return
	if _l3.visible and (_l3.get_global_rect().has_point(p) or _l3_bridge.has_point(p)):
		return
	_hide_level3(false)


# ===========================================================================
# 内容：Level 1（标题 + 分段说明 + 状态徽章行）
# ===========================================================================
func _rebuild_l1() -> void:
	var w := Juice.tt_l1_width(_narrow)
	var pad := _pad_of(_l1)
	var content_w := maxf(w - pad.x, 80.0)
	_l1_body.add_theme_constant_override("separation", Juice.tt_line_spacing())
	var title := _resolve(_payload, "title_key", "title", _payload.get("title_vars", {}))
	if not title.is_empty():
		_l1_body.add_child(_mk_label(title, "TooltipTitle", "l1_title", content_w))
	if _payload.has("tags"):
		var summary := _mk_label(String(_payload.get("summary", "")), "TooltipBody", "l1_body", content_w)
		summary.max_lines_visible = 2
		_l1_body.add_child(summary)
		var flow := HFlowContainer.new()
		flow.custom_minimum_size.x = content_w
		flow.add_theme_constant_override("h_separation", 10)
		flow.add_theme_constant_override("v_separation", 4)
		flow.mouse_filter = MOUSE_FILTER_IGNORE
		_l1_body.add_child(flow)
		for tag in _payload.tags:
			var chip := _mk_label("[%s]" % tag.title, "TooltipSection", "l1_section", 0)
			chip.name = "Keyword%d" % _tags.size()
			chip.add_theme_color_override("font_color", Color(tag.get("color", "D9B55C")))
			_tags.append(chip)
			flow.add_child(chip)
	var sub := _resolve(_payload, "subtitle_key", "subtitle", _payload.get("title_vars", {}))
	if not sub.is_empty():
		_l1_body.add_child(_mk_label(sub, "TooltipNote", "l1_note", content_w))
	for block in _payload.get("l1_blocks", []):
		var b: Dictionary = block
		if _l1_body.get_child_count() > 0:
			var sp := Control.new()
			sp.custom_minimum_size = Vector2(content_w, 2)
			sp.mouse_filter = Control.MOUSE_FILTER_IGNORE
			_l1_body.add_child(sp)
		var header := _resolve(b, "header_key", "header")
		if not header.is_empty():
			_l1_body.add_child(_mk_label(header, "TooltipSection", "l1_section", content_w))
		var body := _resolve(b, "text_key", "text", b.get("text_vars", {}))
		if not body.is_empty():
			_l1_body.add_child(_mk_label(body, "TooltipBody", "l1_body", content_w))
		if b.has("rows"):
			var rows: Array = b.get("rows", [])
			if rows.is_empty():
				var empty := _resolve(b, "empty_key", "empty")
				if not empty.is_empty():
					_l1_body.add_child(_mk_label(empty, "TooltipNote", "l1_note", content_w))
			for row in rows:
				_l1_body.add_child(_mk_row(row as Dictionary, content_w))
		# BATON_H1：分段小注解（意图"即将施加"的那条必须明确写清"执行后才生效"）。
		var note := String(b.get("note", ""))
		if not note.is_empty():
			_l1_body.add_child(_mk_label(note, "TooltipNote", "l1_note", content_w))
	_l1.custom_minimum_size = Vector2(w, 0)
	_l1.size = Vector2(w, 1)
	var min_x := _l1_body.get_combined_minimum_size().x
	if min_x > content_w:
		w = minf(min_x + pad.x, _viewport().x - Juice.tt_safe_margin() * 2.0)
	_l1.custom_minimum_size = Vector2(w, 0)
	_l1.size = Vector2(w, maxf(_l1.get_combined_minimum_size().y, pad.y + 24.0))


func _mk_row(row: Dictionary, width: float) -> Control:
	var box := VBoxContainer.new()
	box.mouse_filter = Control.MOUSE_FILTER_IGNORE
	box.add_theme_constant_override("separation", 1)
	var line := HBoxContainer.new()
	line.mouse_filter = Control.MOUSE_FILTER_IGNORE
	var chip := PanelContainer.new()
	chip.mouse_filter = Control.MOUSE_FILTER_IGNORE
	chip.add_theme_stylebox_override("panel", ChipStyle)
	var cl := Label.new()
	cl.mouse_filter = Control.MOUSE_FILTER_IGNORE
	var name := String(row.get("name", ""))
	var stacks := int(row.get("stacks", 0))
	cl.text = "%s ×%d" % [name, stacks] if stacks > 1 else name
	var tone := String(row.get("tone", ""))
	cl.theme_type_variation = &"BuffText" if tone == "buff" else (&"DebuffText" if tone == "debuff" else &"TooltipChip")
	cl.add_theme_font_size_override("font_size", Juice.tt_font("l1_note", _narrow))
	chip.add_child(cl)
	line.add_child(chip)
	var sp := Control.new()
	sp.mouse_filter = Control.MOUSE_FILTER_IGNORE
	sp.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	line.add_child(sp)
	box.add_child(line)
	var desc := String(row.get("desc", ""))
	if not desc.is_empty():
		box.add_child(_mk_label(desc, "TooltipNote", "l1_note", width))
	return box


# ===========================================================================
# 内容：Level 2（迷你情报卡 + 状态说明卡）
# ===========================================================================
# 只构造指针命中的词条。沿用两面板之间的通行区，避免跨缝闪退。
func _sync_tag(p: Vector2) -> void:
	for i in _tags.size():
		if not _tags[i].get_global_rect().has_point(p):
			continue
		if _active_tag == i:
			return
		_active_tag = i
		var tag: Dictionary = _payload.tags[i]
		_purge(_l2_grid)
		var width := Juice.tt_l3_width(_narrow) - _pad_of(_l2).x
		_l2_title.text = String(tag.title)
		_l2_title.visible = true
		_l2_grid.add_child(_mk_label(String(tag.desc), "TooltipBody", "l3_body", width))
		_l2.visible = true
		_l2.custom_minimum_size = Vector2.ZERO
		_l2.reset_size()
		# 展开时主面板不能再居中，否则标签会从鼠标下方移走。
		_place_secondary(_l1.position, _l1.size, _placed_dir)
		return
	if _l2.visible and _l2.get_global_rect().has_point(p):
		return
	_active_tag = -1
	_l2.visible = false


func _rebuild_l2() -> void:
	_l2.visible = false
	var cards: Array = _payload.get("l2_cards", [])
	var notes: Array = _payload.get("l2_notes", [])
	var total := cards.size() + notes.size()
	if total <= 0:
		return
	var title := _resolve(_payload, "l2_title_key", "l2_title")
	_l2_title.text = _wrap(title, 300.0, "TooltipSection", "l2_title")
	_l2_title.visible = not title.is_empty()
	_l2_title.add_theme_font_size_override("font_size", Juice.tt_font("l2_title", _narrow))
	_l2_col.add_theme_constant_override("separation", Juice.tt_line_spacing())
	var card_size := Juice.tt_card_size(_narrow)
	var gap := Juice.tt_card_gap()
	var max_w := Juice.tt_l2_max_width(_narrow)
	var pad := _pad_of(_l2)
	var max_cards := Juice.tt_max_cards()
	var shown: Array = []
	for c in cards:
		if shown.size() >= max_cards:
			break
		shown.append({"kind": "card", "data": c})
	for s in notes:
		if shown.size() >= max_cards:
			break
		shown.append({"kind": "note", "data": s})
	var avail_h := _viewport().y - Juice.tt_safe_margin() * 2.0 - 96.0
	var cols := 1
	if shown.size() > 1 and float(shown.size()) * (card_size.y + gap) > avail_h:
		cols = Juice.tt_card_cols_max()
	var need_w := _grid_width(cols, card_size.x, gap) + pad.x
	while cols > 1 and need_w > max_w:
		cols -= 1
		need_w = _grid_width(cols, card_size.x, gap) + pad.x
	_l2_grid.columns = cols
	_l2_grid.add_theme_constant_override("h_separation", int(gap))
	_l2_grid.add_theme_constant_override("v_separation", int(gap))
	var idx := 0
	for item in shown:
		var row: Dictionary = item
		var data: Dictionary = row.get("data", {})
		var node: Control
		if String(row.get("kind", "")) == "note":
			node = StatusCardScene.instantiate() as Control
		else:
			node = MiniCardScene.instantiate() as Control
		_l2_grid.add_child(node)
		node.call("set_index", idx)
		node.call("setup", data, _narrow)
		_cards.append(node)
		idx += 1
	_l2.custom_minimum_size = Vector2(need_w, 0)
	_l2.size = Vector2(need_w, 1)
	var min_x := _l2.get_combined_minimum_size().x
	var w := maxf(need_w, minf(min_x, _viewport().x - Juice.tt_safe_margin() * 2.0))
	_l2.custom_minimum_size = Vector2(w, 0)
	_l2.size = Vector2(w, _l2.get_combined_minimum_size().y)
	_l2.visible = true


func _grid_width(cols: int, card_w: float, gap: float) -> float:
	return float(cols) * card_w + float(maxi(cols - 1, 0)) * gap


# ===========================================================================
# 内容：Level 3（任意卡片的详述）
# ===========================================================================
func _rebuild_l3_empty() -> void:
	_l3.visible = false
	_l3_index = -1
	_l3_rect = Rect2()
	_l3_bridge = Rect2()


func _open_level3(idx: int) -> void:
	if idx < 0 or idx >= _cards.size():
		return
	var card := _cards[idx]
	var detail: Dictionary = card.call("detail")
	var w := Juice.tt_l3_width(_narrow)
	var pad := _pad_of(_l3)
	var content_w := maxf(w - pad.x, 80.0)
	_l3_title.text = _wrap(String(detail.get("title", "")), content_w, "TooltipTitle", "l3_title")
	_l3_title.add_theme_font_size_override("font_size", Juice.tt_font("l3_title", _narrow))
	var desc := String(detail.get("desc", ""))
	_l3_desc.text = _wrap(desc, content_w, "TooltipBody", "l3_body")
	_l3_desc.add_theme_font_size_override("font_size", Juice.tt_font("l3_body", _narrow))
	_l3_desc.add_theme_constant_override("line_spacing", Juice.tt_line_spacing())
	_l3_desc.visible = not desc.is_empty()
	_fill_detail_lines(_l3_stats, detail.get("lines", []), content_w)
	_l3.custom_minimum_size = Vector2(w, 0)
	_l3.size = Vector2(w, 1)
	var min_x := _l3.get_combined_minimum_size().x
	_l3.custom_minimum_size = Vector2(maxf(w, minf(min_x, _viewport().x - Juice.tt_safe_margin() * 2.0)), 0)
	_l3.size = Vector2(_l3.custom_minimum_size.x, _l3.get_combined_minimum_size().y)
	_place_level3(card)
	_l3_index = idx
	_l3_serial += 1
	_show_panel(_l3)


func _reposition_l3() -> void:
	if _l3_index >= 0 and _l3_index < _cards.size() and _l3.visible:
		_place_level3(_cards[_l3_index])


func _place_level3(card: Control) -> void:
	var vp := _viewport()
	var m := Juice.tt_safe_margin()
	var gap := Juice.tt_panel_gap()
	var l2_rect := _l2.get_global_rect()
	var card_rect := card.get_global_rect()
	var size := _l3.size
	var x := l2_rect.position.x - gap - size.x if _placed_dir < 0 else l2_rect.end.x + gap
	var y := clampf(card_rect.get_center().y - size.y * 0.5, m, maxf(m, vp.y - m - size.y))
	var r := Rect2(Vector2(x, y), size)
	if not _fits(r, vp, m):
		var alt_x := l2_rect.end.x + gap if _placed_dir < 0 else l2_rect.position.x - gap - size.x
		var alt := Rect2(Vector2(alt_x, y), size)
		if _fits(alt, vp, m):
			x = alt_x
		else:
			x = clampf(x, m, maxf(m, vp.x - m - size.x))
			y = clampf(y, m, maxf(m, vp.y - m - size.y))
	_l3.position = Vector2(x, y)
	_l3_rect = _l3.get_global_rect()
	_l3_bridge = l2_rect.merge(_l3_rect).grow(Juice.tt_bridge_px())


func _fill_detail_lines(box: VBoxContainer, lines: Array, width: float) -> void:
	_purge(box)
	for line in lines:
		box.add_child(_mk_label(String(line), "TooltipNote", "l3_body", width))


func _hide_level3(immediate: bool) -> void:
	_l3_serial += 1
	var serial := _l3_serial
	_l3_index = -1
	_l3_rect = Rect2()
	_l3_bridge = Rect2()
	if immediate or not _l3.visible:
		_l3.visible = false
		_l3.modulate.a = 1.0
		return
	var tw := create_tween()
	tw.tween_property(_l3, "modulate:a", 0.0, Juice.tt_fade_out())
	tw.tween_callback(func() -> void:
		if serial == _l3_serial:
			_l3.visible = false
			_l3.modulate.a = 1.0)


# ===========================================================================
# 版式（纯几何，唯一入口）
# ===========================================================================
func _place_chain() -> void:
	var vp := _viewport()
	var m := Juice.tt_safe_margin()
	var gap := Juice.tt_panel_gap()
	var dir := _dir
	if dir == 0:
		dir = 1 if _anchor.get_center().x < vp.x * 0.5 else -1
	var l1_size := _l1.size
	# 先用两层总宽选边；两侧都不足时分居锚点左右。
	if _l2.visible and _tags.is_empty():
		var need := l1_size.x + _l2.size.x + gap * 2.0
		var left := _anchor.position.x - m
		var right := vp.x - m - _anchor.end.x
		if maxf(left, right) >= need:
			dir = -1 if left >= right else 1
	var l1_pos := Vector2.ZERO
	var got := false
	for d in [dir, -dir]:
		var x := _anchor.position.x - gap - l1_size.x if d < 0 else _anchor.end.x + gap
		var y := clampf(_anchor.get_center().y - l1_size.y * 0.5, m, maxf(m, vp.y - m - l1_size.y))
		if _fits(Rect2(Vector2(x, y), l1_size), vp, m):
			l1_pos = Vector2(x, y)
			dir = d
			got = true
			break
	if not got:
		l1_pos.x = clampf(_anchor.position.x - gap - l1_size.x, m, maxf(m, vp.x - m - l1_size.x))
		l1_pos.y = clampf(_anchor.get_center().y - l1_size.y * 0.5, m, maxf(m, vp.y - m - l1_size.y))
	if _source == "card" and _anchor.position.y > l1_size.y + gap + m:
		l1_pos.x = clampf(_anchor.get_center().x - l1_size.x * 0.5, m, vp.x - m - l1_size.x)
		l1_pos.y = _anchor.position.y - gap - l1_size.y
	_placed_dir = dir
	_l1.position = l1_pos
	if not _l2.visible:
		return
	_place_secondary(l1_pos, l1_size, dir)


func _place_secondary(l1_pos: Vector2, l1_size: Vector2, dir: int) -> void:
	var vp := _viewport()
	var m := Juice.tt_safe_margin()
	var gap := Juice.tt_panel_gap()
	var l2_size := _l2.size
	var l2_x := l1_pos.x - gap - l2_size.x if dir < 0 else l1_pos.x + l1_size.x + gap
	var l2_y := clampf(l1_pos.y, m, maxf(m, vp.y - m - l2_size.y))
	if not _fits(Rect2(Vector2(l2_x, l2_y), l2_size), vp, m):
		if l2_x < m or l2_x + l2_size.x > vp.x - m:
			l2_x = _anchor.end.x + gap if dir < 0 else _anchor.position.x - gap - l2_size.x
		l2_x = clampf(l2_x, m, maxf(m, vp.x - m - l2_size.x))
		l2_y = clampf(l2_y, m, maxf(m, vp.y - m - l2_size.y))
	_l2.position = Vector2(l2_x, l2_y)


## 单个面板贴边（战斗单体聚焦 / 兜底用）。
func _place_beside(size: Vector2, anchor: Rect2, _keep: Rect2, _unused: int) -> Vector2:
	var vp := _viewport()
	var m := Juice.tt_safe_margin()
	var gap := Juice.tt_panel_gap()
	var dir := 1 if anchor.get_center().x < vp.x * 0.5 else -1
	var y := clampf(anchor.get_center().y - size.y * 0.5, m, maxf(m, vp.y - m - size.y))
	for d in [dir, -dir]:
		var x := anchor.position.x - gap - size.x if d < 0 else anchor.end.x + gap
		if _fits(Rect2(Vector2(x, y), size), vp, m):
			return Vector2(x, y)
	var x2 := clampf(anchor.position.x - gap - size.x, m, maxf(m, vp.x - m - size.x))
	return Vector2(x2, y)


func _fits(r: Rect2, vp: Vector2, m: float) -> bool:
	return r.position.x >= m - 0.01 and r.position.y >= m - 0.01 \
		and r.end.x <= vp.x - m + 0.01 and r.end.y <= vp.y - m + 0.01


# ===========================================================================
# 热区
# ===========================================================================
func _hot_rects() -> Array[Rect2]:
	var out: Array[Rect2] = []
	var bridge := Juice.tt_bridge_px()
	if _anchor.size.x > 0.0:
		out.append(_anchor)
	if _mode == "focus":
		if _focus.visible:
			out.append(_focus.get_global_rect())
			out.append(_anchor.merge(_focus.get_global_rect()).grow(bridge))
		return out
	if _mode == "focus_chain":
		# 卡片本身也是热区：指针回到卡上时不能把卡一起关掉。
		if _focus.visible:
			out.append(_focus.get_global_rect())
		if _l1.visible:
			out.append(_l1.get_global_rect())
		if _l2.visible:
			out.append(_l2.get_global_rect())
		if _l3.visible:
			out.append(_l3.get_global_rect())
		return out
	if _l1.visible:
		out.append(_l1.get_global_rect())
		out.append(_anchor.merge(_l1.get_global_rect()).grow(bridge))
	if _l2.visible:
		out.append(_l2.get_global_rect())
		if _l1.visible:
			out.append(_l1.get_global_rect().merge(_l2.get_global_rect()).grow(bridge))
	if _l3.visible:
		out.append(_l3.get_global_rect())
		out.append(_l3_bridge)
	return out


func _in_hot(p: Vector2) -> bool:
	for r in _hot_rects():
		if r.has_point(p):
			return true
	return false


func _card_at(p: Vector2) -> int:
	for i in range(_cards.size() - 1, -1, -1):
		var c := _cards[i]
		if c.is_visible_in_tree() and c.get_global_rect().has_point(p):
			return i
	return -1


# ===========================================================================
# 文本 / 测量
# ===========================================================================
func _refresh_viewport() -> void:
	_narrow = Juice.tt_is_narrow(_viewport().x)


func _viewport() -> Vector2:
	var v := get_viewport_rect().size
	if v.x < 2.0 or v.y < 2.0:
		v = Vector2(1920, 1080)
	return v


func _pad_of(panel: Control) -> Vector2:
	var sb := panel.get_theme_stylebox("panel")
	if sb == null:
		return Vector2(0, 0)
	return Vector2(sb.get_margin(SIDE_LEFT) + sb.get_margin(SIDE_RIGHT),
		sb.get_margin(SIDE_TOP) + sb.get_margin(SIDE_BOTTOM))


func _mk_label(text: String, variation: String, role: String, width: float) -> Label:
	var lb := Label.new()
	lb.autowrap_mode = TextServer.AUTOWRAP_OFF
	lb.mouse_filter = Control.MOUSE_FILTER_IGNORE
	lb.theme_type_variation = variation
	lb.text = _wrap(text, width, variation, role)
	lb.add_theme_font_size_override("font_size", Juice.tt_font(role, _narrow))
	lb.add_theme_constant_override("line_spacing", Juice.tt_line_spacing())
	lb.custom_minimum_size.x = width
	return lb


## 手工折行：中英混排按字符宽度累计，ASCII 单词尽量不拆；结果写死换行，Label 不再自动绕排，
## 这样面板高度在**同一帧**就能算准（不用等两帧、自检也能同步验 0 越界）。
func _wrap(text: String, width: float, variation: String, role: String) -> String:
	if text.is_empty() or width <= 4.0:
		return text
	var font := get_theme_font("font", variation)
	if font == null:
		font = get_theme_default_font()
	if font == null:
		return text
	var fs := Juice.tt_font(role, _narrow)
	var out: Array[String] = []
	for para in text.split("\n"):
		var cur := ""
		var cur_w := 0.0
		for i in para.length():
			var ch := para[i]
			var cw := _char_w(font, ch, fs)
			if cur_w + cw > width and not cur.is_empty():
				# 中文禁则：句末标点不另起一行（宁可这一行稍微超一点宽）
				if _no_break_start(ch):
					cur += ch
					cur_w += cw
					continue
				var sp := cur.rfind(" ")
				if sp > 0 and _is_word_char(ch) and not _is_cjk(ch):
					out.append(cur.substr(0, sp))
					cur = cur.substr(sp + 1) + ch
					cur_w = _line_w(font, cur, fs)
				else:
					out.append(cur)
					cur = ch
					cur_w = cw
			else:
				cur += ch
				cur_w += cw
		out.append(cur)
	return "\n".join(out)


func _char_w(font: Font, ch: String, fs: int) -> float:
	var key := "%d:%s" % [fs, ch]
	if _char_cache.has(key):
		return float(_char_cache[key])
	var w := font.get_string_size(ch, HORIZONTAL_ALIGNMENT_LEFT, -1, fs).x
	_char_cache[key] = w
	return w


func _line_w(font: Font, text: String, fs: int) -> float:
	return font.get_string_size(text, HORIZONTAL_ALIGNMENT_LEFT, -1, fs).x


func _is_word_char(ch: String) -> bool:
	if ch.is_empty():
		return false
	var c := ch.unicode_at(0)
	return (c >= 48 and c <= 57) or (c >= 65 and c <= 90) or (c >= 97 and c <= 122)


func _is_cjk(ch: String) -> bool:
	if ch.is_empty():
		return false
	var c := ch.unicode_at(0)
	return c >= 0x4E00 and c <= 0x9FFF


## 不能出现在行首的中文标点（句读 / 收尾括号 / 引号）。
func _no_break_start(ch: String) -> bool:
	return ch in ["，", "。", "、", "；", "：", "！", "？", "）", "》", "」", "』", "”", "’", "…"]


## key 优先、字面量兜底；key 还支持 vars 模板替换。
func _resolve(data: Dictionary, key_field: String, literal_field: String, vars: Variant = {}) -> String:
	var key := String(data.get(key_field, ""))
	if not key.is_empty() and I18n.has(key):
		return I18n.tc(key, vars if vars is Dictionary else {})
	return String(data.get(literal_field, ""))


# ===========================================================================
# 淡入 / 隐藏
# ===========================================================================
func _show_panel(node: Control) -> void:
	node.visible = true
	node.modulate.a = 0.0
	if _fade_tweens.has(node):
		var old: Tween = _fade_tweens[node]
		if old != null and old.is_valid():
			old.kill()
	var tw := create_tween()
	tw.tween_property(node, "modulate:a", 1.0, Juice.tt_fade_in())
	_fade_tweens[node] = tw


func _cancel_close() -> void:
	_closed_serial += 1
	if _close_tween != null and _close_tween.is_valid():
		_close_tween.kill()
	_close_tween = null
	for n in [_l1, _l2, _l3, _focus]:
		n.modulate.a = 1.0


func _visible_any() -> bool:
	return _l1.visible or _l2.visible or _l3.visible or _focus.visible


func _hide_all() -> void:
	_open = false
	_l1.visible = false
	_l2.visible = false
	_l3.visible = false
	_focus.visible = false
	for n in [_l1, _l2, _l3, _focus]:
		n.modulate.a = 1.0
	_clear_chain_nodes()
	_clear_focus()
	_sig = 0
	_l3_index = -1
	_l3_rect = Rect2()
	_l3_bridge = Rect2()


## 立刻从容器里摘掉旧节点再排队释放：queue_free 是**帧末**才删，
## 若只 queue_free，重建同帧里旧标签还算进最小尺寸（面板会虚高、旧字也会叠着画）。
func _purge(parent: Node) -> void:
	for c in parent.get_children():
		parent.remove_child(c)
		c.queue_free()


func _clear_chain_nodes() -> void:
	_tags.clear()
	_active_tag = -1
	_purge(_l1_body)
	_purge(_l2_grid)
	_purge(_l3_stats)
	_cards.clear()
	_l2_grid.columns = 1
	_l2.visible = false
	_l3.visible = false


func _clear_focus() -> void:
	_purge(_focus_slot)
	_purge(_focus_stats)
	_focus_title.text = ""
	_focus_desc.text = ""


# ===========================================================================
# 探针（自检 / 截图 / 验收报告的唯一读数口）
# ===========================================================================
func probe_text() -> String:
	var vp := _viewport()
	return "open=%d mode=%s src=%s dir=%d pin=%d l1=%d l2=%d l3=%d focus=%d cards=%d l2cols=%d l3i=%d opens=%d clip=%d vp=%dx%d narrow=%d grace=%.2f anchor=%d,%d" % [
		1 if _open else 0, _mode, _source, _placed_dir, 1 if _pin else 0,
		1 if _l1.visible else 0, 1 if _l2.visible else 0, 1 if _l3.visible else 0,
		1 if _focus.visible else 0, _cards.size(), _l2_grid.columns, _l3_index, _opens, clipped_panels(),
		int(vp.x), int(vp.y), 1 if _narrow else 0, Juice.tt_grace(),
		int(_anchor.position.x), int(_anchor.position.y)]


func panel_rects() -> Dictionary:
	return {
		"viewport": Rect2(Vector2.ZERO, _viewport()),
		"margin": Juice.tt_safe_margin(),
		"anchor": _anchor,
		"l1": _l1.get_global_rect() if _l1.visible else Rect2(),
		"l2": _l2.get_global_rect() if _l2.visible else Rect2(),
		"l3": _l3.get_global_rect() if _l3.visible else Rect2(),
		"focus": _focus.get_global_rect() if _focus.visible else Rect2(),
	}


func card_rects() -> Array:
	var out: Array = []
	for i in _cards.size():
		var c := _cards[i]
		out.append({"index": i, "name": String(c.name), "rect": c.get_global_rect(),
			"probe": String(c.call("probe_text"))})
	return out


## 0 越界：每个可见面板都必须完整落在「视口 - 安全边距」里（截图/自检都读这一条）。
func clipped_panels() -> int:
	var vp := _viewport()
	var m := Juice.tt_safe_margin()
	var area := Rect2(Vector2(m, m), Vector2(maxf(vp.x - m * 2.0, 1.0), maxf(vp.y - m * 2.0, 1.0)))
	var n := 0
	var rects := panel_rects()
	for key in ["l1", "l2", "l3", "focus"]:
		var rr: Rect2 = rects.get(key, Rect2())
		if rr.size.x <= 0.0:
			continue
		if not area.encloses(rr):
			n += 1
	return n


func l1_text() -> String:
	var parts: Array[String] = []
	for c in _l1_body.get_children():
		_collect_text(c, parts)
	return " | ".join(parts)


func l3_text() -> String:
	var parts: Array[String] = []
	_collect_text(_l3_col, parts)
	return " | ".join(parts)


func l2_text() -> String:
	var parts: Array[String] = []
	if not _tags.is_empty() and _l2.visible:
		_collect_text(_l2_col, parts)
		return " | ".join(parts)
	for c in _cards:
		parts.append(String(c.call("probe_text")))
	return " / ".join(parts)


func source_tile() -> int:
	return int(_payload.get("tile", 0))


func _collect_text(node: Node, out: Array[String]) -> void:
	if node is Label and not (node as Label).text.is_empty():
		out.append((node as Label).text)
	for c in node.get_children():
		_collect_text(c, out)


## 自检用：直接喂一个指针位置（与真实输入走同一份 tick 逻辑，不绕宽限/桥接）。
func debug_pointer(p: Vector2) -> void:
	_mouse = p
	tick(0.0)


func debug_grace() -> float:
	return _grace_left


## 打开次数（自检用来证明"同一格内移动不重建、不闪切"）。
func debug_opens() -> int:
	return _opens


## 当前 Level 3 的目标序号（-1 = 没开）。
func debug_l3_index() -> int:
	return _l3_index


func focus_card_probe() -> String:
	for c in _focus_slot.get_children():
		if c.has_method("probe_text"):
			return String(c.call("probe_text"))
	return ""


func debug_advance(dt: float) -> void:
	tick(dt)


func debug_anchor_center() -> Vector2:
	return _anchor.get_center()


func debug_panel_center(key: String) -> Vector2:
	var r: Rect2 = panel_rects().get(key, Rect2())
	return r.get_center() if r.size.x > 0.0 else Vector2.ZERO


func debug_card_center(index: int) -> Vector2:
	var rects := card_rects()
	if index < 0 or index >= rects.size():
		return Vector2.ZERO
	return (rects[index]["rect"] as Rect2).get_center()
