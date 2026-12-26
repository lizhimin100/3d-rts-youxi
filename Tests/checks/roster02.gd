extends Node3D
## 只在 --shot 内摆拍。经正式单兵层、地形、动画和血条管线。
const Layer := preload("res://Screens/world/units/单兵层.gd")
const Bars := preload("res://Screens/world/units/单位血条.gd")
const Hills := preload("res://Screens/world/battle/战场丘陵.gd")
var layer := Layer.new()
var camera := Camera3D.new()
var defs := {}
var squads := []
var mode := 0
var clock := 0.0


func _ready() -> void:
	for a in OS.get_cmdline_user_args():
		if a.begins_with("--screen=roster02_"):
			mode = int(a.split("_")[1])
	var hill := Hills.new()
	add_child(hill)
	hill.build({"rect": Rect2(-22,-10,44,20), "variant": load("res://Screens/world/stage/presets/hills_sunny.tres")})
	if mode == 4:
		preload("res://Screens/world/battle/战役环境.gd").new().build(self, load("res://Screens/world/stage/presets/hills_sunny.tres").to_look(), true)
	else:
		_build_studio()
	_setup_lineup()


func _build_studio() -> void:
	var sun := DirectionalLight3D.new()
	add_child(sun)
	sun.rotation_degrees = Vector3(-54, 142, 0)
	sun.shadow_enabled = true
	sun.light_energy = 1.4
	var env := Environment.new()
	env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	env.ambient_light_color = Color("fff6ea")
	env.ambient_light_energy = 0.68
	camera.environment = env


func _setup_lineup() -> void:
	add_child(camera)
	camera.projection = Camera3D.PROJECTION_ORTHOGONAL
	camera.size = [0, 13.8, 8.6, 0, 17.8, 7.7, 9.4][mode]
	camera.position = Vector3(0, 30 if mode == 4 else 24, -30)
	camera.look_at(Vector3.ZERO)
	camera.position.y += 1.45 if mode == 1 else 0.85
	add_child(layer)
	layer.set_process(false)
	var ids: Array = ModelFactory.rigs().keys()
	if mode == 1:
		ids.insert(0, ids.pop_at(10))
		ids.insert(7, ids.pop_at(8))
		for i in ids.size():
			var path: String = ids[i]
			defs[path] = {"model_path": path}
			_spawn(path, int(path.contains("/enemies/")), (3 - i % 7) * 2.65, (1.5 - floori(i / 7.0)) * 3.6)
	else:
		var doc := preload("res://Engine/util/json_file.gd").read_dict("res://Content/data/units.json", {})
		for row in doc.units:
			defs[row.id] = row
		var blue := ["alliance_pikeman","alliance_knight","alliance_crossbowman","alliance_archer","alliance_footman","alliance_militia","alliance_spellbreaker","alliance_golem"]
		var red := ["bandit_marauder","medium_slime","bandit_sentry","bandit_chief","bandit_scout","black_iron_warrior","bandit_plunderer","small_slime"]
		if mode == 2:
			blue = ["alliance_footman","bandit_marauder","medium_slime","alliance_knight","alliance_archer","alliance_pikeman"]
		var count := 40 if mode == 4 else (3 if mode == 5 else 6)
		for i in count:
			for side in 2:
				var id: String = blue[i % 8] if side == 0 or mode == 2 else red[i % 8]
				var x := (1.0 if side == 0 else -1.0)
				var z := 0.0
				if mode == 4:
					if i % 8 == 7 and i < 32:
						id = blue[4] if side == 0 else red[4]
					x *= 1.0 + floori(i / 8.0) * 2.45 + sin(i * 3.9) * 0.28
					z = (i % 8 - 3.5) * 2.25 + sin(i * 7.4) * 0.24
				elif mode == 5:
					x *= [1.22, 1.58, 3.45][i]
					z = (1 - i) * 2.95
				else:
					x = (1 - i % 3) * 4.4 + (0.94 if side == 0 else -0.94)
					z = 2.15 if i < 3 else -2.15
				_spawn(id, side, x, z)
	_pose()


func _spawn(id: String, side: int, x: float, z: float) -> void:
	var heading := -PI / 2.0 + 0.25
	if mode in [4,5]:
		heading = PI if side == 0 else 0.0
	var sq := {"unit_id": id, "id": squads.size(), "side": side, "x": x, "z": z,
		"heading": heading, "hp": 8, "max_hp": 10, "target_id": squads.size() ^ 1}
	squads.append(sq)
	layer.configure(defs)
	layer._make_unit(sq, 0.0)
	var rec: Dictionary = layer._units[sq.id]
	layer._drop_tick(rec, 2.0, rec.root)
	rec.model.scale = rec.base_scale


func _process(delta: float) -> void:
	if mode != 4:
		return
	clock += delta
	for rec in layer._units.values():
		var sq: Dictionary = rec.sq
		sq.attack_cooldown = float(rec.def.attack_cooldown)
		sq.attack_sequence = floori((clock + sq.id * 0.13) / sq.attack_cooldown)
		sq.attack_remaining = sq.attack_cooldown - fmod(clock + sq.id * 0.13, sq.attack_cooldown)
		sq.state = "fight"
		layer._animate(rec, delta)


func _pose() -> void:
	if mode in [4, 5]:
		var bars := Bars.new()
		add_child(bars)
		bars.set_defs(defs)
		bars.set_view({"units": squads}, camera)
	for rec in layer._units.values():
		var anim: Node = rec.anim
		if mode == 6:
			anim.set_state("death", 1.0, true)
			anim._ap.advance(anim.clip_length("death"))
			anim._ap.pause()
		elif mode in [4,5]:
			var clip := "attack"
			if mode == 5 and anim.has_state("dash"):
				clip = "dash"
			anim.set_state(clip, 1.0, true)
			anim._ap.advance(0.16)
			anim._ap.seek(float(rec.rig.cue), true)
			if mode == 5:
				anim._ap.pause()
				if layer._is_ranged(rec):
					layer._fire_tracer(rec)
					for bolt in layer._tracers:
						if bolt.has_meta("tw") and bolt.visible:
							var tween: Tween = bolt.get_meta("tw")
							tween.custom_step(0.045)
							tween.pause()
	if mode == 4:
		await get_tree().create_timer(1.5).timeout
		var players := find_children("*", "AnimationPlayer", true, false)
		var skeletons := find_children("*", "Skeleton3D", true, false)
		var start_pose := Time.get_ticks_usec()
		for i in 10:
			for ap in players:
				ap.advance(0.01)
			for sk in skeletons:
				sk.force_update_all_bone_transforms()
		print("ROSTER_PERF count=", squads.size(), " anim_pose_ms=", (Time.get_ticks_usec()-start_pose)/10000.0,
			" fps=", Engine.get_frames_per_second(), " draws=", Performance.get_monitor(Performance.RENDER_TOTAL_DRAW_CALLS_IN_FRAME),
			" vram=", Performance.get_monitor(Performance.RENDER_VIDEO_MEM_USED))
