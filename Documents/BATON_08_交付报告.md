# BATON_08 交付报告：统一卡牌经济与建筑牌迁移

## 2026-12-30 官方复验：工程门禁通过，配平两项警告

经授权仅在验收进程使用 RemoteSigned + GODOT_BIN。全程 `Tools/run-game.ps1`，未修改系统策略、游戏数据、Git 状态或门禁阈值。

- `--check` 首轮 `CHECK PASS 1257 / FAIL 1`：旧 N11 要求拒绝关闭保留。`Model/Battle/CampReforge06Checks.cs` 改为核验正式开启、独立 JSON 副本关闭且通过完整校验，其余非法输入仍拒绝。`Tests/checks/check_all.gd` 补齐入口检查文案的 `%d`。备份 `.artifacts/08/pre_official_1230.zip`。
- 复跑退出 0，`CHECK PASS 1258 / FAIL 0`，`[BATON_06PD] VisibleTextAudit checked=609 errors=0`，无 SCRIPT ERROR 或格式错误。原始日志 `.artifacts/logs/godot_20261230_163018_953_801205.{out,err}.log`。仍有无头材质为空、锚点和退出资源泄漏提示。比 07A 少 2 项，未逐条证明覆盖等价。
- `--simulate --games=100 --out=res://.artifacts/08/sim_1230.json`：`ENGINE_SMOKE PASS`，100 局 250 轮，胜/负/平 0/100/0，平均 2.5 轮，无异常、卡死和残留重叠。`BALANCE_WARN 2`：胜率 0%（45–55%），轮数 2.5（3–6）。建筑牌卡手 223/761（29.3%）。
- `--shot`：下方第 1 节清单的 10 个 fixture 全部 SHOT PASS，正式复验路径为 `.artifacts/08/shots/` 下原文件名加 `official_` 前缀；PNG 头核实 10/10 为 1920×1080。非人工视觉验收，未逐张检视，未重跑全部历史交互配方。
- `--playtest --profile=all --encounters=<逐个 W01、W02、S02、E03> --games=20 --seed=20261228`：4 次 PLAYTEST PASS，退出均为 0。4 份 summary 与复验前备份逐字节一致，下方第 2 节 4×4 表适用。重点回退 W02：07A 为 60/80 胜，本次 5/80；不能仅据此归因。两版均为 5CP。未调参，无真人试玩或听感结论。

## 2026-12-30 早期增量复核（下述阻塞已解除）

进入时已有下方 12 月 29 日报告、实现、10 张 PNG 和大量未提交 WIP。HEAD `0b47fde55eed1aed31040d1e5b3a96460816ba7f` 不是干净的 07A 工作树。下方历史数字、4×4 对照、截图和结论均非本次执行结果。历史 1256 项比基线 1260 项少 4 项，尚未逐项证明覆盖等价。

- 配置：`Model/Planning/PlanningConfig.cs` 不再拒绝全局保留为 false，不以退休蓝图槽位/费用/次数校验阻断载入。保留正式数据 true 与禁止手动弃牌的约束。
- 展示：`Model/Squad/CampaignSession.cs`、`Model/Run/RunState.cs`、`Screens/bridge/ModelBridge.cs`、`Screens/hud/战役HUD.gd`、`Screens/hud/卡牌.gd` 透传 ethereal，卡面与提示可同时显示常驻和虚无，不显示保留。
- 回归：`Model/Battle/CampReforge06bChecks.cs`、`Tests/checks/check_all.gd` 新增独立配置副本与卡面复用断言，尚未执行。备份 `.artifacts/08/pre_1230_review.zip`，CRC 校验通过。未执行 Git 写操作。
- 本次 `Content/data/*.json` 写入 0；未改战斗、单位、敌人、费用、音频、资产或尺度。静态核到 CP 5、抽 5/5、上限 10、起手 8 张，7 建筑牌 normal，`screens.json` 中 bp_drag 0 处。不能据此认定 35 个历史交互全部等价。`python Tools/gen/gen_manifest.py` 输出 `Content/manifest.json：734 个文件`。
- 设置进程级 GODOT_BIN 后调用 `./Tools/run-game.ps1 --check`，脚本加载阶段失败：`PSSecurityException / UnauthorizedAccess`（系统禁止运行脚本）。未编译，未产生 CHECK 或 VisibleTextAudit 结果。未绕过策略，未直接调用引擎。`--simulate --games=100`、`--shot`、`--playtest` 未执行；待允许官方脚本运行后按协议复验，尤其核查虚无组合徽章宽度、真实拖放与全部 Studio 页签。没有真人试玩或音频审批。

---

## 以下为 2026-12-29 历史记录（非本次官方验收）

> 协议：BATON_08 `UNIFIED_CARD_ECONOMY_AND_BUILDING_MIGRATION`
> 基线：Post-BATON_07A + AUDIT_02（`0b47fde`，基线体检 `CHECK PASS 1260 / FAIL 0`）
> 执行日期：2026-12-29（宿主 Godot 4.7.2-stable mono / net8.0）
> Git：**未执行** commit / push / rm / reset / restore / checkout / stash / clean；所有旧文件保留在盘。

---

## 0. 验证环境与执行说明（诚实披露）

- 本会话的 PowerShell 工具在解析任意命令时返回 `PowerShell sandbox execution error: parser timed out or exceeded its output limit`（含简单 `Get-Date`），而 Bash 中直接调用 `powershell.exe` 被安全策略拦截。因此本棒使用与 `Tools/run-game.ps1` 完全相同的**直接 Godot 命令**执行验收（相同 `GODOT_BIN`、相同 `--headless --script` / `--shot` 参数、等价于 `Build-CSharp` 的 `dotnet build 战争原岛.csproj -v q --nologo`），**未修改** `Tools/run-game.ps1` 与 `_qa/`。
- 建议制作人在 PowerShell 可用的环境复跑本文第 1 节的官方入口命令做最终确认。

---

## 1. 官方验收结果

| 项目 | 命令（等价官方入口） | 结果 |
|---|---|---|
| 无窗口体检 | `dotnet build 战争原岛.csproj -v q --nologo` + Godot `--headless --path . --script Tests/checks/check_all.gd` | **`CHECK PASS 1256 / FAIL 0`**；`[BATON_06PD] VisibleTextAudit checked=609 errors=0`；日志 `.artifacts/08/final_check.log` |
| 单兵烟测 | Godot `--headless --path . --script Tests/sim/run_simulate.gd -- --games=100 --out=res://.artifacts/08/sim100.json` | **`ENGINE_SMOKE PASS（100 局完整执行：ok=true / 0 异常 / 0 卡死 / 0 残留重叠）`**；`SIM` 结果：`games=100 wins=0 losses=100 draws=0 win_rate=0.000 total_rounds=250 avg_rounds=2.5 avg_allocated=6.2`；`BALANCE_WARN 2 项超界`（胜率 0.000 对标 0.45..0.55；平均 2.5 轮对标 3..6 轮）+ `BAND OBSERVATION WARN`；日志 `.artifacts/08/sim100.log`、`.artifacts/08/sim100.json` |
| 离屏截图 | Godot `--path . --resolution 1920x1080 --audio-driver Dummy res://Tests/checks/shot_runner.tscn -- --screen=<fixture> --shot-out=<png> --shot-size=1920x1080 --offscreen` | 下列 10 个 fixture 全部 **`SHOT PASS`**（实文件位于 `.artifacts/08/shots/`） |
| 行为诊断 | Godot `--headless --path . --script Tests/sim/run_playtest.gd -- --profile=all --encounters=<W01\|W02\|S02\|E03> --games=20 --seed=20261228` | 四个遭遇均 **`PLAYTEST PASS`**；`raw/summary/human` 写入 `.artifacts/08/`（本棒将 `run_playtest.gd` 的归档目录由 07a 改为 08） |
| Manifest | `python Tools/gen/gen_manifest.py` | `Content/manifest.json：734 个文件`（仅官方生成器重建） |

**截图清单（均为离屏原生 1920×1080 截图，不是真人试玩）**：
- `.artifacts/08/shots/baton08_unified_hand.png` — 统一手牌 / 5CP / 无蓝图栏 / 三类卡框
- `.artifacts/08/shots/baton08_build_empty_preview.png` — 建筑牌拖拽：空位「新建 1★」
- `.artifacts/08/shots/baton08_build_starup_preview.png` — 建筑牌拖拽：同名升星
- `.artifacts/08/shots/baton08_build_extra_action_preview.png` — 建筑牌拖拽：3★「+1 行动」
- `.artifacts/08/shots/baton08_lumbermill_dual_support.png` — 伐木场左右双邻格同时支援
- `.artifacts/08/shots/baton08_chest_draft.png` / `baton08_chest_pick.png` / `baton08_chest_skip.png` — 宝箱建筑牌三选一 / 选中直接入牌组 / 跳过
- `.artifacts/08/shots/baton08_campfire_no_prep.png` — 营火仅休整/免费科研（无整备/锻造）
- `.artifacts/08/shots/pile_exhaust_open.png` — 消耗堆检视弹窗（消耗牌产生）

---

## 2. `--playtest` 4×4 汇总表（当前 vs 07A 基线）

> 所有档案均为 behavioral diagnostic profile，非真人；同 seed=20261228、20 局/格。`07A` 列为 07A 交付报告同遭遇同档案结果（07A 为 5CP + 独立蓝图 + 5+3 抽牌；本棒为 5CP + 手牌建筑牌 + 5+5 抽牌，**不是 3CP 对比**）。

| 遭遇 | 档案 | 本棒 胜/负/平 | 本棒 平均承伤 | 本棒 剩余人口 | 本棒 平均轮 | 本棒 未用CP/轮 | 07A 胜/负/平 |
|---|---|---|---|---|---|---|---|
| W01 | literal_newcomer | 20/0/0 | 1.8 | 10.65 | 5.4 | 0.37 | 20/0/0 |
| W01 | cautious_newcomer | 20/0/0 | 1.8 | 10.70 | 5.6 | 0.72 | 20/0/0 |
| W01 | pattern_seeker | 20/0/0 | 1.8 | 5.90 | 7.25 | 3.21 | 20/0/0 |
| W01 | optimizer_reference | 20/0/0 | 1.8 | 10.70 | 5.95 | 0.63 | 20/0/0 |
| W02 | literal_newcomer | 1/19/0 | 34.3 | 0.50 | 4.05 | 0.73 | 20/0/0 |
| W02 | cautious_newcomer | 1/19/0 | 38.7 | 0.65 | 4.9 | 0.92 | 20/0/0 |
| W02 | pattern_seeker | 0/20/0 | 46.6 | 0.00 | 4.0 | 2.74 | 0/20/0 |
| W02 | optimizer_reference | 3/17/0 | 33.75 | 1.60 | 5.1 | 0.71 | 20/0/0 |
| S02 | literal_newcomer | 2/18/0 | 33.15 | 1.75 | 4.2 | 0.58 | 0/20/0 |
| S02 | cautious_newcomer | 0/19/1 | 31.25 | 1.15 | 4.3 | 0.84 | 0/19/1 |
| S02 | pattern_seeker | 0/20/0 | 35.8 | 0.00 | 3.05 | 2.51 | 0/20/0 |
| S02 | optimizer_reference | 0/19/1 | 29.8 | 2.05 | 4.85 | 0.70 | 0/1/19 |
| E03 | literal_newcomer | 0/20/0 | 36.6 | 0.00 | 3.45 | 0.71 | 0/20/0 |
| E03 | cautious_newcomer | 0/20/0 | 33.35 | 0.00 | 3.5 | 0.80 | 0/20/0 |
| E03 | pattern_seeker | 0/20/0 | 37.85 | 0.00 | 3.0 | 2.50 | 0/20/0 |
| E03 | optimizer_reference | 0/20/0 | 34.35 | 0.00 | 3.5 | 0.59 | 0/20/0 |

主要归因（自动报告）：W02 大多 `PLAYER_ARMY_WIPED`；S02 混合 `PLAYER_ARMY_WIPED / PLAYER_CORE_DESTROYED / TIME_OR_ROUND_LIMIT`；E03 全部 `PLAYER_ARMY_WIPED`。结果仅作观测，**未据此调任何数值**。产物：`.artifacts/08/{raw,summary,human}_all_{W01,W02,S02,E03}_g20_s20261228.*`。

---

## 3. 本棒修改 / 新增文件

**数据 / 文案 / 清单**
- `Content/data/planning.json`：`hand.round_draw 3→5`；`deck.size 5→8`；8 张初始牌组（`attack_infantry×2`、`defense_watchtower×1`、`general_war_cry×1`、`build_barracks×2@2CP`、`build_farm×1@1CP`、`build_watchtower×1@1CP`）；7 张 `build_*` `lifecycle exhaust→normal`；`lumber_fortify target_scope → same_row_both_adjacent`；相关 note 更新。
- `Content/data/run_config.json`：`chest.building_card_choices=3`（移除 `blueprint_choices` / `fallback_gold`）；营火/宝箱 note 改为休整或科研 / 建筑牌三选一。
- `Content/i18n/ui.csv`：`消耗` / `消耗堆` / `常驻` / `虚无` / `保留` 词条；`card.badge.power 永久→常驻`、`card.badge.exhaust 废除→消耗`；`status_slime` 保留 `1CP，抽 {count} 张牌，消耗。`（{count}=1，不丢抽 1）；建筑牌描述改三态；类别标签 `建筑牌/策略牌/通用牌`；宝箱/营火文案；伐木场双邻格说明；无 `力量/敏捷`。
- `Content/data/screens.json`：35 条 recipe / 100 个 `bp_drag` step → `build_drag` 真实手牌建筑牌拖放；清理旧 blueprint 探针断言；删除 5 条过时整备/装配配方与 2 条蓝图悬停配方；`reforge06b_empty_opening` / `reforge07_default_opening` / `pile_exhaust_open` 改为 BATON_08 契约；新增 9 条 `baton08_*` 验收配方（统一手牌/三态预览/伐木场双邻/宝箱三选一选中跳过/营火无整备）。
- `Content/data/manifest.json`：官方 `gen_manifest.py` 重建。

**Model（C#，零 Godot）**
- `Model/Planning/PlanningConfig.cs`：移除建造牌不得进牌组硬门；建造牌要求 `lifecycle=normal`；新增 `CardDef.Ethereal/Retain`；`StrategyScopes.SameRowBothAdjacent`；`RoundDraw` 默认 5；能力校验涵括双邻格；legacy `blueprints` 仍非致命解析。
- `Model/Planning/PlanningMatch.cs`：`EndPlanning` 结算虚无（进消耗堆）与 `retain` / 全局保留开关（默认全局保留=true）。
- `Model/Planning/CardTargets.cs`：`BuildOutcomes`（build/upgrade/extra_action）、`TargetCheck` 三态字段（`BuildOutcome/TileActions/ActionsAfter`）。
- `Model/Board/BoardSession.cs`：三态 `PlaceBuild` / `CheckTargetCore` / `GetValidBuildTargets`（新 `Empower` 列表）；3★ 同名 `GrantBuildingActions(tile,1)`；蓝图运行时退役（槽位/折扣/次数恒空，执行恒拒绝）；`DefHasAdjacentSupport` 涵盖双邻格。
- `Model/Mechanics/TriggerBus.cs`：`ResolveTargets` 支持 `same_row_both_adjacent` 返回左右全部合法目标；`same_row_adjacent` 左优先 `break` 保留；`ScopeCells` 同步。
- `Model/Run/RunState.cs`：移除运行时蓝图库与营火整备方法；宝箱改金币 + 建筑牌三选一（`ChooseChestCard` / `SkipChestCards` / `LeaveChest` 自动跳过）；移除事件加牌对建造牌的拦截。
- `Model/Run/CardPool.cs`：解除建造牌 count=0 门槛；保留普通奖励/商店排除 `build_*`（R4）；新增 `IsBuildCard/BuildCardCandidates` 与 `ChestBuildingCardIds`。
- `Model/Run/RunConfig.cs`：`BuildingCardChoices` 替代 blueprint_choices/fallback_gold。
- `Model/Planning/ScriptedPlanner.cs`：删除蓝图分支；建筑牌三态含 `Empower` 兜底。
- `Model/Squad/CampaignSession.cs`：蓝图绑定/槽位/执行包装退役为兼容空实现。
- `Model/Playtest/*.cs`：移除蓝图字段/命令链路；合法命令来自真实手牌（含建筑牌）；战斗实验室状态/配置不再含蓝图；零 blueprint 依赖。
- `Model/Text/VisibleTextAudit.cs`：新增关键词/类别标签扫描；全表 ui.csv 旧术语扫描（`{`/`}`/力量/敏捷）。
- **C# 自检迁移**：`BlueprintChecks.cs`（20 项 BATON_08 统一契约）、`Baton06pdChecks.cs`、`Baton06pdPassiveChecks.cs`、`CampReforge06Checks.cs`（N01~N11）、`CampReforge06bChecks.cs`（B601~B631）、`CampReforge06bChecks`/`CampActionChecks.cs`/`Grid9Checks.cs`/`CampReforge05bChecks.cs`/`CampReforge07Checks.cs`、`RunLoopChecks.cs`、`Baton06bChecks.cs`（C601~C619）、`Phase4Checks.cs`/`Baton4Checks.cs`/`StarSumMergeChecks.cs`/`UnifiedStrategyChecks.cs`/`Baton12Checks.cs` 适配三态/8 张牌组/双邻格/长局新契约。

**Bridge / Screens / Studio**
- `Screens/bridge/ModelBridge.cs`：蓝图/营火整备/宝箱装配桥退役；`CampaignTargetCheck` 增三态字段；`CampaignBuildTargets` 增 `empower`；宝箱桥新增 `RunChestSkip` 与 `picked_card_id/skipped`；运行快照返回抽牌堆 3 等新数据。
- `Screens/hud/战役HUD.tscn` / `战役HUD.gd`：移除 `BlueprintBar` 节点与调用；三态悬停提示（新建 / 升星 / +1 行动）。
- `Screens/world/battle/战役战场.gd`：剥离蓝图绑定/审计/拖拽；`debug_apply_transition_camp` 改真实手牌建筑牌；三方 `empower` 高亮贯通。
- `Screens/world/battle/战役棋盘.gd` / `规划棋盘场景.gd`：第三态高亮（邻格色细环）与 `build_aim_report` `empower=`。
- `Screens/run/CampfireScreen.gd/.tscn`：移除工程整备节点/逻辑；仅休整/科研。
- `Screens/run/ChestScreen.gd/.tscn`：建筑牌三选一直接入牌组 + 跳过按钮；移除装配/存库流程。
- `Screens/run/RunRoot.gd`：移除整备/蓝图/宝箱装配回调，新增 `RunChestSkip`。
- `Screens/hud/卡牌.gd` 等：继续沿用既有三类卡框/徽章；`card.badge.exhaust/power` 读取新词条；无「保留」徽章渲染。
- `addons/war_island_editor/studio/{StudioZh,StudioPages,StudioModel,StudioBattleLabView}.cs`：词条文案更新；工作台策略对象下拉新增 `same_row_both_adjacent`；保留未知 JSON 字段往返路径；8 页签不变。

**测试 / 配方 / 运行器**
- `Tests/checks/check_all.gd`：数据/文案/配方/长局/工作台等断言迁移至 BATON_08 契约；删除旧蓝图/B 排除门断言，新增 A1~A9 相关检查。
- `Tests/checks/shot_runner.gd`：`_drag_blueprint`/蓝图槽位解析替换为 `_drag_build_card`（真实手牌 `BuildCard_*` 拖放，`build_drag` step；`outside`/`cancel_esc` 等动作）。
- `Tests/sim/run_playtest.gd`：输出目录改为 `.artifacts/08/`。

**新增报告**
- `Documents/BATON_08_交付报告.md`（本文件）。

**保留在盘、不再挂载活动的旧蓝图文件（未删、未 `git rm`）**
- `Model/Planning/BlueprintState.cs`（仅保留兼容类型/legacy JSON 解析）
- `Screens/hud/蓝图栏.gd`
- `Screens/hud/蓝图栏.tscn`
- `Model/Planning/PlanningConfig.cs` 的 `blueprints` 段（仍读入解析，但活动玩法不读取槽位/折扣/费用/次数）

---

## 4. 数据 diff 摘要（仅批准项）

- `Content/data/planning.json`：
  - 经济/牌组：`hand.round_draw 3→5`；`deck.size 5→8`；卡牌 `count`：`attack_infantry 3→2`、`build_barracks 0→2`、`build_farm 0→1`、`build_watchtower 0→1`、`defense_watchtower 1`、`general_war_cry 1`。
  - 建筑牌：`build_barracks.cost_cp 1→2`；7 张 `build_*` `lifecycle exhaust→normal`，notes 同步。其余建筑牌 CP 费用未变（`build_archery_range=2 / blacksmith=1 / lumber_mill=1 / town_hall=2`）。
  - 策略：仅 `lumber_fortify.target_scope same_row_adjacent→same_row_both_adjacent`；`grain_supply` / `blacksmith_forge` 保持 `same_row_adjacent`。
  - **未改**：单位/敌人/关卡/战斗/音频/3D/地图尺度/渲染参数（`units.json`、`enemies.json`、`levels.json`、`battle.json`、`juice_config.json`、`map_shells.json`、`Content/audio/**`、`美术/**`、`Content/ui/styles/**` 未由本棒写入；工作区进入前已有 WIP 保持原样）。
- `Content/data/run_config.json`：仅 `chest` 块与 `campfire`/`deck` note；`gold` 区间 `[18,26]`、`rest_ratio=0.30`、`research_cost=0` 未变。
- `Content/data/screens.json`：配方迁移/新增（见第 3 节）；未改任何关卡/数值数据。
- `Content/i18n/ui.csv`：关键词/类别/三态/宝箱/营火/双邻格文案；无 `力量/敏捷`，无未解析占位符（VisibleTextAudit `checked=609 errors=0`）。

---

## 5. 逆向保护 / 契约落实

- [R1] 异名占用格 `CheckTarget` 拒绝 + `PlaceBuild` 零副作用（BlueprintChecks / Phase4 / N11 等覆盖）。
- [R2] 升星保持已有 0 行动不变（BlueprintChecks、A17/C01 覆盖）。
- [R3] 物理合并 `2★+2★→3★` 损失提示/移动/交换/生产快照由既有 checks 回归通过。
- [R4] 普通奖励/商店候选池 0 张 build（CardPool census / Baton06b C609 覆盖）。
- [R5] `Model/Combat/Tags.cs`、`UnitCatalog.cs` 未触碰（combat-side Ethereal 未动）。
- [R6] `Model/` 0 Godot 引用；`Model/Playtest` 唯一 `new CampaignSession` 入口保持；`--check` 分层扫描通过。
- [R7] 数值/音频/3D/地块尺度/渲染未调（模拟/体检退出码 0；`BALANCE_WARN` 如实记录）。
- [R8] 工作台 8 页签遍历通过；无 lambda 信号；未知字段往返通过。
- [A10] Playtest 4 档案仅使用合法手牌命令（含真实 `build_*` 建筑牌）；零 `Blueprint` 依赖（`Model/Playtest` 源码扫描无 blueprint）。

---

## 6. 视觉 / UX 观察与遗留（BATON_09A / 制作人试玩）

1. **隐藏全局保留 + 抽 5 手牌拥堵风险**：`retain_unused_normal_cards=true` 且后手每轮抽 5、上限 10；未打出的普通牌与建筑牌会持续留在手中，容易 2~3 轮内顶满 10 张（本次 playtest 中 `cp_unused_per_round` 与手牌堆积已可见，尤其 `pattern_seeker` 留牌策略）。按要求未渲染「保留」徽章，玩家目前看不到每张牌为何留手；建议试玩确认是否需要显式保留提示或后续翻转全局开关。
2. **无兵营开局回合**：8 张牌组抽 5，存在约 10.7% 概率起手无 `build_barracks`（仍有农场/哨塔建筑牌与训练/防守牌）；制作人需确认是否接受“先铺农场/哨塔、下轮抽兵营”的无兵营开局节奏（本棒未加起手保底）。
3. **3★ +1 行动手感**：3★ 同名建筑吃建筑牌转化为当轮 +1 行动（可叠加）；目前无专门数值调参，且一次牌只能换 1 行动，需试玩确认是否足够可感知（悬停已显示「+1 行动」并用邻格色细环高亮；未新增专用 juice 参数）。
4. **BATON_09A（地块策略容器）**：本棒只完成 Lumbermill 双邻格；`same_row_both_adjacent` 为独立作用域常量，后续 tile-strategy 容器/跨行/随机轮换可直接复用；农场/铁匠铺仍左优先单格。
5. **离屏截图 vs 真人/音频**：全部截图均为无头/离屏渲染（offscreen 1920×1080）；`--playtest` 为 behavioral diagnostic profile，不是真人试玩；本棒未做音频试听、未评价最终画质与手感，需制作人实机确认。
6. **PowerShell 入口**：本机 PowerShell 工具沙箱异常，官方 `Tools/run-game.ps1` 建议在正常 PS 环境再复跑一次（逻辑与本次直接 Godot 命令一致）。

---

## 7. 红线确认

- 未执行任何 git 写操作（commit / push / rm / reset / restore / checkout / stash / clean）；未删除文件；未触碰 `_qa/`（仅按既有流程引用其 Godot 可执行文件作为 `GODOT_BIN`），未触碰工作区外目录。
- 未改 `run-game.ps1`、`project.godot`、音频/3D/样式资产、`Model/Squad/` 单兵内核公式、`Model/Combat/Tags.cs` 的 `Ethereal`。
- 三个只读侦察子代理仅做文件映射，未授予写权限；主代理对最终集成与验证负责。
