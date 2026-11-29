@tool
extends Control
## 数据工作台的**运行时宿主**（给 run-game --shot / 无头自检用）。
## 编辑器里的主屏不走这里：plugin.gd 直接把 StudioRoot.cs 挂进主屏。
## 为什么还要这个场景：截图流程必须有一个"普通场景"入口，否则只能开编辑器才能看外观。
## 纪律：本文件零中文字符串（--check 的写死中文预算对 addons/ 是 0）。

const STUDIO_SCRIPT := "res://addons/war_island_editor/studio/StudioRoot.cs"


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


func _label(message: String) -> void:
	var lbl := Label.new()
	lbl.text = message
	lbl.position = Vector2(24, 24)
	add_child(lbl)
