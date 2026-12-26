extends Control
## 职责：规划阶段常驻建筑蓝图栏（CAMP_REFORGE_06B）——
##       固定 5 槽（初始 兵营 / 农场 / 哨塔 / 空槽 / 空槽）、真实费用（含首轮优惠）、
##       本轮剩余机会与可用性展示、蓝图层面的拖放发起 / 取消 / 拒绝提示。
## 属于：Screens/hud（屏幕像素层；布局在 `蓝图栏.tscn`，可在 Godot 编辑器里调整）
##
## 纪律：
##   · 只读 Model 快照（`extra.blueprint_state`）：费用 / 折扣 / 次数 / 可用性全部来自 C#，
##     界面不重算公式，也不写第二份费用表；
##   · 拖放只发信号（drag_started / drag_moved / drag_dropped / drag_cancelled），
##     目标合法性预览与正式执行只走 战役战场 → Model 权威判定；
##   · 执行阶段 / 非规划阶段整栏锁定：不可发起拖放，点击只报 not_planning；
##   · 文案全部走 `I18n.t(key)`；槽位与拖动幽灵都能在场景里调位置与样式。

signal drag_started(blueprint_id: String)
signal drag_moved(blueprint_id: String, global_pos: Vector2)
signal drag_dropped(blueprint_id: String, global_pos: Vector2)
signal drag_cancelled(blueprint_id: String)
signal target_hover(id: String)
signal slot_rejected(blueprint_id: String, reason: String)

const SLOT_COUNT := 5
const DRAG_THRESHOLD := 8.0
const STYLE_DIR := "res://Content/ui/styles/"
const STYLE_SLOT_NORMAL := "card_build_normal.tres"
const STYLE_SLOT_HOVER := "card_build_hover.tres"
const STYLE_SLOT_DISABLED := "card_build_disabled.tres"
const STYLE_SLOT_EMPTY := "hud_inset.tres"
const STYLE_ORB_NORMAL := "card_cp_orb.tres"
const STYLE_ORB_FREE := "card_cp_orb_free.tres"
const STYLE_ORB_DISABLED := "card_cp_orb_disabled.tres"

var _slots: Array = []
var _buildings: Dictionary = {}
var _phase := "planning"
var _locked := false

var _slot_nodes: Array[PanelContainer] = []
var _slot_icons: Array[TextureRect] = []
var _slot_names: Array[Label] = []
var _slot_orbs: Array[PanelContainer] = []
var _slot_costs: Array[Label] = []
var _slot_uses: Array[Label] = []
var _slot_used: Array[Label] = []
var _slot_empty: Array[Label] = []
var _slot_hover: Array[bool] = []
var _slot_view_state: Array[String] = []

var _ghost: Control = null
var _ghost_icon: TextureRect = null
var _ghost_name: Label = null
var _ghost_cost: Label = null

var _pressed_slot := -1
var _pressed_id := ""
var _press_pos := Vector2.ZERO
var _dragging_id := ""
var _drag_slot := -1
var _swallow_release := false
var _drag_probe := ""


var _announced := false
var _discounts: Array[Label] = []
var _originals: Array[Label] = []


func _tag(parent: Control, font: int) -> Label:
	var label := Label.new()
	parent.add_child(label)
	label.mouse_filter = Control.MOUSE_FILTER_IGNORE
	label.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	label.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	label.add_theme_font_size_override("font_size", font)
	label.add_theme_color_override("font_color", Color("ffe098"))
	label.add_theme_color_override("font_outline_color", Color("16120f"))
	label.add_theme_constant_override("outline_size", 4)
	return label


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	_ghost = get_node_or_null("Ghost") as Control
	if _ghost != null:
		_ghost.visible = false
		_ghost.mouse_filter = Control.MOUSE_FILTER_IGNORE
		_ghost_icon = _ghost.find_child("GhostIcon", true, false) as TextureRect
		_ghost_name = _ghost.find_child("GhostName", true, false) as Label
		_ghost_cost = _ghost.find_child("GhostCost", true, false) as Label
	for i in SLOT_COUNT:
		var node := get_node_or_null("Slots/BlueprintSlot%d" % i) as PanelContainer
		_slot_nodes.append(node)
		_slot_hover.append(false)
		_slot_view_state.append("")
		if node == null:
			_slot_icons.append(null)
			_slot_names.append(null)
			_slot_orbs.append(null)
			_slot_costs.append(null)
			_slot_uses.append(null)
			_slot_used.append(null)
			_slot_empty.append(null)
			continue
		node.mouse_filter = Control.MOUSE_FILTER_STOP
		node.focus_mode = Control.FOCUS_NONE
		node.gui_input.connect(_on_slot_gui_input.bind(i))
		node.mouse_entered.connect(_on_slot_hover.bind(i, true))
		node.mouse_exited.connect(_on_slot_hover.bind(i, false))
		var base := "SlotMargin/SlotCol/"
		_slot_icons.append(node.get_node_or_null(base + "Icon") as TextureRect)
		_slot_names.append(node.get_node_or_null(base + "Name") as Label)
		_slot_orbs.append(node.get_node_or_null(base + "Row/CostOrb") as PanelContainer)
		_slot_costs.append(node.get_node_or_null(base + "Row/CostOrb/CostLabel") as Label)
		_slot_uses.append(node.get_node_or_null(base + "Row/UsesLabel") as Label)
		var old := _tag(_slot_uses[i].get_parent(), 14)
		old.get_parent().move_child(old, 0)
		old.add_theme_color_override("font_color", Color("a19b8c"))
		var strike := ColorRect.new()
		old.add_child(strike)
		strike.mouse_filter = Control.MOUSE_FILTER_IGNORE
		strike.color = Color("c3bba4")
		strike.set_anchors_preset(Control.PRESET_CENTER)
		strike.size = Vector2(16, 2)
		strike.position += Vector2(-8, -1)
		_originals.append(old)
		var tag := _tag(_slot_icons[i], 13)
		tag.set_anchors_preset(Control.PRESET_TOP_WIDE)
		tag.position.y = -4
		_discounts.append(tag)
		_slot_used.append(node.get_node_or_null("UsedStamp") as Label)
		_slot_empty.append(node.get_node_or_null("EmptyMark") as Label)
	_note_styles()


## 预加载共享 StyleBox（只换资源，不写颜色，不改 Content/ui/styles 的既有语义）。
func _note_styles() -> void:
	for f in [STYLE_SLOT_NORMAL, STYLE_SLOT_HOVER, STYLE_SLOT_DISABLED, STYLE_SLOT_EMPTY,
			STYLE_ORB_NORMAL, STYLE_ORB_FREE, STYLE_ORB_DISABLED]:
		if ResourceLoader.exists(STYLE_DIR + f):
			load(STYLE_DIR + f)


func _style(file: String) -> StyleBox:
	var path := STYLE_DIR + file
	return load(path) as StyleBox if ResourceLoader.exists(path) else null


# ===========================================================================
# 只读快照 → 画面
# ===========================================================================
## state = ModelBridge.CampaignBlueprintState 的返回；buildings = planning.json › buildings 的 id → 行。
func apply(state: Dictionary, buildings: Dictionary, phase: String, locked: bool = false) -> void:
	_slots = state.get("slots", []) as Array
	_buildings = buildings if buildings != null else {}
	_phase = phase
	_locked = locked or not bool(state.get("planning", false))
	# 阶段切换 / 进入执行：进行中的蓝图拖动必须立刻取消，绝不残留幽灵、高亮或输入锁。
	if _locked and (_pressed_id != "" or _dragging_id != ""):
		cancel_active(true)
	for i in SLOT_COUNT:
		_render_slot(i)


	if not _locked and not _announced and bool(state.get("first_round", false)) and _slots.any(func(s: Dictionary) -> bool: return s.is_discounted):
		_announced = true
		var pulse := _tag(self, 18)
		pulse.text = I18n.t("hud_bp_pulse")
		pulse.position = Vector2(size.x + 10, 0)
		var tw := create_tween()
		tw.tween_property(pulse, "modulate:a", 0.0, 0.6).set_trans(Tween.TRANS_QUAD).set_ease(Tween.EASE_IN)
		tw.tween_callback(pulse.queue_free)


func _slot_info(index: int) -> Dictionary:
	if index >= 0 and index < _slots.size() and _slots[index] is Dictionary:
		return _slots[index] as Dictionary
	return {}


func _render_slot(index: int) -> void:
	var node := _slot_nodes[index]
	if node == null:
		return
	var info := _slot_info(index)
	var id := String(info.get("blueprint_id", ""))
	var empty := info.is_empty() or bool(info.get("empty", true)) or id.is_empty()
	var used_label := _slot_used[index]
	var empty_label := _slot_empty[index]
	var can_use := bool(info.get("can_use", false))
	var reason := String(info.get("reason", "empty_slot"))
	var low := reason == "no_cp" and not _locked
	var discounted := bool(info.get("is_discounted", false)) and can_use and not _locked
	_originals[index].visible = discounted
	_originals[index].text = str(info.get("base_cost", 0))
	_discounts[index].visible = discounted or low
	_discounts[index].text = I18n.t("hud_bp_low") if low else (I18n.t("hud_bp_free") if info.get("effective_cost") == 0 else I18n.t("hud_bp_less", {"discount": info.get("discount_amount", 0)}))
	_slot_costs[index].add_theme_color_override("font_color", Color("ff6961") if low else (Color("8fffc1") if discounted else Color("ffecb4")))
	_slot_icons[index].modulate = Color("635e57") if _locked else (Color("968e83") if reason == "uses_exhausted" else Color.WHITE)
	var dragging_this := not empty and id == _dragging_id
	var panel_style := _style(STYLE_SLOT_NORMAL)
	var view_state := "ready"
	if empty:
		panel_style = _style(STYLE_SLOT_EMPTY)
		view_state = "empty"
	elif dragging_this:
		panel_style = _style(STYLE_SLOT_HOVER)
		view_state = "dragging"
	elif not can_use:
		panel_style = _style(STYLE_SLOT_DISABLED)
		view_state = "disabled"
	elif _slot_hover[index]:
		panel_style = _style(STYLE_SLOT_HOVER)
		view_state = "hover"
	_slot_view_state[index] = view_state
	if panel_style != null:
		node.add_theme_stylebox_override("panel", panel_style)

	if empty:
		var empty_text := I18n.t("battle.blueprint.empty_slot")
		if _slot_icons[index] != null:
			_slot_icons[index].texture = null
		if _slot_names[index] != null:
			_slot_names[index].text = ""
			_slot_names[index].visible = false
		if _slot_orbs[index] != null:
			_slot_orbs[index].visible = false
		if _slot_uses[index] != null:
			_slot_uses[index].text = ""
		if used_label != null:
			used_label.visible = false
		if empty_label != null:
			empty_label.visible = true
			empty_label.text = empty_text
		node.tooltip_text = empty_text
		return

	var def: Dictionary = _buildings.get(id, {}) if _buildings.get(id, {}) is Dictionary else {}
	var display_name := String(def.get("display_name", id))
	var name_key := "building." + id
	if I18n.has(name_key):
		display_name = I18n.t(name_key)
	if _slot_names[index] != null:
		_slot_names[index].visible = true
		_slot_names[index].text = display_name
	var icon_path := String(def.get("icon_path", ""))
	if _slot_icons[index] != null:
		if not icon_path.is_empty() and ResourceLoader.exists(icon_path):
			_slot_icons[index].texture = load(icon_path) as Texture2D
		else:
			_slot_icons[index].texture = null
	var cost := int(info.get("cost_cp", 0))
	var base_cost := int(info.get("base_cost_cp", cost))
	var discount := int(info.get("discount", 0))
	if _slot_costs[index] != null:
		_slot_costs[index].text = str(cost)
	if _slot_orbs[index] != null:
		_slot_orbs[index].visible = true
		var orb_file := STYLE_ORB_NORMAL
		if not can_use:
			orb_file = STYLE_ORB_DISABLED
		elif cost == 0 and discount > 0:
			orb_file = STYLE_ORB_FREE
		var orb_style := _style(orb_file)
		if orb_style != null:
			_slot_orbs[index].add_theme_stylebox_override("panel", orb_style)
	var uses_left := int(info.get("uses_remaining", 0))
	var uses_max := int(info.get("uses_max", 0))
	if _slot_uses[index] != null:
		_slot_uses[index].text = "%d/%d" % [uses_left, uses_max]
	var is_used := uses_left <= 0
	if used_label != null:
		used_label.visible = is_used
		used_label.text = I18n.t("battle.blueprint.used")
	if empty_label != null:
		empty_label.visible = false

	# 悬浮说明：名称 / 真实费用（含首轮优惠）/ 本轮剩余机会 / 可用性或操作提示。
	var lines := PackedStringArray()
	lines.append(display_name)
	if discount > 0:
		lines.append(I18n.t("battle.blueprint.tip_cost_discount",
			{"base": base_cost, "cost": cost, "discount": discount}))
	else:
		lines.append(I18n.t("battle.blueprint.tip_cost", {"cost": cost}))
	lines.append(I18n.t("battle.blueprint.tip_uses", {"left": uses_left, "max": uses_max}))
	if can_use:
		lines.append(I18n.t("battle.blueprint.tip_drag"))
	else:
		lines.append(I18n.t("battle.blueprint.reason." + reason))
	node.tooltip_text = "\n".join(lines)


# ===========================================================================
# 输入：按下 → 阈值 → 拖动 → 松手 / 取消（与手牌拖放 / 建筑拖动互斥）
# ===========================================================================
func _on_slot_hover(index: int, on: bool) -> void:
	if index < 0 or index >= _slot_hover.size():
		return
	if _slot_hover[index] == on:
		return
	_slot_hover[index] = on
	if _dragging_id == "":
		_render_slot(index)
		if not _locked and bool(_slot_info(index).get("can_use", false)):
			target_hover.emit(String(_slot_info(index).blueprint_id) if on else "")


func _on_slot_gui_input(event: InputEvent, index: int) -> void:
	if event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		if mb.button_index == MOUSE_BUTTON_LEFT:
			if mb.pressed:
				_begin_press(index, mb.global_position)
				accept_event()
			else:
				if _swallow_release:
					_swallow_release = false
					accept_event()
					return
				_finish_release(mb.global_position)
				accept_event()
			return
		if mb.button_index == MOUSE_BUTTON_RIGHT and mb.pressed:
			if _pressed_id != "" or _dragging_id != "":
				cancel_active(true)
				_swallow_release = true
				accept_event()
			return
	elif event is InputEventMouseMotion:
		var mm := event as InputEventMouseMotion
		if _pressed_id != "" and index == _pressed_slot:
			_advance_motion(mm.global_position)
			if _dragging_id != "" or (mm.button_mask & MOUSE_BUTTON_MASK_LEFT) != 0:
				accept_event()


func _begin_press(index: int, at: Vector2) -> void:
	if _pressed_id != "":
		return
	var info := _slot_info(index)
	var id := String(info.get("blueprint_id", ""))
	if info.is_empty() or bool(info.get("empty", true)) or id.is_empty():
		return
	if _locked or not bool(info.get("can_use", false)):
		var reason := "not_planning" if _locked else String(info.get("reason", "empty_slot"))
		if reason == "no_cp":
			var shake := create_tween()
			for x in [-4.0, 4.0, 0.0]:
				shake.tween_property(_slot_nodes[index], "position:x", x, 0.05)
		slot_rejected.emit(id, reason)
		return
	_pressed_slot = index
	_pressed_id = id
	_press_pos = at
	_drag_probe = "pressed id=%s slot=%d" % [id, index]


func _advance_motion(at: Vector2) -> void:
	if _pressed_id == "":
		return
	if _dragging_id == "":
		if at.distance_to(_press_pos) < DRAG_THRESHOLD:
			return
		_dragging_id = _pressed_id
		_drag_slot = _pressed_slot
		_show_ghost(true)
		drag_started.emit(_dragging_id)
	_move_ghost(at)
	drag_moved.emit(_dragging_id, at)


func _finish_release(at: Vector2) -> void:
	if _dragging_id != "":
		var id := _dragging_id
		_end_drag()
		drag_dropped.emit(id, at)
		return
	# 没越过拖动阈值：仅点了一下，不发命令、不扣资源：
	# 若该槽不可用，_begin_press 已经报过拒绝；这里只清按下态。
	_pressed_slot = -1
	_pressed_id = ""
	_drag_probe = "idle"


func _end_drag() -> void:
	var was_drag := _dragging_id != ""
	_pressed_slot = -1
	_pressed_id = ""
	_dragging_id = ""
	_drag_slot = -1
	_show_ghost(false)
	if not was_drag:
		_drag_probe = "idle"
	for i in SLOT_COUNT:
		_render_slot(i)


## 公开取消入口（右键 / ESC / 拖放阶段切换 / 外部强制取消）。
func cancel_active(notify: bool = true) -> void:
	var had := _dragging_id != "" or _pressed_id != ""
	var id := _dragging_id if _dragging_id != "" else _pressed_id
	_end_drag()
	if notify and had and not id.is_empty():
		drag_cancelled.emit(id)


func is_dragging() -> bool:
	return _dragging_id != ""


func dragging_id() -> String:
	return _dragging_id


func _show_ghost(on: bool) -> void:
	if _ghost == null:
		return
	_ghost.visible = on
	if not on:
		return
	var info := _slot_info(_drag_slot)
	var id := String(info.get("blueprint_id", ""))
	var def: Dictionary = _buildings.get(id, {}) if _buildings.get(id, {}) is Dictionary else {}
	var display_name := String(def.get("display_name", id))
	var name_key := "building." + id
	if I18n.has(name_key):
		display_name = I18n.t(name_key)
	if _ghost_name != null:
		_ghost_name.text = display_name
	if _ghost_icon != null:
		var icon_path := String(def.get("icon_path", ""))
		_ghost_icon.texture = load(icon_path) as Texture2D if not icon_path.is_empty() and ResourceLoader.exists(icon_path) else null
	if _ghost_cost != null:
		var cost := int(info.get("cost_cp", 0))
		_ghost_cost.text = I18n.t("battle.blueprint.ghost_cost", {"cost": cost})


func _move_ghost(at: Vector2) -> void:
	if _ghost == null:
		return
	_ghost.position = at - global_position - _ghost.size * 0.5


# ===========================================================================
# 探针（截图 / --check 只读；实际状态以 Model 的 blueprint_probe 为准）
# ===========================================================================
func probe() -> String:
	var eq := 0
	var used := 0
	var can := 0
	for i in _slots.size():
		var info: Dictionary = _slots[i]
		if info.is_empty() or bool(info.get("empty", true)):
			continue
		eq += 1
		if int(info.get("uses_remaining", 0)) <= 0:
			used += 1
		if bool(info.get("can_use", false)):
			can += 1
	return "slots=%d eq=%d used=%d can=%d drag=%d id=%s locked=%d" % [
		SLOT_COUNT, eq, used, can, 1 if _dragging_id != "" else 0,
		_dragging_id if _dragging_id != "" else "-", 1 if _locked else 0]


func slots_probe() -> String:
	var parts := PackedStringArray()
	for i in SLOT_COUNT:
		var info := _slot_info(i)
		if info.is_empty() or bool(info.get("empty", true)):
			parts.append("%d:-" % i)
			continue
		parts.append("%d:%s:c%d:u%d/%d:%s" % [i, String(info.get("blueprint_id", "")),
			int(info.get("cost_cp", 0)), int(info.get("uses_remaining", 0)),
			int(info.get("uses_max", 0)), String(info.get("reason", ""))])
	return ";".join(parts)


func drag_probe() -> String:
	if _dragging_id != "":
		return "drag=1 id=%s slot=%d" % [_dragging_id, _drag_slot]
	return "drag=0 id=- slot=-"


## 真实渲染探针（图标/名称/费用/次数/已用印章/禁用态/幽灵是否真的显示），只读控件状态，不重算规则。
func render_probe() -> String:
	var parts := PackedStringArray()
	for i in SLOT_COUNT:
		var info := _slot_info(i)
		var id := String(info.get("blueprint_id", ""))
		var empty := info.is_empty() or bool(info.get("empty", true)) or id.is_empty()
		if _slot_nodes[i] == null:
			parts.append("%d:null" % i)
			continue
		if empty:
			var mark := _slot_empty[i].text if _slot_empty[i] != null else ""
			var vis := 1 if _slot_empty[i] != null and _slot_empty[i].visible else 0
			parts.append("%d:empty:mark=%s:visible=%d" % [i, mark, vis])
		else:
			var name_text := _slot_names[i].text if _slot_names[i] != null else ""
			var icon := 1 if _slot_icons[i] != null and _slot_icons[i].texture != null else 0
			var cost := _slot_costs[i].text if _slot_costs[i] != null else ""
			var uses := _slot_uses[i].text if _slot_uses[i] != null else ""
			var used := 1 if _slot_used[i] != null and _slot_used[i].visible else 0
			var state := _slot_view_state[i] if i < _slot_view_state.size() else ""
			parts.append("%d:%s:icon=%d:cost=%s:uses=%s:used=%d:state=%s" % [
				i, name_text, icon, cost, uses, used, state])
	var ghost := 1 if _ghost != null and _ghost.visible else 0
	return "locked=%d ghost=%d | %s" % [1 if _locked else 0, ghost, ";".join(parts)]


func slot_node(index: int) -> Control:
	if index >= 0 and index < _slot_nodes.size():
		return _slot_nodes[index]
	return null
