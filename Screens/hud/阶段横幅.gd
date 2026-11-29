extends Control
## 职责：**StS 式阶段横幅**（`规划阶段` / `战斗阶段`）——
##       每次进入规划 / 进入战斗，屏幕中央压出一条暗金缎带：
##       **自上而下快速砸落淡入**（0.24s BACK/OUT）→ 停顿 0.65s → 0.28s 收进**顶栏 Z3 回合位**。
## 属于：Screens/hud（屏幕像素层，不跟 3D 镜头缩放）
##
## 纪律：
##   · **只有标题 + 回合副标题**：横幅上不许出现任何说明句（2026-11-27 全局去说明文字）；
##   · 位置/时长/缩放全是 `@export`，想调节奏只改 `阶段横幅.tscn`；
##   · 本脚本不判断"该不该播"—— 播不播由 `战役HUD` 按 Model 的阶段决定；
##   · 文案一律由调用方传入（I18n 在 HUD 侧解析），这里不写中文。
##
## 2026-11-29 第 7 棒 · 两个致命问题的修法：
##   ① **缎带几何完全由视口算**（`_layout_ribbon`），Ribbon 在场景里锚点全清零 ——
##      绝不再让 HBox/PanelContainer 的排版去决定它的位置；播动画就是写 `position`；
##   ② **收尾落点逐帧动态采样**（`tween_method` 每帧重新问一次 `_target_of`），
##      而不是 play() 开头缓存一次 `Control.global_position` —— 第 1 回合顶栏容器
##      还没跑完首次 rect 计算，缓存下来就是 `(0, 0)`，缎带会一头扎进左上角。
##      另外兜底：采样到的落点 X 若 < 视口宽 25%，改落到"顶栏正中"，并在调试期报警。

## 缎带落进回合位时发出的信号（HUD 用它脉冲一次回合读数）。
signal recycled

@export_group("enter_drop")
## 砸落时长（秒）
@export var enter_time := 0.24
## 起点在屏幕中心上方多少像素（1080p 基准；720p 按比例收窄）
@export var enter_drop := 110.0
## 起点缩放（略大 = 压过来）
@export var enter_scale := 1.08

@export_group("hold")
## 满不透明停留时长（秒）；够读完标题 + 回合号
@export var hold_time := 0.65

@export_group("exit_recycle")
## 飞行时长（秒）
@export var exit_time := 0.28
## 到达时的缩放（越小越像"被顶栏吸走"）
@export var exit_scale := 0.28

@export_group("geometry")
## 缎带宽度（像素；窄屏自动收窄）
@export var ribbon_width := 536.0
## 缎带高度
@export var ribbon_height := 108.0
## 兜底落点：顶栏正中的 Y（1080p 基准）
@export var fallback_top_y := 58.0

@onready var _ribbon: PanelContainer = %Ribbon
@onready var _title: Label = %BannerTitle
@onready var _sub: Label = %BannerSub

var _playing := false
var _tween: Tween = null
## 落点提供者：`Callable -> Vector2`（HUD 传"顶栏 Z3 回合位当前中心"）
var _target_of := Callable()
var _center := Vector2.ZERO
var _size := Vector2.ZERO
## 收尾起点（缎带左上角的全局坐标）
var _fly_from := Vector2.ZERO
## 兜底只报一次警（每帧刷警告会把日志冲掉）
var _guard_warned := false


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	visible = false
	_playing = false


## 播一次横幅。
## `target_of` 必须是 **Callable -> Vector2**（每帧被问一次，返回落点的全局中心）。
## 兼容旧口径：传 Vector2 也行（换成常量 Callable），但不再推荐。
func play(title: String, subtitle: String, target_of: Variant = null) -> void:
	if _ribbon == null:
		return
	_stop_tween()
	_title.text = title
	_sub.text = subtitle
	visible = true
	_playing = true
	_guard_warned = false
	_target_of = _as_callable(target_of)
	_layout_ribbon()
	# 起点：屏幕水平中心、中心上方 enter_drop×k
	var drop := enter_drop * _scale_k()
	var from_center := _center - Vector2(0.0, drop)
	_ribbon.position = _to_local(from_center - _size * 0.5)
	_ribbon.scale = Vector2.ONE * enter_scale
	modulate.a = 0.0
	_fly_from = _ribbon.position

	_tween = create_tween()
	_tween.set_trans(Tween.TRANS_BACK).set_ease(Tween.EASE_OUT)
	_tween.set_parallel(true)
	_tween.tween_property(_ribbon, "position", _to_local(_center - _size * 0.5), enter_time)
	_tween.tween_property(_ribbon, "scale", Vector2.ONE, enter_time)
	# 透明度单独走 SINE：BACK 会让 alpha 冲到 1.07（视觉上没差，但探针读数会难看）
	_tween.tween_property(self, "modulate:a", 1.0, minf(enter_time * 0.7, 0.18)) \
		.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	# 停留（顺序执行：砸落 + 淡入都结束后才开始读秒）
	_tween.chain().tween_interval(hold_time)
	_tween.chain().tween_callback(_begin_exit)
	_tween.chain().tween_method(_fly_step, 0.0, 1.0, exit_time) \
		.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_IN)
	_tween.chain().tween_callback(_finish)


func _begin_exit() -> void:
	_fly_from = _ribbon.position


## 收尾逐帧：位置**每帧重新采样**落点（顶栏可能在这一帧才排完版），
## 缩放与透明度按同一条 k 曲线收 —— 三者绝对同步，不会出现"到点了但还没缩完"。
func _fly_step(k: float) -> void:
	if _ribbon == null:
		return
	var dest := _safe_target_center() - _size * 0.5
	_ribbon.position = _fly_from.lerp(_to_local(dest), k)
	_ribbon.scale = Vector2.ONE.lerp(Vector2.ONE * exit_scale, k)
	modulate.a = 1.0 - k


## 绝对定位：缎带尺寸 / 枢轴 / 屏幕中心，全部由视口算，不依赖父容器排版。
## 注意：根节点已是 full-rect 锚点，**不要再写 size = vp** —— 那会触发
## "non-equal opposite anchors" 警告，而且下一帧就被锚点覆盖回去。
func _layout_ribbon() -> void:
	var vp := get_viewport_rect().size
	var k := _scale_k()
	var w := minf(ribbon_width * k, maxf(vp.x - 80.0, 200.0))
	var h := ribbon_height * k
	_ribbon.size = Vector2(w, h)
	# PanelContainer 会把 size 夹到"内容最小尺寸"（720p 时 108×0.67 可能不够装 34px 标题），
	# 所以**读回真实尺寸**再算枢轴与居中点 —— 否则缩放中心会偏。
	_size = _ribbon.size
	_ribbon.pivot_offset = _size * 0.5
	_center = vp * 0.5


## 720p / 1080p / 4K 的等比系数（以 1080p = 1.0 为基准，留上下限防止极端分辨率）
func _scale_k() -> float:
	var h := get_viewport_rect().size.y
	return clampf(h / 1080.0, 0.62, 1.35)


## 落点守卫：采样值偏到屏幕左侧 1/4 以内（= 顶栏还没排版 / 拿到的还是 0）
## 就改落"顶栏正中"。这是 2026-11-29 那半个 bug 的最终防线。
func _safe_target_center() -> Vector2:
	var vp := get_viewport_rect().size
	var c := _center
	if _target_of.is_valid():
		var v: Variant = _target_of.call()
		if v is Vector2:
			c = v
	if c.x < vp.x * 0.25 or c == Vector2.ZERO:
		if OS.is_debug_build() and not _guard_warned:
			_guard_warned = true
			push_warning("[banner] target x=%.1f drifted left, fallback to top-center" % c.x)
		c = Vector2(vp.x * 0.5, fallback_top_y * _scale_k())
	return c


func _to_local(global_pos: Vector2) -> Vector2:
	var p := _ribbon.get_parent() as Control
	if p == null:
		return global_pos
	return global_pos - p.global_position


## 落点提供者归一化：Callable 直接用，Vector2 包成常量（向后兼容截图钩子）。
func _as_callable(target_of: Variant) -> Callable:
	if target_of is Callable:
		return target_of
	if target_of is Vector2:
		var v: Vector2 = target_of
		return func() -> Vector2: return v
	return Callable()


func _finish() -> void:
	_playing = false
	visible = false
	modulate.a = 0.0
	if _ribbon != null:
		_ribbon.scale = Vector2.ONE
	recycled.emit()


func _stop_tween() -> void:
	if _tween != null and _tween.is_valid():
		_tween.kill()
	_tween = null


## 立刻收起（换会话 / 重开一局时用）。
func stop() -> void:
	_stop_tween()
	_playing = false
	visible = false
	modulate.a = 0.0
	if _ribbon != null:
		_ribbon.scale = Vector2.ONE


func is_playing() -> bool:
	return _playing


## 探针：`drift=1` 表示缎带真的跑到屏幕左侧 1/4 以内了（= 旧 bug 复发）。
## 截图配方用 `hand_probe` 里的这段做断言，读的是运行时真值，不是源码字符串。
func probe_text() -> String:
	if not _playing and not visible:
		return "banner=off"
	var r := _ribbon.get_global_rect()
	var vp := get_viewport_rect().size
	var cx := r.position.x + r.size.x * 0.5
	var drift := 1 if cx < vp.x * 0.25 else 0
	return "banner=%s|%s rect=%.0f,%.0f,%.0f,%.0f cx=%.0f drift=%d a=%.2f" % [
		_title.text, _sub.text, r.position.x, r.position.y, r.size.x, r.size.y,
		cx, drift, modulate.a]
