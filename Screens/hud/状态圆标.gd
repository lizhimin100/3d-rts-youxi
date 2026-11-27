extends PanelContainer
## 职责：**一个**圆形状态徽标（`状态圆标.tscn` 的根）——底色 / 描边 / 图标 / 层数角标。
## 属于：Screens/hud（屏幕像素层，挂在单位血条正下方）
##
## 纪律：
##   · 形状只有一个来源：`Content/ui/styles/status_chip.tres`（圆角 64 = 任意尺寸都是正圆），
##     脚本只按 JSON 里的 badge_color / border_color **复制一份**再染色，不改共享资源；
##   · 没有 icon_path 时退回"纯色圆形徽标"（内圈用底色提亮），不加载任何外部资源；
##   · 尺寸由 `apply(meta, stacks, px)` 传进来（血条 16px / 详情面板 22px），
##     这样同一份场景能在两种密度下复用。

@onready var _icon: TextureRect = $Icon
@onready var _fallback: Panel = $Fallback
@onready var _stacks: Label = $Stacks


func apply(meta: Dictionary, stacks: int, px: float) -> void:
	custom_minimum_size = Vector2(px, px)
	size = Vector2(px, px)
	var badge := Color(String(meta.get("badge_color", "#3A2E24")))
	var border := Color(String(meta.get("border_color", "#C9A75A")))
	var debuff := bool(meta.get("is_debuff", false))
	var sb := get_theme_stylebox("panel")
	if sb is StyleBoxFlat:
		var flat := (sb as StyleBoxFlat).duplicate() as StyleBoxFlat
		flat.bg_color = badge
		flat.border_color = border
		# 正/负面靠描边粗细再区分一层（颜色之外的第二条线索，色弱也读得出来）
		var bw := 2 if debuff else 1
		flat.border_width_left = bw
		flat.border_width_top = bw
		flat.border_width_right = bw
		flat.border_width_bottom = bw
		flat.corner_radius_top_left = int(px)
		flat.corner_radius_top_right = int(px)
		flat.corner_radius_bottom_right = int(px)
		flat.corner_radius_bottom_left = int(px)
		add_theme_stylebox_override("panel", flat)
	# 兜底内圈：没有图标时用"提亮 35% 的底色"画一个小圆点，读作纯色徽标
	var inner := badge.lightened(0.35)
	inner.a = 0.95
	var fsb := _fallback.get_theme_stylebox("panel")
	if fsb is StyleBoxFlat:
		var f2 := (fsb as StyleBoxFlat).duplicate() as StyleBoxFlat
		f2.bg_color = inner
		f2.corner_radius_top_left = int(px)
		f2.corner_radius_top_right = int(px)
		f2.corner_radius_bottom_right = int(px)
		f2.corner_radius_bottom_left = int(px)
		_fallback.add_theme_stylebox_override("panel", f2)

	var icon_path := String(meta.get("icon_path", ""))
	var tex: Texture2D = null
	if not icon_path.is_empty() and ResourceLoader.exists(icon_path):
		tex = load(icon_path) as Texture2D
	_icon.texture = tex
	_icon.visible = tex != null
	_fallback.visible = tex == null

	var show := bool(meta.get("show_stacks", false)) and stacks > 1
	_stacks.visible = show
	_stacks.text = str(stacks) if show else ""
	_stacks.add_theme_font_size_override("font_size", maxi(int(round(px * 0.58)), 8))
	tooltip_text = String(meta.get("name", ""))
