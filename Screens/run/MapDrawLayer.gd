extends Control
## 职责：路线图画笔的纯表现层（把 run 级折线数据画成 StS2 风格联盟蓝笔迹）。
## 属于：Screens/run —— 只画，不存规则；数据来自 MapDrawState。
##
## 本节点直接挂在 MapClip 里，size.y = 长画布高度，position.y = -scroll，
## 因此笔画与地图节点 / 虚线永远 1:1 同步滚动，不需要第二套坐标。
##
## 三层内容（同一份坐标空间，先画旧笔画 → 再画正在拖的预览 → 最后画橡皮圈）：
##   · 已提交笔画：来自 MapDrawState（本局跨战斗 / 商店 / 营火都还在）
##   · 预览笔画：鼠标还没松手时的当前折线（松手才提交，避免半截笔画入库）
##   · 橡皮圈：半径真值来自 juice_config.map_draw.eraser_radius

var _state: RefCounted = null
var _style: Dictionary = {}
var _preview: PackedVector2Array = PackedVector2Array()
var _eraser_pos := Vector2.INF
var _eraser_radius := 0.0


func setup(state: RefCounted) -> void:
	_state = state
	queue_redraw()


func refresh(style: Dictionary) -> void:
	_style = style
	queue_redraw()


## 正在拖的折线（内容坐标）。松手提交后由 clear_overlay() 清掉。
func set_preview(points: PackedVector2Array) -> void:
	_preview = points
	queue_redraw()


## 橡皮擦光圈：跟着鼠标画一圈，让玩家看清"会擦到多远"。
func set_eraser(pos: Vector2, radius: float) -> void:
	_eraser_pos = pos
	_eraser_radius = maxf(radius, 0.0)
	queue_redraw()


func clear_overlay() -> void:
	_preview = PackedVector2Array()
	_eraser_pos = Vector2.INF
	_eraser_radius = 0.0
	queue_redraw()


func _draw() -> void:
	if _state == null:
		return
	var color: Color = _style.get("pen_color", Color("#4DA6FF"))
	var width := maxf(float(_style.get("pen_width", 5.0)), 0.5)
	for raw in (_state.call("get_strokes") as Array):
		var stroke: Dictionary = raw
		var pts: PackedVector2Array = stroke.get("points", PackedVector2Array())
		_draw_stroke(pts, stroke.get("color", color), float(stroke.get("width", width)))
	if _preview.size() >= 2:
		_draw_stroke(_preview, color, width)
	if _eraser_pos != Vector2.INF and _eraser_radius > 0.0:
		draw_arc(_eraser_pos, _eraser_radius, 0.0, TAU, 48,
			Color(0.851, 0.71, 0.361, 0.62), 2.0, true)


## 一条折线 = 柔边底 + 主线 + 圆头圆角，折点不会出现尖锐锯齿。
func _draw_stroke(pts: PackedVector2Array, color: Color, width: float) -> void:
	if pts.size() < 2:
		return
	var w := maxf(width, 0.5)
	var edge_alpha := clampf(float(_style.get("pen_edge_alpha", 0.30)), 0.0, 1.0)
	var edge_add := maxf(float(_style.get("pen_edge_width_add", 5.0)), 0.0)
	if edge_alpha > 0.0 and edge_add > 0.0:
		var soft := Color(color.r, color.g, color.b, color.a * edge_alpha)
		draw_polyline(pts, soft, w + edge_add, true)
		draw_circle(pts[0], (w + edge_add) * 0.5, soft)
		draw_circle(pts[pts.size() - 1], (w + edge_add) * 0.5, soft)
	draw_polyline(pts, color, w, true)
	draw_circle(pts[0], w * 0.5, color)
	draw_circle(pts[pts.size() - 1], w * 0.5, color)
	for i in range(1, pts.size() - 1):
		draw_circle(pts[i], w * 0.5, color)


func probe_text() -> String:
	if _state == null:
		return "strokes=0 points=0 color=%s width=%.1f" % [color_text(), pen_width()]
	return "%s color=%s width=%.1f" % [
		String(_state.call("probe_text")), color_text(), pen_width()]


func color_text() -> String:
	var c: Color = _style.get("pen_color", Color("#4DA6FF"))
	return "#%02X%02X%02X" % [int(c.r * 255.0), int(c.g * 255.0), int(c.b * 255.0)]


func pen_width() -> float:
	return maxf(float(_style.get("pen_width", 5.0)), 0.0)
