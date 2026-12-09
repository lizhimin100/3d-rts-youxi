extends Control
## 职责：**一个**状态徽章（26~30px）——暖曜石底 + 绿/红描边 + 图标 + 粗体层数。
## 属于：Screens/hud（可编辑场景 `状态徽章.tscn`；玩家 / 敌人共用）
##
## 口径（BATON_D）：
##   · 底与描边**不读数据表的颜色**：底 = juice.status_ui.badge_base_color（暖曜石），
##     描边 = 增益绿 / 负面红（色弱也能一眼分正负）；图标本身仍由 status_effects.json 给；
##   · 层数 = 剩余回合，>1 才画数字（1 层不画，和 StS 一致）；
##   · 弹性入场：1.6x → 1.0x（参数在 juice_config，脚本不写死）；
##   · 本节点是悬停热区（mouse_filter=STOP），hover 只发信号，不自己开提示。

signal badge_hovered(rect: Rect2)
signal badge_unhovered

const Juice := preload("res://Screens/world/art/juice_config.gd")
const CHIP_STYLE := preload("res://Content/ui/styles/status_chip.tres")

@onready var _base: Panel = $Base
@onready var _icon: TextureRect = $Icon
@onready var _stacks: Label = $Stacks

var status_id := ""
var _px := 28.0


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_STOP
	mouse_entered.connect(_on_enter)
	mouse_exited.connect(_on_exit)


## 填充一枚徽章。payload 由徽章栏拼好并保存在 `hover_payload`，这里只负责画。
func apply(meta: Dictionary, stacks: int, px: float) -> void:
	status_id = String(meta.get("id", ""))
	_px = maxf(px, 12.0)
	custom_minimum_size = Vector2(_px, _px)
	size = Vector2(_px, _px)
	pivot_offset = Vector2(_px, _px) * 0.5
	var debuff := bool(meta.get("is_debuff", false))

	# 底：共享 StyleBoxFlat 复制一份再染色（不改共享资源）
	var sb := CHIP_STYLE.duplicate() as StyleBoxFlat
	if sb != null:
		sb.bg_color = Juice.status_badge_base_color()
		sb.border_color = Juice.status_badge_rim_color(debuff)
		var bw := Juice.status_badge_rim_width()
		sb.border_width_left = bw
		sb.border_width_top = bw
		sb.border_width_right = bw
		sb.border_width_bottom = bw
		sb.corner_radius_top_left = int(_px)
		sb.corner_radius_top_right = int(_px)
		sb.corner_radius_bottom_right = int(_px)
		sb.corner_radius_bottom_left = int(_px)
		_base.add_theme_stylebox_override("panel", sb)

	var inset := maxf(_px * 0.12, 2.0)
	_icon.position = Vector2(inset, inset)
	_icon.size = Vector2(_px - inset * 2.0, _px - inset * 2.0)
	var path := String(meta.get("icon_path", ""))
	_icon.texture = load(path) as Texture2D if (not path.is_empty() and ResourceLoader.exists(path)) else null
	_icon.visible = _icon.texture != null

	var show := stacks > 1
	_stacks.visible = show
	_stacks.text = str(stacks) if show else ""
	_stacks.add_theme_font_size_override("font_size", maxi(int(round(_px * Juice.status_badge_count_ratio())), 9))
	_stacks.add_theme_color_override("font_color", Juice.status_badge_count_color())
	_stacks.add_theme_color_override("font_outline_color", Color(0.04, 0.03, 0.02, 0.95))
	_stacks.add_theme_constant_override("outline_size", maxi(int(round(_px * 0.18)), 2))
	_stacks.position = Vector2(0, _px * 0.34)
	_stacks.size = Vector2(_px - maxf(_px * 0.08, 1.0), _px * 0.66)
	tooltip_text = String(meta.get("name", status_id))


## 施加瞬间的弹入（1.6x → 1.0x）。
func pop_in() -> void:
	if not is_inside_tree():
		return
	var from := Juice.status_pop_from_scale()
	scale = Vector2(from, from)
	modulate.a = 0.0
	var tw := create_tween().set_parallel(true)
	tw.set_trans(Tween.TRANS_BACK).set_ease(Tween.EASE_OUT)
	tw.tween_property(self, "scale", Vector2.ONE, Juice.status_pop_in_sec())
	tw.tween_property(self, "modulate:a", 1.0, Juice.status_pop_in_sec() * 0.6)


func _on_enter() -> void:
	badge_hovered.emit(get_global_rect())


func _on_exit() -> void:
	badge_unhovered.emit()


func probe() -> String:
	return "%s×%s" % [status_id, _stacks.text if _stacks.visible else "1"]
