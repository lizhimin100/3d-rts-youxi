extends Node3D
## 职责：**升星白闪**的唯一实现（2026-12-12 BATON_F_FIX：改用 `material_overlay` 叠加层）。
## 属于：Screens/world/art（表现层）
##
## 为什么从 `surface_override_material` 换成 `material_overlay`：
##   · 旧实现给每个 surface 挂 `surface_override_material`。可建筑/单位身上**已经**有
##     `material_override`（阵营换色 `ArtKit.apply_team_color` 与选中环都走它），
##     Godot 里 `material_override` 的优先级高于 `surface_override_material` ——
##     于是白闪被整份盖掉，看上去"完全没闪"；
##   · `material_overlay` 是**额外的叠加通道**，画在基础材质之后，不参与也不替换任何
##     `material_override` / `surface_override_material`，因此绝不会破坏
##     `team` / `team_trim` / `主体` 这些原材质；
##   · 结束（或被释放）时把每个 MeshInstance3D 原来的 overlay 原样还回去。
##
## 口径：
##   · 非阻塞：调用方 `spawn()` 之后立刻返回，闪光是自己的 `_process` 在跑，绝不 await；
##   · 高频脉冲 + 结尾平滑淡出：时长/频率/峰值全部来自 juice_config.json 的 star_flash 段；
##   · 骨骼动画 / 蒙皮 / LOD 照常跑，本节点只当计时器与一层纯白覆盖。
##
## 用法：
##   星闪.spawn(挂载父节点, 要闪的模型, 错峰秒数)
## 父节点一般就是模型自己的 root；闪光节点只当计时器，不参与任何变换。

const Juice := preload("res://Screens/world/art/juice_config.gd")
const SELF_PATH := "res://Screens/world/art/star_flash.gd"

var _targets: Array = []          # [MeshInstance3D, 原来的 material_overlay]
var _mat: StandardMaterial3D = null
var _col := Color.WHITE
var _t := 0.0
var _delay := 0.0
var _dur := 2.5
var _freq := 16.0
var _peak := 0.62
var _emission := 1.8
var _finished := false


## 造一个闪光计时器并挂到 `parent` 下。返回节点（失败返回 null）。
static func spawn(parent: Node, model: Node3D, delay: float = 0.0) -> Node3D:
	if parent == null or not is_instance_valid(parent):
		return null
	if model == null or not is_instance_valid(model):
		return null
	var script := load(SELF_PATH) as Script
	if script == null:
		return null
	var node := script.new() as Node3D
	node.name = "StarFlash"
	parent.add_child(node)
	node.call("setup", model, delay)
	return node


func setup(model: Node3D, delay: float) -> void:
	_delay = maxf(delay, 0.0)
	_dur = Juice.star_flash_duration()
	_freq = Juice.star_flash_frequency()
	_peak = Juice.star_flash_peak_intensity()
	_emission = Juice.star_flash_emission_energy()
	_col = Juice.star_flash_color()
	_mat = StandardMaterial3D.new()
	_mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	_mat.albedo_color = Color(_col.r, _col.g, _col.b, 0.0)
	_mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	# 双面 + 只吃不写深度：叠加层绝不能参与深度写入（否则会把自己的面切成黑块）。
	_mat.cull_mode = BaseMaterial3D.CULL_DISABLED
	_mat.depth_draw_mode = BaseMaterial3D.DEPTH_DRAW_OPAQUE_ONLY
	_mat.specular_mode = BaseMaterial3D.SPECULAR_DISABLED
	_mat.emission_enabled = true
	_mat.emission = _col
	_mat.emission_energy_multiplier = 0.0
	_collect(model)
	set_process(not _targets.is_empty())


## 递归收集所有**可见**的 MeshInstance3D，挂上一层共享白闪 overlay。
## 跳过本来就 invisible 的节点（选中环 / 星徽 / 血条这类不该被闪的东西）。
func _collect(n: Node) -> void:
	if n is GeometryInstance3D:
		var gi := n as GeometryInstance3D
		if not gi.visible and gi != self:
			return
	if n is MeshInstance3D:
		var mi := n as MeshInstance3D
		if mi.mesh != null:
			_targets.append([mi, mi.material_overlay])
			mi.material_overlay = _mat
	for c in n.get_children():
		if c == self:
			continue
		_collect(c)


func _process(delta: float) -> void:
	if _finished:
		return
	_t += delta
	var t := _t - _delay
	if t < 0.0:
		return
	if t >= _dur:
		_finish()
		return
	var k := t / _dur
	var fade := clampf(1.0 - k, 0.0, 1.0)
	fade = smoothstep(0.0, 0.35, fade)
	var s := 0.5 + 0.5 * sin(TAU * _freq * t)
	var a := _peak * (0.30 + 0.70 * s) * fade
	if _mat != null:
		_mat.albedo_color = Color(_col.r, _col.g, _col.b, a)
		_mat.emission_energy_multiplier = _emission * s * fade


func _finish() -> void:
	if _finished:
		return
	_finished = true
	_restore()
	queue_free()


func _exit_tree() -> void:
	# 单位在闪光途中被打死 / 场景切换：能还就还，不能还（模型已释放）直接跳过。
	if _finished:
		return
	_finished = true
	_restore()


func _restore() -> void:
	for row in _targets:
		var mi: MeshInstance3D = row[0]
		if is_instance_valid(mi):
			mi.material_overlay = row[1]
	_targets.clear()


## 探针：当前是否还在闪（截图/自检用）。
func is_flashing() -> bool:
	return not _finished and _t >= _delay and _t - _delay < _dur


## 探针：本闪覆盖了几个真实 MeshInstance3D（0 = 一个都没找到，等于没闪）。
func target_count() -> int:
	return _targets.size()
