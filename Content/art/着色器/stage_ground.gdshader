shader_type spatial;
// 《原岛崛起》舞台地面着色器 v2 —— ENV_ART_REFORGE_01（2026-12-25）
//
// 来源：迁移自 G01A 交付的 Field.gdshader（world XZ UV + sRGB Base + 线性 ORM：G=粗糙度），
// 落到**原生平面地面**（演兵场 / 战场丘陵 的 PlaneMesh，Y=0），不使用 Field.glb。
//
// 三层无缝 PBR：Grass（主草）/ Dry（裸土·古道·夯土）/ Wet（低地湿土）。
//   · 抗平铺：每层双频世界采样（1.0× 与 1.37× 周期、旋转解相关、低频 mask 选层）
//             + 低频反照率扰动（macro_variation_strength）—— 55° 俯视也不出格纹；
//   · 遮罩：stage_mode=0 规划营地 → 7m 格位夯土 pad + 中线/南入口土路 + 外缘低地湿土；
//           stage_mode=1 战斗丘陵 → 伪坡地裸土（只在外翼，中央作战带保持安静）
//             + 破损行军古道 + 崖脚裸土 + 外圈低地湿土；
//   · 校准：grass_val_mult / grass_sat_mult 压低草层亮度与饱和；
//           roughness_floor 把 Wet 的 0.46 粗糙度抬到哑光档（不出现湿塑料高光）；
//           albedo 钳位 ≤ 0.95（Glow 阈值 1.20+ 下地面绝不误发光）。
//
// 尺度真源仍是 tile_size_m = 7.0（一格 7m，P0-8）；tex_tile_m = 4.0 是贴图自身的平铺周期（4m 样面）。

render_mode diffuse_burley, specular_schlick_ggx;

// ---------------------------------------------------------------------------
// G01A 地表 PBR（Albedo 带 source_color 自动 sRGB→linear；ORM 线性读 G=粗糙度）
// ---------------------------------------------------------------------------
uniform sampler2D tex_grass_base : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D tex_grass_orm : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D tex_dry_base : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D tex_dry_orm : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D tex_wet_base : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D tex_wet_orm : filter_linear_mipmap_anisotropic, repeat_enable;

// ---------------------------------------------------------------------------
// 尺度 / 模式
// ---------------------------------------------------------------------------
uniform float tile_size_m = 7.0;
uniform float tex_tile_m = 4.0;
// 0 = 规划营地（九格夯土）；1 = 战斗丘陵（草地 + 古道 + 裸土）
uniform int stage_mode = 0;
uniform vec2 stage_center = vec2(-70.4, 0.0);
uniform vec2 stage_half = vec2(22.1, 17.9);
uniform float stage_round = 4.5;

// ---------------------------------------------------------------------------
// 观感调参（真值在 .tres / juice_config.json / stage presets；此处只是缺省兜底）
// ---------------------------------------------------------------------------
uniform float grass_val_mult = 0.52;
uniform float grass_sat_mult = 0.92;
uniform float dry_val_mult = 0.44;
uniform float dry_sat_mult = 0.86;
uniform float wet_val_mult = 0.38;
uniform float wet_sat_mult = 0.90;
uniform float macro_variation_strength = 0.12;
uniform float dry_slope_threshold = 0.42;
uniform float roughness_bias = 0.0;
uniform float roughness_floor = 0.74;
uniform float wet_edge_strength = 0.75;
uniform float dry_blend_softness = 0.20;
uniform float camp_pad_strength = 0.88;
uniform float camp_path_strength = 0.70;
uniform float camp_row_offset_m = 4.15;
uniform float camp_pitch_m = 8.3;
uniform float edge_noise_m = 5.0;
uniform float edge_soft_m = 9.0;
uniform float edge_darken = 0.10;
uniform float road_strength = 0.55;
uniform float road_width = 7.5;
uniform float road_wobble = 5.5;
uniform float road_center_z = 0.0;
uniform float dirt_patch_strength = 0.25;
uniform float dirt_patch_scale_m = 46.0;
uniform float rock_inner_m = 24.0;
uniform float rock_soft_m = 16.0;
uniform float rock_strength = 0.75;
uniform float grass_deep_darken = 0.15;
uniform float grass_deep_scale_m = 23.0;
uniform vec2 cloud_wind_dir = vec2(0.86, 0.51);
uniform float cloud_speed_mps = 2.2;
uniform float cloud_scale_m = 56.0;
uniform float cloud_shadow_strength = 0.12;
uniform float vignette_strength = 0.22;
uniform float albedo_gain = 1.0;
uniform vec3 ground_tint : source_color = vec3(1.0, 1.0, 1.0);

varying vec3 v_world;

// ---------------------------------------------------------------------------
// 噪声（纯 hash，低频，不堆 fbm 层数）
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

float fbm2(vec2 p) {
	return vnoise(p) * 0.66 + vnoise(p * 2.03 + 17.0) * 0.34;
}

vec2 rot2(vec2 v, float a) {
	float c = cos(a);
	float s = sin(a);
	return vec2(v.x * c - v.y * s, v.x * s + v.y * c);
}

// 圆角矩形有符号距离（负 = 内部）
float rounded_box(vec2 p, vec2 half_size, float r) {
	vec2 d = abs(p) - (half_size - vec2(r));
	return length(max(d, vec2(0.0))) + min(max(d.x, d.y), 0.0) - r;
}

// 双频世界采样：macro = 1.0× 周期（旋转 angle），micro = 1.37× 周期（再转 0.63rad），
// 由低频 anti mask 选层 —— 两个不可公度周期叠加，消灭规则平铺格。
vec3 layer_base(sampler2D tex, vec2 w, float period, float anti, float angle) {
	vec2 uv_macro = rot2(w / period, angle);
	vec2 uv_micro = rot2(w / (period * 1.37), angle + 0.63) + vec2(0.37, 0.71);
	vec3 a = texture(tex, uv_macro).rgb;
	vec3 b = texture(tex, uv_micro).rgb;
	return mix(a, b, anti);
}

// 粗糙度只取一层（变化慢，省采样）；仍是线性 ORM 的 G 通道
float layer_rough(sampler2D orm, vec2 w, float period, float anti, float angle) {
	vec2 uv_macro = rot2(w / period, angle);
	vec2 uv_micro = rot2(w / (period * 1.37), angle + 0.63) + vec2(0.37, 0.71);
	return mix(texture(orm, uv_macro).g, texture(orm, uv_micro).g, anti);
}

vec3 grade(vec3 c, float val, float sat) {
	float l = dot(c, vec3(0.2126, 0.7152, 0.0722));
	return mix(vec3(l), c, sat) * val;
}

// 伪坡地高度（只作遮罩，不是真实地形；作战区仍然 Y=0 绝对平整）
float pseudo_h(vec2 p) {
	return fbm2(p / 54.0) * 0.62 + fbm2(p / 21.0 + 5.3) * 0.38;
}

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

uniform vec2 table_center;
uniform vec2 table_half;
void fragment() {
	vec2 w = v_world.xz;
	float warp = (fbm2(w / 17.0) - 0.5) * 2.0;
	float radial = length((w - stage_center) / max(stage_half, vec2(1.0)));

	// ------------------------------------------------------------------
	// 1) 三套 PBR 层（双频抗平铺）
	// ------------------------------------------------------------------
	float anti_g = smoothstep(0.30, 0.70, fbm2(w / (tile_size_m * 5.2) + 11.7));
	float anti_d = smoothstep(0.30, 0.70, fbm2(w / (tile_size_m * 4.1) + 41.3));
	float anti_w = smoothstep(0.30, 0.70, fbm2(w / (tile_size_m * 4.6) + 67.9));

	vec3 grass = layer_base(tex_grass_base, w, tex_tile_m, anti_g, 0.0);
	grass = grade(grass, grass_val_mult, grass_sat_mult);
	float grass_r = layer_rough(tex_grass_orm, w, tex_tile_m, anti_g, 0.0);

	vec3 dry = layer_base(tex_dry_base, w, tex_tile_m * 1.08, anti_d, 1.05);
	dry = grade(dry, dry_val_mult, dry_sat_mult);
	float dry_r = layer_rough(tex_dry_orm, w, tex_tile_m * 1.08, anti_d, 1.05);

	vec3 wet = layer_base(tex_wet_base, w, tex_tile_m * 0.92, anti_w, 2.10);
	// 湿土压一档明度，读成"深色低地"而不是一块亮褐斑
	wet = grade(wet, wet_val_mult, wet_sat_mult);
	float wet_r = layer_rough(tex_wet_orm, w, tex_tile_m * 0.92, anti_w, 2.10);

	// ------------------------------------------------------------------
	// 2) 低频反照率破格（双尺度）+ 深草压暗
	// ------------------------------------------------------------------
	float brk = ((fbm2(w / (tile_size_m * 15.0) + 3.1) - 0.5) * 1.30
		+ (fbm2(w / (tile_size_m * 5.0) + 17.3) - 0.5) * 0.70) * macro_variation_strength;
	grass *= 1.0 + brk;
	dry *= 1.0 + brk * 0.80;
	wet *= 1.0 + brk * 0.55;

	float deep = smoothstep(0.42, 0.80, fbm2(w / grass_deep_scale_m));
	grass *= mix(1.0, 1.0 - grass_deep_darken, deep);
	grass = mix(grass, grass * vec3(0.94, 0.985, 1.035), deep * 0.55);

	vec3 albedo = grass;
	float rough = grass_r;
	float contact = 0.0;

	if (stage_mode == 0) {
		// ==============================================================
		// 规划营地：九格（7m 格位 / 8.3m 节距 / 上 5 下 4 错位）夯土 pad
		//           + 中线横向土路 + 南入口纵向土路 + 外缘低地湿土
		// ==============================================================
		vec2 l = w - stage_center;
		float tile_half = tile_size_m * 0.5;
		float pitch = max(camp_pitch_m, tile_size_m + 0.1);
		bool top_row = l.y < 0.0;
		float col_x;
		if (top_row) {
			col_x = clamp(floor(l.x / pitch + 0.5), -2.0, 2.0) * pitch;
		} else {
			col_x = (clamp(floor(l.x / pitch), -2.0, 1.0) + 0.5) * pitch;
		}
		vec2 pc = vec2(col_x, (top_row ? -1.0 : 1.0) * abs(camp_row_offset_m));
		float sd_cell = rounded_box(l - pc, vec2(tile_half), 1.15);
		float cell_n = (fbm2(w / 8.5 + 7.7) - 0.5) * 2.0 * 1.35;
		float soft = max(dry_blend_softness * 6.0, 0.3);
		float pad = 1.0 - smoothstep(-soft, soft, sd_cell + cell_n);
		// 行带之外不铺 pad（防止 clamp 列把 pad 拖到棋盘外）
		float row_band = 1.0 - smoothstep(abs(camp_row_offset_m) + tile_half + 2.0,
			abs(camp_row_offset_m) + tile_half + 6.0, abs(l.y));
		pad *= row_band * camp_pad_strength;

		// 中线横向土路（两行之间）与南入口纵向土路（穿过下排中间空档）
		float lane_h = 1.0 - smoothstep(1.5, 3.2, abs(l.y + warp * 0.9));
		lane_h *= 1.0 - smoothstep(stage_half.x - 5.0, stage_half.x + 1.0, abs(l.x));
		float lane_v = 1.0 - smoothstep(1.4, 3.0, abs(l.x + warp * 1.1));
		lane_v *= smoothstep(0.2, 2.4, l.y) * (1.0 - smoothstep(stage_half.y - 1.0, stage_half.y + 7.0, l.y));
		float path_n = smoothstep(0.26, 0.64, fbm2(w / 5.6 + 23.1));
		float path = clamp(max(lane_h, lane_v), 0.0, 1.0)
			* mix(0.55, 1.0, path_n) * camp_path_strength;

		float dry_amt = clamp(max(pad, path), 0.0, 1.0);
		// 土压草接触暗：只在 pad 边缘环带
		contact += (pad * (1.0 - pad)) * 4.0 * edge_darken;
		// 外缘低地 → 湿土（营地四周 9 格区之外）
		float wet_amt = smoothstep(0.82, 1.15, radial + warp * 0.10)
			* wet_edge_strength * (0.55 + 0.45 * fbm2(w / 19.0 + 4.4));

		albedo = mix(grass, dry, dry_amt);
		rough = mix(rough, dry_r, dry_amt);
		albedo = mix(albedo, wet, clamp(wet_amt, 0.0, 1.0));
		rough = mix(rough, wet_r, clamp(wet_amt, 0.0, 1.0));
	} else {
		// ==============================================================
		// 战斗丘陵：中央作战带 = 干净草地；外翼/崖脚 = 裸土 + 坡地裸土 + 湿土低地
		// ==============================================================
		// ① 坡地裸土：伪坡地梯度只在 |z| 远离中路的外翼出现
		float h0 = pseudo_h(w);
		float hx = pseudo_h(w + vec2(1.8, 0.0));
		float hz = pseudo_h(w + vec2(0.0, 1.8));
		float slope = clamp(length(vec2(hx - h0, hz - h0)) * 7.0, 0.0, 1.0);
		float flank = smoothstep(9.0, 25.0, abs(w.y - stage_center.y));
		float dry_slope = smoothstep(dry_slope_threshold, dry_slope_threshold + 0.20, slope) * flank;

		// ② 中路土斑（克制：只在中央带零星透出）
		float patch = smoothstep(0.56, 0.78, fbm2(w / dirt_patch_scale_m + 5.1))
			* dirt_patch_strength;

		// ③ 破损行军古道（沿 X 贯穿，低频摆动 + 噪声断口）
		float wobble = (fbm2(w / 37.0 + 9.4) - 0.5) * 2.0 * road_wobble
			+ sin(w.x * 0.021) * road_wobble * 0.35;
		float dz = abs(w.y - (road_center_z + wobble));
		float band = 1.0 - smoothstep(road_width * 0.5, road_width * 0.5 + 2.4, dz);
		float holes = smoothstep(0.28, 0.56, fbm2(w / 6.5 + 41.7));
		float road_amt = band * mix(0.58, 1.0, holes) * road_strength;
		contact += (1.0 - abs(band * 2.0 - 1.0)) * 0.09 * road_strength;

		// ④ 崖脚 / 外圈裸土接地
		float rock_edge = abs(w.y - stage_center.y) + warp * 4.0;
		float rock_amt = smoothstep(rock_inner_m, rock_inner_m + rock_soft_m, rock_edge);
		rock_amt = max(rock_amt, smoothstep(1.06, 1.42, radial + warp * 0.06));

		float dry_amt = clamp(max(max(dry_slope, patch), max(road_amt, rock_amt * rock_strength)),
			0.0, 1.0);

		// ⑤ 低地湿土：外圈 + 外翼低洼噪声斑
		float wet_far = smoothstep(1.24, 1.58, radial + warp * 0.08);
		float wet_pocket = smoothstep(0.58, 0.80, fbm2(w / 24.0 + 13.1))
			* smoothstep(1.02, 1.30, radial);
		float wet_amt = clamp(max(wet_far, wet_pocket * 0.85), 0.0, 1.0)
			* wet_edge_strength * (0.60 + 0.40 * fbm2(w / 21.0 + 4.4));

		albedo = mix(grass, dry, dry_amt);
		rough = mix(rough, dry_r, dry_amt);
		albedo = mix(albedo, wet, clamp(wet_amt, 0.0, 1.0));
		rough = mix(rough, wet_r, clamp(wet_amt, 0.0, 1.0));
	}

	// ------------------------------------------------------------------
	// 3) 接触暗 / 流动云影 / 总色调 / 钳位 / 暗角
	// ------------------------------------------------------------------
	albedo *= 1.0 - contact;
	vec2 cloud_uv = (w - cloud_wind_dir * TIME * cloud_speed_mps) / cloud_scale_m;
	float cloud = smoothstep(0.42, 0.78, fbm2(cloud_uv));
	albedo *= 1.0 - cloud * clamp(cloud_shadow_strength, 0.0, 0.5);

	albedo *= ground_tint * albedo_gain;
	albedo = clamp(albedo, vec3(0.0), vec3(0.95));

	float vd = length((SCREEN_UV - vec2(0.5)) * vec2(1.0, 0.78)) * 1.62;
	float vig = 1.0 - vignette_strength * smoothstep(0.35, 1.0, vd);
	albedo *= vig;

	// 暗木桌面，边缘压暗。保留原地表的碎石细节和云影。
	vec2 q = w - (stage_mode == 0 ? table_center : stage_center);
	vec2 edge = abs(q) - (stage_mode == 0 ? table_half : vec2(stage_half.x+2.3,9.6));
	float border = max(edge.x,edge.y);
	float grain = fbm2(w * vec2(0.24,5.2));
	float stone = fbm2(w*2.1);
	float lum = dot(albedo,vec3(.26,.63,.11));
	if(stage_mode == 0){
		albedo = mix(albedo*vec3(.43,.60,.63),vec3(.12,.18,.09)*lum,0.25);
	} else {
		float road = 1.0-smoothstep(3.6,8.7,abs(q.y)+stone*1.6);
		albedo = mix(vec3(.047,.088,.062),vec3(.166,.138,.114),road)*(.55+lum);
		vec2 paver = q*vec2(.69,1.24);
		paver.x += .5*mod(floor(paver.y),2.);
		vec2 groove = abs(fract(paver)-.5);
		albedo *= 1.-.21*smoothstep(.451,.5,max(groove.x,groove.y))*smoothstep(.35,.76,grain)*road;
		float crest = abs(length(q)-3.6);
		albedo += vec3(.055,.036,.012)*(1.-smoothstep(.02,.08,crest));
	}
	albedo *= (.68+.64*stone)*(1.-.47*smoothstep(-1.6,0.,border));
	vec3 timber = vec3(.066,.033,.023)*(.38+grain)*(.42+.58*lum);
	float moss = smoothstep(.29,.65,stone*.33+fbm2(w*.27)*.67);
	float grove = 1.-smoothstep(1.0,5.2,border);
	if(stage_mode==0 && q.y<0.) grove=max(grove,.83);
	timber = mix(timber,vec3(.026,.062,.032)*(.4+stone),grove*(.38+.62*moss));
	albedo = mix(albedo,timber,smoothstep(-.15,.18,border));
	ALBEDO = albedo;
	// 地面哑光：粗糙度抬到 floor 以上（Wet 的 0.46 也不出现塑料反光）、低镜面、零金属
	ROUGHNESS = clamp(rough + roughness_bias, roughness_floor, 1.0);
	SPECULAR = 0.04;
	METALLIC = 0.0;
}
