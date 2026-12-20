# 02 · 工程契约

> 状态：**铁律**（V3.1，2026-12-08 起）
> 定位：三层规范的第 3 层。玩家规则 → `Documents/spec/01_GAMEPLAY_SPEC.md`；底线 → `Documents/spec/00_CONSTITUTION.md`。
> 加载：**§7「会毁文件的坑」每次改动必读**；其余按任务读（编译/分层读 §4，数据/编辑器读 §5，验收读 §6）。
> 本文件只写"东西在哪、怎么接线、怎么验"，不复述玩法。

---

## §1 平台与技术栈

`[CONTRACT]` **Godot 4.7.2（mono / C#）+ `net8.0` 类库**，渲染 Forward+，窗口 `canvas_items` 拉伸、`expand` 适配。

`[CONTRACT]` **PC `1920×1080` 是第一优先级**：所有安全区、取景、HUD 断点先按 1920×1080 求解；
窗口默认 1600×900 只是启动尺寸，不是设计基准。移动端横向是降级档（关阴影/降单位表现），不改规则。

`[CONTRACT]` **3D 战场 + 2D HUD**：世界层 `Screens/world/`，界面层 `Screens/hud/`、`Screens/run/`、`Screens/ui/`。

`[CONTRACT]` **不引第三方插件**。`addons/` 只放自研编辑器插件；引擎能力只经 `Engine/` 使用，不在玩法里直接调平台 API。

---

## §2 目录地图（2026-12-08 实测）

```
Engine/     自研引擎层：启动/存档/多语言/音频/对话/平台/调试接口（boot save i18n audio dialogue platform util debug）
Model/      纯 C# 规则内核（零 Godot）：Battle Board Combat Core Data Enemies Map Mechanics Planning Run Squad Text
Screens/    3D 表现与输入：bridge( C# 桥 ) editor( 开发工具 ) hud( 战斗界面 ) run( 长局/地图/商店/事件 ) scenes ui world( art battle units )
Game/       过渡层：只剩 adapters/bridge.gd —— GDScript → C# 的唯一取桥口（新代码不进这里）
Content/    data( JSON 唯一数值源 ) i18n( ui.csv ) keys art audio ui( styles icons textures ) docs
Tests/      checks(--check 入口) sim(--simulate)
Tools/      run-game.ps1（唯一入口） gen build qa migrate
Documents/  spec/( 00 / 01 / 02 ) + 专题文档
addons/     war_island_editor( 数据工作台，studio/*.cs ) · map_shell_editor( 3D 地图底壳 )
```

`[CONTRACT]` 七块砖结构名不许改：`Engine / Model / Screens / Game / Content / Tests / Tools` + `Documents`。
新增文件先想清楚属于哪一块；`Game/` 只许减少，不许新增文件。

`[CONTRACT]` `Model/` 目录名与 `Model/Squad/` 保留（历史包袱）：一个实体 = 一名单兵，里面是现役单兵内核。

---

## §3 单一真源（改错一处就是全局事故）

| 真源 | 位置 | 口径 |
|---|---|---|
| 距离铁律 | `Model/Core/RtsUnits.cs` | `R1 = 0.015` 米/单位，**唯一一份** |
| 全部数值 | `Content/data/*.json` | 单位/建筑/策略/卡/敌人/意图/事件/卷轴/关卡/观感 |
| 文案 | `Content/i18n/ui.csv` | UTF-8 **无 BOM** + **LF**；运行时只经 `I18n.t(key)` |
| 观感旋钮 | `Content/data/juice_config.json` | 只放观感，不放规则；缺字段回落代码默认值 |
| UI 外观 | `Content/ui/styles/*.tres` | 一个语义一个共享 `StyleBoxFlat`（按钮/卡框/血条/面板…），场景引用，不内联复制 |
| UI 布局 | `Screens/**/*.tscn` | **必须是 Godot 可编辑场景**；禁止在脚本里从零手搓整屏控件树 |
| 截图配方 | `Content/data/screens.json` | 每条 `click` 必须配 `expect`（点了要变）；`bp_drag` / `setup_calls` 必配状态断言 |
| 卡池候选资格 | `Model/Run/CardPool.cs` | 正式奖励/商店/事件随机/转化/发现/额外稀有牌唯一资格；禁止多模块 ID 黑名单或按 id 前缀判断 |
| 蓝图费用与次数 | `Content/data/planning.json › blueprints` | 5 槽 / 每轮 1 次不累积 / 首轮 -1 最低 0；实付口径只在 `BoardSession.BlueprintSlot / PreviewBlueprint / EvaluateBlueprint` |
| 引擎清单 | `Engine/pin.json` + `Engine/VERSION` | 改 `Engine/` 后重跑 `Tools/gen/gen_engine_pin.py` |
| 源文件清单 | `Content/manifest.json` | 只由 `Tools/gen/gen_manifest.py` 生成，**LF 结尾**，禁止手改 |

`[CONTRACT]` **R1 的口径**：`Model/` 全层用**游戏数值**（如射程 125 / 650 / 870）计算；
**只有 `Screens/` 在落到世界坐标时乘 R1**。GDScript 侧只许经 `Game/adapters/bridge.gd` 的 `r1()` 取值，
不许写字面量；`--check` 会扫 `Screens/`（含 `editor/`）。想让某单位更远 → 改卡面数值，不动 R1。

`[CONTRACT]` 地块尺度：`Content/data/map_shells.json › board.tile_scale = 1.0` / `snap = 1.0`（1.0m × 1.0m 编辑网格）。
不许改尺度来"让模型看起来对"，也不许单独缩放模型去凑格子。

---

## §4 分层与桥（规则只写一份）

`[CONTRACT]` **`Model/` 零 Godot**：没有 `using Godot`、没有 `Godot.NET.Sdk`、没有 `res://`、没有米与 `0.015`。
宿主用 `ProjectReference` 引用，`Model/**/*.cs` 必须从宿主 csproj 排除（否则编两遍）。

`[CONTRACT]` **`Screens/` 不许写第二份公式**：伤害、扣费、人口、CP、升星、可用性、意图轮换、分伤校验都在 `Model/`。
GDScript 只经 `Game/adapters/bridge.gd`（内部转发 `Screens/bridge/ModelBridge.cs`）取数与下令。

`[CONTRACT]` **桥的形态**：`Game/adapters/bridge.gd` 是懒建 `RefCounted`，不使用自动加载（`--script` 模式下 `Cfg`/`Game` 不是编译期全局名）。

`[CONTRACT]` **随机数**：统一 `Model/Core/Rng.cs`（31 位 xorshift）。种子只允许来自 `Screens/run/seed_source.gd`；
正式局取真熵，`App.test_mode` 才回落固定值。Model 不自己取时间。

`[CONTRACT]` **数据校验**：新增/改字段必须同时改 `Model/Data/*Catalog.cs` 的解析与 `DataValidate`；
数据非法（未知 id、越界、缺前置）必须在 `--check` 红，不许运行时静默跳过。

---

## §5 全中文数据工作台契约

`[CONTRACT]` **入口**：Godot 编辑器主屏页签「战争原岛开发者编辑器」；运行时同一套 UI 在
`addons/war_island_editor/studio/studio_host.tscn`。不进发行版。

`[CONTRACT]` **七个页签**（严格分家）：卡牌 / 单位与防御塔 / 建筑 / 策略 / 敌人与意图 / 光环与状态 / 界面文案。

`[CONTRACT]` **100% 覆盖 Gameplay Data Schema 的可编辑字段，不许漏项**：
- Schema 的单一真源 = `Content/data/*.json` 的实测键 + `Model/Data/*Catalog.cs` 的解析字段。二者不一致就是 Schema 有洞。
- 判据：数据表里一个"策划会改的字段"必须有控件；只读派生值（如最终星级档位）可以灰显，但不能缺席。
- 新增字段的同步路径是**四处**：JSON 数据 → Catalog 解析 → StudioModel 表单/写回 → `Content/i18n/ui.csv` 文案 key。
  漏一处 = 该字段永远改不了，`--check` 的文案闭环与往返用例会红。

`[CONTRACT]` **数值列的只读展示词**（CAMP_REFORGE_05B）：`production.mode=base` 通用命令的「每格产出」显示
`按建筑`（人数由落点建筑 `base_production` 决定），是**只读展示文字不是数字字段**：走 `TableColumn.IsDisplayOnlyText`，
表格按只读字符串渲染、不参与数字解析/区间校验/全表保存校验；编辑其他文案/CP/人口/策略不得因此失败。
策略页与效果编辑器必须覆盖 05B 新增：作用域 `same_row_adjacent`、`target_capability` 能力下拉、
`grant_capability` 效果（`capability` + `unit_id` + 三档 `star_values`），未知字段与嵌套数组原样保护。

`[CONTRACT]` **CAMP_REFORGE_06A 手牌 / 初始牌组 schema**：`planning.json › hand` 的字段是
`opening_draw` / `round_draw` / `max` / `retain_unused_normal_cards` / `manual_discard`
（旧 `draw` / `opening` 固定起手字段已移除）；初始牌组份数只看 `cards[].count`，其和必须等于 `deck.size`；
普通建造牌 `count=0`（定义 / 建造功能 / 测试调用保留）。`PlanningConfig.Validate` 会拒收非法值；
需要旧建造牌的专项夹具由 `debug_grant_card` / `NewInstance` 显式授予测试牌，不污染正式起手。

`[CONTRACT]` **CAMP_REFORGE_06B 空盘开局 / 常驻蓝图 / 正式牌池 schema**：
- `planning.json › board.start = []`（正式九格空盘；允许空数组或缺省，**不得回落旧三建筑**；`board.note / start_note` 同步写明 06B；依赖过渡三建筑的旧专项与旧夹具只能用**显式测试初态**：测试字典副本 `TestLayouts.WithTransitionCamp` 或正式蓝图命令 `debug_apply_transition_camp`，绝不改正式数据、绝不作生产默认值）。
- `blueprints`：`slots = 5`、`uses_per_round = 1`、`first_round_discount = 1`、`initial_loadout` 固定 5 槽（兵营 / 农场 / 哨塔 / `""` / `""`，空槽保留不压缩）、`initial_owned` = 3、`costs` = 7 项且只映射已存在可建造建筑。工作台保存必须原样保留空数组、空槽空串、合法 0 费/0 数量、未知字段与嵌套数组/对象；不压缩为 3 槽、不把空串改成错误建筑 ID、不因保存重新引入预放建筑或恢复普通建造牌的正式流入。
- 普通建造牌（`card_type = build`，7 张）保持 `count = 0` 与定义 / `note` 保留，仅历史兼容与显式测试授予（`NewInstance` + `AddToHand`）。
- **卡池单一真源 = `Model/Run/CardPool.cs`**：`IsRetiredBuildCard`（`CardKind.Build`）/ `IsFormalRewardEligible`（非建造牌、非状态、非诅咒、可打出、`count = 0`）/ `RewardCandidates` / `CategoryOf` / `Census`。奖励三选一、精英、商店、事件随机卡、转化、发现、额外战斗稀有牌全部只走 `RunState.RewardPool() → CardPool.RewardCandidates`；显式 `add_card` 指向建造牌在 `ValidateEventOps` 返回 `card_retired_build`，`ApplyEventOps` 同步兜底跳过；状态牌 / 诅咒牌仍走各自显式来源。

`[CONTRACT]` **写入口唯一**：`addons/war_island_editor/studio/StudioModel.cs`。
写回走保序 JSON DOM（`addons/war_island_editor/studio/JsonDom.cs`）：只改被点的那一个字段，未暴露字段（`triggers/effects/axis_mask/tags/lifecycle…`）原样保留；
数字沿用原样式；JSON 固定 **2 空格缩进 + LF + UTF-8 无 BOM**；`Content/i18n/ui.csv` 只重写被编辑的行。

`[CONTRACT]` **100% `addons/war_island_editor/studio/StudioWiring.cs` 具名方法，零 lambda**：
信号接线只能用 `StudioWires` + `StudioRelay` 的具名方法；
`--check` 会扫整个 addon 的 `.cs`（跳过注释行）禁止 `Pressed +=` / `Callable.From(`。

`[CONTRACT]` **校验先于保存**：非法值红字拒存；改 `hp/atk/armor` 自动重算 `star_tiers` 且必须严格递增，否则拒绝；
「是防御塔」同步 `static=true / move_speed=0 / pop_weight 全 0`；「保存并运行校验」= 保存 → 后台跑 `--check` → 绿/红徽章。

`[CONTRACT]` **全中文**：表头/按钮/字段名/枚举下拉 100% 中文；枚举原始值仍是 ASCII；内部英文 id 只许出现在
只读「标识」列与 `prog_` 排查栏。`--check` 有数据侧列头扫描 + 界面侧 `VisibleTextAudit()`（白名单只有 `CP` / `R1`）。

`[CONTRACT]` **发行剥离**：工作台 C# 全部包在 `#if TOOLS`；`Tools/build/release_exclude.txt` 排除 `addons/` 与 `Screens/editor/`；
`App.release` / `OS.is_debug_build()` 双门禁。Release 导出不进程序集。

---

## §6 验证 CLI（唯一入口 `Tools/run-game.ps1`）

```powershell
./Tools/run-game.ps1 --check                  # 无窗口体检（先编译内核）
./Tools/run-game.ps1 --simulate --games=100   # 单兵 100 局烟测，末行 SIM {json}
./Tools/run-game.ps1 --shot battle_plan       # 真点/真拖一次并验状态（默认落 .artifacts/shots/）
./Tools/run-game.ps1 --import                 # 新增 class_name / 场景 / 资源后跑一次
dotnet build 战争原岛.csproj                   # 只编译内核 + 宿主
```

`[CONTRACT]` **通过判据**（缺一不可）：
- `--check` 退出码 0，且输出 `CHECK PASS N / FAIL 0`。**不接受"0 条断言算通过"**。
- `--shot` 退出码 0，且输出 `SHOT PASS`。
- `--simulate` 退出码 0，且输出 `SIM {...}`。band 红照实写红（见 00 的 P0-9）。

`[CONTRACT]` **05B 交互夹具**：`Content/data/screens.json` 支持有序 `steps`（`call` / `drag` / `bld_drag` / `click` 按时间顺序执行）；
先生产再移动再生产这类真实交互必须用 `steps`，每步仍保留自己的 `expect_state` / `expect_after`，不许只有截图没有状态断言。

`[CONTRACT]` **06B 交互夹具与探针**：`screens.json` 新增 `setup_calls`（**最早**的环境搭建，早于任何点击/拖拽/悬停；旧战役夹具迁移专用：用正式蓝图命令 `debug_apply_transition_camp` 在首轮 0 费搭出历史过渡营地 A2 兵营 + B1 农场 + A4 哨塔，每项必带 `expect_state`）与蓝图真实拖放 `bp_drag`（`steps` 内 `kind="bp_drag"` 或顶层 `bp_drag`：按下真实 `BlueprintSlotN` 节点 → 分步移动 → 松手 / 右键取消 / ESC 取消 / 拖出棋盘 / 拖回蓝图栏；`expect_state` / `expect_after` 必填，`capture` 可拖到一半截图）。
06B 的 12 条 `reforge06b_*` 夹具（`empty_opening / build_barracks / three_builds / recruit / next_round / upgrade / wrong_target / cancel / no_cp / used / execution_lock / pool`）必须各自带专属断言：`empty_opening` 验收空盘初态；其余交互按真实 `bp_drag`（槽位 Control + 鼠标事件）与真实 `click` 执行，最终镜头用 `defer_camera` 推迟到交互之后，拖放目标必须在视口内，**不得用 `debug_apply_transition_camp` 冒充**；`pool` 的 `debug_show_shop` 只负责到达商店，随后必须真实点击 `ShopCard_4` 并验 `sold=1`。`debug_spend_cp(amount)` 只调正式 `SpendCp`，用于隔离构造 CP 不足。断言同时读 Model 与真实 HUD：`blueprint_probe`（槽位 / 装配 / 实付费用 / 本轮次数 / 可用性与原因）、`blueprint_drag_probe`、`blueprint_preview_probe`、`blueprint_hint_probe`、`hud_blueprint_probe`（图标/名称/费用/次数/已用印章/禁用态/幽灵真实渲染）、`board_cells_probe`、`built_count`、`army_units`、`hand_probe`、`pile_probe`、`run_probe`、`pool_probe`；`_check_screens` 另有逐 ID 契约检查，禁止退化成无名断言或旧调试捷径。`--check` 的 `CampReforge06bSelfCheck` 覆盖 B601~B631，`_check_camp_reforge06b_pool` 产出 `.artifacts/pool/06b_pool_census.json`（POOL.04 运行时盘点），B632 由真实 `StudioDocument` 做 1→0 写入、保存、重载回读与未知字段/嵌套结构保留验证。

`[CONTRACT]` **`.artifacts/` 隔离**：截图 → `.artifacts/shots/`，日志 → `.artifacts/logs/`，模拟报告 → `.artifacts/sim/`。
仓库根目录不许落散图/散日志；`_qa/` 与本单无关，不许碰。

`[CONTRACT]` **清单只由脚本生成，LF 结尾**：新增/删除源文件跑 `python Tools/gen/gen_manifest.py`；
新增/删除资产跑 `python Tools/gen/gen_asset_keys.py`；改 `Engine/` 跑 `python Tools/gen/gen_engine_pin.py`。禁止手改清单。

`[CONTRACT]` **检查必须调真实代码**：不在检查里重推公式；每条断言**反着验**（故意改坏 → 看它红 → 改回）。
**修一个 bug = 修复 + 一条新检查。**

`[CONTRACT]` **测试隔离**：`App.test_mode` 在无头、`--check/--simulate/--shot/--qa*` 时自动开启
→ 静音、不抢焦点、存档隔离到 `res://.test_profile/`。测试永不读写玩家真实存档。

---

## §7 会毁文件的坑（每条都真实踩过）

- **空数组 / 空串是合法数据不是缺省**：`board.start=[]`、`blueprints.initial_loadout` 的空槽 `""`、`cards[].count=0`、0 费必须原样读写；JSON 数据、Catalog 默认值与工作台保存不能把空值回填成旧默认值或压缩数组（CAMP_REFORGE_06B）。
- **实例场景里取子节点用相对自身路径**：`蓝图栏.gd` 曾把 `Slots/BlueprintSlot0/...` 当成 `BlueprintSlot0` 的相对路径，导致图标与名称全空而探针照常通过；实例内节点一律写 `SlotMargin/SlotCol/Icon` 这类相对路径，截图验收要**开图看**。
- **新增/改名 `class_name` 后先 `--import`**，否则别的脚本报 "Could not find type"。
  能不用类名当类型就不用：只通过 `.call()` 调的对象写 `Node`，脚本用 `preload` 常量拿。
- **编辑器插件新增成员先写 `var`**；漏一个未声明变量会让整个插件 Parse Error，报错行往往只是受害者 —— 往上找第一条。
- **`--quit-after` / `--resolution` 是引擎参数**，必须放在 `--` 之前；用户参数在 `--` 之后。`--quit-after` 是帧数，不是秒。
- **读大文件分段读、小改用 `edit`**，绝不对超大文件 `read` 全篇再整篇写回（会被静默截断）。
- **`PackedByteArray` 是值类型**：从 Dictionary 取出 append 后必须写回，否则数据悄悄丢。
- **别给 JSON 造 `resource_path`**：编辑器会做依赖扫描并报 `No loader found for resource`；数据只走 `JsonFile`。
- **别对已释放实例直接 cast**：先 `var raw = instance_from_id(id)`，判 `is_instance_valid(raw)`，再 cast。
- **搬目录最易漏 `addons/`**：一条 `preload("res://旧路径/…")` 会让整个 EditorPlugin Parse Error；搬完先跑 `--check`。
- **`--script` 模式拿自动加载要按名找**：`Cfg` / `Game` 不是编译期全局名；C# 桥因此不用自动加载。
- **XML 注释里不许出现连续 `--`**（`.csproj` 直接 MSB4025 加载失败）。
- **手写 `.tscn` 的 `instance=` 必须写在 node 头部行**：
  `[node name="X" parent="." instance=ExtResource("1")]`。写成独立属性行会让整个子场景**静默消失**。
- **`Viewport.push_input` 的鼠标键要成对**：滚轮只发 press 不发 release 会把 `mouse_focus` 卡在旧控件，后续点击全被吞。
- **每帧 `_go_to(pos, force=true)` = 每帧一次 A\***：续行一律 `_go_to(pos)`。
- **探针字符串由 `RunRoot` 每 0.1s 轮询**：截图配方点完按钮要配 `settle`；调试钩子改完状态要自己刷探针。
- **截图只证明画出来了，不证明点得动**：交互画面必须真点一次并验证状态变化（`Content/data/screens.json` 的 `click` 必须配 `expect`）。
- **本机 shell 环境**：PortableGit bash 缺 coreutils 时先补 `PATH`；PowerShell 工具 stdout 可能为空，改完文件要 `Read` 复核；
  `git` 写 ref / 写工作区都可能静默失败，**只认 `git status --porcelain` 与 `git ls-remote` 的真值**。

---

## §8 调试接口（禁截屏 / 点窗 / 发按键）

`[CONTRACT]` 调试只走 `Engine/debug` 的 `127.0.0.1` 接口：截图 / 读状态 / 执行动作 / 关闭。
接口不够就**补接口**，不许退化成外部按键注入。

`[CONTRACT]` 接口只监听 `127.0.0.1`；发行构建不启动，`Engine/debug` 整目录排除。
重启后先 `GET /health` 比对 `pid + boot_id`，确认不是旧进程。

---

## §9 提交与验收纪律

`[CONTRACT]` 每完成一个阶段提交一次；提交信息前缀只用 `feat / fix / art / chore / docs / test / refactor`。
提交前 `git log --oneline -1` 确认真落库，`git status --short` 只应剩忽略产物。

`[CONTRACT]` **禁止 `git rm`**；删除用普通 `rm` + `git add -A`。只提交自己改的文件，不混别人的 WIP。
大改前先提交一次，留一个可回退点。

`[CONTRACT]` 不提交：`.godot/`、`_qa/`、`.test_profile/`、`dist`、日志、`NVIDIA Corporation/`、`**/bin/`、`**/obj/`、`.artifacts/`。

`[CONTRACT]` **报告的硬要求**：结论落在数字上（`CHECK PASS N/FAIL 0`、`SHOT PASS`、`SIM {...}`）；
既有红必须单列，不许用"整体通过"盖住某一项变差；改了数值必须单列 diff（00 的 P0-1）。
