extends RefCounted
## 无碰撞的嵌铜台沿。所有木条、包角和铆钉按材质合批。
var batches := {}

func bar(p: Vector3, size: Vector3, finish: String, yaw := 0.0) -> void:
	if not batches.has(finish):
		batches[finish] = []
	batches[finish].append(Transform3D(Basis(Vector3.UP, yaw) * Basis.from_scale(size), p))

func build(root: Node3D, bounds: Rect2, battle: bool) -> void:
	var style: Dictionary = preload("res://Screens/world/art/juice_config.gd").config().table
	var center := bounds.get_center()
	var half := bounds.size * 0.5 + Vector2(style.margin_x, style.margin_z)
	if battle:
		half = Vector2(half.x, style.lane_edge)
	var origin := Vector3(center.x, 0, center.y)
	for axis in 2:
		var along := Vector3.RIGHT if axis == 0 else Vector3.BACK
		var across := Vector3.BACK if axis == 0 else Vector3.RIGHT
		var length := half[axis]
		for side in [-1, 1]:
			var p := origin + across * half[1-axis] * float(side)
			bar(p, along*length*2 + across*0.92 + Vector3.UP*0.38, "walnut")
			for offset in [-0.38, 0.38]:
				bar(p+across*float(offset)+Vector3.UP*0.2, along*length*2 + across*0.064 + Vector3.UP*0.08,"brass")
			var count := ceili(length/1.8)
			for i in range(-count, count+1):
				var q := p + along*length*i/count
				bar(q+Vector3.UP*0.23, across*0.88 + along*0.34 + Vector3.UP*0.1,"iron")
				bar(q+Vector3.UP*0.30, Vector3(0.16,0.1,0.16),"brass",PI/4)
				if abs(i)==count:
					bar(q+Vector3.UP*0.14,Vector3(1.16,0.48,1.16),"iron")
					bar(q+Vector3.UP*0.42,Vector3(0.74,0.12,0.74),"brass",PI/4)
	for finish in batches:
		var material := StandardMaterial3D.new()
		material.albedo_color = Color(style[finish])
		material.metallic = 0.0 if finish == "walnut" else 0.58
		material.roughness = 0.84 if finish == "walnut" else 0.39
		var box := BoxMesh.new()
		box.material = material
		var batch := MultiMesh.new()
		batch.transform_format = MultiMesh.TRANSFORM_3D
		batch.mesh = box
		batch.instance_count = batches[finish].size()
		for i in batch.instance_count:
			batch.set_instance_transform(i,batches[finish][i])
		var node := MultiMeshInstance3D.new()
		node.multimesh = batch
		root.add_child(node)
