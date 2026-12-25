class_name StageVariantConfig
extends Resource
## 职责：**舞台变体**（2026-12-12 G-2；2026-12-25 ENV_ART_REFORGE_01 换池）——
##       一个主题下的一份"天气/时辰/地貌"覆盖值。
## 属于：Screens/world/stage（纯数据；Godot Inspector 里直接手调，代码只读）
##
## 一个主题挂 1 个主体 + N 个变体：本文件就是变体那 N 份。
##   · hills_sunny    主体 · 晴朗山谷（正午暖白、通透阴影）—— 本单唯一重校对象
##   · hills_pass     变体 A · 隘口狭道（黄昏低角金橙、拉长阴影）
##   · hills_ruins    变体 B · 遗迹高地（清晨冷青薄雾）
##   · hills_overcast 变体 C · 阴云密林（冷灰漫射、树木 1.7 倍加密）
## 注：pass / ruins / overcast 只做字段迁移（删旧崖壁/灌木/遗迹计数，换新池计数），
##     光照/雾/配色数值原样保留，不属本单验收范围。
##
## 纪律：
##   · 只声明字段，不做任何判断；播放逻辑在 `战场丘陵.gd` / `战役环境.gd`；
##   · `to_look()` 输出与 `battle.json › map.look` **同一形状**的字典 —— 战役环境.gd 零改动；
##   · 中文只写在注释里，字段值全是 ASCII（i18n 预算：新文件 0 处中文字面量）。

@export var variant_id: String = ""
@export_multiline var note: String = ""
## 本变体挂在哪个主题下（地表材质 + 摆件池都从主题读）。
@export var theme: StageThemeConfig = null

@export_group("light")
@export var sun_pitch_deg: float = -52.0
@export var sun_yaw_deg: float = -34.0
@export var sun_color: Color = Color("#FFE9C9")
@export var sun_energy: float = 1.24
@export var sun_shadow: bool = true
@export var sun_shadow_blur: float = 1.15
@export var sun_angular_distance: float = 0.8
@export var sun_shadow_max_distance: float = 180.0
@export var sun_shadow_bias: float = 0.035
@export var sun_shadow_normal_bias: float = 1.15
@export var fill_color: Color = Color("#A8B8CC")
@export var fill_energy: float = 0.42
@export var fill_pitch_deg: float = -30.0
@export var fill_yaw_deg: float = 150.0

@export_group("environment")
@export var sky_top: Color = Color("#6E9BCB")
@export var sky_horizon: Color = Color("#DCE4E6")
@export var sky_ground: Color = Color("#8C8676")
@export var sky_energy: float = 0.9
@export var ambient_color: Color = Color("#BFD0DF")
@export var ambient_energy: float = 0.62
@export var tonemap_mode: String = "aces"
@export var exposure: float = 1.0
@export var contrast: float = 1.05
@export var saturation: float = 1.04
@export var fog_enabled: bool = true
@export var fog_light_color: Color = Color("#C8D4DC")
@export var fog_density: float = 1.0
@export var fog_begin: float = 90.0
@export var fog_end: float = 260.0
@export var fog_curve: float = 1.5
## 雾的浓度倍率（0 = 无雾压暗；1 = 保持模板）。远景薄雾靠它加厚，战区永远不吃雾。
@export var fog_strength: float = 1.0

@export_group("ground")
## 流动云影强度（主体 0.12 / 隘口 0.14 / 遗迹 0.10 / 阴云 0.22）。
@export var cloud_shadow_strength: float = 0.12
## 贯穿左右阵营的破损行军古道（Dry 夯土）。
@export var road_strength: float = 0.55
@export var road_width: float = 7.5
## 崖脚 / 外圈裸土接地的起始距离（= 着色器 rock_inner_m，米）。越小崖脚越"土石"。
@export var rock_ring_start: float = 22.0
@export var rock_strength: float = 0.78
## 屏幕空间暗角。
@export var vignette_strength: float = 0.22
## 中路作战区土斑透出量（0 = 纯草）。
@export var dirt_patch_strength: float = 0.22
@export var albedo_gain: float = 1.0
## 整块地面的色调（乘在底色上）：青绿丘陵要"绿中带灰"，不是荧光草皮。
@export var ground_tint: Color = Color(1.0, 1.0, 1.0)
## 深草压暗（阴云变体要"加重深草阴影"）。
@export var grass_deep_darken: float = 0.15
## 草层明度 / 饱和校准（G01A Grass_Base 原图偏亮偏黄，必须压）。
@export var grass_val_mult: float = 0.55
@export var grass_sat_mult: float = 0.86
## 伪坡地裸土阈值（外翼才有坡；中央作战带保持干净草地）。
@export var dry_slope_threshold: float = 0.42
## 低频反照率破格幅度（抗平铺）。
@export var macro_variation_strength: float = 0.09
## 粗糙度偏移（正值更哑光）。
@export var roughness_bias: float = 0.0
## 外圈低地湿土强度。
@export var wet_edge_strength: float = 0.75

@export_group("props")
## 树密度倍率（阴云 1.7；晴朗 1.0）。
@export var tree_density: float = 1.0
## 树簇基准数量（F00C Oak/Fir；再乘 tree_density）。
@export var tree_count: int = 16
## 树全局缩放倍率（制作人旋钮：F00C 原高 6.18~6.95m，基准 0.60~0.82）。
@export var tree_scale_mult: float = 1.0
## 大型露头数（R01A 组合 Crown/Strike/Shoal 与 ROCK_B 交替排在外圈）。
@export var outcrop_count: int = 9
## 单体岩数（ROCK_A / ROCK_C）。
@export var rock_count: int = 14
## 低矮碎石数（Chip / Flake，岩脚与营缘）。
@export var pebble_count: int = 22
## 草丛密度倍率（G01A MultiMesh）。
@export var grass_density: float = 1.0
@export var grass_base_count: int = 900
@export var grass_cluster_count: int = 10
## 撒点种子（同变体同种子 = 完全确定；换种子只换摆位，不改任何数值）。
@export var scatter_seed: int = 20261212
## 围合半径：露头/岩环相对两条部署线与战场纵深的外扩（米）。
@export var ring_back_m: float = 18.0
@export var ring_front_m: float = 18.0
@export var ring_side_m: float = 16.0
## 树簇环：在露头环之外再外扩（米）。
@export var tree_ring_back_m: float = 28.0
@export var tree_ring_front_m: float = 28.0
@export var tree_ring_side_m: float = 22.0


## 输出与 `battle.json › map.look` 同形状的字典（战役环境.gd 直接吃，零改动）。
## `post`（SSAO / Glow）不在变体里 —— 那是全项目共享的 PC 高品质档，由调用方合进来。
func to_look() -> Dictionary:
	return {
		"sky": {
			"top": sky_top.to_html(false),
			"horizon": sky_horizon.to_html(false),
			"ground": sky_ground.to_html(false),
			"energy": sky_energy,
		},
		"ambient": {
			"color": ambient_color.to_html(false),
			"energy": ambient_energy,
		},
		"tonemap": {
			"mode": tonemap_mode,
			"exposure": exposure,
			"white": 1.0,
			"contrast": contrast,
			"saturation": saturation,
		},
		"fog": {
			"mode": "depth",
			"color": fog_light_color.to_html(false),
			"begin": fog_begin,
			"end": fog_end,
			"curve": fog_curve,
			"density": fog_density,
			"enabled": fog_enabled,
			"strength": fog_strength,
		},
		"sun": {
			"pitch_deg": sun_pitch_deg,
			"yaw_deg": sun_yaw_deg,
			"color": sun_color.to_html(false),
			"energy": sun_energy,
			"shadow": sun_shadow,
			"shadow_blur": sun_shadow_blur,
			"angular_distance": sun_angular_distance,
			"shadow_max_distance": sun_shadow_max_distance,
			"shadow_bias": sun_shadow_bias,
			"shadow_normal_bias": sun_shadow_normal_bias,
		},
		"fill": {
			"pitch_deg": fill_pitch_deg,
			"yaw_deg": fill_yaw_deg,
			"color": fill_color.to_html(false),
			"energy": fill_energy,
		},
	}


## 地面着色器覆盖项（只列本变体真的声明过的 uniform；缺省项保持模板值）。
func ground_uniforms() -> Dictionary:
	return {
		"cloud_shadow_strength": cloud_shadow_strength,
		"road_strength": road_strength,
		"road_width": road_width,
		"rock_inner_m": rock_ring_start,
		"rock_strength": rock_strength,
		"vignette_strength": vignette_strength,
		"dirt_patch_strength": dirt_patch_strength,
		"albedo_gain": albedo_gain,
		"ground_tint": ground_tint,
		"grass_deep_darken": grass_deep_darken,
		"grass_val_mult": grass_val_mult,
		"grass_sat_mult": grass_sat_mult,
		"dry_slope_threshold": dry_slope_threshold,
		"macro_variation_strength": macro_variation_strength,
		"roughness_bias": roughness_bias,
		"wet_edge_strength": wet_edge_strength,
	}


## 探针（截图 / 自检读运行时真值，不读资源字段）。
func probe() -> String:
	return "variant=%s theme=%s road=%.2f width=%.1f rock_in=%.0f cloud=%.2f vig=%.2f tree=%.2f" % [
		variant_id, theme.theme_id if theme != null else "-",
		road_strength, road_width, rock_ring_start, cloud_shadow_strength,
		vignette_strength, tree_density]
