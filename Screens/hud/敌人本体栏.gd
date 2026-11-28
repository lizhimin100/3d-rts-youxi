extends Control
## 职责：**敌人本体栏**（多敌人 + 《杀戮尖塔》式意图的唯一直观出口）。
##       顶部右侧一排 1~3 个圆形头像：头像上方是意图图标 + 关键数字，头像下方是
##       红底血条 + 数字（带格挡时旁边挂蓝色盾徽），再下面是名字；
##       结算分伤态时名字下面展开紧凑数字分配器 `[−] n [+] [满]`。
## 属于：Screens/hud（屏幕像素层，不跟 3D 镜头缩放）
##
## 纪律：
##   · 布局/尺寸/颜色全部在 `敌人本体栏.tscn` 里（节点名就是契约），本脚本只写文本/贴图/宽度；
##   · 规则一问三不知：意图类型、数值、图标、颜色、文案 key **全部来自 InfoDict**，
##     这里只做 I18n.t 与显示；不许自己 switch 意图类型选图标；
##   · 位置在规划/战斗/结算三态**恒定**（同一个节点、同一组锚点），方便玩家形成空间记忆；
##   · 节点名是"可点击契约"（screens.json 的 click 指 `AllocPlus0` / `AllocConfirm` 等），改名要同步。

## 分配请求（战役战场接线）：delta = ±1；fill = [满]
signal allocate_requested(index: int, delta: int)
signal fill_requested(index: int)

const SLOT_COUNT := 3
const TIP_SCENE_H := 0.0

@onready var _bar: HBoxContainer = $Bar
@onready var _tip: Control = $IntentTip

var _slots: Array[Control] = []
var _intents: Array[Control] = []
var _sig := ""
var _hover_index := -1
var _probe := ""


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	set_anchors_preset(Control.PRESET_FULL_RECT)
	size = get_viewport_rect().size
	get_viewport().size_changed.connect(_on_resized)
	for i in SLOT_COUNT:
		var slot := get_node_or_null("Bar/Slot%d" % i) as Control
		if slot == null:
			continue
		_slots.append(slot)
		var intent := slot.get_node_or_null("Intent") as Control
		_intents.append(intent)
		if intent != null:
			intent.mouse_filter = Control.MOUSE_FILTER_STOP
			intent.mouse_entered.connect(_on_intent_enter.bind(i))
			intent.mouse_exited.connect(_on_intent_exit.bind(i))
		var minus := slot.get_node_or_null("Alloc/Minus") as Button
		var plus := slot.get_node_or_null("Alloc/Plus") as Button
		var fill := slot.get_node_or_null("Alloc/Fill") as Button
		if minus != null:
			minus.pressed.connect(func() -> void: allocate_requested.emit(i, -1))
		if plus != null:
			plus.pressed.connect(func() -> void: allocate_requested.emit(i, 1))
		if fill != null:
			fill.pressed.connect(func() -> void: fill_requested.emit(i))
		_style_static(slot)
	_tip.call("hide_tip")
	visible = false


func _on_resized() -> void:
	size = get_viewport_rect().size


## 静态装饰（圆形环底 + 血条底）在这里兜一次：场景里已经配好，脚本只补默认值。
func _style_static(slot: Control) -> void:
	var amt := slot.get_node_or_null("Alloc/Amount") as Label
	if amt != null:
		amt.text = "0"


# ===========================================================================
# 刷新（战役战场每帧/每 0.1s 调一次）
# ===========================================================================
func apply(enemies: Array, allocation: Dictionary, phase: String) -> void:
	if enemies.is_empty():
		visible = false
		_sig = ""
		return
	visible = true
	var pending := bool(allocation.get("pending", false)) and phase == "allocation"
	var sig := _signature(enemies, allocation, phase)
	if sig == _sig:
		return
	_sig = sig

	for i in _slots.size():
		var slot := _slots[i]
		if i >= enemies.size():
			slot.visible = false
			continue
		var e: Dictionary = enemies[i]
		slot.visible = true
		_apply_slot(slot, i, e, allocation, pending)
	_probe = _build_probe(enemies, allocation, pending)


func _signature(enemies: Array, allocation: Dictionary, phase: String) -> String:
	var parts: Array[String] = [phase, str(allocation.get("pending", false)),
		str(allocation.get("allocated", 0)), str(allocation.get("pool", 0))]
	for e in enemies:
		var d: Dictionary = e
		var it: Dictionary = d.get("intent", {})
		parts.append("%s:%s/%s/%s:%s:%s" % [String(d.get("id", "")), int(d.get("hp", 0)),
			int(d.get("block", 0)), 1 if bool(d.get("alive", true)) else 0,
			String(it.get("id", "")), int(it.get("value", 0))])
	return "|".join(parts)


func _apply_slot(slot: Control, index: int, e: Dictionary, allocation: Dictionary, pending: bool) -> void:
	var alive := bool(e.get("alive", true))
	var hp := int(e.get("hp", 0))
	var max_hp := maxi(int(e.get("max_hp", 1)), 1)
	var block := int(e.get("block", 0))

	# --- 头像 ---
	var portrait := slot.get_node("Portrait") as TextureRect
	var path := String(e.get("portrait", ""))
	if not path.is_empty() and ResourceLoader.exists(path):
		portrait.texture = load(path) as Texture2D
	portrait.modulate = Color(1, 1, 1, 1) if alive else Color(0.42, 0.38, 0.34, 0.75)

	var fallen := slot.get_node_or_null("FallenMark") as Label
	if fallen != null:
		fallen.visible = not alive

	var ring := slot.get_node_or_null("Ring") as Panel
	if ring != null:
		ring.modulate = Color(1, 1, 1, 1) if alive else Color(0.5, 0.45, 0.4, 0.8)

	# --- 血条 ---
	var ratio := clampf(float(hp) / float(max_hp), 0.0, 1.0)
	var hp_fill := slot.get_node("HpBar/Fill") as Control
	var full_w := float(hp_fill.get_parent().size.x) - 4.0
	hp_fill.offset_right = 2.0 + full_w * ratio
	hp_fill.modulate = Color(0.78, 0.27, 0.21, 1.0) if ratio > 0.35 else Color(0.90, 0.32, 0.22, 1.0)
	var hp_text := slot.get_node("HpBar/Text") as Label
	hp_text.text = "%d/%d" % [hp, max_hp]

	# --- 格挡徽 ---
	var badge := slot.get_node_or_null("BlockBadge") as Control
	if badge != null:
		badge.visible = block > 0
		var bl := badge.get_node_or_null("Value") as Label
		if bl != null:
			bl.text = str(block)

	# --- 意图 ---
	var intent: Dictionary = e.get("intent", {})
	var intent_box := slot.get_node("Intent") as Control
	intent_box.visible = alive and not intent.is_empty()
	if intent_box.visible:
		var icon := intent_box.get_node("Icon") as TextureRect
		var ipath := String(intent.get("icon", ""))
		if not ipath.is_empty() and ResourceLoader.exists(ipath):
			icon.texture = load(ipath) as Texture2D
			icon.visible = true
		else:
			icon.visible = false
		var val := intent_box.get_node("Value") as Label
		val.text = String(intent.get("value", ""))
		val.add_theme_color_override("font_color", _color(String(intent.get("color", "#D9B55C"))))

	# --- 名字 ---
	var nm := slot.get_node("Name") as Label
	var name_key := String(e.get("name_key", ""))
	nm.text = I18n.t(name_key) if not name_key.is_empty() else String(e.get("id", ""))
	nm.add_theme_color_override("font_color",
		Color(0.85, 0.78, 0.64, 1.0) if alive else Color(0.48, 0.44, 0.40, 1.0))

	# --- 数字分配器（只有结算分伤态展开）---
	var alloc := slot.get_node_or_null("Alloc") as Control
	if alloc != null:
		alloc.visible = pending and alive
		if alloc.visible:
			var amount := 0
			for r in allocation.get("rows", []):
				var row: Dictionary = r
				if int(row.get("index", -1)) == index:
					amount = int(row.get("amount", 0))
					break
			var amt_label := alloc.get_node("Amount") as Label
			amt_label.text = str(amount)
			amt_label.add_theme_color_override("font_color",
				Color(1.0, 0.86, 0.55, 1.0) if amount > 0 else Color(0.62, 0.58, 0.52, 1.0))
			if ring != null:
				ring.self_modulate = Color(1.0, 0.92, 0.72, 1.0) if amount > 0 else Color(1, 1, 1, 1)


func _build_probe(enemies: Array, allocation: Dictionary, pending: bool) -> String:
	var types: Array[String] = []
	var hp_sum := 0
	var block_sum := 0
	for e in enemies:
		var d: Dictionary = e
		hp_sum += int(d.get("hp", 0))
		block_sum += int(d.get("block", 0))
		var it: Dictionary = d.get("intent", {})
		types.append(String(it.get("type", "-")))
	return "n=%d hp=%d block=%d intents=%s alloc=%s(%d/%d)" % [
		enemies.size(), hp_sum, block_sum, ",".join(types),
		"on" if pending else "off",
		int(allocation.get("allocated", 0)), int(allocation.get("pool", 0))]


func probe_text() -> String:
	return _probe


# ===========================================================================
# 悬停说明（StS 式：头像上方的意图图标 → 极简暖黑暗金浮窗）
# ===========================================================================
func _on_intent_enter(index: int) -> void:
	_hover_index = index
	var enemies: Array = get_meta("enemies", [])
	if index >= enemies.size():
		return
	var e: Dictionary = enemies[index]
	var it: Dictionary = e.get("intent", {})
	if it.is_empty():
		return
	var anchor := _slots[index].get_node("Intent") as Control
	var names: Dictionary = get_meta("unit_names", {})
	_tip.call("show_intent", e, it, anchor.get_global_rect(), names)


func _on_intent_exit(index: int) -> void:
	if _hover_index == index:
		_hover_index = -1
	_tip.call("hide_tip")


## 战役战场把最近一次的敌人数组挂在 meta 上（悬停回调要读它，避免再传一遍）。
func set_enemies_cache(enemies: Array) -> void:
	set_meta("enemies", enemies)


## 单位 id → 显示名（悬停说明里的"豺狼人战士 ×6"要用它）。
func set_unit_names(names: Dictionary) -> void:
	set_meta("unit_names", names)


## 屏幕坐标 → 敌人本体下标（-1 = 没指着谁）。光点拖拽的命中判定只用这一个。
func slot_at_screen(pos: Vector2) -> int:
	for i in _slots.size():
		if not _slots[i].visible or not _slots[i].is_visible_in_tree():
			continue
		if _slots[i].get_global_rect().has_point(pos):
			return i
	return -1


## 战斗开场那一下的意图反馈：图标弹一下 + 一行小字（"盾 +6" / "攻击 +1" / "破甲 ×2"）。
func flash_intent(index: int, ev: Dictionary) -> void:
	if index < 0 or index >= _slots.size():
		return
	var slot := _slots[index]
	var intent := slot.get_node_or_null("Intent") as Control
	if intent != null:
		intent.pivot_offset = intent.size * 0.5
		var t := create_tween()
		t.tween_property(intent, "scale", Vector2(1.32, 1.32), 0.10)
		t.tween_property(intent, "scale", Vector2.ONE, 0.18)
	var kind := String(ev.get("kind", ""))
	var value := int(ev.get("value", 0))
	var text := ""
	match kind:
		"defend":
			text = I18n.t("intent.fx.block", {"n": value})
		"buff":
			text = I18n.t("intent.fx.buff", {"n": value})
		"debuff":
			text = I18n.t("intent.fx.debuff", {"n": value})
		_:
			return
	_spawn_float(slot, text, _color(String(ev.get("color", "#D9B55C"))), 6.0)


# ===========================================================================
# 受击 / 阵亡演出（结算确认后由光点层撞击触发）
# ===========================================================================
func hit(index: int, hp_lost: int, block_absorbed: int, killed: bool) -> void:
	if index < 0 or index >= _slots.size():
		return
	var slot := _slots[index]
	# 头像震动
	var portrait := slot.get_node("Portrait") as Control
	var t := create_tween()
	t.set_trans(Tween.TRANS_SINE)
	t.tween_property(portrait, "position", portrait.position + Vector2(5, -3), 0.05)
	t.tween_property(portrait, "position", portrait.position + Vector2(-4, 2), 0.05)
	t.tween_property(portrait, "position", portrait.position, 0.07)
	# 红色扣血跳字 / 蓝色格挡跳字（先扣盾再扣血，两个数字各说各的）
	if hp_lost > 0:
		_spawn_float(slot, "-%d" % hp_lost, Color(1.0, 0.42, 0.34, 1.0))
	if block_absorbed > 0:
		_spawn_float(slot, I18n.t("intent.fx.block_absorb", {"n": block_absorbed}), Color(0.42, 0.72, 1.0, 1.0),
			30.0 if hp_lost <= 0 else 50.0)
	if killed:
		var t2 := create_tween()
		t2.set_parallel(true)
		t2.tween_property(portrait, "modulate", Color(0.35, 0.32, 0.30, 0.55), 0.45)
		t2.tween_property(portrait, "scale", Vector2(0.86, 0.86), 0.45)
		portrait.pivot_offset = portrait.size * 0.5
		_spawn_float(slot, I18n.t("enemy.fallen"), Color(0.78, 0.72, 0.62, 1.0), 30.0)


func _spawn_float(slot: Control, text: String, color: Color, y_off: float = 30.0) -> void:
	var label := Label.new()
	label.text = text
	label.add_theme_font_size_override("font_size", 16)
	label.add_theme_color_override("font_color", color)
	label.add_theme_color_override("font_shadow_color", Color(0.06, 0.05, 0.04, 0.9))
	label.add_theme_constant_override("shadow_offset_x", 1)
	label.add_theme_constant_override("shadow_offset_y", 2)
	label.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	label.mouse_filter = Control.MOUSE_FILTER_IGNORE
	label.position = Vector2(slot.size.x * 0.5 - 26.0, y_off)
	label.size = Vector2(52, 22)
	slot.add_child(label)
	var t := create_tween()
	t.set_parallel(true)
	t.tween_property(label, "position:y", label.position.y - 26.0, 0.75)
	t.tween_property(label, "modulate:a", 0.0, 0.75).set_delay(0.25)
	t.chain().tween_callback(label.queue_free)


## 光点撞击的目标点（头像圆心，屏幕坐标）。
func slot_center(index: int) -> Vector2:
	if index < 0 or index >= _slots.size() or not _slots[index].visible:
		return Vector2(-1, -1)
	var portrait := _slots[index].get_node("Portrait") as Control
	return portrait.get_global_rect().get_center()


func _color(hex: String) -> Color:
	var c := Color(hex)
	return c if c.a > 0.0 else Color(0.851, 0.710, 0.361, 1.0)
