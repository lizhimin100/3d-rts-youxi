extends Button
## 职责：随机事件里的一个选择按钮（文案 100% 来自 ui.csv，样式来自共享 StyleBox）。
## 属于：Screens/run
## 纪律：只发按下信号；结算由 EventScreen → RunRoot → Model。

signal option_pressed(index: int)

var option_index := -1


func _ready() -> void:
	pressed.connect(func() -> void: option_pressed.emit(option_index))
	mouse_entered.connect(func() -> void: _scale(1.012))
	mouse_exited.connect(func() -> void: _scale(1.0))


func setup(index: int, text_value: String) -> void:
	option_index = index
	text = "%d. %s" % [index + 1, text_value]
	tooltip_text = text_value
	pivot_offset = size * 0.5


func _scale(target: float) -> void:
	pivot_offset = size * 0.5
	var t := create_tween().set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	t.tween_property(self, "scale", Vector2.ONE * target, 0.1)
