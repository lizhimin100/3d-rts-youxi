extends Node3D
## 职责：把 `UnitView`（**一名独立单兵一条快照**）画成工程里的真实 3D 单位 ——
##       错峰空降、行走颠簸与前倾、攻击前冲 / 开火后坐、简易弹道、受击闪白、死亡倒地、
##       **伤害跳字（红/白/常规/MISS）**。
## 属于：Screens/world/units（表现层）
##
## 纪律：
##   · 模型路径只来自 `Content/data/units.json` 的 `model_path`；没有"按兵种 id 现拼方块"的分支；
##   · 位置/朝向/血量全部来自快照（世界米），这里只做插值与动画；
##   · 表现层不判断"谁能打谁"：动作只按 `state`（march/fight/hold/dead）切，
##     `state_age` 小于 STATE_DEBOUNCE 时**不换动作**（防抖，接敌边界不会闪帧）；
##   · **没有任何操控入口**：选中只画一圈选中环 + 血条，不下指令、不改位置；
##   · 单兵制（2026-11-22）：每条视图 = 一个人，没有成员层；
##   · 伤害跳字只消费 Model 的 `events[]`（target_id / amount / feedback），不自己算颜色。
##
## 动画口径（为什么"看起来像真在打"）：
##   ① 骨骼层：模型自带 walk / attack / shoot / death 就直接播（ArtKit 会做名字映射与降级）；
##   ② 程序层：无论有没有骨骼，都叠一层**身体**动画 —— 走路上下颠 + 前倾、
##      出手瞬间向前顶一下（远程是后坐）、落地压扁回弹。骨骼只管四肢，程序层管"重心"，
##      两层叠起来才不会有"滑步平移"的塑料感；
##   ③ 手感层：受击闪白、脚下光圈、弹道拖尾 —— 这些是"打中了"的唯一视觉证据。

const UNIT_CAP := 220

## 空降：从多高、多久落地、错峰间隔（0.05~0.08 秒/人，规格写在这里）
const DROP_HEIGHT := 7.2
const DROP_TIME := 0.52
const DROP_STAGGER := 0.065
## 2026-12-13 BATON_H1：战前巡礼期间"敌方先不下落"，等镜头拖到敌方半场再放行。
var _enemy_drop_hold := false
var _held_drop: Array[int] = []

const ATTACK_HOLD := 0.36
const FLASH_TIME := 0.11
## 状态防抖：state_age 不到这个秒数就不换动作（接敌/脱战边界只抖一帧的世界，不跟）
const STATE_DEBOUNCE := 0.15
## 跳字：同屏上限与寿命。超出就丢弃（宁可少一条，不要掉帧）
const JUMP_CAP := 40
const JUMP_PER_FRAME := 24
const JUMP_LIFE := 0.72

const PLAYER_COLOR := Color(0.36, 0.62, 0.98)
const ENEMY_COLOR := Color(0.92, 0.42, 0.34)
const SELECT_COLOR := Color(0.98, 0.96, 0.84, 0.95)
const SHOT_COLOR := Color(1.0, 0.86, 0.45, 0.9)

## 表现调参：塔体型 / 塔血条位置（Content/data/juice_config.json，制作人可实时改）
const Juice := preload("res://Screens/world/art/juice_config.gd")
## BATON_B：地面星徽 + 升星白闪（红警风）。1★ 无徽，2★ V，3★ 五角星。
const StarBadge := preload("res://Screens/world/art/star_badge.gd")
## BATON_D：脚下六色状态环（增益内环 / 负面外环；头顶零图标）。
const StatusRing := preload("res://Screens/world/art/status_ring.gd")
const StarFlash := preload("res://Screens/world/art/star_flash.gd")

## BATON_F_FIX：星级角标的世界锚点高度（米，0 = 脚底）。角标本身再沿相机右/下轴
## 偏移到"画面右下角"，所以这里只给身位高度，不给任何屏幕方向。
const BADGE_ANCHOR_Y := 0.10

## 规划期微缩沙盘：展示比例 0.62 → 0.38（人越多越缩），战斗期回到 1.0。
## 口径与 Model/Board/TileFormation.cs 的 DisplayScale 一致（那边是规则的唯一实现，
## 这里只是把它画出来；改比例要两边一起改，数值不许各写一份）。
const PLAN_SCALE_MAX := 0.62
const PLAN_SCALE_MIN := 0.38
const PLAN_SCALE_FULL_AT := 16

var _units_configured: Dictionary = {}
var _units: Dictionary = {}
## 规划期陈列模式（true = 微缩 + 不播行走动画）
var _planning := false
## 每格的单位数（规划期每帧重算，只用来决定缩放）
var _tile_counts: Dictionary = {}
var _arena: Dictionary = {}
var _view: Dictionary = {}
var _selected: Array = []
## BATON_D：状态元数据（id → is_debuff / 颜色），由场景帧刷新传进来（不另读 JSON）。
var _status_meta: Dictionary = {}
var _ground: Callable = Callable()
var _warned: Dictionary = {}

var _mat_flash: StandardMaterial3D = null
var _mat_select: StandardMaterial3D = null
var _ring_mesh: ArrayMesh = null
var _shot_mesh: ArrayMesh = null
var _shot_mat: StandardMaterial3D = null
var _fx_root: Node3D = null
## 弹道池：飞行中的箭矢是**实体**（不是从射手到目标的整条亮线），
## 命中就隐藏、下一次开火复用 —— 池满 64 根，永不 new 到爆。
const TRACER_MAX := 64
var _tracers: Array = []
var _tracer_i := 0
var _jump_root: Node3D = null
var _jump_pool: Array = []
var _jump_live := 0
var _jump_total := 0
var _t := 0.0
## BATON_B：最近一次"整军齐闪"命中的单位数（自检/截图读它）。
var _last_star_flash_n := 0
## BATON_11：结算过渡。`deaths_played` 只在真正播了"倒地"时 +1，
## `_settle_death_mark` 是结算那一刻的快照 —— 战报断言"结算后没有再播死亡动画"。
var deaths_played := 0
var _settle_death_mark := -1
## BATON_11 截图钩子：化光过渡正在跑的 Tween（可整体暂停在中间帧）。
var _morph_tweens: Array[Tween] = []


func _ready() -> void:
	_mat_flash = StandardMaterial3D.new()
	_mat_flash.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	_mat_flash.albedo_color = Color(1.0, 0.74, 0.62, 0.92)
	_mat_flash.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	_mat_select = StandardMaterial3D.new()
	_mat_select.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	_mat_select.albedo_color = SELECT_COLOR
	_mat_select.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	_mat_select.cull_mode = BaseMaterial3D.CULL_DISABLED
	_ring_mesh = _make_ring_mesh(0.52, 0.62, 0.02)
	# 弹道 = 一根细长菱形箭矢（前后双尖 + 四个腰点），本地 -Z 是箭头方向。
	# 长 1.0m、粗 0.144m：在 3~15m 的远程交战里是一根"看得见但不糊屏"的针。
	_shot_mesh = _make_bolt_mesh()
	_shot_mat = StandardMaterial3D.new()
	_shot_mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	_shot_mat.albedo_color = SHOT_COLOR
	_shot_mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	_shot_mat.cull_mode = BaseMaterial3D.CULL_DISABLED
	# 自发光：箭矢在草地 / 泥地 / 阴影里都是同一亮度，不会"偶尔看不见"
	_shot_mat.emission_enabled = true
	_shot_mat.emission = Color(1.0, 0.78, 0.34)
	_shot_mat.emission_energy_multiplier = 1.35
	_fx_root = Node3D.new()
	_fx_root.name = "UnitFx"
	add_child(_fx_root)
	_jump_root = Node3D.new()
	_jump_root.name = "DamageJump"
	add_child(_jump_root)


func set_ground(fn: Callable) -> void:
	_ground = fn


func configure(units: Dictionary) -> void:
	_units_configured = units


func set_arena(arena: Dictionary) -> void:
	_arena = arena


## 切"规划期陈列 / 战斗"两种显示模式（缩放与动画口径都在这里）。
func set_display_mode(planning: bool) -> void:
	_planning = planning


func _planning_scale(count: int) -> float:
	var t := clampf(float(count - 4) / float(PLAN_SCALE_FULL_AT - 4), 0.0, 1.0)
	return lerpf(PLAN_SCALE_MAX, PLAN_SCALE_MIN, t)


func _rebuild_tile_counts() -> void:
	_tile_counts.clear()
	for sid in _units.keys():
		var rec: Dictionary = _units[sid]
		var tile := int((rec.get("sq", {}) as Dictionary).get("spawn_tile", 0))
		_tile_counts[tile] = int(_tile_counts.get(tile, 0)) + 1


# ===========================================================================
# 快照 → 实体（只做增删与"最新快照"记录，动画在 _process 里跑）
# ===========================================================================
func update_view(view: Dictionary, selected: Array, _order_point: Vector3, _has_order: bool,
		status_meta: Dictionary = {}) -> void:
	_view = view
	_selected = selected
	if not status_meta.is_empty():
		_status_meta = status_meta
	var live := {}
	var fresh: Array = []
	for s in view.get("units", []):
		var sq: Dictionary = s
		var sid := int(sq.get("id", 0))
		live[sid] = true
		if _units.has(sid):
			(_units[sid] as Dictionary)["sq"] = sq
			_sync_badge(_units[sid] as Dictionary)
			_sync_status_ring(_units[sid] as Dictionary)
		else:
			fresh.append(sq)
	# 空降错峰：同一帧新出现的 N 个人按 0.065 秒依次落地（不是"啪"一下全站好）
	for i in fresh.size():
		var fresh_row: Dictionary = fresh[i]
		_make_unit(fresh_row, float(i) * DROP_STAGGER)
		# BATON_H1：巡礼期间敌方单位先挂"不下落"（不可见），等镜头到敌方半场再放开。
		if _enemy_drop_hold and int(fresh_row.get("side", 0)) == 1:
			var sid_hold := int(fresh_row.get("id", 0))
			var rec_hold: Dictionary = _units.get(sid_hold, {})
			if not rec_hold.is_empty():
				rec_hold["drop_t"] = -1.0e9
				rec_hold["landed"] = false
				var hold_root: Node3D = rec_hold.get("root", null)
				if is_instance_valid(hold_root):
					hold_root.visible = false
				_held_drop.append(sid_hold)
	# 离场：一次少一大片 = 轮末清场（直接淡出）；零散少人 = 战死（播倒地）
	var missing: Array = []
	for sid in _units.keys():
		if not live.has(sid):
			missing.append(sid)
	var mass := missing.size() > 6
	for sid in missing:
		var rec2: Dictionary = _units.get(sid, {})
		# BATON_11：结算时"幸存者"绝不能再走死亡/淡出分支 —— 它们要么在原地化光团，
		# 要么作为防御塔原地矗立。被 hold_on_settle 标记的记录保留到场景切换为止。
		if bool(rec2.get("settle_hold", false)) or bool(rec2.get("morphing", false)):
			continue
		_retire(int(sid), mass)


func reconcile_final(view: Dictionary) -> void:
	for bolt in _tracers:
		var motion: Tween = bolt.get_meta("tw", null)
		if motion != null:
			motion.kill()
		bolt.hide()
	var survivors := {}
	for sq in view.get("units", []):
		if sq.alive:
			survivors[sq.id] = sq
	for sid in _units.keys():
		if not survivors.has(sid):
			_units[sid].root.hide()
			_units[sid].root.queue_free()
			_units.erase(sid)
	update_view({"units": survivors.values()}, [], Vector3.ZERO, false)
	for rec in _units.values():
		var root: Node3D = rec.root
		var sq: Dictionary = rec.sq
		root.visible = true
		root.position = Vector3(sq.x, _h(sq.x, sq.z), sq.z)
		root.rotation.y = rec.spawn_yaw if rec.fixed else _yaw(sq.heading)
		rec.landed = true
		rec.frozen = true
		if rec.model != null:
			_unflash(rec.model)
			rec.model.position = Vector3.ZERO
			rec.model.rotation.x = 0.0
			rec.model.scale = rec.base_scale
		if rec.anim != null:
			ArtKit.set_anim(rec.anim, "idle", 1.0, true)


func model_instance_count() -> int:
	var n := 0
	for sid in _units.keys():
		var rec: Dictionary = _units[sid]
		var node: Node3D = rec.get("model", null)
		if is_instance_valid(node) and (node as Node3D).visible:
			n += 1
	return n


# ===========================================================================
# 2026-12-13 BATON_H1：战前巡礼 —— 敌方延迟空降
# ===========================================================================
## 开：之后新出现的 side=1 单位先停在"未落地 + 不可见"，直到 `release_enemy_drop`。
## 关：立刻放行所有被扣住的敌方单位（幂等）。
func set_enemy_drop_hold(on: bool) -> void:
	_enemy_drop_hold = on
	if not on:
		release_enemy_drop()


## 放行被扣住的敌方单位：按 DROP_STAGGER 依次下落（`.0` 是负 delay = 排队）。
## 返回真正放行的数量；没有扣住的单位时返回 0（调用方不需要判空）。
func release_enemy_drop() -> int:
	_enemy_drop_hold = false
	if _held_drop.is_empty():
		return 0
	var k := 0
	for sid in _held_drop:
		var rec: Dictionary = _units.get(sid, {})
		if rec.is_empty():
			continue
		rec["drop_t"] = -float(k) * DROP_STAGGER
		rec["landed"] = false
		k += 1
	_held_drop.clear()
	return k


## 当前被巡礼扣住、还没放行的敌方单位数（探针/自检读）。
func held_enemy_drop_count() -> int:
	return _held_drop.size()


# ===========================================================================
# BATON_11：结算过渡 —— 幸存者原地化光团 / 防御塔原地矗立，严禁死亡动画
# ===========================================================================
## 结算前调用：把所有当前记录标记为"结算保留"，活着的人冻结动作。
## 之后 Model 清场时 `update_view` 不会再触发 `_retire`（倒地/淡出）。 
func hold_on_settle() -> void:
	_settle_death_mark = deaths_played
	for sid in _units.keys():
		var rec: Dictionary = _units[sid]
		rec["settle_hold"] = true
		var sq: Dictionary = rec.get("sq", {})
		if bool(sq.get("alive", true)) and float(sq.get("hp", 0.0)) > 0.0:
			rec["frozen"] = true


## BATON_14：胜方 / 败方的非塔幸存者在原地**保留模型**发光凯旋。
## 模型绝不收缩/隐藏/倒地；光团由 UI 层从胸口升腾抽离。直到 `end_settle_hold()` 才统一清场。
## 返回真正进入凯旋姿态的单位数。颜色白名单只在 juice_config.json。
func begin_settle_morph(side: int, gold: bool, duration: float = -1.0) -> int:
	var dur := duration if duration > 0.0 else Juice.settle_orb_emerge_duration()
	var color := Juice.settlement_gold_color() if gold else Juice.settlement_raid_color()
	var n := 0
	for sid in _units.keys():
		var rec: Dictionary = _units[sid]
		if int(rec.get("side", 0)) != side:
			continue
		if bool(rec.get("morphing", false)) or bool(rec.get("settle_glow", false)):
			continue
		var def: Dictionary = rec.get("def", {})
		if bool(def.get("is_tower", false)):
			continue
		var sq: Dictionary = rec.get("sq", {})
		if not bool(sq.get("alive", true)) or float(sq.get("hp", 0.0)) <= 0.0:
			continue
		# 只有"真正有战斗力权重"的非塔单兵才进入凯旋发光（pop_weight 0 的装饰实体原地保留）。
		var pw: Array = def.get("pop_weight", [])
		if pw.is_empty():
			continue
		var star_i := clampi(int(sq.get("star", 1)) - 1, 0, pw.size() - 1)
		if int(round(float(pw[star_i]))) <= 0:
			continue
		rec["morphing"] = true
		rec["settle_glow"] = true
		rec["frozen"] = true
		rec["settle_hold"] = true
		rec["landed"] = true
		# BATON_2：记录这一批的聚光色（化光闪爆 / 清场时复用同一支颜色）。
		rec["settle_color"] = color
		var root: Node3D = rec.get("root", null)
		if not is_instance_valid(root):
			continue
		n += 1
		# 幸存者必须站在场上：强制落地可见（截图快进/高倍速时入场错峰可能还没跑完）。
		root.visible = true
		rec["landed"] = true
		# 模型先对齐快照坐标（逻辑 20Hz 与渲染插值可能差一截；光团必须从模型站的地方升起）。
		var sx := float(sq.get("x", root.position.x))
		var sz := float(sq.get("z", root.position.z))
		root.position = Vector3(sx, _h(sx, sz), sz)
		root.rotation.y = _yaw(float(sq.get("heading", 0.0)))
		var anim: Node = rec.get("anim", null)
		if anim != null:
			ArtKit.set_anim(anim, "idle", 1.0, true)
		# 短促的升腾脉冲 + 常驻暖光（模型本身留在原地）。
		_spawn_morph_fx(root.position, color, dur)
		_spawn_settle_glow(rec, root.position, color)
	return n


# ===========================================================================
# BATON_2：状态 3 —— 确认轰击后「凭空升空 → 高空化光收缩」
#   只动**已进入凯旋态的非塔幸存者**；防御塔（is_tower / pop_weight 0）一律跳过。
#   升空用真实 Tween 动 root.position（_animate 在 frozen 时已让位，不会互相抢位置）。
# ===========================================================================
## 这一条记录能不能参加结算演出（与 begin_settle_morph 同一套筛选口径）。
func _settle_eligible(rec: Dictionary, side: int) -> bool:
	if side >= 0 and int(rec.get("side", -1)) != side:
		return false
	var def: Dictionary = rec.get("def", {})
	if bool(def.get("is_tower", false)):
		return false
	var sq: Dictionary = rec.get("sq", {})
	if not bool(sq.get("alive", true)) or float(sq.get("hp", 0.0)) <= 0.0:
		return false
	var pw: Array = def.get("pop_weight", [])
	if pw.is_empty():
		return false
	var star_i := clampi(int(sq.get("star", 1)) - 1, 0, pw.size() - 1)
	return int(round(float(pw[star_i]))) > 0


## 结算幸存者清单（给 UI 层做"待命标记"）：[{uid, world(地面), count, star}]。
## `side` = 0 我方 / 1 敌方；只返回非塔、活着、pop_weight>0 的单位。
func settle_survivors(side: int) -> Array:
	var out: Array = []
	for sid in _units.keys():
		var rec: Dictionary = _units[sid]
		if not _settle_eligible(rec, side):
			continue
		var root: Node3D = rec.get("root", null)
		if not is_instance_valid(root):
			continue
		var def: Dictionary = rec.get("def", {})
		var sq: Dictionary = rec.get("sq", {})
		var pw: Array = def.get("pop_weight", [])
		var star_i := clampi(int(sq.get("star", 1)) - 1, 0, pw.size() - 1)
		out.append({
			"uid": int(sid),
			"world": root.position,
			"count": int(round(float(pw[star_i]))),
			"star": int(sq.get("star", 1)),
		})
	return out


## 状态 3 第一拍：把 `uids` 里的单位沿 +Y 柔和升空 `height` 米，用时 `dur`，同批错峰 `stagger`。
## 返回真正开始升空的单位数；`uids` 为空 = 该方全部合格幸存者。
func begin_settle_ascend(uids: Array, height: float, dur: float, stagger: float) -> int:
	var h := height if height > 0.0 else Juice.settlement_ascend_height_m()
	var d := dur if dur > 0.0 else Juice.settlement_ascend_duration_sec()
	var st := stagger if stagger > 0.0 else Juice.settlement_ascend_unit_stagger_sec()
	var n := 0
	var i := 0
	for sid in _units.keys():
		var rec: Dictionary = _units[sid]
		if not bool(rec.get("settle_hold", false)):
			continue
		if not bool(rec.get("settle_glow", false)):
			continue
		if bool(rec.get("settle_shrunk", false)):
			continue
		if not uids.is_empty() and not uids.has(int(sid)):
			continue
		var root: Node3D = rec.get("root", null)
		if not is_instance_valid(root):
			continue
		var from := root.position
		rec["ascend_from"] = from
		rec["ascend_to"] = from + Vector3(0.0, h, 0.0)
		var delay := float(i) * st
		i += 1
		n += 1
		var tw := create_tween()
		tw.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
		if delay > 0.0:
			tw.tween_interval(delay)
		tw.tween_property(root, "position", rec["ascend_to"], d)
		# 升空时聚光提亮：让"蓄能"看得出来（亮度倍数来自 juice 的 light_energy）。
		for node in rec.get("settle_nodes", []):
			if node is OmniLight3D and is_instance_valid(node):
				var lt := create_tween()
				lt.tween_property(node, "light_energy",
					Juice.settle_unit_glow_light_energy() * 1.7, d)
				_morph_tweens.append(lt)
		_morph_tweens.append(tw)
	return n


## 状态 3 第二拍：最高点触发凝光闪爆 → 模型在 `dur` 内快速收缩淡隐（随后由 UI 光团接管）。
func begin_settle_shrink(uids: Array, dur: float = -1.0) -> int:
	var d := dur if dur > 0.0 else Juice.settlement_transform_shrink_sec()
	var n := 0
	for sid in _units.keys():
		var rec: Dictionary = _units[sid]
		if not bool(rec.get("settle_glow", false)):
			continue
		if bool(rec.get("settle_shrunk", false)):
			continue
		if not uids.is_empty() and not uids.has(int(sid)):
			continue
		var root: Node3D = rec.get("root", null)
		if not is_instance_valid(root):
			continue
		n += 1
		rec["settle_shrunk"] = true
		# 循环脉冲先收（否则它会一直驱动已 free 的环）。
		var pulse_tw: Tween = rec.get("settle_pulse", null)
		if pulse_tw != null and pulse_tw.is_valid():
			pulse_tw.kill()
		rec["settle_pulse"] = null
		# 聚光节点先收干净（它们留在原地会跟着收缩成一个小亮球，看起来像没过曝）。
		for node in rec.get("settle_nodes", []):
			if node != null and is_instance_valid(node):
				(node as Node3D).queue_free()
		rec["settle_nodes"] = []
		# 闪爆：一小圈白光在最高点炸开（纯表现，颜色跟随本批聚光）。
		var color: Color = rec.get("settle_color", Color.WHITE)
		_spawn_morph_fx(root.position, color, maxf(d, 0.01))
		var tw := create_tween().set_parallel(true)
		tw.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_IN)
		tw.tween_property(root, "scale", root.scale * 0.06, d)
		for mesh in root.find_children("*", "MeshInstance3D", true, false):
			if not mesh.is_queued_for_deletion():
				tw.tween_property(mesh, "transparency", 1.0, d)
		tw.chain().tween_callback(root.hide)
		_morph_tweens.append(tw)
	return n


## 升空后的世界坐标（UI 层用它算"光团该从哪里出生"）：[{uid, world}]。
func settle_ascend_points(uids: Array) -> Array:
	var out: Array = []
	for sid in _units.keys():
		var rec: Dictionary = _units[sid]
		if not bool(rec.get("settle_glow", false)):
			continue
		if not uids.is_empty() and not uids.has(int(sid)):
			continue
		var root2: Node3D = rec.get("root", null)
		var world: Vector3 = rec.get("ascend_to", Vector3.ZERO)
		if world == Vector3.ZERO and is_instance_valid(root2):
			world = root2.position
		out.append({"uid": int(sid), "world": world})
	return out


## 记录这批幸存者的聚光色（清场/化光闪爆时复用同一支颜色）。
func set_settle_color(side: int, color: Color) -> void:
	for sid in _units.keys():
		var rec: Dictionary = _units[sid]
		if _settle_eligible(rec, side) and bool(rec.get("settle_glow", false)):
			rec["settle_color"] = color


## 常驻凯旋聚光：脚下光环 + 竖直柔光柱 + 胸口暖点光。全部挂在 _fx_root，清场时一起收。
func _spawn_settle_glow(rec: Dictionary, at: Vector3, color: Color) -> void:
	if _fx_root == null or not is_instance_valid(_fx_root):
		return
	var nodes: Array[Node3D] = []
	var alpha := Juice.settle_unit_glow_alpha()
	# ① 脚下光环（缓慢脉动，像聚光灯底座）
	var ring := MeshInstance3D.new()
	ring.mesh = _ring_mesh
	var rmat := _glow_material(color, alpha * Juice.settle_unit_glow_ring_alpha_ratio())
	ring.material_override = rmat
	ring.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	ring.position = Vector3(at.x, at.y + 0.04, at.z)
	var r0 := Juice.settle_unit_glow_ring_radius()
	ring.scale = Vector3(r0, 1.0, r0)
	_fx_root.add_child(ring)
	nodes.append(ring)
	var rt := create_tween().set_loops()
	rt.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_IN_OUT)
	var pulse := Juice.settle_unit_glow_pulse_sec()
	rt.tween_property(ring, "scale", Vector3(r0 * Juice.settle_unit_glow_ring_expand(), 1.0,
		r0 * Juice.settle_unit_glow_ring_expand()), pulse)
	rt.tween_property(ring, "scale", Vector3(r0, 1.0, r0), pulse)
	# 循环脉冲**不能**进 `_morph_tweens`：那是给 `debug_step_morph` 做 custom_step 的列表，
	# 无限循环 Tween 被 custom_step 推进会触发引擎 `Infinite loop detected` 并打断同批升空/化光。
	rec["settle_pulse"] = rt
	# ② 竖直柔光柱（不是把模型收走，只是"能量在往外冒"）
	var beam := MeshInstance3D.new()
	var cyl := CylinderMesh.new()
	var h := Juice.settle_unit_glow_pillar_height()
	cyl.top_radius = 0.02
	cyl.bottom_radius = Juice.settle_unit_glow_pillar_radius()
	cyl.height = h
	cyl.radial_segments = 8
	cyl.rings = 1
	beam.mesh = cyl
	var bmat := _glow_material(color, alpha * Juice.settle_unit_glow_pillar_alpha_ratio())
	beam.material_override = bmat
	beam.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	beam.position = Vector3(at.x, at.y + h * 0.5, at.z)
	_fx_root.add_child(beam)
	nodes.append(beam)
	# ③ 胸口暖点光（照亮模型本身，金色/暗红各有阵营味道）
	var light := OmniLight3D.new()
	light.light_color = color
	light.light_energy = Juice.settle_unit_glow_light_energy()
	light.omni_range = Juice.settle_unit_glow_light_range()
	light.shadow_enabled = false
	light.position = Vector3(at.x, at.y + Juice.settle_unit_glow_light_offset_m(), at.z)
	_fx_root.add_child(light)
	nodes.append(light)
	var core := MeshInstance3D.new()
	var sphere := SphereMesh.new()
	sphere.radius = Juice.av().core_radius
	sphere.height = sphere.radius * 2
	sphere.radial_segments = 12
	sphere.rings = 6
	core.mesh = sphere
	core.material_override = _glow_material(color, alpha)
	core.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	rec.root.add_child(core)
	core.global_position = light.global_position
	nodes.append(core)
	rec["settle_nodes"] = nodes


## 统一清场：所有被 `hold_on_settle` 保留下来的模型一起淡出（结算收尾/切场时调用）。
## 幂等：`settle_cleared` 标记保证重复调用只跑一次（旧实现会叠出第二条缩放 Tween）。
func end_settle_hold(fade_sec: float = -1.0) -> void:
	var dur := fade_sec if fade_sec >= 0.0 else Juice.settle_unit_clear_fade_sec()
	for sid in _units.keys():
		var rec: Dictionary = _units[sid]
		if not bool(rec.get("settle_hold", false)):
			continue
		if bool(rec.get("settle_cleared", false)):
			continue
		rec["settle_cleared"] = true
		var pulse2: Tween = rec.get("settle_pulse", null)
		if pulse2 != null and pulse2.is_valid():
			pulse2.kill()
		rec["settle_pulse"] = null
		for node in rec.get("settle_nodes", []):
			if node != null and is_instance_valid(node):
				(node as Node3D).queue_free()
		rec["settle_nodes"] = []
		var root: Node3D = rec.get("root", null)
		if not is_instance_valid(root):
			continue
		if dur <= 0.0:
			root.hide()
			continue
		var tw := create_tween().set_parallel(true)
		tw.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_IN)
		tw.tween_property(root, "scale", Vector3.ZERO, dur)
		tw.chain().tween_callback(root.hide)
		_morph_tweens.append(tw)
		rec["settle_glow"] = false


## 3D 聚光：脚下一圈扩散光环 + 一根自下而上的光柱（颜色/尺寸/时长全部读 juice）。
func _spawn_morph_fx(at: Vector3, color: Color, dur: float) -> void:
	if _fx_root == null or not is_instance_valid(_fx_root):
		return
	var alpha := Juice.morph_glow_alpha()
	# ① 地面光环
	var ring := MeshInstance3D.new()
	ring.mesh = _ring_mesh
	var rmat := _glow_material(color, alpha)
	ring.material_override = rmat
	ring.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	ring.position = Vector3(at.x, at.y + 0.03, at.z)
	var r0 := Juice.morph_ring_radius()
	ring.scale = Vector3(r0 * 0.5, 1.0, r0 * 0.5)
	_fx_root.add_child(ring)
	var rt := create_tween().set_parallel(true)
	rt.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
	rt.tween_property(ring, "scale", Vector3(r0 * Juice.morph_ring_expand(), 1.0,
		r0 * Juice.morph_ring_expand()), dur)
	rt.tween_property(rmat, "albedo_color:a", 0.0, dur)
	rt.chain().tween_callback(ring.queue_free)
	_morph_tweens.append(rt)
	# ② 竖直光柱（细锥，自下而上亮起再收掉）
	var beam := MeshInstance3D.new()
	var cyl := CylinderMesh.new()
	var h := Juice.morph_pillar_height()
	cyl.top_radius = 0.03
	cyl.bottom_radius = Juice.morph_pillar_width()
	cyl.height = h
	cyl.radial_segments = 10
	cyl.rings = 1
	beam.mesh = cyl
	var bmat := _glow_material(color, alpha)
	beam.material_override = bmat
	beam.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	beam.position = Vector3(at.x, at.y + h * 0.5, at.z)
	beam.scale = Vector3(0.4, 0.15, 0.4)
	_fx_root.add_child(beam)
	var bt := create_tween().set_parallel(true)
	bt.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
	bt.tween_property(beam, "scale", Vector3.ONE, dur * 0.35)
	bt.tween_property(bmat, "albedo_color:a", 0.0, dur * 0.75).set_delay(dur * 0.25)
	bt.chain().tween_callback(beam.queue_free)
	_morph_tweens.append(bt)


func _glow_material(color: Color, alpha: float) -> StandardMaterial3D:
	var mat := StandardMaterial3D.new()
	mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	mat.blend_mode = BaseMaterial3D.BLEND_MODE_ADD
	mat.albedo_color = Color(color.r, color.g, color.b, alpha)
	mat.emission_enabled = true
	mat.emission = color
	mat.emission_energy_multiplier = Juice.morph_emission_energy()
	mat.cull_mode = BaseMaterial3D.CULL_DISABLED
	return mat


## 截图钩子：把化光过渡的 Tween 停在当前进度（模型保持半透明/收缩中的姿态）。
func debug_pause_morph() -> void:
	for tw in _morph_tweens:
		if tw != null and tw.is_valid() and tw.is_running():
			tw.pause()


func debug_resume_morph() -> void:
	for tw in _morph_tweens:
		if tw != null and tw.is_valid() and tw.is_paused():
			tw.play()


## 截图钩子：把化光 Tween **同步推进**到 `sec` 秒并暂停（不依赖真实帧率/截图 IO 耗时）。
func debug_step_morph(sec: float) -> void:
	for tw in _morph_tweens:
		if tw != null and tw.is_valid() and tw.is_running():
			tw.custom_step(maxf(sec, 0.0))
			tw.pause()


## 结算过渡读数（--check / 截图读取）：化光人数 / 保留人数 / 塔数 / 结算后新播的死亡数。
func settle_report() -> String:
	var morphing := 0
	var held := 0
	var towers := 0
	var visible := 0
	for sid in _units.keys():
		var rec: Dictionary = _units[sid]
		if bool(rec.get("morphing", false)):
			morphing += 1
		if bool(rec.get("settle_hold", false)):
			held += 1
		var def: Dictionary = rec.get("def", {})
		if bool(def.get("is_tower", false)) and bool((rec.get("sq", {}) as Dictionary).get("alive", true)):
			towers += 1
		if bool(rec.get("settle_glow", false)):
			var root: Node3D = rec.get("root", null)
			if is_instance_valid(root) and root.visible:
				visible += 1
	var deaths := deaths_played - (maxi(_settle_death_mark, 0) if _settle_death_mark >= 0 else deaths_played)
	return "morphing=%d held=%d towers=%d deaths_since=%d visible=%d" % [
		morphing, held, towers, deaths, visible]


## 探针（截图/自检用）：真的在播什么状态、空降了几个人、有没有骨骼动画
func anim_report() -> String:
	var bone := 0
	var dropping := 0
	var attacking := 0
	for sid in _units.keys():
		var rec: Dictionary = _units[sid]
		if rec.get("anim", null) != null:
			bone += 1
		if not bool(rec.get("landed", true)):
			dropping += 1
		if String(rec.get("state", "")) == "fight":
			attacking += 1
	return "units=%d bone=%d drop=%d atk=%d jump=%d jumps=%d" % [
		_units.size(), bone, dropping, attacking, _jump_live, _jump_total]


## 按兵种 id 读运行时真值（截图/自检用）：`total=1 model=1 anim=1 state=fight landed=1`。
## 为什么要有它：截图只能证明"画出来了"，这里证明"上场的是这名兵、而且真挂了模型"。
func kind_report(uid: String) -> String:
	var total := 0
	var modeled := 0
	var animated := 0
	var landed := 0
	var state := "-"
	for sid in _units.keys():
		var rec: Dictionary = _units[sid]
		var def: Dictionary = rec.get("def", {})
		if String(def.get("id", "")) != uid:
			continue
		total += 1
		if rec.get("model", null) != null:
			modeled += 1
		if rec.get("anim", null) != null:
			animated += 1
		if bool(rec.get("landed", false)):
			landed += 1
		state = String(rec.get("state", "-"))
	if total == 0:
		return "%s total=0 model=0 anim=0 state=- landed=0 all_model=0 all_landed=0" % uid
	return "%s total=%d model=%d anim=%d state=%s landed=%d all_model=%d all_landed=%d" % [
		uid, total, modeled, animated, state, landed,
		1 if modeled == total else 0, 1 if landed == total else 0]


# ===========================================================================
# 伤害跳字（消费 Model 的 events[]，不自己算颜色）
# ===========================================================================
## 每帧由 战役战场 调一次：`events` 里每条 = {target_id, amount, feedback, x, z, lethal, t}。
## feedback 四值：crit_or_counter（红）/ resisted（白）/ normal（常规）/ miss（灰蓝 MISS）。
func push_hits(events: Array) -> void:
	if events.is_empty():
		return
	var n := mini(events.size(), JUMP_PER_FRAME)
	for i in n:
		var e: Variant = events[i]
		if e is Dictionary:
			_spawn_jump(e)


func _spawn_jump(e: Dictionary) -> void:
	var fb := String(e.get("feedback", "normal"))
	var amount := float(e.get("amount", 0.0))
	if fb != "miss" and amount < 0.5:
		return
	var lbl := _take_label()
	if lbl == null:
		return
	if fb == "miss":
		lbl.text = "MISS"
		lbl.modulate = Color(0.74, 0.80, 0.88, 1.0)
	else:
		lbl.text = str(int(round(amount)))
		match fb:
			"crit_or_counter":
				lbl.modulate = Color(1.0, 0.30, 0.24, 1.0)
			"resisted":
				lbl.modulate = Color(0.97, 0.97, 0.93, 1.0)
			_:
				lbl.modulate = Color(1.0, 0.86, 0.52, 1.0)
	var wx := float(e.get("x", 0.0))
	var wz := float(e.get("z", 0.0))
	var y := _h(wx, wz) + 1.95
	lbl.position = Vector3(wx, y, wz)
	lbl.scale = Vector3.ONE * (1.3 if fb == "crit_or_counter" else 1.0)
	lbl.visible = true
	_jump_live += 1
	_jump_total += 1
	var tw := create_tween().set_parallel(true)
	tw.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
	tw.tween_property(lbl, "position:y", y + 0.95, JUMP_LIFE)
	tw.tween_property(lbl, "modulate:a", 0.0, JUMP_LIFE * 0.8).set_delay(JUMP_LIFE * 0.2)
	tw.chain().tween_callback(func() -> void: _recycle_label(lbl))
	lbl.set_meta("tw", tw)


func _take_label() -> Label3D:
	for lbl in _jump_pool:
		var node: Label3D = lbl
		if is_instance_valid(node) and not node.visible:
			return node
	if _jump_pool.size() < JUMP_CAP:
		var fresh := _make_label()
		_jump_pool.append(fresh)
		return fresh
	# 池满：抢最老的那个（仍在飘的先收掉）
	for lbl in _jump_pool:
		var node: Label3D = lbl
		if is_instance_valid(node):
			var tw = node.get_meta("tw", null)
			if tw != null and (tw as Tween).is_valid():
				(tw as Tween).kill()
			node.visible = false
			_jump_live = maxi(_jump_live - 1, 0)
			return node
	return null


func _make_label() -> Label3D:
	var lbl := Label3D.new()
	lbl.billboard = BaseMaterial3D.BILLBOARD_ENABLED
	lbl.no_depth_test = true
	lbl.font_size = 48
	lbl.outline_size = 10
	lbl.pixel_size = 0.0055
	lbl.outline_modulate = Color(0.06, 0.05, 0.04, 0.92)
	lbl.visible = false
	_jump_root.add_child(lbl)
	return lbl


func _recycle_label(lbl: Label3D) -> void:
	if not is_instance_valid(lbl):
		return
	lbl.visible = false
	_jump_live = maxi(_jump_live - 1, 0)


func _make_unit(sq: Dictionary, delay: float) -> void:
	var sid := int(sq.get("id", 0))
	var unit_id := String(sq.get("unit_id", ""))
	var def: Dictionary = _units_configured.get(unit_id, {})
	var root := Node3D.new()
	root.name = "U_%d" % sid
	add_child(root)
	var rec := {
		"root": root,
		"model": null,
		"anim": null,
		"sq": sq,
		"unit_id": unit_id,
		"def": def,
		"side": int(sq.get("side", 0)),
		"state": "",
		"last_x": float(sq.get("x", 0.0)),
		"last_z": float(sq.get("z", 0.0)),
		"bob": 0.0,
		"atk": 0.0,
		"cd": 0.0,
		"hit": 0.0,
		"hp": float(sq.get("hp", 1.0)),
		"drop_t": -delay,
		"landed": false,
		"squash": 0.0,
		"ring": null,
		"flash_saved": null,
	}
	_units[sid] = rec

	root.position = Vector3(float(sq.get("x", 0.0)), _h(float(sq.get("x", 0.0)), float(sq.get("z", 0.0))) + DROP_HEIGHT,
		float(sq.get("z", 0.0)))
	root.rotation.y = _yaw(float(sq.get("heading", 0.0)))
	root.visible = delay <= 0.0
	rec["fixed"] = not _planning and bool(sq.get("is_tower", false))
	rec["anchor"] = Vector3(root.position.x, _h(root.position.x, root.position.z), root.position.z)
	rec["spawn_yaw"] = root.rotation.y

	var built := _build_model(def, int(sq.get("side", 0)))
	if built.is_empty():
		# 没模型（render=false 或资产缺失）：留一个不可见的占位，别把逻辑单位从场上抹掉
		rec["fallback"] = true
		return
	root.add_child(built["node"])
	rec["model"] = built["node"]
	rec["anim"] = built["anim"]
	rec["rig"] = ModelFactory.rigs().get(def.get("model_path", ""), {})
	if not rec.rig.is_empty() and rec.rig.socket != "":
		var sk := ArtKit._find_skeleton(built.node)
		if sk != null:
			rec["skeleton"] = sk
			rec["socket"] = sk.find_bone(rec.rig.socket)
	# 2026-12-04 BATON_1：**基础缩放必须留档**。动画层每帧写 model.scale 做压扁/回弹，
	# 以前直接写 Vector3.ONE，把 units.json 的 model_scale 整个抹掉了 ——
	# 于是所有塔都以 1.0 渲染（17 米高），这才是"塔太大、射程显短"的真正根因。
	rec["base_scale"] = built["node"].scale

	var ring := MeshInstance3D.new()
	ring.name = "SelectRing"
	ring.mesh = _ring_mesh
	ring.material_override = _mat_select
	ring.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	ring.visible = false
	root.add_child(ring)
	rec["ring"] = ring

	# BATON_B：2★/3★ 单位脚下挂星徽（1★ 不画）。模型本身不随星级变化。
	_attach_badge(rec)
	# BATON_D：地面状态环（任何星级都有；无状态时自动隐藏）。
	_make_status_ring(rec)


## 单位快照的星级（1~3）。
func _star_of(rec: Dictionary) -> int:
	var sq: Dictionary = rec.get("sq", {})
	return clampi(int(sq.get("star", 1)), 1, 3)


## 给一条单位记录挂上当前星级的星徽（1★ 不挂）。
func _attach_badge(rec: Dictionary) -> void:
	var star := _star_of(rec)
	rec["badge_star"] = star
	if star < 2:
		return
	var root: Node3D = rec.get("root", null)
	if not is_instance_valid(root):
		return
	var badge := StarBadge.make(star, Juice.star_badge_px_unit())
	# BATON_F_FIX：星标不再贴模型本地 +Z（转身就跑到身后），改为锚在**身位**上，
	# 由角标自己每帧沿相机右轴/下轴摆到画面右下角（像素恒定）。
	badge.call("bind_anchor", root, Vector3(0.0, BADGE_ANCHOR_Y, 0.0))
	root.add_child(badge)
	rec["badge"] = badge


## BATON_D：地面状态环（与星徽并存：星徽在正前方 0.42m，环在脚下 0.62/0.86m）。
func _make_status_ring(rec: Dictionary) -> void:
	var root: Node3D = rec.get("root", null)
	if not is_instance_valid(root):
		return
	var ring: Node3D = StatusRing.new()
	ring.name = "StatusRing"
	root.add_child(ring)
	rec["status_ring"] = ring


## 状态变了才改环（每帧调用，内部按 id 签名短路）。
func _sync_status_ring(rec: Dictionary) -> void:
	var ring: Node3D = rec.get("status_ring", null)
	if not is_instance_valid(ring):
		return
	var sq: Dictionary = rec.get("sq", {})
	var buffs: Array[String] = []
	var debuffs: Array[String] = []
	for raw in sq.get("statuses", []):
		var st: Dictionary = raw
		var id := String(st.get("id", ""))
		if id.is_empty() or int(st.get("stacks", 0)) == 0:
			continue
		var meta: Dictionary = _status_meta.get(id, {})
		if String(meta.get("family", "")) != "sts":
			continue
		if not bool(meta.get("display_on_unit", false)):
			continue
		if bool(meta.get("is_debuff", false)):
			debuffs.append(id)
		else:
			buffs.append(id)
	ring.call("setup", buffs, debuffs)


## 状态环探针：`units=3 inner=anger outer=weak`（截图/自检读）。
func status_ring_probe() -> String:
	var shown := 0
	var sample := ""
	for sid in _units.keys():
		var rec: Dictionary = _units[sid]
		var ring: Node3D = rec.get("status_ring", null)
		if is_instance_valid(ring) and ring.visible:
			shown += 1
			if sample.is_empty():
				sample = String(ring.call("probe_text"))
	return "units=%d %s" % [shown, sample if not sample.is_empty() else "inner= outer="]


## 星级变了才换徽章（战斗中途升星 / 快照刷新）。
func _sync_badge(rec: Dictionary) -> void:
	var star := _star_of(rec)
	if int(rec.get("badge_star", 0)) == star:
		return
	var old: Variant = rec.get("badge", null)
	if old != null and is_instance_valid(old):
		(old as Node).queue_free()
	rec["badge"] = null
	rec["badge_star"] = star
	if star >= 2:
		_attach_badge(rec)


## BATON_B / BATON_F_FIX2：战斗开场整军齐闪 —— 只闪 2★/3★（1★ 不闪），按微错峰依次起闪。
## **门禁**：调用方必须等 `all_units_landed()` 为 true（双方最后一名入场单位落地）后再调，
## 早于落地一律不许闪。返回真正起闪的单位数；总错峰预算 0.45s。
func flash_starred_units(stagger: float = -1.0) -> int:
	var targets: Array = []
	for sid in _units.keys():
		var rec: Dictionary = _units[sid]
		if _star_of(rec) < 2:
			continue
		if not is_instance_valid(rec.get("root", null)) or not is_instance_valid(rec.get("model", null)):
			continue
		targets.append(rec)
	_last_star_flash_n = targets.size()
	var n := targets.size()
	if n == 0:
		return 0
	var st := stagger if stagger >= 0.0 else Juice.star_flash_unit_stagger()
	if n > 1:
		st = minf(st, 0.45 / float(n - 1))
	for i in n:
		var rec2: Dictionary = targets[i]
		StarFlash.spawn(rec2.get("root"), rec2.get("model"), float(i) * st)
	return n


## 入场空降的落地门禁（BATON_F_FIX2）：
##   ① 场上还没有任何 3D 记录 → 视为"没有需要等的单位"（true，调用方立即放行）；
##   ② 只要还有一条记录 `landed == false`（还在半空 / 还没轮到它落下）→ false；
##   ③ 全部 `landed == true` → true（= all_units_landed）。
func all_units_landed() -> bool:
	if _units.is_empty():
		return true
	for sid in _units.keys():
		if not bool((_units[sid] as Dictionary).get("landed", false)):
			return false
	return true


## 还在半空/等待落地的单位数（探针 / 截图断言读它）。
func pending_drop_count() -> int:
	var n := 0
	for sid in _units.keys():
		if not bool((_units[sid] as Dictionary).get("landed", false)):
			n += 1
	return n


## 某一方是否已全部落地（巡礼段 1 的星闪门禁用；没有该方单位 = true）。
func side_units_landed(side: int) -> bool:
	for sid in _units.keys():
		var rec: Dictionary = _units[sid]
		if int(rec.get("side", 0)) != side:
			continue
		if not bool(rec.get("landed", false)):
			return false
	return true


## 探针（截图/自检）：`badge2=3 badge3=1 flash=4`。
func star_probe() -> String:
	var b2 := 0
	var b3 := 0
	var nodes := 0
	for sid in _units.keys():
		var rec: Dictionary = _units[sid]
		var star := _star_of(rec)
		if star == 2: b2 += 1
		elif star == 3: b3 += 1
		var badge: Variant = rec.get("badge", null)
		if badge != null and is_instance_valid(badge):
			nodes += 1
	return "badge2=%d badge3=%d nodes=%d flash=%d" % [b2, b3, nodes, _last_star_flash_n]


## 造模型：真实 GLB + 阵营色 + 骨骼动画器。找不到模型返回 {}（不硬塞方块）。
func _build_model(def: Dictionary, side: int) -> Dictionary:
	if not bool(def.get("render", true)):
		return {}
	var path := String(def.get("model_path", ""))
	if path.is_empty() or not ResourceLoader.exists(path):
		if not _warned.has(path):
			_warned[path] = true
			push_warning("[unit] model missing: " + path)
		return {}
	var scale := float(def.get("model_scale", 1.0))
	# 2026-12-04 BATON_1：防御塔在数据缩放之上再乘一层"表现倍率"（juice_config.json）。
	# 旧塔体积过大 → 射程看起来短、多塔挤成一团；这里只改观感，不改任何规则数值。
	if bool(def.get("is_tower", false)):
		scale *= Juice.tower_visual_scale()
	var model: Node3D = ArtKit.build_model(path, scale, Vector3(0.6, 1.7, 0.5))
	if model == null:
		return {}
	_hide_helper_meshes(model)
	if ModelFactory.rigs().has(path):
		ModelFactory.dye_rig(model, side != 0)
	else:
		ArtKit.apply_team_color(model, PLAYER_COLOR if side == 0 else ENEMY_COLOR)
	if bool(def.get("is_tower", false)):
		for player in model.find_children("*", "AnimationPlayer", true, false):
			player.stop()
			player.active = false
		return {"node": model, "anim": null}
	var anim := ArtKit.attach_anim(model)
	if anim != null:
		ArtKit.set_anim(anim, "idle", 1.0, true)
	return {"node": model, "anim": anim}


## 个别资产自带"脚下参考平面"（方块人_步兵.glb 有一块 8×8 的 ground_ref）——
## 那是建模辅助面，进画面会变成一大块灰地板，这里统一收掉。
func _hide_helper_meshes(root: Node) -> void:
	for c in root.get_children():
		if String(c.name).begins_with("ground_ref"):
			if c is Node3D:
				(c as Node3D).visible = false
			continue
		_hide_helper_meshes(c)


# ===========================================================================
# 每帧动画
# ===========================================================================
func _process(delta: float) -> void:
	_t += delta
	if _planning:
		_rebuild_tile_counts()
	for sid in _units.keys():
		var rec: Dictionary = _units[sid]
		if is_instance_valid(rec.get("root", null)):
			_animate(rec, delta)
	_sample_tracers(delta)


## 弹道探针（截图 / 自检读运行时真值）：记录"最近 2.5 秒内飞行中箭矢"的最低高度。
## 为什么要有它：贴地亮条是**偶发**的，截图常常正好没抓到；把最近一段时间的
## 最低点记下来，断言就能稳定地说"这支箭从来没低到 0.6m 以下"。
## 输出 `live=<当前在飞> min_y=<最近最低> peak_y=<最近最高>`。
var _tracer_live := 0
var _tracer_lo := 999.0
var _tracer_hi := -999.0
var _tracer_t := 99.0


func _sample_tracers(delta: float) -> void:
	_tracer_t += delta
	var lo := 999.0
	var hi := -999.0
	var live := 0
	for m in _tracers:
		var mi: MeshInstance3D = m
		if is_instance_valid(mi) and mi.visible:
			live += 1
			var y := mi.global_position.y
			lo = minf(lo, y)
			hi = maxf(hi, y)
	_tracer_live = live
	if live > 0:
		# 每次"重新点火"（上一批已经飞完 2.5 秒）就把窗口重置，避免旧数据永远压着
		if _tracer_t > 2.5:
			_tracer_lo = lo
			_tracer_hi = hi
			_tracer_t = 0.0
		else:
			_tracer_lo = minf(_tracer_lo, lo)
			_tracer_hi = maxf(_tracer_hi, hi)


func tracer_report() -> String:
	return "live=%d min_y=%.2f peak_y=%.2f" % [_tracer_live, _tracer_lo, _tracer_hi]


## 最近 2.5 秒飞行中箭矢的最低高度（米）。"贴地亮条"会让它掉到 0.2 以下。
func tracer_min_y() -> float:
	return _tracer_lo


## 最近 2.5 秒飞行中箭矢的最高高度（米）。只在"真的开过火"时才会 > 1.0。
func tracer_peak_y() -> float:
	return _tracer_hi


## 塔的实际渲染倍率（自检/截图读）：`scale=0.270 h=4.68 base=0.270`。
## 为什么必须读运行时：units.json 的 model_scale 只是第一层，塔还要乘 juice 的 visual_scale；
## 只看数据会得出"已经放大"的假绿灯，实际渲染可能仍是旧倍率。
func tower_report() -> String:
	for sid in _units.keys():
		var rec: Dictionary = _units[sid]
		var def: Dictionary = rec.get("def", {})
		if not bool(def.get("is_tower", false)):
			continue
		var node: Node3D = rec.get("model", null)
		if not is_instance_valid(node):
			continue
		var bs: Vector3 = rec.get("base_scale", Vector3.ONE)
		return "scale=%.3f base=%.3f model_scale=%.3f" % [
			node.scale.y, bs.y, float(def.get("model_scale", 1.0))]
	return "scale=0 base=0 model_scale=0"


func _animate(rec: Dictionary, delta: float) -> void:
	# BATON_11：结算过渡期间，幸存者已被冻结 / 正在化光，帧动画一律让位给 Tween。
	if bool(rec.get("frozen", false)) or bool(rec.get("morphing", false)):
		return
	var root: Node3D = rec["root"]
	var model: Node3D = rec.get("model", null)
	var sq: Dictionary = rec.get("sq", {})

	# ---- ⓪ 缩放：规划期是"微缩棋子"，战斗期回到 1.0（平滑过渡，不跳变）----
	# 放在空降之前：新兵从半空落下的那一刻就已经是微缩比例，不会先大后小。
	var want_scale := 1.0
	if _planning:
		var tile_idx := int(sq.get("spawn_tile", 0))
		want_scale = _planning_scale(int(_tile_counts.get(tile_idx, 1)))
	root.scale = Vector3.ONE if rec.fixed else root.scale.lerp(Vector3.ONE * want_scale, 1.0 - exp(-9.0 * delta))

	# ---- ① 空降：等自己的那一拍 → 自由落体 → 压扁回弹 + 光圈 ----
	if not bool(rec["landed"]):
		_drop_tick(rec, delta, root)
		return

	# ---- ② 贴地与插值：逻辑 20Hz，渲染 60Hz，位置必须插值，否则"一顿一顿" ----
	if rec.fixed:
		_lock_foundation(rec, root)
		rec.state = sq.get("state", "hold")
		rec.cd = maxf(float(rec.cd) - delta, 0.0)
		if rec.state == "fight" and rec.cd <= 0.0:
			AudioManager.world("tower_fire", root)
			_fire_tracer(rec)
			rec.cd = float(sq.get("attack_cooldown", 1.2))
		_hit_and_selection(rec, model, sq, delta)
		return
	var tx := float(sq.get("x", rec["last_x"]))
	var tz := float(sq.get("z", rec["last_z"]))
	root.position.y = _h(tx, tz)
	var k := 1.0 - exp(-18.0 * delta)
	root.position.x = lerpf(root.position.x, tx, k)
	root.position.z = lerpf(root.position.z, tz, k)
	var moved := absf(tx - rec["last_x"]) + absf(tz - rec["last_z"]) > 0.012
	rec["last_x"] = tx
	rec["last_z"] = tz

	# ---- ③ 朝向：模型正面 -Z（工程约定）→ yaw = atan2(-dx,-dz) ----
	var want := _yaw(float(sq.get("heading", 0.0)))
	root.rotation.y = lerp_angle(root.rotation.y, want, 1.0 - exp(-12.0 * delta))

	# ---- ④ 状态机：**只认 Model 的 state**（march/fight/hold/dead），带 0.15 秒防抖 ----
	# 旧口径是读 `engaged` 布尔：接敌边界一抖就换动作，动画闪帧；现在改成
	# "state 变了 && 新状态已经稳定 STATE_DEBOUNCE 秒"才换，出手节拍仍按攻击冷却重播。
	var raw := String(sq.get("state", "hold"))
	var age := float(sq.get("state_age", 0.0))
	var moving := bool(sq.get("moving", moved))
	if model != null and not rec.rig.is_empty():
		model.scale = rec.base_scale
		_sync_rig(rec, raw, moving)
		_hit_and_selection(rec, model, sq, delta)
		return
	if raw != String(rec["state"]) and (age >= STATE_DEBOUNCE or raw == "dead"):
		rec["state"] = raw
		_play_state(rec, raw, moving)
		# 进入战斗立刻允许第一刀，不必等冷却走完一个周期
		if raw == "fight":
			rec["cd"] = 0.0
	var state := String(rec["state"])
	var cd := float(rec["cd"]) - delta
	if state == "fight" and cd <= 0.0:
		cd = maxf(float(sq.get("attack_cooldown", 1.2)), 0.35)
		rec["atk"] = ATTACK_HOLD
		_play_state(rec, "fight", false)
	if state == "fight" or float(rec["atk"]) > 0.0:
		rec["atk"] = maxf(float(rec["atk"]) - delta, 0.0)
	rec["cd"] = maxf(cd, 0.0)

	# ---- ⑤ 程序层重心动画（骨骼只管四肢）----
	if model != null:
		var walking := state == "march"
		var amp := 1.0 if state != "hold" else 0.35
		rec["bob"] = float(rec["bob"]) + delta * (9.0 if walking else 2.2)
		var bob := sin(float(rec["bob"])) * 0.055 * amp
		var lean := 0.14 if walking else 0.0
		var lunge := 0.0
		if state == "fight":
			var p := 1.0 - clampf(float(rec["atk"]) / ATTACK_HOLD, 0.0, 1.0)
			# 0→0.35：向前顶；0.35→1：收回来（远程是后坐，符号相反）
			var curve := sin(clampf(p / 0.45, 0.0, 1.0) * PI)
			lunge = curve * (0.30 if _is_ranged(rec) else 0.42)
			if _is_ranged(rec):
				lunge = -lunge * 0.45
		# 压扁回弹（落地那一拍）
		var squash := float(rec["squash"])
		if squash > 0.0:
			rec["squash"] = maxf(squash - delta * 4.2, 0.0)
		var sy := 1.0 - squash * 0.34
		var sxz := 1.0 + squash * 0.26
		var bs: Vector3 = rec.get("base_scale", Vector3.ONE)
		model.scale = Vector3(bs.x * sxz, bs.y * sy, bs.z * sxz)
		model.position = Vector3(0.0, bob, lunge)
		model.rotation.x = lean

	# ---- ⑥ 受击闪白 ----
	_hit_and_selection(rec, model, sq, delta)


var tower_pos_delta := 0.0
var tower_yaw_delta := 0.0
var tower_samples := 0


func _lock_foundation(rec: Dictionary, root: Node3D) -> void:
	var anchor: Vector3 = rec.anchor
	var yaw := float(rec.spawn_yaw)
	tower_pos_delta = maxf(tower_pos_delta, root.position.distance_to(anchor))
	tower_yaw_delta = maxf(tower_yaw_delta, absf(angle_difference(root.rotation.y, yaw)))
	tower_samples += 1
	root.position = anchor
	root.rotation = Vector3(0, yaw, 0)


func _hit_and_selection(rec: Dictionary, model: Node3D, sq: Dictionary, delta: float) -> void:
	var hp := float(sq.get("hp", 0.0))
	if hp < float(rec["hp"]) - 0.01:
		AudioManager.world("shield_block" if rec.get("guarding", false) else "unit_hurt", rec.root)
		_bite(rec, model)
	rec["hp"] = hp
	if float(rec["hit"]) > 0.0:
		rec["hit"] = float(rec["hit"]) - delta
		if float(rec["hit"]) <= 0.0:
			_unflash(model)

	# ---- ⑦ 选中环（只表示"我看的是谁"，没有任何指令入口）----
	var ring: Node3D = rec.get("ring", null)
	if ring != null:
		ring.visible = _selected.has(int(sq.get("id", 0)))
		ring.position.y = 0.02


func _drop_tick(rec: Dictionary, delta: float, root: Node3D) -> void:
	var model: Node3D = rec.get("model", null)
	rec["drop_t"] = float(rec["drop_t"]) + delta
	var t := float(rec["drop_t"])
	if t < 0.0:
		root.visible = false
		return
	root.visible = true
	var p := clampf(t / DROP_TIME, 0.0, 1.0)
	# 自由落体：y = H(1-p²) —— 越落越快，不是匀速下坠
	root.position.y = _h(root.position.x, root.position.z) + DROP_HEIGHT * (1.0 - p * p)
	if model != null and not rec.fixed:
		var bs2: Vector3 = rec.get("base_scale", Vector3.ONE)
		model.scale = Vector3(bs2.x * (1.0 - 0.12 * p), bs2.y * (1.0 + 0.22 * p), bs2.z * (1.0 - 0.12 * p))
	if p < 1.0:
		return
	rec["landed"] = true
	root.position.y = _h(root.position.x, root.position.z)
	rec["squash"] = 1.0
	if model != null:
		var bs3: Vector3 = rec.get("base_scale", Vector3.ONE)
		model.scale = bs3
	_land_ring(root.position)
	_play_state(rec, "idle", false)


## 脚下光圈：一圈贴地细环，0.34 秒内扩散淡出
func _land_ring(pos: Vector3) -> void:
	var mi := MeshInstance3D.new()
	mi.mesh = _ring_mesh
	mi.material_override = _mat_select
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	mi.position = Vector3(pos.x, pos.y + 0.03, pos.z)
	_fx_root.add_child(mi)
	mi.scale = Vector3(0.5, 1.0, 0.5)
	var mat := (_mat_select as StandardMaterial3D).duplicate() as StandardMaterial3D
	mat.albedo_color = Color(0.98, 0.94, 0.82, 0.7)
	mi.material_override = mat
	var t := create_tween().set_parallel(true)
	t.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
	t.tween_property(mi, "scale", Vector3(1.7, 1.0, 1.7), 0.34)
	t.tween_property(mat, "albedo_color:a", 0.0, 0.34)
	t.chain().tween_callback(mi.queue_free)


## 倒地位置留下的一圈暗色印子（0.5 秒淡出）—— 自己的实现，不依赖特效库的静态调用
func _death_mark(pos: Vector3) -> void:
	var mi := MeshInstance3D.new()
	mi.mesh = _ring_mesh
	var mat := (_mat_select as StandardMaterial3D).duplicate() as StandardMaterial3D
	mat.albedo_color = Color(0.30, 0.12, 0.10, 0.55)
	mi.material_override = mat
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	mi.position = Vector3(pos.x, pos.y + 0.025, pos.z)
	_fx_root.add_child(mi)
	mi.scale = Vector3(0.6, 1.0, 0.6)
	var t := create_tween().set_parallel(true)
	t.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
	t.tween_property(mi, "scale", Vector3(1.4, 1.0, 1.4), 0.5)
	t.tween_property(mat, "albedo_color:a", 0.0, 0.5)
	t.chain().tween_callback(mi.queue_free)


# 只读内核剩余冷却。首击或断帧跨过事件点时直接采样命中姿势。
func _sync_rig(rec: Dictionary, state: String, moving: bool) -> void:
	var sq: Dictionary = rec.sq
	var anim: Node = rec.anim
	if anim == null:
		return
	var guarding: bool = sq.get("active_vfx", "") == "shield_loop"
	if guarding != rec.get("guarding", false):
		rec.guarding = guarding
		anim.set_variant("guard", guarding)
		rec.winding = false
	if sq.get("charging", false) and anim.has_state("dash"):
		state = "dash"
	var left := float(sq.get("attack_remaining", 0.0))
	var sequence := int(sq.get("attack_sequence", 0))
	var fired: bool = sequence > int(rec.get("sequence", 0))
	rec.sequence = sequence
	if fired:
		var sound := "melee_clash"
		if _is_ranged(rec):
			sound = AudioManager.bank.weapons.get(rec.unit_id, "ranged_bow_release")
		AudioManager.world(sound, rec.root)
	if state != rec.state:
		rec.state = state
		rec.winding = false
		if state == "dash":
			AudioManager.world("knight_charge_hooves", rec.root)
			ArtKit.set_anim(anim, state, 1.0, true)
		elif state != "fight":
			_play_state(rec, state, moving)
		else:
			ArtKit.set_anim(anim, "idle")
	if state != "fight":
		return
	var clip := _clip_for(state, _is_ranged(rec), rec.def)
	var speed := maxf(1.0, anim.clip_length(clip) / maxf(float(sq.attack_cooldown), 0.01))
	var cue := float(rec.rig.get("guard_cue", rec.rig.cue) if guarding else rec.rig.cue)
	if fired:
		if not rec.get("winding", false):
			ArtKit.set_anim(anim, clip, speed, true)
		anim.seek_cue(cue)
		rec.winding = false
		if _is_ranged(rec):
			_fire_tracer(rec)
	elif left > 0.0 and left * speed <= cue and not rec.get("winding", false):
		rec.winding = true
		ArtKit.set_anim(anim, clip, speed, true)
		anim.seek_cue(cue - left * speed)


func _play_state(rec: Dictionary, state: String, moving: bool) -> void:
	var anim: Node = rec.get("anim", null)
	if anim == null:
		return
	var def: Dictionary = rec.get("def", {})
	var ranged := _is_ranged(rec)
	var speed := 1.0
	if state == "march" and moving:
		# 步频跟真实地速走：走得快 → 迈得急（不然脚底打滑）
		speed = clampf(float(rec["sq"].get("move_speed", 4.0)) / 3.2, 0.8, 2.2)
	ArtKit.set_anim(anim, _clip_for(state, ranged, def), speed, state == "fight")
	if state == "fight" and ranged:
		_fire_tracer(rec)


## Model 的 state → 骨骼动画名（ArtKit 负责名字映射与缺省降级）。
func _clip_for(state: String, ranged: bool, _def: Dictionary) -> String:
	match state:
		"fight":
			return "shoot" if ranged else "attack"
		"march":
			return "move"
		"dead":
			return "death"
		_:
			return "idle"


func _is_ranged(rec: Dictionary) -> bool:
	return bool((rec.get("def", {}) as Dictionary).get("projectile", false))


# ===========================================================================
# 受击 / 弹道 / 倒地
# ===========================================================================
func _bite(rec: Dictionary, model: Node3D) -> void:
	rec["hit"] = FLASH_TIME
	if rec.get("anim") != null and not rec.get("rig", {}).is_empty() and rec.state == "hold":
		ArtKit.set_anim(rec.anim, "hurt", 1.0, true)
	if model == null:
		return
	if rec.get("flash_saved", null) == null:
		var saved: Array = []
		_collect_meshes(model, saved)
		rec["flash_saved"] = saved
	for m in rec.get("flash_saved", []):
		var mi: MeshInstance3D = m
		if is_instance_valid(mi):
			mi.material_override = _mat_flash
	# 注意：这里**不调 ArtKit.vfx_hit** —— 那套特效是 Script.call 静态函数的旧路径，
	# 在当前引擎版本上会刷 "Nonexistent function 'hit_spark'"，一个人挨打一次一条 ERROR。
	# 受击的反馈就是"整身闪白 + 血条掉一截"，够读，而且零分配。


func _unflash(model: Node3D) -> void:
	if model == null:
		return
	var saved: Array = []
	_collect_meshes(model, saved)
	for mi in saved:
		if is_instance_valid(mi):
			(mi as MeshInstance3D).material_override = null


func _collect_meshes(n: Node, out: Array) -> void:
	if n is MeshInstance3D:
		out.append(n)
	for c in n.get_children():
		_collect_meshes(c, out)


## 远程弹道：一支**真实飞行**的菱形箭矢（第 4 棒重写）。
##
## 修复的三个旧病（"偶尔在地面画成贴地亮条"的真正根因）：
##   ① 旧版渲的是"射手→目标的整条线"，QuadMesh 是平面片，`look_at` 把平面法线转向飞行方向，
##      俯视 58° 时这张片几乎侧对相机 —— 屏幕上就只剩一条贴地的亮边；
##   ② `mi.scale = (1,1,d)` 写在 `look_at` **之前**，而 `look_at` 会重建整个 basis（丢掉缩放），
##      所以"拉到目标"从来没发生过，只剩中点上一段 1m 长的亮块；
##   ③ 起点/终点都用 `root.position + (0,1.1,0)`，但 `from` 与 `to` 的高度几乎相同 + 距离一近，
##      `Basis.looking_at` 在方向接近竖直时会退化，基向量乱翻，方块就随机躺倒。
##
## 现在的口径：
##   · 几何 = 菱形双锥（`_make_bolt_mesh`），任何视角都有厚度，本地 -Z 是箭头；
##   · 起点 = 射手**武器高度**（+1.18m，不是脚底），终点 = 目标**躯干高度**（+1.0m）；
##   · 轨迹 = 直线插值 + `4h·t(1-t)` 的轻微抛物线（h = 射程的 10%，最多 0.9m）；
##   · 朝向 = 逐帧用**切线**重建 basis（含竖直分量），所以箭会"抬起来再扎下去"，绝不平躺；
##   · 命中即隐：tween 走完 `visible = false` 归还池子，节点常驻、不 new 不 free。
func _fire_tracer(rec: Dictionary) -> void:
	var sq: Dictionary = rec["sq"]
	var target := int(sq.get("target_id", -1))
	if target < 0 or not _units.has(target):
		return
	var shooter: Node3D = rec.get("root", null)
	var other: Dictionary = _units[target]
	var victim: Node3D = other.get("root", null)
	if shooter == null or victim == null:
		return
	if not is_instance_valid(shooter) or not is_instance_valid(victim):
		return
	var from: Vector3 = shooter.position + Vector3(0.0, 1.18, 0.0)
	if int(rec.get("socket", -1)) >= 0:
		var sk: Skeleton3D = rec.skeleton
		from = to_local(sk.to_global(sk.get_bone_global_pose(rec.socket).origin))
	var to: Vector3 = victim.position + Vector3.UP * (ModelFactory.bar_height(other.def) - 0.25) * 0.55
	var d := from.distance_to(to)
	if d < 0.3:
		return
	var mi := _take_tracer()
	if mi == null:
		return
	var arc := minf(d * 0.10, 0.9)
	var dur := clampf(d / 46.0, 0.06, 0.22)
	var dir0 := to - from
	dir0.y += arc * 4.0 * 0.06 * 0.94  # 起手就把"抛物线切向"算进去，第一帧不躺平
	if dir0.length_squared() < 1e-6:
		return
	mi.visible = true
	mi.transform = Transform3D(Basis.looking_at(dir0.normalized(), Vector3.UP), from)
	var tw := create_tween()
	mi.set_meta("tw", tw)
	# 用 Callable.bind 而不是多行 lambda：把"每帧要用的额外参数"绑进去，
	# 留在参数表里的只有 from/to/duration，读起来就是 tween 的三件套。
	tw.tween_method(_bolt_step.bind(mi, from, to, arc), 0.0, 1.0, dur)
	tw.tween_callback(_bolt_done.bind(mi))


## 弹道逐帧：位置 = 直线插值 + `4h·t(1-t)` 的抛物线抬升；朝向 = 该点的**切线**（含竖直分量）。
## 所以箭会"先抬起来、再扎下去"，任何一帧都不会平躺贴地。
func _bolt_step(k: float, mi: MeshInstance3D, from: Vector3, to: Vector3, arc: float) -> void:
	if not is_instance_valid(mi):
		return
	var p: Vector3 = from.lerp(to, k)
	p.y += arc * 4.0 * k * (1.0 - k)
	var kn: float = minf(k + 0.06, 1.0)
	var pn: Vector3 = from.lerp(to, kn)
	pn.y += arc * 4.0 * kn * (1.0 - kn)
	var v: Vector3 = pn - p
	if v.length_squared() > 1e-8:
		mi.transform = Transform3D(Basis.looking_at(v.normalized(), Vector3.UP), p)
	else:
		mi.position = p


## 命中即隐：归还池子（节点常驻，不 new 不 free）。
func _bolt_done(mi: MeshInstance3D) -> void:
	if is_instance_valid(mi):
		mi.visible = false


## 从池子里取一根空闲箭矢；池满且全在飞时，抢"最老"的那根（先掐掉它的 tween，
## 否则两个 tween 会同时改同一个节点的 transform，箭会抽搐）。
func _take_tracer() -> MeshInstance3D:
	if _shot_mesh == null:
		return null
	for _i in _tracers.size():
		_tracer_i = (_tracer_i + 1) % _tracers.size()
		var m: MeshInstance3D = _tracers[_tracer_i]
		if not m.visible:
			return m
	if _tracers.size() < TRACER_MAX:
		var mi := MeshInstance3D.new()
		mi.mesh = _shot_mesh
		mi.material_override = _shot_mat
		mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		mi.visible = false
		_fx_root.add_child(mi)
		_tracers.append(mi)
		_tracer_i = _tracers.size() - 1
		return mi
	var old: MeshInstance3D = _tracers[_tracer_i]
	var prev: Variant = old.get_meta("tw", null)
	if prev != null and prev is Tween and (prev as Tween).is_valid():
		(prev as Tween).kill()
	return old


func _retire(sid: int, mass: bool) -> void:
	var rec: Dictionary = _units.get(sid, {})
	_units.erase(sid)
	if rec.is_empty():
		return
	var root: Node3D = rec.get("root", null)
	if not is_instance_valid(root):
		return
	# 死的时候可能正闪着白 —— 必须先把手感层摘掉，
	# 否则尸体会顶着一身白漆躺在地上（截图里就是一大块白斑）。
	if float(rec.get("hit", 0.0)) > 0.0:
		_unflash(rec.get("model", null))
	var anim: Node = rec.get("anim", null)
	if not _planning and rec.landed:
		AudioManager.world("tower_collapse" if rec.fixed else "unit_death", root)
	if anim != null and not rec.get("rig", {}).is_empty() and rec.landed:
		deaths_played += 1
		ArtKit.set_anim(anim, "death", 1.0, true)
		rec.ring.visible = false
		var fade := create_tween()
		fade.tween_interval(anim.clip_length("death"))
		for mesh in root.find_children("*", "MeshInstance3D", true, false):
			fade.parallel().tween_property(mesh, "transparency", 1.0, 0.22).set_delay(anim.clip_length("death"))
		fade.chain().tween_callback(root.queue_free)
		_death_mark(root.position)
		return
	if mass:
		var t := create_tween()
		t.tween_property(root, "scale", Vector3(0.6, 0.6, 0.6), 0.18)
		t.parallel().tween_property(root, "position:y", root.position.y - 0.4, 0.18)
		t.tween_callback(root.queue_free)
		return
	# 战死：有 death 动作就播完再淡出，没有就向前扑倒
	deaths_played += 1
	if anim != null and anim.has_method("has_state") and bool(anim.call("has_state", "death")):
		ArtKit.set_anim(anim, "death", 1.0, true)
	var t2 := create_tween()
	t2.tween_property(root, "rotation:x", 1.35, 0.34).set_ease(Tween.EASE_IN)
	t2.parallel().tween_property(root, "position:y", root.position.y - 0.25, 0.34)
	t2.tween_property(root, "scale", Vector3(1.0, 0.2, 1.0), 0.22)
	t2.tween_callback(root.queue_free)
	_death_mark(root.position)


# ===========================================================================
# 小工具
# ===========================================================================
func _h(x: float, z: float) -> float:
	if not _ground.is_valid():
		return 0.0
	var v: Variant = _ground.call(x, z)
	return float(v) if v != null else 0.0


## lane heading（弧度，+X 为 0）→ Godot yaw（模型正面 -Z）
func _yaw(heading: float) -> float:
	return atan2(-cos(heading), -sin(heading))


func _make_ring_mesh(r_in: float, r_out: float, lift: float) -> ArrayMesh:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var seg := 24
	for i in seg:
		var a0 := TAU * float(i) / float(seg)
		var a1 := TAU * float(i + 1) / float(seg)
		var o0 := Vector3(cos(a0) * r_out, lift, sin(a0) * r_out)
		var o1 := Vector3(cos(a1) * r_out, lift, sin(a1) * r_out)
		var i0 := Vector3(cos(a0) * r_in, lift, sin(a0) * r_in)
		var i1 := Vector3(cos(a1) * r_in, lift, sin(a1) * r_in)
		for pair in [[o0, o1, i1], [o0, i1, i0]]:
			for v in pair:
				st.set_color(Color.WHITE)
				st.set_normal(Vector3.UP)
				st.add_vertex(v)
	return st.commit()


## 弹道箭矢：前后双尖 + 四个腰点的**菱形窄体**，本地 -Z 指向飞行方向。
##
## 为什么不用 QuadMesh / 细长 BoxMesh（旧版）：
##   · QuadMesh 是一张平面片，`look_at` 之后平面法线跟着飞行方向转，
##     从上方 58° 俯视时几乎只看到它的"边" —— 这就是"贴地亮条"的来源；
##   · BoxMesh 的 `scale:z` 会被随后的 `look_at` 清掉（`Basis.looking_at` 重建了整个基），
##     所以"拉长到目标"从来没生效过，只剩中点上一小截亮块。
## 菱形双锥在**任意视角**都有厚度，且天然带"箭头朝前"的读感。
func _make_bolt_mesh() -> ArrayMesh:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var tip := Vector3(0.0, 0.0, -0.62)
	var tail := Vector3(0.0, 0.0, 0.38)
	var w := 0.072
	var ring := [Vector3(w, 0.0, 0.0), Vector3(0.0, w, 0.0), Vector3(-w, 0.0, 0.0), Vector3(0.0, -w, 0.0)]
	for i in 4:
		var a: Vector3 = ring[i]
		var b: Vector3 = ring[(i + 1) % 4]
		# 前锥（尖 → 腰）
		st.add_vertex(tip)
		st.add_vertex(a)
		st.add_vertex(b)
		# 后锥（腰 → 尾尖）
		st.add_vertex(tail)
		st.add_vertex(b)
		st.add_vertex(a)
	st.generate_normals()
	return st.commit()
