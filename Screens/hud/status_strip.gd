extends Control
## 职责：**本体 / 单位的状态图标条**（BATON_9；BATON_D 起只服务单兵血条旁侧）。
##       按 `status_effects.json` 的顺序画 1~6 个 16px 图标 + 层数（1 层不画数字，0 层不画）；
##       力量/敏捷是 Buff（金），六对称状态的负面（胆怯/脆弱/虚弱）是 Debuff（暗红），负层数照实显示。
## 属于：Screens/hud（屏幕像素层；单位血条把它塞进 billboard）
##
## 注意：**本体（玩家 / 敌人头像）已改用 `status_rail.tscn` 的 28px 可悬停徽章**；
##       本文件只剩单兵头顶血条的紧凑图标条（不可悬停、不挡点击）。
## 纪律：
##   · 不认识任何具体状态名：图标 / family / display_on_unit / 顺序全部读 `status_meta`；
##   · 0 层绝不显示；负数（力量被扣成负）显示 `-2`；
##   · 本节点只画，不接鼠标（不挡血条 / 头像 / 气泡）。

const ICON := 16.0
const STEP := 19.0
const H := 20.0

var _items: Array = []
var _tex_cache: Dictionary = {}


func apply(statuses: Array, meta: Dictionary) -> void:
	_items.clear()
	for raw in statuses:
		var s: Dictionary = raw
		# 桥接层（ModelBridge.StatusArray）统一给 `id`；`status_id` 只是兼容意图载荷的别名。
		var id := String(s.get("id", s.get("status_id", "")))
		var n := int(s.get("stacks", 0))
		if n == 0:
			continue
		var m: Dictionary = meta.get(id, {})
		if String(m.get("family", "")) != "sts":
			continue
		if not bool(m.get("display_on_unit", false)):
			continue
		_items.append({
			"id": id,
			"n": n,
			"icon": String(m.get("icon_path", "")),
			"debuff": bool(m.get("is_debuff", false)),
		})
	var w := STEP * float(_items.size())
	custom_minimum_size = Vector2(w, H)
	size = Vector2(w, H)
	visible = not _items.is_empty()
	queue_redraw()


func count() -> int:
	return _items.size()


func _draw() -> void:
	var font := ThemeDB.fallback_font
	for i in _items.size():
		var it: Dictionary = _items[i]
		var x := STEP * float(i)
		var path := String(it.get("icon", ""))
		if not path.is_empty():
			if not _tex_cache.has(path):
				_tex_cache[path] = load(path) as Texture2D if ResourceLoader.exists(path) else null
			var tex: Texture2D = _tex_cache[path]
			if tex != null:
				draw_texture_rect(tex, Rect2(Vector2(x, 1.0), Vector2(ICON, ICON)), false)
		var n := int(it.get("n", 0))
		if n != 1:
			var col := Color(1.0, 0.78, 0.53, 1.0) if not bool(it.get("debuff", false)) \
				else Color(1.0, 0.58, 0.54, 1.0)
			draw_string(font, Vector2(x + ICON - 3.0, H - 1.0), str(n),
				HORIZONTAL_ALIGNMENT_LEFT, -1, 11, col)
