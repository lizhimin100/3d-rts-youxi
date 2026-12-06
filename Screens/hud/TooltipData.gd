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
		"icon": String(d.get("icon_path", "")),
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
