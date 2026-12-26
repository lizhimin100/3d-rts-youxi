extends RefCounted
## 职责：3D 世界的**共享布光/天空/雾**唯一实现（规划草地与战斗沙石台地都用它）。
## 属于：Screens/world/battle（表现层，纯静态工具）
##
## 纪律：
##   · 观感参数全部来自数据（`look.sky / ambient / tonemap / fog / sun / fill / post`），
##     这里不写死任何颜色；两个场景各传自己那份 look；
##   · 布光：一张程序天空 + 一盏主方向光（软阴影）+ 一盏冷色补光 + 距离雾；
##   · 后期（PC 高品质手绘微缩档）：SSAO 接触阴影 + 只吃自发光的阈值 Glow；
##     SSIL / SSR / SDFGI / 体积雾保持关闭（干净的手绘可读性，不糊）。


## 建环境 + 两盏方向光，挂到 parent 下；返回 WorldEnvironment（自检可读）。
func build(parent: Node3D, look: Dictionary) -> WorldEnvironment:
	var av: Dictionary = preload("res://Screens/world/art/juice_config.gd").av()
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
	env.glow_bloom = float(glow_k.get("bloom", 0.12))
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

	var sun_k: Dictionary = look.get("sun", {})
	var sun := DirectionalLight3D.new()
	sun.name = "Sun"
	sun.rotation_degrees = Vector3(float(sun_k.get("pitch_deg", -50.0)),
		float(sun_k.get("yaw_deg", -56.0)), 0.0)
	sun.light_color = hex(sun_k, "color", "#FFE9C9")
	sun.light_energy = float(sun_k.get("energy", 1.28))
	sun.shadow_enabled = bool(sun_k.get("shadow", true))
	# PC 档软阴影上限 1.50：再糊就把微缩模型的地形起伏抹平了。
	sun.shadow_blur = clampf(float(sun_k.get("shadow_blur", 1.25)), 1.0, 1.5)
	sun.light_angular_distance = float(sun_k.get("angular_distance", 0.7))
	# 2026-12-12 BATON_F_FIX：**阴影只剩一小块 / 脚底断开（Peter-Panning & 截断）**三连修：
	#   ① 4 split：7m 棋盘 + 58°/42° 机位只占画面中央一小块，2 split 时近端 split 太大、
	#      纹素密度不够，阴影边缘被裁成一截一截；
	#   ② max_distance：必须覆盖整块战场（相机最远 ~260m），否则远处建筑的阴影整个被剪掉；
	#   ③ bias / normal_bias 收紧：旧版吃的是引擎默认 normal_bias=2.0，接收面沿法线被推走 2 个
	#      纹素 —— 于是阴影从"脚底"抬起来悬空，模型与影子之间露一条亮缝。收到 0.8~1.5 后
	#      脚底阴影紧贴地面；同时用 0.02~0.05 的 bias 压住自阴影条纹（acne）。
	# 全部可被 JSON 覆盖：真值在 look.sun.shadow_*（P0-8 观感旋钮归制作人）。
	sun.directional_shadow_mode = DirectionalLight3D.SHADOW_PARALLEL_4_SPLITS
	sun.directional_shadow_max_distance = clampf(
		float(sun_k.get("shadow_max_distance", 180.0)), 120.0, 460.0)
	sun.shadow_bias = clampf(float(sun_k.get("shadow_bias", 0.035)), 0.005, 0.12)
	sun.shadow_normal_bias = clampf(float(sun_k.get("shadow_normal_bias", 1.15)), 0.5, 2.0)
	sun.light_energy *= av.sun_gain
	parent.add_child(sun)

	var fill_k: Dictionary = look.get("fill", {})
	var fill := DirectionalLight3D.new()
	fill.name = "Fill"
	fill.rotation_degrees = Vector3(float(fill_k.get("pitch_deg", -34.0)),
		float(fill_k.get("yaw_deg", 128.0)), 0.0)
	fill.light_color = hex(fill_k, "color", "#9CBCE8")
	fill.light_energy = float(fill_k.get("energy", 0.26))
	fill.shadow_enabled = false
	fill.light_energy *= av.rim_gain
	parent.add_child(fill)
	return we


func hex(d: Dictionary, key: String, fallback: String) -> Color:
	var v := String(d.get(key, fallback))
	return Color(v) if not v.is_empty() else Color(fallback)
