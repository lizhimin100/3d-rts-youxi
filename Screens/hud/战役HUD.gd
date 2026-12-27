extends Control
## 职责：战役 HUD —— **规划期可编辑 UI**（杀戮尖塔式 3 CP 经济；2026-11-29 第 7 棒起放大 + 去胶囊）。
##       **一条全宽顶栏**从左到右 4 区：玩家头像/血量 · 回合（唯一）· 金币/卷轴 · 地图/设置；
##       敌人本体 + 意图已迁到**右侧列中偏上**的独立舞台（`RightEnemyStage`），顶栏不再塞敌人；
##       中央 `阶段横幅` 砸落淡入后收进顶栏回合位（落点逐帧采样，绝不再飘到左上角）；
##       底部左：**圆形 CP 能量球**（单行 `3/3`）+ 人口徽记 + **纯卡堆抽牌图标**（无底板无边框）；
##       底部右：**锐角暗金铭牌**「结束规划」+ **纯卡堆弃牌图标**（两者互不相连）；
##       中间：卡牌动画层（扇形手牌 + 抽/弃/洗牌飞行 + 双轨拖拽出牌）。
##       结束规划是**两段式**：先锁手牌（CAMP_REFORGE_06A：未打出的普通手牌跨轮保留，
##       不再统一飞进弃牌堆）→ 短拍后压幕布换场。
## 属于：Screens/hud（屏幕像素层，不跟 3D 镜头缩放）
##
## 纪律：
##   · **静态布局一律在 `战役HUD.tscn` 里**（节点名就是契约）：本脚本只做四件事 ——
##     绑定引用、写文本/数值、把手牌增删交给动画层、把出牌请求交给 Model；
##   · 位置/旋转/缩放/飞行**只由 `卡牌动画层.gd` 用 Tween 独占**（这里绝不碰卡牌的 transform）；
##   · 文案全部走 I18n；**没有常驻说明文字**，也**没有 "CP"/"人口"/"抽"/"弃" 这类文字标签**：
##     只有图标 + 数字 + 极短标签，非法操作才弹 1 秒级 Toast；
##   · 卡牌能不能打只看 Model 给的 available / reason / target_mode，界面不自己推规则；
##   · 节点名是"可点击契约"（screens.json 的 click 指它），改名要同步 screens.json。

## BATON_H2：顶栏右侧「地图」按钮 → RunRoot 打开只读大地图浮层（战斗内自动暂停）。
signal map_requested

const CARD_SCENE_PATH := "res://Screens/hud/" + "\u5361\u724c.tscn"
## BATON_14：玩家 0 血头像裂成两半的**可编辑场景**（不在脚本里拼布局）。
const AVATAR_SHATTER_SPLIT := preload("res://Screens/hud/AvatarShatterSplit.tscn")
## 属性档位（移速/射程/攻速只显示标签，不显示三位数原值）
const STAT_BANDS_PATH := "res://Screens/hud/" + "\u5c5e\u6027\u6863\u4f4d.gd"
## 观感调参的唯一读取口（按钮微动效 / 牌堆悬停 / 弹窗），脚本里不写死手感数值
const Juice := preload("res://Screens/world/art/juice_config.gd")
## CAMP_REFORGE_05B：支援关系排版（与格子连环说明 / 格子详情共用同一份，不重算规则）
const TooltipData := preload("res://Screens/hud/TooltipData.gd")
const PHASE_PLANNING := "planning"
## 牌堆三种（弹窗标题 / 图标 / 桥返回的键）
const PILE_DRAW := "draw"
const PILE_DISCARD := "discard"
const PILE_EXHAUST := "exhaust"
## 2026-11-28 第 6 棒：底部 HUD **禁止出现的文字标签**（只许图标 + 数字）。
## 自检直接读这个常量 + 场景节点文本，双向对齐。
const BANNED_LABELS := ["CP", "\u4eba\u53e3", "\u62bd", "\u5f03"]

## 出牌被拒的五个**面向玩家的拒绝码**（与 Model 的 RejectCodes 一一对应，2026-12-05 BATON_4）。
## 不在这五个里的 code 走旧通道 `battle.reason.<code>`（例如点击未拖动 = need_drag），
## 这样"要拖出去才能打"这种操作提示不会退化成笼统的"打不出去"。
const REJECT_CODES := [
	"insufficient_cp", "invalid_build_tile", "max_star_reached",
	"invalid_strategy_tile", "card_unplayable",
]

## 结束规划的**单向往返**状态机（2026-11-29 第 7 棒；CAMP_REFORGE_06A 改为保留手牌）：
##   IDLE → CLOSING（锁输入、手牌留在手牌区；不飞弃牌堆）→ TRANSITION（幕布 → 战场）
## 幂等：非 IDLE 时再点【结束规划】一律忽略；短拍后必回执，绝不让 await 挂死。
const FLOW_IDLE := "idle"
const FLOW_CLOSING := "closing"
const FLOW_TRANSITION := "transition"
## 锁手牌后到压幕布前的"拍"（秒）
const BEAT_BEFORE_TRANSITION := 0.10

var _root: Node = null

var _hand_sig := ""
var _playing_card := false
## CP 闪红/轻震（出牌被拒 INSUFFICIENT_CP 时的那一下）
var _cp_tween: Tween = null
var _flash: Tween = null
var _btn_tween: Tween = null
var _was_planning := false
var _farewell_done := false
var _merge_serial := 0
var _merge_screen := Vector2.ZERO
var _last_state: Dictionary = {}
var _last_phase := "planning"
var _last_extra: Dictionary = {}
## 文案模板的变量上下文（kind -> id -> {var: value}），由战役战场在加载数据时建好
var _text_vars: Dictionary = {}
var _last_status := ""
## 已经播过横幅的阶段（"" = 还没播过；同阶段连续刷新不许重播）
var _announced_phase := ""
## 结束规划的当前环节（见 FLOW_* 常量）
var _flow := FLOW_IDLE
## 实际从抽牌堆起飞的次数，供交互回归区分同名牌误补与真正抽牌。
var _draw_flights := 0
## 重洗演出播过几次（探针给截图/自检读：证明"抽空才洗"的演出真的播了）
var _reshuffle_shows := 0
## BATON_11：玩家战败反击期间的血量预览（>=0 时覆盖 view.player_hp，逐颗光团扣减）。
var _hp_preview := -1.0
## 玩家头像震动 Tween：连续命中时先杀掉旧的，结束强制回到 ZERO。
var _avatar_shake_tween: Tween = null
## BATON_14：UI 显示血量（不跟 Model 快照瞬间跳；每颗光团撞到才扣）+ 白血追赶条。
var _hp_display := -1.0
var _hp_display_max := 1.0
var _hp_trail_tween: Tween = null
var _hp_trail_debug_hold := false
## BATON_14：玩家 0 血头像裂开演出是否已播。
var _avatar_shattered := false

@onready var _hp_value: Label = %HpValue
@onready var _hp_fill: Control = %Fill
@onready var _hp_trail: Control = %Trail
@onready var _gold_value: Label = %GoldValue
@onready var _scroll_slots: HBoxContainer = %ScrollSlotHost
@onready var _round_label: Label = %RoundLabel
@onready var _phase_label: Label = %PhaseLabel
@onready var _timer_label: Label = %TimerLabel
@onready var _map_button: Button = %MapButton
## BATON_13：长局战斗里的「查看完整牌组」（单场调试时隐藏）。
@onready var _run_deck_btn: Button = %RunDeckButton
@onready var _settings_button: Button = %SettingsButton
@onready var _enemy_bar: Control = %EnemyBar
@onready var _cp_value: Label = %CpValue
@onready var _boost_badge: Label = %BoostBadge
@onready var _pop_value: Label = %PopValue
## BATON_I-1：实时人口的"上次数值"（阵亡那一下要闪一下暗红 + 微缩弹跳）。
var _pop_last := -1
var _pop_tween: Tween = null
## 人口数字的常态色（第一次闪动前缓存；多次连闪也回得到原色）。
var _pop_base_color := Color(0.878, 0.925, 0.965, 1.0)
var _pop_base_taken := false
@onready var _draw_value: Label = %DrawValue
@onready var _draw_icon: TextureRect = %DrawIcon
@onready var _discard_value: Label = %DiscardValue
@onready var _discard_icon: TextureRect = %DiscardIcon
@onready var _start_btn: Button = %StartButton
@onready var _end_turn_panel: Control = %EndTurnPanel
@onready var _speed_btn: Button = %SpeedButton
@onready var _restart_btn: Button = %RestartButton
@onready var _hand_area: Control = %HandArea
## 出牌被拒的飘字（独立场景 ActionToast.tscn；1.2s 自动淡出，不遮操作）
@onready var _toast: Control = %Toast
@onready var _result_panel: PanelContainer = %ResultPanel
@onready var _result_label: Label = %ResultLabel
@onready var _info: PanelContainer = %UnitInfo
@onready var _info_title: Label = %InfoTitle
@onready var _info_hp: Label = %InfoHp
@onready var _info_stats: Label = %InfoStats
@onready var _info_state: Label = %InfoState
@onready var _info_status: Control = %InfoStatus
@onready var _tile_detail: Control = %TileDetail
@onready var _banner: Control = %PhaseBanner
@onready var _fx: Control = %FxLayer
@onready var _anim: Control = %CardAnimationLayer
## CAMP_REFORGE_06B：规划期常驻建筑蓝图栏（5 固定槽；布局在 蓝图栏.tscn）。
@onready var _blueprint_bar: Control = %BlueprintBar
@onready var _picker: Control = %HandCardPicker
@onready var _perm_badges: Control = %PermanentBadges
## 底部左右两个"纯卡堆"（无底板无边框，只有图标 + 角标）
@onready var _draw_stack: Control = %DrawStack
@onready var _discard_dock: Control = %DiscardDock
## 消耗堆（数量 > 0 才出现）
@onready var _exhaust_stack: Control = %ExhaustStack
@onready var _exhaust_icon: TextureRect = %ExhaustIcon
@onready var _exhaust_value: Label = %ExhaustValue
## 牌堆检视弹窗（模态，层级高于手牌与格子悬停）
@onready var _pile_viewer: Control = %DeckPileViewer
## BATON_7 连环可移入悬浮说明引擎（z_index 100：高于敌人/意图/光点，低于牌堆弹窗 200 与结算 210）
@onready var _tooltip: Control = %NestedTooltipManager
## BATON_05B Slay-the-Spire 式次要关键词小卡（z_index 250：盖过牌堆预览弹窗 200，低于选牌条 300）
@onready var _kw_tip: Control = %CardKeywordTooltip
## 顶栏 Z3 回合位（阶段横幅的收尾落点；到达时脉冲一次）
@onready var _round_block: Control = %RoundBlock
## 顶栏配重用的左右两组（敌人迁出后必须量真实宽度，不能再写死 5 区等宽）
@onready var _top_zones: HBoxContainer = $TopBar/TopFrame/TopZones
@onready var _player_block: Control = $TopBar/TopFrame/TopZones/PlayerBlock
@onready var _player_info: VBoxContainer = $TopBar/TopFrame/TopZones/PlayerBlock/PlayerInfo
## BATON_11：左上角玩家头像的固定基准（外层 AvatarWrap 由 HBox 排版，内层 ShakeRoot 恒以 ZERO 为家）。
@onready var _avatar_wrap: Control = %AvatarWrap
@onready var _avatar_shake: Control = %AvatarShake
@onready var _avatar_flash: TextureRect = %AvatarFlash
@onready var _avatar_shatter: TextureRect = %AvatarShatter

var _card_scene: PackedScene = null
var _stat_bands: RefCounted = null
## 玩家本体 Buff/Debuff 徽章栏（BATON_D：横向贴在血条正下方，可悬停看说明）
var _player_status: Control = null
## 建造升星悬停提示（BATON_9：1★卡拍 2★建筑 → “将升至满星 3★”）
var _ascend_hint: Label = null
var _last_target: Dictionary = {}
var _production_visible := false
## 单位图鉴说明（ui.csv 的 unit.<id>.desc，带 {hp}/{atk}/{armor} 变量）：运行时补一行，不改场景文件
var _info_col: VBoxContainer = null
var _info_desc: Label = null


var _skip: Button
func dock_probe() -> String:
	return "%s skip=%d" % [_anim.call("dock_probe"), int(_skip.visible)]


@onready var _tooltip_z: int = _tooltip.z_index

func _ready() -> void:
	_blueprint_bar.detail_requested.connect(show_tile_chain)
	_anim.call("capture_hand_layout")
	_skip = _speed_btn.duplicate() as Button
	_skip.name = "SkipBattle"
	_skip.text = I18n.t("hud_battle_skip")
	_skip.hide()
	_skip.disabled = true
	_speed_btn.get_parent().add_child(_skip)
	_skip.pressed.connect(func() -> void: _call_root("skip_battle"))
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	# CanvasLayer 下的 Control 拿不到父级尺寸，必须自己铺满视口
	set_anchors_preset(Control.PRESET_FULL_RECT)
	size = get_viewport_rect().size
	get_viewport().size_changed.connect(_on_viewport_resized)
	_root = get_parent()
	while _root != null and not _root.has_method("train_card"):
		_root = _root.get_parent()
	if _root != null and _root.has_method("can_start_card_drag"):
		_anim.set("drag_allowed", Callable(_root, "can_start_card_drag"))
	_card_scene = load(CARD_SCENE_PATH) as PackedScene
	var bands_script := load(STAT_BANDS_PATH) as Script
	if bands_script != null:
		_stat_bands = bands_script.new()
	_build_info_desc()
	_localize_static()
	# BATON_D：玩家状态徽章 = 可编辑场景里的 PlayerStatusRail（横向贴在血条正下方）。
	_player_status = get_node_or_null("TopBar/TopFrame/TopZones/PlayerBlock/PlayerInfo/PlayerStatusRail")
	if _player_status != null:
		_player_status.call("set_fx_anchor", _avatar_wrap)
		_player_status.connect("badge_hovered", _on_player_badge_hovered)
	_ascend_hint = Label.new()
	_ascend_hint.name = "AscendHint"
	_ascend_hint.visible = false
	_ascend_hint.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_ascend_hint.z_index = 90
	_ascend_hint.add_theme_font_size_override("font_size", 22)
	_ascend_hint.add_theme_color_override("font_color", Color(1.0, 0.86, 0.48))
	_ascend_hint.add_theme_color_override("font_outline_color", Color(0.09, 0.07, 0.05, 0.95))
	_ascend_hint.add_theme_constant_override("outline_size", 5)
	add_child(_ascend_hint)
	_wire_buttons()
	_wire_anim()
	_wire_stacks()
	if _pile_viewer != null and _pile_viewer.has_signal("card_hovered"):
		_pile_viewer.connect("card_hovered", _on_preview_card_hovered)
	if _picker != null and _picker.has_signal("chosen"):
		_picker.connect("chosen", _on_abolish_chosen)
	_result_panel.visible = false
	if _toast != null:
		_toast.call("clear")
	_info.visible = false
	if _tile_detail != null:
		_tile_detail.call("hide_info")
	_balance_top_zones.call_deferred()


## 选中信息面板补一行"图鉴说明"：文案来自 ui.csv 的 unit.<id>.desc，
## 变量用当前 units.json 的数值渲染（和编辑器里的实时预览是同一份实现）。
func _build_info_desc() -> void:
	if _info == null:
		return
	_info_col = _info.get_node_or_null("InfoMargin/InfoCol") as VBoxContainer
	if _info_col == null:
		return
	_info_desc = Label.new()
	_info_desc.name = "InfoDesc"
	_info_desc.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_info_desc.add_theme_font_size_override("font_size", 11)
	_info_desc.add_theme_color_override("font_color", Color(0.72, 0.70, 0.64, 1.0))
	_info_desc.visible = false
	_info_col.add_child(_info_desc)
	var state_at := _info_state.get_index() if _info_state != null else _info_col.get_child_count() - 1
	_info_col.move_child(_info_desc, state_at + 1)


## 底部三个卡堆按钮：悬停放大提亮（参数走 juice_config）+ 点击打开检视弹窗。
## 只有图标本身会缩放 —— 抽/弃飞行的"起点/终点"读的是图标的世界矩形，缩放后依然准。
func _wire_stacks() -> void:
	var pairs := [
		[_draw_stack, _draw_icon, PILE_DRAW],
		[_discard_dock, _discard_icon, PILE_DISCARD],
		[_exhaust_stack, _exhaust_icon, PILE_EXHAUST],
	]
	for pair in pairs:
		var stack: Control = pair[0]
		var icon: Control = pair[1]
		var kind: String = pair[2]
		if stack == null or icon == null:
			continue
		stack.mouse_entered.connect(_stack_hover.bind(stack, icon, true))
		stack.mouse_exited.connect(_stack_hover.bind(stack, icon, false))
		if stack is BaseButton:
			(stack as BaseButton).pressed.connect(_open_pile.bind(kind))


func _stack_hover(stack: Control, icon: Control, on: bool) -> void:
	if _flow != FLOW_IDLE or is_modal_open():
		# 收牌/开战途中不许再玩悬停：牌堆是动画的落点，别让它跳
		icon.self_modulate = Color.WHITE
		stack.scale = Vector2.ONE
		return
	icon.self_modulate = Juice.pile_hover_tint() if on else Color.WHITE
	stack.pivot_offset = stack.size * 0.5
	var t := create_tween()
	t.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	t.tween_property(stack, "scale",
		Vector2.ONE * (Juice.pile_hover_scale() if on else 1.0), Juice.pile_hover_time())


## 牌堆检视弹窗：只读，问场景要牌堆内容（桥按稳定展示序排好，抽牌堆不暴露真实顺序）。
func _open_pile(kind: String) -> void:
	if _pile_viewer == null or _root == null or not _root.has_method("pile_cards"):
		return
	if _flow != FLOW_IDLE or is_modal_open():
		return
	var data: Dictionary = _root.call("pile_cards", kind)
	if not bool(data.get("ok", false)):
		return
	var rows: Array = data.get("rows", [])
	var metas: Array = []
	for r in rows:
		metas.append(_pile_card_meta(r as Dictionary))
	_lock_cards(true)
	_close_tooltips()
	_hide_keyword_tooltip_all()
	if not _pile_viewer.closed.is_connected(_on_pile_closed):
		_pile_viewer.closed.connect(_on_pile_closed)
	_pile_viewer.call("open", kind, metas, bool(data.get("shuffled", false)))


## BATON_13：长局战斗里查看完整持久牌组（含 + 锻造态）。
func _open_run_deck() -> void:
	if _pile_viewer == null or _root == null or not _root.has_method("run_deck_cards"):
		return
	if _flow != FLOW_IDLE or is_modal_open():
		return
	var rows: Array = _root.call("run_deck_cards")
	var metas: Array = []
	for r in rows:
		metas.append(_pile_card_meta(r as Dictionary))
	_lock_cards(true)
	_close_tooltips()
	if not _pile_viewer.closed.is_connected(_on_pile_closed):
		_pile_viewer.closed.connect(_on_pile_closed)
	_pile_viewer.call("open", "run_deck", metas, false)


func _on_pile_closed() -> void:
	_tooltip.z_index = _tooltip_z
	_hide_keyword_tooltip_all()
	if _flow == FLOW_IDLE:
		_lock_cards(false)


## 弹窗开着吗（战役战场靠它屏蔽格子悬停）
func is_modal_open() -> bool:
	return _pile_viewer != null and bool(_pile_viewer.call("is_open"))


## 立刻收起牌堆检视弹窗（截图钩子 / 兜底入口）。
func close_pile_viewer() -> bool:
	if _pile_viewer == null or not bool(_pile_viewer.call("is_open")):
		return false
	_hide_keyword_tooltip_all()
	_pile_viewer.call("close_now")
	return true


## 牌堆里的一张牌 → 卡面字典（与手牌同一套卡面规则，只是恒为可读预览态）。
func _pile_card_meta(row: Dictionary) -> Dictionary:
	var card_id := String(row.get("card_id", ""))
	var d: Dictionary = (_last_extra.get("cards", {}) as Dictionary).get(card_id, {})
	var card_type := String(row.get("card_type", d.get("card_type", "general")))
	var kind := _kind_of(card_type)
	var star := int(row.get("star", 1))
	var free := bool(row.get("free_this_turn", false))
	var upgraded := bool(row.get("upgraded", false))
	var card_vars := _vars("card_plus" if upgraded else "card", card_id)
	if card_vars.is_empty():
		card_vars = _vars("card", card_id)
	var name_key := String(row.get("name_key", ""))
	if name_key.is_empty():
		name_key = "card." + card_id
	var desc_key := String(row.get("desc_key", ""))
	var tag_line := ""
	if star > 1:
		tag_line += "★%d" % star
	if free:
		tag_line += ("" if tag_line.is_empty() else " · ") + I18n.t("battle.hand.token_free")
	if upgraded:
		tag_line += ("" if tag_line.is_empty() else " · ") + I18n.t("run.card.forged_tag")
	var desc := ""
	if not desc_key.is_empty() and I18n.has(desc_key):
		desc = I18n.tc(desc_key, card_vars)
	else:
		desc = _card_desc(kind, 0, d, _last_extra, star, free, card_id, card_vars)
	# BATON_F：牌堆检视同样显示附魔飘带（与手牌同一套卡面规则）。
	var enchant_id := String(row.get("enchantment_id", ""))
	var enchant_name := ""
	var enchant_desc := ""
	if not enchant_id.is_empty():
		var en_key := String(row.get("enchantment_name_key", ""))
		var ed_key := String(row.get("enchantment_desc_key", ""))
		if not en_key.is_empty() and I18n.has(en_key):
			enchant_name = I18n.t(en_key)
		if not ed_key.is_empty() and I18n.has(ed_key):
			enchant_desc = I18n.t(ed_key)
		if enchant_name.is_empty():
			enchant_name = I18n.t("kw_echo_name") if row.get("enchantment_effect", "") == "echo" else enchant_id
	var enchant_effect := String(row.get("enchantment_effect", ""))
	var action_tag := _card_action_tag(row, card_vars)
	var keywords := _card_keywords(row, card_vars, enchant_effect)
	return {
		"card_id": card_id,
		"kind": kind,
		"card_type": card_type,
		"lifecycle": String(row.get("lifecycle", d.get("lifecycle", "normal"))),
		"cost_cp": int(row.get("cost_cp", d.get("cost_cp", 0))),
		"units": 0,
		"star": star,
		"free_this_turn": free,
		"upgraded": upgraded,
		"available": not bool(row.get("unplayable", false)),
		"reason": "ok" if not bool(row.get("unplayable", false)) else "unplayable",
		"target_mode": String(row.get("target_mode", "none_global")),
		"display_name": _text_or(name_key, String(row.get("display_name", d.get("display_name", card_id))), card_vars),
		"tag_line": tag_line,
		"desc": desc,
		"tip": "",
		"art": _card_icon(kind, d, _last_extra),
		"action_tag": action_tag,
		"keywords": keywords,
		"enchantment_id": enchant_id,
		"enchantment_name": enchant_name,
		"enchantment_desc": enchant_desc,
		"enchantment_effect": enchant_effect,
		"enchantment_icon": String(row.get("enchantment_icon", "")),
	}


## 动画层只做表现：位置由它算，规则问 Model，格子问 3D 场景（本函数是唯一的接线处）。
func _wire_anim() -> void:
	if _anim == null:
		return
	_anim.call("setup", _hand_area, _draw_icon, _discard_icon,
		Callable(self, "_resolve_tile"), Callable(self, "_check_target"))
	_anim.connect("play_requested", _on_play_requested)
	_anim.connect("play_rejected", _on_play_rejected)
	_anim.connect("drag_changed", _on_drag_changed)
	_anim.connect("selection_changed", _on_selection_changed)
	_anim.connect("aim_changed", _on_aim_changed)
	# 2026-12-05 BATON_8：每张牌真的落进弃牌堆 → 计数 +1（配合牌堆弹跳，读数不"瞬间跳满"）


## 3D 棋盘上的高亮跟着拖拽走（格子判定在 Model，画在棋盘层）。
## 2026-12-04 BATON_3：建造牌走**双色** —— 由 Model 给出「可新建空格 + 可叠合建筑格」，
## 战场层再转交棋盘层画（空格绿 / 叠合金 / 悬停邻格光环）；其余牌仍走单格瞄准环。
func _on_aim_changed(tile: int, legal: bool) -> void:
	if _root == null:
		return
	var card: Variant = _anim.call("active_card") if _anim != null else null
	if card != null and is_instance_valid(card) \
			and str(card.get("target_mode")) == "empty_build_tile":
		if _root.has_method("set_build_aim"):
			_root.call("set_build_aim", str(card.get("card_id")), tile)
		_update_ascend_hint(tile, str(card.get("card_id")))
		return
	_hide_ascend_hint()
	# CAMP_REFORGE_04：拖到"本轮已行动"的建筑上 → 直接说清原因，而不是含糊闪红。
	if not legal and tile > 0 and int(_last_target.get("tile", 0)) == tile \
			and String(_last_target.get("reason", "")) == "no_action":
		_show_tile_hint(tile, I18n.t("battle.building.no_action"))
	if legal and tile > 0 and is_instance_valid(card) and _ascend_hint != null and int(_last_target.get("tile", 0)) == tile and str(_last_target.get("token", "")) == str(card.get("card_id")):
		var lines := PackedStringArray()
		for row in _last_target.get("production", []):
			# CAMP_REFORGE_05A：按**来源口径**（主体 / 转换 / 替换 / 命令追加 / 农场外部追加）分行说明，
			# 玩家一眼能读出"这 6 名里有 2 名是农场给的"。缺 origin 时回落到旧 source 字段。
			var origin := str(row.get("origin", row.get("source", "card")))
			var key := "battle.production." + origin
			if not I18n.has(key):
				key = "battle.production." + str(row.get("source", "card"))
			var line := I18n.t(key, {
				"star": row.star, "unit": I18n.t("unit." + str(row.unit)), "n": row.count})
			# CAMP_REFORGE_05B：把本次征募锁定的局部装备（铁匠铺）直接写进预览行，悬停卡牌与正式产出同一口径。
			var gear_parts := PackedStringArray()
			for st in row.get("statuses", []):
				var sid := str((st as Dictionary).get("status_id", ""))
				var sk := "status." + sid + ".name"
				gear_parts.append(I18n.t("support.effect.status", {
					"status": I18n.t(sk) if I18n.has(sk) else sid,
					"n": int((st as Dictionary).get("stacks", 0))}))
			if not gear_parts.is_empty():
				line += "（" + " / ".join(gear_parts) + "）"
			if int(row["pass"]) > 0:
				line = I18n.t("battle.production.echo", {"line": line})
			lines.append(line)
		if not lines.is_empty():
			_production_visible = true
			_show_tile_hint(tile, "\n".join(lines))
	if _root.has_method("clear_build_aim"):
		_root.call("clear_build_aim")
	if not _root.has_method("set_aim_tile"):
		return
	var state := "none"
	if tile > 0:
		state = "legal" if legal else "illegal"
	_root.call("set_aim_tile", tile, state)


## BATON_9：悬停 2★ 同名建筑 + 1★ 建造卡（或任意组合会顶到 3★）时，
## 在棋盘格上方显示一行极简提示"将升至满星 3★"。判定完全来自 Model 的 target_check。
func _update_ascend_hint(tile: int, token: String) -> void:
	if _ascend_hint == null or tile <= 0 or token.is_empty():
		_hide_ascend_hint()
		return
	var check: Dictionary = _check_target(token, tile)
	if not bool(check.get("ok", false)) or not bool(check.get("will_max_star", false)):
		_hide_ascend_hint()
		return
	var dest := int(check.get("upgrade_to_star", 0))
	if dest < 3:
		_hide_ascend_hint()
		return
	_show_tile_hint(tile, I18n.t("battle.hud.ascend_to_max"))


func _show_tile_hint(tile: int, text: String, lift_px: float = 46.0) -> void:
	_ascend_hint.text = text
	_ascend_hint.visible = true
	_ascend_hint.reset_size()
	var sp := Vector2.ZERO
	if _root.has_method("screen_pos_of_tile"):
		sp = _root.call("screen_pos_of_tile", tile)
	var box := _ascend_hint.size
	var view := get_viewport().get_visible_rect().size
	var top := sp.y - box.y - lift_px
	if top < 0.0:
		top = sp.y + lift_px
	_ascend_hint.position = Vector2(clampf(sp.x - box.x * 0.5, 0.0, maxf(view.x - box.x, 0.0)), clampf(top, 0.0, maxf(view.y - box.y, 0.0)))


func _hide_ascend_hint() -> void:
	_production_visible = false
	if _ascend_hint != null:
		_ascend_hint.visible = false


## CAMP_REFORGE_04：建筑拖动时的一行极简提示（复用格子上方既有提示条）。
## 只读 Model 预览里的 op / to_star_after / loses_star / valid；界面不重算合并公式。
func show_building_hint(info: Dictionary) -> void:
	var to := int(info.get("to_tile", 0))
	if to <= 0:
		hide_building_hint()
		return
	if not bool(info.get("ok", false)):
		var reason := String(info.get("reason", ""))
		var key := "battle.building.no_action" \
			if reason == "no_action" or reason == "target_no_action" \
			else "battle.building.invalid"
		_show_tile_hint(to, I18n.t(key), 104.0)
		return
	var op := String(info.get("op", ""))
	var text := ""
	match op:
		"move":
			text = I18n.t("battle.building.move")
		"swap":
			text = I18n.t("battle.building.swap")
		"merge":
			text = I18n.t("battle.building.merge", {"star": int(info.get("to_star_after", 0))})
			if bool(info.get("loses_star", false)):
				text += "\n" + I18n.t("battle.building.merge_loss")
		_:
			text = I18n.t("battle.building.invalid")
	# CAMP_REFORGE_05B：支援建筑拖动时，直接显示"移动后会支援哪座建筑 / 当前无合法目标"。
	var sup := TooltipData.building_support_text(info.get("support_out", []),
		bool(info.get("support_capable", false)))
	if not sup.is_empty():
		text += "\n" + sup
	_show_tile_hint(to, text, 104.0)


func hide_building_hint() -> void:
	_hide_ascend_hint()


func _resolve_tile(screen_pos: Vector2) -> int:
	if _root == null or not _root.has_method("aim_tile_at_screen"):
		return 0
	var hit: Dictionary = _root.call("aim_tile_at_screen", screen_pos)
	return int(hit.get("tile", 0))


func _check_target(token: String, tile: int) -> Dictionary:
	if _root == null or not _root.has_method("target_check"):
		return {"ok": true, "reason": "ok", "code": "ok", "mode": "none_global"}
	var check: Dictionary = _root.call("target_check", token, tile)
	_last_target = check
	return check


func _on_viewport_resized() -> void:
	size = get_viewport_rect().size
	_anim.call("relayout", false)
	# 换分辨率/开关面板时整栈收起：宁可关掉也不让旧版式留在屏幕上被裁切
	_close_tooltips()
	_balance_top_zones.call_deferred()


## 顶栏配重（2026-12-05 BATON_5）：敌人本体迁到右侧舞台后，右边只剩「金币/卷轴 + 功能按钮」，
## 比左边的玩家块窄 —— HBox 会把回合块整体推偏，横幅落点也跟着偏。
## 做法：量出回合块真实中心与屏幕中线的差，把左块最小宽度补 2×差（HBox 里左宽 +X 会让
## 居中块中心右移 X/2）。**一帧只调一次**：容器排序是延迟的，同帧连调会拿旧矩形重复补偿。
func _balance_top_zones() -> void:
	if _top_zones == null or _player_block == null or _round_block == null:
		return
	if not is_instance_valid(_top_zones) or not is_instance_valid(_round_block):
		return
	for _i in 4:
		await get_tree().process_frame
		if not is_instance_valid(_player_block) or not is_instance_valid(_round_block):
			return
		var vp_w := get_viewport_rect().size.x
		var delta := vp_w * 0.5 - _round_block.get_global_rect().get_center().x
		if absf(delta) < 0.75:
			return
		_player_block.custom_minimum_size.x = clampf(
			_player_block.custom_minimum_size.x + delta * 2.0, 0.0, vp_w * 0.45)


## 顶栏回合块中心相对屏幕中线的偏差（--check 断言"正中"用；正数 = 偏右）。
func topbar_center_offset() -> float:
	if _round_block == null or not is_instance_valid(_round_block):
		return -1.0
	return _round_block.get_global_rect().get_center().x - get_viewport_rect().size.x * 0.5


# ===========================================================================
# BATON_11：玩家头像（左上角）的固定槽位 / 反击受击演出
#   · AvatarWrap 由 HBox 排版、位置不可篡改；
#   · 内层 AvatarShake 恒以 Vector2.ZERO 为基准，受击结束强制写回；
#   · 震动幅度 / 闪红时长 / 粒子 / 跳字全部读 juice_config.json。
# ===========================================================================
func player_avatar_rect() -> Rect2:
	if _avatar_wrap == null or not is_instance_valid(_avatar_wrap):
		return Rect2()
	return _avatar_wrap.get_global_rect()


## 头像震动层当前偏移（--check 的归位断言读它；0 = 精准归位）。
func player_avatar_offset() -> float:
	if _avatar_shake == null or not is_instance_valid(_avatar_shake):
		return -1.0
	return _avatar_shake.position.length()


func player_avatar_probe() -> String:
	return "off=%.4f shake=%d shatter=%d" % [
		player_avatar_offset(), 1 if (_avatar_shake_tween != null and _avatar_shake_tween.is_valid()) else 0,
		1 if _avatar_shattered else 0]


## 玩家战败反击：每一颗暗红光团命中玩家头像时调用一次。
func player_avatar_hit_fx(hp_lost: int = 1) -> void:
	if _avatar_shake == null or not is_instance_valid(_avatar_shake):
		return
	if _avatar_shake_tween != null and _avatar_shake_tween.is_valid():
		_avatar_shake_tween.kill()
	_avatar_shake.position = Vector2.ZERO
	var amp := Juice.raid_avatar_shake_amp()
	var dur := Juice.raid_avatar_shake_sec()
	var steps := 5
	var tw := create_tween()
	for i in steps:
		var k := 1.0 - float(i) / float(steps)
		var dx := amp * k * (1.0 if i % 2 == 0 else -1.0)
		tw.tween_property(_avatar_shake, "position",
			Vector2(dx, -amp * 0.32 * k), dur / float(steps))
	tw.tween_property(_avatar_shake, "position", Vector2.ZERO, Juice.raid_avatar_shake_recover_sec())
	tw.tween_callback(func() -> void: _avatar_shake.position = Vector2.ZERO)
	_avatar_shake_tween = tw
	# 闪白 → 闪红 → 收干净
	if _avatar_flash != null and is_instance_valid(_avatar_flash):
		var a := Juice.raid_avatar_flash_alpha()
		var total := Juice.raid_avatar_flash_sec()
		_avatar_flash.visible = true
		_avatar_flash.modulate = Color(1.0, 1.0, 1.0, a)
		var ft := create_tween()
		ft.tween_property(_avatar_flash, "modulate", Color(1.0, 0.26, 0.18, a * 0.9), total * 0.30)
		ft.tween_property(_avatar_flash, "modulate:a", 0.0, total * 0.70)
		ft.tween_callback(func() -> void: _avatar_flash.visible = false)
	_spawn_avatar_particles()
	_spawn_avatar_float(maxi(hp_lost, 1))


## 头像周围的暗红/暖白粒子溅射（数量/速度/寿命读 juice）。
func _spawn_avatar_particles() -> void:
	var count := Juice.raid_avatar_hit_particles()
	if count <= 0 or _avatar_wrap == null:
		return
	var center := _avatar_wrap.get_global_rect().get_center()
	var speed := Juice.raid_avatar_particle_speed()
	var life := Juice.raid_avatar_particle_sec()
	for i in count:
		var dot := ColorRect.new()
		dot.color = Color(1.0, 0.34, 0.24, 0.95) if i % 3 else Color(1.0, 0.92, 0.82, 1.0)
		dot.mouse_filter = Control.MOUSE_FILTER_IGNORE
		var s := 3.0 + float(i % 4) * 1.6
		dot.size = Vector2(s, s)
		dot.position = center - Vector2(s, s) * 0.5
		add_child(dot)
		var ang := TAU * float(i) / float(maxi(count, 1)) + 0.37
		var dist := speed * (0.45 + float(i % 5) * 0.14)
		var tw := create_tween().set_parallel(true)
		tw.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
		tw.tween_property(dot, "position",
			dot.position + Vector2(cos(ang), sin(ang)) * dist, life)
		tw.tween_property(dot, "modulate:a", 0.0, life)
		tw.chain().tween_callback(dot.queue_free)


## 头像旁的大号红字扣血跳字（字号/描边/上升距离/寿命读 juice）。
func _spawn_avatar_float(amount: int) -> void:
	if _avatar_wrap == null:
		return
	var lbl := Label.new()
	lbl.text = "-%d" % amount
	var fs := Juice.raid_avatar_float_size()
	lbl.add_theme_font_size_override("font_size", fs)
	lbl.add_theme_color_override("font_color", Color(1.0, 0.28, 0.20, 1.0))
	lbl.add_theme_color_override("font_outline_color", Color(0.06, 0.04, 0.03, 0.96))
	lbl.add_theme_constant_override("outline_size", Juice.raid_avatar_float_outline())
	lbl.add_theme_color_override("font_shadow_color", Color(0.05, 0.04, 0.03, 0.9))
	lbl.add_theme_constant_override("shadow_offset_y", 2)
	lbl.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	lbl.mouse_filter = Control.MOUSE_FILTER_IGNORE
	lbl.z_index = 120
	var rect := _avatar_wrap.get_global_rect()
	var w := maxf(float(fs) * 3.2, 96.0)
	# 头像贴着屏幕左缘：扣血跳字必须把左缘夹进安全区，不能只露出一条竖杠。
	lbl.position = Vector2(maxf(rect.get_center().x - w * 0.5, 6.0),
		rect.position.y + Juice.raid_avatar_float_offset_y())
	lbl.size = Vector2(w, float(fs) * 1.6)
	add_child(lbl)
	var sec := Juice.raid_avatar_float_sec()
	var tw := create_tween().set_parallel(true)
	tw.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
	tw.tween_property(lbl, "position:y", lbl.position.y - Juice.raid_avatar_float_rise(), sec)
	tw.tween_property(lbl, "modulate:a", 0.0, sec * 0.5).set_delay(sec * 0.5)
	tw.chain().tween_callback(lbl.queue_free)


## 反演出期间逐颗扣减的预览血量（<0 = 回到 view 真值）。
func set_hp_preview(hp: float) -> void:
	_hp_preview = maxf(hp, 0.0)
	_set_hp_display(_hp_preview, int(round(_hp_display_max)), false)


func clear_hp_preview() -> void:
	_hp_preview = -1.0


# ===========================================================================
# BATON_14：玩家血条 —— display_hp 解耦 + 白血追赶条 + 0 血头像裂开
# ===========================================================================
func _set_hp_display(value: float, hp_max: int, immediate: bool) -> void:
	if _hp_fill == null or _hp_fill.get_parent() == null:
		return
	_hp_display_max = float(maxi(hp_max, 1))
	var next := clampf(value, 0.0, _hp_display_max)
	var full_w0: float = float(_hp_fill.get_parent().size.x)
	if _hp_display < 0.0:
		_hp_display = next
		var start_right := full_w0 * clampf(next / _hp_display_max, 0.0, 1.0)
		_hp_fill.offset_right = start_right
		_hp_trail.offset_right = start_right
		if _hp_value != null:
			_hp_value.text = I18n.t("battle.hud.hp", {
				"hp": int(round(next)), "max": int(round(_hp_display_max))})
		return
	if is_equal_approx(next, _hp_display) and not immediate:
		return
	var before := _hp_display
	_hp_display = next
	var full_w: float = float(_hp_fill.get_parent().size.x)
	var target_right := full_w * clampf(next / _hp_display_max, 0.0, 1.0)
	var before_right := full_w * clampf(before / _hp_display_max, 0.0, 1.0)
	_hp_fill.offset_right = target_right
	if _hp_value != null:
		_hp_value.text = I18n.t("battle.hud.hp", {
			"hp": int(round(next)), "max": int(round(_hp_display_max))})
	if immediate or next >= before:
		if _hp_trail_tween != null and _hp_trail_tween.is_valid():
			_hp_trail_tween.kill()
		_hp_trail.offset_right = maxf(target_right, before_right)
		return
	_hp_trail.offset_right = maxf(_hp_trail.offset_right, before_right)
	if _hp_trail_debug_hold:
		return
	if _hp_trail_tween != null and _hp_trail_tween.is_valid():
		_hp_trail_tween.kill()
	_hp_trail_tween = create_tween()
	_hp_trail_tween.tween_interval(Juice.hpbar_trail_hold_sec())
	_hp_trail_tween.tween_property(_hp_trail, "offset_right", target_right,
		Juice.hpbar_trail_fall_sec()).set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)


## 截图/自检：把玩家白血条定格住（不再滑落），让"主血条 + 残条"同框。
func debug_hold_hp_trail(on: bool) -> void:
	_hp_trail_debug_hold = on
	if on and _hp_trail_tween != null and _hp_trail_tween.is_valid():
		_hp_trail_tween.kill()


## 自检钩子：设定显示血量的初始基准（不伪造动画，只把 max/当前值落到真实控件上）。
func debug_set_hp(value: float, hp_max: int) -> void:
	_hp_display_max = float(maxi(hp_max, 1))
	_hp_display = -1.0
	_set_hp_display(value, hp_max, true)


func hpbar_probe() -> String:
	return "fill=%.1f trail=%.1f hp=%d max=%d shatter=%d" % [
		_hp_fill.offset_right, _hp_trail.offset_right,
		int(round(maxf(_hp_display, 0.0))), int(round(_hp_display_max)),
		1 if _avatar_shattered else 0]


## 玩家 0 血：头像裂成两半（誓字）+ 裂纹贴图 + 暗金碎屑 + 重击震动。
func player_avatar_shatter() -> void:
	if _avatar_shattered or _avatar_wrap == null:
		return
	_avatar_shattered = true
	# 裂开 = 血量归零的视觉终点：血条与数字先落到 0（缓冲条保留最后一截白血）。
	_set_hp_display(0.0, int(round(_hp_display_max)), false)
	var path := Juice.settle_avatar_shatter_texture()
	if ResourceLoader.exists(path):
		_avatar_shatter.texture = load(path) as Texture2D
	_avatar_shatter.visible = true
	_avatar_shatter.modulate = Color(1, 1, 1, 0)
	var ft := create_tween()
	ft.tween_property(_avatar_shatter, "modulate:a", 1.0, 0.08)
	var glyph := _avatar_wrap.find_child("AvatarGlyph", true, false) as Control
	# 裂成两半：预制的可编辑场景（两片裁切半幅的字向左右错开、变暗）。
	var split := AVATAR_SHATTER_SPLIT.instantiate() as Control
	split.name = "AvatarShatterSplit"
	split.z_index = 4
	split.modulate = Color(0.68, 0.60, 0.50, 1.0)
	_avatar_wrap.add_child(split)
	var glyph_text := "" if glyph == null else str(glyph.get("text"))
	for node_path in ["LeftClip/LeftGlyph", "RightClip/RightGlyph"]:
		var lbl := split.get_node_or_null(node_path) as Label
		if lbl != null:
			lbl.text = glyph_text
	if glyph != null:
		glyph.visible = false
	_avatar_shake_storm()
	_spawn_avatar_particles()
	_spawn_avatar_shatter_shards()


func _avatar_shake_storm() -> void:
	if _avatar_shake == null:
		return
	if _avatar_shake_tween != null and _avatar_shake_tween.is_valid():
		_avatar_shake_tween.kill()
	_avatar_shake.position = Vector2.ZERO
	var amp := Juice.settle_shatter_shake_amp() * 0.8
	var dur := Juice.settle_shatter_shake_sec()
	var tw := create_tween()
	var steps := 6
	for i in steps:
		var k := 1.0 - float(i) / float(steps)
		var dx := amp * k * (1.0 if i % 2 == 0 else -1.0)
		tw.tween_property(_avatar_shake, "position", Vector2(dx, -amp * 0.3 * k), dur / float(steps))
	tw.tween_property(_avatar_shake, "position", Vector2.ZERO, 0.06)
	tw.tween_callback(func() -> void: _avatar_shake.position = Vector2.ZERO)
	_avatar_shake_tween = tw


func _spawn_avatar_shatter_shards() -> void:
	var count := Juice.settle_shatter_shard_count()
	var speed := Juice.settle_shatter_shard_speed() * 0.7
	var life := Juice.settle_shatter_shard_sec()
	var rect := _avatar_wrap.get_global_rect()
	var center := rect.get_center()
	for i in count:
		var shard := ColorRect.new()
		shard.color = Color(0.85, 0.62, 0.32, 0.95) if i % 2 == 0 else Color(0.58, 0.42, 0.20, 0.95)
		shard.mouse_filter = Control.MOUSE_FILTER_IGNORE
		var sz := 3.0 + float(i % 4) * 1.8
		shard.size = Vector2(sz, sz)
		shard.position = center - Vector2(sz, sz) * 0.5
		shard.z_index = 6
		add_child(shard)
		var ang := TAU * float(i) / float(maxi(count, 1)) + 0.23
		var dist := speed * (0.4 + float(i % 5) * 0.12)
		var tw := create_tween().set_parallel(true)
		tw.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
		tw.tween_property(shard, "position", shard.position + Vector2(cos(ang), sin(ang)) * dist, life)
		tw.tween_property(shard, "modulate:a", 0.0, life)
		tw.chain().tween_callback(shard.queue_free)


## 静态文案（场景里写的是中文占位，运行时统一换成 I18n；改语言只改 ui.csv）
func _localize_static() -> void:
	_hp_value.text = I18n.t("battle.hud.hp", {"hp": 0, "max": 0})
	_gold_value.text = "0"
	_map_button.tooltip_text = I18n.t("battle.hud.map_tip")
	_run_deck_btn.tooltip_text = I18n.t("run.battle.deck_tip")
	_settings_button.tooltip_text = I18n.t("battle.hud.settings_tip")
	_boost_badge.text = ""
	if _toast != null:
		_toast.call("clear")
	_result_label.text = ""
	_round_label.text = I18n.t("battle.hud.round_only", {"n": 1})
	_phase_label.text = I18n.t("battle.phase.planning")
	_start_btn.text = I18n.t("battle.start")
	_restart_btn.text = I18n.t("battle.restart")
	_speed_btn.text = I18n.t("battle.speed_button", {"x": "1"})
	# §2.3 防误触：倍速按钮绝不接受键盘焦点 —— 否则空格/回车会"按"它，
	# 一局里连按几下就是连切几档。tscn 里已经写了 focus_mode=0，这里再钉一次，
	# 防止以后有人在编辑器里手滑改成 ALL。
	_speed_btn.focus_mode = Control.FOCUS_NONE
	# CP 徽记：**单行横排**（`3/3`），永不换行、永不竖排
	_cp_value.text = "0/0"
	_cp_value.autowrap_mode = TextServer.AUTOWRAP_OFF
	# 卷轴槽：**不再自己造第二组**。长局里 RunRoot 会把「金币旁唯一那组 3 槽」
	# 临时挂进 ScrollSlotHost（见 RunRoot._mount_scroll_bar）；单场调试时宿主为空。
	_scroll_slots.mouse_filter = Control.MOUSE_FILTER_IGNORE


## 卷轴栏宿主（RunRoot 把唯一的 ScrollSlotBar 实例挂到这里；单场调试时为空容器）。
func scroll_slot_host() -> Control:
	return _scroll_slots


func _wire_buttons() -> void:
	_start_btn.pressed.connect(_on_start_pressed)
	_speed_btn.pressed.connect(_toggle_speed)
	_restart_btn.pressed.connect(func() -> void: _call_root("restart"))
	_map_button.pressed.connect(_on_map_pressed)
	_run_deck_btn.pressed.connect(_open_run_deck)
	_settings_button.pressed.connect(_on_settings_pressed)
	# 暖金主按钮的悬停/按下微动效（只动 scale，不动 position —— 布局归容器；数值走 juice_config）
	_start_btn.mouse_entered.connect(func() -> void: _btn_scale(Juice.button_hover_scale(), Juice.button_hover_time()))
	_start_btn.mouse_exited.connect(func() -> void: _btn_scale(1.0, Juice.button_release_time()))
	_start_btn.button_down.connect(func() -> void: _btn_scale(Juice.button_press_scale(), Juice.button_press_time()))
	_start_btn.button_up.connect(func() -> void: _btn_scale(Juice.button_hover_scale(), Juice.button_hover_time()))


## 【结束规划】的唯一入口：**先收牌，再换场**（2026-11-29 第 7 棒）。
## 幂等：连点两下只算一次；点下去立刻置灰，所有手牌同时锁死（不响应拖拽/点击/悬停）。
func _on_start_pressed() -> void:
	if _flow != FLOW_IDLE:
		return
	if _last_phase != PHASE_PLANNING:
		return
	# 先接走"收牌"这活（立刻锁输入），再请场景把阶段锁死；场景刷新回来时不会再进第二次
	if not begin_end_planning():
		return
	_call_root("request_end_planning")


## **收牌接管**（非协程，立刻返回"接没接"）：
## 返回 true = 由本 HUD 负责把牌收完再回执场景；false = 已经在收了 / 没有动画层。
## 场景侧 `begin_execution()` 用它判断"有没有人接手收牌"，没人接手就直接换场。
func begin_end_planning() -> bool:
	if _flow != FLOW_IDLE:
		return false
	if _anim == null or not is_instance_valid(_anim):
		return false
	_flow = FLOW_CLOSING
	_hide_keyword_tooltip_all()
	_lock_cards(true)
	_start_btn.disabled = true
	_hand_sig = ""
	_farewell_done = true
	_was_planning = false
	_run_end_planning_sequence()
	return true


## 结束规划时序（CAMP_REFORGE_06A）：未打出的普通手牌跨轮保留 —— 不再把手牌飞进弃牌堆；
## 锁输入后只走一小拍（0.10s）让玩家看见按钮反应，然后回执换场。任何情况下都不会挂死。
func _run_end_planning_sequence() -> void:
	await get_tree().create_timer(BEAT_BEFORE_TRANSITION).timeout
	_flow = FLOW_TRANSITION
	# 场景侧确认：幕布压下来 → 换战斗场景 → 3s 列阵倒计时
	_call_root("confirm_end_planning")


## 手牌锁：收牌途中不许再拿起任何一张（也不许弹 tooltip）。
func _lock_cards(on: bool) -> void:
	if on:
		_hide_keyword_tooltip_all()
	if _anim != null and is_instance_valid(_anim):
		_anim.call("set_locked", on)


func _btn_scale(target: float, dur: float) -> void:
	if _start_btn == null:
		return
	if _btn_tween != null and _btn_tween.is_valid():
		_btn_tween.kill()
	_start_btn.pivot_offset = _start_btn.size * 0.5
	_btn_tween = create_tween()
	_btn_tween.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	_btn_tween.tween_property(_start_btn, "scale", Vector2.ONE * target, dur)


## 截图钩子：重播一次重洗演出（纯表现，不碰牌堆状态）。
func replay_reshuffle() -> bool:
	if _anim == null or not is_instance_valid(_anim):
		return false
	var span := float(_anim.call("preview_reshuffle"))
	if span <= 0.0:
		return false
	_reshuffle_shows += 1
	return true


func _call_root(method: String) -> void:
	if _root != null and _root.has_method(method):
		_root.call(method)


func _toggle_speed() -> void:
	if _root == null:
		return
	# §2.3：倍速只走「下一档」这一个入口（战役战场.cycle_time_scale）。
	# 这里绝不自己算 2 倍 / 叠乘 —— 那是"连点几下把整场跑完"的来源。
	if _root.has_method("cycle_time_scale"):
		_root.call("cycle_time_scale")
		return
	var cur := float(_root.get("time_scale"))
	_root.call("set_time_scale", 2.0 if cur < 1.5 else 1.0)


## 顶部右侧的"杀戮尖塔式路线图"按钮：长局里由 RunRoot 绑成只读大地图浮层。
func _on_map_pressed() -> void:
	_pulse(_map_button)
	map_requested.emit()


## RunRoot 注入唯一的开关回调（战斗内也能打开只读大地图）。
func bind_map_requested(cb: Callable) -> void:
	if not map_requested.is_connected(cb):
		map_requested.connect(cb)


## 设置齿轮：本版只做外壳与点击反馈（真正的设置面板还没做，绝不放假的开关）。
func _on_settings_pressed() -> void:
	_pulse(_settings_button)
	_show_toast(I18n.t("battle.hud.settings_tip"), 1.2)


func _pulse(c: Control) -> void:
	if _flash != null and _flash.is_valid():
		_flash.kill()
	c.pivot_offset = c.size * 0.5
	_flash = create_tween()
	_flash.tween_property(c, "scale", Vector2(1.12, 1.12), 0.08)
	_flash.tween_property(c, "scale", Vector2.ONE, 0.12)


# ===========================================================================
# 每帧刷新（由 战役战场._refresh 以 10Hz 调用）
# ===========================================================================
func refresh(state: Dictionary, view: Dictionary, phase: String, seconds: float,
		selected_count: int, extra: Dictionary) -> void:
	_last_state = state
	_last_phase = phase
	_last_extra = extra
	# BATON_05B：阶段切换 / 收牌换场 / 结算期间，关键词小卡零延迟收起（绝不跨阶段滞留）。
	if phase != PHASE_PLANNING or _flow != FLOW_IDLE:
		_hide_keyword_tooltip_all()
	_text_vars = extra.get("text_vars", _text_vars)
	_refresh_top(state, view, phase, seconds, extra)
	_refresh_bottom(state, phase, extra)
	_refresh_actions(state, phase, extra)
	_refresh_toast(extra)
	_refresh_info(extra)
	_refresh_merge_fx(extra)
	_result_panel.visible = phase == "result"
	if phase == "result":
		_result_label.text = String(extra.get("status", ""))
	_refresh_phase_fx(phase)
	_refresh_blueprint(state, phase, extra)
	_sync_hand(state, phase, extra)
	_sync_picker(state)
	_sync_permanent_badges(state, extra)


## CAMP_REFORGE_06B：把 Model 的蓝图快照交给常驻蓝图栏（5 槽固定显示；执行阶段锁定）。
func _refresh_blueprint(_state: Dictionary, phase: String, extra: Dictionary) -> void:
	if _blueprint_bar == null or not is_instance_valid(_blueprint_bar):
		return
	var bp: Dictionary = extra.get("blueprint_state", {})
	var buildings: Dictionary = extra.get("buildings", {})
	_blueprint_bar.call("apply", bp, buildings, phase, phase != PHASE_PLANNING)
	_blueprint_bar.visible = not phase.begins_with("allocation")


## 常驻蓝图栏节点（战役战场接线拖放信号用）。
func blueprint_bar() -> Control:
	return _blueprint_bar


## 常驻蓝图栏探针（截图/自检读；权威数值仍以 Model 的 blueprint_probe 为准）。
func blueprint_probe() -> String:
	if _blueprint_bar == null or not is_instance_valid(_blueprint_bar):
		return "slots=0"
	return "%s | %s" % [String(_blueprint_bar.call("probe")), String(_blueprint_bar.call("slots_probe"))]


## 蓝图栏真实渲染探针（图标/名称/费用/次数/已用印章/禁用态/幽灵）；规则数值仍以 Model 探针为准。
func blueprint_render_probe() -> String:
	if _blueprint_bar == null or not is_instance_valid(_blueprint_bar):
		return ""
	return String(_blueprint_bar.call("render_probe"))


## 取消蓝图栏上正在进行的拖动（阶段切换 / ESC / 外部强制取消）。
func cancel_blueprint_drag() -> void:
	if _blueprint_bar != null and is_instance_valid(_blueprint_bar):
		_blueprint_bar.call("cancel_active", true)


## 蓝图拖动时悬停在目标格上的提示条（复用格子上方既有提示条；文案全部来自 Model 预览与 ui.csv）。
func show_blueprint_hint(info: Dictionary) -> void:
	if _ascend_hint == null:
		return
	var tile := int(info.get("tile", 0))
	if tile <= 0:
		hide_blueprint_hint()
		return
	var id := String(info.get("blueprint_id", ""))
	var bname := _blueprint_display_name(id)
	if not bool(info.get("valid", false)):
		_show_tile_hint(tile, I18n.t("battle.blueprint.reason." + String(info.get("reason", "illegal_tile"))), 104.0)
		return
	var cost := int(info.get("cost_cp", 0))
	if String(info.get("action", "")) == "upgrade":
		_show_tile_hint(tile, I18n.t("battle.blueprint.hint_upgrade", {
			"name": bname, "star": int(info.get("result_star", 0)), "cost": cost}), 104.0)
	else:
		_show_tile_hint(tile, I18n.t("battle.blueprint.hint_build", {"name": bname, "cost": cost}), 104.0)


func hide_blueprint_hint() -> void:
	_hide_ascend_hint()


## CAMP_REFORGE_06B 探针：当前蓝图拖动提示条的真实显示文案（隐藏 / 被生产提示占用时返回 none）。
func blueprint_hint_probe() -> String:
	if _ascend_hint == null or not _ascend_hint.visible or _production_visible:
		return "none"
	return _ascend_hint.text


func _blueprint_display_name(blueprint_id: String) -> String:
	var key := "building." + blueprint_id
	if I18n.has(key):
		return I18n.t(key)
	var defs: Dictionary = _last_extra.get("buildings", {})
	var def: Dictionary = defs.get(blueprint_id, {}) if defs.get(blueprint_id, {}) is Dictionary else {}
	return String(def.get("display_name", blueprint_id))


## 取某个实体的模板变量（找不到返回空字典：模板里的 {x} 会原样保留，不会崩）。
func _vars(kind: String, id: String) -> Dictionary:
	if id.is_empty():
		return {}
	var bucket: Dictionary = _text_vars.get(kind, {})
	return bucket.get(id, {})


## 有这条 key 就用 CSV 的（编辑器「说明文案」里可改），否则用调用方给的兜底。
func _text_or(key: String, fallback: String, vars: Dictionary = {}) -> String:
	if not I18n.has(key):
		return fallback
	return I18n.tc(key, vars) if not vars.is_empty() else I18n.t(key)


func _refresh_top(state: Dictionary, view: Dictionary, phase: String, seconds: float,
		extra: Dictionary) -> void:
	var hp := int(round(float(view.get("player_hp", 0.0))))
	# BATON_11：反演出期间由逐颗光团推进预览血量（血条实时扣减）；
	# 结算后的真实值早已在 view 里，这里只是"慢一拍让玩家看见撞到才掉"。
	if _hp_preview >= 0.0:
		hp = int(round(_hp_preview))
	var hp_max := int(round(float(view.get("player_hp_max", 0.0))))
	_hp_value.text = I18n.t("battle.hud.hp", {"hp": hp, "max": hp_max})
	# 健康 = 暖白大字（读得清）；掉到 35% 以下才转血红（唯一的"危险"色）
	_hp_value.add_theme_color_override("font_color",
		Color(0.973, 0.933, 0.855) if hp_max > 0 and hp > float(hp_max) * 0.35
		else Color(0.965, 0.365, 0.302))
	if _hp_fill != null and _hp_fill.get_parent() != null:
		_set_hp_display(float(hp), hp_max, false)
	# BATON_9：本体状态图标（规划/战斗都可见；力量/敏捷/虚弱/力竭/脆弱/易伤）。
	if _player_status != null:
		_player_status.call("apply", state.get("player_statuses", []), extra.get("status_meta", {}))
		_player_status.tooltip_text = String(state.get("player_status_summary", ""))
	var run_active := bool(extra.get("run_active", false))
	_gold_value.text = str(int(extra.get("run_gold", extra.get("gold", 0)))) if run_active \
		else str(int(extra.get("gold", 0)))
	if _run_deck_btn != null:
		_run_deck_btn.visible = run_active
	# 回合号 = Model 的 PlanningIndex（第 1 次规划就是 1，战斗期沿用同一个数）
	var round_no := maxi(int(state.get("planning_index", 1)), 1)
	if run_active:
		_round_label.text = I18n.t("run.battle.layer_round", {
			"layer": int(extra.get("run_layer", 1)),
			"layers": int(extra.get("run_layers", 7)),
			"n": round_no})
	else:
		_round_label.text = I18n.t("battle.hud.round_only", {"n": round_no})
	match phase:
		"battle":
			_phase_label.text = I18n.t("battle.phase.combat")
			_timer_label.text = "%02d" % int(ceil(maxf(seconds, 0.0)))
		"allocation":
			_phase_label.text = I18n.t("battle.hud.alloc_short")
			_timer_label.text = "--"
		"result":
			_phase_label.text = I18n.t("battle.phase.result")
			_timer_label.text = "--"
		_:
			_phase_label.text = I18n.t("battle.phase.planning")
			_timer_label.text = "--"
	_announce_phase(phase, round_no)


## 阶段横幅：**只在"进入规划 / 进入战斗"的那一次**压出缎带，然后上浮收进顶栏回合位。
## （同阶段每 0.1s 的刷新绝不重播；分伤/结算不播。）
func _announce_phase(phase: String, round_no: int) -> void:
	if phase != PHASE_PLANNING and phase != "battle":
		return
	if phase == _announced_phase:
		return
	_announced_phase = phase
	if _banner == null or not is_instance_valid(_banner):
		return
	var title := I18n.t("battle.phase.planning") if phase == PHASE_PLANNING \
		else I18n.t("battle.phase.combat")
	var sub := I18n.t("battle.phase.round", {"n": round_no})
	_play_banner_after_layout(title, sub)


## **先等一帧排版**再播（2026-11-29 第 7 棒）：第 1 回合的顶栏容器在这一帧才跑完
## 首次 rect 计算，早一帧采样就是 (0, 0)。落点本身也不缓存 —— 传 Callable，
## 由横幅在收尾的每一帧重新问一次（双保险，顶层还有 X<25% 兜底）。
func _play_banner_after_layout(title: String, sub: String) -> void:
	await get_tree().process_frame
	if _banner == null or not is_instance_valid(_banner):
		return
	if not _banner.recycled.is_connected(_on_banner_recycled):
		_banner.recycled.connect(_on_banner_recycled)
	_banner.call("play", title, sub, Callable(self, "banner_target"))


## 横幅收尾落点 = 顶栏 Z3 回合位的**当前**屏幕中心（每次调用都现算）。
func banner_target() -> Vector2:
	if _round_block != null and is_instance_valid(_round_block):
		var r := _round_block.get_global_rect()
		var c := r.get_center()
		if r.size.x > 1.0 and c.x > 0.0:
			return c
	if _round_label != null and is_instance_valid(_round_label):
		return _round_label.get_global_rect().get_center()
	return Vector2(size.x * 0.5, 58.0)


## 缎带飞进回合位：回合读数脉冲一下（1.0 → 1.18 → 1.0，0.14s），提示"阶段记在这儿"。
func _on_banner_recycled() -> void:
	if _round_block == null or not is_instance_valid(_round_block):
		return
	_round_block.pivot_offset = _round_block.size * 0.5
	var t := create_tween()
	t.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	t.tween_property(_round_block, "scale", Vector2(1.18, 1.18), 0.07)
	t.tween_property(_round_block, "scale", Vector2.ONE, 0.07)


## 卡堆计数弹跳由动画层 `punch()` 负责（每落一张牌一次），HUD 不再重复一份。


## 选中信息（只读）：这是"选中己方/敌方单位"唯一会发生的事。
## 状态栏复用 `单位状态栏.tscn`（同一份数据源：UnitView.Statuses + status_effects.json）。
func _refresh_info(extra: Dictionary) -> void:
	var info: Dictionary = extra.get("selected_info", {})
	var busy := _anim != null and (bool(_anim.call("is_dragging")) or bool(_anim.call("is_selected")))
	_info.visible = not info.is_empty() and not busy
	if info.is_empty():
		if _info_status != null:
			_info_status.call("apply", [], {})
		return
	var side := int(info.get("side", 0))
	var tag := I18n.t("battle.info.side.friend") if side == 0 else I18n.t("battle.info.side.enemy")
	_info_title.text = String(info.get("name", I18n.t("battle.info.title")))
	_info_hp.text = I18n.t("battle.hud.hp", {
		"hp": int(round(float(info.get("hp", 0.0)))),
		"max": int(round(float(info.get("max", 1.0))))})
	# 只显示具体数字：血量 / 攻击 / 护甲；移速 / 射程 / 攻速一律映射档位标签。
	_info_stats.text = I18n.t("battle.info.stats2", {
		"dmg": int(round(float(info.get("damage", 0.0)))),
		"armor": int(round(float(info.get("armor", 0.0)))),
		"mode": _stat_bands.call("attack_mode", bool(info.get("projectile", false))),
		"speed": _stat_bands.call("move_speed", float(info.get("move_speed", 0.0))),
		"atkspd": _stat_bands.call("attack_cooldown", float(info.get("cooldown", 1.0))),
		"range": _stat_bands.call("attack_range", float(info.get("range_m", 0.0)))})
	var state_key := "battle.info.state.idle"
	match String(info.get("state", "hold")):
		"fight":
			state_key = "battle.info.state.fight"
		"march":
			state_key = "battle.info.state.march"
	_info_state.text = "%s · %s" % [tag, I18n.t(state_key)]
	if _info_desc != null:
		var uid := String(info.get("unit_id", ""))
		var desc := ""
		if not uid.is_empty() and I18n.has("unit." + uid + ".desc"):
			desc = I18n.tc("unit." + uid + ".desc", _vars("unit", uid))
		_info_desc.text = desc
		_info_desc.visible = not desc.is_empty()
	if _info_status != null:
		_info_status.call("apply", info.get("statuses", []), extra.get("status_meta", {}))


## BATON_I-1：有人阵亡 → 人口数字暗红闪一下 + 微缩弹跳（清晰但不吵眼）。
func _pop_flash() -> void:
	if _pop_value == null or not is_instance_valid(_pop_value):
		return
	if _pop_tween != null and _pop_tween.is_valid():
		_pop_tween.kill()
	if not _pop_base_taken:
		_pop_base_color = _pop_value.get_theme_color("font_color")
		_pop_base_taken = true
	_pop_value.add_theme_color_override("font_color", Juice.pop_flash_color())
	_pop_value.pivot_offset = _pop_value.size * 0.5
	_pop_value.scale = Vector2.ONE * Juice.pop_punch_scale()
	_pop_tween = create_tween().set_parallel(true)
	_pop_tween.tween_property(_pop_value, "scale", Vector2.ONE, Juice.pop_punch_sec()) \
		.set_trans(Tween.TRANS_BACK).set_ease(Tween.EASE_OUT)
	_pop_tween.tween_property(_pop_value, "modulate:a", 0.55, Juice.pop_flash_sec() * 0.5)
	_pop_tween.chain().tween_property(_pop_value, "modulate:a", 1.0, Juice.pop_flash_sec() * 0.5)
	_pop_tween.chain().tween_callback(func() -> void:
		_pop_value.add_theme_color_override("font_color", _pop_base_color)
		_pop_value.scale = Vector2.ONE)


func _refresh_bottom(state: Dictionary, phase: String, extra: Dictionary) -> void:
	var cp := int(state.get("cp", 0))
	var cap := int(state.get("cp_cap", 0))
	if cap <= 0:
		cap = int(extra.get("cp_cap", cp))
	# **单行横排** `3/3`：一个 Label 装完整读数，autowrap 关掉，永不竖排、永不只剩分子
	_cp_value.text = "%d/%d" % [cp, cap]
	var mult := float(state.get("train_count_mult", 1.0))
	_boost_badge.visible = mult > 1.001
	if _boost_badge.visible:
		_boost_badge.text = "+%d%%" % int(round((mult - 1.0) * 100.0))
	# 兵力读数（BATON_I-1）：
	#   · 规划期 = 本轮编成（army_pop）；
	#   · 战斗 / 结算期 = **实时存活人口**（live_army_pop）—— 每阵亡 1 名立刻减，
	#     收场瞬间与"可分伤光点总数"严格相等。
	var pop := int(extra.get("army_pop", 0))
	if phase != PHASE_PLANNING:
		pop = int(extra.get("live_army_pop", pop))
	if _pop_last >= 0 and pop < _pop_last:
		_pop_flash()
	_pop_last = pop
	_pop_value.text = str(pop)
	# BATON_05A：抽牌堆读数**只认 Model 快照**（不再由本地逐张新建手牌节点扣减 ——
	# 三合一返牌 / 外部发牌 / 跨轮 token 变化都曾被误扣成「凭空少抽一张」）。
	_draw_value.text = str(int(state.get("draw_pile", 0)))
	_discard_value.text = str(int(state.get("discard_pile", 0)))
	_draw_icon.tooltip_text = I18n.t("battle.hud.deck_tip", {"n": int(state.get("draw_pile", 0))})
	_discard_icon.tooltip_text = I18n.t("battle.hud.discard_tip", {"n": int(state.get("discard_pile", 0))})
	# 消耗堆：数量 > 0 才出现（建造牌打出后进这里）
	var exhaust := int(state.get("exhaust_pile", 0))
	if _exhaust_stack != null:
		_exhaust_stack.visible = exhaust > 0 and phase == PHASE_PLANNING
		_exhaust_value.text = str(exhaust)
		_exhaust_icon.tooltip_text = I18n.t("battle.hud.exhaust_tip", {"n": exhaust})
	# 只随阶段移动整排手牌，不改变扇形布局。
	_anim.call("dock_hand", phase != PHASE_PLANNING)


## 矮屏吗（按**窗口物理高度**判断，不能只看视口：1600×720 的视口高度仍是 1080）
func _small_screen() -> bool:
	var win_h := float(DisplayServer.window_get_size().y)
	return win_h > 0.0 and win_h < 960.0


func _refresh_actions(state: Dictionary, phase: String, extra: Dictionary) -> void:
	# 结束规划是**独立一件**：非规划期整块收起（不能只剩个空底板）
	# 收牌途中（flow != idle）一律保持禁用 —— 否则 10Hz 刷新会把按钮又点活
	var planning := phase == PHASE_PLANNING and _flow == FLOW_IDLE
	_start_btn.visible = phase == PHASE_PLANNING
	_start_btn.disabled = not planning
	if _end_turn_panel != null:
		_end_turn_panel.visible = phase == PHASE_PLANNING
	_speed_btn.visible = phase == "battle"
	_skip.visible = phase == "battle" and String(extra.get("battle_phase", "")) in ["formation_countdown", "combat_active"]
	_skip.disabled = not _skip.visible
	_speed_btn.text = I18n.t("battle.speed_button", {"x": "%.0f" % float(extra.get("time_scale", 1.0))})
	_discard_icon.visible = true

## 只有"非法操作 / 结算"这类 1 秒级提示会走 Toast；常驻说明文字一律没有。
func _refresh_toast(extra: Dictionary) -> void:
	var status := String(extra.get("status", ""))
	if status.is_empty():
		_last_status = ""
		return
	if status == _last_status:
		return
	_last_status = status
	_show_toast(status, 1.2)


## 三合一返牌：Model 一串"upgraded"事件后，新牌要从 3D 棋盘位置带金光飞进手牌。
func _refresh_merge_fx(extra: Dictionary) -> void:
	var fx: Dictionary = extra.get("merge_fx", {})
	var serial := int(fx.get("serial", 0))
	if serial == _merge_serial:
		return
	_merge_serial = serial
	var screen: Variant = fx.get("screen", null)
	if screen is Vector2:
		_merge_screen = screen


## 阶段切换的表现收尾。**关键顺序（2026-11-29 第 7 棒）**：
## 进入非规划阶段时，先让手牌一张张飞进弃牌堆，**全部落定**后才允许压幕布换场 ——
## 所以这里只负责"开演"，真正的换场由 `_begin_end_planning` 走完拍子后回调场景。
func _refresh_phase_fx(phase: String) -> void:
	if phase == PHASE_PLANNING:
		_was_planning = true
		_farewell_done = false
		# 回到规划：解锁手牌与按钮，状态机复位（下一轮还能再点结束规划）
		if _flow != FLOW_IDLE:
			_flow = FLOW_IDLE
			_lock_cards(false)
			_start_btn.disabled = false
		return
	if _was_planning and not _farewell_done:
		begin_end_planning()


## 短提示统一走 `ActionToast.tscn`（自动淡出；HUD 只负责"弹什么字"）。
func _show_toast(text: String, hold: float) -> void:
	if text.is_empty() or _toast == null:
		return
	_toast.call("show_text", text, hold)


## 截图/自检钩子：直接在屏幕中下方弹一条指定拒绝码的飘字（不经过真实拖拽）。
## 只给 --shot 用，正式玩法永远走 _reject()。
func debug_reject(code: String) -> void:
	_reject(null, code if not code.is_empty() else "card_unplayable")


## 飘字探针：`visible=1 hold=0.42 text=...`（截图断言"提示真的弹出来了"）。
func toast_probe() -> String:
	if _toast == null:
		return "visible=0 hold=0.00 text="
	return String(_toast.call("probe_text"))


## 出牌被拒的**唯一表现入口**（2026-12-05 BATON_4）：
##   ① 屏幕中下方弹暖黑暗金飘字（文案按五个拒绝码选，全部走 ui.csv）；
##   ② `insufficient_cp` 额外让 CP 数值闪红 + 轻震一下；
##   ③ 卡牌平滑弹回手牌槽（由动画层负责位移，HUD 只发指令）。
func _reject(card: Control, code: String) -> void:
	var c := code if not code.is_empty() else "card_unplayable"
	var key := "battle.reject." + c
	if not REJECT_CODES.has(c):
		# 旧通道：need_drag（只点了一下没拖）这类**操作提示**仍走 battle.reason.*。
		key = "battle.reason." + c
	_show_toast(I18n.t(key), 0.0)
	if c == "insufficient_cp":
		AudioManager.cue("cp_insufficient")
		_flash_cp()
	if card != null:
		card.call("shake")
		_anim.call("return_card", card)


## CP 数值闪红 + 轻震（缩放/抖动都作用在 Label 上，不参与容器布局，绝不挤歪底栏）。
func _flash_cp() -> void:
	if _cp_value == null:
		return
	if _cp_tween != null and _cp_tween.is_valid():
		_cp_tween.kill()
	_cp_value.pivot_offset = _cp_value.size * 0.5
	var base_scale := _cp_value.scale
	var base_rot := _cp_value.rotation
	var t := create_tween().set_parallel(true)
	t.set_trans(Tween.TRANS_QUAD).set_ease(Tween.EASE_OUT)
	t.tween_property(_cp_value, "modulate", Juice.cp_flash_color(), Juice.cp_flash_time() * 0.28)
	t.tween_property(_cp_value, "scale", base_scale * Juice.cp_flash_scale(), Juice.cp_flash_time() * 0.28)
	t.tween_property(_cp_value, "rotation", deg_to_rad(-3.5), Juice.cp_flash_time() * 0.28)
	t.chain().tween_property(_cp_value, "modulate", Color.WHITE, Juice.cp_flash_time() * 0.55)
	t.parallel().tween_property(_cp_value, "scale", base_scale, Juice.cp_flash_time() * 0.55)
	t.parallel().tween_property(_cp_value, "rotation", base_rot, Juice.cp_flash_time() * 0.55)
	_cp_tween = t


# ===========================================================================
# 手牌：差量同步（新增从抽牌堆飞入 / 消失飞向弃牌堆）
# ===========================================================================
func _sync_hand(state: Dictionary, phase: String, extra: Dictionary) -> void:
	# 收牌途中（flow != idle）：Model 的手牌还没变，但动画层已经把牌全飞走了。
	# 这时再同步一次就会把刚飞出去的牌"凭空补回来" —— 必须整段跳过。
	if _playing_card or _flow != FLOW_IDLE:
		return
	if _anim != null and (bool(_anim.call("is_dragging")) or bool(_anim.call("is_selected"))):
		return
	var hand: Array = state.get("hand", [])
	var sig := ",".join(hand)
	if sig == _hand_sig and _anim.count() > 0:
		for c in _anim.call("cards"):
			_apply_card(c, state, phase, extra)
		return
	_hand_sig = sig
	_trim_hand(hand)
	_fill_hand(hand, state, phase, extra)
	_anim.call("relayout", true)


func _trim_hand(hand: Array) -> void:
	var want := {}
	for id in hand:
		want[String(id)] = int(want.get(String(id), 0)) + 1
	var kept := {}
	var cards: Array = _anim.call("cards").duplicate()
	for i in range(cards.size() - 1, -1, -1):
		var c: Control = cards[i]
		var id := str(c.get("card_id"))
		var n := int(kept.get(id, 0))
		if n >= int(want.get(id, 0)):
			_anim.call("fly_to_discard", c, 0.0)
		else:
			kept[id] = n + 1


func _fill_hand(hand: Array, state: Dictionary, phase: String, extra: Dictionary) -> void:
	var have := {}
	for c in _anim.call("cards"):
		var id := str(c.get("card_id"))
		have[id] = int(have.get(id, 0)) + 1
	# CAMP_REFORGE_06A：每张手牌的来源（draw / reshuffle）由 Model 给；跨轮保留牌沿用原来源。
	# 只要某一张是 reshuffle，就说明"抽牌堆中途抽空了"—— 先播重洗演出，再飞剩下的牌。
	var sources: Array = state.get("hand_sources", [])
	var source_ok := sources.size() == hand.size()
	var stagger := Juice.card_draw_stagger()
	var delay := 0.0
	var reshuffle_played := false
	var merged := false
	for i in range(hand.size()):
		var cid := String(hand[i])
		if int(have.get(cid, 0)) > 0:
			have[cid] = int(have.get(cid, 0)) - 1
			continue
		var card := _card_scene.instantiate() as Control
		if card == null:
			continue
		card.name = _card_node_name(cid, _card_type_of(cid, extra, state))
		# 先入树再 setup：@onready 的节点引用在 _ready 里才解析，提前 setup 全是 null。
		# force_readable_name：同名副本会叫 TrainCard_x2，而不是 `@Control@119`。
		_anim.call("attach", card, _anim.count())
		card.set("card_id", cid)
		_wire_card(card)
		_apply_card(card, state, phase, extra)
		# 三合一返牌：从 3D 棋盘投影点带金光飞入（每轮只对第一张新牌用一次）
		var meta := _card_meta(cid, state, phase, extra)
		if not merged and bool(meta.get("free_this_turn", false)) and _merge_screen != Vector2.ZERO:
			merged = true
			_anim.call("fly_from_screen", card, _merge_screen, 0.02)
		else:
			if source_ok and not reshuffle_played and String(sources[i]) == "reshuffle":
				reshuffle_played = true
				_reshuffle_shows += 1
				# 重洗演出从"上一张落定"那一刻开始，然后把剩余牌的飞入整体推后。
				var at := maxf(delay - stagger, 0.0) + Juice.card_draw_duration()
				delay = at + float(_anim.call("shuffle_back", at))
			_draw_flights += 1
			_anim.call("fly_from_draw", card, delay)
			if source_ok and String(sources[i]) in ["draw", "reshuffle"] \
					and not bool(meta.get("free_this_turn", false)):
				create_tween().tween_callback(_anim.pulse_draw).set_delay(delay)
			delay += stagger


func _draw_delay() -> float:
	# 错峰：新抽到的牌依次飞出（间隔读 juice_config，界面只排顺序）
	var n := maxi(_anim.count() - 1, 0)
	return float(n) * Juice.card_draw_stagger()


func _wire_card(card: Control) -> void:
	if not card.card_pressed.is_connected(_on_card_pressed):
		card.card_pressed.connect(_on_card_pressed)
		card.card_moved.connect(_on_card_moved)
		card.card_released.connect(_on_card_released)
		card.card_cancelled.connect(_on_card_cancelled)
		card.card_hovered.connect(_on_card_hovered)


## 节点名 = 可点击契约（screens.json / 自检按名字点）。
## token 可能带后缀（`build_barracks@2+f#7`）：节点名只取 defId + 星级，保持可读。
## 前缀按**三类卡**（2026-12-03 BATON_03A）：StrategyCard_ / BuildCard_ / GeneralCard_ ——
## 产兵与立塔都是 strategy，**不再**按兵/塔拆前缀。
func _card_node_name(token: String, card_type: String) -> String:
	# 附魔牌 token 形如 `attack_infantry~ench_echo#3`：**附魔要留在节点名里**，
	# 否则同一张牌的普通版与附魔版同名，拖牌会抓错那一张（CAMP_REFORGE_05A 回响截图踩过）。
	var base := token.split("@")[0].split("+")[0].split("#")[0]
	var star := 1
	if token.contains("@"):
		var rest := token.split("@")[1]
		star = int(rest.split("+")[0].split("#")[0])
	var suffix := "" if star <= 1 else "_s%d" % star
	match card_type:
		"strategy":
			return "StrategyCard_" + base + suffix
		"build":
			return "BuildCard_" + base + suffix
		_:
			return "GeneralCard_" + base + suffix


## 卡牌大类（唯一来源 = extra.cards 里的 card_type；界面不按 id 前缀猜）。
func _card_type_of(token: String, extra: Dictionary, state: Dictionary = {}) -> String:
	var base := token.split("@")[0].split("+")[0].split("#")[0]
	var defs: Dictionary = extra.get("cards", {})
	var d: Dictionary = defs.get(base, {})
	if d.is_empty():
		# CAMP_REFORGE_05A：运行期注入的牌（隔离截图/自检的测试输入）不在数据表里，
		# 回落到手牌行自带的 card_type —— 节点名前缀必须跟真实类型一致，不许一律叫 GeneralCard。
		for c in state.get("hand_cards", []):
			if String((c as Dictionary).get("token", "")) == token:
				return String((c as Dictionary).get("card_type", "general"))
	return String(d.get("card_type", "general"))


func _apply_card(card: Control, state: Dictionary, phase: String, extra: Dictionary) -> void:
	var meta := _card_meta(str(card.get("card_id")), state, phase, extra)
	var sig := str(meta)
	if String(card.get_meta("sig", "")) == sig:
		return
	card.set_meta("sig", sig)
	card.call("setup", meta)


## 卡面数据：**唯一来源是 Model 给的 hand_cards 行**（token 可能带星级/免费后缀/目标模式）。
## 界面不自己推"能不能打"—— available / reason / target_mode 原样来自 Model。
func _card_meta(token: String, state: Dictionary, phase: String, extra: Dictionary) -> Dictionary:
	var row: Dictionary = {}
	for r in extra.get("hand_cards", []):
		var e: Dictionary = r
		if String(e.get("token", "")) == token:
			row = e
			break
	var card_id := String(row.get("card_id", token))
	var defs: Dictionary = extra.get("cards", {})
	var d: Dictionary = defs.get(card_id, {})
	var card_type := String(row.get("card_type", d.get("card_type", "recruit")))
	var kind := _kind_of(card_type)
	var cost := int(row.get("cost_cp", d.get("cost_cp", 0)))
	var units := int(row.get("units", 0))
	var star := int(row.get("star", 1))
	var free := bool(row.get("free_this_turn", false))
	var available := phase == PHASE_PLANNING and bool(row.get("available", true))
	var reason := String(row.get("reason", "ok"))
	if not row.is_empty() and phase != PHASE_PLANNING:
		reason = "not_in_hand"
	var upgraded := bool(row.get("upgraded", false))
	# BATON_05B：锻造版用 card_plus 变量（{count}/{count2}/{value2} 已按 upgrade 覆盖解析）。
	var card_vars := _vars("card_plus" if upgraded else "card", card_id)
	if card_vars.is_empty():
		card_vars = _vars("card", card_id)
	var name_key := String(row.get("name_key", ""))
	if name_key.is_empty():
		name_key = "card." + card_id
	var desc_key := String(row.get("desc_key", ""))
	var tag_line := ""
	if star > 1:
		tag_line += "★%d" % star
	if free:
		tag_line += ("" if tag_line.is_empty() else " · ") + I18n.t("battle.hand.token_free")
	if upgraded:
		tag_line += ("" if tag_line.is_empty() else " · ") + I18n.t("run.card.forged_tag")
	var desc := ""
	if not desc_key.is_empty() and I18n.has(desc_key):
		desc = I18n.tc(desc_key, card_vars)
	else:
		desc = _card_desc(kind, units, d, extra, star, free, card_id, card_vars)
	# BATON_F 附魔：卡面飘带 + 链式悬停（行里带 name/desc/icon 快照，界面不查第二份表）。
	var enchant_id := String(row.get("enchantment_id", ""))
	var enchant_name := ""
	var enchant_desc := ""
	if not enchant_id.is_empty():
		var en_key := String(row.get("enchantment_name_key", ""))
		var ed_key := String(row.get("enchantment_desc_key", ""))
		if not en_key.is_empty() and I18n.has(en_key):
			enchant_name = I18n.t(en_key)
		if not ed_key.is_empty() and I18n.has(ed_key):
			enchant_desc = I18n.t(ed_key)
		if enchant_name.is_empty():
			enchant_name = I18n.t("kw_echo_name") if row.get("enchantment_effect", "") == "echo" else enchant_id
	# BATON_05B：语义标签与关键词只读 Model 下发（手牌行 / 文本上下文），界面不按 id 或文案猜。
	var enchant_effect := String(row.get("enchantment_effect", ""))
	var action_tag := _card_action_tag(row, card_vars)
	var keywords := _card_keywords(row, card_vars, enchant_effect)
	return {
		"card_id": token,
		"kind": kind,
		"card_type": card_type,
		"lifecycle": String(row.get("lifecycle", d.get("lifecycle", "normal"))),
		"star": star,
		"cost_cp": cost,
		"units": units,
		"available": available,
		"reason": reason,
		"reject_code": String(row.get("reject_code", "ok")),
		"target_mode": String(row.get("target_mode", "none_global")),
		"free_this_turn": free,
		"upgraded": upgraded,
		"display_name": _text_or(name_key, String(row.get("display_name", d.get("display_name", card_id))), card_vars),
		"tag_line": tag_line,
		"desc": desc,
		"tip": I18n.tc(name_key + ".tip", card_vars) if I18n.has(name_key + ".tip") else "",
		"art": _card_icon(kind, d, extra),
		"action_tag": action_tag,
		"keywords": keywords,
		"enchantment_id": enchant_id,
		"enchantment_name": enchant_name,
		"enchantment_desc": enchant_desc,
		"enchantment_effect": enchant_effect,
		"enchantment_icon": String(row.get("enchantment_icon", "")),
	}


## BATON_05B：动作标签（recruit / fortify / ""）取自行里 Model 给的值，旧输入回落 card_vars。
func _card_action_tag(row: Dictionary, card_vars: Dictionary) -> String:
	if row.has("action_tag"):
		return String(row.get("action_tag", ""))
	return String(card_vars.get("action_tag", ""))


## BATON_05B：去重关键词列表（手牌行给全量含 echo；否则读 card_vars.keywords，再补 echo 附魔）。
func _card_keywords(row: Dictionary, card_vars: Dictionary, enchant_effect: String) -> Array:
	var out: Array = []
	var raw: Variant = row.get("keywords", null)
	if raw is Array:
		for item in (raw as Array):
			var kw := String(item)
			if not kw.is_empty() and not out.has(kw):
				out.append(kw)
	else:
		for item in String(card_vars.get("keywords", "")).split(",", false):
			var kw2 := String(item)
			if not kw2.is_empty() and not out.has(kw2):
				out.append(kw2)
	if enchant_effect == "echo" and not out.has("echo"):
		out.append("echo")
	return out


## Model 的 card_type（三类：strategy/build/general）→ 卡牌组件的 kind（同名直通）。
## 产兵与立塔都是 strategy —— 卡面派系条不再分兵/塔。
func _kind_of(card_type: String) -> String:
	match card_type:
		"strategy":
			return "strategy"
		"build":
			return "build"
		_:
			return "general"


## 卡牌大类语义色现在全部落在 `Content/ui/styles/card_*.tres`（卡牌.gd 只 load 资源）。
func _role_label(kind: String) -> String:
	match kind:
		"strategy":
			return I18n.t("battle.card.strategy")
		"build":
			return I18n.t("battle.card.build")
		_:
			return I18n.t("battle.card.general")


## 卡面说明：**先看 ui.csv 的 card.<id>.desc**（编辑器可改、可带 {cost}/{spawn_count}/{hp} 变量），
## 没有这条 key 才回退出"按类型拼一行"的老口径 —— 保证不写 key 的卡也能看。
func _card_desc(kind: String, units: int, d: Dictionary, extra: Dictionary,
		star: int = 1, free: bool = false, card_id: String = "", vars: Dictionary = {}) -> String:
	if not card_id.is_empty() and I18n.has("card." + card_id + ".desc"):
		var custom := I18n.tc("card." + card_id + ".desc", vars)
		if not custom.is_empty():
			return custom
	if kind == "strategy":
		# 派系条只写「策略」；这一行按**产出的兵种**（spawn_entries + units.is_tower）决定写"产兵"还是"立塔"。
		var spawn_towers := 0
		for e in _def_entries(d):
			var uid := String((e as Dictionary).get("unit_id", ""))
			var u: Dictionary = (extra.get("units", {}) as Dictionary).get(uid, {})
			if bool(u.get("is_tower", false)):
				spawn_towers += int((e as Dictionary).get("count", 0))
		if spawn_towers > 0:
			var tline := I18n.t("battle.card.desc_defense", {"towers": maxi(spawn_towers, 1)})
			if free:
				tline += "  " + I18n.t("battle.hand.token_free")
			return tline
		# 卡面只留一行"每个匹配格 N 名"（派系条已经写了策略），116px 宽也一眼可读
		var line := I18n.t("battle.card.desc_attack", {"units": units})
		if star > 1:
			line += "  ★%d" % star
		if free:
			line += "  " + I18n.t("battle.hand.token_free")
		return line
	if kind == "build":
		var line := I18n.t("battle.card.desc_build")
		if star > 1:
			line += "  ★%d" % star
		if free:
			line += "  " + I18n.t("battle.hand.token_free")
		return line
	# 卡面写的是这张战术牌自己的倍率（不是"当前是否已生效"）。
	var eff := String(d.get("effect", ""))
	var sdef: Dictionary = (extra.get("strategies", {}) as Dictionary).get(eff, {})
	var mult := float(sdef.get("train_count_mult", 1.5))
	var pct := int(round((mult - 1.0) * 100.0))
	return I18n.t("battle.card.desc_tactic", {"pct": pct})


func _card_icon(kind: String, d: Dictionary, extra: Dictionary) -> String:
	if kind == "build":
		var b: Dictionary = (extra.get("buildings", {}) as Dictionary).get(String(d.get("building", "")), {})
		return TooltipData.icon_for(String(d.get("building", "")), b)
	if kind == "general":
		var s: Dictionary = (extra.get("strategies", {}) as Dictionary).get(String(d.get("effect", "")), {})
		if not String(s.get("icon_path", "")).is_empty():
			return String(s.get("icon_path", ""))
	var entries: Array = _def_entries(d)
	var first_unit := String((entries[0] as Dictionary).get("unit_id", "")) if not entries.is_empty() else ""
	var u: Dictionary = (extra.get("units", {}) as Dictionary).get(first_unit, {})
	var icon := TooltipData.icon_for(first_unit, u)
	if icon.is_empty():
		icon = String(d.get("icon_path", ""))
	return icon


## BATON_05B：卡牌定义的生产条目 —— 优先 production.entries，旧 spawn_entries 只作兜底。
func _def_entries(d: Dictionary) -> Array:
	var prod: Variant = d.get("production", {})
	if prod is Dictionary:
		var pents: Variant = (prod as Dictionary).get("entries", [])
		if pents is Array and not (pents as Array).is_empty():
			return pents as Array
	var old: Variant = d.get("spawn_entries", [])
	return old as Array if old is Array else []


# ===========================================================================
# 卡牌交互：只转发（位置/动画全在 卡牌动画层）
# ===========================================================================
func _on_card_pressed(card: Control) -> void:
	_hide_keyword_tooltip_all()
	if not bool(card.get("playable")):
		_reject(card, str(card.get("reject_code")))
		return
	_anim.call("press", card, get_viewport().get_mouse_position())


func _on_card_moved(card: Control, at: Vector2) -> void:
	if _anim != null and bool(_anim.call("is_dragging")):
		_hide_keyword_tooltip_all()
	_anim.call("motion", card, at)


func _on_card_released(card: Control, at: Vector2, was_drag: bool) -> void:
	_hide_keyword_tooltip_all()
	_anim.call("release", card, at, was_drag)


func _on_card_cancelled(card: Control) -> void:
	_hide_keyword_tooltip_all()
	_anim.call("cancel", card)
	_on_aim_changed(0, false)


func _on_card_hovered(card: Control, on: bool) -> void:
	_anim.call("hover", card, on)
	# BATON_05B：悬停手牌只绑定词条事件；移出立刻收（零残留）。
	if on:
		_show_keyword_tooltip(card)
	else:
		_hide_keyword_tooltip_for(card)


## 牌堆 / 牌组预览弹窗里同样支持关键词小卡（DeckPileViewer 转发预览卡的悬停）。
func _on_preview_card_hovered(card: Control, on: bool) -> void:
	if on:
		_show_keyword_tooltip(card)
	else:
		_hide_keyword_tooltip_for(card)


## 只在规划期、非拖动 / 非收牌 / 非选牌条时显示；关键词集合原样读卡面上的 Model 下发值。
## BATON_05B：牌堆 / 牌组预览卡不受"手牌锁"与手牌拖动/选中态约束 —— 打开预览弹窗本身就会锁手牌，
## 预览卡不是手牌，悬停它照样弹关键词小卡（弹窗关闭 / 预览卡移出时由 closed / _hide_keyword_tooltip_for 收起）。
func _show_keyword_tooltip(card: Control) -> void:
	if _flow == FLOW_IDLE and not _anim.call("is_dragging") and not _anim.call("is_selected"):
		var anchor := card.get_global_rect()
		if _is_pile_preview_card(card):
			_tooltip.z_index = _pile_viewer.z_index + 1
		else:
			anchor = anchor.expand(Vector2(anchor.get_center().x, _anim.call("release_line_y")))
		_tooltip.call("open_chain", card.call("primary_info"), anchor)
	if not card.is_connected("keyword_changed", _on_keyword_changed):
		card.connect("keyword_changed", _on_keyword_changed)


func _on_keyword_changed(card: Control, word: String) -> void:
	if word.is_empty():
		_hide_keyword_tooltip_for(card)
		return
	if _kw_tip == null or card == null or not is_instance_valid(card):
		return
	var preview := _is_pile_preview_card(card)
	if _flow != FLOW_IDLE or (not preview and _anim != null and bool(_anim.call("is_locked"))):
		_kw_tip.call("hide_now")
		return
	var raw: Variant = card.get("keywords")
	var kws: Array = raw as Array if raw is Array else []
	if not kws.has(word) or not card.is_visible_in_tree():
		_kw_tip.call("hide_now")
		return
	# 手牌被拖起或进入单击选定态时，悬停层不是主角 —— 立刻让位（预览卡不参与手牌状态）。
	if not preview and _anim != null and (bool(_anim.call("is_dragging")) or bool(_anim.call("is_selected"))):
		_kw_tip.call("hide_now")
		return
	var primary := Rect2()
	if _tooltip.call("current_source") == "card":
		primary = _tooltip.call("panel_rects").l1
	_kw_tip.call("show_for_card", card, [word], word, primary)


## BATON_05B：这张牌当前是否属于已打开的牌堆 / 牌组预览弹窗（DeckPileViewer 的后代节点）。
func _is_pile_preview_card(card: Control) -> bool:
	if _pile_viewer == null or card == null or not is_instance_valid(card):
		return false
	if not is_instance_valid(_pile_viewer) or not bool(_pile_viewer.call("is_open")):
		return false
	return _pile_viewer.is_ancestor_of(card)


func _hide_keyword_tooltip_for(card: Control) -> void:
	if _kw_tip == null:
		return
	if card == null or _kw_tip.call("anchor_card") == card:
		_kw_tip.call("hide_now")


func _hide_keyword_tooltip_all() -> void:
	if is_instance_valid(_tooltip) and _tooltip.call("current_source") == "card":
		_tooltip.call("force_close")
	if _kw_tip != null:
		_kw_tip.call("hide_now")


## 松手且规则允许：**唯一**的 Model 出牌调用（失败由 Model 给 reason，界面不猜）
func _on_play_requested(card: Control, tile: int) -> void:
	_hide_keyword_tooltip_all()
	var token := str(card.get("card_id"))
	if _root == null or not _root.has_method("play_card_at"):
		return
	var entry := _hand_entry(token)
	var permanent := bool(entry.get("permanent", false))
	card.set_meta("av_exhaust", entry.get("abolish", false) or entry.get("lifecycle") == "exhaust")
	var origin := card.get_global_rect().get_center()
	# 出牌会同步刷新 HUD。同名牌不能先按数量删一张，再移走玩家拖出的那张。
	if _playing_card or not _anim.call("cards").has(card):
		return
	_playing_card = true
	var res: Dictionary = _root.call("play_card_at", token, tile)
	_playing_card = false
	_on_aim_changed(0, false)
	var play: Dictionary = res.get("play", {})
	if not bool(play.get("ok", false)):
		_reject(card, String(play.get("code", "card_unplayable")))
		return
	# 先移走确切的出牌节点，再用最终快照同步一次。
	AudioManager.cue("card_play_command")
	if not permanent:
		var target: Vector2 = _root.call("screen_pos_of_tile", tile) if tile > 0 else origin
		_anim.call("activation", origin, target)
	if permanent and bool(play.get("ok", false)):
		# BATON_12：永久牌「融入棋盘」——流光飞向棋盘中央消融（参数在 juice_config）。
		var from := (card as Control).get_global_rect().get_center()
		var to := from
		if _root != null and _root.has_method("board_screen_rect"):
			to = (_root.call("board_screen_rect") as Rect2).get_center()
		_anim.call("play_permanent", from, to)
	elif _anim.call("cards").has(card):
		_anim.call("fly_to_discard", card, 0.0)
	_hand_sig = ""
	var st: Variant = _root.get("_state")
	if st is Dictionary:
		_sync_hand(st, str(_root.get("phase_name")), _last_extra)


## 手牌里按 token 找一行（拿 permanent / rarity 这类卡面字段）。
func _hand_entry(token: String) -> Dictionary:
	for row in _last_state.get("hand_cards", []):
		var d: Dictionary = row
		if String(d.get("token", "")) == token:
			return d
	return {}


## 指定废除浮层：Model 的 abolish_choice 有 pending 就开，没有就关。
func _sync_picker(state: Dictionary) -> void:
	if _picker == null:
		return
	var choice: Dictionary = state.get("abolish_choice", {})
	if not bool(choice.get("pending", false)):
		_picker.call("close")
		return
	var entries := {}
	for row in state.get("hand_cards", []):
		var d: Dictionary = row
		var token := String(d.get("token", ""))
		var name := String(d.get("display_name", ""))
		var name_key := String(d.get("name_key", ""))
		if not name_key.is_empty() and I18n.has(name_key):
			name = I18n.t(name_key)
		entries[token] = {"name": name, "cost": int(d.get("cost_cp", 0)),
			"rarity": String(d.get("rarity", "common"))}
	_picker.call("open", choice, entries)


func _on_abolish_chosen(token: String) -> void:
	if _root == null or not _root.has_method("abolish_choose"):
		return
	_root.call("abolish_choose", token)
	_hand_sig = ""
	_sync_hand(_last_state, _last_phase, _last_extra)


## 自检/截图读数：指定废除浮层（open=1 chips=n）。
func picker_probe() -> String:
	if _picker == null:
		return "open=0 chips=0"
	return "open=%d chips=%d" % [
		1 if bool(_picker.call("is_open")) else 0, int(_picker.call("chip_count"))]


## 自检/截图读数：棋盘常驻徽标数（全面动员等永久牌）。
func permanent_probe() -> String:
	if _perm_badges == null:
		return "badges=0"
	return "badges=%d" % _perm_badges.get_child_count()


## 截图/调试：强制手牌在下一帧重画（发牌后新卡要立刻出现在手牌层）。
func reset_hand_sig() -> void:
	_hand_sig = ""


## 永久牌常驻徽标：棋盘上沿一排，卡 id 顺序 = 打出顺序。
func _sync_permanent_badges(state: Dictionary, extra: Dictionary) -> void:
	if _perm_badges == null:
		return
	var ids: Array = state.get("permanent_cards", [])
	var sig := ",".join(ids)
	if String(_perm_badges.get_meta("sig", "")) == sig:
		return
	_perm_badges.set_meta("sig", sig)
	for child in _perm_badges.get_children():
		child.queue_free()
	if ids.is_empty():
		_perm_badges.visible = false
		return
	var cards: Dictionary = extra.get("cards", {})
	for cid in ids:
		var id := String(cid)
		var badge: Control = load("res://Screens/hud/PermanentBadge.tscn").instantiate()
		_perm_badges.add_child(badge)
		var icon := badge.get_node_or_null("Row/Icon") as TextureRect
		var label := badge.get_node_or_null("Row/Name") as Label
		var def: Dictionary = cards.get(id, {})
		var icon_path := String(def.get("icon_path", ""))
		if icon != null and not icon_path.is_empty() and ResourceLoader.exists(icon_path):
			icon.texture = load(icon_path) as Texture2D
		var name := String(def.get("display_name", id))
		if I18n.has("card." + id):
			name = I18n.t("card." + id)
		if label != null:
			label.text = name
		badge.tooltip_text = I18n.t("battle.hud.permanent")
	_perm_badges.visible = true
	_perm_badges.reset_size()
	var pos := _perm_badges.position
	if _root != null and _root.has_method("board_screen_rect"):
		var br: Rect2 = _root.call("board_screen_rect")
		pos = Vector2(br.get_center().x - _perm_badges.size.x * 0.5, br.position.y - 44.0)
	_perm_badges.position = pos


func _on_play_rejected(card: Control, _reason: String, code: String) -> void:
	_reject(card, code)


## 拖动开始**不再弹操作说明**（说明文字已经全局清零）；只在"非法"时由 Model 的 reason 弹提示。
## BATON_7：一旦开始拖牌，连环悬浮说明**零延迟整栈关闭**（牌才是这一帧的主角）。
func _on_drag_changed(dragging: bool, _mode: String) -> void:
	if dragging:
		_close_tooltips()
		_hide_keyword_tooltip_all()


## 单击吸附同样算"强交互"：选中一张牌就让悬浮说明立刻让位。
func _on_selection_changed(active: bool, _mode: String) -> void:
	if active:
		_close_tooltips()
		_hide_keyword_tooltip_all()


# ===========================================================================
# 探针（截图/自检读运行时真值）
# ===========================================================================
func probe_text() -> String:
	var drag := "1" if (_anim != null and bool(_anim.call("is_dragging"))) else "0"
	var p := String(_anim.call("probe")) if _anim != null else ""
	var status := String(_info_status.call("probe_text")) if _info_status != null and _info_status.has_method("probe_text") else "0"
	var sel := "1" if has_selected_card() else "0"
	var tile := "0"
	if _tile_detail != null and _tile_detail.has_method("is_open"):
		tile = "1" if bool(_tile_detail.call("is_open")) else "0"
	# 2026-11-28 第 6 棒：底部 HUD 的三条硬指标直接进探针（自检/截图都读它）
	var cp_lines := _cp_value.get_line_count() if _cp_value != null else -1
	var banned := count_banned_labels()
	var top_frames := count_top_frames()
	var pile := String(_pile_viewer.call("probe_text")) if _pile_viewer != null else "open=0"
	# BATON_9：升星提示是否真的亮着（截图配方要能断言，不靠肉眼看图）。
	var ascend := "1" if _ascend_hint != null and _ascend_hint.visible and not _production_visible else "0"
	# 取消闭环取证：箭头（瞄准曲线）与产兵提示的真实当前态（只读，不影响玩法）。
	var aim_on := "1" if _anim != null and bool(_anim.call("is_aiming")) else "0"
	var prod_on := "1" if _ascend_hint != null and _ascend_hint.visible and _production_visible else "0"
	return "cards=%d drag=%s sel=%s tile=%s line=%.0f hw=%.0f k=%.2f aim=%s status=%s cp=%s cp_lines=%d banned=%d top_frames=%d flow=%s banner=%s pile[%s] reshuffle=%d ascend=%s aim_on=%s prod=%s flights=%d piles=%s/%s/%s" % [
		int(_anim.call("count")) if _anim != null else 0, drag, sel, tile,
		float(_anim.call("release_line_y")) if _anim != null else 0.0,
		_hand_area.size.x,
		float(_anim.call("slot_scale_now")) if _anim != null else 0.0, p, status,
		_cp_value.text if _cp_value != null else "", cp_lines, banned, top_frames,
		_flow,
		String(_banner.call("probe_text")) if _banner != null else "banner=off", pile,
		_reshuffle_shows, ascend, aim_on, prod_on, _draw_flights,
		_draw_value.text, _discard_value.text, _exhaust_value.text]


## CAMP_REFORGE_05A：拖牌时"这批会产什么"的只读探针（截图/自检断言预览与正式结果一致）。
## 口径：`origin:unit×count★star` 用 `|` 分隔；回响第二遍标 `#2`。没有预览 = "none"。
func production_probe() -> String:
	if not _production_visible:
		return "none"
	var parts := PackedStringArray()
	for row in _last_target.get("production", []):
		var origin := str(row.get("origin", row.get("source", "card")))
		var line := "%s:%s×%d★%d" % [origin, str(row.get("unit", "")), int(row.get("count", 0)), int(row.get("star", 1))]
		# CAMP_REFORGE_05B：有局部装备（铁匠铺）时追加 `{dexterity:1,strength:1}`（按状态 id 排序，截图可断言）。
		var st_rows: Array = row.get("statuses", [])
		if not st_rows.is_empty():
			var ids: Array[String] = []
			for st in st_rows:
				ids.append(str((st as Dictionary).get("status_id", "")))
			ids.sort()
			var bits := PackedStringArray()
			for sid in ids:
				var stacks := 0
				for st in st_rows:
					if str((st as Dictionary).get("status_id", "")) == sid:
						stacks += int((st as Dictionary).get("stacks", 0))
				bits.append("%s:%d" % [sid, stacks])
			line += "{" + ",".join(bits) + "}"
		if int(row.get("pass", 0)) > 0:
			line += "#%d" % (int(row.get("pass", 0)) + 1)
		parts.append(line)
	return "|".join(parts) if not parts.is_empty() else "none"


## BATON_D：玩家本体状态徽章个数（截图/自检探针；0 = 不显示）。
func player_status_count() -> int:
	if _player_status == null:
		return 0
	if _player_status.has_method("badge_count"):
		return int(_player_status.call("badge_count"))
	return int(_player_status.call("count"))


## 徽章悬停 → 连环提示（一级：状态行 + 剩余回合；二级：状态说明卡）。
func _on_player_badge_hovered(rect: Rect2, payload: Dictionary) -> void:
	if _tooltip == null or payload.is_empty():
		return
	_tooltip.call("open_chain", payload, rect)


## 玩家徽章运行时读数（--check 读它，验横向排布与数量）。
func player_status_probe() -> String:
	return String(_player_status.call("probe_text")) if _player_status != null else "badges=0"


## 底部 HUD 里出现的**禁用文字标签**数量（必须是 0：只许图标 + 数字）。
## 口径：扫描底部四个件的所有 Label 文本，命中 BANNED_LABELS 里的整词才算。
func count_banned_labels() -> int:
	var hits := 0
	for root_path in ["BottomLeftPanel", "CpCrest", "BottomRightPanel"]:
		var root := find_child(root_path, true, false)
		if root == null:
			continue
		for n in root.find_children("*", "Label", true, false):
			var lb := n as Label
			if lb == null:
				continue
			var t := lb.text.strip_edges()
			if BANNED_LABELS.has(t):
				hits += 1
	return hits


## 顶栏里"全宽连续底板"的数量（必须是 1：一条顶栏，不是三段拼接）。
func count_top_frames() -> int:
	var bar := find_child("TopBar", true, false)
	if bar == null:
		return 0
	var frames := 0
	for n in bar.find_children("*", "PanelContainer", true, false):
		var c := n as Control
		if c == null:
			continue
		# 判定"全宽"：左右都贴到顶栏（锚点铺满 + 宽度 >= 顶栏宽度的 96%）
		if c.size.x >= float(bar.size.x) * 0.96 and c.position.x <= 2.0:
			frames += 1
	return frames


## 右侧敌人舞台（锚在屏幕右侧列，经 `RightEnemyStage.tscn` 挂在 CampaignHUD 根下；
## 战役战场从这儿拿，不再自己造一个全屏层）。名字沿用旧接口 `enemy_bar`，避免改一堆调用点。
func enemy_bar() -> Control:
	return _enemy_bar


## 顶栏 Z3 回合位的屏幕中心（阶段横幅的收尾落点）。
func round_anchor() -> Vector2:
	return _round_label.get_global_rect().get_center()


## BATON_E（2026-12-11）：60 秒僵持平局横幅。
## 与阶段横幅同一个组件，但标题/副标题走 `battle.phase.draw*`；回合号取当前轮。
## 纯表现：不改任何规则状态（平局判定在 Model 的 BattleSim.CheckTimeLimit）。
func show_draw_banner(round_no: int = 0) -> bool:
	if _banner == null or not is_instance_valid(_banner):
		return false
	_announced_phase = ""
	var n := round_no if round_no > 0 else maxi(int(_last_state.get("planning_index", 1)), 1)
	if not _banner.recycled.is_connected(_on_banner_recycled):
		_banner.recycled.connect(_on_banner_recycled)
	_banner.call("play", I18n.t("battle.phase.draw"),
		I18n.t("battle.phase.draw_tip"), Callable(self, "banner_target"))
	return true


## 截图钩子：强制重播一次阶段横幅（纯表现，不改任何规则状态）。
## 与 `_announce_phase` 不同：这里**不延迟一帧**，因为截图要精确卡在"砸落中段 / 收尾途中"。
func replay_banner(phase: String) -> bool:
	if _banner == null:
		return false
	_announced_phase = ""
	var round_no := maxi(int(_last_state.get("planning_index", 1)), 1)
	var title := I18n.t("battle.phase.planning") if phase == PHASE_PLANNING \
		else I18n.t("battle.phase.combat")
	var sub := I18n.t("battle.phase.round", {"n": round_no})
	if not _banner.recycled.is_connected(_on_banner_recycled):
		_banner.recycled.connect(_on_banner_recycled)
	_banner.call("play", title, sub, Callable(self, "banner_target"))
	return true


# ===========================================================================
# 单击吸附出牌（2026-11-28）：HUD 只转发，规则仍在 Model
# ===========================================================================
func has_selected_card() -> bool:
	return _anim != null and bool(_anim.call("is_selected"))


## 手上有牌吗（拖动中 或 单击选中）—— 格子详情浮窗靠它决定"立刻让位"。
func is_card_busy() -> bool:
	if _anim == null:
		return false
	return bool(_anim.call("is_dragging")) or bool(_anim.call("is_selected"))


func commit_selected_card(at: Vector2) -> bool:
	if _last_phase != PHASE_PLANNING or _anim == null:
		return false
	if bool(_anim.call("try_commit", at)):
		_on_aim_changed(0, false)
		return true
	# 第二次点击落在非法格：和拖拽松手走同一套拒绝反馈（飘字 + 回弹 + CP 闪红）。
	var picked: Variant = _anim.call("selected_card")
	if picked != null and is_instance_valid(picked):
		_reject(picked as Control, String(_anim.call("last_code")))
	return false


func cancel_selected_card() -> void:
	if _anim == null:
		return
	var card: Variant = _anim.call("selected_card")
	if card != null and is_instance_valid(card):
		_anim.call("cancel", card)
	_on_aim_changed(0, false)


# ===========================================================================
# 格子详情（规划期点击格子）
# ===========================================================================
func show_tile_detail(info: Dictionary, screen_pos: Vector2) -> void:
	# 点击锁定是"另一条信息通道"：先把悬停连环说明整栈收起，避免两块面板叠在一起。
	_close_tooltips()
	if _tile_detail == null:
		return
	var bid := String(info.get("building", ""))
	_tile_detail.call("show_info", info, screen_pos, _vars("building", bid))


func hide_tile_detail() -> void:
	if _tile_detail != null:
		_tile_detail.call("hide_info")


# ===========================================================================
# BATON_7 连环悬浮说明：HUD 只是转发口，版式/宽限/桥接全在 NestedTooltipManager 里
# ===========================================================================
func tooltip_manager() -> Control:
	return _tooltip


func show_enemy_chain(payload: Dictionary, anchor: Rect2) -> void:
	if _tooltip != null:
		_tooltip.call("open_chain", payload, anchor)


func show_tile_chain(payload: Dictionary, anchor: Rect2) -> void:
	if _tooltip != null:
		_tooltip.call("open_chain", payload, anchor)


func show_battle_focus(card: Dictionary, detail: Dictionary, anchor: Rect2) -> void:
	if _tooltip != null:
		_tooltip.call("open_focus", card, detail, anchor)


func close_tooltips(immediate: bool = true) -> void:
	_close_tooltips(immediate)


## BATON_05A：换场/阶段转场开始的强制清场 —— 悬停说明、格子详情、废除选择条、牌堆检视、飘字全部立刻收起，
## 绝不让旧卡片/旧提示滞留到新场景之上。
func force_clear_popups() -> void:
	_close_tooltips(true)
	_hide_keyword_tooltip_all()
	hide_tile_detail()
	if _picker != null and is_instance_valid(_picker) and _picker.has_method("close"):
		_picker.call("close")
	if _pile_viewer != null and is_instance_valid(_pile_viewer) and _pile_viewer.has_method("close_now"):
		_pile_viewer.call("close_now")
	if _toast != null and is_instance_valid(_toast) and _toast.has_method("clear"):
		_toast.call("clear")


func _close_tooltips(immediate: bool = true) -> void:
	if _tooltip == null:
		return
	if immediate:
		_tooltip.call("force_close")
	else:
		_tooltip.call("close_all", false)


func tooltip_probe() -> String:
	return String(_tooltip.call("probe_text")) if _tooltip != null else "open=0"


func tooltip_rects() -> Dictionary:
	return _tooltip.call("panel_rects") if _tooltip != null else {}


func tooltip_card_rects() -> Array:
	return _tooltip.call("card_rects") if _tooltip != null else []


## BATON_05B：卡牌关键词小卡的运行时读数（截图 / 自检读这一条）。
func keyword_tooltip_probe() -> String:
	return String(_kw_tip.call("probe_text")) if _kw_tip != null else "open=0"


func keyword_tooltip_rect() -> Rect2:
	return _kw_tip.call("panel_rect") if _kw_tip != null else Rect2()


## 截图用：重播一次抽牌飞行（纯表现，不改规则状态）。count>0 = 只补最后几张。
func preview_draw_flight(count: int = 0) -> void:
	if _anim != null:
		_anim.call("preview_draw_flight", count)


## 截图用：重播一次"三合一返牌金光"（从 3D 棋盘投影点飞进手牌槽）。
func preview_merge_grant(screen_from: Vector2) -> void:
	if _anim == null:
		return
	var cards: Array = _anim.call("cards")
	if cards.is_empty():
		return
	_anim.call("fly_from_screen", cards[0], screen_from, 0.0)
