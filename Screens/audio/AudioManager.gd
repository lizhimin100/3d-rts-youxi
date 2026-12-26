extends Node

const Juice = preload("res://Screens/world/art/juice_config.gd")
const BANK = "res://Content/data/audio_manifest.json"
var bank: Dictionary
var mix: Dictionary
var last := {}
var pool := {}
var rng := RandomNumberGenerator.new()
var current := ""
var music: Array[AudioStreamPlayer] = []
var fade: Tween
var duck: Tween
var reduction := 0.0
var disabled := true
var samples := {}

func _ready() -> void:
	bank = JSON.parse_string(FileAccess.get_file_as_string(BANK))
	mix = Juice.config().audio
	disabled = App.silent or App.test_mode or DisplayServer.get_name() == "headless" or AudioServer.get_driver_name().to_lower() == "dummy"
	if disabled:
		return
	rng.randomize()
	for i in 2:
		var p := AudioStreamPlayer.new()
		p.bus = "BGM"
		add_child(p)
		music.append(p)

func voice(enemy: Dictionary, action: String) -> void:
	if disabled or not enemy.get("alive", true) and action != "defeat":
		return
	for tag in bank.voices:
		if String(enemy.id).contains(tag):
			cue(bank.voices[tag] + "_" + action)
			return

func world(key: String, actor: Node3D) -> void:
	if disabled:
		return
	var cam := get_viewport().get_camera_3d()
	if cam == null or cam.is_position_behind(actor.global_position):
		return
	var uv := cam.unproject_position(actor.global_position) / get_viewport().get_visible_rect().size
	cue(key, uv.x, clampf(1.0 - uv.y, 0, 1))

func cue(key: String, x := 0.5, depth := 0.0, progress := 0.0) -> void:
	if disabled or AudioSvc.is_silent() or not bank.events.has(key):
		return
	var ev: Dictionary = bank.events[key]
	var now := Time.get_ticks_msec()
	if last.has(key) and now - int(last[key]) < ev.cooldown_ms:
		return
	var voices: Array = pool.get(key, [])
	var p: AudioStreamPlayer2D
	for player in voices:
		if not player.playing:
			p = player
			break
	if p == null:
		if voices.size() >= ev.max_polyphony:
			return
		p = AudioStreamPlayer2D.new()
		p.bus = ev.bus
		p.attenuation = 0.001
		add_child(p)
		voices.append(p)
		pool[key] = voices
	last[key] = now
	var path: String = ev.variants[rng.randi_range(0, ev.variants.size() - 1)]
	if not samples.has(path):
		samples[path] = load(path)
	p.stream = samples[path]
	var size := get_viewport().get_visible_rect().size
	p.max_distance = size.x
	p.position = size * Vector2(0.5 + (clampf(x, 0, 1) - 0.5) * float(mix.pan), 0.5)
	p.pitch_scale = rng.randf_range(ev.pitch_min, ev.pitch_max) + progress * float(mix.launch_pitch)
	p.volume_db = ev.db_offset + mix[ev.bus] + depth * float(mix.depth_db)
	p.play()
	if key in ["enemy_entity_kill", "tower_collapse", "battle_horn_start", "orb_shield_break"]:
		if duck:
			duck.kill()
		reduction = mix.duck_db
		duck = create_tween()
		duck.tween_method(_reduce, reduction, 0.0, mix.duck_release)

func _reduce(db: float) -> void:
	for p in music:
		p.volume_db += db - float(p.get_meta("duck", 0.0))
		p.set_meta("duck", db)
	reduction = db

func transition(state: String) -> void:
	if disabled or state == current:
		return
	current = state
	if fade:
		fade.kill()
	var old := music[0]
	var next := music[1]
	if not state.is_empty():
		music.reverse()
		var key: String = {"VICTORY_STINGER":"victory_fanfare", "DEFEAT_STINGER":"defeat_toll"}.get(state, state)
		var ev: Dictionary = bank.events[key]
		next.stream = load(ev.variants[0])
		next.set_meta("level", ev.db_offset + mix.BGM)
		next.volume_db = -80
		next.play()
	var start := db_to_linear(old.volume_db - reduction) if old.playing else 0.0
	fade = create_tween()
	fade.tween_method(_blend.bind(old, next, start, state.is_empty()), 0.0, PI/2, mix.crossfade)
	fade.tween_callback(old.stop)
	if state.is_empty():
		fade.tween_callback(next.stop)

func _blend(angle: float, old: AudioStreamPlayer, next: AudioStreamPlayer, start: float, ending: bool) -> void:
	old.volume_db = linear_to_db(maxf(0.0001, start * cos(angle))) + reduction
	if not ending:
		next.volume_db = float(next.get_meta("level")) + linear_to_db(maxf(0.0001, sin(angle))) + reduction
