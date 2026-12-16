extends SceneTree
## 职责：--simulate 的入口（纯 Model，无窗口）。
##
## 默认：**单轮单场死斗**（100 局）——
##   规划（ScriptedPlanner）→ ArmyPlan → 部署线自动布阵 → 直线对冲 →
##   6 步伤害结算 → 45 秒狂暴 → 60 秒按幸存 base_damage 扣基地 → 下一轮，直至一方基地归零。
##
## 用法：godot --headless --path . --script Tests/sim/run_simulate.gd -- \
##          [--games=100] [--seed=1] [--level=<id>] [--out=<path>]
## 数据：Content/data/{units,combat,planning,levels,map_shells,player_layouts,enemy_encounters,squad}.json
## 输出：人读表格 + 3 个定性复盘样本 + 一行机器可读 `SIM {json}`；有错退出码 1。

const JsonFile := preload("res://Engine/util/json_file.gd")

const COMBAT_JSON := "res://Content/data/combat.json"
const UNITS_JSON := "res://Content/data/units.json"
const PLANNING_JSON := "res://Content/data/planning.json"
const LEVELS_JSON := "res://Content/data/levels.json"
const SHELLS_JSON := "res://Content/data/map_shells.json"
const LAYOUTS_JSON := "res://Content/data/player_layouts.json"
const ENCOUNTERS_JSON := "res://Content/data/enemy_encounters.json"
const BATTLE_JSON := "res://Content/data/battle.json"
const STATUS_JSON := "res://Content/data/status_effects.json"
const ENEMIES_JSON := "res://Content/data/enemies.json"

## 有 assembly（底壳 + 布局卡 + 遭遇卡）的默认关卡
const DEFAULT_SQUAD_LEVEL := "level_asm_even_four__gnoll_press"

## BATON_12：第一层 5 场遭遇战（小样本冒烟时逐场跑，覆盖全部剧本/被动/塞牌）。
const TIER1_LEVELS := [
	"level_t1_01_gnoll_sentry",
	"level_t1_02_slime_trio",
	"level_t1_03_gnoll_plunderer",
	"level_t1_04_gnoll_chieftain",
	"level_t1_05_black_iron_lord",
]

var _level_id := ""
var _out_path := ""


func _initialize() -> void:
	call_deferred("_run")


func _run() -> void:
	for a0 in OS.get_cmdline_user_args():
		if a0.begins_with("--level="):
			_level_id = a0.substr(8)
		if a0.begins_with("--out="):
			_out_path = a0.substr(6)

	var games := 100
	var seed_base := 1
	for a in OS.get_cmdline_user_args():
		if a.begins_with("--games="):
			games = int(a.substr(8))
		if a.begins_with("--seed="):
			seed_base = int(a.substr(7))
	games = clampi(games, 1, 500)

	var bridge_sc := load("res://Game/adapters/bridge.gd")
	if bridge_sc == null:
		_fail("桥脚本加载失败")
		return
	var mdl: RefCounted = bridge_sc.call("get_bridge") as RefCounted
	if mdl == null:
		_fail("C# 内核没编译（ModelBridge 实例化失败）")
		return

	var units := JsonFile.read_dict(UNITS_JSON, {})
	var combat := JsonFile.read_dict(COMBAT_JSON, {})
	var planning := JsonFile.read_dict(PLANNING_JSON, {})
	var levels := JsonFile.read_dict(LEVELS_JSON, {})
	if units.is_empty() or combat.is_empty() or planning.is_empty() or levels.is_empty():
		_fail("Content/data 四张表读不全")
		return

	var shells := JsonFile.read_dict(SHELLS_JSON, {})
	var layouts := JsonFile.read_dict(LAYOUTS_JSON, {})
	var encounters := JsonFile.read_dict(ENCOUNTERS_JSON, {})
	var tuning := JsonFile.read_dict(BATTLE_JSON, {})
	var statuses := JsonFile.read_dict(STATUS_JSON, {})
	var enemies_doc := JsonFile.read_dict(ENEMIES_JSON, {})
	if tuning.is_empty():
		tuning = {}

	# BATON_12：小样本（≤20 局）且没指定关卡 → 5 场第一层遭遇战逐场冒烟。
	if _level_id.is_empty() and games <= 20:
		_run_tier1_sweep(mdl, units, combat, planning, levels, shells, layouts, encounters,
			tuning, statuses, enemies_doc, games, seed_base)
		return

	if _level_id.is_empty():
		_level_id = DEFAULT_SQUAD_LEVEL
	var res: Dictionary = mdl.call("BattleSimulate",
		units, combat, planning, levels, shells, layouts, encounters, tuning,
		_level_id, games, seed_base, statuses, enemies_doc)
	if not bool(res.get("ok", false)):
		var errs: Array = res.get("errors", [])
		print("  ✗ 小队推演错误：")
		for e in errs:
			print("    - " + str(e))
		_fail("；".join(errs) if not errs.is_empty() else "小队推演失败")
		return

	_print_squad_report(res, games, seed_base)
	var summary := _squad_summary(res, games, seed_base)
	print("SIM " + JSON.stringify(summary))
	_write_out(summary)
	# 小样本（<100 局）只做**工程冒烟**：崩溃/卡死/叠模必须为 0；
	# 胜率 / 轮数 / 单轮秒数这些配平区间在 20 局样本里方差过大，不作为硬门禁
	# （100 局正式读数见下方：工程冒烟硬门禁与配平观察分开表达）。
	if games < 100:
		var smoke_bad: Array[String] = []
		if not bool(res.get("ok", false)):
			smoke_bad.append("sim ok=false")
		if float(res.get("avg_stuck_events", 0.0)) > 0.0:
			smoke_bad.append("stuck=%.2f" % float(res.get("avg_stuck_events", 0.0)))
		if float(res.get("avg_overlap_pairs_after_max", 0.0)) > 0.0:
			smoke_bad.append("overlap_after=%.2f" % float(res.get("avg_overlap_pairs_after_max", 0.0)))
		if float(res.get("avg_overlap_pairs_max", 0.0)) > 0.0:
			smoke_bad.append("overlap=%.2f" % float(res.get("avg_overlap_pairs_max", 0.0)))
		if smoke_bad.is_empty():
			print("SMOKE PASS（%d 局：0 崩溃 / 0 卡死 / 0 叠模；配平区间只在 100 局正式读数判定）" % games)
			quit(0)
		else:
			print("SMOKE FAIL（%d 局）：%s" % [games, ", ".join(smoke_bad)])
			quit(1)
		return
	# 100 局正式读数：工程冒烟（硬门禁）与配平区间（只读观察）分开表达。
	# 工程硬门禁失败仍非零退出；胜率 / 轮数 / 单轮秒数超区间只报 BALANCE_WARN，不算工程失败。
	var engine_bad := _engineering_failures(res, games)
	if not engine_bad.is_empty():
		print("ENGINE_SMOKE FAIL（%d 局）：%s" % [games, ", ".join(engine_bad)])
		quit(1)
		return
	print("ENGINE_SMOKE PASS（%d 局完整执行：ok=true / 0 异常 / 0 卡死 / 0 残留重叠）" % games)
	var band_bad := _band_check(res)
	if band_bad.is_empty():
		print("BALANCE_OBSERVATION PASS")
		print("BAND PASS")
	else:
		print("BALANCE_WARN %d 项超界（仅配平观察，不决定工程冒烟退出码；调参范围见 Model/Battle/Phase3Checks.cs 的 BalanceBand）：" % band_bad.size())
		for reason in band_bad:
			print("  - " + String(reason))
		print("BAND OBSERVATION WARN")
	quit(0)


## BATON_12：第一层 5 场遭遇战逐场冒烟（纯工程：0 崩溃 / 0 卡死 / 0 叠模）。
## 每个关卡跑 games/5 局（向上取整），只读工程指标，不做胜率配平判定。
func _run_tier1_sweep(mdl: RefCounted, units: Dictionary, combat: Dictionary, planning: Dictionary,
		levels: Dictionary, shells: Dictionary, layouts: Dictionary, encounters: Dictionary,
		tuning: Dictionary, statuses: Dictionary, enemies_doc: Dictionary, games: int, seed_base: int) -> void:
	var per := int(ceil(float(games) / float(TIER1_LEVELS.size())))
	print("========== BATON_12 第一层遭遇战冒烟（%d 场 × %d 局 = %d 局）==========" % [
		TIER1_LEVELS.size(), per, per * TIER1_LEVELS.size()])
	print("%-34s %-6s %-6s %-7s %-8s %-8s %-8s %s" % [
		"level", "mode", "win%", "rounds", "stuck", "overlap", "after", "intents"])
	var bad: Array[String] = []
	var rows: Array = []
	var total := 0
	var total_rounds := 0.0
	var total_stuck := 0.0
	var total_overlap := 0.0
	var total_after := 0.0
	var total_bodies := 0
	for lid in TIER1_LEVELS:
		var res: Dictionary = mdl.call("BattleSimulate",
			units, combat, planning, levels, shells, layouts, encounters, tuning,
			String(lid), per, seed_base + total, statuses, enemies_doc)
		if not bool(res.get("ok", false)):
			bad.append("%s ok=false %s" % [lid, str(res.get("errors", []))])
			continue
		var stuck := float(res.get("avg_stuck_events", 0.0))
		var overlap := float(res.get("avg_overlap_pairs_max", 0.0))
		var after := float(res.get("avg_overlap_pairs_after_max", 0.0))
		if stuck > 0.0: bad.append("%s stuck=%.2f" % [lid, stuck])
		if overlap > 0.0: bad.append("%s overlap=%.2f" % [lid, overlap])
		if after > 0.0: bad.append("%s after=%.2f" % [lid, after])
		var intents: Dictionary = res.get("intent_counts", {})
		var ks: Array = intents.keys()
		ks.sort_custom(func(a, b): return int(intents[a]) > int(intents[b]))
		var parts: Array[String] = []
		for k in ks:
			parts.append("%s:%d" % [String(k), int(intents[k])])
		print("%-34s %-6s %-6.0f %-7.2f %-8.2f %-8.2f %-8.2f %s" % [
			String(lid).replace("level_t1_", ""), String(res.get("mode", "")),
			float(res.get("win_rate", 0.0)) * 100.0, float(res.get("avg_rounds", 0.0)),
			stuck, overlap, after, " ".join(parts)])
		total += per
		total_rounds += float(res.get("avg_rounds", 0.0))
		total_stuck += stuck
		total_overlap += overlap
		total_after += after
		total_bodies += int(res.get("enemy_bodies", 0))
		rows.append({
			"level": String(lid), "mode": String(res.get("mode", "")),
			"win_rate": float(res.get("win_rate", 0.0)),
			"avg_rounds": float(res.get("avg_rounds", 0.0)),
			"stuck": stuck, "overlap": overlap, "after": after,
			"intent_counts": intents,
		})
	var n := maxf(float(rows.size()), 1.0)
	print("------------------------------------------------------------------------------------------")
	print("均值：轮数 %.2f ｜ 卡住 %.2f ｜ 深叠 %.2f ｜ 分离后 %.2f ｜ 敌人本体合计 %d" % [
		total_rounds / n, total_stuck / n, total_overlap / n, total_after / n, total_bodies])
	var summary := {
		"ok": bad.is_empty(), "mode": "tier1_sweep", "games": total,
		"levels": rows, "errors": bad,
		"avg_rounds": total_rounds / n, "avg_stuck_events": total_stuck / n,
		"avg_overlap_pairs_max": total_overlap / n, "avg_overlap_pairs_after_max": total_after / n,
	}
	print("SIM " + JSON.stringify(summary))
	_write_out(summary)
	if bad.is_empty():
		print("SMOKE PASS（%d 场遭遇战 / %d 局：0 崩溃 / 0 卡死 / 0 叠模；配平只在 100 局正式读数判定）" % [
			rows.size(), total])
		quit(0)
	else:
		print("SMOKE FAIL：%s" % ", ".join(bad))
		quit(1)


## 100 局工程冒烟硬门禁：只判工程正确性（完整执行 / 异常 / 卡死 / 分离后残留重叠），
## 不把胜率、轮数、单轮秒数这些配平读数算成工程失败。
func _engineering_failures(res: Dictionary, games: int) -> Array[String]:
	var bad: Array[String] = []
	if not bool(res.get("ok", false)):
		bad.append("sim ok=false")
	var errs: Array = res.get("errors", [])
	if not errs.is_empty():
		bad.append("errors=%s" % "；".join(errs.slice(0, 3)))
	var done := int(res.get("games", 0))
	if done != games:
		bad.append("games=%d（请求 %d）" % [done, games])
	var rows: Array = res.get("rows", [])
	if rows.size() != games:
		bad.append("rows=%d（请求 %d）" % [rows.size(), games])
	var outcomes := int(res.get("wins", 0)) + int(res.get("losses", 0)) + int(res.get("draws", 0))
	if outcomes != games:
		bad.append("outcomes=%d（请求 %d）" % [outcomes, games])
	var stuck_games := 0
	var overlap_after_games := 0
	var overlap_after_ticks := 0.0
	for row in rows:
		var r: Dictionary = row
		if int(r.get("stuck_events", 0)) > 0:
			stuck_games += 1
		if int(r.get("overlap_pairs_after_max", 0)) > 0:
			overlap_after_games += 1
		overlap_after_ticks += float(r.get("overlap_after_ticks", 0))
	if stuck_games > 0:
		bad.append("stuck_games=%d" % stuck_games)
	if overlap_after_games > 0:
		bad.append("overlap_after_games=%d" % overlap_after_games)
	if overlap_after_ticks > 0.0:
		bad.append("overlap_after_ticks=%.1f" % overlap_after_ticks)
	return bad


## 配平观察的唯一读数口（与 C# BalanceBand 同一口径；这里只做区间比较，不改规则）。
## 返回超界原因列表（空 = 全部在区间内）；只用于 BALANCE_WARN/OBSERVATION，不决定工程退出码。
func _band_check(res: Dictionary) -> Array[String]:
	var total := float(res.get("total_rounds", 0))
	var sec_per_round := 0.0
	if float(res.get("avg_rounds", 0.0)) > 0.0:
		sec_per_round = float(res.get("avg_seconds", 0.0)) / float(res.get("avg_rounds", 1.0))
	# 单轮秒数区间按模式取（读数口径与 C# BalanceBand.RoundSecondsBand 一致；
	# 敌人本体模式单轮天然比旧基地口径短，见 BalanceBand 的注释）。
	var sec_lo := 18.0
	var sec_hi := 34.0
	var mode := String(res.get("mode", "base"))
	if mode == "enemies":
		sec_lo = 8.0
		sec_hi = 26.0
	var rows := [
		# 2026-12-11 BATON_E：狂暴段下线，狂暴率恒 0 —— 这一行**删除**（不再有可观测值）。
		# 60 秒到点、双方都还有活着的单位/塔 = 僵持平局（0 光点 / 0 本体血）。
		["胜率 45~55%", float(res.get("win_rate", 0.0)), 0.45, 0.55],
		# 2026-11-27 重标定：3 CP 经济把每轮基地伤害压到 3~6 点，20 点血要 5 轮上下才打完。
		["平均 3~6 轮", float(res.get("avg_rounds", 0.0)), 3.0, 6.0],
		# 18 人规模的接敌战 18~25 秒分胜负；上限 = 60 秒硬上限之前的自然收场。
		["单轮 %.0f~%.0f 秒" % [sec_lo, sec_hi], sec_per_round, sec_lo, sec_hi],
	]
	var reasons: Array[String] = []
	for r in rows:
		var name := String(r[0])
		var v := float(r[1])
		var lo := float(r[2])
		var hi := float(r[3])
		var ok := v >= lo and v <= hi
		print("  %s %s  实测 %.3f（区间 %.2f..%.2f，%d 轮）" % [
			"OK  " if ok else "FAIL", name, v, lo, hi, int(total)])
		if not ok:
			reasons.append("%s 实测 %.3f（区间 %.2f..%.2f）" % [name, v, lo, hi])
	return reasons


# ===========================================================================
# 小队报告
# ===========================================================================
func _print_squad_report(res: Dictionary, games: int, seed_base: int) -> void:
	print("========== 单兵推演 · %s ==========" % String(res.get("level", _level_id)))
	print("战场：%s ｜ %d 局 ｜ 种子 %d..%d ｜ 单轮单场 60s，基地血跨轮保留" % [
		String(res.get("arena_name", res.get("arena", ""))), int(res.get("games", games)),
		seed_base, seed_base + games - 1])
	print("说明：规划 → ArmyPlan → 部署线自动布阵 → 直线对冲；45s 狂暴；60s 按幸存 base_damage 结算。")
	print("------------------------------------------------------------------------------------------")
	print("%-4s %-6s %-5s %-13s %-10s %-9s %-8s %-7s %-6s %-6s %-4s %s" % [
		"idx", "seed", "res", "player_hp", "enemy_hp", "单兵", "dmg", "dps/人", "轮数", "基地伤", "卡住", "reason"])

	var rows: Array = res.get("rows", [])
	for row in rows:
		var r: Dictionary = row
		print("%-4d %-6d %-5s %-13s %-10s %-9s %-8d %-7.2f %-6d %-6d %-4d %s" % [
			int(r.get("index", 0)), int(r.get("seed", 0)), _outcome_en(String(r.get("outcome", ""))),
			"%d (%d%%)" % [int(r.get("player_hp", 0)), int(r.get("player_hp_pct", 0))],
			str(int(r.get("enemy_hp", 0))),
			"%d/%d 亡%d" % [int(r.get("player_units", 0)), int(r.get("enemy_units", 0)),
				int(r.get("player_units_lost", 0))],
			int(r.get("player_damage", 0)),
			float(r.get("dps_unit", 0.0)),
			int(r.get("rounds", 0)), int(r.get("base_damage_dealt", 0)),
			int(r.get("stuck_events", 0)),
			String(r.get("top_reason", "")),
		])

	print("------------------------------------------------------------------------------------------")
	print("汇总：胜 %d ｜ 负 %d ｜ 平 %d ｜ 胜率 %.1f%% ｜ 平均 %.1fs" % [
		int(res.get("wins", 0)), int(res.get("losses", 0)), int(res.get("draws", 0)),
		float(res.get("win_rate", 0.0)) * 100.0, float(res.get("avg_seconds", 0.0))])
	print("均值：我方基地剩 %.0f%% ｜ 敌基地剩 %.0f ｜ 出兵 %.1f vs %.1f 名 ｜ 我方阵亡 %.1f 名" % [
		float(res.get("avg_player_hp_pct", 0.0)), float(res.get("avg_enemy_hp", 0.0)),
		float(res.get("avg_player_units", 0.0)), float(res.get("avg_enemy_units", 0.0)),
		float(res.get("avg_player_units_lost", 0.0))])
	print("单轮死斗：平均 %.2f 轮 ｜ 单轮扣血 %.1f ｜ 每局打出基地伤 %.1f" % [
		float(res.get("avg_rounds", 0.0)), float(res.get("avg_round_base_damage", 0.0)),
		float(res.get("avg_player_base_damage_dealt", 0.0))])
	print("狂暴 / 差值：狂暴轮 %d/%d（%.1f%%）｜ 60s 差值结算 %d/%d（%.1f%%）" % [
		int(res.get("berserk_rounds", 0)), int(res.get("total_rounds", 0)),
		float(res.get("berserk_round_rate", 0.0)) * 100.0,
		int(res.get("tie_diff_rounds", 0)), int(res.get("total_rounds", 0)),
		float(res.get("tie_diff_round_rate", 0.0)) * 100.0])
	print("节奏：单轮中位数 %.1fs ｜ 25~40s 占比 %.0f%%" % [
		float(res.get("round_seconds_p50", 0.0)),
		float(res.get("round_seconds_in_band_rate", 0.0)) * 100.0])
	if String(res.get("mode", "")) == "enemies":
		var intents: Dictionary = res.get("intent_counts", {})
		var ks: Array = intents.keys()
		ks.sort_custom(func(a, b): return int(intents[a]) > int(intents[b]))
		var parts2: Array[String] = []
		for k in ks:
			parts2.append("%s %d" % [String(k), int(intents[k])])
		print("防御塔：每局立起 %.1f 座（玩家每局 %.1f 座）｜ 有塔轮次 %.1f%% ｜ 每局被打掉 %.1f 座" % [
			float(res.get("avg_towers_per_game", 0.0)),
			float(res.get("player_towers", 0)) / maxf(float(games), 1.0),
			float(res.get("tower_round_rate", 0.0)) * 100.0, float(res.get("avg_towers_killed", 0.0))])
		print("拆塔（自动索敌的硬指标）：每局 %.2f 座 —— 必须 > 0.0，否则说明部队又在路点发呆了" % [
			float(res.get("avg_towers_killed", 0.0))])
		print("敌人本体：整场 %d 名 ｜ 每局平均击杀 %.1f 名 ｜ 分伤轮 %.1f ｜ 每局分伤 %.1f 点（单轮池中位 %d）" % [
			int(res.get("enemy_bodies", 0)), float(res.get("avg_enemy_bodies_killed", 0.0)),
			float(res.get("avg_allocation_rounds", 0.0)), float(res.get("avg_allocated", 0.0)),
			int(res.get("pool_p50", 0))])
		print("意图分布：%s ｜ 被格挡吃掉 %.1f 点/局" % [
			" / ".join(parts2), float(res.get("avg_block_absorbed", 0.0))])
	print("输出：我方总伤害 %.0f ｜ 战斗 DPS %.1f ｜ 人均 DPS %.2f" % [
		float(res.get("avg_player_damage", 0.0)), float(res.get("avg_player_dps", 0.0)),
		float(res.get("avg_player_dps_per_unit", 0.0))])
	print("并发单位：单侧最大同时在场 我方 %d / 敌方 %d" % [
		int(res.get("max_concurrent_player", 0)), int(res.get("max_concurrent_enemy", 0))])
	print("第 1~2 轮死手牌：抽到 %d 张 / 一格都打不出去 %d 张（%.1f%%）" % [
		int(res.get("early_cards_seen", 0)), int(res.get("early_bricks", 0)),
		float(res.get("early_brick_rate", 0.0)) * 100.0])
	print("建造牌卡手：抽到 %d 张 / 打不出 %d 张（%.1f%%）" % [
		int(res.get("build_cards_drawn", 0)), int(res.get("build_cards_stuck", 0)),
		float(res.get("build_card_stuck_rate", 0.0)) * 100.0])
	print("2 合 1 升星：累计 %d 次 ｜ 见过最高建筑星级 ★%d" % [
		int(res.get("merge_upgrades", 0)), int(res.get("max_building_star", 0))])
	print("寻路：平均路径 %.0f 游戏数值（直线比 %.2f）｜ 卡住脱困 %.1f 次/局" % [
		float(res.get("avg_path_length", 0.0)), float(res.get("avg_path_ratio", 0.0)),
		float(res.get("avg_stuck_events", 0.0))])
	print("运动学：深叠峰值 %.1f 对 / %.3f m（分离后 %.1f 对 / %.3f m，残留 %.1f tick）｜ 空挥 %.1f 人·秒 ｜ 朝向翻转 %.2f/s" % [
		float(res.get("avg_overlap_pairs_max", 0.0)), float(res.get("avg_overlap_depth_max_m", 0.0)),
		float(res.get("avg_overlap_pairs_after_max", 0.0)), float(res.get("avg_overlap_depth_after_max_m", 0.0)),
		float(res.get("avg_overlap_after_ticks", 0.0)),
		float(res.get("avg_unfired_engaged_seconds", 0.0)),
		float(res.get("avg_heading_flips_per_sec", 0.0))])

	print("------------------------------------------------------------------------------------------")
	print("DPS 明细（我方）：")
	print("%-24s %-7s %-10s %-10s %s" % ["兵种", "人数", "总伤害", "DPS/人", "击杀/阵亡"])
	for row in res.get("player_dps_rows", []):
		var d: Dictionary = row
		print("%-24s %-7d %-10.0f %-10.2f %d/%d" % [
			String(d.get("unit_id", "")), int(d.get("units", 0)),
			float(d.get("damage", 0.0)), float(d.get("dps_unit", 0.0)),
			int(d.get("kills", 0)), int(d.get("losses", 0))])

	var counts: Dictionary = res.get("review_counts", {})
	var keys: Array = counts.keys()
	keys.sort_custom(func(a, b): return int(counts[a]) > int(counts[b]))
	var parts: Array[String] = []
	for k in keys:
		parts.append("%s %d" % [String(k), int(counts[k])])
	print("定性复盘分布：" + " ｜ ".join(parts))

	var samples: Array = res.get("samples", [])
	if not samples.is_empty():
		print("------------------------------------------------------------------------------------------")
		print("定性复盘样本：")
		for s in samples:
			var d: Dictionary = s
			print("  seed=%d ｜ %s ｜ 我方 %d / 敌方 %d ｜ 轮数 %d ｜ 基地伤 %.0f" % [
				int(d.get("seed", 0)), String(d.get("outcome_text", "")),
				int(d.get("player_hp", 0)), int(d.get("enemy_hp", 0)),
				int(d.get("rounds", 0)), float(d.get("base_damage_dealt", 0.0))])
			for line in d.get("reviews", []):
				print("    - " + String(line))


func _squad_summary(res: Dictionary, games: int, seed_base: int) -> Dictionary:
	var samples_brief: Array = []
	for s in res.get("samples", []):
		var d: Dictionary = s
		samples_brief.append({
			"seed": int(d.get("seed", 0)),
			"outcome": String(d.get("outcome", "")),
			"outcome_text": String(d.get("outcome_text", "")),
			"player_hp": int(d.get("player_hp", 0)),
			"enemy_hp": int(d.get("enemy_hp", 0)),
			"player_damage": float(d.get("player_damage", 0.0)),
			"reviews": d.get("reviews", []),
			"review_codes": d.get("review_codes", []),
		})
	return {
		"ok": true,
		"mode": "squad",
		"level": String(res.get("level", _level_id)),
		"arena": String(res.get("arena", "")),
		"arena_name": String(res.get("arena_name", "")),
		"games": int(res.get("games", games)),
		"seed_base": int(res.get("seed_base", seed_base)),
		"wins": int(res.get("wins", 0)),
		"losses": int(res.get("losses", 0)),
		"draws": int(res.get("draws", 0)),
		"win_rate": float(res.get("win_rate", 0.0)),
		"avg_seconds": float(res.get("avg_seconds", 0.0)),
		"avg_player_hp_pct": float(res.get("avg_player_hp_pct", 0.0)),
		"avg_enemy_hp": float(res.get("avg_enemy_hp", 0.0)),
		"avg_player_units": float(res.get("avg_player_units", 0.0)),
		"avg_enemy_units": float(res.get("avg_enemy_units", 0.0)),
		"avg_player_units_lost": float(res.get("avg_player_units_lost", 0.0)),
		"avg_player_damage": float(res.get("avg_player_damage", 0.0)),
		"avg_player_dps": float(res.get("avg_player_dps", 0.0)),
		"avg_player_dps_per_unit": float(res.get("avg_player_dps_per_unit", 0.0)),
		"avg_path_length": float(res.get("avg_path_length", 0.0)),
		"avg_path_ratio": float(res.get("avg_path_ratio", 0.0)),
		"avg_stuck_events": float(res.get("avg_stuck_events", 0.0)),
		"avg_overlap_pairs_max": float(res.get("avg_overlap_pairs_max", 0.0)),
		"avg_overlap_depth_max_m": float(res.get("avg_overlap_depth_max_m", 0.0)),
		"avg_overlap_pairs_after_max": float(res.get("avg_overlap_pairs_after_max", 0.0)),
		"avg_overlap_depth_after_max_m": float(res.get("avg_overlap_depth_after_max_m", 0.0)),
		"avg_overlap_after_ticks": float(res.get("avg_overlap_after_ticks", 0.0)),
		"avg_unfired_engaged_seconds": float(res.get("avg_unfired_engaged_seconds", 0.0)),
		"avg_heading_flips_per_sec": float(res.get("avg_heading_flips_per_sec", 0.0)),
		"avg_rounds": float(res.get("avg_rounds", 0.0)),
		"total_rounds": int(res.get("total_rounds", 0)),
		"avg_round_base_damage": float(res.get("avg_round_base_damage", 0.0)),
		"avg_player_base_damage_dealt": float(res.get("avg_player_base_damage_dealt", 0.0)),
		"build_cards_drawn": int(res.get("build_cards_drawn", 0)),
		"build_cards_stuck": int(res.get("build_cards_stuck", 0)),
		"build_card_stuck_rate": float(res.get("build_card_stuck_rate", 0.0)),
		"max_concurrent_player": int(res.get("max_concurrent_player", 0)),
		"max_concurrent_enemy": int(res.get("max_concurrent_enemy", 0)),
		"early_cards_seen": int(res.get("early_cards_seen", 0)),
		"early_bricks": int(res.get("early_bricks", 0)),
		"early_brick_rate": float(res.get("early_brick_rate", 0.0)),
		"merge_upgrades": int(res.get("merge_upgrades", 0)),
		"max_building_star": int(res.get("max_building_star", 0)),
		"berserk_rounds": int(res.get("berserk_rounds", 0)),
		"berserk_round_rate": float(res.get("berserk_round_rate", 0.0)),
		"round_seconds_p50": float(res.get("round_seconds_p50", 0.0)),
		"round_seconds_in_band_rate": float(res.get("round_seconds_in_band_rate", 0.0)),
		"round_seconds_all": res.get("round_seconds_all", []),
		"tie_diff_rounds": int(res.get("tie_diff_rounds", 0)),
		"tie_diff_round_rate": float(res.get("tie_diff_round_rate", 0.0)),
		"campaign_mode": String(res.get("mode", "base")),
		"towers_spawned": int(res.get("towers_spawned", 0)),
		"tower_rounds": int(res.get("tower_rounds", 0)),
		"tower_round_rate": float(res.get("tower_round_rate", 0.0)),
		"towers_killed": int(res.get("towers_killed", 0)),
		"player_towers": int(res.get("player_towers", 0)),
		"avg_towers_per_game": float(res.get("avg_towers_per_game", 0.0)),
		"avg_towers_killed": float(res.get("avg_towers_killed", 0.0)),
		"enemy_bodies": int(res.get("enemy_bodies", 0)),
		"avg_enemy_bodies_killed": float(res.get("avg_enemy_bodies_killed", 0.0)),
		"avg_allocation_rounds": float(res.get("avg_allocation_rounds", 0.0)),
		"avg_allocated": float(res.get("avg_allocated", 0.0)),
		"avg_block_absorbed": float(res.get("avg_block_absorbed", 0.0)),
		"pool_p50": int(res.get("pool_p50", 0)),
		"intent_counts": res.get("intent_counts", {}),
		"player_dps_rows": res.get("player_dps_rows", []),
		"review_counts": res.get("review_counts", {}),
		"samples": samples_brief,
	}


## 编辑器靠这个文件拿胜率：与 stdout 的 SIM 行同一份 summary。
func _write_out(summary: Dictionary) -> void:
	if _out_path.is_empty():
		return
	var abs_path := _out_path
	if abs_path.begins_with("res://") or abs_path.begins_with("user://"):
		abs_path = ProjectSettings.globalize_path(abs_path)
	var dir := abs_path.get_base_dir()
	if not dir.is_empty() and not DirAccess.dir_exists_absolute(dir):
		DirAccess.make_dir_recursive_absolute(dir)
	var f := FileAccess.open(abs_path, FileAccess.WRITE)
	if f == null:
		print("SIM WARN cannot write " + abs_path)
		return
	f.store_string(JSON.stringify(summary) + "\n")
	f.close()


func _outcome_en(s: String) -> String:
	if s == "win":
		return "WIN"
	if s == "lose":
		return "LOSE"
	if s == "draw":
		return "DRAW"
	return s


func _fail(msg: String) -> void:
	print("SIM FAIL " + msg)
	_write_out({"ok": false, "error": msg, "level": _level_id})
	quit(1)
