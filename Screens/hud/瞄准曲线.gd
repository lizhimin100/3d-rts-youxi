extends Control
## 职责：拖拽指向牌时那条**由箭节与箭头组成的贝塞尔瞄准曲线**（纯自绘，不吃节点排版）。
## 属于：Screens/hud（屏幕像素层）
##
## 纪律：
##   · 形态参数（箭节数 / 节长 / 线宽 / 弯曲度 / 三态配色）全部是本脚本的 @export，
##     在 Godot 编辑器里选中 AimCurve 节点就能直接调，代码里不写死观感；
##   · 只画，不判断能不能打 —— 合法/非法由 Model 的 CheckTarget 决定，这里只按 `state` 换色；
##   · 触控/鼠标都走同一条路：外部每帧喂 `from` / `to` / `state`，本脚本不碰输入。

## 三态配色（悬停中 / 合法目标 / 非法目标）
@export var color_neutral: Color = Color(0.96, 0.80, 0.42, 0.85)
@export var color_legal: Color = Color(0.42, 0.98, 0.62, 0.98)
@export var color_illegal: Color = Color(0.92, 0.42, 0.36, 0.75)

## 曲线形态
@export_range(0.0, 0.6, 0.01) var bend: float = 0.18
@export_range(3, 24, 1) var arrow_segments: int = 9
@export_range(6.0, 40.0, 1.0) var arrow_size: float = 15.0
@export_range(1.0, 8.0, 0.5) var line_width: float = 3.0
## 末端箭头放大倍数（比路上那些箭节更醒目）
@export_range(1.0, 2.5, 0.05) var head_scale: float = 1.5
## 流动感：0 = 静止；越大箭头越"往前跑"
@export_range(0.0, 4.0, 0.05) var flow_speed: float = 0.9
## 曲线起点的小圆点（卡牌顶部的"发射口"）
@export_range(0.0, 16.0, 0.5) var origin_dot: float = 5.0

var _from := Vector2.ZERO
var _to := Vector2.ZERO
var _state := "neutral"
var _active := false
var _flow := 0.0


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	set_anchors_preset(Control.PRESET_FULL_RECT)
	visible = false
	set_process(false)


## 外部每帧调：起点（卡牌顶部中心）/ 终点（指针）/ 状态（neutral / legal / illegal）
func set_aim(from: Vector2, to: Vector2, state: String) -> void:
	_from = from
	_to = to
	if state != _state:
		_state = state
		queue_redraw()
	if not _active:
		set_active(true)
	queue_redraw()


func set_active(on: bool) -> void:
	_active = on
	visible = on
	set_process(on)
	if not on:
		_flow = 0.0


func is_aiming() -> bool:
	return _active


func set_state(state: String) -> void:
	if state == _state:
		return
	_state = state
	queue_redraw()


func state() -> String:
	return _state


func _process(delta: float) -> void:
	if not _active:
		return
	_flow = fmod(_flow + delta * flow_speed, 1.0)
	queue_redraw()


func _color() -> Color:
	match _state:
		"legal":
			return color_legal
		"illegal":
			return color_illegal
		_:
			return color_neutral


## 二次贝塞尔：控制点 = 中点沿法线外推 bend×弦长（读起来是"甩出去的弧"，不是直线）。
func _point(t: float) -> Vector2:
	var mid := (_from + _to) * 0.5
	var chord := _to - _from
	var normal := Vector2(-chord.y, chord.x).normalized()
	if normal.y > 0.0:
		normal = -normal
	var ctrl := mid + normal * chord.length() * bend
	var u := 1.0 - t
	return _from * (u * u) + ctrl * (2.0 * u * t) + _to * (t * t)


func _tangent(t: float) -> Vector2:
	var d := _point(minf(t + 0.01, 1.0)) - _point(maxf(t - 0.01, 0.0))
	return d.normalized() if d.length() > 0.0001 else Vector2.RIGHT


func _draw() -> void:
	if not _active:
		return
	var col := _color()
	var chord := _to.distance_to(_from)
	if chord < 2.0:
		return
	# 箭节：沿曲线等距撒一串"V"，并按 flow 往前推（视觉上箭头在飞）
	var n := maxi(arrow_segments, 2)
	for i in n:
		var base := float(i) / float(n - 1)
		var t := clampf(fmod(base + _flow * 0.25, 1.0), 0.0, 1.0)
		var p := _point(t)
		var d := _tangent(t)
		var perp := Vector2(-d.y, d.x)
		var a := p - d * arrow_size * 0.9 + perp * arrow_size * 0.62
		var b := p
		var c := p - d * arrow_size * 0.9 - perp * arrow_size * 0.62
		# 越靠近起点的箭节越淡（末端最实）
		var k := lerpf(0.35, 1.0, t)
		var cc := Color(col.r, col.g, col.b, col.a * k)
		draw_line(b, a, cc, line_width, true)
		draw_line(b, c, cc, line_width, true)
	# 起点小圆（卡牌顶部发射口）
	if origin_dot > 0.5:
		draw_circle(_from, origin_dot, Color(col.r, col.g, col.b, col.a * 0.55))
	# 末端箭头：实心三角形，指向终点
	var head := arrow_size * head_scale
	var d2 := _tangent(1.0)
	var perp2 := Vector2(-d2.y, d2.x)
	var tip := _to
	var wing_a := tip - d2 * head + perp2 * head * 0.66
	var wing_b := tip - d2 * head - perp2 * head * 0.66
	draw_colored_polygon(PackedVector2Array([tip, wing_a, wing_b]), col)
	# 末端一圈微光，让"这一格可以打"更抓眼
	draw_arc(tip, head * 0.9, 0.0, TAU, 24, Color(col.r, col.g, col.b, col.a * 0.35), line_width * 0.8, true)
