@tool
extends Control
## 数据工作台的**运行时宿主**（给 run-game --shot / 无头自检用）。
## 编辑器里的主屏不走这里：plugin.gd 直接把 StudioRoot.cs 挂进主屏。
## 为什么还要这个场景：截图流程必须有一个"普通场景"入口，否则只能开编辑器才能看外观。
## 纪律：本文件零中文字符串（--check 的写死中文预算对 addons/ 是 0）。

const STUDIO_SCRIPT := "res://addons/war_island_editor/studio/StudioRoot.cs"

## 截图/自检探针：debug_select_row 之后这里就是行编辑器的一行读数
## （`sheet=buildings row=1 fields=3 kinds=line,option,text`）。
var row_editor_probe := ""


func _ready() -> void:
	set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	if not ClassDB.class_exists("CSharpScript"):
		_label("CSharpScript missing: this Godot build has no C# support.")
		return
	if not ResourceLoader.exists(STUDIO_SCRIPT, "Script"):
		_label("Studio C# not built. Run: dotnet build")
		return
	var script := load(STUDIO_SCRIPT) as Script
	if script == null:
		_label("Studio script load failed.")
		return
	var root := script.new() as Control
	if root == null:
		_label("Studio instantiate failed.")
		return
	add_child(root)
	root.name = "studio_root"
	root.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	root.size = size
	root.visible = true


## 截图/自检：选中数值表第 row 行（真实 Tree 选中 → 行编辑器控件出现）。
## 返回一行可断言的探针串，同时写进 row_editor_probe 供 expect_state 读。
func debug_select_row(row: int) -> String:
	var studio := get_node_or_null("studio_root")
	if studio == null:
		row_editor_probe = "no studio_root"
		return row_editor_probe
	if not studio.has_method("ForceSelectRow"):
		row_editor_probe = "no ForceSelectRow"
		return row_editor_probe
	row_editor_probe = String(studio.call("ForceSelectRow", row))
	return row_editor_probe


func _label(message: String) -> void:
	var lbl := Label.new()
	lbl.text = message
	lbl.position = Vector2(24, 24)
	add_child(lbl)
