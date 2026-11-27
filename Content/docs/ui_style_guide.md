# UI 风格指南 · 战盘控制台（2026-11-27 重构）

> 母版：`Screens/hud/战斗倒计时.tscn` 的 `Plate`（制作人已认可的那块深色暖金底框）。
> 共享样式：`Content/ui/styles/*.tres`（全部是 `StyleBoxFlat`，制作人可直接在编辑器里调色/调圆角）。
> 主题变体：`Content/ui/main_theme.tres`（只放**文字**颜色与字号，面板样式一律走上面的 `.tres`）。
> 陈列室：`Screens/ui/ThemeShowcase.tscn`（`run-game --shot theme 输出.png`）。

---

## 1. 一句话口径

**贴边锚定 + 独立小板 + 内嵌凹槽**：HUD 不再是一堆"浮在屏幕上的提示弹窗"，
而是**贴着屏幕四边、像战盘控制台一样长出来**的三段顶栏与两块底角底座；
面板内部必须有"主底板 / 内嵌槽 / 焦点徽章"三层，不许糊成一块。

## 2. 母版参数（从 `战斗倒计时.tscn` 的 Plate 提取）

| 项 | 值 | 说明 |
| --- | --- | --- |
| 主底色 | `#16120F` @ 86% | 暖黑（不是纯黑），透出一点 3D 战场 |
| 主描边 | `#D9B55C` @ 55% | 2px 暖金细描边，母版同款 |
| 圆角 | 18（浮窗）/ 14~16（贴边内侧）/ 0（贴屏那几条边） | 贴边处必须直角，否则像贴纸 |
| 阴影 | `#0F0B08` @ 45%，16px，offset (0,4) | 柔和外扩，不用纯黑硬阴影 |

对应资源：`hud_plate.tres`（浮窗/倒计时）、`hud_dock_top_left/center/right.tres`（顶栏三段）、
`hud_dock_left/right.tres`（底部左右底座）、`hud_inset.tres`（内嵌凹槽）、
`hud_slot_narrow.tres`（卷轴窄槽）、`cp_orb.tres`（CP 能量球）、
`action_btn_normal/hover/pressed.tres`（结束规划主按钮三态）、`ghost_btn_hover.tres`（幽灵键悬停）、
`status_chip.tres`（状态圆标底）、`card_band_*.tres`（卡牌大类色条）。

## 3. 克制的 60 / 30 / 10 色板（深色版）

### 60% —— 主底板与内嵌层（暖黑）

| 名称 | Hex | 用途 |
| --- | --- | --- |
| `plate_0` 主底板 | `#16120F` | 顶栏三段 / 底部底座 / 浮窗 / 倒计时 |
| `plate_1` 内嵌槽 | `#080706` | 人口 / 抽牌堆 / 弃牌堆 / 卷轴槽（比底板深一阶） |
| `plate_2` 槽边 | `#4A3F2E` | 内嵌槽的细亮边（1px，制造"凹进去"的立体感） |

### 30% —— 文字与辅助线（暖白）

| 名称 | Hex | 对比度（对 `plate_0`） | 用途 |
| --- | --- | --- | --- |
| `ink` 正文 | `#F2EFE3` | **13.8 : 1** | 标题、数值、按钮字 |
| `ink_soft` 次级 | `#B8AE9B` | 7.2 : 1 | 说明、状态名、阶段 |
| `ink_dim` 角标 | `#8A8272` | 4.6 : 1 | 极短标签（抽 / 弃 / 人口） |

### 10% —— 语义焦点色（只给状态，不给装饰）

| 名称 | Hex | 语义 | 用法 |
| --- | --- | --- | --- |
| `gold` 暖金 | `#D9B55C` | 主描边 / 焦点 | 顶栏描边、倒计时边 |
| `gold_hi` 亮金 | `#F0C86A` | **CP 能量球 / 结束规划按钮** | 玩家一眼锁定"还能打几张牌" |
| `gold_deep` 数值金 | `#B8862A` | 金色实心块（按下态） | 按钮按下、CP 球的暗部 |
| `hp` 暖红 | `#E06752` | 基地血量 | 顶左血量数字 / 低血警告 |
| `coin` 金黄 | `#F2CA5C` | 金币 | 顶左金币 |
| `pop` 青白 | `#B3DAE8` | 人口 | 左下人口读数 |
| `pile` 钢蓝 | `#6C8FBF` | 抽牌堆角标 | 抽牌图标 |
| `discard` 暗紫 | `#8C6FA8` | 弃牌堆角标 | 弃牌图标 |

### 卡牌大类语义色（`card_band_*.tres` + 卡面描边）

| 大类 | Hex | 备注 |
| --- | --- | --- |
| `recruit` 征召 | `#4C8ECB` 钢蓝 | 顶部 5px 色条 + 卡面描边 |
| `build` 建造 | `#C08A4E` 暖铜 | 同上 |
| `strategy` 策略 | `#8E7BC0` 秘银紫 | 同上 |
| `general` 通用 | `#E3D3A6` 象牙金 | 同上 |

> 卡面本体仍是**浅色纸**（`#F3ECDD`）：字最清楚，也让手牌在深色 HUD 上"跳出来"。
> 费用徽章：可打 = 暖金实心 + 深墨字（6.9 : 1）；CP 不够 = 暗铜 + 灰字（读作"现在打不出"）。

### 禁用 / 悬停 / 按下的推导

- 悬停：主按钮底色 `#F2CD6F`，外发光 +8%；幽灵键浮出 `#F0C86A` @16% 底。
- 按下：主按钮压到 `#B8862A`，描边 2px，整体 scale 0.975（手感，不是变色）。
- 禁用：底色 ×0.55 alpha、字 `#7E7666`；**不要**用纯灰。

---

## 4. 字体与栅格

| 档位 | 字号 | 主题类型 | 场景 |
| --- | --- | --- | --- |
| 标题 | **28** | `TitleLabel` / `HeaderLabel` | 结算标题、陈列室大标题 |
| 正文 | **18** | `Label` / `Button` | 按钮、正文 |
| 角标 | **14** | `CaptionLabel` | 顶部阶段/计时 |
| 战场专用 | 20 / 15 / 13 / 12 / 11 | `BattleTitle` / `BattleLabel` / `BattleCaption` / `BattleDim` / `BattleValue` | 战役 HUD 的贴边栏与卡面（深色底专用变体） |

- 栅格 **8px**；圆角：浮窗 18、底座内侧 14~16、内嵌槽 8、按钮 10、圆标 64（= 正圆）。
- 描边：贴边栏 1px、浮窗/倒计时 2px、按钮 1px（按下 2px）、圆标 2px（负面状态）/1px（正面）。
- 底板 alpha：贴边 0.90~0.94、浮窗 0.86、CP 球 0.98。
- 1600×720（逻辑 2400×1080 拉伸）：三档字号落到屏幕上是 23.3 / 15 / 11.7 px；
  战役 HUD 的 11~13px 角标只承载"抽/弃/人口"这类**不承载操作**的信息。

---

## 5. HUD 分区（`Screens/hud/战役HUD.tscn`）

| 分区 | 节点 | 贴边方式 | 内容 |
| --- | --- | --- | --- |
| 顶左 | `TopLeftDock` | 贴左上（顶/左直角） | 头像 + 玩家名 + 红心血量 + 金币 + 3 个卷轴窄槽 |
| 顶中 | `TopCenterDock` | 贴顶（顶部直角） | `R1 · 规划 · 计时` + 极简敌方出兵图标条（最多 3 兵种 + 人数） |
| 顶右 | `TopRightDock` | 贴右上 | 地图图标键（幽灵按钮） |
| 左下 | `BottomLeftPanel` + `CpOrb` | 贴左下（左/下直角） | **CP 能量球半嵌在底座上方**；下栏两块独立内嵌小板：人口 / 抽牌堆 |
| 右下 | `BottomRightPanel` | 贴右下（右/下直角） | 结束规划暖金主按钮（悬停/按下微动效）+ 倍速 + 弃牌堆内嵌小板 |
| 中间 | `HandArea` + `CardAnimationLayer` | 底边中段 | 扇形手牌（transform 只归动画层） |
| 浮窗 | `UnitInfo` / `Toast` / `ResultPanel` | 居中/底部 | 只读信息、1 秒级提示、结算 |

**全局去说明文字**：界面只有「图标 + 数字 + 极短标签」，没有常驻教学句；
非法操作（CP 不足 / 目标不合法）才弹 1 秒 Toast。战斗倒计时只有 `3 → 2 → 1 → 开战！`。

---

## 6. 要微调，改这几个地方

1. **整体色温**：`Content/ui/styles/hud_plate.tres` 的 `bg_color` → 所有贴边底座按 ±4% 明度跟。
2. **CP 球/主按钮**：`cp_orb.tres`、`action_btn_*.tres` 三个文件。
3. **内嵌槽深浅**：`hud_inset.tres` 的 `bg_color`（越深越"凹"）与 `border_color`（亮边）。
4. **字色/字号**：`main_theme.tres` 里的 `BattleLabel` / `BattleCaption` / `BattleDim` / `BattleValue`。
5. **卡牌大类色**：`card_band_recruit/build/strategy/general.tres` + `战役HUD.gd` 的 `_card_tint()` 返回的 Hex
   （两处必须一致：色条用资源，描边用 Hex）。
6. **状态圆标**：`status_chip.tres`（形状）+ `Content/data/status_effects.json`（每个状态的 badge/border）。

改完跑：

```powershell
./Tools/run-game.ps1 --shot battle_plan  .artifacts/shots/battle_plan_1920x1080.png --shot-res=1920x1080
./Tools/run-game.ps1 --shot battle_plan  .artifacts/shots/battle_plan_1600x720.png  --shot-res=1600x720
./Tools/run-game.ps1 --shot theme        .artifacts/shots/theme_1920x1080.png       --shot-res=1920x1080
```

---

## 7. 与旧"温润木石风"的关系

- 旧浅色主题（`#E9DFCB` 米色底 + 深棕字）是 2026-11-22 的"温润木石风"，已被本轮**深色战盘**取代：
  浅色底压不住 3D 战场，所有面板都像"钉在屏幕上的提示弹窗"。
- `main_theme.tres` 仍保留旧的 `HudPanel` / `FloatPanel` / `CardPanel` 等变体：
  数据工作台（`Screens/editor/*`）与主题陈列室还在用它们，**不要把这几处一并改深**。
- 战役 HUD 只用 `Battle*` 文字变体 + `Content/ui/styles/*.tres` 面板样式；
  两套配色互不干扰，改动互不影响。
