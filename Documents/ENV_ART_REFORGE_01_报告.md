# ENV_ART_REFORGE_01 · 环境美术重铸（P1）交付报告

- 日期：2026-12-25
- 范围：`TrainingGround_9TileCamp`（演兵场九格营地）+ `SunnyHills_Battlefield`（`hills_theme.tres` / `hills_sunny`）
- 源资产：`E:\原岛崛起-3D模型` 候选交付（G01A 地表/草丛、R01A 岩石、F00C 树木）
- 基线提交：`cae8094`（CAMP_REFORGE_07 收尾）→ 本单提交见文末「提交记录」
- **数值 diff（P0-1）：0 改动**。`Content/data/` 下仅 `juice_config.json`（视觉旋钮 `camp_stage`）与 `screens.json`（新增 6 条验收配方）有改动；`units / planning / combat / levels / enemies / battle / status_effects / talents / scrolls / events / techs / enchantments / relics / map_shells / run_config` 全部 0 行改动。

---

## 1. PREFLIGHT_AUDIT_SUMMARY & REPLACEMENT_MAP

### 1.1 源仓审计（`E:\原岛崛起-3D模型`）

- **D-01**：候选交付目录 **无 `MANIFEST.md`**（全仓只有 `批次记录/B01/MANIFEST.md`）。改以 `CURRENT.md` + `批次记录/{G01A,R01A}/` + GLB 二进制实测（bbox / 三角面 / 材质 / 顶点属性）为准，差异如实记录。
- 实测摘要（tris / Y 范围 = 地面埋入深度）：

| 资产 | tris | Y 范围 (m) | 材质/贴图 | 备注 |
|---|---:|---|---|---|
| 岩石 ROCK_A / B / C | 188 / 300 / 200 | −0.194..0.830 / −0.310..2.380 / −0.231..1.360 | 1 mat / 2 tex | 原点=地面；埋入 0.19/0.31/0.23 |
| Chip / Flake | 72 / 44 | −0.092..0.380 / −0.062..0.230 | 1 / 2 | ≤0.4m 小石 |
| Crown / Strike / Shoal | 804 / 504 / 504 | −0.310..2.380 / −0.231..1.360 | 4~5 mat / 7 节点 | 4m 内组合露头，无地面 |
| F00C Oak / Fir | 8540 / 6210 | 0..6.180 / 0..6.950 | 2 mat / 1 贴图（alpha MASK 双面 + COLOR_0） | 树根原点 |
| G01A Fan / Clover / Rush / Oat / Star | 50 / 63 / 65 / 171 / 97 | −0.009..0.116~0.521 | 1 mat / 0 tex（顶点色，双面） | 根底下插 9mm |
| G01A 地表 Grass/Dry/Wet | — | 512×512 × (Base+ORM) | sRGB Base + 线性 ORM(G=粗糙度, R=255, B=0) | 4m 样面 |

- 地表实测：Grass_Base mean RGB=(146.5,177.9,79.4)（偏亮偏黄绿）；Dry=(196.4,148.9,95.2)；Wet=(130.1,94.6,68.0)；ORM 粗糙度：Grass 0.91 / Dry 0.84 / **Wet 0.46**（必须抬下限，否则湿土出塑料高光）。
- **D-02**：G01A 地表只交 Base + ORM，**未交 Normal 贴图**。→ 迁移着色器不做假法线，地面层次来自 albedo/roughness 分层 + 光照与多网格草；报告如实标注。
- **D-03**：`候选交付/G01A/Field.glb`（32×32m 静态展示地形，固定桥/静态水）按 INV[02] **禁止使用**，未拷入；只迁移其 `Field.gdshader` 的采样口径（world XZ UV、Base sRGB + ORM 线性 G=粗糙度）。
- **D-04**：F00C 附带 `Rock/Shelf/Spire`（Gneiss，无贴图）不在任务池，不接入；**D-05**：`F00A/Bridge.glb` 属 Phase-4A 钩子，不接入。

### 1.2 游戏仓依赖快照（改前）

- **演兵场（规划 9 格）**：`Screens/world/battle/规划棋盘场景.gd` 生成 `Terrain` 节点挂 `演兵场.gd`；地面 `PlaneMesh(Y=0)` + `Content/art/材质/stage_ground_planning.tres` → `stage_ground.gdshader`（`stage_mode=0`，5 张 `美术/地形纹理/*.png`）；摆件 `juice_config.camp_stage.props`（8 件 `美术/装饰品/夯土棋盘/*.glb` + 军旗 + 营火）；自然物 = `RtsDecorLib.scatter` → `ProcProp` 程序化 MultiMesh。
- **丘陵战场（SunnyHills）**：`中立战斗场景.gd` 生成 `BattleTerrain` 挂 `战场丘陵.gd`；地面 `PlaneMesh(Y=0)` + `hills_theme.tres › ground_material = stage_ground_hills_default.tres`（`stage_mode=1`）；主题池 `StageThemeConfig`（5 贴图 + 6 摆件：`美术/装饰品/丘陵/{cliff_large,cliff_medium,bush_low,ruin_milestone,tree_pine_a,tree_broadleaf_b}.glb`）；4 套变体 `StageVariantConfig`（`hills_sunny/pass/ruins/overcast`）+ `StageVariantLibrary` 路由；光照 `战役环境.gd`。
- **相机**：规划默认俯角 58°（`planning.json › board.framing`，FOV 42）；战斗默认 42°（`battle.json › map.camera`，FOV 45）；截图机位 `apply_shot_camera({focus,dist,pitch,yaw})` 支持 35/45/55°。
- **碰撞 / 导航**：`战场丘陵.gd` / `演兵场.gd` / `单兵层.gd` 内 **0 处** StaticBody / CollisionShape / NavigationRegion；`height_at()` 恒 0；单兵寻路与站位全部在 C# Model 的 XZ lane 数值里。→ 「视觉岩石足迹 ↔ 导航障碍同步」在本项目的正确实现 = **空间硬隔离**（岩/树/草丛实例全部拒在行军带与 9 格 pad 之外），不是物理体。
- **清单 / 注册机制**：`Content/manifest.json`（`gen_manifest.py`）、`Content/keys/assets.json`（`gen_asset_keys.py`）、`Content/i18n/legacy_budget.json`（`gen_i18n_budget.py`）均已重生成；`Engine/` 未改（pin 不动）。回滚点：`cae8094`。

### 1.3 PREFLIGHT_REPLACEMENT_MAP（旧 → 新，全部 `res://`）

| 旧引用 | 消费方 | 新资源 |
|---|---|---|
| `美术/地形纹理/grass_muted.png` | stage_ground_*.tres、hills_theme.tres | `美术/环境重铸01/地表纹理/Grass_Base.png` + `Grass_ORM.png` |
| `美术/地形纹理/dirt_base.png`、`dirt_cracked.png` | 同上 | `.../Dry_Base.png` + `Dry_ORM.png` |
| `美术/地形纹理/rock_ground.png`、`road_flagstone.png` | 同上 | `.../Wet_Base.png` + `Wet_ORM.png`（低地湿土）+ Dry（古道/裸土） |
| `美术/装饰品/丘陵/hills_cliff_large.glb`、`hills_cliff_medium.glb` | hills_theme.tres | `美术/环境重铸01/岩石/{ROCK_B,Crown,Strike,Shoal,ROCK_C}.glb` |
| `美术/装饰品/丘陵/hills_bush_low.glb` | hills_theme.tres | `美术/环境重铸01/草丛/{Fan,Clover,Rush,Oat,Star}.glb`（MultiMesh） |
| `美术/装饰品/丘陵/hills_tree_pine_a.glb`、`hills_tree_broadleaf_b.glb` | hills_theme.tres | `美术/环境重铸01/树木/{Fir,Oak}.glb` |
| `美术/装饰品/丘陵/hills_ruin_milestone.glb` | hills_theme.tres（仅 ruins 变体） | 退役（其它主题不在本单范围；仅迁移字段，不重做遗迹） |
| ProcProp 程序化岩 / 草 | 演兵场.gd / 战场丘陵.gd | R01A GLB ×8 + `EnvGrassField`（G01A ×5） |
| `stage_ground.gdshader`（5 张 4 通道贴图） | stage_ground_*.tres | **原地迁移**为 Grass/Dry/Wet 三层 PBR（6 贴图 + 3 遮罩 + 抗平铺） |
| StageThemeConfig（5 tex + 6 prop） | hills_theme.tres + 4 变体 | 6 PBR 贴图 + 15 摆件池（岩 8 / 树 2 / 草 5） |

---

## 2. DELIVERED_ARTIFACTS_TABLE

### 2.1 新落库资产（`美术/环境重铸01/`，21 个源文件 + Godot `.import` / 自动抽出的 GLB 贴图）

| 目录 | 文件 | 导入规范化 |
|---|---|---|
| `美术/环境重铸01/地表纹理/` | Grass_Base/Grass_ORM/Dry_Base/Dry_ORM/Wet_Base/Wet_ORM (.png) | Base：VRAM 压缩 + high_quality + mipmap + anisotropic（着色器 `source_color` 采样）；ORM：压缩模式 0（无损，禁用色度有损）+ mipmap，线性采样（G=粗糙度） |
| `美术/环境重铸01/岩石/` | ROCK_A/ROCK_B/ROCK_C/Chip/Flake/Shoal/Crown/Strike (.glb) | 引擎导入（原点=地面，负 Y 埋入自带） |
| `美术/环境重铸01/树木/` | Oak.glb / Fir.glb | alpha MASK + 双面（引擎导入保留 `doubleSided`），叶图自动抽出 `Oak_OakSpray.png` / `Fir_FirSpray.png` |
| `美术/环境重铸01/草丛/` | Fan/Clover/Rush/Oat/Star (.glb) | 顶点色、双面、无贴图（自绘 `env_grass_wind.gdshader` 接管 ALBEDO=COLOR） |
| 禁止项 | `Field.glb` / `Field.gdshader` / `F00A` / `.blend` / 预览图 | **未拷入**（`--check` 有文件存在性 + `res://...Field.glb` 引用级扫描双断言） |

### 2.2 迁移 / 新增代码与材质

| 路径 | 动作 | 说明 |
|---|---|---|
| `Content/art/着色器/stage_ground.gdshader` | **原地迁移 v2** | 三层 PBR（Grass/Dry/Wet × Base+ORM）、双频世界采样（1.0×/1.37×+旋转解相关）抗平铺、低频反照率扰动、三遮罩（伪坡地裸土 / 营地 9 格 pad+土路 / 低地湿土）、`grass_val_mult` 等调参 uniform、`ROUGHNESS=clamp(rough+roughness_bias, roughness_floor, 1.0)`、`SPECULAR=0.04`、`METALLIC=0`、albedo≤0.95 |
| `Content/art/着色器/env_grass_wind.gdshader` | 新增 | 草丛合批材质：`cull_disabled`，ALBEDO=顶点色×tint×value_mult，`h²` 权重微风摆，ROUGHNESS 0.95 |
| `Content/art/材质/stage_ground_planning.tres` | 重写 | 绑定 6 张新 PBR + `stage_mode=0` + 营地图层/调参 uniform |
| `Content/art/材质/stage_ground_hills_default.tres` | 重写 | 绑定 6 张新 PBR + `stage_mode=1` + 丘陵调参 |
| `Screens/world/art/环境重铸.gd` | 新增 `class_name EnvReforge` | 新资产市集：`rock()/tree()/grass()/grass_pool()`、`place()`（y 恒 0）、`visual_aabb()`、`footprint_xz()`（真实网格并集占地） |
| `Screens/world/art/草丛散布.gd` | 新增 `class_name EnvGrassField` | G01A 五变体 MultiMesh：`@export grass_density_mult / grass_scale_range / exclude_rects / restrain_rects / cluster_centers / wind_strength…`；`instance_points()` 供无头自检；`cast_shadow=false`；风摆 `material_override` |
| `Screens/world/battle/演兵场.gd` | 重写自然层 | 三环（内环 Chip/Flake、中环 R01A 单体+露头、外环 F00C 林缘）+ `EnvGrassField`（硬禁区=9 格 pad+摆件/岩/树干真实占地；克制区=棋盘外扩 1.8m）；旧 8 件摆件/军旗/营火/建筑全部保留；新增九格容器钩子（见 §6） |
| `Screens/world/battle/战场丘陵.gd` | 重写舞台 | 新 PBR 地面；露头环（Crown/ROCK_B/Strike/ROCK_B/Shoal 交替）+ 单体 ROCK_A/C + 岩脚 Chip/Flake + F00C Oak/Fir 树簇（纵深林带/两翼）+ G01A 草丛（战场矩形=克制区，环带/岩脚/树根=成簇）；战旗保留 |
| `Screens/world/stage/StageThemeConfig.gd` | 字段迁移 | 6 贴图 + 15 摆件（岩 8 / 树 2 / 草 5）；`texture_count()`=6、`prop_count()`=15 |
| `Screens/world/stage/StageVariantConfig.gd` | 字段迁移 | 新 ground uniform 组（grass_val/sat、dry_slope_threshold、macro_variation_strength、roughness_bias、wet_edge_strength…）+ 新摆件计数（outcrop_count/rock_count/pebble_count/tree_count/tree_scale_mult/grass_*） |
| `Screens/world/stage/presets/hills_theme.tres` | 重写 | 新主题池（6 tex + 15 prop，`grass_variants` 5 件） |
| `.../presets/hills_sunny.tres` | **重校** | 主光 −48° 俯角 / 暖白 `#FFE8C8` / 1.32 能量 / 软阴 `blur 1.05` + 冷天补光；ACES 曝光 1.0 / 对比 1.05 / 饱和 0.98；地面/摆件新参数（见 §5） |
| `.../presets/hills_pass.tres`、`hills_ruins.tres`、`hills_overcast.tres` | 仅 schema 迁移 | 光/雾/配色数值原样保留，计数与地面 uniform 映射到新字段；**不在本单验收范围**（未重新做视觉验收） |
| `Screens/world/art/树木样式对比.gd` | 更新 2 个常量 | 旧丘陵树 GLB → `F00C Fir/Oak`（开发对比台，不进正式局） |
| `Screens/world/battle/战役战场.gd` | 小改 | `_visual_ok()` `tex=5`→`tex=6`；新增 `debug_env_perf()` 性能遥测探针（FPS / draw calls / primitives / VRAM / terrain 探针） |
| `Screens/world/battle/中立战斗场景.gd`、`.tscn` | **未改** | 场景/节点名/接口全保（`BattleTerrain` / `terrain` / `height_at` / `material_report`） |
| `Tests/checks/check_all.gd` | 更新 + 新增 | 旧舞台断言改写 + 新 `_check_env_reforge()`（见 §3） |
| `Tests/checks/shot_runner.gd` | 小改 | 新增 `hide_ui_late`（拖牌完再收 HUD）/ `dismiss_tooltips`（收起 Godot 默认 tooltip 弹窗，合成鼠标事件不会触发 OS 级移出）/ `map_click` 清残留浮窗；用法示例去掉 `D:/x.png` 绝对路径字样 |
| `Content/data/juice_config.json` | `camp_stage` | `ground` 全量新 uniform；`nature` = rocks(12)/pebbles(16)/trees(13)/grass 配置（全部世界米坐标） |
| `Content/data/screens.json` | 新增 6 配方 | `env01_shot01_camp_overview` … `env01_shot06_ground_pbr_closeup`（均带断言与 perf 遥测） |
| `Content/manifest.json` / `Content/keys/assets.json` / `Content/i18n/legacy_budget.json` | 重生成 | 由 `gen_manifest.py` / `gen_asset_keys.py` / `gen_i18n_budget.py` 产出 |

> 未重建任何 `.tscn`：营地/战场的节点结构原本就是运行时程序化搭建（`规划棋盘场景.gd` / `中立战斗场景.gd` 生成 `Terrain`/`BattleTerrain`），本次全部保持，仅替换其内部构建逻辑。

---

## 3. VERIFICATION_GATE_RESULTS

### V01 · RUNTIME_HEALTH —— **PASS**
- 6 张验收截图均以 Forward+ / Vulkan / 1920×1080 离屏真实渲染：逐日志扫描 `^ERROR` / `SCRIPT ERROR` / `Parse Error` / `Failed to load` / shader error-warning → **全部 0**。
- `--check` 「硬路径都指向真实文件（preload / ext_resource / 自动加载 **609 条**）」→ OK（0 dangling UID）。

### V02 · GAMEPLAY_REGRESSION_LOOP —— **PASS**
- `--check`：**CHECK PASS 1195 / FAIL 0**（基线 1163 → +32 条，其中含新 `_check_env_reforge()` 一组）。
- `--shot reforge07_expedition_loop` → **SHOT PASS**：RunRoot 真点首场战斗节点 → 空 9 格营地（5 手牌/3 蓝图）→ 真实拖蓝图建兵营/农场/哨塔 → 真拖训练牌（农场给养 4+2=6 兵）→ 真拖防守牌立塔 → 真点结束规划 → 3 秒布阵 → 自动战斗终局 → 幸存人口=分伤池 12 → 真实分配 + 确认轰击（60→48）→ 重复确认幂等 → 下一轮规划。
- `--shot reforge07_real_flow`、`reforge07_mixed_formation`、`camp_grid9` → 全部 **SHOT PASS**（9 格落位/空间探针 `n=6 inside=6/6 space_ok=1`、`build_count=3`、`army_units` 演进正常）。
- `--simulate --games=100`：`ok=true`，0 崩溃 / 0 脚本错误；只读观测：`wins=0 / losses=100`（胜率 0%，`round_seconds_p50=20.3`）——沿用基线 `CAMP_REFORGE_07` 已知 BALANCE 观测（P0-9：只记录、不调参）。
- 摆件与路径无耦合回归：撞点/卡位 0（`_check_env_reforge` 运行时断言：草丛实例落入硬禁区 0（练营/丘陵），岩石/树与行军带交集 0；`planning_probe all_9=1` 等原有取景断言在默认机位下保持）。

### V03 · ZERO_ABS_PATH_SCAN —— **PASS（abs_path_hits == 0）**
- 对 `cae8094` 以来 **全部新增/修改的 14 个文本文件**（.gd/.cs/.tscn/.tres/.gdshader/.json/.py/.ps1/.md/.cfg）执行 `(?<![A-Za-z0-9_])[A-Za-z]:[\\/]|/Users/|/home/|/Volumes/` 扫描：**hits = 0**。
- `--check` 内置新断言「环境源文件零绝对路径（11 个文件）」→ OK；`res://...Field.glb` 引用级扫描（5 个目录）→ 0 命中；资产目录 `美术/环境重铸01/` 内无 `.blend` / 预览 / 临时 QA 文件。

### V04 · PERF_TELEMETRY（1920×1080 / Forward+ / RTX 5060 / offscreen，运行时真值）

| 场景 | FPS | Draw Calls | Primitives | VRAM | 纹理显存 | 缓冲显存 | 草丛 MultiMesh 实例 | 批次 | 岩 / 碎石 / 树 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---|
| 规划演兵场（SHOT_01，9 格 + 摆件 + 三环） | 58.0 | 499 | 408,478 | 503.1 MB | 426.0 MB | 42.0 MB | 1,091 | 5 | 12 / 16 / 13 |
| 丘陵会战（SHOT_03/05，42m 战场 + 双方军团 + 3 塔） | 52.0 | 701 | 637,220 | 510.1 MB | 430.6 MB | 44.4 MB | 1,008 | 5 | 24 / 22 / 16 |

> 数值来自 `战役战场.debug_env_perf()`（`Performance` 帧级监视器 + `terrain_probe`）。草丛批次数恒为 5（G01A 五变体各一条 MultiMesh）；岩石/树/草全为共享 GLB 实例，无逐件独立材质开销；纹理显存主要为引擎全局贴图池（新增 6 张 512² 地面 PBR 合计 < 1 MB VRAM 量级）。

### 新增自检（`--check` 内，全部运行时真值 + 正控）
1. P1 资产 21 件落库；Field.glb 不存在且零引用；环境源文件 0 绝对路径。
2. 两份地面材质：6 张 PBR 全绑、`stage_mode` 与文件一致、shader 指向 `stage_ground.gdshader`、贴图来自 `美术/环境重铸01/地表纹理`、`roughness_floor ≥ 0.70`；着色器含 7m 尺度/双模式/双频抗平铺/三遮罩/五项调参 uniform/哑光钳位。
3. 演兵场真跑：探针 `stage=1 mode=0 shader=1 tex=6 tiles=9 batches=5 glued=no`；数量 `rock=12 pebble=16 tree=13 grass≥500`；九格容器 `Tile_A1..B4` 位置（A2 = (-78.7, -4.15)）；`mount_natural_tile` 挂载可用；`refresh_camp_ground_mask` 可调；岩石世界 AABB 最低 < −0.05m（负 Y 埋入）、树根 |y|<0.02；岩/树不侵入棋盘；南侧走廊（z>9 树 / 棋盘前方走廊高岩）0 侵入；F00C 树高 ÷ 兵营 2.26m ∈ [1.5, 2.6]；草丛硬禁区命中 0（正控：克制区仍可数到短草 > 0）；`grass_density_mult` 0.5 → 实例约减半。
4. `EnvGrassField` 独立反验：空禁区命中 24 > 0；设 5×5 禁区后命中 0；同 seed 重建首实例完全一致。
5. 丘陵舞台真跑（`中立战斗场景.tscn` + hills_sunny）：探针 `mode=1 shader=1 tex=6 batches=5 glued=no variant=hills_sunny`；岩+树全部在行军带（两部署线 ±1m × |z|≤10.5m）之外（侵入 0，正控交集测量有效）；全部岩/树接地/埋入（浮空 0）；草丛 1,008 簇落入岩脚/树根硬禁区 0；克制区密度 0.14 / 缩放 0.60 / 中心 ≥30；纵深林带（|z|>18）树 ≥ 6。

### 反着验（故意改坏 → 断言必须打红 → 改回）
| 变异 | 结果 | 打红断言 |
|---|---|---|
| R1 解绑 `tex_wet_orm` | FAIL 2 | 6 张 PBR 贴图绑上（实测 5/6）+ 演兵场探针 `tex=6` |
| R2 树挪进南侧走廊（z=11.0 / 或 x=-70,z=10.5） | FAIL 1 | 演兵场南侧相机走廊零高岩/高树 |
| R3 `EnvGrassField._in_any` 恒 false（禁区失效） | FAIL 3 | 演兵场草丛命中 490；EnvGrassField 正反验；丘陵草丛命中 309 |
| R4 丘陵材质 `stage_mode` 1→0 | FAIL 2 | 丘陵默认 stage_mode=1；4 变体 stage_mode=1 |
| R5 `roughness_floor` 0.74→0.40 | FAIL 1 | 粗糙度下限 ≥ 0.70 |

---

## 4. SIX_RUNTIME_SCREENSHOTS（1920×1080 · Forward+ 实机，非编辑器线框）

> 路径统一在 `.artifacts/shots/`（`run-game.ps1 --shot <名>` 可复现）。全部由运行时配方真实拖放/点击+断言驱动，不是摆拍。

- **SHOT_01 · `env01_shot01_camp_overview.png`** — TrainingGround 全景（45° 俯角 / 48m）：3 次真实蓝图拖放后的 9 格营地：新 PBR 草地/夯土 pad+中线/入口土路、R01A 中环岩石、F00C 北/东/西林缘、G01A MultiMesh 草丛（5 批 1,091 簇）、旧摆件/营火/军旗与 3 座旧建筑原位保留。断言：`terrain_probe stage=1 mode=0 shader=1 tex=6 props=17 banner=1 fire=1 rock=12 pebble=16 tree=13 grass=1091 batches=5 tiles=9 glued=no kit=1`、`env_perf_probe`。
- **SHOT_02 · `env01_shot02_scale_closeup.png`** — 尺度压迫近景（36° / 18m，HUD 已收）：旧兵营 2.26m + 6 名 1.75m 方块步兵 + F00C 树 + R01A ROCK_C/ROCK_B + G01A 草丛同框；断言 `army_units=6`、`rock=12 tree=13` 探针。
- **SHOT_03 · `env01_shot03_hills_battle.png`** — SunnyHills 会战可读性（45° / 35m，hills_theme/hills_sunny）：3★兵营+3★农场产 10 名步兵 + 防御塔 对 8 敌在中央古道交战；新 PBR 草地/古道/坡缘裸土、环带岩石露头、外圈树簇；断言 `stage_probe=hills_sunny`、`battle_phase=combat_active`、`reforge07_probe phase=combat_active`、`terrain_probe mode=1 ... rock=24 pebble=22 tree=16 grass=1008 batches=5`。
- **SHOT_04 · `env01_shot04_low_angle_audit.png`** — 低角度穿帮审计（35° / 27m，HUD 已收）：斜掠远翼岩环与树簇 —— 岩石负 Y 埋入无浮空底边（运行时断言全量 AABB 最低 < −0.05m）、F00C 树冠双面+alpha MASK 无背面破洞、树根 y≈0。
- **SHOT_05 · `env01_shot05_high_angle_audit.png`** — 高角度抗平铺审计（55° / 44m）：大片草地/古道/裸土/低地湿土同屏 —— 双频世界采样 + 低频扰动下无贴图格纹、无高频噪点（同屏可见全部 3 层 blend 与草丛簇）。
- **SHOT_06 · `env01_shot06_ground_pbr_closeup.png`** — 地表 PBR 微距（40° / 18m，HUD 已收）：营地西南角 —— Grass 主草 / Dry 夯土 pad 软噪声边 / Wet 低地湿土过渡三层混合 + ORM 粗糙度层次（wet 原 0.46 已抬到 ≥0.74 哑光）+ G01A 草丛落位（不进 pad）+ 岩脚碎石与树根。

---

## 5. EXPOSED_TUNING_PARAMS（周末高配桌面签核用）

### 5.1 地面着色器 uniform（`Content/art/着色器/stage_ground.gdshader`，真值写在各 `.tres` / `juice_config.json` / `hills_sunny.tres`）
- 核心调参：`grass_val_mult` / `grass_sat_mult`（草层明度/饱和校准）、`dry_val_mult` / `dry_sat_mult`、`wet_val_mult` / `wet_sat_mult`、`macro_variation_strength`（低频破格）、`dry_slope_threshold`（坡地裸土阈值，hills）、`roughness_bias`、`roughness_floor`（哑光下限，默认 0.74）、`wet_edge_strength`、`dry_blend_softness`。
- 地形/遮罩：`tile_size_m=7.0`（P0-8 格位）、`tex_tile_m=4.0`（PBR 样面周期）、`stage_center/stage_half/stage_round`、`camp_pad_strength/camp_path_strength/camp_row_offset_m/camp_pitch_m`、`edge_darken`、`road_strength/road_width/road_wobble/road_center_z`、`dirt_patch_strength/dirt_patch_scale_m`、`rock_inner_m/rock_soft_m/rock_strength`、`grass_deep_darken/grass_deep_scale_m`、`cloud_shadow_strength/cloud_speed_mps/cloud_scale_m/cloud_wind_dir`、`vignette_strength/albedo_gain/ground_tint`。
- 现役值：营地 `juice_config.json › camp_stage.ground`（grass 0.52/0.92、dry 0.40/0.82、wet 0.38/0.90、macro 0.12、roughness_floor 0.74、camp_pad 0.90、camp_path 0.72、wet_edge 0.80）；丘陵 `hills_sunny.tres`（grass 0.52/0.92、dry_val_mult 0.50 / dry_sat 0.84 在材质、road 0.80/width 7.0、rock_ring_start 26、rock_strength 0.68、dirt_patch 0.16、macro 0.12、wet_edge 0.80）。

### 5.2 光照 / 天空 / 后处理（`Screens/world/stage/presets/hills_sunny.tres`）
- `sun_pitch_deg=-48`（斜射 42° 高度）、`sun_yaw_deg=-30`、`sun_color=#FFE8C8`、`sun_energy=1.32`、`sun_shadow_blur=1.05`、`sun_angular_distance=0.65`、`sun_shadow_max_distance=180`、`sun_shadow_bias=0.035`、`sun_shadow_normal_bias=1.15`；补光 `fill_color=#9DB9DA` / `fill_energy=0.36` / `fill_pitch_deg=-30` / `fill_yaw_deg=150`。
- 天空 `sky_top=#6C97C4` / `sky_horizon=#DFE6E0` / `sky_ground=#8A846E` / `sky_energy=0.96`；`ambient_color=#C2D1DD` / `ambient_energy=0.56`；`tonemap_mode=aces` / `exposure=1.0` / `contrast=1.05` / `saturation=0.98`；雾 `#CDD8D6` / begin 105 / end 280 / curve 1.4 / strength 0.85（仅远景）。
- `look.post`（SSAO / Glow SOFTLIGHT 阈值 1.25）来自 `battle.json › map.look.post`，未改。

### 5.3 摆件 / 草丛（`hills_sunny.tres` 与 `juice_config.json › camp_stage.nature`）
- 丘陵变体字段：`tree_density=1.0`、`tree_count=16`、`tree_scale_mult=1.0`（F00C 基准 0.60~0.82 → 3.7~5.7m）、`outcrop_count=10`、`rock_count=14`、`pebble_count=22`、`grass_density=1.0`、`grass_base_count=900`、`grass_cluster_count=10`、`scatter_seed=20261212`、`ring_back_m=18`、`ring_front_m=18`、`ring_side_m=16`、`tree_ring_back_m=28`、`tree_ring_front_m=28`、`tree_ring_side_m=22`。
- 营地 `nature`：`rocks`（12 条：Crown/Strike/Shoal/ROCK_B×2/ROCK_C×3/ROCK_A×3）、`pebbles`（16 条 Chip/Flake）、`trees`（13 条 Oak/Fir，scale 0.58~0.78）、`grass {density_mult 1.0, scale [0.95,1.65], base_count 900, cluster_count 11, cluster_radius 2.5, restrain_density 0.18, restrain_scale 0.66, tint #F4F6E8, value_mult 0.94, wind_strength 0.05, wind_speed 1.3, sway_height 0.5}`。
- `EnvGrassField` Inspector 导出：`grass_density_mult`、`grass_scale_range`、`exclude_rects`、`restrain_rects`、`restrain_density`、`restrain_scale`、`cluster_centers`、`cluster_count`、`cluster_radius`、`base_count`、`seed_val`、`wind_strength`、`wind_speed`、`sway_height`、`grass_tint`、`value_mult`、`cast_shadow`。

---

## 6. NEXT_PHASE_HOOK_NOTES

### 6.1 `hills_theme.tres` 如何扩到 Overcast / MountainPass / Ruins
- 结构已是「主题（`StageThemeConfig`：6 张 PBR + 15 件摆件池）→ 变体（`StageVariantConfig`：光/雾/地面 uniform/摆件计数）」两层；本次 `hills_overcast / hills_pass / hills_ruins` 仅做字段迁移并保留原光雾数值（未在本单验收）。
- 新主题（雪原/火山/港口…）= 新建一份 `StageThemeConfig.tres`（换 6 张 PBR + 摆件池）→ 若干 `StageVariantConfig.tres` 指向它 → 在 `StageVariantLibrary.ROUTES` 登记 id；`战场丘陵.gd` 零改动即可驱动地面/岩石/树/草/计数。
- 地形气质旋钮：`dry_slope_threshold` 越低外翼裸土越多（岩/荒主题）；`wet_edge_strength` 控外圈湿土（阴云/沼泽）；`rock_ring_start`/`rock_strength` 控崖脚裸土带宽；`outcrop_count/rock_count/pebble_count/tree_count/tree_density/tree_scale_mult` 控围合密度；`sun_pitch_deg/sun_color/sun_energy/sun_shadow_blur/fill_*` 控光影语气。
- 若未来交付 Normal 贴图（本单 D-02 缺口）：在 `stage_ground.gdshader` 给三层各加一个 ORM 同款线性采样即可接入（world XZ + `layer_rough` 同构），不触碰场景层。

### 6.2 Phase-4A 营地自然地块接入钩子（已就绪，不含玩法）
- 演兵场构建后生成 `CampTiles/` 容器：`Tile_A1..Tile_A5`（北行 z=-4.15）+ `Tile_B1..Tile_B4`（南行 z=+4.15）九个 `Node3D` 槽位，位于格心 y=0，带 `meta: tile_index / tile_rect`。
- 接入 API（`演兵场.gd`）：`tile_slot("A3")` 取槽、`tile_ids()` 列九格、`mount_natural_tile("A3", node)` 把一块 7×7m 自然地块预制体挂进槽（仅挂载，不写规则）；`refresh_camp_ground_mask()` 在格位/舞台变化后把遮罩 uniform 重新推给地面材质。
- 放置约束由同一套数据驱动：新地块若自带占地，只要把真实节点加入 `_rock_nodes`（或给 `EnvGrassField.exclude_rects` 追加 `EnvReforge.footprint_xz()`），草地硬禁区/簇群中心会自动跟随；留白地皮可直接复用 `dry_blend_softness` / `camp_pad_strength` 的软边混合。
- 资产入口 `EnvReforge`（`rock/tree/grass/grass_pool`、`place(paren, ps, x, z, yaw, scale, name, shadow)`）与 `EnvGrassField` 都可被后续自然地块预制体直接复用。

---

## 提交记录（`git log --oneline cae8094..HEAD`）
- `ea01d9d` art: 接入 ENV_ART_REFORGE_01 P1 环境资产（G01A 地表/草丛 · R01A 岩石 · F00C 树木）
- `9bb51f6` feat(env): ENV_ART_REFORGE_01 三层PBR地面/三环演兵场/丘陵新舞台与自检(1195) + 六张验收截图配方
- `3453d9d` test(env): 演兵场树走廊断言 + 反验通过
- `242fdd8` feat(env): 环境性能遥测探针 + _visual_ok tex=6 + 树枝对比台换新池
- （本报告提交：docs(env): ENV_ART_REFORGE_01 交付报告）
