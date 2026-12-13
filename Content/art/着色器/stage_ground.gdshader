shader_type spatial;
// 4 通道通用「舞台地面」着色器（2026-12-12 Baton G-1）
//
// 为什么单独一份：规划校场与丘陵战场是**同一块大地面**的两种模式，
// 以前各写一套材质 → 抗平铺、云影、暗角、哑光钳位会分叉。
// 这里用 `stage_mode` 切换（0 = 规划校场 / 1 = 战斗丘陵），底层五张贴图共用。
//
// 硬约束（P0-8 / 美术规范）：
//   · 尺度真源 = `格位规格.gd` 的 7m 单格；`tile_size_m` 只许等于它，不靠缩放模型适配；
//   · 地面是**哑光手办**：ROUGHNESS 0.95 / SPECULAR 0.03 / METALLIC 0，
//     ALBEDO 钳位 0.95 —— Forward+ Glow 阈值 1.20 下地面绝不误发光；
//   · 所有观感旋钮都是 uniform（默认值只是兜底，真值写在 .tres / juice_config.json）。
//
// 性能口径（低中端机）：
//   · 大面积基础层（草地/泥土）双尺度混贴 2 次采样 + 低频 macro 变调；
//   · 局部遮罩层（岩石/石板路）**世界坐标单采** + 噪声扰动边界 —— 不做第二层细节采样。

render_mode diffuse_burley, specular_schlick_ggx;

// ---------------------------------------------------------------------------
// 贴图（全部指向 res://美术/地形纹理/）
// ---------------------------------------------------------------------------
uniform sampler2D tex_grass : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D tex_dirt : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D tex_cracked : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D tex_rock : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D tex_road : source_color, filter_linear_mipmap, repeat_enable;

// ---------------------------------------------------------------------------
// 尺度 / 模式
// ---------------------------------------------------------------------------
// 一格 = 7.0m（唯一真源：Screens/world/art/格位规格.gd）。贴图平铺周期就按它对齐，
// 棋盘格与地面纹理同频，走位时不会出现"格子压着半块草皮"的错位感。
uniform float tile_size_m = 7.0;
// 0 = 规划校场（夯土区 + 草地外缘）；1 = 战斗丘陵（草地 + 行军古道 + 岩石接地）
uniform int stage_mode = 0;

// 舞台中心（世界 XZ）与半尺寸（米）。规划模式用它算"以棋盘为中心的圆角夯土区"。
uniform vec2 stage_center = vec2(-70.4, 0.0);
uniform vec2 stage_half = vec2(22.1, 17.9);
uniform float stage_round = 4.5;
// 夯土区边缘的噪声扰动幅度 / 过渡带宽（米）
uniform float edge_noise_m = 5.0;
uniform float edge_soft_m = 9.0;
// 交界带接触压暗（-8% ~ -12%：取 0.10 是"土压草"的接缝阴影）
uniform float edge_darken = 0.10;
// 夯土区里裂纹泥的占比（0 = 纯 dirt_base，1 = 一半裂纹）
uniform float cracked_strength = 0.32;
// 入口侧石板点缀强度（规划模式，底边）
uniform float entry_road_strength = 0.55;

// ---------------------------------------------------------------------------
// 战斗丘陵（stage_mode = 1）
// ---------------------------------------------------------------------------
// 贯穿左右阵营的破损行军古道
uniform float road_strength = 0.62;
uniform float road_width = 9.0;
uniform float road_wobble = 5.5;
uniform float road_center_z = 0.0;
// 中路作战区的土斑透出量
uniform float dirt_patch_strength = 0.45;
uniform float dirt_patch_scale_m = 46.0;
// 崖壁 / 巨石脚下的岩石接地：从 |z - center| = rock_inner_m 开始铺，过渡 rock_soft_m
uniform float rock_inner_m = 26.0;
uniform float rock_soft_m = 16.0;
uniform float rock_strength = 0.85;

// ---------------------------------------------------------------------------
// 氛围外挂（零成本层次）
// ---------------------------------------------------------------------------
// 深草：低频世界噪声局部压暗 -12% ~ -18% + 极轻冷色偏
uniform float grass_deep_darken = 0.15;
uniform float grass_deep_cool = 0.55;
uniform float grass_deep_scale_m = 23.0;
// 流动云影：TIME × cloud_wind_dir 的低频滚动阴影
uniform vec2 cloud_wind_dir = vec2(0.86, 0.51);
uniform float cloud_speed_mps = 2.2;
uniform float cloud_scale_m = 56.0;
uniform float cloud_shadow_strength = 0.12;
// 边缘暗角（屏幕空间，0 = 关）
uniform float vignette_strength = 0.22;

// 基础层整体亮度 / 色调（数据侧微调，不当作"换皮"用）
uniform float albedo_gain = 1.0;
uniform vec3 ground_tint : source_color = vec3(1.0, 1.0, 1.0);
// 低频 macro variation 幅度（±6%）
uniform float macro_variation = 0.06;

varying vec3 v_world;

// ---------------------------------------------------------------------------
// 噪声（无贴图，纯 hash；够低频就行，别在这里堆 fbm 层数）
// ---------------------------------------------------------------------------
float hash12(vec2 p) {
	vec3 p3 = fract(vec3(p.xyx) * 0.1031);
	p3 += dot(p3, p3.yzx + 33.33);
	return fract((p3.x + p3.y) * p3.z);
}

float vnoise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	float a = hash12(i);
	float b = hash12(i + vec2(1.0, 0.0));
	float c = hash12(i + vec2(0.0, 1.0));
	float d = hash12(i + vec2(1.0, 1.0));
	return mix(mix(a, b, u.x), mix(c, d, u.x), u.y);
}

// 两倍频就够：地面低频层次要"慢"，高频交给贴图本身
float fbm2(vec2 p) {
	return vnoise(p) * 0.66 + vnoise(p * 2.03 + 17.0) * 0.34;
}

vec2 rot2(vec2 v, float a) {
	float c = cos(a);
	float s = sin(a);
	return vec2(v.x * c - v.y * s, v.x * s + v.y * c);
}

// 圆角矩形的有符号距离（负 = 内部）
float rounded_box(vec2 p, vec2 half_size, float r) {
	vec2 d = abs(p) - (half_size - vec2(r));
	return length(max(d, vec2(0.0))) + min(max(d.x, d.y), 0.0) - r;
}

// 双尺度混贴：同一张 base 贴图按 1.0 / 1.37 两个周期 + 旋转采样，用低频噪声做选择mask。
// 只做两次采样：大面积地面最先吃满带宽的就是"细节层叠三层"。
vec3 base_layer(sampler2D tex, vec2 w, float anti_mask) {
	vec2 uv1 = w / tile_size_m;
	vec2 uv2 = rot2(uv1 * 1.37, 0.63) + vec2(0.31, 0.77);
	vec3 a = texture(tex, uv1).rgb;
	vec3 b = texture(tex, uv2).rgb;
	return mix(a, b, anti_mask);
}

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 w = v_world.xz;
	// 抗平铺选择 mask：低频（约 5 个贴图周期）决定用哪一尺度，避免"棋盘式重复"
	float anti = smoothstep(0.35, 0.65, fbm2(w / (tile_size_m * 5.0)));
	// 世界空间低频 macro variation：±macro_variation，破掉"整片一个色"
	float macro = (fbm2(w / 131.0) - 0.5) * 2.0 * macro_variation;

	vec3 grass = base_layer(tex_grass, w, anti);
	vec3 dirt = base_layer(tex_dirt, w, 1.0 - anti);

	// —— 深草层次：低频压暗 + 极轻冷色偏（只在草地层上做，不污染夯土/石板）——
	float deep = smoothstep(0.42, 0.80, fbm2(w / grass_deep_scale_m));
	vec3 cool = vec3(0.94, 0.985, 1.035);
	grass *= mix(1.0, 1.0 - grass_deep_darken, deep);
	grass = mix(grass, grass * cool, deep * clamp(grass_deep_cool, 0.0, 1.0));
	grass *= (1.0 + macro);

	// —— 局部遮罩层：世界坐标单采 + 噪声扰动边界 ——
	float warp = (fbm2(w / 17.0) - 0.5) * 2.0;

	vec3 albedo = grass;
	float contact = 0.0;

	if (stage_mode == 0) {
		// ===== 规划校场：以棋盘为中心的圆角夯土区 =====
		float sd = rounded_box(w - stage_center, stage_half, stage_round);
		float edge_n = (fbm2(w / 11.0 + 3.7) - 0.5) * 2.0 * edge_noise_m;
		float inside = 1.0 - smoothstep(-edge_soft_m * 0.5, edge_soft_m * 0.5, sd + edge_n);
		// 交界带"土压草"的接触暗：只在过渡带里压 -8%~-12%
		contact = (1.0 - abs(inside * 2.0 - 1.0)) * edge_darken;

		// 裂纹泥只在大块夯土的内侧成片出现（阈值噪声，不做第二层采样）
		float crack = smoothstep(0.56, 0.78, fbm2(w / 9.0 + 11.3)) * cracked_strength;
		vec3 packed_dirt = mix(dirt, texture(tex_cracked, w / tile_size_m).rgb, crack);
		packed_dirt *= (1.0 + macro * 0.5);

		// 入口侧（近相机 +Z 底边）一小段石板路：宽 3.4m，噪声断口，绝不糊满整边
		float entry_z = stage_center.y + stage_half.y - 1.6;
		float entry_band = smoothstep(3.4, 1.2, abs(w.y - entry_z));
		float entry_x = smoothstep(stage_half.x * 0.72, stage_half.x * 0.10, abs(w.x - stage_center.x));
		float entry_noise = smoothstep(0.30, 0.62, fbm2(w / 7.0 + 23.1));
		float entry = entry_band * entry_x * entry_noise * entry_road_strength;
		vec3 road = texture(tex_road, w / tile_size_m).rgb;
		packed_dirt = mix(packed_dirt, road, entry);

		albedo = mix(grass, packed_dirt, inside);
		albedo *= (1.0 - contact);
	} else {
		// ===== 战斗丘陵：草地 + 中路土斑 + 贯穿行军古道 + 崖壁岩石接地 =====
		float patch = smoothstep(0.52, 0.74, fbm2(w / dirt_patch_scale_m + 5.1))
			* dirt_patch_strength;
		albedo = mix(albedo, mix(dirt, texture(tex_cracked, w / tile_size_m).rgb, 0.22), patch);

		// 古道：沿着 X 贯穿，中心线用低频噪声摆动（破损感来自噪声断口，不是画一张长条图）
		float wobble = (fbm2(w / 37.0 + 9.4) - 0.5) * 2.0 * road_wobble
			+ sin(w.x * 0.021) * road_wobble * 0.35;
		float dz = abs(w.y - (road_center_z + wobble));
		float band = 1.0 - smoothstep(road_width * 0.5, road_width * 0.5 + 3.2, dz);
		float holes = smoothstep(0.22, 0.46, fbm2(w / 6.5 + 41.7));
		float road_amt = band * mix(0.62, 1.0, holes) * road_strength;
		vec3 road = texture(tex_road, w / tile_size_m * 1.05).rgb * 0.96;
		albedo = mix(albedo, road, road_amt);
		// 古道路肩：薄薄一层压暗，路面才不会像贴纸浮在草上
		contact += (1.0 - abs(band * 2.0 - 1.0)) * 0.10 * road_strength;

		// 崖壁 / 巨石脚下：从 road 两侧往外铺 rock，世界单采 + 噪声扰动边界
		float rock_edge = abs(w.y - stage_center.y) + warp * 4.0;
		float rock_amt = smoothstep(rock_inner_m, rock_inner_m + rock_soft_m, rock_edge);
		// 外围再叠一道径向（左右两端同样收进岩石），镜头拉到边界也不露草皮断口
		float radial = length((w - stage_center) / max(stage_half, vec2(1.0)));
		rock_amt = max(rock_amt, smoothstep(1.06, 1.42, radial));
		vec3 rock = texture(tex_rock, w / (tile_size_m * 0.85)).rgb;
		albedo = mix(albedo, rock, clamp(rock_amt * rock_strength, 0.0, 1.0));
	}

	// —— 流动云影：低频滚动，默认只压 12%，绝不盖住贴图层次 ——
	vec2 cloud_uv = (w - cloud_wind_dir * TIME * cloud_speed_mps) / cloud_scale_m;
	float cloud = smoothstep(0.42, 0.78, fbm2(cloud_uv));
	albedo *= 1.0 - cloud * clamp(cloud_shadow_strength, 0.0, 0.5);

	// —— 总色调 / 亮度 / 钳位 ——
	albedo *= ground_tint * albedo_gain;
	albedo = clamp(albedo, vec3(0.0), vec3(0.95));

	// —— 屏幕空间暗角（0.22 的柔和压边，不参与光照）——
	float vd = length((SCREEN_UV - vec2(0.5)) * vec2(1.0, 0.78)) * 1.62;
	float vig = 1.0 - vignette_strength * smoothstep(0.35, 1.0, vd);
	albedo *= vig;

	ALBEDO = albedo;
	// 哑光铁律：地面永远不反光、不发金属高光、不误触发 Glow
	ROUGHNESS = 0.95;
	SPECULAR = 0.03;
	METALLIC = 0.0;
}
