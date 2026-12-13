extends Button
## 职责：随机事件里的一个选择按钮（文案 100% 来自 ui.csv，样式来自共享 StyleBox）。
## 属于：Screens/run
## 纪律：只发按下信号；结算由 EventScreen → RunRoot → Model。

signal option_pressed(index: int)
## BATON_H2：悬停进出（EventScreen 用它弹出「关联卡牌 + 机制词条」说明）。
signal option_hovered(index: int, on: bool)

var option_index := -1


func _ready() -> void:
	pressed.connect(func() -> void: option_pressed.emit(option_index))
	mouse_entered.connect(func() -> void:
		_scale(1.012)
		option_hovered.emit(option_index, true))
	mouse_exited.connect(func() -> void:
		_scale(1.0)
		option_hovered.emit(option_index, false))


func setup(index: int, text_value: String) -> void:
	option_index = index
	text = "%d. %s" % [index + 1, text_value]
	# BATON_H2：**不再**挂引擎原生 tooltip —— 悬停说明改由 EventScreen 的
	# 「卡牌实景 + 机制词条」浮层负责，绝不复读按钮上已有的文案。
	tooltip_text = ""
	pivot_offset = size * 0.5


func _scale(target: float) -> void:
	pivot_offset = size * 0.5
	var t := create_tween().set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	t.tween_property(self, "scale", Vector2.ONE * target, 0.1)
