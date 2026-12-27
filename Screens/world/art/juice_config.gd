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

## 2026-12-05 BATON_8：2.20 —— GLB 原始高 17.34 m × model_scale 0.18 × 2.20 ≈ **6.86 m**，
## 底座宽 7.16 × 0.18 × 2.20 ≈ 2.83 m。战场视角下是"厚重堡垒"，比 1.8 m 的单兵高出一大截；
## 与 battle.json 的 tower_file_pitch=260（3.90 m）配套：两塔底座外缘留 ≈1.07 m 呼吸缝，绝不穿模。
## 血条锚点 = 7.20 m（塔顶 6.86 + 0.34），稳定浮在塔顶正上方。
const DEFAULT_TOWER_SCALE := 2.20
const DEFAULT_TOWER_HPBAR_Y := 7.20
const DEFAULT_TOWER_HPBAR_W := 76.0
const DEFAULT_TOWER_HPBAR_H := 9.0
## 规划期格子里的迷你塔：在 units.json model_scale × tower_visual_scale 之上再乘这个比例（≈2.0 m 高）。
const DEFAULT_TOWER_PLANNING_SCALE := 0.29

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
## 上限放到 3.0：制作人可以在 `juice_config.json` 里把塔调到 8 m 以上而不用改代码。
static func tower_visual_scale() -> float:
	return clampf(float(_tower().get("visual_scale", DEFAULT_TOWER_SCALE)), 0.2, 3.0)


## 规划期「格子里的迷你防御塔」缩放（再乘在 tower_visual_scale 之上）。
static func tower_planning_scale() -> float:
	return clampf(float(_tower().get("planning_scale", DEFAULT_TOWER_PLANNING_SCALE)), 0.1, 1.0)



## 迷你塔 `×N` 数量角标的颜色（暖金，和卡面高亮同一支）。
static func tower_badge_color() -> Color:
	return _color("tower", "badge_color", "#F0C86A")


## 塔血条的世界高度（米，血条锚点的 Y）。
static func tower_hpbar_height() -> float:
	return clampf(float(_tower().get("hpbar_height_offset", DEFAULT_TOWER_HPBAR_Y)), 0.5, 16.0)


## 塔血条的像素宽度 / 高度（屏幕层）。
static func tower_hpbar_width() -> float:
	return clampf(float(_tower().get("hpbar_width", DEFAULT_TOWER_HPBAR_W)), 16.0, 160.0)


static func tower_hpbar_height_px() -> float:
	return clampf(float(_tower().get("hpbar_height_px", DEFAULT_TOWER_HPBAR_H)), 2.0, 24.0)


# ===========================================================================
# 出牌被拒（ActionToast + CP 闪红）
# ===========================================================================
const DEFAULT_REJECT_FADE_IN := 0.12
const DEFAULT_REJECT_HOLD := 1.2
const DEFAULT_REJECT_FADE_OUT := 0.26
const DEFAULT_REJECT_RISE_PX := 10.0
const DEFAULT_CP_FLASH_TIME := 0.42
const DEFAULT_CP_FLASH_SCALE := 1.10


static func reject_fade_in() -> float:
	return _num("reject", "fade_in", DEFAULT_REJECT_FADE_IN, 0.0, 0.6)


static func reject_hold() -> float:
	return _num("reject", "hold", DEFAULT_REJECT_HOLD, 0.2, 4.0)


static func reject_fade_out() -> float:
	return _num("reject", "fade_out", DEFAULT_REJECT_FADE_OUT, 0.0, 1.0)


static func reject_rise_px() -> float:
	return _num("reject", "rise_px", DEFAULT_REJECT_RISE_PX, 0.0, 60.0)


static func cp_flash_time() -> float:
	return _num("reject", "cp_flash_time", DEFAULT_CP_FLASH_TIME, 0.05, 1.5)


static func cp_flash_scale() -> float:
	return _num("reject", "cp_flash_scale", DEFAULT_CP_FLASH_SCALE, 1.0, 1.5)


## CP 不够时数值闪的颜色（暖暗红，和敌方红同一支）。
static func cp_flash_color() -> Color:
	return _color("reject", "cp_flash_color", "#FF5242")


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


# ===========================================================================
# 真·重洗演出（2026-12-05 BATON_8）
#   抽牌堆抽空 → 弃牌堆一整叠卡背沿低弧线灌回抽牌堆 → 抽牌堆弹跳 → 再抽剩下的牌。
#   这里只放观感；"什么时候触发"由 Model 的 reshuffle 事件决定。
# ===========================================================================
static func card_reshuffle_count() -> int:
	return clampi(int(_num("card", "reshuffle_back_count", 7.0, 1.0, 12.0)), 1, 12)


static func card_reshuffle_duration() -> float:
	return _num("card", "reshuffle_back_duration", 0.28, 0.08, 0.8)


static func card_reshuffle_stagger() -> float:
	return _num("card", "reshuffle_back_stagger", 0.018, 0.0, 0.12)


static func card_reshuffle_scale() -> float:
	return _num("card", "reshuffle_back_scale", 0.74, 0.2, 1.2)


static func card_reshuffle_bounce() -> float:
	return _num("card", "reshuffle_bounce_scale", 1.14, 1.0, 1.5)


## 重洗起手前的静一拍（让玩家看清"抽牌堆空了"）与收尾余量。
static func card_reshuffle_lead_in() -> float:
	return _num("card", "reshuffle_lead_in", 0.05, 0.0, 0.4)


static func card_reshuffle_tail() -> float:
	return _num("card", "reshuffle_tail", 0.08, 0.0, 0.4)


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


# ===========================================================================
# 右侧敌人舞台：开战砸落 / 地面裂痕 / 气泡延迟（BATON_5）
#   参数全在 juice_config.json 的 enemy_stage 块里；缺字段一律回落本文件默认值。
# ===========================================================================
const DEFAULT_ENEMY_DROP_HEIGHT := 420.0
const DEFAULT_ENEMY_DROP_DURATION := 0.42
const DEFAULT_ENEMY_DROP_SHAKE_AMP := 9.0
const DEFAULT_ENEMY_CRACK_HOLD := 0.9
const DEFAULT_ENEMY_CRACK_FADE := 1.4
const DEFAULT_ENEMY_BUBBLE_DELAY := 0.35
const DEFAULT_ENEMY_FLASH_SEC := 0.22
const DEFAULT_ENEMY_FLASH_SCALE := 1.28


static func enemy_drop_height() -> float:
	return _num("enemy_stage", "enemy_drop_height", DEFAULT_ENEMY_DROP_HEIGHT, 40.0, 1200.0)


static func enemy_drop_duration() -> float:
	return _num("enemy_stage", "enemy_drop_duration", DEFAULT_ENEMY_DROP_DURATION, 0.08, 2.0)


static func enemy_drop_shake_amp() -> float:
	return _num("enemy_stage", "enemy_drop_shake_amp", DEFAULT_ENEMY_DROP_SHAKE_AMP, 0.0, 48.0)


static func enemy_crack_hold_sec() -> float:
	return _num("enemy_stage", "enemy_crack_hold_sec", DEFAULT_ENEMY_CRACK_HOLD, 0.0, 6.0)


static func enemy_crack_fade_sec() -> float:
	return _num("enemy_stage", "enemy_crack_fade_sec", DEFAULT_ENEMY_CRACK_FADE, 0.05, 8.0)


static func enemy_bubble_delay_sec() -> float:
	return _num("enemy_stage", "enemy_bubble_delay_sec", DEFAULT_ENEMY_BUBBLE_DELAY, 0.0, 4.0)


## 裂痕淡化后保留的残余透明度（"微弱暗痕"，不是彻底消失）。
static func enemy_crack_min_alpha() -> float:
	return _num("enemy_stage", "enemy_crack_min_alpha", 0.03, 0.0, 1.0)


## 触底暖金爆闪的总时长（秒）。
static func enemy_flash_sec() -> float:
	return _num("enemy_stage", "enemy_flash_sec", DEFAULT_ENEMY_FLASH_SEC, 0.02, 1.2)


## 爆闪向外炸开的最终倍率（1 = 不扩散）。
static func enemy_flash_scale() -> float:
	return _num("enemy_stage", "enemy_flash_scale", DEFAULT_ENEMY_FLASH_SCALE, 0.6, 2.6)


## 爆闪起始缩放 / 亮起时长 / 衰减段占整段的比例（0.55 = 后 55% 用于淡出）。
static func enemy_flash_from_scale() -> float:
	return _num("enemy_stage", "enemy_flash_from_scale", 0.68, 0.2, 2.0)


static func enemy_flash_in_sec() -> float:
	return _num("enemy_stage", "enemy_flash_in_sec", 0.04, 0.005, 0.3)


static func enemy_flash_fade_ratio() -> float:
	return _num("enemy_stage", "enemy_flash_fade_ratio", 0.55, 0.1, 0.95)


## 裂痕刚砸开时的不透明度（越高越"新裂口"，随后才淡成暗痕）。
static func enemy_crack_alpha() -> float:
	return _num("enemy_stage", "enemy_crack_alpha", 0.95, 0.05, 1.0)


## 裂痕三档缩放：起始（压在地面）→ 砸开瞬间的峰值 → 稳住后的静态倍率。
static func enemy_crack_scale_from() -> float:
	return _num("enemy_stage", "enemy_crack_scale_from", 0.72, 0.2, 1.6)


static func enemy_crack_scale_peak() -> float:
	return _num("enemy_stage", "enemy_crack_scale_peak", 1.28, 0.8, 2.4)


static func enemy_crack_scale_settle() -> float:
	return _num("enemy_stage", "enemy_crack_scale_settle", 1.06, 0.8, 2.0)


static func enemy_crack_pop_sec() -> float:
	return _num("enemy_stage", "enemy_crack_pop_sec", 0.12, 0.01, 0.8)


static func enemy_crack_settle_sec() -> float:
	return _num("enemy_stage", "enemy_crack_settle_sec", 0.16, 0.01, 0.8)


## "沉重棋子落纸"：落地瞬间底座的横向拉伸 / 纵向压扁倍率与回弹时长。
static func enemy_land_squash_x() -> float:
	return _num("enemy_stage", "enemy_land_squash_x", 1.05, 0.8, 1.4)


static func enemy_land_squash_y() -> float:
	return _num("enemy_stage", "enemy_land_squash_y", 0.94, 0.6, 1.2)


static func enemy_land_bounce_sec() -> float:
	return _num("enemy_stage", "enemy_land_bounce_sec", 0.22, 0.05, 0.8)


## 落点轻震：每一摆的时长与回正时长（幅度见 enemy_drop_shake_amp）。
static func enemy_shake_step_sec() -> float:
	return _num("enemy_stage", "enemy_shake_step_sec", 0.05, 0.01, 0.3)


static func enemy_shake_recover_sec() -> float:
	return _num("enemy_stage", "enemy_shake_recover_sec", 0.08, 0.01, 0.4)


## 气泡弹出：起始缩放 / 放大时长 / 淡入时长。
static func enemy_bubble_pop_scale() -> float:
	return _num("enemy_stage", "enemy_bubble_pop_scale", 0.92, 0.5, 1.0)


static func enemy_bubble_pop_sec() -> float:
	return _num("enemy_stage", "enemy_bubble_pop_sec", 0.22, 0.05, 0.8)


static func enemy_bubble_fade_sec() -> float:
	return _num("enemy_stage", "enemy_bubble_fade_sec", 0.16, 0.02, 0.6)


## 同场后续回合换意图时，气泡"呼吸"一下的时长（不重复砸落）。
static func enemy_bubble_refresh_sec() -> float:
	return _num("enemy_stage", "enemy_bubble_refresh_sec", 0.24, 0.05, 1.2)


static func _color(section: String, field: String, fallback: String) -> Color:
	var v := String(_section(section).get(field, fallback))
	return Color(v) if v.begins_with("#") else Color(fallback)

# ===========================================================================
# 连环可移入悬浮说明引擎（2026-12-05 BATON_7）
#   宽限桥接 / 桥接带 / 淡入淡出 / 安全边距 / 各层宽度 / 迷你卡尺寸与列数 / 字号
#   全部读 juice_config.json 的 nested_tooltip 块；缺字段一律回落本文件默认值。
#   这里**只放观感**，不碰任何规则数值（单位/塔/建筑数值在 Content/data/*.json）。
# ===========================================================================
const DEFAULT_TT_GRACE := 0.18
const DEFAULT_TT_BRIDGE := 8.0
const DEFAULT_TT_FADE_IN := 0.12
const DEFAULT_TT_FADE_OUT := 0.10
const DEFAULT_TT_SAFE := 10.0
const DEFAULT_TT_GAP := 10.0
const DEFAULT_TT_OPEN_SCALE := 0.97
const DEFAULT_TT_NARROW_W := 2200.0
const DEFAULT_TT_NARROW_BOOST := 1.12
const DEFAULT_TT_MAX_CARDS := 8
const DEFAULT_TT_PANEL_PAD := 14.0
const DEFAULT_TT_LINE := 6
## 每种文字角色的**兜底字号**（JSON 里逐项可改；窄屏再乘 narrow_font_boost）。
const TT_FONT_DEFAULTS := {
	"l1_title": 24, "l1_section": 15, "l1_body": 17, "l1_note": 14,
	"l2_title": 17, "l3_title": 22, "l3_body": 16,
	"card_name": 17, "card_stat": 16, "card_star": 15, "card_chip": 14,
	"status_note": 14,
}


static func _tt() -> Dictionary:
	var v: Variant = config().get("nested_tooltip", {})
	return v if v is Dictionary else {}


static func tt_grace() -> float:
	return _num("nested_tooltip", "grace_sec", DEFAULT_TT_GRACE, 0.02, 1.5)


static func tt_bridge_px() -> float:
	return _num("nested_tooltip", "bridge_px", DEFAULT_TT_BRIDGE, 0.0, 40.0)


static func tt_fade_in() -> float:
	return _num("nested_tooltip", "fade_in_sec", DEFAULT_TT_FADE_IN, 0.0, 1.0)


static func tt_fade_out() -> float:
	return _num("nested_tooltip", "fade_out_sec", DEFAULT_TT_FADE_OUT, 0.0, 1.0)


static func tt_safe_margin() -> float:
	return _num("nested_tooltip", "safe_margin_px", DEFAULT_TT_SAFE, 0.0, 64.0)


static func tt_panel_gap() -> float:
	return _num("nested_tooltip", "panel_gap_px", DEFAULT_TT_GAP, 2.0, 40.0)


static func tt_open_scale() -> float:
	return _num("nested_tooltip", "open_scale", DEFAULT_TT_OPEN_SCALE, 0.8, 1.0)


## 1600×720 在 canvas_items + expand 下逻辑视口是 2400×1080（整块 UI 缩到 0.667），
## 所以"窄屏"按**逻辑宽度**判定：宽于阈值 = 物理像素更少 = 需要压缩宽度、放大字号。
static func tt_narrow_threshold() -> float:
	return _num("nested_tooltip", "narrow_width_threshold", DEFAULT_TT_NARROW_W, 1200.0, 5000.0)


static func tt_is_narrow(viewport_width: float) -> bool:
	return viewport_width >= tt_narrow_threshold()


static func tt_narrow_boost() -> float:
	return _num("nested_tooltip", "narrow_font_boost", DEFAULT_TT_NARROW_BOOST, 1.0, 1.6)


static func tt_l1_width(narrow: bool) -> float:
	return _num("nested_tooltip", "l1_width_720" if narrow else "l1_width_1080",
		330.0 if narrow else 384.0, 220.0, 560.0)


static func tt_l2_max_width(narrow: bool) -> float:
	return _num("nested_tooltip", "l2_max_width_720" if narrow else "l2_max_width_1080",
		560.0 if narrow else 620.0, 220.0, 900.0)


static func tt_l3_width(narrow: bool) -> float:
	return _num("nested_tooltip", "l3_width_720" if narrow else "l3_width_1080",
		306.0 if narrow else 344.0, 200.0, 560.0)


## 迷你情报卡的尺寸（宽, 高）。窄屏压缩一档，但高度保证「图标 + 血/策略签 + 底行」放得下。
static func tt_card_size(narrow: bool) -> Vector2:
	var w := _num("nested_tooltip", "mini_card_w_720" if narrow else "mini_card_w_1080",
		208.0 if narrow else 236.0, 160.0, 320.0)
	var h := _num("nested_tooltip", "mini_card_h_720" if narrow else "mini_card_h_1080",
		154.0 if narrow else 168.0, 110.0, 240.0)
	return Vector2(w, h)


static func tt_card_gap() -> float:
	return _num("nested_tooltip", "mini_card_gap", 8.0, 0.0, 24.0)


static func tt_card_cols_max() -> int:
	return clampi(int(_num("nested_tooltip", "mini_card_cols_max", 2.0, 1.0, 3.0)), 1, 3)


static func tt_max_cards() -> int:
	return clampi(int(_num("nested_tooltip", "max_cards", float(DEFAULT_TT_MAX_CARDS), 1.0, 16.0)), 1, 16)


static func tt_panel_pad() -> float:
	return _num("nested_tooltip", "panel_pad", DEFAULT_TT_PANEL_PAD, 6.0, 28.0)


static func tt_line_spacing() -> int:
	return clampi(int(_num("nested_tooltip", "line_spacing", float(DEFAULT_TT_LINE), 0.0, 16.0)), 0, 16)


static func tt_focus_detail_width() -> float:
	return _num("nested_tooltip", "focus_detail_width", 320.0, 200.0, 520.0)


## 状态说明卡的高度（与迷你卡分开：它只有两行文字，不需要整张卡那么高）。
static func tt_status_note_h(narrow: bool) -> float:
	return _num("nested_tooltip", "status_note_h_720" if narrow else "status_note_h_1080",
		54.0 if narrow else 60.0, 40.0, 120.0)


## 文字角色 → 字号（窄屏按 narrow_font_boost 放大，圆整到整数）。
static func tt_font(role: String, narrow: bool) -> int:
	var fallback := float(TT_FONT_DEFAULTS.get(role, 16))
	var base := _num("nested_tooltip", role + "_size", fallback, 10.0, 40.0)
	var boost := tt_narrow_boost() if narrow else 1.0
	return int(round(base * boost))


# ===========================================================================
# 卡面语义关键词（BATON_05B）
#   独立动作标签 [征募]/[工事] 与正文色字（转换/替换/追加/回响）共用同一组语义色；
#   悬停侧边关键词小卡的宽度/间距/字号/底色全部读 juice_config.json › card_keywords。
# ===========================================================================
const DEFAULT_CK_COLORS := {
	"recruit": "#D9B55C", "fortify": "#6BA3BE",
	"convert": "#E08E45", "replace": "#5CB874",
	"append": "#5BC0DE", "echo": "#B57EDC",
}


static func _ck() -> Dictionary:
	var v: Variant = config().get("card_keywords", {})
	return v if v is Dictionary else {}


## 关键词语义色：recruit / fortify / convert / replace / append / echo。
static func ck_color(keyword: String) -> Color:
	var fallback := String(DEFAULT_CK_COLORS.get(keyword, "#D9B55C"))
	return _color("card_keywords", keyword + "_color", fallback)


static func ck_box_width() -> float:
	return _num("card_keywords", "box_width", 204.0, 140.0, 340.0)


static func ck_box_gap() -> float:
	return _num("card_keywords", "box_gap", 8.0, 0.0, 24.0)


static func ck_card_gap() -> float:
	return _num("card_keywords", "card_gap", 12.0, 4.0, 40.0)


static func ck_safe_margin() -> float:
	return _num("card_keywords", "safe_margin", 12.0, 0.0, 64.0)


static func ck_panel_pad() -> float:
	return _num("card_keywords", "panel_pad", 12.0, 6.0, 24.0)


static func ck_title_size() -> int:
	return clampi(int(_num("card_keywords", "title_size", 16.0, 10.0, 30.0)), 10, 30)


static func ck_body_size() -> int:
	return clampi(int(_num("card_keywords", "body_size", 13.0, 9.0, 24.0)), 9, 24)


static func ck_line_spacing() -> int:
	return clampi(int(_num("card_keywords", "line_spacing", 4.0, 0.0, 16.0)), 0, 16)


static func ck_corner_radius() -> int:
	return clampi(int(_num("card_keywords", "corner_radius", 6.0, 0.0, 20.0)), 0, 20)


static func ck_border_width() -> int:
	return clampi(int(_num("card_keywords", "border_width", 1.0, 0.0, 4.0)), 0, 4)


static func ck_top_bar() -> int:
	return clampi(int(_num("card_keywords", "top_bar", 3.0, 0.0, 8.0)), 0, 8)


static func ck_bg_color() -> Color:
	return _color("card_keywords", "bg_color", "#10131A")


static func ck_bg_alpha() -> float:
	return _num("card_keywords", "bg_alpha", 0.97, 0.6, 1.0)


static func ck_body_color() -> Color:
	return _color("card_keywords", "body_color", "#EDE6DA")


static func ck_border_alpha() -> float:
	return _num("card_keywords", "border_alpha", 0.72, 0.2, 1.0)


# ===========================================================================
# 战后结算光团（2026-12-05 BATON_8）
#   原地悬停光团 / RTS 框选 / 贝塞尔瞄准 / 蓄力连珠 / 顿帧 / 白闪 / 跳字 / 碎裂
#   全部读 juice_config.json 的 allocation 块；缺字段一律回落本文件默认值。
#   这里**只放观感**，不碰任何规则数值（点数/上限/拒绝理由在 Model 的 DamageAllocation）。
# ===========================================================================
const DEFAULT_ALLOC := {
	"orb_radius": 9.0,
	"orb_halo_scale": 2.7,
	"orb_bob_px": 8.0,
	"orb_bob_hz": 0.55,
	"orb_pulse_hz": 1.15,
	"orb_spread_radius": 52.0,
	"orb_ring_gap": 8.0,
	"orb_vanish_sec": 0.42,
	"orb_vanish_pillar": 96.0,
	"orb_vanish_ring": 46.0,
	"select_rect_fill_alpha": 0.16,
	"select_rect_border_alpha": 0.9,
	"select_ring_radius": 18.0,
	"select_ring_width": 2.0,
	"tether_alpha": 0.30,
	"tether_width": 1.6,
	"aim_arc_px": 96.0,
	"aim_width": 3.2,
	"aim_dash_px": 16.0,
	"aim_flow_hz": 1.5,
	"aim_tip_px": 18.0,
	"charge_sec": 0.12,
	"charge_pull_px": 34.0,
	"charge_brighten": 1.7,
	"strike_stagger": 0.05,
	"strike_duration": 0.30,
	"strike_arc_px": 150.0,
	"strike_orb_scale": 1.3,
	"strike_trail_ratio": 0.22,
	"hitstop_sec": 0.045,
	"hitstop_scale": 0.05,
	"hitstop_big_sec": 0.10,
	"hit_shake_amp": 3.0,
	"hit_shake_big_amp": 13.0,
	"hit_flash_alpha": 0.55,
	"hit_flash_big_alpha": 0.95,
	"hit_flash_sec": 0.24,
	"hit_burst_particles": 8,
	"hit_burst_big_particles": 24,
	"hit_burst_speed": 78.0,
	"hit_burst_sec": 0.5,
	"hit_float_size": 48,
	"hit_float_outline": 9,
	"hit_float_rise": 56.0,
	"hit_float_sec": 1.05,
	"kill_sec": 0.6,
	"auto_confirm_sec": 0.55,
}


static func alloc_num(key: String) -> float:
	var fallback := float(DEFAULT_ALLOC.get(key, 0.0))
	return float(_section("allocation").get(key, fallback))


static func alloc_int(key: String) -> int:
	return int(round(alloc_num(key)))


## 光团半径（像素）。
static func alloc_orb_radius() -> float:
	return clampf(alloc_num("orb_radius"), 2.0, 32.0)


## 待分配光团的呼吸幅度（像素）与频率（Hz）；脉冲高亮频率。
static func alloc_orb_bob_px() -> float:
	return clampf(alloc_num("orb_bob_px"), 0.0, 40.0)


static func alloc_orb_bob_hz() -> float:
	return clampf(alloc_num("orb_bob_hz"), 0.05, 3.0)


static func alloc_orb_pulse_hz() -> float:
	return clampf(alloc_num("orb_pulse_hz"), 0.0, 5.0)


static func alloc_orb_spread() -> float:
	return clampf(alloc_num("orb_spread_radius"), 0.0, 220.0)


static func alloc_orb_ring_gap() -> float:
	return clampf(alloc_num("orb_ring_gap"), 0.0, 30.0)


static func alloc_vanish_sec() -> float:
	return clampf(alloc_num("orb_vanish_sec"), 0.05, 1.5)


static func alloc_vanish_pillar() -> float:
	return clampf(alloc_num("orb_vanish_pillar"), 0.0, 400.0)


static func alloc_select_ring_radius() -> float:
	return clampf(alloc_num("select_ring_radius"), 4.0, 60.0)


static func alloc_charge_sec() -> float:
	return clampf(alloc_num("charge_sec"), 0.0, 0.8)


static func alloc_charge_pull() -> float:
	return clampf(alloc_num("charge_pull_px"), 0.0, 140.0)


static func alloc_strike_stagger() -> float:
	return clampf(alloc_num("strike_stagger"), 0.005, 0.3)


static func alloc_strike_duration() -> float:
	return clampf(alloc_num("strike_duration"), 0.05, 1.5)


static func alloc_strike_arc() -> float:
	return clampf(alloc_num("strike_arc_px"), 0.0, 500.0)


static func alloc_strike_orb_scale() -> float:
	return clampf(alloc_num("strike_orb_scale"), 0.5, 3.0)


static func alloc_hitstop_sec() -> float:
	return clampf(alloc_num("hitstop_sec"), 0.0, 0.3)


static func alloc_hitstop_scale() -> float:
	return clampf(alloc_num("hitstop_scale"), 0.0, 1.0)


static func alloc_hitstop_big_sec() -> float:
	return clampf(alloc_num("hitstop_big_sec"), 0.0, 0.4)


static func alloc_hit_shake_amp() -> float:
	return clampf(alloc_num("hit_shake_amp"), 0.0, 40.0)


static func alloc_hit_shake_big_amp() -> float:
	return clampf(alloc_num("hit_shake_big_amp"), 0.0, 60.0)


static func alloc_hit_flash_alpha() -> float:
	return clampf(alloc_num("hit_flash_alpha"), 0.0, 1.0)


static func alloc_hit_flash_big_alpha() -> float:
	return clampf(alloc_num("hit_flash_big_alpha"), 0.0, 1.0)


static func alloc_hit_flash_sec() -> float:
	return clampf(alloc_num("hit_flash_sec"), 0.03, 1.0)


static func alloc_hit_burst_particles() -> int:
	return clampi(alloc_int("hit_burst_particles"), 1, 60)


static func alloc_hit_burst_big_particles() -> int:
	return clampi(alloc_int("hit_burst_big_particles"), 1, 80)


static func alloc_hit_burst_speed() -> float:
	return clampf(alloc_num("hit_burst_speed"), 0.0, 400.0)


static func alloc_hit_burst_sec() -> float:
	return clampf(alloc_num("hit_burst_sec"), 0.1, 2.0)


static func alloc_hit_float_size() -> int:
	return clampi(alloc_int("hit_float_size"), 12, 120)


static func alloc_hit_float_outline() -> int:
	return clampi(alloc_int("hit_float_outline"), 0, 24)


static func alloc_hit_float_rise() -> float:
	return clampf(alloc_num("hit_float_rise"), 0.0, 200.0)


static func alloc_hit_float_sec() -> float:
	return clampf(alloc_num("hit_float_sec"), 0.1, 3.0)


static func alloc_kill_sec() -> float:
	return clampf(alloc_num("kill_sec"), 0.1, 2.0)


## 所有光团分配完毕后，自动轰击前的最后一拍（0 = 不自动）。
static func alloc_auto_confirm_sec() -> float:
	return clampf(alloc_num("auto_confirm_sec"), 0.0, 3.0)


## 敌人头像下方「已分配 ≥ 剩余血量」的击杀预览色（BATON_F_FIX2）。
static func alloc_enemy_lethal_color() -> Color:
	return _color("allocation", "enemy_lethal_color", "#FF6A4A")


static func alloc_arc_px() -> float:
	return clampf(alloc_num("aim_arc_px"), 0.0, 300.0)


static func aim_width() -> float:
	return clampf(alloc_num("aim_width"), 1.0, 10.0)


static func aim_dash() -> float:
	return clampf(alloc_num("aim_dash_px"), 3.0, 60.0)


static func aim_flow_hz() -> float:
	return clampf(alloc_num("aim_flow_hz"), 0.0, 6.0)


static func aim_tip() -> float:
	return clampf(alloc_num("aim_tip_px"), 6.0, 60.0)


static func alloc_tether_alpha() -> float:
	return clampf(alloc_num("tether_alpha"), 0.0, 1.0)


static func alloc_tether_width() -> float:
	return clampf(alloc_num("tether_width"), 0.5, 6.0)


static func alloc_select_fill_alpha() -> float:
	return clampf(alloc_num("select_rect_fill_alpha"), 0.0, 0.6)


static func alloc_select_border_alpha() -> float:
	return clampf(alloc_num("select_rect_border_alpha"), 0.0, 1.0)


# ===========================================================================
# 战后化身光团 / 敌方反击（2026-12-06 BATON_11）
#   胜方单位原地化光、玩家战败时敌方光团飞撞左上角头像；
#   时长 / 收缩倍率 / 颜色 / 光柱 / 震动 / 跳字全部读 juice_config.json。
#   这里只放观感，不碰任何规则数值（谁幸存、扣多少血全在 Model）。
# ===========================================================================
static func morph_duration() -> float:
	return _num("orb_morph", "duration", 0.30, 0.05, 1.5)


## 模型向中心收缩到原尺寸的多少倍（0.1 = 只剩一成）。
static func morph_shrink_scale() -> float:
	return _num("orb_morph", "shrink_scale", 0.10, 0.01, 1.0)


## 化身过程中模型向上浮起的米数（光团从脚下升起）。
static func morph_rise_m() -> float:
	return _num("orb_morph", "rise_m", 0.35, 0.0, 2.0)


static func morph_gold_color() -> Color:
	return _color("orb_morph", "gold_color", "#FFD873")


static func morph_raid_color() -> Color:
	return _color("orb_morph", "raid_color", "#8E1F2E")


static func morph_glow_alpha() -> float:
	return _num("orb_morph", "glow_alpha", 0.90, 0.0, 1.0)


static func morph_ring_radius() -> float:
	return _num("orb_morph", "ring_radius", 0.62, 0.1, 3.0)


static func morph_ring_expand() -> float:
	return _num("orb_morph", "ring_expand", 1.90, 1.0, 4.0)


static func morph_pillar_height() -> float:
	return _num("orb_morph", "pillar_height", 2.40, 0.2, 8.0)


static func morph_pillar_width() -> float:
	return _num("orb_morph", "pillar_width", 0.16, 0.02, 1.0)


static func morph_emission_energy() -> float:
	return _num("orb_morph", "emission_energy", 2.20, 0.0, 8.0)


static func raid_charge_sec() -> float:
	return _num("enemy_raid", "charge_sec", 0.25, 0.0, 1.5)


static func raid_strike_stagger() -> float:
	return _num("enemy_raid", "strike_stagger", 0.045, 0.005, 0.3)


static func raid_strike_duration() -> float:
	return _num("enemy_raid", "strike_duration", 0.34, 0.05, 1.5)


static func raid_strike_arc() -> float:
	return _num("enemy_raid", "strike_arc_px", 170.0, 0.0, 500.0)


static func raid_trail_alpha() -> float:
	return _num("enemy_raid", "trail_alpha", 0.55, 0.0, 1.0)


static func raid_trail_width() -> float:
	return _num("enemy_raid", "trail_width", 4.0, 0.5, 12.0)


static func raid_orb_scale() -> float:
	return _num("enemy_raid", "orb_scale", 1.15, 0.5, 3.0)


## 所有暗红光团撞完后停顿多久再切回规划（让玩家看清剩余血量）。
static func raid_settle_sec() -> float:
	return _num("enemy_raid", "settle_sec", 0.35, 0.0, 2.0)


static func raid_avatar_shake_amp() -> float:
	return _num("enemy_raid", "avatar_shake_amp", 12.0, 0.0, 60.0)


static func raid_avatar_shake_sec() -> float:
	return _num("enemy_raid", "avatar_shake_sec", 0.20, 0.02, 1.0)


static func raid_avatar_shake_recover_sec() -> float:
	return _num("enemy_raid", "avatar_shake_recover_sec", 0.06, 0.0, 0.4)


static func raid_avatar_flash_alpha() -> float:
	return _num("enemy_raid", "avatar_flash_alpha", 0.90, 0.0, 1.0)


static func raid_avatar_flash_sec() -> float:
	return _num("enemy_raid", "avatar_flash_sec", 0.22, 0.03, 1.0)


static func raid_avatar_hit_particles() -> int:
	return clampi(int(_num("enemy_raid", "avatar_hit_particles", 12.0, 0.0, 48.0)), 0, 48)


static func raid_avatar_particle_speed() -> float:
	return _num("enemy_raid", "avatar_particle_speed", 92.0, 0.0, 400.0)


static func raid_avatar_particle_sec() -> float:
	return _num("enemy_raid", "avatar_particle_sec", 0.45, 0.05, 2.0)


static func raid_avatar_float_size() -> int:
	return clampi(int(_num("enemy_raid", "avatar_float_size", 52.0, 12.0, 120.0)), 12, 120)


static func raid_avatar_float_outline() -> int:
	return clampi(int(_num("enemy_raid", "avatar_float_outline", 10.0, 0.0, 24.0)), 0, 24)


static func raid_avatar_float_rise() -> float:
	return _num("enemy_raid", "avatar_float_rise", 46.0, 0.0, 160.0)


static func raid_avatar_float_sec() -> float:
	return _num("enemy_raid", "avatar_float_sec", 0.95, 0.1, 3.0)


static func raid_avatar_float_offset_y() -> float:
	return _num("enemy_raid", "avatar_float_offset_y", 30.0, -40.0, 120.0)


# ===========================================================================
# BATON_14：结算保留实体发光 / 光团升腾 / 裂开 / 白血追赶条
#   全部读 juice_config.json 的 settle / hpbar 段；代码里不写死任何观感数值。
# ===========================================================================
static func settle_orb_emerge_duration() -> float:
	return _num("settle", "orb_emerge_duration", 0.28, 0.05, 1.5)


static func settle_orb_emerge_rise_px() -> float:
	return _num("settle", "orb_emerge_rise_px", 54.0, 0.0, 240.0)


static func settle_unit_glow_alpha() -> float:
	return _num("settle", "unit_glow_alpha", 0.85, 0.0, 1.0)


static func settle_unit_glow_ring_alpha_ratio() -> float:
	return _num("settle", "unit_glow_ring_alpha_ratio", 0.85, 0.0, 1.5)


static func settle_unit_glow_pillar_alpha_ratio() -> float:
	return _num("settle", "unit_glow_pillar_alpha_ratio", 0.22, 0.0, 1.0)


static func settle_unit_glow_pillar_radius() -> float:
	return _num("settle", "unit_glow_pillar_radius", 0.075, 0.01, 0.6)


static func settle_unit_glow_pulse_sec() -> float:
	return _num("settle", "unit_glow_pulse_sec", 0.9, 0.1, 4.0)


static func settle_unit_glow_light_offset_m() -> float:
	return _num("settle", "unit_glow_light_offset_m", 1.05, 0.2, 3.0)


static func settle_unit_glow_ring_radius() -> float:
	return _num("settle", "unit_glow_ring_radius", 0.55, 0.1, 3.0)


static func settle_unit_glow_ring_expand() -> float:
	return _num("settle", "unit_glow_ring_expand", 1.35, 1.0, 4.0)


static func settle_unit_glow_pillar_height() -> float:
	return _num("settle", "unit_glow_pillar_height", 2.6, 0.2, 8.0)


static func settle_unit_glow_light_energy() -> float:
	return _num("settle", "unit_glow_light_energy", 2.6, 0.0, 12.0)


static func settle_unit_glow_light_range() -> float:
	return _num("settle", "unit_glow_light_range", 3.2, 0.2, 12.0)


static func settle_unit_clear_fade_sec() -> float:
	return _num("settle", "unit_clear_fade_sec", 0.32, 0.0, 2.0)


static func settle_enemy_defeat_hold_sec() -> float:
	return _num("settle", "enemy_defeat_hold_sec", 0.85, 0.1, 4.0)


static func settle_avatar_shatter_texture() -> String:
	var v := String(_section("settle").get("avatar_shatter_texture",
		"res://Content/ui/textures/avatar_shatter_mask.png"))
	return v if v.begins_with("res://") else "res://Content/ui/textures/avatar_shatter_mask.png"


static func settle_shatter_shake_amp() -> float:
	return _num("settle", "shatter_shake_amp", 18.0, 0.0, 80.0)


static func settle_shatter_shake_sec() -> float:
	return _num("settle", "shatter_shake_sec", 0.28, 0.02, 1.5)


static func settle_shatter_offset_px() -> float:
	return _num("settle", "shatter_offset_px", 5.0, 0.0, 40.0)


static func settle_shatter_angle_deg() -> float:
	return _num("settle", "shatter_angle_deg", 2.2, 0.0, 20.0)


static func settle_shatter_darken() -> float:
	return _num("settle", "shatter_darken", 0.45, 0.0, 1.0)


static func settle_shatter_shard_count() -> int:
	return clampi(int(_num("settle", "shatter_shard_count", 14.0, 1.0, 48.0)), 1, 48)


static func settle_shatter_shard_speed() -> float:
	return _num("settle", "shatter_shard_speed", 130.0, 0.0, 500.0)


static func settle_shatter_shard_sec() -> float:
	return _num("settle", "shatter_shard_sec", 0.55, 0.05, 2.0)


static func settle_shatter_flash_alpha() -> float:
	return _num("settle", "shatter_flash_alpha", 0.9, 0.0, 1.0)


# ===========================================================================
# BATON_2：5 段式结算（VICTORY_HOLD → TARGET_SELECT → ASCEND → VOLLEY → COMPLETE）
#   全部读 juice_config.json 的 settlement 段；代码里不写死任何观感数值。
#   注意：这里只放**表现**旋钮，分配点数/上限/伤害仍只认 Model 的 DamageAllocation。
# ===========================================================================
static func settlement_ascend_height_m() -> float:
	return _num("settlement", "ascend_height_m", 1.15, 0.05, 6.0)


static func settlement_ascend_duration_sec() -> float:
	return _num("settlement", "ascend_duration_sec", 0.32, 0.02, 2.0)


static func settlement_ascend_unit_stagger_sec() -> float:
	return _num("settlement", "ascend_unit_stagger_sec", 0.03, 0.0, 0.5)


static func settlement_transform_shrink_sec() -> float:
	return _num("settlement", "transform_shrink_sec", 0.10, 0.01, 1.0)


static func settlement_orb_launch_delay_sec() -> float:
	return _num("settlement", "orb_launch_delay_sec", 0.10, 0.0, 1.5)


static func settlement_volley_stagger_sec() -> float:
	return _num("settlement", "volley_stagger_sec", 0.06, 0.0, 0.5)


static func settlement_enemy_settle_anticipation_sec() -> float:
	return _num("settlement", "enemy_settle_anticipation_sec", 0.55, 0.0, 3.0)


static func settlement_enemy_death_crack_hold_sec() -> float:
	return _num("settlement", "enemy_death_crack_hold_sec", 0.35, 0.0, 3.0)


static func settlement_enemy_death_fade_sec() -> float:
	return _num("settlement", "enemy_death_fade_sec", 0.55, 0.05, 3.0)


static func settlement_enemy_death_retreat_px() -> float:
	return _num("settlement", "enemy_death_retreat_px", 18.0, 0.0, 200.0)


static func settlement_enemy_death_end_scale() -> float:
	return _num("settlement", "enemy_death_end_scale", 0.92, 0.2, 1.0)


static func settlement_end_pause_sec() -> float:
	return _num("settlement", "settle_end_pause_sec", 0.35, 0.0, 3.0)


## VICTORY_HOLD 的"站稳"最短时长：战斗结束瞬间到开放选敌之间的呼吸。
static func settlement_victory_hold_min_sec() -> float:
	return _num("settlement", "victory_hold_min_sec", 0.20, 0.0, 2.0)


## 我方胜利：原地聚光 / 光团的金色（任务单指定 #F5D882）。
static func settlement_gold_color() -> Color:
	return _color("settlement", "gold_color", "#F5D882")


## 敌方胜利：原地聚光 / 光团的暗红（任务单指定 #C93B3B）。
static func settlement_raid_color() -> Color:
	return _color("settlement", "raid_color", "#C93B3B")


static func hpbar_trail_hold_sec() -> float:
	return _num("hpbar", "trail_hold_sec", 0.15, 0.0, 1.5)


static func hpbar_trail_fall_sec() -> float:
	return _num("hpbar", "trail_fall_sec", 0.32, 0.05, 2.0)


static func hpbar_trail_color() -> Color:
	return _color("hpbar", "trail_color", "#FFF3C4")


static func hpbar_trail_alpha() -> float:
	return _num("hpbar", "trail_alpha", 0.95, 0.0, 1.0)


# ===========================================================================
# BATON_12：永久牌「融入棋盘」流光
# ===========================================================================
static func permanent_flow_sec() -> float:
	return _num("permanent_dissolve", "flow_sec", 0.62, 0.1, 2.0)


static func permanent_flow_arc() -> float:
	return _num("permanent_dissolve", "flow_arc", 120.0, -400.0, 400.0)


static func permanent_streak_len() -> float:
	return _num("permanent_dissolve", "streak_len", 86.0, 8.0, 300.0)


static func permanent_streak_width() -> float:
	return _num("permanent_dissolve", "streak_width", 10.0, 1.0, 60.0)


static func permanent_start_scale() -> float:
	return _num("permanent_dissolve", "start_scale", 0.42, 0.05, 2.0)


static func permanent_end_scale() -> float:
	return _num("permanent_dissolve", "end_scale", 0.16, 0.0, 2.0)


static func permanent_spin_deg() -> float:
	return _num("permanent_dissolve", "spin_deg", 210.0, -720.0, 720.0)


static func permanent_trail_dots() -> int:
	return clampi(int(_num("permanent_dissolve", "trail_dots", 7.0, 0.0, 24.0)), 0, 24)


static func permanent_trail_sec() -> float:
	return _num("permanent_dissolve", "trail_sec", 0.34, 0.05, 1.5)


static func permanent_flash_alpha() -> float:
	return _num("permanent_dissolve", "flash_alpha", 0.55, 0.0, 1.0)


static func permanent_flash_sec() -> float:
	return _num("permanent_dissolve", "flash_sec", 0.28, 0.05, 1.5)


# ===========================================================================
# BATON_13：长局 UI（路线图 / 战利品 / 商店 / 营火 / 结算）
# 全部是观感参数；经济数值在 Content/data/run_config.json（Model 读）。
# ===========================================================================
static func run_gold_roll_time() -> float:
	return _num("run", "gold_roll_time", 0.42, 0.05, 2.0)


static func run_gold_punch_scale() -> float:
	return _num("run", "gold_punch_scale", 1.16, 1.0, 1.6)


static func run_node_pulse_hz() -> float:
	return _num("run", "node_pulse_hz", 1.25, 0.0, 6.0)


static func run_node_pulse_min() -> float:
	return _num("run", "node_pulse_min", 0.62, 0.0, 1.0)


static func run_overlay_fade_in() -> float:
	return _num("run", "overlay_fade_in", 0.18, 0.0, 1.5)


static func run_overlay_fade_out() -> float:
	return _num("run", "overlay_fade_out", 0.14, 0.0, 1.5)


static func run_reward_stagger() -> float:
	return _num("run", "reward_stagger", 0.08, 0.0, 0.6)


static func run_reward_card_scale() -> float:
	return _num("run", "reward_card_scale", 0.82, 0.2, 1.0)


static func run_rest_flash_time() -> float:
	return _num("run", "rest_flash_time", 0.55, 0.05, 3.0)


static func run_forge_flow_time() -> float:
	return _num("run", "forge_flow_time", 0.65, 0.05, 3.0)


static func run_dim_alpha() -> float:
	return _num("run", "dim_alpha", 0.78, 0.0, 1.0)


# ===========================================================================
# BATON_A：战后三选一独立奖励弹窗（CardRewardModal）
#   全部读 juice_config.json 的 run.reward_modal 块；缺字段一律回落本文件默认值。
#   这里只放观感（遮罩 / 悬停 / 飞牌 / 牌堆闪烁 / 查看子层），
#   奖励池、跳选、入袋与牌组 +1 全部只在 Model 结算。
# ===========================================================================
const RM := {
	"dim_alpha": 0.82,
	"open_sec": 0.16,
	"close_sec": 0.14,
	"panel_scale_from": 0.94,
	"card_w": 240.0,
	"card_h": 400.0,
	"card_gap": 46.0,
	"reward_hover_scale": 1.09,
	"reward_hover_lift": 10.0,
	"reward_hover_sec": 0.10,
	"reward_glow_alpha": 0.85,
	"reward_stagger": 0.07,
	"reward_fly_duration": 0.46,
	"reward_fly_arc": 220.0,
	"reward_fly_end_scale": 0.18,
	"reward_fly_spin_deg": -14.0,
	"reward_trail_dots": 10.0,
	"reward_trail_alpha": 0.55,
	"reward_trail_sec": 0.22,
	"reward_close_delay": 0.25,
	"reward_deck_flash_scale": 1.18,
	"reward_deck_shake_px": 7.0,
	"reward_deck_shake_sec": 0.26,
	"inspect_open_sec": 0.14,
	"inspect_card_w": 300.0,
	"inspect_card_h": 500.0,
	"inspect_gap": 22.0,
}


static func _rm() -> Dictionary:
	var v: Variant = _section("run").get("reward_modal", {})
	return v if v is Dictionary else {}


static func _rm_num(field: String, lo: float, hi: float) -> float:
	var fallback := float(RM.get(field, 0.0))
	return clampf(float(_rm().get(field, fallback)), lo, hi)


static func reward_dim_alpha() -> float:
	return _rm_num("dim_alpha", 0.0, 1.0)


static func reward_open_sec() -> float:
	return _rm_num("open_sec", 0.0, 1.2)


static func reward_close_sec() -> float:
	return _rm_num("close_sec", 0.0, 1.2)


static func reward_panel_scale_from() -> float:
	return _rm_num("panel_scale_from", 0.5, 1.0)


## 三选一奖励卡的基础尺寸（宽, 高）。
static func reward_card_size() -> Vector2:
	return Vector2(_rm_num("card_w", 120.0, 420.0), _rm_num("card_h", 200.0, 720.0))


## 三张奖励卡之间的横向间距。
static func reward_card_gap() -> float:
	return _rm_num("card_gap", 0.0, 140.0)


## 悬停：放大倍率 / 上浮像素 / 过渡时长 / 金色光晕透明度。
static func reward_hover_scale() -> float:
	return _rm_num("reward_hover_scale", 1.0, 1.5)


static func reward_hover_lift() -> float:
	return _rm_num("reward_hover_lift", 0.0, 60.0)


static func reward_hover_sec() -> float:
	return _rm_num("reward_hover_sec", 0.0, 0.6)


static func reward_glow_alpha() -> float:
	return _rm_num("reward_glow_alpha", 0.0, 1.0)


## 三张卡入场的错峰间隔。
static func reward_stagger() -> float:
	return _rm_num("reward_stagger", 0.0, 0.4)


## 选中后飞向顶栏牌堆图标的时长 / 弧高 / 落地缩放 / 旋转角度。
static func reward_fly_duration() -> float:
	return _rm_num("reward_fly_duration", 0.12, 2.0)


static func reward_fly_arc() -> float:
	return _rm_num("reward_fly_arc", 0.0, 600.0)


static func reward_fly_end_scale() -> float:
	return _rm_num("reward_fly_end_scale", 0.02, 1.0)


static func reward_fly_spin_deg() -> float:
	return _rm_num("reward_fly_spin_deg", -720.0, 720.0)


## 飞行拖尾：光点数 / 透明度 / 单颗存活时长。
static func reward_trail_dots() -> int:
	return clampi(int(_rm_num("reward_trail_dots", 0.0, 24.0)), 0, 24)


static func reward_trail_alpha() -> float:
	return _rm_num("reward_trail_alpha", 0.0, 1.0)


static func reward_trail_sec() -> float:
	return _rm_num("reward_trail_sec", 0.05, 1.0)


## 飞牌落袋后停顿多久再自动关闭弹窗（让玩家看清牌堆 +1）。
static func reward_close_delay() -> float:
	return _rm_num("reward_close_delay", 0.0, 1.5)


## 牌堆图标落袋反馈：闪烁放大倍率 / 抖动像素 / 抖动时长。
static func reward_deck_flash_scale() -> float:
	return _rm_num("reward_deck_flash_scale", 1.0, 1.6)


static func reward_deck_shake_px() -> float:
	return _rm_num("reward_deck_shake_px", 0.0, 24.0)


static func reward_deck_shake_sec() -> float:
	return _rm_num("reward_deck_shake_sec", 0.04, 1.0)


## 查看子层：淡入时长 / 放大卡尺寸 / 大卡与迷你情报卡之间的间距。
static func reward_inspect_open_sec() -> float:
	return _rm_num("inspect_open_sec", 0.0, 0.6)


static func reward_inspect_card_size() -> Vector2:
	return Vector2(_rm_num("inspect_card_w", 160.0, 480.0), _rm_num("inspect_card_h", 260.0, 820.0))


static func reward_inspect_gap() -> float:
	return _rm_num("inspect_gap", 2.0, 80.0)


## 标题暗金（StS2 口径 #D9B55C）。
static func reward_title_color() -> Color:
	var v := String(_rm().get("title_color", "#D9B55C"))
	return Color(v) if v.begins_with("#") else Color("#D9B55C")


# ===========================================================================
# BATON_15B：大地图节点 / 行军虚线对比度（唯一真值 = juice_config.json 的 map_visual 段）
# 下面这些常量只是"文件缺字段时的兜底"，制作人改 JSON 即可，不需要动代码。
# ===========================================================================
const DEFAULT_MAP_ALPHA := {
	"available": 1.0, "reachable": 0.92, "completed": 0.92, "locked": 0.48, "boss": 0.97,
}
const DEFAULT_MAP_NODE_SIZE := 68.0
const DEFAULT_MAP_BOSS_SIZE := 100.0
const DEFAULT_MAP_ICON_SIDE := 54.0
const DEFAULT_MAP_BOSS_ICON_SIDE := 78.0
const DEFAULT_MAP_HOVER_SCALE := 1.18
const DEFAULT_MAP_PULSE_HZ := 1.15
const DEFAULT_MAP_PULSE_MIN := 0.52
## 大地图虚线（BATON_1：三层视觉权重 + 死路退到背景；单位一律 px）
const DEFAULT_MAP_ACTIVE_WIDTH := 2.6
const DEFAULT_MAP_ACTIVE_ALPHA := 0.9
const DEFAULT_MAP_REACHABLE_WIDTH := 1.8
const DEFAULT_MAP_REACHABLE_ALPHA := 0.28
const DEFAULT_MAP_WALKED_WIDTH := 3.0
const DEFAULT_MAP_WALKED_ALPHA := 0.85
const DEFAULT_MAP_LOCKED_WIDTH := 1.5
const DEFAULT_MAP_LOCKED_ALPHA := 0.14
const DEFAULT_MAP_DASH := 10.0
const DEFAULT_MAP_GAP := 8.0
## 微弧最大偏移（px）与端点留白：虚线绝不穿进节点图标，弧也不能"发飘"。
const DEFAULT_MAP_ARC_MAX := 10.0
const DEFAULT_MAP_END_PAD := 32.0
## 节点"圆盘半径"占方框边长的比例：`node_size=68` 时真正画出来的圆盘半径只有 ~22。
## 端点裁切必须按圆盘算，按方框算会多裁 12px/端，短线直接被整条吃掉。
const DEFAULT_MAP_NODE_INSET := 0.32
## 贴地墨影：偏移 (1.5,1.5)、透明度 = 主色 alpha × 0.45。
const DEFAULT_MAP_SHADOW_MUL := 0.45


static func map_visual() -> Dictionary:
	var mv: Variant = config().get("map_visual", {})
	return mv if mv is Dictionary else {}


static func map_num(key: String, fallback: float) -> float:
	var v: Variant = map_visual().get(key, null)
	if v == null:
		return fallback
	return float(v)


static func map_color(key: String, fallback: Color) -> Color:
	var v: Variant = map_visual().get(key, null)
	if v is String and not (v as String).is_empty():
		return Color.html(v as String)
	if v is Color:
		return v as Color
	return fallback


## `path_shadow_offset` 是二元数组 [dx, dy]；缺项就退回 fallback。
static func _map_offset(i: int, fallback: float) -> float:
	var v: Variant = map_visual().get("path_shadow_offset", null)
	if v is Array and (v as Array).size() > i:
		return float((v as Array)[i])
	return fallback


## 节点 5 态透明度（boss 恒 >= 0.95，不会被"锁定"压暗）。
static func map_alpha(state: String, boss: bool) -> float:
	if boss:
		return map_num("node_boss_alpha", float(DEFAULT_MAP_ALPHA["boss"]))
	return map_num("node_" + state + "_alpha", float(DEFAULT_MAP_ALPHA.get(state, 0.9)))


static func map_node_size(boss: bool) -> float:
	return map_num("node_boss_size" if boss else "node_size",
		DEFAULT_MAP_BOSS_SIZE if boss else DEFAULT_MAP_NODE_SIZE)


static func map_icon_side(boss: bool) -> float:
	return map_num("node_boss_icon_side" if boss else "node_icon_side",
		DEFAULT_MAP_BOSS_ICON_SIDE if boss else DEFAULT_MAP_ICON_SIDE)


static func map_hover_scale() -> float:
	return map_num("node_hover_scale", DEFAULT_MAP_HOVER_SCALE)


static func map_pulse_hz() -> float:
	return map_num("node_pulse_hz", DEFAULT_MAP_PULSE_HZ)


static func map_pulse_min() -> float:
	return map_num("node_pulse_min", DEFAULT_MAP_PULSE_MIN)


static func map_glow_color() -> Color:
	return map_color("node_glow_color", Color(0.941, 0.769, 0.416, 1.0))


## 图标色：available / boss 全彩；completed 微褪色；locked 去饱和压灰。
static func map_icon_tint(state: String, boss: bool) -> Color:
	var key := "node_tint_boss" if boss else "node_tint_" + state
	return map_color(key, Color(1, 1, 1, 1))


## 行军虚线的 4 类样式（活跃 / 未来可达 / 已走过 / 废线）。
static func map_path_style() -> Dictionary:
	return {
		"active_color": map_color("path_active_color", Color(0.165, 0.106, 0.063, 1.0)),
		"active_alpha": map_num("path_active_alpha", DEFAULT_MAP_ACTIVE_ALPHA),
		"active_width": map_num("path_active_width", DEFAULT_MAP_ACTIVE_WIDTH),
		"reachable_color": map_color("path_reachable_color", Color(0.42, 0.27, 0.125, 1.0)),
		"reachable_alpha": map_num("path_reachable_alpha", DEFAULT_MAP_REACHABLE_ALPHA),
		"reachable_width": map_num("path_reachable_width", DEFAULT_MAP_REACHABLE_WIDTH),
		"walked_color": map_color("path_walked_color", Color(0.788, 0.604, 0.231, 1.0)),
		"walked_alpha": map_num("path_walked_alpha", DEFAULT_MAP_WALKED_ALPHA),
		"walked_width": map_num("path_walked_width", DEFAULT_MAP_WALKED_WIDTH),
		"locked_color": map_color("path_locked_color", Color(0.165, 0.106, 0.063, 1.0)),
		"locked_alpha": map_num("path_locked_alpha", DEFAULT_MAP_LOCKED_ALPHA),
		"locked_width": map_num("path_locked_width", DEFAULT_MAP_LOCKED_WIDTH),
		"dash_length": map_num("path_dash_length", DEFAULT_MAP_DASH),
		"dash_gap": map_num("path_dash_gap", DEFAULT_MAP_GAP),
		# BATON_1：微弧 / 端点留白 / 已走实线 / 贴地墨影
		"arc_max": map_num("path_arc_max", DEFAULT_MAP_ARC_MAX),
		"end_padding": map_num("path_end_padding", DEFAULT_MAP_END_PAD),
		"node_inset": map_num("path_node_inset", DEFAULT_MAP_NODE_INSET),
		"walked_solid": bool(map_visual().get("path_walked_solid", true)),
		"shadow_color": map_color("path_shadow_color", Color(0.086, 0.071, 0.059, 1.0)),
		"shadow_alpha_mul": map_num("path_shadow_alpha_mul", DEFAULT_MAP_SHADOW_MUL),
		"shadow_dx": _map_offset(0, 1.5),
		"shadow_dy": _map_offset(1, 1.5),
		# 端点裁切要知道节点半径（与节点本身同一份口径，绝不另写一个数）
		"node_size": map_num("node_size", DEFAULT_MAP_NODE_SIZE),
		"node_boss_size": map_num("node_boss_size", DEFAULT_MAP_BOSS_SIZE),
		"layer_color": map_color("layer_number_color", Color(0.54, 0.42, 0.27, 1.0)),
		"layer_alpha": map_num("layer_number_alpha", 0.72),
	}


static func map_parchment_tint() -> Color:
	return map_color("parchment_tint", Color(1, 1, 1, 1))


static func map_vignette_strength() -> float:
	return map_num("vignette_strength", 0.62)


# ===========================================================================
# BATON_C：长卷轴画布 + StS2 风格地图画笔（2026-12-08）
# 唯一真值 = juice_config.json 的 map_canvas / map_draw 段；缺字段一律回落默认值。
# 这里只放观感与手感，地图拓扑 / 节点可达 / 层数仍然只认 Model 的 RunState。
# ===========================================================================
const DEFAULT_MAP_CANVAS := {
	"viewport_height_ratio": 1.85,
	"min_height_px": 1900.0,
	"max_height_px": 4200.0,
	"reference_viewport_height": 1080.0,
	"layer_spacing": 210.0,
	"column_spread": 0.92,
	"auto_center_ratio": 0.5,
	"scroll_smooth": 11.0,
}
const DEFAULT_MAP_DRAW := {
	"scroll_speed": 320.0,
	"right_drag_scale": 1.35,
	"drag_pan_scale": 1.0,
	"auto_center_ratio": 0.5,
	"pen_width": 5.0,
	"pen_edge_alpha": 0.30,
	"pen_edge_width_add": 5.0,
	"eraser_radius": 28.0,
	"min_point_step": 3.0,
	"drag_deadzone": 4.0,
}


static func _map_canvas() -> Dictionary:
	var d: Variant = config().get("map_canvas", {})
	return d if d is Dictionary else {}


static func _map_draw() -> Dictionary:
	var d: Variant = config().get("map_draw", {})
	return d if d is Dictionary else {}


static func map_canvas_num(key: String, lo: float, hi: float) -> float:
	var fallback := float(DEFAULT_MAP_CANVAS.get(key, 0.0))
	return clampf(float(_map_canvas().get(key, fallback)), lo, hi)


static func map_draw_num(key: String, lo: float, hi: float) -> float:
	var fallback := float(DEFAULT_MAP_DRAW.get(key, 0.0))
	return clampf(float(_map_draw().get(key, fallback)), lo, hi)


## 滚轮每格滚动的像素数（制作人可直接改 JSON）。
static func map_scroll_speed() -> float:
	return map_draw_num("scroll_speed", 40.0, 1200.0)


static func map_right_drag_scale() -> float:
	return map_draw_num("right_drag_scale", 0.2, 4.0)


static func map_drag_pan_scale() -> float:
	return map_draw_num("drag_pan_scale", 0.2, 4.0)


static func map_auto_center_ratio() -> float:
	return clampf(float(_map_draw().get("auto_center_ratio",
		_map_canvas().get("auto_center_ratio", 0.5))), 0.1, 0.9)


static func map_canvas_height(viewport_height: float, layers: int) -> float:
	var ref := map_canvas_num("reference_viewport_height", 480.0, 4320.0)
	var h := maxf(viewport_height, ref)
	var ratio := map_canvas_num("viewport_height_ratio", 1.0, 4.0)
	var by_ratio := h * ratio
	var by_layers := map_canvas_num("layer_spacing", 40.0, 600.0) * float(maxi(layers - 1, 1)) \
		+ 142.0
	var target := maxf(maxf(by_ratio, map_canvas_num("min_height_px", 480.0, 6000.0)), by_layers)
	return clampf(target, 480.0, map_canvas_num("max_height_px", 600.0, 12000.0))


static func map_column_spread() -> float:
	return map_canvas_num("column_spread", 0.4, 1.0)


static func map_scroll_smooth() -> float:
	return map_canvas_num("scroll_smooth", 1.0, 30.0)


## StS2 风格「联盟蓝」画笔色（蓝金配色，默认 #4DA6FF）。
static func map_pen_color() -> Color:
	var v := String(_map_draw().get("pen_color", "#4DA6FF"))
	return Color(v) if v.begins_with("#") else Color("#4DA6FF")


static func map_pen_width() -> float:
	return map_draw_num("pen_width", 1.0, 24.0)


static func map_pen_edge_alpha() -> float:
	return map_draw_num("pen_edge_alpha", 0.0, 1.0)


static func map_pen_edge_width_add() -> float:
	return map_draw_num("pen_edge_width_add", 0.0, 32.0)


static func map_eraser_radius() -> float:
	return map_draw_num("eraser_radius", 4.0, 120.0)


static func map_min_point_step() -> float:
	return map_draw_num("min_point_step", 0.5, 40.0)


static func map_drag_deadzone() -> float:
	return map_draw_num("drag_deadzone", 0.0, 40.0)


static func map_draw_style() -> Dictionary:
	return {
		"pen_color": map_pen_color(),
		"pen_width": map_pen_width(),
		"pen_edge_alpha": map_pen_edge_alpha(),
		"pen_edge_width_add": map_pen_edge_width_add(),
	}


# ===========================================================================
# BATON_B / BATON_F_FIX2：升星白闪 + 地面星徽（2026-12-08 / 2026-12-12）
#   白闪：2.5s 非阻塞**柔和呼吸**（默认 1.15Hz / 峰值 0.45 / 起落 0），
#         曲线 = 0.5 − 0.5·cos(t·2π·flash_hz)，尾部 tail_fade 平滑收束。
#   星徽：1★ 不画、2★ 银金 V、3★ 金五角星；尺寸/颜色/贴地抬升也在这里。
#   只读表现参数，不碰任何战斗数值。
# ===========================================================================
static func _star_flash() -> Dictionary:
	var d: Variant = config().get("star_flash", {})
	return d if d is Dictionary else {}


static func star_flash_duration() -> float:
	return clampf(float(_star_flash().get("star_flash_duration", 2.5)), 0.2, 8.0)


## 明暗呼吸频率（Hz）。现行键 `star_flash_flash_hz`；旧键 `star_flash_frequency` 兼容。
static func star_flash_frequency() -> float:
	var d := _star_flash()
	var hz: Variant = d.get("star_flash_flash_hz", d.get("star_flash_frequency", 1.15))
	return clampf(float(hz), 0.2, 40.0)


## 峰值叠加透明度。现行键 `star_flash_max_alpha`；旧键 `star_flash_peak_intensity` 兼容。
## 封顶 0.85，避免"一片白到看不见模型"；默认 0.45 = 柔和暖白高亮。
static func star_flash_max_alpha() -> float:
	var d := _star_flash()
	var a: Variant = d.get("star_flash_max_alpha", d.get("star_flash_peak_intensity", 0.45))
	return clampf(float(a), 0.0, 0.85)


## 兼容旧调用点：旧名 = 峰值透明度。
static func star_flash_peak_intensity() -> float:
	return star_flash_max_alpha()


## 谷值叠加透明度（默认 0.0 = 完全暗下，呼吸感来自 alpha 的 0↔峰值）。
static func star_flash_min_alpha() -> float:
	return clampf(float(_star_flash().get("star_flash_min_alpha", 0.0)), 0.0, 0.85)


## 结尾收束时长（秒）：最后这一小段把 alpha 平滑压到 0，避免"停在半亮突然消失"。
static func star_flash_tail_fade_sec() -> float:
	return clampf(float(_star_flash().get("star_flash_tail_fade_sec", 0.55)), 0.0,
		star_flash_duration())


static func star_flash_unit_stagger() -> float:
	return clampf(float(_star_flash().get("star_flash_unit_stagger", 0.03)), 0.0, 0.20)


static func star_flash_color() -> Color:
	return _color("star_flash", "star_flash_color", "#FFFFFF")


static func star_flash_emission_energy() -> float:
	return clampf(float(_star_flash().get("star_flash_emission_energy", 1.8)), 0.0, 4.0)


## 星级角标的**屏幕像素直径**（2026-12-12 BATON_F_FIX：改成画面右下角像素锚定，
## 尺寸不再是世界米 —— 拉远拉近都是同样清楚的一枚小徽章）。
## 2026-12-13 BATON_H1：统一再乘 `star_badge_scale`（0.60 = 缩小 40%），
## 数值全部收口在 juice_config.json，代码里不写死缩放。
static func star_badge_scale() -> float:
	return clampf(float(_star_flash().get("star_badge_scale", 1.0)), 0.3, 1.5)


static func star_badge_px_unit() -> float:
	return clampf(float(_star_flash().get("star_badge_px_unit", 30.0)) * star_badge_scale(), 6.0, 72.0)


static func star_badge_px_building() -> float:
	return clampf(float(_star_flash().get("star_badge_px_building", 36.0)) * star_badge_scale(), 6.0, 96.0)


## 角标相对实体身位的屏幕像素偏移（+x = 右，+y = 下）：默认落在**画面右下角**。
static func star_badge_offset_px() -> Vector2:
	var d := _star_flash()
	return Vector2(
		clampf(float(d.get("star_badge_offset_x_px", 18.0)), -80.0, 80.0),
		clampf(float(d.get("star_badge_offset_y_px", 10.0)), -80.0, 80.0))


static func star_badge_chevron_color() -> Color:
	return _color("star_flash", "star_badge_chevron_color", "#E8DDBE")


static func star_badge_star_color() -> Color:
	return _color("star_flash", "star_badge_star_color", "#F5D882")


static func star_badge_shadow_color() -> Color:
	return _color("star_flash", "star_badge_shadow_color", "#241C12")


# ===========================================================================
# BATON_D：状态徽章 / 施加迸发 / 地面状态环（全部读 juice_config.json）
# ===========================================================================
static func status_badge_px() -> float:
	return _num("status_ui", "badge_px", 28.0, 18.0, 40.0)


static func status_badge_gap() -> float:
	return _num("status_ui", "badge_gap", 4.0, 0.0, 16.0)


static func status_badge_max_per_column() -> int:
	return int(clampf(_num("status_ui", "badge_max_per_column", 4.0, 1.0, 8.0), 1.0, 8.0))


static func status_badge_base_color() -> Color:
	return _color("status_ui", "badge_base_color", "#16120F")


static func status_badge_rim_color(debuff: bool) -> Color:
	return _color("status_ui", "debuff_rim_color" if debuff else "buff_rim_color",
		"#E2564A" if debuff else "#7ED957")


static func status_badge_rim_width() -> int:
	return int(clampf(_num("status_ui", "badge_rim_width", 2.0, 1.0, 4.0), 1.0, 4.0))


static func status_badge_count_ratio() -> float:
	return _num("status_ui", "badge_count_size_ratio", 0.54, 0.3, 0.9)


static func status_badge_count_color() -> Color:
	return _color("status_ui", "badge_count_color", "#FFF3C4")


static func status_pop_from_scale() -> float:
	return _num("status_ui", "pop_from_scale", 1.6, 1.0, 2.4)


static func status_pop_in_sec() -> float:
	return _num("status_ui", "pop_in_sec", 0.18, 0.02, 1.0)


static func status_float_rise_px() -> float:
	return _num("status_ui", "float_rise_px", 26.0, 0.0, 120.0)


static func status_float_sec() -> float:
	return _num("status_ui", "float_sec", 0.72, 0.1, 2.0)


static func status_float_size() -> int:
	return int(clampf(_num("status_ui", "float_size", 17.0, 10.0, 40.0), 10.0, 40.0))


static func status_float_outline() -> int:
	return int(clampf(_num("status_ui", "float_outline", 4.0, 0.0, 10.0), 0.0, 10.0))


static func status_enemy_rail_gap() -> float:
	return _num("status_ui", "enemy_rail_gap", 6.0, 0.0, 40.0)


static func status_player_rail_gap() -> float:
	return _num("status_ui", "player_rail_top_gap", 2.0, 0.0, 20.0)


static func status_card_badge_px() -> float:
	return _num("status_ui", "card_badge_px", 22.0, 14.0, 34.0)


static func status_stat_color(value: float, base: float) -> Color:
	if value > base + 1e-6:
		return _color("status_ui", "stat_boost_color", "#7ED957")
	if value < base - 1e-6:
		return _color("status_ui", "stat_drop_color", "#E2564A")
	return _color("status_ui", "stat_neutral_color", "#F0E6D2")


static func status_fx_duration() -> float:
	return _num("status_fx", "duration", 0.5, 0.1, 2.0)


static func status_fx_radius() -> float:
	return _num("status_fx", "radius", 46.0, 10.0, 160.0)


static func status_fx_particles() -> int:
	return int(clampf(_num("status_fx", "particles", 10.0, 0.0, 40.0), 0.0, 40.0))


static func status_fx_particle_size() -> float:
	return _num("status_fx", "particle_size", 3.2, 1.0, 10.0)


static func status_fx_ring_width() -> float:
	return _num("status_fx", "ring_width", 2.0, 0.5, 6.0)


static func status_fx_ring_alpha() -> float:
	return _num("status_fx", "ring_alpha", 0.85, 0.0, 1.0)


static func status_fx_shards() -> int:
	return int(clampf(_num("status_fx", "shard_count", 7.0, 0.0, 24.0), 0.0, 24.0))


static func status_fx_shard_speed() -> float:
	return _num("status_fx", "shard_speed", 92.0, 10.0, 300.0)


static func status_fx_bolts() -> int:
	return int(clampf(_num("status_fx", "bolt_count", 5.0, 0.0, 16.0), 0.0, 16.0))


static func status_fx_bolt_span() -> float:
	return _num("status_fx", "bolt_span", 34.0, 4.0, 120.0)


static func status_fx_coil_turns() -> float:
	return _num("status_fx", "coil_turns", 2.2, 0.5, 6.0)


static func status_fx_mist() -> int:
	return int(clampf(_num("status_fx", "mist_puffs", 8.0, 0.0, 24.0), 0.0, 24.0))


static func status_color(kind: String, fallback: String = "#FFFFFF") -> Color:
	return _color("status_fx", kind + "_color", fallback)


static func status_ring_cycle_seconds() -> float:
	return _num("status_ring", "status_ring_cycle_seconds", 1.2, 0.2, 10.0)


static func status_ring_radius(outer: bool) -> float:
	return _num("status_ring", "outer_radius_m" if outer else "inner_radius_m",
		0.74 if outer else 0.40, 0.1, 4.0)


static func status_ring_width() -> float:
	return _num("status_ring", "ring_width_m", 0.05, 0.01, 0.4)


static func status_ring_alpha(outer: bool) -> float:
	return _num("status_ring", "outer_alpha" if outer else "inner_alpha",
		0.75 if outer else 0.85, 0.0, 1.0)


static func status_ring_pulse_hz() -> float:
	return _num("status_ring", "pulse_hz", 1.6, 0.0, 8.0)


static func status_ring_pulse_min() -> float:
	return _num("status_ring", "pulse_min", 0.55, 0.0, 1.0)


static func status_ring_color(kind: String, fallback: String = "#FFFFFF") -> Color:
	return _color("status_ring", kind + "_color", fallback)


# ===========================================================================
# 2026-12-13 BATON_H1：战后累积伤害跳字 / 连珠加速 / 终结延迟退场
#   全部读 juice_config.json 的 settlement_cumulative 段；脚本里一个数都不写死。
#   注意：这里只放**表现**旋钮，分配点数 / 溢出判定 / 扣血仍只认 Model。
# ===========================================================================
static func settlement_cum_label_offset_y() -> float:
	return _num("settlement_cumulative", "label_offset_y_px", 118.0, 0.0, 400.0)


static func settlement_cum_label_width() -> float:
	return _num("settlement_cumulative", "label_width_px", 220.0, 60.0, 480.0)


static func settlement_cum_base_font_size() -> int:
	return int(clampf(_num("settlement_cumulative", "label_base_font_size", 44.0, 12.0, 120.0), 12.0, 120.0))


static func settlement_cum_overkill_font_size() -> int:
	return int(clampf(_num("settlement_cumulative", "label_overkill_font_size", 68.0, 12.0, 160.0), 12.0, 160.0))


## 溢出段从"刚过初始血量"到"字号/颜色吃满"需要多砸几颗光团。
static func settlement_cum_overkill_ramp() -> float:
	return _num("settlement_cumulative", "label_overkill_ramp", 14.0, 1.0, 60.0)


static func settlement_cum_base_color() -> Color:
	return _color("settlement_cumulative", "label_base_color", "#FF5A46")


static func settlement_cum_overkill_color() -> Color:
	return _color("settlement_cumulative", "label_overkill_color", "#8E0C14")


static func settlement_cum_base_outline_color() -> Color:
	return _color("settlement_cumulative", "label_base_outline_color", "#2A0A06")


static func settlement_cum_overkill_outline_color() -> Color:
	return _color("settlement_cumulative", "label_overkill_outline_color", "#100608")


static func settlement_cum_base_outline_size() -> int:
	return int(clampf(_num("settlement_cumulative", "label_base_outline_size", 8.0, 0.0, 40.0), 0.0, 40.0))


static func settlement_cum_overkill_outline_size() -> int:
	return int(clampf(_num("settlement_cumulative", "label_overkill_outline_size", 14.0, 0.0, 48.0), 0.0, 48.0))


static func settlement_cum_punch_scale() -> float:
	return _num("settlement_cumulative", "punch_scale", 1.25, 1.0, 2.0)


static func settlement_cum_punch_overkill_bonus() -> float:
	return _num("settlement_cumulative", "punch_overkill_bonus", 0.18, 0.0, 0.6)


static func settlement_cum_punch_sec() -> float:
	return _num("settlement_cumulative", "punch_sec", 0.11, 0.02, 0.6)


static func settlement_cum_shake_base_amp() -> float:
	return _num("settlement_cumulative", "shake_base_amp", 3.0, 0.0, 30.0)


static func settlement_cum_shake_overkill_bonus_amp() -> float:
	return _num("settlement_cumulative", "shake_overkill_bonus_amp", 10.0, 0.0, 40.0)


static func settlement_cum_burst_base_particles() -> int:
	return int(clampf(_num("settlement_cumulative", "burst_base_particles", 8.0, 0.0, 48.0), 0.0, 48.0))


static func settlement_cum_burst_overkill_bonus_particles() -> int:
	return int(clampf(_num("settlement_cumulative", "burst_overkill_bonus_particles", 16.0, 0.0, 48.0), 0.0, 48.0))


## 本波最后一颗光团撞完后，定格看最终大数字的停顿（任务单指定 0.22s）。
static func settlement_cum_final_hold_sec() -> float:
	return _num("settlement_cumulative", "final_hold_sec", 0.22, 0.0, 2.0)


static func settlement_cum_fade_out_sec() -> float:
	return _num("settlement_cumulative", "fade_out_sec", 0.18, 0.0, 2.0)


## 连珠加速：前 N 颗按 start 间隔，之后逐颗缩短到 end（任务单 0.14 → 0.045）。
static func settlement_volley_accelerate_after() -> int:
	return int(clampf(_num("settlement_cumulative", "volley_accelerate_after", 5.0, 1.0, 40.0), 1.0, 40.0))


static func settlement_volley_stagger_start_sec() -> float:
	return _num("settlement_cumulative", "volley_stagger_start_sec", 0.14, 0.01, 0.5)


static func settlement_volley_stagger_end_sec() -> float:
	return _num("settlement_cumulative", "volley_stagger_end_sec", 0.045, 0.005, 0.5)


## 连珠加速曲线的每颗衰减比（越小 = 越快压到 end 间隔）。
static func settlement_volley_accel_decay() -> float:
	return _num("settlement_cumulative", "volley_accel_decay", 0.55, 0.05, 0.99)


# ===========================================================================
# 2026-12-13 BATON_H1：战前镜头巡礼 + 战斗取景（全部观感旋钮）
# ===========================================================================
static func battle_intro_enabled() -> bool:
	var v: Variant = _section("battle_intro").get("enabled", true)
	return bool(v)


static func battle_intro_player_hold_sec() -> float:
	return _num("battle_intro", "player_hold_sec", 0.70, 0.0, 5.0)


static func battle_intro_pan_to_enemy_sec() -> float:
	return _num("battle_intro", "pan_to_enemy_sec", 0.55, 0.05, 3.0)


static func battle_intro_enemy_hold_sec() -> float:
	return _num("battle_intro", "enemy_hold_sec", 0.70, 0.0, 5.0)


static func battle_intro_pan_back_sec() -> float:
	return _num("battle_intro", "pan_back_sec", 0.55, 0.05, 3.0)


static func battle_intro_battle_settle_sec() -> float:
	return _num("battle_intro", "battle_settle_sec", 0.45, 0.05, 3.0)


static func battle_intro_zoom() -> float:
	return _num("battle_intro", "intro_zoom", 0.84, 0.5, 1.2)


static func battle_intro_pan_ease_power() -> float:
	return _num("battle_intro", "pan_ease_power", 3.0, 1.0, 6.0)


## 移镜进度到哪一拍放敌方空降（0.68 = 镜头快到位时砸下，到位即落地）。
static func battle_intro_enemy_drop_ratio() -> float:
	return _num("battle_intro", "enemy_drop_pan_ratio", 0.68, 0.2, 1.0)


static func battle_intro_skip_grace_sec() -> float:
	return _num("battle_intro", "skip_grace_sec", 0.12, 0.0, 1.0)


## 标准机位在几何解之上轻微后退的倍率（1.05~1.08 = 任务单的 5%~8%）。
static func battle_framing_dist_scale() -> float:
	return _num("battle_framing", "dist_scale", 1.06, 1.0, 1.30)


## 塔顶探针高度（米）。
static func battle_framing_tower_top_height() -> float:
	return _num("battle_framing", "tower_top_height_m", 7.2, 1.0, 16.0)


## 塔顶距屏幕四边的最小安全边距（占屏比；0.05 = 5%）。
static func battle_framing_tower_safe_margin() -> float:
	return _num("battle_framing", "tower_safe_margin", 0.05, 0.0, 0.20)


## 我方后排塔群在包络框后方的额外呼吸（米，含塔底座半径）。
static func battle_framing_tower_rear_pad() -> float:
	return _num("battle_framing", "tower_rear_pad_m", 1.6, 0.0, 8.0)


## 敌方前排塔群的纵深（米，从敌线向战场中心）。
static func battle_framing_tower_enemy_depth() -> float:
	return _num("battle_framing", "tower_enemy_depth_m", 3.0, 0.0, 12.0)


# ===========================================================================
# 2026-12-13 BATON_H2：全局弯曲箭头横幅 / 卡名颜色规范 / 虚幻锻锤升级 / 只读地图 / 事件悬停
#   全部读 juice_config.json；脚本里不写死任何观感数字或颜色。
# ===========================================================================
static func proceed_arrow_size() -> Vector2:
	return Vector2(
		_num("run_proceed_arrow", "width", 300.0, 120.0, 640.0),
		_num("run_proceed_arrow", "height", 88.0, 40.0, 200.0))


static func proceed_arrow_curve() -> float:
	return _num("run_proceed_arrow", "curve_px", 9.0, 0.0, 40.0)


static func proceed_arrow_head_width() -> float:
	return _num("run_proceed_arrow", "head_width", 44.0, 12.0, 120.0)


static func proceed_arrow_border_width() -> float:
	return _num("run_proceed_arrow", "border_width", 2.0, 0.5, 6.0)


static func proceed_arrow_font_size() -> int:
	return int(clampf(_num("run_proceed_arrow", "font_size", 25.0, 10.0, 48.0), 10.0, 48.0))


static func proceed_arrow_hover_shift() -> float:
	return _num("run_proceed_arrow", "hover_shift_px", 6.0, 0.0, 24.0)


static func proceed_arrow_hover_brighten() -> float:
	return _num("run_proceed_arrow", "hover_brighten", 0.22, 0.0, 0.8)


static func proceed_arrow_hover_sec() -> float:
	return _num("run_proceed_arrow", "hover_sec", 0.12, 0.0, 0.6)


static func proceed_arrow_press_scale() -> float:
	return _num("run_proceed_arrow", "press_scale", 0.965, 0.85, 1.0)


static func proceed_arrow_press_sec() -> float:
	return _num("run_proceed_arrow", "press_sec", 0.07, 0.0, 0.4)


static func proceed_arrow_release_sec() -> float:
	return _num("run_proceed_arrow", "release_sec", 0.14, 0.0, 0.6)


static func proceed_arrow_fill_color() -> Color:
	return _color("run_proceed_arrow", "fill_color", "#1A1410")


static func proceed_arrow_fill_alpha() -> float:
	return _num("run_proceed_arrow", "fill_alpha", 0.94, 0.0, 1.0)


static func proceed_arrow_inner_fill_alpha() -> float:
	return _num("run_proceed_arrow", "inner_fill_alpha", 0.35, 0.0, 1.0)


static func proceed_arrow_border_color() -> Color:
	return _color("run_proceed_arrow", "border_color", "#D9A83F")


static func proceed_arrow_glow_color() -> Color:
	return _color("run_proceed_arrow", "glow_color", "#F4D07A")


static func proceed_arrow_text_color() -> Color:
	return _color("run_proceed_arrow", "text_color", "#F6E9C8")


static func proceed_arrow_disabled_alpha() -> float:
	return _num("run_proceed_arrow", "disabled_alpha", 0.42, 0.05, 1.0)


## 卡牌名称：未升级 = 纯白；已升级 = 翠绿（`#5CE65C`）。
static func card_name_base_color() -> Color:
	return _color("card_name", "base_color", "#FFFFFF")


static func card_name_upgraded_color() -> Color:
	return _color("card_name", "upgraded_color", "#5CE65C")


## 升级后发生变动的数值（描述里的数字）用同一支翠绿。
static func card_upgraded_value_color() -> Color:
	return _color("card_name", "upgraded_value_color", "#5CE65C")


static func upgrade_card_size() -> Vector2:
	return Vector2(
		_num("card_upgrade_effect", "card_w", 200.0, 120.0, 320.0),
		_num("card_upgrade_effect", "card_h", 326.0, 180.0, 520.0))


static func upgrade_card_scale() -> float:
	return _num("card_upgrade_effect", "card_scale", 1.25, 1.0, 1.8)


static func upgrade_center_sec() -> float:
	return _num("card_upgrade_effect", "center_sec", 0.16, 0.04, 1.0)


static func upgrade_card_enter_scale() -> float:
	return _num("card_upgrade_effect", "card_enter_scale", 0.8, 0.4, 1.0)


static func upgrade_morph_punch_scale() -> float:
	return _num("card_upgrade_effect", "morph_punch_scale", 1.06, 1.0, 1.3)


static func upgrade_morph_flash_color() -> Color:
	return _color("card_upgrade_effect", "morph_flash_color", "#D9FFD2")


static func upgrade_morph_flash_gain() -> float:
	return _num("card_upgrade_effect", "morph_flash_gain", 1.35, 1.0, 2.0)


static func upgrade_dissolve_sec() -> float:
	return _num("card_upgrade_effect", "dissolve_sec", 0.16, 0.02, 0.8)


static func upgrade_dissolve_scale() -> float:
	return _num("card_upgrade_effect", "dissolve_scale", 1.35, 1.0, 3.0)


static func upgrade_strike_count() -> int:
	return int(clampf(_num("card_upgrade_effect", "strike_count", 3.0, 1.0, 6.0), 1.0, 6.0))


static func upgrade_windup_sec() -> float:
	return _num("card_upgrade_effect", "windup_sec", 0.10, 0.02, 0.6)


static func upgrade_slam_sec() -> float:
	return _num("card_upgrade_effect", "slam_sec", 0.07, 0.02, 0.4)


static func upgrade_impact_pause_sec() -> float:
	return _num("card_upgrade_effect", "impact_pause_sec", 0.03, 0.0, 0.3)


static func upgrade_hold_sec() -> float:
	return _num("card_upgrade_effect", "hold_sec", 0.35, 0.1, 1.5)


static func upgrade_fly_sec() -> float:
	return _num("card_upgrade_effect", "fly_sec", 0.18, 0.05, 0.8)


static func upgrade_fly_end_scale() -> float:
	return _num("card_upgrade_effect", "fly_end_scale", 0.14, 0.02, 0.9)


## 演出总时长（供自检断言落在 1.1s ~ 1.3s；点击加速只改回放，不改这个标称值）。
static func upgrade_total_sec() -> float:
	return upgrade_center_sec() \
		+ float(upgrade_strike_count()) * (upgrade_windup_sec() + upgrade_slam_sec()
			+ upgrade_impact_pause_sec()) \
		+ upgrade_hold_sec() + upgrade_fly_sec()


static func upgrade_dim_alpha() -> float:
	return _num("card_upgrade_effect", "dim_alpha", 0.74, 0.0, 1.0)


static func upgrade_blur_radius() -> float:
	return _num("card_upgrade_effect", "blur_radius", 2.4, 0.0, 12.0)


static func upgrade_blur_samples() -> int:
	return int(clampf(_num("card_upgrade_effect", "blur_samples", 8.0, 1.0, 24.0), 1.0, 24.0))


static func upgrade_hammer_glow_color() -> Color:
	return _color("card_upgrade_effect", "hammer_glow_color", "#BFD8FF")


static func upgrade_hammer_edge_color() -> Color:
	return _color("card_upgrade_effect", "hammer_edge_color", "#F2D48A")


static func upgrade_hammer_alpha() -> float:
	return _num("card_upgrade_effect", "hammer_alpha", 0.86, 0.1, 1.0)


static func upgrade_hammer_scale() -> float:
	return _num("card_upgrade_effect", "hammer_scale", 1.0, 0.4, 2.0)


static func upgrade_hammer_offset() -> Vector2:
	var arr: Variant = _section("card_upgrade_effect").get("hammer_offset", [118.0, -120.0])
	if arr is Array and (arr as Array).size() >= 2:
		return Vector2(float((arr as Array)[0]), float((arr as Array)[1]))
	return Vector2(118.0, -120.0)


static func upgrade_hammer_windup_deg() -> float:
	return _num("card_upgrade_effect", "hammer_windup_deg", -38.0, -80.0, 0.0)


static func upgrade_hammer_slam_deg() -> float:
	return _num("card_upgrade_effect", "hammer_slam_deg", 18.0, 0.0, 60.0)


static func upgrade_spark_count() -> int:
	return int(clampf(_num("card_upgrade_effect", "spark_count", 11.0, 0.0, 40.0), 0.0, 40.0))


static func upgrade_spark_color() -> Color:
	return _color("card_upgrade_effect", "spark_color", "#FFB454")


static func upgrade_spark_sec() -> float:
	return _num("card_upgrade_effect", "spark_sec", 0.38, 0.05, 1.5)


static func upgrade_spark_speed() -> float:
	return _num("card_upgrade_effect", "spark_speed", 210.0, 20.0, 600.0)


static func upgrade_spark_size() -> float:
	return _num("card_upgrade_effect", "spark_size", 4.0, 1.0, 14.0)


static func upgrade_shake_px() -> float:
	return _num("card_upgrade_effect", "shake_px", 5.0, 0.0, 24.0)


static func upgrade_shake_sec() -> float:
	return _num("card_upgrade_effect", "shake_sec", 0.06, 0.01, 0.3)


static func upgrade_accel_scale() -> float:
	return _num("card_upgrade_effect", "accel_scale", 3.0, 1.2, 10.0)


static func upgrade_title_flash_sec() -> float:
	return _num("card_upgrade_effect", "title_flash_sec", 0.22, 0.05, 1.0)


static func map_overlay_dim_alpha() -> float:
	return _num("run_map_overlay", "dim_alpha", 0.68, 0.0, 0.98)


static func map_overlay_margin() -> float:
	return _num("run_map_overlay", "margin_px", 36.0, 0.0, 200.0)


static func map_overlay_width_ratio() -> float:
	return _num("run_map_overlay", "width_ratio", 0.92, 0.4, 1.0)


static func map_overlay_height_ratio() -> float:
	return _num("run_map_overlay", "height_ratio", 0.86, 0.4, 1.0)


static func map_overlay_open_sec() -> float:
	return _num("run_map_overlay", "open_sec", 0.14, 0.0, 0.8)


static func map_overlay_close_sec() -> float:
	return _num("run_map_overlay", "close_sec", 0.12, 0.0, 0.8)


static func event_tip_card_size() -> Vector2:
	return Vector2(
		_num("run_event_tip", "card_w", 176.0, 100.0, 260.0),
		_num("run_event_tip", "card_h", 300.0, 160.0, 440.0))


static func event_tip_gap() -> float:
	return _num("run_event_tip", "gap", 14.0, 0.0, 60.0)


static func event_tip_pad() -> float:
	return _num("run_event_tip", "pad", 12.0, 0.0, 48.0)


static func event_tip_max_width() -> float:
	return _num("run_event_tip", "max_width", 560.0, 200.0, 1200.0)


static func event_tip_screen_margin() -> float:
	return _num("run_event_tip", "screen_margin", 16.0, 0.0, 120.0)


static func event_tip_fade_sec() -> float:
	return _num("run_event_tip", "fade_sec", 0.10, 0.0, 0.6)


static func event_tip_title_size() -> int:
	return int(clampf(_num("run_event_tip", "title_size", 16.0, 8.0, 36.0), 8.0, 36.0))


static func event_tip_body_size() -> int:
	return int(clampf(_num("run_event_tip", "body_size", 15.0, 8.0, 32.0), 8.0, 32.0))


static func event_tip_card_col_max() -> int:
	return int(clampf(_num("run_event_tip", "card_col_max", 2.0, 1.0, 4.0), 1.0, 4.0))


# ===========================================================================
# BATON_I-1：结算瞄准虚线 / 光团随机落点 / 鞭尸四段 / 实时人口反馈
#   全部是观感旋钮：真值在 `juice_config.json` 的 aim_line / landing / death_stage /
#   pop_live 四块；缺字段一律回落本文件的默认值（绝不 push_error 刷屏）。
# ===========================================================================
static func aim_line_color() -> Color:
	return _color("aim_line", "color", "#F2D287")


static func aim_line_width() -> float:
	return clampf(float(_section("aim_line").get("width", 1.9)), 0.5, 6.0)


static func aim_line_dash_px() -> float:
	return clampf(float(_section("aim_line").get("dash_px", 12.0)), 2.0, 40.0)


static func aim_line_gap_px() -> float:
	return clampf(float(_section("aim_line").get("gap_px", 9.0)), 1.0, 40.0)


static func aim_line_flow_hz() -> float:
	return clampf(float(_section("aim_line").get("flow_hz", 1.15)), 0.0, 6.0)


static func aim_line_arc_px() -> float:
	return clampf(float(_section("aim_line").get("arc_px", 34.0)), -120.0, 160.0)


static func aim_line_glow_alpha() -> float:
	return clampf(float(_section("aim_line").get("glow_alpha", 0.20)), 0.0, 0.6)


static func aim_fade_sec() -> float:
	return clampf(float(_section("aim_line").get("fade_sec", 0.26)), 0.02, 1.5)


## 光团落点：距头像中心的半径比例（相对头像半径）。任务单：65% ~ 75%。
static func landing_radius_min_ratio() -> float:
	return clampf(float(_section("landing").get("radius_min_ratio", 0.65)), 0.0, 1.0)


static func landing_radius_max_ratio() -> float:
	return clampf(float(_section("landing").get("radius_max_ratio", 0.75)), 0.0, 1.0)


## 溢出段里有多大比例的光团定向砸向「战败」文本包围盒。
static func landing_text_hit_ratio() -> float:
	return clampf(float(_section("landing").get("text_hit_ratio", 0.35)), 0.0, 1.0)


static func death_lethal_hitstop_sec() -> float:
	return clampf(float(_section("death_stage").get("lethal_hitstop_sec", 0.16)), 0.0, 0.6)


static func death_lethal_ripple_sec() -> float:
	return clampf(float(_section("death_stage").get("lethal_ripple_sec", 0.30)), 0.05, 1.2)


static func death_lethal_ripple_scale() -> float:
	return clampf(float(_section("death_stage").get("lethal_ripple_scale", 2.6)), 0.6, 5.0)


static func death_stamp_font_size() -> int:
	return int(clampf(float(_section("death_stage").get("stamp_font_size", 46.0)), 16.0, 96.0))


static func death_stamp_sec() -> float:
	return clampf(float(_section("death_stage").get("stamp_sec", 0.22)), 0.05, 1.0)


static func death_crack_per_stage() -> int:
	return int(clampf(float(_section("death_stage").get("crack_per_stage", 3.0)), 1.0, 12.0))


static func death_crack_max_stage() -> int:
	return int(clampf(float(_section("death_stage").get("crack_max_stage", 3.0)), 1.0, 6.0))


static func death_crack_hits_per_level() -> int:
	return int(clampf(float(_section("death_stage").get("crack_hits_per_level", 2.0)), 1.0, 8.0))


static func death_shard_min() -> int:
	return int(clampf(float(_section("death_stage").get("shard_min", 12.0)), 4.0, 24.0))


static func death_shard_max() -> int:
	return int(clampf(float(_section("death_stage").get("shard_max", 16.0)), 4.0, 32.0))


static func death_shard_life_sec() -> float:
	return clampf(float(_section("death_stage").get("shard_life_sec", 0.62)), 0.1, 2.0)


static func death_shard_speed() -> float:
	return clampf(float(_section("death_stage").get("shard_speed", 190.0)), 20.0, 600.0)


static func death_shard_gravity() -> float:
	return clampf(float(_section("death_stage").get("shard_gravity", 520.0)), 0.0, 2000.0)


static func death_final_freeze_sec() -> float:
	return clampf(float(_section("death_stage").get("final_freezeframe_sec", 0.18)), 0.0, 1.0)


## 实时人口：阵亡那一下的暗红闪 + 微缩弹跳。
static func pop_flash_color() -> Color:
	return _color("pop_live", "flash_color", "#FF5242")


static func pop_flash_alpha() -> float:
	return clampf(float(_section("pop_live").get("flash_alpha", 0.55)), 0.0, 1.0)


static func pop_flash_sec() -> float:
	return clampf(float(_section("pop_live").get("flash_sec", 0.22)), 0.02, 1.0)


static func pop_punch_scale() -> float:
	return clampf(float(_section("pop_live").get("punch_scale", 1.14)), 1.0, 1.8)


static func pop_punch_sec() -> float:
	return clampf(float(_section("pop_live").get("punch_sec", 0.16)), 0.02, 0.6)


static func av() -> Dictionary:
	return config().av01

## BATON_05A：阶段/场景转场黑幕参数（缺字段由场景脚本回落 @export 默认值）。
static func transition_cfg() -> Dictionary:
	return _section("transition")

## BATON_05A：战斗期保留手牌折叠横带参数（scale / step_px / bottom_inset / alpha / fold_sec / restore_sec）。
static func hand_fold() -> Dictionary:
	return _section("hand_fold")


static func audio_mix() -> Dictionary:
	return config().audio
