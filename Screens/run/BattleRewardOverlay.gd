extends Control
## 职责：战后战利品（金币领取 + 三选一抓牌 + 跳过）。
## 属于：Screens/run
## 纪律：只发玩家意图信号；金币 / 牌组由 RunRoot 调 Model 改写，本层不做规则。

signal claim_gold_requested
## BATON_14：卷轴入袋（数据槽；效果留第 15 棒）。
signal claim_scroll_requested
signal card_chosen_requested(index: int)
signal skip_requested
signal continue_requested
## BATON_A：卡牌三选一已搬进独立弹窗 `CardRewardModal.tscn` ——
## 本面板只负责"发一个请求"，绝不自己画那三张卡（旧实现挤在底栏，点不动）。
signal card_modal_requested

const Juice := preload("res://Screens/world/art/juice_config.gd")

@onready var _dim: Panel = %Dim
@onready var _window: PanelContainer = %Window
@onready var _title: Label = %Title
@onready var _subtitle: Label = %Subtitle
@onready var _gold_button: Button = %GoldButton
@onready var _scroll_button: Button = %ScrollButton
@onready var _reveal_button: Button = %RevealButton
@onready var _skip_button: Button = %SkipButton
@onready var _continue_button: Button = %ContinueButton
@onready var _notice: Label = %Notice

var _pending: Dictionary = {}
var _tween: Tween = null
var _open := false
## 卡牌三选一是否已请求展开（真正的三张卡在 `CardRewardModal` 里画）。
var _reveal_open := false


func _ready() -> void:
	visible = false
	_gold_button.pressed.connect(func() -> void: claim_gold_requested.emit())
	_scroll_button.pressed.connect(func() -> void: claim_scroll_requested.emit())
	_reveal_button.pressed.connect(_on_reveal)
	_skip_button.pressed.connect(func() -> void: skip_requested.emit())
	_continue_button.pressed.connect(func() -> void: continue_requested.emit())
	_dim.modulate.a = Juice.run_dim_alpha()


func is_open() -> bool:
	return _open


func open(info: Dictionary, planning: Dictionary, units_doc: Dictionary, all_vars: Dictionary) -> void:
	_open = true
	visible = true
	_reveal_open = false
	_title.text = I18n.t("run.reward.title")
	_reveal_button.text = I18n.t("run.reward.cards")
	_skip_button.text = I18n.t("run.reward.skip")
	_continue_button.text = I18n.t("run.reward.continue")
	_rebuild(info, planning, units_doc, all_vars)
	refresh(info)
	_play_open()


func refresh(info: Dictionary) -> void:
	_pending = info.get("pending_reward", {})
	if _notice != null:
		_notice.text = ""
	if _pending.is_empty():
		return
	var node_type := String(_pending.get("node_type", "battle"))
	_subtitle.text = I18n.t("run.reward.subtitle." + node_type)
	var gold := int(_pending.get("gold", 0))
	var claimed := bool(_pending.get("gold_claimed", false))
	_gold_button.text = ("✓ " + I18n.t("run.reward.gold_claimed", {"gold": gold})) if claimed \
		else I18n.t("run.reward.gold", {"gold": gold})
	_gold_button.disabled = claimed

	# 卷轴槽：数据槽永远可见（未掉落显示"本场未掉落"），领取后打勾并禁用。
	var scroll_id := String(_pending.get("scroll_id", ""))
	var scroll_claimed := bool(_pending.get("scroll_claimed", false))
	if scroll_id.is_empty():
		_scroll_button.text = I18n.t("run.reward.scroll.none")
		_scroll_button.disabled = true
	else:
		var scroll_name := I18n.t("scroll." + scroll_id + ".name")
		_scroll_button.text = ("✓ " + I18n.t("run.reward.scroll.claimed", {"name": scroll_name})) \
			if scroll_claimed else I18n.t("run.reward.scroll", {"name": scroll_name})
		_scroll_button.disabled = scroll_claimed

	var resolved := bool(_pending.get("resolved", false))
	var skipped := bool(_pending.get("skipped", false))
	if resolved:
		_reveal_button.text = ("✓ " + (I18n.t("run.reward.skipped") if skipped
			else I18n.t("run.reward.chosen", {"name": _chosen_name()})))
		_reveal_button.disabled = true
	else:
		_reveal_button.disabled = false
	_skip_button.disabled = resolved
	# 金币、卷轴（未掉落算已了结）、卡牌三件都处理完才允许继续。
	var scroll_done := scroll_id.is_empty() or scroll_claimed
	_continue_button.disabled = not (claimed and scroll_done and resolved)


func _chosen_name() -> String:
	var chosen := String(_pending.get("chosen_card_id", ""))
	if chosen.is_empty():
		return ""
	return I18n.t("card." + chosen)


func _rebuild(info: Dictionary, _planning: Dictionary, _units_doc: Dictionary,
		_all_vars: Dictionary) -> void:
	_pending = info.get("pending_reward", {})
	# BATON_A：三张奖励卡由 `CardRewardModal`（独立居中弹窗）负责渲染，
	# 这里不再往底栏塞卡（旧的"挤在底部、点不动"就是它）。


func _on_reveal() -> void:
	if bool(_pending.get("resolved", false)):
		return
	# BATON_A：点这一行 = 打开独立的居中三选一弹窗（卡牌本体与点击都在那边）。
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


func close() -> void:
	_open = false
	if _tween != null and _tween.is_valid():
		_tween.kill()
	_tween = create_tween()
	_tween.tween_property(self, "modulate:a", 0.0, Juice.run_overlay_fade_out())
	_tween.tween_callback(_finish_close)


func _finish_close() -> void:
	visible = false
	modulate.a = 1.0


func probe_text() -> String:
	return "open=%d gold=%d claimed=%d scroll=%s scroll_claimed=%d resolved=%d revealed=%d" % [
		1 if _open else 0, int(_pending.get("gold", 0)),
		1 if bool(_pending.get("gold_claimed", false)) else 0,
		String(_pending.get("scroll_id", "")),
		1 if bool(_pending.get("scroll_claimed", false)) else 0,
		1 if bool(_pending.get("resolved", false)) else 0,
		1 if _reveal_open else 0]
