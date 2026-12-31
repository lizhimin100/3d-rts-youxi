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
var duck_until_ms := 0
var voice_active := false
var spoken_key := ""
var previous_sample := {}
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

func voice(enemy: Dictionary, action: String, hits := 0) -> String:
	spoken_key = ""
	if enemy.get("alive", true) or action in ["hurt", "defeat"]:
		for tag in bank.voices:
			if String(enemy.id).contains(tag):
				cue(bank.voices[tag] + "_" + action, 0.5, 0, 0, hits)
				break
	return spoken_key

func world(key: String, actor: Node3D) -> void:
	if disabled and not App.test_mode:
		return
	var cam := get_viewport().get_camera_3d()
	if cam == null or cam.is_position_behind(actor.global_position):
		return
	var uv := cam.unproject_position(actor.global_position) / get_viewport().get_visible_rect().size
	cue(key, uv.x, clampf(1.0 - uv.y, 0, 1))

func cue(key: String, x := 0.5, depth := 0.0, progress := 0.0, hits := 0) -> void:
	if not bank.events.has(key) or (not App.test_mode and (disabled or AudioSvc.is_silent())):
		return
	var ev: Dictionary = bank.events[key]
	var now := Time.get_ticks_msec()
	if last.has(key) and now - int(last[key]) < ev.cooldown_ms:
		return
	var index := rng.randi_range(0, ev.variants.size() - 1)
	if ev.variants.size() > 1 and previous_sample.get(key, -1) == index:
		index = (index + rng.randi_range(1, ev.variants.size() - 1)) % ev.variants.size()
	var path: String = ev.variants[index]
	if not samples.has(path):
		samples[path] = load(path)
	var stream := samples[path] as AudioStream
	if stream == null:
		return
	var priority := int(ev.get("priority", 1))
	# 一次听清一句。战败台词可打断低优先级喊话，同级不互相截断。
	if ev.bus == "VO_ENEMY":
		for speaking: AudioStreamPlayer2D in pool.get(ev.bus, []):
			var busy := int(speaking.get_meta("end_ms", 0)) > now if App.test_mode else speaking.playing
			if busy and int(speaking.get_meta("priority", 0)) >= priority:
				return
			if busy:
				speaking.stop()
				speaking.set_meta("end_ms", now)
	var p := _reserve(key, ev.bus, priority, int(ev.max_polyphony), now)
	if p == null:
		return
	last[key] = now
	previous_sample[key] = index
	p.stream = stream
	var intensity := clampf((hits-1)*float(mix.hit_step),0.0,1.0)
	var size := get_viewport().get_visible_rect().size
	p.max_distance = size.x
	p.position = size * Vector2(0.5 + (clampf(x, 0, 1) - 0.5) * float(mix.pan), 0.5)
	p.pitch_scale = rng.randf_range(ev.pitch_min, ev.pitch_max) + progress * float(mix.launch_pitch)
	p.volume_db = ev.db_offset + mix[ev.bus] + depth * float(mix.depth_db) + intensity * float(mix.hit_gain)
	if ev.bus == "VO_ENEMY":
		p.volume_db = ev.db_offset + mix.VO_ENEMY
	else:
		p.pitch_scale += intensity * float(mix.hit_step)
	p.set_meta("end_ms", now+ceili(stream.get_length()*1000/p.pitch_scale))
	if ev.bus == "VO_ENEMY":
		spoken_key = "voice." + path.get_file().get_basename()
	if App.test_mode:
		print("[audio04] ",key," bus=",ev.bus," pitch=",p.pitch_scale," db=",p.volume_db," slots=",pool[ev.bus].size())
		return
	p.play()
	if ev.bus == "VO_ENEMY":
		if not p.finished.is_connected(_voice_finished):
			p.finished.connect(_voice_finished)
		if not voice_active:
			voice_active = true
			_ramp(bank.voice_duck.db, bank.voice_duck.attack)
	elif ev.get("duck", false) and not voice_active and reduction >= float(mix.duck_db):
		duck_until_ms = maxi(duck_until_ms, int(p.get_meta("end_ms")))
		_ramp(mix.duck_db, mix.duck_attack)
		duck.tween_interval(maxf(mix.duck_hold, (duck_until_ms - now) / 1000.0 - mix.duck_attack))
		duck.tween_method(_reduce, float(mix.duck_db), 0.0, mix.duck_release)

func _ramp(target: float, seconds: float) -> void:
	if duck:
		duck.kill()
	duck = create_tween().set_ignore_time_scale(true)
	duck.tween_method(_reduce, reduction, target, seconds)

func _voice_finished() -> void:
	for player: AudioStreamPlayer2D in pool.get("VO_ENEMY", []):
		if player.playing:
			return
	voice_active = false
	_ramp(0.0, bank.voice_duck.release)

# 每条总线共用一个有界池。同类超额顶掉最早者，低优先级不能抢占击杀声。
func _reserve(key: String, bus: String, priority: int, limit: int, now: int) -> AudioStreamPlayer2D:
	var voices: Array = pool.get(bus, [])
	var idle: AudioStreamPlayer2D
	var oldest: AudioStreamPlayer2D
	var victim: AudioStreamPlayer2D
	var count := 0
	for player: AudioStreamPlayer2D in voices:
		var active := int(player.get_meta("end_ms",0)) > now if App.test_mode else player.playing
		if not active:
			idle = player
			continue
		if player.get_meta("key") == key:
			count += 1
			if oldest == null or player.get_meta("start") < oldest.get_meta("start"):
				oldest = player
		var rank := int(player.get_meta("priority"))
		if rank <= priority and (victim == null or rank < victim.get_meta("priority") or
				(rank == victim.get_meta("priority") and player.get_meta("start") < victim.get_meta("start"))):
			victim = player
	var p := oldest if count >= limit else idle
	if p == null and voices.size() < int(mix.limits[bus]):
		p = AudioStreamPlayer2D.new()
		p.bus = bus
		p.attenuation = 0.001
		add_child(p)
		voices.append(p)
		pool[bus] = voices
	if p == null:
		p = victim
	if p != null:
		p.stop()
		p.set_meta("key",key)
		p.set_meta("priority",priority)
		p.set_meta("start",now)
	return p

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
		next.set_meta("duck", reduction)
		next.volume_db = -80 + reduction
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
