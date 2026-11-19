extends RefCounted
## 区块遮挡体(技术设计 12 §5.1)。
##
## LightOccluder2D 只能挂**一个** OccluderPolygon2D,所以计划里的
## "每区块 1 个遮挡体"落地为"每区块最多 MAX_RECTS 个矩形遮挡体":
## 先用 OccluderMap 把方块合并成矩形,再每个矩形建一个节点。
## 节点挂在世界根上(不在区块 Sprite 下),因为 Sprite 带 512 倍缩放。

const MAX_RECTS := 8
const CELL_PX := 16.0


## 重建一个区块的遮挡体:先释放 previous,再按新方块生成。
## 返回新的节点数组,调用方存回 view["occluders"]。
static func rebuild(world: Node2D, origin_px: Vector2, previous: Array,
		bridge, blocks: PackedInt32Array, heights: PackedInt32Array, size: int) -> Array:
	for old in previous:
		if is_instance_valid(old):
			old.queue_free()

	if bridge == null or heights.is_empty() or blocks.size() != size * size:
		return []

	var rects: PackedInt32Array = bridge.build_occluder_rects(blocks, size, heights, MAX_RECTS)
	var nodes := []
	for i in range(rects.size() / 4):
		var x := float(rects[i * 4])
		var y := float(rects[i * 4 + 1])
		var w := float(rects[i * 4 + 2])
		var h := float(rects[i * 4 + 3])

		var shape := OccluderPolygon2D.new()
		shape.polygon = PackedVector2Array([
			origin_px + Vector2(x, y) * CELL_PX,
			origin_px + Vector2(x + w, y) * CELL_PX,
			origin_px + Vector2(x + w, y + h) * CELL_PX,
			origin_px + Vector2(x, y + h) * CELL_PX,
		])

		var node := LightOccluder2D.new()
		node.name = "Occluder_%d_%d_%d" % [int(origin_px.x), int(origin_px.y), i]
		node.occluder = shape
		node.add_to_group("light_occluders")
		world.add_child(node)
		nodes.append(node)
	return nodes
