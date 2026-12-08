extends RefCounted
## 职责：本局路线图的画笔笔画（run-scoped UI 状态）。
## 属于：Screens/run（表现层）—— 绝不写进 Model/，绝不参与战斗/地图规则。
##
## 纪律：
##   · 只存折线点集 + 颜色 + 线宽；层号、可达性、节点状态仍只认 Model 的 RunState。
##   · 实例由 RunRoot 持有，战斗 / 商店 / 营火 / 地图重开都不销毁；只有 New Run 才 clear()。
##   · eraser 按「与橡皮轨迹相交的段」删除，长拖会由 MapScreen 细分成多段调用。

var strokes: Array = []
var revision := 0


func clear() -> void:
	strokes.clear()
	revision += 1


func is_empty() -> bool:
	return strokes.is_empty()


func add_stroke(points: PackedVector2Array, color: Color, width: float) -> bool:
	if points.size() < 2:
		return false
	strokes.append({
		"points": points,
		"color": color,
		"width": width,
	})
	revision += 1
	return true


func point_count() -> int:
	var n := 0
	for raw in strokes:
		n += int((raw as Dictionary).get("points", PackedVector2Array()).size())
	return n


func stroke_count() -> int:
	return strokes.size()


## 表现层只读入口：一次拿到当前全部笔画（MapDrawLayer 每帧 _draw 用）。
## 为什么不直接读 `strokes` 变量：图层拿到的是 RefCounted，属性访问要过 get()；
## 用方法名能保证"改字段名时只有一个入口要改"。
func get_strokes() -> Array:
	return strokes


func probe_text() -> String:
	return "strokes=%d points=%d rev=%d" % [stroke_count(), point_count(), revision]


## 擦掉与线段 a→b 距离 <= radius 的笔画段；返回被删掉的点数。
func erase_segment(a: Vector2, b: Vector2, radius: float) -> int:
	var removed := 0
	var kept: Array = []
	for raw in strokes:
		var stroke: Dictionary = raw
		var pts: PackedVector2Array = stroke.get("points", PackedVector2Array())
		var run: PackedVector2Array = PackedVector2Array()
		for i in range(pts.size()):
			var p: Vector2 = pts[i]
			var hit := _point_segment_distance(p, a, b) <= radius
			if not hit and i > 0:
				hit = _segments_intersect(pts[i - 1], p, a, b)
			if hit:
				removed += 1
				if not run.is_empty():
					kept.append(_rebuild_stroke(stroke, run))
					run = PackedVector2Array()
				continue
			run.append(p)
		if not run.is_empty():
			kept.append(_rebuild_stroke(stroke, run))
	strokes = kept
	if removed > 0:
		revision += 1
	return removed


func _rebuild_stroke(template: Dictionary, points: PackedVector2Array) -> Dictionary:
	return {
		"points": points,
		"color": template.get("color", Color("#4DA6FF")),
		"width": template.get("width", 5.0),
	}


static func _point_segment_distance(p: Vector2, a: Vector2, b: Vector2) -> float:
	var ab := b - a
	var len2 := ab.length_squared()
	if len2 <= 0.0001:
		return p.distance_to(a)
	var t := clampf((p - a).dot(ab) / len2, 0.0, 1.0)
	return p.distance_to(a + ab * t)


static func _segments_intersect(a: Vector2, b: Vector2, c: Vector2, d: Vector2) -> bool:
	var r := b - a
	var s := d - c
	var denom := r.x * s.y - r.y * s.x
	if absf(denom) <= 0.00001:
		return false
	var qmp := c - a
	var t := (qmp.x * s.y - qmp.y * s.x) / denom
	var u := (qmp.x * r.y - qmp.y * r.x) / denom
	return t >= 0.0 and t <= 1.0 and u >= 0.0 and u <= 1.0
