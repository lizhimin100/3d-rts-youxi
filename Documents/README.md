# 文档导航（先看这一页）

> 目的：让接手的 agent **30 秒内知道该读哪一篇**。
> 这页只做路由与状态标记，不写规则；规则在 AGENTS.md 与各篇里。
>
> **2026-12-08 V3.1 工程规范提示**：治理已拆成三层 —— `spec/00_CONSTITUTION.md`（10 条 P0 硬法，任何改动前必读）、
> `spec/01_GAMEPLAY_SPEC.md`（玩家规则）、`spec/02_TECH_CONTRACT.md`（工程契约 + 坑库）。加载顺序见 `../AGENTS.md` 的「阅读协议」；
> 决议台账在 `决策记录.md`。
>
> **2026-11-25 Phase 3 提示**：单轮死斗的表现契约已冻结 —— 状态机 march / fight / hold / dead、
> 伤害跳字 `HitEvent`、建筑事件 `BoardEvent`、哨塔渲染开关。接表现层先读 **`战斗表现契约.md`**。
> **2026-11-20 转型提示**：表现层目录已更名 `Screens/`（旧名 Views 已不存在）；`Model/` 是纯 C# 内核（零 Godot）；旧 RTS 的 AI / 迷雾 / 全图寻路 / 长局已删除。
> **2026-11-14 迁移提示**：目录已按七块砖重排（旧的中文 代码/场景/美术/音频/地图/工具/文档 已不存在）。
> 旧文档里的路径表述可能过期；**路径以 `Documents/architecture.md` 的旧→新对照表为准**，
> 数值真源已从 `.tres` 卡改为 `Content/data/*.json`（现行读链见 `开发者编辑器.md` 与 `AGENTS.md` 硬约定 4）。

---

## 1. 三十秒路径

| 你要做的事 | 先读 | 再查 |
|---|---|---|
| 任何改动之前 | **`../AGENTS.md`**（硬约定 + 验证 + Git） | `concept.md`（设计真相） |
| 不知道东西在哪 | `architecture.md`（分层 / 数据流 / 旧→新对照） | `索引/文件索引.md`（自动生成） |
| 改数值 / 加单位建筑技能 | **`开发者编辑器.md`** | `Content/data/`、`Model/Data/*Catalog.cs` |
| 改文案 / 多语言 | `data-pipeline.md` §4（历史留档） | `Content/i18n/ui.csv`、`I18n` |
| 用调试接口 / 写自动化 | **`debug-bridge.md`** | `Engine/debug/`、`Tools/qa/bridge_probe.ps1` |
| 加画面 / 截图验证 | `Content/data/screens.json` | `Tests/checks/shot_runner.gd` |
| 动 UI | `界面说明.md`（第一条：没点名的别动） | `UI风格.md`、`动画规范.md` |
| 动战斗/射程 | **`combat_formula.md`** | `Model/Combat/CombatCalculator.cs`（唯一公式）、`Model/Core/RtsUnits.cs`（R1） |
| 接表现层（跳字/棋盘事件/队色/哨塔） | **`战斗表现契约.md`** | `Screens/bridge/ModelBridge.cs`、`Screens/world/units/单兵层.gd` |
| 改配平（狂暴率/胜率/轮数） | **`单兵制.md`** §基线 + `战斗与规划.md` §5 | `Content/data/units.json`、`battle.json`、`--simulate` 的 `BAND` 行 |
| 动敌军波次 | `多敌人与意图与分伤.md` | `Content/data/enemies.json`、`levels.json` 的 `enemies[]` |
| 动寻路/移动 | `寻路评估_星际2对照.md` | `架构地图.md` §3.4、`性能基线.md` |
| 跑验收 | `../AGENTS.md`「验证命令」 | `索引/测试索引.md`、`交付报告_地基整编_20261120.md` |
| 编辑器/地图 | `地图编辑器UI.md` | `编辑器资产同步.md` |
| 加资产/模型 | `美术规范.md` | `data-pipeline.md` §5（资源 key） |
| 改短局 CP/建造/升星 | **`短局-运营规则.md`** | `Content/data/planning.json`、`units.json` |
| 改固定布局/遭遇 | **`地图底壳与关卡组装.md`** | `Content/data/player_layouts.json`、`enemy_encounters.json` |

---

## 2. 文档状态（防止照旧文档改新代码）

| 状态 | 含义 | 文档 |
|---|---|---|
| **铁律** | 与玩家约定/契约，违反就是 bug | **`spec/00_CONSTITUTION.md`、`spec/01_GAMEPLAY_SPEC.md`、`spec/02_TECH_CONTRACT.md`**、`界面说明.md`、`动画规范.md`、`战斗射程口径.md`、`单兵制.md`、`战斗表现契约.md`、`../AGENTS.md` |
| **现行** | 与当前代码一致 | `concept.md`、`combat_formula.md`、`战斗与规划.md`、`architecture.md`、`debug-bridge.md`、`开发者编辑器.md`、`地图底壳与关卡组装.md`、`多敌人与意图与分伤.md`、`技能系统.md`、`编辑器资产同步.md`、`地图编辑器UI.md`、`UI风格.md`、`美术规范.md`、`短局-运营规则.md` |
| **现行·待修** | 有用，但口径有已知缺陷 | `性能基线.md`（headless、单一规模） |
| **设计** | 讲"为什么这么设计" | `反馈驱动战略_设计.md`、`程序化树木评估.md` |
| **历史快照** | 某一天实测或旧架构，数字/路径会过期 | `AI经济与等级排查报告.md`、`AI目标层观测.md`、`文件梳理与Agent协作方案.md`、`架构地图.md`、以及标了 `[DEPRECATED_LEGACY_DOC]` 的：`作战条令.md`、`verification.md`、`data-pipeline.md`、`野怪营地.md` |
| **外部评估** | 第三方框架调研 | `topics/qframework-assessment.md` |
| **音频** | 程序化音效（AudioStreamGenerator） | `audio-synth.md` |
| **索引** | 自动生成，不要手改 | `索引/文件索引.md`、`索引/测试索引.md` |

> 规则：新文档在标题下一行标 `> 状态：现行 / 设计 / 历史快照（日期）`。
> 历史快照只用来查"当时怎么想的"，不要用来推现在的数值/路径。

---

## 3. 代码索引（给 agent 的地图）

**代码地图以 `../AGENTS.md` 的目录地图为准**：`Game/` 现在只剩 `adapters/bridge.gd`，`Model/` 是纯 C# 规则内核，
`Screens/` 是表现与输入。旧的「模块 README / 历史自检」体系已随 2026-11-22 垂直切片删除。

`索引/文件索引.md` 由 `python Tools/生成文件索引.py` 生成：

- 每个文件的行数、`class_name`、`extends`、首条注释、preload 出入、自检入口；
- 健康指标：最大的 10 个文件、缺头注释数、私有字段读取/动态调用计数。

用法：**先 grep 索引，再决定打开哪个文件**；大文件只读函数头，不要通读。

新体检入口是 `run-game --check`（见 AGENTS.md）；`索引/测试索引.md` 只记录已删除的历史自检，不要再往里加。

重跑：

```powershell
python Tools/生成文件索引.py
python Tools/生成测试索引.py
```

---

## 4. 新 agent 的第一小时

1. 读 `../AGENTS.md`（5 分钟）：阅读协议、施工 13 条、验证命令、已迁走的决议台账。
   然后按任务加载 `spec/00_CONSTITUTION.md`（全文，必读）+ `spec/01` / `spec/02` 的相关章节。
2. 读 `concept.md` + `architecture.md`（15 分钟）：这是什么、东西在哪、哪些是欠账。
3. 按任务在 §1 找到对应文档，只读那一篇。
4. 用 `索引/文件索引.md` 定位 2–3 个文件，读函数头而不是全文。
5. 改完跑 `./Tools/run-game.ps1 --check`；提交前看 `git status`。

**不要做的事**：通读超大脚本（先 grep 索引再定位）；相信注释里的常数（历史上出现过注释与实现不符，以代码和断言为准）。
