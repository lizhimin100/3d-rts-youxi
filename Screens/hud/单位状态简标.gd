extends Control
## 职责：**血条右侧的战斗状态简标**（2026-11-28 第 1 棒）—— 红剑 / 蓝盾两槽。
## 属于：Screens/hud（挂在单位血条右侧，池化复用）
##
## 符号语言（StS 风格 SVG，Content/ui/icons/status_*.svg）：
##   · attack + up   → 完整亮红剑（攻击强化）
##   · attack + down → 破碎暗红剑（攻击削弱）
##   · armor  + up   → 完整亮蓝盾（护甲强化）
##   · armor  + down → 裂纹蓝盾（破甲 / 护甲削弱）
##
## 纪律：没有状态时**一个图标都不画**（整节点隐藏）；图标/配色/正负全来自 status_effects.json。

const PX := 18.0

@onready var _badges: HBoxContainer = %Badges
@onready var _attack: Control = %Attack
@onready var _armor: Control = %Armor


func apply(states: Array, meta: Dictionary) -> int:
	_attack.visible = false
	_armor.visible = false
	var shown := 0
	for raw in states:
		var st: Dictionary = raw
		var sid := String(st.get("id", ""))
		var m: Dictionary = meta.get(sid, {})
		if m.is_empty():
			continue
		var slot := String(m.get("combat_slot", ""))
		var chip: Control = null
		if slot == "attack":
			chip = _attack
		elif slot == "armor":
			chip = _armor
		if chip == null:
			continue
		chip.visible = true
		chip.call("apply", m, int(st.get("stacks", 1)), PX)
		shown += 1
	visible = shown > 0
	if shown > 0:
		custom_minimum_size = Vector2(0.0, PX)
		size = _badges.get_combined_minimum_size()
	return shown


func probe_text() -> String:
	return "attack=%d armor=%d" % [1 if _attack.visible else 0, 1 if _armor.visible else 0]
