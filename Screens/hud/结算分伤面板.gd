extends Control
## 职责：**分伤状态条**（DamageAllocation 的只读读数，2026-12-05 BATON_8 改版）——
##       屏幕上方一条窄板：标题 + 「剩余 N 点」 + 操作提示。
##
## 为什么不再有底部光点面板：
##   · 幸存单兵现在**原地**化成悬停光团（`光点动效层`），不再汇聚到底部槽位；
##   · 分配入口只有两处：战场上的框选/箭头（模式 A）与敌人头像下方的快捷分配条（模式 B）；
##   · 本面板只剩"还剩多少点"这一个必须常驻的读数，以及一句怎么操作的提示。
##
## 纪律：
##   · 只读：不发任何分配指令，不再接鼠标（mouse_filter = IGNORE）；
##   · 数字全部来自 Model 的 AllocationInfo（remaining / pool / allocated）；
##   · 文案走 ui.csv（alloc.*）。

@onready var _head: Label = $Plate/VBox/Head
@onready var _pool_value: Label = $Plate/VBox/PoolRow/PoolValue
@onready var _pool_unit: Label = $Plate/VBox/PoolRow/PoolUnit
@onready var _hint: Label = $Plate/VBox/Hint

## 读数条与顶栏底边之间的呼吸缝（像素）。布局常量，不是动效旋钮。
const TOP_BAR_GAP_PX := 8.0
## 顶栏实测不到时的兜底高度（= 战役HUD.tscn 的 TopBar.offset_bottom）。
const TOP_BAR_FALLBACK_H := 144.0

var _remaining := 0
var _pool := 0
var _probe := "off"
var _placed := false


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	visible = false
	_head.text = I18n.t("alloc.title")
	_pool_unit.text = I18n.t("alloc.unit")
	_hint.text = I18n.t("alloc.hint.drag")


## BATON_F_FIX：读数条必须**贴在顶栏下沿**，不能再写死 `offset_top = 96`（顶栏 144 高，
## 那样等于半条压在顶栏里，1920x1080 下一眼就是"UI 错位"）。
## 这里按**真实顶栏矩形**现算落点；分辨率/窄屏/主题改高度都自动跟随。
## 只在第一次真正显示时算一次（那时 HUD 已经排完版，rect 才是真值）。
func _place_under_top_bar() -> void:
	if _placed:
		return
	var plate := get_node_or_null("Plate") as Control
	if plate == null:
		return
	var bar_h := TOP_BAR_FALLBACK_H
	var host := get_parent()
	if host != null:
		var bar := host.find_child("TopBar", true, false) as Control
		if bar != null and bar.is_visible_in_tree() and bar.size.y > 1.0:
			bar_h = bar.get_global_rect().size.y
	var h := maxf(plate.offset_bottom - plate.offset_top, 48.0)
	var top := bar_h + TOP_BAR_GAP_PX
	plate.offset_top = top
	plate.offset_bottom = top + h
	_placed = true


## 读数条的真实全局矩形（自检/截图断言读它，验"绝不压顶栏"）。
func plate_rect() -> Rect2:
	var plate := get_node_or_null("Plate") as Control
	if plate == null or not plate.is_visible_in_tree():
		return Rect2()
	return plate.get_global_rect()


## 每帧（10Hz）由战役战场推一份状态进来。
## BATON_F_FIX2：读数条必须**同时**给出「本波已分配」与「战场待命」两个数 ——
## 多段式分波结算下，"还剩多少"不再是唯一的收尾依据（本波分完就能轰）。
func apply(allocation: Dictionary, phase: String) -> void:
	var pending := phase == "allocation" and bool(allocation.get("pending", false))
	if pending:
		_place_under_top_bar()
	visible = pending
	if not pending:
		_probe = "off"
		return
	_pool = int(allocation.get("pool", 0))
	var wave_assigned := int(allocation.get("wave_assigned", allocation.get("allocated", 0)))
	var standby := int(allocation.get("wave_standby", allocation.get("remaining", 0)))
	var wave_index := int(allocation.get("wave_index", 0))
	_remaining = standby
	_head.text = I18n.t("alloc.title.wave", {"n": wave_index}) if wave_index > 1 else I18n.t("alloc.title")
	_pool_value.text = str(wave_assigned)
	_pool_value.add_theme_color_override("font_color",
		Color(1.0, 0.86, 0.52, 1.0) if wave_assigned > 0 else Color(0.55, 0.52, 0.46, 1.0))
	_pool_unit.text = I18n.t("alloc.wave_assigned")
	var op_hint := I18n.t("alloc.hint.spent") if standby <= 0 else I18n.t("alloc.hint.drag")
	_hint.text = "%s\n%s" % [I18n.t("alloc.wave_line", {"a": wave_assigned, "b": standby}), op_hint]
	_probe = "on pool=%d remain=%d wave=%d assigned=%d standby=%d" % [
		_pool, standby, wave_index, wave_assigned, standby]


func probe_text() -> String:
	return _probe


func remaining() -> int:
	return _remaining
