extends Button
## 职责：路线图上的一个节点按钮（图标 / 类型名 / 关卡名 / 状态）。
## 属于：Screens/run
## 纪律：节点状态与关卡名全部来自 RunState 快照；这里只做显示与点击转发。

signal node_pressed(node_id: int)

const Juice := preload("res://Screens/world/art/juice_config.gd")
const STYLE_DIR := "res://Content/ui/styles/"
const ICON_DIR := "res://Content/ui/icons/"

@onready var _icon: TextureRect = %Icon
@onready var _type_label: Label = %TypeLabel
@onready var _level_label: Label = %LevelLabel
@onready var _state_label: Label = %StateLabel
@onready var _check: TextureRect = %Check
@onready var _glow: TextureRect = %Glow

var node_id := -1
var node_state := "locked"
var node_type := ""
var _pulse_t := 0.0


func _ready() -> void:
	pressed.connect(func() -> void: node_pressed.emit(node_id))
	_glow.modulate.a = 0.0
	set_process(false)


func setup(info: Dictionary, icon_path: String) -> void:
	node_id = int(info.get("id", -1))
	node_state = String(info.get("state", "locked"))
	node_type = String(info.get("type", "battle"))
	var level_id := String(info.get("level_id", ""))
	_type_label.text = I18n.t("run.map.type." + node_type)
	_level_label.text = _level_text(level_id, node_type)
	_state_label.text = I18n.t("run.map.state." + node_state)
	tooltip_text = I18n.t("run.map.node_tip", {
		"type": _type_label.text,
		"name": _level_label.text,
		"state": _state_label.text,
	})
	_icon.texture = load(icon_path) as Texture2D if ResourceLoader.exists(icon_path) else null
	_check.visible = node_state == "completed"
	_glow.visible = node_state == "available"
	disabled = node_state == "locked" or node_state == "completed" or node_state == "current"
	modulate = Color(0.55, 0.52, 0.47, 0.9) if node_state == "locked" else Color.WHITE
	_state_label.add_theme_color_override("font_color", _state_color())
	var style := _style_for_state()
	if style != null:
		add_theme_stylebox_override("normal", style)
		add_theme_stylebox_override("hover", style)
		add_theme_stylebox_override("pressed", style)
		add_theme_stylebox_override("disabled", style)
	set_process(node_state == "available")
	if node_state == "available":
		pivot_offset = size * 0.5


func _level_text(level_id: String, type: String) -> String:
	if not level_id.is_empty():
		var key := "run.level." + level_id
		if I18n.has(key):
			return I18n.t(key)
	match type:
		"shop":
			return I18n.t("run.map.level.shop")
		"campfire":
			return I18n.t("run.map.level.campfire")
		_:
			return I18n.t("run.map.level.unknown")


func _state_color() -> Color:
	match node_state:
		"completed":
			return Color(0.851, 0.71, 0.361)
		"available":
			return Color(0.953, 0.906, 0.808)
		"current":
			return Color(0.953, 0.906, 0.808)
		_:
			return Color(0.44, 0.40, 0.34)


func _style_for_state() -> StyleBox:
	var file := "run_node_normal.tres"
	match node_state:
		"available":
			file = "run_node_available.tres"
		"completed":
			file = "run_node_completed.tres"
		"locked":
			file = "run_node_locked.tres"
	return load(STYLE_DIR + file) as StyleBox


func _process(delta: float) -> void:
	_pulse_t += delta
	var hz := Juice.run_node_pulse_hz()
	var floor_alpha := Juice.run_node_pulse_min()
	if hz <= 0.0:
		_glow.modulate.a = 1.0
		return
	var wave := 0.5 + 0.5 * sin(_pulse_t * TAU * hz)
	_glow.modulate.a = lerpf(floor_alpha, 1.0, wave) * 0.65
	modulate = Color(1, 1, 1, lerpf(0.84, 1.0, wave))


func icon_path_for(type: String) -> String:
	return ICON_DIR + "run_node_" + type + ".svg"


func probe_text() -> String:
	return "id=%d state=%s type=%s" % [node_id, node_state, node_type]
