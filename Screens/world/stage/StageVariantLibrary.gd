extends RefCounted
## 职责：**舞台变体的加载与路由**（2026-12-12 Baton G-2）—— 唯一的分派入口。
## 属于：Screens/world/stage（表现层；被 `中立战斗场景.gd` 调用）
##
## 分派规则（Task Spec G-2 §3，写死的是"规则形状"，不是数值）：
##   · 普通战（battle / normal）：[hills_sunny, hills_pass] 等概率随机；
##   · 精英战（elite）        ：[hills_pass, hills_overcast] 等概率随机；
##   · 关底 Boss（boss）      ：严格固定 hills_ruins（遗迹高地）。
##
## 随机纪律（与 P0-7 同口径）：
##   · 正式局用**真随机**（种子由 `SeedSource` 从外部熵派生），同局不同场必不同；
##   · `App.test_mode`（无头/截图/推演）下用**固定种子** —— 截图与自检可复现；
##   · 制作人预览：`force_id` 非空时无条件取胜（对应场景的 `debug_force_variant_id`）。
##
## 加变体 = 往 `presets/` 丢一份新的 `StageVariantConfig.tres` + 在 `ROUTES` 里登记一行，
## 不改任何脚本分支。

const PRESET_DIR := "res://Screens/world/stage/presets/"
const NORMAL_ID := "hills_sunny"

## 节点类型 → 候选变体 id（顺序即等概率抽取的候选池）。
const ROUTES := {
	"battle": ["hills_sunny", "hills_pass"],
	"normal": ["hills_sunny", "hills_pass"],
	"elite": ["hills_pass", "hills_overcast"],
	"boss": ["hills_ruins"],
}

## id → StageVariantConfig（进程内只扫一次盘）。
static var _cache: Dictionary = {}
static var _loaded := false


## 本变体的路由候选（未知节点类型退回普通战；不返回空数组）。
static func route_for(node_type: String) -> Array:
	var key := node_type.strip_edges().to_lower()
	if ROUTES.has(key):
		return (ROUTES[key] as Array).duplicate()
	return (ROUTES["battle"] as Array).duplicate()


## 全部变体（id → 配置）。按目录扫描，新增 .tres 不需要改脚本。
static func all() -> Dictionary:
	if _loaded:
		return _cache
	_loaded = true
	var dir := DirAccess.open(PRESET_DIR)
	if dir == null:
		push_warning("[stage] preset dir missing: " + PRESET_DIR)
		return _cache
	var names := dir.get_files()
	names.sort()
	for file_name in names:
		if not file_name.ends_with(".tres"):
			continue
		var path := PRESET_DIR + file_name
		var res: Resource = load(path)
		if res == null or not (res is StageVariantConfig):
			continue
		var cfg := res as StageVariantConfig
		if cfg.variant_id.is_empty():
			push_warning("[stage] variant without id: " + path)
			continue
		_cache[cfg.variant_id] = cfg
	if _cache.is_empty():
		push_warning("[stage] no stage variant preset found")
	return _cache


static func has_variant(variant_id: String) -> bool:
	return all().has(variant_id)


## 取一份变体配置；未知 id 返回 null（调用方自行兜底，不在这里发明默认舞台）。
static func get_variant(variant_id: String) -> StageVariantConfig:
	if variant_id.is_empty():
		return null
	return all().get(variant_id, null) as StageVariantConfig


## 本场该用哪套变体。返回 id（永不返回空串 —— 一定落在某个真实 .tres 上）。
##   `node_type`：RunEnterNode 的 node_type（battle / elite / boss）；单场调试传空 = 普通战。
##   `seed`     ：本场种子（正式局 = SeedSource 派生的真随机；test_mode = 固定值）。
##   `force_id` ：制作人预览覆盖（非空且存在 → 直接用它）。
static func pick(node_type: String, seed: int, force_id: String = "") -> String:
	var table := all()
	if table.is_empty():
		return ""
	var forced := force_id.strip_edges()
	if not forced.is_empty():
		if table.has(forced):
			return forced
		push_warning("[stage] force variant not found: " + forced)
	var pool: Array = []
	for id in route_for(node_type):
		if table.has(id):
			pool.append(id)
	if pool.is_empty():
		# 路由登记了但资源缺失：退回"目录里第一份"，绝不让战场没皮。
		var keys := table.keys()
		keys.sort()
		return String(keys[0])
	if pool.size() == 1:
		return String(pool[0])
	# 纯整数混合：同种子同节点类型 → 同变体；换个种子必可能换（不引入全局 RNG 状态）。
	var h := seed & 0x7FFFFFFF
	h = (h * 1103515245 + 12345 + 7919 * (node_type.length() + 1)) & 0x7FFFFFFF
	if h == 0:
		h = 1
	return String(pool[h % pool.size()])


## 全部变体 id（自检/编辑器预览用；顺序稳定）。
static func ids() -> Array:
	var keys := all().keys()
	keys.sort()
	return keys
