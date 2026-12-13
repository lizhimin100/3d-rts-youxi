extends Control
## 职责：全局通用的**虚幻锻锤卡牌升级演出**（营火 / 随机事件 / 任意升级入口共用）。
## 属于：Screens/ui（公共 UI 组件）
##
## 演出（总时长 ≈ 1.1s ~ 1.3s，参数全部在 juice_config.json › card_upgrade_effect）：
##   ① 待升级卡平滑放大移动到屏幕中央（约 1.25x），背景压暗 + 微虚焦；
##   ② 卡面右上方浮现半透明灵体锻锤：3 次「抬锤蓄力 → 迅猛砸击」，
##      每次命中卡面顿挫 + 爆出 8~12 颗暖橙 / 金色锻造火星；
##   ③ 第 3 锤落下瞬间锻锤化光消散，卡面切换为升级后数据（卡名翠绿 + 尾缀 +，
##      变动数值翠绿），停顿 0.35s 后缩小飞向顶栏牌库图标并关闭浮层。
##
## 纪律：
##   · 纯程序化 2D 矢量绘制（多边形 + 抗锯齿描边），不等待任何外部美术资产；
##   · 任何观感数字 / 颜色都读 juice_config，脚本不写死；
##   · 点击任意位置 = 加速播完（只影响回放速度，不改任何规则数据）。

signal finished

const Juice := preload("res://Screens/world/art/juice_config.gd")
const RunCards := preload("res://Screens/run/RunCards.gd")
const CARD_SCENE := "res://Screens/hud/\u5361\u724c.tscn"

@onready var _blur: ColorRect = %Blur
@onready var _card_stage: Control = %CardStage
@onready var _sparks: CPUParticles2D = %Sparks
@onready var _title: Label = %Title
@onready var _hint: Label = %Hint

var _card: Control = null
var _hammer: Control = null
var _tween: Tween = null
var _playing := false
var _phase := "idle"
var _strikes := 0
var _finished_count := 0
var _card_size := Vector2(200, 326)
var _deck_rect := Rect2()
var _after_meta: Dictionary = {}
var _accel := false
## 卡面被释放后仍要能读出"最终卡名 / 颜色"（自检与截图断言用）。
var _last_name := ""
var _last_color := ""


## 灵体锻锤：纯矢量（锤头 + 锤柄 + 冷金/浅蓝灵光），绕锤柄末端旋转砸击。
class HammerArt extends Control:
	var glow_color := Color(0.75, 0.85, 1.0, 1.0)
	var edge_color := Color(0.95, 0.83, 0.54, 1.0)
	var strength := 0.86

	func _ready() -> void:
		mouse_filter = Control.MOUSE_FILTER_IGNORE
		pivot_offset = Vector2(70, 150)
		queue_redraw()

	func _draw() -> void:
		var a := clampf(strength, 0.0, 1.0)
		var aura := glow_color
		aura.a = 0.10 * a
		draw_circle(Vector2(70, 96), 66.0, aura)
		var aura2 := glow_color
		aura2.a = 0.16 * a
		draw_circle(Vector2(70, 78), 44.0, aura2)

		var head := PackedVector2Array([
			Vector2(20, 12), Vector2(120, 12), Vector2(132, 24), Vector2(132, 44),
			Vector2(120, 56), Vector2(20, 56), Vector2(8, 44), Vector2(8, 24),
		])
		var handle := PackedVector2Array([
			Vector2(61, 56), Vector2(79, 56), Vector2(76, 148), Vector2(64, 148),
		])
		var fill := glow_color
		fill.a = 0.30 * a
		draw_colored_polygon(head, fill)
		draw_colored_polygon(handle, fill)
		var edge := edge_color
		edge.a = 0.92 * a
		draw_polyline(head, edge, 2.2, true)
		draw_polyline(PackedVector2Array([head[0], head[head.size() - 1]]), edge, 2.2, true)
		draw_polyline(handle, edge, 1.8, true)
		var inner := glow_color
		inner.a = 0.55 * a
		draw_polyline(PackedVector2Array([
			Vector2(26, 20), Vector2(114, 20), Vector2(122, 30), Vector2(122, 44),
		]), inner, 1.2, true)
		# 锤头中心的灵体符文点
		var rune := Color(1.0, 0.94, 0.72, 0.75 * a)
		draw_circle(Vector2(70, 34), 5.0, rune)


func _ready() -> void:
	visible = false
	mouse_filter = Control.MOUSE_FILTER_STOP
	_title.text = I18n.t("run.upgrade.title")
	_hint.text = I18n.t("run.upgrade.hint")
	_hammer = HammerArt.new()
	_hammer.name = "PhantomHammer"
	_hammer.size = Vector2(140, 160)
	add_child(_hammer)
	_hammer.visible = false
	_card_size = Juice.upgrade_card_size()
	_configure_sparks()


func _configure_sparks() -> void:
	_sparks.amount = maxi(Juice.upgrade_spark_count(), 1)
	_sparks.lifetime = Juice.upgrade_spark_sec()
	_sparks.one_shot = true
	_sparks.explosiveness = 1.0
	_sparks.direction = Vector2(0, -1)
	_sparks.spread = 62.0
	_sparks.gravity = Vector2(0, 520)
	_sparks.initial_velocity_min = Juice.upgrade_spark_speed() * 0.35
	_sparks.initial_velocity_max = Juice.upgrade_spark_speed()
	_sparks.scale_amount_min = Juice.upgrade_spark_size() * 0.6
	_sparks.scale_amount_max = Juice.upgrade_spark_size()
	_sparks.color = Juice.upgrade_spark_color()
	_sparks.emitting = false


func is_playing() -> bool:
	return _playing


## 播一次升级演出。`deck_rect` = 顶栏牌库图标的全局矩形（飞牌终点）。
func play(card_id: String, planning: Dictionary, units_doc: Dictionary, all_vars: Dictionary,
		deck_rect: Rect2) -> void:
	if _playing:
		return
	var def := RunCards.find_card(planning, card_id)
	if def.is_empty():
		return
	_deck_rect = deck_rect
	_playing = true
	_accel = false
	_strikes = 0
	_phase = "center"
	_last_name = ""
	_last_color = ""
	visible = true
	modulate.a = 1.0
	_after_meta = RunCards.meta(RunCards.row(planning, card_id, true), planning, units_doc, all_vars)
	var before_meta := RunCards.meta(RunCards.row(planning, card_id, false), planning,
		units_doc, all_vars)
	_mount_card(before_meta)
	_apply_backdrop()
	_place_hammer()
	_start_timeline()


func _mount_card(meta: Dictionary) -> void:
	if _card != null and is_instance_valid(_card):
		_card.queue_free()
	_card = (load(CARD_SCENE) as PackedScene).instantiate() as Control
	_card.name = "UpgradeCard"
	_card_stage.add_child(_card)
	_card.call("set_preview", true)
	_card.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_card.custom_minimum_size = _card_size
	_card.size = _card_size
	_card.pivot_offset = _card_size * 0.5
	_card.call("setup", meta)
	_card.scale = Vector2.ONE * Juice.upgrade_card_scale() * Juice.upgrade_card_enter_scale()
	_center_card()


func _center_card() -> void:
	if _card == null or not is_instance_valid(_card):
		return
	var center := size * 0.5
	_card.position = center - _card_size * _card.scale * 0.5


func _apply_backdrop() -> void:
	var mat := _blur.material as ShaderMaterial
	if mat != null:
		mat.set_shader_parameter("blur_radius_px", Juice.upgrade_blur_radius())
		mat.set_shader_parameter("blur_samples", Juice.upgrade_blur_samples())
		mat.set_shader_parameter("dim_amount", Juice.upgrade_dim_alpha())
	_blur.visible = true


func _place_hammer() -> void:
	if _card == null or not is_instance_valid(_card):
		return
	var off := Juice.upgrade_hammer_offset()
	_hammer.visible = true
	_hammer.modulate.a = 0.0
	_hammer.strength = Juice.upgrade_hammer_alpha()
	_hammer.glow_color = Juice.upgrade_hammer_glow_color()
	_hammer.edge_color = Juice.upgrade_hammer_edge_color()
	_hammer.scale = Vector2.ONE * Juice.upgrade_hammer_scale()
	_hammer.rotation_degrees = 0.0
	var pivot := Vector2(70, 150)
	_hammer.position = _card.get_rect().get_center() + off - pivot
	_hammer.queue_redraw()
	_sparks.position = _card.get_rect().get_center()


func _start_timeline() -> void:
	if _tween != null and _tween.is_valid():
		_tween.kill()
	_tween = create_tween()
	_tween.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)

	# ① 居中放大
	_tween.tween_property(_card, "scale", Vector2.ONE * Juice.upgrade_card_scale(),
		Juice.upgrade_center_sec())
	_tween.parallel().tween_property(_hammer, "modulate:a", 1.0, Juice.upgrade_center_sec())

	# ② 连续砸击
	var strikes := Juice.upgrade_strike_count()
	for i in range(strikes):
		_tween.tween_property(_hammer, "rotation_degrees", Juice.upgrade_hammer_windup_deg(),
			Juice.upgrade_windup_sec())
		_tween.tween_property(_hammer, "rotation_degrees", Juice.upgrade_hammer_slam_deg(),
			Juice.upgrade_slam_sec()).set_trans(Tween.TRANS_QUAD).set_ease(Tween.EASE_IN)
		_tween.tween_callback(_on_impact.bind(i, strikes - 1))
		_tween.tween_interval(Juice.upgrade_impact_pause_sec())

	# ③ 定格 → 飞向顶栏牌库
	_tween.tween_interval(Juice.upgrade_hold_sec())
	_tween.tween_callback(_mark_fly)
	var end := _deck_rect.get_center()
	if end == Vector2.ZERO:
		end = Vector2(size.x * 0.5, 42.0)
	var fly_target := end - _card_size * Juice.upgrade_fly_end_scale() * 0.5
	_tween.tween_property(_card, "position", fly_target, Juice.upgrade_fly_sec()) \
		.set_trans(Tween.TRANS_QUAD).set_ease(Tween.EASE_IN)
	_tween.parallel().tween_property(_card, "scale", Vector2.ONE * Juice.upgrade_fly_end_scale(),
		Juice.upgrade_fly_sec()).set_trans(Tween.TRANS_QUAD).set_ease(Tween.EASE_IN)
	_tween.parallel().tween_property(_card, "modulate:a", 0.0, Juice.upgrade_fly_sec())
	_tween.tween_callback(_finish)


func _on_impact(index: int, last: int) -> void:
	_strikes = index + 1
	_phase = "strike_%d" % _strikes
	_shake_card()
	_burst_sparks()
	if index == last:
		_phase = "morph"
		_swap_to_upgraded()
		_dissolve_hammer()


## 卡面顿挫：小幅左右抖动后归位（只动子节点，不动整层）。
func _shake_card() -> void:
	if _card == null or not is_instance_valid(_card):
		return
	var amp := Juice.upgrade_shake_px()
	var sec := Juice.upgrade_shake_sec()
	var base := _card.position
	var tw := create_tween().set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	tw.tween_property(_card, "position", base + Vector2(amp, -amp * 0.4), sec * 0.5)
	tw.tween_property(_card, "position", base + Vector2(-amp, amp * 0.4), sec * 0.5)
	tw.tween_property(_card, "position", base, sec * 0.6)


func _burst_sparks() -> void:
	if _sparks == null or not is_instance_valid(_sparks):
		return
	if _card != null and is_instance_valid(_card):
		_sparks.position = _card.get_rect().get_center() + Vector2(0, _card_size.y * 0.12)
	_sparks.restart()
	_sparks.emitting = true


## 第 3 锤：切到升级后数据 → 名称翠绿 + `+`，变动数值翠绿，卡面轻微弹跳高亮。
func _swap_to_upgraded() -> void:
	if _card == null or not is_instance_valid(_card):
		return
	_card.call("setup", _after_meta)
	_capture_title()
	var tw := create_tween().set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	var base := Juice.upgrade_card_scale()
	var punch := Juice.upgrade_morph_punch_scale()
	var flash_base := Juice.upgrade_morph_flash_color()
	var gain := Juice.upgrade_morph_flash_gain()
	var flash := Color(flash_base.r * gain, flash_base.g * gain, flash_base.b * gain, 1.0)
	tw.tween_property(_card, "scale", Vector2.ONE * (base * punch), Juice.upgrade_title_flash_sec() * 0.4)
	tw.parallel().tween_property(_card, "modulate", flash, Juice.upgrade_title_flash_sec() * 0.4)
	tw.tween_property(_card, "scale", Vector2.ONE * base, Juice.upgrade_title_flash_sec() * 0.6)
	tw.parallel().tween_property(_card, "modulate", Color(1, 1, 1, 1),
		Juice.upgrade_title_flash_sec() * 0.6)


func _dissolve_hammer() -> void:
	if _hammer == null or not is_instance_valid(_hammer):
		return
	var tw := create_tween().set_parallel(true).set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	var sec := Juice.upgrade_dissolve_sec()
	tw.tween_property(_hammer, "modulate:a", 0.0, sec)
	tw.tween_property(_hammer, "scale", _hammer.scale * Juice.upgrade_dissolve_scale(), sec)
	tw.chain().tween_callback(func() -> void:
		if is_instance_valid(_hammer):
			_hammer.visible = false)


func _mark_fly() -> void:
	_phase = "fly"


func _finish() -> void:
	_playing = false
	_phase = "done"
	_finished_count += 1
	_capture_title()
	visible = false
	modulate.a = 1.0
	if _card != null and is_instance_valid(_card):
		_card.queue_free()
	_card = null
	_hammer.visible = false
	_sparks.emitting = false
	finished.emit()


## 点击任意位置：整段演出加速（点第二下恢复常速也无意义，保持加速到结束）。
func _gui_input(event: InputEvent) -> void:
	if not _playing or _accel:
		return
	if event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		if mb.pressed and mb.button_index == MOUSE_BUTTON_LEFT:
			_accel = true
			if _tween != null and _tween.is_valid():
				_tween.set_speed_scale(Juice.upgrade_accel_scale())
			accept_event()


## 记录当前卡面真实生效的卡名 / 颜色（第 3 锤切到升级数据后调用；释放后仍可读）。
func _capture_title() -> void:
	if _card == null or not is_instance_valid(_card) or not _card.has_method("title_visual_probe"):
		return
	var tv := String(_card.call("title_visual_probe"))
	_last_name = _field(tv, "text=")
	_last_color = _field(tv, "color=")


func probe_text() -> String:
	var name_color := _last_color
	var name_text := _last_name
	if _card != null and is_instance_valid(_card) and _card.has_method("title_visual_probe"):
		var tv := String(_card.call("title_visual_probe"))
		name_color = _field(tv, "color=")
		name_text = _field(tv, "text=")
	return "playing=%d phase=%s strikes=%d finished=%d total=%.2f accel=%d name=%s color=%s" % [
		1 if _playing else 0, _phase, _strikes, _finished_count, Juice.upgrade_total_sec(),
		1 if _accel else 0, name_text, name_color]


func _field(src: String, prefix: String) -> String:
	for part in src.split("|"):
		if part.begins_with(prefix):
			return part.substr(prefix.length())
	return ""
