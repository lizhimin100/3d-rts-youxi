extends Control
## 职责：营地营火（BATON_08）—— 主行动二选一：休整（回血）或 免费科研（研究一项科技）。
## 独立蓝图系统与工程整备已退役；锻造 / 卡牌升级自 BATON_06B 起已移除。
## 属于：Screens/run
## 纪律：
##   · 只发意图信号；回血 / 研究规则全部由 RunRoot 调 Model（RunState）结算；
##   · 数据只读 RunInfo 快照（campfire）；界面不重算费用或次数；
##   · 文案全部走 I18n.t(key)，本文件零写死中文。

signal rest_requested
signal tech_pick_requested
signal tech_researched(tech_id: String)
signal leave_requested

const Juice := preload("res://Screens/world/art/juice_config.gd")
const TechPickerScene := preload("res://Screens/run/TechPicker.tscn")

@onready var _title: Label = %Title
@onready var _subtitle: Label = %Subtitle
@onready var _fire: TextureRect = %Fire
@onready var _fire_glow: TextureRect = %FireGlow
@onready var _rest_title: Label = %RestTitle
@onready var _rest_desc: Label = %RestDesc
@onready var _rest_btn: Button = %RestButton
@onready var _tech_title: Label = %TechTitle
@onready var _tech_desc: Label = %TechDesc
@onready var _tech_empty: Label = %TechEmpty
@onready var _tech_btn: Button = %TechButton
@onready var _status: Label = %StatusLabel
@onready var _proceed: BaseButton = %CampfireProceedArrow
@onready var _toast: Control = %Toast

var _acted := false
var _fire_t := 0.0
var _rest_flashed := false
var _rest_boost := 0.0
## 免费科研（原付费研究的界面槽位）。
var _tech_picker: Control = null
var _tech_options: Array = []
var _data_gold := 0
var _planning: Dictionary = {}
var _units: Dictionary = {}
var _card_vars: Dictionary = {}
var _node_id := -1
var _researched := false


func _ready() -> void:
	_title.text = I18n.t("run.campfire.title")
	_subtitle.text = I18n.t("run.campfire.subtitle")
	_rest_title.text = I18n.t("run.campfire.rest.title")
	_rest_btn.text = I18n.t("run.campfire.rest.button")
	_tech_title.text = I18n.t("run.campfire.tech.title")
	_tech_desc.text = I18n.t("run.campfire.tech.desc")
	_tech_btn.text = I18n.t("run.campfire.tech.button")
	_tech_empty.text = I18n.t("run.campfire.tech.empty")
	_proceed.set_label(I18n.t("run.proceed.default"))
	_rest_btn.pressed.connect(func() -> void: rest_requested.emit())
	_tech_btn.pressed.connect(_on_tech_pressed)
	_proceed.pressed.connect(func() -> void: leave_requested.emit())
	_toast.call("clear")
	_fire_glow.modulate.a = 0.0
	set_process(false)
	_build_tech_picker()


func _build_tech_picker() -> void:
	_tech_picker = TechPickerScene.instantiate() as Control
	add_child(_tech_picker)
	_tech_picker.connect("tech_picked", func(id: String) -> void: tech_researched.emit(id))
	_tech_picker.connect("closed", func() -> void: pass)


func _on_tech_pressed() -> void:
	tech_pick_requested.emit()
	if _tech_picker != null:
		_tech_picker.call("open", _tech_options, _data_gold)


func set_campfire(info: Dictionary, planning: Dictionary, units_doc: Dictionary, all_vars: Dictionary) -> void:
	_planning = planning if planning != null else {}
	_units = units_doc if units_doc != null else {}
	_card_vars = all_vars if all_vars != null else {}
	var fire: Dictionary = info.get("campfire", {})
	var node_id := int(fire.get("node_id", -1))
	if node_id != _node_id:
		_node_id = node_id
	var rested := bool(fire.get("rested", false))
	var researched := bool(fire.get("researched", false))
	_researched = researched
	var heal := int(fire.get("heal_amount", 0))
	var healed := int(fire.get("healed", 0))
	var hp := int(info.get("hp", 0))
	var hp_max := int(info.get("max_hp", 1))
	_data_gold = int(info.get("gold", 0))
	if not rested:
		_rest_flashed = false
	# 主行动二选一（休整 / 免费科研）；无锻造 / 无工程整备。
	var acted := rested or researched
	_acted = acted
	_tech_options = _arr(fire.get("tech_options", []))
	_rest_desc.text = I18n.t("run.campfire.rest.desc", {"hp": heal, "max": hp_max, "now": hp})
	_tech_desc.text = I18n.t("run.campfire.tech.done", {
		"name": I18n.t("tech." + String(fire.get("researched_tech_id", "")) + ".name")}) \
		if researched else I18n.t("run.campfire.tech.desc")
	_tech_empty.visible = _tech_options.is_empty() and not researched
	_rest_btn.disabled = acted
	_tech_btn.disabled = acted or _tech_options.is_empty()
	_proceed.set_arrow_enabled(acted)
	_status.visible = true
	if rested:
		_status.text = I18n.t("run.campfire.rest.done", {"hp": healed})
		if not _rest_flashed:
			_rest_flashed = true
			_play_rest_flash()
	elif researched:
		_status.text = I18n.t("run.campfire.tech.done", {
			"name": I18n.t("tech." + String(fire.get("researched_tech_id", "")) + ".name")})
	else:
		_status.text = I18n.t("run.campfire.hint")
	set_process(true)


func show_toast(text: String, hold: float = 0.0) -> void:
	if _toast != null and is_instance_valid(_toast):
		_toast.call("show_text", text, hold)


func force_clear_popups() -> void:
	if _toast != null and is_instance_valid(_toast) and _toast.has_method("clear"):
		_toast.call("clear")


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
	return ("acted=%d compare=0 rest=%d forge=0 research=%d tech=%d tech_act=%d picker=%d opts=%d "
		+ "prep=0 overlay=0 sel_slot=-1 sel_id= slots=") % [
		1 if _acted else 0,
		1 if _rest_btn.disabled else 0,
		1 if _researched else 0,
		1 if (_tech_btn != null and not _tech_btn.disabled) else 0,
		1 if _acted else 0,
		1 if (_tech_picker != null and bool(_tech_picker.call("probe_text").contains("picker=1"))) else 0,
		_tech_options.size()]
