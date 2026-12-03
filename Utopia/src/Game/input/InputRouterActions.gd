extends "res://src/Game/input/InputActions.gd"
## 拆分自 src/Game/InputRouter.gd(层 2);这里只放底层可复用的函数。

const CONSUME_ACTION := preload("res://src/Game/shared/ConsumeAction.gd")

func _update_ring_from_stick() -> void:
	var rx := Input.get_joy_axis(0, JOY_AXIS_RIGHT_X)
	var ry := Input.get_joy_axis(0, JOY_AXIS_RIGHT_Y)
	if absf(rx) < 0.35 and absf(ry) < 0.35:
		return
	var count: int = bridge.get_player_skill_count()
	if count <= 0:
		return
	var angle := atan2(ry, rx) + PI * 0.5
	if angle < 0.0:
		angle += TAU
	_ring_index = int(round(angle / TAU * float(count))) % count
	hud.set_ring(true, _ring_index)


func _release_ring() -> void:
	if not _ring_held:
		return
	_ring_held = false
	hud.set_ring(false, 0)
	_cast_skill(_ring_index)


func _near_block(p: Vector2i, block_id: int, radius: int) -> bool:
	for dy in range(-radius, radius + 1):
		for dx in range(-radius, radius + 1):
			if int(bridge.get_block(p.x + dx, p.y + dy)) == block_id:
				return true
	return false


func _pad_interact() -> void:
	var own_plot = _nearest_plot(3, true)
	if own_plot != null:
		var cell := Vector2i(int(own_plot.get("x", 0)), int(own_plot.get("y", 0)))
		if bool(own_plot.get("mature", false)):
			bridge.harvest(cell.x, cell.y)
		else:
			_water_plot(cell)
		return
	var p: Vector2i = bridge.get_player_cell()
	if _near_block(p, 88, 2):
		hud.toggle_craft()
		return
	if _near_block(p, 89, 2):
		hud.toggle_quest()
		return
	var machines = JSON.parse_string(bridge.get_machines_near_json(p.x, p.y, 2))
	if machines is Array and not machines.is_empty():
		hud.toggle_machines()
		return
	var merchant: int = bridge.find_nearest_npc(p.x, p.y, 3, 2)
	if merchant != 0:
		call("_open_shop")
		return
	var gather := _find_gatherable(p, 2)
	if gather != Vector2i(2147483647, 2147483647):
		_try_gather(gather)
		return
	_pad_attack()


func _pad_attack() -> void:
	var p: Vector2i = bridge.get_player_cell()
	var target: int = bridge.find_nearest_attackable(p.x, p.y, 8)
	if target == 0:
		hud.toast("附近没有敌人")
		return
	var tp: Vector2i = bridge.get_entity_cell(target)
	var dist := maxi(absi(tp.x - p.x), absi(tp.y - p.y))
	if dist > 1:
		bridge.move_to(tp.x, tp.y)
	else:
		bridge.basic_attack(target)


func _pad_farm() -> void:
	var own_plot = _nearest_plot(3, true)
	if own_plot != null:
		var cell := Vector2i(int(own_plot.get("x", 0)), int(own_plot.get("y", 0)))
		if bool(own_plot.get("mature", false)):
			bridge.harvest(cell.x, cell.y)
		else:
			_water_plot(cell)
		return
	var seed := _selected_seed_item()
	if seed == 0:
		hud.toast("先在快捷栏选择种子")
		return
	var cell2 := _find_plant_cell_local()
	if cell2 == Vector2i(2147483647, 2147483647):
		hud.toast("附近没有可播种的草地")
		return
	_try_plant_at(cell2)


func _water_plot(cell: Vector2i) -> bool:
	if _selected_watering_can() == 0:
		hud.toast("先在快捷栏选择浇水壶")
		return false
	bridge.water(cell.x, cell.y)
	hud.toast("已补水" if int(bridge.get_block(cell.x, cell.y)) == 83 else "已浇水")
	return true


func _try_gather(cell: Vector2i) -> bool:
	var block: int = bridge.get_block(cell.x, cell.y)
	if not bridge.is_gatherable_block(block):
		return false
	var required := int(bridge.get_block_tool_tier(block))
	var required_type := int(bridge.get_block_tool_type(block))
	var tool := _selected_tool_item()
	var tier := _selected_tool_tier()
	if tier < required:
		hud.toast("工具等级不足(需要%s)" % GameText.tool_requirement_name(required_type, required))
		return true
	if required > 0 and required_type != 0 and _tool_type_of(tool) != required_type:
		hud.toast("工具类型不对(需要%s)" % GameText.tool_requirement_name(required_type, required))
		return true
	_begin_mine(cell, "gather", tool, _mine_ticks(block, tool), GameText.terrain_name(block))
	return true


func _try_plant_at(cell: Vector2i) -> bool:
	if not bridge.is_cell_loaded(cell.x, cell.y):
		return false
	if int(bridge.natural_base(cell.x, cell.y)) != 1 or int(bridge.get_block(cell.x, cell.y)) != 1:
		return false
	var plot = JSON.parse_string(bridge.get_plot_at_json(cell.x, cell.y))
	if not plot.is_empty():
		return false
	var seed := _selected_seed_item()
	if seed == 0:
		hud.toast("先在快捷栏选择种子")
		return true
	var p: Vector2i = bridge.get_player_cell()
	if maxi(absi(cell.x - p.x), absi(cell.y - p.y)) > 3:
		hud.toast("距离太远")
		return true
	bridge.plant(cell.x, cell.y, seed)
	return true


func _handle_left_click() -> void:
	var mouse := get_global_mouse_position()
	_handle_left_click_at(Vector2i(PresentationMath.pixel_to_cell(mouse.x), PresentationMath.pixel_to_cell(mouse.y)))


func _handle_left_click_at(cell: Vector2i) -> void:
	if not bridge.is_cell_loaded(cell.x, cell.y):
		return
	if hud != null and hud.decor_active():
		_place_decor_at(cell)
		return
	if mode == WorldMode.MACHINE:
		if _selected_machine_kit_item() == 0:
			hud.toast("先在快捷栏选择机器套件")
			return
		if _is_cell_valid(cell):
			var ref: int = bridge.machine_id(str(_machine_ids[_machine_index]))
			bridge.machine_place_rot(cell.x, cell.y, ref, _machine_rot)
			hud.toast("放置:%s" % GameText.machine_name(bridge, ref))
		else:
			hud.toast("此处不能放置机器(距离/阻挡/已有机器或作物)")
		return
	var plot = JSON.parse_string(bridge.get_plot_at_json(cell.x, cell.y))
	if not plot.is_empty():
		if bool(plot.get("mature", false)):
			bridge.harvest(cell.x, cell.y)
		else:
			hud.toast("作物未成熟(右键浇水/施肥)")
		return
	var entity: int = bridge.get_entity_at_cell(cell.x, cell.y)
	if entity != 0:
		if bridge.is_tamed(entity):
			hud.toast("这是你的伙伴")
			return
		var p: Vector2i = bridge.get_player_cell()
		var ep: Vector2i = bridge.get_entity_cell(entity)
		var reach := maxi(1, int(_item_info(_selected_item()).get("attack_range", 1)))
		if maxi(absi(ep.x - p.x), absi(ep.y - p.y)) > reach:
			hud.toast("距离太远")
			return
		bridge.basic_attack_now(entity)
		_attack_held = true
		_attack_release_at = Time.get_ticks_msec() + 250
		return
	# 左键拆除玩家放置的方块(空手也可,工具更快)。
	var block: int = bridge.get_block(cell.x, cell.y)
	var tool := _selected_tool_item()
	var override := int(bridge.get_override_code(cell.x, cell.y))
	if override >= 0 and override != 0:
		_begin_mine(cell, "block", tool, _mine_ticks(block, tool), GameText.terrain_name(block))
		return
	# 左键采集(工具等级不足时不开工)。
	if bridge.is_gatherable_block(block):
		var pp: Vector2i = bridge.get_player_cell()
		if maxi(absi(cell.x - pp.x), absi(cell.y - pp.y)) > 2:
			hud.toast("距离太远")
			return
		_try_gather(cell)
		return


func _handle_right_click() -> void:
	var mouse := get_global_mouse_position()
	_handle_right_click_at(Vector2i(PresentationMath.pixel_to_cell(mouse.x), PresentationMath.pixel_to_cell(mouse.y)))


func _handle_right_click_at(cell: Vector2i) -> void:
	if not bridge.is_cell_loaded(cell.x, cell.y):
		return
	if hud != null and hud.decor_active():
		_remove_decor_at(cell)
		return
	if mode != WorldMode.MACHINE:
		var block := int(bridge.get_block(cell.x, cell.y))
		if block == 88:
			hud.toggle_craft()
			return
		if block == 89:
			hud.toggle_quest()
			return
		if bridge.machine_at(cell.x, cell.y) != 0:
			hud.toggle_machines()
			return
	if _machine_right_click(cell):
		return
	var plot = JSON.parse_string(bridge.get_plot_at_json(cell.x, cell.y))
	if not plot.is_empty():
		if _selected_watering_can() != 0:
			_water_plot(cell)
		elif _selected_has_tag(TAG_FERTILIZER):
			bridge.fertilize(cell.x, cell.y)
			hud.toast("已施肥")
		elif _selected_has_tag(TAG_PESTICIDE):
			bridge.pesticide(cell.x, cell.y)
			hud.toast("已除虫")
		return
	if _try_refill_can(cell): return
	var entity: int = bridge.get_entity_at_cell(cell.x, cell.y)
	if entity != 0:
		if bridge.is_npc(entity):
			var dialogue = JSON.parse_string(bridge.get_dialogue_json(entity))
			if dialogue is Dictionary and not dialogue.is_empty():
				bridge.talk_to(entity)  # 模拟层 0x199 DialogueStarted
				hud.open_dialogue(entity, dialogue)
				return
			var role: int = bridge.get_npc_role(entity)
			if role == 2:
				call("_open_shop")
			else:
				hud.toast("%s:%s" % [GameText.npc_role_name(role),
					"欢迎来到城镇" if role == 1 else "注意安全"])
			return
		if bridge.is_tamed(entity):
			hud.toast("它已被驯服")
			return
		_try_tame(entity)
		return
	# 床:夜晚睡到天亮(放置后的地块交互,优先于持有物)。
	if int(bridge.get_block(cell.x, cell.y)) == BED_BLOCK:
		if int(bridge.get_phase()) >= 2:
			if bridge.sleep_until_dawn(cell.x, cell.y):
				hud.toast("你睡了一觉,天亮了(复活点已设为这张床)")
			else:
				hud.toast("此难度禁止睡眠跳夜")
		else:
			hud.toast("只能在夜晚睡觉")
		return
	# 选中的消耗品(食物/药/知识书):右键使用。
	var consumable := _selected_consumable()
	if consumable != 0:
		CONSUME_ACTION.use(bridge, self, consumable)
		return
	# 选中的种子:右键草地播种。
	if _selected_seed_item() != 0 and _try_plant_at(cell):
		return
	# 选中的可放置物品:右键放置。
	var place := _selected_placeable()
	if not place.is_empty():
		if _is_placeable_now(cell, int(place["block"])):
			bridge.place_block(cell.x, cell.y, int(place["block"]))
		else:
			hud.toast("此处不能放置(距离/阻挡/已占用)")
		return


## 机器模式右键:无套件时提示;格上有机器则拆除。返回本次右键是否已被消费。
func _machine_right_click(cell: Vector2i) -> bool:
	if mode != WorldMode.MACHINE:
		return false
	if _selected_machine_kit_item() == 0:
		hud.toast("先在快捷栏选择机器套件")
		return true
	if bridge.machine_at(cell.x, cell.y) != 0:
		bridge.machine_remove(cell.x, cell.y)
		hud.toast("已拆除机器")
	return true


func _try_tame(target: int) -> void:
	var net := _selected_capture_net()
	if net == 0:
		hud.toast("先在快捷栏选择捕兽网")
		return
	var tp: Vector2i = bridge.get_entity_cell(target)
	var pp: Vector2i = bridge.get_player_cell()
	if maxi(absi(tp.x - pp.x), absi(tp.y - pp.y)) > 3:
		hud.toast("距离太远,先靠近目标")
		return
	bridge.tame(target, net)




## 水格 + 选中水壶 = 补水(水壶耐久即水量)。
func _try_refill_can(cell: Vector2i) -> bool:
	if _selected_watering_can() == 0 or int(bridge.get_block(cell.x, cell.y)) != 83:
		return false
	_water_plot(cell)
	return true


## 装饰预览校验:建造距离 3 + 桥接 CanPlaceDecor(已加载/朝向/footprint 空)。
func _decor_placeable(cell: Vector2i, handle: int, rotation: int) -> bool:
	if handle <= 0 or not bridge.is_cell_loaded(cell.x, cell.y):
		return false
	var p: Vector2i = bridge.get_player_cell()
	if maxi(absi(cell.x - p.x), absi(cell.y - p.y)) > 3:
		return false
	return bridge.can_place_decor(cell.x, cell.y, handle, rotation)


func _place_decor_at(cell: Vector2i) -> void:
	var handle: int = hud.decor_handle()
	var rotation: int = hud.decor_rot()
	if not _decor_placeable(cell, handle, rotation):
		hud.toast("此处不能放置装饰(距离/未加载/已被装饰占用)")
		return
	bridge.decor_place(cell.x, cell.y, handle, rotation)
	if world != null:
		world.invalidate_decor()


func _remove_decor_at(cell: Vector2i) -> void:
	var info = JSON.parse_string(bridge.get_decor_at_json(cell.x, cell.y))
	if not (info is Dictionary) or info.is_empty():
		hud.toast("这里没有装饰")
		return
	bridge.decor_remove(cell.x, cell.y)
	if world != null:
		world.invalidate_decor()


## 每帧把当前选中项 + 鼠标格推给装饰层做半透明预览。
func _update_decor_preview(cell: Vector2i) -> void:
	if world == null:
		return
	if hud == null or not hud.decor_active() or hud.decor_id() == "":
		world.clear_decor_preview()
		return
	var handle: int = hud.decor_handle()
	var rotation: int = hud.decor_rot()
	world.set_decor_preview(hud.decor_id(), rotation, cell,
		_decor_placeable(cell, handle, rotation))
