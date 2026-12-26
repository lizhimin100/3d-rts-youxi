extends Control
## 职责：把场上**每一名单兵**的血条、血条正下方的**天赋栏**、血条右侧的**战斗状态简标**
##       画在 3D 之上。
## 属于：Screens/world/units（表现层）
##
## 2026-11-28 第 1 棒（头顶接口重塑）：
##   · **天赋栏**（`单位天赋栏.tscn`）只读 UnitView.Talents —— 长期特性；
##     当前阶段全单位天赋为空 → 整栏隐藏（不再把临时 Buff 塞进血条下面）；
##   · **战斗状态简标**（`单位状态简标.tscn`）只读 kind=combat_state 的状态：
##     红剑（攻击强化）/ 破碎暗红剑（攻击削弱）/ 蓝盾（护甲强化）/ 裂纹蓝盾（破甲）；
##     没有状态时**一个图标都不画**；
##   · 旧版"血条下圆形状态圆标"已物理下线：粮食/视野/狂暴只进信息面板。
##
## 口径：
##   · 一条血条 = 一名单兵；满血且未选中的人不画（60 个人同时挂血条会糊住战场）；
##   · 只读 UnitView 的 hp / max_hp / statuses / talents，不写任何规则。

const BAR_W := 24.0
const BAR_H := 3.5
const PLAYER_EDGE := Color(0.36, 0.62, 0.95)
const ENEMY_EDGE := Color(0.92, 0.42, 0.34)
const BG := Color(0.04, 0.05, 0.07, 0.78)
## 天赋栏与血条的间距（像素）
const TALENT_GAP := 3.0
## 战斗状态简标与血条右缘的间距（像素）
const BADGE_GAP := 3.0
const POOL_MAX := 64

const TALENT_SCENE := "res://Screens/hud/" + "\u5355\u4f4d\u5929\u8d4b\u680f.tscn"
const BADGE_SCENE := "res://Screens/hud/" + "\u5355\u4f4d\u72b6\u6001\u7b80\u6807.tscn"

## 表现调参：塔血条的高度 / 宽度（Content/data/juice_config.json，制作人可实时改）
const Juice := preload("res://Screens/world/art/juice_config.gd")

var _view: Dictionary = {}
var _camera: Camera3D = null
var _selected: Array = []
var _status_meta: Dictionary = {}
var _talent_meta: Dictionary = {}
## 地面高度查询（`height_at(x, z) -> 米`）。2026-12-05 BATON_4：
## 血条以前用**绝对 Y**（塔 5.00 / 人 2.12），而战场是带台地的地形 ——
## 塔站在 -2 m 的下沉区时，血条会飘到塔顶上方 2 m、甚至钻进顶栏。
## 现在统一写成「地面高度 + 血条高度」，与模型贴地用的是同一个函数。
var _ground: Callable = Callable()
## 单位定义表（只读 units.json 的 model_scale）：塔的血条高度要按**这座塔自己的体量**算。
## 哨塔 0.18 / 箭塔 0.14 / 壁垒塔 0.14 —— 同一个 5.00 m 锚点会让矮塔的血条飘出 1.4 m。
var _defs: Dictionary = {}
var _tower_ref_scale := 0.0
var _talent_pool: Array[Control] = []
var _badge_pool: Array[Control] = []
var _talent_scene: PackedScene = null
var _badge_scene: PackedScene = null
var _talents_drawn := 0
var _badges_drawn := 0
var _bars_with_talent := 0
var _bars_with_badge := 0
## 诊断读数（自检/截图读）：本次 _draw 真正画出来的**塔血条**条数与第一条的屏幕坐标。
## 2026-12-05 BATON_4：塔放大后必须能证明"血条真的画在塔顶上方"，而不是被跳过。
var _tower_bars := 0
var _tower_bar_sp := ""


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	set_anchors_preset(Control.PRESET_FULL_RECT)
	size = get_viewport_rect().size
	get_viewport().size_changed.connect(func() -> void: size = get_viewport_rect().size)
	_talent_scene = load(TALENT_SCENE) as PackedScene
	_badge_scene = load(BADGE_SCENE) as PackedScene


## 地面高度函数（战场/规划场景的 `terrain.height_at`）：血条与模型用同一份贴地口径。
func set_ground(fn: Callable) -> void:
	_ground = fn


## 单位定义表（units.json 的 rows）：只用来读 `model_scale`，不推任何规则。
func set_defs(defs: Dictionary) -> void:
	_defs = defs
	_tower_ref_scale = 0.0
	var ref: Dictionary = _defs.get("watchtower_bolt", {})
	if not ref.is_empty():
		_tower_ref_scale = float(ref.get("model_scale", 0.0))


func set_view(view: Dictionary, camera: Camera3D, selected: Array = [],
		status_meta: Dictionary = {}, talent_meta: Dictionary = {}) -> void:
	_view = view
	_camera = camera
	_selected = selected
	if not status_meta.is_empty():
		_status_meta = status_meta
	if not talent_meta.is_empty():
		_talent_meta = talent_meta
	_sync_overlays()
	queue_redraw()


func _sync_overlays() -> void:
	_talents_drawn = 0
	_badges_drawn = 0
	_bars_with_talent = 0
	_bars_with_badge = 0
	if _camera == null or not is_instance_valid(_camera):
		_hide_all(_talent_pool)
		_hide_all(_badge_pool)
		return
	var vp := get_viewport_rect().size
	var used_t := 0
	var used_b := 0
	for s in _view.get("units", []):
		var sq: Dictionary = s
		var hp := float(sq.get("hp", 0.0))
		var max_hp := float(sq.get("max_hp", 1.0))
		if hp <= 0.0 or max_hp <= 0.0:
			continue
		var sel := _selected.has(int(sq.get("id", 0)))
		if not sel and hp >= max_hp - 0.01:
			continue
		var sp := _camera.unproject_position(Vector3(float(sq.get("x", 0.0)), _bar_height(sq), float(sq.get("z", 0.0))))
		if sp.x < -80.0 or sp.x > vp.x + 80.0 or sp.y < -60.0 or sp.y > vp.y + 80.0:
			continue
		var talents: Array = sq.get("talents", [])
		if not talents.is_empty():
			var bar := _take(_talent_pool, _talent_scene, used_t, "TalentBar")
			if bar != null:
				used_t += 1
				var n := int(bar.call("apply", talents, _talent_meta))
				if n > 0:
					bar.position = Vector2(sp.x - bar.size.x * 0.5, sp.y + BAR_H + TALENT_GAP)
					_talents_drawn += n
					_bars_with_talent += 1
		var badges := _body_states(sq.get("statuses", []))
		if badges.size() > 0:
			var badge := _take(_badge_pool, _badge_scene, used_b, "StateBadges")
			if badge != null:
				used_b += 1
				var n2 := int(badge.call("apply", badges, _status_meta))
				if n2 > 0:
					badge.position = Vector2(sp.x + BAR_W * 0.5 + BADGE_GAP, sp.y - 2.0)
					_badges_drawn += n2
					_bars_with_badge += 1
	for i in range(used_t, _talent_pool.size()):
		_talent_pool[i].visible = false
	for j in range(used_b, _badge_pool.size()):
		_badge_pool[j].visible = false


## 从状态里挑出**要画在头顶的**条目：
##   · BATON_9 的 StS 六状态（family=sts / display_on_unit=true / 0 层不画），按数据顺序排；
##   · 旧 combat_state 的 attack / armor 两槽（同槽只留一条，后出现的覆盖先出现的）。
func _body_states(statuses: Array) -> Array:
	var out: Array = []
	if statuses.is_empty():
		return out
	var sts: Array = []
	var by_slot := {}
	for raw in statuses:
		var st: Dictionary = raw
		var sid := String(st.get("id", ""))
		var meta: Dictionary = _status_meta.get(sid, {})
		if String(meta.get("family", "")) == "sts":
			if int(st.get("stacks", 0)) == 0 or not bool(meta.get("display_on_unit", false)):
				continue
			sts.append({"id": sid, "stacks": int(st.get("stacks", 0)), "order": int(meta.get("order", 99))})
			continue
		if String(meta.get("kind", "")) != "combat_state":
			continue
		var slot := String(meta.get("combat_slot", ""))
		if slot.is_empty():
			continue
		by_slot[slot] = {"id": sid, "stacks": int(st.get("stacks", 1))}
	sts.sort_custom(func(a: Dictionary, b: Dictionary) -> bool: return int(a["order"]) < int(b["order"]))
	for row in sts:
		out.append({"id": row["id"], "stacks": row["stacks"]})
	for slot in ["attack", "armor"]:
		if by_slot.has(slot):
			out.append(by_slot[slot])
	return out


func _take(pool: Array[Control], scene: PackedScene, index: int, prefix: String) -> Control:
	if scene == null:
		return null
	while pool.size() <= index and pool.size() < POOL_MAX:
		var b := scene.instantiate() as Control
		if b == null:
			break
		b.name = "%s%d" % [prefix, pool.size()]
		b.mouse_filter = Control.MOUSE_FILTER_IGNORE
		add_child(b)
		pool.append(b)
	if index < pool.size():
		pool[index].visible = true
		return pool[index]
	return null


func _hide_all(pool: Array[Control]) -> void:
	for c in pool:
		if is_instance_valid(c):
			c.visible = false


func _bar_height(sq: Dictionary) -> float:
	return ModelFactory.bar_height(_defs.get(sq.get("unit_id", ""), {}))


func _draw() -> void:
	if _camera == null or _view.is_empty() or not is_instance_valid(_camera):
		return
	_tower_bars = 0
	_tower_bar_sp = ""
	var vp := get_viewport_rect().size
	for s in _view.get("units", []):
		var sq: Dictionary = s
		var hp := float(sq.get("hp", 0.0))
		var max_hp := float(sq.get("max_hp", 1.0))
		if hp <= 0.0 or max_hp <= 0.0:
			continue
		var sel := _selected.has(int(sq.get("id", 0)))
		# 2026-11-29 第 6 棒：**防御塔永远挂牌**（它是战场上最需要被读血量的实体，
		# 不能因为"满血未选中"就被藏起来）；普通单兵仍按老口径只在掉血/选中时画。
		var is_tower := bool(sq.get("is_tower", false))

		if not sel and not is_tower and hp >= max_hp - 0.01:
			continue
		# 塔比人高得多：血条高度/宽度全部走 juice_config.json（塔体型缩小后不再写死 3.7）。
		var bar_y := Juice.tower_hpbar_height() if is_tower else _bar_height(sq)
		if is_tower and _tower_ref_scale > 0.0:
			# 按"这座塔自己的 model_scale"等比缩放血条锚点：高塔 5.00 m，矮塔按比例落下来。
			var def: Dictionary = _defs.get(String(sq.get("unit_id", "")), {})
			var ms := float(def.get("model_scale", 0.0))
			if ms > 0.0:
				bar_y *= ms / _tower_ref_scale
		var bar_w := Juice.tower_hpbar_width() if is_tower else BAR_W
		var bar_h := Juice.tower_hpbar_height_px() if is_tower else BAR_H
		var ux := float(sq.get("x", 0.0))
		var uz := float(sq.get("z", 0.0))
		var gy := 0.0
		if _ground.is_valid():
			gy = float(_ground.call(ux, uz))
		var sp := _camera.unproject_position(Vector3(ux, gy + bar_y, uz))
		if sp.x < -40.0 or sp.x > vp.x + 40.0 or sp.y < -20.0 or sp.y > vp.y + 40.0:
			continue
		var frac := clampf(hp / max_hp, 0.0, 1.0)
		var x := sp.x - bar_w * 0.5
		var y := sp.y
		if is_tower:
			_tower_bars += 1
			if _tower_bar_sp.is_empty():
				_tower_bar_sp = "%.0f,%.0f" % [sp.x, sp.y]
		var bg_a := 0.92 if is_tower else 1.0
		draw_rect(Rect2(x - 1.5 if is_tower else x - 1.0, y - 1.5 if is_tower else y - 1.0,
			bar_w + (3.0 if is_tower else 2.0), bar_h + (3.0 if is_tower else 2.0)),
			Color(BG.r, BG.g, BG.b, BG.a * bg_a))
		draw_rect(Rect2(x, y, bar_w, bar_h), Color(0.16, 0.18, 0.2, 0.9))
		draw_rect(Rect2(x, y, bar_w * frac, bar_h), _hp_color(frac))
		var edge := PLAYER_EDGE if int(sq.get("side", 0)) == 0 else ENEMY_EDGE
		draw_rect(Rect2(x - 1.5 if is_tower else x - 1.0, y - 1.5 if is_tower else y - 1.0,
			bar_w + (3.0 if is_tower else 2.0), bar_h + (3.0 if is_tower else 2.0)),
			edge, false, 1.5 if is_tower else 1.0)


func _hp_color(frac: float) -> Color:
	if frac > 0.55:
		return Color(0.42, 0.78, 0.38)
	if frac > 0.28:
		return Color(0.9, 0.76, 0.3)
	return Color(0.88, 0.3, 0.28)


## 旧版血条下状态圆标已下线：恒 0（保留探针字段，旧的截图断言不会因为字段消失而炸）。
func chip_count() -> int:
	return 0


func talent_count() -> int:
	return _talents_drawn


func badge_count() -> int:
	return _badges_drawn


func iface_probe() -> String:
	return "talent_bars=%d talents=%d badge_bars=%d badges=%d chips=0 tower_bars=%d tower_at=%s" % [
		_bars_with_talent, _talents_drawn, _bars_with_badge, _badges_drawn,
		_tower_bars, _tower_bar_sp]
