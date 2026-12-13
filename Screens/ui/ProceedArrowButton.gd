extends BaseButton
## 职责：全局复用的「继续前进」弯曲箭头横幅（战利品 / 商店 / 营火 / 随机事件共用）。
## 属于：Screens/ui（公共 UI 组件）
##
## 视觉：暗黑奇幻金边的**微上扬弧形条幅 + 右端箭头**，全部用 2D 矢量多边形绘制，
##       不依赖任何外部美术资产；描边走 draw_polyline(antialiased=true)，边缘锐利无锯齿。
## 交互：悬停整体向右微移（juice 配置，默认 6px）+ 边缘提亮；按下轻缩、松开回弹。
## 纪律：
##   · 尺寸 / 弧度 / 位移 / 提亮 / 颜色 / 字号**全部**读 `juice_config.json › run_proceed_arrow`；
##   · 文案默认走 `I18n.t("run.proceed.default")`，可由调用方覆盖（set_label）；
##   · 本组件不认识任何规则：按下只发 BaseButton 的 `pressed` 信号。

const Juice := preload("res://Screens/world/art/juice_config.gd")
const DEFAULT_LABEL_KEY := "run.proceed.default"

var label_text := ""

var _hover := 0.0
var _shift := 0.0
var _press := 1.0
var _last_disabled := false
var _hover_tween: Tween = null
var _press_tween: Tween = null


func _ready() -> void:
	focus_mode = Control.FOCUS_NONE
	mouse_default_cursor_shape = Control.CURSOR_POINTING_HAND
	custom_minimum_size = Juice.proceed_arrow_size()
	label_text = I18n.t(DEFAULT_LABEL_KEY)
	mouse_entered.connect(_on_host_enter)
	mouse_exited.connect(_on_host_exit)
	button_down.connect(_on_host_down)
	button_up.connect(_on_host_up)
	_last_disabled = disabled
	queue_redraw()


## `disabled` 是 BaseButton 的原生属性，直接赋值不会触发重绘；
## 每帧比对一次（一个 bool 比较，可忽略），保证外部直接改 disabled 也能立刻反映到画面。
func _process(_delta: float) -> void:
	if disabled != _last_disabled:
		_last_disabled = disabled
		mouse_default_cursor_shape = Control.CURSOR_ARROW if disabled \
			else Control.CURSOR_POINTING_HAND
		queue_redraw()


## 覆盖中央文案（不传 = 默认「继续前进」）。
func set_label(text: String) -> void:
	label_text = text if not text.is_empty() else I18n.t(DEFAULT_LABEL_KEY)
	queue_redraw()


## 可用性统一入口：同时刷新视觉（直接改 disabled 不会自动重绘）。
func set_arrow_enabled(on: bool) -> void:
	disabled = not on
	mouse_default_cursor_shape = Control.CURSOR_POINTING_HAND if on else Control.CURSOR_ARROW
	queue_redraw()


func is_arrow_enabled() -> bool:
	return not disabled


func _on_host_enter() -> void:
	if disabled:
		return
	_tween_hover(1.0)
	mouse_default_cursor_shape = Control.CURSOR_POINTING_HAND


func _on_host_exit() -> void:
	_tween_hover(0.0)


func _on_host_down() -> void:
	if disabled:
		return
	if _press_tween != null and _press_tween.is_valid():
		_press_tween.kill()
	_press_tween = create_tween().set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	_press_tween.tween_method(_set_press, _press, Juice.proceed_arrow_press_scale(),
		Juice.proceed_arrow_press_sec())


func _on_host_up() -> void:
	if _press_tween != null and _press_tween.is_valid():
		_press_tween.kill()
	_press_tween = create_tween().set_trans(Tween.TRANS_BACK).set_ease(Tween.EASE_OUT)
	_press_tween.tween_method(_set_press, _press, 1.0, Juice.proceed_arrow_release_sec())


func _tween_hover(target: float) -> void:
	if _hover_tween != null and _hover_tween.is_valid():
		_hover_tween.kill()
	_hover_tween = create_tween().set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	_hover_tween.set_parallel(true)
	_hover_tween.tween_method(_set_hover, _hover, target, Juice.proceed_arrow_hover_sec())
	_hover_tween.tween_method(_set_shift, _shift, Juice.proceed_arrow_hover_shift() * target,
		Juice.proceed_arrow_hover_sec())


func _set_hover(v: float) -> void:
	_hover = clampf(v, 0.0, 1.0)
	queue_redraw()


func _set_shift(v: float) -> void:
	_shift = v
	queue_redraw()


func _set_press(v: float) -> void:
	_press = v
	queue_redraw()


## 纯矢量绘制：弧形条幅 + 右端箭头 + 双层金边；悬停提亮、按下整体轻缩。
func _draw() -> void:
	var w := maxf(size.x, 2.0)
	var h := maxf(size.y, 2.0)
	var dim := Juice.proceed_arrow_disabled_alpha() if disabled else 1.0
	draw_set_transform(Vector2(w * 0.5 + _shift, h * 0.5), 0.0, Vector2(_press, _press))

	var half := w * 0.5
	var head_w := minf(Juice.proceed_arrow_head_width(), w * 0.32)
	var band := h * 0.62
	var left := -half + 3.0
	var right := half - head_w
	var curve := Juice.proceed_arrow_curve()
	var bw := Juice.proceed_arrow_border_width()

	var top_pts := PackedVector2Array()
	var bot_pts := PackedVector2Array()
	var steps := 22
	for i in range(steps + 1):
		var u := float(i) / float(steps)
		var x := lerpf(left, right, u)
		var arc := -curve * sin(PI * u)
		top_pts.append(Vector2(x, -band * 0.5 + arc))
		bot_pts.append(Vector2(x, band * 0.5 + arc))

	var fill := Juice.proceed_arrow_fill_color()
	fill.a = Juice.proceed_arrow_fill_alpha() * dim
	var band_poly := PackedVector2Array()
	band_poly.append_array(top_pts)
	for i in range(bot_pts.size() - 1, -1, -1):
		band_poly.append(bot_pts[i])
	draw_colored_polygon(band_poly, fill)

	var head := PackedVector2Array([
		Vector2(right, -band * 0.5),
		Vector2(half - 1.0, 0.0),
		Vector2(right, band * 0.5),
	])
	draw_colored_polygon(head, fill)

	var glow := Juice.proceed_arrow_glow_color()
	glow.a = clampf(0.10 + _hover * 0.36, 0.0, 0.7) * dim
	if _hover > 0.01:
		draw_polyline(top_pts, glow, bw + 4.0, true)
		draw_polyline(bot_pts, glow, bw + 4.0, true)
		draw_polyline(head, glow, bw + 3.0, true)

	var border := Juice.proceed_arrow_border_color()
	border = border.lightened(Juice.proceed_arrow_hover_brighten() * _hover)
	border.a = dim
	draw_polyline(top_pts, border, bw, true)
	draw_polyline(bot_pts, border, bw, true)
	draw_polyline(PackedVector2Array([head[0], head[1], head[2]]), border, bw, true)

	# 内侧一道更暗的暖金细线：条幅有厚度，不是一块纯色贴片。
	var inner := Juice.proceed_arrow_border_color()
	inner.a = Juice.proceed_arrow_inner_fill_alpha() * dim
	var inner_pts := PackedVector2Array()
	for p in top_pts:
		inner_pts.append(p + Vector2(0.0, 4.0))
	draw_polyline(inner_pts, inner, 1.0, true)

	var font := get_theme_font("font", "Label")
	if font == null:
		font = ThemeDB.fallback_font
	var fs := Juice.proceed_arrow_font_size()
	var text_color := Juice.proceed_arrow_text_color()
	if _hover > 0.01:
		text_color = text_color.lightened(Juice.proceed_arrow_hover_brighten() * _hover * 0.6)
	text_color.a = dim
	var text_w := right - left - 18.0
	var baseline := float(fs) * 0.36
	var text_x := left + 9.0
	# 投影：暗底上再垫一层黑，保证羊皮纸 / 深底两种背景都清楚。
	var shadow := Color(0, 0, 0, 0.55 * dim)
	draw_string(font, Vector2(text_x, baseline + 2.0), label_text,
		HORIZONTAL_ALIGNMENT_CENTER, text_w, fs, shadow)
	draw_string(font, Vector2(text_x, baseline), label_text,
		HORIZONTAL_ALIGNMENT_CENTER, text_w, fs, text_color)

	draw_set_transform(Vector2.ZERO, 0.0, Vector2.ONE)


func probe_text() -> String:
	return "label=%s enabled=%d hover=%.2f shift=%.1f press=%.3f size=%d,%d" % [
		label_text, 1 if not disabled else 0, _hover, _shift, _press,
		int(size.x), int(size.y)]
