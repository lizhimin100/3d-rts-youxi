extends Control
## 职责：随机事件界面（左插图槽位 + 右极简情景短述 + 2~3 个选择按钮 + 结果反馈）。
## 属于：Screens/run
## 纪律：文案 100% 走 ui.csv；插图槽位来自 events.json 的 art 路径；
##       点击只发信号，真正扣血 / 扣金 / 给卷轴 / 删牌由 RunRoot 调 Model。

signal option_chosen(index: int)
signal continue_requested

const OPTION_SCENE := preload("res://Screens/run/EventOption.tscn")

@onready var _title: Label = %Title
@onready var _desc: Label = %Desc
@onready var _art: TextureRect = %Art
@onready var _option_list: VBoxContainer = %OptionList
@onready var _result_panel: PanelContainer = %ResultPanel
@onready var _result_title: Label = %ResultTitle
@onready var _result_text: Label = %ResultText
@onready var _continue_btn: Button = %ContinueButton
@onready var _notice: Label = %Notice

var _event: Dictionary = {}
var _options: Array[Control] = []
var _leaving := false


func _ready() -> void:
	_continue_btn.text = I18n.t("run.event.continue")
	_result_title.text = I18n.t("run.event.result.title")
	_continue_btn.pressed.connect(_on_continue)
	_notice.text = ""
	_result_panel.visible = false


func _on_continue() -> void:
	if _leaving:
		return
	_leaving = true
	var tween := create_tween()
	tween.tween_property(self, "modulate:a", 0.0, 0.16)
	tween.tween_callback(func() -> void:
		_leaving = false
		modulate.a = 1.0
		continue_requested.emit())


func set_event(info: Dictionary, _planning: Dictionary, _units: Dictionary, _vars: Dictionary) -> void:
	_event = info.get("event", {})
	_rebuild()


func refresh(info: Dictionary) -> void:
	_event = info.get("event", {})
	if _event.is_empty():
		return
	if bool(_event.get("resolved", false)):
		_show_result()
	else:
		_rebuild()


func _rebuild() -> void:
	_notice.text = ""
	_result_panel.visible = false
	_option_list.visible = true
	_clear_options()
	if _event.is_empty():
		return
	_title.text = I18n.t(String(_event.get("title_key", "")))
	_desc.text = I18n.t(String(_event.get("desc_key", "")))
	var art_path := String(_event.get("art", ""))
	_art.texture = load(art_path) as Texture2D if ResourceLoader.exists(art_path) else null
	var options: Array = _event.get("options", [])
	for i in range(options.size()):
		var row: Dictionary = options[i]
		var btn: Control = OPTION_SCENE.instantiate()
		btn.name = "EventOption_%d" % i
		_option_list.add_child(btn)
		btn.call("setup", i, I18n.t(String(row.get("label_key", ""))))
		btn.connect("option_pressed", _on_option_pressed)
		_options.append(btn)
	_continue_btn.disabled = true


func _clear_options() -> void:
	for btn in _options:
		if is_instance_valid(btn):
			_option_list.remove_child(btn)
			btn.queue_free()
	_options.clear()


func _on_option_pressed(index: int) -> void:
	_notice.text = ""
	option_chosen.emit(index)


func _show_result() -> void:
	_option_list.visible = false
	_result_panel.visible = true
	_result_text.text = I18n.t(String(_event.get("result_key", "")), _result_params())
	_continue_btn.disabled = false
	_notice.text = ""


func _result_params() -> Dictionary:
	var nums: Dictionary = _event.get("numbers", {})
	var max_hp := int(nums.get("max_hp", 0))
	var params := {
		"gold": maxi(int(nums.get("gold", 0)), 0),
		"hp": absi(int(nums.get("hp", 0))),
		"heal": maxi(int(nums.get("heal", 0)), 0),
		"max_hp": absi(max_hp),
		"max_hp_up": maxi(max_hp, 0),
		"max_hp_down": absi(mini(max_hp, 0)),
		"cost_hp": maxi(int(nums.get("cost_hp", 0)), 0),
		"cost_gold": maxi(int(nums.get("cost_gold", 0)), 0),
		"name": "",
		"scroll": "",
		"card": "",
		"enchant": "",
		"relic": "",
		"tech": "",
	}
	var card_id := String(_event.get("result_card_id", ""))
	var curse_id := String(_event.get("result_curse_id", ""))
	if not card_id.is_empty():
		params["name"] = I18n.t("card." + card_id)
		params["card"] = params["name"]
	elif not curse_id.is_empty():
		params["name"] = I18n.t("card." + curse_id)
		params["card"] = params["name"]
	var scroll_id := String(_event.get("result_scroll_id", ""))
	if not scroll_id.is_empty():
		params["scroll"] = I18n.t("scroll." + scroll_id + ".name")
	var enchant_id := String(_event.get("result_enchant_id", ""))
	if not enchant_id.is_empty():
		params["enchant"] = I18n.t("enchant." + enchant_id.trim_prefix("ench_") + ".name")
	var relic_id := String(_event.get("result_relic_id", ""))
	if not relic_id.is_empty():
		params["relic"] = I18n.t("relic." + relic_id.trim_prefix("relic_") + ".name")
	var tech_id := String(_event.get("result_tech_id", ""))
	if not tech_id.is_empty():
		params["tech"] = I18n.t("tech." + tech_id + ".name")
	return params


func show_notice(text: String) -> void:
	_notice.text = text


func is_resolved() -> bool:
	return bool(_event.get("resolved", false))


func probe_text() -> String:
	return "event=%s resolved=%d options=%d result=%s" % [
		String(_event.get("event_id", "")),
		1 if bool(_event.get("resolved", false)) else 0,
		_options.size(), String(_event.get("result_key", ""))]


func debug_choose(index: int) -> void:
	_on_option_pressed(index)
