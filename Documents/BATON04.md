# BATON_04 双场景与敌声验收

加载清单为 AGENTS.md、00 全文、02 §3、§6、§7、§9。基线 5e699611574577404f3874f1cc212cfbb06e8b4f。入口为 Tools/run-game.ps1。

## 重建与保留

- 规划场改用三灯、独立天空和环境色、木桌与嵌铜边框。缩窄视角。保留格心、镜头安全框和真实拾取。空位用加号，已建格用内框，支援按桥返回的邻格描边。
- 战场使用冷色轮廓、石路和中央刻环。四面旗移至台沿，材质区分阵营布料与金属饰边。保留自动取景、单兵层、塔、变体雾和 SSAO、辉光及阴影数据契约。台沿无碰撞，地面仍为零高平面。
- 光团保留命中时序，调整起点、弧线、拖尾和冲击亮芯。每族五事件各两版合成发声。沿用原音效素材并调整冷却、优先级与增益。SFX_WORLD、VO_ENEMY、SFX_UI 的上限分别为 12、2、4。前两者各有压缩器，Master 保留限幅器。VO 和强碰撞压低 BGM。
- 90 个文件通过实际流加载与 PCM 检查。30 个 VO 样本 RMS 为 −9.84 至 −7.36 dBFS，峰值 −2.85 dBFS。测试走真实事件、装载和声部分配，在播放前静音返回，不能证明最终混音无削波或听感合格。试听 .artifacts/BATON04/voices.wav 按豺狼人、史莱姆、黑铁领主排列，每组为登场、意图、攻击、受击、败亡。

## 两轮实机复看

首轮在 .artifacts/shots/pass1/，终版在 .artifacts/shots/。均为 --shot 同名夹具，1920×1080。

| 首轮 | 修正 | 终版 |
|---|---|---|
| reforge07_default_opening.png | 桌面散草太亮，压低草色并补林下苔地 | reforge07_default_opening.png |
| baton04_support.png | 高亮发白，改淡填色，先放农场再拖兵营，验 neighbor=1 | baton04_support.png |
| reforge07_first_contact.png | 旗挡头像、路面太白、敌兵仍在落地，改旗位、石色及取帧 | baton04_clash.png |
| av01_orb_volley_mid.png | 光团贴左边栏，收进安全区并加强弧线和亮芯 | av01_orb_volley_mid.png |

补拍 baton04_fast、av01_crimson、baton04_defeat、roster02_04_mass_battle。八张均 SHOT PASS。80 人图是密度样片。1 倍和 2 倍交战图使用真实战斗，跳过图为敌方反击。败亡图取帧时目标已消失，碎裂与气泡由状态断言验证。

## 数值 diff

相对快照，Model、R1、网格、格子尺寸、玩法与经济数值 0 改动。Content/data 仅音频清单、观感和截图夹具变化。--check 返回 CHECK PASS 1208 / FAIL 0。--simulate --games=100 返回 ok=true，完整 SIM 与基线相同，100 局 240 轮，胜 1 负 99。既有胜率 1% 和平均 2.4 轮两项超界原样保留。最终命令退出码均为 0。

日志在 .artifacts/logs/final*.log。未发现音频警告、资源缺失或脚本错误。另有系统根证书读取、着色器缓存写入、控件锚点、无头渲染材质空值和退出资源回收诊断。导入另报编辑器设置保存失败。未改系统设置。未推送或执行禁止的 Git 操作。
