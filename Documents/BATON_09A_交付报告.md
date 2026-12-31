# BATON_09A 交付报告

> 棒次：`BATON_09A :: TILE_STRATEGY_CONTAINER_LUMBERMILL_AND_SELECTION`  
> 项目：原岛崛起 / WAR_ISLAND（Godot 4.7.2 Mono + 纯 C# 规则内核）  
> 执行模式：MODE C（限定范围实现）+ MODE D（官方验证）；内部按 P1 → P5 严格串行  
> 官方入口：全部验证命令均通过 `Tools/run-game.ps1` 执行，并设置进程级 `GODOT_BIN`（`-ExecutionPolicy Bypass`）  
> **GIT 纪律声明：全程零 `git commit` / `push` / `rm` / `reset` / `restore` / `checkout` / `stash` / `clean` 及其它任何 git 写操作；零删除文件；未触碰 `_qa/` 内容修改与外部目录；回滚只使用棒内自建备份 `.artifacts/09a/backup/` 做字节级恢复并核验 SHA256。**

---

## 0. 一句话结论

P1–P5 全部落地并实测通过：官方 `--check` 退出码 **0**、`CHECK PASS 1271 / FAIL 0`、`[BATON_06PD] VisibleTextAudit checked=609 errors=0`、整轮 **`SCRIPT ERROR` = 0**；`--simulate --games=100` 退出码 **0**、`ENGINE_SMOKE PASS`（胜率 14.0% 触发既有 BAND 观测预警，按要求未调任何数值）；5 张 BATON_09A 离屏验收图与 4 张相关旧图全部 `SHOT PASS`、1920×1080；playtest 规定原命令（含 `|` 分隔多遭遇）与 4 个单遭遇同种子 20 局运行全部 `PLAYTEST PASS`、退出码 0。两条反向验证均验证「故意改坏 → `--check` 判红（退出码 1）→ 恢复原字节且 SHA256 一致」。

---

## 1. MODE D 官方验证结果汇总

| 验证项 | 官方命令（`Tools/run-game.ps1`，进程级 `GODOT_BIN`） | 退出码 | 关键实测输出 / 判据 | 归档位置 |
|---|---|---|---|---|
| 无窗口体检 | `--check` | 0 | `CHECK PASS 1271 / FAIL 0`；`[BATON_06PD] VisibleTextAudit checked=609 errors=0`；`SCRIPT ERROR`=0，`Parse Error`=0 | 原始日志 `.artifacts/logs/godot_20261230_223823_772_931c76.out.log`；本机 pre-09A 基线为 `CHECK PASS 1258 / FAIL 0`（`godot_20261230_204005_006_c6dbea.out.log`），净增 13 条顶层断言 |
| 单兵烟测 | `--simulate --games=100 --out=res://.artifacts/09a/sim_100.json` | 0 | `ENGINE_SMOKE PASS`（100 局完整执行：0 异常 / 0 卡死 / 0 残留重叠）；胜/负/平 = 14/86/0，胜率 14.0%，平均轮数 3.1（总 307 轮）；`BAND OBSERVATION WARN`：胜率 0.14 超 0.45–0.55 带（既有平衡观测，非工程冒烟失败；未调参） | `.artifacts/09a/sim_100.json`、`.artifacts/09a/official_simulate.log` |
| 离屏截图（新 5 张正式复验 + 4 张旧图） | `--shot <fixture> .artifacts/09a/shots/<fixture>.png`（默认 `--shot-res=1920x1080`） | 全部 0 | 9/9 `SHOT PASS`，PNG 头实测全部 1920×1080 | 见 §1.1 表；汇总 `.artifacts/09a/official_shots.json` |
| 诊断 playtest（规定原命令） | `--playtest --profile=all "--encounters=W01\|W02\|S02\|E03" --games=20 --seed=20261228` | 0 | `PLAYTEST PASS profile=all encounters=W01,W02,S02,E03 games=20 seed=20261228` | `.artifacts/09a/` 下 `raw_all_W01_W02_S02_E03_g20_s20261228.json` / `summary_...json` / `human_...md` |
| 诊断 playtest（逐遭遇单跑，对齐 08A 同种子口径） | 对 `W01`、`W02`、`S02`、`E03` 各跑一次 `--playtest --profile=all --encounters=<ENC> --games=20 --seed=20261228` | 全部 0（4/4） | 4/4 `PLAYTEST PASS`；4×4 共 16 格、每格 20 局 seed 与 08A 基线逐格完全一致 | `.artifacts/09a/` 下 `summary_all_<ENC>_g20_s20261228.json` 等；对比 JSON `.artifacts/09a/playtest_08_vs_09_comparison.json` |

### 1.1 `--shot` 截图明细（原生 1920×1080）

| fixture | 退出码 | 结果 | PNG 实测尺寸 | 产物路径 |
|---|---|---|---|---|
| baton09a_starter_hand_lumber | 0 | SHOT PASS | 1920×1080 | .artifacts/09a/shots/baton09a_starter_hand_lumber.png |
| baton09a_lumber_self_and_sides | 0 | SHOT PASS | 1920×1080 | .artifacts/09a/shots/baton09a_lumber_self_and_sides.png |
| baton09a_tile_icon_grid | 0 | SHOT PASS | 1920×1080 | .artifacts/09a/shots/baton09a_tile_icon_grid.png |
| baton09a_unified_selection | 0 | SHOT PASS | 1920×1080 | .artifacts/09a/shots/baton09a_unified_selection.png |
| baton09a_active_hotspot_overlap | 0 | SHOT PASS | 1920×1080 | .artifacts/09a/shots/baton09a_active_hotspot_overlap.png |
| baton08_unified_hand（旧配方复验/同步更新） | 0 | SHOT PASS | 1920×1080 | .artifacts/09a/shots/baton08_unified_hand.png |
| baton08_lumbermill_dual_support（旧配方复验/同步更新） | 0 | SHOT PASS | 1920×1080 | .artifacts/09a/shots/baton08_lumbermill_dual_support.png |
| reforge05b_lumber_fortify（旧配方复验/同步更新） | 0 | SHOT PASS | 1920×1080 | .artifacts/09a/shots/reforge05b_lumber_fortify.png |
| reforge05b_lumber_move_away（旧配方复验/同步更新） | 0 | SHOT PASS | 1920×1080 | .artifacts/09a/shots/reforge05b_lumber_move_away.png |

**额外说明**：
- 地形自定义着色器在离屏 Dummy 渲染下不画地表底色（既有渲染环境限制），棋盘、建筑模型、图标墙、准星、地面几何高亮与 HUD 均正常绘制。
- 我逐张目视检视了 5 张 `baton09a_*` 图：伐木自身+左右（含非产能铁匠铺）均挂【工事】图标与产出预览；空地块保留图标；多实例时 4×2 墙前 7 图标 + 第 8 槽青色 `+N`；统一选择同屏可见金框、绿色虚线移动框、蓝色双向交换箭头、金色汇聚合并箭头+目标星+红警示框、青色准星与重叠热点；点击准星后底部出现「已发动主动策略」反馈且伐木原地未动。

---

## 2. 验收契约 A1–A10 与逆向保护 R1–R5 逐条核对

| 契约 | 状态 | 实测证据（测试入口 / 关键实测值） |
|---|---|---|
| [A1] 初始牌组 8 张、哨塔退出营地建造牌与宝箱三选一 | 通过 | `Baton09aChecks.A1`：牌组 `size=8` = `build_barracks×2(2CP) + build_farm×1 + build_lumber_mill×1 + attack_infantry×2 + defense_watchtower×1 + general_war_cry×1`（`build_watchtower` 计数=0）；`build_watchtower` `camp_active=false, count=0`，现役营地建造牌 6 张、宝箱候选 6 张；40 场真实 RunState 宝箱三选一（120 次候选）出现哨塔 0 次。`CardPool`/`RunState` 共用同一候选池。定义保留（未删文件、未删塔单位/模型/技能） |
| [A2] 伐木（1CP）给自身+左+右【工事】，非产能可执行，空格显示但拒牌 | 通过 | `A2`：【伐木】`label=伐木`、`target_scope=self_and_same_row_both_adjacent`、无 `target_capability` 限制；覆盖格 `targets=[7,8,9]`，农场/铁匠铺/城镇大厅均可执行【工事】（截图另证 `support` 铁匠铺与 `defense` 哨塔邻居）；空格显示策略但直接打出防守被拒（`emptyRej=True`）；伐木自执有效；悬停 `[伐木]`/`[工事]` 各只出现 1 次（`lumber_tag=1 fortify_tag=1`） |
| [A3] 重叠伐木取最高档不累加，塔星级=执行建筑星级 | 通过 | `A3`：1★ 与 3★ 伐木重叠覆盖格授予 `granted=3`（非 4），由 2★ 农场执行产 3 座 2★ 塔（`towers=3 star=2 actA2=0`）；05B Q07 3★ 伐木覆盖自身与 2★ 兵营分别可立 3★/2★ 塔 |
| [A4] 地块策略在建筑移动/交换/合并/升星后留在原格、空格可见、新建筑进驻立即生效 | 通过 | `A4` 六项全 True（`init/move/in/swap/star/merge`）；运行时 `--check` 与截图 `baton09a_tile_icon_grid` 实测兵营移出后原格 `t2=2` 实例仍在且 `empty=1 vis=1`，进驻新格后实例数不变 |
| [A5] 地块策略无上限，数值加算，同名独立实例，UI 4×2 与 `+N` | 通过 | `A5`：单格 10 实例并存、视图 10 条；同名数值加算 `4+9×2=22`；次数独立扣减；运行时图标墙实测 9 实例时 `cols=4 max_rows=2 slots=8 icons=7 overflow=1 overflow_text=+2 slot8=+2`（`g8` 尺寸 94×46px） |
| [A6] 轮数在下一轮 `BeginPlanning` 递减，战斗中仍可见 | 通过 | `A6`：打出轮算第 1 轮，1 轮策略在 R2 `BeginPlanning` 失效、2 轮在 R3 `BeginPlanning` 失效；`EndPlanning` 不减、`executing` 战斗阶段仍可见（`r1/end1/r2/end2/r3/execVis/nextGone` 全 True）；常驻实例不过期；`BeginPlanning` 顺序为「①扣轮清到期 → ②09B 移动/旋转空钩子槽 → ③重置本轮计数并重算合并策略」 |
| [A7] 次数只在真实触发结算时扣减，回响 2 次正式征募扣 2 次 | 通过 | `A7`：预览/移动/交换/升星/工事均不扣征募次数；回响 2 遍产出扣 2 次（3→1），再正常征募 1 次耗尽移除；`UsesRemaining=1` 遇回响仅第 1 遍触发（`p0Ext=2 p1Ext=0 left=0`）；纯产塔遍不触发也不扣纯征募追加实例次数 |
| [A8] `FormalRecruitsThisRound` 首征顺序语义与无追溯 | 通过 | `A8`：回响第 1 遍吃首征加成（`+3` → 7），第 2 遍不吃（4），本轮正式征募计数=2 后不再就绪，下轮 `BeginPlanning` 重置恢复；本轮已正式征募后才新建首征被动建筑不追溯触发，R2 恢复。`FormalFortifiesThisRound` 同步维护 |
| [A9] 全部新 `TriggerBus` 作用域可用 | 通过 | `A9`：`self_only` / `same_row_both_adjacent` / `self_and_same_row_both_adjacent` / `same_row_leftmost` / `same_row_rightmost` / `same_row_all` / `cross_neighbors`（错位跨行直接邻居）/ `targeted_tile` 全部单测通过；全部新作用域写入 `PlanningConfig` 后 `Validate` 0 错误 |
| [A10] 统一选择（点选/拖拽/右键或棋盘外取消/0 行动可查看/重叠热点无模态） | 通过 | `--check` 运行时真输入（`_push_motion`/`_push_button` 成对事件）与 `--shot` 双验证：① 左键点选同时出 `move`/`swap`/`active=9`/`overlap=8`/`hot=9` 及地面金框/虚线/箭头/准星；② 点重叠格准星执行主动（扣 1 行动、不移动、零模态 `modal=0`）；③ 无图标墙空格准星回归测试（`hr10` 在 `(1336,487)` 非 `(0,0)`，点击授予实例不移建筑）；④ 0 行动建筑可选中查看（`act=0`、保留查看金框 `gold=1`、动作高亮层 `on=0`、移动/交换/合并/主动全 0）；⑤ 右键与点击棋盘外 `(24,520)` 均 `sel=0` |
| [R1] 农场与铁匠铺仍为左优先单格 `same_row_adjacent` | 通过 | `R1` 通过：`grain_supply` 作用域 `same_row_adjacent`、`target_capability=recruit`；`blacksmith_forge` 为 `same_row_adjacent`、`target_capability=troops` |
| [R2] 战场防御塔 100% 真实生成、0 人口、只剩塔不早判结束、不吃兵用增益、统一「固守单位」身份 | 通过 | `R2`：4 类防御塔 `is_tower/static`、`pop_weight` 全 0、`UnitCategory.Guard`（标签 `固守单位`）；2 塔 100% 生成 2 真实塔实体，双方只剩塔（0 人口）推进到 5.05s 不结束；塔不吃铁匠铺兵用装备（既有 G72x 检查同步全绿） |
| [R3] 08A 契约完整（5CP、抽 5、三态建筑牌、循环进弃牌堆、`VisibleTextAudit` 0 违规） | 通过 | `R3` 通过；官方 `--check` 中 `VisibleTextAudit checked=609 errors=0`（无花括号占位符/力量/敏捷泄漏） |
| [R4] `Model/` 零 Godot 引用；`Model/Playtest` 单一 `new CampaignSession`、无重复战斗公式 | 通过 | 111 个 `Model/*.cs` 扫描 `using Godot` = 0、`Godot.` API 引用 = 0；本次新增/修改的核心文件 `res://` = 0（少数旧自检/目录中的历史字面量 `res://` 与本次无关）；`Model/Playtest` 全目录 `new CampaignSession(` 仅 1 处（`BattleLabSession.cs`）；`LegalCommands` 的产兵/塔预览直接调用 `BoardSession.PreviewProduction` 真产线预览，无重推公式 |
| [R5] 未改单位/敌人数值、音频、3D 资产、格子尺寸、渲染质量 | 通过 | 以棒前全仓 SHA256 快照（`.artifacts/09a/pre_09a_hashes.json`）逐文件比对：`Content/data/units.json`、`combat.json`、`enemies.json`、`levels.json`、`battle.json` 及 `Content/i18n/legacy_budget.json` **哈希 100% 未变**；`Content/audio/`、`Content/art/模型/`、`美术/` 变更文件数 = **0**；格子尺寸与渲染配置零改动 |

---

## 3. P1–P5 实施明细

- **P1（数据/文案/牌池）**：`planning.json` 初始牌组改 8 张（伐木×1 替哨塔），`build_watchtower` 标 `camp_active=false, count=0`（定义保留供显式夹具/调试授予使用）；`lumber_fortify` 更名「伐木」、`target_scope=self_and_same_row_both_adjacent`、移除 `producer` 限制；`CardPool.cs` 新增 `CampActive` / `IsCampActiveBuildCard` / `CategoryCampRetired` / `ChestCandidateIds`，`RunState.BuildingCardPool()` 统一委托 `CardPool.BuildCardCandidates`，宝箱三选一与初始牌组彻底不含哨塔建造牌。`ui.csv` 更新伐木/工事/固守单位/图标墙与选择提示文案，本棒新增/修改文案经 `VisibleTextAudit` 验证零花括号占位符、零力量/敏捷。
- **P2（持久容器 + 触发总线 + 计数与主动行动）**：新增 `Model/Board/TileStrategyContainer.cs`（`TileStrategyInstance` / `TileStrategyView` / 容器：无上限、同名独立实例、`TurnsRemaining`/`UsesRemaining`、纯只读回合递减 `TickTurnsAtPlanningStart`）；`TriggerBus` 全链路（`Evaluate`/`Links`/`Contribution`/`ScopeCells`/`ResolveTargets`）统一合并「建筑绑定 + 地块绑定」，新增全部 D4 作用域与 `FirstPerRound` 过滤、`enabledTileInstanceIds` 局部模拟次数表（预览绝不改真账）；`BoardSession` 接入 `FormalRecruitsThisRound` / `FormalFortifiesThisRound`、`PlayActivate` 在扣 CP 成功后才落盘次数扣减与本轮正式计数（失败零副作用）、`GetValidActiveTargets`/`ExecuteBuildingActive`/`GetSelectionTargets`/`TileStrategyViews`/`PreviewCommandRows`；`CampaignSession` 补齐 D4/D5 转发与 `TileInfo` 扩展；`ModelBridge` 暴露全部桥接接口（含仅供测试会话内存使用的 `CampaignDebug*` 钩子，不写正式 JSON）。
- **P3（桥/HUD/选择/图标墙）**：新增 `Screens/world/battle/TileStrategyGrid.gd` 与同名 `.tscn`（4×2、第 8 槽 `+N`、次数/轮数角标、首征就绪圆点、`mouse_filter=IGNORE`）与 `ActiveStrategyHotspot.gd` 与同名 `.tscn`（准星十字+圆环、重叠格金角标、`pressed` 信号走具名方法）；`战役棋盘.gd` 地面选择层一次画出 5 类形状高亮（金实框/虚线框/双向箭头/汇聚箭头+星+警示框/青色准星）；`规划棋盘场景.gd` 与 `战役战场.gd` 接通选中态、准星与图标墙定位、悬停「产出在前 + 完整策略列表（含剩余轮数/次数）」，右键取消同时清选中、详情锁与悬停链；全程 `modal=0`。
  - 本阶段**靠真实交互测试与截图实抓并修好的 3 个真 bug**（均补了回归断言）：
    1. 空格无图标墙时，`_position_tile_overlays` 因 `g.visible==false` 提前 `continue` 导致准星热点漏摆位停在 `(0,0)` → 拆分为独立双循环并把图标/热点层移到 `canvas` 最上层，新增 `--check` ③b 空格准星回归测试。
    2. 右键取消只清选中未清 `_inspector_locked`/悬停链，导致后续悬停新格被锁挡 → `_clear_building_selection` 同步解锁详情并 `_close_tooltips(true)`。
    3. 伐木自身悬停摘要/标签被覆盖重写、Esc 优先级盖住详情解锁、0 行动时 `on` 标志混淆选中框与行动层 → 恢复关键词 `tags` 契约、Esc 详情锁优先、`on` 明确表示行动高亮开关（`gold` 为查看选中框）。
- **P4（BattleLab 与 Studio 同步）**：`BattleLab` 初始牌组直接来自正式 `MakeDeck()`（伐木替哨塔）；`PublicState` 新增纯基础类型 `PublicTileStrategy` 列表（`TileStrategies`）与 `FormalRecruitsThisRound`/`FormalFortifiesThisRound`（同步加入 `StateToDict` 和 `AllowedPublicTypes` 白名单，隐藏状态边界检查通过）；`LegalCommands` 的 `SelectTarget` 预期产兵/产塔改为读取 `BoardSession.PreviewProduction` 真预览（2★ 伐木覆盖铁匠铺时命令塔数为 2）；`BattleLabChecks` 新增 2 条 `[09A][P4]` 断言并入 `BattleLabSelfCheck`。Studio 作用域下拉扩至 13 项、`StudioZh` 中文标签同步、`same_row_adjacent` 仍必填合法 `target_capability`，其余支持能力的作用域允许留空（不按能力筛），保留已有 `target_capability` 不强行改写；基于既有 `JNode` 原地字段修改保留 `camp_active` / `active_actions` / `first_per_round` 等未知字段，8 个标签页、`StudioWiring` 具名方法不变，13 个 Studio `.cs` 文件 lambda `Connect` 信号 = 0。
- **P5（自检、配方、清单、反向验证与官方验收）**：新增 `Model/Battle/Baton09aChecks.cs`（23 项模型断言，覆盖 A1–A9 与 D4/R1–R4）并在 `ModelBridge.Baton09aSelfCheck` / `check_all.gd` 注册；`check_all.gd` 新增运行时真输入测试 `_check_baton09a_runtime`；迁移受新规则影响的旧断言（`BlueprintChecks`、`CampReforge05/06/06b`、`UnifiedStrategyChecks`、`check_all.gd`）；`screens.json` 新增 5 条、更新 3 条相关旧配方（全部点击/拖拽/悬停配断言）；`Tests/sim/run_playtest.gd` 输出目录改至 `.artifacts/09a/`、支持 `|` 分隔遭遇并清洗文件名中的 `|`；`ModelBridge.PlaytestRun` 支持按 `|` 拆分遭遇；`Content/manifest.json` 由官方 `python Tools/gen/gen_manifest.py` 生成；完成两条独立反向验证与全部 MODE D 命令。

---

## 4. JSON / 数据差异摘要

### 4.1 `Content/data/planning.json`

| 位置 | 字段 | 改前 | 改后 |
|---|---|---|---|
| `deck.note` | 说明文本 | BATON_08 哨塔×1 初始牌组说明 | BATON_09A 伐木×1 初始牌组说明（结构字段 `deck.size` 等未动） |
| `cards[id=build_lumber_mill]` | `count` | 0 | **1**（1CP 未变，`lifecycle=normal` 未变） |
| `cards[id=build_lumber_mill]` | `note` | 旧三态说明 | 09A 初始牌组接替说明（纯 note） |
| `cards[id=build_watchtower]` | `camp_active` | （缺省=true） | **`false`**（新增字段） |
| `cards[id=build_watchtower]` | `count` | 1 | **0**（不进初始牌组；`cost_cp=1`、定义、`icon_path` 等保留） |
| `cards[id=build_watchtower]` | `note` | 旧说明 | 退役说明（保留供显式夹具调用） |
| `tile_strategies.entries[id=lumber_fortify]` | `label` | 木料工事 | **伐木** |
| `tile_strategies.entries[id=lumber_fortify]` | `target_scope` | `same_row_both_adjacent` | **`self_and_same_row_both_adjacent`** |
| `tile_strategies.entries[id=lumber_fortify]` | `target_capability` | `producer` | **移除该字段（空 = 不限能力）** |
| `tile_strategies.entries[id=lumber_fortify]` | `note` | 双邻产能说明 | 09A 自身+左右、不限能力、空格指示说明 |
| `buildings[id=lumber_mill].strategies_note` | 说明文本 | 旧双邻产能说明 | 09A 伐木说明（建筑 `strategies`/`kind`/数值未改） |

未新增木材/伐木货币字段，未改 `hand`（保持 08A 全局保留 + 抽 5）、`board.start`（仍空盘）与其它任何卡牌费用/数值。

### 4.2 `Content/i18n/ui.csv`

- 总行数：1947 → **1966**（UTF-8 无 BOM、LF、无重复 key；`.translation` 二进制由 Godot `--import` 同步重导）。
- 新增 19 个 key：`battle.building.active_done`、`battle.selection.active_hint`、`battle.selection.active_tip`、`tile.dur.permanent`、`tile.dur.pre`、`tile.dur.unlimited`、`tile.empty_fortify_note`、`tile.production.fortify`、`tile.production.none`、`tile.production.recruit`、`tile.production.towers`、`tile.production.troops`、`tile.ready_mark`、`tile.unit.turn`、`tile.unit.use`、`tooltip.tile.production_title`、`tooltip.tile.strategy_list_title`、`unit.category.guard`、`unit.category.offense`。
- 修改 8 个 key：`building.lumber_mill.desc`、`building.lumber_mill.tip`、`building.watchtower.tip`、`card.build_lumber_mill.tip`、`kw_fortify`、`strategy.fortify.desc`、`strategy.lumber_fortify`、`strategy.lumber_fortify.desc`（伐木名称改「伐木」、伐木/工事说明改覆盖与次数规则、伐木 tip/desc、哨塔 tip、伐木建造牌 tip、工事关键词与「固守单位」表述对齐）。
- `VisibleTextAudit checked=609 errors=0` 通过。

### 4.3 `Content/data/screens.json`

- 配方总数：253 → **258**（删除 0 条；制表符缩进、LF、无 BOM 与原格式字节级一致，仅增量写入）。
- 新增 5 条：`baton09a_starter_hand_lumber`、`baton09a_lumber_self_and_sides`、`baton09a_tile_icon_grid`、`baton09a_unified_selection`、`baton09a_active_hotspot_overlap`。
- 更新 3 条相关旧配方：
  - `baton08_lumbermill_dual_support`：补断言自身格也有 `[工事]`（`tile_views_probe` 含 `t8:lumber_fortify,fortify`）。
  - `reforge05b_lumber_fortify` / `reforge05b_lumber_move_away`：这两条 05B 时期配方自 08A 改为「建筑牌真实花 CP」起就**旧欠费失效**（`debug_apply_transition_camp` 已花 4CP 只剩 1CP，再出 1CP 伐木后变 0CP，打不出 1CP 防守牌导致 `production_probe=none`；不在 08A 复跑的 10 条配方内）。本棒按真实费用修正 CP 序列（补测试 CP 至 21 → 出伐木 20 → 出防守 19，移动建筑不花 CP），并升级为更严格的 09A 断言（自身【工事】、悬停去重 `lumber_tag=1 fortify_tag=1`、移走后 `t3:recruit|t5:` 证明原格失去【工事】、新左邻非产能哨塔能预览 3★伐木授予的 3 座 1★塔后取消）。两条实测均已 `SHOT PASS`。
- 新增 `shot_runner.gd` 步骤 `tile_click` 与 `hotspot_click`（均发真实鼠标成对事件且强制 `expect_state`），并在 `check_all.gd` `_check_screens` 中加了「没配断言即 FAIL」的契约检查。

### 4.4 `Content/manifest.json`

- 官方 `python Tools/gen/gen_manifest.py` 生成，共 **752** 个文件（含本棒新增源码/场景及其 `.uid`、官方 `--import` 生成的既有无 `.uid` C# 脚本 `.uid` 同步入册；LF 字节数口径）。未手改清单。

---

## 5. 文件清单（相对仓库根目录）

**棒前基线口径**：基于棒前全仓快照 `.artifacts/09a/pre_09a_hashes.json`（排除 `.git/.godot/.artifacts/_qa/bin/obj/.test_profile/.workbuddy`）逐文件 SHA256 比对；**删除文件 = 0**。完整机器可读列表见 `.artifacts/09a/changed_files.json`。

### 5.1 逻辑源码 / 场景 / 数据 / 测试改动（6 新增 + 29 修改）

**新增（6）**：
- `Model/Battle/Baton09aChecks.cs`
- `Model/Board/TileStrategyContainer.cs`
- `Screens/world/battle/ActiveStrategyHotspot.gd`
- `Screens/world/battle/ActiveStrategyHotspot.tscn`
- `Screens/world/battle/TileStrategyGrid.gd`
- `Screens/world/battle/TileStrategyGrid.tscn`

**修改（29）**：
- `Content/data/planning.json`
- `Content/data/screens.json`
- `Content/i18n/ui.csv`
- `Content/manifest.json`
- `Model/Battle/BlueprintChecks.cs`
- `Model/Battle/CampReforge05bChecks.cs`
- `Model/Battle/CampReforge06Checks.cs`
- `Model/Battle/CampReforge06bChecks.cs`
- `Model/Battle/UnifiedStrategyChecks.cs`
- `Model/Board/BoardSession.cs`
- `Model/Mechanics/TriggerBus.cs`
- `Model/Planning/PlanningConfig.cs`
- `Model/Playtest/BattleLabChecks.cs`
- `Model/Playtest/BattleLabSession.cs`
- `Model/Playtest/BattleLabTypes.cs`
- `Model/Run/CardPool.cs`
- `Model/Run/RunState.cs`
- `Model/Squad/CampaignSession.cs`
- `Screens/bridge/ModelBridge.cs`
- `Screens/hud/战役HUD.gd`
- `Screens/world/battle/战役战场.gd`
- `Screens/world/battle/战役棋盘.gd`
- `Screens/world/battle/规划棋盘场景.gd`
- `Tests/checks/check_all.gd`
- `Tests/checks/shot_runner.gd`
- `Tests/sim/run_playtest.gd`
- `addons/war_island_editor/studio/StudioModel.cs`
- `addons/war_island_editor/studio/StudioPages.cs`
- `addons/war_island_editor/studio/StudioZh.cs`

### 5.2 官方工具自动同步产物（非手写逻辑文件）

- `Content/i18n/ui.zh.translation`、`ui.en.translation`、`ui.note.translation`：Godot `--import` 根据 `ui.csv` 重导出的翻译二进制（与 CSV 同源）。
- 新增的 `.cs.uid` / `.gd.uid`：Godot `--import` 为脚本生成的 UID 旁挂文件（其中部分既有 `.cs` 在棒前尚无 `.uid`，本次首次 `--import` 补齐并被 `gen_manifest.py` 收录）。

### 5.3 本棒未触碰项（哈希/范围确认）

- `Documents/spec/`、`AGENTS.md`、`Engine/`（未改 `Engine` 源码，无需重跑 `gen_engine_pin.py`）、`Tools/run-game.ps1`、`_qa/` 内文件、`.git/` 均未修改。
- 未改 `units.json` / `combat.json` / `enemies.json` / `levels.json` / `battle.json` / `run_config.json`。

---

## 6. 反向验证记录（故意改坏 → 判红 → 字节级恢复）

| 反向用例 | 注入改动（临时） | `--check` 实测结果 | 抓错的套件 | 恢复核验 |
|---|---|---|---|---|
| Reverse A（规则/数据） | `planning.json` 中 `lumber_fortify.target_scope` 改回 `same_row_both_adjacent`（去掉自身覆盖） | 退出码 **1**；`CHECK PASS 1263 / FAIL 8 —— 建筑效果全部写在数据里（strategies / tile_strategies.effects，不走代码分支）, UnifiedStrategyChecks PASS（通用征募 + 专属策略 + 邻格给养 + 统一星级继承，19 项）, CAMP_REFORGE_05B 有序空间支援自检（Q01~Q20 已注册并执行，20 项）, CAMP_REFORGE_05B 工作台：same_row_adjacent / target_capability / grant_capability 三档可读写；「按建筑」不按数字解析、全表保存与未知字段保护通过, BATON_07A 隔离实验室 / 命令适配 / 四档案 / 报告 schema（25 项）, BATON_09A 地块策略容器 / 伐木场 / 新作用域 / 轮数次数 / 首征计数自检（23 项）, BATON_09A [A2][D5] 运行时合并策略视图：伐木自身 = [伐木]+[工事]（各 1 条不重复），相邻铁匠铺获得 [工事], BATON_09A [D1][D5] 伐木格悬停文案：产出预览在最前，完整策略列表中 [伐木] 与 [工事] 各只出现一次（不自环重复 4 次）` | 6 个独立套件同时变红：数据策略作用域字面量检查、`UnifiedStrategyChecks`、05B `Q07`（`selfEntry=False`）、工作台作用域读取、`BattleLabSelfCheck`（`[P4]` 项 `self=False`）、`Baton09aChecks` `[A2]` | 恢复 `planning.json` 原字节，SHA256 与注入前完全一致 = **True** |
| Reverse B（UI 逻辑） | `TileStrategyGrid.gd` 中 `MAX_SLOTS` 由 8 改为 10 | 退出码 **1**；`CHECK PASS 1270 / FAIL 1 —— BATON_09A [A5][D5] 空格策略图标墙 4×2（最多 8 槽），9 策略时前 7 槽画图标、第 8 槽折叠为 +2，空格图标保持可见` | 运行时图标墙断言精确判红：`g8` 实测变为 `slots=10 icons=9 overflow=0 overflow_text=none`（8 槽上限与 `+N` 折叠被破坏） | 恢复 `TileStrategyGrid.gd` 原字节，SHA256 一致 = **True** |

恢复完成后重新运行官方 `gen_manifest.py` 与正式 `--check`，最终结果即 §1 的 `CHECK PASS 1271 / FAIL 0`、退出码 0。反向记录 JSON 存于 `.artifacts/09a/reverse/revA_result.json`、`revB_result.json`。

---

## 7. 诊断 playtest 详细结果与 08A 同种子对比（只读观测，未调数值）

### 7.1 与 08A 同种子逐格对比（4 个单遭遇分别跑，4 档案 × 20 局/格，seed=20261228）

- 16 格每一格的 20 个 seed 与 `.artifacts/08/` 基线**逐格完全一致**（`seed_match_all=True`，每格种子均为 `20261228..20261247`）。
- 全部 4 次单遭遇运行 `PLAYTEST PASS`、退出码 0。

| 遭遇 | 档案 | 08A 胜/负/平 | 09A 胜/负/平 | 平均承伤 08→09 | 剩余人口 08→09 | 平均轮 08→09 | 未用CP/轮 08→09 |
|---|---|---|---|---|---|---|---|
| W01 | literal_newcomer | 20/0/0 | 20/0/0 | 1.8→3.6 | 10.65→10.5 | 5.4→5.8 | 0.37→0.38 |
| W01 | cautious_newcomer | 20/0/0 | 18/0/2 | 1.8→4.0 | 10.7→10.0 | 5.6→6.35 | 0.72→0.46 |
| W01 | pattern_seeker | 20/0/0 | 20/0/0 | 1.8→1.8 | 5.9→5.85 | 7.25→7.25 | 3.21→3.23 |
| W01 | optimizer_reference | 20/0/0 | 20/0/0 | 1.8→1.8 | 10.7→11.75 | 5.95→5.8 | 0.63→0.59 |
| W02 | literal_newcomer | 1/19/0 | 7/13/0 | 34.3→27.95 | 0.5→4.95 | 4.05→4.75 | 0.73→0.41 |
| W02 | cautious_newcomer | 1/19/0 | 3/15/2 | 38.7→32.95 | 0.65→2.2 | 4.9→6.3 | 0.92→0.68 |
| W02 | pattern_seeker | 0/20/0 | 0/20/0 | 46.6→49.15 | 0.0→0.0 | 4.0→3.95 | 2.74→2.85 |
| W02 | optimizer_reference | 3/17/0 | 3/17/0 | 33.75→38.35 | 1.6→1.9 | 5.1→5.2 | 0.71→0.69 |
| S02 | literal_newcomer | 2/18/0 | 2/18/0 | 33.15→32.1 | 1.75→2.95 | 4.2→4.8 | 0.58→0.43 |
| S02 | cautious_newcomer | 0/19/1 | 0/19/1 | 31.25→33.55 | 1.15→0.65 | 4.3→4.45 | 0.84→0.75 |
| S02 | pattern_seeker | 0/20/0 | 0/20/0 | 35.8→36.55 | 0.0→0.0 | 3.05→3.05 | 2.51→2.59 |
| S02 | optimizer_reference | 0/19/1 | 0/17/3 | 29.8→29.45 | 2.05→3.7 | 4.85→6.75 | 0.7→0.75 |
| E03 | literal_newcomer | 0/20/0 | 0/20/0 | 36.6→35.5 | 0.0→0.0 | 3.45→3.2 | 0.71→0.56 |
| E03 | cautious_newcomer | 0/20/0 | 0/20/0 | 33.35→34.6 | 0.0→0.0 | 3.5→3.6 | 0.8→0.75 |
| E03 | pattern_seeker | 0/20/0 | 0/20/0 | 37.85→38.8 | 0.0→0.0 | 3.0→3.0 | 2.5→2.58 |
| E03 | optimizer_reference | 0/20/0 | 0/20/0 | 34.35→32.65 | 0.0→0.65 | 3.5→4.45 | 0.59→0.64 |

**分遭遇合计（各 80 局 = 4 档案 × 20）与主要失败归因变化**：

| 遭遇 | 08A 合计 胜/负/平 | 09A 合计 胜/负/平 | 08A 主失败归因分布 | 09A 主失败归因分布 |
|---|---|---|---|---|
| W01 | 80/0/0 | **78/0/2** | （无败局） | `TIME_OR_ROUND_LIMIT`: 2 |
| W02 | 5/75/0 | **13/65/2** | `PLAYER_ARMY_WIPED`: 75 | `PLAYER_ARMY_WIPED`: 64、`PLAYER_CORE_DESTROYED`: 1、`TIME_OR_ROUND_LIMIT`: 2 |
| S02 | 2/76/2 | **2/74/4** | `PLAYER_ARMY_WIPED`: 72、`PLAYER_CORE_DESTROYED`: 4、`TIME_OR_ROUND_LIMIT`: 2 | `PLAYER_ARMY_WIPED`: 69、`TIME_OR_ROUND_LIMIT`: 4、`PLAYER_CORE_DESTROYED`: 5 |
| E03 | 0/80/0 | **0/80/0** | `PLAYER_ARMY_WIPED`: 80 | `PLAYER_ARMY_WIPED`: 78、`PLAYER_CORE_DESTROYED`: 2 |

**诚实解读（仅陈述观察，不作强弱美化、不调参）**：
1. **W02 改善明显**：合计胜场 5 → 13（其中 literal_newcomer 1→7、cautious_newcomer 1→3），平均承伤在 literal/cautious 上由 34.3→27.95、38.7→32.95；与伐木场进入初始牌组并在覆盖非产能/产能邻居后能提供更多【工事】塔方向一致。`pattern_seeker`（W02 0/20/0）与 `optimizer_reference`（W02 3/17/0）胜场未变，`pattern_seeker` 承伤略升 46.6→49.15。
2. **W01 出现 2 场平局（如实单列，不掩盖）**：`cautious_newcomer` 由 20/0/0 变为 18/0/2（`TIME_OR_ROUND_LIMIT` 2 场），其余 W01 档案胜场保持 20/20；合计从 80/0/0 变为 78/0/2。
3. **S02** 胜场总数保持 2，但 `optimizer_reference` 由 0/19/1 变为 0/17/3（平局 +2、负场 -2），合计平局由 2 增至 4；**E03** 胜场保持 0（0/80/0），两版都以 `PLAYER_ARMY_WIPED` 为主，09A 下有 2 场转为 `PLAYER_CORE_DESTROYED`。
4. 以上差异来自**营地初始牌组与【伐木】规则本身的变化**以及档案在新增合法【工事】目标下的决策分歧，**本棒没有修改任何兵种/敌人/战斗时长/狂暴参数**（`units.json`/`combat.json`/`enemies.json`/`levels.json`/`battle.json` 哈希未动）。

### 7.2 规定原命令（单次 `--encounters=W01|W02|S02|E03`）实测结果

- 退出码 **0**，`PLAYTEST PASS profile=all encounters=W01,W02,S02,E03 games=20 seed=20261228`，产物在 `.artifacts/09a/` 下 `raw_all_W01_W02_S02_E03_g20_s20261228.json`、`summary_all_W01_W02_S02_E03_g20_s20261228.json`、`human_all_W01_W02_S02_E03_g20_s20261228.md`。
- **口径说明（重要）**：`PlaytestRunner` 中每局 `seed = seedBase + i`，`i` 按档案×遭遇顺序连续递增，因此合并跑时 W02/S02/E03 用的种子区间不再是各遭遇从 `20261228` 起的区间；所以 §7.1 与 08A 的比较采用逐遭遇单跑文件（与 08A 当年生成方式一致），两条命令的原始产物都已保留。

| 档案（合并 320 局，每档案 80 局） | 胜/负/平 | 平均轮 | 平均承伤 | 未用CP/轮 | 主失败归因 |
|---|---|---|---|---|---|
| literal_newcomer | 29/51/0 | 4.64 | 24.79 | 0.43 | {'PLAYER_ARMY_WIPED': 49, 'PLAYER_CORE_DESTROYED': 2} |
| cautious_newcomer | 21/54/5 | 5.18 | 26.28 | 0.64 | {'PLAYER_ARMY_WIPED': 53, 'PLAYER_CORE_DESTROYED': 1, 'TIME_OR_ROUND_LIMIT': 5} |
| pattern_seeker | 20/60/0 | 4.31 | 31.58 | 2.92 | {'PLAYER_ARMY_WIPED': 60} |
| optimizer_reference | 23/54/3 | 5.55 | 25.56 | 0.67 | {'PLAYER_ARMY_WIPED': 49, 'PLAYER_CORE_DESTROYED': 5, 'TIME_OR_ROUND_LIMIT': 3} |

注：`lumbermill_fortification` 在合并跑各档案的 `games_observed` 字段值为 160（optimizer、literal、cautious）或 80（pattern）——该指标虽字段名为 `games_observed`，其实际计数是机制触发/观察次数（对应 `rate` = 次数/局，例如单遭遇 W01 literal 的 `games_observed=40`、`games=20`、`rate=2.0`），这里按实际含义披露为观测次数，不误报成「160 局」。

---

## 8. 非目标遵守与已知遗留（均未越界实现）

- **未做 09B 内容**：无跨行环绕移动、无两格旋转、无触发牌、无随机地块策略卡；`BeginPlanning` 第 2 步只留了纯空私有钩子 `RunRoundStartStrategyMotionHook()` 供 09B 挂载，09A 零行为。未把 6–8 张新验证牌或指挥所/军需官等新建筑塞进正式池（只用测试会话内存夹具验证主动行动与轮数/次数）。
- **未做 BATON_10 / 17 层地图 / 遗物 / `levels.json` 组装修复**。
- **未加木材/伐木资源条、未加额外行动阶段**；未动 08A 全局保留规则与隐藏保留徽章。
- **未做**：单位/敌人数值微调、音频、3D 资产、格子尺寸、渲染质量调整；`Model/` 零 Godot；`addons/war_island_editor` 零 lambda 信号。
- **既有 BAND 预警**：`--simulate` 胜率 14.0%（0.14，区间 0.45–0.55）不影响 `--check`（`--check` 全绿）；按 P0-9 仅报告不调参。09A 规格 §06 对 `--simulate` 的判据是「退出码 0 并如实报告统计」，实测退出码 0。

---

## 9. 离屏截图 vs 真人体验差异声明

- 本棒全部 `--shot` 均为 `--offscreen`（离屏 Dummy 渲染）1920×1080 PNG：可证明**画面元素确实绘制**（图标墙格数、`+N`、准星、金框、虚线框、箭头、警示框、悬停产出文案）且**真实输入事件改变了 Model/界面状态**（配方中的点击/拖放步骤全部配了运行时状态断言）。
- 但离屏截图**不等于真人实机视觉与手感验收**：无法证明色彩对比度在真实显示器/手机上长期观看舒适、动画流畅度、音频听感、拖拽手感、触控小屏可读性；地形自定义着色器在离屏环境不出背景色属渲染环境限制。上述体验项仍需制作人实机试玩确认。
- playtest 的 4 个档案均为有限理性行为诊断档案，非真人玩家；本报告所有胜率/承伤/轮数均只作诊断观测。

---

## 10. 附：可复查的关键证据文件

- 交付报告本文件：`Documents/BATON_09A_交付报告.md`
- 棒前快照与备份：`.artifacts/09a/pre_09a_hashes.json`、`.artifacts/09a/backup/`
- 变更文件与哈希比对：`.artifacts/09a/changed_files.json`
- 官方验证汇总：`.artifacts/09a/official_check_summary.json`、`.artifacts/09a/official_simulate_summary.json`、`.artifacts/09a/sim_100.json`、`.artifacts/09a/official_shots.json`
- playtest 对比：`.artifacts/09a/playtest_08_vs_09_comparison.json`、`.artifacts/09a/official_playtest_per_encounter.json`、`.artifacts/09a/playtest_extra_stats.json`
- 反向验证：`.artifacts/09a/reverse/revA_result.json`、`.artifacts/09a/reverse/revB_result.json`
- 截图目录：`.artifacts/09a/shots/`（5 张 `baton09a_*` + `baton08_unified_hand`、`baton08_lumbermill_dual_support`、`reforge05b_lumber_fortify`、`reforge05b_lumber_move_away`）
