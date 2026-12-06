extends Control
## 职责：**指定废除手牌选择条**（BATON_12 · 坚毅+ 的模态交互）。
## 属于：Screens/hud（屏幕像素层；暖黑暗金，样式全在 `Content/ui/styles/`）
##
## 纪律：
##   · 规则一问三不知：待选 token / 卡名 / 费用全部来自 Model 快照（`abolish_choice` + `hand_cards`）；
##   · 本脚本只负责"画出来 + 点一张 → chosen(token)"，**不判断能不能废除**；
##   · 0 张 / 1 张的极端态由 Model 直接处理（0 跳过、1 自动），这里只处理 ≥2 张的浮层；
##   · 节点名是截图/自检契约（`Cards` / `PickerChip*`），改名要同步 `screens.json` 与 check_all。

signal chosen(token: String)

const CHIP_MIN := Vector2(148, 58)

@onready var _cards: HBoxContainer = $Plate/Col/Cards
@onready var _title: Label = $Plate/Col/Title
@onready var _hint: Label = $Plate/Col/Hint
@onready var _foot: Label = $Plate/Col/Foot

var _sig := ""
var _open := false


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_STOP
	visible = false
	_title.text = I18n.t("hand_picker.title")
	_hint.text = I18n.t("hand_picker.hint")


## 打开浮层。`choice` = Model 的 abolish_choice 快照；`entries` = token → {name, cost, rarity}。
func open(choice: Dictionary, entries: Dictionary) -> void:
	var tokens: Array = choice.get("tokens", [])
	var sig := String(choice.get("source_card_id", "")) + "|" + ",".join(tokens)
	if sig == _sig and _open:
		return
	_sig = sig
	_open = true
	for child in _cards.get_children():
		child.queue_free()
	for i in tokens.size():
		var token := String(tokens[i])
		var row: Dictionary = entries.get(token, {})
		var name := String(row.get("name", token))
		var cost := int(row.get("cost", 0))
		var chip := Button.new()
		chip.name = "PickerChip%d" % i
		chip.text = "%s\n%d CP" % [name, cost]
		chip.custom_minimum_size = CHIP_MIN
		chip.tooltip_text = I18n.t("hand_picker.pick_tip", {"card": name})
		chip.add_theme_font_size_override("font_size", 15)
		chip.add_theme_stylebox_override("normal",
			load("res://Content/ui/styles/btn_dark_normal.tres"))
		chip.add_theme_stylebox_override("hover",
			load("res://Content/ui/styles/btn_dark_hover.tres"))
		chip.add_theme_stylebox_override("pressed",
			load("res://Content/ui/styles/btn_dark_pressed.tres"))
		chip.pressed.connect(_on_chip_pressed.bind(token))
		_cards.add_child(chip)
	_foot.text = I18n.t("hand_picker.count", {"n": tokens.size()})
	visible = true
	modulate.a = 0.0
	var tw := create_tween()
	tw.tween_property(self, "modulate:a", 1.0, 0.16)


func close() -> void:
	if not _open and not visible:
		return
	_open = false
	_sig = ""
	visible = false


func is_open() -> bool:
	return _open and visible


## 自检钩子：当前画了几张可选牌。
func chip_count() -> int:
	return _cards.get_child_count()


## 自检钩子：第 i 张牌的屏幕矩形（0 重叠/0 越界断言读它）。
func chip_rect(i: int) -> Rect2:
	if i < 0 or i >= _cards.get_child_count():
		return Rect2()
	return (_cards.get_child(i) as Control).get_global_rect()


func _on_chip_pressed(token: String) -> void:
	chosen.emit(token)
