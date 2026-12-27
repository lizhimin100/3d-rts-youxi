extends Control
## 职责：**结算瞄准虚线层**（BATON_I-1）——
##       每一条已经分配出去的士兵，从它的 3D 身体中心（投影到屏幕）拉一条
##       **柔和发光的动态流动虚线**，精准指向它被派往的那名敌人的头像中心。
##
## 为什么单独一层：
##   · 分配状态是 Model 草稿（`_unit_target`）的事实，光点/标记层只负责"谁是待命兵"；
##     拉线需要"每个 uid 各一条"，与"光团颗数"是两套粒度，混在光点层里会互相覆盖；
##   · 这一层必须 `MOUSE_FILTER_IGNORE`：任何像素都不许挡住敌人格分配条与「确定」按钮。
##
## 纪律：
##   · 只画线：起点 / 终点全部由战役战场用**当前相机投影**算好传进来，本文件不算世界坐标；
##   · 线宽 / 虚线节拍 / 流速 / 弧度 / 淡出时长全部读 `juice_config.json › aim_line`；
##   · 熄灭是"逐条淡出"：光团从哪名士兵身上飞出去，就淡出哪一条，绝不整层硬切。

const Juice := preload("res://Screens/world/art/juice_config.gd")

## 一条线：{uid, from, to, alpha, fade_delay, fading}
var _lines: Array[Dictionary] = []
var _t := 0.0
var _drawn := 0
var _probe := "lines=0"


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	set_anchors_preset(Control.PRESET_FULL_RECT)
	size = get_viewport_rect().size
	get_viewport().size_changed.connect(_on_viewport_resized)
	set_process(false)


func _on_viewport_resized() -> void:
	size = get_viewport_rect().size
	queue_redraw()


## 用最新的一批分配关系重建线表（`rows` = [{uid, from, to}]）。
## 已经存在的 uid 只更新端点，不重置淡出进度（10Hz 刷新不会把线闪断）。
func set_lines(rows: Array) -> void:
	var keep := {}
	for line in _lines:
		var d: Dictionary = line
		keep[int(d.get("uid", -1))] = d
	var next: Array[Dictionary] = []
	for raw in rows:
		var r: Dictionary = raw
		var uid := int(r.get("uid", -1))
		if uid < 0:
			continue
		var from: Vector2 = r.get("from", Vector2.ZERO)
		var to: Vector2 = r.get("to", Vector2.ZERO)
		var line: Dictionary = keep.get(uid, {})
		if line.is_empty():
			line = {
				"uid": uid,
				"from": from,
				"to": to,
				"alpha": 1.0,
				"fade_delay": -1.0,
				"fading": false,
			}
		else:
			line["from"] = from
			line["to"] = to
		line["points"] = r.get("points", 1)
		next.append(line)
	_lines = next
	_probe = "lines=%d" % _lines.size()
	set_process(not _lines.is_empty())
	queue_redraw()


## 这一批士兵起飞了：按顺序错峰淡出它们各自的线（delay 秒后再开始淡）。
func fade_uids(uids: Array, stagger: float = 0.0) -> int:
	var n := 0
	for i in uids.size():
		var uid := int(uids[i])
		for line in _lines:
			var d: Dictionary = line
			if int(d.get("uid", -1)) != uid:
				continue
			if bool(d.get("fading", false)):
				break
			d["fading"] = true
			d["fade_delay"] = float(Juice.av().aim_hold) + float(i)*maxf(stagger,0.0)
			n += 1
			break
	set_process(true)
	queue_redraw()
	return n


## 整层清空（instant=false 时整批柔和淡出）。
func clear_lines(instant: bool = true) -> void:
	if instant or _lines.is_empty():
		_lines.clear()
		_probe = "lines=0"
		set_process(false)
		queue_redraw()
		return
	for line in _lines:
		var d: Dictionary = line
		d["fading"] = true
		d["fade_delay"] = 0.0
	set_process(true)
	queue_redraw()


func line_count() -> int:
	return _lines.size()


func probe_text() -> String:
	return "%s aim=%d drawn=%d" % [_probe, 1 if not _lines.is_empty() else 0, _drawn]


func _process(delta: float) -> void:
	_t += delta
	var fade := maxf(Juice.aim_fade_sec(), 0.01)
	var alive: Array[Dictionary] = []
	for line in _lines:
		var d: Dictionary = line
		if bool(d.get("fading", false)):
			var wait := float(d.get("fade_delay", 0.0))
			if wait > 0.0:
				d["fade_delay"] = wait - delta
			else:
				d["alpha"] = maxf(float(d.get("alpha", 1.0)) - delta / fade, 0.0)
		if float(d.get("alpha", 1.0)) > 0.001:
			alive.append(d)
	_lines = alive
	_probe = "lines=%d" % _lines.size()
	if _lines.is_empty():
		set_process(false)
	queue_redraw()


func _draw() -> void:
	var color: Color = Juice.aim_line_color()
	var av := Juice.av()
	_drawn = 0
	var totals := {}
	var ranks := {}
	for row in _lines:
		totals[row.to] = int(totals.get(row.to, 0)) + 1
	var dash := maxf(Juice.aim_line_dash_px(), 1.0)
	var gap := maxf(Juice.aim_line_gap_px(), 1.0)
	var flow_hz := Juice.aim_line_flow_hz()
	var arc := Juice.aim_line_arc_px()
	var glow := Juice.aim_line_glow_alpha()
	var phase := fmod(_t * flow_hz * (dash + gap), dash + gap)
	for line in _lines:
		var d: Dictionary = line
		var a := clampf(float(d.get("alpha", 1.0)), 0.0, 1.0)
		if a <= 0.001:
			continue
		var from: Vector2 = d.get("from", Vector2.ZERO)
		var to: Vector2 = d.get("to", Vector2.ZERO)
		var rank := int(ranks.get(to, 0))
		ranks[to] = rank + 1
		if d.fading:
			a *= 0.55
		var strength := clampf(log(1.0 + float(d.points)) / log(float(av.mass)), 0, 1)
		var width := Juice.aim_line_width() * (1.0 + float(av.aim_gain)*strength + float(av.aim_pulse)*sin(_t*TAU*flow_hz))
		var span := to - from
		if span.length() < 12.0:
			continue
		# 轻微上拱的二次贝塞尔：虚线要"软"，不能像一根钢尺。
		var spread := (rank - (int(totals[to]) - 1) * 0.5) / maxf(1.0, float(totals[to]) * 0.25)
		var mid := (from + to) * 0.5 + Vector2(0.0, -arc) + span.normalized().orthogonal() * arc * spread
		_drawn += 1
		var pts := PackedVector2Array()
		for i in 25:
			pts.append(_quad(from, mid, to, float(i) / 24.0))
		# ① 外发光（更宽更淡）
		_draw_dashed(pts, Color(.09,.07,.05,a*.55),width*2,dash,gap,phase)
		_draw_dashed(pts, Color(color.r, color.g, color.b, a * glow),
			width * 3.0, dash, gap, phase)
		# ② 主线（虚线流动）
		_draw_dashed(pts, Color(color.r, color.g, color.b, a), width, dash, gap, phase)
		# ③ 末端实线收束 + 亮斑：虚线可能刚好在"间隙"上收尾，看起来像没走到头像 ——
		# 所以最后 12% 的曲线固定画实线，并在终点压一颗高亮圆点，保证"精准指向头像中心"。
		var tail := PackedVector2Array()
		for i in range(22, pts.size()):
			tail.append(pts[i])
		if tail.size() >= 2:
			draw_polyline(tail, Color(color.r, color.g, color.b, a * 0.92), width * 1.15, true)
		draw_circle(to, width * 2.1, Color(color.r, color.g, color.b, a * 0.55))
		draw_circle(to, width * 0.9, Color(1.0, 0.97, 0.88, a * 0.9))


func _draw_dashed(pts: PackedVector2Array, color: Color, width: float,
		dash: float, gap: float, phase: float) -> void:
	var run := 0.0
	for i in range(1, pts.size()):
		var p0 := pts[i - 1]
		var p1 := pts[i]
		var seg := p0.distance_to(p1)
		if seg <= 0.001:
			continue
		var local := 0.0
		while local < seg:
			var at := run + local
			var pos_in := fposmod(at - phase, dash + gap)
			if pos_in < dash:
				var remain := dash - pos_in
				var step := minf(remain, seg - local)
				if step > 0.05:
					var k0 := local / seg
					var k1 := (local + step) / seg
					draw_line(p0.lerp(p1, k0), p0.lerp(p1, k1), color, width, true)
				local += maxf(step, 0.5)
			else:
				local += maxf(gap - (pos_in - dash), 0.5)
		run += seg


func _quad(a: Vector2, b: Vector2, c: Vector2, k: float) -> Vector2:
	var ik := 1.0 - k
	return a * ik * ik + b * 2.0 * ik * k + c * k * k
