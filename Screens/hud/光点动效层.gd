extends Control
## 职责：**结算光团层**（战后分伤的唯一绘制层，2026-12-05 BATON_8 重写）——
##       ① 幸存非塔单兵**原地**化作 `pop_weight` 颗悬停呼吸的金色光团（不再汇聚到底部面板）；
##       ② RTS 框选矩形 / 单选 / 双击全选 / 右键取消；
##       ③ 高辨识度动态贝塞尔瞄准箭头（选中光团 → 指针）；
##       ④ 已分配光团连一条微弱暗金指向光丝（预锁定态）；
##       ⑤ 确认轰击：蓄力收束 → 连珠弧线飞撞（拖尾）→ 每颗命中回调（顿帧/白闪/跳字由敌人格演）。
## 属于：Screens/hud（全屏自绘，mouse_filter = IGNORE，绝不挡输入）
##
## 纪律：
##   · 只画与算屏幕位置：**还剩几点、能分给谁、扣多少血全部由 Model 的 DamageAllocation 决定**；
##   · 光团与点数是 1:1（一颗 = 一点）；哪颗属于哪个敌人由 `sync_rows` 从 Model 反向推导，
##     界面绝不自己维护第二份"已分配数"；
##   · 自绘 Control 不画文字（字体要 _ready 缓存，这里干脆不用）；
##   · 所有时长/半径/弧度/颜色读 `juice_config.json` 的 allocation 块。

const Juice := preload("res://Screens/world/art/juice_config.gd")

@export var pool_color := Color(0.949, 0.831, 0.541, 1.0)
@export var aim_color := Color(0.902, 0.761, 0.396, 0.95)
@export var aim_bad_color := Color(0.78, 0.32, 0.26, 0.72)
@export var select_color := Color(1.0, 0.86, 0.52, 1.0)

## 一颗光团的运行时数据（Dictionary 便于 GDScript 内快速遍历）
##   idx / home / assigned / sel / phase(emerge|idle|charge|strike|gone) / t / delay / seed
var _orbs: Array[Dictionary] = []
## BATON_14：从模型胸口升腾到悬停位的时长（读 juice_config 的 settle 段）。
var _emerge_dur := 0.28
var _emerge_rise := 54.0
## 原地"化光"特效（光柱 + 扩散环）
var _vanish: Array[Dictionary] = []
## 命中爆环
var _rings: Array[Dictionary] = []
## 敌人下标 → 头像中心（画指向光丝 / 飞撞终点）
var _targets: Dictionary = {}
var _box_active := false
var _box_from := Vector2.ZERO
var _box_to := Vector2.ZERO
## 松开后仍保留一圈"选区余晖"：玩家一眼知道"现在选中的是这一片"
var _box_keep := Rect2()
var _box_keep_on := false
var _aim_active := false
var _aim_to := Vector2.ZERO
var _aim_valid := false
var _t := 0.0
var _striking := false
var _probe := "orbs=0"
## BATON_11：这一批光团的颜色。分配态 = 金色；玩家战败反击 = 暗红。
var _batch_color := Color(0.949, 0.831, 0.541, 1.0)
## 反击模式（敌方光团飞撞玩家头像）：charge / fly 两段；由 raid_run 推进。
var _raid_mode := false
var _raid_target := Vector2.ZERO
## BATON_14：本批只发射这些敌人下标的光团（空 = 全部已分配的都发射）。
var _strike_targets: Array = []


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	set_anchors_preset(Control.PRESET_FULL_RECT)
	size = get_viewport_rect().size
	get_viewport().size_changed.connect(func() -> void: size = get_viewport_rect().size)
	set_process(false)


# ===========================================================================
# 生成：幸存单位原地化作光团
# ===========================================================================
## `points` = [{pos: Vector2, count: int}]（每名幸存者一条，count = 它的 pop_weight）。
## `tint` = null 时用默认金色（分配态）；玩家战败反击传暗红色。
func spawn(points: Array, tint: Variant = null) -> void:
	clear()
	_batch_color = pool_color if tint == null else (tint as Color)
	var r := Juice.alloc_orb_spread()
	var gap := Juice.alloc_orb_ring_gap()
	_emerge_dur = Juice.settle_orb_emerge_duration()
	_emerge_rise = Juice.settle_orb_emerge_rise_px()
	var vanish_sec := _emerge_dur if tint != null else Juice.alloc_vanish_sec()
	for p in points:
		var d: Dictionary = p
		var at: Vector2 = d.get("pos", Vector2.ZERO)
		var n := maxi(int(d.get("count", 1)), 1)
		# 短促的胸口亮光（模型本身保留，这里只是"能量被抽出来"的那一下）
		_vanish.append({"at": at, "t": 0.0, "dur": vanish_sec,
			"pillar": Juice.alloc_vanish_pillar()})
		for k in n:
			var ang := TAU * float(k) / float(maxi(n, 1)) + float(_orbs.size()) * 0.7
			var rad := r * (0.55 + 0.45 * float(k % 2)) + gap * float(k / 6)
			_orbs.append({
				"idx": _orbs.size(),
				"home": at + Vector2(cos(ang), sin(ang) * 0.62) * rad,
				"from": at,
				"assigned": -1,
				"sel": false,
				"phase": "emerge",
				"t": 0.0,
				"delay": 0.018 * float(k),
				"seed": float(_orbs.size()) * 1.37,
				"color": _batch_color,
			})
	set_process(true)
	queue_redraw()


# ===========================================================================
# BATON_11：敌方反击 —— 幸存敌人化作暗红光团飞撞左上角玩家头像
# ===========================================================================
## 与分配态共用同一批 `_orbs`；区别只在颜色与推进函数（charge → fly）。
func spawn_raid(points: Array, target: Vector2, color: Color) -> void:
	spawn(points, color)
	_raid_target = target
	_raid_mode = true
	set_process(true)
	queue_redraw()


## 蓄力 → 错峰弧线飞撞；每颗命中回调 on_hit（头像抖动/闪红/跳字/扣血由 HUD 演），
## 全部命中后停顿 `enemy_raid.settle_sec` 再回调 on_done（切规划/战败结算）。
func raid_run(on_hit: Callable, on_done: Callable) -> void:
	if _striking:
		return
	if _orbs.is_empty():
		if on_done.is_valid():
			on_done.call()
		return
	_striking = true
	_aim_active = false
	_box_active = false
	var charge := Juice.raid_charge_sec()
	var stagger := Juice.raid_strike_stagger()
	var dur := Juice.raid_strike_duration()
	var order := 0
	var last := 0.0
	for o in _orbs:
		var d: Dictionary = o
		d["phase"] = "raid_charge"
		d["t"] = 0.0
		d["glow"] = 1.0
		last = maxf(last, float(order) * stagger + dur)
		order += 1
	set_process(true)
	queue_redraw()
	await get_tree().create_timer(charge, true, false, true).timeout
	var k := 0
	for o in _orbs:
		var d2: Dictionary = o
		d2["phase"] = "raid_fly"
		d2["t"] = 0.0
		d2["from"] = d2.get("home", Vector2.ZERO)
		d2["delay"] = float(k) * stagger
		d2["dur"] = dur
		k += 1
	queue_redraw()
	# 逐颗命中回调（与 strike 同一套真实时间等待；不受顿帧影响）
	var total := order
	var fired := 0
	var wait := maxf(last, 0.001)
	var elapsed := 0.0
	var step := 0.016
	while elapsed < wait + 0.02:
		await get_tree().create_timer(step, true, false, true).timeout
		elapsed += step
		while fired < total:
			var t_hit := float(fired) * stagger + dur
			if elapsed + 1e-4 < t_hit:
				break
			fired += 1
			if on_hit.is_valid():
				on_hit.call(fired)
	var settle := Juice.raid_settle_sec()
	if settle > 0.0:
		await get_tree().create_timer(settle, true, false, true).timeout
	_striking = false
	_raid_mode = false
	if on_done.is_valid():
		on_done.call()


## 反击读数（截图/自检）：跟着飞行/命中刷。
func raid_probe_text() -> String:
	var flying := 0
	var charged := 0
	for o in _orbs:
		var ph := String((o as Dictionary).get("phase", ""))
		if ph == "raid_fly":
			flying += 1
		elif ph == "raid_charge":
			charged += 1
	return "raid=%d charge=%d fly=%d target=%d,%d" % [
		1 if _raid_mode else 0, charged, flying,
		int(_raid_target.x), int(_raid_target.y)]
## rows = [{index, amount}]。保留原有归属，缺的按顺序补、多的清掉。
func sync_rows(rows: Array) -> void:
	if _striking:
		return
	var want := {}
	for r in rows:
		var d: Dictionary = r
		want[int(d.get("index", -1))] = maxi(int(d.get("amount", 0)), 0)
	# ① 保留仍然成立的归属
	for o in _orbs:
		var d: Dictionary = o
		var a := int(d.get("assigned", -1))
		if a < 0:
			continue
		if int(want.get(a, 0)) > 0:
			want[a] = int(want[a]) - 1
		else:
			d["assigned"] = -1
			d["sel"] = false
	# ② 补足差额：优先用"玩家框选的那几颗"，其余按顺序
	for key in want.keys():
		var left := int(want[key])
		if left <= 0:
			continue
		for pass_selected in [true, false]:
			if left <= 0:
				break
			for o in _orbs:
				var d: Dictionary = o
				if left <= 0:
					break
				if int(d.get("assigned", -1)) >= 0:
					continue
				if pass_selected and not bool(d.get("sel", false)):
					continue
				d["assigned"] = int(key)
				d["sel"] = false
				left -= 1
	queue_redraw()


## 设置敌人头像中心（画指向光丝 + 飞撞终点）。
func set_targets(map: Dictionary) -> void:
	_targets = map
	queue_redraw()


# ===========================================================================
# 选择（框选 / 单选 / 全选 / 取消）
# ===========================================================================
## 指针下最近的一颗**未分配**光团下标（-1 = 没有）。
func pick_at(pos: Vector2) -> int:
	var best := -1
	var best_d := Juice.alloc_orb_radius() * 3.4
	for o in _orbs:
		var d: Dictionary = o
		if int(d.get("assigned", -1)) >= 0:
			continue
		var dist := (d.get("home", Vector2.ZERO) as Vector2).distance_to(pos)
		if dist <= best_d:
			best_d = dist
			best = int(d.get("idx", -1))
	return best


func select_orb(idx: int, additive: bool = true) -> void:
	if not additive: clear_selection()
	for o in _orbs:
		var d: Dictionary = o
		if int(d.get("idx", -1)) != idx:
			continue
		if int(d.get("assigned", -1)) >= 0:
			return
		d["sel"] = true
		break
	queue_redraw()


func select_rect(rect: Rect2, additive: bool = false) -> int:
	if not additive: clear_selection()
	var n := 0
	for o in _orbs:
		var d: Dictionary = o
		if int(d.get("assigned", -1)) >= 0:
			continue
		if rect.has_point(d.get("home", Vector2.ZERO)):
			d["sel"] = true
			n += 1
	queue_redraw()
	return n


func select_all() -> int:
	var n := 0
	for o in _orbs:
		var d: Dictionary = o
		if int(d.get("assigned", -1)) < 0:
			d["sel"] = true
			n += 1
	queue_redraw()
	return n


func clear_selection() -> void:
	for o in _orbs:
		(o as Dictionary)["sel"] = false
	_box_keep_on = false
	queue_redraw()


## 选中且未分配的光团数（= 这次"落点"会打出去几点）。
func selected_count() -> int:
	var n := 0
	for o in _orbs:
		var d: Dictionary = o
		if bool(d.get("sel", false)) and int(d.get("assigned", -1)) < 0:
			n += 1
	return n


func has_selection() -> bool:
	return selected_count() > 0


## 选中光团的质心（瞄准箭头的起点）。
func centroid() -> Vector2:
	var sum := Vector2.ZERO
	var n := 0
	for o in _orbs:
		var d: Dictionary = o
		if bool(d.get("sel", false)) and int(d.get("assigned", -1)) < 0:
			sum += d.get("home", Vector2.ZERO)
			n += 1
	if n == 0:
		return get_viewport_rect().size * 0.5
	return sum / float(n)


# ===========================================================================
# 框选矩形 / 瞄准箭头
# ===========================================================================
func begin_box(pos: Vector2) -> void:
	_box_active = true
	_box_from = pos
	_box_to = pos
	queue_redraw()


func update_box(pos: Vector2) -> void:
	if not _box_active:
		return
	_box_to = pos
	queue_redraw()


func end_box() -> Rect2:
	_box_active = false
	var r := Rect2(_box_from, _box_to - _box_from).abs()
	queue_redraw()
	return r


## 记下"选区余晖"（由调用方在框选命中后调；清空选择时自动消失）。
func keep_box(rect: Rect2) -> void:
	_box_keep = rect
	_box_keep_on = rect.size.x > 0.0 and rect.size.y > 0.0
	queue_redraw()


func is_boxing() -> bool:
	return _box_active


func aim(active: bool, to: Vector2, valid: bool) -> void:
	_aim_active = active
	_aim_to = to
	_aim_valid = valid
	queue_redraw()


# ===========================================================================
# 确认轰击：蓄力 → 连珠飞撞
# ===========================================================================
## `on_hit(index)` 每颗光团命中时回调（顿帧/白闪/跳字由敌人格演）；
## `on_done()` 全部落定后回调（切下一轮/结算）。
## `only_targets` 非空 = 分批点杀：只发射这些敌人头上的光团，其余留在原地。
func strike(on_hit: Callable, on_done: Callable, only_targets: Array = []) -> void:
	if _striking:
		return
	_striking = true
	_strike_targets = only_targets.duplicate()
	_aim_active = false
	_box_active = false
	var order := 0
	var last := -1.0
	var stagger := Juice.alloc_strike_stagger()
	var dur := Juice.alloc_strike_duration()
	for o in _orbs:
		var d: Dictionary = o
		var target := int(d.get("assigned", -1))
		if target < 0:
			# BATON_14：分批点杀时，没被选中的光团**留在原地**，绝不凭空消失/浪费。
			if String(d.get("phase", "")) != "idle" and String(d.get("phase", "")) != "emerge":
				d["phase"] = "idle"
			continue
		if not _strike_targets.is_empty() and not _strike_targets.has(target):
			if String(d.get("phase", "")) != "idle" and String(d.get("phase", "")) != "emerge":
				d["phase"] = "idle"
			continue
		d["phase"] = "charge"
		d["t"] = 0.0
		d["delay"] = float(order) * stagger
		d["dur"] = dur
		d["landed"] = false
		d["sel"] = false
		last = maxf(last, float(order) * stagger + dur)
		order += 1
	set_process(true)
	queue_redraw()
	if last < 0.0:
		_striking = false
		if on_done.is_valid():
			on_done.call()
		return
	# 蓄力一拍之后再切飞行（每颗的 delay 从"飞行开始"算）
	await get_tree().create_timer(Juice.alloc_charge_sec()).timeout
	for o in _orbs:
		var d: Dictionary = o
		if String(d.get("phase", "")) == "charge":
			d["phase"] = "strike"
			d["t"] = 0.0
			d["from"] = d.get("home", Vector2.ZERO)
	queue_redraw()
	# 逐颗命中回调（用真实时间等，不受顿帧影响）
	var hits := order
	var fired := 0
	var wait := maxf(last, 0.001)
	var elapsed := 0.0
	var step := 0.016
	while elapsed < wait + 0.02:
		await get_tree().create_timer(step, true, false, true).timeout
		elapsed += step
		while fired < hits:
			# 第 fired 颗的预计命中时刻
			var t_hit := _nth_hit_time(fired)
			if elapsed + 1e-4 < t_hit:
				break
			fired += 1
			if on_hit.is_valid():
				on_hit.call(_nth_target(fired - 1))
	_striking = false
	_strike_targets = []
	if on_done.is_valid():
		on_done.call()


## 第 n 颗（按 delay 排序）的命中时刻 = delay + dur（从飞行开始算）。
func _nth_hit_time(n: int) -> float:
	var stagger := Juice.alloc_strike_stagger()
	var dur := Juice.alloc_strike_duration()
	return float(n) * stagger + dur


func _nth_target(n: int) -> int:
	var k := 0
	for o in _orbs:
		var d: Dictionary = o
		var target := int(d.get("assigned", -1))
		if target < 0:
			continue
		if not _strike_targets.is_empty() and not _strike_targets.has(target):
			continue
		if k == n:
			return target
		k += 1
	return -1


func burst(at: Vector2, color: Color) -> void:
	_rings.append({"at": at, "t": 0.0, "dur": 0.34, "color": color})
	set_process(true)
	queue_redraw()


## 所有光团的包围盒（框选钩子用来算一个"刚好罩住全部"的矩形）。
func bounds() -> Rect2:
	if _orbs.is_empty():
		return Rect2()
	var r := Rect2(_orbs[0].get("home", Vector2.ZERO), Vector2.ZERO)
	for o in _orbs:
		r = r.expand(o.get("home", Vector2.ZERO))
	return r


func clear() -> void:
	_box_keep_on = false
	_orbs.clear()
	_vanish.clear()
	_rings.clear()
	_targets.clear()
	_aim_active = false
	_box_active = false
	_striking = false
	_raid_mode = false
	_strike_targets = []
	set_process(false)
	queue_redraw()


func probe_text() -> String:
	var assigned := 0
	var sel := 0
	for o in _orbs:
		var d: Dictionary = o
		if int(d.get("assigned", -1)) >= 0: assigned += 1
		if bool(d.get("sel", false)): sel += 1
	return "orbs=%d assigned=%d sel=%d box=%d aim=%d striking=%d" % [
		_orbs.size(), assigned, sel, 1 if (_box_active or _box_keep_on) else 0,
		1 if _aim_active else 0, 1 if _striking else 0]


# ===========================================================================
# 每帧：呼吸 / 蓄力 / 飞行 / 化光 / 爆环
# ===========================================================================
func _process(delta: float) -> void:
	if _orbs.is_empty() and _vanish.is_empty() and _rings.is_empty() \
			and not _aim_active and not _box_active:
		set_process(false)
		return
	_t += delta
	var bob := Juice.alloc_orb_bob_px()
	var hz := Juice.alloc_orb_bob_hz()
	var charge_sec := Juice.alloc_charge_sec()
	var pull := Juice.alloc_charge_pull()
	var arc := Juice.alloc_strike_arc()
	var to_map := _targets
	for o in _orbs:
		var d: Dictionary = o
		d["t"] = float(d.get("t", 0.0)) + delta
		var phase := String(d.get("phase", "idle"))
		if phase == "emerge":
			# BATON_14：从模型胸口升腾抽离到悬停位（短、轻、带一点上抛弧线）。
			var te := float(d.get("t", 0.0)) - float(d.get("delay", 0.0))
			var from0: Vector2 = d.get("from", d.get("home", Vector2.ZERO))
			var home0: Vector2 = d.get("home", Vector2.ZERO)
			if te < 0.0:
				d["draw_pos"] = from0
				d["glow"] = 0.5
				continue
			var ke := clampf(te / maxf(_emerge_dur, 0.001), 0.0, 1.0)
			var ee := 1.0 - pow(1.0 - ke, 3.0)
			d["draw_pos"] = from0.lerp(home0, ee) + Vector2(0.0, -sin(ke * PI) * _emerge_rise * 0.55)
			d["glow"] = 0.6 + ee * 0.5
			if ke >= 1.0:
				d["phase"] = "idle"
				d["draw_pos"] = home0
		elif phase == "charge":
			var k := clampf(float(d["t"]) / maxf(charge_sec, 0.001), 0.0, 1.0)
			var tgt: Vector2 = to_map.get(int(d.get("assigned", -1)), Vector2.ZERO)
			var home: Vector2 = d.get("home", Vector2.ZERO)
			var dir := (home - tgt).normalized()
			d["draw_pos"] = home + dir * (pull * (1.0 - pow(1.0 - k, 2.0)))
			d["glow"] = 1.0 + k * 0.7
		elif phase == "strike":
			var t := float(d["t"]) - float(d.get("delay", 0.0))
			if t < 0.0:
				d["draw_pos"] = d.get("from", d.get("home", Vector2.ZERO))
				continue
			var dur := maxf(float(d.get("dur", 0.3)), 0.001)
			var k := clampf(t / dur, 0.0, 1.0)
			var e := k * k
			var from: Vector2 = d.get("from", d.get("home", Vector2.ZERO))
			var tgt2: Vector2 = to_map.get(int(d.get("assigned", -1)), Vector2.ZERO)
			var mid := (from + tgt2) * 0.5 + Vector2(0.0, -arc * (1.0 - 0.3 * e))
			d["draw_pos"] = _quad(from, mid, tgt2, e)
			d["glow"] = 1.0
			d["trail"] = _quad(from, mid, tgt2, maxf(e - 0.10, 0.0))
			if k >= 1.0:
				d["phase"] = "gone"
				burst(tgt2, pool_color)
		elif phase == "raid_charge":
			# 悬停蓄力：原地轻浮 + 越蓄越亮
			var k2 := clampf(float(d["t"]) / maxf(Juice.raid_charge_sec(), 0.001), 0.0, 1.0)
			var home3: Vector2 = d.get("home", Vector2.ZERO)
			var seed2 := float(d.get("seed", 0.0))
			d["draw_pos"] = home3 + Vector2(0.0, sin(_t * hz * TAU + seed2) * bob * 0.6)
			d["glow"] = 1.0 + k2 * 0.8
		elif phase == "raid_fly":
			var t2 := float(d["t"]) - float(d.get("delay", 0.0))
			if t2 < 0.0:
				d["draw_pos"] = d.get("from", d.get("home", Vector2.ZERO))
				continue
			var dur2 := maxf(float(d.get("dur", 0.34)), 0.001)
			var kf := clampf(t2 / dur2, 0.0, 1.0)
			var ef := kf * kf
			var from2: Vector2 = d.get("from", d.get("home", Vector2.ZERO))
			var tgt3 := _raid_target
			var mid2 := (from2 + tgt3) * 0.5 + Vector2(0.0, -Juice.raid_strike_arc() * (1.0 - 0.22 * ef))
			d["draw_pos"] = _quad(from2, mid2, tgt3, ef)
			d["glow"] = 1.0
			d["trail"] = _quad(from2, mid2, tgt3, maxf(ef - 0.12, 0.0))
			if kf >= 1.0:
				d["phase"] = "raid_gone"
				burst(tgt3, _batch_color)
		elif phase == "gone" or phase == "raid_gone":
			continue
		else:
			# 待分配：轻浮呼吸 + 待分配脉冲
			var home2: Vector2 = d.get("home", Vector2.ZERO)
			var seed := float(d.get("seed", 0.0))
			d["draw_pos"] = home2 + Vector2(0.0, sin(_t * hz * TAU + seed) * bob)
			d["glow"] = 1.0 + 0.06 * sin(_t * Juice.alloc_orb_pulse_hz() * TAU + seed)
	# 化光 / 爆环的老化
	var alive_v: Array[Dictionary] = []
	for v in _vanish:
		var d: Dictionary = v
		d["t"] = float(d["t"]) + delta
		if float(d["t"]) < float(d.get("dur", 0.42)):
			alive_v.append(d)
	_vanish = alive_v
	var alive_r: Array[Dictionary] = []
	for r in _rings:
		var d: Dictionary = r
		d["t"] = float(d["t"]) + delta
		if float(d["t"]) < float(d.get("dur", 0.34)):
			alive_r.append(d)
	_rings = alive_r
	queue_redraw()


# ===========================================================================
# 绘制
# ===========================================================================
func _draw() -> void:
	# ⓪ 原地化光：光柱（自下而上淡出）+ 扩散环（颜色跟随本批光团）
	for v in _vanish:
		var d: Dictionary = v
		var k := clampf(float(d.get("t", 0.0)) / maxf(float(d.get("dur", 0.42)), 0.001), 0.0, 1.0)
		var at: Vector2 = d.get("at", Vector2.ZERO)
		var h := float(d.get("pillar", 96.0)) * k
		var a := 1.0 - k
		var vc := _batch_color
		draw_line(at, at - Vector2(0, h), Color(vc.r * 1.15, vc.g * 1.08, vc.b, a * 0.55), 2.0, true)
		draw_circle(at - Vector2(0, h), 3.0 + 6.0 * (1.0 - k), Color(vc.r * 1.1, vc.g * 1.05, vc.b, a * 0.9))
		draw_arc(at, 10.0 + Juice.alloc_select_ring_radius() * k, 0.0, TAU, 26,
			Color(vc.r, vc.g, vc.b, a * 0.55), 2.0, true)

	# ① 已分配光团的"指向光丝"（画在光团下面）
	for o in _orbs:
		var d: Dictionary = o
		var a := int(d.get("assigned", -1))
		if a < 0 or String(d.get("phase", "idle")) != "idle":
			continue
		var to: Vector2 = _targets.get(a, Vector2.ZERO)
		if to == Vector2.ZERO:
			continue
		var pos: Vector2 = d.get("draw_pos", d.get("home", Vector2.ZERO))
		draw_line(pos, to, Color(pool_color.r, pool_color.g, pool_color.b,
			Juice.alloc_tether_alpha()), Juice.alloc_tether_width(), true)

	# ② 光团本体（未分配的呼吸金团；蓄力时更亮；飞行时带拖尾）
	for o in _orbs:
		var d: Dictionary = o
		if String(d.get("phase", "")) == "gone" or String(d.get("phase", "")) == "raid_gone":
			continue
		var p: Vector2 = d.get("draw_pos", d.get("home", Vector2.ZERO))
		var glow := float(d.get("glow", 1.0))
		var r := Juice.alloc_orb_radius()
		var c: Color = d.get("color", _batch_color)
		var ph := String(d.get("phase", ""))
		if ph == "strike" or ph == "raid_fly":
			if ph == "strike":
				r *= Juice.alloc_strike_orb_scale()
			else:
				r *= Juice.raid_orb_scale()
			var trail: Vector2 = d.get("trail", p)
			var ta := 0.5 if ph == "strike" else Juice.raid_trail_alpha()
			var tw := Juice.raid_trail_width() if ph == "raid_fly" else r * 0.9
			draw_line(trail, p, Color(c.r * 1.2, c.g, c.b, ta), tw, true)
		# 选中的光团只"提亮"，不再逐个套大环 —— 32 颗同时套环会糊成一团金环，
		# 选区的边界交给"选区余晖"那条矩形来表达。
		if bool(d.get("sel", false)):
			glow = maxf(glow, 1.0) * 1.35
			draw_circle(p, r * 1.9, Color(select_color.r, select_color.g, select_color.b, 0.16))
		_draw_orb(p, c, r, clampf(glow, 0.8, 2.4))

	# ③ 框选矩形（半透明暗金 + 亮边）；松开后保留一圈更淡的"选区余晖"
	if _box_keep_on and not _box_active and _box_keep.size.x > 0.0:
		draw_rect(_box_keep, Color(0.85, 0.68, 0.30, Juice.alloc_select_fill_alpha() * 0.5), true)
		draw_rect(_box_keep, Color(1.0, 0.86, 0.52, Juice.alloc_select_border_alpha() * 0.5), false, 1.5)
	if _box_active:
		var rect := Rect2(_box_from, _box_to - _box_from).abs()
		draw_rect(rect, Color(0.85, 0.68, 0.30, Juice.alloc_select_fill_alpha()), true)
		draw_rect(rect, Color(1.0, 0.86, 0.52, Juice.alloc_select_border_alpha()), false, 2.0)

	# ④ 瞄准箭头（动态虚线贝塞尔 + 箭头；命中敌人时变亮金）
	if _aim_active:
		_draw_aim()

	# ⑤ 命中爆环
	for rr in _rings:
		var d: Dictionary = rr
		var k := clampf(float(d.get("t", 0.0)) / maxf(float(d.get("dur", 0.34)), 0.001), 0.0, 1.0)
		var col: Color = d.get("color", Color.WHITE)
		var at: Vector2 = d.get("at", Vector2.ZERO)
		draw_arc(at, 6.0 + 26.0 * k, 0.0, TAU, 26, Color(col.r, col.g, col.b, (1.0 - k) * 0.85), 2.4, true)


func _draw_aim() -> void:
	var a := centroid()
	var b := _aim_to
	var c := aim_color if _aim_valid else aim_bad_color
	var arc := Juice.alloc_arc_px()
	var mid := (a + b) * 0.5 + Vector2(0.0, -arc)
	var pts := PackedVector2Array()
	for i in 29:
		pts.append(_quad(a, mid, b, float(i) / 28.0))
	# 流动虚线：按时间偏移，让箭头"活"起来
	var dash := Juice.aim_dash()
	var flow := fmod(_t * Juice.aim_flow_hz() * dash, dash * 2.0)
	var drawn := 0.0
	for i in range(1, pts.size()):
		drawn += pts[i].distance_to(pts[i - 1])
		var on := fmod(drawn + flow, dash * 2.0) < dash
		if on:
			draw_line(pts[i - 1], pts[i], c, Juice.aim_width(), true)
	# 箭头
	var dir := (b - _quad(a, mid, b, 0.92)).normalized()
	var nrm := Vector2(-dir.y, dir.x)
	var tip := Juice.aim_tip()
	draw_colored_polygon(PackedVector2Array([
		b, b - dir * tip + nrm * tip * 0.42, b - dir * tip - nrm * tip * 0.42]), c)
	# 起点：选中的光团圈一层
	draw_arc(a, Juice.alloc_select_ring_radius(), 0.0, TAU, 26,
		Color(select_color.r, select_color.g, select_color.b, 0.5), 1.6, true)


func _draw_orb(p: Vector2, color: Color, r: float, glow: float) -> void:
	draw_circle(p, r * 2.7 * glow, Color(color.r, color.g, color.b, 0.09))
	draw_circle(p, r * 1.7 * glow, Color(color.r, color.g, color.b, 0.20))
	draw_circle(p, r * glow, Color(color.r, color.g, color.b, 0.95))
	draw_circle(p, r * 0.46 * glow, Color(1, 1, 1, 0.9))


func _quad(a: Vector2, b: Vector2, c: Vector2, k: float) -> Vector2:
	var ik := 1.0 - k
	return a * ik * ik + b * 2.0 * ik * k + c * k * k
