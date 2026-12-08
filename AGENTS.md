# 战争原岛 — AGENTS.md

> 给 AI 与本项目所有协作者：**先读「阅读协议」，再动手。** 改完必须自检并提交。
> 本文件是**入口 + 施工手册**；规范正文在 `Documents/spec/`（宪法 / 玩法 / 工程契约），这里只做路由，不复制。

## 阅读协议（V3.1 · 强制）

**第 0 步（不许跳）**：完整读 `Documents/spec/00_CONSTITUTION.md` —— 10 条 P0 硬法（约 6KB）。
它定义"绝对不能做什么"，优先级高于任何任务清单与任何"这次特殊"。

**第 1 步**：按任务只加载相关章节，不要通读全部文档。

| 任务 | 必读 | 选读 |
|---|---|---|
| 任何改动 | 00 全文 + 本文件 | `Documents/spec/02_TECH_CONTRACT.md` §7「会毁文件的坑」 |
| 卡牌 / 建筑 / 策略 / 敌人 / 战斗 / 结算 / 状态 | `Documents/spec/01_GAMEPLAY_SPEC.md` §3–§9 | 02 §4 |
| 地图 / 事件 / 奖励 / 商店 / 营火 | 01 §10 | 02 §5 |
| C# 内核 / GDScript 桥 / 数据 schema | 02 §3–§5 | 01 对应章节 |
| 验收 / 出报告 | 02 §6、§9 | 本文件「验证命令」 |
| 编辑器插件 / 数据工作台 | 02 §5 | `Documents/开发者编辑器.md` |
| 观感 / UI 资源 | 02 §3 | `Documents/美术规范.md`、`Documents/UI风格.md` |

**第 2 步**：写 Task Spec 时把「加载清单」写进任务头（明确哪几节），执行者按清单读，不按"全库通读"扩上下文。

**冲突裁决**：00 > 01 / 02 > 本文件其余章节 > `Documents/` 其它文档。
**唯一反向优先级**：**数字**永远以 `Content/data/*.json` 为准（见 00 的 P0-1）。

## 一句话

**单通道 3D 长横道 + 规划阶段打牌/建造/升星三合一 + 60 秒单场自动战斗（单兵 · 零微操）**（Godot 4.7.2 宿主 + 纯 C# 规则内核）。玩家是**战场指挥官**而不是操作员：**规划阶段**（无限时、世界完全暂停）用手牌部署、建造与升星，按【规划结束】后进入 **60 秒执行阶段**——单兵自动接战，玩家**只观察不下令**（选中单位只显示信息）。目标平台 **Steam + 低中端手机**。

> 设计原则：**指挥官不做操作员 · 规划决策 / 执行观察 · 单通道战场 · 单兵是战斗实体 · 打牌=建造=升星 · 短局只认 CP+人口 · 规则只写一份（C#）· 引擎只做表现与适配。**

## 目录地图（七块砖）

```
Engine/     自研引擎层：启动/存档/多语言/音频/对话/平台/调试接口。共享库，游戏只调用。
Model/      **纯 C# 规则内核**（net8.0 类库，零 Godot）：Battle Board Combat Core Data Enemies Map Mechanics
            Planning Run Text；`Squad/` 是**单兵**战斗内核（名字是历史包袱：一个实体 = 一名单兵）。
Screens/    3D 表现与输入：bridge/（C# 桥）hud/ run/ editor/（开发工具）scenes/ ui/ world/（art/battle/units）。
Game/       过渡层：只剩 `adapters/bridge.gd`（GDScript → C# 的唯一取桥口）。**迁移期资产，新代码不进这里。**
Content/    内容与资产：data/（JSON 唯一数值源）i18n/ keys/ art/ audio/ ui/ docs/。
Tests/      无窗口自检：checks/（--check 入口）sim/（--simulate）。
Tools/      稳定流程脚本：run-game.ps1（唯一入口）gen/ build/ qa/ migrate/。
Documents/  设计真相：**spec/（00 宪法 · 01 玩法 · 02 工程契约）** + 专题文档 + `决策记录.md`。
addons/     Godot 编辑器插件：war_island_editor（数据工作台）；map_shell_editor（3D 地图底壳）。不进发行版。
```

## 硬约定（施工 13 条）

> 十条 P0 硬法在 `Documents/spec/00_CONSTITUTION.md`。下面 13 条是"每天怎么干活"的施工约定；与 P0 冲突时以 P0 为准。

1. **距离铁律 `R1 = 0.015`**：唯一真值在 `Model/Core/RtsUnits.cs`。`Model/` 全层用**游戏数值**（射程 125 / 650 / 870）计算；**只有 `Screens/` 在落到世界坐标时乘 R1 换成米**。GDScript 侧只许经 `Game/adapters/bridge.gd` 的 `r1()` 取常数，**不许写字面量**；`--check` 会扫 `Screens/`（含 `editor/`）。想让某个单位更远，改卡面数值，不动 R1。
2. **规则只写一份，写在 `Model/`（C#）**：伤害、护甲/克制、扣费/人口/CP、主城门槛、升星、可用性、推演都在 C#。GDScript 只经 `Game/adapters/*.gd` 转发；**不许在 GDScript 里再写第二份公式**。
3. **`Model/` 零 Godot**：没有 `Godot.NET.Sdk`、没有 `using Godot`、没有 `res://`。宿主用 `ProjectReference` 引用，`Model/**/*.cs` 必须从宿主 csproj 排除（否则编两遍）。
4. **唯一数值来源 = `Content/data/*.json`**。改数值只改 JSON：单位/建筑/技能/敌人卡由 `Model/Data/*Catalog.cs` 解析（桥的 `DataValidate` 校验），编辑器经 `Screens/editor/dev_data.gd` 读写。旧 `.tres` 卡体系 2026-11-22 已物理删除，不存在第二份卡数据。
5. **文案只走 `Content/i18n/ui.csv` + `I18n.t(key)`**。`Screens/` 新界面零写死中文；旧界面按 `Content/i18n/legacy_budget.json` 冻结，只许降不许升。
6. **引擎层只进 `Engine/`**：游戏代码只调用，不复制；平台差异只在 `Engine/platform/`，玩法里禁止平台判断。改 Engine 后重跑 `python Tools/gen/gen_engine_pin.py`。
7. **测试默认值写在程序里**：`App.test_mode` 在无头、`--check/--simulate/--shot/--qa*` 时自动开启 → 静音、不抢焦点、存档隔离到 `res://.test_profile/`。**测试永远不读写玩家真实存档**。
8. **禁止用截屏、点窗口、发按键操作游戏**。调试只走 `Engine/debug` 的 `127.0.0.1` 接口：截图 / 读状态 / 执行动作 / 关闭。接口不够就补接口。重启后先 `GET /health` 对比 `pid + boot_id`。
9. **截图只证明画出来了，不证明点得动**。交互画面必须用真实输入点一次并验证状态变化（`Content/data/screens.json` 的 `click` 必须配 `expect`）。
10. **检查调用真实代码，不在检查里重推公式**；每条检查都要**反着验**（故意改坏 → 看它报错 → 改回）。**修一个 bug = 修复 + 一条新检查**。
11. **登记自动化**：新增/删除资产跑 `python Tools/gen/gen_asset_keys.py`；新增/删除源文件跑 `python Tools/gen/gen_manifest.py`；不许手改清单。
12. **编辑器和调试工具不进发行版**：`Tools/build/release_exclude.txt` + `App.release`/`OS.is_debug_build()` 双门禁。
13. **本文件 ≤ 20KB**；新增玩法说明写 `Documents/<专题>.md` 或 `Documents/spec/01_GAMEPLAY_SPEC.md`，这里只放链接。**中文优先**：新增文件/注释/UI 文案优先中文；跨语言或引擎 key 用 ASCII；七块砖的结构性目录名保持不变。

### 会毁文件的坑

全表在 `Documents/spec/02_TECH_CONTRACT.md` §7（**每次改动前必读**）。先记住最致命的四条：

- **新增/改名 `class_name` 后先 `--import`**，否则别的脚本报 "Could not find type"。
- **手写 `.tscn` 的 `instance=` 必须写在 node 头部行**（写成独立属性行会让整个子场景静默消失）。
- **搬目录最容易漏 `addons/` 的一条 `preload`**：现象是"文件不存在" + 一连串 Cannot infer the type。
- **截图只证明画出来了**：交互要真点一次并验状态；`--check` 里不许用 `src.contains` 代替运行时探针。

## 验证命令

```powershell
./Tools/run-game.ps1 --check                  # 无窗口体检（先编译内核）
./Tools/run-game.ps1 --simulate --games=100   # 单兵 100 局烟测：运动学 / 崩溃 / 末行 SIM {json}
./Tools/run-game.ps1 --squad                  # 试玩：打牌 → 空降 → 开战（选中只读信息，无指令）
./Tools/run-game.ps1 --round-test             # 半回合自检：规划/执行/CP/单兵/部署
./Tools/run-game.ps1 --shot battle_plan       # 真点/真拖一次并验状态
./Tools/run-game.ps1 --import                 # 新增 class_name / 场景 / 资源后跑一次
dotnet build 战争原岛.csproj                   # 只编译内核 + 宿主
```

- **通过判据**：`--check` 退出码 0 且输出 `CHECK PASS N / FAIL 0`；`--shot` 退出码 0 且输出 `SHOT PASS`；`--simulate` 退出码 0 且有 `SIM {...}`。**不接受"0 条断言算通过"**。
- `--simulate` 的胜率/狂暴率是**只读观测**，不是调参许可证（00 的 P0-9）。

## 决议台账

拍板记录已迁到 **`Documents/决策记录.md`**（已确认 / 被推翻的删除线存根 / 实现进度 / 建议 / 待决定）。
新决议先进「建议」，试玩后升「已确认」；被推翻的**不要删**，留 `~~删除线~~` + 作废日期。

## Git 节奏

**每完成一个阶段提交一次**，不要攒、不要等提醒。

1. `git add -A`
2. `git commit -m "<中文前缀>: <一句话>"`（前缀：feat / fix / art / chore / docs / test / refactor）
3. `git log --oneline -1` 确认真的落库
4. `git status --short` 只应剩 `.gitignore` 里的产物

- 大改之前先提交一次，留一个"可以退回来的点"。
- **禁止 `git rm`**（会清空同级目录工作区）；删除用普通 `rm` + `git add -A`。
- 不提交：`.godot/`、`_qa/`、`.test_profile/`、`.artifacts/`、`dist`、日志、`NVIDIA Corporation/`、`**/bin/`、`**/obj/`。
- 被推翻的规则**不要从文档里删**：用 `~~删除线~~` + 作废日期，让后来者知道为什么改。
