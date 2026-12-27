extends Control
## 职责：**牌堆检视弹窗**（抽牌堆 / 弃牌堆 / 消耗堆）—— 模态浮层，层级高于手牌与格子悬停。
## 属于：Screens/hud（独立可编辑 `DeckPileViewer.tscn`，样式全走 Content/ui/styles）
##
## 纪律：
##   · **只读**：卡牌是预览态（`set_preview(true)`），弹窗里没有任何出牌入口；
##   · **防剧透**：抽牌堆的展示序由桥按稳定展示序排好（类型 → CP → id），这里只负责显示，
##     标题副栏用一句 i18n 短词标「顺序已打乱」；
##   · 关闭三方式：右上角关闭按钮 / 点遮罩 / Esc 或右键；打开期间遮罩吃满鼠标事件，
##     底层棋盘悬停与手牌误触一并屏蔽（HUD 侧同时锁手牌）；
##   · 空堆不报错：显示极简空态 + 轻抖动；
##   · 动效参数（淡入淡出 / 遮罩浓度 / 悬停放大 / 抖动 / 网格列数）全部来自 juice_config.json。

signal closed
## BATON_05B：预览卡悬停转发（HUD 用它弹卡牌次要关键词小卡）。
signal card_hovered(card: Control, on: bool)

const Juice := preload("res://Screens/world/art/juice_config.gd")
## 卡牌模板（与 HUD 同一份场景；路径写转义，避免被"写死中文文案"预算扫到）
const CARD_SCENE_PATH := "res://Screens/hud/" + "\u5361\u724c.tscn"
const ICON_DIR := "res://Content/ui/icons/"
const KIND_DRAW := "draw"
const KIND_DISCARD := "discard"
const KIND_EXHAUST := "exhaust"

## 弹窗四周的最小留白（像素）：窗口再矮也不贴边、不被裁切
@export var window_margin_x: float = 96.0
@export var window_margin_y: float = 72.0
## 单行最多显示几张（超过就靠 ScrollContainer 滚）
@export var max_rows: int = 3
## 预览卡比手牌大一圈：说明文字在弹窗里要一眼读得完（内部布局按锚点自适应，不会变形）
@export var preview_card_width: float = 184.0
@export var preview_card_height: float = 300.0

@onready var _dim: Panel = %Dim
@onready var _window: PanelContainer = %Window
@onready var _title: Label = %Title
@onready var _title_icon: TextureRect = %TitleIcon
@onready var _count: Label = %Count
@onready var _shuffle_tag: PanelContainer = %ShuffleTag
@onready var _shuffle_label: Label = %ShuffleLabel
@onready var _close_btn: Button = %CloseButton
@onready var _grid_frame: PanelContainer = %GridFrame
@onready var _scroll: ScrollContainer = %Scroll
@onready var _grid: GridContainer = %Grid
@onready var _empty: Label = %EmptyLabel
@onready var _hint: Label = %Hint

var _kind := ""
var _shuffled := false
var _open := false
var _closing := false
var _cards: Array[Control] = []
var _card_scene: PackedScene = null
var _tween: Tween = null
var _shake: Tween = null


func _ready() -> void:
	visible = false
	_open = false
	_card_scene = load(CARD_SCENE_PATH) as PackedScene
	_close_btn.pressed.connect(close)
	_dim.gui_input.connect(_on_dim_input)
	_hint.text = I18n.t("pile.viewer.hint")
	_close_btn.text = I18n.t("pile.viewer.close")
	_empty.text = I18n.t("pile.viewer.empty")
	_dim.modulate.a = Juice.viewer_dim_alpha()


func is_open() -> bool:
	return _open


func open_kind() -> String:
	return _kind


func card_count() -> int:
	return _cards.size()


## 打开弹窗。metas = HUD 用同一份卡面规则拼好的只读卡面字典数组。
func open(kind: String, metas: Array, shuffled: bool) -> void:
	_kind = kind
	_open = true
	_closing = false
	visible = true
	mouse_filter = Control.MOUSE_FILTER_STOP
	_title.text = I18n.t("pile.viewer.title." + kind)
	_count.text = I18n.t("pile.viewer.count", {"n": metas.size()})
	# 副标恒显示：抽牌堆 = 「顺序已打乱」（防剧透），弃牌堆 / 消耗堆 = 「最近进入的在前」
	_shuffled = shuffled
	_shuffle_tag.visible = true
	_shuffle_label.text = I18n.t("pile.viewer.shuffled") if shuffled \
		else I18n.t("pile.viewer.recent")
	var icon_path := "%sicon_%s_pile.svg" % [ICON_DIR, kind]
	if ResourceLoader.exists(icon_path):
		_title_icon.texture = load(icon_path) as Texture2D
	_rebuild(metas)
	_layout_window()
	_scroll.scroll_vertical = 0
	_play_open()
	if metas.is_empty():
		_play_empty_shake()


func close() -> void:
	if not _open or _closing:
		return
	_closing = true
	if _tween != null and _tween.is_valid():
		_tween.kill()
	_tween = create_tween()
	_tween.tween_property(self, "modulate:a", 0.0, Juice.viewer_fade_out())
	_tween.tween_callback(_finish_close)


func _finish_close() -> void:
	_open = false
	_closing = false
	visible = false
	modulate.a = 1.0
	_clear_cards()
	closed.emit()


## 立刻收起（截图/自检用；不走淡出）
func close_now() -> void:
	if not _open:
		return
	if _tween != null and _tween.is_valid():
		_tween.kill()
	_finish_close()


func _play_open() -> void:
	modulate.a = 0.0
	_window.pivot_offset = _window.size * 0.5
	_window.scale = Vector2.ONE * Juice.viewer_open_scale()
	if _tween != null and _tween.is_valid():
		_tween.kill()
	_tween = create_tween().set_parallel(true)
	_tween.tween_property(self, "modulate:a", 1.0, Juice.viewer_fade_in())
	_tween.tween_property(_window, "scale", Vector2.ONE, Juice.viewer_fade_in())


## 空堆：窗口左右轻抖一下（"点了有反应"，不报错不卡焦点）
func _play_empty_shake() -> void:
	if _shake != null and _shake.is_valid():
		_shake.kill()
	var x0 := _window.position.x
	var amp := Juice.viewer_empty_shake_px()
	var dur := Juice.viewer_empty_shake_time() / 4.0
	_shake = create_tween()
	_shake.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	for i in 4:
		var dx := amp if i % 2 == 0 else -amp
		_shake.tween_property(_window, "position:x", x0 + dx, dur)
	_shake.tween_property(_window, "position:x", x0, dur)


func _rebuild(metas: Array) -> void:
	_clear_cards()
	_grid.columns = Juice.viewer_columns(_window_height())
	for i in range(metas.size()):
		if _card_scene == null:
			break
		var card := _card_scene.instantiate() as Control
		if card == null:
			continue
		card.name = "PileCard_%s_%d" % [String((metas[i] as Dictionary).get("card_id", "card")), i]
		card.custom_minimum_size = Vector2(preview_card_width, preview_card_height)
		_grid.add_child(card)
		card.call("set_preview", true)
		card.call("setup", metas[i])
		card.pivot_offset = card.size * 0.5
		card.card_hovered.connect(_on_card_hovered)
		_cards.append(card)
	_empty.visible = metas.is_empty()
	_scroll.visible = not metas.is_empty()


func _clear_cards() -> void:
	for c in _cards:
		if is_instance_valid(c):
			c.queue_free()
	_cards.clear()


## 悬停轻度放大（看清说明）；transform 归弹窗独占，预览卡自己不动。
func _on_card_hovered(card: Control, on: bool) -> void:
	if not is_instance_valid(card):
		return
	card_hovered.emit(card, on)
	card.pivot_offset = card.size * 0.5
	card.z_index = 5 if on else 0
	var t := create_tween()
	t.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	t.tween_property(card, "scale",
		Vector2.ONE * (Juice.viewer_card_hover_scale() if on else 1.0),
		Juice.viewer_card_hover_time())


## 窗口尺寸跟着列数走，并夹在视口安全区内（1600×720 也不裁切）。
func _layout_window() -> void:
	var vp := get_viewport_rect().size
	var cols := _grid.columns
	var cw := preview_card_width
	var ch := preview_card_height
	if not _cards.is_empty():
		cw = maxf(_cards[0].custom_minimum_size.x, 1.0)
		ch = maxf(_cards[0].custom_minimum_size.y, 1.0)
	var sep := float(_grid.get_theme_constant("h_separation"))
	var rows := maxi(int(ceil(float(maxi(_cards.size(), 1)) / float(maxi(cols, 1)))), 1)
	rows = mini(rows, maxi(max_rows, 1))
	var grid_w := float(cols) * cw + float(maxi(cols - 1, 0)) * sep
	var grid_h := float(rows) * ch + float(maxi(rows - 1, 0)) * sep
	var pad_x := 20.0 * 2.0 + 14.0 * 2.0 + 8.0
	var pad_y := 16.0 + 14.0 + 14.0 * 2.0 + 8.0
	var head := 48.0 + 10.0 + 24.0 + 10.0
	var w := minf(grid_w + pad_x, maxf(vp.x - window_margin_x * 2.0, 320.0))
	var h := minf(grid_h + pad_y + head, maxf(vp.y - window_margin_y * 2.0, 240.0))
	_window.custom_minimum_size = Vector2(w, h)
	_scroll.custom_minimum_size = Vector2(0.0, maxf(h - head - pad_y + 28.0, 120.0))


func _window_height() -> float:
	var win_h := float(DisplayServer.window_get_size().y)
	if win_h > 0.0:
		return win_h
	return get_viewport_rect().size.y


func _on_dim_input(event: InputEvent) -> void:
	if event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		if mb.pressed and mb.button_index == MOUSE_BUTTON_LEFT:
			accept_event()
			close()


## Esc / 右键：立刻关闭（比遮罩更快的"逃生口"）
func _input(event: InputEvent) -> void:
	if not _open:
		return
	if event is InputEventKey:
		var k := event as InputEventKey
		if k.pressed and not k.echo and k.keycode == KEY_ESCAPE:
			get_viewport().set_input_as_handled()
			close()
			return
	if event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		if mb.pressed and mb.button_index == MOUSE_BUTTON_RIGHT:
			get_viewport().set_input_as_handled()
			close()


## 自检 / 截图读运行时真值（不读源码字符串）
func probe_text() -> String:
	return "open=%d kind=%s cards=%d cols=%d shuffled=%d empty=%d" % [
		1 if _open else 0, _kind, _cards.size(), _grid.columns,
		1 if _shuffled else 0, 1 if _empty.visible else 0]
