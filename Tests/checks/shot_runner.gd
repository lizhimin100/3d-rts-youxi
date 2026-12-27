extends Node
## 职责：run-game --shot 的执行器（离屏/窗口外开一个画面、截图、必要时真点一次按钮）
## 属于：Tests/checks
## 用法：godot --path . --resolution 1600x900 res://Tests/checks/shot_runner.tscn -- \
##          --screen=hud --shot-out=out.png --offscreen
## 纪律：
##   · 截图只证明画出来了，不证明点得动 —— 配了 click 就必须用真实输入事件点，并用 expect 验状态；
##   · 点不动 / 找不到 / 状态没变 → 打印 SHOT FAIL 并退出码 1。

const JsonFile := preload("res://Engine/util/json_file.gd")
const Screenshot := preload("res://Engine/debug/screenshot.gd")
const SCREENS := "res://Content/data/screens.json"

var _screen := "main"
var _out := ""
var _scene: Node = null
## 拖拽中已经截过图了吗（拖拽态才是验收目标时，最后不再重复覆盖）
var _captured := false


func _ready() -> void:
	call_deferred("_run")


func _arg(prefix: String) -> String:
	for a in OS.get_cmdline_user_args():
		if a.begins_with(prefix + "="):
			return a.substr(prefix.length() + 1)
	return ""


func _fail(reason: String) -> void:
	print("SHOT FAIL %s" % reason)
	get_tree().quit(1)


func _run() -> void:
	_screen = _arg("--screen")
	if _screen.is_empty():
		_screen = "main"
	_out = _arg("--shot-out")
	if _out.is_empty():
		_fail("缺 --shot-out")
		return
	var data := JsonFile.read_dict(SCREENS, {})
	var recipes: Dictionary = data.get("screens", {})
	if not recipes.has(_screen):
		_fail("没有这个画面：%s（现有：%s）" % [_screen, ", ".join(recipes.keys())])
		return
	var recipe: Dictionary = recipes[_screen]
	# 复用带断言的真实建营、打牌步骤，避免复制坐标与数值。
	if recipe.has("steps_from"):
		var source: Dictionary = recipes.get(recipe.steps_from, {})
		if not source.has("steps") or source.steps.is_empty():
			_fail("找不到前置操作 " + str(recipe.steps_from))
			return
		recipe.steps = source.steps
	# --- 可选：把客户区钉成精确像素（1920x1080 会被任务栏裁成 1061，验收要的是原尺寸）---
	var size_arg := _arg("--shot-size")
	if not size_arg.is_empty():
		var parts := size_arg.split("x")
		if parts.size() == 2:
			var want := Vector2i(int(parts[0]), int(parts[1]))
			get_window().size = want
			await get_tree().process_frame
			await get_tree().process_frame
			print("[shot] 客户区 %s（请求 %s）" % [str(get_window().size), size_arg])
	var scene_path := String(recipe.get("scene", "res://Screens/scenes/主场景.tscn"))
	var packed: PackedScene = load(scene_path)
	if packed == null:
		_fail("场景加载失败：" + scene_path)
		return
	_scene = packed.instantiate()
	# BATON_12：截图可指定关卡（第一层 5 场遭遇战）。必须在 add_child/_ready 之前注入，
	# 否则 session 已经按默认关建好，换关只能重开。
	if recipe.has("level") and _scene.has_method("set_requested_level"):
		_scene.call("set_requested_level", String(recipe["level"]))
	add_child(_scene)
	await get_tree().create_timer(float(recipe.get("delay", 8.0))).timeout
	await get_tree().process_frame

	# --- CAMP_REFORGE_06B：最早的环境搭建（早于任何点击 / 拖拽 / 悬停 / 地图操作）---
	# 旧夹具迁移专用：用正式蓝图命令（首轮 0 费）搭出历史过渡营地；每一项同样必须带 expect_state。
	if recipe.has("setup_calls"):
		if not await _run_calls(recipe["setup_calls"] as Array):
			return

	# --- 可选：拍"干净 3D 实景"（主题陈列室背景用）---
	# hide_ui：收掉所有 CanvasLayer（HUD/气泡/光标），只留 3D；hide_nodes：按名字再收几个 3D 层。
	if bool(recipe.get("hide_ui", false)):
		var hid := 0
		for c in _scene.get_children():
			if c is CanvasLayer:
				(c as CanvasLayer).visible = false
				hid += 1
		print("[shot] hide_ui 收起 %d 个 CanvasLayer" % hid)
	for n in (recipe.get("hide_nodes", []) as Array):
		var hn := _find(_scene, String(n))
		if hn is Node3D:
			(hn as Node3D).visible = false
		elif hn is CanvasItem:
			(hn as CanvasItem).visible = false
		else:
			_fail("hide_nodes 找不到可隐藏的节点：" + String(n))
			return
	if recipe.has("hide_ui") or recipe.has("hide_nodes"):
		await get_tree().create_timer(0.3).timeout
		await get_tree().process_frame

	if recipe.has("select_unit"):
		var unit_id := String(recipe["select_unit"])
		if not _select_unit(unit_id):
			_fail("没有可选的 %s（关卡还没就绪？）" % unit_id)
			return
		await get_tree().create_timer(0.3).timeout

	# --- 可选：把鼠标悬停在某个控件上（验收 tooltip：气泡层在规划阶段必须还能弹） ---
	if recipe.has("hover_control"):
		var hname := String(recipe["hover_control"])
		var hn := _find(_scene, hname)
		if hn == null or not (hn is Control):
			_fail("找不到要悬停的控件：" + hname)
			return
		var hc := hn as Control
		var hc_pos := hc.get_global_rect().get_center()
		var hm := InputEventMouseMotion.new()
		hm.position = hc_pos
		hm.global_position = hc_pos
		get_viewport().push_input(hm, true)
		await get_tree().create_timer(float(recipe.get("hover_wait", 1.0))).timeout
		# 只有悬停、没有点击的配方也要验 expect（否则 tooltip 这类"悬停才出现"的断言是假的）
		if not recipe.has("click") and recipe.has("expect"):
			var en := String(recipe["expect"])
			var ec := _find(_scene, en)
			if ec == null or not (ec is Control) or not (ec as Control).is_visible_in_tree():
				_fail("悬停 %s 但 %s 没出现" % [hname, en])
				return
			print("[shot] 交互通过：悬停 %s → %s 出现" % [hname, en])

	if recipe.has("click"):
		var click_name := String(recipe["click"])
		var node := _find(_scene, click_name)
		if node == null:
			_fail("找不到要点的控件：" + click_name)
			return
		if not (node is Control):
			_fail("节点不是 Control：" + click_name)
			return
		var ctrl := node as Control
		if not ctrl.is_visible_in_tree():
			_fail("控件不可见：" + click_name)
			return
		var center := ctrl.get_global_rect().get_center()
		var vp := get_viewport()
		var motion := InputEventMouseMotion.new()
		motion.position = center
		motion.global_position = center
		vp.push_input(motion, true)
		var down := InputEventMouseButton.new()
		down.button_index = MOUSE_BUTTON_LEFT
		down.pressed = true
		down.position = center
		down.global_position = center
		vp.push_input(down, true)
		await get_tree().process_frame
		var up: InputEventMouseButton = down.duplicate()
		up.pressed = false
		vp.push_input(up, true)
		await get_tree().create_timer(0.35).timeout
		var expect_name := String(recipe.get("expect", ""))
		if expect_name.is_empty():
			if not recipe.has("expect_scene_state"):
				_fail("画面配了 click 却没有 expect（点完拿什么判定？）")
				return
		else:
			var expect := _find(_scene, expect_name)
			if expect == null or not (expect is Control) or not (expect as Control).is_visible_in_tree():
				_fail("点了 %s 但 %s 没出现（点不动 / 事件没进去）" % [click_name, expect_name])
				return
			print("[shot] 交互通过：点击 %s → %s 出现" % [click_name, expect_name])

	# --- 可选：一次点多个控件（主题陈列室这类"多按钮各点一下"的验收）---
	# 每项：{click, expect?, expect_state?[属性, 子串], wait?}
	# 纪律：每一项都要有自己的断言（expect 或 expect_state），不许"只点不验"。
	if recipe.has("clicks"):
		if not await _run_clicks(recipe["clicks"] as Array):
			return

	# --- 可选：摆一个固定机位（证明"地块有厚度"这类需要低机位的验收） ---
	# defer_camera=true 时推迟到"拖完牌 / 点完开战"之后再摆 —— 否则 focus_battle 取景时
	# 场上还没有人，wide 机位还会把兵营格的屏幕坐标推到画外（to_tile 会指不到）。
	if recipe.has("shot_camera") and not bool(recipe.get("defer_camera", false)):
		if not await _apply_camera(recipe["shot_camera"] as Dictionary):
			return

	# --- 可选：**单击**一张手牌进入选定态，再把指针移到某格（不按键）---
	# 验收"单击吸附 + 贝塞尔瞄准"：第一次点击只选中，箭头/高亮跟随指针。
	#   click_card=节点名, click_card_wait=0.22, click_card_then_tile=8, click_card_move_wait=0.25
	if recipe.has("click_card"):
		var cname := String(recipe["click_card"])
		if not await _click_card_select(cname, int(recipe.get("click_card_then_tile", 0)),
				float(recipe.get("click_card_wait", 0.22)),
				float(recipe.get("click_card_move_wait", 0.25))):
			return

	# --- 可选：只把鼠标移到地图上（不点）—— 验收"部署预览跟着鼠标画" ---
	if recipe.has("hover_map"):
		var hf: Array = recipe["hover_map"]
		var vp3 := get_viewport()
		var vs3: Vector2 = vp3.get_visible_rect().size
		var hp3 := Vector2(vs3.x * float(hf[0]), vs3.y * float(hf[1]))
		var m3 := InputEventMouseMotion.new()
		m3.position = hp3
		m3.global_position = hp3
		vp3.push_input(m3, true)
		await get_tree().create_timer(0.25).timeout
		print("[shot] 地图悬停 (%.0f, %.0f)" % [hp3.x, hp3.y])

	# --- 可选：在地图上再点一次（验收"二段式部署"这类交互的第二步） ---
	# 真点"下一个顺次填充格"：坐标由场景按 next_fill_tile 算出来，点仍然是真输入事件。
	if recipe.has("map_click_fill") and _scene != null and _scene.has_method("screen_pos_of_next_fill"):
		var fp: Vector2 = _scene.call("screen_pos_of_next_fill")
		if fp.x < 0.0:
			_fail("map_click_fill：场景没有可落子的 next-fill 格")
			return
		print("[shot] map_click_fill at %s" % str(fp))
		var vp1 := get_viewport()
		var m1 := InputEventMouseMotion.new()
		m1.position = fp
		m1.global_position = fp
		vp1.push_input(m1, true)
		await get_tree().process_frame
		var d1 := InputEventMouseButton.new()
		d1.button_index = MOUSE_BUTTON_LEFT
		d1.pressed = true
		d1.position = fp
		d1.global_position = fp
		vp1.push_input(d1, true)
		await get_tree().process_frame
		var u1: InputEventMouseButton = d1.duplicate()
		u1.pressed = false
		vp1.push_input(u1, true)
		await get_tree().create_timer(float(recipe.get("fill_wait", 0.6))).timeout

	# 真点某一格（截图/自检用）：点仍然是真输入事件，落点由场景按格子坐标算。
	if recipe.has("map_click_tile") and _scene != null and _scene.has_method("screen_pos_of_tile"):
		var tp: Vector2 = _scene.call("screen_pos_of_tile", int(recipe["map_click_tile"]))
		if tp.x < 0.0:
			_fail("map_click_tile：找不到格子 %s" % str(recipe["map_click_tile"]))
			return
		print("[shot] map_click_tile at %s" % str(tp))
		var vpt := get_viewport()
		var mt := InputEventMouseMotion.new()
		mt.position = tp
		mt.global_position = tp
		vpt.push_input(mt, true)
		await get_tree().process_frame
		var dt2 := InputEventMouseButton.new()
		dt2.button_index = MOUSE_BUTTON_LEFT
		dt2.pressed = true
		dt2.position = tp
		dt2.global_position = tp
		vpt.push_input(dt2, true)
		await get_tree().process_frame
		var ut := dt2.duplicate() as InputEventMouseButton
		ut.pressed = false
		vpt.push_input(ut, true)
		await get_tree().create_timer(float(recipe.get("tile_wait", 0.5))).timeout

	if recipe.has("map_click"):
		var frac: Array = recipe["map_click"]
		var vp2 := get_viewport()
		var vs: Vector2 = vp2.get_visible_rect().size
		var pos := Vector2(vs.x * float(frac[0]), vs.y * float(frac[1]))
		var m2 := InputEventMouseMotion.new()
		m2.position = pos
		m2.global_position = pos
		vp2.push_input(m2, true)
		await get_tree().process_frame
		var d2 := InputEventMouseButton.new()
		d2.button_index = MOUSE_BUTTON_LEFT
		d2.pressed = true
		d2.position = pos
		d2.global_position = pos
		vp2.push_input(d2, true)
		await get_tree().process_frame
		var u2: InputEventMouseButton = d2.duplicate()
		u2.pressed = false
		vp2.push_input(u2, true)
		await get_tree().create_timer(0.35).timeout
		print("[shot] 地图点击 (%.0f, %.0f)" % [pos.x, pos.y])


	# --- 可选：小队战场放一支敌方演示队（验证右键集火能点到敌人） ---
	if recipe.has("squad_spawn_enemy"):
		if not _scene.has_method("spawn_enemy_demo"):
			_fail("scene has no spawn_enemy_demo")
			return
		_scene.call("spawn_enemy_demo")
		await get_tree().process_frame
		print("[shot] squad enemy spawned")

	# --- 可选：真实左键拖框（框选整队） ---
	if recipe.has("map_drag"):
		var da: Array = recipe["map_drag"]
		if da.size() < 4:
			_fail("map_drag needs [x0,y0,x1,y1]")
			return
		var vpd := get_viewport()
		var vsd: Vector2 = vpd.get_visible_rect().size
		var p0 := Vector2(vsd.x * float(da[0]), vsd.y * float(da[1]))
		var p1 := Vector2(vsd.x * float(da[2]), vsd.y * float(da[3]))
		var mv0 := InputEventMouseMotion.new()
		mv0.position = p0
		mv0.global_position = p0
		vpd.push_input(mv0, true)
		var dn := InputEventMouseButton.new()
		dn.button_index = MOUSE_BUTTON_LEFT
		dn.pressed = true
		dn.position = p0
		dn.global_position = p0
		vpd.push_input(dn, true)
		await get_tree().process_frame
		var mv1 := InputEventMouseMotion.new()
		mv1.position = p1
		mv1.global_position = p1
		vpd.push_input(mv1, true)
		await get_tree().process_frame
		var up := InputEventMouseButton.new()
		up.button_index = MOUSE_BUTTON_LEFT
		up.pressed = false
		up.position = p1
		up.global_position = p1
		vpd.push_input(up, true)
		await get_tree().create_timer(0.35).timeout
		print("[shot] map drag")

	# --- 可选：真实按键（倍速 1/2 / 全选 SPACE；H/S/A 旧微操已随 2026-11-21 收敛下线） ---
	if recipe.has("press_key"):
		var kn := String(recipe["press_key"]).to_upper()
		var code := KEY_NONE
		match kn:
			"H": code = KEY_H
			"S": code = KEY_S
			"A": code = KEY_A
			"1": code = KEY_1
			"2": code = KEY_2
			"SPACE": code = KEY_SPACE
		if code == KEY_NONE:
			_fail("unsupported key: " + kn)
			return
		var kd := InputEventKey.new()
		kd.keycode = code
		kd.physical_keycode = code
		kd.pressed = true
		get_viewport().push_input(kd, true)
		await get_tree().process_frame
		var ku: InputEventKey = kd.duplicate()
		ku.pressed = false
		get_viewport().push_input(ku, true)
		await get_tree().create_timer(0.2).timeout
		print("[shot] key " + kn)

	# --- 可选：右键点"敌方小队"（真实输入事件；焦点集火） ---
	if recipe.has("map_right_click_enemy"):
		if not _scene.has_method("screen_pos_of_enemy"):
			_fail("scene has no screen_pos_of_enemy")
			return
		var ep: Vector2 = _scene.call("screen_pos_of_enemy")
		if ep.x < 0.0:
			_fail("no enemy squad to right-click")
			return
		var vpe := get_viewport()
		var me := InputEventMouseMotion.new()
		me.position = ep
		me.global_position = ep
		vpe.push_input(me, true)
		await get_tree().process_frame
		var de := InputEventMouseButton.new()
		de.button_index = MOUSE_BUTTON_RIGHT
		de.pressed = true
		de.position = ep
		de.global_position = ep
		vpe.push_input(de, true)
		await get_tree().process_frame
		var ue: InputEventMouseButton = de.duplicate()
		ue.pressed = false
		vpe.push_input(ue, true)
		await get_tree().create_timer(0.35).timeout
		print("[shot] map right click enemy")

	# --- 可选：小队战场全选（真实交互链：先全选，再右键地图下令） ---
	if recipe.has("squad_select_all"):
		if not _scene.has_method("select_all_squads"):
			_fail("scene has no select_all_squads")
			return
		_scene.call("select_all_squads")
		await get_tree().process_frame
		print("[shot] squad select all")

	# --- 可选：在地图上右键一次（小队移动/集火；真实输入事件） ---
	if recipe.has("map_right_click"):
		var rf: Array = recipe["map_right_click"]
		var vpr := get_viewport()
		var vsr: Vector2 = vpr.get_visible_rect().size
		var rpos := Vector2(vsr.x * float(rf[0]), vsr.y * float(rf[1]))
		var rm := InputEventMouseMotion.new()
		rm.position = rpos
		rm.global_position = rpos
		vpr.push_input(rm, true)
		await get_tree().process_frame
		var rd := InputEventMouseButton.new()
		rd.button_index = MOUSE_BUTTON_RIGHT
		rd.pressed = true
		rd.position = rpos
		rd.global_position = rpos
		vpr.push_input(rd, true)
		await get_tree().process_frame
		var ru: InputEventMouseButton = rd.duplicate()
		ru.pressed = false
		vpr.push_input(ru, true)
		await get_tree().create_timer(0.35).timeout
		print("[shot] map right click (%.0f, %.0f)" % [rpos.x, rpos.y])

	# --- 可选：重播一次抽牌飞行（截图要抓"牌正在飞"的那一帧） ---
	if recipe.has("draw_fly"):
		if not _scene.has_method("preview_draw_flight"):
			_fail("场景没有 preview_draw_flight，抓不到抽牌飞行")
			return
		_scene.call("preview_draw_flight", int(recipe.get("draw_fly_count", 0)))
		await get_tree().create_timer(float(recipe.get("draw_fly_wait", 0.14))).timeout
		print("[shot] draw_fly 重播")

	# --- 可选：重播一次"三合一返牌金光"（从棋盘投影点飞进手牌槽）---
	if recipe.has("merge_fly"):
		if not _scene.has_method("preview_merge_grant"):
			_fail("场景没有 preview_merge_grant，抓不到返牌金光")
			return
		_scene.call("preview_merge_grant")
		await get_tree().create_timer(float(recipe.get("merge_fly_wait", 0.16))).timeout
		print("[shot] merge_fly 重播")

	# --- 可选：拖牌**之前**的调用（先发牌 / 先挂状态，再拖）---
	# 纪律同 calls：调了就要有 expect_state。
	if recipe.has("calls_before"):
		if not await _run_calls(recipe["calls_before"] as Array):
			return

	# --- CAMP_REFORGE_05B：**有序步骤**（先移动农场 → 再征募 → 再移动再征募 这类必须按时间顺序的真实交互）---
	# 每项：{kind?: call/drag/bld_drag/click, ...该项自己的字段}；不写 kind 时按字段推断。
	# 每步内部断言纪律与单独调用完全一致（expect_state / expect_after 不许省略）。
	if recipe.has("steps"):
		for sraw in (recipe["steps"] as Array):
			var sj: Dictionary = sraw
			var sk := String(sj.get("kind", ""))
			if sk.is_empty():
				if sj.has("from_tile"): sk = "bld_drag"
				elif sj.has("slot") or sj.has("blueprint"): sk = "bp_drag"
				elif sj.has("card"): sk = "drag"
				elif sj.has("click"): sk = "click"
				else: sk = "call"
			var sok := false
			if sk == "call":
				sok = await _run_calls([sj])
			elif sk == "drag":
				sok = await _drag_card(sj)
			elif sk == "bld_drag":
				sok = await _drag_building(sj)
			elif sk == "bp_drag":
				sok = await _drag_blueprint(sj)
			elif sk == "click":
				sok = await _run_clicks([sj])
			else:
				_fail("steps 未知 kind：" + sk)
				return
			if not sok:
				return

	# --- 可选：真实拖拽一张手牌（双轨出牌的验收核心）---
	# {card, to|to_tile, steps, hold, capture, expect_state, action: release/cancel/return,
	#  expect_after, wait}
	if recipe.has("drag"):
		var drags: Variant = recipe["drag"]
		var list: Array = drags if drags is Array else [drags]
		for job in list:
			if not await _drag_card(job as Dictionary):
				return

	# --- CAMP_REFORGE_06B：真实拖动一张常驻建筑蓝图（从蓝图栏槽位 → 棋盘格 / 界面外 / 右键取消）---
	if recipe.has("bp_drag"):
		var bpdrags: Variant = recipe["bp_drag"]
		var bplist: Array = bpdrags if bpdrags is Array else [bpdrags]
		for job in bplist:
			if not await _drag_blueprint(job as Dictionary):
				return

	# --- CAMP_REFORGE_04：建筑拖动**之前**的调用（例如先把两座同名建筑都设成 2★）---
	if recipe.has("calls_before_bld"):
		if not await _run_calls(recipe["calls_before_bld"] as Array):
			return

	# --- CAMP_REFORGE_04：真实拖动**建筑**（移动 / 交换 / 合并的高亮静帧与取消）---
	if recipe.has("bld_drag"):
		var bdrags: Variant = recipe["bld_drag"]
		var blist: Array = bdrags if bdrags is Array else [bdrags]
		for job in blist:
			if not await _drag_building(job as Dictionary):
				return

	# --- 可选：调场景上的方法（截图/自检钩子，例如把一轮战斗快进到结算）---
	# 每项：{call, args?, wait?, expect_state?}；纪律同 clicks —— 调了就要有断言。
	# 被调的方法自己负责"只加速、不绕规则"（见 战役战场.debug_finish_battle 的注释）。
	if recipe.has("calls"):
		if not await _run_calls(recipe["calls"] as Array):
			return

	# --- 可选：拖拽之后再点按钮（先"打牌"后"开战"的顺序不能反）---
	if recipe.has("clicks_after"):
		if not await _run_clicks(recipe["clicks_after"] as Array):
			return

	# --- 可选：**点完按钮之后**再调场景方法 ---
	# 为什么需要它：有些钩子必须发生在"开战之后"（往战斗里立塔、把镜头对准塔群），
	# 而 `calls` 固定跑在 `clicks_after` 之前。这里补一个后置位，纪律与 `calls` 完全一致。
	if recipe.has("calls_after_clicks"):
		if not await _run_calls(recipe["calls_after_clicks"] as Array):
			return

	# --- 可选：注入头顶接口测试数据（红剑/蓝盾 + 示例天赋），只在截图验收里用 ---
	if bool(recipe.get("unit_iface", false)):
		if not _scene.has_method("preview_unit_interface"):
			_fail("场景没有 preview_unit_interface，无法验证天赋栏/状态简标")
			return
		if not bool(_scene.call("preview_unit_interface")):
			_fail("preview_unit_interface 返回 false（没有可挂状态的我方单位？）")
			return
		await get_tree().create_timer(0.2).timeout
		print("[shot] unit_iface 注入完成")

	# --- 可选：交互全部完成后再收起 HUD（ENV_ART_REFORGE_01：拖牌要 HUD，验收图要纯 3D）---
	# 与 `hide_ui` 的区别：`hide_ui` 在步骤之前收（会把蓝图栏/手牌一起藏掉，拖不了牌）；
	# `hide_ui_late` 在所有 steps / drag / clicks_after 之后、摆机位之前才收 CanvasLayer。
	if bool(recipe.get("hide_ui_late", false)) and not bool(recipe.get("hide_ui", false)):
		var hid_late := 0
		for c2 in _scene.get_children():
			if c2 is CanvasLayer:
				(c2 as CanvasLayer).visible = false
				hid_late += 1
		print("[shot] hide_ui_late 收起 %d 个 CanvasLayer" % hid_late)
		await get_tree().create_timer(0.2).timeout

	if recipe.has("shot_camera") and bool(recipe.get("defer_camera", false)):
		if not await _apply_camera(recipe["shot_camera"] as Dictionary):
			return

	# --- 可选：连环悬停（BATON_7）---
	# 每项：{control|tile|unit|at, expect?, expect_state?, wait?}
	# 真发 MouseMotion 到目标中心；悬停也必须配断言（遮挡 / 宽限关闭都要打红）。
	if recipe.has("hovers"):
		if not await _run_hovers(recipe["hovers"] as Array):
			return

	# 点一名我方单兵必须排在"拖牌出兵"之后 —— 否则场上还没有人，点不到。
	# 真点我方第一名单兵（用于验"选中只弹只读信息"）。
	if recipe.has("map_click_unit") and _scene != null and _scene.has_method("screen_pos_of_friend_unit"):
		var up: Vector2 = _scene.call("screen_pos_of_friend_unit")
		if up.x < 0.0:
			_fail("map_click_unit：场上没有我方单位")
			return
		print("[shot] map_click_unit at %s" % str(up))
		var vpu := get_viewport()
		var mu := InputEventMouseMotion.new()
		mu.position = up
		mu.global_position = up
		vpu.push_input(mu, true)
		await get_tree().process_frame
		var du := InputEventMouseButton.new()
		du.button_index = MOUSE_BUTTON_LEFT
		du.pressed = true
		du.position = up
		du.global_position = up
		vpu.push_input(du, true)
		await get_tree().process_frame
		var uu := du.duplicate() as InputEventMouseButton
		uu.pressed = false
		vpu.push_input(uu, true)
		await get_tree().create_timer(0.5).timeout


	# --- 动画探针：场景暴露 anim_report 就打印（--shot 的读数，不参与判定） ---
	if _scene.get("anim_report") != null:
		print("[shot] anim_report=%s" % str(_scene.get("anim_report")))

	# --- 可选：读取场景属性做状态断言（例如 last_order 必须包含某个词） ---
	if recipe.has("expect_scene_state"):
		# 走同一个 _assert_state：子串 / ">=N" 数值下限两套语义只有一份实现
		if not _assert_state(recipe["expect_scene_state"] as Array):
			return

	# --- 可选：点规划阶段的兵牌（真实输入事件；2026-11-15 玩家要求"点兵牌有反应"） ---
	if recipe.has("token_click"):
		var tid := String(recipe["token_click"])
		var hud_n := _find(_scene, "界面")
		if hud_n == null:
			_fail("找不到界面，无法点兵牌")
			return
		var pmap: Variant = hud_n.get("_planning_map")
		if pmap == null:
			_fail("规划地图层没建好")
			return
		var tr: Rect2 = pmap.call("token_rect_of_id", tid, true)
		if tr.size.x <= 1.0:
			_fail("找不到可点的兵牌：" + tid)
			return
		var tp: Vector2 = tr.get_center()
		var mm := InputEventMouseMotion.new()
		mm.position = tp
		mm.global_position = tp
		get_viewport().push_input(mm, true)
		await get_tree().process_frame
		var dm := InputEventMouseButton.new()
		dm.button_index = MOUSE_BUTTON_LEFT
		dm.pressed = true
		dm.position = tp
		dm.global_position = tp
		get_viewport().push_input(dm, true)
		await get_tree().process_frame
		var um: InputEventMouseButton = dm.duplicate()
		um.pressed = false
		get_viewport().push_input(um, true)
		await get_tree().create_timer(float(recipe.get("wait_after", 0.35))).timeout
		var want := String(recipe.get("expect", ""))
		if want.is_empty():
			_fail("token_click 必须配 expect（点了兵牌要验面板出现）")
			return
		var want_n := _find(_scene, want)
		if want_n == null or not (want_n is Control) or not (want_n as Control).is_visible_in_tree():
			_fail("点了兵牌 %s 但 %s 没出现" % [tid, want])
			return
		print("[shot] 交互通过：点击兵牌 %s → %s 出现" % [tid, want])
	# --- 可选：点了以后必须真的产生计划命令（部署/移动这类"点地图"的验收） ---
	if recipe.has("expect_planned"):
		var want_n := int(recipe["expect_planned"])
		var cmd: Variant = null
		for c in _scene.get_children():
			if String(c.name) == "指令系统":
				cmd = c
				break
		if cmd == null or not cmd.has_method("planned_count"):
			_fail("找不到指令系统，无法验证计划条数")
			return
		var got_n := int(cmd.call("planned_count"))
		if got_n < want_n:
			_fail("点了地图但计划条数没涨（期望 ≥%d，实际 %d）" % [want_n, got_n])
			return
		print("[shot] 交互通过：计划条数 = %d" % got_n)

	# --- 可选：在空白处真点一下（收掉悬停/点击弹出的情报卡或格子详情）---
	if recipe.has("map_click_empty"):
		var me: Array = recipe["map_click_empty"]
		var mvs: Vector2 = get_viewport().get_visible_rect().size
		var mp := Vector2(mvs.x * float(me[0]), mvs.y * float(me[1]))
		_push_motion(mp)
		await get_tree().process_frame
		_push_button(mp, MOUSE_BUTTON_LEFT, true)
		await get_tree().process_frame
		_push_button(mp, MOUSE_BUTTON_LEFT, false)
		await get_tree().create_timer(0.35).timeout

	# --- 可选：把指针停到指定屏幕比例处（截图前收掉悬停浮窗/说明）---
	if recipe.has("park_mouse"):
		var fr: Array = recipe["park_mouse"]
		var vs: Vector2 = get_viewport().get_visible_rect().size
		var at := Vector2(vs.x * float(fr[0]), vs.y * float(fr[1]))
		_push_motion(at)
		await get_tree().create_timer(float(recipe.get("park_mouse_wait", 0.8))).timeout

	# --- 可选：所有交互跑完后**额外等一会**（过场/动画类画面：镜头拉近、网格淡出）---
	# 只在配方写了 wait_after 时才生效；不写就等于原来的"立刻截"。
	if recipe.has("wait_after"):
		var extra := maxf(float(recipe["wait_after"]), 0.0)
		await get_tree().create_timer(extra).timeout
		print("[shot] 额外等待 %.2fs" % extra)
		var cam_node := _find(_scene, "镜头")
		if cam_node != null and cam_node.has_method("distance"):
			print("[shot] 镜头 距离=%.1f 焦点=%s 锁定=%s" % [
				float(cam_node.call("distance")),
				str(cam_node.call("focus_point")),
				str(cam_node.call("is_locked"))])

	# --- 可选：收起 Godot 默认 tooltip 弹窗（合成鼠标事件不会触发 OS 级移出，它可能赖着不走）---
	if bool(recipe.get("dismiss_tooltips", false)):
		var hidden_tips := 0
		for w in _all_windows(get_tree().root):
			# Godot 的默认 tooltip 是视口内的 PopupPanel（名字形如 @PopupPanel@98，不含 tooltip 字样）
			if w != get_tree().root and (w as Window).visible \
					and (String((w as Window).name).to_lower().contains("tooltip")
						or (w as Window).get_class() == "PopupPanel"):
				(w as Window).hide()
				hidden_tips += 1
		if hidden_tips > 0:
			print("[shot] dismiss_tooltips 收起 %d 个 tooltip 弹窗" % hidden_tips)
			await get_tree().process_frame

	if not _captured:
		await RenderingServer.frame_post_draw
		var saved := Screenshot.capture(_out, get_viewport())
		if saved.is_empty():
			_fail("截图失败：" + _out)
			return
	var size := FileAccess.get_file_as_bytes(_out).size()
	if size <= 0:
		_fail("截图是空文件：" + _out)
		return
	print("SHOT PASS %s（%s，%d 字节）" % [_out, _screen, size])
	get_tree().quit(0)


## 按名字找节点（先深度优先；找不到再全树兜底）。
func _all_windows(root_node: Node) -> Array:
	var out: Array = []
	var stack: Array[Node] = [root_node]
	while not stack.is_empty():
		var n: Node = stack.pop_back()
		if n is Window:
			out.append(n)
		for c in n.get_children():
			stack.append(c)
	return out


## 连环悬停：control（控件名）/ tile（格子序号）/ unit（第一名我方单兵）/ at（绝对坐标）。
## 每一项都要有 expect（节点可见）或 expect_state（场景探针）—— 只移动不断言等于没验。
func _run_hovers(jobs: Array) -> bool:
	if jobs.is_empty():
		_fail("hovers 是空数组（配了就要悬停）")
		return false
	for job in jobs:
		var jd: Dictionary = job
		var at := Vector2(-1.0, -1.0)
		var what := ""
		if jd.has("control"):
			what = String(jd["control"])
			var n := _find(_scene, what)
			if n == null or not (n is Control):
				_fail("悬停目标控件不存在：" + what)
				return false
			at = (n as Control).get_global_rect().get_center()
			if jd.has("child"):
				var part := n.find_child(str(jd.child), true, false) as Control
				if part == null or not part.is_visible_in_tree():
					_fail("找不到悬停区域 " + str(jd.child))
					return false
				at = part.get_global_rect().get_center()
				if jd.has("keyword"):
					at = n.call("keyword_center", String(jd.keyword))
				elif jd.has("line"):
					var body := part as RichTextLabel
					var line := int(jd.line)
					if body == null or line >= body.get_line_count():
						_fail("找不到目标正文行")
						return false
					at = body.get_global_transform() * Vector2(body.get_theme_font_size("normal_font_size") * 0.75,
							body.get_line_offset(line) + body.get_line_height(line) * 0.5)
				what += "/" + str(jd.child)
		elif jd.has("tile"):
			what = "tile %d" % int(jd["tile"])
			if not _scene.has_method("screen_pos_of_tile"):
				_fail("场景没有 screen_pos_of_tile")
				return false
			at = _scene.call("screen_pos_of_tile", int(jd["tile"]))
		elif jd.has("unit"):
			what = "friend unit"
			if not _scene.has_method("screen_pos_of_friend_unit"):
				_fail("场景没有 screen_pos_of_friend_unit")
				return false
			at = _scene.call("screen_pos_of_friend_unit")
		elif jd.has("at"):
			var arr: Array = jd["at"]
			if arr.size() < 2:
				_fail("hovers 的 at 需要 [x, y]")
				return false
			at = Vector2(float(arr[0]), float(arr[1]))
			what = "at %s" % str(at)
		else:
			_fail("hovers 里有一项没写 control / tile / unit / at")
			return false
		if at.x < 0.0:
			_fail("悬停 %s 找不到屏幕坐标" % what)
			return false
		print("[shot] hover %s at %s" % [what, str(at)])
		_push_motion(at, true)
		await get_tree().create_timer(float(jd.get("wait", 0.45))).timeout
		var expect_name := String(jd.get("expect", ""))
		if not expect_name.is_empty() and not _shown(expect_name):
			_fail("悬停 %s 但 %s 没出现" % [what, expect_name])
			return false
		if not expect_name.is_empty():
			print("[shot] 交互通过：悬停 %s → %s 出现" % [what, expect_name])
		if jd.has("expect_state"):
			if not _assert_state(jd["expect_state"] as Array):
				return false
		if expect_name.is_empty() and not jd.has("expect_state"):
			_fail("悬停 %s 没配断言（expect / expect_state）" % what)
			return false
	return true


## 用**真实鼠标事件**单击一张手牌：motion → down → up（不移动，走 click-to-select 分支）。
## 然后把指针移到目标格（只移动、不按键），让卡牌动画层真的算出箭头与合法高亮。
func _click_card_select(card_name: String, tile: int, wait: float, move_wait: float) -> bool:
	var node := _find(_scene, card_name)
	if node == null or not (node is Control):
		_fail("找不到要单击的卡：%s（手牌里现在是：%s）" % [card_name, _hand_names()])
		return false
	var ctrl := node as Control
	if not ctrl.is_visible_in_tree():
		_fail("卡牌不可见：" + card_name)
		return false
	var center := ctrl.get_global_rect().get_center()
	print("[shot] click_card %s at %s" % [card_name, str(center)])
	_push_motion(center)
	await get_tree().process_frame
	_push_button(center, MOUSE_BUTTON_LEFT, true)
	await get_tree().process_frame
	_push_button(center, MOUSE_BUTTON_LEFT, false)
	await get_tree().create_timer(wait).timeout
	if tile > 0:
		if not _scene.has_method("screen_pos_of_tile"):
			_fail("场景没有 screen_pos_of_tile")
			return false
		var target: Vector2 = _scene.call("screen_pos_of_tile", tile)
		if target.x < 0.0:
			_fail("click_card_then_tile=%d 找不到屏幕位置" % tile)
			return false
		_push_motion(target)
		await get_tree().create_timer(move_wait).timeout
		print("[shot] click_card 指针移到 tile %d @ %s" % [tile, str(target)])
	return true


## 用**真实鼠标事件**拖一张手牌：
##   悬停 → 按下 → 分步移动（让卡牌的 8px 阈值、停靠、瞄准曲线都真的跑起来）
##   → 可选"拖拽中截图 + 断言" → 松手 / 右键取消 / 拖回手牌区松手 → 断言结果。
## `to_tile` 比 `to` 靠谱：格子屏幕坐标由场景按 3D 相机算，分辨率变了也不会指偏。
func _drag_card(job: Dictionary) -> bool:
	var card_name := String(job.get("card", ""))
	var node := _find(_scene, card_name)
	if node == null:
		_fail("找不到要拖的卡：%s（手牌里现在是：%s）" % [card_name, _hand_names()])
		return false
	if not (node is Control):
		_fail("卡牌不是 Control：" + card_name)
		return false
	var ctrl := node as Control
	if not ctrl.is_visible_in_tree():
		_fail("卡牌不可见：" + card_name)
		return false
	var vp := get_viewport()
	var start := ctrl.get_global_rect().get_center()
	var target := Vector2.ZERO
	if job.has("to_tile"):
		if not _scene.has_method("screen_pos_of_tile"):
			_fail("场景没有 screen_pos_of_tile")
			return false
		target = _scene.call("screen_pos_of_tile", int(job["to_tile"]))
		if target.x < 0.0:
			_fail("to_tile=%s 找不到屏幕位置（关卡没就绪 / 相机没建好）" % str(job["to_tile"]))
			return false
	else:
		var fr: Array = job.get("to", [0.5, 0.45])
		var vs: Vector2 = vp.get_visible_rect().size
		target = Vector2(vs.x * float(fr[0]), vs.y * float(fr[1]))
	print("[shot] drag %s %s → %s" % [card_name, str(start), str(target)])
	_push_motion(start)
	await get_tree().process_frame
	_push_button(start, MOUSE_BUTTON_LEFT, true)
	await get_tree().process_frame
	var steps := maxi(int(job.get("steps", 8)), 2)
	for i in range(1, steps + 1):
		_push_motion(start.lerp(target, float(i) / float(steps)))
		await get_tree().process_frame
	await get_tree().create_timer(float(job.get("hold", 0.25))).timeout
	if bool(job.get("capture", false)):
		await RenderingServer.frame_post_draw
		var saved := Screenshot.capture(_out, get_viewport())
		if saved.is_empty():
			_fail("拖拽中截图失败：" + _out)
			return false
		_captured = true
		print("[shot] 拖拽中截图 %s" % saved)
	if job.has("expect_state"):
		if not _assert_state(job["expect_state"] as Array):
			return false
	var action := String(job.get("action", "release"))
	if action == "cancel":
		_push_button(target, MOUSE_BUTTON_RIGHT, true)
		await get_tree().process_frame
		_push_button(target, MOUSE_BUTTON_RIGHT, false)
		await get_tree().process_frame
		_push_button(target, MOUSE_BUTTON_LEFT, false)
		print("[shot] 拖拽右键取消")
	elif action == "return":
		_push_motion(start)
		await get_tree().process_frame
		_push_button(start, MOUSE_BUTTON_LEFT, false)
		print("[shot] 拖回手牌区松手（应回弹）")
	else:
		_push_button(target, MOUSE_BUTTON_LEFT, false)
	await get_tree().create_timer(float(job.get("wait", 0.7))).timeout
	if job.has("expect_after"):
		if not _assert_state(job["expect_after"] as Array):
			return false
	return true


## CAMP_REFORGE_04：用真实鼠标事件拖一座**建筑**（按在 3D 格子上，不是手牌 Control）。
## 动作语义：release = 松手执行；cancel = 右键取消；return = 拖回原格松手（取消）。
func _drag_building(job: Dictionary) -> bool:
	var from_tile := int(job.get("from_tile", 0))
	var to_tile := int(job.get("to_tile", 0))
	if not _scene.has_method("screen_pos_of_tile"):
		_fail("场景没有 screen_pos_of_tile（建筑拖动无法定位）")
		return false
	var start: Vector2 = _scene.call("screen_pos_of_tile", from_tile)
	var target: Vector2 = _scene.call("screen_pos_of_tile", to_tile)
	if start.x < 0.0 or target.x < 0.0:
		_fail("bld_drag：格子 %d→%d 找不到屏幕位置（start=%s target=%s）" % [
			from_tile, to_tile, str(start), str(target)])
		return false
	print("[shot] bld_drag %d → %d (%s → %s)" % [from_tile, to_tile, str(start), str(target)])
	_push_motion(start)
	await get_tree().process_frame
	_push_button(start, MOUSE_BUTTON_LEFT, true)
	await get_tree().process_frame
	var steps := maxi(int(job.get("steps", 8)), 2)
	for i in range(1, steps + 1):
		_push_motion(start.lerp(target, float(i) / float(steps)))
		await get_tree().process_frame
	await get_tree().create_timer(float(job.get("hold", 0.28))).timeout
	if bool(job.get("capture", false)):
		await RenderingServer.frame_post_draw
		var saved := Screenshot.capture(_out, get_viewport())
		if saved.is_empty():
			_fail("建筑拖动中截图失败：" + _out)
			return false
		_captured = true
		print("[shot] 建筑拖动中截图 %s" % saved)
	if job.has("expect_state"):
		if not _assert_state(job["expect_state"] as Array):
			return false
	var action := String(job.get("action", "release"))
	if action == "cancel":
		_push_button(target, MOUSE_BUTTON_RIGHT, true)
		await get_tree().process_frame
		_push_button(target, MOUSE_BUTTON_RIGHT, false)
		await get_tree().process_frame
		_push_button(target, MOUSE_BUTTON_LEFT, false)
		print("[shot] 建筑拖动右键取消")
	elif action == "return":
		_push_motion(start)
		await get_tree().process_frame
		_push_button(start, MOUSE_BUTTON_LEFT, false)
		print("[shot] 建筑拖回原格松手（取消）")
	else:
		_push_button(target, MOUSE_BUTTON_LEFT, false)
	await get_tree().create_timer(float(job.get("wait", 0.7))).timeout
	if job.has("expect_after"):
		if not _assert_state(job["expect_after"] as Array):
			return false
	return true


## CAMP_REFORGE_06B：用真实鼠标事件拖一张**常驻蓝图**（从蓝图栏槽位按下 → 分步移动到目标 → 松手 / 右键取消 / 拖回 / 拖到界面外）。
## 注意：必须走真实 HUD 槽位 Control + push_input（不许拿 debug_apply_transition_camp 冒充拖放）。
## 字段：{slot | blueprint, to_tile? | to?, steps, hold, capture, action: release/cancel/return/outside,
##        expect_state, expect_after, wait}
func _drag_blueprint(job: Dictionary) -> bool:
	var slot_idx := int(job.get("slot", -1))
	var bp_id := String(job.get("blueprint", ""))
	if slot_idx < 0 and not bp_id.is_empty():
		slot_idx = _bp_slot_index_of(bp_id)
	if slot_idx < 0 or slot_idx > 4:
		_fail("bp_drag：找不到蓝图槽位（slot=%d blueprint=%s）" % [slot_idx, bp_id])
		return false
	var node := _find(_scene, "BlueprintSlot%d" % slot_idx)
	if node == null or not (node is Control):
		_fail("bp_drag：蓝图栏槽位节点 BlueprintSlot%d 不存在" % slot_idx)
		return false
	var ctrl := node as Control
	if not ctrl.is_visible_in_tree():
		_fail("bp_drag：蓝图槽位不可见 BlueprintSlot%d" % slot_idx)
		return false
	var start := ctrl.get_global_rect().get_center()
	var action := String(job.get("action", "release"))
	var target := start
	var vs: Vector2 = get_viewport().get_visible_rect().size
	if action == "outside":
		target = Vector2(vs.x * 0.5, vs.y * 0.07)   # 顶栏空白处 → 不在棋盘格上
	elif action == "return":
		target = start                              # 拖出去再拖回槽位松手
	elif job.has("to_tile"):
		if not _scene.has_method("screen_pos_of_tile"):
			_fail("场景没有 screen_pos_of_tile")
			return false
		target = _scene.call("screen_pos_of_tile", int(job["to_tile"]))
		if target.x < 0.0:
			_fail("bp_drag：to_tile=%s 找不到屏幕位置（关卡没就绪 / 相机没建好）" % str(job["to_tile"]))
			return false
	else:
		var fr: Array = job.get("to", [0.5, 0.45])
		target = Vector2(vs.x * float(fr[0]), vs.y * float(fr[1]))
	if not Rect2(Vector2.ZERO, vs).has_point(target):
		_fail("bp_drag：目标坐标 %s 超出 %s 视口（to_tile=%s）" % [
			str(target), str(vs), str(job.get("to_tile", "off"))])
		return false
	print("[shot] bp_drag slot%d(%s) %s → %s action=%s" % [
		slot_idx, _bp_slot_id(slot_idx), str(start), str(target), action])
	_push_motion(start)
	await get_tree().process_frame
	_push_button(start, MOUSE_BUTTON_LEFT, true)
	await get_tree().process_frame
	var steps := maxi(int(job.get("steps", 8)), 2)
	if action == "return":
		var away := Vector2(start.x + 84.0, start.y - 64.0)
		for i in range(1, steps + 1):
			_push_motion(start.lerp(away, float(i) / float(steps)))
			await get_tree().process_frame
		for i in range(1, steps + 1):
			_push_motion(away.lerp(start, float(i) / float(steps)))
			await get_tree().process_frame
	else:
		for i in range(1, steps + 1):
			_push_motion(start.lerp(target, float(i) / float(steps)))
			await get_tree().process_frame
	await get_tree().create_timer(float(job.get("hold", 0.28))).timeout
	if bool(job.get("capture", false)):
		await RenderingServer.frame_post_draw
		var saved := Screenshot.capture(_out, get_viewport())
		if saved.is_empty():
			_fail("蓝图拖动中截图失败：" + _out)
			return false
		_captured = true
		print("[shot] 蓝图拖动中截图 %s" % saved)
	if job.has("expect_state"):
		if not _assert_state(job["expect_state"] as Array):
			return false
	if action == "cancel":
		_push_button(target, MOUSE_BUTTON_RIGHT, true)
		await get_tree().process_frame
		_push_button(target, MOUSE_BUTTON_RIGHT, false)
		await get_tree().process_frame
		_push_button(target, MOUSE_BUTTON_LEFT, false)
		print("[shot] 蓝图拖动右键取消")
	elif action == "cancel_esc":
		var kd := InputEventKey.new()
		kd.keycode = KEY_ESCAPE
		kd.physical_keycode = KEY_ESCAPE
		kd.pressed = true
		get_viewport().push_input(kd, true)
		await get_tree().process_frame
		var ku: InputEventKey = kd.duplicate()
		ku.pressed = false
		get_viewport().push_input(ku, true)
		await get_tree().process_frame
		_push_button(target, MOUSE_BUTTON_LEFT, false)
		print("[shot] 蓝图拖动 ESC 取消")
	else:
		_push_button(target, MOUSE_BUTTON_LEFT, false)
	await get_tree().create_timer(float(job.get("wait", 0.7))).timeout
	if job.has("expect_after"):
		if not _assert_state(job["expect_after"] as Array):
			return false
	return true


func _bp_slot_index_of(bp_id: String) -> int:
	if bp_id.is_empty() or _scene == null:
		return -1
	var probe := str(_scene.get("blueprint_probe"))
	var idx := probe.find("|")
	if idx < 0:
		return -1
	for part in probe.substr(idx + 1).split(";", false):
		var cols := String(part).split(":")
		if cols.size() >= 2 and String(cols[1]) == bp_id:
			return int(cols[0])
	return -1


func _bp_slot_id(slot_idx: int) -> String:
	if _scene == null:
		return ""
	var probe := str(_scene.get("blueprint_probe"))
	var idx := probe.find("|")
	if idx < 0:
		return ""
	for part in probe.substr(idx + 1).split(";", false):
		var cols := String(part).split(":")
		if cols.size() >= 2 and int(cols[0]) == slot_idx:
			return String(cols[1])
	return ""


## 一串"调场景方法 + 断言"：`calls` 与 `calls_after_clicks` 共用同一份实现。
## 每项：{call, args?, wait?, expect_state?}；调了就必须配 `expect_state`（调了要有断言）。
func _run_calls(list: Array) -> bool:
	for job in list:
		var jd: Dictionary = job
		var meth := String(jd.get("call", ""))
		if meth.is_empty():
			_fail("calls 里有一项没写 call")
			return false
		if not _scene.has_method(meth):
			_fail("场景没有方法：" + meth)
			return false
		if jd.has("await_probe"):
			var condition: Array = jd.await_probe
			var deadline := Time.get_ticks_msec() + 5000
			while not str(_scene.get(condition[0])).contains(str(condition[1])):
				if Time.get_ticks_msec() >= deadline:
					_fail("等待动画状态超时 " + str(condition))
					return false
				await get_tree().process_frame
		var ret: Variant = _scene.callv(meth, jd.get("args", []))
		print("[shot] call %s%s → %s" % [meth, str(jd.get("args", [])), str(ret)])
		if jd.has("expect_state"):
			if not _assert_state(jd["expect_state"] as Array):
				return false
		await get_tree().create_timer(float(jd.get("wait", 0.35))).timeout
	return true


## 一串"点控件 + 断言"：clicks 与 clicks_after 共用同一份实现。
func _run_clicks(jobs: Array) -> bool:
	if jobs.is_empty():
		_fail("clicks 是空数组（配了就要点）")
		return false
	for job in jobs:
		var jd: Dictionary = job
		var click_name := String(jd.get("click", ""))
		if click_name.is_empty():
			_fail("clicks 里有一项没写 click")
			return false
		# 点完只等一帧：真正的等待由每项自己的 wait 决定（否则"截停动画中途"永远截不到）
		if not await _click_control(click_name, float(jd.get("settle", 0.0))):
			return false
		var expect_name := String(jd.get("expect", ""))
		if not expect_name.is_empty():
			if not _shown(expect_name):
				_fail("点了 %s 但 %s 没出现（点不动 / 事件没进去）" % [click_name, expect_name])
				return false
			print("[shot] 交互通过：点击 %s → %s 出现" % [click_name, expect_name])
		if jd.has("expect_state"):
			if not _assert_state(jd["expect_state"] as Array):
				return false
		if expect_name.is_empty() and not jd.has("expect_state"):
			_fail("clicks 里的 %s 没有 expect / expect_state（点了拿什么判定？）" % click_name)
			return false
		await get_tree().create_timer(float(jd.get("wait", 0.25))).timeout
	return true


func _apply_camera(spec: Dictionary) -> bool:
	if not _scene.has_method("apply_shot_camera"):
		_fail("scene has no apply_shot_camera")
		return false
	_scene.call("apply_shot_camera", spec)
	await get_tree().create_timer(0.4).timeout
	print("[shot] camera applied")
	return true


## 失败的配方要能自解释：把手牌节点的名字列出来（诊断"找不到卡"到底缺了什么）。
func _hand_names() -> String:
	var names: Array[String] = []
	var layer := _find(_scene, "CardAnimationLayer")
	if layer != null:
		for c in layer.get_children():
			if String(c.name) == "Cards":
				for card in c.get_children():
					names.append("%s(%s,vis=%d)" % [String(card.name), str(card.get("card_id")),
						1 if (card is CanvasItem and (card as CanvasItem).is_visible_in_tree()) else 0])
	return ", ".join(names)


var _previous_motion := Vector2.ZERO

func _push_motion(at: Vector2, hover := false) -> void:
	var mm := InputEventMouseMotion.new()
	if hover:
		mm.relative = at - _previous_motion
		_previous_motion = at
	mm.position = at
	mm.global_position = at
	get_viewport().push_input(mm, true)


func _push_button(at: Vector2, button: int, pressed: bool, mask: int = 0) -> void:
	var mb := InputEventMouseButton.new()
	mb.button_index = button
	mb.pressed = pressed
	mb.position = at
	mb.global_position = at
	mb.button_mask = mask
	get_viewport().push_input(mb, true)


## 用**真实鼠标事件**点一个控件（motion → down → up），并等按钮把状态改完。
func _click_control(click_name: String, settle: float = 0.0) -> bool:
	var node := _find(_scene, click_name)
	if node == null:
		_fail("找不到要点的控件：" + click_name)
		return false
	if not (node is Control):
		_fail("节点不是 Control：" + click_name)
		return false
	var ctrl := node as Control
	if not ctrl.is_visible_in_tree():
		_fail("控件不可见：" + click_name)
		return false
	var center := ctrl.get_global_rect().get_center()
	var vp := get_viewport()
	var motion := InputEventMouseMotion.new()
	motion.position = center
	motion.global_position = center
	vp.push_input(motion, true)
	var down := InputEventMouseButton.new()
	down.button_index = MOUSE_BUTTON_LEFT
	down.pressed = true
	down.position = center
	down.global_position = center
	vp.push_input(down, true)
	await get_tree().process_frame
	var up: InputEventMouseButton = down.duplicate()
	up.pressed = false
	vp.push_input(up, true)
	if settle > 0.0:
		await get_tree().create_timer(settle).timeout
	else:
		await get_tree().process_frame
	return true


## 控件存在且真的在树里可见。
func _shown(node_name: String) -> bool:
	var n := _find(_scene, node_name)
	return n != null and n is Control and (n as Control).is_visible_in_tree()


## 读场景属性做状态断言：[属性名, 必须包含的子串]。
func _assert_state(pair: Array) -> bool:
	# 允许一次写多组：[[prop, want], [prop, want]]
	if pair.size() >= 1 and pair[0] is Array:
		for one in pair:
			if not _assert_state(one as Array):
				return false
		return true
	if pair.size() < 2:
		_fail("expect_state needs [property, substring]")
		return false
	var got := str(_scene.get(String(pair[0])))
	var want := String(pair[1])
	# 数值断言写成 ">=N" 时按数值比（"25 里含不含 1"这种子串断言是假绿灯，
	# 但"画面里至少要有 1 个人"这种意图又必须能表达出来）。
	if want.begins_with(">="):
		var lim := float(want.substr(2))
		if not got.is_valid_float() or float(got) < lim:
			_fail("scene.%s = '%s' (want %s)" % [pair[0], got, want])
			return false
		print("[shot] state ok: %s = %s (%s)" % [pair[0], got, want])
		return true
	# 同理支持 "<=N"（上限断言：例如"战斗状态简标不能超过每人 2 个"）
	if want.begins_with("<="):
		var lim2 := float(want.substr(2))
		if not got.is_valid_float() or float(got) > lim2:
			_fail("scene.%s = '%s' (want %s)" % [pair[0], got, want])
			return false
		print("[shot] state ok: %s = %s (%s)" % [pair[0], got, want])
		return true
	if not got.contains(want):
		_fail("scene.%s = '%s' (want '%s')" % [pair[0], got, want])
		return false
	print("[shot] state ok: %s = %s" % [pair[0], got])
	return true


func _select_unit(unit_id: String) -> bool:
	var loop := Engine.get_main_loop()
	if not (loop is SceneTree):
		return false
	var game := (loop as SceneTree).root.get_node_or_null("Game")
	if game == null:
		return false
	var faction: Variant = game.get("player_faction")
	if faction == null:
		return false
	var picked: Array = []
	for u in faction.get("units"):
		if u == null or not is_instance_valid(u):
			continue
		var d: Variant = u.get("def")
		if d != null and str(d.get("id")) == unit_id:
			picked.append(u)
	if picked.is_empty():
		return false
	var sel: Variant = _scene.get("selection_system")
	if sel == null or not sel.has_method("select_units"):
		return false
	sel.call("select_units", picked)
	return true


## 按名字找控件。先精确匹配，再退回"前缀匹配"：
## 手牌里同一张卡有多份副本时，引擎会给第二份起名 `TrainCard_x2`（add_child(force_readable_name)），
## 配方里写 `TrainCard_x` 应该点到"还留在手里的那份"，而不是直接报"找不到"。
func _find(root: Node, target: String) -> Node:
	var exact := _find_exact(root, target)
	if exact != null:
		return exact
	return _find_prefix(root, target)


func _find_exact(root: Node, target: String) -> Node:
	if root.name == target:
		return root
	for c in root.get_children():
		var hit := _find_exact(c, target)
		if hit != null:
			return hit
	return null


func _find_prefix(root: Node, target: String) -> Node:
	if String(root.name).begins_with(target):
		if root is CanvasItem and not (root as CanvasItem).is_visible_in_tree():
			return null
		return root
	for c in root.get_children():
		var hit := _find_prefix(c, target)
		if hit != null:
			return hit
	return null
