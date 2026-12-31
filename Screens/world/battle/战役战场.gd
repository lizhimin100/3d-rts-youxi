extends Node3D
## 职责：**战役垂直切片的会话协调器**（2026-11-28 第 1 棒重构）——
##       持有 Model 会话 / HUD / 手牌 / 转场，按阶段实例化**两张独立 3D 场景**：
##         · 规划期 → `规划棋盘场景.tscn`（草地 + 纯 5×4 沙盘 + 建筑 + 微缩方阵）
##         · 战斗期 → `中立战斗场景.tscn`（紧凑灰褐沙石演武台 + 单兵层 + 战斗镜头）
##       规划 ↔ 战斗之间用 `场景转场.tscn` 的黑金幕布遮住换场景的那一帧。
## 属于：Screens/world/battle（表现层根节点）
##
## 纪律：
##   · 玩法规则全部在 Model（C#）：这里只传世界米、调 BattleStep、读快照；
##   · 场景切换只有一个入口（`_swap_to_battle` / `_swap_to_planning`），
##     由转场在最不透明时回调 —— 画面不跳帧，输入也不会穿透；
##   · 棋盘外侧不再有 3D 基地实体：玩家本体血量只看顶左 HUD；
##   · 相机三阶段规则在各自的场景脚本里（规划 `战役镜头.gd` / 战斗 `战斗镜头.gd`）。

const JsonFile := preload("res://Engine/util/json_file.gd")
## 表现调参（顿帧 / 连珠 / 光团手感）：只读观感，不碰规则
const Juice := preload("res://Screens/world/art/juice_config.gd")
const TooltipData := preload("res://Screens/hud/TooltipData.gd")
## BATON_A：真随机种子的唯一来源（交互局取熵；test_mode 走确定值）
const SeedSource := preload("res://Screens/run/seed_source.gd")
## Baton G-2：舞台变体路由（normal / elite / boss → hills_* 变体 id）。
const StageVariantLib := preload("res://Screens/world/stage/StageVariantLibrary.gd")

const PLANNING_SCENE := "res://Screens/world/battle/" + "\u89c4\u5212\u68cb\u76d8\u573a\u666f.tscn"
const BATTLE_SCENE := "res://Screens/world/battle/" + "\u4e2d\u7acb\u6218\u6597\u573a\u666f.tscn"
const BLOOD_PATH := "res://Screens/world/units/" + "\u5355\u4f4d\u8840\u6761.gd"
const HUD_SCENE := "res://Screens/hud/" + "\u6218\u5f79HUD.tscn"
const TILE_ICON_SCENE := "res://Screens/world/battle/TileStrategyGrid.tscn"
const ACTIVE_HOTSPOT_SCENE := "res://Screens/world/battle/ActiveStrategyHotspot.tscn"
const COUNTDOWN_SCENE := "res://Screens/hud/" + "\u6218\u6597\u5012\u8ba1\u65f6.tscn"
const TRANSITION_SCENE := "res://Screens/hud/" + "\u573a\u666f\u8f6c\u573a.tscn"
## 第 5 棒：敌人本体栏 / 意图浮窗 / 结算分伤面板 / 光点动效层。
## 第 6 棒起敌人本体栏**不再是独立全屏层**（它内嵌在 `战役HUD.tscn` 顶栏 Z4 里），
## 这里只保留另外三个需要独立 CanvasLayer 层级的场景。
const ALLOC_PANEL_SCENE := "res://Screens/hud/" + "\u7ed3\u7b97\u5206\u4f24\u9762\u677f.tscn"
const ORB_LAYER_SCENE := "res://Screens/hud/" + "\u5149\u70b9\u52a8\u6548\u5c42.tscn"
## BATON_I-1：结算瞄准虚线层（士兵 → 敌人头像，只画不挡输入）。
const AIM_LINE_SCENE := "res://Screens/hud/" + "\u7784\u51c6\u865a\u7ebf\u5c42.tscn"
## BATON_I-1：待命标记锚在身体中心偏上（米）—— 从胸口起画圈/拉线，不贴地。
const MARK_ANCHOR_Y := 1.05

const UNITS_JSON := "res://Content/data/units.json"
const COMBAT_JSON := "res://Content/data/combat.json"
const PLANNING_JSON := "res://Content/data/planning.json"
const LEVELS_JSON := "res://Content/data/levels.json"
const SHELLS_JSON := "res://Content/data/map_shells.json"
const LAYOUTS_JSON := "res://Content/data/player_layouts.json"
const ENCOUNTERS_JSON := "res://Content/data/enemy_encounters.json"
const BATTLE_JSON := "res://Content/data/battle.json"
const STATUS_JSON := "res://Content/data/status_effects.json"
const TALENTS_JSON := "res://Content/data/talents.json"
const ENEMIES_JSON := "res://Content/data/enemies.json"
## BATON_E：付费科技表（长局研究 → 战役加成 / 单位科技解锁技能）
const TECHS_JSON := "res://Content/data/techs.json"

const DEFAULT_LEVEL := "level_asm_even_four__gnoll_press"

## 截图/调试可指定关卡（BATON_12）：`set_requested_level()` 在 _ready 之前由 shot_runner 注入。
var _requested_level := ""
## BATON_13 长局上下文（由 RunRoot 在 add_child 之前注入；单场调试时全部保持关闭）。
var _run_active := false
var _run_hp := 80
var _run_hp_max := 80
var _run_gold := 0
var _run_layer := 1
var _run_layers := 9
var _run_deck_rows: Array = []
## BATON_E：本局已研究的付费科技（随 run 上下文传入；每场开战前灌进战役）。
var _run_techs: Array = []
## 2026-12-12 Baton G-2：本场节点类型（battle / elite / boss）—— 舞台变体自动路由用。
var _run_node_type := ""
## CAMP_REFORGE_02：长局 handle（绑定本局远征蓝图用；单场调试入口为 0）。
var _run_handle := 0
## 制作人预览覆盖：`debug_force_stage_variant("hills_ruins")` 一键切看 4 套变体。
var _debug_variant := ""
## 本场实际使用的舞台变体 id（截图/自检读这个属性，不读源码）。
var stage_probe := ""
var _techs_doc: Dictionary = {}
var _run_host: Node = null
var _run_reported := false
const PLAYER_COLOR := Color(0.30, 0.62, 1.00)
const ENEMY_COLOR := Color(1.00, 0.32, 0.26)
const TILE_PICK_SLACK := 0.35
## 格子详情悬停去抖（秒）：指针在一格上停够这么久才弹浮窗（2026-11-28 第 6 棒）
var _hover_delay := float(Juice.config().nested_tooltip.hover_sec)

## 单场时长（秒）。--phase-seconds=N 可以缩短（截图/自检用，正式局必须 60）。
const ROUND_SECONDS := 60.0

## BATON_1 §2.3：战斗倍速**只许是这三个离散档位**，切换只能是"下一档"，
## 绝不做 `speed *= 2` 这种叠乘（连点几下会叠到 32 倍，一帧就把整场跑完）。
const TIME_SCALES: Array[float] = [1.0, 2.0, 3.0]

## 单帧喂给 C# 内核的最大真实 delta（秒）：与 Model 的 MaxStepDelta 同一口径。
## 卡顿帧（掉帧到 2fps）也只会推进 0.05 秒模型时间，绝不会"一跳一大段"。
const MAX_STEP_DELTA := 0.05

# --- 对外可断言的状态（screens.json / 自检直接读这些属性）---
var phase_name := "planning"
var round_kind := ""
var status_text := ""
var last_order := ""
var selected_count := 0
var time_scale := 1.0
var board_cols := 0
var board_rows := 0
var board_tiles := 0
var built_count := 0
var armed_card := ""
var model_instances := 0
## 1 = 场上真的有 GLB 实例（0 = 退回占位/没模型）
var real_models := 0
var phase_left := 0.0
var round_index := 0
var live_units := 0
var army_units := 0
var player_hp := 0.0
var enemy_hp := 0.0
var space_probe := ""
var terrain_probe := ""
## ENV_ART_REFORGE_01：运行时性能遥测探针（FPS / Draw Calls / 图元 / VRAM / 草丛与摆件计数）
var env_perf_probe := ""
var board_probe := ""
var anim_report := ""
var visual_probe := ""
var planning_probe := ""
## BATON_B：星徽探针（规划期读建筑层，战斗期读单位层）。
var star_badge_probe := "badge2=0 badge3=0"
## 头顶接口探针：`talent_chips=0 combat_badges=0`（空态必须全 0）
var status_chips := 0
var talent_chips := 0
var combat_badges := 0
var unit_iface_probe := ""
## 当前 3D 场景：planning / battle；转场是否在播
var scene_probe := ""
var transition_probe := ""
## 规划期点选格子的只读详情探针：`tile=8 col=0 row=1 empty=0 star=1 units=4`
var tile_probe := ""
## 敌人本体栏探针：`n=3 hp=29 block=0 intents=attack,defend,buff alloc=off(0/0)`
var enemy_probe := ""
## 右侧敌人舞台砸落探针：`drop=1 crack=1 bubble=1 single=1`（截图/自检读它）
var enemy_drop_probe := ""
## BATON_9：本体状态图标读数（pstat=玩家本体图标数 / estat=敌人本体图标数），截图与自检共用。
var sts_probe := "pstat=0 estat=0"
## BATON_D：地面状态环读数（`units=3 inner=anger,frenzy outer=weak`）。
var ring_probe := "units=0"
## 分伤面板探针：`on pool=9 remain=4 drag=0`
var alloc_probe := ""
## 分伤阶段累计确认次数（截图/自检断言"真点了一次确认"）
var alloc_confirms := 0
## 场上防御塔实体数（`is_tower`；玩家+敌人合计）：截图/自检断言"塔真的立起来了"
var tower_units := 0
## 玩家侧 / 敌方侧塔数
var tower_units_player := 0
var tower_units_enemy := 0

var _mdl: RefCounted = null
var _handle := 0
var _seed := 20261122

var _units_doc: Dictionary = {}
var _unit_defs: Dictionary = {}
## 兵种 id → 显示名（敌人意图浮窗里的"豺狼人战士 ×6"用它）
var _unit_names: Dictionary = {}
var _combat: Dictionary = {}
var _planning: Dictionary = {}
var _levels: Dictionary = {}
var _shells: Dictionary = {}
var _layouts: Dictionary = {}
var _encounters: Dictionary = {}
var _tuning: Dictionary = {}
var _status_doc: Dictionary = {}
var _status_meta: Dictionary = {}
var _talent_doc: Dictionary = {}
var _talent_meta: Dictionary = {}
var _enemies_doc: Dictionary = {}
## 文案模板的 {变量} 上下文：kind -> id -> {变量名: 当前值}（与编辑器预览同一份实现）
var _text_vars: Dictionary = {}
var _level: Dictionary = {}
var _shell: Dictionary = {}
var _layout: Dictionary = {}
var _encounter: Dictionary = {}
var _board_theme: Dictionary = {}
var _look: Dictionary = {}
var _tile_spec: Dictionary = {}
var _building_defs: Dictionary = {}
var _card_meta: Dictionary = {}

var _arena: Dictionary = {}
var _state: Dictionary = {}
var _view: Dictionary = {}
var _selected: Array = []
var _selected_tile := 0
var _hud_tick := 0.0
var _round_seconds := ROUND_SECONDS
var _switching := false
## 正在"收牌"（点了结束规划 → 等 HUD 把手牌全部飞进弃牌堆 → 回执才换场）
var _closing := false
## 收牌兜底秒表（HUD 万一没回执也不能把玩家永远卡在规划画面）
var _close_watchdog := 0.0

var _planning_scene: Node3D = null
var _battle_scene: Node3D = null
var _active_scene := ""

var _hud: Control = null
## BATON_7：连环可移入悬浮说明引擎（HUD 里唯一实例；这里只做数据拼装与冲突避让）
var _tooltip: Control = null
## 连环说明探针（截图/自检读）：open=1 mode=chain src=tile ...
var tooltip_probe := ""
## BATON_11：战斗期单体聚焦卡的真实字段（人口数据链验收用）
var focus_card_probe := ""
## 当前打开了连环说明的棋盘格（0 = 没有）
var _chain_tile := 0
## 战斗期单体聚焦的 unit id（-1 = 没有）
var _focus_origin := Vector2.ZERO
var _focus_candidate := -1
var _focus_elapsed := 0.0
var _focus_unit := -1
## 说明引擎的数据上下文：unit_defs / star_tiers / status_meta
var _chain_ctx: Dictionary = {}
var _blood: Control = null
var _countdown: Control = null
var _transition: Control = null
## 第 5 棒：敌人本体栏 / 分伤面板 / 光点层（同一个 CanvasLayer，层级靠 z_index）
var _enemy_bar: Control = null
var _alloc_panel: Control = null
var _orb_layer: Control = null
## BATON_I-1：瞄准虚线层（士兵 → 敌人头像；只画，不接输入）
var _aim_layer: Control = null
## 瞄准虚线读数（截图/自检读 `lines=N`）
var aim_line_probe := ""
## 确认结算后光点还在飞：这期间面板收起、别再刷新池子
var _alloc_striking := false
## 只允许进一次分伤态（防止 _finish_round 被多调一次多扣一次血）
var _alloc_entered := false
## 收场那一刻幸存单兵的屏幕坐标（结算会清场，光点必须用清场前的位置升起）
var _pending_orb_points: Array = []
## 确认分伤后的新快照：等光点撞完再换上去（否则血条比光点先掉）
var _pending_state: Dictionary = {}
## 框选矩形正在拉（松开时要区分"框选"与"单击空白取消"）
var _alloc_boxing := false
## 每名敌人还差几颗光团落地 + 这一轮的真实战果（逐颗扣血/裂开的数据源）
var _hit_rows: Dictionary = {}
## 顿帧令牌：多次顿帧重叠时只有最后一次负责恢复

## 「所有光团都分完 → 自动轰击」是否已由玩家操作触发（调试钩子/自动 AI 不触发）
var _alloc_auto_armed := false
## 光团层运行时读数（截图/自检读它：orbs / assigned / sel / box / striking）
var alloc_orb_probe := ""
## BATON_11：结算过渡读数 —— `phase=morph orbs=N` → `phase=allocation ...`
var orb_morph_probe := ""
## BATON_11：敌方反击读数 —— `state=charge/raid/done hits=n/total hp=x->y`
var loss_raid_probe := ""
## BATON_11：单兵层结算读数（morphing / held / towers / deaths_since）
var settle_morph_probe := ""
## BATON_11：头像连击归位读数（截图/自检读）
var avatar_return_probe := ""
## 化身光团过渡是否正在播
var _settling_morph := false
## 截图钩子：化光过渡停在中间帧（等 debug_release_morph 才进分伤）
var _debug_morph_hold := false
# ---------------------------------------------------------------------------
# BATON_2 / BATON_F_FIX2：战后**多段式分波结算**状态机
#   ""（不在结算）→ victory_hold（原地站稳聚光）→ target_select（WAVE_SELECT：本波双模选敌）
#   → ascend（WAVE_ASCEND_AND_TRANSFORM：**仅本波已分配**的士兵升空化光）
#   → volley（WAVE_VOLLEY_IMPACT：连珠撞击，0 血敌人碎裂定格 + 淡出，占位不塌）
#   → wave_check（WAVE_CHECK_CONTINUE：全灭 / 无待命士兵 → complete；否则回 target_select）
#   → complete（收尾）
#   `phase_name` 仍保持 "allocation"（敌人分配器/确认条靠它显示），细分态只认 settle_stage。
# ---------------------------------------------------------------------------
var settle_stage := ""
## 当前波次序号（1 起；每回到 WAVE_SELECT 就 +1，纯探针/UI 读数）。
var wave_index := 0
## 幸存士兵清单：[{uid, count(pop_weight), star}]（只有非塔、活着、pop_weight>0）。
var _settle_units: Array = []
## 分配映射表：unit_id → 敌人下标。**双模（框选士兵 / 头像下 +/-）读写的唯一一份**。
var _unit_target: Dictionary = {}
## 结算演出的那一方（0 我方胜利 / 1 敌方胜利）。
var _settle_side := 0
## 升空后的精确屏幕投影点：uid → Vector2（化光时用）。
var _ascend_origin: Dictionary = {}
## 敌方反击是否正在播
var _loss_active := false
var _loss_hits := 0
var _loss_total := 0
var _loss_hp_from := 0.0
var _loss_hp_to := 0.0
## BATON_14：本场结算是否真的播过头像裂开（决定收尾前要不要等遗言停留）。
var _enemy_shattered_this_round := false
var _player_shattered_this_round := false
## 敌人裂开 / 遗言气泡运行时读数（截图/自检读）。
var enemy_shatter_probe := ""

## 战前布阵倒计时的读数（截图/自检直接断言这两个）
var battle_phase := ""
var countdown_step := 0
## 2026-12-13 BATON_H1：战前 4 段镜头巡礼读数（截图/自检读）。
var intro_probe := "stage=0 active=0 speed=1.0"
## 本场是否已经因为巡礼段 1 播过星闪（防重复起闪）。
var _intro_star_flashed := false

var _drag_from := Vector2.ZERO
var _dragging := false
var _hover_tile := 0
var _fatal_layer: CanvasLayer = null

# --- CAMP_REFORGE_04：建筑拖动（规划期直接拖 3D 建筑做 移动/交换/同名合并）---
## 按下时命中的建筑实例与格子（0 = 没按下建筑）；松手前一直是"待定拖动"。
var _bld_drag_from := 0
var _bld_drag_id := 0
## 最近一次预览给出的目标实例身份（正式执行回传它防过期；0 = 空格）。
var _bld_target_id := 0
## 超过拖动阈值才算拖动（否则按"点击看格子详情"处理）。
var _bld_drag_active := false
## 最近一次只读预览（界面提示与 HUD 文字都读它）。
var _bld_preview: Dictionary = {}
## 右键取消后，紧接着的左键松手必须被吞掉 —— 同一次松手不得再触发选格/出牌。
var _bld_swallow_release := false
## 探针：`from=3 to=9 op=move valid=1` / `ready=3 spent=1 extra=0`
var building_aim_probe := "from=0 to=0 op=none valid=0"
var action_probe := "ready=0 spent=0 extra=0"

## 最近一次只读棋盘行（CampaignBoard 快照，探针用：格子 / 建筑 / 星级 / 行动）。
var _board_rows: Array = []
var board_cells_probe := ""
## CAMP_REFORGE_05A 拖牌生产预览探针：`base:alliance_footman×4★1|external_farm:...`（none = 没有预览）。
var production_probe := "none"
## BATON_05B：卡牌次要关键词小卡读数（Hover 截图 / 自检断言 open/clip/overlap）。
var keyword_tooltip_probe := "open=0"
## CAMP_REFORGE_05B 支援关系探针：`tile=3 out=2:grain_supply in=none`（悬停/选中/建筑拖动预览读它）。
var support_probe := "tile=0 out=none in=none"

# --- BATON_09A D5：统一建筑选中态 + 4×2 地块策略图标墙 + 主动策略准星热点 ---
var _sel_bld_from := 0
var _sel_bld_id := 0
var _sel_targets: Dictionary = {}
var _tile_grids: Dictionary = {}
var _hotspots: Dictionary = {}
var _icon_overlay: Control = null
var _icon_tex_cache: Dictionary = {}
var _icon_focus_tile := 0
var selection_probe := "sel=0 id=0 act=0 move=0 swap=0 merge=0 warn=0 active=0 overlap=0 hot=0 modal=0"
var tile_icon_probe := "grids=0 shown=0"
var tile_icon_detail := ""
var hand_ids_probe := ""
var tile_bound_probe := ""
var tile_views_probe := ""
var last_tooltip_probe := ""
# --- 格子详情：悬停（去抖 0.12s）+ 点击锁定（2026-11-28 第 6 棒）---
## 指针当前压着的格子（0 = 没压着）
var _hover_tile_id := 0
## 指针在这一格上已经停了多久（秒）
var _hover_timer := 0.0
## 浮窗当前显示的格子（0 = 没开）
var _inspector_tile := 0
## 是否是"点出来的"（true = 锁定，指针移开也不收；空白/Esc/拿牌才收）
var _inspector_locked := false
## 指针当前位置（屏幕像素）。**只从真实输入事件更新** ——
## `get_viewport().get_mouse_position()` 在无头/注入输入的测试里永远是 (0,0)，
## 靠它做悬停判定会导致"自检永远悬停不到格子"。所以这里自己记一份。
var _mouse_pos := Vector2.ZERO
## 探针：hover=1 lock=1 tile=8（截图/自检读它，证明浮窗真的跟着悬停走）
var tile_hover_probe := ""

# --- 手牌 / 动画运行时可断言读数 ---
var hand_count := 0
## CAMP_REFORGE_06A 手牌构成探针：`hand=5 ai=3 def=1 cry=1 build=0 src=5`（screens.json / 自检读它）
var hand_comp_probe := ""
## CAMP_REFORGE_06A 正式手牌规则探针：`open=5 round=3 max=10 keep=1 manual=0`
var deck_rule_probe := ""
## CAMP_REFORGE_06A 牌堆读数探针：`draw=0 disc=1 exh=1 reshuffle=0`
var pile_probe := ""
## 规划期已立起来的塔座数（defense 卡产出；screens.json 的断言读它）
var planned_towers := 0
var draw_count := 0
## BATON_E：本局累计**平局轮数**（60 秒僵持，0 光点 / 0 本体血）；截图/自检读它。
var draw_rounds := 0
## BATON_E：最近一次控制预览的读数（截图/自检断言用）
var cc_probe := ""
var discard_count := 0
var hand_probe := ""
var aim_probe := ""
## 建造牌双色高亮探针（`aim=1 empty=18 stack=1 hover=8 neighbor=2 add=1+0`），截图/自检读它。
var build_aim_probe := ""
## 规划期迷你防御塔探针（BATON_4）：`towers=N tiles=K badges=B spawned=S`
var mini_tower_probe := ""
## 第一座迷你塔的世界坐标/缩放（截图断言"真的站在格子里"）
var mini_tower_first := ""
## 出牌被拒飘字探针（ActionToast）：`visible=1 hold=... text=...`
var toast_probe := ""
## 塔实际渲染倍率探针（BATON_4）：`scale=0.270 base=0.270 model_scale=0.180`
var tower_scale_probe := ""
var tracer_probe := ""
var tracer_min_y := 999.0
var tracer_peak_y := -999.0
var merge_fx_serial := 0
var _merge_fx_tile := 0
## BATON_B：战斗开场整军齐闪的探针（`n=4`）。
var star_flash_probe := ""
## KNIGHT_01：按兵种 id 读场上真值（截图/自检断言"这名兵真的在场且有模型"）。
## 口径：截图配方的 calls 先调 set_probe_unit("alliance_knight")，再读 unit_probe。
var probe_unit_id := ""
var unit_probe := ""

# CAMP_REFORGE_07：真实运行时防御/阵型探针（只读 Model 快照，不在表现层算规则）
var reforge07_probe := "phase=none"
var reforge07_contact_probe := "contact=none"
var reforge07_tower_probe := "towers=none"
# 同一份权威探针的数值别名（仅供截图/自检 expect_state 用 ">=N" 精确断言，不另算公式）
var reforge07_first_contact_sec := -1.0
var reforge07_first_tower_hit_sec := -1.0
var reforge07_first_tower_fire_sec := -1.0
var reforge07_first_tower_death_sec := -1.0
var reforge07_tower_damage_taken := 0.0
var reforge07_tower_damage_dealt := 0.0
var reforge07_player_towers := 0
var reforge07_enemy_towers := 0
var reforge07_alive_player_towers := 0
var reforge07_alive_enemy_towers := 0
var reforge07_player_units := 0
var reforge07_enemy_units := 0
var reforge07_dead_enemy_towers := 0
var reforge07_battle_time := 0.0
# 加固断言用：真实坐标前置 / 拆塔 / 战果分配（全部来自 Model 快照与 Model 状态）
var reforge07_front_probe := "front=none"
var reforge07_player_front_ok := 0
var reforge07_enemy_front_ok := 0
var reforge07_player_front_gap := 0.0
var reforge07_enemy_front_gap := 0.0
var reforge07_formation_front_probe := "formation=none"
var reforge07_formation_player_front_ok := 0
var reforge07_formation_enemy_front_ok := 0
var reforge07_formation_player_gap := 0.0
var reforge07_formation_enemy_gap := 0.0
var reforge07_enemy_front_seen_ok := 0
var reforge07_enemy_front_seen_guard := 0
var reforge07_enemy_front_seen_gap := 0.0
var _reforge07_formation_captured := false
var reforge07_dead_towers_total := 0
var reforge07_dead_player_towers := 0
var reforge07_post_death_retarget := 0
var reforge07_post_death_advance := 0
var reforge07_post_death_ok := 0
var reforge07_tower_event_probe := "tower_events=none"
var reforge07_alloc_probe := "alloc=none"
var reforge07_alloc_pool := 0
var reforge07_alloc_live_pop := 0
var reforge07_alloc_self_consistent := 0
var reforge07_confirm_probe := "confirm=none"
var reforge07_confirm_applied := 0
var reforge07_confirm_hp_before := 0
var reforge07_confirm_hp_after := 0
var reforge07_confirm_hp_delta := 0
var reforge07_confirm_block_before := 0
var reforge07_confirm_block_after := 0
var reforge07_confirm_hp_eq := 0
var reforge07_battle_outcome := ""
var reforge07_battle_finished := 0
var reforge07_repeat_probe := "repeat=none"
var reforge07_repeat_ok := 0
var reforge07_repeat_same := 0
var reforge07_death_stamp_on := 0
var _reforge07_first_contact_t := -1.0
var _reforge07_first_hit_target := ""
var _reforge07_first_tower_hit_t := -1.0
var _reforge07_first_tower_fire_t := -1.0
var _reforge07_first_tower_death_t := -1.0
var _reforge07_first_hit_source := ""
var _reforge07_tower_damage_taken := 0.0
var _reforge07_tower_damage_dealt := 0.0
var _reforge07_tower_dead_ids: Array = []
var _reforge07_prev_tower_hp: Dictionary = {}
var _reforge07_prev_tower_damage: Dictionary = {}
var _reforge07_seen_towers: Dictionary = {}
var _reforge07_dead_info: Dictionary = {}
var _reforge07_tower_hit_by: Dictionary = {}
var _reforge07_unit_side: Dictionary = {}
var _reforge07_unit_last_x: Dictionary = {}
var _reforge07_pending_sources: Dictionary = {}
var _reforge07_post_retarget_ids: Dictionary = {}
var _reforge07_post_advance_ids: Dictionary = {}
var _reforge07_damage_taken_acc := 0.0
var _reforge07_result_captured := false


func _ready() -> void:
	set_process(true)
	_round_seconds = _read_phase_seconds()
	# BATON_A：单场调试入口（--squad / --battle / 直接跑场景）也必须是真随机；
	# 长局战斗的种子已经在 set_run_context 里定死，这里不覆盖。
	if not App.test_mode and not _run_active:
		_seed = SeedSource.entropy()
	print("[battle] phase_seconds=%.1f seed=%d user_args=%s" % [
		_round_seconds, _seed, str(OS.get_cmdline_user_args())])
	if not _load_data():
		return
	_build_hud()
	_enter_planning_scene()
	_refresh(true)
	_maybe_play_enemy_drop()


## 2026-12-05 BATON_5：**只在整场战斗第 1 回合**播一次敌人砸落；后续回合只刷新气泡。
## 舞台自己记 `_dropped`，重复调用是安全的空操作。
func _maybe_play_enemy_drop() -> void:
	if _enemy_bar == null or not is_instance_valid(_enemy_bar):
		return
	if phase_name != "planning" or round_index != 0:
		return
	if _enemy_bar.has_method("play_drop"):
		_enemy_bar.call("play_drop")


## --phase-seconds=N（只在 test/shot 模式下有意义；正式局恒为 60）
func _read_phase_seconds() -> float:
	for a in OS.get_cmdline_user_args():
		if a.begins_with("--phase-seconds="):
			var v := float(a.substr("--phase-seconds=".length()))
			if v > 1.0 and v <= 600.0:
				return v
	return ROUND_SECONDS


# ===========================================================================
# 数据 / 会话
# ===========================================================================
func _load_data() -> bool:
	var bridge_sc := load("res://Game/adapters/bridge.gd")
	if bridge_sc == null:
		_fatal("bridge script missing")
		return false
	_mdl = bridge_sc.call("get_bridge") as RefCounted
	if _mdl == null:
		_fatal("ModelBridge unavailable (C# not built?)")
		return false

	_units_doc = JsonFile.read_dict(UNITS_JSON, {})
	_combat = JsonFile.read_dict(COMBAT_JSON, {})
	_planning = JsonFile.read_dict(PLANNING_JSON, {})
	_levels = JsonFile.read_dict(LEVELS_JSON, {})
	_shells = JsonFile.read_dict(SHELLS_JSON, {})
	_layouts = JsonFile.read_dict(LAYOUTS_JSON, {})
	_encounters = JsonFile.read_dict(ENCOUNTERS_JSON, {})
	_tuning = JsonFile.read_dict(BATTLE_JSON, {})
	_status_doc = JsonFile.read_dict(STATUS_JSON, {})
	_status_meta = _build_status_meta(_status_doc)
	_talent_doc = JsonFile.read_dict(TALENTS_JSON, {})
	_talent_meta = _build_talent_meta(_talent_doc)
	_enemies_doc = JsonFile.read_dict(ENEMIES_JSON, {})
	_techs_doc = JsonFile.read_dict(TECHS_JSON, {})
	for u in _units_doc.get("units", []):
		var row: Dictionary = u
		_unit_defs[String(row.get("id", ""))] = row
		_unit_names[String(row.get("id", ""))] = String(row.get("display_name", row.get("id", "")))
	for b in _planning.get("buildings", []):
		var row2: Dictionary = b
		_building_defs[String(row2.get("id", ""))] = row2
	for c in _planning.get("cards", []):
		var card: Dictionary = c
		_card_meta[String(card.get("id", ""))] = card
	_build_text_vars()
	_chain_ctx = {
		"unit_defs": _unit_defs,
		"star_tiers": _star_tier_map(),
		"status_meta": _status_meta,
	}

	if _units_doc.is_empty() or _combat.is_empty() or _planning.is_empty() or _levels.is_empty():
		_fatal("Content/data tables missing")
		return false

	_level = _pick_level()
	if _level.is_empty():
		_fatal("no level with assembly")
		return false
	var asm: Dictionary = _level.get("assembly", {})
	_shell = _find_row(_shells, "shells", String(asm.get("shell", "")))
	var layout := _find_row(_layouts, "layouts", String(asm.get("player_layout", "")))
	var encounter := _find_row(_encounters, "encounters", String(asm.get("enemy_encounter", "")))
	if _shell.is_empty() or layout.is_empty() or encounter.is_empty():
		_fatal("assembly cards missing")
		return false
	_encounter = encounter
	_board_theme = (_shell.get("board", {}) as Dictionary).get("theme", {})
	_look = _shell.get("look", {})
	_tile_spec = RtsTileSpec.spec_from(_planning)
	_layout = layout
	return _new_session()


func _new_session() -> bool:
	_board_rows = []
	var res: Dictionary = _mdl.call("CampaignNew",
		_units_doc, _combat, _planning, _level, _shell, _layout, _encounter, _tuning,
		_status_doc, _seed, true, _talent_doc, _enemies_doc)
	if not bool(res.get("ok", false)):
		var errs: Array = res.get("errors", [])
		var text := "session failed"
		if not errs.is_empty():
			text += ": " + String(errs[0])
		_fatal(text)
		return false
	_handle = int(res.get("handle", 0))
	_arena = res.get("arena", {})
	if _run_active and _handle > 0:
		var loadout: Dictionary = _mdl.call("CampaignApplyRunLoadout", _handle,
			_run_deck_rows, _run_hp, _run_hp_max)
		if not bool(loadout.get("ok", false)):
			_fatal("run loadout failed")
			return false
	# BATON_E：科技必须在 BeginPlanning 之前绑定 —— 首轮部队在规划结束才落地，
	# 但「单位科技解锁技能」与四维加成都要在出兵那一刻已经生效。
	if _run_active:
		_mdl.call("CampaignBindTechs", _handle, _techs_doc, _run_techs)
	_mdl.call("CampaignBeginPlanning", _handle)
	_state = _mdl.call("CampaignInfo", _handle)
	_view = _mdl.call("BattleSnapshot", _handle)
	phase_name = "planning"
	round_kind = ""
	round_index = 0
	phase_left = _round_seconds
	_closing = false
	_close_watchdog = 0.0
	_selected.clear()
	_selected_tile = 0
	last_order = ""
	armed_card = ""
	_alloc_entered = false
	_alloc_striking = false
	alloc_confirms = 0
	_settling_morph = false
	_loss_active = false
	_loss_hits = 0
	_loss_total = 0
	orb_morph_probe = ""
	loss_raid_probe = ""
	settle_morph_probe = ""
	_debug_morph_hold = false
	if _orb_layer != null and is_instance_valid(_orb_layer):
		_orb_layer.call("clear")
	return true


func set_requested_level(level_id: String) -> void:
	_requested_level = level_id


## BATON_13：长局开局上下文 —— 必须在 add_child（_ready）之前调用。
## 只带「关卡 + 持久牌组副本 + 本体血量/上限 + 展示用金币/层数」；战后由 host 结算。
## `battle_seed` = 本场专属种子（由 RunRoot 按 run 种子 ⊕ 节点 ⊕ 场次派生）；
## <= 0 时交互局取真熵、test_mode 退回固定种子 —— 绝不"每场都洗同一副牌"。
## 2026-12-12 Baton G-2：`node_type`（battle / elite / boss）= 舞台变体自动路由的唯一依据。
func set_run_context(level_id: String, hp: int, hp_max: int, deck_rows: Array, gold: int,
		layer: int, layers: int, host: Node, battle_seed: int = 0, techs: Array = [],
		node_type: String = "", run_handle: int = 0) -> void:
	_requested_level = level_id
	_run_active = true
	_run_node_type = node_type
	_run_handle = run_handle
	_run_techs = techs.duplicate(true)
	_run_hp = hp
	_run_hp_max = maxi(hp_max, 1)
	_run_deck_rows = deck_rows.duplicate(true)
	_run_gold = gold
	_run_layer = layer
	_run_layers = maxi(layers, 1)
	_run_host = host
	_run_reported = false
	if battle_seed > 0:
		_seed = battle_seed
	elif not App.test_mode:
		_seed = SeedSource.entropy()


func is_run_battle() -> bool:
	return _run_active


## BATON_15：长局顶栏卷轴要用同一个战斗会话 handle 结算规划期效果。
func campaign_handle() -> int:
	return _handle


## BATON_H2：把战斗 HUD 顶栏的「地图」图标接到 RunRoot 的只读大地图浮层。
func bind_run_map(cb: Callable) -> void:
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("bind_map_requested"):
		_hud.call("bind_map_requested", cb)


## BATON_15B：战斗规划期顶栏金币旁的 3 个卷轴槽宿主 —— RunRoot 把**唯一**那组卷轴栏
## 临时挂到这里（同一份节点，不复制第二组），退出战斗再挂回长局顶栏。
func scroll_host() -> Control:
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("scroll_slot_host"):
		return _hud.call("scroll_slot_host") as Control
	return null


## HUD 的「查看完整牌组」按钮读这一份（RunState 快照里的持久牌组行）。
func run_deck_cards() -> Array:
	return _run_deck_rows


func _pick_level() -> Dictionary:
	var want := DEFAULT_LEVEL if _requested_level.is_empty() else _requested_level
	# 单场调试入口：`--level=<id>` 直接指定遭遇战（--battle / --squad 走这条）。
	if _requested_level.is_empty() and App.has_arg_prefix("--level="):
		var arg_level := App.arg("--level", "")
		if not arg_level.is_empty():
			want = arg_level
	var found := _find_row(_levels, "levels", want)
	if not found.is_empty() and not (found.get("assembly", {}) as Dictionary).is_empty():
		return found
	for row in _levels.get("levels", []):
		var lv: Dictionary = row
		if not (lv.get("assembly", {}) as Dictionary).is_empty():
			return lv
	return {}


func _find_row(doc: Dictionary, key: String, id: String) -> Dictionary:
	for row in doc.get(key, []):
		var d: Dictionary = row
		if String(d.get("id", "")) == id:
			return d
	return {}


# ===========================================================================
# HUD / 两层 3D 场景
# ===========================================================================
func _build_hud() -> void:
	var canvas := CanvasLayer.new()
	canvas.name = "HUDLayer"
	canvas.layer = 1
	add_child(canvas)
	_blood = Control.new()
	_blood.name = "UnitBlood"
	_blood.set_script(load(BLOOD_PATH) as Script)
	canvas.add_child(_blood)
	_icon_overlay = Control.new()
	_icon_overlay.name = "TileIconOverlay"
	_icon_overlay.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_icon_overlay.set_anchors_preset(Control.PRESET_FULL_RECT)
	canvas.add_child(_icon_overlay)
	var hud_packed := load(HUD_SCENE) as PackedScene
	if hud_packed == null:
		_fatal("HUD scene missing: " + HUD_SCENE)
		return
	_hud = hud_packed.instantiate() as Control
	_hud.name = "BattleHUD"
	canvas.add_child(_hud)
	if _hud.has_method("tooltip_manager"):
		_tooltip = _hud.call("tooltip_manager") as Control
	var cd_packed := load(COUNTDOWN_SCENE) as PackedScene
	if cd_packed != null:
		_countdown = cd_packed.instantiate() as Control
		_countdown.name = "BattleCountdown"
		canvas.add_child(_countdown)
	# 敌人本体栏：**已经嵌在统一顶栏的 Z4 槽位里**（2026-11-28 第 6 棒），
	# 所以不再单独实例化一个全屏层 —— 从 HUD 拿同一份引用即可。
	if _hud.has_method("enemy_bar"):
		_enemy_bar = _hud.call("enemy_bar") as Control
	if _enemy_bar != null:
		_enemy_bar.connect("allocate_requested", _on_alloc_step)
		_enemy_bar.connect("fill_requested", _on_alloc_fill)
		_enemy_bar.connect("confirm_requested", _confirm_allocation)
		_enemy_bar.connect("avatar_clicked", _on_enemy_avatar_clicked)
		_enemy_bar.connect("enemy_chain_requested", _on_enemy_chain_requested)
		_enemy_bar.connect("enemy_chain_left", _on_enemy_chain_left)
		if _enemy_bar.has_method("set_chain_context"):
			_enemy_bar.call("set_chain_context", _chain_ctx)
		if _enemy_bar.has_method("set_text_vars"):
			_enemy_bar.call("set_text_vars", _text_vars)
		if _enemy_bar.has_method("setup_bubble"):
			_enemy_bar.call("setup_bubble", _enemies_doc.get("category_visuals", {}))
	# 结算分伤面板（下方居中；只有 allocation 态显示）
	var alloc_packed := load(ALLOC_PANEL_SCENE) as PackedScene
	if alloc_packed != null:
		_alloc_panel = alloc_packed.instantiate() as Control
		_alloc_panel.name = "AllocPanel"
		canvas.add_child(_alloc_panel)
	# 光点动效层（最上层，不挡输入）
	var orb_packed := load(ORB_LAYER_SCENE) as PackedScene
	if orb_packed != null:
		_orb_layer = orb_packed.instantiate() as Control
		_orb_layer.name = "OrbLayer"
		canvas.add_child(_orb_layer)
	# BATON_I-1：瞄准虚线层（在光点层之下、HUD 之上；MOUSE_FILTER_IGNORE 绝不挡点击）
	var aim_packed := load(AIM_LINE_SCENE) as PackedScene
	if aim_packed != null:
		_aim_layer = aim_packed.instantiate() as Control
		_aim_layer.name = "AimLineLayer"
		canvas.add_child(_aim_layer)
	# 转场遮罩：独立 CanvasLayer（最高层），吃掉幕布期间的输入
	var trans_layer := CanvasLayer.new()
	trans_layer.name = "TransitionLayer"
	trans_layer.layer = 4
	add_child(trans_layer)
	var tr_packed := load(TRANSITION_SCENE) as PackedScene
	if tr_packed != null:
		_transition = tr_packed.instantiate() as Control
		_transition.name = "SceneTransition"
		trans_layer.add_child(_transition)


## 每帧检查指针是否压在右侧敌人头像上：不依赖 GUI 的 mouse_entered（快速划过也不会漏）。
	# BATON_09A：把策略图标与可点击准星层移到 HUD 最上层，保证画出的准星热点不被下方/平级面板挡点击。
	if _icon_overlay != null and is_instance_valid(_icon_overlay):
		_icon_overlay.get_parent().move_child(_icon_overlay, _icon_overlay.get_parent().get_child_count() - 1)


func _update_enemy_hover() -> void:
	if _enemy_bar == null or not is_instance_valid(_enemy_bar) or _tooltip == null:
		return
	if _switching or _closing or _handle == 0 or phase_name == "result":
		return
	if not bool(_tooltip.call("is_open")) and _card_busy():
		return
	var p: Vector2 = _tooltip.call("mouse_position")
	if p.x < 0.0 and p.y < 0.0:
		return
	var idx := int(_enemy_bar.call("slot_under", p))
	if idx < 0:
		return
	var rect: Rect2 = _enemy_bar.call("avatar_rect_at", idx)
	var payload: Dictionary = _enemy_bar.call("chain_payload_at", idx)
	if rect.size.x <= 0.0 or payload.is_empty():
		return
	# 已经开着同一名敌人：仍然把最新的头像矩形喂回去（砸落/缩格后锚点会动，面板要跟着走）。
	_on_enemy_chain_requested(rect, payload)


## 右侧敌人头像被悬停：把格子点击浮窗收掉，再把连环说明交给 HUD。
func _on_enemy_chain_requested(rect: Rect2, payload: Dictionary) -> void:
	if _hud == null or not is_instance_valid(_hud) or payload.is_empty():
		return
	if _inspector_tile > 0:
		_close_inspector()
	_chain_tile = 0
	_hud.call("show_enemy_chain", payload, rect)


func _on_enemy_chain_left() -> void:
	# 关闭由管理器自己的宽限 + 桥接决定（离开头像直接进 Level 1 时不能立刻关）
	pass


## 单位卡的 {变量}：在 TextContext 的基础上，把 hp/atk/armor/star 覆盖成**当前星级**的数值，
## 让 unit.<id>.desc 里的数字和卡片上的数字一致（星级表是 planning.json 的字面真值）。
func _unit_card_vars(uid: String, star: int) -> Dictionary:
	var bucket: Dictionary = _text_vars.get("unit", {})
	var base: Dictionary = bucket.get(uid, {})
	var v := base.duplicate()
	var st: Dictionary = TooltipData.stat_at(uid, maxi(star, 1), _unit_defs, _chain_ctx.get("star_tiers", {}))
	v["hp"] = int(st.get("hp", 0))
	v["atk"] = int(st.get("atk", 0))
	v["armor"] = float(st.get("armor", 0.0))
	v["star"] = maxi(star, 1)
	return v


## 规划棋盘应有格子数（唯一真源 = Model 给的玩家 build 格，九格正式入口 = 9）。
## 取景探针用它判断"全部正式格是否都在画面里"，不在检查里写死 18/20。
func _board_tile_count() -> int:
	var n := 0
	for raw in _arena.get("tiles", []):
		var t: Dictionary = raw
		if String(t.get("side", "")) == "player" and String(t.get("role", "")) == "build":
			n += 1
	return maxi(n, 1)


func _enter_planning_scene() -> void:
	_free_battle_scene()
	if _planning_scene != null and is_instance_valid(_planning_scene):
		_planning_scene.queue_free()
	var packed := load(PLANNING_SCENE) as PackedScene
	if packed == null:
		_fatal("planning scene missing")
		return
	_planning_scene = packed.instantiate() as Node3D
	_planning_scene.name = "PlanningBoard"
	add_child(_planning_scene)
	_planning_scene.call("build", {
		"arena": _arena,
		"shell": _shell,
		"look": _look,
		"board_theme": _board_theme,
		"tile_spec": _tile_spec,
		"expected_tiles": _board_tile_count(),
		"framing": (_planning.get("board", {}) as Dictionary).get("framing", {}),
		"unit_defs": _unit_defs,
		"building_defs": _building_defs,
		"player_color": PLAYER_COLOR,
		"enemy_color": ENEMY_COLOR,
	})
	# BATON_F_FIX：机位必须知道"顶栏底边在哪" —— 否则 row 0 的高建筑会贴死/钻到顶栏底下。
	_planning_scene.call("sync_hud_top_ndc", _hud_top_ndc())
	_active_scene = "planning"
	AudioManager.transition("CAMP_PLANNING")
	if round_index == 0:
		AudioManager.cue("bp_discount_chime")
		for enemy in _state.get("enemies", []):
			AudioManager.voice(enemy, "drop")
	_ensure_tile_overlays()
	_telegraph()


func _telegraph() -> void:
	await get_tree().create_timer(Juice.audio_mix().intent_delay).timeout
	if phase_name == "planning":
		for enemy in _state.get("enemies", []):
			if not enemy.get("intent", {}).is_empty():
				AudioManager.voice(enemy, "intent")


func _enter_battle_scene() -> void:
	_clear_building_selection()
	_set_grids_phase_visible(false)
	if _planning_scene != null and is_instance_valid(_planning_scene):
		_planning_scene.queue_free()
	_planning_scene = null
	_free_battle_scene()
	var packed := load(BATTLE_SCENE) as PackedScene
	if packed == null:
		_fatal("battle scene missing")
		return
	_battle_scene = packed.instantiate() as Node3D
	_battle_scene.name = "NeutralBattle"
	add_child(_battle_scene)
	# Baton G-2：舞台变体的随机种子 —— 正式局取真熵（每场都可能换天气），
	# test_mode（无头/截图/推演）恒为 0 走确定性，截图与自检才可复现。
	var stage_seed := 0
	if not App.test_mode:
		stage_seed = SeedSource.entropy()
	_battle_scene.call("build", {
		"arena": _arena,
		"battle_map": _tuning.get("map", {}),
		"battlefield": _level.get("battlefield", {}),
		# 2026-12-12 Baton G-2：阵型参数交给战斗场景算"包络框"（默认机位按它取景）。
		"formation": _tuning.get("formation", {}),
		"shell_size": _shell.get("size", {}),
		"r1": float(_mdl.call("R1")),
		"unit_defs": _unit_defs,
		"node_type": _run_node_type,
		"stage_seed": stage_seed,
		"force_variant": _debug_variant,
	})
	stage_probe = String(_battle_scene.call("stage_variant_id"))
	_active_scene = "battle"
	# 2026-12-13 BATON_H1：战前镜头巡礼（正式局才播；无头/截图/测试模式直接跳过）。
	_intro_star_flashed = false
	if _battle_scene.has_signal("intro_step") and not _battle_scene.is_connected("intro_step", _on_battle_intro_step):
		_battle_scene.connect("intro_step", _on_battle_intro_step)
	if _should_play_intro():
		_battle_scene.call("begin_intro", {
			"player_hold_sec": Juice.battle_intro_player_hold_sec(),
			"pan_to_enemy_sec": Juice.battle_intro_pan_to_enemy_sec(),
			"enemy_hold_sec": Juice.battle_intro_enemy_hold_sec(),
			"pan_back_sec": Juice.battle_intro_pan_back_sec(),
			"battle_settle_sec": Juice.battle_intro_battle_settle_sec(),
			"intro_zoom": Juice.battle_intro_zoom(),
			"pan_ease_power": Juice.battle_intro_pan_ease_power(),
			"enemy_drop_pan_ratio": Juice.battle_intro_enemy_drop_ratio(),
			"skip_grace_sec": Juice.battle_intro_skip_grace_sec(),
		})
		_battle_scene.call("set_intro_speed", time_scale)


## 2026-12-13 BATON_H1：本次战斗场景载入后是否播巡礼。
## 三个否定条件：测试模式（无头/截图/推演必须确定性）、配置关闭、没有倒计时（0 = 直接开打）。
func _should_play_intro() -> bool:
	if App.test_mode:
		return false
	if not Juice.battle_intro_enabled():
		return false
	if _battle_scene == null or not is_instance_valid(_battle_scene):
		return false
	if not _battle_scene.has_method("intro_active"):
		return false
	var cd := float((_tuning.get("formation", {}) as Dictionary).get("countdown_seconds", 0.0))
	return cd > 0.01


## 巡礼段回调（1 我方落位 / 2 拖向敌方 / 3 拉回我方 / 4 开战回位）。
func _on_battle_intro_step(step: int) -> void:
	intro_probe = "stage=%d active=%d speed=%.1f" % [step,
		1 if _battle_intro_active() else 0, time_scale]
	# 段 1 结束：镜头开始拖向敌方。我方落地门禁一满足就起整军星闪（2★/3★ 才闪）。
	if step == 2 and not _intro_star_flashed:
		_intro_star_flashed = true
		_arm_star_flash_after_player_landing()


## 2026-12-13 BATON_H1：巡礼版星闪门禁 —— 只等我方落地（敌方还被扣在半空）。
## 计时器全部 ignore_time_scale：倍速/顿帧都不影响这条判定。
func _arm_star_flash_after_player_landing() -> void:
	if _battle_scene == null or not is_instance_valid(_battle_scene):
		return
	var waited := 0.0
	while waited < 4.0:
		if phase_name != "battle":
			return
		if not _battle_scene.has_method("player_units_landed") \
				or bool(_battle_scene.call("player_units_landed")):
			break
		await get_tree().create_timer(0.03, true, false, true).timeout
		waited += 0.03
	_trigger_star_flash_wave()


func _battle_intro_active() -> bool:
	return _battle_scene != null and is_instance_valid(_battle_scene) \
		and _battle_scene.has_method("intro_active") and bool(_battle_scene.call("intro_active"))


## 巡礼跳过（Space / 点击）：立刻放行敌方空降并回标准机位。
func _skip_battle_intro() -> void:
	if _battle_scene == null or not is_instance_valid(_battle_scene):
		return
	if not _battle_scene.has_method("intro_can_skip") or not bool(_battle_scene.call("intro_can_skip")):
		return
	_battle_scene.call("skip_intro")
	intro_probe = "stage=9 active=0 speed=%.1f" % time_scale
	# 跳过时敌方还没落地 → 现在放行；星闪仍等我方落地（绝不提前过曝）。
	if not _intro_star_flashed:
		_intro_star_flashed = true
		_arm_star_flash_after_player_landing()


func _free_battle_scene() -> void:
	if _battle_scene != null and is_instance_valid(_battle_scene):
		_battle_scene.queue_free()
	_battle_scene = null


## 当前场景的地面高度函数（血条贴地唯一入口；两个场景的地形节点同名 `height_at`）。
func _active_ground() -> Callable:
	var scene: Node = null
	if _active_scene == "planning":
		scene = _planning_scene
	elif _active_scene == "battle":
		scene = _battle_scene
	if scene == null or not is_instance_valid(scene):
		return Callable()
	var terrain: Variant = scene.get("terrain")
	if terrain == null or not is_instance_valid(terrain):
		return Callable()
	return Callable(terrain, "height_at")


## 转场：幕布压下来 → 最不透明时换场景 → 淡出。`mid` 里做真正的切换。
func _play_transition(mid: Callable) -> void:
	# BATON_05A：转场开始先强制清场（悬停说明 / 敌人气泡 / 浮字 / 拖拽态），再压黑幕。
	force_clear_popups()
	if _transition == null or not is_instance_valid(_transition):
		mid.call()
		return
	_switching = true
	if not _transition.is_connected("covered", _on_transition_covered):
		_transition.connect("covered", _on_transition_covered)
	_transition.call("play", mid)


func _on_transition_covered() -> void:
	# 黑幕盖满的同一帧：换场景、列阵就位（mid 在 play() 里紧跟着调用）。
	# 换场落地后放开敌人气泡压制，让新阶段自己的意图气泡正常出现。
	if _enemy_bar != null and is_instance_valid(_enemy_bar) and _enemy_bar.has_method("release_popup_suppression"):
		_enemy_bar.call("release_popup_suppression")


# ===========================================================================
# 每帧
# ===========================================================================
func _process(delta: float) -> void:
	if _handle == 0:
		return
	_tick_closing(delta)
	# 兜底：换场 / 进入执行 / 会话失效时，建筑拖动绝不留在半途。
	if _bld_drag_from > 0 and (phase_name != "planning" or _active_scene != "planning"):
		_reset_building_drag()
	if _sel_bld_from > 0 and (phase_name != "planning" or _active_scene != "planning"):
		_clear_building_selection()
	_position_tile_overlays()
	if phase_name == "battle" and not _switching:
		# §2.3：真实 delta 必须先截断再喂内核 —— 与 Model 的 MaxStepDelta 同一口径。
		# 卡顿帧（delta 0.4s）只推进 0.05s 模型时间，不会再"跳帧式前进"。
		var step: Dictionary = _mdl.call("BattleStep", _handle, minf(delta, MAX_STEP_DELTA))
		_reforge07_record_hits(step.get("events", []))
		if _battle_scene != null and is_instance_valid(_battle_scene):
			_battle_scene.call("push_hits", step.get("events", []))
		_view = _mdl.call("BattleSnapshot", _handle)
		_reforge07_record_view()
		if battle_phase != "combat_active" and _view.get("phase") == "combat_active":
			for enemy in _state.get("enemies", []):
				if int(enemy.get("intent", {}).get("attack_count", 0)) > 0:
					AudioManager.voice(enemy, "attack")
		battle_phase = String(_view.get("phase", ""))
		countdown_step = int(_view.get("countdown_step", 0))
		# §2.3：倒计时**只认 Model 时间**（单一真源）。
		# 旧实现自己跑一只 `phase_left -= delta * time_scale` 的表，与内核那只表在
		# 卡顿帧 / 切倍速 / 掉帧时会越差越远；差到 60 秒时这里 `phase_left <= 0`
		# 就把还在打的战斗直接推进结算 —— 玩家看到的就是"战斗被跳过"。
		if battle_phase == "combat_active":
			phase_left = maxf(_round_seconds - float(step.get("time", 0.0)), 0.0)
			# 2026-12-13 BATON_H1：正式开战 → 巡礼段 4（0.45s 平滑回标准全景机位）。
			if _battle_intro_active():
				_battle_scene.call("intro_to_standard")
		# 只有正式交战才自动跟随；倒计时/结算保持固定机位（否则截图机位会被拉走）
		if battle_phase == "combat_active" and _battle_scene != null and is_instance_valid(_battle_scene):
			_battle_scene.call("follow_battle_centroid", _view)
		if phase_left <= 0.0 or bool(_view.get("finished", false)):
			_finish_round()
	_hud_tick += delta
	_update_enemy_hover()
	_update_tile_hover(delta)
	_update_battle_focus(delta)
	_refresh(false)


# ===========================================================================
# 格子详情：悬停去抖 + 点击锁定（2026-11-28 第 6 棒）
# ===========================================================================
## 每帧只做两件事：① 指针压着哪一格；② 停够 0.12s 就弹浮窗。
## 一旦"拿起牌 / 开战 / 换场景"，浮窗立刻收 —— 绝不让它挡着瞄准。
func _update_tile_hover(delta: float) -> void:
	if _active_scene != "planning" or phase_name != "planning" or _switching or _handle == 0:
		_reset_hover()
		if _inspector_tile > 0:
			_close_inspector()
		_chain_tile = 0
		return
	# 拿牌（单击选中 或 拖动）→ 立刻收浮窗并解除锁定：牌才是这一帧的主角
	if _card_busy():
		_reset_hover()
		if _inspector_tile > 0:
			_close_inspector()
		_chain_tile = 0
		return
	var pos := _mouse_pos
	var tile := _tile_at_screen(pos)
	# ① 鼠标压在连环说明面板上：保持链路，绝不把它当成棋盘 hover 重新 picking。
	if _tooltip != null and is_instance_valid(_tooltip) and bool(_tooltip.call("is_open")):
		if bool(_tooltip.call("pointer_in_hot")):
			if String(_tooltip.call("current_source")) == "tile" and tile > 0 \
					and int(_tooltip.call("source_tile")) == tile:
				_tooltip.call("keep_alive")
			return
		# ② 同一格：哪怕指针短暂掠过桥接带外侧，也续命（格子里"建筑左上角 vs 空地"不闪切）
		if String(_tooltip.call("current_source")) == "tile" and tile > 0 \
				and int(_tooltip.call("source_tile")) == tile:
			_tooltip.call("keep_alive")
	if tile <= 0:
		_reset_hover()
		# 悬停预览的连环说明交给管理器宽限关闭；点击锁定的旧浮窗照旧"点空白才收"。
		if _inspector_tile > 0 and not _inspector_locked:
			_close_inspector()
		return
	if tile != _hover_tile_id:
		_hover_tile_id = tile
		_hover_timer = 0.0
	_hover_timer += delta
	if _inspector_locked:
		# 已锁定：悬停不抢锁（换格要点一下才换，避免手抖把锁定的格换掉）
		return
	if _hover_timer + 1e-6 < _hover_delay:
		return
	if tile == _inspector_tile:
		tile_hover_probe = "hover=1 lock=0 tile=%d" % tile
		return
	_show_tile_chain(tile)


func _reset_hover() -> void:
	_hover_tile_id = 0
	_hover_timer = 0.0
	tile_hover_probe = "hover=0 lock=%d tile=%d" % [1 if _inspector_locked else 0, _inspector_tile]


## 浮窗显示某一格。`lock=true` = 点击锁定（指针移开也不收）。
func _show_inspector(tile: int, lock: bool) -> void:
	if tile <= 0 or _handle == 0:
		return
	_inspector_tile = tile
	_inspector_locked = lock
	if _planning_scene != null and is_instance_valid(_planning_scene):
		_planning_scene.call("set_selected_tile", tile)
		_planning_scene.call("set_aim_tile", 0, "none")
	var info: Dictionary = _mdl.call("CampaignTileInfo", _handle, tile)
	if bool(info.get("ok", false)):
		support_probe = TooltipData.support_probe_text(info)
	if _hud != null and is_instance_valid(_hud):
		_hud.call("show_tile_detail", info, screen_pos_of_tile(tile))
	tile_probe = "tile=%d col=%d row=%d empty=%d star=%d units=%d placeable=%d" % [
		int(info.get("tile", 0)), int(info.get("col", -1)), int(info.get("row", -1)),
		1 if bool(info.get("empty", true)) else 0, int(info.get("star", 0)),
		int(info.get("garrison_total", 0)), 1 if bool(info.get("placeable", false)) else 0]
	tile_hover_probe = "hover=%d lock=%d tile=%d" % [0 if lock else 1, 1 if lock else 0, tile]


func _close_inspector() -> void:
	_inspector_tile = 0
	_inspector_locked = false
	_selected_tile = 0
	tile_probe = ""
	tile_hover_probe = ""
	if _planning_scene != null and is_instance_valid(_planning_scene):
		_planning_scene.call("set_selected_tile", 0)
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("hide_tile_detail"):
		_hud.call("hide_tile_detail")


## 手上有牌吗（单击选中 或 拖动 或 旧式武装建造）？—— 有的话浮窗一律让位。
## 牌堆检视弹窗开着也算"忙"：模态期间棋盘悬停与锁定浮窗全部让位。
## 悬停格子 → 连环说明（BATON_7）。纯空格只给 Level 1 轻量提示；有建筑给 Level 1 + Level 2。
func _show_tile_chain(tile: int) -> void:
	if _hud == null or not is_instance_valid(_hud) or _handle == 0 or tile <= 0:
		return
	var payload := tile_chain_payload(tile)
	if payload.is_empty():
		return
	var center := screen_pos_of_tile(tile)
	if center.x < 0.0:
		return
	_chain_tile = tile
	var anchor := Rect2(center - Vector2(72.0, 46.0), Vector2(144.0, 92.0))
	_hud.call("show_tile_chain", payload, anchor)
	tile_hover_probe = "hover=1 lock=0 tile=%d chain=1" % tile


## 棋盘格的说明数据（全部来自 Model 的 CampaignTileInfo / CampaignNeighborPreview，只读）。
func tile_chain_payload(tile: int) -> Dictionary:
	var info: Dictionary = _mdl.call("CampaignTileInfo", _handle, tile)
	if info.is_empty() or not bool(info.get("ok", false)):
		return {}
	# CAMP_REFORGE_05B：悬停即刷新支援探针（哪个来源支援哪座建筑，界面可读、截图可断言）。
	support_probe = TooltipData.support_probe_text(info)
	if bool(info.get("empty", true)):
		return _empty_tile_payload(tile, info)
	return _building_tile_payload(tile, info)


func _building_tile_payload(tile: int, info: Dictionary) -> Dictionary:
	var bid := String(info.get("building", ""))
	var bdef: Dictionary = _building_defs.get(bid, {})
	var star := int(info.get("star", 0))
	var strategies: Array = info.get("tags", [])
	var payload := TooltipData.building_summary(bid, star, bdef.get("strategies", strategies))
	payload.merge({"source": "tile", "tile": tile})
	# D5：summary 依次放「计算后的生产结果 → 原策略摘要 → 地块/建筑策略全列表（含剩余轮数/次数）」；
	# tags 保持原有关键词标签（Keyword0 = 主动策略名，点进去只展开该词条解释），不破坏连环提示契约。
	var prod_lines := _production_summary_lines(info)
	var strat_lines := _strategy_view_lines(info)
	var origin_tip := String(payload.get("summary", ""))
	var merged_summary := prod_lines
	if not origin_tip.is_empty():
		merged_summary += "\n" + origin_tip
	if not strat_lines.is_empty():
		merged_summary += "\n" + I18n.t("tooltip.tile.strategy_list_title") + ":\n" + "\n".join(strat_lines)
	payload["summary"] = merged_summary
	var support_tags: Array = []
	var filtered_links: Array = []
	for raw_l in (info.get("support_links", []) as Array):
		var ld: Dictionary = raw_l
		if String(ld.get("strategy_id", "")) == "lumber_fortify":
			continue
		filtered_links.append(ld)
	var copy_info: Dictionary = info.duplicate()
	copy_info["support_links"] = filtered_links
	var support := TooltipData.support_lines(copy_info, bool(info.get("support_capable", false)) and bid != "lumber_mill")
	if not support.is_empty():
		support_tags.append({"title": I18n.t("tooltip.tile.support_title"), "desc": "\n".join(support), "color": "83D8B1"})
	(payload["tags"] as Array).append_array(support_tags)
	var uid := _output_unit_of(bid)
	if not uid.is_empty() and I18n.has("unit." + uid + ".desc"):
		(payload["tags"] as Array).append({"title": I18n.t("unit." + uid), "desc": I18n.t("unit." + uid + ".desc", _unit_card_vars(uid, star)), "color": "89C9FF"})
	_update_tooltip_probe(tile, payload, info, prod_lines, strat_lines)
	return payload


func _empty_tile_payload(tile: int, info: Dictionary) -> Dictionary:
	var placeable := bool(info.get("placeable", false))
	var prod_lines := _production_summary_lines(info)
	var strat_lines := _strategy_view_lines(info)
	var summary_txt := prod_lines
	if not strat_lines.is_empty():
		summary_txt += "\n" + I18n.t("tooltip.tile.strategy_list_title") + ":\n" + "\n".join(strat_lines)
	elif not placeable:
		summary_txt = I18n.t("tile.not_placeable")
	var tags: Array = [{"title": I18n.t("battle.card.build"), "desc": I18n.t("tile.empty_fortify_note") if not strat_lines.is_empty() else I18n.t("battle.card.desc_build")}]
	var payload := {"source": "tile", "tile": tile, "title": I18n.t("tile.empty"),
		"title_key": "tile.empty", "summary": summary_txt, "tags": tags}
	_update_tooltip_probe(tile, payload, info, prod_lines, strat_lines)
	return payload


func _output_unit_of(bid: String) -> String:
	var bdef: Dictionary = _building_defs.get(bid, {})
	var trains: Array = bdef.get("trains", [])
	if not trains.is_empty():
		return String(trains[0])
	# CAMP_REFORGE_05A/05B：建筑决定基础产量（兵营=步兵 / 靶场=弩手 / 哨塔=哨塔）；
	# 优先读 base_production 的第一条，悬停卡面才与正式生产结果一致。
	for bp in (bdef.get("base_production", []) as Array):
		var uid_bp := String((bp as Dictionary).get("unit_id", ""))
		if not uid_bp.is_empty():
			return uid_bp
	# 先看被动策略的额外兵种（地面军团 / 箭术专精），再退回主动策略的代表单位。
	for sid in (bdef.get("strategies", []) as Array):
		var sd := _strategy_def(String(sid))
		if String(sd.get("trigger_mode", "")) != "passive":
			continue
		for eff in (sd.get("effects", []) as Array):
			var op := String((eff as Dictionary).get("op", ""))
			var uid := String((eff as Dictionary).get("unit_id", ""))
			if op in ["bonus_spawn", "external_add"] and not uid.is_empty():
				return uid
	for sid2 in (bdef.get("strategies", []) as Array):
		var sd2 := _strategy_def(String(sid2))
		var du := String(sd2.get("display_unit", ""))
		if not du.is_empty():
			return du
	return ""


## 纯空格：只给 Level 1（空格状态 + 相邻可用光环预览），不堆 Level 2。
func _strategy_def(sid: String) -> Dictionary:
	if sid.is_empty():
		return {}
	var table: Dictionary = _planning.get("tile_strategies", {})
	for row in table.get("entries", []):
		var d: Dictionary = row
		if String(d.get("id", "")) == sid:
			return d
	return {}


## 建筑对应的代表单位（纯展示）：优先策略表的 display_unit，其次被动 bonus_spawn。
func _production_summary_lines(info: Dictionary) -> String:
	var recruit_parts: Array[String] = []
	var fortify_parts: Array[String] = []
	for raw_r in (info.get("production_rows", []) as Array):
		var r: Dictionary = raw_r
		var uid := String(r.get("unit_id", ""))
		var uname := I18n.t("unit." + uid) if I18n.has("unit." + uid) else String(r.get("display_name", uid))
		var seg := "%s x%d (%d★)" % [uname, int(r.get("units", 0)), int(r.get("star", 1))]
		if String(r.get("command", "")) == "fortify":
			fortify_parts.append(seg)
		else:
			recruit_parts.append(seg)
	var lines: Array[String] = []
	if not recruit_parts.is_empty():
		lines.append(I18n.t("tile.production.recruit") + ": " + ", ".join(recruit_parts))
	if not fortify_parts.is_empty():
		lines.append(I18n.t("tile.production.fortify") + ": " + ", ".join(fortify_parts))
	if lines.is_empty():
		var has_fortify_view := false
		for raw_v in (info.get("strategy_views", []) as Array):
			if String((raw_v as Dictionary).get("strategy_id", "")) == "fortify":
				has_fortify_view = true
		if bool(info.get("empty", true)) and has_fortify_view:
			lines.append(I18n.t("tile.production.fortify") + ": " + I18n.t("tile.empty_fortify_note"))
		else:
			lines.append(I18n.t("tile.production.none"))
	elif not bool(info.get("empty", true)) and int(info.get("actions_left", 0)) <= 0:
		lines.append(I18n.t("battle.building.no_action"))
	return "\n".join(lines)


func _strategy_view_lines(info: Dictionary) -> Array[String]:
	var out: Array[String] = []
	for raw_v in (info.get("strategy_views", []) as Array):
		var v: Dictionary = raw_v
		var sid := String(v.get("strategy_id", ""))
		var key := "strategy." + sid
		var label := I18n.t(key) if I18n.has(key) else String(v.get("label", sid))
		var parts: Array[String] = []
		var cnt := int(v.get("count", 0))
		if cnt > 0:
			parts.append("x" + str(cnt))
		if String(v.get("kind", "")) == "tile_bound":
			var turn_txt := ""
			if bool(v.get("has_turns", false)):
				turn_txt = I18n.t("tile.dur.pre") + str(int(v.get("turns_remaining", 0))) + I18n.t("tile.unit.turn")
			else:
				turn_txt = I18n.t("tile.dur.permanent")
			var use_txt := ""
			if bool(v.get("has_uses", false)):
				use_txt = I18n.t("tile.dur.pre") + str(int(v.get("uses_remaining", 0))) + I18n.t("tile.unit.use")
			else:
				use_txt = I18n.t("tile.dur.unlimited") + I18n.t("tile.unit.use")
			parts.append(turn_txt + "/" + use_txt)
		if bool(v.get("first_per_round", false)) and bool(v.get("ready", false)):
			parts.append(I18n.t("tile.ready_mark"))
		var line := "[" + label + "]"
		if not parts.is_empty():
			line += " " + " ".join(parts)
		out.append(line)
	return out


func _update_tooltip_probe(tile: int, payload: Dictionary, info: Dictionary, prod_lines: String, strat_lines: Array[String]) -> void:
	var fort_tag := "[" + I18n.t("strategy.fortify") + "]"
	var lum_tag := "[" + I18n.t("strategy.lumber_fortify") + "]"
	var all_txt := String(payload.get("summary", ""))
	for tg in (payload.get("tags", []) as Array):
		all_txt += "\n" + String((tg as Dictionary).get("desc", ""))
	var prod_first := 1 if (prod_lines.length() > 0 and String(payload.get("summary", "")).begins_with(prod_lines)) else 0
	last_tooltip_probe = "tile=%d prod_first=%d lumber_tag=%d fortify_tag=%d strat_lines=%d views=%d tags=%d" % [
		tile, prod_first, all_txt.count(lum_tag), all_txt.count(fort_tag),
		strat_lines.size(), (info.get("strategy_views", []) as Array).size(), (payload.get("tags", []) as Array).size(),
	]


# ===========================================================================
# BATON_09A：统一建筑选择（单击 / 拖拽共用状态机）+ 4×2 图标墙 + 主动准星热点
# ===========================================================================
func _tile_has_building(tile: int) -> bool:
	if tile <= 0 or _handle == 0:
		return false
	var info: Dictionary = _mdl.call("CampaignTileInfo", _handle, tile)
	return int(info.get("building_instance", 0)) > 0


func _select_building(tile: int, open_inspector: bool) -> bool:
	if tile <= 0 or _handle == 0 or _active_scene != "planning" or phase_name != "planning":
		return false
	var info: Dictionary = _mdl.call("CampaignTileInfo", _handle, tile)
	if not bool(info.get("ok", false)) or int(info.get("building_instance", 0)) <= 0:
		return false
	_sel_bld_from = tile
	_sel_bld_id = int(info.get("building_instance", 0))
	if armed_card != "":
		cancel_arm()
	_close_inspector()
	_refresh_selection_state()
	if open_inspector:
		_show_inspector(tile, true)
		# 选中框由统一选择层画金色实线框，避免与旧详情框重影；详情面板本身照常显示
		if _planning_scene != null and is_instance_valid(_planning_scene):
			_planning_scene.call("set_selected_tile", 0)
	_update_sel_and_icon_probes()
	return true


func _clear_building_selection() -> void:
	_sel_bld_from = 0
	_sel_bld_id = 0
	_sel_targets = {}
	# 取消选中时若格子详情浮窗仍处于锁定态，一并解锁收起；悬停链同步收起，避免残留锁阻挡后续悬停/点击。
	if _inspector_locked or _inspector_tile > 0:
		_close_inspector()
	_close_tooltips(true)
	if _planning_scene != null and is_instance_valid(_planning_scene):
		_planning_scene.call("clear_building_selection")
		_planning_scene.call("clear_building_aim")
		building_aim_probe = String(_planning_scene.call("building_aim_text"))
	for t in _hotspots.keys():
		var hs: Control = _hotspots[t]
		if hs != null and is_instance_valid(hs):
			hs.visible = false
			hs.mouse_filter = Control.MOUSE_FILTER_IGNORE
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("hide_building_hint"):
		_hud.call("hide_building_hint")
	_update_sel_and_icon_probes()


func _refresh_selection_state() -> void:
	if _handle == 0:
		return
	if _sel_bld_from <= 0 or not _tile_has_building(_sel_bld_from) or phase_name != "planning" or _active_scene != "planning":
		_clear_building_selection()
		return
	_sel_targets = _mdl.call("CampaignSelectionTargets", _handle, _sel_bld_from)
	_sel_bld_id = int(_mdl.call("CampaignTileInfo", _handle, _sel_bld_from).get("building_instance", _sel_bld_id))
	if _planning_scene != null and is_instance_valid(_planning_scene):
		_planning_scene.call("set_building_selection", _sel_targets)
	_sync_hotspots_visibility()
	_update_sel_and_icon_probes()


func _sel_has_op_on(tile: int) -> bool:
	for m in (_sel_targets.get("moves", []) as Array):
		if int(m) == tile:
			return true
	for s in (_sel_targets.get("swaps", []) as Array):
		if int(s) == tile:
			return true
	for mm in (_sel_targets.get("merges", []) as Array):
		if mm is Dictionary and int((mm as Dictionary).get("tile", 0)) == tile:
			return true
	return false


func _sel_has_active_on(tile: int) -> bool:
	for a in (_sel_targets.get("active", []) as Array):
		if int(a) == tile:
			return true
	return false


func _is_pos_in_hotspot(tile: int, pos: Vector2) -> bool:
	var hs: Control = _hotspots.get(tile)
	if hs != null and is_instance_valid(hs) and hs.visible:
		return (hs as Control).get_global_rect().has_point(pos)
	return false


func _try_selected_tile_click(to_tile: int, pos: Vector2) -> bool:
	if _sel_bld_from <= 0 or to_tile <= 0:
		return false
	_sel_targets = _mdl.call("CampaignSelectionTargets", _handle, _sel_bld_from)
	var has_act := _sel_has_active_on(to_tile)
	var has_op := _sel_has_op_on(to_tile)
	# 重叠判定：点在主动准星热区上 → 主动策略；其余点击在无重叠冲突时执行唯一合法动作
	if has_act and _is_pos_in_hotspot(to_tile, pos):
		_execute_active_strategy(_sel_bld_from, to_tile)
		return true
	if has_op:
		if _run_building_op(_sel_bld_from, to_tile, _sel_bld_id, 0):
			return true
		if has_act:
			return _execute_active_strategy(_sel_bld_from, to_tile)
		return true
	if has_act:
		_execute_active_strategy(_sel_bld_from, to_tile)
		return true
	return false


func _run_building_op(from_tile: int, to_tile: int, from_id: int = 0, to_id: int = 0) -> bool:
	var res: Dictionary = _mdl.call("CampaignBuildingOp", _handle, from_tile, to_tile, from_id, to_id)
	var op: Dictionary = res.get("op", {})
	if bool(op.get("ok", false)):
		_state = res
		_arena = _mdl.call("BattleArenaInfo", _handle)
		if _planning_scene != null and is_instance_valid(_planning_scene):
			_planning_scene.call("update_arena", _arena)
		_drain_board_events()
		_view = _mdl.call("BattleSnapshot", _handle)
		if String(op.get("op", "")) != "merge":
			AudioManager.cue("building_move_swap")
		_camp_feedback(to_tile)
		status_text = I18n.t("battle.building.done_" + String(op.get("op", "move")))
		_sel_bld_from = to_tile
		_sel_bld_id = int(_mdl.call("CampaignTileInfo", _handle, to_tile).get("building_instance", 0))
		_refresh(true)
		_refresh_selection_state()
		return true
	return false


func _execute_active_strategy(from_tile: int, to_tile: int) -> bool:
	var res: Dictionary = _mdl.call("CampaignActiveExecute", _handle, from_tile, to_tile, "")
	var act: Dictionary = res.get("active", {})
	if bool(act.get("ok", false)):
		_state = res
		_arena = _mdl.call("BattleArenaInfo", _handle)
		if _planning_scene != null and is_instance_valid(_planning_scene):
			_planning_scene.call("update_arena", _arena)
		_drain_board_events()
		_view = _mdl.call("BattleSnapshot", _handle)
		_camp_feedback(to_tile)
		status_text = I18n.t("battle.building.active_done")
		_refresh(true)
		_refresh_selection_state()
		return true
	status_text = I18n.t("battle.building.failed")
	_refresh(true)
	_refresh_selection_state()
	return false


func _on_active_hotspot_pressed(tile: int) -> void:
	if _sel_bld_from <= 0 or tile <= 0:
		return
	_sel_targets = _mdl.call("CampaignSelectionTargets", _handle, _sel_bld_from)
	if _sel_has_active_on(tile):
		_execute_active_strategy(_sel_bld_from, tile)


func _ensure_tile_overlays() -> void:
	if _icon_overlay == null or not is_instance_valid(_icon_overlay):
		return
	var tiles_list: Array = []
	for raw_t in (_arena.get("tiles", []) as Array):
		var td: Dictionary = raw_t
		if String(td.get("side", "player")) == "player" and String(td.get("role", "build")) == "build":
			tiles_list.append(int(td.get("index", 0)))
	if tiles_list.is_empty():
		for n in range(2, 11):
			tiles_list.append(n)
	var grid_packed := load(TILE_ICON_SCENE) as PackedScene
	var hs_packed := load(ACTIVE_HOTSPOT_SCENE) as PackedScene
	if grid_packed == null or hs_packed == null:
		return
	for tn in tiles_list:
		var tile := int(tn)
		if tile <= 0:
			continue
		if not _tile_grids.has(tile):
			var g := grid_packed.instantiate() as Control
			g.name = "TileStrategyGrid_%d" % tile
			g.mouse_filter = Control.MOUSE_FILTER_IGNORE
			_icon_overlay.add_child(g)
			_tile_grids[tile] = g
		if not _hotspots.has(tile):
			var hs := hs_packed.instantiate() as Button
			hs.name = "ActiveHotspot_%d" % tile
			hs.visible = false
			hs.mouse_filter = Control.MOUSE_FILTER_IGNORE
			_icon_overlay.add_child(hs)
			hs.connect("pressed", _on_active_hotspot_pressed.bind(tile))
			_hotspots[tile] = hs


func _set_grids_phase_visible(on: bool) -> void:
	for t in _tile_grids.keys():
		var g: Control = _tile_grids[t]
		if g != null and is_instance_valid(g) and not on:
			g.visible = false
	if not on:
		for t2 in _hotspots.keys():
			var hs: Control = _hotspots[t2]
			if hs != null and is_instance_valid(hs):
				hs.visible = false
				hs.mouse_filter = Control.MOUSE_FILTER_IGNORE


func _sync_tile_overlays() -> void:
	if _handle == 0 or _mdl == null:
		return
	_ensure_tile_overlays()
	var all_data: Array = _mdl.call("CampaignAllTileStrategies", _handle)
	var by_tile := {}
	for e in all_data:
		if e is Dictionary:
			by_tile[int((e as Dictionary).get("tile", 0))] = e
	var in_plan := _active_scene == "planning" and phase_name == "planning"
	for tile_v in _tile_grids.keys():
		var tile := int(tile_v)
		var g: Control = _tile_grids[tile]
		if g == null or not is_instance_valid(g):
			continue
		if not by_tile.has(tile) or not in_plan:
			g.visible = false
			continue
		var entry: Dictionary = by_tile[tile]
		var views: Array = entry.get("strategy_views", [])
		var sig := str(hash(entry))
		if String(g.get_meta("sig", "")) != sig:
			var texs: Array = []
			for vv in views:
				texs.append(_icon_texture_for_view(vv as Dictionary, String(entry.get("building", ""))))
			g.call("set_items", tile, bool(entry.get("empty", true)), views, texs)
			g.set_meta("sig", sig)
		g.visible = views.size() > 0
	_sync_hotspots_visibility()
	_update_sel_and_icon_probes()


func _icon_texture_for_view(v: Dictionary, b_on_tile: String) -> Texture2D:
	var kind := String(v.get("kind", ""))
	var sb := String(v.get("source_building", ""))
	var uid := String(v.get("icon_unit_id", ""))
	var candidates: Array[String] = []
	if kind == "building_passive" or kind == "building_active":
		if not sb.is_empty():
			candidates.append("building:" + sb)
		if not uid.is_empty():
			candidates.append("unit:" + uid)
	else:
		if not uid.is_empty():
			candidates.append("unit:" + uid)
		if not sb.is_empty():
			candidates.append("building:" + sb)
	if not b_on_tile.is_empty():
		candidates.append("building:" + b_on_tile)
	for ckey in candidates:
		if _icon_tex_cache.has(ckey):
			var cached: Texture2D = _icon_tex_cache[ckey]
			if cached != null:
				return cached
			continue
		var p := ""
		if ckey.begins_with("unit:"):
			var urow: Dictionary = _unit_defs.get(ckey.substr(5), {})
			p = String(urow.get("icon_path", ""))
		else:
			var brow: Dictionary = _building_defs.get(ckey.substr(9), {})
			p = String(brow.get("icon_path", ""))
		if not p.is_empty() and ResourceLoader.exists(p):
			var tex := load(p) as Texture2D
			if tex != null:
				_icon_tex_cache[ckey] = tex
				return tex
		_icon_tex_cache[ckey] = null
	return null


func _sync_hotspots_visibility() -> void:
	var active_set := {}
	for a in (_sel_targets.get("active", []) as Array):
		active_set[int(a)] = true
	var overlap_set := {}
	for o in (_sel_targets.get("overlap", []) as Array):
		overlap_set[int(o)] = true
	var in_plan := _active_scene == "planning" and phase_name == "planning"
	var can_act := _sel_bld_from > 0 and bool(_sel_targets.get("has_action", false)) and not _card_busy()
	for tile_v in _hotspots.keys():
		var tile := int(tile_v)
		var hs: Control = _hotspots[tile]
		if hs == null or not is_instance_valid(hs):
			continue
		var show := in_plan and can_act and active_set.has(tile)
		hs.visible = show
		hs.mouse_filter = Control.MOUSE_FILTER_STOP if show else Control.MOUSE_FILTER_IGNORE
		if show and hs.has_method("setup_marker"):
			hs.call("setup_marker", _sel_bld_from, tile, overlap_set.has(tile), I18n.t("battle.selection.active_tip"))


func _position_tile_overlays() -> void:
	if _active_scene != "planning" or _planning_scene == null or not is_instance_valid(_planning_scene):
		return
	var vp := get_viewport().get_visible_rect().size
	if vp.x < 10.0 or vp.y < 10.0:
		return
	# 图标墙独立定位：只有自身可见才摆位，不影响准星热点。
	for tile_v in _tile_grids.keys():
		var tile := int(tile_v)
		var g: Control = _tile_grids[tile]
		if g == null or not is_instance_valid(g) or not g.visible:
			continue
		var p := screen_pos_of_tile(tile)
		if p.x < 0.0:
			continue
		var w := maxf(g.custom_minimum_size.x, 94.0)
		var h := maxf(g.custom_minimum_size.y, 46.0)
		# 放在格心左上方，避开格心处的模型底座、交换箭头、合并汇聚箭头与地面准星。
		var gx := clampf(p.x - w * 0.5 - 10.0, 4.0, maxf(vp.x - w - 4.0, 4.0))
		var gy := clampf(p.y - 82.0, maxf(4.0, _hud_top_bar_bottom() + 4.0), maxf(vp.y - h - 4.0, 4.0))
		g.position = Vector2(gx, gy)
	# 准星热点独立定位：即使空格没有图标墙，热点也必须贴在地面准星中心上，绝不漏摆到 (0,0)。
	for hs_v in _hotspots.keys():
		var ht := int(hs_v)
		var hs: Control = _hotspots[ht]
		if hs == null or not is_instance_valid(hs) or not hs.visible:
			continue
		var p2 := screen_pos_of_tile(ht)
		if p2.x < 0.0:
			continue
		var hw := 44.0
		var hh := 44.0
		var center := p2
		if _planning_scene.has_method("selection_marker_screen_pos"):
			var overlap_flag := bool(_sel_targets.get("overlap", []).has(ht))
			var mc: Vector2 = _planning_scene.call("selection_marker_screen_pos", ht, overlap_flag)
			if mc.x >= 0.0:
				center = mc
		var hx := clampf(center.x - hw * 0.5, 4.0, maxf(vp.x - hw - 4.0, 4.0))
		var hy := clampf(center.y - hh * 0.5, maxf(4.0, _hud_top_bar_bottom() + 2.0), maxf(vp.y - hh - 4.0, 4.0))
		hs.position = Vector2(hx, hy)
		hs.size = Vector2(hw, hh)


func _visible_modal_count() -> int:
	var n := 0
	for w in get_tree().root.find_children("*", "AcceptDialog", true, false):
		if (w as AcceptDialog).visible:
			n += 1
	return n


func _update_sel_and_icon_probes() -> void:
	var merges: Array = _sel_targets.get("merges", [])
	var warn := 0
	for mm in merges:
		if mm is Dictionary and bool((mm as Dictionary).get("loses_star", false)):
			warn += 1
	var hot_vis := 0
	for hv in _hotspots.values():
		if hv is Control and is_instance_valid(hv) and (hv as Control).visible:
			hot_vis += 1
	var ground_txt := "sel=0 on=0 act_left=0 move=0 swap=0 merge=0 merge_warn=0 active=0 overlap=0 gold=0 dashed=0 arrows=0 converge=0 crosshair=0 warn_ring=0"
	if _planning_scene != null and is_instance_valid(_planning_scene) and _planning_scene.has_method("building_selection_text"):
		ground_txt = String(_planning_scene.call("building_selection_text"))
	selection_probe = "sel=%d id=%d act=%d move=%d swap=%d merge=%d warn=%d active=%d overlap=%d hot=%d modal=%d | %s" % [
		_sel_bld_from, _sel_bld_id, int(_sel_targets.get("actions_left", 0)),
		(_sel_targets.get("moves", []) as Array).size(),
		(_sel_targets.get("swaps", []) as Array).size(),
		merges.size(), warn,
		(_sel_targets.get("active", []) as Array).size(),
		(_sel_targets.get("overlap", []) as Array).size(),
		hot_vis, _visible_modal_count(), ground_txt,
	]
	var shown_grids := 0
	var briefs: Array[String] = []
	for gk in _tile_grids.keys():
		var g: Control = _tile_grids[gk]
		if g != null and is_instance_valid(g) and g.visible and int(g.get("total_count")) > 0:
			shown_grids += 1
			briefs.append("%d:%d" % [int(gk), int(g.get("total_count"))])
	tile_icon_probe = "grids=%d shown=%d totals=%s" % [_tile_grids.size(), shown_grids, ",".join(briefs)]
	if _tile_grids.has(_icon_focus_tile):
		var fg: Control = _tile_grids[_icon_focus_tile]
		tile_icon_detail = String(fg.call("probe")) if fg != null and is_instance_valid(fg) else ""
	else:
		tile_icon_detail = ""

	var hids: Array[String] = []
	for hraw in (_state.get("hand", []) as Array):
		hids.append(str(hraw))
	hids.sort()
	hand_ids_probe = ",".join(hids)
	var tb_parts: Array[String] = []
	var tv_parts: Array[String] = []
	for e2 in all_data_list():
		if not (e2 is Dictionary):
			continue
		var ed2: Dictionary = e2
		var tt := int(ed2.get("tile", 0))
		var tc := int(ed2.get("tile_bound_count", 0))
		if tc > 0:
			tb_parts.append("t%d=%d" % [tt, tc])
		var sids: Array[String] = []
		for vv3 in (ed2.get("strategy_views", []) as Array):
			sids.append(str((vv3 as Dictionary).get("strategy_id", "")))
		if sids.size() > 0:
			tv_parts.append("t%d:%s" % [tt, ",".join(sids)])
	tile_bound_probe = ",".join(tb_parts) if tb_parts.size() > 0 else "none"
	tile_views_probe = "|".join(tv_parts) if tv_parts.size() > 0 else "none"


func all_data_list() -> Array:
	if _handle == 0 or _mdl == null:
		return []
	return _mdl.call("CampaignAllTileStrategies", _handle)


# 自检 / 截图内部夹具钩子（只写当前测试会话内存，绝不碰正式 JSON）
func debug_select_building(tile: int) -> bool:
	return _select_building(tile, true)


func debug_clear_building_selection() -> bool:
	_clear_building_selection()
	return true


func debug_add_tile_strategy(tile: int, strategy_id: String, star: int, turns: int, uses: int, label_text: String = "") -> bool:
	if _handle == 0 or _mdl == null:
		return false
	var res: Dictionary = _mdl.call("CampaignDebugAddTileStrategy", _handle, tile, strategy_id, star, turns, uses, label_text)
	_refresh(true)
	_refresh_selection_state()
	return bool(res.get("ok", false))


func debug_remove_tile_strategy(instance_id: int) -> bool:
	if _handle == 0 or _mdl == null:
		return false
	var res: Dictionary = _mdl.call("CampaignDebugRemoveTileStrategy", _handle, instance_id)
	_refresh(true)
	return bool(res.get("ok", false))


func debug_register_test_strategy(entry: Dictionary) -> bool:
	if _handle == 0 or _mdl == null:
		return false
	var res: Dictionary = _mdl.call("CampaignDebugRegisterTestStrategy", _handle, entry)
	_refresh(true)
	return bool(res.get("ok", false))


func debug_add_active_action(building_def_id: String, action: Dictionary) -> bool:
	if _handle == 0 or _mdl == null:
		return false
	var res: Dictionary = _mdl.call("CampaignDebugAddActiveAction", _handle, building_def_id, action)
	_refresh(true)
	_refresh_selection_state()
	return bool(res.get("ok", false))


func active_hotspot_center(tile: int) -> Vector2:
	if _planning_scene != null and _planning_scene.has_method("selection_marker_screen_pos"):
		return _planning_scene.call("selection_marker_screen_pos", tile, bool(_sel_targets.get("overlap", []).has(tile)))
	return Vector2(-1.0, -1.0)


func active_hotspot_rect(tile: int) -> Rect2:
	if _hotspots.has(tile):
		var hs: Control = _hotspots[tile]
		if hs != null and is_instance_valid(hs):
			return hs.get_global_rect()
	return Rect2()


func icon_grid_rect(tile: int) -> Rect2:
	if _tile_grids.has(tile):
		var g: Control = _tile_grids[tile]
		if g != null and is_instance_valid(g):
			return g.get_global_rect()
	return Rect2()


## 截图/展示用：收起选中建筑的详情浮窗与悬停提示，把指针移到非棋盘区，保留建筑选中与全部目标高亮。
func debug_selection_clean_view() -> bool:
	_close_inspector()
	_close_tooltips(true)
	_mouse_pos = Vector2(24.0, 980.0)
	_hover_tile_id = 0
	_hover_timer = 0.0
	_refresh_selection_state()
	return true


func debug_focus_icon_tile(tile: int) -> bool:
	_icon_focus_tile = tile
	_sync_tile_overlays()
	_update_sel_and_icon_probes()
	return true


func icon_grid_report(tile: int) -> String:
	if _tile_grids.has(tile):
		return String((_tile_grids[tile] as Control).call("probe"))
	return ""


func tile_tooltip_info(tile: int) -> Dictionary:
	return tile_chain_payload(tile)


# ===========================================================================
# 战斗期单体聚焦（BATON_7）：鼠标下是哪一名单兵/塔 → MiniInfoCard + 旁侧详述
# ===========================================================================
## 只在不拖牌、不和说明面板抢指针时拾取；拾取用 Model 的 BattlePickWorld（side=-1 = 不限阵营）。
func _update_battle_focus(delta: float) -> void:
	if _active_scene != "battle" or phase_name != "battle" or _switching or _handle == 0 or _card_busy():
		_focus_candidate = -1
		_focus_unit = -1
		return
	if _tooltip != null and is_instance_valid(_tooltip) and bool(_tooltip.call("is_open")):
		if bool(_tooltip.call("pointer_in_hot")):
			return
		if String(_tooltip.call("current_source")) == "battle":
			# 已经开着的单体聚焦交给宽限关闭；指针移到别的实体上才换人
			pass
	# 指针位置优先读说明引擎自己记的那一份：Control 吃掉 unhandled_input 时 _mouse_pos 会停旧值。
	var pos := _mouse_pos
	if _tooltip != null and is_instance_valid(_tooltip):
		var mp: Vector2 = _tooltip.call("mouse_position")
		if mp.x > 0.0 or mp.y > 0.0:
			pos = mp
	if pos.x <= 0.0 and pos.y <= 0.0:
		return
	# 先用屏幕空间最近邻（与血条同一个 unproject，塔/单位都成立），再退回地面拾取。
	# 单兵在延迟期间会移动，鼠标留在起始热区时沿用最初指向的实体。
	if _focus_candidate > 0 and pos.distance_to(_focus_origin) <= Juice.tt_bridge_px():
		_focus_elapsed += delta
		if _focus_elapsed >= _hover_delay:
			if not _show_focus_for(_focus_candidate):
				_focus_candidate = -1
		return
	var id := _pick_unit_screen(pos)
	if id <= 0:
		var g := ground_at_screen(pos)
		id = int(_mdl.call("BattlePickWorld", _handle, g.x, g.z, -1, 1.1))
	if id <= 0:
		_focus_candidate = -1
		_focus_unit = -1
		return
	_focus_candidate = id
	_focus_origin = pos
	_focus_elapsed = 0.0


func _show_focus_for(unit_id: int) -> bool:
	var row := _unit_row(unit_id)
	if row.is_empty() or not bool(row.get("alive", true)):
		return false
	var anchor := _focus_anchor(row)
	if unit_id == _focus_candidate and anchor.has_area():
		anchor = anchor.merge(Rect2(_focus_origin - Vector2.ONE, Vector2.ONE * 2.0))
	if anchor.size.x <= 0.0:
		return false
	var uid := String(row.get("unit_id", ""))
	var def: Dictionary = _unit_defs.get(uid, {})
	var star := maxi(int(row.get("star", 1)), 1)
	var hp := int(row.get("hp", 0))
	var hp_max := maxi(int(row.get("max_hp", 1)), 1)
	var atk := int(round(float(row.get("attack_value", 0.0))))
	var armor := float(row.get("armor_value", 0.0))
	var is_tower := bool(row.get("is_tower", false))
	var vars := _unit_card_vars(uid, star)
	var card := {
		"mode": "combat",
		"id": uid,
		"name_key": "unit." + uid,
		"name": String(row.get("display_name", uid)),
		"name_vars": vars,
		"icon": String(def.get("icon_path", "")),
		"star": star,
		"count": 0,
		"hp": hp,
		"hp_max": hp_max,
		"atk": atk,
		"armor": armor,
		# BATON_D：增益绿 / 削减红的比较基准（裸值；不算任何状态）。
		"atk_base": float(row.get("base_attack_value", atk)),
		"armor_base": float(row.get("base_armor_value", armor)),
		# BATON_D：攻速（次/秒，1 位小数）——Model 的 AttacksPerSecond 唯一实现。
		"aspd": float(row.get("attack_speed", 0.0)),
		"aspd_base": float(row.get("base_attack_speed", 0.0)),
		"statuses": row.get("statuses", []),
		"status_meta": _status_meta,
		# BATON_E：单位专属控制/皮相状态 + 禁魔领域（情报卡第二段 / 隐藏本体段）
		"control_statuses": row.get("control_statuses", []),
		"status_immune": bool(row.get("status_immune", false)),
		"control_text": String(row.get("control_text", "-")),
		"pop": _unit_pop_weight(row),
		"is_tower": is_tower,
		"desc_key": "unit." + uid + ".desc",
		"detail_lines": [],
	}
	var lines: Array = []
	lines.append(I18n.t("tooltip.focus.stats", {"hp": hp, "max": hp_max, "atk": atk, "armor": armor}))
	lines.append(I18n.t("tooltip.focus.aspd", {"n": "%.1f" % float(card.get("aspd", 0.0))}))
	lines.append(I18n.t("tooltip.focus.tower") if is_tower else I18n.t("tooltip.focus.unit"))
	var statuses: Array = row.get("statuses", [])
	if statuses.is_empty():
		lines.append(I18n.t("tooltip.focus.no_status"))
	else:
		for raw in statuses:
			var st: Dictionary = raw
			var sid := String(st.get("id", ""))
			var n := int(st.get("stacks", 1))
			var meta: Dictionary = _status_meta.get(sid, {})
			var nm := String(meta.get("name", sid))
			lines.append("%s ×%d" % [nm, n] if n > 1 else nm)
	var detail := {
		"title_key": "unit." + uid,
		"title": String(row.get("display_name", uid)),
		"desc_key": "unit." + uid + ".desc",
		"desc_vars": vars,
		"lines": lines,
	}
	if _hud == null or not is_instance_valid(_hud):
		return false
	_hud.call("show_battle_focus", card, detail, anchor)
	_focus_unit = unit_id
	focus_card_probe = "id=%s star=%d pop=%d tower=%d" % [
		uid, star, int(card.get("pop", 0)), 1 if is_tower else 0]
	return true


## 屏幕空间最近邻：指针离哪名单兵/塔的头顶锚点最近（阈值按视口等比，40px @1080）。
## 与 单位血条.gd 用同一个 unproject_position，不新增规则，只做表现层命中。
func _pick_unit_screen(pos: Vector2) -> int:
	var cam := _active_camera()
	if cam == null:
		return -1
	var limit := 46.0 * maxf(get_viewport().get_visible_rect().size.y / 1080.0, 0.6)
	var best := -1
	var best_d := limit
	for raw in _view.get("units", []):
		var row: Dictionary = raw
		if not bool(row.get("alive", true)):
			continue
		var wp := Vector3(float(row.get("x", 0.0)), 0.8, float(row.get("z", 0.0)))
		if cam.is_position_behind(wp):
			continue
		var sp := cam.unproject_position(wp)
		var d := sp.distance_to(pos)
		if d < best_d:
			best_d = d
			best = int(row.get("id", -1))
	return best


func _unit_row(unit_id: int) -> Dictionary:
	for raw in _view.get("units", []):
		var row: Dictionary = raw
		if int(row.get("id", -1)) == unit_id:
			return row
	return {}


## 单位世界坐标 → 屏幕热区（以脚下为锚，外扩到身高；镜头背后直接放弃）。
func _focus_anchor(row: Dictionary) -> Rect2:
	var cam := _active_camera()
	if cam == null:
		return Rect2()
	var wp := Vector3(float(row.get("x", 0.0)), 0.9, float(row.get("z", 0.0)))
	if cam.is_position_behind(wp):
		return Rect2()
	var sp := cam.unproject_position(wp)
	return Rect2(sp - Vector2(34.0, 46.0), Vector2(68.0, 92.0))


func _close_tooltips(immediate: bool = true) -> void:
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("close_tooltips"):
		_hud.call("close_tooltips", immediate)
	_chain_tile = 0
	_focus_candidate = -1
	_focus_unit = -1


## BATON_05A：阶段/场景转场开始的**强制清场**（唯一入口）：
##   · 棋盘格详情 / 连环悬浮说明 / 施法提示 / 合法格高亮 / 建筑与蓝图拖动全部立刻收起；
##   · 敌人本体栏所有意图气泡、浮动跳字、累积数字、悬停链强制隐藏并暂时压制；
##   · HUD 的废除选择条 / 牌堆检视 / 飘字 / 格子详情同步清空；
##   · 引擎自带 tooltip（PopupPanel）一并收起 —— 绝不把旧悬停卡带进新场景。
func force_clear_popups() -> void:
	if _transition != null and is_instance_valid(_transition) and _transition.has_method("dismiss_system_tooltips"):
		_transition.call("dismiss_system_tooltips")
	_close_tooltips(true)
	_clear_tile_detail()
	_reset_building_drag()
	cancel_arm()
	cancel_selected_card()
	set_aim_tile(0, "none")
	_clear_aim()
	_selected.clear()
	_selected_tile = 0
	if _enemy_bar != null and is_instance_valid(_enemy_bar) and _enemy_bar.has_method("force_clear_popups"):
		_enemy_bar.call("force_clear_popups")
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("force_clear_popups"):
		_hud.call("force_clear_popups")


func _card_busy() -> bool:
	if armed_card != "":
		return true
	# 建筑拖动期间同样不许格子浮窗抢戏（拖动结束立刻恢复）。
	if _bld_drag_from > 0:
		return true
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("is_card_busy"):
		if bool(_hud.call("is_card_busy")):
			return true
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("is_modal_open"):
		return bool(_hud.call("is_modal_open"))
	return false


## 牌堆检视（**只读**）：kind = draw / discard / exhaust。
## 桥按稳定展示序排好抽牌堆（防剧透），这里只做转发，不碰任何牌堆状态。
func pile_cards(kind: String) -> Dictionary:
	if _handle == 0 or _mdl == null:
		return {"ok": false}
	var data: Dictionary = _mdl.call("CampaignPiles", _handle)
	if not bool(data.get("ok", false)):
		return {"ok": false}
	var key := "draw"
	match kind:
		"discard":
			key = "discard"
		"exhaust":
			key = "exhaust"
	return {
		"ok": true,
		"kind": kind,
		"rows": data.get(key, []),
		"shuffled": kind == "draw" and bool(data.get("draw_shuffled", false)),
	}


## 截图钩子：往手牌里发一张指定定义的牌（奖励池里的 general / power 样例也能进手牌）。
func debug_grant_card(card_id: String) -> bool:
	if _handle == 0 or _mdl == null:
		return false
	var res: Dictionary = _mdl.call("CampaignDebugGrantCard", _handle, card_id)
	if not bool(res.get("ok", false)):
		return false
	_state = _mdl.call("CampaignInfo", _handle)
	_hand_sig_reset()
	_refresh(true)
	text_probes()
	return true


## CAMP_REFORGE_05A 截图/自检钩子：发一张带附魔的牌（回响 / 活力…），只改这张手牌实例的快照。
## 正式玩法的附魔只来自营火锻造 / 事件 / 奖励；这里只为隔离截图与自检构造合法输入。
func debug_grant_enchanted(card_id: String, enchant_effect: String, value: int = 1) -> bool:
	if _handle == 0 or _mdl == null:
		return false
	var res: Dictionary = _mdl.call("CampaignDebugGrantEnchantedCard", _handle, card_id, enchant_effect, value)
	if not bool(res.get("ok", false)):
		return false
	_state = _mdl.call("CampaignInfo", _handle)
	_hand_sig_reset()
	_refresh(true)
	text_probes()
	return true


## CAMP_REFORGE_05A 截图/自检钩子：按正式数据结构临时造一张生产命令牌（count=0，只在内存里）。
## 只为拍"人数不足替换 / 指定追加"这类正式卡池还没有的演示；不写磁盘、不进牌堆。
func debug_grant_production(mode: String, unit_id: String, count: int) -> bool:
	if _handle == 0 or _mdl == null:
		return false
	var res: Dictionary = _mdl.call("CampaignDebugGrantProductionCard", _handle, mode, unit_id, count)
	if not bool(res.get("ok", false)):
		return false
	_state = _mdl.call("CampaignInfo", _handle)
	_hand_sig_reset()
	_refresh(true)
	text_probes()
	return true


## KNIGHT_01 截图/自检钩子：把"按兵种 id 的运行时探针"切到指定兵种并立刻回读。
## 只读，不改战场、不下命令；正式玩法永远不调它。
func set_probe_unit(uid: String) -> String:
	probe_unit_id = uid
	if _active_scene == "battle" and _battle_scene != null and is_instance_valid(_battle_scene):
		unit_probe = String(_battle_scene.call("unit_kind_text", uid))
	elif _active_scene == "planning" and _planning_scene != null and is_instance_valid(_planning_scene):
		unit_probe = String(_planning_scene.call("unit_kind_text", uid))
	return unit_probe


## BATON_9 截图钩子：给玩家/敌人本体挂一条 StS 状态（strength / weak / vulnerable …），
## 立刻刷新 HUD、敌人舞台与战场单位的头顶图标。正式玩法不会调它。
func debug_sts_preview(owner: String, status_id: String, stacks: int = 2) -> bool:
	if _handle == 0 or _mdl == null:
		return false
	var res: Dictionary = _mdl.call("CampaignDebugStatus", _handle, owner, status_id, stacks)
	if not bool(res.get("ok", false)):
		return false
	_state = _mdl.call("CampaignInfo", _handle)
	_view = _mdl.call("BattleSnapshot", _handle)
	_refresh(true)
	text_probes()
	return true


## 截图钩子：弹一条指定拒绝码的飘字（真实表现链：ActionToast + CP 闪红）。
func debug_show_reject(code: String) -> bool:
	if _hud == null or not is_instance_valid(_hud) or not _hud.has_method("debug_reject"):
		return false
	_hud.call("debug_reject", code)
	text_probes()
	return true


## 截图钩子（Baton G-2）：强制本场舞台变体（`hills_sunny` / `hills_pass` /
## `hills_ruins` / `hills_overcast`）。必须在开战（_enter_battle_scene）之前调用；
## 空串 = 恢复"按节点类型自动路由"。只挑 .tres，不碰任何规则/数值。
func debug_force_stage_variant(variant_id: String) -> bool:
	var want := variant_id.strip_edges()
	if want.is_empty():
		_debug_variant = ""
		return true
	if not StageVariantLib.has_variant(want):
		return false
	_debug_variant = want
	return true


## 当前舞台变体读数（截图/自检读运行时真值）。
## 返回 `variant=hills_sunny` 或 `variant=`（还没进战斗场景）。
func stage_text() -> String:
	if _battle_scene == null or not is_instance_valid(_battle_scene):
		return "variant=%s" % _debug_variant
	return "variant=%s" % String(_battle_scene.call("stage_variant_id"))


## 战斗舞台探针（地形 + 机位两行合一）：截图/自检只读这一处。
func stage_full_report() -> String:
	if _battle_scene == null or not is_instance_valid(_battle_scene):
		return "stage=0"
	return "%s | %s" % [String(_battle_scene.call("stage_report")),
		String(_battle_scene.call("camera_probe"))]


## 截图钩子：立刻收起牌堆检视弹窗（等价于按 Esc / 点遮罩 / 点关闭按钮）。
func debug_close_pile_viewer() -> bool:
	if _hud == null or not is_instance_valid(_hud) or not _hud.has_method("close_pile_viewer"):
		return false
	var ok := bool(_hud.call("close_pile_viewer"))
	_refresh(true)
	text_probes()
	return ok


# ===========================================================================
# 阶段切换（唯一入口）
# ===========================================================================
## 收牌最长时间：超过它无论 HUD 有没有回执都强行换场（防御"await 挂死"）
const CLOSE_WATCHDOG := 1.6


## HUD 的【结束规划】按钮只调这一个（= 请求收牌 → 收完再换场）。
func request_end_planning() -> void:
	begin_execution()


## 规划 → 战斗。**两段式**（2026-11-29 第 7 棒）：
## ① 立刻锁死规划：`phase_name = "battle"` + `_switching = true`，HUD 收到这次刷新后
##    开始把手牌一张张飞进弃牌堆（玩家看到的是"牌在收"）；
## ② HUD 等**所有牌落定 + 0.10s 拍**后回调 `confirm_end_planning()`，这时才压幕布换场。
## 不变式：幕布绝不会在还有牌飞在半空时压下来；空手走短拍，不会卡住。
func begin_execution() -> bool:
	if _handle == 0 or phase_name != "planning" or _switching or _closing:
		return false
	_reset_building_drag()
	cancel_arm()
	cancel_selected_card()
	set_aim_tile(0, "none")
	force_clear_popups()
	AudioManager.cue("battle_horn_start")
	AudioManager.transition("BATTLE_CLASH")
	phase_name = "battle"
	round_kind = "battle"
	status_text = ""
	_closing = true
	_close_watchdog = CLOSE_WATCHDOG
	_switching = true
	_refresh(true)
	# 没有 HUD（纯逻辑测试 / 无头推演）时没人接"收牌"这活，直接开门
	if _hud == null or not is_instance_valid(_hud) or not _hud.has_method("begin_end_planning"):
		confirm_end_planning()
	return true


## HUD 回执：手牌已经全部落进弃牌堆（或本来就是空手），现在才真正换场。
## 幂等：`_closing` 一置 false，重复回执 / 兜底秒表都变成空操作。
func confirm_end_planning() -> void:
	if not _closing:
		return
	_closing = false
	_close_watchdog = 0.0
	if _handle == 0:
		_switching = false
		return
	_switching = false
	_play_transition(func() -> void: _swap_to_battle())


## 收牌阶段的兜底推进（`_process` 里每帧调）：兜底秒表归零就强行确认。
func _tick_closing(delta: float) -> void:
	if not _closing:
		return
	_close_watchdog -= delta
	if _close_watchdog <= 0.0:
		push_warning("[battle] discard hand timeout, forcing scene switch")
		confirm_end_planning()


func _swap_to_battle() -> void:
	_close_tooltips(true)
	if _handle == 0:
		_switching = false
		return
	_mdl.call("CampaignEndPlanning", _handle)
	_mdl.call("CampaignBeginRound", _handle)
	_state = _mdl.call("CampaignInfo", _handle)
	_view = _mdl.call("BattleSnapshot", _handle)
	round_index = int(_state.get("round_index", 0))
	phase_left = _round_seconds
	battle_phase = String(_view.get("phase", ""))
	countdown_step = int(_view.get("countdown_step", 0))
	# 进战斗不继承规划期的选中（否则倒计时画面会挂着一块信息面板）
	_selected.clear()
	_selected_tile = 0
	_reset_reforge07_probe()
	_enter_battle_scene()
	_switching = false
	_play_intent_fx()
	_refresh(true)
	# BATON_F_FIX2：升星白闪必须等**双方最后一名入场单位完全落地**后才统一起闪（绝不提前）。
	# 2026-12-13 BATON_H1：巡礼期间敌方被扣在半空，门禁改成"我方落地即闪"，
	# 由巡礼段 1 结束的回调触发；没有巡礼时仍走原来的双方落地门禁。
	if _battle_intro_active():
		star_flash_probe = "n=0 wait=intro"
	else:
		_arm_star_flash_after_landing()


## BATON_F_FIX2：落地门禁 —— 非阻塞地等 `all_units_landed`，落地瞬间再整军齐闪。
## 为什么不能立刻闪：`_refresh` 刚把单位交给单兵层时它们还在 7.2 米高空做错峰空降，
## 此时起闪等于"人还在天上就过曝"，而且 2.5s 呼吸会被落地压扁打断。
## 计时器全部 ignore_time_scale：倒计时 3 秒 / 顿帧 / 倍速都不影响这条门禁的判定。
func _arm_star_flash_after_landing() -> void:
	star_flash_probe = "n=0 wait=1"
	if _initial_units_all_landed():
		_trigger_star_flash_wave()
		return
	var waited := 0.0
	while waited < 4.0:
		await get_tree().create_timer(0.03, true, false, true).timeout
		waited += 0.03
		if phase_name != "battle":
			return
		if _initial_units_all_landed():
			break
	_trigger_star_flash_wave()


## 本场入场单位是否全部落地。没有单位 / 没有战斗场景 → 直接放行（没有可闪的东西）。
func _initial_units_all_landed() -> bool:
	if _battle_scene == null or not is_instance_valid(_battle_scene):
		return true
	if (_view.get("units", []) as Array).is_empty():
		return true
	if not _battle_scene.has_method("all_units_landed"):
		return true
	return bool(_battle_scene.call("all_units_landed"))


## BATON_B：整军齐闪的触发口。2★/3★ 才闪，1★ 不闪；错峰由 juice_config 给。
func _trigger_star_flash_wave() -> void:
	if _battle_scene == null or not is_instance_valid(_battle_scene):
		star_flash_probe = "n=0"
		return
	if not _battle_scene.has_method("flash_starred_units"):
		star_flash_probe = "n=0"
		return
	var n := int(_battle_scene.call("flash_starred_units", Juice.star_flash_unit_stagger()))
	star_flash_probe = "n=%d wait=0" % n
## 本轮打完：结算 → 胜负就进 result；有分伤草稿就进 DamageAllocation；否则回规划重打。
## BATON_11：`animate=true` 时先播"幸存者原地化光团"（胜）或"敌方光团反击玩家头像"（败），
## 演完才进分伤 / 回规划；`animate=false` 是调试快进路径（不演过渡，直接换态）。
var _skip_in_progress := false
var hand_dock_probe := ""
var skip_count := 0
var tower_visual_samples := 0
var tower_visual_pos := 0.0
var tower_visual_yaw := 0.0


func can_start_card_drag() -> bool:
	return phase_name == "planning" and not _closing and not _switching and _handle > 0 and bool(_mdl.call("StartCardDrag", _handle))


func skip_battle() -> void:
	if _skip_in_progress or _switching or phase_name != "battle" or battle_phase not in ["formation_countdown", "combat_active"]:
		return
	_skip_in_progress = true
	var final: Dictionary = _mdl.call("FastForwardBattle", _handle)
	if bool(final.get("ok", false)):
		skip_count += 1
		AudioManager.cue("skip_battle_whoosh")
		_view = final
		battle_phase = final.phase
		_selected.clear()
		if _battle_intro_active():
			_battle_scene.call("skip_intro")
		_battle_scene.get("units").call("reconcile_final", final)
		_finish_round(true, true)
	_skip_in_progress = false


func _finish_round(animate: bool = true, settled: bool = false) -> void:
	if _switching:
		return
	_switching = true
	# 清场之前先把双方的屏幕位置与幸存者数抓下来 —— 光团要从"他们站的地方"升起来。
	# （Model 清场后 `_view.units` 会被抹空，所以这两个数必须在 CampaignSettleRound 之前取。）
	_pending_orb_points = _survivor_screen_points()
	# BATON_I-1：幸存我方战斗单位的**唯一名册**（Model 快照，清场前定格）。
	_capture_settle_roster()
	var player_survivors := _survivor_unit_count(0)
	var loss_points := _enemy_raid_screen_points()
	var loss_hp_before := float(_view.get("player_hp", 0.0))
	var player_holds := _alive_entity_count(0) > 0
	var loss_wave := (not player_holds) and not loss_points.is_empty()
	# 结算前把现役记录全部标成"结算保留"：Model 清场后不再触发倒地/淡出。
	if _battle_scene != null and is_instance_valid(_battle_scene):
		_battle_scene.call("hold_on_settle")
	# 快进接口已经完成结算，只借清场前的最后一帧做演出。
	if not settled:
		_mdl.call("CampaignSettleRound", _handle)
	_state = _mdl.call("CampaignInfo", _handle)
	_view = _mdl.call("BattleSnapshot", _handle)
	round_kind = "done"
	phase_left = 0.0
	var outcome := String(_state.get("outcome", ""))
	var alloc: Dictionary = _state.get("allocation", {})
	if animate and loss_wave:
		# 我方连人带塔被清光、敌方还有非塔幸存者：先演对称反击，绝不静默扣血。
		_start_loss_raid(loss_points, loss_hp_before)
		return
	if animate and bool(alloc.get("pending", false)) and not _alloc_entered \
			and player_survivors > 0:
		_alloc_entered = true
		_start_win_morph()
		return
	if outcome != "":
		_switching = false
		_enter_result()
		return
	if bool(alloc.get("pending", false)) and not _alloc_entered:
		_alloc_entered = true
		_switching = false
		_enter_allocation()
		return
	_switching = false
	if bool(_state.get("last_round_draw", false)):
		# BATON_E：60 秒僵持平局 —— 0 光点 / 0 本体血，不结束远征；播清晰平局横幅后回规划。
		status_text = I18n.t("battle.phase.draw_tip")
		if _hud != null and is_instance_valid(_hud) and _hud.has_method("show_draw_banner"):
			_hud.call("show_draw_banner", int(_state.get("round_index", 0)) + 1)
		draw_rounds += 1
		_refresh(true)
		_play_transition(func() -> void: _swap_to_planning())
		return
	status_text = I18n.t("battle.round.next", {"n": int(_state.get("round_index", 0)) + 1})
	_refresh(true)
	_play_transition(func() -> void: _swap_to_planning())


## 胜方：幸存非塔单兵原地化光团（3D 冻结/收缩/渐隐 + UI 光团同步浮现），
## 过渡结束后才把分伤界面铺开（光团不重新生成，避免"消失再出现"）。
## 状态 1+2（我方胜利）：VICTORY_HOLD 原地站稳聚光 → TARGET_SELECT 双模选敌。
## **绝不**在战斗结束瞬间对幸存者播死亡动画 / 隐藏模型 / 直接爆光点：
##   3D 层保留完整实体 + 挂暖金聚光；UI 层只在每个幸存者脚下画「待命标记」。
## 玩家点【确认轰击】后才进状态 3（`_confirm_allocation` → `_launch_volley`）。
func _start_win_morph() -> void:
	_settling_morph = true
	_settle_side = 0
	settle_stage = "victory_hold"
	phase_name = "allocation"
	_alloc_striking = false
	_alloc_auto_armed = false
	_unit_target.clear()
	_ascend_origin.clear()
	# BATON_I-1：名册已在 `_finish_round` 里从 Model 快照定格，这里**绝不重抓**（此时已清场）。
	if _settle_units.is_empty():
		_capture_settle_roster()
	wave_index = 1
	status_text = ""
	var hold := Juice.settlement_ascend_duration_sec()
	# 3D：保留完整模型 + 原地暖金聚光（绝不倒地 / 绝不收缩隐藏）
	if _battle_scene != null and is_instance_valid(_battle_scene):
		_battle_scene.call("begin_settle_morph", 0, true, hold)
		_battle_scene.call("set_settle_color", 0, Juice.settlement_gold_color())
	# UI：战场活体士兵的待命标记（脚底光圈 + pop_weight 小点），**不是光团**
	_spawn_settle_marks(0, true)
	_pending_orb_points = []
	var total := _units_total_weight()
	orb_morph_probe = "phase=morph stage=victory_hold orbs=%d units=%d dur=%.2f" % [
		total, _settle_units.size(), hold]
	_refresh(true)
	_switching = false
	await get_tree().create_timer(maxf(hold, 0.001), true, false, true).timeout
	while _debug_morph_hold:
		await get_tree().create_timer(0.1, true, false, true).timeout
	_settling_morph = false
	if settle_stage == "victory_hold":
		settle_stage = "target_select"
	_refresh(true)


## 截图/自检钩子：把化光过渡停在当前帧（模型仍在、光团已浮现），直到 release。
func debug_hold_morph() -> bool:
	if not _settling_morph or _battle_scene == null or not is_instance_valid(_battle_scene):
		return false
	_debug_morph_hold = true
	_battle_scene.call("debug_pause_morph")
	return true


func debug_release_morph() -> void:
	_debug_morph_hold = false
	if _battle_scene != null and is_instance_valid(_battle_scene):
		_battle_scene.call("debug_resume_morph")


## 败方：敌方幸存非塔单位化身暗红光团 → 蓄力 → 错峰拖尾弧线飞撞左上角玩家头像。
## 每颗命中由 HUD 演（抖动/闪红/粒子/大号红字/血条实时扣减）；全部撞完停顿后
## 再切下一轮规划（若血量归零则进入战败结算）。
## 敌方胜利（状态 1 的对称分支）：敌方幸存非塔单位原地暗红聚光待命
## `enemy_settle_anticipation_sec`（默认 0.55s）→ 自动锁定左上角玩家头像 →
## 走与胜利完全对称的「升空 → 化光 → 连珠」。
func _start_loss_raid(points: Array, hp_before: float) -> void:
	_loss_active = true
	_loss_hits = 0
	_loss_total = _sum_counts(points)
	_loss_hp_from = hp_before
	_loss_hp_to = float(_view.get("player_hp", 0.0))
	settle_stage = "victory_hold"
	_settle_side = 1
	_settle_units.clear()
	_unit_target.clear()
	_ascend_origin.clear()
	wave_index = 1
	var dur := Juice.settle_orb_emerge_duration()
	# 3D：敌方幸存者原地保留 + 暗红聚光（绝不倒地 / 绝不立刻爆光点）。
	if _battle_scene != null and is_instance_valid(_battle_scene):
		_battle_scene.call("begin_settle_morph", 1, false, dur)
		_battle_scene.call("set_settle_color", 1, Juice.settlement_raid_color())
	_spawn_settle_marks(1, false)
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("set_hp_preview"):
		_hud.call("set_hp_preview", hp_before)
	loss_raid_probe = "state=charge stage=victory_hold orbs=%d hits=0/%d hp=%.0f->%.0f" % [
		points.size(), _loss_total, _loss_hp_from, _loss_hp_to]
	orb_morph_probe = "phase=morph stage=victory_hold_raid orbs=%d units=%d" % [
		_units_total_weight(), _settle_units.size()]
	_refresh(true)
	await get_tree().create_timer(Juice.settlement_enemy_settle_anticipation_sec(),
		true, false, true).timeout
	if settle_stage != "victory_hold" or _settle_side != 1:
		return
	loss_raid_probe = "state=raid stage=ascend orbs=%d hits=0/%d hp=%.0f->%.0f" % [
		points.size(), _loss_total, _loss_hp_from, _loss_hp_to]
	_refresh(true)
	_launch_volley([], 1)


## 一颗暗红光团命中玩家头像：预览血量 -1 + 头像完整受击反馈。
func _on_loss_orb_hit(n: int) -> void:
	if not _loss_active:
		return
	AudioManager.cue("orb_impact_hit")
	_loss_hits = n
	var hp_now := maxf(_loss_hp_from - float(n), _loss_hp_to)
	if _hud != null and is_instance_valid(_hud):
		if _hud.has_method("set_hp_preview"):
			_hud.call("set_hp_preview", hp_now)
		if _hud.has_method("player_avatar_hit_fx"):
			_hud.call("player_avatar_hit_fx", 1)
		if hp_now <= 0.0 and not _player_shattered_this_round:
			_player_shattered_this_round = true
			if _hud.has_method("player_avatar_shatter"):
				_hud.call("player_avatar_shatter")
			AudioManager.cue("enemy_entity_kill")
	loss_raid_probe = "state=raid orbs=%d hits=%d/%d hp=%.0f->%.0f shatter=%d" % [
		_loss_total, _loss_hits, _loss_total, hp_now, _loss_hp_to,
		1 if _player_shattered_this_round else 0]
	_refresh(true)


## 全部暗红光团撞完 + settle 停顿：回到规划，或（血量归零）进入战败结算。
func _on_loss_raid_done() -> void:
	_loss_active = false
	settle_stage = "complete"
	if _orb_layer != null and is_instance_valid(_orb_layer):
		_orb_layer.call("clear")
	loss_raid_probe = "state=done hits=%d/%d hp=%.0f->%.0f shatter=%d" % [
		_loss_hits, _loss_total, _loss_hp_from, _loss_hp_to,
		1 if _player_shattered_this_round else 0]
	# BATON_2：光团结算完 + 退场演出结束，停顿 settle_end_pause_sec 再收尾（干净收场）。
	await get_tree().create_timer(Juice.settlement_end_pause_sec(), true, false, true).timeout
	_switching = false
	var lethal := String(_state.get("outcome", "")) != "" \
		or float(_view.get("player_hp", 0.0)) <= 0.0
	if lethal:
		if not _player_shattered_this_round and _hud != null and is_instance_valid(_hud) \
				and _hud.has_method("player_avatar_shatter"):
			_player_shattered_this_round = true
			_hud.call("player_avatar_shatter")
		if _player_shattered_this_round:
			await get_tree().create_timer(Juice.settle_enemy_defeat_hold_sec(),
				true, false, true).timeout
		if _battle_scene != null and is_instance_valid(_battle_scene):
			_battle_scene.call("end_settle_hold", Juice.settle_unit_clear_fade_sec())
		_player_shattered_this_round = false
		if _hud != null and is_instance_valid(_hud) and _hud.has_method("clear_hp_preview"):
			_hud.call("clear_hp_preview")
		_enter_result()
		return
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("clear_hp_preview"):
		_hud.call("clear_hp_preview")
	status_text = I18n.t("battle.round.next", {"n": int(_state.get("round_index", 0)) + 1})
	_refresh(true)
	_play_transition(func() -> void: _swap_to_planning())


## 敌方幸存非塔单兵的屏幕坐标 + 它要化成的光团数（玩家战败反击演出用）。
func _enemy_raid_screen_points() -> Array:
	var out: Array = []
	var cam := _active_camera()
	if cam == null:
		return out
	for raw in _view.get("units", []):
		var u: Dictionary = raw
		if int(u.get("side", 0)) != 1:
			continue
		if not bool(u.get("alive", true)):
			continue
		if bool(u.get("is_tower", false)):
			continue
		var weight := _unit_pop_weight(u)
		if weight <= 0:
			continue
		var wp := Vector3(float(u.get("x", 0.0)), 1.10, float(u.get("z", 0.0)))
		if cam.is_position_behind(wp):
			continue
		out.append({"pos": cam.unproject_position(wp), "count": weight})
	return out


## 某一方**能参与结算演出**的幸存单兵数（非塔 · 活着 · pop_weight>0）。
## 与单兵层 `settle_survivors` 同一套口径；防御塔永不参与化光轰击。
func _survivor_unit_count(side: int) -> int:
	var n := 0
	for raw in _view.get("units", []):
		var u: Dictionary = raw
		if int(u.get("side", 0)) != side:
			continue
		if not bool(u.get("alive", true)):
			continue
		if bool(u.get("is_tower", false)):
			continue
		if _unit_pop_weight(u) > 0:
			n += 1
	return n


## 某一方还站着的实体数（含防御塔）——"我方场上是否还有人"的唯一判据。
func _alive_entity_count(side: int) -> int:
	var n := 0
	for raw in _view.get("units", []):
		var u: Dictionary = raw
		if int(u.get("side", 0)) != side:
			continue
		if bool(u.get("alive", true)):
			n += 1
	return n


func _sum_counts(points: Array) -> int:
	var n := 0
	for p in points:
		n += maxi(int((p as Dictionary).get("count", 0)), 1)
	return n


func _enter_result() -> void:
	_close_tooltips(true)
	phase_name = "result"
	match _state.get("outcome", ""):
		"win": AudioManager.transition("VICTORY_STINGER")
		"lose": AudioManager.transition("DEFEAT_STINGER")
		_: AudioManager.transition("")
	status_text = _result_text()
	_alloc_entered = false
	# BATON_I-1 兜底③：进胜利/失败页之前把跳字、累积数字、瞄准虚线全清空。
	if _enemy_bar != null and is_instance_valid(_enemy_bar):
		if _enemy_bar.has_method("clear_floats_all"):
			_enemy_bar.call("clear_floats_all")
		if _enemy_bar.has_method("cumulative_clear_all"):
			_enemy_bar.call("cumulative_clear_all")
	if _aim_layer != null and is_instance_valid(_aim_layer):
		_aim_layer.call("clear_lines", true)
		aim_line_probe = String(_aim_layer.call("probe_text"))
	# 结算收尾：此刻才统一清场（幸存模型凯旋发光 → 淡出）。
	if _battle_scene != null and is_instance_valid(_battle_scene):
		_battle_scene.call("end_settle_hold", Juice.settle_unit_clear_fade_sec())
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("clear_hp_preview"):
		_hud.call("clear_hp_preview")
	_refresh(true)
	if _run_active and not _run_reported and _run_host != null and is_instance_valid(_run_host):
		_run_reported = true
		# 只留竞技场给长局战利品页，避免战斗牌堆与继续箭头重叠。
		$HUDLayer.hide()
		var outcome := String(_state.get("outcome", ""))
		var hp := int(round(float(_view.get("player_hp", 0.0))))
		_run_host.call_deferred("on_battle_finished", outcome, hp)


# ===========================================================================
# 战后分伤（DamageAllocation 子阶段）
#   打赢 → 幸存单兵化成光点聚到池子 → 拖拽/数字分配 → 确认 → 光点撞头像扣血
# ===========================================================================
## 进入战后分伤（BATON_2：状态 2 = TARGET_SELECT；不再"化身光团再分配"）。
## 幸存者保持完整模型原地聚光，等待玩家框选/点选士兵并分配目标。
func _enter_allocation() -> void:
	_close_tooltips(true)
	phase_name = "allocation"
	_alloc_striking = false
	_alloc_auto_armed = false
	_settle_side = 0
	settle_stage = "target_select"
	_unit_target.clear()
	_ascend_origin.clear()
	# BATON_I-1：名册来自 `_finish_round` 的 Model 快照（此时已清场，重抓会得到空表）。
	if _settle_units.is_empty():
		_capture_settle_roster()
	wave_index = 1
	status_text = ""
	if _battle_scene != null and is_instance_valid(_battle_scene):
		# 先挂聚光再 refresh：反过来的话 update_view 会先用"已清场快照"覆盖 sq，
		# begin_settle_morph 就一个人都挑不出来（模型原地发光的演出直接没了）。
		_battle_scene.call("begin_settle_morph", 0, true, Juice.settle_orb_emerge_duration())
		_battle_scene.call("set_settle_color", 0, Juice.settlement_gold_color())
		_battle_scene.call("refresh", _view, _selected, _status_meta)
	_pending_orb_points = []
	_spawn_settle_marks(0, true)
	_sync_allocation_orbs()
	orb_morph_probe = "phase=morph stage=target_select orbs=%d units=%d" % [
		_units_total_weight(), _settle_units.size()]
	var alloc: Dictionary = _state.get("allocation", {})
	status_text = I18n.t("battle.alloc.begin", {"pool": int(alloc.get("pool", 0))})
	_refresh(true)


## 幸存我方单兵的屏幕坐标 + 该单兵要化成几颗光点（2026-11-28 第 6 棒）。
##
## 口径（**唯一**）：
##   · **防御塔（`is_tower`）不化光点** —— 塔是物理障碍，不是"打出去的能量"；
##   · 一名单兵化出 `pop_weight[star]` 颗光点（1 星 1 颗 / 2 星 2 颗 / 3 星 4 颗）；
##   · 坐标是**清场前**的世界位置投影（结算会抹掉实体，光点必须从他们站的地方升起）。
func _survivor_screen_points() -> Array:
	var out: Array = []
	var cam := _active_camera()
	if cam == null:
		return out
	for s in _view.get("units", []):
		var u: Dictionary = s
		if int(u.get("side", 0)) != 0:
			continue
		if not bool(u.get("alive", true)):
			continue
		if bool(u.get("is_tower", false)):
			continue
		var weight := _unit_pop_weight(u)
		if weight <= 0:
			continue
		out.append({
			"pos": cam.unproject_position(
				Vector3(float(u.get("x", 0.0)), 1.10, float(u.get("z", 0.0)))),
			"count": weight,
		})
	return out


## 一名单兵的 pop_weight（光点颗数）。数据来自 units.json，界面不自己猜。
func _unit_pop_weight(u: Dictionary) -> int:
	var def: Dictionary = _unit_defs.get(String(u.get("unit_id", "")), {})
	var arr: Array = def.get("pop_weight", [])
	if arr.is_empty():
		return 0
	var idx := clampi(int(u.get("star", 1)) - 1, 0, arr.size() - 1)
	return maxi(int(round(float(arr[idx]))), 0)


# ===========================================================================
# BATON_2：VICTORY_HOLD / TARGET_SELECT —— 战场活体士兵的待命标记 + 双模分配
#   唯一的一份分配映射表是 `_unit_target`（uid → 敌人下标）；Model 的 rows.amount
#   只是"该敌人名下所有士兵 pop_weight 之和"，每次改动后由 `_apply_unit_targets` 重算。
# ===========================================================================
## 清场之前先把"幸存我方战斗单位"的名册从 **Model 快照**抓下来（BATON_I-1）。
##
## 为什么不再用 3D 层的 `settle_survivors`：
##   · 3D 层每帧只保留"最近一次快照"的 `sq`，还带着未清场的死亡动画记录 ——
##     实测会出现名册 17 人 / Model 只有 12 人（5 具正在倒地的尸体被算成可分配士兵），
##     或者反过来漏掉刚生成的远程单位；
##   · 快照里的 `alive / is_tower / star` 是**规则真值**，`pop_weight` 又只从 units.json 取，
##     于是"名册权重合计"与 Model 的 `LivePop(0)`（= 分伤池）天然逐点相等。
func _capture_settle_roster() -> void:
	_settle_units.clear()
	_settle_side = 0
	for raw in _view.get("units", []):
		var u: Dictionary = raw
		if int(u.get("side", 0)) != 0:
			continue
		if not bool(u.get("alive", true)):
			continue
		if bool(u.get("is_tower", false)):
			continue
		var w := _unit_pop_weight(u)
		if w <= 0:
			continue
		_settle_units.append({
			"uid": int(u.get("id", 0)),
			"count": w,
			"star": int(u.get("star", 1)),
			"world": Vector3(float(u.get("x", 0.0)), 0.0, float(u.get("z", 0.0))),
		})

## 世界点 → 屏幕点；在镜头背后时夹到视口边缘（标记不能凭空消失）。
func _screen_or_edge(cam: Camera3D, w: Vector3) -> Vector2:
	var pos := cam.unproject_position(w)
	# 画面外的点（含镜头背后）一律夹到视口边缘：投影出来是负坐标的话，
	# 光点层会按"没有这条标记"直接跳过 —— 那就是几只光团凭空蒸发。
	var vs := get_viewport().get_visible_rect().size
	return Vector2(clampf(pos.x, 4.0, vs.x - 4.0), clampf(pos.y, 4.0, vs.y - 4.0))


## 把某一方的幸存非塔士兵投影成待命标记（脚底光圈 + pop_weight 小点）。
## 返回 [{uid, count}]；同时写入 `_settle_units`（派生分配映射的唯一名册）。
## BATON_I-1：我方名册已由 <see cref="_capture_settle_roster"/> 在清场前定格；
## 这里只做"世界米 → 屏幕像素"的一次投影，不再从 3D 层的缓存里数人头。
func _spawn_settle_marks(side: int, gold: bool) -> Array:
	_settle_side = side
	if side != 0 and _settle_units.is_empty():
		# 敌方反击：沿用 3D 层的实时幸存者（这一路不参与点数分配，只做演出）。
		_capture_settle_roster_from_layer(1)
	var cam := _active_camera()
	if cam == null:
		return []
	var marks: Array = []
	for raw in _settle_units:
		var u: Dictionary = raw
		var w: Vector3 = u.get("world", Vector3.ZERO) + Vector3(0.0, MARK_ANCHOR_Y, 0.0)
		# BATON_I-1：**每名幸存者都必有一条标记**（标记 = 分发单元，少一条就是少几颗光团）。
		# 镜头背后/画面外的极端情形（调试直插的坐标）把点夹进视口，绝不静默丢兵。
		marks.append({
			"uid": int(u.get("uid", 0)),
			"pos": _screen_or_edge(cam, w),
			"count": maxi(int(u.get("count", 1)), 1),
		})
	var tint: Color = Juice.settlement_gold_color() if gold else Juice.settlement_raid_color()
	if _orb_layer != null and is_instance_valid(_orb_layer):
		_orb_layer.call("spawn_marks", marks, tint)
	_sync_settle_marks()
	return marks


## 敌方反击专用：从 3D 层的幸存者清单补一份名册（只用于演出，不进分配）。
func _capture_settle_roster_from_layer(side: int) -> void:
	_settle_units.clear()
	_settle_side = side
	if _battle_scene == null or not is_instance_valid(_battle_scene):
		return
	var raw_survivors: Variant = _battle_scene.call("settle_survivors", side)
	var survivors: Array = raw_survivors if raw_survivors is Array else []
	for raw in survivors:
		var s: Dictionary = raw
		_settle_units.append({
			"uid": int(s.get("uid", 0)),
			"count": maxi(int(s.get("count", 1)), 1),
			"star": int(s.get("star", 1)),
			"world": Vector3(float((s.get("world", Vector3.ZERO) as Vector3).x), 0.0,
				float((s.get("world", Vector3.ZERO) as Vector3).z)),
		})


## `_settle_units` 的总 pop_weight（= 确认后会产生几颗光团）。
func _units_total_weight() -> int:
	var n := 0
	for raw in _settle_units:
		n += maxi(int((raw as Dictionary).get("count", 1)), 1)
	return n


func _unit_weight(uid: int) -> int:
	for raw in _settle_units:
		var u: Dictionary = raw
		if int(u.get("uid", -1)) == uid:
			return maxi(int(u.get("count", 1)), 1)
	return 0


## BATON_F_FIX2：本波已分配的士兵点数（= 已挂到某个敌人名下、尚未发射的 pop_weight 之和）。
func _wave_assigned_points() -> int:
	var n := 0
	for raw in _settle_units:
		var u: Dictionary = raw
		if _unit_target.has(int(u.get("uid", -1))):
			n += maxi(int(u.get("count", 1)), 1)
	return n


## BATON_F_FIX2：战场待命（还没派出去、留在原地聚光的士兵点数）。
func _wave_standby_points() -> int:
	var n := 0
	for raw in _settle_units:
		var u: Dictionary = raw
		if not _unit_target.has(int(u.get("uid", -1))):
			n += maxi(int(u.get("count", 1)), 1)
	return n


## BATON_F_FIX2：本波发射后，把这批士兵从"待命名册"里移除（已化光，不再参与下一波分配）。
func _prune_settle_units(uids: Array) -> void:
	if uids.is_empty() or _settle_units.is_empty():
		return
	var keep: Array = []
	for raw in _settle_units:
		var u: Dictionary = raw
		var uid := int(u.get("uid", 0))
		if uids.has(uid):
			_unit_target.erase(uid)
			continue
		keep.append(u)
	_settle_units = keep
	_sync_settle_marks()


## BATON_F_FIX：结算期每帧把"待命士兵标记"重新投影一次（相机静止但单位仍有落位/呼吸动作）。
## BATON_I-1：名册已定格在 `_settle_units`（Model 快照），这里只重算屏幕坐标。
func _sync_settle_mark_positions() -> void:
	if _orb_layer == null or not is_instance_valid(_orb_layer):
		return
	if not bool(_orb_layer.call("has_marks")):
		return
	var cam := _active_camera()
	if cam == null:
		return
	var pts: Array = []
	for raw in _settle_units:
		var u: Dictionary = raw
		var w: Vector3 = u.get("world", Vector3.ZERO) + Vector3(0.0, MARK_ANCHOR_Y, 0.0)
		if cam.is_position_behind(w):
			continue
		pts.append({
			"uid": int(u.get("uid", 0)),
			"pos": _screen_or_edge(cam, w),
			"count": maxi(int(u.get("count", 1)), 1),
		})
	_orb_layer.call("update_mark_positions", pts)


## 把 `_unit_target` 反向同步给 UI 层（高亮/已分配态），并刷新探针。
func _sync_settle_marks() -> void:
	if _orb_layer == null or not is_instance_valid(_orb_layer):
		return
	_orb_layer.call("sync_maps", _unit_target)
	alloc_orb_probe = String(_orb_layer.call("probe_text"))


## 以 `_unit_target` 为准，把 Model 每个敌人的草稿金额重设为"该敌人名下士兵点数之和"。
## Model 仍拥有规则主权：`CampaignAllocate` 会按 cap / remaining 裁决，拒绝时只回一条理由。
func _apply_unit_targets() -> Dictionary:
	var want := {}
	for raw in _settle_units:
		var u: Dictionary = raw
		var uid := int(u.get("uid", 0))
		var idx := int(_unit_target.get(uid, -1))
		if idx >= 0:
			want[idx] = int(want.get(idx, 0)) + maxi(int(u.get("count", 1)), 1)
	var last := {}
	for r in _state.get("allocation", {}).get("rows", []):
		var row: Dictionary = r
		var idx2 := int(row.get("index", -1))
		if idx2 < 0 or not bool(row.get("alive", false)):
			continue
		# BATON_F_FIX：**不再 `mini(want, cap)` 截断** —— 截断会让"多派的那名士兵"
		# 在 Model 里悄悄消失，界面却显示已分配（数字对不上）。原值交给 Model，
		# 由它按"允许溢出击杀"的规则裁决（超池才会被拒）。
		var target := maxi(int(want.get(idx2, 0)), 0)
		var res: Dictionary = _mdl.call("CampaignAllocate", _handle, idx2, target)
		last = res
		if not bool(res.get("ok", false)) and target > 0:
			status_text = I18n.t("battle.reason." + String(res.get("reason", "blocked")))
	_state = _mdl.call("CampaignInfo", _handle)
	_sync_settle_marks()
	return last


## 某个敌人还能再吃多少点（cap - 已分配）。
func _alloc_cap_left(index: int) -> int:
	var row := _alloc_row(index)
	if row.is_empty() or not bool(row.get("alive", false)):
		return 0
	return maxi(int(row.get("cap", 0)) - int(row.get("amount", 0)), 0)


## 把一名未分配士兵派给 `index`（双模共用的最小操作单元：整名士兵，不拆点）。
## `prefer` 非空 = 优先从优先选中的士兵里挑。
##
## BATON_F_FIX **允许溢出击杀（Overkill）**：士兵是最小分配单元、不可再拆，
## 所以只要这名敌人还没被凑够致死伤（`left > 0`），就必须接受**任意**一名士兵，
## 哪怕它一个人就超了 —— 旧版 `count <= left` 的硬卡导致"剩 1~5 血的敌人谁也派不上去"。
## 仍然坚持的原则：优先挑"刚好塞得下"的最小士兵，减少浪费。
func _assign_one_unit(index: int, prefer: Array = []) -> bool:
	var left := _alloc_cap_left(index)
	if left <= 0:
		# 已经够了：温和提示（不是报错拦截），也不再浪费兵力。
		status_text = I18n.t("battle.reason.lethal_enough")
		return false
	var pick := -1
	var best_fit := 0x7FFFFFFF
	var smallest := -1
	var smallest_w := 0x7FFFFFFF
	for raw in _settle_units:
		var u: Dictionary = raw
		var uid := int(u.get("uid", -1))
		if _unit_target.has(uid) or uid < 0:
			continue
		if not prefer.is_empty() and not prefer.has(uid):
			continue
		var w := maxi(int(u.get("count", 1)), 1)
		if w <= left and w < best_fit:
			best_fit = w
			pick = uid
		if w < smallest_w:
			smallest_w = w
			smallest = uid
	if pick < 0 and not prefer.is_empty():
		# 优先组里挑不出合适的 → 退回全体未分配士兵（避免"选了三个却一个都点不动"）。
		return _assign_one_unit(index)
	if pick < 0:
		# 没有"塞得下"的 → 允许溢出：拿最小的一名砸上去（这就是 Overkill 放行）。
		pick = smallest
	if pick < 0:
		return false
	_unit_target[pick] = index
	_apply_unit_targets()
	return true


## 从 `index` 名下撤回一名士兵（优先撤刚选中的）。
func _unassign_one_unit(index: int, prefer: Array = []) -> bool:
	var pick := -1
	for raw in _settle_units:
		var u: Dictionary = raw
		var uid := int(u.get("uid", -1))
		if int(_unit_target.get(uid, -1)) != index:
			continue
		if not prefer.is_empty() and prefer.has(uid):
			pick = uid
			break
		if pick < 0:
			pick = uid
	if pick < 0:
		return false
	_unit_target.erase(pick)
	_apply_unit_targets()
	return true


## 拖光点 / [−][+] 的唯一入口（BATON_2：以**整名士兵**为最小分配单元）。
## 双模共用同一份 `_unit_target`：这里改完，战场框选高亮与数字预览立刻一起变。
func _on_alloc_step(index: int, delta: int) -> void:
	if phase_name != "allocation" or _alloc_striking:
		return
	if settle_stage != "victory_hold" and settle_stage != "target_select":
		return
	var prefer: Array = []
	if _orb_layer != null and is_instance_valid(_orb_layer):
		prefer = _orb_layer.call("selected_marks")
	var ok := false
	if delta > 0:
		ok = _assign_one_unit(index, prefer)
	elif delta < 0:
		ok = _unassign_one_unit(index, prefer)
		if not ok:
			status_text = I18n.t("battle.reason.negative")
	_arm_allocation_auto()
	_refresh(true)


## [全部分配]（BATON_H1：无条件放行 —— 只要目标还活着，就把**当前所有剩余待命单位**全派给它）。
## 旧口径按 `cap - 已分配` 一颗颗塞，塞到致死阈值就停（多敌同场时"剩 1 血只能派 1 名"），
## 任务单明确要求解除这个截断：点【全部分配】= 剩余士兵全上，溢出伤害自然作废。
## index < 0 = 全部敌人依次塞满后统一确认（调试入口保留）。
func _on_alloc_fill(index: int) -> void:
	if phase_name != "allocation" or _alloc_striking:
		return
	if settle_stage != "victory_hold" and settle_stage != "target_select":
		return
	if index < 0:
		for r in _state.get("allocation", {}).get("rows", []):
			var row: Dictionary = r
			var idx0 := int(row.get("index", -1))
			if idx0 < 0 or not bool(row.get("alive", false)):
				continue
			_dump_everything_to(idx0)
		# BATON_I-1：**不替玩家确认** —— 只把点数分完，等「确定」被真点。
		_sync_aim_lines()
		_refresh(true)
		return
	_dump_everything_to(index)
	_arm_allocation_auto()
	_refresh(true)


## 存活敌人个数（读 Model 快照；界面不另算规则）。
func _alive_enemy_count() -> int:
	var n := 0
	for r in _state.get("allocation", {}).get("rows", []):
		if bool((r as Dictionary).get("alive", false)):
			n += 1
	return n


## 把"所有还没分配的士兵"都派给这一个目标（允许任意溢出击杀）。
## BATON_H1：Model 侧走 `CampaignAllocateDump`（剩余点数一次性全给、不看致死阈值），
## 界面绝不自己按 `min(remaining, hp)` 截断 —— 否则"残血敌人 + 大量士兵"会卡在 lethal_enough。
func _dump_everything_to(index: int) -> void:
	var row := _alloc_row(index)
	if row.is_empty() or not bool(row.get("alive", false)):
		return
	for raw in _settle_units:
		var u: Dictionary = raw
		var uid := int(u.get("uid", -1))
		if uid < 0 or _unit_target.has(uid):
			continue
		_unit_target[uid] = index
	# 规则唯一入口：Model 的 TryDump（目标存活即无条件接收全部剩余点数）。
	var res: Dictionary = _mdl.call("CampaignAllocateDump", _handle, index)
	if not bool(res.get("ok", false)):
		status_text = I18n.t("battle.reason." + String(res.get("reason", "blocked")))
	_state = _mdl.call("CampaignInfo", _handle)
	_sync_settle_marks()


## BATON_I-1：分伤输入只剩**一个动作** —— 右键清空草稿。
## 框选 / 单点选兵 / 拖出瞄准箭头全部物理移除：分配只有右栏的 `[−] n [+] [全部]` +
## 底部「确定」，箭头由系统按分配关系自动画（`瞄准虚线层`），玩家不需要也不应该再"选兵"。
func _allocation_input(event: InputEvent) -> void:
	if _alloc_striking or phase_name != "allocation":
		return
	if not (event is InputEventMouseButton):
		return
	var mb := event as InputEventMouseButton
	if mb.button_index == MOUSE_BUTTON_RIGHT and mb.pressed:
		# 右键 = 清空整份草稿（所有士兵退回待命），只改 Model 草稿，绝不发射。
		if _mdl != null:
			_mdl.call("CampaignAllocateClear", _handle)
			_state = _mdl.call("CampaignInfo", _handle)
		_unit_target.clear()
		_sync_settle_marks()
		_sync_aim_lines()
		_refresh(true)


## BATON_I-1：点头像不再"整批派兵" —— 分配只有右栏按钮一条路。
## 保留空壳是为了不断掉 `avatar_clicked` 信号（节点契约不改名），行为恒为空操作。
func _on_enemy_avatar_clicked(_index: int) -> void:
	return


func _alloc_row(index: int) -> Dictionary:
	var alloc: Dictionary = _state.get("allocation", {})
	for r in alloc.get("rows", []):
		var row: Dictionary = r
		if int(row.get("index", -1)) == index:
			return row
	return {}


## 分批点杀：只把这一名敌人已锁定的光团发射出去（Model 立即落账，UI 按撞击逐颗扣血）。
func _fire_target(index: int) -> bool:
	if phase_name != "allocation" or _alloc_striking:
		return false
	if _alloc_amount(index) <= 0:
		return false
	var res: Dictionary = _mdl.call("CampaignConfirmAllocationBatch", _handle, index)
	if not bool(res.get("ok", false)):
		status_text = I18n.t("battle.reason." + String(res.get("reason", "blocked")))
		_state = _mdl.call("CampaignInfo", _handle)
		_refresh(true)
		return false
	alloc_confirms += 1
	_alloc_auto_armed = false
	_pending_state = res.get("info", {})
	_alloc_striking = true
	_hit_rows.clear()
	_fill_hit_rows(res.get("applied", []))
	_clear_aim()
	# BATON_2：这一步派出的士兵也要走「升空 → 化光」；先保证映射覆盖 Model 的金额。
	if not _settle_units.is_empty():
		_ensure_units_for(index)
	if _enemy_bar != null and is_instance_valid(_enemy_bar):
		_enemy_bar.call("begin_strike_lock")
	_refresh(true)
	_launch_volley([index], 0)
	return true


## 让 `_unit_target` 里挂在该敌人名下的士兵点数 >= Model 的 amount（分批点杀/调试路径用）。
func _ensure_units_for(index: int) -> void:
	var have := 0
	for raw in _settle_units:
		var u: Dictionary = raw
		if int(_unit_target.get(int(u.get("uid", 0)), -1)) == index:
			have += maxi(int(u.get("count", 1)), 1)
	var need := _alloc_amount(index)
	for raw2 in _settle_units:
		if have >= need:
			break
		var u2: Dictionary = raw2
		var uid := int(u2.get("uid", 0))
		if _unit_target.has(uid):
			continue
		var w := maxi(int(u2.get("count", 1)), 1)
		if have + w > need:
			continue
		_unit_target[uid] = index
		have += w
	_sync_settle_marks()


## 把 Model 的 applied 行转成"每颗光团该扣多少"的运行计划。
## BATON_H1：额外记下 `wave_hp`（本波开始时的有效血量 = 血量 + 格挡）——
## 累积伤害跳字在"超过本波初始血量"时才进入鞭尸溢出段（字号放大 / 颜色加深）。
func _fill_hit_rows(applied: Array) -> void:
	for raw in applied:
		var h: Dictionary = raw
		var idx := int(h.get("index", -1))
		if idx < 0:
			continue
		var hp_lost := int(h.get("hp_lost", 0))
		var wave_hp := maxi(int(h.get("hp_before", 0)) + int(h.get("block_before", 0)), 1)
		_hit_rows[idx] = {
			"requested": int(h.get("requested", 0)),
			"left": int(h.get("requested", 0)),
			"hp_lost": hp_lost,
			# CAMP_REFORGE_07 修复：hp_left 必须从"本波开始时的真实有效血量（血+格挡）"起算，
			# 不能拿本波伤害 hp_lost 冒充剩余血量 —— 否则非致死分配也会被当成归零而误盖「战败」章。
			"hp_left": wave_hp,
			"block_absorbed": int(h.get("block_absorbed", 0)),
			"break_at": int(h.get("block_before", 0)) if int(h.get("block_after", 0)) == 0 else -1,
			"killed": bool(h.get("killed", false)),
			"wave_hp": wave_hp,
			"total": 0,
		}


## BATON_I-1：手动瞄准箭头已移除；`_clear_aim` 只负责收掉"头像高亮"。
func _clear_aim() -> void:
	_set_aim_target(-1)


func _set_aim_target(index: int) -> void:
	if _enemy_bar != null and is_instance_valid(_enemy_bar):
		_enemy_bar.call("set_aim_target", index)


## BATON_I-1：按"uid → 敌人"映射表重建瞄准虚线（每条 = 一名已经派出去的士兵）。
## 起点 = 该士兵 3D 身体中心偏上的**当前相机投影**；终点 = 敌人头像中心。
func _sync_aim_lines() -> void:
	if _aim_layer == null or not is_instance_valid(_aim_layer):
		return
	if phase_name != "allocation" or _alloc_striking:
		return
	if settle_stage != "victory_hold" and settle_stage != "target_select":
		return
	var rows: Array = []
	var cam := _active_camera()
	if cam != null:
		for raw in _settle_units:
			var u: Dictionary = raw
			var uid := int(u.get("uid", -1))
			var idx := int(_unit_target.get(uid, -1))
			if idx < 0:
				continue
			var from_w: Vector3 = u.get("world", Vector3.ZERO) + Vector3(0.0, MARK_ANCHOR_Y, 0.0)
			var from_pos := _screen_or_edge(cam, from_w)
			var to := Vector2(-1.0, -1.0)
			if _enemy_bar != null and is_instance_valid(_enemy_bar):
				to = _enemy_bar.call("slot_center", idx)
			if to.x < 0.0:
				continue
			rows.append({
				"uid": uid,
				"from": from_pos,
				"points": _alloc_amount(idx),
				"to": to,
			})
	_aim_layer.call("set_lines", rows)
	aim_line_probe = String(_aim_layer.call("probe_text"))


## 每 0.1s 刷新时，把 Model 的分配数反向同步成"哪一颗光团已锁定"（界面不维护第二份数）。
func _sync_allocation_orbs() -> void:
	if _orb_layer == null or not is_instance_valid(_orb_layer) or _alloc_striking:
		return
	if bool(_orb_layer.call("has_marks")):
		# TARGET_SELECT：同步的是 uid→敌人 的映射表（光团还没生成）。
		_sync_settle_marks()
		_orb_layer.call("set_target_areas", _target_areas())
		alloc_orb_probe = String(_orb_layer.call("probe_text"))
		return
	_orb_layer.call("sync_rows", _state.get("allocation", {}).get("rows", []))
	_orb_layer.call("set_target_areas", _target_areas())
	alloc_orb_probe = String(_orb_layer.call("probe_text"))


## 每名敌人头像的"落点圆域"：中心 / 半径 / 「战败」文本矩形 / 本波有效血量。
## 光团最后一跳从这里**随机采样**（见 `光点动效层.strike`），界面不写死"死锁正中心"。
func _target_areas() -> Dictionary:
	var map := {}
	var rows: Array = _state.get("allocation", {}).get("rows", [])
	for r in rows:
		var d: Dictionary = r
		var idx := int(d.get("index", -1))
		if idx < 0 or not bool(d.get("alive", true)):
			continue
		var center := Vector2(-1, -1)
		var radius := 40.0
		var text_rect := Rect2()
		if _enemy_bar != null and is_instance_valid(_enemy_bar):
			center = _enemy_bar.call("slot_center", idx)
			radius = float(_enemy_bar.call("avatar_radius", idx))
			text_rect = _enemy_bar.call("defeat_text_rect", idx)
		if center.x < 0.0:
			continue
		var row: Dictionary = _hit_rows.get(idx, {})
		map[idx] = {
			"center": center,
			"radius": maxf(radius, 8.0),
			"text_rect": text_rect,
			"hp_left": int(row.get("hp_left", d.get("hp", 0))),
		}
	return map


## BATON_I-1：**严禁自动轰击**。
## 旧实现只要"点数分完"就起一个计时器替玩家按确认 —— 玩家还没点「确定」，
## 光团已经飞出去（实战反馈的 P0）。现在这里只剩一个空壳：武装标志恒 false，
## 真正的开火入口**只有**敌人舞台底部那个「确定」按钮的 `pressed` 信号。
func _arm_allocation_auto() -> void:
	_alloc_auto_armed = false


func _slot_at_screen(pos: Vector2) -> int:
	if _enemy_bar == null or not is_instance_valid(_enemy_bar):
		return -1
	# 分伤时用"整格"命中（头像 / 血条 / 名字 / 分配条都算指向这名敌人）
	if phase_name == "allocation" and _enemy_bar.has_method("slot_under_cell"):
		return int(_enemy_bar.call("slot_under_cell", pos))
	return int(_enemy_bar.call("slot_at_screen", pos))


func _alloc_amount(index: int) -> int:
	var alloc: Dictionary = _state.get("allocation", {})
	for r in alloc.get("rows", []):
		var row: Dictionary = r
		if int(row.get("index", -1)) == index:
			return int(row.get("amount", 0))
	return 0


## 确认本波轰击（WAVE_SELECT → WAVE_ASCEND_AND_TRANSFORM 的唯一入口）。
## BATON_F_FIX2 多段式分波口径：
##   · **本波已分配 > 0 即可放行**（不要求把整个池子一次分完；未派出的士兵原地待命）；
##   · 逐敌人调用 `CampaignConfirmAllocationBatch`，只结算本波已派出的士兵；
##   · 哪一名敌人发不出去（已阵亡 / 草稿被清），它的士兵就退回待命，绝不吞兵；
##   · 血条在**第一颗**光团命中那一帧才换快照 —— 因果顺序必须是"撞到 → 掉血"。
func _confirm_allocation() -> void:
	if phase_name != "allocation" or _alloc_striking:
		return
	if settle_stage != "victory_hold" and settle_stage != "target_select":
		return
	if _settle_side != 0:
		# 敌方胜利（反击演出）走自动锁定，不经过玩家确认。
		return
	var targets: Array = []
	for raw in _settle_units:
		var u: Dictionary = raw
		var idx := int(_unit_target.get(int(u.get("uid", -1)), -1))
		if idx >= 0 and not targets.has(idx):
			targets.append(idx)
	if targets.is_empty():
		status_text = I18n.t("battle.reason.nothing_assigned")
		_refresh(true)
		return
	_alloc_striking = true
	var merged: Array = []
	var info: Dictionary = {}
	var live: Array = []
	var failed: Array = []
	for idx in targets:
		var b: Dictionary = _mdl.call("CampaignConfirmAllocationBatch", _handle, idx)
		if not bool(b.get("ok", false)):
			status_text = I18n.t("battle.reason." + String(b.get("reason", "blocked")))
			# 这一名敌人本波没发出去：把它的士兵退回待命（Model 草稿同步清零）。
			for raw in _settle_units:
				var uid := int((raw as Dictionary).get("uid", -1))
				if int(_unit_target.get(uid, -1)) == idx:
					_unit_target.erase(uid)
			failed.append(idx)
			continue
		live.append(idx)
		info = b.get("info", info)
		for a in b.get("applied", []):
			merged.append(a)
	# 失败目标的草稿必须清零（只清它们，绝不能把已成功发射的再写回去）。
	for idx in failed:
		_mdl.call("CampaignAllocate", _handle, idx, 0)
	if not failed.is_empty():
		_state = _mdl.call("CampaignInfo", _handle)
		_sync_settle_marks()
	if live.is_empty():
		_alloc_striking = false
		_refresh(true)
		return
	alloc_confirms += 1
	_alloc_auto_armed = false
	_pending_state = info
	_hit_rows.clear()
	_fill_hit_rows(merged)
	_clear_aim()
	if _enemy_bar != null and is_instance_valid(_enemy_bar):
		_enemy_bar.call("begin_strike_lock")
	_refresh(true)                       # 分配器/箭头此刻收起，**本波**士兵开始升空
	_launch_volley(live, 0)


## 状态 3+4：确认轰击的完整演出（敌我对称）。
##   ① 参与士兵沿 +Y 升空（错峰 `ascend_unit_stagger_sec`）；
##   ② 最高点化光：模型在 `transform_shrink_sec` 内收缩淡隐；
##   ③ 在**升空后的精确屏幕投影点**生成严格等于 pop_weight 颗数的光团；
##   ④ 蓄力 `orb_launch_delay_sec` → 按 `volley_stagger_sec` 错峰沿贝塞尔弧线连珠砸中头像。
## `only_targets` 非空 = 只发射这些敌人名下的士兵（分批点杀 / 调试兼容）。
## `side` = 0 我方胜利（砸右侧敌人头像）/ 1 敌方胜利（砸左上角玩家头像）。
func _launch_volley(only_targets: Array, side: int) -> void:
	if _battle_scene == null or not is_instance_valid(_battle_scene) \
			or _orb_layer == null or not is_instance_valid(_orb_layer):
		_after_allocation()
		return
	_settle_side = side
	# BATON_H1：新一波 = 新的累积段 —— 先把上一波残留的累积数字清干净再开火。
	if _enemy_bar != null and is_instance_valid(_enemy_bar) and side == 0:
		_enemy_bar.call("cumulative_clear_all")
	# 兼容旧光团路径（旧截图钩子直接 spawn 光团）：没有士兵标记就直接连珠。
	if _settle_units.is_empty() and not bool(_orb_layer.call("has_marks")):
		settle_stage = "volley"
		_orb_layer.call("strike", Callable(self, "_on_orb_hit"),
			Callable(self, "_after_allocation"), only_targets,
			Juice.settlement_orb_launch_delay_sec(),
			Juice.settlement_volley_stagger_start_sec())
		return
	settle_stage = "ascend"
	var gold := side == 0
	var tint: Color = Juice.settlement_gold_color() if gold else Juice.settlement_raid_color()
	var uids: Array = []
	for raw in _settle_units:
		var u: Dictionary = raw
		var uid := int(u.get("uid", 0))
		if side == 0:
			var tgt := int(_unit_target.get(uid, -1))
			if tgt < 0:
				continue
			if not only_targets.is_empty() and not only_targets.has(tgt):
				continue
		uids.append(uid)
	var h := Juice.settlement_ascend_height_m()
	var dur := Juice.settlement_ascend_duration_sec()
	AudioManager.cue("orb_gather_hum")
	var st := minf(Juice.settlement_ascend_unit_stagger_sec(), Juice.av().ascend_spread / maxi(1, uids.size()-1))
	# BATON_I-1：这一批士兵离地起飞，就逐条淡出它们各自的瞄准虚线（错峰对齐升空节奏）。
	if side == 0 and _aim_layer != null and is_instance_valid(_aim_layer):
		_aim_layer.call("fade_uids", uids, st)
	var n := int(_battle_scene.call("begin_settle_ascend", uids, h, dur, st))
	var total_time := dur + st * float(maxi(n - 1, 0)) + 0.02
	orb_morph_probe = "phase=ascend stage=ascend units=%d h=%.2f dur=%.2f" % [n, h, dur]
	_refresh(true)
	await get_tree().create_timer(maxf(total_time, 0.01), true, false, true).timeout
	# 化光：光团出现在"升空后的精确屏幕投影点"
	_ascend_origin.clear()
	var cam := _active_camera()
	var raw_pts: Variant = _battle_scene.call("settle_ascend_points", uids)
	var pts: Array = raw_pts if raw_pts is Array else []
	for raw2 in pts:
		var p: Dictionary = raw2
		var w: Vector3 = p.get("world", Vector3.ZERO)
		if cam != null and not cam.is_position_behind(w):
			_ascend_origin[int(p.get("uid", 0))] = cam.unproject_position(w)
	# 敌方胜：所有士兵统一挂到目标 0（raid 飞行不读 assigned 的数字意义，只按 _orbs 顺序）
	if side == 1:
		var all_map := {}
		for raw3 in _settle_units:
			all_map[int((raw3 as Dictionary).get("uid", 0))] = 0
		_orb_layer.call("sync_maps", all_map)
	var orbs := int(_orb_layer.call("marks_to_orbs", _ascend_origin, only_targets, tint))
	# BATON_F_FIX2：本波已化光的士兵从待命名册里移除 —— 下一波绝不能再把它们算进分配。
	_prune_settle_units(uids)
	# 模型在高空快速收缩淡隐 —— 这一刻才允许消失，之前一直完整站立。
	_battle_scene.call("begin_settle_shrink", uids, Juice.settlement_transform_shrink_sec())
	settle_stage = "volley"
	orb_morph_probe = "phase=volley stage=volley wave=%d orbs=%d units=%d" % [wave_index, orbs, n]
	_refresh(true)
	var stagger := Juice.settlement_volley_stagger_start_sec()
	var launch := Juice.settlement_orb_launch_delay_sec()
	if side == 1:
		_orb_layer.call("set_raid_target", _player_avatar_center())
		# 敌方反击走自己的 raid 错峰（juice 的 enemy_raid.strike_stagger），
		# 不吃"我方连珠加速"那套 0.14→0.045 曲线。
		_orb_layer.call("raid_run", Callable(self, "_on_loss_orb_hit"),
			Callable(self, "_on_loss_raid_done"), launch, -1.0)
		return
	# BATON_I-1：开火前把"头像圆域 / 战败文本矩形 / 本波有效血量"交给光团层，
	# 每颗光团在自己的圆域里随机采样落点（溢出段按比例砸字）。
	_orb_layer.call("set_target_areas", _target_areas())
	_orb_layer.call("strike", Callable(self, "_on_orb_hit"),
		Callable(self, "_after_allocation"), only_targets, launch, stagger)


## 左上角玩家头像的中心（敌方胜利时光团的目标点）。
func _player_avatar_center() -> Vector2:
	var target := Vector2(96.0, 64.0)
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("player_avatar_rect"):
		var ar: Rect2 = _hud.call("player_avatar_rect")
		if ar.size.x > 0.0:
			target = ar.get_center()
	return target


## 每颗光团命中：音画同步扣 1 点 display_hp + 白血追赶条 + **单一累积伤害跳字**。
## BATON_H1 铁律：
##   ① 每名敌人只有**一个**数字标签，命中一颗就原位累加（不再每颗另起 -1 跳字）；
##   ② 血量归零**绝不立刻碎裂** —— 血条锁 0、头像继续受创震颤，接住本波剩余每一颗；
##   ③ 直到本波最后一颗（`left` 归零）撞完，停 `settlement_cum_final_hold_sec` 才裂开退场。
func _on_orb_hit(index: int) -> void:
	if index < 0:
		return
	var row: Dictionary = _hit_rows.get(index, {})
	if row.is_empty():
		return
	if int(row.left) <= 0:
		return
	AudioManager.cue("orb_impact_hit")
	var first := int(row.get("left", 1)) >= int(row.get("requested", 1))
	row["left"] = int(row.get("left", 1)) - 1
	row["total"] = int(row.get("total", 0)) + 1
	var display := 0
	var did_damage := false
	if int(row.get("hp_left", 0)) > 0:
		row["hp_left"] = int(row.get("hp_left", 0)) - 1
		did_damage = true
		if row.total == row.break_at and is_instance_valid(_enemy_bar):
			AudioManager.cue("orb_shield_break")
			_enemy_bar.call("shield_break", index)
		if row.total > row.block_absorbed and (not row.killed or row.hp_left > 0):
			AudioManager.voice(_state.enemies[index], "hurt", int(row.total))
		if row.total > row.block_absorbed and _enemy_bar != null and is_instance_valid(_enemy_bar):
			display = int(_enemy_bar.call("orb_damage", index, 1))
	_hit_rows[index] = row
	if _enemy_bar == null or not is_instance_valid(_enemy_bar):
		return
	# BATON_I-1 段 1：血量**首次**归零的那一颗 = 致命一击 ——
	# 顿帧 + 冲击波纹 + 盖「战败」章，但**绝不退场**（血条锁 0，继续吃溢出光团）。
	if did_damage and row.killed and int(row.get("hp_left", 0)) <= 0 and not bool(row.get("lethal_marked", false)):
		row["lethal_marked"] = true
		_enemy_bar.call("defeat_stamp", index)
		AudioManager.cue("enemy_entity_kill")
		row["spoken_defeat"] = AudioManager.voice(_state.enemies[index], "defeat")
	# 累积跳字 + 轻反馈：同一颗数字原位变大，不再另起浮字。
	_enemy_bar.call("cumulative_hit", index, 1, int(row.get("wave_hp", 1)))
	# 第一颗撞上给"重接触"（大闪/大爆裂），但不把整段伤害提前结算；
	# 连珠余势只做轻反馈，顿帧只留给击杀瞬间。
	if first:
		_enemy_bar.call("hit", index, 0, int(row.get("block_absorbed", 0)), false)
	# BATON_H1：归零只锁血条，不碎裂；等本波最后一颗撞完再延迟终结。
	if row.get("lethal_marked", false) and row.total == row.wave_hp:
		_enemy_bar.call("freeze_recoil", index)
	if int(row.get("left", 0)) <= 0:
		_schedule_final_shatter(index, row)
	if _enemy_bar.has_method("shatter_probe"):
		enemy_shatter_probe = String(_enemy_bar.call("shatter_probe"))


## BATON_H1：本波最后一颗撞完 → 停顿 `final_hold_sec` 让玩家看清最终累积大数字 →
## 再触发碎裂定格 + 退场淡出 + 清理累积数字。只对"本波已归零"的敌人生效；
## 没打死的敌人只清掉累积标签（下一波重新从 0 累加）。
func _schedule_final_shatter(index: int, row: Dictionary) -> void:
	if bool(row.get("shatter_scheduled", false)):
		return
	row["shatter_scheduled"] = true
	_hit_rows[index] = row
	var zeroed := int(row.get("hp_left", 0)) <= 0 and bool(row.get("killed", false))
	var hold := Juice.settlement_cum_final_hold_sec()
	if not zeroed:
		# 没打死：最后一颗落定就淡出累积数字（不留一个孤零零的旧数字）。
		if _enemy_bar != null and is_instance_valid(_enemy_bar):
			_enemy_bar.call("cumulative_fade", index)
		return
	# 立刻打上"本场会碎裂"的标记：`_finalize_settlement` 在 0.22s 停顿结束前就会开始等，
	# 标记必须早于它，否则收尾会把裂开+淡出动画截断。
	_enemy_shattered_this_round = true
	await get_tree().create_timer(maxf(hold, 0.0), true, false, true).timeout
	if phase_name != "allocation":
		return
	if _enemy_bar != null and is_instance_valid(_enemy_bar):
		var line := String(row.get("spoken_defeat", ""))
		_enemy_bar.call("shatter", index, I18n.t(line) if not line.is_empty() else _defeat_text(index))



func _defeat_text(index: int) -> String:
	var enemies: Array = _state.get("enemies", [])
	if index < 0 or index >= enemies.size():
		return ""
	var key := String((enemies[index] as Dictionary).get("defeat_bubble_key", ""))
	if key.is_empty():
		return ""
	return I18n.t(key)


## 顿帧只暂停头像回弹，分波流程继续。
func _after_allocation() -> void:
	_alloc_striking = false
	# BATON_I-1 兜底②：一整波落定（正常播完或快进）→ 清掉所有残留跳字与瞄准虚线。
	if _enemy_bar != null and is_instance_valid(_enemy_bar):
		if _enemy_bar.has_method("clear_floats_all"):
			_enemy_bar.call("clear_floats_all")
		if _enemy_bar.has_method("cumulative_clear_all"):
			_enemy_bar.call("cumulative_clear_all")
	if _aim_layer != null and is_instance_valid(_aim_layer):
		_aim_layer.call("clear_lines", true)
		aim_line_probe = String(_aim_layer.call("probe_text"))
	_alloc_auto_armed = false

	if _enemy_bar != null and is_instance_valid(_enemy_bar):
		_enemy_bar.call("end_strike_lock")
	if not _pending_state.is_empty():
		_state = _pending_state
		_pending_state = {}
		_view = _mdl.call("BattleSnapshot", _handle)
	elif _handle != 0:
		_state = _mdl.call("CampaignInfo", _handle)
	settle_stage = "wave_check"
	var alloc: Dictionary = _state.get("allocation", {})
	var pending := bool(alloc.get("pending", false))
	var outcome := String(_state.get("outcome", ""))
	var alive_enemies := _alive_enemy_count()
	var standby := _settle_units.size()
	if outcome != "" or alive_enemies <= 0 or standby <= 0 or not pending:
		await _finalize_settlement()
		return
	# 还有敌人 + 还有待命士兵：本波临时分配已全部消费，回到 WAVE_SELECT 交还控制权。
	wave_index += 1
	settle_stage = "target_select"
	_unit_target.clear()
	if _orb_layer != null and is_instance_valid(_orb_layer):
		_orb_layer.call("clear_selection")
		_orb_layer.call("clear_mark_selection")
	_clear_aim()
	_sync_settle_marks()
	_sync_allocation_orbs()
	_refresh(true)


## 收尾：遗言停留 → 统一清场幸存模型 → 下一轮 / 结果。
func _finalize_settlement() -> void:
	settle_stage = "complete"
	# BATON_I-1 兜底③：进入收尾就先把跳字/虚线清干净，绝不带进胜利页或下一轮。
	if _enemy_bar != null and is_instance_valid(_enemy_bar):
		if _enemy_bar.has_method("clear_floats_all"):
			_enemy_bar.call("clear_floats_all")
		if _enemy_bar.has_method("cumulative_clear_all"):
			_enemy_bar.call("cumulative_clear_all")
	if _aim_layer != null and is_instance_valid(_aim_layer):
		_aim_layer.call("clear_lines", true)
		aim_line_probe = String(_aim_layer.call("probe_text"))
	# 状态 5：所有光团撞完 + 任何敌人退场演出（裂开定格 + 右移淡出）都结束，
	# 再停顿 settle_end_pause_sec 才释放战斗冻结（干净收场）。
	if _enemy_shattered_this_round or _player_shattered_this_round:
		# BATON_H1：碎裂被推迟到本波最后一颗之后 final_hold_sec，收尾等待必须把它算进去。
		var tail := Juice.settlement_cum_final_hold_sec() \
			+ Juice.settlement_enemy_death_crack_hold_sec() \
			+ Juice.settlement_enemy_death_fade_sec()
		await get_tree().create_timer(maxf(tail, 0.0), true, false, true).timeout
	await get_tree().create_timer(Juice.settlement_end_pause_sec(), true, false, true).timeout
	if _battle_scene != null and is_instance_valid(_battle_scene):
		_battle_scene.call("end_settle_hold", Juice.settle_unit_clear_fade_sec())
	_enemy_shattered_this_round = false
	_alloc_entered = false
	settle_stage = ""
	if is_instance_valid(_orb_layer):
		_orb_layer.call("clear")
	if String(_state.get("outcome", "")) != "":
		_enter_result()
		return
	status_text = I18n.t("battle.round.next", {"n": int(_state.get("round_index", 0)) + 1})
	_refresh(true)
	_play_transition(func() -> void: _swap_to_planning())


## 战斗开场那一下的意图图标反馈（盾 / 强化 / 负面）。
func _play_intent_fx() -> void:
	if _enemy_bar == null or not is_instance_valid(_enemy_bar):
		return
	var fx: Dictionary = _mdl.call("CampaignDrainIntentFx", _handle)
	for e in fx.get("events", []):
		var ev: Dictionary = e
		var idx := _enemy_index(String(ev.get("enemy_id", "")))
		if idx >= 0:
			_enemy_bar.call("flash_intent", idx, ev)


func _enemy_index(enemy_id: String) -> int:
	var enemies: Array = _state.get("enemies", [])
	for i in enemies.size():
		var e: Dictionary = enemies[i]
		if String(e.get("id", "")) == enemy_id:
			return i
	return -1


func _swap_to_planning() -> void:
	_close_tooltips(true)
	if _handle == 0:
		_switching = false
		return
	_mdl.call("CampaignBeginPlanning", _handle)
	_state = _mdl.call("CampaignInfo", _handle)
	_view = _mdl.call("BattleSnapshot", _handle)
	phase_name = "planning"
	round_kind = ""
	round_index = int(_state.get("round_index", 0))
	phase_left = _round_seconds
	_closing = false
	_close_watchdog = 0.0
	_selected.clear()
	armed_card = ""
	_selected_tile = 0
	_alloc_entered = false
	_alloc_striking = false
	_alloc_auto_armed = false
	_settle_side = 0
	wave_index = 0
	_settle_units.clear()
	_unit_target.clear()
	_ascend_origin.clear()
	_loss_active = false
	_settling_morph = false
	_debug_morph_hold = false
	_loss_hits = 0
	_loss_total = 0
	_enemy_shattered_this_round = false
	_player_shattered_this_round = false
	intro_probe = "stage=0 active=0 speed=%.1f" % time_scale
	_intro_star_flashed = false
	if _orb_layer != null and is_instance_valid(_orb_layer):
		_orb_layer.call("clear")
	_enter_planning_scene()
	_switching = false
	_refresh(true)
	_maybe_play_enemy_drop()


func _result_text() -> String:
	var outcome := String(_state.get("outcome", ""))
	var has_enemies := not (_state.get("enemies", []) as Array).is_empty()
	if outcome == "win":
		return I18n.t("battle.result.win_enemies") if has_enemies else I18n.t("battle.result.win")
	if outcome == "lose":
		return I18n.t("battle.result.lose")
	if outcome == "draw":
		return I18n.t("battle.result.draw")
	return I18n.t("battle.result.timeout")


# ===========================================================================
# 刷新 / 探针
# ===========================================================================
func _refresh(force: bool) -> void:
	selected_count = _selected.size()
	player_hp = float(_view.get("player_hp", 0.0))
	enemy_hp = float(_view.get("enemy_hp", 0.0))
	army_units = int(_state.get("army_units", 0))
	round_index = int(_state.get("round_index", 0))
	live_units = 0
	tower_units = 0
	tower_units_player = 0
	tower_units_enemy = 0
	for _sq in _view.get("units", []):
		live_units += 1
		var _u: Dictionary = _sq
		if bool(_u.get("is_tower", false)) and bool(_u.get("alive", true)):
			tower_units += 1
			if int(_u.get("side", 0)) == 0:
				tower_units_player += 1
			else:
				tower_units_enemy += 1
	built_count = (_arena.get("player_buildings", []) as Array).size()

	var active_camera: Camera3D = null
	if _active_scene == "planning" and _planning_scene != null and is_instance_valid(_planning_scene):
		# 迷你防御塔：先同步摆位，再刷新（塔层自己按签名差量增删）。
		_planning_scene.call("set_tower_marks", _state.get("planned_tower_marks", []))
		_planning_scene.call("refresh", _view, _selected, _status_meta)
		mini_tower_probe = String(_planning_scene.call("mini_tower_text"))
		mini_tower_first = String(_planning_scene.call("mini_tower_first"))
		model_instances = int(_planning_scene.call("model_instance_count"))
		space_probe = String(_planning_scene.call("space_text"))
		terrain_probe = String(_planning_scene.call("terrain_text"))
		board_probe = String(_planning_scene.call("board_text"))
		aim_probe = String(_planning_scene.call("aim_text"))
		building_aim_probe = String(_planning_scene.call("building_aim_text"))
		action_probe = String(_planning_scene.call("action_text"))
		anim_report = String(_planning_scene.call("anim_text"))
		tracer_probe = String(_planning_scene.call("tracer_text"))
		tracer_min_y = float(_planning_scene.call("tracer_min_y"))
		tracer_peak_y = float(_planning_scene.call("tracer_peak_y"))
		unit_probe = String(_planning_scene.call("unit_kind_text", probe_unit_id))
		active_camera = _planning_scene.get("camera").get("camera")
	elif _active_scene == "battle" and _battle_scene != null and is_instance_valid(_battle_scene):
		_battle_scene.call("refresh", _view, _selected, _status_meta)
		model_instances = int(_battle_scene.call("model_instance_count"))
		anim_report = String(_battle_scene.call("anim_text"))
		tracer_probe = String(_battle_scene.call("tracer_text"))
		tracer_min_y = float(_battle_scene.call("tracer_min_y"))
		tracer_peak_y = float(_battle_scene.call("tracer_peak_y"))
		tower_scale_probe = String(_battle_scene.call("tower_text"))
		var layer: Node = _battle_scene.get("units")
		tower_visual_samples = layer.get("tower_samples")
		tower_visual_pos = layer.get("tower_pos_delta")
		tower_visual_yaw = layer.get("tower_yaw_delta")
		terrain_probe = String(_battle_scene.call("terrain_text"))
		settle_morph_probe = String(_battle_scene.call("settle_morph_text"))
		unit_probe = String(_battle_scene.call("unit_kind_text", probe_unit_id))
		active_camera = _battle_scene.get("camera").get("camera")
	real_models = 1 if model_instances > 0 else 0
	# CAMP_REFORGE_05A：拖牌预览的正文/来源（截图断言"预览 = 正式结果"读它）。
	production_probe = String(_hud.call("production_probe")) \
		if _hud != null and is_instance_valid(_hud) and _hud.has_method("production_probe") else "none"
	keyword_tooltip_probe = String(_hud.call("keyword_tooltip_probe")) \
		if _hud != null and is_instance_valid(_hud) and _hud.has_method("keyword_tooltip_probe") else "open=0"

	if _blood != null and is_instance_valid(_blood):
		# 血条的贴地口径与模型一致：两个场景都用自己地形节点的 height_at（切场景时自动换）。
		_blood.call("set_ground", _active_ground())
		_blood.call("set_defs", _unit_defs)
		_blood.call("set_view", _view, active_camera, _selected, _status_meta, _talent_meta)
		status_chips = int(_blood.call("chip_count"))
		talent_chips = int(_blood.call("talent_count"))
		combat_badges = int(_blood.call("badge_count"))
		unit_iface_probe = String(_blood.call("iface_probe"))
	if _countdown != null and is_instance_valid(_countdown):
		_countdown.call("update_state", String(_view.get("phase", "")),
			int(_view.get("countdown_step", 0)), float(_view.get("countdown_left", 0.0)))
	_refresh_enemies()
	if phase_name == "allocation":
		# BATON_F_FIX：框选/点选按**实时屏幕投影**判定（相机静止但单位还在动）。
		_sync_settle_mark_positions()
	# 棋盘探针读 Model 权威快照（与 HUD 刷新同节拍，界面不自己推规则）。
	if _handle > 0 and _mdl != null and (force or _hud_tick >= 0.1):
		_board_rows = _mdl.call("CampaignBoard", _handle)
		_sync_tile_overlays()
	if _hud != null and is_instance_valid(_hud):
		if force or _hud_tick >= 0.1:
			_hud.call("refresh", _state, _view, phase_name, phase_left, _selected.size(), _extra_hud())
			_hud_tick = 0.0
	text_probes()
	_position_tile_overlays()
	_update_sel_and_icon_probes()
	visual_probe = "space[%s] terrain[%s] board[%s] visual_ok=%d" % [
		space_probe, terrain_probe, board_probe, 1 if _visual_ok() else 0]
	if phase_name == "planning" and _planning_scene != null and is_instance_valid(_planning_scene):
		# BATON_F_FIX：分辨率/顶栏一变就要重解一次（sync 内部判同则空操作）。
		_planning_scene.call("sync_hud_top_ndc", _hud_top_ndc())
		var fm: Dictionary = _planning_scene.call("framing_measure", _hud_rects(), _hud_top_bar_bottom())
		var fr: Dictionary = fm.get("framing", {})
		planning_probe = "all_9=%d bad_zone=%d overlap=%d aim=%d corners=%d dist=%.1f dz=%.1f" % [
			1 if bool(fm.get("ok", false)) else 0, int(fm.get("bad_zone", -1)),
			int(fm.get("bad_overlap", -1)), int(fm.get("bad_aim", -1)),
			1 if bool(fm.get("corners_on_ground", false)) else 0,
			float(fr.get("dist", 0.0)), float(fr.get("dz", 0.0))]
		star_badge_probe = star_badge_text()
	elif _battle_scene != null and is_instance_valid(_battle_scene):
		star_badge_probe = battle_star_probe()
		# 2026-12-13 BATON_H1：巡礼读数（截图/自检逐帧读真值）。
		if _battle_scene.has_method("intro_stage"):
			intro_probe = "stage=%d active=%d speed=%.1f" % [
				int(_battle_scene.call("intro_stage")),
				1 if _battle_intro_active() else 0, time_scale]


## 纯文本探针（每帧刷，很便宜）：场景/转场/手牌。
func text_probes() -> void:
	hand_count = int(_state.get("hand_count", 0))
	planned_towers = int(_state.get("planned_towers", 0))
	draw_count = int(_state.get("draw_pile", 0))
	discard_count = int(_state.get("discard_pile", 0))
	# CAMP_REFORGE_06A：手牌构成 / 规则读数 / 牌堆读数全部来自 Model 快照（界面不推规则）。
	var h_ai := 0
	var h_def := 0
	var h_cry := 0
	var h_build := 0
	for raw_hc in _state.get("hand_cards", []):
		var hrow: Dictionary = raw_hc
		var hid := String(hrow.get("card_id", ""))
		if hid == "attack_infantry":
			h_ai += 1
		elif hid == "defense_watchtower":
			h_def += 1
		elif hid == "general_war_cry":
			h_cry += 1
		if String(hrow.get("card_type", "")) == "build":
			h_build += 1
	hand_comp_probe = "hand=%d ai=%d def=%d cry=%d build=%d src=%d" % [
		int(_state.get("hand_count", 0)), h_ai, h_def, h_cry, h_build,
		(_state.get("hand_sources", []) as Array).size()]
	deck_rule_probe = "open=%d round=%d max=%d keep=%d manual=%d" % [
		int(_state.get("opening_draw", -1)), int(_state.get("round_draw", -1)),
		int(_state.get("hand_max", -1)),
		1 if bool(_state.get("retain_unused_normal_cards", false)) else 0,
		1 if bool(_state.get("manual_discard", false)) else 0]
	pile_probe = "draw=%d disc=%d exh=%d reshuffle=%d" % [
		draw_count, discard_count, int(_state.get("exhaust_pile", 0)),
		int(_state.get("reshuffle_count", 0))]
	board_cells_probe = _board_cells_text()
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("probe_text"):
		hand_probe = String(_hud.call("probe_text"))
		hand_dock_probe = String(_hud.call("dock_probe"))
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("toast_probe"):
		toast_probe = String(_hud.call("toast_probe"))
	scene_probe = "active=%s switching=%d" % [_active_scene, 1 if _switching else 0]
	if _transition != null and is_instance_valid(_transition):
		transition_probe = String(_transition.call("probe"))
	# BATON_9：本体状态图标读数必须在 HUD / 敌人舞台都吃进最新快照之后再读。
	var pstat := 0
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("player_status_count"):
		pstat = int(_hud.call("player_status_count"))
	var estat := 0
	if _enemy_bar != null and is_instance_valid(_enemy_bar) and _enemy_bar.has_method("status_count_at"):
		estat = int(_enemy_bar.call("status_count_at", 0))
	sts_probe = "pstat=%d estat=%d" % [pstat, estat]
	# BATON_D：地面状态环（战斗场景才有单兵层）。
	if _battle_scene != null and is_instance_valid(_battle_scene):
		var units_layer: Variant = _battle_scene.get("units")
		if units_layer != null and is_instance_valid(units_layer):
			ring_probe = String(units_layer.call("status_ring_probe"))
	_reforge07_update_probes()


## 右侧敌人舞台的"安全底边"：右下角按钮群（结束规划/弃牌堆/倍速）真实顶边 - 8px。
## 按钮群在 VBox 里是底对齐，面板本身 256px 高但上半是空气 —— 按面板矩形算会白白缩掉舞台。
func _enemy_safe_bottom() -> float:
	var y: float = get_viewport().get_visible_rect().size.y - 12.0
	if _hud == null or not is_instance_valid(_hud):
		return y
	for n in ["EndTurnPanel", "DiscardDock", "SpeedButton", "RestartButton"]:
		var c := _hud.find_child(String(n), true, false) as Control
		if c != null and c.is_visible_in_tree():
			y = minf(y, c.get_global_rect().position.y - 8.0)
	return y


## 敌人本体栏 / 分伤面板 / 光点层的一次性同步（三态共用同一份 InfoDict）。
## BATON_F_FIX2：分配读数（本波已分配 / 战场待命 / 波次）在这里**每拍现算**后注入同一份 dict，
## 顶栏读数条、敌人下方分配器与确认键永远读同一组数 —— 不再有"界面显示 0、Model 已经变了"。

func _refresh_enemies() -> void:
	var enemies: Array = _state.get("enemies", [])
	var alloc: Dictionary = _state.get("allocation", {})
	var alloc_ui: Dictionary = alloc.duplicate(true)
	alloc_ui["wave_index"] = wave_index
	alloc_ui["wave_assigned"] = _wave_assigned_points()
	alloc_ui["wave_standby"] = _wave_standby_points()
	alloc_ui["wave_units"] = _settle_units.size()
	if _tooltip != null and is_instance_valid(_tooltip):
		tooltip_probe = String(_tooltip.call("probe_text"))
	if _enemy_bar != null and is_instance_valid(_enemy_bar):
		_enemy_bar.call("set_enemies_cache", enemies)
		if _enemy_bar.has_method("set_safe_bottom"):
			_enemy_bar.call("set_safe_bottom", _enemy_safe_bottom())
		_enemy_bar.call("set_unit_names", _unit_names)
		# 光团已经在飞：分配条/确认键立刻收起（它们只属于"还在分配"的那一态）
		_enemy_bar.call("apply", enemies, alloc_ui, "allocation_strike" if _alloc_striking else phase_name)
		enemy_probe = String(_enemy_bar.call("probe_text"))
		if _enemy_bar.has_method("drop_probe"):
			enemy_drop_probe = String(_enemy_bar.call("drop_probe"))
		if _enemy_bar.has_method("shatter_probe"):
			enemy_shatter_probe = String(_enemy_bar.call("shatter_probe"))
	if _alloc_panel != null and is_instance_valid(_alloc_panel):
		var panel_phase := phase_name
		if _alloc_striking:
			panel_phase = "allocation_strike"
		elif phase_name == "allocation" and not bool(alloc.get("pending", false)):
			panel_phase = "battle"
		_alloc_panel.call("apply", alloc_ui, panel_phase)
		alloc_probe = String(_alloc_panel.call("probe_text"))
		if panel_phase == "allocation":
			_sync_allocation_orbs()
			_sync_aim_lines()
		elif _aim_layer != null and is_instance_valid(_aim_layer) and not _alloc_striking:
			# 非分伤态（规划/战斗/结果）：整层清空，绝不把上一条虚线留在屏幕上。
			_aim_layer.call("clear_lines", true)
			aim_line_probe = String(_aim_layer.call("probe_text"))


func _visual_ok() -> bool:
	if _active_scene != "planning":
		# 战斗地图的验收只看"平整 + 有兵 + 有石台"，草地探针不适用
		return terrain_probe.contains("flat=1") and model_instances > 0
	if not terrain_probe.contains("stage=1") or not terrain_probe.contains("shader=1"):
		return false
	if not terrain_probe.contains("tex=6") or not terrain_probe.contains("kit=1"):
		return false
	if not board_probe.contains("ok=1"):
		return false
	if space_probe.contains("n=0"):
		return true
	return space_probe.contains("space_ok=1")


func _intent_text() -> String:
	var name := String(_encounter.get("faction_display", _encounter.get("display_name", "")))
	if phase_name == "result":
		return I18n.t("battle.intent.done", {"name": name})
	return I18n.t("battle.intent.short", {"name": name, "n": _wave_count(round_index)})


func _intent_icons() -> Array:
	var out: Array = []
	if phase_name == "result":
		return out
	var counts := {}
	var order: Array[String] = []
	var enemies: Array = _state.get("enemies", [])
	if not enemies.is_empty():
		# 多敌人本体：明牌 = 各本体 attack 意图的出兵清单（和战斗里真正出场的一模一样）
		for e in enemies:
			var it: Dictionary = (e as Dictionary).get("intent", {})
			for sq in it.get("squads", []):
				var sid := String((sq as Dictionary).get("unit", ""))
				if sid.is_empty():
					continue
				if not counts.has(sid):
					counts[sid] = 0
					order.append(sid)
				counts[sid] = int(counts[sid]) + int((sq as Dictionary).get("count", 0))
	else:
		var rounds: Array = _level.get("rounds", [])
		if rounds.is_empty():
			return out
		var row: Dictionary = rounds[mini(round_index, rounds.size() - 1)]
		for w in row.get("enemy_waves", []):
			for sq in (w as Dictionary).get("squads", []):
				var sid2 := String((sq as Dictionary).get("unit", ""))
				if sid2.is_empty():
					continue
				if not counts.has(sid2):
					counts[sid2] = 0
					order.append(sid2)
				counts[sid2] = int(counts[sid2]) + int((sq as Dictionary).get("count", 0))
	order.sort_custom(func(a, b): return int(counts[a]) > int(counts[b]))
	for i in mini(order.size(), 3):
		var uid := order[i]
		var def: Dictionary = _unit_defs.get(uid, {})
		out.append({
			"unit": uid,
			"name": String(def.get("display_name", uid)),
			"count": int(counts[uid]),
			"icon": String(def.get("icon_path", "")),
		})
	return out


func _wave_count(index: int) -> int:
	var enemies: Array = _state.get("enemies", [])
	if not enemies.is_empty():
		var total := 0
		for e in enemies:
			total += int(((e as Dictionary).get("intent", {}) as Dictionary).get("attack_count", 0))
		return total
	var rows: Array = _arena.get("rounds", [])
	if rows.is_empty():
		return 0
	var row: Dictionary = rows[mini(index, rows.size() - 1)]
	var n := 0
	for w in row.get("waves", []):
		n += int((w as Dictionary).get("count", 0))
	return n


## 选中单位的信息（**只读**）：血量/攻击/护甲用具体数字，移速/射程/攻速在 HUD 里映射档位。
func _selected_info() -> Dictionary:
	if _selected.is_empty():
		return {}
	var sid := int(_selected[0])
	for s in _view.get("units", []):
		var sq: Dictionary = s
		if int(sq.get("id", 0)) != sid:
			continue
		var uid := String(sq.get("unit_id", ""))
		var def: Dictionary = _unit_defs.get(uid, {})
		var unit_name_key := "unit." + uid
		return {
			"unit_id": uid,
			"name": I18n.t(unit_name_key) if I18n.has(unit_name_key) else String(def.get("display_name", sq.get("display_name", ""))),
			"side": int(sq.get("side", 0)),
			"hp": float(sq.get("hp", 0.0)),
			"max_hp": float(sq.get("max_hp", 1.0)),
			"max": float(sq.get("max_hp", 1.0)),
			"damage": float(sq.get("attack_value", def.get("attack_damage", 0.0))),
			"cooldown": float(sq.get("attack_cooldown", def.get("attack_cooldown", 1.0))),
			"armor": float(sq.get("armor_value", def.get("armor", 0.0))),
			"move_speed": float(sq.get("move_speed", 0.0)),
			"range_m": float(sq.get("attack_range_m", 0.0)),
			"projectile": bool(sq.get("projectile", def.get("projectile", false))),
			"attack_type": String(sq.get("attack_type_name", def.get("attack_type", ""))),
			"armor_type": String(sq.get("armor_type_name", def.get("armor_type", ""))),
			"state": String(sq.get("state", "hold")),
			"state_age": float(sq.get("state_age", 0.0)),
			"star": int(sq.get("star", 1)),
			"statuses": sq.get("statuses", []),
			"status_text": String(sq.get("status_text", "-")),
			"talents": sq.get("talents", []),
			"talent_text": String(sq.get("talent_text", "-")),
		}
	return {}


func _extra_hud() -> Dictionary:
	return {
		"selected_info": _selected_info(),
		"hand_cards": _state.get("hand_cards", []),
		"army_pop": int(_state.get("army_pop", 0)),
		"live_army_pop": int(_state.get("live_army_pop", _state.get("army_pop", 0))),
		"merge_cards": int(_state.get("merge_cards", 0)),
		"enemy_comp": _state.get("enemy_comp", []),
		"battle_phase": battle_phase,
		"countdown_step": countdown_step,
		"cards": _card_meta,
		"units": _unit_defs,
		"buildings": _building_defs,
		"strategies": _planning.get("strategies", {}),
		"gold": _run_gold if _run_active else 0,
		"run_active": _run_active,
		"run_gold": _run_gold,
		"run_layer": _run_layer,
		"run_layers": _run_layers,
		"run_deck_rows": _run_deck_rows,
		"train_count_mult": float(_state.get("train_count_mult", 1.0)),
		"intent": _intent_text(),
		"intent_icons": _intent_icons(),
		"last_order": last_order,
		"armed_card": armed_card,
		"next_fill_tile": int(_state.get("next_fill_tile", 0)),
		"next_fill_col": int(_state.get("next_fill_col", -1)),
		"next_fill_row": int(_state.get("next_fill_row", -1)),
		"round_index": round_index,
		"time_scale": time_scale,
		"status": status_text,
		"model_instances": model_instances,
		"board_tiles": board_tiles,
		"merge_fx": _merge_fx_dict(),
		"status_meta": _status_meta,
		"talent_meta": _talent_meta,
		"text_vars": _text_vars,
		"scene": _active_scene,
	}


## 星级字面档位表（planning.json › star_tiers.tiers）→ unit_id → 行。
## 这张表由 Model 的 --check 逐行核对等于 round(base × 曲线)，所以 UI 直接读它不算重推规则。
func _star_tier_map() -> Dictionary:
	var out := {}
	var table: Dictionary = _planning.get("star_tiers", {})
	for row in table.get("tiers", []):
		var d: Dictionary = row
		var uid := String(d.get("unit_id", ""))
		if not uid.is_empty():
			out[uid] = d
	return out


# ===========================================================================
# 文案变量上下文（与编辑器「说明文案」工作台共用 Model/Text/TextContexts.cs）
# ===========================================================================
## 一次算好全部实体的 {变量}，HUD/浮窗只做查表 —— 每帧零重算。
## 卡牌自动带上它产出的单位/建筑；意图自动带上所属敌人（跨字段引用靠这个）。
func _build_text_vars() -> void:
	_text_vars = {"card": {}, "card_plus": {}, "unit": {}, "building": {}, "enemy": {}, "intent": {}}
	for row in _units_doc.get("units", []):
		var u: Dictionary = row
		var uid := String(u.get("id", ""))
		if uid.is_empty():
			continue
		_text_vars["unit"][uid] = _mdl.call("TextContext", "unit", u, {})
	for row in _planning.get("buildings", []):
		var b: Dictionary = row
		var bid := String(b.get("id", ""))
		if bid.is_empty():
			continue
		_text_vars["building"][bid] = _mdl.call("TextContext", "building", b, {})
	for row in _planning.get("cards", []):
		var c: Dictionary = row
		var cid := String(c.get("id", ""))
		if cid.is_empty():
			continue
		var related := {}
		# BATON_05B：卡牌的产出兵种优先读 production.entries[0]（旧 spawn_entries 只作兜底）。
		var unit_id := String(c.get("unit", ""))
		if unit_id.is_empty():
			var prod: Dictionary = c.get("production", {}) if c.get("production", {}) is Dictionary else {}
			var pents: Array = prod.get("entries", [])
			if not pents.is_empty() and pents[0] is Dictionary:
				unit_id = String((pents[0] as Dictionary).get("unit_id", ""))
		if unit_id.is_empty():
			var ents: Array = c.get("spawn_entries", [])
			if not ents.is_empty() and ents[0] is Dictionary:
				unit_id = String((ents[0] as Dictionary).get("unit_id", ""))
		if not unit_id.is_empty() and _unit_defs.has(unit_id):
			related["unit"] = _unit_defs[unit_id]
		var building_id := String(c.get("building", ""))
		if not building_id.is_empty() and _building_defs.has(building_id):
			related["building"] = _building_defs[building_id]
		_text_vars["card"][cid] = _mdl.call("TextContext", "card", c, related)
		# BATON_05B：锻造版描述里的 {count}/{count2}/{value2} 用升级覆盖字段解析。
		if c.get("upgrade", {}) is Dictionary:
			_text_vars["card_plus"][cid] = _mdl.call("TextContextVariant", "card", c, true, related)
	for row in _enemies_doc.get("enemies", []):
		var e: Dictionary = row
		var eid := String(e.get("id", ""))
		if eid.is_empty():
			continue
		_text_vars["enemy"][eid] = _mdl.call("TextContext", "enemy", e, {})
		# 2026-12-05 BATON_6：意图在每名敌人自己的 intent_pool 里（BATON_5 结构），
		# id 字段是 intent_id。旧键 intents / id 只作老存档兜底 —— 读错键的后果是
		# 意图变量表整块为空，{weight}/{count} 全部原样留在气泡悬停里。
		var pool: Array = e.get("intent_pool", [])
		if pool.is_empty():
			pool = e.get("intents", [])
		for it in pool:
			var intent: Dictionary = it
			var iid := String(intent.get("intent_id", intent.get("id", "")))
			if iid.is_empty():
				continue
			_text_vars["intent"][iid] = _mdl.call("TextContext", "intent", intent, {"enemy": e})


## HUD/浮窗取变量：找不到就给空字典（模板里的 {x} 会原样保留，不会崩）。
func text_vars(kind: String, id: String) -> Dictionary:
	var bucket: Dictionary = _text_vars.get(kind, {})
	return bucket.get(id, {})


func _build_status_meta(doc: Dictionary) -> Dictionary:
	var out := {}
	var order := 0
	for row in doc.get("statuses", []):
		var d: Dictionary = row
		var sid := String(d.get("id", ""))
		if sid.is_empty():
			continue
		# i18n_desc 是可选项：缺省时**不许**拿空 key 去查表（会刷 [I18n] 缺 key 错误）。
		var name_key := String(d.get("i18n_name", ""))
		var desc_key := String(d.get("i18n_desc", ""))
		out[sid] = {
			"name": I18n.t(name_key) if not name_key.is_empty() else sid,
			"desc": I18n.t(desc_key) if not desc_key.is_empty() else "",
			"badge_color": String(d.get("badge_color", "#3A2E24")),
			"border_color": String(d.get("border_color", "#C9A75A")),
			"is_debuff": bool(d.get("is_debuff", false)),
			"show_stacks": bool(d.get("show_stacks", false)),
			"icon_path": String(d.get("icon_path", "")),
			"enabled": bool(d.get("enabled", true)),
			"kind": String(d.get("kind", "")),
			"combat_slot": String(d.get("combat_slot", "")),
			"polarity": String(d.get("polarity", "")),
			# BATON_9：StS 六状态的挂载层 / 计数方式 / 是否画在头顶（0 层仍由界面过滤）。
			"family": String(d.get("family", "combat_state")),
			"stack_mode": String(d.get("stack_mode", "value")),
			"display_on_unit": bool(d.get("display_on_unit", false)),
			"order": order,
		}
		order += 1
	return out


func _build_talent_meta(doc: Dictionary) -> Dictionary:
	var out := {}
	for row in doc.get("talents", []):
		var d: Dictionary = row
		var tid := String(d.get("id", ""))
		if tid.is_empty():
			continue
		out[tid] = {
			"name": I18n.t(String(d.get("i18n_name", ""))),
			"badge_color": String(d.get("badge_color", "#3A2E24")),
			"border_color": String(d.get("border_color", "#C9A75A")),
			"is_debuff": bool(d.get("is_debuff", false)),
			"show_stacks": false,
			"icon_path": String(d.get("icon_path", "")),
			"enabled": bool(d.get("enabled", true)),
		}
	return out


func _merge_fx_dict() -> Dictionary:
	var screen := Vector2.ZERO
	if _merge_fx_tile > 0:
		screen = screen_pos_of_tile(_merge_fx_tile)
	return {"serial": merge_fx_serial, "tile": _merge_fx_tile, "screen": screen}


# ===========================================================================
# 输入
# ===========================================================================
## CAMP_REFORGE_04：建筑拖动的松手在这里收口。
## 为什么不用 `_unhandled_input`：松在 HUD / 手牌 / 出征按钮上时事件会被 Control 吃掉，
## 那样建筑会停在"拖到一半"的状态。这里先拿一次，处理完标记已消费，绝不重复发命令。
func _input(event: InputEvent) -> void:
	if _handle == 0:
		return
	if event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		if mb.button_index == MOUSE_BUTTON_LEFT and not mb.pressed:
			if _bld_drag_from > 0:
				_finish_building_drag(mb.position)
				get_viewport().set_input_as_handled()
			elif _bld_swallow_release:
				_bld_swallow_release = false
				get_viewport().set_input_as_handled()


func _unhandled_input(event: InputEvent) -> void:
	if _handle == 0:
		return
	# 2026-12-13 BATON_H1：巡礼期间 Space / 点击 = 立即快进到开战状态。
	# 宽限期内的那一下（比如点【结束规划】的抬手）不算跳过。
	if _battle_intro_active():
		var skip := false
		if event is InputEventKey:
			var kb := event as InputEventKey
			skip = kb.pressed and not kb.echo and (kb.keycode == KEY_SPACE or kb.keycode == KEY_ESCAPE)
		elif event is InputEventMouseButton:
			skip = (event as InputEventMouseButton).pressed
		if skip and _battle_scene != null and is_instance_valid(_battle_scene) \
				and bool(_battle_scene.call("intro_can_skip")):
			_skip_battle_intro()
			return
	# 分伤态：战场输入全部走双模分配（框选 / 箭头 / 右键取消），不再选格子/拖牌
	if phase_name == "allocation":
		_allocation_input(event)
		return
	if event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		_mouse_pos = mb.position
		if mb.button_index == MOUSE_BUTTON_WHEEL_UP and mb.pressed:
			_zoom(1.0 / 1.14)
			return
		if mb.button_index == MOUSE_BUTTON_WHEEL_DOWN and mb.pressed:
			_zoom(1.14)
			return
		if mb.button_index == MOUSE_BUTTON_LEFT:
			if mb.pressed:
				_drag_from = mb.position
				_dragging = false
				_begin_building_press(mb.position)
			else:
				_finish_left(mb.position)
			return
		if mb.button_index == MOUSE_BUTTON_RIGHT and mb.pressed:
			if _bld_drag_from > 0:
				_cancel_building_drag()
				_clear_building_selection()
				return
			_right_click(mb.position)
			return
	if event is InputEventMouseMotion:
		var mm := event as InputEventMouseMotion
		_mouse_pos = mm.position
		# 建筑拖动按"已经按下过建筑"的状态机推进，不依赖 button_mask：
		# 无头注入的 MouseMotion 不带按键位，靠 mask 判断会让拖动在自检里永远不成立。
		if _bld_drag_from > 0:
			if mm.position.distance_to(_drag_from) > 6.0 and not _bld_drag_active:
				_bld_drag_active = true
				_select_building(_bld_drag_from, false)
			if _bld_drag_active:
				_update_building_aim(mm.position)
		if mm.button_mask & MOUSE_BUTTON_MASK_LEFT:
			if mm.position.distance_to(_drag_from) > 6.0:
				_dragging = true
		if armed_card != "" and _planning_scene != null:
			var g: Vector3 = _planning_scene.call("ground_at_screen", mm.position)
			_hover_tile = int(_planning_scene.call("tile_at", g.x, g.z))
			_planning_scene.call("set_hover_tile", _hover_tile)
		return
	if event is InputEventKey:
		var k := event as InputEventKey
		if not k.pressed or k.echo:
			return
		match k.keycode:
			KEY_1:
				set_time_scale(1.0)
			KEY_2:
				set_time_scale(2.0)
			KEY_3:
				set_time_scale(3.0)
			KEY_SPACE:
				select_all_squads()
			KEY_ESCAPE:
				if _bld_drag_from > 0:
					_cancel_building_drag()
					_clear_building_selection()
				elif _has_selected_card():
					cancel_selected_card()
				elif armed_card != "":
					cancel_arm()
				elif _inspector_locked:
					_clear_building_selection()
					_clear_tile_detail()
					_close_tooltips(true)
				elif _sel_bld_from > 0:
					_clear_building_selection()
				else:
					_clear_tile_detail()
					_close_tooltips(true)
			KEY_ENTER:
				begin_execution()


## 顿帧改的是全局 Engine.time_scale：节点被释放时必须复位，否则整局都会变慢。
func _exit_tree() -> void:
	if AudioManager.current != "MAP_MARCH":
		AudioManager.transition("")


func _zoom(factor: float) -> void:
	if _active_scene == "planning" and _planning_scene != null:
		_planning_scene.get("camera").call("zoom_by", factor)
	elif _active_scene == "battle" and _battle_scene != null:
		_battle_scene.get("camera").call("zoom_by", factor)


func _finish_left(pos: Vector2) -> void:
	# ① 单击选中的手牌（单击吸附模式）：再点一次落点/判定线 = 出牌
	if _has_selected_card():
		if bool(_hud.call("commit_selected_card", pos)):
			_dragging = false
			return
		# 点在不合法处：取消并回弹（StS 手感）
		cancel_selected_card()
		_dragging = false
		return
	# ② 建造牌已武装（旧入口 / 三合一）
	if armed_card != "":
		var tile := _tile_at_screen(pos)
		print("[battle] build click pos=%s tile=%d" % [str(pos), tile])
		if tile > 0:
			_build_at(tile)
		_dragging = false
		return
	# ③ 战斗期拖框选（只读信息）
	if _dragging and _active_scene == "battle":
		box_select_screen(Rect2(_drag_from, pos - _drag_from).abs())
		_dragging = false
		return
	# ④ 规划期：有选中建筑时先解析目标点击（准星/唯一合法动作直接执行）；否则点选建筑查看、点棋盘外取消
	if _active_scene == "planning":
		var tile2 := _tile_at_screen(pos)
		if _sel_bld_from > 0 and tile2 > 0 and tile2 != _sel_bld_from:
			if _try_selected_tile_click(tile2, pos):
				_dragging = false
				return
		if tile2 > 0:
			# 点在格子上：若该格有建筑且不是当前选中目标则选中新建筑，否则看详情
			var info_t: Dictionary = _mdl.call("CampaignTileInfo", _handle, tile2)
			var b_inst := int(info_t.get("building_instance", 0))
			if b_inst > 0 and (_sel_bld_from == 0 or tile2 != _sel_bld_from) and not _sel_has_op_on(tile2):
				_select_building(tile2, true)
			elif b_inst > 0 and _sel_bld_from == 0:
				_select_building(tile2, true)
			else:
				select_tile(tile2)
		else:
			_clear_building_selection()
			_clear_tile_detail()
			pick_at_screen(pos)
		return
	pick_at_screen(pos)


func _right_click(pos: Vector2) -> void:
	if _sel_bld_from > 0:
		_clear_building_selection()
		return
	if _has_selected_card():
		cancel_selected_card()
		return
	if armed_card != "":
		cancel_arm()
		return
	pick_at_screen(pos)
	status_text = ""


# ===========================================================================
# CAMP_REFORGE_04：建筑拖动（按下 → 阈值 → 预览 → 松手执行 / 取消）
# ===========================================================================
## 按下时只登记"按到了哪座建筑"，不改变任何状态；超过 6px 才算拖动。
func _begin_building_press(pos: Vector2) -> void:
	_reset_building_drag()
	_bld_swallow_release = false
	if _active_scene != "planning" or phase_name != "planning" or _switching or _closing:
		return
	if _has_selected_card() or armed_card != "":
		return
	var tile := _tile_at_screen(pos)
	if tile <= 0 or _handle == 0:
		return
	var info: Dictionary = _mdl.call("CampaignTileInfo", _handle, tile)
	if not bool(info.get("ok", false)):
		return
	var bid := int(info.get("building_instance", 0))
	if bid <= 0:
		return
	_bld_drag_from = tile
	_bld_drag_id = bid
	_bld_target_id = 0
	_bld_drag_active = false
	_bld_preview = {}


## 拖动中每帧只问 Model（预览纯只读），把结果交给棋盘层画 + HUD 写提示。
func _update_building_aim(pos: Vector2) -> void:
	if _bld_drag_from <= 0 or _handle == 0:
		return
	var to := _tile_at_screen(pos)
	if to <= 0 or to == _bld_drag_from:
		# 拖回原格 / 拖出棋盘 = 取消语义：清掉目标高亮，松手不会发命令。
		_bld_preview = {}
		_bld_target_id = 0
		support_probe = "tile=0 out=none in=none"
		if _planning_scene != null and is_instance_valid(_planning_scene):
			_planning_scene.call("clear_building_aim")
			building_aim_probe = String(_planning_scene.call("building_aim_text"))
		if _hud != null and is_instance_valid(_hud) and _hud.has_method("hide_building_hint"):
			_hud.call("hide_building_hint")
		return
	var prev: Dictionary = _mdl.call("CampaignBuildingOpPreview", _handle,
		_bld_drag_from, to, _bld_drag_id, 0)
	_bld_preview = prev
	_bld_target_id = int(prev.get("to_id", 0))
	# CAMP_REFORGE_05B：拖动支援建筑时，探针实时反映"候选落点上的支援对象"；取消即清空。
	support_probe = TooltipData.drag_support_probe_text(to, prev.get("support_out", [])) \
		if bool(prev.get("ok", false)) else "tile=%d out=none in=none" % to
	if _planning_scene != null and is_instance_valid(_planning_scene):
		_planning_scene.call("set_building_aim", _bld_drag_from, to,
			String(prev.get("op", "")), bool(prev.get("ok", false)),
			int(prev.get("to_star_after", 0)), bool(prev.get("loses_star", false)))
		building_aim_probe = String(_planning_scene.call("building_aim_text"))
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("show_building_hint"):
		_hud.call("show_building_hint", prev)
		if not bool(prev.get("ok", false)) and to > 0 and _sel_bld_from > 0 and _sel_has_active_on(to) \
				and _hud.has_method("show_active_strategy_hint"):
			_hud.call("show_active_strategy_hint", to, true)


## 松手：未越过阈值 = 点击看详情；越过阈值 = 正式执行（Model 重新核实身份与行动）。
func _finish_building_drag(pos: Vector2) -> void:
	var active := _bld_drag_active
	var from := _bld_drag_from
	var from_id := _bld_drag_id
	var to_id := _bld_target_id
	var to := _tile_at_screen(pos) if active else from
	_reset_building_drag()
	if not active:
		if from > 0 and _active_scene == "planning" and phase_name == "planning":
			var click_tile := _tile_at_screen(pos)
			if click_tile <= 0:
				click_tile = from
			if _sel_bld_from > 0 and click_tile != _sel_bld_from and _try_selected_tile_click(click_tile, pos):
				return
			var pick_t := from if click_tile == from or not _tile_has_building(click_tile) else click_tile
			_select_building(pick_t, true)
		return
	if from <= 0 or _handle == 0:
		return
	if to <= 0 or to == from:
		status_text = ""
		_refresh_selection_state()
		return
	# 拖动默认执行移动 / 交换 / 合并（D5 重叠规则）
	if _run_building_op(from, to, from_id, to_id):
		return
	# 无移动/交换/合并时若属于主动目标则执行主动策略，否则给失败反馈并保留选中
	if _sel_bld_from > 0 and _sel_has_active_on(to):
		_execute_active_strategy(_sel_bld_from, to)
		return
	status_text = I18n.t("battle.building.failed")
	_refresh(true)
	_refresh_selection_state()


func _cancel_building_drag() -> void:
	if _bld_drag_from <= 0:
		return
	# 右键取消时左键还按着：吞掉紧接着的那次左键松手，绝不误发选格/出牌。
	_bld_swallow_release = _bld_drag_active
	_reset_building_drag()
	status_text = ""


func _reset_building_drag() -> void:
	_bld_drag_from = 0
	_bld_drag_id = 0
	_bld_target_id = 0
	_bld_drag_active = false
	_bld_preview = {}
	support_probe = "tile=0 out=none in=none"
	if _planning_scene != null and is_instance_valid(_planning_scene):
		_planning_scene.call("clear_building_aim")
		building_aim_probe = String(_planning_scene.call("building_aim_text"))
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("hide_building_hint"):
		_hud.call("hide_building_hint")


# ===========================================================================
# CAMP_REFORGE_06B：常驻建筑蓝图 —— 拖放新建 / 同类直接升星（规则与判定全在 Model）
# ===========================================================================
## 拖动开始（蓝图栏越过阈值后发来）：只清掉互斥输入并让 Model 给出合法目标高亮，不改任何权威状态。
func _board_cells_text() -> String:
	var list: Array = _board_rows.duplicate()
	list.sort_custom(func(a, b): return int((a as Dictionary).get("tile", 0)) < int((b as Dictionary).get("tile", 0)))
	var parts := PackedStringArray()
	for raw in list:
		var b: Dictionary = raw
		parts.append("(%d,%d)%s★%d:a%d" % [int(b.get("col", -1)), int(b.get("row", -1)),
			String(b.get("id", "")), int(b.get("star", 0)), int(b.get("actions_left", 0))])
	return "n=%d %s" % [list.size(), " ".join(parts)]


## 截图/自检专用（CAMP_REFORGE_06B 旧夹具迁移）：用**正式蓝图命令**在首轮 0 费搭出历史过渡营地
## （A2 兵营 + B1 农场 + A4 哨塔，即 05B 过渡布局）。只服务旧夹具/旧检查的显式测试初态；
## 06B 正式交互夹具必须走真实拖放（bp_drag），不得用本函数冒充拖放成功。
func debug_apply_transition_camp() -> bool:
	if _handle == 0 or _mdl == null or phase_name != "planning" or _active_scene != "planning":
		return false
	# BATON_08：旧夹具改用真实手牌建筑牌（空格新建 1★）搭出过渡营地 A2 兵营 + B1 农场 + A4 哨塔。
	var steps := [["build_barracks", 3], ["build_farm", 7], ["build_watchtower", 5]]
	for step in steps:
		var grant: Dictionary = _mdl.call("CampaignDebugGrantCard", _handle, String(step[0]))
		if not bool(grant.get("ok", false)):
			return false
		var res: Dictionary = _mdl.call("CampaignPlayAt", _handle, String(grant.get("token", "")), int(step[1]))
		var play: Dictionary = res.get("play", {})
		if not bool(play.get("ok", false)):
			return false
		_state = res
	_arena = _mdl.call("BattleArenaInfo", _handle)
	if _planning_scene != null and is_instance_valid(_planning_scene):
		_planning_scene.call("update_arena", _arena)
	_drain_board_events()
	_view = _mdl.call("BattleSnapshot", _handle)
	_refresh(true)
	text_probes()
	return true


func _has_selected_card() -> bool:
	return _hud != null and is_instance_valid(_hud) and _hud.has_method("has_selected_card") \
		and bool(_hud.call("has_selected_card"))


func _tile_at_screen(pos: Vector2) -> int:
	if _active_scene == "planning" and _planning_scene != null:
		var hit: Dictionary = _planning_scene.call("aim_tile_at_screen", pos)
		return int(hit.get("tile", 0))
	return 0


func ground_at_screen(pos: Vector2) -> Vector3:
	if _active_scene == "planning" and _planning_scene != null:
		return _planning_scene.call("ground_at_screen", pos)
	if _active_scene == "battle" and _battle_scene != null and is_instance_valid(_battle_scene):
		return _battle_scene.call("ground_at_screen", pos)
	return Vector3.ZERO


func tile_at(x: float, z: float) -> int:
	if _active_scene == "planning" and _planning_scene != null:
		return int(_planning_scene.call("tile_at", x, z))
	return 0


func pick_at_screen(pos: Vector2) -> void:
	var p := ground_at_screen(pos)
	var id := int(_mdl.call("BattlePickWorld", _handle, p.x, p.z, 0, 0.8))
	_selected.clear()
	if id > 0:
		_selected.append(id)
		# 点击也是"单体聚焦"的入口（与悬停共用同一张情报卡，不附带格子外围信息）
		if phase_name == "battle" and _active_scene == "battle":
			_show_focus_for(id)


func box_select_screen(rect: Rect2) -> void:
	_selected.clear()
	var cam: Camera3D = _active_camera()
	if cam == null:
		return
	for s in _view.get("units", []):
		var sq: Dictionary = s
		if int(sq.get("side", 0)) != 0:
			continue
		var sp := cam.unproject_position(Vector3(float(sq.get("x", 0.0)), 1.0, float(sq.get("z", 0.0))))
		if rect.has_point(sp):
			_selected.append(int(sq.get("id", 0)))


func select_all_squads() -> void:
	_selected.clear()
	for s in _view.get("units", []):
		var sq: Dictionary = s
		if int(sq.get("side", 0)) == 0:
			_selected.append(int(sq.get("id", 0)))


func clear_selection() -> void:
	_selected.clear()


func context_order_screen(_pos: Vector2, _world: Vector3) -> void:
	status_text = ""


func order_selected(_order: String, _world: Vector3 = Vector3.ZERO, _target: int = -1) -> void:
	status_text = ""


# ===========================================================================
# 格子详情（规划期：悬停预览 0.12s / 左键锁定）
# ===========================================================================
func select_tile(tile: int) -> void:
	if _active_scene != "planning" or _handle == 0 or tile <= 0:
		return
	_show_inspector(tile, true)


func _clear_tile_detail() -> void:
	_close_inspector()


func tile_info(tile: int) -> Dictionary:
	if _handle == 0:
		return {}
	return _mdl.call("CampaignTileInfo", _handle, tile)


# ===========================================================================
# 手牌 / 点击吸附（HUD 转发）
# ===========================================================================
func cancel_selected_card() -> void:
	if _hud != null and is_instance_valid(_hud) and _hud.has_method("cancel_selected_card"):
		_hud.call("cancel_selected_card")
	set_aim_tile(0, "none")


func _active_camera() -> Camera3D:
	if _active_scene == "planning" and _planning_scene != null and is_instance_valid(_planning_scene):
		return _planning_scene.get("camera").get("camera")
	if _active_scene == "battle" and _battle_scene != null and is_instance_valid(_battle_scene):
		return _battle_scene.get("camera").get("camera")
	return null


# ===========================================================================
# 屏幕坐标（截图/自检）
# ===========================================================================
func screen_pos_of_enemy() -> Vector2:
	if _active_scene == "battle" and _battle_scene != null:
		return _battle_scene.call("screen_pos_of_enemy", _view)
	return Vector2(-1.0, -1.0)


# ===========================================================================
# 截图/自检钩子（只加速，不绕规则）
# ===========================================================================
## ===========================================================================
## CAMP_REFORGE_07：只读运行期探针。数据源 = Model 的 BattleSnapshot / BattleStep events，不重推公式。
## ===========================================================================
func _reset_reforge07_probe() -> void:
	_reforge07_first_contact_t = -1.0
	_reforge07_first_hit_target = ""
	_reforge07_first_tower_hit_t = -1.0
	_reforge07_first_tower_fire_t = -1.0
	_reforge07_first_tower_death_t = -1.0
	_reforge07_first_hit_source = ""
	_reforge07_tower_damage_taken = 0.0
	_reforge07_tower_damage_dealt = 0.0
	_reforge07_tower_dead_ids = []
	reforge07_first_contact_sec = -1.0
	reforge07_first_tower_hit_sec = -1.0
	reforge07_first_tower_fire_sec = -1.0
	reforge07_first_tower_death_sec = -1.0
	reforge07_tower_damage_taken = 0.0
	reforge07_tower_damage_dealt = 0.0
	reforge07_player_towers = 0
	reforge07_enemy_towers = 0
	reforge07_alive_player_towers = 0
	reforge07_alive_enemy_towers = 0
	reforge07_player_units = 0
	reforge07_enemy_units = 0
	reforge07_dead_enemy_towers = 0
	reforge07_dead_towers_total = 0
	reforge07_dead_player_towers = 0
	reforge07_post_death_retarget = 0
	reforge07_post_death_advance = 0
	reforge07_post_death_ok = 0
	reforge07_battle_time = 0.0
	reforge07_front_probe = "front=none"
	reforge07_player_front_ok = 0
	reforge07_enemy_front_ok = 0
	reforge07_player_front_gap = 0.0
	reforge07_enemy_front_gap = 0.0
	reforge07_formation_front_probe = "formation=none"
	reforge07_formation_player_front_ok = 0
	reforge07_formation_enemy_front_ok = 0
	reforge07_formation_player_gap = 0.0
	reforge07_formation_enemy_gap = 0.0
	reforge07_enemy_front_seen_ok = 0
	reforge07_enemy_front_seen_guard = 0
	reforge07_enemy_front_seen_gap = 0.0
	_reforge07_formation_captured = false
	reforge07_tower_event_probe = "tower_events=none"
	reforge07_alloc_probe = "alloc=none"
	reforge07_alloc_pool = 0
	reforge07_alloc_live_pop = 0
	reforge07_alloc_self_consistent = 0
	reforge07_confirm_probe = "confirm=none"
	reforge07_confirm_applied = 0
	reforge07_confirm_hp_before = 0
	reforge07_confirm_hp_after = 0
	reforge07_confirm_hp_delta = 0
	reforge07_confirm_block_before = 0
	reforge07_confirm_block_after = 0
	reforge07_confirm_hp_eq = 0
	reforge07_battle_outcome = ""
	reforge07_battle_finished = 0
	reforge07_repeat_probe = "repeat=none"
	reforge07_repeat_ok = 0
	reforge07_repeat_same = 0
	reforge07_death_stamp_on = 0
	_reforge07_prev_tower_hp = {}
	_reforge07_prev_tower_damage = {}
	_reforge07_seen_towers = {}
	_reforge07_dead_info = {}
	_reforge07_tower_hit_by = {}
	_reforge07_unit_side = {}
	_reforge07_unit_last_x = {}
	_reforge07_pending_sources = {}
	_reforge07_post_retarget_ids = {}
	_reforge07_post_advance_ids = {}
	_reforge07_damage_taken_acc = 0.0
	_reforge07_result_captured = false
	reforge07_probe = "phase=none"
	reforge07_contact_probe = "contact=none"
	reforge07_tower_probe = "towers=none"

func _reforge07_tower_by_id(uid: int) -> Dictionary:
	for raw in _view.get("units", []):
		var u: Dictionary = raw
		if int(u.get("id", 0)) == uid:
			return u
	return {}

func _reforge07_unit_by_id(uid: int) -> Dictionary:
	for raw in _view.get("units", []):
		var u: Dictionary = raw
		if int(u.get("id", 0)) == uid:
			return u
	return {}

func _reforge07_record_hits(events: Array) -> void:
	var step_t := float(_view.get("time", 0.0))
	for raw in events:
		var e: Dictionary = raw
		var amount := float(e.get("amount", 0.0))
		if amount <= 0.0:
			continue
		var target_id := int(e.get("target_id", 0))
		var source_id := int(e.get("source_id", -1))
		var tgt := _reforge07_tower_by_id(target_id)
		if _reforge07_first_contact_t < 0.0:
			_reforge07_first_contact_t = float(e.get("t", step_t))
		if _reforge07_first_hit_target == "":
			_reforge07_first_hit_target = String(tgt.get("unit_id", "id_%d" % target_id)) if bool(tgt.get("is_tower", false)) else "unit_%d" % target_id
			_reforge07_first_hit_source = String(e.get("source_unit_id", ""))
			if _reforge07_first_hit_source == "":
				_reforge07_first_hit_source = "unknown"
		if bool(tgt.get("is_tower", false)):
			if _reforge07_first_tower_hit_t < 0.0:
				_reforge07_first_tower_hit_t = float(e.get("t", step_t))
			# 累计真实承伤（单调累加，塔阵亡后从快照消失也不丢账）
			_reforge07_damage_taken_acc += amount
			if source_id >= 0:
				_reforge07_tower_hit_by[source_id] = target_id
				if not _reforge07_unit_side.has(source_id):
					var src := _reforge07_unit_by_id(source_id)
					if not src.is_empty():
						_reforge07_unit_side[source_id] = int(src.get("side", -1))
		# 塔亡后的真实转火：原攻击者在后续 tick 命中另一目标
		if source_id >= 0 and _reforge07_pending_sources.has(source_id):
			var pend: Dictionary = _reforge07_pending_sources[source_id]
			if target_id != int(pend.get("dead_id", -1)):
				_reforge07_post_retarget_ids[source_id] = true

func _reforge07_record_view() -> void:
	var now_t := float(_view.get("time", 0.0))
	var tower_now := {}
	var unit_now := {}
	var damage_dealt := 0.0
	for raw in _view.get("units", []):
		var u: Dictionary = raw
		var uid := int(u.get("id", 0))
		var side := int(u.get("side", 0))
		unit_now[uid] = true
		_reforge07_unit_side[uid] = side
		_reforge07_unit_last_x[uid] = float(u.get("x", 0.0))
		if not bool(u.get("is_tower", false)):
			continue
		tower_now[uid] = side
		var hp := float(u.get("hp", 0.0))
		var dealt := float(u.get("damage_dealt", 0.0))
		if not _reforge07_seen_towers.has(uid):
			_reforge07_seen_towers[uid] = side
		damage_dealt += dealt
		if dealt > float(_reforge07_prev_tower_damage.get(uid, 0.0)) and _reforge07_first_tower_fire_t < 0.0:
			_reforge07_first_tower_fire_t = now_t
		if _reforge07_prev_tower_hp.has(uid) and hp < float(_reforge07_prev_tower_hp[uid]) and _reforge07_first_tower_hit_t < 0.0:
			_reforge07_first_tower_hit_t = now_t
		_reforge07_prev_tower_hp[uid] = hp
		_reforge07_prev_tower_damage[uid] = dealt
		if hp <= 0.0001 and not _reforge07_tower_dead_ids.has(uid):
			_reforge07_tower_dead_ids.append(uid)
	# 真实阵亡 = 曾经在场、上一帧后从存活快照消失的塔（KillUnit 把 WasAlive 置 false，View 不再列出）
	for raw_id in _reforge07_seen_towers.keys():
		var tid := int(raw_id)
		if tower_now.has(tid) or _reforge07_dead_info.has(tid):
			continue
		var dead_side := int(_reforge07_seen_towers[raw_id])
		_reforge07_dead_info[tid] = {"t": now_t, "side": dead_side}
		if _reforge07_first_tower_death_t < 0.0:
			_reforge07_first_tower_death_t = now_t
		if not _reforge07_tower_dead_ids.has(tid):
			_reforge07_tower_dead_ids.append(tid)
		# 登记原攻击这座塔的单位：死亡时刻的位置作为"继续推进"基线
		for raw_sid in _reforge07_tower_hit_by.keys():
			var sid := int(raw_sid)
			if int(_reforge07_tower_hit_by[raw_sid]) != tid or _reforge07_pending_sources.has(sid):
				continue
			var att_side := int(_reforge07_unit_side.get(sid, -1))
			if att_side < 0 or not unit_now.has(sid):
				continue
			_reforge07_pending_sources[sid] = {
				"dead_id": tid,
				"side": att_side,
				"x": float(_reforge07_unit_last_x.get(sid, 0.0)),
			}
	# 塔亡后：原攻击者若向玩家侧推进 >0.5m 记一次"继续推进"；已阵亡/退场的移出待观察
	for raw_sid2 in _reforge07_pending_sources.keys():
		var sid2 := int(raw_sid2)
		if not unit_now.has(sid2):
			_reforge07_pending_sources.erase(raw_sid2)
			continue
		var pend2: Dictionary = _reforge07_pending_sources[raw_sid2]
		var cur_x := float(_reforge07_unit_last_x.get(sid2, 0.0))
		var base_x := float(pend2.get("x", 0.0))
		if int(pend2.get("side", -1)) == 1:
			if cur_x < base_x - 0.5:
				_reforge07_post_advance_ids[sid2] = true
		elif int(pend2.get("side", -1)) == 0:
			if cur_x > base_x + 0.5:
				_reforge07_post_advance_ids[sid2] = true
	_reforge07_tower_damage_dealt = damage_dealt

func _reforge07_counts() -> Dictionary:
	var out := {"p_units": 0, "e_units": 0, "p_towers": 0, "e_towers": 0, "p_alive_towers": 0, "e_alive_towers": 0, "p_alive_units": 0}
	for raw in _view.get("units", []):
		var u: Dictionary = raw
		var tower := bool(u.get("is_tower", false))
		var side := int(u.get("side", 0))
		var alive := bool(u.get("alive", true))
		if tower:
			if side == 0:
				out["p_towers"] += 1
				if alive: out["p_alive_towers"] += 1
			else:
				out["e_towers"] += 1
				if alive: out["e_alive_towers"] += 1
		else:
			if side == 0:
				out["p_units"] += 1
				if alive: out["p_alive_units"] += 1
			else:
				out["e_units"] += 1
	return out

func _reforge07_front_side(side: int) -> Dictionary:
	var g_n := 0
	var o_n := 0
	var m_n := 0
	var r_n := 0
	var s_n := 0
	var g_min := INF
	var g_max := -INF
	var o_min := INF
	var o_max := -INF
	for raw in _view.get("units", []):
		var u: Dictionary = raw
		if int(u.get("side", 0)) != side or not bool(u.get("alive", true)):
			continue
		var x := float(u.get("x", 0.0))
		if bool(u.get("is_guard", false)):
			g_n += 1
			g_min = minf(g_min, x)
			g_max = maxf(g_max, x)
		else:
			o_n += 1
			o_min = minf(o_min, x)
			o_max = maxf(o_max, x)
			match String(u.get("tier", "")):
				"melee": m_n += 1
				"ranged": r_n += 1
				"siege": s_n += 1
	var gap := 0.0
	var ok := false
	if g_n > 0:
		if side == 0:
			gap = g_min - o_max if o_n > 0 else 999.0
			ok = o_n == 0 or gap > 0.005
		else:
			gap = o_min - g_max if o_n > 0 else 999.0
			ok = o_n == 0 or gap > 0.005
		if o_n == 0:
			gap = 0.0
	return {"guard": g_n, "off": o_n, "melee": m_n, "ranged": r_n, "siege": s_n, "gap": gap, "ok": ok}

func _reforge07_parse_applied(summary: String) -> int:
	var colon := summary.find(":")
	var at := summary.find("@")
	if colon >= 0 and at > colon:
		var raw := summary.substr(colon + 1, at - colon - 1)
		if raw.is_valid_int():
			return int(raw)
	return 0

func _reforge07_first_enemy_field(key: String) -> int:
	var en: Array = _state.get("enemies", [])
	if en.is_empty():
		return 0
	var e0: Dictionary = en[0]
	return int(e0.get(key, 0))

func _reforge07_update_result_probes() -> void:
	# 战斗终局是粘性事实：确认后回到下一轮规划（新 PlanningBattle 未开打）也不得被清零
	if bool(_view.get("finished", false)):
		reforge07_battle_finished = 1
		reforge07_battle_outcome = String(_view.get("outcome", reforge07_battle_outcome))
	var alloc: Dictionary = _state.get("allocation", {})
	var pending := bool(alloc.get("pending", false))
	if pending and not _reforge07_result_captured:
		_reforge07_result_captured = true
		reforge07_alloc_pool = int(alloc.get("pool", 0))
		reforge07_alloc_live_pop = int(_state.get("live_army_pop", 0))
		reforge07_alloc_self_consistent = 1 if (reforge07_alloc_pool > 0 and reforge07_alloc_pool == reforge07_alloc_live_pop) else 0
		reforge07_alloc_probe = "pending=1 pool=%d live=%d eq=%d rows=%d enemies=%d" % [
			reforge07_alloc_pool, reforge07_alloc_live_pop, reforge07_alloc_self_consistent,
			(alloc.get("rows", []) as Array).size(), (_state.get("enemies", []) as Array).size()]
		reforge07_confirm_hp_before = _reforge07_first_enemy_field("hp")
		reforge07_confirm_block_before = _reforge07_first_enemy_field("block")
		reforge07_confirm_hp_after = reforge07_confirm_hp_before
		reforge07_confirm_block_after = reforge07_confirm_block_before
	elif _reforge07_result_captured and not pending:
		reforge07_confirm_hp_after = _reforge07_first_enemy_field("hp")
		reforge07_confirm_block_after = _reforge07_first_enemy_field("block")
		reforge07_confirm_hp_delta = reforge07_confirm_hp_before - reforge07_confirm_hp_after
		reforge07_confirm_applied = _reforge07_parse_applied(String(_state.get("allocation_summary", "")))
		reforge07_confirm_hp_eq = 1 if (reforge07_confirm_applied > 0 and reforge07_confirm_hp_delta == reforge07_confirm_applied) else 0
		reforge07_confirm_probe = "applied=%d hp_before=%d hp_after=%d delta=%d eq=%d block_before=%d block_after=%d summary=%s" % [
			reforge07_confirm_applied, reforge07_confirm_hp_before, reforge07_confirm_hp_after,
			reforge07_confirm_hp_delta, reforge07_confirm_hp_eq,
			reforge07_confirm_block_before, reforge07_confirm_block_after,
			String(_state.get("allocation_summary", "none"))]

func _reforge07_update_probes() -> void:
	var c := _reforge07_counts()
	var p0 := float(_view.get("player_hp", 0.0))
	var p1 := float(_view.get("enemy_hp", 0.0))
	var pf := _reforge07_front_side(0)
	var ef := _reforge07_front_side(1)
	reforge07_front_probe = "p_ok=%d p_guard=%d p_off=%d p_melee=%d p_ranged=%d p_siege=%d p_gap=%.2f | e_ok=%d e_guard=%d e_off=%d e_melee=%d e_ranged=%d e_siege=%d e_gap=%.2f" % [
		1 if bool(pf["ok"]) else 0, int(pf["guard"]), int(pf["off"]), int(pf["melee"]), int(pf["ranged"]), int(pf["siege"]), float(pf["gap"]),
		1 if bool(ef["ok"]) else 0, int(ef["guard"]), int(ef["off"]), int(ef["melee"]), int(ef["ranged"]), int(ef["siege"]), float(ef["gap"])]
	reforge07_player_front_ok = 1 if bool(pf["ok"]) else 0
	reforge07_enemy_front_ok = 1 if bool(ef["ok"]) else 0
	reforge07_player_front_gap = float(pf["gap"])
	reforge07_enemy_front_gap = float(ef["gap"])
	if not _reforge07_formation_captured and (_view.get("units", []) as Array).size() > 0:
		_reforge07_formation_captured = true
		reforge07_formation_front_probe = reforge07_front_probe
		reforge07_formation_player_front_ok = reforge07_player_front_ok
		reforge07_formation_enemy_front_ok = reforge07_enemy_front_ok
		reforge07_formation_player_gap = reforge07_player_front_gap
		reforge07_formation_enemy_gap = reforge07_enemy_front_gap
	if int(ef["guard"]) > 0 and bool(ef["ok"]) and reforge07_enemy_front_seen_ok == 0:
		reforge07_enemy_front_seen_ok = 1
		reforge07_enemy_front_seen_guard = int(ef["guard"])
		reforge07_enemy_front_seen_gap = float(ef["gap"])
	reforge07_dead_towers_total = _reforge07_dead_info.size()
	var dead_p := 0
	var dead_e := 0
	for raw_d in _reforge07_dead_info.values():
		var d: Dictionary = raw_d
		if int(d.get("side", -1)) == 0: dead_p += 1
		else: dead_e += 1
	reforge07_dead_player_towers = dead_p
	reforge07_dead_enemy_towers = dead_e
	_reforge07_tower_damage_taken = _reforge07_damage_taken_acc
	reforge07_post_death_retarget = _reforge07_post_retarget_ids.size()
	reforge07_post_death_advance = _reforge07_post_advance_ids.size()
	reforge07_post_death_ok = 1 if (reforge07_post_death_retarget > 0 or reforge07_post_death_advance > 0) else 0
	reforge07_tower_event_probe = "dead=%d dead_p=%d dead_e=%d taken=%.0f death_t=%.2f retarget=%d advance=%d ok=%d" % [
		reforge07_dead_towers_total, dead_p, dead_e, _reforge07_damage_taken_acc, _reforge07_first_tower_death_t,
		reforge07_post_death_retarget, reforge07_post_death_advance, reforge07_post_death_ok]
	reforge07_tower_probe = "p_towers=%d e_towers=%d p_alive_towers=%d e_alive_towers=%d tower_fire_t=%.2f tower_hit_t=%.2f tower_taken=%.0f tower_dealt=%.0f tower_dead=%d tower_death_t=%.2f" % [
		int(c["p_towers"]), int(c["e_towers"]), int(c["p_alive_towers"]), int(c["e_alive_towers"]),
		_reforge07_first_tower_fire_t, _reforge07_first_tower_hit_t,
		_reforge07_tower_damage_taken, _reforge07_tower_damage_dealt, reforge07_dead_towers_total, _reforge07_first_tower_death_t]
	reforge07_first_contact_sec = _reforge07_first_contact_t
	reforge07_first_tower_hit_sec = _reforge07_first_tower_hit_t
	reforge07_first_tower_fire_sec = _reforge07_first_tower_fire_t
	reforge07_first_tower_death_sec = _reforge07_first_tower_death_t
	reforge07_tower_damage_taken = _reforge07_tower_damage_taken
	reforge07_tower_damage_dealt = _reforge07_tower_damage_dealt
	reforge07_player_towers = int(c["p_towers"])
	reforge07_enemy_towers = int(c["e_towers"])
	reforge07_alive_player_towers = int(c["p_alive_towers"])
	reforge07_alive_enemy_towers = int(c["e_alive_towers"])
	reforge07_player_units = int(c["p_units"])
	reforge07_enemy_units = int(c["e_units"])
	reforge07_battle_time = maxf(reforge07_battle_time, float(_view.get("time", 0.0)))
	reforge07_probe = "phase=%s t=%.2f p_units=%d e_units=%d p_towers=%d e_towers=%d p_alive_units=%d p_alive_towers=%d e_alive_towers=%d p_hp=%.0f e_hp=%.0f finished=%d outcome=%s" % [
		battle_phase, float(_view.get("time", 0.0)), int(c["p_units"]), int(c["e_units"]),
		int(c["p_towers"]), int(c["e_towers"]), int(c["p_alive_units"]),
		int(c["p_alive_towers"]), int(c["e_alive_towers"]), p0, p1,
		reforge07_battle_finished, reforge07_battle_outcome]
	# 第一帧/接敌前均显示 none，避免伪造时间点
	if _reforge07_first_contact_t < 0.0 and _reforge07_first_tower_hit_t < 0.0:
		reforge07_contact_probe = "contact=none first_hit=%s first_source=%s" % [_reforge07_first_hit_target if _reforge07_first_hit_target != "" else "none", _reforge07_first_hit_source if _reforge07_first_hit_source != "" else "none"]
	else:
		reforge07_contact_probe = "contact=%.2f first_hit=%s first_source=%s tower_hit_t=%.2f" % [
			_reforge07_first_contact_t, _reforge07_first_hit_target, _reforge07_first_hit_source, _reforge07_first_tower_hit_t]
	reforge07_death_stamp_on = 0
	if _enemy_bar != null and is_instance_valid(_enemy_bar) and _enemy_bar.has_method("death_stage_probe"):
		var ds := String(_enemy_bar.call("death_stage_probe", 0))
		if ds.contains("stamp=1"):
			reforge07_death_stamp_on = 1
	_reforge07_update_result_probes()

## 把本轮战斗**真跑**到收场（BattleStep 一步一步推进，不跳过结算公式），
## 若我方幸存不足 min_survivors 就用真实出兵接口补几名，保证一定进得了分伤态。
## `animate=true` 时保留 BATON_11 的"化光团"过渡（截图用）；默认快进直接换态（历史配方不变）。
## ENV_ART_REFORGE_01 性能遥测（截图/验收读运行时真值，不写死数字）：
##   · FPS / Draw Calls / 图元：Performance 引擎监视器（帧级）；
##   · VRAM / 纹理 / 缓冲：渲染器显存占用（MB）；
##   · 地形探针：草丛 MultiMesh 实例数 / 批次数 / 岩石 / 树。
func debug_env_perf() -> String:
	var fps := Performance.get_monitor(Performance.TIME_FPS)
	var draw := int(Performance.get_monitor(Performance.RENDER_TOTAL_DRAW_CALLS_IN_FRAME))
	var prim := int(Performance.get_monitor(Performance.RENDER_TOTAL_PRIMITIVES_IN_FRAME))
	var vram := Performance.get_monitor(Performance.RENDER_VIDEO_MEM_USED) / 1048576.0
	var tex_m := Performance.get_monitor(Performance.RENDER_TEXTURE_MEM_USED) / 1048576.0
	var buf_m := Performance.get_monitor(Performance.RENDER_BUFFER_MEM_USED) / 1048576.0
	env_perf_probe = "scene=%s fps=%.1f draw_calls=%d primitives=%d vram_mb=%.1f tex_mb=%.1f buf_mb=%.1f %s" % [
		phase_name, fps, draw, prim, vram, tex_m, buf_m, terrain_probe]
	print("[env-perf] %s" % env_perf_probe)
	return env_perf_probe


func debug_finish_battle(min_survivors: int = 3, animate: bool = false,
		cam_dist: float = 0.0, cam_pitch: float = 0.0) -> bool:
	if _handle == 0 or phase_name != "battle":
		return false
	var guard := 0
	while not bool(_view.get("finished", false)) and guard < 900:
		_mdl.call("BattleStep", _handle, 0.1)
		_view = _mdl.call("BattleSnapshot", _handle)
		guard += 1
	var alive := 0
	var px := 0.0
	var pz := 0.0
	var found := false
	for s in _view.get("units", []):
		var u: Dictionary = s
		if int(u.get("side", 0)) != 0 or not bool(u.get("alive", true)):
			continue
		alive += 1
		if not found:
			px = float(u.get("x", 0.0))
			pz = float(u.get("z", 0.0))
			found = true
	if alive < min_survivors:
		if not found:
			px = (float(_arena.get("player_zone_x", -32.0)) + float(_arena.get("enemy_zone_x", 32.0))) * 0.5
		for i in (min_survivors - alive):
			_mdl.call("BattleSpawn", _handle, 0, "alliance_footman", 1, px + (i + 1) * 1.2, pz)
		_view = _mdl.call("BattleSnapshot", _handle)
	if animate and _battle_scene != null and is_instance_valid(_battle_scene):
		# 化光过渡需要真实 3D 模型：先把"补出来的幸存者"刷进单兵层，
		# 让模型与 `_survivor_screen_points` 的位置一一对应（否则场上只有敌军模型可化）。
		_battle_scene.call("refresh", _view, _selected, _status_meta)
		if cam_dist > 0.0:
			# 机位必须在抓屏幕点之前落定，否则光团会用旧机位投影、与模型错位。
			_battle_scene.call("apply_shot_camera",
				{"focus_battle": true, "dist": cam_dist, "pitch": cam_pitch}, _view)
	_finish_round(animate)
	if animate:
		return _settling_morph
	return phase_name == "allocation"


## 截图钩子：规划期 → 打完起手三张征召 → 收规划开战 → 快进到收场 → 进分伤态。
## 全走真实接口（train_card / _swap_to_battle / debug_finish_battle），只省掉转场动画与等待
## （转场是纯表现，跳过它不改变任何规则状态）。`animate=true` 保留胜方化身光团过渡。
## 截图钩子：规划期 → 打完起手三张征召 → 收规划开战 → 快进到收场 → 进分伤态。
## `extra_soldiers` 只给"要点杀一只本体"的验收用（补 3★ 步兵补到 pool > 最厚本体 hp）；
## 普通截图用 0，让 pool = 自然幸存者的 pop_weight（不会超过敌人吸收上限，确认键可点）。
func debug_enter_allocation(animate: bool = false, extra_soldiers: int = 0) -> bool:
	if _handle == 0 or phase_name != "planning":
		return false
	for cid in ["attack_infantry", "attack_infantry", "ambush"]:
		train_card(cid)
	cancel_arm()
	cancel_selected_card()
	phase_name = "battle"
	round_kind = "battle"
	_swap_to_battle()
	if phase_name != "battle":
		return false
	# 单敌收敛后（BATON_5）敌方波次更厚，3 张起手牌会被清光 → 结算直接判负、进不了分伤。
	# BATON_2：补兵数由调用方给（点杀本体要够点数；普通截图不补，避免 pool 溢出导致分不完）。
	for i in extra_soldiers:
		_mdl.call("BattleSpawn", _handle, 0, "alliance_footman", 3, -34.0 + float(i) * 1.2, 0.0)
	if extra_soldiers > 0:
		_view = _mdl.call("BattleSnapshot", _handle)
	return debug_finish_battle(3, animate)


## BATON_11 截图钩子：胜方幸存者**原地化身金色光团**的过渡帧（真实状态机，只是不等待）。
## BATON_F_FIX：补 8 名士兵。敌人意图的 buff 接通后（`strength +1` 真的落到敌兵身上），
## 只打 3 张起手牌会被打光、直接判负 —— 这条自检要演的是"胜方化光 → 分伤"状态机，
## 不是胜负平衡，所以把幸存者补到稳赢（走的是真实 `BattleSpawn`，不改任何数值）。
func debug_enter_orb_morph() -> bool:
	return debug_enter_allocation(true, 8)


## BATON_14 截图钩子：少量幸存者结算（模型与光团都看得清），用于"保留实体发光"验收。
func debug_enter_settle_few(_cam_dist: float = 10.0, _cam_pitch: float = 28.0) -> bool:
	if _handle == 0 or phase_name != "planning":
		return false
	cancel_arm()
	cancel_selected_card()
	set_aim_tile(0, "none")
	_clear_tile_detail()
	_close_tooltips(true)
	phase_name = "battle"
	round_kind = "battle"
	_swap_to_battle()
	if phase_name != "battle":
		return false
	var mid_x := (float(_arena.get("player_zone_x", -60.0))
		+ float(_arena.get("enemy_zone_x", 0.0))) * 0.5
	for i in 3:
		_mdl.call("BattleSpawn", _handle, 0, "alliance_footman", 1, mid_x + float(i - 1) * 1.4, 0.0)
	_view = _mdl.call("BattleSnapshot", _handle)
	# 真跑到收场 + 补足 3 名幸存者（与 debug_finish_battle 同一口径）
	var guard := 0
	while not bool(_view.get("finished", false)) and guard < 900:
		_mdl.call("BattleStep", _handle, 0.1)
		_view = _mdl.call("BattleSnapshot", _handle)
		guard += 1
	var alive := 0
	for raw in _view.get("units", []):
		var u: Dictionary = raw
		if int(u.get("side", 0)) == 0 and bool(u.get("alive", true)):
			alive += 1
	if alive < 3:
		for i in (3 - alive):
			_mdl.call("BattleSpawn", _handle, 0, "alliance_footman", 1,
				mid_x + float(i) * 1.4, 0.0)
		_view = _mdl.call("BattleSnapshot", _handle)
	if _battle_scene != null and is_instance_valid(_battle_scene):
		_battle_scene.call("refresh", _view, _selected, _status_meta)
	_finish_round(true)
	return _settling_morph


## BATON_11 截图钩子（同步版）：把真实战斗推进到收场 → 真结算 → 化光 Tween 同步推进到
## `progress` 秒并暂停。截图准备期间无论 IO 多慢，画面都停在"模型聚光收缩 + 光团浮现"的中间帧。
func debug_enter_orb_morph_frame(progress: float = 0.12) -> bool:
	if _handle == 0 or phase_name != "planning":
		return false
	for cid in ["attack_infantry", "attack_infantry", "ambush"]:
		train_card(cid)
	cancel_arm()
	cancel_selected_card()
	phase_name = "battle"
	round_kind = "battle"
	_swap_to_battle()
	if phase_name != "battle":
		return false
	for i in 8:
		_mdl.call("BattleSpawn", _handle, 0, "alliance_footman", 3, -34.0 + float(i) * 1.2, 0.0)
	_view = _mdl.call("BattleSnapshot", _handle)
	var guard := 0
	while not bool(_view.get("finished", false)) and guard < 900:
		_mdl.call("BattleStep", _handle, 0.1)
		_view = _mdl.call("BattleSnapshot", _handle)
		guard += 1
	var alive := 0
	var px := 0.0
	var pz := 0.0
	var found := false
	var cx := 0.0
	var cz := 0.0
	var cn := 0
	for raw in _view.get("units", []):
		var u: Dictionary = raw
		if int(u.get("side", 0)) != 0 or not bool(u.get("alive", true)):
			continue
		alive += 1
		cx += float(u.get("x", 0.0))
		cz += float(u.get("z", 0.0))
		cn += 1
		if not found:
			px = float(u.get("x", 0.0))
			pz = float(u.get("z", 0.0))
			found = true
	if alive < 3:
		for i in (3 - alive):
			_mdl.call("BattleSpawn", _handle, 0, "alliance_footman", 1, px + (i + 1) * 1.2, pz)
		_view = _mdl.call("BattleSnapshot", _handle)
	# 真实 3D 模型先就位，再抓屏幕点 / 结算 / 化光
	if _battle_scene != null and is_instance_valid(_battle_scene):
		_battle_scene.call("refresh", _view, _selected, _status_meta)
	_pending_orb_points = _survivor_screen_points()
	var n := _pending_orb_points.size()
	if _battle_scene != null and is_instance_valid(_battle_scene):
		_battle_scene.call("hold_on_settle")
	_mdl.call("CampaignSettleRound", _handle)
	_state = _mdl.call("CampaignInfo", _handle)
	_view = _mdl.call("BattleSnapshot", _handle)
	round_kind = "done"
	phase_left = 0.0
	_switching = true
	_settling_morph = true
	var dur := Juice.settle_orb_emerge_duration()
	if _orb_layer != null and is_instance_valid(_orb_layer):
		_orb_layer.call("spawn", _pending_orb_points, Juice.morph_gold_color())
	if _battle_scene != null and is_instance_valid(_battle_scene):
		_battle_scene.call("begin_settle_morph", 0, true, dur)
		_battle_scene.call("debug_step_morph", progress)
		# 截图取景：对准幸存者簇，别让大横幅挡住化光中间帧。
		if cn > 0:
			_battle_scene.call("apply_shot_camera",
				{"focus": [cx / float(cn), cz / float(cn)], "dist": 14.0, "pitch": 30.0}, _view)
	_pending_orb_points = []
	orb_morph_probe = "phase=morph orbs=%d dur=%.2f" % [n, dur]
	_refresh(true)
	# 刷新会把"开战 / 阶段横幅"重新播出来 —— 截图钩子在刷新之后再收掉它们。
	if _hud != null and is_instance_valid(_hud):
		var banner := _hud.find_child("PhaseBanner", true, false) as Control
		if banner != null:
			banner.visible = false
		# 缎带是横幅里独立布局的 PanelContainer：父节点 visible 被重播时，单独再收一次。
		var ribbon := _hud.find_child("Ribbon", true, false) as Control
		if ribbon != null:
			ribbon.visible = false
	if _countdown != null and is_instance_valid(_countdown):
		_countdown.visible = false
	return true


## BATON_11 截图/自检钩子：真实"玩家战败反击"流 —— 不拖任何牌直接开战，
## 我方场上 0 实体 → 列阵结束瞬间被清场 → 敌方幸存者化身暗红光团飞撞左上角头像。
func debug_enter_loss_raid() -> bool:
	if _handle == 0 or phase_name != "planning":
		return false
	cancel_arm()
	cancel_selected_card()
	set_aim_tile(0, "none")
	_clear_tile_detail()
	_close_tooltips(true)
	phase_name = "battle"
	round_kind = "battle"
	_swap_to_battle()
	if phase_name != "battle":
		return false
	var guard := 0
	while not bool(_view.get("finished", false)) and guard < 900:
		_mdl.call("BattleStep", _handle, 0.1)
		_view = _mdl.call("BattleSnapshot", _handle)
		guard += 1
	if not bool(_view.get("finished", false)):
		return false
	_finish_round(true)
	# 截图/自检时这场战斗是瞬时快进的：把仍在播的入场横幅收掉，画面等价于真实战斗 10 秒后的状态。
	if _hud != null and is_instance_valid(_hud):
		var banner := _hud.find_child("PhaseBanner", true, false) as Control
		if banner != null:
			banner.visible = false
		var ribbon := _hud.find_child("Ribbon", true, false) as Control
		if ribbon != null:
			ribbon.visible = false
	if _countdown != null and is_instance_valid(_countdown):
		_countdown.visible = false
	return _loss_active


## BATON_11 截图/自检钩子：连续 10 次受击后，敌我头像是否 100% 归位。
## 走真实的 EnemyStageCell.orb_hit 与 HUD.player_avatar_hit_fx；返回归位是否成功。
func debug_avatar_shake_storm(ticks: int = 10) -> bool:
	if _enemy_bar == null or not is_instance_valid(_enemy_bar):
		return false
	if _hud == null or not is_instance_valid(_hud):
		return false
	avatar_return_probe = "pending"
	for _i in maxi(ticks, 1):
		_enemy_bar.call("orb_hit", 0)
		_hud.call("player_avatar_hit_fx", 1)
	await get_tree().create_timer(0.8, true, false, true).timeout
	return debug_avatar_return_check()


## 同步读取敌我头像当前偏移并写探针（截图第二拍 / --check 用；不做任何动画）。
func debug_avatar_return_check() -> bool:
	if _enemy_bar == null or not is_instance_valid(_enemy_bar):
		return false
	if _hud == null or not is_instance_valid(_hud):
		return false
	var eo := float(_enemy_bar.call("avatar_offset", 0))
	var po := float(_hud.call("player_avatar_offset"))
	var ok := eo >= 0.0 and po >= 0.0 and eo < 0.01 and po < 0.01
	avatar_return_probe = "enemy_off=%.4f player_off=%.4f %s" % [
		eo, po, "PASS" if ok else "FAIL"]
	return ok


## 把点数尽量平均地撒给所有存活敌人（截图要看"多目标撞击"，而且必须刚好分完）。
func debug_allocate_spread() -> bool:
	if phase_name != "allocation" or _alloc_striking:
		return false
	var rows: Array = []
	for r in _state.get("allocation", {}).get("rows", []):
		if bool((r as Dictionary).get("alive", false)):
			rows.append(r)
	if rows.is_empty():
		return false
	# BATON_2：走真实的"整名士兵派发"路径（双模共用），不再直接改 Model 点数。
	var moved := 0
	var guard := 0
	while guard < 128:
		guard += 1
		var any := false
		for r in rows:
			if _assign_one_unit(int((r as Dictionary).get("index", -1))):
				any = true
				moved += 1
		if not any:
			break
	_refresh(true)
	return moved > 0


## BATON_I-1 截图钩子：真实派 2 名士兵 → 系统自动拉出「士兵 → 敌人头像」的瞄准虚线。
func debug_alloc_aim(count: int = 2) -> bool:
	if phase_name != "allocation" or _alloc_striking:
		return false
	if settle_stage != "victory_hold" and settle_stage != "target_select":
		return false
	if _settle_units.is_empty():
		return false
	var target := 0
	for r in _state.get("allocation", {}).get("rows", []):
		if bool((r as Dictionary).get("alive", false)):
			target = int((r as Dictionary).get("index", -1))
			break
	# 走玩家真实按钮的同一条入口（[_on_alloc_step] → _assign_one_unit → Model 草稿）。
	for i in count:
		_on_alloc_step(target, 1)
	_sync_settle_marks()
	_sync_aim_lines()
	_refresh(true)
	return _aim_layer != null and int(_aim_layer.call("line_count")) > 0


## 把剩下的士兵依次派给存活敌人（为了截"预分配状态"这一帧）。
func debug_allocate_all() -> bool:
	if phase_name != "allocation" or _alloc_striking:
		return false
	var moved := 0
	var guard := 0
	while guard < 128:
		guard += 1
		var any := false
		for r in _state.get("allocation", {}).get("rows", []):
			var idx := int((r as Dictionary).get("index", -1))
			if _assign_one_unit(idx):
				any = true
				moved += 1
		if not any:
			break
	_refresh(true)
	return moved > 0


## 截图钩子：把右侧敌人舞台的砸落演出倒回起点再播一次（纯表现，不动规则状态）。
func debug_enemy_drop() -> bool:
	if _enemy_bar == null or not is_instance_valid(_enemy_bar):
		return false
	if not _enemy_bar.has_method("debug_replay_drop"):
		return false
	var ok := bool(_enemy_bar.call("debug_replay_drop"))
	enemy_drop_probe = String(_enemy_bar.call("drop_probe"))
	return ok


## BATON_14 截图钩子：分完 → 确认齐射 → 把白血追赶条定格在"主条已缩、残条未落"的瞬间。
func debug_alloc_strike_trail_frame() -> bool:
	if phase_name != "allocation" or _alloc_striking:
		return false
	if not debug_allocate_spread():
		return false
	if _enemy_bar != null and is_instance_valid(_enemy_bar):
		_enemy_bar.call("debug_hold_trail", true)
	_confirm_allocation()
	return alloc_confirms > 0


## BATON_14 截图钩子：把最低血量敌人一口气喂满并立刻点杀（分批点杀的真实路径）。
func debug_alloc_kill_lowest() -> bool:
	if phase_name != "allocation" or _alloc_striking:
		return false
	var best := -1
	var best_hp := 1 << 30
	for raw in _state.get("allocation", {}).get("rows", []):
		var row: Dictionary = raw
		if not bool(row.get("alive", false)):
			continue
		if int(row.get("hp", 0)) < best_hp:
			best_hp = int(row.get("hp", 0))
			best = int(row.get("index", -1))
	if best < 0:
		return false
	# BATON_2：把士兵整名派给它（Model 金额 = 名下士兵 pop_weight 之和），再走真实发射。
	var guard := 0
	while _assign_one_unit(best) and guard < 64:
		guard += 1
	_refresh(true)
	if _alloc_amount(best) <= 0:
		return false
	return _fire_target(best)


## BATON_I-1 自检读数：结算名册（Model 快照）× Model 实时人口 × 光点总数。
## `units` = 名册人数 / `weight` = 名册 pop_weight 合计 / `live` = Model 的 LiveArmyPop。
func debug_roster_probe() -> String:
	var live := int(_state.get("live_army_pop", -1))
	return "units=%d weight=%d live=%d towers=%d" % [
		_settle_units.size(), _units_total_weight(), live, _count_tower_survivors()]


## 场上还活着的防御塔座数（只用于探针：证明塔被排除在名册外）。
func _count_tower_survivors() -> int:
	var n := 0
	for raw in _view.get("units", []):
		var u: Dictionary = raw
		if bool(u.get("is_tower", false)) and bool(u.get("alive", true)):
			n += 1
	return n


## 截图/自检钩子：三格敌人的累积伤害读数（验证"单一标签、原位累加"）。
func debug_cum_probe() -> String:
	if _enemy_bar == null or not is_instance_valid(_enemy_bar):
		return "cum=off"
	var parts: Array[String] = []
	for i in 3:
		parts.append(String(_enemy_bar.call("cumulative_probe", i)))
	return " | ".join(parts)


func debug_raid_probe() -> String:
	return loss_raid_probe


func debug_shatter_probe() -> String:
	return enemy_shatter_probe


## BATON_I-1 自检读数：鞭尸四段（战败章 / 裂纹阶段 / 碎片数 / 累积数字）。
func debug_death_stage() -> String:
	if _enemy_bar == null or not is_instance_valid(_enemy_bar):
		return "stamp=0 crack=0 shards=0 cum=0"
	var parts: Array[String] = []
	for i in 3:
		parts.append(String(_enemy_bar.call("death_stage_probe", i)))
	return " | ".join(parts)


## BATON_14 截图钩子：玩家战败反击 + 定格玩家白血追赶条。
func debug_enter_loss_raid_trail_frame() -> bool:
	var ok := debug_enter_loss_raid()
	if ok and _hud != null and is_instance_valid(_hud) and _hud.has_method("debug_hold_hp_trail"):
		_hud.call("debug_hold_hp_trail", true)
	return ok


## 只分掉一部分（前两名各派一名士兵），池子里还留着 —— 截图要看"预分配 + 还有余量"。
func debug_allocate_partial() -> bool:
	if phase_name != "allocation" or _alloc_striking:
		return false
	var touched := 0
	for r in _state.get("allocation", {}).get("rows", []):
		if touched >= 2:
			break
		var row: Dictionary = r
		if not bool(row.get("alive", false)):
			continue
		if _assign_one_unit(int(row.get("index", -1))):
			touched += 1
	_refresh(true)
	return touched > 0


## 截图钩子：在战场上立 N 座敌方防御塔（走生产路径，只是绕开意图抽取）。
## CAMP_REFORGE_07：仅用于截图/自检的**真实战斗步进**（每步 0.05s 走正式 BattleStep，不绕过任何规则）。
## 返回 true = 至少推进了一个 tick；不直接改写 Model，不伪造伤害或阵型。
func debug_reforge07_advance(seconds: float = 1.0) -> bool:
	if _handle == 0 or phase_name != "battle":
		return false
	var guard := 0
	var max_steps := int(ceil(maxf(seconds, 0.0) / 0.05))
	while guard < max_steps and not bool(_view.get("finished", false)):
		var step: Dictionary = _mdl.call("BattleStep", _handle, 0.05)
		_reforge07_record_hits(step.get("events", []))
		_view = _mdl.call("BattleSnapshot", _handle)
		battle_phase = String(_view.get("phase", ""))
		_reforge07_record_view()
		guard += 1
	if _view.has("time"):
		reforge07_battle_time = float(_view.get("time", reforge07_battle_time))
	_reforge07_update_probes()
	_refresh(true)
	return guard > 0


## CAMP_REFORGE_07 二次确认幂等探针：真实再调一次 Model 的整单确认入口，必须被 already_confirmed 拒绝，
## 且敌人本体 / 草稿 / 战报三份快照逐字节不变（不产生额外扣血、死亡、发奖或推进）。
func debug_reforge07_repeat_confirm() -> bool:
	if _handle == 0:
		return false
	var enemies_before := JSON.stringify(_state.get("enemies", []))
	var alloc_before := JSON.stringify(_state.get("allocation", {}))
	var summary_before := String(_state.get("allocation_summary", ""))
	var hp_before := _reforge07_first_enemy_field("hp")
	var block_before := _reforge07_first_enemy_field("block")
	var res: Dictionary = _mdl.call("CampaignConfirmAllocation", _handle)
	_state = _mdl.call("CampaignInfo", _handle)
	var enemies_after := JSON.stringify(_state.get("enemies", []))
	var alloc_after := JSON.stringify(_state.get("allocation", {}))
	var summary_after := String(_state.get("allocation_summary", ""))
	var hp_after := _reforge07_first_enemy_field("hp")
	var block_after := _reforge07_first_enemy_field("block")
	var same := 1 if (enemies_before == enemies_after and alloc_before == alloc_after and summary_before == summary_after) else 0
	reforge07_repeat_ok = 1 if bool(res.get("ok", false)) else 0
	reforge07_repeat_same = same
	reforge07_repeat_probe = "ok=%d reason=%s same=%d hp_before=%d hp_after=%d hp_delta=%d block_before=%d block_after=%d" % [
		reforge07_repeat_ok, String(res.get("reason", "")), same, hp_before, hp_after, hp_before - hp_after, block_before, block_after]
	_refresh(true)
	return same == 1 and reforge07_repeat_ok == 0


func debug_spawn_enemy_towers(n: int = 2) -> bool:
	# CAMP_REFORGE_07：布阵倒计时（战场冻结）同样允许立塔（与正式意图在 BeginFormation 前立塔同口径），
	# 这样敌方塔与敌方兵线在冻结首帧的真实前后关系可被严格探针读取。
	if _handle == 0 or phase_name != "battle":
		return false
	var res: Dictionary = _mdl.call("CampaignSpawnEnemyTowers", _handle, n)
	if not bool(res.get("ok", false)):
		status_text = String(res.get("error", "spawn failed"))
		return false
	_view = _mdl.call("BattleSnapshot", _handle)
	_refresh(true)
	return tower_units_enemy >= n


## 截图钩子：把战斗镜头对准某一方的塔群（side 0 = 我方 / 1 = 敌方）。
## 返回一句话，便于截图日志定位问题。
func debug_focus_towers(side: int, dist: float = 24.0, pitch: float = 34.0) -> String:
	var c := Vector3.ZERO
	var n := 0
	for s in _view.get("units", []):
		var u: Dictionary = s
		if not bool(u.get("is_tower", false)):
			continue
		if int(u.get("side", 0)) != side:
			continue
		c += Vector3(float(u.get("x", 0.0)), 0.0, float(u.get("z", 0.0)))
		n += 1
	if n == 0:
		return "no_tower_units"
	if _battle_scene == null or not is_instance_valid(_battle_scene):
		return "no_battle_scene(active=%s)" % _active_scene
	c /= float(n)
	apply_shot_camera({"focus": [c.x, c.z], "dist": dist, "pitch": pitch})
	return "ok side=%d n=%d focus=%.1f,%.1f" % [side, n, c.x, c.z]


func debug_focus_enemy_towers(dist: float = 24.0, pitch: float = 34.0) -> String:
	return debug_focus_towers(1, dist, pitch)


## 截图钩子：重播一次「真·重洗」演出（弃牌堆一整叠卡背灌回抽牌堆 + 抽牌堆弹跳）。
## 纯表现，不改任何牌堆状态 —— 真正的触发由 Model 的 reshuffle 事件决定（见 hand_sources）。
func debug_reshuffle_show() -> bool:
	if _hud == null or not is_instance_valid(_hud) or not _hud.has_method("replay_reshuffle"):
		return false
	var ok := bool(_hud.call("replay_reshuffle"))
	_refresh(true)
	return ok


## 截图钩子：重播一次阶段横幅（纯表现，不改任何状态）。
func debug_phase_banner(phase: String = "planning") -> bool:
	if _hud == null or not is_instance_valid(_hud) or not _hud.has_method("replay_banner"):
		return false
	return bool(_hud.call("replay_banner", phase))


## 截图钩子：规划期直接悬停到某一格（走与真实鼠标同一条连环说明入口）。
func debug_hover_tile(tile: int) -> bool:
	if tile <= 0:
		return false
	var pos := screen_pos_of_tile(tile)
	if pos.x < 0.0:
		return false
	_mouse_pos = pos
	_hover_tile_id = tile
	_hover_timer = _hover_delay
	_show_tile_chain(tile)
	return _tooltip != null and bool(_tooltip.call("is_open"))


## 截图/自检钩子：直接打开某一格的连环说明（仍然只读 Model 数据）。
func debug_hover_tile_chain(tile: int) -> bool:
	return debug_hover_tile(tile)


## 截图/自检钩子：直接打开第 index 名敌人的连环说明（rect 与数据都取真实运行时）。
func debug_hover_enemy(index: int = 0) -> bool:
	if _enemy_bar == null or not is_instance_valid(_enemy_bar):
		return false
	var rect: Rect2 = _enemy_bar.call("avatar_rect_at", index)
	var payload: Dictionary = _enemy_bar.call("chain_payload_at", index)
	if rect.size.x <= 0.0 or payload.is_empty():
		return false
	_on_enemy_chain_requested(rect, payload)
	return true


## 截图/自检钩子：对场上第一座防御塔打开单体聚焦（塔与兵走同一条表现链）。
## 2026-12-12 Baton G-2：**钉住**这张卡 —— 默认机位拉近后，指针不在卡上时宽限一到就会收，
## 截图/自检永远抓不到；钉住后它就像 `debug_pin_focus_unit` 一样稳定可读。
func debug_hover_tower() -> bool:
	for raw in _view.get("units", []):
		var row: Dictionary = raw
		if bool(row.get("is_tower", false)) and bool(row.get("alive", true)):
			if not _show_focus_for(int(row.get("id", -1))):
				return false
			if _hud != null and is_instance_valid(_hud):
				var tip: Variant = _hud.call("tooltip_manager")
				if tip != null and is_instance_valid(tip):
					tip.call("set_pin", true)
			return true
	return false


## BATON_E 截图钩子：给场上第一名我方单兵挂一条控制（slow/stun/root/silence/suppression），
## 然后钉住它的情报卡 —— 验收「本体状态 → 金线 → 单位控制状态」两段网格。
## 返回 true = 真的挂上了；被禁魔领域挡下时返回 false（golem 的免疫是可验证的）。
func debug_cc_preview(cc: String, seconds: float = 6.0, factor: float = 0.6,
		channel: String = "dual_speed", skin_id: String = "") -> bool:
	if _handle == 0:
		return false
	for row in _view.get("units", []):
		var u: Dictionary = row
		if int(u.get("side", 0)) != 0 or not bool(u.get("alive", true)):
			continue
		var res: Dictionary = _mdl.call("BattleApplyControl", _handle, int(u.get("id", 0)),
			cc, "debug_cc", seconds, factor, channel, skin_id)
		_view = _mdl.call("BattleSnapshot", _handle)
		cc_probe = "id=%d cc=%s ok=%d probe=%s" % [
			int(u.get("id", 0)), cc, 1 if bool(res.get("applied", false)) else 0,
			String(res.get("probe", "-"))]
		_refresh(true)
		return bool(res.get("applied", false))
	return false


## 截图/自检钩子：对场上第一名我方单兵打开单体聚焦（MiniInfoCard + 旁侧详述）。
func debug_hover_unit() -> bool:
	for raw in _view.get("units", []):
		var row: Dictionary = raw
		if int(row.get("side", 0)) == 0 and bool(row.get("alive", true)):
			return _show_focus_for(int(row.get("id", -1)))
	return false


## BATON_D 截图钩子：打开单体聚焦并**钉住**（指针不在场也能截到卡 + 卡内状态行）。
func debug_pin_focus_unit() -> bool:
	var ok := debug_hover_unit()
	if ok and _hud != null and is_instance_valid(_hud):
		var tip: Variant = _hud.call("tooltip_manager")
		if tip != null and is_instance_valid(tip):
			tip.call("set_pin", true)
	return ok


## BATON_D 截图钩子：镜头贴到第一名我方单兵的脚下（看地面状态环与星徽共存）。
func debug_camera_on_first_unit(dist: float = 7.0, pitch: float = 40.0) -> bool:
	for raw in _view.get("units", []):
		var row: Dictionary = raw
		if int(row.get("side", 0)) == 0 and bool(row.get("alive", true)):
			apply_shot_camera({
				"focus": [float(row.get("x", 0.0)), float(row.get("z", 0.0))],
				"dist": dist,
				"pitch": pitch,
			})
			return true
	return false


## 截图/自检钩子：从规划期真出一次兵、开战并快进到 combat_active（战斗期单体聚焦用）。
## 仍走真实接口（train_card / _swap_to_battle / BattleStep），只是省掉倒计时与接敌的等待。
func debug_enter_battle_units() -> bool:
	if _handle == 0 or phase_name != "planning":
		return false
	train_card("attack_infantry")
	cancel_arm()
	cancel_selected_card()
	phase_name = "battle"
	round_kind = "battle"
	_swap_to_battle()
	if _active_scene != "battle":
		return false
	_reset_reforge07_probe()
	for _i in 400:
		_mdl.call("BattleStep", _handle, 0.05)
		_view = _mdl.call("BattleSnapshot", _handle)
		battle_phase = String(_view.get("phase", ""))
		if battle_phase == "combat_active":
			break
	_reforge07_update_probes()
	phase_left = _round_seconds
	_refresh(true)
	var alive := 0
	for raw in _view.get("units", []):
		var row: Dictionary = raw
		if int(row.get("side", 0)) == 0 and bool(row.get("alive", true)):
			alive += 1
	return battle_phase == "combat_active" and alive > 0


func spawn_enemy_demo() -> void:
	if _handle == 0:
		return
	var x := (float(_arena.get("player_zone_x", -32.0)) + float(_arena.get("enemy_zone_x", 32.0))) * 0.5
	_mdl.call("BattleSpawn", _handle, 1, "bandit_marauder", 1, x, 0.0)
	_view = _mdl.call("BattleSnapshot", _handle)
	select_all_squads()
	_refresh(true)


func screen_pos_of_friend_unit() -> Vector2:
	if _active_scene == "battle" and _battle_scene != null:
		return _battle_scene.call("screen_pos_of_friend_unit", _view)
	# 规划期：点格子里的第一个我方单兵（训练牌预览）
	var cam := _active_camera()
	if cam == null:
		return Vector2(-1.0, -1.0)
	for s in _view.get("units", []):
		var sq: Dictionary = s
		if int(sq.get("side", 1)) != 0:
			continue
		var p := Vector3(float(sq.get("x", 0.0)), 0.0, float(sq.get("z", 0.0)))
		return cam.unproject_position(p + Vector3(0.0, 0.7, 0.0))
	return Vector2(-1.0, -1.0)


func screen_pos_of_tile(tile: int) -> Vector2:
	if _active_scene == "planning" and _planning_scene != null:
		return _planning_scene.call("screen_pos_of_tile", tile)
	return Vector2(-1.0, -1.0)


## 某格建筑的屏幕包围盒（悬停稳定性自检；没有模型返回空）。
func building_screen_rect(tile: int) -> Rect2:
	if _active_scene == "planning" and _planning_scene != null:
		return _planning_scene.call("building_screen_rect", tile)
	return Rect2()


func screen_pos_of_next_fill() -> Vector2:
	if _active_scene == "planning" and _planning_scene != null:
		return _planning_scene.call("screen_pos_of_next_fill", int(_state.get("next_fill_tile", 0)))
	return Vector2(-1.0, -1.0)


## 右侧敌人舞台的实测矩形（头像 / 血条 / 气泡），--check 用。
func enemy_stage_rects() -> Dictionary:
	if _enemy_bar == null or not is_instance_valid(_enemy_bar):
		return {}
	if not _enemy_bar.has_method("rects"):
		return {}
	return _enemy_bar.call("rects")


func enemy_stage_layout_report() -> String:
	if _enemy_bar == null or not is_instance_valid(_enemy_bar):
		return ""
	if not _enemy_bar.has_method("layout_report"):
		return ""
	return String(_enemy_bar.call("layout_report"))


## 规划期 20 个可建格的屏幕包围盒（外扩半格），用于"敌人舞台 0 压棋盘"的硬校验。
func board_screen_rect() -> Rect2:
	if _active_scene != "planning":
		return Rect2()
	var first := true
	var r := Rect2()
	for row in _shell.get("tiles", []):
		var d: Dictionary = row
		if String(d.get("side", "")) != "player" or String(d.get("role", "")) != "build":
			continue
		var p := screen_pos_of_tile(int(d.get("index", -1)))
		if p.x < 0.0:
			continue
		if first:
			r = Rect2(p, Vector2.ZERO)
			first = false
		else:
			r = r.expand(p)
	if first:
		return Rect2()
	return r.grow(46.0)


# ===========================================================================
# 截图机位
# ===========================================================================
func apply_shot_camera(spec: Dictionary) -> void:
	if _active_scene == "planning" and _planning_scene != null:
		_planning_scene.call("apply_shot_camera", spec)
	elif _active_scene == "battle" and _battle_scene != null:
		_battle_scene.call("apply_shot_camera", spec, _view)


func _battle_centroid() -> Vector3:
	if _active_scene == "battle" and _battle_scene != null:
		return _battle_scene.call("battle_centroid", _view)
	return Vector3.ZERO


# ===========================================================================
# 规划期 5×4 单屏全显探针（--check / 验收报告的唯一入口）
# ===========================================================================
func planning_framing_probe(w: int, h: int, force: Dictionary = {}) -> Dictionary:
	if _planning_scene == null or not is_instance_valid(_planning_scene):
		return {"ok": false, "error": "no_planning_scene"}
	return await _planning_scene.call("planning_framing_probe", w, h, force, _hud_rects(), self)


func _framing_measure() -> Dictionary:
	if _planning_scene == null or not is_instance_valid(_planning_scene):
		return {"ok": false, "error": "no_planning_scene"}
	return _planning_scene.call("framing_measure", _hud_rects(), _hud_top_bar_bottom())


## BATON_F_FIX 反向验错：临时改"塔尖↔顶栏"呼吸像素（证明那条断言不是永远绿灯）。
func set_planning_roof_clear_px(v: float) -> bool:
	if _planning_scene == null or not is_instance_valid(_planning_scene):
		return false
	_planning_scene.call("set_roof_clear_px", v)
	return true


## 呼吸像素读数（自检读它，不在检查里重写 34 这种数）。
func planning_roof_clear_px() -> float:
	if _planning_scene == null or not is_instance_valid(_planning_scene):
		return -1.0
	return float(_planning_scene.call("roof_clear_px"))


## BATON_F_FIX：顶栏底边的**像素 y**（顶栏节点自身矩形；没顶栏 = -1）。
## 取景求解器与自检都读这一个口，谁都别自己去找 TopBar 再猜高度。
func _hud_top_bar_bottom() -> float:
	if _hud == null or not is_instance_valid(_hud):
		return -1.0
	var bar := _hud.find_child("TopBar", true, false) as Control
	if bar == null or not bar.is_visible_in_tree():
		return -1.0
	return bar.get_global_rect().end.y


## BATON_F_FIX：顶栏底边换算成 NDC 上沿（1 = 屏幕顶，-1 = 屏幕底）。
## 规划机位用它把"最上一行建筑顶部"压到顶栏下方，并留出 roof_clear_px 的呼吸缝。
func _hud_top_ndc() -> float:
	var vp := get_viewport().get_visible_rect().size
	if vp.y < 1.0:
		return -1.0
	var y := _hud_top_bar_bottom()
	if y < 0.0:
		return -1.0
	return 1.0 - (y / vp.y) * 2.0


func _hud_rects() -> Array:
	var out: Array = []
	if _hud == null or not is_instance_valid(_hud):
		return out
	for n in ["TopBar", "BottomLeftPanel", "CpCrest", "BottomRightPanel", "HandArea", "UnitInfo", "TileDetail"]:
		var c := _hud.find_child(String(n), true, false) as Control
		if c != null and c.is_visible_in_tree():
			out.append(c.get_global_rect())
	# 敌人本体栏已经嵌在顶栏 Z4 里（顶栏整体已经算过一遍），这里只补它的 Slot 明细，
	# 取景求解器才知道"右上角这几个圆头像也不能压棋盘"。
	if _enemy_bar != null and is_instance_valid(_enemy_bar) and _enemy_bar.is_visible_in_tree():
		for slot in _enemy_bar.find_children("Slot*", "Control", true, false):
			var c2 := slot as Control
			if c2 != null and c2.is_visible_in_tree():
				out.append(c2.get_global_rect())
	return out


# ===========================================================================
# 拖拽出牌：屏幕 → 格子 / 规则判定 / 唯一执行口
# ===========================================================================
func aim_tile_at_screen(pos: Vector2) -> Dictionary:
	if _handle == 0:
		return {"tile": 0, "x": 0.0, "z": 0.0}
	if _active_scene == "planning" and _planning_scene != null:
		return _planning_scene.call("aim_tile_at_screen", pos)
	return {"tile": 0, "x": 0.0, "z": 0.0}


func target_check(token: String, tile: int) -> Dictionary:
	if _handle == 0:
		return {"ok": false, "reason": "not_in_hand", "code": "card_unplayable", "mode": "none_global"}
	return _mdl.call("CampaignTargetCheck", _handle, token, tile)


## ---- 截图/自检读数（BATON_12）----
var enemy_count: int:
	get:
		return (_state.get("enemies", []) as Array).size()


var picker_probe: String:
	get:
		return String(_hud.call("picker_probe")) if _hud != null else "open=0 chips=0"


var permanent_probe: String:
	get:
		return String(_hud.call("permanent_probe")) if _hud != null else "badges=0"


## 截图/调试：给规划期加 CP（只给静帧验收凑牌）。
func debug_add_cp(amount: int) -> bool:
	if _handle == 0:
		return false
	var res: Dictionary = _mdl.call("CampaignDebugAddCp", _handle, amount)
	if not bool(res.get("ok", true)):
		return false
	_state = res
	_refresh(true)
	text_probes()
	return true


## 截图/调试（CAMP_REFORGE_06B）：花掉规划期 CP —— 隔离构造合法的"CP 不足"拒绝情形（只调正式 SpendCp）。
func debug_spend_cp(amount: int) -> bool:
	if _handle == 0:
		return false
	var res: Dictionary = _mdl.call("CampaignDebugSpendCp", _handle, amount)
	if not bool(res.get("ok", true)):
		return false
	_state = res
	_refresh(true)
	text_probes()
	return true


## 截图/调试：把一座建筑直接设成指定星级（1~3），用于星徽 / 升星白闪静帧验收。
func debug_set_building_star(tile: int, star: int) -> bool:
	if _handle == 0:
		return false
	var res: Dictionary = _mdl.call("CampaignDebugSetBuildingStar", _handle, tile, star)
	if not bool(res.get("ok", true)):
		return false
	_state = res
	_arena = _mdl.call("BattleArenaInfo", _handle)
	if _planning_scene != null and is_instance_valid(_planning_scene):
		_planning_scene.call("update_arena", _arena)
	_refresh(true)
	text_probes()
	return true


## 截图/调试：塞一张**已锻造 +** 的卡进手牌（坚毅+ 的指定废除浮层要用）。
func debug_grant_card_plus(card_id: String) -> bool:
	if _handle == 0:
		return false
	var res: Dictionary = _mdl.call("CampaignDebugGrantCardPlus", _handle, card_id)
	if bool(res.get("ok", false)):
		_state = res
		_hand_sig_reset()
		_refresh(true)
		text_probes()
	return bool(res.get("ok", false))


## 截图/调试：强制进入分伤态（3 史莱姆分配器同屏的验收）。
func debug_allocation(pool: int) -> bool:
	if _handle == 0:
		return false
	var res: Dictionary = _mdl.call("CampaignDebugAllocation", _handle, pool)
	if bool(res.get("ok", false)):
		_state = res
		_view = _mdl.call("BattleSnapshot", _handle)
	return bool(res.get("ok", false))


func _hand_sig_reset() -> void:
	if _hud != null:
		_hud.call("reset_hand_sig")


## 指定废除（BATON_12）：浮层点一张 → Model 移入废牌堆 → 立刻刷新快照。
func abolish_choose(token: String) -> Dictionary:
	if _handle == 0:
		return {"ok": false}
	var res: Dictionary = _mdl.call("CampaignAbolishChoose", _handle, token)
	if bool(res.get("ok", false)):
		_state = res
		_view = _mdl.call("BattleSnapshot", _handle)
		status_text = I18n.t("hand_picker.done")
		_hand_sig_reset()
		_refresh(true)
		text_probes()
	return res


func play_card_at(token: String, tile: int) -> Dictionary:
	if _handle == 0 or phase_name != "planning":
		return {"ok": false, "play": {"ok": false, "reason": "not_in_hand", "code": "card_unplayable"}}
	var res: Dictionary = _mdl.call("CampaignPlayAt", _handle, token, tile)
	var play: Dictionary = res.get("play", {})
	if not bool(play.get("ok", false)):
		status_text = I18n.t("battle.reject." + String(play.get("code", "card_unplayable")))
		return res
	_state = res
	_arena = _mdl.call("BattleArenaInfo", _handle)
	if _planning_scene != null and is_instance_valid(_planning_scene):
		_planning_scene.call("update_arena", _arena)
	_drain_board_events()
	_view = _mdl.call("BattleSnapshot", _handle)
	var produced := int(play.get("produced", 0))
	if produced > 0:
		_select_newest(produced)
		status_text = I18n.t("battle.spawned", {"n": produced})
	elif String(play.get("kind", "")) == "build":
		status_text = I18n.t("battle.play.done", {"tile": int(play.get("tile", 0))})
	else:
		status_text = I18n.t("battle.strategy.done")
	_refresh(true)
	return res


func set_aim_tile(tile: int, state: String) -> void:
	if _planning_scene != null and is_instance_valid(_planning_scene):
		_planning_scene.call("set_aim_tile", tile, state)


## 建造牌双色高亮（2026-12-04 BATON_3）：拿 Model 的合法落点，交给棋盘层画。
## token = 手牌实例标识；`hover_tile` 命中空格时顺带问一次邻格光环预览。
func set_build_aim(token: String, hover_tile: int) -> void:
	if _planning_scene == null or not is_instance_valid(_planning_scene) or _handle == 0:
		return
	var packed: Dictionary = _mdl.call("CampaignBuildTargets", _handle, token)
	var empty: Array = packed.get("empty", [])
	var stack: Array = packed.get("stack", [])
	var empower: Array = packed.get("empower", [])
	var preview: Dictionary = {}
	if hover_tile > 0 and empty.has(hover_tile):
		# CAMP_REFORGE_05B：把建造牌要落的建筑定义一起交给 Model，悬停空格时按"假设新建筑"推演同排支援。
		preview = _mdl.call("CampaignNeighborPreview", _handle, hover_tile, String(packed.get("building", "")))
	_planning_scene.call("set_build_aim", empty, stack, hover_tile, preview, empower)
	build_aim_probe = build_aim_text()


func clear_build_aim() -> void:
	if _planning_scene != null and is_instance_valid(_planning_scene):
		_planning_scene.call("clear_build_aim")
	build_aim_probe = build_aim_text()


## 探针（截图 / --check）：建造牌高亮当前画了多少格。
func build_aim_text() -> String:
	if _planning_scene == null or not is_instance_valid(_planning_scene):
		return "aim=0 empty=0 stack=0 hover=0 neighbor=0 add=0+0"
	return String(_planning_scene.call("build_aim_text"))


## BATON_B：规划期建筑星徽探针（`badge2=2 badge3=1`）。
func star_badge_text() -> String:
	if _planning_scene == null or not is_instance_valid(_planning_scene):
		return "badge2=0 badge3=0"
	return String(_planning_scene.call("star_badge_text"))


## BATON_B：战斗期单位星徽/齐闪探针（`badge2=3 badge3=1 flash=4`）。
func battle_star_probe() -> String:
	if _battle_scene == null or not is_instance_valid(_battle_scene):
		return "badge2=0 badge3=0 flash=0"
	return String(_battle_scene.call("star_probe"))


func preview_draw_flight(count: int = 0) -> void:
	if _hud != null and is_instance_valid(_hud):
		_hud.call("preview_draw_flight", count)


func preview_merge_grant() -> void:
	if _hud == null or not is_instance_valid(_hud):
		return
	var tile := _merge_fx_tile if _merge_fx_tile > 0 else 8
	_hud.call("preview_merge_grant", screen_pos_of_tile(tile))


## 截图/自检钩子：给前两名我方单兵挂上红剑/裂盾 + 一条示例天赋，验证头顶接口。
## 只在测试里调；正式玩法不会自己亮（状态 trigger=manual，天赋默认空）。
func preview_unit_interface() -> bool:
	if _handle == 0:
		return false
	var ids: Array = []
	for s in _view.get("units", []):
		var sq: Dictionary = s
		if int(sq.get("side", 0)) == 0:
			ids.append(int(sq.get("id", 0)))
	if ids.is_empty():
		return false
	var ok1 := bool(_mdl.call("BattleApplyStatus", _handle, int(ids[0]), "attack_up", 1))
	var ok2 := bool(_mdl.call("BattleApplyStatus", _handle, int(ids[0]), "armor_up", 1))
	var ok3 := false
	if ids.size() > 1:
		ok3 = bool(_mdl.call("BattleApplyStatus", _handle, int(ids[1]), "attack_down", 1))
		_mdl.call("BattleApplyStatus", _handle, int(ids[1]), "armor_down", 1)
	var ok4 := bool(_mdl.call("BattleApplyTalent", _handle, int(ids[0]), "talent_veteran", 1))
	_view = _mdl.call("BattleSnapshot", _handle)
	_refresh(true)
	return ok1 and ok2 and ok3 and ok4


var av_links := 0

func _camp_feedback(tile: int) -> void:
	var fx := preload("res://Screens/hud/CampPulse.gd").new()
	fx.at = screen_pos_of_tile(tile)
	var cell: Dictionary = _mdl.call("CampaignTileInfo", _handle, tile)
	fx.stars = int(cell.get("star", 1))
	for raw in _arena.get("tiles", []):
		if raw.get("side") != "player" or raw.get("role") != "build":
			continue
		var source := int(raw.index)
		var info: Dictionary = _mdl.call("CampaignTileInfo", _handle, source)
		for link in info.get("support_links", []):
			if link.direction == "out":
				fx.links.append([building_screen_rect(source).get_center(), building_screen_rect(int(link.other_tile)).get_center()])
	av_links = fx.links.size()
	if av_links > 0:
		AudioManager.cue("support_link_activate")
	_orb_layer.add_child(fx)


func _drain_board_events() -> Array:
	if _planning_scene == null or not is_instance_valid(_planning_scene):
		return []
	var packed: Dictionary = _mdl.call("CampaignBoardEvents", _handle)
	var events: Array = packed.get("events", [])
	for e in events:
		var ev: Dictionary = e
		if ev.get("kind") == "placed":
			AudioManager.cue("building_place")
		if String(ev.get("kind", "")) == "upgraded":
			AudioManager.cue("building_upgrade_merge")
			merge_fx_serial += 1
			_merge_fx_tile = int(ev.get("tile", 0))
	if not events.is_empty():
		_planning_scene.call("push_board_events", events)
	return events


func _select_newest(n: int) -> void:
	_selected.clear()
	var units: Array = _view.get("units", [])
	var start := maxi(units.size() - n, 0)
	for i in range(start, units.size()):
		var sq: Dictionary = units[i]
		if int(sq.get("side", 0)) == 0:
			_selected.append(int(sq.get("id", 0)))


# ===========================================================================
# 规划动作（HUD / 截图脚本调）
# ===========================================================================
func arm_build(card_id: String) -> void:
	if phase_name != "planning":
		status_text = I18n.t("battle.only_planning")
		return
	if armed_card == card_id:
		cancel_arm()
		return
	armed_card = card_id
	# 2026-12-04 BATON_3：武装建造牌也走**同一份** Model 落点（空格 / 同名同星叠合），
	# 不再从 `CampaignPlaceableTiles` 另取一份"所有空格"来画单色高亮。
	set_build_aim(card_id, 0)
	status_text = ""


func cancel_arm() -> void:
	armed_card = ""
	_hover_tile = 0
	clear_build_aim()
	status_text = ""


func _armed_is_free() -> bool:
	for row in _state.get("hand_cards", []):
		var c: Dictionary = row
		if String(c.get("token", "")) == armed_card:
			return bool(c.get("free_this_turn", false))
	return false


func _build_at(tile: int) -> void:
	var res: Dictionary = _mdl.call("CampaignBuild", _handle, armed_card, tile)
	if not bool(res.get("built", false)):
		status_text = I18n.t("battle.build.failed")
		return
	_state = res
	_arena = _mdl.call("BattleArenaInfo", _handle)
	if _planning_scene != null and is_instance_valid(_planning_scene):
		_planning_scene.call("update_arena", _arena)
	_view = _mdl.call("BattleSnapshot", _handle)
	_drain_board_events()
	var nm := armed_card
	for b in _planning.get("buildings", []):
		var row: Dictionary = b
		for c in _planning.get("cards", []):
			var card: Dictionary = c
			if String(card.get("id", "")) == armed_card and String(card.get("building", "")) == String(row.get("id", "")):
				nm = String(row.get("display_name", nm))
	status_text = I18n.t("battle.build.done", {"name": nm, "tile": tile})
	cancel_arm()
	_refresh(true)


func train_card(card_id: String) -> void:
	if phase_name != "planning":
		status_text = I18n.t("battle.only_planning")
		return
	var res: Dictionary = _mdl.call("CampaignTrain", _handle, card_id)
	if not bool(res.get("ok", false)):
		status_text = String(res.get("error", ""))
		return
	var n := int(res.get("produced", 0))
	if n <= 0:
		var reason := "ok"
		for c in res.get("train_cards", []):
			var card: Dictionary = c
			if String(card.get("card_id", "")) == card_id:
				reason = String(card.get("reason", "ok"))
				break
		status_text = I18n.t("battle.reason." + reason)
		return
	_state = res
	_view = _mdl.call("BattleSnapshot", _handle)
	_selected.clear()
	var units: Array = _view.get("units", [])
	var start := maxi(units.size() - n, 0)
	for i in range(start, units.size()):
		var sq: Dictionary = units[i]
		if int(sq.get("side", 0)) == 0:
			_selected.append(int(sq.get("id", 0)))
	status_text = I18n.t("battle.spawned", {"n": n})
	_refresh(true)


func play_strategy(card_id: String) -> void:
	if phase_name != "planning":
		status_text = I18n.t("battle.only_planning")
		return
	var res: Dictionary = _mdl.call("CampaignStrategy", _handle, card_id)
	_state = res
	status_text = I18n.t("battle.strategy.done") if bool(res.get("played", false)) else I18n.t("battle.reason.no_cp")
	_refresh(true)


## 倍速唯一入口：任意输入先**吸附到最近的合法档位**（TIME_SCALES），再问 Model 生效值。
## 这样无论界面传 1.0/2.0/3.0、还是有人手贱传 32.0，落到的都只可能是三档之一。
func set_time_scale(scale: float) -> void:
	if _handle == 0:
		return
	time_scale = float(_mdl.call("BattleSetTimeScale", _handle, _snap_time_scale(scale)))
	status_text = I18n.t("battle.speed", {"x": "%.0f" % time_scale})
	# 2026-12-13 BATON_H1：整套战前巡礼严格受倍速同步缩放。
	if _battle_scene != null and is_instance_valid(_battle_scene) and _battle_scene.has_method("set_intro_speed"):
		_battle_scene.call("set_intro_speed", time_scale)


## 点一下倍速 = 往后走一档（1→2→3→1）。HUD 按钮与快捷键都只走这里。
func cycle_time_scale() -> void:
	var idx := 0
	var best := 1e20
	for i in TIME_SCALES.size():
		var d: float = absf(TIME_SCALES[i] - time_scale)
		if d < best:
			best = d
			idx = i
	set_time_scale(TIME_SCALES[(idx + 1) % TIME_SCALES.size()])


func _snap_time_scale(scale: float) -> float:
	var snapped := TIME_SCALES[0]
	var best := 1e20
	for v in TIME_SCALES:
		var d: float = absf(v - scale)
		if d < best:
			best = d
			snapped = v
	return snapped


func restart() -> void:
	if _run_active:
		if _run_host != null and is_instance_valid(_run_host):
			_run_host.call("on_battle_restart_requested")
		return
	if _handle > 0:
		_mdl.call("CampaignFree", _handle)
	_handle = 0
	# BATON_A：重开必须换一副新牌（交互局取新熵；test_mode 保持确定 +1）。
	_seed = SeedSource.next(_seed, App.test_mode)
	if not _new_session():
		return
	_enter_planning_scene()
	_refresh(true)


# ===========================================================================
# 失败提示
# ===========================================================================
func _fatal(text: String) -> void:
	push_error("[battle] " + text)
	print("BATTLE FAIL " + text)
	_handle = 0
	if _fatal_layer != null:
		return
	_fatal_layer = CanvasLayer.new()
	_fatal_layer.layer = 5
	add_child(_fatal_layer)
	var label := Label.new()
	label.text = I18n.t("battle.no_handle") + "\n" + text
	label.set_anchors_preset(Control.PRESET_CENTER)
	label.offset_left = -460
	label.offset_right = 460
	label.offset_top = -60
	label.offset_bottom = 90
	label.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	label.add_theme_font_size_override("font_size", 18)
	label.add_theme_color_override("font_color", Color(0.95, 0.55, 0.45))
	_fatal_layer.add_child(label)


var av_clean := 0

func debug_av_cleanup() -> bool:
	if not App.test_mode:
		return false
	av_clean = int(_enemy_bar.call("round_cracks") == 0 and not _alloc_striking and _orb_layer.call("av_empty") and _aim_layer.call("line_count") == 0)
	return debug_avatar_return_check() and av_clean == 1
