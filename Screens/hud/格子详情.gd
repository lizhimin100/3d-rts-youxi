extends PanelContainer
## 职责：**规划期「格子悬停详情」**（2026-12-04 BATON_04 重做：大字 · 三层信息）
## 属于：Screens/hud（独立可编辑 .tscn，暖黑暗金母版）
##
## 三层信息，从大到小（多余的样板句一律删掉，玩家扫一眼就能读完）：
##   ① 头部  —— 建筑名 + 星级徽记（`兵营 ★★`），26px 金色加粗
##   ② 高亮  —— 一句话说明，直接读 `Content/i18n/ui.csv` 的 `building.<id>.tip`
##              （数据工作台「建筑 Buildings」页可改；支持 {hp}/{armor}/{units_add} 变量）
##   ③ 实时  —— **只在 >0 时出现**：空间加成层数 / 每张征召 +N 人 / 远程射程 +N /
##              待命 N 人 / 叠打 n/2
##
## 纪律：
##   · 文案全部走 I18n（tile.* / building.*.tip）；本浮窗没有按钮、没有任何写操作；
##   · 字号 / 宽度 / 行距 / 矮屏补偿全部是 @export（Inspector 可调），脚本里不许写死；
##   · 1920×1080 与 1600×720 共用同一套版式：矮屏按 small_screen_boost 放大字号，
##     因为 canvas_items 拉伸下 720p 的物理像素更少（不补偿就会"看不清"）。

@export_group("Layout")
## 面板宽度（像素）。标题/说明都按这个宽度换行 —— 悬停换格时宽度不跳。
@export var max_width: float = 420.0
## 建筑名字号。
@export var title_font_size: int = 26
## 星级徽记字号。
@export var star_font_size: int = 22
## 一句话说明字号。
@export var tip_font_size: int = 18
## 实时数值行字号。
@export var stat_font_size: int = 15
## 行间距（VBox separation）。
@export var line_spacing: int = 7
## 矮屏阈值：视口高度低于它 → 字号乘 small_screen_boost。
@export var small_screen_height: float = 960.0
## 矮屏字号放大系数（1600×720 的物理像素补偿）。
@export var small_screen_boost: float = 1.12
@export_group("Content")
## 显示坐标行（T8 · 3列2行）。默认关：玩家看格子不需要坐标。
@export var show_coordinates: bool = false

const _GOLD := Color(0.851, 0.71, 0.361, 1.0)
const _DIM := Color(0.62, 0.6, 0.54, 1.0)
## CAMP_REFORGE_05B：支援关系排版（与连环说明共用同一份，只读 Model 结构化结果）
const TooltipData := preload("res://Screens/hud/TooltipData.gd")

@onready var _body: VBoxContainer = $Inner/Body
@onready var _title: Label = %TileTitle
@onready var _stars: Label = %TileStars
@onready var _tip: Label = %TileTip
@onready var _stats: VBoxContainer = %TileStats

var _open := false
var _bold: FontVariation
var _last_layout := Vector2.ZERO


func _ready() -> void:
	visible = false
	_open = false
	_bold = FontVariation.new()
	_bold.base_font = _title.get_theme_font("font")
	_bold.variation_embolden = 0.55
	_title.add_theme_font_override("font", _bold)
	_apply_style()


## 字号 / 宽度 / 行距统一在这里落到控件上（每次 show_info 也会调一次：
## 视口可能在运行中被改大小，矮屏补偿要跟着变）。
func _apply_style() -> void:
	var s := style_for_height(_effective_height())
	_title.add_theme_font_size_override("font_size", int(s["title"]))
	_stars.add_theme_font_size_override("font_size", int(s["star"]))
	_tip.add_theme_font_size_override("font_size", int(s["tip"]))
	for lb in _stat_labels():
		lb.add_theme_font_size_override("font_size", int(s["stat"]))
	_body.add_theme_constant_override("separation", line_spacing)
	var w := float(s["width"])
	custom_minimum_size = Vector2(w, 0)
	_body.custom_minimum_size = Vector2(w - 30.0, 0)
	_tip.custom_minimum_size = Vector2(w - 30.0, 0)
	_last_layout = get_viewport_rect().size


## **纯函数**：给定视口高度，算出这一版真正会用的字号与宽度。
## 自检 / 截图核对直接读它（1600×720 的 boost 必须是可验证的，而不是"看起来变大了一点"）。
func style_for_height(h: float) -> Dictionary:
	var boost := small_screen_boost if h > 0.0 and h < small_screen_height else 1.0
	return {
		"boost": boost,
		"width": maxf(max_width, 200.0),
		"title": int(round(float(title_font_size) * boost)),
		"star": int(round(float(star_font_size) * boost)),
		"tip": int(round(float(tip_font_size) * boost)),
		"stat": int(round(float(stat_font_size) * boost)),
	}


## 判断"屏幕矮不矮"要用**窗口物理高度**，不能只看视口：
## canvas_items + aspect=expand 下 1600×720 的视口高度仍是 1080（宽边被撑开），
## 只看视口就永远拿不到 boost —— 而 720p 的物理像素确实更少（26 → 17 px）。
func _effective_height() -> float:
	var vp_h := get_viewport_rect().size.y
	var win_h := float(DisplayServer.window_get_size().y)
	if win_h > 0.0 and win_h < vp_h:
		return win_h
	return vp_h


func is_open() -> bool:
	return _open


## info = ModelBridge CampaignTileInfo；screen_pos = 格子中心的屏幕坐标（浮窗尽量贴着它）。
## vars = 这栋建筑的模板变量（units.json / planning.json 的当前数值），给 building.<id>.tip 用。
func show_info(info: Dictionary, screen_pos: Vector2, vars: Dictionary = {}) -> void:
	if info.is_empty() or not bool(info.get("ok", false)):
		hide_info()
		return
	_apply_style()

	var bid := String(info.get("building", ""))
	var empty := bool(info.get("empty", true))
	var star := int(info.get("star", 0))

	# ① 头部：建筑名 + 星级徽记
	if empty:
		_title.text = I18n.t("tile.empty")
		_title.add_theme_color_override("font_color", _DIM)
		_stars.text = ""
	else:
		var bname := String(info.get("building_name", bid))
		# 建筑名同样来自 ui.csv（数据工作台「建筑」页可改），没有 key 才用 JSON 的 display_name
		var name_key := "building." + bid
		if not bid.is_empty() and I18n.has(name_key):
			bname = I18n.t(name_key)
		_title.text = bname
		_title.add_theme_color_override("font_color", _GOLD)
		_stars.text = "★".repeat(clampi(star, 0, 3))

	# ② 高亮：一句话说明（ui.csv 的 building.<id>.tip）
	var tip := ""
	if not empty and not bid.is_empty():
		var tip_key := "building." + bid + ".tip"
		if I18n.has(tip_key):
			tip = I18n.tc(tip_key, vars)
	elif empty:
		if bool(info.get("next_fill", false)):
			tip = I18n.t("tile.next_fill")
		elif bool(info.get("placeable", false)):
			tip = I18n.t("tile.placeable")
		else:
			tip = I18n.t("tile.not_placeable")
	_tip.text = tip
	_tip.visible = not tip.is_empty()

	# ③ 实时数值：只列 >0 的，空行直接隐藏（不留 "无加成" 这种废话）
	var lines: Array[String] = []
	var layers: Dictionary = info.get("layers", {})
	for key in layers.keys():
		var n := int(layers[key])
		if n <= 0:
			continue
		var lk := "tile.layer." + String(key)
		var lname := I18n.t(lk) if I18n.has(lk) else String(key)
		lines.append(I18n.t("tile.layer.line", {"name": lname, "n": n}))
	var units_add := int(info.get("units_add", 0))
	if units_add > 0:
		lines.append(I18n.t("tile.stat.units", {"n": units_add}))
	var range_add := int(round(float(info.get("range_add", 0.0))))
	if range_add > 0:
		lines.append(I18n.t("tile.stat.range", {"n": range_add}))
	var garrison := int(info.get("garrison_total", 0))
	if garrison > 0:
		lines.append(I18n.t("tile.stat.garrison", {"n": garrison}))
	var stack := int(info.get("stack", 0))
	if stack > 0:
		lines.append(I18n.t("tile.stat.stack", {"n": stack}))
	# CAMP_REFORGE_05B：本格的正式支援关系（我支援谁 / 谁支援我，含给养·装备·临时工事实数）。
	for sup_line in TooltipData.support_lines(info, bool(info.get("support_capable", false))):
		lines.append(String(sup_line))
	if show_coordinates:
		lines.append(I18n.t("tile.title", {
			"tile": int(info.get("tile", 0)),
			"col": int(info.get("col", -1)) + 1,
			"row": int(info.get("row", -1)) + 1,
		}))
	_fill_stats(lines)

	visible = true
	_open = true
	reset_size()
	_place(screen_pos)


func _stat_labels() -> Array[Label]:
	var out: Array[Label] = []
	for c in _stats.get_children():
		if c is Label:
			out.append(c as Label)
	return out


func _fill_stats(lines: Array[String]) -> void:
	var slots := _stat_labels()
	for i in range(slots.size()):
		slots[i].text = lines[i] if i < lines.size() else ""
		slots[i].visible = i < lines.size()
	_stats.visible = not lines.is_empty()


## **智能贴边定位**（沿用 2026-11-28 第 6 棒的口径，只是尺寸换成新的大字号面板）：
##   ① 优先放在格子**右侧**（不挡棋盘中心），放不下换左侧，再不行才上下；
##   ② 任何候选都必须**完整落在安全区**（避开顶栏 / 手牌区 / 屏幕边缘）；
##   ③ 最后一道闸：如果算出来的矩形还是压住了被检查的那一格，就推到另一边；
##   ④ 绝不越出视口 —— 宁可贴边也不出屏。
func _place(anchor: Vector2) -> void:
	var vp := get_viewport_rect().size
	var w := size.x
	var h := size.y
	var pad := 18.0
	var top_limit := 124.0                 # 顶栏下沿
	var bottom_limit := vp.y - 164.0       # 手牌区上沿
	var gap := 26.0
	# 被检查格子的"禁压框"（格子投影大约 96×56 像素）
	var keep := Rect2(anchor - Vector2(48.0, 28.0), Vector2(96.0, 56.0))
	var candidates: Array[Vector2] = [
		Vector2(anchor.x + gap + 48.0, anchor.y - h * 0.5),          # 右
		Vector2(anchor.x - w - gap - 48.0, anchor.y - h * 0.5),      # 左
		Vector2(anchor.x - w * 0.5, anchor.y - h - gap - 22.0),      # 上
		Vector2(anchor.x - w * 0.5, anchor.y + gap + 22.0),          # 下
	]
	var best := candidates[0]
	var found := false
	for c in candidates:
		var r := Rect2(c, Vector2(w, h))
		var inside := r.position.x >= pad and r.position.y >= top_limit \
			and r.position.x + w <= vp.x - pad and r.position.y + h <= bottom_limit
		if not inside:
			continue
		if r.intersects(keep):
			continue
		best = c
		found = true
		break
	if not found:
		# 没有完美位置：贴到右侧并夹紧，再靠"换边"躲开被检查格
		var x := clampf(anchor.x + gap + 48.0, pad, maxf(vp.x - w - pad, pad))
		var y := clampf(anchor.y - h * 0.5, top_limit, maxf(bottom_limit - h, top_limit))
		if Rect2(Vector2(x, y), Vector2(w, h)).intersects(keep):
			var left_x := clampf(anchor.x - w - gap - 48.0, pad, maxf(vp.x - w - pad, pad))
			if not Rect2(Vector2(left_x, y), Vector2(w, h)).intersects(keep):
				x = left_x
			else:
				y = clampf(anchor.y + gap + 22.0, top_limit, maxf(bottom_limit - h, top_limit))
		best = Vector2(x, y)
	global_position = best


func hide_info() -> void:
	visible = false
	_open = false


func probe_text() -> String:
	return "open=%d" % (1 if _open else 0)


## 自检 / 截图核对用：一行读出当前版式的真实字号与宽度（不读源码字符串）。
func layout_probe() -> String:
	var slots := _stat_labels()
	var visible_stats := 0
	for lb in slots:
		if lb.visible:
			visible_stats += 1
	return "w=%.0f title=%d star=%d tip=%d stat=%d sep=%d stats=%d/%d tip_chars=%d" % [
		size.x,
		_title.get_theme_font_size("font_size"),
		_stars.get_theme_font_size("font_size"),
		_tip.get_theme_font_size("font_size"),
		slots[0].get_theme_font_size("font_size") if not slots.is_empty() else 0,
		_body.get_theme_constant("separation"),
		visible_stats, slots.size(), _tip.text.length(),
	]
