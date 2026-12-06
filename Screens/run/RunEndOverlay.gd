extends Control
## 职责：长局结算（征服第一层 · 胜利 / 征途陨落 · 战败）+ 一键重开。
## 属于：Screens/run
## 纪律：统计与最终牌组只读 RunState 快照；重开由 RunRoot 新建 RunState。

signal restart_requested

const Juice := preload("res://Screens/world/art/juice_config.gd")
const CHIP_STYLE := "res://Content/ui/styles/run_chip.tres"

@onready var _dim: Panel = %Dim
@onready var _title: Label = %Title
@onready var _subtitle: Label = %Subtitle
@onready var _layer_stat: Label = %LayerStat
@onready var _enemy_stat: Label = %EnemyStat
@onready var _gold_stat: Label = %GoldStat
@onready var _deck_title: Label = %DeckTitle
@onready var _deck_grid: GridContainer = %DeckGrid
@onready var _restart_btn: Button = %RestartButton

var _victory := false


func _ready() -> void:
	visible = false
	_restart_btn.pressed.connect(func() -> void: restart_requested.emit())
	_dim.modulate.a = Juice.run_dim_alpha()


func open(info: Dictionary, planning: Dictionary, victory: bool) -> void:
	_victory = victory
	visible = true
	modulate.a = 0.0
	_title.text = I18n.t("run.end.victory.title") if victory else I18n.t("run.end.defeat.title")
	_subtitle.text = I18n.t("run.end.victory.subtitle") if victory else I18n.t("run.end.defeat.subtitle")
	_title.add_theme_color_override("font_color",
		Color(0.851, 0.71, 0.361, 1) if victory else Color(0.69, 0.27, 0.20, 1))
	_layer_stat.text = I18n.t("run.end.stats.layer", {
		"n": int(info.get("layer_reached", 0)), "max": int(info.get("layers", 7))})
	_enemy_stat.text = I18n.t("run.end.stats.enemies", {"n": int(info.get("enemies_defeated", 0))})
	_gold_stat.text = I18n.t("run.end.stats.gold", {"n": int(info.get("gold_earned", 0))})
	var deck: Array = info.get("deck", [])
	_deck_title.text = I18n.t("run.end.deck", {"n": deck.size()})
	_restart_btn.text = I18n.t("run.end.restart")
	_rebuild_deck(deck)
	var t := create_tween()
	t.tween_property(self, "modulate:a", 1.0, Juice.run_overlay_fade_in())


func _rebuild_deck(deck: Array) -> void:
	for child in _deck_grid.get_children():
		child.queue_free()
	var style := load(CHIP_STYLE) as StyleBox
	for raw in deck:
		var row: Dictionary = raw
		var chip := PanelContainer.new()
		chip.custom_minimum_size = Vector2(148, 40)
		chip.mouse_filter = Control.MOUSE_FILTER_IGNORE
		if style != null:
			chip.add_theme_stylebox_override("panel", style)
		var label := Label.new()
		label.text = I18n.t(String(row.get("name_key", "card." + String(row.get("card_id", "")))))
		label.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
		label.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
		label.add_theme_font_size_override("font_size", 14)
		label.add_theme_color_override("font_color",
			Color(1.0, 0.86, 0.45) if bool(row.get("upgraded", false))
			else Color(0.953, 0.906, 0.808))
		chip.add_child(label)
		_deck_grid.add_child(chip)


func probe_text() -> String:
	return "victory=%d chips=%d" % [1 if _victory else 0, _deck_grid.get_child_count()]
