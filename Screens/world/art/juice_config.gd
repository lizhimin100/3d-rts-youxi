extends RefCounted
## 职责：表现层调参（`Content/data/juice_config.json`）的**唯一读取口**。
## 属于：Screens/world/art（表现层）
##
## 为什么单独一个文件：
##   · 防御塔体型（visual_scale）与血条高度是"制作人周末要实时微调"的观感参数，
##     不许写死在 单兵层.gd / 单位血条.gd 里；
##   · 只读表现参数，不碰任何规则数值（塔血/攻/甲/射程在 units.json）。
##
## 纪律：文件缺失 / 字段缺失 / 类型不对 → 一律回落到本文件的默认值，绝不 push_error 刷屏。

const PATH := "res://Content/data/juice_config.json"
const JsonFile := preload("res://Engine/util/json_file.gd")

## 0.62 = 在 units.json 的 model_scale 基础上再缩到 62%（塔底座明显小于一格，和士兵比例协调）
## 2026-12-04 BATON_3：回调到 1.08 —— GLB 原始高 17.34 m × model_scale 0.18 × 1.08 ≈ **3.37 m**，
## 底座宽 7.16 × 0.18 × 1.08 ≈ 1.39 m：明显高于 1.7 m 步兵、又不至于在 tower_file_pitch=156
## （2.34 m）下与邻塔穿模。血条锚点 = 3.60 m（塔顶 3.37 + 0.23），稳定浮在塔顶正上方。
const DEFAULT_TOWER_SCALE := 1.08
const DEFAULT_TOWER_HPBAR_Y := 3.60
const DEFAULT_TOWER_HPBAR_W := 48.0
const DEFAULT_TOWER_HPBAR_H := 7.0

static var _cache: Dictionary = {}


static func config() -> Dictionary:
	if not _cache.is_empty():
		return _cache
	_cache = JsonFile.read_dict(PATH, {})
	return _cache


## 让编辑器改完文件后能立刻重读（截图/自检探针用；运行时不调）。
static func reload() -> void:
	_cache = {}


static func _tower() -> Dictionary:
	var t: Variant = config().get("tower", {})
	return t if t is Dictionary else {}


## 防御塔 3D 体型的额外缩放倍率（乘在 units.json 的 model_scale 上）。
static func tower_visual_scale() -> float:
	return clampf(float(_tower().get("visual_scale", DEFAULT_TOWER_SCALE)), 0.2, 1.5)


## 塔血条的世界高度（米，血条锚点的 Y）。
static func tower_hpbar_height() -> float:
	return clampf(float(_tower().get("hpbar_height_offset", DEFAULT_TOWER_HPBAR_Y)), 0.5, 12.0)


## 塔血条的像素宽度 / 高度（屏幕层）。
static func tower_hpbar_width() -> float:
	return clampf(float(_tower().get("hpbar_width", DEFAULT_TOWER_HPBAR_W)), 16.0, 160.0)


static func tower_hpbar_height_px() -> float:
	return clampf(float(_tower().get("hpbar_height_px", DEFAULT_TOWER_HPBAR_H)), 2.0, 24.0)


# ===========================================================================
# 牌堆检视弹窗（DeckPileViewer）—— 淡入/淡出、遮罩浓度、悬停放大、空堆抖动、网格列数
# ===========================================================================
const DEFAULT_VIEWER_FADE_IN := 0.14
const DEFAULT_VIEWER_FADE_OUT := 0.12
const DEFAULT_VIEWER_DIM := 0.72
const DEFAULT_VIEWER_OPEN_SCALE := 0.96
const DEFAULT_VIEWER_CARD_HOVER_SCALE := 1.08
const DEFAULT_VIEWER_CARD_HOVER_TIME := 0.10
const DEFAULT_VIEWER_EMPTY_SHAKE_PX := 8.0
const DEFAULT_VIEWER_EMPTY_SHAKE_TIME := 0.22
const DEFAULT_VIEWER_COLUMNS_BIG := 5
const DEFAULT_VIEWER_COLUMNS_SMALL := 4
## 矮屏阈值：窗口物理高度低于它就用 columns_720。
const SMALL_SCREEN_HEIGHT := 960.0


static func _section(key: String) -> Dictionary:
	var v: Variant = config().get(key, {})
	return v if v is Dictionary else {}


static func _num(section: String, field: String, fallback: float, lo: float, hi: float) -> float:
	return clampf(float(_section(section).get(field, fallback)), lo, hi)


static func viewer_fade_in() -> float:
	return _num("pile_viewer", "fade_in", DEFAULT_VIEWER_FADE_IN, 0.0, 1.0)


static func viewer_fade_out() -> float:
	return _num("pile_viewer", "fade_out", DEFAULT_VIEWER_FADE_OUT, 0.0, 1.0)


static func viewer_dim_alpha() -> float:
	return _num("pile_viewer", "dim_alpha", DEFAULT_VIEWER_DIM, 0.0, 0.98)


static func viewer_open_scale() -> float:
	return _num("pile_viewer", "open_scale", DEFAULT_VIEWER_OPEN_SCALE, 0.5, 1.0)


static func viewer_card_hover_scale() -> float:
	return _num("pile_viewer", "card_hover_scale", DEFAULT_VIEWER_CARD_HOVER_SCALE, 1.0, 1.6)


static func viewer_card_hover_time() -> float:
	return _num("pile_viewer", "card_hover_time", DEFAULT_VIEWER_CARD_HOVER_TIME, 0.0, 0.6)


static func viewer_empty_shake_px() -> float:
	return _num("pile_viewer", "empty_shake_px", DEFAULT_VIEWER_EMPTY_SHAKE_PX, 0.0, 40.0)


static func viewer_empty_shake_time() -> float:
	return _num("pile_viewer", "empty_shake_time", DEFAULT_VIEWER_EMPTY_SHAKE_TIME, 0.0, 1.0)


## 网格列数：矮屏（窗口物理高度 < 960）用 columns_720，否则用 columns_1080。
static func viewer_columns(window_height: float) -> int:
	var small := window_height > 0.0 and window_height < SMALL_SCREEN_HEIGHT
	var key := "columns_720" if small else "columns_1080"
	var fallback := float(DEFAULT_VIEWER_COLUMNS_SMALL if small else DEFAULT_VIEWER_COLUMNS_BIG)
	return clampi(int(_num("pile_viewer", key, fallback, 1.0, 12.0)), 1, 12)


# ===========================================================================
# HUD 按钮 / 牌堆图标 / 卡牌手感
# ===========================================================================
static func button_hover_scale() -> float:
	return _num("hud_button", "hover_scale", 1.035, 1.0, 1.3)


static func button_press_scale() -> float:
	return _num("hud_button", "press_scale", 0.975, 0.7, 1.0)


static func button_hover_time() -> float:
	return _num("hud_button", "hover_time", 0.10, 0.0, 0.6)


static func button_press_time() -> float:
	return _num("hud_button", "press_time", 0.06, 0.0, 0.6)


static func button_release_time() -> float:
	return _num("hud_button", "release_time", 0.12, 0.0, 0.6)


static func pile_hover_scale() -> float:
	return _num("pile_button", "hover_scale", 1.10, 1.0, 1.4)


static func pile_hover_time() -> float:
	return _num("pile_button", "hover_time", 0.10, 0.0, 0.6)


## 牌堆图标悬停时的提亮色（暖白 × gain；gain>1 = 提亮而不是换色）。
static func pile_hover_tint() -> Color:
	var hex := String(_section("pile_button").get("hover_tint", "#FFF7E0"))
	var gain := _num("pile_button", "hover_gain", 1.2, 1.0, 2.0)
	var c := Color(hex) if hex.begins_with("#") else Color(1.0, 0.969, 0.878, 1.0)
	return Color(c.r * gain, c.g * gain, c.b * gain, 1.0)


static func card_hover_scale() -> float:
	return _num("card", "hover_scale", 1.12, 1.0, 1.5)


static func card_hover_lift() -> float:
	return _num("card", "hover_lift", 26.0, 0.0, 120.0)


static func card_neighbor_push() -> float:
	return _num("card", "neighbor_push", 12.0, 0.0, 80.0)


static func card_relayout_time() -> float:
	return _num("card", "relayout_time", 0.14, 0.0, 1.0)


static func card_draw_stagger() -> float:
	return _num("card", "draw_stagger", 0.06, 0.0, 0.5)


static func card_draw_duration() -> float:
	return _num("card", "draw_duration", 0.24, 0.05, 1.0)


static func card_discard_stagger() -> float:
	return _num("card", "discard_stagger", 0.045, 0.0, 0.5)


static func card_discard_duration() -> float:
	return _num("card", "discard_duration", 0.22, 0.05, 1.0)


static func card_shuffle_count() -> int:
	return clampi(int(_num("card", "shuffle_count", 4.0, 1.0, 8.0)), 1, 8)


static func card_shuffle_duration() -> float:
	return _num("card", "shuffle_duration", 0.3, 0.05, 1.0)


static func card_shuffle_stagger() -> float:
	return _num("card", "shuffle_stagger", 0.045, 0.0, 0.5)


## 矮屏字号补偿：窗口物理高度 < small_screen_height 时放大（1600×720 下卡面不糊）。
static func card_font_boost(window_height: float) -> float:
	var threshold := _num("card", "small_screen_height", SMALL_SCREEN_HEIGHT, 240.0, 4320.0)
	if window_height <= 0.0 or window_height >= threshold:
		return 1.0
	return _num("card", "small_screen_font_boost", 1.0, 1.0, 2.0)


## 卡面描述里关键数字 / 建筑名的高亮色（bbcode 用）。
static func card_highlight_color() -> String:
	var v := String(_section("card").get("highlight_color", "#F0C86A"))
	return v if v.begins_with("#") else "#F0C86A"


# ===========================================================================
# 棋盘高亮（建造牌双色：空格新建 / 同名同星叠合 / 悬停邻格光环）
# ===========================================================================
static func board_empty_fill() -> Color:
	return _color("board_highlight", "empty_fill", "#8FD98A")


static func board_empty_fill_alpha() -> float:
	return _num("board_highlight", "empty_fill_alpha", 0.20, 0.0, 1.0)


static func board_empty_ring_alpha() -> float:
	return _num("board_highlight", "empty_ring_alpha", 0.55, 0.0, 1.0)


static func board_stack_ring() -> Color:
	return _color("board_highlight", "stack_ring", "#FFD24A")


static func board_stack_ring_alpha() -> float:
	return _num("board_highlight", "stack_ring_alpha", 1.0, 0.0, 1.0)


## 叠合格的底色填充（脉动跟着 ring 一起变；保证最暗那一拍也读得出来）。
static func board_stack_fill_alpha() -> float:
	return _num("board_highlight", "stack_fill_alpha", 0.20, 0.0, 1.0)


## 叠合框脉动频率（Hz）；0 = 不闪。
static func board_stack_pulse_hz() -> float:
	return _num("board_highlight", "stack_pulse_hz", 1.6, 0.0, 8.0)


## 脉动最暗时的透明度倍率（1 = 完全不变）。
static func board_stack_pulse_min() -> float:
	return _num("board_highlight", "stack_pulse_min", 0.45, 0.0, 1.0)


static func board_neighbor_ring() -> Color:
	return _color("board_highlight", "neighbor_ring", "#9BE7FF")


static func board_neighbor_ring_alpha() -> float:
	return _num("board_highlight", "neighbor_ring_alpha", 0.40, 0.0, 1.0)


static func _color(section: String, field: String, fallback: String) -> Color:
	var v := String(_section(section).get(field, fallback))
	return Color(v) if v.begins_with("#") else Color(fallback)
