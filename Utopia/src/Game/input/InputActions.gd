extends "res://src/Game/input/InputRouterBase.gd"
## 输入动作（挖掘/施法/机器/存档快捷键/调试，从 InputRouterBase 拆出）。

const APPEARANCE_TINT := preload("res://src/Game/shared/AppearanceTint.gd")


## B6-a:轮换外观预设并提示古风名;乘色由 EntitiesView 轮询预设编号后应用。
func _cycle_appearance() -> void:
	var preset: int = bridge.cycle_player_appearance()
	hud.toast("外观:%s" % APPEARANCE_TINT.preset_name(preset))

func _cast_skill(slot: int) -> void:
	if slot >= bridge.get_player_skill_count():
		return
	var dir: int = bridge.get_player_facing()
	if _using_gamepad:
		var p: Vector2i = bridge.get_player_cell()
		var target: int = bridge.find_nearest_attackable(p.x, p.y, 8)
		if target != 0:
			var tp: Vector2i = bridge.get_entity_cell(target)
			dir = PresentationMath.dir8_from_vector(tp.x - p.x, tp.y - p.y)
	bridge.cast_skill(slot, dir)

func _selected_tool_tier() -> int:
	var tool := _selected_tool_item()
	if tool == 0:
		return 0
	return int(_item_info(tool).get("tool_tier", 0))

func _tool_type_of(tool: int) -> int:
	if tool == 0:
		return 0
	return int(_item_info(tool).get("tool_type", 0))

func _mine_ticks(block: int, tool: int) -> int:
	var hardness := maxi(1, int(bridge.get_block_hardness(block)))
	if tool == 0:
		return maxi(3, hardness)
	var required_type := int(bridge.get_block_tool_type(block))
	var tier := int(_item_info(tool).get("tool_tier", 0))
	var speed := 1.0 + 0.15 * float(tier)
	if required_type == 0 or _tool_type_of(tool) == required_type:
		speed = 2.0 + 0.5 * float(tier)
	var gather_bonus := maxf(0.0, float(int(bridge.get_player_stat_raw(30))) / 65536.0)
	return maxi(3, roundi(float(hardness) / (speed * (1.0 + gather_bonus))))

func _begin_mine(cell: Vector2i, kind: String, tool: int, ticks: int, label: String) -> void:
	if _mine_cell == cell and _mine_kind == kind and _mine_tool == tool:
		return
	_mine_cell = cell
	_mine_kind = kind
	_mine_tool = tool
	_mine_needed = maxi(1, ticks)
	_mine_elapsed = 0
	_mine_last_tick = int(bridge.get_tick_count())
	_mine_label = label
	if hud != null:
		hud.set_mine_progress(0.0, label)

func _advance_mine() -> void:
	if _mine_cell.x == -999999:
		return
	if _selected_tool_item() != _mine_tool:
		_end_mine()
		return
	var cell := _mine_cell
	if not _debug_hold_left:
		cell = _mouse_cell()
		if cell != _mine_cell:
			_end_mine()
			return
	var pp: Vector2i = bridge.get_player_cell()
	if maxi(absi(cell.x - pp.x), absi(cell.y - pp.y)) > 2:
		_end_mine()
		return
	var now := int(bridge.get_tick_count())
	_mine_elapsed += maxi(0, now - _mine_last_tick)
	_mine_last_tick = now
	var ratio := clampf(float(_mine_elapsed) / float(_mine_needed), 0.0, 1.0)
	hud.set_mine_progress(ratio, _mine_label)
	if _mine_elapsed < _mine_needed:
		return
	var kind := _mine_kind
	var tool := _mine_tool
	_end_mine()
	if kind == "gather":
		bridge.gather(cell.x, cell.y, tool)
	else:
		bridge.remove_block(cell.x, cell.y, tool)

func _end_mine() -> void:
	if _mine_cell.x == -999999:
		return
	_mine_cell = Vector2i(-999999, -999999)
	_mine_kind = ""
	_mine_needed = 0
	_mine_elapsed = 0
	_mine_tool = 0
	_mine_label = ""
	if hud != null:
		hud.set_mine_progress(-1.0, "")

func _end_left_action() -> void:
	if _attack_held:
		_attack_held = false
		_attack_release_at = 0
		if bridge != null and bridge.is_ready():
			bridge.stop_attack()
	_end_mine()

func _mouse_cell() -> Vector2i:
	var mouse := get_global_mouse_position()
	return Vector2i(PresentationMath.pixel_to_cell(mouse.x), PresentationMath.pixel_to_cell(mouse.y))

func _cycle_machine() -> void:
	_machine_index = (_machine_index + 1) % _machine_ids.size()
	var ref: int = bridge.machine_id(str(_machine_ids[_machine_index]))
	hud.toast("机器:%s" % GameText.machine_name(bridge, ref))

func _save_slot(slot: int) -> void:
	var ok: bool = bridge.save_slot(slot)
	hud.toast("已存档到槽位 %d" % slot if ok else "存档失败(槽位 %d,玩家死亡?)" % slot)

func _load_slot(slot: int) -> void:
	var ok: bool = bridge.load_slot(slot)
	if ok:
		hud.toast("已读取槽位 %d" % slot)
	else:
		hud.toast("读档失败(槽位 %d):%s" % [slot, bridge.get_last_load_error()])

func _restart() -> void:
	var main := get_tree().current_scene
	if main != null and main.has_method("restart_game"):
		main.restart_game()

func debug_click_at(cell: Vector2i, right_click: bool) -> void:
	if right_click:
		_debug_hold_left = false
		_end_left_action()
		call("_handle_right_click_at", cell)
	else:
		_debug_hold_left = true
		call("_handle_left_click_at", cell)

func debug_release_left() -> void:
	_debug_hold_left = false
	_end_left_action()

func debug_key(key: int) -> void:
	call("_handle_key", key)

func debug_pad(button: int) -> void:
	_using_gamepad = true
	hud.set_input_device(true)
	call("_handle_pad_button", button)

func debug_pad_release_ring() -> void:
	call("_release_ring")
