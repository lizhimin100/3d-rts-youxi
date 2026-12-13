extends Control
## 职责：一张卡牌（**可编辑场景** `卡牌.tscn` 的根）——
##       画卡面（标题 / 类型徽章 / 图 / 描述 / 费用 / 星级 / 永恒顶饰）、
##       三种边框光晕（可释放 / 合法目标 / 非法目标）、抖动；
##       把"按下 / 移动 / 松手 / 右键"原样抛给 `卡牌动画层`。
## 属于：Screens/hud（屏幕像素层）
##
## 纪律：
##   · 静态布局全部在 `卡牌.tscn` 里（节点名就是契约），本脚本只做三件事：
##     绑定引用 → 写文本/数值 → 切样式/光晕/抖一下；
##   · **配色零写死**：三类卡 × 三态（普通 / 悬停 / 不可打出）的 StyleBoxFlat 全部来自
##     `Content/ui/styles/card_*.tres`，脚本里只 load 资源、切换资源；
##   · **本脚本不再自己动 position / scale / rotation**：位置、扇形角度、飞行、
##     悬停上浮、拖拽跟随全部由 `卡牌动画层` 用 Tween 独占（否则两套动画会打架）；
##   · 文案零写死中文（全部 I18n.t），卡名/描述来自 Content/data/*.json；
##   · 本脚本**不判断规则**：能不能打、缺什么，一律读 Model 给的 available / reason。
##
## 节点契约（改名要同步 卡牌.tscn 与 卡牌动画层.gd）：
##   Visual / Body / Title / StarBadge / TypeBar / TypeIcon / TypeText / Art / Desc /
##   RoleTag / Units / CostOrb / Cost / TypeBand / InnerFrame / PowerCrest / PowerLabel /
##   FreeGlow / GlowHot（可释放）/ GlowOk（合法目标）/ GlowBad（非法目标）

signal card_pressed(card: Control)
signal card_moved(card: Control, at: Vector2)
signal card_released(card: Control, at: Vector2, was_drag: bool)
signal card_cancelled(card: Control)
signal card_hovered(card: Control, on: bool)

## 观感调参的唯一读取口（矮屏字号补偿 / 描述高亮色）
const Juice := preload("res://Screens/world/art/juice_config.gd")
## 共享样式目录（所有卡面 StyleBoxFlat 都在这里，脚本里不写颜色）
const STYLE_DIR := "res://Content/ui/styles/"
## 三类卡的类型徽章图标（策略菱形战旗 / 建造方印 / 通用星环）
const BADGE_ICON_DIR := "res://Content/ui/icons/"
const KIND_STRATEGY := "strategy"
const KIND_BUILD := "build"
const KIND_GENERAL := "general"
## 三类卡 → 类型短标的 i18n key（脚本只查表，不写颜色、不写文案）
const KIND_KEYS := {
	"strategy": "card.type.strategy",
	"build": "card.type.build",
	"general": "card.type.general",
}

var card_id := ""
## 卡牌种类（**三类，2026-12-03 BATON_03A 起唯一口径**）：strategy / build / general。
## 兵与塔不再分卡类 —— 它们都是 strategy，区别只在产出的兵种自己（is_tower）。
var kind := KIND_STRATEGY
var role := ""
var cost := 0
var playable := true
var reason := "ok"
## 拖拽目标模式（Model 给：none_global / friendly_recruit_tile / empty_build_tile / any_building_tile）
var target_mode := "none_global"
## 生命周期（Model 给：normal / exhaust / power / temp_free_this_turn）
var lifecycle := "normal"
var star := 1
## 已锻造（BATON_13 营火）：卡名亮金 + `+` 尾缀；数值/费用仍以 Model 行为准。
var upgraded := false
## 本轮免费（三合一产物）：0 CP + 金色流光边框
var free := false
## 只读预览态（牌堆检视弹窗里用）：不响应拖拽/点击，只响应悬停放大
var preview := false

## BATON_F 附魔（事件 / 遗物 / 以后营火都从这条通道进来；一张卡最多一个）
var enchantment_id := ""
var enchantment_name := ""
var enchantment_desc := ""
var enchantment_icon := ""

var _pressed := false
var _press_at := Vector2.ZERO
var _dragging := false
var _hover := false
var _shake: Tween = null
## BATON_H2：卡名颜色规范（未升级纯白 / 已升级翠绿 + 尾缀 +）走 juice_config 唯一真源；
## 每个卡实例复制一份 LabelSettings，绝不改共享 .tres（否则会把所有卡一起改色）。
var _title_settings: LabelSettings = null
## 未升级版本的描述原文：用于找出"升级后发生变动的数值"，让它们显示翠绿。
var desc_base := ""

@onready var _visual: PanelContainer = %Visual
@onready var _band: Panel = %TypeBand
@onready var _frame: Panel = %InnerFrame
@onready var _title: Label = %Title
@onready var _stars: Label = %StarBadge
@onready var _type_bar: PanelContainer = %TypeBar
@onready var _type_icon: TextureRect = %TypeIcon
@onready var _type_text: Label = %TypeText
@onready var _art: TextureRect = %Art
@onready var _desc: RichTextLabel = %Desc
@onready var _role: Label = %RoleTag
@onready var _units: Label = %Units
@onready var _orb: PanelContainer = %CostOrb
@onready var _cost: Label = %Cost
@onready var _crest: PanelContainer = %PowerCrest
@onready var _crest_label: Label = %PowerLabel
@onready var _free_glow: Panel = %FreeGlow
@onready var _glow_hot: Control = %GlowHot
@onready var _glow_ok: Control = %GlowOk
@onready var _glow_bad: Control = %GlowBad
@onready var _enchant_ribbon: PanelContainer = %EnchantRibbon
@onready var _enchant_row: HBoxContainer = %EnchantRow
@onready var _enchant_label: Label = %EnchantLabel
@onready var _enchant_icon: TextureRect = %EnchantIcon

static var _re_hl: RegEx = null
static var _re_num: RegEx = null


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_STOP
	pivot_offset = size * 0.5
	mouse_entered.connect(_on_mouse_entered)
	mouse_exited.connect(_on_mouse_exited)
	if _title.label_settings != null:
		_title_settings = _title.label_settings.duplicate() as LabelSettings
		_title.label_settings = _title_settings
	_glow_hot.visible = false
	_glow_ok.visible = false
	_glow_bad.visible = false
	_enchant_ribbon.visible = false
	_apply_fonts()
	_apply_kind()
	_apply_state()


## 由 HUD 调用：把 Model/数据里的卡面写进节点。
## meta = { card_id, display_name, cost_cp, kind, card_type, lifecycle, star, free_this_turn,
##          units, available, reason, art, tag_line, desc, target_mode, tip }
func setup(meta: Dictionary) -> void:
	card_id = String(meta.get("card_id", ""))
	kind = String(meta.get("kind", KIND_STRATEGY))
	role = String(meta.get("role", ""))
	cost = int(meta.get("cost_cp", 0))
	playable = bool(meta.get("available", true))
	reason = String(meta.get("reason", "ok"))
	target_mode = String(meta.get("target_mode", "none_global"))
	lifecycle = String(meta.get("lifecycle", "normal"))
	star = int(meta.get("star", 1))
	upgraded = bool(meta.get("upgraded", false))
	free = bool(meta.get("free_this_turn", false))
	desc_base = String(meta.get("desc_base", ""))
	enchantment_id = String(meta.get("enchantment_id", ""))
	enchantment_name = String(meta.get("enchantment_name", ""))
	enchantment_desc = String(meta.get("enchantment_desc", ""))
	enchantment_icon = String(meta.get("enchantment_icon", ""))
	# BATON_H2 唯一规范：未升级 = 纯白；已升级 = 翠绿 + 名称末尾固定 `+`。
	# 数据里的升级名可能已经带 `+`（如 `card.attack_infantry.plus` = 「训练+」），
	# 这里只在末尾没有 `+` 时补一个 —— 永远恰好一个，不会出现 `++`。
	var display_name := String(meta.get("display_name", card_id))
	if upgraded and not display_name.ends_with("+"):
		display_name += "+"
	_title.text = display_name
	_apply_title_color()
	_cost.text = str(cost)
	_units.text = I18n.t("battle.card.units", {"n": int(meta.get("units", 0))}) \
		if int(meta.get("units", 0)) > 0 else ""
	_desc.text = _highlight(String(meta.get("desc", "")))
	_role.text = String(meta.get("tag_line", ""))
	_stars.text = "★".repeat(clampi(star - 1, 0, 2))
	var tex_path := String(meta.get("art", ""))
	if not tex_path.is_empty() and ResourceLoader.exists(tex_path):
		_art.texture = load(tex_path) as Texture2D
	_art.visible = _art.texture != null
	_apply_kind()
	_apply_state()
	_apply_fonts()
	_apply_enchant()
	var card_tip := String(meta.get("tip", ""))
	if not enchantment_id.is_empty():
		var line := I18n.t("run.card.enchant_tag", {"name": enchantment_name})
		card_tip = line if card_tip.is_empty() else card_tip + "\n" + line
	tooltip_text = I18n.t("battle.reason." + reason) if not playable else card_tip


## 附魔飘带（BATON_F）：只有刻了附魔的牌才出现；悬停给"名字 + 效果"的完整解释。
## 「链式提示」= 卡面 tooltip 先给一行【附魔 · 回响】，飘带自己再给详细说明。
func _apply_enchant() -> void:
	var on := not enchantment_id.is_empty()
	_enchant_ribbon.visible = on
	if not on:
		_enchant_icon.texture = null
		_enchant_ribbon.tooltip_text = ""
		return
	_enchant_label.text = enchantment_name if not enchantment_name.is_empty() else enchantment_id
	if not enchantment_icon.is_empty() and ResourceLoader.exists(enchantment_icon):
		_enchant_icon.texture = load(enchantment_icon) as Texture2D
	else:
		_enchant_icon.texture = null
	_enchant_icon.visible = _enchant_icon.texture != null
	var tip := enchantment_name
	if not enchantment_desc.is_empty():
		tip += "：" + enchantment_desc
	_enchant_ribbon.tooltip_text = tip


## 只读预览态（牌堆检视弹窗）：不接任何出牌输入，只保留悬停。
func set_preview(on: bool) -> void:
	preview = on
	playable = true
	_pressed = false
	_dragging = false
	_apply_state()


## 悬停 / 不可打出 两态都只是**换一份 StyleBoxFlat 资源**，不写颜色。
func _apply_state() -> void:
	var state := "normal"
	if not playable and not preview:
		state = "disabled"
	elif _hover:
		state = "hover"
	var body := _style("card_%s_%s.tres" % [kind, state])
	if body != null:
		_visual.add_theme_stylebox_override("panel", body)
	var orb_name := "card_cp_orb.tres"
	if not playable and not preview:
		orb_name = "card_cp_orb_disabled.tres"
	elif free:
		orb_name = "card_cp_orb_free.tres"
	var orb := _style(orb_name)
	if orb != null:
		_orb.add_theme_stylebox_override("panel", orb)
	_free_glow.visible = free


## 三类卡的固定件：色带 / 类型徽章底 / 徽章图标 / 暗金内框 / 永恒顶饰。
func _apply_kind() -> void:
	var band := _style("card_band_%s.tres" % kind)
	if band != null:
		_band.add_theme_stylebox_override("panel", band)
	var badge := _style("card_badge_%s.tres" % kind)
	if badge != null:
		_type_bar.add_theme_stylebox_override("panel", badge)
	var frame := _style("card_frame_%s.tres" % kind)
	if frame != null:
		_frame.add_theme_stylebox_override("panel", frame)
	var icon_path := "%scard_badge_%s.svg" % [BADGE_ICON_DIR, kind]
	if ResourceLoader.exists(icon_path):
		_type_icon.texture = load(icon_path) as Texture2D
	_type_text.text = I18n.t(String(KIND_KEYS.get(kind, KIND_KEYS[KIND_GENERAL])))
	# BATON_10：类型徽章本身就是词条入口 —— 悬停「策略」弹出「策略牌」的极简说明。
	_type_bar.mouse_filter = Control.MOUSE_FILTER_PASS
	_type_bar.tooltip_text = I18n.t("card.badge.strategy.desc") if kind == KIND_STRATEGY else ""
	# 词条顶饰：power = 永久（整场常驻）/ exhaust = 废除（打出后进废牌堆）。
	_crest.visible = lifecycle == "power" or lifecycle == "exhaust"
	if _crest.visible:
		_crest.mouse_filter = Control.MOUSE_FILTER_PASS
		_crest_label.text = I18n.t("card.badge.exhaust" if lifecycle == "exhaust" else "card.badge.power")
		_crest.tooltip_text = I18n.t("card.badge.exhaust.desc" if lifecycle == "exhaust" else "card.badge.power.desc")
	else:
		_crest.tooltip_text = ""


func _style(file: String) -> StyleBox:
	return load(STYLE_DIR + file) as StyleBox


## 矮屏（窗口物理高度 < 阈值）按 juice_config 的系数放大字号 —— 1600×720 下不糊。
func _apply_fonts() -> void:
	var boost := Juice.card_font_boost(_window_height())
	for lb in [_title, _stars, _type_text, _role, _units, _cost, _crest_label, _enchant_label]:
		var label := lb as Label
		if label == null:
			continue
		if not label.has_meta("base_fs"):
			label.set_meta("base_fs", label.get_theme_font_size("font_size"))
		label.add_theme_font_size_override("font_size",
			int(round(float(label.get_meta("base_fs")) * boost)))
	if _desc != null:
		if not _desc.has_meta("base_fs"):
			_desc.set_meta("base_fs", _desc.get_theme_font_size("normal_font_size"))
		_desc.add_theme_font_size_override("normal_font_size",
			int(round(float(_desc.get_meta("base_fs")) * boost)))


func _window_height() -> float:
	var win_h := float(DisplayServer.window_get_size().y)
	if win_h > 0.0:
		return win_h
	return get_viewport_rect().size.y


## 卡名颜色：未升级纯白 / 已升级翠绿（都在 juice_config.json › card_name）。
func _apply_title_color() -> void:
	var color := Juice.card_name_upgraded_color() if upgraded else Juice.card_name_base_color()
	if _title_settings != null:
		_title_settings.font_color = color
	_title.add_theme_color_override("font_color", color)


## 自检 / 截图唯一的卡名读数口：文本（含尾缀 +）与**真实生效**的 LabelSettings 颜色。
func title_visual_probe() -> String:
	var c := Color.WHITE
	if _title_settings != null:
		c = _title_settings.font_color
	return "text=%s|color=%s|upgraded=%d" % [_title.text, c.to_html(false), 1 if upgraded else 0]


## 自检用：描述真正提交给 RichTextLabel 的 bbcode（含升级变动数值的翠绿色码）。
func desc_visual_probe() -> String:
	return _desc.text if _desc != null else ""


## 描述里的关键数字与【建筑名】点亮成暗金（bbcode；颜色来自 juice_config）。
##
## 2026-12-04 BATON_3 重写（历史 bug：`0C86A]` / 裸露 `[/color]`）：
##   · 旧实现是"先整串跑【…】替换，再整串跑 \d+ 替换"。第二遍正则会**吃掉色码里的十六进制数字**
##     （`[color=#E0C86A]` → `[color=#E0[color=#E0C86A]0C86A]`…），于是卡面出现 `0C86A]`；
##   · 新实现：先按 `[`/`]` 把字符串切成「BBCode 标签」与「纯文本片段」，
##     **只对纯文本片段**做一次单遍扫描（`【…】` 或连续数字 → 包一层 color），标签原样透传；
##   · 一遍扫描 + 片段隔离 = 不可能出现嵌套色码、不可能误伤 `#RRGGBB`。
##   · 另外支持**字面 `\n`**：ui.csv 是单行 CSV，卡面换行用 `\n` 两个字符写，渲染前转成真换行。
##   · BATON_H2：升级后**发生变动的数值**（升级描述里新出现 / 变化了的数字）改用翠绿，
##     数据来源是同一张卡未升级版本的描述原文（RunCards 喂进来的 desc_base）。
func _highlight(text: String) -> String:
	if text.is_empty():
		return text
	if _re_hl == null:
		_re_hl = RegEx.new()
		# 【建筑名】 或 连续数字（先匹配括号名，避免名字里的数字被单独拆开）
		_re_hl.compile("(\u3010[^\u3011]*\u3011)|(\\d+)")
	if _re_num == null:
		_re_num = RegEx.new()
		_re_num.compile("\\d+")
	var src := text.replace("\\n", "\n")
	var color := Juice.card_highlight_color()
	var changed_color := "#" + Juice.card_upgraded_value_color().to_html(false)
	var base_numbers := {}
	if upgraded and not desc_base.is_empty():
		for m in _re_num.search_all(desc_base.replace("\\n", "\n")):
			base_numbers[m.get_string()] = true
	var out := ""
	var i := 0
	var n := src.length()
	while i < n:
		if src[i] == "[":
			var close := src.find("]", i)
			if close > i:
				out += src.substr(i, close - i + 1)   # 标签原样保留
				i = close + 1
				continue
		var next_tag := src.find("[", i)
		if next_tag < 0:
			next_tag = n
		out += _highlight_plain(src.substr(i, next_tag - i), color, changed_color, base_numbers)
		i = next_tag
	return out


## 纯文本片段的单遍高亮：命中项包一层 [color]，其余原样。绝不递归、绝不二次替换。
func _highlight_plain(chunk: String, color: String, changed_color: String,
		base_numbers: Dictionary) -> String:
	if chunk.is_empty():
		return chunk
	var out := ""
	var last := 0
	for m in _re_hl.search_all(chunk):
		var token := m.get_string()
		var use := color
		if not token.begins_with("\u3010") and not base_numbers.is_empty() \
				and not base_numbers.has(token):
			use = changed_color
		out += chunk.substr(last, m.get_start() - last)
		out += "[color=%s]%s[/color]" % [use, token]
		last = m.get_end()
	out += chunk.substr(last)
	return out


func _on_mouse_entered() -> void:
	_hover = true
	_apply_state()
	card_hovered.emit(self, true)


func _on_mouse_exited() -> void:
	_hover = false
	_apply_state()
	card_hovered.emit(self, false)


# ===========================================================================
# 边框光晕（三种，节点与样式都在 卡牌.tscn / Content/ui/styles 里）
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


## 被按住拖拽：切到悬停高亮态（位移由动画层负责）
func set_drag_visual(on: bool) -> void:
	_hover = on
	_apply_state()
	if not on:
		set_release_hot(false)
		set_aim_state("none")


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
	if preview:
		# 只读预览：牌堆检视弹窗里不许拖出牌
		return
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
