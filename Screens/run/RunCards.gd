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
	var card_vars: Dictionary = (all_vars.get("card", {}) as Dictionary).get(card_id, {})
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
		"tip": tip,
		"art": icon_for(kind, def, row, planning, units_doc),
		"enchantment_id": enchant_id,
		"enchantment_name": enchant_name,
		"enchantment_desc": enchant_desc,
		"enchantment_icon": String(row.get("enchantment_icon", "")),
	}


static func find_card(planning: Dictionary, card_id: String) -> Dictionary:
	for raw in planning.get("cards", []):
		var row: Dictionary = raw
		if String(row.get("id", "")) == card_id:
			return row
	return {}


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
