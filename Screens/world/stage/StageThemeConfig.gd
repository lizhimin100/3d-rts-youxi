class_name StageThemeConfig
extends Resource
## 职责：**舞台主题**（2026-12-12 Baton G-2）—— 一块大地的"材质 + 摆件池 + 色板"。
## 属于：Screens/world/stage（纯数据；Godot Inspector 里直接手调，代码只读）
##
## 分层原因（为什么不把主题和变体塞进一份资源）：
##   · 主题（`hills`）= 青绿丘陵这一套地表与道具池 —— 荒野 / 雪原 / 火山 / 港口各自一份；
##   · 变体（`hills_sunny` / `hills_pass` / `hills_ruins` / `hills_overcast`）= 同一主题下的
##     **光照 + 雾 + 地面uniform + 撒点密度** 四组覆盖值；
##   · 换主题只换这一份，四套变体的光雾不用重调；换一种天气只换变体，材质与道具池不动。
##
## 纪律：
##   · 本文件零规则、零数值判断：只声明可序列化字段；
##   · 地面材质必须指向 `stage_ground.gdshader`（5 张底材的唯一挂载点）；
##   · 中文只写在注释里，字段值全是 ASCII（i18n 预算：新文件 0 处中文字面量）。

@export var theme_id: String = ""
@export_multiline var note: String = ""

@export_group("ground")
## 地面材质模板（`stage_ground.gdshader` 的 ShaderMaterial）。运行时被 duplicate(true)
## 后再按变体覆盖 uniform —— 模板本身永远不被就地改脏。
@export var ground_material: ShaderMaterial = null
## 5 张底材（草地 / 泥土 / 裂纹泥 / 岩石接地 / 破损石板路）。
## 主题级唯一真值：变体不重复引用贴图，只改强度。
@export var tex_grass: Texture2D = null
@export var tex_dirt: Texture2D = null
@export var tex_cracked: Texture2D = null
@export var tex_rock: Texture2D = null
@export var tex_road: Texture2D = null
## 贴图平铺周期（米）。唯一真源 = 7m 单格，禁止靠缩放模型适配（P0-8）。
@export var tile_size_m: float = 7.0

@export_group("props")
## 宏观摆件池：崖壁 / 低矮灌木 / 遗迹里程碑 / 两种树。
## 全部是 `.glb` 的 PackedScene；变体只给数量与密度倍率，不重复写路径。
@export var prop_cliff_large: PackedScene = null
@export var prop_cliff_medium: PackedScene = null
@export var prop_bush_low: PackedScene = null
@export var prop_ruin_milestone: PackedScene = null
@export var prop_tree_pine: PackedScene = null
@export var prop_tree_broadleaf: PackedScene = null

@export_group("palette")
## 程序化自然物主题色板（ProcProp 的三色岩石）。
@export var rock_base: Color = Color("#2A2C2B")
@export var rock_moss: Color = Color("#556B3C")
@export var rock_dirt: Color = Color("#6A5638")
## 草丛颜色池（撒点按 seed 取色）。
@export var grass_tint_palette: PackedColorArray = PackedColorArray()
## 树冠颜色池。
@export var tree_palette: PackedColorArray = PackedColorArray()


## 5 张贴图是否齐全（自检/截图探针读它；缺一张就说明材质链断了）。
func texture_count() -> int:
	var n := 0
	for t in [tex_grass, tex_dirt, tex_cracked, tex_rock, tex_road]:
		if t != null:
			n += 1
	return n


## 摆件池里实际有货的件数（缺模型时探针会掉下来，不静默通过）。
func prop_count() -> int:
	var n := 0
	for p in [prop_cliff_large, prop_cliff_medium, prop_bush_low, prop_ruin_milestone,
			prop_tree_pine, prop_tree_broadleaf]:
		if p != null:
			n += 1
	return n
