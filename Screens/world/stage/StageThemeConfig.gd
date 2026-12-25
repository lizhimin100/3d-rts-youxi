class_name StageThemeConfig
extends Resource
## 职责：**战场主题**（2026-12-12 G-2；2026-12-25 ENV_ART_REFORGE_01 环境重铸）——
##       一块大地的"地面 PBR 三件套 + 岩石池 + 树池 + 草丛池"。
## 属于：Screens/world/stage（纯数据；Godot Inspector 里直接手调，代码只读）
##
## 分层原因（为什么不把主题和变体塞进一份资源）：
##   · 主题（`hills`）= 青绿丘陵这一套地表与道具池 —— 荒野 / 雪原 / 火山 / 港口各自一份；
##   · 变体（`hills_sunny` / `hills_pass` / `hills_ruins` / `hills_overcast`）= 同一主题下的
##     **光照 + 雾 + 地面uniform + 撒点密度** 四组覆盖值；
##   · 换主题只换这一份，四套变体的光雾不用重调；换一种天气只换变体，材质与道具池不动。
##
## 2026-12-25 换池（ENV_ART_REFORGE_01，全部指向 res://美术/环境重铸01/）：
##   · 地面 = Grass/Dry/Wet × Base(sRGB) + ORM(线性 G=粗糙度) → stage_ground.gdshader（stage_mode=1）；
##   · 岩石 = R01A：ROCK_A/B/C + Chip/Flake + 组合露头 Crown/Strike/Shoal；
##   · 树木 = F00C：Oak / Fir；草丛 = G01A 五变体（MultiMesh 合批）。
## 旧 `美术/地形纹理/*` 与 `美术/装饰品/丘陵/*.glb` 不再被本主题引用（文件保留作回滚点）。
##
## 纪律：
##   · 本文件零规则、零数值判断：只声明可序列化字段；
##   · 地面材质必须指向 `stage_ground.gdshader`（6 张 PBR 贴图的唯一挂载点）；
##   · 中文只写在注释里，字段值全是 ASCII（i18n 预算：新文件 0 处中文字面量）。

@export var theme_id: String = ""
@export_multiline var note: String = ""

@export_group("ground_pbr")
## 地面材质模板（`stage_ground.gdshader` 的 ShaderMaterial）。运行时被 duplicate(true)
## 后再按变体覆盖 uniform —— 模板本身永远不被就地改脏。
@export var ground_material: ShaderMaterial = null
## G01A 地表三层 PBR：Grass（主草）/ Dry（裸土·古道）/ Wet（低地湿土），各 Base + ORM。
## 主题级唯一真值：变体不重复引用贴图，只改强度。
@export var tex_grass_base: Texture2D = null
@export var tex_grass_orm: Texture2D = null
@export var tex_dry_base: Texture2D = null
@export var tex_dry_orm: Texture2D = null
@export var tex_wet_base: Texture2D = null
@export var tex_wet_orm: Texture2D = null
## 贴图平铺周期（米）。唯一真源 = 7m 单格，禁止靠缩放模型适配（P0-8）。
@export var tile_size_m: float = 7.0
## 贴图自身平铺周期（4m 样面）。
@export var tex_tile_m: float = 4.0

@export_group("rocks_r01a")
## R01A 岩石池：原点=地面，模型自带负 Y 埋入（0.19~0.31m）。
@export var prop_rock_large: PackedScene = null       # ROCK_B 2.38m
@export var prop_rock_medium: PackedScene = null      # ROCK_C 1.36m
@export var prop_rock_small: PackedScene = null       # ROCK_A 0.83m
@export var prop_rock_chip: PackedScene = null        # Chip 0.38m
@export var prop_rock_flake: PackedScene = null       # Flake 0.23m
@export var prop_rock_outcrop_a: PackedScene = null   # Crown 组合露头
@export var prop_rock_outcrop_b: PackedScene = null   # Strike 组合露头
@export var prop_rock_outcrop_c: PackedScene = null   # Shoal 组合露头

@export_group("trees_f00c")
@export var prop_tree_oak: PackedScene = null
@export var prop_tree_fir: PackedScene = null

@export_group("grass_g01a")
## 五变体：Fan / Clover / Rush / Oat / Star（顺序对应 EnvGrassField.VARIANT_WEIGHT）。
@export var grass_variants: Array[PackedScene] = []


## 6 张 PBR 贴图是否齐全（自检/截图探针读它；缺一张就说明材质链断了）。
func texture_count() -> int:
	var n := 0
	for t in [tex_grass_base, tex_grass_orm, tex_dry_base, tex_dry_orm,
			tex_wet_base, tex_wet_orm]:
		if t != null:
			n += 1
	return n


## 摆件池里实际有货的件数（缺模型时探针会掉下来，不静默通过）。
func prop_count() -> int:
	var n := 0
	for p in [prop_rock_large, prop_rock_medium, prop_rock_small, prop_rock_chip,
			prop_rock_flake, prop_rock_outcrop_a, prop_rock_outcrop_b, prop_rock_outcrop_c,
			prop_tree_oak, prop_tree_fir]:
		if p != null:
			n += 1
	for g in grass_variants:
		if g != null:
			n += 1
	return n
