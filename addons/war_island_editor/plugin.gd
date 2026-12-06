@tool
extends EditorPlugin
## 战争原岛开发者数据工作台 · Godot 编辑器主屏插件（入口）
##
## 这一层只做四件事，**不许**再长出业务：
##   1. 认领主屏页签（_has_main_screen / _get_plugin_name / _get_plugin_icon）——
##      页签的名字、图标、位置由 plugin.cfg 与下面两个函数决定，2026-11-29 整块重写时**原样保留**；
##   2. 把 C# 工作室（addons/war_island_editor/studio/StudioRoot.cs）挂进主屏；
##   3. 跟随主屏尺寸做全屏布局；
##   4. 提供两个命令行自检口：--dev-editor-selftest / --dev-editor-shot=<png>。
##
## 历史：旧实现加载 Screens/scenes/dev_editor.tscn（五页签表单：单位/建筑/布局卡/遭遇卡/组装）。
## 那套 UI 已于 2026-11-29 整体下线（Screens/editor 下的页面脚本已删），
## 现在主屏里是「数值配置 / 说明文案」双工作台。

const STUDIO_SCRIPT := "res://addons/war_island_editor/studio/StudioRoot.cs"
const CFG := "res://addons/war_island_editor/plugin.cfg"
## 必须与 StudioRoot.StudioApiVersion() 一致；改宿主依赖的方法名/签名时三处一起改。
const STUDIO_API_VERSION := "baton14-2026-12-06"

## 主屏根（C# StudioRoot）。为 null 时 _fallback 会顶上来，页签不至于变成空白。
var _root: Control = null
var _fallback: Control = null
var _ms: Control = null
var _plugin_name := ""
## 没挂上 C# 工作室时给策划看的具体原因（未构建 / DLL 过期）。
var _fallback_reason := ""


func _enter_tree() -> void:
	_plugin_name = _read_name()
	_ms = get_editor_interface().get_editor_main_screen()
	_root = _instantiate_studio()
	if _root == null:
		_fallback = _build_fallback()
		get_editor_interface().get_editor_main_screen().add_child(_fallback)
		# 主屏按 Control 的 name 索引；让它和插件页签名一致，set_main_screen_editor 才找得到
		_fallback.name = _plugin_name
		_fallback.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		_fallback.size_flags_vertical = Control.SIZE_EXPAND_FILL
		_fallback.visible = false
		_ms.resized.connect(_sync_size)
		_sync_size.call_deferred()
		push_warning("[WarIslandStudio] the studio C# assembly is unavailable; run dotnet build first.")
		return
	get_editor_interface().get_editor_main_screen().add_child(_root)
	# 主屏按 Control 的 name 索引 —— 必须在入树之后再钉名字（C# _Ready 里会改 name）
	_root.name = _plugin_name
	_root.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_root.size_flags_vertical = Control.SIZE_EXPAND_FILL
	_ms.resized.connect(_sync_size)
	_root.visible = false
	_sync_size.call_deferred()

	var args := OS.get_cmdline_user_args()
	for a in args:
		if a.begins_with("--dev-editor-shot="):
			_shot_to.call_deferred(a.substr(18))
			return
	if "--dev-editor-selftest" in args:
		_selftest.call_deferred()
		return
	if "--dev-editor-check" in args:
		_savecheck.call_deferred()
		return
	if not ("--no-dev-editor-open" in args):
		_open_tab.call_deferred()


func _exit_tree() -> void:
	for node in [_root, _fallback]:
		if node != null and node.get_parent() != null:
			node.get_parent().remove_child(node)
			node.queue_free()
	_root = null
	_fallback = null


func _has_main_screen() -> bool:
	return true


func _get_plugin_name() -> String:
	if _plugin_name.is_empty():
		_plugin_name = _read_name()
	if _plugin_name.is_empty():
		return "War Island Studio"
	return _plugin_name


## 图标与 2026-11-29 之前完全一致：16x16 深岩底 + 冷蓝边 + 金色对角 + 绿色竖点。
func _get_plugin_icon() -> Texture2D:
	var img := Image.create(16, 16, false, Image.FORMAT_RGBA8)
	img.fill(Color(0, 0, 0, 0))
	for y in range(2, 14):
		for x in range(2, 14):
			img.set_pixel(x, y, Color("#1B2230"))
	for x in range(2, 14):
		img.set_pixel(x, 2, Color("#4EA1FF"))
		img.set_pixel(x, 13, Color("#2B3548"))
	for y in range(3, 13):
		img.set_pixel(2, y, Color("#4EA1FF"))
		img.set_pixel(13, y, Color("#2B3548"))
	for i in range(3):
		img.set_pixel(5 + i, 5 + i, Color("#F0B95A"))
		img.set_pixel(6 + i, 5 + i, Color("#F0B95A"))
	for i in range(3):
		img.set_pixel(10, 8 + i, Color("#45D6A2"))
	return ImageTexture.create_from_image(img)


func _make_visible(visible: bool) -> void:
	var node := _active_root()
	if node == null:
		return
	node.visible = visible
	if visible:
		_sync_size()


func _sync_size() -> void:
	var node := _active_root()
	if node == null or _ms == null:
		return
	node.position = Vector2.ZERO
	node.size = _ms.size


func _active_root() -> Control:
	return _root if _root != null else _fallback


func _read_name() -> String:
	var cf := ConfigFile.new()
	if cf.load(CFG) == OK:
		var n := str(cf.get_value("plugin", "name", "War Island Studio"))
		if not n.is_empty():
			return n
	return "War Island Studio"


## 实例化 C# 工作室。非 .NET 版 Godot / 还没 dotnet build 时返回 null（由 _fallback 顶上，
## 而不是抛一堆 No loader found 把编辑器控制台刷红）。
func _instantiate_studio() -> Control:
	if not ClassDB.class_exists("CSharpScript"):
		return null
	if not FileAccess.file_exists(STUDIO_SCRIPT):
		return null
	if not ResourceLoader.exists(STUDIO_SCRIPT, "Script"):
		return null
	var script := load(STUDIO_SCRIPT) as Script
	if script == null:
		return null
	var node := script.new() as Control
	if node == null:
		_fallback_reason = _diag("editor.fallback.create_failed", "C# studio failed to instantiate")
		return null
	# 旧 DLL 的幽灵页面：方法能挂上但行为/签名对不上，表现成
	# `Invalid call. Nonexistent 'String' constructor.` + 四张表全空。
	# 宁可整块退回说明页，也不要挂一个会刷红的工作台。
	var version := ""
	if node.has_method("StudioApiVersion"):
		version = str(node.call("StudioApiVersion"))
	if version != STUDIO_API_VERSION:
		_fallback_reason = _diag("editor.fallback.stale", "C# studio DLL is stale (api '%s' != '%s')") % [version, STUDIO_API_VERSION]
		push_error("[WarIslandStudio] " + _fallback_reason + " Run dotnet build in the project root.")
		node.free()
		return null
	return node


func _build_fallback() -> Control:
	var box := VBoxContainer.new()
	box.name = "studio_fallback"
	box.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	var title := Label.new()
	title.text = _diag("editor.fallback.title", "Studio unavailable: C# assembly is missing")
	title.add_theme_font_size_override("font_size", 18)
	box.add_child(title)
	var hint := Label.new()
	if _fallback_reason.is_empty():
		_fallback_reason = _diag("editor.fallback.no_build", "The studio C# assembly is not built yet.")
	hint.text = _fallback_reason + "\n" + _diag("editor.fallback.hint", "Run dotnet build, then reopen this tab.")
	hint.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	box.add_child(hint)
	return box


func _open_tab() -> void:
	await get_tree().process_frame
	await get_tree().process_frame
	get_editor_interface().set_main_screen_editor(_get_plugin_name())
	for _i in range(6):
		await get_tree().process_frame
	# 编辑器恢复上次布局时可能晚一拍把主屏切回去，稳定后再切一次。
	for _i in range(18):
		await get_tree().process_frame
	get_editor_interface().set_main_screen_editor(_get_plugin_name())
	var node := _active_root()
	if node != null:
		node.visible = true
		_sync_size()


func _find(n: Node, target: String) -> Node:
	if n.name == target:
		return n
	for c in n.get_children():
		var hit := _find(c, target)
		if hit != null:
			return hit
	return null


## 六个数据页 + 界面文案页的节点契约（2026-12-05 BATON_6 起单层页签）。
const REQUIRED_NUMERIC := [
	"search", "btn_reload", "btn_save", "btn_save_check",
	"numeric_tree", "subtab_cards", "subtab_units", "subtab_buildings",
	"subtab_strategies", "subtab_enemies", "subtab_auras", "subtab_general",
]
const REQUIRED_TEXTS := ["text_scroll"]
const REQUIRED_ENEMY := ["enemy_master", "enemy_basic", "enemy_intents", "enemy_form_scroll"]


func _selftest() -> void:
	await get_tree().process_frame
	await get_tree().process_frame
	var problems: Array[String] = []
	if _root == null:
		problems.append("studio_root_null")
	else:
		for n in REQUIRED_NUMERIC:
			if _find(_root, n) == null:
				problems.append(n)
		_root.call("ForceSubTab", 4)
		for _i in range(4):
			await get_tree().process_frame
		for n in REQUIRED_ENEMY:
			if _find(_root, n) == null:
				problems.append(n)
		_root.call("ForceSubTab", 6)
		for _i in range(4):
			await get_tree().process_frame
		for n in REQUIRED_TEXTS:
			if _find(_root, n) == null:
				problems.append(n)
		_root.call("ForceSubTab", 1)
		for _i in range(3):
			await get_tree().process_frame
		var rows_all := int(_root.call("ListedRows"))
		_root.call("ForceSearch", "tower")
		for _i in range(3):
			await get_tree().process_frame
		var rows_filtered := int(_root.call("ListedRows"))
		if rows_all <= 0 or rows_filtered >= rows_all:
			problems.append("search_filter %d->%d" % [rows_all, rows_filtered])
		_root.call("ForceSearch", "")
		for _i in range(2):
			await get_tree().process_frame
		if int(_root.call("ListedRows")) != rows_all:
			problems.append("search_restore")
	get_editor_interface().set_main_screen_editor(_get_plugin_name())
	for _i in range(10):
		await get_tree().process_frame
	if _root == null:
		print("[Studio] root=null")
	else:
		print("[Studio] root=", _root.get_class(), " size=", _root.size,
			" ms=", _ms.size if _ms != null else Vector2.ZERO,
			" probe=", _root.call("ProbeText") if _root.has_method("ProbeText") else "?")
	print("[Studio] selftest=", "PASS" if problems.is_empty() else "FAIL " + str(problems))
	get_tree().quit(0 if problems.is_empty() else 1)


## 命令行验收：点一次「保存并校验」，等它跑完 run-game --check，打印结果后退出。
## 这是唯一能证明"编辑器里那个按钮真的能跑通"的方式（不是靠读代码猜）。
func _savecheck() -> void:
	await get_tree().process_frame
	if _root == null:
		print("[Studio] savecheck=FAIL root=null")
		get_tree().quit(1)
		return
	_root.call("ForceSaveAndCheck")
	var waited := 0.0
	while waited < 900.0 and not bool(_root.call("HasCheckResult")):
		await get_tree().create_timer(0.5).timeout
		waited += 0.5
	var ok := bool(_root.call("CheckPassed"))
	print("[Studio] savecheck=", "PASS" if ok else "FAIL", " waited=", waited)
	print("[Studio] log-tail=", str(_root.call("CheckLogTail", 800)).replace("\n", " | "))
	get_tree().quit(0 if ok else 1)


func _shot_to(path: String) -> void:
	await get_tree().process_frame
	for a in OS.get_cmdline_user_args():
		if a.begins_with("--dev-editor-ws=") and _root != null:
			_root.call("ForceSwitch", a.substr("--dev-editor-ws=".length()))
		elif a.begins_with("--dev-editor-sub=") and _root != null:
			_root.call("ForceSubTab", int(a.substr("--dev-editor-sub=".length())))
		elif a.begins_with("--dev-editor-scroll=") and _root != null:
			_root.call("ForceScroll", int(a.substr("--dev-editor-scroll=".length())))
	get_editor_interface().set_main_screen_editor(_get_plugin_name())
	for _i in range(24):
		await get_tree().process_frame
	# 另一个编辑器插件（地图底壳）也会 deferred 抢主屏，稳定后再切一次
	get_editor_interface().set_main_screen_editor(_get_plugin_name())
	for _i in range(24):
		await get_tree().process_frame
	_sync_size()
	var vp: Viewport = get_viewport()
	var img: Image = vp.get_texture().get_image() if vp != null else null
	if img != null:
		var err := img.save_png(path)
		print("[Studio] shot ", path, " err=", err, " size=", img.get_size())
	else:
		print("[Studio] shot failed: no viewport image")
	await get_tree().process_frame
	get_tree().quit()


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
