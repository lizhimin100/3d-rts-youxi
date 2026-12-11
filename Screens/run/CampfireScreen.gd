extends Control
## 职责：营地营火（休整回复 / 锻造升级 二选一 + 双卡对比预览）。
## 属于：Screens/run
## 纪律：回血 / 升级只发意图信号；数值与 + 状态由 RunRoot 调 Model 改写。

signal rest_requested
signal forge_pick_requested
signal forge_confirmed(deck_index: int)
## BATON_E：第三选 —— 付费研究（先请求打开选择器，玩家点中后再回传 tech_id）
signal tech_pick_requested
signal tech_researched(tech_id: String)
signal leave_requested

const CARD_SCENE_PATH := "res://Screens/hud/" + "\u5361\u724c.tscn"
const RunCards := preload("res://Screens/run/RunCards.gd")
const Juice := preload("res://Screens/world/art/juice_config.gd")
const TechPickerScene := preload("res://Screens/run/TechPicker.tscn")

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
## BATON_E：第三选项「付费研究」的面板与选择器（运行期搭，可复用同一套样式）。
var _tech_panel: PanelContainer = null
var _tech_title: Label = null
var _tech_desc: Label = null
var _tech_btn: Button = null
var _tech_picker: Control = null
var _tech_options: Array = []
var _tech_acted := false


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
	_build_tech_choice()
	_toast.call("clear")
	_fire_glow.modulate.a = 0.0
	set_process(false)


## 第三选：付费研究。与休整/锻造并排（三选一），因此按钮的可用性跟 `_acted` 联动。
func _build_tech_choice() -> void:
	var choices := get_node_or_null("Choices") as HBoxContainer
	if choices == null or _tech_panel != null:
		return
	_tech_panel = PanelContainer.new()
	_tech_panel.name = "TechPanel"
	_tech_panel.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	# 与休整 / 锻造完全同一套面板样式与最小宽度（三选一必须等宽）。
	var rest_panel := get_node_or_null("Choices/RestPanel") as PanelContainer
	# 三选一并排后每块必须收窄，否则 1080 宽下第三块被挤成一条竖缝。
	const THREE_WAY_W := 318.0
	if rest_panel != null:
		_tech_panel.add_theme_stylebox_override("panel", rest_panel.get_theme_stylebox("panel"))
		rest_panel.custom_minimum_size = Vector2(THREE_WAY_W, rest_panel.custom_minimum_size.y)
	_tech_panel.custom_minimum_size = Vector2(THREE_WAY_W, rest_panel.custom_minimum_size.y if rest_panel != null else 0)
	var forge_panel := get_node_or_null("Choices/ForgePanel") as PanelContainer
	if forge_panel != null:
		forge_panel.custom_minimum_size = Vector2(THREE_WAY_W, forge_panel.custom_minimum_size.y)
	choices.add_child(_tech_panel)
	var box := VBoxContainer.new()
	box.name = "TechVBox"
	box.add_theme_constant_override("separation", 8)
	_tech_panel.add_child(box)
	_tech_title = Label.new()
	_tech_title.text = I18n.t("run.campfire.tech.title")
	_tech_title.add_theme_font_size_override("font_size", 20)
	_tech_title.add_theme_color_override("font_color", Color(0.96, 0.83, 0.45, 1.0))
	box.add_child(_tech_title)
	_tech_desc = Label.new()
	_tech_desc.text = I18n.t("run.campfire.tech.desc")
	_tech_desc.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	box.add_child(_tech_desc)
	var spacer := Control.new()
	spacer.size_flags_vertical = Control.SIZE_EXPAND_FILL
	box.add_child(spacer)
	_tech_btn = Button.new()
	_tech_btn.name = "TechButton"
	_tech_btn.text = I18n.t("run.campfire.tech.button")
	_tech_btn.add_theme_font_size_override("font_size", 16)
	_tech_btn.custom_minimum_size = Vector2(0, 56)
	for slot in ["normal", "hover", "pressed", "disabled"]:
		var sb := _rest_btn.get_theme_stylebox(slot)
		if sb != null:
			_tech_btn.add_theme_stylebox_override(slot, sb)
	_tech_btn.pressed.connect(func() -> void:
		tech_pick_requested.emit()
		if _tech_picker != null:
			_tech_picker.call("open", _tech_options, int(_data_gold)))
	box.add_child(_tech_btn)
	_tech_picker = TechPickerScene.instantiate() as Control
	add_child(_tech_picker)
	_tech_picker.connect("tech_picked", func(id: String) -> void: tech_researched.emit(id))
	_tech_picker.connect("closed", func() -> void: pass)


## 选择器打开时的金币读数（set_campfire 里刷新）。
var _data_gold := 0


func set_campfire(info: Dictionary, planning: Dictionary, units_doc: Dictionary, all_vars: Dictionary) -> void:
	var fire: Dictionary = info.get("campfire", {})
	var rested := bool(fire.get("rested", false))
	var forged := bool(fire.get("forged", false))
	var can_forge := bool(fire.get("can_forge", false))
	var heal := int(fire.get("heal_amount", 0))
	var healed := int(fire.get("healed", 0))
	var hp := int(info.get("hp", 0))
	var hp_max := int(info.get("max_hp", 1))
	_data_gold = int(info.get("gold", 0))
	if not rested:
		_rest_flashed = false
	var researched := bool(fire.get("researched", false))
	var acted := rested or forged or researched
	_acted = acted
	_tech_acted = acted
	_tech_options = _arr(info.get("campfire", {}).get("tech_options", []))
	_rest_desc.text = I18n.t("run.campfire.rest.desc", {"hp": heal, "max": hp_max, "now": hp})
	_forge_desc.text = I18n.t("run.campfire.forge.desc")
	_forge_hint.text = I18n.t("run.campfire.forge.none") if not can_forge \
		else I18n.t("run.campfire.forge.hint")
	_forge_hint.visible = not can_forge
	_rest_btn.disabled = _acted
	_forge_btn.disabled = _acted or not can_forge
	if _tech_btn != null:
		_tech_btn.disabled = _acted or _tech_options.is_empty()
		_tech_desc.text = I18n.t("run.campfire.tech.done", {"name": I18n.t("tech." + String(fire.get("researched_tech_id", "")) + ".name")}) 			if researched else I18n.t("run.campfire.tech.desc")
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


func _arr(v: Variant) -> Array:
	return v if v is Array else []


func probe_text() -> String:
	return "acted=%d compare=%d rest=%d forge=%d tech=%d tech_act=%d picker=%d opts=%d" % [
		1 if _acted else 0, 1 if _compare.visible else 0,
		1 if _rest_btn.disabled else 0, 1 if _forge_btn.disabled else 0,
		1 if (_tech_btn != null and not _tech_btn.disabled) else 0,
		1 if _tech_acted else 0,
		1 if (_tech_picker != null and bool(_tech_picker.call("probe_text").contains("picker=1"))) else 0,
		_tech_options.size()]
