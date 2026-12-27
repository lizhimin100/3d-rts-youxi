extends Node
## 职责：长局主流程编排（路线图 ↔ 战斗 ↔ 商店 ↔ 营火 ↔ 结算）。
## 属于：Screens/run
## 纪律：
##   · 长局规则只在 Model/Run（RunState）；这里只转发玩家选择、刷新界面；
##   · 战斗场景只拿到「牌组副本 + 本体血量上限 + 关卡 id」，战后由 RunRoot 调 RunBattleFinished；
##   · 场景树全部来自可编辑 .tscn，本脚本不手拼复杂布局。

const JsonFile := preload("res://Engine/util/json_file.gd")
const RunCards := preload("res://Screens/run/RunCards.gd")
const SeedSource := preload("res://Screens/run/seed_source.gd")
## BATON_C：画笔数据是本局 UI 状态，实例由 RunRoot 持有（不进 Model、不随场景切换销毁）。
const MapDrawState := preload("res://Screens/run/MapDrawState.gd")
const BATTLE_SCENE_PATH := "res://Screens/scenes/" + "\u6218\u5f79.tscn"
const Juice := preload("res://Screens/world/art/juice_config.gd")

const UNITS_JSON := "res://Content/data/units.json"
const COMBAT_JSON := "res://Content/data/combat.json"
const PLANNING_JSON := "res://Content/data/planning.json"
const LEVELS_JSON := "res://Content/data/levels.json"
const RUN_CONFIG_JSON := "res://Content/data/run_config.json"
const SCROLLS_JSON := "res://Content/data/scrolls.json"
const EVENTS_JSON := "res://Content/data/events.json"

@onready var _run_layer: CanvasLayer = %RunLayer
@onready var _topbar: Control = %RunTopBar
@onready var _map: Control = %MapScreen
@onready var _shop: Control = %ShopScreen
@onready var _campfire: Control = %CampfireScreen
@onready var _event: Control = %EventScreen
@onready var _reward: Control = %RewardOverlay
## BATON_A：战后三选一卡牌奖励的独立居中弹窗（本文件只发意图，卡牌入袋规则在 Model）。
@onready var _card_modal: Control = %CardRewardModal
@onready var _run_end: Control = %RunEndOverlay
@onready var _deck_picker: Control = %DeckPicker
@onready var _deck_viewer: Control = %DeckViewer
@onready var _battle_slot: Node = %BattleSlot
## BATON_H2：只读大地图浮层（独立 CanvasLayer：战斗场景里 RunLayer 隐藏时它照样能开）。
@onready var _map_overlay: Control = %MapOverlay
## BATON_H2：全局虚幻锻锤升级演出（营火 / 事件 / 任意升级入口共用这一份）。
@onready var _upgrade_fx: Control = %UpgradeFx
## BATON_05A：长局层自己的右→左黑幕转场（地图↔战斗 / 战利品→地图 等场景切换）。
@onready var _transition: Control = %SceneTransition
## BATON_15B：金币旁**唯一**那组 3 槽卷轴栏。地图 / 商店 / 营火挂在长局顶栏上，
## 进战斗规划期用 `reparent` 临时挂到战斗 HUD 的 ScrollSlotHost，退出再挂回来 ——
## 全场景树永远只有这一份，不存在"第二条卷轴栏"。
var _scroll_bar: Control = null
## 卷轴栏当前挂载点："top"（长局顶栏）/ "battle"（战斗 HUD）/ "none"。
var scroll_mount := "none"

var _mdl: RefCounted = null
var _map_draw_state: RefCounted = null
var _handle := 0
var _seed := 0
var _info: Dictionary = {}
var _units: Dictionary = {}
var _combat: Dictionary = {}
var _planning: Dictionary = {}
var _levels: Dictionary = {}
var _run_cfg: Dictionary = {}
var _scrolls_doc: Dictionary = {}
var _events_doc: Dictionary = {}
var _scroll_meta: Dictionary = {}
var _card_vars: Dictionary = {"card": {}}
var _picker_context := ""
var _event_pending_option := -1
var _scroll_sig := ""
var _scroll_menu_open := false
var process_probe := 0
var _probe_wait := 0.0
var _battle: Node = null
var _data_ok := false
## BATON_H2：只读地图浮层是否打开；战斗内打开时由它负责暂停 / 恢复。
var _map_open := false
var _map_paused_tree := false
## BATON_H2：升级演出（1.1~1.3s）期间的阻塞标志：演出没播完，营火/事件不刷新界面。
var _upgrade_playing := false

## 截图 / 自检探针（shot_runner 读场景属性）。
var run_probe := "hp=0 gold=0 layer=0"
## BATON_A：本局已开打的第几场（派生每场战斗种子用；重开新局归零）。
var _battle_index := 0
## BATON_15：地图读数（节点 / 边 / 可达 / 已完成 / 滚动位置）。
var map_probe := ""
## BATON_C：长画布 / 画笔读数（shot_runner 断言用）。
var canvas_probe := ""
var draw_probe := ""
## 长画布高度（像素，浮点）：截图配方要能直接写 ">=1080" 这种数值断言。
var canvas_height_px := 0.0
## BATON_14：战利品面板读数（金币/卷轴/卡牌领取态）。
var reward_probe := ""
## BATON_A：三选一弹窗读数（开/锁/悬停/查看/对照/飞牌态）。
var reward_modal_probe := ""
## BATON_A：顶栏牌堆图标读数（基准坐标 / 抖动后漂移 / 张数 / 飞牌终点矩形）。
var deck_probe := ""
## BATON_H2：只读地图浮层 / 升级演出 / 事件悬停说明读数。
var map_overlay_probe := ""
var upgrade_probe := ""
var event_tip_probe := ""
## CAMP_REFORGE_06B：正式奖励候选全集 / 当前商店货架读数（普通建造牌退出正式获取渠道的实景证据；数据来自 Model）。
var pool_probe := ""
## BATON_05A：战利品页背景（"battle" = 仍压在战斗竞技场上；"map" = 地图；"" = 无）。
var _reward_backdrop := ""
var reward_backdrop_probe := ""
## BATON_05A：长局层转场遮罩实时读数（右→左黑幕）。
var run_transition_probe := ""

## CAMP_REFORGE_07：正式远征整局闭环只读代理（内嵌战斗场景的真实 Model 快照/状态，供截图配方在 RunRoot 根节点断言）。
var b07_phase := ""
var b07_battle_phase := ""
var b07_built_count := 0
var b07_blueprint_probe := ""
var b07_hand_probe := ""
var b07_production_probe := ""
var b07_planned_towers := 0
var b07_pile_probe := ""
var b07_alloc_confirms := 0
var b07_reforge_probe := ""
var b07_alloc_probe := ""
var b07_alloc_pool := 0
var b07_alloc_self_consistent := 0
var b07_confirm_probe := ""
var av_pool_applied := 0
var b07_confirm_applied := 0
var b07_confirm_hp_delta := 0
var b07_confirm_hp_eq := 0
var b07_battle_finished := 0
var b07_battle_time := 0.0
var b07_front_formation_ok := 0
var b07_repeat_probe := ""
var b07_repeat_same := 0
var b07_repeat_ok := 0


func _ready() -> void:
	if not _load_data():
		return
	_wire()
	_topbar.call("setup_texts")
	_map.call("setup_texts")
	_map_draw_state = MapDrawState.new()
	_map.call("setup_draw_state", _map_draw_state)
	var seed_arg := App.arg("--run-seed", "")
	_start_new_run(seed_arg)


func _load_data() -> bool:
	var bridge_sc := load("res://Game/adapters/bridge.gd")
	if bridge_sc == null:
		push_error("[run] bridge missing")
		return false
	_mdl = bridge_sc.call("get_bridge") as RefCounted
	if _mdl == null:
		push_error("[run] ModelBridge unavailable")
		return false
	_units = JsonFile.read_dict(UNITS_JSON, {})
	_combat = JsonFile.read_dict(COMBAT_JSON, {})
	_planning = JsonFile.read_dict(PLANNING_JSON, {})
	_levels = JsonFile.read_dict(LEVELS_JSON, {})
	_run_cfg = JsonFile.read_dict(RUN_CONFIG_JSON, {})
	_scrolls_doc = JsonFile.read_dict(SCROLLS_JSON, {})
	_events_doc = JsonFile.read_dict(EVENTS_JSON, {})
	if _units.is_empty() or _planning.is_empty() or _levels.is_empty() or _run_cfg.is_empty() \
			or _scrolls_doc.is_empty() or _events_doc.is_empty():
		push_error("[run] data tables missing")
		return false
	_build_card_vars()
	_build_scroll_meta()
	_data_ok = true
	return true


## 卷轴栏的唯一实例：地图 / 商店 / 营火挂在长局顶栏金币旁；进战斗规划期整组搬到战斗 HUD。
## 搬家只 `reparent` 同一个节点 —— **绝不**为战斗再 new 一条卷轴栏（BATON_15B 去重）。
func scroll_bar() -> Control:
	return _scroll_bar


func _mount_scroll_bar_in_battle() -> void:
	if _scroll_bar == null or not is_instance_valid(_scroll_bar):
		return
	if _battle == null or not is_instance_valid(_battle):
		return
	var host: Variant = null
	if _battle.has_method("scroll_host"):
		host = _battle.call("scroll_host")
	if host == null or not (host is Control):
		return
	if _scroll_bar.get_parent() == (host as Control):
		scroll_mount = "battle"
		return
	_scroll_bar.reparent(host as Node)
	_scroll_bar.set("layout_mode", 2)
	_scroll_bar.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	_scroll_bar.scale = Vector2.ONE
	_scroll_bar.position = Vector2.ZERO
	scroll_mount = "battle"


func _unmount_scroll_bar() -> void:
	if _scroll_bar == null or not is_instance_valid(_scroll_bar):
		return
	var row: Node = _topbar.get_node_or_null("Frame/Margin/Row")
	if row == null:
		return
	if _scroll_bar.get_parent() == row:
		scroll_mount = "top"
		return
	_scroll_bar.reparent(row)
	_scroll_bar.set("layout_mode", 2)
	_scroll_bar.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	_scroll_bar.scale = Vector2.ONE
	# 回到金币右侧原位（金块后一格），不许被追加到行尾。
	var gold := row.get_node_or_null("GoldBlock")
	if gold != null:
		row.move_child(_scroll_bar, gold.get_index() + 1)
	scroll_mount = "top"


func _build_card_vars() -> void:
	_card_vars = {"card": {}, "card_plus": {}}
	for raw in _planning.get("cards", []):
		var card: Dictionary = raw
		var card_id := String(card.get("id", ""))
		if card_id.is_empty():
			continue
		_card_vars["card"][card_id] = _mdl.call("TextContext", "card", card, {})
		# BATON_05B：锻造版文案变量（{count}/{count2}/{value2} 按 upgrade 覆盖解析）。
		if card.get("upgrade", {}) is Dictionary:
			_card_vars["card_plus"][card_id] = _mdl.call("TextContextVariant", "card", card, true, {})


func _build_scroll_meta() -> void:
	_scroll_meta = {}
	for raw in _scrolls_doc.get("scrolls", []):
		var row: Dictionary = raw
		var id := String(row.get("id", ""))
		if id.is_empty():
			continue
		_scroll_meta[id] = {
			"name_key": String(row.get("name_key", "scroll." + id + ".name")),
			"desc_key": String(row.get("desc_key", "scroll." + id + ".desc")),
			"icon": String(row.get("icon", "")),
		}


## 战斗浮条已删除（BATON_15B）：卷轴只认长局顶栏金币旁那一组 3 槽，进战斗时整组搬过去。
func _wire() -> void:
	_topbar.connect("deck_requested", _open_deck_viewer)
	_topbar.connect("map_requested", toggle_map_overlay)
	_scroll_bar = _topbar.call("scroll_bar") as Control
	if _scroll_bar != null:
		scroll_mount = "top"
		_scroll_bar.connect("use_requested", _on_scroll_use)
		_scroll_bar.connect("discard_requested", _on_scroll_discard)
		_scroll_bar.connect("menu_opened", func(_slot: int) -> void:
			_scroll_menu_open = true
			_probe_update())
		_scroll_bar.connect("menu_closed", func() -> void:
			_scroll_menu_open = false
			_probe_update())
	_event.connect("option_chosen", _on_event_option)
	_event.connect("continue_requested", _on_event_continue)
	_map.connect("node_selected", _on_node_selected)
	_reward.connect("claim_gold_requested", _on_claim_gold)
	_reward.connect("claim_scroll_requested", _on_claim_scroll)
	_reward.connect("card_chosen_requested", _on_reward_card)
	_reward.connect("continue_requested", _on_reward_continue)
	_reward.connect("card_modal_requested", _open_card_modal)
	_card_modal.connect("card_chosen_requested", _on_card_modal_chosen)
	_card_modal.connect("skip_requested", _on_reward_skip)
	_card_modal.connect("deck_hit", _on_reward_deck_hit)
	_card_modal.connect("closed", _on_card_modal_closed)
	if _upgrade_fx != null and is_instance_valid(_upgrade_fx):
		_upgrade_fx.connect("finished", _on_upgrade_finished)
	if _map_overlay != null and is_instance_valid(_map_overlay):
		_map_overlay.connect("closed", _on_map_overlay_closed)
	_shop.connect("buy_requested", _on_shop_buy)
	_shop.connect("scroll_buy_requested", _on_shop_scroll_buy)
	_shop.connect("tech_buy_requested", _on_shop_buy_tech)
	_shop.connect("remove_requested", _on_shop_remove)
	_shop.connect("leave_requested", _on_shop_leave)
	_campfire.connect("rest_requested", _on_campfire_rest)
	_campfire.connect("forge_pick_requested", _on_campfire_forge)
	_campfire.connect("forge_confirmed", _on_forge_confirmed)
	_campfire.connect("tech_researched", _on_campfire_tech)
	_campfire.connect("leave_requested", _on_campfire_leave)
	_run_end.connect("restart_requested", _on_restart)
	_deck_picker.connect("card_confirmed", _on_picker_confirmed)
	_deck_picker.connect("cards_confirmed", _on_picker_cards_confirmed)
	_deck_picker.connect("selection_changed", _on_picker_selection)


# ===========================================================================
# 新局 / 刷新
# ===========================================================================
func _start_new_run(seed_value: Variant = "") -> void:
	if not _data_ok:
		return
	if _transition != null and is_instance_valid(_transition) and _transition.has_method("finish_now"):
		_transition.call("finish_now")
	_close_map_overlay()
	_free_battle()
	_reward_backdrop = ""
	# BATON_C：新局 = 新的一张空白卷轴；战斗 / 商店 / 营火 / 地图重开都不清笔画。
	if _map_draw_state != null:
		_map_draw_state.call("clear")
	if is_instance_valid(_map):
		_map.call("clear_drawings")
	if _handle != 0:
		_mdl.call("RunFree", _handle)
		_handle = 0
	var text := String(seed_value).strip_edges()
	# BATON_A：交互局必须拿**真熵**（时间/进程/计数），否则新局之间地图与牌序完全一样；
	# 只有 `--run-seed=N` 或 test_mode（--check/--simulate/--shot）才走确定值。
	_seed = SeedSource.resolve(text, App.test_mode)
	_battle_index = 0
	var res: Dictionary = _mdl.call("RunNew", _units, _combat, _planning, _levels, _run_cfg,
		_scrolls_doc, _events_doc, _seed)
	if not bool(res.get("ok", false)):
		push_error("[run] RunNew failed: " + str(res.get("errors", [])))
		return
	_handle = int(res.get("handle", 0))
	_info = res
	_attach_techs()
	_attach_collections()
	_reward.visible = false
	if _card_modal != null and is_instance_valid(_card_modal):
		_card_modal.visible = false
	_run_end.visible = false
	_deck_picker.visible = false
	_event.visible = false
	_picker_context = ""
	_event_pending_option = -1
	_upgrade_playing = false
	_scroll_sig = ""
	_refresh_all()
	_show_map()


## BATON_E：开局把科技表挂给长局（商店的 2 个科技位靠它；本局已研究列表空）。
func _attach_techs() -> void:
	if _handle == 0:
		return
	var techs_doc := JsonFile.read_dict("res://Content/data/techs.json", {})
	var res: Dictionary = _mdl.call("RunAttachTechs", _handle, techs_doc)
	if not bool(res.get("ok", false)):
		push_warning("[run] RunAttachTechs failed: " + str(res.get("errors", [])))
	_info = _mdl.call("RunInfo", _handle) as Dictionary


## BATON_F：开局把附魔 / 遗物表挂给长局（事件与遗物共用同一条 enchant_card 原子效果）。
func _attach_collections() -> void:
	if _handle == 0:
		return
	var enchant_doc := JsonFile.read_dict("res://Content/data/enchantments.json", {})
	var relic_doc := JsonFile.read_dict("res://Content/data/relics.json", {})
	var res: Dictionary = _mdl.call("RunAttachCollections", _handle, enchant_doc, relic_doc)
	if not bool(res.get("ok", false)):
		push_warning("[run] RunAttachCollections failed: " + str(res.get("errors", [])))
	_info = _mdl.call("RunInfo", _handle) as Dictionary


func _refresh_all() -> void:
	if _handle == 0:
		return
	_info = _mdl.call("RunInfo", _handle) as Dictionary
	_refresh_topbar(true)
	if _map.visible:
		# 同层刷新（买牌 / 顶栏变动）不重置视野；只有 _show_map 才把当前层拉回中央。
		_map.call("set_map", _info, false)
	_probe_update()


func _refresh_topbar(animate_gold: bool) -> void:
	_topbar.call("set_state", int(_info.get("hp", 0)), int(_info.get("max_hp", 1)),
		int(_info.get("gold", 0)), _display_layer(),
		int(_info.get("layers", 9)), animate_gold)
	_topbar.call("set_deck_count", int(_info.get("deck_count", 0)))
	_refresh_scroll_bars()


## 顶栏金币旁那 3 槽（全局长局唯一一份）：状态只在 RunInfo 里，界面只做投影。
func _refresh_scroll_bars() -> void:
	if _scroll_bar == null or not is_instance_valid(_scroll_bar):
		return
	var scrolls: Array = _info.get("scrolls", [])
	var slots := int(_info.get("scroll_slots", 3))
	var can_use := _scroll_can_use()
	var sig := str(scrolls) + "|" + str(slots) + "|" + str(can_use)
	if sig == _scroll_sig:
		return
	_scroll_sig = sig
	var hint := "" if can_use else I18n.t("scroll.menu.planning_only")
	_scroll_bar.call("set_state", scrolls, slots, _scroll_meta, can_use, hint)


func _battle_phase() -> String:
	if _battle == null or not is_instance_valid(_battle):
		return ""
	var ph: Variant = _battle.get("phase_name")
	return "" if ph == null else str(ph)


func _scroll_can_use() -> bool:
	return _battle_phase() == "planning"


## 顶栏层数：进节点时显示该节点所在层；在路线图上显示下一层。
func _display_layer() -> int:
	var layers := maxi(int(_info.get("layers", 9)), 1)
	var active := int(_info.get("active_node", -1))
	if active >= 0:
		for raw in _info.get("nodes", []):
			var node: Dictionary = raw
			if int(node.get("id", -1)) == active:
				return clampi(int(node.get("layer", 1)), 1, layers)
	return clampi(int(_info.get("layer", 0)) + 1, 1, layers)


func _probe_update() -> void:
	var pending: Variant = _info.get("pending_reward", null)
	var choices_n := 0
	if pending is Dictionary:
		choices_n = int(((pending as Dictionary).get("choices", []) as Array).size())
	var sold_n := 0
	var shop: Variant = _info.get("shop", null)
	if shop is Dictionary:
		for raw in (shop as Dictionary).get("cards", []):
			if bool((raw as Dictionary).get("sold", false)):
				sold_n += 1
	var rested_n := 0
	var forged_n := 0
	var fire: Variant = _info.get("campfire", null)
	if fire is Dictionary:
		rested_n = 1 if bool((fire as Dictionary).get("rested", false)) else 0
		forged_n = 1 if bool((fire as Dictionary).get("forged", false)) else 0
	var battle_phase := ""
	var hand_n := 0
	if _battle != null and is_instance_valid(_battle):
		var ph: Variant = _battle.get("phase_name")
		battle_phase = "" if ph == null else str(ph)
		var st: Variant = _battle.get("_state")
		if st is Dictionary:
			hand_n = int((st as Dictionary).get("hand_count", 0))
	var picker_sel := int(_deck_picker.get("_selected")) if _deck_picker != null else -1
	var scroll_n := int((_info.get("scrolls", []) as Array).size())
	var event_open := 1 if _event.visible else 0
	var event_resolved := 0
	var event_id := ""
	var ev: Variant = _info.get("event", null)
	if ev is Dictionary:
		event_resolved = 1 if bool((ev as Dictionary).get("resolved", false)) else 0
		event_id = String((ev as Dictionary).get("event_id", ""))
	var scroll_menu := 1 if _scroll_menu_open else 0
	if _reward != null and _reward.has_method("probe_text"):
		reward_probe = String(_reward.call("probe_text"))
	if _card_modal != null and is_instance_valid(_card_modal) and _card_modal.has_method("probe_text"):
		reward_modal_probe = String(_card_modal.call("probe_text"))
	if _map != null and _map.has_method("probe_text"):
		map_probe = String(_map.call("probe_text"))
	if _map != null and is_instance_valid(_map):
		var cv: Variant = _map.get("canvas_probe")
		var dp: Variant = _map.get("draw_probe")
		var ch: Variant = _map.get("_content_height")
		if cv is String:
			canvas_probe = cv as String
		if dp is String:
			draw_probe = dp as String
		if ch is float:
			canvas_height_px = ch as float
	if _topbar != null and _topbar.has_method("deck_shake_probe"):
		deck_probe = String(_topbar.call("deck_shake_probe"))
	if _map_overlay != null and is_instance_valid(_map_overlay) and _map_overlay.has_method("probe_text"):
		map_overlay_probe = String(_map_overlay.call("probe_text"))
	if _upgrade_fx != null and is_instance_valid(_upgrade_fx) and _upgrade_fx.has_method("probe_text"):
		upgrade_probe = String(_upgrade_fx.call("probe_text"))
	if _event != null and is_instance_valid(_event) and _event.has_method("tip_probe"):
		event_tip_probe = String(_event.call("tip_probe"))
	var modal_open := 0
	if _card_modal != null and is_instance_valid(_card_modal) and bool(_card_modal.call("is_open")):
		modal_open = 1
	# CAMP_REFORGE_06B：Model 权威候选池 / 商店读数（不按 id 前缀猜，全部走 Model CardPool 分类）。
	if _mdl != null and _handle > 0:
		var lp: Dictionary = _mdl.call("RunPoolProbe", _handle)
		var cids: Array = lp.get("candidate_ids", []) if lp.get("candidate_ids", []) is Array else []
		var sids: Array = lp.get("shop_ids", []) if lp.get("shop_ids", []) is Array else []
		pool_probe = "candidates=%d shop=%d build_in_candidates=%d build_in_shop=%d candidate_ids=%s shop_ids=%s" % [
			int(lp.get("candidates", 0)), int(lp.get("shop", 0)),
			int(lp.get("build_in_candidates", -1)), int(lp.get("build_in_shop", -1)),
			",".join(PackedStringArray(cids)), ",".join(PackedStringArray(sids))]
	# BATON_05A：战利品背景 / 黑幕转场读数（截图与自检读运行时真值）。
	var battle_alive := 1 if _battle != null and is_instance_valid(_battle) else 0
	var map_vis := 1 if _map != null and is_instance_valid(_map) and _map.visible else 0
	reward_backdrop_probe = "backdrop=%s battle=%d map=%d reward=%d modal=%d" % [
		_reward_backdrop if not _reward_backdrop.is_empty() else "none",
		battle_alive, map_vis, 1 if bool(_reward.call("is_open")) else 0, modal_open]
	run_transition_probe = String(_transition.call("probe")) \
		if _transition != null and is_instance_valid(_transition) else ""
	run_probe = "hp=%d max=%d gold=%d layer=%d layers=%d deck=%d finished=%d victory=%d reward=%d choices=%d scrolls=%d shop=%d sold=%d removed=%d campfire=%d rested=%d forged=%d end=%d battle=%d phase=%s hand=%d picker_sel=%d event=%d resolved=%d event_id=%s scroll_menu=%d mount=%s tick=%d modal=%d tech=%d tbuy=%d map_open=%d upgrade=%d event_tip=%d" % [
		int(_info.get("hp", 0)), int(_info.get("max_hp", 1)), int(_info.get("gold", 0)),
		_display_layer(), int(_info.get("layers", 9)),
		int(_info.get("deck_count", 0)),
		1 if bool(_info.get("finished", false)) else 0,
		1 if bool(_info.get("victory", false)) else 0,
		1 if pending != null else 0,
		choices_n, scroll_n,
		1 if _shop.visible else 0, sold_n, int(_info.get("removed", 0)),
		1 if _campfire.visible else 0, rested_n, forged_n,
		1 if _run_end.visible else 0,
		1 if _battle != null and is_instance_valid(_battle) else 0,
		battle_phase, hand_n, picker_sel, event_open, event_resolved, event_id,
		scroll_menu, scroll_mount, process_probe, modal_open,
		int(_info.get("researched_techs", []).size()) if _info.get("researched_techs", []) is Array else 0,
		_shop_tech_sold(),
		1 if _map_open else 0,
		1 if _upgrade_playing else 0,
		1 if event_tip_probe.begins_with("tip=1") else 0]


## BATON_E：商店里已经买走的科技格数（probe 用，避免和卡牌 else "sold=" 混读）。
func _shop_tech_sold() -> int:
	var raw_shop: Variant = _info.get("shop", {})
	if not (raw_shop is Dictionary):
		return 0
	var shop: Dictionary = raw_shop
	if shop.is_empty():
		return 0
	var n := 0
	for raw in shop.get("techs", []):
		if bool((raw as Dictionary).get("sold", false)):
			n += 1
	return n


func _show_map() -> void:
	_run_layer.visible = true
	if _topbar != null and is_instance_valid(_topbar):
		_topbar.visible = true
	_reward_backdrop = ""
	_map.visible = true
	_shop.visible = false
	_campfire.visible = false
	_event.visible = false
	_run_end.visible = false
	_map.call("set_map", _info)
	if _scroll_bar != null and _scroll_bar.has_method("close_menu"):
		_scroll_bar.call("close_menu")
	_refresh_topbar(true)
	_probe_update()


# ===========================================================================
# BATON_H2 只读大地图浮层（顶栏按钮 / M 键 / Esc / 点空白遮罩关闭）
# ===========================================================================
func toggle_map_overlay() -> void:
	if _map_open:
		_close_map_overlay()
	else:
		_open_map_overlay()


func _open_map_overlay() -> void:
	if _handle == 0 or _map_overlay == null or not is_instance_valid(_map_overlay):
		return
	if _map_open:
		return
	_map_open = true
	_topbar.call("set_map_active", true)
	# 战斗内打开：暂停战斗（浮层 process_mode=ALWAYS，自己照常响应 M / Esc / 关闭按钮）。
	if _battle != null and is_instance_valid(_battle) and not get_tree().paused:
		get_tree().paused = true
		_map_paused_tree = true
	_map_overlay.call("open", _info)
	_probe_update()


func _close_map_overlay() -> void:
	if _map_overlay != null and is_instance_valid(_map_overlay) \
			and bool(_map_overlay.call("is_open")):
		_map_overlay.call("close")
	_release_map_pause()
	_map_open = false
	if _topbar != null and is_instance_valid(_topbar):
		_topbar.call("set_map_active", false)
	_probe_update()


func _on_map_overlay_closed() -> void:
	_release_map_pause()
	_map_open = false
	if _topbar != null and is_instance_valid(_topbar):
		_topbar.call("set_map_active", false)
	_probe_update()


func _release_map_pause() -> void:
	if _map_paused_tree:
		_map_paused_tree = false
		get_tree().paused = false


## 全局快捷键 M：打开 / 关闭只读大地图（任意节点房间 + 战斗中）。Esc 由浮层自己处理。
func _unhandled_input(event: InputEvent) -> void:
	if event is InputEventKey:
		var k := event as InputEventKey
		if not k.pressed or k.echo:
			return
		if k.keycode == KEY_M:
			if _map_open:
				return
			toggle_map_overlay()
			get_viewport().set_input_as_handled()


func _show_shop() -> void:
	_run_layer.visible = true
	if _topbar != null and is_instance_valid(_topbar):
		_topbar.visible = true
	_reward_backdrop = ""
	_map.visible = true
	_shop.visible = true
	_campfire.visible = false
	_event.visible = false
	_shop.call("set_shop", _info, _planning, _units, _card_vars, _scroll_meta)
	_refresh_topbar(true)
	_probe_update()


func _show_campfire() -> void:
	_run_layer.visible = true
	if _topbar != null and is_instance_valid(_topbar):
		_topbar.visible = true
	_reward_backdrop = ""
	_map.visible = true
	_shop.visible = false
	_campfire.visible = true
	_event.visible = false
	_campfire.call("set_campfire", _info, _planning, _units, _card_vars)
	_refresh_topbar(true)
	_probe_update()


func _show_event() -> void:
	_run_layer.visible = true
	if _topbar != null and is_instance_valid(_topbar):
		_topbar.visible = true
	_reward_backdrop = ""
	_map.visible = true
	_shop.visible = false
	_campfire.visible = false
	_event.visible = true
	_event.call("set_event", _info, _planning, _units, _card_vars, _events_doc)
	_event.call("refresh", _info)
	_refresh_topbar(true)
	_probe_update()


# ===========================================================================
# 路线图 → 节点
# ===========================================================================
func _on_node_selected(node_id: int) -> void:
	if _handle == 0:
		return
	var res: Dictionary = _mdl.call("RunEnterNode", _handle, node_id)
	_info = res
	if not bool(res.get("ok", false)):
		return
	var enter: Dictionary = res.get("enter", {})
	var kind := String(enter.get("kind", ""))
	match kind:
		"battle":
			_start_battle(String(enter.get("level_id", "")), String(enter.get("node_type", "")))
		"shop", "campfire", "event":
			_play_run_transition(_enter_room.bind(kind))


func _enter_room(kind: String) -> void:
	_refresh_all()
	match kind:
		"shop": _show_shop()
		"campfire": _show_campfire()
		"event": _show_event()


# ===========================================================================
# 战斗
# ===========================================================================
## BATON_05A：地图 → 战斗也走右→左黑幕；黑幕盖满的那一帧才真正实例化战斗场景。
func _start_battle(level_id: String, node_type: String = "") -> void:
	_close_map_overlay()
	_play_run_transition(func() -> void: _start_battle_now(level_id, node_type))


## 长局层转场（与战役阶段切换共用同一份 `场景转场.tscn` 右→左黑幕）。
func _play_run_transition(mid: Callable) -> void:
	_force_clear_popups()
	if _transition == null or not is_instance_valid(_transition):
		mid.call()
		return
	_transition.call("play", mid)
	run_transition_probe = String(_transition.call("probe"))


## BATON_05A：场景切换前的强制清场 —— 引擎 tooltip / 大地图浮层 / 牌堆检视 / 选择器 /
## 事件与商店的悬停提示和飘字 / 战斗场景内的气泡与说明，全部立刻收起（绝不把旧卡带进下一幕）。
func _force_clear_popups() -> void:
	_reward.call("force_clear_popups")
	if _transition != null and is_instance_valid(_transition) and _transition.has_method("dismiss_system_tooltips"):
		_transition.call("dismiss_system_tooltips")
	if _map_overlay != null and is_instance_valid(_map_overlay) and bool(_map_overlay.call("is_open")):
		_map_overlay.call("close")
	_release_map_pause()
	_map_open = false
	if _topbar != null and is_instance_valid(_topbar) and _topbar.has_method("set_map_active"):
		_topbar.call("set_map_active", false)
	if _scroll_bar != null and _scroll_bar.has_method("close_menu"):
		_scroll_bar.call("close_menu")
	_scroll_menu_open = false
	if _deck_viewer != null and is_instance_valid(_deck_viewer) and _deck_viewer.has_method("close_now"):
		_deck_viewer.call("close_now")
	if _deck_picker != null and is_instance_valid(_deck_picker):
		if _deck_picker.has_method("is_open") and bool(_deck_picker.call("is_open")):
			_deck_picker.call("close")
		_deck_picker.visible = false
	if _event != null and is_instance_valid(_event) and _event.has_method("force_clear_popups"):
		_event.call("force_clear_popups")
	if _shop != null and is_instance_valid(_shop) and _shop.has_method("force_clear_popups"):
		_shop.call("force_clear_popups")
	if _campfire != null and is_instance_valid(_campfire) and _campfire.has_method("force_clear_popups"):
		_campfire.call("force_clear_popups")
	if _card_modal != null and is_instance_valid(_card_modal) and _card_modal.has_method("force_clear_popups"):
		_card_modal.call("force_clear_popups")
	if _battle != null and is_instance_valid(_battle) and _battle.has_method("force_clear_popups"):
		_battle.call("force_clear_popups")


func _start_battle_now(level_id: String, node_type: String = "") -> void:
	if _battle != null and is_instance_valid(_battle):
		_free_battle()
	var scene := (load(BATTLE_SCENE_PATH) as PackedScene).instantiate()
	_battle = scene
	# BATON_A：每场战斗各自一个种子（run 种子 ⊕ 节点 ⊕ 场次）。
	# test_mode 下传 0 = 让战役场景退回既有确定性种子，截图/自检读数保持不变。
	var battle_seed := 0
	if not App.test_mode:
		battle_seed = SeedSource.battle(_seed, int(_info.get("active_node", -1)), _battle_index)
		_battle_index += 1
	scene.call("set_run_context", level_id, int(_info.get("hp", 80)),
		int(_info.get("max_hp", 80)), _info.get("deck", []),
		int(_info.get("gold", 0)), _display_layer(),
		int(_info.get("layers", 9)), self, battle_seed, _info.get("researched_techs", []),
		node_type, _handle)
	_run_layer.visible = false
	_battle_slot.add_child(scene)
	# BATON_H2：战斗 HUD 顶栏的「地图」图标接到唯一那份只读大地图浮层。
	if scene.has_method("bind_run_map"):
		scene.call("bind_run_map", Callable(self, "toggle_map_overlay"))
	_mount_scroll_bar_in_battle()
	_refresh_scroll_bars()
	_probe_update()


## 把内嵌战斗场景的 07 探针复制到 RunRoot 根节点（不重算规则，只读真实属性）。
func _sync_battle_proxies() -> void:
	if _battle == null or not is_instance_valid(_battle):
		return
	b07_phase = str(_battle.get("phase_name"))
	b07_battle_phase = str(_battle.get("battle_phase"))
	b07_built_count = int(_battle.get("built_count"))
	b07_blueprint_probe = str(_battle.get("blueprint_probe"))
	b07_hand_probe = str(_battle.get("hand_probe"))
	b07_production_probe = str(_battle.get("production_probe"))
	b07_planned_towers = int(_battle.get("planned_towers"))
	b07_pile_probe = str(_battle.get("pile_probe"))
	b07_alloc_confirms = int(_battle.get("alloc_confirms"))
	b07_reforge_probe = str(_battle.get("reforge07_probe"))
	b07_alloc_probe = str(_battle.get("reforge07_alloc_probe"))
	b07_alloc_pool = int(_battle.get("reforge07_alloc_pool"))
	b07_alloc_self_consistent = int(_battle.get("reforge07_alloc_self_consistent"))
	b07_confirm_probe = str(_battle.get("reforge07_confirm_probe"))
	b07_confirm_applied = int(_battle.get("reforge07_confirm_applied"))
	av_pool_applied = int(b07_alloc_pool > 0 and b07_alloc_pool == b07_confirm_applied)
	b07_confirm_hp_delta = int(_battle.get("reforge07_confirm_hp_delta"))
	b07_confirm_hp_eq = int(_battle.get("reforge07_confirm_hp_eq"))
	b07_battle_finished = int(_battle.get("reforge07_battle_finished"))
	b07_battle_time = float(_battle.get("reforge07_battle_time"))
	b07_front_formation_ok = int(_battle.get("reforge07_formation_player_front_ok"))
	b07_repeat_probe = str(_battle.get("reforge07_repeat_probe"))
	b07_repeat_same = int(_battle.get("reforge07_repeat_same"))
	b07_repeat_ok = int(_battle.get("reforge07_repeat_ok"))


## 正式远征入口代理：真实输入事件拖蓝图 / 拖牌要用到内嵌战斗场景的格子屏幕坐标。
func screen_pos_of_tile(tile: int) -> Vector2:
	if _battle == null or not is_instance_valid(_battle) or not _battle.has_method("screen_pos_of_tile"):
		return Vector2(-1.0, -1.0)
	return _battle.call("screen_pos_of_tile", tile)


func debug_reforge07_advance(seconds: float = 1.0) -> bool:
	if _battle == null or not is_instance_valid(_battle) or not _battle.has_method("debug_reforge07_advance"):
		return false
	var ok := bool(_battle.call("debug_reforge07_advance", seconds))
	_sync_battle_proxies()
	return ok


func debug_allocate_spread() -> bool:
	if _battle == null or not is_instance_valid(_battle) or not _battle.has_method("debug_allocate_spread"):
		return false
	var ok := bool(_battle.call("debug_allocate_spread"))
	_sync_battle_proxies()
	return ok


func debug_reforge07_repeat_confirm() -> bool:
	if _battle == null or not is_instance_valid(_battle) or not _battle.has_method("debug_reforge07_repeat_confirm"):
		return false
	var ok := bool(_battle.call("debug_reforge07_repeat_confirm"))
	_sync_battle_proxies()
	return ok


## BATON_05A 截图/自检代理（全部转发内嵌战役场景的真实调试钩子，不绕规则）：
## 用正式蓝图搭出过渡营地 → 训练三张起手牌并快进到战后分伤 → 整批分配 → 确认收场。
func debug_battle_apply_camp() -> bool:
	if _battle == null or not is_instance_valid(_battle) or not _battle.has_method("debug_apply_transition_camp"):
		return false
	var ok := bool(_battle.call("debug_apply_transition_camp"))
	_sync_battle_proxies()
	return ok


func debug_battle_enter_allocation(extra: int = 8) -> bool:
	if _battle == null or not is_instance_valid(_battle) or not _battle.has_method("debug_enter_allocation"):
		return false
	var ok := bool(_battle.call("debug_enter_allocation", false, extra))
	_sync_battle_proxies()
	return ok


func _process(delta: float) -> void:
	_sync_battle_proxies()
	process_probe += 1
	_probe_wait += delta
	# 探针必须**永远**在刷新（地图 / 战利品 / 三选一弹窗阶段没有战斗场景）：
	# 否则 `reward_modal_probe` 会停在开弹窗那一刻，截图断言读到的是旧值。
	if _probe_wait >= 0.1:
		_probe_wait = 0.0
		_refresh_scroll_bars()
		_probe_update()
	if _battle == null or not is_instance_valid(_battle):
		return
	if _battle_phase() != "planning" and _scroll_bar != null and _scroll_bar.has_method("is_menu_open"):
		if bool(_scroll_bar.call("is_menu_open")):
			_scroll_bar.call("close_menu")


## 由战役场景在进入 result 时回调（真实 outcome + 战后本体血量）。
## BATON_05A：若本场有战利品待领，**不拆战斗场景、不切回地图** —— 战利品页直接压在战斗竞技场之上，
## 直到玩家点「继续前进」由转场黑幕盖满那一刻才释放战斗场景回地图。
func on_battle_finished(outcome: String, player_hp: int) -> void:
	if _handle == 0:
		return
	var res: Dictionary = _mdl.call("RunBattleFinished", _handle, outcome, player_hp)
	_info = res
	_refresh_all()
	if bool(_info.get("finished", false)):
		_play_run_transition(_finish_battle_run)
	elif _info.get("pending_reward", null) != null:
		_show_reward_over_battle()
	else:
		_play_run_transition(_return_from_battle)


func _finish_battle_run() -> void:
	_free_battle()
	_show_run_end()


## 战利品页压在仍然存活的战斗竞技场场景之上（不是地图）。只显示战利品面板（+ 三选一弹窗），
## 隐藏地图 / 顶栏 / 其他长局界面；战斗场景在此阶段已停在 result，不再推进模型。
func _show_reward_over_battle() -> void:
	_run_layer.visible = true
	if _topbar != null and is_instance_valid(_topbar):
		_topbar.visible = false
	_map.visible = false
	_shop.visible = false
	_campfire.visible = false
	_event.visible = false
	_run_end.visible = false
	_deck_picker.visible = false
	_reward_backdrop = "battle"
	if _battle != null and is_instance_valid(_battle) and _battle.has_method("force_clear_popups"):
		_battle.call("force_clear_popups")
	_reward.call("open", _info, _planning, _units, _card_vars)
	_probe_update()


func on_battle_restart_requested() -> void:
	_play_run_transition(_return_from_battle)


func _return_from_battle() -> void:
	_free_battle()
	_refresh_all()
	_show_map()


func _free_battle() -> void:
	# 先把唯一那组卷轴栏搬回长局顶栏，再拆战斗场景（顺序反了会把栏一起 free 掉）。
	_unmount_scroll_bar()
	if _battle != null and is_instance_valid(_battle):
		_battle.queue_free()
	_battle = null


# ===========================================================================
# 战利品
# ===========================================================================
func _on_claim_gold() -> void:
	var res: Dictionary = _mdl.call("RunRewardClaimGold", _handle)
	_info = res
	_refresh_topbar(true)
	_reward.call("refresh", _info)
	_probe_update()


func _on_claim_scroll() -> void:
	var res: Dictionary = _mdl.call("RunRewardClaimScroll", _handle)
	_info = res
	var failed := not bool(res.get("ok", false)) and String(res.get("scroll_id", "")).is_empty()
	_refresh_topbar(true)
	_reward.call("refresh", _info)
	if failed:
		_reward.call("show_notice", I18n.t("scroll.slot.full_toast"))
	_probe_update()


# ===========================================================================
# 卷轴（顶栏 / 战斗规划期浮条）
# ===========================================================================
func _on_scroll_use(slot: int) -> void:
	if _handle == 0:
		return
	if not _scroll_can_use():
		_scroll_feedback(I18n.t("scroll.menu.planning_only"))
		return
	var battle_handle := _campaign_handle()
	if battle_handle == 0:
		_scroll_feedback(I18n.t("scroll.use.no_battle"))
		return
	var res: Dictionary = _mdl.call("RunUseScroll", _handle, battle_handle, slot)
	_info = res
	_scroll_sig = ""
	if bool(res.get("ok", false)):
		var action: Dictionary = res.get("action", {})
		var sid := String(action.get("scroll_id", ""))
		_scroll_feedback(I18n.t("scroll.use.done", {"name": I18n.t("scroll." + sid + ".name")}))
	else:
		_scroll_feedback(_reason_text(String(res.get("reason", ""))))
	_refresh_topbar(true)
	_probe_update()


func _on_scroll_discard(slot: int) -> void:
	if _handle == 0:
		return
	var res: Dictionary = _mdl.call("RunDiscardScroll", _handle, slot)
	_info = res
	_scroll_sig = ""
	if bool(res.get("ok", false)):
		var sid := String(res.get("scroll_id", ""))
		_scroll_feedback(I18n.t("scroll.discard.done", {"name": I18n.t("scroll." + sid + ".name")}))
	else:
		_scroll_feedback(_reason_text(String(res.get("reason", ""))))
	_refresh_topbar(true)
	_probe_update()


func _scroll_feedback(text: String) -> void:
	if _scroll_bar != null and _scroll_bar.has_method("flash"):
		_scroll_bar.call("flash", text)


func _campaign_handle() -> int:
	if _battle == null or not is_instance_valid(_battle):
		return 0
	if _battle.has_method("campaign_handle"):
		return int(_battle.call("campaign_handle"))
	var raw: Variant = _battle.get("_handle")
	return 0 if raw == null else int(raw)


func _on_reward_card(index: int) -> void:
	var res: Dictionary = _mdl.call("RunRewardChoose", _handle, index)
	_info = res
	_refresh_all()
	_reward.call("refresh", _info)


# ===========================================================================
# 战后三选一独立弹窗（BATON_A）
# ===========================================================================
## 打开居中三选一：终点坐标每次现读顶栏牌堆图标（绝不复用上一次的矩形）。
func _open_card_modal() -> void:
	if _card_modal == null or not is_instance_valid(_card_modal):
		return
	var pending: Variant = _info.get("pending_reward", null)
	if not (pending is Dictionary):
		return
	if bool((pending as Dictionary).get("resolved", false)):
		return
	var anchor := Rect2()
	if _topbar != null and _topbar.has_method("deck_anchor_rect"):
		anchor = _topbar.call("deck_anchor_rect") as Rect2
	_card_modal.call("set_deck_anchor", anchor)
	_card_modal.call("open", _info, _planning, _units, _card_vars)
	_probe_update()


## 选中一张卡：Model 里牌组 +1（唯一结算口），随后由弹窗播飞牌。
func _on_card_modal_chosen(index: int) -> void:
	if _handle == 0:
		return
	_on_reward_card(index)
	_probe_update()


## 飞牌抵达顶栏牌堆图标：闪烁 + 微震 + 张数读数早已 +1。
func _on_reward_deck_hit() -> void:
	if _topbar != null and _topbar.has_method("flash_deck"):
		_topbar.call("flash_deck")
	_probe_update()


func _on_card_modal_closed() -> void:
	_probe_update()


## BATON_05A（StS 奖励流）：三选一「跳过」**只关掉选牌弹窗**，不消费卡牌奖励 ——
## Model 只记 skipped（不置 resolved / 不入袋），战利品页的「卡牌奖励」行保持可点、
## 直到玩家真的选了一张、或点「继续前进」离场（LeaveReward 才把未领的牌记跳过）。
func _on_reward_skip() -> void:
	var pending: Variant = _info.get("pending_reward")
	if _handle == 0 or not bool(_reward.call("is_open")) or not (pending is Dictionary) \
			or bool((pending as Dictionary).get("resolved", false)):
		_card_modal.call("finish_skip", false)
		return
	_force_clear_popups()
	var res: Dictionary = _mdl.call("RunRewardSkip", _handle)
	var accepted := bool(res.get("ok", false))
	_card_modal.call("finish_skip", accepted)
	if not accepted:
		return
	_info = res
	_refresh_all()
	_reward.call("refresh", _info)
	_probe_update()


## 「继续前进」：先清场，再走右→左黑幕；黑幕盖满的那一帧才离场并换回地图（房间转场）。
func _on_reward_continue() -> void:
	if _card_modal.visible:
		return
	if _handle == 0 or not bool(_reward.call("is_open")):
		return
	_play_run_transition(_finish_reward_leave)


## 转场中点：结算离场（未领奖励记跳过）、释放战斗场景、切回地图并聚焦下一层可选节点。
func _finish_reward_leave() -> void:
	if _handle == 0:
		return
	var res: Dictionary = _mdl.call("RunRewardLeave", _handle)
	_info = res
	_reward.call("close")
	_free_battle()
	_refresh_all()
	_show_map()
	_probe_update()


# ===========================================================================
# BATON_H2 全局虚幻锻锤升级演出（营火 / 事件共用；未来商店 / 奖励升级也走这里）
# ===========================================================================
func _play_upgrade_fx(card_id: String) -> void:
	if card_id.is_empty():
		return
	if _upgrade_fx == null or not is_instance_valid(_upgrade_fx):
		return
	if bool(_upgrade_fx.call("is_playing")):
		return
	var anchor := Rect2()
	if _topbar != null and _topbar.has_method("deck_anchor_rect"):
		anchor = _topbar.call("deck_anchor_rect") as Rect2
	_upgrade_playing = true
	_upgrade_fx.call("play", card_id, _planning, _units, _card_vars, anchor)
	_probe_update()


func _on_upgrade_finished() -> void:
	_upgrade_playing = false
	_probe_update()


# ===========================================================================
# 商店
# ===========================================================================
func _on_shop_buy(slot: int) -> void:
	var res: Dictionary = _mdl.call("RunShopBuy", _handle, slot)
	_info = res
	if not bool(res.get("ok", false)):
		_shop.call("show_toast", _reason_text(String(res.get("reason", ""))))
	else:
		var action: Dictionary = res.get("action", {})
		_shop.call("show_toast", I18n.t("run.shop.bought", {
			"name": I18n.t("card." + String(action.get("card_id", "")))}), 1.4)
	_refresh_all()
	_show_shop()


func _on_shop_scroll_buy(slot: int) -> void:
	var res: Dictionary = _mdl.call("RunShopBuyScroll", _handle, slot)
	_info = res
	_scroll_sig = ""
	if not bool(res.get("ok", false)):
		_shop.call("show_toast", _reason_text(String(res.get("reason", ""))))
	else:
		var action: Dictionary = res.get("action", {})
		var sid := String(action.get("scroll_id", ""))
		_shop.call("show_toast", I18n.t("run.shop.scroll.bought", {
			"name": I18n.t("scroll." + sid + ".name")}), 1.5)
	_refresh_all()
	_show_shop()


## BATON_E：商店 2 个固定科技位（槽 1 通用 / 槽 2 单位）。
func _on_shop_buy_tech(slot: int) -> void:
	var res: Dictionary = _mdl.call("RunShopBuyTech", _handle, slot)
	_info = res
	if not bool(res.get("ok", false)):
		_shop.call("show_toast", _reason_text(String(res.get("reason", ""))))
	else:
		var action: Dictionary = res.get("action", {})
		_shop.call("show_toast", I18n.t("run.shop.bought", {
			"name": I18n.t("tech." + String(action.get("tech_id", "")) + ".name")}), 1.4)
	_refresh_all()
	_show_shop()


func _on_shop_remove() -> void:
	_picker_context = "shop_remove"
	_deck_picker.call("open", "remove", _info.get("deck", []), _planning, _units, _card_vars)


func _on_shop_leave() -> void:
	_play_run_transition(_finish_shop_leave)


func _finish_shop_leave() -> void:
	var res: Dictionary = _mdl.call("RunShopLeave", _handle)
	_info = res
	_refresh_all()
	_show_map()


# ===========================================================================
# 营火
# ===========================================================================
func _on_campfire_rest() -> void:
	var res: Dictionary = _mdl.call("RunCampfireRest", _handle)
	_info = res
	if bool(res.get("ok", false)):
		_campfire.call("show_toast", I18n.t("run.campfire.rest.done", {"hp": int(res.get("healed", 0))}), 1.5)
	else:
		_campfire.call("show_toast", _reason_text(String(res.get("reason", ""))))
	_refresh_all()
	_show_campfire()


func _on_campfire_forge() -> void:
	_picker_context = "campfire_forge"
	_deck_picker.call("open", "forge", _info.get("deck", []), _planning, _units, _card_vars)


func _on_picker_selection(_index: int) -> void:
	_probe_update()


func _on_picker_confirmed(deck_index: int) -> void:
	if _picker_context == "shop_remove":
		var res: Dictionary = _mdl.call("RunShopRemove", _handle, deck_index)
		_info = res
		if bool(res.get("ok", false)):
			var action: Dictionary = res.get("action", {})
			_shop.call("show_toast", I18n.t("run.shop.removed", {
				"name": I18n.t("card." + String(action.get("card_id", "")))}), 1.4)
		else:
			_shop.call("show_toast", _reason_text(String(res.get("reason", ""))))
		_refresh_all()
		_show_shop()
	elif _picker_context == "campfire_forge":
		var row := _deck_row(deck_index)
		if not row.is_empty():
			_campfire.call("show_compare", row, _planning, _units, _card_vars)
	elif _picker_context == "event_pick":
		var pending := _event_pending_option
		_picker_context = ""
		if pending >= 0:
			_model_event_choose(pending, deck_index)
		return
	_picker_context = ""


## BATON_F：多选确认（变化 2 张 / 连删）——统一交给 RunEventChooseMany。
func _on_picker_cards_confirmed(indices: Array) -> void:
	if _picker_context == "event_pick":
		var pending := _event_pending_option
		_picker_context = ""
		if pending >= 0:
			_model_event_choose_many(pending, indices)
		return
	_picker_context = ""


func _on_forge_confirmed(deck_index: int) -> void:
	# 升级前的那一行（牌组快照）—— 升级演出要用它做"原卡"卡面。
	var before_row := _deck_row(deck_index)
	var res: Dictionary = _mdl.call("RunCampfireForge", _handle, deck_index)
	_info = res
	if bool(res.get("ok", false)):
		var card_id := String(res.get("card_id", ""))
		if card_id.is_empty():
			card_id = String(before_row.get("card_id", ""))
		_campfire.call("show_toast", I18n.t("run.campfire.forge.done", {
			"name": I18n.t("card." + card_id)}), 1.5)
		# BATON_H2：营火锻造 → 全局虚幻锻锤升级演出（与事件升级共用同一份）。
		_play_upgrade_fx(card_id)
	else:
		_campfire.call("show_toast", _reason_text(String(res.get("reason", ""))))
	_refresh_all()
	_show_campfire()


## BATON_E：营火第三选 —— 付费研究（选择器回传 tech_id）。
func _on_campfire_tech(tech_id: String) -> void:
	var res: Dictionary = _mdl.call("RunCampfireResearch", _handle, tech_id)
	_info = res
	if not bool(res.get("ok", false)):
		_campfire.call("show_toast", _reason_text(String(res.get("reason", ""))))
	else:
		_campfire.call("show_toast", I18n.t("run.campfire.tech.done", {
			"name": I18n.t("tech." + tech_id + ".name")}), 1.5)
	_refresh_all()
	_show_campfire()


func _on_campfire_leave() -> void:
	_play_run_transition(_finish_campfire_leave)


func _finish_campfire_leave() -> void:
	var res: Dictionary = _mdl.call("RunCampfireLeave", _handle)
	_info = res
	_refresh_all()
	_show_map()


func _deck_row(index: int) -> Dictionary:
	for raw in _info.get("deck", []):
		var row: Dictionary = raw
		if int(row.get("index", -1)) == index:
			return row
	return {}


# ===========================================================================
# 随机事件
# ===========================================================================
func _on_event_option(index: int) -> void:
	if _handle == 0:
		return
	var ev: Dictionary = _info.get("event", {})
	var options: Array = ev.get("options", [])
	if index < 0 or index >= options.size():
		return
	var opt: Dictionary = options[index]
	if bool(opt.get("need_card", false)):
		_event_pending_option = index
		_picker_context = "event_pick"
		var need := maxi(int(opt.get("pick_count", 1)), 1)
		var filter := String(opt.get("pick_card_type", ""))
		if _count_event_picks(need, filter) < need:
			_event.call("show_notice", _reason_text("no_eligible_card"))
			return
		_deck_picker.call("open", String(opt.get("pick_mode", "remove")), _info.get("deck", []),
			_planning, _units, _card_vars, need, filter, String(opt.get("pick_enchant_id", "")))
		return
	_model_event_choose(index, -1)


## 事件挑牌前先数一下够不够（附魔要求卡型 / 未附魔 / 可打出；变化只要求张数）。
func _count_event_picks(need: int, filter: String) -> int:
	var n := 0
	for raw in _info.get("deck", []):
		var row: Dictionary = raw
		if bool(row.get("unplayable", false)):
			continue
		if not filter.is_empty() and String(row.get("card_type", "")) != filter:
			continue
		if not String(row.get("enchantment_id", "")).is_empty():
			continue
		n += 1
		if n >= need:
			return n
	return n


func _model_event_choose(index: int, deck_index: int) -> void:
	var res: Dictionary = _mdl.call("RunEventChoose", _handle, index, deck_index)
	_apply_event_result(index, res)

## 多选版：下标数组原样交给 Model（规则层负责数量 / 去重 / 资格）。
func _model_event_choose_many(index: int, indices: Array) -> void:
	var res: Dictionary = _mdl.call("RunEventChooseMany", _handle, index, indices)
	_apply_event_result(index, res)


func _apply_event_result(index: int, res: Dictionary) -> void:
	_info = res
	if not bool(res.get("ok", false)):
		var reason := String(res.get("reason", ""))
		if reason == "need_card":
			_event_pending_option = index
			_picker_context = "event_pick"
			var ev: Dictionary = _info.get("event", {})
			var options: Array = ev.get("options", [])
			if index >= 0 and index < options.size():
				var opt: Dictionary = options[index]
				var need := maxi(int(opt.get("pick_count", 1)), 1)
				var filter := String(opt.get("pick_card_type", ""))
				if _count_event_picks(need, filter) < need:
					_event.call("show_notice", _reason_text("no_eligible_card"))
					_picker_context = ""
					return
				_deck_picker.call("open", String(opt.get("pick_mode", "remove")), _info.get("deck", []),
					_planning, _units, _card_vars, need, filter, String(opt.get("pick_enchant_id", "")))
			return
		_event.call("show_notice", _reason_text(reason))
		_refresh_topbar(true)
		_probe_update()
		return
	_event_pending_option = -1
	_scroll_sig = ""
	_event.call("refresh", _info)
	# BATON_H2：事件里的「锻造 / 随机升级」→ 与营火同一支虚幻锻锤演出。
	if _event_option_upgrades(index):
		var ev_snap: Variant = res.get("event", {})
		if ev_snap is Dictionary:
			var cid := String((ev_snap as Dictionary).get("result_card_id", ""))
			if not cid.is_empty():
				_play_upgrade_fx(cid)
	_refresh_topbar(true)
	_probe_update()


## 当前事件的选择项是否是"升级卡牌"（只读 events.json 的 upgrade_card / random_upgrade_card）。
func _event_option_upgrades(index: int) -> bool:
	if _events_doc.is_empty() or index < 0:
		return false
	var ev: Dictionary = _info.get("event", {})
	var event_id := String(ev.get("event_id", ""))
	for raw in _events_doc.get("events", []):
		var row: Dictionary = raw
		if String(row.get("id", "")) != event_id:
			continue
		var opts: Array = row.get("options", [])
		if index >= opts.size():
			return false
		var opt: Dictionary = opts[index]
		return bool(opt.get("upgrade_card", false)) or bool(opt.get("random_upgrade_card", false))
	return false


func _on_event_continue() -> void:
	_play_run_transition(_finish_event_continue)


func _finish_event_continue() -> void:
	if _handle == 0:
		return
	var res: Dictionary = _mdl.call("RunEventLeave", _handle)
	_info = res
	_event.visible = false
	_refresh_all()
	# BATON_F：事件排出来的额外战斗（追敌 / 硬闯）——离场后立刻开打，打完才回大地图。
	var queued: Variant = _info.get("queued_battle", null)
	if queued is Dictionary and not (queued as Dictionary).is_empty():
		_start_battle_now(String((queued as Dictionary).get("level_id", "")))
		return
	_show_map()


# ===========================================================================
# 结算 / 重开
# ===========================================================================
func _show_run_end() -> void:
	_run_layer.visible = true
	if _topbar != null and is_instance_valid(_topbar):
		_topbar.visible = true
	_reward_backdrop = ""
	_map.visible = true
	_shop.visible = false
	_campfire.visible = false
	_event.visible = false
	_run_end.visible = true
	_run_end.call("open", _info, _planning, bool(_info.get("victory", false)))
	_probe_update()


func _on_restart() -> void:
	_start_new_run("")


# ===========================================================================
# 完整牌组
# ===========================================================================
func _open_deck_viewer() -> void:
	if _handle == 0:
		return
	var metas := RunCards.metas(_info.get("deck", []), _planning, _units, _card_vars)
	_deck_viewer.call("open", "run_deck", metas, false)


# ===========================================================================
# 文案
# ===========================================================================
func _reason_text(reason: String) -> String:
	var key := "run.toast." + reason
	if I18n.has(key):
		return I18n.t(key)
	return I18n.t("run.toast.rejected")


# ===========================================================================
# 截图 / 自检钩子（走真实 Model 调用，不伪造界面）
# ===========================================================================
func debug_new_run(seed: int = 13013) -> void:
	_start_new_run(str(seed))


## BATON_C 截图 / 自检钩子：开启画笔并走真实笔画通道画一条示例蓝线。
func debug_map_draw_sample() -> bool:
	if not is_instance_valid(_map):
		return false
	_map.call("debug_set_tool", 1)
	var ok := bool(_map.call("debug_draw_sample"))
	_probe_update()
	return ok


func debug_map_draw_clear() -> void:
	if is_instance_valid(_map):
		_map.call("clear_drawings")
	_probe_update()


func debug_map_canvas() -> Dictionary:
	if not is_instance_valid(_map):
		return {}
	return _map.call("debug_canvas") as Dictionary


func debug_map_draw_probe() -> String:
	if not is_instance_valid(_map):
		return ""
	return String(_map.call("debug_draw_probe"))


## BATON_C 截图钩子：把长卷轴滚到某一层（只改取景，不动任何规则状态）。
func debug_scroll_to_layer(layer: int) -> void:
	if is_instance_valid(_map):
		_map.call("debug_scroll_to_layer", layer)
	_probe_update()


## BATON_D 截图钩子：滚到 Boss 层并锁住（验证结算弹窗压在地图之上）。
func debug_scroll_to_boss() -> void:
	if is_instance_valid(_map):
		_map.call("debug_pin_scroll_to_layer", int(_info.get("layers", 9)))
	_probe_update()


func debug_show_reward() -> void:
	# 截图要同时看到金币 / 卷轴槽 / 三选一：换几个种子直到真的掉一卷（只影响截图）。
	for i in 48:
		_start_new_run(str(13013 + i))
		var node := _find_available(-1, "battle")
		if node.is_empty():
			return
		var enter: Dictionary = _mdl.call("RunEnterNode", _handle, int(node.get("id", -1)))
		_info = enter
		var res: Dictionary = _mdl.call("RunBattleFinished", _handle, "win", 70)
		_info = res
		var pending: Variant = res.get("pending_reward", null)
		if pending is Dictionary and not String((pending as Dictionary).get("scroll_id", "")).is_empty():
			break
	_refresh_all()
	_show_map()
	_reward.call("open", _info, _planning, _units, _card_vars)
	_probe_update()


## BATON_A 截图钩子：直接停在"独立三选一弹窗"上（不点金币/卷轴行，避免真实输入被遮罩挡住）。
func debug_show_reward_modal() -> void:
	debug_show_reward()
	_open_card_modal()


# ===========================================================================
# BATON_H2 截图 / 自检钩子（胜利战利品 / 地图浮层 / 升级演出）
# ===========================================================================
## 找一个**有金币、没有掉卷轴**的真实战斗奖励，停在《战斗胜利 / 战利品》页：
## 用来核验"本场没掉卷轴时绝不渲染空卷轴行"。
func debug_show_reward_no_scroll() -> void:
	var found := false
	for i in 96:
		_start_new_run(str(13013 + i))
		var node := _find_available(-1, "battle")
		if node.is_empty():
			return
		_mdl.call("RunEnterNode", _handle, int(node.get("id", -1)))
		_info = _mdl.call("RunBattleFinished", _handle, "win", 70)
		var pending: Variant = _info.get("pending_reward", null)
		if pending is Dictionary:
			var pd: Dictionary = pending
			var choices: Array = pd.get("choices", [])
			if int(pd.get("gold", 0)) > 0 and String(pd.get("scroll_id", "")).is_empty() \
					and not choices.is_empty():
				found = true
				break
	# 全部种子都掉卷轴（极不可能）：仍停在最后一局的战利品页，让截图配方自己报红。
	print("[run] debug_show_reward_no_scroll found=%s" % str(found))
	_refresh_all()
	_show_map()
	_reward.call("open", _info, _planning, _units, _card_vars)
	_probe_update()


## 真实入口：打开卡牌三选一（战利品页的「卡牌奖励」行走的就是这条）。
func debug_open_reward_modal() -> void:
	if not bool(_reward.call("is_open")):
		debug_show_reward_no_scroll()
	_open_card_modal()


func debug_reward_back() -> void:
	if _card_modal != null and is_instance_valid(_card_modal):
		_card_modal.call("debug_back")
	_probe_update()


func debug_reward_skip() -> void:
	if _card_modal != null and is_instance_valid(_card_modal) \
			and bool(_card_modal.call("is_open")):
		_card_modal.call("debug_skip")
		return
	_on_reward_skip()
	_probe_update()


func debug_reward_claim_gold() -> void:
	_on_claim_gold()


func debug_reward_continue() -> void:
	_on_reward_continue()


## 打开 / 关闭只读大地图浮层（与顶栏按钮、M 键同一条代码路径）。
func debug_open_map_overlay() -> void:
	_open_map_overlay()


func debug_close_map_overlay() -> void:
	_close_map_overlay()


func map_overlay_open() -> bool:
	return _map_open


## 播一次升级演出（默认用一张真实存在 upgrade 段的卡：attack_infantry）。
func debug_play_upgrade(card_id: String = "attack_infantry") -> bool:
	_play_upgrade_fx(card_id)
	return _upgrade_playing


func upgrade_playing() -> bool:
	return _upgrade_playing


## BATON_A 截图钩子：点亮第 index 张奖励卡的悬停态（放大 + 金色光晕）。
func debug_reward_hover(index: int) -> void:
	if _card_modal != null and is_instance_valid(_card_modal):
		_card_modal.call("debug_hover", index, true)
		_probe_update()


## BATON_A 截图钩子：打开查看子层（放大卡 + 关联迷你情报卡）。
func debug_reward_inspect(index: int) -> bool:
	var ok := false
	if _card_modal != null and is_instance_valid(_card_modal):
		ok = bool(_card_modal.call("debug_open_inspect", index))
		_probe_update()
	return ok


## BATON_A 截图钩子：自动挑"有关联情报"的那一张打开查看子层。
func debug_reward_inspect_best() -> bool:
	var ok := false
	if _card_modal != null and is_instance_valid(_card_modal):
		ok = bool(_card_modal.call("debug_inspect_first_with_intel"))
		_probe_update()
	return ok


## BATON_A 截图钩子：「升级查看」对照开关。
func debug_reward_upgrade() -> bool:
	var on := false
	if _card_modal != null and is_instance_valid(_card_modal):
		on = bool(_card_modal.call("debug_toggle_upgrade"))
		_probe_update()
	return on


## 真实开一场长局战斗（用于验证 RunRoot → 战役场景的牌组/血量注入）。
func debug_start_battle() -> void:
	_start_new_run("13013")
	var enter := _debug_navigate("battle", "")
	if enter.is_empty():
		return
	var level_id := String(enter.get("level_id", ""))
	_start_battle(level_id, String(enter.get("node_type", "")))


## BATON_F 截图钩子：真实拾取【老兵印记】（遗物 → enchant_card 随机刻轻便），
## 再沿真实出边进战斗；规划期打开牌堆检视就能看到带附魔飘带的牌。
func debug_battle_enchanted_card() -> void:
	_start_new_run("13013")
	if _handle == 0:
		return
	var relic: Dictionary = _mdl.call("RunDebugGrantRelic", _handle, "relic_veteran_seal")
	if not bool(relic.get("ok", false)):
		push_warning("[run] debug grant relic failed: " + String(relic.get("reason", "")))
	_info = _mdl.call("RunInfo", _handle) as Dictionary
	var enter := _debug_navigate("battle", "")
	if enter.is_empty():
		return
	_start_battle(String(enter.get("level_id", "")), String(enter.get("node_type", "")))


func debug_show_shop() -> void:
	_start_new_run("13013")
	if not _debug_navigate("shop", "").is_empty():
		_show_shop()


func debug_show_campfire() -> void:
	_start_new_run("13013")
	if not _debug_navigate("campfire", "").is_empty():
		_show_campfire()


func debug_show_event(event_id: String = "event_blacksmith") -> void:
	for i in 64:
		_start_new_run(str(13013 + i))
		var enter := _debug_navigate("event", event_id)
		if not enter.is_empty() and String(enter.get("event_id", "")) == event_id:
			_show_event()
			return


func debug_show_end(win: bool = true) -> void:
	if win:
		_start_new_run("13013")
		if _debug_navigate("boss", "").is_empty():
			return
		_info = _mdl.call("RunBattleFinished", _handle, "win", 80)
		_refresh_all()
		if bool(_info.get("finished", false)):
			_show_run_end()
	else:
		_start_new_run("13014")
		var node := _find_available(-1, "battle")
		if node.is_empty():
			return
		_mdl.call("RunEnterNode", _handle, int(node.get("id", -1)))
		_info = _mdl.call("RunBattleFinished", _handle, "lose", 0)
		_refresh_all()
		_show_run_end()


## 截图：新局 → 塞满 3 卷轴 → 沿真实路线进第 1 场战斗（规划期卷轴浮条可见）。
func debug_scroll_battle() -> void:
	_start_new_run("13013")
	for id in ["scroll_strength", "scroll_iron_wall", "scroll_haste"]:
		_mdl.call("RunDebugGrantScroll", _handle, id)
	_info = _mdl.call("RunInfo", _handle)
	var enter := _debug_navigate("battle", "")
	if not enter.is_empty():
		_start_battle(String(enter.get("level_id", "")), String(enter.get("node_type", "")))
	_refresh_all()


## 截图：打完第 1 层后回到地图 —— 已通关节点盖蜡封、走过路径加深加粗。
func debug_map_progress() -> void:
	_start_new_run("13013")
	var node := _find_available(-1, "battle")
	if node.is_empty():
		return
	_mdl.call("RunEnterNode", _handle, int(node.get("id", -1)))
	_mdl.call("RunBattleFinished", _handle, "win", 70)
	_mdl.call("RunRewardClaimGold", _handle)
	_mdl.call("RunRewardSkip", _handle)
	_mdl.call("RunRewardLeave", _handle)
	_info = _mdl.call("RunInfo", _handle)
	_scroll_sig = ""
	_refresh_all()
	_show_map()


## 截图：顶栏 3 卷轴满载（不战斗，用于看地图页的卷轴槽）。
func debug_fill_scrolls() -> void:
	if _handle == 0:
		_start_new_run("13013")
	for id in ["scroll_strength", "scroll_iron_wall", "scroll_haste"]:
		_mdl.call("RunDebugGrantScroll", _handle, id)
	_info = _mdl.call("RunInfo", _handle)
	_scroll_sig = ""
	_refresh_all()
	_show_map()


func debug_open_scroll_menu(slot: int = 0) -> void:
	if _scroll_bar != null and _scroll_bar.has_method("debug_open"):
		_scroll_bar.call("debug_open", slot)


func _debug_navigate(target_type: String, event_id: String) -> Dictionary:
	var res: Dictionary = _mdl.call("RunDebugNavigateTo", _handle, target_type, event_id)
	_info = res
	_scroll_sig = ""
	_refresh_all()
	return res.get("enter", {}) if bool(res.get("ok", false)) else {}


func _find_available(layer: int, node_type: String) -> Dictionary:
	for raw in _info.get("nodes", []):
		var node: Dictionary = raw
		if String(node.get("state", "")) != "available":
			continue
		if layer > 0 and int(node.get("layer", 0)) != layer:
			continue
		if not node_type.is_empty() and String(node.get("type", "")) != node_type:
			continue
		return node
	return {}


func deck_metas() -> Array:
	return RunCards.metas(_info.get("deck", []), _planning, _units, _card_vars)
