extends Control
## 职责：**只算手牌几何**——每张牌的目标锚点坐标、轻微扇形弧度与旋转角、整排缩放。
##       不创建卡牌、不播动画、不判断规则；动画全部由 `卡牌动画层.gd` 用 Tween 插值。
## 属于：Screens/hud（挂在 战役HUD.tscn 的 HandArea 上）
##
## 为什么把几何单独拆出来：
##   · 手牌区是**锚在底边的一条带**（换分辨率只会变宽变窄），槽位必须按它实时算，
##     不能写死像素；写死在 4K / 1600x720 上必然歪；
##   · 扇形参数是"手感旋钮"，制作人要能在编辑器里直接拖：全部是 @export，
##     选中 HandArea 节点改数值即可，不需要动代码。
##
## 节点契约：本脚本只依赖自己的 rect（锚点由 战役HUD.tscn 定义）。

## 一张牌的设计宽度（与 卡牌.tscn 的 custom_minimum_size 对齐）
@export var card_width: float = 150.0
## 一张牌的设计高度（与 卡牌.tscn 对齐）
@export var card_height: float = 226.0
## 相邻牌的水平间隙
@export var card_gap: float = 10.0
## 中间那张比两边抬高多少像素（扇形弧高）
@export var arc_lift: float = 20.0
## 两端最大的倾斜角（度）；中间为 0
@export var max_rotation_deg: float = 7.0
## 手牌太多时整排最小的等比缩放（低于这个就把牌叠起来）
@export_range(0.4, 1.0, 0.01) var min_scale: float = 0.62
## 矮屏（窗口物理高度 < small_screen_height）整排**再放大一档**：
## canvas_items + aspect=expand 下 1600×720 的画布是 2400×1080，卡面字按 0.667 缩到物理像素，
## 不放大就会糊成一团。整排等比放大比单独放大字号更稳（不会把说明挤成更多行）。
@export var small_screen_scale: float = 1.22
## 矮屏阈值（窗口物理高度，像素）
@export var small_screen_height: float = 960.0
## 整排相对手牌区底边的内缩
@export var bottom_margin: float = 4.0


## 这一档允许的最大缩放（1080p = 1.0；矮屏 = small_screen_scale）。
func max_scale() -> float:
	var win_h := float(DisplayServer.window_get_size().y)
	if win_h > 0.0 and win_h < small_screen_height:
		return small_screen_scale
	return 1.0


## 整排等比缩放：可用宽度放不下就缩，永远不溢出左右面板。
func slot_scale(count: int) -> float:
	if count <= 0:
		return 1.0
	var avail := size.x
	if avail <= 1.0:
		return 1.0
	var need := float(count) * card_width + float(maxi(count - 1, 0)) * card_gap
	return clampf(avail / maxf(need, 1.0), min_scale, max_scale())


## 第 i 张（共 count 张）的手牌中心在**全局屏幕坐标**里的位置。
func slot_center_global(i: int, count: int) -> Vector2:
	var rect := get_global_rect()
	var s := slot_scale(count)
	var n := maxi(count, 1)
	var step := card_width * s + card_gap * s
	var cx := rect.position.x + rect.size.x * 0.5
	var bottom := rect.position.y + rect.size.y - bottom_margin
	var t := _fan_t(i, n)
	var lift := arc_lift * (1.0 - t * t)
	var cy := bottom - card_height * s * 0.5 - lift
	return Vector2(cx + (float(i) - float(n - 1) * 0.5) * step, cy)


## 第 i 张的旋转角（弧度）。中间 0，两端 ±max_rotation_deg。
func slot_rotation(i: int, count: int) -> float:
	return deg_to_rad(max_rotation_deg) * _fan_t(i, maxi(count, 1))


## -1（最左）… 0（中间）… +1（最右）
func _fan_t(i: int, count: int) -> float:
	if count <= 1:
		return 0.0
	var half := float(count - 1) * 0.5
	return clampf((float(i) - half) / half, -1.0, 1.0)


## 手牌区在全局坐标里的矩形（拖拽"回到手牌区就取消"的判据之一）。
func area_rect_global() -> Rect2:
	return get_global_rect()
