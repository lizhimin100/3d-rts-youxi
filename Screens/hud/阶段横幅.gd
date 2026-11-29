extends Control
## 职责：**StS 式阶段横幅**（`规划阶段` / `战斗阶段`）——
##       每次进入规划 / 进入战斗，屏幕中央压出一条暗金缎带：淡入 0.2s → 停留 0.8s →
##       一边淡出一边上浮**收进顶栏 Z3 回合位**（玩家从此把"现在是什么阶段"记在顶栏）。
## 属于：Screens/hud（屏幕像素层，不跟 3D 镜头缩放）
##
## 纪律：
##   · **只有标题 + 回合副标题**：横幅上不许出现任何说明句（2026-11-27 全局去说明文字）；
##   · 位置/时长/缩放全是 `@export`，想调节奏只改 `阶段横幅.tscn`；
##   · 本脚本不判断"该不该播"—— 播不播由 `战役HUD` 按 Model 的阶段决定；
##   · 文案一律由调用方传入（I18n 在 HUD 侧解析），这里不写中文。
##
## 为什么用手写时间轴而不是 Tween：Tween 的 kill/interval/parallel 组合在
## "同一帧里重播"时会出现"透明度停在 0、缎带停在半空"的竞态。这里只用一个时间轴
## `_t`，每一帧从 `_t` 反算 α / 位置 / 缩放 —— 重播就是 `_t = 0`，没有任何中间态。

## 淡入时长（秒）
@export var fade_in := 0.20
## 满不透明停留时长（秒）
@export var hold := 0.80
## 上浮收进顶栏的时长（秒）
@export var fly_out := 0.34
## 收尾时缩到多小（越小越像"被顶栏吸走"）
@export var end_scale := 0.42
## 缎带宽度（像素；窄屏自动收窄）
@export var ribbon_width := 536.0
## 缎带高度
@export var ribbon_height := 108.0

@onready var _ribbon: PanelContainer = %Ribbon
@onready var _title: Label = %BannerTitle
@onready var _sub: Label = %BannerSub

var _playing := false
var _t := 0.0
var _home := Vector2.ZERO
var _dest := Vector2.ZERO


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	visible = false
	_playing = false
	set_process(false)


func _process(delta: float) -> void:
	if not _playing or _ribbon == null:
		return
	_t += delta
	var hold_end := fade_in + hold
	var total := hold_end + fly_out
	if _t < fade_in:
		modulate.a = clampf(_t / maxf(fade_in, 0.001), 0.0, 1.0)
		_ribbon.global_position = _home
		_ribbon.scale = Vector2.ONE
	elif _t < hold_end:
		modulate.a = 1.0
		_ribbon.global_position = _home
		_ribbon.scale = Vector2.ONE
	else:
		var k := clampf((_t - hold_end) / maxf(fly_out, 0.001), 0.0, 1.0)
		var e := k * k * (3.0 - 2.0 * k)          # smoothstep：起手慢、收尾快
		modulate.a = 1.0 - e
		_ribbon.global_position = _home.lerp(_dest, e)
		_ribbon.scale = Vector2.ONE.lerp(Vector2.ONE * end_scale, e)
	if _t >= total:
		_finish()


## 播一次横幅。`target` = 顶栏 Z3 的**屏幕坐标**（收尾时缎带中心往那儿收）。
func play(title: String, subtitle: String, target: Vector2) -> void:
	if _ribbon == null:
		return
	_title.text = title
	_sub.text = subtitle
	visible = true
	_playing = true
	_t = 0.0
	modulate.a = 0.0
	_layout_ribbon()
	# 落点 = 目标坐标 - 缎带半宽半高（收尾时缎带中心正好压在 Z3 上）
	_dest = target - _ribbon.size * 0.5
	_ribbon.global_position = _home
	_ribbon.scale = Vector2.ONE
	set_process(true)


## 缎带几何**完全由视口算**：不依赖父容器排版（父节点还没排版时也不会飘到屏幕外）。
## 注意：根节点已是 full-rect 锚点，**不要再写 size = vp** —— 那会触发
## "non-equal opposite anchors" 警告，而且下一帧就被锚点覆盖回去。
func _layout_ribbon() -> void:
	var vp := get_viewport_rect().size
	var w := minf(ribbon_width, maxf(vp.x - 80.0, 200.0))
	var h := ribbon_height
	_ribbon.size = Vector2(w, h)
	_ribbon.pivot_offset = Vector2(w, h) * 0.5
	_home = Vector2(vp.x * 0.5 - w * 0.5, vp.y * 0.5 - h * 0.5)
	_ribbon.global_position = _home


func _finish() -> void:
	if _ribbon != null:
		_ribbon.global_position = _home
		_ribbon.scale = Vector2.ONE
	modulate.a = 0.0
	visible = false
	_playing = false
	set_process(false)


## 立刻收起（换会话 / 重开一局时用）。
func stop() -> void:
	_playing = false
	if _ribbon != null:
		_ribbon.global_position = _home
		_ribbon.scale = Vector2.ONE
	modulate.a = 0.0
	visible = false
	set_process(false)


func is_playing() -> bool:
	return _playing


func probe_text() -> String:
	if not _playing:
		return "banner=off"
	var r := _ribbon.get_global_rect()
	return "banner=%s|%s rect=%.0f,%.0f,%.0f,%.0f a=%.2f" % [
		_title.text, _sub.text, r.position.x, r.position.y, r.size.x, r.size.y, modulate.a]
