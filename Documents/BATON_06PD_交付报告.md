# BATON_06PD 交付报告：5CP 改革 + 零占位文案 + 第一章 10 被动 / 17 遭遇

> 生成：`Tools/run-game.ps1 --check` 等价命令 = `dotnet build 战争原岛.csproj` + `Godot --headless --script Tests/checks/check_all.gd`；
> 以及 `--script Tests/sim/run_simulate.gd -- --games=100`。本报告全部数字取自 `.artifacts/06pd/check.log` / `sim100.log`。

## 1. Phase 0：前序 BATON 现状矩阵（只读核查，未回滚/未重做）

| BATON | 状态 | 证据 |
|---|---|---|
| BATON_05A | PRESENT | `Model/Battle/CampReforge05Checks.cs`（P01~P24）；`Content/data/planning.json` 卡牌 `production` 字段；`check.log` 内 `CAMP_REFORGE_05` 全项 OK |
| BATON_06A | PRESENT | `Model/Battle/CampReforge06Checks.cs`（含 HandCompSig/首轮同构，已按 5CP 更新期望）；`Content/data/planning.json` `deck`（初始 5 张） |
| BATON_06B | PRESENT | `Model/Battle/CampReforge06bChecks.cs`（B601~B631 已按 5CP / 无减免更新）；`Screens/bridge/ModelBridge.cs` 蓝图快照；`CampaignSession.cs:641,660` |
| BATON_06C | PRESENT | 音频重制产物与验收：`.artifacts/06c/`（`levels.md`/LUFS 表、`sim100.log`、`check.log`）；本棒未触碰任何 BGM/VO 资产 |

说明：工作区在进入本棒前已带有 `BATON_06A/06B/06C` 的未提交改动（含音频与场景），本棒只在其上叠加修改，未 revert、未删文件、未 `git rm`。

## 2. Phase 1：5CP 改革（MODULE_01）

- 唯一真源：`Content/data/planning.json › cp.start/per_planning/cap = 5`；`blueprints.first_round_discount = 0`。
- `Model/Planning/PlanningConfig.cs` 缺省 5/5/5；`Model/Planning/BlueprintState.cs` `FirstRoundDiscount = 0`。
- 第 1 轮起蓝图一律按基础费用实价扣 CP（兵营/农场/哨塔 1、铁匠铺 2、城镇大厅 3…），预览 `Discount` 恒 0、无残留折扣标志。
- 5 CP 是**基础值不是硬上限**：城镇大厅指挥所 +1 → 6CP/上限 6；`reckless` -1CP；两者同时 → 5CP（由 `PlanningMatch.ApplyCpPenalty` 施加在 `Board.BeginPlanning` 之后）。
- 未改动：CP 不跨轮结余、每蓝图每轮 1 次、抽牌 R1=5/后续=3、手牌上限 10、移动/交换/合并不耗蓝图次数。

新增/更新断言（`Model/Battle/Baton06pdChecks.cs` + 既有 `BlueprintChecks / CampReforge06b / 07 / 03`）：

- `[BPD-5CP]` 第 1 轮开局 5 CP；BPD 预览/执行：兵营/农场/哨塔各 `Base=1 / Discount=0 / Cost=1`，CP 5→4→3→2；槽位无残留折扣。
- `[BPD-5CP]` 第 2 轮重置回 5 CP、蓝图仍实价 1 CP 无折扣；城镇大厅叠加 5+1=6（`EffectiveCpCap=6`）。
- 既有 `[B601]~[B631]`、`[G726]`、`[G701]` 等按 5CP 与实价蓝图更新期望（无首轮 0 费）。

## 3. Phase 2：零占位符 + 术语 + VisibleTextAudit（MODULE_02）

- 新增 `Model/Text/VisibleTextAudit.cs`（纯 C#）：复用 `TextContexts.For / TextContextVariant` + `TextTemplateResolver`，覆盖全部卡牌（含状态/诅咒、普通+锻造）、全部单位、全部建筑/蓝图模板、全部状态与关键词 tooltip、全部敌人本体与意图（`{|}` 检查含动态意图上下文）。
- 本轮实测：**VisibleTextAudit checked=593，errors=0**；`status_slime` 文案含「抽 1」+「废除」。
- `VisibleTextAudit` 同时挂进 `Tools/run-game.ps1 --check`（`Tests/checks/check_all.gd › _check_baton_06pd()` 调桥 `Baton06pdSelfCheck`）。
- ui.csv 保持 UTF-8 无 BOM、LF（脚本按字节写回验证）。
- 旧术语「力量/敏捷」在 `Content/i18n/ui.csv` 清零（grep 计数 0）；底层 id `strength/dexterity`、JSON key、枚举名全部未动。

**被替换的 ui.csv key（中文 力量→士气、敏捷→军备；英文 Strength→Morale、Dexterity→Armament）**：

| key | 改后中文 |
|---|---|
| `status.strength.name` | 士气 |
| `status.dexterity.name` | 军备 |
| `status.lose_strength.name` | 失去士气 |
| `status.lose_dexterity.name` | 失去军备 |
| `status.next_turn_gain_strength.name` | 下回合获得士气 |
| `status.next_turn_gain_dexterity.name` | 下回合获得军备 |
| `status.next_turn_lose_strength.name` | 下回合失去士气 |
| `status.next_turn_lose_dexterity.name` | 下回合失去军备 |
| `status.lose_strength.desc` | 失去 X 层士气。 |
| `status.lose_dexterity.desc` | 失去 X 层军备。 |
| `status.next_turn_gain_strength.desc` | 下回合获得 X 层士气。 |
| `status.next_turn_gain_dexterity.desc` | 下回合获得 X 层军备。 |
| `status.next_turn_lose_strength.desc` | 下回合失去 X 层士气。 |
| `status.next_turn_lose_dexterity.desc` | 下回合失去 X 层军备。 |
| `status.plunder.desc` | 掠夺战鼓：+1 士气；… |
| `status.rage.desc` | 头目之怒：玩家每打出 1 张策略牌，持有者 +1 士气并挂下回合 -1 士气。 |
| `card.general_war_cry.desc` | 获得 {stacks} 点士气。废除。 |
| `card.general_war_cry.plus.desc` | 获得 {stacks} 点士气。废除。 |
| `card.general_war_cry.tip` | 士气是整场常驻的攻击加成。 |
| `scroll.scroll_strength.name` | 士气卷轴 |
| `scroll.scroll_strength.desc` | 含士气 |
| `event.moonwell.opt.bottle` | 含士气 |

（注：`run.map.level.campfire` 在同批工作区被前置 06B 改为「休整或科研」；非本棒改动，如实标注。）

**`{count}` 原始占位泄漏的根因**：`Screens/run/RunCards.gd › meta()` 的背景变量来自 `all_vars["card"][card_id]`；当调用方传入的 `all_vars` 为空/缺该卡（新卡或状态卡未进上下文表）或 `card_plus` 无该锻造版变量时，变量字典为 `{}`，`I18n.tc()` 对未知变量保留原样，于是卡面直接显示 `{count}/{stacks}`。
修复/防线：① 所有卡牌（含状态牌、锻造版）均由 `TextContexts.For / TextContextVariant` 生成完整变量（含 `count/count2/stacks/value2` 由 `ops[]`/`production` 推导）；② 新增 `VisibleTextAudit` 在 `--check` 强制扫描 593 条渲染结果，任何 `{` / `}` 即 FAIL；③ 仍保留 `RunCards` 的“查不到就空字典不崩”防御，但门禁保证正式数据永远查得到。

## 4. Phase 3：第一章 10 个敌人被动（全部在纯 C# `Model/`，零 Godot）

| 被动 | 数据挂载 | 规则实现位置 | 确定性自检（`Model/Battle/Baton06pdPassiveChecks.cs`） |
|---|---|---|---|
| `alert` 警觉 | `gnoll_sentry` | `DamageAllocation.EffectiveDamage/PreviewHpAfter`（预览只读）；`EnemyRun.ApplyOne`（确认提交才置 `AlertConsumed`） | P01：总分配 5→生效 3(ceil)；预览/取消不消耗；1 颗光点击生效 1 并消耗；消耗后全额；预览=实际 |
| `feed_on_war` 以战养战 | `gnoll_plunderer` | `EnemyRun.RecordKills`（只认 `KillerSide=1,VictimSide=0,!VictimIsTower,KillerOwnerCore=本核心`）；`BuildPlan` 消费 `FeedBonusPending` 写入下轮出兵并清零 | P02：4 条流水只计 1 条；下轮比同 seed 对照 +1；再下一轮归零；别核心击杀不计 |
| `war_drum` 战鼓 | `gnoll_drummer` | `EnemyRun.BuildBattlePlan`（top-to-bottom：只给索引 `< 鼓手` 的存活本体小队 `TempAttackBonus += 2`；仅本轮；塔不在 Squads） | P03：S02 顺序哨兵 +2 / 先锋 0 / 鼓手自身 0；不写本体士气；反向换序验证；不含塔 |
| `robbery` 抢劫 | `bandit_robber` | `BuildBattlePlan`（仅 `SpawnUnits.Count>0` 的进攻意图偷 `min(10, 金币)`，扣减不为负）；`RefundRobberyFor` + `ClaimRobberyRefund` 精确退赃 | P04：25 金偷 10 余 15；4 金偷 4 余 0；固守回合 0；击杀后 `ready/claimed=10`、二次领取 0 |
| `reckless` 肆意妄为 | `bandit_brigand` | `EnemyRun.NotifyRoundOutcome`（仅自身小队幸存且有 >0 本伤害）；`PlanningMatch.ApplyCpPenalty` / `CampaignSession.BeginPlanning`；`BuildPlan` 星级 +1 封顶 3★ | P05：0 伤害/小队全灭不触发；触发后 CP 惩罚恒 1 不叠加；下轮 1★→2★；+3 封顶 3★；消费后清零 |
| `regular_army` 正规军团 | `alliance_rebel` | `BuildPlan`：R1-2=1★、R3-4=2★、R5+=3★，同时作用于 `SpawnUnits` 与 `SpawnTowers` | P06：五轮星级 `[1,1,2,2,3]`；第 4 轮固守哨塔 2★ |
| `slime_split` 分裂链 | `slime_medium`/`small_left`/`small_right`/`large_slime_core`/`slime_king`/`slime_medium_water`/`slime_medium_rock`/`slime_large_leaf` + 单位 `split` 数据 | `BattleSim.KillUnit → SplitOnDeath`（实体层 `AddUnit`，深度≤8、单场上限 512、`SplitDone` 幂等）；绝不碰 `EnemyRun.Bodies` | P07：1 大→2 中→4 小→8 迷你（共 14）；迷你不再分裂且重复击杀不二次；仅剩迷你 `AliveEntities=7 / LivePop=0 / SurvivorBaseDamage=0`；逐帧 vs `Run` 结局/存活/分裂数/击杀一致 |
| `slime_card` 黏液 | `large_slime_core`/`slime_king`/`slime_large_leaf` | `BuildBattlePlan`：仅当轮意图 `SpawnUnits>0` 时注入 2×`status_slime`；分裂死亡不注入 | P08：出兵回合 `InjectCards=2`；固守回合 0；`status_slime` 合同 `1CP + draw_cards 1 + exhaust` |
| `summon_minions` 召集爪牙 | `bandit_ringleader` | `ResolveRoundEnd`（R2 起每 2 轮召 1，总数封顶 5；新爪牙 `Intent=null` 下轮才组装）；`ApplyOne` 击杀 Boss 时其余本体全溃散 `RoutedMinions` | P09：E03 第 2/4/6 轮各召 1（共 3，总数 5，第 7/8 轮封顶不召）；击杀 Boss 溃散其余 4 体（含叛军）；最小 E03 2 体溃散 1 体 |
| `bloodlust` 嗜战 | `gnoll_chieftain` | `CardEffectRuntime.OnStrategyPlayed`（仅 `BoardSession.PlayActivate` 的 strategy 牌调用一次，位于 `ResolveProduction` 之后）→ `BloodlustThisRound += 2`；`BuildBattlePlan` 转成本轮小队 `TempAttackBonus`；`EndRoundStatuses` 清零 | P10：真实棋盘策略牌事件 1 次、蓝图/建筑移动 0、`status_slime` 0；+2 临时、本轮 +2 攻、回合结束清零、下轮 0；再触发按 +2/张累计 |

**[TUNING_DEFAULT] 未批准数值的保守基线（已写入 `enemies.json › passive_params`，制作人只改这一处即可调参）**：
- `summon_minions`: `summon_start_round=2, summon_every_rounds=2, summon_count=1, summon_minion_id=bandit_robber, summon_max_cores=5`。
- `war_drum`: 鼓手**自身小队**是否吃鼓规格未明示；现实现为**不吃**（只加成索引在鼓手上方、已组装的友军本体），如制作人认为自身小队应吃鼓，改 `EnemyRun.BuildBattlePlan` 的 `j < i` 条件即可（P03 同步断言）。
- 其余参数（`alert_damage_mult=0.5`, `robbery_gold_cap=10`, `reckless_cp_penalty=1`, `reckless_star_bonus=1`, `reckless_star_cap=3`, `regular_army_round_2star=3`, `regular_army_round_3star=5`, `feed_on_war_bonus_per_kill=1`, `feed_on_war_unit=bandit_plunderer`, `slime_card_count=2`, `bloodlust_strength_per_strategy=2`）均与规格基线一致（P12 断言）。

## 5. Phase 4：第一章 17 场遭遇接线（严格 top-to-bottom）

| Code | 难度 | 关卡 id | 右侧从上到下（= 组装执行顺序） | 敌人本体 HP 区间 |
|---|---|---|---|---|
| W01 | weak | `level_t1_01_gnoll_sentry` | 豺狼人哨兵 (`gnoll_sentry`) | 57~62 |
| W02 | weak | `level_t1_03_gnoll_plunderer` | 豺狼人掠夺者 (`gnoll_plunderer`) | 67~70 |
| W03 | weak | `level_c1_w03_slime_pair` | 小型史莱姆 (`slime_small_left`) → 小型史莱姆 (`slime_small_right`) | 19~21, 19~21 |
| W04 | weak | `level_c1_w04_robber` | 拦路土匪 (`bandit_robber`) | 40~46 |
| W05 | weak | `level_c1_w05_gray_mage` | 灰袍法师 (`gray_mage`) | 46~52 |
| S01 | strong | `level_c1_s01_outlaws` | 强盗 (`bandit_brigand`) → 拦路土匪 (`bandit_robber`) | 48~54, 40~46 |
| S02 | strong | `level_c1_s02_warband` | 豺狼人哨兵 (`gnoll_sentry`) → 豺狼人战鼓手 (`gnoll_drummer`) → 豺狼人先锋 (`gnoll_vanguard`) | 57~62, 55~60, 62~66 |
| S03 | strong | `level_c1_s03_slime_pack` | 小型史莱姆 (`slime_small_left`) → 小型史莱姆 (`slime_small_right`) → 中型史莱姆 (`slime_medium`) | 19~21, 19~21, 42~44 |
| S04 | strong | `level_c1_s04_traitor_rebels` | 拦路土匪 (`bandit_robber`) → 联盟叛军 (`alliance_rebel`) | 40~46, 70~78 |
| S05 | strong | `level_c1_s05_blood_hunt` | 豺狼人掠夺者 (`gnoll_plunderer`) → 裂耳萨满 (`gnoll_shaman`) | 67~70, 52~58 |
| S06 | strong | `level_c1_s06_gray_legion` | 联盟叛军 (`alliance_rebel`) → 灰袍法师 (`gray_mage`) | 70~78, 46~52 |
| S07 | strong | `level_c1_s07_gnoll_raid` | 豺狼人先锋 (`gnoll_vanguard`) → 豺狼人掠夺者 (`gnoll_plunderer`) | 62~66, 67~70 |
| E01 | elite | `level_t1_04_gnoll_chieftain` | 豺狼人头目 (`gnoll_chieftain`) | 107~112 |
| E02 | elite | `level_c1_e02_slime_nest` | 中史莱姆·水 (`slime_medium_water`) → 中史莱姆·岩 (`slime_medium_rock`) → 大史莱姆·叶 (`slime_large_leaf`) | 42~44, 42~44, 58~64 |
| E03 | elite | `level_c1_e03_bandit_camp` | 强盗头子 (`bandit_ringleader`) → 联盟叛军 (`alliance_rebel`) | 120~128, 70~78 |
| B01 | boss | `level_t1_05_black_iron_lord` | 黑铁领主 (`black_iron_lord`) | 205~210 |
| B02 | boss | `level_c1_b02_slime_king` | 史莱姆之王 (`slime_king`) → 中型史莱姆 (`slime_medium`) → 大型史莱姆 (`large_slime_core`) | 160~170, 42~44, 58~64 |

- 地图接线（不重建 9 层生成器）：`run_config.json › map.normal_pool` 覆盖 W01~W05 + S01~S07；`start_levels` 覆盖 5 个 Weak；`elite_levels` = E01/E02/E03（`elite_level` 保留 E01 兼容旧事件）；`boss_levels` = B01/B02（`boss_level` 保留 B01）。`RunConfig/MapGenerator/RunState` 支持多精英/多 Boss 池并向后兼容旧单字段。
- 制作人既有 8 处敌人刷怪数量：与 `HEAD` 对比，既有 8 个敌人定义（gnoll_sentry / slime_medium / slime_small_left / slime_small_right / gnoll_plunderer / gnoll_chieftain / black_iron_lord / gnoll_warlord）的 `intent_pool` 出兵数量**0 处改动**，原样保留（脚本逐条比对）。
- B01 半血二阶段：`enemies.json` 仅提供 `phase2.hp_ratio` 骨架字段（不锁血）；`EnemyRun.UpdatePhase2` 只置 `Phase2Triggered` 标志，未实装未拍板的二阶段机制；B02 未实装未拍板吞噬。

## 6. ENEMY_DESIGN_02 完整基线快照（必交）

### 6.1 玩家单位（全部启用，`faction=alliance`，1★/2★/3★）

| 单位 ID | 名称 | 1★/2★/3★ HP | 1★/2★/3★ 攻 | 1★/2★/3★ 甲 | 攻击间隔(s) | 射程 | 移速 | 人口* | 攻击类型 | 技能 | 模型 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| `alliance_footman` | 联盟步兵 | 15/22/30 | 2/3/4 | 1.0/1.0/2.0 | 1.72 | 95.0 | 4.4 | 2/2/2 | 普通 | 顶盾 | `infantry.glb` |
| `alliance_pikeman` | 长枪兵 | 11/16/22 | 3/4/6 | 1.0/1.0/2.0 | 2.07 | 155.0 | 4.2 | 2/2/2 | 普通 | 长枪武器 | `spearman.glb` |
| `alliance_archer` | 弓箭手 | 9/13/18 | 3/4/6 | 0.0/0.0/1.0 | 1.84 | 650.0 | 4.3 | 2/2/2 | 穿刺 | 箭术训练 | `archer.glb` |
| `alliance_crossbowman` | 弩兵 | 8/12/16 | 3/4/6 | 0.0/0.0/1.0 | 2.99 | 700.0 | 4.1 | 1/1/1 | 穿刺 | 三连射 | `crossbowman.glb` |
| `alliance_cavalry` | 骑兵 | 18/26/36 | 5/7/10 | 1.0/1.0/2.0 | 2.2 | 105.0 | 5.4 | 2/2/2 | 普通 | — | `—` |
| `alliance_ranger` | 游侠 | 11/16/22 | 4/6/8 | 0.0/0.0/1.0 | 1.9 | 780.0 | 4.6 | 1/1/1 | 穿刺 | — | `—` |
| `alliance_royal_knight` | 皇家骑士 | 32/46/64 | 3/4/6 | 3.0/3.0/4.0 | 2.2 | 105.0 | 4.0 | 4/4/4 | 普通 | — | `—` |
| `alliance_militia` | 民兵 | 8/12/16 | 1/2/3 | 0.0/0.0/1.0 | 1.5 | 85.0 | 4.6 | 1/1/1 | 普通 | 民兵训练 | `militia.glb` |
| `watchtower_bolt` | 哨塔弩炮 | 20/29/40 | 1/2/3 | 3.0/3.0/4.0 | 2.53 | 800.0 | 0.0 | 0/0/0 | 穿刺 | — | `哨塔.glb` |
| `arrow_tower_bolt` | 箭塔弩炮 | 20/29/40 | 3/4/6 | 3.0/3.0/4.0 | 1.61 | 850.0 | 0.0 | 0/0/0 | 穿刺 | — | `哨塔_中.glb` |
| `alliance_siege_engine` | 联盟攻城车 | 24/35/48 | 7/10/14 | 1.0/1.0/2.0 | 3.2 | 900.0 | 1.8 | 3/3/3 | 攻城 | — | `—` |
| `alliance_spellbreaker` | 破法者 | 12/17/24 | 3/4/6 | 1.0/1.0/2.0 | 1.9 | 600.0 | 4.3 | 2/2/2 | 穿刺 | 窃魔法刃 | `spellbreaker.glb` |
| `alliance_golem` | 禁魔傀儡 | 30/44/60 | 4/6/8 | 3.0/3.0/4.0 | 2.2 | 105.0 | 3.4 | 3/3/3 | 普通 | 禁魔领域 | `golem.glb` |
| `alliance_knight` | 骑士 | 28/41/56 | 5/7/10 | 2.0/2.0/3.0 | 2.2 | 105.0 | 5.4 | 4/4/4 | 普通 | 铁骑、冲锋 | `knight.glb` |

\* 人口列为 `pop_weight` 的 1★/2★/3★ 数组；数值与 `planning.json › star_tiers.tiers`（`: ` 内为字面档位，其余按倍率）一致。

### 6.2 敌人单位（既有 vs 新增占位）

| 单位 ID | 名称 | 来源标记 | 1★/2★/3★ HP | 1★/2★/3★ 攻 | 1★/2★/3★ 甲 | 间隔 | 射程 | 移速 | 人口* | 类型 | 技能 | 模型 |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| `bandit_scout` | 豺狼人斥候 | 既有 | 6/9/12 | 2/3/4 | 0.0/0.0/1.0 | 1.38 | 85.0 | 4.5 | 1/1/1 | 普通 | — | `gnoll_scout.glb` |
| `bandit_marauder` | 豺狼人战士 | 既有 | 20/29/40 | 2/3/4 | 1.0/1.0/2.0 | 1.95 | 105.0 | 4.2 | 3/3/3 | 普通 | — | `gnoll.glb` |
| `bandit_chief` | 豺狼人萨满 | 既有 | 10/14/20 | 4/6/8 | 0.0/0.0/1.0 | 2.07 | 650.0 | 4.2 | 1/1/1 | 魔法 | — | `gnoll_shaman.glb` |
| `bandit_lord` | 豺狼人领主 | 停用 | 34/49/68 | 6/9/12 | 2.0/2.0/3.0 | 2.3 | 105.0 | 3.9 | 2/2/2 | 普通 | — | `gnoll_chief.glb` |
| `bandit_sentry` | 豺狼人哨兵 | 既有 | 12/17/24 | 1/1/2 | 0.0/0.0/1.0 | 1.6 | 95.0 | 4.4 | 1/1/1 | 普通 | — | `gnoll_sentinel.glb` |
| `bandit_plunderer` | 豺狼人掠夺者 | 既有 | 18/26/36 | 4/6/8 | 1.0/1.0/2.0 | 1.9 | 105.0 | 4.3 | 3/3/3 | 普通 | — | `gnoll_raider.glb` |
| `small_slime` | 小型史莱姆 | 既有 | 10/14/20 | 1/1/2 | 0.0/0.0/1.0 | 1.5 | 85.0 | 4.0 | 1/1/1 | 普通 | — | `slime.glb` |
| `medium_slime` | 中型史莱姆 | 既有 | 15/22/30 | 2/3/4 | 0.0/0.0/1.0 | 1.8 | 95.0 | 3.8 | 2/2/2 | 普通 | — | `slime_medium_water.glb` |
| `black_iron_warrior` | 黑铁战士 | 既有 | 20/29/40 | 3/4/6 | 1.0/1.0/2.0 | 1.9 | 105.0 | 4.0 | 3/3/3 | 普通 | — | `blackiron.glb` |
| `iron_knight` | 铁之骑士 | 既有 | 30/44/60 | 3/4/6 | 2.0/2.0/3.0 | 2.1 | 105.0 | 3.9 | 4/4/4 | 普通 | — | `knight.glb` |
| `enemy_defense_tower` | 蛮牙壁垒塔 | 既有 | 32/46/64 | 5/7/10 | 0.0/0.0/1.0 | 1.4 | 900.0 | 0.0 | 0/0/0 | 穿刺 | — | `箭塔.glb` |
| `black_iron_tower` | 黑铁之塔 | 既有 | 25/36/50 | 2/3/4 | 3.0/3.0/4.0 | 2.0 | 850.0 | 0.0 | 0/0/0 | 穿刺 | — | `箭塔.glb` |
| `murloc_slave` | 鱼人奴隶 | 既有 | 5/7/10 | 1/1/2 | 0.0/0.0/1.0 | 1.15 | 65.0 | 4.6 | 1/1/1 | 普通 | — | `—` |
| `murloc_raider` | 鱼人掠夺者 | 既有 | 12/17/24 | 2/3/4 | 1.0/1.0/2.0 | 1.72 | 95.0 | 4.4 | 1/1/1 | 普通 | — | `—` |
| `murloc_hunter` | 鱼人猎人 | 既有 | 8/12/16 | 2/3/4 | 0.0/0.0/1.0 | 1.72 | 550.0 | 4.2 | 1/1/1 | 穿刺 | — | `—` |
| `murloc_lord` | 鱼人领主 | 既有 | 40/58/80 | 5/7/10 | 2.0/2.0/3.0 | 2.3 | 95.0 | 3.9 | 2/2/2 | 普通 | — | `—` |
| `bandit_robber` | 土匪 | [TUNING_PLACEHOLDER] | 8/12/16 | 2/3/4 | 0.0/0.0/1.0 | 1.5 | 90.0 | 4.3 | 1/1/1 | 普通 | — | `gnoll_scout.glb` |
| `bandit_brigand` | 强盗 | [TUNING_PLACEHOLDER] | 16/23/32 | 3/4/6 | 1.0/1.0/2.0 | 1.8 | 100.0 | 4.2 | 2/2/2 | 普通 | — | `gnoll_raider.glb` |
| `bandit_vanguard` | 豺狼人先锋 | [TUNING_PLACEHOLDER] | 20/29/40 | 3/4/6 | 1.0/1.0/2.0 | 1.8 | 100.0 | 4.2 | 2/2/2 | 普通 | — | `gnoll_sentinel.glb` |
| `rebel_legionary` | 联盟叛军 | [TUNING_PLACEHOLDER] | 16/23/32 | 3/4/6 | 1.0/1.0/2.0 | 1.9 | 100.0 | 4.1 | 2/2/2 | 普通 | — | `gnoll.glb` |
| `gray_mage` | 灰袍法师 | [TUNING_PLACEHOLDER] | 8/12/16 | 3/4/6 | 0.0/0.0/1.0 | 2.0 | 650.0 | 3.9 | 1/1/1 | 魔法 | — | `gnoll_shaman.glb` |
| `large_slime` | 大型史莱姆 | [TUNING_PLACEHOLDER] | 26/38/52 | 3/4/6 | 0.0/0.0/1.0 | 1.9 | 100.0 | 3.6 | 4/4/4 | 普通 | — | `slime_large_water.glb` |
| `large_slime_rock` | 大型史莱姆·岩 | [TUNING_PLACEHOLDER] | 26/38/52 | 3/4/6 | 0.0/0.0/1.0 | 1.9 | 100.0 | 3.6 | 4/4/4 | 普通 | — | `slime_large_rock.glb` |
| `large_slime_leaf` | 大型史莱姆·叶 | [TUNING_PLACEHOLDER] | 26/38/52 | 3/4/6 | 0.0/0.0/1.0 | 1.9 | 100.0 | 3.6 | 4/4/4 | 普通 | — | `slime_large_leaf.glb` |
| `medium_slime_rock` | 中型史莱姆·岩 | [TUNING_PLACEHOLDER] | 15/22/30 | 2/3/4 | 0.0/0.0/1.0 | 1.8 | 95.0 | 3.8 | 2/2/2 | 普通 | — | `slime_medium_rock.glb` |
| `medium_slime_leaf` | 中型史莱姆·叶 | [TUNING_PLACEHOLDER] | 15/22/30 | 2/3/4 | 0.0/0.0/1.0 | 1.8 | 95.0 | 3.8 | 2/2/2 | 普通 | — | `slime_medium_leaf.glb` |
| `small_slime_rock` | 小型史莱姆·岩 | [TUNING_PLACEHOLDER] | 10/14/20 | 1/1/2 | 0.0/0.0/1.0 | 1.5 | 85.0 | 4.0 | 1/1/1 | 普通 | — | `slime_small_rock.glb` |
| `small_slime_leaf` | 小型史莱姆·叶 | [TUNING_PLACEHOLDER] | 10/14/20 | 1/1/2 | 0.0/0.0/1.0 | 1.5 | 85.0 | 4.0 | 1/1/1 | 普通 | — | `slime_small_leaf.glb` |
| `mini_slime` | 迷你史莱姆 | [TUNING_PLACEHOLDER] | 4/6/8 | 1/1/2 | 0.0/0.0/1.0 | 1.2 | 80.0 | 4.6 | 0/0/0 | 普通 | — | `slime.glb` |

说明：新增敌人单位沿用同阵营既有模型/图标（不造新 GLB、不降画质）；`[TUNING_PLACEHOLDER]` 表示数值为保守基线占位，等待制作人调参。

### 6.3 玩家卡牌（28 张；`策略牌` = `card_type=strategy`，是 `bloodlust` 的唯一触发类目）

| 卡牌 ID | 名称 | CP | 类目 | 是否策略牌 | 稀有度 | 生命周期 | 简述 / 关键字段 |
|---|---|---|---|---|---|---|---|
| `attack_infantry` | 训练 | 1 | strategy | 是 | common | normal | 发动目标建筑的征募。 |
| `defense_watchtower` | 防守 | 1 | strategy | 是 | common | normal | 发动目标建筑的工事。 |
| `build_barracks` | 兵营 | 1 | build | 否 | common | exhaust | 建造【兵营】，星级相加。废除。 |
| `build_farm` | 农场 | 1 | build | 否 | common | exhaust | 建造【农场】，星级相加。废除。 |
| `build_watchtower` | 哨塔 | 1 | build | 否 | common | exhaust | 建造【哨塔】，星级相加。废除。 |
| `assault` | 突击 | 1 | strategy | 是 | common | normal | 发动目标建筑的征募。\n并将 {count} 名单位替换为 {count} 名长枪兵。 |
| `ambush` | 埋伏 | 1 | strategy | 是 | common | normal | 发动目标建筑的征募。\n并将 {count} 名单位替换为 {count} 名弩手。 |
| `resolve` | 坚毅 | 1 | strategy | 是 | common | normal | 发动目标建筑的工事。\n改为部署 {count} 座箭塔。随机废除一张手牌。 |
| `conscript` | 征召 | 0 | strategy | 是 | common | exhaust | 发动目标建筑的征募。\n并转换为 {count} 名步兵、{count2} 名弩手。废除。 |
| `charge` | 冲锋 | 2 | strategy | 是 | uncommon | normal | 发动目标建筑的征募。\n并将 {count} 名单位替换为 {count} 名骑士。 |
| `hold_fast` | 固守 | 2 | strategy | 是 | uncommon | normal | 发动目标建筑的工事。\n改为部署 {count} 座箭塔。 |
| `build_archery_range` | 靶场 | 2 | build | 否 | common | exhaust | 建造【靶场】，星级相加。废除。 |
| `build_blacksmith` | 铁匠铺 | 1 | build | 否 | uncommon | exhaust | 建造【铁匠铺】，本行兵 +甲/+攻。废除。 |
| `build_lumber_mill` | 伐木场 | 1 | build | 否 | uncommon | exhaust | 建造【伐木场】，本行塔 +甲/+攻。废除。 |
| `build_town_hall` | 城镇大厅 | 2 | build | 否 | rare | exhaust | 建造【城镇大厅】，能量与抽牌。废除。 |
| `general_war_cry` | 战吼 | 1 | general | 否 | common | exhaust | 获得 {stacks} 点士气。废除。 |
| `general_iron_wall` | 铁壁 | 1 | general | 否 | common | normal | 本回合全军获得 {stacks} 点护甲。 |
| `general_intimidate` | 震慑 | 1 | general | 否 | common | exhaust | 使敌方虚弱 {stacks} 回合。废除。 |
| `general_fury` | 狂怒 | 1 | general | 否 | uncommon | normal | 获得 {stacks} 层【狂怒】。 |
| `general_sacrifice` | 奉献 | 0 | general | 否 | uncommon | normal | 失去 {stacks} 点生命，获得 {value2} 指挥点。 |
| `general_rally` | 重振精神 | 1 | general | 否 | uncommon | normal | 本回合全军获得【重振】：持续回血，受疗增强。 |
| `general_horn` | 号角长鸣 | 1 | general | 否 | uncommon | normal | 抽 {count} 张牌。 |
| `general_mobilization` | 全面动员 | 1 | general | 否 | rare | power | 【永久】每次征募增派 {count} 名民兵。 |
| `status_slime` | 黏液 | 1 | general | 否 | common | exhaust status_card | 抽 {count} 张牌。废除。 |
| `general_war_drum` | 战鼓 | 1 | general | 否 | rare | power | 【永久】本场征募人数 +50%。 |
| `recruiter` | 征募官 | 1 | strategy | 是 | common | exhaust | 发动目标建筑的征募。\n并追加 {count} 名民兵。废除。 |
| `curse_heavy_memory` | 沉重记忆 | 0 | general | 否 | common | normal status_card curse | 无法打出。占用 1 格手牌。 |
| `curse_iron_shackle` | 黑铁枷锁 | 0 | general | 否 | common | normal status_card curse | 无法打出。回合结束时若仍在手中，失去 1 点生命。 |

说明：初始牌组 5 张 = `attack_infantry`×3 + `defense_watchtower`×1 + `general_war_cry`×1（`planning.json › deck`）；`status_slime` = 1 CP / 抽 1 / 废除（状态牌，不触发 bloodlust）。

### 6.4 敌人本体 HP 与逐轮军事计划（`enemies.json`）

| 本体 ID | 名称 | HP 区间 | 威胁 | 被动 | 剧本/逐轮计划（含每意图载荷） |
|---|---|---|---|---|---|
| `gnoll_sentry` | 豺狼人哨兵 | 57~62 | 2 | alert | 计划: opening: sentry_raid → sentry_howl → sentry_ambush; cycle: sentry_raid / sentry_ambush | sentry_ambush / sentry_raid | sentry_howl | sentry_ambush<br>载荷: sentry_raid=[attack] bandit_marauder×2(★1)；sentry_howl=[buff] 状态:strength×1→enemy_army；sentry_ambush=[attack] bandit_sentry×6(★1) |
| `slime_medium` | 中型史莱姆 | 42~44 | 2 | slime_split | 计划: opening: slime_mucus → slime_slam; cycle: slime_mucus / slime_slam | slime_mucus / slime_slam<br>载荷: slime_mucus=[debuff] 塞牌:status_slime×2；slime_slam=[attack] medium_slime×4(★1) |
| `slime_small_left` | 小型史莱姆 | 19~21 | 1 | slime_split | 计划: opening: slime_mucus_small; cycle: slime_slam_small | slime_mucus_small<br>载荷: slime_mucus_small=[debuff] 塞牌:status_slime×1；slime_slam_small=[attack] small_slime×6(★1) |
| `slime_small_right` | 小型史莱姆 | 19~21 | 1 | slime_split | 计划: opening: slime_mucus_small; cycle: slime_slam_small | slime_mucus_small<br>载荷: slime_mucus_small=[debuff] 塞牌:status_slime×1；slime_slam_small=[attack] small_slime×6(★1) |
| `gnoll_plunderer` | 豺狼人掠夺者 | 67~70 | 3 | plunder,feed_on_war | 计划: opening: plunder_drum → plunder_savage → plunder_heavy; cycle: plunder_savage / plunder_heavy | plunder_heavy / plunder_savage<br>载荷: plunder_drum=[buff] 状态:plunder×1→enemy_army；plunder_savage=[attack] bandit_plunderer×1(★1)、bandit_sentry×5(★1)；plunder_heavy=[attack/debuff] bandit_sentry×8(★1) ; 状态:fragile×1→player_army |
| `gnoll_chieftain` | 豺狼人头目 | 107~112 | 4 | plunder,rage,bloodlust | 计划: opening: chief_rage → chief_smash → chief_warcry; cycle: chief_smash | chief_smash | chief_smash | chief_warcry<br>载荷: chief_rage=[buff] 状态:plunder×1→enemy_army、rage×1→enemy_army；chief_smash=[attack] bandit_plunderer×2(★1)、bandit_marauder×4(★1)；chief_warcry=[debuff/buff] 状态:fragile×2→player_army、strength×1→enemy_army |
| `black_iron_lord` | 黑铁领主 | 205~210 | 5 | black_iron | 计划: opening: bi_armor → bi_wall → bi_lord → bi_hoof → bi_will; cycle: bi_wall | bi_lord | bi_hoof | bi_will<br>载荷: bi_armor=[buff] 状态:black_iron×1→enemy_army；bi_wall=[attack] black_iron_warrior×3(★1)；bi_lord=[attack/defense] black_iron_warrior×2(★1) ; 塔:black_iron_tower×2(★1)；bi_hoof=[attack] iron_knight×2(★1)；bi_will=[buff] 状态:strength×1→enemy_army |
| `gnoll_warlord` | 灰牙督军 | 112~128 | 4 | — | 计划: 纯权重池<br>载荷: warlord_charge=[attack] bandit_marauder×14(★1)；warlord_bulwark=[attack/defense] bandit_marauder×4(★1) ; 塔:enemy_defense_tower×2(★1)；warlord_warcry=[attack/buff] bandit_marauder×7(★1) ; 状态:strength×1→enemy_army；warlord_howl=[buff] 状态:next_turn_gain_strength×2→enemy_army；warlord_curse=[debuff] 状态:weak×2→player_army；warlord_sunder=[debuff] 状态:fragile×2→player_army |
| `bandit_robber` | 拦路土匪 | 40~46 | 2 | robbery | 计划: opening: robber_raid → robber_fortify; cycle: robber_ambush | robber_fortify / robber_raid<br>载荷: robber_raid=[attack] bandit_robber×3(★1)；robber_fortify=[defense] 塔:enemy_defense_tower×1(★1)；robber_ambush=[attack] bandit_robber×4(★1) |
| `gray_mage` | 灰袍法师 | 46~52 | 2 | — | 计划: opening: mage_bolt → mage_volley; cycle: mage_bolt | mage_volley<br>载荷: mage_bolt=[attack] gray_mage×2(★1)；mage_volley=[attack] gray_mage×3(★1) |
| `bandit_brigand` | 强盗 | 48~54 | 2 | reckless | 计划: opening: brigand_raid → brigand_loot; cycle: brigand_raid | brigand_loot<br>载荷: brigand_raid=[attack] bandit_brigand×3(★1)、bandit_scout×2(★1)；brigand_loot=[attack] bandit_brigand×4(★1) |
| `gnoll_drummer` | 豺狼人战鼓手 | 55~60 | 2 | war_drum | 计划: opening: drummer_march; cycle: drummer_rally | drummer_march<br>载荷: drummer_march=[attack] bandit_sentry×3(★1)；drummer_rally=[attack] bandit_sentry×4(★1) |
| `gnoll_vanguard` | 豺狼人先锋 | 62~66 | 3 | — | 计划: opening: vanguard_charge; cycle: vanguard_press | vanguard_charge<br>载荷: vanguard_charge=[attack] bandit_vanguard×3(★1)；vanguard_press=[attack] bandit_vanguard×2(★1)、bandit_sentry×2(★1) |
| `alliance_rebel` | 联盟叛军 | 70~78 | 3 | regular_army | 计划: opening: rebel_advance → rebel_fortify; cycle: rebel_advance | rebel_fortify<br>载荷: rebel_advance=[attack] rebel_legionary×3(★1)、bandit_sentry×2(★1)；rebel_fortify=[attack/defense] rebel_legionary×2(★1) ; 塔:enemy_defense_tower×1(★1) |
| `gnoll_shaman` | 裂耳萨满 | 52~58 | 2 | — | 计划: opening: shaman_bolt → shaman_curse; cycle: shaman_smash | shaman_bolt<br>载荷: shaman_bolt=[attack] bandit_chief×2(★1)；shaman_curse=[debuff] 状态:fragile×1→player_army；shaman_smash=[attack] bandit_chief×3(★1) |
| `bandit_ringleader` | 强盗头子 | 120~128 | 4 | summon_minions | 计划: opening: leader_raid; cycle: leader_press | leader_raid<br>载荷: leader_raid=[attack] bandit_brigand×2(★1)、bandit_scout×3(★1)；leader_press=[attack] bandit_brigand×3(★1) |
| `large_slime_core` | 大型史莱姆 | 58~64 | 3 | slime_card,slime_split | 计划: opening: large_slam; cycle: large_wall | large_slam<br>载荷: large_slam=[attack] large_slime×2(★1)；large_wall=[defense] 塔:enemy_defense_tower×1(★1) |
| `slime_king` | 史莱姆之王 | 160~170 | 5 | slime_split,slime_card | 计划: opening: king_slam; cycle: king_wall | king_slam<br>载荷: king_slam=[attack] large_slime×2(★1)、medium_slime×2(★1)；king_wall=[defense] 塔:enemy_defense_tower×2(★1) |
| `slime_medium_water` | 中史莱姆·水 | 42~44 | 2 | slime_split | 计划: opening: mwater_slam; cycle: mwater_wall | mwater_slam<br>载荷: mwater_slam=[attack] medium_slime×4(★1)；mwater_wall=[defense] 塔:enemy_defense_tower×1(★1) |
| `slime_medium_rock` | 中史莱姆·岩 | 42~44 | 2 | slime_split | 计划: opening: mrock_slam; cycle: mrock_wall | mrock_slam<br>载荷: mrock_slam=[attack] medium_slime_rock×4(★1)；mrock_wall=[defense] 塔:enemy_defense_tower×1(★1) |
| `slime_large_leaf` | 大史莱姆·叶 | 58~64 | 3 | slime_split,slime_card | 计划: opening: mleaf_slam; cycle: mleaf_wall | mleaf_slam<br>载荷: mleaf_slam=[attack] large_slime_leaf×2(★1)；mleaf_wall=[defense] 塔:enemy_defense_tower×1(★1) |

## 7. Phase 5 验收（统一入口：`Tools/run-game.ps1` 等价命令）

```text
dotnet build 战争原岛.csproj -v q --nologo    → 0 警告 / 0 错误
Godot --headless --path . --script Tests/checks/check_all.gd
  [BATON_06PD] VisibleTextAudit checked=593 errors=0
  CHECK PASS 1253 / FAIL 0
Godot --headless --path . --script Tests/sim/run_simulate.gd -- --games=100   (exit=0)
  SIM ok=true games=100 wins=7 win_rate=0.07 losses=93 draws=0 enemy_bodies=1 total_rounds=298
  BAND OBSERVATION WARN（既有平局/时长观察；非工程失败）
  BALANCE_WARN 1 项超界：胜率 45~55% 实测 0.070（只读观测，未调参）
```

- 工程判据：`--check` 退出 0 + `CHECK PASS 1253 / FAIL 0`；`--simulate` 退出 0 + 有 `SIM {...}`，零崩溃 / 零卡死 / 零分裂死循环。
- `BALANCE_WARN` 仅记录（规格禁止用调参抬高/压低模拟胜率）；本次 sim 场景为旧 `level_asm_even_four__gnoll_press`，与第一章新被动无关；胜率 0.07 与 `berserk_round_rate=0.0` 属本棒进入前既有状态，未改动任何战斗数值。
- 完整原始日志：`.artifacts/06pd/check.log`、`.artifacts/06pd/sim100.log`。
- 未运行 `--shot`（本棒改动为规则/数据/文案审计，无新 UI 场景；跳过按规格为可选）。

## 8. 修改文件清单与 Git 红线确认

**本棒新增文件**：
- `Model/Text/VisibleTextAudit.cs`
- `Model/Battle/Baton06pdChecks.cs`
- `Model/Battle/Baton06pdPassiveChecks.cs`
- `Documents/BATON_06PD_交付报告.md`（本文件）

**本棒修改（按模块）**：

| 模块 | 文件 | 改动 |
|---|---|---|
| 5CP | `Content/data/planning.json` | `cp` 3→5；`blueprints.first_round_discount` 1→0 |
| 5CP | `Model/Planning/PlanningConfig.cs` `BlueprintState.cs` `PlanningMatch.cs` | 缺省 5CP/无减免；`ApplyCpPenalty` |
| 文案 | `Content/i18n/ui.csv` | 力量→士气、敏捷→军备（稳定 id 不动）；UTF-8 无 BOM LF |
| 文案 | `Screens/bridge/ModelBridge.cs` | `Baton06pdSelfCheck` / `VisibleTextAuditRun` 桥接；alert/金币/CP 预览读数 |
| 被动/数据 | `Content/data/units.json` `enemies.json` `levels.json` `run_config.json` | 第一章新单位/本体/意图/17 遭遇/多池配置/`split`/`passive_params`/`phase2` |
| 被动 | `Model/Data/UnitCatalog.cs` `Model/Battle/LevelDef.cs` `Model/Squad/BattleSim.cs` `Model/Squad/CampaignSession.cs` | 分裂字段、`WaveSquad` 归属/临时攻/分裂开关、`SplitOnDeath`、被动账本挂接 |
| 被动 | `Model/Enemies/EnemyCatalog.cs` `DamageAllocation.cs` `EnemyRun.cs` `EnemyCampaign.cs` | 10 被动参数与运行态、alert 预览/消耗、feed/robbery/reckless/regular/slime_card/summon/bloodlust |
| 被动 | `Model/Planning/CardEffectRuntime.cs` | bloodlust 临时士气（仅策略牌） |
| 遭遇 | `Model/Run/RunConfig.cs` `MapGenerator.cs` `RunState.cs` | 多精英/多 Boss 池向后兼容 |
| 自检 | `Model/Battle/Baton06pdChecks.cs` `Baton06pdPassiveChecks.cs` `Model/Text/VisibleTextAudit.cs` `Tests/checks/check_all.gd` `BlueprintChecks.cs` `CampReforge06bChecks.cs` `CampReforge07Checks.cs` `Result01Checks.cs` `RunLoopChecks.cs` `MapTopologyChecks.cs` | 新增 06PD 专项 + 适配 5CP/新数据期望 |
| 数据/清单 | `Content/data/screens.json`（既有 cp=3/3 夹具改 5/5）`Content/manifest.json` `Content/keys/assets.json` `Content/i18n/ui.*.translation` | 由脚本/导入重新生成 |

工作区还包含进入本棒前已有的未提交改动（音频相关 `Content/audio/**`、`Content/data/audio_manifest.json`、场景/音画脚本等，属前面 BATON 的 WIP），本棒**未修改/未回滚**它们；`project.godot` 已恢复为与 HEAD 完全一致（无 diff）。

**Git 红线合规确认**：
- 未执行 `git rm` / `git commit` / `git push` / `git reset` / `git restore` / `git checkout` / `git stash`；
- 未清理工作区、未覆盖制作人 WIP、未删除任何未批准文件；
- 未读取/触碰 `_qa/` 与外部仓库历史目录（仅使用已存在的 `_qa/tools/Godot...console.exe` 作为 `GODOT_BIN`）；
- 未改任何玩家卡牌费用/效果、抽牌数、建筑产出、玩家单位数值、科技价格；未改既有 8 个敌人出兵数量；未重跑/替换任何 BGM/VO；
- 未降低渲染质量、未改视觉资产；`project.godot` 无改动；
- 子代理：本棒全部阶段由单一执行链串行完成（未派生会改动文件的子代理），不变量与 Git 红线未外泄/未违反。

