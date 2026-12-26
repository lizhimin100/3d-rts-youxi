extends Control

const Juice = preload("res://Screens/world/art/juice_config.gd")
var links: Array = []
var at: Vector2
var stars: int
var age := 0.0
var cfg := Juice.av()

func _ready() -> void:
	mouse_filter = MOUSE_FILTER_IGNORE
	z_index = 10

func _process(delta: float) -> void:
	age += delta
	if age >= maxf(cfg.pop_sec, cfg.link_sec):
		queue_free()
	queue_redraw()

func _draw() -> void:
	var t := clampf(age / cfg.pop_sec, 0, 1)
	var gold := Color("F3C85A")
	for i in 16:
		var p := at + Vector2.from_angle(i * TAU / 16) * float(cfg.dust_px) * Vector2(1,.36) * sqrt(t)
		draw_circle(p, (1 + t) * (5 + i % 5), Color(0.87,.72,.51,.44*(1-t)))
	if stars > 1:
		for i in stars:
			var p := at + Vector2((i-(stars-1)*.5)*26,-cfg.dust_px*(1+t*.32))
			var r := sin(t*PI)*17
			for k in 4:
				draw_line(p, p+Vector2.from_angle(k*PI/2)*r, Color(gold,1-t*t), 4,true)
			draw_circle(p,r*.3,Color.WHITE)
	var q := clampf(age/cfg.link_sec,0,1)
	for link in links:
		var a: Vector2 = link[0]
		var b: Vector2 = link[1]
		var mid := (a+b)*.5 + Vector2.UP*float(cfg.link_arc)
		var pts := PackedVector2Array()
		for i in 25:
			pts.append(a.bezier_interpolate(mid,mid,b,q*i/24))
		draw_polyline(pts, Color(.09,.07,.05,.55*(1-q)),5,true)
		draw_polyline(pts, Color(gold,1-q*q),2,true)
		draw_circle(pts[-1],9,Color(gold,.25*(1-q)))
		draw_circle(pts[-1],4,Color(Color.WHITE,1-q*q))
