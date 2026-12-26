extends Node3D
## 职责：**独立的中立战斗场景**（2026-11-28 第 1 棒；2026-12-12 Baton G-2 换舞台）——
##       《青绿丘陵》战场 + 单兵层 + 战斗镜头。
## 属于：Screens/battle（表现层；由 战役战场.gd 在开战时实例化）
##
## 与规划棋盘场景彻底分家：
##   · 这里是**另一张地图**（丘陵草地 + 崖壁围合 + 阵营旗），不是把规划镜头挪过去；
##   · 作战区 Y = 0 绝对平整、四周无虚空；场地按 `levels.json` 的 battlefield 收紧；
##   · 只画单兵，不画棋盘/建筑，也不跑规则（规则全在 Model）。
##
## Baton G-2 的两处接口契约（**一个都不许动**）：
##   ① 3 秒列阵（含落地缓闪）：`all_units_landed` / `pending_drop_count` / `flash_starred_units`；
##   ② 多段式分波升空化光结算：`hold_on_settle` / `begin_settle_morph` / `settle_survivors` /
##      `begin_settle_ascend` / `begin_settle_shrink` / `settle_ascend_points` / `set_settle_color` /
##      `end_settle_hold` —— 全部原样转发给单兵层，签名与语义零改动。

const ENV_PATH := "res://Screens/world/battle/" + "\u6218\u5f79\u73af\u5883.gd"
## 2026-12-12 Baton G-2：《青绿丘陵》战场舞台原地替换旧石砖演武台（旧 战斗地形.gd 保留作回滚点）。
## 节点名仍叫 BattleTerrain、接口仍是 height_at / material_report —— 上层零改动。
const TERRAIN_PATH := "res://Screens/world/battle/" + "\u6218\u573a\u4e18\u9675.gd"
const CAMERA_PATH := "res://Screens/world/battle/" + "\u6218\u6597\u955c\u5934.gd"
const UNIT_LAYER_PATH := "res://Screens/world/units/" + "\u5355\u5175\u5c42.gd"
## 舞台变体路由的唯一入口（normal / elite / boss）。
const StageLib := preload("res://Screens/world/stage/StageVariantLibrary.gd")
## 2026-12-13 BATON_H1：战前巡礼 / 取景 / 塔顶探针的观感旋钮都在这里。
const Juice := preload("res://Screens/world/art/juice_config.gd")

## 2026-12-13 BATON_H1：战前巡礼的场景级信号（战役战场据此起星闪 / 同步倍速）。
signal intro_step(step: int)
signal intro_done
signal intro_enemy_drop

## 演出矩形相对部署线外扩（米）：给两翼战旗/侧移留空间。
const STAGE_PAD := 9.0
## 战斗镜头能看到的纵深外扩（米）。
const CAMERA_PAD_Z := 4.0
## 地面整块相对演出矩形的外扩（米）：任何机位都不露边。
const PLATEAU_PAD := 12.0

var terrain: Node3D = null
var units: Node3D = null
var camera: Node3D = null

var _arena: Dictionary = {}
var _map: Dictionary = {}
var _battlefield: Dictionary = {}
var _formation: Dictionary = {}
var _shell_size := Vector2(400.0, 200.0)
var _origin := Vector2(-200.0, 0.0)
var _r1 := 0.0
var _battle_rect := Rect2()
var _stage_rect := Rect2()
var _envelope := Rect2()
## 本场舞台变体（`hills_sunny` / `hills_pass` / `hills_ruins` / `hills_overcast`）。
var _variant: StageVariantConfig = null
var _variant_id := ""
## 制作人预览覆盖（`debug_force_variant_id`）。
var _force_variant := ""
## 部署线世界 X（舞台摆件与围合环按它算）。
var _deploy_player_x := 0.0
var _deploy_enemy_x := 0.0
var _unit_h := 1.744
## 基础阵型包络框（两条部署线 + 最宽一排；不含后排塔纵深）。
var _base_envelope := Rect2()
## 2026-12-13 BATON_H1：真实出生后的取景框只应用一次（塔死/人动都不再改机位）。
var _frame_applied := false


func build(ctx: Dictionary) -> void:
	_arena = ctx.get("arena", {})
	_map = ctx.get("battle_map", {})
	_battlefield = ctx.get("battlefield", {})
	_formation = ctx.get("formation", {})
	_r1 = float(ctx.get("r1", 0.0))
	_unit_h = float((_map.get("camera", {}) as Dictionary).get("unit_height_m", 1.744))
	var size: Dictionary = ctx.get("shell_size", {})
	_shell_size = Vector2(float(size.get("x", 400.0)), float(size.get("z", 200.0)))
	_origin = Vector2(-_shell_size.x * 0.5, 0.0)
	_compute_rects()

	# 舞台变体：制作人覆盖 > 节点类型路由（normal/elite/boss，真随机或测试固定种子）。
	_force_variant = String(ctx.get("force_variant", ""))
	_variant_id = StageLib.pick(String(ctx.get("node_type", "")), int(ctx.get("stage_seed", 0)),
		_force_variant)
	_variant = StageLib.get_variant(_variant_id)
	if _variant == null:
		push_warning("[battle-scene] no stage variant resolved: " + _variant_id)

	var look := _look_for_variant()
	var env: RefCounted = (load(ENV_PATH) as Script).new()
	env.call("build", self, look, true)

	terrain = Node3D.new()
	terrain.name = "BattleTerrain"
	terrain.set_script(load(TERRAIN_PATH) as Script)
	add_child(terrain)
	terrain.call("build", {
		"rect": _battle_rect,
		"stage_rect": _stage_rect,
		"deploy_player": _deploy_player_x,
		"deploy_enemy": _deploy_enemy_x,
		"variant": _variant,
		"battlefield": _battlefield,
	})

	units = Node3D.new()
	units.name = "UnitLayer"
	units.set_script(load(UNIT_LAYER_PATH) as Script)
	add_child(units)
	units.call("configure", ctx.get("unit_defs", {}))
	units.call("set_ground", Callable(terrain, "height_at"))
	units.call("set_arena", _arena)
	units.call("set_display_mode", false)

	# 阵型包络框：默认机位要装下的是"双方折排（每排 10 兵 / 5 塔）"，不是整块空地。
	_base_envelope = _formation_envelope()
	_envelope = _formation_envelope_with_towers()
	camera = Node3D.new()
	camera.name = "Camera"
	camera.set_script(load(CAMERA_PATH) as Script)
	add_child(camera)
	# 中点必须在 **lane 空间** 先平均再换世界米：
	# 先换米再平均会把原点偏移也平均一次（-200 变成 -100），镜头会跑到 92m 外。
	var mid_lane := (float(_battlefield.get("deploy_player", 12000.0))
		+ float(_battlefield.get("deploy_enemy", 13600.0))) * 0.5
	var mid_x := _lane_to_world(mid_lane)
	camera.call("setup", _battle_rect, _envelope, Vector3(mid_x, 0.0, 0.0),
		_map.get("camera", {}), _unit_h)
	camera.call("set_envelope", _envelope, _predicted_tower_probes())
	camera.call("snap")
	# 2026-12-13 BATON_H1：战前巡礼的三条回执（敌方空降 / 分段 / 结束）。
	if camera.has_signal("intro_enemy_drop"):
		camera.connect("intro_enemy_drop", Callable(self, "_on_intro_enemy_drop"))
	if camera.has_signal("intro_step"):
		camera.connect("intro_step", Callable(self, "_on_intro_step"))
	if camera.has_signal("intro_done"):
		camera.connect("intro_done", Callable(self, "_on_intro_done"))


## 变体的光雾 → `战役环境.gd` 吃的那份 look（形状与 battle.json › map.look 完全一致）。
## `post`（SSAO / Glow）不在变体里：那是全项目共享的 PC 高品质档，永远来自 battle.json。
func _look_for_variant() -> Dictionary:
	var look: Dictionary = (_map.get("look", {}) as Dictionary).duplicate(true)
	if _variant == null:
		return look
	var v := _variant.to_look()
	var shared: Dictionary = look.get("post", {})
	if not shared.is_empty():
		v["post"] = shared
	return v



## 世界 X = 原点 + lane × R1（与 Model 的 LaneToWorld 同一口径；R1 由场景协调器从桥传进来）。
func _lane_to_world(lane_x: float) -> float:
	return _origin.x + lane_x * _r1


func _compute_rects() -> void:
	var dp := _lane_to_world(float(_battlefield.get("deploy_player", 12000.0)))
	var de := _lane_to_world(float(_battlefield.get("deploy_enemy", 13600.0)))
	_deploy_player_x = dp
	_deploy_enemy_x = de
	var width_m := float(_battlefield.get("width", 4000.0)) * _r1
	var x0 := minf(dp, de) - STAGE_PAD
	var x1 := maxf(dp, de) + STAGE_PAD
	var z0 := -width_m * 0.5 - CAMERA_PAD_Z
	var z1 := width_m * 0.5 + CAMERA_PAD_Z
	_stage_rect = Rect2(Vector2(x0 - PLATEAU_PAD, z0 - PLATEAU_PAD),
		Vector2((x1 - x0) + PLATEAU_PAD * 2.0, (z1 - z0) + PLATEAU_PAD * 2.0))
	_battle_rect = Rect2(Vector2(x0, z0), Vector2(x1 - x0, z1 - z0))


## 阵型包络框（世界 XZ）：默认机位要装下的"真正有人的那块"。
##   X = 两条部署线 + 两侧折排余量（`camera.envelope_pad_x`）
##   Z = 最宽的一排（10 兵 × file_pitch 或 5 塔 × tower_file_pitch）+ 余量（`envelope_pad_z`）
## 全部数字来自 `battle.json`（formation / camera），这里只做几何搬运。
func _formation_envelope() -> Rect2:
	if _r1 <= 0.0:
		return _battle_rect
	var file_pitch := float(_formation.get("file_pitch", 96.0)) * _r1
	var tower_pitch := float(_formation.get("tower_file_pitch", 260.0)) * _r1
	var unit_row := maxf(float(_formation.get("max_per_row_unit", 10)), 1.0)
	var tower_row := maxf(float(_formation.get("max_per_row_tower", 5)), 1.0)
	var cam: Dictionary = _map.get("camera", {})
	var pad_x := maxf(float(cam.get("envelope_pad_x", 1.2)), 0.0)
	var pad_z := maxf(float(cam.get("envelope_pad_z", 0.8)), 0.0)
	var half_z := maxf((unit_row - 1.0) * file_pitch, (tower_row - 1.0) * tower_pitch) * 0.5 + pad_z
	var x0 := minf(_deploy_player_x, _deploy_enemy_x) - pad_x
	var x1 := maxf(_deploy_player_x, _deploy_enemy_x) + pad_x
	if x1 - x0 < 2.0:
		return _battle_rect
	return Rect2(Vector2(x0, -half_z), Vector2(x1 - x0, half_z * 2.0))


func refresh(view: Dictionary, selected: Array, status_meta: Dictionary = {}) -> void:
	if units != null and is_instance_valid(units):
		units.call("update_view", view, selected, Vector3.ZERO, false, status_meta)
	# 2026-12-13 BATON_H1：第一帧真实快照到达 → 用**真实塔位**重解一次取景（只做一次）。
	_apply_live_frame(view)


# ===========================================================================
# 2026-12-13 BATON_H1：后排防御塔纵深 + 塔顶探针 + 战前巡礼
# ===========================================================================
## 塔层离部署线的纵深（米）：近战 1 排 + 层间 line_gap + 远程 1 排。
## 这是任务单"收紧后排塔与前排步兵纵向间距"的同一组数据（battle.json formation）。
func _tower_depth_m() -> float:
	if _r1 <= 0.0:
		return 0.0
	var rank := float(_formation.get("rank_pitch", 144.0)) * _r1
	var gap := float(_formation.get("line_gap", 240.0)) * _r1
	return rank * 2.0 + gap


func _tower_pitch_m() -> float:
	return maxf(float(_formation.get("tower_file_pitch", 260.0)) * _r1, 0.1)


func _tower_row_half_z() -> float:
	var files := maxf(float(_formation.get("max_per_row_tower", 5.0)), 1.0)
	return maxf((files - 1.0) * _tower_pitch_m() * 0.5, 0.0)


## 预测包络（尚未出生单位）：在基础阵型框上补一整条后排塔纵深。
func _formation_envelope_with_towers() -> Rect2:
	if _base_envelope.size.x <= 0.1:
		return _base_envelope
	var pad := _tower_depth_m() + Juice.battle_framing_tower_rear_pad()
	var r := _base_envelope
	r.position.x -= pad
	r.size.x += pad
	return r


## 预测塔顶探针（首帧前的保守取景）：玩家后排 + 敌方前排各一整排。
func _predicted_tower_probes() -> Array:
	var out: Array = []
	var top := Juice.battle_framing_tower_top_height()
	var half_z := _tower_row_half_z()
	var files := int(maxf(float(_formation.get("max_per_row_tower", 5.0)), 1.0))
	for i in files:
		var z := -half_z + float(i) * _tower_pitch_m()
		out.append(Vector3(_deploy_player_x - _tower_depth_m(), top, z))
	var enemy_depth := Juice.battle_framing_tower_enemy_depth()
	for i in files:
		var z2 := -half_z + float(i) * _tower_pitch_m()
		out.append(Vector3(_deploy_enemy_x - enemy_depth, top, z2))
	return out


## 第一帧真实快照：把**真的出生了**的单位/塔位塞进取景框与塔顶探针。
## 门禁：只应用一次。没有塔的局只按真实站位收紧，不白留"5 塔折排"的假纵深。
func _apply_live_frame(view: Dictionary) -> void:
	if _frame_applied or camera == null or not is_instance_valid(camera):
		return
	var any := false
	var env := Rect2(Vector2(_deploy_player_x, 0.0), Vector2.ZERO)
	env = env.expand(Vector2(_deploy_enemy_x, 0.0))
	var probes: Array = []
	var points: Array = [
		Vector3(_deploy_player_x, 0.0, 0.0),
		Vector3(_deploy_enemy_x, 0.0, 0.0),
	]
	var top := Juice.battle_framing_tower_top_height()
	for raw in view.get("units", []):
		var u: Dictionary = raw
		var p := Vector2(float(u.get("x", 0.0)), float(u.get("z", 0.0)))
		env = env.expand(p)
		points.append(Vector3(p.x, 0.0, p.y))
		any = true
		if bool(u.get("is_tower", false)) and bool(u.get("alive", true)):
			probes.append(Vector3(p.x, top, p.y))
	if not any:
		return
	env = env.grow(Juice.battle_framing_tower_rear_pad())
	camera.call("set_envelope", env, probes, points)
	if not camera.call("intro_active"):
		camera.call("snap")
	_envelope = env
	_frame_applied = true


## 战前巡礼：开启（同时冻结敌方空降，等镜头拖到敌方半场再放）。
func begin_intro(cfg: Dictionary = {}) -> bool:
	if camera == null or not is_instance_valid(camera) or units == null:
		return false
	if not bool(camera.call("intro_active")):
		if units.has_method("set_enemy_drop_hold"):
			units.call("set_enemy_drop_hold", true)
		var ok := bool(camera.call("begin_intro",
			Vector3(_deploy_player_x, 0.0, 0.0), Vector3(_deploy_enemy_x, 0.0, 0.0), cfg))
		if not ok and units.has_method("set_enemy_drop_hold"):
			units.call("set_enemy_drop_hold", false)
		return ok
	return false


func skip_intro() -> void:
	if units != null and is_instance_valid(units) and units.has_method("release_enemy_drop"):
		units.call("release_enemy_drop")
	if camera != null and is_instance_valid(camera):
		camera.call("intro_skip")


func intro_to_standard() -> void:
	if camera != null and is_instance_valid(camera):
		camera.call("intro_to_standard")


func intro_active() -> bool:
	return camera != null and is_instance_valid(camera) and bool(camera.call("intro_active"))


func intro_can_skip() -> bool:
	return camera != null and is_instance_valid(camera) and bool(camera.call("intro_can_skip"))


func intro_stage() -> int:
	return int(camera.call("intro_stage")) if camera != null and is_instance_valid(camera) else 0


func set_intro_speed(speed: float) -> void:
	if camera != null and is_instance_valid(camera):
		camera.call("set_intro_speed", speed)


func _on_intro_enemy_drop() -> void:
	if units != null and is_instance_valid(units) and units.has_method("release_enemy_drop"):
		units.call("release_enemy_drop")
	emit_signal("intro_enemy_drop")


func _on_intro_step(step: int) -> void:
	emit_signal("intro_step", step)


func _on_intro_done() -> void:
	emit_signal("intro_done")


## 2026-12-13 BATON_H1：我方是否已全部落地（巡礼段 1 的星闪门禁）。
func player_units_landed() -> bool:
	if units == null or not is_instance_valid(units) or not units.has_method("side_units_landed"):
		return true
	return bool(units.call("side_units_landed", 0))


## 当前被巡礼扣住、还没放行的敌方单位数（探针）。
func held_enemy_drop_count() -> int:
	if units == null or not is_instance_valid(units) or not units.has_method("held_enemy_drop_count"):
		return 0
	return int(units.call("held_enemy_drop_count"))


## 塔顶安全边距读数（自检/截图断言直接读运行时投影，不重推公式）。
func tower_margin_report() -> Dictionary:
	if camera == null or not is_instance_valid(camera):
		return {"probes": 0, "ok": false}
	return camera.call("tower_margin_report")


## BATON_B / BATON_F_FIX2：战前 3 秒倒计时内，2★/3★ 单位整军齐闪（1★ 不闪）。
## **调用门禁**：必须等 `all_units_landed()` 为 true 后才能调（双方最后一名入场单位落地）。
func flash_starred_units(stagger: float = -1.0) -> int:
	if units == null or not is_instance_valid(units) or not units.has_method("flash_starred_units"):
		return 0
	return int(units.call("flash_starred_units", stagger))


## BATON_F_FIX2：本场入场空降是否全部落地（`all_units_landed`）。
func all_units_landed() -> bool:
	if units == null or not is_instance_valid(units) or not units.has_method("all_units_landed"):
		return true
	return bool(units.call("all_units_landed"))


## BATON_F_FIX2：还在半空/排队落地的单位数（0 = 全员落地）。
func pending_drop_count() -> int:
	if units == null or not is_instance_valid(units) or not units.has_method("pending_drop_count"):
		return 0
	return int(units.call("pending_drop_count"))


## 探针：`badge2=3 badge3=1 flash=4`。
func star_probe() -> String:
	return String(units.call("star_probe")) if units != null and is_instance_valid(units) else "badge2=0 badge3=0 flash=0"


## 伤害跳字：Model 每帧排空的事件队列原样转给单兵层（颜色由 feedback 决定）。
func push_hits(events: Array) -> void:
	if units != null and is_instance_valid(units):
		units.call("push_hits", events)


# ===========================================================================
# BATON_11：结算过渡（幸存者原地化光团 / 塔原地矗立，严禁死亡动画）
# ===========================================================================
func hold_on_settle() -> void:
	if units != null and is_instance_valid(units):
		units.call("hold_on_settle")


func begin_settle_morph(side: int, gold: bool, duration: float = -1.0) -> int:
	if units == null or not is_instance_valid(units):
		return 0
	return int(units.call("begin_settle_morph", side, gold, duration))


## 结算收尾统一清场：把 `hold_on_settle` 保留下来的模型/光团一起淡出。
##
## 2026-12-06 BATON_1：`战役战场.gd` 三处 `_battle_scene.call("end_settle_hold", fade)`
## 一直没有对应实现 —— 收尾时必报 `Invalid call. Nonexistent function 'end_settle_hold'`，
## 冻结状态也释放不掉（下一轮开战前残留光团）。这里补上转发层。
## 幂等：单兵层内部用 `settle_cleared` 去重，重复调用不崩、不叠 Tween。
func end_settle_hold(fade_sec: float = -1.0) -> void:
	if units == null or not is_instance_valid(units):
		return
	if not units.has_method("end_settle_hold"):
		return
	units.call("end_settle_hold", fade_sec)


# ===========================================================================
# BATON_2：5 段式结算 —— 幸存者名册 / 升空 / 化光收缩 / 升空后投影点 / 聚光色
#   全部转发给单兵层；防御塔的排除规则在单兵层里（is_tower / pop_weight 0）。
# ===========================================================================
func settle_survivors(side: int) -> Array:
	if units == null or not is_instance_valid(units) or not units.has_method("settle_survivors"):
		return []
	var out: Variant = units.call("settle_survivors", side)
	return out if out is Array else []


func begin_settle_ascend(uids: Array, height: float, dur: float, stagger: float) -> int:
	if units == null or not is_instance_valid(units) or not units.has_method("begin_settle_ascend"):
		return 0
	return int(units.call("begin_settle_ascend", uids, height, dur, stagger))


func begin_settle_shrink(uids: Array, dur: float = -1.0) -> int:
	if units == null or not is_instance_valid(units) or not units.has_method("begin_settle_shrink"):
		return 0
	return int(units.call("begin_settle_shrink", uids, dur))


func settle_ascend_points(uids: Array) -> Array:
	if units == null or not is_instance_valid(units) or not units.has_method("settle_ascend_points"):
		return []
	var out: Variant = units.call("settle_ascend_points", uids)
	return out if out is Array else []


func set_settle_color(side: int, color: Color) -> void:
	if units == null or not is_instance_valid(units) or not units.has_method("set_settle_color"):
		return
	units.call("set_settle_color", side, color)


func settle_morph_text() -> String:
	return String(units.call("settle_report")) if units != null else "morphing=0 held=0 towers=0 deaths_since=0"


func debug_pause_morph() -> void:
	if units != null and is_instance_valid(units):
		units.call("debug_pause_morph")


func debug_resume_morph() -> void:
	if units != null and is_instance_valid(units):
		units.call("debug_resume_morph")


func debug_step_morph(sec: float) -> void:
	if units != null and is_instance_valid(units):
		units.call("debug_step_morph", sec)


func set_time_paused(_paused: bool) -> void:
	# 站位保留：倒计时/结算期由 Model 冻结，场景不自己停动画（表现层仍要播待机）。
	pass


# ===========================================================================
# 屏幕 → 世界（战斗地面恒 Y=0；点选单位/截图都要用）
# ===========================================================================
func ground_at_screen(pos: Vector2) -> Vector3:
	var cam: Camera3D = camera.get("camera")
	if cam == null:
		return Vector3.ZERO
	var from := cam.project_ray_origin(pos)
	var dir := cam.project_ray_normal(pos)
	if absf(dir.y) < 0.00001:
		return Vector3(from.x, 0.0, from.z)
	var t := -from.y / dir.y
	var p := from + dir * maxf(t, 0.0)
	return Vector3(p.x, 0.0, p.z)


# ===========================================================================
# 镜头 / 截图
# ===========================================================================
## 战斗跟随：取**两军对阵中点**（不是我方质心）。
## 为什么不是我方质心：Baton G-2 把默认机位从 66m 拉到 26m 后，一屏横向只有 ±19m，
## 而两条部署线相距 24m —— 只跟我方会让敌军整个跑出画面（玩家是观察者，必须两边都看得见）。
## 一侧被清空后退回幸存方质心。
func follow_battle_centroid(view: Dictionary) -> void:
	var friend := Vector3.ZERO
	var friend_n := 0
	var enemy := Vector3.ZERO
	var enemy_n := 0
	for raw in view.get("units", []):
		var sq: Dictionary = raw
		if not bool(sq.get("alive", true)):
			continue
		var p := Vector3(float(sq.get("x", 0.0)), 0.0, float(sq.get("z", 0.0)))
		if int(sq.get("side", 0)) == 0:
			friend += p
			friend_n += 1
		else:
			enemy += p
			enemy_n += 1
	if friend_n > 0 and enemy_n > 0:
		var c := (friend / float(friend_n) + enemy / float(enemy_n)) * 0.5
		camera.call("follow_world", c.x, c.z)
		return
	var only := friend / float(friend_n) if friend_n > 0 else (enemy / float(enemy_n) if enemy_n > 0 else Vector3.ZERO)
	if friend_n + enemy_n > 0:
		camera.call("follow_world", only.x, only.z)
	else:
		camera.call("stop_follow")


func battle_centroid(view: Dictionary) -> Vector3:
	var hot := Vector3.ZERO
	var hot_n := 0
	var all := Vector3.ZERO
	var all_n := 0
	for s in view.get("units", []):
		var sq: Dictionary = s
		var p := Vector3(float(sq.get("x", 0.0)), 0.0, float(sq.get("z", 0.0)))
		all += p
		all_n += 1
		if String(sq.get("state", "")) == "fight":
			hot += p
			hot_n += 1
	if hot_n > 0:
		return hot / float(hot_n)
	if all_n > 0:
		return all / float(all_n)
	return Vector3(_battle_rect.get_center().x, 0.0, 0.0)


func apply_shot_camera(spec: Dictionary, view: Dictionary) -> void:
	if camera == null:
		return
	camera.call("apply_shot", spec, battle_centroid(view))
func camera_report() -> Dictionary:
	return camera.call("framing_report") if camera != null else {}


func battle_rect() -> Rect2:
	return _battle_rect


func stage_rect() -> Rect2:
	return _stage_rect


# ===========================================================================
# 屏幕坐标（截图配方用）
# ===========================================================================
func screen_pos_of_friend_unit(view: Dictionary) -> Vector2:
	return _screen_pos_of_side(view, 0)


func screen_pos_of_enemy(view: Dictionary) -> Vector2:
	var cam: Camera3D = camera.get("camera")
	if cam == null:
		return Vector2(-1.0, -1.0)
	var vp := get_viewport().get_visible_rect().size
	var center := vp * 0.5
	var best := Vector2(-1.0, -1.0)
	var best_d := 1e12
	for s in view.get("units", []):
		var sq: Dictionary = s
		if int(sq.get("side", 0)) != 1:
			continue
		var sp := cam.unproject_position(Vector3(float(sq.get("x", 0.0)), 1.0, float(sq.get("z", 0.0))))
		if sp.x < 8.0 or sp.y < 8.0 or sp.x > vp.x - 8.0 or sp.y > vp.y - 8.0:
			continue
		var d := sp.distance_squared_to(center)
		if d < best_d:
			best_d = d
			best = sp
	return best


func _screen_pos_of_side(view: Dictionary, side: int) -> Vector2:
	var cam: Camera3D = camera.get("camera")
	if cam == null:
		return Vector2(-1.0, -1.0)
	var vp := get_viewport().get_visible_rect().size
	var center := vp * 0.5
	var best := Vector2(-1.0, -1.0)
	var best_d := 1e12
	var fallback := Vector2(-1.0, -1.0)
	for s in view.get("units", []):
		var sq: Dictionary = s
		if int(sq.get("side", 1)) != side:
			continue
		if float(sq.get("hp", 0.0)) <= 0.0:
			continue
		var p := Vector3(float(sq.get("x", 0.0)), 0.0, float(sq.get("z", 0.0)))
		var sp := cam.unproject_position(p + Vector3(0.0, 0.7, 0.0))
		if fallback.x < 0.0:
			fallback = sp
		# 只挑真的落在画面里的（截图的相机可能刚跟上，队尾还在画外）
		if sp.x < 12.0 or sp.y < 12.0 or sp.x > vp.x - 12.0 or sp.y > vp.y - 12.0:
			continue
		var d := sp.distance_squared_to(center)
		if d < best_d:
			best_d = d
			best = sp
	return best if best.x >= 0.0 else fallback


# ===========================================================================
# 探针
# ===========================================================================
func anim_text() -> String:
	return String(units.call("anim_report")) if units != null else "units=0 bone=0 drop=0 atk=0 jump=0 jumps=0"


## 按兵种 id 读运行时真值（KNIGHT_01 截图/自检：上场的是谁、有没有模型）。
func unit_kind_text(uid: String) -> String:
	return String(units.call("kind_report", uid)) if units != null else uid + " total=0 model=0 anim=0 state=- landed=0"


func tracer_text() -> String:
	return String(units.call("tracer_report")) if units != null else "live=0"


## 塔的实际渲染倍率（截图/自检读运行时真值，不读数据推算）。
func tower_text() -> String:
	return String(units.call("tower_report")) if units != null else "scale=0 base=0 model_scale=0"


func tracer_min_y() -> float:
	return float(units.call("tracer_min_y")) if units != null else 999.0


func tracer_peak_y() -> float:
	return float(units.call("tracer_peak_y")) if units != null else -999.0


func model_instance_count() -> int:
	return int(units.call("model_instance_count")) if units != null else 0


func terrain_text() -> String:
	return String(terrain.call("probe")) if terrain != null else "stage=0"


## 制作人预览覆盖：`debug_force_variant_id = hills_pass` 一键切看 4 套变体。
## 只影响"下一场战斗用哪份 .tres"，不碰任何规则/数值；未知 id 返回 false 且不改状态。
func debug_force_variant_id(variant_id: String) -> bool:
	var want := variant_id.strip_edges()
	if want.is_empty():
		_force_variant = ""
		return true
	if not StageLib.has_variant(want):
		push_warning("[battle-scene] unknown stage variant: " + want)
		return false
	_force_variant = want
	return true


## 本场实际使用的变体 id（截图/自检读运行时真值）。
func stage_variant_id() -> String:
	if terrain != null and terrain.has_method("variant_id"):
		return String(terrain.call("variant_id"))
	return _variant_id


## 舞台探针：`stage=1 mode=1 variant=… shader=1 tex=5 cliff=… y=0.00`
func stage_report() -> String:
	return terrain_text()


## 机位探针：`dist=… px=… fit=… envfit=… focus=…/… env=…x…`
func camera_probe() -> String:
	return String(camera.call("probe")) if camera != null else ""


## 阵型包络框（世界 XZ）—— 自检拿它验"整排 10 兵 / 5 塔都在安全盒里"。
func formation_envelope() -> Rect2:
	return _envelope
