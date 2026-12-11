# BATON_E · 60 秒平局 / 四维标签 / 三阶控制 / 技能原子 / 付费科技

> 2026-12-11。本棒把「战斗收场」「目标选择」「控制优先级」「技能写法」「科技经济」五件事
> 收口成**一套数据形状**：所有"能不能打到它 / 算不算它 / 拦不拦得住"的问题都走同一份
> 四维过滤器与同一套控制内核，`Model/` 里不再出现任何按单位 id 的分支。

## 1. 60 秒僵持平局（MODULE_1）

- `battle.json` 的 `berserk` 块**物理删除**；`BattleSim.UpdateBerserk` 一并删掉。
  运行期不再有"攻速×2 / 护甲归零"的加速段。
- 新增 `BattleSim.CheckTimeLimit()`（唯一实现）：`t >= 关卡 round_seconds`（60s）时
  - 双方都还有 **hp>0 的实体（含塔）** → `BattleOutcomes.Draw`：0 光点、0 本体血、`RoundResult.Draw = true`；
  - 只剩一方 → 照常判胜/负（不制造"空局平局"）。
- `RoundResolver.Settle` 里平局是**独立分支**，绝不落进"差值结算"。
- 表现层：`战役战场._finish_round` 读到 `last_round_draw` → `HUD.show_draw_banner()`（`battle.phase.draw`）→ 回规划。
- 统计字段 `Berserk*` 保留为恒 false / -1（旧报告与旧存档兼容），`BalanceBand` 不再判狂暴率。

## 2. 统一四维标签（MODULE_2）

`Model/Combat/Tags.cs` 是唯一词表与唯一匹配器：

| 维度 | 取值 | 来源 |
|---|---|---|
| 性质 Nature（多选） | biological / summon / mechanical / structure / ward | `units.json › tags[]`；没写则派生（塔 → structure，其余 → biological） |
| 关系 Relation（动态） | enemy / ally / self / neutral | 由施放者与目标的阵营实时推导 |
| 战斗面 Plane | ground / air / ethereal | `combat_plane`（自身占面）+ `attack_plane_override`（能打到哪几个面） |
| 职能 Role | melee / ranged / tower | 由 `is_tower` + 射程推导 |

- **默认攻击面**：近战只打 ground；远程 / 塔打 ground + air。`attack_plane_override` 一旦写了就按它写死
  （`联盟攻城车` = `["ground"]`）。
- 索敌唯一入口 `BattleSim.CanTarget`：活体 → 非 `untargetable` → 攻击面命中。
- **魔法底子**：`units.json › max_mana`（默认 0），`UnitDef.HasMana => MaxMana > 0`；豺狼人萨满 60。

## 3. 三阶控制矩阵（MODULE_3）

`Model/Combat/ControlState.cs` —— 五层优先级，高者吃低者：

1. `untargetable`：谁都不能选它（含压制）；
2. `suppression`：**穿透一切免疫**，锁移动/攻击/技能并打断主动技能；
3. `status_immunity`（禁魔领域）：挡掉全部本体 Buff/Debuff、魔法技能、常规硬控与常规软控，只对压制无效；
4. **硬控**（stun / polymorph / knockup / freeze / petrify）：锁移动/攻击/技能，打断**所有主动技能**（含顶盾 / 冲锋），被动不动；
5. **软控**：
   - `slow` 三通道（move_speed / attack_speed / dual_speed）**乘算、无下限**：
     `mult ≤ 0` → 定身 / 缴械；**绝不除 0**（`SafeMoveMult` / `SafeAttackMult` 只是把负值夹到 0）；
   - `silence`：只挡 `can_be_silenced == true`；
   - `root`：锁移动、打断/阻断位移类主动（冲锋），允许原地普攻与原地主动（顶盾）。

**时长与刷新（每条实例都带 `source_skill_id`）**

- 非数值类（stun / silence / root / suppression）：同类型不同来源 → **时长相加**；同来源 → **刷新到 max**。
- 数值类（slow）：**按来源分实例**（同来源刷新、不同来源各自一条），倍率乘算、各画一个图标。
- 皮相状态（`skin_id`）：同来源刷新只留 1 个图标；不同来源各一个。
- 打断：主动技能立刻进**满 CD**；`interrupt_cd_refund_pct > 0` 才退一部分（默认 0）。

## 4. 六段技能原子（MODULE_4）

`Model/Combat/SkillAtoms.cs` + `SkillRuntime.cs`。一条技能 = 六段：

1. `trigger`：`always` / `on_first_hit` / `active_auto`（+ `can_be_silenced` / `mana_cost`）；
2. `target`：复用四维过滤器（relation / natures / planes / roles）；
3. `timing`：`duration` / `cooldown` / `interrupt_cd_refund_pct` / `movement_type`；
4. `stat_mods`：hp / atk / armor / range / move_speed / attack_speed / **dual_speed（双速）**；
5. `mechanics`：`periodic_hit_block` / `burst_and_reload` / `speed_charge_bonus` / `targeted_charge` /
   `conditional_bonus_damage` / `status_immunity`；
6. `control_effects`：CC 类型 + 时长 +（可选）皮相 `skin_id/name_key/desc_key/icon_key`。
   另有轻量 `vfx_hooks`（on_trigger / while_active / on_expire），只是 3D 提示名，`Model/` 零 Godot。

**8 个联盟单位全部由 skills[] 配置**（无 `if unit.Id`）：

| 单位 | 技能 | 触发 | 关键参数 |
|---|---|---|---|
| 联盟步兵 | tech_infantry_shield 顶盾 | on_first_hit | 6s / CD 5s / 可沉默 / 每 3 次受击：≤4 → 0，否则 -3 |
| 长枪兵 | long_spear 长枪武器 | always | +range +atk；对速度 > 5 目标 +2 |
| 弩手 | triple_shot 三连射 | always | 3 发（总伤害均分）+ 装填 ×1.5 |
| 弓箭手 | tech_archer_training 箭术训练 | always | +range、双速 +10% |
| 破法者 | spell_thief_blade 窃魔法刃 | always | +range；对 `HasMana || summon` +2 |
| 禁魔傀儡 | anti_magic_field 禁魔领域 | always | status_immunity |
| 骑士 | iron_cavalry 铁骑 | always | +移速 10%；连跑 1.5s 后下一击 ×2 |
| 骑士 2★ | charge 冲锋 | active_auto | 位移类 / 撞上 普攻+2 + 击晕 2s / 打断即满 CD |
| 民兵 | tech_militia_training 民兵训练 | always | +2 HP、+1 ATK |

- **三连射的口径**：`burst_count` 是**每次出手打几发**，`br.Damage` 均分到 3 发（余数给第一发），
  所以总伤害不变，只是命中次数与观感变了；`reload_mult` 只拉长冷却。
- **冲锋目标规则**（`PickChargeTarget` 唯一实现）：第 1 次 = 当前锁定/最近敌人；
  第 2 次起 = 合法敌人里 pop_weight 最大 → current_hp 最低 → 距离最近。
- 弩手 `armor_pen_flat` **1.0 → 0.0**（制作人明确授权归零）。

## 5. 付费科技与双入口（MODULE_5）

`Content/data/techs.json`（15 条）：

- 12 条通用链（common → uncommon → rare）：近战攻（铁/钢/秘银剑）、近战甲（铁/钢/秘银甲）、
  远程攻（铁/钢/秘银箭）、远程甲（皮/锁/秘银轻甲）。目标筛选统一 `{"relation":"ally","roles":["melee"|"ranged"]}`。
- 3 条单位科技：`tech_infantry_shield`（common）、`tech_militia_training`（common）、`tech_archer_training`（uncommon）。
  **单位科技的 id 同时是单位的技能 id** —— 没研究就不启用那条技能（`SkillRuntime` 构造时过滤）。

资格：`(本局未研究) 且 (无前置 或 前置已研究)`。

- **商店 2 个固定科技位**：槽 1 = 随机 eligible `generic`；槽 2 = 随机 eligible `unit`；
  两次相互独立的 run RNG，不吃牌组筛选；价格直接读 `techs.json › cost`。
- **营火三选一**：休整 30% / 锻造 `+` / **付费研究**（`Screens/run/TechPicker.tscn` 选择器：全部 eligible + 稀有度徽 + 价格）。
- 科技加成在 `BattleSim.AddUnit(side==0)` 里按四维过滤器累加（与技能被动同一条加法）；
  长局每场开战前由 `CampaignBindTechs` 重新灌入（`StartRound` 重建 Battle 时会重新应用）。

## 6. 情报卡状态网格（MODULE_5）

`Screens/hud/status_grid.gd`：挂在 `MiniInfoCard` 的 `StatusRow` 里（仍在 HP 行**上方**）。

- 两段：**本体（英雄）状态** → 2px 金色分隔线 → **单位专属控制/皮相状态**；
- `GridContainer` 每行 **5 个**，超出自动换行；
- 禁魔领域（`status_immune`）→ 本体段**整段隐藏**（连灰图标都不画），只留控制段；
- 悬停任一枚徽章 → 连环提示（`badge_hovered`）。

## 7. 自检与验收读数

`--check` 新增 `BatonEChecks`（C#，53 项）+ 情报卡网格两条 GDScript 断言：

- 60 秒平局（真僵持：双方皇家骑士 60 秒打不死）→ Draw / 0 光点 / 0 本体血 / 无狂暴；反向：一方死 → 不判平局；
- 塔带 structure、攻城车打不到空中、弓箭手能打空中、窃魔法刃对 mana / summon 加伤；
- 减速 0.5×0.5=0.25、0 倍率定身且不产生 NaN、攻击 0 = 缴械；
- 同类型不同来源 +时长、同来源刷新、皮相同源只 1 图标；
- 硬控打断顶盾进满 CD、沉默挡顶盾不挡三连射/长枪；
- 禁魔领域挡眩晕、吃压制；
- 冲锋第 1 次最近 / 第 2 次按 pop_weight 再按低血（含反向验错）；
- 商店 2 位（通用/单位）、买后入袋、不能重复买；营火付费研究扣金、三选一互斥；
- 情报卡网格：hero=6 + cc=2 / divider=1 / cols=5；`status_immune` → hero=0。

截图配方：`baton_e_shop_tech` / `baton_e_campfire_picker` / `baton_e_campfire_tech` / `baton_e_info_card_cc`（1920×1080）。

## 8. 数值 diff（P0-1 要求单列）

**改了的：**

| 位置 | 字段 | 旧 | 新 | 依据 |
|---|---|---|---|---|
| units.json › alliance_crossbowman | armor_pen_flat | 1.0 | 0.0 | 任务单明确授权归零 |
| units.json › watchtower / arrow_tower / enemy_defense_tower / black_iron_tower | tags | 无 | `["structure"]` | 四维标签要求（不是战斗数值） |
| units.json › alliance_siege_engine | attack_plane_override | 无 | `["ground"]` | 任务单明确要求 |
| units.json › bandit_chief | max_mana | 无 | 60 | `HasMana` 需要一个 > 0 的施法者（**占位**，魔法尚未消耗） |
| units.json › alliance_footman / pikeman / archer / crossbowman / militia | skills[] | 无 | 六段技能 | 任务单逐条指定 |

**新增单位（基础数值为占位，等制作人定稿）：**

| 单位 | hp / 攻 / CD / 射程 / 甲 / 移速 / pop | 说明 |
|---|---|---|
| 破法者 spellbreaker | 12 / 3 / 1.9 / 600 / 1 中甲 / 4.3 / [2,3,4] | 照远程轻甲同档录入 |
| 禁魔傀儡 golem | 30 / 4 / 2.2 / 105 / 3 重甲 / 3.4 / [3,5,8] | 照重甲前排同档录入 |
| 骑士 knight | 18 / 5 / 2.2 / 105 / 1 中甲 / 5.4 / [2,3,5] | 与既有骑兵同档 |

**技能 / 科技里的数值**（同样标注为占位，制作人可直接改 JSON）：
顶盾双速 −50%；长枪 +40 射程 / +1 攻 / 条件 +2；三连射 3 发 + 装填 1.5×；箭术 +50 射程 / 双速 +10%；
窃魔 +60 射程 / 条件 +2；铁骑 +10% 移速 / 蓄势 ×2；冲锋 +2 与击晕 2s；民兵 +2 HP / +1 攻；
科技：common 40 金、uncommon 70 金、rare 110 金，通用链每级 +1（秘银攻 +2），单位科技 45/45/70。

**刻意没动的**：所有既有单位 / 卡牌 / 敌人 / 关卡 / 经济数值一律未调；`--simulate` 读数仅作观测。

## 9. 已知红项（如实上报）

`--simulate --games=20` 的 `SMOKE FAIL` **不是本棒引入**：
`level_t1_01/03/04/05 overlap>0`（`after=0`，即分离后无叠模）。
A/B 证据：在提交 `5e5791d`（本棒只落了 MODULE_1）上跑同一命令，输出逐字一致（`avg_rounds 3.40 / overlap 0.6 / 同 3 个关卡`）。
按 P0-9 与任务单「不许改判据凑绿」，本棒**未修改**该门禁，只把读数原样上报。
