shader_type spatial;
// G01A 草丛合批材质 —— 双面叶片 + 顶点色 + 轻微风摆（ENV_ART_REFORGE_01）
// 用于 EnvGrassField 的 MultiMeshInstance3D（material_override）。
// 纪律：
//   · ALBEDO 只读顶点色 × tint × value_mult（草簇不带贴图，零额外采样）；
//   · 哑光：ROUGHNESS 0.95 / SPECULAR 0.03 / 不写 METALLIC —— 避免小叶片高光闪点；
//   · 风摆只动顶点（h² 权重，叶根不动 → 草根永远扎在地里）；strength 极小，策略视角是"微风"。

render_mode cull_disabled, diffuse_burley, specular_disabled;

uniform float wind_strength = 0.05;
uniform float wind_speed = 1.3;
uniform float sway_height = 0.5;
uniform vec3 tint : source_color = vec3(1.0);
uniform float value_mult = 0.94;

void vertex() {
	vec3 w = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	float h = clamp(VERTEX.y / max(sway_height, 0.05), 0.0, 1.0);
	float phase = w.x * 0.42 + w.z * 0.31 + TIME * wind_speed;
	float k = wind_strength * h * h;
	VERTEX.x += sin(phase) * k;
	VERTEX.z += cos(phase * 0.83) * k * 0.6;
}

void fragment() {
	ALBEDO = clamp(COLOR.rgb * tint * value_mult, vec3(0.0), vec3(0.95));
	ROUGHNESS = 0.95;
	SPECULAR = 0.03;
}
