extends Control
## 职责：**六状态专属施加迸发**（BATON_D）——只画在头像 / 徽章周边，一次性、程序化、零贴图。
## 属于：Screens/hud（场景 `状态迸发.tscn`；由 状态徽章栏 / 情报卡调用）
##
## 六种形态（颜色与全部数量/半径/时长都在 juice_config.json 的 status_fx）：
##   anger   红焰裂闪：三道弧形火斩 + 上升余烬
##   sturdy  橙盾锁：六边形护盾环 + 中央锁扣
##   frenzy  金电脉冲：放射状折线闪电 + 高频扩散环
##   timid   暗影下压：压扁的暗色影团 + 下沉雾丝
##   fragile 蓝盾碎裂：飞散三角碎片 + 断续碎环
##   weak    紫雾缠绕：螺旋雾线 + 游离雾点
##
## 纪律：本文件不写死任何数量 / 半径 / 时长；缺字段一律回落 Juice 的默认值。

const Juice := preload("res://Screens/world/art/juice_config.gd")

const SCENE_PATH := "res://Screens/hud/status_burst.tscn"

var _kind := ""
var _debuff := false
var _t := 0.0
var _dur := 0.5
var _radius := 46.0


## 静态入口：在 host 上生成一团迸发，中心点用 host 局部坐标。
static func burst(host: Node, kind: String, center: Vector2, debuff: bool) -> void:
	if host == null or kind.is_empty():
		return
	var scene := load(SCENE_PATH) as PackedScene
	if scene == null:
		return
	var fx := scene.instantiate()
	host.add_child(fx)
	fx.call("setup", kind, center, debuff)


func setup(kind: String, center: Vector2, debuff: bool) -> void:
	_kind = kind
	_debuff = debuff
	_dur = maxf(Juice.status_fx_duration(), 0.05)
	_radius = Juice.status_fx_radius()
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	z_index = 12
	size = Vector2(_radius * 2.0, _radius * 2.0)
	position = center - size * 0.5
	pivot_offset = size * 0.5
	_t = 0.0
	set_process(true)


func _process(delta: float) -> void:
	_t += delta / _dur
	if _t >= 1.0:
		set_process(false)
		queue_free()
		return
	queue_redraw()


func _draw() -> void:
	if _kind.is_empty():
		return
	var c := Vector2(_radius, _radius)
	var col := Juice.status_color(_kind, "#FF5242")
	var alpha := clampf(1.0 - _t, 0.0, 1.0)
	var t := clampf(_t, 0.0, 1.0)
	match _kind:
		"anger": _draw_anger(c, col, alpha, t)
		"sturdy": _draw_sturdy(c, col, alpha, t)
		"frenzy": _draw_frenzy(c, col, alpha, t)
		"timid": _draw_timid(c, col, alpha, t)
		"fragile": _draw_fragile(c, col, alpha, t)
		"weak": _draw_weak(c, col, alpha, t)
		_: _draw_ring(c, col, alpha, t)


func _draw_ring(c: Vector2, col: Color, alpha: float, t: float) -> void:
	var w := Juice.status_fx_ring_width()
	var a := alpha * Juice.status_fx_ring_alpha()
	draw_arc(c, _radius * (0.35 + 0.6 * t), 0.0, TAU, 40, Color(col.r, col.g, col.b, a), w, true)


func _draw_anger(c: Vector2, col: Color, alpha: float, t: float) -> void:
	var w := Juice.status_fx_ring_width() * 1.6
	# 三道火斩（错峰角度）
	for i in 3:
		var a0 := -0.7 + float(i) * 1.05 + t * 0.5
		var r := _radius * (0.45 + 0.45 * t)
		var a := alpha * (0.95 - float(i) * 0.18)
		draw_arc(c, r, a0, a0 + 0.62, 14, Color(col.r, col.g, col.b, a), w, true)
	# 上升余烬
	var n := Juice.status_fx_particles()
	var s := Juice.status_fx_particle_size()
	for i in n:
		var ang := TAU * float(i) / float(maxi(n, 1)) + 0.4
		var rr := _radius * (0.25 + 0.3 * float(i % 3))
		var rise := _radius * 0.9 * t
		var p := c + Vector2(cos(ang) * rr * (1.0 - 0.4 * t), sin(ang) * rr * 0.5 - rise)
		var a := alpha * (0.9 - 0.5 * float(i % 2))
		draw_circle(p, s * (1.0 - 0.6 * t), Color(1.0, 0.72, 0.36, a))


func _draw_sturdy(c: Vector2, col: Color, alpha: float, t: float) -> void:
	var w := Juice.status_fx_ring_width()
	var r := _radius * (0.42 + 0.28 * t)
	var a := alpha * Juice.status_fx_ring_alpha()
	var pts := PackedVector2Array()
	for i in 7:
		var ang := TAU * float(i) / 6.0 - PI * 0.5
		pts.append(c + Vector2(cos(ang), sin(ang)) * r)
	draw_polyline(pts, Color(col.r, col.g, col.b, a), w, true)
	# 锁体
	var bw := r * 0.62
	var bh := r * 0.46
	var rect := Rect2(c - Vector2(bw, bh) * 0.5 + Vector2(0, r * 0.10), Vector2(bw, bh))
	draw_rect(rect, Color(col.r, col.g, col.b, a * 0.55), true, -1.0)
	draw_rect(rect, Color(1.0, 0.94, 0.82, a), w * 0.8, false)
	draw_arc(c + Vector2(0, r * 0.10) - Vector2(0, bh * 0.42), bw * 0.30, PI, TAU, 12,
		Color(1.0, 0.94, 0.82, a), w * 0.9, true)


func _draw_frenzy(c: Vector2, col: Color, alpha: float, t: float) -> void:
	var w := Juice.status_fx_ring_width() * 0.9
	var n := Juice.status_fx_bolts()
	var span := Juice.status_fx_bolt_span()
	for i in n:
		var ang := TAU * float(i) / float(maxi(n, 1)) + 0.2
		var dir := Vector2(cos(ang), sin(ang))
		var side := Vector2(-dir.y, dir.x)
		var r0 := _radius * 0.18
		var r1 := _radius * (0.55 + 0.35 * t)
		var pts := PackedVector2Array()
		pts.append(c + dir * r0)
		pts.append(c + dir * (r0 + (r1 - r0) * 0.45) + side * span * 0.22)
		pts.append(c + dir * (r0 + (r1 - r0) * 0.72) - side * span * 0.18)
		pts.append(c + dir * r1)
		draw_polyline(pts, Color(col.r, col.g, col.b, alpha), w, true)
	draw_arc(c, _radius * (0.3 + 0.55 * t), 0.0, TAU, 32,
		Color(1.0, 0.96, 0.78, alpha * 0.7), w * 1.2, true)


func _draw_timid(c: Vector2, col: Color, alpha: float, t: float) -> void:
	# 压扁的暗影团（下压）
	draw_set_transform(c + Vector2(0, _radius * 0.10 * t), 0.0, Vector2(1.35, 0.62))
	draw_circle(Vector2.ZERO, _radius * (0.45 + 0.25 * t), Color(col.r, col.g, col.b, alpha * 0.55))
	draw_circle(Vector2.ZERO, _radius * (0.30 + 0.18 * t), Color(0.02, 0.02, 0.03, alpha * 0.6))
	draw_set_transform(Vector2.ZERO, 0.0, Vector2.ONE)
	# 下沉雾丝
	var n := Juice.status_fx_mist()
	for i in n:
		var x := (float(i) / float(maxi(n, 1)) - 0.5) * _radius * 1.5
		var y0 := -_radius * 0.35 + float(i % 3) * _radius * 0.18
		var y1 := y0 + _radius * (0.6 + 0.5 * t)
		draw_line(c + Vector2(x, y0), c + Vector2(x * 0.9, y1),
			Color(col.r + 0.12, col.g + 0.12, col.b + 0.14, alpha * 0.5), 2.0, true)


func _draw_fragile(c: Vector2, col: Color, alpha: float, t: float) -> void:
	# 断续碎环
	var seg := 12
	var w := Juice.status_fx_ring_width()
	var r := _radius * (0.40 + 0.42 * t)
	for i in seg:
		if i % 3 == 0:
			continue
		var a0 := TAU * float(i) / float(seg)
		draw_arc(c, r, a0, a0 + TAU / float(seg) * 0.62, 6,
			Color(col.r, col.g, col.b, alpha * 0.8), w, true)
	# 飞散碎片
	var n := Juice.status_fx_shards()
	var speed := Juice.status_fx_shard_speed()
	for i in n:
		var ang := TAU * float(i) / float(maxi(n, 1)) + 0.31
		var dir := Vector2(cos(ang), sin(ang))
		var side := Vector2(-dir.y, dir.x)
		var d := speed * t
		var s := 7.0 * (1.0 - 0.55 * t)
		var p := c + dir * d
		var tri := PackedVector2Array([p + dir * s, p - dir * s * 0.4 + side * s * 0.55,
			p - dir * s * 0.4 - side * s * 0.55])
		draw_colored_polygon(tri, Color(0.72, 0.90, 1.0, alpha * 0.9))


func _draw_weak(c: Vector2, col: Color, alpha: float, t: float) -> void:
	var turns := Juice.status_fx_coil_turns()
	var steps := 36
	var pts := PackedVector2Array()
	for i in steps:
		var k := float(i) / float(steps - 1)
		var ang := turns * TAU * k + t * TAU * 0.6
		var r := _radius * (0.10 + 0.55 * k) * (1.0 - 0.25 * t)
		pts.append(c + Vector2(cos(ang), sin(ang) * 0.82) * r)
	if pts.size() >= 2:
		draw_polyline(pts, Color(col.r, col.g, col.b, alpha * 0.85), 2.4, true)
	var n := Juice.status_fx_mist()
	for i in n:
		var ang := TAU * float(i) / float(maxi(n, 1)) - t * 2.0
		var r := _radius * (0.35 + 0.35 * float(i % 3) / 2.0)
		var p := c + Vector2(cos(ang), sin(ang) * 0.8) * r
		draw_circle(p, Juice.status_fx_particle_size() * 0.8,
			Color(col.r, col.g, col.b, alpha * 0.55))
