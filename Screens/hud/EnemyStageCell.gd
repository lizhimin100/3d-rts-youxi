extends Control
## 职责：**右侧敌人舞台里的一格**（一名敌人本体）。
##       居中大号圆形暗金边框头像 + 正下方血条与数值 + 名字；
##       血条下面是意图气泡（`EnemyIntentBubble`），结算分伤态时名字下方展开数字分配器。
## 属于：Screens/hud（屏幕像素层，不跟 3D 镜头缩放）
##
## 纪律：
##   · 布局/尺寸/颜色全部在 `EnemyStageCell.tscn` 里（节点名就是契约），本脚本只写文本/贴图/宽度；
##   · 规则一问三不知：意图类型、数值、图标、颜色、文案 key **全部来自 InfoDict**；
##   · 气泡短句**严禁数字**：只渲染 `bubble_text_key`；真实数值只出现在悬停的 `action_desc_key`；
##   · 只有 1 名敌人时（`single=true`）分配器整块隐藏 —— 点数已在 Model 里预填满，直接轰击。

signal allocate_requested(index: int, delta: int)
signal fill_requested(index: int)
## 模式 A：点敌人头像 = 把当前框选的光团全部打给它（列表为空时只做悬停说明）。
signal avatar_clicked(index: int)
signal bubble_hovered(rect: Rect2, action_text: String)
signal bubble_unhovered
## BATON_7：头像热区 → 连环说明（Level 1 行动+状态 / Level 2 兵种·塔·状态卡）。
signal chain_hovered(rect: Rect2, payload: Dictionary)
signal chain_left

const SLOT_INDEX := 0
## 受击白闪用**柔边径向光**（不是方块）：旧实现 188px 的 ColorRect 会在头像上
## 拍出一块白色方卡，0.18 秒虽短但每一击都看得见。纹理由 enemy_hit_flash.svg 提供。
const HIT_FLASH := preload("res://Content/ui/fx/enemy_hit_flash.svg")
## 砸落/回弹/气泡弹出的所有时长与倍率都在这里取，脚本里不写死动效数。
const Juice := preload("res://Screens/world/art/juice_config.gd")
const TooltipData := preload("res://Screens/hud/TooltipData.gd")
const StatusStrip := preload("res://Screens/hud/status_strip.gd")

@onready var _drop_root: Control = $DropRoot
@onready var _crack: TextureRect = $DropRoot/Crack
@onready var _impact: TextureRect = $DropRoot/ImpactFlash
@onready var _glow: Panel = $DropRoot/Glow
@onready var _ring: Panel = $DropRoot/Ring
@onready var _portrait: TextureRect = $DropRoot/Portrait
@onready var _hp_fill: Control = $DropRoot/HpBar/Fill
@onready var _hp_text: Label = $DropRoot/HpBar/Text
@onready var _name: Label = $DropRoot/Name
@onready var _alloc: PanelContainer = $DropRoot/Alloc
@onready var _alloc_amount: Label = $DropRoot/Alloc/Row/Amount
@onready var _bubble: Control = $Bubble
@onready var _avatar_hover: Control = $DropRoot/AvatarHover
var _status_strip: Control = null

var _sig := ""
var _index := 0
var _drain_tween: Tween = null
## BATON_11：头像在 DropRoot 里的**固定基准坐标**（_ready 时缓存，永不随震动改写）。
var _portrait_home := Vector2.ZERO
## 当前受击震动 Tween：连击时先 kill 旧的，结束强制写回 _portrait_home。
var _shake_tween: Tween = null
var _unit_names: Dictionary = {}
var _text_vars: Dictionary = {}
## BATON_7：最近一次 apply 的敌人行（头像悬停时拼连环说明用）
var _last_enemy: Dictionary = {}
## 连环说明的数据上下文：unit_defs / star_tiers / status_meta（战役战场一次性注入）
var _chain_ctx: Dictionary = {}
## 头像说明的缓存：同一份 apply 数据每帧被 hover 复检时不要重复拼数组/查 I18n
var _chain_sig := ""
var _chain_cache: Dictionary = {}
## 砸落演出期间气泡先不出来（落地稳住后才弹）；`apply` 每 0.1s 刷新时也要尊重它。
var _bubble_ready := true
## 气泡当前所处阶段：planning / battle / allocation（只在跨阶段时触发一次淡出/重弹）。
var _bubble_phase := ""


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	# 固定基准坐标：场景里 Portrait 的初始位置只在这里读一次，之后震动绝不改它。
	_portrait_home = _portrait.position
	_crack.visible = false
	_alloc.visible = false
	_bubble.visible = false
	_bubble.connect("hovered", _on_bubble_hovered)
	_bubble.connect("unhovered", _on_bubble_unhovered)
	_status_strip = StatusStrip.new()
	_status_strip.name = "StatusStrip"
	_status_strip.position = Vector2(16, _ring.position.y + _ring.size.y + 2.0)
	_status_strip.size = Vector2(0, 20)
	_status_strip.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_drop_root.add_child(_status_strip)
	_status_strip.visible = false
	_avatar_hover.mouse_filter = Control.MOUSE_FILTER_STOP
	_avatar_hover.mouse_entered.connect(_on_avatar_enter)
	_avatar_hover.mouse_exited.connect(_on_avatar_exit)
	var minus := get_node_or_null("DropRoot/Alloc/Row/Minus") as Button
	var plus := get_node_or_null("DropRoot/Alloc/Row/Plus") as Button
	var fill := get_node_or_null("DropRoot/Alloc/Row/Fill") as Button
	if minus != null:
		minus.pressed.connect(func() -> void: allocate_requested.emit(_index, -1))
	if plus != null:
		plus.pressed.connect(func() -> void: allocate_requested.emit(_index, 1))
	if fill != null:
		fill.pressed.connect(func() -> void: fill_requested.emit(_index))
		fill.text = I18n.t("alloc.whole")
	_alloc_amount.text = "0"
	_avatar_hover.gui_input.connect(_on_avatar_input)


func setup_bubble(visuals: Dictionary) -> void:
	if _bubble.has_method("setup"):
		_bubble.call("setup", visuals)


func set_unit_names(names: Dictionary) -> void:
	_unit_names = names


func set_text_vars(vars: Dictionary) -> void:
	_text_vars = vars


## 连环说明的数据上下文（战役战场在数据加载完后注入一次；头像悬停时只做拼装）。
func set_chain_context(ctx: Dictionary) -> void:
	_chain_ctx = ctx if ctx is Dictionary else {}


func _on_avatar_enter() -> void:
	if _last_enemy.is_empty() or not bool(_last_enemy.get("alive", true)):
		return
	var payload := chain_payload()
	if payload.is_empty():
		return
	chain_hovered.emit(_ring.get_global_rect(), payload)


func _on_avatar_exit() -> void:
	chain_left.emit()


## 头像悬停的完整说明：Level 1 = 本回合具体行动（真实数值）+ 自身状态；
## Level 2 = 意图涉及的兵种 / 塔迷你情报卡 + 强化/负面状态说明卡。
func chain_payload() -> Dictionary:
	if _chain_sig == _sig and not _chain_cache.is_empty():
		return _chain_cache
	var e := _last_enemy
	if e.is_empty() or not bool(e.get("alive", true)):
		return {}
	var intent: Dictionary = e.get("intent", {})
	var meta: Dictionary = _chain_ctx.get("status_meta", {})
	var defs: Dictionary = _chain_ctx.get("unit_defs", {})
	var tiers: Dictionary = _chain_ctx.get("star_tiers", {})
	var hp := int(e.get("hp", 0))
	var max_hp := maxi(int(e.get("max_hp", 1)), 1)
	var threat := int(e.get("threat", 0))
	var rows: Array = []
	var notes: Array = []
	for st in intent.get("apply_statuses", []):
		var row: Dictionary = st
		var sid := String(row.get("status_id", ""))
		if sid.is_empty():
			continue
		var target := String(row.get("target", ""))
		var stacks := int(row.get("stacks", 1))
		if target != "player_army":
			rows.append(TooltipData.status_row(sid, stacks, target, meta))
		notes.append(TooltipData.status_note(sid, stacks, target, meta))
	var block := int(e.get("block", 0))
	if block > 0:
		rows.append({
			"name": I18n.t("tooltip.enemy.block"),
			"stacks": block,
			"desc": I18n.t("tooltip.enemy.block_desc", {"cap": int(e.get("block_cap", 0))}),
			"tone": "buff",
		})
	var cards: Array = []
	for u in intent.get("spawn_units", []):
		var row: Dictionary = u
		var uid := String(row.get("unit_id", ""))
		if uid.is_empty():
			continue
		cards.append(TooltipData.unit_card(uid, int(row.get("star", 1)), int(row.get("count", 0)),
			defs, tiers, _vars("unit", uid)))
	for t in intent.get("spawn_towers", []):
		var row: Dictionary = t
		var uid := String(row.get("unit_id", ""))
		if uid.is_empty():
			continue
		cards.append(TooltipData.unit_card(uid, int(row.get("star", 1)), int(row.get("count", 0)),
			defs, tiers, _vars("unit", uid)))
	var vars := {"hp": hp, "max": max_hp, "threat": threat}
	var payload := {
		"source": "enemy",
		"dir": -1,
		"title_key": String(e.get("name_key", "")),
		"title": String(e.get("id", "")),
		"title_vars": vars,
		"subtitle_key": "tooltip.enemy.subtitle",
		"l1_blocks": [
			{"header_key": "tooltip.enemy.action_title", "text": _action_text(intent)},
			{"header_key": "tooltip.enemy.status_title", "rows": rows,
				"empty_key": "tooltip.enemy.no_status"},
		],
		"l2_title_key": "tooltip.enemy.l2_title",
		"l2_cards": cards,
		"l2_notes": notes,
	}
	_chain_sig = _sig
	_chain_cache = payload
	return payload


## 每 0.1s 由舞台调一次；`sig` 没变就整格不重画。
func apply(index: int, e: Dictionary, allocation: Dictionary, pending: bool, single: bool,
		phase: String = "planning") -> void:
	_index = index
	var alive := bool(e.get("alive", true))
	var hp := int(e.get("hp", 0))
	var max_hp := maxi(int(e.get("max_hp", 1)), 1)
	var intent: Dictionary = e.get("intent", {})
	_last_enemy = e
	# 状态也要进签名：BATON_9 的本体状态会在不换意图、不掉血时变化（调试钩子 / 回合结算），
	# 少了这一段，血条旁的状态图标条会停在上一帧。
	var st_sig := ""
	for raw in e.get("statuses", []):
		var st: Dictionary = raw
		st_sig += "%s:%d," % [String(st.get("id", "")), int(st.get("stacks", 0))]
	var sig := "%s:%d/%d:%d:%s:%s:%s:%s:%s" % [String(e.get("id", "")), hp, max_hp,
		1 if alive else 0, String(intent.get("id", "")), str(pending), str(single), phase, st_sig]
	if sig == _sig:
		return
	_sig = sig

	# --- 头像 ---
	var path := String(e.get("portrait", ""))
	if not path.is_empty() and ResourceLoader.exists(path):
		_portrait.texture = load(path) as Texture2D
	_portrait.modulate = Color(1, 1, 1, 1) if alive else Color(0.44, 0.40, 0.36, 0.72)
	_ring.modulate = Color(1, 1, 1, 1) if alive else Color(0.55, 0.50, 0.44, 0.80)
	_glow.modulate = Color(1, 1, 1, 1) if alive else Color(0.55, 0.50, 0.44, 0.70)
	var fallen := get_node_or_null("DropRoot/FallenMark") as Label
	if fallen != null:
		fallen.visible = not alive

	# --- 血条（流光递减）---
	var ratio := clampf(float(hp) / float(max_hp), 0.0, 1.0)
	var full_w := float(_hp_fill.get_parent().size.x) - 4.0
	var target_right := 2.0 + full_w * ratio
	if absf(_hp_fill.offset_right - target_right) > 0.5:
		_drain_bar(target_right)
	_hp_fill.modulate = Color(0.78, 0.27, 0.21, 1.0) if ratio > 0.35 else Color(0.92, 0.33, 0.22, 1.0)
	_hp_text.text = "%d/%d" % [hp, max_hp]

	# --- 名字 ---
	var name_key := String(e.get("name_key", ""))
	_name.text = I18n.t(name_key) if not name_key.is_empty() else String(e.get("id", ""))
	var desc_key := String(e.get("desc_key", ""))
	if not desc_key.is_empty():
		var desc := I18n.tc(desc_key, _vars("enemy", String(e.get("id", ""))))
		_name.tooltip_text = desc
		_portrait.tooltip_text = desc

	# --- 分配器（2026-12-05 BATON_8：单/多敌**都常驻**，不再有"预填满所以隐藏"的特殊态）---
	var show_alloc := pending and alive
	_alloc.visible = show_alloc
	if show_alloc:
		var amount := 0
		for r in allocation.get("rows", []):
			var row: Dictionary = r
			if int(row.get("index", -1)) == index:
				amount = int(row.get("amount", 0))
				break
		_alloc_amount.text = str(amount)
		_alloc_amount.add_theme_color_override("font_color",
			Color(1.0, 0.86, 0.55, 1.0) if amount > 0 else Color(0.62, 0.58, 0.52, 1.0))
	_name.visible = alive

	# --- 意图气泡（BATON_9：规划期全程常驻，只有切战斗才淡出）---
	var bkey := String(intent.get("bubble_text_key", ""))
	if phase == "battle":
		# 规划 → 战斗：平滑淡出一次；战斗期不再重画。
		if _bubble_phase != "battle":
			_bubble_phase = "battle"
			_bubble.call("fade_out", 0.28)
	elif phase == "allocation":
		_bubble_phase = "allocation"
		_bubble.call("hide_bubble")
	elif alive and not intent.is_empty() and _bubble_ready and not pending and not bkey.is_empty():
		_bubble_phase = "planning"
		var bubble_text := I18n.t(bkey)
		# 意图专有名字（战吼 / 铁壁誓言…）与效果载荷解耦；名字放在气泡第一行。
		var intent_name_key := String(intent.get("intent_name_key", ""))
		if not intent_name_key.is_empty():
			bubble_text = "%s\n%s" % [I18n.t(intent_name_key), bubble_text]
		var action := _action_text(intent)
		_bubble.call("show_intent", bubble_text, intent.get("categories", []), action)
	else:
		_bubble_phase = phase
		_bubble.call("hide_bubble")

	_sync_status_rail(e.get("statuses", []))


func _action_text(intent: Dictionary) -> String:
	var key := String(intent.get("action_desc_key", ""))
	if key.is_empty():
		return ""
	var vars := _vars("intent", String(intent.get("id", ""))).duplicate()
	var units: Array = intent.get("spawn_units", [])
	if not units.is_empty():
		var u: Dictionary = units[0]
		var uid := String(u.get("unit_id", ""))
		vars["unit_name"] = _unit_name(uid)
		vars["count"] = int(u.get("count", 0))
		var all_names: Array[String] = []
		var total := 0
		for row in units:
			var d: Dictionary = row
			all_names.append("%s ×%d" % [_unit_name(String(d.get("unit_id", ""))), int(d.get("count", 0))])
			total += int(d.get("count", 0))
		vars["units"] = "、".join(all_names)
		vars["n"] = total
	var towers: Array = intent.get("spawn_towers", [])
	if not towers.is_empty():
		var t: Dictionary = towers[0]
		var tid := String(t.get("unit_id", ""))
		vars["tower_name"] = _unit_name(tid)
		var tower_total := 0
		for row in towers:
			tower_total += int((row as Dictionary).get("count", 0))
		vars["tower_count"] = tower_total
		vars["towers"] = tower_total
	var statuses: Array = intent.get("apply_statuses", [])
	if not statuses.is_empty():
		var st: Dictionary = statuses[0]
		vars["status_name"] = I18n.t("status." + String(st.get("status_id", "")) + ".name")
		vars["stacks"] = int(st.get("stacks", 1))
	return I18n.tc(key, vars)


func _unit_name(uid: String) -> String:
	var key := "unit." + uid
	if I18n.has(key):
		return I18n.t(key)
	return String(_unit_names.get(uid, uid))


func _vars(kind: String, id: String) -> Dictionary:
	var bucket: Dictionary = _text_vars.get(kind, {})
	return bucket.get(id, {})


## 本体 Buff / Debuff 图标（力量/敏捷/虚弱/力竭/脆弱/易伤）：血条上沿一排，0 层不画。
func _sync_status_rail(statuses: Array) -> void:
	if _status_strip == null:
		return
	_status_strip.call("apply", statuses, _chain_ctx.get("status_meta", {}))
	_status_strip.position.x = (size.x - _status_strip.size.x) * 0.5


func status_count() -> int:
	return int(_status_strip.call("count")) if _status_strip != null else 0


func _drain_bar(target_right: float) -> void:
	if _drain_tween != null and _drain_tween.is_valid():
		_drain_tween.kill()
	_drain_tween = create_tween()
	_drain_tween.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
	_drain_tween.tween_property(_hp_fill, "offset_right", target_right, 0.26)


func _on_bubble_hovered(rect: Rect2, action_text: String) -> void:
	bubble_hovered.emit(rect, action_text)


func _on_bubble_unhovered() -> void:
	bubble_unhovered.emit()


# ===========================================================================
# 开战砸落 / 受击演出（舞台脚本调用）
# ===========================================================================
func set_drop_offset(y: float) -> void:
	_drop_root.position.y = y


func set_bubble_ready(on: bool) -> void:
	if on == _bubble_ready:
		return
	_bubble_ready = on
	_sig = ""          # 强制下一帧重画（把气泡补出来 / 收起来）
	if not on:
		_bubble.call("hide_bubble")


## 落地稳住后，气泡"弹"出来一下（不是硬切）。
func pop_bubble() -> void:
	_bubble.pivot_offset = Vector2(_bubble.size.x * 0.5, 0.0)
	var from := Juice.enemy_bubble_pop_scale()
	_bubble.scale = Vector2(from, from)
	_bubble.modulate.a = 0.0
	var tw := create_tween()
	tw.set_parallel(true)
	tw.set_trans(Tween.TRANS_BACK).set_ease(Tween.EASE_OUT)
	tw.tween_property(_bubble, "scale", Vector2.ONE, Juice.enemy_bubble_pop_sec())
	tw.tween_property(_bubble, "modulate:a", 1.0, Juice.enemy_bubble_fade_sec())


func crack_node() -> Control:
	return _crack


func bubble_open() -> bool:
	return bool(_bubble.call("is_open"))


func bubble_alpha() -> float:
	return float(_bubble.call("alpha")) if _bubble.visible else 0.0


func set_aim(on: bool) -> void:
	_ring.self_modulate = Color(1.0, 0.88, 0.46, 1.0) if on else Color(1, 1, 1, 1)
	_ring.pivot_offset = _ring.size * 0.5
	var tw := create_tween()
	tw.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	tw.tween_property(_ring, "scale", Vector2.ONE * (1.06 if on else 1.0), 0.10)


func crack_visible(on: bool) -> void:
	_crack.visible = on
	if not on:
		_impact.visible = false
		_impact.modulate.a = 0.0


## 触底那一下的暖金爆闪：从冲击点（头像底座正中）向外炸开一圈光，0.2s 内收干净。
## 画在裂痕之上、头像之下（z 序在 tscn 里定死），所以只照亮"地面"，不会糊住脸。
func impact_flash(duration: float, scale_to: float) -> void:
	_impact.visible = true
	_impact.pivot_offset = _impact.size * 0.5
	var from := Juice.enemy_flash_from_scale()
	_impact.scale = Vector2(from, from)
	_impact.modulate.a = 0.0
	var tw := create_tween()
	tw.set_parallel(true)
	tw.tween_property(_impact, "modulate:a", 1.0, Juice.enemy_flash_in_sec())
	tw.tween_property(_impact, "scale", Vector2(scale_to, scale_to), duration) \
		.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
	tw.chain().tween_property(_impact, "modulate:a", 0.0, duration * Juice.enemy_flash_fade_ratio())
	tw.chain().tween_callback(func() -> void:
		_impact.visible = false
		_impact.modulate.a = 0.0)


## 触底那一下的"沉重棋子落纸"：底座整体压扁 5% 再弹回（只动 DropRoot 的 scale）。
func land_bounce() -> void:
	_drop_root.pivot_offset = Vector2(size.x * 0.5, size.y * 0.78)
	_drop_root.scale = Vector2(Juice.enemy_land_squash_x(), Juice.enemy_land_squash_y())
	var tw := create_tween()
	tw.set_trans(Tween.TRANS_BACK).set_ease(Tween.EASE_OUT)
	tw.tween_property(_drop_root, "scale", Vector2.ONE, Juice.enemy_land_bounce_sec())


func crack_rect() -> Rect2:
	return _crack.get_global_rect()


func avatar_rect() -> Rect2:
	return _ring.get_global_rect()


## 受击震动（BATON_11 根治漂移）：
##   ① 先杀掉上一段 Tween —— 连击时 base 绝不会取到"半路偏移"的位置；
##   ② 永远以 `_portrait_home` 为原点叠加随机偏移；
##   ③ 结束回调强制写回基准（误差 == 0.0）。
func shuffle_avatar(amp: float, duration: float) -> void:
	if _shake_tween != null and _shake_tween.is_valid():
		_shake_tween.kill()
	_portrait.position = _portrait_home
	if amp <= 0.01 or duration <= 0.0:
		return
	var tw := create_tween()
	var steps := 5
	for i in steps:
		var k := 1.0 - float(i) / float(steps)
		var dx := amp * k * (1.0 if i % 2 == 0 else -1.0)
		tw.tween_property(_portrait, "position",
			_portrait_home + Vector2(dx, -amp * 0.35 * k), duration / float(steps))
	tw.tween_property(_portrait, "position", _portrait_home, 0.06)
	tw.tween_callback(func() -> void: _portrait.position = _portrait_home)
	_shake_tween = tw


## 头像当前位置与固定基准的像素距离（--check 的归位断言读它）。
func avatar_offset() -> float:
	if not is_instance_valid(_portrait):
		return -1.0
	return _portrait.position.distance_to(_portrait_home)


## 单颗光团命中：极短的一声"叮"——小幅震位 + 一点白 + 几粒金星。
## 真正的"重击"（大跳字 / 强白闪 / 大爆裂）留给一整轮齐射结束的 hit(big=true)，
## 否则 32 颗光团会连着闪 1.6 秒，读起来是癫痫而不是打击感。
func orb_hit() -> void:
	shuffle_avatar(Juice.alloc_hit_shake_amp(), 0.12)
	_flash_white(Juice.alloc_hit_flash_alpha(), Juice.alloc_hit_flash_sec() * 0.6)
	_burst(Juice.alloc_hit_burst_particles())
	_spawn_ring(Color(1.0, 0.86, 0.52, 1.0), 0.24, 1.0)


## 一轮齐射命中这名敌人：震位 + 白闪 + 大号粗描边跳字 + 金色爆裂；HP 归零则碎裂消散。
func hit(hp_lost: int, killed: bool, big: bool = true) -> void:
	if big:
		shuffle_avatar(Juice.alloc_hit_shake_big_amp(), 0.28)
		_flash_white(Juice.alloc_hit_flash_big_alpha(), Juice.alloc_hit_flash_sec())
		_burst(Juice.alloc_hit_burst_big_particles())
		_spawn_ring(Color(1.0, 0.9, 0.66, 1.0), 0.36, 1.8)
	else:
		orb_hit()
	if hp_lost > 0:
		_spawn_float("-%d" % hp_lost, Color(1.0, 0.44, 0.35, 1.0), 26.0,
			Juice.alloc_hit_float_size(), Juice.alloc_hit_float_outline())
	if killed:
		_shatter()


## 白闪（柔边径向光；旧实现是方块，已在 BATON_5 修掉）。alpha / 时长走 juice。
func _flash_white(alpha: float = -1.0, dur: float = -1.0) -> void:
	var a := Juice.alloc_hit_flash_big_alpha() if alpha < 0.0 else alpha
	var d := Juice.alloc_hit_flash_sec() if dur < 0.0 else dur
	var flash := TextureRect.new()
	flash.texture = HIT_FLASH
	flash.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
	flash.stretch_mode = TextureRect.STRETCH_SCALE
	flash.size = _ring.size * 1.18
	flash.position = _ring.position - _ring.size * 0.09
	flash.modulate = Color(1, 1, 1, clampf(a, 0.0, 1.0))
	flash.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_drop_root.add_child(flash)
	var tw := create_tween()
	tw.tween_property(flash, "modulate:a", 0.0, d)
	tw.tween_callback(flash.queue_free)


## 金色爆裂粒子：从圆心向外溅射（数量/速度/时长全部读 juice）。
func _burst(count: int) -> void:
	if count <= 0:
		return
	var speed := Juice.alloc_hit_burst_speed()
	var life := Juice.alloc_hit_burst_sec()
	var center := _ring.position + _ring.size * 0.5
	for i in count:
		var dot := ColorRect.new()
		dot.color = Color(1.0, 0.86, 0.50, 0.95) if i % 3 else Color(1.0, 0.97, 0.86, 1.0)
		dot.mouse_filter = Control.MOUSE_FILTER_IGNORE
		var s := 3.0 + float(i % 4) * 1.6
		dot.size = Vector2(s, s)
		dot.position = center
		_drop_root.add_child(dot)
		var ang := TAU * float(i) / float(maxi(count, 1)) + 0.37
		var dist := speed * (0.45 + float(i % 5) * 0.14)
		var tw := create_tween()
		tw.set_parallel(true)
		tw.tween_property(dot, "position", center + Vector2(cos(ang), sin(ang)) * dist, life) \
			.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
		tw.tween_property(dot, "modulate:a", 0.0, life)
		tw.chain().tween_callback(dot.queue_free)


## 命中处的暖金冲击环（画在最上层，短促扩散）。
func _spawn_ring(color: Color, life: float, scale: float) -> void:
	var ring := Panel.new()
	ring.mouse_filter = Control.MOUSE_FILTER_IGNORE
	ring.size = _ring.size * scale
	ring.position = _ring.position + (_ring.size - ring.size) * 0.5
	ring.pivot_offset = ring.size * 0.5
	ring.modulate = Color(color.r, color.g, color.b, 0.0)
	var sb := StyleBoxFlat.new()
	sb.bg_color = Color(0, 0, 0, 0)
	sb.border_color = color
	sb.set_border_width_all(2)
	sb.set_corner_radius_all(int(minf(ring.size.x, ring.size.y) * 0.5))
	ring.add_theme_stylebox_override("panel", sb)
	_drop_root.add_child(ring)
	ring.scale = Vector2(0.72, 0.72)
	var tw := create_tween().set_parallel(true)
	tw.tween_property(ring, "modulate:a", 1.0, life * 0.18)
	tw.tween_property(ring, "scale", Vector2.ONE * 1.18, life) \
		.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
	tw.chain().tween_property(ring, "modulate:a", 0.0, life * 0.4)
	tw.chain().tween_callback(ring.queue_free)


func _shatter() -> void:
	var sec := Juice.alloc_kill_sec()
	_portrait.pivot_offset = _portrait.size * 0.5
	var tw := create_tween().set_parallel(true)
	tw.tween_property(_portrait, "modulate", Color(0.35, 0.32, 0.30, 0.30), sec)
	tw.tween_property(_portrait, "scale", Vector2(0.86, 0.86), sec)
	for i in 10:
		var shard := ColorRect.new()
		shard.color = Color(0.85, 0.62, 0.32, 0.95) if i % 2 == 0 else Color(0.72, 0.26, 0.20, 0.95)
		shard.mouse_filter = Control.MOUSE_FILTER_IGNORE
		var sz := 6.0 + float(i % 3) * 2.0
		shard.size = Vector2(sz, sz)
		shard.position = _ring.position + _ring.size * 0.5
		_drop_root.add_child(shard)
		var ang := TAU * float(i) / 10.0 + 0.3
		var dist := 54.0 + float(i % 4) * 18.0
		var st := create_tween().set_parallel(true)
		st.tween_property(shard, "position",
			shard.position + Vector2(cos(ang), sin(ang)) * dist, sec) \
			.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
		st.tween_property(shard, "modulate:a", 0.0, sec)
		st.chain().tween_callback(shard.queue_free)
	_spawn_float(I18n.t("enemy.fallen"), Color(0.78, 0.72, 0.62, 1.0), 30.0, 30, 4)


func _spawn_float(text: String, color: Color, y_off: float = 30.0,
		font_size: int = -1, outline: int = -1) -> void:
	var label := Label.new()
	label.text = text
	var fs := Juice.alloc_hit_float_size() if font_size < 0 else font_size
	var ol := Juice.alloc_hit_float_outline() if outline < 0 else outline
	label.add_theme_font_size_override("font_size", fs)
	label.add_theme_color_override("font_color", color)
	label.add_theme_color_override("font_outline_color", Color(0.07, 0.05, 0.03, 0.95))
	label.add_theme_constant_override("outline_size", ol)
	label.add_theme_color_override("font_shadow_color", Color(0.06, 0.05, 0.04, 0.9))
	label.add_theme_constant_override("shadow_offset_y", 2)
	label.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	label.mouse_filter = Control.MOUSE_FILTER_IGNORE
	var bw := maxf(float(fs) * 4.0, 90.0)
	label.position = Vector2(size.x * 0.5 - bw * 0.5, y_off)
	label.size = Vector2(bw, float(fs) * 1.6)
	_drop_root.add_child(label)
	var sec := Juice.alloc_hit_float_sec()
	var tw := create_tween().set_parallel(true)
	tw.tween_property(label, "position:y", label.position.y - Juice.alloc_hit_float_rise(), sec) \
		.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
	tw.tween_property(label, "modulate:a", 0.0, sec * 0.55).set_delay(sec * 0.45)
	tw.chain().tween_callback(label.queue_free)


## 头像点击（不消费事件 → 悬停说明照常工作；点到即把框选光团打给它）。
func _on_avatar_input(event: InputEvent) -> void:
	if event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		if mb.button_index == MOUSE_BUTTON_LEFT and mb.pressed:
			avatar_clicked.emit(_index)


## 分配条 / 头像的屏幕矩形（舞台排"确认轰击"用）。
func alloc_rect() -> Rect2:
	return _alloc.get_global_rect()


## 开场意图反馈：气泡弹一下 + 一行小字（"盾 +6" 这类，只在战斗开场用）。
func flash_intent(ev: Dictionary) -> void:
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
	_bubble.pivot_offset = _bubble.size * 0.5
	var tw := create_tween()
	tw.tween_property(_bubble, "scale", Vector2(1.06, 1.06), 0.10)
	tw.tween_property(_bubble, "scale", Vector2.ONE, 0.18)
	_spawn_float(text, Color(0.851, 0.710, 0.361, 1.0), size.y - 44.0, 15)


func bubble_rect() -> Rect2:
	return _bubble.get_global_rect()


## 血条的实际屏幕矩形（--check 逐条验"头像 / 血条 / 气泡"三件都不越界）。
func hp_rect() -> Rect2:
	return (_hp_fill.get_parent() as Control).get_global_rect()


## 气泡运行时读数（bubble=1 cats=attack+buff digits=0）：自检用它反查数字红线。
func bubble_probe() -> String:
	return String(_bubble.call("probe_text"))
