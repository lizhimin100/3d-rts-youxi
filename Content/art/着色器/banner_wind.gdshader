shader_type spatial;
// 《夯土演兵场》军旗布——轻量风动（2026-12-12 Baton G-1）
//
// 只挂在 `camp_faction_banner.glb` 的独立子节点 `BannerCloth` 上：
//   · 阵营色由 `albedo_color` 传入（= ArtKit.apply_team_color 用的同一个玩家色），
//     不做第二份换色判断，所以"军旗换色 + 风动"不会互相顶掉；
//   · 顶点位移按"离旗顶的距离"加权：顶部固定（t=0 不动），底部克制微摆；
//   · 位移是**纯视觉**，不参与任何玩法/碰撞（旗帜本来就不是实体）。
//
// 旋钮（wind_strength / wind_speed）真值在 `Content/data/juice_config.json › camp_stage.banner`。
// 哑光：旗帜和地面同一套手办光照，不反光、不发光。

render_mode cull_disabled, diffuse_burley, specular_schlick_ggx;

uniform vec4 albedo_color : source_color = vec4(0.247, 0.498, 0.816, 1.0);
uniform sampler2D cloth_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform bool use_cloth_tex = false;
// 由运行时按网格 AABB 写入：旗顶 y / 旗面高度（米）。缺省值只是兜底。
uniform float cloth_top_y = 2.0;
uniform float cloth_height = 2.0;
uniform float wind_strength = 0.10;
uniform float wind_speed = 1.7;

void vertex() {
	float t = clamp((cloth_top_y - VERTEX.y) / max(cloth_height, 0.001), 0.0, 1.0);
	// 二次方加权：越靠下摆动越大，靠顶完全不动（旗杆处不会撕裂）
	float w = t * t;
	float phase = TIME * wind_speed;
	float sway_x = sin(phase + VERTEX.x * 1.7 + VERTEX.y * 0.6) * 0.55
		+ sin(phase * 1.73 + VERTEX.z * 2.3) * 0.45;
	float sway_z = cos(phase * 0.91 + VERTEX.x * 1.3) * 0.60;
	VERTEX.x += sway_x * wind_strength * w;
	VERTEX.z += sway_z * wind_strength * w;
}

void fragment() {
	vec3 tex = use_cloth_tex ? texture(cloth_tex, UV).rgb : vec3(1.0);
	ALBEDO = clamp(albedo_color.rgb * tex, vec3(0.0), vec3(0.95));
	ROUGHNESS = 0.93;
	SPECULAR = 0.03;
	METALLIC = 0.0;
}
