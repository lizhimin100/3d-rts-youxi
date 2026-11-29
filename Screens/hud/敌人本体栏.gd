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
## 每个槽血条的"流光"补间（按 Fill 节点索引；不用 meta，见 _drain_bar）
var _drain_tweens: Dictionary = {}
var _sig := ""
var _hover_index := -1
## 分伤瞄准中的敌人下标（-1 = 没有）：光点拖到哪个头像上，就只亮那一个环。
var _aim_index := -1
var _probe := ""


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	# 2026-11-28 第 6 棒：敌人本体栏已经**嵌进统一顶栏的 Z4 槽位**（`战役HUD.tscn` 的子节点），
	# 尺寸由容器决定 —— 这里绝不再抢视口大小（那是它以前作为独立全屏层时的做法）。
	for i in SLOT_COUNT:
		var slot := get_node_or_null("Bar/Slot%d" % i) as Control
		if slot == null:
			continue
		_slots.append(slot)
		var intent := slot.get_node_or_null("Intent") as Control
		_intents.append(intent)
		var ring := slot.get_node_or_null("Ring") as Control
		if ring != null:
			ring.pivot_offset = ring.size * 0.5
		if intent != null:
			intent.mouse_filter = Control.MOUSE_FILTER_STOP
			intent.mouse_entered.connect(_on_intent_enter.bind(i))
			intent.mouse_exited.connect(_on_intent_exit.bind(i))
		var minus := slot.get_node_or_null("Alloc/Row/Minus") as Button
		var plus := slot.get_node_or_null("Alloc/Row/Plus") as Button
		var fill := slot.get_node_or_null("Alloc/Row/Fill") as Button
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
	pass


## 静态装饰（圆形环底 + 血条底）在这里兜一次：场景里已经配好，脚本只补默认值。
func _style_static(slot: Control) -> void:
	var amt := slot.get_node_or_null("Alloc/Row/Amount") as Label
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
		parts.append("%s:%s/%s:%s:%s/%s" % [String(d.get("id", "")), int(d.get("hp", 0)),
			1 if bool(d.get("alive", true)) else 0,
			String(it.get("id", "")), int(it.get("value", 0)), int(it.get("towers", 0))])
	return "|".join(parts)


## 血条"流光递减"：沿条子滑到新宽度（0.26s 缓出），而不是瞬间跳一格。
## 旧版把 Tween 塞进节点的 meta：`get_meta(key, null)` 在 Godot 里等价于"没给默认值"，
## 每个槽第一次扣血都会刷一条 `no 'meta' values` 报错。改用本层字典持有，顺手修掉。
func _drain_bar(fill: Control, target_right: float) -> void:
	var old: Variant = _drain_tweens.get(fill, null)
	if old is Tween and (old as Tween).is_valid():
		(old as Tween).kill()
	var t := create_tween()
	_drain_tweens[fill] = t
	t.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
	t.tween_property(fill, "offset_right", target_right, 0.26)


func _apply_slot(slot: Control, index: int, e: Dictionary, allocation: Dictionary, pending: bool) -> void:
	var alive := bool(e.get("alive", true))
	var hp := int(e.get("hp", 0))
	var max_hp := maxi(int(e.get("max_hp", 1)), 1)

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

	# --- 血条（**流光递减**：不是瞬间跳，而是沿条子滑下去）---
	var ratio := clampf(float(hp) / float(max_hp), 0.0, 1.0)
	var hp_fill := slot.get_node("HpBar/Fill") as Control
	var full_w := float(hp_fill.get_parent().size.x) - 4.0
	var target_right := 2.0 + full_w * ratio
	if absf(hp_fill.offset_right - target_right) > 0.5:
		_drain_bar(hp_fill, target_right)
	hp_fill.modulate = Color(0.78, 0.27, 0.21, 1.0) if ratio > 0.35 else Color(0.90, 0.32, 0.22, 1.0)
	var hp_text := slot.get_node("HpBar/Text") as Label
	hp_text.text = "%d/%d" % [hp, max_hp]

	# --- 格挡徽：**永久隐藏** ---
	# 2026-11-28 第 6 棒：defend 意图不再往本体上写隐形数字，而是战场上的塔实体。
	# 节点留在场景里只是为了不破坏旧 .tscn 引用，代码里一律不显示。
	var badge := slot.get_node_or_null("BlockBadge") as Control
	if badge != null:
		badge.visible = false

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
	var enemy_vars := _vars("enemy", String(e.get("id", "")))
	nm.text = I18n.t(name_key) if not name_key.is_empty() else String(e.get("id", ""))
	# 敌人本体说明：ui.csv 的 enemy.<id>.desc，悬停头像/名字时给玩家看（带 {max_hp}/{threat} 变量）
	var desc_key := String(e.get("desc_key", ""))
	if not desc_key.is_empty():
		var desc := I18n.tc(desc_key, enemy_vars)
		nm.tooltip_text = desc
		var portrait_node := slot.get_node_or_null("Portrait") as Control
		if portrait_node != null:
			portrait_node.tooltip_text = desc
	nm.add_theme_color_override("font_color",
		Color(0.85, 0.78, 0.64, 1.0) if alive else Color(0.48, 0.44, 0.40, 1.0))

	# --- 数字分配器（只有结算分伤态展开）---
	var alloc := slot.get_node_or_null("Alloc") as Control
	var nm_row := slot.get_node_or_null("Name") as Control
	var amount_now := 0
	if alloc != null:
		alloc.visible = pending and alive
		if nm_row != null and alloc.visible:
			nm_row.visible = false          # 名字与分配器共用一行：分伤时只留分配器
		if alloc.visible:
			var amount := 0
			for r in allocation.get("rows", []):
				var row: Dictionary = r
				if int(row.get("index", -1)) == index:
					amount = int(row.get("amount", 0))
					break
			amount_now = amount
			var amt_label := alloc.get_node("Row/Amount") as Label
			amt_label.text = str(amount)
			amt_label.add_theme_color_override("font_color",
				Color(1.0, 0.86, 0.55, 1.0) if amount > 0 else Color(0.62, 0.58, 0.52, 1.0))
	if nm_row != null and (alloc == null or not alloc.visible):
		nm_row.visible = true
	if ring != null:
		# 只改颜色：缩放由 set_aim_target 的 Tween 独占（否则 10Hz 刷新会把脉冲按回去）
		ring.self_modulate = _ring_color(index, amount_now)


func _build_probe(enemies: Array, allocation: Dictionary, pending: bool) -> String:
	var types: Array[String] = []
	var hp_sum := 0
	var tower_sum := 0
	for e in enemies:
		var d: Dictionary = e
		hp_sum += int(d.get("hp", 0))
		var it: Dictionary = d.get("intent", {})
		tower_sum += int(it.get("towers", 0))
		types.append(String(it.get("type", "-")))
	return "n=%d hp=%d towers=%d intents=%s alloc=%s(%d/%d)" % [
		enemies.size(), hp_sum, tower_sum, ",".join(types),
		"on" if pending else "off",
		int(allocation.get("allocated", 0)), int(allocation.get("pool", 0))]


func probe_text() -> String:
	return _probe


## 环色：瞄准中的目标 > 已分配 > 默认。三个状态一眼可分，且只用 self_modulate（不动布局）。
func _ring_color(index: int, amount: int) -> Color:
	if index == _aim_index:
		return Color(1.0, 0.88, 0.46, 1.0)
	return Color(1.0, 0.92, 0.72, 1.0) if amount > 0 else Color(1, 1, 1, 1)


## 分伤瞄准：光点拖到 / 拾起到哪个头像上，就把那个环点亮（-1 = 全部熄）。
## 只改环的颜色与微缩放，不参与任何规则判定（命中判定仍在 `slot_at_screen`）。
func set_aim_target(index: int) -> void:
	var idx := index if index >= 0 and index < _slots.size() else -1
	if idx == _aim_index:
		return
	_aim_index = idx
	for i in _slots.size():
		var ring := _slots[i].get_node_or_null("Ring") as Control
		if ring == null:
			continue
		ring.pivot_offset = ring.size * 0.5
		var amount := 0
		var alloc := _slots[i].get_node_or_null("Alloc") as Control
		if alloc != null and alloc.visible:
			var amt := alloc.get_node_or_null("Row/Amount") as Label
			amount = int(amt.text) if amt != null else 0
		ring.self_modulate = _ring_color(i, amount)
		var tw := create_tween()
		tw.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
		tw.tween_property(ring, "scale", Vector2.ONE * (1.10 if i == _aim_index else 1.0), 0.10)


## 分伤态是否正指着某个敌人（自检读它，避免只看颜色猜）。
func aim_target() -> int:
	return _aim_index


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
	_tip.call("show_intent", e, it, anchor.get_global_rect(), names, _vars("intent", String(it.get("id", ""))))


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


## 文案变量上下文（战役战场加载数据时建好）：意图浮窗里的 {count}/{intent_value}/{enemy.max_hp} 靠它。
func set_text_vars(vars: Dictionary) -> void:
	set_meta("text_vars", vars)


func _vars(kind: String, id: String) -> Dictionary:
	var all: Dictionary = get_meta("text_vars", {})
	var bucket: Dictionary = all.get(kind, {})
	return bucket.get(id, {})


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
## 一次撞击 = 震位 + 白闪 + 红跳字（+ 先扣盾的蓝跳字）；HP 归零则碎成碎片淡出。
func hit(index: int, hp_lost: int, block_absorbed: int, killed: bool) -> void:
	if index < 0 or index >= _slots.size():
		return
	var slot := _slots[index]
	# 头像震动（三下，幅度递减）
	var portrait := slot.get_node("Portrait") as Control
	var t := create_tween()
	t.set_trans(Tween.TRANS_SINE)
	t.tween_property(portrait, "position", portrait.position + Vector2(6, -4), 0.05)
	t.tween_property(portrait, "position", portrait.position + Vector2(-5, 3), 0.05)
	t.tween_property(portrait, "position", portrait.position + Vector2(3, -1), 0.05)
	t.tween_property(portrait, "position", portrait.position, 0.07)
	# 白闪：整格盖一层白，迅速退掉（"被打实了"的第一反应）
	_flash_white(slot)
	# 红色扣血跳字 / 蓝色格挡跳字（先扣盾再扣血，两个数字各说各的）
	if hp_lost > 0:
		_spawn_float(slot, "-%d" % hp_lost, Color(1.0, 0.42, 0.34, 1.0), 22.0, 20)
	if block_absorbed > 0:
		_spawn_float(slot, I18n.t("intent.fx.block_absorb", {"n": block_absorbed}),
			Color(0.42, 0.72, 1.0, 1.0), 44.0 if hp_lost <= 0 else 58.0)
	if killed:
		_shatter(slot, portrait)


## 白闪：一格白色矩形，0.16s 内退到 0（不挡输入、不进布局）。
func _flash_white(slot: Control) -> void:
	var flash := ColorRect.new()
	flash.color = Color(1, 1, 1, 0.85)
	flash.mouse_filter = Control.MOUSE_FILTER_IGNORE
	flash.position = Vector2(8, 20)
	flash.size = Vector2(56, 56)
	slot.add_child(flash)
	var t := create_tween()
	t.tween_property(flash, "color:a", 0.0, 0.16)
	t.tween_callback(flash.queue_free)


## 阵亡：头像压暗缩一圈 + 碎片四散 + "已倒下"。
func _shatter(slot: Control, portrait: Control) -> void:
	portrait.pivot_offset = portrait.size * 0.5
	var t2 := create_tween()
	t2.set_parallel(true)
	t2.tween_property(portrait, "modulate", Color(0.35, 0.32, 0.30, 0.35), 0.5)
	t2.tween_property(portrait, "scale", Vector2(0.84, 0.84), 0.5)
	# 碎片：8 块暖金/暗红小方，向外飞散并淡出
	for i in 8:
		var shard := ColorRect.new()
		shard.color = Color(0.85, 0.62, 0.32, 0.95) if i % 2 == 0 else Color(0.72, 0.26, 0.20, 0.95)
		shard.mouse_filter = Control.MOUSE_FILTER_IGNORE
		var s := 5.0 + float(i % 3) * 2.0
		shard.size = Vector2(s, s)
		shard.position = Vector2(36.0, 48.0)
		slot.add_child(shard)
		var ang := TAU * float(i) / 8.0 + 0.3
		var dist := 26.0 + float(i % 4) * 9.0
		var st := create_tween()
		st.set_parallel(true)
		st.tween_property(shard, "position",
			shard.position + Vector2(cos(ang), sin(ang)) * dist, 0.42) \
			.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
		st.tween_property(shard, "modulate:a", 0.0, 0.42)
		st.tween_property(shard, "rotation", float(i) * 0.7, 0.42)
		st.chain().tween_callback(shard.queue_free)
	_spawn_float(slot, I18n.t("enemy.fallen"), Color(0.78, 0.72, 0.62, 1.0), 26.0, 15)


func _spawn_float(slot: Control, text: String, color: Color, y_off: float = 30.0,
		font_size: int = 16) -> void:
	var label := Label.new()
	label.text = text
	label.add_theme_font_size_override("font_size", font_size)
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
