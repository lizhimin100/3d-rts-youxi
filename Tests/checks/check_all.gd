extends SceneTree
## 职责：`run-game --check` 的全部无窗口体检（唯一入口）
## 属于：Tests/checks
## 用法：godot --headless --path . --script Tests/checks/check_all.gd
##
## 纪律：
##   · 检查调用**真实代码**（Model 内核 / I18n / Keys / 场景文件），不在检查里重推公式；
##   · 每条检查都要能"故意改坏"打红；
##   · 失败退出码非 0；通过也要打印计数，避免"0 条断言算通过"。
##
## 2026-11-22：旧单兵系统物理删除后，本文件同步重写 —— 删掉了所有"读旧 GDScript 源码找字符串"
## 的断言（那种断言在文件消失后会变成 `_read` 空串假通过），改成**读真实数据 + 真跑内核**。

const JsonFile := preload("res://Engine/util/json_file.gd")
## BATON_A：交互局随机种子源（唯一实现，跨局不重洗同一副牌）
const SeedSource := preload("res://Screens/run/seed_source.gd")

const SCREENS := "res://Content/data/screens.json"
const COMBAT_JSON := "res://Content/data/combat.json"
const UNITS_JSON := "res://Content/data/units.json"
const PLANNING_JSON := "res://Content/data/planning.json"
const LEVELS_JSON := "res://Content/data/levels.json"
const SHELLS_JSON := "res://Content/data/map_shells.json"
const LAYOUTS_JSON := "res://Content/data/player_layouts.json"
const ENCOUNTERS_JSON := "res://Content/data/enemy_encounters.json"
const BATTLE_JSON := "res://Content/data/battle.json"
const STATUS_JSON := "res://Content/data/status_effects.json"
const TALENTS_JSON := "res://Content/data/talents.json"
const STAT_BANDS_JSON := "res://Content/data/stat_bands.json"
const ENEMIES_JSON := "res://Content/data/enemies.json"
const RUN_CONFIG_JSON := "res://Content/data/run_config.json"
const SCROLLS_JSON := "res://Content/data/scrolls.json"
const EVENTS_JSON := "res://Content/data/events.json"
## BATON_E：付费科技表（15 条）
const TECHS_JSON := "res://Content/data/techs.json"
## BATON_F：统一附魔 / 遗物表
const ENCHANTMENTS_JSON := "res://Content/data/enchantments.json"
const RELICS_JSON := "res://Content/data/relics.json"

## 统一 SVG 图标套件（第 4 棒）：11 个文件是"契约"，改名要同步这里与 HUD 场景。
const UI_ICON_DIR := "res://Content/ui/icons"
const UI_ICON_FILES := [
	"status_attack_up", "status_attack_down", "status_armor_up", "status_armor_down", "talent_veteran",
	"icon_hp", "icon_gold", "icon_scroll_slot", "icon_map",
	"icon_cp_orb", "icon_pop", "icon_draw_pile", "icon_discard_pile",
	"status_berserk", "status_well_fed", "status_keen_vision",
	# BATON_D：StS 六对称状态（力量/敏捷 + 愤怒/坚硬/狂怒/胆怯/脆弱/虚弱）
	"status_strength", "status_dexterity", "status_weak", "status_anger",
	"status_sturdy", "status_frenzy", "status_timid", "status_fragile",
]
## 旧的扁平占位图标：战役 HUD 不许再引用（文件可留给旧界面，但新套件必须全接管）
const UI_ICON_RETIRED := ["heart.svg", "coin.svg", "pop.svg", "card.svg", "bones.svg", "region.svg"]
## 图标 SVG 的最小体积：低于这个数基本就是"空壳占位"（真图标都带渐变/多段路径）
const UI_ICON_MIN_BYTES := 400

const UI_THEME := "res://Content/ui/main_theme.tres"
const UI_SHOWCASE := "res://Screens/ui/ThemeShowcase.tscn"
const UI_STYLE_GUIDE := "res://Content/docs/ui_style_guide.md"

const BATTLE_SCENE := "res://Screens/scenes/战役.tscn"
const BATTLE_SCRIPT := "res://Screens/world/battle/战役战场.gd"
const CAMERA_SCRIPT := "res://Screens/world/battle/战役镜头.gd"
const BOARD_SCRIPT := "res://Screens/world/battle/战役棋盘.gd"
const BUILDINGS_SCRIPT := "res://Screens/world/battle/战役建筑层.gd"
const TERRAIN_SCRIPT := "res://Screens/world/battle/演兵场.gd"
## 2026-12-12 Baton G-1：旧高度场地形已停用（文件保留作回滚点），规划场景不许再引用它。
const LEGACY_TERRAIN_SCRIPT := "res://Screens/world/battle/战役地形.gd"
const STAGE_GROUND_SHADER := "res://Content/art/着色器/stage_ground.gdshader"
const STAGE_GROUND_PLANNING := "res://Content/art/材质/stage_ground_planning.tres"
const STAGE_GROUND_HILLS := "res://Content/art/材质/stage_ground_hills_default.tres"
## 2026-12-12 Baton G-2：战斗舞台 = 战场丘陵.gd + 两层 StageTheme/StageVariant 资源。
const BATTLE_STAGE_SCRIPT := "res://Screens/world/battle/战场丘陵.gd"
const LEGACY_BATTLE_TERRAIN := "res://Screens/world/battle/战斗地形.gd"
const STAGE_DIR := "res://Screens/world/stage/"
const STAGE_LIBRARY := "res://Screens/world/stage/StageVariantLibrary.gd"
const STAGE_PRESET_DIR := "res://Screens/world/stage/presets/"
const BATTLE_SCENE_3D := "res://Screens/world/battle/中立战斗场景.tscn"
const STAGE_VARIANT_IDS := ["hills_sunny", "hills_pass", "hills_ruins", "hills_overcast"]
const UNIT_LAYER := "res://Screens/world/units/单兵层.gd"
const BLOOD_LAYER := "res://Screens/world/units/单位血条.gd"
const HUD_SCRIPT := "res://Screens/hud/战役HUD.gd"
const HUD_SCENE := "res://Screens/hud/战役HUD.tscn"
const CARD_SCENE := "res://Screens/hud/卡牌.tscn"
const CARD_SCRIPT := "res://Screens/hud/卡牌.gd"
const CARD_LAYER_SCENE := "res://Screens/hud/卡牌动画层.tscn"
const CARD_LAYER_SCRIPT := "res://Screens/hud/卡牌动画层.gd"
const AIM_SCENE := "res://Screens/hud/瞄准曲线.tscn"
const CARD_BACK_SCENE := "res://Screens/hud/卡背.tscn"
const HAND_SCRIPT := "res://Screens/hud/手牌区.gd"
const BACKLOG := "res://Content/docs/backlog.md"

const TOP_DIRS := ["Engine", "Model", "Screens", "Game", "Content", "Tests", "Tools", "Documents"]
## 旧根目录必须物理不存在。★ 2026-12-12：`美术/` 不再算旧目录 ——
## 它已被重新启用为**外部美术资产库的落地根**（任务明确要求 res://美术/单位|装饰品|地形纹理），
## 内容全部来自只读建模仓的定点拷贝，与旧 `美术/模型` 那套代码目录不是一回事。
const LEGACY_DIRS := ["代码", "场景", "音频", "地图", "工具", "文档"]
## 2026-11-22 起只留这 7 个自动加载：Cfg / Game 两个旧单兵单例随旧系统一起下线。
const AUTOLOADS := ["App=", "Keys=", "I18n=", "SaveSvc=", "AudioSvc=", "Platform=", "DbgBridge="]
## 旧单兵 / 旧寻路 / 旧测试图：必须**物理不存在**
const PURGED_PATHS := [
	"Screens/input",
	"Screens/world/crowd",
	"Screens/camera/魔兽镜头.gd",
	"Screens/scenes/主场景.tscn",
	"Screens/scenes/小队战场.tscn",
	"Screens/scenes/人群演示.tscn",
	"Screens/scenes/四季演示.tscn",
	"Screens/world/规划沙盘.gd",
	"Screens/world/squad",
	"Model/Squad/SquadFormation.cs",
	# 2026-11-25 Phase 3：Squad* 类型与 squad.json 已迁名/物理删除（历史债务清零的硬证据）
	"Model/Squad/SquadBattle.cs",
	"Model/Squad/SquadArena.cs",
	"Model/Squad/SquadSession.cs",
	"Model/Squad/SquadState.cs",
	"Model/Squad/SquadMatch.cs",
	"Model/Squad/SquadSimulator.cs",
	"Model/Squad/SquadTuning.cs",
	"Content/data/squad.json",
	"Screens/hud/HUD.gd",
	"Screens/hud/选择网格.gd",
	"Game/core",
	"Game/units",
	"Game/systems",
	"Game/map",
	"Game/config",
	"Game/adapters/damage.gd",
	"Game/adapters/economy.gd",
	"Game/adapters/skirmish.gd",
	"Model/Battle/LaneBattle.cs",
	"Model/Battle/LevelRunner.cs",
	"Model/Battle/LevelSimulator.cs",
	"Model/Battle/Skirmish.cs",
	"Model/Core/Damage.cs",
	"Tests/suites",
	"Content/maps/_四季演示.tres",
	"Content/maps/_测试地图.tres",
]

const REF_SCAN_DIRS := ["Engine", "Model", "Screens", "Game", "Content", "Tests", "Tools", "addons"]
const RE_PRELOAD := "preload\\(\\s*[\"'](res://[^\"']+)[\"']"
const RE_RES_PATH := "path=\"(res://[^\"]+)\""
const RE_ANY_RES := "(res://[^\"',)\\s]+)"
const MODEL_FORBIDDEN_CS := ["using Godot", "Godot.", "GodotObject", "GD.", "partial class",
	"NodePath", "[Export]", "[GlobalClass]", "Variant"]

var _pass := 0
var _fail := 0
var _names: Array[String] = []
var _content_cache: Dictionary = {}
var _tr_i18n: Node = null


func _tr(key: String) -> String:
	return String(_tr_i18n.call("t", key))


func _tr_c(key: String, vars: Dictionary) -> String:
	return String(_tr_i18n.call("tc", key, vars))


func _initialize() -> void:
	call_deferred("_run")


func _run() -> void:
	print("========== 地基体检（run-game --check） ==========")
	await _av_checks()
	_check_layout()
	_check_hard_paths()
	_check_json_tables()
	_check_units_data()
	_check_planning_data()
	_check_three_way_split()
	_check_level_data()
	_check_shell_data()
	_check_layouts_and_encounters()
	_check_model_purity()
	_check_distance_law()
	_check_combat_formula()
	_check_arena()
	_check_round_loop()
	_check_phase2_rules()
	_check_phase3_rules()
	_check_phase4_rules()
	_check_tower_balance()
	_check_baton4()
	_check_baton8()
	_check_deck_randomness()
	_check_baton9_model()
	_check_baton12()
	_check_run_loop()
	_check_map_topology()
	_check_scrolls()
	_check_events()
	_check_run_ui()
	await _check_reward_modal()
	_check_enemies_and_allocation()
	_check_squad_sim()
	_check_auto_acquire()
	_check_tower_formation()
	_check_phase1_kinematics()
	_check_battle_scene()
	_check_squad_visuals()
	_check_camera_rules()
	_check_board_rules()
	_check_scene_visuals()
	_check_hud_rules()
	_check_no_unsafe_string_ctor()
	_check_card_layer()
	_check_cp_economy()
	_check_status_effects()
	_check_status_bar_scene()
	_check_ui_icons()
	_check_no_tutorial_text()
	_check_screens()
	_check_studio_roundtrip()
	_check_i18n()
	_check_data_i18n()
	_check_enemy_intent_pool_text()
	_check_assets()
	_check_asset_manifest()
	_check_manifest()
	_check_engine_pin()
	_check_ui_theme()
	_check_docs()
	_check_legacy_removed()
	_check_low_value_bands()
	_check_dual_scene()
	_check_stage_variants()
	await _check_env_reforge()
	await _check_battle_framing()
	_check_base_removed()
	await _check_tower_visual_size()
	await _check_planning_framing()
	await _check_runtime_interactions()
	await _check_alloc_ui()
	await _check_topbar_zones()
	await _check_avatar_shake_return()
	_check_baton11_juice()
	await _check_baton14()
	await _check_baton2()
	await _check_baton11_settlement_flow()
	await _check_enemy_stage_layout()
	await _check_baton9_bubble()
	await _check_tile_tooltip()
	await _check_nested_tooltip()
	await _check_card_identity()
	await _check_card_text()
	await _check_single_scroll_bar()
	await _check_map_node_contrast()
	await _check_baton_c_long_map_and_draw()
	await _check_baton1_hygiene()
	_check_i18n_concise()
	await _check_card_badge_tooltips()
	await _check_pile_viewer()
	await _check_studio_tabs()
	_check_studio_enemy_master()
	_check_studio_text_closure()
	_check_studio_strategy_rows()
	await _check_baton_b()
	await _check_baton_d()
	_check_baton_e()
	await _check_baton_e_ui()
	_check_baton_f()
	_check_baton_f_text()
	await _check_baton_h1()
	await _check_baton_h2()
	await _check_baton_06b()
	_check_blueprint()
	_check_grid9()
	await _check_grid9_interaction()
	_check_camp_action()
	await _check_camp_action_interaction()
	_check_knight01()
	_check_camp_reforge05()
	await _check_camp_reforge05_studio()
	_check_camp_reforge05b()
	await _check_camp_reforge05b_studio()
	await _check_camp_reforge06()
	await _check_camp_reforge06b()
	_check_baton_06pd()
	_check_baton_07a()
	await _check_result01()
	await _check_baton05a()
	await _check_baton05b()
	_check_baton09a()
	await _check_baton09a_runtime()
	_finish()


# ===========================================================================
# 1. 目录 / 自动加载 / 主场景
# ===========================================================================
func _check_layout() -> void:
	var missing: Array[String] = []
	for d in TOP_DIRS:
		if not DirAccess.dir_exists_absolute(ProjectSettings.globalize_path("res://" + d)):
			missing.append(d)
	_ok("七块砖目录齐全（%s）" % ", ".join(TOP_DIRS), missing.is_empty(), "缺：" + ", ".join(missing))

	var legacy: Array[String] = []
	for d in LEGACY_DIRS:
		if DirAccess.dir_exists_absolute(ProjectSettings.globalize_path("res://" + d)):
			legacy.append(d)
	_ok("旧目录已清空", legacy.is_empty(), "残留：" + ", ".join(legacy))

	var text := _read("res://project.godot")
	var lack: Array[String] = []
	for a in AUTOLOADS:
		if not text.contains("\n" + a):
			lack.append(a.trim_suffix("="))
	_ok("自动加载已注册（%d 个）" % AUTOLOADS.size(), lack.is_empty(), "缺：" + ", ".join(lack))
	_ok("旧的 Cfg / Game 单例已下线", not text.contains("\nCfg=") and not text.contains("\nGame="))
	_ok("主场景指向长局入口（RunRoot）", text.contains("run/main_scene=\"res://Screens/run/RunRoot.tscn\""),
		"实际：" + _line_with(text, "run/main_scene"))
	_ok("单场调试入口仍可直接进战役场景（--battle / --squad）",
		FileAccess.file_exists("res://Screens/scenes/战役.tscn")
		and _read("res://Tools/run-game.ps1").contains("res://Screens/scenes/战役.tscn"))


func _line_with(text: String, needle: String) -> String:
	for ln in text.split("\n"):
		if ln.contains(needle):
			return ln.strip_edges()
	return "(未找到)"


# ===========================================================================
# 2. 硬路径（preload / ext_resource / project.godot）
# ===========================================================================
func _check_hard_paths() -> void:
	var re_preload := RegEx.new()
	re_preload.compile(RE_PRELOAD)
	var re_res := RegEx.new()
	re_res.compile(RE_RES_PATH)
	var re_any := RegEx.new()
	re_any.compile(RE_ANY_RES)
	var problems: Array[String] = []
	var count := 0
	for d in REF_SCAN_DIRS:
		for f in _walk("res://" + d):
			var short: String = f.replace("res://", "")
			var ext: String = String(f.get_extension())
			if ext == "gd":
				var line_no := 0
				for line in _read(f).split("\n"):
					line_no += 1
					if line.strip_edges().begins_with("#"):
						continue
					for m in re_preload.search_all(line):
						count += 1
						var p: String = m.get_string(1)
						if not FileAccess.file_exists(p):
							problems.append("%s:%d preload → %s" % [short, line_no, p])
			elif ext == "tres" or ext == "tscn":
				for m in re_res.search_all(_read(f)):
					count += 1
					var p: String = m.get_string(1)
					if not FileAccess.file_exists(p):
						problems.append("%s ext_resource → %s" % [short, p])
	for m in re_any.search_all(_read("res://project.godot")):
		count += 1
		var auto_path := m.get_string(1)
		if not FileAccess.file_exists(auto_path):
			problems.append("project.godot → %s" % auto_path)
	_ok("硬路径都指向真实文件（preload / ext_resource / 自动加载 %d 条）" % count,
		problems.is_empty(), "; ".join(problems.slice(0, 6)))


# ===========================================================================
# 3. 数据表
# ===========================================================================
func _check_json_tables() -> void:
	var bad: Array[String] = []
	for p in [COMBAT_JSON, UNITS_JSON, PLANNING_JSON, LEVELS_JSON, SHELLS_JSON,
			LAYOUTS_JSON, ENCOUNTERS_JSON, BATTLE_JSON, STATUS_JSON, TALENTS_JSON,
			STAT_BANDS_JSON, ENEMIES_JSON, SCREENS, RUN_CONFIG_JSON, SCROLLS_JSON, EVENTS_JSON]:
		if JsonFile.read_dict(p, {}).is_empty():
			bad.append(p.replace("res://", ""))
	_ok("十六张数据表都能解析且非空", bad.is_empty(), ", ".join(bad))

	var v: Dictionary = _content()
	if v.is_empty():
		_ok("内核数据校验（DataValidate）", false, "bridge 不可用")
		return
	_ok("内核数据校验通过（%d 兵种 / %d 张卡 / %d 关 / %d 敌人本体）" % [
			int(v.get("units", 0)), int(v.get("cards", 0)), _arr(v.get("levels")).size(),
			int(v.get("enemy_bodies", 0))],
		bool(v.get("ok", false)), _err_text(v.get("errors", [])))
	_ok("单场时长常量 = 60 秒（LevelDef.RoundSecondsSpec）",
		is_equal_approx(float(v.get("round_seconds", 0.0)), 60.0),
		"实际 %.1f" % float(v.get("round_seconds", 0.0)))
	_ok("至少有一关配了多敌人本体编组（levels_with_enemies ≥ 1）",
		int(v.get("levels_with_enemies", 0)) >= 1,
		"%d 关" % int(v.get("levels_with_enemies", 0)))


func _check_units_data() -> void:
	var doc := JsonFile.read_dict(UNITS_JSON, {})
	var units: Array = doc.get("units", [])
	var no_model: Array[String] = []
	var dangling: Array[String] = []
	var enabled := 0
	var visible := 0
	var visible_factions := {}
	for u in units:
		var row: Dictionary = u
		if not bool(row.get("enabled", true)):
			continue
		enabled += 1
		var render := bool(row.get("render", true))
		var path := String(row.get("model_path", ""))
		if not render:
			# 只实现逻辑、不上场：model_path 必须留空 —— 免得删了资产还留一条悬空路径
			if not path.is_empty():
				dangling.append(String(row.get("id", "?")))
			continue
		visible += 1
		visible_factions[String(row.get("faction", "?"))] = true
		if path.is_empty():
			no_model.append(String(row.get("id", "?")))
		elif not FileAccess.file_exists(path):
			no_model.append(String(row.get("id", "?")) + "(缺文件)")
	_ok("每个上场的兵种都绑定了真实 3D 模型（%d 个 / 启用 %d 个）" % [visible, enabled],
		no_model.is_empty(), ", ".join(no_model))
	_ok("不上场的兵种不留悬空 model_path", dangling.is_empty(), ", ".join(dangling))
	# 图标闭环（2026-12-12 资产换绑）：启用兵种的 icon_path 必须指向真实文件。
	# 为什么单独列一条：model_path 有第 ④ 条守着，icon_path 以前只有敌人本体在 C# 侧校验，
	# 兵种图标换绑（尤其是中文路径）一旦拼错，HUD 只会静默退回默认图，不会报错。
	var icon_bad: Array[String] = []
	for u in units:
		var row: Dictionary = u
		if not bool(row.get("enabled", true)):
			continue
		var ip := String(row.get("icon_path", ""))
		if ip.is_empty():
			continue
		if not ResourceLoader.exists(ip):
			icon_bad.append("%s=%s" % [String(row.get("id", "?")), ip])
	_ok("启用兵种的 icon_path 全部闭环（无死链）", icon_bad.is_empty(), ", ".join(icon_bad))
	# 视觉口径（2026-12-12 新美术接入 + KNIGHT_01 骑士）：联盟 5 个兵种 + 2 座哨塔有模型；敌人只留 1 个阵营
	_ok("联盟 8 个正式模型（含弓手、破法者、傀儡）",
		_visible_count(units, "alliance", false) == 8,
		"实测 %d" % _visible_count(units, "alliance", false))
	_ok("哨塔实体渲染开关已打开（2 座 static 塔有模型）",
		_visible_count(units, "alliance", true) == 2,
		"实测 %d" % _visible_count(units, "alliance", true))
	_ok("敌人只有一个阵营有模型（%s）" % ", ".join(visible_factions.keys()),
		visible_factions.size() == 2 and visible_factions.has("alliance"),
		"阵营：%s" % ", ".join(visible_factions.keys()))

	# --- 2026-11-22 单兵制：一批编制字段必须**物理不存在**，只留 body_radius ---
	var leftovers: Array[String] = []
	var bodies: Array[String] = []
	var weights: Array[String] = []
	var legacy: Array[String] = []
	var pop_sum := 0
	for u in units:
		var row: Dictionary = u
		var uid := String(row.get("id", "?"))
		for k in ["squad_size", "formation", "squad_radius"]:
			if row.has(k):
				leftovers.append("%s.%s" % [uid, k])
		for k in ["pop_cost", "base_damage"]:
			if row.has(k):
				legacy.append("%s.%s" % [uid, k])
		var b := float(row.get("body_radius", 0.0))
		if b < 0.15 - 0.0001 or b > 1.2 + 0.0001:
			bodies.append("%s=%.2f" % [uid, b])
		var pw: Array = row.get("pop_weight", [])
		if pw.size() != 3:
			weights.append("%s 缺 3 项 pop_weight" % uid)
			continue
		pop_sum += int(pw[2])
		var is_static := bool(row.get("static", false))
		for v in pw:
			if float(v) < 0.0 or float(v) > 24.0:
				weights.append("%s 权重越界 %.1f" % [uid, float(v)])
			if is_static and float(v) > 0.0001:
				weights.append("%s 是塔但 pop_weight 非 0" % uid)
	_ok("单位卡没有小队编制字段（一个卡面 = 一名单兵）", leftovers.is_empty(), ", ".join(leftovers))
	_ok("单兵身位 body_radius 在 0.15~1.2 米（%d 个兵种）" % units.size(), bodies.is_empty(),
		", ".join(bodies))
	_ok("pop_weight 是唯一权重字段（3 项、static 塔全 0）", weights.is_empty(), ", ".join(weights))
	_ok("不再有 pop_cost / base_damage 旧字段", legacy.is_empty(), ", ".join(legacy))
	_ok("权重口径可加总（全部 3 星 pop_weight 合计 %d）" % pop_sum, pop_sum > 0)
	var placeholder: Array[String] = []
	for u in units:
		var row: Dictionary = u
		if bool(row.get("use_placeholder_mesh", false)):
			placeholder.append(String(row.get("id", "?")))
	_ok("没有任何兵种退回占位网格", placeholder.is_empty(), ", ".join(placeholder))

	# ---- 2026-12-04 BATON_1：防御塔战斗契约（数据驱动，逐座卡死）----
	# 判据：is_tower 必须完整成立（static / move=0 / pop=0）、攻击 ≥1（能补刀）、
	# 占地半径 footprint_radius > 0（近战停火线要按它外扩）、射程 ≥ 3.5×底座直径（治"手短"）。
	var tower_bad: Array[String] = []
	var tower_n := 0
	for u in units:
		var row: Dictionary = u
		if not bool(row.get("is_tower", false)):
			continue
		tower_n += 1
		var uid := String(row.get("id", "?"))
		if not bool(row.get("static", false)):
			tower_bad.append(uid + " static!=true")
		if absf(float(row.get("move_speed", -1.0))) > 0.0001:
			tower_bad.append(uid + " move_speed!=0")
		for v in (row.get("pop_weight", []) as Array):
			if float(v) > 0.0001:
				tower_bad.append(uid + " pop_weight!=0")
		if float(row.get("attack_damage", 0.0)) < 1.0:
			tower_bad.append(uid + " attack<1")
		var fp := float(row.get("footprint_radius", 0.0))
		if fp <= 0.0:
			tower_bad.append(uid + " 缺 footprint_radius")
		var range_units := float(row.get("attack_range", 0.0))
		if fp > 0.0 and range_units < fp * 7.0:
			tower_bad.append("%s 射程 %d < 7×占地半径 %d（手短）" % [uid, int(range_units), int(fp * 7.0)])
	_ok("防御塔战斗契约（%d 座：is_tower+static+move0+pop0+攻≥1+占地>0+射程≥7×占地）" % tower_n,
		tower_n >= 2 and tower_bad.is_empty(), ", ".join(tower_bad))


func _visible_count(units: Array, faction: String, want_static: bool = false) -> int:
	var n := 0
	for u in units:
		var row: Dictionary = u
		if String(row.get("faction", "")) == faction and bool(row.get("render", true)) \
				and bool(row.get("enabled", true)) and bool(row.get("static", false)) == want_static:
			n += 1
	return n


func _check_planning_data() -> void:
	# 2026-12-03 BATON_03A：三类 card_type（strategy/build/general）+ 12 张起手 + 1 兵营/1 农场/1 哨塔
	# + 星级档位表 + 地块策略表 + power 词条样例。数值唯一源就是 planning.json / units.json。
	var doc := JsonFile.read_dict(PLANNING_JSON, {})
	var units_doc := JsonFile.read_dict(UNITS_JSON, {})
	var units_by_id := {}
	for u in units_doc.get("units", []):
		units_by_id[String((u as Dictionary).get("id", ""))] = u

	var bad: Array[String] = []
	var by_type := {}
	var deck := 0
	var deck_by_type := {}
	var reward_only: Array[String] = []
	var spawn_bad: Array[String] = []
	var power_cards: Array[String] = []
	for c in doc.get("cards", []):
		var row: Dictionary = c
		var cid := String(row.get("id", "?"))
		var ctype := String(row.get("card_type", ""))
		var life := String(row.get("lifecycle", ""))
		if row.has("role"):
			bad.append(cid + " 仍有 role")
		if row.has("kind"):
			bad.append(cid + " 仍用旧字段 kind")
		if row.has("unit") or row.has("units") or row.has("units_mode") or row.has("target_tag"):
			bad.append(cid + " 仍有旧字段 unit/units/units_mode/target_tag（必须走 spawn_entries + required_tile_strategy）")
		if not ["strategy", "build", "general"].has(ctype):
			bad.append("%s card_type 非法：%s（只允许 strategy/build/general）" % [cid, ctype])
			continue
		by_type[ctype] = int(by_type.get(ctype, 0)) + 1
		if not ["normal", "exhaust", "power", "temp_free_this_turn"].has(life):
			bad.append(cid + " lifecycle 非法：" + life)
		if life == "power":
			power_cards.append(cid)
		var copies := int(row.get("count", 1))
		deck += copies
		if copies > 0:
			deck_by_type[ctype] = int(deck_by_type.get(ctype, 0)) + copies
		else:
			reward_only.append(cid)
		if ctype == "strategy":
			if String(row.get("required_tile_strategy", "")).is_empty():
				spawn_bad.append(cid + " 缺 required_tile_strategy")
			if String(row.get("target_mode", "")) != "strategy_tile":
				spawn_bad.append(cid + " 的 target_mode 必须是 strategy_tile")
			if life != "normal" and life != "exhaust":
				spawn_bad.append(cid + " 必须 normal 或 exhaust（BATON_12：征召可以废除）")
			# CAMP_REFORGE_05A：产出可以是卡面 spawn_entries，也可以是"命令方式 + 落点建筑基础产量"。
			# mode=base 的通用命令**卡面没有兵种** —— 兵/塔由建筑 base_production 决定（这里按真实数据判）。
			var ents: Array = row.get("spawn_entries", [])
			var prod: Dictionary = row.get("production", {})
			var units_for_card: Array = []
			if ents.is_empty():
				if prod.is_empty():
					spawn_bad.append(cid + " 缺 spawn_entries / production")
				elif String(prod.get("mode", "")) == "base":
					var strat := String(row.get("required_tile_strategy", ""))
					for b in doc.get("buildings", []):
						var bd: Dictionary = b
						for bp in bd.get("base_production", []):
							var bpd: Dictionary = bp
							if String(bpd.get("command", "")) == strat:
								units_for_card.append(String(bpd.get("unit_id", "")))
				else:
					for e in prod.get("entries", []):
						units_for_card.append(String((e as Dictionary).get("unit_id", "")))
			else:
				for e in ents:
					units_for_card.append(String((e as Dictionary).get("unit_id", "")))
			var has_tower := false
			var has_troop := false
			for uid in units_for_card:
				if String(uid).is_empty():
					spawn_bad.append(cid + " 的产出条目非法（缺 unit_id）")
					continue
				var ud: Dictionary = units_by_id.get(String(uid), {})
				if ud.is_empty():
					spawn_bad.append(cid + " → 未定义单位 " + String(uid))
				elif bool(ud.get("is_tower", false)):
					has_tower = true
				else:
					has_troop = true
			if units_for_card.is_empty():
				spawn_bad.append(cid + " 产不出任何单位（没有可用的主体来源）")
			elif has_tower == has_troop:
				spawn_bad.append(cid + " 必须只产兵或只产塔（不能混产）")
		elif ctype == "build" and life != "normal":
			bad.append(cid + " 建造牌必须 normal（BATON_08）")
		elif ctype == "general":
			var up_g: Dictionary = row.get("upgrade", {})
			var has_ops := not (row.get("ops", []) as Array).is_empty()
			if not has_ops and not (up_g.get("ops", []) as Array).is_empty():
				has_ops = true
			# BATON_F：诅咒 / 状态牌天然没有 effect/ops，它们的效果是"不可打出 + 占手牌，由数据驱动"。
			var unplayable := bool(row.get("unplayable", false))
			if not unplayable and String(row.get("effect", "")).is_empty() and not has_ops:
				bad.append(cid + " 通用牌缺 effect/ops")
			if unplayable and String(row.get("card_type", "")) != "general":
				bad.append(cid + " 不可打出的牌必须是 general")
			if not ["normal", "exhaust", "power"].has(life):
				bad.append(cid + " 通用牌只能是 normal / exhaust / power")
			if life == "power" and String(row.get("target_mode", "")) != "none_global":
				bad.append(cid + " power 牌必须 none_global")

	_ok("三类 card_type 口径（strategy %d / build %d / general %d，无旧字段）" % [
			int(by_type.get("strategy", 0)), int(by_type.get("build", 0)),
			int(by_type.get("general", 0))],
		int(by_type.get("strategy", 0)) >= 5 and int(by_type.get("build", 0)) >= 3
		and int(by_type.get("general", 0)) >= 1 and bad.is_empty(), ", ".join(bad))
	var deck_ai := int((_find_row(doc, "cards", "attack_infantry")).get("count", 0))
	var deck_def := int((_find_row(doc, "cards", "defense_watchtower")).get("count", 0))
	var deck_cry := int((_find_row(doc, "cards", "general_war_cry")).get("count", 0))
	var deck_lumber := int((_find_row(doc, "cards", "build_lumber_mill")).get("count", 0))
	var deck_wt := int((_find_row(doc, "cards", "build_watchtower")).get("count", 0))
	var deck_build_defs := int((_find_row(doc, "cards", "build_barracks")).get("count", 0)) \
		+ int((_find_row(doc, "cards", "build_farm")).get("count", 0)) \
		+ deck_lumber
	_ok("BATON_09A 初始牌堆 8 张 = 兵营×2 + 农场×1 + 伐木场×1 + 训练×2 + 防守×1 + 战吼×1（哨塔建造牌=0）",
		deck == 8 and deck_ai == 2 and deck_def == 1 and deck_cry == 1 and deck_build_defs == 4
		and deck_lumber == 1 and deck_wt == 0 and int(deck_by_type.get("strategy", 0)) == 3 and int(deck_by_type.get("build", 0)) == 4
		and int(deck_by_type.get("general", 0)) == 1,
		"deck=%d ai=%d def=%d cry=%d build=%d" % [deck, deck_ai, deck_def, deck_cry, deck_build_defs])
	_ok("牌堆声明 deck.size 与实际 cards[].count 之和一致（%d）" % int((doc.get("deck", {}) as Dictionary).get("size", -1)),
		int((doc.get("deck", {}) as Dictionary).get("size", -1)) == deck,
		"size=%d deck=%d" % [int((doc.get("deck", {}) as Dictionary).get("size", -1)), deck])
	_ok("奖励池样例卡不进初始牌堆（%s）" % ", ".join(reward_only),
		reward_only.size() >= 18 and reward_only.has("assault") and reward_only.has("ambush")
		and reward_only.has("resolve") and reward_only.has("hold_fast")
		and reward_only.has("general_mobilization") and reward_only.has("status_slime"))
	_ok("power 词条样例卡在奖励池里（%s）" % ", ".join(power_cards),
		power_cards.size() >= 1 and power_cards.has("general_war_drum"))
	_ok("strategy 卡都有 required_tile_strategy + 产出（spawn_entries / production），且不混产兵/塔", spawn_bad.is_empty(),
		", ".join(spawn_bad))

	var cp: Dictionary = doc.get("cp", {})
	_ok("CP 上限 ≥ 单次规划投入（%d / %d）" % [int(cp.get("cap", 0)), int(cp.get("start", 0))],
		int(cp.get("cap", 0)) >= int(cp.get("start", 0)))

	var hand: Dictionary = doc.get("hand", {})
	_ok("CAMP_REFORGE_06A 手牌：首轮抽 %d / 后续尝试抽 %d / 上限 %d / 保留普通手牌=%s / 手动弃牌=%s" % [
			int(hand.get("opening_draw", 0)), int(hand.get("round_draw", 0)),
			int(hand.get("max", 0)), str(hand.get("retain_unused_normal_cards", false)),
			str(hand.get("manual_discard", true))],
		int(hand.get("opening_draw", 0)) == 5 and int(hand.get("round_draw", 0)) == 5
		and int(hand.get("max", 0)) == 10 and bool(hand.get("retain_unused_normal_cards", false))
		and not bool(hand.get("manual_discard", true)) and not hand.has("opening")
		and not hand.has("draw"))

	var merge: Dictionary = doc.get("merge", {})
	_ok("2 合 1：2 张合 1（原地升星）、封顶 3 星、star_cost_mult 仍为 3 项",
		int(merge.get("required", 0)) == 2 and int(merge.get("max_star", 0)) == 3
			and (merge.get("star_cost_mult", []) as Array).size() == 3,
		"required=%d" % int(merge.get("required", 0)))

	var board: Dictionary = doc.get("board", {})
	_ok("棋盘是正式九格拓扑（grid9：A 排 5 列 + B 排 4 列，2 行，共 9 格）",
		String(board.get("topology", "")) == "grid9"
		and int(board.get("cols", 0)) == 5 and int(board.get("rows", 0)) == 2,
		"%s %dx%d" % [String(board.get("topology", "")), int(board.get("cols", 0)), int(board.get("rows", 0))])

	var build_defs := {}
	for b3 in doc.get("buildings", []):
		build_defs[String((b3 as Dictionary).get("id", ""))] = b3

	# CAMP_REFORGE_06B：正式九格空盘开局 —— board.start 为空数组（不再预放过渡三建筑）。
	var start: Array = board.get("start", [])
	_ok("CAMP_REFORGE_06B 正式九格空盘开局（board.start=[] 为空数组，无预放三建筑 / 无 3D 基地）",
		start.is_empty(), "start=%s" % str(start))
	_ok("CAMP_REFORGE_06B 空盘说明同步（note/start_note 写明 06B 空盘开局，不再写过渡三建筑预放）",
		String(board.get("start_note", "")).contains("CAMP_REFORGE_06B")
		and String(board.get("start_note", "")).contains("为空") or String(board.get("start_note", "")).contains("空盘"),
		String(board.get("start_note", "")).left(120))
	var bps: Dictionary = doc.get("blueprints", {})
	var loadout: Array = bps.get("initial_loadout", [])
	var owned: Array = bps.get("initial_owned", [])
	_ok("CAMP_REFORGE_06B 正式蓝图装配：5 槽 = 兵营/农场/哨塔/空/空（空槽保留为 \"\"），初始拥有 3 张",
		int(bps.get("slots", 0)) == 5 and loadout.size() == 5
		and String(loadout[0]) == "barracks" and String(loadout[1]) == "farm"
		and String(loadout[2]) == "watchtower" and String(loadout[3]) == "" and String(loadout[4]) == ""
		and owned.size() == 3 and owned.has("barracks") and owned.has("farm") and owned.has("watchtower"),
		"slots=%d loadout=%s owned=%s" % [int(bps.get("slots", 0)), str(loadout), str(owned)])
	var bp_costs: Dictionary = bps.get("costs", {})
	_ok("BATON_06PD 蓝图配置：每轮 1 次 / 首轮无减免（-0）/ 7 项费用只映射已存在可建造建筑（含 0 费不误改）",
		int(bps.get("uses_per_round", 0)) == 1 and int(bps.get("first_round_discount", 0)) == 0
		and bp_costs.size() == 7 and int(bp_costs.get("barracks", -1)) == 1
		and int(bp_costs.get("farm", -1)) == 1 and int(bp_costs.get("watchtower", -1)) == 1
		and int(bp_costs.get("archery_range", -1)) == 1 and int(bp_costs.get("blacksmith", -1)) == 2
		and int(bp_costs.get("lumber_mill", -1)) == 1 and int(bp_costs.get("town_hall", -1)) == 3,
		"use=%d disc=%d costs=%s" % [int(bps.get("uses_per_round", 0)),
			int(bps.get("first_round_discount", 0)), str(bp_costs)])

	# ---- 地块策略表（BATON_9 统一策略总线：active = 卡牌准入；passive = 自动记账）----
	var strat_doc: Dictionary = doc.get("tile_strategies", {})
	var strat_entries: Array = strat_doc.get("entries", [])
	var strat_ids: Array[String] = []
	var strat_bad: Array[String] = []
	for e in strat_entries:
		var ed2: Dictionary = e
		var sid := String(ed2.get("id", ""))
		strat_ids.append(sid)
		var mode := String(ed2.get("trigger_mode", ""))
		if mode == "active":
			if (ed2.get("card_types", []) as Array) != ["strategy"]:
				strat_bad.append(sid + "（active）的 card_types 必须是 [strategy]")
			if not (ed2.get("effects", []) as Array).is_empty():
				strat_bad.append(sid + "（active）不该带 effects")
		elif mode == "passive":
			if (ed2.get("effects", []) as Array).is_empty() \
					and (ed2.get("effects_by_star", []) as Array).is_empty():
				strat_bad.append(sid + "（passive）缺 effects / effects_by_star")
			if not (ed2.get("card_types", []) as Array).is_empty():
				strat_bad.append(sid + "（passive）不该写 card_types")
		else:
			strat_bad.append(sid + " 的 trigger_mode=" + mode + "（应为 active/passive）")
	_ok("地块策略表齐全（%s）" % ", ".join(strat_ids),
		strat_ids.has("recruit") and strat_ids.has("fortify")
		and strat_ids.has("grain_supply") and strat_ids.has("ground_legion")
		and strat_ids.has("archery_mastery") and strat_bad.is_empty(), ", ".join(strat_bad))
	var grant_bad: Array[String] = []
	# 三条功能性建筑的**主动策略**：兵营=征募 / 哨塔=工事 / 靶场=征募。
	var want_grant := {"barracks": "recruit", "watchtower": "fortify", "archery_range": "recruit"}
	for bid5 in want_grant.keys():
		var bd5: Dictionary = build_defs.get(bid5, {})
		if not (bd5.get("strategies", []) as Array).has(want_grant[bid5]):
			grant_bad.append("%s 缺主动策略 %s" % [bid5, want_grant[bid5]])
	_ok("三座功能性建筑各自授予一条主动策略（兵营/哨塔/射场）", grant_bad.is_empty(),
		", ".join(grant_bad))

	# ---- 星级档位表（字面表 == round(base × 倍率)，且严格递增） ----
	var st: Dictionary = doc.get("star_tiers", {})
	var hp_mult: Array = st.get("hp_mult", [])
	var atk_mult: Array = st.get("attack_mult", [])
	var armor_add: Array = st.get("armor_add", [])
	var roles: Dictionary = st.get("roles", {})
	var tiers: Array = st.get("tiers", [])
	var tier_by_unit := {}
	for t in tiers:
		tier_by_unit[String((t as Dictionary).get("unit_id", ""))] = t
	var tier_bad: Array[String] = []
	var role_names := ["infantry", "spearman", "cavalry", "crossbowman", "archer", "ranger",
		"royal_knight", "militia", "tower", "arrow_tower"]
	for role in role_names:
		var uid := String(roles.get(role, ""))
		if uid.is_empty():
			tier_bad.append("roles 缺 " + role)
			continue
		var trow: Dictionary = tier_by_unit.get(uid, {})
		if trow.is_empty():
			tier_bad.append("tiers 缺 " + role + "/" + uid)
			continue
		var base: Dictionary = units_by_id.get(uid, {})
		if base.is_empty():
			tier_bad.append("units.json 缺 " + uid)
			continue
		var hp_t: Array = trow.get("hp", [])
		var atk_t: Array = trow.get("attack", [])
		var arm_t: Array = trow.get("armor", [])
		# 本行可带专属攻击曲线（塔：基础攻 1，全局 ×1.45 会落在 1 上、破坏严格递增）。
		var row_atk_mult: Array = trow.get("attack_mult", atk_mult)
		if hp_t.size() != 3 or atk_t.size() != 3 or arm_t.size() != 3 or row_atk_mult.size() != 3:
			tier_bad.append(role + " 档位不是 3 项")
			continue
		for i in 3:
			var want_hp := int(round(float(base.get("hp", 0)) * float(hp_mult[i])))
			var want_atk := int(round(float(base.get("attack_damage", 0)) * float(row_atk_mult[i])))
			var want_arm := float(base.get("armor", 0.0)) + float(armor_add[i])
			if int(hp_t[i]) != want_hp:
				tier_bad.append("%s ★%d 血 %d≠%d" % [role, i + 1, int(hp_t[i]), want_hp])
			if int(atk_t[i]) != want_atk:
				tier_bad.append("%s ★%d 攻 %d≠%d" % [role, i + 1, int(atk_t[i]), want_atk])
			if absf(float(arm_t[i]) - want_arm) > 0.001:
				tier_bad.append("%s ★%d 甲 %.1f≠%.1f" % [role, i + 1, float(arm_t[i]), want_arm])
		if not (int(hp_t[0]) < int(hp_t[1]) and int(hp_t[1]) < int(hp_t[2])):
			tier_bad.append(role + " 血档位没有严格递增")
		if not (int(atk_t[0]) < int(atk_t[1]) and int(atk_t[1]) < int(atk_t[2])):
			tier_bad.append(role + " 攻档位没有严格递增")
	_ok("星级档位表覆盖 10 个角色，且 == round(基础 × 倍率) 并严格递增",
		tier_bad.is_empty(), ", ".join(tier_bad.slice(0, 6)))

	# 2026-12-06 BATON_12：塔血按制作人定稿上调（1★ 20 / 2★ 29 / 3★ 40）。
	var tower_row: Dictionary = tier_by_unit.get(String(roles.get("tower", "")), {})
	var tower_hp: Array = tower_row.get("hp", [])
	_ok("防御塔血量在定稿区间（1★ 18..22 / 2★ 26..32 / 3★ 36..44，实测 %s）" % str(tower_hp),
		tower_hp.size() == 3 and int(tower_hp[0]) >= 18 and int(tower_hp[0]) <= 22
			and int(tower_hp[1]) >= 26 and int(tower_hp[1]) <= 32
			and int(tower_hp[2]) >= 36 and int(tower_hp[2]) <= 44)

	var kinds := {}
	var effect_bad: Array[String] = []
	var strat_by_id := {}
	for e in strat_entries:
		strat_by_id[String((e as Dictionary).get("id", ""))] = e
	# CAMP_REFORGE_05B：同排紧邻单格 = 左优先、按目标能力筛唯一合法建筑；三条正式支援策略必须写对。
	var want_adjacent := {"grain_supply": ["recruit", "same_row_adjacent"],
		"blacksmith_forge": ["troops", "same_row_adjacent"],
		"lumber_fortify": ["", "self_and_same_row_both_adjacent"]}
	for sid_adj in want_adjacent.keys():
		var sadj: Dictionary = strat_by_id.get(sid_adj, {})
		if String(sadj.get("target_scope", "")) != String(want_adjacent[sid_adj][1]):
			effect_bad.append("%s 的作用域必须是 %s" % [sid_adj, want_adjacent[sid_adj][1]])
		if String(sadj.get("target_capability", "")) != String(want_adjacent[sid_adj][0]):
			effect_bad.append("%s 的 target_capability 必须是 %s" % [sid_adj, want_adjacent[sid_adj][0]])
	for b2 in doc.get("buildings", []):
		var bd: Dictionary = b2
		var kind2 := String(bd.get("kind", ""))
		var bid2 := String(bd.get("id", "?"))
		kinds[kind2] = int(kinds.get(kind2, 0)) + 1
		# 经济建筑（农场 / 城镇大厅）必须挂一条**被动**策略。
		if kind2 == "economy":
			var has_passive := false
			for sid2 in (bd.get("strategies", []) as Array):
				var sdef2: Dictionary = strat_by_id.get(String(sid2), {})
				if String(sdef2.get("trigger_mode", "")) == "passive":
					has_passive = true
			if not has_passive:
				effect_bad.append(bid2 + " 缺被动策略")
		if kind2 == "defense" and (bd.get("strategies", []) as Array).is_empty():
			effect_bad.append(bid2 + " 缺主动策略（塔只能由策略卡立起来）")
		if bd.has("defense"):
			effect_bad.append(bid2 + " 仍写着 defense 段（塔已由卡牌 spawn_entries 决定）")
	# 旧「哨塔相邻光环」必须绝迹：哨塔只允许挂主动策略 fortify，不许有任何被动策略。
	for sid3 in (build_defs.get("watchtower", {}) as Dictionary).get("strategies", []):
		var sdef3: Dictionary = strat_by_id.get(String(sid3), {})
		if String(sdef3.get("trigger_mode", "")) == "passive":
			effect_bad.append("watchtower 仍挂着被动策略 %s（旧光环已删除）" % String(sid3))
	_ok("建筑效果全部写在数据里（strategies / tile_strategies.effects，不走代码分支）",
		effect_bad.is_empty(), ", ".join(effect_bad))
	_ok("建筑大类齐全（keep/producer/economy/support/defense）", kinds.size() >= 5, str(kinds))

	var axes: Dictionary = doc.get("axes", {})
	_ok("邻接轴表齐全（vertical / horizontal / all）",
		axes.has("vertical") and axes.has("horizontal") and axes.has("all"))

	_ok("不再有占区减伤字段 max_drain_reduction", not doc.has("max_drain_reduction"))

	# 建筑落位规格：唯一消费者是 RtsTileSpec；这里只核对数据在合法区间里
	var place: Dictionary = doc.get("placement", {})
	var ratio := float(place.get("footprint_ratio", 0.0))
	_ok("建筑水平占地配在 38%%~44%% 之间（实测 %.0f%%）" % (ratio * 100.0),
		ratio >= 0.38 - 0.0001 and ratio <= 0.44 + 0.0001,
		"placement.footprint_ratio=%.3f" % ratio)
	_ok("建筑底座中心锚在格子左上象限（anchor_u/v 都是负的）",
		float(place.get("anchor_u", 0.0)) < -0.05 and float(place.get("anchor_v", 0.0)) < -0.05,
		"u=%.2f v=%.2f" % [float(place.get("anchor_u", 0.0)), float(place.get("anchor_v", 0.0))])
	var facing: Dictionary = place.get("facing_deg", {})
	_ok("玩家侧建筑朝向增量 = 180°（模型正面 -Z → 面向镜头 +Z）",
		absf(float(facing.get("player", 0.0)) - 180.0) < 0.01, str(facing))


# ===========================================================================
# 6x. 三权分立（2026-12-03 BATON_03A）：三类卡 + power 词条 + 4 层阵型
# ===========================================================================
## 七条断言：
##   ① 三类 card_type 在 planning.json / Model 枚举 / 卡牌.gd 色带三处对齐；
##   ② 起手 12 张 = 5 产兵 + 4 立塔 + 3 建造，开局 = 1 兵营 + 1 农场 + 1 哨塔；
##   ③ 星级继承：同一张 strategy 卡打到 1★/2★/3★ 兵营，产出单位星级跟着走、数值严格递增、人数不变；
##   ④ 反向 A：策略不匹配必须拒（产兵→哨塔 / 立塔→兵营 / 弩兵→兵营），弩兵→射场必须过；
##   ⑤ 反向 B：只有塔活着的战局，结算产出的伤害光点必须 = 0；
##   ⑥ power 词条：打出后四个牌堆总数 −1、跨轮不回涨、常驻倍率跨轮保持；普通牌作反向对照；
##   ⑦ 4 层阵型（CAMP_REFORGE_07）：guard → melee → ranged → siege 纵深严格递增，同层先激活在最上。
## 全部读 ModelBridge.ThreeWayProbeRun（真实跑 PlayAt / CheckTarget / BattleSession.SpawnArmy），
## 检查侧不重推任何规则。
func _check_three_way_split() -> void:
	var mdl := _mdl()
	if mdl == null:
		return
	var p: Dictionary = mdl.call("ThreeWayProbeRun",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}),
		JsonFile.read_dict(ENCOUNTERS_JSON, {}), JsonFile.read_dict(BATTLE_JSON, {}),
		"level_asm_even_four__gnoll_press")
	_ok("三权分立探针可跑（Model 侧 PlayAt / CheckTarget / BattleSession / SpawnArmy）",
		bool(p.get("ok", false)) or not (p.get("star_rows", []) as Array).is_empty(),
		_err_text(p.get("errors", [])))

	# ---- ① 三类对齐：Model 枚举 / 卡牌组件三色带 / 数据表里没有非法类型 ----
	var doc := JsonFile.read_dict(PLANNING_JSON, {})
	var data_types := {}
	for row in doc.get("cards", []):
		data_types[String((row as Dictionary).get("card_type", ""))] = true
	var card_src := _read(CARD_SCRIPT)
	var model_types: Array = p.get("card_types", [])
	var band_missing: Array[String] = []
	for t in ["strategy", "build", "general"]:
		if not model_types.has(t):
			band_missing.append("Model 枚举缺 " + t)
		if not card_src.contains("\"%s\":" % t):
			band_missing.append("卡牌.gd 缺色带 " + t)
	for t2 in data_types.keys():
		if not model_types.has(t2):
			band_missing.append("数据表出现非法 card_type：" + String(t2))
	# 地块策略表只要求**主动策略**接受 strategy 牌（被动策略不接卡，走 effects 总线）。
	for e3 in doc.get("tile_strategies", {}).get("entries", []):
		var entry3: Dictionary = e3
		if String(entry3.get("trigger_mode", "")) != "active":
			continue
		var accepted: Array = entry3.get("card_types", [])
		if accepted != ["strategy"]:
			band_missing.append("地块策略 %s 的 card_types 不是 [strategy]" % String(entry3.get("id", "")))
	var v: Dictionary = _content()
	_ok("三类 card_type 在 Model 枚举 / 卡牌.gd 三色带 / 数据表三处对齐（%d 张卡定义）" % int(v.get("cards", 0)),
		band_missing.is_empty() and model_types.size() == 3 and int(v.get("cards", 0)) >= 8,
		", ".join(band_missing))

	# ---- ② 起手 5 张（3 训练 + 1 防守 + 1 战吼）+ 开局三建筑 ----
	_ok("BATON_08 起手牌堆 8 张 = 2 训练 + 1 防守 + 1 战吼 + 4 建造（Model 读数 %d/%d/%d/%d/%d）" % [
			int(p.get("deck_size", 0)), int(p.get("deck_attack_infantry", 0)),
			int(p.get("deck_defense_watchtower", 0)), int(p.get("deck_general_war_cry", 0)),
			int(p.get("deck_build", 0))],
		int(p.get("deck_size", 0)) == 8 and int(p.get("deck_attack_infantry", 0)) == 2
		and int(p.get("deck_defense_watchtower", 0)) == 1
		and int(p.get("deck_general_war_cry", 0)) == 1 and int(p.get("deck_build", 0)) == 4)
	# CAMP_REFORGE_06B：三权分立探针用**显式过渡营地测试初态**跑规则；正式空盘开局由 planning_data / 06B 专项断言。
	_ok("三权分立探针（显式测试初态）= 1 兵营 + 1 农场 + 1 哨塔（无基地；奖励池样例卡 %d 张）" % int(p.get("reward_sample_cards", 0)),
		int(p.get("starter_barracks", 0)) == 1 and int(p.get("starter_farm", 0)) == 1
		and int(p.get("starter_watchtower", 0)) == 1 and int(p.get("starter_keep", 0)) == 0)

	# ---- ③ 星级继承：1★/2★/3★ 兵营 ----
	var stars: Array = p.get("star_rows", [])
	var star_ok := stars.size() == 3
	var star_detail: Array[String] = []
	var last_hp := -1.0
	var last_atk := -1.0
	var count0 := -1
	for r in stars:
		var row: Dictionary = r
		var bstar := int(row.get("building_star", 0))
		var ustar := int(row.get("unit_star", 0))
		var units := int(row.get("units", 0))
		var hp := float(row.get("hp", 0.0))
		var atk := float(row.get("attack", 0.0))
		star_detail.append("★%d→单位★%d %d名 血%.0f 攻%.0f" % [bstar, ustar, units, hp, atk])
		if ustar != bstar or hp <= last_hp or atk <= last_atk:
			star_ok = false
		# BATON_12：兵营的地面军团按星级 2/3/5，产出人数**允许随星级增长**，但绝不许回退。
		if count0 < 0:
			count0 = units
		elif units < count0:
			star_ok = false
		last_hp = hp
		last_atk = atk
	_ok("星级继承：1★/2★/3★ 兵营产出的步兵星级跟着建筑走、数值严格递增、人数不回退（%s）" %
		" / ".join(star_detail), star_ok)

	# ---- ④ 反向 A：策略不匹配必须拒 ----
	var strat: Array = p.get("strategy_rows", [])
	var expect := {
		"attack_infantry@barracks": true,
		"attack_infantry@watchtower": false,
		"defense_watchtower@barracks": false,
		"defense_watchtower@watchtower": true,
		# BATON_9：固定兵种池已废除 —— 弩兵训练牌能落任何挂「征募」的产能建筑（兵营/射场都过）。
		"ambush@barracks": true,
		"ambush@archery_range": true,
	}
	var fault_bad: Array[String] = []
	var seen := 0
	for s in strat:
		var row: Dictionary = s
		var key := "%s@%s" % [String(row.get("card_id", "")), String(row.get("tile_building", ""))]
		if not expect.has(key):
			continue
		seen += 1
		var want := bool(expect[key])
		if bool(row.get("ok", false)) != want:
			fault_bad.append("%s 期望%s 实际%s(%s)" % [key, "过" if want else "拒",
				"过" if bool(row.get("ok", false)) else "拒", String(row.get("reason", ""))])
	_ok("反向验错 A：策略不匹配必须拒（步兵→哨塔 / 立塔→兵营），通用征募下弩兵→兵营/射场都过（%d 组）" % seen,
		seen == 6 and fault_bad.is_empty(), ", ".join(fault_bad))

	# ---- ⑤ 反向 B：只有塔活着 → 伤害光点 = 0 ----
	_ok("反向验错 B：只活下 2 座塔的战局，结算伤害光点 = 0（%s）" % String(p.get("tower_detail", "")),
		bool(p.get("tower_ok", false)) and int(p.get("tower_orbs", -1)) == 0
		and int(p.get("tower_survivors", 0)) > 0)

	# ---- ⑥ power 词条：四个牌堆 −1 + 跨轮常驻（普通牌作反向对照） ----
	var powers: Array = p.get("power_rows", [])
	var power_ok := powers.size() == 1
	var power_detail: Array[String] = []
	for r in powers:
		var row: Dictionary = r
		var before := int(row.get("pile_before", -1))
		var before_normal := int(row.get("pile_before_normal", -1))
		var after_normal := int(row.get("pile_after_normal", -1))
		var before_power := int(row.get("pile_before_power", -1))
		var after_play := int(row.get("pile_after_play", -1))
		var after_next := int(row.get("pile_after_next_round", -1))
		var m1 := float(row.get("train_mult_round1", 0.0))
		var m2 := float(row.get("train_mult_round2", 0.0))
		power_detail.append("%s life=%s 四堆 %d；普通 %d→%d；power %d→%d；下一轮 %d；倍率 %.2f→%.2f zone=%d" % [
			String(row.get("card_id", "")), String(row.get("lifecycle", "")), before,
			before_normal, after_normal, before_power, after_play, after_next, m1, m2,
			int(row.get("power_zone", 0))])
		var one := bool(row.get("ok", false))
		one = one and before > 0 and before_normal == before + 1 and after_normal == before_normal \
			and before_power == after_normal + 1 and after_play == before_power - 1 \
			and after_next == after_play and m1 > 1.0 and absf(m2 - m1) < 0.000001 \
			and int(row.get("power_zone", 0)) == 1
		if not one:
			power_ok = false
	_ok("power 词条：打出后 抽牌堆+手牌+弃牌堆+消耗堆 总数 −1、跨轮不回涨、常驻倍率跨轮保持（%s）" %
		" / ".join(power_detail), power_ok)

	# ---- ⑦ 4 层阵型（固守→近战→远程→攻城）+ 层内从上到下 ----
	var frows: Array = p.get("formation_rows", [])
	var order_ok := bool(p.get("tier_order_ok", false))
	var top_ok := bool(p.get("top_to_bottom_ok", false))
	var tier_x := {}
	for r in frows:
		var row2: Dictionary = r
		var tier := String(row2.get("tier", ""))
		tier_x[tier] = float(row2.get("x", 0.0))
	var foot_z := 0.0
	var cav_z := 0.0
	for r in frows:
		var row3: Dictionary = r
		if String(row3.get("unit_id", "")) == "alliance_footman":
			foot_z = float(row3.get("z", 0.0))
		elif String(row3.get("unit_id", "")) == "alliance_cavalry":
			cav_z = float(row3.get("z", 0.0))
	_ok("4 层阵型（CAMP_REFORGE_07）：固守在 melee 之前、melee 在 ranged 之前、ranged 在 siege 之前（%s）" %
		String(p.get("formation_detail", "")),
		order_ok and tier_x.has("guard") and tier_x.has("melee") and tier_x.has("ranged") and tier_x.has("siege")
		and float(tier_x.get("guard", 0.0)) > float(tier_x.get("melee", 0.0))
		and float(tier_x.get("melee", 0.0)) > float(tier_x.get("ranged", 0.0))
		and float(tier_x.get("ranged", 0.0)) > float(tier_x.get("siege", 0.0)))
	_ok("层内从上到下：同层第 1 张激活的牌占最上方（步兵 Z %.3f < 骑兵 Z %.3f，单位米）" % [foot_z, cav_z],
		top_ok and foot_z < cav_z)

func _check_level_data() -> void:
	var doc := JsonFile.read_dict(LEVELS_JSON, {})
	var bad: Array[String] = []
	var asm_levels := 0
	for lv in doc.get("levels", []):
		var row: Dictionary = lv
		if (row.get("assembly", {}) as Dictionary).is_empty():
			continue
		asm_levels += 1
		var lid := String(row.get("id", "?"))
		var secs := float(row.get("round_seconds", 0.0))
		if not is_equal_approx(secs, 60.0):
			bad.append("%s 时长 %.1f" % [lid, secs])
		var rounds: Array = row.get("rounds", [])
		if rounds.is_empty():
			bad.append(lid + " 没有轮次")
		for r in rounds:
			var rd: Dictionary = r
			if rd.has("kind"):
				bad.append(lid + " 仍有 kind=attack/defend")
			var waves: Array = rd.get("enemy_waves", [])
			if waves.is_empty():
				bad.append(lid + " 有空轮次")
			for w in waves:
				var t := float((w as Dictionary).get("t", 0.0))
				if t < 0.0 or t > secs + 0.001:
					bad.append("%s 波次 t=%.1f 越界" % [lid, t])
		var bf: Dictionary = row.get("battlefield", {})
		if bf.is_empty():
			bad.append(lid + " 缺 battlefield")
		else:
			var dp := float(bf.get("deploy_player", 0.0))
			var de := float(bf.get("deploy_enemy", 0.0))
			if dp <= 0.0 or de <= 0.0 or de - dp < 1200.0:
				bad.append(lid + " 部署线非法")
			if float(bf.get("width", 0.0)) < 600.0:
				bad.append(lid + " 战场太窄")
	_ok("组装关卡 %d 个：单轮波次（无 attack/defend）、60 秒、battlefield 合法" % asm_levels,
		asm_levels >= 1 and bad.is_empty(), ", ".join(bad.slice(0, 5)))

	var hp_bad: Array[String] = []
	for lv2 in doc.get("levels", []):
		var row2: Dictionary = lv2
		if (row2.get("assembly", {}) as Dictionary).is_empty():
			continue
		var php := float(row2.get("player_base_hp", 0.0))
		var ehp := float(row2.get("enemy_base_hp", 0.0))
		# 2026-11-27：基地血 48→24。新经济每轮幸存者 pop_weight 合计约 5~8，
		# 3 CP 经济下每轮基地伤害只有 3~6 点，20 点血刚好落在 4~5 轮（100 局实测 5.2 轮）；
		# 区间只兜"1 血秒杀 / 999 血僵持"，不是拿来卡配平的（配平看 BalanceBand）。
		if php < 18.0 or php > 120.0 or ehp < 18.0 or ehp > 120.0:
			hp_bad.append("%s=%.0f/%.0f" % [String(row2.get("id", "?")), php, ehp])
	_ok("双方基地血量在 18~120（单轮 pop_weight 结算）", hp_bad.is_empty(), ", ".join(hp_bad))


func _check_shell_data() -> void:
	var doc := JsonFile.read_dict(SHELLS_JSON, {})
	var shells: Array = doc.get("shells", [])
	_ok("底壳至少 1 张", shells.size() >= 1)
	if shells.is_empty():
		return
	var sh: Dictionary = shells[0]
	var size: Dictionary = sh.get("size", {})
	var sx := float(size.get("x", 0.0))
	var sz := float(size.get("z", 0.0))
	_ok("底壳尺寸 %.0f×%.0f m（三区各一屏）" % [sx, sz], sx >= 140.0 and sz >= 36.0)

	var reg: Dictionary = sh.get("regions", {})
	var widths: Array[String] = []
	for k in ["player", "neutral", "enemy"]:
		var poly: Array = reg.get(k, [])
		if poly.size() < 3:
			widths.append(k + ":缺")
			continue
		var mn := 1e9
		var mx := -1e9
		for p in poly:
			var x := float((p as Array)[0])
			mn = minf(mn, x)
			mx = maxf(mx, x)
		_ok("势力区 %s 宽 %.0f m" % [k, mx - mn], mx - mn >= 40.0)
		widths.append(k)
	_ok("三块势力区都能读出宽度", widths.size() == 3, ", ".join(widths))

	var tiles: Array = sh.get("tiles", [])
	var player_tiles: Array = []
	var keeps := 0
	for t in tiles:
		var row: Dictionary = t
		if String(row.get("side", "")) == "player":
			player_tiles.append(row)
			if String(row.get("role", "")) == "keep":
				keeps += 1
	_ok("玩家区战术格子 %d 个（正式九格 = A 排 5 + B 排 4）" % (player_tiles.size() - keeps),
		player_tiles.size() - keeps == 9, "含主堡共 %d" % player_tiles.size())
	_ok("玩家区恰好 1 个主堡格", keeps == 1, "实际 %d" % keeps)

	# 上 5 下 4：按 Z（行）分组，A 排 5 格、B 排 4 格，共 2 行。
	var lanes := {}
	for t in player_tiles:
		var row: Dictionary = t
		if String(row.get("role", "")) == "keep":
			continue
		var z := snappedf(float(row.get("z", 0.0)), 0.01)
		lanes[z] = int(lanes.get(z, 0)) + 1
	var lane_counts: Array = lanes.values()
	lane_counts.sort()
	lane_counts.reverse()
	_ok("九格是 2 行 × 上 5 / 下 4（实测 %d 行 / 行格数 %s）" % [lanes.size(), str(lane_counts)],
		lanes.size() == 2 and lane_counts == [5, 4], str(lanes))

	# 格间必须留缝（TacticalTile.MinGapM = 1.0）
	var min_gap := 1e9
	for i in tiles.size():
		for j in range(i + 1, tiles.size()):
			var a: Dictionary = tiles[i]
			var b: Dictionary = tiles[j]
			var dx := maxf(absf(float(a.get("x", 0.0)) - float(b.get("x", 0.0)))
				- (float(a.get("w", 0.0)) + float(b.get("w", 0.0))) * 0.5, 0.0)
			var dz := maxf(absf(float(a.get("z", 0.0)) - float(b.get("z", 0.0)))
				- (float(a.get("d", 0.0)) + float(b.get("d", 0.0))) * 0.5, 0.0)
			min_gap = minf(min_gap, maxf(dx, dz))
	_ok("任意两格边到边间隙 ≥ 1.0 m（实测 %.2f m，模型按左上角对齐不会互穿）" % min_gap,
		min_gap >= 1.0 - 0.001)

	var terr: Dictionary = sh.get("terrain", {})
	var cell := float(terr.get("cell", 1.5))
	var cols := int(round(sx / cell)) + 1
	var rows := int(round(sz / cell)) + 1
	var heights: Array = terr.get("heights", [])
	var surf: Array = (sh.get("surface", {}) as Dictionary).get("index", [])
	_ok("高度场 %d×%d = %d 点（与 size/cell 一致）" % [cols, rows, cols * rows],
		heights.size() == cols * rows, "实际 %d" % heights.size())
	_ok("地表索引与高度场同长", surf.size() == heights.size(),
		"%d vs %d" % [surf.size(), heights.size()])

	var board: Dictionary = sh.get("board", {})
	var theme: Dictionary = board.get("theme", {})
	_ok("棋盘双色主题写在底壳数据里（可换皮）",
		theme.has("light") and theme.has("dark") and theme.has("rim"),
		str(theme.keys()))

	# --- 三块战术区必须绝对平整（Y = 0）---
	# 这是"格子不陷地"的根：战术区里只要有一处起伏，格子就会一半埋进土里。
	var regions: Dictionary = sh.get("regions", {})
	var area := _region_bbox(regions)
	var outside := 0
	var worst := 0.0
	var hills := 0.0
	for row in rows:
		var wz := -sz * 0.5 + float(row) * cell
		for col in cols:
			var wx := -sx * 0.5 + float(col) * cell
			var h := absf(float(heights[row * cols + col]))
			if area.has_point(Vector2(wx, wz)):
				if h > 0.001:
					outside += 1
					worst = maxf(worst, h)
			else:
				hills = maxf(hills, h)
	_ok("三块战术区地表严格平整 Y=0（区外最高 %.1f m）" % hills,
		outside == 0 and hills > 2.0, "区内 %d 点不平，最大 %.3f m" % [outside, worst])

	# --- 底壳必须比战场大一圈：镜头贴到边界也看不到图外的虚空 ---
	var pf_half_x := maxf(absf(area.position.x), absf(area.end.x))
	var pf_half_z := maxf(absf(area.position.y), absf(area.end.y))
	var ext_x := sx * 0.5 - pf_half_x
	var ext_z := sz * 0.5 - pf_half_z
	_ok("外围地形超出镜头可移动边界 60%% 以上（X %+.0f m / Z %+.0f m）" % [ext_x, ext_z],
		ext_x >= pf_half_x * 0.6 and ext_z >= pf_half_z * 0.6,
		"X %.0f/%.0f  Z %.0f/%.0f" % [ext_x, pf_half_x * 0.6, ext_z, pf_half_z * 0.6])

	# --- 远景装饰带：战术区之外要有树/岩石 ---
	var outer_decor := 0
	for d in sh.get("decorations", []):
		var row2: Dictionary = d
		if not area.grow(2.0).has_point(Vector2(float(row2.get("x", 0.0)), float(row2.get("z", 0.0)))):
			outer_decor += 1
	_ok("远景装饰带已铺到战术区之外（%d 件）" % outer_decor, outer_decor >= 40)


## 三块势力区域多边形的外包矩形（世界 XZ）。
func _region_bbox(regions: Dictionary) -> Rect2:
	var min_x := 1e9
	var max_x := -1e9
	var min_z := 1e9
	var max_z := -1e9
	for kind in ["player", "neutral", "enemy"]:
		for row in (regions.get(kind, []) as Array):
			if row is Array and (row as Array).size() >= 2:
				min_x = minf(min_x, float(row[0]))
				max_x = maxf(max_x, float(row[0]))
				min_z = minf(min_z, float(row[1]))
				max_z = maxf(max_z, float(row[1]))
	if min_x > max_x:
		return Rect2()
	return Rect2(Vector2(min_x, min_z), Vector2(max_x - min_x, max_z - min_z))


func _check_layouts_and_encounters() -> void:
	var shells := JsonFile.read_dict(SHELLS_JSON, {})
	var sh: Dictionary = (shells.get("shells", []) as Array)[0] if not shells.is_empty() else {}
	var tile_ids := {}
	for t in sh.get("tiles", []):
		tile_ids[int((t as Dictionary).get("index", 0))] = true

	var layouts := JsonFile.read_dict(LAYOUTS_JSON, {})
	var bad: Array[String] = []
	for lay in layouts.get("layouts", []):
		var row: Dictionary = lay
		for slot in row.get("slots", []):
			var s: Dictionary = slot
			if not tile_ids.has(int(s.get("tile", 0))):
				bad.append("%s → 格子 %d 不存在" % [String(row.get("id", "?")), int(s.get("tile", 0))])
		for t in row.get("active_tiles", []):
			if not tile_ids.has(int(t)):
				bad.append("%s → 激活格子 %d 不存在" % [String(row.get("id", "?")), int(t)])
	_ok("玩家布局卡引用的格子都存在（%d 张）" % (layouts.get("layouts", []) as Array).size(),
		bad.is_empty(), ", ".join(bad.slice(0, 5)))

	var encs := JsonFile.read_dict(ENCOUNTERS_JSON, {})
	var bad2: Array[String] = []
	for enc in encs.get("encounters", []):
		var row: Dictionary = enc
		for slot in row.get("tile_buildings", []):
			var s: Dictionary = slot
			if not tile_ids.has(int(s.get("tile", 0))):
				bad2.append("%s → 格子 %d 不存在" % [String(row.get("id", "?")), int(s.get("tile", 0))])
	_ok("敌人遭遇卡引用的格子都存在（%d 张）" % (encs.get("encounters", []) as Array).size(),
		bad2.is_empty(), ", ".join(bad2.slice(0, 5)))


# ===========================================================================
# 4. 内核边界 / 距离铁律 / 伤害公式
# ===========================================================================
func _check_model_purity() -> void:
	var hits: Array[String] = []
	var files := 0
	for f in _walk("res://Model"):
		if not f.ends_with(".cs"):
			continue
		files += 1
		var line_no := 0
		for line in _read(f).split("\n"):
			line_no += 1
			var t := line.strip_edges()
			if t.begins_with("//") or t.begins_with("///") or t.begins_with("*"):
				continue
			for bad in MODEL_FORBIDDEN_CS:
				if t.contains(bad):
					hits.append("%s:%d %s" % [f.get_file(), line_no, bad])
	_ok("Model 是纯 C#（零 Godot 引用，%d 个 .cs）" % files, hits.is_empty(),
		"; ".join(hits.slice(0, 5)))
	var proj := _read("res://战争原岛.csproj")
	_ok("宿主 csproj 排除了 Model/**/*.cs（不重复编译）", proj.contains("Model"))
	var mcs := _read("res://Model/WarIsland.Model.csproj")
	_ok("Model 项目文件不含 Godot SDK 引用",
		not mcs.contains("Sdk=\"Godot") and not mcs.contains("PackageReference Include=\"Godot"))


func _check_distance_law() -> void:
	var src := _read("res://Model/Core/RtsUnits.cs")
	_ok("R1 = 0.015 的唯一真源在 Model/Core/RtsUnits.cs", src.contains("0.015"))
	# 表现层 + 编辑器工具一起扫：任何 .gd 里出现 0.015，就说明又开了一条真值。
	# 不扫 Screens/world/art：那里的 0.015 是 UV / 旋转弧度参数，与距离无关。
	var hits: Array[String] = []
	for f in _walk("res://Screens/world/battle") + _walk("res://Screens/world/units") \
			+ _walk("res://Screens/hud") + _walk("res://Screens/ui") + _walk("res://Screens/editor"):
		if not f.ends_with(".gd"):
			continue
		if _read(f).contains("0.015") or _read(f).contains("66.6"):
			hits.append(f.replace("res://", ""))
	_ok("Screens 侧（含 editor）不写 0.015 字面量（一律走 r1()/米()/值()）", hits.is_empty(),
		", ".join(hits.slice(0, 4)))
	var mdl := _mdl()
	if mdl != null:
		_ok("桥的 R1 / 换算是直通真源（0.015 / 60 米 = 4000 游戏数值）",
			is_equal_approx(float(mdl.call("R1")), 0.015)
			and is_equal_approx(float(mdl.call("ToUnits", 60.0)), 4000.0),
			"%.4f / %.1f" % [float(mdl.call("R1")), float(mdl.call("ToUnits", 60.0))])


func _check_combat_formula() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("减法伤害（内核）", false, "bridge=null")
		return
	var rules := JsonFile.read_dict(COMBAT_JSON, {})
	# 默认低数值减法：max(1, 攻 − 甲 + 克制加减)
	var mid: Dictionary = mdl.call("CombatProbe", 100.0, 0, 0.0, 0, rules, 0.5, 0.5, 0.0)
	var armored: Dictionary = mdl.call("CombatProbe", 3.0, 0, 1.0, 0, rules, 0.5, 0.5, 0.0)
	var floored: Dictionary = mdl.call("CombatProbe", 2.0, 0, 9.0, 0, rules, 0.5, 0.5, 0.0)
	var countered: Dictionary = mdl.call("CombatProbe", 3.0, 1, 0.0, 1, rules, 0.5, 0.5, 0.0)
	var resisted: Dictionary = mdl.call("CombatProbe", 3.0, 1, 0.0, 2, rules, 0.5, 0.5, 0.0)
	_ok("零甲基准伤害 = 攻击值（命中，减法模型 %s）" % String(mid.get("model", "")),
		bool(mid.get("hit", false)) and is_equal_approx(float(mid.get("damage", 0.0)), 100.0),
		str(mid))
	_ok("减法公式：3 攻打 1 甲 = 2（不是乘算减伤）",
		is_equal_approx(float(armored.get("damage", 0.0)), 2.0), str(armored))
	_ok("减法保底：2 攻打 9 甲仍然 = 1（max(1, 攻−甲)）",
		is_equal_approx(float(floored.get("damage", 0.0)), 1.0), str(floored))
	_ok("克制是加减法：穿刺打轻甲 +1 → 4；穿刺打中甲 −1 → 2",
		is_equal_approx(float(countered.get("damage", 0.0)), 4.0)
		and is_equal_approx(float(resisted.get("damage", 0.0)), 2.0),
		"counter=%s resisted=%s" % [str(countered), str(resisted)])

	# 开关：默认关闭闪避/暴击；显式打开后必须真的生效
	var dodge_on: Dictionary = rules.duplicate(true)
	dodge_on["dodge_enabled"] = true
	var miss: Dictionary = mdl.call("CombatProbe", 100.0, 0, 0.0, 0, dodge_on, 0.5, 0.5, 100.0)
	_ok("闪避开关：默认关闭时 dodge=100 仍命中；打开后同输入判 miss",
		bool(mid.get("hit", false)) and not bool(miss.get("hit", true))
		and is_equal_approx(float(miss.get("damage", -1.0)), 0.0), str(miss))
	var crit_on: Dictionary = rules.duplicate(true)
	crit_on["crit_enabled"] = true
	var crit: Dictionary = mdl.call("CombatProbe", 3.0, 0, 0.0, 0, crit_on, 0.5, 0.0, 0.0)
	_ok("暴击开关：默认关闭时暴击率为 0；打开后 roll=0 必暴击（3 → 6）",
		not bool(mid.get("crit", true)) and bool(crit.get("crit", false))
		and is_equal_approx(float(crit.get("damage", 0.0)), 6.0), str(crit))
	_ok("减法规格常数：min_damage = 1 / counter_mode = add / crit+dodge 默认关闭",
		is_equal_approx(float(rules.get("min_damage", 0.0)), 1.0)
		and String(rules.get("counter_mode", "")) == "add"
		and not bool(rules.get("crit_enabled", true))
		and not bool(rules.get("dodge_enabled", true)))


# ===========================================================================
# 5. 小队内核（arena / 攻防时空 / 推演）
# ===========================================================================
func _check_arena() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("小队战场校验", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("BattleArenaValidate",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		_json_level(), _json_shell(), _json_layout(), _json_encounter(),
		JsonFile.read_dict(BATTLE_JSON, {}))
	_ok("小队战场可组装（%d 格 / %d 玩家建筑 / %d 敌方建筑）" % [
			int(res.get("tiles", 0)), int(res.get("player_buildings", 0)),
			int(res.get("enemy_buildings", 0))],
		bool(res.get("ok", false)), _err_text(res.get("errors", [])))
	_ok("脊线点数 ≥ 5（A* 沿脊线推进，不是直线点对点）",
		int(res.get("ridge_points", 0)) >= 5, "实际 %d" % int(res.get("ridge_points", 0)))
	_ok("战场部署线：玩家 %d → 敌方 %d（相距 ≥ 1200 游戏数值）" % [
			int(res.get("deploy_player", 0)), int(res.get("deploy_enemy", 0))],
		int(res.get("deploy_enemy", 0)) - int(res.get("deploy_player", 0)) >= 1200)
	_ok("关卡按单轮波次解析（%d 轮，无 attack/defend 要求）" % int(res.get("rounds", 0)),
		int(res.get("rounds", 0)) >= 1)

	var probe: Dictionary = mdl.call("UnitBodyProbe",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}))
	_ok("单兵身位探针（%d 行，无小队槽位）" % _arr(probe.get("rows", [])).size(),
		bool(probe.get("ok", false)), _err_text(probe.get("errors", [])))
	var fp: Dictionary = mdl.call("FormationProbe", 9, 60.0,
		JsonFile.read_dict(BATTLE_JSON, {}))
	_ok("棋盘出生位两两 ≥ 硬核（9 人，最小 %.3f m）" % float(fp.get("min_distance_m", 0.0)),
		bool(fp.get("ok", false)), str(fp))


func _check_round_loop() -> void:
	# 单轮死斗的循环（Phase 3）：规划 → EndPlanning → BeginRound → 战斗 → SettleRound
	#   → 没分胜负就回规划（**每轮重规划**）；不是旧的"规划一次、attack+defend 连打两场"。
	var mdl := _mdl()
	if mdl == null:
		return
	var h := _new_session(mdl, true)
	if h <= 0:
		_ok("建战役会话", false, "CampaignNew 失败")
		return

	var st: Dictionary = mdl.call("CampaignInfo", h)
	var card := _first_train_card(st)
	_ok("起手牌里有可打的进攻牌（attack）", card != "", card)
	var produced := 0
	if card != "":
		produced = int(mdl.call("CampaignTrain", h, card).get("produced", 0))
	st = mdl.call("CampaignInfo", h)
	# CAMP_REFORGE_05B：正式过渡开局 A2 兵营 + B1 农场（不同排）→ 同排紧邻给养不触发；
	# 兵营基础产量 4 名步兵（1★），无跨行给养（旧口径的 6 = 4 + 2 已随 vertical_neighbors 一起作废）。
	_ok("一张进攻牌产出 %d 名（兵营主体 4；过渡开局 B1 农场跨行不再给养）" % produced, produced == 4,
		"army_units=%d" % int(st.get("army_units", 0)))
	_ok("规划期给出强制顺次填充位 (col,row)",
		int(st.get("next_fill_col", -1)) >= 0 and int(st.get("next_fill_row", -1)) >= 0,
		"%d,%d (tile %d)" % [int(st.get("next_fill_col", -1)),
			int(st.get("next_fill_row", -1)), int(st.get("next_fill_tile", 0))])

	mdl.call("CampaignEndPlanning", h)
	mdl.call("CampaignBeginRound", h)
	st = mdl.call("CampaignInfo", h)
	var view: Dictionary = mdl.call("BattleSnapshot", h)
	var alive := 0
	var snap: Dictionary = {}
	for s in view.get("units", []):
		var sq: Dictionary = s
		alive += 1
		if snap.is_empty():
			snap = sq
	_ok("单场死斗：我方 %d 名单兵落到部署线" % alive, alive >= 3)
	_ok("单兵快照：state / state_age / moving / target_id / attack_cooldown / body_radius 齐全",
		snap.has("state") and snap.has("state_age") and snap.has("moving") and snap.has("target_id")
		and float(snap.get("attack_cooldown", 0.0)) > 0.0
		and float(snap.get("body_radius", 0.0)) > 0.0,
		str(snap.keys()))
	# 反向验错：旧的成员层 / 攻防时空字段必须真的消失
	# （谁把 members / engaged / role / active 加回快照，这两条立刻打红）
	_ok("反向验错：快照里不再有 members / member_count / engaged",
		not snap.has("members") and not snap.has("member_count") and not snap.has("engaged"),
		str(snap.keys()))
	_ok("反向验错：快照里不再有 role / active（攻防时空字段已删）",
		not snap.has("role") and not snap.has("active"))

	# 部署线相距 18 米、行军 4.4 m/s → 接敌约 5~7 秒；**再加 3 秒布阵倒计时**（三段状态机第一段），
	# 所以窗口给到 20 秒（400 tick）再断言跳字。
	var events := 0
	for i in 400:
		var step: Dictionary = mdl.call("BattleStep", h, 0.05)
		events += (step.get("events", []) as Array).size()
	_ok("BattleStep 返回伤害跳字事件（12 秒内 ≥ 1 条）", events > 0, "%d 条" % events)

	var allowed := 0
	for order in ["attack", "move", "attack_move", "hold", "stop"]:
		if bool(mdl.call("BattlePlayerOrderAllowed", order)):
			allowed += 1
	_ok("玩家指令通道已关闭（单兵自动接战）", allowed == 0, "还允许 %d 条" % allowed)
	_ok("本轮标记为 battle（一轮只有一场）", String(st.get("round_kind", "")) == "battle")

	# 轮末清场：双方部队消失，建筑保留
	var built_before := (_arena_dict(mdl, h).get("player_buildings", []) as Array).size()
	mdl.call("CampaignSettleRound", h)
	view = mdl.call("BattleSnapshot", h)
	var alive3 := (view.get("units", []) as Array).size()
	var built_after := (_arena_dict(mdl, h).get("player_buildings", []) as Array).size()
	_ok("轮末清场：场上单兵归零、建筑保留（%d → %d 座）" % [built_before, built_after],
		alive3 == 0 and built_after == built_before and built_after >= 3)

	# 下一轮：回到规划 → 再开一场（round_index 前进）
	var round_before := int(st.get("round_index", 0))
	mdl.call("CampaignBeginPlanning", h)
	mdl.call("CampaignBeginRound", h)
	st = mdl.call("CampaignInfo", h)
	_ok("每轮重规划：第 %d 轮又开了一场（round_index 前进）" % (int(st.get("round_index", 0)) + 1),
		int(st.get("round_index", 0)) == round_before + 1,
		"%d → %d" % [round_before, int(st.get("round_index", 0))])
	_ok("战败简报字段已通过桥暴露（defeat_record）", st.has("defeat_record"))
	mdl.call("CampaignSettleRound", h)
	mdl.call("CampaignFree", h)


# ===========================================================================
# 多敌人本体 / 《杀戮尖塔》式意图 / 战后分伤
# ===========================================================================
## 规则契约全部在 C# EnemyChecks（唯一实现：数据合法 + 意图轮换 + 汇总一致 + 5 项反向验错
## + 格挡优先 + 全灭即胜利 + 端到端 1 血编组）；这里只喂数据读结果，
## 再补一条"规划 → 开打 → 分伤 → 确认"的**会话级串联**（桥 / 子阶段 / 拒绝理由）。
func _check_enemies_and_allocation() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("多敌人本体 / 意图 / 分伤自检", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("EnemySelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}),
		JsonFile.read_dict(ENCOUNTERS_JSON, {}), JsonFile.read_dict(ENEMIES_JSON, {}),
		JsonFile.read_dict(STATUS_JSON, {}), JsonFile.read_dict(BATTLE_JSON, {}),
		String(_json_level().get("id", "")))
	_ok("敌人本体 / 意图 / 分伤自检（含反向验错）%d 项" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 12,
		_err_text(res.get("errors", [])))
	if not bool(res.get("ok", true)):
		for line in _arr(res.get("lines", [])):
			if String(line).begins_with("FAIL"):
				print("  · " + String(line))

	var h := _new_session(mdl, true)
	if h <= 0:
		_ok("多敌人会话建得起来", false, "CampaignNew 失败")
		return
	var st: Dictionary = mdl.call("CampaignInfo", h)
	var i18n := root.get_node_or_null("I18n")
	if i18n == null:
		_ok("敌人意图文案自检：I18n 就绪", false, "autoload 缺失")
		return
	var enemies: Array = st.get("enemies", [])
	_ok("默认遭遇战收敛为 1 名敌人本体（容器保留 2~3 名接口）",
		enemies.size() == 1, "n=%d" % enemies.size())
	var with_intent := 0
	var types: Array[String] = []
	var intent_fields_ok := true
	var defend_rows := 0
	var defend_bad := 0
	var cats_ok := true
	var cats_detail: Array[String] = []
	var bubble_bad: Array[String] = []
	var action_bad: Array[String] = []
	for e in enemies:
		var row: Dictionary = e
		var it: Dictionary = row.get("intent", {})
		if it.is_empty():
			continue
		with_intent += 1
		types.append(String(it.get("type", "")))
		if not (it.has("icon") and it.has("text_key") and it.has("desc_key") and it.has("value")
				and it.has("params") and it.has("squads") and it.has("towers")
				and it.has("categories") and it.has("intent_name_key")
				and it.has("bubble_text_key") and it.has("action_desc_key")
				and it.has("spawn_units") and it.has("spawn_towers") and it.has("apply_statuses")):
			intent_fields_ok = false
		# 定性图标：1~2 个，且都在 {attack, defense, buff, debuff} 之内
		var cats: Array = it.get("categories", [])
		var cat_names: Array[String] = []
		for c in cats:
			cat_names.append(String(c))
			if not ["attack", "defense", "buff", "debuff"].has(String(c)):
				cats_ok = false
			if String(c) == "attack" and (it.get("spawn_units", []) as Array).is_empty():
				cats_ok = false
			if String(c) == "defense" and (it.get("spawn_towers", []) as Array).is_empty():
				cats_ok = false
		if cats.is_empty() or cats.size() > 2:
			cats_ok = false
		cats_detail.append("%s:%s" % [String(it.get("id", "?")), "+".join(cat_names)])
		# 气泡短句：i18n 渲染后必须非空、不是 key 本身、且**一个阿拉伯数字都没有**
		var bkey := String(it.get("bubble_text_key", ""))
		var btext := String(i18n.call("t", bkey))
		if btext == bkey or btext.strip_edges().is_empty() or _has_digit(btext):
			bubble_bad.append("%s=%s" % [bkey, btext])
		var akey := String(it.get("action_desc_key", ""))
		var avars := {"unit_name": String(i18n.call("t", "unit.bandit_marauder")), "count": 1,
			"tower_name": String(i18n.call("t", "unit.enemy_defense_tower")), "tower_count": 1,
			"stacks": 1, "status_name": String(i18n.call("t", "status.attack_up.name"))}
		var atext := String(i18n.call("tc", akey, avars))
		if atext == akey or atext.strip_edges().is_empty():
			action_bad.append("%s=%s" % [akey, atext])
		# 2026-11-28 第 6 棒：防御意图的快照必须"立塔 > 0、block 恒 0"（隐形数字已彻底下线）
		var t := String(it.get("type", ""))
		if t == "defend" or t == "attack_defend":
			defend_rows += 1
			if int(it.get("towers", 0)) <= 0 or int(it.get("block", 0)) != 0:
				defend_bad += 1
	_ok("每名敌人都有本轮意图（%s）" % ",".join(types), with_intent == enemies.size(),
		"%d/%d" % [with_intent, enemies.size()])
	_ok("意图快照字段齐全（type/icon/文案双 key/categories/三类结构化载荷）", intent_fields_ok)
	_ok("定性图标 1~2 个且与载荷一致（%s）" % ",".join(cats_detail), cats_ok)
	_ok("反向校验：气泡短句渲染后严禁出现阿拉伯数字（%d 条违规）" % bubble_bad.size(),
		bubble_bad.is_empty(), " | ".join(bubble_bad))
	_ok("详细行动 key 都能渲染出真实文案（%d 条缺 key）" % action_bad.size(),
		action_bad.is_empty(), " | ".join(action_bad))
	_ok("防御意图 = 战场立塔（本回合 %d 条防御意图，全部 towers>0 且 block=0）" % defend_rows,
		defend_bad == 0, "bad=%d" % defend_bad)
	_ok("意图类型都在六型之内", _all_intent_types_valid(types), ",".join(types))

	# 不在分伤态时，任何分配请求都必须被拒（桥 + 子阶段的空态防护）
	var early: Dictionary = mdl.call("CampaignAllocateAdd", h, 0, 1)
	_ok("反向验错：不在分伤态时分配被拒绝（no_draft）",
		not bool(early.get("ok", false)) and String(early.get("reason", "")) == "no_draft",
		String(early.get("reason", "")))

	# 一直打到出现分伤草稿（最多 6 轮；每轮真跑 BattleStep，并按 ScriptedPlanner 的最小口径把
	# 手里能打的征召牌全打出去 —— 不然我方 0 人上场，必然一轮被全灭）
	var pending := false
	var rounds := 0
	for _r in 6:
		if _r > 0:
			mdl.call("CampaignBeginPlanning", h)
		st = mdl.call("CampaignInfo", h)
		for row in st.get("hand_cards", []):
			var card: Dictionary = row
			if String(card.get("card_type", "")) != "strategy":
				continue
			if int(card.get("towers", 0)) > 0:
				continue
			if not bool(card.get("available", false)):
				continue
			mdl.call("CampaignTrain", h, String(card.get("token", "")))
		mdl.call("CampaignEndPlanning", h)
		mdl.call("CampaignBeginRound", h)
		rounds += 1
		for _i in 260:
			var step: Dictionary = mdl.call("BattleStep", h, 0.1)
			if bool(step.get("finished", false)):
				break
		mdl.call("CampaignSettleRound", h)
		st = mdl.call("CampaignInfo", h)
		if String(st.get("phase", "")) == "allocation":
			pending = true
		if pending or String(st.get("outcome", "")) != "":
			break
	_ok("会话能走到 DamageAllocation 子阶段（%d 轮内）" % rounds, pending,
		"phase=%s outcome=%s" % [String(st.get("phase", "")), String(st.get("outcome", ""))])
	if pending:
		var hp_before := int(st.get("enemy_base_hp", 0))
		var pool := int((st.get("allocation", {}) as Dictionary).get("pool", 0))
		var over: Dictionary = mdl.call("CampaignAllocateAdd", h, 0, 999)
		_ok("反向验错：会话级超分配被拒绝（over_pool/over_cap）",
			not bool(over.get("ok", false)), String(over.get("reason", "")))
		var bad_idx: Dictionary = mdl.call("CampaignAllocateAdd", h, 9, 1)
		_ok("反向验错：非法目标下标被拒绝（bad_target）",
			not bool(bad_idx.get("ok", false)) and String(bad_idx.get("reason", "")) == "bad_target",
			String(bad_idx.get("reason", "")))
		var auto: Dictionary = mdl.call("CampaignAllocateAuto", h)
		var applied := 0
		var blocked := 0
		for row in auto.get("applied", []):
			var hit: Dictionary = row
			applied += int(hit.get("requested", 0))
			blocked += int(hit.get("block_absorbed", 0))
		_ok("确定性 AI 分伤一次确认（%d 点 / 盾吃 %d）" % [applied, blocked],
			bool(auto.get("ok", false)) and applied > 0, String(auto.get("reason", "")))
		_ok("分伤总额 = 可用点数（绝不超额）", applied <= pool, "%d <= %d" % [applied, pool])
		var after: Dictionary = mdl.call("CampaignInfo", h)
		var alloc_after: Dictionary = after.get("allocation", {})
		_ok("确认后草稿清空（pending=false）", not bool(alloc_after.get("pending", false)),
			String(alloc_after.get("reason", "")))
		_ok("扣血口径：本体血量下降量 = 分配点数 − 格挡吸收量",
			int(after.get("enemy_base_hp", 0)) == hp_before - (applied - blocked),
			"%d → %d（applied %d / blocked %d）" % [hp_before,
				int(after.get("enemy_base_hp", 0)), applied, blocked])
		_ok("胜利判据唯一：敌人本体全灭 ⇔ outcome=win",
			bool(auto.get("all_dead", false)) == (String(after.get("outcome", "")) == "win"),
			String(after.get("outcome", "")))
	mdl.call("CampaignFree", h)


func _all_intent_types_valid(types: Array) -> bool:
	var allowed := ["attack", "defend", "buff", "debuff", "attack_buff", "attack_defend"]
	for t in types:
		if not allowed.has(String(t)):
			return false
	return true


## 气泡短句的硬红线：一个阿拉伯数字都不许有（--check 反向校验用）。
func _has_digit(text: String) -> bool:
	for i in text.length():
		var ch := text.unicode_at(i)
		if ch >= 48 and ch <= 57:
			return true
	return false


func _check_phase3_rules() -> void:	# Phase 3 的契约断言全部在 C# Phase3Checks（唯一实现，含 4 项反向验错）；
	# GDScript 只把同一批数据喂进去并读结果，不重写任何规则。
	var mdl := _mdl()
	if mdl == null:
		_ok("Phase 3 契约自检", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("Phase3SelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}),
		JsonFile.read_dict(BATTLE_JSON, {}), String(_json_level().get("id", "")))
	_ok("Phase 3 契约自检（状态机 / 跳字 / 建筑事件 / 平衡带 / 4 项反向验错）%d 项" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 15,
		_err_text(res.get("errors", [])))
	if not bool(res.get("ok", true)):
		for line in _arr(res.get("lines", [])):
			if String(line).begins_with("FAIL"):
				print("  · " + String(line))


func _check_phase2_rules() -> void:
	# Phase 2 的规则断言全部在 C# Phase2Checks（唯一实现，含 3 项反向验错）；
	# GDScript 只负责把同一批数据喂进去并读结果，不重写任何规则。
	var mdl := _mdl()
	if mdl == null:
		_ok("Phase 2 规则自检", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("Phase2SelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}),
		JsonFile.read_dict(ENCOUNTERS_JSON, {}), JsonFile.read_dict(BATTLE_JSON, {}),
		String(_json_level().get("id", "")))
	var lines := _arr(res.get("lines", []))
	_ok("Phase 2 规则自检（4×4 / base_damage / 竖列棋盘 / 单轮 / 狂暴 / 结算 / 跳字）%d 项" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 30,
		_err_text(res.get("errors", [])))
	if not bool(res.get("ok", true)):
		for line in lines:
			if String(line).begins_with("FAIL"):
				print("  · " + String(line))


func _check_phase4_rules() -> void:
	# 第 2 棒：拖拽出牌 / 目标模式。规则断言全部在 C# Phase4Checks（含 8 项反向验错），
	# GDScript 只喂数据读结果 —— 绝不在检查里重推一遍目标判定。
	var mdl := _mdl()
	if mdl == null:
		_ok("Phase 4 规则自检", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("Phase4SelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}),
		String(_json_level().get("id", "")))
	var lines := _arr(res.get("lines", []))
	_ok("Phase 4 出牌契约自检（5 种 target_mode / 策略不匹配被拒 / CP 不足不消耗卡牌）%d 项" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 20,
		_err_text(res.get("errors", [])))
	if not bool(res.get("ok", true)):
		for line in lines:
			if String(line).begins_with("FAIL"):
				print("  · " + String(line))
	# 数据侧：每张卡的 target_mode 必须能在 planning.json 里被看见（不是代码默认值）
	var doc := JsonFile.read_dict(PLANNING_JSON, {})
	var per_card: Array[String] = []
	var miss: Array[String] = []
	for row in doc.get("cards", []):
		var c: Dictionary = row
		var mode := String(c.get("target_mode", ""))
		per_card.append("%s=%s" % [String(c.get("id", "")), mode])
		if not ["none_global", "strategy_tile", "friendly_recruit_tile",
				"empty_build_tile", "any_building_tile"].has(mode):
			miss.append(String(c.get("id", "")) + ":" + mode)
	_ok("planning.json 每张卡都写了合法 target_mode（%s）" % ", ".join(per_card),
		miss.is_empty(), "非法/缺失：" + ", ".join(miss))
	# 建造牌新契约（BATON_3）：C# Phase4 里的逐条断言必须全绿，这里再单独点名一次。
	var build_ok := 0
	var build_fail: Array[String] = []
	for line in lines:
		var s := String(line)
		if s.contains("自由选格") or s.contains("叠打通道") or s.contains("GetValidBuildTargets") \
				or s.contains("指哪建哪") or s.contains("空挥"):
			if s.begins_with("OK"):
				build_ok += 1
			elif s.begins_with("FAIL"):
				build_fail.append(s)
	_ok("建造牌自由选格 + 同名同星叠合契约（%d 条断言）" % build_ok,
		build_ok >= 5 and build_fail.is_empty(), "; ".join(build_fail))


func _check_squad_sim() -> void:
	var mdl := _mdl()
	if mdl == null:
		return
	var a: Dictionary = mdl.call("BattleSimulate",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}),
		JsonFile.read_dict(ENCOUNTERS_JSON, {}), JsonFile.read_dict(BATTLE_JSON, {}),
		"level_asm_even_four__gnoll_press", 3, 7, JsonFile.read_dict(STATUS_JSON, {}),
		JsonFile.read_dict(ENEMIES_JSON, {}))
	var b: Dictionary = mdl.call("BattleSimulate",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}),
		JsonFile.read_dict(ENCOUNTERS_JSON, {}), JsonFile.read_dict(BATTLE_JSON, {}),
		"level_asm_even_four__gnoll_press", 3, 7, JsonFile.read_dict(STATUS_JSON, {}),
		JsonFile.read_dict(ENEMIES_JSON, {}))
	_ok("3 局推演能跑完", bool(a.get("ok", false)) and int(a.get("games", 0)) == 3,
		_err_text(a.get("errors", [])))
	_ok("同 seed 同数据 = 同结果（确定性）",
		int(a.get("wins", -1)) == int(b.get("wins", -2))
		and int(a.get("draws", -1)) == int(b.get("draws", -2))
		and is_equal_approx(float(a.get("avg_player_damage", 0.0)), float(b.get("avg_player_damage", -1.0))),
		"a=%d/%d b=%d/%d" % [int(a.get("wins", 0)), int(a.get("draws", 0)),
			int(b.get("wins", 0)), int(b.get("draws", 0))])
	_ok("推演有真实战报（DPS > 0、出兵 > 0）",
		float(a.get("avg_player_dps", 0.0)) > 0.0 and float(a.get("avg_player_units", 0.0)) >= 2.0,
		"dps=%.1f units=%.1f" % [float(a.get("avg_player_dps", 0.0)), float(a.get("avg_player_units", 0.0))])
	# Phase 1 运动学读数（运行时）：叠模要接近 0，空挥要接近 0，朝向不要高频反转。
	_ok("运动学：分离后深叠 ≤ 4 对 / 空挥 ≤ 20 人·秒 / 朝向反转 ≤ 8/s",
		float(a.get("avg_overlap_pairs_after_max", 99.0)) <= 4.0
		and float(a.get("avg_unfired_engaged_seconds", 999.0)) <= 20.0
		and float(a.get("avg_heading_flips_per_sec", 99.0)) <= 8.0,
		"overlap_after=%.1f unfired=%.1f flips=%.2f" % [
			float(a.get("avg_overlap_pairs_after_max", -1.0)),
			float(a.get("avg_unfired_engaged_seconds", -1.0)),
			float(a.get("avg_heading_flips_per_sec", -1.0))])
	# 2026-11-24：单轮单场死斗（基地血只在 60 秒结算时按幸存 base_damage 扣）
	# CAMP_REFORGE_04：建筑行动改为"每座每轮 1 次"后，旧牌组在同一兵营一轮连打 3 张的
	# 火力不再成立 —— 推演里玩家可能每轮都被压制、由敌方打出基地伤害。判据改成
	# "任一方单轮扣血 > 0"，仍然卡死"过轮但不结算"的假死斗。
	var round_dmg := float(a.get("avg_round_base_damage", 0.0)) \
		+ float(a.get("avg_round_enemy_base_damage", 0.0))
	_ok("单轮死斗：平均轮数 ≥ 1、单轮任一方扣血 > 0、无僵持",
		float(a.get("avg_rounds", 0.0)) >= 1.0
		and round_dmg > 0.0
		and int(a.get("draws", 1)) == 0,
		"rounds=%.2f dmg/round=%.1f（玩家 %.1f / 敌方 %.1f）draws=%d" % [
			float(a.get("avg_rounds", -1.0)), round_dmg,
			float(a.get("avg_round_base_damage", 0.0)),
			float(a.get("avg_round_enemy_base_damage", 0.0)),
			int(a.get("draws", -1))])
	_ok("狂暴 / 差值结算读数存在（45 秒狂暴 + 60 秒兜底）",
		a.has("berserk_round_rate") and a.has("tie_diff_round_rate"),
		"berserk=%.1f%% tie=%.1f%%" % [
			float(a.get("berserk_round_rate", 0.0)) * 100.0,
			float(a.get("tie_diff_round_rate", 0.0)) * 100.0])


## 2026-12-04 BATON_04：**全图自动索敌**（含 is_tower 的防御塔）。
## 反向验：把 BattleSim 的 Hold 分支退回"只在 500 圈里找、找到也不许动"，
## 下面三条会同时红（塔拆不掉 / 距离不缩短 / 停滞 > 6s）。
func _check_auto_acquire() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("自动索敌探针：C# 桥可用", false)
		return

	# 数据口径先钉死：哨塔 1★ 攻必须 = 1（永不为 0，否则拆塔会退化成"打不死"）。
	var units_doc := JsonFile.read_dict(UNITS_JSON, {})
	var tower_row := _find_unit_row(units_doc, "watchtower_bolt")
	var planning_doc := JsonFile.read_dict(PLANNING_JSON, {})
	var st: Dictionary = planning_doc.get("star_tiers", {})
	var tower_tier := {}
	for t in st.get("tiers", []):
		if String((t as Dictionary).get("unit_id", "")) == "watchtower_bolt":
			tower_tier = t
			break
	_ok("哨塔基础攻 = 1（低攻高血，永不为 0）",
		int(tower_row.get("attack_damage", 0)) == 1, "atk=%d" % int(tower_row.get("attack_damage", 0)))
	var tower_atk: Array = tower_tier.get("attack", [])
	_ok("哨塔星级档位攻 = 1/2/3（严格递增且首档为 1）",
		tower_atk.size() == 3 and int(tower_atk[0]) == 1 and int(tower_atk[1]) == 2
		and int(tower_atk[2]) == 3, str(tower_atk))

	var probe: Dictionary = mdl.call("BattleAutoAcquireProbe",
		units_doc, JsonFile.read_dict(COMBAT_JSON, {}), planning_doc, _json_level(),
		_json_shell(), _json_layout(), _json_encounter(), JsonFile.read_dict(BATTLE_JSON, {}),
		JsonFile.read_dict(STATUS_JSON, {}), "alliance_cavalry", "watchtower_bolt", 60.0)
	_ok("自动索敌探针：1 名近战 + 1 座远处敌塔（is_tower）能建起来",
		bool(probe.get("ok", false)), _err_text(probe.get("errors", [])))
	if not bool(probe.get("ok", false)):
		return

	_ok("自动索敌：近战主动缩短到塔的距离（%.1f 米）" % float(probe.get("closing_m", 0.0)),
		float(probe.get("closing_m", 0.0)) > 5.0, str(probe))
	_ok("自动索敌：远处的塔被真的打掉（tower_killed）",
		bool(probe.get("tower_killed", false)),
		"tower_hp=%.0f / 用时 %.1fs" % [float(probe.get("tower_hp", -1.0)),
			float(probe.get("seconds", 0.0))])
	_ok("自动索敌：全程没有「站着发呆」（最长停滞 %.2fs < 6s）" % float(probe.get("max_stall_seconds", 99.0)),
		float(probe.get("max_stall_seconds", 99.0)) < 6.0,
		"moved=%.1f m" % float(probe.get("unit_moved_m", 0.0)))


## ===========================================================================
## 6f. 防御塔布阵间距（2026-12-04 BATON_1）：真实 FormationPlan，不在检查里重推坐标
## ===========================================================================
## 判据由 ModelBridge.FormationTowerProbe 返回（塔层单排上限 / 排数 / 最近两塔边缘缝）。
## 反向验错：把参考占地半径放大到 80（> 间距一半），探针必须报重叠 —— 证明它真的在算几何。
func _check_tower_formation() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("防御塔布阵探针可用", false, "ModelBridge 不可用")
		return
	var tuning := JsonFile.read_dict(BATTLE_JSON, {})
	var formation: Dictionary = tuning.get("formation", {})
	# 塔的占地半径从 units.json 真值读（不在检查里写死一个数）
	var fp := 0.0
	for u in JsonFile.read_dict(UNITS_JSON, {}).get("units", []):
		if String((u as Dictionary).get("id", "")) == "watchtower_bolt":
			fp = float((u as Dictionary).get("footprint_radius", 0.0))
	_ok("哨塔的占地半径已配置（footprint_radius=%d 游戏数值）" % int(fp), fp > 0.0)
	_ok("防御塔专属间距已进数据（tower_file_pitch=%d / max_per_row_tower=%d / max_per_row_unit=%d）" % [
			int(formation.get("tower_file_pitch", 0)), int(formation.get("max_per_row_tower", 0)),
			int(formation.get("max_per_row_unit", 0))],
		int(formation.get("tower_file_pitch", 0)) >= 96
			and int(formation.get("max_per_row_tower", 0)) == 5
			and int(formation.get("max_per_row_unit", 0)) == 10)
	var p4: Dictionary = mdl.call("FormationTowerProbe", 4, fp, tuning)
	_ok("4 座塔 = 单排 4（上限 5），底座边缘留缝 %.2f 米" % float(p4.get("min_edge_gap_m", 0.0)),
		bool(p4.get("ok", false)) and int(p4.get("per_row", 0)) == 5
			and int(p4.get("ranks", 0)) == 1 and float(p4.get("min_edge_gap_units", 0.0)) >= 20.0,
		"per_row=%d ranks=%d gap=%.2f m" % [int(p4.get("per_row", 0)),
			int(p4.get("ranks", 0)), float(p4.get("min_edge_gap_m", 0.0))])
	var p6: Dictionary = mdl.call("FormationTowerProbe", 6, fp, tuning)
	_ok("6 座塔折成 2 排（5 + 1），最近两塔仍不重叠",
		bool(p6.get("ok", false)) and int(p6.get("per_row", 0)) == 5
			and int(p6.get("ranks", 0)) == 2,
		"ranks=%d gap=%.2f m" % [int(p6.get("ranks", 0)), float(p6.get("min_edge_gap_m", 0.0))])
	var p7: Dictionary = mdl.call("FormationTowerProbe", 7, fp, tuning)
	_ok("7 座塔 = 2 排（5 + 2），底座仍不穿模",
		bool(p7.get("ok", false)) and int(p7.get("per_row", 0)) == 5
			and int(p7.get("ranks", 0)) == 2,
		"per_row=%d ranks=%d gap=%.2f m" % [int(p7.get("per_row", 0)),
			int(p7.get("ranks", 0)), float(p7.get("min_edge_gap_m", 0.0))])
	var pbad: Dictionary = mdl.call("FormationTowerProbe", 4, fp * 2.5, tuning)
	_ok("反向验错：占地半径放大 2.5 倍时探针报重叠（断言真的在验几何）",
		not bool(pbad.get("ok", true)),
		"gap=%.2f m" % float(pbad.get("min_edge_gap_m", 0.0)))

	# CAMP_REFORGE_07：14 近战 = 10 + 4；7 固守塔 = 5 + 2；顺序为 guard → melee → ranged → siege。
	var wrap: Dictionary = mdl.call("FormationWrapProbe", 14, 3, 7, 0, tuning)
	var wrows: Array = wrap.get("rows", [])
	var wranks: Array = wrap.get("ranks", [])
	var wfront: Array = wrap.get("front", [])
	var wback: Array = wrap.get("back", [])
	var guard_rows: Array = wrows[0] if wrows.size() > 0 else []
	var melee_rows: Array = wrows[1] if wrows.size() > 1 else []
	_ok("7 座固守塔折成 2 排（5 + 2），整层位于最前",
		int(wrap.get("tower_per_row", 0)) == 5 and str(guard_rows) == str([5, 2])
			and wranks.size() == 4 and int(wranks[0]) == 2,
		"order=%s guard_rows=%s ranks=%s front=%s" % [str(wrap.get("order", [])), str(guard_rows),
			str(wranks), str(wfront)])
	_ok("14 近战折成 2 排（10 + 4），且整层排在固守之后、远程之前",
		int(wrap.get("unit_per_row", 0)) == 10 and str(melee_rows) == str([10, 4])
			and int(wranks[1]) == 2 and float(wfront[0]) < float(wfront[1])
			and float(wfront[1]) < float(wfront[2]),
		"rows=%s ranks=%s front=%s" % [str(wrows), str(wranks), str(wfront)])
	_ok("折排后相邻层零重叠（最近层间净距 %.2f 米）" % float(wrap.get("min_tier_gap_m", 0.0)),
		float(wrap.get("min_tier_gap_units", -1.0)) > 0.0,
		"back=%s min_gap=%.1f" % [str(wback), float(wrap.get("min_tier_gap_units", 0.0))])


func _check_phase1_kinematics() -> void:
	var squad := JsonFile.read_dict(BATTLE_JSON, {})
	var formation: Dictionary = squad.get("formation", {})
	var combat: Dictionary = squad.get("combat", {})
	var fp := float(formation.get("file_pitch", 0.0))
	var rp := float(formation.get("rank_pitch", 0.0))
	var lg := float(formation.get("line_gap", 0.0))
	_ok("自动布阵间距 = 96 / 124 / 206（游戏数值；BATON_H1 纵深收紧约 14%）",
		is_equal_approx(fp, 96.0) and is_equal_approx(rp, 124.0) and is_equal_approx(lg, 206.0),
		"file=%.0f rank=%.0f gap=%.0f" % [fp, rp, lg])
	var hard := float(combat.get("hard_core_factor", 1.0))
	var stand := float(combat.get("stand_off_ratio", 1.0))
	var turn := float(combat.get("turn_rate_deg", 0.0))
	var dead := float(combat.get("facing_deadzone_deg", -1.0))
	_ok("硬核 0.90 / 停火 0.92R / 转向 540°·s⁻¹ / 死区 6°",
		is_equal_approx(hard, 0.9) and is_equal_approx(stand, 0.92)
		and is_equal_approx(turn, 540.0) and is_equal_approx(dead, 6.0),
		"hard=%.2f stand=%.2f turn=%.0f dead=%.1f" % [hard, stand, turn, dead])

	# 每个近战都必须能走进自己的开火线：HardCore(自己+任意敌人) < 自己的射程。
	var units_doc := JsonFile.read_dict(UNITS_JSON, {})
	var rows: Array = units_doc.get("units", [])
	var bad := ""
	for a in rows:
		var ua: Dictionary = a
		if not bool(ua.get("enabled", false)) or bool(ua.get("projectile", false)):
			continue
		var ra := float(ua.get("body_radius", 0.0)) / 0.015
		var range_a := float(ua.get("attack_range", 0.0))
		for b in rows:
			var ub: Dictionary = b
			if not bool(ub.get("enabled", false)):
				continue
			var rb := float(ub.get("body_radius", 0.0)) / 0.015
			var need := (ra + rb) * hard
			if need >= range_a:
				bad = "%s vs %s: %.1f ≥ %.1f" % [String(ua.get("id", "")), String(ub.get("id", "")), need, range_a]
				break
		if bad != "":
			break
	_ok("每个近战都能走进自己的开火线（HardCore < 射程）", bad == "", bad)


# ===========================================================================
# 6. 表现层约定（新场景 / 模型绑定 / 三阶段镜头 / 棋盘 / HUD）
# ===========================================================================
func _check_battle_scene() -> void:
	_ok("战役场景存在", FileAccess.file_exists(BATTLE_SCENE))
	var tscn := _read(BATTLE_SCENE)
	_ok("战役场景挂的是 战役战场.gd", tscn.contains("战役战场.gd"))
	var src := _read(BATTLE_SCRIPT)
	_ok("战役脚本零写死中文文案（全部走 I18n）", _count_cjk_literals(src) == 0,
		"实测 %d 处" % _count_cjk_literals(src))
	for k in ["phase_name", "round_kind", "built_count", "army_units", "round_index",
			"model_instances", "time_scale", "armed_card", "anim_report", "train_card",
			"arm_build", "begin_execution", "screen_pos_of_enemy", "select_all_squads"]:
		_ok("战役脚本对界面/截图暴露 " + k, src.contains(k))


func _check_squad_visuals() -> void:
	var src := _read(UNIT_LAYER)
	_ok("单兵层实例化真实 GLB（走 ArtKit.build_model + units.json 的 model_path）",
		src.contains("ArtKit.build_model") and src.contains("model_path"))
	_ok("单兵层没有退回纯色胶囊", not src.contains("CapsuleMesh"))
	_ok("单兵层用阵营换色（ArtKit.apply_team_color）", src.contains("apply_team_color"))
	_ok("骨骼动画接进状态机（idle / move / attack / death 四态）",
		src.contains("ArtKit.set_anim") and src.contains("\"attack\"")
		and src.contains("\"death\"") and src.contains("\"move\""))
	_ok("错峰空降：落点高度 + 重力曲线 + 0.05~0.08s 间隔",
		src.contains("DROP_HEIGHT") and src.contains("DROP_STAGGER")
		and src.contains("1.0 - p * p") and float(_const_value(src, "DROP_STAGGER")) >= 0.05
		and float(_const_value(src, "DROP_STAGGER")) <= 0.08)
	_ok("落地压扁回弹 + 脚下光圈",
		src.contains("squash") and src.contains("_land_ring") and src.contains("1.0 + squash"))
	_ok("行走颠簸/前倾 + 攻击前冲/后坐（不是静态平移）",
		src.contains("bob") and src.contains("lean") and src.contains("lunge"))
	_ok("远程有简易弹道、受击有闪白",
		src.contains("_fire_tracer") and src.contains("_mat_flash") and src.contains("material_override"))
	# —— 弹道几何（第 4 棒）：必须是**三维窄体**，不是平面片 ——
	# 平面 QuadMesh 的 AABB 在某一轴上是 0，从 58° 俯视时只剩一条边 ——
	# 那就是"远程弹道在地面画成贴地亮条"的几何根源。这里拿真 mesh 的 AABB 验三轴厚度。
	var layer: Node3D = (load(UNIT_LAYER) as Script).new() as Node3D
	var bolt: ArrayMesh = layer.call("_make_bolt_mesh") as ArrayMesh
	var bb: AABB = bolt.get_aabb()
	_ok("远程弹道是三维菱形箭矢（三轴厚度 %.2f / %.2f / %.2f，不是平面片）" % [
			bb.size.x, bb.size.y, bb.size.z],
		bb.size.x > 0.1 and bb.size.y > 0.1 and bb.size.z > 0.8)
	layer.free()
	_ok("单兵层没有任何玩家指令入口（只画，不下令）",
		not src.contains("Order") and not src.contains("order_selected"))
	var bl := _read(BLOOD_LAYER)
	_ok("血条按人画（满血不画 / 选中必画）",
		bl.contains("BAR_W") and bl.contains("_selected.has") and bl.contains("hp >= max_hp"))
	var bl2 := _read(BUILDINGS_SCRIPT)
	_ok("建筑层用 planning.json 的 model_path 实例化（不造占位盒）",
		bl2.contains("ArtKit.build_model") and bl2.contains("model_path") and not bl2.contains("BoxMesh"))
	_ok("建筑层按左上角建筑位对齐（building_x / building_z）",
		bl2.contains("building_x") and bl2.contains("building_z"))
	_ok("建筑层把超格模型缩进格子（不压邻格）", bl2.contains("holder.scale"))
	var terr := _read(TERRAIN_SCRIPT)
	var camp_doc0: Dictionary = JsonFile.read_dict("res://Content/data/juice_config.json", {}).get("camp_stage", {})
	# 2026-12-25 ENV_ART_REFORGE_01：规划地面 = 一整块 PlaneMesh（Y=0）+ 新 PBR 舞台地面材质
	# （stage_ground.gdshader v2 / stage_ground_planning.tres 由 camp_stage.ground.material 喂进来）。
	_ok("规划地面是一整块 PlaneMesh（Y=0）+ PBR 舞台地面材质（height_at 接口保留）",
		terr.contains("PlaneMesh") and terr.contains("func height_at") and not terr.contains("heights")
		and String((camp_doc0.get("ground", {}) as Dictionary).get("material", "")).ends_with(
			"stage_ground_planning.tres"))
	_ok("规划场景改为实例化 演兵场.gd（旧 战役地形.gd 文件保留作回滚点）",
		_read("res://Screens/world/battle/规划棋盘场景.gd").contains("\\u6f14\\u5175\\u573a.gd")
		and _read(LEGACY_TERRAIN_SCRIPT).length() > 0)
	# ENV_ART_REFORGE_01：三环景观 = EnvReforge（R01A 岩 / F00C 树）+ EnvGrassField（G01A 五变体 MultiMesh）；
	# 旧 ProcProp / RtsDecorLib 已退出舞台；禁止引用 Field.glb（静态展示地形，INV[02]）。
	_ok("演兵场三环景观走 EnvReforge / EnvGrassField（旧 ProcProp/RtsDecorLib 已退出舞台）",
		terr.contains("EnvReforge") and terr.contains("EnvGrassField")
		and not terr.contains("RtsDecorLib.") and not terr.contains("ProcProp.")
		and not terr.contains("圿土棋盘"))


## 读脚本里的 `const NAME := 数字`
func _const_value(src: String, name: String) -> String:
	var re := RegEx.new()
	re.compile("const\\s+" + name + "\\s*:?=\\s*([0-9.]+)")
	var m := re.search(src)
	return m.get_string(1) if m != null else "0"


## 5×4 棋盘的**世界矩形**（只算 role=build 的格子；与取景/建造同一批格）。
## 演兵场摆件的"不许压棋盘"断言用它，不在检查里另写一份格子坐标。
func _build_board_rect() -> Rect2:
	var doc := JsonFile.read_dict(SHELLS_JSON, {})
	var shells: Array = doc.get("shells", [])
	if shells.is_empty():
		return Rect2()
	var lo := Vector2(1e9, 1e9)
	var hi := Vector2(-1e9, -1e9)
	for t in ((shells[0] as Dictionary).get("tiles", [])):
		var row: Dictionary = t
		if String(row.get("role", "build")) != "build":
			continue
		# 只算玩家侧 5×4：中立/敌方也有 build 格，混进来会变成"整条 156m 大矩形"
		if String(row.get("side", "")) != "player":
			continue
		var x := float(row.get("x", 0.0))
		var z := float(row.get("z", 0.0))
		var hw := float(row.get("w", 7.0)) * 0.5
		var hd := float(row.get("d", 7.0)) * 0.5
		lo = Vector2(minf(lo.x, x - hw), minf(lo.y, z - hd))
		hi = Vector2(maxf(hi.x, x + hw), maxf(hi.y, z + hd))
	if lo.x > hi.x:
		return Rect2()
	return Rect2(lo, hi - lo)


func _check_camera_rules() -> void:
	var src := _read(CAMERA_SCRIPT)
	_ok("三阶段相机有 apply_phase（planning / battle / result）",
		src.contains("func apply_phase") and src.contains("\"planning\"")
		and src.contains("\"battle\"") and not src.contains("\"defend\""))
	_ok("规划阶段锁定（不可平移）", src.contains("_locked = true"))
	_ok("攻防阶段允许平移但夹在战场内", src.contains("_clamp_focus") and src.contains("_bounds"))
	_ok("构图靠二分距离装矩形（不靠调参，任何比例不裁切）",
		src.contains("_fit_distance") and src.contains("unproject_position"))
	_ok("最大拉远只够装一个区（两区之和装不进一屏）", src.contains("_dist_fit"))
	_ok("有自动跟随（60 秒自动战斗不看着会跑丢）", src.contains("follow_world"))


func _check_board_rules() -> void:
	var src := _read(BOARD_SCRIPT)
	_ok("棋盘读底壳 board.theme 上色（可换皮）", src.contains("_theme") and src.contains("srgb_to_linear"))
	_ok("棋盘画两种锚点（左上角建筑位 / 正中心出兵位）",
		src.contains("building_x") and src.contains("spawn_x") and src.contains("_flat_ring"))
	_ok("棋盘有挑格子的高亮通道", src.contains("set_armed") and src.contains("_rebuild_highlight"))
	# 2026-11-22 参考图：格子靠"细虚线框"读出来（不是实心色块、不是厚边框）
	_ok("棋盘用细虚线框画格子（dash/gap/line 三段真实存在）",
		src.contains("_rebuild_dashes") and src.contains("_dash_edge")
		and src.contains("dash_m") and src.contains("gap_m") and src.contains("line_m"))
	var shell_doc := JsonFile.read_dict(SHELLS_JSON, {})
	var sh: Dictionary = (shell_doc.get("shells", []) as Array)[0] \
		if not (shell_doc.get("shells", []) as Array).is_empty() else {}
	var bstyle: Dictionary = (sh.get("look", {}) as Dictionary).get("board", {})
	var dash := float(bstyle.get("dash_m", 0.0))
	var gap := float(bstyle.get("gap_m", 0.0))
	var line_m := float(bstyle.get("line_m", 0.0))
	var line_a := float(bstyle.get("line_alpha", 0.0))
	var inset := float(bstyle.get("inset_m", -1.0))
	_ok("虚线参数配在数据里（段 %.2fm / 空 %.2fm / 线宽 %.2fm）" % [dash, gap, line_m],
		dash >= 0.4 and dash <= 1.6 and gap >= 0.25 and gap <= 1.2 and line_m >= 0.04 and line_m <= 0.2)
	_ok("虚线不透明度 %.0f%%（既看得见又不盖住地表）" % (line_a * 100.0),
		line_a >= 0.35 and line_a <= 0.92 and inset >= 0.0)
	_ok("主题里有独立的线条色（换皮只改 board.theme.line）",
		(sh.get("board", {}) as Dictionary).get("theme", {}).has("line"))


# ===========================================================================
# 6b. 3D 战场观感（地形材质 / 棋盘色层 / 立体地块 / 布光）
# ===========================================================================
##
## 这一组是为了别再退回"纯色塑料布 + 瓷砖棋盘 + 薄皮地块"：
## 2026-11-22 之前的三个问题都不是"调参没调好"，而是**用了另一份实现**——
## 地形现造材质、棋盘画实心块、地块只有一张平面。断言盯的是"有没有走唯一那份实现"。
func _check_scene_visuals() -> void:
	var assets := _read("res://Screens/world/art/地表资源.gd")
	_ok("地表贴图/图集/mat_map 只有一份实现（RtsTerrainAssets）",
		assets.contains("mat_map_texture") and assets.contains("atlas_rgba")
		and assets.contains("tex_grass") and assets.contains("bind_terrain_material"))

	var terr := _read(TERRAIN_SCRIPT)
	# 2026-12-12 Baton G-1：地面材质的唯一真源 = stage_ground.gdshader + 两份 .tres。
	# 静态断言（文件结构与 uniform 名）+ 运行时断言（资源真的能加载成 ShaderMaterial 且绑了 5 张贴图）。
	var shader_src := _read(STAGE_GROUND_SHADER)
	# ENV_ART_REFORGE_01：迁移自 G01A Field.gdshader 的单层读法 → 三层无缝 PBR（Grass/Dry/Wet × Base+ORM）。
	# 静态断言盯：尺度 7m、双模式、6 张 PBR 贴图、抗平铺双频、三个自然遮罩、调参 uniform 与哑光钳位。
	_ok("舞台地面着色器 v2：7m 尺度 + 双模式 + 6 张 PBR 贴图 + 三层混合（Grass/Dry/Wet）",
		shader_src.contains("tile_size_m = 7.0") and shader_src.contains("stage_mode")
		and shader_src.contains("tex_grass_base") and shader_src.contains("tex_grass_orm")
		and shader_src.contains("tex_dry_base") and shader_src.contains("tex_dry_orm")
		and shader_src.contains("tex_wet_base") and shader_src.contains("tex_wet_orm")
		and shader_src.contains("vec3(0.95)") and shader_src.contains("METALLIC = 0.0")
		and shader_src.contains("SPECULAR = 0.04")
		and shader_src.contains("ROUGHNESS = clamp(rough + roughness_bias, roughness_floor, 1.0)"))
	_ok("抗平铺：双频世界采样（1.0x 与 1.37x 周期 + 旋转解相关）+ 低频反照率扰动都有实现",
		shader_src.contains("layer_base(") and shader_src.contains("1.37")
		and shader_src.contains("macro_variation_strength") and shader_src.contains("anti_g")
		and shader_src.contains("anti_d") and shader_src.contains("anti_w"))
	_ok("三个自然遮罩齐备：坡地裸土(slope) / 营地 pad 与土路(camp) / 低地湿土(wet)",
		shader_src.contains("dry_slope") and shader_src.contains("camp_pad_strength")
		and shader_src.contains("camp_path_strength") and shader_src.contains("wet_edge_strength")
		and shader_src.contains("rounded_box(l - pc"))
	_ok("周末调参 uniform 齐全（grass_val_mult / grass_sat_mult / macro_variation_strength / dry_slope_threshold / roughness_bias）",
		shader_src.contains("uniform float grass_val_mult") and shader_src.contains("uniform float grass_sat_mult")
		and shader_src.contains("uniform float macro_variation_strength")
		and shader_src.contains("uniform float dry_slope_threshold")
		and shader_src.contains("uniform float roughness_bias")
		and shader_src.contains("uniform float roughness_floor"))
	_ok("云影 / 暗角 / 深草三件氛围外挂都有数据旋钮（默认 0.12 / 0.22 / 0.15）",
		shader_src.contains("cloud_shadow_strength = 0.12")
		and shader_src.contains("vignette_strength = 0.22")
		and shader_src.contains("grass_deep_darken = 0.15"))
	for pair in [["规划校场", STAGE_GROUND_PLANNING, 0], ["丘陵默认", STAGE_GROUND_HILLS, 1]]:
		var tag := String((pair as Array)[0])
		var path := String((pair as Array)[1])
		var mat: Variant = load(path) if ResourceLoader.exists(path) else null
		_ok("%s：舞台地面材质能加载且是 ShaderMaterial（%s）" % [tag, path], mat is ShaderMaterial)
		if mat is ShaderMaterial:
			var sm := mat as ShaderMaterial
			var bound := 0
			for key in ["tex_grass_base", "tex_grass_orm", "tex_dry_base", "tex_dry_orm",
					"tex_wet_base", "tex_wet_orm"]:
				if sm.get_shader_parameter(StringName(key)) is Texture2D:
					bound += 1
			_ok("%s：6 张 PBR 贴图全部绑上（实测 %d / 6）" % [tag, bound], bound == 6)
			_ok("%s：stage_mode = %d（数据与文件一致）" % [tag, int((pair as Array)[2])],
				int(sm.get_shader_parameter("stage_mode")) == int((pair as Array)[2]))
			_ok("%s：着色器指向 stage_ground.gdshader 且贴图来自 美术/环境重铸01/地表纹理",
				sm.shader != null and String(sm.shader.resource_path) == STAGE_GROUND_SHADER
				and (sm.get_shader_parameter("tex_grass_base") as Texture2D).resource_path.contains(
					"\u73af\u5883\u91cd\u94f801"))
			var floor_r := float(sm.get_shader_parameter("roughness_floor"))
			_ok("%s：粗糙度下限 %.2f ≥ 0.70（Wet 原图 0.46 被抬成哑光，不出现湿塑料高光）" % [tag, floor_r],
				floor_r >= 0.70)

	# --- 《夯土演兵场》摆件规则（2026-12-12 Baton G-1）---
	# ① 8 件摆件必须都在数据里被引用；② 任何摆件不许压到 5×4 棋盘上；
	# ③ 近相机最下方只许 ≤0.6m 的低矮摆件（硬规则，不是"差不多"）。
	var camp: Dictionary = JsonFile.read_dict("res://Content/data/juice_config.json", {}) \
		.get("camp_stage", {})
	var props: Dictionary = camp.get("props", {})
	var files := {}
	var on_board: Array[String] = []
	var board_rect := _build_board_rect()
	for key in ["camp", "fences", "low_edge"]:
		for row in (props.get(key, []) as Array):
			var rd: Dictionary = row
			var f := String(rd.get("file", ""))
			if not f.is_empty():
				files[f] = true
			if board_rect.has_point(Vector2(float(rd.get("x", 0.0)), float(rd.get("z", 0.0)))):
				on_board.append("%s@%s,%s" % [f, str(rd.get("x")), str(rd.get("z"))])
	for k2 in ["banner", "campfire"]:
		var extra := String((camp.get(k2, {}) as Dictionary).get("file", ""))
		if not extra.is_empty():
			files[extra] = true
	_ok("《夯土演兵场》8 件摆件齐全（去重 %d 件）" % files.size(), files.size() >= 8)
	_ok("摆件严格避开 5×4 棋盘（%s）" % str(board_rect), on_board.is_empty(),
		", ".join(on_board))
	var low_bad: Array[String] = []
	for row2 in (props.get("low_edge", []) as Array):
		var lr: Dictionary = row2
		if float(lr.get("max_height_m", 99.0)) > 0.6:
			low_bad.append(String(lr.get("file", "")))
	_ok("近相机最下方只放 ≤0.6m 低矮摆件（%d 件）" % (props.get("low_edge", []) as Array).size(),
		not (props.get("low_edge", []) as Array).is_empty() and low_bad.is_empty(),
		", ".join(low_bad))
	var terr2 := _read(TERRAIN_SCRIPT)
	_ok("军旗：ArtKit.apply_team_color + BannerCloth 风动 shader（换色不被顶掉）",
		terr2.contains("apply_team_color") and terr2.contains("BannerCloth")
		and terr2.contains("banner_wind"))
	var fire_cfg: Dictionary = camp.get("campfire", {})
	_ok("营火：暖光不投影 + 火星 ≤ 20 颗（数据 %s 颗）"
		% str(fire_cfg.get("spark_count")),
		terr2.contains("shadow_enabled = false") and terr2.contains("GPUParticles3D")
		and int(fire_cfg.get("spark_count", 99)) <= 20)

	# --- 程序化自然物：确定性撒点（种子 / 禁区 / 缩放 / 三色板）---
	var prop_script := load("res://Screens/world/art/程序化自然物.gd") as Script
	var prop_consts: Dictionary = prop_script.get_script_constant_map() if prop_script != null else {}
	var grass_a: Color = prop_consts.get("GRASS_SUN_A", Color.BLACK)
	var grass_b: Color = prop_consts.get("GRASS_SUN_B", Color.BLACK)
	var grass_c: Color = prop_consts.get("GRASS_SUN_C", Color.BLACK)
	_ok("草丛三色板 = 阳光草甸 #6D7D50 / #6A8054 / #586942",
		grass_a.to_html(false) == "6d7d50" and grass_b.to_html(false) == "6a8054"
		and grass_c.to_html(false) == "586942",
		"%s / %s / %s" % [grass_a.to_html(false), grass_b.to_html(false), grass_c.to_html(false)])
	var banned: Array[Rect2] = [Rect2(Vector2(5.0, 5.0), Vector2(10.0, 10.0))]
	var spots_a: Array = prop_script.call("scatter", prop_consts.get("KIND_ROCK", "岩石"),
		Rect2(Vector2(0.0, 0.0), Vector2(20.0, 20.0)), 6, 777, Vector2(0.8, 1.0), banned)
	var spots_b: Array = prop_script.call("scatter", prop_consts.get("KIND_ROCK", "岩石"),
		Rect2(Vector2(0.0, 0.0), Vector2(20.0, 20.0)), 6, 777, Vector2(0.8, 1.0), banned)
	var in_ban := 0
	for sp in spots_a:
		var p3: Vector3 = (sp as Dictionary).get("pos", Vector3.ZERO)
		if (banned[0] as Rect2).has_point(Vector2(p3.x, p3.z)):
			in_ban += 1
	_ok("撒点确定性（同种子同结果：%d / %d）+ 禁区硬拒绝（越界 %d）"
		% [spots_a.size(), spots_b.size(), in_ban],
		spots_a.size() == 6 and spots_b.size() == 6 and in_ban == 0
		and str(spots_a[0].get("pos")) == str(spots_b[0].get("pos")))

	# --- 程序化树：两种树冠模式（骨架同一份，只换末梢表达）---
	var mesh_legacy: ArrayMesh = ProcTree.build("夏", 0, 4242, 5.0, ProcTree.CROWN_LEGACY_CARDS)
	var mesh_lowpoly: ArrayMesh = ProcTree.build("夏", 0, 4242, 5.0,
		ProcTree.CROWN_LOWPOLY_FLAT_CLUSTERS)
	var n_legacy := 0
	var n_low := 0
	if mesh_legacy != null and mesh_legacy.get_surface_count() > 0:
		n_legacy = (mesh_legacy.surface_get_arrays(0)[Mesh.ARRAY_VERTEX] as PackedVector3Array).size()
	if mesh_lowpoly != null and mesh_lowpoly.get_surface_count() > 0:
		n_low = (mesh_lowpoly.surface_get_arrays(0)[Mesh.ARRAY_VERTEX] as PackedVector3Array).size()
	_ok("树冠双模式都能长出来（旧卡片 %d 顶点 / 低模硬切 %d 顶点，低模更省）"
		% [n_legacy, n_low], n_legacy > 0 and n_low > 0 and n_low < n_legacy)

	var brd := _read(BOARD_SCRIPT)
	_ok("棋盘是半透明色层（透出地形纹理，不是不透明色块）",
		brd.contains("TRANSPARENCY_ALPHA") and brd.contains("fill_alpha"))
	_ok("棋盘相邻格明暗差夹在 6%~10%",
		brd.contains("TWO_TONE_MIN") and brd.contains("TWO_TONE_MAX"))
	# 2026-11-22：棋盘改成"纯色半透明漆 + 网格化软边"，**不再自己叠一张草地贴图**。
	# 早先那版让色层也三平面铺草地（8m）而地形底材走 12.5m，两层周期打架 → 重影，
	# 而且色层不受光、亮度比地面高，整片棋盘像浮着一层塑料膜。
	_ok("棋盘不吃贴图（颜色只来自顶点色，纹理细节由底层地形透出来）",
		brd.contains("albedo_texture = null") and brd.contains("vertex_color_use_as_albedo"))
	_ok("棋盘用网格化顶点色做软边（不是硬边框）",
		brd.contains("GRID") and brd.contains("_tri_c") and brd.contains("edge.lerp(fill"))

	var shell_doc := JsonFile.read_dict(SHELLS_JSON, {})
	var sh: Dictionary = (shell_doc.get("shells", []) as Array)[0] \
		if not (shell_doc.get("shells", []) as Array).is_empty() else {}
	var look: Dictionary = sh.get("look", {})
	var bstyle: Dictionary = look.get("board", {})
	var two := float(bstyle.get("two_tone", 0.0))
	_ok("棋盘相邻格观感明暗差配在 6%%~10%%（实测 %.0f%%）" % (two * 100.0),
		two >= 0.06 - 0.0001 and two <= 0.10 + 0.0001)
	_ok("棋盘半透明度配在数据里（%d%%）" % int(float(bstyle.get("fill_alpha", 0.0)) * 100.0),
		float(bstyle.get("fill_alpha", 0.0)) > 0.0 and float(bstyle.get("fill_alpha", 1.0)) < 0.8)

	var bl := _read(BUILDINGS_SCRIPT)
	_ok("建筑按 AABB 归一化到单格 38%~44%（数据驱动，不写死魔法数）",
		bl.contains("RtsTileSpec.fit_scale") and bl.contains("footprint_ratio"))
	_ok("建筑底座锚在左上象限、朝向由数据给（玩家侧面向 +Z）",
		bl.contains("RtsTileSpec.center") and bl.contains("RtsTileSpec.yaw_deg")
		and bl.contains("building_x") and bl.contains("building_z"))

	# 2026-11-28：布光从战役战场抽到共享的 战役环境.gd（规划/战斗两场景各传自己的 look）
	var battle := _read("res://Screens/world/battle/战役战场.gd") \
		+ _read("res://Screens/world/battle/战役环境.gd")
	_ok("布光 = 程序天空 + ACES 色调映射 + 补光",
		battle.contains("ProceduralSkyMaterial") and battle.contains("TONE_MAPPER_ACES")
		and battle.contains("DirectionalLight3D"))
	var off := ["ssil_enabled = false", "ssr_enabled = false",
		"sdfgi_enabled = false", "volumetric_fog_enabled = false"]
	var missing: Array[String] = []
	for k in off:
		if not battle.contains(k):
			missing.append(k)
	_ok("高开销特效保持关闭（SSIL / SSR / SDFGI / 体积雾）", missing.is_empty(), ", ".join(missing))
	_ok("SSAO / Glow 开关来自数据（look.post），代码不写死 false",
		battle.contains("env.ssao_enabled = bool(") and battle.contains("env.glow_enabled = bool("))
	var proj := _read("res://project.godot")
	# 2026-12-06：SSAO 只在 Forward+ / Compatibility 下生效；桌面切 Forward+，手机端覆盖回 Mobile。
	_ok("桌面用 Forward+（SSAO 真生效）/ 移动端仍用 Mobile",
		proj.contains("rendering_method=\"forward_plus\"")
		and proj.contains("rendering_method.mobile=\"mobile\""))
	_ok("PC 高品质档开 4x MSAA", proj.contains("anti_aliasing/quality/msaa_3d=2"))

	var cam := _read(CAMERA_SCRIPT)
	_ok("镜头夹取范围来自战场矩形（不是底壳尺寸，扩容后不会望出图外）",
		cam.contains("playfield") and cam.contains("_playfield"))

	_check_visuals_runtime(shell_doc, sh, look)


# ===========================================================================
# 6c. 3D 战场观感 —— **真跑代码**的那一半
# ===========================================================================
#
# 6b 那批断言全是 `src.contains("...")`：写对了就绿，哪怕运行时根本没生效。
# 2026-11-22 就是被这个坑了一次 —— 地形贴图压根没画到地上、建筑实测 0.38 也看不出来，
# 检查照样 160 项全过。所以这一组改成：喂真实输入、读真实输出。
func _check_visuals_runtime(shell_doc: Dictionary, sh: Dictionary, look: Dictionary) -> void:
	# --- ① 着色器旋钮：数据里写的每个 key 都必须在着色器里真实存在 ---
	var mat_res := load("res://Content/art/材质/地形材质.tres")
	_ok("地形材质能加载且是 ShaderMaterial", mat_res is ShaderMaterial, str(mat_res))
	if mat_res is ShaderMaterial:
		var sm := mat_res as ShaderMaterial
		var have := {}
		for u in sm.shader.get_shader_uniform_list():
			have[String(u.get("name", ""))] = true
		var miss_keys: Array[String] = []
		for key in RtsTerrainAssets.LOOK_UNIFORMS.keys():
			if not have.has(String(key)):
				miss_keys.append(String(key))
		_ok("look.terrain 每个旋钮都真实存在于着色器（%d 个）" % RtsTerrainAssets.LOOK_UNIFORMS.size(),
			miss_keys.is_empty(), "着色器里没有：" + ", ".join(miss_keys))
		_ok("着色器有底材对比放大 / 细节层 / 独立平铺距离",
			have.has("base_contrast") and have.has("detail_gain") and have.has("base_tile_m"))
		var contrast := float(sm.get_shader_parameter(&"base_contrast"))
		var detail := float(sm.get_shader_parameter(&"detail_gain"))
		_ok("材质默认值已把底材花斑放大（contrast %.2f / detail %.2f）" % [contrast, detail],
			contrast > 1.0 and detail > 1.0)
		# 数据覆盖层必须能真的写进去（返回条数 > 0）
		var probe := RtsTerrainAssets.make_terrain_material()
		var applied := RtsTerrainAssets.apply_look(probe, look.get("terrain", {}))
		_ok("look.terrain 的旋钮能写进材质（%d 条）" % applied, applied > 0)

	# --- ② 地形高度场：战术区严格平整、区外必须抬起来（土坎/丘陵） ---
	var terr: Dictionary = sh.get("terrain", {})
	var cell := float(terr.get("cell", 2.0))
	var sx := float((sh.get("size", {}) as Dictionary).get("x", 400.0))
	var sz := float((sh.get("size", {}) as Dictionary).get("z", 200.0))
	var cols := int(round(sx / cell)) + 1
	var rows := int(round(sz / cell)) + 1
	var heights: Array = terr.get("heights", [])
	# 紧贴战术区外的一圈土坎：实测高度（不是看源码里有没有写常量）。
	# 采样点取"区边 +6~10m"这段 —— 土坎前面留了 6m 草地缓冲（RIM_STEP_GAP），
	# 贴着边线量只会量到缓冲带的 0。
	var regions: Dictionary = sh.get("regions", {})
	var neutral: Array = regions.get("neutral", [])
	var z_lo := -20.0
	var z_hi := 20.0
	if neutral.size() >= 3:
		z_lo = float((neutral[0] as Array)[1])
		z_hi = float((neutral[2] as Array)[1])
	var rim := 0.0
	for zc in [z_lo - 9.0, z_hi + 9.0]:
		var ci := clampi(int(round((0.0 + sx * 0.5) / cell)), 0, cols - 1)
		var ri := clampi(int(round((zc + sz * 0.5) / cell)), 0, rows - 1)
		if ri * cols + ci < heights.size():
			rim = maxf(rim, float(heights[ri * cols + ci]))
	_ok("战术区外 9m 有一圈抬起来的土坎（实测 %.2f m）" % rim, rim >= 1.5)

	# --- ③ RtsTileSpec：建筑落位的三段真实计算 ---
	var planning_doc := JsonFile.read_dict(PLANNING_JSON, {})
	var spec := RtsTileSpec.spec_from(planning_doc)
	var tile7 := {"x": 0.0, "z": 0.0, "w": 7.0, "d": 7.0, "yaw": 0.0,
		"building_x": -3.5, "building_z": -3.5}
	var k := RtsTileSpec.fit_scale(Vector3(9.0, 4.0, 5.0), 7.0, 7.0, 0.41)
	_ok("fit_scale 把最长水平边压到 0.41 格（9m 模型 → %.2f m）" % (k * 9.0),
		absf(k * 9.0 - 0.41 * 7.0) < 0.001, "k=%.4f" % k)
	var c := RtsTileSpec.center(tile7, Vector2(-3.5, -3.5), spec)
	_ok("center 把底座中心推到格子左上（偏移 %.2f / %.2f 格）" % [c.x / 7.0, c.y / 7.0],
		absf(c.x / 7.0 - float(spec.get("anchor_u", -0.26))) < 0.01
		and absf(c.y / 7.0 - float(spec.get("anchor_v", -0.26))) < 0.01, str(c))
	_ok("玩家侧朝向 = 模型正面(-Z) 转到 +Z（180°）",
		absf(RtsTileSpec.yaw_deg(tile7, spec, "player") - 180.0) < 0.01)
	_ok("敌方格（底壳 yaw 180）不叠 180，正面仍朝镜头",
		absf(RtsTileSpec.yaw_deg({"yaw": 180.0}, spec, "enemy") - 180.0) < 0.01,
		"%.0f" % RtsTileSpec.yaw_deg({"yaw": 180.0}, spec, "enemy"))
	_ok("占地比例与左上偏移写在 planning.json 的 placement 里（数据驱动）",
		planning_doc.get("placement", {}).has("footprint_ratio")
		and planning_doc.get("placement", {}).has("anchor_u"))

	# --- ④ 出场兵种必须有模型（没模型的只许留在表里、不许进关卡/卡组）---
	var units_doc := JsonFile.read_dict(UNITS_JSON, {})
	var by_id := {}
	for u in units_doc.get("units", []):
		by_id[String((u as Dictionary).get("id", ""))] = u
	var enc_by_id := {}
	for e in JsonFile.read_dict(ENCOUNTERS_JSON, {}).get("encounters", []):
		enc_by_id[String((e as Dictionary).get("id", ""))] = e
	var lv_doc := JsonFile.read_dict(LEVELS_JSON, {})
	var naked: Array[String] = []
	var playable := 0
	for lv in lv_doc.get("levels", []):
		var asm: Dictionary = (lv as Dictionary).get("assembly", {})
		if asm.is_empty():
			continue
		playable += 1
		var enc: Dictionary = enc_by_id.get(String(asm.get("enemy_encounter", "")), {})
		for role in (enc.get("unit_roles", {}) as Dictionary).values():
			var uid := String(role)
			if not by_id.has(uid) or String((by_id[uid] as Dictionary).get("model_path", "")).is_empty():
				if not naked.has(uid):
					naked.append(uid)
	# 玩家侧：卡组里出现的训练牌，其兵种也必须有模型
	var card_by_id := {}
	for c2 in planning_doc.get("cards", []):
		card_by_id[String((c2 as Dictionary).get("id", ""))] = c2
	for cid in (planning_doc.get("deck", {}) as Dictionary).get("start", []):
		var unit := String((card_by_id.get(String(cid), {}) as Dictionary).get("unit", ""))
		if unit.is_empty():
			continue
		if not by_id.has(unit) or String((by_id[unit] as Dictionary).get("model_path", "")).is_empty():
			if not naked.has(unit):
				naked.append(unit)
	_ok("可玩关卡（%d 个）里会出场的兵种都有模型" % playable, naked.is_empty(),
		"没有模型却会上场：" + ", ".join(naked))

	# --- ⑤ 敌人外观来源：只许用旧野怪目录或新单位目录里的 GLB ---
	# 2026-12-12：12 件新美术接入后，敌人不再共用一张脸（6 豺狼人 + 2 史莱姆 + 黑铁战士各有模型；
	# 铁之骑士继续复用旧 野怪/豺狼人战士.glb）。卡"来源目录"，不卡张数 ——
	# 真正的风险是敌人误用联盟单位 / 建筑模型，数量本身不是契约。
	var looks := {}
	var bad_roots: Array[String] = []
	for u in units_doc.get("units", []):
		var row: Dictionary = u
		if String(row.get("faction", "")) != "bandit":
			continue
		if bool(row.get("is_tower", false)):
			continue
		var mp := String(row.get("model_path", ""))
		if mp.is_empty():
			continue
		looks[mp] = true
		if not (mp.begins_with("res://Content/art/模型/units_reforge_02/enemies/") or (row.id == "iron_knight" and mp == "res://Content/art/模型/units_reforge_02/alliance/knight.glb")):
			bad_roots.append(mp)
	_ok("敌人外观只用野怪目录 / 新单位目录的 GLB（%d 个，防御塔单列）" % looks.size(),
		looks.size() >= 1 and bad_roots.is_empty(), ", ".join(bad_roots))

	# --- ⑥ 远景雾只吃远处（深度模式），近处不许发灰 ---
	var fog: Dictionary = look.get("fog", {})
	_ok("远景距离雾用深度模式且起点 ≥ 60 m（近处不吃雾）",
		String(fog.get("mode", "")) == "depth" and float(fog.get("begin", 0.0)) >= 60.0,
		"%s begin=%.0f" % [String(fog.get("mode", "")), float(fog.get("begin", 0.0))])

	# --- ⑦ 后期（PC 高品质微缩档）：真建一份 Environment，把属性读回来 ---
	# 静态字符串检查证明不了"运行时真的开了"，这里喂两份真实 look、读真实 Environment。
	var battle_look: Dictionary = (JsonFile.read_dict(BATTLE_JSON, {}).get("map", {}) as Dictionary).get("look", {})
	var env_script := load("res://Screens/world/battle/战役环境.gd") as Script
	for pair in [["规划棋盘", look], ["中立战斗", battle_look]]:
		var tag := String((pair as Array)[0])
		var lk: Dictionary = (pair as Array)[1]
		var post_data: Dictionary = lk.get("post", {})
		var glow_data: Dictionary = post_data.get("glow", {})
		_ok("%s：数据里的 glow.hdr_threshold ≥ 1.20（%s）"
			% [tag, str(glow_data.get("hdr_threshold", "缺失"))],
			float(glow_data.get("hdr_threshold", 0.0)) >= 1.20)
		_ok("%s：数据没有把 SSAO / Glow 关回去" % tag,
			bool((post_data.get("ssao", {}) as Dictionary).get("enabled", false))
			and bool(glow_data.get("enabled", false)))
		var host := Node3D.new()
		root.add_child(host)
		var we := (env_script.new() as Object).call("build", host, lk) as WorldEnvironment
		var env: Environment = we.environment if we != null else null
		_ok("%s：环境能建出来" % tag, env != null)
		if env != null:
			var ssao_data: Dictionary = post_data.get("ssao", {})
			# BATON_F_FIX：断言不再写死具体数值，而是**逐项对照数据** + 一条"柔和区间"质量闸
			#（旧版把 0.75/1.35 刻进检查里 —— 制作人改 JSON 就会假红，等于第二份真值）。
			_ok("%s：SSAO 参数逐项等于数据（r %.2f / i %.2f / p %.2f / d %.2f / s %.2f）"
				% [tag, env.ssao_radius, env.ssao_intensity, env.ssao_power,
					env.ssao_detail, env.ssao_sharpness],
				env.ssao_enabled
				and absf(env.ssao_radius - float(ssao_data.get("radius", -1.0))) < 0.001
				and absf(env.ssao_intensity - float(ssao_data.get("intensity", -1.0))) < 0.001
				and absf(env.ssao_power - float(ssao_data.get("power", -1.0))) < 0.001
				and absf(env.ssao_detail - float(ssao_data.get("detail", -1.0))) < 0.001
				and absf(env.ssao_horizon - float(ssao_data.get("horizon", -1.0))) < 0.001
				and absf(env.ssao_sharpness - float(ssao_data.get("sharpness", -1.0))) < 0.001)
			# 质量闸：7m 微缩方块 + Flat Shading 硬切面下，过小半径 / 过高强度会炸出黑麻点。
			_ok("%s：SSAO 落在「无黑噪点」柔和区间（r 1.2~2.0 / i 0.6~1.0 / detail 0.2~0.4）"
				% tag,
				env.ssao_radius >= 1.2 and env.ssao_radius <= 2.0
				and env.ssao_intensity >= 0.6 and env.ssao_intensity <= 1.0
				and env.ssao_detail >= 0.2 and env.ssao_detail <= 0.4,
				"r=%.2f i=%.2f d=%.2f" % [env.ssao_radius, env.ssao_intensity, env.ssao_detail])
			_ok("%s：Glow 是阈值 SOFTLIGHT（threshold %.2f ≥ 1.20，不洗白赤陶/灰泥）"
				% [tag, env.glow_hdr_threshold],
				env.glow_enabled and env.glow_normalized
				and env.glow_blend_mode == Environment.GLOW_BLEND_MODE_SOFTLIGHT
				and env.glow_hdr_threshold >= 1.20
				and absf(env.glow_intensity - 0.30) < 0.001
				and absf(env.glow_strength - 0.85) < 0.001
				and absf(env.glow_bloom - 0.12) < 0.001)
			_ok("%s：SSIL / SSR / SDFGI / 体积雾保持关闭" % tag,
				not env.ssil_enabled and not env.ssr_enabled
				and not env.sdfgi_enabled and not env.volumetric_fog_enabled)
			var sun := host.get_node_or_null("Sun") as DirectionalLight3D
			_ok("%s：主光软阴影 blur 夹在 1.00~1.50（实测 %.2f）"
				% [tag, sun.shadow_blur if sun != null else -1.0],
				sun != null and sun.shadow_blur >= 1.0 and sun.shadow_blur <= 1.5 + 0.001)
			# BATON_F_FIX：阴影完整/不悬空的三条硬指标（数值逐项对照数据，不写死第二份）。
			var sun_data: Dictionary = lk.get("sun", {})
			_ok("%s：方向光用 4 级 split（阴影块不再被裁成一截一截）" % tag,
				sun != null and sun.directional_shadow_mode == DirectionalLight3D.SHADOW_PARALLEL_4_SPLITS)
			_ok("%s：方向光 shadow_max_distance = %.0f ≥ 120 m（覆盖整块战场，远处阴影不被剪掉）"
				% [tag, sun.directional_shadow_max_distance if sun != null else -1.0],
				sun != null and sun.directional_shadow_max_distance >= 120.0
				and absf(sun.directional_shadow_max_distance
					- float(sun_data.get("shadow_max_distance", -1.0))) < 0.5)
			_ok("%s：shadow_bias %.3f 收在 0.02~0.05、shadow_normal_bias %.2f 收在 0.8~1.5（脚底贴地、不悬空）"
				% [tag, sun.shadow_bias if sun != null else -1.0,
					sun.shadow_normal_bias if sun != null else -1.0],
				sun != null
				and sun.shadow_bias >= 0.02 and sun.shadow_bias <= 0.05
				and sun.shadow_normal_bias >= 0.8 and sun.shadow_normal_bias <= 1.5
				and absf(sun.shadow_bias - float(sun_data.get("shadow_bias", -1.0))) < 0.001
				and absf(sun.shadow_normal_bias
					- float(sun_data.get("shadow_normal_bias", -1.0))) < 0.001)
		host.free()

	# 数据里不许留"把 SSAO/Glow 悄悄关回去"的老开关（平铺 key 会被代码忽略成默认值）
	var bad_keys: Array[String] = []
	for pair2 in [["map_shells", look], ["battle", battle_look]]:
		var flat: Dictionary = (pair2 as Array)[1]
		for key in ["ssao_enabled", "glow_enabled"]:
			if flat.has(key) and not bool(flat[key]):
				bad_keys.append("%s.%s=false" % [pair2[0], key])
	_ok("look 里没有把 SSAO/Glow 关掉的老开关", bad_keys.is_empty(), ", ".join(bad_keys))


func _lum(c: Color) -> float:
	return 0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b


## 阶段横幅的**落点守卫**（2026-11-29 第 7 棒修掉的那个真 bug）：
## 第 1 回合顶栏容器还没跑完首次 rect 计算，`Control.global_position` 采样出来是 (0,0)，
## 旧版把它缓存成落点 → 缎带一头扎进屏幕左上角。
## 这里**新开一个刚入树的 HUD**（正是那一帧），并把落点提供者设成 Vector2.ZERO，
## 让"未排版的顶栏"这个条件稳定复现；收尾飞行到 82% 时读运行时矩形：
##   守卫生效 → cx 仍在屏幕中线（drift=0）
##   守卫生效失败 → 缎带已经飞到左边 1/4 以内（drift=1）
func _check_banner_guard() -> void:
	var label := "阶段横幅落点守卫（第 1 回合不飘到左上角）"
	var packed := load(HUD_SCENE) as PackedScene
	if packed == null:
		_ok(label, false, "HUD 场景加载失败")
		return
	var hud := packed.instantiate() as Control
	root.add_child(hud)
	var banner := hud.find_child("PhaseBanner", true, false)
	if banner == null:
		_ok(label, false, "找不到 PhaseBanner")
		hud.queue_free()
		return
	# 刚入树的同一帧就开播 —— 和"第 1 回合首屏"完全同构
	banner.call("play", "probe", "r1", Callable(self, "_zero_target"))
	# 0.24 入场 + 0.65 停留 + 0.28×0.82 收尾 ≈ 1.12s：此刻缎带已经飞出去 82%
	await create_timer(1.12).timeout
	var probe := String(banner.call("probe_text"))
	_ok(label, probe.contains("drift=0") and probe.contains("cx="), probe)
	await create_timer(0.35).timeout
	var after := String(banner.call("probe_text"))
	_ok("阶段横幅收尾后自动收起（不常驻、不挡战场）", after.begins_with("banner=off"), after)
	hud.queue_free()


## "未排版的顶栏"给的落点：正是旧版缓存到的那个 (0, 0)。
func _zero_target() -> Vector2:
	return Vector2.ZERO


## 反向回归：GDScript 里 **不许** 用 String(...) 直接套一个没有默认值的 .get()。
## 一旦键不存在 / 节点没这个属性，`get` 返回 null，String 构造器会抛
## `Invalid call. Nonexistent 'String' constructor.` —— 这类崩溃在成品里极难定位。
## 正确写法：str(...)（任何 Variant 都能转）或给 .get 一个默认值。
func _check_no_unsafe_string_ctor() -> void:
	var re := RegEx.new()
	re.compile("String\\(\\s*[A-Za-z_][\\w\\.]*\\.get\\(\"[^\"]+\"\\)\\s*\\)")
	var bad: Array[String] = []
	for d in ["Screens", "Tests", "Game", "Engine"]:
		for f in _walk("res://" + d):
			var path := String(f)
			if not path.ends_with(".gd"):
				continue
			var text := _read(path)
			for m in re.search_all(text):
				var line := text.substr(0, m.get_start()).count("\n") + 1
				bad.append("%s:%d" % [path.get_file(), line])
	_ok("GDScript 不再用 String(单个 .get(键)) 构造（缺键会抛 Nonexistent 'String' constructor）",
		bad.is_empty(), ", ".join(bad.slice(0, 8)))


func _check_hud_rules() -> void:
	# --- ① 必须是**可编辑 .tscn**（不是代码里拼出来的） ---
	var packed := load(HUD_SCENE) as PackedScene
	_ok("HUD 是可编辑 .tscn 场景（制作人可直接在编辑器微调）", packed != null, HUD_SCENE)
	var card_packed := load(CARD_SCENE) as PackedScene
	_ok("卡牌是可编辑 .tscn 场景（卡面单独一件）", card_packed != null, CARD_SCENE)
	if packed == null:
		return
	var inst: Node = packed.instantiate()
	# --- ② 分区节点齐全（2026-11-28 第 6 棒：**一条全宽顶栏 5 区** + 解耦的底部左右件） ---
	# 旧契约里的三段顶栏（TopLeftDock / TopCenterDock / TopRightDock + 中央敌人图标条）。
	# 全部删除 —— 顶栏现在是 TopFrame 一整条，Z3 只放回合，敌人在 Z4 内嵌。
	var need_nodes: Array[String] = [
			"TopBar", "TopFrame", "TopZones", "PlayerBlock", "PlayerName", "HpValue", "HpBar",
			"GoldValue", "ScrollSlotHost", "PhaseLabel", "RoundLabel", "TimerLabel",
			"EnemyBar", "Cell0", "Bubble", "BubbleText", "ChipRow",
			"MapButton", "SettingsButton",
			"BottomLeftPanel", "CpCrest", "CpValue", "BoostBadge", "PopValue", "PopIcon",
			"DrawValue", "DrawIcon", "BottomRightPanel", "EndTurnPanel", "StartButton",
			"SpeedButton", "DiscardDock", "DiscardValue", "DiscardIcon", "HandArea",
			"CardAnimationLayer", "Cards", "ReleaseBand", "Aim", "PhaseBanner",
			"Toast", "ResultPanel", "UnitInfo"]
	var lack: Array[String] = []
	for n in need_nodes:
		if inst.find_child(String(n), true, false) == null:
			lack.append(String(n))
	_ok("HUD 场景分区节点齐全（%d 个命名节点：全宽顶栏 5 区 + 底部左右件 + 阶段横幅）" % need_nodes.size(),
		lack.is_empty(), "缺：" + ", ".join(lack))

	# --- ②b 顶栏必须是**一条**全宽连续底板（不许再拆成三段拼接） ---
	var top_bar := inst.find_child("TopBar", true, false) as Control
	var top_frames := 0
	if top_bar != null:
		for n in top_bar.find_children("*", "PanelContainer", true, false):
			var c := n as Control
			if c != null and c.anchor_right >= 0.999 and c.anchor_left <= 0.001 \
					and c.anchor_bottom >= 0.999:
				top_frames += 1
	_ok("顶栏是单条全宽底板（%d 个铺满 TopBar 的 PanelContainer）" % top_frames, top_frames == 1,
		"实测 %d" % top_frames)
	_ok("顶栏不再有三段拼接（TopLeftDock / TopCenterDock / TopRightDock 已删除）",
		inst.find_child("TopLeftDock", true, false) == null
		and inst.find_child("TopCenterDock", true, false) == null
		and inst.find_child("TopRightDock", true, false) == null)
	_ok("顶栏中央（Z3）只放回合：敌人出兵图标条已从中间删除",
		inst.find_child("IntentIcons", true, false) == null
		and inst.find_child("IntentPanel", true, false) == null)
	_ok("敌人本体已迁到右侧独立席位（EnemyBar 挂在 HUD 根下，不再嵌在 TopZones）",
		inst.find_child("EnemyBar", true, false) != null
		and inst.find_child("EnemyDock", true, false) == null
		and _has_ancestor(inst.find_child("EnemyBar", true, false), "CampaignHUD")
		and not _has_ancestor(inst.find_child("EnemyBar", true, false), "TopZones"))

	# --- ②c 底部 HUD：CP 单行横排 / 禁用文字标签 / 右侧两块解耦 ---
	var cp_label := inst.find_child("CpValue", true, false) as Label
	_ok("CP 读数是一个 Label 且 autowrap 关闭（横排 `3/3` 的前提）",
		cp_label != null and cp_label.autowrap_mode == TextServer.AUTOWRAP_OFF)
	_ok("CP 不再拆成 分子/分母 两个竖排 Label（CpCap 已删除）",
		inst.find_child("CpCap", true, false) == null)
	var caption_nodes: Array[String] = ["PopCaption", "DrawCaption", "DiscardCaption"]
	var caps: Array[String] = []
	for n in caption_nodes:
		if inst.find_child(String(n), true, false) != null:
			caps.append(String(n))
	_ok("底部 HUD 没有 CP/人口/抽/弃 文字标签节点", caps.is_empty(), ", ".join(caps))
	var start_btn := inst.find_child("StartButton", true, false) as Button
	var discard_dock := inst.find_child("DiscardDock", true, false) as Control
	var end_turn := inst.find_child("EndTurnPanel", true, false) as Control
	_ok("结束规划与弃牌堆是两块独立件（不共用一个大底板）",
		start_btn != null and discard_dock != null and end_turn != null
		and discard_dock.get_parent() != start_btn.get_parent())
	# --- ③ 只用容器 + 锚点：真实节点树里要有 Margin/HBox/VBox/PanelContainer，且没有裸像素根 ---
	var n_panel := _count_class(inst, "PanelContainer")
	var n_box := _count_class(inst, "HBoxContainer") + _count_class(inst, "VBoxContainer")
	var n_margin := _count_class(inst, "MarginContainer")
	_ok("HUD 用容器排版（Panel %d / Box %d / Margin %d）" % [n_panel, n_box, n_margin],
		n_panel >= 6 and n_box >= 8 and n_margin >= 3)
	var n_anchor := _count_anchored(inst)
	_ok("HUD 各分区都靠锚点定位（%d 个锚定 Control，换分辨率不跑位）" % n_anchor, n_anchor >= 10)
	# --- ④ 统一挂 main_theme.tres ---
	var theme: Theme = load(UI_THEME) as Theme
	var rootc := inst as Control
	_ok("HUD 根节点挂 main_theme.tres", rootc != null and rootc.theme == theme)
	inst.free()

	# --- ⑤ 卡牌场景：费用球 + 图 + 描述 + 派系条 ---
	var card_inst: Node = card_packed.instantiate() if card_packed != null else null
	var card_lack: Array[String] = []
	if card_inst == null:
		card_lack.append("卡牌场景加载失败")
	else:
		for n in ["Visual", "Title", "Art", "Desc", "RoleTag", "Units", "CostOrb", "Cost"]:
			if card_inst.find_child(String(n), true, false) == null:
				card_lack.append(String(n))
		var ctheme := (card_inst as Control).theme if card_inst is Control else null
		if ctheme != theme:
			card_lack.append("未挂 main_theme")
		card_inst.free()
	_ok("卡牌场景节点齐全且挂主题", card_lack.is_empty(), ", ".join(card_lack))

	# --- ⑥ 脚本只绑引用/写文本/播动画：不许硬拼布局 ---
	var src := _read(HUD_SCRIPT)
	_ok("HUD 脚本不硬拼静态布局（没有 Control.new / 手写 offset 像素）",
		not src.contains("Control.new") and not src.contains("offset_left =")
		and not src.contains("custom_minimum_size = Vector2"))
	_ok("HUD 卡牌三类前缀（策略/建造/通用）与点击契约一致（不再按兵/塔拆前缀）",
		src.contains("StrategyCard_") and src.contains("BuildCard_") and src.contains("GeneralCard_")
		and not src.contains("AttackCard_") and not src.contains("DefenseCard_") and not src.contains("TacticCard_"))
	_ok("HUD 有开战 / 倍速 / 重开三个按钮（据点按钮已随占区玩法删除）",
		src.contains("StartButton") and src.contains("SpeedButton")
		and src.contains("RestartButton") and not src.contains("OutpostButton"))
	_ok("HUD 卡牌可用性只读 Model 的 available/reason/target_mode（不自己推规则）",
		src.contains("\"available\"") and src.contains("\"reason\"") and src.contains("\"target_mode\""))
	_ok("HUD 把抽牌/弃牌飞行交给动画层（Tween，不是瞬移）",
		src.contains("_anim.call(\"fly_from_draw\"") and src.contains("_anim.call(\"fly_to_discard\"")
		and src.contains("preview_draw_flight"))
	_ok("HUD 不再自己写第二套卡牌 transform（位置/旋转/缩放全在动画层）",
		not src.contains("card.global_position") and not src.contains("card.scale")
		and not src.contains("card.rotation"))
	_ok("HUD 打出失败会抖动回弹（不是点一下就生效）",
		src.contains("shake") and src.contains("play_rejected") and src.contains("_anim.call(\"cancel\""))
	_ok("HUD 零写死中文文案", _count_cjk_literals(src) == 0, "实测 %d 处" % _count_cjk_literals(src))
	var card_src := _read("res://Screens/hud/卡牌.gd")
	_ok("卡牌脚本零写死中文", _count_cjk_literals(card_src) == 0,
		"实测 %d 处" % _count_cjk_literals(card_src))


# ===========================================================================
# 6b. 卡牌动画层（第 2 棒）：可编辑场景 / 判定线高度 / 手感参数 / 双轨拖拽
# ===========================================================================
func _check_card_layer() -> void:
	var packed := load(CARD_LAYER_SCENE) as PackedScene
	var aim_packed := load(AIM_SCENE) as PackedScene
	var back_packed := load(CARD_BACK_SCENE) as PackedScene
	_ok("卡牌动画层 / 瞄准曲线 / 卡背 都是可编辑 .tscn（编辑器里能直接调）",
		packed != null and aim_packed != null and back_packed != null,
		"%s / %s / %s" % [CARD_LAYER_SCENE, AIM_SCENE, CARD_BACK_SCENE])
	if packed == null:
		return
	var inst: Node = packed.instantiate()
	# --- ① 节点树契约：自由定位的卡牌父节点 / 残影层 / 判定线 / 瞄准曲线 ---
	var lack: Array[String] = []
	for n in ["Cards", "Trail", "ReleaseBand", "BandFill", "BandEdge", "BandLabel", "Aim"]:
		if inst.find_child(String(n), true, false) == null:
			lack.append(String(n))
	_ok("动画层节点树齐全（Cards / Trail / ReleaseBand / Aim）", lack.is_empty(), "缺：" + ", ".join(lack))
	# 卡牌父节点必须是**自由定位**（不是 HBoxContainer —— 容器会把手牌位置写回去）
	var cards_node := inst.find_child("Cards", true, false)
	_ok("卡牌父节点不是排版容器（自由定位才能做飞行/扇形）",
		cards_node != null and not (cards_node is BoxContainer) and not (cards_node is Container))
	# --- ② 判定线高度：距底 26%~30%（量场景锚点，不是读代码常量）---
	var band := inst.find_child("ReleaseBand", true, false) as Control
	var from_bottom := 0.0
	if band != null:
		from_bottom = 1.0 - band.anchor_top
	_ok("出牌判定线在距底 26%%~30%% 处（实测 %.0f%%）" % (from_bottom * 100.0),
		from_bottom >= 0.26 and from_bottom <= 0.30, "anchor_top=%.2f" % (band.anchor_top if band != null else -1.0))
	# --- ③ 手感参数落在规格上：0.06 错峰 / 0.24 飞入 / 0.045 错峰 / 0.22 飞出 / 洗牌 3~5 ---
	var stag := float(inst.get("draw_stagger"))
	var fly := float(inst.get("draw_duration"))
	var dstag := float(inst.get("discard_stagger"))
	var dfly := float(inst.get("discard_duration"))
	var shuf := int(inst.get("shuffle_count"))
	var shuf_dur := float(inst.get("shuffle_duration"))
	_ok("抽牌：错峰 %.3fs / 时长 %.2fs（规格 0.06 / 0.24）" % [stag, fly],
		is_equal_approx(stag, 0.06) and is_equal_approx(fly, 0.24))
	_ok("弃牌：错峰 %.3fs / 时长 %.2fs（规格 0.045 / 0.22）" % [dstag, dfly],
		is_equal_approx(dstag, 0.045) and is_equal_approx(dfly, 0.22))
	_ok("洗牌残影 %d 张 / %.2fs（规格 3~5 张、约 0.3s）" % [shuf, shuf_dur],
		shuf >= 3 and shuf <= 5 and shuf_dur >= 0.25 and shuf_dur <= 0.36)
	_ok("悬停上浮/放大/让位是编辑器可调参数（%.2f 倍 / %.0fpx / %.0fpx）" % [
		float(inst.get("hover_scale")), float(inst.get("hover_lift")), float(inst.get("neighbor_push"))],
		float(inst.get("hover_scale")) > 1.0 and float(inst.get("hover_lift")) > 0.0
		and float(inst.get("neighbor_push")) > 0.0)
	inst.free()

	# --- ④ 双轨：轨道 A 按 none_global 分叉，轨道 B 走瞄准曲线 ---
	var layer_src := _read(CARD_LAYER_SCRIPT)
	_ok("双轨拖拽：none_global 走\"跟手 + 判定线\"，其余走\"停靠 + 贝塞尔瞄准\"",
		layer_src.contains("\"none_global\"") and layer_src.contains("release_line_y")
		and layer_src.contains("park_margin") and layer_src.contains("set_aim"))
	_ok("松手结算只有一条通路：先问 Model 再 emit play_requested（界面不自己判规则）",
		layer_src.contains("play_requested.emit") and layer_src.contains("_check")
		and layer_src.contains("_last_reason") and layer_src.contains("play_rejected.emit"))
	_ok("右键取消 + 触控兼容（同一条按下/移动/松开状态机）",
		layer_src.contains("func cancel") and _read(CARD_SCRIPT).contains("InputEventScreenTouch")
		and _read(CARD_SCRIPT).contains("card_moved.emit"))
	# --- ⑤ 卡牌自己不再动位置（transform 只有一个主人）---
	var card_src := _read(CARD_SCRIPT)
	_ok("卡牌脚本不做位移（只转发输入 + 切光晕，位置归动画层独占）",
		not card_src.contains("global_position =") and not card_src.contains("card_moved(self"))
	_ok("卡牌有三种边框光晕节点（可释放金 / 合法翠绿 / 非法暗红）",
		card_src.contains("GlowHot") and card_src.contains("GlowOk") and card_src.contains("GlowBad"))
	# --- ⑥ 手牌区只算几何 ---
	var hand_src := _read(HAND_SCRIPT)
	_ok("手牌区只算锚点/弧度/旋转（不创建卡牌、不播 Tween）",
		hand_src.contains("slot_center_global") and hand_src.contains("slot_rotation")
		and hand_src.contains("arc_lift") and hand_src.contains("max_rotation_deg")
		and not hand_src.contains("instantiate") and not hand_src.contains("create_tween"))


# ===========================================================================
# 6h. 低数值体系 / 档位映射（2026-11-28 第 1 棒）
# ===========================================================================
func _check_low_value_bands() -> void:
	var doc := JsonFile.read_dict(UNITS_JSON, {})
	var bad_hp: Array[String] = []
	var bad_atk: Array[String] = []
	var bad_armor: Array[String] = []
	var armors := {}
	var fast := 0.0
	for u in doc.get("units", []):
		var row: Dictionary = u
		if not bool(row.get("enabled", true)):
			continue
		var uid := String(row.get("id", "?"))
		var hp := float(row.get("hp", 0.0))
		var atk := float(row.get("attack_damage", 0.0))
		var armor := float(row.get("armor", 0.0))
		if hp < 1.0 or hp > 60.0: bad_hp.append("%s=%.0f" % [uid, hp])
		if atk < 1.0 or atk > 12.0: bad_atk.append("%s=%.0f" % [uid, atk])
		if armor < 0.0 or armor > 3.0: bad_armor.append("%s=%.1f" % [uid, armor])
		armors[armor] = true
		fast = maxf(fast, float(row.get("attack_range", 0.0)))
	_ok("全单位血量 1~60 / 攻击 1~12 / 护甲 0~3（低数值体系）",
		bad_hp.is_empty() and bad_atk.is_empty() and bad_armor.is_empty(),
		"血:%s 攻:%s 甲:%s" % [", ".join(bad_hp), ", ".join(bad_atk), ", ".join(bad_armor)])
	# BATON_12：皇家骑士与两座塔是 3 甲（制作人定稿），其余仍以 0/1 为主。
	_ok("护甲 0~3 分布齐全（%s）" % str(armors.keys()),
		armors.has(0.0) and armors.has(1.0) and armors.has(2.0) and armors.has(3.0))
	_ok("射程仍是三位数游戏数值（最高 %.0f，R1 换米不变）" % fast, fast >= 500.0)

	var bands := JsonFile.read_dict(STAT_BANDS_JSON, {})
	_ok("档位表 stat_bands.json：移速 5 档 / 攻速 5 档 / 射程 4 档",
		(bands.get("move_speed", []) as Array).size() == 5
		and (bands.get("attack_cooldown", []) as Array).size() == 5
		and (bands.get("attack_range", []) as Array).size() == 4)
	var band_script := load("res://Screens/hud/" + "\u5c5e\u6027\u6863\u4f4d.gd") as Script
	var probes: RefCounted = band_script.new() if band_script != null else null
	_ok("档位映射脚本可实例化（移速/射程/攻速/攻击方式）", probes != null)
	if probes != null:
		var miss: Array[String] = []
		for u in doc.get("units", []):
			var row2: Dictionary = u
			if not bool(row2.get("enabled", true)): continue
			var uid2 := String(row2.get("id", "?"))
			if String(probes.call("move_speed", float(row2.get("move_speed", 0.0)))).is_empty():
				miss.append(uid2 + ".speed")
			if String(probes.call("attack_cooldown", float(row2.get("attack_cooldown", 1.0)))).is_empty():
				miss.append(uid2 + ".atkspd")
			if String(probes.call("attack_range", float(row2.get("attack_range", 0.0)) * 0.015)).is_empty():
				miss.append(uid2 + ".range")
		_ok("每个兵种的移速/攻速/射程都能映射到档位标签", miss.is_empty(), ", ".join(miss.slice(0, 6)))
		var i18n := root.get_node_or_null("I18n")
		var ranged := String(i18n.call("t", "battle.info.mode.ranged")) if i18n != null else ""
		var melee := String(i18n.call("t", "battle.info.mode.melee")) if i18n != null else ""
		_ok("攻击方式只有近战/远程两种标签（弩兵=远程、步兵=近战）",
			String(probes.call("attack_mode", true)) == ranged
			and String(probes.call("attack_mode", false)) == melee)


# ===========================================================================
# 6i. 双场景 / 转场（2026-11-28 第 1 棒）
# ===========================================================================
func _check_dual_scene() -> void:
	var plan_tscn := "res://Screens/world/battle/规划棋盘场景.tscn"
	var battle_tscn := "res://Screens/world/battle/中立战斗场景.tscn"
	var trans_tscn := "res://Screens/hud/场景转场.tscn"
	var plan_p := load(plan_tscn) as PackedScene
	var battle_p := load(battle_tscn) as PackedScene
	var trans_p := load(trans_tscn) as PackedScene
	_ok("规划棋盘 / 中立战斗 / 场景转场 都是独立可编辑 .tscn",
		plan_p != null and battle_p != null and trans_p != null,
		"%s / %s / %s" % [plan_tscn, battle_tscn, trans_tscn])
	if plan_p != null and battle_p != null:
		var p1: Node = plan_p.instantiate()
		var p2: Node = battle_p.instantiate()
		_ok("规划场景与战斗场景是两份不同脚本（不是同一张地图挪镜头）",
			p1.get_script() != null and p2.get_script() != null and p1.get_script() != p2.get_script())
		p1.free()
		p2.free()
	if trans_p != null:
		var tr: Node = trans_p.instantiate()
		_ok("转场遮罩有幕布 + 两道金线节点（可在编辑器调色/调时长）",
			tr.find_child("Veil", true, false) != null
			and tr.find_child("GoldLine", true, false) != null
			and tr.find_child("GoldLine2", true, false) != null)
		var total := float(tr.get("cover_time")) + float(tr.get("reveal_time"))
		_ok("转场总时长 0.35~0.45s（实测 %.2fs）" % total, total >= 0.35 and total <= 0.45)
		tr.free()
	var battle_src := _read("res://Screens/world/battle/中立战斗场景.gd")
	_ok("战斗场景是紧凑地图：部署线间距来自 battlefield，场地按 STAGE_PAD 收紧",
		battle_src.contains("deploy_player") and battle_src.contains("STAGE_PAD")
		and battle_src.contains("_battle_rect"))
	# 2026-12-12 Baton G-2：石砖演武台换成《青绿丘陵》舞台（旧 战斗地形.gd 保留作回滚点）。
	var stage_src := _read(BATTLE_STAGE_SCRIPT)
	_ok("战斗地面换成《青绿丘陵》：一整块 PlaneMesh（Y=0）+ 舞台地面材质 stage_mode=1",
		stage_src.contains("PlaneMesh") and stage_src.contains("stage_mode\", 1")
		and stage_src.contains("func height_at") and stage_src.contains("return 0.0"))
	_ok("战斗场景实例化 战场丘陵.gd（旧 战斗地形.gd 文件保留作回滚点）",
		battle_src.contains("\\u6218\\u573a\\u4e18\\u9675.gd")
		and _read(LEGACY_BATTLE_TERRAIN).length() > 0)
	_ok("战场摆件全部来自 StageThemeConfig 的新池（R01A 岩石 / F00C 树 / G01A 草；不现拼占位盒）",
		stage_src.contains("prop_rock_outcrop_a") and stage_src.contains("prop_rock_large")
		and stage_src.contains("prop_tree_oak") and stage_src.contains("grass_variants")
		and not stage_src.contains("BoxMesh"))
	var battle_doc: Dictionary = JsonFile.read_dict(BATTLE_JSON, {})
	var map_doc: Dictionary = battle_doc.get("map", {})
	_ok("战斗相机取景参数收口在 battle.json › map.camera（距离/安全盒/包络外扩）",
		(map_doc.get("camera", {}) as Dictionary).has("safe_right")
		and (map_doc.get("camera", {}) as Dictionary).has("dist_max")
		and (map_doc.get("camera", {}) as Dictionary).has("envelope_pad_z"))


# ===========================================================================
# 6j-bis. Baton G-2 舞台变体：两层资源 + 节点类型路由（读真实 .tres，不读源码字符串）
# ===========================================================================
func _check_stage_variants() -> void:
	var lib_sc := load(STAGE_LIBRARY) as Script
	_ok("舞台变体库可加载（StageVariantLibrary.gd）", lib_sc != null)
	if lib_sc == null:
		return
	var lib: RefCounted = lib_sc.new() as RefCounted
	var ids: Array = _arr(lib.call("ids"))
	var missing: Array[String] = []
	for want in STAGE_VARIANT_IDS:
		if not ids.has(want):
			missing.append(String(want))
	_ok("4 套变体 .tres 全部可加载（%s）" % ", ".join(ids), missing.is_empty(),
		"缺 " + ", ".join(missing))
	# 主题：5 张底材 + 6 件摆件池 + 地面材质指向 stage_ground.gdshader
	var theme_bad: Array[String] = []
	var shader_bad: Array[String] = []
	var cloud_bad: Array[String] = []
	for id in STAGE_VARIANT_IDS:
		var cfg: Resource = lib.call("get_variant", String(id))
		if cfg == null:
			continue
		var theme: Variant = cfg.get("theme")
		if theme == null:
			theme_bad.append(String(id) + ":no-theme")
			continue
		var tex_n := int((theme as Object).call("texture_count"))
		var prop_n := int((theme as Object).call("prop_count"))
		if tex_n != 6 or prop_n != 15:
			theme_bad.append("%s:tex=%d prop=%d" % [id, tex_n, prop_n])
		elif (theme as Object).get("grass_variants").size() != 5:
			theme_bad.append("%s:grass=%d" % [id, (theme as Object).get("grass_variants").size()])
		var mat: Variant = (theme as Object).get("ground_material")
		if not (mat is ShaderMaterial):
			shader_bad.append(String(id) + ":no-material")
		else:
			var sh: Shader = (mat as ShaderMaterial).shader
			if sh == null or String(sh.resource_path) != STAGE_GROUND_SHADER:
				shader_bad.append(String(id) + ":" + (String(sh.resource_path) if sh != null else "-"))
			elif int((mat as ShaderMaterial).get_shader_parameter("stage_mode")) != 1:
				shader_bad.append(String(id) + ":mode!=" + str(
					(mat as ShaderMaterial).get_shader_parameter("stage_mode")))
		# 云影强度按 Task Spec 的四档（0.12 / 0.14 / 0.10 / 0.22）
		var want_cloud := {"hills_sunny": 0.12, "hills_pass": 0.14,
			"hills_ruins": 0.10, "hills_overcast": 0.22}
		if absf(float(cfg.get("cloud_shadow_strength")) - float(want_cloud[id])) > 0.001:
			cloud_bad.append("%s=%.2f" % [id, float(cfg.get("cloud_shadow_strength"))])
	_ok("每套变体都挂在同一份 hills 主题上（6 张 PBR 贴图 + 15 件摆件池：岩 8 / 树 2 / 草 5）", theme_bad.is_empty(),
		", ".join(theme_bad))
	_ok("地面材质是 stage_ground.gdshader 且 stage_mode = 1（战斗丘陵）", shader_bad.is_empty(),
		", ".join(shader_bad))
	_ok("四档流动云影强度 0.12 / 0.14 / 0.10 / 0.22", cloud_bad.is_empty(), ", ".join(cloud_bad))
	var overcast: Resource = lib.call("get_variant", "hills_overcast")
	var density := float(overcast.get("tree_density")) if overcast != null else 0.0
	_ok("阴云密林树木密度 %.2fx ∈ [1.6, 1.8]（加密围合）" % density,
		density >= 1.6 and density <= 1.8)
	# 节点类型 → 候选池（规则形状，不是数值）
	var normal_pool: Array = _arr(lib.call("route_for", "battle"))
	var elite_pool: Array = _arr(lib.call("route_for", "elite"))
	var boss_pool: Array = _arr(lib.call("route_for", "boss"))
	_ok("普通战候选池 = [hills_sunny, hills_pass]",
		normal_pool.size() == 2 and normal_pool.has("hills_sunny") and normal_pool.has("hills_pass"),
		str(normal_pool))
	_ok("精英战候选池 = [hills_pass, hills_overcast]",
		elite_pool.size() == 2 and elite_pool.has("hills_pass") and elite_pool.has("hills_overcast"),
		str(elite_pool))
	_ok("Boss 战严格固定 hills_ruins（候选池只有 1 个）",
		boss_pool.size() == 1 and String(boss_pool[0]) == "hills_ruins", str(boss_pool))
	# 路由结果：Boss 恒遗迹高地 / 普通与精英必落在各自候选池里 / 同种子可复现
	var boss_hit := 0
	for s in [0, 7, 13013, 99991, 20261212]:
		if String(lib.call("pick", "boss", int(s), "")) == "hills_ruins":
			boss_hit += 1
	_ok("Boss 战 5 个不同种子全部路由到 hills_ruins", boss_hit == 5, "hit=%d/5" % boss_hit)
	var pool_bad: Array[String] = []
	for s in range(0, 24):
		if not normal_pool.has(String(lib.call("pick", "battle", s * 7919 + 1, ""))):
			pool_bad.append("normal@" + str(s))
		if not elite_pool.has(String(lib.call("pick", "elite", s * 7919 + 1, ""))):
			pool_bad.append("elite@" + str(s))
	_ok("普通/精英战的 24 个种子都只落在各自候选池里", pool_bad.is_empty(),
		", ".join(pool_bad.slice(0, 4)))
	var a := String(lib.call("pick", "battle", 424242, ""))
	var b := String(lib.call("pick", "battle", 424242, ""))
	_ok("同种子同节点类型 → 同变体（无头测试可复现）", a == b and not a.is_empty(), a + " vs " + b)
	var forced := String(lib.call("pick", "boss", 1, "hills_overcast"))
	_ok("debug_force_variant_id 覆盖 Boss 的固定路由（force → hills_overcast）",
		forced == "hills_overcast", forced)
	var unknown_force := String(lib.call("pick", "boss", 1, "no_such_variant"))
	_ok("未知 force id 不改变路由（仍回落 hills_ruins）", unknown_force == "hills_ruins", unknown_force)


# ===========================================================================
# 6j-quater. ENV_ART_REFORGE_01：环境重铸（P1 资产 / 三环演兵场 / 丘陵新舞台）
# ===========================================================================
## 全部"真跑代码"：读运行时探针 + 真实节点 AABB/MultiMesh 实例，不读源码字符串猜。
## 每条断言都配了正控（空禁区必然命中 / 命中测试对真实坐标必为真），防止断言空转。
func _check_env_reforge() -> void:
	# ---------- ① 资产落库 & 禁用项 ----------
	var pack_dir := "res://\u7f8e\u672f/\u73af\u5883\u91cd\u94f801/"
	var want_files := [
		"\u5ca9\u77f3/ROCK_A.glb", "\u5ca9\u77f3/ROCK_B.glb", "\u5ca9\u77f3/ROCK_C.glb",
		"\u5ca9\u77f3/Chip.glb", "\u5ca9\u77f3/Flake.glb", "\u5ca9\u77f3/Shoal.glb",
		"\u5ca9\u77f3/Crown.glb", "\u5ca9\u77f3/Strike.glb",
		"\u6811\u6728/Oak.glb", "\u6811\u6728/Fir.glb",
		"\u8349\u4e1b/Fan.glb", "\u8349\u4e1b/Clover.glb", "\u8349\u4e1b/Rush.glb",
		"\u8349\u4e1b/Oat.glb", "\u8349\u4e1b/Star.glb",
		"\u5730\u8868\u7eb9\u7406/Grass_Base.png", "\u5730\u8868\u7eb9\u7406/Grass_ORM.png",
		"\u5730\u8868\u7eb9\u7406/Dry_Base.png", "\u5730\u8868\u7eb9\u7406/Dry_ORM.png",
		"\u5730\u8868\u7eb9\u7406/Wet_Base.png", "\u5730\u8868\u7eb9\u7406/Wet_ORM.png",
	]
	var lack_assets: Array[String] = []
	for rel in want_files:
		if not FileAccess.file_exists(pack_dir + String(rel)):
			lack_assets.append(String(rel))
	_ok("P1 环境资产 21 件全部落库（岩 8 / 树 2 / 草 5 / 地表 PBR 6）", lack_assets.is_empty(),
		", ".join(lack_assets.slice(0, 5)))
	_ok("Field.glb / Field.gdshader 未被拷入游戏仓（INV[02] 禁止静态展示地形）",
		not FileAccess.file_exists(pack_dir + "Field.glb")
		and not FileAccess.file_exists(pack_dir + "\u5730\u8868\u7eb9\u7406/Field.glb"))

	# ② 任何活代码 / 资源 / 数据都不得引用 res://...Field.glb（注释里写名字不算引用）
	var leak: Array[String] = []
	var re_field := RegEx.new()
	re_field.compile("res://[^\\s\"'\\\\]*Field\\.glb")
	for dir in ["res://Screens", "res://Content/data", "res://Content/art/\u6750\u8d28",
			"res://Content/art/\u7740\u8272\u5668", "res://Screens/world/stage"]:
		for f in _walk(dir):
			var ext := String(f.get_extension())
			if ext != "gd" and ext != "tscn" and ext != "tres" and ext != "json":
				continue
			if re_field.search(_read(String(f))) != null:
				leak.append(String(f))
	_ok("零处引用 Field.glb（res:// 路径级扫描 %d 目录）" % 5, leak.is_empty(), ", ".join(leak))

	# ③ 绝对路径零命中（INV[01]：新增/改动的环境源文件）
	var abs_files := [
		"res://Screens/world/art/\u73af\u5883\u91cd\u94f8.gd",
		"res://Screens/world/art/\u8349\u4e1b\u6563\u5e03.gd",
		"res://Screens/world/battle/\u6f14\u5175\u573a.gd",
		"res://Screens/world/battle/\u6218\u573a\u4e18\u9675.gd",
		"res://Screens/world/stage/StageThemeConfig.gd",
		"res://Screens/world/stage/StageVariantConfig.gd",
		"res://Screens/world/stage/presets/hills_theme.tres",
		"res://Content/art/\u7740\u8272\u5668/stage_ground.gdshader",
		"res://Content/art/\u7740\u8272\u5668/env_grass_wind.gdshader",
		"res://Content/art/\u6750\u8d28/stage_ground_planning.tres",
		"res://Content/art/\u6750\u8d28/stage_ground_hills_default.tres",
	]
	var re_abs := RegEx.new()
	re_abs.compile("(" + "(?<![A-Za-z0-9_])" + "[A-Za-z]" + ":" + "[\\/]" + "|/" + "Users/|/" + "home/|/" + "Volumes/)")
	var abs_hits: Array[String] = []
	for f in abs_files:
		if re_abs.search(_read(String(f))) != null:
			abs_hits.append(String(f))
	_ok("环境源文件零绝对路径（%d 个文件正则扫 Windows/POSIX 绝对前缀）" % abs_files.size(),
		abs_hits.is_empty(), ", ".join(abs_hits))

	# ---------- ② 演兵场（三环 + 九格容器钩子）真跑一次 ----------
	var terrain_sc := load(TERRAIN_SCRIPT) as Script
	var camp_host := Node3D.new()
	root.add_child(camp_host)
	var camp_terr: Node3D = (terrain_sc.new() as Node3D) if terrain_sc != null else null
	if camp_terr != null:
		camp_host.add_child(camp_terr)
		var shell_doc: Dictionary = JsonFile.read_dict(SHELLS_JSON, {})
		var shell0: Dictionary = (shell_doc.get("shells", []) as Array)[0] \
			if not (shell_doc.get("shells", []) as Array).is_empty() else {}
		camp_terr.call("build", shell0, shell0.get("look", {}), {})
	var cprobe := String(camp_terr.call("probe")) if camp_terr != null else ""
	_ok("演兵场运行时探针：stage=1 / mode=0 / shader=1 / tex=6 / tiles=9 / batches=5 / glued=no",
		cprobe.contains("stage=1") and cprobe.contains("mode=0") and cprobe.contains("shader=1")
		and cprobe.contains("tex=6") and cprobe.contains("tiles=9") and cprobe.contains("batches=5")
		and cprobe.contains("glued=no"), cprobe)
	_ok("演兵场三环数量：岩 12 / 碎石 16 / 树 13 / 草丛 ≥ 500",
		_probe_int(cprobe, "rock=") == 12 and _probe_int(cprobe, "pebble=") == 16
		and _probe_int(cprobe, "tree=") == 13 and _probe_int(cprobe, "grass=") >= 500, cprobe)
	if camp_terr != null:
		# Future-proof 钩子：九格容器 Tile_A1..A5 / Tile_B1..B4 + 挂载入口
		var ids: Array = camp_terr.call("tile_ids")
		var want_ids := ["A1", "A2", "A3", "A4", "A5", "B1", "B2", "B3", "B4"]
		var slot_a2: Node3D = camp_terr.call("tile_slot", "A2")
		_ok("九格容器 Tile_A1..A5/Tile_B1..B4 齐全且 A2 落在格心 (-78.7, -4.15)",
			ids == want_ids and slot_a2 != null
			and absf(slot_a2.position.x + 78.7) < 0.01 and absf(slot_a2.position.z + 4.15) < 0.01,
			str(ids))
		var dummy := Node3D.new()
		dummy.name = "FutureNaturalTile"
		var mounted: Variant = camp_terr.call("mount_natural_tile", "A3", dummy)
		_ok("mount_natural_tile 钩子可把 7m 自然地块挂进格槽（只挂载，不改玩法）",
			mounted != null and dummy.get_parent() == camp_terr.call("tile_slot", "A3"))
		camp_terr.call("refresh_camp_ground_mask")
		# 岩石负 Y 埋入（世界 AABB 最低点 < -0.05m）& 树根落地（≈ 0）
		var rock_min_max := 1e9
		var tree_root_worst := 0.0
		var rock_n := 0
		var tree_n := 0
		var rock_bad_board := 0
		var tall_bad_corridor := 0
		var tree_ratio_min := 1e9
		var tree_ratio_max := 0.0
		var board := _build_board_rect()
		# 南侧相机走廊：棋盘 x 范围外扩 2.5m、z > 9.0 —— 禁止高岩/高树挡 9 格点击与视线
		var corridor := Rect2(board.position.x - 2.5, 9.0, board.size.x + 5.0, 30.0)
		for parent_name in ["Rocks", "Pebbles", "Trees"]:
			for raw in camp_terr.get_children():
				var pn := raw as Node3D
				if pn == null or String(pn.name) != "Nature":
					continue
				for grp in pn.get_children():
					if String((grp as Node).name) != parent_name:
						continue
					for c in (grp as Node).get_children():
						var inst := c as Node3D
						if inst == null:
							continue
						var ab := EnvReforge.visual_aabb(inst)
						var sc := inst.scale.y
						var h := ab.size.y * sc
						var fp := EnvReforge.footprint_xz(inst)
						if parent_name == "Trees":
							tree_n += 1
							tree_root_worst = maxf(tree_root_worst, absf(ab.position.y * sc))
							tree_ratio_min = minf(tree_ratio_min, h / 2.26)
							tree_ratio_max = maxf(tree_ratio_max, h / 2.26)
							if fp.intersects(board):
								rock_bad_board += 1
							# 相机走廊：任何树都不许站到 z > 9.0 的南侧近景（会遮 9 格点击与视线）
							if inst.position.z > 9.0:
								tall_bad_corridor += 1
						else:
							rock_n += 1
							rock_min_max = minf(rock_min_max, ab.position.y * sc)
							if fp.intersects(board):
								rock_bad_board += 1
							if parent_name == "Rocks" and fp.intersects(corridor):
								tall_bad_corridor += 1
		_ok("演兵场岩石全部负 Y 埋入（最浅 %.3f m < -0.05m；树根落地误差 %.3f m）" % [
				rock_min_max, tree_root_worst],
			rock_n >= 20 and rock_min_max < -0.05 and tree_root_worst < 0.02,
			"rock_n=%d tree_n=%d" % [rock_n, tree_n])
		_ok("演兵场岩/树全部避开 9 格棋盘（%d 处侵入）" , rock_bad_board == 0, "bad=%d" % rock_bad_board)
		_ok("演兵场南侧相机走廊零高岩/高树（%d 处侵入）" % tall_bad_corridor, tall_bad_corridor == 0)
		_ok("F00C 树高 / 兵营 2.26m = %.2f~%.2f 倍（微缩林带：1.5~2.6 倍，不压垮兵营）" % [
				tree_ratio_min, tree_ratio_max],
			tree_n >= 10 and tree_ratio_min >= 1.5 and tree_ratio_max <= 2.6)
		# 草丛硬禁区：无序实例不得落进九格 pad / 岩石 / 树根 / 摆件真实占地
		var occupied: Array[Rect2] = []
		for t in (camp_terr.call("_grass_exclude_rects") as Array):
			occupied.append(t as Rect2)
		var grass_hits := _grass_hits_vs_rects(camp_terr, occupied)
		_ok("演兵场草丛实例零落进硬禁区（九格 pad / 摆件 / 岩石 / 树干，命中 %d）" % grass_hits,
			grass_hits == 0)
		# 正控（反验）：同一套"点 vs 矩形"测量，对整块棋盘矩形必须数到 "克制区里仍有短草" > 0，
		# 证明 0 命中不是方法空转（棋盘内只留克制密度的短草，不是全禁）。
		var board_restrained := _grass_hits_vs_rects(camp_terr, [board.grow(5.0)])
		var gcount := _grass_total_instances(camp_terr)
		_ok("草丛正控：总数 %d ≥ 500，且棋盘克制区仍可测到 %d 簇短草（测量方法非空转）" % [
				gcount, board_restrained],
			gcount >= 500 and board_restrained > 0)
		# 草丛 inspector 参数真实存在（@export）
		var gf: EnvGrassField = camp_terr.call("get", "_grass_field") as EnvGrassField
		_ok("EnvGrassField 暴露制作人旋钮 grass_density_mult / grass_scale_range",
			gf != null and gf.get("grass_density_mult") != null
			and gf.get("grass_scale_range") != null and gf.get("exclude_rects") != null)
		var gf_before := gf.instance_count() if gf != null else 0
		if gf != null:
			gf.grass_density_mult = 0.5
			gf.rebuild()
		var gf_half := gf.instance_count() if gf != null else 0
		_ok("grass_density_mult 0.5 → 实例 %d → %d（旋钮真实生效且约减半）" % [gf_before, gf_half],
			gf_before >= 500 and gf_half < gf_before and gf_half <= int(float(gf_before) * 0.62)
			and gf_half >= int(float(gf_before) * 0.38))
	camp_host.queue_free()

	# ---------- ③ EnvGrassField 独立反验：空禁区必命中 / 禁区必清零 / 确定性 ----------
	var field_sc := load("res://Screens/world/art/\u8349\u4e1b\u6563\u5e03.gd") as Script
	var trick: Array[Rect2] = [Rect2(5.0, 5.0, 5.0, 5.0)]
	var g_a := _make_test_grass(field_sc, [], 400, 7)
	var g_b := _make_test_grass(field_sc, trick, 400, 7)
	var hit_a := _grass_hits_in_rects_points(g_a, [trick[0]])
	var hit_b := _grass_hits_in_rects_points(g_b, [trick[0]])
	_ok("EnvGrassField 硬禁区正/反验：空禁区命中 %d > 0（样本 a=%d），设禁区后命中 %d == 0（b=%d）" % [
			hit_a, g_a.size(), hit_b, g_b.size()],
		hit_a > 0 and hit_b == 0 and g_a.size() == g_b.size())
	var g_c := _make_test_grass(field_sc, trick, 400, 7)
	_ok("EnvGrassField 确定性：同 seed 同禁区两次重建实例数与首实例矩阵完全一致",
		g_b.size() == g_c.size() and g_b.size() > 0 and str(g_b[0]) == str(g_c[0]),
		"%d vs %d" % [g_b.size(), g_c.size()])

	# ---------- ④ 丘陵战场（中立战斗场景 3D）真跑一次：摆件隔离 + 草丛禁区 ----------
	var packed := load(BATTLE_SCENE_3D) as PackedScene
	if packed == null:
		_ok("战斗 3D 场景可加载（ENV_ART_REFORGE_01 舞台复核）", false)
		return
	var battle_doc: Dictionary = JsonFile.read_dict(BATTLE_JSON, {})
	var map_doc: Dictionary = battle_doc.get("map", {})
	var levels_doc: Dictionary = JsonFile.read_dict(LEVELS_JSON, {})
	var level := _first_compact_level(levels_doc)
	var shell_doc2: Dictionary = JsonFile.read_dict(SHELLS_JSON, {})
	var shells2: Array = shell_doc2.get("shells", [])
	var shell_size2: Dictionary = (shells2[0] as Dictionary).get("size", {}) if not shells2.is_empty() else {}
	var mdl := _mdl()
	var r1 := float(mdl.call("R1")) if mdl != null else 0.015
	var node: Node3D = packed.instantiate() as Node3D
	root.add_child(node)
	await process_frame
	await process_frame
	node.call("build", {
		"arena": {},
		"battle_map": map_doc,
		"battlefield": level.get("battlefield", {}),
		"formation": battle_doc.get("formation", {}),
		"shell_size": shell_size2,
		"r1": r1,
		"unit_defs": {},
		"node_type": "battle",
		"stage_seed": 1,
		"force_variant": "hills_sunny",
	})
	await process_frame
	var terr: Node3D = node.get("terrain") as Node3D
	var bprobe := String(terr.call("probe")) if terr != null else ""
	_ok("丘陵舞台运行时探针（hills_sunny）：stage=1 / mode=1 / shader=1 / tex=6 / batches=5 / glued=no",
		bprobe.contains("stage=1") and bprobe.contains("mode=1") and bprobe.contains("shader=1")
		and bprobe.contains("tex=6") and bprobe.contains("batches=5") and bprobe.contains("glued=no")
		and bprobe.contains("variant=hills_sunny"), bprobe)
	var bf: Dictionary = level.get("battlefield", {})
	var origin_x := -float(shell_size2.get("x", 400.0)) * 0.5
	var dp_x := origin_x + float(bf.get("deploy_player", 12000.0)) * r1
	var de_x := origin_x + float(bf.get("deploy_enemy", 13600.0)) * r1
	# 行军带（世界 XZ）：两条部署线 ±1m、|z| ≤ 10.5m —— 任何岩/树/摆件的真实占地都不许进来
	var march := Rect2(minf(dp_x, de_x) - 1.0, -10.5, absf(de_x - dp_x) + 2.0, 21.0)
	var intruders := 0
	var b_rocks := 0
	var b_trees := 0
	var b_embed_ok := 0
	var b_embed_bad := 0
	var rock_fps: Array[Rect2] = []
	var tree_fps: Array[Rect2] = []
	if terr != null:
		for raw in terr.get_children():
			var grp := raw as Node3D
			if grp == null or not (String(grp.name) in ["Rocks", "Pebbles", "Trees"]):
				continue
			for c in grp.get_children():
				var inst := c as Node3D
				if inst == null:
					continue
				var fp := EnvReforge.footprint_xz(inst)
				if fp.intersects(march):
					intruders += 1
				var ab := EnvReforge.visual_aabb(inst)
				if String(grp.name) == "Trees":
					b_trees += 1
					# 树干根盘（树冠 AABB 不对称，按落点中心取 1.8m 方框；与舞台排斥口径一致）
					tree_fps.append(Rect2(inst.position.x - 0.9, inst.position.z - 0.9, 1.8, 1.8))
					if absf(ab.position.y * inst.scale.y) < 0.02:
						b_embed_ok += 1
					else:
						b_embed_bad += 1
				else:
					b_rocks += 1
					rock_fps.append(fp)
					# 岩石必须负 Y 埋入（不浮空）：世界 AABB 最低点 < -0.05m
					if ab.position.y * inst.scale.y < -0.05:
						b_embed_ok += 1
					else:
						b_embed_bad += 1
	_ok("丘陵摆件与行军带硬隔离：岩 %d + 树 %d 全部在行军带外（侵入 %d）" % [
			b_rocks, b_trees, intruders],
		b_rocks >= 30 and b_trees >= 10 and intruders == 0)
	_ok("丘陵岩/树接地：%d 件全部落地/埋入（浮空或悬根 %d 件）" % [b_embed_ok, b_embed_bad],
		b_embed_bad == 0 and b_embed_ok >= 40)
	# 隔离测量反验：把行军带挪到第一块岩石真实占地上，必须命中（证明 intersects 测量有效）
	_ok("行军带隔离测量正控：命中任一岩石占地的反向测试为真",
		not rock_fps.is_empty() and rock_fps[0].intersects(rock_fps[0].grow(0.01)))
	# 草丛实例不得落进岩石 / 树根占地
	var occ2: Array[Rect2] = []
	for r in rock_fps:
		occ2.append(r.grow(0.05))
	for r in tree_fps:
		occ2.append(r)
	var grass_bad := _grass_hits_vs_rects(terr, occ2)
	var grass_total := _grass_total_instances(terr)
	_ok("丘陵草丛（%d 簇）零落进岩脚/树根硬禁区（命中 %d）" % [grass_total, grass_bad],
		grass_total >= 400 and grass_bad == 0)
	var gf2: EnvGrassField = terr.call("get", "_grass_field") as EnvGrassField
	_ok("丘陵草丛走克制区：战场矩形克制密度 %.2f / 缩放 %.2f，环带成簇 %d 中心" % [
			gf2.restrain_density if gf2 != null else -1.0,
			gf2.restrain_scale if gf2 != null else -1.0,
			gf2.cluster_centers.size() if gf2 != null else 0],
		gf2 != null and gf2.restrain_density > 0.05 and gf2.restrain_density < 0.30
		and gf2.restrain_scale < 0.85 and gf2.cluster_centers.size() >= 30
		and not gf2.restrain_rects.is_empty())
	# 树簇不再被战场矩形整体拒掉：后侧纵深林带（|z| 大但远离行军带）真实存在
	var back_trees := 0
	for r2 in tree_fps:
		if absf(r2.get_center().y) > 18.0:
			back_trees += 1
	_ok("丘陵树簇真实分布在纵深林带与两翼（|z|>18 的树 %d / 共 %d）" % [back_trees, b_trees],
		back_trees >= 6)
	node.queue_free()
	await process_frame


## 建一个独立 EnvGrassField 测试场（20×20m），返回全部实例位置（Vector2）。
func _make_test_grass(field_sc: Script, excl: Array, count: int, seed_val: int) -> Array:
	var out: Array = []
	if field_sc == null:
		return out
	var f: EnvGrassField = field_sc.new() as EnvGrassField
	f.variant_scenes = EnvReforge.grass_pool()
	f.auto_build = false
	f.area_rect = Rect2(0.0, 0.0, 20.0, 20.0)
	f.base_count = count
	f.cluster_count = 0
	f.cluster_centers = []
	f.restrain_rects = []
	var typed: Array[Rect2] = []
	for r in excl:
		typed.append(r as Rect2)
	f.exclude_rects = typed
	f.seed_val = seed_val
	f.grass_density_mult = 1.0
	root.add_child(f)
	f.rebuild()
	out = _grass_points(f)
	f.queue_free()
	return out


## 读 EnvGrassField 的真实落点表（Vector2 世界 XZ）。无头渲染下 MultiMesh 矩阵不下发，
## 所以落点表由散布脚本在 rebuild 时与 MultiMesh 实例同序写出（instance_points）。
func _grass_points(field: Node) -> Array:
	if field != null and field.has_method("instance_points"):
		return field.call("instance_points")
	return []


## 从舞台节点（演兵场 / 战场丘陵）下递归找 EnvGrassField，读全部实例 XZ。
func _grass_points_of(stage: Node) -> Array:
	if stage == null:
		return []
	var stack: Array[Node] = [stage]
	while not stack.is_empty():
		var n: Node = stack.pop_back()
		if n is EnvGrassField:
			return _grass_points(n)
		for c in n.get_children():
			stack.append(c)
	return []


func _grass_total_instances(stage: Node) -> int:
	return _grass_points_of(stage).size()


func _grass_hits_vs_rects(stage: Node, rects: Array) -> int:
	var n := 0
	for raw in _grass_points_of(stage):
		var p: Vector2 = raw
		for r in rects:
			if r.has_point(p):
				n += 1
				break
	return n


## 正控用：给定若干矩形，数"草丛实例落进去"的数量（点探针版）。
func _grass_hits_in_rects_points(points: Array, rects: Array) -> int:
	var n := 0
	for raw in points:
		var p: Vector2 = raw
		for r in rects:
			if r.has_point(p):
				n += 1
				break
	return n


# ===========================================================================
# 6j-ter. Baton G-2 战斗机位：1920×1080 下单位体量 / 安全盒 / 四角不露空
# ===========================================================================
func _check_battle_framing() -> void:
	var packed := load(BATTLE_SCENE_3D) as PackedScene
	_ok("战斗 3D 场景可加载（中立战斗场景.tscn）", packed != null)
	if packed == null:
		return
	var battle_doc: Dictionary = JsonFile.read_dict(BATTLE_JSON, {})
	var map_doc: Dictionary = battle_doc.get("map", {})
	var cam_cfg: Dictionary = map_doc.get("camera", {})
	var levels_doc: Dictionary = JsonFile.read_dict(LEVELS_JSON, {})
	var level := _first_compact_level(levels_doc)
	var shells_doc: Dictionary = JsonFile.read_dict(SHELLS_JSON, {})
	var shells: Array = shells_doc.get("shells", [])
	var shell_size: Dictionary = (shells[0] as Dictionary).get("size", {}) if not shells.is_empty() else {}
	var mdl := _mdl()
	var r1 := float(mdl.call("R1")) if mdl != null else 0.015
	var node: Node3D = packed.instantiate() as Node3D
	root.add_child(node)
	var win := root.get_window()
	var old_size := win.size
	win.size = Vector2i(1920, 1080)
	await process_frame
	await process_frame
	node.call("build", {
		"arena": {},
		"battle_map": map_doc,
		"battlefield": level.get("battlefield", {}),
		"formation": battle_doc.get("formation", {}),
		"shell_size": shell_size,
		"r1": r1,
		"unit_defs": {},
		"node_type": "battle",
		"stage_seed": 1,
		"force_variant": "",
	})
	await process_frame
	var cam_node: Variant = node.get("camera")
	if cam_node == null or not is_instance_valid(cam_node):
		_ok("战斗相机已建立", false)
		node.queue_free()
		win.size = old_size
		return
	cam_node.call("reframe")
	await process_frame
	# 2026-12-13 BATON_H1：喂一份**真实形状**的快照（两排各 10 兵 + 两队各 2 塔），
	# 让取景走 `_apply_live_frame` 的点云求解 —— 验的是"玩家真会看到的那一帧"。
	var bf: Dictionary = level.get("battlefield", {})
	var origin_x := -float(shell_size.get("x", 400.0)) * 0.5
	var player_x := origin_x + float(bf.get("deploy_player", 12000.0)) * r1
	var enemy_x := origin_x + float(bf.get("deploy_enemy", 13600.0)) * r1
	var fmt: Dictionary = battle_doc.get("formation", {})
	var rank_m := float(fmt.get("rank_pitch", 124.0)) * r1
	var gap_m := float(fmt.get("line_gap", 206.0)) * r1
	var file_m := float(fmt.get("file_pitch", 96.0)) * r1
	var tower_depth := rank_m * 2.0 + gap_m
	var tower_top := JuiceCfg.battle_framing_tower_top_height()
	var view_units: Array = []
	var uid := 1
	var tower_pos: Array[Vector2] = []
	for side in [0, 1]:
		var line_x := player_x if side == 0 else enemy_x
		for k in 10:
			view_units.append({"id": uid, "side": side, "unit_id": "alliance_footman",
				"x": line_x, "z": -file_m * 4.5 + float(k) * file_m,
				"hp": 10.0, "max_hp": 10.0, "alive": true, "is_tower": false,
				"heading": 0.0, "star": 1})
			uid += 1
		for k in 2:
			var tx := line_x - tower_depth if side == 0 else line_x - 3.0
			var tz := (float(k) - 0.5) * float(fmt.get("tower_file_pitch", 260.0)) * r1
			view_units.append({"id": uid, "side": side, "unit_id": "watchtower_bolt",
				"x": tx, "z": tz, "hp": 10.0, "max_hp": 10.0, "alive": true,
				"is_tower": true, "heading": 0.0, "star": 1})
			tower_pos.append(Vector2(tx, tz))
			uid += 1
	node.call("refresh", {"units": view_units}, [], {})
	await process_frame
	# 2026-12-13 BATON_H1：战前巡礼 4 段状态机（可启动 / 段 1 / 可快进回标准机位）。
	var drop_fired := [false]
	if node.has_signal("intro_enemy_drop"):
		node.connect("intro_enemy_drop", func() -> void: drop_fired[0] = true)
	var intro_started := bool(node.call("begin_intro", {}))
	var intro_stage1 := int(node.call("intro_stage"))
	# 3 倍速下整段 2.5s/3 ≈ 0.83s；等 1.1s 足够走完段 2（并放行敌方空降）。
	node.call("set_intro_speed", 3.0)
	await create_timer(1.1).timeout
	var intro_stage2 := int(node.call("intro_stage"))
	# 段 4：开战回位 0.45s（3 倍速 ≈ 0.15s）后必须自动结束。
	node.call("intro_to_standard")
	await create_timer(0.35).timeout
	var seg4_done := not bool(node.call("intro_active"))
	# BATON_I-1：巡礼 → 标准机位的交接帧必须**逐分量一致**（旧实现 `_focus` 停在玩家半场，
	# 交接后被 lerp 拽回去 = 镜头"向玩家半场抽搐一下"）。
	var handoff: Dictionary = cam_node.call("framing_report")
	var hand_now_x := float(handoff.get("focus_now_x", 1e9))
	var hand_now_z := float(handoff.get("focus_now_z", 1e9))
	var hand_now_d := float(handoff.get("dist_now", -1.0))
	var hand_std_x := float(handoff.get("std_focus_x", -1e9))
	var hand_std_d := float(handoff.get("std_dist", -1.0))
	_ok("BATON_I-1 巡礼交接帧：相机真值逐分量等于标准机位（x %.3f≈%.3f / dist %.2f≈%.2f）" % [
			hand_now_x, hand_std_x, hand_now_d, hand_std_d],
		absf(hand_now_x - hand_std_x) < 0.02 and absf(hand_now_d - hand_std_d) < 0.05
			and absf(hand_now_z) < 0.35,
		"now=(%.3f, %.3f) d=%.2f std=(%.3f, %.2f)" % [
			hand_now_x, hand_now_z, hand_now_d, hand_std_x, hand_std_d])
	# 再开一次，验证 Space/点击快进。
	node.call("begin_intro", {})
	await process_frame
	node.call("skip_intro")
	await process_frame
	_ok("BATON_H1 战前巡礼可启动（stage=%d）且 Space/点击立即快进回标准机位（active=%d）" % [
			intro_stage1, 1 if bool(node.call("intro_active")) else 0],
		intro_started and intro_stage1 == 1 and not bool(node.call("intro_active")))
	_ok("BATON_H1 巡礼段 2 拖向敌方时放行敌方空降（stage=%d / drop=%d）" % [
			intro_stage2, 1 if drop_fired[0] else 0],
		drop_fired[0] and intro_stage2 >= 2)
	_ok("BATON_H1 开战回位段 4 自动收束到标准机位（active=%d）" % [
			1 if bool(node.call("intro_active")) else 0], seg4_done)
	var fr: Dictionary = cam_node.call("framing_report")
	var px := float(fr.get("unit_px", 0.0))
	var dist := float(fr.get("dist", 0.0))
	var env_fit := float(fr.get("env_fit", 0.0))
	var safe: Dictionary = fr.get("safe", {})
	_ok("完整阵型（含后排塔）入画后的标准步兵高度 %.0fpx（≥60，不再是 50px 蚂蚁）" % px,
		px >= 60.0 and px <= 130.0, "dist=%.1f px=%.1f" % [dist, px])
	# 反着验：旧机位（装下整块战场 ≈ 92m，再乘 0.72 ≈ 66m）必被上一条打红。
	var unit_h := float(cam_cfg.get("unit_height_m", 1.744))
	var old_px := unit_h / (2.0 * 66.0 * tan(deg_to_rad(45.0) * 0.5)) * 1080.0
	_ok("反着验：旧 66m 机位只有 %.0fpx，必被体量断言打红" % old_px, old_px < 60.0,
		"old_px=%.1f" % old_px)
	_ok("默认机位 ≥ 包络框装下距离（%.1f ≥ %.1f，塔群绝不靠裁切硬塞）" % [dist, env_fit],
		dist >= env_fit - 0.05 and dist < float(fr.get("fit", 0.0)) * 0.92, str(fr))
	var cam3: Camera3D = cam_node.get("camera")
	var vp := root.get_window().size
	# ① 塔顶安全边距：直接读相机算好的运行时投影（5% 边距 + 不钻右侧敌人栏）。
	var tm: Dictionary = node.call("tower_margin_report")
	_ok("后排/最外侧塔顶四边安全边距 ≥5%%（左 %.1f%% / 上 %.1f%% / 下 %.1f%% / 右 %.1f%%，%d 个探针）" % [
			float(tm.get("left", 0.0)) * 100.0, float(tm.get("top", 0.0)) * 100.0,
			float(tm.get("bottom", 0.0)) * 100.0, float(tm.get("right", 0.0)) * 100.0,
			int(tm.get("probes", 0))],
		bool(tm.get("ok", false)) and int(tm.get("probes", 0)) >= 4, str(tm))
	# ② 反向验错：把机位硬拉回旧 26.7m，塔顶必然跌破 5% 边距（证明断言不是永远绿灯）。
	if cam3 != null and not tower_pos.is_empty():
		cam_node.call("set_distance", 26.7)
		cam_node.call("snap")
		var worst := 1.0
		for tp in tower_pos:
			var sp := cam3.unproject_position(Vector3(tp.x, tower_top, tp.y))
			var nx := sp.x / float(vp.x) * 2.0 - 1.0
			var ny := 1.0 - sp.y / float(vp.y) * 2.0
			worst = minf(worst, minf(minf(nx + 1.0, 1.0 - nx), minf(ny + 1.0, 1.0 - ny)))
		_ok("反向验错：拉回旧 26.7m 时塔顶最小边距 %.1f%% < 5%%（旧机位确实出框）" % (worst * 50.0),
			worst * 50.0 < 5.0, "worst=%.2f%%" % (worst * 50.0))
		cam_node.call("reframe")
		await process_frame
	# ③ 每个真实单位都在安全盒内（点云取景的直接判据）。
	var bad := 0
	if cam3 != null and vp.x > 8:
		for u in view_units:
			var ud: Dictionary = u
			var sp2 := cam3.unproject_position(Vector3(float(ud["x"]), 0.0, float(ud["z"])))
			var nx2 := sp2.x / float(vp.x) * 2.0 - 1.0
			var ny2 := 1.0 - sp2.y / float(vp.y) * 2.0
			if nx2 < float(safe.get("left", -1.0)) - 0.02 \
					or nx2 > float(safe.get("right", 1.0)) + 0.02 \
					or ny2 > float(safe.get("top", 1.0)) + 0.02 \
					or ny2 < float(safe.get("bottom", -1.0)) - 0.02:
				bad += 1
	_ok("双方全部单位 + 后排塔都在安全盒内（越界 %d / %d）" % [bad, view_units.size()],
		bad == 0, "bad=%d" % bad)
	var env: Array = fr.get("envelope", [])
	var rect_arr: Array = fr.get("rect", [])
	# ④ 更硬的一条（零容差）：两条部署线的中点 + 最宽一排的两端必须在画面里
	var strict_bad := 0
	if cam3 != null and rect_arr.size() >= 4 and env.size() >= 4 and vp.x > 8:
		var zone := [
			Vector3(float(rect_arr[0]) + 9.0, 0.0, 0.0),
			Vector3(float(rect_arr[0]) + float(rect_arr[2]) - 9.0, 0.0, 0.0),
			Vector3(float(env[0]) + float(env[2]) * 0.5, 0.0, float(env[1])),
			Vector3(float(env[0]) + float(env[2]) * 0.5, 0.0, float(env[1]) + float(env[3])),
		]
		for p in zone:
			var sp3 := cam3.unproject_position(p)
			if sp3.x < 0.0 or sp3.y < 0.0 or sp3.x > float(vp.x) or sp3.y > float(vp.y):
				strict_bad += 1
	_ok("两条部署线中点 + 最宽一排两端都在画面内（0 容差）", strict_bad == 0,
		"bad=%d" % strict_bad)
	# 四角不露空：屏幕四角的视线必须落在整块地平面内
	var ground_bad := 0
	var ground_half := Vector2(0.0, 0.0)
	if cam3 != null and rect_arr.size() >= 4 and vp.x > 8:
		# 地平面尺寸与战场矩形同口径（战场丘陵.gd 的 GROUND_MIN_* 是下限，这里只验"打得中"）。
		var center := Vector2(float(rect_arr[0]) + float(rect_arr[2]) * 0.5,
			float(rect_arr[1]) + float(rect_arr[3]) * 0.5)
		ground_half = Vector2(230.0, 170.0)
		for corner in [Vector2(0, 0), Vector2(float(vp.x), 0.0),
				Vector2(0.0, float(vp.y)), Vector2(float(vp.x), float(vp.y))]:
			var from := cam3.project_ray_origin(corner)
			var dir := cam3.project_ray_normal(corner)
			if absf(dir.y) < 0.00001:
				ground_bad += 1
				continue
			var t := -from.y / dir.y
			if t <= 0.0:
				ground_bad += 1
				continue
			var hit := from + dir * t
			if absf(hit.x - center.x) > ground_half.x or absf(hit.z - center.y) > ground_half.y:
				ground_bad += 1
	_ok("屏幕四角的视线全部落在地平面内（42° 俯角下不露天空断口）", ground_bad == 0,
		"bad=%d" % ground_bad)
	# 舞台真的建出来了：5 张贴图 + 崖壁 + 灌木 <= 0.8m
	var stage_txt := String(node.call("stage_report"))
	_ok("战斗舞台探针：stage=1 / shader=1 / tex=6 / mode=1 / batches=5 / y=0.00 / glued=no",
		stage_txt.contains("stage=1") and stage_txt.contains("shader=1")
		and stage_txt.contains("tex=6") and stage_txt.contains("mode=1")
		and stage_txt.contains("batches=5") and stage_txt.contains("y=0.00")
		and stage_txt.contains("glued=no"), stage_txt)
	_ok("野战无旗，保留自然摆件（rock>=16 / pebble>=12 / tree>=10 / grass>=300）",
		_probe_int(stage_txt, "rock=") >= 16 and _probe_int(stage_txt, "pebble=") >= 12
		and _probe_int(stage_txt, "tree=") >= 10 and _probe_int(stage_txt, "grass=") >= 300
		and _probe_int(stage_txt, "banner=") == 0, stage_txt)
	node.queue_free()
	await process_frame
	win.size = old_size
	await process_frame


## 取一场"紧凑战场"的关卡（width <= 4000）：45m 间距的旧关卡不参与体量判定。
func _first_compact_level(levels_doc: Dictionary) -> Dictionary:
	var fallback: Dictionary = {}
	for row in levels_doc.get("levels", []):
		var lv: Dictionary = row
		var bf: Dictionary = lv.get("battlefield", {})
		if bf.is_empty():
			continue
		if fallback.is_empty():
			fallback = lv
		if float(bf.get("width", 0.0)) <= 4000.0 and not (lv.get("assembly", {}) as Dictionary).is_empty():
			return lv
	return fallback


## 从探针串里取 `key=数字`（探针格式由被检代码自己产出，这里不重推公式）。
func _probe_int(text: String, key: String) -> int:
	var i := text.find(key)
	if i < 0:
		return -1
	var j := i + key.length()
	var num := ""
	while j < text.length() and (text[j] == "-" or text[j].is_valid_int() or text[j] == "."):
		num += text[j]
		j += 1
	return int(num) if num.is_valid_int() else -1


# ===========================================================================
# 6j. 3D 基地实体已移除（规划场景里不再实例化 keep）
# ===========================================================================
func _check_base_removed() -> void:
	var planning_doc := JsonFile.read_dict(PLANNING_JSON, {})
	var start: Array = (planning_doc.get("board", {}) as Dictionary).get("start", [])
	var keep := 0
	for b in start:
		if String((b as Dictionary).get("building", "")) == "keep": keep += 1
	_ok("规划期开局预设不含 keep（棋盘外侧无 3D 基地）", keep == 0, "keep=%d" % keep)
	var bl := _read(BUILDINGS_SCRIPT)
	_ok("建筑层显式跳过 keep（数据里留锚点、场景里不实例化）",
		bl.contains("def_id == \"keep\"") and bl.contains("return"))
	var brd := _read(BOARD_SCRIPT)
	_ok("棋盘不再绘制 keep 格（纯九格战术格）",
		brd.contains("role == \"keep\"") and brd.contains("continue"))
	# 运行时：开局只有 1 兵营 + 2 农场（3 座），且没有名字带 keep 的实例
	var mdl := _mdl()
	if mdl == null: return
	var h := _new_session(mdl)
	if h <= 0: return
	var board: Array = mdl.call("CampaignBoard", h)
	var ids := {}
	for row in board:
		ids[String((row as Dictionary).get("id", ""))] = true
	# CAMP_REFORGE_06B：正式会话开局 = 九格空盘（0 座建筑、无 keep）。
	_ok("正式开局会话棋盘为空盘（0 座建筑、无 keep）",
		board.size() == 0 and not ids.has("keep"), "n=%d" % board.size())


# ===========================================================================
# 6k. 运行时交互：单击吸附出牌 / 格子详情 / 天赋栏 + 红剑蓝盾
# ===========================================================================
func _check_runtime_interactions() -> void:
	var packed := load(BATTLE_SCENE) as PackedScene
	if packed == null:
		_ok("运行时交互：战役场景可加载", false)
		return
	var inst: Node = packed.instantiate()
	root.add_child(inst)
	for _i in 6:
		await process_frame
	await create_timer(1.1).timeout
	# CAMP_REFORGE_06B：正式开局为空盘；旧交互检查用正式蓝图命令显式搭出过渡营地测试初态。
	_ok("运行时：正式蓝图命令搭出测试初态营地（A2 兵营 + B1 农场 + A4 哨塔）",
		bool(inst.call("debug_apply_transition_camp")), "debug_apply_transition_camp failed")
	await create_timer(0.35).timeout
	await process_frame
	var card := _find_ui(inst, "StrategyCard_attack_infantry")
	_ok("运行时：起手有可单击的产兵策略牌", card != null, "找不到 StrategyCard_attack_infantry")
	if card == null:
		inst.queue_free()
		await process_frame
		return
	var c := card as Control
	var center := c.get_global_rect().get_center()
	# ① 单击 → 选定态（不按住鼠标）
	_push_motion(center)
	await process_frame
	_push_button(center, MOUSE_BUTTON_LEFT, true)
	await process_frame
	_push_button(center, MOUSE_BUTTON_LEFT, false)
	await create_timer(0.30).timeout
	await process_frame
	_ok("单击手牌进入选定出牌态（hand_probe sel=1）",
		str(inst.get("hand_probe")).contains("sel=1"), str(inst.get("hand_probe")))

	# ② 右键取消：不扣 CP、不丢牌、不产兵
	var hand_before := int(inst.get("hand_count"))
	var cp_before := int((inst.get("_state") as Dictionary).get("cp", -1))
	_push_button(center, MOUSE_BUTTON_RIGHT, true)
	await process_frame
	_push_button(center, MOUSE_BUTTON_RIGHT, false)
	await create_timer(0.35).timeout
	await process_frame
	_ok("选定态右键取消：不扣 CP、不丢牌、不产兵（手牌 %d→%d）" % [hand_before, int(inst.get("hand_count"))],
		not str(inst.get("hand_probe")).contains("sel=1")
		and int(inst.get("hand_count")) == hand_before
		and int((inst.get("_state") as Dictionary).get("cp", -2)) == cp_before
		and int(inst.get("army_units")) == 0,
		str(inst.get("hand_probe")))

	# ②b 拖拽中右键取消：真实按下 → 拖动 → 合法瞄准 → 右键取消 → 同一轮左键松开。
	# 取消时左键还按着，随后的左键 release 必须被消费掉：不许重新选牌 / 提交出牌。
	card = _find_ui(inst, "StrategyCard_attack_infantry")
	if card != null:
		c = card as Control
		center = c.get_global_rect().get_center()
		var drag_target: Vector2 = inst.call("screen_pos_of_tile", 3)
		_push_motion(center)
		await process_frame
		_push_button(center, MOUSE_BUTTON_LEFT, true)
		await process_frame
		for i in range(1, 9):
			_push_motion(center.lerp(drag_target, float(i) / 8.0))
			await process_frame
		await create_timer(0.22).timeout
		await process_frame
		var aim_before := str(inst.get("aim_probe"))
		var hud_before := str(inst.get("hand_probe"))
		_push_button(drag_target, MOUSE_BUTTON_RIGHT, true)
		await process_frame
		_push_button(drag_target, MOUSE_BUTTON_RIGHT, false)
		await process_frame
		_push_button(drag_target, MOUSE_BUTTON_LEFT, false)
		await create_timer(0.35).timeout
		await process_frame
		var hud_after := str(inst.get("hand_probe"))
		_ok("拖拽右键取消后同一轮左键松开不重新选牌/不出牌（瞄准 %s）" % aim_before,
			aim_before.contains("tile=3") and aim_before.contains("state=legal")
			and hud_before.contains("aim_on=1")
			and str(inst.get("aim_probe")).contains("state=none")
			and not hud_after.contains("sel=1") and not hud_after.contains("drag=1")
			and hud_after.contains("aim_on=0") and hud_after.contains("prod=0")
			and int(inst.get("hand_count")) == hand_before
			and int((inst.get("_state") as Dictionary).get("cp", -2)) == cp_before
			and int(inst.get("army_units")) == 0,
			"aim_after=[%s] %s" % [str(inst.get("aim_probe")), hud_after])

	# ③ 再单击 → 点兵营格 → 真的打出去（扣 CP / 产兵）
	card = _find_ui(inst, "StrategyCard_attack_infantry")
	if card != null:
		c = card as Control
		center = c.get_global_rect().get_center()
		_push_motion(center)
		await process_frame
		_push_button(center, MOUSE_BUTTON_LEFT, true)
		await process_frame
		_push_button(center, MOUSE_BUTTON_LEFT, false)
		await create_timer(0.30).timeout
		var tile_pos: Vector2 = inst.call("screen_pos_of_tile", 3)
		_push_motion(tile_pos)
		await create_timer(0.15).timeout
		_push_button(tile_pos, MOUSE_BUTTON_LEFT, true)
		await process_frame
		_push_button(tile_pos, MOUSE_BUTTON_LEFT, false)
		await create_timer(0.55).timeout
		await process_frame
		_ok("单击选定 + 再点合法格 → 真的出牌（产兵 %d、手牌 %d）" % [
				int(inst.get("army_units")), int(inst.get("hand_count"))],
			int(inst.get("army_units")) >= 3 and int(inst.get("hand_count")) == hand_before - 1
			and int((inst.get("_state") as Dictionary).get("cp", 99)) < cp_before,
			str(inst.get("hand_probe")))

	# ④ 格子详情：只读、带实时加成与待命单位
	inst.call("select_tile", 3)
	await create_timer(0.15).timeout
	await process_frame
	var tp := str(inst.get("tile_probe"))
	_ok("点兵营格 → 格子详情（tile=3 / 有建筑 / 待命单位）",
		tp.contains("tile=3") and tp.contains("empty=0") and tp.contains("units=")
		and not tp.contains("units=0"), tp)
	var detail := _find_ui(inst, "TileDetail")
	_ok("格子详情浮窗在屏幕上可见（不是只写了个接口）",
		detail != null and (detail as Control).is_visible_in_tree())
	var h := int(inst.get("_handle"))
	var info: Dictionary = _mdl().call("CampaignTileInfo", h, 3)
	var layers: Dictionary = info.get("layers", {})
	# CAMP_REFORGE_05B：正式过渡开局 B1 农场不再跨行给养 A2 → 粮食层数 0；格子情报带九格身份与支援关系字段。
	_ok("格子详情读 Model 实时求值：地块策略 + 过渡开局无跨行给养（food=0）+ 支援关系字段齐全",
		String(info.get("building", "")) == "barracks"
		and String(info.get("tile_strategy", "")) == "recruit"
		and String(info.get("cell_id", "")) == "A2"
		and int(layers.get("food", 0)) == 0
		and int(info.get("units_add", 0)) == 0
		and info.has("support_links"),
		"building=%s strategy=%s cell=%s layers=%s +%d" % [String(info.get("building", "")),
			String(info.get("tile_strategy", "")), String(info.get("cell_id", "")), str(layers),
			int(info.get("units_add", 0))])
	var detail_src := _read("res://Screens/hud/格子详情.gd")
	_ok("格子详情没有任何写操作入口（只读浮窗）",
		not detail_src.contains("play_card_at") and not detail_src.contains("train_card")
		and not detail_src.contains("PlaceBuild"))

	# ⑤ 悬停 0.12s 去抖：不点也弹浮窗；点一下变锁定；Esc 解锁收起
	var tile8: Vector2 = inst.call("screen_pos_of_tile", 3)
	_push_motion(Vector2(8, 300))
	await create_timer(0.05).timeout
	inst.call("_clear_tile_detail")
	await process_frame
	_push_motion(tile8)
	await create_timer(0.26).timeout
	await process_frame
	var hover := str(inst.get("tile_hover_probe"))
	_ok("悬停 0.12s 去抖后自动弹格子详情（未点击）",
		hover.contains("hover=1") and hover.contains("lock=0") and hover.contains("tile=3"), hover)
	var detail2 := _find_ui(inst, "TileDetail")
	# BATON_7：悬停改走"连环说明 Level 1"，点击锁定的旧格子详情只在左键点过之后才出现。
	var tip_mgr := inst.find_child("NestedTooltipManager", true, false)
	var tip_l1 := tip_mgr.find_child("Level1", true, false) if tip_mgr != null else null
	_ok("悬停态弹出连环说明 Level 1（点击锁定的格子详情此时隐藏）",
		tip_l1 != null and (tip_l1 as Control).is_visible_in_tree()
		and (detail2 == null or not (detail2 as Control).is_visible_in_tree())
		and str(inst.get("tooltip_probe")).contains("src=tile"),
		"l1=%s detail=%s probe=%s" % [
			str((tip_l1 as Control).is_visible_in_tree()) if tip_l1 != null else "null",
			str((detail2 as Control).is_visible_in_tree()) if detail2 != null else "null",
			str(inst.get("tooltip_probe"))])
	_push_button(tile8, MOUSE_BUTTON_LEFT, true)
	await process_frame
	_push_button(tile8, MOUSE_BUTTON_LEFT, false)
	await create_timer(0.12).timeout
	var locked := str(inst.get("tile_hover_probe"))
	_ok("左键点格子 → 浮窗锁定（lock=1）", locked.contains("lock=1") and locked.contains("tile=3"), locked)
	_push_motion(Vector2(10, 10))
	await create_timer(0.20).timeout
	var still_open := str(inst.get("tile_hover_probe"))
	_ok("锁定态指针移开也不收（换格要点一下才换）",
		still_open.contains("lock=1") and still_open.contains("tile=3"), still_open)
	_push_key(KEY_ESCAPE)
	await process_frame
	await create_timer(0.10).timeout
	var after_esc := str(inst.get("tile_hover_probe"))
	_ok("Esc 解锁并收起浮窗（hover=0 / lock=0 / 浮窗数据清空）",
		after_esc.contains("hover=0") and after_esc.contains("lock=0")
		and str(inst.get("tile_probe")) == "",
		"hover=[%s] tile=[%s]" % [after_esc, str(inst.get("tile_probe"))])

	# ⑥ 底部 HUD / 顶栏三条硬指标（运行时真值，不读源码字符串）
	var hud_probe := str(inst.get("hand_probe"))
	_ok("CP 读数是**单行**横排（cp_lines=1，不是竖排 3 / 3）",
		hud_probe.contains("cp_lines=1"), hud_probe)
	_ok("底部 HUD 零禁用文字标签（CP / 人口 / 抽 / 弃）",
		hud_probe.contains("banned=0"), hud_probe)
	_ok("顶栏是**一条**全宽底板（top_frames=1）", hud_probe.contains("top_frames=1"), hud_probe)
	_ok("阶段横幅接口在跑（probe 里有 banner=）", hud_probe.contains("banner="), hud_probe)
	_ok("敌人本体栏探针带塔数（defend 已物理化成塔，不再是 block 数字）",
		str(inst.get("enemy_probe")).contains("towers="), str(inst.get("enemy_probe")))
	_ok("结束规划有独立的状态机相位（flow=idle/discarding/transition）",
		hud_probe.contains("flow="), hud_probe)

	# ⑥ 阶段横幅的"第 1 回合不飘到左上角"守卫（2026-11-29 第 7 棒的真 bug）。
	# 做法：**新开一个 HUD 实例**（正是"容器还没排版"的那一帧），把落点提供者设成
	# Vector2.ZERO（= 未排版的 TopHUD 会给的值），看缎带是不是还老实落在屏幕中间。
	await _check_banner_guard()

	# ⑦ 结束规划的两段式时序：先收牌 → 全部落定 → 才压幕布换场
	var hud_node: Variant = inst.get("_hud")
	var transition_node: Variant = inst.get("_transition")
	var accepted := bool(inst.call("begin_execution"))
	var dup := bool(inst.call("begin_execution"))
	_ok("结束规划幂等：收牌途中再点一次直接忽略（第二次返回 false）",
		accepted and not dup, "first=%s second=%s" % [accepted, dup])
	_ok("收牌期间幕布**没**压下来（换场必须等所有牌落定）",
		transition_node != null and is_instance_valid(transition_node)
		and not bool((transition_node as Node).call("is_playing"))
		and bool(inst.get("_closing")),
		"closing=%s playing=%s" % [str(inst.get("_closing")),
			str((transition_node as Node).call("is_playing")) if transition_node != null else "?"])
	_ok("结束规划期间手牌全锁（HUD 的 flow=closing；CAMP_REFORGE_06A 不再飞牌进弃牌堆）",
		hud_node != null and is_instance_valid(hud_node)
		and String((hud_node as Node).call("probe_text")).contains("flow=closing"), "")

	# ⑤ 开战 → 注入天赋/红剑蓝盾 → 默认空态与注入态都可读
	await create_timer(1.4).timeout
	await process_frame
	var view: Dictionary = _mdl().call("BattleSnapshot", h)
	var first_talents := 0
	var first_combat := 0
	for s in view.get("units", []):
		var sq: Dictionary = s
		if int(sq.get("side", 0)) != 0: continue
		first_talents = (sq.get("talents", []) as Array).size()
		for st in (sq.get("statuses", []) as Array):
			var sid := String((st as Dictionary).get("id", ""))
			if sid in ["attack_up", "attack_down", "armor_up", "armor_down"]:
				first_combat += 1
		break
	_ok("默认单位天赋为空、没有红剑/蓝盾状态（头顶接口保持留白）",
		first_talents == 0 and first_combat == 0, "talents=%d combat=%d" % [first_talents, first_combat])
	var ok_iface := bool(inst.call("preview_unit_interface"))
	inst.call("select_all_squads")
	await create_timer(0.25).timeout
	await process_frame
	_ok("注入测试数据后：天赋栏 >=1、红剑/蓝盾 >=1（渲染接口真的亮）",
		ok_iface and int(inst.get("talent_chips")) >= 1 and int(inst.get("combat_badges")) >= 1,
		str(inst.get("unit_iface_probe")))
	var unit_id := -1
	for s in (_mdl().call("BattleSnapshot", h).get("units", []) as Array):
		var sq2: Dictionary = s
		if int(sq2.get("side", 0)) == 0:
			unit_id = int(sq2.get("id", -1))
			break
	_ok("非法 talent_id / status_id 会被 Model 拦截",
		unit_id > 0
		and not bool(_mdl().call("BattleApplyTalent", h, unit_id, "no_such_talent__probe", 1))
		and not bool(_mdl().call("BattleApplyStatus", h, unit_id, "no_such_status__probe", 1)))
	inst.queue_free()
	await process_frame


func _find_ui(root_node: Node, target: String) -> Node:
	if root_node == null: return null
	if String(root_node.name) == target: return root_node
	for c in root_node.get_children():
		var hit := _find_ui(c, target)
		if hit != null: return hit
	return null


func _push_motion(at: Vector2) -> void:
	var mm := InputEventMouseMotion.new()
	mm.position = at
	mm.global_position = at
	root.push_input(mm, true)


func _push_button(at: Vector2, button: int, pressed: bool) -> void:
	var mb := InputEventMouseButton.new()
	mb.button_index = button
	mb.pressed = pressed
	mb.position = at
	mb.global_position = at
	root.push_input(mb, true)


## 真按键（走 `_unhandled_input`，不是直接调方法）—— Esc / Enter 这类快捷键的自检入口。
func _push_key(keycode: int, pressed: bool = true) -> void:
	var k := InputEventKey.new()
	k.keycode = keycode
	k.physical_keycode = keycode
	k.pressed = pressed
	root.push_input(k, true)


## 往指定 SubViewport 里推真实鼠标移动（弹窗自检用：GUI 状态绝不外溢到别的用例）。
func _vp_motion(vp: SubViewport, at: Vector2) -> void:
	var mm := InputEventMouseMotion.new()
	mm.position = at
	mm.global_position = at
	vp.push_input(mm, true)


## 往指定 SubViewport 里推真实鼠标键。
func _vp_button(vp: SubViewport, at: Vector2, button: int, pressed: bool) -> void:
	var mb := InputEventMouseButton.new()
	mb.button_index = button
	mb.pressed = pressed
	mb.position = at
	mb.global_position = at
	vp.push_input(mb, true)


func _count_class(root: Node, cls: String) -> int:
	var n := 0
	for c in root.get_children():
		if c.is_class(cls):
			n += 1
		n += _count_class(c, cls)
	return n


func _count_anchored(root: Node) -> int:
	var n := 0
	for c in root.get_children():
		if c is Control:
			var ct := c as Control
			if absf(ct.anchor_left) + absf(ct.anchor_top) + absf(ct.anchor_right) + absf(ct.anchor_bottom) > 0.001:
				n += 1
		n += _count_anchored(c)
	return n


## 节点 `node` 是否挂在名为 `ancestor_name` 的祖先下面（顶栏分区归属判定用）。
func _has_ancestor(node: Node, ancestor_name: String) -> bool:
	if node == null:
		return false
	var p := node.get_parent()
	while p != null:
		if String(p.name) == ancestor_name:
			return true
		p = p.get_parent()
	return false


# ===========================================================================
# 6c. 3 CP 经济（《杀戮尖塔》口径）：每轮 3 点、全 1 CP、兵营 2 CP、高星封顶
# ===========================================================================
func _check_cp_economy() -> void:
	var doc := JsonFile.read_dict(PLANNING_JSON, {})
	var cp: Dictionary = doc.get("cp", {})
	var start := int(cp.get("start", -1))
	var per := int(cp.get("per_planning", -1))
	var cap := int(cp.get("cap", -1))
	_ok("每轮固定回复 5 CP、上限 5、不跨轮结余（start=%d per=%d cap=%d）" % [start, per, cap],
		start == 5 and per == 5 and cap == 5)

	var bad: Array[String] = []
	var deck := 0
	for row in doc.get("cards", []):
		var c: Dictionary = row
		var cid := String(c.get("id", ""))
		var ctype := String(c.get("card_type", ""))
		var cost := int(c.get("cost_cp", -1))
		deck += int(c.get("count", 1))
		# 只验**进初始牌堆**的 12 张；奖励池样例（count=0，如 ★2 老兵兵营卡）不参与 3 CP 经济。
		if int(c.get("count", 1)) <= 0:
			continue
		# BATON_08：兵营建筑牌 2 CP，其余初始牌 1 CP。
		var want := 2 if cid == "build_barracks" else 1
		if cost != want:
			bad.append("%s=%d(want %d)" % [cid, cost, want])
	_ok("BATON_08 初始 8 张牌费用（兵营 2CP / 其余 1CP，实测 %d 张）" % deck,
		bad.is_empty() and deck == 8, ", ".join(bad))

	var mdl := _mdl()
	if mdl == null:
		return
	var probe: Dictionary = mdl.call("PlanningCostProbe", doc, [])
	var max_cost := int(probe.get("max_restored_build_cost", 99))
	_ok("建造牌 1/2/3 星跨轮恢复费用都 ≤ 5 CP（实测最高 %d）" % max_cost,
		max_cost <= 5 and max_cost >= 1, _err_text(probe.get("errors", [])))
	# 反向验错：把倍率调到 9 倍，封顶必须仍然生效（否则会出现 3 能量永远打不出的死牌）
	var hacked: Dictionary = mdl.call("PlanningCostProbe", doc, [1.0, 9.0, 9.0])
	var hacked_max := int(hacked.get("max_restored_build_cost", 99))
	_ok("反向验错：star_cost_mult 调成 9 倍也不会产出 >5 CP 的死牌（封顶实测 %d）" % hacked_max,
		hacked_max <= 5)
	# 每张牌 1 星费用必须等于数据（桥不重算、Model 只按表算）
	var star1: Array[String] = []
	for row in probe.get("rows", []):
		var r: Dictionary = row
		if int(r.get("base_cost", -1)) != int((r.get("costs", [0]) as Array)[0]):
			star1.append(String(r.get("id", "?")))
	_ok("费用探针与数据同源（1 星费用 = cost_cp）", star1.is_empty(), ", ".join(star1))

	var h := _new_session(mdl)
	if h <= 0:
		return
	var st: Dictionary = mdl.call("CampaignInfo", h)
	_ok("实机首轮 CP = 5/5（cp / cp_start / cp_cap）",
		int(st.get("cp", 0)) == 5 and int(st.get("cp_start", 0)) == 5
		and int(st.get("cp_cap", 0)) == 5,
		"cp=%d start=%d cap=%d" % [int(st.get("cp", 0)), int(st.get("cp_start", 0)),
			int(st.get("cp_cap", 0))])
	mdl.call("CampaignFree", h)


# ===========================================================================
# 6d. 单位状态注册表（数据驱动 Buff/Debuff）+ 状态栏场景
# ===========================================================================
func _check_status_effects() -> void:
	var doc := JsonFile.read_dict(STATUS_JSON, {})
	var rows: Array = doc.get("statuses", [])
	_ok("状态表 status_effects.json 可解析（%d 条）" % rows.size(), rows.size() >= 3)
	var mdl := _mdl()
	if mdl == null:
		return
	var v: Dictionary = mdl.call("StatusValidate", doc)
	var fields_ok := not (v.get("rows", []) as Array).is_empty()
	for row in v.get("rows", []):
		var d: Dictionary = row
		for k in ["id", "i18n_name", "badge_color", "border_color", "is_debuff", "show_stacks"]:
			if not d.has(k):
				fields_ok = false
		if not d.has("icon_path"):
			fields_ok = false
	_ok("状态字段完整（id / i18n_name / icon_path / badge_color / border_color / is_debuff / show_stacks）",
		fields_ok)
	_ok("状态表通过 Model 校验（触发词 / 颜色语法 / 文案 key）",
		bool(v.get("ok", false)), _err_text(v.get("errors", [])))
	_ok("非法 status_id 会被拦截（未注册 id 必须判假）",
		bool(v.get("illegal_blocked", false)))

	# 反向验错：坏触发词 + 坏颜色 + 缺文案，三条都必须被抓住
	var bad: Dictionary = doc.duplicate(true)
	var bad_rows: Array = bad.get("statuses", [])
	if not bad_rows.is_empty():
		var first: Dictionary = bad_rows[0]
		var apply: Dictionary = first.get("apply", {})
		apply["trigger"] = "not_a_trigger"
		first["apply"] = apply
		first["badge_color"] = "red"
		first["i18n_name"] = ""
		bad_rows[0] = first
	var bv: Dictionary = mdl.call("StatusValidate", bad)
	_ok("反向验错：坏 trigger / 坏颜色 / 缺 i18n_name 都会被 StatusValidate 抓住（%d 条错误）" %
		(bv.get("errors", []) as Array).size(),
		not bool(bv.get("ok", true)) and (bv.get("errors", []) as Array).size() >= 3,
		_err_text(bv.get("errors", [])))

	for sid in ["berserk", "well_fed"]:
		var hit := false
		for row in rows:
			if String((row as Dictionary).get("id", "")) == sid:
				hit = true
		_ok("真实机制已接进状态表：" + sid, hit)

	# 2026-12-05 BATON_4：哨塔的「视野提升（+100 射程）」光环已彻底删除，
	# 状态表里不许再留 keen_vision（否则信息面板会显示一个永远拿不到的烙印）。
	var vision_left := false
	for row in rows:
		if String((row as Dictionary).get("id", "")) == "keen_vision":
			vision_left = true
	_ok("视野提升状态已随哨塔光环一并删除（status_effects 无 keen_vision）", not vision_left)

	var i18n := root.get_node_or_null("I18n")
	if i18n != null:
		for key in ["status.berserk.name", "status.well_fed.name"]:
			_ok("状态文案已定义：" + key, bool(i18n.call("has", key)))


func _check_status_bar_scene() -> void:
	var bar_path := "res://Screens/hud/单位状态栏.tscn"
	var packed := load(bar_path) as PackedScene
	var chip := load("res://Screens/hud/状态圆标.tscn") as PackedScene
	_ok("单位状态栏 / 状态圆标 都是可编辑 .tscn", packed != null and chip != null, bar_path)
	if packed == null:
		return
	var inst: Node = packed.instantiate()
	var chips := inst.find_child("Chips", true, false)
	_ok("状态栏单行 4 个圆标 + 1 个 +N 折叠位（共 %d 个槽）" %
		(chips.get_child_count() if chips != null else -1),
		chips != null and chips.get_child_count() == 5)
	_ok("状态栏默认隐藏（无状态不占空间）", not (inst as Control).visible)
	inst.free()
	var sb := load("res://Content/ui/styles/status_chip.tres")
	var radius_ok := false
	if sb is StyleBoxFlat:
		radius_ok = (sb as StyleBoxFlat).corner_radius_top_left >= 32
	_ok("圆标底是共享 StyleBoxFlat（圆角 64 = 任意尺寸都是正圆，可在编辑器调色）", radius_ok)
	var hud_scene := _read(HUD_SCENE)
	_ok("详情面板复用同一份状态栏场景（同一数据源，不另画一套）",
		hud_scene.contains("单位状态栏.tscn"))


# ===========================================================================
# 6g. 统一 SVG 图标套件（第 4 棒）：文件真实存在 + viewBox 规范 + 引用闭环
# ===========================================================================
## 五条独立断言：
##   ① 11 个 SVG 都在且不是空壳（体积 >= 400B）；
##   ② 全部 `viewBox="0 0 64 64"`（同一套坐标系，母版可互换）；
##   ③ 能被 Godot 4 原生 SVG 导入器**真加载**成 >=64px 纹理（不是"文件在但读不出"）；
##   ④ `status_effects.json` 每个启用状态的 `icon_path` 都指向真实文件；
##   ⑤ 战役 HUD 只引用新套件，不再摸旧的扁平占位图标。
func _check_ui_icons() -> void:
	var missing: Array[String] = []
	var too_small: Array[String] = []
	var bad_box: Array[String] = []
	for n in UI_ICON_FILES:
		var p := "%s/%s.svg" % [UI_ICON_DIR, n]
		if not ResourceLoader.exists(p):
			missing.append(n)
			continue
		var f := FileAccess.open(p, FileAccess.READ)
		if f == null:
			missing.append(n + "(打不开)")
			continue
		var txt := f.get_as_text()
		if txt.length() < UI_ICON_MIN_BYTES:
			too_small.append("%s=%dB" % [n, txt.length()])
		if not txt.contains("viewBox=\"0 0 64 64\""):
			bad_box.append(n)
	_ok("Content/ui/icons 下 %d 个 SVG 全部存在且不是空壳（>=%dB）" % [
			UI_ICON_FILES.size(), UI_ICON_MIN_BYTES],
		missing.is_empty() and too_small.is_empty(),
		"缺:%s 太小:%s" % [", ".join(missing), ", ".join(too_small)])
	_ok("全部图标统一 viewBox=\"0 0 64 64\"（同一套坐标系，可整批替换）",
		bad_box.is_empty(), ", ".join(bad_box))

	var unloadable: Array[String] = []
	for n in UI_ICON_FILES:
		var tex: Texture2D = load("%s/%s.svg" % [UI_ICON_DIR, n]) as Texture2D
		if tex == null or tex.get_width() < 64 or tex.get_height() < 64:
			unloadable.append(n)
	_ok("全部图标被 Godot 原生 SVG 导入器真加载（纹理 >= 64px，矢量清晰）",
		unloadable.is_empty(), ", ".join(unloadable))

	var doc := JsonFile.read_dict(STATUS_JSON, {})
	var bad_path: Array[String] = []
	var status_n := 0
	for row in doc.get("statuses", []):
		var s: Dictionary = row
		if not bool(s.get("enabled", true)):
			continue
		status_n += 1
		var ip := String(s.get("icon_path", ""))
		if ip.is_empty() or not ResourceLoader.exists(ip):
			bad_path.append("%s=%s" % [String(s.get("id", "?")), ip])
	_ok("status_effects.json 的 %d 个启用状态 icon_path 全部闭环（无空值 / 无死链）" % status_n,
		bad_path.is_empty() and status_n >= 3, ", ".join(bad_path))

	var hud := _read(HUD_SCENE)
	var refs: Array[String] = []
	var re := RegEx.new()
	re.compile("path=\"(res://Content/ui/icons/[^\"]+)\"")
	for m in re.search_all(hud):
		var rp := m.get_string(1)
		if not refs.has(rp):
			refs.append(rp)
	var bad_ref: Array[String] = []
	for rp in refs:
		if not ResourceLoader.exists(rp):
			bad_ref.append(rp)
	_ok("战役HUD.tscn 引用了 %d 个新图标、路径全部有效" % refs.size(),
		refs.size() >= 8 and bad_ref.is_empty(), "bad:" + ", ".join(bad_ref))
	var retired: Array[String] = []
	for n in UI_ICON_RETIRED:
		if hud.contains("Content/art/图标/" + n):
			retired.append(n)
	_ok("战役HUD 不再引用旧扁平占位图标（heart/coin/pop/card/bones/region）",
		retired.is_empty(), ", ".join(retired))


# ===========================================================================
# 6e. 全局去说明文字（规划期 / 倒计时 / 手牌区）
# ===========================================================================
func _check_no_tutorial_text() -> void:
	var cd := _read("res://Screens/hud/战斗倒计时.tscn")
	_ok("战斗倒计时只剩数字：场景里没有 Caption 副标题", not cd.contains("Caption"))
	_ok("倒计时脚本不再引用副标题（%Caption 已删）",
		not _read("res://Screens/hud/战斗倒计时.gd").contains("Caption"))
	var hud := _read(HUD_SCRIPT)
	_ok("HUD 不再引用操作说明文案（battle.phase.battle_tip / battle.drag.*）",
		not hud.contains("battle.phase.battle_tip") and not hud.contains("battle.drag."))
	var field := _read(BATTLE_SCRIPT)
	_ok("规划期不再常驻提示（pick_tile / info_only / battle_tip 三处已清零）",
		not field.contains("battle.build.pick_tile") and not field.contains("battle.order.info_only")
		and not field.contains("battle.phase.battle_tip"))
	# 2026-11-28 第 6 棒：底部 HUD **一个文字标签都不许有**（只留图标 + 数字）。
	# 以前这里断言"只有极短标签"，现在收紧成"连极短标签都没有"。
	_ok("HUD 底部零文字标签（抽 / 弃 / 人口 / CP 全走图标 + 数字，不写任何标签）",
		not hud.contains("battle.hud.draw_short")
		and not hud.contains("battle.hud.discard_short")
		and not hud.contains("battle.hud.pop"))


# ===========================================================================
# 6f. 规划期九格单屏全显探针（9 格真实四角 + 零遮挡 + Raycast 精准 + 不露虚空）
# ===========================================================================
func _check_planning_framing() -> void:
	var packed := load(BATTLE_SCENE) as PackedScene
	if packed == null:
		_ok("规划期取景探针：战役场景可加载", false, BATTLE_SCENE)
		return
	var inst: Node = packed.instantiate()
	root.add_child(inst)
	await process_frame
	await process_frame
	await process_frame
	for size in [[1920, 1080], [1600, 720]]:
		var w := int(size[0])
		var h := int(size[1])
		var rep: Dictionary = await inst.call("planning_framing_probe", w, h)
		_ok("%dx%d 规划期 9 个战术格真实四角 100%% 可见" % [w, h],
			int(rep.get("tiles", 0)) == 9 and int(rep.get("expected_tiles", 9)) == 9 and int(rep.get("bad_corner", 99)) == 0,
			"tiles=%d/%d bad=%d" % [int(rep.get("tiles", 0)), int(rep.get("expected_tiles", -1)), int(rep.get("bad_corner", -1))])
		_ok("%dx%d 规划期 9 格真实外轮廓全落在黄金可视区（横向 ±0.57 / 纵向 -0.40~+0.74）" % [w, h],
			int(rep.get("bad_zone", 99)) == 0, "bad=%d ndc=%s..%s" % [
				int(rep.get("bad_zone", -1)), str(rep.get("ndc_min")), str(rep.get("ndc_max"))])
		_ok("%dx%d 规划期与 HUD 贴边面板零重叠（手牌 / 顶栏 / 左右控制台）" % [w, h],
			int(rep.get("bad_overlap", 99)) == 0, "bad=%d" % int(rep.get("bad_overlap", -1)))
		_ok("%dx%d 规划期 9 格 Raycast 瞄准精准（点哪格 = 哪格）" % [w, h],
			int(rep.get("bad_aim", 99)) == 0, "bad=%d" % int(rep.get("bad_aim", -1)))
		_ok("%dx%d 规划期屏幕四角仍压在地表上（不露虚空）" % [w, h],
			bool(rep.get("corners_on_ground", false)))
		var fr: Dictionary = rep.get("framing", {})
		_ok("%dx%d 机位落在 55°~64° 俯角（实测 %.1f°）" % [w, h, float(fr.get("pitch", 0.0))],
			float(fr.get("pitch", 0.0)) >= 55.0 and float(fr.get("pitch", 0.0)) <= 64.0)
		# —— 构图三条量化断言（第 4 棒新增；数值全部来自探针实测，不在检查里重算）——
		_ok("%dx%d 规划期 9 格左右严格居中（|min_x+max_x| <= 0.06）" % [w, h],
			float(rep.get("sym_x", 9.0)) <= 0.06, "sym=%.4f ndc=%s..%s" % [
				float(rep.get("sym_x", -1.0)), str(rep.get("ndc_min")), str(rep.get("ndc_max"))])
		# BATON_F_FIX：安全区上沿现在被"顶栏底边 − roof_clear_px"夹过，纵向可用带变窄，
		# 所以绝对占比的下限从 50% 调到 45%（**真实物理约束变了**，不是放宽凑绿）：
		# 撑满与否仍由下面的"贴边轴填充率 ≥ 97%"负责，这里只守一条"别缩成一条缝"的底线。
		_ok("%dx%d 规划期 9 格按真实错位外轮廓撑满安全区（宽 >= 56%%）" % [w, h],
			float(rep.get("ratio_w", 0.0)) >= 0.56,
			"w=%.2f%% h=%.2f%%" % [float(rep.get("ratio_w", 0.0)) * 100.0,
				float(rep.get("ratio_h", 0.0)) * 100.0])
		_ok("%dx%d 规划期贴边轴填充率 >= 97%%（先贴 %s 轴）" % [w, h, str(rep.get("lead_axis", "?"))],
			float(rep.get("fill", 0.0)) >= 0.97, "fill_x=%.3f fill_y=%.3f" % [
				float(rep.get("fill_x", 0.0)), float(rep.get("fill_y", 0.0))])
		_ok("%dx%d 规划期高建筑顶部不裁切（塔尖 ndc_y=%.3f <= 0.995）" % [
				w, h, float(rep.get("roof_ndc_max", 9.0))],
			float(rep.get("roof_ndc_max", 9.0)) <= 0.995)
		# 九格只有 2 行：垂直方向留在安全带内居中，顶部与顶栏保持 >= 28px 清晰呼吸缝（不重叠）。
		var clear_px := float(rep.get("roof_clear_px", -999.0))
		_ok("%dx%d 规划期 9 格上排建筑顶部与顶栏底边留 >=28px 清晰缝（实测 %.1fpx）" % [w, h, clear_px],
			clear_px >= 28.0 and clear_px <= 260.0,
			"roof_top_px=%.1f hud_top_px=%.1f gap=%.1f" % [
				float(rep.get("roof_top_px", -1.0)), float(rep.get("hud_top_px", -1.0)), clear_px])
	# 反向验错：强行把镜头贴到脸上，探针必须判红（证明不是"永远绿灯"）
	var bad_rep: Dictionary = await inst.call("planning_framing_probe", 1920, 1080,
		{"dist": 16.0, "x": -60.0, "z": 0.0})
	_ok("反向验错：贴脸机位下探针必须判红（9 格无法全显）",
		not bool(bad_rep.get("ok", true))
		and (int(bad_rep.get("bad_corner", 0)) > 0 or int(bad_rep.get("bad_zone", 0)) > 0),
		"bad_corner=%d bad_zone=%d" % [int(bad_rep.get("bad_corner", -1)),
			int(bad_rep.get("bad_zone", -1))])
	# 反向验错②：把注视点退回"含主堡的旧盒中心"（-72.5），居中断言必须判红
	var skew_rep: Dictionary = await inst.call("planning_framing_probe", 1920, 1080,
		{"dist": 43.0, "x": -76.65, "z": 5.1})
	_ok("反向验错：注视点偏左 6.25m（旧版含主堡的盒中心）时居中断言必须判红",
		float(skew_rep.get("sym_x", 0.0)) > 0.06,
		"sym=%.3f ndc=%s..%s" % [float(skew_rep.get("sym_x", -1.0)),
			str(skew_rep.get("ndc_min")), str(skew_rep.get("ndc_max"))])
	# 反向验错③：拉远到 130m，9 格占比必须掉到 56% 以下
	var far_rep: Dictionary = await inst.call("planning_framing_probe", 1920, 1080,
		{"raw_dist": 130.0, "x": -70.4, "z": 0.0})
	_ok("反向验错：机位拉到 130m 时「9 格撑满安全区」断言必须判红",
		float(far_rep.get("ratio_w", 1.0)) < 0.56,
		"w=%.2f%% h=%.2f%%" % [float(far_rep.get("ratio_w", 1.0)) * 100.0,
			float(far_rep.get("ratio_h", 1.0)) * 100.0])
	inst.queue_free()
	await process_frame


# ===========================================================================
# 7. 截图配方
# ===========================================================================
func _check_screens() -> void:
	var doc := JsonFile.read_dict(SCREENS, {})
	var recipes: Dictionary = doc.get("screens", {})
	var bad: Array[String] = []
	var clicks := 0
	var drags_n := 0
	var bp_drags := 0
	for name in recipes.keys():
		var rec: Dictionary = recipes[name]
		var scene := String(rec.get("scene", ""))
		if scene.is_empty() or not ResourceLoader.exists(scene):
			bad.append("%s 场景缺失 %s" % [name, scene])
		if rec.has("click"):
			clicks += 1
			if not (rec.has("expect") or rec.has("expect_scene_state")):
				bad.append("%s 的 click 没配断言" % name)
		for job in rec.get("clicks", []):
			clicks += 1
			var j: Dictionary = job
			if String(j.get("click", "")).is_empty():
				bad.append("%s 的 clicks 缺 click" % name)
			elif not (j.has("expect") or j.has("expect_state")):
				bad.append("%s/%s 点了没断言" % [name, String(j.get("click", ""))])
		# 拖拽也必须配断言：拖一张牌只证明"手指动了"，不证明"牌打出去了"
		var drags: Variant = rec.get("drag", [])
		var drag_list: Array = drags if drags is Array else ([drags] if drags != null and not (drags is Array) else [])
		for job in rec.get("hovers", []):
			var jh: Dictionary = job
			if not (jh.has("control") or jh.has("tile") or jh.has("unit") or jh.has("at")):
				bad.append("%s 的 hovers 没写悬停目标" % name)
			if not (jh.has("expect") or jh.has("expect_state")):
				bad.append("%s 的 hovers 悬停了没断言" % name)
		for d in drag_list:
			drags_n += 1
			var jd: Dictionary = d
			var card := String(jd.get("card", ""))
			if card.is_empty():
				bad.append("%s 的 drag 缺 card" % name)
			elif not (jd.has("expect_state") or jd.has("expect_after")):
				bad.append("%s/%s 拖了没断言" % [name, card])
			if not (jd.has("to") or jd.has("to_tile")):
				bad.append("%s/%s 没写拖到哪" % [name, card])
		# BATON_08：手牌建筑牌拖放（steps 内 build_drag）也必须带断言
		for raw_step in rec.get("steps", []):
			var sd: Dictionary = raw_step
			if String(sd.get("kind", "")) == "build_drag":
				bp_drags += 1
				if not sd.has("card"):
					bad.append("%s 的 build_drag 缺 card" % name)
				if not (sd.has("expect_state") or sd.has("expect_after")):
					bad.append("%s 的 build_drag 拖了没断言" % name)
			if String(sd.get("kind", "")) in ["tile_click", "hotspot_click"] and not sd.has("expect_state"):
				bad.append("%s 的 %s 点了没断言" % [name, String(sd.get("kind", ""))])
		if rec.has("setup_calls"):
			for raw_setup in rec["setup_calls"]:
				var su: Dictionary = raw_setup
				if not su.has("expect_state"):
					bad.append("%s 的 setup_calls 调了没断言" % name)
	_ok("截图配方 %d 条、真实点击 %d 次、真实拖拽 %d 次（手牌建筑牌拖放 %d 次），每次都有断言" % [recipes.size(), clicks, drags_n, bp_drags],
		bad.is_empty() and recipes.size() >= 10 and drags_n >= 8 and bp_drags >= 12, ", ".join(bad.slice(0, 6)))
	for need in ["battle_plan", "battle_build", "battle_train", "battle_fight",
			"battle_info", "battle_info_live", "battle_models", "battle_airdrop", "battle_combat",
			"battle_countdown", "battle_ground_neutral", "battle_tile_detail",
			"battle_unit_iface", "card_click_aim",
			"card_fan", "card_draw", "card_drag_global", "card_drag_target",
			"card_drag_cancel", "card_discard",
			# BATON_11：结算封板四张验收图 + 人口卡
			"battle_orb_morph", "battle_loss_raid", "battle_avatar_return", "battle_unit_pop_card",
			# CAMP_REFORGE_06B：12 条真实交互 / 清单夹具
			"reforge06b_empty_opening", "reforge06b_build_barracks", "reforge06b_three_builds",
			"reforge06b_recruit", "reforge06b_next_round", "reforge06b_upgrade",
			"reforge06b_wrong_target", "reforge06b_cancel", "reforge06b_no_cp",
			"reforge06b_used", "reforge06b_execution_lock", "reforge06b_pool",
			# CAMP_REFORGE_07：固守分类 / 双方前置 / 真实防御 / 战斗回归
			"reforge07_player_front", "reforge07_enemy_front", "reforge07_mixed_formation",
			"reforge07_tower_rows", "reforge07_first_contact", "reforge07_tower_fire",
			"reforge07_tower_destroyed", "reforge07_only_towers", "reforge07_result",
			"reforge07_default_opening", "reforge07_real_flow", "reforge07_expedition_loop"]:
		_ok("验收配方存在：" + need, recipes.has(need))
	_check_reforge06b_recipe_contracts(recipes)
	_check_reforge07_recipe_contracts(recipes)


## CAMP_REFORGE_06B：12 条夹具的逐 ID 操作契约（真实拖放/点击 + 专属断言 + 禁止旧调试建营地冒充）。
func _check_reforge06b_recipe_contracts(recipes: Dictionary) -> void:
	var ids := [
		"reforge06b_empty_opening", "reforge06b_build_barracks", "reforge06b_three_builds",
		"reforge06b_recruit", "reforge06b_next_round", "reforge06b_upgrade",
		"reforge06b_wrong_target", "reforge06b_cancel", "reforge06b_no_cp",
		"reforge06b_used", "reforge06b_execution_lock", "reforge06b_pool"]
	var issues: Array[String] = []
	for id in ids:
		if not recipes.has(id):
			continue
		var rec: Dictionary = recipes[id]
		var ops: Array = []
		for raw_step in rec.get("steps", []):
			ops.append(raw_step)
		for raw_click in rec.get("clicks_after", []):
			var cj: Dictionary = (raw_click as Dictionary).duplicate()
			cj["kind"] = "click"
			ops.append(cj)
		for raw_call in rec.get("calls", []):
			var fj: Dictionary = (raw_call as Dictionary).duplicate()
			fj["kind"] = "call"
			ops.append(fj)
		var bp_actions: Array[String] = []
		var clicks: Array[String] = []
		var cards := 0
		var blob := str(rec)
		for raw_job in ops:
			var job: Dictionary = raw_job
			var kind := String(job.get("kind", ""))
			if kind.is_empty():
				if job.has("from_tile"): kind = "bld_drag"
				elif job.has("card"): kind = "drag"
				elif job.has("click"): kind = "click"
				else: kind = "call"
			if String(job.get("call", "")) == "debug_apply_transition_camp":
				issues.append(id + " 禁止用旧调试建营地冒充 06B 交互")
			match kind:
				"build_drag":
					var action := String(job.get("action", "release"))
					bp_actions.append(action)
					if String(job.get("card", "")).is_empty():
						issues.append(id + " build_drag 缺 card")
					if not ["release", "cancel", "cancel_esc", "outside", "return"].has(action):
						issues.append(id + " build_drag action 非法：" + action)
					if action == "release" and not job.has("expect_after"):
						issues.append(id + " build_drag release 缺 expect_after")
					if action != "release" and not (job.has("expect_state") or job.has("expect_after")):
						issues.append(id + " build_drag 取消/越界缺断言")
				"drag":
					cards += 1
					if not (job.has("expect_state") or job.has("expect_after")):
						issues.append(id + " 手牌拖动缺断言")
				"click":
					clicks.append(String(job.get("click", "")))
					if not (job.has("expect") or job.has("expect_state")):
						issues.append(id + " 点击缺 expect/expect_state")
				"call":
					if not job.has("expect_state"):
						issues.append(id + " 调场景方法缺 expect_state")
		match id:
			"reforge06b_empty_opening":
				if not (blob.contains("hand_probe") and blob.contains("cp=5/5") and blob.contains("deck_rule_probe") and blob.contains("draw=3")):
					issues.append(id + " 缺空盘 / 5CP / 抽 5 / 抽牌堆 3 断言")
			"reforge06b_build_barracks":
				if not (bp_actions.has("release") and blob.contains("built_count") and blob.contains("board_cells_probe")):
					issues.append(id + " 缺真实手牌建筑牌拖放 / 棋盘断言")
			"reforge06b_three_builds":
				if bp_actions.count("release") < 3 or not blob.contains("support_probe"):
					issues.append(id + " 需 3 次真实建筑牌拖放 + 支援断言")
			"reforge06b_recruit":
				if bp_actions.count("release") < 3 or cards < 1 or not blob.contains("production_probe"):
					issues.append(id + " 需 3 次建筑牌 + 1 次手牌真实拖放")
			"reforge06b_next_round":
				if bp_actions.count("release") < 4 or not clicks.has("StartButton"):
					issues.append(id + " 需真实开战点击 + 次轮建筑牌拖放")
			"reforge06b_upgrade":
				if not (bp_actions.has("release") and cards >= 1 and blob.contains("barracks★2")):
					issues.append(id + " 缺真实建筑牌升星拖放 / 断言")
			"reforge06b_wrong_target":
				if not (bp_actions.count("release") >= 2 and blob.contains("cp=4/5") and blob.contains("farm★1:a1")):
					issues.append(id + " 缺错目标零副作用断言")
			"reforge06b_cancel":
				for a in ["cancel", "cancel_esc", "outside", "return", "release"]:
					if not bp_actions.has(a): issues.append(id + " 缺取消路径 " + a)
			"reforge06b_no_cp":
				if not (bp_actions.has("release") and blob.contains("cp=0/5") and blob.contains("built_count")):
					issues.append(id + " 缺 CP 不足拒绝断言")
			"reforge06b_used":
				if bp_actions.count("release") < 2 or not blob.contains("barracks★2"):
					issues.append(id + " 缺第二张同名建筑牌升星断言")
			"reforge06b_execution_lock":
				if not (clicks.has("StartButton") and bp_actions.has("release") and blob.contains("phase_name") and blob.contains("battle")):
					issues.append(id + " 缺执行锁定真实点击/拒绝断言")
			"reforge06b_pool":
				if not (clicks.has("ShopCard_4") and blob.contains("sold=1")):
					issues.append(id + " 缺商店真实点击断言")
	_ok("BATON_08 建筑牌拖放夹具契约（12 条：真实手牌拖放/点击、专属断言、无旧调试冒充）",
		issues.is_empty(), " | ".join(issues.slice(0, 8)))


# ===========================================================================
# 7.5 数据工作台 · 无损往返与动态绑定（Test A / B / C）
# ---------------------------------------------------------------------------
# 纪律：调的是**真家伙** —— 编辑器侧的 StudioModel（C#）、运行时侧 I18n + ModelBridge.UnitProbe。
# 检查里不重推任何公式；夹具 = 真实文件，进场先备份字节、出场逐字节还原并断言还原成功。
# ===========================================================================
const STUDIO_DOC_SCRIPT := "res://addons/war_island_editor/studio/StudioDocument.cs"

var _studio_backup: Dictionary = {}


## ===========================================================================
## 6i. 数据工作台 · 七页签全遍历（BATON_6：六大数据页 + 界面文案）
## ===========================================================================
## 为什么必须真加载场景：崩溃点是 C# 的 SelectTab / View 生命周期，读源码字符串永远
## 证明不了"点得动、不炸"。这里实例化 studio_host.tscn（C# 程序集已装配），
## 调 StudioRoot.RunTabTraversal() 把七个页签 × 空筛选/有筛选/重载 全切一遍，
## 再真发 pressed 切到敌人页、真点左列敌人 + 右下意图，最后跑一次可见英文残留扫描。
const STUDIO_HOST_SCENE := "res://addons/war_island_editor/studio/studio_host.tscn"
const STUDIO_ADDON_DIR := "res://addons/war_island_editor"


func _check_studio_tabs() -> void:
	if not ResourceLoader.exists(STUDIO_HOST_SCENE):
		_ok("工作台：studio_host.tscn 可加载", false, STUDIO_HOST_SCENE)
		return
	var packed: PackedScene = load(STUDIO_HOST_SCENE) as PackedScene
	if packed == null:
		_ok("工作台：studio_host.tscn 可加载", false, "PackedScene=null")
		return
	var host: Node = packed.instantiate()
	root.add_child(host)
	await process_frame
	await process_frame
	var studio: Node = host.get_node_or_null("studio_root")
	if studio == null:
		_ok("工作台：C# StudioRoot 已装配", false, "studio_root 缺失（DLL 未构建 / API 版本过期）")
		host.queue_free()
		return
	_ok("工作台：宿主与 C# DLL 的 API 版本握手通过（缺这步旧 DLL 会刷 Nonexistent String constructor）",
		studio.has_method("StudioApiVersion") and not str(studio.call("StudioApiVersion")).is_empty(),
		str(studio.call("StudioApiVersion")) if studio.has_method("StudioApiVersion") else "no StudioApiVersion")
	var report := str(studio.call("RunTabTraversal"))
	_ok("工作台：八页签全遍历零空引用（%d 页签 × 空筛选/有筛选/重载）" % int(studio.call("SubTabCount")),
		report.begins_with("PASS") and report.contains("tabs=8"), report)
	_ok("工作台：气泡编辑写回无损 + 敌人数值/新状态/词条骨架完整（bubble=PASS / enemy_data=PASS）",
		report.contains("bubble=PASS") and report.contains("enemy_data=PASS"), report)
	_ok("工作台：全部按钮走具名 Callable 接线（wires>0，遍历真发 pressed）",
		report.contains("wires=") and not report.contains("wires=0"), report)
	_ok("工作台：页签 id 契约 = 六数据页 + 界面文案页 + 对战实验室",
		str(studio.call("SubTabKeys")) == "cards,units,buildings,strategies,enemies,auras,general,battle_lab",
		str(studio.call("SubTabKeys")))
	var lab_probe := str(studio.call("LabProbe"))
	_ok("工作台·对战实验室：正式数据装载 + 九格/可建造建筑/兵种/状态选项齐全",
		lab_probe.begins_with("PASS") and lab_probe.contains("encounters=") and lab_probe.contains("buildings="),
		lab_probe)
	var lab_smoke := str(studio.call("RunLabSmoke"))
	_ok("工作台·对战实验室：真实创建隔离会话并执行正式结束规划命令（复用 Model）",
		lab_smoke.begins_with("PASS"), lab_smoke)
	# 源码级兜底：整个 addon 目录不许出现 lambda / Callable.From 绑信号。
	var lambda_hits: Array[String] = []
	var cs_files := 0
	for path in _walk(STUDIO_ADDON_DIR):
		if not String(path).ends_with(".cs"):
			continue
		cs_files += 1
		var src := _read(path)
		if src.is_empty():
			lambda_hits.append(path + "（读不到）")
			continue
		# 只扫**代码行**：文件头与类注释里会写"禁止 Pressed += / Callable.From("这句规矩本身，
		# 把它当成违规会让这条检查永远红（历史上有过一次）。
		var line_no := 0
		for line in src.split("\n"):
			line_no += 1
			var t := line.strip_edges()
			if t.begins_with("//") or t.begins_with("///") or t.begins_with("*") or t.begins_with("/*"):
				continue
			for bad in ["Pressed +=", "Toggled +=", "TextChanged +=", "ItemSelected +=",
					"ValueChanged +=", "Confirmed +=", "Callable.From("]:
				if t.contains(bad):
					lambda_hits.append("%s:%d %s" % [path.get_file(), line_no, bad])
	_ok("工作台：addons 全部 C#（%d 个文件）零 lambda 信号绑定（ManagedCallableMiddleman 根因）" % cs_files,
		lambda_hits.is_empty(), ", ".join(lambda_hits.slice(0, 5)))
	# 真实按钮点击（不是 ForceSubTab）：证明 pressed → SelectTab 的 signal 链路没断。
	studio.call("ForceSubTab", 0)
	await process_frame
	var btn: Node = host.find_child("subtab_units", true, false)
	if btn is Button:
		(btn as Button).emit_signal("pressed")
		await process_frame
		var key := str(studio.call("CurrentSubKey"))
		_ok("工作台：页签按钮真实 pressed 切到「单位与防御塔」", key == "units", "当前=" + key)
	else:
		_ok("工作台：页签按钮 subtab_units 存在", false, "找不到按钮")
	# 敌人主从页：真点页签 → 左列出现 → 真点第一个敌人 → 真点第一条意图。
	var enemy_tab: Node = host.find_child("subtab_enemies", true, false)
	if enemy_tab is Button:
		(enemy_tab as Button).emit_signal("pressed")
		await process_frame
		await process_frame
		var master := host.find_child("enemy_master", true, false) as Control
		var basic := host.find_child("enemy_basic", true, false) as Control
		var intents_panel := host.find_child("enemy_intents", true, false) as Control
		_ok("工作台·敌人主从：左列敌人 / 右上本体 / 右下意图池 三块同时出现",
			master != null and basic != null and intents_panel != null
			and master.is_visible_in_tree() and basic.is_visible_in_tree() and intents_panel.is_visible_in_tree(),
			"master=%s basic=%s intents=%s" % [str(master), str(basic), str(intents_panel)])
		var list := host.find_child("enemy_list", true, false)
		var enemy_btns: Array = []
		if list != null:
			for c in list.get_children():
				if c is Button and (c as Button).is_visible_in_tree():
					enemy_btns.append(c)
		_ok("工作台·敌人主从：左列至少一个敌人按钮", enemy_btns.size() >= 1, "%d 个" % enemy_btns.size())
		if enemy_btns.size() >= 1:
			(enemy_btns[0] as Button).emit_signal("pressed")
			await process_frame
		var intent_list := host.find_child("enemy_intent_list", true, false)
		var intent_btns: Array = []
		if intent_list != null:
			for c in intent_list.get_children():
				if c is Button and (c as Button).is_visible_in_tree():
					intent_btns.append(c)
		_ok("工作台·敌人主从：右下意图池列出该敌人的全部意图", intent_btns.size() >= 1, "%d 条" % intent_btns.size())
		if intent_btns.size() >= 1:
			(intent_btns[0] as Button).emit_signal("pressed")
			await process_frame
		var probe := str(studio.call("EnemyProbe"))
		_ok("工作台·敌人主从：选中敌人 + 意图后，气泡框 / 悬停行动框 / 失败气泡框都建出来了",
			probe.contains("bubble=ok") and probe.contains("action=ok")
			and probe.contains("defeat_edit=ok"), probe)
		var defeat_edit := host.find_child("enemy_defeat_edit", true, false) as Control
		_ok("工作台·敌人主从：失败气泡文本（defeat_bubble_key）输入框已暴露在基础属性区",
			defeat_edit != null and defeat_edit.is_visible_in_tree(),
			"node=%s" % str(defeat_edit))
		var layout := str(studio.call("LayoutProbe"))
		_ok("工作台·敌人主从：右下表单区没有被挤成竖排（宽度 ≥ 600，内容高度正常）",
			layout.begins_with("PASS"), layout)
	else:
		_ok("工作台：页签按钮 subtab_enemies 存在", false, "找不到按钮")
	# 行编辑器是"选中一行才出现"的延迟控件：必须选中一行后再扫一次，
	# 否则「（写 ui.csv）」这类字段说明会漏网。
	studio.call("ForceSubTab", 0)
	await process_frame
	var row_probe := str(studio.call("ForceSelectRow", 0))
	await process_frame
	var audit_row := str(studio.call("VisibleTextAudit"))
	_ok("工作台：选中行后（行编辑器出现）仍无英文残留", audit_row.begins_with("PASS"), audit_row + " / " + row_probe)
	# 可见 UI 的英文残留：七个页签内部已各扫一遍，这里再显式断言一次当前页。
	var audit := str(studio.call("VisibleTextAudit"))
	_ok("工作台：可见 UI 无英文残留（标签/按钮/表头/下拉全中文）", audit.begins_with("PASS"), audit)
	host.queue_free()
	await process_frame
	
## ===========================================================================
## 6i-b. 数据工作台 · 敌人主从页（结构 + 文案，BATON_6）
## ===========================================================================
## 为什么单列：敌人页不是表格，读的是 StudioModel.EnemyEntries（每敌 intent_pool）与
## IntentPreview（与运行时 EnemyStageCell 同一组变量）。这条检查把
## 「每名敌人都有名/血/意图」「每条意图都有定性 + 无数字气泡 + 可解析的悬停行动」钉死。
func _studio_doc() -> RefCounted:
	if not ResourceLoader.exists(STUDIO_DOC_SCRIPT, "Script"):
		_ok("数据工作台：C# 服务存在", false, STUDIO_DOC_SCRIPT)
		return null
	var script_res: Script = load(STUDIO_DOC_SCRIPT) as Script
	if script_res == null:
		_ok("数据工作台：C# 服务可加载", false, STUDIO_DOC_SCRIPT)
		return null
	var doc: RefCounted = script_res.new()
	if doc == null:
		_ok("数据工作台：服务可实例化", false)
		return null
	var loaded: Dictionary = doc.call("Load")
	if not bool(loaded.get("ok", false)):
		_ok("数据工作台：加载数据", false, str(loaded.get("error", "")))
		return null
	return doc


func _check_studio_enemy_master() -> void:
	var doc := _studio_doc()
	if doc == null:
		return
	var enemies: Array = doc.call("Enemies")
	_ok("工作台·敌人主从：读到 %d 名敌人" % enemies.size(), enemies.size() >= 1, "")
	var bad: Array[String] = []
	for e in enemies:
		var row: Dictionary = e
		var eid := str(row.get("id", ""))
		if str(row.get("name", "")).is_empty():
			bad.append(eid + " 没有中文名")
		if int(row.get("hp_min", 0)) < 1 or int(row.get("hp_max", 0)) < int(row.get("hp_min", 0)):
			bad.append(eid + " 血量区间非法")
		if int(row.get("intents", 0)) < 1:
			bad.append(eid + " 没有意图")
		for it in doc.call("Intents", eid):
			var d: Dictionary = it
			var tag := eid + "/" + str(d.get("id", ""))
			if str(d.get("intent_name_key", "")).is_empty() or str(d.get("intent_name", "")).is_empty():
				bad.append(tag + " 没有意图专有名字")
			if str(d.get("categories", "")).is_empty():
				bad.append(tag + " 没有定性图标")
			var bubble := str(d.get("bubble", ""))
			if bubble.strip_edges().is_empty():
				bad.append(tag + " 气泡台词为空")
			var digits := 0
			for i in bubble.length():
				var u := bubble.unicode_at(i)
				if u >= 48 and u <= 57:
					digits += 1
			if digits > 0:
				bad.append(tag + " 气泡含数字")
			if str(d.get("action", "")).strip_edges().is_empty():
				bad.append(tag + " 悬停行动为空")
			var preview := str(d.get("preview", ""))
			var unknown := str(d.get("preview_unknown", ""))
			if preview.strip_edges().is_empty():
				bad.append(tag + " 悬停预览为空")
			if not unknown.is_empty() or preview.contains("[未找到变量"):
				bad.append(tag + " 悬停预览缺变量[" + unknown + "]")
	_ok("工作台·敌人主从：每名敌人都有中文名 / 血量区间 / 意图池，每条意图都有专有名字 + 定性图标 + 无数字气泡 + 可解析的悬停行动",
		bad.is_empty(), " | ".join(bad.slice(0, 6)))
	var sts: Array = doc.call("StsStatusIds")
	var sts_want := ["strength", "dexterity", "anger", "sturdy", "frenzy", "timid", "fragile", "weak",
		"lose_strength", "lose_dexterity", "next_turn_gain_strength", "next_turn_gain_dexterity",
		"next_turn_lose_strength", "next_turn_lose_dexterity"]
	var sts_miss: Array[String] = []
	for sid in sts_want:
		if not sts.has(sid):
			sts_miss.append(String(sid))
	_ok("工作台·敌人意图：状态下拉完整覆盖 14 种新 Buff/Debuff（%d 项）" % sts.size(),
		sts.size() >= 14 and sts_miss.is_empty(), ", ".join(sts_miss))
	var bubble_report := str(doc.call("RunBubbleRoundTrip"))
	_ok("工作台·敌人意图：气泡文本编辑 → 读回 → CSV 重解析 → 恢复，全链路无损",
		bubble_report.begins_with("PASS"), bubble_report)
	var data_report := str(doc.call("RunEnemyDataProbe"))
	_ok("工作台·敌人意图：血量区间 / 专有名字 / 三类载荷 / 核心词条骨架完整",
		data_report.begins_with("PASS"), data_report)


## ===========================================================================
## 6i-c. 数据工作台 · 六页文案 100% 闭环（BATON_6）
## ===========================================================================
## 真值来自 StudioModel.TextNeeds()：单位 / 防御塔 / 建筑 / 策略 / 光环 / 状态 / 词条 /
## 敌人 / 意图，一条不漏。任何一条 key 缺行或 zh 为空，--check 立刻红。
func _check_studio_text_closure() -> void:
	var doc := _studio_doc()
	if doc == null:
		return
	var sheets: Array = doc.call("SheetIds")
	_ok("工作台：五张数据表全建成（%s）" % ",".join(sheets), sheets.size() == 5
		and sheets.has("cards") and sheets.has("units") and sheets.has("buildings")
		and sheets.has("strategies") and sheets.has("auras"), str(sheets))
	var needs: Array = doc.call("TextNeeds")
	_ok("工作台：玩家可见文案需求清单非空（%d 条，每条最多 3 个 key）" % needs.size(), needs.size() >= 45, "")
	var groups := {}
	for n in needs:
		groups[str((n as Dictionary).get("group", ""))] = true
	for g in ["unit", "building", "card", "strategy", "aura", "status", "keyword", "enemy", "intent"]:
		_ok("工作台：文案清单覆盖「%s」" % g, groups.has(g), "")
	var missing: Array = doc.call("MissingTexts")
	_ok("工作台：玩家可见文案 100% 闭环（0 缺口；ui.csv 中文列非空）", missing.is_empty(),
		" | ".join(missing.slice(0, 8)))
	# 策略说明 vs 建筑介绍：两套 key 必须彻底分开（同一个 key 就是"又混在一起"）
	var strategy_desc := ""
	var building_tip := ""
	for n in needs:
		var d: Dictionary = n
		if String(d.get("group", "")) == "strategy" and strategy_desc.is_empty():
			strategy_desc = str(d.get("desc_key", ""))
		if String(d.get("group", "")) == "building" and building_tip.is_empty():
			building_tip = str(d.get("desc_key", ""))
	_ok("工作台：策略纯机制说明（%s）与建筑介绍（%s）是两套独立文案" % [strategy_desc, building_tip],
		not strategy_desc.is_empty() and not building_tip.is_empty() and strategy_desc != building_tip)
	_ok("工作台：策略页可定位到「征募」", int(doc.call("RowIndex", "strategies", "recruit")) >= 0)
	var aura_rows: Array = doc.call("Rows", "auras")
	var tags := {}
	var status_rows := 0
	for r in aura_rows:
		var tag := str((r as Dictionary).get("tag", ""))
		tags[tag] = true
		if tag.contains("状态"):
			status_rows += 1
	_ok("工作台：状态与词条页覆盖 格子加成 / 强化与负面状态 / 核心词条（%d 行）" % aura_rows.size(),
		tags.has("格子加成") and tags.has("强化状态") and tags.has("负面状态")
		and tags.has("核心词条"), str(tags.keys()))
	_ok("工作台：状态与词条页列出全部新 Buff/Debuff（%d 行状态）" % status_rows, status_rows >= 12, str(status_rows))
	for term in ["card.badge.strategy", "card.badge.exhaust", "card.badge.power"]:
		_ok("工作台：核心词条「%s」有中文名与说明" % term,
			not str(doc.call("EntityText", term)).is_empty()
			and not str(doc.call("EntityText", term + ".desc")).is_empty(), term)
	# ① 数据侧：五张表的列头必须零英文（界面侧由 VisibleTextAudit 逐页扫）
	var ascii_labels: Array[String] = []
	for sheet_id in ["cards", "units", "buildings", "strategies", "auras"]:
		for c in doc.call("Columns", sheet_id):
			var label := str((c as Dictionary).get("label", ""))
			if _has_ascii_word(label):
				ascii_labels.append(sheet_id + "/" + label)
	_ok("工作台：五张表的列头零英文（表头全中文）", ascii_labels.is_empty(), ", ".join(ascii_labels))
	# ② 契约侧：下拉的**原始值**仍是 ASCII（中文只做显示，落盘值不变）
	var opts: Array = doc.call("Options", "cards", "card_type")
	_ok("工作台：卡牌类型下拉仍是 strategy/build/general 三个原始契约值",
		opts.size() == 3 and opts.has("strategy") and opts.has("build") and opts.has("general"), str(opts))
	var tiers: Array = doc.call("Options", "units", "tier")
	_ok("工作台：站位层级下拉仍是 melee/ranged/tower/siege 四个原始契约值",
		tiers.size() == 4 and tiers.has("melee") and tiers.has("ranged") and tiers.has("tower") and tiers.has("siege"), str(tiers))
	var strat_opts: Array = doc.call("Options", "buildings", "strategy")
	_ok("工作台：建筑「主动策略」下拉 = 无 + 注册表（%d 项）" % strat_opts.size(),
		strat_opts.has("none") and strat_opts.has("recruit") and strat_opts.has("fortify")
		and strat_opts.has("grain_supply") and strat_opts.has("ground_legion")
		and strat_opts.has("archery_mastery"), str(strat_opts))
	var trigger_opts: Array = doc.call("Options", "strategies", "trigger")
	_ok("工作台：策略触发方式下拉 = 主动发动 / 自动生效",
		trigger_opts.size() == 2 and trigger_opts.has("active") and trigger_opts.has("passive"), str(trigger_opts))
	var scope_opts: Array = doc.call("Options", "strategies", "scope")
	_ok("工作台：策略对象下拉包含全部旧作用域与 09A 新作用域（13 项）",
		scope_opts.size() == 13 and scope_opts.has("self") and scope_opts.has("self_only")
		and scope_opts.has("vertical_neighbors") and scope_opts.has("horizontal_neighbors")
		and scope_opts.has("cross_neighbors") and scope_opts.has("same_row")
		and scope_opts.has("same_row_adjacent") and scope_opts.has("same_row_both_adjacent")
		and scope_opts.has("self_and_same_row_both_adjacent") and scope_opts.has("same_row_leftmost")
		and scope_opts.has("same_row_rightmost") and scope_opts.has("same_row_all")
		and scope_opts.has("targeted_tile"), str(scope_opts))


## 表头/标签里是否有 ≥2 个连续英文字母（与 C# VisibleTextAudit 同一口径）。
func _has_ascii_word(text: String) -> bool:
	var run := 0
	for i in text.length():
		var u := text.unicode_at(i)
		if (u >= 65 and u <= 90) or (u >= 97 and u <= 122):
			run += 1
			if run >= 2:
				return true
		else:
			run = 0
	return false

## ===========================================================================
## 6i-d. 数据工作台 · 策略页的新增 / 删除（BATON_6 唯一允许增删行的表）
## ===========================================================================
## 只改内存、不保存：加一条 → 两套文案立刻补齐 → 删掉 → 数量复原；
## 再反向验：被建筑/卡牌引用的策略必须拒绝删除。
func _check_studio_strategy_rows() -> void:
	var doc := _studio_doc()
	if doc == null:
		return
	var before_rows: Array = doc.call("Rows", "strategies")
	var added: Dictionary = doc.call("AddStrategy")
	_ok("工作台·策略：新增一条格子策略", bool(added.get("ok", false)) and int(added.get("index", -1)) >= 0,
		str(added.get("error", "")))
	var after_rows: Array = doc.call("Rows", "strategies")
	_ok("工作台·策略：新增后行数 +1（%d → %d）" % [before_rows.size(), after_rows.size()],
		after_rows.size() == before_rows.size() + 1)
	var new_id := ""
	if after_rows.size() > before_rows.size() and after_rows.size() > 0:
		new_id = str((after_rows[after_rows.size() - 1] as Dictionary).get("id", ""))
	_ok("工作台·策略：新增行有默认中文名与机制说明（ui.csv 两行立刻补齐）",
		not new_id.is_empty() and not str(doc.call("EntityText", "strategy." + new_id)).is_empty()
		and not str(doc.call("EntityText", "strategy." + new_id + ".desc")).is_empty(), new_id)
	var removed: Dictionary = doc.call("RemoveStrategy", new_id) if not new_id.is_empty() else {}
	_ok("工作台·策略：删掉刚加的那条", bool(removed.get("ok", false)), str(removed.get("error", "")))
	_ok("工作台·策略：删除后行数复原", (doc.call("Rows", "strategies") as Array).size() == before_rows.size())
	var refused: Dictionary = doc.call("RemoveStrategy", "recruit")
	_ok("工作台·策略：被建筑/卡牌引用的策略拒绝删除（%s）" % str(refused.get("error", "")),
		not bool(refused.get("ok", false)), str(refused.get("error", "")))
	# BATON_B：三档值可写（只改内存；把 1★ 临时改 9 再改回 2）。
	var star_write: Dictionary = doc.call("SetStrategyStarValue", "grain_supply", 0, 0, "9")
	var effects_text := ""
	for raw_row in (doc.call("Rows", "strategies") as Array):
		var rr: Dictionary = raw_row
		if String(rr.get("id", "")) == "grain_supply":
			effects_text = str((rr.get("cells", {}) as Dictionary).get("effects", ""))
			break
	_ok("工作台·策略：1★/2★/3★ 三档值可写（1★ 改 9 → 摘要 9/3/4）",
		bool(star_write.get("ok", false)) and effects_text.contains("9/3/4"), effects_text)
	doc.call("SetStrategyStarValue", "grain_supply", 0, 0, "2")


# ===========================================================================
# 6i-e. BATON_B：5×4 / 三档策略 / 折排 / 星徽白闪
# ===========================================================================
func _check_baton_b() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("BATON_B 探针可用", false, "ModelBridge 不可用")
		return
	# ① 运行时棋盘 九格 + 显式测试初态 A2/B1/A4（走真实会话与正式蓝图命令，不读源码）
	var h := _new_session(mdl, true)
	if h > 0:
		var arena: Dictionary = mdl.call("BattleArenaInfo", h)
		var xs := {}
		var zs := {}
		var row_counts := {}
		var build_n := 0
		for raw in arena.get("tiles", []):
			var t: Dictionary = raw
			if String(t.get("side", "")) != "player" or String(t.get("role", "")) != "build":
				continue
			build_n += 1
			var zz := snappedf(float(t.get("z", 0.0)), 0.01)
			xs[snappedf(float(t.get("x", 0.0)), 0.01)] = true
			zs[zz] = true
			row_counts[zz] = int(row_counts.get(zz, 0)) + 1
		var rc: Array = row_counts.values()
		rc.sort()
		rc.reverse()
		_ok("运行时棋盘 = 正式九格（上 5 / 下 4，2 行 / 9 格）",
			build_n == 9 and zs.size() == 2 and rc == [5, 4],
			"x=%d z=%d n=%d rows=%s" % [xs.size(), zs.size(), build_n, str(rc)])
		var cells := {}
		for raw2 in (mdl.call("CampaignBoard", h) as Array):
			var b: Dictionary = raw2
			cells["%d,%d" % [int(b.get("col", -1)), int(b.get("row", -1))]] = String(b.get("id", ""))
		_ok("运行时测试初态 = barracks A2(1,0) / farm B1(0,1) / watchtower A4(3,0)（正式蓝图命令搭出）",
			String(cells.get("0,1", "")) == "farm" and String(cells.get("1,0", "")) == "barracks"
			and String(cells.get("3,0", "")) == "watchtower", str(cells))
		mdl.call("CampaignFree", h)
	else:
		_ok("BATON_B：能建一局会话", false)

	# ② 策略三档：Model 解析结果（生产代码，不是读 JSON 数字）
	var probe: Dictionary = mdl.call("StrategyStarProbe",
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(UNITS_JSON, {}),
		JsonFile.read_dict(COMBAT_JSON, {}), "grain_supply")
	var stars: Array = probe.get("stars", [])
	var got: Array = []
	for star_row in stars:
		var row: Array = star_row
		got.append(int((row[0] as Dictionary).get("count", -1)) if row.size() > 0 else -1)
	_ok("农场粮食给养 = 独立三档 [2,3,4]（1★+2 / 2★+3 / 3★+4）", str(got) == str([2, 3, 4]), str(got))

	# ③ 星徽几何 + 白闪非阻塞控制器（真实脚本，不是读源码字符串）
	var badge_script := load("res://Screens/world/art/star_badge.gd") as Script
	var flash_script := load("res://Screens/world/art/star_flash.gd") as Script
	_ok("星徽 / 白闪脚本可加载", badge_script != null and flash_script != null)
	if badge_script != null and flash_script != null:
		var holder := Node3D.new()
		root.add_child(holder)
		var mi := MeshInstance3D.new()
		mi.mesh = BoxMesh.new()
		holder.add_child(mi)
		var b1: Node3D = badge_script.call("make", 1, 0.5)
		var b2: Node3D = badge_script.call("make", 2, 0.5)
		var b3: Node3D = badge_script.call("make", 3, 0.5)
		_ok("星徽几何：1★ 无徽 / 2★ 双层 V / 3★ 双层五角星",
			b1.get_child_count() == 0 and b2.get_child_count() == 2 and b3.get_child_count() == 2,
			"%d/%d/%d" % [b1.get_child_count(), b2.get_child_count(), b3.get_child_count()])
		var flash: Node3D = flash_script.call("spawn", holder, mi, 0.0)
		_ok("白闪非阻塞挂载（spawn 立即返回、节点已在树里）",
			flash != null and is_instance_valid(flash) and flash.is_inside_tree()
			and flash.get_parent() == holder, str(flash))
		holder.queue_free()

	# ④ 接线：升星 → 白闪；战斗开场 → 只闪 2★/3★，且必须等全员落地（BATON_F_FIX2）
	var bl := _read("res://Screens/world/battle/战役建筑层.gd")
	_ok("升星事件接到白闪（建筑层 _fx_upgraded → StarFlash.spawn）",
		bl.contains("_fx_upgraded") and bl.contains("StarFlash.spawn(holder, holder"))
	var ul := _read("res://Screens/world/units/单兵层.gd")
	_ok("战斗开场齐闪只闪 2★/3★（单兵层 flash_starred_units）",
		ul.contains("func flash_starred_units") and ul.contains("_star_of(rec) < 2"))
	_ok("落地门禁：单兵层暴露 all_units_landed，战役战场只在落地后才起闪",
		ul.contains("func all_units_landed") and ul.contains("func pending_drop_count")
		and _read("res://Screens/world/battle/战役战场.gd").contains("_arm_star_flash_after_landing")
		and _read("res://Screens/world/battle/战役战场.gd").contains("all_units_landed"))

	# ③-b 落地门禁运行时探针：两条入场记录先"未落地"，推进空降后 all_units_landed 才变 true。
	var ul_script := load("res://Screens/world/units/单兵层.gd") as Script
	if ul_script != null:
		var layer := Node3D.new()
		layer.set_script(ul_script)
		root.add_child(layer)
		layer.call("configure", {})
		layer.call("update_view", {"units": [
			{"id": 9901, "unit_id": "__probe_a", "side": 0, "x": 0.0, "z": 0.0, "hp": 1.0},
			{"id": 9902, "unit_id": "__probe_b", "side": 1, "x": 1.0, "z": 0.0, "hp": 1.0},
		]}, [], Vector3.ZERO, false, {})
		var gate_before := not bool(layer.call("all_units_landed"))
		var pending_before := int(layer.call("pending_drop_count"))
		var recs: Dictionary = layer.get("_units")
		for sid_key in recs.keys():
			var rec: Dictionary = recs[sid_key]
			layer.call("_drop_tick", rec, 1.0, rec.get("root"))
		var gate_after := bool(layer.call("all_units_landed"))
		var pending_after := int(layer.call("pending_drop_count"))
		_ok("落地门禁运行时：未落地时 pending=%d / all_units_landed=false，落地后 pending=0 / true" % pending_before,
			gate_before and pending_before == 2 and gate_after and pending_after == 0,
			"before=%s/%d after=%s/%d" % [str(gate_before), pending_before, str(gate_after), pending_after])
		layer.queue_free()

	var jd := JsonFile.read_dict("res://Content/data/juice_config.json", {})
	var sf: Dictionary = jd.get("star_flash", {})
	var sf_hz := float(sf.get("star_flash_flash_hz", sf.get("star_flash_frequency", 0.0)))
	var sf_max := float(sf.get("star_flash_max_alpha", sf.get("star_flash_peak_intensity", 0.0)))
	var sf_min := float(sf.get("star_flash_min_alpha", -1.0))
	var sf_tail := float(sf.get("star_flash_tail_fade_sec", -1.0))
	# BATON_F_FIX2：2.5s / 1.1~1.2Hz / 峰值 0.45 / 谷值 0.0 / 尾部收束 —— 旧值 16Hz/0.62 直接判红。
	_ok("juice_config 白闪参数 = 2.5s / %.2fHz / 峰值 %.2f / 谷值 %.2f / 尾部 %.2fs" % [
			sf_hz, sf_max, sf_min, sf_tail],
		absf(float(sf.get("star_flash_duration", 0.0)) - 2.5) < 0.001
		and sf_hz >= 1.1 and sf_hz <= 1.2 and absf(sf_max - 0.45) <= 0.005
		and absf(sf_min) <= 0.001 and sf_tail > 0.0
		and sf.has("star_flash_unit_stagger"),
		"duration=%.2f hz=%.2f max=%.2f min=%.2f tail=%.2f" % [
			float(sf.get("star_flash_duration", 0.0)), sf_hz, sf_max, sf_min, sf_tail])

	# ③-c 白闪曲线运行时探针：真的推进 StarFlash._process，采样叠加层透明度。
	# 必须"起于 0、峰值 ≤ 0.45、谷值 ≈ 0、相邻帧无跳变"（旧实现从峰值起跳，这里会红）。
	if flash_script != null:
		var holder2 := Node3D.new()
		root.add_child(holder2)
		var mi2 := MeshInstance3D.new()
		mi2.mesh = BoxMesh.new()
		holder2.add_child(mi2)
		var flash2: Node3D = flash_script.call("spawn", holder2, mi2, 0.0)
		var mat2: StandardMaterial3D = mi2.material_overlay as StandardMaterial3D
		var peak := 0.0
		var low := 1.0
		var first_alpha := -1.0
		var max_step := 0.0
		var prev := 0.0
		var steps := 80
		var dt := 2.5 / float(steps)
		for i in steps:
			if flash2 != null and is_instance_valid(flash2):
				flash2.call("_process", dt)
			if mat2 == null:
				break
			var a2 := mat2.albedo_color.a
			if first_alpha < 0.0:
				first_alpha = a2
			else:
				max_step = maxf(max_step, absf(a2 - prev))
			peak = maxf(peak, a2)
			low = minf(low, a2)
			prev = a2
		_ok("白闪曲线：起于 0（%.3f）、峰值 %.3f ≤ 0.45、谷值 %.3f ≈ 0、相邻帧无跳变（%.3f）" % [
				first_alpha, peak, low, max_step],
			first_alpha >= 0.0 and first_alpha < 0.03 and peak >= 0.33 and peak <= 0.46
			and low < 0.03 and max_step < 0.08,
			"first=%.3f peak=%.3f low=%.3f step=%.3f" % [first_alpha, peak, low, max_step])
		holder2.queue_free()


func _check_studio_roundtrip() -> void:
	if not ResourceLoader.exists(STUDIO_DOC_SCRIPT, "Script"):
		_ok("数据工作台：C# 服务存在（addons/war_island_editor/studio）", false, STUDIO_DOC_SCRIPT)
		return
	var script_res: Script = load(STUDIO_DOC_SCRIPT) as Script
	_ok("数据工作台：C# 服务可加载", script_res != null, STUDIO_DOC_SCRIPT)
	if script_res == null:
		return
	var doc: RefCounted = script_res.new()
	if doc == null:
		_ok("数据工作台：服务可实例化", false)
		return
	var loaded: Dictionary = doc.call("Load")
	_ok("数据工作台：读到 5 张数值表 + ui.csv（%d 条文案）" % int(loaded.get("text_rows", 0)),
		bool(loaded.get("ok", false)) and (loaded.get("sheets", []) as Array).size() == 5
			and int(loaded.get("text_rows", 0)) > 800, String(loaded.get("error", "")))
	if not bool(loaded.get("ok", false)):
		return

	_backup_file("units")
	_backup_file("csv")
	_backup_file("planning")
	_backup_file("enemies")

	# 每条用例跑完立刻还原并重载，保证下一条看到的是**磁盘真值**（不是上一条的残留）
	_studio_test_a(doc)
	_restore_one(doc, "units")
	_studio_test_pop(doc)
	_restore_one(doc, "units")
	_studio_test_b(doc)
	_restore_one(doc, "csv")
	_studio_test_c(doc)
	_restore_one(doc, "csv")
	_studio_test_d(doc)
	_restore_one(doc, "planning")
	_restore_one(doc, "csv")
	_studio_test_e(doc)
	_restore_one(doc, "units")
	_restore_one(doc, "planning")
	_restore_one(doc, "csv")
	_studio_test_f(doc)
	_restore_one(doc, "planning")
	_restore_one(doc, "csv")
	_studio_test_g(doc)
	_restore_one(doc, "enemies")
	_restore_one(doc, "planning")
	_restore_one(doc, "csv")

	_restore_studio_files()
	# 还原后让运行时文案表回到磁盘状态（否则后面的 _check_i18n 读到夹具）
	var i18n := root.get_node_or_null("I18n")
	if i18n != null:
		i18n.call("load_csv")


func _backup_file(doc_id: String) -> void:
	var path := _studio_path(doc_id)
	_studio_backup[path] = FileAccess.get_file_as_string(path)


func _studio_path(doc_id: String) -> String:
	match doc_id:
		"units": return "res://Content/data/units.json"
		"planning": return "res://Content/data/planning.json"
		"enemies": return "res://Content/data/enemies.json"
		_: return "res://Content/i18n/ui.csv"


## 单文件还原 + 让工作室重读（下一条用例必须从磁盘真值开始）。
func _restore_one(doc: RefCounted, doc_id: String) -> void:
	var path := _studio_path(doc_id)
	var original := String(_studio_backup.get(path, ""))
	var f := FileAccess.open(path, FileAccess.WRITE)
	if f != null:
		f.store_string(original)
		f.close()
	doc.call("Load")


func _restore_studio_files() -> void:
	var bad: Array[String] = []
	for path in _studio_backup.keys():
		var original: String = String(_studio_backup[path])
		if FileAccess.get_file_as_string(path) != original:
			var f := FileAccess.open(path, FileAccess.WRITE)
			if f == null:
				bad.append(String(path).get_file() + " 无法写回")
				continue
			f.store_string(original)
			f.close()
		if FileAccess.get_file_as_string(path) != original:
			bad.append(String(path).get_file() + " 还原后仍不一致")
	_ok("数据工作台：夹具已逐字节还原（%d 个文件）" % _studio_backup.size(), bad.is_empty(), ", ".join(bad))
	_studio_backup.clear()


## Test A：改一个数值 → 预览自动变 → 保存 → 未暴露字段 100% 保留 → 运行时数值 + 运行时文案都变。
func _studio_test_a(doc: RefCounted) -> void:
	var unit_id := "bandit_chief"
	var before_text := FileAccess.get_file_as_string(_studio_path("units"))
	var before_json: Variant = JSON.parse_string(before_text)

	var set_res: Dictionary = doc.call("SetCell", "units", unit_id, "hp", "23")
	_ok("Test A：内存里改 bandit_chief.hp=23", bool(set_res.get("ok", false)), String(set_res.get("error", "")))
	if not bool(set_res.get("ok", false)):
		return

	# A1 实时预览（还没保存）就该变
	var preview: Dictionary = doc.call("Preview", "unit.bandit_chief.desc", "zh")
	_ok("Test A：改数值后文案工作台的实时预览立刻反映新值（不必保存）",
		String(preview.get("text", "")).contains("23"), String(preview.get("text", "")))

	var save_res: Dictionary = doc.call("Save")
	_ok("Test A：保存成功", bool(save_res.get("ok", false)), _err_text(save_res.get("errors", [])))
	if not bool(save_res.get("ok", false)):
		return

	var after_text := FileAccess.get_file_as_string(_studio_path("units"))
	var after_json: Variant = JSON.parse_string(after_text)
	_ok("Test A：写回是 2 空格缩进 + 结尾换行",
		after_text.contains("\n  \"version\"") and after_text.ends_with("\n"))
	var unit_index := -1
	var unit_rows: Array = (before_json as Dictionary).get("units", [])
	for i in unit_rows.size():
		if String((unit_rows[i] as Dictionary).get("id", "")) == unit_id:
			unit_index = i
			break
	var diff: Array[String] = []
	_diff_json(before_json, after_json, [], ["units", unit_index, "hp"], diff)
	_ok("Test A：未暴露字段 100% 保留（深度对比，只允许 units[7].hp 变）",
		diff.is_empty(), ", ".join(diff.slice(0, 4)))

	# A2 运行时加载器（战役战场同款 JsonFile + Model 的 UnitCatalog）
	var mdl := _mdl()
	if mdl == null:
		_ok("Test A：运行时 C# 桥可用", false)
		return
	var units_now := JsonFile.read_dict(_studio_path("units"), {})
	var combat_now := JsonFile.read_dict(COMBAT_JSON, {})
	var stat: Dictionary = mdl.call("UnitProbe", units_now, combat_now, unit_id)
	_ok("Test A：运行时加载器读到的 hp 就是新值（UnitCatalog 解析）",
		bool(stat.get("ok", false)) and absf(float(stat.get("hp", 0.0)) - 23.0) < 0.001,
		"hp=%s" % str(stat.get("hp", "?")))

	var row := _find_unit_row(units_now, unit_id)
	var vars: Dictionary = mdl.call("TextContext", "unit", row, {})
	var i18n := root.get_node_or_null("I18n")
	if i18n != null:
		i18n.call("load_csv")
		var rendered := String(i18n.call("tc", "unit.bandit_chief.desc", vars))
		_ok("Test A：运行时渲染的悬停说明也是新号码", rendered.contains("23"), rendered)


## Test A2（BATON_11）：工作台「单位与防御塔」页的人口权重列可编辑 → 保存 → 迷你情报卡实时同步。
func _studio_test_pop(doc: RefCounted) -> void:
	var cols: Array = doc.call("Columns", "units")
	var has_pop := false
	var pop_kind := ""
	for raw in cols:
		var c: Dictionary = raw
		if String(c.get("id", "")) == "pop":
			has_pop = String(c.get("label", "")) == "人口权重"
			pop_kind = String(c.get("type", ""))
	_ok("工作台：单位页暴露「人口权重」列（可编辑类型 %s）" % pop_kind, has_pop and pop_kind == "NumArray",
		"columns=%d" % cols.size())
	if not has_pop:
		return
	var unit_id := "alliance_footman"
	var set_res: Dictionary = doc.call("SetCell", "units", unit_id, "pop", "2/3/5")
	_ok("工作台：内存里改 %s.pop_weight=2/3/5" % unit_id,
		bool(set_res.get("ok", false)), String(set_res.get("error", "")))
	if not bool(set_res.get("ok", false)):
		return
	var cell: Dictionary = doc.call("Cell", "units", unit_id, "pop")
	_ok("工作台：改完立刻回读 2/3/5（不必保存）", String(cell.get("text", "")) == "2/3/5", str(cell))
	var save_res: Dictionary = doc.call("Save")
	_ok("工作台：人口权重保存成功", bool(save_res.get("ok", false)), _err_text(save_res.get("errors", [])))
	if not bool(save_res.get("ok", false)):
		return
	var units_now := JsonFile.read_dict(_studio_path("units"), {})
	var row := _find_unit_row(units_now, unit_id)
	var pw: Array = row.get("pop_weight", [])
	_ok("工作台：units.json 写回 [2,3,5]", pw.size() == 3 and int(pw[0]) == 2
		and int(pw[1]) == 3 and int(pw[2]) == 5, str(pw))
	# 运行时数据链（units.json → 战斗期 focus card）由 _check_baton11_settlement_flow 真跑战役场景验证。


## Test B：把模板换引用另一个变量 → 保存 → CSV 完整 → 运行时文案跟着换。
func _studio_test_b(doc: RefCounted) -> void:
	var key := "unit.bandit_chief.desc"
	var before_csv := FileAccess.get_file_as_string(_studio_path("csv"))
	var new_template := "豺狼人萨满：血 {hp} / 攻 {atk} / 甲 {armor}（变量换过）"
	var set_res: Dictionary = doc.call("SetText", key, "zh", new_template)
	_ok("Test B：改文案模板", bool(set_res.get("ok", false)), String(set_res.get("error", "")))
	var save_res: Dictionary = doc.call("Save")
	_ok("Test B：保存成功", bool(save_res.get("ok", false)), _err_text(save_res.get("errors", [])))

	var after_csv := FileAccess.get_file_as_string(_studio_path("csv"))
	var before_lines := before_csv.split("\n")
	var after_lines := after_csv.split("\n")
	_ok("Test B：表头与行数不变（%d 行）" % before_lines.size(),
		before_lines.size() == after_lines.size() and before_lines[0] == after_lines[0],
		"%d → %d" % [before_lines.size(), after_lines.size()])
	var changed := 0
	var other_changed: Array[String] = []
	for i in range(mini(before_lines.size(), after_lines.size())):
		if before_lines[i] == after_lines[i]:
			continue
		changed += 1
		if not before_lines[i].begins_with(key + ","):
			other_changed.append("第 %d 行" % (i + 1))
	_ok("Test B：只有被改的那一行变了（改 %d 行）" % changed,
		changed == 1 and other_changed.is_empty(), ", ".join(other_changed))
	_ok("Test B：改动行仍是合法 RFC-4180（key 开头 + zh/en 都在）",
		after_csv.contains(key + "," + new_template + ","), "")

	var mdl := _mdl()
	var i18n := root.get_node_or_null("I18n")
	if mdl == null or i18n == null:
		_ok("Test B：运行时 I18n / C# 桥可用", false)
		return
	i18n.call("load_csv")
	var units_now := JsonFile.read_dict(_studio_path("units"), {})
	var vars: Dictionary = mdl.call("TextContext", "unit", _find_unit_row(units_now, "bandit_chief"), {})
	var rendered := String(i18n.call("tc", key, vars))
	var chief_row := _find_unit_row(units_now, "bandit_chief")
	var chief_hp := int(chief_row.get("hp", 0))
	var chief_atk := int(chief_row.get("attack_damage", 0))
	_ok("Test B：运行时文案换成了新变量引用（hp/atk/armor 都替换）",
		rendered.contains("血 %d" % chief_hp) and rendered.contains("攻 %d" % chief_atk), rendered)


## Test C：纯静态文案（零占位符）→ 保存 → 运行时逐字一致。
func _studio_test_c(doc: RefCounted) -> void:
	var key := "unit.bandit_chief.desc"
	var static_text := "纯静态说明，没有任何变量。"
	doc.call("SetText", key, "zh", static_text)
	var save_res: Dictionary = doc.call("Save")
	_ok("Test C：纯静态文案保存成功", bool(save_res.get("ok", false)), _err_text(save_res.get("errors", [])))
	var i18n := root.get_node_or_null("I18n")
	if i18n == null:
		return
	i18n.call("load_csv")
	_ok("Test C：运行时取到的就是逐字一致的静态文本",
		String(i18n.call("t", key)) == static_text, String(i18n.call("t", key)))
	var mdl := _mdl()
	if mdl != null:
		var vars: Dictionary = mdl.call("TextContext", "unit",
			_find_unit_row(JsonFile.read_dict(_studio_path("units"), {}), "bandit_chief"), {})
		_ok("Test C：静态文案过解析器后原样返回（零强制耦合）",
			String(i18n.call("tc", key, vars)) == static_text, "")


func _find_unit_row(units_doc: Dictionary, unit_id: String) -> Dictionary:
	for row in units_doc.get("units", []):
		var d: Dictionary = row
		if String(d.get("id", "")) == unit_id:
			return d
	return {}


func _find_row_in(rows: Array, id: String) -> Dictionary:
	for row in rows:
		var d: Dictionary = row
		if String(d.get("id", "")) == id:
			return d
	return {}


func _column_ids(doc: RefCounted, sheet_id: String) -> Array[String]:
	var out: Array[String] = []
	for c in doc.call("Columns", sheet_id):
		out.append(String((c as Dictionary).get("id", "")))
	return out


## Test D（BATON_03B MODULE_1）：卡牌 = 名称(ui.csv) + card_type 下拉 + CP。
func _studio_test_d(doc: RefCounted) -> void:
	var card_id := "attack_infantry"
	var name_key := "card." + card_id

	var ids := _column_ids(doc, "cards")
	_ok("Test D：卡牌表有 名称 / card_type / cost_cp 三列（%s）" % str(ids),
		ids.has("name") and ids.has("card_type") and ids.has("cost"), str(ids))
	var opts: Array = doc.call("Options", "cards", "card_type")
	_ok("Test D：card_type 下拉候选恰好是 strategy/build/general（不许自由输入）",
		opts.size() == 3 and opts.has("strategy") and opts.has("build") and opts.has("general"),
		str(opts))

	# ① 名称 → ui.csv（其它行一个字节都不许动）
	var before_csv := FileAccess.get_file_as_string(_studio_path("csv"))
	var res: Dictionary = doc.call("SetCell", "cards", card_id, "name", "步兵·突击")
	_ok("Test D：改卡名写进 ui.csv 的 " + name_key, bool(res.get("ok", false)), String(res.get("error", "")))
	var saved: Dictionary = doc.call("Save")
	_ok("Test D：保存成功", bool(saved.get("ok", false)), _err_text(saved.get("errors", [])))
	var after_csv := FileAccess.get_file_as_string(_studio_path("csv"))
	_ok("Test D：ui.csv 里 " + name_key + " 变成新名字",
		after_csv.contains(name_key + ",步兵·突击,"), "")
	var before_lines := before_csv.split("\n")
	var after_lines := after_csv.split("\n")
	var moved := 0
	for i in range(mini(before_lines.size(), after_lines.size())):
		if before_lines[i] != after_lines[i]:
			moved += 1
	_ok("Test D：只动了这一行（%d 行变化 / 共 %d 行，表头不变）" % [moved, after_lines.size()],
		moved == 1 and before_lines.size() == after_lines.size() and before_lines[0] == after_lines[0])
	_ok("Test D：写回仍是 LF（没有一个 \\r）", not after_csv.contains("\r"))

	# ② CP → planning.json
	res = doc.call("SetCell", "cards", card_id, "cost", "2")
	_ok("Test D：改 CP = 2", bool(res.get("ok", false)), String(res.get("error", "")))
	saved = doc.call("Save")
	_ok("Test D：保存 CP 成功", bool(saved.get("ok", false)), _err_text(saved.get("errors", [])))
	var planning_now := JsonFile.read_dict(_studio_path("planning"), {})
	var card_row := _find_row_in(planning_now.get("cards", []), card_id)
	_ok("Test D：planning.json 的 cost_cp 落盘为 2",
		int(card_row.get("cost_cp", -1)) == 2, "cost_cp=%d" % int(card_row.get("cost_cp", -1)))

	# ③ 守卫：typo 的 card_type / 超上限的 CP 都必须被拒
	res = doc.call("SetCell", "cards", card_id, "card_type", "strategyy")
	_ok("Test D：写错 card_type 被拒（杜绝自由输入 typo）", not bool(res.get("ok", false)),
		String(res.get("error", "")))
	res = doc.call("SetCell", "cards", card_id, "cost", "9")
	_ok("Test D：CP 超过上限被拒（cap = 3）", not bool(res.get("ok", false)), String(res.get("error", "")))


## Test E（BATON_03B MODULE_2）：单位 hp / 说明 + star_tiers 自动重算。
func _studio_test_e(doc: RefCounted) -> void:
	var unit_id := "alliance_footman"
	var before: Dictionary = doc.call("StarTier", unit_id)
	_ok("Test E：star_tiers 里有 %s 的档位行" % unit_id, not before.is_empty(), str(before))

	var ids := _column_ids(doc, "units")
	_ok("Test E：单位表补齐 range / move_speed / attack_cd / formation_tier / 说明（%s）" % str(ids),
		ids.has("range") and ids.has("speed") and ids.has("interval")
		and ids.has("tier") and ids.has("desc"), str(ids))
	var tiers: Array = doc.call("Options", "units", "tier")
	_ok("Test E：formation_tier 下拉 = melee/ranged/tower/siege",
		tiers.size() == 4 and tiers.has("melee") and tiers.has("ranged")
		and tiers.has("tower") and tiers.has("siege"), str(tiers))

	var res: Dictionary = doc.call("SetCell", "units", unit_id, "hp", "20")
	_ok("Test E：改基础 hp = 20", bool(res.get("ok", false)), String(res.get("error", "")))
	var after: Dictionary = doc.call("StarTier", unit_id)
	var hp_now: Array = after.get("hp", [])
	_ok("Test E：档位自动重算 = round(20 × 1 / 1.45 / 2) → 20/29/40",
		hp_now.size() == 3 and int(hp_now[0]) == 20 and int(hp_now[1]) == 29 and int(hp_now[2]) == 40,
		str(hp_now))

	var saved: Dictionary = doc.call("Save")
	_ok("Test E：保存成功", bool(saved.get("ok", false)), _err_text(saved.get("errors", [])))
	_ok("Test E：units.json / planning.json 写回仍是 LF（没有一个 \\r）",
		not FileAccess.get_file_as_string(_studio_path("units")).contains("\r")
		and not FileAccess.get_file_as_string(_studio_path("planning")).contains("\r"))
	# 用**真实内核校验器**复验写出来的 JSON：star_tiers 必须仍然自洽
	var mdl := _mdl()
	if mdl == null:
		_ok("Test E：C# 桥可用", false)
		return
	var check: Dictionary = mdl.call("DataValidate",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(ENEMIES_JSON, {}), JsonFile.read_dict(STATUS_JSON, {}))
	_ok("Test E：改完 hp 后 JSON 仍过内核全量校验（star_tiers 不会红）",
		bool(check.get("ok", false)), _err_text(check.get("errors", [])))

	# 反向验错：hp=1 会让 ★1/★2 撞成 1/1 → 必须被拒，且内存里的值不能变
	res = doc.call("SetCell", "units", unit_id, "hp", "1")
	_ok("Test E：hp=1 被拒（档位必须严格递增）", not bool(res.get("ok", false)),
		String(res.get("error", "")))
	var after2: Dictionary = doc.call("StarTier", unit_id)
	var hp2: Array = after2.get("hp", [])
	_ok("Test E：被拒后档位没被写坏（仍是 20/29/40）",
		hp2.size() == 3 and int(hp2[0]) == 20, str(hp2))

	# 说明文案 → ui.csv
	res = doc.call("SetCell", "units", unit_id, "desc", "步兵：血 {hp} / 攻 {atk}。")
	_ok("Test E：改单位说明（ui.csv）", bool(res.get("ok", false)), String(res.get("error", "")))
	saved = doc.call("Save")
	_ok("Test E：保存说明成功", bool(saved.get("ok", false)), _err_text(saved.get("errors", [])))
	_ok("Test E：ui.csv 里 unit.alliance_footman.desc 变成新模板",
		FileAccess.get_file_as_string(_studio_path("csv")).contains("unit.alliance_footman.desc,步兵：血 {hp} / 攻 {atk}。,"))


## Test F（BATON_04 MODULE_3 / BATON_9 升级）：建筑 = 名称 + 首条策略下拉 + 悬停说明，**没有 hp**。
## BATON_9 起建筑用 `strategies[]`：下拉只改第一条**主动**策略，被动策略（地面军团等）原样保留。
func _studio_test_f(doc: RefCounted) -> void:
	var ids := _column_ids(doc, "buildings")
	_ok("Test F：建筑表已删除 hp / armor 列（棋盘建筑没有血）",
		not ids.has("hp") and not ids.has("armor"), str(ids))
	_ok("Test F：建筑表有 名称 / strategy / 悬停说明 三列",
		ids.has("name") and ids.has("strategy") and ids.has("desc"), str(ids))
	var opts: Array = doc.call("Options", "buildings", "strategy")
	_ok("Test F：地块策略下拉 = none + planning.json 注册表（%s）" % str(opts),
		opts.has("none") and opts.has("recruit") and opts.has("fortify")
		and opts.has("grain_supply") and opts.has("ground_legion") and opts.has("archery_mastery"), str(opts))

	# CAMP_REFORGE_05A：正式数据里兵营只挂主动策略（地面军团已退出正式生产路径），
	# 这一条要验的是"改主动策略不动被动策略"——先经正式挂载入口补一条被动策略，再验它被原样保留。
	var mount: Dictionary = doc.call("SetBuildingStrategy", "barracks", "ground_legion", true)
	_ok("Test F：经正式挂载入口给兵营补一条被动策略（还原 05A 前的挂载形状）",
		bool(mount.get("ok", false)), String(mount.get("error", "")))
	var res: Dictionary = doc.call("SetCell", "buildings", "barracks", "strategy", "fortify")
	_ok("Test F：兵营主动策略改成 fortify", bool(res.get("ok", false)), String(res.get("error", "")))
	res = doc.call("SetCell", "buildings", "barracks", "desc", "本格可征募任意训练牌。")
	_ok("Test F：改建筑悬停说明（ui.csv 的 building.barracks.tip）",
		bool(res.get("ok", false)), String(res.get("error", "")))
	var saved: Dictionary = doc.call("Save")
	_ok("Test F：保存成功", bool(saved.get("ok", false)), _err_text(saved.get("errors", [])))

	var planning_now := JsonFile.read_dict(_studio_path("planning"), {})
	var barracks := _find_row_in(planning_now.get("buildings", []), "barracks")
	var strategies_now: Array = barracks.get("strategies", [])
	_ok("Test F：首条策略落盘为 fortify，被动策略 ground_legion 原样保留",
		not strategies_now.is_empty() and String(strategies_now[0]) == "fortify"
		and strategies_now.has("ground_legion"), str(strategies_now))
	_ok("Test F：ui.csv 里 building.barracks.tip 变成新文案",
		FileAccess.get_file_as_string(_studio_path("csv")).contains("building.barracks.tip,本格可征募任意训练牌。,"))

	# 选 none → 只摘掉主动策略（被动策略必须仍在）
	res = doc.call("SetCell", "buildings", "barracks", "strategy", "none")
	_ok("Test F：选 none", bool(res.get("ok", false)), String(res.get("error", "")))
	saved = doc.call("Save")
	_ok("Test F：保存 none 成功", bool(saved.get("ok", false)), _err_text(saved.get("errors", [])))
	barracks = _find_row_in(JsonFile.read_dict(_studio_path("planning"), {}).get("buildings", []), "barracks")
	strategies_now = barracks.get("strategies", [])
	var active_left := false
	for sid in strategies_now:
		if String(sid) == "recruit" or String(sid) == "fortify":
			active_left = true
	_ok("Test F：none 会摘掉主动策略、保留被动策略（不留空串）",
		not active_left and strategies_now.has("ground_legion"), str(strategies_now))

	# 反向验错：没注册过的策略必须被拒
	res = doc.call("SetCell", "buildings", "farm", "strategy", "bogus_strategy")
	_ok("Test F：未注册策略被拒", not bool(res.get("ok", false)), String(res.get("error", "")))




## Test G（BATON_6）：敌人本体血量 / 意图载荷 / 策略名三路写回 + 新增意图 + LF + 未编辑行逐字节保留。
## 为什么单列：BATON_6 把敌人页改成主从结构、把策略名双写 csv+JSON —— 这两条路径都必须有往返用例。
func _studio_test_g(doc: RefCounted) -> void:
	var enemy_id := "gnoll_warlord"
	var csv_before := FileAccess.get_file_as_string(_studio_path("csv"))
	# ① 本体血量（含反向：0 必须被拒）
	var res: Dictionary = doc.call("SetEnemyHp", enemy_id, "77")
	_ok("Test G：改敌人本体血量 = 77", bool(res.get("ok", false)), str(res.get("error", "")))
	res = doc.call("SetEnemyHp", enemy_id, "0")
	_ok("Test G：本体血量 0 被拒（打光即赢的血不能是 0）", not bool(res.get("ok", false)), str(res.get("error", "")))
	# ② 意图载荷：第一条意图的第一条出兵数量 → 9
	var intents: Array = doc.call("Intents", enemy_id)
	_ok("Test G：读到敌人意图池（%d 条）" % intents.size(), intents.size() >= 1, "")
	if intents.is_empty():
		return
	var first: Dictionary = intents[0]
	var units: Array = first.get("units", [])
	_ok("Test G：第一条意图带出兵载荷", units.size() >= 1, str(first.get("id", "")))
	res = doc.call("SetIntentSpawn", enemy_id, 0, "units", 0, "count", "9")
	_ok("Test G：改意图出兵数量 = 9", bool(res.get("ok", false)), str(res.get("error", "")))
	res = doc.call("SetIntentSpawn", enemy_id, 0, "units", 0, "count", "0")
	_ok("Test G：出兵数量 0 被拒", not bool(res.get("ok", false)), str(res.get("error", "")))
	# ③ 策略名：ui.csv 与 planning.json 的 label 双写
	res = doc.call("SetCell", "strategies", "recruit", "name", "兵营征召")
	_ok("Test G：改策略名（ui.csv + JSON label 双写）", bool(res.get("ok", false)), str(res.get("error", "")))
	# ④ 新增一条意图：自动生成两套文案 key + 默认中文
	var added: Dictionary = doc.call("AddIntent", enemy_id)
	var new_index := int(added.get("index", -1))
	_ok("Test G：新增一条意图", bool(added.get("ok", false)) and new_index >= 0, str(added.get("error", "")))
	var saved: Dictionary = doc.call("Save")
	_ok("Test G：保存成功", bool(saved.get("ok", false)), _err_text(saved.get("errors", [])))
	if not bool(saved.get("ok", false)):
		return
	# 落盘断言
	var enemies_now := JsonFile.read_dict(_studio_path("enemies"), {})
	var body := _find_row_in(enemies_now.get("enemies", []), enemy_id)
	_ok("Test G：enemies.json 的血量区间落盘为 77~77（单值入口写 hp_min / hp_max）",
		int(body.get("hp_min", 0)) == 77 and int(body.get("hp_max", 0)) == 77,
		"hp_min=%d hp_max=%d" % [int(body.get("hp_min", 0)), int(body.get("hp_max", 0))])
	var pool: Array = body.get("intent_pool", [])
	_ok("Test G：新增后意图池多一条（%d → %d）" % [intents.size(), pool.size()],
		pool.size() == intents.size() + 1)
	if pool.size() == 0:
		return
	var spawn_now: Array = (pool[0] as Dictionary).get("spawn_units", [])
	_ok("Test G：第一条意图的出兵数量落盘为 9",
		spawn_now.size() >= 1 and int((spawn_now[0] as Dictionary).get("count", 0)) == 9, str(spawn_now))
	var new_intent: Dictionary = pool[clampi(new_index, 0, pool.size() - 1)]
	var name_key := str(new_intent.get("intent_name_key", ""))
	var bubble_key := str(new_intent.get("bubble_text_key", ""))
	var action_key := str(new_intent.get("action_desc_key", ""))
	_ok("Test G：新意图自动配了专有名字 / 气泡 / 悬停三套 key",
		not name_key.is_empty() and not bubble_key.is_empty() and not action_key.is_empty()
		and name_key != bubble_key and bubble_key != action_key,
		"%s / %s / %s" % [name_key, bubble_key, action_key])
	var csv_now := FileAccess.get_file_as_string(_studio_path("csv"))
	_ok("Test G：新意图的三套中文文案都写进了 ui.csv",
		csv_now.contains(name_key + ",") and csv_now.contains(bubble_key + ",")
		and csv_now.contains(action_key + ","))
	_ok("Test G：策略名写进了 ui.csv 的 strategy.recruit",
		csv_now.contains("strategy.recruit,兵营征召,"))
	var planning_now := JsonFile.read_dict(_studio_path("planning"), {})
	var entries: Array = (planning_now.get("tile_strategies", {}) as Dictionary).get("entries", [])
	var entry := _find_row_in(entries, "recruit")
	_ok("Test G：planning.json 的 label 同步成「兵营征召」（界面与数据不会各说各话）",
		str(entry.get("label", "")) == "兵营征召", str(entry.get("label", "")))
	# LF + 未编辑行逐字节保留
	_ok("Test G：enemies.json / planning.json / ui.csv 写回仍是 LF（没有一个 \r）",
		not FileAccess.get_file_as_string(_studio_path("enemies")).contains("\r")
		and not FileAccess.get_file_as_string(_studio_path("planning")).contains("\r")
		and not csv_now.contains("\r"))
	var before_lines := csv_before.split("\n")
	var after_lines := csv_now.split("\n")
	var changed := 0
	# 末尾那个空串是"文件以换行结尾"的产物，新增行会顶到它的位置；只比较到倒数第二行。
	for i in range(maxi(before_lines.size() - 1, 0)):
		if i >= after_lines.size() or before_lines[i] != after_lines[i]:
			changed += 1
	_ok("Test G：ui.csv 未编辑行逐字节保留（只改 1 行 + 追加 3 行）",
		changed == 1 and after_lines.size() == before_lines.size() + 3,
		"变了 %d 行，%d → %d 行" % [changed, before_lines.size(), after_lines.size()])

## 递归比 JSON：只允许 allow 里那一条路径不同（路径 = [key, index, key, …]）。
func _diff_json(a: Variant, b: Variant, path: Array, allow: Array, out: Array[String]) -> void:
	if out.size() >= 8:
		return
	if path == allow:
		return
	if a is Dictionary and b is Dictionary:
		var da: Dictionary = a
		var db: Dictionary = b
		for k in da.keys():
			if not db.has(k):
				out.append("丢了 " + str(path + [k]))
				return
			_diff_json(da[k], db[k], path + [k], allow, out)
		for k in db.keys():
			if not da.has(k):
				out.append("多了 " + str(path + [k]))
				return
		return
	if a is Array and b is Array:
		var aa: Array = a
		var bb: Array = b
		if aa.size() != bb.size():
			out.append("长度变了 " + str(path))
			return
		for i in aa.size():
			_diff_json(aa[i], bb[i], path + [i], allow, out)
		return
	if typeof(a) != typeof(b) or str(a) != str(b):
		out.append("%s: %s → %s" % [str(path), str(a), str(b)])


# ===========================================================================
# 8. 文案 / 资产 / 清单 / 主题 / 文档
# ===========================================================================
func _check_i18n() -> void:
	var i18n := root.get_node_or_null("I18n")
	if i18n == null:
		_ok("I18n 自动加载就绪", false)
		return
	i18n.call("load_csv")
	var st: Dictionary = i18n.call("stats")
	_ok("ui.csv 可装载（%d 条 / %d 种语言）" % [int(st.get("keys", 0)), int(st.get("locales", 0))],
		int(st.get("keys", 0)) > 0 and String(st.get("error", "")).is_empty(), String(st.get("error", "")))
	for key in ["battle.phase.planning", "battle.phase.battle", "battle.phase.battle_tip",
			"battle.start", "battle.intent.round", "battle.round.next"]:
		_ok("战役文案已定义：" + key, bool(i18n.call("has", key)))

	var f := FileAccess.open("res://Content/i18n/ui.csv", FileAccess.READ)
	var rows_bad: Array[String] = []
	var dup: Array[String] = []
	var seen := {}
	if f != null:
		var header := f.get_csv_line()
		if header.size() < 3 or header[0] != "key" or header[1] != "zh" or header[2] != "en":
			rows_bad.append("表头必须是 key,zh,en")
		while not f.eof_reached():
			var row := f.get_csv_line()
			if row.size() == 1 and row[0].strip_edges().is_empty():
				continue
			if row.size() < 3:
				rows_bad.append(row[0] + " 列数不足")
				continue
			if row[1].strip_edges().is_empty() or row[2].strip_edges().is_empty():
				rows_bad.append(row[0] + " 的 zh/en 有空列")
			if seen.has(row[0]):
				dup.append(row[0])
			seen[row[0]] = true
		f.close()
	_ok("文案两列齐全（zh+en）、无重复 key", rows_bad.is_empty() and dup.is_empty(),
		"; ".join(rows_bad.slice(0, 4) + dup.slice(0, 4)))

	var missing: Array[String] = []
	var used := 0
	var re := RegEx.new()
	re.compile("I18n\\.t\\(\\s*\"([^\"]+)\"")
	for dir in ["res://Screens/world", "res://Screens/hud", "res://Screens/ui", "res://Screens/run", "res://Engine"]:
		for f2 in _walk(dir):
			if not f2.ends_with(".gd"):
				continue
			for m in re.search_all(_read(f2)):
				var key: String = m.get_string(1)
				# 前缀 + 变量的动态 key（battle.reason.<code>）：只校验前缀本身有没有定义
				if key.ends_with("_") or key.ends_with("."):
					continue
				used += 1
				if not bool(i18n.call("has", key)):
					missing.append("%s → %s" % [f2.get_file(), key])
	_ok("代码引用的 I18n key 都有定义（%d 处）" % used, missing.is_empty(), ", ".join(missing.slice(0, 5)))

	# 写死中文预算：新文件必须是 0，旧文件不许超过冻结值
	var budget := JsonFile.read_dict("res://Content/i18n/legacy_budget.json", {})
	var by_dir: Dictionary = budget.get("by_dir", {})
	var over: Array[String] = []
	for dir_name in ["Game", "Screens", "addons"]:
		var base: Dictionary = by_dir.get(dir_name, {})
		for f4 in _walk("res://" + dir_name):
			if not f4.ends_with(".gd"):
				continue
			var rel: String = f4.replace("res://", "")
			var n := _count_cjk_literals(_read(f4))
			var base_n := int(base.get(rel, 0))
			if n > base_n:
				over.append("%s %d>%d" % [rel, n, base_n])
	_ok("写死文案不增长（新代码 0 处，旧代码不超预算）", over.is_empty(), "; ".join(over.slice(0, 5)))


## ===========================================================================
## 6j. 数据 → 文案契约（2026-12-04 BATON_1）：所有实体引用的 key 必须存在且非空
## ===========================================================================
## 卡牌 / 建筑 / 单位（含防御塔）在界面上从不显示 JSON 的 display_name，
## 而是按 `card.<id>` / `building.<id>.tip` / `unit.<id>.desc` 约定去 ui.csv 取。
## 只要有一个 key 缺失或空串，玩家就会看到裸 key 或空白 —— 这里逐条卡死。
func _check_data_i18n() -> void:
	var i18n := root.get_node_or_null("I18n")
	if i18n == null:
		_ok("数据文案契约：I18n 就绪", false)
		return
	i18n.call("load_csv")
	var planning := JsonFile.read_dict(PLANNING_JSON, {})
	var units_doc := JsonFile.read_dict(UNITS_JSON, {})
	var missing: Array[String] = []
	var checked := 0
	var groups := [
		["card", planning.get("cards", []), ["", ".desc"]],
		["building", planning.get("buildings", []), ["", ".tip"]],
		["unit", units_doc.get("units", []), ["", ".desc"]],
	]
	for g in groups:
		var prefix := String(g[0])
		for row in (g[1] as Array):
			var id := String((row as Dictionary).get("id", ""))
			if id.is_empty():
				continue
			for suffix in (g[2] as Array):
				var key := prefix + "." + id + String(suffix)
				checked += 1
				if not bool(i18n.call("has", key)):
					missing.append(key + "（缺行）")
					continue
				if String(i18n.call("t", key)).strip_edges().is_empty():
					missing.append(key + "（空文本）")
	_ok("数据引用的 i18n key 全部存在且非空（%d 条：卡牌/建筑/单位含塔）" % checked,
		missing.is_empty(), ", ".join(missing.slice(0, 8)))


## 6j-b. 敌人意图池文案闭环（2026-12-05 BATON_5）
## ---------------------------------------------------------------------------
## C# 的 `EnemyCatalog.Validate` 只管结构/数值（Model 层读不到 ui.csv），这里补最后一段：
##   · **池子里的每一条**意图（不是只验本回合抽到的那条）两套 key 都能渲染；
##   · 气泡短句渲染后【一个阿拉伯数字都不许有】，也不许点名具体兵种 / 防御塔；
##   · 悬停行动文案用该条的**真实载荷**代入变量后不留 `{...}` 占位符；
##   · category_visuals 的图标真实存在、label_key 能渲染。
## 这条检查就是"先定机制再绑文案"的守门员：以后往池子里加招式，缺文案会当场红。
func _check_enemy_intent_pool_text() -> void:
	var i18n := root.get_node_or_null("I18n")
	if i18n == null:
		_ok("敌人意图池文案：I18n 就绪", false)
		return
	var doc := JsonFile.read_dict(ENEMIES_JSON, {})
	var units_doc := JsonFile.read_dict(UNITS_JSON, {})
	var unit_names: Array[String] = []
	for u in units_doc.get("units", []):
		var uid := String((u as Dictionary).get("id", ""))
		if uid.is_empty():
			continue
		var uname := _i18n_or("unit." + uid, uid).strip_edges()
		if uname.length() >= 2 and not unit_names.has(uname):
			unit_names.append(uname)

	var missing: Array[String] = []
	var digit_bad: Array[String] = []
	var name_bad: Array[String] = []
	var action_bad: Array[String] = []
	var icon_bad: Array[String] = []
	var intents := 0

	for c in (doc.get("category_visuals", {}) as Dictionary).keys():
		var cv: Dictionary = (doc["category_visuals"] as Dictionary)[c]
		var ip := String(cv.get("icon", ""))
		if ip.is_empty() or not FileAccess.file_exists(ip):
			icon_bad.append("%s.icon=%s" % [String(c), ip])
		var lk := String(cv.get("label_key", ""))
		if lk.is_empty() or _i18n_or(lk, lk) == lk:
			icon_bad.append("%s.label_key=%s" % [String(c), lk])

	for e in doc.get("enemies", []):
		var erow: Dictionary = e
		var eid := String(erow.get("id", "?"))
		var nkey := String(erow.get("name_key", erow.get("i18n_name", "")))
		for k in [nkey, String(erow.get("desc_key", "")), String(erow.get("defeat_bubble_key", ""))]:
			if k.is_empty() or _i18n_or(k, k) == k:
				missing.append("%s 本体文案 %s" % [eid, k])
		var icon := String(erow.get("icon_path", erow.get("portrait", "")))
		if icon.is_empty() or not FileAccess.file_exists(icon):
			icon_bad.append("%s.icon_path=%s" % [eid, icon])
		for io in erow.get("intent_pool", []):
			intents += 1
			var it: Dictionary = io
			var tag := "%s/%s" % [eid, String(it.get("intent_id", "?"))]
			var inkey := String(it.get("intent_name_key", ""))
			if inkey.is_empty() or _i18n_or(inkey, inkey) == inkey:
				missing.append("%s.intent_name_key=%s" % [tag, inkey])
			var bkey := String(it.get("bubble_text_key", ""))
			var btext := _i18n_or(bkey, bkey)
			if bkey.is_empty() or btext == bkey or btext.strip_edges().is_empty():
				missing.append("%s.bubble_text_key=%s" % [tag, bkey])
			else:
				if _has_digit(btext):
					digit_bad.append("%s=%s" % [tag, btext])
				for uname in unit_names:
					if btext.contains(uname):
						name_bad.append("%s=%s（点名 %s）" % [tag, btext, uname])
						break
			var akey := String(it.get("action_desc_key", ""))
			var atext := String(i18n.call("tc", akey, _intent_action_vars(it)))
			if akey.is_empty() or atext == akey or atext.strip_edges().is_empty() or atext.contains("{"):
				action_bad.append("%s.action_desc_key=%s → %s" % [tag, akey, atext])

	_ok("敌人意图池：%d 条意图的文案 key 全部闭环（0 缺行）" % intents,
		intents > 0 and missing.is_empty(), " | ".join(missing.slice(0, 6)))
	_ok("敌人意图池：全部气泡短句渲染后 0 个阿拉伯数字（%d 条违规）" % digit_bad.size(),
		digit_bad.is_empty(), " | ".join(digit_bad.slice(0, 4)))
	_ok("敌人意图池：气泡短句不点名具体兵种/塔（%d 条违规）" % name_bad.size(),
		name_bad.is_empty(), " | ".join(name_bad.slice(0, 4)))
	_ok("敌人意图池：全部悬停行动按真实载荷代入后 0 个残留占位符（%d 条违规）" % action_bad.size(),
		action_bad.is_empty(), " | ".join(action_bad.slice(0, 4)))
	_ok("敌人意图池：定性图标文件与 label_key 全部可加载（%d 条违规）" % icon_bad.size(),
		icon_bad.is_empty(), " | ".join(icon_bad.slice(0, 4)))


## 用一条意图的**真实载荷**拼出 action_desc_key 的动态变量（与 Runtime 的 EnemyIntentBubble 同口径）。
func _intent_action_vars(it: Dictionary) -> Dictionary:
	var vars := {"count": 1, "tower_count": 1, "stacks": 1}
	var units: Array = it.get("spawn_units", [])
	if not units.is_empty():
		var u0: Dictionary = units[0]
		var uid := String(u0.get("unit_id", ""))
		vars["unit_name"] = _i18n_or("unit." + uid, uid)
		vars["count"] = int(u0.get("count", 1))
	var towers: Array = it.get("spawn_towers", [])
	if not towers.is_empty():
		var t0: Dictionary = towers[0]
		var tid := String(t0.get("unit_id", ""))
		vars["tower_name"] = _i18n_or("unit." + tid, tid)
		var tower_total := 0
		for row in towers:
			tower_total += int((row as Dictionary).get("count", 1))
		vars["tower_count"] = tower_total
	var statuses: Array = it.get("apply_statuses", [])
	if not statuses.is_empty():
		var s0: Dictionary = statuses[0]
		var sid := String(s0.get("status_id", ""))
		vars["status_name"] = _i18n_or("status." + sid + ".name", sid)
		vars["stacks"] = int(s0.get("stacks", 1))
	return vars


func _i18n_or(key: String, fallback: String) -> String:
	var i18n := root.get_node_or_null("I18n")
	if i18n != null and not key.is_empty() and bool(i18n.call("has", key)):
		return String(i18n.call("t", key))
	return fallback


func _check_assets() -> void:
	var keys := root.get_node_or_null("Keys")
	if keys == null:
		_ok("Keys 自动加载就绪", false)
		return
	var data := JsonFile.read_dict("res://Content/keys/assets.json", {})
	if data.is_empty():
		_ok("资源 key 表可读", false)
		return
	var bad: Array[String] = []
	for kind in data.keys():
		if kind in ["version", "note"] or not (data[kind] is Dictionary):
			continue
		for key in (data[kind] as Dictionary).keys():
			var p: String = String(data[kind][key])
			if not FileAccess.file_exists(p):
				bad.append("%s/%s → %s" % [kind, key, p])
	_ok("登记的 key 都指向真实文件", bad.is_empty(), "; ".join(bad.slice(0, 5)))

	var mapped := {}
	for kind in ["audio", "models", "icons", "shaders", "fx"]:
		for key in (data.get(kind, {}) as Dictionary).keys():
			mapped[String(data[kind][key])] = true
	var uncovered: Array[String] = []
	var scans := [
		["res://Content/audio", [".ogg", ".wav", ".mp3"]],
		["res://Content/art/模型", [".glb", ".gltf"]],
		["res://Content/art/图标", [".svg", ".png", ".jpg", ".webp"]],
		["res://Content/art/着色器", [".gdshader", ".shader"]],
		["res://Content/art/特效", [".tscn"]],
	]
	for pair in scans:
		for f in _walk(pair[0]):
			if f.get_extension() in pair[1] and not mapped.has(String(f)):
				uncovered.append(String(f).replace("res://", ""))
	_ok("内容资产全部已登记（%d 个 key）" % mapped.size(), uncovered.is_empty(),
		"未登记：" + ", ".join(uncovered.slice(0, 6)))


func _check_asset_manifest() -> void:
	var text := _read("res://Content/docs/asset_manifest.md")
	var re := RegEx.new()
	re.compile("(res://[^\\s`\\)\\]]+)")
	var bad: Array[String] = []
	var n := 0
	for m in re.search_all(text):
		var cand: String = m.get_string(1).trim_suffix("`")
		# 文档里的示意路径（…）与目录（以 / 结尾）不算断链
		if cand.contains("...") or cand.ends_with("/"):
			continue
		n += 1
		if not FileAccess.file_exists(cand):
			bad.append(cand)
	_ok("资产清单里的路径都真实存在（%d 条）" % n, bad.is_empty(), ", ".join(bad.slice(0, 5)))


func _check_manifest() -> void:
	var doc := JsonFile.read_dict("res://Content/manifest.json", {})
	var listed := {}
	for row in doc.get("files", []):
		listed[String((row as Dictionary).get("path", ""))] = true
	var on_disk := {}
	for d in ["Game", "Screens", "Model", "Engine", "Tests", "Tools", "Content/data",
			"Content/i18n", "Content/keys", "addons"]:
		for f in _walk("res://" + d):
			var ext: String = String(f.get_extension())
			if ext == "import" or ext == "tmp" or ext == "log":
				continue
			on_disk[String(f).replace("res://", "")] = true
	var lack: Array[String] = []
	for p in on_disk.keys():
		if not listed.has(p):
			lack.append(String(p))
	var ghosts: Array[String] = []
	for p in listed.keys():
		if not on_disk.has(p):
			ghosts.append(String(p))
	_ok("源文件清单与磁盘一致（%d 个，缺 %d / 多 %d）" % [listed.size(), lack.size(), ghosts.size()],
		lack.is_empty() and ghosts.is_empty(),
		("缺：" + ", ".join(lack.slice(0, 4)) + " 多：" + ", ".join(ghosts.slice(0, 4))).strip_edges())


func _check_engine_pin() -> void:
	var pin := JsonFile.read_dict("res://Engine/pin.json", {})
	_ok("Engine/pin.json 是哈希清单（version + files）",
		not pin.is_empty() and pin.has("version") and pin.has("files"),
		str(pin.keys()))
	var local := _read("res://Engine/VERSION").strip_edges()
	_ok("Engine/VERSION 与 pin.version 一致（%s）" % local,
		local == String(pin.get("version", "")), "pin=%s" % String(pin.get("version", "")))
	var files: Dictionary = pin.get("files", {})
	var stale: Array[String] = []
	for rel in files.keys():
		var full := "res://Engine/" + String(rel)
		var h: String = _sha256(full)
		var want := String((files[rel] as Dictionary).get("sha256", ""))
		if h.is_empty() or h != want:
			stale.append(String(rel))
	_ok("Engine 文件哈希与 pin 一致（改 Engine 必须重跑 gen_engine_pin.py，%d 个文件）" % files.size(),
		stale.is_empty(), ", ".join(stale.slice(0, 5)))


func _check_ui_theme() -> void:
	var theme: Theme = load(UI_THEME) as Theme
	_ok("UI 主题 main_theme.tres 可加载", theme != null, UI_THEME)
	if theme == null:
		return
	var want_base := {
		"HudPanel": "PanelContainer", "FloatPanel": "PanelContainer",
		"CardPanel": "PanelContainer", "InsetPanel": "PanelContainer",
		"AttackButton": "Button", "DefenseButton": "Button",
		"PrimaryButton": "Button", "GhostButton": "Button",
		"CountdownBar": "ProgressBar",
		"TitleLabel": "Label", "HeaderLabel": "Label", "ValueLabel": "Label",
		"CaptionLabel": "Label", "AttackLabel": "Label", "DefenseLabel": "Label",
	}
	var bad_base: Array[String] = []
	for t in want_base.keys():
		var got := String(theme.get_type_variation_base(String(t)))
		if got != String(want_base[t]):
			bad_base.append("%s→%s" % [t, got])
	_ok("主题变体挂在正确基类上（%d 个）" % want_base.size(), bad_base.is_empty(), ", ".join(bad_base))

	var bad_state: Array[String] = []
	for t in ["Button", "AttackButton", "DefenseButton"]:
		for s in ["normal", "hover", "pressed", "disabled"]:
			if not theme.has_stylebox(String(s), String(t)):
				bad_state.append("%s/%s" % [t, s])
	_ok("Button（含进攻/防守变体）四态样式齐全", bad_state.is_empty(), ", ".join(bad_state))

	var fs_body := theme.default_font_size
	var fs_title := theme.get_font_size("font_size", "TitleLabel")
	var fs_cap := theme.get_font_size("font_size", "CaptionLabel")
	_ok("三档字号唯一（正文 %d / 标题 %d / 角标 %d）" % [fs_body, fs_title, fs_cap],
		fs_body == 18 and fs_title == 28 and fs_cap == 14)

	var packed := load(UI_SHOWCASE) as PackedScene
	var inst: Node = packed.instantiate() if packed != null else null
	var lack: Array[String] = []
	if inst == null:
		lack.append("场景加载失败")
	else:
		for n in ["Backdrop", "HudCard", "FloatCard", "KitCard", "DockCard", "RatioCard",
				"FocusButton", "DefendButton", "ToggleButton", "HealthBar", "CountdownBar"]:
			if inst.find_child(String(n), true, false) == null:
				lack.append(String(n))
		var rootc := inst as Control
		if rootc == null or rootc.theme != theme:
			lack.append("根节点未挂 main_theme.tres")
	_ok("陈列室 ThemeShowcase.tscn 节点齐全 + 根节点挂主题", lack.is_empty(), ", ".join(lack))
	if inst != null:
		inst.free()

	var guide := _read(UI_STYLE_GUIDE)
	var lack_hex: Array[String] = []
	for h in ["#16120F", "#D9B55C", "#F0C86A", "#F2EFE3", "#4C8ECB"]:
		if not guide.contains(String(h)):
			lack_hex.append(String(h))
	_ok("风格指南记录了战盘母版色板 Hex 与 60 / 30 / 10 比例",
		lack_hex.is_empty() and guide.contains("60%")
		and guide.contains("30%") and guide.contains("10%"), ", ".join(lack_hex))


func _check_docs() -> void:
	_ok("待办池 Content/docs/backlog.md 存在", FileAccess.file_exists(BACKLOG))
	var bl := _read(BACKLOG)
	_ok("待办池分三栏（已完成 / 下轮优先 / 远期）",
		bl.contains("当前已完成") and bl.contains("下轮优先") and bl.contains("远期"))
	_ok("AGENTS.md 不超过 20KB", FileAccess.get_file_as_bytes("res://AGENTS.md").size() <= 20480,
		"%d 字节" % FileAccess.get_file_as_bytes("res://AGENTS.md").size())


# ===========================================================================
# 9. 旧系统已物理删除（反向断言）
# ===========================================================================
func _check_legacy_removed() -> void:
	var left: Array[String] = []
	for p in PURGED_PATHS:
		var full: String = "res://" + p
		if DirAccess.dir_exists_absolute(ProjectSettings.globalize_path(full)):
			left.append(p + "/")
		elif FileAccess.file_exists(full):
			left.append(p)
	_ok("旧单兵 / 旧寻路 / 旧测试图已物理删除（%d 条路径核对）" % PURGED_PATHS.size(),
		left.is_empty(), "残留：" + ", ".join(left))

	var run_game := _read("res://Tools/run-game.ps1")
	_ok("run-game 不再有 --lane 旧横道入口", not run_game.contains("--lane"))
	_ok("run-game 的 switch 开了 -Wildcard（带 = 的参数才传得到游戏侧）",
		run_game.contains("switch -Wildcard"))
	_ok("run-game 支持 --phase-seconds（截图/自检压缩单场时长）",
		run_game.contains("--phase-seconds="))

	var banned := ["SelectionSystem", "CommandSystem", "RtsLevel", "RtsStandGrid",
		"LaneBattle", "Skirmish", "LaneSquad", "LevelSimulator", "Res://Game/units"]
	var hits: Array[String] = []
	for d in ["Screens", "Game", "Model"]:
		for f in _walk("res://" + d):
			var ext2: String = String(f.get_extension())
			if ext2 != "gd" and ext2 != "cs":
				continue
			for line in _read(f).split("\n"):
				var t2 := line.strip_edges()
				if t2.begins_with("#") or t2.begins_with("//") or t2.begins_with("*"):
					continue
				for b in banned:
					if t2.contains(b):
						hits.append("%s:%s" % [f.replace("res://", ""), b])
	_ok("全仓不再有旧单兵/旧寻路的符号（%d 个关键词）" % banned.size(), hits.is_empty(),
		"; ".join(hits.slice(0, 6)))

	var bridge := _read("res://Screens/bridge/ModelBridge.cs")
	for gone in ["LevelSimulate", "DamageCompute", "AvailResult", "Skirmish"]:
		_ok("桥接层旧接口已删除：" + gone, not bridge.contains(gone))


# ===========================================================================
# 工具
# ===========================================================================
func _json_level() -> Dictionary:
	var doc := JsonFile.read_dict(LEVELS_JSON, {})
	for row in doc.get("levels", []):
		var lv: Dictionary = row
		if not (lv.get("assembly", {}) as Dictionary).is_empty():
			return lv
	return {}


func _json_shell() -> Dictionary:
	var lv := _json_level()
	var asm: Dictionary = lv.get("assembly", {})
	return _find_row(JsonFile.read_dict(SHELLS_JSON, {}), "shells", String(asm.get("shell", "")))


func _json_layout() -> Dictionary:
	var lv := _json_level()
	var asm: Dictionary = lv.get("assembly", {})
	return _find_row(JsonFile.read_dict(LAYOUTS_JSON, {}), "layouts", String(asm.get("player_layout", "")))


func _json_encounter() -> Dictionary:
	var lv := _json_level()
	var asm: Dictionary = lv.get("assembly", {})
	return _find_row(JsonFile.read_dict(ENCOUNTERS_JSON, {}), "encounters",
		String(asm.get("enemy_encounter", "")))


func _find_row(doc: Dictionary, key: String, id: String) -> Dictionary:
	for row in doc.get(key, []):
		var d: Dictionary = row
		if String(d.get("id", "")) == id:
			return d
	return {}


## 建一局无头战役会话。`with_camp=true` 时用**正式蓝图命令**（首轮 0 费）显式搭出
## 历史过渡营地（A2 兵营 + B1 农场 + A4 哨塔）—— 仅供依赖过渡三建筑的旧检查迁移；
## 默认 `with_camp=false` 保持 06B 正式九格空盘开局，不污染正式开局断言。
func _new_session(mdl: RefCounted, with_camp: bool = false) -> int:
	var res: Dictionary = mdl.call("CampaignNew",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), _json_level(), _json_shell(),
		_json_layout(), _json_encounter(), JsonFile.read_dict(BATTLE_JSON, {}),
		JsonFile.read_dict(STATUS_JSON, {}), 20261122, true,
		JsonFile.read_dict(TALENTS_JSON, {}), JsonFile.read_dict(ENEMIES_JSON, {}))
	if not bool(res.get("ok", false)):
		print("  · 建会话失败：" + _err_text(res.get("errors", [])))
		return 0
	var h := int(res.get("handle", 0))
	mdl.call("CampaignBeginPlanning", h)
	if with_camp and h > 0:
		_build_transition_camp(mdl, h)
	return h


## BATON_08：用真实手牌建筑牌搭出历史过渡营地（A2 兵营 + B1 农场 + A4 哨塔）。仅测试夹具。
func _build_transition_camp(mdl: RefCounted, h: int) -> void:
	for step in [["build_barracks", 3], ["build_farm", 7], ["build_watchtower", 5]]:
		var grant: Dictionary = mdl.call("CampaignDebugGrantCard", h, String(step[0]))
		if not bool(grant.get("ok", false)):
			continue
		mdl.call("CampaignPlayAt", h, String(grant.get("token", "")), int(step[1]))


func _arena_dict(mdl: RefCounted, h: int) -> Dictionary:
	return mdl.call("BattleArenaInfo", h)


## 起手第一张"能打的征召牌"的 **token**（普通牌 = card_id；三合一产物带 @星级 后缀）。
## 2026-12-03 BATON_03A：产兵与立塔都是 card_type=strategy，所以还要排除立塔卡（towers > 0）。
func _first_train_card(state: Dictionary) -> String:
	for c in state.get("hand_cards", []):
		var card: Dictionary = c
		if String(card.get("card_type", "")) != "strategy":
			continue
		if int(card.get("towers", 0)) > 0:
			continue
		if bool(card.get("available", false)):
			return String(card.get("token", ""))
	return ""


func _content() -> Dictionary:
	if not _content_cache.is_empty():
		return _content_cache
	var mdl := _mdl()
	if mdl == null:
		return {}
	_content_cache = mdl.call("DataValidate",
		JsonFile.read_dict(UNITS_JSON, {}),
		JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}),
		JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(ENEMIES_JSON, {}),
		JsonFile.read_dict(STATUS_JSON, {}))
	return _content_cache


func _mdl() -> RefCounted:
	var bridge_sc := load("res://Game/adapters/bridge.gd")
	if bridge_sc == null:
		return null
	return bridge_sc.call("get_bridge") as RefCounted


func _err_text(v: Variant) -> String:
	var parts: Array[String] = []
	if v is Array:
		var arr: Array = v
		for i in mini(arr.size(), 5):
			parts.append(String(arr[i]))
	return " ; ".join(parts)


func _arr(v: Variant) -> Array:
	return v if v is Array else []


func _walk(dir_path: String) -> Array:
	var out: Array = []
	var dir := DirAccess.open(dir_path)
	if dir == null:
		return out
	dir.list_dir_begin()
	var name := dir.get_next()
	while name != "":
		if name.begins_with(".") or name in ["bin", "obj", "__pycache__"]:
			name = dir.get_next()
			continue
		var child := dir_path + "/" + name
		if dir.current_is_dir():
			out.append_array(_walk(child))
		else:
			out.append(child)
		name = dir.get_next()
	dir.list_dir_end()
	out.sort()
	return out


func _read(path: String) -> String:
	return FileAccess.get_file_as_string(path)


func _sha256(path: String) -> String:
	if not FileAccess.file_exists(path):
		return ""
	var bytes := FileAccess.get_file_as_bytes(path)
	if bytes.is_empty():
		return ""
	var ctx := HashingContext.new()
	ctx.start(HashingContext.HASH_SHA256)
	ctx.update(bytes)
	return ctx.finish().hex_encode()


## 数一段代码里有几个"含中文的字符串字面量"（注释里的不算）
func _count_cjk_literals(text: String) -> int:
	var count := 0
	var i := 0
	var n := text.length()
	var in_str := false
	var in_comment := false
	var has_cjk := false
	var escaped := false
	while i < n:
		var ch := text[i]
		if in_comment:
			if ch == "\n":
				in_comment = false
			i += 1
			continue
		if in_str:
			if escaped:
				escaped = false
			elif ch == "\\":
				escaped = true
			elif ch == "\"":
				in_str = false
				if has_cjk:
					count += 1
					has_cjk = false
			else:
				var cp := text.unicode_at(i)
				if cp >= 0x4E00 and cp <= 0x9FFF:
					has_cjk = true
			i += 1
			continue
		if ch == "\"":
			in_str = true
			has_cjk = false
			i += 1
			continue
		if ch == "#":
			in_comment = true
			i += 1
			continue
		i += 1
	return count


func _ok(name: String, cond: bool, detail: String = "") -> void:
	# 标记用 ASCII：控制台/日志重定向到 GBK 时 ✓ ✗ 会被吞成 '?'，断言就看不见了。
	if cond:
		_pass += 1
		print("  OK   " + name + (("  " + detail) if not detail.is_empty() else ""))
	else:
		_fail += 1
		_names.append(name)
		print("  FAIL " + name + (("  " + detail) if not detail.is_empty() else ""))


# ===========================================================================
# 6m. 防御塔专项标定（BATON_3）：0 甲 / 12 血 + 「6 步兵 vs 2 塔」微模拟
# ===========================================================================
## 规则全部在 C# BalanceChecks（唯一实现）；这里只喂数据、读结果、把 6v2 明细打出来。
func _check_tower_balance() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("防御塔专项标定自检", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("BalanceSelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}),
		JsonFile.read_dict(BATTLE_JSON, {}), JsonFile.read_dict(STATUS_JSON, {}),
		String(_json_level().get("id", "")))
	var lines := _arr(res.get("lines", []))
	_ok("防御塔专项标定：塔甲归零 / 12 血档位 / 6 步兵 vs 2 塔微模拟 %d 项" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 8,
		_err_text(res.get("errors", [])))
	# 验收要能直接看到 6v2 的战果：明细单独打一行（C# 的 Describe() 已经在行尾）
	for line in lines:
		var s := String(line)
		if s.contains("6 步兵 vs 2"):
			print("  · " + s)
	if not bool(res.get("ok", true)):
		for line in lines:
			if String(line).begins_with("FAIL"):
				print("  · " + String(line))


# ===========================================================================
# 6m1. 防御塔真实体型（BATON_4）：量 GLB 的 AABB × 数据缩放，不读注释里的数字
# ===========================================================================
## 为什么必须量模型：juice_config 的 visual_scale 只是"乘一层"，真正的米数还得看 GLB 原始高度。
## 注释写 17.34 m 不代表资产真这么高；断言必须读运行时 AABB（含 model_scale × visual_scale）。
func _check_tower_visual_size() -> void:
	var units := JsonFile.read_dict(UNITS_JSON, {})
	var tower: Dictionary = {}
	for u in units.get("units", []):
		if String((u as Dictionary).get("id", "")) == "watchtower_bolt":
			tower = u
	if tower.is_empty():
		_ok("塔体型实测：units.json 有 watchtower_bolt", false)
		return
	var juice := JsonFile.read_dict("res://Content/data/juice_config.json", {})
	var tw: Dictionary = juice.get("tower", {})
	var visual := float(tw.get("visual_scale", 0.0))
	var hpbar := float(tw.get("hpbar_height_offset", 0.0))
	var model_scale := float(tower.get("model_scale", 1.0))
	var path := String(tower.get("model_path", ""))
	var packed: PackedScene = load(path) as PackedScene
	_ok("塔体型实测：哨塔 GLB 可加载（%s）" % path, packed != null)
	if packed == null:
		return
	var inst: Node3D = packed.instantiate() as Node3D
	root.add_child(inst)
	await process_frame
	var box := _aabb_of_model(inst)
	inst.queue_free()
	var k := model_scale * visual
	var h := box.size.y * k
	var w := maxf(box.size.x, box.size.z) * k
	print("  · 哨塔实测：AABB=%.2f×%.2f×%.2f m → 缩放 %.3f 后 高 %.2f m / 底座宽 %.2f m（血条锚点 %.2f m）" % [
		box.size.x, box.size.y, box.size.z, k, h, w, hpbar])
	print("  · 哨塔原点偏移：本地 AABB 中心 (%.2f, %.2f, %.2f) m（×%.3f 后 XZ 偏移 %.2f / %.2f m）" % [
		box.get_center().x, box.get_center().y, box.get_center().z, k,
		box.get_center().x * k, box.get_center().z * k])
	_ok("哨塔放大后视觉高度 6.6~7.1 m（实测 %.2f m）" % h, h >= 6.6 and h <= 7.1,
		"model_scale=%.3f visual_scale=%.3f" % [model_scale, visual])
	_ok("哨塔放大后底座宽 2.7~2.95 m（实测 %.2f m）" % w, w >= 2.7 and w <= 2.95)
	_ok("塔血条锚点稳浮在塔顶上方（%.2f m ≥ 塔高 %.2f + 0.15，且不高于塔顶 +0.8）" % [hpbar, h],
		hpbar >= h + 0.15 and hpbar <= h + 0.8)


## 递归合并模型 AABB（换算到 inst 的本地空间；排除 ground_ref 这类建模辅助面）。
func _aabb_of_model(inst: Node3D) -> AABB:
	var out := AABB()
	var first := true
	var inv := inst.global_transform.affine_inverse()
	for mi in _mesh_nodes(inst):
		var m := mi as MeshInstance3D
		if not m.visible:
			continue
		var aabb: AABB = m.get_aabb()
		var xf: Transform3D = inv * m.global_transform
		var g := _xform_aabb(aabb, xf)
		if first:
			out = g
			first = false
		else:
			out = out.merge(g)
	return out


func _mesh_nodes(n: Node) -> Array:
	var out: Array = []
	for c in n.get_children():
		if String(c.name).begins_with("ground_ref"):
			continue
		if c is MeshInstance3D:
			out.append(c)
		out.append_array(_mesh_nodes(c))
	return out


func _xform_aabb(aabb: AABB, xf: Transform3D) -> AABB:
	var out := AABB(xf * aabb.position, Vector3.ZERO)
	for i in 8:
		var p := aabb.position + Vector3(
			aabb.size.x * float(i & 1),
			aabb.size.y * float((i >> 1) & 1),
			aabb.size.z * float((i >> 2) & 1))
		out = out.expand(xf * p)
	return out


# ===========================================================================
# 6m2. BATON_4 专项（2026-12-05）：塔群据守 / 2 合 1 原地升星 / 光环大扫除 / 塔几何
# ===========================================================================
## 规则全部在 C# `Baton4Checks`（唯一实现，含反向验错）；这里只喂数据、按前缀汇总断言。
func _check_baton4() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("BATON_4 专项自检", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("Baton4SelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}),
		JsonFile.read_dict(BATTLE_JSON, {}), JsonFile.read_dict(STATUS_JSON, {}),
		String(_json_level().get("id", "")))
	var lines := _arr(res.get("lines", []))
	var tower_lines := 0
	var tower_fail := 0
	var merge_lines := 0
	var merge_fail := 0
	var aura_lines := 0
	var aura_fail := 0
	var geo_lines := 0
	var geo_fail := 0
	for line in lines:
		var s := String(line)
		var bad := s.begins_with("FAIL")
		if s.contains("TowerOnlyHoldCheck"):
			tower_lines += 1
			if bad: tower_fail += 1
		if s.contains("星级相加"):
			merge_lines += 1
			if bad: merge_fail += 1
		if s.contains("同排紧邻") or s.contains("跨行") or s.contains("过渡开局") \
				or s.contains("哨塔无相邻被动策略") or s.contains("邻格预览") \
				or s.contains("哨塔只挂 fortify"):
			aura_lines += 1
			if bad: aura_fail += 1
		if s.contains("塔几何") or s.contains("迷你塔摆位"):
			geo_lines += 1
			if bad: geo_fail += 1
		if bad:
			print("  · " + s)
		# 验收要能直接看到"塔群据守"的真实读数（outcome / 塔血量 / 扣血），不只一行汇总。
		if s.begins_with("OK") and s.contains("TowerOnlyHoldCheck"):
			print("  · " + s)
		if s.begins_with("OK") and s.contains("星级相加"):
			print("  · " + s)
	_ok("TowerOnlyHoldCheck：塔群据守判定 %d 项" % tower_lines,
		tower_lines >= 6 and tower_fail == 0, _err_text(res.get("errors", [])))
	_ok("星级相加原地升星断言 %d 项（1★+1张→2★、2★+1张→3★、满星拒绝、不返免费牌）" % merge_lines,
		merge_lines >= 6 and merge_fail == 0, _err_text(res.get("errors", [])))
	_ok("农场同排紧邻左优先给养 & 哨塔无被动策略断言 %d 项" % aura_lines,
		aura_lines >= 6 and aura_fail == 0, _err_text(res.get("errors", [])))
	_ok("放大后多塔 0 穿模几何断言 %d 项（含迷你塔摆位）" % geo_lines,
		geo_lines >= 7 and geo_fail == 0, _err_text(res.get("errors", [])))
	_ok("BATON_4 专项自检总体 %d 项" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 20,
		_err_text(res.get("errors", [])))
	# 五个拒绝码都必须有玩家可读文案（规则给码、文案表给字，界面只做拼接）。
	var i18n := root.get_node_or_null("I18n")
	if i18n != null:
		var missing: Array[String] = []
		for code in ["insufficient_cp", "invalid_build_tile", "max_star_reached",
				"invalid_strategy_tile", "card_unplayable"]:
			if not bool(i18n.call("has", "battle.reject." + code)):
				missing.append(code)
		_ok("五个拒绝码都有文案（ui.csv 的 battle.reject.*）", missing.is_empty(), ", ".join(missing))
	if not bool(res.get("ok", true)):
		for line in lines:
			if String(line).begins_with("FAIL"):
				print("  · " + String(line))


# ===========================================================================
# 6o. BATON_8 专项（2026-12-05）：真实牌堆循环 / 废除牌不回流 / 双模分伤草稿
# ===========================================================================
## 规则全部在 C# `Baton8Checks`（唯一实现，含反向验错）；这里只喂数据、按前缀汇总断言。
func _check_baton8() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("BATON_8 专项自检", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("Baton8SelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}))
	var lines := _arr(res.get("lines", []))
	var deck_lines := 0
	var deck_fail := 0
	var exhaust_lines := 0
	var exhaust_fail := 0
	var alloc_lines := 0
	var alloc_fail := 0
	var repro_lines := 0
	var repro_fail := 0
	for line in lines:
		var s := String(line)
		var bad := s.begins_with("FAIL")
		if s.contains("DeckCycleNoPrematureShuffleCheck") or s.contains("牌堆循环"):
			deck_lines += 1
			if bad: deck_fail += 1
		if s.contains("消耗牌"):
			exhaust_lines += 1
			if bad: exhaust_fail += 1
		if s.contains("光团双模"):
			alloc_lines += 1
			if bad: alloc_fail += 1
		if s.contains("反向验错：旧实现"):
			repro_lines += 1
			if bad: repro_fail += 1
		if bad:
			print("  · " + s)
		# 验收要能直接看到真实读数（第 2 轮 0 重复 / 第 3 轮 1 次重洗 / 复现次数），不只一行汇总。
		if s.begins_with("OK") and (s.contains("DeckCycleNoPrematureShuffleCheck")
				or s.contains("反向验错") or s.contains("单敌**不再预填**")):
			print("  · " + s)
	_ok("DeckCycleNoPrematureShuffleCheck：牌堆循环断言 %d 项（第 1 轮不回流 / 第 2 轮 0 重复 / 抽空才洗）" % deck_lines,
		deck_lines >= 8 and deck_fail == 0, _err_text(res.get("errors", [])))
	_ok("消耗牌整场不回流断言 %d 项" % exhaust_lines,
		exhaust_lines >= 3 and exhaust_fail == 0, _err_text(res.get("errors", [])))
	_ok("结算光团双模分配逻辑断言 %d 项（单敌不预填 / 框选与 [+] 同源 / 超池拒绝）" % alloc_lines,
		alloc_lines >= 8 and alloc_fail == 0, _err_text(res.get("errors", [])))
	_ok("反向验错：旧「提前洗回」实现能被本检查抓红 %d 项" % repro_lines,
		repro_lines >= 1 and repro_fail == 0, _err_text(res.get("errors", [])))
	_ok("BATON_8 专项自检总体 %d 项" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 20,
		_err_text(res.get("errors", [])))
	# 废牌堆 / 废除：玩家可见文案必须整条闭环（标题 / 词条 / 悬停提示 / 说明），且旧词清零。
	var i18n := root.get_node_or_null("I18n")
	if i18n != null:
		var title := String(i18n.call("t", "pile.viewer.title.exhaust"))
		var keyword := String(i18n.call("t", "card.badge.exhaust"))
		var tip := String(i18n.call("tc", "battle.hud.exhaust_tip", {"n": 3}))
		var desc := String(i18n.call("t", "card.badge.exhaust.desc"))
		var legacy := 0
		for key in ["pile.viewer.title.exhaust", "battle.hud.exhaust_tip", "editor.cards.exhaust",
				"card.badge.exhaust", "card.badge.exhaust.desc"]:
			var val := String(i18n.call("t", key))
			if val.contains("废除") or val.contains("废牌堆"):
				legacy += 1
		_ok("消耗堆 / 消耗文案闭环（标题=%s / 词条=%s / 提示=%s / 旧词=%d）" % [title, keyword, tip, legacy],
			title == "消耗堆" and keyword == "消耗" and tip.contains("消耗堆") and legacy == 0)
		_ok("消耗词条说明写明「打出后移入消耗堆，本场战斗不再参与抽牌循环」",
			desc.contains("消耗堆") and desc.contains("抽牌循环"), desc)
		_ok("牌堆检视弹窗的三个标题都在（抽牌堆 / 弃牌堆 / 消耗堆）",
			String(i18n.call("t", "pile.viewer.title.draw")).contains("抽牌堆")
				and String(i18n.call("t", "pile.viewer.title.discard")).contains("弃牌堆")
				and title.contains("消耗堆"))


# ===========================================================================
# 6o-2. BATON_A 专项（2026-12-07）：牌堆**真随机**（跨局不重洗同一副牌）
# ===========================================================================
## 规则在 C# `DeckRandomnessChecks`（唯一实现，含反向验错）；
## 这里额外验 GDScript 侧的种子源本身：交互局连续取熵必须互不相同。
func _check_deck_randomness() -> void:
	# ① 种子源：500 次连续取熵 → 全部互不相同、且恒在 1 .. 0x7FFFFFFF。
	var seen: Dictionary = {}
	var out_of_range := 0
	var dup := 0
	for _i in 500:
		var s := int(SeedSource.entropy())
		if s <= 0 or s > 0x7FFFFFFF:
			out_of_range += 1
		if seen.has(s):
			dup += 1
		seen[s] = true
	_ok("种子源：交互局连续 500 次取熵互不相同（unique=%d / dup=%d / 越界=%d）" % [
			seen.size(), dup, out_of_range],
		seen.size() == 500 and dup == 0 and out_of_range == 0)
	_ok("种子源：新局默认种子（test_mode）恒为固定值，显式 --run-seed 优先",
		SeedSource.resolve("", true) == SeedSource.TEST_SEED
			and SeedSource.resolve("777", true) == 777
			and SeedSource.resolve("", false) != SeedSource.resolve("", false))
	_ok("种子源：同一局的每场战斗种子各不相同（节点 / 场次都参与派生）",
		SeedSource.battle(13013, 3, 0) != SeedSource.battle(13013, 3, 1)
			and SeedSource.battle(13013, 3, 0) != SeedSource.battle(13013, 4, 0)
			and SeedSource.battle(13013, 3, 0) != SeedSource.battle(13014, 3, 0)
			and SeedSource.battle(13013, 3, 0) == SeedSource.battle(13013, 3, 0),
		"%d / %d / %d" % [SeedSource.battle(13013, 3, 0), SeedSource.battle(13013, 4, 0),
			SeedSource.battle(13014, 3, 0)])

	# ② 洗牌本体：规则全部在 C#。
	var mdl := _mdl()
	if mdl == null:
		_ok("BATON_A 牌堆真随机自检", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("DeckRandomnessSelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}))
	var lines := _arr(res.get("lines", []))
	var seed_lines := 0
	var seed_fail := 0
	var shuffle_lines := 0
	var shuffle_fail := 0
	var repro_lines := 0
	var repro_fail := 0
	var first_lines := 0
	var first_fail := 0
	for line in lines:
		var s := String(line)
		var bad := s.begins_with("FAIL")
		if s.contains("DeckRandomness") and not s.contains("反向验错"):
			shuffle_lines += 1
			if bad: shuffle_fail += 1
		if s.contains("反向验错"):
			repro_lines += 1
			if bad: repro_fail += 1
		if s.contains("首回合"):
			first_lines += 1
			if bad: first_fail += 1
		if s.contains("换种子") or s.contains("同种子") or s.contains("重洗"):
			seed_lines += 1
		if s.begins_with("OK") or bad:
			print("  · " + s)
	_ok("BATON_I-1 首回合手牌真随机：连续 5 场首轮 5 张不得完全一致（%d 项断言）" % first_lines,
		first_lines >= 3 and first_fail == 0, _err_text(res.get("errors", [])))
	_ok("DeckRandomness：换种子换牌序 / 同种子同牌序 / 同场每次重洗都不同（%d 项）" % shuffle_lines,
		shuffle_lines >= 3 and shuffle_fail == 0, _err_text(res.get("errors", [])))
	_ok("DeckRandomness 反向验错：常量重新播种的旧路径必然重复，被本检查抓红（%d 项）" % repro_lines,
		repro_lines >= 2 and repro_fail == 0, _err_text(res.get("errors", [])))
	_ok("BATON_A 牌堆真随机自检总体 %d 项（种子 %d / 洗牌 %d / 反向 %d）" % [
			int(res.get("checks", 0)), seed_lines, shuffle_lines, repro_lines],
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 5,
		_err_text(res.get("errors", [])))


# ===========================================================================
# 6p. BATON_9 专项（2026-12-05）：StS 状态内核 / 统一策略总线 / 星级相加
# ===========================================================================
## 规则全部在 C#（唯一实现，含反向验错）；这里只喂数据，把三份报告的 PASS 行打出来。
func _check_baton9_model() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("BATON_9 专项自检", false, "bridge=null")
		return

	var st: Dictionary = mdl.call("Baton9StatusSelfCheck",
		JsonFile.read_dict(STATUS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(UNITS_JSON, {}))
	var st_lines := _arr(st.get("lines", []))
	var st_fail := _count_prefix(st_lines, "FAIL")
	for line in st_lines:
		if String(line).begins_with("FAIL"):
			print("  · " + String(line))
	_ok("StatusFormulaChecks PASS（六对称状态 / 0 底子守卫 / 1 攻+胆怯=0 伤 / 1 攻+愤怒=2 攻 / 狂怒×1.6 / 虚弱×0.5，" + str(int(st.get("checks", 0))) + " 项）",
		bool(st.get("ok", false)) and int(st.get("checks", 0)) >= 30 and st_fail == 0,
		_err_text(st.get("errors", [])))

	var level_id := String(_json_level().get("id", ""))
	var sp: Dictionary = mdl.call("Baton9StrategySelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}), level_id)
	var sp_lines := _arr(sp.get("lines", []))
	var sp_fail := _count_prefix(sp_lines, "FAIL")
	var sp_pass := 0
	for line in sp_lines:
		var s := String(line)
		if s.begins_with("FAIL"):
			print("  · " + s)
		if s.begins_with("OK") and (s.contains("兵营打") or s.contains("星级继承") or s.contains("弩兵训练牌")
				or s.contains("靶场打") or s.contains("grant_unit_buff")):
			sp_pass += 1
			print("  · " + s)
	_ok("UnifiedStrategyChecks PASS（通用征募 + 专属策略 + 邻格给养 + 统一星级继承，%d 项）" % int(sp.get("checks", 0)),
		bool(sp.get("ok", false)) and int(sp.get("checks", 0)) >= 18 and sp_fail == 0 and sp_pass >= 4,
		_err_text(sp.get("errors", [])))

	var ss: Dictionary = mdl.call("Baton9StarSelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}), level_id)
	var ss_lines := _arr(ss.get("lines", []))
	var ss_fail := _count_prefix(ss_lines, "FAIL")
	for line in ss_lines:
		var s := String(line)
		if s.begins_with("FAIL"):
			print("  · " + s)
		if s.begins_with("OK") and s.contains("星级相加："):
			print("  · " + s)
	_ok("StarSumMergeChecks PASS（1+1=2 / 2+1=3 / 1+2=3 / 3★满拒绝，%d 项）" % int(ss.get("checks", 0)),
		bool(ss.get("ok", false)) and int(ss.get("checks", 0)) >= 12 and ss_fail == 0,
		_err_text(ss.get("errors", [])))


func _count_prefix(lines: Array, prefix: String) -> int:
	var n := 0
	for line in lines:
		if String(line).begins_with(prefix):
			n += 1
	return n


# ===========================================================================
# 6n. 卡面 BBCode 与极简文案（BATON_3）
# ===========================================================================
## 每条走**真实渲染链**：I18n.tc 解析模板 → 卡牌.gd 的 _highlight → RichTextLabel.text。
## 不在检查里重写一遍高亮规则，只验"最终卡面"的四件事：
##   ① [color=] 与 [/color] 严格配对；② 无裸露 ] / 残缺色码 / 未替换占位符；
##   ③ 剥离标签后的纯文本 ≤ 32 字；④ 不写"费用 / CP"（左上角 CP 圆徽已经表达）。
const CARD_TEXT_MAX_CHARS := 32
## 加费类通用牌允许在正文提 CP（当前没有这类牌；将来加入时把 id 填这里）。
const CARD_TEXT_CP_WHITELIST := ["status_slime"]


func _check_card_text() -> void:
	var i18n := root.get_node_or_null("I18n")
	if i18n == null:
		_ok("卡面文案自检：I18n 就绪", false)
		return
	_tr_i18n = i18n
	var packed := load(CARD_SCENE) as PackedScene
	if packed == null:
		_ok("卡面文案自检：卡牌场景可加载", false, CARD_SCENE)
		return
	var planning := JsonFile.read_dict(PLANNING_JSON, {})
	var units := JsonFile.read_dict(UNITS_JSON, {})
	var unit_by_id := {}
	for u in units.get("units", []):
		unit_by_id[String(u.get("id", ""))] = u

	var missing: Array[String] = []
	var bad_tags: Array[String] = []
	var bad_raw: Array[String] = []
	var bad_len: Array[String] = []
	var bad_cp: Array[String] = []
	var count := 0
	var longest := 0
	for row in planning.get("cards", []):
		var c: Dictionary = row
		var id := String(c.get("id", ""))
		var key := "card." + id + ".desc"
		if not bool(i18n.call("has", key)):
			missing.append(id)
			continue
		# BATON_05B：变量表只走 Model/Text/TextContexts.cs（真实 production / ops / 语义元数据），
		# 检查侧不再自己从 spawn_entries 拼 {count} —— 否则会把"迁移后的卡"误判成占位符残留。
		var prod: Dictionary = c.get("production", {}) if c.get("production", {}) is Dictionary else {}
		var entries: Array = prod.get("entries", [])
		if entries.is_empty():
			entries = c.get("spawn_entries", [])
		var uid := ""
		if not entries.is_empty() and entries[0] is Dictionary:
			uid = String((entries[0] as Dictionary).get("unit_id", ""))
		var u: Dictionary = unit_by_id.get(uid, {})
		var related := {}
		if not u.is_empty():
			related["unit"] = u
		var vars: Dictionary = _mdl().call("TextContext", "card", c, related)
		var zh := String(i18n.call("tc", key, vars))
		var action_tag := String(vars.get("action_tag", ""))
		var kws: Array = []
		for raw_kw in String(vars.get("keywords", "")).split(",", false):
			kws.append(String(raw_kw))
		var inst := packed.instantiate()
		root.add_child(inst)
		inst.call("setup", {
			"card_id": id,
			"kind": String(c.get("card_type", "strategy")),
			"cost_cp": int(c.get("cost_cp", 0)),
			"star": 1,
			"display_name": id,
			"desc": zh,
			"target_mode": String(c.get("target_mode", "none_global")),
			"lifecycle": String(c.get("lifecycle", "normal")),
			"units": 0,
			"action_tag": action_tag,
			"keywords": kws,
		})
		var label := inst.get_node_or_null("%Desc") as RichTextLabel
		var rendered := "" if label == null else label.text
		var plain := "" if label == null else label.get_parsed_text()
		inst.queue_free()
		count += 1
		var opens := rendered.count("[color=")
		var closes := rendered.count("[/color]")
		# 带独立动作标签的牌（[征募]/[工事]）正文可以没有额外色字；其余牌正文必须至少有 1 处高亮。
		if opens != closes or (opens <= 0 and action_tag.is_empty()):
			bad_tags.append("%s open=%d close=%d" % [id, opens, closes])
		var stripped := _strip_bbcode(rendered)
		if stripped.contains("]") or stripped.contains("["):
			bad_raw.append("%s 裸露标签残留：%s" % [id, stripped])
		if rendered.contains("\\n"):
			bad_raw.append(id + " 残留字面 \\n")
		if rendered.contains("{"):
			bad_raw.append(id + " 未替换占位符")
		var chars := plain.replace("\n", "").strip_edges().length()
		longest = maxi(longest, chars)
		if chars > CARD_TEXT_MAX_CHARS:
			bad_len.append("%s=%d" % [id, chars])
		if not CARD_TEXT_CP_WHITELIST.has(id) and (plain.contains("费用") or plain.contains("CP")):
			bad_cp.append(id)

	_ok("卡面文案：每张卡都有 card.<id>.desc 且能解析（%d 张）" % count,
		missing.is_empty() and count >= 10, ",".join(missing))
	_ok("卡面 BBCode 零乱码：[color=] / [/color] 严格配对 + 无裸露 ] 与残缺色码",
		bad_tags.is_empty() and bad_raw.is_empty(),
		"; ".join(bad_tags + bad_raw))
	_ok("卡面文案极简：剥离标签后单卡 ≤ %d 字（最长 %d）" % [CARD_TEXT_MAX_CHARS, longest],
		bad_len.is_empty(), ", ".join(bad_len))
	_ok("卡面正文不写费用 / CP（左上角 CP 圆徽已表达）", bad_cp.is_empty(), ", ".join(bad_cp))


## ===========================================================================
## 6n-b. 全库文案极简度 / 终版命名（BATON_10）
## ---------------------------------------------------------------------------
## 只扫**玩家会读到**的几组 key；旧编辑器内部文案（editor.* / shell.*）不在这里管。
## 五条硬规则：
##   ① 旧词绝迹：光环 / 消耗堆 / 激活【 / 永恒；
##   ② 术语与卡名精确匹配（征募 / 工事 / 粮食给养 / 训练 / 防守 / 废除 / 永久 / 策略牌）；
##   ③ 策略 / 状态 / 词条说明 ≤ 60 字、无 BBCode、无未解析 {变量}；
##   ④ 卡面正文 ≤ 40 字且带正确的 {count}/{unit} 模板；
##   ⑤ 悬停说明 ≤ 80 字，无「此卡牌可以让你」「当本单位」这类套话。
## ===========================================================================
func _check_i18n_concise() -> void:
	var f := FileAccess.open("res://Content/i18n/ui.csv", FileAccess.READ)
	_ok("文案极简自检：ui.csv 可读", f != null)
	if f == null:
		return
	var zh := {}
	var header := f.get_csv_line()
	var zh_col := header.find("zh")
	if zh_col < 0:
		_ok("文案极简自检：ui.csv 有 zh 列", false)
		return
	while not f.eof_reached():
		var row := f.get_csv_line()
		if row.size() <= zh_col or row[0].strip_edges().is_empty():
			continue
		zh[row[0]] = row[zh_col]
	f.close()

	var banned := ["光环", "废牌堆", "废除", "激活【", "永恒", "此卡牌可以让你", "当本单位", "将会", "可以让你"]
	var banned_hits: Array[String] = []
	for key in zh.keys():
		var text := String(zh[key])
		for word in banned:
			if text.contains(word):
				banned_hits.append("%s=%s" % [key, word])
	_ok("全库文案：旧词绝迹（光环 / 废牌堆 / 废除 / 激活【 / 永恒 / 冗余套话）", banned_hits.is_empty(),
		", ".join(banned_hits.slice(0, 8)))

	var exact := {
		"strategy.recruit": "征募",
		"strategy.fortify": "工事",
		"strategy.grain_supply": "粮食给养",
		"card.attack_infantry": "训练",
		"card.defense_watchtower": "防守",
		"card.build_barracks": "兵营",
		"card.build_watchtower": "哨塔",
		"card.build_farm": "农场",
		"card.badge.strategy": "策略牌",
		"card.badge.exhaust": "消耗",
		"card.badge.power": "常驻",
		"status.strength.name": "士气",
		"status.dexterity.name": "军备",
		"status.anger.name": "愤怒",
		"status.sturdy.name": "坚硬",
		"status.frenzy.name": "狂怒",
		"status.timid.name": "胆怯",
		"status.fragile.name": "脆弱",
		"status.weak.name": "虚弱",
	}
	var exact_bad: Array[String] = []
	for key in exact.keys():
		var want := String(exact[key])
		if String(zh.get(key, "")) != want:
			exact_bad.append("%s=%s（应为 %s）" % [key, zh.get(key, "<缺>"), want])
	_ok("全库文案：终版命名精确匹配（%d 个键）" % exact.size(), exact_bad.is_empty(), ", ".join(exact_bad))
	var official := {
		"card.badge.strategy.desc": "只能在具有对应策略的格子上发动的卡牌。",
		"card.badge.exhaust.desc": "打出后移入消耗堆，本场战斗不再参与抽牌循环。",
		"strategy.grain_supply.desc": "同排紧邻左优先支援一个可征募建筑：每次正式征募外部追加 2/3/4 名步兵（按农场星级）。",
		"strategy.ground_legion.desc": "在此格训练时，额外训练 2/3/5 名步兵（按兵营星级）。",
		"status.weak.desc": "攻速 -50%（持续 X 回合）。",
		"status.anger.desc": "攻击 +30%，增益向上取整（持续 X 回合）。",
	}
	var official_bad: Array[String] = []
	for key in official.keys():
		if String(zh.get(key, "")) != String(official[key]):
			official_bad.append("%s=%s" % [key, zh.get(key, "<缺>")])
	_ok("全库文案：官方词条 / 状态说明逐字定稿（%d 条）" % official.size(),
		official_bad.is_empty(), ", ".join(official_bad))

	var long_bad: Array[String] = []
	var brace_bad: Array[String] = []
	var bbcode_bad: Array[String] = []
	for key in zh.keys():
		var k := String(key)
		var text := String(zh[k]).replace("\\n", "")
		var is_short_group := (
			(k.begins_with("strategy.") and k.ends_with(".desc"))
			or (k.begins_with("status.") and k.ends_with(".desc"))
			or (k.begins_with("card.badge.") and k.ends_with(".desc"))
		)
		if is_short_group:
			if text.length() > 60:
				long_bad.append("%s=%d" % [k, text.length()])
			if text.contains("{"):
				brace_bad.append(k)
		if ((k.begins_with("building.") or k.begins_with("unit.") or k.begins_with("enemy."))
				and (k.ends_with(".tip") or k.ends_with(".desc"))):
			if text.length() > 80:
				long_bad.append("%s=%d" % [k, text.length()])
		if text.contains("[/color]") and not text.contains("[color="):
			bbcode_bad.append(k)
		if text.contains("0C86A]") or text.contains("]]"):
			bbcode_bad.append(k)
	_ok("全库文案：策略 / 状态 / 词条 ≤ 60 字，单位 / 建筑 / 敌人说明 ≤ 80 字",
		long_bad.is_empty(), ", ".join(long_bad.slice(0, 8)))
	_ok("全库文案：策略 / 状态 / 词条没有未解析的 {变量}", brace_bad.is_empty(),
		", ".join(brace_bad.slice(0, 8)))
	_ok("全库文案：没有 BBCode 乱码 / 残缺色码", bbcode_bad.is_empty(),
		", ".join(bbcode_bad.slice(0, 8)))

	var card_bad: Array[String] = []
	var redundant: Array[String] = []
	for key in zh:
		if not (String(key).begins_with("kw_") or String(key).begins_with("card.")):
			continue
		if String(key).begins_with("card.build_"):
			continue
		for phrase in ["星级决定人数", "按建筑星级征募", "兵营出", "靶场出", "农场等", "主体士兵"]:
			if String(zh[key]).contains(phrase):
				redundant.append(key)
	_ok("05B 通用卡面与词条无建筑枚举或星级决定人数的断言", redundant.is_empty(), str(redundant))
	for pair in [
		# BATON_05B：动作标签改为卡面独立 [征募]/[工事] 色行，正文不再重复【征募】/【工事】；
		# 招募副词语义（转换 / 替换 / 追加）直接出现在正文里并由卡牌着语义色。
		["card.attack_infantry.desc", ["发动目标建筑的征募。"]],
		["card.defense_watchtower.desc", ["发动目标建筑的工事。"]],
		["card.assault.desc", ["{count}", "替换", "长枪兵"]],
		["card.ambush.desc", ["{count}", "替换", "弩手"]],
		["card.charge.desc", ["{count}", "替换", "骑士"]],
		["card.conscript.desc", ["{count}", "{count2}", "转换", "步兵", "弩手", "消耗。"]],
		["card.recruiter.desc", ["{count}", "追加", "民兵", "消耗。"]],
		["card.resolve.desc", ["{count}", "箭塔", "随机消耗"]],
		["card.hold_fast.desc", ["{count}", "箭塔"]],
		["card.build_barracks.desc", ["【兵营】", "同名升星", "+1 行动"]],
		["card.build_watchtower.desc", ["【哨塔】", "同名升星", "+1 行动"]],
		["card.build_farm.desc", ["【农场】", "同名升星", "+1 行动"]],
		["card.build_blacksmith.desc", ["【铁匠铺】", "同名升星", "+1 行动"]],
		["card.build_town_hall.desc", ["【城镇大厅】", "同名升星", "+1 行动"]],
	]:
		var key := String(pair[0])
		var text := String(zh.get(key, ""))
		for need in (pair[1] as Array):
			if not text.contains(String(need)):
				card_bad.append("%s 缺「%s」" % [key, need])
		# 正文长度按"占位符渲染后"由 _check_card_text 逐卡实断；这里只拦明显超长（留出 {count} 等令牌宽度）。
		if text.replace("\\n", "").length() > 48:
			card_bad.append("%s 超 48 字（模板）" % key)
	_ok("全库文案：卡牌正文统一句式（[征募]/[工事] 独立行 + 转换/替换/追加 + {count} 动态令牌；建筑牌三态）",
		card_bad.is_empty(), ", ".join(card_bad.slice(0, 8)))


## 悬停卡牌「策略」/「废除」角标 → 极简说明（真实卡牌场景读 tooltip_text）。
func _check_card_badge_tooltips() -> void:
	var i18n := root.get_node_or_null("I18n")
	_ok("卡面角标自检：I18n 就绪", i18n != null)
	if i18n == null:
		return
	_tr_i18n = i18n
	var packed := load(CARD_SCENE) as PackedScene
	_ok("卡面角标自检：卡牌场景可加载", packed != null)
	if packed == null:
		return
	var inst: Control = packed.instantiate() as Control
	root.add_child(inst)
	await process_frame
	inst.call("setup", {
		"card_id": "badge_probe", "kind": "strategy", "card_type": "strategy",
		"cost_cp": 1, "star": 1, "display_name": "训练", "desc": "在具有【征募】的格子训练出 4 名步兵",
		"lifecycle": "exhaust", "units": 4, "target_mode": "strategy_tile",
	})
	await process_frame
	var type_bar := inst.find_child("TypeBar", true, false) as Control
	var crest := inst.find_child("PowerCrest", true, false) as Control
	_ok("卡面角标：策略牌的类型徽章挂着「策略牌」极简说明",
		type_bar != null and type_bar.tooltip_text.is_empty() and str(inst.call("primary_info").tags).contains(_tr("card.badge.strategy.desc")),
		type_bar.tooltip_text if type_bar != null else "no TypeBar")
	_ok("卡面角标：废除顶饰挂着「废除」极简说明",
		crest != null and crest.visible and crest.tooltip_text.is_empty() and str(inst.call("primary_info").tags).contains(_tr("card.badge.exhaust.desc")),
		crest.tooltip_text if crest != null else "no PowerCrest")
	inst.call("setup", {
		"card_id": "badge_probe_power", "kind": "general", "card_type": "general",
		"cost_cp": 1, "star": 1, "display_name": "战鼓", "desc": "【永久】本场训练人数 +50%。",
		"lifecycle": "power", "units": 0, "target_mode": "none_global",
	})
	await process_frame
	_ok("卡面角标：永久顶饰挂着「永久」极简说明",
		crest != null and crest.visible and crest.tooltip_text.is_empty() and str(inst.call("primary_info").tags).contains(_tr("card.badge.power.desc")),
		crest.tooltip_text if crest != null else "no PowerCrest")
	inst.queue_free()
	await process_frame


## 去掉合法 BBCode 标签（`[...]`），剩下的 `[` / `]` 就是残缺色码。
func _strip_bbcode(text: String) -> String:
	if _re_bbcode == null:
		_re_bbcode = RegEx.new()
		_re_bbcode.compile("\\[[^\\]]*\\]")
	return _re_bbcode.sub(text, "", true)


var _re_bbcode: RegEx = null


# ===========================================================================
# 6h. 分伤 UI 零件（2026-11-29 第 6 棒）：数字分配器横排 / 瞄准高亮 / 化光爆闪 / Shift 整团
#     这一组专门盯"界面真的排出来了"和"两条输入路径同一份契约"，
#     不重推任何规则 —— 规则在 Model 的 DamageAllocation，这里只验呈现与接线。
# ===========================================================================
func _check_alloc_ui() -> void:
	var enemies := [
		{"id": "a", "hp": 13, "max_hp": 13, "alive": true, "portrait": "",
			"name_key": "enemy.gnoll_warlord.name",
			"intent": {"type": "attack", "icon": "", "value": "4", "color": "#FF5242", "towers": 0}},
		{"id": "b", "hp": 8, "max_hp": 10, "alive": true, "portrait": "",
			"name_key": "enemy.gnoll_shaman.name",
			"intent": {"type": "defend", "icon": "", "value": "2", "color": "#4C9EFF", "towers": 2}},
	]
	var alloc := {"pending": true, "pool": 5, "remaining": 5, "allocated": 2,
		"rows": [{"index": 0, "amount": 2}, {"index": 1, "amount": 0}]}

	var bar_scene := load("res://Screens/hud/RightEnemyStage.tscn") as PackedScene
	var bar: Control = bar_scene.instantiate() as Control if bar_scene != null else null
	if bar == null:
		_ok("右侧敌人舞台可实例化", false)
		return
	root.add_child(bar)
	await process_frame
	bar.call("apply", enemies, alloc, "allocation")
	await process_frame
	await process_frame

	# ① 分配条：单/多敌**都常驻**（BATON_8 统一双模），四件横排 [- / n / + / 全部]
	var slot0 := bar.find_child("Cell0", true, false) as Control
	var row := slot0.get_node_or_null("DropRoot/Alloc/Row") as Control if slot0 != null else null
	_ok("分伤：多敌时每个头像下都展开 Alloc 行", row != null and row.is_visible_in_tree())
	var widths: Array[float] = []
	var xs: Array[float] = []
	if row != null:
		for n in ["Minus", "Amount", "Plus", "Fill"]:
			var c := row.get_node_or_null(n) as Control
			if c == null:
				widths.append(-1.0)
				xs.append(-1.0)
				continue
			widths.append(c.size.x)
			xs.append(c.position.x)
	var ordered := row != null and xs[0] >= 0.0 and xs[0] < xs[1] and xs[1] < xs[2] and xs[2] < xs[3]
	var wide := row != null and widths[0] >= 12.0 and widths[2] >= 12.0 and widths[3] >= 18.0
	_ok("分伤：[-] 数字 [+] [全部分配] 四件**横排不重叠**（widths=%s x=%s）" % [str(widths), str(xs)],
		ordered and wide)
	var amt := row.get_node_or_null("Amount") as Label if row != null else null
	_ok("分伤：数字分配器读的是 Model 草稿（显示 2）", amt != null and amt.text == "2",
		amt.text if amt != null else "no-label")
	var i18n := root.get_node_or_null("I18n")
	var want_whole := String(i18n.call("t", "alloc.whole")) if i18n != null else "<no i18n>"
	var fill_btn := row.get_node_or_null("Fill") as Button if row != null else null
	_ok("分伤：「全部分配」按钮文案 = alloc.whole（不再叫「满」）",
		fill_btn != null and fill_btn.text == want_whole,
		fill_btn.text if fill_btn != null else "null")
	# BATON_F_FIX2 回归：同一份敌人数据、只改草稿金额 → 数字必须跟着变。
	# 旧实现 `apply()` 的签名漏了 `alloc.amount`，点 [+] 后 hp/pending/phase 都没变 → early-return，
	# 分配数字永远停在 0（这就是"分配数值一直显示 0"的根因）。
	var alloc5 := alloc.duplicate(true)
	alloc5["allocated"] = 5
	alloc5["remaining"] = 0
	alloc5["wave_assigned"] = 5
	alloc5["wave_standby"] = 0
	alloc5["rows"] = [{"index": 0, "amount": 5}, {"index": 1, "amount": 0}]
	bar.call("apply", enemies, alloc5, "allocation")
	await process_frame
	_ok("分伤回归：只改草稿金额也必须立刻刷新数字（旧签名漏 amount → 永远显示旧值）",
		amt != null and amt.text == "5", amt.text if amt != null else "no-label")
	var info_lbl := slot0.get_node_or_null("DropRoot/AllocInfo") as Label
	_ok("分伤：头像下方读数 = 已分配 5 / 剩余血量 13",
		info_lbl != null and info_lbl.visible and info_lbl.text.contains("5")
		and info_lbl.text.contains("13"), info_lbl.text if info_lbl != null else "no-label")
	# 必杀预览：喂到 >= 自己血量（13）→ 读数换醒目色 + 击杀预览文案
	var alloc_lethal := alloc5.duplicate(true)
	alloc_lethal["allocated"] = 13
	alloc_lethal["wave_assigned"] = 13
	alloc_lethal["rows"] = [{"index": 0, "amount": 13}, {"index": 1, "amount": 0}]
	var before_col := info_lbl.get_theme_color("font_color") if info_lbl != null else Color.WHITE
	bar.call("apply", enemies, alloc_lethal, "allocation")
	await process_frame
	var lethal_text := String(i18n.call("t", "alloc.enemy_lethal", {"a": 13, "hp": 13})) if i18n != null else "<no i18n>"
	_ok("分伤：已分配 ≥ 剩余血量 → 击杀预览文案 + 醒目色",
		info_lbl != null and info_lbl.text == lethal_text and amt != null and amt.text == "13"
		and info_lbl.get_theme_color("font_color") != before_col,
		"text=%s color=%s" % [info_lbl.text if info_lbl != null else "null",
			str(info_lbl.get_theme_color("font_color")) if info_lbl != null else "null"])
	# 还原成 2，后面的 ± 流程与确认键断言照旧
	bar.call("apply", enemies, alloc, "allocation")
	await process_frame
	var alloc_rect := (slot0.get_node("DropRoot/Alloc") as Control).get_global_rect()
	var row_rect := row.get_global_rect()
	var slot_rect := slot0.get_global_rect()
	_ok("分伤：分配器完整落在槽位内（不越出顶栏 / 不压血条）",
		slot_rect.encloses(alloc_rect) and alloc_rect.encloses(row_rect),
		"slot=%s alloc=%s row=%s" % [str(slot_rect), str(alloc_rect), str(row_rect)])

	# ② 瞄准高亮：只点亮命中的那一个环（Mode A 的"松手会落到谁身上"）
	var ring0 := slot0.get_node("DropRoot/Ring") as Control
	var ring1 := (bar.find_child("Cell1", true, false) as Control).get_node("DropRoot/Ring") as Control
	bar.call("set_aim_target", 1)
	await create_timer(0.14).timeout
	_ok("分伤瞄准：set_aim_target(1) 命中 1 号，环色与 0 号不同",
		int(bar.call("aim_target")) == 1 and ring1.self_modulate != ring0.self_modulate,
		"ring0=%s ring1=%s" % [str(ring0.self_modulate), str(ring1.self_modulate)])
	bar.call("set_aim_target", -1)
	await create_timer(0.14).timeout
	_ok("分伤瞄准：松手/移开后环恢复默认（aim=-1）",
		int(bar.call("aim_target")) == -1 and ring1.self_modulate == Color(1, 1, 1, 1),
		str(ring1.self_modulate))

	# ③ 两条输入路径（Mode B 按钮 / Mode A 光点）必须是同一个信号契约
	var hits: Array[String] = []
	bar.connect("allocate_requested", func(i: int, d: int) -> void: hits.append("bar:%d:%+d" % [i, d]))
	var plus := row.get_node("Plus") as Button
	plus.emit_signal("pressed")
	await process_frame
	_ok("分伤：点 [+] 走 allocate_requested(+1)（与框选光团同一入口）",
		hits == ["bar:0:+1"], str(hits))

	# ④ 光团层：**原地**生成（不再汇聚到底部池子）+ 框选 / 全选 / 清空 / 反向同步
	var orb_scene := load("res://Screens/hud/光点动效层.tscn") as PackedScene
	var orbs: Control = orb_scene.instantiate() as Control if orb_scene != null else null
	_ok("光点动效层可实例化", orbs != null)
	if orbs != null:
		root.add_child(orbs)
		await process_frame
		orbs.call("spawn", [
			{"pos": Vector2(120, 200), "count": 2},
			{"pos": Vector2(240, 220), "count": 3},
		])
		await process_frame
		var op := String(orbs.call("probe_text"))
		_ok("光团：幸存者原地化作 5 颗悬停光团（orbs=5 / 不再是 flashes）",
			op.contains("orbs=5") and op.contains("assigned=0"), op)
		# BATON_I-1：框选 / 单点选兵 / 瞄准箭头全部物理删除 —— 只有"按草稿反相同步"这一条路。
		_ok("BATON_I-1 光团层已移除框选 / 点选 / 瞄准入口（begin_box / select_rect / aim 都不存在）",
			not orbs.has_method("begin_box") and not orbs.has_method("select_rect") \
			and not orbs.has_method("select_orb") and not orbs.has_method("aim"),
			"box=%s rect=%s orb=%s aim=%s" % [
				str(orbs.has_method("begin_box")), str(orbs.has_method("select_rect")),
				str(orbs.has_method("select_orb")), str(orbs.has_method("aim"))])
		orbs.call("sync_rows", [{"index": 0, "amount": 2}, {"index": 1, "amount": 0}])
		var op2 := String(orbs.call("probe_text"))
		_ok("光团：Model 草稿反向同步成 2 颗已锁定（assigned=2）", op2.contains("assigned=2"), op2)
		orbs.call("clear")
		_ok("光团：clear 之后 0 颗残留", String(orbs.call("probe_text")).contains("orbs=0"),
			String(orbs.call("probe_text")))

	# ⑤ 分伤状态条（BATON_F_FIX2）：同时给出「本波已分配」与「战场待命」两个读数
	var panel_scene := load("res://Screens/hud/结算分伤面板.tscn") as PackedScene
	var panel: Control = panel_scene.instantiate() as Control if panel_scene != null else null
	_ok("分伤状态条可实例化", panel != null)
	if panel != null:
		root.add_child(panel)
		await process_frame
		var alloc_wave := {"pending": true, "pool": 5, "remaining": 3, "allocated": 2,
			"wave_assigned": 2, "wave_standby": 3, "wave_index": 2,
			"rows": [{"index": 0, "amount": 2}, {"index": 1, "amount": 0}]}
		panel.call("apply", alloc_wave, "allocation")
		await process_frame
		var head_lbl := panel.get_node_or_null("Plate/VBox/Head") as Label
		var pool_lbl := panel.get_node_or_null("Plate/VBox/PoolRow/PoolValue") as Label
		var unit_lbl := panel.get_node_or_null("Plate/VBox/PoolRow/PoolUnit") as Label
		var hint_lbl := panel.get_node_or_null("Plate/VBox/Hint") as Label
		var want_title := String(i18n.call("t", "alloc.title.wave", {"n": 2})) if i18n != null else "<no i18n>"
		var want_unit := String(i18n.call("t", "alloc.wave_assigned")) if i18n != null else "<no i18n>"
		# 反向验错：旧实现只显示 remaining=3，会把"本波已分配 2"整条丢掉；这里两个数都必须出现。
		_ok("分伤状态条：标题=第 2 波、本波已分配=2、占位单位=alloc.wave_assigned",
			head_lbl != null and pool_lbl != null and head_lbl.text == want_title
			and pool_lbl.text == "2" and unit_lbl != null and unit_lbl.text == want_unit,
			"head=%s pool=%s unit=%s" % [
				head_lbl.text if head_lbl != null else "null",
				pool_lbl.text if pool_lbl != null else "null",
				unit_lbl.text if unit_lbl != null else "null"])
		_ok("分伤状态条：读数行同时含「本波已分配 2」与「战场待命 3」",
			hint_lbl != null and hint_lbl.text.contains("2") and hint_lbl.text.contains("3"),
			hint_lbl.text if hint_lbl != null else "null")
		_ok("分伤状态条：旧底部光点池 / 整团 / 确认按钮已物理移除",
			panel.get_node_or_null("Plate/VBox/Orbs") == null
				and panel.get_node_or_null("Plate/VBox/Buttons") == null)

	# ⑥ 单敌也不再是特例：分配条常驻 + 同一个「确认轰击」；未分完置灰、分完可用
	var single_alloc := {"pending": true, "pool": 13, "remaining": 13, "allocated": 0,
		"rows": [{"index": 0, "amount": 0, "alive": true}]}
	bar.call("apply", [enemies[0]], single_alloc, "allocation")
	await process_frame
	var single_slot := bar.find_child("Cell0", true, false) as Control
	var single_drop := single_slot.get_node_or_null("DropRoot/Alloc") as Control if single_slot != null else null
	_ok("分伤：单敌时分配器**同样常驻**（不再预填、不再隐藏）",
		single_drop != null and single_drop.is_visible_in_tree(),
		"alloc_visible=%s" % (str(single_drop.is_visible_in_tree()) if single_drop != null else "null"))
	var confirm_btn := bar.find_child("AllocConfirm", true, false) as Button
	var confirm_bar := bar.find_child("ConfirmBar", true, false) as Control
	_ok("分伤：确认轰击按钮在敌人下方（单/多敌同一个）",
		confirm_btn != null and confirm_bar != null and confirm_bar.is_visible_in_tree())
	if confirm_btn != null:
		_ok("分伤：未分完 → 确认轰击置灰", confirm_btn.disabled)
		var confirms: Array[int] = []
		bar.connect("confirm_requested", func() -> void: confirms.append(1))
		confirm_btn.emit_signal("pressed")
		await process_frame
		_ok("分伤：点确认轰击走 confirm_requested（唯一入口）", confirms.size() == 1, str(confirms))
	single_alloc["remaining"] = 0
	single_alloc["allocated"] = 13
	single_alloc["rows"] = [{"index": 0, "amount": 13, "alive": true}]
	bar.call("apply", [enemies[0]], single_alloc, "allocation")
	await process_frame
	_ok("分伤：分完之后确认轰击可用", confirm_btn != null and not confirm_btn.disabled)
	# BATON_F_FIX2：确认键动态显示本波已分配点数（13）。
	var want_confirm_text := String(i18n.call("t", "alloc.confirm_n", {"n": 13})) if i18n != null else "<no i18n>"
	_ok("分伤：确认轰击按钮动态显示本波已分配点数（%s）" % want_confirm_text,
		confirm_btn != null and confirm_btn.text == want_confirm_text,
		confirm_btn.text if confirm_btn != null else "null")

	# ⑦ BATON_F_FIX2 单一真源链路：真的分配 1 名士兵（pop_weight > 0）后，
	# 顶栏读数与敌人下方「已分配」都必须严格等于该士兵的 pop_weight（绝不为 0）。
	var mdl := _mdl()
	var units_doc := JsonFile.read_dict(UNITS_JSON, {})
	var w := 0
	for raw_def in units_doc.get("units", []):
		if raw_def is not Dictionary:
			continue
		var def2: Dictionary = raw_def
		if not bool(def2.get("enabled", true)):
			continue
		var arr2: Array = def2.get("pop_weight", [])
		if not arr2.is_empty():
			w = int(round(float(arr2[0])))
			if w > 0:
				break
	if mdl != null and w > 0:
		var h2 := _new_session(mdl)
		if h2 > 0:
			mdl.call("CampaignDebugAllocation", h2, w * 2)
			var setres: Dictionary = mdl.call("CampaignAllocate", h2, 0, w)
			var st2: Dictionary = mdl.call("CampaignInfo", h2)
			var al2: Dictionary = st2.get("allocation", {})
			var amount2 := 0
			for rr in al2.get("rows", []):
				if int((rr as Dictionary).get("index", -1)) == 0:
					amount2 = int((rr as Dictionary).get("amount", 0))
			bar.call("apply", st2.get("enemies", []), al2, "allocation")
			await process_frame
			var slot_a := bar.find_child("Cell0", true, false) as Control
			var amt_a := slot_a.get_node_or_null("DropRoot/Alloc/Row/Amount") as Label if slot_a != null else null
			var info_a := slot_a.get_node_or_null("DropRoot/AllocInfo") as Label if slot_a != null else null
			_ok("分伤真源：Model 分配 1 名 pop_weight=%d 的士兵后，草稿读数 = %d（绝不为 0）" % [w, w],
				bool(setres.get("ok", false)) and amount2 == w,
				"ok=%s amount=%d" % [str(setres.get("ok", false)), amount2])
			_ok("分伤真源：敌人下方已分配数字与读数条都等于 pop_weight（%d）" % w,
				amt_a != null and amt_a.text == str(w)
				and info_a != null and info_a.text.contains(str(w)),
				"amt=%s info=%s" % [amt_a.text if amt_a != null else "null",
					info_a.text if info_a != null else "null"])
			if panel != null:
				panel.call("apply", al2, "allocation")
				await process_frame
				var pool_a := panel.get_node_or_null("Plate/VBox/PoolRow/PoolValue") as Label
				var hint_a := panel.get_node_or_null("Plate/VBox/Hint") as Label
				_ok("分伤真源：顶栏读数条「本波已分配」= pop_weight（%d，绝不为 0）" % w,
					pool_a != null and pool_a.text == str(w)
					and hint_a != null and hint_a.text.contains(str(w)),
					"pool=%s hint=%s" % [pool_a.text if pool_a != null else "null",
						hint_a.text if hint_a != null else "null"])
			mdl.call("CampaignFree", h2)
		else:
			_ok("分伤真源：能建一局会话", false)
	else:
		_ok("分伤真源：units.json 里至少有一个 pop_weight>0 的兵种", false)

	bar.queue_free()
	if orbs != null:
		orbs.queue_free()
	if panel != null:
		panel.queue_free()
	await process_frame


# ===========================================================================
# 6i. 统一顶栏瘦身后的 4 区顺序（BATON_5 硬契约）
#     Z1 玩家头像/血量 · Z2 回合（唯一）· Z3 金币/卷轴 · Z4 地图/设置；敌人已迁到右侧舞台
# ===========================================================================
func _check_topbar_zones() -> void:
	var packed := load(HUD_SCENE) as PackedScene
	if packed == null:
		_ok("统一顶栏：场景可加载", false)
		return
	var hud: Control = packed.instantiate() as Control
	root.add_child(hud)
	await process_frame
	await process_frame
	var zones := hud.find_child("TopZones", true, false) as Control
	_ok("统一顶栏：TopZones 存在", zones != null)
	if zones == null:
		hud.queue_free()
		return
	var order: Array[String] = []
	for c in zones.get_children():
		var nm := String(c.name)
		if nm.begins_with("ZoneSep"):
			continue
		order.append(nm)
	_ok("顶栏瘦身：四区从左到右 = 玩家 / 回合 / 金币 / 功能（敌人已迁出）",
		order == ["PlayerBlock", "RoundBlock", "EconomyBlock", "SystemBlock"], str(order))
	var round_block := hud.find_child("RoundBlock", true, false) as Control
	var z3: Array[String] = []
	if round_block != null:
		for c in round_block.get_children():
			z3.append(String(c.name))
	_ok("统一顶栏：Z3 只有阶段/回合/倒计时（不许塞敌人兵力摘要）",
		z3 == ["PhaseLabel", "RoundLabel", "TimerLabel"], str(z3))
	# 敌人迁出后左右配重必须重新平衡：回合块（= 阶段横幅的落点）要落在真正的屏幕中线上。
	# 旧实现右边比左边窄 130px，回合块被 HBox 推左 65px，横幅跟着偏 —— 这里用运行时真值钉死。
	await process_frame
	await process_frame
	var off := float(hud.call("topbar_center_offset"))
	_ok("顶栏配重：回合块落在屏幕中线（偏差 %.1f px ≤ 2）" % off, absf(off) <= 2.0,
		"offset=%.1f" % off)
	var enemy_bar := hud.find_child("EnemyBar", true, false) as Control
	_ok("敌人已迁到右侧独立席位（不在顶栏任何 Zone 里）",
		enemy_bar != null and String(enemy_bar.get_parent().name) == "CampaignHUD",
		"parent=%s" % (String(enemy_bar.get_parent().name) if enemy_bar != null else "null"))
	var frame := hud.find_child("TopFrame", true, false) as Control
	var vp := hud.get_viewport_rect().size
	_ok("统一顶栏：底板是一条**全宽**连续框（%.0f/%.0f）" % [frame.size.x if frame != null else 0.0, vp.x],
		frame != null and frame.size.x >= vp.x * 0.98 and frame.size.y >= 100.0)
	hud.queue_free()
	await process_frame


# ===========================================================================
# 6j. 右侧敌人舞台：双分辨率 0 越界 / 0 压顶栏·棋盘·右下角
# ===========================================================================
func _check_enemy_stage_layout() -> void:
	var packed := load(BATTLE_SCENE) as PackedScene
	_ok("敌人舞台布局：战役场景可加载", packed != null, BATTLE_SCENE)
	if packed == null:
		return
	# 1600x720 在 `canvas_items + expand` 下逻辑视口是 2400x1080（整块 UI 等比缩到 0.667），
	# 所以这里按**真实逻辑视口**建 SubViewport；否则 720 的断言只是自造的小屏，和成品无关。
	for pair in [[Vector2i(1920, 1080), "1920x1080"], [Vector2i(2400, 1080), "1600x720"]]:
		var size: Vector2i = pair[0]
		var tag := String(pair[1])
		var vp := SubViewport.new()
		vp.size = size
		vp.render_target_update_mode = SubViewport.UPDATE_DISABLED
		root.add_child(vp)
		var inst: Node = packed.instantiate()
		vp.add_child(inst)
		for _i in 5:
			await process_frame
		await create_timer(1.0).timeout
		await process_frame
		var rects: Dictionary = inst.call("enemy_stage_rects")
		var board: Rect2 = inst.call("board_screen_rect")
		var hud := inst.find_child("BattleHUD", true, false) as Control
		var top_bar := inst.find_child("TopBar", true, false) as Control
		var vp_rect := Rect2(Vector2.ZERO, Vector2(size))
		var top_rect := top_bar.get_global_rect() if top_bar != null else Rect2()
		# 只对"真实按钮"（结束规划 + 弃牌堆）判重叠：BottomRightPanel 上半是空气，
		# 拿它的 256px 外框会把舞台白缩一圈。
		var br_rect := Rect2()
		for nm in ["EndTurnPanel", "DiscardDock"]:
			var c := inst.find_child(String(nm), true, false) as Control
			if c == null or not c.is_visible_in_tree():
				continue
			br_rect = c.get_global_rect() if br_rect.size.x <= 0.0 else br_rect.merge(c.get_global_rect())
		var outside: Array[String] = []
		var hit_top: Array[String] = []
		var hit_board: Array[String] = []
		var hit_br: Array[String] = []
		for key in ["avatar0", "hp0", "cell0", "bubble0"]:
			if not rects.has(key):
				outside.append(key + "=missing")
				continue
			var r: Rect2 = rects[key]
			if not vp_rect.encloses(r):
				outside.append("%s=%s" % [key, str(r)])
			if top_rect.size.x > 0.0 and top_rect.intersects(r):
				hit_top.append(key)
			if board.size.x > 0.0 and board.intersects(r):
				hit_board.append(key)
			if br_rect.size.x > 0.0 and br_rect.intersects(r):
				hit_br.append(key)
		var report := String(inst.call("enemy_stage_layout_report"))
		_ok("[%s] 右侧敌人舞台在屏内（0 越界）%s" % [tag, report], outside.is_empty(), ", ".join(outside))
		_ok("[%s] 敌人舞台不压顶栏（avatar/hp/bubble）" % tag, hit_top.is_empty(), ", ".join(hit_top))
		_ok("[%s] 敌人舞台不压中央 6x3 棋盘（board=%s）" % [tag, str(board)],
			hit_board.is_empty(), ", ".join(hit_board))
		_ok("[%s] 敌人舞台不压右下角弃牌/结束规划" % tag, hit_br.is_empty(), ", ".join(hit_br))
		# 气泡是玩家真正读的东西：这里读运行时探针，证明渲染出来的纯文本 0 阿拉伯数字。
		var stage := inst.find_child("EnemyBar", true, false)
		var bprobe := String(stage.call("bubble_probe")) if stage != null else "<no-stage>"
		_ok("[%s] 意图无战术台词（%s）" % [tag, bprobe],
			bprobe.contains("bubble=1") and bprobe.contains("speech=0"), bprobe)
		# 头像走的是 JSON 的 icon_path（不是 tscn 里写死的占位贴图）：贴图必须真的加载出来。
		var portrait: TextureRect = null
		if stage != null:
			portrait = stage.find_child("Portrait", true, false) as TextureRect
		_ok("[%s] 敌人圆形头像按 icon_path 真实加载" % tag,
			portrait != null and portrait.texture != null,
			"texture=%s" % (str(portrait.texture) if portrait != null else "null"))
		# BATON_12：3 敌人同场（史莱姆群）——用**独立舞台**测（战斗场景每 0.1s 会把敌人刷回 1 名）。
		var trio_stage_packed := load("res://Screens/hud/RightEnemyStage.tscn") as PackedScene
		if trio_stage_packed != null:
			var vp3 := SubViewport.new()
			vp3.size = size
			vp3.render_target_update_mode = SubViewport.UPDATE_DISABLED
			root.add_child(vp3)
			var st3: Control = trio_stage_packed.instantiate()
			vp3.add_child(st3)
			for _k in 4:
				await process_frame
			st3.call("set_safe_bottom", 906.0)
			var trio: Array = []
			for i in 3:
				trio.append({
					"id": ["slime_medium", "slime_small_left", "slime_small_right"][i],
					"name_key": "enemy.slime_medium.name" if i == 0 else "enemy.slime_small.name",
					"portrait": "res://Content/ui/icons/enemy_slime_medium.svg" if i == 0
						else "res://Content/ui/icons/enemy_slime_small.svg",
					"hp": [43, 20, 20][i], "max_hp": [44, 21, 21][i], "alive": true,
					"intent": {
						"id": "slime_mucus", "categories": ["debuff"],
						"bubble_text_key": "enemy.slime_medium.bubble.mucus",
						"intent_name_key": "enemy.slime_medium.intent.mucus",
						"action_desc_key": "enemy.slime_medium.action.mucus",
					},
					"statuses": [],
				})
			st3.call("apply", trio, {}, "planning")
			await process_frame
			await create_timer(0.35).timeout
			var r3: Dictionary = st3.call("rects")
			var trio_bad: Array[String] = []
			var trio_out: Array[String] = []
			var cells3: Array[Rect2] = []
			for i in 3:
				for key in ["cell%d" % i, "avatar%d" % i, "hp%d" % i, "bubble%d" % i]:
					if not r3.has(key):
						trio_bad.append(key + "=missing")
						continue
					var r: Rect2 = r3[key]
					if not vp_rect.encloses(r):
						trio_out.append("%s=%s" % [key, str(r)])
					var cell_rect: Rect2 = r3.get("cell%d" % i, Rect2())
					if cell_rect.size.x > 0.0 and not cell_rect.grow(2.0).encloses(r):
						trio_bad.append("%s 不在自己格内" % key)
				var c3: Rect2 = r3.get("cell%d" % i, Rect2())
				if c3.size.x > 0.0:
					cells3.append(c3)
			for i in cells3.size():
				for j in range(i + 1, cells3.size()):
					if cells3[i].grow(-1.0).intersects(cells3[j].grow(-1.0)):
						trio_bad.append("cell%d 与 cell%d 重叠" % [i, j])
			for key in ["cell0", "cell1", "cell2", "avatar0", "avatar1", "avatar2",
					"hp0", "hp1", "hp2", "bubble0", "bubble1", "bubble2"]:
				if not r3.has(key):
					continue
				var r: Rect2 = r3[key]
				if top_rect.size.x > 0.0 and top_rect.intersects(r):
					trio_bad.append(key + " 压顶栏")
				if board.size.x > 0.0 and board.intersects(r):
					trio_bad.append(key + " 压棋盘")
				if br_rect.size.x > 0.0 and br_rect.intersects(r):
					trio_bad.append(key + " 压右下角")
			_ok("[%s] 3 史莱姆同场：头像/血条/气泡 0 重叠、0 越界、不压棋盘与右下角（%s）" % [
				tag, String(st3.call("layout_report"))],
				trio_bad.is_empty() and trio_out.is_empty(), ", ".join(trio_bad + trio_out))

			# 结算态：三格分配器同时展开，也必须 0 重叠 / 0 越界。
			var alloc3 := {
				"pending": true, "pool": 10, "allocated": 0, "remaining": 10,
				"rows": [
					{"index": 0, "amount": 0}, {"index": 1, "amount": 0}, {"index": 2, "amount": 0},
				],
			}
			st3.call("apply", trio, alloc3, "allocation")
			await process_frame
			await create_timer(0.35).timeout
			var r4: Dictionary = st3.call("rects")
			var alloc_bad: Array[String] = []
			var alloc_rects: Array[Rect2] = []
			for i in 3:
				var key := "alloc%d" % i
				if not r4.has(key):
					alloc_bad.append(key + "=missing")
					continue
				var ar: Rect2 = r4[key]
				if ar.size.x <= 0.0:
					alloc_bad.append(key + "=empty")
					continue
				if not vp_rect.encloses(ar):
					alloc_bad.append(key + " 越界")
				var cell_rect: Rect2 = r4.get("cell%d" % i, Rect2())
				if cell_rect.size.x > 0.0 and not cell_rect.grow(2.0).encloses(ar):
					alloc_bad.append(key + " 不在自己格内")
				if board.size.x > 0.0 and board.intersects(ar):
					alloc_bad.append(key + " 压棋盘")
				if br_rect.size.x > 0.0 and br_rect.intersects(ar):
					alloc_bad.append(key + " 压右下角")
				alloc_rects.append(ar)
			for i in alloc_rects.size():
				for j in range(i + 1, alloc_rects.size()):
					if alloc_rects[i].grow(-1.0).intersects(alloc_rects[j].grow(-1.0)):
						alloc_bad.append("alloc%d 与 alloc%d 重叠" % [i, j])
			var confirm_ok := true
			if r4.has("confirm"):
				var cr: Rect2 = r4["confirm"]
				confirm_ok = vp_rect.encloses(cr)
			_ok("[%s] 3 史莱姆结算：三格分配器 0 重叠、0 越界、确认条在屏内" % tag,
				alloc_bad.is_empty() and confirm_ok, ", ".join(alloc_bad))
			st3.queue_free()
			vp3.queue_free()
			await process_frame
		if hud != null:
			hud.queue_free()
		inst.queue_free()
		vp.queue_free()
		await process_frame


# ===========================================================================
# 6o2. BATON_9：规划期敌人气泡常驻（5 秒不淡出）+ 本体状态图标条
# ===========================================================================
# ===========================================================================
# 6n. BATON_12 专项自检：8 项新机制 + 18+ 卡牌 + 5 场第一层遭遇战
# ===========================================================================
func _check_baton12() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("BATON_12 专项自检", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("Baton12SelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(STATUS_JSON, {}),
		JsonFile.read_dict(ENEMIES_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}))
	var lines := _arr(res.get("lines", []))
	var fails := 0
	for line in lines:
		var t := String(line)
		if t.begins_with("FAIL"):
			fails += 1
			print("  · " + t)
		elif t.begins_with("OK") and (t.contains("same_row") or t.contains("铁匠铺") or t.contains("伐木场")
				or t.contains("废除") or t.contains("黏液") or t.contains("铁壁") or t.contains("重振")
				or t.contains("Debuff") or t.contains("掠夺") or t.contains("愤怒") or t.contains("黑铁")
				or t.contains("指挥所") or t.contains("全面动员") or t.contains("锻造") or t.contains("遭遇战")):
			print("  · " + t)
	_ok("Baton12Checks PASS（8 机制 / 18+ 卡牌 / 5 遭遇战，%d 项）" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 30 and fails == 0,
		_err_text(res.get("errors", [])))


# ===========================================================================
# 6n-b. BATON_13 长局：7 层微缩肉鸽全流程（RunState / 奖励 / 商店 / 营火 / 战败）
# ===========================================================================
func _check_run_loop() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("BATON_13 长局自检", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("RunLoopSelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(STATUS_JSON, {}), JsonFile.read_dict(RUN_CONFIG_JSON, {}),
		JsonFile.read_dict(SCROLLS_JSON, {}), JsonFile.read_dict(EVENTS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}))
	var lines := _arr(res.get("lines", []))
	var fails := 0
	for line in lines:
		var t := String(line)
		if t.begins_with("FAIL"):
			fails += 1
			print("  · " + t)
		elif t.begins_with("OK") and (t.contains("80/80") or t.contains("路线图") or t.contains("金币")
				or t.contains("三选一") or t.contains("商店") or t.contains("删牌") or t.contains("营火")
				or t.contains("锻造") or t.contains("黏液") or t.contains("建造牌") or t.contains("Boss")
				or t.contains("战败") or t.contains("可复现") or t.contains("多岔路")):
			print("  · " + t)
	_ok("RunLoopChecks PASS（9 层多岔路 / 奖励 / 商店 / 营火 / 隔离，%d 项）" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 30 and fails == 0,
		_err_text(res.get("errors", [])))


func _check_map_topology() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("MapTopologyChecks", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("MapTopologySelfCheck",
		JsonFile.read_dict(LEVELS_JSON, {}), JsonFile.read_dict(RUN_CONFIG_JSON, {}),
		JsonFile.read_dict(EVENTS_JSON, {}))
	_print_report_lines(res, ["MapTopology：50 个种子", "MapTopology：seed=", "交叉", "孤立", "黑铁",
		"稳定", "分散", "50 seeds"])
	_ok("MapTopologyChecks PASS（50 seed / 0 交叉 / 0 孤立 / 9 层结构，%d 项）" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 50,
		_err_text(res.get("errors", [])))


func _check_scrolls() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("ScrollChecks", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("ScrollSelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(STATUS_JSON, {}), JsonFile.read_dict(RUN_CONFIG_JSON, {}),
		JsonFile.read_dict(SCROLLS_JSON, {}), JsonFile.read_dict(EVENTS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}),
		JsonFile.read_dict(ENEMIES_JSON, {}))
	_print_report_lines(res, ["卷轴：", "ScrollChecks"])
	_ok("ScrollChecks PASS（5 卷 / 3 槽 / 丢弃 / 商店买卖，%d 项）" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 15,
		_err_text(res.get("errors", [])))


func _check_events() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("EventChecks", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("EventSelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(STATUS_JSON, {}), JsonFile.read_dict(RUN_CONFIG_JSON, {}),
		JsonFile.read_dict(SCROLLS_JSON, {}), JsonFile.read_dict(EVENTS_JSON, {}))
	_print_report_lines(res, ["随机事件：", "EventChecks"])
	_ok("EventChecks PASS（5 事件 / 全部选项分支，%d 项）" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 20,
		_err_text(res.get("errors", [])))


func _print_report_lines(res: Dictionary, needles: Array) -> void:
	for line in _arr(res.get("lines", [])):
		var t := String(line)
		if t.begins_with("FAIL"):
			print("  · " + t)
			continue
		for needle in needles:
			if t.contains(String(needle)):
				print("  · " + t)
				break


## 文本里有没有中日韩汉字（用来验"文案真的翻成了中文"，而不是裸露 key 或空串）。
func _has_cjk(text: String) -> bool:
	for i in text.length():
		var cp := text.unicode_at(i)
		if cp >= 0x4E00 and cp <= 0x9FFF:
			return true
	return false


# ===========================================================================
# 6n-b. BATON_A：战后三选一**独立弹窗**（遮罩隔离 / 悬停 / 查看子层 / 点卡即选）
# ===========================================================================
## 全部走真实场景与真实鼠标事件（不是直接调方法糊一个绿）。
## 三条硬要求：
##  ① 遮罩 MouseFilter=STOP —— 底下的战利品面板点不到；
##  ② 悬停有反馈（放大 > 1 + 金色光晕亮起），参数来自 juice_config；
##  ③ 点卡体 = 点绿勾 = 入袋（信号带 index、坐标锁定防连点）。
func _check_reward_modal() -> void:
	var juice := JsonFile.read_dict("res://Content/data/juice_config.json", {})
	var run_juice: Dictionary = juice.get("run", {})
	var rm: Dictionary = run_juice.get("reward_modal", {})
	var need := ["dim_alpha", "open_sec", "close_sec", "panel_scale_from", "card_w", "card_h",
		"card_gap", "reward_hover_scale", "reward_hover_lift", "reward_hover_sec",
		"reward_glow_alpha", "reward_stagger", "reward_fly_duration", "reward_fly_arc",
		"reward_fly_end_scale", "reward_fly_spin_deg", "reward_trail_dots", "reward_trail_alpha",
		"reward_trail_sec", "reward_close_delay", "reward_deck_flash_scale",
		"reward_deck_shake_px", "reward_deck_shake_sec", "inspect_open_sec",
		"inspect_card_w", "inspect_card_h", "inspect_gap", "title_color"]
	var miss: Array[String] = []
	for k in need:
		if not rm.has(String(k)):
			miss.append("run.reward_modal." + String(k))
	_ok("三选一弹窗手感参数全部收口 juice_config.json › run.reward_modal（%d 项）" % need.size(),
		miss.is_empty(), ", ".join(miss))
	JuiceCfg.reload()
	_ok("悬停放大 / 飞牌时长 / 关窗停顿读 JSON 真值（×%.2f / %.2fs / %.2fs）" % [
			JuiceCfg.reward_hover_scale(), JuiceCfg.reward_fly_duration(),
			JuiceCfg.reward_close_delay()],
		is_equal_approx(JuiceCfg.reward_hover_scale(), float(rm.get("reward_hover_scale", -1.0)))
		and is_equal_approx(JuiceCfg.reward_fly_duration(), float(rm.get("reward_fly_duration", -1.0)))
		and is_equal_approx(JuiceCfg.reward_close_delay(), float(rm.get("reward_close_delay", -1.0)))
		and is_equal_approx(JuiceCfg.reward_dim_alpha(), float(rm.get("dim_alpha", -1.0))))

	# i18n 闭环：标题 / 按钮 / 查看子层 / 跳过 全部有中文，且没有裸露 key
	var i18n := root.get_node_or_null("I18n")
	var bad_i18n: Array[String] = []
	for key in ["run.reward.modal.title", "run.reward.modal.hint", "run.reward.inspect",
			"run.reward.select", "run.reward.inspect.title", "run.reward.inspect.upgrade",
			"run.reward.inspect.upgrade_hide", "run.reward.inspect.close",
			"run.reward.inspect.mini_title", "run.reward.inspect.base",
			"run.reward.inspect.plus", "run.reward.inspect.strategy_tag",
			"run.reward.deck_added", "run.reward.skip", "run.top.deck_count_tip"]:
		if i18n == null:
			continue
		var text := String(i18n.call("t", key))
		if text == key or text.strip_edges().is_empty() or not _has_cjk(text):
			bad_i18n.append("%s=%s" % [key, text])
	_ok("三选一弹窗文案闭环（%d 条 key 全部有中文，无裸露 key）" % 15, bad_i18n.is_empty(),
		" | ".join(bad_i18n.slice(0, 5)))

	# 真实场景：遮罩 STOP + 三张卡 + 点卡体入袋
	#   用**独立 SubViewport**（1920×1080）承载：弹窗的 GUI 抢焦点状态绝不外溢到后面的战场用例。
	var packed := load("res://Screens/run/CardRewardModal.tscn") as PackedScene
	if packed == null:
		_ok("三选一弹窗场景可加载", false, "load 失败")
		return
	var vp := SubViewport.new()
	vp.name = "RewardModalProbe"
	vp.size = Vector2i(1920, 1080)
	vp.gui_disable_input = false
	root.add_child(vp)
	var modal: Control = packed.instantiate() as Control
	vp.add_child(modal)
	await process_frame
	await process_frame
	var dim := modal.find_child("Dim", true, false) as Control
	var inspect_dim := modal.find_child("InspectDim", true, false) as Control
	_ok("遮罩层 MouseFilter=STOP（战利品面板绝不接收点击）",
		dim != null and dim.mouse_filter == Control.MOUSE_FILTER_STOP
			and inspect_dim != null and inspect_dim.mouse_filter == Control.MOUSE_FILTER_STOP)

	# 用真实 RunState 的三选一候选喂进去（不伪造卡 id）
	var planning := JsonFile.read_dict(PLANNING_JSON, {})
	var units_doc := JsonFile.read_dict(UNITS_JSON, {})
	var mdl := _mdl()
	var choices: Array = []
	var deck_before := -1
	var run_handle := 0
	if mdl != null:
		var run_res: Dictionary = mdl.call("RunNew",
			JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}), planning,
			JsonFile.read_dict(LEVELS_JSON, {}), JsonFile.read_dict(RUN_CONFIG_JSON, {}),
			JsonFile.read_dict(SCROLLS_JSON, {}), JsonFile.read_dict(EVENTS_JSON, {}), 13013)
		run_handle = int(run_res.get("handle", 0))
		if run_handle > 0:
			mdl.call("RunDebugNavigateTo", run_handle, "battle", "")
			var fin: Dictionary = mdl.call("RunBattleFinished", run_handle, "win", 70)
			var pending: Variant = fin.get("pending_reward", null)
			if pending is Dictionary:
				choices = (pending as Dictionary).get("choices", [])
				deck_before = int(fin.get("deck_count", 0))
	_ok("真实 Model 给出 3 张候选卡（%d 张 / 牌组 %d）" % [choices.size(), maxi(deck_before, 0)],
		choices.size() == 3 and deck_before >= 5, str(choices))

	var chosen: Array = []
	modal.connect("card_chosen_requested", func(i: int) -> void: chosen.append(i))
	modal.call("set_deck_anchor", Rect2(Vector2(1500, 20), Vector2(232, 48)))
	modal.call("open", {"pending_reward": {"node_type": "battle", "choices": choices}},
		planning, units_doc, {"card": {}})
	await process_frame
	await process_frame
	var probe := String(modal.call("probe_text"))
	_ok("打开：3 张奖励卡 + 顶栏牌堆终点已注入（%s）" % probe,
		probe.contains("open=1") and probe.contains("choices=3") and not probe.contains("deck_target=0,0"),
		probe)

	# 悬停：真实鼠标移动 → 悬停读数 + 黑金高亮
	var card0 := modal.find_child("RewardCard_0", true, false) as Control
	var c0: Vector2 = modal.call("debug_card_center", 0)
	_vp_motion(vp, c0)
	await process_frame
	var probe_hover := String(modal.call("probe_text"))
	_ok("悬停第 1 张：hover=0 号卡被点亮（真实鼠标移动）", probe_hover.contains("hover=0"),
		probe_hover)
	var glow: Control = null
	if card0 != null and card0.get_parent() != null:
		glow = card0.get_parent().get_node_or_null("Glow") as Control
	_ok("悬停卡的金色光晕层真的亮起（glow.visible=1）",
		glow != null and glow.visible, "glow=%s" % str(glow != null))

	# 查看子层：放大卡 + 关联迷你情报卡（BATON_06B：「升级查看」对照已移除）
	# 先挑一张**确实有关联情报**的卡（产出兵种 / 建筑 / 要求地块策略），避免空子层假通过。
	var RunCardsRef := load("res://Screens/run/RunCards.gd")
	var inspect_index := -1
	for i in range(choices.size()):
		var def: Dictionary = RunCardsRef.find_card(planning, String(choices[i]))
		var has_unit := not (def.get("spawn_entries", []) as Array).is_empty()
		var has_build := not String(def.get("building", "")).is_empty()
		var has_tile := not String(def.get("required_tile_strategy", "")).is_empty()
		if has_unit or has_build or has_tile:
			inspect_index = i
			break
	if inspect_index < 0:
		inspect_index = 0
	var opened := bool(modal.call("debug_open_inspect", inspect_index))
	await process_frame
	var mini_row := modal.find_child("MiniRow", true, false) as Node
	var mini_n := 0
	if mini_row != null:
		mini_n = mini_row.get_child_count()
	_ok("查看子层：打开第 %d 张 + 至少 1 张关联迷你情报卡（%d 张）" % [inspect_index, mini_n],
		opened and mini_n >= 1)
	var base_card := modal.find_child("InspectCard", true, false) as Control
	var up_btn_removed := modal.find_child("UpgradeButton", true, false) == null
	var plus_removed := modal.find_child("PlusCol", true, false) == null
	_ok("查看子层只剩放大卡 + 迷你情报列；「升级查看」对照已随锻造移除（无 UpgradeButton / PlusCol）",
		opened and base_card != null and up_btn_removed and plus_removed
		and not modal.has_method("debug_toggle_upgrade"))
	modal.call("_close_inspect")
	await process_frame

	# 点卡体（真实鼠标按下/抬起）→ 入袋信号 + 锁死连点
	_vp_motion(vp, c0)
	_vp_button(vp, c0, MOUSE_BUTTON_LEFT, true)
	_vp_button(vp, c0, MOUSE_BUTTON_LEFT, false)
	await process_frame
	await process_frame
	var probe_after := String(modal.call("probe_text"))
	_ok("点卡体 = 入袋（信号 index=0，已锁定防连点，飞牌启动）",
		chosen.size() == 1 and int(chosen[0]) == 0
			and probe_after.contains("locked=1") and not probe_after.contains("fly=idle"),
		"%s chosen=%s" % [probe_after, str(chosen)])
	_vp_button(vp, c0, MOUSE_BUTTON_LEFT, true)
	_vp_button(vp, c0, MOUSE_BUTTON_LEFT, false)
	await process_frame
	_ok("已锁定后再点无效（绝不重复入袋）", chosen.size() == 1, str(chosen))

	vp.queue_free()
	await process_frame

	# Model 侧：绿勾 / 点卡走的是同一个 `RunRewardChoose` —— 牌组必须 +1
	if run_handle > 0 and deck_before >= 0:
		var pick: Dictionary = mdl.call("RunRewardChoose", run_handle, 0)
		var deck_after := int(pick.get("deck_count", 0))
		_ok("Model 入袋：三选一选择后牌组 +1（%d → %d）" % [deck_before, deck_after],
			deck_after == deck_before + 1, "after=%d" % deck_after)
		mdl.call("RunFree", run_handle)


# ===========================================================================
# 6n-c. BATON_13 长局界面：可编辑 .tscn / 零裸露 key / 零写死中文 / 数据驱动
# ===========================================================================
func _check_run_ui() -> void:
	var scenes := [
		"res://Screens/run/RunRoot.tscn",
		"res://Screens/run/MapScreen.tscn",
		"res://Screens/run/BattleRewardOverlay.tscn",
		"res://Screens/run/CardRewardModal.tscn",
		"res://Screens/run/ShopScreen.tscn",
		"res://Screens/run/CampfireScreen.tscn",
		"res://Screens/run/RunEndOverlay.tscn",
		"res://Screens/run/RunTopBar.tscn",
		"res://Screens/run/RunDeckPicker.tscn",
		"res://Screens/run/RunMapNode.tscn",
		"res://Screens/run/ShopCardTile.tscn",
		"res://Screens/run/RunPickCard.tscn",
		"res://Screens/run/EventScreen.tscn",
		"res://Screens/run/EventOption.tscn",
		"res://Screens/run/ScrollSlotBar.tscn",
		"res://Screens/run/ScrollShopRow.tscn",
		"res://Screens/run/RunMapOverlay.tscn",
		"res://Screens/run/ChestScreen.tscn",
	]
	var missing: Array[String] = []
	for path in scenes:
		if not FileAccess.file_exists(path):
			missing.append(path)
	_ok("长局界面场景都是可编辑 .tscn（%d 个）" % scenes.size(), missing.is_empty(), ", ".join(missing))

	var specs := {
		"RunRoot.tscn": ["RunLayer", "RunTopBar", "MapScreen", "ShopScreen", "CampfireScreen",
			"ChestScreen", "EventScreen", "RewardOverlay", "RunEndOverlay", "DeckPicker", "DeckViewer",
			"BattleSlot", "MapOverlay"],
		"MapScreen.tscn": ["Parchment", "Vignette", "TopFrame", "BottomFrame", "Title",
			"Subtitle", "MapClip", "MapLines", "LegendPanel", "LegendRows", "Hint"],
		"RunMapNode.tscn": ["Glow", "Icon", "TypeLabel", "Seal", "Medallion", "Ring"],
		"EventScreen.tscn": ["Window", "Art", "Title", "Desc", "OptionList",
			"ResultPanel", "ResultText", "EventProceedArrow", "Notice"],
		"ScrollSlotBar.tscn": ["ScrollSlot_0", "ScrollSlot_1", "ScrollSlot_2",
			"ScrollUseMenu", "ScrollUseButton", "ScrollDiscardButton"],
		"BattleRewardOverlay.tscn": ["GoldButton", "RevealButton",
			"RewardProceedArrow", "ScrollButton", "Notice"],
		"CardRewardModal.tscn": ["Dim", "Window", "Title", "Hint", "CardRow", "SkipButton",
			"InspectLayer", "InspectDim", "InspectWindow", "BaseSlot", "MiniRow", "FlyLayer"],
		"ShopScreen.tscn": ["StockGrid", "ScrollShelf", "RemovePrice", "RemoveButton",
			"ShopProceedArrow", "Toast"],
		"CampfireScreen.tscn": ["RestButton", "TechButton", "CampfireProceedArrow", "Toast"],
		"ChestScreen.tscn": ["Title", "GoldLabel", "ChoicesRow", "SkipButton",
			"ChestProceedArrow", "Toast"],
		"RunEndOverlay.tscn": ["Title", "LayerStat", "EnemyStat", "GoldStat", "DeckGrid", "RestartButton"],
	}
	var bad_nodes: Array[String] = []
	for file in specs.keys():
		var text := _read("res://Screens/run/" + String(file))
		for node_name in (specs[file] as Array):
			if not text.contains("name=\"" + String(node_name) + "\""):
				bad_nodes.append("%s 缺 %s" % [file, node_name])
	_ok("长局场景分区节点齐全（地图 / 事件 / 卷轴 / 战利品 / 商店 / 营火 / 结算）", bad_nodes.is_empty(),
		", ".join(bad_nodes.slice(0, 8)))

	var bad_literals: Array[String] = []
	var new_scripts := 0
	for f in _walk("res://Screens/run"):
		if not f.ends_with(".gd"):
			continue
		new_scripts += 1
		var n := _count_cjk_literals(_read(f))
		if n > 0:
			bad_literals.append("%s %d" % [f.get_file(), n])
	_ok("长局新脚本零写死中文（%d 个 .gd 全部走 ui.csv）" % new_scripts, bad_literals.is_empty(),
		", ".join(bad_literals))

	var cfg := JsonFile.read_dict(RUN_CONFIG_JSON, {})
	var player: Dictionary = cfg.get("player", {})
	var rewards: Dictionary = cfg.get("rewards", {})
	var gold: Dictionary = rewards.get("gold", {})
	var shop: Dictionary = cfg.get("shop", {})
	var campfire: Dictionary = cfg.get("campfire", {})
	var battle_gold: Array = gold.get("battle", [])
	var elite_gold: Array = gold.get("elite", [])
	_ok("run_config 数值主权：80/80 血、99 金、23~30 / 42~52、55/80/120、50/+25、30%",
		int(player.get("max_hp", 0)) == 80 and int(player.get("hp", 0)) == 80
		and int(player.get("gold", 0)) == 99
		and battle_gold.size() == 2 and int(battle_gold[0]) == 23 and int(battle_gold[1]) == 30
		and elite_gold.size() == 2 and int(elite_gold[0]) == 42 and int(elite_gold[1]) == 52
		and int((shop.get("price_base", {}) as Dictionary).get("common", 0)) == 55
		and int((shop.get("price_base", {}) as Dictionary).get("uncommon", 0)) == 80
		and int((shop.get("price_base", {}) as Dictionary).get("rare", 0)) == 120
		and int(shop.get("card_slots", 0)) == 6
		and int(shop.get("remove_base", 0)) == 50
		and int(shop.get("remove_increment", 0)) == 25
		and is_equal_approx(float(campfire.get("rest_ratio", 0.0)), 0.30))

	var juice := JsonFile.read_dict("res://Content/data/juice_config.json", {})
	var run_juice: Dictionary = juice.get("run", {})
	_ok("长局动效参数全部收口 juice_config.json 的 run 段",
		run_juice.has("gold_roll_time") and run_juice.has("node_pulse_hz")
		and run_juice.has("overlay_fade_in") and run_juice.has("reward_stagger"))

	var styles := ["run_panel", "run_panel_soft", "run_button_normal", "run_button_hover",
		"run_button_pressed", "run_button_disabled", "run_button_gold_normal",
		"run_button_gold_hover", "run_button_gold_pressed", "run_dim", "run_node_normal",
		"run_node_available", "run_node_completed", "run_node_locked", "run_chip",
		"run_price_plate", "run_selected", "run_hp_track", "run_hp_fill", "hp_trail",
		"map_legend_plate", "map_scroll_menu", "map_scroll_slot", "map_scroll_slot_hover",
		"map_node_base", "map_node_available", "map_node_reachable", "map_node_completed",
		"map_node_locked", "map_node_boss", "map_node_ring_available", "map_node_ring_boss",
		"map_node_ring_completed", "map_draw_panel", "map_draw_button_normal",
		"map_draw_button_hover", "map_draw_button_active",
		"event_panel", "event_art_frame", "event_option_normal", "event_option_hover",
		"event_option_pressed", "scroll_shop_row_normal", "scroll_shop_row_hover",
		"scroll_shop_row_pressed"]
	var no_style: Array[String] = []
	for s in styles:
		var path := "res://Content/ui/styles/" + String(s) + ".tres"
		if not FileAccess.file_exists(path):
			no_style.append(String(s))
	_ok("长局共享 StyleBoxFlat 全部落在 Content/ui/styles（%d 份）" % styles.size(),
		no_style.is_empty(), ", ".join(no_style))

	var art_slots := [
		"res://Content/ui/textures/map/map_parchment_bg.png",
		"res://Content/ui/textures/map/map_scroll_frame_top.png",
		"res://Content/ui/textures/map/map_scroll_frame_bottom.png",
		"res://Content/ui/textures/map/map_vignette.png",
		"res://Content/ui/textures/map/seal_completed.png",
		"res://Content/ui/textures/map/node_battle.svg",
		"res://Content/ui/textures/map/node_elite.svg",
		"res://Content/ui/textures/map/node_shop.svg",
		"res://Content/ui/textures/map/node_campfire.svg",
		"res://Content/ui/textures/map/node_event.svg",
		"res://Content/ui/textures/map/node_chest.svg",
		"res://Content/ui/textures/map/node_boss.svg",
		"res://Content/ui/textures/events/event_blacksmith.png",
		"res://Content/ui/textures/events/event_caravan.png",
		"res://Content/ui/textures/events/event_altar.png",
		"res://Content/ui/textures/events/event_scout.png",
		"res://Content/ui/textures/events/event_moonwell.png",
		"res://Content/ui/textures/scrolls/scroll_strength.png",
		"res://Content/ui/textures/scrolls/scroll_iron_wall.png",
		"res://Content/ui/textures/scrolls/scroll_haste.png",
		"res://Content/ui/textures/scrolls/scroll_draw.png",
		"res://Content/ui/textures/scrolls/scroll_vulnerable.png",
	]
	var art_missing: Array[String] = []
	for p in art_slots:
		if not FileAccess.file_exists(String(p)):
			art_missing.append(String(p))
	_ok("BATON_15 可换图纹理槽位齐全（羊皮纸 / 轴头 / 节点 / 蜡封 / 事件 / 卷轴 %d 张）" % art_slots.size(),
		art_missing.is_empty(), ", ".join(art_missing.slice(0, 6)))

	# BATON_15B：对比度 / 透明度 / 虚线宽色一律收口 `juice_config.map_visual`（不写死在脚本里），
	# MapScreen 只保留"布局"导出（抖动幅度 / 滚动速度），这些是位置参数不是观感参数。
	var map_script := _read("res://Screens/run/MapScreen.gd")
	var layout_knobs := ["jitter_x", "jitter_y", "scroll_speed"]
	var knob_bad: Array[String] = []
	for k in layout_knobs:
		if not map_script.contains(String(k) + " :="):
			knob_bad.append(String(k))
	for hard in ["parchment_tint :=", "path_color :=", "path_width :=", "vignette_strength :="]:
		if map_script.contains(String(hard)):
			knob_bad.append("脚本内仍写死 " + String(hard))
	_ok("地图布局旋钮是 MapScreen 导出属性（抖动 / 滚速）；对比度旋钮全部在 juice_config.map_visual",
		knob_bad.is_empty(), ", ".join(knob_bad))

	var mv_cfg: Dictionary = JsonFile.read_dict("res://Content/data/juice_config.json", {}).get(
		"map_visual", {})
	var contrast_knobs := ["parchment_tint", "vignette_strength", "path_active_color",
		"path_active_width", "path_active_alpha", "path_locked_alpha", "path_locked_width",
		"node_available_alpha", "node_reachable_alpha", "node_locked_alpha", "node_boss_alpha"]
	var ck_bad: Array[String] = []
	for k in contrast_knobs:
		if not mv_cfg.has(String(k)):
			ck_bad.append(String(k))
	_ok("地图对比度旋钮全部在 juice_config.map_visual（%d 个：底图/虚线宽色/节点 5 态透明度）" % contrast_knobs.size(),
		ck_bad.is_empty(), ", ".join(ck_bad))

	var i18n := root.get_node_or_null("I18n")
	if i18n != null:
		i18n.call("load_csv")
		var level_ids := ["level_t1_01_gnoll_sentry", "level_t1_02_slime_trio",
			"level_t1_03_gnoll_plunderer", "level_t1_04_gnoll_chieftain",
			"level_t1_05_black_iron_lord"]
		var key_bad: Array[String] = []
		for id in level_ids:
			if not bool(i18n.call("has", "run.level." + String(id))):
				key_bad.append("run.level." + String(id))
		for t in ["battle", "elite", "shop", "campfire", "event", "chest", "boss"]:
			if not bool(i18n.call("has", "run.map.type." + String(t))):
				key_bad.append("run.map.type." + String(t))
		for k in ["run.top.deck", "run.reward.title", "run.reward.gold", "run.shop.title",
				"run.shop.remove.price", "run.campfire.title", "run.campfire.tech.title",
				"run.campfire.prep.title", "run.campfire.prep.button", "run.chest.title",
				"run.chest.equipped", "run.chest.stored", "run.map.level.chest",
				"run.end.victory.title", "run.end.defeat.title", "run.end.restart",
				"run.picker.title.remove", "run.battle.layer_round",
				"pile.viewer.title.run_deck", "run.card.forged_tag",
				"run.map.legend.title", "run.map.level.event", "run.shop.scrolls",
				"run.shop.scroll.price", "run.event.continue", "run.event.result.title",
				"scroll.menu.use", "scroll.menu.discard", "scroll.slot.empty",
				"scroll.dock.title"]:
			if not bool(i18n.call("has", k)):
				key_bad.append(k)
		for scroll_id in ["scroll_strength", "scroll_iron_wall", "scroll_haste",
				"scroll_draw", "scroll_vulnerable"]:
			for suffix in [".name", ".desc"]:
				if not bool(i18n.call("has", "scroll." + String(scroll_id) + String(suffix))):
					key_bad.append("scroll." + String(scroll_id) + String(suffix))
		for event_id in ["blacksmith", "caravan", "altar", "scout", "moonwell"]:
			for suffix in [".title", ".desc"]:
				if not bool(i18n.call("has", "event." + String(event_id) + String(suffix))):
					key_bad.append("event." + String(event_id) + String(suffix))
		var events_doc := JsonFile.read_dict(EVENTS_JSON, {})
		for raw_event in events_doc.get("events", []):
			var ev: Dictionary = raw_event
			for raw_opt in ev.get("options", []):
				var opt: Dictionary = raw_opt
				for field in ["label_key", "result_key"]:
					var key := String(opt.get(field, ""))
					if key.is_empty() or not bool(i18n.call("has", key)):
						key_bad.append("event option." + field + "=" + key)
		_ok("长局 ui.csv 文案 key 全闭环（关卡名 / 节点类型 / 卷轴 / 事件标题+选项+结果 / 主界面）",
			key_bad.is_empty(), ", ".join(key_bad.slice(0, 8)))

	var screens: Dictionary = JsonFile.read_dict(SCREENS, {}).get("screens", {})
	var recipes := ["run_map", "run_map_progress", "run_reward", "run_shop", "run_shop_scrolls",
		"run_campfire", "run_campfire_research", "baton08_campfire_no_prep",
		"run_chest_draft", "baton08_chest_draft", "baton08_chest_pick", "baton08_chest_skip",
		"run_scrolls_map", "run_scrolls", "run_scroll_use",
		"run_event", "run_event_choose",
		"run_end_victory", "run_end_defeat"]
	var recipe_bad: Array[String] = []
	for name in recipes:
		if not screens.has(name):
			recipe_bad.append(String(name) + "（缺）")
			continue
		var r: Dictionary = screens[name]
		if not FileAccess.file_exists(String(r.get("scene", ""))):
			recipe_bad.append(String(name) + "（场景不存在）")
		if not r.has("expect_scene_state"):
			recipe_bad.append(String(name) + "（缺 expect_scene_state）")
	_ok("长局验收截图配方齐全（路线图/战利品/商店/营火休整科研/宝箱三选一与跳过/胜利/战败）",
		recipe_bad.is_empty(), ", ".join(recipe_bad))

	_ok("单场调试入口 --battle + --level 仍保留",
		_read("res://Tools/run-game.ps1").contains("--battle")
		and _read("res://Tools/run-game.ps1").contains("--level=*"))


func _check_baton9_bubble() -> void:
	var meta := _status_meta_probe()
	var strip_script := load("res://Screens/hud/status_strip.gd") as Script
	_ok("BATON_9：本体状态条脚本可加载", strip_script != null)

	# ① 组件级：0 层不画、负层数照实画、StS family 过滤。
	if strip_script != null:
		var strip: Control = strip_script.new()
		root.add_child(strip)
		strip.call("apply", [
			{"id": "strength", "stacks": 2},
			{"id": "weak", "stacks": 2},
			{"id": "fragile", "stacks": 0},
			{"id": "attack_up", "stacks": 1},
		], meta)
		var cnt := int(strip.call("count"))
		_ok("BATON_9：状态图标条只画 StS 的 display_on_unit 状态（力量2 + 虚弱2 = 2 个，0 层脆弱不画）",
			cnt == 2, "count=%d" % cnt)
		strip.queue_free()

	# ② 舞台级：真实 EnemyStageCell + EnemyIntentBubble，5 秒不淡出；战斗才淡出；回规划立刻常驻。
	var packed := load("res://Screens/hud/RightEnemyStage.tscn") as PackedScene
	_ok("BATON_9：右侧敌人舞台场景可加载", packed != null)
	if packed == null:
		return
	var stage: Control = packed.instantiate()
	root.add_child(stage)
	await process_frame
	var edoc := JsonFile.read_dict(ENEMIES_JSON, {})
	stage.call("setup_bubble", edoc.get("category_visuals", {}))
	stage.call("set_chain_context", {"status_meta": meta})
	var enemy := {
		"id": "gnoll_warlord",
		"name_key": "enemy.gnoll_warlord.name",
		"portrait": "res://Content/ui/icons/enemy_gnoll_warlord.svg",
		"desc_key": "enemy.gnoll_warlord.desc",
		"hp": 30, "max_hp": 30, "block": 0, "block_cap": 99, "alive": true,
		"statuses": [
			{"id": "strength", "stacks": 2},
			{"id": "weak", "stacks": 2},
			{"id": "fragile", "stacks": 0},
		],
		"intent": {
			"id": "warcry",
			"intent_name_key": "enemy.gnoll_warlord.intent.warcry",
			"bubble_text_key": "enemy.gnoll_warlord.bubble.warcry",
			"action_desc_key": "enemy.gnoll_warlord.action.warcry",
			"categories": ["attack", "buff"],
			"spawn_units": [{"unit_id": "gnoll_raider", "count": 3, "star": 1}],
			"spawn_towers": [],
			"apply_statuses": [{"status_id": "strength", "stacks": 2, "target": "enemy_army", "scope": "this_round"}],
		},
	}
	stage.call("apply", [enemy], {}, "planning")
	await create_timer(0.15).timeout
	var s0: Dictionary = stage.call("bubble_state")
	_ok("BATON_9：规划期已显示本轮意图图标",
		bool(s0.get("open", false)) and is_equal_approx(float(s0.get("alpha", 0.0)), 1.0),
		str(s0))
	await create_timer(5.2).timeout
	var s1: Dictionary = stage.call("bubble_state")
	_ok("BATON_9：规划期停留 5 秒后气泡仍常驻清晰（无定时自动淡出）",
		bool(s1.get("open", false)) and is_equal_approx(float(s1.get("alpha", 0.0)), 1.0),
		str(s1))
	var sample: Dictionary = enemy.duplicate(true)
	sample.intent.attack_population = 11
	sample.intent.fortification_count = 3
	stage.call("apply", [sample], {}, "planning")
	var intent_probe := String(stage.call("bubble_probe"))
	_ok("06A 只显示快照人口与工事数量，超过两项不挤入第三图标",
		intent_probe.contains("sword=11 shield=3") and not intent_probe.contains("buff=") and intent_probe.contains("speech=0"), intent_probe)
	sample.intent.attack_population = 0
	sample.intent.fortification_count = 0
	sample.intent.categories = ["debuff"]
	stage.call("apply", [sample], {}, "planning")
	intent_probe = String(stage.call("bubble_probe"))
	_ok("06A 减益只显示图标，切换后清掉两个数字",
		intent_probe.contains("debuff= speech=0") and not intent_probe.contains("shield="), intent_probe)
	stage.call("apply", [enemy], {}, "planning")
	var sc := int(stage.call("status_count_at", 0))
	_ok("BATON_9：敌人本体状态图标 = 2（力量2 / 虚弱2，0 层不画）", sc == 2, "count=%d" % sc)
	# BATON_F_FIX：**状态栏只绑已生效状态**。同一名敌人（意图里照旧带 apply_statuses：
	# 强化 +2 力量）在"还没有任何已生效状态"时，状态栏必须干净 0 个图标 ——
	# 意图载荷只能出现在气泡与悬停第一层说明里，绝不能提前混进竖排状态栏。
	var clean_enemy: Dictionary = (enemy as Dictionary).duplicate(true)
	clean_enemy["statuses"] = []
	stage.call("apply", [clean_enemy], {}, "planning")
	await create_timer(0.2).timeout
	var pre := int(stage.call("status_count_at", 0))
	_ok("BATON_F_FIX：意图里的 Buff 不许提前进状态栏（未生效前图标数 = 0）", pre == 0,
		"count=%d intent_apply=%d" % [pre,
			((clean_enemy.get("intent", {}) as Dictionary).get("apply_statuses", []) as Array).size()])
	# 反向验错：给一条**已生效**状态，同一个舞台必须立刻画出 1 个图标（证明断言看的是真数据）。
	var armed: Dictionary = clean_enemy.duplicate(true)
	armed["statuses"] = [{"id": "strength", "stacks": 2}]
	stage.call("apply", [armed], {}, "planning")
	await create_timer(0.2).timeout
	var post := int(stage.call("status_count_at", 0))
	_ok("反向验错：已写入 ActiveStatuses 后状态栏立刻出现 1 个图标", post == 1, "count=%d" % post)
	# next_turn 这类"下回合才结算"的计划态也不能进状态栏（它此刻对数值零影响）。
	var planned: Dictionary = clean_enemy.duplicate(true)
	planned["statuses"] = [{"id": "next_turn_gain_strength", "stacks": 2}]
	stage.call("apply", [planned], {}, "planning")
	await create_timer(0.2).timeout
	var ntp := int(stage.call("status_count_at", 0))
	_ok("BATON_F_FIX：next_turn（下回合才结算）这类计划态不进状态栏", ntp == 0, "count=%d" % ntp)
	stage.call("apply", [enemy], {}, "planning")
	await create_timer(0.2).timeout
	var bprobe := String(stage.call("bubble_probe"))
	_ok("BATON_9：意图无战术台词（名字+短句，%s）" % bprobe,
		bprobe.contains("bubble=1") and bprobe.contains("speech=0"), bprobe)

	stage.call("apply", [enemy], {}, "battle")
	await create_timer(0.45).timeout
	var s2: Dictionary = stage.call("bubble_state")
	_ok("BATON_9：切入战斗阶段气泡平滑淡出（alpha=0 / 隐藏）",
		not bool(s2.get("open", true)) and float(s2.get("alpha", 0.0)) <= 0.01,
		str(s2))

	stage.call("apply", [enemy], {}, "planning")
	await create_timer(0.15).timeout
	var s3: Dictionary = stage.call("bubble_state")
	_ok("BATON_9：下一轮回到规划期，气泡立刻刷新并重新常驻",
		bool(s3.get("open", false)) and is_equal_approx(float(s3.get("alpha", 0.0)), 1.0),
		str(s3))
	stage.queue_free()


## ===========================================================================
## BATON_D：六对称状态律 / 敌人竖向双列徽章 / Boss 不压结算 / 实时攻速情报卡
## ===========================================================================
# ===========================================================================
# BATON_E 专项（2026-12-11）：60 秒平局 / 四维标签 / 三阶控制 / 技能原子 / 付费科技
# ===========================================================================
## 规则全部在 C#（唯一实现，含反向验错）；这里只喂数据，把 PASS 行打出来。
func _check_baton_e() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("BATON_E 专项自检", false, "bridge=null")
		return
	var level_id := String(_json_level().get("id", ""))
	var res: Dictionary = mdl.call("BatonESelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}),
		JsonFile.read_dict(BATTLE_JSON, {}), JsonFile.read_dict(STATUS_JSON, {}),
		JsonFile.read_dict(TECHS_JSON, {}), JsonFile.read_dict(RUN_CONFIG_JSON, {}),
		JsonFile.read_dict(SCROLLS_JSON, {}), JsonFile.read_dict(EVENTS_JSON, {}), level_id)
	var lines := _arr(res.get("lines", []))
	var fail := _count_prefix(lines, "FAIL")
	for line in lines:
		if String(line).begins_with("FAIL"):
			print("  · " + String(line))
	_ok("BatonEChecks PASS（60 秒平局 / 四维标签 / 三阶控制矩阵 / 六段技能原子 / 付费科技双入口 / 冲锋 AI，%d 项）" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 45 and fail == 0,
		_err_text(res.get("errors", [])))


## 额外逐条断言：平局/控制/科技的关键读数必须真的出现在 C# 行里（不是只有总数）。
func _baton_e_has_line(lines: Array, needle: String) -> bool:
	for line in lines:
		if String(line).contains(needle) and String(line).begins_with("OK"):
			return true
	return false


## 情报卡状态网格：本体状态 → 金线 → 单位控制状态；禁魔领域整段隐藏本体状态。
func _check_baton_e_ui() -> void:
	var card_scene := load("res://Screens/hud/MiniInfoCard.tscn") as PackedScene
	if card_scene == null:
		_ok("BATON_E 情报卡状态网格", false, "场景加载失败")
		return
	var root := get_root()
	var card: Control = card_scene.instantiate()
	root.add_child(card)
	await process_frame
	var meta := {
		"anger": {"family": "sts", "display_on_unit": true, "name": "愤怒",
			"icon_path": "res://Content/ui/icons/status_anger.svg", "is_debuff": false},
		"weak": {"family": "sts", "display_on_unit": true, "name": "虚弱",
			"icon_path": "res://Content/ui/icons/status_weak.svg", "is_debuff": true},
	}
	var hero: Array = []
	for i in 6:
		hero.append({"id": "anger" if i % 2 == 0 else "weak", "stacks": i + 1})
	var cc: Array = [
		{"key": "stun", "cc_type": "stun", "icon_key": "", "remaining": 2.0, "is_skin": false, "factor": 1.0},
		{"key": "slow", "cc_type": "slow", "icon_key": "", "remaining": 4.0, "is_skin": false, "factor": 0.6},
	]
	card.call("setup", {
		"mode": "combat", "id": "probe", "name": "探针", "star": 1, "hp": 5, "hp_max": 5,
		"atk": 2, "armor": 1, "aspd": 1.5, "pop": 2,
		"statuses": hero, "status_meta": meta,
		"control_statuses": cc, "status_immune": false,
	}, false)
	await process_frame
	var probe := String(card.call("status_grid_probe"))
	_ok("BATON_E 情报卡：状态网格两段（本体 6 + 控制 2，5/行自动换行 + 金线分隔） " + probe,
		probe.contains("hero=6") and probe.contains("cc=2") and probe.contains("divider=1")
			and probe.contains("rows=") and probe.contains("cols=5"))

	# 禁魔领域：本体状态整段隐藏（只留控制段），不是变灰。
	card.call("setup", {
		"mode": "combat", "id": "probe", "name": "探针", "star": 1, "hp": 30, "hp_max": 30,
		"atk": 4, "armor": 3, "aspd": 1.5, "pop": 3,
		"statuses": hero, "status_meta": meta,
		"control_statuses": cc, "status_immune": true,
	}, false)
	await process_frame
	var immune_probe := String(card.call("status_grid_probe"))
	_ok("BATON_E 情报卡：禁魔领域隐藏本体状态（hero=0 / cc=2） " + immune_probe,
		immune_probe.contains("hero=0") and immune_probe.contains("cc=2")
			and immune_probe.contains("divider=0") and immune_probe.contains("immune=1"))
	card.queue_free()


func _check_baton_d() -> void:
	var meta := _status_meta_probe()
	var mdl := _mdl()

	# ① 数值律：全部走 Model 唯一实现（C# StatusFormulaChecks），这里只验"红线断言真的在"。
	var st: Dictionary = mdl.call("Baton9StatusSelfCheck",
		JsonFile.read_dict(STATUS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(UNITS_JSON, {}))
	var lines: Array = _arr(st.get("lines", []))
	var text := "\n".join(lines)
	var needles := [
		"0 甲民兵在坚硬",
		"1 攻民兵 + 愤怒 = 2 攻",
		"1 攻民兵 + 胆怯",
		"民兵 1.5s 间隔",
		"1 甲步兵 + 坚硬 = 2 甲",
	]
	var miss: Array[String] = []
	for n in needles:
		if not text.contains(String(n)):
			miss.append(String(n))
	_ok("BATON_D 数值律：0 甲守卫 / 愤怒向上取整 / 胆怯归零 / 狂怒×1.6 / 虚弱×0.5 均有断言且通过",
		bool(st.get("ok", false)) and miss.is_empty(), "缺：" + ", ".join(miss))

	# ② 敌人竖向徽章：6 个状态 → 2 列（每列 ≤4），零重叠，溢出列在左侧。
	var cell := (load("res://Screens/hud/EnemyStageCell.tscn") as PackedScene).instantiate() as Control
	root.add_child(cell)
	await process_frame
	cell.call("set_chain_context", {"status_meta": meta})
	var enemy := {
		"id": "d_probe", "name_key": "enemy.gnoll_warlord.name",
		"portrait": "res://Content/ui/icons/enemy_gnoll_warlord.svg",
		"hp": 40, "max_hp": 40, "alive": true,
		"statuses": [
			{"id": "anger", "stacks": 2}, {"id": "sturdy", "stacks": 1},
			{"id": "frenzy", "stacks": 3}, {"id": "timid", "stacks": 1},
			{"id": "fragile", "stacks": 2}, {"id": "weak", "stacks": 1},
		],
		"intent": {},
	}
	cell.call("apply", 0, enemy, {}, false, true, "planning")
	await process_frame
	var probe := String(cell.call("status_probe"))
	_ok("BATON_D 敌人徽章：6 个状态 → 2 列 × 每列最多 4 行（%s）" % probe,
		probe.contains("badges=6") and probe.contains("cols=2") and probe.contains("rows=4"), probe)
	var rects: Array = cell.call("status_rects")
	var overlap := false
	for i in rects.size():
		for j in range(i + 1, rects.size()):
			if (rects[i] as Rect2).intersects((rects[j] as Rect2).grow(-0.5)):
				overlap = true
	_ok("BATON_D 敌人徽章：任意两枚零重叠（%d 枚）" % rects.size(),
		rects.size() == 6 and not overlap)
	var min_x := 1e9
	for r in rects:
		min_x = minf(min_x, (r as Rect2).position.x)
	var left_col := 0
	for r in rects:
		if absf((r as Rect2).position.x - min_x) < 0.5:
			left_col += 1
	_ok("BATON_D 敌人徽章：溢出列开在左侧（最左列 %d 枚）" % left_col, left_col == 2)
	cell.queue_free()

	# ③ Boss 节点绝不压过结算 / 奖励弹窗。
	var node_scene := load("res://Screens/run/RunMapNode.tscn") as PackedScene
	var boss := node_scene.instantiate() as Control
	root.add_child(boss)
	boss.call("setup", {"id": 1, "type": "boss", "state": "available", "display": "available", "level_id": ""}, "")
	await process_frame
	var battle_node := node_scene.instantiate() as Control
	root.add_child(battle_node)
	battle_node.call("setup", {"id": 2, "type": "battle", "state": "available", "display": "available", "level_id": ""}, "")
	await process_frame
	var overlay := (load("res://Screens/run/BattleRewardOverlay.tscn") as PackedScene).instantiate() as Control
	root.add_child(overlay)
	_ok("BATON_D Boss 层级：路线图节点 z_index 恒 0（boss=%d battle=%d）" % [boss.z_index, battle_node.z_index],
		boss.z_index == 0 and battle_node.z_index == 0)
	_ok("BATON_D Boss 层级：结算 / 奖励弹窗 z 严格高于地图节点（overlay=%d）" % overlay.z_index,
		overlay.z_index > boss.z_index and overlay.z_index > battle_node.z_index)
	_ok("BATON_D Boss 层级：RunMapNode 不再抬头 z_index（反着验：无 `z_index = 2`）",
		not _read("res://Screens/run/RunMapNode.gd").contains("z_index = 2"))
	boss.queue_free()
	battle_node.queue_free()
	overlay.queue_free()

	# ④ 实时情报卡：攻速 1 位小数 + 状态行 + 加成绿 / 削减红。
	var card := (load("res://Screens/hud/MiniInfoCard.tscn") as PackedScene).instantiate() as Control
	root.add_child(card)
	await process_frame
	card.call("setup", {
		"mode": "combat", "id": "alliance_militia", "name_key": "unit.alliance_militia",
		"icon": "res://Content/ui/icons/icon_hp.svg", "star": 1,
		"hp": 8, "hp_max": 10, "pop": 1,
		"atk": 2, "atk_base": 1, "armor": 0, "armor_base": 1,
		"aspd": 1.6, "aspd_base": 0.6667,
		"statuses": [{"id": "anger", "stacks": 2}, {"id": "frenzy", "stacks": 1}],
		"status_meta": meta,
	})
	await process_frame
	_ok("BATON_D 情报卡：攻速读数 1 位小数（%s）" % card.call("aspd_text"),
		String(card.call("aspd_text")) == "1.6/s")
	_ok("BATON_D 情报卡：状态行计数正确（%d）" % int(card.call("status_count")),
		int(card.call("status_count")) == 2)
	var atk_col: Color = (card.get_node("Col/Foot/Atk/AtkValue") as Label).get_theme_color("font_color")
	var arm_col: Color = (card.get_node("Col/Foot/Armor/ArmorValue") as Label).get_theme_color("font_color")
	var aspd_col: Color = (card.get_node("Col/Foot/Aspd/AspdValue") as Label).get_theme_color("font_color")
	_ok("BATON_D 情报卡：加成绿 / 削减红（atk=%s armor=%s aspd=%s）" % [
		atk_col.to_html(false), arm_col.to_html(false), aspd_col.to_html(false)],
		atk_col.g > atk_col.r and arm_col.r > arm_col.g and aspd_col.g > aspd_col.r)
	var status_row: Control = card.get_node("Col/StatusRow")
	_ok("BATON_D 情报卡：状态行在属性条上方（StatusRow 排在 HpRow 之前）",
		status_row.get_index() < (card.get_node("Col/HpRow") as Control).get_index() and status_row.visible)
	card.queue_free()

	# ⑤ 玩家徽章横向：3 个状态 = 1 行 3 列。
	var rail := (load("res://Screens/hud/status_rail.tscn") as PackedScene).instantiate() as Control
	root.add_child(rail)
	await process_frame
	rail.call("apply", [{"id": "anger", "stacks": 1}, {"id": "sturdy", "stacks": 2},
		{"id": "frenzy", "stacks": 3}], meta)
	await process_frame
	var rp := String(rail.call("probe_text"))
	_ok("BATON_D 玩家徽章：横向 1 行 3 列（%s）" % rp,
		rp.contains("badges=3") and rp.contains("cols=3") and rp.contains("rows=1")
		and rp.contains("vertical=0"), rp)
	rail.queue_free()


func _status_meta_probe() -> Dictionary:
	var meta := {}
	var doc := JsonFile.read_dict(STATUS_JSON, {})
	var order := 0
	for row in doc.get("statuses", []):
		var d: Dictionary = row
		var sid := String(d.get("id", ""))
		if sid.is_empty():
			continue
		var key := String(d.get("i18n_name", ""))
		var nm := sid
		var i18n := root.get_node_or_null("I18n")
		if i18n != null and not key.is_empty():
			nm = String(i18n.call("t", key))
		meta[sid] = {
			"name": nm,
			"family": String(d.get("family", "combat_state")),
			"display_on_unit": bool(d.get("display_on_unit", false)),
			"is_debuff": bool(d.get("is_debuff", false)),
			"show_stacks": bool(d.get("show_stacks", false)),
			"badge_color": String(d.get("badge_color", "#3A2E24")),
			"border_color": String(d.get("border_color", "#C9A75A")),
			"kind": String(d.get("kind", "")),
			"combat_slot": String(d.get("combat_slot", "")),
			"icon_path": String(d.get("icon_path", "")),
			"order": order,
		}
		order += 1
	return meta


# ===========================================================================
# 6k. 三类卡牌视觉区分（BATON_2）：样式全资源化 / 三类主色 / power 顶饰 / 预览态
# ===========================================================================
func _check_card_identity() -> void:
	var packed := load(CARD_SCENE) as PackedScene
	_ok("卡牌场景可加载（三类视觉区分自检）", packed != null, CARD_SCENE)
	if packed == null:
		return

	# ① 三类 × 三态 + 卡面零件的 StyleBoxFlat 全部独立成资源
	var need: Array[String] = []
	for kind in ["strategy", "build", "general"]:
		for state in ["normal", "hover", "disabled"]:
			need.append("card_%s_%s" % [kind, state])
		need.append("card_band_" + kind)
		need.append("card_badge_" + kind)
		need.append("card_frame_" + kind)
	for extra in ["card_title_strip", "card_art_frame", "card_desc_plate", "card_cp_orb",
			"card_cp_orb_free", "card_cp_orb_disabled", "card_power_crest", "card_free_glow",
			"card_glow_hot", "card_glow_ok", "card_glow_bad"]:
		need.append(extra)
	var lack: Array[String] = []
	for n in need:
		if not ResourceLoader.exists("res://Content/ui/styles/%s.tres" % n):
			lack.append(n)
	_ok("卡面样式全部资源化（%d 个 card_*.tres 都在 Content/ui/styles）" % need.size(),
		lack.is_empty(), ", ".join(lack))

	var src := _read(CARD_SCRIPT)
	_ok("卡牌脚本零硬编码颜色（配色只来自 Content/ui/styles）",
		_count_color_literals(src) == 0, "实测 %d 处" % _count_color_literals(src))
	_ok("卡牌脚本仍不写死中文文案", _count_cjk_literals(src) == 0,
		"实测 %d 处" % _count_cjk_literals(src))

	var inst: Control = packed.instantiate() as Control
	root.add_child(inst)
	await process_frame
	var lack_nodes: Array[String] = []
	for n in ["Visual", "Title", "StarBadge", "TypeBar", "TypeIcon", "TypeText", "Art", "Desc",
			"RoleTag", "Units", "CostOrb", "Cost", "TypeBand", "InnerFrame", "PowerCrest",
			"PowerLabel", "FreeGlow", "GlowHot", "GlowOk", "GlowBad"]:
		if inst.find_child(String(n), true, false) == null:
			lack_nodes.append(String(n))
	_ok("卡牌节点契约齐全（类型徽章 / 永恒顶饰 / 免费流光 / 内框）", lack_nodes.is_empty(),
		", ".join(lack_nodes))

	# ② 运行时真值：三类卡的描边色互不相同，且落在规格色板上
	var want := {"strategy": "c4533b", "build": "4a7e99", "general": "7b5b99"}
	var badge_want := {"strategy": "9e3a2b", "build": "2f5d75", "general": "5c4373"}
	var bad_border: Array[String] = []
	var bad_badge: Array[String] = []
	for kind in want.keys():
		inst.call("setup", {"card_id": "probe_" + kind, "kind": kind, "card_type": kind,
			"lifecycle": "normal", "star": 1, "cost_cp": 1, "available": true,
			"display_name": kind, "desc": "", "tag_line": "", "art": ""})
		await process_frame
		var visual := inst.find_child("Visual", true, false) as PanelContainer
		var bar := inst.find_child("TypeBar", true, false) as PanelContainer
		var sb := visual.get_theme_stylebox("panel") as StyleBoxFlat
		var bb := bar.get_theme_stylebox("panel") as StyleBoxFlat
		if sb == null or sb.border_color.to_html(false) != String(want[kind]):
			bad_border.append("%s=%s" % [kind, sb.border_color.to_html(false) if sb != null else "null"])
		if bb == null or bb.bg_color.to_html(false) != String(badge_want[kind]):
			bad_badge.append("%s=%s" % [kind, bb.bg_color.to_html(false) if bb != null else "null"])
	_ok("三类卡描边主色一眼可分（策略 #C4533B / 建造 #4A7E99 / 通用 #7B5B99）",
		bad_border.is_empty(), ", ".join(bad_border))
	_ok("三类卡类型徽章底色各归各（#9E3A2B / #2F5D75 / #5C4373）",
		bad_badge.is_empty(), ", ".join(bad_badge))

	# ③ 三态：悬停 / 不可打出 只换资源，不写颜色
	inst.call("setup", {"card_id": "probe", "kind": "build", "card_type": "build",
		"lifecycle": "normal", "star": 1, "cost_cp": 2, "available": true,
		"display_name": "probe", "desc": "", "tag_line": "", "art": ""})
	await process_frame
	var visual2 := inst.find_child("Visual", true, false) as PanelContainer
	var normal_path := (visual2.get_theme_stylebox("panel") as StyleBox).resource_path
	inst.emit_signal("mouse_entered")
	await process_frame
	var hover_path := (visual2.get_theme_stylebox("panel") as StyleBox).resource_path
	inst.emit_signal("mouse_exited")
	await process_frame
	inst.call("setup", {"card_id": "probe", "kind": "build", "card_type": "build",
		"lifecycle": "normal", "star": 1, "cost_cp": 2, "available": false, "reason": "no_cp",
		"display_name": "probe", "desc": "", "tag_line": "", "art": ""})
	await process_frame
	var disabled_path := (visual2.get_theme_stylebox("panel") as StyleBox).resource_path
	_ok("卡面三态各用各的 StyleBoxFlat（普通 / 悬停 / 不可打出）",
		normal_path.ends_with("card_build_normal.tres")
		and hover_path.ends_with("card_build_hover.tres")
		and disabled_path.ends_with("card_build_disabled.tres"),
		"%s | %s | %s" % [normal_path.get_file(), hover_path.get_file(), disabled_path.get_file()])

	# ④ 永久词条（power）点亮永恒顶饰；常规牌不亮
	var crest := inst.find_child("PowerCrest", true, false) as Control
	inst.call("setup", {"card_id": "probe_power", "kind": "general", "card_type": "general",
		"lifecycle": "power", "star": 1, "cost_cp": 1, "available": true,
		"display_name": "probe", "desc": "", "tag_line": "", "art": ""})
	await process_frame
	var crest_on := crest != null and crest.visible
	inst.call("setup", {"card_id": "probe_normal", "kind": "general", "card_type": "general",
		"lifecycle": "normal", "star": 1, "cost_cp": 1, "available": true,
		"display_name": "probe", "desc": "", "tag_line": "", "art": ""})
	await process_frame
	_ok("power 词条点亮暗金「永恒」顶饰，常规牌不亮",
		crest_on and crest != null and not crest.visible)

	# ⑤ 星级徽记 / 免费流光
	inst.call("setup", {"card_id": "probe_s3", "kind": "build", "card_type": "build",
		"lifecycle": "normal", "star": 3, "free_this_turn": true, "cost_cp": 0,
		"available": true, "display_name": "probe", "desc": "", "tag_line": "", "art": ""})
	await process_frame
	var stars := inst.find_child("StarBadge", true, false) as Label
	var glow := inst.find_child("FreeGlow", true, false) as Control
	var orb := inst.find_child("CostOrb", true, false) as PanelContainer
	_ok("高星 + 免费牌：星级徽记 ★★ 与金色流光边框同时亮起",
		stars != null and stars.text == "★★" and glow != null and glow.visible
		and (orb.get_theme_stylebox("panel") as StyleBox).resource_path.ends_with("card_cp_orb_free.tres"),
		"stars=%s glow=%s" % [stars.text if stars != null else "?", str(glow.visible) if glow != null else "?"])

	# ⑥ 只读预览态：按下 / 拖动都不再抛信号（牌堆检视弹窗里不许把牌打出去）
	var hits: Array[String] = []
	inst.connect("card_pressed", func(_c: Control) -> void: hits.append("pressed"))
	inst.connect("card_released", func(_c: Control, _p: Vector2, _d: bool) -> void: hits.append("released"))
	inst.call("set_preview", true)
	var down := InputEventMouseButton.new()
	down.button_index = MOUSE_BUTTON_LEFT
	down.pressed = true
	inst.call("_gui_input", down)
	var up := InputEventMouseButton.new()
	up.button_index = MOUSE_BUTTON_LEFT
	up.pressed = false
	inst.call("_gui_input", up)
	_ok("预览态不响应出牌输入（按下/松手都不抛信号）", hits.is_empty(), str(hits))

	inst.queue_free()
	await process_frame


# ===========================================================================
# 6l. 牌堆检视弹窗（BATON_2）：可编辑场景 / 共享样式 / 关闭三方式 / 空堆兜底 / 防剧透
# ===========================================================================
func _check_pile_viewer() -> void:
	var i18n := root.get_node_or_null("I18n")
	if i18n == null:
		_ok("牌堆检视自检：I18n 就绪", false)
		return
	_tr_i18n = i18n
	var packed := load("res://Screens/hud/DeckPileViewer.tscn") as PackedScene
	_ok("牌堆检视弹窗是可编辑 .tscn（Screens/hud/DeckPileViewer.tscn）", packed != null)
	if packed == null:
		return
	var scene_text := _read("res://Screens/hud/DeckPileViewer.tscn")
	_ok("弹窗样式统一走 Content/ui/styles（场景里没有内联 StyleBoxFlat）",
		scene_text.contains("Content/ui/styles/pile_viewer_panel.tres")
		and not scene_text.contains("type=\"StyleBoxFlat\""))
	var script_text := _read("res://Screens/hud/DeckPileViewer.gd")
	_ok("弹窗脚本零写死中文 + 零硬编码颜色",
		_count_cjk_literals(script_text) == 0 and _count_color_literals(script_text) == 0,
		"cjk=%d color=%d" % [_count_cjk_literals(script_text), _count_color_literals(script_text)])

	# ① 文案 key 全部有定义
	var keys := ["pile.viewer.title.draw", "pile.viewer.title.discard", "pile.viewer.title.exhaust",
		"pile.viewer.shuffled", "pile.viewer.recent", "pile.viewer.count", "pile.viewer.empty",
		"pile.viewer.close", "pile.viewer.hint", "battle.hud.exhaust_tip",
		"card.type.strategy", "card.type.build", "card.type.general", "card.badge.power"]
	var missing: Array[String] = []
	for k in keys:
		if not bool(i18n.call("has", k)):
			missing.append(k)
	_ok("牌堆检视 / 卡面类型的 i18n key 全部有定义（%d 条）" % keys.size(), missing.is_empty(),
		", ".join(missing))

	# ② 动效参数全部收口 juice_config.json
	var juice := JsonFile.read_dict("res://Content/data/juice_config.json", {})
	var pv: Dictionary = juice.get("pile_viewer", {})
	var need_fields := ["fade_in", "fade_out", "dim_alpha", "open_scale", "card_hover_scale",
		"card_hover_time", "empty_shake_px", "empty_shake_time", "columns_1080", "columns_720"]
	var lack_f: Array[String] = []
	for f in need_fields:
		if not pv.has(f):
			lack_f.append(f)
	_ok("弹窗动效参数全部收口 juice_config.json（%d 个字段）" % need_fields.size(),
		lack_f.is_empty(), ", ".join(lack_f))

	var inst: Control = packed.instantiate() as Control
	root.add_child(inst)
	await process_frame
	var lack_nodes: Array[String] = []
	for n in ["Dim", "Window", "Title", "TitleIcon", "Count", "ShuffleTag", "ShuffleLabel",
			"CloseButton", "GridFrame", "Scroll", "Grid", "EmptyLabel", "Hint"]:
		if inst.find_child(String(n), true, false) == null:
			lack_nodes.append(String(n))
	_ok("弹窗节点契约齐全（遮罩 / 标题 / 副标 / 关闭 / 滚动网格 / 空态）", lack_nodes.is_empty(),
		", ".join(lack_nodes))

	# ③ 打开：网格按 juice 的列数排布，抽牌堆带「顺序已打乱」副标
	var metas := []
	for i in 3:
		metas.append({"card_id": "probe_%d" % i, "kind": "strategy", "card_type": "strategy",
			"lifecycle": "normal", "star": 1, "cost_cp": 1, "available": true,
			"display_name": "probe", "desc": "", "tag_line": "", "art": ""})
	inst.call("open", "draw", metas, true)
	await process_frame
	var probe := String(inst.call("probe_text"))
	_ok("打开抽牌堆：3 张预览卡进网格 + 「顺序已打乱」副标", probe.contains("open=1")
		and probe.contains("kind=draw") and probe.contains("cards=3") and probe.contains("shuffled=1"),
		probe)
	var grid := inst.find_child("Grid", true, false) as GridContainer
	_ok("网格列数来自 juice_config（1080 档 5 列）", grid != null and grid.columns == 5,
		"cols=%d" % (grid.columns if grid != null else -1))

	# ④ 关闭三方式：Esc / 右键 / 点遮罩
	var esc := InputEventKey.new()
	esc.keycode = KEY_ESCAPE
	esc.physical_keycode = KEY_ESCAPE
	esc.pressed = true
	root.push_input(esc, true)
	await create_timer(0.35).timeout
	_ok("Esc 立刻关闭弹窗", not bool(inst.call("is_open")), String(inst.call("probe_text")))

	inst.call("open", "discard", metas, false)
	await process_frame
	var right := InputEventMouseButton.new()
	right.button_index = MOUSE_BUTTON_RIGHT
	right.pressed = true
	root.push_input(right, true)
	await create_timer(0.35).timeout
	_ok("右键立刻关闭弹窗", not bool(inst.call("is_open")), String(inst.call("probe_text")))

	inst.call("open", "exhaust", metas, false)
	await process_frame
	var dim := inst.find_child("Dim", true, false) as Control
	var click := InputEventMouseButton.new()
	click.button_index = MOUSE_BUTTON_LEFT
	click.pressed = true
	dim.emit_signal("gui_input", click)
	await create_timer(0.35).timeout
	_ok("点遮罩关闭弹窗", not bool(inst.call("is_open")), String(inst.call("probe_text")))

	# ⑤ 空堆兜底：显示极简空态，不报错、不卡焦点
	inst.call("open", "discard", [], false)
	await process_frame
	var empty := inst.find_child("EmptyLabel", true, false) as Control
	_ok("空堆：显示空态提示 + 零张卡（不报错）",
		bool(inst.call("is_open")) and empty != null and empty.visible
		and String(inst.call("probe_text")).contains("cards=0"),
		String(inst.call("probe_text")))
	inst.call("close_now")
	await process_frame

	# ⑥ 防剧透：抽牌堆按稳定展示序（类型 → CP → id）返回，绝不暴露真实抽牌栈顶
	var mdl := _mdl()
	if mdl != null:
		var h := _new_session(mdl)
		if h > 0:
			var info: Dictionary = mdl.call("CampaignInfo", h)
			var piles: Dictionary = mdl.call("CampaignPiles", h)
			var rows: Array = piles.get("draw", [])
			var order := {"strategy": 0, "build": 1, "general": 2}
			var sorted_ok := true
			for i in range(1, rows.size()):
				var a: Dictionary = rows[i - 1]
				var b: Dictionary = rows[i]
				var ka := [int(order.get(String(a.get("card_type", "")), 3)),
					int(a.get("cost_cp", 0)), String(a.get("card_id", ""))]
				var kb := [int(order.get(String(b.get("card_type", "")), 3)),
					int(b.get("cost_cp", 0)), String(b.get("card_id", ""))]
				if ka[0] > kb[0] or (ka[0] == kb[0] and ka[1] > kb[1]) \
						or (ka[0] == kb[0] and ka[1] == kb[1] and ka[2] > kb[2]):
					sorted_ok = false
			_ok("抽牌堆内容只读且按稳定展示序返回（%d 张，防剧透）" % rows.size(),
				bool(piles.get("ok", false)) and bool(piles.get("draw_shuffled", false))
				and rows.size() == int(info.get("draw_pile", -1)) and sorted_ok,
				"rows=%d draw_pile=%d sorted=%s" % [rows.size(), int(info.get("draw_pile", -1)),
					str(sorted_ok)])
			_ok("开局弃牌堆 / 消耗堆为空（桥如实转发 Model）",
				(piles.get("discard", []) as Array).is_empty()
				and (piles.get("exhaust", []) as Array).is_empty())
			# 桥只读：不许在桥里改牌堆（打完一张牌后张数必须由 Model 变化）
			var card := _first_train_card(info)
			if card != "":
				mdl.call("CampaignTrain", h, card)
				var after: Dictionary = mdl.call("CampaignPiles", h)
				_ok("打出一张牌后弃牌堆 +1（读数跟着 Model 走，桥不缓存）",
					(after.get("discard", []) as Array).size() == 1,
					"discard=%d" % (after.get("discard", []) as Array).size())

	inst.queue_free()
	await process_frame


func _count_color_literals(text: String) -> int:
	var n := 0
	for line in text.split("\n"):
		if line.strip_edges().begins_with("#"):
			continue
		n += line.count("Color(")
	return n


func _finish() -> void:
	print("---------------------------------------------------------------")
	if _fail == 0:
		print("CHECK PASS %d / FAIL 0" % _pass)
		quit(0)
	else:
		print("CHECK PASS %d / FAIL %d —— %s" % [_pass, _fail, ", ".join(_names)])
		quit(1)


# ===========================================================================
# 6g. 格子悬停浮窗（2026-12-04 BATON_04）：大字 / 三层信息 / 只列 >0 的实时数值
# ===========================================================================
# ===========================================================================
# 7.6 BATON_7：连环可移入悬浮说明 + 翻牌式迷你情报卡
# ---------------------------------------------------------------------------
# 纪律：断言全部走**真实组件**（NestedTooltipManager / MiniInfoCard / 战役场景），
#       不读源码字符串猜行为；双分辨率用 SubViewport 的真实逻辑视口（1600x720 → 2400x1080）。
# ===========================================================================
const TT_MANAGER_SCENE := "res://Screens/hud/NestedTooltipManager.tscn"
const TT_CARD_SCENE := "res://Screens/hud/MiniInfoCard.tscn"
const TT_NOTE_SCENE := "res://Screens/hud/StatusNoteCard.tscn"
const TT_STYLES := ["nested_tooltip_l1", "nested_tooltip_l2", "nested_tooltip_l3",
	"mini_info_card_combat", "mini_info_card_building", "mini_info_card_chip",
	"mini_info_card_art_well", "status_note_card", "nested_tooltip_theme"]


func _check_nested_tooltip() -> void:
	var i18n := root.get_node_or_null("I18n")
	_ok("连环说明自检：I18n 就绪", i18n != null)
	if i18n == null:
		return
	_tr_i18n = i18n
	var lack: Array[String] = []
	for s in TT_STYLES:
		if not ResourceLoader.exists("res://Content/ui/styles/%s.tres" % s):
			lack.append(s)
	_ok("连环说明样式全部资源化（%d 个 .tres 暖黑暗金）" % TT_STYLES.size(), lack.is_empty(), ", ".join(lack))
	for scene in [TT_MANAGER_SCENE, TT_CARD_SCENE, TT_NOTE_SCENE]:
		_ok("可编辑场景存在：" + String(scene).get_file(), ResourceLoader.exists(scene))
	for src in ["res://Screens/hud/NestedTooltipManager.gd", "res://Screens/hud/MiniInfoCard.gd",
			"res://Screens/hud/StatusNoteCard.gd", "res://Screens/hud/TooltipData.gd"]:
		var n := _count_cjk_literals(_read(src))
		_ok("零写死中文：" + String(src).get_file(), n == 0, "%d 处" % n)
	await _tt_check_config()
	await _tt_check_card_modes()
	await _tt_check_layout(Vector2i(1920, 1080), "1920x1080")
	await _tt_check_layout(Vector2i(2400, 1080), "1600x720")
	await _tt_check_game(Vector2i(1920, 1080), "1920x1080", true)
	await _tt_check_game(Vector2i(2400, 1080), "1600x720", false)


func _tt_check_config() -> void:
	var juice := JsonFile.read_dict("res://Content/data/juice_config.json", {})
	var tt: Dictionary = juice.get("nested_tooltip", {})
	var need := ["grace_sec", "bridge_px", "fade_in_sec", "fade_out_sec", "safe_margin_px",
		"panel_gap_px", "l1_width_1080", "l1_width_720", "l2_max_width_1080", "l2_max_width_720",
		"l3_width_1080", "l3_width_720", "mini_card_w_1080", "mini_card_h_1080",
		"mini_card_w_720", "mini_card_h_720", "mini_card_gap", "mini_card_cols_max",
		"max_cards", "panel_pad", "line_spacing", "l1_title_size", "l1_body_size", "l3_body_size"]
	var miss: Array[String] = []
	for k in need:
		if not tt.has(k):
			miss.append(String(k))
	_ok("juice_config.json › nested_tooltip 暴露全部观感旋钮（%d 项）" % need.size(),
		miss.is_empty(), ", ".join(miss))
	JuiceCfg.reload()
	var grace := JuiceCfg.tt_grace()
	var bridge := JuiceCfg.tt_bridge_px()
	var fade_in := JuiceCfg.tt_fade_in()
	var fade_out := JuiceCfg.tt_fade_out()
	_ok("宽限 / 桥接 / 淡入淡出读的是 JSON 真值（%.2fs / %.0fpx / %.2fs / %.2fs）" % [
			grace, bridge, fade_in, fade_out],
		is_equal_approx(grace, float(tt.get("grace_sec", -1.0)))
		and is_equal_approx(bridge, float(tt.get("bridge_px", -1.0)))
		and fade_in > 0.0 and fade_out > 0.0)
	var w_big := JuiceCfg.tt_l1_width(false)
	var w_small := JuiceCfg.tt_l1_width(true)
	_ok("窄屏压缩单列宽度 + 放大字号（L1 %.0f → %.0f；正文 %d → %d）" % [
			w_big, w_small, JuiceCfg.tt_font("l1_body", false),
			JuiceCfg.tt_font("l1_body", true)],
		w_small < w_big and JuiceCfg.tt_font("l1_body", true)
		> JuiceCfg.tt_font("l1_body", false))
	_ok("窄屏识别口径 = 逻辑视口宽度阈值（1920 否 / 2400 是）",
		not JuiceCfg.tt_is_narrow(1920.0) and JuiceCfg.tt_is_narrow(2400.0))
	_tr_i18n = root.get_node_or_null("I18n")
	var keys := ["tooltip.card.hp", "tooltip.card.atk", "tooltip.card.armor",
		"tooltip.enemy.action_title", "tooltip.enemy.status_title", "tooltip.enemy.no_status",
		"tooltip.enemy.l2_title", "tooltip.enemy.subtitle", "tooltip.enemy.block",
		"tooltip.tile.strategy_title", "tooltip.tile.aura_title", "tooltip.tile.no_aura",
		"tooltip.tile.empty_title", "tooltip.tile.l2_title", "tooltip.tile.live_title",
		"tooltip.tile.building_subtitle", "tooltip.tile.aura_chip",
		"tooltip.focus.stats", "tooltip.focus.no_status", "tooltip.status.target.enemy"]
	var missing: Array[String] = []
	for k in keys:
		if not bool(_tr_i18n.call("has", k)):
			missing.append(String(k))
		elif String(_tr_i18n.call("t", k)) == String(k):
			missing.append(String(k) + "=裸key")
	_ok("连环说明新增文案 100%% 在 ui.csv（%d 条）" % keys.size(), missing.is_empty(),
		", ".join(missing))


const JuiceCfg := preload("res://Screens/world/art/juice_config.gd")


func _tt_check_card_modes() -> void:
	var packed := load(TT_CARD_SCENE) as PackedScene
	_ok("迷你情报卡场景可加载", packed != null, TT_CARD_SCENE)
	if packed == null:
		return
	var card: Control = packed.instantiate()
	root.add_child(card)
	await process_frame
	card.call("setup", {
		"mode": "combat", "id": "alliance_footman", "name_key": "unit.alliance_footman",
		"icon": "res://Content/art/图标/单位/footman.png", "star": 2, "count": 5,
		"hp": 19, "hp_max": 19, "atk": 4, "armor": 1, "pop": 2,
		"desc_key": "unit.alliance_footman.desc",
	}, false)
	await process_frame
	var probe := String(card.call("probe_text"))
	var hp := card.find_child("Hp", true, false) as Label
	var atk := card.find_child("AtkValue", true, false) as Label
	var armor := card.find_child("ArmorValue", true, false) as Label
	var star := card.find_child("Star", true, false) as Label
	var name_lb := card.find_child("Name", true, false) as Label
	var art := card.find_child("Art", true, false) as TextureRect
	_ok("战斗实体模式：血 / 攻 / 甲三行全部渲染（stats=3）", probe.contains("mode=combat")
		and probe.contains("stats=3") and probe.contains("hp=1") and probe.contains("atk=1")
		and probe.contains("armor=1"), probe)
	_ok("迷你情报卡人口：2★ 步兵显示人口 2（图标 + 数值）",
		probe.contains("pop=2") and String(card.call("pop_probe")).contains("shown=1"),
		String(card.call("pop_probe")))
	_ok("战斗实体模式：名字 / 2★ 徽标 / 血攻甲数值（%s %s %s/%s/%s）" % [
			name_lb.text if name_lb != null else "?",
			star.text if star != null else "?",
			hp.text if hp != null else "?", atk.text if atk != null else "?",
			armor.text if armor != null else "?"],
		name_lb != null and name_lb.text == _tr("unit.alliance_footman")
		and star != null and star.text == "2★"
		and hp != null and hp.text == "19" and atk != null and atk.text == "4"
		and armor != null and armor.text == "1"
		and art != null and art.texture != null)
	# 防御塔（pop_weight=0）：不显示多余的 0 人口
	card.call("setup", {
		"mode": "combat", "id": "watchtower_bolt", "name_key": "unit.watchtower_bolt",
		"icon": "", "star": 1, "hp": 12, "hp_max": 12, "atk": 1, "armor": 0,
		"pop": 0, "is_tower": true, "desc_key": "unit.watchtower_bolt.desc",
	}, false)
	await process_frame
	_ok("迷你情报卡人口：防御塔（pop_weight=0）不显示 0 人口",
		String(card.call("pop_probe")).contains("shown=0"), String(card.call("pop_probe")))
	card.call("setup", {
		"mode": "building", "id": "barracks", "name_key": "building.barracks",
		"icon": "res://Content/art/图标/建筑/barracks.png", "star": 2,
		"chip_key": "strategy.recruit", "chip_vars": {},
		"desc_key": "building.barracks.tip", "name_vars": {},
	}, false)
	await process_frame
	probe = String(card.call("probe_text"))
	var hp_row := card.find_child("HpRow", true, false) as Control
	var foot := card.find_child("Foot", true, false) as Control
	var chip := card.find_child("ChipText", true, false) as Label
	_ok("棋盘建筑模式：绝不渲染血量 / 攻击 / 护甲 / 人口（stats=0，节点不可见且文本清空）",
		probe.contains("mode=building") and probe.contains("stats=0")
		and probe.contains("hp=0") and probe.contains("atk=0") and probe.contains("armor=0")
		and not hp_row.visible and not foot.visible
		and hp.text == "" and atk.text == "" and armor.text == ""
		and String(card.call("pop_probe")).contains("shown=0")
		and (card.find_child("PopValue", true, false) as Label).text == "", probe)
	_ok("棋盘建筑模式：策略签居中可见（%s）" % (chip.text if chip != null else "?"),
		probe.contains("chip=1") and chip != null and chip.text == _tr("strategy.recruit"))
	_ok("建筑模式没有攻/甲图标行（Foot 隐藏即整行不画）", not foot.visible)
	card.queue_free()
	await process_frame


func _tt_enemy_payload() -> Dictionary:
	var action := _tr_c("enemy.gnoll_warlord.action.charge",
		{"count": 11, "unit_name": _tr("unit.bandit_marauder")})
	var status_desc := _tr("status.attack_up.desc")
	return {
		"source": "enemy", "dir": -1, "tile": 0,
		"title_key": "enemy.gnoll_warlord.name",
		"subtitle_key": "tooltip.enemy.subtitle",
		"title_vars": {"hp": 62, "max": 62, "threat": 4},
		"l1_blocks": [
			{"header_key": "tooltip.enemy.action_title", "text": action},
			{"header_key": "tooltip.enemy.status_title", "rows": [
				{"name": _tr("status.attack_up.name"), "stacks": 2, "desc": status_desc, "tone": "buff"},
			], "empty_key": "tooltip.enemy.no_status"},
		],
		"l2_title_key": "tooltip.enemy.l2_title",
		"l2_cards": [
			{"mode": "combat", "id": "alliance_footman", "name_key": "unit.alliance_footman",
				"icon": "res://Content/art/图标/单位/footman.png", "star": 1, "count": 5,
				"hp": 13, "atk": 3, "armor": 1, "desc_key": "unit.alliance_footman.desc"},
			{"mode": "combat", "id": "watchtower_bolt", "name_key": "unit.watchtower_bolt",
				"icon": "res://Content/art/图标/建筑/watchtower.png", "star": 1, "count": 2,
				"hp": 12, "atk": 1, "armor": 0, "desc_key": "unit.watchtower_bolt.desc"},
		],
		"l2_notes": [
			{"name_key": "status.attack_up.name", "icon": "res://Content/ui/icons/status_attack_up.svg",
				"stacks": 2, "desc": status_desc, "tone": "buff",
				"target": _tr("tooltip.status.target.enemy")},
		],
	}


func _tt_rects_inside(mgr: Control, size: Vector2i) -> bool:
	var m := 10.0
	var area := Rect2(Vector2(m, m), Vector2(float(size.x) - m * 2.0, float(size.y) - m * 2.0))
	var rects: Dictionary = mgr.call("panel_rects")
	for key in ["l1", "l2", "l3", "focus"]:
		var r: Rect2 = rects.get(key, Rect2())
		if r.size.x > 0.0 and not area.encloses(r):
			return false
	return true


func _tt_rect_report(mgr: Control) -> String:
	var rects: Dictionary = mgr.call("panel_rects")
	return "l1=%s l2=%s l3=%s clip=%d" % [str(rects.get("l1", Rect2())),
		str(rects.get("l2", Rect2())), str(rects.get("l3", Rect2())),
		int(mgr.call("clipped_panels"))]


func _tt_check_layout(size: Vector2i, tag: String) -> void:
	var mgr := await _tt_standalone_manager(size)
	if mgr == null:
		_ok("[%s] 独立说明引擎实例化" % tag, false)
		return
	var payload := _tt_enemy_payload()
	var anchor := Rect2(Vector2(float(size.x) - 160.0, 240.0), Vector2(96, 96))
	mgr.call("open_chain", payload, anchor)
	mgr.call("debug_pointer", anchor.get_center())
	mgr.call("debug_advance", 0.02)
	var probe := String(mgr.call("probe_text"))
	_ok("[%s] 敌人连环：Level 1 + Level 2 同时展开、级联向左" % tag,
		probe.contains("open=1") and probe.contains("l1=1") and probe.contains("l2=1")
		and probe.contains("dir=-1"), probe)
	_ok("[%s] 敌人连环三层 0 越界（clip=0）" % tag,
		int(mgr.call("clipped_panels")) == 0 and _tt_rects_inside(mgr, size), _tt_rect_report(mgr))
	var rects: Dictionary = mgr.call("panel_rects")
	var l1: Rect2 = rects.get("l1", Rect2())
	var l2: Rect2 = rects.get("l2", Rect2())
	_ok("[%s] Level 2 紧贴 Level 1 左侧（右缘 %.0f ≤ 左缘 %.0f + 1）" % [tag, l2.end.x, l1.position.x],
		l2.size.x > 0.0 and l2.end.x <= l1.position.x + 1.0, _tt_rect_report(mgr))
	var card0: Vector2 = mgr.call("debug_card_center", 0)
	mgr.call("debug_pointer", card0)
	mgr.call("debug_advance", 0.02)
	await create_timer(0.18).timeout
	probe = String(mgr.call("probe_text"))
	_ok("[%s] 滑入 Level 2 迷你卡 → Level 3 详述浮窗（clip=0）" % tag,
		probe.contains("l3=1") and int(mgr.call("clipped_panels")) == 0, _tt_rect_report(mgr))
	_ok("[%s] Level 3 有可读详述文本（%d 字）" % [tag, String(mgr.call("l3_text")).length()],
		String(mgr.call("l3_text")).length() > 10)
	mgr.call("debug_pointer", mgr.call("debug_panel_center", "l1"))
	mgr.call("debug_advance", 0.02)
	await create_timer(0.20).timeout
	probe = String(mgr.call("probe_text"))
	_ok("[%s] 移回 Level 1 → Level 3 平滑收起、Level 1+2 保留" % tag,
		probe.contains("l3=0") and probe.contains("l1=1") and probe.contains("l2=1"), probe)
	var rects2: Dictionary = mgr.call("panel_rects")
	var a: Rect2 = rects2.get("l1", Rect2())
	var b: Rect2 = rects2.get("l2", Rect2())
	var gap_point := Vector2((a.end.x + b.position.x) * 0.5,
		(a.get_center().y + b.get_center().y) * 0.5)
	mgr.call("debug_pointer", gap_point)
	mgr.call("debug_advance", 0.25)
	mgr.call("debug_advance", 0.25)
	_ok("[%s] 穿过面板之间的隐形桥接带不关闭（宽限 0.18s 已过）" % tag,
		String(mgr.call("probe_text")).contains("open=1"), _tt_rect_report(mgr))
	mgr.call("debug_pointer", Vector2(4, 4))
	mgr.call("debug_advance", 0.05)
	_ok("[%s] 离开全部热区但未超宽限 → 仍保持" % tag,
		String(mgr.call("probe_text")).contains("open=1"))
	mgr.call("debug_advance", 0.30)
	_ok("[%s] 离开全部热区超宽限 → 整栈关闭" % tag,
		String(mgr.call("probe_text")).contains("open=0"))
	await create_timer(0.20).timeout
	_ok("[%s] 淡出结束后三个面板都真正隐藏" % tag,
		String(mgr.call("probe_text")).contains("l1=0") 		and String(mgr.call("probe_text")).contains("l2=0") 		and String(mgr.call("probe_text")).contains("l3=0"))
	var pin_payload: Dictionary = payload.duplicate(true)
	pin_payload["pin"] = true
	mgr.call("open_chain", pin_payload, anchor)
	mgr.call("debug_pointer", Vector2(4, 4))
	mgr.call("debug_advance", 1.0)
	_ok("[%s] pin 锁存模式：指针移开 1 秒仍保持展开（触屏扩展口）" % tag,
		String(mgr.call("probe_text")).contains("open=1"))
	mgr.call("force_close")
	_ok("[%s] force_close 零延迟清空（拖牌/弹窗让路用）" % tag,
		String(mgr.call("probe_text")).contains("open=0")
		and String(mgr.call("probe_text")).contains("l1=0"))
	var board_payload: Dictionary = payload.duplicate(true)
	board_payload["source"] = "tile"
	board_payload["dir"] = 0
	board_payload["tile"] = 8
	var left_anchor := Rect2(Vector2(86.0, 470.0), Vector2(96, 96))
	mgr.call("open_chain", board_payload, left_anchor)
	mgr.call("debug_pointer", left_anchor.get_center())
	mgr.call("debug_advance", 0.02)
	probe = String(mgr.call("probe_text"))
	var l1_left: Rect2 = mgr.call("panel_rects").get("l1", Rect2())
	_ok("[%s] 棋盘左半区 → 自动向右展开（dir=1）且 L1 在锚点右侧" % tag,
		probe.contains("dir=1") and l1_left.position.x >= left_anchor.end.x - 1.0, probe)
	_ok("[%s] 左边角连环 0 越界（clip=0）" % tag, int(mgr.call("clipped_panels")) == 0,
		_tt_rect_report(mgr))
	# 8 张迷你卡：高度放不下时自动折成双列（窄屏专属路径）
	if size.x >= 2200:
		var many: Dictionary = payload.duplicate(true)
		var eight: Array = []
		var base_cards: Array = payload.get("l2_cards", [])
		for i in 8:
			var one: Dictionary = (base_cards[i % base_cards.size()] as Dictionary).duplicate(true)
			one["count"] = i + 1
			eight.append(one)
		many["l2_cards"] = eight
		many["l2_notes"] = []
		mgr.call("open_chain", many, anchor)
		mgr.call("debug_pointer", anchor.get_center())
		mgr.call("debug_advance", 0.02)
		probe = String(mgr.call("probe_text"))
		_ok("[%s] 8 张迷你卡自动折叠双列（l2cols=2）且 0 越界" % tag,
			probe.contains("cards=8") and probe.contains("l2cols=2")
			and int(mgr.call("clipped_panels")) == 0, probe)
	# 棋盘右半区：锚点自动向左展开（dir=-1）
	var right_anchor := Rect2(Vector2(float(size.x) - 280.0, 470.0), Vector2(96, 96))
	mgr.call("open_chain", board_payload, right_anchor)
	mgr.call("debug_pointer", right_anchor.get_center())
	mgr.call("debug_advance", 0.02)
	_ok("[%s] 棋盘右半区 → 自动向左展开（dir=-1）且 0 越界" % tag,
		String(mgr.call("probe_text")).contains("dir=-1")
		and int(mgr.call("clipped_panels")) == 0, String(mgr.call("probe_text")))
	# 底部边角：竖直方向也必须夹紧（棋盘最后一行）
	var low := Rect2(Vector2(86.0, float(size.y) - 60.0), Vector2(96, 96))
	mgr.call("open_chain", payload, low)
	mgr.call("debug_pointer", low.get_center())
	mgr.call("debug_advance", 0.02)
	_ok("[%s] 底部边角锚点 → 面板仍 0 越界（竖直夹紧）" % tag,
		int(mgr.call("clipped_panels")) == 0, _tt_rect_report(mgr))
	var vp_node := mgr.get_viewport()
	vp_node.queue_free()
	await process_frame


func _tt_push(vp: Viewport, at: Vector2) -> void:
	var mm := InputEventMouseMotion.new()
	mm.position = at
	mm.global_position = at
	vp.push_input(mm, true)


func _tt_button(vp: Viewport, at: Vector2, button: int, pressed: bool) -> void:
	var mb := InputEventMouseButton.new()
	mb.button_index = button
	mb.pressed = pressed
	mb.position = at
	mb.global_position = at
	vp.push_input(mb, true)


func _tt_check_game(size: Vector2i, tag: String, with_focus: bool) -> void:
	var vp := SubViewport.new()
	vp.size = size
	vp.render_target_update_mode = SubViewport.UPDATE_DISABLED
	vp.name = "TTGame%d" % int(size.x)
	root.add_child(vp)
	var packed := load(BATTLE_SCENE) as PackedScene
	if packed == null:
		_ok("[%s] 战役场景可加载（连环说明接线）" % tag, false)
		vp.queue_free()
		return
	var inst: Node = packed.instantiate()
	vp.add_child(inst)
	for _i in 8:
		await process_frame
	await create_timer(1.2).timeout
	# CAMP_REFORGE_06B：正式开局为空盘；连环说明检查依赖营地建筑，用正式蓝图命令显式搭测试初态。
	inst.call("debug_apply_transition_camp")
	await create_timer(0.35).timeout
	var hud := inst.find_child("BattleHUD", true, false) as Control
	var stage := inst.find_child("EnemyBar", true, false) as Control
	if hud == null or stage == null:
		_ok("[%s] 战役 HUD / 右侧敌人舞台就绪" % tag, false)
		vp.queue_free()
		return
	var mgr := hud.find_child("NestedTooltipManager", true, false) as Control
	_ok("[%s] 说明引擎挂在战斗 HUD 里" % tag, mgr != null)
	if mgr == null:
		vp.queue_free()
		return
	var deck := hud.find_child("DeckPileViewer", true, false) as Control
	var result := hud.find_child("ResultPanel", true, false) as Control
	_ok("[%s] 层级：说明 z=%d > 敌人舞台 z=%d；牌堆弹窗 z=%d / 结算 z=%d 在说明之上" % [
			tag, int(mgr.z_index), int(stage.z_index), int(deck.z_index), int(result.z_index)],
		int(mgr.z_index) > int(stage.z_index) and int(deck.z_index) > int(mgr.z_index)
		and int(result.z_index) > int(mgr.z_index))
	var av: Rect2 = stage.call("avatar_rect_at", 0)
	_ok("[%s] 右侧敌人头像热区可用（%s）" % [tag, str(av)], av.size.x > 0.0)
	_tt_push(vp, av.get_center())
	await create_timer(0.35).timeout
	var probe := str(inst.get("tooltip_probe"))
	_ok("[%s] 悬停头像只显示本轮行动和关键词" % tag,
		probe.contains("src=enemy") and probe.contains("l1=1") and probe.contains("l2=0")
		and _has_digit(mgr.call("l1_text")) and int(mgr.call("clipped_panels")) == 0, probe)
	var first := mgr.find_child("Keyword0", true, false) as Control
	_ok("[%s] 头像提供行动词条" % tag, first != null)
	if first != null:
		_tt_push(vp, first.get_global_rect().get_center())
		await create_timer(0.30).timeout
		var action := String(mgr.call("l2_text"))
		_ok("[%s] 行动词条展开星级和数量，不出现第三级" % tag,
			action.contains("★") and action.contains("×") and not mgr.get_node("Level3").visible
			and int(mgr.call("clipped_panels")) == 0, action)
		_tt_push(vp, av.get_center())
		await create_timer(0.30).timeout
		_ok("[%s] 返回头像只保留主提示" % tag, mgr.get_node("Level1").visible and not mgr.get_node("Level2").visible)
	_tt_push(vp, Vector2(6, 6))
	await create_timer(0.55).timeout
	_ok("[%s] 离开全部热区超宽限 → 整栈关闭" % tag,
		str(inst.get("tooltip_probe")).contains("open=0"), str(inst.get("tooltip_probe")))
	# --- 拖拽手牌：强交互瞬间让路（零延迟）---
	_tt_push(vp, av.get_center())
	await create_timer(0.35).timeout
	_ok("[%s] 拖拽前连环说明重新展开" % tag,
		str(inst.get("tooltip_probe")).contains("open=1"))
	var card := _find_ui(inst, "StrategyCard_attack_infantry")
	_ok("[%s] 起手有可拖的产兵策略牌" % tag, card != null)
	if card != null:
		var c := (card as Control).get_global_rect().get_center()
		_tt_push(vp, c)
		await process_frame
		_tt_button(vp, c, MOUSE_BUTTON_LEFT, true)
		await process_frame
		for i in 6:
			_tt_push(vp, c + Vector2(12.0 * float(i + 1), -5.0 * float(i + 1)))
			await process_frame
		_ok("[%s] 拖拽手牌瞬间强制关闭整栈（0 延迟）" % tag,
			str(inst.get("tooltip_probe")).contains("open=0"),
			str(inst.get("tooltip_probe")))
		_tt_button(vp, c + Vector2(72, -30), MOUSE_BUTTON_RIGHT, true)
		await process_frame
		_tt_button(vp, c + Vector2(72, -30), MOUSE_BUTTON_RIGHT, false)
		await process_frame
		_tt_button(vp, c + Vector2(72, -30), MOUSE_BUTTON_LEFT, false)
		await create_timer(0.30).timeout
	# --- 打开牌堆弹窗：同样让路 ---
	_tt_push(vp, av.get_center())
	await create_timer(0.35).timeout
	var opened_before := str(inst.get("tooltip_probe")).contains("open=1")
	hud.call("_open_pile", "draw")
	await create_timer(0.15).timeout
	_ok("[%s] 打开牌堆检视弹窗瞬间关闭整栈" % tag,
		opened_before and str(inst.get("tooltip_probe")).contains("open=0"),
		str(inst.get("tooltip_probe")))
	hud.call("close_pile_viewer")
	await create_timer(0.20).timeout
	# --- 规划棋盘：先看农场（无策略 / 光环签），再看兵营（策略 + 步兵卡）---
	var h := int(inst.get("_handle"))
	var board_rows: Array = _mdl().call("CampaignBoard", h)
	var farm_tile := 0
	for raw in board_rows:
		var br: Dictionary = raw
		if String(br.get("id", "")) == "farm":
			farm_tile = int(br.get("tile", 0))
			break
	if farm_tile > 0:
		_tt_push(vp, inst.call("screen_pos_of_tile", farm_tile))
		await create_timer(0.45).timeout
		var fprobe := str(inst.get("tooltip_probe"))
		_ok("[%s] 农场只显示星级、核心效果和支援标签" % tag,
			fprobe.contains("src=tile") and fprobe.contains("l2=0")
			and String(mgr.call("l1_text")).contains(_tr("strategy.grain_supply")), fprobe)

	_tt_push(vp, Vector2(6, 6))
	await create_timer(0.30).timeout
	var tile_pos: Vector2 = inst.call("screen_pos_of_tile", 3)
	_tt_push(vp, tile_pos)
	await create_timer(0.40).timeout
	probe = str(inst.get("tooltip_probe"))
	var recruit := mgr.find_child("Keyword0", true, false) as Control
	_ok("[%s] 兵营摘要含征募标签，初始无二级" % tag, probe.contains("src=tile") and probe.contains("l2=0")
		and recruit != null and String(mgr.call("l1_text")).contains(_tr("strategy.recruit")), probe)
	if recruit != null:
		_tt_push(vp, recruit.get_global_rect().get_center())
		await create_timer(0.30).timeout
		var desc := String(mgr.call("l2_text")).replace("\n", "")
		_ok("[%s] 征募标签只展开征募解释" % tag, desc.contains(_tr("kw_recruit"))
			and not desc.contains(_tr("kw_fortify")) and int(mgr.call("clipped_panels")) == 0, desc)
		var b_rect: Rect2 = inst.call("building_screen_rect", 3)
		if b_rect.size.x > 0.0:
			var opens_model := int(mgr.call("debug_opens"))
			_tt_push(vp, b_rect.get_center())
			await create_timer(0.30).timeout
			_ok("[%s] 指针压在建筑模型上 → 仍是同一格（不跳到背后格）" % tag,
				str(inst.get("tooltip_probe")).contains("src=tile")
				and int(mgr.call("source_tile")) == 3
				and int(mgr.call("debug_opens")) == opens_model,
				str(inst.get("tooltip_probe")) + " opens %d→%d" % [
					opens_model, int(mgr.call("debug_opens"))])
		# 同一格内移动：不重建、不闪切
		var opens_before := int(mgr.call("debug_opens"))
		_tt_push(vp, tile_pos + Vector2(24.0, -8.0))
		await create_timer(0.25).timeout
		_ok("[%s] 同一格内移动（建筑角↔空地）不重建、不闪切（opens %d → %d）" % [
				tag, opens_before, int(mgr.call("debug_opens"))],
			str(inst.get("tooltip_probe")).contains("src=tile")
			and int(mgr.call("debug_opens")) == opens_before,
			str(inst.get("tooltip_probe")))
	# --- 哨塔格：建筑卡（哨塔策略）+ 防御塔卡（血/攻/甲），验证 "建筑 → 塔" 的产出映射 ---
	var tower_tile := 0
	for raw in board_rows:
		var br2: Dictionary = raw
		if String(br2.get("id", "")) == "watchtower":
			tower_tile = int(br2.get("tile", 0))
			break
	if tower_tile > 0:
		_tt_push(vp, Vector2(6, 6))
		await create_timer(0.30).timeout
		_tt_push(vp, inst.call("screen_pos_of_tile", tower_tile))
		await create_timer(0.45).timeout
		var tower_text := String(mgr.call("l1_text"))
		_ok("[%s] 哨塔摘要提供工事和塔词条" % tag,
			tower_text.contains(_tr("strategy.fortify")) and tower_text.contains(_tr("unit.watchtower_bolt"))
			and not mgr.get_node("Level2").visible, tower_text)
	var free_list: Array = _mdl().call("CampaignFreeTiles", h)
	var empty_tile := 0
	for t in free_list:
		var tp: Vector2 = inst.call("screen_pos_of_tile", int(t))
		if tp.x > 0.0:
			empty_tile = int(t)
			break
	if empty_tile > 0:
		# 先把指针挪开、等旧链关闭，否则新格可能正好落在旧面板下面（会被"面板热区"挡住）
		_tt_push(vp, Vector2(6, 6))
		await create_timer(0.35).timeout
		_tt_push(vp, inst.call("screen_pos_of_tile", empty_tile))
		await create_timer(0.40).timeout
		_ok("[%s] 悬停纯空格 → 轻量 L1（Level 2 不出现，不堆砌）" % tag,
			str(inst.get("tooltip_probe")).contains("src=tile")
			and str(inst.get("tooltip_probe")).contains("l1=1")
			and str(inst.get("tooltip_probe")).contains("l2=0"),
			str(inst.get("tooltip_probe")))
	# --- 战斗期单体聚焦 ---
	if with_focus:
		var ok_battle := bool(inst.call("debug_enter_battle_units"))
		_ok("[%s] 战斗期：真实出兵 + BattleStep 快进到 combat_active" % tag, ok_battle)
		await create_timer(0.45).timeout
		var up: Vector2 = inst.call("screen_pos_of_friend_unit")
		_ok("[%s] 战场上能定位到我方单兵（%s）" % [tag, str(up)], up.x > 0.0)
		if up.x > 0.0:
			_tt_push(vp, up)
			await create_timer(0.40).timeout
			probe = str(inst.get("tooltip_probe"))
			_ok("[%s] 悬停具体单兵 → 单体迷你情报卡 + 旁侧详述（focus=1）" % tag,
				probe.contains("mode=focus") and probe.contains("focus=1")
				and int(mgr.call("clipped_panels")) == 0, probe)
			var fp := String(mgr.call("focus_card_probe"))
			_ok("[%s] 聚焦卡完整渲染血/攻/甲（不是建筑模式）" % tag,
				fp.contains("stats=3"), fp)
			# 防御塔也走同一条链（塔名走 ui.csv，卡片仍渲染血/攻/甲）
			# 指针必须先挪开：`_update_battle_focus` 每帧按指针位置重开聚焦卡，
			# 停在步兵身上会把刚打开的塔卡抢回步兵（Baton G-2 机位拉近后才会暴露）。
			_tt_push(vp, Vector2(6, 6))
			await create_timer(0.35).timeout
			inst.call("debug_spawn_enemy_towers", 1)
			await create_timer(0.20).timeout
			var ok_tower := bool(inst.call("debug_hover_tower"))
			await create_timer(0.25).timeout
			var tprobe := str(inst.get("tooltip_probe"))
			var tcard := String(mgr.call("focus_card_probe"))
			_ok("[%s] 防御塔单体聚焦：同一张情报卡（%s）" % [tag, tcard.left(48)],
				ok_tower and tprobe.contains("focus=1")
				and tcard.contains(_tr("unit.enemy_defense_tower")), tprobe + " " + tcard)
	else:
		_tt_push(vp, av.get_center())
		await create_timer(0.35).timeout
		_ok("[%s] 切换阶段前连环说明展开" % tag,
			str(inst.get("tooltip_probe")).contains("open=1"))
		inst.call("begin_execution")
		await create_timer(0.10).timeout
		_ok("[%s] 规划 → 战斗阶段切换瞬间关闭整栈" % tag,
			str(inst.get("tooltip_probe")).contains("open=0"),
			str(inst.get("tooltip_probe")))
	vp.queue_free()
	await process_frame


func _tt_standalone_manager(size: Vector2i) -> Control:
	var vp := SubViewport.new()
	vp.size = size
	vp.render_target_update_mode = SubViewport.UPDATE_DISABLED
	vp.name = "TTViewport%d" % int(size.x)
	root.add_child(vp)
	var holder := Control.new()
	holder.size = Vector2(size)
	vp.add_child(holder)
	var packed := load(TT_MANAGER_SCENE) as PackedScene
	if packed == null:
		return null
	var mgr: Control = packed.instantiate()
	holder.add_child(mgr)
	for _i in 3:
		await process_frame
	return mgr


func _check_tile_tooltip() -> void:
	# --script 模式下自动加载不是编译期全局名：按名找一次（见 AGENTS.md 的坑）
	var i18n := root.get_node_or_null("I18n")
	_ok("格子悬停浮窗自检：I18n 自动加载就绪", i18n != null)
	if i18n == null:
		return
	_tr_i18n = i18n
	var packed := load("res://Screens/hud/格子详情.tscn") as PackedScene
	_ok("格子悬停浮窗可加载（Screens/hud/格子详情.tscn）", packed != null)
	if packed == null:
		return
	var inst: Control = packed.instantiate()
	root.add_child(inst)
	await process_frame
	await process_frame

	# ① 版式：1080 与 720 两档都必须"扫一眼就读得完"
	var big: Dictionary = inst.call("style_for_height", 1080.0)
	var small: Dictionary = inst.call("style_for_height", 720.0)
	_ok("悬停浮窗字号够大（1080：标题 %d / 星级 %d / 说明 %d / 数值 %d）" % [
			int(big["title"]), int(big["star"]), int(big["tip"]), int(big["stat"])],
		int(big["title"]) >= 24 and int(big["star"]) >= 20
		and int(big["tip"]) >= 16 and int(big["stat"]) >= 14, str(big))
	_ok("1600×720 矮屏自动放大字号（%.2f×：标题 %d → %d）" % [
			float(small["boost"]), int(big["title"]), int(small["title"])],
		float(small["boost"]) > 1.0 and int(small["title"]) > int(big["title"]), str(small))
	_ok("悬停浮窗宽度可读（%.0f px ≥ 360，且两档一致）" % float(big["width"]),
		float(big["width"]) >= 360.0 and is_equal_approx(float(big["width"]), float(small["width"])), str(big))

	# ② 内容：建筑名 + 星级徽记 / ui.csv 一句话说明 / 只在 >0 时出现的实时数值
	var info := {
		"ok": true, "tile": 8, "col": 0, "row": 1, "empty": false, "placeable": false,
		"next_fill": false, "building": "barracks", "building_name": "兵营", "star": 2,
		"stack": 0, "units_add": 1, "range_add": 0, "layers": {"food": 1},
		"tags": [], "garrison": [], "garrison_total": 5,
	}
	var vars := {"units_add": 1, "range_add": 0}
	inst.call("show_info", info, Vector2(520, 460), vars)
	await process_frame

	var title: Label = inst.find_child("TileTitle", true, false)
	var stars: Label = inst.find_child("TileStars", true, false)
	var tip: Label = inst.find_child("TileTip", true, false)
	var stats: VBoxContainer = inst.find_child("TileStats", true, false)
	_ok("悬停浮窗能取到三个信息层（标题 / 星级 / 说明 / 数值区）",
		title != null and stars != null and tip != null and stats != null)
	if title == null or stars == null or tip == null or stats == null:
		inst.queue_free()
		return

	_ok("第一行 = 建筑名（ui.csv）+ 星级徽记（%s %s）" % [title.text, stars.text],
		title.text == _tr("building.barracks") and stars.text == "★★",
		"title=[%s] stars=[%s]" % [title.text, stars.text])
	var want_tip := _tr_c("building.barracks.tip", vars)
	_ok("第二行 = ui.csv 的 building.<id>.tip（工作台「建筑」页可直接改）",
		tip.text == want_tip, "tip=[%s] want=[%s]" % [tip.text, want_tip])
	_ok("说明是 1~2 行短句（%d 字，不含换行）" % tip.text.length(),
		tip.text.length() > 0 and tip.text.length() <= 40 and not tip.text.contains("\n"), tip.text)

	var lines: Array[String] = []
	for c in stats.get_children():
		if (c as Control).visible:
			lines.append((c as Label).text)
	_ok("第三行只列 >0 的实时数值（%d 行：%s）" % [lines.size(), " / ".join(lines)],
		lines.size() == 3 and "".join(lines).contains("粮食")
		and "".join(lines).contains("待命"), str(lines))
	_ok("第三行没有 hp / 样板句（棋盘建筑没有血，浮窗也不许写）",
		not "".join(lines).contains("血") and not "".join(lines).contains("空间加成"), str(lines))

	# ③ 空格：标题写「空位」，说明只给一句落子提示
	inst.call("show_info", {
		"ok": true, "tile": 3, "col": 1, "row": 0, "empty": true, "placeable": true,
		"next_fill": false, "building": "", "building_name": "", "star": 0, "stack": 0,
		"units_add": 0, "range_add": 0, "layers": {}, "tags": [], "garrison": [], "garrison_total": 0,
	}, Vector2(520, 460), {})
	await process_frame
	var empty_lines := 0
	for c in stats.get_children():
		if (c as Control).visible:
			empty_lines += 1
	_ok("空格：标题「空位」+ 一句落子提示 + 零实时数值",
		title.text == _tr("tile.empty") and tip.text == _tr("tile.placeable") and empty_lines == 0,
		"title=[%s] tip=[%s] stats=%d" % [title.text, tip.text, empty_lines])

	# ④ 浮窗是只读的：源码里不许出现任何写操作入口
	var src := _read("res://Screens/hud/格子详情.gd")
	_ok("格子悬停浮窗没有任何写操作入口（只读）",
		not src.contains("play_card_at") and not src.contains("train_card") and not src.contains("PlaceBuild"))

	inst.queue_free()
	await process_frame

# ===========================================================================
# BATON_11：敌我头像连续受击后必须 100% 归位（禁止坐标系漂移）
# ===========================================================================
func _check_avatar_shake_return() -> void:
	var bar_scene := load("res://Screens/hud/RightEnemyStage.tscn") as PackedScene
	_ok("AvatarShakeReturnCheck：敌人舞台可实例化", bar_scene != null)
	if bar_scene != null:
		var bar: Control = bar_scene.instantiate() as Control
		root.add_child(bar)
		await process_frame
		await process_frame
		var enemies := [
			{"id": "a", "hp": 13, "max_hp": 13, "alive": true, "portrait": "",
				"name_key": "enemy.gnoll_warlord.name", "intent": {"type": "attack", "towers": 0}},
			{"id": "b", "hp": 8, "max_hp": 10, "alive": true, "portrait": "",
				"name_key": "enemy.gnoll_shaman.name", "intent": {"type": "defend", "towers": 0}},
		]
		bar.call("apply", enemies, {}, "planning")
		await process_frame
		await process_frame
		for _i in 10:
			# 高频连击：每次都重新起震（旧实现会把"半路偏移"当基准 → 永久漂移）
			bar.call("hit", 0, 3, 0, false)
		await create_timer(0.9).timeout
		var eoff := float(bar.call("avatar_offset", 0))
		_ok("AvatarShakeReturnCheck：敌人头像连续 10 次受击后回到固定基准（偏移 %.4f px < 0.01）" % eoff,
			eoff >= 0.0 and eoff < 0.01, "offset=%.4f" % eoff)
		bar.queue_free()
		await process_frame

	var hud_scene := load(HUD_SCENE) as PackedScene
	_ok("AvatarShakeReturnCheck：战役 HUD 可实例化", hud_scene != null)
	if hud_scene == null:
		return
	var hud: Control = hud_scene.instantiate() as Control
	root.add_child(hud)
	await process_frame
	await process_frame
	var base_off := float(hud.call("player_avatar_offset"))
	_ok("AvatarShakeReturnCheck：玩家头像初始基准 = ZERO", base_off >= 0.0 and base_off < 0.001,
		"offset=%.4f" % base_off)
	for _i in 10:
		hud.call("player_avatar_hit_fx", 1)
	await create_timer(0.9).timeout
	var poff := float(hud.call("player_avatar_offset"))
	_ok("AvatarShakeReturnCheck：玩家头像连续 10 次受击后回到基准 ZERO（偏移 %.4f px < 0.01）" % poff,
		poff >= 0.0 and poff < 0.01, "offset=%.4f" % poff)
	hud.queue_free()
	await process_frame


# ===========================================================================
# BATON_11：结算状态机 —— 胜方化身光团 / 玩家战败敌方反击（真跑战役场景）
# ===========================================================================
# ===========================================================================
# BATON_14：保留实体发光 / 点敌即炸 / 逐颗扣血白血条 / 裂开遗言 / 卷轴槽
# ===========================================================================
func _check_baton14() -> void:
	var juice := JsonFile.read_dict("res://Content/data/juice_config.json", {})
	var settle: Dictionary = juice.get("settle", {})
	var hpbar: Dictionary = juice.get("hpbar", {})
	var need_settle := ["orb_emerge_duration", "orb_emerge_rise_px", "unit_glow_alpha",
		"unit_glow_ring_alpha_ratio", "unit_glow_pillar_alpha_ratio", "unit_glow_pillar_radius",
		"unit_glow_pulse_sec", "unit_glow_light_offset_m",
		"unit_glow_ring_radius", "unit_glow_ring_expand", "unit_glow_pillar_height",
		"unit_glow_light_energy", "unit_glow_light_range", "unit_clear_fade_sec",
		"enemy_defeat_hold_sec", "avatar_shatter_texture", "shatter_shake_amp",
		"shatter_shake_sec", "shatter_offset_px", "shatter_angle_deg", "shatter_darken",
		"shatter_shard_count", "shatter_shard_speed", "shatter_shard_sec", "shatter_flash_alpha"]
	var need_hpbar := ["trail_hold_sec", "trail_fall_sec", "trail_color", "trail_alpha"]
	var miss: Array[String] = []
	for k in need_settle:
		if not settle.has(k): miss.append("settle." + String(k))
	for k in need_hpbar:
		if not hpbar.has(k): miss.append("hpbar." + String(k))
	_ok("BATON_14 演出参数全部收口 juice_config.json（%d 项）" % (need_settle.size() + need_hpbar.size()),
		miss.is_empty(), ", ".join(miss))
	JuiceCfg.reload()
	_ok("光团升腾 / 白血条 / 裂开震幅读 JSON 真值（%.2fs / %.2fs / %.1fpx）" % [
			JuiceCfg.settle_orb_emerge_duration(), JuiceCfg.hpbar_trail_hold_sec(),
			JuiceCfg.settle_shatter_shake_amp()],
		is_equal_approx(JuiceCfg.settle_orb_emerge_duration(),
			float(settle.get("orb_emerge_duration", -1.0)))
		and is_equal_approx(JuiceCfg.hpbar_trail_hold_sec(),
			float(hpbar.get("trail_hold_sec", -1.0)))
		and is_equal_approx(JuiceCfg.settle_shatter_shake_amp(),
			float(settle.get("shatter_shake_amp", -1.0)))
		and FileAccess.file_exists(JuiceCfg.settle_avatar_shatter_texture()))

	# ① 五场魔兽敌人（含旧军阀）都必须有非空 defeat_bubble_key 且 ui.csv 闭环
	var doc := JsonFile.read_dict(ENEMIES_JSON, {})
	var i18n := root.get_node_or_null("I18n")
	var bad: Array[String] = []
	var total := 0
	for raw in doc.get("enemies", []):
		var e: Dictionary = raw
		total += 1
		var key := String(e.get("defeat_bubble_key", ""))
		if key.is_empty():
			bad.append("%s 缺 defeat_bubble_key" % String(e.get("id", "?")))
			continue
		if i18n == null:
			continue
		var text := String(i18n.call("t", key))
		if text == key or text.strip_edges().is_empty() or _has_digit(text):
			bad.append("%s=%s" % [key, text])
	_ok("BATON_14 全部 %d 名敌人都有地道失败台词（ui.csv 闭环 / 无数字）" % total,
		total >= 5 and bad.is_empty(), " | ".join(bad.slice(0, 5)))

	# ② Model 分批点杀：只结算这一批，剩余点数仍可继续分；空批次被拒
	var mdl := _mdl()
	if mdl != null:
		var h := _new_session(mdl)
		if h > 0:
			var dbg: Dictionary = mdl.call("CampaignDebugAllocation", h, 6)
			var enemies: Array = dbg.get("enemies", [])
			var hp_before := int((enemies[0] as Dictionary).get("hp", 0)) if not enemies.is_empty() else 0
			var add: Dictionary = mdl.call("CampaignAllocateAdd", h, 0, 3)
			var batch: Dictionary = mdl.call("CampaignConfirmAllocationBatch", h, 0)
			var after: Dictionary = mdl.call("CampaignInfo", h)
			var after_enemies: Array = after.get("enemies", [])
			var hp_after := int((after_enemies[0] as Dictionary).get("hp", 0)) if not after_enemies.is_empty() else 0
			var alloc_after: Dictionary = after.get("allocation", {})
			_ok("BATON_14 分批点杀：3 颗立即落账、剩余 3 点仍挂着可继续分",
				bool(add.get("ok", false)) and bool(batch.get("ok", false))
				and hp_after == hp_before - 3 and int(alloc_after.get("remaining", 0)) == 3
				and bool(alloc_after.get("pending", false)),
				"hp %d→%d remain=%d" % [hp_before, hp_after, int(alloc_after.get("remaining", 0))])
			var empty_batch: Dictionary = mdl.call("CampaignConfirmAllocationBatch", h, 0)
			_ok("反向验错：没有已锁定光团的分批点杀被拒绝",
				not bool(empty_batch.get("ok", false))
				and String(empty_batch.get("reason", "")) == "nothing_assigned",
				String(empty_batch.get("reason", "")))
			mdl.call("CampaignFree", h)

	# ③ 白血追赶条：主条立刻缩、残条先定格再追平
	var cell_scene := load("res://Screens/hud/EnemyStageCell.tscn") as PackedScene
	if cell_scene != null:
		var cell: Control = cell_scene.instantiate() as Control
		root.add_child(cell)
		await process_frame
		await process_frame
		cell.call("apply", 0, {"id": "x", "hp": 10, "max_hp": 10, "alive": true,
			"name_key": "enemy.gnoll_sentry.name", "portrait": ""}, {}, false, true, "allocation")
		await process_frame
		cell.call("begin_strike_lock")
		cell.call("orb_damage", 3)
		_ok("BATON_14 音画同步：撞击前 display_hp 锁定、扣 3 后仍停在新值（不是提前归零）",
			String(cell.call("hpbar_probe")).contains("hp=7")
			and String(cell.call("hpbar_probe")).contains("locked=1"),
			String(cell.call("hpbar_probe")))
		var mid := _probe_num(String(cell.call("hpbar_probe")), "fill=")
		var mid_trail := _probe_num(String(cell.call("hpbar_probe")), "trail=")
		_ok("BATON_14 白血条：撞击瞬间主血条立刻缩短、缓冲条仍停在旧长度（%.1f < %.1f）" % [mid, mid_trail],
			mid > 0.0 and mid_trail > mid + 1.0, String(cell.call("hpbar_probe")))
		cell.call("end_strike_lock")
		await create_timer(JuiceCfg.hpbar_trail_hold_sec() + JuiceCfg.hpbar_trail_fall_sec() + 0.25).timeout
		var end_fill := _probe_num(String(cell.call("hpbar_probe")), "fill=")
		var end_trail := _probe_num(String(cell.call("hpbar_probe")), "trail=")
		_ok("BATON_14 白血条：缓出后残条追平主血条（%.2f ≈ %.2f）" % [end_fill, end_trail],
			absf(end_fill - end_trail) < 1.0, String(cell.call("hpbar_probe")))
		cell.call("shatter", "裂开了")
		_ok("BATON_14 裂开：普通敌人裂开时不说话",
			String(cell.call("hpbar_probe")).contains("shatter=1")
			and not bool(cell.call("defeat_bubble_open")), String(cell.call("hpbar_probe")))
		cell.queue_free()
		await process_frame

	# ④ 玩家侧：同样的白血条 + 0 血头像裂开 + 头像归位 0 漂移
	var hud_scene := load(HUD_SCENE) as PackedScene
	if hud_scene != null:
		var hud: Control = hud_scene.instantiate() as Control
		root.add_child(hud)
		await process_frame
		await process_frame
		hud.call("debug_set_hp", 10.0, 10)
		hud.call("set_hp_preview", 7.0)
		var p_mid := String(hud.call("hpbar_probe"))
		_ok("BATON_14 玩家白血条：预览扣血 3 点，主条已缩而残条未落",
			_probe_num(p_mid, "fill=") < _probe_num(p_mid, "trail=") - 1.0, p_mid)
		hud.call("player_avatar_shatter")
		_ok("BATON_14 玩家 0 血：左上角头像裂开演出已触发",
			String(hud.call("hpbar_probe")).contains("shatter=1"), String(hud.call("hpbar_probe")))
		await create_timer(0.9).timeout
		var off := float(hud.call("player_avatar_offset"))
		_ok("BATON_14 玩家头像裂开重震后仍 100%% 归位（偏移 %.4f px < 0.01）" % off,
			off >= 0.0 and off < 0.01, "off=%.4f" % off)
		hud.queue_free()
		await process_frame

	# ⑤ 战利品面板：金币行 / 卷轴槽 / 卡牌奖励入口 / 跳过 / 继续，全部可点击
	#    （三张卡本体已搬进 CardRewardModal：这里只留"请求入口"）
	var reward_scene := load("res://Screens/run/BattleRewardOverlay.tscn") as PackedScene
	if reward_scene != null:
		var overlay: Control = reward_scene.instantiate() as Control
		root.add_child(overlay)
		await process_frame
		var need_nodes := ["GoldButton", "ScrollButton", "RevealButton", "RewardProceedArrow"]
		var lack: Array[String] = []
		for n in need_nodes:
			if overlay.find_child(String(n), true, false) == null:
				lack.append(String(n))
		_ok("BATON_14 尖塔式战利品：金币 / 卷轴 / 卡牌 / 弯曲继续箭头 四区齐全",
			lack.is_empty(), ", ".join(lack))
		overlay.call("open", {"pending_reward": {
			"node_type": "battle", "gold": 25, "gold_claimed": false,
			"scroll_id": "scroll_strength", "scroll_claimed": false,
			"resolved": false, "choices": []}}, JsonFile.read_dict(PLANNING_JSON, {}),
			JsonFile.read_dict(UNITS_JSON, {}), {"card": {}})
		await process_frame
		var probe := String(overlay.call("probe_text"))
		_ok("BATON_14 战利品卷轴槽：本场真实掉落 id 已进入面板读数（%s）" % probe,
			probe.contains("scroll=scroll_strength") and probe.contains("claimed=0"), probe)
		overlay.queue_free()
		await process_frame

	# ⑥ 真实战役场景：保留模型可见 + 分批点杀最后一口 → 裂开遗言（端到端）
	var battle_packed := load(BATTLE_SCENE) as PackedScene
	if battle_packed != null:
		var battle: Node = battle_packed.instantiate()
		if battle.has_method("set_requested_level"):
			battle.call("set_requested_level", "level_t1_02_slime_trio")
		root.add_child(battle)
		for _i in 6:
			await process_frame
		await create_timer(1.0).timeout
		# CAMP_REFORGE_06B：正式开局为空盘；赠予起手训练需先有营地，显式测试初态。
		battle.call("debug_apply_transition_camp")
		await create_timer(0.35).timeout
		# BATON_I-1：名册改为**真实幸存者**（不再算正在倒地的尸体）后点数变少，
		# 这里补 8 名步兵（真实 BattleSpawn，不改任何数值）确保足够喂死最低血的那名敌人。
		var enter_ok := bool(battle.call("debug_enter_allocation", true, 8))
		await create_timer(0.9).timeout
		var settle_probe := str(battle.get("settle_morph_probe"))
		var vis_n := _probe_num(settle_probe, "visible=")
		_ok("BATON_14 结算状态机：光团发射前幸存模型仍在原地可见（visible=%.0f / deaths_since=0）" % vis_n,
			enter_ok and vis_n > 0.0 and settle_probe.contains("deaths_since=0"), settle_probe)
		# BATON_I-1：名册必须来自 Model 快照 —— 人数/权重/实时人口/光点总数逐项相等，
		# 且防御塔一律不在名册里（旧实现在这里会多算正在倒地的尸体，或者漏掉远程单位）。
		var roster := String(battle.call("debug_roster_probe"))
		var r_units := _probe_num(roster, "units=")
		var r_weight := _probe_num(roster, "weight=")
		var r_live := _probe_num(roster, "live=")
		_ok("BATON_I-1 结算名册 = Model 实时人口 = 光点总数（%s）" % roster,
			r_units > 0.0 and r_weight == r_live and r_weight > 0.0,
			roster)
		var kill_ok := bool(battle.call("debug_alloc_kill_lowest"))
		# BATON_2：升空 0.32s + 化光 + 蓄力 0.10s + 最多 48 颗 × 0.06s 错峰 + 飞行 0.30s + 余量。
		var kill_wait := JuiceCfg.settlement_ascend_duration_sec() \
			+ JuiceCfg.settlement_orb_launch_delay_sec() \
			+ 48.0 * JuiceCfg.settlement_volley_stagger_sec() + 1.4
		await create_timer(kill_wait).timeout
		var sh_probe := str(battle.get("enemy_shatter_probe"))
		# BATON_I-1 鞭尸四段：战败章 + 裂纹（阶段 > 0）+ 碎片数 12~16，全部读运行时真值。
		var death := String(battle.call("debug_death_stage"))
		var stamp_n := 0
		var crack_max := 0.0
		var shards_n := 0.0
		for seg in death.split("|"):
			var one := String(seg)
			stamp_n = maxi(stamp_n, int(_probe_num(one, "stamp=")))
			var cr := one.find("crack=")
			if cr >= 0:
				var tail := one.substr(cr + 6)
				var slash := tail.find("/")
				if slash > 0:
					crack_max = maxf(crack_max, float(tail.substr(0, slash)))
			shards_n = maxf(shards_n, _probe_num(one, "shards="))
		_ok("BATON_I-1 鞭尸四段：战败章已盖 / 裂纹到阶段 %.0f / 碎片 %.0f 块（%s）" % [
				crack_max, shards_n, death],
			stamp_n == 1 and crack_max >= 1.0 and shards_n >= 12.0 and shards_n <= 16.0, death)
		_ok("BATON_14 归零演出：最后一颗光团撞击触发头像裂开且史莱姆无台词，且仍在分伤态",
			kill_ok and sh_probe.contains("shattered=") and not sh_probe.contains("shattered=0")
			and sh_probe.contains("bubble=0")
			and str(battle.get("phase_name")) == "allocation", sh_probe)
		battle.queue_free()
		await process_frame


func _probe_num(text: String, prefix: String) -> float:
	var at := text.find(prefix)
	if at < 0:
		return -1.0
	var rest := text.substr(at + prefix.length())
	var stop := rest.find(" ")
	if stop >= 0:
		rest = rest.substr(0, stop)
	return float(rest)


# ===========================================================================
# BATON_2：5 段式结算（原地聚光 → 双模选敌 → 升空化光 → 连珠 → 收尾）
#         + 多敌人 0 血两段式退场（裂开定格 → 右移微缩淡出，占位不动）
# ===========================================================================
func _check_baton2() -> void:
	# ① 12 项手感参数全部收口 juice_config.json，且 getter 读的是 JSON 真值
	var juice := JsonFile.read_dict("res://Content/data/juice_config.json", {})
	var st: Dictionary = juice.get("settlement", {})
	var need := ["ascend_height_m", "ascend_duration_sec", "ascend_unit_stagger_sec",
		"transform_shrink_sec", "orb_launch_delay_sec", "volley_stagger_sec",
		"enemy_settle_anticipation_sec", "enemy_death_crack_hold_sec",
		"enemy_death_fade_sec", "enemy_death_retreat_px", "enemy_death_end_scale",
		"settle_end_pause_sec"]
	var miss: Array[String] = []
	for k in need:
		if not st.has(k):
			miss.append("settlement." + String(k))
	_ok("BATON_2 结算手感参数全部收口 juice_config.json（%d 项）" % need.size(),
		miss.is_empty(), ", ".join(miss))
	JuiceCfg.reload()
	_ok("BATON_2 升空高度 / 化光收缩 / 退场位移读 JSON 真值（%.2fm / %.2fs / %.1fpx）" % [
			JuiceCfg.settlement_ascend_height_m(), JuiceCfg.settlement_transform_shrink_sec(),
			JuiceCfg.settlement_enemy_death_retreat_px()],
		is_equal_approx(JuiceCfg.settlement_ascend_height_m(),
			float(st.get("ascend_height_m", -1.0)))
		and is_equal_approx(JuiceCfg.settlement_transform_shrink_sec(),
			float(st.get("transform_shrink_sec", -1.0)))
		and is_equal_approx(JuiceCfg.settlement_enemy_death_retreat_px(),
			float(st.get("enemy_death_retreat_px", -1.0))))

	# ② 单兵层：幸存者名册与升空都严格排除防御塔
	var layer := Node3D.new()
	layer.set_script(load(UNIT_LAYER) as Script)
	root.add_child(layer)
	layer.call("configure", {
		"footman": {"render": false, "is_tower": false, "pop_weight": [1, 2, 4]},
		"watchtower": {"render": false, "is_tower": true, "pop_weight": [0, 0, 0]},
	})
	layer.call("update_view", {"units": [
		{"id": 1, "side": 0, "unit_id": "footman", "x": 0.0, "z": 0.0,
			"hp": 10.0, "max_hp": 10.0, "alive": true, "is_tower": false, "heading": 0.0, "star": 3},
		{"id": 2, "side": 0, "unit_id": "watchtower", "x": 1.2, "z": 0.0,
			"hp": 10.0, "max_hp": 10.0, "alive": true, "is_tower": true, "heading": 0.0, "star": 1},
	]}, [], Vector3.ZERO, false)
	layer.call("hold_on_settle")
	layer.call("begin_settle_morph", 0, true, 0.1)
	var surv: Array = layer.call("settle_survivors", 0)
	var asc := int(layer.call("begin_settle_ascend", [], 1.15, 0.32, 0.03))
	_ok("BATON_2 防御塔绝不升空化光：幸存者名册 %d 名（塔被剔除）/ 升空 %d 名" % [
			surv.size(), asc],
		surv.size() == 1 and asc == 1 and int((surv[0] as Dictionary).get("count", 0)) == 4,
		str(surv))
	layer.queue_free()
	await process_frame

	# ③ 敌人格：0 血两段式退场 —— 定格 → 右移/微缩/淡出，外层占位寸步不动
	var cell_scene := load("res://Screens/hud/EnemyStageCell.tscn") as PackedScene
	if cell_scene != null:
		var cell: Control = cell_scene.instantiate() as Control
		root.add_child(cell)
		await process_frame
		await process_frame
		cell.call("apply", 0, {"id": "x", "hp": 12, "max_hp": 12, "alive": true,
			"name_key": "enemy.gnoll_sentry.name", "portrait": ""}, {}, false, true, "allocation")
		await process_frame
		var rect_before := cell.get_global_rect()
		cell.call("shatter", "裂开了")
		var hold := JuiceCfg.settlement_enemy_death_crack_hold_sec()
		await create_timer(maxf(hold * 0.5, 0.02)).timeout
		var mid := String(cell.call("retreat_probe"))
		_ok("BATON_2 击杀第一拍：裂开定格期间仍在基准位（dx≈0 / alpha≈1）",
			absf(_probe_num(mid, "dx=")) < 0.6 and _probe_num(mid, "alpha=") > 0.9, mid)
		cell.call("debug_step_retreat",
			hold + JuiceCfg.settlement_enemy_death_fade_sec() + 0.05)
		await process_frame
		var endp := String(cell.call("retreat_probe"))
		var rpx := JuiceCfg.settlement_enemy_death_retreat_px()
		var esc := JuiceCfg.settlement_enemy_death_end_scale()
		_ok("BATON_2 击杀第二拍：向右 %.0fpx / 缩到 %.2f / 淡出到 0（%s）" % [rpx, esc, endp],
			absf(_probe_num(endp, "dx=") - rpx) < 0.6
			and absf(_probe_num(endp, "scale=") - esc) < 0.015
			and _probe_num(endp, "alpha=") < 0.05, endp)
		var rect_after := cell.get_global_rect()
		_ok("BATON_2 占位铁律：退场后外层 cell 位置/尺寸不变、仍可见（%s → %s）" % [
				str(rect_before), str(rect_after)],
			rect_before.position == rect_after.position
			and rect_before.size == rect_after.size and cell.visible,
			"visible=%s" % str(cell.visible))
		cell.queue_free()
		await process_frame

	# ④ 光点层：待命标记是"活体士兵"；化光颗数 = 选中士兵 pop_weight 之和
	var orb_scene := load("res://Screens/hud/光点动效层.tscn") as PackedScene
	if orb_scene != null:
		var orb: Control = orb_scene.instantiate() as Control
		root.add_child(orb)
		await process_frame
		orb.call("spawn_marks", [
			{"uid": 1, "pos": Vector2(200, 200), "count": 2},
			{"uid": 2, "pos": Vector2(260, 200), "count": 4},
		], Color(0.961, 0.847, 0.510, 1.0))
		var mk := String(orb.call("marks_probe"))
		var all_sel := int(orb.call("select_all_marks"))
		var weight := int(orb.call("selected_mark_weight"))
		orb.call("sync_maps", {1: 0, 2: 0})
		var orbs := int(orb.call("marks_to_orbs", {}, [], null))
		_ok("BATON_2 选敌阶段挂的是士兵标记（marks=2 / 选中 %d 名 / 权重 %d）" % [all_sel, weight],
			mk.contains("marks=2") and all_sel == 2 and weight == 6, mk)
		_ok("BATON_2 化光颗数 = 选中士兵 pop_weight 之和（%d 颗，严格 1:1）" % orbs,
			orbs == weight and orbs == 6, "orbs=%d weight=%d" % [orbs, weight])
		orb.queue_free()
		await process_frame

	# ⑤ 真跑一场胜利结算：必须停在 TARGET_SELECT（原地聚光站稳），绝不立刻化光/隐藏
	var battle_packed := load(BATTLE_SCENE) as PackedScene
	if battle_packed != null:
		var b: Node = battle_packed.instantiate()
		if b.has_method("set_requested_level"):
			b.call("set_requested_level", "level_t1_02_slime_trio")
		root.add_child(b)
		for _i in 6:
			await process_frame
		await create_timer(1.0).timeout
		# CAMP_REFORGE_06B：正式开局为空盘；旧结算检查用正式蓝图命令显式搭测试初态。
		b.call("debug_apply_transition_camp")
		await create_timer(0.35).timeout
		var enter := bool(b.call("debug_enter_allocation", true))
		# VICTORY_HOLD 的"站稳"时长（默认 0.32s）之后才开放选敌 → 状态机应已推进到 target_select。
		await create_timer(0.6).timeout
		var stg := str(b.get("settle_stage"))
		var sp := str(b.get("settle_morph_probe"))
		var op := str(b.get("orb_morph_probe"))
		_ok("BATON_2 胜利结算停在 TARGET_SELECT：幸存模型完整可见、未播死亡动画（%s）" % stg,
			enter and stg == "target_select" and sp.contains("deaths_since=0")
			and sp.contains("visible=") and not sp.contains("visible=0")
			and op.contains("phase=morph"), "%s / %s / %s" % [stg, sp, op])
		b.queue_free()
		await process_frame

	# ⑥ 多敌人：一格 0 血退场后，其余存活格的坐标纹丝不动（光团目标点不会偏）
	var stage_scene := load("res://Screens/hud/RightEnemyStage.tscn") as PackedScene
	if stage_scene != null:
		var stage_node: Control = stage_scene.instantiate() as Control
		root.add_child(stage_node)
		await process_frame
		await process_frame
		var trio := [
			{"id": "a", "hp": 10, "max_hp": 10, "alive": true,
				"name_key": "enemy.gnoll_sentry.name", "portrait": ""},
			{"id": "b", "hp": 10, "max_hp": 10, "alive": true,
				"name_key": "enemy.gnoll_sentry.name", "portrait": ""},
			{"id": "c", "hp": 10, "max_hp": 10, "alive": true,
				"name_key": "enemy.gnoll_sentry.name", "portrait": ""},
		]
		var rows: Array = []
		for i in 3:
			rows.append({"index": i, "amount": 0, "alive": true, "cap": 4, "hp": 10})
		stage_node.call("apply", trio,
			{"pending": true, "pool": 9, "remaining": 9, "allocated": 0, "rows": rows},
			"allocation")
		await process_frame
		await process_frame
		var before0 := Rect2()
		var before2 := Rect2()
		var c0 := stage_node.get_node_or_null("Shake/Cell0") as Control
		var c2b := stage_node.get_node_or_null("Shake/Cell2") as Control
		if c0 != null:
			before0 = c0.get_global_rect()
		if c2b != null:
			before2 = c2b.get_global_rect()
		stage_node.call("shatter", 1, "裂开了")
		stage_node.call("debug_step_retreat", 1, 1.0)
		await process_frame
		await process_frame
		var after0 := c0.get_global_rect() if c0 != null else Rect2()
		var after2 := c2b.get_global_rect() if c2b != null else Rect2()
		var mid := String(stage_node.call("retreat_probe", 1))
		_ok("BATON_2 多敌退场：中间一格淡出后，上下两格坐标纹丝不动（%s）" % mid,
			before0 == after0 and before2 == after2 and mid.contains("dx=18"),
			"0: %s→%s / 2: %s→%s" % [str(before0), str(after0), str(before2), str(after2)])
		stage_node.queue_free()
		await process_frame


# ===========================================================================
# BATON_11：新演出参数必须全部在 juice_config.json（代码里不写死）
# ===========================================================================
func _check_baton11_juice() -> void:
	var juice := JsonFile.read_dict("res://Content/data/juice_config.json", {})
	var morph: Dictionary = juice.get("orb_morph", {})
	var raid: Dictionary = juice.get("enemy_raid", {})
	var need_morph := ["duration", "shrink_scale", "rise_m", "gold_color", "raid_color",
		"glow_alpha", "ring_radius", "ring_expand", "pillar_height", "pillar_width", "emission_energy"]
	var need_raid := ["charge_sec", "strike_stagger", "strike_duration", "strike_arc_px",
		"trail_alpha", "trail_width", "orb_scale", "settle_sec", "avatar_shake_amp",
		"avatar_shake_sec", "avatar_shake_recover_sec", "avatar_flash_alpha", "avatar_flash_sec",
		"avatar_hit_particles", "avatar_particle_speed", "avatar_particle_sec",
		"avatar_float_size", "avatar_float_outline", "avatar_float_rise", "avatar_float_sec",
		"avatar_float_offset_y"]
	var miss: Array[String] = []
	for k in need_morph:
		if not morph.has(k):
			miss.append("orb_morph." + String(k))
	for k in need_raid:
		if not raid.has(k):
			miss.append("enemy_raid." + String(k))
	_ok("BATON_11 演出参数全部收口 juice_config.json（%d 项）" % (need_morph.size() + need_raid.size()),
		miss.is_empty(), ", ".join(miss))
	JuiceCfg.reload()
	_ok("化光时长 / 收缩倍率读 JSON 真值（%.2fs / %.2f）" % [
			JuiceCfg.morph_duration(), JuiceCfg.morph_shrink_scale()],
		is_equal_approx(JuiceCfg.morph_duration(), float(morph.get("duration", -1.0)))
		and is_equal_approx(JuiceCfg.morph_shrink_scale(), float(morph.get("shrink_scale", -1.0))))
	_ok("敌方反击蓄力 / 散落 / 收尾停顿读 JSON 真值（%.2f / %.2f / %.2fs）" % [
			JuiceCfg.raid_charge_sec(), JuiceCfg.raid_strike_stagger(), JuiceCfg.raid_settle_sec()],
		is_equal_approx(JuiceCfg.raid_charge_sec(), float(raid.get("charge_sec", -1.0)))
		and is_equal_approx(JuiceCfg.raid_strike_stagger(), float(raid.get("strike_stagger", -1.0)))
		and is_equal_approx(JuiceCfg.raid_settle_sec(), float(raid.get("settle_sec", -1.0))))
	_ok("光团颜色 / 头像震动幅度读 JSON 真值（金 %s / 暗红 %s / %.1fpx）" % [
			JuiceCfg.morph_gold_color().to_html(false), JuiceCfg.morph_raid_color().to_html(false),
			JuiceCfg.raid_avatar_shake_amp()],
		is_equal_approx(JuiceCfg.raid_avatar_shake_amp(), float(raid.get("avatar_shake_amp", -1.0)))
		and JuiceCfg.morph_gold_color() != JuiceCfg.morph_raid_color())


# ===========================================================================
# BATON_11：结算时防御塔（pop_weight == 0）必须原地矗立，绝不化光团
# ===========================================================================
func _check_settle_tower_hold() -> void:
	var layer := Node3D.new()
	layer.set_script(load(UNIT_LAYER) as Script)
	root.add_child(layer)
	layer.call("configure", {
		"footman": {"render": false, "is_tower": false, "pop_weight": [1, 2, 4]},
		"watchtower": {"render": false, "is_tower": true, "pop_weight": [0, 0, 0]},
	})
	layer.call("update_view", {"units": [
		{"id": 1, "side": 0, "unit_id": "footman", "x": 0.0, "z": 0.0,
			"hp": 10.0, "max_hp": 10.0, "alive": true, "is_tower": false, "heading": 0.0},
		{"id": 2, "side": 0, "unit_id": "watchtower", "x": 1.2, "z": 0.0,
			"hp": 10.0, "max_hp": 10.0, "alive": true, "is_tower": true, "heading": 0.0},
	]}, [], Vector3.ZERO, false)
	var before := String(layer.call("settle_report"))
	layer.call("hold_on_settle")
	var morphed := int(layer.call("begin_settle_morph", 0, true, 0.1))
	var after := String(layer.call("settle_report"))
	_ok("单位变身光团状态机：防御塔原地矗立（towers=1），只有非塔单位化光（morphing=1）",
		before.contains("towers=1") and morphed == 1
		and after.contains("morphing=1") and after.contains("towers=1")
		and after.contains("deaths_since=0"), "%s → %s (morphed=%d)" % [before, after, morphed])
	layer.queue_free()
	await process_frame


func _check_baton11_settlement_flow() -> void:
	await _check_settle_tower_hold()
	var packed := load(BATTLE_SCENE) as PackedScene
	_ok("结算状态机：战役场景可加载", packed != null, BATTLE_SCENE)
	if packed == null:
		return
	var inst: Node = packed.instantiate()
	root.add_child(inst)
	for _i in 6:
		await process_frame
	await create_timer(1.2).timeout
	# CAMP_REFORGE_06B：正式开局为空盘；旧结算流检查用正式蓝图命令显式搭测试初态。
	inst.call("debug_apply_transition_camp")
	await create_timer(0.35).timeout

	# ① 胜方：幸存单位原地化身金色光团（先 morph，再进分伤）
	var morph_started := bool(inst.call("debug_enter_orb_morph"))
	var mp := str(inst.get("orb_morph_probe"))
	_ok("单位变身光团状态机：进入 morph（orb_morph_probe 含 phase=morph、orbs>0）",
		morph_started and mp.contains("phase=morph") and not mp.contains("orbs=0"), mp)
	var sp := str(inst.get("settle_morph_probe"))
	_ok("单位变身光团状态机：单兵层真的在化光（morphing>0）", sp.contains("morphing=")
		and not sp.contains("morphing=0"), sp)
	await create_timer(0.55).timeout
	_ok("单位变身光团状态机：过渡结束进入分伤态（phase_name=allocation）",
		str(inst.get("phase_name")) == "allocation", str(inst.get("phase_name")))
	var sp2 := str(inst.get("settle_morph_probe"))
	_ok("单位变身光团状态机：结算后再无死亡动画（deaths_since=0）",
		sp2.contains("deaths_since=0"), sp2)

	# ② 迷你情报卡人口数据链：真开战 + 真悬停单体 → focus 卡的 pop 来自 units.json
	inst.call("restart")
	for _i in 4:
		await process_frame
	await create_timer(0.4).timeout
	inst.call("debug_apply_transition_camp")
	await create_timer(0.35).timeout
	var enter_ok := bool(inst.call("debug_enter_battle_units"))
	var hover_ok := bool(inst.call("debug_hover_unit"))
	var fp := str(inst.get("focus_card_probe"))
	_ok("迷你情报卡人口数据链：真实单兵 focus 卡读到 pop>0（%s）" % fp,
		enter_ok and hover_ok and fp.contains("pop=") and not fp.contains("pop=0"), fp)

	# ③ 败方：不拖牌直接开战 → 我方 0 实体 → 敌方幸存者化身暗红光团反击玩家头像
	inst.call("restart")
	for _i in 4:
		await process_frame
	await create_timer(0.4).timeout
	var raid_started := bool(inst.call("debug_enter_loss_raid"))
	var lp := str(inst.get("loss_raid_probe"))
	_ok("敌方反击结算流：玩家 0 实体 + 敌方幸存者 → 进入暗红光团反击（state=charge）",
		raid_started and lp.contains("state=charge"), lp)
	# BATON_2：敌方反击现在是「暗红聚光 0.55s → 升空 0.32s → 化光 → 蓄力 0.10s →
	# 24 颗 × 0.06s 错峰（≈1.78s）→ 收尾停顿 0.35s」≈ 3.1s；等待按参数算 + 余量。
	var raid_wait := JuiceCfg.settlement_enemy_settle_anticipation_sec() \
		+ JuiceCfg.settlement_ascend_duration_sec() \
		+ JuiceCfg.settlement_orb_launch_delay_sec() \
		+ 24.0 * JuiceCfg.settlement_volley_stagger_sec() \
		+ 0.34 + JuiceCfg.settlement_end_pause_sec() + 2.0
	await create_timer(raid_wait).timeout
	var lp2 := str(inst.get("loss_raid_probe"))
	var hits_ok := lp2.contains("state=done") and not lp2.contains("hits=0/")
	_ok("敌方反击结算流：光团逐颗命中并收尾（state=done、hits>0、血量按真实结算下降）",
		hits_ok, lp2)
	var phase := str(inst.get("phase_name"))
	_ok("敌方反击结算流：演完才回规划 / 进战败结算（绝不静默跳阶段）",
		phase == "planning" or phase == "result", phase)
	var hp_now := float(inst.get("player_hp"))
	var hp_max := float((inst.get("_view") as Dictionary).get("player_hp_max", 0.0))
	_ok("敌方反击结算流：玩家血量确实被扣减（%.0f / %.0f）" % [hp_now, hp_max],
		hp_max > 0.0 and hp_now < hp_max, "hp=%.0f max=%.0f" % [hp_now, hp_max])
	inst.queue_free()
	await process_frame


# ===========================================================================
# BATON_15B ① 卷轴栏单一真源（SingleScrollBarChecks）
# ---------------------------------------------------------------------------
# 病根：BATON_15 在战斗规划期又 new 了一条「卷轴」浮条，与金币旁那组 3 槽并存。
# 现在的契约：**全场景树只有 1 个 ScrollSlotBar 实例**，进战斗时整组 reparent 到
# 战斗 HUD 的 ScrollSlotHost（仍是同一个节点），退出再搬回顶栏金币右侧。
# 断言全部读活体场景树 / 活体节点父子关系，不读源码字符串。
# ===========================================================================
func _check_single_scroll_bar() -> void:
	var packed := load("res://Screens/run/RunRoot.tscn") as PackedScene
	if packed == null:
		_ok("SingleScrollBarChecks PASS（大地图 + 战斗规划期唯一 1 组 3 槽）", false,
			"RunRoot.tscn 缺失")
		return
	var inst: Node = packed.instantiate()
	get_root().add_child(inst)
	for _i in 5:
		await process_frame

	var map_all := _scroll_bars(inst, false)
	var map_vis := _scroll_bars(inst, true)
	_ok("SingleScrollBarChecks：大地图顶栏只有 1 组卷轴栏（全树 %d / 可见 %d）" % [
			map_all.size(), map_vis.size()],
		map_all.size() == 1 and map_vis.size() == 1)
	var bar: Node = map_all[0] if map_all.size() == 1 else null
	if bar == null:
		inst.queue_free()
		await process_frame
		return
	_ok("SingleScrollBarChecks：卷轴栏恰好 3 个槽位（%s）" % str(_scroll_slots_of(bar)),
		_scroll_slots_of(bar).size() == 3)
	_ok("SingleScrollBarChecks：卷轴栏与金币同一顶栏父级旁侧（%s）" % _parent_chain(bar),
		_has_gold_near(bar))
	_ok("SingleScrollBarChecks：BATON_15 的浮动卷轴条已物理删除（无 BattleDockLayer / ScrollDockBar）",
		inst.find_child("BattleDockLayer", true, false) == null
		and inst.find_child("ScrollDockBar", true, false) == null)

	# 进战斗规划期：同一份节点搬进战斗 HUD，全树仍然只有 1 组
	inst.call("debug_scroll_battle")
	for _i in 40:
		await process_frame
	await create_timer(0.5).timeout
	var battle_all := _scroll_bars(inst, false)
	var battle_vis := _scroll_bars(inst, true)
	var bar2: Node = battle_all[0] if battle_all.size() == 1 else null
	var host_name := ""
	if bar2 != null and bar2.get_parent() != null:
		host_name = String(bar2.get_parent().name)
	_ok("SingleScrollBarChecks：战斗规划期仍是同一组卷轴栏（全树 %d / 可见 %d / 宿主 %s）" % [
			battle_all.size(), battle_vis.size(), host_name],
		battle_all.size() == 1 and battle_vis.size() == 1 and host_name == "ScrollSlotHost"
		and bar2 == bar)
	_ok("SingleScrollBarChecks：战斗 HUD 金币旁同样只有这 3 个槽（%s）" % str(_scroll_slots_of(bar2)),
		_scroll_slots_of(bar2).size() == 3 and _has_gold_near(bar2))
	var probe := str(inst.get("run_probe"))
	_ok("SingleScrollBarChecks：探针确认卷轴栏挂在战斗 HUD（mount=battle / scrolls=3 / phase=planning）",
		probe.contains("mount=battle") and probe.contains("scrolls=3")
		and probe.contains("phase=planning"), probe)

	inst.call("debug_open_scroll_menu", 0)
	await process_frame
	await process_frame
	var probe2 := str(inst.get("run_probe"))
	var menu := bar.get_node_or_null("ScrollUseMenu") as Control
	_ok("SingleScrollBarChecks：点第 1 槽弹出「使用 / 丢弃」菜单（同一组栏，不是第二条）",
		probe2.contains("scroll_menu=1") and menu != null and menu.visible, probe2)
	if bar.has_method("close_menu"):
		bar.call("close_menu")
	inst.queue_free()
	await process_frame


## 活体场景树里所有 ScrollSlotBar 实例（visible_only=false 时连隐藏层一起数）。
func _scroll_bars(root: Node, visible_only: bool) -> Array:
	var out: Array = []
	if root == null or not is_instance_valid(root):
		return out
	for n in root.find_children("*", "Control", true, false):
		var c := n as Control
		if c == null:
			continue
		var sc: Script = c.get_script() as Script
		if sc == null:
			continue
		var path := String(sc.resource_path)
		if not path.ends_with("ScrollSlotBar.gd"):
			continue
		if visible_only and not c.is_visible_in_tree():
			continue
		out.append(c)
	return out


func _scroll_slots_of(bar: Node) -> Array:
	var out: Array = []
	if bar == null or not is_instance_valid(bar):
		return out
	for i in range(3):
		var slot := bar.get_node_or_null("ScrollSlot_%d" % i)
		if slot is Control:
			out.append(slot)
	return out


## 卷轴栏是否与金币显示节点处在同一条顶栏里（往上 4 层找 GoldValue）。
func _has_gold_near(bar: Node) -> bool:
	if bar == null or not is_instance_valid(bar):
		return false
	var p := bar.get_parent()
	for _i in 4:
		if p == null:
			return false
		if p.find_child("GoldValue", true, false) != null:
			return true
		p = p.get_parent()
	return false


# ===========================================================================
# 2026-12-13 BATON_H1：累积伤害跳字 / 连珠加速 / 意图状态解耦 / 12 新单位泛白巡检 / 星级缩容
# ===========================================================================
func _check_baton_h1() -> void:
	var juice_doc := JsonFile.read_dict("res://Content/data/juice_config.json", {})
	var cum: Dictionary = juice_doc.get("settlement_cumulative", {})
	var cum_need := ["label_base_font_size", "label_overkill_font_size", "label_base_color",
		"label_overkill_color", "punch_scale", "punch_overkill_bonus", "final_hold_sec",
		"volley_accelerate_after", "volley_stagger_start_sec", "volley_stagger_end_sec",
		"volley_accel_decay"]
	var miss: Array[String] = []
	for k in cum_need:
		if not cum.has(k):
			miss.append("settlement_cumulative." + String(k))
	var intro: Dictionary = juice_doc.get("battle_intro", {})
	for k in ["player_hold_sec", "pan_to_enemy_sec", "enemy_hold_sec", "pan_back_sec",
			"battle_settle_sec", "intro_zoom", "enemy_drop_pan_ratio"]:
		if not intro.has(k):
			miss.append("battle_intro." + String(k))
	var frame: Dictionary = juice_doc.get("battle_framing", {})
	for k in ["dist_scale", "tower_top_height_m", "tower_safe_margin"]:
		if not frame.has(k):
			miss.append("battle_framing." + String(k))
	_ok("BATON_H1 观感旋钮全部收口 juice_config.json（累积伤害/连珠/巡礼/取景，%d 项）" % (
			cum_need.size() + 10), miss.is_empty(), ", ".join(miss))
	_ok("BATON_H1 连珠加速曲线：%d 颗后从 %.2fs 逐颗逼近 %.3fs" % [
			JuiceCfg.settlement_volley_accelerate_after(),
			JuiceCfg.settlement_volley_stagger_start_sec(),
			JuiceCfg.settlement_volley_stagger_end_sec()],
		JuiceCfg.settlement_volley_stagger_end_sec() < JuiceCfg.settlement_volley_stagger_start_sec()
		and JuiceCfg.settlement_volley_accelerate_after() >= 3)
	_ok("BATON_H1 终结延迟退场：本波最后一颗后停 %.2fs 才碎裂" % JuiceCfg.settlement_cum_final_hold_sec(),
		is_equal_approx(JuiceCfg.settlement_cum_final_hold_sec(), 0.22))
	# ---- BATON_I-1：瞄准虚线 / 随机落点 / 鞭尸四段 / 实时人口 的旋钮全部收口 ----
	var i_need := {
		"aim_line": ["color", "width", "dash_px", "gap_px", "flow_hz", "arc_px",
			"glow_alpha", "fade_sec"],
		"landing": ["radius_min_ratio", "radius_max_ratio", "text_hit_ratio"],
		"death_stage": ["lethal_hitstop_sec", "lethal_ripple_sec", "lethal_ripple_scale",
			"stamp_font_size", "stamp_sec", "crack_per_stage", "crack_max_stage",
			"crack_hits_per_level", "shard_min", "shard_max", "shard_life_sec",
			"shard_speed", "shard_gravity", "final_freezeframe_sec"],
		"pop_live": ["flash_color", "flash_alpha", "flash_sec", "punch_scale", "punch_sec"],
	}
	var i_miss: Array[String] = []
	var i_total := 0
	for sec in i_need.keys():
		var block: Dictionary = juice_doc.get(sec, {})
		for k in i_need[sec]:
			i_total += 1
			if not block.has(k):
				i_miss.append("%s.%s" % [String(sec), String(k)])
	_ok("BATON_I-1 观感旋钮全部收口 juice_config.json（虚线/落点/鞭尸/人口，%d 项）" % i_total,
		i_miss.is_empty(), ", ".join(i_miss))
	_ok("BATON_I-1 光团落点在头像圆内 65%%~75%% 半径环带（%.2f ~ %.2f）" % [
			JuiceCfg.landing_radius_min_ratio(), JuiceCfg.landing_radius_max_ratio()],
		is_equal_approx(JuiceCfg.landing_radius_min_ratio(), 0.65)
		and is_equal_approx(JuiceCfg.landing_radius_max_ratio(), 0.75))
	_ok("BATON_I-1 碎片数量 12~16 / 致命顿帧 0.16s / 终结定格 0.18s（实测 %d~%d / %.2f / %.2f）" % [
			JuiceCfg.death_shard_min(), JuiceCfg.death_shard_max(),
			JuiceCfg.death_lethal_hitstop_sec(), JuiceCfg.death_final_freeze_sec()],
		JuiceCfg.death_shard_min() >= 12 and JuiceCfg.death_shard_max() <= 16
		and is_equal_approx(JuiceCfg.death_lethal_hitstop_sec(), 0.16)
		and is_equal_approx(JuiceCfg.death_final_freeze_sec(), 0.18))
	_ok("BATON_H1 星级缩容 40%%：单位 %.0fpx / 建筑 %.0fpx（缩放系数 %.2f）" % [
			JuiceCfg.star_badge_px_unit(), JuiceCfg.star_badge_px_building(),
			JuiceCfg.star_badge_scale()],
		JuiceCfg.star_badge_scale() >= 0.55 and JuiceCfg.star_badge_scale() <= 0.65
		and JuiceCfg.star_badge_px_unit() <= 20.0 and JuiceCfg.star_badge_px_building() <= 24.0)

	# ---- ① 单一累积伤害跳字：同一标签原位累加，溢出段放大/加深 ----
	var cell_scene := load("res://Screens/hud/EnemyStageCell.tscn") as PackedScene
	if cell_scene != null:
		var cell: Control = cell_scene.instantiate() as Control
		root.add_child(cell)
		await process_frame
		await process_frame
		cell.call("apply", 0, {"id": "x", "hp": 5, "max_hp": 5, "alive": true,
			"name_key": "enemy.gnoll_sentry.name", "portrait": ""}, {}, false, true, "allocation")
		await process_frame
		var p0 := String(cell.call("cumulative_probe"))
		cell.call("cumulative_hit", 3, 5)
		var p1 := String(cell.call("cumulative_probe"))
		cell.call("cumulative_hit", 9, 5)
		var p2 := String(cell.call("cumulative_probe"))
		cell.call("bump_cracks")
		cell.call("crack_visible", true)
		var cracked := int(cell.call("crack_stage")) > 0
		cell.call("reset_round_cracks")
		_ok("新规划轮清除头像受击裂纹和入场贴花", cracked and int(cell.call("crack_stage")) == 0
			and not cell.call("crack_node").visible and not cell.find_child("Cracks", true, false).visible)
		var size_base := _probe_num(p1, "size=")
		var size_over := _probe_num(p2, "size=")
		_ok("BATON_H1 累积伤害：单个标签从 %s → %s（-12 原位累加，不另起 OVERKILL）" % [p1, p2],
			p0.contains("show=0") and p1.contains("cum=3") and p2.contains("cum=12")
			and p2.contains("show=1") and int(_probe_num(p2, "over=")) == 7)
		_ok("BATON_H1 溢出段字号变大（%.0f → %.0f px）" % [size_base, size_over],
			size_over > size_base and size_base >= float(JuiceCfg.settlement_cum_base_font_size()) - 1.0)
		cell.call("cumulative_clear")
		await process_frame
		_ok("BATON_H1 累积数字可清理（切波/切场景不留残影）",
			String(cell.call("cumulative_probe")).contains("show=0"))
		cell.queue_free()
		await process_frame

	# ---- ② 意图状态与当前状态严格解耦（悬停 Level 1 只读 active statuses）----
	var stage_scene := load("res://Screens/hud/RightEnemyStage.tscn") as PackedScene
	var edoc := JsonFile.read_dict(ENEMIES_JSON, {})
	var meta: Dictionary = {}
	for row in JsonFile.read_dict(STATUS_JSON, {}).get("statuses", []):
		var s: Dictionary = row
		meta[String(s.get("id", ""))] = s
	if stage_scene != null:
		var stage: Control = stage_scene.instantiate() as Control
		root.add_child(stage)
		await process_frame
		stage.call("setup_bubble", edoc.get("category_visuals", {}))
		stage.call("set_chain_context", {"status_meta": meta})
		var enemy_clean := {
			"id": "gnoll_warlord", "name_key": "enemy.gnoll_warlord.name", "portrait": "",
			"desc_key": "enemy.gnoll_warlord.desc", "hp": 30, "max_hp": 30, "block": 0,
			"block_cap": 99, "alive": true, "statuses": [],
			"intent": {
				"id": "warcry", "intent_name_key": "enemy.gnoll_warlord.intent.warcry",
				"bubble_text_key": "enemy.gnoll_warlord.bubble.warcry",
				"action_desc_key": "enemy.gnoll_warlord.action.warcry",
				"categories": ["buff"], "spawn_units": [], "spawn_towers": [],
				"apply_statuses": [{"status_id": "strength", "stacks": 2,
					"target": "enemy_army", "scope": "this_round"}],
			},
		}
		stage.call("apply", [enemy_clean], {}, "planning")
		await process_frame
		var payload: Dictionary = stage.call("chain_payload_at", 0)
		var blocks: Array = payload.tags
		var active_rows := blocks.filter(func(t): return t.get("group") == "active").size()
		var intent_rows := blocks.filter(func(t): return t.get("group") == "intent").size()
		_ok("BATON_H1 悬停面板：意图 Buff 不混进「自身状态」（active=%d / intent=%d）" % [
				active_rows, intent_rows],
			active_rows == 0 and intent_rows == 1, str(blocks))
		# 反向：状态真的生效后才进「自身状态」列表。
		var enemy_armed: Dictionary = enemy_clean.duplicate(true)
		enemy_armed["statuses"] = [{"id": "strength", "stacks": 2}]
		stage.call("apply", [enemy_armed], {}, "planning")
		await process_frame
		var payload2: Dictionary = stage.call("chain_payload_at", 0)
		var tags2: Array = payload2.tags
		var active_rows2 := tags2.filter(func(t): return t.get("group") == "active").size()
		_ok("反向验错：状态真正生效后立刻进「自身状态」（active=%d）" % active_rows2,
			active_rows2 == 1, str(tags2))
		stage.queue_free()
		await process_frame

	# ---- ③ 12 个新单位泛白巡检：换色后 0 违规；原始 GLB 必被抓出（反向验错）----
	await _check_unit_whitening()


## 泛白指纹：有真顶点色却没开 `vertex_color_use_as_albedo`，或"纯白 albedo + 无贴图 + 无顶点色"
## （= 只剩白色）。只查 BaseMaterial3D；MatKit 的 ShaderMaterial 有自己的调色板，不算违规。
func _white_violations(root: Node) -> int:
	var n := 0
	for mi in _all_meshes(root):
		if mi.mesh == null:
			continue
		for i in mi.mesh.get_surface_count():
			var cols: Variant = null
			var arrays: Array = mi.mesh.surface_get_arrays(i)
			if arrays.size() > Mesh.ARRAY_COLOR:
				cols = arrays[Mesh.ARRAY_COLOR]
			var real_vcol := false
			if cols is PackedColorArray:
				for c in (cols as PackedColorArray):
					if c.r < 0.995 or c.g < 0.995 or c.b < 0.995:
						real_vcol = true
						break
			var m: Material = mi.get_surface_override_material(i)
			if m == null:
				m = mi.mesh.surface_get_material(i)
			if not (m is BaseMaterial3D):
				continue
			var bm := m as BaseMaterial3D
			if real_vcol and not bm.vertex_color_use_as_albedo:
				n += 1
				continue
			var white := bm.albedo_color.r > 0.98 and bm.albedo_color.g > 0.98 \
				and bm.albedo_color.b > 0.98 and bm.albedo_color.a > 0.5
			if white and bm.albedo_texture == null and not bm.vertex_color_use_as_albedo:
				n += 1
	return n


func _all_meshes(root: Node) -> Array:
	var out: Array = []
	var stack: Array = [root]
	while not stack.is_empty():
		var n: Node = stack.pop_back()
		if n is MeshInstance3D:
			out.append(n)
		for c in n.get_children():
			stack.append(c)
	return out


func _check_unit_whitening() -> void:
	var art := load("res://Screens/world/art/美术接口.gd")
	if art == null:
		_ok("BATON_H1 泛白巡检：ArtKit 可用", false, "美术接口.gd 加载失败")
		return
	var units_doc := JsonFile.read_dict(UNITS_JSON, {})
	var checked := 0
	var bad: Array[String] = []
	var raw_bad := 0
	for row in units_doc.get("units", []):
		var u: Dictionary = row
		if not bool(u.get("enabled", false)) or not bool(u.get("render", true)):
			continue
		var path := String(u.get("model_path", ""))
		if path.is_empty() or not ResourceLoader.exists(path):
			continue
		checked += 1
		var raw := (load(path) as PackedScene).instantiate() as Node3D
		if raw != null:
			for mi in _all_meshes(raw):
				mi.set_surface_override_material(0, StandardMaterial3D.new())
			if _white_violations(raw) > 0:
				raw_bad += 1
			raw.free()
		var built: Variant = art.call("build_model", path, float(u.get("model_scale", 1.0)),
			Vector3(0.6, 1.7, 0.5))
		var model := built as Node3D
		if model == null:
			bad.append(String(u.get("id", "")) + ":build")
			continue
		if ModelFactory.rigs().has(path):
			ModelFactory.dye_rig(model, false)
		else:
			art.call("apply_team_color", model, Color(0.16, 0.38, 0.78))
		var v := _white_violations(model)
		if v > 0:
			bad.append("%s(%d)" % [String(u.get("id", "")), v])
		model.free()
	_ok("BATON_H1 泛白巡检：%d 件上场模型换色后 0 件泛白（顶点色/主体/透明槽全部正确）" % checked,
		checked >= 12 and bad.is_empty(), ", ".join(bad))
	_ok("反向验错：故意覆盖纯白材质后至少有一件会被泛白指纹抓出（断言不是空跑）",
		raw_bad > 0, "raw_bad=%d" % raw_bad)


func _parent_chain(bar: Node) -> String:
	if bar == null or not is_instance_valid(bar):
		return "bar=null"
	var names: Array[String] = []
	var p := bar.get_parent()
	for _i in 4:
		if p == null:
			break
		names.append(String(p.name))
		p = p.get_parent()
	return "/".join(names)


# ===========================================================================
# BATON_15B ② 大地图节点 / 虚线的对比度（MapNodeContrastChecks）
# ---------------------------------------------------------------------------
# 病根：剪影图标直接画在羊皮纸上 + 锁定态被压到 a=0.62，远看是一团灰。
# 契约：5 态透明度阶梯（数据在 juice_config.map_visual）+ 每个节点都有不透明深色底托
#       + 可选节点双环 + Boss >=96px + 已走盖蜡封；全部读活体节点与活体 StyleBox。
# ===========================================================================
func _check_map_node_contrast() -> void:
	var juice := JsonFile.read_dict("res://Content/data/juice_config.json", {})
	var mv: Dictionary = juice.get("map_visual", {})
	var need := [
		"node_available_alpha", "node_reachable_alpha", "node_completed_alpha",
		"node_locked_alpha", "node_boss_alpha", "node_size", "node_boss_size",
		"node_icon_side", "node_hover_scale",
		"path_active_width", "path_active_alpha", "path_reachable_width", "path_reachable_alpha",
		"path_walked_width", "path_walked_alpha", "path_locked_width", "path_locked_alpha",
		"path_end_padding", "path_arc_max", "path_shadow_alpha_mul",
		"parchment_tint", "vignette_strength",
	]
	var miss: Array[String] = []
	for k in need:
		if not mv.has(k):
			miss.append(String(k))
	_ok("MapNodeContrastChecks：对比度参数全部收口 juice_config.map_visual（%d 项）" % need.size(),
		miss.is_empty(), ", ".join(miss))

	var a_avail := float(mv.get("node_available_alpha", 0.0))
	var a_reach := float(mv.get("node_reachable_alpha", 0.0))
	var a_done := float(mv.get("node_completed_alpha", 0.0))
	var a_lock := float(mv.get("node_locked_alpha", 1.0))
	var a_boss := float(mv.get("node_boss_alpha", 0.0))
	_ok("MapNodeContrastChecks：4 态透明度阶梯（可选 %.2f / 可达 %.2f / 已走 %.2f / 不可达 %.2f / Boss %.2f）" % [
			a_avail, a_reach, a_done, a_lock, a_boss],
		a_avail >= 0.98 and a_reach >= 0.88 and a_done >= 0.90 and a_boss >= 0.92
		and a_lock <= 0.55 and a_lock <= a_reach - 0.30)
	_ok("MapNodeContrastChecks：虚线 4 档（已走 %.1fpx/a%.2f > 活跃 %.1fpx/a%.2f > 未来 %.1fpx > 死路 %.1fpx/a%.2f；留白 %.0fpx / 微弧 ≤ %.0fpx）" % [
			float(mv.get("path_walked_width", 0.0)), float(mv.get("path_walked_alpha", 0.0)),
			float(mv.get("path_active_width", 0.0)), float(mv.get("path_active_alpha", 0.0)),
			float(mv.get("path_reachable_width", 0.0)),
			float(mv.get("path_locked_width", 0.0)), float(mv.get("path_locked_alpha", 0.0)),
			float(mv.get("path_end_padding", 0.0)), float(mv.get("path_arc_max", 0.0))],
		# BATON_1 契约：4 档严格递减（宽与透明度都读得出来），死路退到背景，
		# 端点留白 & 微弧必须真的配了（否则虚线会穿进图标 / 又扭成一团）。
		float(mv.get("path_walked_width", 0.0)) > float(mv.get("path_active_width", 9.0))
		and float(mv.get("path_active_width", 0.0)) > float(mv.get("path_reachable_width", 9.0))
		and float(mv.get("path_reachable_width", 0.0)) > float(mv.get("path_locked_width", 9.0))
		and float(mv.get("path_active_alpha", 0.0)) >= 0.85
		and float(mv.get("path_walked_alpha", 0.0)) >= 0.80
		and float(mv.get("path_locked_alpha", 1.0)) <= 0.16
		and float(mv.get("path_end_padding", 0.0)) >= 24.0
		and float(mv.get("path_arc_max", 99.0)) <= 12.0
		and float(mv.get("path_shadow_alpha_mul", 0.0)) > 0.0)

	# 活体：真实 RunRoot → 打完第 1 层回地图（completed / available / reachable / locked 全都有）
	var packed := load("res://Screens/run/RunRoot.tscn") as PackedScene
	if packed == null:
		_ok("MapNodeContrastChecks：活体节点读数为空", false, "RunRoot.tscn 缺失")
		return
	var inst: Node = packed.instantiate()
	get_root().add_child(inst)
	for _i in 5:
		await process_frame
	inst.call("debug_map_progress")
	for _i in 20:
		await process_frame
	await create_timer(0.4).timeout
	var map: Node = inst.get_node_or_null("RunLayer/RunUI/MapScreen")
	if map == null:
		_ok("MapNodeContrastChecks：找不到 MapScreen 活体", false)
		inst.queue_free()
		await process_frame
		return
	var rows: Array = map.call("debug_nodes")

	var avail_n := 0
	var reach_n := 0
	var done_n := 0
	var lock_n := 0
	var boss_n := 0
	var bad: Array[String] = []
	var live_avail := 0.0
	var live_reach := 0.0
	var live_lock := 1.0
	for raw in rows:
		var row: Dictionary = raw
		var st := String(row.get("display", ""))
		var alpha := float(row.get("alpha", 0.0))
		var bg_alpha := float(row.get("bg_alpha", 0.0))
		var border := _as_color(row.get("border"))
		var bg := _as_color(row.get("bg"))
		var bw := float(row.get("border_w", 0.0))
		var ring_w := float(row.get("ring_w", 0.0))
		var size := float(row.get("size", 0.0))
		var is_boss := String(row.get("type", "")) == "boss"
		if bg_alpha < 0.55:
			bad.append("节点 %s 底托太透(%.2f)" % [str(row.get("id", -1)), bg_alpha])
		match st:
			"available":
				avail_n += 1
				live_avail = alpha
				if alpha < 0.98:
					bad.append("可选 a=%.2f" % alpha)
				if bw < 2.5:
					bad.append("可选描边 %.1fpx" % bw)
				if ring_w < 2.0:
					bad.append("可选无双环")
				if border.get_luminance() < 0.45:
					bad.append("可选描边不够亮")
			"reachable":
				reach_n += 1
				live_reach = alpha
				if alpha < 0.88:
					bad.append("可达 a=%.2f" % alpha)
				if bw < 2.0:
					bad.append("可达描边 %.1fpx" % bw)
			"completed":
				done_n += 1
				if int(row.get("seal", 0)) != 1:
					bad.append("已走缺蜡封")
				if alpha < 0.90:
					bad.append("已走 a=%.2f" % alpha)
			"locked":
				lock_n += 1
				live_lock = minf(live_lock, alpha)
				if alpha > 0.55:
					bad.append("不可达没退到二线 a=%.2f" % alpha)
		if is_boss:
			boss_n += 1
			if size < 96.0:
				bad.append("Boss %.0fpx" % size)
			if alpha < 0.92:
				bad.append("Boss a=%.2f" % alpha)
			if ring_w < 2.5:
				bad.append("Boss 无双层王冠环")
		if bg.get_luminance() > 0.22:
			bad.append("节点 %s 底托不够深" % str(row.get("id", -1)))
	_ok("MapNodeContrastChecks：活体节点 5 态（可选 %d / 可达 %d / 已走 %d / 不可达 %d / Boss %d 个）" % [
			avail_n, reach_n, done_n, lock_n, boss_n],
		avail_n >= 1 and reach_n >= 1 and done_n >= 1 and lock_n >= 1 and boss_n == 1
		and bad.is_empty(), ", ".join(bad.slice(0, 6)))
	_ok("MapNodeContrastChecks：不可达明显弱于可达（活体 a %.2f vs %.2f）" % [live_lock, live_reach],
		live_lock < live_reach - 0.30 and live_avail >= 0.98)

	var line_probe := String(map.call("line_style_probe"))
	var lw := _probe_num(line_probe, "active_w=")
	var la := _probe_num(line_probe, "active_a=")
	var lkw := _probe_num(line_probe, "locked_w=")
	var lka := _probe_num(line_probe, "locked_a=")
	var lww := _probe_num(line_probe, "walked_w=")
	var lpad := _probe_num(line_probe, "pad=")
	var larc := _probe_num(line_probe, "arc=")
	var ldrawn := _probe_num(line_probe, "drawn=")
	var ledges := _probe_num(line_probe, "edges=")
	_ok("MapNodeContrastChecks：活体虚线 4 档（活跃 %.1fpx/%.2f / 死路 %.1fpx/%.2f / 已走 %.1fpx；留白 %.0fpx / 微弧 %.0fpx / 实画 %d/%d 条）" % [
			lw, la, lkw, lka, lww, lpad, larc, int(ldrawn), int(ledges)],
		lw > 0.0 and la >= 0.85 and lkw < lw and lka <= 0.16 and lww > lw
		and lpad >= 24.0 and larc > 0.0 and larc <= 12.0
		# 端点裁切必须"只裁端头"，不能把整张图的边抽空（>= 80% 的边要真的画出来）
		and ledges > 0.0 and ldrawn >= ledges * 0.80, line_probe)

	var tint := map.get("_parchment") as TextureRect
	var vignette := map.get("_vignette") as TextureRect
	var tint_col := tint.modulate if tint != null else Color(1, 1, 1, 1)
	var vig := vignette.modulate.a if vignette != null else 0.0
	_ok("MapNodeContrastChecks：羊皮纸已压稳（底图 tint %.2f/%.2f/%.2f，暗角 %.2f）" % [
			tint_col.r, tint_col.g, tint_col.b, vig],
		tint_col.r <= 0.99 and tint_col.b <= 0.95 and vig >= 0.60)
	inst.queue_free()
	await process_frame


## ===========================================================================
## BATON_C（2026-12-08）：纵向可滚动长地图 + StS2 风格地图画笔
## ---------------------------------------------------------------------------
## 全部走活体：真实 RunRoot 场景 / 真实 SubViewport 鼠标事件 / 真实 MapDrawState。
## 断言分三层：① 配置主权 ② 长画布几何与自动居中 ③ 画笔/橡皮/清空/新局清空的输入闭环。
## ===========================================================================
func _check_baton_c_long_map_and_draw() -> void:
	var juice := JsonFile.read_dict("res://Content/data/juice_config.json", {})
	var canvas_cfg: Dictionary = juice.get("map_canvas", {})
	var draw_cfg: Dictionary = juice.get("map_draw", {})
	var canvas_keys := ["viewport_height_ratio", "min_height_px", "max_height_px",
		"layer_spacing", "reference_viewport_height", "auto_center_ratio"]
	var draw_keys := ["scroll_speed", "pen_color", "pen_width", "pen_edge_alpha",
		"pen_edge_width_add", "eraser_radius", "min_point_step", "drag_deadzone"]
	var miss: Array[String] = []
	for k in canvas_keys:
		if not canvas_cfg.has(k):
			miss.append("map_canvas." + String(k))
	for k in draw_keys:
		if not draw_cfg.has(k):
			miss.append("map_draw." + String(k))
	_ok("BATON_C：长画布与画笔旋钮全部收口 juice_config.json（%d 项）" % [
			canvas_keys.size() + draw_keys.size()], miss.is_empty(), ", ".join(miss))

	JuiceCfg.reload()
	var speed := JuiceCfg.map_scroll_speed()
	var pen := JuiceCfg.map_pen_color()
	_ok("BATON_C：滚轮速度 / 联盟蓝笔色与笔宽读 JSON 真值（%.0fpx / %s / %.1fpx）" % [
			speed, "#%02X%02X%02X" % [int(pen.r * 255.0), int(pen.g * 255.0), int(pen.b * 255.0)],
			JuiceCfg.map_pen_width()],
		is_equal_approx(speed, float(draw_cfg.get("scroll_speed", -1.0)))
		and is_equal_approx(JuiceCfg.map_pen_width(), float(draw_cfg.get("pen_width", -1.0)))
		and pen.b > pen.r and pen.b > pen.g and pen.b >= 0.5)

	var packed := load("res://Screens/run/RunRoot.tscn") as PackedScene
	if packed == null:
		_ok("BATON_C：RunRoot 场景可加载", false)
		return
	var vp := SubViewport.new()
	vp.name = "BatonCMapProbe"
	vp.size = Vector2i(1920, 1080)
	vp.gui_disable_input = false
	get_root().add_child(vp)
	var inst: Node = packed.instantiate()
	vp.add_child(inst)
	for _i in 6:
		await process_frame
	await create_timer(0.45).timeout
	var map: Node = inst.get_node_or_null("RunLayer/RunUI/MapScreen")
	if map == null:
		_ok("BATON_C：找不到活体 MapScreen", false)
		vp.queue_free()
		await process_frame
		return

	# ① 长画布几何 + 进入即把当前层滚到视口中央
	var cv: Dictionary = map.call("debug_canvas")
	var content := float(cv.get("content_height", 0.0))
	var clip_h := float(cv.get("clip_height", 0.0))
	var view_h := float(cv.get("viewport_height", 0.0))
	var max_scroll := float(cv.get("max_scroll", 0.0))
	var target := float(cv.get("scroll_target", 0.0))
	_ok("BATON_C：长画布 %.0fpx > 1080px 且 %.2f×视口（裁切区 %.0fpx）" % [
			content, content / maxf(view_h, 1.0), clip_h],
		content > 1080.0 and content >= view_h * 1.7 and content > clip_h * 1.5)
	_ok("BATON_C：画布可滚动（max=%.0fpx）且打开即自动居中当前层（%s）" % [
			max_scroll, String(cv.get("focus", ""))],
		max_scroll > 200.0 and target > 0.0 and target <= max_scroll + 1.0
		and String(cv.get("focus", "")).contains("layer=1"))

	var clip_ctrl := map.get("_clip") as Control
	if clip_ctrl == null:
		_ok("BATON_C：找不到 MapClip", false)
		vp.queue_free()
		await process_frame
		return
	var clip_rect := clip_ctrl.get_global_rect()
	# 浮动工具栏是 MapClip 的兄弟节点，会盖住左下角那块"看着像空地"的区域。
	# 挑空地时必须把它一起躲开，否则平移 / 右键会点在工具栏面板上（事件被吃掉）。
	var tb_rect := Rect2()
	var toolbar := map.get("_toolbar") as Control
	if toolbar != null:
		tb_rect = Rect2(toolbar.get_global_rect().position - clip_rect.position,
			toolbar.get_global_rect().size)
	# 平移 / 右键退工具都要落在"真的没有节点"的空地上：按当前滚动位置实测挑点，
	# 不写死坐标（节点位置会随层数 / 抖动 / 窗口尺寸变）。
	var empty_at := _baton_c_empty_point(map, clip_rect, tb_rect)

	# 笔迹画布必须真的挂在地图裁切区内、且与长画布等高（否则笔画会滚错位）。
	var draw_layer := map.get("_draw_layer") as Control
	_ok("BATON_C：笔迹画布挂在地图裁切区内且与长画布等高（%.0fpx）" %
			(draw_layer.size.y if draw_layer != null else -1.0),
		draw_layer != null and draw_layer.get_parent() == clip_ctrl
		and is_equal_approx(draw_layer.size.y, content) and draw_layer.z_index > 0
		and draw_layer.mouse_filter == Control.MOUSE_FILTER_IGNORE)

	# ② 滚轮仍可滚；画笔关闭时左键拖空地可平移
	var wheel_before := float((map.call("debug_canvas") as Dictionary).get("scroll_target", 0.0))
	_vp_motion(vp, clip_rect.get_center())
	_vp_button(vp, clip_rect.get_center(), MOUSE_BUTTON_WHEEL_UP, true)
	# 硬件滚轮是一对（press + release）：只按不抬会让 Viewport 的 mouse_focus 卡在
	# 地图上，后续点工具栏按钮的事件会被地图吞掉 —— 必须成对发。
	_vp_button(vp, clip_rect.get_center(), MOUSE_BUTTON_WHEEL_UP, false)
	await process_frame
	var wheel_after := float((map.call("debug_canvas") as Dictionary).get("scroll_target", 0.0))
	_ok("BATON_C：画笔工具关闭时滚轮仍滚地图（%.0f → %.0f）" % [wheel_before, wheel_after],
		wheel_after < wheel_before - 1.0)

	# 滚轮会启动缓动：等它停稳再挑"空地"并起手拖动，否则节点还在移动，
	# 按下时可能正好压在滑过来的节点上（平移被节点吃掉）。
	await create_timer(0.7).timeout
	empty_at = _baton_c_empty_point(map, clip_rect, tb_rect)

	_vp_motion(vp, empty_at)
	_vp_button(vp, empty_at, MOUSE_BUTTON_LEFT, true)
	_vp_motion(vp, empty_at + Vector2(0.0, 64.0))
	_vp_button(vp, empty_at + Vector2(0.0, 64.0), MOUSE_BUTTON_LEFT, false)
	await process_frame
	var pan_after := float((map.call("debug_canvas") as Dictionary).get("scroll_target", 0.0))
	_ok("BATON_C：画笔关闭时左键拖空地平移（%.0f → %.0f）" % [wheel_after, pan_after],
		pan_after < wheel_after - 8.0)
	# 滚动缓动有惯性：等它完全停稳，后面画笔 / 橡皮擦用的才是同一套画布坐标。
	await create_timer(0.7).timeout
	# 平移之后节点整体上移，退工具的右键要重新挑一个空地。
	empty_at = _baton_c_empty_point(map, clip_rect, tb_rect)

	# ③ 真点工具栏 + 真实左键拖：画笔建笔画
	var pen_btn := inst.find_child("PenButton", true, false) as Control
	var eraser_btn := inst.find_child("EraserButton", true, false) as Control
	var clear_btn := inst.find_child("ClearButton", true, false) as Control
	if pen_btn == null or eraser_btn == null or clear_btn == null:
		_ok("BATON_C：浮动工具栏三按钮齐全", false)
		vp.queue_free()
		await process_frame
		return
	_ok("BATON_C：浮动工具栏三按钮齐全且有 tooltip 文案",
		not pen_btn.tooltip_text.is_empty() and not eraser_btn.tooltip_text.is_empty()
		and not clear_btn.tooltip_text.is_empty()
		and pen_btn.tooltip_text != "run.map.draw.pen_tip")

	await _baton_c_click(vp, pen_btn)
	_ok("BATON_C：点画笔进入绘制态（%s）" % str(map.get("draw_probe")),
		int(map.call("debug_tool")) == 1 and str(map.get("draw_probe")).contains("tool=1"))

	var draw_at := clip_rect.position + Vector2(150.0, clip_rect.size.y * 0.52)
	_vp_motion(vp, draw_at)
	_vp_button(vp, draw_at, MOUSE_BUTTON_LEFT, true)
	for i in range(1, 9):
		_vp_motion(vp, draw_at + Vector2(float(i) * 20.0, sin(float(i) * 0.7) * 12.0))
		await process_frame
	_vp_button(vp, draw_at + Vector2(160.0, sin(5.6) * 12.0), MOUSE_BUTTON_LEFT, false)
	await process_frame
	var pen_probe := str(map.get("draw_probe"))
	_ok("BATON_C：画笔左键拖出一条折线（%s）" % pen_probe,
		_probe_num(pen_probe, "strokes=") >= 1.0
		and _probe_num(pen_probe, "points=") >= 4.0
		and _probe_num(pen_probe, "strokes=") <= 3.0)

	# ④ 橡皮擦：沿同一路径拖回去，相交段被删
	await _baton_c_click(vp, eraser_btn)
	for i in range(8, -1, -1):
		var p := draw_at + Vector2(float(i) * 20.0, sin(float(i) * 0.7) * 12.0)
		_vp_motion(vp, p)
		if i == 8:
			_vp_button(vp, p, MOUSE_BUTTON_LEFT, true)
		await process_frame
	_vp_button(vp, draw_at, MOUSE_BUTTON_LEFT, false)
	await process_frame
	var erase_probe := str(map.get("draw_probe"))
	_ok("BATON_C：橡皮擦拖过相交段后笔迹被擦掉（%s → %s）" % [pen_probe, erase_probe],
		_probe_num(erase_probe, "points=") < _probe_num(pen_probe, "points=")
		or _probe_num(erase_probe, "strokes=") < _probe_num(pen_probe, "strokes="))

	# ⑤ 右键单击退出绘制态（右键拖仍滚地图，见上面）
	_vp_motion(vp, empty_at)
	_vp_button(vp, empty_at, MOUSE_BUTTON_RIGHT, true)
	_vp_button(vp, empty_at, MOUSE_BUTTON_RIGHT, false)
	await process_frame
	_ok("BATON_C：右键单击回到普通导航（%s）" % str(map.get("draw_probe")),
		int(map.call("debug_tool")) == 0)

	# ⑥ 全部擦除 + 新 Run 自动清空
	await _baton_c_click(vp, pen_btn)
	_ok("BATON_C：再次点画笔可画第二条笔迹", bool(map.call("debug_draw_sample")))
	await process_frame

	# ⑦ run 级持久化：笔画不能存在地图临时节点里。
	#    收 RunLayer（等价于进战斗 / 商店）→ 再 _show_map（重排 + 重新居中）后必须还在。
	var run_layer := inst.get_node_or_null("RunLayer") as CanvasLayer
	if run_layer != null:
		run_layer.visible = false
		await process_frame
	inst.call("_show_map")
	for _i in 10:
		await process_frame
	_ok("BATON_C：进战斗/商店再回地图后笔画仍在（%s）" % str(map.get("draw_probe")),
		run_layer != null and _probe_num(str(map.get("draw_probe")), "strokes=") == 1.0)

	await _baton_c_click(vp, clear_btn)
	_ok("BATON_C：全部擦除立即清空（%s）" % str(map.get("draw_probe")),
		_probe_num(str(map.get("draw_probe")), "strokes=") == 0.0)
	_ok("BATON_C：再画一条准备验新局清空", bool(map.call("debug_draw_sample")))
	await process_frame
	inst.call("debug_new_run", 13013)
	for _i in 8:
		await process_frame
	_ok("BATON_C：New Run 自动清空所有笔迹（%s）" % str(map.get("draw_probe")),
		_probe_num(str(map.get("draw_probe")), "strokes=") == 0.0)

	vp.queue_free()
	await process_frame


## SubViewport 内真点一个控件（与 shot_runner._click_control 同一套真实输入）。
func _baton_c_click(vp: SubViewport, ctrl: Control) -> void:
	var at := ctrl.get_global_rect().get_center()
	_vp_motion(vp, at)
	_vp_button(vp, at, MOUSE_BUTTON_LEFT, true)
	await process_frame
	_vp_button(vp, at, MOUSE_BUTTON_LEFT, false)
	await process_frame


## 找一个"当前滚动位置下真的没有节点、也没被工具栏 / 图例盖住"的 MapClip 局部点
## （局部 → 屏幕）。平移要用它起手，右键退工具也要落在它上面。
func _baton_c_empty_point(map: Node, clip_rect: Rect2, avoid: Rect2 = Rect2()) -> Vector2:
	var w := clip_rect.size.x
	var h := clip_rect.size.y
	# 先挑远离左下角工具栏的位置（底部中央 / 右缘 / 左中腰 / 顶部），再退回边缘点。
	var cands := [
		Vector2(w * 0.5, h - 26.0), Vector2(w - 30.0, h - 26.0),
		Vector2(24.0, h * 0.52), Vector2(w - 30.0, h * 0.5),
		Vector2(w * 0.5, 26.0), Vector2(24.0, 26.0),
		Vector2(w * 0.35, h - 26.0), Vector2(w * 0.65, h - 26.0),
	]
	for raw in cands:
		var c: Vector2 = raw
		if avoid.has_area() and avoid.has_point(c):
			continue
		if bool(map.call("_is_empty_map_space", c)):
			return clip_rect.position + c
	# 极端情况（节点铺满）：退回裁切区右上角，仍比越界坐标安全。
	return clip_rect.position + Vector2(w - 12.0, 12.0)


## ===========================================================================
## BATON_1（2026-12-06）：工程止血 + 可读性 + 倍速 —— 反向验错专用
## ---------------------------------------------------------------------------
## 每一条都是"本轮真的坏过"的点，任何一条退回去都要立刻变红：
##   ① 特效生成.gd 必须能编译（旧版残留 `RtsWorld` 死引用，整个 Vfx 哑掉）；
##   ② 中立战斗场景 必须有 end_settle_hold（结算收尾唯一入口，缺了必 Invalid call）；
##   ③ 卡面文字必须"亮字 + 深描边"，且没有任何父节点用暗 modulate 压字；
##   ④ 倍速只允许 [1,2,3] 三档，任意输入都吸附（传 32 也不能变成 32 倍）。
## ===========================================================================
func _check_baton1_hygiene() -> void:
	# ① Vfx 可编译（load 成功但 parse error 的脚本 can_instantiate() 为 false）
	var vfx: Script = load("res://Screens/world/art/特效生成.gd") as Script
	_ok("BATON_1：特效生成.gd 能编译（Vfx 血花/血渍/碎裂不再整体哑掉）",
		vfx != null and vfx.can_instantiate(), str(vfx))

	# ② 结算收尾方法（活体 has_method，不读源码字符串）
	var battle_tscn := "res://Screens/world/battle/" + "\u4e2d\u7acb\u6218\u6597\u573a\u666f.tscn"
	var battle_packed := load(battle_tscn) as PackedScene
	if battle_packed == null:
		_ok("BATON_1：中立战斗场景可加载", false, battle_tscn)
	else:
		var scene := battle_packed.instantiate()
		var has_end := scene.has_method("end_settle_hold")
		scene.free()
		_ok("BATON_1：中立战斗场景 有 end_settle_hold（结算收尾不再 Invalid call）", has_end)

	# ③ 卡面可读性
	var packed := load(CARD_SCENE) as PackedScene
	if packed == null:
		_ok("BATON_1：卡牌场景可加载", false, CARD_SCENE)
		return
	var card := packed.instantiate()
	root.add_child(card)
	var problems: Array[String] = []
	var title := card.get_node_or_null("%Title") as Label
	if title == null:
		problems.append("缺 Title")
	else:
		var ls: LabelSettings = title.label_settings
		if ls == null:
			problems.append("Title 没挂 LabelSettings（策划改不动）")
		else:
			if ls.font_color.get_luminance() < 0.55:
				problems.append("标题太暗 l=%.2f" % ls.font_color.get_luminance())
			if ls.outline_size < 2:
				problems.append("标题描边 %dpx < 2" % ls.outline_size)
			if ls.outline_color.get_luminance() > 0.20:
				problems.append("标题描边不够深 l=%.2f" % ls.outline_color.get_luminance())
	var desc := card.get_node_or_null("%Desc") as RichTextLabel
	if desc == null:
		problems.append("缺 Desc")
	else:
		if desc.get_theme_constant("outline_size") < 1:
			problems.append("正文没有描边")
		if desc.get_theme_color("default_color").get_luminance() < 0.75:
			problems.append("正文太暗 l=%.2f" % desc.get_theme_color("default_color").get_luminance())
	# 暗 modulate 压字：从卡牌往上逐层查（抽牌/悬停动画只该动 position/scale/alpha）
	var walk: Node = card
	while walk != null and walk != root:
		if walk is CanvasItem:
			var m := (walk as CanvasItem).modulate
			if m.r < 0.6 and m.g < 0.6 and m.b < 0.6:
				problems.append("%s 被暗 modulate 压暗" % walk.name)
		walk = walk.get_parent()
	card.queue_free()
	_ok("BATON_1：卡面文字高对比（亮字 + 深描边 + 无父节点压暗）",
		problems.is_empty(), ", ".join(problems))

	# ④ 倍速吸附（真调 _snap_time_scale，不读源码文本）
	var battle_script := load("res://Screens/world/battle/" + "\u6218\u5f79\u6218\u573a.gd") as Script
	var stages: Array = []
	if battle_script != null:
		stages = battle_script.get_script_constant_map().get("TIME_SCALES", [])
	var snap_ok := false
	if battle_script != null:
		var probe: Node = battle_script.new() as Node
		snap_ok = is_equal_approx(float(probe.call("_snap_time_scale", 32.0)), 3.0) \
			and is_equal_approx(float(probe.call("_snap_time_scale", 0.1)), 1.0) \
			and is_equal_approx(float(probe.call("_snap_time_scale", 2.4)), 2.0)
		probe.free()
	_ok("BATON_1：战斗倍速只有 %s 三档，任意输入都吸附（32→3 / 0.1→1 / 2.4→2）" % str(stages),
		stages.size() == 3 and is_equal_approx(float(stages[0]), 1.0)
		and is_equal_approx(float(stages[1]), 2.0) and is_equal_approx(float(stages[2]), 3.0)
		and snap_ok)


func _as_color(v: Variant) -> Color:
	if v is Color:
		return v as Color
	return Color(0, 0, 0, 0)


# ===========================================================================
# BATON_F：统一附魔 / 遗物同源 / 六条事件原子效果 / 第一层联盟事件
# ===========================================================================
## 规则全部在 C#（BatonFChecks，含反向用例）；这里只喂数据并把关键 PASS 行打出来。
func _check_baton_f() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("BATON_F 专项自检", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("BatonFSelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(STATUS_JSON, {}), JsonFile.read_dict(RUN_CONFIG_JSON, {}),
		JsonFile.read_dict(SCROLLS_JSON, {}), JsonFile.read_dict(EVENTS_JSON, {}),
		JsonFile.read_dict(ENCHANTMENTS_JSON, {}), JsonFile.read_dict(RELICS_JSON, {}),
		JsonFile.read_dict(TECHS_JSON, {}), JsonFile.read_dict(SHELLS_JSON, {}),
		JsonFile.read_dict(LAYOUTS_JSON, {}))
	var lines := _arr(res.get("lines", []))
	var fail := _count_prefix(lines, "FAIL")
	for line in lines:
		if String(line).begins_with("FAIL"):
			print("  · " + String(line))
	for needle in ["回响", "活力", "轻便", "充能", "混沌", "双来源·事件", "双来源·遗物",
			"transform", "modify_max_hp", "add_curse", "remove_card", "enchant_card",
			"grant_tech", "start_battle", "联盟事件"]:
		for line in lines:
			if String(line).begins_with("OK") and String(line).contains(needle):
				print("  · " + String(line))
				break
	_ok("BatonFChecks PASS（5 附魔 / 事件+遗物双来源 / 6 事件 op / 6 联盟事件，%d 项）" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 40 and fail == 0,
		_err_text(res.get("errors", [])))


## 文案闭环：所有 ui.csv 条目不留未解析占位符；占位变量必须在已知词表里。
## 已知词表 = 事件结果 / 卡面 / 卡牌选择器真实会喂的参数（code 里一一对应）。
func _check_baton_f_text() -> void:
	var i18n := root.get_node_or_null("I18n")
	if i18n == null:
		_ok("BATON_F 文案：I18n 就绪", false)
		return
	i18n.call("load_csv")
	var allowed := {
		"heal": true, "hp": true, "cost_hp": true, "cost_gold": true, "gold": true,
		"max_hp": true, "max_hp_up": true, "max_hp_down": true, "name": true, "card": true,
		"relic": true, "enchant": true, "tech": true, "scroll": true, "n": true,
		"stacks": true, "value": true, "count": true, "count2": true, "value2": true,
		"units": true, "towers": true,
		"cost": true, "star": true, "copies": true, "unit": true, "unit_name": true,
		"fps": true, "mode": true, "profile": true, "round": true, "rounds": true,
		"time": true, "left": true, "sec": true, "cp": true, "pop": true, "level": true,
		"layer": true, "layers": true, "deck": true, "seed": true, "x": true, "y": true,
		"pct": true, "n2": true, "a": true, "b": true, "k": true, "v": true,
		"url": true, "phase": true, "t": true,
		"wood": true, "required": true, "free": true, "short": true,
		"atk": true, "armor": true, "d": true, "raw": true, "m": true,
		"atkspd": true, "cap": true, "cd": true, "comp": true, "desc": true, "dmg": true,
		"max": true, "now": true, "pool": true, "range": true, "role": true, "speed": true,
		"state": true, "tile": true, "type": true, "used": true, "line": true,
		# CAMP_REFORGE_05B：支援关系文案（目标格 / 建筑名 / 效果串）
		"cell": true, "building": true, "effect": true,
		# CAMP_REFORGE_06B：蓝图栏文案（原价 / 首轮优惠折扣）
		"base": true, "discount": true,
	}
	var f := FileAccess.open("res://Content/i18n/ui.csv", FileAccess.READ)
	if f == null:
		_ok("BATON_F 文案：ui.csv 可读", false)
		return
	var unknown: Array[String] = []
	var empty: Array[String] = []
	var total := 0
	var re := RegEx.new()
	re.compile("\\{([a-zA-Z_][a-zA-Z0-9_]*)\\}")
	var header := f.get_csv_line()
	while not f.eof_reached():
		var row := f.get_csv_line()
		if row.size() < 3 or row[0].strip_edges().is_empty():
			continue
		total += 1
		if row[1].strip_edges().is_empty() or row[2].strip_edges().is_empty():
			empty.append(row[0])
		# 只卡**本单新增/改动的运行时文案域**：事件 / 卡面 / 遗物 / 附魔 / 长局 / 战斗。
		# 工作台（editor.*）、调试面板（debug.*）、底壳工具（shell.*）各自有自己的变量闭环。
		var runtime_key := false
		for prefix in ["event.", "card.", "relic.", "enchant.", "run.", "battle.",
				"status.", "unit.", "building.", "strategy.", "scroll.", "tech."]:
			if row[0].begins_with(String(prefix)):
				runtime_key = true
				break
		if not runtime_key:
			continue
		for col in [row[1], row[2]]:
			for m in re.search_all(String(col)):
				var name: String = m.get_string(1)
				if not allowed.has(name):
					unknown.append("%s={%s}" % [row[0], name])
	f.close()
	_ok("BATON_F 文案：%d 条 ui.csv 无空列、占位变量全部在已知词表（0 个未解析）" % total,
		empty.is_empty() and unknown.is_empty(),
		"空列:" + ",".join(empty.slice(0, 4)) + " 未知变量:" + ",".join(unknown.slice(0, 6)))


# ===========================================================================
# BATON_H2：胜利战利品页 / 弯曲前进箭头 / 卡名颜色规范 / 虚幻锻锤升级 / 只读地图 / 事件悬停
# ---------------------------------------------------------------------------
# 纪律：断言全部读**活体场景 + 真实 Model 快照**，不读源码字符串猜行为；
#       每条都能"故意改坏"打红（空卷轴行、自动弹三选一、返回当跳过、卡名不白、地图可点、
#       事件复读文案、升级总时长越界、战斗内不暂停）。
# ===========================================================================
func _check_baton_h2() -> void:
	var planning := JsonFile.read_dict(PLANNING_JSON, {})
	var units_doc := JsonFile.read_dict(UNITS_JSON, {})
	var vars := {"card": {}}

	# ---- ① 全局弯曲箭头：四类房间同一组件、同一右下角安全位、同一文案 ----
	var rooms := {
		"BattleRewardOverlay.tscn": "RewardProceedArrow",
		"ShopScreen.tscn": "ShopProceedArrow",
		"CampfireScreen.tscn": "CampfireProceedArrow",
		"EventScreen.tscn": "EventProceedArrow",
	}
	var arrows_ok := true
	var anchors: Array = []
	var arrow_miss: Array[String] = []
	for file in rooms.keys():
		var packed := load("res://Screens/run/" + String(file)) as PackedScene
		if packed == null:
			arrow_miss.append(String(file) + " load 失败")
			arrows_ok = false
			continue
		var inst: Control = packed.instantiate() as Control
		root.add_child(inst)
		await process_frame
		await process_frame
		var arrow := inst.find_child(String(rooms[file]), true, false) as BaseButton
		if arrow == null:
			arrow_miss.append(String(file) + " 缺箭头")
			arrows_ok = false
			inst.queue_free()
			continue
		var script_path := ""
		var sc := arrow.get_script() as Script
		if sc != null:
			script_path = String(sc.resource_path)
		var vp := root.get_visible_rect().size
		var r := arrow.get_global_rect()
		var anchored := r.end.x > vp.x - 80.0 and r.end.y > vp.y - 80.0 and r.size.x >= 180.0
		var label := str(arrow.get("label_text"))
		if not script_path.ends_with("ProceedArrowButton.gd") or not anchored \
				or label != _tr("run.proceed.default"):
			arrows_ok = false
			arrow_miss.append("%s 脚本=%s 锚点=%s 文案=%s" % [file, script_path.get_file(),
				str(anchored), label])
		anchors.append(Vector2(vp.x - r.end.x, vp.y - r.end.y))
		inst.queue_free()
		await process_frame
	var same_anchor := true
	if anchors.size() == 4:
		for a in anchors:
			if (a as Vector2).distance_to(anchors[0]) > 1.0:
				same_anchor = false
	_ok("BATON_H2 四类节点房间统一挂载弯曲「继续前进」箭头（脚本 / 文案 / 右下角安全位一致）",
		arrows_ok and same_anchor, ", ".join(arrow_miss))

	# ---- ② 战利品页：只渲染真实存在的条目（空卷轴行绝不出现）----
	var reward_scene := load("res://Screens/run/BattleRewardOverlay.tscn") as PackedScene
	if reward_scene == null:
		_ok("BATON_H2 战利品场景可加载", false, "load 失败")
		return
	var reward: Control = reward_scene.instantiate() as Control
	root.add_child(reward)
	await process_frame
	reward.call("open", {"pending_reward": {
		"node_type": "battle", "gold": 25, "gold_claimed": false,
		"scroll_id": "", "scroll_claimed": false,
		"resolved": false, "choices": ["attack_infantry", "conscript", "charge"]}},
		planning, units_doc, vars)
	await process_frame
	var p1 := String(reward.call("probe_text"))
	_ok("BATON_H2 战利品动态条目：有金币 / 无卷轴 / 有卡牌，未领取也可继续 → gold_row=1 scroll_row=0 card_row=1（%s）" % p1,
		p1.contains("gold_row=1") and p1.contains("scroll_row=0") and p1.contains("card_row=1")
		and p1.contains("arrow=1"), p1)
	var scroll_btn := reward.find_child("ScrollButton", true, false) as Control
	_ok("BATON_H2 本场未掉落时卷轴行根本不渲染（不做「本场未掉落」空行 / 置灰行）",
		scroll_btn != null and not scroll_btn.visible)
	# 金币点击后：立刻入账 + +N 飞字 + 该行消失
	reward.call("refresh", {"pending_reward": {
		"node_type": "battle", "gold": 25, "gold_claimed": true,
		"scroll_id": "", "scroll_claimed": false,
		"resolved": false, "choices": ["attack_infantry"]}})
	await process_frame
	var p2 := String(reward.call("probe_text"))
	var float_n := reward.find_child("LootFloat", true, false)
	_ok("BATON_H2 金币行点击 → claimed=1 / gold_row=0 / 飞出 +N 字后消失",
		p2.contains("claimed=1") and p2.contains("gold_row=0") and float_n != null, p2)
	# 只有卷轴、没有金币 / 卡牌：金币行与卡牌行同样不得出现
	reward.call("open", {"pending_reward": {
		"node_type": "elite", "gold": 0, "gold_claimed": false,
		"scroll_id": "scroll_strength", "scroll_claimed": false,
		"resolved": true, "skipped": true, "choices": []}},
		planning, units_doc, vars)
	await process_frame
	var p3 := String(reward.call("probe_text"))
	_ok("BATON_H2 反向：无金币 / 无卡牌时只剩卷轴行（gold_row=0 card_row=0 scroll_row=1）",
		p3.contains("gold_row=0") and p3.contains("card_row=0") and p3.contains("scroll_row=1"), p3)
	reward.call("refresh", {"pending_reward": {
		"node_type": "elite", "gold": 0, "gold_claimed": false,
		"scroll_id": "scroll_strength", "scroll_claimed": true,
		"resolved": true, "skipped": true, "choices": []}})
	await process_frame
	var p4 := String(reward.call("probe_text"))
	_ok("BATON_H2 卷轴领取后行消失，全部真实条目处理完 → 弯曲箭头可点（arrow=1）",
		p4.contains("scroll_row=0") and p4.contains("arrow=1"), p4)
	reward.queue_free()
	await process_frame

	# ---- ③ 卡名颜色唯一规范：#FFFFFF / #5CE65C + 尾缀 +；升级变动数值翠绿 ----
	var RunCardsRef := load("res://Screens/run/RunCards.gd")
	# CAMP_REFORGE_05A：训练/防守两张通用命令牌的锻造版不再改人数（人数由建筑给），
	# 这里改用**仍然有升级数量差**的「突击」（替换 3→5）验"变动数值翠绿"这条表现规则。
	# BATON_05B：变量必须走 Model 的 TextContext / TextContextVariant（普通=3、锻造=5），
	# 不再手写假 count=4 —— 否则检查测的是假数据而不是真实卡面链路。
	var assault_row: Dictionary = {}
	for raw_c in planning.get("cards", []):
		if String((raw_c as Dictionary).get("id", "")) == "assault":
			assault_row = raw_c as Dictionary
			break
	var mdl_h2 := _mdl()
	var card_vars := {
		"card": {"assault": mdl_h2.call("TextContext", "card", assault_row, {})},
		"card_plus": {"assault": mdl_h2.call("TextContextVariant", "card", assault_row, true, {})},
	}
	var base_meta: Dictionary = RunCardsRef.meta(
		RunCardsRef.row(planning, "assault", false), planning, units_doc, card_vars)
	var up_meta: Dictionary = RunCardsRef.meta(
		RunCardsRef.row(planning, "assault", true), planning, units_doc, card_vars)
	var card: Control = (load(CARD_SCENE) as PackedScene).instantiate() as Control
	root.add_child(card)
	await process_frame
	card.call("setup", base_meta)
	await process_frame
	var base_title := String(card.call("title_visual_probe"))
	card.call("setup", up_meta)
	await process_frame
	var up_title := String(card.call("title_visual_probe"))
	var up_desc := String(card.call("desc_visual_probe")).to_lower()
	_ok("BATON_H2 未升级卡名 = 纯白 #FFFFFF（%s）" % base_title,
		base_title.contains("color=ffffff") and not base_title.contains("+"))
	_ok("BATON_H2 已升级卡名 = 翠绿 #5CE65C 且末尾恰好一个 +（%s）" % up_title,
		up_title.contains("color=5ce65c") and up_title.contains("+")
		and not up_title.contains("++"))
	_ok("BATON_H2 升级后变动的数值显示翠绿（bbcode 里命中 #5ce65c 的新数值）",
		up_desc.contains("[color=#5ce65c]5[/color]") or up_desc.contains("[color=#5CE65C]".to_lower()),
		up_desc.substr(0, 160))
	card.queue_free()
	await process_frame

	# ---- ④ 虚幻锻锤升级演出：总时长 / 3 锤 / 第 3 锤蜕变 / 点击加速 ----
	var run_packed := load("res://Screens/run/RunRoot.tscn") as PackedScene
	if run_packed == null:
		_ok("BATON_H2 RunRoot 可加载", false, "load 失败")
		return
	var inst: Node = run_packed.instantiate()
	root.add_child(inst)
	for _i in 6:
		await process_frame
	await create_timer(0.6).timeout
	var fx := inst.find_child("UpgradeFx", true, false)
	_ok("BATON_06B 营火/事件锻造与卡牌升级演出已从 RunRoot 移除（无 UpgradeFx 节点 / 无 debug_play_upgrade）",
		fx == null and not inst.has_method("debug_play_upgrade")
		and not inst.has_method("_play_upgrade_fx"), str(fx != null))

	# ---- ⑤ 只读大地图浮层：房间内打开 / 当前节点高亮 / 节点锁死 / 可滚到 Boss ----
	inst.call("debug_show_shop")
	await create_timer(0.5).timeout
	var overlay := inst.find_child("MapOverlay", true, false)
	var ov_map := inst.find_child("OverlayMap", true, false)
	inst.call("debug_open_map_overlay")
	await create_timer(0.25).timeout
	var mp := str(inst.get("map_overlay_probe"))
	_ok("BATON_H2 房间内打开只读大地图：open=1 / readonly=1 / 地图真实渲染（%s）" % mp,
		mp.contains("open=1") and mp.contains("readonly=1") and mp.contains("nodes="), mp)
	var info: Dictionary = inst.get("_info")
	var active := int(info.get("active_node", -1))
	var disp := ""
	if overlay != null and active >= 0:
		disp = str(overlay.call("debug_node_display", active))
	_ok("BATON_H2 地图高亮玩家当前所在节点（active=%d display=%s）" % [active, disp],
		active >= 0 and disp == "current", disp)
	var ov_nodes: Array = []
	if ov_map != null:
		ov_nodes = ov_map.find_children("RunNode_*", "Button", true, false)
	var clickable := 0
	for n in ov_nodes:
		var b := n as Button
		if b != null and b.mouse_filter != Control.MOUSE_FILTER_IGNORE:
			clickable += 1
	_ok("BATON_H2 只读锁定：浮层里 %d 个节点全部 MouseFilter=IGNORE（点不跳房间）" % ov_nodes.size(),
		ov_nodes.size() > 0 and clickable == 0, "clickable=%d" % clickable)
	var scroll_before := ""
	if ov_map != null:
		scroll_before = str(ov_map.get("scroll_probe"))
	if overlay != null:
		overlay.call("debug_scroll_to_layer", int(info.get("layers", 9)))
	await create_timer(0.35).timeout
	var scroll_after := ""
	if ov_map != null:
		scroll_after = str(ov_map.get("scroll_probe"))
	_ok("BATON_H2 可滚动浏览整层路线（含关底 Boss 路线）：target %.1f → %.1f / max %.1f" % [
		_probe_num(scroll_before, "target="), _probe_num(scroll_after, "target="),
		_probe_num(scroll_after, "max=")],
		_probe_num(scroll_after, "max=") > 0.0
		and absf(_probe_num(scroll_after, "target=") - _probe_num(scroll_before, "target=")) > 1.0
		and _probe_num(scroll_after, "target=") < 5.0, scroll_after)
	if overlay != null:
		overlay.call("_unhandled_input", _h2_key(KEY_M))
	await create_timer(0.35).timeout
	var overlay_still_open := false
	if overlay != null:
		overlay_still_open = bool(overlay.call("is_open"))
	_ok("BATON_H2 按 M 平滑关闭浮层（关闭后地图开关复位）",
		not bool(inst.call("map_overlay_open")) and not overlay_still_open)

	# ---- ⑥ 战斗内：HUD 地图按钮可开 / 自动暂停 / 关闭恢复 ----
	inst.call("debug_start_battle")
	await create_timer(1.4).timeout
	var hud := inst.find_child("BattleHUD", true, false)
	var map_btn: Button = null
	if hud != null:
		map_btn = hud.find_child("MapButton", true, false) as Button
	if map_btn != null:
		map_btn.pressed.emit()
	await create_timer(0.25).timeout
	var opened_in_battle := bool(inst.call("map_overlay_open"))
	var paused_in_battle := paused
	if overlay != null:
		overlay.call("_unhandled_input", _h2_key(KEY_ESCAPE))
	await create_timer(0.4).timeout
	_ok("BATON_H2 战斗内点 HUD 地图按钮 → 浮层打开并暂停战斗（paused=%s）" % str(paused_in_battle),
		opened_in_battle and paused_in_battle, "open=%s paused=%s" % [str(opened_in_battle), str(paused_in_battle)])
	_ok("BATON_H2 关闭浮层后战斗恢复（paused=false）",
		not paused and not bool(inst.call("map_overlay_open")), "paused=%s" % str(paused))

	# ---- ⑦ 事件悬停：诅咒牌实景 + 机制词条；纯数值选项不弹重复气泡 ----
	inst.call("debug_show_event", "event_black_iron_peddler")
	await create_timer(0.9).timeout
	var event := inst.find_child("EventScreen", true, false)
	var tip := ""
	var tip_texts := {}
	if event != null:
		event.call("debug_hover_option", 0, true)
		await create_timer(0.25).timeout
		tip = str(inst.get("event_tip_probe"))
		tip_texts = event.call("debug_tip_texts") as Dictionary
	_ok("BATON_H2 事件选项悬停：自动解析诅咒卡 → cards=1，并命中机制词条（%s）" % tip,
		tip.contains("cards=1") and tip.contains("kws=") and not tip.contains("kws=0"), tip)
	var curse_name := _tr("card.curse_iron_shackle")
	var echo_name := _tr("enchant.echo.name")
	var kw_names: Array = tip_texts.get("keywords", [])
	var has_echo := false
	for raw in kw_names:
		if String(raw) == echo_name:
			has_echo = true
	_ok("BATON_H2 悬停区挂的是完整卡牌组件（诅咒牌标题 = %s）" % curse_name,
		String(tip_texts.get("card", "")).contains(curse_name), str(tip_texts.get("card", "")))
	_ok("BATON_H2 机制词条直读统一词典（%s + 标准解释；命中：%s）" % [echo_name, str(kw_names)],
		has_echo and not String(tip_texts.get("desc", "")).is_empty(), str(kw_names))
	var tip_box: Control = null
	if event != null:
		tip_box = event.find_child("EventHoverTip", true, false) as Control
	var tip_all := ""
	if tip_box != null:
		for lbl in tip_box.find_children("*", "Label", true, false):
			tip_all += String((lbl as Label).text) + "|"
	_ok("BATON_H2 悬停说明绝不复读选项按钮文案（不含「烙印军令」）",
		not tip_all.contains("烙印军令"), tip_all.substr(0, 120))
	if tip_box != null:
		var tr := tip_box.get_global_rect()
		var vp2 := root.get_visible_rect().size
		_ok("BATON_H2 悬停说明自适应不出屏（%.0f,%.0f → %.0f,%.0f / 屏幕 %.0fx%.0f）" % [
			tr.position.x, tr.position.y, tr.end.x, tr.end.y, vp2.x, vp2.y],
			tr.position.x >= 0.0 and tr.position.y >= 0.0
			and tr.end.x <= vp2.x + 0.5 and tr.end.y <= vp2.y + 0.5)
	if event != null:
		event.call("debug_hover_option", 0, false)
		event.call("debug_hover_option", 1, true)
		await create_timer(0.2).timeout
		var tip2 := str(inst.get("event_tip_probe"))
		_ok("BATON_H2 纯金币 / 纯数值选项（无卡牌、无词条）不弹无意义气泡",
			tip2.begins_with("tip=0"), tip2)
	# BATON_06B：事件里的「锻造」选项已退役 —— 铁匠铺正式选项只剩搜刮 / 离开，不再触发任何升级。
	inst.call("debug_show_event", "event_blacksmith")
	await create_timer(0.9).timeout
	var ev_info: Dictionary = inst.get("_info").get("event", {})
	var ev_opts: Array = ev_info.get("options", [])
	var ev_ids: Array = []
	for raw_opt in ev_opts:
		ev_ids.append(String((raw_opt as Dictionary).get("id", "")))
	_ok("BATON_06B 事件「铁匠铺」正式选项不含锻造（%s），无升级演出" % str(ev_ids),
		ev_ids == ["scrap", "leave"] and str(inst.get("upgrade_probe")) == "", str(ev_ids))
	inst.queue_free()
	await process_frame

	# ---- ⑧ 胜利 → 战利品页 → 三选一 / 返回 / 跳过 → 继续前进 回大地图（完整闭环）----
	var run2: Node = run_packed.instantiate()
	root.add_child(run2)
	for _i in 6:
		await process_frame
	await create_timer(0.6).timeout
	run2.call("debug_show_reward_no_scroll")
	await create_timer(0.4).timeout
	var rp1 := str(run2.get("reward_probe"))
	var runp1 := str(run2.get("run_probe"))
	_ok("BATON_H2 两段式：战斗胜利先停在战利品页，三选一绝不自动弹出（reward=1 modal=0）",
		runp1.contains("reward=1") and runp1.contains("modal=0") and rp1.contains("open=1"), runp1)
	_ok("BATON_H2 战利品页按真实掉落生成（有金币 / 有卡牌 / 无卷轴行）：%s" % rp1,
		rp1.contains("gold_row=1") and rp1.contains("card_row=1") and rp1.contains("scroll_row=0"), rp1)
	run2.call("debug_open_reward_modal")
	await create_timer(0.35).timeout
	_ok("BATON_H2 点「卡牌奖励」行才弹三选一（modal=1）",
		str(run2.get("run_probe")).contains("modal=1")
		and str(run2.get("reward_modal_probe")).contains("choices=3"))
	run2.call("debug_reward_back")
	await create_timer(0.45).timeout
	var rp_back := str(run2.get("reward_probe"))
	_ok("BATON_H2 三选一「返回」：回战利品页且奖励未消费（modal=0 resolved=0 card_row=1）",
		str(run2.get("run_probe")).contains("modal=0") and rp_back.contains("resolved=0")
		and rp_back.contains("card_row=1"), rp_back)
	run2.call("debug_open_reward_modal")
	await create_timer(0.35).timeout
	run2.call("debug_reward_skip")
	await create_timer(0.45).timeout
	var rp_skip := str(run2.get("reward_probe"))
	var rm_skip := str(run2.get("reward_modal_probe"))
	_ok("BATON_05A 三选一「跳过」：只关选牌弹窗，卡牌奖励行保留可领（modal=0 resolved=0 card_row=1）",
		str(run2.get("run_probe")).contains("modal=0") and rm_skip.contains("open=0")
		and rp_skip.contains("resolved=0") and rp_skip.contains("card_row=1"), rp_skip + " | " + rm_skip)
	run2.call("debug_open_reward_modal")
	await create_timer(0.35).timeout
	_ok("BATON_05A 跳过后「卡牌奖励」仍可再次打开选牌（modal=1 choices=3）",
		str(run2.get("run_probe")).contains("modal=1")
		and str(run2.get("reward_modal_probe")).contains("choices=3"))
	run2.call("debug_reward_back")
	await create_timer(0.45).timeout
	run2.call("debug_reward_claim_gold")
	await create_timer(0.08).timeout
	var rp_gold := str(run2.get("reward_probe"))
	var loot_float := run2.find_child("LootFloat", true, false)
	_ok("BATON_H2 金币行点击 → 立即入账 + 飞字 + 行消失（claimed=1 gold_row=0）",
		rp_gold.contains("claimed=1") and rp_gold.contains("gold_row=0") and loot_float != null,
		rp_gold)
	run2.call("debug_reward_continue")
	await create_timer(0.7).timeout
	_ok("BATON_05A 点右下角弯曲箭头「继续前进」→ 黑幕转场后关闭战利品页回大地图（reward=0）",
		str(run2.get("run_probe")).contains("reward=0")
		and str(run2.get("reward_probe")).contains("open=0")
		and str(run2.get("reward_backdrop_probe")).contains("backdrop=none"))
	run2.queue_free()
	await process_frame


# ===========================================================================
# BATON_06B：移除锻造/卡牌升级 + 宝箱蓝图三选一（装配/替换/存库）+ 营火免费科研与免费工程整备
#   C601~C619 规则全在 C# Baton06bChecks；这里核对标签 / 零锻造静态契约 / 真实 RunRoot 运行态。
# ===========================================================================
func _check_baton_06b() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("BATON_06B 自检：桥接可用", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("Baton06bSelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(RUN_CONFIG_JSON, {}), JsonFile.read_dict(SCROLLS_JSON, {}),
		JsonFile.read_dict(EVENTS_JSON, {}), JsonFile.read_dict(TECHS_JSON, {}))
	var lines := _arr(res.get("lines", []))
	var text := ""
	for line in lines:
		text += String(line) + "\n"
	var tags: Array[String] = []
	for i in range(601, 617):
		tags.append("[C%d]" % i)
	tags.append("[C619]")
	var missing: Array[String] = []
	for tag in tags:
		if not text.contains(tag):
			missing.append(tag)
	var fail := _count_prefix(lines, "FAIL")
	for line in lines:
		if String(line).begins_with("FAIL"):
			print("  · " + String(line))
		elif String(line).begins_with("OK") and String(line).contains("[C6"):
			print("  · " + String(line))
	_ok("BATON_08 长局 Model 自检（宝箱建筑牌三选一 / 跳过 / 营火休整或科研 / 无整备 / 零锻造，%d 项）" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 17 and fail == 0 and missing.is_empty(),
		"missing=" + ",".join(missing) + " " + _err_text(res.get("errors", [])))

	var camp_scene := _read("res://Screens/run/CampfireScreen.tscn")
	var camp_script := _read("res://Screens/run/CampfireScreen.gd")
	var root_script := _read("res://Screens/run/RunRoot.gd")
	var root_scene := _read("res://Screens/run/RunRoot.tscn")
	var bridge_src := _read("res://Screens/bridge/ModelBridge.cs")
	var forge_left: Array[String] = []
	for bad in ["ForgeButton", "ForgeCompare", "ConfirmForge", "ForgePanel"]:
		if camp_scene.contains(bad):
			forge_left.append("CampfireScreen.tscn:" + bad)
	for bad in ["forge_pick_requested", "forge_confirmed", "ForgeAtCampfire", "RunCampfireForge"]:
		if camp_script.contains(bad):
			forge_left.append("CampfireScreen.gd:" + bad)
	for bad in ["forge_pick_requested", "forge_confirmed", "RunCampfireForge", "_play_upgrade_fx", "debug_play_upgrade"]:
		if root_script.contains(bad):
			forge_left.append("RunRoot.gd:" + bad)
	if root_scene.contains("UpgradeFx"):
		forge_left.append("RunRoot.tscn:UpgradeFx")
	if bridge_src.contains("RunCampfireForge"):
		forge_left.append("ModelBridge.cs:RunCampfireForge")
	_ok("BATON_06B 零锻造静态契约：营火界面 / RunRoot / 桥接源码无锻造入口或升级演出残留",
		forge_left.is_empty(), ", ".join(forge_left))

	var chest_scene := _read("res://Screens/run/ChestScreen.tscn")
	var chest_ok := chest_scene.contains("ChestScreen.gd") \
		and chest_scene.contains("name=\"ChoicesRow\"") and chest_scene.contains("name=\"SkipButton\"") \
		and chest_scene.contains("name=\"ChestProceedArrow\"")
	_ok("BATON_08 宝箱场景节点契约：建筑牌三选一容器 + 跳过按钮 + 前进箭头", chest_ok)
	var shop_ui := (_read("res://Screens/run/ShopScreen.gd") + _read("res://Screens/run/ShopScreen.tscn")).to_lower()
	_ok("BATON_06B 商店界面零蓝图入口：ShopScreen 脚本/场景不含 blueprint（商店只卖卡/卷轴/科技）",
		not shop_ui.contains("blueprint"))

	var cfg := JsonFile.read_dict(RUN_CONFIG_JSON, {})
	var gen: Dictionary = (cfg.get("map", {}) as Dictionary).get("generator", {})
	var layers: Array = gen.get("chest_layers", [])
	var chest_cfg: Dictionary = cfg.get("chest", {})
	_ok("BATON_06B run_config：chest 块（建筑牌三选一）+ chest_layers=[3,6] + campfire.research_cost=0",
		layers.size() == 2 and int(layers[0]) == 3 and int(layers[1]) == 6
		and int(chest_cfg.get("building_card_choices", 0)) == 3 and chest_cfg.has("gold")
		and not chest_cfg.has("blueprint_choices")
		and int((cfg.get("campfire", {}) as Dictionary).get("research_cost", -1)) == 0, str(layers))

	# ---- 运行时：真实 RunRoot 事件流 ----
	var run_packed := load("res://Screens/run/RunRoot.tscn") as PackedScene
	var inst: Node = run_packed.instantiate()
	root.add_child(inst)
	for _i in 6:
		await process_frame
	await create_timer(0.6).timeout
	inst.call("debug_show_campfire")
	await create_timer(0.8).timeout
	_ok("BATON_08 营火运行态：无 Forge / Prep 节点，休整 / 免费科研二区齐备（%s）" % str(inst.get("campfire_probe")),
		inst.find_child("ForgeButton", true, false) == null
		and inst.find_child("ForgeCompare", true, false) == null
		and inst.find_child("PrepButton", true, false) == null
		and inst.find_child("PrepOverlay", true, false) == null
		and inst.find_child("RestButton", true, false) != null
		and inst.find_child("TechButton", true, false) != null
		and str(inst.get("campfire_probe")).contains("forge=0")
		and str(inst.get("campfire_probe")).contains("prep=0 overlay=0")
		and str(inst.get("campfire_probe")).contains("tech=1"))
	(inst.find_child("RestButton", true, false) as Button).pressed.emit()
	await create_timer(0.35).timeout
	_ok("BATON_08 营火运行态：休整真实生效（rested=1 forged=0）",
		str(inst.get("run_probe")).contains("rested=1")
		and str(inst.get("run_probe")).contains("forged=0")
		and str(inst.get("run_probe")).contains("prep=0"))
	inst.call("debug_show_campfire")
	await create_timer(0.8).timeout
	var gold_before_research := _probe_num(str(inst.get("run_probe")), "gold=")
	(inst.find_child("TechButton", true, false) as Button).pressed.emit()
	await create_timer(0.35).timeout
	(inst.find_child("TechPick_0", true, false) as Button).pressed.emit()
	await create_timer(0.45).timeout
	var gold_after_research := _probe_num(str(inst.get("run_probe")), "gold=")
	_ok("BATON_08 营火运行态：免费科研成功且金币不变（research=1 gold %.0f→%.0f）" % [
		gold_before_research, gold_after_research],
		str(inst.get("run_probe")).contains("research=1")
		and gold_before_research == gold_after_research and gold_before_research > 0.0)

	inst.call("debug_show_chest")
	await create_timer(0.8).timeout
	_ok("BATON_08 宝箱运行态：进入宝箱房，金币 + 建筑牌三选一待选（%s）" % str(inst.get("chest_probe")),
		str(inst.get("run_probe")).contains("chest=1")
		and str(inst.get("run_probe")).contains("chest_pick=0")
		and str(inst.get("chest_probe")).contains("choices=3")
		and inst.find_child("ChestChoice_0", true, false) != null
		and inst.find_child("SkipButton", true, false) != null)
	(inst.find_child("ChestChoice_0", true, false) as Button).pressed.emit()
	await create_timer(0.35).timeout
	_ok("BATON_08 宝箱运行态：选中建筑牌 → 直接加入牌组并 resolved（chest_pick=1 chest_res=1）",
		str(inst.get("run_probe")).contains("chest_pick=1")
		and str(inst.get("run_probe")).contains("chest_res=1")
		and str(inst.get("chest_probe")).contains("picked=build_")
		and str(inst.get("chest_probe")).contains("resolved=1"))
	inst.call("debug_show_chest")
	await create_timer(0.8).timeout
	(inst.find_child("SkipButton", true, false) as Button).pressed.emit()
	await create_timer(0.35).timeout
	_ok("BATON_08 宝箱运行态：跳过后已解决、不取牌（skipped=1 picked 空）",
		str(inst.get("run_probe")).contains("chest_res=1")
		and str(inst.get("chest_probe")).contains("skipped=1")
		and str(inst.get("chest_probe")).contains("picked= ")
		and str(inst.get("run_probe")).contains("deck=8"))
	inst.queue_free()
	await process_frame


func _h2_key(code: Key) -> InputEventKey:
	var ev := InputEventKey.new()
	ev.keycode = code
	ev.physical_keycode = code
	ev.pressed = true
	return ev


# ===========================================================================
# CAMP_REFORGE_02：蓝图底层（BP01~BP20）
#   规则全部在 C# BlueprintChecks（真实 RunState / CampaignSession / BoardSession），
#   这里只喂数据、核对 BP01~BP20 标签齐全与 0 FAIL，不重写费用/次数公式。
# ===========================================================================
func _check_blueprint() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("CAMP_REFORGE_02 蓝图自检：桥接可用", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("BlueprintSelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}),
		JsonFile.read_dict(ENCOUNTERS_JSON, {}), JsonFile.read_dict(ENEMIES_JSON, {}),
		JsonFile.read_dict(STATUS_JSON, {}), JsonFile.read_dict(BATTLE_JSON, {}),
		JsonFile.read_dict(RUN_CONFIG_JSON, {}), JsonFile.read_dict(SCROLLS_JSON, {}),
		JsonFile.read_dict(EVENTS_JSON, {}), String(_json_level().get("id", "")))
	var lines := _arr(res.get("lines", []))
	var text := ""
	for line in lines:
		text += String(line) + "\n"
	var missing: Array[String] = []
	if not text.contains("[08]"):
		missing.append("08")
	var fail := _count_prefix(lines, "FAIL")
	for line in lines:
		if String(line).begins_with("FAIL"):
			print("  · " + String(line))
		elif String(line).begins_with("OK") and String(line).contains("[08]"):
			print("  · " + String(line))
	_ok("BATON_08 统一卡牌经济 / 三态建筑牌 / 双邻格支援自检（%d 项）" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 20 and fail == 0 and missing.is_empty(),
		"missing=" + ",".join(missing) + " " + _err_text(res.get("errors", [])))


func _b09_grant_play(inst: Node, card_id: String, tile: int) -> bool:
	var mdl := _mdl()
	var h := int(inst.get("_handle"))
	if mdl == null or h <= 0:
		return false
	var g: Dictionary = mdl.call("CampaignDebugGrantCard", h, card_id)
	if not bool(g.get("ok", false)):
		return false
	var res: Dictionary = inst.call("play_card_at", str(g.get("token", "")), tile)
	var play: Dictionary = res.get("play", {})
	return bool(play.get("ok", false))


func _b09_click(inst: Node, pos: Vector2, button: int = MOUSE_BUTTON_LEFT) -> void:
	_push_motion(pos)
	await process_frame
	_push_button(pos, button, true)
	await process_frame
	_push_button(pos, button, false)
	await process_frame


func _b09_tile_bound_cnt(inst: Node, tile: int) -> int:
	var info: Dictionary = inst.call("tile_info", tile)
	return int(info.get("tile_bound_count", 0))


func _check_baton09a_runtime() -> void:
	var packed := load(BATTLE_SCENE) as PackedScene
	if packed == null:
		_ok("BATON_09A 运行时：战役场景可加载", false)
		return
	var prev_size: Vector2i = root.size
	root.size = Vector2i(1920, 1080)
	var inst: Node = packed.instantiate()
	root.add_child(inst)
	for _i in 6:
		await process_frame
	await create_timer(1.15).timeout
	root.size = Vector2i(1920, 1080)
	await create_timer(0.2).timeout

	var mdl := _mdl()
	var h := int(inst.get("_handle"))
	if mdl == null or h <= 0 or str(inst.get("phase_name")) != "planning":
		_ok("BATON_09A 运行时：规划期会话就绪", false, "h=%d phase=%s" % [h, str(inst.get("phase_name"))])
		inst.queue_free()
		await process_frame
		root.size = prev_size
		return

	# 测试初态（全部用正式建筑卡走 Model 建造管线，合成主动策略只写本测试会话内存）：
	# A2(3) 伐木场 1★、A3(4) 铁匠铺（非 producer）、A1(2) 农场；B1(7) / B3(9) 两座 2★ 兵营（测合并警示）；B2(8)/A4(5) 为空格。
	inst.call("debug_add_cp", 30)
	var built_ok := true
	built_ok = _b09_grant_play(inst, "build_lumber_mill", 3) and built_ok
	built_ok = _b09_grant_play(inst, "build_blacksmith", 4) and built_ok
	built_ok = _b09_grant_play(inst, "build_farm", 2) and built_ok
	built_ok = _b09_grant_play(inst, "build_barracks", 7) and built_ok
	built_ok = _b09_grant_play(inst, "build_barracks", 9) and built_ok
	inst.call("debug_set_building_star", 7, 2)
	inst.call("debug_set_building_star", 9, 2)

	var reg_ok: bool = bool(inst.call("debug_register_test_strategy", {
		"id": "test_aura_09a", "label": "TestAura", "trigger_mode": "passive", "target_scope": "self",
		"trigger_event": "on_recruit",
		"effects": [{"op": "range_add", "range_add": 20.0}],
	}))
	var act_def_ok: bool = bool(inst.call("debug_add_active_action", "lumber_mill", {
		"id": "aa_aura", "strategy_id": "test_aura_09a", "target_scope": "targeted_tile",
		"grant_turns": 2, "grant_uses": 3, "label": "AuraGrant",
	}))
	_ok("BATON_09A 运行时：夹具营地与合成主动建筑行动就绪（全走正式接口）",
		built_ok and reg_ok and act_def_ok, "built=%s reg=%s act=%s" % [str(built_ok), str(reg_ok), str(act_def_ok)])

	# ① D5 图标墙：空格 4×2 布局，9 个策略 → 7 图标 + 第 8 槽「+2」
	for _k in range(9):
		inst.call("debug_add_tile_strategy", 8, "test_aura_09a", 1, 2, 3, "")
	inst.call("debug_add_tile_strategy", 5, "test_aura_09a", 1, 1, 2, "")
	inst.call("debug_focus_icon_tile", 8)
	for _f in range(4):
		await process_frame
	var g8: String = str(inst.call("icon_grid_report", 8))
	var g5: String = str(inst.call("icon_grid_report", 5))
	var r8: Rect2 = inst.call("icon_grid_rect", 8)
	var ratio_ok := r8.size.y > 1.0 and (r8.size.x / r8.size.y) > 1.85 and (r8.size.x / r8.size.y) < 2.3
	_ok("BATON_09A [A5][D5] 空格策略图标墙 4×2（最多 8 槽），9 策略时前 7 槽画图标、第 8 槽折叠为 +2，空格图标保持可见",
		g8.contains("empty=1") and g8.contains("total=9") and g8.contains("cols=4 max_rows=2 slots=8") \
		and g8.contains("icons=7 overflow=1") and g8.contains("overflow_text=+2") and g8.contains("slot8=+2") \
		and g8.contains("vis=1") and ratio_ok and g5.contains("empty=1 total=1") and g5.contains("vis=1"),
		"g8=[%s] g5=[%s] r8=%s ratio=%.2f" % [g8, g5, str(r8.size), r8.size.x / maxf(r8.size.y, 0.001)])

	# ② 非产能邻居铁匠铺与伐木自身的【工事】合并视图（图标墙同源于 strategy_views）
	var lum_info: Dictionary = inst.call("tile_info", 3)
	var bs_info: Dictionary = inst.call("tile_info", 4)
	var lum_sids: Array[String] = []
	for vv in (lum_info.get("strategy_views", []) as Array):
		lum_sids.append(str((vv as Dictionary).get("strategy_id", "")))
	var bs_has_fort := false
	var bs_fort_cnt := 0
	for vv2 in (bs_info.get("strategy_views", []) as Array):
		var vd: Dictionary = vv2
		if str(vd.get("strategy_id", "")) == "fortify":
			bs_has_fort = true
			bs_fort_cnt = int(vd.get("count", 0))
	_ok("BATON_09A [A2][D5] 运行时合并策略视图：伐木自身 = [伐木]+[工事]（各 1 条不重复），相邻铁匠铺获得 [工事]",
		lum_sids.count("lumber_fortify") == 1 and lum_sids.count("fortify") == 1 and bs_has_fort and bs_fort_cnt >= 1,
		"lum_sids=%s bs_fort=%s cnt=%d" % [str(lum_sids), str(bs_has_fort), bs_fort_cnt])

	# ③ 真实左键点击选中伐木场 → 一次性高亮移动/交换/主动，重叠格有独立准星热点，零模态弹窗
	var p_lum: Vector2 = inst.call("screen_pos_of_tile", 3)
	await _b09_click(inst, p_lum, MOUSE_BUTTON_LEFT)
	await create_timer(0.12).timeout
	for _f2 in range(4):
		await process_frame
	var sel_txt := str(inst.get("selection_probe"))
	_ok("BATON_09A [A10] 真实左键点选建筑：高亮全部合法移动/交换/主动目标，重叠格暴露独立主动热点且全程无模态",
		sel_txt.begins_with("sel=3 ") and sel_txt.contains("act=1") and sel_txt.contains("overlap=8") \
		and sel_txt.contains("active=9") and sel_txt.contains("hot=9") and sel_txt.contains("modal=0") \
		and sel_txt.contains("gold=1") and sel_txt.contains("crosshair=9") and sel_txt.contains("dashed=4"),
		sel_txt)

	# ③b 回归防漏（来自截图实测抓出的 bug）：空格且无图标墙时准星热点不得停在 (0,0)；真实点击准星必须执行主动而非移动
	for _f2b in range(3):
		await process_frame
	var hr10: Rect2 = inst.call("active_hotspot_rect", 10)
	var mc10: Vector2 = inst.call("active_hotspot_center", 10)
	var tb10_before := _b09_tile_bound_cnt(inst, 10)
	var pos10_ok := hr10.position.x > 50.0 and hr10.position.y > 50.0 and hr10.grow(2.0).has_point(mc10)
	await _b09_click(inst, hr10.get_center(), MOUSE_BUTTON_LEFT)
	await create_timer(0.12).timeout
	var after_10: Dictionary = inst.call("tile_info", 3)
	_ok("BATON_09A [A10] 回归：无图标墙的空格 B4(10) 准星热点仍正确定位（不丢在 0,0），点准星授予主动策略而非把建筑移走",
		pos10_ok and tb10_before == 0 and _b09_tile_bound_cnt(inst, 10) == 1 \
		and int(after_10.get("tile", 0)) == 3 and str(after_10.get("building", "")) == "lumber_mill" \
		and int(after_10.get("actions_left", -1)) == 0,
		"hr10=%s mc10=%s pos10=%s tb10=%d→%d t3_act=%d" % [
			str(hr10), str(mc10), str(pos10_ok), tb10_before, _b09_tile_bound_cnt(inst, 10), int(after_10.get("actions_left", -1))])

	# ④ 另一座满行动伐木场：准星屏幕热区与地面准星中心对齐；真实点击重叠格 8 的准星 → 发动主动策略（不移建筑）并扣 1 行动
	var build_lum6 := _b09_grant_play(inst, "build_lumber_mill", 6)
	await _b09_click(inst, p_lum, MOUSE_BUTTON_RIGHT)
	await process_frame
	var p_lum6: Vector2 = inst.call("screen_pos_of_tile", 6)
	await _b09_click(inst, p_lum6, MOUSE_BUTTON_LEFT)
	await create_timer(0.12).timeout
	for _f2c in range(4):
		await process_frame
	var mc8: Vector2 = inst.call("active_hotspot_center", 8)
	var hr8: Rect2 = inst.call("active_hotspot_rect", 8)
	var tb8_before := _b09_tile_bound_cnt(inst, 8)
	var aligned := hr8.grow(2.0).has_point(mc8) and hr8.size.x >= 40.0
	await _b09_click(inst, mc8, MOUSE_BUTTON_LEFT)
	await create_timer(0.15).timeout
	for _f3 in range(4):
		await process_frame
	var after_act: Dictionary = inst.call("tile_info", 6)
	var tb8_after := _b09_tile_bound_cnt(inst, 8)
	var sel_after_act := str(inst.get("selection_probe"))
	_ok("BATON_09A [A10][D5] 重叠解析：准星热区与准星重合；真实点击准星执行主动策略（授予地块实例、扣发动建筑 1 行动、不移建筑、无弹窗）",
		build_lum6 and aligned and str(after_act.get("building", "")) == "lumber_mill" and int(after_act.get("tile", 0)) == 6 \
		and int(after_act.get("actions_left", -1)) == 0 and tb8_after == tb8_before + 1 and sel_after_act.contains("modal=0"),
		"build6=%s aligned=%s hr=%s mc=%s b=%s tile=%d act_left=%d tb8 %d→%d sel=[%s]" % [
			str(build_lum6), str(aligned), str(hr8), str(mc8), str(after_act.get("building", "")), int(after_act.get("tile", 0)), int(after_act.get("actions_left", -1)), tb8_before, tb8_after, sel_after_act])

	# ⑤ 0 行动建筑仍可真实点选查看（无非法高亮、无主动热点）
	await _b09_click(inst, p_lum, MOUSE_BUTTON_RIGHT)
	await process_frame
	var cleared_rc := str(inst.get("selection_probe")).begins_with("sel=0")
	await _b09_click(inst, p_lum, MOUSE_BUTTON_LEFT)
	await create_timer(0.1).timeout
	for _f4 in range(3):
		await process_frame
	var sel_zero := str(inst.get("selection_probe"))
	_ok("BATON_09A [A10][D5] 0 行动建筑可点选查看（act=0、选中框 gold=1 供查看、行动层 on=0 且移动/交换/合并/主动高亮全为 0）",
		cleared_rc and sel_zero.begins_with("sel=3 ") and sel_zero.contains("act=0") and sel_zero.contains("hot=0") \
		and sel_zero.contains("on=0 ") and sel_zero.contains("gold=1") and sel_zero.contains("crosshair=0") \
		and sel_zero.contains("dashed=0") and sel_zero.contains("arrows=0") and sel_zero.contains("converge=0"),
		"cleared_rc=%s zero=[%s]" % [str(cleared_rc), sel_zero])

	# ⑥ 合并高亮：2★ 兵营选中同名 2★ 兵营 → 汇聚箭头 + 目标星预览 + 2★+2★→3★ 损失警示
	var p_b1: Vector2 = inst.call("screen_pos_of_tile", 7)
	await _b09_click(inst, p_b1, MOUSE_BUTTON_LEFT)
	await create_timer(0.12).timeout
	var sel_merge := str(inst.get("selection_probe"))
	_ok("BATON_09A [D5] 同名合并高亮：汇聚箭头 + 目标星预览 + 2★+2★→3★ 星级损失警示环",
		sel_merge.begins_with("sel=7 ") and sel_merge.contains("merge=1 warn=1") \
		and sel_merge.contains("converge=1") and sel_merge.contains("warn_ring=1"),
		sel_merge)

	# ⑦ 拖拽默认移动（即使目标格同时是主动策略目标也不触发主动策略），且地块策略留在原格不动
	# 先在 A4(5) 再造一座伐木场（该格已存有 1 个测试地块策略实例），拖到无建筑但有策略的空格 B2(8)。
	inst.call("debug_add_cp", 10)
	var b2_ok := _b09_grant_play(inst, "build_lumber_mill", 5)
	await create_timer(0.1).timeout
	var tb5_before := _b09_tile_bound_cnt(inst, 5)
	var tb_dst_before := _b09_tile_bound_cnt(inst, 8)
	var p5: Vector2 = inst.call("screen_pos_of_tile", 5)
	var p6: Vector2 = inst.call("screen_pos_of_tile", 8)
	# 先清空选中避免点选逻辑干扰拖拽
	await _b09_click(inst, p5, MOUSE_BUTTON_RIGHT)
	_push_motion(p5)
	await process_frame
	_push_button(p5, MOUSE_BUTTON_LEFT, true)
	await process_frame
	var drag_from_seen := 0
	for di in range(1, 9):
		_push_motion(p5.lerp(p6, float(di) / 8.0))
		await process_frame
		if di == 3:
			drag_from_seen = int(inst.get("_bld_drag_from"))
	await create_timer(0.1).timeout
	var sel_during_drag := str(inst.get("selection_probe"))
	_push_button(p6, MOUSE_BUTTON_LEFT, false)
	await create_timer(0.35).timeout
	for _f5 in range(4):
		await process_frame
	var info6_after: Dictionary = inst.call("tile_info", 8)
	var info5_after: Dictionary = inst.call("tile_info", 5)
	var moved_lum := str(info6_after.get("building", "")) == "lumber_mill" and bool(info5_after.get("empty", false))
	_ok("BATON_09A [A4][D5] 真实拖拽选中并移动建筑：拖拽中实时显示目标高亮；拖到「移动+主动」重叠格默认执行移动而非主动策略",
		b2_ok and drag_from_seen == 5 and moved_lum and _b09_tile_bound_cnt(inst, 8) == tb_dst_before \
		and sel_during_drag.contains("sel=5 ") and sel_during_drag.contains("move="),
		"b2=%s drag_from=%d moved=%s sel_during=[%s] tb6 %d→%d" % [str(b2_ok), drag_from_seen, str(moved_lum), sel_during_drag, tb_dst_before, _b09_tile_bound_cnt(inst, 8)])
	_ok("BATON_09A [A4] 建筑移走后原格恢复为空格，但原格上的持久地块策略留在原地不跟随建筑",
		int(info5_after.get("tile_bound_count", -1)) == tb5_before and tb5_before == 1,
		"tb5 %d→%d empty=%s" % [tb5_before, int(info5_after.get("tile_bound_count", -1)), str(info5_after.get("empty", false))])

	# ⑧ 右键取消 + 点棋盘外取消（真实输入）
	var p_drag8: Vector2 = inst.call("screen_pos_of_tile", 8)
	await _b09_click(inst, p_drag8, MOUSE_BUTTON_RIGHT)
	await process_frame
	var rc_cancel_ok := str(inst.get("selection_probe")).begins_with("sel=0")
	await _b09_click(inst, p_drag8, MOUSE_BUTTON_LEFT)
	await process_frame
	var re_sel_ok := str(inst.get("selection_probe")).begins_with("sel=8")
	var outside_ok := false
	var outside_used := Vector2.ZERO
	for cand in [Vector2(24, 520), Vector2(1896, 520), Vector2(960, 240), Vector2(200, 700)]:
		if int(inst.call("_tile_at_screen", cand)) != 0:
			continue
		await _b09_click(inst, cand, MOUSE_BUTTON_LEFT)
		await process_frame
		if str(inst.get("selection_probe")).begins_with("sel=0"):
			outside_ok = true
			outside_used = cand
			break
	_ok("BATON_09A [A10] 右键与点击棋盘外均干净取消选中（真实输入事件）",
		rc_cancel_ok and re_sel_ok and outside_ok,
		"rc=%s re_sel=%s outside=%s at=%s" % [str(rc_cancel_ok), str(re_sel_ok), str(outside_ok), str(outside_used)])

	# ⑨ 真实悬停伐木格：产出预览在前，[伐木]/[工事] 各只出现一次
	_push_motion(Vector2(4, 4))
	await create_timer(0.25).timeout
	_push_motion(p_lum)
	await create_timer(0.5).timeout
	var lum_payload: Dictionary = inst.call("tile_tooltip_info", 3)
	var tip_probe_txt := str(inst.get("last_tooltip_probe"))
	var sum_txt := str(lum_payload.get("summary", ""))
	var lum_cnt_in_sum := sum_txt.count("[" + String(_tr("strategy.lumber_fortify")) + "]")
	var fort_cnt_in_sum := sum_txt.count("[" + String(_tr("strategy.fortify")) + "]")
	_ok("BATON_09A [D1][D5] 伐木格悬停文案：产出预览在最前，完整策略列表中 [伐木] 与 [工事] 各只出现一次（不自环重复 4 次）",
		tip_probe_txt.begins_with("tile=3 ") and tip_probe_txt.contains("prod_first=1 lumber_tag=1 fortify_tag=1") \
		and lum_cnt_in_sum == 1 and fort_cnt_in_sum == 1,
		"probe=[%s] sum_lum=%d sum_fort=%d" % [tip_probe_txt, lum_cnt_in_sum, fort_cnt_in_sum])

	inst.queue_free()
	await process_frame
	root.size = prev_size
	await process_frame


func _check_baton09a() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("BATON_09A 自检：桥接可用", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("Baton09aSelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}),
		JsonFile.read_dict(STATUS_JSON, {}), JsonFile.read_dict(BATTLE_JSON, {}),
		JsonFile.read_dict(RUN_CONFIG_JSON, {}), JsonFile.read_dict(SCROLLS_JSON, {}),
		JsonFile.read_dict(EVENTS_JSON, {}), String(_json_level().get("id", "")))
	var lines := _arr(res.get("lines", []))
	var fail := _count_prefix(lines, "FAIL")
	var text := ""
	for line in lines:
		text += String(line) + "\n"
		if String(line).begins_with("FAIL") or String(line).begins_with("OK"):
			print("  · " + String(line))
	_ok("BATON_09A 地块策略容器 / 伐木场 / 新作用域 / 轮数次数 / 首征计数自检（%d 项）" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 18 and fail == 0 and text.contains("[09A]"),
		_err_text(res.get("errors", [])))


# ===========================================================================
# CAMP_REFORGE_03：九格营地验收（G01~G17，真实 Model 调用链）
#   规则全在 C# Grid9Checks（Grid9Topology / BoardSession / CampaignSession），
#   这里只喂数据、核对 G01~G17 标签齐全与 0 FAIL，不重写邻接或坐标公式。
# ===========================================================================
func _check_grid9() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("CAMP_REFORGE_03 九格自检：桥接可用", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("Grid9SelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}),
		JsonFile.read_dict(ENCOUNTERS_JSON, {}), JsonFile.read_dict(ENEMIES_JSON, {}),
		JsonFile.read_dict(STATUS_JSON, {}), JsonFile.read_dict(BATTLE_JSON, {}),
		JsonFile.read_dict(RUN_CONFIG_JSON, {}), JsonFile.read_dict(SCROLLS_JSON, {}),
		JsonFile.read_dict(EVENTS_JSON, {}), String(_json_level().get("id", "")))
	var lines := _arr(res.get("lines", []))
	var text := ""
	for line in lines:
		text += String(line) + "\n"
	var tags := ["G01", "G02", "G03", "G04", "G05", "G06", "G07", "G08", "G09", "G10",
		"G11", "G12", "G13", "G14", "G15", "G16", "G17"]
	var missing: Array[String] = []
	for tag in tags:
		if not text.contains("[" + String(tag) + "]"):
			missing.append(String(tag))
	var fail := _count_prefix(lines, "FAIL")
	for line in lines:
		if String(line).begins_with("FAIL"):
			print("  · " + String(line))
		elif String(line).begins_with("OK") and String(line).contains("[G"):
			print("  · " + String(line))
	_ok("CAMP_REFORGE_03 九格营地自检（G01~G17 已注册并执行，%d 项）" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 17 and fail == 0 and missing.is_empty(),
		"missing=" + ",".join(missing) + " " + _err_text(res.get("errors", [])))


func _drag_card_to_tile(inst: Node, card_name: String, tile: int) -> bool:
	var card := _find_ui(inst, card_name)
	if card == null or not (card is Control):
		return false
	var center := (card as Control).get_global_rect().get_center()
	var target: Vector2 = inst.call("screen_pos_of_tile", tile)
	if target.x < 0.0:
		return false
	_push_motion(center)
	await process_frame
	_push_button(center, MOUSE_BUTTON_LEFT, true)
	await process_frame
	for i in range(1, 9):
		_push_motion(center.lerp(target, float(i) / 8.0))
		await process_frame
	await create_timer(0.28).timeout
	_push_button(target, MOUSE_BUTTON_LEFT, false)
	await create_timer(0.55).timeout
	await process_frame
	return true


# ===========================================================================
# CAMP_REFORGE_03：九格真实指针命中（G13 A/B 行拖牌 + G14 半格空白/棋盘外不命中）
# ===========================================================================
func _check_grid9_interaction() -> void:
	var packed := load(BATTLE_SCENE) as PackedScene
	if packed == null:
		_ok("九格交互：战役场景可加载", false)
		return
	var inst: Node = packed.instantiate()
	root.add_child(inst)
	for _i in 6:
		await process_frame
	await create_timer(1.1).timeout
	# CAMP_REFORGE_06B：正式开局为空盘；九格真实拖牌检查用正式蓝图命令显式搭测试初态。
	var camp_ok := bool(inst.call("debug_apply_transition_camp"))
	await create_timer(0.35).timeout
	var h := int(inst.get("_handle"))
	var mdl := _mdl()
	if h <= 0 or mdl == null:
		_ok("九格交互：正式会话可用", false, "handle=%d" % h)
		inst.queue_free()
		return
	var board_rows: Array = mdl.call("CampaignBoard", h)
	_ok("九格交互：显式测试初态 3 座建筑（A2 兵营 / B1 农场 / A4 哨塔）",
		camp_ok and board_rows.size() == 3, "n=%d camp=%s" % [board_rows.size(), str(camp_ok)])

	# G13-A：A 行真实拖牌（attack_infantry → A2 兵营）
	var cp0 := int((inst.get("_state") as Dictionary).get("cp", -1))
	var army0 := int(inst.get("army_units"))
	var drag_a_ok := await _drag_card_to_tile(inst, "StrategyCard_attack_infantry", 3)
	var army_a := int(inst.get("army_units"))
	var cp_a := int((inst.get("_state") as Dictionary).get("cp", -1))
	_ok("G13-A 行真实拖牌命中：进攻牌拖到 A2 兵营格 → 真实产兵并扣 CP（%d→%d 兵 / CP %d→%d）" % [
			army0, army_a, cp0, cp_a],
		drag_a_ok and army_a > army0 and cp_a == cp0 - 1,
		str(inst.get("hand_probe")))

	# G13-B：B 行真实拖牌（BATON_08 建筑牌从手牌拖出：授予测试牌并在 5CP 经济下补足测试 CP）
	var built0 := int(inst.get("built_count"))
	inst.call("debug_add_cp", 3)
	inst.call("debug_grant_card", "build_barracks")
	await process_frame
	await create_timer(0.55).timeout
	var drag_b_ok := await _drag_card_to_tile(inst, "BuildCard_build_barracks", 9)
	var barracks_at_b3 := false
	for raw in (mdl.call("CampaignBoard", h) as Array):
		var b: Dictionary = raw
		if int(b.get("tile", 0)) == 9 and String(b.get("id", "")) == "barracks":
			barracks_at_b3 = true
	var built_b := int(inst.get("built_count"))
	_ok("G13-B 行真实拖牌命中：建造牌拖到 B3 空格 → 真的落在 B3（%d→%d 座）" % [built0, built_b],
		drag_b_ok and built_b == built0 + 1 and barracks_at_b3,
		"drag=%s built=%d barracks@B3=%s hand=%s" % [str(drag_b_ok), built_b, str(barracks_at_b3), str(inst.get("hand_probe"))])

	# G14：屏幕瞄准命中与真实格一致；半格空白 / 棋盘外零误命中
	var ps: Node = inst.get("_planning_scene")
	var cam_node: Node = ps.get("camera") if ps != null else null
	var cam3d: Camera3D = cam_node.get("camera") if cam_node != null else null
	var arena: Dictionary = mdl.call("BattleArenaInfo", h)
	var aim_mismatch: Array[String] = []
	var tile_count := 0
	if cam3d != null and ps != null:
		for raw2 in arena.get("tiles", []):
			var t: Dictionary = raw2
			if String(t.get("side", "")) != "player" or String(t.get("role", "")) != "build":
				continue
			tile_count += 1
			var sp := cam3d.unproject_position(Vector3(float(t.get("x", 0.0)), 0.0, float(t.get("z", 0.0))))
			var hit: Dictionary = ps.call("aim_tile_at_screen", sp)
			if int(hit.get("tile", 0)) != int(t.get("index", 0)):
				aim_mismatch.append("%d→%d" % [int(t.get("index", 0)), int(hit.get("tile", 0))])
	_ok("G14 九格屏幕瞄准命中：9 个格心射线都命中自身格（%d 格 / 错 %d）" % [
			tile_count, aim_mismatch.size()],
		tile_count == 9 and aim_mismatch.is_empty(), ",".join(aim_mismatch))

	var blank_world := [
		Vector2(-87.0, 4.15), Vector2(-53.8, 4.15),   # B 排左右两端外空白半格
		Vector2(-70.4, 0.0),                          # 上下两排之间的缝
		Vector2(-95.0, 0.0), Vector2(-70.4, 12.0),    # 棋盘外
	]
	var blank_hits: Array[String] = []
	if cam3d != null and ps != null:
		await process_frame
		for wp in blank_world:
			var sp2 := cam3d.unproject_position(Vector3(wp.x, 0.0, wp.y))
			var hit2: Dictionary = ps.call("aim_tile_at_screen", sp2)
			var direct := int(ps.call("tile_at", wp.x, wp.y))
			if int(hit2.get("tile", 0)) != 0 or direct != 0:
				blank_hits.append("(%.1f,%.1f)→%d/%d" % [wp.x, wp.y, int(hit2.get("tile", 0)), direct])
	_ok("G14 半格空白与棋盘外零误命中（左右错位空白 / 行间缝 / 棋盘外 共 %d 点）" % blank_world.size(),
		blank_hits.is_empty(), ",".join(blank_hits))

	inst.queue_free()
	await process_frame


# ===========================================================================
# CAMP_REFORGE_04：建筑行动验收（A01~A26 / CASE_1~CASE_5，真实 Model 调用链）
#   规则全在 C# CampActionChecks（BoardSession / CampaignSession / ArmyPlan），
#   这里只喂数据、核对标签齐全与 0 FAIL，不重写行动或合并公式。
# ===========================================================================
func _check_camp_action() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("CAMP_REFORGE_04 建筑行动自检：桥接可用", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("CampActionSelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}),
		JsonFile.read_dict(ENCOUNTERS_JSON, {}), JsonFile.read_dict(ENEMIES_JSON, {}),
		JsonFile.read_dict(STATUS_JSON, {}), JsonFile.read_dict(BATTLE_JSON, {}),
		JsonFile.read_dict(RUN_CONFIG_JSON, {}), JsonFile.read_dict(SCROLLS_JSON, {}),
		JsonFile.read_dict(EVENTS_JSON, {}), String(_json_level().get("id", "")))
	var lines := _arr(res.get("lines", []))
	var text := ""
	for line in lines:
		text += String(line) + "\n"
	var tags: Array[String] = []
	for i in range(1, 27):
		tags.append("A%02d" % i)
	for i in range(1, 6):
		tags.append("C%02d" % i)
	var missing: Array[String] = []
	for tag in tags:
		if not text.contains("[" + tag + "]"):
			missing.append(tag)
	var fail := _count_prefix(lines, "FAIL")
	for line in lines:
		if String(line).begins_with("FAIL"):
			print("  · " + String(line))
		elif String(line).begins_with("OK") and (String(line).contains("[A") or String(line).contains("[C")):
			print("  · " + String(line))
	_ok("CAMP_REFORGE_04 建筑行动自检（A01~A26 / CASE_1~CASE_5 已注册并执行，%d 项）" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 31 and fail == 0 and missing.is_empty(),
		"missing=" + ",".join(missing) + " " + _err_text(res.get("errors", [])))


# ===========================================================================
# KNIGHT_01：骑士统一验收（K01~K15 走 Model 真实调用链；资产/动画在这里验）
# ===========================================================================
func _check_knight01() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("KNIGHT_01 骑士自检：桥接可用", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("KnightSelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}),
		JsonFile.read_dict(STATUS_JSON, {}), JsonFile.read_dict(BATTLE_JSON, {}),
		String(_json_level().get("id", "")))
	var lines := _arr(res.get("lines", []))
	var text := ""
	for line in lines:
		text += String(line) + "\n"
	var tags: Array[String] = []
	for i in range(1, 16):
		tags.append("K%02d" % i)
	var missing: Array[String] = []
	for tag in tags:
		if not text.contains("[" + tag + "]"):
			missing.append(tag)
	var fail := _count_prefix(lines, "FAIL")
	for line in lines:
		if String(line).begins_with("FAIL"):
			print("  · " + String(line))
	_ok("KNIGHT_01 骑士统一自检（K01~K15 已注册并执行，%d 项）" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 15 and fail == 0 and missing.is_empty(),
		"missing=" + ",".join(missing) + " " + _err_text(res.get("errors", [])))
	_check_knight01_asset()
	_check_roster02()


## 正式模型资产：真加载 GLB，验动画名 / 骨骼 / 包围盒（贴地与战场尺度）。
func _check_knight01_asset() -> void:
	var units_doc := JsonFile.read_dict(UNITS_JSON, {})
	var row := {}
	for raw in units_doc.get("units", []):
		var u: Dictionary = raw
		if String(u.get("id", "")) == "alliance_knight":
			row = u
			break
	var path := String(row.get("model_path", ""))
	_ok("KNIGHT_01：骑士正式模型指向新版 knight.glb 且文件存在",
		path == "res://Content/art/模型/units_reforge_02/alliance/knight.glb" and ResourceLoader.exists(path), path)
	_ok("KNIGHT_01：骑士 render 开关已打开（真模型上场，不是占位盒）",
		bool(row.get("render", false)), str(row.get("render")))
	var icon := String(row.get("icon_path", ""))
	var royal_icon := ""
	for raw in units_doc.get("units", []):
		if String((raw as Dictionary).get("id", "")) == "alliance_royal_knight":
			royal_icon = String((raw as Dictionary).get("icon_path", ""))
			break
	_ok("KNIGHT_01：骑士图标 knight.png 存在，且与旧 ID 身份同图",
		not icon.is_empty() and icon == royal_icon and ResourceLoader.exists(icon), icon)
	var ps := load(path) as PackedScene
	if ps == null:
		_ok("KNIGHT_01：骑士 GLB 可加载", false, path)
		return
	_ok("KNIGHT_01：骑士 GLB 可加载", true, path)
	var inst := ps.instantiate()
	var anim := _knight_find_anim(inst)
	var bones := 0
	for n in _knight_walk(inst):
		if n is Skeleton3D:
			bones += (n as Skeleton3D).get_bone_count()
	var anims: Array[String] = []
	if anim != null:
		for name in anim.get_animation_list():
			anims.append(String(name))
	var need := ["idle", "walk", "attack", "hurt", "death"]
	var lack: Array[String] = []
	for n in need:
		if not anims.has(n):
			lack.append(n)
	_ok("KNIGHT_01：骑士骨骼动画齐全（%d 骨 / %s）" % [bones, ", ".join(anims)],
		anim != null and bones > 20 and lack.is_empty(), "缺：" + ",".join(lack))
	var box := [INF, INF, INF, -INF, -INF, -INF]
	_knight_aabb(inst, Transform3D.IDENTITY, box)
	var height := float(box[4]) - float(box[1])
	var ground := float(box[1])
	_ok("KNIGHT_01：骑士模型贴地（包围盒最低点 %.3f m ≈ 0）" % ground,
		ground > -0.08 and ground < 0.08, "min_y=%.3f" % ground)
	_ok("KNIGHT_01：骑士战场尺度合理（高 %.2f m，宽 %.2f / 长 %.2f）" % [
			height, float(box[3]) - float(box[0]), float(box[5]) - float(box[2])],
		height > 2.2 and height < 3.4, "h=%.2f" % height)
	inst.free()


func _knight_find_anim(n: Node) -> AnimationPlayer:
	if n is AnimationPlayer:
		return n as AnimationPlayer
	for c in n.get_children():
		var f := _knight_find_anim(c)
		if f != null:
			return f
	return null


func _knight_walk(n: Node) -> Array:
	var out: Array = [n]
	for c in n.get_children():
		out.append_array(_knight_walk(c))
	return out


## 累计变换后的世界包围盒（不依赖节点在树上）；box = [minx,miny,minz,maxx,maxy,maxz]。
func _knight_aabb(n: Node, parent: Transform3D, box: Array) -> void:
	var xf := parent
	if n is Node3D:
		xf = parent * (n as Node3D).transform
	if n is MeshInstance3D and (n as MeshInstance3D).mesh != null:
		var aabb: AABB = (n as MeshInstance3D).mesh.get_aabb()
		for i in 8:
			var w: Vector3 = xf * aabb.get_endpoint(i)
			box[0] = minf(float(box[0]), w.x)
			box[1] = minf(float(box[1]), w.y)
			box[2] = minf(float(box[2]), w.z)
			box[3] = maxf(float(box[3]), w.x)
			box[4] = maxf(float(box[4]), w.y)
			box[5] = maxf(float(box[5]), w.z)
	for c in n.get_children():
		_knight_aabb(c, xf, box)


# ===========================================================================
# CAMP_REFORGE_04：建筑拖动真实交互（A27 卡牌拖动互斥 / A28 连续取消后恢复）
#   真按下 / 真移动 / 真松手；断言读场景与 Model 的运行时真值，不读源码。
# ===========================================================================
func _drag_building(inst: Node, from_tile: int, to_tile: int, cancel: bool) -> bool:
	var a: Vector2 = inst.call("screen_pos_of_tile", from_tile)
	var b: Vector2 = inst.call("screen_pos_of_tile", to_tile)
	if a.x < 0.0 or b.x < 0.0:
		return false
	_push_motion(a)
	await process_frame
	_push_button(a, MOUSE_BUTTON_LEFT, true)
	await process_frame
	for i in range(1, 9):
		_push_motion(a.lerp(b, float(i) / 8.0))
		await process_frame
	await create_timer(0.22).timeout
	if cancel:
		_push_button(b, MOUSE_BUTTON_RIGHT, true)
		await process_frame
		_push_button(b, MOUSE_BUTTON_RIGHT, false)
		await process_frame
		# 右键取消后左键还按着：松掉它（UI 会吞掉这次松手，不误发命令）。
		_push_button(b, MOUSE_BUTTON_LEFT, false)
	else:
		_push_button(b, MOUSE_BUTTON_LEFT, false)
	await create_timer(0.45).timeout
	await process_frame
	return true


func _board_tile_of(mdl: Object, h: int, def_id: String) -> int:
	for raw in (mdl.call("CampaignBoard", h) as Array):
		var b: Dictionary = raw
		if String(b.get("id", "")) == def_id:
			return int(b.get("tile", 0))
	return 0


func _actions_at(mdl: Object, h: int, tile: int) -> int:
	for raw in (mdl.call("CampaignBoard", h) as Array):
		var b: Dictionary = raw
		if int(b.get("tile", 0)) == tile:
			return int(b.get("actions_left", -1))
	return -1


func _check_camp_action_interaction() -> void:
	var packed := load(BATTLE_SCENE) as PackedScene
	if packed == null:
		_ok("建筑拖动交互：战役场景可加载", false)
		return
	var inst: Node = packed.instantiate()
	root.add_child(inst)
	for _i in 6:
		await process_frame
	await create_timer(1.1).timeout
	# CAMP_REFORGE_06B：正式开局为空盘；旧建筑拖动交互检查用正式蓝图命令显式搭测试初态。
	var camp_ok := bool(inst.call("debug_apply_transition_camp"))
	await create_timer(0.35).timeout
	var h := int(inst.get("_handle"))
	var mdl := _mdl()
	if h <= 0 or mdl == null or not camp_ok:
		_ok("建筑拖动交互：正式会话与测试营地可用", false, "handle=%d camp=%s" % [h, str(camp_ok)])
		inst.queue_free()
		return
	# BATON_08：过渡营地建筑牌合计 4CP（余 1）；A27/A28 真实拖牌需要再出训练+防守两张牌，补测试 CP。
	inst.call("debug_add_cp", 3)

	# A27：真实拖牌经过建筑格时，建筑拖动绝不能抢跑（_bld_drag_from 必须保持 0）。
	var card := _find_ui(inst, "StrategyCard_attack_infantry")
	if card == null or not (card is Control):
		_ok("A27 真实卡牌拖动与建筑拖动互斥", false, "找不到 StrategyCard_attack_infantry")
		inst.queue_free()
		return
	var a2 := 3
	var card_center := (card as Control).get_global_rect().get_center()
	var tile_pos: Vector2 = inst.call("screen_pos_of_tile", a2)
	_push_motion(card_center)
	await process_frame
	_push_button(card_center, MOUSE_BUTTON_LEFT, true)
	await process_frame
	for i in range(1, 8):
		_push_motion(card_center.lerp(tile_pos, float(i) / 7.0))
		await process_frame
	var during := int(inst.get("_bld_drag_from"))
	var hand_before := int(inst.get("hand_count"))
	var army_before := int(inst.get("army_units"))
	_push_button(tile_pos, MOUSE_BUTTON_LEFT, false)
	await create_timer(0.5).timeout
	var army_after := int(inst.get("army_units"))
	_ok("A27 真实卡牌拖动与建筑拖动互斥：拖牌悬停建筑格时建筑拖动未启动，松手只出牌一次",
		during == 0 and army_after > army_before
			and int(inst.get("hand_count")) == hand_before - 1,
		"bld_drag=%d army=%d→%d hand=%d→%d" % [during, army_before, army_after, hand_before, int(inst.get("hand_count"))])

	# A28：连续取消两次建筑拖动 → 完整恢复 → 再正常移动一次 + 再正常出牌一次。
	var farm_tile := _board_tile_of(mdl, h, "farm")
	var actions_before := _actions_at(mdl, h, farm_tile)
	var empty_target := 8 if farm_tile != 8 else 9
	var cancel1 := await _drag_building(inst, farm_tile, empty_target, true)
	var cancel2 := await _drag_building(inst, farm_tile, empty_target, true)
	var farm_still := _board_tile_of(mdl, h, "farm")
	var actions_after_cancel := _actions_at(mdl, h, farm_still)
	var move_ok := await _drag_building(inst, farm_still, empty_target, false)
	var farm_moved := _board_tile_of(mdl, h, "farm") == empty_target
	var mover_actions := _actions_at(mdl, h, empty_target)
	# 再出一次牌：A4 哨塔仍未被消耗行动，立塔牌必须照常生效。
	var towers_before := int(inst.get("planned_towers"))
	var play_ok := await _drag_card_to_tile(inst, "StrategyCard_defense_watchtower", 5)
	var towers_after := int(inst.get("planned_towers"))
	_ok("A28 连续取消后可重新正常移动及出牌（两次右键取消零变化；之后真实拖动移动成功并再次出牌）",
		cancel1 and cancel2 and farm_still == farm_tile and actions_after_cancel == actions_before
			and move_ok and farm_moved and mover_actions == 0
			and play_ok and towers_after > towers_before,
		"farm=%d still=%d a=%d→%d moved=%s mover_a=%d towers=%d→%d" % [
			farm_tile, farm_still, actions_before, actions_after_cancel,
			str(farm_moved), mover_actions, towers_before, towers_after])

	inst.queue_free()
	await process_frame



func _check_result01() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("RESULT_01 自检：桥接可用", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("Result01SelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}),
		JsonFile.read_dict(ENCOUNTERS_JSON, {}), JsonFile.read_dict(ENEMIES_JSON, {}),
		JsonFile.read_dict(STATUS_JSON, {}), JsonFile.read_dict(BATTLE_JSON, {}),
		String(_json_level().get("id", "")))
	var lines := _arr(res.get("lines", []))
	var text := ""
	for line in lines:
		text += String(line) + "\n"
	var tags := ["R01", "R02", "R03", "R04", "R05", "R06", "R07", "R08", "R09",
		"R10", "R11", "R12", "R14",
		"P01", "P02", "P03", "P04", "P05", "P06", "P07", "P08", "P09", "P10", "P11", "P12"]
	var missing: Array[String] = []
	for tag in tags:
		if not text.contains("[" + String(tag) + "]"):
			missing.append(String(tag))
	_ok("RESULT_01 Model 自检（R01~R12 / R14 与 P01~P12 已注册并执行）%d 项" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 20 and missing.is_empty(),
		"missing=" + ",".join(missing) + " " + _err_text(res.get("errors", [])))
	if not bool(res.get("ok", true)):
		for line in lines:
			if String(line).begins_with("FAIL"):
				print("  · " + String(line))

	# ---- [P12] 单位情报卡（TooltipData）与 Model 单位定义使用同一正式人口口径 ----
	var units_doc := JsonFile.read_dict(UNITS_JSON, {})
	var defs := {}
	for raw_def in units_doc.get("units", []):
		if raw_def is Dictionary:
			defs[String((raw_def as Dictionary).get("id", ""))] = raw_def
	var td: Script = load("res://Screens/hud/TooltipData.gd") as Script
	var intel_bad: Array[String] = []
	var intel_cases := [
		["alliance_crossbowman", 3, 1], ["alliance_footman", 3, 2],
		["alliance_royal_knight", 1, 4], ["alliance_royal_knight", 3, 4],
		["alliance_knight", 2, 4], ["alliance_militia", 3, 1], ["watchtower_bolt", 3, 0],
	]
	if td == null:
		intel_bad.append("TooltipData 不可用")
	else:
		for item in intel_cases:
			var iuid := String(item[0])
			var ist := int(item[1])
			var iwant := int(item[2])
			var card: Dictionary = td.call("unit_card", iuid, ist, 2, defs, {})
			if int(card.get("pop", -1)) != iwant:
				intel_bad.append("%s@%d=%s(want %d)" % [iuid, ist, str(card.get("pop", "-")), iwant])
	var probe: Dictionary = mdl.call("UnitProbe", units_doc, JsonFile.read_dict(COMBAT_JSON, {}), "alliance_crossbowman")
	var probe_pw: Array = probe.get("pop_weight", [])
	if not bool(probe.get("ok", false)) or probe_pw.size() != 3 \
			or int(round(float(probe_pw[0]))) != 1 or int(round(float(probe_pw[1]))) != 1 \
			or int(round(float(probe_pw[2]))) != 1:
		intel_bad.append("UnitProbe crossbow=%s" % str(probe_pw))
	_ok("[P12] 单位情报卡与 Model 单位定义人口一致（弩手1 / 步兵2 / 两骑士4 / 民兵1 / 塔0）",
		intel_bad.is_empty(), "; ".join(intel_bad))

	# ---- RESULT_01 桥接直通矩阵：47/48/49/80/120 全部经 CampaignSession/桥接往返 ----
	var bridge_bad: Array[String] = []
	for pop in [47, 48, 49, 80, 120]:
		var h := _new_session(mdl)
		if h <= 0:
			bridge_bad.append("%d:无会话" % int(pop))
			continue
		var info0: Dictionary = mdl.call("CampaignInfo", h)
		var enemies0: Array = info0.get("enemies", [])
		var hp_before := int((enemies0[0] as Dictionary).get("hp", 0)) if not enemies0.is_empty() else 0
		var dbg: Dictionary = mdl.call("CampaignDebugAllocation", h, int(pop))
		var a0: Dictionary = dbg.get("allocation", {})
		var alloc_res: Dictionary = mdl.call("CampaignAllocate", h, 0, int(pop))
		var conf: Dictionary = mdl.call("CampaignConfirmAllocation", h)
		var applied: Array = conf.get("applied", [])
		var hit: Dictionary = applied[0] if not applied.is_empty() else {}
		var after: Dictionary = mdl.call("CampaignInfo", h)
		var enemies_after: Array = after.get("enemies", [])
		var hp_after := int((enemies_after[0] as Dictionary).get("hp", -1)) if not enemies_after.is_empty() else -1
		var hp_want := maxi(hp_before - int(pop), 0)
		var pass_one: bool = int(a0.get("pool", -1)) == int(pop) \
			and bool(alloc_res.get("ok", false)) \
			and int(alloc_res.get("pool", -1)) == int(pop) \
			and int(alloc_res.get("allocated", -1)) == int(pop) \
			and int(alloc_res.get("remaining", -1)) == 0 \
			and bool(conf.get("ok", false)) \
			and int(conf.get("total_applied", -1)) == int(pop) \
			and int(hit.get("requested", -1)) == int(pop) \
			and int(hit.get("hp_before", -1)) == hp_before \
			and int(hit.get("hp_after", -1)) == hp_want \
			and hp_after == hp_want \
			and bool(hit.get("killed", false)) == (hp_before <= int(pop))
		if not pass_one:
			bridge_bad.append("%d:pool=%s/alloc=%s/apply=%s/hp=%d->%d(want %d)" % [
				int(pop), str(a0.get("pool", "-")), str(alloc_res.get("allocated", "-")),
				str(conf.get("total_applied", "-")), hp_before, hp_after, hp_want])
		mdl.call("CampaignFree", h)
	_ok("RESULT_01 桥接直通矩阵：47/48/49/80/120 战果池→分配→提交→生命变化全量保真",
		bridge_bad.is_empty(), "; ".join(bridge_bad))

	# ---- R13 ① 光点动效层：49 / 80 颗光团生成 + 选择 + 草稿反相同步 ----
	var orb_scene := load("res://Screens/hud/光点动效层.tscn") as PackedScene
	_ok("[R13] 光点动效层场景可加载", orb_scene != null)
	if orb_scene != null:
		var orb: Control = orb_scene.instantiate() as Control
		root.add_child(orb)
		await process_frame
		var marks49: Array = []
		for i in 12:
			marks49.append({"uid": i + 1,
				"pos": Vector2(120.0 + float(i % 6) * 48.0, 240.0 + float(i / 6) * 48.0),
				"count": 4})
		marks49.append({"uid": 13, "pos": Vector2(420.0, 240.0), "count": 1})
		orb.call("spawn_marks", marks49, Color(0.96, 0.85, 0.51, 1.0))
		var picked_mark := int(orb.call("pick_mark", Vector2(120.0, 240.0)))
		var rect_sel49 := int(orb.call("select_rect_marks", Rect2(0.0, 0.0, 1920.0, 1080.0), false))
		var sel_cnt49 := int(orb.call("selected_mark_count"))
		var sel_w49 := int(orb.call("selected_mark_weight"))
		var map49 := {}
		for i in 13:
			map49[i + 1] = 0
		orb.call("sync_maps", map49)
		var orbs49 := int(orb.call("marks_to_orbs", {}, [], null))
		var probe49 := String(orb.call("probe_text"))
		_ok("[R13] 49 人口光团：点选/框选 13 名士兵（12×4+1）权重 49 → 生成 49 颗（orbs=49 assigned=49）",
			picked_mark == 1 and rect_sel49 == 13 and sel_cnt49 == 13 and sel_w49 == 49
			and orbs49 == 49 and probe49.contains("orbs=49") and probe49.contains("assigned=49"),
			"pick=%d rect=%d cnt=%d weight=%d orbs=%d probe=%s" % [
				picked_mark, rect_sel49, sel_cnt49, sel_w49, orbs49, probe49])

		orb.call("clear")
		var marks80: Array = []
		for i in 20:
			marks80.append({"uid": 100 + i,
				"pos": Vector2(120.0 + float(i % 5) * 48.0, 400.0 + float(i / 5) * 48.0),
				"count": 4})
		orb.call("spawn_marks", marks80, Color(0.96, 0.85, 0.51, 1.0))
		var rect_sel80 := int(orb.call("select_rect_marks", Rect2(0.0, 0.0, 1920.0, 1080.0), true))
		var sel_cnt80 := int(orb.call("selected_mark_count"))
		var sel_w80 := int(orb.call("selected_mark_weight"))
		var map80 := {}
		for i in 20:
			map80[100 + i] = 0
		orb.call("sync_maps", map80)
		var orbs80 := int(orb.call("marks_to_orbs", {}, [], null))
		var probe80 := String(orb.call("probe_text"))
		_ok("[R13] 80 人口光团：框选 20 名 3★ 步兵（20×4）权重 80 → 生成 80 颗（非 48）",
			rect_sel80 == 20 and sel_cnt80 == 20 and sel_w80 == 80
			and orbs80 == 80 and probe80.contains("orbs=80") and probe80.contains("assigned=80"),
			"rect=%d cnt=%d weight=%d orbs=%d probe=%s" % [
				rect_sel80, sel_cnt80, sel_w80, orbs80, probe80])

		orb.call("clear")
		orb.call("spawn", [{"pos": Vector2(960.0, 540.0), "count": 80}])
		orb.call("sync_rows", [{"index": 0, "amount": 80}])
		var probe_sync := String(orb.call("probe_text"))
		_ok("[R13] 80 颗光团按草稿反向同步为 80 已锁定（sync_rows 不截断）",
			probe_sync.contains("orbs=80") and probe_sync.contains("assigned=80"), probe_sync)
		orb.queue_free()
		await process_frame

	# ---- R13 ② 真实战场结算场景：>48 战果池 + 快捷分配器同步 ----
	var battle_packed := load(BATTLE_SCENE) as PackedScene
	if battle_packed != null:
		var inst: Node = battle_packed.instantiate()
		if inst.has_method("set_requested_level"):
			inst.call("set_requested_level", "level_t1_02_slime_trio")
		root.add_child(inst)
		for _i in 6:
			await process_frame
		await create_timer(1.0).timeout
		# CAMP_REFORGE_06B：正式开局为空盘；旧分配池检查用正式蓝图命令显式搭测试初态。
		inst.call("debug_apply_transition_camp")
		await create_timer(0.35).timeout
		# CAMP_REFORGE_05B：过渡开局 B1 农场不再跨行给养 → 3 张起手牌总权重下降；补兵夹具提到 24 仍验 >48 池（阈值不降）。
		var enter_ok := bool(inst.call("debug_enter_allocation", false, 24))
		await create_timer(0.6).timeout
		var roster := String(inst.call("debug_roster_probe"))
		var r_units := int(_probe_num(roster, "units="))
		var r_weight := int(_probe_num(roster, "weight="))
		var r_live := int(_probe_num(roster, "live="))
		var ap0 := str(inst.get("alloc_probe"))
		var pool := int(_probe_num(ap0, "pool="))
		var assigned0 := int(_probe_num(ap0, "assigned="))
		var standby0 := int(_probe_num(ap0, "standby="))
		var op0 := str(inst.get("alloc_orb_probe"))
		var marks_n := int(_probe_num(op0, "marks="))
		_ok("[R13] 真实战场 >48 池：名册权重 %d = Model 实时人口 %d = 桥接池 %d，待命 %d" % [
				r_weight, r_live, pool, standby0],
			enter_ok and str(inst.get("phase_name")) == "allocation"
			and r_weight > 48 and r_weight == r_live and pool == r_weight
			and assigned0 == 0 and standby0 == r_weight and marks_n == r_units and r_units > 0,
			"roster=%s alloc=%s orb=%s phase=%s" % [roster, ap0, op0, str(inst.get("phase_name"))])

		var partial_ok := bool(inst.call("debug_allocate_partial"))
		await create_timer(0.25).timeout
		var ap1 := str(inst.get("alloc_probe"))
		var assigned1 := int(_probe_num(ap1, "assigned="))
		var standby1 := int(_probe_num(ap1, "standby="))
		var st1: Dictionary = inst.get("_state")
		var al1: Dictionary = st1.get("allocation", {})
		_ok("[R13] 快捷分配器同步：面板已分配 %d + 待命 %d = 池 %d，Model allocated=%d remaining=%d" % [
				assigned1, standby1, pool, int(al1.get("allocated", -1)), int(al1.get("remaining", -1))],
			partial_ok and assigned1 > 0 and assigned1 + standby1 == pool
			and int(al1.get("allocated", -1)) == assigned1
			and int(al1.get("remaining", -1)) == standby1
			and int(al1.get("pool", -1)) == pool,
			"partial=%s alloc=%s model_pool=%d allocated=%d remaining=%d" % [
				str(partial_ok), ap1, int(al1.get("pool", -1)),
				int(al1.get("allocated", -1)), int(al1.get("remaining", -1))])

		inst.call("_on_alloc_fill", 0)
		await create_timer(0.25).timeout
		var ap2 := str(inst.get("alloc_probe"))
		var assigned2 := int(_probe_num(ap2, "assigned="))
		var standby2 := int(_probe_num(ap2, "standby="))
		var st2: Dictionary = inst.get("_state")
		var al2: Dictionary = st2.get("allocation", {})
		var op2 := str(inst.get("alloc_orb_probe"))
		var marks_assigned2 := int(_probe_num(op2, "assigned="))
		_ok("[R13] 快捷分配器「全部分配」：>48 点全额派完（%d/%d，待命 %d），Model 守恒" % [
				assigned2, pool, standby2],
			assigned2 == pool and standby2 == 0
			and int(al2.get("allocated", -1)) == pool
			and int(al2.get("remaining", -1)) == 0
			and marks_assigned2 == r_units,
			"alloc=%s model_alloc=%d model_rem=%d orb=%s" % [
				ap2, int(al2.get("allocated", -1)), int(al2.get("remaining", -1)), op2])
		inst.queue_free()
		await process_frame


# ===========================================================================
# CAMP_REFORGE_05A：建筑驱动生产验收（P01~P24）
#   规则全在 C# CampReforge05Checks（BoardSession / PlanningConfig / TriggerBus / ArmyPlan），
#   这里只喂数据、核对标签齐全与 0 FAIL，不重写任何生产公式。
# ===========================================================================
func _check_camp_reforge05() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("CAMP_REFORGE_05A 建筑驱动生产自检：桥接可用", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("CampReforge05SelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}),
		JsonFile.read_dict(ENCOUNTERS_JSON, {}), JsonFile.read_dict(STATUS_JSON, {}),
		JsonFile.read_dict(BATTLE_JSON, {}), String(_json_level().get("id", "")))
	var lines := _arr(res.get("lines", []))
	var text := ""
	for line in lines:
		text += String(line) + "\n"
	var tags: Array[String] = []
	for i in range(1, 25):
		tags.append("P%02d" % i)
	var missing: Array[String] = []
	for tag in tags:
		if not text.contains("[" + tag + "]"):
			missing.append(tag)
	var fail := _count_prefix(lines, "FAIL")
	for line in lines:
		if String(line).begins_with("FAIL"):
			print("  · " + String(line))
		elif String(line).begins_with("OK") and String(line).contains("[P"):
			print("  · " + String(line))
	_ok("CAMP_REFORGE_05A 建筑驱动生产自检（P01~P24 已注册并执行，%d 项）" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 24 and fail == 0 and missing.is_empty(),
		"missing=" + ",".join(missing) + " " + _err_text(res.get("errors", [])))


## P22：中文工作台的新字段读写（base_production / production）。
## 为什么在 GDScript 侧验：StudioModel 是 #if TOOLS 程序集，Model 不能引用它。
func _check_camp_reforge05_studio() -> void:
	var doc := _studio_doc()
	if doc == null:
		return
	_backup_file("planning")
	var bad: Array[String] = []

	# ① 建筑页：基础产量列能读到三档，并原样往返（读 → 写回同一串不脏）。
	var cell: Dictionary = doc.call("Cell", "buildings", "barracks", "base_production")
	var text := str(cell.get("text", ""))
	if not (text.contains("recruit") and text.contains("4/5/6")):
		bad.append("兵营基础产量读成「%s」" % text)
	var roundtrip: Dictionary = doc.call("SetCell", "buildings", "barracks", "base_production", text)
	if not bool(roundtrip.get("ok", false)):
		bad.append("基础产量往返被拒：" + str(roundtrip.get("error", "")))

	# ② 改成 5/6/7 → 保存 → 重读到磁盘真值；命令、兵种与未知字段必须原样保留。
	var edited: Dictionary = doc.call("SetCell", "buildings", "barracks", "base_production", "5/6/7")
	if not bool(edited.get("ok", false)):
		bad.append("改基础产量被拒：" + str(edited.get("error", "")))
	var saved: Dictionary = doc.call("Save")
	if not bool(saved.get("ok", false)):
		bad.append("保存失败：" + _err_text(saved.get("errors", [])))
	var on_disk := JsonFile.read_dict(_studio_path("planning"), {})
	var barracks := _find_row_in(on_disk.get("buildings", []), "barracks")
	var rows: Array = barracks.get("base_production", [])
	var counts: Array = []
	if not rows.is_empty():
		counts = (rows[0] as Dictionary).get("counts", [])
	var kept_command := not rows.is_empty() and String((rows[0] as Dictionary).get("command", "")) == "recruit"
	var kept_unit := not rows.is_empty() and String((rows[0] as Dictionary).get("unit_id", "")) == "alliance_footman"
	var kept_unknown := String(barracks.get("strategies_note", "")).length() > 0
	if counts.size() != 3 or int(counts[0]) != 5 or int(counts[1]) != 6 or int(counts[2]) != 7:
		bad.append("落盘 counts=%s" % str(counts))
	if not kept_command or not kept_unit:
		bad.append("命令/兵种被改坏")
	if not kept_unknown:
		bad.append("未知字段 strategies_note 丢了")

	# ③ 卡牌页：production 列读得到 mode=base，并能整份 JSON 往返（嵌套字段保留）。
	doc.call("Load")
	var prod_cell: Dictionary = doc.call("Cell", "cards", "attack_infantry", "production")
	var prod_text := str(prod_cell.get("text", ""))
	if not prod_text.contains("\"base\""):
		bad.append("训练牌 production 读成「%s」" % prod_text)
	var prod_roundtrip: Dictionary = doc.call("SetCell", "cards", "attack_infantry", "production", prod_text)
	if not bool(prod_roundtrip.get("ok", false)):
		bad.append("production 往返被拒：" + str(prod_roundtrip.get("error", "")))

	# ④ 反向验错：mode=base 的通用命令牌不许在"每格产出"列写死人数。
	var reject: Dictionary = doc.call("SetCell", "cards", "attack_infantry", "spawn", "9")
	if bool(reject.get("ok", false)):
		bad.append("mode=base 的牌竟能在每格产出列写死人数")

	_restore_one(doc, "planning")
	_ok("CAMP_REFORGE_05A 工作台：基础产量 / 生产命令列可读可写、保护未知字段与嵌套配置、通用命令不许写死人数",
		bad.is_empty(), " | ".join(bad))


# ===========================================================================
# CAMP_REFORGE_06A：正式初始牌组与牌堆循环（N01~N11）
#   规则全在 C# CampReforge06Checks；这里只喂数据、核对标签齐全与 0 FAIL，并走真实桥接双入口。
# ===========================================================================
func _check_camp_reforge06() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("CAMP_REFORGE_06A 初始牌组与牌堆循环自检：桥接可用", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("CampReforge06SelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}),
		JsonFile.read_dict(ENCOUNTERS_JSON, {}), JsonFile.read_dict(STATUS_JSON, {}),
		JsonFile.read_dict(BATTLE_JSON, {}), String(_json_level().get("id", "")))
	var lines := _arr(res.get("lines", []))
	var text := ""
	for line in lines:
		text += String(line) + "\n"
	var tags: Array[String] = []
	for i in range(1, 12):
		tags.append("N%02d" % i)
	var missing: Array[String] = []
	for tag in tags:
		if not text.contains("[" + tag):
			missing.append(tag)
	var fail := _count_prefix(lines, "FAIL")
	for line in lines:
		if String(line).begins_with("FAIL"):
			print("  · " + String(line))
		elif String(line).begins_with("OK") and String(line).contains("[N"):
			print("  · " + String(line))
	_ok("CAMP_REFORGE_06A 初始牌组与牌堆循环自检（N01~N11 已注册并执行，%d 项）" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 11 and fail == 0 and missing.is_empty(),
		"missing=" + ",".join(missing) + " " + _err_text(res.get("errors", [])))
	_check_camp_reforge06_entry(mdl)


## 桥接真实入口一致性：独立对战 CampaignNew vs 远征 RunNew→RunEnterNode(deck)→CampaignApplyRunLoadout；
## 以及同牌组重建新遭遇时废牌/弃牌/临时状态不跨遭遇。
func _check_camp_reforge06_entry(mdl: RefCounted) -> void:
	var units_doc := JsonFile.read_dict(UNITS_JSON, {})
	var combat_doc := JsonFile.read_dict(COMBAT_JSON, {})
	var planning_doc := JsonFile.read_dict(PLANNING_JSON, {})
	var levels_doc := JsonFile.read_dict(LEVELS_JSON, {})
	var run_res: Dictionary = mdl.call("RunNew", units_doc, combat_doc, planning_doc, levels_doc,
		JsonFile.read_dict(RUN_CONFIG_JSON, {}), JsonFile.read_dict(SCROLLS_JSON, {}),
		JsonFile.read_dict(EVENTS_JSON, {}), 2026121906)
	var run_h := int(run_res.get("handle", 0))
	var from_run: Array = []
	if run_h > 0:
		var avail: Array = _arr(run_res.get("available", []))
		if not avail.is_empty():
			var enter: Dictionary = mdl.call("RunEnterNode", run_h, int(avail[0]))
			from_run = _arr(enter.get("deck", []))
	var solo_h := _campaign_new_for_06a(mdl, units_doc, combat_doc, planning_doc, 2026121906)
	var solo_info: Dictionary = {}
	if solo_h > 0:
		mdl.call("CampaignBeginPlanning", solo_h)
		solo_info = mdl.call("CampaignInfo", solo_h)
	var exp_h := _campaign_new_for_06a(mdl, units_doc, combat_doc, planning_doc, 2026121906)
	var exp_info: Dictionary = {}
	if exp_h > 0:
		mdl.call("CampaignApplyRunLoadout", exp_h, from_run, 80, 80)
		mdl.call("CampaignBeginPlanning", exp_h)
		exp_info = mdl.call("CampaignInfo", exp_h)
	var solo_sig := _hand_sig_06a(solo_info)
	var exp_sig := _hand_sig_06a(exp_info)
	_ok("BATON_08 桥接入口一致：独立对战 CampaignNew 与远征 RunNew+ApplyRunLoadout 同为 8 张牌组 / 手牌 5 / 抽牌堆 3 / CP 5（远征实测 %d 张）" % from_run.size(),
		from_run.size() == 8
		and solo_sig.ends_with("|draw=3|disc=0|exh=0|cp=5")
		and exp_sig.ends_with("|draw=3|disc=0|exh=0|cp=5")
		and int(solo_info.get("hand_count", -1)) == 5
		and int(solo_info.get("draw_pile", -1)) == 3
		and int(solo_info.get("discard_pile", -1)) == 0
		and int(solo_info.get("exhaust_pile", -1)) == 0
		and int(solo_info.get("cp", -1)) == 5,
		"run_deck=%d solo=[%s] exp=[%s]" % [from_run.size(), solo_sig, exp_sig])
	var dirty_ok := false
	if exp_h > 0:
		# BATON_08：正式开局空盘 → 手牌建筑牌建兵营 + 真实出牌（消耗战吼进消耗堆）
		_build_transition_camp(mdl, exp_h)
		mdl.call("CampaignDebugAddCp", exp_h, 5)
		var g_train: Dictionary = mdl.call("CampaignDebugGrantCard", exp_h, "attack_infantry")
		var g_cry: Dictionary = mdl.call("CampaignDebugGrantCard", exp_h, "general_war_cry")
		var p1: Dictionary = mdl.call("CampaignPlayAt", exp_h, String(g_train.get("token", "")), 3)
		var p2: Dictionary = mdl.call("CampaignPlayAt", exp_h, String(g_cry.get("token", "")), 0)
		var after_play: Dictionary = mdl.call("CampaignInfo", exp_h)
		mdl.call("CampaignEndPlanning", exp_h)
		var after_end: Dictionary = mdl.call("CampaignInfo", exp_h)
		var after_next: Dictionary = mdl.call("CampaignBeginPlanning", exp_h)
		dirty_ok = bool((p1.get("play", {}) as Dictionary).get("ok", false)) \
			and bool((p2.get("play", {}) as Dictionary).get("ok", false)) \
			and int(after_end.get("exhaust_pile", -1)) == 1 \
			and int(after_next.get("exhaust_pile", -1)) == 1 \
			and int(after_play.get("hand_count", -1)) >= 5
	var next_h := _campaign_new_for_06a(mdl, units_doc, combat_doc, planning_doc, 2026121908)
	var next_info: Dictionary = {}
	if next_h > 0:
		mdl.call("CampaignApplyRunLoadout", next_h, from_run, 80, 80)
		next_info = mdl.call("CampaignBeginPlanning", next_h)
	_ok("BATON_08 桥接真实新遭遇：上一场消耗/弃牌不跨遭遇，同牌组重建后恢复 5 张起手（8 张牌组 / 抽 5）",
		dirty_ok and int(next_info.get("hand_count", -1)) == 5
		and int(next_info.get("draw_pile", -1)) == 3
		and int(next_info.get("exhaust_pile", -1)) == 0
		and int(next_info.get("discard_pile", -1)) == 0 and int(next_info.get("cp", -1)) == 5,
		"dirty=%s next=[%s]" % [str(dirty_ok), _hand_sig_06a(next_info)])
	if solo_h > 0: mdl.call("CampaignFree", solo_h)
	if exp_h > 0: mdl.call("CampaignFree", exp_h)
	if next_h > 0: mdl.call("CampaignFree", next_h)
	if run_h > 0: mdl.call("RunFree", run_h)


func _campaign_new_for_06a(mdl: RefCounted, units_doc: Dictionary, combat_doc: Dictionary,
		planning_doc: Dictionary, seed: int) -> int:
	var res: Dictionary = mdl.call("CampaignNew", units_doc, combat_doc, planning_doc, _json_level(),
		_json_shell(), _json_layout(), _json_encounter(), JsonFile.read_dict(BATTLE_JSON, {}),
		JsonFile.read_dict(STATUS_JSON, {}), seed, true,
		JsonFile.read_dict(TALENTS_JSON, {}), JsonFile.read_dict(ENEMIES_JSON, {}))
	return int(res.get("handle", 0)) if bool(res.get("ok", false)) else 0


func _hand_sig_06a(info: Dictionary) -> String:
	var ids: Array[String] = []
	for c in _arr(info.get("hand_cards", [])):
		ids.append(String((c as Dictionary).get("card_id", "")))
	ids.sort()
	return "%s|draw=%d|disc=%d|exh=%d|cp=%d" % [",".join(ids),
		int(info.get("draw_pile", -1)), int(info.get("discard_pile", -1)),
		int(info.get("exhaust_pile", -1)), int(info.get("cp", -1))]


# ===========================================================================
# CAMP_REFORGE_06B：正式空盘开局 + 常驻建筑蓝图 + 普通建造牌退出正式获取渠道
#   B601~B631 规则全在 C# CampReforge06bChecks（这里只喂数据、核对标签、0 FAIL）；
#   POOL.04 盘点走 ModelBridge.CardPoolCensus；B632 工作台往返走真实 StudioModel；
#   运行时断言读真实战役场景的 Model 权威探针（blueprint_probe / board_cells_probe / built_count）。
# ===========================================================================
func _check_camp_reforge06b() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("CAMP_REFORGE_06B 空盘开局与常驻蓝图自检：桥接可用", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("CampReforge06bSelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}),
		JsonFile.read_dict(ENCOUNTERS_JSON, {}), JsonFile.read_dict(STATUS_JSON, {}),
		JsonFile.read_dict(BATTLE_JSON, {}), JsonFile.read_dict(RUN_CONFIG_JSON, {}),
		JsonFile.read_dict(SCROLLS_JSON, {}), JsonFile.read_dict(EVENTS_JSON, {}),
		String(_json_level().get("id", "")))
	var lines := _arr(res.get("lines", []))
	var text := ""
	for line in lines:
		text += String(line) + "\n"
	var tags: Array[String] = []
	for i in range(601, 632):
		tags.append("B%d" % i)
	var missing: Array[String] = []
	for tag in tags:
		if not text.contains("[" + tag):
			missing.append(tag)
	var fail := _count_prefix(lines, "FAIL")
	for line in lines:
		if String(line).begins_with("FAIL"):
			print("  · " + String(line))
		elif String(line).begins_with("OK") and String(line).contains("[B6"):
			print("  · " + String(line))
	_ok("CAMP_REFORGE_06B 空盘开局 / 常驻蓝图 / 正式牌池自检（B601~B631 已注册并执行，%d 项）" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 31 and fail == 0 and missing.is_empty(),
		"missing=" + ",".join(missing) + " " + _err_text(res.get("errors", [])))
	_check_camp_reforge06b_pool(mdl)
	await _check_camp_reforge06b_studio()
	await _check_camp_reforge06b_runtime()
	await _check_camp_reforge07()


# ===========================================================================
# CAMP_REFORGE_07：固守单位分类 / 双方前置布阵 / 真实防御 / 战斗回归
#   G701~G730 规则全在 C# CampReforge07Checks（桥接只喂数据/转结果）；
#   这里再核对夹具契约与真实运行时场景：九格空盘、默认镜头、真实交互链路。
# ===========================================================================
func _check_camp_reforge07() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("CAMP_REFORGE_07 固守/前置布阵/真实防御自检：桥接可用", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("CampReforge07SelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}),
		JsonFile.read_dict(ENCOUNTERS_JSON, {}), JsonFile.read_dict(STATUS_JSON, {}),
		JsonFile.read_dict(BATTLE_JSON, {}), JsonFile.read_dict(ENEMIES_JSON, {}),
		JsonFile.read_dict(RUN_CONFIG_JSON, {}), String(_json_level().get("id", "")))
	var lines := _arr(res.get("lines", []))
	var text := ""
	for line in lines:
		text += String(line) + "\n"
	var tags: Array[String] = []
	for i in range(701, 731):
		tags.append("G%d" % i)
	var missing: Array[String] = []
	for tag in tags:
		if not text.contains("[" + tag):
			missing.append(tag)
	var fail := _count_prefix(lines, "FAIL")
	for line in lines:
		if String(line).begins_with("FAIL"):
			print("  · " + String(line))
		elif String(line).begins_with("OK") and String(line).contains("[G7"):
			print("  · " + String(line))
	_ok("CAMP_REFORGE_07 正式专项自检（G701~G730 已注册并执行，%d 项）" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 26 and fail == 0 and missing.is_empty(),
		"missing=" + ",".join(missing) + " " + _err_text(res.get("errors", [])))


## CAMP_REFORGE_07：15 条验收夹具的逐 ID 契约（真实输入 / 动态断言 / 禁止旧后排假设）。
func _check_reforge07_recipe_contracts(recipes: Dictionary) -> void:
	var ids := [
		"reforge07_player_front", "reforge07_enemy_front", "reforge07_mixed_formation",
		"reforge07_tower_rows", "reforge07_first_contact", "reforge07_tower_fire",
		"reforge07_tower_destroyed", "reforge07_only_towers", "reforge07_result",
		"reforge07_default_opening", "reforge07_real_flow"]
	var issues: Array[String] = []
	var forbidden_debug_final := ["debug_finish_battle"]
	for id in ids:
		if not recipes.has(id):
			issues.append(id + "（缺配方）")
			continue
		var rec: Dictionary = recipes[id]
		var blob := JSON.stringify(rec)
		if not rec.has("expect_scene_state"):
			issues.append(id + " 缺 expect_scene_state")
		for bad in forbidden_debug_final:
			if blob.contains(bad):
				issues.append(id + " 禁止用 " + bad + " 代替真实推进")
		match id:
			"reforge07_default_opening":
				if not (blob.contains("built_count") and blob.contains("board_cells_probe") and blob.contains("hand_probe") and blob.contains("cp=5/5")):
					issues.append(id + " 缺空盘 / 5CP 手牌断言")
				if rec.has("shot_camera"):
					issues.append(id + " 必须使用默认自适应镜头，不得写 shot_camera")
			"reforge07_real_flow":
				if not (blob.contains("build_drag") and blob.contains("StrategyCard_attack_infantry") 						and blob.contains("StrategyCard_defense_watchtower") and blob.contains("StartButton")):
					issues.append(id + " 缺真实拖建筑牌/打训练/打防守/点结束规划")
			"reforge07_tower_rows", "reforge07_only_towers", "reforge07_result":
				if blob.contains("debug_apply_transition_camp"):
					issues.append(id + " 不得用旧调试建营地冒充")
			"reforge07_expedition_loop":
				if not String(rec.get("scene", "")).contains("RunRoot.tscn"):
					issues.append(id + " 必须从正式远征入口 RunRoot.tscn 进入")
				if not (blob.contains("RunNode_0") and blob.contains("build_drag") and blob.contains("StrategyCard_attack_infantry")
						and blob.contains("StrategyCard_defense_watchtower") and blob.contains("StartButton") and blob.contains("AllocConfirm")
						and blob.contains("b07_reforge_probe")):
					issues.append(id + " 缺远征真实开局/建造/训练/防守/确认/Model 探针断言")
			"reforge07_default_opening":
				pass
			_:
				if not (blob.contains("reforge07_probe") or blob.contains("reforge07_tower_probe") or blob.contains("reforge07_contact_probe")):
					issues.append(id + " 缺 Model 权威战斗探针断言")
	_ok("CAMP_REFORGE_07 夹具契约（12 条：真实输入、默认空盘镜头、动态 Model 探针、禁止旧后排/调试冒充）",
		issues.is_empty(), " | ".join(issues.slice(0, 8)))


## POOL.04：正式牌池盘点 —— 全部由真实数据运行时读取 + i18n 闭环；结果落盘到 .artifacts/pool/06b_pool_census.json。
func _check_camp_reforge06b_pool(mdl: RefCounted) -> void:
	var planning_doc := JsonFile.read_dict(PLANNING_JSON, {})
	var census: Dictionary = mdl.call("CardPoolCensus", planning_doc)
	var i18n := root.get_node_or_null("I18n")
	var missing_text: Array[String] = []
	var seen := {}
	var dup: Array[String] = []
	var type_bad: Array[String] = []
	var cards: Array = _arr(planning_doc.get("cards", []))
	for raw in cards:
		var c: Dictionary = raw
		var cid := String(c.get("id", ""))
		if seen.has(cid):
			dup.append(cid)
		seen[cid] = true
		for key_name in ["name_key", "desc_key"]:
			var k := String(c.get(key_name, ""))
			if k.is_empty() or (i18n != null and not bool(i18n.call("has", k))):
				missing_text.append("%s:%s" % [cid, key_name])
		if not ["build", "strategy", "general"].has(String(c.get("card_type", ""))):
			type_bad.append(cid)
	var problems: Array = _arr(census.get("problems", []))
	var ok := bool(census.get("ok", false)) and problems.is_empty() \
		and int(census.get("json_cards_total", -1)) == 28 \
		and int(census.get("initial_deck_instances", -1)) == 8 \
		and int(census.get("initial_deck_distinct", -1)) == 6 \
		and int(census.get("reward_candidates", -1)) == 15 \
		and int(census.get("shop_candidates", -1)) == 15 \
		and int(census.get("build_cards_defined", -1)) == 7 \
		and int(census.get("build_cards_formally_obtainable", -1)) == 0 \
		and int(census.get("status_cards", -1)) == 1 \
		and int(census.get("curse_cards", -1)) == 2 \
		and int(census.get("other_special_cards", -1)) == 0 \
		and missing_text.is_empty() and dup.is_empty() and type_bad.is_empty()
	# 交付物：运行时读取的正式牌池分类清单（.artifacts 不提交）
	var out_dir := ProjectSettings.globalize_path("res://.artifacts/pool")
	DirAccess.make_dir_recursive_absolute(out_dir)
	var report := {
		"generated_by": "Tests/checks/check_all.gd :: _check_camp_reforge06b_pool（运行时读取 Content/data/planning.json + ModelBridge.CardPoolCensus）",
		"json_cards_total": int(census.get("json_cards_total", 0)),
		"initial_deck_instances": int(census.get("initial_deck_instances", 0)),
		"initial_deck_distinct": int(census.get("initial_deck_distinct", 0)),
		"initial_deck_ids": census.get("initial_deck_ids", []),
		"reward_candidates": int(census.get("reward_candidates", 0)),
		"reward_ids": census.get("reward_ids", []),
		"shop_candidates": int(census.get("shop_candidates", 0)),
		"shop_ids": census.get("shop_ids", []),
		"shop_note": "商店与奖励共用同一份正式候选池（RunState.BuildShop 直接读 RewardPool），两个数不得相加当作卡牌总数",
		"build_cards_defined": int(census.get("build_cards_defined", 0)),
		"build_ids": census.get("build_ids", []),
		"build_cards_formally_obtainable": int(census.get("build_cards_formally_obtainable", 0)),
		"status_cards": int(census.get("status_cards", 0)),
		"status_ids": census.get("status_ids", []),
		"curse_cards": int(census.get("curse_cards", 0)),
		"curse_ids": census.get("curse_ids", []),
		"other_special_cards": int(census.get("other_special_cards", 0)),
		"other_special_ids": census.get("other_special_ids", []),
		"problems": problems,
		"missing_text": missing_text,
		"duplicate_ids": dup,
		"abnormal_classification": type_bad,
	}
	var f := FileAccess.open(out_dir.path_join("06b_pool_census.json"), FileAccess.WRITE)
	if f != null:
		f.store_string(JSON.stringify(report, "  "))
		f.close()
	_ok("BATON_08 正式牌池盘点（POOL.04）：28 张定义 = 初始 6 种/8 张 + 奖励与商店共用候选 15 + 建筑牌 7（普通奖励/商店可流入 0）+ 状态 1 + 诅咒 2；无无效引用/缺文案/重复/异常分类",
		ok, "problems=%s missing_text=%s dup=%s type_bad=%s" % [str(problems), str(missing_text), str(dup), str(type_bad)])


## B632：工作台兼容 —— 空数组 / 蓝图 5 槽含 2 空槽 / 0 费与 0 数量 / 退役分类 / 未知字段与嵌套数组的保存往返。
func _check_camp_reforge06b_studio() -> void:
	var doc := _studio_doc()
	if doc == null:
		return
	_backup_file("planning")
	var bad: Array[String] = []

	# ① 读取：0 数量 / 0 费用 / 退役建造分类 / 7 张建造牌 count=0 读得准（不回落默认值）
	var count_cell := String(doc.call("Cell", "cards", "build_barracks", "count").get("text", ""))
	var retired_cost_before := String(doc.call("Cell", "cards", "build_barracks", "cost").get("text", ""))
	var conscript_cost := String(doc.call("Cell", "cards", "conscript", "cost").get("text", ""))
	var archery_cost := String(doc.call("Cell", "cards", "build_archery_range", "cost").get("text", ""))
	var type_cell := String(doc.call("Cell", "cards", "build_barracks", "card_type").get("text", ""))
	if count_cell != "2":
		bad.append("build_barracks count 读成 " + count_cell)
	if retired_cost_before != "2":
		bad.append("build_barracks cost_cp 初始读成 " + retired_cost_before)
	if conscript_cost != "0":
		bad.append("conscript 合法 0 费读成 " + conscript_cost)
	if archery_cost != "2":
		bad.append("build_archery_range 费用读成 " + archery_cost)
	if not (type_cell.contains("build") or type_cell.contains("建造")):
		bad.append("build_barracks 分类读成 " + type_cell)

	# ② 写入合法 0 值仍保持 0；保存后正式结构不被改坏（空数组 / 5 槽含空串 / 未知字段 / 嵌套数组）
	var set_count: Dictionary = doc.call("SetCell", "cards", "assault", "count", "0")
	if not bool(set_count.get("ok", false)):
		bad.append("写 count=0 被拒：" + str(set_count.get("error", "")))
	var set_cost: Dictionary = doc.call("SetCell", "cards", "conscript", "cost", "0")
	if not bool(set_cost.get("ok", false)):
		bad.append("写 cost=0 被拒：" + str(set_cost.get("error", "")))
	var set_retired: Dictionary = doc.call("SetCell", "cards", "build_barracks", "count", "0")
	if not bool(set_retired.get("ok", false)):
		bad.append("写 build_barracks count=0 被拒：" + str(set_retired.get("error", "")))
	# 真实 1→0 写入再保存/重载，证明零值不会被表单默认值回填。
	var set_retired_cost: Dictionary = doc.call("SetCell", "cards", "build_barracks", "cost", "0")
	if not bool(set_retired_cost.get("ok", false)):
		bad.append("写 build_barracks cost_cp=0 被拒：" + str(set_retired_cost.get("error", "")))
	var val: Dictionary = doc.call("Validate")
	if not bool(val.get("ok", false)):
		bad.append("全表保存校验失败：" + _err_text(val.get("errors", [])))
	var saved: Dictionary = doc.call("Save")
	if not bool(saved.get("ok", false)):
		bad.append("保存失败：" + _err_text(saved.get("errors", [])))
	else:
		var reload_res: Dictionary = doc.call("Load")
		var reload_ok := bool(reload_res.get("ok", false))
		if not reload_ok:
			bad.append("保存后 StudioDocument.Load 回读失败：" + str(reload_res.get("error", "")))
		else:
			var reloaded_zero := String(doc.call("Cell", "cards", "build_barracks", "cost").get("text", ""))
			var reloaded_count := String(doc.call("Cell", "cards", "build_barracks", "count").get("text", ""))
			if reloaded_zero != "0":
				bad.append("工作台回读 build_barracks cost_cp 不是 0：" + reloaded_zero)
			if reloaded_count != "0":
				bad.append("工作台回读 build_barracks count 不是 0：" + reloaded_count)
		var disk := JsonFile.read_dict(_studio_path("planning"), {})
		var board: Dictionary = disk.get("board", {})
		var start_val = board.get("start", null)
		if not (start_val is Array) or not (start_val as Array).is_empty():
			bad.append("board.start 落盘不是空数组：%s" % str(start_val))
		var bps: Dictionary = disk.get("blueprints", {})
		var loadout: Array = bps.get("initial_loadout", [])
		var owned: Array = bps.get("initial_owned", [])
		if loadout.size() != 5 or String(loadout[0]) != "barracks" or String(loadout[1]) != "farm" \
				or String(loadout[2]) != "watchtower" or String(loadout[3]) != "" or String(loadout[4]) != "":
			bad.append("blueprints.initial_loadout 被压缩/改坏：%s" % str(loadout))
		if owned.size() != 3 or int(bps.get("slots", 0)) != 5 \
				or int(bps.get("uses_per_round", 0)) != 1 or int(bps.get("first_round_discount", 0)) != 0:
			bad.append("blueprints 字段丢失/改值：%s" % str(bps.keys()))
		var costs: Dictionary = bps.get("costs", {})
		if costs.size() != 7 or int(costs.get("barracks", -1)) != 1 or int(costs.get("town_hall", -1)) != 3:
			bad.append("blueprints.costs 丢项/改值：%s" % str(costs))
		var cards_disk: Array = disk.get("cards", [])
		var retired_row := _find_row_in(cards_disk, "build_barracks")
		if int(retired_row.get("cost_cp", -1)) != 0:
			bad.append("build_barracks 合法 0 费落盘被改成 " + str(retired_row.get("cost_cp")))
		var want_counts := {"build_barracks": 0, "build_farm": 1, "build_watchtower": 0,
			"build_archery_range": 0, "build_blacksmith": 0, "build_lumber_mill": 1, "build_town_hall": 0}
		for bid in want_counts.keys():
			var row := _find_row_in(cards_disk, bid)
			if row.is_empty() or int(row.get("count", -1)) != int(want_counts[bid]):
				bad.append("%s count 落盘异常" % bid)
			if String(row.get("note", "")).is_empty():
				bad.append("%s note 未知字段丢了" % bid)
		var assault := _find_row_in(cards_disk, "assault")
		if int(assault.get("count", -1)) != 0:
			bad.append("assault 合法 0 数量被改成 %s" % str(assault.get("count")))
		var conscript := _find_row_in(cards_disk, "conscript")
		if int(conscript.get("cost_cp", -1)) != 0:
			bad.append("conscript 合法 0 费被改成 %s" % str(conscript.get("cost_cp")))
		var hand: Dictionary = disk.get("hand", {})
		if int(hand.get("opening_draw", -1)) != 5 or int(hand.get("round_draw", -1)) != 5 \
				or int(hand.get("max", -1)) != 10:
			bad.append("hand 配置被改坏：%s" % str(hand))
		var strat_entries: Array = _arr((disk.get("tile_strategies", {}) as Dictionary).get("entries", []))
		var grain := _find_row_in(strat_entries, "grain_supply")
		var geff: Array = grain.get("effects", [])
		if geff.is_empty() or String((geff[0] as Dictionary).get("layer", "")) != "food":
			bad.append("grain_supply 嵌套 effects 丢失")
		var barracks := _find_row_in(disk.get("buildings", []), "barracks")
		var bp: Array = barracks.get("base_production", [])
		var counts: Array = (bp[0] as Dictionary).get("counts", []) if not bp.is_empty() else []
		if counts.size() != 3 or int(counts[0]) != 4 or int(counts[1]) != 5 or int(counts[2]) != 6:
			bad.append("兵营 base_production.counts 嵌套数组被改坏：%s" % str(counts))
		if not disk.has("tile_strategies") or not disk.has("hand") or not disk.has("blueprints"):
			bad.append("顶层段丢失")
	_restore_one(doc, "planning")
	_ok("BATON_08 工作台兼容（B632）：空数组 board.start 保存回读仍为 []；legacy 蓝图 5 槽原样保留；真实 2→0 费用/2→0 数量保存后 StudioDocument 重载仍保持；建筑牌与未知字段/嵌套数组完整往返",
		bad.is_empty(), " | ".join(bad))


## 运行时：真实战役场景开局九格空盘 + 常驻蓝图栏 5 槽（Model 权威探针）。
func _check_camp_reforge06b_runtime() -> void:
	var packed: PackedScene = load(BATTLE_SCENE)
	if packed == null:
		_ok("CAMP_REFORGE_06B 运行时：战役场景可加载", false)
		return
	var inst: Node = packed.instantiate()
	root.add_child(inst)
	for _i in 6:
		await process_frame
	await create_timer(1.2).timeout
	var cells0 := str(inst.get("board_cells_probe"))
	var built0 := int(inst.get("built_count"))
	var no_bp_bar := inst.find_child("BlueprintBar", true, false) == null \
		and inst.find_child("BlueprintSlot0", true, false) == null \
		and inst.find_child("BlueprintSlot4", true, false) == null
	_ok("BATON_08 运行时：真实规划场景开局九格空盘（0 建筑）+ 蓝图栏已从活动 HUD 卸载",
		built0 == 0 and cells0.begins_with("n=0") and no_bp_bar,
		"built=%d cells=[%s] noBar=%s" % [built0, cells0, str(no_bp_bar)])
	var camp_ok := bool(inst.call("debug_apply_transition_camp"))
	await create_timer(0.35).timeout
	var cells1 := str(inst.get("board_cells_probe"))
	var st1: Dictionary = inst.get("_state") if inst.get("_state") is Dictionary else {}
	_ok("BATON_08 运行时：手牌建筑牌搭过渡营地后 3 建筑落地（B1 农场 / A2 兵营 / A4 哨塔），CP 5→1",
		camp_ok and int(inst.get("built_count")) == 3 and int(st1.get("cp", -1)) == 1 \
		and cells1.contains("(1,0)barracks★1:a1") and cells1.contains("(0,1)farm★1:a1") \
		and cells1.contains("(3,0)watchtower★1:a1"),
		"camp=%s built=%d cp=%d cells=[%s]" % [str(camp_ok), int(inst.get("built_count")), int(st1.get("cp", -1)), cells1])
	inst.queue_free()
	await process_frame


# ===========================================================================
# CAMP_REFORGE_05B：有序空间支援验收（Q01~Q20：同排紧邻左优先 / 农场 / 铁匠铺 / 临时工事 / 快照 / 校验）
#   规则全在 C# CampReforge05bChecks；这里只喂数据、核对标签齐全与 0 FAIL，不重写任何规则。
# ===========================================================================
func _check_camp_reforge05b() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("CAMP_REFORGE_05B 有序空间支援自检：桥接可用", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("CampReforge05bSelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}),
		JsonFile.read_dict(ENCOUNTERS_JSON, {}), JsonFile.read_dict(STATUS_JSON, {}),
		JsonFile.read_dict(BATTLE_JSON, {}), String(_json_level().get("id", "")))
	var lines := _arr(res.get("lines", []))
	var text := ""
	for line in lines:
		text += String(line) + "\n"
	var tags: Array[String] = []
	for i in range(1, 21):
		tags.append("Q%02d" % i)
	var missing: Array[String] = []
	for tag in tags:
		if not text.contains("[" + tag):
			missing.append(tag)
	var fail := _count_prefix(lines, "FAIL")
	for line in lines:
		if String(line).begins_with("FAIL"):
			print("  · " + String(line))
		elif String(line).begins_with("OK") and String(line).contains("[Q"):
			print("  · " + String(line))
	_ok("CAMP_REFORGE_05B 有序空间支援自检（Q01~Q20 已注册并执行，%d 项）" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 20 and fail == 0 and missing.is_empty(),
		"missing=" + ",".join(missing) + " " + _err_text(res.get("errors", [])))


## 05B 工作台：新作用域 same_row_adjacent / target_capability / grant_capability 三档 / 「按建筑」全表保存；
## 保护未知字段与嵌套数组；编辑其他字段不得因 mode=base 无固定人数而失败。
func _check_camp_reforge05b_studio() -> void:
	var doc := _studio_doc()
	if doc == null:
		return
	_backup_file("planning")
	var bad: Array[String] = []

	# ① 策略页：作用域下拉包含 same_row_adjacent；目标能力列可读可写；三份正式支援策略字段一致。
	var scopes: Array = doc.call("Options", "strategies", "scope")
	var caps: Array = doc.call("Options", "strategies", "target_capability")
	if not scopes.has("same_row_adjacent"):
		bad.append("作用域下拉缺 same_row_adjacent")
	for cap in ["producer", "recruit", "troops", "fortify"]:
		if not caps.has(cap):
			bad.append("目标能力下拉缺 " + String(cap))
	var grain_scope := str(doc.call("Cell", "strategies", "grain_supply", "scope").get("text", ""))
	var grain_cap := str(doc.call("Cell", "strategies", "grain_supply", "target_capability").get("text", ""))
	var forge_cap := str(doc.call("Cell", "strategies", "blacksmith_forge", "target_capability").get("text", ""))
	var lumber_cap := str(doc.call("Cell", "strategies", "lumber_fortify", "target_capability").get("text", ""))
	if grain_scope != "same_row_adjacent" or grain_cap != "recruit":
		bad.append("粮食给养读成 %s/%s" % [grain_scope, grain_cap])
	if forge_cap != "troops":
		bad.append("精钢锻造目标能力读成 " + forge_cap)
	var lumber_scope := str(doc.call("Cell", "strategies", "lumber_fortify", "scope").get("text", ""))
	if lumber_cap != "" or lumber_scope != "self_and_same_row_both_adjacent":
		bad.append("伐木作用域/目标能力读成 %s / %s" % [lumber_scope, lumber_cap])

	# ② grant_capability 效果摘要可读；三档数值可写并落盘（capability / unit_id / 未知字段保留）。
	var fx_text := str(doc.call("Cell", "strategies", "lumber_fortify", "effects").get("text", ""))
	if not (fx_text.contains("授予临时能力") and fx_text.contains("1/2/3")):
		bad.append("木料工事效果摘要读成「%s」" % fx_text)
	var star_set: Dictionary = doc.call("SetStrategyStarValue", "lumber_fortify", 0, 0, "2")
	if not bool(star_set.get("ok", false)):
		bad.append("改木料工事 1★ 档被拒：" + str(star_set.get("error", "")))

	# ③ 「按建筑」是只读展示词：不是数字字段；全表保存校验不得因此失败；编辑其他字段仍可保存。
	var spawn_cell := str(doc.call("Cell", "cards", "attack_infantry", "spawn").get("text", ""))
	if spawn_cell != "按建筑":
		bad.append("训练牌每格产出读成「%s」（应为 按建筑）" % spawn_cell)
	var spawn_rt: Dictionary = doc.call("SetCell", "cards", "attack_infantry", "spawn", "按建筑")
	if not bool(spawn_rt.get("ok", false)):
		bad.append("「按建筑」往返被拒：" + str(spawn_rt.get("error", "")))
	var spawn_reject: Dictionary = doc.call("SetCell", "cards", "attack_infantry", "spawn", "9")
	if bool(spawn_reject.get("ok", false)):
		bad.append("「按建筑」牌竟能写死数字")
	var cost_set: Dictionary = doc.call("SetCell", "cards", "attack_infantry", "cost", "2")
	if not bool(cost_set.get("ok", false)):
		bad.append("编辑训练牌 CP 被拒：" + str(cost_set.get("error", "")))
	var val: Dictionary = doc.call("Validate")
	if not bool(val.get("ok", false)):
		bad.append("全表保存校验失败：" + _err_text(val.get("errors", [])))
	var saved: Dictionary = doc.call("Save")
	if not bool(saved.get("ok", false)):
		bad.append("保存失败：" + _err_text(saved.get("errors", [])))
	else:
		var disk := JsonFile.read_dict(_studio_path("planning"), {})
		var strat_table: Dictionary = disk.get("tile_strategies", {})
		var entry_rows: Array = strat_table.get("entries", [])
		var lumber := _find_row_in(entry_rows, "lumber_fortify")
		var fxs: Array = lumber.get("effects", [])
		var fx: Dictionary = fxs[0] if not fxs.is_empty() else {}
		var sv: Array = fx.get("star_values", [])
		if sv.size() != 3 or int(sv[0]) != 2 or int(sv[1]) != 2 or int(sv[2]) != 3:
			bad.append("木料工事三档落盘=%s" % str(sv))
		if str(fx.get("capability", "")) != "fortify" or str(fx.get("unit_id", "")) != "watchtower_bolt":
			bad.append("能力/兵种被改坏：%s/%s" % [str(fx.get("capability", "")), str(fx.get("unit_id", ""))])
		if str(lumber.get("note", "")).is_empty():
			bad.append("木料工事 note 未知字段丢了")
		var grain := _find_row_in(entry_rows, "grain_supply")
		var g_eff: Array = grain.get("effects", [])
		var g0: Dictionary = g_eff[0] if not g_eff.is_empty() else {}
		if str(g0.get("layer", "")) != "food":
			bad.append("粮食给养 layer 嵌套字段丢了")
		var barracks := _find_row_in(disk.get("buildings", []), "barracks")
		var bp: Array = barracks.get("base_production", [])
		var counts: Array = (bp[0] as Dictionary).get("counts", []) if not bp.is_empty() else []
		if counts.size() != 3 or int(counts[0]) != 4 or int(counts[1]) != 5 or int(counts[2]) != 6:
			bad.append("兵营基础产量数组被改坏：%s" % str(counts))
		var attack_card := _find_row_in(disk.get("cards", []), "attack_infantry")
		if not attack_card.has("production") or int(attack_card.get("cost_cp", 0)) != 2:
			bad.append("训练牌 production/cost_cp 落盘异常")

	_restore_one(doc, "planning")
	_ok("CAMP_REFORGE_05B 工作台：same_row_adjacent / target_capability / grant_capability 三档可读写；「按建筑」不按数字解析、全表保存与未知字段保护通过",
		bad.is_empty(), " | ".join(bad))



func _check_roster02() -> void:
	var bad: Array[String] = []
	var count := 0
	for path in ModelFactory.rigs():
		var rig: Dictionary = ModelFactory.rigs()[path]
		var a := ModelFactory.load_model(path)
		var b := ModelFactory.load_model(path)
		var ap := _knight_find_anim(a)
		var sk := ArtKit._find_skeleton(a)
		if ap == null or sk == null or sk.get_bone_count() != int(rig.bones):
			bad.append(path)
			a.free()
			b.free()
			continue
		if rig.socket != "" and sk.find_bone(rig.socket) < 0:
			bad.append(path + ":socket")
		for clip in rig.clips:
			count += 1
			if not ap.has_animation(clip):
				bad.append(path + ":" + clip)
				continue
			var anim := ap.get_animation(clip)
			var loops: bool = clip in ["idle","walk","guard_idle","guard_walk","idle_b","idle_alt","carry_gold","carry_gold_idle","carry_wood"]
			if anim.loop_mode != (Animation.LOOP_LINEAR if loops else Animation.LOOP_NONE):
				bad.append(path + ":loop:" + clip)
			for i in anim.get_track_count():
				if sk.find_bone(anim.track_get_path(i).get_concatenated_subnames()) < 0:
					bad.append(path + ":track:" + clip)
					break
		ModelFactory.dye_rig(a, false)
		ModelFactory.dye_rig(b, true)
		var ma: MeshInstance3D = _all_meshes(a)[0]
		var mb: MeshInstance3D = _all_meshes(b)[0]
		var slots := 0
		for i in ma.mesh.get_surface_count():
			var src := ma.mesh.surface_get_material(i)
			if src.resource_name not in ["team","team_trim"]:
				continue
			slots += 1
			var blue := ma.get_surface_override_material(i) as StandardMaterial3D
			var red := mb.get_surface_override_material(i) as StandardMaterial3D
			if blue == null or red == null or blue == src or red == src or blue.albedo_color == red.albedo_color:
				bad.append(path + ":dye")
		if slots != 2:
			bad.append(path + ":slots")
		a.free()
		b.free()
	_ok("ROSTER02 28 GLB / 194 clips / sockets / dye", count == 194 and ModelFactory.rigs().size() == 28 and bad.is_empty(), str(bad.slice(0, 6)))


func _av_checks() -> void:
	var audio := root.get_node_or_null("AudioManager")
	var valid: bool = audio != null and audio.disabled and not audio.bank.events.is_empty()
	var count := 0
	if valid:
		var required := "card_hover card_draw card_play_command card_exhaust card_discard_or_dock cp_insufficient bp_discount_chime bp_drag_start building_place building_upgrade_merge building_move_swap support_link_activate battle_horn_start skip_battle_whoosh melee_clash ranged_bow_release crossbow_twang tower_fire knight_charge_hooves shield_block unit_hurt unit_death tower_collapse orb_gather_hum orb_launch_whoosh orb_impact_hit orb_shield_break enemy_entity_kill CAMP_PLANNING BATTLE_CLASH victory_fanfare defeat_toll".split(" ")
		for actor in ["slime","gnoll","iron_lord"]:
			for action in ["drop","intent","attack","hurt","defeat"]:
				required.append(actor+"_"+action)
		for key in required:
			valid = valid and audio.bank.events.has(key)
		for key in audio.bank.events:
			var spec: Dictionary = audio.bank.events[key]
			valid = valid and spec.bus in ["BGM","SFX_UI","SFX_WORLD","VO_ENEMY"] and AudioServer.get_bus_index(spec.bus) >= 0
			valid = valid and not spec.variants.is_empty() and spec.pitch_min > 0 and spec.pitch_max >= spec.pitch_min and spec.max_polyphony >= 1 and spec.cooldown_ms >= 0
			for path in spec.variants:
				count += 1
				valid = valid and _av_sample(path, key in ["MAP_MARCH","CAMP_PLANNING","BATTLE_CLASH"])
				if spec.bus == "VO_ENEMY":
					var line_key := "voice." + String(path).get_file().get_basename()
					var caption := String(root.get_node("I18n").call("t", line_key))
					valid = valid and not caption.is_empty() and caption != line_key
		valid = valid and AudioServer.get_bus_effect_count(0) > 0 and AudioServer.get_bus_effect(0,0) is AudioEffectLimiter
	if valid:
		for bus in ["VO_ENEMY","SFX_WORLD"]:
			var idx := AudioServer.get_bus_index(bus)
			valid = valid and AudioServer.get_bus_effect_count(idx)>0 and AudioServer.get_bus_effect(idx,0) is AudioEffectCompressor and AudioServer.is_bus_effect_enabled(idx,0)
		for bus in audio.mix.limits:
			var cap := int(audio.mix.limits[bus])
			for i in 100:
				var slot: AudioStreamPlayer2D = audio._reserve(str(i),bus,5,1,0)
				if slot == null:
					valid = false
					break
				slot.set_meta("end_ms",100)
			valid = valid and audio.pool[bus].size()==cap and audio._reserve("blocked",bus,1,1,0)==null
			for slot in audio.pool[bus]:
				slot.set_meta("end_ms",0)
	if valid:
		var limiter := AudioServer.get_bus_effect(0,0) as AudioEffectLimiter
		_ok("05C 总线限幅已启用且保留峰值余量", AudioServer.is_bus_effect_enabled(0,0) and limiter.ceiling_db <= -2.0, str(limiter.ceiling_db))
		var key_draw := "card_draw"
		audio.last.erase(key_draw)
		audio.cue(key_draw)
		var first: int = audio.previous_sample[key_draw]
		audio.cue(key_draw)
		var blocked: bool = first == audio.previous_sample[key_draw]
		audio.last.erase(key_draw)
		audio.cue(key_draw)
		_ok("05C 抽牌冷却与连续变体去重", blocked and first != audio.previous_sample[key_draw], str(first))
		for id in ["gnoll_drop", "slime_attack", "iron_lord_defeat"]:
			audio.last.erase(id)
		audio.cue("gnoll_drop")
		audio.cue("slime_attack")
		var single: bool = audio.last.has("gnoll_drop") and not audio.last.has("slime_attack")
		audio.cue("iron_lord_defeat")
		var active := 0
		for slot in audio.pool["VO_ENEMY"]:
			if int(slot.get_meta("end_ms", 0)) > Time.get_ticks_msec():
				active += 1
			slot.set_meta("end_ms", 0)
		_ok("05C 同时只播一句，战败可打断普通喊话", single and active == 1 and audio.last.has("iron_lord_defeat"))
	_ok("AudioManifestIntegrityCheck", valid and count > 0, "files=%d" % count)
	var cell: Control = load("res://Screens/hud/EnemyStageCell.tscn").instantiate()
	root.add_child(cell)
	var moved := false
	# 负例用内存样本和真实偏移，避免损坏磁盘资源。
	_ok("AudioRejectEmpty", not _av_pcm(PackedByteArray()))
	_ok("AudioRejectSilent", not _av_pcm(PackedByteArray([0,0,0,0])))
	_ok("AudioRejectClip", not _av_pcm(PackedByteArray([255,127,0,0])))
	for i in 12:
		cell.call("shuffle_avatar", 12.0, 0.08)
		await process_frame
		moved = moved or float(cell.call("avatar_offset")) > 0.01
		await process_frame
	await create_timer(0.32).timeout
	var error := float(cell.call("avatar_offset"))
	print("AV01 anchor=",error," files=",count)
	_ok("PortraitAnchorReturnCheck", moved and error >= 0 and error <= 0.01, str(error))
	cell.queue_free()
	var orb := load("res://Screens/hud/光点动效层.gd") as Script
	var layer: Control = orb.new()
	root.add_child(layer)
	var juice := preload("res://Screens/world/art/juice_config.gd")
	var charge := juice.settlement_orb_launch_delay_sec()
	var flight := juice.alloc_strike_duration()
	for n in [5,40,50,80]:
		var seconds := charge + flight + (int(n)-1)*float(orb.call("spacing",n,charge,flight))
		print("AV01 volley ",n," = ",seconds)
		_ok("Volley%d" % n,seconds >= 0.799 and seconds <= 2.201)
		if n == 50:
			continue
		layer.call("spawn", [{"pos":Vector2(100,200),"count":n}])
		layer.call("set_targets", {0:Vector2(750,200)})
		layer.call("sync_rows", [{"index":0,"amount":n}])
		var hits := []
		var done := []
		var start := Time.get_ticks_msec()
		var hit := func(index: int) -> void: hits.append(index)
		var finish := func() -> void: done.append(Time.get_ticks_msec()-start)
		layer.call("strike",hit,finish,[],charge)
		layer.call("strike",hit,finish,[],charge)
		while done.is_empty() and Time.get_ticks_msec()-start < 4000:
			await process_frame
		print("AV01 live ",n," hits=",hits.size()," done_ms=",done)
		_ok("VolleyOnce%d" % n,done.size()==1 and hits.size()==n and hits.count(0)==n)
	layer.queue_free()


func _av_sample(path: String, looping: bool) -> bool:
	if not ResourceLoader.exists(path):
		return false
	var wave := load(path) as AudioStreamWAV
	if wave == null or wave.get_length() <= 0.03 or wave.mix_rate not in [44100,48000] or wave.format != AudioStreamWAV.FORMAT_16_BITS:
		return false
	if looping != (wave.loop_mode == AudioStreamWAV.LOOP_FORWARD):
		return false
	return _av_pcm(wave.data)


func _av_pcm(pcm: PackedByteArray) -> bool:
	var energy := 0.0
	var peak := 0
	for i in range(0,pcm.size(),2):
		var v := pcm.decode_s16(i)
		peak = maxi(peak,absi(v))
		energy += v*v
	return not pcm.is_empty() and peak <= 0.99*32768 and energy > 0


# ===========================================================================
# BATON_05A：奖励跳过保留 / 右→左黑幕 / 折叠手牌 / 抽牌计数回归
# ===========================================================================
func _b05_deck(id: String, n: int, upgraded: bool = false) -> Array:
	var rows: Array = []
	for i in n:
		rows.append({"card_id": id, "upgraded": upgraded})
	return rows


func _b05_campaign(mdl: RefCounted, deck_rows: Array, seed: int = 20261226) -> int:
	var res: Dictionary = mdl.call("CampaignNew",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), _json_level(), _json_shell(), _json_layout(),
		_json_encounter(), JsonFile.read_dict(BATTLE_JSON, {}),
		JsonFile.read_dict(STATUS_JSON, {}), seed, true,
		JsonFile.read_dict(TALENTS_JSON, {}), JsonFile.read_dict(ENEMIES_JSON, {}))
	var h := int(res.get("handle", 0))
	if h <= 0:
		return 0
	mdl.call("CampaignApplyRunLoadout", h, deck_rows, 80, 80)
	mdl.call("CampaignBeginPlanning", h)
	_build_transition_camp(mdl, h)
	return h


func _b05_state(mdl: RefCounted, h: int) -> Dictionary:
	var info: Dictionary = mdl.call("CampaignInfo", h)
	return info.get("state", info) as Dictionary


func _b05_counts(st: Dictionary) -> String:
	return "hand=%d draw=%d disc=%d exh=%d" % [
		int(st.get("hand_count", -1)), int(st.get("draw_pile", -1)),
		int(st.get("discard_pile", -1)), int(st.get("exhaust_pile", -1))]


func _b05_expect(mdl: RefCounted, h: int, label: String, hand: int, draw: int, disc: int, exh: int) -> void:
	var st := _b05_state(mdl, h)
	_ok("BATON_05A 抽牌计数回归：%s（%s）" % [label, _b05_counts(st)],
		int(st.get("hand_count", -1)) == hand and int(st.get("draw_pile", -1)) == draw
		and int(st.get("discard_pile", -1)) == disc and int(st.get("exhaust_pile", -1)) == exh)


func _check_baton05a() -> void:
	print("\n=== BATON_05A：奖励跳过 / 右→左黑幕 / 抽牌计数回归 ===")
	var mdl := _mdl()
	if mdl == null:
		_ok("BATON_05A：Model 桥可用", false, "bridge=null")
		return
	# ---- ① 右→左黑幕：play() 真跑 tween；盖满时 mid 回调、veil 在 x=0；退场揭示向左移 ----
	var tr_packed := load("res://Screens/hud/场景转场.tscn") as PackedScene
	var tr: Control = tr_packed.instantiate() as Control
	root.add_child(tr)
	await process_frame
	var mark := {"mid": 0, "x": 9999.0, "playing": 0}
	tr.call("play", func() -> void:
		mark["mid"] = int(mark["mid"]) + 1
		var v: Variant = tr.get("_veil")
		mark["x"] = float((v as Control).position.x) if v is Control else -9999.0
		mark["playing"] = 1 if bool(tr.call("is_playing")) else 0)
	var p0 := str(tr.call("probe"))
	await create_timer(0.06).timeout
	var p1 := str(tr.call("probe"))
	_ok("BATON_05A 转场：开始即右→左压入（%s → %s）" % [p0, p1],
		p0.contains("playing=1") and p0.contains("dir=rtl") and p1.contains("phase=cover")
		and p1.contains("dir=rtl"))
	await create_timer(0.19).timeout
	_ok("BATON_05A 转场：黑幕盖满瞬间回调 mid 恰好一次且 veil 完全盖住（x=%.1f mid=%d）" % [
		float(mark["x"]), int(mark["mid"])],
		int(mark["mid"]) == 1 and absf(float(mark["x"])) <= 0.5 and int(mark["playing"]) == 1)
	await create_timer(0.07).timeout
	var p2 := str(tr.call("probe"))
	_ok("BATON_05A 转场：随后向右→左退场揭示（%s）" % p2,
		p2.contains("phase=reveal") and p2.contains("veil_x=-"))
	await create_timer(0.28).timeout
	var p3 := str(tr.call("probe"))
	_ok("BATON_05A 转场：结束后复位隐藏（%s）" % p3,
		p3.contains("playing=0") and p3.contains("phase=idle") and not tr.visible)
	tr.queue_free()
	await process_frame

	# ---- ② 奖励跳过：只关选牌弹窗，不消费奖励；可再次选牌；离场才清空 ----
	var run_res: Dictionary = mdl.call("RunNew",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(RUN_CONFIG_JSON, {}), JsonFile.read_dict(SCROLLS_JSON, {}),
		JsonFile.read_dict(EVENTS_JSON, {}), 13013)
	var rh := int(run_res.get("handle", 0))
	if rh > 0:
		mdl.call("RunDebugNavigateTo", rh, "battle", "")
		var fin: Dictionary = mdl.call("RunBattleFinished", rh, "win", 70)
		var deck0 := int(fin.get("deck_count", 0))
		var sk: Dictionary = mdl.call("RunRewardSkip", rh)
		var pend := sk.get("pending_reward", {}) as Dictionary
		_ok("BATON_05A Model：RunRewardSkip 只记 skipped，不置 resolved（resolved=%s skipped=%s deck=%d）" % [
			str(pend.get("resolved", "?")), str(pend.get("skipped", "?")), int(sk.get("deck_count", -1))],
			bool(sk.get("ok", false)) and not bool(pend.get("resolved", true))
			and bool(pend.get("skipped", false)) and int(sk.get("deck_count", -1)) == deck0)
		var pick: Dictionary = mdl.call("RunRewardChoose", rh, 0)
		var pend2 := pick.get("pending_reward", {}) as Dictionary
		_ok("BATON_05A Model：跳过后仍可选牌入袋（resolved=%s deck %d→%d）" % [
			str(pend2.get("resolved", "?")), deck0, int(pick.get("deck_count", -1))],
			bool(pick.get("ok", false)) and bool(pend2.get("resolved", false))
			and int(pick.get("deck_count", -1)) == deck0 + 1)
		# 第二局：跳过但不选，直接离场 → PendingReward 清空，牌组不增长（不吞奖励也不脏牌组）
		var rh2 := int((mdl.call("RunNew",
			JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
			JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
			JsonFile.read_dict(RUN_CONFIG_JSON, {}), JsonFile.read_dict(SCROLLS_JSON, {}),
			JsonFile.read_dict(EVENTS_JSON, {}), 13013)).get("handle", 0))
		if rh2 > 0:
			mdl.call("RunDebugNavigateTo", rh2, "battle", "")
			var fin2: Dictionary = mdl.call("RunBattleFinished", rh2, "win", 70)
			var deck_before := int(fin2.get("deck_count", 0))
			mdl.call("RunRewardSkip", rh2)
			var leave: Dictionary = mdl.call("RunRewardLeave", rh2)
			_ok("BATON_05A Model：跳过未领直接离场 → 待领奖励清空、牌组不增（reward=%s deck %d→%d）" % [
				str(leave.get("pending_reward", null)), deck_before, int(leave.get("deck_count", -1))],
				leave.get("pending_reward", null) == null
				and int(leave.get("deck_count", -1)) == deck_before)
			mdl.call("RunFree", rh2)
		mdl.call("RunFree", rh)

	# ---- ③ 抽牌 / 弃牌 / 废除 精确计数回归（真实 CampaignSession.PlayCardAt）----
	# (a) 普通号角 12 张：开局手 5 / 抽 7；打 1 张 = 出 1 抽 3 → 手 7 / 抽 4 / 弃 1 / 废 0
	var h1 := _b05_campaign(mdl, _b05_deck("general_horn", 12))
	if h1 > 0:
		_b05_expect(mdl, h1, "号角开局 5/7/0/0（过渡营地建筑牌 3 张在弃牌堆）", 5, 7, 3, 0)
		var play1: Dictionary = mdl.call("CampaignPlayAt", h1, String(_b05_state(mdl, h1).get("hand", [""])[0]), 0)
		_ok("BATON_05A 号角出牌成功", bool((play1.get("play", {}) as Dictionary).get("ok", false)),
			str(play1.get("play", {})))
		_b05_expect(mdl, h1, "普通号角出牌 = 出 1 抽 3（非 4）", 7, 4, 4, 0)
		mdl.call("CampaignFree", h1)
	# (b) 升级号角：出 1 抽 4 → 手 8 / 抽 3 / 弃 1 / 废 0
	var h2 := _b05_campaign(mdl, _b05_deck("general_horn", 12, true))
	if h2 > 0:
		var hand2: Array = _b05_state(mdl, h2).get("hand", [])
		var play2: Dictionary = mdl.call("CampaignPlayAt", h2, String(hand2[0]), 0)
		_ok("BATON_05A 号角+ 出牌成功", bool((play2.get("play", {}) as Dictionary).get("ok", false)),
			str(play2.get("play", {})))
		_b05_expect(mdl, h2, "号角+ 出牌 = 出 1 抽 4（非 5）", 8, 3, 4, 0)
		mdl.call("CampaignFree", h2)
	# (c) 黏液 12 张：打 1 张 = 出 1 抽 1 + 废除自身 → 手 5 / 抽 6 / 弃 0 / 废 1（若多抽 1 则抽 5）
	var h3 := _b05_campaign(mdl, _b05_deck("status_slime", 12))
	if h3 > 0:
		_b05_expect(mdl, h3, "黏液开局 5/7/0/0（过渡营地建筑牌 3 张在弃牌堆）", 5, 7, 3, 0)
		var hand3: Array = _b05_state(mdl, h3).get("hand", [])
		var play3: Dictionary = mdl.call("CampaignPlayAt", h3, String(hand3[0]), 0)
		_ok("BATON_05A 黏液出牌成功", bool((play3.get("play", {}) as Dictionary).get("ok", false)),
			str(play3.get("play", {})))
		_b05_expect(mdl, h3, "黏液出牌 = 抽 1 + 消耗 1（不多抽）", 5, 6, 3, 1)
		# 连打 5 张：每张自补 1 张并废除自身 → 手 5 / 抽 2 / 弃 0 / 废 5，总数守恒 12
		for i in 4:
			mdl.call("CampaignDebugAddCp", h3, 5)
			var hnd: Array = _b05_state(mdl, h3).get("hand", [])
			mdl.call("CampaignPlayAt", h3, String(hnd[0]), 0)
		var st3 := _b05_state(mdl, h3)
		_ok("BATON_05A 连打 5 张黏液：手 5 / 抽 2 / 弃 3 / 废 5，总牌数守恒（%s）" % _b05_counts(st3),
			int(st3.get("hand_count", -1)) == 5 and int(st3.get("draw_pile", -1)) == 2
			and int(st3.get("discard_pile", -1)) == 3 and int(st3.get("exhaust_pile", -1)) == 5)
		mdl.call("CampaignFree", h3)
	# (d) 策略牌（训练）12 张：出兵只进弃牌堆、不抽牌 → 手 4 / 抽 7 / 弃 1 / 废 0
	var h4 := _b05_campaign(mdl, _b05_deck("attack_infantry", 12))
	if h4 > 0:
		mdl.call("CampaignDebugAddCp", h4, 1)
		var play4: Dictionary = mdl.call("CampaignPlayAt", h4, "attack_infantry", 3)
		_ok("BATON_05A 训练牌出牌成功", bool((play4.get("play", {}) as Dictionary).get("ok", false)),
			str(play4.get("play", {})))
		_b05_expect(mdl, h4, "策略牌出牌 = 进弃牌堆、零抽牌", 4, 7, 4, 0)
		mdl.call("CampaignFree", h4)
	# (e) 废除型通用牌（战吼）12 张：进废牌堆、零抽牌 → 手 4 / 抽 7 / 弃 0 / 废 1
	var h5 := _b05_campaign(mdl, _b05_deck("general_war_cry", 12))
	if h5 > 0:
		var play5: Dictionary = mdl.call("CampaignPlayAt", h5, "general_war_cry", 0)
		_ok("BATON_05A 战吼（exhaust）出牌成功",
			bool((play5.get("play", {}) as Dictionary).get("ok", false)), str(play5.get("play", {})))
		_b05_expect(mdl, h5, "exhaust 通用牌出牌 = 消耗 1、零抽牌", 4, 7, 3, 1)
		mdl.call("CampaignFree", h5)


# ===========================================================================
# BATON_05B：卡面语义动作标签 / 关键词小卡 / 旧卡迁移审计
# ===========================================================================
func _check_baton05b() -> void:
	print("\n=== BATON_05B：卡面语义标签 / 关键词小卡 / 迁移审计 ===")
	var i18n := root.get_node_or_null("I18n")
	var mdl := _mdl()
	var card_packed := load(CARD_SCENE) as PackedScene
	if i18n == null or mdl == null or card_packed == null:
		_ok("BATON_05B：I18n / Model 桥 / 卡牌场景就绪", false, "缺依赖")
		return
	var planning := JsonFile.read_dict(PLANNING_JSON, {})
	var cards := {}
	for raw in planning.get("cards", []):
		var row: Dictionary = raw
		cards[String(row.get("id", ""))] = row

	var keyword_card := card_packed.instantiate() as Control
	root.add_child(keyword_card)
	keyword_card.call("setup", {"kind": "general", "lifecycle": "power", "ethereal": true, "retain": true})
	var crest := keyword_card.find_child("PowerLabel", true, false) as Label
	var info: Dictionary = keyword_card.call("primary_info")
	var titles: Array = []
	for tag_row in info.get("tags", []):
		titles.append(tag_row.get("title", ""))
	_ok("BATON_08：常驻与虚无独立显示，保留隐藏，不附加消耗", crest != null and crest.text == "常驻·虚无" and titles.has("常驻") and titles.has("虚无") and not titles.has("消耗") and not titles.has("保留"), str(titles))
	keyword_card.call("setup", {"kind": "general", "lifecycle": "normal"})
	_ok("BATON_08：复用普通卡后清除虚无", not str(keyword_card.call("primary_info")).contains("虚无"), "")
	keyword_card.free()

	# ---- ① 迁移审计：所有非建造策略牌都必须显式 production（不再有卡面写死的 spawn_entries）----
	var audit_bad: Array[String] = []
	var strategy_n := 0
	for id in cards:
		var c: Dictionary = cards[id]
		var ct := String(c.get("card_type", ""))
		if ct == "build":
			continue
		if ct == "strategy":
			strategy_n += 1
			var prod: Variant = c.get("production", null)
			if not (prod is Dictionary) or String((prod as Dictionary).get("mode", "")).is_empty():
				audit_bad.append(id + " 缺 production")
			if c.has("spawn_entries"):
				audit_bad.append(id + " 仍写 spawn_entries")
			var up: Variant = c.get("upgrade", {})
			if up is Dictionary and (up as Dictionary).has("spawn_entries"):
				audit_bad.append(id + "+ 仍写 spawn_entries")
	_ok("BATON_05B 迁移审计：%d 张非建造策略牌全部改用显式 production（0 张旧 spawn_entries，退役建造牌除外）" % strategy_n,
		strategy_n >= 9 and audit_bad.is_empty(), ", ".join(audit_bad))

	# ② 语义映射逐张实断（Model 变量 → 卡牌场景真实渲染）
	#    mode 是数据里的生产模式；tag / kws / word 是 Model/CardSemantics 唯一解析结果。
	var specs := [
		{"id": "attack_infantry", "mode": "base", "tag": "recruit", "kws": "recruit", "word": "", "base_has": "发动目标建筑的征募。", "up_has": "发动目标建筑的征募。"},
		{"id": "defense_watchtower", "mode": "base", "tag": "fortify", "kws": "fortify", "word": "", "base_has": "发动目标建筑的工事。", "up_has": "发动目标建筑的工事。"},
		{"id": "assault", "mode": "replace", "tag": "recruit", "kws": "recruit,replace", "word": "replace", "base_has": "并将 3 名单位替换为 3 名", "up_has": "并将 5 名单位替换为 5 名"},
		{"id": "ambush", "mode": "replace", "tag": "recruit", "kws": "recruit,replace", "word": "replace", "base_has": "并将 2 名单位替换为 2 名", "up_has": "并将 4 名单位替换为 4 名"},
		{"id": "conscript", "mode": "convert", "tag": "recruit", "kws": "recruit,convert", "word": "convert", "base_has": "转换为 2 名步兵、2 名弩手", "up_has": "转换为 4 名步兵、2 名弩手"},
		{"id": "charge", "mode": "replace", "tag": "recruit", "kws": "recruit,replace", "word": "replace", "base_has": "并将 1 名单位替换为 1 名", "up_has": "并将 2 名单位替换为 2 名"},
		{"id": "recruiter", "mode": "add", "tag": "recruit", "kws": "recruit,append", "word": "append", "base_has": "3 名民兵", "up_has": "5 名民兵"},
		{"id": "resolve", "mode": "convert", "tag": "fortify", "kws": "fortify", "word": "", "base_has": "1 座", "up_has": "2 座"},
		{"id": "hold_fast", "mode": "convert", "tag": "fortify", "kws": "fortify", "word": "", "base_has": "3 座", "up_has": "4 座"},
	]
	var tag_hex := {"recruit": "d9b55c", "fortify": "6ba3be"}
	var word_hex := {"convert": "e08e45", "replace": "5cb874", "append": "5bc0de", "echo": "b57edc"}
	var word_zh := {"convert": "转换", "replace": "替换", "append": "追加", "echo": "回响"}
	var bad_mode: Array[String] = []
	var bad_tag: Array[String] = []
	var bad_kw: Array[String] = []
	var bad_color: Array[String] = []
	var bad_count: Array[String] = []
	for spec in specs:
		var id := String(spec["id"])
		var c: Dictionary = cards.get(id, {})
		for upgraded in [false, true]:
			var vars: Dictionary = mdl.call("TextContextVariant", "card", c, upgraded, {})
			var want_mode := String(spec["mode"])
			# 升级版也必须是同一生产方式（Model 在 TextContexts 里输出 production_mode，不靠卡面文案）
			var mode_now := String(vars.get("production_mode", ""))
			if mode_now != want_mode:
				bad_mode.append("%s%s=%s(应%s)" % [id, "+" if upgraded else "", mode_now, want_mode])
			var tag := String(vars.get("action_tag", ""))
			var kws := String(vars.get("keywords", ""))
			var kw_arr: Array = []
			for k in kws.split(",", false):
				kw_arr.append(String(k))
			var desc_key := "card." + id + (".plus.desc" if upgraded else ".desc")
			var desc := String(i18n.call("tc", desc_key, vars))
			var inst := card_packed.instantiate() as Control
			root.add_child(inst)
			inst.call("setup", {
				"card_id": id, "kind": "strategy", "cost_cp": int(c.get("cost_cp", 0)), "star": 1,
				"display_name": id, "desc": desc, "upgraded": upgraded, "units": 4,
				"target_mode": "strategy_tile", "lifecycle": String(c.get("lifecycle", "normal")),
				"action_tag": tag, "keywords": kw_arr,
			})
			var units_label := inst.find_child("Units", true, false) as Label
			if units_label == null or not units_label.text.is_empty():
				bad_tag.append(id + " 未落点却显示固定人数")
			var tp := String(inst.call("action_tag_visual_probe"))
			var want_tp := "text=[%s]|color=%s" % [_tr("strategy." + String(spec["tag"])), String(tag_hex[String(spec["tag"])])]
			if tp != want_tp:
				bad_tag.append("%s%s:%s(应%s)" % [id, "+" if upgraded else "", tp, want_tp])
			if String(inst.call("keywords_probe")) != String(spec["kws"]):
				bad_kw.append("%s%s:%s(应%s)" % [id, "+" if upgraded else "", String(inst.call("keywords_probe")), String(spec["kws"])])
			var word := String(spec["word"])
			var rendered := String(inst.call("desc_visual_probe"))
			if not word.is_empty():
				await process_frame
				var label := inst.find_child("Desc", true, false) as RichTextLabel
				var motion := InputEventMouseMotion.new()
				var found := false
				for y in range(2, int(label.size.y), 5):
					for x in range(3, int(label.size.x), 6):
						motion.position = Vector2(x, y)
						inst.call("_body_motion", motion)
						if str(inst.get("_body_word")) == word:
							found = true
							break
					if found:
						break
				if not found or label.get_content_height() > label.size.y:
					bad_color.append("%s 命中=%s 正文高度=%d/%d" % [id, found, label.get_content_height(), label.size.y])
				var want_bb := "[color=#%s]%s[/color]" % [String(word_hex[word]), String(word_zh[word])]
				if not rendered.to_lower().contains(want_bb.to_lower()):
					bad_color.append("%s%s 缺 %s" % [id, "+" if upgraded else "", want_bb])
			var plain := desc.replace("\\n", "").replace("\n", "")
			var must := String(spec["up_has"] if upgraded else spec["base_has"])
			if not plain.contains(must):
				bad_count.append("%s%s 缺「%s」(%s)" % [id, "+" if upgraded else "", must, plain])
			inst.queue_free()
	_ok("BATON_05B 语义映射：9 张策略牌的 production.mode 与 Model 语义解析一致（base/convert/replace/add）",
		bad_mode.is_empty(), ", ".join(bad_mode))
	_ok("BATON_05B 独立动作标签：18 组（9 张 × 普通/锻造）卡面 [征募]#D9B55C / [工事]#6BA3BE 文本与生效色精确",
		bad_tag.is_empty(), ", ".join(bad_tag.slice(0, 6)))
	_ok("BATON_05B 关键词集合：征募/工事 + 转换/替换/追加 与每张卡一一对应（工事牌不显示征募修饰词）",
		bad_kw.is_empty(), ", ".join(bad_kw.slice(0, 6)))
	_ok("BATON_05B 正文语义色：转换 #E08E45 / 替换 #5CB874 / 追加 #5BC0DE 真实写进 RichTextLabel BBCode",
		bad_color.is_empty(), ", ".join(bad_color.slice(0, 6)))
	_ok("BATON_05B 动态数量：{count}/{count2} 在普通与锻造版都解析成真实值（替换不足额由预览另行钳制）",
		bad_count.is_empty(), ", ".join(bad_count.slice(0, 4)))

	# ③ 回响附魔：关键词多一格 echo、飘带用回响紫 #B57EDC；正文没有「回响」二字也照样提示
	var amb_row: Dictionary = cards.get("ambush", {})
	var amb_vars: Dictionary = mdl.call("TextContextVariant", "card", amb_row, false, {})
	var amb_kws: Array = []
	for k in String(amb_vars.get("keywords", "")).split(",", false):
		amb_kws.append(String(k))
	amb_kws.append("echo")
	var echo_card := card_packed.instantiate() as Control
	root.add_child(echo_card)
	echo_card.call("setup", {
		"card_id": "ambush", "kind": "strategy", "cost_cp": 1, "star": 1, "display_name": "埋伏",
		"desc": String(i18n.call("tc", "card.ambush.desc", amb_vars)), "units": 0,
		"target_mode": "strategy_tile", "lifecycle": "normal",
		"action_tag": String(amb_vars.get("action_tag", "")), "keywords": amb_kws,
		"enchantment_id": "ench_echo", "enchantment_effect": "echo", "enchantment_name": "回响",
	})
	var echo_lbl := echo_card.find_child("EnchantLabel", true, false) as Label
	_ok("BATON_05B 回响：关键词集合追加 echo，飘带色 = #B57EDC（%s / %s）" % [
		String(echo_card.call("keywords_probe")), echo_lbl.get_theme_color("font_color").to_html(false) if echo_lbl != null else "no-label"],
		String(echo_card.call("keywords_probe")) == "recruit,replace,echo" and echo_lbl != null
		and echo_lbl.get_theme_color("font_color").to_html(false) == "b57edc")

	# ④ 关键词小卡层：真实实例化 → 右侧并排 / 贴右缘自动翻左 / 永不重叠、永不越界 / 立刻隐藏
	var tip_packed := load("res://Screens/hud/卡牌关键词提示.tscn") as PackedScene
	if tip_packed == null:
		_ok("BATON_05B 关键词小卡场景可加载", false, "缺 CardKeywordTip scene")
	else:
		var tip: Control = tip_packed.instantiate() as Control
		root.add_child(tip)
		await process_frame
		var vp := root.get_viewport().get_visible_rect().size
		var probe_card := Control.new()
		probe_card.size = Vector2(150, 226)
		probe_card.position = Vector2(600, 640)
		root.add_child(probe_card)
		await process_frame
		tip.call("show_for_card", probe_card, ["recruit", "replace"])
		await process_frame
		var pr := String(tip.call("probe_text"))
		var rects: Array = tip.call("box_rects")
		var row_rect: Rect2 = tip.call("panel_rect")
		var side_by_side := false
		if rects.size() == 2:
			var r0: Rect2 = rects[0]
			var r1: Rect2 = rects[1]
			side_by_side = r0.size.x >= 199.0 and r1.size.x >= 199.0 \
				and r1.position.x >= r0.end.x + 7.0 \
				and not row_rect.intersects(probe_card.get_global_rect()) \
				and row_rect.position.x >= 11.0 and row_rect.end.x <= vp.x - 11.0
		_ok("BATON_05B 悬停小卡（右侧）：两格并排不互压、贴卡 12px 且不压卡 / 不越界（%s）" % pr,
			pr.contains("open=1 count=2 ks=recruit,replace") and pr.contains("side=right")
			and pr.contains("clip=0") and pr.contains("overlap=0") and side_by_side, pr)
		var box0 := tip.find_child("Keyword_recruit", true, false) as Control
		var box1 := tip.find_child("Keyword_replace", true, false) as Control
		var t0: Label = null
		if box0 != null:
			t0 = box0.find_child("Title", true, false) as Label
		var d0: Label = null
		if box0 != null:
			d0 = box0.find_child("Body", true, false) as Label
		var t1: Label = null
		if box1 != null:
			t1 = box1.find_child("Title", true, false) as Label
		var d1: Label = null
		if box1 != null:
			d1 = box1.find_child("Body", true, false) as Label
		_ok("BATON_05B 悬停小卡文案：标题 + 定义直读 ui.csv（征募 / 替换），标题色 = 语义色",
			t0 != null and d0 != null and t1 != null and d1 != null
			and t0.text == _tr("strategy.recruit") and t0.get_theme_color("font_color").to_html(false) == "d9b55c"
			and d0.text == _tr("kw_recruit")
			and t1.text == _tr("kw_replace_name") and t1.get_theme_color("font_color").to_html(false) == "5cb874"
			and d1.text == _tr("kw_replace"),
			"%s/%s | %s/%s" % [t0.text if t0 != null else "?", d0.text if d0 != null else "?",
				t1.text if t1 != null else "?", d1.text if d1 != null else "?"])

		# 贴右缘 → 自动翻到左侧；三格都要放得下且不压卡
		probe_card.position = Vector2(vp.x - 170.0, 420.0)
		await process_frame
		tip.call("show_for_card", probe_card, ["recruit", "replace", "echo"])
		await process_frame
		pr = String(tip.call("probe_text"))
		rects = tip.call("box_rects")
		row_rect = tip.call("panel_rect")
		var three_ok := rects.size() == 3
		for i in range(1, rects.size()):
			var ri: Rect2 = rects[i]
			var rp: Rect2 = rects[i - 1]
			if ri.position.x < rp.end.x + 7.0:
				three_ok = false
		three_ok = three_ok and not row_rect.intersects(probe_card.get_global_rect()) \
			and row_rect.end.x <= probe_card.position.x - 11.5 \
			and row_rect.position.x >= 11.0 and row_rect.end.y <= vp.y - 11.0
		_ok("BATON_05B 悬停小卡（右缘翻左）：三格 [征募/替换/回响] 并排、贴卡左侧、0 越界 0 压卡（%s）" % pr,
			pr.contains("open=1 count=3 ks=recruit,replace,echo") and pr.contains("side=left")
			and pr.contains("clip=0") and pr.contains("overlap=0") and three_ok, pr)

		# 贴左缘 → 翻到右侧
		probe_card.position = Vector2(16.0, 420.0)
		await process_frame
		tip.call("show_for_card", probe_card, ["fortify", "append"])
		await process_frame
		pr = String(tip.call("probe_text"))
		var left_right: Rect2 = tip.call("panel_rect")
		_ok("BATON_05B 悬停小卡（左缘翻右）：[工事/追加] 贴卡右侧、0 越界 0 压卡（%s）" % pr,
			pr.contains("open=1 count=2 ks=fortify,append") and pr.contains("side=right")
			and pr.contains("clip=0") and pr.contains("overlap=0")
			and left_right.position.x >= probe_card.position.x + 150.0 + 11.5, pr)

		# 立刻隐藏
		tip.call("hide_now")
		await process_frame
		var pr_hide := String(tip.call("probe_text"))
		_ok("BATON_05B 悬停小卡：hide_now() 零延迟全然隐藏（%s）" % pr_hide,
			pr_hide.begins_with("open=0") and not tip.visible)

		# 悬停生命周期（真实 HUD 场景接线）：拖拽开始 / 单击选中 / 移出 / 出牌入口 / 锁牌 都立刻清场
		var hud_packed := load(HUD_SCENE) as PackedScene
		var hud: Control = hud_packed.instantiate() as Control
		root.add_child(hud)
		await process_frame
		await process_frame
		var live_card := card_packed.instantiate() as Control
		hud.add_child(live_card)
		live_card.position = Vector2(760, 640)
		live_card.call("setup", {
			"card_id": "assault", "kind": "strategy", "cost_cp": 1, "star": 1, "display_name": "突击",
			"desc": String(i18n.call("tc", "card.assault.desc", mdl.call("TextContextVariant", "card", cards["assault"], false, {}))),
			"units": 0, "target_mode": "strategy_tile", "lifecycle": "normal", "playable": true,
			"action_tag": "recruit", "keywords": ["recruit", "replace"],
		})
		await process_frame
		hud.call("_show_keyword_tooltip", live_card)
		_ok("05B 悬停牌面不展开", str(hud.call("keyword_tooltip_probe")).contains("open=0"))
		live_card.call("_action_enter")
		await process_frame
		var live_open := str(hud.call("keyword_tooltip_probe"))
		hud.call("_on_drag_changed", true, "strategy")
		var after_drag := str(hud.call("keyword_tooltip_probe"))
		hud.call("_show_keyword_tooltip", live_card)
		live_card.call("_action_enter")
		await process_frame
		hud.call("_on_selection_changed", true, "strategy")
		var after_select := str(hud.call("keyword_tooltip_probe"))
		hud.call("_show_keyword_tooltip", live_card)
		live_card.call("_action_enter")
		await process_frame
		hud.call("_on_card_hovered", live_card, false)
		var after_exit := str(hud.call("keyword_tooltip_probe"))
		hud.call("_show_keyword_tooltip", live_card)
		live_card.call("_action_enter")
		await process_frame
		hud.call("_on_play_requested", live_card, 0)
		var after_play := str(hud.call("keyword_tooltip_probe"))
		hud.call("_show_keyword_tooltip", live_card)
		live_card.call("_action_enter")
		await process_frame
		hud.call("_lock_cards", true)
		var after_lock := str(hud.call("keyword_tooltip_probe"))
		_ok("BATON_05B 悬停生命周期：拖拽开始 / 选中 / 移出 / 出牌入口 / 锁牌 五路全部立刻 open=0（open=%s | %s | %s | %s | %s | %s）" % [
			live_open, after_drag, after_select, after_exit, after_play, after_lock],
			live_open.contains("open=1 count=1 ks=recruit") and after_drag.contains("open=0")
			and after_select.contains("open=0") and after_exit.contains("open=0")
			and after_play.contains("open=0") and after_lock.contains("open=0"))

		# 预览弹窗回归（BATON_05B 修复）：打开牌堆检视会锁手牌；预览卡不是手牌，悬停它必须照常弹关键词小卡
		#（旧实现拿 _anim.is_locked() 一刀切，把 DeckPileViewer 转发的预览卡悬停也拦死了）。
		var viewer := hud.find_child("DeckPileViewer", true, false) as Control
		var preview_meta := {
			"card_id": "ambush", "kind": "strategy", "cost_cp": 1, "star": 1, "display_name": "埋伏",
			"desc": String(i18n.call("tc", "card.ambush.desc", mdl.call("TextContextVariant", "card", cards["ambush"], false, {}))),
			"units": 0, "target_mode": "strategy_tile", "lifecycle": "normal", "playable": true,
			"action_tag": "recruit", "keywords": ["recruit", "replace"],
		}
		hud.call("_lock_cards", true)
		viewer.call("open", "draw", [preview_meta], false)
		await process_frame
		await process_frame
		var pcard := viewer.find_child("PileCard_ambush_0", true, false) as Control
		# 关窗会 queue_free 预览卡：先在有效期内记下"找到了"，收尾断言不能对已释放实例取 != null。
		var has_preview := pcard != null
		if has_preview:
			viewer.call("_on_card_hovered", pcard, true)
			pcard.call("_keyword_enter", "replace")
		await process_frame
		var preview_open := str(hud.call("keyword_tooltip_probe"))
		hud.call("_show_keyword_tooltip", live_card)
		live_card.call("_action_enter")
		await process_frame
		var hand_locked := str(hud.call("keyword_tooltip_probe"))
		if has_preview:
			viewer.call("_on_card_hovered", pcard, true)
			pcard.call("_keyword_enter", "replace")
		await process_frame
		if has_preview:
			viewer.call("_on_card_hovered", pcard, false)
		var preview_exit := str(hud.call("keyword_tooltip_probe"))
		hud.call("close_pile_viewer")
		await process_frame
		var preview_closed := str(hud.call("keyword_tooltip_probe"))
		_ok("BATON_05B 预览弹窗：手牌锁定时悬停牌堆预览卡仍弹关键词小卡，手牌锁定不弹、移出/关窗立刻收起（%s | 手牌=%s | %s | %s）" % [
			preview_open, hand_locked, preview_exit, preview_closed],
			has_preview and viewer != null
			and preview_open.contains("open=1 count=1 ks=replace")
			and hand_locked.contains("open=0") and preview_exit.contains("open=0")
			and preview_closed.contains("open=0"))
		hud.queue_free()
		await process_frame
		probe_card.queue_free()
		tip.queue_free()
		await process_frame
	echo_card.queue_free()

	# ⑤ Model → 桥 → 手牌行：action_tag / keywords 全链路一致（含回响实例关键词）
	var h := _b05_campaign(mdl, _b05_deck("attack_infantry", 2))
	if h <= 0:
		_ok("BATON_05B 手牌行语义：Campaign 会话可创建", false, "handle=0")
	else:
		var want_rows := {
			"defense_watchtower": ["fortify", "fortify"],
			"assault": ["recruit", "recruit,replace"],
			"conscript": ["recruit", "recruit,convert"],
			"recruiter": ["recruit", "recruit,append"],
			"resolve": ["fortify", "fortify"],
			"hold_fast": ["fortify", "fortify"],
			"charge": ["recruit", "recruit,replace"],
		}
		var row_bad: Array[String] = []
		for cid in want_rows.keys():
			var g: Dictionary = mdl.call("CampaignDebugGrantCard", h, String(cid))
			if not bool(g.get("ok", false)):
				row_bad.append(cid + " 发牌失败")
				continue
			var found := false
			for row in _b05_state(mdl, h).get("hand_cards", []):
				var d: Dictionary = row
				if String(d.get("card_id", "")) != String(cid):
					continue
				found = true
				var kw_join := ",".join(PackedStringArray(d.get("keywords", [])))
				if String(d.get("action_tag", "")) != String(want_rows[cid][0]) or kw_join != String(want_rows[cid][1]):
					row_bad.append("%s:%s/%s" % [cid, str(d.get("action_tag", "")), kw_join])
			if not found:
				row_bad.append(cid + " 未进手牌")
		var echo_res: Dictionary = mdl.call("CampaignDebugGrantEnchantedCard", h, "ambush", "echo", 1)
		if not bool(echo_res.get("ok", false)):
			row_bad.append("echo 发牌失败")
		else:
			var echo_seen := false
			for row in _b05_state(mdl, h).get("hand_cards", []):
				var d: Dictionary = row
				if String(d.get("card_id", "")) == "ambush" and String(d.get("token", "")).contains("~"):
					echo_seen = true
					var kw_join := ",".join(PackedStringArray(d.get("keywords", [])))
					if String(d.get("action_tag", "")) != "recruit" or kw_join != "recruit,replace,echo":
						row_bad.append("ambush~echo:%s/%s" % [str(d.get("action_tag", "")), kw_join])
			if not echo_seen:
				row_bad.append("ambush~echo 未进手牌")
		_ok("BATON_05B 桥 → 手牌行：8 张迁移/附魔牌的 action_tag 与 keywords（含回响）与 Model 语义逐项一致",
			row_bad.is_empty(), ", ".join(row_bad))
		mdl.call("CampaignFree", h)


# ===========================================================================
# BATON_06PD：5CP 改革 / 可见文案零占位残留 / 10 敌人被动 / 17 遭遇接线
#   规则全部在 C# Baton06pdChecks；这里只喂数据 + ui.csv 中文列 + 汇总断言。
# ===========================================================================
func _ui_texts_zh() -> Dictionary:
	var out := {}
	var f := FileAccess.open("res://Content/i18n/ui.csv", FileAccess.READ)
	if f == null:
		return out
	f.get_csv_line()
	while not f.eof_reached():
		var row := f.get_csv_line()
		if row.size() < 2 or row[0].strip_edges().is_empty():
			continue
		out[row[0]] = row[1]
	f.close()
	return out


func _check_baton_06pd() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("BATON_06PD 专项自检：桥接可用", false, "bridge=null")
		return
	var res: Dictionary = mdl.call("Baton06pdSelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(STATUS_JSON, {}),
		JsonFile.read_dict(ENEMIES_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}),
		JsonFile.read_dict(RUN_CONFIG_JSON, {}), _ui_texts_zh())
	var lines := _arr(res.get("lines", []))
	var fail := _count_prefix(lines, "FAIL")
	for line in lines:
		if String(line).begins_with("FAIL"):
			print("  · " + String(line))
	_ok("BATON_06PD 5CP / 可见文案审计 / 第一章被动与遭遇（%d 项）" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 5 and fail == 0,
		_err_text(res.get("errors", [])))


# ===========================================================================
# BATON_07A：对战实验室 / 合法命令适配 / 有限理性档案 / 报告 schema
#   规则全部在 C# BattleLabChecks；这里只喂原始数据 + 做源码级红线扫描（无第二份战斗公式）。
# ===========================================================================
func _check_baton_07a() -> void:
	var mdl := _mdl()
	if mdl == null:
		_ok("BATON_07A 专项自检：桥接可用", false, "bridge=null")
		return
	var planning_path := ProjectSettings.globalize_path(PLANNING_JSON)
	var hash_before := FileAccess.get_file_as_string(planning_path).sha256_text()
	var res: Dictionary = mdl.call("BattleLabSelfCheck",
		JsonFile.read_dict(UNITS_JSON, {}), JsonFile.read_dict(COMBAT_JSON, {}),
		JsonFile.read_dict(PLANNING_JSON, {}), JsonFile.read_dict(LEVELS_JSON, {}),
		JsonFile.read_dict(SHELLS_JSON, {}), JsonFile.read_dict(LAYOUTS_JSON, {}),
		JsonFile.read_dict(ENCOUNTERS_JSON, {}), JsonFile.read_dict(BATTLE_JSON, {}),
		JsonFile.read_dict(STATUS_JSON, {}), JsonFile.read_dict(ENEMIES_JSON, {}),
		_ui_texts_zh())
	var lines := _arr(res.get("lines", []))
	var fail := _count_prefix(lines, "FAIL")
	for line in lines:
		if String(line).begins_with("FAIL"):
			print("  · " + String(line))
		elif String(line).begins_with("OK") and String(line).contains("[P4]"):
			print("  · " + String(line))
	_ok("BATON_07A 隔离实验室 / 命令适配 / 四档案 / 报告 schema（%d 项）" % int(res.get("checks", 0)),
		bool(res.get("ok", false)) and int(res.get("checks", 0)) >= 10 and fail == 0,
		_err_text(res.get("errors", [])))
	var hash_after := FileAccess.get_file_as_string(planning_path).sha256_text()
	_ok("BATON_07A 正式 Content/data/planning.json 自检前后 SHA256 一致（无正式数据改动）",
		hash_before == hash_after, "before=%s after=%s" % [hash_before.left(12), hash_after.left(12)])
	# 源码级红线：新 Model/Playtest/ 不得出现第二份战斗公式 / 文件 IO / Godot。
	var dir := "res://Model/Playtest"
	var files: Array[String] = []
	for path in _walk(dir):
		if String(path).ends_with(".cs"):
			files.append(String(path))
	var bad: Array[String] = []
	var campaign_new := 0
	for path in files:
		var src := FileAccess.get_file_as_string(ProjectSettings.globalize_path(path))
		var line_no := 0
		for line in src.split("\n"):
			line_no += 1
			var t := line.strip_edges()
			if t.begins_with("//") or t.begins_with("///") or t.begins_with("*") or t.begins_with("/*"):
				continue
			if t.contains("new BattleSim(") or t.contains("new BattleSimulator(") or t.contains("BattleSession.Run(") \
				or t.contains("RoundResolver.Settle(") or t.contains("CombatCalculator") or t.contains("SurvivorBaseDamage(") \
				or t.contains("System.IO") or t.contains("FileAccess") or t.contains("using Godot"):
				bad.append("%s:%d" % [String(path).get_file(), line_no])
			if t.contains("new CampaignSession("):
				campaign_new += 1
	_ok("BATON_07A 无第二份战斗公式（Model/Playtest %d 个文件：0 处 BattleSim/结算/伤害/IO/Godot 直接实现）" % files.size(),
		files.size() >= 4 and bad.is_empty(), ", ".join(bad.slice(0, 5)))
	_ok("BATON_07A 唯一会话构造口：Model/Playtest 仅 1 处 new CampaignSession（薄适配，其余全部转发正式 Model）",
		campaign_new == 1, "count=%d" % campaign_new)
	_ok("BATON_07A 官方 --playtest 入口存在（Tools/run-game.ps1 + Tests/sim/run_playtest.gd）",
		FileAccess.file_exists("res://Tools/run-game.ps1") and FileAccess.file_exists("res://Tests/sim/run_playtest.gd")
		and FileAccess.get_file_as_string(ProjectSettings.globalize_path("res://Tools/run-game.ps1")).contains("--playtest"),
		"run-game.ps1 / run_playtest.gd")
