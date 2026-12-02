extends Control
## 职责：一张可打出的卡牌（**可编辑场景** `卡牌.tscn` 的根）——
##       画卡面（标题/图/描述/费用）、三种边框光晕（可释放 / 合法目标 / 非法目标）、抖动；
##       把"按下 / 移动 / 松手 / 右键"原样抛给 `卡牌动画层`。
## 属于：Screens/hud（屏幕像素层）
##
## 纪律：
##   · 静态布局全部在 `卡牌.tscn` 里（节点名就是契约），本脚本只做三件事：
##     绑定引用 → 写文本/数值 → 切光晕/抖一下；
##   · **本脚本不再自己动 position / scale / rotation**：位置、扇形角度、飞行、
##     悬停上浮、拖拽跟随全部由 `卡牌动画层` 用 Tween 独占（否则两套动画会打架）；
##   · 文案零写死中文（全部 I18n.t），卡名/描述来自 Content/data/*.json；
##   · 本脚本**不判断规则**：能不能打、缺什么，一律读 Model 给的 available / reason。
##
## 节点契约（改名要同步 卡牌.tscn 与 卡牌动画层.gd）：
##   Visual / Body / Title / Art / Desc / Foot / RoleTag / Units / CostOrb / Cost
##   GlowHot（可释放）/ GlowOk（合法目标）/ GlowBad（非法目标）

signal card_pressed(card: Control)
signal card_moved(card: Control, at: Vector2)
signal card_released(card: Control, at: Vector2, was_drag: bool)
signal card_cancelled(card: Control)
signal card_hovered(card: Control, on: bool)

var card_id := ""
## 卡牌种类（**五类，2026-12-02 起唯一口径**）：attack / defense / build / tactic / general。
## 它只决定色带与派系条文字；能不能打、缺什么，一律读 Model 给的 available / reason。
var kind := "attack"
var role := ""
var cost := 0
var playable := true
var reason := "ok"
## 拖拽目标模式（Model 给：none_global / friendly_recruit_tile / empty_build_tile / any_building_tile）
var target_mode := "none_global"

var _pressed := false
var _press_at := Vector2.ZERO
var _dragging := false
var _shake: Tween = null

@onready var _visual: PanelContainer = %Visual
@onready var _band: Panel = %TypeBand
@onready var _title: Label = %Title
@onready var _art: TextureRect = %Art
@onready var _desc: Label = %Desc
@onready var _role: Label = %RoleTag
@onready var _units: Label = %Units
@onready var _orb: PanelContainer = %CostOrb
@onready var _cost: Label = %Cost
@onready var _glow_hot: Control = %GlowHot
@onready var _glow_ok: Control = %GlowOk
@onready var _glow_bad: Control = %GlowBad


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_STOP
	pivot_offset = size * 0.5
	mouse_entered.connect(func() -> void: card_hovered.emit(self, true))
	mouse_exited.connect(func() -> void: card_hovered.emit(self, false))
	_glow_hot.visible = false
	_glow_ok.visible = false
	_glow_bad.visible = false


## 由 HUD 调用：把 Model/数据里的卡面写进节点。
## meta = { card_id, display_name, cost_cp, kind, units, available, reason, art, tint,
##          tag_line, desc, target_mode }
func setup(meta: Dictionary) -> void:
	card_id = String(meta.get("card_id", ""))
	kind = String(meta.get("kind", "train"))
	role = String(meta.get("role", ""))
	cost = int(meta.get("cost_cp", 0))
	playable = bool(meta.get("available", true))
	reason = String(meta.get("reason", "ok"))
	target_mode = String(meta.get("target_mode", "none_global"))
	_title.text = String(meta.get("display_name", card_id))
	_cost.text = str(cost)
	_units.text = I18n.t("battle.card.units", {"n": int(meta.get("units", 0))}) \
		if int(meta.get("units", 0)) > 0 else ""
	_desc.text = String(meta.get("desc", ""))
	_role.text = String(meta.get("tag_line", ""))
	var tex_path := String(meta.get("art", ""))
	if not tex_path.is_empty() and ResourceLoader.exists(tex_path):
		_art.texture = load(tex_path) as Texture2D
	_art.visible = _art.texture != null
	_apply_tint(meta)
	_apply_disabled()
	tooltip_text = I18n.t("battle.reason." + reason) if not playable else String(meta.get("tip", ""))


## 卡面配色（3 CP 经济）：**卡面本体保持浅色纸**（字最清楚），
## 大类只染三处 —— 顶部 5px 色条、卡面细描边、费用球（可打暖金 / 不可打暗铜）。
## 五类色带资源在 Content/ui/styles/card_band_*.tres，制作人可直接改。
const BAND_PATHS := {
	"attack": "res://Content/ui/styles/card_band_attack.tres",
	"defense": "res://Content/ui/styles/card_band_defense.tres",
	"build": "res://Content/ui/styles/card_band_build.tres",
	"tactic": "res://Content/ui/styles/card_band_tactic.tres",
	"general": "res://Content/ui/styles/card_band_general.tres",
}


func _apply_tint(meta: Dictionary) -> void:
	var tint := Color(String(meta.get("tint", "#C4553F")))
	var band_path := String(BAND_PATHS.get(kind, BAND_PATHS["attack"]))
	var band := load(band_path) as StyleBoxFlat
	if band != null:
		var b := band.duplicate() as StyleBoxFlat
		b.bg_color = tint
		_band.add_theme_stylebox_override("panel", b)
	var sb := _visual.get_theme_stylebox("panel")
	if sb is StyleBoxFlat:
		var flat := (sb as StyleBoxFlat).duplicate() as StyleBoxFlat
		flat.border_color = Color(tint.r, tint.g, tint.b, 0.85)
		_visual.add_theme_stylebox_override("panel", flat)
	var orb := _orb.get_theme_stylebox("panel")
	if orb is StyleBoxFlat:
		var of := (orb as StyleBoxFlat).duplicate() as StyleBoxFlat
		if playable:
			of.bg_color = Color(0.886, 0.698, 0.298, 0.98)
			of.border_color = Color(0.541, 0.373, 0.086, 1.0)
			_cost.add_theme_color_override("font_color", Color(0.129, 0.094, 0.024, 1.0))
		else:
			of.bg_color = Color(0.204, 0.173, 0.137, 0.95)
			of.border_color = Color(0.365, 0.322, 0.263, 0.9)
			_cost.add_theme_color_override("font_color", Color(0.616, 0.573, 0.502, 1.0))
		_orb.add_theme_stylebox_override("panel", of)


## 打不出去：整张卡压暗（只压卡面，不动根节点 —— 根节点的 modulate 留给飞行金光）
func _apply_disabled() -> void:
	var c := Color(1, 1, 1, 1) if playable else Color(0.82, 0.80, 0.77, 0.95)
	_visual.modulate = c
	_orb.modulate = c


# ===========================================================================
# 边框光晕（三种，节点与配色都在 卡牌.tscn 里）
# ===========================================================================
## 轨道 A：拖过判定线且规则允许 → 金色可释放光晕
func set_release_hot(on: bool) -> void:
	_glow_hot.visible = on
	if on:
		_glow_ok.visible = false


## 轨道 B：指向合法目标 → 翠绿；非法 → 暗红
func set_aim_state(state: String) -> void:
	_glow_ok.visible = state == "legal"
	_glow_bad.visible = state == "illegal"
	_glow_hot.visible = false
	if state == "legal" or state == "illegal":
		var t := create_tween()
		t.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
		var g := _glow_ok if state == "legal" else _glow_bad
		g.modulate.a = 0.45
		t.tween_property(g, "modulate:a", 1.0, 0.12)


## 被按住拖拽：卡面提亮一点（位移由动画层负责）
func set_drag_visual(on: bool) -> void:
	_visual.modulate = Color(1, 1, 1, 1) if on else _disabled_color()
	if not on:
		set_release_hot(false)
		set_aim_state("none")


func _disabled_color() -> Color:
	return Color(1, 1, 1, 1) if playable else Color(0.82, 0.80, 0.77, 0.95)


## 打不出去：左右抖动（"点一下直接生效"的反面）
func shake() -> void:
	if _shake != null and _shake.is_valid():
		_shake.kill()
	var x0 := _visual.position.x
	_shake = create_tween()
	_shake.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	for i in 4:
		var dx := 7.0 if i % 2 == 0 else -7.0
		_shake.tween_property(_visual, "position:x", x0 + dx, 0.045)
	_shake.tween_property(_visual, "position:x", x0, 0.06)


# ===========================================================================
# 输入：只转发，不做任何位移/规则判断
# ===========================================================================
func _gui_input(event: InputEvent) -> void:
	if event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		if mb.button_index == MOUSE_BUTTON_LEFT:
			if mb.pressed:
				# 打不出去的牌不进入拖拽（按下只抛给 HUD 去抖一下 + 说原因）
				_pressed = playable
				_press_at = mb.global_position
				card_pressed.emit(self)
				accept_event()
			else:
				_pressed = false
				var was_drag := _dragging
				_dragging = false
				card_released.emit(self, mb.global_position, was_drag)
				accept_event()
			return
		if mb.button_index == MOUSE_BUTTON_RIGHT and mb.pressed:
			# 拖拽中右键 = 取消（不用等松左键）
			card_cancelled.emit(self)
			accept_event()
			return
	if event is InputEventMouseMotion and _pressed and playable:
		var mm := event as InputEventMouseMotion
		if not _dragging and mm.global_position.distance_to(_press_at) > 7.0:
			_dragging = true
		if _dragging:
			card_moved.emit(self, mm.global_position)
			accept_event()
		return
	# 触控：Godot 默认把单指触摸模拟成鼠标事件；这里再兜一层，
	# 保证"按住拖 + 松手放"在没有鼠标模拟的设备上也能走同一条状态机。
	if event is InputEventScreenTouch:
		var st := event as InputEventScreenTouch
		if st.pressed:
			card_pressed.emit(self)
			_press_at = st.position
			_pressed = true
		else:
			_pressed = false
			var was := _dragging
			_dragging = false
			card_released.emit(self, st.position, was)
		accept_event()
	elif event is InputEventScreenDrag and _pressed:
		_dragging = true
		card_moved.emit(self, (event as InputEventScreenDrag).position)
		accept_event()
