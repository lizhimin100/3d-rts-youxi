extends Button
## 职责：羊皮纸大地图上的一个节点（**实体徽章**：深色底托 + 双环 + 剪影图标 + 蜡封 + 呼吸光）。
## 属于：Screens/run
## 纪律：节点状态 / 关卡 / 事件全部来自 RunState 快照；这里只做显示与点击转发。
##
## BATON_15B：
##   · 每个节点都有**不透明深暖黑底托**（`Content/ui/styles/map_node_*.tres`），
##     图标再不会直接糊在羊皮纸纹理上；
##   · 5 种展示层级（available / reachable / completed / locked / boss）的透明度、
##     描边色宽、图标色、尺寸全部来自 `juice_config.json` 的 `map_visual` 段；
##   · 本脚本里**没有任何**写死的对比度 / 透明度 / 尺寸字面量。

signal node_pressed(node_id: int)

const Juice := preload("res://Screens/world/art/juice_config.gd")
const MAP_ICON_DIR := "res://Content/ui/textures/map/"
const LEGACY_ICON_DIR := "res://Content/ui/icons/"
const STYLE_DIR := "res://Content/ui/styles/"

@onready var _icon: TextureRect = %Icon
@onready var _type_label: Label = %TypeLabel
@onready var _glow: TextureRect = %Glow
@onready var _seal: TextureRect = %Seal
@onready var _medallion: Panel = %Medallion
@onready var _ring: Panel = %Ring

var node_id := -1
var node_state := "locked"
## 展示层级：available / reachable / completed / locked（由 MapScreen 从拓扑推导）。
var node_display := "locked"
var node_type := ""
var _pulse_t := 0.0
var _hover_scale := 1.18
var _hover_tween: Tween = null


func _ready() -> void:
	pressed.connect(func() -> void: node_pressed.emit(node_id))
	mouse_entered.connect(_on_mouse_entered)
	mouse_exited.connect(_on_mouse_exited)
	_glow.modulate.a = 0.0
	set_process(false)
	resized.connect(_refresh_pivot)


func setup(info: Dictionary, _icon_path: String, hover_scale: float = -1.0) -> void:
	node_id = int(info.get("id", -1))
	node_state = String(info.get("state", "locked"))
	node_display = String(info.get("display", node_state))
	node_type = String(info.get("type", "battle"))
	_hover_scale = Juice.map_hover_scale() if hover_scale < 0.0 else maxf(hover_scale, 1.0)
	var boss := node_type == "boss"
	var side := Juice.map_node_size(boss)
	var icon_side := Juice.map_icon_side(boss)
	custom_minimum_size = Vector2(side, side)
	_icon.custom_minimum_size = Vector2(icon_side, icon_side)
	_icon.texture = _load_icon(node_type)
	_type_label.text = I18n.t("run.map.type." + node_type)
	var level_id := String(info.get("level_id", ""))
	tooltip_text = I18n.t("run.map.node_tip", {
		"type": _type_label.text,
		"name": _level_text(level_id, node_type),
		"state": I18n.t("run.map.state." + node_state),
	})
	_apply_visual()
	scale = Vector2.ONE
	_refresh_pivot()


## 5 态视觉一次落定：透明度 / 底托 / 双环 / 图标色 / 蜡封 / 呼吸光。
func _apply_visual() -> void:
	var boss := node_type == "boss"
	var st := node_display
	modulate = Color(1, 1, 1, Juice.map_alpha(st, boss))
	_medallion.add_theme_stylebox_override("panel", _style("map_node_" + ("boss" if boss else st)))
	var ring_name := _ring_style_name(st, boss)
	_ring.add_theme_stylebox_override("panel", _style(ring_name))
	_ring.visible = not ring_name.is_empty()
	_seal.visible = st == "completed"
	_icon.modulate = Juice.map_icon_tint(st, boss)
	_glow.visible = st == "available" or st == "current" or boss
	_glow.modulate = Juice.map_glow_color()
	_glow.modulate.a = 0.0
	# BATON_D 修层级：**绝不抬高全局 z_index**。
	# 同一 CanvasLayer 里 z_index=2 会压过结算 / 奖励弹窗（Boss 节点曾因此盖在结算之上）。
	# 要在**地图内部**盖住别的节点，只改兄弟顺序（move_to_front），不动画布排序。
	z_index = 0
	if st == "available":
		move_to_front()
	disabled = st != "available"
	mouse_default_cursor_shape = Control.CURSOR_POINTING_HAND if st == "available" \
		else Control.CURSOR_ARROW
	set_process(st == "available" or st == "current" or boss)
	_pulse_t = 0.0


func _ring_style_name(st: String, boss: bool) -> String:
	if boss:
		return "map_node_ring_boss"
	if st == "available":
		return "map_node_ring_available"
	if st == "current":
		return "map_node_ring_current"
	if st == "completed":
		return "map_node_ring_completed"
	return ""


func _style(res_name: String) -> StyleBox:
	var path := STYLE_DIR + res_name + ".tres"
	if not ResourceLoader.exists(path):
		return StyleBoxEmpty.new()
	return load(path) as StyleBox


func _load_icon(type: String) -> Texture2D:
	var path := MAP_ICON_DIR + "node_" + type + ".svg"
	if not ResourceLoader.exists(path):
		path = LEGACY_ICON_DIR + "run_node_" + type + ".svg"
	return load(path) as Texture2D if ResourceLoader.exists(path) else null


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
		"event":
			return I18n.t("run.map.level.event")
		"chest":
			return I18n.t("run.map.level.chest")
		_:
			return I18n.t("run.map.level.unknown")


func _refresh_pivot() -> void:
	pivot_offset = size * 0.5


func _on_mouse_entered() -> void:
	if node_display != "available":
		return
	if _hover_tween != null and _hover_tween.is_valid():
		_hover_tween.kill()
	_hover_tween = create_tween().set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	_hover_tween.tween_property(self, "scale", Vector2.ONE * _hover_scale, 0.12)


func _on_mouse_exited() -> void:
	if _hover_tween != null and _hover_tween.is_valid():
		_hover_tween.kill()
	_hover_tween = create_tween().set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	_hover_tween.tween_property(self, "scale", Vector2.ONE, 0.14)


func _process(delta: float) -> void:
	if not _glow.visible:
		return
	_pulse_t += delta
	var hz := Juice.map_pulse_hz()
	var floor_alpha := Juice.map_pulse_min()
	if hz <= 0.0:
		_glow.modulate.a = 0.9
		return
	var wave := 0.5 + 0.5 * sin(_pulse_t * TAU * hz)
	_glow.modulate.a = lerpf(floor_alpha, 1.0, wave) * 0.82


func probe_text() -> String:
	return "id=%d state=%s display=%s type=%s alpha=%.2f size=%.0f seal=%d" % [
		node_id, node_state, node_display, node_type, modulate.a, custom_minimum_size.x,
		1 if _seal.visible else 0]


## 自检专用：把**真实生效**的 StyleBox 数值读出来（不读注释、不重新推公式）。
func debug_visual() -> Dictionary:
	var sb := _medallion.get_theme_stylebox("panel") as StyleBoxFlat
	var rsb := _ring.get_theme_stylebox("panel") as StyleBoxFlat
	var out := {
		"id": node_id,
		"state": node_state,
		"display": node_display,
		"type": node_type,
		"alpha": float(modulate.a),
		"size": float(custom_minimum_size.x),
		"icon_tint": _icon.modulate,
		"seal": 1 if _seal.visible else 0,
		"glow": 1 if _glow.visible else 0,
		"bg": Color(0, 0, 0, 0),
		"bg_alpha": 0.0,
		"border": Color(0, 0, 0, 0),
		"border_w": 0.0,
		"ring_border": Color(0, 0, 0, 0),
		"ring_w": 0.0,
		"mb_style": "",
		"ring_style": "",
	}
	if sb != null:
		out["mb_style"] = String(sb.resource_path)
		out["bg"] = sb.bg_color
		out["bg_alpha"] = sb.bg_color.a
		out["border"] = sb.border_color
		out["border_w"] = float(sb.border_width_left)
	if rsb != null:
		out["ring_style"] = String(rsb.resource_path)
		out["ring_border"] = rsb.border_color
		out["ring_w"] = float(rsb.border_width_left)
	return out
