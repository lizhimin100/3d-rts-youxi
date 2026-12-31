extends Control
## 职责：**右侧敌人舞台里的一格**（一名敌人本体）。
##       居中大号圆形暗金边框头像 + 正下方血条与数值 + 名字；
##       头像上方是意图图标（`EnemyIntentBubble`），结算分伤态时名字下方展开数字分配器。
## 属于：Screens/hud（屏幕像素层，不跟 3D 镜头缩放）
##
## 纪律：
##   · 布局/尺寸/颜色全部在 `EnemyStageCell.tscn` 里（节点名就是契约），本脚本只写文本/贴图/宽度；
##   · 规则一问三不知：意图类型、数值、图标、颜色、文案 key **全部来自 InfoDict**；
##   · 常规意图不显示台词，攻击人口和工事数量直接读取快照。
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
const RAIL_SCENE := preload("res://Screens/hud/status_rail.tscn")

@onready var _drop_root: Control = $DropRoot
@onready var _crack: TextureRect = $DropRoot/Crack
@onready var _impact: TextureRect = $DropRoot/ImpactFlash
@onready var _glow: Panel = $DropRoot/Glow
@onready var _ring: Panel = $DropRoot/Ring
@onready var _portrait: TextureRect = $DropRoot/Portrait
@onready var _hp_trail: Control = $DropRoot/HpBar/Trail
@onready var _hp_fill: Control = $DropRoot/HpBar/Fill
@onready var _hp_text: Label = $DropRoot/HpBar/Text
@onready var _shatter: TextureRect = $DropRoot/Shatter
@onready var _name: Label = $DropRoot/Name
@onready var _alloc: PanelContainer = $DropRoot/Alloc
@onready var _alloc_amount: Label = $DropRoot/Alloc/Row/Amount
## BATON_F_FIX2：头像下方的「已分配 / 剩余血量」读数（击杀预览换色）。
@onready var _alloc_info: Label = get_node_or_null("DropRoot/AllocInfo") as Label
@onready var _bubble: Control = $Bubble
@onready var _avatar_hover: Control = $DropRoot/AvatarHover
var _status_strip: Control = null

var _sig := ""
var _index := 0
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
## BATON_14：UI 血条显示值（与 Model 真值解耦；每颗光团撞到才扣 1）。
var _display_hp := 0.0
var _display_max_hp := 1.0
## 光团在飞时锁血：10Hz 快照刷新不得提前把血扣空。
var _hp_locked := false
## 白血追赶条的 Tween / 调试定格开关。
var _trail_tween: Tween = null
var _debug_trail_hold := false
## 头像裂开 / 失败气泡是否已经播过（防止 10Hz apply 把遗言又盖回意图）。
var _shattered := false
var _defeated := false
var _shatter_root: Control = null
var _shatter_tween: Tween = null
## BATON_2：0 血两段式退场的运行时状态。`_drop_base` = 场景里的固定基准坐标，
## 退场位移**只相对它**计算（受击抖动结束后必须 100% 归位）。
var _drop_base := Vector2.ZERO
var _retreating := false
var _retreat_fading := false
var _retreat_done := false
var _retreat_tween: Tween = null
## BATON_H1：单一累积伤害跳字（每名敌人只有一个标签，命中一颗就原位累加）。
var _cum_label: Label = null
var _cum_total := 0
## 本波开始时的有效血量（血量 + 格挡）：累积值超过它就是"鞭尸溢出段"。
var _cum_threshold := 1
var _cum_tween: Tween = null
var _cum_fade: Tween = null
## BATON_I-1：致命一击的「战败」印章 + 头像裂纹层（鞭尸段 1~3）。
var _stamp: Label = null
var _stamp_rect := Rect2()
var _cracks: Control = null
var _crack_stage := 0
var _hit_since_crack := 0
## 碎片序列号：同一格连续多次爆裂也用不同的形状分布。
var _shatter_serial := 0
## 本格累计爆出的碎片数（探针用）。
var _shard_total := 0


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	# 固定基准坐标：场景里 Portrait 的初始位置只在这里读一次，之后震动绝不改它。
	_portrait_home = _portrait.position
	# BATON_2：整块视觉内容（DropRoot）的固定基准，退场右移只相对它算。
	_drop_base = _drop_root.position
	_drop_root.pivot_offset = _drop_root.size * 0.5
	_hp_trail.offset_right = _hp_fill.offset_right
	_shatter.visible = false
	_crack.visible = false
	_alloc.visible = false
	if _alloc_info != null:
		_alloc_info.visible = false
	_bubble.visible = false
	_bubble.connect("hovered", _on_bubble_hovered)
	_bubble.connect("unhovered", _on_bubble_unhovered)
	# BATON_D：状态徽章 = 竖向列，贴在头像**左侧**；每列最多 4 个，超出向左开第二列。
	# BATON_I-1：头像裂纹层（程序化折线，z 序在头像之上、数字之下）。
	_cracks = Control.new()
	_cracks.name = "Cracks"
	# 中文文件名必须用 \u 转义（写死文案预算把路径里的 CJK 也算一个中文串）。
	_cracks.set_script(load("res://Screens/hud/" + "\u88c2\u7eb9\u906e\u7f69.gd") as Script)
	_cracks.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_cracks.z_index = 4
	_cracks.set_anchors_preset(Control.PRESET_FULL_RECT)
	_cracks.size = _drop_root.size
	_drop_root.add_child(_cracks)
	_cracks.call("configure", _ring.position + _ring.size * 0.5, _ring.size.x * 0.5)
	_cracks.call("set_per_stage", Juice.death_crack_per_stage())
	_cracks.call("set_max_stage", Juice.death_crack_max_stage())
	_cracks.call("set_stage", 0)
	_status_strip = RAIL_SCENE.instantiate() as Control
	_status_strip.name = "StatusRail"
	_status_strip.set("vertical", true)
	_status_strip.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_drop_root.add_child(_status_strip)
	_status_strip.call("set_fx_anchor", _ring)
	_status_strip.connect("badge_hovered", _on_status_badge_hovered)
	_status_strip.connect("badge_unhovered", _on_status_badge_unhovered)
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
	_build_cum_label()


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


var _hover_serial := 0


func _on_avatar_enter() -> void:
	_hover_serial += 1
	var ticket := _hover_serial
	await get_tree().create_timer(float(Juice.config().nested_tooltip.hover_sec)).timeout
	if ticket != _hover_serial:
		return
	if _last_enemy.is_empty() or not bool(_last_enemy.get("alive", true)):
		return
	var payload := chain_payload()
	if payload.is_empty():
		return
	chain_hovered.emit(_ring.get_global_rect(), payload)


func _on_avatar_exit() -> void:
	_hover_serial += 1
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
	var tags := []
	var steps: Array[String] = []
	var action := _action_text(intent)
	for st in intent.get("apply_statuses", []):
		var row := TooltipData.status_row(st.status_id, st.stacks, st.target, meta)
		steps.append("%s ×%s" % [row.name, row.stacks])
		tags.append({"group": "intent", "title": row.name, "desc": row.desc, "color": "CFA7FA"})
	for group in intent.get("spawn_units", []) + intent.get("spawn_towers", []):
		var uid := String(group.unit_id)
		var label := _unit_name(uid)
		steps.append("%s %s ×%d" % [label, "★".repeat(int(group.star)), group.count])
		var key := "unit." + uid + ".desc"
		var unit_vars := _vars("unit", uid).duplicate()
		var stats := TooltipData.stat_at(uid, group.star, defs, _chain_ctx.get("star_tiers", {}))
		unit_vars.merge(stats, true)
		var lines := [I18n.tc(key, unit_vars) if I18n.has(key) else label]
		for skill in defs.get(uid, {}).get("skills", []):
			var sk := "skill." + String(skill.id)
			if I18n.has(sk + ".name"):
				lines.append(I18n.t(sk + ".name"))
		tags.append({"title": label, "desc": "\n".join(lines), "color": "89C9FF"})
	tags.push_front({"title": I18n.t("tooltip.enemy.action_title"), "desc": action if steps.is_empty() else " → ".join(steps)})
	for st in e.get("statuses", []):
		var current := TooltipData.status_row(st.id, st.stacks, "", meta)
		tags.append({"group": "active", "title": "%s ×%s" % [current.name, current.stacks], "desc": current.desc, "color": "83D8B1"})
	if int(e.get("block", 0)) > 0:
		tags.append({"title": "%s ×%d" % [I18n.t("tooltip.enemy.block"), e.block],
			"desc": I18n.t("tooltip.enemy.block_desc", {"cap": e.block_cap})})
	var payload := {"source": "enemy", "dir": -1, "title_key": e.get("name_key", ""), "summary": I18n.t("tooltip.enemy.subtitle", {
		"hp": e.get("hp", 0), "max": e.get("max_hp", 1), "threat": e.get("threat", 0)
	}), "tags": tags}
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
	# BATON_F_FIX2：分配读数必须**先于签名**计算 —— 旧实现的 sig 不含 amount，
	# 点 [+] 后 hp / pending / phase 都没变 → 直接 early-return，数字永远停在 0。
	var alloc_amount := 0
	var capacity := 0
	var shield := 0
	for raw_alloc in allocation.get("rows", []):
		var alloc_row: Dictionary = raw_alloc
		if int(alloc_row.get("index", -1)) == index:
			alloc_amount = int(alloc_row.get("amount", 0))
			capacity = int(alloc_row.get("cap", hp))
			shield = int(alloc_row.get("block", 0))
			break
	# 状态也要进签名：BATON_9 的本体状态会在不换意图、不掉血时变化（调试钩子 / 回合结算），
	# 少了这一段，血条旁的状态图标条会停在上一帧。
	var st_sig := ""
	for raw in e.get("statuses", []):
		var st: Dictionary = raw
		st_sig += "%s:%d," % [String(st.get("id", "")), int(st.get("stacks", 0))]
	var sig := "%s:%d/%d:%d:%s:%s:%s:%s:%s:%d" % [String(e.get("id", "")), hp, max_hp,
		1 if alive else 0, String(intent.get("id", "")), str(pending), str(single), phase, st_sig,
		alloc_amount]
	sig += ":%d:%d:%d" % [capacity, shield, intent.hash()]
	if sig == _sig:
		return
	_sig = sig

	# --- 头像（已裂开：保留裂开残像，绝不再被 10Hz 刷新盖回"完整头像"）---
	var path := String(e.get("portrait", ""))
	if not path.is_empty() and ResourceLoader.exists(path) and not _shattered:
		_portrait.texture = load(path) as Texture2D
	if not _shattered:
		_portrait.modulate = Color(1, 1, 1, 1) if alive else Color(0.44, 0.40, 0.36, 0.72)
		_ring.modulate = Color(1, 1, 1, 1) if alive else Color(0.55, 0.50, 0.44, 0.80)
		_glow.modulate = Color(1, 1, 1, 1) if alive else Color(0.55, 0.50, 0.44, 0.70)
	var fallen := get_node_or_null("DropRoot/FallenMark") as Label
	if fallen != null:
		fallen.visible = (not alive) and not _shattered

	# --- 血条（BATON_14：撞击前锁定；每颗光团撞到才扣 1）---
	_display_max_hp = maxf(float(max_hp), 1.0)
	if not _hp_locked and not _shattered:
		_set_display_hp(float(hp), false)
	_hp_text.text = "%d/%d" % [int(round(_display_hp)), max_hp]
	var ratio := clampf(_display_hp / _display_max_hp, 0.0, 1.0)
	_hp_fill.modulate = Color(0.78, 0.27, 0.21, 1.0) if ratio > 0.35 else Color(0.92, 0.33, 0.22, 1.0)

	# --- 名字 ---
	var name_key := String(e.get("name_key", ""))
	_name.text = I18n.t(name_key) if not name_key.is_empty() else String(e.get("id", ""))
	_name.tooltip_text = ""
	_portrait.tooltip_text = ""

	var show_alloc := pending and alive and not _shattered
	_alloc.visible = show_alloc
	if show_alloc:
		var hp_left := maxi(int(e.get("hp", 0)), 0)
		_alloc_amount.text = str(alloc_amount)
		_alloc_amount.add_theme_color_override("font_color",
			Color(1.0, 0.86, 0.55, 1.0) if alloc_amount > 0 else Color(0.62, 0.58, 0.52, 1.0))
		if _alloc_info != null:
			var lethal := alloc_amount > 0 and hp_left > 0 and alloc_amount >= capacity
			_alloc_info.visible = true
			_alloc_info.text = I18n.t(
				"alloc.enemy_lethal" if lethal else "alloc.enemy_readout",
				{"a": alloc_amount, "hp": hp_left})
			if shield > 0:
				var preview := "av.block" if alloc_amount < shield else "av.break"
				if alloc_amount > shield:
					preview = "av.lethal" if lethal else "av.penetrate"
				_alloc_info.text = I18n.t(preview, {"a": alloc_amount, "b": shield, "hp": hp_left})
			_alloc_info.add_theme_color_override("font_color",
				Juice.alloc_enemy_lethal_color() if lethal else Color(0.70, 0.64, 0.55, 1.0))
	elif _alloc_info != null:
		_alloc_info.visible = false
	_name.visible = alive or _shattered

	# --- 意图气泡（BATON_9：规划期全程常驻，只有切战斗才淡出）---
	# BATON_14：已裂开 = 遗言气泡常驻，任何刷新都不许盖回意图。
	if _defeated:
		_bubble_phase = "defeated"
	elif phase == "planning" and alive and _bubble_ready and not pending and not intent.is_empty():
		_bubble_phase = phase
		_bubble.call("show_turn", _turn_icons(intent))
	else:
		_bubble_phase = phase
		_bubble.call("hide_bubble")

	_sync_status_rail(e.get("statuses", []))


func _turn_icons(intent: Dictionary) -> Array:
	var icons := []
	var troops: Array = intent.get("spawn_units", [])
	var population := int(intent.get("attack_population", 0))
	if population > 0 and not troops.is_empty():
		var uid := String(troops[0].unit_id)
		var def: Dictionary = _chain_ctx.get("unit_defs", {}).get(uid, {})
		var kind := "sword"
		if uid.contains("knight") or uid.contains("cavalry"):
			kind = "horse"
		elif bool(def.get("projectile", false)):
			kind = "staff" if bool(intent.get("magic_ranged", false)) else "bow"
		elif troops.size() > 1 or uid.contains("slime") or uid.ends_with("_sentry"):
			kind = "team"
		icons.append([kind, population])
	var count := int(intent.get("fortification_count", 0))
	if count > 0:
		icons.append(["shield", count])
	for category in intent.get("categories", []):
		if category != "attack" and (category != "defense" or count == 0):
			icons.append([category if category in ["buff", "debuff", "defense"] else "special", 0])
	return icons.slice(0, 2) if not icons.is_empty() else [["special", 0]]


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


## 本体 Buff / Debuff 徽章（六对称 + 力量/敏捷）：竖向贴在头像左侧，0 层不画。
func _sync_status_rail(statuses: Array) -> void:
	if _status_strip == null:
		return
	_status_strip.call("apply", statuses, _chain_ctx.get("status_meta", {}))
	if not _status_strip.visible:
		return
	# 右缘贴住「头像外环左边缘 − 间隙」；竖向居中对齐头像环。
	_status_strip.position = Vector2(
		_ring.position.x - Juice.status_enemy_rail_gap() - _status_strip.size.x,
		_ring.position.y + (_ring.size.y - _status_strip.size.y) * 0.5)


func status_count() -> int:
	return int(_status_strip.call("badge_count")) if _status_strip != null else 0


## 徽章悬停 → 复用头像的连环提示通道（一级状态行 + 二级说明卡）。
func _on_status_badge_hovered(rect: Rect2, payload: Dictionary) -> void:
	if payload.is_empty():
		return
	chain_hovered.emit(rect, payload)


func _on_status_badge_unhovered() -> void:
	chain_left.emit()


## 状态栏运行时读数（截图/自检：竖向列数 / 行数 / 徽章矩形）。
func status_probe() -> String:
	return String(_status_strip.call("probe_text")) if _status_strip != null else "badges=0"


func status_rects() -> Array[Rect2]:
	var out: Array[Rect2] = []
	if _status_strip != null:
		for r in _status_strip.call("badge_rects"):
			out.append(r)
	return out


# ===========================================================================
# BATON_14：格斗游戏式「主血条 + 白血追赶条」
#   主血条（Fill）立刻收缩；缓冲条（Trail）先定格 hpbar_trail_hold_sec，
#   再缓出滑落追平。连续命中时只保留当前残条长度，绝不重置回满格。
# ===========================================================================
## 设置 UI 显示血量（`immediate=true` 时缓冲条直接吸附，不播追赶）。
func _set_display_hp(value: float, immediate: bool) -> void:
	var max_hp := maxf(_display_max_hp, 1.0)
	var next := clampf(value, 0.0, max_hp)
	if is_equal_approx(next, _display_hp) and not immediate:
		return
	var before := _display_hp
	_display_hp = next
	var full_w := maxf(float(_hp_fill.get_parent().size.x) - 4.0, 1.0)
	var target_right := 2.0 + full_w * clampf(next / max_hp, 0.0, 1.0)
	var before_right := 2.0 + full_w * clampf(before / max_hp, 0.0, 1.0)
	# 主血条：立刻收缩（掉的这一帧就要看见）
	_hp_fill.offset_right = target_right
	if _hp_text != null:
		_hp_text.text = "%d/%d" % [int(round(next)), int(round(max_hp))]
	if immediate or next >= before:
		# 回血 / 初始化：缓冲条直接跟随
		if _trail_tween != null and _trail_tween.is_valid():
			_trail_tween.kill()
		_hp_trail.offset_right = maxf(target_right, before_right)
		return
	# 掉血：缓冲条只增不减（首次 = 旧血量宽，后续连击保留更长的残条）
	_hp_trail.offset_right = maxf(_hp_trail.offset_right, before_right)
	if _debug_trail_hold:
		return
	if _trail_tween != null and _trail_tween.is_valid():
		_trail_tween.kill()
	_trail_tween = create_tween()
	_trail_tween.tween_interval(Juice.hpbar_trail_hold_sec())
	_trail_tween.tween_property(_hp_trail, "offset_right", target_right,
		Juice.hpbar_trail_fall_sec()).set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)


## 光团阶段开始：锁住显示血量（Model 真值/10Hz 快照都不得提前扣血）。
func begin_strike_lock() -> void:
	if _shattered:
		return
	_hp_locked = true


## 光团阶段结束且还有后续：解锁并让显示血量吸附到 Model 真值。
func end_strike_lock() -> void:
	_hp_locked = false


## 每颗光团撞到：显示血量实时 -amount，返回撞击后的显示值。
func orb_damage(amount: int = 1) -> int:
	if _shattered:
		return 0
	var take := maxi(amount, 0)
	if take <= 0:
		return int(round(_display_hp))
	_set_display_hp(_display_hp - float(take), false)
	return int(round(_display_hp))


## 截图/自检：把白血追赶条定格住（不在 hold 后滑落），下一帧仍能同框截到。
func debug_hold_trail(on: bool) -> void:
	_debug_trail_hold = on
	if on and _trail_tween != null and _trail_tween.is_valid():
		_trail_tween.kill()


## 运行时读数：`fill=.. trail=.. hp=.. locked=.. shatter=..`
func hpbar_probe() -> String:
	return "fill=%.1f trail=%.1f hp=%d locked=%d shatter=%d" % [
		_hp_fill.offset_right, _hp_trail.offset_right, int(round(_display_hp)),
		1 if _hp_locked else 0, 1 if _shattered else 0]


func is_shattered() -> bool:
	return _shattered


func defeat_bubble_open() -> bool:
	return _defeated and _bubble.visible


func _on_bubble_hovered(rect: Rect2, action_text: String) -> void:
	bubble_hovered.emit(rect, action_text)


func _on_bubble_unhovered() -> void:
	bubble_unhovered.emit()


# ===========================================================================
# 开战砸落 / 受击演出（舞台脚本调用）
# ===========================================================================
func set_drop_offset(y: float) -> void:
	_drop_root.position.y = _drop_base.y + y


func set_bubble_ready(on: bool) -> void:
	if on == _bubble_ready:
		return
	_bubble_ready = on
	_sig = ""          # 强制下一帧重画（把气泡补出来 / 收起来）
	if not on:
		_bubble.call("hide_bubble")


## BATON_05A：转场开始强制清场 —— 意图气泡 / 浮动跳字 / 累积数字 / 悬停票号全部立刻收起。
func clear_popups_now() -> void:
	_hover_serial += 1
	if _bubble != null and is_instance_valid(_bubble) and _bubble.has_method("hide_bubble"):
		_bubble.call("hide_bubble")
	_bubble_phase = ""
	clear_floats()
	cumulative_clear()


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
func shield_break() -> void:
	_flash_white(Juice.alloc_hit_flash_big_alpha(), Juice.alloc_hit_flash_sec())
	_spawn_ring(Color("BADEED"), Juice.alloc_hit_flash_sec(), 2.0)
	_burst(Juice.alloc_hit_burst_big_particles())


func freeze_recoil() -> void:
	var recoil := _shake_tween
	if recoil and recoil.is_valid():
		recoil.pause()
		await get_tree().create_timer(clampf(Juice.av().portrait_stop_sec, 0.04, 0.06)).timeout
		if recoil.is_valid():
			recoil.play()


func orb_hit() -> void:
	shuffle_avatar(Juice.alloc_hit_shake_amp(), 0.12)
	_flash_white(Juice.alloc_hit_flash_alpha(), Juice.alloc_hit_flash_sec() * 0.6)
	_burst(Juice.alloc_hit_burst_particles())
	_spawn_ring(Color(1.0, 0.86, 0.52, 1.0), 0.24, 1.0)


## BATON_14：每颗光团撞击的完整一拍（抖动 + 闪白 + 溅射）。
## BATON_H1：**不再每颗另起 -1 跳字** —— 数字统一由 `cumulative_hit` 的单一累积标签负责；
## 这一拍只保留震颤/白闪/粒子，与 `orb_damage` 在同一帧发生，血条不会提前扣。
func hit_tick(_hp_lost: int = 1) -> void:
	orb_hit()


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
	if killed and not _shattered:
		# 兜底：调用方没给遗言时也不能把头像留在"阵亡 ×"态；战场会再补真实 defeat key。
		shatter("")


## BATON_H1：累积伤害标签 —— 每名敌人**只有一个**，默认隐藏，首颗光团命中时显现。
## 位置在头像显著中心偏上；溢出段只让这同一个数字变大/变深，绝不另起 OVERKILL 文案。
func _build_cum_label() -> void:
	_cum_label = Label.new()
	_cum_label.name = "CumDamage"
	_cum_label.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_cum_label.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	_cum_label.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	_cum_label.z_index = 8
	_cum_label.visible = false
	_cum_label.modulate = Color(1, 1, 1, 0)
	_cum_label.pivot_offset = Vector2.ZERO
	_drop_root.add_child(_cum_label)
	_apply_cum_style(0.0)


## 按"溢出强度" t（0 = 普通段，1 = 溢出段吃满）刷字号 / 颜色 / 描边。
func _apply_cum_style(t: float) -> void:
	if _cum_label == null:
		return
	var fs := int(round(lerpf(float(Juice.settlement_cum_base_font_size()),
		float(Juice.settlement_cum_overkill_font_size()), clampf(t, 0.0, 1.0))))
	var col := Juice.settlement_cum_base_color().lerp(
		Juice.settlement_cum_overkill_color(), clampf(t, 0.0, 1.0))
	var outline := Juice.settlement_cum_base_outline_color().lerp(
		Juice.settlement_cum_overkill_outline_color(), clampf(t, 0.0, 1.0))
	var ow := int(round(lerpf(float(Juice.settlement_cum_base_outline_size()),
		float(Juice.settlement_cum_overkill_outline_size()), clampf(t, 0.0, 1.0))))
	_cum_label.add_theme_font_size_override("font_size", fs)
	_cum_label.add_theme_color_override("font_color", col)
	_cum_label.add_theme_color_override("font_outline_color", outline)
	_cum_label.add_theme_constant_override("outline_size", ow)
	_cum_label.add_theme_color_override("font_shadow_color", Color(0.03, 0.02, 0.02, 0.85))
	_cum_label.add_theme_constant_override("shadow_offset_y", 2)
	var w := Juice.settlement_cum_label_width()
	_cum_label.size = Vector2(w, float(fs) * 1.6)
	# 位置 = **头像环中心偏上**（普通格/紧凑格自适应）：横向也锚在头像上，
	# 紧凑格（头像在左、血条在右）的数字不会压到血条读数。
	var cx := _ring.position.x + _ring.size.x * 0.5
	# BATON_I-1：数字整体抬到头像"上缘"——溢出段字号会涨到 60+，留在正中会把
	# 「战败」章与裂纹全遮住（鞭尸段看不到裂纹 = 这段演出白做）。
	var cy := _ring.position.y + _ring.size.y * 0.5 - float(fs) * 0.95 + \
		Juice.settlement_cum_label_offset_y()
	_cum_label.position = Vector2(cx - w * 0.5, cy - float(fs) * 0.8)
	_cum_label.pivot_offset = _cum_label.size * 0.5


## 一颗光团命中：同一个数字原位累加。wave_hp = 本波初始有效血量（血红段 / 溢出段的分界）。
func cumulative_hit(amount: int, wave_hp: int) -> void:
	if amount <= 0 or _cum_label == null:
		return
	if _cum_total <= 0:
		_cum_total = 0
		_cum_threshold = maxi(wave_hp, 1)
		if _cum_fade != null and _cum_fade.is_valid():
			_cum_fade.kill()
	_cum_total += amount
	var over := maxi(_cum_total - _cum_threshold, 0)
	var t := clampf(float(over) / maxf(Juice.settlement_cum_overkill_ramp(), 1.0), 0.0, 1.0)
	_apply_cum_style(t)
	_cum_label.text = "-%d" % _cum_total
	_cum_label.visible = true
	_cum_label.modulate = Color(1, 1, 1, 1)
	_punch_cum(t)
	# BATON_I-1：每命中 `crack_hits_per_level` 颗，头像表面就多裂一级
	# （1~2 道细裂 → 密布蛛网深裂）。裂纹跟着"被砸的次数"走，不跟溢出点数走 ——
	# 溢出击杀时那几点常常只有 1~2，按点数算永远裂不到第二级。
	_hit_since_crack += 1
	if _hit_since_crack >= Juice.death_crack_hits_per_level():
		_hit_since_crack = 0
		bump_cracks()
	# 受创震颤 / 白闪 / 命中火花随溢出段同步加重（越砸越狠）。
	var amp := lerpf(Juice.settlement_cum_shake_base_amp(),
		Juice.settlement_cum_shake_base_amp() + Juice.settlement_cum_shake_overkill_bonus_amp(), t)
	shuffle_avatar(amp, Juice.av().recoil)
	_flash_white(lerpf(Juice.alloc_hit_flash_alpha(), Juice.alloc_hit_flash_big_alpha(), t),
		Juice.alloc_hit_flash_sec() * 0.6)
	_spawn_ring(Color(1.0, 0.86, 0.52, 1.0).lerp(Color(1.0, 0.45, 0.28, 1.0), t),
		lerpf(0.24, 0.40, t), lerpf(1.0, 1.5, t))
	var n := int(round(lerpf(float(Juice.settlement_cum_burst_base_particles()),
		float(Juice.settlement_cum_burst_base_particles()
			+ Juice.settlement_cum_burst_overkill_bonus_particles()), t)))
	_burst(n)


## BATON_I-1：致命一击瞬间（敌人血量**首次**归零）的「战败」印章。
## 只盖章，绝不退场：头像继续吃溢出光团、继续裂、继续跳数字（鞭尸段 1）。
func defeat_stamp() -> void:
	if _stamp != null and is_instance_valid(_stamp) and _stamp.visible:
		return
	if _stamp == null or not is_instance_valid(_stamp):
		_stamp = Label.new()
		_stamp.name = "DefeatStamp"
		_stamp.mouse_filter = Control.MOUSE_FILTER_IGNORE
		_stamp.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
		_stamp.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
		_stamp.z_index = 9
		_stamp.add_theme_color_override("font_color", Color(1.0, 0.90, 0.72, 1.0))
		_stamp.add_theme_color_override("font_outline_color", Color(0.32, 0.03, 0.03, 1.0))
		_stamp.add_theme_constant_override("outline_size", 10)
		_stamp.add_theme_color_override("font_shadow_color", Color(0.05, 0.02, 0.02, 0.9))
		_stamp.add_theme_constant_override("shadow_offset_y", 3)
		_drop_root.add_child(_stamp)
	_stamp.text = I18n.t("enemy.stamp.defeated")
	_stamp.add_theme_font_size_override("font_size", Juice.death_stamp_font_size())
	var fs := Juice.death_stamp_font_size()
	_stamp.size = Vector2(fs * 4.2, fs * 1.9)
	# 章在头像**中心偏中**（与累积数字错开半个字高，读起来不打架）。
	_stamp.position = _ring.position + _ring.size * 0.5 - _stamp.size * 0.5 \
		+ Vector2(0.0, _ring.size.y * 0.22)
	_stamp.pivot_offset = _stamp.size * 0.5
	_stamp_rect = Rect2(_drop_root.global_position + _stamp.position, _stamp.size)
	_stamp.visible = true
	_stamp.scale = Vector2(1.9, 1.9)
	_stamp.modulate = Color(1, 1, 1, 0)
	var tw := create_tween().set_parallel(true)
	tw.tween_property(_stamp, "scale", Vector2.ONE, Juice.death_stamp_sec()) \
		.set_trans(Tween.TRANS_BACK).set_ease(Tween.EASE_OUT)
	tw.tween_property(_stamp, "modulate:a", 1.0, Juice.death_stamp_sec() * 0.45)
	# 冲击波纹：从内向外迅速扩开淡出的一圈半透明高亮。
	_spawn_ring(Color(1.0, 0.94, 0.82, 1.0), Juice.death_lethal_ripple_sec(),
		Juice.death_lethal_ripple_scale())


## 「战败」文本的屏幕矩形（光团定向砸字用）。
## 注意：开火那一刻印章还没出现（它要等致命一击才盖章），所以这里**按同一套几何预演**，
## 让溢出光团真的能砸进字的包围盒，而不是拿到一个空矩形。
func defeat_text_rect() -> Rect2:
	if _stamp != null and is_instance_valid(_stamp) and _stamp.visible:
		_stamp_rect = Rect2(_stamp.global_position, _stamp.size * _stamp.scale)
		return _stamp_rect
	var fs := Juice.death_stamp_font_size()
	var size2 := Vector2(fs * 4.2, fs * 1.9)
	var pos2 := _ring.global_position + _ring.size * 0.5 - size2 * 0.5 \
		+ Vector2(0.0, _ring.size.y * 0.22)
	return Rect2(pos2, size2)


## 头像圆环半径（像素）。
func avatar_radius() -> float:
	return _ring.size.x * 0.5


## 裂纹长一级（每次溢出命中到阈值就调一次）。
func reset_round_cracks() -> void:
	_hit_since_crack = 0
	_crack_stage = 0
	_cracks.call("set_stage", 0)
	_crack.hide()
	_shatter.hide()


func bump_cracks() -> void:
	if _cracks == null or not is_instance_valid(_cracks):
		return
	# 摆放尺寸可能因为紧凑格/缩格变化 —— 每次长裂都按当前头像环重算一次中心与半径。
	_cracks.call("configure", _ring.position + _ring.size * 0.5, _ring.size.x * 0.5)
	_crack_stage = mini(_crack_stage + 1, Juice.death_crack_max_stage())
	_cracks.call("set_stage", _crack_stage)


func crack_stage() -> int:
	return _crack_stage


## BATON_I-1：鞭尸四段的运行读数（自检/截图断言读它，不靠肉眼猜）。
## `stamp` = 战败章是否盖出；`crack` = 裂纹阶段（0~max）；`shards` = 已爆出的碎片数。
func death_stage_probe() -> String:
	var stamp_on := 0
	if _stamp != null and is_instance_valid(_stamp) and _stamp.visible:
		stamp_on = 1
	return "stamp=%d crack=%d/%d shards=%d cum=%d" % [
		stamp_on, _crack_stage, Juice.death_crack_max_stage(), _shard_total, _cum_total]


## BATON_I-1 三重兜底之二/之三：把所有浮动跳字立刻清掉（退场 / 波次收尾 / 切阶段）。
func clear_floats() -> void:
	if _drop_root == null or not is_instance_valid(_drop_root):
		return
	for child in _drop_root.get_children():
		var n := child as Node
		if n == null or not is_instance_valid(n):
			continue
		if not n.has_meta("float_jump"):
			continue
		var tw = n.get_meta("tw_live", null)
		if tw != null and (tw as Tween).is_valid():
			(tw as Tween).kill()
		n.queue_free()


## 弹跳：普通段 1.25x，溢出段再加 overkill_bonus（最高约 1.43x），统一回弹到 1.0。
func _punch_cum(t: float) -> void:
	var s := Juice.settlement_cum_punch_scale() + Juice.settlement_cum_punch_overkill_bonus() * t
	if _cum_tween != null and _cum_tween.is_valid():
		_cum_tween.kill()
	_cum_label.scale = Vector2(s, s)
	_cum_tween = create_tween()
	_cum_tween.tween_property(_cum_label, "scale", Vector2.ONE,
		Juice.settlement_cum_punch_sec()).set_trans(Tween.TRANS_BACK).set_ease(Tween.EASE_OUT)


## 本波没打死 → 最后一颗落定后淡出累积数字（下一波从 0 重新累加）。
func cumulative_fade() -> void:
	if _cum_label == null or not _cum_label.visible:
		return
	if _cum_fade != null and _cum_fade.is_valid():
		_cum_fade.kill()
	_cum_fade = create_tween()
	_cum_fade.tween_property(_cum_label, "modulate:a", 0.0,
		Juice.settlement_cum_fade_out_sec())
	_cum_fade.tween_callback(func() -> void:
		_cum_total = 0
		if _cum_label != null:
			_cum_label.visible = false)


## 立即清掉累积数字（切场景 / 重新 apply 时用）。
func cumulative_clear() -> void:
	_cum_total = 0
	if _cum_tween != null and _cum_tween.is_valid():
		_cum_tween.kill()
	if _cum_fade != null and _cum_fade.is_valid():
		_cum_fade.kill()
	if _cum_label != null:
		_cum_label.visible = false
		_cum_label.modulate = Color(1, 1, 1, 0)
		_cum_label.scale = Vector2.ONE


## 截图/自检读数：`cum=-12 over=1 size=58 show=1 threshold=5`
func cumulative_probe() -> String:
	var fs := 0
	if _cum_label != null:
		fs = _cum_label.get_theme_font_size("font_size")
	return "cum=%d over=%d size=%d show=%d threshold=%d" % [
		_cum_total, maxi(_cum_total - _cum_threshold, 0), fs,
		1 if (_cum_label != null and _cum_label.visible) else 0, _cum_threshold]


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


## BATON_14：最后一颗光团把 display_hp 砸到 0 的瞬间调用。
## 头像裂成两半（暗沉 + 错位 + 裂纹贴图）+ 暗金碎屑 + 重击震动，气泡切成失败遗言。
func shatter(defeat_text: String) -> void:
	if _shattered:
		return
	_shattered = true
	_defeated = true
	_hp_locked = true
	_set_display_hp(0.0, false)
	_alloc.visible = false
	if _alloc_info != null:
		_alloc_info.visible = false
	var text := defeat_text.strip_edges()
	var path := Juice.settle_avatar_shatter_texture()
	if ResourceLoader.exists(path):
		_shatter.texture = load(path) as Texture2D
	_shatter.visible = true
	_shatter.modulate = Color(1, 1, 1, 0)
	_shatter.z_index = 6
	_build_split_portrait()
	var ft := create_tween()
	ft.tween_property(_shatter, "modulate:a", 1.0, 0.08)
	_shatter_shake()
	# BATON_I-1 段 4：先定格 `final_freezeframe_sec`（让玩家看清满身裂痕 + 最终大数字），
	# 再把头像连同「战败」一起炸成 12~16 块不规则碎片飞散淡出。
	var freeze := Juice.death_final_freeze_sec()
	if freeze > 0.0:
		var wait := create_tween()
		wait.tween_interval(freeze)
		wait.tween_callback(func() -> void: _explode_shards())
	else:
		_explode_shards()
	# 遗言气泡：立即切台词（不淡入、不等阶段刷新）；停留由战场的 enemy_defeat_hold_sec 控制。
	_bubble_phase = "defeated"
	_bubble.call("hide_bubble")
	if String(_last_enemy.get("id", "")) in ["black_iron_lord", "gnoll_warlord", "gnoll_chieftain"] and not text.is_empty():
		_bubble.call("show_intent", text, [], "")
	_spawn_float(I18n.t("enemy.fallen"), Color(0.78, 0.72, 0.62, 1.0), 30.0, 30, 4)
	# BATON_2：裂开演出立刻接第二拍（停顿 → 右移微缩压暗淡出），占位一动不动。
	retreat_fade()


## BATON_2：0 血两段式退场。
##   第一拍（本函数前半）：裂纹 + 重震由 `shatter` 演完，原地定格 `hold_sec` 让玩家看清击杀。
##   第二拍：视觉内容相对 `_drop_base` 右移 `retreat_px`、缩到 `end_scale`、压暗并淡出到 0。
## 铁律：**不 queue_free、不 visible=false、不改外层 cell 的尺寸/锚点** ——
##   下方仍存活的敌人位置绝对静止，飞行中的光团目标点不会偏。
func retreat_fade(hold_sec: float = -1.0, fade_sec: float = -1.0,
		retreat_px: float = -1.0, end_scale: float = -1.0) -> void:
	if _retreating:
		return
	_retreating = true
	_defeated = true
	# BATON_I-1 兜底①：这名敌人开始退场，立刻清掉它自己的累积数字与所有浮动跳字。
	cumulative_clear()
	clear_floats()
	var hold := hold_sec if hold_sec >= 0.0 else Juice.settlement_enemy_death_crack_hold_sec()
	var fade := fade_sec if fade_sec > 0.0 else Juice.settlement_enemy_death_fade_sec()
	var px := retreat_px if retreat_px >= 0.0 else Juice.settlement_enemy_death_retreat_px()
	var sc := end_scale if end_scale > 0.0 else Juice.settlement_enemy_death_end_scale()
	# 立刻退出选敌/分配交互（鼠标命中改 IGNORE，按钮不再响应）。
	_alloc.visible = false
	if _alloc_info != null:
		_alloc_info.visible = false
	_alloc.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_avatar_hover.mouse_filter = Control.MOUSE_FILTER_IGNORE
	var base := _drop_base
	var tw := create_tween()
	tw.tween_interval(maxf(hold, 0.0))
	tw.tween_callback(func() -> void: _retreat_fading = true)
	tw.tween_property(_drop_root, "position", base + Vector2(px, 0.0), fade) \
		.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_IN_OUT)
	tw.parallel().tween_property(_drop_root, "scale", Vector2.ONE * sc, fade) \
		.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_IN_OUT)
	tw.parallel().tween_property(_drop_root, "modulate",
		Color(0.78, 0.76, 0.74, 0.0), fade) \
		.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_IN_OUT)
	if _bubble != null and is_instance_valid(_bubble):
		tw.parallel().tween_property(_bubble, "modulate:a", 0.0, fade)
	tw.tween_callback(func() -> void:
		_retreat_done = true
		# BATON_H1：退场结束才清理累积大数字（定格期玩家要看清最终值）。
		cumulative_clear())
	_retreat_tween = tw


## 0 血退场读数（--check / 截图）：dx / scale / alpha 相对 `_drop_base` 的真值。
func retreat_probe() -> String:
	var dx := _drop_root.position.x - _drop_base.x
	return "retreat=%d fading=%d done=%d defeated=%d dx=%.2f dy=%.2f scale=%.3f alpha=%.2f" % [
		1 if _retreating else 0, 1 if _retreat_fading else 0, 1 if _retreat_done else 0,
		1 if _defeated else 0, dx, _drop_root.position.y - _drop_base.y,
		_drop_root.scale.x, _drop_root.modulate.a]


func is_defeated() -> bool:
	return _defeated


## BATON_2：截图/自检钩子 —— 把退场 Tween 同步推进 `sec` 秒并暂停（不依赖帧率）。
func debug_step_retreat(sec: float) -> void:
	if _retreat_tween == null or not _retreat_tween.is_valid():
		return
	_retreat_tween.custom_step(maxf(sec, 0.001))
	_retreat_tween.pause()


## 裂成两半：两个裁切容器各显示原头像的一半，向左右错位并轻微旋转、暗沉失色。
func _build_split_portrait() -> void:
	if _shatter_root != null and is_instance_valid(_shatter_root):
		return
	_shatter_root = Control.new()
	_shatter_root.name = "ShatterSplit"
	_shatter_root.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_shatter_root.z_index = 5
	_shatter_root.position = Vector2.ZERO
	_shatter_root.size = size
	_drop_root.add_child(_shatter_root)
	var off := Juice.settle_shatter_offset_px()
	var ang := deg_to_rad(Juice.settle_shatter_angle_deg())
	var dark := Juice.settle_shatter_darken()
	for side in [0, 1]:
		var wrap := Control.new()
		wrap.clip_contents = true
		wrap.mouse_filter = Control.MOUSE_FILTER_IGNORE
		wrap.position = _portrait.position + Vector2(side * _portrait.size.x * 0.5, 0.0)
		wrap.size = Vector2(_portrait.size.x * 0.5, _portrait.size.y)
		wrap.pivot_offset = wrap.size * 0.5
		wrap.rotation = (-ang if side == 0 else ang)
		wrap.position += Vector2(-off if side == 0 else off, 0.0)
		wrap.modulate = Color(1.0 - dark, 1.0 - dark * 0.92, 1.0 - dark * 0.82, 1.0)
		var tex := TextureRect.new()
		tex.texture = _portrait.texture
		tex.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
		tex.stretch_mode = TextureRect.STRETCH_SCALE
		tex.size = _portrait.size
		tex.position = Vector2(-_portrait.size.x * 0.5 * float(side), 0.0)
		tex.mouse_filter = Control.MOUSE_FILTER_IGNORE
		wrap.add_child(tex)
		_shatter_root.add_child(wrap)
	_portrait.hide()


func _shatter_shake() -> void:
	var amp := Juice.settle_shatter_shake_amp()
	var dur := Juice.settle_shatter_shake_sec()
	if _shatter_root == null or amp <= 0.01 or dur <= 0.0:
		return
	if _shatter_tween != null and _shatter_tween.is_valid():
		_shatter_tween.kill()
	var tw := create_tween()
	var steps := 6
	for i in steps:
		var k := 1.0 - float(i) / float(steps)
		var dx := amp * k * (1.0 if i % 2 == 0 else -1.0)
		tw.tween_property(_shatter_root, "position",
			Vector2(dx, -amp * 0.28 * k), dur / float(steps))
	tw.tween_property(_shatter_root, "position", Vector2.ZERO, 0.06)
	tw.tween_callback(func() -> void: _shatter_root.position = Vector2.ZERO)
	_shatter_tween = tw


func _shatter_shards() -> void:
	var count := Juice.settle_shatter_shard_count()
	var speed := Juice.settle_shatter_shard_speed()
	var life := Juice.settle_shatter_shard_sec()
	var center := _ring.position + _ring.size * 0.5
	for i in count:
		var shard := ColorRect.new()
		shard.color = Color(0.85, 0.62, 0.32, 0.95) if i % 2 == 0 else Color(0.58, 0.42, 0.20, 0.95)
		shard.mouse_filter = Control.MOUSE_FILTER_IGNORE
		var sz := 4.0 + float(i % 4) * 2.2
		shard.size = Vector2(sz, sz)
		shard.position = center - Vector2(sz, sz) * 0.5
		_drop_root.add_child(shard)
		var ang := TAU * float(i) / float(maxi(count, 1)) + 0.31
		var dist := speed * (0.45 + float(i % 5) * 0.12)
		var st := create_tween().set_parallel(true)
		st.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
		st.tween_property(shard, "position",
			shard.position + Vector2(cos(ang), sin(ang)) * dist, life)
		st.tween_property(shard, "modulate:a", 0.0, life)
		st.chain().tween_callback(shard.queue_free)


## BATON_I-1 段 4：头像 + 「战败」一起炸成 12~16 块**不规则多边形碎片**，
## 向四周飞散（带自转 + 重力 + 淡出）。数量/速度/重力/寿命全部读 juice_config › death_stage。
func _explode_shards() -> void:
	var lo := Juice.death_shard_min()
	var hi := maxi(Juice.death_shard_max(), lo)
	var count := lo
	if hi > lo:
		count = lo + int(absf(sin(float(_index) * 3.7 + float(_shatter_serial))) * float(hi - lo + 1))
		count = clampi(count, lo, hi)
	_shatter_serial += 1
	_shard_total += count
	var speed := Juice.death_shard_speed()
	var life := Juice.death_shard_life_sec()
	var gravity := Juice.death_shard_gravity()
	var center := _ring.position + _ring.size * 0.5
	var radius := _ring.size.x * 0.5
	for i in count:
		var poly := Polygon2D.new()
		var edges := 3 + (i % 3)
		var base := maxf(radius * (0.10 + float(i % 4) * 0.035), 4.0)
		var pts := PackedVector2Array()
		for k in edges:
			var a := TAU * float(k) / float(edges) + _hash01(i * 7 + k) * 0.9
			var rr := base * (0.55 + _hash01(i * 13 + k * 3) * 0.95)
			pts.append(Vector2(cos(a), sin(a)) * rr)
		poly.polygon = pts
		poly.color = Color(0.86, 0.64, 0.34, 0.96) if i % 2 == 0 \
			else Color(0.56, 0.38, 0.18, 0.96)
		poly.position = center + Vector2(cos(TAU * float(i) / float(count)),
			sin(TAU * float(i) / float(count))) * (radius * 0.18)
		poly.z_index = 7
		_drop_root.add_child(poly)
		var ang := TAU * float(i) / float(count) + _hash01(i * 5 + 2) * 0.55
		var spd := speed * (0.55 + _hash01(i * 11 + 5) * 0.85)
		var vx := cos(ang) * spd
		var vy := sin(ang) * spd * 0.62 - spd * 0.55
		var land := poly.position + Vector2(vx * life,
			vy * life + 0.5 * gravity * life * life)
		var tw := create_tween().set_parallel(true)
		tw.set_trans(Tween.TRANS_QUAD).set_ease(Tween.EASE_OUT)
		tw.tween_property(poly, "position:x", land.x, life)
		var twy := create_tween()
		twy.set_trans(Tween.TRANS_QUAD).set_ease(Tween.EASE_IN)
		twy.tween_property(poly, "position:y", land.y, life)
		tw.tween_property(poly, "rotation", (_hash01(i * 3 + 1) - 0.5) * 9.0, life)
		tw.tween_property(poly, "modulate:a", 0.0, life * 0.75).set_delay(life * 0.25)
		tw.chain().tween_callback(poly.queue_free)


## 固定 0..1 哈希（碎片形状/速度同一场可复现）。
func _hash01(n: int) -> float:
	var x := float(n) * 12.9898 + 78.233
	return absf(sin(x) * 43758.5453) - floor(absf(sin(x) * 43758.5453))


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
	# BATON_I-1：所有浮动跳字都打上标记 —— 退场 / 波次收尾 / 切阶段时按标记强制清。
	label.set_meta("float_jump", true)
	_drop_root.add_child(label)
	var sec := Juice.alloc_hit_float_sec()
	var tw := create_tween().set_parallel(true)
	label.set_meta("tw_live", tw)
	tw.tween_property(label, "position:y", label.position.y - Juice.alloc_hit_float_rise(), sec) \
		.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
	tw.tween_property(label, "modulate:a", 0.0, sec * 0.55).set_delay(sec * 0.45)
	tw.chain().tween_callback(label.queue_free)


## 头像点击（不消费事件 → 悬停说明照常工作；点到即把框选光团打给它）。
func _on_avatar_input(event: InputEvent) -> void:
	if _defeated:
		return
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
