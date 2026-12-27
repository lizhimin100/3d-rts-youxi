extends Control
## 职责：**顶层场景转场遮罩**（2026-11-28 第 1 棒；2026-12-26 BATON_05A 改右→左黑幕擦除）
##       阶段 / 场景切换时，用不透明黑幕从**右边缘向左**压入盖满全屏，
##       在最不透明的瞬间回调 `mid` 换场景，再从**右向左**退场揭示新画面。
## 属于：Screens/hud（独立可编辑 .tscn，盖在 HUD 之上的 CanvasLayer 里）
##
## 纪律：
##   · 只做遮罩与时间点回调，不碰 Model/场景树内容；
##   · 全部观感参数是 @export（默认值），运行时以 `juice_config.json › transition` 为准；
##   · 播放期间吃掉鼠标事件（避免玩家在幕布里继续打牌）；
##   · 无头 `--simulate` 根本不实例化这个场景（零等待）。
##
## 节点契约：Veil（全屏黑幕）/ GoldLine（前缘金线）/ GoldLine2（前缘柔光）

signal covered

const Juice := preload("res://Screens/world/art/juice_config.gd")

@export var veil_color: Color = Color(0.043, 0.047, 0.059, 1.0)
@export_range(0.05, 0.6, 0.01) var cover_time: float = 0.16
@export_range(0.05, 0.8, 0.01) var reveal_time: float = 0.22
@export var gold_color: Color = Color(0.851, 0.710, 0.361, 0.95)
@export var gold_thickness: float = 3.0
@export var gold_glow_thickness: float = 9.0

var _playing := false
var _phase := "idle"
var _tween: Tween = null
var _vp := Vector2.ZERO

@onready var _veil: ColorRect = %Veil
@onready var _line: ColorRect = %GoldLine
@onready var _line2: ColorRect = %GoldLine2


func _ready() -> void:
	_apply_juice()
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	_veil.set_anchors_preset(Control.PRESET_TOP_LEFT)
	_line.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_line2.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_sync_viewport()
	get_viewport().size_changed.connect(_on_viewport_resized)
	visible = false
	_veil.position = Vector2(_vp.x, 0.0)


func _apply_juice() -> void:
	var cfg: Dictionary = Juice.transition_cfg()
	cover_time = clampf(float(cfg.get("cover_sec", cover_time)), 0.05, 0.6)
	reveal_time = clampf(float(cfg.get("reveal_sec", reveal_time)), 0.05, 0.8)
	gold_thickness = maxf(float(cfg.get("gold_px", gold_thickness)), 0.5)
	gold_glow_thickness = maxf(float(cfg.get("gold_glow_px", gold_glow_thickness)), gold_thickness)
	var vc := String(cfg.get("veil_color", ""))
	if not vc.is_empty():
		veil_color = Color.from_string(vc, veil_color)
		veil_color.a = 1.0
	var gc := String(cfg.get("gold_color", ""))
	if not gc.is_empty():
		gold_color = Color.from_string(gc, gold_color)


func _on_viewport_resized() -> void:
	_sync_viewport()
	if not _playing:
		_veil.position = Vector2(_vp.x, 0.0)


func _sync_viewport() -> void:
	_vp = get_viewport_rect().size
	if _veil == null:
		return
	_veil.size = _vp
	_veil.color = Color(veil_color.r, veil_color.g, veil_color.b, 1.0)
	var lw := Vector2(gold_thickness, _vp.y)
	var gw := Vector2(gold_glow_thickness, _vp.y)
	_line.size = lw
	_line.color = Color(gold_color.r, gold_color.g, gold_color.b, gold_color.a)
	_line2.size = gw
	_line2.color = Color(gold_color.r, gold_color.g, gold_color.b, gold_color.a * 0.32)


func is_playing() -> bool:
	return _playing


## 播放一次转场：黑幕从右向左压入 →（盖满时回调 mid）→ 黑幕继续向右→左退出揭示。
## mid 里做场景交换；它返回后转场继续揭示。可 await。
func play(mid: Callable) -> void:
	if _playing:
		return
	dismiss_system_tooltips()
	_playing = true
	_phase = "cover"
	visible = true
	modulate.a = 1.0
	mouse_filter = Control.MOUSE_FILTER_STOP
	_sync_viewport()
	_veil.position = Vector2(_vp.x, 0.0)
	_put_edge(_vp.x)
	if _tween != null and _tween.is_valid():
		_tween.kill()
	_tween = create_tween()
	_tween.tween_method(_cover_step, 0.0, 1.0, cover_time) \
		.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_IN_OUT)
	_tween.tween_callback(func() -> void:
		_phase = "reveal"
		covered.emit()
		if mid.is_valid():
			mid.call())
	_tween.tween_method(_reveal_step, 0.0, 1.0, reveal_time) \
		.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_IN_OUT)
	_tween.tween_callback(_finish)


func _cover_step(k: float) -> void:
	var x := lerpf(_vp.x, 0.0, clampf(k, 0.0, 1.0))
	_veil.position = Vector2(x, 0.0)
	_put_edge(x)


func _reveal_step(k: float) -> void:
	var x := lerpf(0.0, -_vp.x, clampf(k, 0.0, 1.0))
	_veil.position = Vector2(x, 0.0)
	_put_edge(x + _vp.x)


## 金线始终贴在黑幕的**前缘**（压入时是左缘，退场揭示时是右缘）。
func _put_edge(x: float) -> void:
	if _line != null:
		_line.position = Vector2(x - gold_thickness * 0.5, 0.0)
	if _line2 != null:
		_line2.position = Vector2(x - gold_glow_thickness * 0.5, 0.0)


func _finish() -> void:
	_playing = false
	_phase = "idle"
	visible = false
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	_veil.position = Vector2(_vp.x, 0.0)


## 立刻结束转场（测试/极端情况）：不播动画，直接把遮罩收掉。
func finish_now() -> void:
	if _tween != null and _tween.is_valid():
		_tween.kill()
	_playing = false
	_phase = "idle"
	visible = false
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	if _veil != null:
		_veil.position = Vector2(_vp.x, 0.0)


## 强制收起引擎自带 tooltip 弹窗（PopupPanel）—— 换场瞬间绝不让旧悬停卡滞留。
func dismiss_system_tooltips() -> int:
	var tree := get_tree()
	return dismiss_tooltips_in(tree)


static func dismiss_tooltips_in(tree: SceneTree) -> int:
	if tree == null or tree.root == null:
		return 0
	var hidden := 0
	for w in tree.root.get_children():
		if w is Window and (w as Window) != tree.root and (w as Window).visible:
			var win := w as Window
			var cls := win.get_class()
			if String(win.name).to_lower().contains("tooltip") or cls == "PopupPanel":
				win.hide()
				hidden += 1
	return hidden


func probe() -> String:
	var vx := _veil.position.x if _veil != null else 0.0
	return "playing=%d dir=rtl phase=%s cover=%.2f reveal=%.2f a=%.2f veil_x=%.1f" % [
		1 if _playing else 0, _phase, cover_time, reveal_time,
		1.0 if _veil != null else 0.0, vx]
