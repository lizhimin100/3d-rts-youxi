extends SceneTree
## BATON_07A · 有限理性诊断运行入口（仅经 ModelBridge → 纯 C# Model；不写正式数据）
## 用法：Tools/run-game.ps1 --playtest --profile=<name|all> --encounters=W01,W02,S02,E03 --games=20 --seed=20261228
## 产物：.artifacts/09a/{raw,summary,human}_<tag>.json/.md（BATON_09A 验证归档；仍为隔离内存诊断，不写正式数据）

const JsonFile := preload("res://Engine/util/json_file.gd")
const DATA_DIR := "res://Content/data/"
const OUT_DIR := "res://.artifacts/09a/"

const FILES := [
	"units.json", "combat.json", "planning.json", "levels.json", "map_shells.json",
	"player_layouts.json", "enemy_encounters.json", "battle.json", "status_effects.json", "enemies.json",
]

var _profile := "all"
var _encounters := "W01"
var _games := 20
var _seed := 20261228


func _initialize() -> void:
	call_deferred("_run")


func _run() -> void:
	for a in OS.get_cmdline_user_args():
		if a.begins_with("--profile="):
			_profile = a.substr(10)
		elif a.begins_with("--encounters="):
			_encounters = a.substr(13)
		elif a.begins_with("--games="):
			_games = int(a.substr(8))
		elif a.begins_with("--seed="):
			_seed = int(a.substr(7))

	if _games < 1 or _games > 500:
		_fail("games 必须在 1..500")
		return
	_encounters = _encounters.replace(" ", ",").replace("|", ",")
	var bridge_sc := load("res://Game/adapters/bridge.gd")
	if bridge_sc == null:
		_fail("桥脚本加载失败")
		return
	var mdl: RefCounted = bridge_sc.call("get_bridge") as RefCounted
	if mdl == null:
		_fail("C# 内核没编译（ModelBridge 实例化失败）")
		return

	var docs := {}
	for f: String in FILES:
		docs[f] = JsonFile.read_dict(DATA_DIR + f, {})
		if (docs[f] as Dictionary).is_empty():
			_fail("读取失败：" + f)
			return
	var texts := _read_ui_texts()
	if texts.is_empty():
		_fail("读取失败：Content/i18n/ui.csv")
		return

	var rev := _data_revision()
	var engine_ver := str(Engine.get_version_info().get("string", "unknown"))
	var code_rev := "engine=" + engine_ver + ";project=" + str(ProjectSettings.get_setting("application/config/version", ""))
	var official := "Tools/run-game.ps1 --playtest --profile=%s --encounters=%s --games=%d --seed=%d" % [
		_profile, _encounters, _games, _seed]

	var report: Dictionary = mdl.call("PlaytestRun",
		docs["units.json"], docs["combat.json"], docs["planning.json"], docs["levels.json"],
		docs["map_shells.json"], docs["player_layouts.json"], docs["enemy_encounters.json"],
		docs["battle.json"], docs["status_effects.json"], docs["enemies.json"], texts,
		_profile, _encounters, _games, _seed, official, code_rev, rev, {})
	if not bool(report.get("ok", false)):
		var errs: Array = report.get("errors", [])
		_fail("PlaytestRun 失败：" + "；".join(errs))
		return

	# JSON 往返校验（机器可读产物必须真的是合法 JSON）
	var raw_json := JSON.stringify(report)
	var parsed = JSON.parse_string(raw_json)
	if parsed == null:
		_fail("报告 JSON 序列化/解析失败")
		return

	var out_abs := ProjectSettings.globalize_path(OUT_DIR)
	DirAccess.make_dir_recursive_absolute(out_abs)
	var tag := _tag(_profile, _encounters, _games, _seed)
	var raw_path := OUT_DIR + "raw_" + tag + ".json"
	var sum_path := OUT_DIR + "summary_" + tag + ".json"
	var human_path := OUT_DIR + "human_" + tag + ".md"
	var summary_payload := _summary_payload(report)
	_write_text(raw_path, raw_json)
	_write_text(sum_path, JSON.stringify(summary_payload))
	_write_text(human_path, _human_trace(report))
	print("PLAYTEST PASS profile=%s encounters=%s games=%d seed=%d" % [_profile, _encounters, _games, _seed])
	print("PLAYTEST OUT raw=" + raw_path)
	print("PLAYTEST OUT summary=" + sum_path)
	print("PLAYTEST OUT human=" + human_path)
	_print_compact(report)
	quit(0)


func _read_ui_texts() -> Dictionary:
	var out := {}
	var f := FileAccess.open("res://Content/i18n/ui.csv", FileAccess.READ)
	if f == null:
		return out
	var header := f.get_csv_line()
	var zh := header.find("zh")
	if zh < 0:
		f.close()
		return out
	while not f.eof_reached():
		var row := f.get_csv_line()
		if row.size() > zh and not row[0].is_empty():
			out[row[0]] = row[zh]
	f.close()
	return out


func _data_revision() -> String:
	var parts: Array[String] = []
	for f: String in FILES:
		var path := DATA_DIR + f
		var txt := FileAccess.get_file_as_string(path)
		parts.append(f + ":" + txt.sha256_text())
	return "sha256:" + "|".join(parts).sha256_text()


func _tag(profile: String, encounters: String, games: int, seed: int) -> String:
	var p := profile.replace(",", "_").replace(" ", "_")
	var e := encounters.replace(",", "_").replace(" ", "_").replace("|", "_")
	return "%s_%s_g%d_s%d" % [p, e, games, seed]


func _write_text(res_path: String, text: String) -> void:
	var abs_path := ProjectSettings.globalize_path(res_path)
	var f := FileAccess.open(abs_path, FileAccess.WRITE)
	if f == null:
		push_warning("写不了：" + abs_path)
		return
	f.store_string(text)
	f.close()


func _summary_payload(report: Dictionary) -> Dictionary:
	var out := {
		"schema_version": report.get("schema_version", ""),
		"ok": report.get("ok", false),
		"meta": report.get("meta", {}),
		"comparison": report.get("comparison", {}),
		"profiles": {},
	}
	var profiles: Dictionary = report.get("profiles", {})
	for pname in profiles.keys():
		var pr: Dictionary = profiles[pname]
		var compact_games: Array = []
		for g in pr.get("games", []):
			var gd: Dictionary = g
			var row := {}
			for k in ["index", "encounter", "level_id", "profile", "mode", "seed", "assembly_source",
					"assembly_fallback", "outcome", "error", "rounds", "player_core_damage_total",
					"player_base_hp_end", "enemy_hp_end", "enemy_core_damage_dealt",
					"final_player_survivors", "final_live_pop", "player_units_lost_total",
					"enemy_units_lost_total", "rejected_commands", "reward_pending",
					"failure_categories", "primary_failure", "mechanics_observed"]:
				row[k] = gd.get(k, null)
			compact_games.append(row)
		out["profiles"][pname] = {
			"spec": pr.get("spec", {}),
			"summary": pr.get("summary", {}),
			"games": compact_games,
		}
	return out


func _human_trace(report: Dictionary) -> String:
	var lines: Array[String] = []
	var meta: Dictionary = report.get("meta", {})
	lines.append("# BATON_07A 有限理性诊断 · 人读追踪")
	lines.append("")
	lines.append("> 所有档案均为 behavioral diagnostic profile；不是真人，也不产出 fun/human 分数或自动平衡裁决。")
	lines.append("")
	lines.append("- 官方命令：`%s`" % str(meta.get("official_command", "")))
	lines.append("- 档案：`%s` · 遭遇：`%s` · 局数：`%s` · 种子：`%s`" % [
		str(meta.get("profile_selection", "")), str(meta.get("encounters", [])),
		str(meta.get("games", 0)), str(meta.get("seed", 0))])
	lines.append("- 数据指纹：`%s`" % str(meta.get("data_revision", "")))
	lines.append("")
	var profiles: Dictionary = report.get("profiles", {})
	var names: Array = profiles.keys()
	names.sort()
	for pname in names:
		var pr: Dictionary = profiles[pname]
		var spec: Dictionary = pr.get("spec", {})
		var summary: Dictionary = pr.get("summary", {})
		var outcome: Dictionary = summary.get("outcome", {})
		var action: Dictionary = summary.get("action_behavior", {})
		var failure: Dictionary = summary.get("failure_attribution", {})
		lines.append("## 档案 `%s` · %s" % [pname, str(spec.get("display_name", ""))])
		lines.append("")
		lines.append("- 行为标签：%s（不是真人）；深度=%s 候选上限=%s 使用隐藏数据=%s" % [
			str(spec.get("behavioral_label", "")), str(spec.get("search_depth", 0)),
			str(spec.get("candidate_limit", 0)), str(spec.get("uses_hidden_data", false))])
		lines.append("- 结果：胜 %s / 负 %s / 平 %s（胜率 %s）；平均承伤 %s；平均剩余人口 %s；平均轮数 %s" % [
			str(outcome.get("wins", 0)), str(outcome.get("losses", 0)), str(outcome.get("draws", 0)),
			str(outcome.get("win_rate", 0)), str(outcome.get("player_core_damage_total_avg", 0)),
			str(outcome.get("remaining_player_population_avg", 0)), str(outcome.get("rounds_avg", 0))])
		lines.append("- 未用 CP 总计 %s；重复动作序列比例 %s；支援 %s 次 / 合并 %s 次；拒绝命令 %s 次" % [
			str(action.get("unused_cp_total", 0)), str(action.get("repeated_sequence_ratio", 0)),
			str(action.get("support_uses", 0)), str(action.get("merge_uses", 0)), str(action.get("rejected_commands", 0))])
		lines.append("- 失败归因主类：" + JSON.stringify(failure.get("primary_counts", {})))
		lines.append("")
		var games: Array = pr.get("games", [])
		for g in games:
			var gd: Dictionary = g
			lines.append("### %s · 第 %s 局 · 种子 %s" % [str(gd.get("encounter", "")), str(gd.get("index", 0)), str(gd.get("seed", 0))])
			lines.append("- 结果：`%s`；轮数 %s；承伤 %s；敌方核心掉血 %s；失败归因 `%s` %s" % [
				str(gd.get("outcome", "")), str(gd.get("rounds", 0)), str(gd.get("player_core_damage_total", 0)),
				str(gd.get("enemy_core_damage_dealt", 0)), str(gd.get("primary_failure", "")),
				str(gd.get("failure_categories", []))])
			for tr in gd.get("trace", []):
				var td: Dictionary = tr
				lines.append("  - #%s 第%s轮 `%s`：%s%s（%s：%s）" % [
					str(td.get("seq", 0)), str(td.get("round", 0)), str(td.get("command_key", "")),
					"接受" if bool(td.get("accepted", false)) else "拒绝(" + str(td.get("reject_reason", "")) + ")",
					(" · " + str(td.get("command_label", ""))), str(td.get("reason_code", "")), str(td.get("reason_text", ""))])
			lines.append("")
	return "\n".join(lines)


func _print_compact(report: Dictionary) -> void:
	var profiles: Dictionary = report.get("profiles", {})
	for pname in profiles.keys():
		var pr: Dictionary = profiles[pname]
		var summary: Dictionary = pr.get("summary", {})
		var outcome: Dictionary = summary.get("outcome", {})
		var action: Dictionary = summary.get("action_behavior", {})
		var failure: Dictionary = summary.get("failure_attribution", {})
		var exp: Dictionary = summary.get("mechanic_exposure", {})
		print("PROFILE %-22s win=%s/%s dmg=%s pop=%s rounds=%s unused_cp=%s repeat=%s" % [
			pname, str(outcome.get("wins", 0)), str(outcome.get("games", 0)),
			str(outcome.get("player_core_damage_total_avg", 0)), str(outcome.get("remaining_player_population_avg", 0)),
			str(outcome.get("rounds_avg", 0)), str(action.get("unused_cp_per_round_avg", 0)),
			str(action.get("repeated_sequence_ratio", 0))])
		var mech_bits: Array[String] = []
		for mk in ["farm_support", "blacksmith_support", "lumbermill_fortification", "merge", "alert",
				"drummer_ordering", "slime_split", "reckless_cp_penalty", "summon", "bloodlust"]:
			var m: Dictionary = exp.get(mk, {})
			if int(m.get("games_observed", 0)) > 0:
				mech_bits.append("%s=%s" % [mk, str(m.get("games_observed", 0))])
		print("  mechanics: " + (" ".join(mech_bits) if not mech_bits.is_empty() else "(none)"))
		print("  failure_primary: " + JSON.stringify(failure.get("primary_counts", {})))
	var cmp: Dictionary = report.get("comparison", {})
	if cmp.has("all_profiles_converged"):
		print("COMPARISON all_profiles_converged=%s rate=%s" % [
			str(cmp.get("all_profiles_converged", false)), str(cmp.get("all_profiles_converged_rate", 0))])


func _fail(msg: String) -> void:
	printerr("PLAYTEST FAIL: " + msg)
	quit(1)
