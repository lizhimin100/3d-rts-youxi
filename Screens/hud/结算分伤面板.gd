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

var _remaining := 0
var _pool := 0
var _probe := "off"


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	visible = false
	_head.text = I18n.t("alloc.title")
	_pool_unit.text = I18n.t("alloc.unit")
	_hint.text = I18n.t("alloc.hint.drag")


## 每帧（10Hz）由战役战场推一份状态进来。
func apply(allocation: Dictionary, phase: String) -> void:
	var pending := phase == "allocation" and bool(allocation.get("pending", false))
	visible = pending
	if not pending:
		_probe = "off"
		return
	_pool = int(allocation.get("pool", 0))
	_remaining = int(allocation.get("remaining", 0))
	_pool_value.text = str(_remaining)
	_pool_value.add_theme_color_override("font_color",
		Color(1.0, 0.86, 0.52, 1.0) if _remaining > 0 else Color(0.55, 0.52, 0.46, 1.0))
	_hint.text = I18n.t("alloc.hint.spent") if _remaining <= 0 else I18n.t("alloc.hint.drag")
	_probe = "on pool=%d remain=%d" % [_pool, _remaining]


func probe_text() -> String:
	return _probe


func remaining() -> int:
	return _remaining
