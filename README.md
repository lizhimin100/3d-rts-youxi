# 战争原岛

**单通道 3D 长横道 + 规划阶段打牌/建造/升星三合一 + 60 秒单场自动战斗（单兵 · 零微操）**。
Godot 4.7 宿主 + **纯 C# 规则内核**（`Model/`，net8.0，零 Godot）。目标平台 **Steam + 低中端手机**。

> 工程约定与 AI 协作规则见 **[AGENTS.md](AGENTS.md)**；设计真相见 **[Documents/concept.md](Documents/concept.md)**；
> 战斗与距离换算见 **[Documents/combat_formula.md](Documents/combat_formula.md)**。

---

## 一、怎么跑

```powershell
./Tools/run-game.ps1 --import     # 新克隆/新增资源后扫一遍（会自动 dotnet build）
./Tools/run-game.ps1              # 正常启动（规划阶段 → 60 秒执行阶段）
```

`run-game` 会先 `dotnet build 战争原岛.csproj`（增量约 1~2 秒），再启动 Godot。
找 Godot 的顺序：`$env:GODOT_BIN` → 本机已知安装路径 → PATH。

---

## 二、操作（玩家是指挥官，不是操作员）

| 阶段 | 操作 |
|---|---|
| 规划 | **左键点牌 → 点棋盘格**，或**拖牌到格子**（建造/征召/策略共用一套） |
| 规划 | 左键点单位/格子：只读信息（属性、星级、粮食加成），**没有任何指令入口** |
| 规划 | 右下【结束规划】：锁手牌 → 全部飞进弃牌堆 → 换场进入 60 秒执行阶段 |
| 执行 | **只观察不下令**；点单位看只读信息；右键取消正在拖的牌 |
| 镜头 | 方向键平移 / 滚轮缩放 |

**胜负**：每轮 60 秒，一方全灭即收场；幸存单兵按 `base_damage` 结算基地血；敌人本体全灭 = 胜利。

---

## 三、当前实现

- **两阶段**：规划阶段世界完全暂停（打牌 = 建造 = 升星，三合一）；执行阶段单兵自动寻路、自动索敌。
- **资源**：局内只认 **CP**；`units.json.pop_weight` 是唯一权重（同时作人口计数与扣血权重）。
- **棋盘**：按列填满的 6×3 棋盘（`BoardArena`），开局 1 兵营 + 2 农场。
- **伤害**：6 步（命中 → 暴击 → 穿透 → 承伤 → 6×6 克制 → 最终），唯一实现在 `Model/Combat/CombatCalculator.cs`，表在 `Content/data/combat.json`。
- **敌人**：`Content/data/enemies.json` 定义 1~3 名本体，`levels.json` 的 `enemies[]` 编组；意图六型（attack / defend / buff / debuff / attack_buff / attack_defend）规划期明牌。
- **地图**：`Content/data/map_shells.json` + `player_layouts.json` + `enemy_encounters.json`；底壳编辑器在 `addons/map_shell_editor`，数据工作台在 `addons/war_island_editor`。

> 数值与内容全在 **[Content/data](Content/data)**；改数值不用改代码，见 **[AGENTS.md](AGENTS.md)** 硬约定 4 与 **[Documents/开发者编辑器.md](Documents/开发者编辑器.md)**。

---

## 四、工程结构

```
Engine/     自研引擎层：启动/存档/多语言/音频/对话/平台/调试接口（pin.json 锁定）
Model/      纯 C# 规则内核：R1 换算、伤害、经济、成长、可用性、确定性推演（零 Godot）
Screens/    3D 表现与输入：bridge/ hud/ world/ scenes/ ui/ editor/
Game/       过渡层：只剩 adapters/bridge.gd（GDScript → C# 唯一取桥口）
Content/    data/（JSON 唯一数值源）i18n/ keys/ art/ audio/ ui/
Tests/      checks/（--check）sim/（--simulate）
Tools/      run-game.ps1 / gen/ / build/ / qa/ migrate/
Documents/  concept.md / combat_formula.md / architecture.md / 开发者编辑器.md / 专题
addons/     数据工作台 + 3D 地图底壳编辑器（不进发行版）
```

依赖方向：`Screens → Game → (Model, Engine)`；`Model` 不依赖上层、不引用 Godot；`Engine` 不依赖玩法。
详见 **[Documents/architecture.md](Documents/architecture.md)**。

---

## 五、验证（全部无窗口，静音）

```powershell
./Tools/run-game.ps1 --check                  # 体检：数据/文案/资源/分层/距离铁律/存档隔离/发行门禁/文档
./Tools/run-game.ps1 --simulate --games=100   # 第 1 关 100 局，输出数值报告 + BAND 门禁
./Tools/run-game.ps1 --shot battle_plan       # 离屏截图（交互画面会真点一次并验状态）
./Tools/run-game.ps1 --round-test             # 半回合自检
```

通过判据：`--check` 退出码 0 且 `CHECK 通过 N 项 / 失败 0`；`--shot` 退出码 0 且 `SHOT PASS`；
`--simulate` 退出码 0 且有 `SIM {json}` + `BAND PASS`。

---

## 六、文档

- **[AGENTS.md](AGENTS.md)** —— 硬约定、验证命令、拍板记录（**先读这个**）。
- **[Documents/concept.md](Documents/concept.md)** —— 设计真相（已确认 / 建议 / 待决定）。
- **[Documents/combat_formula.md](Documents/combat_formula.md)** —— R1、伤害、护甲/克制、升星。
- **[Documents/architecture.md](Documents/architecture.md)** —— 分层、数据流、检查覆盖。
- **[Documents/开发者编辑器.md](Documents/开发者编辑器.md)** —— 数据工作台（改数值/文案的唯一写入口）。
- **[Documents/debug-bridge.md](Documents/debug-bridge.md)** —— 127.0.0.1 调试接口。
- **[Documents/README.md](Documents/README.md)** —— 文档总入口（按任务路由）。

---

## 七、美术复现

单位/自然物由 `Tools/建模/*.py` 在 Blender 里程序化生成；建筑来自项目内资产包。

```powershell
& 'E:\tmp\blender_ok\blender.exe' -b --factory-startup --python Tools\建模\build_农民.py
```

生成 GLB 后拷进 `Content/art/模型/`，跑 `./Tools/run-game.ps1 --import`。
（本机 Blender 必须用 `E:\tmp\blender_ok\blender.exe` 这份全量副本；这是环境约束，不是设计选择。）
