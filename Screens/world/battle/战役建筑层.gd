extends Node3D
## 职责：把战场上的建筑（玩家布局卡 + 敌人遭遇卡 + 规划期新建）实例化成**工程里真实的 3D 模型**，
##       并按 `TacticalTile` 的规范把它们摆到格子的**左上象限建筑位**。
## 属于：Screens/world/battle（表现层）
##
## 纪律：
##   · 只用 `planning.json` 里已有的 model_path（大本营 / 兵营 / 农场 / 哨塔…），不造占位盒；
##   · **尺寸靠 AABB 归一化**：水平占地 = 单格边长的 38%~44%（唯一实现在 `RtsTileSpec`）。
##     不是"缩到格子的 92%"—— 那会把出兵位和邻格一起吃掉；
##   · 贴地靠"模型自身 AABB 的最低点"，不靠猜高度 —— 换模型不用改代码；
##   · 玩家侧建筑正面朝 +Z（面向游玩镜头），朝向增量在 `planning.json` 的 board.building 里；
##   · 阵营换色统一走 `ArtKit.apply_team_color`（铁誓资产包只染 team / team_trim）；
##   · 建筑在战斗期**不参与寻路**，这里也不做任何碰撞体。

const KEEP := &"keep"
## BATON_B：地面星徽（2★ V / 3★ 五角星）+ 升星白闪。
const StarBadge := preload("res://Screens/world/art/star_badge.gd")
const StarFlash := preload("res://Screens/world/art/star_flash.gd")
const Juice := preload("res://Screens/world/art/juice_config.gd")

var _arena: Dictionary = {}
var _defs: Dictionary = {}          # def_id -> {model_path, model_scale}
var _spec: Dictionary = {}          # RtsTileSpec.spec_from(planning) 的产物
var _built := {}                    # "side:tile" -> Node3D
var _built_box := {}                # "side:tile" -> 模型在 holder 局部空间的 AABB（屏幕投影用）
var _badges := {}                   # "side:tile" -> 地面星徽 Node3D（1★ 不建）
## CAMP_REFORGE_04：微型行动标记（可用 = 暖金实心点；耗尽 = 灰点；额外行动挂 ×N）。
var _actions := {}                  # "side:tile" -> {left, max, node}
var _measured: Array = []           # 每次 rebuild 的实测值（自检/截图断言读它）
var _player_color := Color(0.30, 0.62, 1.00)
var _enemy_color := Color(1.00, 0.32, 0.26)


func _ready() -> void:
	set_process(false)


func configure(defs: Dictionary, player_color: Color, enemy_color: Color,
		spec: Dictionary = {}) -> void:
	_defs = defs
	_player_color = player_color
	_enemy_color = enemy_color
	_spec = spec if not spec.is_empty() else RtsTileSpec.spec_from({})


func set_arena(arena: Dictionary) -> void:
	_arena = arena
	rebuild()


## 全量重建（进规划期、建筑变动时调）。数量很小（<20），不做增量。
func rebuild() -> void:
	for k in _built.keys():
		var n: Node3D = _built[k]
		if is_instance_valid(n):
			n.queue_free()
	_built.clear()
	_built_box.clear()
	for k in _badges.keys():
		var b: Node3D = _badges[k]
		if is_instance_valid(b):
			b.queue_free()
	_badges.clear()
	for k2 in _actions.keys():
		var a: Node3D = _actions[k2].get("node", null)
		if a != null and is_instance_valid(a):
			a.queue_free()
	_actions.clear()
	_measured.clear()
	for b in _arena.get("player_buildings", []):
		_add(b as Dictionary, "player", _player_color)
	for b in _arena.get("enemy_buildings", []):
		_add(b as Dictionary, "enemy", _enemy_color)


func _add(row: Dictionary, side: String, team_color: Color) -> void:
	var def_id := String(row.get("building", ""))
	var tile_index := int(row.get("tile", 0))
	var tile := _tile(tile_index)
	if tile.is_empty() or def_id.is_empty():
		return
	# 2026-11-28 第 1 棒：**不再实例化任何 3D 基地实体**。
	# 主堡格（role=keep）只作为基地血量锚点留在数据里；玩家本体血量由顶左 HUD 承担。
	if def_id == "keep":
		return
	var def: Dictionary = _defs.get(def_id, {})
	var path := String(def.get("model_path", ""))
	if path.is_empty():
		# 没有模型就不硬塞方块 —— 记一笔，界面层会把它显示成"缺模型"
		push_warning("[buildings] no model_path for " + def_id)
		return
	var scale := float(def.get("model_scale", 1.0))
	var model: Node3D = ArtKit.build_model(path, scale, Vector3(6.0, 5.0, 6.0))
	if model == null:
		return
	var holder := Node3D.new()
	holder.name = "B_%s_%d" % [def_id, tile_index]
	holder.add_child(model)
	add_child(holder)

	# 模型自身 AABB（holder 局部空间，不含 holder 自己的变换）→
	# 用它把"占地"归一化到单格边长的 38%~44%，再把底面贴到格子高度。
	var box := _bounds_of(holder)
	var ratio := float(def.get("footprint_ratio", _spec.get("footprint_ratio", RtsTileSpec.FOOTPRINT_DEFAULT)))
	var k := RtsTileSpec.fit_scale(box.size, float(tile.get("w", 7.0)), float(tile.get("d", 7.0)), ratio)
	# 2026-12-05 BATON_8：高度封顶（哨塔这类细高模型不再被占地归一化撑成巨塔）。
	var cap := RtsTileSpec.cap_height(box.size, k, float(tile.get("w", 7.0)),
		float(tile.get("d", 7.0)), _spec)
	var capped := bool(cap[1])
	k = float(cap[0])
	holder.scale = Vector3(k, k, k)
	# 底座中心 → 格子左上象限；锚点仍以 Model 的左上角角点为准
	var ax := float(tile.get("building_x", tile.get("x", 0.0)))
	var az := float(tile.get("building_z", tile.get("z", 0.0)))
	var c := RtsTileSpec.center(tile, Vector2(ax, az), _spec)
	holder.position = Vector3(c.x, float(tile.get("terrain_y", 0.0)) - box.position.y * k, c.y)
	holder.rotation.y = deg_to_rad(RtsTileSpec.yaw_deg(tile, _spec, side))
	ArtKit.apply_team_color(holder, team_color)
	# BATON_F_FIX：建筑必须真的投影 —— 逐网格显式打开 cast_shadow。
	# （旧资产/占位件可能带着 OFF；一旦被关掉，画面现象就是"影子只剩一小块"。）
	_force_shadow(holder)
	_built["%s:%d" % [side, tile_index]] = holder
	_built_box["%s:%d" % [side, tile_index]] = box
	_record(side, def_id, tile, holder, box, k, capped)
	_add_badge("%s:%d" % [side, tile_index], holder, int(row.get("star", 1)), tile)
	_add_action_marker(side, tile, row)


## CAMP_REFORGE_04：建筑行动标记（**常驻极小**，不遮建筑、不遮单位）：
##   · 可用 = 暖金右下角小方点；耗尽 = 同尺寸灰点（建筑本体亮度不变，被动支援仍看起来有效）；
##   · 本轮行动上限 > 1 时，在点上方挂一个 `×N` 的小字（额外行动可以一眼读出来）。
func _add_action_marker(side: String, tile: Dictionary, row: Dictionary) -> void:
	if side != "player":
		return
	var left := int(row.get("actions_left", 0))
	var cap := int(row.get("actions_max", 0))
	if cap <= 0:
		return
	var key := "%s:%d" % [side, int(tile.get("index", 0))]
	var holder := Node3D.new()
	holder.name = "Action_%d" % int(tile.get("index", 0))
	add_child(holder)
	var mi := MeshInstance3D.new()
	var plane := PlaneMesh.new()
	# 可用 = 略大一档的暖金点；耗尽 = 更小的灰点（尺寸 + 颜色双通道，远近都能一眼分）。
	plane.size = Vector2(0.36, 0.36) if left > 0 else Vector2(0.24, 0.24)
	mi.mesh = plane
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	var mat := StandardMaterial3D.new()
	mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	mat.cull_mode = BaseMaterial3D.CULL_DISABLED
	mat.albedo_color = Color(1.0, 0.72, 0.20, 0.95) if left > 0 else Color(0.62, 0.62, 0.60, 0.42)
	mi.material_override = mat
	holder.add_child(mi)
	var tw := maxf(float(tile.get("w", 7.0)), 0.01)
	var td := maxf(float(tile.get("d", 7.0)), 0.01)
	holder.position = Vector3(
		float(tile.get("x", 0.0)) + tw * 0.5 - 0.55,
		float(tile.get("terrain_y", 0.0)) + 0.03,
		float(tile.get("z", 0.0)) + td * 0.5 - 0.55)
	if left > 1:
		var label := Label3D.new()
		label.text = "×%d" % left
		label.font_size = 36
		label.pixel_size = 0.0032
		label.billboard = BaseMaterial3D.BILLBOARD_ENABLED
		label.no_depth_test = false
		label.modulate = Color(1.0, 0.86, 0.45, 0.95)
		label.outline_size = 5
		label.outline_modulate = Color(0.08, 0.06, 0.03, 0.85)
		label.position = Vector3(0.0, 0.42, 0.0)
		holder.add_child(label)
	_actions[key] = {"left": left, "max": cap, "node": holder}


## 探针：`ready=3 spent=1 extra=0`（截图 / --check 读运行时真值）。
func action_report() -> String:
	var ready := 0
	var spent := 0
	var extra := 0
	for k in _actions.keys():
		var row: Dictionary = _actions[k]
		if int(row.get("left", 0)) > 0:
			ready += 1
		else:
			spent += 1
		if int(row.get("max", 0)) > 1:
			extra += 1
	return "ready=%d spent=%d extra=%d" % [ready, spent, extra]



## BATON_B：给一座建筑铺地面星徽（1★ 不画；2★ V；3★ 五角星）。
## 星徽挂在**建筑层根节点**上（不挂 holder）—— holder 带归一化缩放，挂进去会把徽章一起缩掉。
func _add_badge(key: String, holder: Node3D, star: int, tile: Dictionary = {}) -> void:
	var old: Variant = _badges.get(key, null)
	if old != null and is_instance_valid(old):
		(old as Node).queue_free()
	_badges.erase(key)
	if star < 2 or holder == null or not is_instance_valid(holder):
		return
	var badge := StarBadge.make(star, Juice.star_badge_px_building())
	# BATON_F_FIX：锚点 = **建筑底座中心的地面点**（不是格子中心）。
	# 两者差着"左上象限偏移"那 0.76 格；按格子中心锚会让角标飘到隔壁格，
	# 按底座中心锚才是玩家直觉里的"这座建筑的右下角"。
	var by := float(tile.get("terrain_y", holder.position.y))
	badge.call("set_world_anchor", Vector3(holder.position.x, by, holder.position.z))
	add_child(badge)
	_badges[key] = badge


## BATON_F_FIX：递归把建筑的每个 MeshInstance3D 设成**投影**（不透明实体必须投影）。
## 露出来的只有星徽/状态环这类"装饰件"，它们自己会显式关掉，不在这棵树里。
func _force_shadow(n: Node) -> void:
	if n is MeshInstance3D:
		(n as MeshInstance3D).cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_ON
	for c in n.get_children():
		_force_shadow(c)


## 探针：`meshes=N on=N`（自检读它验"建筑全都在投影"）。
func shadow_report() -> String:
	var total := 0
	var on := 0
	for k in _built.keys():
		var holder: Node3D = _built[k]
		if holder == null or not is_instance_valid(holder):
			continue
		for mi in holder.find_children("*", "MeshInstance3D", true, false):
			var m := mi as MeshInstance3D
			if m == null:
				continue
			total += 1
			if m.cast_shadow == GeometryInstance3D.SHADOW_CASTING_SETTING_ON:
				on += 1
	return "meshes=%d on=%d" % [total, on]


## 探针：`badge2=2 badge3=1`（1★ 不计）。
func star_badge_report() -> String:
	var b2 := 0
	var b3 := 0
	for k in _badges.keys():
		# 只统计玩家侧：敌方遭遇战建筑在棋盘外，不属于"玩家的升星验收"。
		if not String(k).begins_with("player:"):
			continue
		var node: Node3D = _badges[k]
		if not is_instance_valid(node):
			continue
		var star := int(node.get_meta("star", 0))
		if star == 2: b2 += 1
		elif star == 3: b3 += 1
	return "badge2=%d badge3=%d" % [b2, b3]


func _tile(index: int) -> Dictionary:
	for t in _arena.get("tiles", []):
		var d: Dictionary = t
		if int(d.get("index", 0)) == index:
			return d
	return {}


# ===========================================================================
# 实测：建筑到底多大、站哪、朝哪（自检读这里，不看配置也不看源码）
# ===========================================================================
#
# 为什么要在运行时量：`footprint_ratio` 只是"想要多少"，真正落到画面上的是
# "模型 AABB × 归一化系数"。中间任何一个环节错了（AABB 取错、缩放顺序反了、
# LOD 组把三档包围盒合并了），配置依然是 0.38，画面却是另一个尺寸 ——
# 所以断言必须量**摆上去之后的世界尺寸**。
func _record(side: String, def_id: String, tile: Dictionary, holder: Node3D,
		box: AABB, k: float, capped: bool = false) -> void:
	var tw := maxf(float(tile.get("w", 7.0)), 0.01)
	var td := maxf(float(tile.get("d", 7.0)), 0.01)
	var span_x := box.size.x * k
	var span_z := box.size.z * k
	var yaw := holder.rotation.y
	var ac := absf(cos(yaw))
	var as_ := absf(sin(yaw))
	var ex := span_x * 0.5 * ac + span_z * 0.5 * as_
	var ez := span_x * 0.5 * as_ + span_z * 0.5 * ac
	var tx := float(tile.get("x", 0.0))
	var tz := float(tile.get("z", 0.0))
	var cx := holder.position.x
	var cz := holder.position.z
	var inside := (cx - ex >= tx - tw * 0.5 - 0.02) and (cx + ex <= tx + tw * 0.5 + 0.02) \
		and (cz - ez >= tz - td * 0.5 - 0.02) and (cz + ez <= tz + td * 0.5 + 0.02)
	_measured.append({
		"def": def_id,
		"side": side,
		"tile": int(tile.get("index", 0)),
		# 水平占地 / 单格短边（口径与 RtsTileSpec.fit_scale 一致）
		"ratio": maxf(span_x, span_z) / minf(tw, td),
		# 底座中心相对格中心的本地偏移（以格边长为单位，负 = 左上）
		"off_u": (cx - tx) / tw,
		"off_v": (cz - tz) / td,
		"yaw": rad_to_deg(yaw),
		"inside": inside,
		"height": box.size.y * k,
		# 高度封顶生效的建筑：占地会小于 38%，这是**预期**的例外（细高塔不再被撑成巨塔）
		"capped": capped,
	})


## 实测摘要（一行）：截图断言 `expect_scene_state: ["space_probe", "..."]` 读它。
func measure_text() -> String:
	if _measured.is_empty():
		return "n=0 space_ok=0"
	var lo := 9.0
	var hi := -9.0
	var inside := 0
	var capped_n := 0
	var yaw_p := 0.0
	var yaw_e := 0.0
	var uv := Vector2.ZERO
	for m in _measured:
		var row: Dictionary = m
		if bool(row.get("capped", false)):
			capped_n += 1
		else:
			lo = minf(lo, float(row.get("ratio", 0.0)))
		hi = maxf(hi, float(row.get("ratio", 0.0)))
		if bool(row.get("inside", false)):
			inside += 1
		if String(row.get("side", "")) == "player":
			yaw_p = float(row.get("yaw", 0.0))
			uv = Vector2(float(row.get("off_u", 0.0)), float(row.get("off_v", 0.0)))
		else:
			yaw_e = float(row.get("yaw", 0.0))
	var want_u := float(_spec.get("anchor_u", RtsTileSpec.ANCHOR_U_DEFAULT))
	var want_v := float(_spec.get("anchor_v", RtsTileSpec.ANCHOR_V_DEFAULT))
	var ok := lo >= RtsTileSpec.FOOTPRINT_MIN - 0.006 and hi <= RtsTileSpec.FOOTPRINT_MAX + 0.006 \
		and absf(uv.x - want_u) <= 0.02 and absf(uv.y - want_v) <= 0.02 \
		and inside == _measured.size() \
		and absf(rad_to_deg(deg_to_rad(yaw_p)) - 180.0) <= 2.0
	# 每类建筑的实测高度（米）：哨塔比例倒挂的验收读数（与兵营/农场同屏对比）
	var hs := {}
	for m in _measured:
		var row2: Dictionary = m
		hs[String(row2.get("def", ""))] = float(row2.get("height", 0.0))
	var hkeys := hs.keys()
	hkeys.sort()
	var htxt := ""
	for k in hkeys:
		htxt += "%s:%.2f " % [String(k), float(hs[k])]
	return "n=%d ratio=%.3f..%.3f uv=%.2f,%.2f yaw_p=%.0f yaw_e=%.0f inside=%d/%d capped=%d space_ok=%d hs=%s" % [
		_measured.size(), lo, hi, uv.x, uv.y, yaw_p, yaw_e, inside, _measured.size(),
		capped_n, 1 if ok else 0, htxt.strip_edges()]


## 指针是否压在某座建筑的**屏幕投影**上 → 返回它所在的格子（0 = 没压着）。
## 为什么需要它：规划期格子拾取走"相机射线 → y=0 平面"，指着建筑模型顶部时射线会落到
## 模型**背后**的格子上，悬停说明就会闪到错误的格。先问一遍建筑投影，指向模型 = 指向它脚下的格。
func tile_under_screen(cam: Camera3D, pos: Vector2) -> int:
	if cam == null:
		return 0
	for k in _built.keys():
		var holder: Node3D = _built[k]
		if not is_instance_valid(holder):
			continue
		var r := _project_aabb(cam, holder, _built_box.get(k, AABB()))
		if r.size.x > 0.0 and r.grow(6.0).has_point(pos):
			return int(String(k).split(":")[1])
	return 0


## 某格建筑的屏幕包围盒（自检/截图钩子；没有建筑返回空 Rect2）。
func screen_rect_of_tile(cam: Camera3D, tile: int) -> Rect2:
	if cam == null:
		return Rect2()
	for side in ["player", "enemy"]:
		var key := "%s:%d" % [side, tile]
		if not _built.has(key):
			continue
		var holder: Node3D = _built[key]
		if not is_instance_valid(holder):
			continue
		return _project_aabb(cam, holder, _built_box.get(key, AABB()))
	return Rect2()


func _project_aabb(cam: Camera3D, holder: Node3D, box: AABB) -> Rect2:
	if box.size.x <= 0.0 and box.size.y <= 0.0 and box.size.z <= 0.0:
		return Rect2()
	var first := true
	var out := Rect2()
	var xf := holder.global_transform
	for i in 8:
		var corner := box.position + Vector3(
			box.size.x * float(i & 1),
			box.size.y * float((i >> 1) & 1),
			box.size.z * float((i >> 2) & 1))
		var wp := xf * corner
		if cam.is_position_behind(wp):
			return Rect2()
		var sp := cam.unproject_position(wp)
		if first:
			out = Rect2(sp, Vector2.ZERO)
			first = false
		else:
			out = out.expand(sp)
	return out


## 递归合并所有 MeshInstance3D 的 AABB（换算到 root 的局部空间）
func _bounds_of(root: Node3D) -> AABB:
	var out := AABB()
	var first := true
	var inv := root.global_transform.affine_inverse()
	for mi in _mesh_instances(root):
		var aabb: AABB = mi.get_aabb()
		var xf: Transform3D = inv * mi.global_transform
		var g := _xf_aabb(aabb, xf)
		if first:
			out = g
			first = false
		else:
			out = out.merge(g)
	if first:
		return AABB(Vector3(-2.0, 0.0, -2.0), Vector3(4.0, 4.0, 4.0))
	return out


## Godot 4 的 AABB 没有 transform()：换 8 个角点再重建包围盒。
func _xf_aabb(aabb: AABB, xf: Transform3D) -> AABB:
	var out := AABB(xf * aabb.position, Vector3.ZERO)
	for i in 8:
		var p := aabb.position + Vector3(
			aabb.size.x * float(i & 1),
			aabb.size.y * float((i >> 1) & 1),
			aabb.size.z * float((i >> 2) & 1))
		out = out.expand(xf * p)
	return out


func _mesh_instances(n: Node) -> Array:
	var out: Array = []
	if n is MeshInstance3D:
		out.append(n)
	for c in n.get_children():
		out.append_array(_mesh_instances(c))
	return out


# ===========================================================================
# 建筑事件（Phase 3 契约）：placed / upgraded
# ===========================================================================
#
# 事件由 BoardSession 产出（`BoardEvent`），经 ModelBridge.CampaignBoardEvents 送到这里。
# 每条：{kind, tile, col, row, id, star, planning}。
# 现在这里只做**最轻的那一下**（落子 = 从 2.2 米落下 + 压扁回弹；升星 = 放大回弹），
# 周末要接"天降落子 / 升星金光"就把 _fx_placed / _fx_upgraded 换掉，**不要动事件契约**。
var _board_events: Array = []
var _board_event_counts := {}


func push_board_events(events: Array) -> void:
	for e in events:
		if not (e is Dictionary):
			continue
		var ev: Dictionary = e
		_board_events.append(ev)
		var kind := String(ev.get("kind", ""))
		_board_event_counts[kind] = int(_board_event_counts.get(kind, 0)) + 1
		if kind == "placed":
			_fx_placed(ev)
		elif kind == "upgraded":
			_fx_upgraded(ev)


## 探针：自检/截图读这一行（事件真的到过表现层多少次）
func board_event_report() -> String:
	return "placed=%d upgraded=%d" % [
		int(_board_event_counts.get("placed", 0)), int(_board_event_counts.get("upgraded", 0))]


func _fx_placed(ev: Dictionary) -> void:
	var holder: Node3D = _built.get("player:%d" % int(ev.get("tile", 0)), null)
	if holder == null or not is_instance_valid(holder):
		return
	var y0 := holder.position.y
	var base := holder.scale
	holder.position.y = y0 + 2.2
	holder.scale = Vector3(base.x * 1.08, base.y * 0.9, base.z * 1.08)
	var t := create_tween().set_parallel(true)
	t.set_trans(Tween.TRANS_QUAD)
	t.tween_property(holder, "position:y", y0, Juice.av().pop_sec).set_ease(Tween.EASE_IN)
	t.tween_property(holder, "scale", base, Juice.av().pop_sec).set_ease(Tween.EASE_OUT)


func _fx_upgraded(ev: Dictionary) -> void:
	var key := "player:%d" % int(ev.get("tile", 0))
	var holder: Node3D = _built.get(key, null)
	if holder == null or not is_instance_valid(holder):
		return
	var base := holder.scale
	holder.scale = base * float(Juice.av().pop_scale)
	var t := create_tween()
	t.set_trans(Tween.TRANS_BACK).set_ease(Tween.EASE_OUT)
	t.tween_property(holder, "scale", base, Juice.av().pop_sec)
	# BATON_B：升星瞬间换徽章 + 2.5s 非阻塞白闪（玩家可以立刻继续打牌）。
	_add_badge(key, holder, int(ev.get("star", 1)), _tile(int(ev.get("tile", 0))))
	StarFlash.spawn(holder, holder, 0.0)


## 自检用：当前重建出来的建筑实例数（口径 = 真的有人站在场上）
func instance_count() -> int:
	var n := 0
	for k in _built.keys():
		if is_instance_valid(_built[k]):
			n += 1
	return n
