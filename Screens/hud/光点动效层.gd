extends Control
## 职责：**光点动效层**（战后分伤的唯一绘制层）——
##       ① 我方幸存单兵 → 化作暖金色光点汇聚到「待分配伤害池」；
##       ② 拖拽分伤时的贝塞尔瞄准线 + 悬停目标高亮；
##       ③ 确认结算后，光点沿弧线高速撞向敌人头像 + 撞击爆环。
## 属于：Screens/hud（全屏自绘，mouse_filter = IGNORE，绝不挡输入）
##
## 纪律：
##   · 只画，不算：还剩几点、撞谁、扣多少血全部由 Model / 分伤面板给；
##   · 自绘 Control 一律不画文字（字体要 _ready 缓存，这里干脆不用）；
##   · 数量/半径/时长都是 @export，颜色跟着意图类型走（`color` 参数由调用方给）。

@export var orb_radius := 5.0
@export var orb_gap := 13.0
@export var gather_duration := 0.45
@export var strike_duration := 0.32
@export var pool_color := Color(0.949, 0.831, 0.541, 1.0)
@export var aim_color := Color(0.851, 0.710, 0.361, 0.85)
@export var aim_bad_color := Color(0.78, 0.32, 0.26, 0.7)

var _pool_rect := Rect2()
var _idle := 0
var _orbs: Array[Dictionary] = []
var _aim_active := false
var _aim_from := Vector2.ZERO
var _aim_to := Vector2.ZERO
var _aim_valid := false
## Mode A 的"点选拾取"：手里捏着一颗光点跟着指针走（拖拽之外的第二种手感）
var _carry := false
var _carry_pos := Vector2.ZERO
var _carry_valid := false
var _rings: Array[Dictionary] = []
## 单兵"化光"的那一下：每个幸存者在原位先闪一团暖金（0.22s 扩张 + 淡出），
## 然后光点才起飞。没有这一层，光点就像凭空从池子里冒出来的。
var _flashes: Array[Dictionary] = []
var _t := 0.0


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	set_anchors_preset(Control.PRESET_FULL_RECT)
	size = get_viewport_rect().size
	get_viewport().size_changed.connect(func() -> void: size = get_viewport_rect().size)
	set_process(true)


## 分伤面板每帧告诉这里：池子在哪、还剩几颗。
func set_pool(rect: Rect2, remaining: int) -> void:
	_pool_rect = rect
	if remaining != _idle and not _flying():
		_idle = maxi(remaining, 0)
		queue_redraw()


## 幸存单位化作光点：每名单位按它的 **pop_weight** 化出 1/2/4 颗，从各自站位汇聚到池心。
## `points` 兼容两种形状：`Vector2`（老口径，1 颗）或 `{pos: Vector2, count: int}`（新口径）。
func gather(points: Array, remaining: int) -> void:
	for p in points:
		var from := Vector2.ZERO
		var n := 1
		if p is Vector2:
			from = p
		else:
			var d: Dictionary = p
			from = d.get("pos", Vector2.ZERO)
			n = maxi(int(d.get("count", 1)), 1)
		for k in n:
			# 先闪一下"人化成了能量"，再起飞；错峰让一串单兵像被依次点亮。
			if k == 0:
				_flashes.append({"at": from, "t": 0.0, "dur": 0.22,
					"color": pool_color, "scale": 1.0})
			_orbs.append({
				"from": from + _scatter(k),
				"to": _pool_center() + _scatter(_orbs.size()),
				"t": -0.02 - 0.012 * float(k),
				"dur": gather_duration + 0.03 * float(k),
				"color": pool_color,
				"size": orb_radius,
				"phase": "gather",
			})
	_idle = maxi(remaining, 0)
	set_process(true)
	queue_redraw()


## 拖拽瞄准线（valid = 当前指针下是可分配的敌人）。
func update_drag(active: bool, from: Vector2, to: Vector2, valid: bool) -> void:
	_aim_active = active
	_aim_from = from
	_aim_to = to
	_aim_valid = valid
	queue_redraw()


## **Mode A 第二种手感**：单击拾起一颗光点 → 跟着指针 → 再单击敌人头像投出去。
## `active=false` 时手里的光点消失（投出 / 取消）。
func set_carry(active: bool, pos: Vector2, valid: bool) -> void:
	_carry = active
	_carry_pos = pos
	_carry_valid = valid
	set_process(true)
	queue_redraw()


## 确认结算：每一份已分配的伤害 = 一串光点飞向该敌人的头像。
## `targets` = [{to: Vector2, count: int, color: Color}]
func strike(targets: Array, done: Callable = Callable()) -> void:
	var max_dur := 0.0
	for row in targets:
		var d: Dictionary = row
		var to: Vector2 = d.get("to", Vector2.ZERO)
		var n := int(d.get("count", 0))
		if n <= 0 or to.x < 0.0:
			continue
		var color: Color = d.get("color", Color(1.0, 0.42, 0.34, 1.0))
		for i in n:
			# 错峰：一颗接一颗（0.035s 间隔），读起来是"连射"而不是"一坨"
			var dur := strike_duration + 0.035 * float(i)
			max_dur = maxf(max_dur, dur + 0.035 * float(i))
			_orbs.append({
				"from": _pool_center() + _scatter(i * 3),
				"to": to + _scatter(i),
				"t": 0.0 - 0.035 * float(i),
				"dur": dur,
				"color": color,
				"size": orb_radius * 1.4,
				"phase": "strike",
			})
	_idle = 0
	set_process(true)
	queue_redraw()
	if max_dur > 0.0 and done.is_valid():
		await get_tree().create_timer(max_dur + 0.02).timeout
		done.call()


## 撞击爆环。
func burst(at: Vector2, color: Color) -> void:
	_rings.append({"at": at, "t": 0.0, "dur": 0.34, "color": color})
	set_process(true)
	queue_redraw()


func clear() -> void:
	_orbs.clear()
	_rings.clear()
	_flashes.clear()
	_aim_active = false
	_carry = false
	_idle = 0
	queue_redraw()


func probe_text() -> String:
	return "orbs=%d idle=%d aim=%d carry=%d flashes=%d" % [
		_orbs.size(), _idle, 1 if _aim_active else 0, 1 if _carry else 0, _flashes.size()]


func _flying() -> bool:
	for o in _orbs:
		var d: Dictionary = o
		if String(d.get("phase", "")) == "gather":
			return true
	return false


func _process(delta: float) -> void:
	if _orbs.is_empty() and _rings.is_empty() and _flashes.is_empty() \
			and not _aim_active and not _carry:
		set_process(false)
		return
	var alive: Array[Dictionary] = []
	for o in _orbs:
		var d: Dictionary = o
		d["t"] = float(d.get("t", 0.0)) + delta
		var dur := maxf(float(d.get("dur", 0.3)), 0.001)
		if float(d["t"]) < dur:
			alive.append(d)
		elif String(d.get("phase", "")) == "strike":
			burst(d.get("to", Vector2.ZERO), d.get("color", Color.WHITE))
	_orbs = alive
	var rings: Array[Dictionary] = []
	for r in _rings:
		var d: Dictionary = r
		d["t"] = float(d.get("t", 0.0)) + delta
		if float(d["t"]) < float(d.get("dur", 0.3)):
			rings.append(d)
	_rings = rings
	var flashes: Array[Dictionary] = []
	for f in _flashes:
		var d: Dictionary = f
		d["t"] = float(d.get("t", 0.0)) + delta
		if float(d["t"]) < float(d.get("dur", 0.22)):
			flashes.append(d)
	_flashes = flashes
	queue_redraw()


func _pool_center() -> Vector2:
	if _pool_rect.size.x <= 0.0:
		return get_viewport_rect().size * Vector2(0.5, 0.82)
	return _pool_rect.get_center()


## 池子周围的小散射（避免所有光点叠成一个点）。
func _scatter(i: int) -> Vector2:
	var n := 7
	var ang := float(i % n) / float(n) * TAU
	var r := 4.0 + float(i % 3) * 3.0
	return Vector2(cos(ang) * r, sin(ang) * r)


func _draw() -> void:
	# ⓪ 单兵化光的爆闪（在光点之下：先亮一团，再被光点带走）
	for f in _flashes:
		var d: Dictionary = f
		var k := clampf(float(d.get("t", 0.0)) / maxf(float(d.get("dur", 0.22)), 0.001), 0.0, 1.0)
		var at: Vector2 = d.get("at", Vector2.ZERO)
		var col: Color = d.get("color", pool_color)
		draw_circle(at, 7.0 + 16.0 * k, Color(col.r, col.g, col.b, (1.0 - k) * 0.30))
		draw_circle(at, 3.4 + 8.0 * k, Color(1, 0.96, 0.82, (1.0 - k) * 0.85))
		draw_arc(at, 10.0 + 26.0 * k, 0.0, TAU, 22,
			Color(col.r, col.g, col.b, (1.0 - k) * 0.55), 1.6, true)

	# ① 池子里的待分配光点（一到两排，暖金）
	if _idle > 0:
		var per_row := 7
		for i in _idle:
			var row := i / per_row
			var col := i % per_row
			var count_in_row := mini(per_row, _idle - row * per_row)
			var x := (float(col) - float(count_in_row - 1) * 0.5) * orb_gap
			var y := float(row) * orb_gap * 0.86
			var p := _pool_center() + Vector2(x, y)
			_draw_orb(p, pool_color, orb_radius, 1.0)

	# ② 飞行中的光点（gather 走缓出，strike 走加速弧线）
	for o in _orbs:
		var d: Dictionary = o
		if float(d.get("t", 0.0)) < 0.0:
			continue      # 还没起飞的（错峰延迟）不画，避免在池子里叠成一坨
		var dur := maxf(float(d.get("dur", 0.3)), 0.001)
		var k := clampf(float(d.get("t", 0.0)) / dur, 0.0, 1.0)
		var from: Vector2 = d.get("from", Vector2.ZERO)
		var to: Vector2 = d.get("to", Vector2.ZERO)
		var p := _arc(from, to, k, String(d.get("phase", "")) == "strike")
		var color: Color = d.get("color", pool_color)
		var a := 1.0 if k < 0.85 else (1.0 - (k - 0.85) / 0.15)
		_draw_orb(p, color, float(d.get("size", orb_radius)), a)
		# 拖尾
		var trail := _arc(from, to, maxf(k - 0.12, 0.0), String(d.get("phase", "")) == "strike")
		var fast := String(d.get("phase", "")) == "strike"
		draw_line(trail, p, Color(color.r, color.g, color.b, a * (0.55 if fast else 0.35)),
			maxf(orb_radius * (1.1 if fast else 0.8), 1.0), true)

	# ③ 拖拽瞄准线（贝塞尔 + 箭头）
	if _aim_active:
		var c := aim_color if _aim_valid else aim_bad_color
		var mid := (_aim_from + _aim_to) * 0.5 + Vector2(0, -70.0)
		var pts := PackedVector2Array()
		for i in 21:
			var k := float(i) / 20.0
			pts.append(_quad(_aim_from, mid, _aim_to, k))
		draw_polyline(pts, c, 2.4, true)
		if _aim_valid:
			var tip := _aim_to
			var dir := (tip - _quad(_aim_from, mid, _aim_to, 0.92)).normalized()
			var n := Vector2(-dir.y, dir.x)
			draw_colored_polygon(PackedVector2Array([
				tip, tip - dir * 14.0 + n * 6.5, tip - dir * 14.0 - n * 6.5]), c)
			_draw_orb(tip, pool_color, orb_radius * 1.15, 1.0)

	# ④ 撞击爆环
	for r in _rings:
		var d: Dictionary = r
		var k := clampf(float(d.get("t", 0.0)) / maxf(float(d.get("dur", 0.3)), 0.001), 0.0, 1.0)
		var col: Color = d.get("color", Color.WHITE)
		var at: Vector2 = d.get("at", Vector2.ZERO)
		draw_arc(at, 6.0 + 22.0 * k, 0.0, TAU, 24, Color(col.r, col.g, col.b, (1.0 - k) * 0.8), 2.2, true)

	# ⑤ 点选拾取中的那一颗（跟着指针，目标合法时外圈亮金）
	if _carry:
		var ring := pool_color if _carry_valid else aim_bad_color
		draw_arc(_carry_pos, orb_radius * 3.4, 0.0, TAU, 28,
			Color(ring.r, ring.g, ring.b, 0.75), 2.0, true)
		_draw_orb(_carry_pos, pool_color, orb_radius * 1.15, 1.0)


func _draw_orb(p: Vector2, color: Color, r: float, a: float) -> void:
	draw_circle(p, r * 2.4, Color(color.r, color.g, color.b, 0.10 * a))
	draw_circle(p, r * 1.55, Color(color.r, color.g, color.b, 0.22 * a))
	draw_circle(p, r, Color(color.r, color.g, color.b, 0.95 * a))
	draw_circle(p, r * 0.45, Color(1, 1, 1, 0.85 * a))


func _arc(from: Vector2, to: Vector2, k: float, fast: bool) -> Vector2:
	var e := k * k if fast else 1.0 - pow(1.0 - k, 2.0)
	var lift := -110.0 if fast else -46.0
	var mid := (from + to) * 0.5 + Vector2(0, lift * (1.0 - 0.35 * e))
	return _quad(from, mid, to, e)


func _quad(a: Vector2, b: Vector2, c: Vector2, k: float) -> Vector2:
	var ik := 1.0 - k
	return a * ik * ik + b * 2.0 * ik * k + c * k * k
