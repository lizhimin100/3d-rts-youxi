extends RefCounted
## 职责：**全项目唯一的随机种子来源**（交互局的"真熵"）。
## 属于：Screens/run（只被场景脚本调用；Model 只消费种子，不自己取熵）。
##
## 为什么要有这个文件（BATON_A 2026-12-07）：
##   · 旧实现把战斗种子里写死在场景里（`战役战场.gd` 的 20261122），
##     于是**每一场战斗都是同一副洗牌顺序** —— 新局、换节点、重开全部抽到同样的手牌，
##     肉鸽的"随机"彻底消失（实战反馈的 P0）。
##   · 交互局的种子必须来自**外部熵**（时钟微秒 + 墙钟毫秒 + 进程号 + 自增计数）；
##     只有无头自检 / 推演 / 截图（`App.test_mode`）才允许用固定值复现。
##
## 纪律：
##   · 不读 `App`（`--script` 模式没有自动加载），测试模式由**调用方显式传布尔**；
##   · 输出恒在 1 .. 0x7FFFFFFF（C# `Rng` 是 31 位 xorshift32 状态）；
##   · 同一个进程内连续调用 `entropy()` **必定不同**（内部自增计数兜底），
##     时钟分辨率再粗也不会撞种子。

const TEST_SEED := 20261122
const MASK := 0x7FFFFFFF

## 进程内自增计数：保证同微秒内的连续调用也不撞。
static var _serial := 0


## 外部熵：微秒时钟 ⊕ 墙钟毫秒 ⊕ 进程号 ⊕ 自增计数。
static func entropy() -> int:
	_serial += 1
	var usec := Time.get_ticks_usec()
	var unix_ms := int(Time.get_unix_time_from_system() * 1000.0)
	var pid := OS.get_process_id()
	var h := usec
	h = (h * 6364136223846793005 + unix_ms) & 0x7FFFFFFFFFFFFFFF
	h = _mix(h)
	h = (h + pid * 2654435761) & 0x7FFFFFFFFFFFFFFF
	h = _mix(h)
	h = (h + _serial * 40503) & 0x7FFFFFFFFFFFFFFF
	h = _mix(h)
	h = h & MASK
	if h == 0:
		h = 1
	return h


## 场景用：显式 `--run-seed=N` 永远优先（回归/复盘要复现）；
## 否则测试模式拿固定值，交互局拿真熵。
static func resolve(explicit_arg: String, test_mode: bool) -> int:
	var text := explicit_arg.strip_edges()
	if not text.is_empty():
		var given := int(text) & MASK
		if given == 0:
			given = 1
		return given
	if test_mode:
		return TEST_SEED
	return entropy()


## 一局之内**每一场战斗**各自独立的派生种子（同一局可复现、不同场必不同）。
## 混入节点 id 与战斗序号，保证"同一层换个节点""同一节点重开"都不会撞。
static func battle(run_seed: int, node_id: int, battle_index: int = 0) -> int:
	var h := run_seed & MASK
	h = _mix((h * 1103515245 + 12345 + 7919 * (node_id + 1)) & 0x7FFFFFFFFFFFFFFF)
	h = _mix((h + 40503 * (battle_index + 1)) & 0x7FFFFFFFFFFFFFFF)
	h = h & MASK
	if h == 0:
		h = 1
	return h


## 重开 / 下一场：交互局换真熵，测试模式退回确定性 +1（截图与自检保持稳定）。
static func next(current: int, test_mode: bool) -> int:
	if test_mode:
		var n := (current + 1) & MASK
		return n if n != 0 else 1
	return entropy()


## 64 位"雪崩"混合（xorshift64* 的乘子；乘子必须 < 2^63，否则 GDScript 报
## "Cannot represent ... as a 64-bit signed integer"）。
static func _mix(h: int) -> int:
	h = h ^ (h >> 33)
	h = (h * 0x2545F4914F6CDD1D) & 0x7FFFFFFFFFFFFFFF
	h = h ^ (h >> 33)
	return h
