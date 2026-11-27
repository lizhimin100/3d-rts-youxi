extends Control
## 职责：单位血条 / 蓝条**正下方**那一行圆形状态徽标（可编辑场景 `单位状态栏.tscn`）。
## 属于：Screens/hud（屏幕像素层；由 `单位血条.gd` 池化复用，一处只画一次）
##
## 口径（2026-11-27）：
##   · **单行最多 4 个**（`max_chips`），超出折叠成一个 "+N" 圆标 —— 多兵团战时不许糊成一团；
##   · 每个徽标 = `状态圆标.tscn` 的实例，颜色/图标/层数全部来自 `Content/data/status_effects.json`；
##   · 无状态时整条隐藏、不占空间（`apply([])` 直接 `visible=false`）；
##   · `show_names = true` 时在圆标下方补一行短名（详情面板用；头顶血条不显示名字）；
##   · 尺寸/间距/上限都是 `@export`，制作人可在编辑器里直接调，不用改脚本。

@export var chip_px := 16.0
@export var gap := 3.0
@export var max_chips := 4
@export var show_names := false
@export var label_size := 11

var _chips: Array[Control] = []
var _more: Control = null
var _more_label: Label = null
var _names: Label = null


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	_chips = [$Chips/Chip1, $Chips/Chip2, $Chips/Chip3, $Chips/Chip4]
	_more = $Chips/More
	_more_label = $Chips/More/MoreLabel
	_names = $Names
	$Chips.add_theme_constant_override("separation", int(round(gap)))
	_names.add_theme_font_size_override("font_size", label_size)
	_names.visible = false
	for c in _chips:
		c.visible = false
	_more.visible = false
	visible = false


## rows = [{id, stacks}]（Model 的 ActiveStatuses 原样）；meta = id → 展示元数据。
## 返回真正画出来的徽标数（0 = 整条隐藏）。
func apply(rows: Array, meta: Dictionary) -> int:
	var shown := 0
	var extra := 0
	var names: Array[String] = []
	for r in rows:
		var row: Dictionary = r
		var id := String(row.get("id", ""))
		if id.is_empty():
			continue
		var m: Dictionary = meta.get(id, {})
		if m.is_empty():
			continue
		if bool(m.get("enabled", true)) == false:
			continue
		var nm := String(m.get("name", id))
		if nm.is_empty():
			nm = id
		names.append(nm)
		if shown < max_chips:
			_chips[shown].visible = true
			_chips[shown].call("apply", m, int(row.get("stacks", 1)), chip_px)
			shown += 1
		else:
			extra += 1
	for i in range(shown, _chips.size()):
		_chips[i].visible = false
	if extra > 0:
		_more.visible = true
		_more.custom_minimum_size = Vector2(chip_px, chip_px)
		_more.size = Vector2(chip_px, chip_px)
		_more_label.text = "+%d" % extra
		_more_label.add_theme_font_size_override("font_size", maxi(int(round(chip_px * 0.55)), 8))
	else:
		_more.visible = false
	var w := float(shown) * chip_px + float(maxi(shown - 1, 0)) * gap
	if extra > 0:
		w += chip_px + gap
	var h := chip_px
	if show_names and not names.is_empty():
		_names.text = " · ".join(names)
		_names.visible = true
		h += float(label_size) + 3.0
	else:
		_names.visible = false
	custom_minimum_size = Vector2(w, h)
	size = Vector2(w, h)
	visible = shown > 0 or extra > 0
	return shown + (1 if extra > 0 else 0)


## 当前占用宽度（血条层用它居中）。
func bar_width() -> float:
	return size.x


## 探针（截图/自检读运行时真值）：`chips=<画出的圆标数> more=<折叠数> w=<像素宽>`。
func probe_text() -> String:
	var shown := 0
	for c in _chips:
		if c.visible:
			shown += 1
	var more := 0
	if _more != null and _more.visible:
		more = int(_more_label.text.trim_prefix("+"))
	return "chips=%d more=%d w=%d" % [shown, more, int(size.x)]
