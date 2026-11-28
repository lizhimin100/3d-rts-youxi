extends Control
## 职责：**血条正下方的天赋栏**（2026-11-28 第 1 棒）—— 只画 UnitView.Talents。
## 属于：Screens/hud（挂在单位血条下，池化复用）
##
## 纪律：
##   · 天赋 = 长期特性，不是临时 Buff（临时状态走 单位状态简标.tscn）；
##   · **空表时整栏完全隐藏**（当前阶段全单位无天赋 → 战场上永远看不到它）；
##   · 图标/颜色/文案全部来自 talents.json（HUD 已把 i18n 名字解析好）；
##   · 单行最多 4 个，超出折叠成 "+N"。

const CHIP_MAX := 4
const CHIP_PX := 16.0

@onready var _chips: HBoxContainer = %Chips


func apply(talents: Array, meta: Dictionary) -> int:
	var slots := _chips.get_children()
	for c in slots:
		(c as Control).visible = false
	var shown := 0
	var extra := 0
	for i in range(talents.size()):
		var row: Dictionary = talents[i]
		var tid := String(row.get("id", ""))
		var m: Dictionary = meta.get(tid, {})
		if m.is_empty() or not bool(m.get("enabled", true)):
			continue
		if shown >= CHIP_MAX:
			extra += 1
			continue
		var chip := slots[shown] as Control
		chip.visible = true
		chip.call("apply", m, int(row.get("stacks", 1)), CHIP_PX)
		shown += 1
	var more := _chips.get_node_or_null("More") as Control
	if more != null:
		more.visible = extra > 0
		if extra > 0:
			var lb := more.get_node_or_null("MoreLabel") as Label
			if lb != null:
				lb.text = "+%d" % extra
	visible = shown > 0
	if shown > 0:
		custom_minimum_size = Vector2(0.0, CHIP_PX)
		size = _chips.get_combined_minimum_size()
	return shown
