# 方块军团 02 接入验收 · 2026-12-26
加载清单为 00 全文、AGENTS、02 §3–7、§9、交接单、交付清单及事件帧表。
## UNIT_REPLACEMENT_MAP
|单位|旧路径|现路径|骨骼|动作|
|---|---|---|---|---|
|alliance_footman|res://美术/单位/联盟/步兵/方块人_联盟步兵.glb|res://Content/art/模型/units_reforge_02/alliance/infantry.glb|25|attack, death, guard_attack, guard_death, guard_hurt, guard_idle, guard_lower, guard_raise, guard_walk, hurt, idle, walk|
|alliance_pikeman|res://美术/单位/联盟/长枪兵/长枪兵.glb|res://Content/art/模型/units_reforge_02/alliance/spearman.glb|25|walk, idle, hurt, guard_walk, guard_raise, guard_lower, guard_idle, guard_hurt, guard_death, guard_attack, death, attack, cast|
|alliance_archer|空|res://Content/art/模型/units_reforge_02/alliance/archer.glb|25|attack, cast, death, hurt, idle, walk|
|alliance_crossbowman|res://Content/art/模型/方块人/方块人_弩兵.glb|res://Content/art/模型/units_reforge_02/alliance/crossbowman.glb|25|death, hurt, idle, idle_b, reload, shoot, walk, attack|
|alliance_cavalry|空|空|—|保持原状|
|alliance_ranger|空|空|—|保持原状|
|alliance_royal_knight|空|空|—|保持原状|
|alliance_militia|res://美术/单位/联盟/民兵/民兵.glb|res://Content/art/模型/units_reforge_02/alliance/militia.glb|25|walk, idle, hurt, guard_walk, guard_raise, guard_lower, guard_idle, guard_hurt, guard_death, guard_attack, death, attack|
|bandit_scout|res://美术/单位/豺狼人/豺狼人斥候/豺狼人斥候.glb|res://Content/art/模型/units_reforge_02/enemies/gnoll_scout.glb|18|walk, idle, hurt, death, attack|
|bandit_marauder|res://美术/单位/豺狼人/豺狼人战士/豺狼人战士.glb|res://Content/art/模型/units_reforge_02/enemies/gnoll.glb|18|walk, roar, idle, hurt, death, attack|
|bandit_chief|res://美术/单位/豺狼人/豺狼人萨满/豺狼人萨满.glb|res://Content/art/模型/units_reforge_02/enemies/gnoll_shaman.glb|18|walk, roar, idle, hurt, death, attack, cast|
|bandit_lord|res://美术/单位/豺狼人/豺狼人酋长/豺狼人酋长.glb|res://Content/art/模型/units_reforge_02/enemies/gnoll_chief.glb|18|walk, roar, idle, hurt, death, attack|
|bandit_sentry|res://美术/单位/豺狼人/豺狼人哨兵/豺狼人哨兵.glb|res://Content/art/模型/units_reforge_02/enemies/gnoll_sentinel.glb|18|walk, roar, idle, hurt, death, attack|
|bandit_plunderer|res://美术/单位/豺狼人/豺狼人掠夺者/豺狼人掠夺者.glb|res://Content/art/模型/units_reforge_02/enemies/gnoll_raider.glb|18|walk, roar, idle, hurt, death, attack|
|small_slime|res://美术/单位/史莱姆/小型史莱姆/小型史莱姆_水.glb|res://Content/art/模型/units_reforge_02/enemies/slime.glb|4|idle, walk, attack, hurt, death|
|medium_slime|res://美术/单位/史莱姆/中型史莱姆/中型史莱姆_水.glb|res://Content/art/模型/units_reforge_02/enemies/slime_medium_water.glb|4|idle, walk, attack, hurt, death|
|black_iron_warrior|res://美术/单位/黑铁/黑铁战士/黑铁战士.glb|res://Content/art/模型/units_reforge_02/enemies/blackiron.glb|25|walk, idle, hurt, guard_walk, guard_raise, guard_lower, guard_idle, guard_hurt, guard_death, guard_attack, death, attack|
|iron_knight|res://Content/art/模型/野怪/豺狼人战士.glb|res://Content/art/模型/units_reforge_02/alliance/knight.glb|26|attack, dash, death, hurt, idle, walk, guard_raise, guard_idle, guard_lower|
|watchtower_bolt|res://Content/art/模型/哨塔.glb|res://Content/art/模型/哨塔.glb|—|保持原状|
|arrow_tower_bolt|res://Content/art/模型/哨塔_中.glb|res://Content/art/模型/哨塔_中.glb|—|保持原状|
|enemy_defense_tower|res://Content/art/模型/箭塔.glb|res://Content/art/模型/箭塔.glb|—|保持原状|
|black_iron_tower|res://Content/art/模型/箭塔.glb|res://Content/art/模型/箭塔.glb|—|保持原状|
|alliance_siege_engine|空|空|—|保持原状|
|murloc_slave|空|空|—|保持原状|
|murloc_raider|空|空|—|保持原状|
|murloc_hunter|空|空|—|保持原状|
|murloc_lord|空|空|—|保持原状|
|alliance_spellbreaker|空|res://Content/art/模型/units_reforge_02/alliance/spellbreaker.glb|25|attack, cast, death, hurt, idle, idle_alt, walk|
|alliance_golem|空|res://Content/art/模型/units_reforge_02/alliance/golem.glb|14|attack, attack_alt, dash, death, hurt, idle, walk|
|alliance_knight|res://Content/art/模型/精模/骑士.glb|res://Content/art/模型/units_reforge_02/alliance/knight.glb|26|attack, dash, death, hurt, idle, walk, guard_raise, guard_idle, guard_lower|

铁之骑士复用敌色骑士。领主仍禁用。骑兵、游侠、皇家骑士、攻城车和鱼人四种无一一对应交付，保留原配置。没有为交付库新增单位。
## DYE_SOCKET_AND_TIMING_AUDIT
单兵层经 ArtKit 与 ModelFactory 加载。team / team_trim 各实例复制并覆盖，蓝金 305DA5 / D9B55C，红黑 BB342C / 16120F。史莱姆按原件保留不透明高光和发光。无外置纹理，色域及 mipmap 贴图选项不适用。前向 −Z，上 +Y，绑定最低点约 0。按原有 heading 旋转，未额外转身。
攻击序号、剩余冷却、冲锋及技能表现由内核快照透传。按 30 fps 事件帧预播，首击可直接跳至事件姿势。弓弩使用携矢骨 shield，萨满用 axe，破法者用 weapon_R。枪尖、长矛和胶体随原骨架运动。未逐帧比对全部命中及投射物落点。
|资产|XYZ 米|命中帧|发射帧|动作|
|---|---|---|---|---|
|infantry|[1.30146, 1.755, 0.77517]|11|—|attack, death, guard_attack, guard_death, guard_hurt, guard_idle, guard_lower, guard_raise, guard_walk, hurt, idle, walk|
|militia|[1.33638, 1.722, 0.7395]|11|—|walk, idle, hurt, guard_walk, guard_raise, guard_lower, guard_idle, guard_hurt, guard_death, guard_attack, death, attack|
|crossbowman|[1.27838, 1.72, 1.2545]|—|16|death, hurt, idle, idle_b, reload, shoot, walk, attack|
|spearman|[1.178, 2.27, 0.61529]|11|—|walk, idle, hurt, guard_walk, guard_raise, guard_lower, guard_idle, guard_hurt, guard_death, guard_attack, death, attack, cast|
|archer|[0.927, 1.722, 1.003]|—|18|attack, cast, death, hurt, idle, walk|
|farmer|[1.35713, 1.62, 0.6749]|11|—|attack, carry_gold, carry_gold_idle, carry_wood, death, hurt, idle, idle_scratch, idle_stretch, walk|
|swordsman|[1.77005, 2.57, 1.23609]|11|—|idle, walk, attack, hurt, death|
|spellbreaker|[1.45266, 1.798, 0.80317]|11|—|attack, cast, death, hurt, idle, idle_alt, walk|
|musketeer|[0.77386, 1.42, 1.12849]|—|16|attack, death, hurt, idle, idle_alt, reload, walk|
|knight|[1.28627, 2.82, 2.1498]|13|—|attack, dash, death, hurt, idle, walk, guard_raise, guard_idle, guard_lower|
|golem|[2.65, 4.304, 1.22128]|15|—|attack, attack_alt, dash, death, hurt, idle, walk|
|blackiron|[1.43046, 1.693, 0.79717]|11|—|walk, idle, hurt, guard_walk, guard_raise, guard_lower, guard_idle, guard_hurt, guard_death, guard_attack, death, attack|
|gnoll|[1.2578, 1.96, 1.28204]|14|—|walk, roar, idle, hurt, death, attack|
|gnoll_scout|[1.14455, 1.76, 1.16157]|11|—|walk, idle, hurt, death, attack|
|gnoll_chief|[1.3605, 2.31258, 1.69776]|14|—|walk, roar, idle, hurt, death, attack|
|gnoll_sentinel|[1.24612, 2.60144, 1.36881]|14|—|walk, roar, idle, hurt, death, attack|
|gnoll_raider|[1.39376, 2.06, 1.59773]|14|—|walk, roar, idle, hurt, death, attack|
|gnoll_shaman|[1.18274, 2.22839, 1.17859]|—|14|walk, roar, idle, hurt, death, attack, cast|
|slime_boss|[2.45, 2.0891, 2.45009]|12|—|idle, walk, attack, hurt, death|
|slime|[0.88, 0.75968, 0.88]|12|—|idle, walk, attack, hurt, death|
|slime_small_leaf|[0.88, 0.74435, 0.90024]|12|—|idle, walk, attack, hurt, death|
|slime_small_rock|[0.90402, 0.785, 0.90402]|12|—|idle, walk, attack, hurt, death|
|slime_medium_water|[1.32, 1.13952, 1.32]|12|—|idle, walk, attack, hurt, death|
|slime_medium_leaf|[1.32, 1.15327, 1.35036]|12|—|idle, walk, attack, hurt, death|
|slime_medium_rock|[1.35604, 1.17215, 1.35604]|12|—|idle, walk, attack, hurt, death|
|slime_large_water|[1.88, 1.57934, 1.88]|12|—|idle, walk, attack, hurt, death|
|slime_large_leaf|[1.88, 1.6498, 1.9179]|12|—|idle, walk, attack, hurt, death|
|slime_large_rock|[1.92858, 1.64388, 1.92858]|12|—|idle, walk, attack, hurt, death|
## 数值 diff
GAMEPLAY_STAT_DIFF = 0。units.json 仅 18 个 model_path 和 3 个 render 变化。
## VERIFY_TELEMETRY
Tools/run-game.ps1 导入 28 份，SHA256 全一致，28 个独立 UID。专项 194 段动作、循环、骨骼轨道、挂点与换色通过。硬路径 615 条通过。日志另有根证书、编辑器设置保存、着色器缓存与退出资源泄漏错误。
CHECK PASS 1195 / FAIL 1。G730 在 ticks=1 一致性失败，先前 check07b1.log 在 ticks=80 也有此项失败。reforge07 共 11/12 通过，expedition_loop 两次实测 pool/live 为 10/10，期望 12/12。保持跳过战斗与判据原样。
模拟 100/100 完成，0 异常、卡死、残留重叠。胜率 0%，平均 1.8 轮，观察带两项红。
## SIX_LIVE_SCREENSHOTS_AND_VISION_CRITIQUE
Godot 4.7.2 Forward+ RTX 5060，1920×1080。营地是真实拖放，其余是正式表现层的验收布景。80 人使用模拟出手时间，不含寻路和结算开销。一次采样 60 FPS，1083 次绘制，显存 360872224 B，10 轮动画推进与骨姿更新平均 0.4667 ms，未分离 GPU 蒙皮。
- [roster02_01_lineup](../.artifacts/shots/roster02_01_lineup.png) 全员入镜，骑士与后排轮廓略近。
- [roster02_02_faction_dye](../.artifacts/shots/roster02_02_faction_dye.png) 同型双色清楚，史莱姆主要靠额饰区分。
- [roster02_03_camp_view](../.artifacts/shots/roster02_03_camp_view.png) 真实建造与训练六人，圈与脚点对齐。
- [roster02_04_mass_battle](../.artifacts/shots/roster02_04_mass_battle.png) 晴丘 80 人，密集纵深有遮挡。
- [roster02_05_action_close](../.artifacts/shots/roster02_05_action_close.png) 枪刺与弩矢可见，骑士冲锋为定格，血条较细。
- [roster02_06_death_ground](../.artifacts/shots/roster02_06_death_ground.png) 死亡末帧，骑士和史莱姆相邻，部分兵器仍朝上。
## LEGACY_CLEANUP_CANDIDATES
仅列运行代码和数据未检出完整路径的旧资产。排除自动资产索引和导入记录，动态引用、预览图和编辑器使用需人工确认。未删除。
- 美术/单位/史莱姆/中型史莱姆/中型史莱姆_岩石.glb
- 美术/单位/史莱姆/中型史莱姆/中型史莱姆_岩石.png
- 美术/单位/史莱姆/中型史莱姆/中型史莱姆_树叶.glb
- 美术/单位/史莱姆/中型史莱姆/中型史莱姆_树叶.png
- 美术/单位/史莱姆/中型史莱姆/中型史莱姆_水.glb
- 美术/单位/史莱姆/史莱姆老大/史莱姆老大.glb
- 美术/单位/史莱姆/史莱姆老大/史莱姆老大.png
- 美术/单位/史莱姆/大型史莱姆/大型史莱姆_岩石.glb
- 美术/单位/史莱姆/大型史莱姆/大型史莱姆_岩石.png
- 美术/单位/史莱姆/大型史莱姆/大型史莱姆_树叶.glb
- 美术/单位/史莱姆/大型史莱姆/大型史莱姆_树叶.png
- 美术/单位/史莱姆/大型史莱姆/大型史莱姆_水.glb
- 美术/单位/史莱姆/大型史莱姆/大型史莱姆_水.png
- 美术/单位/史莱姆/小型史莱姆/小型史莱姆_岩石.glb
- 美术/单位/史莱姆/小型史莱姆/小型史莱姆_岩石.png
- 美术/单位/史莱姆/小型史莱姆/小型史莱姆_树叶.glb
- 美术/单位/史莱姆/小型史莱姆/小型史莱姆_树叶.png
- 美术/单位/史莱姆/小型史莱姆/小型史莱姆_水.glb
- 美术/单位/联盟/步兵/方块人_联盟步兵.glb
- 美术/单位/联盟/步兵/方块人_联盟步兵_图标_128.png
- 美术/单位/联盟/步兵/方块人_联盟步兵_图标_64.png
- 美术/单位/联盟/步兵/方块人_联盟步兵_方块人_联盟步兵_主体.png
- 美术/单位/联盟/民兵/民兵.glb
- 美术/单位/联盟/长枪兵/长枪兵.glb
- 美术/单位/豺狼人/豺狼人哨兵/豺狼人哨兵.glb
- 美术/单位/豺狼人/豺狼人战士/豺狼人战士.glb
- 美术/单位/豺狼人/豺狼人掠夺者/豺狼人掠夺者.glb
- 美术/单位/豺狼人/豺狼人斥候/豺狼人斥候.glb
- 美术/单位/豺狼人/豺狼人萨满/豺狼人萨满.glb
- 美术/单位/豺狼人/豺狼人酋长/豺狼人酋长.glb
- 美术/单位/黑铁/黑铁战士/黑铁战士.glb
- Content/art/模型/精模/破法者.glb
- Content/art/模型/精模/骑士.glb
- Content/art/模型/精模/魔金傀儡.glb
- Content/art/模型/方块人/方块人_农民.glb
- Content/art/模型/方块人/方块人_农民_主体.png
- Content/art/模型/方块人/方块人_农民_方块人_农民_主体.png
- Content/art/模型/方块人/方块人_弩兵.glb
- Content/art/模型/方块人/方块人_弩兵_主体.png
- Content/art/模型/方块人/方块人_弩兵_单位色板.png
- Content/art/模型/方块人/方块人_弩兵_方块人_弩兵_主体.png
- Content/art/模型/方块人/方块人_步兵.glb
- Content/art/模型/方块人/方块人_联盟步兵_方块人_联盟步兵_主体.png
- Content/art/模型/野怪/匕首.glb
- Content/art/模型/野怪/匕首_野怪_色板.png
- Content/art/模型/野怪/流星锤.glb
- Content/art/模型/野怪/流星锤_野怪_色板.png
- Content/art/模型/野怪/豺狼人战士.glb
- Content/art/模型/野怪/豺狼人战士_野怪_色板.png
- Content/art/模型/野怪/豺狼人斥候.glb
- Content/art/模型/野怪/豺狼人斥候_野怪_色板.png
- Content/art/模型/野怪/豺狼人萨满.glb
## GIT_STATUS
保留原工作区，未提交、未推送、未删旧资产。导入同步生成三份 ui 翻译文件。
~~~
 M Content/data/screens.json
 M Content/data/units.json
 M Content/i18n/ui.csv
 M Content/i18n/ui.en.translation
 M Content/i18n/ui.note.translation
 M Content/i18n/ui.zh.translation
 M Content/keys/assets.json
 M Content/manifest.json
 M Model/Battle/CampReforge07Checks.cs
 M Model/Battle/Knight01Checks.cs
 M Model/Board/BoardSession.cs
 M Model/Planning/BlueprintState.cs
 M Model/Squad/BattleSim.cs
 M Model/Squad/BattleState.cs
 M Model/Squad/CampaignSession.cs
 M Screens/bridge/ModelBridge.cs
 M Screens/hud/卡牌动画层.gd
 M Screens/hud/战役HUD.gd
 M Screens/hud/蓝图栏.gd
 M Screens/world/art/模型工厂.gd
 M Screens/world/art/骨骼动画.gd
 M Screens/world/battle/战役战场.gd
 M Screens/world/units/单位血条.gd
 M Screens/world/units/单兵层.gd
 M Tests/checks/check_all.gd
?? Content/art/units_reforge_02.json
?? Content/art/模型/units_reforge_02/
?? Documents/ROSTER02.md
?? Tests/checks/roster02.gd
?? Tests/checks/roster02.tscn
?? 补充deepseek协议与新模型路径.miora

~~~
