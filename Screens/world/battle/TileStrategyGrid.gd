extends Control
## 职责：BATON_09A D5 地块策略 4×2 极简图标墙（单格实例，最多 4 列 × 2 行 = 8 槽）。
## 纪律：
##   · 数据全部来自 Model 的 TileStrategyViews（经 CampaignAllTileStrategies / CampaignTileInfo 传入），本节点不重算规则；
##   · 最多 4 列 2 行：≤8 个时按序铺满槽位；>8 个时第 8 槽（右下）折叠为 `+N`（前 7 槽画图标，N = total - 7，一个不丢）；
##   · 空格持有地块策略时照常显示；所有控件 mouse_filter = IGNORE，绝不抢棋盘拖拽/点击；
##   · 图标上附带剩余次数/轮数角标与「首次征募就绪」小圆点（D3 就绪指示）。

const COLS := 4
const MAX_ROWS := 2
const MAX_SLOTS := 8
const OVERFLOW_SLOT_INDEX := 7
const CELL_PX := 22.0
const ICON_PX := 17.0
const GAP_PX := 2.0

var tile_index := 0
var is_empty_tile := false
var total_count := 0
var shown_icons := 0
var overflow_text := ""

var _views: Array = []
var _textures: Array = []
var _bg_alpha := 0.78


static func grid_width_px() -> float:
	return COLS * CELL_PX + (COLS - 1) * GAP_PX


static func grid_height_px() -> float:
	return MAX_ROWS * CELL_PX + (MAX_ROWS - 1) * GAP_PX


## 图标槽位数（>8 时第 8 槽给 +N，所以图标槽只有 7 个）。
static func icon_slots_for(total: int) -> int:
	if total <= 0:
		return 0
	if total > MAX_SLOTS:
		return MAX_SLOTS - 1
	return mini(total, MAX_SLOTS)


static func overflow_text_for(total: int) -> String:
	if total <= MAX_SLOTS:
		return ""
	return "+%d" % (total - (MAX_SLOTS - 1))


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	custom_minimum_size = Vector2(grid_width_px(), grid_height_px())
	size = custom_minimum_size


func set_items(p_tile: int, p_empty: bool, views: Array, textures: Array) -> void:
	tile_index = p_tile
	is_empty_tile = p_empty
	_views = views.duplicate()
	_textures = textures.duplicate()
	total_count = _views.size()
	shown_icons = icon_slots_for(total_count)
	overflow_text = overflow_text_for(total_count)
	custom_minimum_size = Vector2(grid_width_px(), grid_height_px())
	size = custom_minimum_size
	queue_redraw()


func _draw() -> void:
	if total_count <= 0:
		return
	var f := ThemeDB.fallback_font
	var font_sz := 13
	var small_sz := 10
	# 底衬（只占实际用到的行数，保持极简）
	var used_rows := 2 if total_count > COLS else 1
	var bg_h := used_rows * CELL_PX + (used_rows - 1) * GAP_PX
	var bg_rect := Rect2(Vector2(-3, -3), Vector2(grid_width_px() + 6, bg_h + 6))
	draw_rect(bg_rect, Color(0.05, 0.07, 0.10, _bg_alpha), true)
	draw_rect(bg_rect, Color(0.78, 0.70, 0.42, 0.55), false, 1.0)

	for slot in range(MAX_SLOTS):
		var col := slot % COLS
		var row := int(slot / COLS)
		var pos := Vector2(col * (CELL_PX + GAP_PX), row * (CELL_PX + GAP_PX))
		var r := Rect2(pos, Vector2(CELL_PX, CELL_PX))

		# 第 8 槽折叠 +N
		if total_count > MAX_SLOTS and slot == OVERFLOW_SLOT_INDEX:
			draw_rect(r, Color(0.10, 0.30, 0.34, 0.96), true)
			draw_rect(r, Color(0.30, 0.95, 0.90, 0.95), false, 1.5)
			if f != null:
				var tw := f.get_string_size(overflow_text, HORIZONTAL_ALIGNMENT_LEFT, -1, small_sz + 1).x
				draw_string(f, pos + Vector2(maxf((CELL_PX - tw) * 0.5, 1.0), CELL_PX * 0.5 + 5.0),
					overflow_text, HORIZONTAL_ALIGNMENT_LEFT, -1, small_sz + 1, Color(0.82, 1.0, 0.96))
			continue

		if slot >= shown_icons:
			continue

		var v: Dictionary = _views[slot]
		var kind := String(v.get("kind", ""))
		var is_active := bool(v.get("is_active", false))
		# 形状 + 颜色双通道区分：地块绑定画双线/外角标，主动策略画青色实心框，被动建筑画金色细框
		draw_rect(r, Color(0.12, 0.15, 0.21, 0.96), true)
		var border := Color(0.92, 0.76, 0.34, 0.92)
		if is_active:
			border = Color(0.34, 0.88, 0.90, 0.95)
		draw_rect(r, border, false, 1.2)
		if kind == "tile_bound":
			# 地块绑定来源额外画内角短线（不依赖颜色也能分辨来源）
			draw_line(pos + Vector2(2, CELL_PX - 3), pos + Vector2(7, CELL_PX - 3), border, 1.2)
			draw_line(pos + Vector2(2, CELL_PX - 3), pos + Vector2(2, CELL_PX - 8), border, 1.2)

		# 图标贴图（缺贴图时画策略符号菱形兜底）
		var tex: Texture2D = null
		if slot < _textures.size() and _textures[slot] is Texture2D:
			tex = _textures[slot] as Texture2D
		var icon_off := (CELL_PX - ICON_PX) * 0.5 - 0.5
		if tex != null:
			draw_texture_rect(tex, Rect2(pos + Vector2(icon_off, icon_off - 1.0), Vector2(ICON_PX, ICON_PX)), false)
		else:
			var c := pos + Vector2(CELL_PX * 0.5, CELL_PX * 0.42)
			var rr := 4.5
			draw_colored_polygon(PackedVector2Array([
				c + Vector2(0, -rr), c + Vector2(rr, 0), c + Vector2(0, rr), c + Vector2(-rr, 0),
			]), border)

		# 右下/左下角标：剩余次数优先（uses），其次剩余轮数（turns）
		if f != null:
			if bool(v.get("has_uses", false)):
				var utxt := str(int(v.get("uses_remaining", 0)))
				var uw := f.get_string_size(utxt, HORIZONTAL_ALIGNMENT_LEFT, -1, small_sz).x
				draw_string(f, Vector2(pos.x + CELL_PX - uw - 1.0, pos.y + CELL_PX - 2.0), utxt,
					HORIZONTAL_ALIGNMENT_LEFT, -1, small_sz, Color(1.0, 0.88, 0.42))
			elif bool(v.get("has_turns", false)):
				var ttxt := str(int(v.get("turns_remaining", 0)))
				draw_string(f, pos + Vector2(3.0, CELL_PX - 2.0), ttxt,
					HORIZONTAL_ALIGNMENT_LEFT, -1, small_sz, Color(0.62, 0.90, 1.0))

		# D3 首次征募被动就绪小圆点（就绪 = 暖金实心圆；未就绪不画）
		if bool(v.get("first_per_round", false)) and bool(v.get("ready", false)):
			draw_circle(pos + Vector2(CELL_PX - 3.0, 3.5), 2.8, Color(1.0, 0.86, 0.28, 1.0))


## 运行时探针（ASCII，自检与截图配方读真实绘制计数）。
func probe() -> String:
	return "tile=%d empty=%d total=%d cols=%d max_rows=%d slots=%d icons=%d overflow=%d overflow_text=%s slot8=%s vis=%d" % [
		tile_index, 1 if is_empty_tile else 0, total_count, COLS, MAX_ROWS, MAX_SLOTS,
		shown_icons, 1 if overflow_text != "" else 0,
		overflow_text if overflow_text != "" else "none",
		overflow_text if overflow_text != "" else "icon",
		1 if is_visible_in_tree() and total_count > 0 else 0,
	]
