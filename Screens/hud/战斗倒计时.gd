extends Control
## 职责：战前布阵倒计时的**可编辑场景**（`3 → 2 → 1 → 开战！` 弹跳动效）。
## 属于：Screens/hud（屏幕像素层，不跟 3D 镜头缩放）
##
## 纪律：
##   · 静态布局全在 `战斗倒计时.tscn` 里（节点名就是契约），脚本只写文本 / 播 Tween；
##   · **不自己数秒**：阶段与剩余秒数全部来自 Model 的 BattleView（phase / countdown_step）；
##   · 文案走 I18n（`battle.countdown.*`）；
##   · 倒计时期间不拦截鼠标（MOUSE_FILTER_IGNORE）—— 玩家要能点单位看信息。
##
## 用法（战役战场持有）：
##   `update_state(view.get("phase"), int(view.get("countdown_step")), float(view.get("countdown_left")))`

const GO_HOLD := 0.75

var _mode := "hidden"          # hidden / count / go
var _last_step := -1
var _go_left := 0.0
var _pop: Tween

@onready var _plate: PanelContainer = %Plate
@onready var _big: Label = %BigNumber
@onready var _caption: Label = %Caption


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	set_anchors_preset(Control.PRESET_FULL_RECT)
	size = get_viewport_rect().size
	get_viewport().size_changed.connect(func() -> void: size = get_viewport_rect().size)
	visible = false


func _process(delta: float) -> void:
	if _mode != "go":
		return
	_go_left -= delta
	if _go_left <= 0.0:
		_mode = "hidden"
		visible = false


## 由 战役战场 每帧喂一次（只读 Model 的快照字段）。
func update_state(phase: String, step: int, _left: float) -> void:
	if phase == "formation_countdown":
		var n := maxi(step, 1)
		if _mode != "count":
			_mode = "count"
			_last_step = -1
			visible = true
			modulate.a = 1.0
		if n != _last_step:
			_last_step = n
			_big.text = str(n)
			_caption.text = I18n.t("battle.countdown.tip", {"n": n})
			_punch(1.0)
		return
	if _mode == "count":
		# 倒计时刚结束：播一记"开战！"，0.75 秒后自己收起来。
		_mode = "go"
		_go_left = GO_HOLD
		visible = true
		_big.text = I18n.t("battle.countdown.go")
		_caption.text = I18n.t("battle.countdown.hint")
		_punch(1.45)
		return
	if _mode == "hidden":
		visible = false


func _punch(strength: float) -> void:
	if _plate == null:
		return
	if _pop != null and _pop.is_valid():
		_pop.kill()
	_plate.pivot_offset = _plate.size * 0.5
	_plate.scale = Vector2.ONE * (1.0 + 0.22 * strength)
	_plate.modulate.a = 0.35
	_pop = create_tween().set_parallel(true)
	_pop.set_trans(Tween.TRANS_BACK).set_ease(Tween.EASE_OUT)
	_pop.tween_property(_plate, "scale", Vector2.ONE, 0.24)
	_pop.tween_property(_plate, "modulate:a", 1.0, 0.12)
