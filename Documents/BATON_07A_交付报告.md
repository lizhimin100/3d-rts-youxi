# BATON_07A 交付报告：隔离对战实验室 + 有限理性行为诊断档案

> 协议：BATON_07A `WORKBENCH_BATTLE_LAB_AND_LIMITED_RATIONALITY_PLAYTEST`（MODE_C · 范围实现）
> 生成时间：2026-12-28 · 宿主 Godot 4.7.2 mono / net8.0
> 说明：本棒**未提交**（协议禁止 commit/push/rm/reset/restore/checkout/stash）；所有报告与原始追踪在 `.artifacts/07a/`。

---

## 0. Phase 0：Preflight 实测（官方入口）

> 环境说明：`Find-Godot` 的两个候选路径均不存在，故按 06PD 先例仅把既有
> `_qa/tools/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe` 设为 `GODOT_BIN`
> 启动官方入口；未读取/改写 `_qa/` 任何内容，未触碰外部仓库或用例历史目录。

| 检查 | 官方命令 | 结果（原始日志） |
|---|---|---|
| 体检 | `Tools/run-game.ps1 --check` | **exit 0**；`CHECK PASS 1253 / FAIL 0`；`[BATON_06PD] VisibleTextAudit checked=593 errors=0`；日志 `.artifacts/07a/preflight_check.log` |
| 烟测 | `Tools/run-game.ps1 --simulate --games=100` | **exit 0**；`wins=7 losses=93 draws=0 enemy_bodies=1 total_rounds=298 win_rate=0.07`；`ENGINE_SMOKE PASS100`；日志 `.artifacts/07a/preflight_sim100.log` |
| BALANCE_WARN | 同上 | **可复现**：`BALANCE_WARN 1 项超界：胜率 45~55% 实测 0.070`（另有 `BAND OBSERVATION WARN`，只读观测；未调参） |
| 遭遇表来源 | `Content/data/levels.json` | 第一章 `encounter_code` 在 `levels.json › levels[]`；`run_config.json` 只引用 `level id`。**发现既有缺口**：仅 7 个关卡有 `assembly`；W01/W02 有正式 assembly，**S02/E03（及 W03~B02 多数第一章关卡）缺 `assembly`**。既有 `战役战场.gd › _pick_level()` 遇到缺 assembly 会回退到默认关卡（既有实现缺陷，本棒不改）。实验室在 `BattleLabWorld.TryBuildArena` 里仅对缺 assembly 的关卡借用正式默认关卡 `level_asm_even_four__gnoll_press` 的 `shell_ridge_01 / layout_even_four` 作为诊断载体，并在报告每局标 `assembly_fallback=true`、`assembly_source=fallback_carrier:...`，不改正式 JSON。 |
| 工作台现状 | `addons/war_island_editor/` | 既有 7 页签（卡牌/单位与防御塔/建筑/策略/敌人与意图/状态与词条/界面文案）；本棒在末尾追加第 8 页「对战实验室」，既有 7 页结构/布局字段未重建。 |
| 既有桥接入口 | `Screens/bridge/ModelBridge.cs` | `CampaignNew / Campaign* / Blueprint* / BattleSimulate` 等；新增 `BattleLabSelfCheck`、`PlaytestRun` 两个薄桥。 |
| 既有战斗入口 | `Model/Battle/BattleSession.cs`、`Model/Squad/BattleSim.cs`、`Model/Squad/CampaignSession.cs`、`Model/Enemies/EnemyCampaign.cs` | 实验室**唯一**会话 = `CampaignSession`（内部自建 `BoardSession / EnemyRun / BattleSim / RoundResolver`）。 |

---

## 1. 修改文件清单（仅本棒改动；未回滚/覆盖进入前已有 WIP）

**新增（9）**
- `Model/Playtest/BattleLabTypes.cs`（配置/命令/公开状态快照/追踪数据结构）
- `Model/Playtest/BattleLabWorld.cs`（正式数据装载、遭遇解析、诊断竞技场构造、只读文案解析）
- `Model/Playtest/BattleLabSession.cs`（隔离会话、命令适配、公开状态、事件追踪）
- `Model/Playtest/BattleLabProfiles.cs`（4 个 behavioral diagnostic profile）
- `Model/Playtest/PlaytestRunner.cs`（诊断运行器、汇总、对照、schema 校验）
- `Model/Playtest/BattleLabChecks.cs`（纯 C# `--check` 自检 23 项）
- `Tests/sim/run_playtest.gd`（`--playtest` 官方无头入口，写 `.artifacts/07a/`）
- `addons/war_island_editor/studio/StudioBattleLabView.cs`（中文工作台第 8 页）
- `Documents/BATON_07A_交付报告.md`（本报告）

**修改（5）**
- `Screens/bridge/ModelBridge.cs`：新增 `BattleLabSelfCheck`、`PlaytestRun`（含纯 object→Variant 转换）
- `Tools/run-game.ps1`：新增 `--playtest` 模式与帮助行（保留原入口）
- `Tests/checks/check_all.gd`：新增 `_check_baton_07a()`；工作台页签契约从 7 页更新为 8 页（含 `battle_lab`），并追加实验室探针/冒烟断言
- `addons/war_island_editor/studio/StudioRoot.cs`：追加 `PageKind.Lab` / `battle_lab` 页与 `LabProbe / RunLabSmoke`；既有 7 页逻辑保留
- `Content/manifest.json`：由官方 `python Tools/gen/gen_manifest.py` 重新生成（仅路径+大小清单）

**未触碰**：正式 `Content/data/*.json` 23 个文件 SHA256 与 preflight 完全一致（见 `.artifacts/07a/preflight_data_sha256.json` 对比 0 diff）；未改 `Model/Squad/`；未读写 `_qa/` 内容；未改音频与视觉资产；未改任何玩法数值。
**进入前已有 WIP**（音频/场景/06PD 等未提交改动）保持原样未回滚。

---

## 2. 工作台能力与已知限制（MODULE_01 / 05）

**「对战实验室」页（全中文，追加第 8 页；未重建 7 页）**
- 玩家侧配置：遭遇选择（17 个第一章遭遇）、起始轮（1..12，进入 `EnemyRun.RoundIndex` 供轮次依赖被动）、种子、发射模式（观战/跳过/仅结算）、行为档案（手动 + 4 档案）；正式九格 A1..A5 / B1..B4 每格可选正式可建造建筑（来自 `blueprints.costs` 7 项）与 1/2/3 星；测试军队（正式玩家非静态兵种 + 数量 1..60 + 星级）；测试状态（正式状态表 + 层数）。
- 配置展示与边界：应用配置后展示公开状态；面板明文标注「配置绕过只发生在配置阶段：开战后 CP/行动/蓝图/卡牌/战斗/分伤/奖励全按正式规则」。
- 发射模式：`WATCH_1X`（正式 `BattleSim.Step(BattleSim.Dt)` 固定步进 + `SettleRound`）、`SKIP_BATTLE`（正式 `FastForwardCurrentBattleSettlement` 快进）、`RESOLVE_ONLY`（同一快进入口的快速结果诊断）。三模式在 `--check` 中同配置同种子比对结果/逐轮战报/命令序列完全一致。
- 直接手动玩：合法命令下拉（`build / star_up / move / swap / merge / play_card / select_target / end_planning / allocate_orbs / confirm_allocation / continue_after_reward`），可逐条执行或「结束规划并结算」。
- 档案：4 个档案可一键演练一局；四档案对比（2 局小样本）展示胜负/承伤/轮数/未用 CP/重复序列/支援/合并；查看公开状态、动作+理由追踪、失败原因/归因；固定种子重放；重置；导出人读追踪与机器追踪到 `.artifacts/07a/`。
- 自检：`StudioRoot.LabProbe()` 返回世界/遭遇/可建造建筑/兵种/状态计数；`StudioRoot.RunLabSmoke()` 用工作台视图形状创建 W01 隔离会话并执行正式结束规划命令，`--check` 断言 PASS；`VisibleTextAudit` 扫描 8 页（含实验室页）无英文残留。

**已知限制（如实列出，不臆造）**
1. **无 3D WYSIWYG 战斗预览/回放**：工作台是数据工作台，不含 3D 战场视口；`WATCH_1X` 为无头固定步进同步执行并展示完整追踪，不是动画播放。BATON_06A 的正式卡面/建筑/意图预览组件也未在工作台内重建，沿用现有正式数据与文案解析，不伪造预览。
2. **隔离实验室不接战役奖励池**：`CampaignSession` 是单场遭遇会话，没有 RunState 持久牌组/奖励三选一；胜利时结果事件为 `reward_result(status=available, source=isolated_battle_lab)`，`continue_after_reward` 只做确认并结束本局，不产生/修改持久奖励。正式奖励规则未被篡改，也不在实验中模拟。
3. **模式入口复用**：`CampaignSession` 对快进/结算只有一个权威入口 `FastForwardCurrentBattleToSettlement()`；`SKIP_BATTLE` 与 `RESOLVE_ONLY` 共用它（RESOLVE 不额外记录中间事件），`WATCH_1X` 在同一条 `BattleSim` 上按 `BattleSim.Dt` 步进后 `SettleRound()`。已用 `--check` 证明三模式结果/战报/命令序列完全一致。
4. **S02/E03 的 assembly 缺口**：如上，实验室以正式默认底壳/布局行作诊断载体并显式标记 `assembly_fallback=true`；正式战斗场景对 S02/E03 的既有回退缺陷本棒未修（不在本棒范围）。
5. **机制暴露覆盖**：默认 CLI 开局走正式空盘 + 仅初始 3 蓝图（兵营/农场/哨塔）；黑铁匠/伐木场/城镇大厅需通过工作台配置 `board.start` 才能出现。所选 W01/W02/S02/E03 也不含史莱姆/强盗/头目，故 `blacksmith_support / slime_split / reckless_cp_penalty / bloodlust` 这 4 项在这些样本中为 0（诊断如实显示 0，不是未实现）；`lumbermill_fortification` 为「伐木场支援或工事（防御塔产出）」合并观测，本轮 20 局均因防御牌立塔而命中。

---

## 3. 正式调用链（配置 → 正式会话 → 合法命令适配 → Model/BattleSim → 追踪/报告）

```
工作台 StudioBattleLabView / CLI Tools/run-game.ps1 --playtest
  └─ Tests/sim/run_playtest.gd（读 Content/data/*.json + ui.csv，不写正式数据）
       └─ ModelBridge.PlaytestRun / BattleLabSelfCheck
            └─ BattleLabWorld.Load（只读 Catalog：UnitCatalog / PlanningConfig / EnemyCatalog / StatusCatalog / LevelSet）
                 └─ BattleLabSession.TryCreate
                      ├─ 校验配置（九格建筑/星级、正式玩家兵种/数量、正式状态、起始轮）
                      ├─ 克隆 planning 字典（memory-only）写 board.start ← 配置建筑（**配置绕过，不扣 CP**）
                      ├─ BattleArena.FromDict(正式关卡行, 正式底壳/布局行[, 遭遇卡])
                      └─ new CampaignSession（正式 BoardSession / EnemyRun / BattleSim / RoundResolver）
                           ├─ ApplyRunBlueprints(初始正式蓝图)
                           ├─ BeginPlanning()（正式 5CP/抽牌/意图）
                           ├─ 注入测试军队到 Match.Army（仅第 1 轮） + 测试状态到 Player.Statuses
                           ├─ Execute(LabCommand) → 正式 API：
                           │    ExecuteBlueprintAt / PlayCardAt / ExecuteBuildingOp /
                           │    EndPlanning + BeginRound + BattleSim.Step/FastForward + SettleRound /
                           │    AllocateDump / ConfirmAllocation
                           └─ PublicState（只含玩家可见快照）+ LegalCommands（Board 同口径预览）
                 └─ ILimitedProfile.Decide(PublicState, List<LabCommand>, ProfileMemory)
                      └─ PlaytestRunner（固定种子 seed+i；每局 12 轮上限；64 命令/轮安全上限）
                           └─ 报告：raw(含 trace/events) + summary + human → .artifacts/07a/
```

**没有第二份战斗公式（可验证证据）**
- `--check` 源码扫描 `Model/Playtest/*.cs` 6 个文件：`new BattleSim(`、`new BattleSimulator(`、`BattleSession.Run(`、`RoundResolver.Settle(`、`CombatCalculator`、`SurvivorBaseDamage(`、`System.IO`、`FileAccess`、`using Godot` **各 0 处**。
- 整个 `Model/Playtest` 仅 **1 处** `new CampaignSession(`（`BattleLabSession.cs`），其余全部转发正式 `CampaignSession / BoardSession / EnemyRun / BattleSim / RoundResolver` 的公开入口。
- `Model/` 仍纯 C#（无 Godot 引用），`Screens/` 只做桥接/显示/转发。

---

## 4. 四个行为诊断档案（MODULE_03）

> 全部标注 **`behavioral diagnostic profile`**（不是真人）；均固定种子、只读 `PublicState`、只发合法命令；`uses_hidden_data=false`。`--check` 反射检查档案签名与 `PublicState` 字段类型图，无 `CampaignSession / EnemyRun / BattleSim / BoardSession / EnemyDec / UnitDef` 等活对象/隐藏数据边。

| 档案 | 名称 | 深度/候选 | 关键行为规则 |
|---|---|---|---|
| `literal_newcomer` | 字面新手 | depth=1 / 无候选上限 | 不做多轮预演；优先可见文字可理解的直接动作与首次见到的牌/建筑；不做高级搬位/合并（低于阈值宁可留 CP）；威胁强时加防御权重；分伤挑最显眼或可当场击杀；对重复前缀加小新奇惩罚；无公开依据时 `NO_PUBLIC_BASIS` / `UNUSED_CP_NO_UNDERSTANDABLE_ACTION` |
| `cautious_newcomer` | 谨慎新手 | depth=1 / 无候选上限 | 看见进攻意图优先防御/保兵；回避合并与交换、对 ≥2 费动作加惩罚；每轮最多一次防御动作、塔多不再刷塔；没有安全动作宁可留 CP |
| `pattern_seeker` | 模式探索者 | depth=1 / 候选≤6 | 认可见左右支援（移动后 `SupportAfter`）与 1+1 同名合并；见过战鼓/史莱姆/警觉后调整防御与分伤；会留有用牌到下一轮（`RETAIN_USEFUL_CARD`）；每个动作带可见模式理由 |
| `optimizer_reference` | 参考优化者 | depth=1 / 候选≤8 | 有界 1 步公开预览评分（不使用隐藏数值），输出最佳分与备选清单 `alternatives`；评分含正式预览单位/塔/支援/费用；分伤按最低 HP+格挡选击杀效率最高目标 |

**样例追踪（W01 第 0 局·种子 20261228；完整见 `.artifacts/07a/human_all_W01_g20_s20261228.md` / `raw_all_W01_g20_s20261228.json`）**

- `literal_newcomer`：`build:barracks@2`（NOVEL_VISIBLE_BUILDING）→ `select_target:attack_infantry@2`（NOVEL_VISIBLE_CARD）→ `build:watchtower@3`（NOVEL_VISIBLE_BUILDING）→ `select_target:defense_watchtower@3`（NOVEL_VISIBLE_CARD）→ `build:farm@4` → `end_planning`（PLAN_EXHAUSTED）→ `allocate_orbs:0=8`（VISIBLE_TARGET）→ `confirm_allocation` → …
- `cautious_newcomer`：`build:barracks@2`（CAUTIOUS_FIRST_PRODUCER）→ `build:watchtower@3`（CAUTIOUS_DEFENSE）→ `select_target:attack_infantry@2`（PRESERVE_TROOPS）→ `select_target:defense_watchtower@3`（CAUTIOUS_DEFENSE）→ `build:farm@4`（CAUTIOUS_FOUNDATION）→ `end_planning` → `allocate_orbs:0=8`（CAUTIOUS_FINISH_WEAKEST）→ `confirm_allocation` → …
- `pattern_seeker`：`build:barracks@10`（PATTERN_BUILD）→ `select_target:attack_infantry@10`（PATTERN_RECRUIT）→ `build:farm@2` → `move:2>9`（VISIBLE_SUPPORT_MOVE）→ `build:watchtower@2` → `select_target:defense_watchtower@2`（PATTERN_DEFENSE_CARD）→ `end_planning` → `allocate_orbs:0=8`（VISIBLE_ALERT_PATTERN）→ `confirm_allocation` → …
- `optimizer_reference`：`build:barracks@10`（SEARCH_BEST_VALUE 深度=1 候选上限=8 最佳分=152，alternatives 记录）→ `select_target:attack_infantry@10`（分 133）→ `build:farm@2`（128）→ `move:2>9`（128）→ `build:watchtower@2`（104）→ `select_target:defense_watchtower@2`（125）→ `end_planning`（PLAN_EXHAUSTED）→ `allocate_orbs:0=8`（ORBS_MAX_KILL_EFFICIENCY）→ `confirm_allocation`→ …

**隐藏状态与 `NO_PUBLIC_BASIS` 检查**：空公开状态（无手牌/无建筑/无敌人、仅 `end_planning` 合法）下 `literal_newcomer` 返回 `end_planning` 且 `reason_code=NO_PUBLIC_BASIS`；四档案同种子两次运行 trace/事件数/结果完全一致（`--check` 已跑 4×2 次）。

---

## 5. 官方诊断入口（MODULE_04）

```powershell
# 官方单一入口（兼容 PowerShell 把逗号拆成空格的调用；逗号/空格均可）
Tools/run-game.ps1 --playtest --profile=<literal_newcomer|cautious_newcomer|pattern_seeker|optimizer_reference|all> `
  --encounters=W01,W02,S02,E03 --games=20 --seed=20261228
```
- 输出：`.artifacts/07a/raw_<tag>.json`（完整逐局 trace/events/round_metrics）、`summary_<tag>.json`（meta+spec+summary+comparison+紧凑 games）、`human_<tag>.md`（人读追踪）。本轮 tag：`all_W01_g20_s20261228`、`all_W02_...`、`all_S02_...`、`all_E03_...`。
- seed 规则：局号 i 用 `seed+i`；同遭遇/局号/档案/配置严格确定；所有档案均为 behavioral diagnostic profile。
- `--check` 中含 `run_playtest.gd` 存在性与 `--playtest` 入口断言；CI 不跑 20 局 playtest（只跑 1 局 schema 校验），完整样本见下。

**报告 schema（`07a-1`）**：`meta`（profiles/encounters/games/seed/official_command/code_revision/data_revision/report_schema）→ `profiles.<name>`（`spec` / `summary` 五节：`outcome` `action_behavior` `mechanic_exposure` `failure_attribution` `exploration_cost` / `games[]` 含 trace/events/round_metrics/failure_categories/primary_failure）→ `comparison`（per-profile 行、deltas_vs_literal_newcomer、pairwise_sequence_overlap、all_profiles_converged）。无 `fun_score / human_score / balance_verdict`（schema 校验+扫描均禁止）。

---

## 6. 原始 / 汇总报告（W01 / W02 / S02 / E03，各 20 局 × 4 档案 = 80 局/遭遇）

| 遭遇 | 原始（含全部 trace/events） | 汇总 | 人读 | assembly |
|---|---|---|---|---|
| W01 | `.artifacts/07a/raw_all_W01_g20_s20261228.json` (4.27MB) | `summary_all_W01_g20_s20261228.json` | `human_all_W01_g20_s20261228.md` | 正式 `shell_ridge_01/layout_even_four/enc_t1_gnoll_sentry` |
| W02 | `.artifacts/07a/raw_all_W02_g20_s20261228.json` (4.41MB) | `summary_all_W02_g20_s20261228.json` | `human_all_W02_g20_s20261228.md` | 正式 `shell_ridge_01/layout_even_four/enc_t1_gnoll_plunderer` |
| S02 | `.artifacts/07a/raw_all_S02_g20_s20261228.json` (6.04MB) | `summary_all_S02_g20_s20261228.json` | `human_all_S02_g20_s20261228.md` | **fallback carrier**（关卡缺 assembly；实验室借用正式默认底壳/布局，报告 `assembly_fallback=true`） |
| E03 | `.artifacts/07a/raw_all_E03_g20_s20261228.json` (3.00MB) | `summary_all_E03_g20_s20261228.json` | `human_all_E03_g20_s20261228.md` | **fallback carrier**（同上） |

所有 4 个命令均 `PLAYTEST PASS ...` 且 `exit 0`；meta `data_revision=sha256:3a63b20a...0762`、`code_revision=engine=4.7.2-stable (official);project=2.0.0`。

### 6.1 对照表（胜率 / 承伤 / 剩余人口 / 轮数 / 未用 CP / 重复率；每格 20 局平均）

| 遭遇 | 档案 | 胜/负/平 | 平均承伤 | 平均剩余人口（实体） | 平均轮数 | 未用 CP/轮 | 重复序列率 |
|---|---|---|---|---|---|---|---|
| W01 | literal_newcomer | 20/0/0 | 0.0 | 9.0 | 4.0 | 0.00 | 0.0 |
| W01 | cautious_newcomer | 20/0/0 | 0.0 | 17.0 | 4.0 | 0.00 | 0.0 |
| W01 | pattern_seeker | 20/0/0 | 0.0 | 9.8 | 5.4 | 1.33 | 0.0 |
| W01 | optimizer_reference | 20/0/0 | 0.0 | 9.0 | 6.0 | 0.00 | 0.0 |
| W02 | literal_newcomer | 20/0/0 | 0.0 | 12.0 | 5.0 | 0.00 | 0.0 |
| W02 | cautious_newcomer | 20/0/0 | 0.0 | 15.0 | 4.0 | 0.25 | 0.0 |
| W02 | pattern_seeker | 0/20/0 | 45.55 | 0.0 | 4.0 | 1.25 | 0.0 |
| W02 | optimizer_reference | 20/0/0 | 0.0 | 9.0 | 7.0 | 0.00 | 0.0 |
| S02 | literal_newcomer | 0/20/0 | 36.95 | 0.0 | 4.0 | 0.00 | 0.0 |
| S02 | cautious_newcomer | 0/19/1 | 28.6 | 3.7 | 8.5 | 0.84 | 0.2706 |
| S02 | pattern_seeker | 0/20/0 | 32.8 | 0.0 | 3.0 | 0.67 | 0.3333 |
| S02 | optimizer_reference | 0/1/19 | 15.6 | 9.0 | 12.0 | 0.00 | 0.0 |
| E03 | literal_newcomer | 0/20/0 | 35.95 | 0.0 | 3.85 | 0.00 | 0.0 |
| E03 | cautious_newcomer | 0/20/0 | 30.3 | 0.0 | 3.1 | 0.00 | 0.0 |
| E03 | pattern_seeker | 0/20/0 | 34.2 | 0.0 | 3.7 | 0.73 | 0.0 |
| E03 | optimizer_reference | 0/20/0 | 34.5 | 0.0 | 5.0 | 0.00 | 0.0 |

（S02 的 `draws` 含 12 轮上限 `time_limit`：cautious 1 局 time_limit、19 负；optimizer 19 局 time_limit、1 负。`failure_attribution.primary_counts`：cautious `{PLAYER_ARMY_WIPED:12, PLAYER_CORE_DESTROYED:7, TIME_OR_ROUND_LIMIT:1}`；optimizer `{PLAYER_CORE_DESTROYED:1, TIME_OR_ROUND_LIMIT:19}`；其余见 summary。）

**分歧/收敛（comparison）**：四个遭遇的 `all_profiles_converged` 均为 **`false`**、`all_profiles_converged_rate=0.0`。pairwise `identical_round_sequence_rate` 仅 `pattern_seeker|optimizer_reference` 在 W01=0（common 108 轮）、S02=0.3333（60 轮）、E03=0.2703（74 轮）出现重合，其余组合均为 0；distinct_sequence_jaccard 最高 0.1111。**无四档案收敛到同一动作序列**。

### 6.2 失败归因（仅协议 8 类；见各 summary.failure_attribution）

- W01 / W02 全胜：`primary_counts={}`（cautious W02 有 `UNUSED_CP_NO_UNDERSTANDABLE_ACTION` 但非失败主因）。
- W02 pattern_seeker：`PLAYER_ARMY_WIPED=20`。
- S02：literal/pattern `PLAYER_ARMY_WIPED=20`；cautious `PLAYER_ARMY_WIPED=12 / PLAYER_CORE_DESTROYED=7 / TIME_OR_ROUND_LIMIT=1`；optimizer `PLAYER_CORE_DESTROYED=1 / TIME_OR_ROUND_LIMIT=19`。
- E03：全部档案 `PLAYER_ARMY_WIPED=20`。
- 覆盖到的分类：`PLAYER_ARMY_WIPED`、`PLAYER_CORE_DESTROYED`、`TIME_OR_ROUND_LIMIT`；`UNABLE_TO_DAMAGE_ENEMY` / `UNUSED_CP_NO_UNDERSTANDABLE_ACTION` / `MISSED_VISIBLE_SUPPORT` / `RULE_REJECTED_COMMAND` / `UNKNOWN` 本样本为 0 或仅作为次级条件（协议允许分类但非必须每类>0）。全部档案 `rejected_commands=0`。

### 6.3 重复动作 / 未用 CP / 探索成本

| 遭遇-档案 | 未用 CP 原因分布 | 建筑未用行动/轮 | 卡牌新奇率 | 建筑新奇率 | 移动/合并/支援次数 | novelty 额外承伤 / 人口差 / 额外轮 |
|---|---|---|---|---|---|---|
| W01-literal | PLAN_EXHAUSTED 80 | 3.5 | 0.2727 | 0.3333 | 0/0/0 | 0 / 0 / 0（无 baseline 局） |
| W01-cautious | PLAN_EXHAUSTED 80 | 2.5 | 0.25 | 0.375 | 40/0/40 | 0 / 0 / 0 |
| W01-pattern | RETAIN 88, PLAN 20 | 0.63 | 0.2128 | 0.2885 | 68/148/68 | 0 / -0.23 / 0 |
| W01-optimizer | PLAN_EXHAUSTED 120 | 0.0 | 0.2308 | 0.1765 | 160/260/100 | 0 / 0 / 0 |
| W02-literal | PLAN_EXHAUSTED 100 | 4.0 | 0.2143 | 0.2727 | 0/0/0 | 0 / -0.33 / 0 |
| W02-cautious | PLAN 60, UNUSED_CP_NO_UNDERSTANDABLE_ACTION 20 | 1.5 | 0.25 | 0.4286 | 40/0/40 | 0 / 0 / 0 |
| W02-pattern | RETAIN 80 | 0.5 | 0.2857 | 0.375 | 40/100/40 | -22.78 / -9.2 / 0 |
| W02-optimizer | PLAN_EXHAUSTED 140 | 0.0 | 0.2143 | 0.1429 | 240/340/100 | 0 / 0 / 0 |
| S02-literal | PLAN_EXHAUSTED 80 | 3.25 | 0.1818 | 0.3333 | 0/0/0 | 6.35 / -1.98 / 4.0 |
| S02-cautious | PLAN 99, UNUSED_CP... 71 | 4.24 | 0.1115 | 0.3352 | 20/0/20 | 6.15 / 1.38 / 8.5 |
| S02-pattern | RETAIN 40, PLAN 20 | 0.67 | 0.3333 | 0.4286 | 20/80/20 | 4.6 / -3.0 / 3.0 |
| S02-optimizer | PLAN_EXHAUSTED 240 | 0.0 | 0.0833 | 0.0833 | 420/640/180 | 13.85 / 4.11 / 12.0 |
| E03-literal | PLAN_EXHAUSTED 77 | 3.14 | 0.1896 | 0.3448 | 0/0/0 | 3.6 / -4.7 / 3.85 |
| E03-cautious | PLAN_EXHAUSTED 62 | 1.45 | 0.2151 | 0.4839 | 20/0/20 | 3.29 / -5.9 / 3.1 |
| E03-pattern | RETAIN 54, PLAN 20 | 0.54 | 0.2703 | 0.3571 | 34/108/34 | 3.78 / -4.26 / 3.7 |
| E03-optimizer | PLAN_EXHAUSTED 100 | 0.0 | 0.2 | 0.2 | 140/220/80 | 6.38 / -0.2 / 5.0 |

> 探索成本 = 同档案「有首次使用/新奇动作的轮」相对「常规轮/局」的差值；只读观测，**不自动改任何数值**。
> `additional_damage` 为敌方核心对玩家承伤差；`lost_population` 为玩家单兵损失差；`extra_rounds` 仅在两方局/轮都存在时计算（否则 0 且 `extra_rounds_baseline_available=false`）。

### 6.4 机制暴露（games observed / 20；`0` = 本样本未触发）

| 遭遇 | 档案 | farm_support | blacksmith_support | lumbermill_fortification | merge | alert | drummer_ordering | slime_split | reckless_cp_penalty | summon | bloodlust |
|---|---|---|---|---|---|---|---|---|---|---|---|
| W01 | literal | 20 | 0 | 20 | 0 | 20 | 0 | 0 | 0 | 0 | 0 |
| W01 | cautious | 20 | 0 | 20 | 0 | 20 | 0 | 0 | 0 | 0 | 0 |
| W01 | pattern | 20 | 0 | 20 | 20 | 20 | 0 | 0 | 0 | 0 | 0 |
| W01 | optimizer | 20 | 0 | 20 | 20 | 20 | 0 | 0 | 0 | 0 | 0 |
| W02 | literal | 20 | 0 | 20 | 0 | 0 | 0 | 0 | 0 | 0 | 0 |
| W02 | cautious | 20 | 0 | 20 | 0 | 0 | 0 | 0 | 0 | 0 | 0 |
| W02 | pattern | 20 | 0 | 20 | 20 | 0 | 0 | 0 | 0 | 0 | 0 |
| W02 | optimizer | 0 | 0 | 20 | 20 | 0 | 0 | 0 | 0 | 0 | 0 |
| S02 | literal | 20 | 0 | 20 | 0 | 20 | 20 | 0 | 0 | 0 | 0 |
| S02 | cautious | 4 | 0 | 20 | 0 | 12 | 20 | 0 | 0 | 0 | 0 |
| S02 | pattern | 20 | 0 | 20 | 20 | 0 | 20 | 0 | 0 | 0 | 0 |
| S02 | optimizer | 20 | 0 | 20 | 20 | 20 | 20 | 0 | 0 | 0 | 0 |
| E03 | literal | 20 | 0 | 20 | 0 | 0 | 0 | 0 | 0 | 20 | 0 |
| E03 | cautious | 0 | 0 | 20 | 0 | 0 | 0 | 0 | 0 | 20 | 0 |
| E03 | pattern | 20 | 0 | 20 | 20 | 0 | 0 | 0 | 0 | 20 | 0 |
| E03 | optimizer | 20 | 0 | 20 | 20 | 0 | 0 | 0 | 0 | 20 | 0 |

（S02 全部 80 局观测到 `drummer_ordering`；E03 全部 80 局观测到 `summon`；`blacksmith_support / slime_split / reckless_cp_penalty / bloodlust` 为 0 的原因见 §2 限制 5。）

---

## 7. 验证输出（最终）

### 7.1 `Tools/run-game.ps1 --check`（exit 0）
- **`CHECK PASS 1260 / FAIL 0`**（日志 `.artifacts/07a/final_check.log`；原始 1253 → +7 条工作台/07A 断言）
- `[BATON_06PD] VisibleTextAudit checked=593 errors=0`（未变化）
- `BATON_07A 隔离实验室 / 命令适配 / 四档案 / 报告 schema（23 项）` 全 OK；覆盖：隔离/配置校验/不扣 CP、非法配置拒绝、起始轮选择、非法命令拒绝+零副作用、WATCH/SKIP/RESOLVE 同结果路径、四档案固定种子复现、隐藏状态反射边界、NO_PUBLIC_BASIS、报告 schema、无单值评分键、正式数据指纹不变、无第二份战斗公式扫描、唯一 `new CampaignSession` 口、`--playtest` 入口存在。
- 工作台：8 页签遍历 `PASS steps=37 tabs=8`；`SubTabKeys = cards,...,general,battle_lab`；实验室探针 `PASS world=True encounters=17 buildings=7 units=12 statuses=26`；`RunLabSmoke PASS session=isolated events=11 trace=1`。
- **过程记录（诚实披露）**：最终 check 过程中有一次**既有**随机种子源检查偶发失败：`种子源：交互局连续 500 次取熵互不相同（unique=499 / dup=1 / 越界=0）`（与本棒代码无关的偶发碰撞）；未改该检查，立即原样重跑官方 `--check` 通过（`CHECK PASS 1260 / FAIL 0`）。最终日志取最后通过的一次。

### 7.2 `Tools/run-game.ps1 --simulate --games=100`（exit 0）
- `SIM {"arena":"level_asm_even_four__gnoll_press", ... "games":100,"wins":7,"losses":93,"draws":0,"win_rate":0.07,"total_rounds":298,"total_enemy_bodies_killed":..., "ok":true}`；完整原始日志 `.artifacts/07a/final_sim100.log`。
- `ENGINE_SMOKE PASS100`；`BALANCE_WARN 1 项超界：胜率 45~55% 实测 0.070`（与 preflight 完全一致，未调任何数值；`BAND OBSERVATION WARN` 同样保留）。
- 未改任何正式 `Content/data/*.json` 数值（23 个文件 SHA256 preflight vs 最终：**0 改动**）。

---

## 8. Git / 红线确认

- **未执行**：`git rm` / `git commit` / `git push` / `git reset` / `git restore` / `git checkout` / `git stash` / 工作区清理 / 删除未批准文件 / 覆盖 WIP；`git log` 最后一条仍为 `0b47fde feat: 同步卡牌关键词提示、音画重构与营地回归改动`（未产生新提交）。
- **未读写/修改 `_qa/` 内容**：仅按既有入口需要把已存在的 `_qa/tools/.../Godot...console.exe` 作为 `GODOT_BIN` 启动官方脚本（本机无其它 Godot 候选路径，与 06PD 先例一致）；未触碰 `_qa/` 其它文件。
- **未检查外部仓库/历史目录**。
- **未改玩家/敌人数值**：`Content/data/*.json` 23 文件 SHA256 0 diff；未改制作人已提交的 8 处敌人刷怪数量；未改任何卡/建筑/单位/敌人/CP/抽牌/费用/血量/攻击/护甲/人口/速度/间隔/射程/生成值。
- **未改音频资产**（未触碰 `Content/audio/**`）与视觉资产/渲染质量（未触碰 `Content/ui/**`、场景美术、`project.godot`）。
- **未派生子代理**（全程单一执行链串行）。
- **测试产物**全部写入 `.artifacts/07a/`；正式运行存档未触碰（实验室全内存隔离，`App.test_mode` 存档隔离保持）。
- **边界说明**：新增第 8 工作台页需要同步更新 `Tests/checks/check_all.gd` 既有「七页签」契约断言为 8 页（`tabs=8` + id 串追加 `battle_lab`），并新增 07A 专项检查；未放宽其它既有断言。

---

## 9. 留给下一轮的待办/观察（不阻塞本棒）

1. **S02/E03 等第一章关卡缺 `assembly`**：正式战斗场景 `_pick_level()` 会静默回退默认关卡；建议制作人补 `assembly` 或在 `levels.json` 走正式默认 carrier 规则。本棒只在实验室显式 fallback 并标记，未修正式场景。
2. **奖励池接入**：隔离实验室当前只对胜利做 `reward_result` 确认，不接 `RunState` 奖励流程；如需要完整奖励诊断，需另开任务把单场会话接到正式 RunState/RewardPool（不复制奖励表）。
3. **机制样本**：若要观测 `blacksmith_support / slime_split / reckless_cp_penalty / bloodlust`，可在工作台配置 `board.start` 带铁匠铺/伐木场，或运行 S03/E01/S01 等含对应敌人的遭遇（实验室 fallback 已有数据；本棒按协议只交 W01/W02/S02/E03 样本）。
4. **工作台 3D 预览**：BATON_06A 未完成的 WYSIWYG 预览路径未伪造；当前实验室用公开状态文本 + 追踪 + 摘要，待 06A 完成后再接正式预览组件。
