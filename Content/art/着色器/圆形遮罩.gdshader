// 圆形 Alpha 遮罩（2026-12-13 BATON_H1）
//
// 用途：敌人头像统一裁成**圆形**，任何尺寸的图标都绝不会溢出圆框。
//   · TextureRect 必须自己把 stretch_mode 设成 KEEP_ASPECT_CENTERED / KEEP_ASPECT_COVERED；
//   · 本 shader 只做一件事：按 UV 到中心的距离把圆外的 alpha 抹掉（边缘 softness 抗锯齿）；
//   · 不取样第二张遮罩贴图、不改颜色，只乘 alpha —— 轻量、低端机也能跑。
shader_type canvas_item;
render_mode unshaded;

// 边缘柔化宽度（UV 单位；0 = 硬切圆，0.01 ≈ 1.5px @156px 头像）
uniform float softness : hint_range(0.0, 0.2) = 0.008;
// 圆形半径系数（1.0 = 贴满短边；<1 留一圈内缩）
uniform float inner_scale : hint_range(0.6, 1.0) = 1.0;

void fragment() {
	// Godot 4 的 canvas_item `COLOR` 初值 = 贴图 × 顶点色 × modulate，
	// 这里只把圆外的 alpha 抹掉，颜色与 modulate（阵亡压暗）原样保留。
	vec2 d = UV - vec2(0.5);
	float r = length(d) / max(inner_scale, 0.001);
	float mask = 1.0 - smoothstep(0.5 - softness, 0.5, r);
	COLOR.a *= mask;
}
