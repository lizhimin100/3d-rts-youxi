extends PanelContainer
## 职责：**意图悬浮说明**（极简暖黑 + 暗金小浮窗）。
##       鼠标停在敌人头像上方的意图图标上时弹出，讲清"这名敌人本轮到底要干什么"：
##       标题（敌人名 · 意图类型）→ 一句话（由 i18n 模板 + 数值拼出）→ 出兵清单/盾量/强化 →
##       这条意图自己的风味说明（desc_key）。
## 属于：Screens/hud（跟着鼠标走，不参与布局）
##
## 纪律：
##   · 文案全部走 I18n；本脚本不写任何中文常量（唯一例外是下面这几个纯符号）；
##   · 浮窗只读传入的数据，不问 Model、不推规则；
##   · 位置由 `show_intent` 的锚点矩形决定：优先放在图标**上方**，贴边时自动翻到下方。

const MARGIN := 8.0
const GAP := 8.0
const MAX_W := 262.0

@onready var _title: Label = $VBox/Title
@onready var _head: Label = $VBox/Head
@onready var _squads: Label = $VBox/Squads
@onready var _flavor: Label = $VBox/Flavor

var _open := false


func _ready() -> void:
	visible = false
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	z_index = 40


## `enemy` = InfoDict 的一行；`intent` = 它的 intent 子字典；`anchor` = 意图图标的屏幕矩形。
func show_intent(enemy: Dictionary, intent: Dictionary, anchor: Rect2,
		unit_names: Dictionary = {}, vars: Dictionary = {}) -> void:
	if intent.is_empty():
		hide_tip()
		return
	var name_key := String(enemy.get("name_key", ""))
	var who := I18n.t(name_key) if not name_key.is_empty() else String(enemy.get("id", ""))
	var type_label := I18n.t("intent.type." + String(intent.get("type", "attack")))
	_title.text = "%s · %s" % [who, type_label]
	_title.add_theme_color_override("font_color", _color(String(intent.get("color", "#D9B55C"))))

	# 标题模板的占位参数由 Model 给（n / units / block / status / stacks / scope）；
	# 这里只把 status / scope 换成**本地化后的词**，模板本身仍在 ui.csv。
	var params: Dictionary = (intent.get("params", {}) as Dictionary).duplicate()
	var buff := String(intent.get("buff_status", ""))
	var debuff := String(intent.get("debuff_status", ""))
	var status_key := "status." + (buff if not buff.is_empty() else debuff) + ".name"
	if not buff.is_empty() or not debuff.is_empty():
		params["status"] = I18n.t(status_key)
	params["scope"] = I18n.t("intent.scope." + String(intent.get("buff_scope", "this_round")))
	# 模板里的 {变量}：先铺意图定义里的数值（{count}/{intent_value}/{enemy.max_hp}…），
	# 再用本轮的运行时参数覆盖（{n}/{block}/{towers}…）—— 两套都在 ui.csv 里可写。
	var merged := vars.duplicate()
	for k in params.keys():
		merged[k] = params[k]
	_head.text = I18n.tc(String(intent.get("text_key", "")), merged)

	var lines: Array[String] = []
	for row in intent.get("squads", []):
		var sq: Dictionary = row
		var uid := String(sq.get("unit", ""))
		var uname := String(unit_names.get(uid, uid))
		lines.append(I18n.t("intent.tip.squad", {"name": uname, "n": int(sq.get("count", 0))}))
	var block := int(intent.get("block", 0))
	if block > 0:
		lines.append(I18n.t("intent.tip.block", {"n": block}))
	# 2026-11-28 第 6 棒：defend 的物理形态 = 战场防御塔（这才是玩家要读的那一行）。
	var towers := int(intent.get("towers", 0))
	if towers > 0:
		lines.append(I18n.t("intent.tip.towers", {"n": towers}))
	if not buff.is_empty():
		lines.append(I18n.t("intent.tip.buff", {
			"status": I18n.t("status." + buff + ".name"),
			"n": int(intent.get("buff_stacks", 1)),
			"scope": params["scope"]}))
	if not debuff.is_empty():
		lines.append(I18n.t("intent.tip.debuff", {
			"status": I18n.t("status." + debuff + ".name"),
			"n": int(intent.get("debuff_stacks", 1))}))
	if lines.is_empty():
		lines.append(I18n.t("intent.tip.none"))
	_squads.text = "\n".join(lines)
	_squads.visible = true

	var desc_key := String(intent.get("desc_key", ""))
	_flavor.text = I18n.tc(desc_key, merged) if not desc_key.is_empty() else ""
	_flavor.visible = not _flavor.text.is_empty()

	visible = true
	_open = true
	# 先让容器算完尺寸，再决定摆哪儿（否则第一帧高度是 0，会压到图标上）。
	await get_tree().process_frame
	if not _open:
		return
	_place(anchor)


## 摆位：优先放在图标**正上方**；上方放不下就挪到图标**左侧**（免得盖住头像本身）；
## 左侧也没地方才落到下方。三条都贴着视口边缘夹紧。
func _place(anchor: Rect2, prefer_left: bool = false) -> void:
	var vp := get_viewport_rect().size
	var w := maxf(size.x, 200.0)
	var h := size.y
	var x := clampf(anchor.position.x + anchor.size.x * 0.5 - w * 0.5,
		MARGIN, maxf(vp.x - w - MARGIN, MARGIN))
	var y := anchor.position.y - h - GAP
	# 右侧敌人气泡：优先放**左侧**（上方会盖住敌人头像，玩家看不到脸）。
	if prefer_left:
		var left_first := anchor.position.x - w - GAP
		if left_first >= MARGIN:
			global_position = Vector2(left_first, clampf(anchor.get_center().y - h * 0.5,
				MARGIN, maxf(vp.y - h - MARGIN, MARGIN)))
			return
	if y < MARGIN:
		# 上方没地方：挪到图标左侧，纵向跟图标对齐
		var left_x := anchor.position.x - w - GAP
		if left_x >= MARGIN:
			global_position = Vector2(left_x, clampf(anchor.get_center().y - h * 0.5,
				MARGIN, maxf(vp.y - h - MARGIN, MARGIN)))
			return
		y = anchor.position.y + anchor.size.y + GAP
	y = clampf(y, MARGIN, maxf(vp.y - h - MARGIN, MARGIN))
	global_position = Vector2(x, y)


## 通用两段式浮窗：标题 + 一段正文（右侧敌人气泡悬停用；正文里可以有真实数值）。
## 与 `show_intent` 共用同一个暖黑暗金面板与贴边逻辑，只是不显示出兵清单。
func show_custom(title: String, body: String, anchor: Rect2) -> void:
	_title.text = title
	_title.add_theme_color_override("font_color", Color(0.851, 0.710, 0.361, 1.0))
	_head.text = body
	_squads.text = ""
	_squads.visible = false
	_flavor.text = ""
	_flavor.visible = false
	visible = true
	_open = true
	await get_tree().process_frame
	if not _open:
		return
	_place(anchor, true)


func hide_tip() -> void:
	_open = false
	visible = false


func probe_text() -> String:
	return "tip=%s" % ("1" if visible else "0")


func is_open() -> bool:
	return visible


func _color(hex: String) -> Color:
	var c := Color(hex)
	return c if c.a > 0.0 else Color(0.851, 0.710, 0.361, 1.0)
