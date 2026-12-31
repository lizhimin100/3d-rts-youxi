extends Control
## 头像上方只展示本轮图标和快照数字。台词仅供剧情事件调用。
signal hovered(rect: Rect2, action_text: String)
signal unhovered

const JsonFile := preload("res://Engine/util/json_file.gd")
const MAX_LINES := 2
## 定性图标的"低调"处理：暖灰压暗（不做 shader，避免多一层材质）
const CHIP_TINT := Color(0.78, 0.73, 0.64, 0.92)
## 同场后续回合换意图时的"呼吸"时长（不重复砸落）；其余动效参数在 juice_config。
const Juice := preload("res://Screens/world/art/juice_config.gd")

@onready var _panel: PanelContainer = $Panel
@onready var _text: Label = $Panel/Margin/Col/BubbleText
@onready var _chip_slot: PanelContainer = $Panel/Margin/Col/ChipSlot
@onready var _chip_row: HBoxContainer = $Panel/Margin/Col/ChipSlot/ChipRow
## 两个图标位在 .tscn 里（制作人可直接改大小/位置/材质），脚本只换贴图与显隐。
@onready var _chips: Array[TextureRect] = [
	$Panel/Margin/Col/ChipSlot/ChipRow/Chip0,
	$Panel/Margin/Col/ChipSlot/ChipRow/Chip1,
]

var _icons: Dictionary = {}
var _colors: Dictionary = {}
var _action_text := ""
var _probe := "bubble=0 cats=none digits=0"

var _hovering := false
var _refresh_tw: Tween = null
var _fade_tw: Tween = null


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_PASS
	_text.max_lines_visible = MAX_LINES
	_text.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_chip_slot.visible = false
	tooltip_text = ""
	mouse_entered.connect(_on_mouse_enter)
	mouse_exited.connect(_on_mouse_exit)
	visible = false


## 定性图标表：{ "attack": {"icon": res://…, "color": "#FF5242"}, … }
func setup(visuals: Dictionary) -> void:
	_icons.clear()
	_colors.clear()
	var atlas: Dictionary = JsonFile.read_dict("res://Content/keys/assets.json", {}).get("icons", {})
	for key in ["sword", "team", "bow", "staff", "shield"]:
		_icons[key] = atlas[key]
	_icons["horse"] = atlas.knight
	_icons["special"] = atlas.fire
	for k in visuals.keys():
		var row: Dictionary = visuals[k]
		var path := String(row.get("icon", ""))
		if not path.is_empty() and ResourceLoader.exists(path):
			_icons[String(k)] = path
		_colors[String(k)] = String(row.get("color", "#D9B55C"))


## 显示一条意图：`text` = 气泡短句（已本地化）；`categories` = 1~2 个定性枚举；
## `action_text` = 悬停详细行动（已本地化、含真实数值）。
func show_intent(text: String, categories: Array, action_text: String) -> void:
	# 同场后续回合：内容变了就"呼吸"一下（淡到 45% 再回来），不重播砸落。
	if _fade_tw != null and _fade_tw.is_valid():
		_fade_tw.kill()
	_fade_tw = null
	modulate.a = 1.0
	var changed := visible and text != _text.text
	_text.visible = not text.is_empty()
	$Tail.visible = _text.visible
	_panel.add_theme_stylebox_override("panel", preload("res://Content/ui/styles/enemy_intent_bubble.tres") if _text.visible else StyleBoxEmpty.new())
	_text.text = text
	_action_text = action_text
	_build_chips(categories)
	visible = true
	if changed:
		_pulse_refresh()
	var digits := _count_digits(text)
	_probe = "bubble=1 cats=%s digits=%d" % [
		"+".join(_category_names(categories)), digits]


## 只在**切进战斗阶段**时平滑淡出；规划期严禁任何定时自动隐藏。
func fade_out(seconds: float = 0.25) -> void:
	if not visible:
		return
	if _fade_tw != null and _fade_tw.is_valid():
		_fade_tw.kill()
	_fade_tw = create_tween()
	_fade_tw.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_IN_OUT)
	_fade_tw.tween_property(self, "modulate:a", 0.0, maxf(seconds, 0.05))
	_fade_tw.tween_callback(hide_bubble)


func alpha() -> float:
	return modulate.a


func hide_bubble() -> void:
	visible = false
	_action_text = ""
	_hovering = false
	if _refresh_tw != null and _refresh_tw.is_valid():
		_refresh_tw.kill()
	_refresh_tw = null
	if _fade_tw != null and _fade_tw.is_valid():
		_fade_tw.kill()
	_fade_tw = null
	modulate.a = 1.0
	_probe = "bubble=0 cats=none digits=0"


func is_open() -> bool:
	return visible


func probe_text() -> String:
	return _probe


func action_text() -> String:
	return _action_text


## 只往两个**场景内**图标位填贴图：1~2 个定性图标，低饱和、无声、无数字。
func show_turn(entries: Array) -> void:
	var keys := []
	var amounts: Array[int] = []
	for entry in entries.slice(0, 2):
		var key := String(entry[0])
		if not _icons.has(key):
			continue
		keys.append(key)
		amounts.append(int(entry[1]) if key in ["horse", "team", "sword", "bow", "staff", "shield"] else 0)
	show_intent("", keys, "")
	for i in keys.size():
		var count := _chip_row.get_node("Count%d" % i) as Label
		count.visible = amounts[i] > 0
		count.text = str(amounts[i]) if count.visible else ""
		_probe += " %s=%s" % [keys[i], count.text]
	_probe += " speech=%d" % int(_text.visible)


func _build_chips(categories: Array) -> void:
	$Panel/Margin/Col/ChipSlot/ChipRow/Count0.hide()
	$Panel/Margin/Col/ChipSlot/ChipRow/Count1.hide()
	var shown := 0
	for chip in _chips:
		chip.visible = false
		chip.texture = null
	for c in categories:
		if shown >= _chips.size():
			break
		var key := String(c)
		if not _icons.has(key):
			continue
		var chip := _chips[shown]
		chip.texture = load(String(_icons[key])) as Texture2D
		if key == "horse":
			var head := AtlasTexture.new()
			head.atlas = chip.texture
			var extent := chip.texture.get_size()
			head.region = Rect2(extent * Vector2(0.15, 0.20), extent * 0.42)
			chip.texture = head
		chip.self_modulate = Color("85C8FF") if key == "shield" else (Color("FF966D") if key in ["sword", "team", "bow", "staff"] else Color.WHITE)
		chip.visible = true
		shown += 1
	_chip_slot.visible = shown > 0


## 换意图时的轻呼吸（不改变布局、不触发砸落）。
func _pulse_refresh() -> void:
	if _refresh_tw != null and _refresh_tw.is_valid():
		_refresh_tw.kill()
	var half := Juice.enemy_bubble_refresh_sec() * 0.5
	modulate.a = 1.0
	_refresh_tw = create_tween()
	_refresh_tw.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_IN_OUT)
	_refresh_tw.tween_property(self, "modulate:a", 0.45, half)
	_refresh_tw.tween_property(self, "modulate:a", 1.0, half)


func _category_names(categories: Array) -> Array[String]:
	var out: Array[String] = []
	for c in categories:
		out.append(String(c))
	return out


## 纯文本里出现了阿拉伯数字吗（自检的反向校验读它）。
func _count_digits(text: String) -> int:
	var n := 0
	for i in text.length():
		var ch := text.unicode_at(i)
		if ch >= 48 and ch <= 57:
			n += 1
	return n


func _on_mouse_enter() -> void:
	if not visible:
		return
	_hovering = true
	hovered.emit(get_global_rect(), _action_text)


func _on_mouse_exit() -> void:
	if not _hovering:
		return
	_hovering = false
	unhovered.emit()
