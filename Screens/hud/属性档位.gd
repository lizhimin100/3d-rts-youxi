extends RefCounted
## 职责：战斗信息面板的**档位映射**（`Content/data/stat_bands.json` 的唯一读取实现）。
## 属于：Screens/hud（表现层）
##
## 纪律：
##   · 移速 / 射程 / 攻速**严禁显示三位数游戏数值原值**，一律查表 → i18n 档位标签；
##   · 区间与 key 全在 JSON；代码里不写阈值；
##   · 命中规则：move_speed / attack_range 按 max 从小到大取第一条；attack_cooldown 按 min 从大到小。

const PATH := "res://Content/data/stat_bands.json"
static var _doc: Dictionary = {}
static var _loaded := false


static func _load() -> void:
	if _loaded:
		return
	_loaded = true
	var f := FileAccess.open(PATH, FileAccess.READ)
	if f == null:
		return
	var parsed: Variant = JSON.parse_string(f.get_as_text())
	f.close()
	if parsed is Dictionary:
		_doc = parsed as Dictionary


func move_speed(v: float) -> String:
	_load()
	return _pick_asc(_doc.get("move_speed", []), v, "max")


func attack_range(meters: float) -> String:
	_load()
	return _pick_asc(_doc.get("attack_range", []), meters, "max")


func attack_cooldown(seconds: float) -> String:
	_load()
	var rows: Array = _doc.get("attack_cooldown", [])
	for row in rows:
		var d: Dictionary = row
		if seconds >= float(d.get("min", 0.0)):
			return _key(d)
	return _key(rows[rows.size() - 1]) if not rows.is_empty() else ""


func _pick_asc(rows: Array, v: float, field: String) -> String:
	for row in rows:
		var d: Dictionary = row
		if v <= float(d.get(field, 0.0)) + 1e-6:
			return _key(d)
	return _key(rows[rows.size() - 1]) if not rows.is_empty() else ""


func _key(d: Dictionary) -> String:
	var k := String(d.get("key", ""))
	return _t(k) if not k.is_empty() else ""


## 自动加载在 `--script` / 纯 RefCounted 上下文里不是编译期全局名：按名找。
func _t(key: String) -> String:
	var loop := Engine.get_main_loop()
	if loop is SceneTree:
		var n := (loop as SceneTree).root.get_node_or_null("I18n")
		if n != null:
			return String(n.call("t", key))
	return key


func attack_mode(projectile: bool) -> String:
	return _t("battle.info.mode.ranged") if projectile else _t("battle.info.mode.melee")
