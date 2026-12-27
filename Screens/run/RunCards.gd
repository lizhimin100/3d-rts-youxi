extends RefCounted
## 职责：把 RunState 的牌组 / 商店 / 奖励行翻译成 `卡牌.tscn` 能吃的卡面字典。
## 属于：Screens/run
## 纪律：文案只查 ui.csv；数值只读 Model 行；这里不重推任何规则。

const KIND_STRATEGY := "strategy"
const KIND_BUILD := "build"
const KIND_GENERAL := "general"


static func metas(rows: Array, planning: Dictionary, units_doc: Dictionary, all_vars: Dictionary) -> Array:
	var out: Array = []
	for raw in rows:
		out.append(meta(raw as Dictionary, planning, units_doc, all_vars))
	return out


static func meta(row: Dictionary, planning: Dictionary, units_doc: Dictionary, all_vars: Dictionary) -> Dictionary:
	var card_id := String(row.get("card_id", ""))
	var def := find_card(planning, card_id)
	var upgraded := bool(row.get("upgraded", false))
	var card_type := String(row.get("card_type", def.get("card_type", KIND_STRATEGY)))
	var kind := kind_of(card_type)
	var name_key := String(row.get("name_key", ""))
	if name_key.is_empty():
		name_key = "card." + card_id
	var desc_key := String(row.get("desc_key", ""))
	var base_vars: Dictionary = (all_vars.get("card", {}) as Dictionary).get(card_id, {})
	# BATON_H2：升级卡把"未升级版本的描述原文"一起交给卡面，
	# 让升级后发生变动的数值显示翠绿（唯一真源仍是同一张卡的两份 desc key）。
	var desc_base := ""
	if upgraded:
		var base_key := "card." + card_id + ".desc"
		if I18n.has(base_key):
			desc_base = I18n.tc(base_key, base_vars)
		else:
			desc_base = fallback_desc(kind, def, base_vars)
	# BATON_05B：升级卡用 `card_plus` 变量上下文（{count}/{count2}/{value2} 已按 upgrade 覆盖解析）。
	var card_vars := base_vars
	if upgraded:
		var plus_bucket: Variant = all_vars.get("card_plus", {})
		if plus_bucket is Dictionary:
			var plus_vars: Variant = (plus_bucket as Dictionary).get(card_id, {})
			if plus_vars is Dictionary and not (plus_vars as Dictionary).is_empty():
				card_vars = plus_vars as Dictionary
	var desc := ""
	if not desc_key.is_empty() and I18n.has(desc_key):
		desc = I18n.tc(desc_key, card_vars)
	elif I18n.has("card." + card_id + ".desc"):
		desc = I18n.tc("card." + card_id + ".desc", card_vars)
	else:
		desc = fallback_desc(kind, def, card_vars)
	var tip_key := name_key + ".tip"
	var tip := ""
	if I18n.has(tip_key):
		tip = I18n.tc(tip_key, card_vars)
	elif I18n.has("card." + card_id + ".tip"):
		tip = I18n.tc("card." + card_id + ".tip", card_vars)
	var rarity := String(row.get("rarity", "common"))
	var star := maxi(int(row.get("building_star", 1)), 1)
	var tag := I18n.t("run.rarity." + rarity)
	if star > 1:
		tag += " · " + I18n.t("run.card.star", {"n": star})
	if upgraded:
		tag += " · " + I18n.t("run.card.forged_tag")
	# BATON_F 附魔：飘带 + 链式悬停提示都读这三项（数值真源仍在本局牌组行）。
	var enchant_id := String(row.get("enchantment_id", ""))
	var enchant_name := ""
	var enchant_desc := ""
	if not enchant_id.is_empty():
		var ench_name_key := String(row.get("enchantment_name_key", ""))
		if ench_name_key.is_empty():
			ench_name_key = "enchant." + enchant_id.trim_prefix("ench_") + ".name"
		var ench_desc_key := String(row.get("enchantment_desc_key", ""))
		if ench_desc_key.is_empty():
			ench_desc_key = "enchant." + enchant_id.trim_prefix("ench_") + ".desc"
		if I18n.has(ench_name_key):
			enchant_name = I18n.t(ench_name_key)
		if I18n.has(ench_desc_key):
			enchant_desc = I18n.t(ench_desc_key)
		if enchant_name.is_empty():
			enchant_name = enchant_id
		tag += " · " + I18n.t("run.card.enchant_tag", {"name": enchant_name})
	# BATON_05B：动作标签与关键词全部来自 Model 写入的文本上下文（card_vars），界面不按 id 猜。
	var action_tag := String(card_vars.get("action_tag", ""))
	var keywords: Array = []
	for raw_kw in String(card_vars.get("keywords", "")).split(",", false):
		if not keywords.has(raw_kw):
			keywords.append(String(raw_kw))
	var enchant_effect := String(row.get("enchantment_effect", ""))
	if enchant_effect.is_empty() and enchant_id == "ench_echo":
		enchant_effect = "echo"
	if enchant_effect == "echo" and not keywords.has("echo"):
		keywords.append("echo")
	return {
		"card_id": card_id,
		"kind": kind,
		"card_type": card_type,
		"lifecycle": String(row.get("lifecycle", def.get("lifecycle", "normal"))),
		"star": star,
		"cost_cp": int(row.get("cost_cp", def.get("cost_cp", 0))),
		"units": 0,
		"available": not bool(row.get("unplayable", false)),
		"reason": "ok" if not bool(row.get("unplayable", false)) else "unplayable",
		"reject_code": "ok",
		"target_mode": String(row.get("target_mode", def.get("target_mode", "none_global"))),
		"free_this_turn": false,
		"upgraded": upgraded,
		"rarity": rarity,
		"display_name": I18n.t(name_key),
		"tag_line": tag,
		"desc": desc,
		"desc_base": desc_base,
		"tip": tip,
		"art": icon_for(kind, def, row, planning, units_doc),
		"action_tag": action_tag,
		"keywords": keywords,
		"enchantment_id": enchant_id,
		"enchantment_name": enchant_name,
		"enchantment_desc": enchant_desc,
		"enchantment_effect": enchant_effect,
		"enchantment_icon": String(row.get("enchantment_icon", "")),
	}


static func find_card(planning: Dictionary, card_id: String) -> Dictionary:
	for raw in planning.get("cards", []):
		var row: Dictionary = raw
		if String(row.get("id", "")) == card_id:
			return row
	return {}


## 一张卡的牌组行（**升级行的唯一构造口**）：普通 / 锻造 + 版本都由这里生成，
## 卡面渲染、营火对比、奖励查看、升级演出共用同一份字段口径（含 upgrade{} 覆盖）。
static func row(planning: Dictionary, card_id: String, upgraded: bool) -> Dictionary:
	var def := find_card(planning, card_id)
	var up: Dictionary = {}
	if upgraded:
		var raw: Variant = def.get("upgrade", {})
		if raw is Dictionary:
			up = raw
	var card_type := String(up.get("card_type", def.get("card_type", KIND_STRATEGY)))
	var rarity := String(up.get("rarity", def.get("rarity", "common")))
	var name_key := String(up.get("name_key", def.get("name_key", "card." + card_id)))
	var desc_key := String(up.get("desc_key", def.get("desc_key", "card." + card_id + ".desc")))
	var star := maxi(int(up.get("building_star", def.get("building_star", 1))), 1)
	var entries: Array = []
	var up_prod: Variant = up.get("production", {})
	if up_prod is Dictionary and (up_prod as Dictionary).get("entries", []) is Array:
		entries = (up_prod as Dictionary).get("entries", [])
	if entries.is_empty():
		var base_prod: Variant = def.get("production", {})
		if base_prod is Dictionary and (base_prod as Dictionary).get("entries", []) is Array:
			entries = (base_prod as Dictionary).get("entries", [])
	if entries.is_empty():
		entries = up.get("spawn_entries", def.get("spawn_entries", []))
	var unit_id := ""
	for raw_entry in entries:
		var e: Dictionary = raw_entry
		if unit_id.is_empty():
			unit_id = String(e.get("unit_id", ""))
	return {
		"card_id": card_id,
		"upgraded": upgraded,
		"rarity": rarity,
		"card_type": card_type,
		"lifecycle": String(up.get("lifecycle", def.get("lifecycle", "normal"))),
		"cost_cp": int(up.get("cost_cp", def.get("cost_cp", 0))),
		"building_star": star,
		"building_id": String(up.get("building", def.get("building", ""))),
		"unit_id": unit_id,
		"effect": String(up.get("effect", def.get("effect", ""))),
		"target_mode": String(up.get("target_mode", def.get("target_mode", "none_global"))),
		"name_key": name_key,
		"desc_key": desc_key,
	}


static func kind_of(card_type: String) -> String:
	match card_type:
		"strategy":
			return KIND_STRATEGY
		"build":
			return KIND_BUILD
		_:
			return KIND_GENERAL


static func icon_for(kind: String, def: Dictionary, row: Dictionary, planning: Dictionary, units_doc: Dictionary) -> String:
	if kind == KIND_BUILD:
		var bid := String(row.get("building_id", def.get("building", "")))
		for raw in planning.get("buildings", []):
			var b: Dictionary = raw
			if String(b.get("id", "")) == bid:
				return String(b.get("icon_path", ""))
	if kind == KIND_GENERAL:
		var effect := String(row.get("effect", def.get("effect", "")))
		var strategies: Dictionary = planning.get("strategies", {})
		var sdef: Dictionary = strategies.get(effect, {})
		if not String(sdef.get("icon_path", "")).is_empty():
			return String(sdef.get("icon_path", ""))
	var uid := String(row.get("unit_id", ""))
	if uid.is_empty():
		var prod: Variant = def.get("production", {})
		if prod is Dictionary and (prod as Dictionary).get("entries", []) is Array:
			var pents: Array = (prod as Dictionary).get("entries", [])
			if not pents.is_empty() and pents[0] is Dictionary:
				uid = String((pents[0] as Dictionary).get("unit_id", ""))
	if uid.is_empty():
		var entries: Array = def.get("spawn_entries", [])
		if not entries.is_empty():
			uid = String((entries[0] as Dictionary).get("unit_id", ""))
	if not uid.is_empty():
		for raw in units_doc.get("units", []):
			var u: Dictionary = raw
			if String(u.get("id", "")) == uid:
				return String(u.get("icon_path", ""))
	return String(def.get("icon_path", ""))


static func fallback_desc(kind: String, def: Dictionary, card_vars: Dictionary) -> String:
	match kind:
		KIND_BUILD:
			return I18n.t("battle.card.desc_build")
		KIND_GENERAL:
			var mult := 1.5
			return I18n.t("battle.card.desc_tactic", {"pct": int(round((mult - 1.0) * 100.0))})
		_:
			return I18n.t("battle.card.desc_attack", {"units": maxi(int(card_vars.get("count", 1)), 1)})


static func _entry_count(entries: Array) -> int:
	var n := 0
	for raw in entries:
		n += int((raw as Dictionary).get("count", 0))
	return n
