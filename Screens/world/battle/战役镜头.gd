extends Node3D
## 职责：三阶段动态相机（规划锁玩家区 / 进攻锁中立+敌方 / 防守锁中立+玩家）。
## 属于：Screens/world/battle（表现层）
##
## 口径（2026-11-22 修订）：
##   · **构图靠"框矩形"算距离，不靠调参**：给定地面矩形与安全边距，二分出刚好装下的机位距离。
##     这样 1920x1080 / 1600x720 / 任何窗口比例都不会裁切（截图验收就是这么过的）。
##   · **夹取范围 = 三块势力区域的外包矩形**（`setup()` 由战场传进来），**不是**底壳尺寸。
##     底壳为了挡住图外虚空已经扩到 368×184m，若还按底壳夹镜头，玩家会被允许把机位推到战场
##     外 60m 的荒地上、从那儿一眼望出图外 —— 那是"看不到虚空"这条要求的真正反面。
##   · 规划阶段：镜头**锁死**在玩家区（3×6 棋盘居中），禁止平移；缩放也是固定的，
##     因为敌方意图要靠 UI 栏读，不该靠偷看。
##   · 攻防阶段：允许在"双区并集"里平移 + 缩放，但注视点**不许离开战场**，
##     而且最大拉远只够装下一个区 —— 两个区之和永远装不进一屏（这是设计约束，不是巧合）。
##   · 阶段切换是**平滑过渡**（指数趋近），不是瞬移。

const PITCH_DEG := 58.0
const YAW_DEG := 0.0
const FOV := 42.0

## 安全边距（NDC）：规划期让「5×4 棋盘」整块落进**黄金可视区**
##   横向 ±0.57（2026-12-05 BATON_5：右侧让出 232px 敌人舞台席位，棋盘仍然严格居中）
##   ｜纵向 上 0.74 / 下 -0.40（顶栏下 / 手牌上）
## 这三组数就是 HUD 贴边控制台、右侧敌人舞台与手牌让出来的可视区；改 HUD 要同步改这里，
## 自检 `planning_framing_probe` 会用真实 HUD 矩形再验一次"零遮挡"。
const MARGIN_PLAN_X := 0.57
const MARGIN_PLAN_TOP := 0.74
const MARGIN_PLAN_BOTTOM := -0.40
## 20 格包围盒的浮点余量（米）：只吸收格子描边与投影误差，**不参与构图尺度**。
## 取 0.2m（≈画面 0.4%）——再大就是把"贴边"这件事提前让掉。
const PLAN_RECT_PAD := 0.2
## 建筑顶部探针高度（米）：2026-12-05 BATON_8 起哨塔走**高度封顶**（0.42×7m = 2.94m），
## 20 格上最高建筑 = 哨塔 2.94m（兵营 2.26 / 农场 1.89）。取 3.35m 留 14% 余量。
## **只要求塔尖不出画**（±0.995）——它可以压过顶栏的透明区，
## 因为 20 格的"地面外框"才是必须完整落进黄金区的硬指标。
const PLAN_TOP_PROBE_H := 3.35
const PLAN_TOP_MARGIN := 0.995
## 2026-12-12 BATON_F_FIX：**最上一行建筑顶部与顶栏底边之间的最小清晰像素**。
## 旧版把"塔尖不出画"当唯一约束（±0.995），而 1920×1080 下顶栏底边正好压在
## ndc_y=0.733 —— 于是 row 0 的高建筑**贴死/钻到顶栏底下**（实测间距 0px）。
## 现在改成：安全区上沿 = min(配置上沿, 顶栏底边 − 本像素数)，取景求解器据此重解距离与
## 注视点 Z 偏移（棋盘整体微微下沉），把这段呼吸缝真的量出来。
## 真值在 `planning.json › board.framing.roof_clear_px`；本常量只是缺字段兜底。
const PLAN_ROOF_CLEAR_PX := 34.0
## 规划期注视点向 +Z（屏幕下方）偏移的迭代次数：先按高度二分距离，再解"棋盘中心该落在
## 安全框纵向中线"，两件事互相耦合，所以定点迭代几次（6 次足够收敛到 0.4% 以内）。
const PLAN_FOCUS_ITERS := 6
const MARGIN_BATTLE_X := 0.94
const MARGIN_BATTLE_Y := 0.80

const DIST_MIN := 18.0
const DIST_MAX := 420.0
const LERP_RATE := 6.5
const PAN_SPEED := 52.0
const ZOOM_STEP := 1.14
## 攻防阶段的默认机位 = "装下一个区"的距离 × 这个系数（<1 = 比全区更近，单位看得清）
const BATTLE_ZOOM := 0.85

var camera: Camera3D = null

var _arena: Dictionary = {}
var _playfield := Rect2()           # 战场可玩范围（三块势力区域外包矩形，世界 XZ）
var _pitch_deg := PITCH_DEG         # 俯角；只有截图脚本会临时改它（set_pitch_deg）
var _phase := "planning"
var _focus := Vector3.ZERO          # 当前注视点（平滑值）
var _dist := 60.0                   # 当前机位距离（平滑值）
var _want_focus := Vector3.ZERO
var _want_dist := 60.0
var _locked := true
var _bounds := Rect2()              # 攻防阶段允许的注视点范围（世界 XZ）
var _dist_fit := 60.0               # "装下一个区"的距离 = 攻防阶段的最大拉远
var _ready_done := false
## 玩家多久没手动操作，就自动把镜头拉回我方小队（0 = 永远跟随）
const AUTO_FOLLOW_IDLE := 2.0
var _manual_idle := 99.0
var _follow_target: Vector3 = Vector3.ZERO
var _has_follow := false
## 规划期注视点相对棋盘中心的 +Z 偏移（米）——报告/自检读它。
var _plan_dz := 0.0
## BATON_B：规划取景旋钮（`planning.json › board.framing` 覆盖；缺省 = 上面的常量）。
## 制作人只改 JSON 就能调俯角 / 安全区 / 塔顶探针，不需要动脚本。
var _margin_x := MARGIN_PLAN_X
var _margin_top := MARGIN_PLAN_TOP
var _margin_bottom := MARGIN_PLAN_BOTTOM
## 窄长屏（逻辑视口宽高比 ≥ 2.0，如 1600×720 → 2400×1080）手牌在 NDC 里更高，
## 需要把安全区的下沿再抬高一点。默认值来自 `planning.json › board.framing.margin_bottom_narrow`。
var _margin_bottom_narrow := -0.32
## 窄长屏的顶栏在 NDC 里更厚（2400×1080 时顶栏底边 ≈ 0.733），安全区上沿要跟着收一点。
var _margin_top_narrow := 0.72
var _top_probe_h := PLAN_TOP_PROBE_H
var _focus_iters := PLAN_FOCUS_ITERS
var _rect_pad := PLAN_RECT_PAD
## BATON_F_FIX：顶栏底边的 NDC 上沿（由场景实测推入；-2 = 还没测到，等于不启用）。
var _hud_top_ndc := -2.0
## 建筑顶部与顶栏底边之间要保留的清晰像素（真值 = planning.json › board.framing.roof_clear_px）。
var _roof_clear_px := PLAN_ROOF_CLEAR_PX

## BATON_F_FIX：**规划相机的两个导出旋钮**（制作人在编辑器里选中相机节点即可微调，不用改代码）。
##   · `plan_focus_dz_bias`：注视点额外的 −Z 偏移（米）。负值 = 焦点向棋盘上方走，
##     画面里棋盘整体**向下沉**；正值相反。默认 0 = 纯几何解。
##   · `plan_distance_bias`：在"刚好装下"的距离上再乘一个倍率（>1 = 稍微拉远一点留呼吸）。
##     默认 1 = 纯几何解。两者都只影响取景，不改任何格子尺寸/位置。
@export_range(-40.0, 40.0, 0.1) var plan_focus_dz_bias := 0.0
@export_range(0.70, 1.60, 0.01) var plan_distance_bias := 1.0


func _ready() -> void:
	if camera == null:
		camera = Camera3D.new()
		camera.name = "Camera"
		add_child(camera)
	camera.fov = FOV
	camera.near = 0.4
	camera.far = 900.0
	camera.current = true


func setup(arena: Dictionary, playfield: Rect2 = Rect2(), framing: Dictionary = {}) -> void:
	if camera == null:
		_ready()
	_apply_framing(framing)
	_arena = arena
	_playfield = playfield
	if _playfield.size.x <= 0.0 or _playfield.size.y <= 0.0:
		# 没传战场矩形（旧调用）：退回整块底壳
		_playfield = Rect2(
			Vector2(float(arena.get("min_x", -104.0)), float(arena.get("min_z", -22.0))),
			Vector2(float(arena.get("max_x", 104.0)) - float(arena.get("min_x", -104.0)),
				float(arena.get("max_z", 22.0)) - float(arena.get("min_z", -22.0))))
	_ready_done = true
	apply_phase(_phase, true)


## 读取 `planning.json › board.framing`（全部可选；越界一律夹回安全区间）。
## 只影响**取景**，不改任何格子位置/尺寸 —— 棋盘几何仍由底壳 tiles 决定。
func _apply_framing(framing: Dictionary) -> void:
	if framing == null or framing.is_empty():
		return
	_pitch_deg = clampf(float(framing.get("pitch_deg", _pitch_deg)), 20.0, 80.0)
	_margin_x = clampf(float(framing.get("margin_x", _margin_x)), 0.30, 0.98)
	_margin_top = clampf(float(framing.get("margin_top", _margin_top)), 0.20, 0.98)
	_margin_bottom = clampf(float(framing.get("margin_bottom", _margin_bottom)), -0.98, 0.20)
	_margin_bottom_narrow = clampf(float(framing.get("margin_bottom_narrow", _margin_bottom_narrow)), -0.98, 0.20)
	_margin_top_narrow = clampf(float(framing.get("margin_top_narrow", _margin_top_narrow)), 0.20, 0.98)
	_top_probe_h = clampf(float(framing.get("top_probe_h", _top_probe_h)), 0.5, 12.0)
	_focus_iters = clampi(int(framing.get("focus_iters", _focus_iters)), 1, 16)
	_rect_pad = clampf(float(framing.get("rect_pad", _rect_pad)), 0.0, 2.0)
	_roof_clear_px = clampf(float(framing.get("roof_clear_px", _roof_clear_px)), 0.0, 120.0)


## 顶栏底边（NDC 上沿）。由 `战役战场` 用真实 HUD 矩形实测后推入；返回是否真的变了。
## 变了才重解机位 —— 10Hz 刷新里绝大多数帧是空操作。
func set_hud_top_ndc(v: float) -> bool:
	var next := v
	if next > -1.0:
		next = clampf(next, 0.20, 0.995)
	if absf(next - _hud_top_ndc) < 1e-4:
		return false
	_hud_top_ndc = next
	return true


## 阶段切换：planning / battle / result（2026-11-25 Phase 3：attack+defend 两段式已删除）
func apply_phase(phase: String, instant: bool = false) -> void:
	_phase = phase
	var pz := float(_arena.get("player_zone_x", _playfield.position.x + 72.0))
	var ez := float(_arena.get("enemy_zone_x", _playfield.end.x - 72.0))
	var pf := _playfield

	match phase:
		"planning":
			_locked = true
			var fit := _planning_fit(_player_rect())
			_want_dist = float(fit.get("dist", 60.0))
			_want_focus = fit.get("focus", Vector3.ZERO)
			_dist_fit = _want_dist
			_bounds = _player_rect()
		"battle":
			_locked = false
			# 允许平移的范围 = 中立区 ∪ 敌方区（整片战场，不能移出去）
			_bounds = Rect2(Vector2(pz, pf.position.y), Vector2(pf.end.x - pz, pf.size.y))
			# 最大拉远只够装下**一个区**（敌方区）—— 两个区之和永远装不进一屏
			_dist_fit = _fit_region_distance(ez, pf.end.x, pf.position.y, pf.end.y)
			_want_dist = _dist_fit * BATTLE_ZOOM
			# 开局看住"我方前压点 → 中立区"，而不是两区正中（正中看不到自己人）
			_want_focus = Vector3(pz + 20.0, 0.0, 0.0)
		_:
			# result：保持当前机位，只解锁
			_locked = false
			_bounds = pf

	if instant:
		_focus = _want_focus
		_dist = _want_dist
		_apply_transform()
		print("[cam] phase=%s bounds=%s dist=%.1f focus=%s vp=%s" % [
			phase, str(_bounds), _dist, str(_want_focus),
			str(get_viewport().get_visible_rect().size)])
	else:
		# 过渡时先把注视点夹回新边界，避免从旧机位"斜着飞"
		_want_focus = _clamp_focus(_want_focus)


## 规划期构图矩形（世界 XZ）＝ **18 个战术格（`role=build`）的外包框** + 0.4m 浮点余量。
##
## 为什么**不含主堡**：主堡在棋盘左后方（x=-98.5、9×9），比最左一列（x=-90.5）还远 8m。
## 把它算进包围盒，盒中心会从 -66.25 被拖到 -72.5 —— 屏幕上就是"20 格整体右偏 6.25m、
## 左边空出一大片"。主堡本来就该是画面左上角的**视觉伴随物**，不参与居中，也不该换取景尺度。
##
## 为什么也不是"整个玩家区"：区深 40m、棋盘只占中间 23.6m，按整区构图会让棋盘缩成一条，
## 上下全是空地。按"20 格外包框"构图，棋盘自然吃满画面核心，而区的边界仍在画面内 ——
## 于是"一个区刚好一屏、两个区装不下"这两条同时成立。
func _player_rect() -> Rect2:
	var min_x := 1e9
	var max_x := -1e9
	var min_z := 1e9
	var max_z := -1e9
	for t in _arena.get("tiles", []):
		var tile: Dictionary = t
		if String(tile.get("side", "")) != "player":
			continue
		# 只要 18 个战术格：主堡（role=keep）是画面伴随物，不参与构图（见上面的注释）
		if String(tile.get("role", "")) != "build":
			continue
		var hw := float(tile.get("w", 1.0)) * 0.5
		var hd := float(tile.get("d", 1.0)) * 0.5
		min_x = minf(min_x, float(tile.get("x", 0.0)) - hw)
		max_x = maxf(max_x, float(tile.get("x", 0.0)) + hw)
		min_z = minf(min_z, float(tile.get("z", 0.0)) - hd)
		max_z = maxf(max_z, float(tile.get("z", 0.0)) + hd)
	if min_x > max_x:
		# 没有战术格（异常底壳）：退回战场矩形
		min_x = _playfield.position.x
		max_x = float(_arena.get("player_zone_x", _playfield.end.x))
		min_z = _playfield.position.y
		max_z = _playfield.end.y
	var pad := _rect_pad
	return Rect2(Vector2(min_x - pad, min_z - pad), Vector2((max_x - min_x) + pad * 2.0, (max_z - min_z) + pad * 2.0))


func _fit_region_distance(x0: float, x1: float, z0: float, z1: float) -> float:
	var rect := Rect2(Vector2(x0, z0), Vector2(x1 - x0, z1 - z0))
	return _fit_distance(rect, MARGIN_BATTLE_X, MARGIN_BATTLE_Y, -MARGIN_BATTLE_Y)


## 18 个战术格的**格心**（世界 XZ）—— 建筑顶部探针只用格心，不用包围盒角点。
## 塔只能建在格心附近（模型水平占地 ≈ 单格 42%）；用角点算塔顶会平白多要
## 0.2 NDC 的高度，等于把整块棋盘推远 15%（"棋盘显得小"的另一半原因）。
func _tile_centers() -> Array:
	var out: Array = []
	for t in _arena.get("tiles", []):
		var tile: Dictionary = t
		if String(tile.get("side", "")) != "player":
			continue
		if String(tile.get("role", "")) != "build":
			continue
		out.append(Vector3(float(tile.get("x", 0.0)), 0.0, float(tile.get("z", 0.0))))
	return out


# ===========================================================================
# 构图：二分距离，让地面矩形的角点全部落在安全 NDC 框里
# ===========================================================================
func _fit_distance(rect: Rect2, margin_x: float, margin_top: float, margin_bottom: float) -> float:
	var center := Vector3(rect.position.x + rect.size.x * 0.5, 0.0,
		rect.position.y + rect.size.y * 0.5)
	return _fit_distance_around(center, rect, margin_x, margin_top, margin_bottom)


## 同一条二分，但**注视点与矩形解耦**：规划期要把注视点往 +Z 推（让棋盘整体上移），
## 探针仍然是矩形的真实四角 —— 否则"推注视点"会顺手把棋盘按比例缩掉。
##
## 两套判据（关键）：
##   · **地面外框**（9 个点：四角 + 边中点）必须落进黄金可视区（±0.90 / 上 0.74 / 下 -0.40）
##     —— 这是"20 格全显 + 撑满"的硬指标；
##   · **建筑屋顶**（`tops`，规划期传格心 + 塔高）只要求别出屏幕（±0.995）
##     —— 塔尖可以压过顶栏的透明区，但不能顶出画外。旧版把两者用同一套边距卡，
##     结果为了几座塔把棋盘缩到屏幕 37% 宽。
func _fit_distance_around(focus: Vector3, rect: Rect2, margin_x: float,
		margin_top: float, margin_bottom: float, tops: Array = [],
		roof_top_margin: float = PLAN_TOP_MARGIN) -> float:
	var cx := rect.position.x + rect.size.x * 0.5
	var cz := rect.position.y + rect.size.y * 0.5
	var hw := rect.size.x * 0.5
	var hd := rect.size.y * 0.5
	var ground: Array[Vector3] = []
	for dx in [-1.0, 0.0, 1.0]:
		for dz in [-1.0, 0.0, 1.0]:
			if dx == 0.0 and dz == 0.0:
				continue
			ground.append(Vector3(cx + hw * dx, 0.0, cz + hd * dz))
	var roof: Array[Vector3] = []
	if tops.is_empty():
		# 没传格心（攻防阶段的区构图）：退回"角点 + 名义 8m"，只保证不出画
		for p in ground:
			roof.append(p + Vector3(0.0, 8.0, 0.0))
	else:
		for p in tops:
			roof.append((p as Vector3) + Vector3(0.0, _top_probe_h, 0.0))
	var lo := DIST_MIN
	var hi := DIST_MAX
	for _i in 26:
		var mid := (lo + hi) * 0.5
		if _fits(focus, ground, mid, margin_x, margin_top, margin_bottom) \
				and _fits(focus, roof, mid, PLAN_TOP_MARGIN, roof_top_margin, -PLAN_TOP_MARGIN):
			hi = mid
		else:
			lo = mid
	return clampf(hi, DIST_MIN, DIST_MAX)


## 规划期构图（唯一实现）：距离 + 注视点 +Z 偏移一起解。
##
## 三条硬约束，按优先级：
##   ① **水平严格居中**：yaw=0 时"注视点 X = 棋盘几何中心 X"⇔ 20 格左右对称
##      投影（`|min_ndc_x + max_ndc_x| -> 0`）。这是几何恒等式，不是调参 —— 所以
##      这里**不给 X 留任何自由度**（旧版让主堡把盒中心拉偏 6.25m，就是这么偏的）。
##   ② **纵向居安全区中线**：屏幕上下不对称（顶栏 / 手牌），棋盘中心要落在
##      `(top + bottom) / 2` 的 NDC 高度上；用一次差分量出"注视点每往 +Z 走 1 米，
##      棋盘在屏幕上移多少 NDC"，定点迭代 6 次收敛到 0.4% 以内。
##   ③ **距离二分到刚好装下**：每轮 dz 变化后都重解一次 `_fit_distance_around`，
##      因为"推注视点"与"缩距离"互相耦合（推远了近排会顶出下边界）。
func _planning_fit(rect: Rect2) -> Dictionary:
	var center := Vector3(rect.position.x + rect.size.x * 0.5, 0.0,
		rect.position.y + rect.size.y * 0.5)
	var top := _planning_top()
	var bottom := _planning_bottom()
	var target_ny := (top + bottom) * 0.5
	var centers := _tile_centers()
	# CAMP_REFORGE_03：九格是"上5下4错位"非矩形轮廓。取景必须用**真实格角**反求距离，
	# 不能拿外包矩形四个虚构角当实体（那会把近端左右两角的空白也算成棋盘，凭空拉远 9%）。
	var ground := _player_ground_probes()
	var dz := 0.0
	var dist := _fit_distance_ground(center, ground, _margin_x, top,
		bottom, centers, top)
	for _i in _focus_iters * 2:
		var vp := get_viewport()
		if vp == null:
			break
		var vs := vp.get_visible_rect().size
		if vs.y <= 1.0 or camera == null:
			break
		_place(center + Vector3(0.0, 0.0, dz), dist)
		var cur := _proj_ny_span_probes(ground)
		var mid := (cur.x + cur.y) * 0.5
		var err := target_ny - mid
		if absf(err) <= 0.002:
			break
		# 差分量灵敏度：不推投影公式，直接把注视点挪 1 米再看外轮廓走多少。
		_place(center + Vector3(0.0, 0.0, dz + 1.0), dist)
		var nxt := _proj_ny_span_probes(ground)
		var per := (nxt.x + nxt.y) * 0.5 - mid
		if absf(per) < 1e-5:
			break
		dz += clampf(err / per, -40.0, 40.0)
		dist = _fit_distance_ground(center + Vector3(0.0, 0.0, dz), ground,
			_margin_x, top, bottom, centers, top)
		# 距离一变，外轮廓的纵向跨度也变 —— 回到循环顶部重新量
	_plan_dz = dz
	# 收尾：用最终 dz 再解一次 dist，保证"最后一轮 dz"与"dist"是同一组解（不留半拍误差）
	dist = _fit_distance_ground(center + Vector3(0.0, 0.0, dz), ground,
		_margin_x, top, bottom, centers, top)
	# BATON_F_FIX：两个导出旋钮在**几何解之后**生效 —— 只影响取景，不改格子尺寸/位置。
	dz += plan_focus_dz_bias
	dist = clampf(dist * plan_distance_bias, DIST_MIN, DIST_MAX)
	# 注意 X 用 center.x **原值**，不叠加任何偏移 —— 这就是"严格居中"的唯一实现。
	return {"dist": dist, "focus": Vector3(center.x, 0.0, center.z + dz), "dz": dz}


## 规划期安全区上/下沿：窄长屏（逻辑宽高比 ≥ 2.0）用手牌/顶栏更厚的那一档。
## BATON_F_FIX：上沿还要再被"顶栏底边 − roof_clear_px"夹一次 —— 这就是 row 0 建筑
## 顶部与顶栏之间那 28~40px 呼吸缝的唯一实现。顶栏没测到时退回配置值。
func _planning_bottom() -> float:
	return _margin_bottom_narrow if _is_narrow() else _margin_bottom


func _planning_top() -> float:
	var base := _margin_top_narrow if _is_narrow() else _margin_top
	if _hud_top_ndc > -1.0:
		base = minf(base, _hud_top_ndc - _roof_clear_ndc())
	return clampf(base, 0.05, PLAN_TOP_MARGIN)


## 安全像素 → NDC 的换算（NDC 纵向总跨度是 2，所以 1px = 2 / 视口高）。
func _roof_clear_ndc() -> float:
	var h := 1080.0
	var vp := get_viewport()
	if vp != null:
		var vs := vp.get_visible_rect().size
		if vs.y > 1.0:
			h = vs.y
	return _roof_clear_px * 2.0 / h


## 顶栏底边（NDC）读数 —— 自检/报告读它，不在检查里重算。
func hud_top_ndc() -> float:
	return _hud_top_ndc


## 呼吸像素读数 / 反向验错写入口（正式值来自 planning.json）。
func roof_clear_px() -> float:
	return _roof_clear_px


func set_roof_clear_px(v: float) -> void:
	_roof_clear_px = clampf(v, 0.0, 120.0)


func _is_narrow() -> bool:
	var aspect := 1.7778
	var vp := get_viewport()
	if vp != null:
		var vs := vp.get_visible_rect().size
		if vs.y > 1.0:
			aspect = vs.x / vs.y
	return aspect >= 2.0


## 玩家正式格的**真实四角**（世界 XZ）：九格错位拓扑的外轮廓由这些点组成，
## 取景/居中/撑满都只认它们，不把错位排布的空白角当棋盘。
func _player_ground_probes() -> Array[Vector3]:
	var out: Array[Vector3] = []
	for t in _arena.get("tiles", []):
		var tile: Dictionary = t
		if String(tile.get("side", "")) != "player" or String(tile.get("role", "")) != "build":
			continue
		var x := float(tile.get("x", 0.0))
		var z := float(tile.get("z", 0.0))
		var y := float(tile.get("terrain_y", 0.0))
		var hw := float(tile.get("w", 1.0)) * 0.5
		var hd := float(tile.get("d", 1.0)) * 0.5
		for dx in [-1.0, 1.0]:
			for dz in [-1.0, 1.0]:
				out.append(Vector3(x + hw * dx, y, z + hd * dz))
	if out.is_empty():
		var r := _player_rect()
		for dx in [-1.0, 1.0]:
			for dz in [-1.0, 1.0]:
				out.append(Vector3(r.position.x + (r.size.x if dx > 0.0 else 0.0), 0.0,
					r.position.y + (r.size.y if dz > 0.0 else 0.0)))
	return out


## 以一组真实地面探针求"刚好装进安全区"的距离（二分）；roof 探针用格心+顶高。
func _fit_distance_ground(focus: Vector3, ground: Array[Vector3], margin_x: float,
		margin_top: float, margin_bottom: float, tops: Array = [],
		roof_top_margin: float = PLAN_TOP_MARGIN) -> float:
	var roof: Array[Vector3] = []
	for p in tops:
		roof.append((p as Vector3) + Vector3(0.0, _top_probe_h, 0.0))
	var lo := DIST_MIN
	var hi := DIST_MAX
	for _i in 26:
		var mid := (lo + hi) * 0.5
		if _fits(focus, ground, mid, margin_x, margin_top, margin_bottom) \
				and _fits(focus, roof, mid, PLAN_TOP_MARGIN, roof_top_margin, -PLAN_TOP_MARGIN):
			hi = mid
		else:
			lo = mid
	return clampf(hi, DIST_MIN, DIST_MAX)


func _proj_ny_span_probes(probes: Array[Vector3]) -> Vector2:
	var lo := 1e9
	var hi := -1e9
	var vp := get_viewport()
	if vp == null or camera == null:
		return Vector2.ZERO
	var vs := vp.get_visible_rect().size
	if vs.y <= 1.0:
		return Vector2.ZERO
	for p in probes:
		var ny := 1.0 - camera.unproject_position(p as Vector3).y / vs.y * 2.0
		lo = minf(lo, ny)
		hi = maxf(hi, ny)
	return Vector2(lo, hi)


## 20 格外框四角投影后的 NDC 纵向范围（`x`=下沿、`y`=上沿）。
## 这是"棋盘在屏幕上到底占多高、中心落在哪"的唯一量法，规划期迭代用它。
func _proj_ny_span(rect: Rect2) -> Vector2:
	var lo := 1e9
	var hi := -1e9
	var vp := get_viewport()
	if vp == null or camera == null:
		return Vector2.ZERO
	var vs := vp.get_visible_rect().size
	if vs.y <= 1.0:
		return Vector2.ZERO
	for dx in [-1.0, 1.0]:
		for dz in [-1.0, 1.0]:
			var p := Vector3(
				rect.position.x + (rect.size.x if dx > 0.0 else 0.0), 0.0,
				rect.position.y + (rect.size.y if dz > 0.0 else 0.0))
			var ny := 1.0 - camera.unproject_position(p).y / vs.y * 2.0
			lo = minf(lo, ny)
			hi = maxf(hi, ny)
	return Vector2(lo, hi)


func _fits(focus: Vector3, probes: Array[Vector3], dist: float,
		margin_x: float, margin_top: float, margin_bottom: float) -> bool:
	_place(focus, dist)
	var vp := get_viewport()
	if vp == null:
		return true
	var vs := vp.get_visible_rect().size
	if vs.x <= 1.0 or vs.y <= 1.0:
		return true
	for p in probes:
		var sp := camera.unproject_position(p)
		var nx := sp.x / vs.x * 2.0 - 1.0
		var ny := 1.0 - sp.y / vs.y * 2.0
		if absf(nx) > margin_x:
			return false
		if ny > margin_top or ny < margin_bottom:
			return false
	return true


func _place(center: Vector3, dist: float) -> void:
	var pitch := deg_to_rad(_pitch_deg)
	var yaw := deg_to_rad(YAW_DEG)
	var dir := Vector3(sin(yaw) * cos(pitch), sin(pitch), cos(yaw) * cos(pitch))
	camera.global_position = center + dir * dist
	camera.look_at(center, Vector3.UP)


func _apply_transform() -> void:
	_place(_focus, _dist)


# ===========================================================================
# 每帧：平滑 + 平移 + 缩放
# ===========================================================================
func _process(delta: float) -> void:
	if not _ready_done or camera == null:
		return
	if not _locked:
		_handle_pan(delta)
		_manual_idle += delta
		if _has_follow and _manual_idle >= AUTO_FOLLOW_IDLE:
			_want_focus = _clamp_focus(Vector3(_follow_target.x, 0.0, _follow_target.z))
	_focus = _focus.lerp(_want_focus, 1.0 - exp(-LERP_RATE * delta))
	_dist = lerpf(_dist, _want_dist, 1.0 - exp(-LERP_RATE * delta))
	_apply_transform()


func _handle_pan(delta: float) -> void:
	var dx := (1.0 if Input.is_key_pressed(KEY_RIGHT) else 0.0) - (1.0 if Input.is_key_pressed(KEY_LEFT) else 0.0)
	var dz := (1.0 if Input.is_key_pressed(KEY_DOWN) else 0.0) - (1.0 if Input.is_key_pressed(KEY_UP) else 0.0)
	if absf(dx) < 0.01 and absf(dz) < 0.01:
		return
	_manual_idle = 0.0
	var speed := PAN_SPEED * delta * clampf(_dist / 90.0, 0.55, 1.8)
	_want_focus += Vector3(dx * speed, 0.0, dz * speed)
	_want_focus = _clamp_focus(_want_focus)


## 鼠标拖动 / 触摸平移（Screens 的输入层调它；镜头自己不算屏幕坐标）
func pan_by(world_delta: Vector3) -> void:
	if _locked:
		return
	_manual_idle = 0.0
	_want_focus = _clamp_focus(_want_focus + Vector3(world_delta.x, 0.0, world_delta.z))


func zoom_by(factor: float) -> void:
	if _locked:
		return
	_manual_idle = 0.0
	# 上限 = 装下一个区的距离；下限 = 贴脸（但别穿到单位里）
	_want_dist = clampf(_want_dist * factor, DIST_MIN, maxf(_dist_fit, DIST_MIN + 1.0))


## 截图用：直接给一个机位距离（不等平滑）。上限仍受"一个区"约束，不许把镜头拉到能看两区。
func set_distance(d: float) -> void:
	_want_dist = clampf(d, DIST_MIN, maxf(_dist_fit, DIST_MIN + 1.0))
	_dist = _want_dist


## **只给自检反向验错用**：绕开"最大拉远 = 装下一个区"的夹取，强行给一个距离，
## 用来证明"20 格撑满画面"这条断言不是永远绿灯（拉远到 130m 必须判红）。
## 玩家入口与截图配方都碰不到它（`planning_framing_probe(force={"raw_dist":…})` 才调）。
func set_distance_raw(d: float) -> void:
	_want_dist = clampf(d, DIST_MIN, DIST_MAX)
	_dist = _want_dist


## 截图用：把平滑值立刻对齐到目标（截一帧就要到位，不能还在飞）。
func snap() -> void:
	_focus = _want_focus
	_dist = _want_dist
	_apply_transform()


## 截图用：临时改俯角（验证"地块有厚度"必须用低机位平视侧壁，正常游玩永远是 58° 俯角）。
func set_pitch_deg(deg: float) -> void:
	_pitch_deg = clampf(deg, 6.0, 89.0)


## 截图用：把夹取范围放开到整个战场，并把最大拉远抬到"能看见四周边缘"的一档。
## **只有截图脚本会调它**（`apply_shot_camera` 的 wide 分支），玩家入口碰不到。
## 用途是验收"任意合法机位都看不到图外虚空"：镜头允许放到最远，画面里也不许有虚空。
func frame_wide(rect: Rect2) -> void:
	_locked = false
	# 注意：这里连**注视点**一起放宽（grow），否则"从外面看这块地有多厚"这种机位根本到不了边界外
	_bounds = rect.grow(rect.size.x * 0.45)
	_dist_fit = maxf(_fit_distance(rect, 0.99, 0.99, -0.99) * 1.6, DIST_MIN + 1.0)
	_want_dist = _dist_fit
	_want_focus = Vector3(rect.position.x + rect.size.x * 0.5, 0.0,
		rect.position.y + rect.size.y * 0.5)


func set_focus_world(x: float, z: float) -> void:
	_manual_idle = 0.0
	_want_focus = _clamp_focus(Vector3(x, 0.0, z))


## 每帧由场景喂"我方小队质心"：镜头闲置一会儿就自动跟过去（60 秒自动战斗不看着会跑丢）。
func follow_world(x: float, z: float) -> void:
	_follow_target = Vector3(x, 0.0, z)
	_has_follow = true


func stop_follow() -> void:
	_has_follow = false


func _clamp_focus(p: Vector3) -> Vector3:
	if _bounds.size.x <= 0.0 or _bounds.size.y <= 0.0:
		return p
	# 允许注视点贴到边界内侧 2m，但绝不允许离开战场
	var inset := 2.0
	var lo_x := _bounds.position.x + inset
	var hi_x := _bounds.position.x + _bounds.size.x - inset
	var lo_z := _bounds.position.y + inset
	var hi_z := _bounds.position.y + _bounds.size.y - inset
	return Vector3(
		clampf(p.x, minf(lo_x, hi_x), maxf(lo_x, hi_x)),
		0.0,
		clampf(p.z, minf(lo_z, hi_z), maxf(lo_z, hi_z)))


# ===========================================================================
# 只读查询（自检 / 截图断言用）
# ===========================================================================
func focus_point() -> Vector3:
	return _focus


func distance() -> float:
	return _dist


func is_locked() -> bool:
	return _locked


func phase_name() -> String:
	return _phase


func bounds_rect() -> Rect2:
	return _bounds


## 战场可玩范围（三块势力区域外包矩形）：截图/自检用它验证"镜头永远不出战场"。
func playfield_rect() -> Rect2:
	return _playfield


func fit_distance() -> float:
	return _dist_fit


## 规划期"黄金可视区"（NDC）—— 自检/报告读它，不在检查里重写这两个数。
func planning_safe_zone() -> Dictionary:
	return {"x": _margin_x, "top": _planning_top(), "bottom": _planning_bottom()}


## 建筑屋顶探针高度（米）—— 自检用同一个数验"塔尖不出画"，不在检查里重写。
func planning_top_probe_h() -> float:
	return _top_probe_h


## 规划期机位读数（`dist` / `focus` / `dz` / `pitch`）。
func framing_report() -> Dictionary:
	return {
		"dist": _want_dist,
		"focus_x": _want_focus.x,
		"focus_z": _want_focus.z,
		"dz": _plan_dz,
		"pitch": _pitch_deg,
		"fov": FOV,
		"hud_top_ndc": _hud_top_ndc,
		"roof_clear_px": _roof_clear_px,
		"safe_top": _planning_top(),
		"dz_bias": plan_focus_dz_bias,
		"dist_bias": plan_distance_bias,
	}
