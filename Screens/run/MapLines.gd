extends Control
## 职责：大地图的连线层（端点裁切 + 确定性微弧 + 4 级视觉权重 + 贴地墨影 + 左侧层号）。
## 属于：Screens/run
## 纪律：只读 MapScreen 给的节点中心 / 展示层级 / 样式字典；本脚本不写死任何宽色透明度。
##
## BATON_1（2026-12-06）重做连线，解决三件事：
##   ① **虚线穿进节点图标**：起终点沿连线方向各向内缩 `node_radius + end_padding`（默认 32px）；
##   ② **弧线乱扭**：旧版是 `curve=0.42×纵向距离` 的三次贝塞尔，层间一高就扭成 S 形。
##      现在改**确定性二次贝塞尔微弧**：最大偏移 `arc_max`（默认 10px），弯曲方向由
##      起终点 id 的哈希决定 —— 同一张图永远同一形状，不会每帧换样；
##   ③ **发飘**：每条线底下先垫一层偏移 (1.5,1.5)、`alpha×0.45` 的墨影，压进羊皮纸里。
##
## 四类边（参数全部来自 juice_config.json 的 map_visual）：
##   ① walked    —— 已经走过的路：暖金实线 3.0px / a 0.85（最粗，视线第一层）；
##   ② active    —— 通往「当前可选」节点：亮羊皮纸金虚线 2.6px / a 0.90；
##   ③ reachable —— 还没走到的未来路线：暖褐细虚线 1.8px / a 0.28；
##   ④ locked    —— 不可达死路：暖暗褐细虚线 1.5px / a 0.14（退到背景）。

var _nodes: Array = []
var _centers: Dictionary = {}
var _scroll_y := 0.0

var _style: Dictionary = {}
## 上一次 _draw 真正画出来的边数（探针用：证明"端点裁切没把整张图的连线抽空"）。
var _drawn_edges := 0


func set_graph(nodes: Array, centers: Dictionary, scroll_y: float, style: Dictionary) -> void:
	_nodes = nodes
	_centers = centers
	_scroll_y = scroll_y
	if not style.is_empty():
		_style = style
	queue_redraw()


func _offset(id: int) -> Vector2:
	if not _centers.has(id):
		return Vector2(-9999, -9999)
	var p: Vector2 = _centers[id]
	return p - Vector2(0.0, _scroll_y)


func _num(key: String, fallback: float) -> float:
	return float(_style.get(key, fallback))


func _col(key: String, alpha_key: String) -> Color:
	var c: Color = _style.get(key, Color(0.165, 0.106, 0.063, 1.0))
	c.a = clampf(_num(alpha_key, 0.9), 0.0, 1.0)
	return c


func _draw() -> void:
	if _centers.is_empty():
		return
	_drawn_edges = 0
	var font := ThemeDB.fallback_font
	var layer_y: Dictionary = {}
	var dash := maxf(_num("dash_length", 10.0), 1.0)
	var gap := maxf(_num("dash_gap", 8.0), 1.0)
	var shadow := _col("shadow_color", "shadow_alpha_mul")
	var shadow_mul := _num("shadow_alpha_mul", 0.45)
	var shadow_off := Vector2(_num("shadow_dx", 1.5), _num("shadow_dy", 1.5))
	var walked_solid := bool(_style.get("walked_solid", true))

	# 先画废线，再画未来线，最后活跃 / 已走 —— 越重要越靠上层。
	for pass_kind in ["locked", "reachable", "active", "walked"]:
		for raw in _nodes:
			var from: Dictionary = raw
			var from_id := int(from.get("id", -1))
			if not _centers.has(from_id):
				continue
			var a := _offset(from_id)
			var from_disp := String(from.get("display", from.get("state", "")))
			layer_y[int(from.get("layer", 1))] = a.y
			for next_raw in from.get("next", []):
				var to_id := int(next_raw)
				if not _centers.has(to_id):
					continue
				var to := _node_row(to_id)
				var to_disp := String(to.get("display", to.get("state", "")))
				var kind := _edge_kind(from_disp, to_disp)
				if kind != String(pass_kind):
					continue
				var b := _offset(to_id)
				var pts := _edge_points(a, b, from, to, from_id, to_id)
				if pts.size() < 2:
					continue
				var col: Color
				var width: float
				var solid := false
				match kind:
					"walked":
						col = _col("walked_color", "walked_alpha")
						width = _num("walked_width", 3.0)
						solid = walked_solid
					"active":
						col = _col("active_color", "active_alpha")
						width = _num("active_width", 2.6)
					"reachable":
						col = _col("reachable_color", "reachable_alpha")
						width = _num("reachable_width", 1.8)
					_:
						col = _col("locked_color", "locked_alpha")
						width = _num("locked_width", 1.5)
				# ① 贴地墨影：同一路径整体偏移 (1.5,1.5)，透明度只有主线的 45%
				var shadow_col := shadow
				shadow_col.a = clampf(col.a * shadow_mul, 0.0, 1.0)
				_draw_path(_shift(pts, shadow_off), shadow_col, width, dash, gap, solid)
				# ② 主线
				_draw_path(pts, col, width, dash, gap, solid)
				_drawn_edges += 1

	# 左侧层号（纯数字，不进 ui.csv）
	var lc: Color = _style.get("layer_color", Color(0.54, 0.42, 0.27, 1.0))
	lc.a = _num("layer_alpha", 0.72)
	for layer in layer_y.keys():
		var y := float(layer_y[layer])
		draw_string(font, Vector2(8.0, y + 7.0), str(int(layer)),
			HORIZONTAL_ALIGNMENT_LEFT, 26.0, 14, lc)


## 一条边属于哪一类：已走 > 活跃（通向当前 / 当前可选）> 未来可达 > 废线。
func _edge_kind(from_disp: String, to_disp: String) -> String:
	if to_disp == "current":
		return "walked" if from_disp == "completed" else "active"
	if from_disp == "current":
		return "active" if to_disp == "available" or to_disp == "reachable" else "locked"
	if from_disp == "completed" and (to_disp == "completed" or to_disp == "available"):
		return "walked"
	if to_disp == "available":
		return "active"
	if to_disp == "reachable" and (from_disp == "available" or from_disp == "reachable"):
		return "reachable"
	if from_disp == "available" and to_disp == "locked":
		return "reachable"
	return "locked"


func _node_row(id: int) -> Dictionary:
	for raw in _nodes:
		var row: Dictionary = raw
		if int(row.get("id", -1)) == id:
			return row
	return {}


func _radius_of(row: Dictionary) -> float:
	# 注意：`node_size` 是**节点方框**边长（68），真正画出来的圆盘只有它的 ~0.62。
	# 裁切必须按圆盘半径算，否则每端多裁 12px，短线会被整条吃掉（屏幕上只剩几粒悬空短划）。
	# 比例收在 juice_config 的 `path_node_inset`，跟底托/描边一起可调。
	var boss := String(row.get("type", "")) == "boss"
	var box := _num("node_boss_size", 100.0) if boss else _num("node_size", 68.0)
	return box * _num("node_inset", 0.32)


## 端点裁切 + 微弧：返回从 a 内侧到 b 内侧的一段二次贝塞尔采样点。
## 长度不够（两个节点几乎贴在一起）时返回空数组 —— 宁可不画，也不画一根穿过图标的短线。
func _edge_points(a: Vector2, b: Vector2, from_row: Dictionary, to_row: Dictionary,
		from_id: int, to_id: int) -> Array[Vector2]:
	var empty: Array[Vector2] = []
	var d := b - a
	var len := d.length()
	if len <= 1.0:
		return empty
	var dir := d / len
	var pad := maxf(_num("end_padding", 32.0), 0.0)
	# 端点裁切的**自适应上限**：9 层塞进一块矮画布时层间距只有 40~120px，
	# 死按 radius+pad 裁会把短线整条吃掉 —— 屏幕上只剩几粒悬空的短划。
	# 这里保证每端最多吃掉一半再留 6px：长线仍是"留白 32px"，短线退化成贴边的一小段。
	var max_each := len * 0.5 - 6.0
	var t0: float = minf(_radius_of(from_row) + pad, max_each)
	var t1: float = minf(_radius_of(to_row) + pad, max_each)
	if len - t0 - t1 < 8.0:
		return empty
	var p0 := a + dir * t0
	var p1 := b - dir * t1
	var span := p1 - p0
	var span_len := span.length()
	if span_len <= 0.5:
		return empty

	# 微弧：偏移量随长度线性增长但**封顶 arc_max**（默认 10px），永远只是"一点点弯"。
	var arc_max := maxf(_num("arc_max", 10.0), 0.0)
	var amp: float = minf(arc_max, span_len * 0.03)
	var ctrl := (p0 + p1) * 0.5
	if amp > 0.01:
		# 方向由起终点 id 哈希决定：确定性、成对稳定（A→B 与 B→A 取同一侧）
		var key := (mini(from_id, to_id) * 73856093) ^ (maxi(from_id, to_id) * 19349663)
		var side := 1.0 if (absi(key) % 2) == 0 else -1.0
		var nrm := Vector2(-span.y, span.x) / span_len
		# 二次贝塞尔 t=0.5 的偏移 = 控制点偏移的一半，所以控制点要放 2×amp
		ctrl += nrm * (amp * 2.0 * side)

	var count := clampi(int(span_len / 6.0) + 6, 8, 28)
	var pts: Array[Vector2] = []
	for i in range(count + 1):
		var t := float(i) / float(count)
		var u := 1.0 - t
		pts.append(p0 * (u * u) + ctrl * (2.0 * u * t) + p1 * (t * t))
	return pts


func _shift(pts: Array[Vector2], off: Vector2) -> Array[Vector2]:
	var out: Array[Vector2] = []
	for p in pts:
		out.append(p + off)
	return out


## 统一出口：实线走 draw_polyline，虚线按弧长切段（相位跨采样点连续，不会一节一节错位）。
func _draw_path(pts: Array[Vector2], color: Color, width: float, dash: float,
		gap: float, solid: bool) -> void:
	if solid:
		draw_polyline(PackedVector2Array(pts), color, width, true)
		return
	var period := maxf(dash + gap, 0.5)
	var travelled := 0.0
	for i in range(1, pts.size()):
		var p0: Vector2 = pts[i - 1]
		var p1: Vector2 = pts[i]
		var seg := p0.distance_to(p1)
		if seg <= 0.001:
			continue
		var start := 0.0
		while start < seg - 0.001:
			var phase := fmod(travelled, period)
			var remain := (dash - phase) if phase < dash else (period - phase)
			remain = maxf(remain, 0.05)
			var take := minf(seg - start, remain)
			if phase < dash:
				var q0 := p0.lerp(p1, start / seg)
				var q1 := p0.lerp(p1, (start + take) / seg)
				draw_line(q0, q1, color, width, true)
			start += take
			travelled += take


func probe_text() -> String:
	return "edges=%d scroll=%.1f %s" % [_edge_count(), _scroll_y, style_probe()]


## 自检用：把**真实生效**的虚线宽色 / 端点留白 / 弧度读出来（改 juice_config 会立刻反映到这里）。
func style_probe() -> String:
	return ("active_w=%.2f active_a=%.2f reach_w=%.2f reach_a=%.2f " +
		"walked_w=%.2f walked_a=%.2f walked_solid=%d " +
		"locked_w=%.2f locked_a=%.2f pad=%.1f arc=%.1f shadow=%.2f drawn=%d edges=%d") % [
		_num("active_width", 0.0), _num("active_alpha", 0.0),
		_num("reachable_width", 0.0), _num("reachable_alpha", 0.0),
		_num("walked_width", 0.0), _num("walked_alpha", 0.0),
		1 if bool(_style.get("walked_solid", true)) else 0,
		_num("locked_width", 0.0), _num("locked_alpha", 0.0),
		_num("end_padding", 0.0), _num("arc_max", 0.0), _num("shadow_alpha_mul", 0.0),
		_drawn_edges, _edge_count()]


func _edge_count() -> int:
	var n := 0
	for raw in _nodes:
		n += int((raw as Dictionary).get("next", []).size())
	return n
