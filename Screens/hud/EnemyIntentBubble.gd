extends Control
## 职责：**敌人意图气泡**（暖黑暗金 · 上指小尖角）。
##       上方是羊皮纸暖白的定性短句（最多 2 行），正下方暗色括号槽里放 1~2 个
##       低饱和定性小图标（攻/防/强/负面）。**绝不出现阿拉伯数字与兵种名**。
## 属于：Screens/hud（屏幕像素层，不跟 3D 镜头缩放）
##
## 纪律：
##   · 文案只收 i18n 渲染后的字符串（bubble_text_key），本脚本不写中文、不拼数字；
##   · 图标/颜色/名字全部来自 enemies.json 的 category_visuals（经 Model 快照传进来），
##     这里只 load + 压低饱和，不 switch 类型；
##   · 位置/尺寸全在 `EnemyIntentBubble.tscn` 里（节点名就是契约）；
##   · 悬停详细行动由上层（RightEnemyStage）接 `hovered/unhovered` 信号弹暖黑浮窗。

signal hovered(rect: Rect2, action_text: String)
signal unhovered

const MAX_LINES := 2
## 定性图标的"低调"处理：暖灰压暗（不做 shader，避免多一层材质）
const CHIP_TINT := Color(0.78, 0.73, 0.64, 0.92)

@onready var _panel: PanelContainer = $Panel
@onready var _text: Label = $Panel/Margin/Col/BubbleText
@onready var _chip_slot: PanelContainer = $Panel/Margin/Col/ChipSlot
@onready var _chip_row: HBoxContainer = $Panel/Margin/Col/ChipSlot/ChipRow

var _icons: Dictionary = {}
var _colors: Dictionary = {}
var _action_text := ""
var _probe := "bubble=0 cats=none digits=0"

var _hovering := false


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
	for k in visuals.keys():
		var row: Dictionary = visuals[k]
		var path := String(row.get("icon", ""))
		if not path.is_empty() and ResourceLoader.exists(path):
			_icons[String(k)] = path
		_colors[String(k)] = String(row.get("color", "#D9B55C"))


## 显示一条意图：`text` = 气泡短句（已本地化）；`categories` = 1~2 个定性枚举；
## `action_text` = 悬停详细行动（已本地化、含真实数值）。
func show_intent(text: String, categories: Array, action_text: String) -> void:
	_text.text = text
	_action_text = action_text
	_build_chips(categories)
	visible = true
	var digits := _count_digits(text)
	_probe = "bubble=1 cats=%s digits=%d" % [
		"+".join(_category_names(categories)), digits]


func hide_bubble() -> void:
	visible = false
	_action_text = ""
	_hovering = false
	_probe = "bubble=0 cats=none digits=0"


func is_open() -> bool:
	return visible


func probe_text() -> String:
	return _probe


func action_text() -> String:
	return _action_text


func _build_chips(categories: Array) -> void:
	for c in _chip_row.get_children():
		c.queue_free()
	var shown := 0
	for c in categories:
		var key := String(c)
		if shown >= 2:
			break
		if not _icons.has(key):
			continue
		var icon := TextureRect.new()
		icon.name = "Chip_" + key
		icon.texture = load(String(_icons[key])) as Texture2D
		icon.custom_minimum_size = Vector2(20, 20)
		icon.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
		icon.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
		icon.mouse_filter = Control.MOUSE_FILTER_IGNORE
		icon.self_modulate = CHIP_TINT
		_chip_row.add_child(icon)
		shown += 1
	_chip_slot.visible = shown > 0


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
