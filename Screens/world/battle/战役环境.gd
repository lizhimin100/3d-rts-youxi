extends RefCounted
## 黑曜石展台，暖主光、冷轮廓和无高光补光。
func build(parent: Node3D, look: Dictionary, battle := false) -> WorldEnvironment:
	var av: Dictionary = preload("res://Screens/world/art/juice_config.gd").av()
	var env := Environment.new()
	var table: Dictionary = preload("res://Screens/world/art/juice_config.gd").config().table
	var rig: Dictionary = table.battle if battle else table.camp
	var horizon := ProceduralSkyMaterial.new()
	horizon.sky_top_color = Color(rig.ambient).darkened(0.56)
	horizon.sky_horizon_color = Color(rig.ambient).darkened(0.33)
	horizon.ground_horizon_color = horizon.sky_horizon_color
	horizon.ground_bottom_color = Color("#16120F")
	horizon.sun_angle_max = 0.0
	env.sky = Sky.new()
	env.sky.sky_material = horizon
	env.background_mode = Environment.BG_SKY
	env.background_color = Color("#16120F")
	env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	env.ambient_light_color = Color(rig.ambient)
	env.ambient_light_energy = rig.gain
	env.reflected_light_source = Environment.REFLECTION_SOURCE_DISABLED
	var tm: Dictionary = look.get("tonemap", {})
	env.tonemap_mode = Environment.TONE_MAPPER_AGX \
		if String(tm.get("mode", "aces")) == "agx" else Environment.TONE_MAPPER_ACES
	env.tonemap_exposure = float(tm.get("exposure", 1.0))
	env.tonemap_white = float(tm.get("white", 1.0))
	env.adjustment_enabled = true
	env.adjustment_contrast = float(tm.get("contrast", 1.05))
	env.adjustment_saturation = float(tm.get("saturation", 1.04))
	env.adjustment_contrast *= av.contrast
	env.adjustment_saturation *= av.saturation

	# 距离雾：**必须用深度模式**。指数雾在 60m 处就吃掉三成对比度，整片战场发白发灰。
	# 2026-12-12 Baton G-2：`fog.enabled` / `fog.strength` 由 StageVariantConfig 提供 ——
	# 晴空变体可以关雾，阴云/薄雾变体按倍率把雾收近（战区永远不吃雾）。
	var fog: Dictionary = look.get("fog", {})
	var fog_strength := maxf(float(fog.get("strength", 1.0)), 0.05)
	env.fog_enabled = bool(fog.get("enabled", true))
	env.fog_light_color = hex(fog, "color", "#C8D4DC")
	if String(fog.get("mode", "depth")) == "depth":
		var begin_m := float(fog.get("begin", 120.0))
		var end_m := float(fog.get("end", 440.0))
		env.fog_mode = Environment.FOG_MODE_DEPTH
		env.fog_depth_begin = begin_m * av.fog_start
		# strength > 1 = 雾更浓（可见距离更短）；< 1 = 更透。begin 永远不动（战区不糊）。
		env.fog_depth_end = maxf(begin_m + 1.0, begin_m + (end_m - begin_m) / fog_strength)
		env.fog_depth_curve = float(fog.get("curve", 1.6))
		env.fog_density = 1.0
	else:
		env.fog_mode = Environment.FOG_MODE_EXPONENTIAL
		env.fog_density = float(fog.get("density", 0.0026))
	env.fog_sky_affect = 0.15

	# 后期（PC 高品质微缩档）：开关与强度都在 look.post，缺省值就是 2026-12-06 定稿的 PC 档。
	# SSAO 给建筑/单位脚下接触阴影；Glow 走 SOFTLIGHT + 高阈值，只让自发光溢出，
	# 白墙/赤陶/灰泥这类高亮度漫反射面不会被洗白。
	var post: Dictionary = look.get("post", {})
	var ssao: Dictionary = post.get("ssao", {})
	env.ssao_enabled = bool(ssao.get("enabled", true))
	env.ssao_light_affect = 0.35
	env.ssao_radius = float(ssao.get("radius", 0.75))
	env.ssao_intensity = float(ssao.get("intensity", 1.35))
	env.ssao_power = float(ssao.get("power", 1.5))
	env.ssao_detail = float(ssao.get("detail", 0.5))
	env.ssao_horizon = float(ssao.get("horizon", 0.06))
	env.ssao_sharpness = float(ssao.get("sharpness", 0.92))

	var glow_k: Dictionary = post.get("glow", {})
	env.glow_enabled = bool(glow_k.get("enabled", true))
	env.glow_normalized = bool(glow_k.get("normalized", true))
	env.glow_intensity = float(glow_k.get("intensity", 0.30))
	env.glow_strength = float(glow_k.get("strength", 0.85))
	env.glow_bloom = float(glow_k.get("bloom",0.12))
	# 阈值下限 1.20：低于这个数会把赤陶/灰泥的亮面一起点亮，整片建筑发白发糊。
	env.glow_hdr_threshold = maxf(float(glow_k.get("hdr_threshold", 1.25)), 1.20)
	env.glow_blend_mode = Environment.GLOW_BLEND_MODE_SOFTLIGHT

	env.ssil_enabled = false
	env.ssr_enabled = false
	env.sdfgi_enabled = false
	env.volumetric_fog_enabled = false

	var we := WorldEnvironment.new()
	we.name = "Env"
	we.environment = env
	parent.add_child(we)

	var sun := DirectionalLight3D.new()
	sun.name = "Sun"
	sun.rotation_degrees = Vector3(-39 if battle else -47, -52, 0)
	sun.light_color = Color(rig.key)
	sun.light_energy = rig.energy * av.sun_gain
	sun.shadow_enabled = true
	sun.shadow_blur = 1.12
	sun.light_angular_distance = 0.43
	sun.directional_shadow_mode = DirectionalLight3D.SHADOW_PARALLEL_4_SPLITS
	var shadows: Dictionary = look.get("sun",{})
	sun.directional_shadow_max_distance = shadows.get("shadow_max_distance",285.0)
	sun.directional_shadow_split_1 = 0.11
	sun.directional_shadow_split_2 = 0.26
	sun.shadow_bias = shadows.get("shadow_bias",0.023)
	sun.shadow_normal_bias = shadows.get("shadow_normal_bias",0.81)
	parent.add_child(sun)
	for edge in [false,true]:
		var light := DirectionalLight3D.new()
		light.name = "Rim" if edge else "Fill"
		light.rotation_degrees = Vector3(-16,146,0) if edge else Vector3(-35,56,0)
		light.light_color = Color(rig.rim)
		light.light_energy = (0.78 if battle else 0.53)*av.rim_gain if edge else 0.27
		light.light_specular = 0.58 if edge else 0.0
		parent.add_child(light)
	return we

func hex(d: Dictionary, key: String, fallback: String) -> Color:
	var v := String(d.get(key, fallback))
	return Color(v) if not v.is_empty() else Color(fallback)
