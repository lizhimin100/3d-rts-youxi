extends RefCounted
## 职责：3D 世界的**共享布光/天空/雾**唯一实现（规划草地与战斗沙石台地都用它）。
## 属于：Screens/world/battle（表现层，纯静态工具）
##
## 纪律：
##   · 观感参数全部来自数据（`look.sky / ambient / tonemap / fog / sun / fill`），
##     这里不写死任何颜色；两个场景各传自己那份 look；
##   · 只用最便宜的一档：一张程序天空 + 一盏主方向光（软阴影）+ 一盏冷色补光 + 距离雾；
##   · 明确关闭 SSAO / SSIL / SSR / SDFGI / 体积雾 / Glow（目标平台 Steam + 低中端手机）。


## 建环境 + 两盏方向光，挂到 parent 下；返回 WorldEnvironment（自检可读）。
func build(parent: Node3D, look: Dictionary) -> WorldEnvironment:
	var env := Environment.new()
	var sky_mat := ProceduralSkyMaterial.new()
	var sky: Dictionary = look.get("sky", {})
	sky_mat.sky_top_color = hex(sky, "top", "#6E9BCB")
	sky_mat.sky_horizon_color = hex(sky, "horizon", "#DCE4E6")
	sky_mat.ground_bottom_color = hex(sky, "ground", "#8C8676")
	sky_mat.ground_horizon_color = hex(sky, "horizon", "#DCE4E6")
	sky_mat.sky_energy_multiplier = float(sky.get("energy", 0.9))
	var sky_res := Sky.new()
	sky_res.sky_material = sky_mat
	env.background_mode = Environment.BG_SKY
	env.sky = sky_res

	var amb: Dictionary = look.get("ambient", {})
	env.ambient_light_source = Environment.AMBIENT_SOURCE_SKY
	env.ambient_light_sky_contribution = 0.9
	env.ambient_light_color = hex(amb, "color", "#BFD0DF")
	env.ambient_light_energy = float(amb.get("energy", 0.62))

	var tm: Dictionary = look.get("tonemap", {})
	env.tonemap_mode = Environment.TONE_MAPPER_AGX \
		if String(tm.get("mode", "aces")) == "agx" else Environment.TONE_MAPPER_ACES
	env.tonemap_exposure = float(tm.get("exposure", 1.0))
	env.tonemap_white = float(tm.get("white", 1.0))
	env.adjustment_enabled = true
	env.adjustment_contrast = float(tm.get("contrast", 1.05))
	env.adjustment_saturation = float(tm.get("saturation", 1.04))
	env.adjustment_brightness = 1.0

	# 距离雾：**必须用深度模式**。指数雾在 60m 处就吃掉三成对比度，整片战场发白发灰。
	var fog: Dictionary = look.get("fog", {})
	env.fog_enabled = true
	env.fog_light_color = hex(fog, "color", "#C8D4DC")
	if String(fog.get("mode", "depth")) == "depth":
		env.fog_mode = Environment.FOG_MODE_DEPTH
		env.fog_depth_begin = float(fog.get("begin", 120.0))
		env.fog_depth_end = float(fog.get("end", 440.0))
		env.fog_depth_curve = float(fog.get("curve", 1.6))
		env.fog_density = 1.0
	else:
		env.fog_mode = Environment.FOG_MODE_EXPONENTIAL
		env.fog_density = float(fog.get("density", 0.0026))
	env.fog_sky_affect = 0.15

	env.ssao_enabled = false
	env.ssil_enabled = false
	env.ssr_enabled = false
	env.sdfgi_enabled = false
	env.volumetric_fog_enabled = false
	env.glow_enabled = false

	var we := WorldEnvironment.new()
	we.name = "Env"
	we.environment = env
	parent.add_child(we)

	var sun_k: Dictionary = look.get("sun", {})
	var sun := DirectionalLight3D.new()
	sun.name = "Sun"
	sun.rotation_degrees = Vector3(float(sun_k.get("pitch_deg", -50.0)),
		float(sun_k.get("yaw_deg", -56.0)), 0.0)
	sun.light_color = hex(sun_k, "color", "#FFE9C9")
	sun.light_energy = float(sun_k.get("energy", 1.28))
	sun.shadow_enabled = bool(sun_k.get("shadow", true))
	sun.shadow_blur = float(sun_k.get("shadow_blur", 1.25))
	sun.light_angular_distance = float(sun_k.get("angular_distance", 0.7))
	sun.directional_shadow_mode = DirectionalLight3D.SHADOW_PARALLEL_2_SPLITS
	sun.directional_shadow_max_distance = 260.0
	parent.add_child(sun)

	var fill_k: Dictionary = look.get("fill", {})
	var fill := DirectionalLight3D.new()
	fill.name = "Fill"
	fill.rotation_degrees = Vector3(float(fill_k.get("pitch_deg", -34.0)),
		float(fill_k.get("yaw_deg", 128.0)), 0.0)
	fill.light_color = hex(fill_k, "color", "#9CBCE8")
	fill.light_energy = float(fill_k.get("energy", 0.26))
	fill.shadow_enabled = false
	parent.add_child(fill)
	return we


func hex(d: Dictionary, key: String, fallback: String) -> Color:
	var v := String(d.get(key, fallback))
	return Color(v) if not v.is_empty() else Color(fallback)
