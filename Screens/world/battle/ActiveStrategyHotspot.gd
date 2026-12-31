extends Button
## 职责：BATON_09A D5 主动策略可点击热点（青色准星形状 + 颜色双通道）。
## 出现条件：选中一个有剩余行动的建筑，且本格是 Model GetValidActiveTargets 给出的合法主动目标。
## 重叠语义：与移动/交换/合并重叠时画外圈双环（overlap 标记），点击准星执行主动策略；
## 拖动建筑或点格子主体仍执行移动/交换/合并，全程无模态弹窗。

var tile_index := 0
var from_tile := 0
var overlap := false

const CYAN := Color(0.24, 0.96, 0.90, 1.0)
const CYAN_BRIGHT := Color(0.78, 1.0, 0.97, 1.0)


func _ready() -> void:
	text = ""
	flat = true
	focus_mode = Control.FOCUS_NONE
	custom_minimum_size = Vector2(44, 44)
	size = Vector2(44, 44)
	mouse_filter = Control.MOUSE_FILTER_STOP


func setup_marker(p_from_tile: int, p_tile: int, p_overlap: bool, tip: String) -> void:
	from_tile = p_from_tile
	tile_index = p_tile
	overlap = p_overlap
	tooltip_text = tip
	queue_redraw()


func _draw() -> void:
	var c := Vector2(size.x * 0.5, size.y * 0.5)
	# 半透明深色圆底 + 青色准星外环（准星形状本身也能读出来，不靠颜色单通道）
	draw_circle(c, 17.5, Color(0.03, 0.16, 0.18, 0.90))
	draw_arc(c, 17.5, 0.0, TAU, 36, CYAN, 2.5, true)
	# 四段准星臂（中央留 4px 缺口 = 标准 crosshair 形状）
	var thick := 3.0
	var inner := 4.5
	var outer := 13.5
	draw_line(c + Vector2(0, -inner), c + Vector2(0, -outer), CYAN_BRIGHT, thick)
	draw_line(c + Vector2(0, inner), c + Vector2(0, outer), CYAN_BRIGHT, thick)
	draw_line(c + Vector2(-inner, 0), c + Vector2(-outer, 0), CYAN_BRIGHT, thick)
	draw_line(c + Vector2(inner, 0), c + Vector2(outer, 0), CYAN_BRIGHT, thick)
	draw_circle(c, 2.2, CYAN_BRIGHT)
	# 重叠格额外画四角菱形外刻度（形状提示“这里同时有移动/交换/合并”）
	if overlap:
		for a in [0.0, PI * 0.5, PI, PI * 1.5]:
			var p0 := c + Vector2(cos(a - 0.18), sin(a - 0.18)) * 20.5
			var p1 := c + Vector2(cos(a), sin(a)) * 23.0
			var p2 := c + Vector2(cos(a + 0.18), sin(a + 0.18)) * 20.5
			draw_colored_polygon(PackedVector2Array([p0, p1, p2]), Color(1.0, 0.84, 0.30, 0.98))


func hotspot_probe() -> String:
	return "tile=%d from=%d overlap=%d vis=%d cyan_cross=1" % [
		tile_index, from_tile, 1 if overlap else 0, 1 if is_visible_in_tree() else 0]
