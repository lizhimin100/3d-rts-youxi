extends PanelContainer
## 职责：**规划期「格子详情」浮窗**（2026-11-28 第 1 棒）—— 点 6×3 棋盘任意一格弹出。
## 属于：Screens/hud（独立可编辑 .tscn，暖黑暗金母版）
##
## 数据全部来自 Model 的 `CampaignTileInfo`（只读）：
##   · 坐标 / 建筑名 / 星级 / 叠打 / 空格是否可按列落子；
##   · 实时空间加成（layers / units_add / range_add / tags）—— 不在这里重算粮食/视野规则；
##   · 该格待命单位（按兵种聚合的人数）。
##
## 纪律：文案全部走 I18n（tile.*）；本浮窗没有按钮、没有任何写操作。

@onready var _title: Label = %TileTitle
@onready var _sub: Label = %TileSub
@onready var _buff_list: VBoxContainer = %BuffList
@onready var _garrison_list: VBoxContainer = %GarrisonList
@onready var _hint: Label = %TileHint
@onready var _buff_caption: Label = $Body/BuffCaption
@onready var _garrison_caption: Label = $Body/GarrisonCaption

var _open := false


func _ready() -> void:
	visible = false
	_open = false
	# 面板内的分组标题也走 i18n（场景里写的是英文占位，运行时统一换）
	_buff_caption.text = I18n.t("tile.buffs")
	_garrison_caption.text = I18n.t("tile.garrison")


func is_open() -> bool:
	return _open


## info = ModelBridge CampaignTileInfo；screen_pos = 格子中心的屏幕坐标（浮窗尽量贴着它）。
## vars = 这栋建筑的模板变量（units.json / planning.json 的当前数值），给 building.<id>.tip 用。
func show_info(info: Dictionary, screen_pos: Vector2, vars: Dictionary = {}) -> void:
	if info.is_empty() or not bool(info.get("ok", false)):
		hide_info()
		return
	var tile := int(info.get("tile", 0))
	var col := int(info.get("col", -1)) + 1
	var row := int(info.get("row", -1)) + 1
	_title.text = I18n.t("tile.title", {"tile": tile, "col": col, "row": row})
	var star := int(info.get("star", 0))
	var empty := bool(info.get("empty", true))
	var bid := String(info.get("building", ""))
	if empty:
		_sub.text = I18n.t("tile.empty")
	else:
		var bname := String(info.get("building_name", bid))
		# 建筑名同样来自 ui.csv（编辑器「建筑悬停提示」里能改），没有 key 才用 JSON 的 display_name
		var name_key := "building." + bid
		if not bid.is_empty() and I18n.has(name_key):
			bname = I18n.t(name_key)
		_sub.text = I18n.t("tile.building", {"name": bname, "star": star})
	_fill_buffs(info)
	_fill_garrison(info)
	var placeable := bool(info.get("placeable", false))
	var next_fill := bool(info.get("next_fill", false))
	if empty:
		_hint.text = I18n.t("tile.placeable") if placeable else I18n.t("tile.not_placeable")
		if next_fill:
			_hint.text = I18n.t("tile.next_fill")
	else:
		_hint.text = I18n.t("tile.stack", {"stack": int(info.get("stack", 0))}) \
			if int(info.get("stack", 0)) > 0 else I18n.t("tile.built_hint")
	# 建筑悬停说明：ui.csv 的 building.<id>.tip（可写 {hp}/{armor}/{aura_value}）。
	# 没有这条 key 就什么都不加 —— 绝不把 id 冒充说明塞给玩家。
	var tip_key := "building." + bid + ".tip"
	if not empty and not bid.is_empty() and I18n.has(tip_key):
		var tip := I18n.tc(tip_key, vars)
		if not tip.is_empty():
			_hint.text += "\n" + tip
	visible = true
	_open = true
	reset_size()
	_place(screen_pos)


## **智能贴边定位**（2026-11-28 第 6 棒）：
##   ① 优先放在格子**右侧**（不挡棋盘中心），放不下换左侧，再不行才上下；
##   ② 任何候选都必须**完整落在安全区**（避开顶栏 / 手牌区 / 屏幕边缘）；
##   ③ 最后一道闸：如果算出来的矩形还是压住了被检查的那一格，就推到另一边；
##   ④ 绝不越出视口 —— 宁可贴边也不出屏。
func _place(anchor: Vector2) -> void:
	var vp := get_viewport_rect().size
	var w := size.x
	var h := size.y
	var pad := 18.0
	var top_limit := 124.0                 # 顶栏下沿
	var bottom_limit := vp.y - 164.0       # 手牌区上沿
	var gap := 26.0
	# 被检查格子的"禁压框"（格子投影大约 96×56 像素）
	var keep := Rect2(anchor - Vector2(48.0, 28.0), Vector2(96.0, 56.0))
	var candidates: Array[Vector2] = [
		Vector2(anchor.x + gap + 48.0, anchor.y - h * 0.5),          # 右
		Vector2(anchor.x - w - gap - 48.0, anchor.y - h * 0.5),      # 左
		Vector2(anchor.x - w * 0.5, anchor.y - h - gap - 22.0),      # 上
		Vector2(anchor.x - w * 0.5, anchor.y + gap + 22.0),          # 下
	]
	var best := candidates[0]
	var found := false
	for c in candidates:
		var r := Rect2(c, Vector2(w, h))
		var inside := r.position.x >= pad and r.position.y >= top_limit \
			and r.position.x + w <= vp.x - pad and r.position.y + h <= bottom_limit
		if not inside:
			continue
		if r.intersects(keep):
			continue
		best = c
		found = true
		break
	if not found:
		# 没有完美位置：贴到右侧并夹紧，再靠"换边"躲开被检查格
		var x := clampf(anchor.x + gap + 48.0, pad, maxf(vp.x - w - pad, pad))
		var y := clampf(anchor.y - h * 0.5, top_limit, maxf(bottom_limit - h, top_limit))
		if Rect2(Vector2(x, y), Vector2(w, h)).intersects(keep):
			var left_x := clampf(anchor.x - w - gap - 48.0, pad, maxf(vp.x - w - pad, pad))
			if not Rect2(Vector2(left_x, y), Vector2(w, h)).intersects(keep):
				x = left_x
			else:
				y = clampf(anchor.y + gap + 22.0, top_limit, maxf(bottom_limit - h, top_limit))
		best = Vector2(x, y)
	global_position = best


func hide_info() -> void:
	visible = false
	_open = false


func _fill_buffs(info: Dictionary) -> void:
	for c in _buff_list.get_children():
		(c as Control).visible = false
	var lines: Array[String] = []
	var tags: Array = info.get("tags", [])
	for tag in tags:
		var key := "tile.tag." + String(tag)
		lines.append(I18n.t(key) if I18n.has(key) else String(tag))
	var layers: Dictionary = info.get("layers", {})
	for key in layers.keys():
		var lk := "tile.layer." + String(key)
		var lname := I18n.t(lk) if I18n.has(lk) else String(key)
		lines.append(I18n.t("tile.layer.line", {"name": lname, "n": int(layers[key])}))
	var units_add := int(info.get("units_add", 0))
	if units_add > 0:
		lines.append(I18n.t("tile.buff.units", {"n": units_add}))
	var range_add := int(round(float(info.get("range_add", 0.0))))
	if range_add > 0:
		lines.append(I18n.t("tile.buff.range", {"n": range_add}))
	if lines.is_empty():
		lines.append(I18n.t("tile.buff.none"))
	var slots := _buff_list.get_children()
	for i in range(mini(lines.size(), slots.size())):
		var lb := slots[i] as Label
		lb.text = lines[i]
		lb.visible = true


func _fill_garrison(info: Dictionary) -> void:
	for c in _garrison_list.get_children():
		(c as Control).visible = false
	var rows: Array = info.get("garrison", [])
	var slots := _garrison_list.get_children()
	if rows.is_empty():
		(slots[0] as Label).text = I18n.t("tile.garrison.none")
		(slots[0] as Label).visible = true
		return
	for i in range(mini(rows.size(), slots.size())):
		var row: Dictionary = rows[i]
		var lb := slots[i] as Label
		lb.text = I18n.t("tile.garrison.line", {
			"name": String(row.get("display_name", row.get("unit_id", ""))),
			"n": int(row.get("count", 0)),
			"star": int(row.get("star", 1)),
		})
		lb.visible = true


func probe_text() -> String:
	return "open=%d" % (1 if _open else 0)
