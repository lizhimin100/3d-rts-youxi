extends Control
## 职责：把场上**每一名单兵**的血条（和血条正下方的**圆形状态栏**）画在 3D 之上。
## 属于：Screens/world/units（表现层）
##
## 口径：
##   · 单兵制：一条血条 = 一个人（不再有"小队聚合血条"）；
##   · 满血的人不画 —— 60 个人同时挂血条会把战场糊住；挨过打才出现，
##     选中的人永远显示（信息优先）；
##   · 状态栏只在有状态时出现（`单位状态栏.tscn` 自己会隐藏），单行最多 4 个 + "+N"；
##     状态数据来自 Model 的 `UnitView.Statuses`，展示元数据来自 status_effects.json；
##   · 只读 UnitView 的 hp / max_hp / statuses；不写任何规则。

const BAR_W := 24.0
const BAR_H := 3.5
const PLAYER_EDGE := Color(0.36, 0.62, 0.95)
const ENEMY_EDGE := Color(0.92, 0.42, 0.34)
const BG := Color(0.04, 0.05, 0.07, 0.78)
## 状态栏与血条的间距（像素）
const STATUS_GAP := 3.0
## 状态栏节点池上限（一场最多 220 名单兵；实际同时可见的远小于这个数）
const STATUS_POOL_MAX := 64

const STATUS_BAR_SCENE := "res://Screens/hud/" + "\u5355\u4f4d\u72b6\u6001\u680f.tscn"

var _view: Dictionary = {}
var _camera: Camera3D = null
var _selected: Array = []
var _status_meta: Dictionary = {}
var _pool: Array[Control] = []
var _bar_scene: PackedScene = null
var _chips_drawn := 0
var _bars_with_status := 0


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	set_anchors_preset(Control.PRESET_FULL_RECT)
	size = get_viewport_rect().size
	get_viewport().size_changed.connect(func() -> void: size = get_viewport_rect().size)
	_bar_scene = load(STATUS_BAR_SCENE) as PackedScene


func set_view(view: Dictionary, camera: Camera3D, selected: Array = [],
		status_meta: Dictionary = {}) -> void:
	_view = view
	_camera = camera
	_selected = selected
	if not status_meta.is_empty():
		_status_meta = status_meta
	_sync_status_bars()
	queue_redraw()


## 状态栏池：按"这一帧要画血条的人"顺序复用，多余的隐藏。
## 只在这里 new 节点（`_draw` 里不建节点，避免每帧改树）。
func _sync_status_bars() -> void:
	_chips_drawn = 0
	_bars_with_status = 0
	if _bar_scene == null or _camera == null or not is_instance_valid(_camera):
		return
	var vp := get_viewport_rect().size
	var used := 0
	for s in _view.get("units", []):
		var sq: Dictionary = s
		var hp := float(sq.get("hp", 0.0))
		var max_hp := float(sq.get("max_hp", 1.0))
		if hp <= 0.0 or max_hp <= 0.0:
			continue
		var sel := _selected.has(int(sq.get("id", 0)))
		if not sel and hp >= max_hp - 0.01:
			continue
		var statuses: Array = sq.get("statuses", [])
		if statuses.is_empty():
			continue
		var sp := _camera.unproject_position(Vector3(float(sq.get("x", 0.0)), 2.12, float(sq.get("z", 0.0))))
		if sp.x < -60.0 or sp.x > vp.x + 60.0 or sp.y < -40.0 or sp.y > vp.y + 60.0:
			continue
		var bar := _take_bar(used)
		if bar == null:
			break
		used += 1
		var n := int(bar.call("apply", statuses, _status_meta))
		if n <= 0:
			continue
		bar.position = Vector2(sp.x - bar.size.x * 0.5, sp.y + BAR_H + STATUS_GAP)
		_chips_drawn += n
		_bars_with_status += 1
	for i in range(used, _pool.size()):
		_pool[i].visible = false


func _take_bar(index: int) -> Control:
	while _pool.size() <= index and _pool.size() < STATUS_POOL_MAX:
		var b := _bar_scene.instantiate() as Control
		if b == null:
			break
		b.name = "StatusBar%d" % _pool.size()
		b.mouse_filter = Control.MOUSE_FILTER_IGNORE
		add_child(b)
		_pool.append(b)
	if index < _pool.size():
		_pool[index].visible = true
		return _pool[index]
	return null


func _draw() -> void:
	if _camera == null or _view.is_empty() or not is_instance_valid(_camera):
		return
	var vp := get_viewport_rect().size
	for s in _view.get("units", []):
		var sq: Dictionary = s
		var hp := float(sq.get("hp", 0.0))
		var max_hp := float(sq.get("max_hp", 1.0))
		if hp <= 0.0 or max_hp <= 0.0:
			continue
		var sel := _selected.has(int(sq.get("id", 0)))
		if not sel and hp >= max_hp - 0.01:
			continue
		var sp := _camera.unproject_position(Vector3(float(sq.get("x", 0.0)), 2.12, float(sq.get("z", 0.0))))
		if sp.x < -40.0 or sp.x > vp.x + 40.0 or sp.y < -20.0 or sp.y > vp.y + 40.0:
			continue
		var frac := clampf(hp / max_hp, 0.0, 1.0)
		var x := sp.x - BAR_W * 0.5
		var y := sp.y
		draw_rect(Rect2(x - 1.0, y - 1.0, BAR_W + 2.0, BAR_H + 2.0), BG)
		draw_rect(Rect2(x, y, BAR_W, BAR_H), Color(0.16, 0.18, 0.2, 0.9))
		draw_rect(Rect2(x, y, BAR_W * frac, BAR_H), _hp_color(frac))
		var edge := PLAYER_EDGE if int(sq.get("side", 0)) == 0 else ENEMY_EDGE
		draw_rect(Rect2(x - 1.0, y - 1.0, BAR_W + 2.0, BAR_H + 2.0), edge, false, 1.0)


func _hp_color(frac: float) -> Color:
	if frac > 0.55:
		return Color(0.42, 0.78, 0.38)
	if frac > 0.28:
		return Color(0.9, 0.76, 0.3)
	return Color(0.88, 0.3, 0.28)


## 探针（截图/自检读运行时真值）：`bars=<有状态的单位数> chips=<画出的圆标数> pool=<池大小>`。
func chip_count() -> int:
	return _chips_drawn


func status_probe() -> String:
	return "bars=%d chips=%d pool=%d" % [_bars_with_status, _chips_drawn, _pool.size()]
