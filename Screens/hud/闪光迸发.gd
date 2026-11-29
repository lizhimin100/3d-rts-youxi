extends Control
## 职责：**一次性 2D 闪光 / 火花**（抽牌口"亮一下"、弃牌堆落点"迸一下"）。
## 属于：Screens/hud（挂在 卡牌动画层 的 Trail 层里，纯粹是飞行动画的余韵）
##
## 纪律：
##   · 只播一次，播完自己 `queue_free()`；调用方只管"在哪儿放、放多大、什么颜色"；
##   · 不吃鼠标事件（MOUSE_FILTER_IGNORE），叠在卡牌上面也不会挡住出牌；
##   · 观感参数（光斑直径 / 火花初速 / 寿命比例）全是 `@export`，编辑器里能直接调；
##   · 不碰规则、不读 Model、不改任何卡牌状态 —— 它只是"光"。

## 光斑直径（像素，按 1080p 计）
@export var glow_size := 150.0
## 火花初速（像素/秒）
@export var spark_speed := 210.0
## 单颗火花的边长（像素）
@export var spark_px := 5.0
## 光斑淡出占整段时长的比例（后 40% 才淡出，前半段保持亮）
@export_range(0.1, 0.9, 0.05) var fade_from := 0.55

@onready var _glow: TextureRect = %Glow
@onready var _sparks: Control = %Sparks


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE


## 放一次。`spark_count = 0` 只有柔光（抽牌口），`> 0` 额外迸一小簇火化（弃牌落点）。
func play(spark_count: int, tint: Color, dur: float) -> void:
	var life := maxf(dur, 0.08)
	_spawn_glow(tint, life)
	if spark_count > 0:
		_spawn_sparks(spark_count, tint, life)
	get_tree().create_timer(life + 0.06).timeout.connect(queue_free)


func _spawn_glow(tint: Color, life: float) -> void:
	if _glow == null:
		return
	var d := glow_size
	_glow.size = Vector2(d, d)
	_glow.position = Vector2(-d, -d) * 0.5
	_glow.pivot_offset = Vector2(d, d) * 0.5
	_glow.modulate = Color(tint.r, tint.g, tint.b, tint.a)
	_glow.scale = Vector2(0.42, 0.42)
	var t := create_tween()
	t.set_parallel(true)
	t.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
	t.tween_property(_glow, "scale", Vector2(1.12, 1.12), life * 0.55)
	t.tween_property(_glow, "modulate:a", 0.0, life * (1.0 - fade_from)) \
		.set_delay(life * fade_from)


func _spawn_sparks(count: int, tint: Color, life: float) -> void:
	if _sparks == null:
		return
	for i in count:
		var s := ColorRect.new()
		s.color = tint
		s.size = Vector2(spark_px, spark_px)
		s.position = Vector2(-spark_px, -spark_px) * 0.5
		s.mouse_filter = Control.MOUSE_FILTER_IGNORE
		s.pivot_offset = s.size * 0.5
		_sparks.add_child(s)
		# 均匀铺开 + 一点随机抖动：读起来是"迸出去"，不是"整齐列队"
		var ang := TAU * (float(i) / float(maxi(count, 1))) + randf_range(-0.22, 0.22)
		var reach := spark_speed * life * randf_range(0.55, 0.95)
		var dst := Vector2(cos(ang), sin(ang) * 0.72) * reach
		var t := create_tween()
		t.set_parallel(true)
		t.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
		t.tween_property(s, "position", dst - Vector2(spark_px, spark_px) * 0.5, life * 0.8)
		t.tween_property(s, "modulate:a", 0.0, life)
		t.tween_property(s, "scale", Vector2(0.3, 0.3), life)
