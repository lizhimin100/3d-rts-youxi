extends Control
## 职责：长局常驻顶栏（血量 / 金币 / 层数 / 查看完整牌组）—— 地图 / 商店 / 营火共用。
## 属于：Screens/run
## 纪律：只读 RunState 快照；玩家点击只发信号，不直接改状态。

signal deck_requested
## BATON_H2：顶栏右侧常驻「地图」按钮 → 只读大地图浮层（与 M 键同一个开关）。
signal map_requested

const Juice := preload("res://Screens/world/art/juice_config.gd")

@onready var _hp_value: Label = %HpValue
@onready var _hp_fill: Panel = %HpFill
@onready var _hp_bar: Control = %HpBar
@onready var _gold_value: Label = %GoldValue
@onready var _layer_value: Label = %LayerValue
@onready var _deck_btn: Button = %DeckButton
@onready var _deck_count: Label = %DeckCount
@onready var _map_btn: Button = %MapButton

var _gold_display := 0.0
var _gold_tween: Tween = null
var _punch_tween: Tween = null
var _deck_shake: Tween = null
var _deck_flash: Tween = null
## 牌堆图标的"基准坐标"：抖动永远回到这一份，绝不允许累积漂移。
var _deck_base_pos := Vector2.ZERO
var _deck_base_taken := false
var _deck_n := 0
var _hp := 0
var _hp_max := 0
var _gold := 0
var _layer := 1
var _layers := 7


func _ready() -> void:
	_deck_btn.pressed.connect(func() -> void: deck_requested.emit())
	_deck_btn.mouse_entered.connect(func() -> void: _scale_btn(1.035, 0.10))
	_deck_btn.mouse_exited.connect(func() -> void: _scale_btn(1.0, 0.12))
	_map_btn.pressed.connect(func() -> void: map_requested.emit())
	_map_btn.mouse_entered.connect(func() -> void: _scale_button(_map_btn, 1.05, 0.10))
	_map_btn.mouse_exited.connect(func() -> void: _scale_button(_map_btn, 1.0, 0.12))
	set_state(0, 0, 0, 1, 9, false)


## 打开只读大地图时点亮顶栏地图按钮（再点一次 = 关闭）。
func set_map_active(on: bool) -> void:
	_map_btn.button_pressed = on
	_map_btn.modulate = Color(1.18, 1.1, 0.92, 1.0) if on else Color(1, 1, 1, 1)


## 金币旁唯一的那组 3 槽卷轴栏（单实例：战斗规划期由 RunRoot 临时挂到战斗 HUD 上，
## 退出战斗再挂回来 —— 全树永远只有这一份，绝不复制第二组）。
func scroll_bar() -> Control:
	return %ScrollSlots


func setup_texts() -> void:
	_deck_btn.text = I18n.t("run.top.deck")
	_deck_btn.tooltip_text = I18n.t("run.top.deck_tip")
	_map_btn.text = I18n.t("run.top.map")
	_map_btn.tooltip_text = I18n.t("run.top.map_tip")
	_layer_value.tooltip_text = I18n.t("run.top.layer_tip")
	_deck_count.text = str(_deck_n)
	_deck_count.tooltip_text = I18n.t("run.top.deck_count_tip")
	set_state(_hp, _hp_max, _gold, _layer, _layers, false)


## 顶栏牌堆张数（BATON_A：三选一入袋后飞牌落点 + "+1" 读数）。
func set_deck_count(count: int) -> void:
	_deck_n = maxi(count, 0)
	if _deck_count != null:
		_deck_count.text = str(_deck_n)


## 顶栏牌堆图标的全局矩形 —— 三选一弹窗的飞牌终点（每次开弹窗现读，绝不复用旧坐标）。
func deck_anchor_rect() -> Rect2:
	if _deck_btn == null or not is_instance_valid(_deck_btn):
		return Rect2()
	return _deck_btn.get_global_rect()


## 飞牌落袋反馈：暖金闪烁 + 微震（固定基准坐标，永远回正、零漂移）。
func flash_deck() -> void:
	if _deck_btn == null or not is_instance_valid(_deck_btn):
		return
	# 基准坐标在**抖动开始那一刻**取一次；容器若因为文字宽度变化重排过，这里拿到的就是新基准。
	_deck_base_pos = _deck_btn.position
	_deck_base_taken = true
	var amp := Juice.reward_deck_shake_px()
	var sec := Juice.reward_deck_shake_sec()
	if _deck_shake != null and _deck_shake.is_valid():
		_deck_shake.kill()
	_deck_shake = create_tween()
	_deck_shake.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	for i in 3:
		var dx := amp if i % 2 == 0 else -amp
		_deck_shake.tween_property(_deck_btn, "position", _deck_base_pos + Vector2(dx, 0.0), sec / 6.0)
	_deck_shake.tween_property(_deck_btn, "position", _deck_base_pos, sec / 3.0)
	# 闪烁：提亮 + 放大回弹（与位移分开一条 tween，互不抢属性）。
	if _deck_flash != null and _deck_flash.is_valid():
		_deck_flash.kill()
	_deck_btn.pivot_offset = _deck_btn.size * 0.5
	_deck_flash = create_tween()
	_deck_flash.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	_deck_flash.tween_property(_deck_btn, "modulate", Color(1.35, 1.24, 1.0, 1.0), sec * 0.28)
	_deck_flash.parallel().tween_property(_deck_btn, "scale",
		Vector2.ONE * Juice.reward_deck_flash_scale(), sec * 0.28)
	_deck_flash.tween_property(_deck_btn, "modulate", Color(1, 1, 1, 1), sec * 0.72)
	_deck_flash.parallel().tween_property(_deck_btn, "scale", Vector2.ONE, sec * 0.72)
	_deck_flash.tween_callback(_deck_settle)


## 收尾：把坐标与缩放**显式写回**基准值（不靠补间收敛，杜绝浮点残差）。
func _deck_settle() -> void:
	if _deck_base_taken and _deck_btn != null and is_instance_valid(_deck_btn):
		_deck_btn.position = _deck_base_pos
	if _deck_btn != null and is_instance_valid(_deck_btn):
		_deck_btn.scale = Vector2.ONE
		_deck_btn.modulate = Color(1, 1, 1, 1)


## 自检/截图读数：抖动结束后基准与实际坐标的偏差必须为 0。
func deck_shake_probe() -> String:
	var drift := 0.0
	if _deck_base_taken and _deck_btn != null and is_instance_valid(_deck_btn):
		drift = _deck_btn.position.distance_to(_deck_base_pos)
	return "base=%d,%d pos=%d,%d drift=%.4f count=%d anchor=%d,%d,%d,%d" % [
		int(_deck_base_pos.x), int(_deck_base_pos.y),
		int(_deck_btn.position.x), int(_deck_btn.position.y), drift, _deck_n,
		int(deck_anchor_rect().position.x), int(deck_anchor_rect().position.y),
		int(deck_anchor_rect().size.x), int(deck_anchor_rect().size.y)]


func set_state(hp: int, hp_max: int, gold: int, layer: int, layers: int, animate_gold: bool = true) -> void:
	_hp = maxi(hp, 0)
	_hp_max = maxi(hp_max, 1)
	_gold = maxi(gold, 0)
	_layer = clampi(layer, 0, layers)
	_layers = maxi(layers, 1)
	_hp_value.text = I18n.t("battle.hud.hp", {"hp": _hp, "max": _hp_max})
	_hp_value.add_theme_color_override("font_color",
		Color(0.953, 0.906, 0.808) if _hp > _hp_max * 0.35 else Color(0.965, 0.365, 0.302))
	_layer_value.text = I18n.t("run.top.layer", {"layer": maxi(_layer, 1), "layers": _layers})
	_resize_hp()
	if animate_gold and not is_equal_approx(_gold_display, float(_gold)):
		_roll_gold()
	else:
		_gold_display = float(_gold)
		_gold_value.text = str(_gold)


## 3 个卷轴槽：scrolls = RunInfo.scrolls；meta = scrolls.json 的展示元数据。
## 顶栏不再自己转发卷轴信号 —— RunRoot 直接连那一份唯一实例（见 scroll_bar()）。
func set_scrolls(scrolls: Array, slots: int, meta: Dictionary, can_use: bool,
		use_hint: String) -> void:
	var bar := scroll_bar()
	if bar != null and bar.has_method("set_state"):
		bar.call("set_state", scrolls, slots, meta, can_use, use_hint)


func scroll_probe() -> String:
	var bar := scroll_bar()
	if bar != null and bar.has_method("probe_text"):
		return String(bar.call("probe_text"))
	return "slots=0 filled=0 menu=0 can_use=0"


func close_scroll_menu() -> void:
	var bar := scroll_bar()
	if bar != null and bar.has_method("close_menu"):
		bar.call("close_menu")


func _resize_hp() -> void:
	if _hp_bar == null or _hp_fill == null:
		return
	var ratio := clampf(float(_hp) / float(maxi(_hp_max, 1)), 0.0, 1.0)
	_hp_fill.offset_right = maxf(_hp_bar.size.x * ratio, 0.0)


func _roll_gold() -> void:
	if _gold_tween != null and _gold_tween.is_valid():
		_gold_tween.kill()
	_gold_tween = create_tween()
	_gold_tween.tween_method(_set_gold_text, _gold_display, float(_gold), Juice.run_gold_roll_time())
	_gold_tween.finished.connect(func() -> void: _set_gold_text(float(_gold)))
	_punch()


func _set_gold_text(v: float) -> void:
	_gold_display = v
	_gold_value.text = str(int(round(v)))


func _punch() -> void:
	if _punch_tween != null and _punch_tween.is_valid():
		_punch_tween.kill()
	_gold_value.pivot_offset = _gold_value.size * 0.5
	_punch_tween = create_tween()
	_punch_tween.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	_punch_tween.tween_property(_gold_value, "scale",
		Vector2.ONE * Juice.run_gold_punch_scale(), 0.09)
	_punch_tween.tween_property(_gold_value, "scale", Vector2.ONE, 0.14)


func _scale_btn(target: float, dur: float) -> void:
	_scale_button(_deck_btn, target, dur)


func _scale_button(btn: Button, target: float, dur: float) -> void:
	btn.pivot_offset = btn.size * 0.5
	var t := create_tween()
	t.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	t.tween_property(btn, "scale", Vector2.ONE * target, dur)


func probe_text() -> String:
	return "hp=%d max=%d gold=%d layer=%d layers=%d" % [_hp, _hp_max, _gold, _layer, _layers]
