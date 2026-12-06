extends Node
## 职责：长局主流程编排（路线图 ↔ 战斗 ↔ 商店 ↔ 营火 ↔ 结算）。
## 属于：Screens/run
## 纪律：
##   · 长局规则只在 Model/Run（RunState）；这里只转发玩家选择、刷新界面；
##   · 战斗场景只拿到「牌组副本 + 本体血量上限 + 关卡 id」，战后由 RunRoot 调 RunBattleFinished；
##   · 场景树全部来自可编辑 .tscn，本脚本不手拼复杂布局。

const JsonFile := preload("res://Engine/util/json_file.gd")
const RunCards := preload("res://Screens/run/RunCards.gd")
const BATTLE_SCENE_PATH := "res://Screens/scenes/" + "\u6218\u5f79.tscn"
const Juice := preload("res://Screens/world/art/juice_config.gd")

const UNITS_JSON := "res://Content/data/units.json"
const COMBAT_JSON := "res://Content/data/combat.json"
const PLANNING_JSON := "res://Content/data/planning.json"
const LEVELS_JSON := "res://Content/data/levels.json"
const RUN_CONFIG_JSON := "res://Content/data/run_config.json"

@onready var _run_layer: CanvasLayer = %RunLayer
@onready var _topbar: Control = %RunTopBar
@onready var _map: Control = %MapScreen
@onready var _shop: Control = %ShopScreen
@onready var _campfire: Control = %CampfireScreen
@onready var _reward: Control = %RewardOverlay
@onready var _run_end: Control = %RunEndOverlay
@onready var _deck_picker: Control = %DeckPicker
@onready var _deck_viewer: Control = %DeckViewer
@onready var _battle_slot: Node = %BattleSlot

var _mdl: RefCounted = null
var _handle := 0
var _seed := 0
var _info: Dictionary = {}
var _units: Dictionary = {}
var _combat: Dictionary = {}
var _planning: Dictionary = {}
var _levels: Dictionary = {}
var _run_cfg: Dictionary = {}
var _card_vars: Dictionary = {"card": {}}
var _picker_context := ""
var _battle: Node = null
var _data_ok := false

## 截图 / 自检探针（shot_runner 读场景属性）。
var run_probe := "hp=0 gold=0 layer=0"
## BATON_14：战利品面板读数（金币/卷轴/卡牌领取态）。
var reward_probe := ""


func _ready() -> void:
	if not _load_data():
		return
	_wire()
	_topbar.call("setup_texts")
	_map.call("setup_texts")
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
	if _units.is_empty() or _planning.is_empty() or _levels.is_empty() or _run_cfg.is_empty():
		push_error("[run] data tables missing")
		return false
	_build_card_vars()
	_data_ok = true
	return true


func _build_card_vars() -> void:
	_card_vars = {"card": {}}
	for raw in _planning.get("cards", []):
		var card: Dictionary = raw
		var card_id := String(card.get("id", ""))
		if card_id.is_empty():
			continue
		_card_vars["card"][card_id] = _mdl.call("TextContext", "card", card, {})


func _wire() -> void:
	_topbar.connect("deck_requested", _open_deck_viewer)
	_map.connect("node_selected", _on_node_selected)
	_reward.connect("claim_gold_requested", _on_claim_gold)
	_reward.connect("claim_scroll_requested", _on_claim_scroll)
	_reward.connect("card_chosen_requested", _on_reward_card)
	_reward.connect("skip_requested", _on_reward_skip)
	_reward.connect("continue_requested", _on_reward_continue)
	_shop.connect("buy_requested", _on_shop_buy)
	_shop.connect("remove_requested", _on_shop_remove)
	_shop.connect("leave_requested", _on_shop_leave)
	_campfire.connect("rest_requested", _on_campfire_rest)
	_campfire.connect("forge_pick_requested", _on_campfire_forge)
	_campfire.connect("forge_confirmed", _on_forge_confirmed)
	_campfire.connect("leave_requested", _on_campfire_leave)
	_run_end.connect("restart_requested", _on_restart)
	_deck_picker.connect("card_confirmed", _on_picker_confirmed)
	_deck_picker.connect("selection_changed", _on_picker_selection)


# ===========================================================================
# 新局 / 刷新
# ===========================================================================
func _start_new_run(seed_value: Variant = "") -> void:
	if not _data_ok:
		return
	_free_battle()
	if _handle != 0:
		_mdl.call("RunFree", _handle)
		_handle = 0
	var text := String(seed_value).strip_edges()
	_seed = int(text) if not text.is_empty() else int(Time.get_unix_time_from_system())
	var res: Dictionary = _mdl.call("RunNew", _units, _combat, _planning, _levels, _run_cfg, _seed)
	if not bool(res.get("ok", false)):
		push_error("[run] RunNew failed: " + str(res.get("errors", [])))
		return
	_handle = int(res.get("handle", 0))
	_info = res
	_reward.visible = false
	_run_end.visible = false
	_deck_picker.visible = false
	_refresh_all()
	_show_map()


func _refresh_all() -> void:
	if _handle == 0:
		return
	_info = _mdl.call("RunInfo", _handle) as Dictionary
	_refresh_topbar(true)
	if _map.visible:
		_map.call("set_map", _info)
	_probe_update()


func _refresh_topbar(animate_gold: bool) -> void:
	_topbar.call("set_state", int(_info.get("hp", 0)), int(_info.get("max_hp", 1)),
		int(_info.get("gold", 0)), _display_layer(),
		int(_info.get("layers", 7)), animate_gold)


## 顶栏层数：进节点时显示该节点所在层；在路线图上显示下一层。
func _display_layer() -> int:
	var layers := maxi(int(_info.get("layers", 7)), 1)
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
	if _reward != null and _reward.has_method("probe_text"):
		reward_probe = String(_reward.call("probe_text"))
	run_probe = "hp=%d max=%d gold=%d layer=%d layers=%d deck=%d finished=%d victory=%d reward=%d choices=%d scrolls=%d shop=%d sold=%d removed=%d campfire=%d rested=%d forged=%d end=%d battle=%d phase=%s hand=%d picker_sel=%d" % [
		int(_info.get("hp", 0)), int(_info.get("max_hp", 1)), int(_info.get("gold", 0)),
		_display_layer(), int(_info.get("layers", 7)),
		int(_info.get("deck_count", 0)),
		1 if bool(_info.get("finished", false)) else 0,
		1 if bool(_info.get("victory", false)) else 0,
		1 if pending != null else 0,
		choices_n, scroll_n,
		1 if _shop.visible else 0, sold_n, int(_info.get("removed", 0)),
		1 if _campfire.visible else 0, rested_n, forged_n,
		1 if _run_end.visible else 0,
		1 if _battle != null and is_instance_valid(_battle) else 0,
		battle_phase, hand_n, picker_sel]


func _show_map() -> void:
	_run_layer.visible = true
	_map.visible = true
	_shop.visible = false
	_campfire.visible = false
	_run_end.visible = false
	_map.call("set_map", _info)
	_refresh_topbar(true)
	_probe_update()


func _show_shop() -> void:
	_run_layer.visible = true
	_map.visible = true
	_shop.visible = true
	_campfire.visible = false
	_shop.call("set_shop", _info, _planning, _units, _card_vars)
	_refresh_topbar(true)
	_probe_update()


func _show_campfire() -> void:
	_run_layer.visible = true
	_map.visible = true
	_shop.visible = false
	_campfire.visible = true
	_campfire.call("set_campfire", _info, _planning, _units, _card_vars)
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
			_start_battle(String(enter.get("level_id", "")))
		"shop":
			_refresh_all()
			_show_shop()
		"campfire":
			_refresh_all()
			_show_campfire()


# ===========================================================================
# 战斗
# ===========================================================================
func _start_battle(level_id: String) -> void:
	if _battle != null and is_instance_valid(_battle):
		_free_battle()
	var scene := (load(BATTLE_SCENE_PATH) as PackedScene).instantiate()
	_battle = scene
	scene.call("set_run_context", level_id, int(_info.get("hp", 80)),
		int(_info.get("max_hp", 80)), _info.get("deck", []),
		int(_info.get("gold", 0)), _display_layer(),
		int(_info.get("layers", 7)), self)
	_run_layer.visible = false
	_battle_slot.add_child(scene)
	_probe_update()


## 由战役场景在进入 result 时回调（真实 outcome + 战后本体血量）。
func on_battle_finished(outcome: String, player_hp: int) -> void:
	if _handle == 0:
		return
	_free_battle()
	var res: Dictionary = _mdl.call("RunBattleFinished", _handle, outcome, player_hp)
	_info = res
	_refresh_all()
	if bool(_info.get("finished", false)):
		_show_run_end()
	elif _info.get("pending_reward", null) != null:
		_show_map()
		_reward.call("open", _info, _planning, _units, _card_vars)
		_probe_update()
	else:
		_show_map()


func on_battle_restart_requested() -> void:
	_free_battle()
	_refresh_all()
	_show_map()


func _free_battle() -> void:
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
	_refresh_topbar(true)
	_reward.call("refresh", _info)
	_probe_update()


func _on_reward_card(index: int) -> void:
	var res: Dictionary = _mdl.call("RunRewardChoose", _handle, index)
	_info = res
	_refresh_all()
	_reward.call("refresh", _info)


func _on_reward_skip() -> void:
	var res: Dictionary = _mdl.call("RunRewardSkip", _handle)
	_info = res
	_refresh_all()
	_reward.call("refresh", _info)


func _on_reward_continue() -> void:
	var res: Dictionary = _mdl.call("RunRewardLeave", _handle)
	_info = res
	_reward.call("close")
	_refresh_all()
	_show_map()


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


func _on_shop_remove() -> void:
	_picker_context = "shop_remove"
	_deck_picker.call("open", "remove", _info.get("deck", []), _planning, _units, _card_vars)


func _on_shop_leave() -> void:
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
	_picker_context = ""


func _on_forge_confirmed(deck_index: int) -> void:
	var res: Dictionary = _mdl.call("RunCampfireForge", _handle, deck_index)
	_info = res
	if bool(res.get("ok", false)):
		_campfire.call("show_toast", I18n.t("run.campfire.forge.done", {
			"name": I18n.t("card." + String(res.get("card_id", "")))}), 1.5)
	else:
		_campfire.call("show_toast", _reason_text(String(res.get("reason", ""))))
	_refresh_all()
	_show_campfire()


func _on_campfire_leave() -> void:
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
# 结算 / 重开
# ===========================================================================
func _show_run_end() -> void:
	_run_layer.visible = true
	_map.visible = true
	_shop.visible = false
	_campfire.visible = false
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


## 真实开一场长局战斗（用于验证 RunRoot → 战役场景的牌组/血量注入）。
func debug_start_battle() -> void:
	_start_new_run("13013")
	var node := _find_available(1, "battle")
	if node.is_empty():
		return
	var enter: Dictionary = _mdl.call("RunEnterNode", _handle, int(node.get("id", -1)))
	_info = enter
	var level_id := String((enter.get("enter", {}) as Dictionary).get("level_id", ""))
	_start_battle(level_id)


func debug_show_shop() -> void:
	_start_new_run("13013")
	_jump_to(3, "shop")


func debug_show_campfire() -> void:
	_start_new_run("13013")
	_jump_to(3, "campfire")


func debug_show_end(win: bool = true) -> void:
	if win:
		_start_new_run("13013")
		_auto_to_boss()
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


func _jump_to(target_layer: int, target_type: String) -> void:
	var guard := 0
	while _handle != 0 and guard < 16 and not bool(_info.get("finished", false)):
		guard += 1
		if int(_info.get("layer", 0)) >= target_layer - 1:
			var node := _find_available(target_layer, target_type)
			if not node.is_empty():
				var enter: Dictionary = _mdl.call("RunEnterNode", _handle, int(node.get("id", -1)))
				_info = enter
				_refresh_all()
				var kind := String((enter.get("enter", {}) as Dictionary).get("kind", ""))
				if kind == "shop":
					_show_shop()
				elif kind == "campfire":
					_show_campfire()
				return
		var step := _find_available(-1, "battle")
		if step.is_empty():
			step = _find_available(-1, "campfire")
		if step.is_empty():
			step = _find_available(-1, "shop")
		if step.is_empty():
			return
		_auto_node(step)


func _auto_to_boss() -> void:
	var guard := 0
	while _handle != 0 and guard < 20 and not bool(_info.get("finished", false)):
		guard += 1
		var step := _find_available(-1, "battle")
		if step.is_empty():
			step = _find_available(-1, "elite")
		if step.is_empty():
			step = _find_available(-1, "boss")
		if step.is_empty():
			step = _find_available(-1, "campfire")
		if step.is_empty():
			step = _find_available(-1, "shop")
		if step.is_empty():
			return
		_auto_node(step)


func _auto_node(node: Dictionary) -> void:
	var enter: Dictionary = _mdl.call("RunEnterNode", _handle, int(node.get("id", -1)))
	_info = enter
	var kind := String((enter.get("enter", {}) as Dictionary).get("kind", ""))
	if kind == "battle":
		_mdl.call("RunBattleFinished", _handle, "win", int(_info.get("hp", 80)))
		_mdl.call("RunRewardClaimGold", _handle)
		_mdl.call("RunRewardSkip", _handle)
		_mdl.call("RunRewardLeave", _handle)
	elif kind == "shop":
		_mdl.call("RunShopLeave", _handle)
	elif kind == "campfire":
		_mdl.call("RunCampfireLeave", _handle)
	_refresh_all()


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
