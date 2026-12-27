extends RefCounted
## 职责：把 JSON / Model 的原始行拼成**悬浮说明引擎认识的卡字典**（BATON_7 的唯一拼装口）。
## 属于：Screens/hud（纯函数、无状态；EnemyStageCell 与 战役战场 共用，避免两份口径）。
##
## 纪律：
##   · 只读数据、只查 I18n；不查 Model、不重算规则；星级数值只读 planning.json 的 star_tiers 字面表
##     （那张表由 Model 的 --check 逐行核对等于 round(base × 曲线)，所以它本身就是规则真值）；
##   · 本文件零写死中文：所有展示文本都通过 I18n 的 key 取。

const Juice := preload("res://Screens/world/art/juice_config.gd")


## 单位 / 防御塔 → 迷你情报卡（combat 模式）。
## defs = units.json 的 id→行；tiers = unit_id→star_tiers 行；vars = TextContext 变量表。
# 优先使用同名图标，旧数据仍可指向仓库内已有的专用美术。
static var _icons: Dictionary = {}


static func icon_for(id: String, record: Dictionary) -> String:
	if _icons.is_empty():
		_icons = preload("res://Engine/util/json_file.gd").read_dict("res://Content/keys/assets.json", {}).get("icons", {})
	var key := id.trim_prefix("alliance_")
	var configured := String(record.get("icon_path", ""))
	var path := String(_icons.get(key, configured))
	if not path.is_empty() and ResourceLoader.exists(path):
		return path
	return configured if not configured.is_empty() and ResourceLoader.exists(configured) else ""


static func building_summary(id: String, star: int, strategies: Array) -> Dictionary:
	var key := "building." + id
	var tags := []
	for sid in strategies:
		var label := "strategy." + String(sid)
		var desc := "kw_" + String(sid) if I18n.has("kw_" + String(sid)) else label + ".desc"
		if I18n.has(label) and I18n.has(desc):
			tags.append({"title": I18n.t(label), "desc": I18n.t(desc)})
	return {"title": I18n.t(key) + "  " + "★".repeat(star), "summary": I18n.t(key + ".tip"), "tags": tags}


static func unit_card(uid: String, star: int, count: int, defs: Dictionary, tiers: Dictionary,
		vars: Dictionary = {}, with_detail: bool = true) -> Dictionary:
	var d: Dictionary = defs.get(uid, {})
	var stats := stat_at(uid, star, defs, tiers)
	var lines: Array = []
	if with_detail and not d.is_empty():
		var rng := float(d.get("attack_range", 0.0))
		var spd := float(d.get("move_speed", 0.0))
		var cd := float(d.get("attack_cooldown", 0.0))
		if rng > 0.0:
			lines.append(I18n.t("tooltip.unit.range", {"n": str(int(round(rng)))}))
		if spd > 0.0:
			lines.append(I18n.t("tooltip.unit.speed", {"n": _fmt(spd)}))
		if cd > 0.0:
			lines.append(I18n.t("tooltip.unit.cd", {"n": _fmt(cd)}))
	return {
		"mode": "combat",
		"id": uid,
		"name_key": "unit." + uid,
		"name": String(d.get("display_name", uid)),
		"name_vars": vars,
		"icon": icon_for(uid, d),
		"star": maxi(star, 1),
		"count": count,
		"hp": int(stats.get("hp", 0)),
		"hp_max": int(stats.get("hp", 0)),
		"atk": int(stats.get("atk", 0)),
		"armor": float(stats.get("armor", 0)),
		"pop": int(round(_pick(d.get("pop_weight", []), star, 0.0))),
		"is_tower": bool(stats.get("is_tower", false)),
		"desc_key": "unit." + uid + ".desc",
		"detail_lines": lines,
	}


## 星级档位（hp / atk / armor）。没有字面档位的单位（例如敌方杂兵）退回 base。
static func stat_at(uid: String, star: int, defs: Dictionary, tiers: Dictionary) -> Dictionary:
	var d: Dictionary = defs.get(uid, {})
	var hp := float(d.get("hp", 0.0))
	var atk := float(d.get("attack_damage", 0.0))
	var armor := float(d.get("armor", 0.0))
	var row: Dictionary = tiers.get(uid, {})
	if star >= 1 and not row.is_empty():
		hp = _pick(row.get("hp", []), star, hp)
		atk = _pick(row.get("attack", []), star, atk)
		armor = _pick(row.get("armor", []), star, armor)
	return {
		"hp": int(round(hp)),
		"atk": int(round(atk)),
		"armor": armor,
		"is_tower": bool(d.get("is_tower", false)) or bool(d.get("static", false)),
	}


## 状态 → Level 2 的说明卡（name_key 由卡片自己解析；desc 直接给成品文本）。
static func status_note(status_id: String, stacks: int, target: String, meta: Dictionary) -> Dictionary:
	var m: Dictionary = meta.get(status_id, {})
	var tone := "debuff" if bool(m.get("is_debuff", false)) or target == "player_army" else "buff"
	var target_text := ""
	if target == "player_army":
		target_text = I18n.t("tooltip.status.target.player")
	elif target == "enemy_army":
		target_text = I18n.t("tooltip.status.target.enemy")
	return {
		"mode": "status",
		"id": status_id,
		"name_key": "status." + status_id + ".name",
		"name": String(m.get("name", status_id)),
		"icon": String(m.get("icon_path", "")),
		"stacks": stacks,
		"desc": status_desc(status_id),
		"tone": tone,
		"target": target_text,
	}


## 状态 → Level 1 的一行（名称 + 层数 + 简述）。
static func status_row(status_id: String, stacks: int, target: String, meta: Dictionary) -> Dictionary:
	var m: Dictionary = meta.get(status_id, {})
	var tone := "debuff" if bool(m.get("is_debuff", false)) or target == "player_army" else "buff"
	var nm := String(m.get("name", ""))
	if nm.is_empty():
		nm = I18n.t("status." + status_id + ".name") if I18n.has("status." + status_id + ".name") else status_id
	return {"name": nm, "stacks": stacks, "desc": status_desc(status_id), "tone": tone}


static func status_desc(status_id: String) -> String:
	var key := "status." + status_id + ".desc"
	return I18n.t(key) if I18n.has(key) else ""


static func _pick(arr: Variant, star: int, fallback: float) -> float:
	if not (arr is Array) or (arr as Array).is_empty():
		return fallback
	var list: Array = arr
	return float(list[clampi(star - 1, 0, list.size() - 1)])


static func _fmt(v: float) -> String:
	if absf(v - round(v)) < 0.001:
		return "%d" % int(round(v))
	return "%.1f" % v


## ===========================================================================
## CAMP_REFORGE_05B：正式支援关系排版（只读 Model 给的结构化结果，不重算规则）
## ===========================================================================
## 一条支援效果数组 → 一句中文（"给养 步兵 +2 / 装备 力量 +1"）。数值来自 Model 按来源星级解析后的快照。
static func support_effect_text(effects: Array) -> String:
	var parts: Array[String] = []
	for raw in effects:
		var e: Dictionary = raw
		var op := str(e.get("op", ""))
		var uid := str(e.get("unit_id", ""))
		var uname := I18n.t("unit." + uid) if not uid.is_empty() and I18n.has("unit." + uid) else uid
		if op == "external_add":
			parts.append(I18n.t("support.effect.external_add", {"unit": uname, "n": int(e.get("count", 0))}))
		elif op == "grant_unit_buff":
			var sid := str(e.get("status_id", ""))
			var sk := "status." + sid + ".name"
			var sname := I18n.t(sk) if not sid.is_empty() and I18n.has(sk) else sid
			parts.append(I18n.t("support.effect.status", {"status": sname, "n": int(e.get("stacks", 0))}))
		elif op == "grant_capability":
			parts.append(I18n.t("support.effect.capability", {"unit": uname, "n": int(e.get("count", 0))}))
		elif op == "bonus_spawn":
			parts.append(I18n.t("support.effect.external_add", {"unit": uname, "n": int(e.get("count", 0))}))
	return " / ".join(parts)


## 格子情报 → 支援段文本行（我支援谁 / 谁支援我；支援建筑无合法目标时给明确提示）。
static func support_lines(info: Dictionary, has_source: bool = false) -> Array[String]:
	var lines: Array[String] = []
	var has_out := false
	for raw in info.get("support_links", []):
		var link: Dictionary = raw
		var direction := str(link.get("direction", ""))
		var cell := str(link.get("other_cell_id", ""))
		var od := str(link.get("other_def", ""))
		var okey := "building." + od
		var oname := I18n.t(okey) if not od.is_empty() and I18n.has(okey) else od
		var eff := support_effect_text(link.get("effects", []))
		if direction == "out":
			has_out = true
			lines.append(I18n.t("tooltip.tile.support_out", {"cell": cell, "building": oname, "effect": eff}))
		elif direction == "in":
			lines.append(I18n.t("tooltip.tile.support_in", {"cell": cell, "building": oname, "effect": eff}))
	if has_source and not has_out:
		lines.append(I18n.t("tooltip.tile.support_none_out"))
	return lines


## 建筑拖动预览 → 支援提示文本（移动/交换/合并后新位置的支援对象；无合法目标也给提示）。
static func building_support_text(links: Array, capable: bool) -> String:
	var parts: Array[String] = []
	for raw in links:
		var link: Dictionary = raw
		var cell := str(link.get("to_cell_id", ""))
		var od := str(link.get("to_def", ""))
		var okey := "building." + od
		var oname := I18n.t(okey) if not od.is_empty() and I18n.has(okey) else od
		var eff := support_effect_text(link.get("effects", []))
		parts.append(I18n.t("battle.building.support_out", {"cell": cell, "building": oname, "effect": eff}))
	if parts.is_empty() and capable:
		parts.append(I18n.t("battle.building.support_none"))
	return "\n".join(parts)


## 格子支援探针：`tile=3 out=4:grain_supply in=none`（排序稳定，截图/自检断言用）。
static func support_probe_text(info: Dictionary) -> String:
	var outs: Array[String] = []
	var ins: Array[String] = []
	for raw in info.get("support_links", []):
		var link: Dictionary = raw
		var label := "%d:%s" % [int(link.get("other_tile", 0)), str(link.get("strategy_id", ""))]
		if str(link.get("direction", "")) == "out":
			outs.append(label)
		elif str(link.get("direction", "")) == "in":
			ins.append(label)
	outs.sort()
	ins.sort()
	return "tile=%d out=%s in=%s" % [
		int(info.get("tile", 0)),
		",".join(outs) if not outs.is_empty() else "none",
		",".join(ins) if not ins.is_empty() else "none",
	]


## 建筑拖动预览的支援探针：`tile=5 out=4:grain_supply in=none`（to_tile = 候选落点）。
static func drag_support_probe_text(to_tile: int, links: Array) -> String:
	var outs: Array[String] = []
	for raw in links:
		var link: Dictionary = raw
		outs.append("%d:%s" % [int(link.get("to_tile", 0)), str(link.get("strategy_id", ""))])
	outs.sort()
	return "tile=%d out=%s in=none" % [to_tile, ",".join(outs) if not outs.is_empty() else "none"]
