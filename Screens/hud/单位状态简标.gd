extends Control
## 职责：**血条右侧的状态简标**（2026-11-28 第 1 棒；BATON_9 扩到 StS 六状态）。
## 属于：Screens/hud（挂在单位血条右侧，池化复用）
##
## 两套符号语言共存，但画在同一个横排：
##   · BATON_D 的 StS 状态（力量/敏捷 + 愤怒/坚硬/狂怒/胆怯/脆弱/虚弱）：16px 图标 + 层数，
##     0 层不画、1 层不画数字、负层数照实显示；图标/顺序/family 全来自 status_effects.json；
##   · 旧战斗状态（红剑 / 蓝盾）：attack+up/down、armor+up/down 两槽。
##
## 纪律：没有状态时**一个图标都不画**（整节点隐藏）；图标/配色/正负全来自 status_effects.json。

const PX := 18.0
const StatusStrip := preload("res://Screens/hud/status_strip.gd")

@onready var _badges: HBoxContainer = %Badges
@onready var _attack: Control = %Attack
@onready var _armor: Control = %Armor

var _sts: Control = null


func _ready() -> void:
	_sts = StatusStrip.new()
	_sts.name = "StsStrip"
	_sts.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_badges.add_child(_sts)
	_badges.move_child(_sts, 0)


func apply(states: Array, meta: Dictionary) -> int:
	_attack.visible = false
	_armor.visible = false
	var shown := 0
	var sts_rows: Array = []
	for raw in states:
		var st: Dictionary = raw
		var sid := String(st.get("id", ""))
		var m: Dictionary = meta.get(sid, {})
		if m.is_empty():
			continue
		if String(m.get("family", "")) == "sts":
			sts_rows.append(st)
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
	if _sts != null:
		_sts.call("apply", sts_rows, meta)
		_sts.visible = int(_sts.call("count")) > 0
		shown += int(_sts.call("count"))
	visible = shown > 0
	if shown > 0:
		custom_minimum_size = Vector2(0.0, PX)
		size = _badges.get_combined_minimum_size()
	return shown


func probe_text() -> String:
	return "attack=%d armor=%d sts=%d" % [
		1 if _attack.visible else 0, 1 if _armor.visible else 0,
		int(_sts.call("count")) if _sts != null else 0]
