shader_type canvas_item;
// 职责：BATON_H2 升级演出的"背景微虚焦"（只做观感，不参与任何规则）。
// 用法：全屏 ColorRect + BackBufferCopy(VIEWPORT)；半径 / 采样数 / 压暗全部由脚本从
// Content/data/juice_config.json 的 card_upgrade_effect 段注入，shader 内不写死观感数值。

uniform sampler2D screen_texture : hint_screen_texture, filter_linear_mipmap;
uniform float blur_radius_px = 2.4;
uniform int blur_samples = 8;
uniform float dim_amount = 0.0;

void fragment() {
	vec2 uv = SCREEN_UV;
	vec2 step_px = SCREEN_PIXEL_SIZE * blur_radius_px;
	vec4 acc = vec4(0.0);
	int n = max(blur_samples, 1);
	for (int i = 0; i < 8; i++) {
		if (i >= n) {
			break;
		}
		float ang = (float(i) / float(n)) * 6.2831853;
		acc += texture(screen_texture, uv + vec2(cos(ang), sin(ang)) * step_px);
	}
	vec3 blurred = acc.rgb / float(n);
	COLOR = vec4(blurred * (1.0 - dim_amount), 1.0);
}
