extends Control
## 职责：敌人头像表面的**程序化裂纹**（BATON_I-1 鞭尸段 2）——
##       溢出光团每命中 1~2 颗就多裂一道，从 1~2 道细裂蔓延到密布蛛网深裂。
## 属于：Screens/hud（敌人格 `DropRoot` 内的自绘子节点，z 序在头像之上、数字之下）
##
## 纪律：
##   · 不画文字、不吃输入（MOUSE_FILTER_IGNORE）；
##   · 裂纹数量 = 阶段 × `crack_per_stage`（数量与线宽/颜色全部来自 juice_config › death_stage）；
##   · 形状由**固定公式**生成（角度/长度用 sin 哈希），同一 stage 每次重画完全一致，
##     不会因为 10Hz 刷新而"裂纹乱跳"。

var stage := 0
var center := Vector2.ZERO
var radius := 40.0
var color := Color(0.10, 0.07, 0.05, 0.92)
var edge_color := Color(1.0, 0.62, 0.30, 0.55)
var width := 2.0
var per_stage := 3
var max_stage := 3


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	set_anchors_preset(Control.PRESET_FULL_RECT)
	visible = false


## 头像圆环（局部坐标）：中心 + 半径。
func configure(at: Vector2, r: float) -> void:
	center = at
	radius = maxf(r, 6.0)
	queue_redraw()


## 0 = 无裂；1~max_stage = 逐级蔓延。
func set_stage(n: int) -> void:
	stage = clampi(n, 0, max_stage)
	visible = stage > 0
	queue_redraw()


func set_per_stage(n: int) -> void:
	per_stage = maxi(n, 1)
	queue_redraw()


func set_max_stage(n: int) -> void:
	max_stage = maxi(n, 1)
	stage = clampi(stage, 0, max_stage)
	queue_redraw()


func stage_value() -> int:
	return stage


func _draw() -> void:
	if stage <= 0:
		return
	var count := stage * per_stage
	for i in count:
		# 主裂：从内圈往外，3 段折线；长度随 stage 递增。
		var ang := _hash01(i * 3 + 1) * TAU
		var reach := radius * lerpf(0.45, 0.96, _hash01(i * 7 + 2))
		if stage >= max_stage:
			reach = radius * lerpf(0.70, 1.02, _hash01(i * 7 + 2))
		var from := center + Vector2(cos(ang), sin(ang)) * radius * 0.10
		var pts := PackedVector2Array([from])
		var p := from
		var step := reach / 3.0
		for k in 3:
			var jitter := (_hash01(i * 11 + k * 5 + 3) - 0.5) * 0.55
			var dir := Vector2(cos(ang + jitter), sin(ang + jitter * 1.4))
			p = p + dir * step * lerpf(1.15, 0.82, float(k) / 2.0)
			pts.append(p)
		draw_polyline(pts, color, width, true)
		draw_polyline(pts, Color(edge_color.r, edge_color.g, edge_color.b,
			edge_color.a * lerpf(0.55, 0.95, float(stage) / float(max_stage))), width * 0.45, true)
		# 分叉：stage≥2 每道主裂再带一小段岔
		if stage >= 2 and i % 2 == 0:
			var branch_from := pts[1]
			var bang := ang + (0.8 if i % 4 == 0 else -0.8)
			var bend := branch_from + Vector2(cos(bang), sin(bang)) * radius * 0.22
			draw_line(branch_from, bend, color, width * 0.7, true)


## 固定 0..1 哈希（同一 index 永远同一值 —— 刷新不跳纹）。
func _hash01(n: int) -> float:
	var x := float(n) * 12.9898 + 78.233
	return absf(sin(x) * 43758.5453) - floor(absf(sin(x) * 43758.5453))
