extends RefCounted
## 职责：**游戏机制关键词**的统一词典（随机事件悬停说明等只读界面共用）。
## 属于：Screens/run
## 纪律：
##   · 不新增第二份文案：全部从仓库既有数据表 + ui.csv 读取 ——
##     状态 → `status_effects.json`（i18n_name / status.<id>.name / status.<id>.desc）；
##     附魔 → `enchantments.json`（name_key / desc_key）；
##     卡牌机制徽章 → ui.csv 的 `card.badge.*`（永久 / 废除 / 免费 / 策略牌）。
##   · 只做"名字 → 标准解释"的查表，不解释数值、不重推任何规则。

const JsonFile := preload("res://Engine/util/json_file.gd")
const STATUS_JSON := "res://Content/data/status_effects.json"
const ENCHANTS_JSON := "res://Content/data/enchantments.json"

## 卡牌徽章词条（卡面顶饰 / 角标 / 类型说明的既有文案 key）。
const BADGE_KEYS := [
	["badge_power", "card.badge.power", "card.badge.power.desc"],
	["badge_exhaust", "card.badge.exhaust", "card.badge.exhaust.desc"],
	["badge_free", "card.badge.free", "card.badge.free.desc"],
	["badge_strategy", "card.badge.strategy", "card.badge.strategy.desc"],
]

static var _cache: Array = []


## 全量词条：[{id, name, desc, kind}]；name / desc 已是当前语言的成品文本。
static func entries() -> Array:
	if not _cache.is_empty():
		return _cache
	var out: Array = []
	for raw in JsonFile.read_dict(STATUS_JSON, {}).get("statuses", []):
		var row: Dictionary = raw
		var id := String(row.get("id", ""))
		if id.is_empty():
			continue
		var name_key := String(row.get("i18n_name", "status." + id + ".name"))
		var desc_key := "status." + id + ".desc"
		var name := I18n.t(name_key) if I18n.has(name_key) else id
		var desc := I18n.t(desc_key) if I18n.has(desc_key) else ""
		if not desc.is_empty():
			out.append({"id": "status_" + id, "name": name, "desc": desc, "kind": "status"})
	for raw in JsonFile.read_dict(ENCHANTS_JSON, {}).get("enchantments", []):
		var row: Dictionary = raw
		var id := String(row.get("id", ""))
		if id.is_empty():
			continue
		var name_key := String(row.get("name_key", "enchant." + id.trim_prefix("ench_") + ".name"))
		var desc_key := String(row.get("desc_key", "enchant." + id.trim_prefix("ench_") + ".desc"))
		var name := I18n.t(name_key) if I18n.has(name_key) else id
		var desc := I18n.t(desc_key) if I18n.has(desc_key) else ""
		if not desc.is_empty():
			out.append({"id": "enchant_" + id, "name": name, "desc": desc, "kind": "enchant"})
	for pair in BADGE_KEYS:
		var name_key := String(pair[1])
		var desc_key := String(pair[2])
		if not I18n.has(name_key) or not I18n.has(desc_key):
			continue
		out.append({
			"id": String(pair[0]),
			"name": I18n.t(name_key),
			"desc": I18n.t(desc_key),
			"kind": "badge",
		})
	_cache = out
	return out


## 在一段展示文本里扫描命中的关键词（自动去重；顺序 = 词典顺序）。
static func scan(text: String) -> Array:
	if text.is_empty():
		return []
	var hits: Array = []
	var seen := {}
	for raw in entries():
		var row: Dictionary = raw
		var name := String(row.get("name", ""))
		if name.is_empty() or seen.has(String(row.get("id", ""))):
			continue
		if text.contains(name):
			seen[String(row.get("id", ""))] = true
			hits.append(row)
	return hits
