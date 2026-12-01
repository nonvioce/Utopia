extends "res://src/Game/main/MainSetup.gd"
## 拆分自 src/Game/Main.gd(层 2);这里只放底层可复用的函数。
func _wait(seconds: float) -> void:
	await get_tree().create_timer(seconds).timeout


func _count_item(item: int) -> int:
	var parsed = JSON.parse_string(bridge.get_inventory_json(bridge.get_player_id()))
	if not (parsed is Array):
		return 0
	var total := 0
	for s in parsed:
		if int(s["item"]) == item:
			total += int(s["count"])
	return total


func _find_gatherable(around: Vector2i, radius: int) -> Vector2i:
	var best := Vector2i(2147483647, 2147483647)
	var best_dist := 1 << 30
	for dx in range(-radius, radius + 1):
		for dy in range(-radius, radius + 1):
			var c := Vector2i(around.x + dx, around.y + dy)
			if not bridge.is_gatherable_block(bridge.get_block(c.x, c.y)):
				continue
			var d := dx * dx + dy * dy
			if d < best_dist:
				best_dist = d
				best = c
	return best


func _find_flat_3x3() -> Vector2i:
	var p: Vector2i = bridge.get_player_cell()
	for r in range(0, 8):
		for dy in range(-r, r + 1):
			for dx in range(-r, r + 1):
				if maxi(absi(dx), absi(dy)) != r:
					continue
				var c := Vector2i(p.x + dx, p.y + dy)
				var ok := true
				for yy in range(-1, 2):
					for xx in range(-1, 2):
						var q := Vector2i(c.x + xx, c.y + yy)
						if not bridge.is_cell_loaded(q.x, q.y):
							ok = false
							break
						if bridge.get_block(q.x, q.y) != 1 or bridge.get_override_code(q.x, q.y) >= 0:
							ok = false
							break
					if not ok:
						break
				if ok:
					return c
	return Vector2i(p.x + 2, p.y)


func _find_campfire_cell(center: Vector2i) -> Vector2i:
	for offset in [Vector2i(2, 0), Vector2i(-2, 0), Vector2i(0, 2), Vector2i(0, -2),
			Vector2i(2, 2), Vector2i(-2, -2), Vector2i(2, -2), Vector2i(-2, 2)]:
		var c: Vector2i = center + offset
		if (bridge.is_cell_loaded(c.x, c.y) and bridge.get_block(c.x, c.y) == 1
				and bridge.get_override_code(c.x, c.y) < 0):
			return c
	return _find_placeable()


func _find_placeable() -> Vector2i:
	var p: Vector2i = bridge.get_player_cell()
	for r in range(1, 4):
		for dy in range(-r, r + 1):
			for dx in range(-r, r + 1):
				if maxi(absi(dx), absi(dy)) != r:
					continue
				var c := Vector2i(p.x + dx, p.y + dy)
				if not bridge.is_cell_loaded(c.x, c.y):
					continue
				if bridge.get_block(c.x, c.y) != 1:
					continue
				if bridge.get_override_code(c.x, c.y) >= 0:
					continue
				return c
	return Vector2i(p.x + 1, p.y)


func _move_within(goal: Vector2i, reach: int, timeout: float) -> void:
	var t := 0.0
	while t < timeout:
		var p: Vector2i = bridge.get_player_cell()
		var dist := maxi(absi(goal.x - p.x), absi(goal.y - p.y))
		if dist <= reach:
			return
		bridge.move_to(goal.x, goal.y)
		await _wait(0.35)
		t += 0.35
func _save_screenshot(path: String) -> int:
	if DisplayServer.get_name() == "headless":
		return ERR_UNAVAILABLE
	var texture := get_viewport().get_texture()
	if texture == null:
		return ERR_UNAVAILABLE
	var image := texture.get_image()
	if image == null:
		return ERR_UNAVAILABLE
	return image.save_png(path)


func _capture_screenshot() -> void:
	print("[Utopia] screenshot %s -> %s" % [_shot_path, _save_screenshot(_shot_path)])
	get_tree().quit()


## 截图前把演示时钟对回 `--tick` 指定的当日时刻(如 2250 = HUD 12:00)。
## 只在 **带 --shot 的调试路径 + 显式给了 --tick** 时生效:普通玩法、不带 --shot 的
## 演示、以及未传 --tick 的启动都完全不动时钟(玩法默认时刻不变)。
## 存在的理由:农场 demo 会自己快进 40000 tick,启动时对好的时刻会被冲掉,必须截图前重对。
func _align_shot_tick() -> void:
	if _shot_path == "" or _debug_tick < 0:
		return
	RENDER_BOOTSTRAP.advance_to_debug_tick(self)


# ==================== 小工具 ====================

func _machine_place(cell: Vector2i, id: String) -> int:
	var ref: int = bridge.machine_id(id)
	bridge.machine_place(cell.x, cell.y, ref)
	await _wait(0.15)
	return bridge.machine_at(cell.x, cell.y)


func _find_machine_cell_near(center: Vector2i) -> Vector2i:
	var p: Vector2i = center
	for r in range(1, 4):
		for dy in range(-r, r + 1):
			for dx in range(-r, r + 1):
				if maxi(absi(dx), absi(dy)) != r:
					continue
				var c := Vector2i(p.x + dx, p.y + dy)
				if not bridge.is_cell_loaded(c.x, c.y):
					continue
				if int(bridge.natural_base(c.x, c.y)) != 1 or int(bridge.get_block(c.x, c.y)) != 1:
					continue
				if bridge.machine_at(c.x, c.y) != 0:
					continue
				var plot = JSON.parse_string(bridge.get_plot_at_json(c.x, c.y))
				if not plot.is_empty():
					continue
				return c
	return _find_machine_cell()


func _find_machine_cell() -> Vector2i:
	var p: Vector2i = bridge.get_player_cell()
	for r in range(1, 5):
		for dy in range(-r, r + 1):
			for dx in range(-r, r + 1):
				if maxi(absi(dx), absi(dy)) != r:
					continue
				var c := Vector2i(p.x + dx, p.y + dy)
				if not bridge.is_cell_loaded(c.x, c.y):
					continue
				if int(bridge.natural_base(c.x, c.y)) != 1 or int(bridge.get_block(c.x, c.y)) != 1:
					continue
				if bridge.machine_at(c.x, c.y) != 0:
					continue
				var plot = JSON.parse_string(bridge.get_plot_at_json(c.x, c.y))
				if not plot.is_empty():
					continue
				return c
	return Vector2i(p.x + 1, p.y)


func _plot_mature(cell: Vector2i) -> bool:
	var plot = JSON.parse_string(bridge.get_plot_at_json(cell.x, cell.y))
	return not plot.is_empty() and bool(plot.get("mature", false))


func _npc_total_debug() -> int:
	var npc_count := 0
	var snap: Dictionary = bridge.get_snapshot()
	var ids: PackedInt32Array = snap.get("cur_ids", PackedInt32Array())
	for id in ids:
		if bridge.is_npc(id):
			npc_count += 1
	return npc_count


func _find_plant_cell() -> Vector2i:
	var p: Vector2i = bridge.get_player_cell()
	for r in range(1, 4):
		for dy in range(-r, r + 1):
			for dx in range(-r, r + 1):
				if maxi(absi(dx), absi(dy)) != r:
					continue
				var c := Vector2i(p.x + dx, p.y + dy)
				if not bridge.is_cell_loaded(c.x, c.y):
					continue
				if int(bridge.natural_base(c.x, c.y)) != 1:
					continue
				if int(bridge.get_block(c.x, c.y)) != 1:
					continue
				var plot = JSON.parse_string(bridge.get_plot_at_json(c.x, c.y))
				if not plot.is_empty():
					continue
				return c
	return Vector2i(p.x + 1, p.y)


