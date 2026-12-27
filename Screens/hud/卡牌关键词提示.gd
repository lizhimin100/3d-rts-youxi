extends Control
## 职责：Slay-the-Spire 式**卡牌次要关键词小卡**（BATON_05B）。
##       悬停动作标签、正文色词或回响时，在卡牌旁显示对应的单条释义，
##       只解释这张牌当前真正携带的关键词：[征募] / [工事] / 转换 / 替换 / 追加 / 回响。
## 属于：Screens/hud（挂在 CampaignHUD 高层；z_index 250 盖过牌堆预览弹窗的 200）。
##
## 纪律：
##   · 文案 100% 来自 ui.csv：kw_<id>（定义）+ 标题（strategy.recruit/fortify 或 kw_*_name）；
##   · 关键词集合由 Model（CardSemantics）下发，本层不判断规则、不按卡牌 id / 文案猜词；
##   · 颜色 / 宽度 / 间距 / 字号 / 底色全部来自 juice_config.json › card_keywords；
##   · 纯展示：根节点与所有子节点 mouse_filter=IGNORE，不抢卡牌 / 手牌 / 弹窗的输入；
##   · 打开后跟住锚定卡牌（悬停上浮 / 缩放时同步重排）；卡牌隐藏或离开立即收起。

const Juice := preload("res://Screens/world/art/juice_config.gd")

@onready var _row: HBoxContainer = %Row

var _open := false
var _anchor_card: Control = null
var _primary := Rect2()
var _anchor_rect := Rect2()
var _row_rect := Rect2()
var _keywords: Array[String] = []
var _box_rects: Array[Rect2] = []
var _side := "none"
var _highlight := ""


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	_row.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_row.visible = false
	_open = false
	set_process(false)


func _process(_delta: float) -> void:
	if not _open:
		return
	if _anchor_card == null or not is_instance_valid(_anchor_card) or not _anchor_card.is_visible_in_tree():
		hide_now()
		return
	var now := _anchor_card.get_global_rect()
	if not now.is_equal_approx(_anchor_rect) or not _row.size.is_equal_approx(_row_rect.size):
		_anchor_rect = now
		_place(now)
		_refresh_probe_rects()


## 打开 / 换卡：keywords 必须是 Model 下发的去重列表（只认 6 个已知词）。
func show_for_card(card: Control, keywords: Array, highlight_keyword: String = "", primary := Rect2()) -> void:
	_primary = primary
	if card == null or not is_instance_valid(card) or not card.is_visible_in_tree():
		hide_now()
		return
	var unique: Array[String] = []
	for raw in keywords:
		var kw := String(raw)
		if unique.has(kw) or not _is_known(kw):
			continue
		if not I18n.has(_desc_key(kw)):
			continue
		unique.append(kw)
	if unique.is_empty():
		hide_now()
		return
	_clear_boxes()
	_anchor_card = card
	_anchor_rect = card.get_global_rect()
	_keywords = unique
	_highlight = highlight_keyword if unique.has(highlight_keyword) else ""
	_build_boxes()
	_row.visible = true
	visible = true
	_open = true
	# 先量宽高（容器按最小尺寸合拢），再贴到卡牌旁边；不触发任何 Tween，出现即完整可读。
	_row.reset_size()
	_place(_anchor_rect)
	_refresh_probe_rects()
	set_process(true)


## 立即隐藏（零延迟）：鼠标移出卡牌 / 拖动开始 / 打牌 / 阶段或场景切换都走这里。
func hide_now() -> void:
	_open = false
	_anchor_card = null
	_anchor_rect = Rect2()
	_row_rect = Rect2()
	_box_rects.clear()
	_keywords.clear()
	_side = "none"
	_highlight = ""
	if _row != null:
		_row.visible = false
	visible = false
	set_process(false)


func is_open() -> bool:
	return _open


func anchor_card() -> Control:
	return _anchor_card


func current_keywords() -> Array[String]:
	return _keywords.duplicate()


func panel_rect() -> Rect2:
	if _open and _row != null:
		return _row.get_global_rect()
	return _row_rect


func anchor_rect() -> Rect2:
	return _anchor_rect


## 动态读每个小卡的真实全局矩形（容器在 add_child 后一帧才完成排序；不能缓存旧值）。
func box_rects() -> Array:
	var out: Array = []
	if _row != null:
		for c in _row.get_children():
			if c is Control:
				out.append((c as Control).get_global_rect())
	return out


## 自检 / 截图唯一读数口：open / 关键词 / 方位 / 越界 / 与卡牌重叠 / 矩形。
func probe_text() -> String:
	var clip := 0
	var overlap := 0
	var vp := _viewport()
	var rr := panel_rect() if _open else _row_rect
	if _open:
		if rr.position.x < -0.01 or rr.position.y < -0.01 \
				or rr.end.x > vp.x + 0.01 or rr.end.y > vp.y + 0.01:
			clip = 1
		if _anchor_rect.size.x > 0.0 and rr.size.x > 0.0 and rr.intersects(_anchor_rect):
			overlap = 1
	return "open=%d count=%d ks=%s side=%s clip=%d overlap=%d row=%d,%d,%d,%d card=%d,%d,%d,%d vp=%dx%d" % [
		1 if _open else 0, _keywords.size(),
		",".join(_keywords) if not _keywords.is_empty() else "none",
		_side, clip, overlap,
		int(round(rr.position.x)), int(round(rr.position.y)),
		int(round(rr.size.x)), int(round(rr.size.y)),
		int(round(_anchor_rect.position.x)), int(round(_anchor_rect.position.y)),
		int(round(_anchor_rect.size.x)), int(round(_anchor_rect.size.y)),
		int(vp.x), int(vp.y)]


func debug_show(card: Control, keywords: Array, highlight_keyword: String = "") -> void:
	show_for_card(card, keywords, highlight_keyword)


# ===========================================================================
# 内部：构建 / 摆位
# ===========================================================================
func _is_known(kw: String) -> bool:
	return kw in ["recruit", "fortify", "convert", "replace", "append", "echo"]


func _label_key(kw: String) -> String:
	match kw:
		"recruit":
			return "strategy.recruit"
		"fortify":
			return "strategy.fortify"
		"convert":
			return "kw_convert_name"
		"replace":
			return "kw_replace_name"
		"append":
			return "kw_append_name"
		"echo":
			return "kw_echo_name"
	return ""


func _desc_key(kw: String) -> String:
	return "kw_" + kw


func _clear_boxes() -> void:
	if _row == null:
		return
	for c in _row.get_children():
		_row.remove_child(c)
		c.queue_free()
	_box_rects.clear()


func _build_boxes() -> void:
	var pad := Juice.ck_panel_pad()
	var box_w := Juice.ck_box_width()
	var gap := Juice.ck_box_gap()
	var content_w := maxf(box_w - pad * 2.0, 40.0)
	_row.add_theme_constant_override("separation", int(round(gap)))
	for kw in _keywords:
		var color := Juice.ck_color(kw)
		var box := PanelContainer.new()
		box.name = "Keyword_" + kw
		box.mouse_filter = Control.MOUSE_FILTER_IGNORE
		box.custom_minimum_size = Vector2(box_w, 0.0)
		box.size_flags_vertical = Control.SIZE_SHRINK_BEGIN
		box.add_theme_stylebox_override("panel", _make_style(color, kw == _highlight))
		var col := VBoxContainer.new()
		col.mouse_filter = Control.MOUSE_FILTER_IGNORE
		col.add_theme_constant_override("separation", 3)
		box.add_child(col)
		var title := Label.new()
		title.name = "Title"
		title.mouse_filter = Control.MOUSE_FILTER_IGNORE
		title.text = I18n.t(_label_key(kw))
		title.add_theme_color_override("font_color", color)
		title.add_theme_font_size_override("font_size", Juice.ck_title_size())
		col.add_child(title)
		var body := Label.new()
		body.name = "Body"
		body.mouse_filter = Control.MOUSE_FILTER_IGNORE
		body.text = I18n.t(_desc_key(kw))
		body.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		body.custom_minimum_size = Vector2(content_w, 0.0)
		body.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		body.add_theme_color_override("font_color", Juice.ck_body_color())
		body.add_theme_font_size_override("font_size", Juice.ck_body_size())
		body.add_theme_constant_override("line_spacing", Juice.ck_line_spacing())
		col.add_child(body)
		_row.add_child(box)


func _make_style(color: Color, highlight: bool) -> StyleBoxFlat:
	var sb := StyleBoxFlat.new()
	var bg := Juice.ck_bg_color()
	bg.a = Juice.ck_bg_alpha()
	sb.bg_color = bg
	var border := color
	border.a = clampf(Juice.ck_border_alpha() + (0.2 if highlight else 0.0), 0.0, 1.0)
	sb.border_color = border
	var bw := Juice.ck_border_width()
	sb.set_border_width_all(bw)
	var top := Juice.ck_top_bar()
	if top > 0:
		sb.border_width_top = top
		sb.border_color = border
	var r := Juice.ck_corner_radius()
	sb.set_corner_radius_all(r)
	var pad := Juice.ck_panel_pad()
	sb.content_margin_left = pad
	sb.content_margin_right = pad
	sb.content_margin_top = maxf(pad - 2.0, 4.0)
	sb.content_margin_bottom = pad
	return sb


## 纯几何摆位：优先贴卡牌右侧 / 左侧（按屏幕中线选偏好侧，放不下就翻到另一侧）；
## 两侧都放不下才退到上 / 下方。全程夹在视口内，且绝不与卡牌矩形重叠。
func _place(card_rect: Rect2) -> void:
	var vp := _viewport()
	var m := Juice.ck_safe_margin()
	var gap := Juice.ck_card_gap()
	_row.reset_size()
	var sz := _row.get_combined_minimum_size()
	if sz.x < 1.0 or sz.y < 1.0:
		sz = _row.size
	_row.size = sz
	if _primary.has_area():
		var px := _primary.end.x + gap
		_side = "right"
		if px + sz.x > vp.x - m:
			px = _primary.position.x - gap - sz.x
			_side = "left"
		_row.position = Vector2(clampf(px, m, vp.x - m - sz.x), clampf(_primary.position.y, m, vp.y - m - sz.y))
		return
	var right_x := card_rect.end.x + gap
	var left_x := card_rect.position.x - gap - sz.x
	var fits_right := right_x + sz.x <= vp.x - m
	var fits_left := left_x >= m
	var prefer_right := card_rect.get_center().x <= vp.x * 0.5
	var x := 0.0
	var side := ""
	if (prefer_right and fits_right) or (not prefer_right and not fits_left and fits_right):
		x = right_x
		side = "right"
	elif fits_left:
		x = left_x
		side = "left"
	elif fits_right:
		x = right_x
		side = "right"
	else:
		# 两侧都不够宽：退到卡牌上方 / 下方（仍保持水平居中，且不压卡牌）。
		var below_y := card_rect.end.y + gap
		var above_y := card_rect.position.y - gap - sz.y
		var y_fb := 0.0
		if below_y + sz.y <= vp.y - m:
			y_fb = below_y
			side = "below"
		elif above_y >= m:
			y_fb = above_y
			side = "above"
		else:
			y_fb = clampf(below_y, m, maxf(m, vp.y - m - sz.y))
			side = "below"
		x = clampf(card_rect.get_center().x - sz.x * 0.5, m, maxf(m, vp.x - m - sz.x))
		_row.position = Vector2(x, y_fb)
		_side = side
		return
	# 手牌靠下时把解释放在牌列上沿，留出相邻牌的标题和正文。
	var y := card_rect.position.y
	if card_rect.end.y + card_rect.size.y > vp.y and y - sz.y - gap >= m:
		y -= sz.y + gap
	y = clampf(y, m, maxf(m, vp.y - m - sz.y))
	_row.position = Vector2(clampf(x, m, maxf(m, vp.x - m - sz.x)), y)
	_side = side


func _refresh_probe_rects() -> void:
	_row_rect = _row.get_global_rect()
	_box_rects.clear()
	for c in _row.get_children():
		if c is Control:
			_box_rects.append((c as Control).get_global_rect())


func _viewport() -> Vector2:
	var v := get_viewport_rect().size
	if v.x < 2.0 or v.y < 2.0:
		v = Vector2(1920, 1080)
	return v
