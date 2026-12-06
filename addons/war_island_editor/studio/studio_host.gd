@tool
extends Control
## 数据工作台的**运行时宿主**（给 run-game --shot / 无头自检用）。
## 编辑器里的主屏不走这里：plugin.gd 直接把 StudioRoot.cs 挂进主屏。
## 为什么还要这个场景：截图流程必须有一个"普通场景"入口，否则只能开编辑器才能看外观。
## 纪律：本文件只做"挂载 + 探针转发"，不许写任何玩法文案。

const STUDIO_SCRIPT := "res://addons/war_island_editor/studio/StudioRoot.cs"
## 必须与 StudioRoot.StudioApiVersion() / plugin.gd 的常量一致。
const STUDIO_API_VERSION := "baton14-2026-12-06"

## 截图/自检探针：debug_select_row 之后这里就是行编辑器的一行读数
## （形如 sheet=buildings row=1 fields=3 kinds=line,option,text extra=1）。
var row_editor_probe := ""
## 敌人主从页探针（enemies=1 enemy=gnoll_warlord hp=112~128 intents=5 ...）。
var enemy_probe := ""
## 可见文案英文残留扫描结果（PASS/FAIL + 明细）。
var label_audit := ""
## 敌人页布局探针（各控件像素尺寸）。
var layout_probe := ""
## 气泡编辑真实写回探针（PASS bubble=...）。
var bubble_probe := ""
## 敌人数值 / 新状态 / 词条骨架探针（PASS enemies=...）。
var enemy_data_probe := ""
## 意图表单滚动探针（PASS value=... max=...）。
var scroll_probe := ""


func _ready() -> void:
	set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	if not ClassDB.class_exists("CSharpScript"):
		_label(_diag("editor.fallback.no_cs", "This Godot build has no C# support; the studio cannot start."))
		return
	if not ResourceLoader.exists(STUDIO_SCRIPT, "Script"):
		_label(_diag("editor.fallback.no_build", "The studio C# assembly is not built yet; run dotnet build first."))
		return
	var script := load(STUDIO_SCRIPT) as Script
	if script == null:
		_label(_diag("editor.fallback.load_failed", "Failed to load the studio script (corrupt assembly?)."))
		return
	var root := script.new() as Control
	if root == null:
		_label(_diag("editor.fallback.create_failed", "Failed to instantiate the studio."))
		return
	# 旧 DLL：挂上去只会刷 Nonexistent 'String' constructor. + 六张表全空。
	# 先比对 API 版本，直接给出可执行的失败原因。
	var version := ""
	if root.has_method("StudioApiVersion"):
		version = str(root.call("StudioApiVersion"))
	if version != STUDIO_API_VERSION:
		_label(_diag("editor.fallback.stale", "The studio assembly is stale (found %s, expected %s); run dotnet build again.") % [version, STUDIO_API_VERSION])
		root.free()
		return
	add_child(root)
	root.name = "studio_root"
	# 全屏锚点由容器负责；这里不要再写 root.size，否则 Godot 会警告
	# "Nodes with non-equal opposite anchors will have their size overridden after _ready()"。
	root.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	root.visible = true
	_refresh_probe()


## 截图/自检：选中数据表第 row 行（真实 Tree 选中 → 行编辑器控件出现）。
func debug_select_row(row: int) -> String:
	var studio := _studio()
	if studio == null:
		row_editor_probe = "no studio_root"
		return row_editor_probe
	if not studio.has_method("ForceSelectRow"):
		row_editor_probe = "no ForceSelectRow"
		return row_editor_probe
	# 用 str() 而不是 String()：C# 方法缺失/返回 null 时 String(null) 会抛
	# Invalid call. Nonexistent 'String' constructor.，把真正的"方法没装配上"淹没掉。
	row_editor_probe = str(studio.call("ForceSelectRow", row))
	_refresh_probe()
	return row_editor_probe


## 截图/自检：切到第 index 个页签（0=卡牌 … 4=敌人与意图 … 6=界面文案）。
func debug_page(index: int) -> String:
	var studio := _studio()
	if studio == null:
		return "no studio_root"
	studio.call("ForceSubTab", index)
	_refresh_probe()
	return str(studio.call("ProbeText"))


## 截图/自检：在敌人主从页选中第 index 名敌人（左列第 index 行）。
func debug_enemy(index: int) -> String:
	var studio := _studio()
	if studio == null:
		return "no studio_root"
	studio.call("ForceSubTab", 4)
	studio.call("ForceSelectEnemy", index)
	_refresh_probe()
	return enemy_probe


## 截图/自检：按 id 选中敌人（敌人顺序会随数据表变动，配方不该依赖下标）。
func debug_enemy_by_id(id: String) -> String:
	var studio := _studio()
	if studio == null:
		return "no studio_root"
	studio.call("ForceSubTab", 4)
	studio.call("ForceSelectEnemyById", id)
	_refresh_probe()
	return enemy_probe


## 截图/自检：在敌人主从页选中第 index 条意图（右下表单会整体重建）。
func debug_intent(index: int) -> String:
	var studio := _studio()
	if studio == null:
		return "no studio_root"
	studio.call("ForceSelectIntent", index)
	_refresh_probe()
	return enemy_probe


## 截图/自检：像真人一样改气泡文本框（走 TextEdit 的真实写回链）。
func debug_enemy_bubble(text: String) -> String:
	var studio := _studio()
	if studio == null:
		return "no studio_root"
	bubble_probe = str(studio.call("ForceEnemyBubble", text))
	_refresh_probe()
	return bubble_probe


## 截图/自检：像真人一样改失败气泡文本（BATON_14 头像裂开遗言）。
func debug_enemy_defeat(text: String) -> String:
	var studio := _studio()
	if studio == null:
		return "no studio_root"
	var out := str(studio.call("ForceEnemyDefeat", text))
	bubble_probe = out
	_refresh_probe()
	return out


## 截图/自检：从两个血量输入框改区间（下限 > 上限会自动对调）。
func debug_enemy_hp(min_hp: int, max_hp: int) -> String:
	var studio := _studio()
	if studio == null:
		return "no studio_root"
	var out := str(studio.call("ForceEnemyHpRange", min_hp, max_hp))
	_refresh_probe()
	return out


## 截图/自检：把敌人意图表单滚到顶部/底部（0 = 顶部，1 = 底部）。
func debug_enemy_form_scroll(ratio: float) -> String:
	var studio := _studio()
	if studio == null:
		return "FAIL no studio_root"
	scroll_probe = str(studio.call("ForceEnemyFormScroll", ratio))
	return scroll_probe


## 截图/自检：跑一遍气泡写回无损探针（只改内存，不落盘）。
func debug_bubble_roundtrip() -> String:
	var studio := _studio()
	if studio == null:
		return "FAIL no studio_root"
	bubble_probe = str(studio.call("RunBubbleRoundTrip"))
	return bubble_probe


## 截图/自检：敌人页数据骨架探针（血量区间 / 意图名 / 新状态 / 词条）。
func debug_enemy_data() -> String:
	var studio := _studio()
	if studio == null:
		return "FAIL no studio_root"
	enemy_data_probe = str(studio.call("RunEnemyDataProbe"))
	return enemy_data_probe


## 截图/自检：读敌人页各控件的真实像素尺寸（排查"表单被挤成一列字"）。
func debug_layout() -> String:
	var studio := _studio()
	if studio == null:
		return "no studio_root"
	layout_probe = str(studio.call("LayoutProbe"))
	return layout_probe


## 截图/自检：跑一次可见文案英文残留扫描（工作台自己扫自己）。
func debug_label_audit() -> String:
	var studio := _studio()
	if studio == null:
		return "no studio_root"
	label_audit = str(studio.call("VisibleTextAudit"))
	return label_audit


## 截图/自检：跑一次全页签遍历（含敌人主从切换），返回 PASS/FAIL 一行。
func debug_traversal() -> String:
	var studio := _studio()
	if studio == null:
		return "FAIL no studio_root"
	return str(studio.call("RunTabTraversal"))


func _studio() -> Node:
	return get_node_or_null("studio_root")


func _refresh_probe() -> void:
	var studio := _studio()
	if studio == null:
		return
	if studio.has_method("EnemyProbe"):
		enemy_probe = str(studio.call("EnemyProbe"))
	if studio.has_method("VisibleTextAudit"):
		label_audit = str(studio.call("VisibleTextAudit"))


func _label(message: String) -> void:
	var lbl := Label.new()
	lbl.text = message
	lbl.position = Vector2(24, 24)
	lbl.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	lbl.custom_minimum_size = Vector2(760, 0)
	add_child(lbl)


## 读取一条开发者诊断文案：走 Content/i18n/ui.csv，避免在 .gd 里写死中文。
## 只在失败态调用；CSV 打不开就退回英文兜底 —— 绝不因为"缺少提示文案"再崩一次。
func _diag(key: String, fallback: String) -> String:
	var f := FileAccess.open("res://Content/i18n/ui.csv", FileAccess.READ)
	if f == null:
		return fallback
	var header := f.get_csv_line()
	var zh := header.find("zh")
	if zh < 0:
		f.close()
		return fallback
	while not f.eof_reached():
		var row := f.get_csv_line()
		if row.size() > zh and row[0] == key:
			var text := row[zh]
			f.close()
			return text if not text.is_empty() else fallback
	f.close()
	return fallback
