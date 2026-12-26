extends Control
## 职责：**顶层场景转场遮罩**（2026-11-28 第 1 棒）—— 规划 ↔ 战斗切换时，
##       用 0.16s 黑金幕布压下来、在最不透明的那一瞬间换场景，再 0.22s 优雅淡出。
## 属于：Screens/hud（独立可编辑 .tscn，盖在 HUD 之上的 CanvasLayer 里）
##
## 纪律：
##   · 只做遮罩与时间点回调，不碰 Model/场景树内容；
##   · 全部观感参数是 @export（幕布色/金线色/压入时长/淡出时长/金线扫过距离），
##     制作人选中节点就能在编辑器里调；
##   · 播放期间吃掉鼠标事件（避免玩家在幕布里继续打牌）；
##   · 无头 `--simulate` 根本不实例化这个场景（零等待）。
##
## 节点契约：Veil（全屏底色）/ GoldLine（横向金线）/ GoldLine2（第二道细线）

signal covered

@export var veil_color: Color = Color(0.043, 0.047, 0.059, 0.0)
@export_range(0.05, 0.6, 0.01) var cover_time: float = 0.16
@export_range(0.05, 0.8, 0.01) var reveal_time: float = 0.22
@export var gold_color: Color = Color(0.851, 0.710, 0.361, 0.95)
@export var gold_thickness: float = 3.0
@export var gold_glow_thickness: float = 9.0

var _playing := false
var _tween: Tween = null

@onready var _veil: ColorRect = %Veil
@onready var _line: ColorRect = %GoldLine
@onready var _line2: ColorRect = %GoldLine2


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	set_anchors_preset(Control.PRESET_FULL_RECT)
	size = get_viewport_rect().size
	get_viewport().size_changed.connect(func() -> void: size = get_viewport_rect().size)
	visible = false
	_set_veil_alpha(0.0)


func is_playing() -> bool:
	return _playing


## 播放一次转场：压入 →（最不透明时回调 mid）→ 淡出。
## mid 里做场景交换；它返回后转场继续淡出。可 await。
func play(mid: Callable) -> void:
	if _playing:
		if mid.is_valid():
			mid.call()
		return
	_playing = true
	visible = true
	mouse_filter = Control.MOUSE_FILTER_STOP
	_set_veil_alpha(0.0)
	var vp := get_viewport_rect().size
	var y0 := -vp.y * 0.15
	var y1 := vp.y * 1.15
	_line.position = Vector2(0.0, y0)
	_line.size = Vector2(vp.x, gold_thickness)
	_line2.position = Vector2(0.0, y0 - gold_glow_thickness)
	_line2.size = Vector2(vp.x, gold_thickness * 0.6)

	if _tween != null and _tween.is_valid():
		_tween.kill()
	_tween = create_tween()
	_tween.set_parallel(true)
	_tween.tween_property(self, "modulate:a", 1.0, cover_time).set_trans(Tween.TRANS_QUAD)
	_tween.tween_method(_set_veil_alpha, 0.0, 1.0, cover_time).set_trans(Tween.TRANS_SINE)
	_tween.tween_property(_line, "position:y", y1, cover_time).set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_IN)
	_tween.tween_property(_line2, "position:y", y1 - gold_glow_thickness, cover_time * 0.9)
	_tween.chain().tween_callback(func() -> void:
		covered.emit()
		if mid.is_valid():
			mid.call())
	_tween.chain().tween_property(self, "modulate:a", 0.0, reveal_time).set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_IN_OUT)
	_tween.chain().tween_callback(func() -> void:
		_playing = false
		visible = false
		mouse_filter = Control.MOUSE_FILTER_IGNORE
		_set_veil_alpha(0.0))


## 立刻结束转场（测试/极端情况）：不播动画，直接把遮罩收掉。
func finish_now() -> void:
	if _tween != null and _tween.is_valid():
		_tween.kill()
	_playing = false
	visible = false
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	_set_veil_alpha(0.0)
	modulate.a = 0.0


func _set_veil_alpha(a: float) -> void:
	if _veil == null:
		return
	_veil.color = Color(veil_color.r, veil_color.g, veil_color.b, a)


func probe() -> String:
	return "playing=%d cover=%.2f reveal=%.2f a=%.2f" % [
		1 if _playing else 0, cover_time, reveal_time, _veil.color.a if _veil != null else 0.0]
