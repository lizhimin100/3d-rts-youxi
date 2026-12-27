extends Control
## 职责：战后《战斗胜利 / 战利品》面板 —— 只渲染**本场真实掉落**的条目 + 右下角弯曲「继续前进」箭头。
## 属于：Screens/run
## 纪律：
##   · 只发玩家意图信号；金币 / 卷轴 / 牌组全部由 RunRoot 调 Model 改写，本层不做规则；
##   · **绝不渲染空项**：金币为 0 不画金币行、本场没掉卷轴不画卷轴行、没有候选卡不画卡牌行；
##   · 文案 100% 走 `Content/i18n/ui.csv`；观感参数读 `juice_config.json`；
##   · 卡牌三选一不在本面板里画：点「卡牌奖励」只发 `card_modal_requested`，由独立弹窗负责。

signal claim_gold_requested
signal claim_scroll_requested
signal card_chosen_requested(index: int)
signal skip_requested
signal continue_requested
signal card_modal_requested

const Juice := preload("res://Screens/world/art/juice_config.gd")

@onready var _dim: Panel = %Dim
@onready var _window: PanelContainer = %Window
@onready var _title: Label = %Title
@onready var _subtitle: Label = %Subtitle
@onready var _gold_button: Button = %GoldButton
@onready var _scroll_button: Button = %ScrollButton
@onready var _reveal_button: Button = %RevealButton
@onready var _notice: Label = %Notice
@onready var _proceed: BaseButton = %RewardProceedArrow

var _pending: Dictionary = {}
var _tween: Tween = null
var _open := false
## 卡牌三选一是否已经处理/跳过（用于探针与行显隐）。
var _reveal_open := false
## 已飘过 "+N" 的金币行 / 卷轴行：刷新时保持隐藏，绝不回闪。
var _gold_float_done := false
var _scroll_float_done := false


func _ready() -> void:
	visible = false
	_gold_button.pressed.connect(func() -> void: claim_gold_requested.emit())
	_scroll_button.pressed.connect(func() -> void: claim_scroll_requested.emit())
	_reveal_button.pressed.connect(_on_reveal)
	_proceed.pressed.connect(func() -> void: continue_requested.emit())
	_proceed.set_label(I18n.t("run.proceed.default"))
	_dim.modulate.a = Juice.run_dim_alpha()


func is_open() -> bool:
	return _open


func open(info: Dictionary, planning: Dictionary, units_doc: Dictionary, all_vars: Dictionary) -> void:
	_open = true
	visible = true
	_reveal_open = false
	_gold_float_done = false
	_scroll_float_done = false
	_title.text = I18n.t("run.reward.title")
	_reveal_button.text = I18n.t("run.reward.cards")
	_rebuild(info, planning, units_doc, all_vars)
	refresh(info)
	_play_open()


## 每次 Model 快照变化后调用：按真实掉落动态生成条目（空项一律隐藏）。
func refresh(info: Dictionary) -> void:
	_pending = info.get("pending_reward", {})
	if _notice != null:
		_notice.text = ""
	if _pending.is_empty():
		_gold_button.visible = false
		_scroll_button.visible = false
		_reveal_button.visible = false
		_proceed.set_arrow_enabled(false)
		return
	var node_type := String(_pending.get("node_type", "battle"))
	_subtitle.text = I18n.t("run.reward.subtitle." + node_type)

	var gold := int(_pending.get("gold", 0))
	var gold_claimed := bool(_pending.get("gold_claimed", false))
	if gold > 0 and not gold_claimed and not _gold_float_done:
		_gold_button.visible = true
		_gold_button.disabled = false
		_gold_button.text = I18n.t("run.reward.gold", {"gold": gold})
	elif gold > 0 and gold_claimed and not _gold_float_done:
		# 点击后第一帧：立刻入账 + 飞字 + 该行消失（绝不留在界面上"已领取"占位）。
		_gold_float_done = true
		_float_text("+" + str(gold), _row_center(_gold_button), Juice.reward_title_color())
		_gold_button.visible = false
	else:
		_gold_button.visible = false

	var scroll_id := String(_pending.get("scroll_id", ""))
	var scroll_claimed := bool(_pending.get("scroll_claimed", false))
	if not scroll_id.is_empty() and not scroll_claimed and not _scroll_float_done:
		_scroll_button.visible = true
		_scroll_button.disabled = false
		_scroll_button.text = I18n.t("run.reward.scroll",
			{"name": I18n.t("scroll." + scroll_id + ".name")})
	elif not scroll_id.is_empty() and scroll_claimed and not _scroll_float_done:
		_scroll_float_done = true
		_float_text("+" + I18n.t("scroll." + scroll_id + ".name"),
			_row_center(_scroll_button), Juice.reward_title_color())
		_scroll_button.visible = false
	else:
		_scroll_button.visible = false

	var choices: Array = _pending.get("choices", [])
	var resolved := bool(_pending.get("resolved", false))
	var skipped := bool(_pending.get("skipped", false))
	_reveal_open = resolved or skipped
	var has_cards := not choices.is_empty()
	# BATON_05A：跳过 = 只关选牌弹窗（skipped=1 / resolved=0）→ 「卡牌奖励」行**保持可见可点**，
	# 直到玩家真的选了一张（resolved=1）或点继续前进离场（LeaveReward 清理）。
	_reveal_button.visible = has_cards and not resolved
	_reveal_button.disabled = resolved
	if has_cards:
		_reveal_button.text = I18n.t("run.reward.cards")
	if resolved:
		var chosen := String(_pending.get("chosen_card_id", ""))
		if skipped:
			_notice.text = I18n.t("run.reward.skipped")
		elif not chosen.is_empty():
			_notice.text = I18n.t("run.reward.chosen", {"name": I18n.t("card." + chosen)})

	# 离场时统一由 RunState.LeaveReward 处理未领取项。
	_proceed.set_arrow_enabled(true)


func _rebuild(info: Dictionary, _planning: Dictionary, _units_doc: Dictionary,
		_all_vars: Dictionary) -> void:
	_pending = info.get("pending_reward", {})


func _row_center(row: Control) -> Vector2:
	if row == null or not is_instance_valid(row):
		return size * 0.5
	return row.get_global_rect().get_center() - get_global_rect().position


## 领取反馈：+N 从行位置向上飘并淡出（不阻塞后续刷新）。
func _float_text(text: String, at: Vector2, color: Color) -> void:
	var lbl := Label.new()
	lbl.name = "LootFloat"
	lbl.text = text
	lbl.mouse_filter = Control.MOUSE_FILTER_IGNORE
	lbl.add_theme_font_size_override("font_size", 26)
	lbl.add_theme_color_override("font_color", color)
	lbl.add_theme_color_override("font_outline_color", Color(0.07, 0.05, 0.04, 0.9))
	lbl.add_theme_constant_override("outline_size", 5)
	add_child(lbl)
	lbl.set_meta("loot_float", true)
	lbl.reset_size()
	lbl.position = at - lbl.size * 0.5
	var tw := lbl.create_tween().set_parallel(true)
	tw.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	tw.tween_property(lbl, "position:y", lbl.position.y - 64.0, 0.55)
	tw.tween_property(lbl, "modulate:a", 0.0, 0.55)
	tw.chain().tween_callback(func() -> void:
		if is_instance_valid(lbl):
			lbl.queue_free())


func _on_reveal() -> void:
	if bool(_pending.get("resolved", false)):
		return
	# 点这一行 = 打开独立的居中三选一弹窗（卡牌本体与点击都在那边）。
	_reveal_open = true
	card_modal_requested.emit()


func _play_open() -> void:
	modulate.a = 0.0
	_window.pivot_offset = _window.size * 0.5
	_window.scale = Vector2.ONE * 0.96
	if _tween != null and _tween.is_valid():
		_tween.kill()
	_tween = create_tween().set_parallel(true)
	_tween.tween_property(self, "modulate:a", 1.0, Juice.run_overlay_fade_in())
	_tween.tween_property(_window, "scale", Vector2.ONE, Juice.run_overlay_fade_in())


func show_notice(text: String) -> void:
	if _notice != null:
		_notice.text = text


func force_clear_popups() -> void:
	for child in get_children():
		if child.has_meta("loot_float"):
			child.hide()
			child.queue_free()
	_notice.text = ""


func close() -> void:
	# 此时幕布已经全黑，不能再向地图淡出一帧旧奖励。
	_open = false
	if _tween != null and _tween.is_valid():
		_tween.kill()
	hide()
	modulate.a = 1.0


func probe_text() -> String:
	var choices: Array = _pending.get("choices", [])
	return ("open=%d gold=%d claimed=%d scroll=%s scroll_claimed=%d resolved=%d revealed=%d " +
		"gold_row=%d scroll_row=%d card_row=%d choices=%d arrow=%d") % [
		1 if _open else 0, int(_pending.get("gold", 0)),
		1 if bool(_pending.get("gold_claimed", false)) else 0,
		String(_pending.get("scroll_id", "")),
		1 if bool(_pending.get("scroll_claimed", false)) else 0,
		1 if bool(_pending.get("resolved", false)) else 0,
		1 if _reveal_open else 0,
		1 if (_gold_button != null and _gold_button.visible) else 0,
		1 if (_scroll_button != null and _scroll_button.visible) else 0,
		1 if (_reveal_button != null and _reveal_button.visible) else 0,
		choices.size(),
		1 if (_proceed != null and not _proceed.disabled) else 0]


## 截图钩子：金币行 / 卷轴行的真实中心（飞字起点，自检用）。
func debug_row_center(which: String) -> Vector2:
	match which:
		"gold":
			return _gold_button.get_global_rect().get_center()
		"scroll":
			return _scroll_button.get_global_rect().get_center()
		_:
			return _reveal_button.get_global_rect().get_center()
