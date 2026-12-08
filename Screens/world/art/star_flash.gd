extends Node3D
## 职责：**升星白闪**的唯一实现（2026-12-08 BATON_B，红警风）。
## 属于：Screens/world/art（表现层）
##
## 口径：
##   · 非阻塞：调用方 `spawn()` 之后立刻返回，闪光是自己的 `_process` 在跑，绝不 await；
##   · 高频脉冲 + 结尾平滑淡出：时长/频率/峰值全部来自 juice_config.json 的 star_flash 段；
##   · 只替换**表面覆盖材质**（surface override），骨骼动画/蒙皮照常跑；
##   · 结束（或被释放）时把每个表面的原覆盖材质原样还回去。
##
## 用法：
##   星闪.spawn(挂载父节点, 要闪的模型, 错峰秒数)
## 父节点一般就是模型自己的 root；闪光节点只当计时器，不参与任何变换。

const Juice := preload("res://Screens/world/art/juice_config.gd")
const SELF_PATH := "res://Screens/world/art/star_flash.gd"

var _targets: Array = []          # [MeshInstance3D, surface_index, original_override]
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
	_mat.cull_mode = BaseMaterial3D.CULL_DISABLED
	_mat.depth_draw_mode = BaseMaterial3D.DEPTH_DRAW_OPAQUE_ONLY
	_mat.specular_mode = BaseMaterial3D.SPECULAR_DISABLED
	_mat.emission_enabled = true
	_mat.emission = _col
	_mat.emission_energy_multiplier = 0.0
	_collect(model)
	set_process(not _targets.is_empty())


func _collect(n: Node) -> void:
	if n is MeshInstance3D:
		var mi := n as MeshInstance3D
		if mi.mesh != null:
			var surfaces := mi.mesh.get_surface_count()
			for i in surfaces:
				_targets.append([mi, i, mi.get_surface_override_material(i)])
	for c in n.get_children():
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
	for row in _targets:
		var mi: MeshInstance3D = row[0]
		if is_instance_valid(mi):
			mi.set_surface_override_material(int(row[1]), row[2])
	_targets.clear()
	queue_free()


func _exit_tree() -> void:
	# 单位在闪光途中被打死 / 场景切换：能还就还，不能还（模型已释放）直接跳过。
	if _finished:
		return
	_finished = true
	for row in _targets:
		var mi: MeshInstance3D = row[0]
		if is_instance_valid(mi):
			mi.set_surface_override_material(int(row[1]), row[2])
	_targets.clear()


## 探针：当前是否还在闪（截图/自检用）。
func is_flashing() -> bool:
	return not _finished and _t >= _delay and _t - _delay < _dur
