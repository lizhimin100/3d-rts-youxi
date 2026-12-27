extends Control
## 职责：**战后三选一卡牌奖励（独立弹窗）** —— 全屏遮罩 + 居中三张大卡 + 查看子层 + 飞牌入袋。
## 属于：Screens/run（Godot 可编辑 `.tscn`：`CardRewardModal.tscn`）
##
## 纪律：
##   · 只发玩家意图信号（`card_chosen_requested` / `skip_requested` / `deck_hit`），
##     奖励池 / 入袋 / 牌组 +1 全部由 RunRoot 调 Model 结算，本层不做规则；
##   · 文案 100% 走 `Content/i18n/ui.csv`（本文件零写死中文）；
##   · 尺寸 / 时长 / 倍率 / 颜色全部读 `juice_config.json › run.reward_modal`（Juice.reward_*）；
##   · 遮罩 `MouseFilter = STOP`：底下的战利品面板绝不接收任何点击（BATON_A 的 P0 之一）。
##
## 交互：
##   · 点卡体 = 点绿勾「选择」= 收入牌组（同一入口，防重复点击）；
##   · 放大镜「查看」= 打开查看子层（放大卡 + 关联迷你情报卡 + 「升级查看」对照）；
##   · 「跳过」= 只关闭选牌弹窗回战利品面板；**不消费奖励** —— 卡牌奖励行保持可点，直到玩家真的选牌或离场。

signal card_chosen_requested(index: int)
signal skip_requested
signal deck_hit
signal closed

const RunCards := preload("res://Screens/run/RunCards.gd")
const TooltipData := preload("res://Screens/hud/TooltipData.gd")
const Juice := preload("res://Screens/world/art/juice_config.gd")

const CARD_SCENE_PATH := "res://Screens/hud/" + "\u5361\u724c.tscn"
const MINI_SCENE_PATH := "res://Screens/hud/MiniInfoCard.tscn"
const NOTE_SCENE_PATH := "res://Screens/hud/StatusNoteCard.tscn"
const GLOW_STYLE := preload("res://Content/ui/styles/reward_card_glow.tres")
const INSPECT_ICON := "res://Content/ui/icons/reward_inspect.svg"
const SELECT_ICON := "res://Content/ui/icons/reward_select.svg"

@onready var _dim: Panel = %Dim
@onready var _window: PanelContainer = %Window
@onready var _title: Label = %Title
@onready var _hint: Label = %Hint
@onready var _card_row: HBoxContainer = %CardRow
@onready var _notice: Label = %Notice
@onready var _back_button: Button = %BackButton
@onready var _skip_button: Button = %SkipButton
@onready var _inspect_layer: Control = %InspectLayer
@onready var _inspect_dim: Panel = %InspectDim
@onready var _inspect_window: PanelContainer = %InspectWindow
@onready var _inspect_title: Label = %InspectTitle
@onready var _inspect_close: Button = %InspectClose
@onready var _base_label: Label = %BaseLabel
@onready var _base_slot: Control = %BaseSlot
@onready var _plus_col: VBoxContainer = %PlusCol
@onready var _plus_label: Label = %PlusLabel
@onready var _plus_slot: Control = %PlusSlot
@onready var _compare_arrow: Label = %CompareArrow
@onready var _mini_title: Label = %MiniTitle
@onready var _mini_row: HBoxContainer = %MiniRow
@onready var _upgrade_button: Button = %UpgradeButton
@onready var _fly_layer: Control = %FlyLayer

var _planning: Dictionary = {}
var _units_doc: Dictionary = {}
var _all_vars: Dictionary = {}
var _unit_defs: Dictionary = {}
var _star_tiers: Dictionary = {}
var _choices: Array = []

var _items: Array = []
var _cards: Array[Control] = []
var _open := false
var _locked := false
var _hover_index := -1
var _inspect_index := -1
var _upgrade_open := false
var _fly_state := "idle"
var _fly_progress := 0.0
var _fly_card: Control = null
var _fly_from := Vector2.ZERO
var _fly_to := Vector2.ZERO
var _fly_ctrl := Vector2.ZERO
var _fly_dur := 0.0
var _fly_t := 0.0
var _fly_trail_total := 0
var _fly_trail_emitted := 0
## 落袋后的自动关闭倒计时（<0 = 没有在等）。
var _close_left := -1.0
var _deck_rect := Rect2()
var _tween: Tween = null
var _hover_tween: Tween = null
var _trail_serial := 0
var _closed_count := 0
## BATON_H2：跳过按钮真实命中次数（截图配方用它证明"点的是跳过，不是别的按钮"）。
var _skip_calls := 0


func _ready() -> void:
	visible = false
	mouse_filter = Control.MOUSE_FILTER_STOP
	_dim.mouse_filter = Control.MOUSE_FILTER_STOP
	_inspect_layer.visible = false
	_inspect_layer.mouse_filter = Control.MOUSE_FILTER_STOP
	_inspect_dim.mouse_filter = Control.MOUSE_FILTER_STOP
	_card_row.add_theme_constant_override("separation", int(round(Juice.reward_card_gap())))
	_back_button.pressed.connect(_on_back)
	_skip_button.pressed.connect(_on_skip)
	_inspect_close.pressed.connect(_close_inspect)
	_upgrade_button.pressed.connect(_toggle_upgrade)
	_inspect_dim.gui_input.connect(_on_inspect_dim_input)
	_apply_static_texts()


func is_open() -> bool:
	return _open


func is_locked() -> bool:
	return _locked


## RunRoot 在开弹窗前喂进来：顶栏牌堆图标的全局矩形（飞牌终点）。
func set_deck_anchor(rect: Rect2) -> void:
	_deck_rect = rect


func _apply_static_texts() -> void:
	_title.text = I18n.t("run.reward.modal.title")
	_title.add_theme_color_override("font_color", Juice.reward_title_color())
	_hint.text = I18n.t("run.reward.modal.hint")
	_back_button.text = I18n.t("run.reward.back")
	_back_button.focus_mode = Control.FOCUS_NONE
	_skip_button.text = I18n.t("run.reward.skip")
	_skip_button.focus_mode = Control.FOCUS_NONE
	_inspect_title.text = I18n.t("run.reward.inspect.title")
	_inspect_close.text = I18n.t("run.reward.inspect.close")
	_mini_title.text = I18n.t("run.reward.inspect.mini_title")
	_base_label.text = I18n.t("run.reward.inspect.base")
	_plus_label.text = I18n.t("run.reward.inspect.plus")
	_compare_arrow.text = ">"


# ===========================================================================
# 打开 / 关闭
# ===========================================================================
func open(info: Dictionary, planning: Dictionary, units_doc: Dictionary, all_vars: Dictionary) -> void:
	_planning = planning
	_units_doc = units_doc
	_all_vars = all_vars
	_build_unit_defs()
	_choices = []
	var pending: Variant = info.get("pending_reward", null)
	if pending is Dictionary:
		_choices = (pending as Dictionary).get("choices", [])
	_locked = false
	_hover_index = -1
	_inspect_index = -1
	_upgrade_open = false
	_fly_state = "idle"
	_fly_card = null
	_close_left = -1.0
	_skip_calls = 0
	_open = true
	visible = true
	modulate.a = 1.0
	_dim.modulate.a = Juice.reward_dim_alpha()
	_rebuild_cards()
	_play_open()
	_probe_reset()


func close() -> void:
	if not _open:
		return
	_open = false
	_close_inspect()
	if _tween != null and _tween.is_valid():
		_tween.kill()
	_tween = create_tween()
	_tween.tween_property(self, "modulate:a", 0.0, Juice.reward_close_sec())
	_tween.tween_callback(_finish_close)


func _finish_close() -> void:
	visible = false
	modulate.a = 1.0
	_inspect_layer.visible = false
	_clear_cards()
	_locked = false
	_fly_state = "closed"
	_closed_count += 1
	closed.emit()


func _play_open() -> void:
	modulate.a = 0.0
	_window.pivot_offset = _window.size * 0.5
	_window.scale = Vector2.ONE * Juice.reward_panel_scale_from()
	if _tween != null and _tween.is_valid():
		_tween.kill()
	_tween = create_tween().set_parallel(true)
	_tween.tween_property(self, "modulate:a", 1.0, Juice.reward_open_sec())
	_tween.tween_property(_window, "scale", Vector2.ONE, Juice.reward_open_sec())


# ===========================================================================
# 三张奖励卡
# ===========================================================================
func _rebuild_cards() -> void:
	_clear_cards()
	var card_size := Juice.reward_card_size()
	_notice.text = "" if not _choices.is_empty() else I18n.t("run.reward.modal.empty")
	for i in range(_choices.size()):
		_items.append(_build_item(i, String(_choices[i]), card_size))


func _build_item(index: int, card_id: String, card_size: Vector2) -> Dictionary:
	var item := VBoxContainer.new()
	item.name = "RewardItem_%d" % index
	item.add_theme_constant_override("separation", 10)
	item.size_flags_horizontal = Control.SIZE_SHRINK_CENTER
	_card_row.add_child(item)

	# **固定热区**（Hit）与**缩放视觉**（Box）分开：
	#   · Box 只负责"放大 + 上浮 + 金色光晕"；
	#   · Hit 是一个透明按钮，永远不参与缩放 —— 否则控件自身变形会让引擎按真实鼠标位置
	#     重判一次悬停，无头/离屏环境下必误发 EXIT（悬停高亮会一闪就没）。
	var wrap := Control.new()
	wrap.name = "CardWrap_%d" % index
	wrap.custom_minimum_size = card_size
	wrap.mouse_filter = Control.MOUSE_FILTER_IGNORE
	item.add_child(wrap)

	var box := Control.new()
	box.name = "CardBox_%d" % index
	box.mouse_filter = Control.MOUSE_FILTER_IGNORE
	wrap.add_child(box)
	box.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)

	var lift := Control.new()
	lift.name = "Lift"
	lift.mouse_filter = Control.MOUSE_FILTER_IGNORE
	box.add_child(lift)
	lift.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)

	var glow := Panel.new()
	glow.name = "Glow"
	glow.mouse_filter = Control.MOUSE_FILTER_IGNORE
	glow.add_theme_stylebox_override("panel", GLOW_STYLE)
	glow.visible = false
	glow.modulate.a = 0.0
	lift.add_child(glow)
	glow.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	glow.offset_left = -6.0
	glow.offset_top = -6.0
	glow.offset_right = 6.0
	glow.offset_bottom = 6.0

	# 奖励卡是**只读预览**（不吃拖拽）；它的点击 / 悬停一律交给上面的固定热区。
	var card: Control = (load(CARD_SCENE_PATH) as PackedScene).instantiate()
	card.name = "RewardCard_%d" % index
	lift.add_child(card)
	card.custom_minimum_size = card_size
	var art_frame := card.find_child("ArtFrame", true, false) as Control
	if art_frame != null:
		art_frame.custom_minimum_size.y = card_size.y * 0.35
	card.call("set_preview", true)
	card.call("setup", RunCards.meta(_row_of(card_id, false), _planning, _units_doc, _all_vars))
	card.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	card.mouse_filter = Control.MOUSE_FILTER_IGNORE
	card.pivot_offset = card_size * 0.5
	_cards.append(card)

	var hit := Button.new()
	hit.name = "RewardHit_%d" % index
	hit.flat = true
	hit.focus_mode = Control.FOCUS_NONE
	hit.mouse_filter = Control.MOUSE_FILTER_STOP
	wrap.add_child(hit)
	hit.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	hit.mouse_entered.connect(_on_card_hover.bind(index, true))
	hit.mouse_exited.connect(_on_card_hover.bind(index, false))
	hit.pressed.connect(_choose.bind(index))

	var actions := HBoxContainer.new()
	actions.name = "Actions_%d" % index
	actions.alignment = BoxContainer.ALIGNMENT_CENTER
	actions.add_theme_constant_override("separation", 10)
	actions.size_flags_horizontal = Control.SIZE_SHRINK_CENTER
	item.add_child(actions)

	var inspect_btn := _make_action_button("InspectButton_%d" % index,
		I18n.t("run.reward.inspect"), INSPECT_ICON)
	inspect_btn.pressed.connect(_open_inspect.bind(index))
	actions.add_child(inspect_btn)

	var select_btn := _make_action_button("SelectButton_%d" % index,
		I18n.t("run.reward.select"), SELECT_ICON)
	select_btn.add_theme_color_override("font_color", Color(0.62, 0.86, 0.55))
	select_btn.add_theme_color_override("font_hover_color", Color(0.78, 1.0, 0.72))
	select_btn.pressed.connect(_choose.bind(index))
	actions.add_child(select_btn)

	return {
		"index": index,
		"card_id": card_id,
		"box": box,
		"lift": lift,
		"glow": glow,
		"card": card,
		"inspect_button": inspect_btn,
		"select_button": select_btn,
	}


func _make_action_button(node_name: String, text: String, icon_path: String) -> Button:
	var btn := Button.new()
	btn.name = node_name
	btn.text = text
	btn.focus_mode = Control.FOCUS_NONE
	btn.custom_minimum_size = Vector2(112, 44)
	btn.add_theme_font_size_override("font_size", 17)
	btn.add_theme_constant_override("icon_max_width", 26)
	btn.add_theme_stylebox_override("normal", load("res://Content/ui/styles/run_button_normal.tres"))
	btn.add_theme_stylebox_override("hover", load("res://Content/ui/styles/run_button_hover.tres"))
	btn.add_theme_stylebox_override("pressed", load("res://Content/ui/styles/run_button_pressed.tres"))
	btn.add_theme_stylebox_override("disabled", load("res://Content/ui/styles/run_button_disabled.tres"))
	btn.add_theme_color_override("font_color", Color(0.953, 0.906, 0.808))
	if ResourceLoader.exists(icon_path):
		btn.icon = load(icon_path) as Texture2D
	return btn


func _clear_cards() -> void:
	for card in _cards:
		if is_instance_valid(card):
			card.queue_free()
	_cards.clear()
	_items.clear()
	for child in _card_row.get_children():
		_card_row.remove_child(child)
		child.queue_free()


## 一张奖励卡的行数据（`upgraded=true` = 锻造 `+` 版本，用于查看子层的对照）。
## 行字段的唯一构造口在 RunCards.row（营火 / 奖励 / 升级演出共用，绝不各写一份）。
func _row_of(card_id: String, upgraded: bool) -> Dictionary:
	return RunCards.row(_planning, card_id, upgraded)


func _meta_of(card_id: String, upgraded: bool) -> Dictionary:
	# BATON_05B：卡面元数据全部走 RunCards.meta（card / card_plus 变量上下文已由 RunRoot 备好）。
	return RunCards.meta(_row_of(card_id, upgraded), _planning, _units_doc, _all_vars)


## 卡牌当前定义的生产条目：优先 production.entries（BATON_05B 唯一正式口径），旧 spawn_entries 兜底。
func _entries_of(def: Dictionary) -> Array:
	var prod: Variant = def.get("production", {})
	if prod is Dictionary:
		var pents: Variant = (prod as Dictionary).get("entries", [])
		if pents is Array and not (pents as Array).is_empty():
			return pents as Array
	return def.get("spawn_entries", [])


func _entry_count(entries: Array) -> int:
	var n := 0
	for raw in entries:
		var e: Dictionary = raw
		n += int(e.get("count", 0))
	return n


func _build_unit_defs() -> void:
	_unit_defs = {}
	for raw in _units_doc.get("units", []):
		var u: Dictionary = raw
		_unit_defs[String(u.get("id", ""))] = u
	_star_tiers = {}
	var table: Variant = _planning.get("star_tiers", {})
	if table is Dictionary:
		for raw_row in (table as Dictionary).get("tiers", []):
			var d: Dictionary = raw_row
			var uid := String(d.get("unit_id", ""))
			if not uid.is_empty():
				_star_tiers[uid] = d


# ===========================================================================
# 悬停（放大 + 金色光晕）
# ===========================================================================
func _on_card_hover(index: int, on: bool) -> void:
	if _locked or index < 0 or index >= _items.size():
		return
	var item: Dictionary = _items[index]
	var box: Control = item["box"]
	var lift: Control = item["lift"]
	var glow: Panel = item["glow"]
	if box == null or not is_instance_valid(box):
		return
	if on:
		_hover_index = index
	else:
		if _hover_index == index:
			_hover_index = -1
	var target_scale := Juice.reward_hover_scale() if on else 1.0
	var target_lift := -Juice.reward_hover_lift() if on else 0.0
	var target_alpha := Juice.reward_glow_alpha() if on else 0.0
	box.pivot_offset = box.size * 0.5
	glow.visible = on or glow.modulate.a > 0.01
	if _hover_tween != null and _hover_tween.is_valid():
		_hover_tween.kill()
	_hover_tween = create_tween().set_parallel(true)
	_hover_tween.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	_hover_tween.tween_property(box, "scale", Vector2.ONE * target_scale, Juice.reward_hover_sec())
	_hover_tween.tween_property(lift, "position:y", target_lift, Juice.reward_hover_sec())
	_hover_tween.tween_property(glow, "modulate:a", target_alpha, Juice.reward_hover_sec())


# ===========================================================================
# 选择 / 跳过（唯一入口：都只发信号，规则在 Model）
# ===========================================================================
func _choose(index: int) -> void:
	if _locked or index < 0 or index >= _items.size():
		return
	_locked = true
	_fly_state = "flying"
	_hover_index = -1
	_notice.text = I18n.t("run.reward.deck_added")
	# 先把"已入袋"告诉上层（Model +1 / 顶栏读数），再播飞牌 —— 玩家看到的数字与动画同拍。
	card_chosen_requested.emit(index)
	var item: Dictionary = _items[index]
	var card: Control = item["card"]
	# 其余两张立刻压暗、收起光晕：玩家一眼看出"已经选定了"。
	for other in _items:
		var row: Dictionary = other
		var glow: Panel = row["glow"]
		var box: Control = row["box"]
		if glow != null and is_instance_valid(glow):
			glow.visible = false
		if box != null and is_instance_valid(box):
			box.scale = Vector2.ONE
		var other_card: Control = row["card"]
		if is_instance_valid(other_card) and other_card != card:
			other_card.modulate = Color(0.55, 0.52, 0.47, 0.55)
	_fly_to_deck(card)


func _on_skip() -> void:
	if not _open or _locked or _inspect_index >= 0 or _choices.is_empty():
		return
	_skip_calls += 1
	_locked = true
	_fly_state = "skipped"
	skip_requested.emit()


func finish_skip(accepted: bool) -> void:
	if accepted:
		close()
	else:
		_locked = false
		_fly_state = "open"


## 「返回」= 只关弹窗，不动 Model：战利品页的卡牌奖励行仍保留未领取。
func _on_back() -> void:
	if _locked:
		return
	if _inspect_index >= 0:
		_close_inspect()
	close()


# ===========================================================================
# 飞向顶栏牌堆图标（弧线 + 金色拖尾 → 落袋闪烁 → 停顿 → 自动关闭）
# ===========================================================================
func _fly_to_deck(card: Control) -> void:
	if card == null or not is_instance_valid(card):
		_locked = false
		_fly_state = "idle"
		return
	if _hover_tween != null and _hover_tween.is_valid():
		_hover_tween.kill()
	var start_rect := card.get_global_rect()
	# 先脱掉 full-rect 锚点，再搬家 —— 否则飞牌会被 FlyLayer 拉成整屏大小。
	card.set_anchors_preset(Control.PRESET_TOP_LEFT, false)
	card.reparent(_fly_layer, false)
	card.scale = Vector2.ONE
	card.rotation = 0.0
	card.modulate = Color(1, 1, 1, 1)
	card.pivot_offset = start_rect.size * 0.5
	card.size = start_rect.size
	card.position = start_rect.position

	var end := _deck_rect.get_center()
	if end == Vector2.ZERO:
		end = Vector2(get_viewport_rect().size.x * 0.5, 42.0)
	_fly_from = start_rect.position + start_rect.size * 0.5
	_fly_to = end
	_fly_ctrl = (_fly_from + end) * 0.5 + Vector2(0.0, -Juice.reward_fly_arc())
	_fly_dur = Juice.reward_fly_duration()
	_fly_trail_total = Juice.reward_trail_dots()
	_fly_trail_emitted = 0
	_fly_t = 0.0
	_fly_progress = 0.0
	_fly_card = card
	_fly_state = "flying"
	# 逐帧推进（不用 Tween）：`--shot` 的离屏环境里 Tween 会被"属性变更"打断，
	# 而 `_process` 只依赖帧步进，读数与动画永远一致、可断言。
	set_process(true)


## 飞牌逐帧步进：二次贝塞尔 + 收缩 + 旋转 + 金色拖尾光点。
func _process(delta: float) -> void:
	if _fly_state != "flying":
		if _close_left >= 0.0:
			_close_left -= delta
			if _close_left < 0.0:
				close()
		return
	if _fly_card == null or not is_instance_valid(_fly_card):
		_fly_state = "idle"
		return
	_fly_t = minf(_fly_t + delta / maxf(_fly_dur, 0.01), 1.0)
	_fly_progress = _fly_t
	var one_t := 1.0 - _fly_t
	var pos := _fly_from * one_t * one_t + _fly_ctrl * 2.0 * one_t * _fly_t + _fly_to * _fly_t * _fly_t
	_fly_card.position = pos - _fly_card.size * 0.5
	_fly_card.scale = Vector2.ONE * lerpf(1.0, Juice.reward_fly_end_scale(), _fly_t)
	_fly_card.rotation = deg_to_rad(Juice.reward_fly_spin_deg()) * _fly_t
	if _fly_trail_total > 0:
		var want := int(round(_fly_t * float(_fly_trail_total)))
		while _fly_trail_emitted < want:
			_fly_trail_emitted += 1
			_spawn_trail(pos)
	if _fly_t >= 1.0:
		_on_fly_arrived(_fly_card)


func _on_fly_arrived(card: Control) -> void:
	if card != null and is_instance_valid(card):
		card.visible = false
	_fly_state = "arrived"
	_fly_card = null
	_fly_progress = 1.0
	deck_hit.emit()
	# 停顿一拍让玩家看清"牌堆 +1"，随后自动关闭回到战利品面板。
	_close_left = Juice.reward_close_delay()
	if _close_left <= 0.0:
		close()


func _spawn_trail(pos: Vector2) -> void:
	_trail_serial += 1
	var dot := Panel.new()
	dot.name = "Trail_%d" % _trail_serial
	dot.mouse_filter = Control.MOUSE_FILTER_IGNORE
	var sb := StyleBoxFlat.new()
	sb.bg_color = Juice.reward_title_color()
	sb.corner_radius_top_left = 8
	sb.corner_radius_top_right = 8
	sb.corner_radius_bottom_left = 8
	sb.corner_radius_bottom_right = 8
	dot.add_theme_stylebox_override("panel", sb)
	dot.modulate.a = Juice.reward_trail_alpha()
	dot.size = Vector2(14, 14)
	dot.position = pos - dot.size * 0.5
	_fly_layer.add_child(dot)
	var tw := create_tween().set_parallel(true)
	tw.tween_property(dot, "modulate:a", 0.0, Juice.reward_trail_sec())
	tw.tween_property(dot, "scale", Vector2.ONE * 0.35, Juice.reward_trail_sec())
	tw.chain().tween_callback(func() -> void:
		if is_instance_valid(dot):
			dot.queue_free())


# ===========================================================================
# 查看子层（放大卡 + 关联迷你情报卡 + 升级查看对照）
# ===========================================================================
func _open_inspect(index: int) -> void:
	if _locked or index < 0 or index >= _items.size():
		return
	_inspect_index = index
	_upgrade_open = false
	_compare_arrow.visible = false
	_plus_col.visible = false
	_upgrade_button.text = I18n.t("run.reward.inspect.upgrade")
	_build_inspect(String(_items[index]["card_id"]))
	_inspect_layer.visible = true
	_inspect_layer.modulate.a = 0.0
	_inspect_window.pivot_offset = _inspect_window.size * 0.5
	_inspect_window.scale = Vector2.ONE * Juice.reward_panel_scale_from()
	var tw := create_tween().set_parallel(true)
	tw.tween_property(_inspect_layer, "modulate:a", 1.0, Juice.reward_inspect_open_sec())
	tw.tween_property(_inspect_window, "scale", Vector2.ONE, Juice.reward_inspect_open_sec())


func _build_inspect(card_id: String) -> void:
	_purge(_base_slot)
	_purge(_plus_slot)
	_purge(_mini_row)
	var size := Juice.reward_inspect_card_size()
	_base_slot.custom_minimum_size = size
	_plus_slot.custom_minimum_size = size
	_build_inspect_card(_base_slot, card_id, false, size)
	_build_inspect_card(_plus_slot, card_id, true, size)
	_build_mini_cards(card_id)
	_inspect_title.text = String(_meta_of(card_id, false).get("display_name", ""))


func _build_inspect_card(slot: Control, card_id: String, upgraded: bool, size: Vector2) -> void:
	var card: Control = (load(CARD_SCENE_PATH) as PackedScene).instantiate()
	card.name = "InspectCardPlus" if upgraded else "InspectCard"
	slot.add_child(card)
	card.call("set_preview", true)
	card.call("setup", _meta_of(card_id, upgraded))
	card.custom_minimum_size = size
	card.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)


func _build_mini_cards(card_id: String) -> void:
	_mini_row.add_theme_constant_override("separation", int(round(Juice.reward_inspect_gap() * 0.5)))
	var def := RunCards.find_card(_planning, card_id)
	var kind := RunCards.kind_of(String(def.get("card_type", "strategy")))
	var star := maxi(int(def.get("building_star", 1)), 1)
	if kind == RunCards.KIND_BUILD:
		var bid := String(def.get("building", ""))
		if not bid.is_empty():
			_add_mini(MINI_SCENE_PATH, _building_card_data(bid, star))
			return
	# 策略 / 通用牌：先给产出的兵种，再给要求的地块策略（一张"一句话机制"卡）。
	var entries: Array = _entries_of(def)
	var seen := {}
	for raw in entries:
		var e: Dictionary = raw
		var uid := String(e.get("unit_id", ""))
		if uid.is_empty() or seen.has(uid):
			continue
		seen[uid] = true
		_add_mini(MINI_SCENE_PATH, TooltipData.unit_card(uid, star, int(e.get("count", 1)),
			_unit_defs, _star_tiers, _unit_vars(uid, star)))
	var strategy := String(def.get("required_tile_strategy", ""))
	if not strategy.is_empty():
		_add_mini(NOTE_SCENE_PATH, _strategy_card_data(strategy))


func _add_mini(scene_path: String, data: Dictionary) -> void:
	if data.is_empty():
		return
	var node: Control = (load(scene_path) as PackedScene).instantiate()
	_mini_row.add_child(node)
	if node.has_method("set_index"):
		node.call("set_index", _mini_row.get_child_count() - 1)
	node.call("setup", data, false)


func _unit_vars(uid: String, star: int) -> Dictionary:
	var base: Dictionary = {}
	var bucket: Variant = _all_vars.get("unit", {})
	if bucket is Dictionary:
		var hit: Variant = (bucket as Dictionary).get(uid, {})
		if hit is Dictionary:
			base = (hit as Dictionary).duplicate()
	var st := TooltipData.stat_at(uid, star, _unit_defs, _star_tiers)
	base["hp"] = int(st.get("hp", 0))
	base["atk"] = int(st.get("atk", 0))
	base["armor"] = float(st.get("armor", 0.0))
	base["star"] = star
	return base


func _building_card_data(bid: String, star: int) -> Dictionary:
	var bdef: Dictionary = {}
	for raw in _planning.get("buildings", []):
		var b: Dictionary = raw
		if String(b.get("id", "")) == bid:
			bdef = b
			break
	if bdef.is_empty():
		return {}
	var chip_key := ""
	for raw_sid in bdef.get("strategies", []):
		var sid := String(raw_sid)
		if I18n.has("strategy." + sid):
			chip_key = "strategy." + sid
			break
	return {
		"mode": "building",
		"id": bid,
		"name_key": "building." + bid,
		"name": String(bdef.get("display_name", bid)),
		"icon": String(bdef.get("icon_path", "")),
		"star": star,
		"chip_key": chip_key,
		"desc_key": "building." + bid + ".tip",
	}


func _strategy_card_data(sid: String) -> Dictionary:
	if not I18n.has("strategy." + sid):
		return {}
	var desc := ""
	if I18n.has("strategy." + sid + ".desc"):
		desc = I18n.t("strategy." + sid + ".desc")
	return {
		"mode": "status",
		"id": sid,
		"name_key": "strategy." + sid,
		"name": I18n.t("strategy." + sid),
		"desc": desc,
		"icon": "",
		"tone": "buff",
		"stacks": 1,
		"target": I18n.t("run.reward.inspect.strategy_tag"),
	}


func _toggle_upgrade() -> void:
	if _inspect_index < 0:
		return
	_upgrade_open = not _upgrade_open
	_plus_col.visible = _upgrade_open
	_compare_arrow.visible = _upgrade_open
	_upgrade_button.text = I18n.t("run.reward.inspect.upgrade_hide") if _upgrade_open \
		else I18n.t("run.reward.inspect.upgrade")


func _close_inspect() -> void:
	if _inspect_index < 0:
		return
	_inspect_index = -1
	_upgrade_open = false
	_inspect_layer.visible = false
	_purge(_base_slot)
	_purge(_plus_slot)
	_purge(_mini_row)


func _on_inspect_dim_input(event: InputEvent) -> void:
	if event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		if mb.pressed and (mb.button_index == MOUSE_BUTTON_LEFT or mb.button_index == MOUSE_BUTTON_RIGHT):
			_close_inspect()
			accept_event()


## Esc / 右键：先关查看子层；否则等于「返回」（绝不吞掉未领取的奖励）。
func _unhandled_input(event: InputEvent) -> void:
	if not _open:
		return
	if event is InputEventKey:
		var k := event as InputEventKey
		if k.pressed and k.keycode == KEY_ESCAPE:
			if _inspect_index >= 0:
				_close_inspect()
			else:
				_on_back()
			get_viewport().set_input_as_handled()
		return
	if event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		if mb.pressed and mb.button_index == MOUSE_BUTTON_RIGHT:
			if _inspect_index >= 0:
				_close_inspect()
			else:
				_on_back()
			get_viewport().set_input_as_handled()


func _purge(parent: Node) -> void:
	for child in parent.get_children():
		parent.remove_child(child)
		child.queue_free()


# ===========================================================================
# 探针（截图 / 自检唯一读数口）
# ===========================================================================
func _probe_reset() -> void:
	_fly_state = "open" if _open else "closed"


func probe_text() -> String:
	return ("open=%d vis=%d locked=%d choices=%d hover=%d inspect=%d insp=%d upgrade=%d " +
		"fly=%s deck_target=%d,%d closed=%d skip_calls=%d") % [
		1 if _open else 0, 1 if visible else 0, 1 if _locked else 0, _choices.size(), _hover_index,
		_inspect_index, 1 if _inspect_index >= 0 else 0, 1 if _upgrade_open else 0,
		_fly_state + "@%.2f" % _fly_progress,
		int(_deck_rect.position.x), int(_deck_rect.position.y), _closed_count, _skip_calls]


func debug_orbit() -> String:
	var parts: Array[String] = []
	for i in range(_items.size()):
		var item: Dictionary = _items[i]
		var card: Control = item["card"]
		var ib: Button = item["inspect_button"]
		var sb: Button = item["select_button"]
		if card == null or not is_instance_valid(card):
			continue
		var r := card.get_global_rect()
		parts.append("%d:%s card=%d,%d,%d,%d inspect=%s select=%s" % [
			i, String(item["card_id"]), int(r.position.x), int(r.position.y),
			int(r.size.x), int(r.size.y),
			String(ib.name) if ib != null else "-",
			String(sb.name) if sb != null else "-"])
	return " | ".join(parts)


## 截图钩子：把某个奖励项的悬停态直接点亮（真实鼠标悬停在离屏截图里不可控）。
func debug_hover(index: int, on: bool = true) -> void:
	if index < 0 or index >= _items.size():
		return
	_on_card_hover(index, on)


## 自检钩子：第 index 张奖励卡的中心点（屏幕/全局坐标），喂给真实鼠标事件用。
func debug_card_center(index: int) -> Vector2:
	if index < 0 or index >= _items.size():
		return Vector2.ZERO
	var card: Control = _items[index]["card"]
	if card == null or not is_instance_valid(card):
		return Vector2.ZERO
	return card.get_global_rect().get_center()


func debug_open_inspect(index: int) -> bool:
	if index < 0 or index >= _items.size():
		return false
	_open_inspect(index)
	return _inspect_index == index


func debug_toggle_upgrade() -> bool:
	_toggle_upgrade()
	return _upgrade_open


## 截图钩子：打开"第一张有关联情报的奖励卡"的查看子层（产出兵种 / 建筑 / 地块策略任一即可）。
func debug_inspect_first_with_intel() -> bool:
	for i in range(_choices.size()):
		var def := RunCards.find_card(_planning, String(_choices[i]))
		var has_unit := not _entries_of(def).is_empty()
		var has_build := not String(def.get("building", "")).is_empty()
		var has_tile := not String(def.get("required_tile_strategy", "")).is_empty()
		if has_unit or has_build or has_tile:
			_open_inspect(i)
			return _inspect_index == i
	if _choices.is_empty():
		return false
	_open_inspect(0)
	return _inspect_index >= 0


func debug_choose(index: int) -> bool:
	if index < 0 or index >= _items.size():
		return false
	_choose(index)
	return true


## 自检钩子：「返回」（关弹窗但不动 Model，奖励行保持未领取）。
func debug_back() -> void:
	_on_back()


## 自检钩子：「跳过」（只关弹窗；奖励行保持未领取，可再次打开选牌）。
func debug_skip() -> void:
	_on_skip()


## BATON_05A：转场前强制收起查看子层 / 悬停光晕（弹窗本体是否关闭由上层奖励流决定）。
func force_clear_popups() -> void:
	_hover_index = -1
	if _inspect_layer != null and is_instance_valid(_inspect_layer) and _inspect_layer.visible:
		_close_inspect()
	if _hover_tween != null and _hover_tween.is_valid():
		_hover_tween.kill()
	for item in _items:
		var row: Dictionary = item
		var box: Variant = row.get("box", null)
		if box is Control and is_instance_valid(box):
			(box as Control).scale = Vector2.ONE
		var glow: Variant = row.get("glow", null)
		if glow is Control and is_instance_valid(glow):
			(glow as Control).visible = false
			(glow as Control).modulate.a = 0.0
		var lift: Variant = row.get("lift", null)
		if lift is Control and is_instance_valid(lift):
			(lift as Control).position.y = 0.0
