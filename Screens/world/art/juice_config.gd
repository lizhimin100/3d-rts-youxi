extends RefCounted
## 职责：表现层调参（`Content/data/juice_config.json`）的**唯一读取口**。
## 属于：Screens/world/art（表现层）
##
## 为什么单独一个文件：
##   · 防御塔体型（visual_scale）与血条高度是"制作人周末要实时微调"的观感参数，
##     不许写死在 单兵层.gd / 单位血条.gd 里；
##   · 只读表现参数，不碰任何规则数值（塔血/攻/甲/射程在 units.json）。
##
## 纪律：文件缺失 / 字段缺失 / 类型不对 → 一律回落到本文件的默认值，绝不 push_error 刷屏。

const PATH := "res://Content/data/juice_config.json"
const JsonFile := preload("res://Engine/util/json_file.gd")

## 0.62 = 在 units.json 的 model_scale 基础上再缩到 62%（塔底座明显小于一格，和士兵比例协调）
const DEFAULT_TOWER_SCALE := 0.62
const DEFAULT_TOWER_HPBAR_Y := 2.30
const DEFAULT_TOWER_HPBAR_W := 48.0
const DEFAULT_TOWER_HPBAR_H := 7.0

static var _cache: Dictionary = {}


static func config() -> Dictionary:
	if not _cache.is_empty():
		return _cache
	_cache = JsonFile.read_dict(PATH, {})
	return _cache


## 让编辑器改完文件后能立刻重读（截图/自检探针用；运行时不调）。
static func reload() -> void:
	_cache = {}


static func _tower() -> Dictionary:
	var t: Variant = config().get("tower", {})
	return t if t is Dictionary else {}


## 防御塔 3D 体型的额外缩放倍率（乘在 units.json 的 model_scale 上）。
static func tower_visual_scale() -> float:
	return clampf(float(_tower().get("visual_scale", DEFAULT_TOWER_SCALE)), 0.2, 1.5)


## 塔血条的世界高度（米，血条锚点的 Y）。
static func tower_hpbar_height() -> float:
	return clampf(float(_tower().get("hpbar_height_offset", DEFAULT_TOWER_HPBAR_Y)), 0.5, 12.0)


## 塔血条的像素宽度 / 高度（屏幕层）。
static func tower_hpbar_width() -> float:
	return clampf(float(_tower().get("hpbar_width", DEFAULT_TOWER_HPBAR_W)), 16.0, 160.0)


static func tower_hpbar_height_px() -> float:
	return clampf(float(_tower().get("hpbar_height_px", DEFAULT_TOWER_HPBAR_H)), 2.0, 24.0)
