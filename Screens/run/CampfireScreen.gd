extends Control
## 职责：营地营火（休整回复 / 锻造升级 二选一 + 双卡对比预览）。
## 属于：Screens/run
## 纪律：回血 / 升级只发意图信号；数值与 + 状态由 RunRoot 调 Model 改写。

signal rest_requested
signal forge_pick_requested
signal forge_confirmed(deck_index: int)
signal leave_requested

const CARD_SCENE_PATH := "res://Screens/hud/" + "\u5361\u724c.tscn"
const RunCards := preload("res://Screens/run/RunCards.gd")
const Juice := preload("res://Screens/world/art/juice_config.gd")

@onready var _title: Label = %Title
@onready var _subtitle: Label = %Subtitle
@onready var _fire: TextureRect = %Fire
@onready var _fire_glow: TextureRect = %FireGlow
@onready var _rest_title: Label = %RestTitle
@onready var _rest_desc: Label = %RestDesc
@onready var _rest_btn: Button = %RestButton
@onready var _forge_title: Label = %ForgeTitle
@onready var _forge_desc: Label = %ForgeDesc
@onready var _forge_hint: Label = %ForgeHint
@onready var _forge_btn: Button = %ForgeButton
@onready var _status: Label = %StatusLabel
@onready var _continue_btn: Button = %ContinueButton
@onready var _compare: Control = %ForgeCompare
@onready var _compare_title: Label = %CompareTitle
@onready var _before_title: Label = %BeforeTitle
@onready var _after_title: Label = %AfterTitle
@onready var _before_slot: Control = %BeforeSlot
@onready var _after_slot: Control = %AfterSlot
@onready var _confirm: Button = %ConfirmForge
@onready var _cancel: Button = %CancelForge
@onready var _toast: Control = %Toast

var _acted := false
var _compare_index := -1
var _fire_t := 0.0
var _rest_flashed := false
var _rest_boost := 0.0
var _card_scene: PackedScene = null


func _ready() -> void:
	_title.text = I18n.t("run.campfire.title")
	_subtitle.text = I18n.t("run.campfire.subtitle")
	_rest_title.text = I18n.t("run.campfire.rest.title")
	_rest_btn.text = I18n.t("run.campfire.rest.button")
	_forge_title.text = I18n.t("run.campfire.forge.title")
	_forge_desc.text = I18n.t("run.campfire.forge.desc")
	_forge_btn.text = I18n.t("run.campfire.forge.button")
	_continue_btn.text = I18n.t("run.campfire.continue")
	_compare_title.text = I18n.t("run.campfire.compare.title")
	_before_title.text = I18n.t("run.campfire.compare.before")
	_after_title.text = I18n.t("run.campfire.compare.after")
	_confirm.text = I18n.t("run.campfire.compare.confirm")
	_cancel.text = I18n.t("run.common.cancel")
	_rest_btn.pressed.connect(func() -> void: rest_requested.emit())
	_forge_btn.pressed.connect(func() -> void: forge_pick_requested.emit())
	_continue_btn.pressed.connect(func() -> void: leave_requested.emit())
	_confirm.pressed.connect(_on_confirm)
	_cancel.pressed.connect(hide_compare)
	_compare.visible = false
	_toast.call("clear")
	_fire_glow.modulate.a = 0.0
	set_process(false)


func set_campfire(info: Dictionary, planning: Dictionary, units_doc: Dictionary, all_vars: Dictionary) -> void:
	var fire: Dictionary = info.get("campfire", {})
	var rested := bool(fire.get("rested", false))
	var forged := bool(fire.get("forged", false))
	var can_forge := bool(fire.get("can_forge", false))
	var heal := int(fire.get("heal_amount", 0))
	var healed := int(fire.get("healed", 0))
	var hp := int(info.get("hp", 0))
	var hp_max := int(info.get("max_hp", 1))
	if not rested:
		_rest_flashed = false
	_acted = rested or forged
	_rest_desc.text = I18n.t("run.campfire.rest.desc", {"hp": heal, "max": hp_max, "now": hp})
	_forge_desc.text = I18n.t("run.campfire.forge.desc")
	_forge_hint.text = I18n.t("run.campfire.forge.none") if not can_forge \
		else I18n.t("run.campfire.forge.hint")
	_forge_hint.visible = not can_forge
	_rest_btn.disabled = _acted
	_forge_btn.disabled = _acted or not can_forge
	_continue_btn.disabled = not _acted
	_status.visible = _acted
	if rested:
		_status.text = I18n.t("run.campfire.rest.done", {"hp": healed})
		if not _rest_flashed:
			_rest_flashed = true
			_play_rest_flash()
	elif forged:
		_status.text = I18n.t("run.campfire.forge.done", {
			"name": I18n.t("card." + String(fire.get("forged_card_id", "")))})
	else:
		_status.text = I18n.t("run.campfire.hint")
		_status.visible = true
	set_process(true)


## 玩家在牌组选择器里点了一张牌 → 展示「原卡 → 升级卡」对比。
func show_compare(row: Dictionary, planning: Dictionary, units_doc: Dictionary, all_vars: Dictionary) -> void:
	_compare_index = int(row.get("index", -1))
	_clear_slots()
	var before := row.duplicate()
	before["upgraded"] = false
	var after := _upgraded_row(String(row.get("card_id", "")), planning)
	_mount(_before_slot, RunCards.meta(before, planning, units_doc, all_vars))
	_mount(_after_slot, RunCards.meta(after, planning, units_doc, all_vars))
	_compare.visible = true
	_compare.modulate.a = 0.0
	var t := create_tween()
	t.tween_property(_compare, "modulate:a", 1.0, Juice.run_overlay_fade_in())


func hide_compare() -> void:
	_compare.visible = false
	_compare_index = -1
	_clear_slots()


func _upgraded_row(card_id: String, planning: Dictionary) -> Dictionary:
	var def := RunCards.find_card(planning, card_id)
	var up: Dictionary = def.get("upgrade", {})
	var row := {
		"card_id": card_id,
		"upgraded": true,
		"rarity": String(up.get("rarity", def.get("rarity", "common"))),
		"card_type": String(def.get("card_type", "strategy")),
		"lifecycle": String(def.get("lifecycle", "normal")),
		"cost_cp": int(up.get("cost_cp", def.get("cost_cp", 0))),
		"building_star": int(up.get("building_star", 1)),
		"building_id": String(def.get("building", "")),
		"unit_id": "",
		"effect": String(def.get("effect", "")),
		"target_mode": String(def.get("target_mode", "none_global")),
		"name_key": String(up.get("name_key", "")),
		"desc_key": String(up.get("desc_key", "")),
	}
	if String(row["name_key"]).is_empty():
		row["name_key"] = "card." + card_id
	if String(row["desc_key"]).is_empty():
		row["desc_key"] = "card." + card_id + ".desc"
	return row


func _mount(slot: Control, meta: Dictionary) -> void:
	if _card_scene == null:
		_card_scene = load(CARD_SCENE_PATH) as PackedScene
	var card: Control = _card_scene.instantiate()
	card.custom_minimum_size = Vector2(200, 326)
	slot.add_child(card)
	card.call("set_preview", true)
	card.call("setup", meta)


func _clear_slots() -> void:
	for slot in [_before_slot, _after_slot]:
		for child in slot.get_children():
			child.queue_free()


func _on_confirm() -> void:
	if _compare_index < 0:
		return
	var index := _compare_index
	hide_compare()
	forge_confirmed.emit(index)


func show_toast(text: String, hold: float = 0.0) -> void:
	if _toast != null and is_instance_valid(_toast):
		_toast.call("show_text", text, hold)


## 休整成功的温和反馈：篝火亮一下，再慢慢回到常态呼吸。
func _play_rest_flash() -> void:
	var t := create_tween()
	t.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	t.tween_method(_set_rest_boost, 1.0, 0.0, Juice.run_rest_flash_time())


func _set_rest_boost(v: float) -> void:
	_rest_boost = v


func _process(delta: float) -> void:
	_fire_t += delta
	var wave := 0.5 + 0.5 * sin(_fire_t * TAU * Juice.run_node_pulse_hz())
	_fire_glow.modulate.a = clampf(lerpf(0.18, 0.42, wave) + _rest_boost * 0.55, 0.0, 1.0)
	_fire.scale = Vector2.ONE * lerpf(0.98, 1.03, wave)


func probe_text() -> String:
	return "acted=%d compare=%d rest=%d forge=%d" % [
		1 if _acted else 0, 1 if _compare.visible else 0,
		1 if _rest_btn.disabled else 0, 1 if _forge_btn.disabled else 0]
