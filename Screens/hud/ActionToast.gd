extends PanelContainer
## 职责：**出牌被拒 / 短提示**的轻量飘字（2026-12-05 BATON_4）。
## 属于：Screens/hud（屏幕像素层）
##
## 纪律：
##   · 只显示一行文本，1.2 秒后自动淡出；不遮操作（`mouse_filter = IGNORE`，宽 440px 贴着屏幕中下方）；
##   · 手感参数（淡入 / 停留 / 淡出 / 上浮距离）全部走 `Content/data/juice_config.json` 的 `reject` 段；
##   · 颜色 / 底板来自 `Content/ui/styles/hud_plate.tres`（暖黑暗金），本脚本不写任何色值字面量；
##   · 文案由调用方经 I18n 取好后传进来 —— 这里不拼中文、不判断拒绝原因。

const Juice := preload("res://Screens/world/art/juice_config.gd")

@onready var _label: Label = $ToastLabel

var _hold_left := 0.0
var _live_tween: Tween = null


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	visible = false
	set_process(false)


## 弹一句提示。`hold <= 0` 用 juice 的默认停留时长。
func show_text(text: String, hold: float = 0.0) -> void:
	if text.is_empty():
		return
	if _label == null:
		return
	if _live_tween != null and _live_tween.is_valid():
		_live_tween.kill()
	_label.text = text
	visible = true
	_hold_left = hold if hold > 0.0 else Juice.reject_hold()
	modulate.a = 0.0
	var rise := Juice.reject_rise_px()
	var base := position
	position.y = base.y + rise
	var t := create_tween().set_parallel(true)
	t.set_trans(Tween.TRANS_QUAD).set_ease(Tween.EASE_OUT)
	t.tween_property(self, "modulate:a", 1.0, Juice.reject_fade_in())
	t.tween_property(self, "position:y", base.y, Juice.reject_fade_in())
	_live_tween = t
	set_process(true)


func clear() -> void:
	if _live_tween != null and _live_tween.is_valid():
		_live_tween.kill()
	_label.text = ""
	visible = false
	_hold_left = 0.0
	set_process(false)


func _process(delta: float) -> void:
	if _hold_left <= 0.0:
		return
	_hold_left -= delta
	if _hold_left <= 0.0:
		_fade_out()


func _fade_out() -> void:
	if _live_tween != null and _live_tween.is_valid():
		_live_tween.kill()
	var t := create_tween()
	t.set_trans(Tween.TRANS_QUAD).set_ease(Tween.EASE_IN)
	t.tween_property(self, "modulate:a", 0.0, Juice.reject_fade_out())
	t.tween_callback(func() -> void:
		visible = false
		set_process(false))
	_live_tween = t


## 探针（自检 / 截图读运行时真值）：`visible=1 hold=0.42 text=...”`
func probe_text() -> String:
	return "visible=%d hold=%.2f text=%s" % [1 if visible else 0, maxf(_hold_left, 0.0), _label.text if _label != null else ""]
