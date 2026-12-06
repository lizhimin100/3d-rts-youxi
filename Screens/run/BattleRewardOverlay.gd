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

const CARD_SCENE_PATH := "res://Screens/hud/" + "\u5361\u724c.tscn"
const RunCards := preload("res://Screens/run/RunCards.gd")
const Juice := preload("res://Screens/world/art/juice_config.gd")

@onready var _dim: Panel = %Dim
@onready var _window: PanelContainer = %Window
@onready var _title: Label = %Title
@onready var _subtitle: Label = %Subtitle
@onready var _gold_button: Button = %GoldButton
@onready var _scroll_button: Button = %ScrollButton
@onready var _reveal_button: Button = %RevealButton
@onready var _card_row: HBoxContainer = %CardRow
@onready var _choose_hint: Label = %ChooseHint
@onready var _skip_button: Button = %SkipButton
@onready var _continue_button: Button = %ContinueButton
@onready var _notice: Label = %Notice

var _pending: Dictionary = {}
var _cards: Array[Control] = []
var _card_scene: PackedScene = null
var _tween: Tween = null
var _open := false
## 卡牌奖励是否已展开（点击「卡牌奖励」行切换）。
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
		_card_row.visible = _reveal_open
		_choose_hint.text = I18n.t("run.reward.skipped") if skipped \
			else I18n.t("run.reward.chosen", {"name": _chosen_name()})
		for card in _cards:
			if is_instance_valid(card):
				card.set("playable", false)
				card.modulate = Color(0.55, 0.52, 0.47, 0.8) if skipped else Color(1, 0.93, 0.72, 1)
	else:
		_reveal_button.disabled = false
		_card_row.visible = _reveal_open
		_choose_hint.text = I18n.t("run.reward.choose")
	_skip_button.disabled = resolved
	# 金币、卷轴（未掉落算已了结）、卡牌三件都处理完才允许继续。
	var scroll_done := scroll_id.is_empty() or scroll_claimed
	_continue_button.disabled = not (claimed and scroll_done and resolved)


func _chosen_name() -> String:
	var chosen := String(_pending.get("chosen_card_id", ""))
	if chosen.is_empty():
		return ""
	return I18n.t("card." + chosen)


func _rebuild(info: Dictionary, planning: Dictionary, units_doc: Dictionary, all_vars: Dictionary) -> void:
	_clear_cards()
	_pending = info.get("pending_reward", {})
	_card_row.visible = false
	if _card_scene == null:
		_card_scene = load(CARD_SCENE_PATH) as PackedScene
	var choices: Array = _pending.get("choices", [])
	for i in range(choices.size()):
		var card_id := String(choices[i])
		var card: Control = _card_scene.instantiate()
		card.name = "RewardCard_%d" % i
		card.custom_minimum_size = Vector2(188, 312)
		_card_row.add_child(card)
		card.call("set_preview", true)
		card.call("setup", RunCards.meta(_reward_row(card_id, planning), planning, units_doc, all_vars))
		card.connect("card_pressed", _on_card_pressed)
		_cards.append(card)


func _reward_row(card_id: String, planning: Dictionary) -> Dictionary:
	var def := RunCards.find_card(planning, card_id)
	return {
		"card_id": card_id,
		"upgraded": false,
		"rarity": String(def.get("rarity", "common")),
		"card_type": String(def.get("card_type", "strategy")),
		"lifecycle": String(def.get("lifecycle", "normal")),
		"cost_cp": int(def.get("cost_cp", 0)),
		"building_star": 1,
		"building_id": String(def.get("building", "")),
		"unit_id": "",
		"effect": String(def.get("effect", "")),
		"target_mode": String(def.get("target_mode", "none_global")),
	}


func _clear_cards() -> void:
	for card in _cards:
		if is_instance_valid(card):
			card.queue_free()
	_cards.clear()


func _on_reveal() -> void:
	if bool(_pending.get("resolved", false)):
		return
	_reveal_open = not _reveal_open
	_card_row.visible = _reveal_open
	if _reveal_open:
		_animate_cards()


func _animate_cards() -> void:
	for i in range(_cards.size()):
		var card := _cards[i]
		if not is_instance_valid(card):
			continue
		card.scale = Vector2.ONE * Juice.run_reward_card_scale()
		card.modulate.a = 0.0
		var t := create_tween()
		var delay := float(i) * Juice.run_reward_stagger()
		if delay > 0.0:
			t.tween_interval(delay)
		t.tween_property(card, "scale", Vector2.ONE, 0.18)
		t.parallel().tween_property(card, "modulate:a", 1.0, 0.18)


func _on_card_pressed(card: Control) -> void:
	if bool(_pending.get("resolved", false)):
		return
	var index := _cards.find(card)
	if index < 0:
		return
	card_chosen_requested.emit(index)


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
	_card_row.visible = false
	_clear_cards()


func probe_text() -> String:
	return "open=%d gold=%d claimed=%d scroll=%s scroll_claimed=%d resolved=%d cards=%d revealed=%d" % [
		1 if _open else 0, int(_pending.get("gold", 0)),
		1 if bool(_pending.get("gold_claimed", false)) else 0,
		String(_pending.get("scroll_id", "")),
		1 if bool(_pending.get("scroll_claimed", false)) else 0,
		1 if bool(_pending.get("resolved", false)) else 0, _cards.size(),
		1 if _reveal_open else 0]
