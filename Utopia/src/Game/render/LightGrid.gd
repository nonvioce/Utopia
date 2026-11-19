extends RefCounted
## 可见格收集(技术设计 12 §6.1)。
## 以玩家格为中心取 light_w×light_h 的矩形,从**已加载区块**整块拷贝 blocks。
## 未加载格留 0(空气):宁可不照亮,也不要用未加载的世界去点亮整屏。
## 光图原点必须是整数格坐标——collect 只认整格。
## 相机中心相对**上次提交**光图中心的小数偏移由 `RcLighting` 传给合成着色器
## (origin_cell);只按整格对齐、不补小数偏移,整片光会在格与格之间跳。

## 返回 {"blocks": PackedInt32Array(light_w*light_h, 行优先), "origin": Vector2i}。
static func gather(world, center: Vector2i, light_w: int, light_h: int,
		chunk_cells: int) -> Dictionary:
	var blocks := PackedInt32Array()
	blocks.resize(maxi(light_w, 0) * maxi(light_h, 0))
	var origin := center - Vector2i(light_w / 2, light_h / 2)

	if world == null or light_w <= 0 or light_h <= 0 or chunk_cells <= 0:
		return {"blocks": blocks, "origin": origin}

	var chunks: Dictionary = world._chunks
	for cp in chunks.keys():
		var view: Dictionary = chunks[cp]
		var cell0: Vector2i = cp * chunk_cells

		var x0: int = maxi(cell0.x, origin.x)
		var y0: int = maxi(cell0.y, origin.y)
		var x1: int = mini(cell0.x + chunk_cells, origin.x + light_w)
		var y1: int = mini(cell0.y + chunk_cells, origin.y + light_h)
		if x1 <= x0 or y1 <= y0:
			continue

		var src: PackedInt32Array = view.get("blocks", PackedInt32Array())
		if src.size() != chunk_cells * chunk_cells:
			continue

		var width: int = x1 - x0
		for y in range(y0, y1):
			var src_row: int = (y - cell0.y) * chunk_cells + (x0 - cell0.x)
			var dst_row: int = (y - origin.y) * light_w + (x0 - origin.x)
			for i in range(width):
				blocks[dst_row + i] = src[src_row + i]

	return {"blocks": blocks, "origin": origin}
