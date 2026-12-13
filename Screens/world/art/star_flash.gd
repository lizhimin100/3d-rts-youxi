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
##   · **柔和呼吸**（BATON_F_FIX2）：时长/频率/峰值/谷值/尾部收束全部来自 juice_config.json 的
##     star_flash 段；透明度曲线 = `min_alpha + (max_alpha − min_alpha) · (0.5 − 0.5·cos(t·2π·f))`，
##     默认 2.5s / 1.15Hz / 峰值 0.45 / 谷值 0.0 —— 起落都在 0，绝无刺眼频闪；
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
var _freq := 1.15
var _min_a := 0.0
var _max_a := 0.45
var _tail := 0.55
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
	# BATON_H1（泛白真凶之一）：同一个模型上**只许有一层白闪**。
	# 旧实现允许重复 spawn：第二层把第一层的白色 overlay 当成"原材质"存下来，
	# 第一层结束时还原成 null、第二层结束时又把白色 overlay 还回去 ——
	# 模型从此永久挂着一层纯白叠加（正是"单位泛白"的观感）。
	# 现在：已有一层就复用（重置计时），绝不叠第二层。
	var existing := parent.get_node_or_null("StarFlash")
	if existing != null and is_instance_valid(existing) and not bool(existing.get("_finished")):
		existing.call("restart", delay)
		return existing as Node3D
	var node := script.new() as Node3D
	node.name = "StarFlash"
	parent.add_child(node)
	node.call("setup", model, delay)
	return node


## 复用已有白闪：把计时归零重新呼吸（材质 overlay 保持同一份，不会叠层）。
func restart(delay: float = 0.0) -> void:
	_delay = maxf(delay, 0.0)
	_t = 0.0
	_finished = false
	if _mat != null:
		_mat.albedo_color = Color(_col.r, _col.g, _col.b, 0.0)
		_mat.emission_energy_multiplier = 0.0
	set_process(true)


func setup(model: Node3D, delay: float) -> void:
	_delay = maxf(delay, 0.0)
	_dur = Juice.star_flash_duration()
	_freq = Juice.star_flash_frequency()
	_min_a = Juice.star_flash_min_alpha()
	_max_a = maxf(Juice.star_flash_max_alpha(), _min_a)
	_tail = Juice.star_flash_tail_fade_sec()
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
	# 柔和呼吸：0.5 − 0.5·cos(2π·f·t) —— 从 0 起、到峰值、再回 0，起落都无跳变。
	var breath := 0.5 - 0.5 * cos(TAU * _freq * t)
	# 尾部收束：最后 `_tail` 秒把整条曲线平滑压到 0（不足一整个呼吸周期也能干净落地）。
	var env := 1.0
	if _tail > 0.0 and t > _dur - _tail:
		env = clampf((_dur - t) / _tail, 0.0, 1.0)
		env = env * env * (3.0 - 2.0 * env)
	var a := _min_a + (_max_a - _min_a) * breath * env
	if _mat != null:
		_mat.albedo_color = Color(_col.r, _col.g, _col.b, a)
		_mat.emission_energy_multiplier = _emission * breath * env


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
