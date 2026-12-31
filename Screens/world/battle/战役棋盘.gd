extends Node3D
## 职责：把底壳的战术格子画成**能看懂的棋盘**——玩家区 3 列 × 6 行 PvZ 式双色微差格、
##       中立据点格、敌方格、主堡格，以及格子的两个标准锚点（左上象限建筑位 / 正中心出兵位）。
## 属于：Screens/world/battle（表现层）
##
## 纪律：
##   · 格子位置/尺寸/贴地高度全部来自 `BattleArena`（世界米），这里不重算锚点；
##     两个锚点直接用桥给的 `building_x/z` 与 `spawn_x/z`（唯一实现在 TacticalTile.cs）；
##   · 颜色来自 `map_shells.json` 的 `board.theme`（可换皮）；这里不接受写死色值调用；
##   · **棋盘是一层"草坪漆"**：贴地、半透明、和地表用同一张草地贴图（世界 XZ 投影），
##     所以地面纹理细节始终透得出来。绝不是一块不透明厚板 —— 上一版画了 16cm 厚的实心块
##     + 侧面 + 亮边框，整片战场像贴了一叠瓷砖，把地形全遮死了；
##   · 相邻格只做 6%~10% 的明暗微差（`two_tone`），近看是一整块草地、远看能数清 20 格；
##   · **2026-11-22 参考图改造**：格子主要靠"细虚线框"读出来 —— 浅暖白、0.1m 宽、
##     0.85m 实线 + 0.55m 空隙、约 60% 不透明，四边内缩 0.18m；填充压到 12%，
##     于是地面纹理从线缝与色层里持续透出来（原来的软边压暗整圈太重，读成瓷砖）；
##   · 只画几何，不做任何"这格能不能建"的判断 —— 那是 Model 的 GetValidBuildTargets()。

## 棋盘色层默认值（数据里 look.board 缺失时兜底；真值在 map_shells.json 的 look.board）## fill_alpha 压得很低（0.20）：这一层是"草坪漆"，不是"色块"。低于 0.12 就数不清格子，
## 高于 0.30 就把地形纹理糊住了 —— 区间是观感规格，不是随手填的。
## 建造牌双色高亮的颜色 / 脉动频率全部来自 Content/data/juice_config.json 的 board_highlight 段
## （本文件只留"没有配置时"的兜底色；运行期以 Juice 为准）。
const FILL_ALPHA_DEFAULT := 0.12
const EDGE_ALPHA_DEFAULT := 0.30
const EDGE_M_DEFAULT := 0.42
const LIFT_DEFAULT := 0.02
const TWO_TONE_DEFAULT := 0.07
const TONE_COOL_DEFAULT := 0.35
## 虚线框（参考图的读法）：线宽 / 线段长 / 空隙 / 四边内缩，单位都是米。
const LINE_M_DEFAULT := 0.10
const DASH_M_DEFAULT := 0.85
const GAP_M_DEFAULT := 0.55
const INSET_M_DEFAULT := 0.18
const LINE_ALPHA_DEFAULT := 0.62
## 相邻格明暗差的合法区间：低于 6% 数不清格子，高于 10% 就变成"瓷砖"。
const TWO_TONE_MIN := 0.06
const TWO_TONE_MAX := 0.10
## 观感调参的唯一读取口（建造牌双色高亮的颜色 / 脉动频率都在 juice_config.json）
const Juice := preload("res://Screens/world/art/juice_config.gd")

var _slab: MeshInstance3D = null
var _dashes: MeshInstance3D = null
var _marks: MeshInstance3D = null
var _highlight: MeshInstance3D = null
var _aim: MeshInstance3D = null
var _selection: MeshInstance3D = null
## CAMP_REFORGE_04：建筑拖动的来源格 / 目标格高亮（移动=绿 / 交换=蓝 / 合并=金 / 非法=红）。
var _bld: MeshInstance3D = null
## BATON_09A D5：统一建筑选中后的全目标高亮层（形状 + 颜色双通道）。
var _sel_ops: MeshInstance3D = null
var _sel_ops_data: Dictionary = {}
var _s_gold := 0
var _s_dashed := 0
var _s_arrows := 0
var _s_converge := 0
var _s_crosshair := 0
var _s_warn := 0
var _bld_from := 0
var _bld_to := 0
var _bld_op := ""
var _bld_valid := false
## 合并预览的结果星级 / 是否损失 1★（只用于探针与提示，不参与绘制判定）。
var _bld_star_after := 0
var _bld_lose := false
var _arena: Dictionary = {}
var _theme: Dictionary = {}
var _spec: Dictionary = {}
var _look: Dictionary = {}
var _free_tiles: Array = []
var _armed := false
var _hover := 0
var _dirty_marks := true
## 建造牌双色高亮（2026-12-04 BATON_3）：空格 = 可新建；叠合格 = 同名同星可合；邻格 = 光环预览。
## 三个清单都由 Model 的 CampaignBuildTargets / CampaignNeighborPreview 给，这里只画。
var _build_aim := false
var _empty_cells: Array = []
var _stack_cells: Array = []
var _empower_cells: Array = []
var _neighbor_cells: Array = []
var _neighbor_units_add := 0
var _neighbor_range_add := 0.0
## 脉动相位（秒）；叠合格 / 邻格环存在时才推进。
var _pulse_t := 0.0
var _highlight_dirty := true
## 上一次重画高亮的相位时间戳（20Hz 节流用）。
var _highlight_stamp := 0.0
## 拖拽指向牌的瞄准格（第 2 棒）：tile + 合法态，画"高亮边框 + 微光柱"
var _aim_tile := 0
var _aim_state := "none"
## 规划期点选格（格子详情的金色选择框；0 = 没选中）
var _selected_tile := 0
## 微光柱高度（米）；观感旋钮，跟着数据里的格高走
const AIM_PILLAR_M := 1.55


func _ready() -> void:
	_slab = _make_mesh_node("Tiles")
	_dashes = _make_mesh_node("Dashes")
	_marks = _make_mesh_node("Anchors")
	_highlight = _make_mesh_node("Highlight")
	_aim = _make_mesh_node("Aim")
	_selection = _make_mesh_node("Selection")
	_bld = _make_mesh_node("BuildingAim")
	_sel_ops = _make_mesh_node("SelectionOps")
	# 脉动只在"叠合格 / 邻格环"存在时开（见 set_build_aim）；平时零开销。
	set_process(false)


## 拖拽指向牌时的高亮：`state` = legal / illegal / none。
## 只有 legal 才是"松手就生效"的翠绿+光柱；illegal 是暗红警示（告诉你这一格不行）。
func set_aim_tile(index: int, state: String) -> void:
	var s := state
	if s != "legal" and s != "illegal":
		s = "none"
	if _aim_tile == index and _aim_state == s:
		return
	_aim_tile = index
	_aim_state = s
	_rebuild_aim()


## 瞄准探针（截图/自检读运行时真值）：`tile=8 state=legal ring=1`
func aim_report() -> String:
	return "tile=%d state=%s ring=%d" % [_aim_tile, _aim_state, 1 if _aim_tile > 0 else 0]


# ===========================================================================
# 建筑拖动高亮（CAMP_REFORGE_04）：来源格 / 目标格 + 操作语义色
# ===========================================================================
## `op` = move / swap / merge；`valid=false` 画暗红非法框。拖回原格 / 棋盘外由调用方清空。
func set_building_aim(from_tile: int, to_tile: int, op: String, valid: bool,
		star_after: int = 0, lose: bool = false) -> void:
	_bld_from = from_tile
	_bld_to = to_tile
	_bld_op = op
	_bld_valid = valid
	_bld_star_after = star_after
	_bld_lose = lose
	_rebuild_building_aim()


func clear_building_aim() -> void:
	if _bld_from == 0 and _bld_to == 0:
		return
	_bld_from = 0
	_bld_to = 0
	_bld_op = ""
	_bld_valid = false
	_bld_star_after = 0
	_bld_lose = false
	if _bld != null:
		_bld.mesh = null


## 探针（截图/自检读运行时真值）：`from=3 to=9 op=merge valid=1 star=3 lose=0`
func building_aim_report() -> String:
	return "from=%d to=%d op=%s valid=%d star=%d lose=%d" % [
		_bld_from, _bld_to, _bld_op if not _bld_op.is_empty() else "none",
		1 if _bld_valid else 0, _bld_star_after, 1 if _bld_lose else 0]


func _building_op_color() -> Color:
	if not _bld_valid:
		return Color(1.0, 0.40, 0.30)
	match _bld_op:
		"swap":
			return Color(0.40, 0.72, 1.0)
		"merge":
			return Color(1.0, 0.80, 0.35)
		_:
			return Color(0.36, 1.0, 0.58)


func _rebuild_building_aim() -> void:
	if _bld == null:
		return
	if _bld_from <= 0:
		_bld.mesh = null
		return
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var lift := _lift()
	var src := _tile_row(_bld_from)
	if not src.is_empty():
		var y := float(src.get("terrain_y", 0.0)) + lift + 0.014
		var hw := maxf(float(src.get("w", 4.0)) * 0.5 - 0.16, 0.3)
		var hd := maxf(float(src.get("d", 4.0)) * 0.5 - 0.16, 0.3)
		_flat_ring_rect(st, float(src.get("x", 0.0)), float(src.get("z", 0.0)),
			hw, hd, 0.10, y, Color(0.92, 0.92, 0.86, 0.55))
	if _bld_to > 0:
		var dst := _tile_row(_bld_to)
		if not dst.is_empty():
			var y2 := float(dst.get("terrain_y", 0.0)) + lift + 0.016
			var hw2 := maxf(float(dst.get("w", 4.0)) * 0.5 - 0.10, 0.3)
			var hd2 := maxf(float(dst.get("d", 4.0)) * 0.5 - 0.10, 0.3)
			var col := _building_op_color()
			var fill := col
			fill.a = 0.16 if _bld_valid else 0.12
			_flat_rect(st, float(dst.get("x", 0.0)), float(dst.get("z", 0.0)), hw2, hd2, y2, fill)
			var ring := col
			ring.a = 0.92 if _bld_valid else 0.66
			_flat_ring_rect(st, float(dst.get("x", 0.0)), float(dst.get("z", 0.0)),
				hw2, hd2, 0.20, y2 + 0.004, ring)
			if _bld_op == "merge" and _bld_valid:
				_merge_chevron(st, float(dst.get("x", 0.0)), float(dst.get("z", 0.0)),
					hw2, hd2, y2 + 0.010, ring)
	_bld.mesh = st.commit()
	_bld.material_override = _line_mat()


func _rebuild_aim() -> void:
	if _aim == null:
		return
	if _aim_tile <= 0 or _aim_state == "none":
		_aim.mesh = null
		return
	var row := {}
	for t in _arena.get("tiles", []):
		var tile: Dictionary = t
		if int(tile.get("index", 0)) == _aim_tile:
			row = tile
			break
	if row.is_empty():
		_aim.mesh = null
		return
	var legal := _aim_state == "legal"
	var col := Color(0.36, 1.0, 0.58) if legal else Color(1.0, 0.40, 0.30)
	var base_a := 0.92 if legal else 0.62
	var x := float(row.get("x", 0.0))
	var z := float(row.get("z", 0.0))
	var y := float(row.get("terrain_y", 0.0)) + _lift() + 0.016
	var hw := maxf(float(row.get("w", 4.0)) * 0.5 - 0.14, 0.3)
	var hd := maxf(float(row.get("d", 4.0)) * 0.5 - 0.14, 0.3)
	var band := 0.20 if legal else 0.14
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	# 地面四边厚边框（读起来是"这一格被框住了"，不是一整块色片）
	var c := Color(col.r, col.g, col.b, base_a)
	_flat_rect(st, x, z - hd + band * 0.5, hw, band * 0.5, y, c)
	_flat_rect(st, x, z + hd - band * 0.5, hw, band * 0.5, y, c)
	_flat_rect(st, x - hw + band * 0.5, z, band * 0.5, hd, y, c)
	_flat_rect(st, x + hw - band * 0.5, z, band * 0.5, hd, y, c)
	# 微光柱：四面竖板，底实顶透（顶点 alpha 渐变，不需要 shader）
	var top_a := 0.0 if legal else 0.0
	var wall_a := 0.22 if legal else 0.12
	_wall(st, Vector3(x - hw, y, z - hd), Vector3(x + hw, y, z - hd), AIM_PILLAR_M,
		Color(col.r, col.g, col.b, wall_a), Color(col.r, col.g, col.b, top_a))
	_wall(st, Vector3(x + hw, y, z - hd), Vector3(x + hw, y, z + hd), AIM_PILLAR_M,
		Color(col.r, col.g, col.b, wall_a), Color(col.r, col.g, col.b, top_a))
	_wall(st, Vector3(x + hw, y, z + hd), Vector3(x - hw, y, z + hd), AIM_PILLAR_M,
		Color(col.r, col.g, col.b, wall_a), Color(col.r, col.g, col.b, top_a))
	_wall(st, Vector3(x - hw, y, z + hd), Vector3(x - hw, y, z - hd), AIM_PILLAR_M,
		Color(col.r, col.g, col.b, wall_a), Color(col.r, col.g, col.b, top_a))
	_aim.mesh = st.commit()
	_aim.material_override = _line_mat()


## 一面竖板：底边两点 + 高度 + 上下两种颜色（top 的 alpha 通常是 0，读成"光往上散"）。
func _wall(st: SurfaceTool, a: Vector3, b: Vector3, height: float,
		bottom: Color, top: Color) -> void:
	var a2 := a + Vector3(0.0, height, 0.0)
	var b2 := b + Vector3(0.0, height, 0.0)
	_tri_c(st, a, b, b2, bottom, bottom, top, Vector3.UP)
	_tri_c(st, a, b2, a2, bottom, top, top, Vector3.UP)


func _make_mesh_node(n: String) -> MeshInstance3D:
	var mi := MeshInstance3D.new()
	mi.name = n
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(mi)
	return mi


func _line_mat() -> StandardMaterial3D:
	var m := StandardMaterial3D.new()
	m.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	m.vertex_color_use_as_albedo = true
	m.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	m.cull_mode = BaseMaterial3D.CULL_DISABLED
	return m


# ===========================================================================
# 装配
# ===========================================================================
func set_arena(arena: Dictionary, theme: Dictionary, spec: Dictionary = {},
		look: Dictionary = {}) -> void:
	_arena = arena
	_theme = theme
	_spec = spec if not spec.is_empty() else RtsTileSpec.spec_from({})
	_look = look
	_rebuild()


## 玩家已打出建造牌、正在选格子（旧 arm 入口）：高亮所有空格子。
func set_armed(armed: bool, free_tiles: Array) -> void:
	_armed = armed
	_free_tiles = free_tiles
	if armed:
		# 旧入口与新手牌高亮互斥：arm 一开就把手牌那套清掉，避免两套叠着画。
		_build_aim = false
		_stack_cells = []
		_neighbor_cells = []
	_rebuild_highlight()


## 建造牌双色高亮（2026-12-04 BATON_3，手牌拖拽 / 单击选中都走这里）：
##   empty  —— 可新建的已解锁空格（温润草绿填充 + 细框）；
##   stack  —— 同名同星未满建筑格（亮金脉动框 = 打上去会合星）；
##   hover  —— 指针当前格（最亮 + 邻格光环预览）；
##   preview—— Model 给的邻格加成 { tiles, units_add, range_add }。
func set_build_aim(empty: Array, stack: Array, hover: int, preview: Dictionary = {}, empower: Array = []) -> void:
	_build_aim = true
	_armed = false
	_empty_cells = empty.duplicate()
	_stack_cells = stack.duplicate()
	_empower_cells = empower.duplicate()
	_hover = hover
	_neighbor_cells = []
	_neighbor_units_add = 0
	_neighbor_range_add = 0.0
	if not preview.is_empty():
		_neighbor_cells = (preview.get("tiles", []) as Array).duplicate()
		_neighbor_units_add = int(preview.get("units_add", 0))
		_neighbor_range_add = float(preview.get("range_add", 0.0))
	_pulse_t = 0.0
	_rebuild_highlight()
	set_process(_has_pulse())


func clear_build_aim() -> void:
	if not _build_aim and _stack_cells.is_empty() and _empower_cells.is_empty() and _neighbor_cells.is_empty():
		return
	_build_aim = false
	_empty_cells = []
	_stack_cells = []
	_empower_cells = []
	_neighbor_cells = []
	_neighbor_units_add = 0
	_neighbor_range_add = 0.0
	_rebuild_highlight()
	set_process(false)


## 只有"会闪的东西"才吃 _process；静止的空格高亮不烧帧。
func _has_pulse() -> bool:
	if _stack_cells.size() > 0 and Juice.board_stack_pulse_hz() > 0.0:
		return true
	return _neighbor_cells.size() > 0 or _empower_cells.size() > 0


func _process(delta: float) -> void:
	_pulse_t += delta
	# 20Hz 重画就够（人眼看不出一帧的差别），比每帧重建 SurfaceTool 省一个量级。
	if _pulse_t - _highlight_stamp < 0.05:
		return
	_highlight_stamp = _pulse_t
	_rebuild_highlight()


## 探针（截图 / --check 读运行时真值）：`aim=1 empty=18 stack=1 hover=8 neighbor=2 +1人`
func build_aim_report() -> String:
	return "aim=%d empty=%d stack=%d hover=%d neighbor=%d add=%d+%s empower=%d" % [
		1 if _build_aim else 0, _empty_cells.size(), _stack_cells.size(), _hover,
		_neighbor_cells.size(), _neighbor_units_add,
		str(int(_neighbor_range_add)), _empower_cells.size()]


func set_hover_tile(index: int) -> void:
	if _hover == index:
		return
	_hover = index
	_rebuild_highlight()


## 点选格子的金色选择框（格子详情的视觉锚点；0 = 取消）。
func set_selected_tile(index: int) -> void:
	if _selected_tile == index:
		return
	_selected_tile = index
	_rebuild_selection()


func _rebuild_selection() -> void:
	if _selection == null:
		return
	if _selected_tile <= 0:
		_selection.mesh = null
		return
	var row := {}
	for t in _arena.get("tiles", []):
		var tile: Dictionary = t
		if int(tile.get("index", 0)) == _selected_tile:
			row = tile
			break
	if row.is_empty():
		_selection.mesh = null
		return
	var x := float(row.get("x", 0.0))
	var z := float(row.get("z", 0.0))
	var y := float(row.get("terrain_y", 0.0)) + _lift() + 0.020
	var hw := maxf(float(row.get("w", 4.0)) * 0.5 - 0.10, 0.3)
	var hd := maxf(float(row.get("d", 4.0)) * 0.5 - 0.10, 0.3)
	var col := _col("build_anchor", Color(0.75, 0.54, 0.18))
	col.a = 0.95
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var band := 0.16
	_flat_rect(st, x, z - hd + band * 0.5, hw, band * 0.5, y, col)
	_flat_rect(st, x, z + hd - band * 0.5, hw, band * 0.5, y, col)
	_flat_rect(st, x - hw + band * 0.5, z, band * 0.5, hd, y, col)
	_flat_rect(st, x + hw - band * 0.5, z, band * 0.5, hd, y, col)
	# 四角加粗（"选中"比"高亮"更重）
	var corner := 1.5
	for sx in [-1.0, 1.0]:
		for sz in [-1.0, 1.0]:
			_flat_rect(st, x + sx * (hw - corner * 0.5), z + sz * (hd - band * 0.5),
				corner * 0.5, band * 0.5, y + 0.002, col)
			_flat_rect(st, x + sx * (hw - band * 0.5), z + sz * (hd - corner * 0.5),
				band * 0.5, corner * 0.5, y + 0.002, col)
	_selection.mesh = st.commit()
	_selection.material_override = _line_mat()


func _rebuild() -> void:
	if _slab == null:
		return
	var tiles: Array = _arena.get("tiles", [])
	# 双色微差：按 X / Z 各自排序后的下标奇偶决定深浅（换皮只改 theme）
	var xs := _unique_sorted(tiles, "x")
	var zs := _unique_sorted(tiles, "z")
	var lift := _lift()
	var st_even := SurfaceTool.new()
	var st_odd := SurfaceTool.new()
	st_even.begin(Mesh.PRIMITIVE_TRIANGLES)
	st_odd.begin(Mesh.PRIMITIVE_TRIANGLES)
	var n_even := 0
	var n_odd := 0
	for t in tiles:
		var tile: Dictionary = t
		var side := String(tile.get("side", "player"))
		var role := String(tile.get("role", "build"))
		# 棋盘外侧不再有 3D 主堡：keep 格只作为基地血量锚点留在数据里，不画进 5×4 沙盘。
		if role == "keep":
			continue
		var ci := xs.find(snappedf(float(tile.get("x", 0.0)), 0.01))
		var ri := zs.find(snappedf(float(tile.get("z", 0.0)), 0.01))
		var even := ((ci + ri) % 2) == 0
		var fill := _tile_color(side, role, even)
		var edge := _edge_color(fill)
		var edge_norm := _edge_soft(tile)
		var st := st_even if even else st_odd
		_paint_tile(st, tile, lift, fill, edge, edge_norm)
		if even:
			n_even += 1
		else:
			n_odd += 1
	var mesh := ArrayMesh.new()
	# 空 SurfaceTool 调 commit 会报 "No vertices were added"（引擎 ERROR）：按画了几格决定提交
	if n_even > 0:
		mesh = st_even.commit()
	if n_odd > 0:
		var odd := st_odd.commit()
		if odd != null and odd.get_surface_count() > 0:
			mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, odd.surface_get_arrays(0))
	_slab.mesh = mesh
	_slab.material_override = null
	if mesh.get_surface_count() > 0:
		mesh.surface_set_material(0, _tile_material("tile_a"))
	if mesh.get_surface_count() > 1:
		mesh.surface_set_material(1, _tile_material("tile_b"))
	_rebuild_dashes()
	_rebuild_marks()
	_rebuild_highlight()
	_rebuild_aim()
	_rebuild_building_aim()
	_rebuild_selection()


func _unique_sorted(tiles: Array, key: String) -> Array:
	var seen := {}
	for t in tiles:
		var v := snappedf(float((t as Dictionary).get(key, 0.0)), 0.01)
		seen[v] = true
	var arr := seen.keys()
	arr.sort()
	return arr


# ===========================================================================
# 颜色：主题色 → 线性顶点色（含 6%~10% 双色微差）
# ===========================================================================
func _col(key: String, fallback: Color) -> Color:
	var v: Variant = _theme.get(key, null)
	if v is Color:
		return (v as Color).srgb_to_linear()
	if v is String and not String(v).is_empty():
		# 顶点色在 Godot 里按**线性**解释；主题里写的是 sRGB，必须换算，否则会白成一片。
		return Color(String(v)).srgb_to_linear()
	return fallback.srgb_to_linear()


func _style(key: String, fallback: float) -> float:
	var b: Variant = _look.get("board", {})
	var d: Dictionary = b if b is Dictionary else {}
	return float(d.get(key, fallback))


func _lift() -> float:
	return _style("lift_m", LIFT_DEFAULT)


func _alpha() -> float:
	return clampf(_style("fill_alpha", FILL_ALPHA_DEFAULT), 0.05, 0.95)


func _two_tone() -> float:
	return clampf(_style("two_tone", TWO_TONE_DEFAULT), TWO_TONE_MIN, TWO_TONE_MAX)


## 棋盘观感探针（截图断言读它）：证明这一层是"半透明草坪漆 + 细虚线框"而不是"不透明瓷砖"。
## 判据（2026-11-22 参考图）：填充 ≤ 20% 且 ≥ 5%、双色差 6%~10%、虚线真实存在且不透明度过半。
func look_report() -> String:
	var a := _alpha()
	var t := _two_tone()
	var dash := _dash_len()
	var gap := _gap_len()
	var la := clampf(_style("line_alpha", LINE_ALPHA_DEFAULT), 0.0, 1.0)
	var ok := a <= 0.20 and a >= 0.05 and t >= TWO_TONE_MIN and t <= TWO_TONE_MAX \
		and dash > 0.05 and la >= 0.35 and la <= 0.92
	return "alpha=%.2f tone=%.3f dash=%.2f/%.2f line_a=%.2f ok=%d" % [a, t, dash, gap, la, 1 if ok else 0]


func _line_width() -> float:
	return clampf(_style("line_m", LINE_M_DEFAULT), 0.02, 0.5)


func _dash_len() -> float:
	return clampf(_style("dash_m", DASH_M_DEFAULT), 0.15, 3.0)


func _gap_len() -> float:
	return clampf(_style("gap_m", GAP_M_DEFAULT), 0.05, 3.0)


func _inset() -> float:
	return clampf(_style("inset_m", INSET_M_DEFAULT), 0.0, 1.5)


## 一格四边的虚线框：地面上的细长四边形，颜色来自主题的 line/rim，透明度来自 line_alpha。
func _rebuild_dashes() -> void:
	if _dashes == null:
		return
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var lift := _lift() + 0.006
	var col := Color("#D9B55C")
	col.a = clampf(_style("line_alpha", LINE_ALPHA_DEFAULT), 0.0, 1.0)
	var w := _line_width() * 0.5
	var dash := _dash_len()
	var gap := _gap_len()
	var inset := _inset()
	var drawn := 0
	for t in _arena.get("tiles", []):
		var tile: Dictionary = t
		if String(tile.get("role", "build")) == "keep":
			continue
		var x := float(tile.get("x", 0.0))
		var z := float(tile.get("z", 0.0))
		var y := float(tile.get("terrain_y", 0.0)) + lift
		var hw := maxf(float(tile.get("w", 4.0)) * 0.5 - inset, 0.2)
		var hd := maxf(float(tile.get("d", 4.0)) * 0.5 - inset, 0.2)
		_flat_ring_rect(st,x,z,hw+0.07,hd+0.07,0.21,y-0.003,Color("#241910DA"))
		_flat_ring_rect(st,x,z,hw-0.16,hd-0.16,0.044,y,Color("#D9B55CA0"))
		for dx in [-1,1]:
			for dz in [-1,1]:
				var cx := x+float(dx)*(hw-0.11)
				var cz := z+float(dz)*(hd-0.11)
				_flat_rect(st,cx,cz,.21,.21,y+.003,Color("#DEA94B"))
				_flat_rect(st,cx,cz,.09,.09,y+.005,Color("#41281C"))
		drawn += _dash_edge(st, Vector2(x - hw, z - hd), Vector2(x + hw, z - hd), y, w, dash, gap, col)
		drawn += _dash_edge(st, Vector2(x + hw, z - hd), Vector2(x + hw, z + hd), y, w, dash, gap, col)
		drawn += _dash_edge(st, Vector2(x + hw, z + hd), Vector2(x - hw, z + hd), y, w, dash, gap, col)
		drawn += _dash_edge(st, Vector2(x - hw, z + hd), Vector2(x - hw, z - hd), y, w, dash, gap, col)
	if drawn <= 0:
		_dashes.mesh = null
		return
	var mesh := st.commit()
	_dashes.mesh = mesh
	_dashes.material_override = _line_mat()


## 画一条边的虚线，返回画了几段（0 段就别 commit，否则引擎报 "No vertices were added"）
func _dash_edge(st: SurfaceTool, a: Vector2, b: Vector2, y: float, half_w: float,
		dash: float, gap: float, col: Color) -> int:
	var dir := (b - a)
	var len := dir.length()
	if len < 1e-4:
		return 0
	var segs := 0
	dir /= len
	var n := Vector2(-dir.y, dir.x) * half_w
	var s := 0.0
	while s < len - 0.001:
		var e := minf(s + dash, len)
		var p0 := a + dir * s
		var p1 := a + dir * e
		var v0 := Vector3(p0.x + n.x, y, p0.y + n.y)
		var v1 := Vector3(p1.x + n.x, y, p1.y + n.y)
		var v2 := Vector3(p1.x - n.x, y, p1.y - n.y)
		var v3 := Vector3(p0.x - n.x, y, p0.y - n.y)
		_tri(st, v0, v1, v2, col)
		_tri(st, v0, v2, v3, col)
		segs += 1
		s += dash + gap
	return segs


## 一对相邻格的颜色：亮格用主题色，暗格按 `two_tone` 压暗。
##
## **为什么要按 alpha 补偿**：这是一层半透明色层，压暗量会被 alpha 稀释
##（合成后 = 地面×(1-a) + 色层×a）。所以暗格要预先压暗 `two_tone / alpha`，
## 画面上相邻格的亮度差才是数据里写的那 6%~10% —— 否则永远"看起来没差别"。
func _pair(light: Color, dark: Color) -> Array:
	var a := maxf(_alpha(), 0.12)
	var k := clampf(_two_tone() / a, 0.02, 0.80)
	var ll := _lum(light)
	# 皮肤自己给了一对"已经落在 6%~10%"的颜色就照用；给得不对（手改 JSON 很容易）就按
	# two_tone 反算 —— 棋盘的观感是规格，不是每个皮肤各调一次的玄学。
	if ll > 0.001 and dark != light:
		var d := (ll - _lum(dark)) / ll
		if d >= TWO_TONE_MIN and d <= TWO_TONE_MAX:
			return [light, dark]
	# 暗格：先按 alpha 反算压暗，再给一点点"偏冷"的色相偏移（PvZ 草坪的两条割痕是靠冷暖分的，
	# 只靠明暗会读成"脏了一块"）。最后把亮度校回目标值，确保画面上仍是那 6~10%。
	var out := light.darkened(k)
	var cool := clampf(_style("tone_cool", TONE_COOL_DEFAULT), 0.0, 1.0)
	if cool > 0.001:
		out = Color(out.r * (1.0 - 0.10 * cool), out.g * (1.0 - 0.02 * cool),
			out.b * (1.0 + 0.14 * cool), out.a)
		var want := _lum(light) * (1.0 - k)
		var got := _lum(out)
		if got > 0.0001:
			var s := want / got
			out = Color(out.r * s, out.g * s, out.b * s, out.a)
	return [light, out]


func _lum(c: Color) -> float:
	return 0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b


func _tile_color(side: String, role: String, even: bool) -> Color:
	if role == "keep":
		var pair := _pair(_col("keep", Color(0.62, 0.52, 0.34)), _col("keep_dark", Color(0.55, 0.45, 0.29)))
		var c: Color = pair[0] if even else pair[1]
		c.a = _alpha()
		return c
	match side:
		"neutral":
			var base := _col("neutral", Color(0.66, 0.60, 0.42))
			var p2 := _pair(base, base.darkened(_two_tone()))
			var n: Color = p2[0] if even else p2[1]
			n.a = _alpha()
			return n
		"enemy":
			var pair3 := _pair(_col("enemy", Color(0.52, 0.34, 0.30)), _col("enemy_dark", Color(0.45, 0.29, 0.26)))
			var e: Color = pair3[0] if even else pair3[1]
			e.a = _alpha()
			return e
		_:
			var pair4 := _pair(_col("light", Color(0.66, 0.69, 0.48)), _col("dark", Color(0.56, 0.60, 0.38)))
			var l: Color = pair4[0] if even else pair4[1]
			l.a = _alpha()
			return l


## 格边：同色压暗 + 略高不透明度（读起来像"草坪分格缝"，不像"瓷砖缝"）。
func _edge_color(fill: Color) -> Color:
	var darken := clampf(_style("edge_darken", 0.14), 0.0, 0.6)
	var c := fill.darkened(darken)
	c.a = clampf(_style("edge_alpha", EDGE_ALPHA_DEFAULT), 0.0, 1.0)
	return c


## 软边宽度（占格边长的比例）：0.55m 的软边在 7m 格子上是 8%，正好"看得出分格、看不出线"。
func _edge_soft(tile: Dictionary) -> float:
	var m := clampf(_style("edge_m", EDGE_M_DEFAULT), 0.0, 2.5)
	var span := maxf(minf(float(tile.get("w", 7.0)), float(tile.get("d", 7.0))), 0.01)
	return clampf(m / span, 0.004, 0.30)


# ===========================================================================
# 一格 = 一张"草坪漆"：中心平涂 + 靠边柔和压暗（网格化顶点色渐变）
# ===========================================================================
#
# 为什么用网格而不是"填充 + 一圈实心边框"：
#   上一版是 16cm 厚实心块 + 不透明填充 + 0.3m 亮边框 —— 画面上是一叠瓷砖，
#   地形纹理一点透不出来，格子还比地面高一截。现在（2026-11-22）改成：
#     · 每个格子拆成 GRID×GRID 的小片，颜色按"到格边的距离"渐变：
#       中心 = 底色，靠边渐变到略暗一点的同色 —— 这就是"轻微边缘压暗"，
#       读起来是草坪的分格缝，不是瓷砖缝；
#     · 整层半透明（fill_alpha 从数据来），底下的草地贴图/交界阴影全程透得出来；
#     · 双色微差靠 `_pair`：按 alpha 反算出"压暗多少"，合成后的亮度差才是数据里那 6~10%。
const GRID := 4


func _paint_tile(st: SurfaceTool, tile: Dictionary, lift: float, fill: Color, edge: Color,
		edge_norm: float) -> void:
	var x := float(tile.get("x", 0.0))
	var z := float(tile.get("z", 0.0))
	var y := float(tile.get("terrain_y", 0.0)) + lift
	var hw := float(tile.get("w", 4.0)) * 0.5
	var hd := float(tile.get("d", 4.0)) * 0.5
	var yaw := deg_to_rad(float(tile.get("yaw", 0.0)))
	var c := cos(yaw)
	var s := sin(yaw)
	var soft := clampf(edge_norm, 0.001, 0.5)
	var rows := GRID + 1
	var grid: Array[Vector3] = []
	var cols: Array[Color] = []
	grid.resize(rows * rows)
	cols.resize(rows * rows)
	for j in rows:
		var v := float(j) / float(GRID)
		for i in rows:
			var u := float(i) / float(GRID)
			var lx := (u * 2.0 - 1.0) * hw
			var lz := (v * 2.0 - 1.0) * hd
			grid[j * rows + i] = Vector3(x + lx * c + lz * s, y, z - lx * s + lz * c)
			# 到最近格边的"归一化深度"：0 = 正好在边上，1 = 越过软边宽度
			var d := minf(minf(u, 1.0 - u), minf(v, 1.0 - v)) / soft
			var t := smoothstep(0.0, 1.0, clampf(d, 0.0, 1.0))
			cols[j * rows + i] = edge.lerp(fill, t)
	for j in GRID:
		for i in GRID:
			var a: int = j * rows + i
			var b: int = a + 1
			var cc: int = a + rows
			var d2: int = cc + 1
			_tri_c(st, grid[a], grid[b], grid[d2], cols[a], cols[b], cols[d2])
			_tri_c(st, grid[a], grid[d2], grid[cc], cols[a], cols[d2], cols[cc])


func _tri_c(st: SurfaceTool, a: Vector3, b: Vector3, c: Vector3,
		ca: Color, cb: Color, cc: Color, normal: Vector3 = Vector3.UP) -> void:
	st.set_color(ca)
	st.set_normal(normal)
	st.add_vertex(a)
	st.set_color(cb)
	st.set_normal(normal)
	st.add_vertex(b)
	st.set_color(cc)
	st.set_normal(normal)
	st.add_vertex(c)


func _tri(st: SurfaceTool, a: Vector3, b: Vector3, c: Vector3, col: Color,
		normal: Vector3 = Vector3.UP) -> void:
	st.set_color(col)
	st.set_normal(normal)
	st.add_vertex(a)
	st.set_color(col)
	st.set_normal(normal)
	st.add_vertex(b)
	st.set_color(col)
	st.set_normal(normal)
	st.add_vertex(c)


## 色层材质：**一层纯色半透明漆**，颜色 100% 来自顶点色（主题说了算），不吃任何贴图。
##
## 为什么不再叠一张草地贴图：上一版让色层自己也三平面铺同一张草地，结果两层纹理
## 各走各的周期（地形 12.5m / 色层 8m），叠出来是"重影"，而且色层不受光、亮度比地面高，
## 整片棋盘像浮在地面上的一层塑料膜。现在只做三件事：
##   ① 顶点色当底色（含透明度）；
##   ② 半透明混合 —— 底层地形的草叶、交界阴影按 (1-alpha) 原样透出来；
##   ③ 不受光、不写深度、不投阴影（它是一层油漆，不是一块板）。
func _tile_material(key: String) -> Material:
	var base := RtsTerrainAssets.skin_material(key)
	var m: StandardMaterial3D = null
	if base is StandardMaterial3D:
		m = (base as StandardMaterial3D).duplicate() as StandardMaterial3D
	if m == null:
		m = StandardMaterial3D.new()
	m.albedo_texture = null
	m.albedo_color = Color.WHITE
	m.vertex_color_use_as_albedo = true
	# 不受光：这一层是半透明"草坪漆"，跟着地形自己的两阶光照走会出现双份明暗
	m.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	m.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	m.uv1_triplanar = false
	m.uv1_scale = Vector3.ONE
	m.cull_mode = BaseMaterial3D.CULL_DISABLED
	m.roughness = 0.95
	m.metallic = 0.0
	m.specular_mode = BaseMaterial3D.SPECULAR_DISABLED
	# 半透明层不写深度、不投阴影：既不会在地上留一圈假影子，也不会把地形的接触阴影压掉
	m.depth_draw_mode = BaseMaterial3D.DEPTH_DRAW_OPAQUE_ONLY
	return m


# ===========================================================================
# 锚点标记：左上象限 = 建筑位方框（尺寸跟着占地比例），正中心 = 出兵位圆环
# ===========================================================================
func _rebuild_marks() -> void:
	if _marks == null:
		return
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var build_col := _col("build_anchor", Color(0.75, 0.54, 0.18))
	build_col.a = 0.30
	var spawn_col := Color("#E3BC72C0")
	var occupied := {}
	for building in _arena.get("player_buildings",[]):
		occupied[int(building.tile)] = true
	var lift := _lift()
	var ratio := float(_spec.get("footprint_ratio", RtsTileSpec.FOOTPRINT_DEFAULT))
	for t in _arena.get("tiles", []):
		var tile: Dictionary = t
		# 只给我方战术格画锚点：敌方/中立/主堡格都不画（主堡已不在棋盘外观里）。
		if String(tile.get("side", "player")) != "player" or String(tile.get("role", "build")) != "build":
			continue
		var y := float(tile.get("terrain_y", 0.0)) + lift + 0.008
		# 建筑位：左上象限中心的一个小方框（大小 = 建筑实际占地的外沿）
		if String(tile.get("role", "build")) == "build":
			var ax := float(tile.get("building_x", tile.get("x", 0.0)))
			var az := float(tile.get("building_z", tile.get("z", 0.0)))
			var c := RtsTileSpec.center(tile, Vector2(ax, az), _spec)
			var half := RtsTileSpec.span_of(tile, ratio) * 0.5 * 1.04
			_flat_ring_rect(st, c.x, c.y, half, half, 0.07, y, build_col)
		# 出兵位：正中心圆环（细一圈，别抢建筑的视线）
		var sx := float(tile.get("spawn_x", tile.get("x", 0.0)))
		var sz := float(tile.get("spawn_z", tile.get("z", 0.0)))
		if occupied.has(int(tile.index)):
			_flat_ring_rect(st,sx,sz,tile.w*0.44,tile.d*0.44,0.12,y,Color("#BD9146DC"))
			continue
		_flat_ring(st, sx, sz, 0.66, 0.605, y, spawn_col)
		_flat_rect(st,sx,sz,.31,.068,y,spawn_col)
		_flat_rect(st,sx,sz,.068,.31,y,spawn_col)
	_marks.mesh = st.commit()
	_marks.material_override = _line_mat()
	_dirty_marks = false


## 高亮：正在挑格子时，所有空格子亮一圈；鼠标悬停那一格最亮。
## 2026-12-04 BATON_3：建造牌走**双色**语义（空格 = 可新建 / 亮金脉动 = 同名同星可合），
## 颜色与频率全部来自 juice_config.json 的 board_highlight 段。
func _rebuild_highlight() -> void:
	_highlight_dirty = false
	if _highlight == null:
		return
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var lift := _lift()
	if _build_aim:
		_draw_build_aim(st, lift)
	elif _armed:
		var base := Color(0.98, 0.86, 0.44, 0.20)
		var hot := Color(1.0, 0.95, 0.72, 0.42)
		for t in _arena.get("tiles", []):
			var tile: Dictionary = t
			var idx := int(tile.get("index", 0))
			if not _free_tiles.has(idx) and idx != _hover:
				continue
			var y := float(tile.get("terrain_y", 0.0)) + lift + 0.012
			var hw := float(tile.get("w", 4.0)) * 0.5
			var hd := float(tile.get("d", 4.0)) * 0.5
			var col := hot if idx == _hover else base
			_flat_rect(st, float(tile.get("x", 0.0)), float(tile.get("z", 0.0)), hw, hd, y, col)
	elif _hover > 0:
		var hovered := _tile_row(_hover)
		if not hovered.is_empty():
			_flat_ring_rect(st,hovered.x,hovered.z,hovered.w*.44,hovered.d*.44,.13,lift+.022,Color("#FFE391"))
	_highlight.mesh = st.commit()
	_highlight.material_override = _line_mat()


# ===========================================================================
# 建造牌双色高亮（BATON_3）
# ===========================================================================
func _draw_build_aim(st: SurfaceTool, lift: float) -> void:
	var fill := Juice.board_empty_fill()
	fill.a = Juice.board_empty_fill_alpha()
	var hover_fill := fill
	hover_fill.a = minf(fill.a * 1.9, 1.0)
	var ring := Juice.board_empty_fill()
	ring.a = Juice.board_empty_ring_alpha()
	var stack_col := Juice.board_stack_ring()
	var pulse := _stack_pulse()
	for t in _arena.get("tiles", []):
		var tile: Dictionary = t
		var idx := int(tile.get("index", 0))
		var is_empty: bool = _empty_cells.has(idx)
		var is_stack: bool = _stack_cells.has(idx)
		var is_empower: bool = _empower_cells.has(idx)
		if not is_empty and not is_stack and not is_empower:
			continue
		var x := float(tile.get("x", 0.0))
		var z := float(tile.get("z", 0.0))
		var y := float(tile.get("terrain_y", 0.0)) + lift + 0.012
		var hw := maxf(float(tile.get("w", 4.0)) * 0.5 - 0.10, 0.3)
		var hd := maxf(float(tile.get("d", 4.0)) * 0.5 - 0.10, 0.3)
		if is_empty:
			# 空格：温润草绿填充（悬停格更亮）+ 一圈细框
			_flat_rect(st, x, z, hw, hd, y, hover_fill if idx == _hover else fill)
			var rc := ring
			rc.a = ring.a * (1.0 if idx == _hover else 0.7)
			_flat_ring_rect(st, x, z, hw, hd, 0.09, y + 0.004, rc)
		if is_stack:
			# 叠合格：亮金脉动粗框 + 金底色 + 中央向上箭头（升星提示）
			var sc := stack_col
			sc.a = Juice.board_stack_ring_alpha() * pulse
			var fillc := stack_col
			fillc.a = Juice.board_stack_fill_alpha() * pulse
			_flat_rect(st, x, z, hw, hd, y + 0.002, fillc)
			_flat_ring_rect(st, x, z, hw, hd, 0.17, y + 0.008, sc)
			_merge_chevron(st, x, z, hw, hd, y + 0.012, sc)
		if is_empower:
			# BATON_08 第三态：同名 3★ 建筑（打一张 → 本轮 +1 行动）；用邻格色细环与升星金粗框区分。
			var ec := Juice.board_neighbor_ring()
			ec.a = Juice.board_neighbor_ring_alpha()
			_flat_rect(st, x, z, hw, hd, y + 0.002, Color(ec.r, ec.g, ec.b, 0.10))
			_flat_ring_rect(st, x, z, hw, hd, 0.12, y + 0.010, ec)
	if _neighbor_cells.size() > 0:
		var ncol := Juice.board_neighbor_ring().srgb_to_linear()
		ncol.a = Juice.board_neighbor_ring_alpha()
		for n in _neighbor_cells:
			var nt := int((n as Dictionary).get("tile", 0)) if n is Dictionary else int(n)
			var row := _tile_row(nt)
			if row.is_empty():
				continue
			var ny := float(row.get("terrain_y", 0.0)) + lift + 0.014
			var nhw := maxf(float(row.get("w", 4.0)) * 0.5 - 0.12, 0.3)
			var nhd := maxf(float(row.get("d", 4.0)) * 0.5 - 0.12, 0.3)
			_flat_ring_rect(st, float(row.get("x", 0.0)), float(row.get("z", 0.0)),
				nhw, nhd, 0.19, ny, ncol)
			var target := _tile_row(_hover)
			if not target.is_empty():
				var mid := Vector2(row.x,row.z).lerp(Vector2(target.x,target.z),.5)
				_flat_ring(st,mid.x,mid.y,.42,.26,ny+.01,ncol)


## 叠合框的脉动倍率（0.45~1.0 往返；hz=0 时恒为 1）。
func _stack_pulse() -> float:
	var hz := Juice.board_stack_pulse_hz()
	if hz <= 0.0:
		return 1.0
	var s := 0.5 + 0.5 * sin(TAU * hz * _pulse_t)
	return lerpf(Juice.board_stack_pulse_min(), 1.0, s)


# ===========================================================================
# BATON_09A D5：统一建筑选择目标高亮（模型一次给齐合法目标，本层只画几何形状）
#   选中 = 实心亮金粗框；移动空格 = 柔和虚线框；异名交换 = 双向箭头；
#   同名合并 = 汇聚金箭头 + 目标星形预览（2★+2★→3★ 叠加红橙警示内框 = 损失 1★）；
#   主动策略目标 = 青色准星十字圆环（重叠格画在右上角，与中心移动/交换/合并符号同时可见）。
# ===========================================================================
func set_building_selection(data: Dictionary) -> void:
	_sel_ops_data = data.duplicate(true)
	_rebuild_selection_ops()


func clear_building_selection() -> void:
	_sel_ops_data = {}
	_s_gold = 0
	_s_dashed = 0
	_s_arrows = 0
	_s_converge = 0
	_s_crosshair = 0
	_s_warn = 0
	if _sel_ops != null:
		_sel_ops.mesh = null


func selection_ops_report() -> String:
	var from_t := int(_sel_ops_data.get("from_tile", 0))
	# on = 行动高亮层开关（仅当建筑有剩余行动才为 1）；选中框 gold 只是查看态标识，0 行动建筑同样画选中框但不画任何动作目标。
	var on := 1 if from_t > 0 and bool(_sel_ops_data.get("ok", false)) and bool(_sel_ops_data.get("has_action", false)) else 0
	return "sel=%d on=%d act_left=%d move=%d swap=%d merge=%d merge_warn=%d active=%d overlap=%d gold=%d dashed=%d arrows=%d converge=%d crosshair=%d warn_ring=%d" % [
		from_t, on, int(_sel_ops_data.get("actions_left", 0)),
		(_sel_ops_data.get("moves", []) as Array).size(),
		(_sel_ops_data.get("swaps", []) as Array).size(),
		(_sel_ops_data.get("merges", []) as Array).size(),
		_s_warn,
		(_sel_ops_data.get("active", []) as Array).size(),
		(_sel_ops_data.get("overlap", []) as Array).size(),
		_s_gold, _s_dashed, _s_arrows, _s_converge, _s_crosshair, _s_warn,
	]


func _rebuild_selection_ops() -> void:
	_s_gold = 0
	_s_dashed = 0
	_s_arrows = 0
	_s_converge = 0
	_s_crosshair = 0
	_s_warn = 0
	if _sel_ops == null:
		return
	if _sel_ops_data.is_empty() or not bool(_sel_ops_data.get("ok", false)):
		_sel_ops.mesh = null
		return
	var from_t := int(_sel_ops_data.get("from_tile", 0))
	if from_t <= 0:
		_sel_ops.mesh = null
		return

	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var base_y := _lift() + 0.024
	var active_arr: Array = _sel_ops_data.get("active", [])
	var overlap_set := {}
	for t_ov in (_sel_ops_data.get("overlap", []) as Array):
		overlap_set[int(t_ov)] = true

	# ① 选中建筑：实心亮金粗外框 + 四角金块
	var src := _tile_row(from_t)
	if not src.is_empty():
		var sx := float(src.get("x", 0.0))
		var sz := float(src.get("z", 0.0))
		var sy := float(src.get("terrain_y", 0.0)) + base_y
		var shw := maxf(float(src.get("w", 7.0)) * 0.5 - 0.08, 0.4)
		var shd := maxf(float(src.get("d", 7.0)) * 0.5 - 0.08, 0.4)
		_flat_ring_rect(st, sx, sz, shw, shd, 0.28, sy, Color(1.0, 0.80, 0.20, 0.98))
		_s_gold += 1

	# ② 移动到空格：柔和虚线框（四条边各 5 段短线，形状与实线框明确不同）
	for m_raw in (_sel_ops_data.get("moves", []) as Array):
		var row := _tile_row(int(m_raw))
		if row.is_empty():
			continue
		_draw_dashed_box(st, row, 0.62, base_y + 0.004, Color(0.32, 1.0, 0.62, 0.98))
		_s_dashed += 1

	# ③ 异名交换：双向箭头（左右向外箭头 + 横杆 + 浅蓝细框）
	for s_raw in (_sel_ops_data.get("swaps", []) as Array):
		var row2 := _tile_row(int(s_raw))
		if row2.is_empty():
			continue
		var x := float(row2.get("x", 0.0))
		var z := float(row2.get("z", 0.0))
		var y := float(row2.get("terrain_y", 0.0)) + base_y + 0.004
		var hw := maxf(float(row2.get("w", 7.0)) * 0.5 - 0.4, 0.4)
		var hd := maxf(float(row2.get("d", 7.0)) * 0.5 - 0.4, 0.4)
		_flat_ring_rect(st, x, z, hw, hd, 0.18, y, Color(0.32, 0.82, 1.0, 0.96))
		_flat_rect(st, x, z, hw * 0.62, 0.22, y + 0.003, Color(0.30, 0.86, 1.0, 1.0))
		var tip_l := Vector3(x - hw * 0.86, y + 0.003, z)
		_tri(st, tip_l, Vector3(x - hw * 0.38, y + 0.003, z - 0.78), Vector3(x - hw * 0.38, y + 0.003, z + 0.78), Color(0.30, 0.86, 1.0, 1.0))
		var tip_r := Vector3(x + hw * 0.86, y + 0.003, z)
		_tri(st, tip_r, Vector3(x + hw * 0.38, y + 0.003, z + 0.78), Vector3(x + hw * 0.38, y + 0.003, z - 0.78), Color(0.30, 0.86, 1.0, 1.0))
		_s_arrows += 1

	# ④ 同名合并：汇聚金箭头 + 目标星预览（1~3 颗小金星）；2★+2★→3★ 加红橙警示内框
	for mm in (_sel_ops_data.get("merges", []) as Array):
		if not (mm is Dictionary):
			continue
		var md: Dictionary = mm
		var row3 := _tile_row(int(md.get("tile", 0)))
		if row3.is_empty():
			continue
		var x3 := float(row3.get("x", 0.0))
		var z3 := float(row3.get("z", 0.0))
		var y3 := float(row3.get("terrain_y", 0.0)) + base_y + 0.006
		var hw3 := maxf(float(row3.get("w", 7.0)) * 0.5 - 0.35, 0.4)
		var hd3 := maxf(float(row3.get("d", 7.0)) * 0.5 - 0.35, 0.4)
		var gold := Color(1.0, 0.82, 0.26, 0.98)
		_flat_ring_rect(st, x3, z3, hw3, hd3, 0.14, y3, Color(1.0, 0.80, 0.24, 0.88))
		# 左汇聚箭头 → 朝右指向中心
		_flat_rect(st, x3 - hw3 * 0.32, z3, hw3 * 0.18, 0.11, y3 + 0.002, gold)
		_tri(st, Vector3(x3 - hw3 * 0.02, y3 + 0.002, z3),
			Vector3(x3 - hw3 * 0.26, y3 + 0.002, z3 - 0.42),
			Vector3(x3 - hw3 * 0.26, y3 + 0.002, z3 + 0.42), gold)
		# 右汇聚箭头 → 朝左指向中心
		_flat_rect(st, x3 + hw3 * 0.32, z3, hw3 * 0.18, 0.11, y3 + 0.002, gold)
		_tri(st, Vector3(x3 + hw3 * 0.02, y3 + 0.002, z3),
			Vector3(x3 + hw3 * 0.26, y3 + 0.002, z3 + 0.42),
			Vector3(x3 + hw3 * 0.26, y3 + 0.002, z3 - 0.42), gold)
		# 目标星级预览：沿格子上沿排 star_after 颗小五角星
		var stars := clampi(int(md.get("star_after", 1)), 1, 3)
		var gap_s := 0.95
		var start_x := x3 - float(stars - 1) * gap_s * 0.5
		for si in range(stars):
			_star_poly(st, start_x + si * gap_s, z3 - hd3 * 0.64, 0.36, 0.16, y3 + 0.003, Color(1.0, 0.90, 0.36, 1.0))
		_s_converge += 1
		if bool(md.get("loses_star", false)):
			_flat_ring_rect(st, x3, z3, hw3 - 0.28, hd3 - 0.28, 0.20, y3 + 0.004, Color(1.0, 0.28, 0.18, 0.96))
			_s_warn += 1

	# ⑤ 主动策略目标：青色准星十字 + 圆环（重叠格偏右上避免遮挡中心 move/swap/merge 符号）
	for a_raw in active_arr:
		var t_a := int(a_raw)
		var row4 := _tile_row(t_a)
		if row4.is_empty():
			continue
		var x4 := float(row4.get("x", 0.0))
		var z4 := float(row4.get("z", 0.0))
		var y4 := float(row4.get("terrain_y", 0.0)) + base_y + 0.008
		var hw4 := maxf(float(row4.get("w", 7.0)) * 0.5, 0.5)
		var hd4 := maxf(float(row4.get("d", 7.0)) * 0.5, 0.5)
		var cx := x4
		var cz := z4
		if overlap_set.has(t_a):
			cx = x4 + hw4 * 0.50
			cz = z4 - hd4 * 0.50
		_draw_crosshair(st, cx, cz, 0.95, y4 + 0.002, Color(0.22, 0.96, 0.90, 0.96))
		_s_crosshair += 1

	_sel_ops.mesh = st.commit()
	_sel_ops.material_override = _line_mat()


func _in_other_ops(t: int) -> bool:
	for m in (_sel_ops_data.get("moves", []) as Array):
		if int(m) == t:
			return true
	for s in (_sel_ops_data.get("swaps", []) as Array):
		if int(s) == t:
			return true
	return false


## 主动准星中心的屏幕坐标：与地面 SelectionOps 网格里画准星的点严格同一点。
func selection_marker_world_pos(tile: int, overlap: bool) -> Vector3:
	var row := _tile_row(tile)
	if row.is_empty():
		return Vector3.INF
	var x := float(row.get("x", 0.0))
	var z := float(row.get("z", 0.0))
	var y := float(row.get("terrain_y", 0.0)) + _lift() + 0.026
	if overlap:
		x += maxf(float(row.get("w", 7.0)) * 0.5, 0.5) * 0.50
		z -= maxf(float(row.get("d", 7.0)) * 0.5, 0.5) * 0.50
	return Vector3(x, y, z)


func _draw_dashed_box(st: SurfaceTool, row: Dictionary, inset: float, y_off: float, col: Color) -> void:
	var x := float(row.get("x", 0.0))
	var z := float(row.get("z", 0.0))
	var y := float(row.get("terrain_y", 0.0)) + y_off
	var hw := maxf(float(row.get("w", 7.0)) * 0.5 - inset, 0.3)
	var hd := maxf(float(row.get("d", 7.0)) * 0.5 - inset, 0.3)
	_sel_dash_edge(st, Vector2(x - hw, z - hd), Vector2(x + hw, z - hd), y, 0.24, 7, col)
	_sel_dash_edge(st, Vector2(x + hw, z - hd), Vector2(x + hw, z + hd), y, 0.24, 7, col)
	_sel_dash_edge(st, Vector2(x + hw, z + hd), Vector2(x - hw, z + hd), y, 0.24, 7, col)
	_sel_dash_edge(st, Vector2(x - hw, z + hd), Vector2(x - hw, z - hd), y, 0.24, 7, col)


func _sel_dash_edge(st: SurfaceTool, a: Vector2, b: Vector2, y: float, width: float, segs: int, col: Color) -> void:
	for i in range(segs):
		var t0 := (float(i) + 0.12) / float(segs)
		var t1 := (float(i) + 0.72) / float(segs)
		var p0 := a.lerp(b, t0)
		var p1 := a.lerp(b, t1)
		var dir := (p1 - p0).normalized()
		var perp := Vector2(-dir.y, dir.x) * (width * 0.5)
		var q0 := Vector3(p0.x - perp.x, y, p0.y - perp.y)
		var q1 := Vector3(p1.x - perp.x, y, p1.y - perp.y)
		var q2 := Vector3(p1.x + perp.x, y, p1.y + perp.y)
		var q3 := Vector3(p0.x + perp.x, y, p0.y + perp.y)
		_tri(st, q0, q1, q2, col)
		_tri(st, q0, q2, q3, col)


func _star_poly(st: SurfaceTool, cx: float, cz: float, r_out: float, r_in: float, y: float, col: Color) -> void:
	var pts: Array[Vector3] = []
	for i in range(10):
		var ang := -PI * 0.5 + float(i) * PI / 5.0
		var r := r_out if i % 2 == 0 else r_in
		pts.append(Vector3(cx + cos(ang) * r, y, cz + sin(ang) * r))
	var center := Vector3(cx, y, cz)
	for i in range(10):
		_tri(st, center, pts[i], pts[(i + 1) % 10], col)


func _draw_crosshair(st: SurfaceTool, cx: float, cz: float, scale_m: float, y: float, col: Color) -> void:
	_flat_ring(st, cx, cz, scale_m * 0.68, scale_m * 0.50, y, col)
	_flat_rect(st, cx, cz - scale_m * 0.52, 0.09 * scale_m, scale_m * 0.28, y, col)
	_flat_rect(st, cx, cz + scale_m * 0.52, 0.09 * scale_m, scale_m * 0.28, y, col)
	_flat_rect(st, cx - scale_m * 0.52, cz, scale_m * 0.28, 0.09 * scale_m, y, col)
	_flat_rect(st, cx + scale_m * 0.52, cz, scale_m * 0.28, 0.09 * scale_m, y, col)


## 极简"升星箭头"：格子中上方一个向上的小三角，不写文字也不挡视线。
func _merge_chevron(st: SurfaceTool, x: float, z: float, hw: float, hd: float,
		y: float, col: Color) -> void:
	var half := minf(hw, hd) * 0.22
	var tip := Vector3(x, y, z - hd * 0.34)
	var left := Vector3(x - half, y, z - hd * 0.34 + half * 1.25)
	var right := Vector3(x + half, y, z - hd * 0.34 + half * 1.25)
	_tri(st, tip, left, right, col)


func _tile_row(index: int) -> Dictionary:
	for t in _arena.get("tiles", []):
		var tile: Dictionary = t
		if int(tile.get("index", 0)) == index:
			return tile
	return {}


func _flat_rect(st: SurfaceTool, x: float, z: float, hw: float, hd: float, y: float, col: Color) -> void:
	var p0 := Vector3(x - hw, y, z - hd)
	var p1 := Vector3(x + hw, y, z - hd)
	var p2 := Vector3(x + hw, y, z + hd)
	var p3 := Vector3(x - hw, y, z + hd)
	_tri(st, p0, p1, p2, col)
	_tri(st, p0, p2, p3, col)


func _flat_ring_rect(st: SurfaceTool, x: float, z: float, hw: float, hd: float,
		thick: float, y: float, col: Color) -> void:
	var a0 := Vector3(x - hw, y, z - hd)
	var a1 := Vector3(x + hw, y, z - hd)
	var a2 := Vector3(x + hw, y, z + hd)
	var a3 := Vector3(x - hw, y, z + hd)
	var b0 := Vector3(x - hw + thick, y, z - hd + thick)
	var b1 := Vector3(x + hw - thick, y, z - hd + thick)
	var b2 := Vector3(x + hw - thick, y, z + hd - thick)
	var b3 := Vector3(x - hw + thick, y, z + hd - thick)
	var outer := [a0, a1, a2, a3]
	var inner := [b0, b1, b2, b3]
	for i in 4:
		var o0: Vector3 = outer[i]
		var o1: Vector3 = outer[(i + 1) % 4]
		var i0: Vector3 = inner[i]
		var i1: Vector3 = inner[(i + 1) % 4]
		_tri(st, o0, o1, i1, col)
		_tri(st, o0, i1, i0, col)


func _flat_ring(st: SurfaceTool, x: float, z: float, r_out: float, r_in: float, y: float, col: Color) -> void:
	var seg := 20
	for i in seg:
		var a0 := TAU * float(i) / float(seg)
		var a1 := TAU * float(i + 1) / float(seg)
		var o0 := Vector3(x + cos(a0) * r_out, y, z + sin(a0) * r_out)
		var o1 := Vector3(x + cos(a1) * r_out, y, z + sin(a1) * r_out)
		var i0 := Vector3(x + cos(a0) * r_in, y, z + sin(a0) * r_in)
		var i1 := Vector3(x + cos(a1) * r_in, y, z + sin(a1) * r_in)
		_tri(st, o0, o1, i1, col)
		_tri(st, o0, i1, i0, col)
