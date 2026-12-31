extends Control
## 职责：**右侧敌人舞台**（屏幕右侧列 · 中偏上独立席位）。
##       1 名敌人时居中大号圆形暗金头像 + 血条 + 名字 + 意图气泡；
##       容器保留竖排 2~3 名的扩展位（自动缩格，不越界）；
##       每场战斗第 1 回合首次进入规划期时播一次「高空棋子砸落 + 地面裂痕 + 延迟气泡」。
## 属于：Screens/hud（屏幕像素层，不跟 3D 镜头缩放）
##
## 纪律：
##   · 布局/尺寸/颜色全在 `RightEnemyStage.tscn` / `EnemyStageCell.tscn` 里；
##   · 砸落/裂痕/气泡的参数**全部**读 `juice_config.json`（enemy_stage 块），本文件只有默认回落；
##   · 单敌结算：分配器整块隐藏，点数由 Model 预填满，直接点「轰击」；
##   · 多敌接口保留：2~3 名时自动恢复数字分配器（`single=false`）。
##   · 节点名是"可点击契约"（screens.json 的 click 指 `AllocPlus0` 等），改名要同步。

signal allocate_requested(index: int, delta: int)
signal fill_requested(index: int)
## 模式 A：点头像 → 把框选的光团全打给它
signal avatar_clicked(index: int)
## 模式 B 的「确认轰击」（舞台底部，单/多敌共用同一个按钮）
signal confirm_requested
## BATON_7：某一格头像被悬停 → 连环说明请求（rect = 头像屏幕矩形）。
signal enemy_chain_requested(rect: Rect2, payload: Dictionary)
signal enemy_chain_left

const Juice := preload("res://Screens/world/art/juice_config.gd")
const CELL_W := 232.0
const CELL_H := 380.0
## BATON_12：3 敌人同场用**紧凑格**（头像在左、血条/分配器在右、气泡在下），
## 高度 192 而不是 380 —— 3 格在 1920x1080 下能保持 1.0 缩放、0 重叠。
const COMPACT_W := 232.0
const COMPACT_H := 192.0
const COMPACT_SCENE := "res://Screens/hud/EnemyStageCellCompact.tscn"
## 2~3 名敌人时竖排的呼吸缝（缩格比例按可用高度现算，保证不越出右列）
const STACK_GAP := 18.0

@onready var _shake: Control = $Shake
@onready var _tip: Control = $Shake/IntentTip
@onready var _confirm_bar: Control = $Shake/ConfirmBar
@onready var _confirm: Button = $Shake/ConfirmBar/AllocConfirm
@onready var _remain: Label = $Shake/ConfirmBar/Remain

var _cells: Array[Control] = []
var _normal_cells: Array[Control] = []
var _compact_cells: Array[Control] = []
var _compact_mode := false
var _cell_w := CELL_W
var _cell_h := CELL_H
var _enemies: Array = []
var _allocation: Dictionary = {}
var _phase := ""
var _single := true
var _probe := ""
var _dropped := false
var _bubble_ready := true
var _drop_tween: Tween = null
var _aim_index := -1
## 当前每格的缩放（确认条按同一比例贴在最后一格下方）
var _cell_scale := 1.0
## 右下角按钮群的真实顶边（由战役战场按 HUD 实测传入；0 = 用兜底 256px）
var _safe_bottom := 0.0
## BATON_05A：转场进行中禁止任何旧气泡/旧悬浮弹回来（换场落地后由 release_popups 放开）。
var _popups_suppressed := false


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	for i in 3:
		var cell := _shake.get_node_or_null("Cell%d" % i) as Control
		if cell == null:
			continue
		_normal_cells.append(cell)
		_wire_cell(cell)
	# 紧凑格（3 敌人同场）：同脚本、同节点名，只是 tscn 里的偏移不同。
	var packed := load(COMPACT_SCENE) as PackedScene
	if packed != null:
		for i in 3:
			var c := packed.instantiate() as Control
			c.name = "CompactCell%d" % i
			c.visible = false
			_shake.add_child(c)
			_compact_cells.append(c)
			_wire_cell(c)
	_cells = _normal_cells
	_tip.call("hide_tip")
	_confirm.pressed.connect(func() -> void: confirm_requested.emit())
	_confirm.text = I18n.t("alloc.confirm")
	_confirm.tooltip_text = I18n.t("alloc.confirm_tip")
	_confirm_bar.visible = false
	visible = false


func _wire_cell(cell: Control) -> void:
	cell.connect("allocate_requested", _on_alloc_step)
	cell.connect("fill_requested", _on_alloc_fill)
	cell.connect("bubble_hovered", _on_bubble_hovered)
	cell.connect("bubble_unhovered", _on_bubble_unhovered)
	cell.connect("chain_hovered", _on_cell_chain)
	cell.connect("chain_left", _on_cell_chain_left)
	cell.connect("avatar_clicked", _on_avatar_clicked)


func _on_alloc_step(index: int, delta: int) -> void:
	allocate_requested.emit(index, delta)


func _on_alloc_fill(index: int) -> void:
	fill_requested.emit(index)


func _on_avatar_clicked(index: int) -> void:
	avatar_clicked.emit(index)


# ===========================================================================
# 数据装配（战役战场每 0.1s 调一次）
# ===========================================================================
func setup_bubble(visuals: Dictionary) -> void:
	for cell in _normal_cells + _compact_cells:
		cell.call("setup_bubble", visuals)


func set_unit_names(names: Dictionary) -> void:
	for cell in _normal_cells + _compact_cells:
		cell.call("set_unit_names", names)


func set_safe_bottom(y: float) -> void:
	_safe_bottom = y


func set_text_vars(vars: Dictionary) -> void:
	for cell in _normal_cells + _compact_cells:
		cell.call("set_text_vars", vars)


## 连环说明的数据上下文：一次注入到所有格（unit_defs / star_tiers / status_meta）。
func set_chain_context(ctx: Dictionary) -> void:
	for cell in _normal_cells + _compact_cells:
		cell.call("set_chain_context", ctx)


func _on_cell_chain(rect: Rect2, payload: Dictionary) -> void:
	enemy_chain_requested.emit(rect, payload)


## 截图/自检钩子：直接取某一格当前的头像矩形与说明数据（不伪造状态，只省一次鼠标移动）。
func avatar_rect_at(index: int) -> Rect2:
	if index < 0 or index >= _cells.size() or not _cells[index].visible:
		return Rect2()
	return _cells[index].call("avatar_rect")


func chain_payload_at(index: int) -> Dictionary:
	if index < 0 or index >= _cells.size() or not _cells[index].visible:
		return {}
	return _cells[index].call("chain_payload")


## 屏幕坐标下是哪一格的头像（4px 容差；-1 = 没有）。由战役战场每帧做一次，
## 不依赖 GUI 的 mouse_entered —— 快速划过 / 面板盖住时它一样准。
func slot_under(pos: Vector2) -> int:
	for i in _cells.size():
		var cell := _cells[i]
		if not cell.visible or not cell.is_visible_in_tree():
			continue
		if _cell_defeated(cell):
			continue
		var rect: Rect2 = cell.call("avatar_rect")
		if rect.grow(4.0).has_point(pos) or (cell.call("bubble_open") and cell.call("bubble_rect").has_point(pos)):
			return i
	return -1


func _on_cell_chain_left() -> void:
	enemy_chain_left.emit()


## 兼容旧调用点（战役战场把最近一次敌人数组挂缓存上）。
func set_enemies_cache(enemies: Array) -> void:
	_enemies = enemies


func apply(enemies: Array, allocation: Dictionary, phase: String) -> void:
	_enemies = enemies
	_allocation = allocation
	if phase == "planning" and _phase != "" and _phase != phase:
		for cell in _cells:
			cell.call("reset_round_cracks")
	_phase = phase
	if enemies.is_empty():
		visible = false
		_probe = "n=0"
		return
	if _popups_suppressed:
		for cell in _cells:
			if cell.has_method("clear_popups_now"):
				cell.call("clear_popups_now")
	visible = true
	_single = enemies.size() == 1
	var want_compact := enemies.size() >= 3 and not _compact_cells.is_empty()
	if want_compact != _compact_mode:
		_compact_mode = want_compact
		_cells = _compact_cells if _compact_mode else _normal_cells
		for c in _normal_cells:
			c.visible = false
		for c in _compact_cells:
			c.visible = false
	_cell_w = COMPACT_W if _compact_mode else CELL_W
	_cell_h = COMPACT_H if _compact_mode else CELL_H
	var pending := bool(allocation.get("pending", false)) and phase == "allocation"
	_layout(enemies.size())
	for i in _cells.size():
		var cell := _cells[i]
		if i >= enemies.size():
			cell.visible = false
			continue
		cell.visible = true
		cell.call("apply", i, enemies[i], allocation, pending, _single, phase)
	if _popups_suppressed:
		for cell in _cells:
			if cell.has_method("clear_popups_now"):
				cell.call("clear_popups_now")
	_update_confirm(enemies, allocation, pending)
	_probe = _build_probe(enemies, allocation, phase)


## BATON_05A：转场开始强制清场 —— 所有敌人格子的意图气泡 / 浮字 / 累积数字 / 悬停链全部立刻收起，
## 并暂时压制旧气泡在幕布揭开前重新弹出。
func force_clear_popups() -> void:
	_popups_suppressed = true
	for cell in _cells:
		if cell.has_method("clear_popups_now"):
			cell.call("clear_popups_now")
	_aim_index = -1
	enemy_chain_left.emit()


## 换场落地（幕布盖满后的下一次刷新）放开压制：新阶段的意图气泡可以正常出现。
func release_popup_suppression() -> void:
	_popups_suppressed = false


## 确认条：贴在**最后一名存活敌人**的分配条下方；单/多敌同一个按钮（不再有单敌特例）。
func _update_confirm(enemies: Array, allocation: Dictionary, pending: bool) -> void:
	var last := -1
	for i in enemies.size():
		if bool((enemies[i] as Dictionary).get("alive", true)):
			last = i
	_confirm_bar.visible = pending and last >= 0
	if not _confirm_bar.visible:
		return
	var remaining := int(allocation.get("wave_standby", allocation.get("remaining", 0)))
	# BATON_F_FIX2：多段式分波 —— **本波已分配 > 0 就能确认**（未派出的士兵继续待命）；
	# 数字读的是战役战场现算的 wave_assigned（纯 UI 调用时回落到 Model 的 allocated）。
	var wave_assigned := int(allocation.get("wave_assigned", allocation.get("allocated", 0)))
	_confirm.disabled = wave_assigned <= 0
	_confirm.text = I18n.t("alloc.confirm_n", {"n": wave_assigned})
	_remain.text = I18n.t("alloc.remaining", {"n": remaining})
	_remain.add_theme_color_override("font_color",
		Color(1.0, 0.86, 0.52, 1.0) if remaining > 0 else Color(0.62, 0.58, 0.52, 1.0))
	var cell := _cells[last]
	_confirm_bar.scale = Vector2(_cell_scale, _cell_scale)
	_confirm_bar.position = Vector2(cell.position.x, cell.position.y + _cell_h * _cell_scale + 8.0)


func _layout(count: int) -> void:
	var n := clampi(count, 1, 3)
	# 可用高度 = 舞台高度，且必须停在右下角（结束规划/弃牌堆）顶边之上：
	# 右下角按钮群是底对齐的，真实顶边由战役战场实测传入（兜底 256px）。
	var avail := maxf(size.y, CELL_H)
	var vp_size := get_viewport_rect().size
	var safe_bottom := _safe_bottom if _safe_bottom > 0.0 else (vp_size.y - 256.0 - 12.0)
	if safe_bottom > 0.0:
		avail = minf(avail, maxf(safe_bottom - global_position.y, 80.0))
	# 给"确认轰击 + 剩余读数"留一条底带（单/多敌共用），避免最后一名敌人的确认键压到右下角按钮
	avail = maxf(avail - 78.0, 80.0)
	# 矮屏补偿：1600x720 在 canvas_items+expand 下逻辑视口是 2400x1080（整块 UI 缩到 0.667），
	# 舞台文字会掉到 9px。按逻辑视口宽度识别矮屏，整体放大 18%（不改变锚点与安全区）。
	var boost := 1.18 if vp_size.x >= 2200.0 else 1.0
	# 竖排 n 格 + (n-1) 条呼吸缝必须塞进可用高度：现算等比缩格（矮屏补偿不得突破这个上限）。
	var max_s := (avail - STACK_GAP * float(n - 1)) / (_cell_h * float(n))
	var s := 1.0
	if _compact_mode:
		# 紧凑格 192 高：3 格在 1080 下能按 1.0 放满，不再压到 0.78。
		s = clampf(max_s, 0.42, 1.0)
	elif n > 1:
		s = clampf(max_s, 0.34, 0.78)
	else:
		s = clampf(max_s, 0.42, 1.0)
	s = minf(s * boost, max_s)
	_cell_scale = s
	var step := _cell_h * s + STACK_GAP
	for i in _cells.size():
		var cell := _cells[i]
		cell.scale = Vector2(s, s)
		cell.position = Vector2(_cell_w * (1.0 - s), float(i) * step)


func _build_probe(enemies: Array, allocation: Dictionary, phase: String) -> String:
	var types: Array[String] = []
	var hp_sum := 0
	var tower_sum := 0
	for e in enemies:
		var d: Dictionary = e
		hp_sum += int(d.get("hp", 0))
		var it: Dictionary = d.get("intent", {})
		tower_sum += int(it.get("towers", 0))
		var cats: Array = it.get("categories", [])
		types.append("+".join(cats) if not cats.is_empty() else String(it.get("type", "-")))
	var pending := bool(allocation.get("pending", false)) and phase == "allocation"
	return "n=%d hp=%d towers=%d intents=%s alloc=%s(%d/%d) single=%d remain=%d wave=%d assigned=%d standby=%d" % [
		enemies.size(), hp_sum, tower_sum, ",".join(types),
		"on" if pending else "off",
		int(allocation.get("allocated", 0)), int(allocation.get("pool", 0)),
		1 if _single else 0, int(allocation.get("remaining", 0)),
		int(allocation.get("wave_index", 0)),
		int(allocation.get("wave_assigned", allocation.get("allocated", 0))),
		int(allocation.get("wave_standby", allocation.get("remaining", 0)))]


func probe_text() -> String:
	return _probe + " " + bubble_probe()


func is_single() -> bool:
	return _single


# ===========================================================================
# 开战砸落：仅在每场战斗第 1 回合首次进入规划期播一次
# ===========================================================================
func play_drop() -> bool:
	if _dropped or _cells.is_empty():
		return false
	_dropped = true
	_bubble_ready = false
	var cell := _cells[0]
	var h := Juice.enemy_drop_height()
	var dur := Juice.enemy_drop_duration()

	cell.call("set_bubble_ready", false)
	cell.call("crack_visible", false)
	cell.call("set_drop_offset", -h)
	_shake.position = Vector2.ZERO

	_drop_tween = create_tween()
	_drop_tween.set_trans(Tween.TRANS_QUAD).set_ease(Tween.EASE_IN)
	_drop_tween.tween_method(func(v: float) -> void: cell.call("set_drop_offset", v), -h, 0.0, dur)
	_drop_tween.tween_callback(_on_drop_land.bind(cell))
	return true


## 触底：爆闪 + 落纸回弹 + 裂痕砸开 + 轻震 + 裂痕淡成暗痕 + 延迟气泡。
## 每个时长/倍率都从 juice_config.json 读，本函数不写死任何动效数。
func _on_drop_land(cell: Control) -> void:
	cell.call("set_drop_offset", 0.0)
	cell.call("crack_visible", true)
	cell.call("impact_flash", Juice.enemy_flash_sec(), Juice.enemy_flash_scale())
	cell.call("land_bounce")
	# 裂痕：压在地面 → 砸开峰值 → 稳住（三档都在 juice_config 里）
	var crack: Control = cell.call("crack_node")
	crack.pivot_offset = crack.size * 0.5
	var from := Juice.enemy_crack_scale_from()
	var peak := Juice.enemy_crack_scale_peak()
	var settle := Juice.enemy_crack_scale_settle()
	crack.scale = Vector2(from, from)
	crack.modulate.a = Juice.enemy_crack_alpha()
	var ct := create_tween()
	ct.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
	ct.tween_property(crack, "scale", Vector2(peak, peak), Juice.enemy_crack_pop_sec())
	ct.tween_property(crack, "scale", Vector2(settle, settle), Juice.enemy_crack_settle_sec())
	# 轻震：衰减左右摆两下（只动 Shake 层，不碰布局锚点）
	_shake_impulse(Juice.enemy_drop_shake_amp())
	# 裂痕缓慢淡成微弱暗痕
	var ft := create_tween()
	ft.tween_interval(Juice.enemy_crack_hold_sec())
	ft.tween_property(crack, "modulate:a", Juice.enemy_crack_min_alpha(), Juice.enemy_crack_fade_sec())
	# 落地稳住 → 延迟弹出气泡
	var bt := create_tween()
	bt.tween_interval(Juice.enemy_bubble_delay_sec())
	bt.tween_callback(func() -> void:
		_bubble_ready = true
		cell.call("set_bubble_ready", true)
		if cell.has_method("pop_bubble"):
			cell.call("pop_bubble"))


func _shake_impulse(amp: float) -> void:
	if amp <= 0.01:
		return
	var step := Juice.enemy_shake_step_sec()
	var tw := create_tween()
	tw.set_trans(Tween.TRANS_SINE)
	tw.tween_property(_shake, "position", Vector2(-amp, amp * 0.3), step)
	tw.tween_property(_shake, "position", Vector2(amp * 0.8, -amp * 0.2), step)
	tw.tween_property(_shake, "position", Vector2(-amp * 0.5, 0.0), step)
	tw.tween_property(_shake, "position", Vector2.ZERO, Juice.enemy_shake_recover_sec())


func dropped() -> bool:
	return _dropped


## 截图钩子：把砸落演出倒回起点再播一次（只影响表现，不改任何规则状态）。
func debug_replay_drop() -> bool:
	_dropped = false
	_bubble_ready = true
	if not _cells.is_empty():
		var cell := _cells[0]
		cell.call("set_bubble_ready", true)
		cell.call("crack_visible", false)
		cell.call("set_drop_offset", 0.0)
	return play_drop()


func round_cracks() -> int:
	var count := 0
	for cell in _cells:
		count += int(cell.call("crack_stage")) + int(cell.call("crack_node").visible)
	return count


func drop_probe() -> String:
	var crack_on := 0
	var bubble_on := 0
	if not _cells.is_empty():
		var crack: Control = _cells[0].call("crack_node")
		crack_on = 1 if crack.visible else 0
		bubble_on = 1 if bool(_cells[0].call("bubble_open")) else 0
	return "drop=%d crack=%d bubble=%d single=%d" % [
		1 if _dropped else 0, crack_on, bubble_on, 1 if _single else 0]


# ===========================================================================
# 光点命中 / 受击 / 瞄准（战役战场沿用旧接口）
# ===========================================================================
func slot_at_screen(pos: Vector2) -> int:
	for i in _cells.size():
		var cell := _cells[i]
		if not cell.visible or not cell.is_visible_in_tree():
			continue
		if _cell_defeated(cell):
			continue
		var rect: Rect2 = cell.call("avatar_rect")
		if rect.grow(10.0).has_point(pos):
			return i
	return -1


## 整格命中（含头像 / 血条 / 名字 / 分配条）：分伤时"点敌人区域"也算指向它。
func slot_under_cell(pos: Vector2) -> int:
	for i in _cells.size():
		var cell := _cells[i]
		if not cell.visible or not cell.is_visible_in_tree():
			continue
		if _cell_defeated(cell):
			continue
		if cell.get_global_rect().grow(4.0).has_point(pos):
			return i
	return -1


func slot_center(index: int) -> Vector2:
	if index < 0 or index >= _cells.size() or not _cells[index].visible:
		return Vector2(-1, -1)
	if _cell_defeated(_cells[index]):
		return Vector2(-1, -1)
	var rect: Rect2 = _cells[index].call("avatar_rect")
	return rect.get_center()


func set_aim_target(index: int) -> void:
	_aim_index = index if index >= 0 and index < _cells.size() else -1
	for i in _cells.size():
		_cells[i].call("set_aim", i == _aim_index)


## 分伤态是否正指着某个敌人（自检读它，避免只看颜色猜）。
func aim_target() -> int:
	return _aim_index


func hit(index: int, hp_lost: int, block_absorbed: int, killed: bool) -> void:
	if index < 0 or index >= _cells.size():
		return
	_cells[index].call("hit", hp_lost, killed, true)


## 单颗光团命中的轻反馈（连珠期间每颗一次；重击由 hit 在齐射结束时演）。
func shield_break(index: int) -> void:
	_cells[index].call("shield_break")


func freeze_recoil(index: int) -> void:
	_cells[index].call("freeze_recoil")


func orb_hit(index: int) -> void:
	if index < 0 or index >= _cells.size():
		return
	_cells[index].call("orb_hit")


## 每颗光团撞击的一拍（含 -1 跳字）；血条已经由 orb_damage 同帧扣过。
func hit_tick(index: int, hp_lost: int = 1) -> void:
	if index < 0 or index >= _cells.size():
		return
	_cells[index].call("hit_tick", hp_lost)


## BATON_H1：单一累积伤害跳字 —— 同一名敌人只有一个标签，命中一颗就原位累加。
## wave_hp = 本波初始有效血量（超过它才进入鞭尸溢出段）。
func cumulative_hit(index: int, amount: int, wave_hp: int) -> void:
	if index < 0 or index >= _cells.size():
		return
	_cells[index].call("cumulative_hit", amount, wave_hp)


## 本波没打死：最后一颗落定后让累积数字淡出（下一波从 0 重新累加）。
func cumulative_fade(index: int) -> void:
	if index < 0 or index >= _cells.size():
		return
	_cells[index].call("cumulative_fade")


## 截图/自检读数：`cum=-12 over=1 size=58 show=1 threshold=5`
func cumulative_probe(index: int = 0) -> String:
	if index < 0 or index >= _cells.size() or not _cells[index].visible:
		return "cum=0 over=0 size=0 show=0 threshold=1"
	return String(_cells[index].call("cumulative_probe"))


## 切场景 / 换轮：把所有格的累积数字清干净。
func cumulative_clear_all() -> void:
	for cell in _cells:
		cell.call("cumulative_clear")


## BATON_I-1 兜底②/③：整波收尾 / 退出结算时，把所有格上的浮动跳字一并销毁。
func clear_floats_all() -> void:
	for cell in _cells:
		if cell.has_method("clear_floats"):
			cell.call("clear_floats")


## BATON_I-1 段 1：某名敌人血量**首次归零** → 盖章「战败」+ 冲击波纹（不离场）。
func defeat_stamp(index: int) -> void:
	if index < 0 or index >= _cells.size() or not _cells[index].visible:
		return
	_cells[index].call("defeat_stamp")


## 头像圆半径（像素；光团随机落点的分母）。
func avatar_radius(index: int) -> float:
	if index < 0 or index >= _cells.size() or not _cells[index].visible:
		return 0.0
	return float(_cells[index].call("avatar_radius"))


## BATON_I-1：鞭尸四段读数（`stamp/crack/shards/cum`）。
func death_stage_probe(index: int = 0) -> String:
	if index < 0 or index >= _cells.size() or not _cells[index].visible:
		return "stamp=0 crack=0 shards=0 cum=0"
	return String(_cells[index].call("death_stage_probe"))


## 「战败」文本的屏幕矩形（光团定向砸字用；空 = 还没盖章）。
func defeat_text_rect(index: int) -> Rect2:
	if index < 0 or index >= _cells.size() or not _cells[index].visible:
		return Rect2()
	return _cells[index].call("defeat_text_rect")


# ===========================================================================
# BATON_14：血条解耦 / 白血追赶条 / 裂开遗言
# ===========================================================================
## 光团开始飞：所有存活敌人的显示血量锁定在撞击前真值。
func begin_strike_lock() -> void:
	for cell in _cells:
		if cell.visible:
			cell.call("begin_strike_lock")


func end_strike_lock() -> void:
	for cell in _cells:
		if cell.visible:
			cell.call("end_strike_lock")


## 一颗光团撞到某格：display_hp 实时 -1（或按需 -n），返回撞后显示值。
func orb_damage(index: int, amount: int = 1) -> int:
	if index < 0 or index >= _cells.size() or not _cells[index].visible:
		return 0
	return int(_cells[index].call("orb_damage", amount))


## 最后一击：头像裂开 + 失败遗言气泡。
func shatter(index: int, defeat_text: String = "") -> void:
	if index < 0 or index >= _cells.size() or not _cells[index].visible:
		return
	_cells[index].call("shatter", defeat_text)


func shatter_probe() -> String:
	var n := 0
	var bubbles := 0
	for cell in _cells:
		if not cell.visible:
			continue
		if bool(cell.call("is_shattered")):
			n += 1
			if bool(cell.call("defeat_bubble_open")):
				bubbles += 1
	return "shattered=%d bubble=%d" % [n, bubbles]


## BATON_2：0 血退场读数（dx/scale/alpha/占位可见性）——验收"其他存活敌人绝不跳位"。
func retreat_probe(index: int = 0) -> String:
	if index < 0 or index >= _cells.size() or not _cells[index].visible:
		return "retreat=0 fading=0 done=0 defeated=0 dx=0.00 dy=0.00 scale=1.000 alpha=1.00"
	return String(_cells[index].call("retreat_probe"))


## BATON_2：截图/自检钩子 —— 把某一格的退场 Tween 同步推进 `sec` 秒。
func debug_step_retreat(index: int, sec: float) -> bool:
	if index < 0 or index >= _cells.size() or not _cells[index].visible:
		return false
	if not _cells[index].has_method("debug_step_retreat"):
		return false
	_cells[index].call("debug_step_retreat", sec)
	_probe = String(retreat_probe(index))
	return true


## 一格是否已被标记为阵亡（退场中/已退场都算）：选敌与分配器必须立刻剔除它。
func _cell_defeated(cell: Control) -> bool:
	if cell != null and cell.has_method("is_defeated"):
		return bool(cell.call("is_defeated"))
	return false


func hpbar_probe(index: int = 0) -> String:
	if index < 0 or index >= _cells.size() or not _cells[index].visible:
		return "fill=0 trail=0 hp=0 locked=0 shatter=0"
	return String(_cells[index].call("hpbar_probe"))


func debug_hold_trail(on: bool) -> void:
	for cell in _cells:
		if cell.visible:
			cell.call("debug_hold_trail", on)


## BATON_11：某格头像当前偏离固定基准的像素距离（归位断言用）。
func avatar_offset(index: int = 0) -> float:
	if index < 0 or index >= _cells.size() or not _cells[index].visible:
		return -1.0
	return float(_cells[index].call("avatar_offset"))


func flash_intent(index: int, ev: Dictionary) -> void:
	if index < 0 or index >= _cells.size():
		return
	_cells[index].call("flash_intent", ev)


# ===========================================================================
# 布局读数（--check 用：0 越界 / 0 与顶栏·棋盘·右下角按钮重叠）
# ===========================================================================
func rects() -> Dictionary:
	var out := {"stage": get_global_rect()}
	for i in _cells.size():
		if _cells[i].visible:
			out["cell%d" % i] = _cells[i].get_global_rect()
			out["bubble%d" % i] = _cells[i].call("bubble_rect")
			out["avatar%d" % i] = _cells[i].call("avatar_rect")
			out["hp%d" % i] = _cells[i].call("hp_rect")
			out["alloc%d" % i] = _cells[i].call("alloc_rect")
	if _confirm_bar.visible:
		out["confirm"] = _confirm_bar.get_global_rect()
	return out


## 第一个敌人气泡的运行时读数（自检读它验"渲染后 0 数字"）。
func bubble_probe() -> String:
	if _cells.is_empty() or not _cells[0].visible:
		return "bubble=0 cats=none digits=0"
	return String(_cells[0].call("bubble_probe"))


## BATON_9 自检钩子：规划期气泡是否仍常驻（1）与当前透明度（淡出过程读 <1）。
func bubble_state() -> Dictionary:
	if _cells.is_empty() or not _cells[0].visible:
		return {"open": false, "alpha": 0.0, "phase": _phase}
	return {
		"open": bool(_cells[0].call("bubble_open")),
		"alpha": float(_cells[0].call("bubble_alpha")),
		"phase": _phase,
	}


## BATON_9 自检钩子：某一格当前画了几个本体状态图标（0 层不画）。
func status_count_at(index: int = 0) -> int:
	if index < 0 or index >= _cells.size() or not _cells[index].visible:
		return 0
	return int(_cells[index].call("status_count"))


func layout_report() -> String:
	var r := get_global_rect()
	return "stage=%d,%d,%d,%d cells=%d single=%d safe=%.0f confirm=%d" % [
		int(r.position.x), int(r.position.y), int(r.size.x), int(r.size.y),
		_enemies.size(), 1 if _single else 0, _safe_bottom, 1 if _confirm_bar.visible else 0]


# ===========================================================================
# 气泡悬停：详细行动（真实数值）走暖黑浮窗
# ===========================================================================
func _on_bubble_hovered(rect: Rect2, action_text: String) -> void:
	if action_text.is_empty():
		return
	_tip.call("show_custom", I18n.t("intent.action.title"), action_text, rect)


func _on_bubble_unhovered() -> void:
	_tip.call("hide_tip")
