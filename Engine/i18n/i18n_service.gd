extends Node
## 职责：多语言（唯一出口）—— CSV 是唯一文案来源，代码里不许写死文案
## 属于：Engine/i18n（自动加载 I18n）
## 对外：t(key, params) / set_locale(code) / locale / missing_keys() / stats()
## 数据：res://Content/i18n/ui.csv，列：key,zh,en[,note][,更多语言…]
## 禁改：不要在别的脚本里再写一份中文文案表；缺 key 要报错，不要静默返回空串。

const CSV_PATH := "res://Content/i18n/ui.csv"
## C# 内核桥（懒建）：模板里的 {变量} 由 Model/Text/TextTemplateResolver.cs 统一替换，
## 和编辑器「说明文案」工作台的实时预览是**同一个实现**。
const BridgeScript := preload("res://Game/adapters/bridge.gd")
const CACHE_MAX := 768

## 当前语言（zh / en，后续可加 ja 等；列名就是语言码）
var locale: String = "zh"
## key -> {列名: 文案}
var _table: Dictionary = {}
## 缺过的 key（--check 会读，空集才算通过）
var _missing: Dictionary = {}
var _columns: Array[String] = []
var _loaded: bool = false
var _load_error: String = ""
## 模板替换结果缓存（键 = text + \u0001 + str(params)）：HUD 每帧刷同样的数字时零开销
var _resolve_cache: Dictionary = {}
var _resolver: RefCounted = null
var _resolver_checked := false


func _ready() -> void:
	load_csv()


func load_csv() -> void:
	_loaded = true
	_table.clear()
	_columns.clear()
	_resolve_cache.clear()
	_load_error = ""
	var f := FileAccess.open(CSV_PATH, FileAccess.READ)
	if f == null:
		_load_error = "打不开 " + CSV_PATH
		push_error("[I18n] " + _load_error)
		return
	var header := f.get_csv_line()
	if header.size() < 3 or header[0] != "key":
		_load_error = "表头必须是 key,zh,en[,note]"
		push_error("[I18n] " + _load_error)
		f.close()
		return
	for i in header.size():
		_columns.append(header[i].strip_edges())
	var line_no := 1
	while not f.eof_reached():
		var row := f.get_csv_line()
		line_no += 1
		if row.size() == 1 and row[0].strip_edges().is_empty():
			continue
		var key := row[0].strip_edges()
		if key.is_empty():
			continue
		var entry := {}
		for c in range(1, mini(row.size(), _columns.size())):
			entry[_columns[c]] = row[c]
		_table[key] = entry
	f.close()
	if _table.is_empty():
		_load_error = "一张文案都没有：" + CSV_PATH


## 取文案。params 用 {name} 占位符（替换走 C# 的 TextTemplateResolver，缺键原样保留）。
func t(key: String, params: Dictionary = {}) -> String:
	var text := text_of(key)
	if text.is_empty():
		return text
	if params.is_empty() or not text.contains("{"):
		return text
	return _substitute(text, params, false)


## 带**实体数据上下文**的解析：vars 来自 Content/data/*.json 的当前值（卡牌产出 / 单位数值 / 建筑光环 / 意图数值）。
## mark_unknown=true 时缺变量写成 [未找到变量: x]（编辑器预览用；运行时保持 false，原样留 {x}）。
func tc(key: String, vars: Dictionary, mark_unknown: bool = false) -> String:
	var text := text_of(key)
	if text.is_empty():
		return text
	if vars.is_empty() or not text.contains("{"):
		return text
	return _substitute(text, vars, mark_unknown)


## 只取模板原文（缺 key 记录在案并返回 key 本身，方便 --check 抓出来）。
func text_of(key: String) -> String:
	if not _loaded:
		load_csv()
	var entry: Dictionary = _table.get(key, {})
	var text := String(entry.get(locale, ""))
	if not text.is_empty():
		return text
	# 回退顺序：当前语言 → zh → 英文 → key 本身（并把缺 key 记下来）
	text = String(entry.get("zh", ""))
	if text.is_empty():
		text = String(entry.get("en", ""))
	if text.is_empty():
		_missing[key] = true
		push_error("[I18n] 缺 key：%s" % key)
		return key
	return text


## 模板替换：**唯一实现**在 Model/Text/TextTemplateResolver.cs。
## 桥不在（非 .NET 版 Godot）时退回逐 key replace，保证纯文本仍能显示。
func _substitute(text: String, params: Dictionary, mark_unknown: bool) -> String:
	var cache_key := ("?" if mark_unknown else "") + text + "\u0001" + str(params)
	if _resolve_cache.has(cache_key):
		return String(_resolve_cache[cache_key])
	var bridge := _bridge()
	var out := text
	if bridge != null and bridge.has_method("ResolveText"):
		var r: Dictionary = bridge.call("ResolveText", text, params, mark_unknown)
		out = String(r.get("text", text))
	else:
		for k in params.keys():
			out = out.replace("{%s}" % str(k), str(params[k]))
	if _resolve_cache.size() >= CACHE_MAX:
		_resolve_cache.clear()
	_resolve_cache[cache_key] = out
	return out


func _bridge() -> RefCounted:
	if _resolver_checked:
		return _resolver
	_resolver_checked = true
	_resolver = BridgeScript.get_bridge()
	return _resolver


func has(key: String) -> bool:
	if not _loaded:
		load_csv()
	return _table.has(key)


func set_locale(code: String) -> bool:
	if _columns.size() > 1 and not _columns.has(code):
		push_error("[I18n] 没有这一列语言：%s（现有：%s）" % [code, ", ".join(_columns)])
		return false
	locale = code
	return true


func columns() -> Array[String]:
	return _columns.duplicate()


func missing_keys() -> Array:
	return _missing.keys()


func keys() -> Array:
	return _table.keys()


func load_error() -> String:
	return _load_error


func stats() -> Dictionary:
	return {"keys": _table.size(), "locales": _columns.size() - 1, "missing": _missing.size(), "error": _load_error}
