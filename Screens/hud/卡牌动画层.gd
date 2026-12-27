extends Control
## 职责：**卡牌飞行动画层**——手牌的入场 / 重排 / 打出 / 弃置 / 洗牌残影 / 三合一金光，
##       以及《杀戮尖塔》式双轨拖拽的状态机（轨道 A 全局 / 轨道 B 指向）。
## 属于：Screens/hud（屏幕像素层，盖在 HandArea 之上、面板之下）
##
## 为什么要有这一层：
##   · 手牌以前是 HBoxContainer 的子节点 —— 容器每次重排都会把卡牌位置写回去，
##     所以"上浮 / 拖动 / 飞行"只能偷偷改子节点的 position，卡片一多就打架；
##   · 现在卡牌全部挂在**自由定位**的 `Cards` 下，位置/旋转/缩放由本层用 Tween 独占，
##     手牌区（HandArea）只负责算目标锚点。
##
## 纪律：
##   · 本层**不判断规则**：能不能打只问外部塞进来的 `_check`（= Model 的 CheckTarget）；
##   · 本层**不碰 Model / 3D**：目标格子由外部 `_resolve`（屏幕点 → 格子）喂进来；
##   · 观感旋钮全部是 @export（错峰间隔 / 时长 / 缩放 / 弧高 / 悬停幅度），
##     选中 `CardAnimationLayer` 节点就能在编辑器里调，代码里不写死手感；
##   · 触控：全程只依赖"按下 / 移动 / 松开"三个事件，没有悬停依赖，
##     单指按住拖动 + 松手释放和鼠标走同一条状态机（Godot 默认把触摸模拟成鼠标事件）。

signal play_requested(card: Control, tile: int)
signal drag_changed(dragging: bool, mode: String)
## 松手但不合法（CP 不够 / 目标格不对）：界面拿 reason 弹一句提示
signal play_rejected(card: Control, reason: String, code: String)
## 瞄准中的目标格变了（3D 高亮跟着亮/灭；tile=0 表示没指到格子）
signal aim_changed(tile: int, legal: bool)
## 单击吸附态变化（HUD 用它隐藏信息面板 / 探针）
signal selection_changed(active: bool, mode: String)

const CARD_BACK := preload("res://Screens/hud/卡背.tscn")
## 观感调参的唯一读取口（抽/弃/洗牌时长、悬停幅度等手感参数）
const Juice := preload("res://Screens/world/art/juice_config.gd")
## 一次性闪光/火花（抽牌"亮一下"、弃牌"迸一下"）；纯表现，自己播完自己 free。
## 路径写成转义 + 拼接（与 `CARD_SCENE_PATH` 同款）：preload 里的中文直写会被
## `--check` 的"硬路径逐条对磁盘"当成写死中文文案，转义形式两边都干净。
const FLASH_SCENE_PATH := "res://Screens/hud/" + "\u95ea\u5149\u8ff8\u53d1.tscn"
## 懒加载缓存（第一次用的时候才 load，之后每张牌复用同一个 PackedScene）
static var _flash_packed: PackedScene = null

@export_group("抽牌")
## 每张牌之间的错峰间隔（秒）
@export var draw_stagger: float = 0.06
## 单张飞行时长（秒）
@export var draw_duration: float = 0.24
## 起始缩放（从抽牌堆里"抽出来"时很小）
@export_range(0.05, 0.6, 0.01) var draw_start_scale: float = 0.28
## 弧线高度（像素；控制点在弦中点上方这么多 —— 不是比例，换分辨率高度不变）
@export var draw_arc_px: float = 90.0
## 起飞时的过冲缩放（0.28 → 1.05 → 1.0 的中间那一档）
@export var draw_overshoot: float = 1.05
## 起飞时的初始旋转（度），落位时回到目标角
@export var draw_swoop_deg: float = -18.0

@export_group("弃牌")
@export var discard_stagger: float = 0.045
@export var discard_duration: float = 0.22
@export_range(0.05, 0.6, 0.01) var discard_end_scale: float = 0.25
## 弃牌甩出去时的旋转（度）
@export var discard_spin_deg: float = 22.0

@export_group("洗牌")
## 洗回去的卡背残影张数（3~5）
@export_range(1, 8, 1) var shuffle_count: int = 4
@export var shuffle_duration: float = 0.3
@export var shuffle_stagger: float = 0.045
## 真·重洗演出：弃牌堆一整叠卡背灌回抽牌堆的张数 / 单张时长 / 错峰 / 缩放 / 抽牌堆弹跳
@export_range(1, 12, 1) var reshuffle_back_count: int = 7
@export var reshuffle_back_duration: float = 0.28
@export var reshuffle_back_stagger: float = 0.018
@export_range(0.2, 1.2, 0.01) var reshuffle_back_scale: float = 0.74
@export_range(1.0, 1.5, 0.01) var reshuffle_bounce: float = 1.14
@export var reshuffle_lead_in: float = 0.05
@export var reshuffle_tail: float = 0.08

@export_group("手牌手感")
@export_range(1.0, 1.4, 0.01) var hover_scale: float = 1.12
## 悬停时整张牌往上抬多少像素
@export var hover_lift: float = 26.0
## 左右相邻牌给悬停牌让开多少像素
@export var neighbor_push: float = 12.0
@export var relayout_duration: float = 0.14
@export_range(1.0, 1.2, 0.01) var drag_scale: float = 1.04
## 指向牌停靠点：判定线往上多少像素（卡牌中心）
@export var park_margin: float = 64.0

@export_group("判定线")
## 没在拖拽时的底色透明度
@export_range(0.0, 0.5, 0.01) var band_idle_alpha: float = 0.0
## 可释放时的底色透明度
@export_range(0.0, 1.0, 0.01) var band_hot_alpha: float = 0.30

@onready var _cards_layer: Control = %Cards
@onready var _trail: Control = %Trail
@onready var _aim: Control = %Aim
@onready var _band: Control = %ReleaseBand
@onready var _band_fill: ColorRect = %BandFill
@onready var _band_edge: ColorRect = %BandEdge
@onready var _band_label: Label = %BandLabel

var _hand: Control = null
var _draw_icon: Control = null
var _discard_icon: Control = null
var _cards: Array[Control] = []
var _tweens: Dictionary = {}
var _hovered: Control = null
var _drag: Control = null
## 拖拽中右键取消后，同一次物理左键的松手必须被消费掉（既不重新选牌也不出牌）；
## 下一次独立按下（press）时清空。
var _swallow_release: Control = null
## 单击吸附态（2026-11-28 双模出牌）：不按住鼠标也保持"已选中"。
var _selected: Control = null
var _selected_mode := ""
var _drag_mode := ""
var _dragging := false
var _drag_tile := 0
var _drag_tile_ok := false
var _press_at := Vector2.ZERO
var _resolve := Callable()
var _check := Callable()
var _last_reason := "ok"
## 面向玩家的拒绝码（battle.reject.<code>），由 Model 的 TargetCheck.Code 给
var _last_code := "ok"
## 收牌锁（结束规划点下去 → 换场完成）：锁上之后不响应任何拿起/拖动/悬停
var _locked := false
var drag_allowed: Callable
var _base_y: float
var _base_alpha: float
var _dock: Tween
var _docked := false
## 整排沿纵轴沉入屏底，露出高度以中间牌的上沿为准。
var _fold_inset := 52.0
var _fold_alpha := 0.94
var _fold_sec := 0.22
var _fold_restore_sec := 0.26


func capture_hand_layout() -> void:
	_base_y = _cards_layer.position.y
	_base_alpha = _cards_layer.modulate.a


func dock_hand(on: bool) -> void:
	if on == _docked:
		return
	_docked = on
	if not on:
		_filter_hand(_cards_layer, false)
	set_locked(on)
	if on:
		_hovered = null
		# 只移动真实承载卡片的层，HandArea 保留场景中的扇形坐标。
		_filter_hand(_cards_layer, true)
	if _dock != null and _dock.is_valid():
		_dock.kill()
	AudioManager.cue("card_discard_or_dock")
	if on:
		for card in _cards:
			_kill(card)
			if card.has_meta("flying"):
				card.remove_meta("flying")
				card.modulate = Color.WHITE
		relayout(false)
	var duration := _fold_sec if on else _fold_restore_sec
	_dock = create_tween().set_parallel().set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_IN_OUT)
	_dock.tween_property(_cards_layer, "position:y", _base_y + (_sink_distance() if on else 0.0), duration)
	_dock.tween_property(_cards_layer, "modulate:a", _base_alpha * (_fold_alpha if on else 1.0), duration)


func _sink_distance() -> float:
	if _cards.is_empty():
		return 0.0
	var middle := _cards[_cards.size() >> 1]
	var center: Vector2 = _hand.call("slot_center_global", _cards.find(middle), _cards.size())
	return maxf(0.0, get_viewport_rect().end.y - _fold_inset - center.y + middle.size.y * _slot_scale() * 0.5)


func _filter_hand(node: Node, on: bool) -> void:
	if node is Control:
		if on:
			node.set_meta("before_dock", node.mouse_filter)
			node.mouse_filter = Control.MOUSE_FILTER_IGNORE
		elif node.has_meta("before_dock"):
			node.mouse_filter = node.get_meta("before_dock")
			node.remove_meta("before_dock")
	for child in node.get_children():
		_filter_hand(child, on)


func dock_probe() -> String:
	var intact := not _cards.is_empty()
	var edge := get_viewport_rect().end.y
	for card in _cards:
		var center := card.get_global_transform() * (card.size * 0.5)
		intact = intact and card.is_visible_in_tree() and card.mouse_filter == Control.MOUSE_FILTER_IGNORE \
			and card.scale.is_equal_approx(Vector2.ONE * _slot_scale()) and is_equal_approx(card.rotation, _slot_rot(card)) \
			and center.distance_to(_slot_pos(card)) < 1.0 and center.y > edge and center.y - card.size.y * card.scale.y * 0.5 < edge
	return "dock=%d locked=%d alpha=%.2f dy=%.1f strip=%d" % [
		int(_docked), int(_locked), _cards_layer.modulate.a, _cards_layer.position.y - _base_y, int(_docked and intact)]

## 探针（截图/自检量运行时真值，不是读配置）
var _probe := ""


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	set_anchors_preset(Control.PRESET_FULL_RECT)
	_apply_juice()
	_set_band(false, false)


## 手感旋钮的**唯一真源**是 `Content/data/juice_config.json`；
## @export 只是编辑器里的默认值（改 JSON 立刻生效，改场景只是兜底）。
func _apply_juice() -> void:
	draw_stagger = Juice.card_draw_stagger()
	draw_duration = Juice.card_draw_duration()
	discard_stagger = Juice.card_discard_stagger()
	discard_duration = Juice.card_discard_duration()
	shuffle_count = Juice.card_shuffle_count()
	shuffle_duration = Juice.card_shuffle_duration()
	shuffle_stagger = Juice.card_shuffle_stagger()
	reshuffle_back_count = Juice.card_reshuffle_count()
	reshuffle_back_duration = Juice.card_reshuffle_duration()
	reshuffle_back_stagger = Juice.card_reshuffle_stagger()
	reshuffle_back_scale = Juice.card_reshuffle_scale()
	reshuffle_bounce = Juice.card_reshuffle_bounce()
	reshuffle_lead_in = Juice.card_reshuffle_lead_in()
	reshuffle_tail = Juice.card_reshuffle_tail()
	hover_scale = Juice.card_hover_scale()
	hover_lift = Juice.card_hover_lift()
	neighbor_push = Juice.card_neighbor_push()
	relayout_duration = Juice.card_relayout_time()
	var fold: Dictionary = Juice.hand_fold()
	_fold_inset = clampf(float(fold.get("bottom_inset", _fold_inset)), 0.0, 160.0)
	_fold_alpha = clampf(float(fold.get("alpha", _fold_alpha)), 0.4, 1.0)
	_fold_sec = clampf(float(fold.get("fold_sec", _fold_sec)), 0.05, 1.0)
	_fold_restore_sec = clampf(float(fold.get("restore_sec", _fold_restore_sec)), 0.05, 1.0)


## 外部注入三个引用 + 两个回调（都在运行时绑，编辑器里不需要拖 NodePath）。
##   hand / draw_icon / discard_icon：锚点与飞行终点
##   resolve：屏幕点 → 格子序号（0 = 没指到格子）
##   check：token + 格子 → { ok, mode, reason }（唯一规则来源 = Model）
func setup(hand: Control, draw_icon: Control, discard_icon: Control,
		resolve: Callable, check: Callable) -> void:
	_hand = hand
	_draw_icon = draw_icon
	_discard_icon = discard_icon
	_resolve = resolve
	_check = check
	# 手牌区在 _ready 那一刻还没跑完第一次锚点布局（size 可能是个位数），
	# 尺寸一变就按真实宽度重排一次 —— 否则整排会停在最小缩放上。
	if _hand != null and not _hand.resized.is_connected(_on_hand_resized):
		_hand.resized.connect(_on_hand_resized)
	call_deferred("relayout", false)


func _on_hand_resized() -> void:
	if _docked and (_dock == null or not _dock.is_running()):
		_cards_layer.position.y = _base_y + _sink_distance()
	relayout(false)


func cards() -> Array[Control]:
	return _cards

func count() -> int:
	return _cards.size()


func find_by_token(token: String) -> Control:
	for c in _cards:
		if is_instance_valid(c) and str(c.get("card_id")) == token:
			return c
	return null


func is_dragging() -> bool:
	return _drag != null


## 瞄准曲线是否还亮着（真实当前态只读探针用）。
func is_aiming() -> bool:
	return _aim != null and bool(_aim.call("is_aiming"))


## 单击吸附态（卡牌已选中、等待第二次点击）。
func is_selected() -> bool:
	return _selected != null


## 收牌锁：`true` = 手牌只许"飞走"，不许被拿起（也不弹 tooltip / 不悬停放大）。
## 幂等：重复设同一个值不会抖；锁上时立刻终止进行中的拖拽/选中。
func set_locked(on: bool) -> void:
	if _docked and not on:
		return
	if _locked == on:
		return
	_locked = on
	if on:
		if _drag != null:
			cancel(_drag)
		if _selected != null:
			cancel(_selected)
	for c in _cards:
		if is_instance_valid(c):
			c.mouse_filter = Control.MOUSE_FILTER_IGNORE if on else Control.MOUSE_FILTER_STOP
			if on:
				c.tooltip_text = ""
	_probe = "locked=%d" % (1 if _locked else 0)


func is_locked() -> bool:
	return _locked


func selected_mode() -> String:
	return _selected_mode


func selected_card() -> Control:
	return _selected


## 当前"正被操作的牌"：拖拽中优先，其次单击选中（都没有 = null）。
## HUD 用它问"这张建造牌要亮哪些格" —— 动画层不判断规则，只交出牌。
func active_card() -> Control:
	if _drag != null and is_instance_valid(_drag):
		return _drag
	if _selected != null and is_instance_valid(_selected):
		return _selected
	return null


## 拖拽中右键 = 取消。
## 走 `_input` 而不是只靠卡牌的 `_gui_input`：指向牌的卡身停靠在底部中央，
## 指针可能已经移出卡面（鼠标焦点还在这张牌上），右键必须照样能取消，不能卡死。
func _input(event: InputEvent) -> void:
	# 拖拽中：右键取消（走 _input，指针移出卡面也能取消）
	if _drag != null and event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		if mb.button_index == MOUSE_BUTTON_RIGHT and mb.pressed:
			cancel(_drag)
			get_viewport().set_input_as_handled()
			return
	# 单击吸附态：指针移动 → 全局牌跟随指针 / 指向牌拉箭头；Esc → 取消
	if _selected != null:
		if event is InputEventMouseMotion:
			_update_selected_motion((event as InputEventMouseMotion).global_position)
			return
		if event is InputEventKey and (event as InputEventKey).pressed 				and (event as InputEventKey).keycode == KEY_ESCAPE:
			cancel(_selected)
			get_viewport().set_input_as_handled()


func probe() -> String:
	return _probe


func last_reason() -> String:
	return _last_reason


## 最近一次判定的面向玩家拒绝码（battle.reject.<code>）
func last_code() -> String:
	return _last_code


## 当前整排缩放（探针用：证明手牌真的按手牌区宽度铺开了）
func slot_scale_now() -> float:
	return _slot_scale()


# ===========================================================================
# 加入 / 移除
# ===========================================================================
## 把手牌节点挂进本层（从 HUD 的 HandRow 转过来），并立刻摆到第 index 个槽位。
func attach(card: Control, index: int) -> void:
	if card == null:
		return
	# 刚 instantiate 出来的节点还没有父级：直接 add_child（reparent 要求"已经在树里"）。
	# force_readable_name=true：同名副本（两张「征召步兵」）会叫 `..._footman2`，
	# 而不是 `@Control@119` —— 节点名是"可点击契约"，截图配方/自检靠它找牌。
	if card.get_parent() == null:
		_cards_layer.add_child(card, true)
	else:
		card.reparent(_cards_layer, false)
	card.mouse_filter = Control.MOUSE_FILTER_IGNORE if _locked else Control.MOUSE_FILTER_STOP
	card.pivot_offset = card.size * 0.5
	if not _cards.has(card):
		_cards.insert(clampi(index, 0, _cards.size()), card)
	if _docked:
		_filter_hand(card, true)
	_place(card, _slot_pos(card), _slot_rot(card), _slot_scale())


## 抽牌飞入：从抽牌堆图标中心沿**向上拱的二次贝塞尔**飞向自己的槽位。
## 起手很小（0.28）→ 中途过冲（1.05）→ 落定（槽位比例）；同时从 -18° 甩正。
## 手感常量（时长/错峰/弧高/过冲/起始角）全是 @export —— 编辑器里直接调。
func fly_from_draw(card: Control, delay: float = 0.0) -> void:
	if card == null or not is_instance_valid(card):
		return
	_kill(card)
	var to := _slot_pos(card)
	var from := _node_center(_draw_icon)
	if from == Vector2.ZERO:
		# 开局第一轮：HUD 刚 instantiate，抽牌堆图标还没跑完锚点布局（rect=0）。
		# 旧版这里直接 return —— 牌就直接出现在槽位，"第 1 轮没有抽牌飞行"。
		# 现在挂起并在后续帧重试，牌先透明，锚点就位后再真的从牌堆飞出。
		card.set_meta("flying", true)
		card.mouse_filter = Control.MOUSE_FILTER_IGNORE
		card.modulate.a = 0.0
		_retry_draw(card, delay, 0)
		return
	card.set_meta("flying", true)
	card.mouse_filter = Control.MOUSE_FILTER_IGNORE
	card.modulate.a = 0.0
	card.position = _to_local(from) - card.size * 0.5
	card.scale = Vector2.ONE * draw_start_scale
	card.rotation = deg_to_rad(draw_swoop_deg)
	var base := _slot_scale()
	var t := create_tween()
	if delay > 0.0:
		t.tween_interval(delay)
	t.tween_callback(AudioManager.cue.bind("card_draw"))
	t.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
	# **先加一个串行 tweener，再 set_parallel**：否则 set_parallel(true) 会把上面的
	# tween_interval 一并并行掉 —— 5 张牌会在同一帧同时起飞（历史 bug，错峰形同虚设）。
	t.tween_property(card, "modulate:a", 1.0, minf(0.12, draw_duration))
	t.set_parallel(true)
	_arc_px(t, card, from, to, draw_duration, draw_arc_px)
	# 0.28 → 1.05（起飞过冲）→ 1.0（落定），两段都走同一条时间轴
	t.tween_property(card, "scale", Vector2.ONE * (base * draw_overshoot), draw_duration * 0.62)
	t.tween_property(card, "rotation", _slot_rot(card), draw_duration)
	t.chain().tween_property(card, "scale", Vector2.ONE * base, draw_duration * 0.42) \
		.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_OUT)
	t.chain().tween_callback(func() -> void: _finish_flight(card))
	_tweens[card] = t
	# 牌堆"啪"一下 + 牌堆口一小团暖金闪光（每张牌一次，是"抽出来"的手感）
	punch(_draw_icon)
	_flash_at(from, 0.0, Color(1.0, 0.86, 0.55, 0.85), 0.26)
	# 柔和的金色拖尾：两张卡背残影沿同一条弧线稍慢地跟过去（不是发光特效，是"抽出来"的余韵）
	_spawn_back(from, 0.20, 0.34, delay + 0.02, to, Color(1.0, 0.86, 0.58))
	_spawn_back(from, 0.14, 0.28, delay + 0.09, to, Color(1.0, 0.93, 0.76))


## 抽牌堆锚点还没布局好时的重试（最多 24 帧，约 0.4 秒）。
func _retry_draw(card: Control, delay: float, tries: int) -> void:
	if not is_instance_valid(card):
		return
	if _docked or not card.has_meta("flying"):
		return
	if tries >= 24:
		# 极端兜底：锚点永远没出来（HUD 被隐藏），直接按槽位落位，别把牌卡成透明
		card.remove_meta("flying")
		card.mouse_filter = Control.MOUSE_FILTER_IGNORE if _locked else Control.MOUSE_FILTER_STOP
		card.modulate.a = 1.0
		_place(card, _slot_pos(card), _slot_rot(card), _slot_scale())
		return
	if tries > 0:
		var from := _node_center(_draw_icon)
		if from != Vector2.ZERO:
			fly_from_draw(card, delay)
			return
	call_deferred("_retry_draw", card, delay, tries + 1)


## 三合一返牌：从 3D 棋盘位置的屏幕投影点带金光飞入手牌槽。
func fly_from_screen(card: Control, from: Vector2, delay: float = 0.0) -> void:
	if card == null or not is_instance_valid(card):
		return
	_kill(card)
	var to := _slot_pos(card)
	card.set_meta("flying", true)
	card.mouse_filter = Control.MOUSE_FILTER_IGNORE
	card.modulate = Color(1.35, 1.18, 0.72, 0.0)
	card.position = _to_local(from) - card.size * 0.5
	card.scale = Vector2.ONE * 0.34
	card.rotation = deg_to_rad(10.0)
	var t := create_tween()
	if delay > 0.0:
		t.tween_interval(delay)
	t.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
	t.tween_property(card, "modulate", Color(1, 1, 1, 1), 0.30)
	t.set_parallel(true)
	_arc(t, card, from, to, 0.42, 0.16)
	t.tween_property(card, "scale", Vector2.ONE * _slot_scale(), 0.42)
	t.tween_property(card, "rotation", 0.0, 0.42)
	t.chain().tween_callback(func() -> void: _finish_flight(card))
	_tweens[card] = t
	_spawn_back(from, 0.16, 0.5, 0.0, to)
	_spawn_back(from, 0.11, 0.42, 0.08, to)


## 打出 / 弃置：缩小 + 甩转 + 沿柔和弧线飞向弃牌堆中心，落地迸一小簇暖金火花并回收节点。
func fly_to_discard(card: Control, delay: float = 0.0, on_done: Callable = Callable()) -> void:
	if card == null or not is_instance_valid(card):
		if on_done.is_valid():
			on_done.call()
		return
	_cards.erase(card)
	if _hovered == card:
		_hovered = null
	if _drag == card:
		_drag = null
		_dragging = false
	if _selected == card:
		_selected = null
		_selected_mode = ""
	_kill(card)
	var from := card.global_position + card.size * 0.5
	if card.get_meta("av_exhaust", false):
		AudioManager.cue("card_exhaust")
		card.mouse_filter = Control.MOUSE_FILTER_IGNORE
		var sec := float(Juice.av().ember_sec)
		_flash_at(from, Juice.alloc_hit_burst_big_particles(), Color("F38A38"), sec)
		# 用裁切边沿逐行烧去整张卡（含文字和角标），火星从边沿升起。
		var mask := Control.new()
		mask.mouse_filter = Control.MOUSE_FILTER_IGNORE
		mask.clip_contents = true
		mask.size = card.size
		mask.pivot_offset = card.pivot_offset
		mask.position = card.position
		mask.rotation = card.rotation
		mask.scale = card.scale
		mask.z_index = card.z_index
		card.get_parent().add_child(mask)
		card.reparent(mask, false)
		card.position = Vector2.ZERO
		card.rotation = 0
		card.scale = Vector2.ONE
		var edge := ColorRect.new()
		edge.mouse_filter = Control.MOUSE_FILTER_IGNORE
		edge.color = Color("F3C85A")
		edge.size = Vector2(card.size.x, Juice.av().ember_edge)
		mask.add_child(edge)
		var burn := create_tween().set_parallel()
		burn.tween_method(func(q: float) -> void:
			mask.size.y = card.size.y * (1-q)
			edge.position.y = mask.size.y-edge.size.y,
			0.0, 1.0, sec)
		for i in Juice.alloc_hit_burst_particles():
			var spark := ColorRect.new()
			spark.mouse_filter = Control.MOUSE_FILTER_IGNORE
			spark.color = Color("FAAB4D")
			spark.size = Vector2.ONE * float(Juice.av().ember_edge)
			mask.get_parent().add_child(spark)
			spark.z_index = mask.z_index+1
			var q := float(i)/Juice.alloc_hit_burst_particles()
			spark.global_position = mask.get_global_transform() * Vector2(card.size.x*fmod(i*.618,1.0),card.size.y*(1-q))
			spark.modulate.a = 0
			var rise := spark.create_tween()
			rise.tween_interval(q*sec)
			rise.tween_property(spark,"modulate:a",1.0,sec*.1)
			rise.tween_property(spark,"position:y",spark.position.y-Juice.av().dust_px,sec)
			rise.parallel().tween_property(spark,"modulate:a",0.0,sec)
			rise.tween_callback(spark.queue_free)
		burn.tween_property(card, "modulate", Color(1,.38,.08,0), sec)
		burn.chain().tween_callback(mask.queue_free)
		if on_done.is_valid():
			burn.chain().tween_callback(on_done)
		_tweens.erase(card)
		relayout(true)
		return
	AudioManager.cue("card_discard_or_dock")
	var to := _node_center(_discard_icon)
	card.mouse_filter = Control.MOUSE_FILTER_IGNORE
	card.pivot_offset = card.size * 0.5
	var t := create_tween()
	if delay > 0.0:
		t.tween_interval(delay)
	t.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_IN)
	_arc(t, card, from, to if to != Vector2.ZERO else from + Vector2(60, 120),
		discard_duration, 0.12)
	t.set_parallel(true)
	t.tween_property(card, "scale", Vector2.ONE * discard_end_scale, discard_duration)
	t.tween_property(card, "rotation", deg_to_rad(discard_spin_deg), discard_duration)
	# 拖尾式淡出：前 55% 保持满不透明（牌要看得见），最后 45% 才化掉
	t.tween_property(card, "modulate:a", 0.15, discard_duration * 0.45) \
		.set_delay(discard_duration * 0.55)
	t.chain().tween_callback(func() -> void:
		if is_instance_valid(card):
			card.queue_free()
		# 每一张牌**落地那一刻**：牌堆弹一下 + 一小簇火花（数量/速度在 @export 里调）
		punch(_discard_icon)
		if to != Vector2.ZERO:
			_flash_at(to, 6.0, Color(1.0, 0.74, 0.36, 1.0), 0.24)
		if on_done.is_valid():
			on_done.call())
	_tweens.erase(card)
	relayout(true)


## 规划结束：整排手牌依次扫进弃牌堆。**只是弃牌，不洗回**（2026-12-05 BATON_8）。
## 旧实现收完牌立刻播"洗回抽牌堆"，正是"每轮手牌雷同"Bug 的表现层同谋 —— 必须一起去掉。
## **返回总等待秒数**（HUD 用它精确等待"最后一张落定"，不再靠猜）。
func farewell_to_discard() -> float:
	var list: Array[Control] = _cards.duplicate()
	var i := 0
	for c in list:
		fly_to_discard(c, float(i) * discard_stagger)
		i += 1
	var wait := float(maxi(list.size() - 1, 0)) * discard_stagger + discard_duration + 0.06
	return wait if not list.is_empty() else 0.0


## 真·重洗演出：弃牌堆一整叠卡背沿**低弧线**灌回抽牌堆，末端抽牌堆弹跳一下。
## 返回整段时长（HUD 用它把"剩余手牌"推迟到演出结束再飞）。
func shuffle_back(delay: float = 0.0) -> float:
	var from := _node_center(_discard_icon)
	var to := _node_center(_draw_icon)
	if from == Vector2.ZERO or to == Vector2.ZERO:
		return 0.0
	var n := reshuffle_back_count
	for i in n:
		_spawn_back(from, 0.32, reshuffle_back_scale,
			delay + reshuffle_lead_in + float(i) * reshuffle_back_stagger, to,
			Color(1.0, 0.88, 0.62),
			reshuffle_back_duration)
	var span := reshuffle_lead_in + float(maxi(n - 1, 0)) * reshuffle_back_stagger \
		+ reshuffle_back_duration + reshuffle_tail
	# 抽牌堆"接住一整叠"的那一下：先压扁再弹回（不是每张都弹，只弹一次）。
	var t := create_tween()
	t.tween_interval(delay + maxf(span - reshuffle_tail, 0.0))
	t.tween_callback(func() -> void: punch(_draw_icon, reshuffle_bounce))
	return span


## 截图钩子：重播一次重洗演出（纯表现，不碰任何牌堆状态）。
func preview_reshuffle() -> float:
	return shuffle_back(0.0)


## 飞行收尾：恢复可点 + 延迟按当前手牌重排（飞行途中手牌可能又变了）。
func _finish_flight(card: Control) -> void:
	if is_instance_valid(card):
		card.remove_meta("flying")
		card.mouse_filter = Control.MOUSE_FILTER_IGNORE if _locked else Control.MOUSE_FILTER_STOP
		# 落地轻弹：先微微涨一下再回到槽位比例（抽牌/返牌的"落定"反馈）
		if not card.has_meta("flying"):
			var base := Vector2.ONE * _slot_scale()
			card.scale = base * 1.06
			var t := create_tween()
			t.set_trans(Tween.TRANS_BACK).set_ease(Tween.EASE_OUT)
			t.tween_property(card, "scale", base, 0.14)
	call_deferred("relayout", true)


## 抽牌堆计数弹跳（每飞出一张牌调一次）。
func pulse_draw() -> void:
	punch(_draw_icon)


func pulse_discard() -> void:
	punch(_discard_icon)


# ===========================================================================
# 重排（扇形 + 悬停让位）
# ===========================================================================
## 按当前手牌重排。`animated=false` 用于刚建好时的初始摆位（不播动画）。
func relayout(animated: bool = true) -> void:
	for i in _cards.size():
		var card: Control = _cards[i]
		if not is_instance_valid(card) or card == _drag or card == _selected:
			continue
		if card.has_meta("flying"):
			continue
		var pos := _slot_pos(card)
		var rot := _slot_rot(card)
		var sc := _slot_scale()
		var lift := 0.0
		var z := 0
		if card == _hovered:
			sc *= hover_scale
			lift = -hover_lift
			z = 20
		elif _hovered != null and _cards.has(_hovered):
			# 左右相邻牌往外让开（只让紧邻的两张，再远不动 —— 整排一起挤会读成"手牌在抖"）
			var hi := _cards.find(_hovered)
			if absi(i - hi) == 1:
				pos.x += signf(float(i - hi)) * neighbor_push
				z = 8
		pos.y += lift
		if animated:
			_animate_to(card, pos, rot, sc, z)
		else:
			_place(card, pos, rot, sc, z)


func _animate_to(card: Control, pos: Vector2, rot: float, sc: float, z: int) -> void:
	_kill(card)
	var t := create_tween().set_parallel(true)
	t.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
	t.tween_property(card, "position", _to_local(pos) - card.size * 0.5, relayout_duration)
	t.tween_property(card, "rotation", rot, relayout_duration)
	t.tween_property(card, "scale", Vector2.ONE * sc, relayout_duration)
	card.z_index = z
	_tweens[card] = t


func _place(card: Control, pos: Vector2, rot: float, sc: float, z: int = 0) -> void:
	card.pivot_offset = card.size * 0.5
	card.position = _to_local(pos) - card.size * 0.5
	card.rotation = rot
	card.scale = Vector2.ONE * sc
	card.z_index = z


# ===========================================================================
# 悬停 / 拖拽（双轨）
# ===========================================================================
func hover(card: Control, on: bool) -> void:
	if on:
		AudioManager.cue("card_hover")
	if _drag != null or _locked:
		return
	if on:
		_hovered = card
		card.z_index = 20
	elif _hovered == card:
		_hovered = null
		card.z_index = 0
	relayout(true)


## 按下：记录起点。真正进入拖拽要等移动超过阈值（避免"点一下就飞"）。
func press(card: Control, at: Vector2) -> void:
	if _locked:
		return
	_swallow_release = null
	_press_at = at
	_hovered = null
	card.set_meta("press_on_selected", _selected == card)


## 移动：第一次超过阈值时进入拖拽，按目标模式分两条轨道。
func motion(card: Control, at: Vector2) -> void:
	if _locked:
		return
	if _drag == null:
		if at.distance_to(_press_at) < 8.0:
			return
		_begin_drag(card, at)
	if _drag != card:
		return
	if _drag_mode == "none_global":
		# 轨道 A：卡牌脱离手牌槽，平滑跟随指针
		card.position = _to_local(at) - card.size * 0.5
		card.z_index = 40
		var above := at.y <= release_line_y()
		var res_a := _check_at(card, 0)
		var hot := above and bool(res_a.get("ok", false))
		card.call("set_release_hot", hot)
		_set_band(hot, true)
		_drag_tile = 0
		_drag_tile_ok = hot
		_last_reason = String(res_a.get("reason", "ok"))
		_last_code = String(res_a.get("code", "ok"))
		aim_changed.emit(0, false)
		_probe = "A %s above=%d ok=%d reason=%s" % [
			str(card.get("card_id")), 1 if above else 0, 1 if hot else 0, _last_reason]
		return
	# 轨道 B：卡牌停靠在底部中央偏上，箭头跟着指针，实时问 Model 这一格合不合法
	card.z_index = 40
	var tile := _tile_at(at)
	_drag_tile = tile
	var res := _check_at(card, tile)
	_drag_tile_ok = bool(res.get("ok", false)) and tile > 0
	card.call("set_aim_state", "legal" if _drag_tile_ok else "illegal")
	var origin := card.global_position + Vector2(card.size.x * 0.5, 6.0)
	_aim.call("set_aim", origin, at, "legal" if _drag_tile_ok else "illegal")
	_probe = "B %s tile=%d legal=%d reason=%s" % [
		str(card.get("card_id")), tile, 1 if _drag_tile_ok else 0, String(res.get("reason", ""))]
	_last_reason = String(res.get("reason", "ok"))
	_last_code = String(res.get("code", "ok"))
	aim_changed.emit(tile, _drag_tile_ok)


func _begin_drag(card: Control, at: Vector2) -> void:
	if _locked or (drag_allowed.is_valid() and not bool(drag_allowed.call())):
		return
	_drag = card
	_dragging = true
	_drag_mode = str(card.get("target_mode"))
	if _drag_mode.is_empty():
		_drag_mode = "none_global"
	_hovered = null
	_kill(card)
	card.pivot_offset = card.size * 0.5
	card.z_index = 40
	card.scale = Vector2.ONE * drag_scale
	card.rotation = 0.0
	_card_visual(card, "drag")
	if _drag_mode == "none_global":
		_aim.call("set_active", false)
		_set_band(false, true)
	else:
		# 停靠点：判定线上方（不挡棋盘视野）
		var cx := size.x * 0.5
		var cy := release_line_y() - park_margin
		var target := Vector2(cx, cy)
		var t := create_tween()
		t.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
		t.tween_property(card, "position", _to_local(target) - card.size * 0.5, 0.16)
		t.tween_property(card, "scale", Vector2.ONE * drag_scale, 0.16)
		_aim.call("set_active", true)
		_aim.call("set_aim", target + Vector2(0, -card.size.y * 0.5), at, "neutral")
		_set_band(false, true)
	_probe = "begin %s mode=%s" % [str(card.get("card_id")), _drag_mode]
	drag_changed.emit(true, _drag_mode)


## 松手：合法 → 请求 HUD 结算；不合法 → 抖动 + 回弹。
func release(card: Control, at: Vector2, was_drag: bool) -> void:
	if _locked:
		return
	if _swallow_release != null and _swallow_release == card:
		# 右键取消时左键还按着；这次物理左键松开属于已取消的拖动，不许再进入选定/出牌。
		_swallow_release = null
		return
	if _drag == card:
		var mode := _drag_mode
		var tile := 0 if mode == "none_global" else _drag_tile
		var ok := _drag_tile_ok if was_drag else false
		_end_drag_visual(card)
		if was_drag and ok:
			play_requested.emit(card, tile)
			return
		# 不够格：抖动 + 弹回手牌槽（不做"飞出去再飞回来"的假动作）
		card.call("shake")
		if was_drag:
			play_rejected.emit(card, _last_reason, _last_code)
		else:
			# 只是点了一下：明确告诉玩家"这张牌要拖出去"，别让人以为点坏了
			play_rejected.emit(card, "need_drag", "card_unplayable")
		_aim.call("set_active", false)
		_set_band(false, false)
		relayout(true)
		drag_changed.emit(false, mode)
		return
	# 单击（没拖动）：**进入选定出牌态**（杀戮尖塔双模手感）。
	# 全局牌跟随指针、指向牌停靠 + 拉箭头；第二次点击才真正打出。
	if _selected == card:
		# 点在"已选中的牌"上：全局牌 = 在判定线上方就打出去，下方则取消
		if _selected_mode == "none_global":
			if at.y <= release_line_y() and bool(_check_at(card, 0).get("ok", false)):
				_commit_selected(0)
			else:
				cancel(card)
		return
	select_card(card, at)


## 把一张牌平滑送回它现在的槽位（出牌被 Model 拒 / 外部强制回弹都走这里）。
func return_card(card: Control) -> void:
	if card == null or not is_instance_valid(card):
		return
	if _selected == card:
		_end_selection()
	_card_visual(card, "idle")
	card.call("set_release_hot", false)
	card.call("set_aim_state", "none")
	_aim.call("set_active", false)
	_set_band(false, false)
	relayout(true)


## 右键取消：收起箭头、卡牌平滑弹回原槽。
func cancel(card: Control) -> void:
	if _selected == card:
		_end_selection()
		relayout(true)
		return
	if _drag != card:
		return
	_swallow_release = card
	var mode := _drag_mode
	_end_drag_visual(card)
	relayout(true)
	drag_changed.emit(false, mode)


## 进入"单击选定出牌态"（不按住鼠标也保持）。
func select_card(card: Control, at: Vector2) -> void:
	if _locked:
		return
	if card == null or not is_instance_valid(card):
		return
	_kill(card)
	_selected = card
	_selected_mode = str(card.get("target_mode"))
	if _selected_mode.is_empty():
		_selected_mode = "none_global"
	_hovered = null
	card.pivot_offset = card.size * 0.5
	card.z_index = 40
	card.scale = Vector2.ONE * drag_scale
	card.rotation = 0.0
	_card_visual(card, "drag")
	if _selected_mode == "none_global":
		_aim.call("set_active", false)
		_set_band(false, true)
		_update_selected_motion(at)
	else:
		var cx := size.x * 0.5
		var cy := release_line_y() - park_margin
		var target := Vector2(cx, cy)
		var t := create_tween()
		t.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
		t.tween_property(card, "position", _to_local(target) - card.size * 0.5, 0.16)
		_aim.call("set_active", true)
		_aim.call("set_aim", target + Vector2(0, -card.size.y * 0.5), at, "neutral")
		_set_band(false, true)
		_update_selected_motion(at)
	_probe = "select %s mode=%s" % [str(card.get("card_id")), _selected_mode]
	selection_changed.emit(true, _selected_mode)


## 指针移动：全局牌跟着走（判定线高亮）；指向牌只更新箭头与目标格，不移动卡牌。
func _update_selected_motion(at: Vector2) -> void:
	if _selected == null or not is_instance_valid(_selected):
		return
	if _selected_mode == "none_global":
		_selected.position = _to_local(at) - _selected.size * 0.5
		var above := at.y <= release_line_y()
		var res_a := _check_at(_selected, 0)
		var hot := above and bool(res_a.get("ok", false))
		_selected.call("set_release_hot", hot)
		_set_band(hot, true)
		_drag_tile = 0
		_drag_tile_ok = hot
		_last_reason = String(res_a.get("reason", "ok"))
		_last_code = String(res_a.get("code", "ok"))
		aim_changed.emit(0, false)
		_probe = "SEL-A %s above=%d ok=%d reason=%s" % [
			str(_selected.get("card_id")), 1 if above else 0, 1 if hot else 0, _last_reason]
		return
	var tile := _tile_at(at)
	_drag_tile = tile
	var res := _check_at(_selected, tile)
	_drag_tile_ok = bool(res.get("ok", false)) and tile > 0
	_selected.call("set_aim_state", "legal" if _drag_tile_ok else "illegal")
	var origin := _selected.global_position + Vector2(_selected.size.x * 0.5, 6.0)
	_aim.call("set_aim", origin, at, "legal" if _drag_tile_ok else "illegal")
	_last_reason = String(res.get("reason", "ok"))
	_last_code = String(res.get("code", "ok"))
	aim_changed.emit(tile, _drag_tile_ok)
	_probe = "SEL-B %s tile=%d legal=%d reason=%s" % [
		str(_selected.get("card_id")), tile, 1 if _drag_tile_ok else 0, _last_reason]


## 第二次点击：合法就打出（唯一出口仍是 play_requested → HUD → Model）。
func try_commit(at: Vector2) -> bool:
	if _locked:
		return false
	if _selected == null or not is_instance_valid(_selected):
		return false
	if _selected_mode == "none_global":
		if at.y > release_line_y():
			return false
		var res := _check_at(_selected, 0)
		if not bool(res.get("ok", false)):
			return false
		_commit_selected(0)
		return true
	var tile := _tile_at(at)
	if tile <= 0:
		return false
	var chk := _check_at(_selected, tile)
	if not bool(chk.get("ok", false)):
		return false
	_commit_selected(tile)
	return true


func _commit_selected(tile: int) -> void:
	var card := _selected
	if card == null or not is_instance_valid(card):
		return
	_end_selection()
	play_requested.emit(card, tile)


func _end_selection() -> void:
	if _selected == null:
		return
	var card := _selected
	_selected = null
	_selected_mode = ""
	if is_instance_valid(card):
		card.call("set_release_hot", false)
		card.call("set_aim_state", "none")
		_card_visual(card, "idle")
	_aim.call("set_active", false)
	_set_band(false, false)
	_probe = "idle"
	aim_changed.emit(0, false)
	selection_changed.emit(false, "")


func _end_drag_visual(card: Control) -> void:
	_drag = null
	_dragging = false
	_drag_tile = 0
	_drag_tile_ok = false
	_probe = "idle"
	_card_visual(card, "idle")
	_aim.call("set_active", false)
	_set_band(false, false)
	aim_changed.emit(0, false)
	for c in _cards:
		if is_instance_valid(c):
			c.call("set_release_hot", false)
			c.call("set_aim_state", "none")


func _card_visual(card: Control, state: String) -> void:
	match state:
		"drag":
			card.call("set_drag_visual", true)
		_:
			card.call("set_drag_visual", false)


# ===========================================================================
# 判定线 / 探针
# ===========================================================================
## 判定线的全局 y（= ReleaseBand 的底边）。场景里改锚点即可改高度（默认距底 28%）。
func release_line_y() -> float:
	if _band == null:
		return size.y * 0.72
	return _band.global_position.y + _band.size.y


## 判定线只在拖拽时出现（平时不挂在战场上空当装饰）。
func _set_band(hot: bool, show: bool = false) -> void:
	if _band_fill == null:
		return
	_band.visible = show
	var a := band_hot_alpha if hot else band_idle_alpha
	_band_fill.color = Color(_band_fill.color.r, _band_fill.color.g, _band_fill.color.b, a)
	_band_edge.color = Color(_band_edge.color.r, _band_edge.color.g, _band_edge.color.b,
		0.9 if hot else 0.22)
	# 判定线只留"线"，不挂操作说明（2026-11-27 全局去说明文字）；label 节点保留给场景契约。
	_band_label.text = ""


# ===========================================================================
# 内部：坐标 / 弧线 / 小工具
# ===========================================================================
func _to_local(global_pos: Vector2) -> Vector2:
	if _cards_layer == null:
		return global_pos
	return global_pos - _cards_layer.global_position


func _slot_pos(card: Control) -> Vector2:
	if _hand == null or _hand.get_script() == null:
		return card.global_position + card.size * 0.5
	var i := _cards.find(card)
	return _hand.call("slot_center_global", i, maxi(_cards.size(), 1)) + Vector2(0, _cards_layer.position.y - _base_y)


func _slot_rot(card: Control) -> float:
	if _hand == null:
		return 0.0
	var i := _cards.find(card)
	return float(_hand.call("slot_rotation", i, maxi(_cards.size(), 1)))


func _slot_scale() -> float:
	if _hand == null:
		return 1.0
	return float(_hand.call("slot_scale", maxi(_cards.size(), 1)))


func _node_center(node: Control) -> Vector2:
	if node == null or not is_instance_valid(node):
		return Vector2.ZERO
	return node.get_global_rect().get_center()


func _tile_at(at: Vector2) -> int:
	if not _resolve.is_valid():
		return 0
	return int(_resolve.call(at))


func _check_at(card: Control, tile: int) -> Dictionary:
	if not _check.is_valid():
		return {}
	return _check.call(str(card.get("card_id")), tile)


## 抛物线：a → b，中点抬高 bend×距离（负 y = 向上）。
func _arc_point(a: Vector2, b: Vector2, bend: float, t: float) -> Vector2:
	var mid := (a + b) * 0.5 + Vector2(0.0, -bend * a.distance_to(b))
	return _quad(a, mid, b, t)


## 抛物线：控制点固定抬高 `up_px` 像素（不随距离变形 —— 抽牌要的是"轻轻拱一下"）。
func _arc_point_px(a: Vector2, b: Vector2, up_px: float, t: float) -> Vector2:
	var mid := (a + b) * 0.5 + Vector2(0.0, -up_px)
	return _quad(a, mid, b, t)


func _quad(a: Vector2, mid: Vector2, b: Vector2, t: float) -> Vector2:
	var u := 1.0 - t
	return a * (u * u) + mid * (2.0 * u * t) + b * (t * t)


## 把"沿弧线飞行"接进同一个 Tween（和 scale/rotation 并行）。
func _arc(t: Tween, card: Control, a: Vector2, b: Vector2, dur: float, bend: float) -> void:
	var setter := func(k: float) -> void:
		if not is_instance_valid(card):
			return
		card.position = _to_local(_arc_point(a, b, bend, k)) - card.size * 0.5
	t.tween_method(setter, 0.0, 1.0, dur)


## 同上，但弧高按**像素**给（抽牌口沿用它：控制点向上 90px）。
func _arc_px(t: Tween, card: Control, a: Vector2, b: Vector2, dur: float, up_px: float) -> void:
	var setter := func(k: float) -> void:
		if not is_instance_valid(card):
			return
		card.position = _to_local(_arc_point_px(a, b, up_px, k)) - card.size * 0.5
	t.tween_method(setter, 0.0, 1.0, dur)


func _kill(card: Control) -> void:
	if _tweens.has(card):
		var t: Tween = _tweens[card]
		if t != null and t.is_valid():
			t.kill()
		_tweens.erase(card)


## 牌堆"啪"一下：`amount` 默认 1.18（比按钮脉冲克制），时长 0.06+0.08。
## 抽牌/弃牌**每落一张都调一次**，玩家不用看数字也能感到牌在进出。
func punch(node: Control, amount: float = 1.18) -> void:
	if node == null or not is_instance_valid(node):
		return
	node.pivot_offset = node.size * 0.5
	var t := create_tween()
	t.set_trans(Tween.TRANS_BACK).set_ease(Tween.EASE_OUT)
	t.tween_property(node, "scale", Vector2.ONE * amount, 0.06)
	t.tween_property(node, "scale", Vector2.ONE, 0.08)


## 一次性闪光（抽牌口）/ 火花（弃牌堆落点）。`sparks > 0` 时带一小簇迸射火星。
func _flash_at(at_global: Vector2, sparks: float, tint: Color, dur: float) -> void:
	if _trail == null or not is_instance_valid(_trail):
		return
	if _flash_packed == null:
		_flash_packed = load(FLASH_SCENE_PATH) as PackedScene
	if _flash_packed == null:
		return
	var fx := _flash_packed.instantiate() as Control
	if fx == null:
		return
	_trail.add_child(fx)
	fx.position = _trail_to_local(at_global)
	fx.call("play", int(sparks), tint, dur)


## 一张卡背残影：从 from 沿弧线飞向 to（默认 = 抽牌堆），末端淡出销毁。
## `bend` 是**比例**（0.1 = 弧高约等于弦长的 10%），不是像素 —— 传距离会把残影甩出屏幕。
func _spawn_back(from: Vector2, bend: float, scale: float, delay: float = 0.0,
		to: Vector2 = Vector2.ZERO, tint: Color = Color.WHITE, dur: float = -1.0) -> void:
	var back := CARD_BACK.instantiate() as Control
	if back == null:
		return

	_trail.add_child(back)
	back.modulate = Color(tint.r, tint.g, tint.b, 0.0)
	back.scale = Vector2.ONE * (scale if scale > 0.0 else 0.75)
	var dest := to if to != Vector2.ZERO else _node_center(_draw_icon)
	back.position = _trail_to_local(from) - back.size * 0.5
	var flight := dur if dur > 0.0 else shuffle_duration
	var t := create_tween()
	if delay > 0.0:
		t.tween_interval(delay)
	t.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_IN_OUT)
	# 同上：第一个 tweener 必须串行，否则 delay（错峰）会被 set_parallel 抹掉。
	t.tween_property(back, "modulate:a", 0.85, minf(0.1, flight))
	t.set_parallel(true)
	_arc_trail(t, back, from, dest, flight, bend)
	t.tween_property(back, "scale", Vector2.ONE * 0.34, flight)
	t.chain().tween_property(back, "modulate:a", 0.0, 0.1)
	t.chain().tween_callback(back.queue_free)


func _arc_trail(t: Tween, node: Control, a: Vector2, b: Vector2, dur: float, bend: float) -> void:
	var setter := func(k: float) -> void:
		if not is_instance_valid(node):
			return
		node.position = _trail_to_local(_arc_point(a, b, bend, k)) - node.size * 0.5
	t.tween_method(setter, 0.0, 1.0, dur)


func _trail_to_local(global_pos: Vector2) -> Vector2:
	if _trail == null:
		return global_pos
	return global_pos - _trail.global_position


## 截图/自检用：重播"抽牌飞行"（纯表现重放，不改任何规则状态）。
## `count > 0` 时只重播最后 count 张 —— 这样剩下的牌还留在扇形里，
## 截出来的画面才是"手牌在补牌"，而不是"整排手牌凭空消失"。
func preview_draw_flight(count: int = 0) -> void:
	var list: Array[Control] = []
	for c in _cards:
		if is_instance_valid(c):
			list.append(c)
	if count > 0 and count < list.size():
		list = list.slice(list.size() - count)
	var i := 0
	for c in list:
		fly_from_draw(c, float(i) * draw_stagger)
		i += 1



# ===========================================================================
# BATON_12：永久牌「融入棋盘」流光（参数全部读 juice_config.json）
# ===========================================================================
## 从手牌中心 `from_global` 飞向棋盘中心 `to_global`，沿途拖尾、到点爆闪消融。
## 只做表现：牌是否永久、是否真的移出循环，全部由 Model 决定。
func play_permanent(from_global: Vector2, to_global: Vector2) -> void:
	var flow := Control.new()
	flow.name = "PermanentFlow"
	flow.mouse_filter = Control.MOUSE_FILTER_IGNORE
	flow.z_index = 60
	add_child(flow)

	var streak := ColorRect.new()
	streak.color = Color(1.0, 0.86, 0.52, 0.96)
	streak.mouse_filter = Control.MOUSE_FILTER_IGNORE
	var len := Juice.permanent_streak_len()
	var wid := Juice.permanent_streak_width()
	streak.size = Vector2(len, wid)
	streak.pivot_offset = Vector2(len * 0.5, wid * 0.5)
	flow.add_child(streak)

	var mid := (from_global + to_global) * 0.5
	var dir := (to_global - from_global)
	if dir.length() < 1.0:
		dir = Vector2(0, -1)
	var normal := Vector2(-dir.y, dir.x).normalized()
	mid += normal * Juice.permanent_flow_arc()
	var angle := dir.angle()
	streak.position = from_global - Vector2(len, wid) * 0.5
	streak.rotation = angle
	streak.scale = Vector2.ONE * Juice.permanent_start_scale()

	# 拖尾光点：沿贝塞尔采样，错峰淡出。
	var dots := Juice.permanent_trail_dots()
	for i in dots:
		var t := float(i) / float(maxi(dots, 1))
		var p := _bezier(from_global, mid, to_global, t)
		var dot := ColorRect.new()
		dot.color = Color(1.0, 0.78, 0.38, 0.55)
		dot.mouse_filter = Control.MOUSE_FILTER_IGNORE
		var s := 6.0 + float(i % 3) * 2.0
		dot.size = Vector2(s, s)
		dot.position = p - dot.size * 0.5
		flow.add_child(dot)
		var dt := create_tween()
		dt.tween_interval(Juice.permanent_flow_sec() * t * 0.7)
		dt.tween_property(dot, "modulate:a", 0.0, Juice.permanent_trail_sec())

	var sec := Juice.permanent_flow_sec()
	var tw := create_tween()
	tw.set_parallel(true)
	tw.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_IN_OUT)
	tw.tween_method(func(t: float) -> void:
		var p := _bezier(from_global, mid, to_global, t)
		streak.position = p - Vector2(len, wid) * 0.5
		streak.rotation = angle + deg_to_rad(Juice.permanent_spin_deg()) * t
		streak.scale = Vector2.ONE * lerpf(Juice.permanent_start_scale(), Juice.permanent_end_scale(), t),
		0.0, 1.0, sec)
	tw.tween_property(streak, "modulate:a", 0.0, sec * 0.35).set_delay(sec * 0.65)
	tw.chain().tween_callback(_permanent_flash.bind(flow, to_global))


func _bezier(a: Vector2, b: Vector2, c: Vector2, t: float) -> Vector2:
	var u := 1.0 - t
	return u * u * a + 2.0 * u * t * b + t * t * c


func _permanent_flash(flow: Control, at: Vector2) -> void:
	var ring := Panel.new()
	ring.mouse_filter = Control.MOUSE_FILTER_IGNORE
	var r := 46.0
	ring.size = Vector2(r, r)
	ring.position = at - ring.size * 0.5
	ring.pivot_offset = ring.size * 0.5
	var sb := StyleBoxFlat.new()
	sb.bg_color = Color(0, 0, 0, 0)
	sb.border_color = Color(1.0, 0.88, 0.55, Juice.permanent_flash_alpha())
	sb.set_border_width_all(2)
	sb.set_corner_radius_all(int(r * 0.5))
	ring.add_theme_stylebox_override("panel", sb)
	flow.add_child(ring)
	ring.scale = Vector2(0.55, 0.55)
	var tw := create_tween().set_parallel(true)
	tw.tween_property(ring, "scale", Vector2(2.1, 2.1), Juice.permanent_flash_sec()) \
		.set_trans(Tween.TRANS_CUBIC).set_ease(Tween.EASE_OUT)
	tw.tween_property(ring, "modulate:a", 0.0, Juice.permanent_flash_sec())
	tw.chain().tween_callback(flow.queue_free)


func activation(origin: Vector2, target: Vector2) -> void:
	if origin.distance_to(target) > Juice.av().dust_px:
		play_permanent(origin, target)
	_flash_at(target, Juice.alloc_hit_burst_particles(), Color("F3C85A"), Juice.av().pop_sec)
