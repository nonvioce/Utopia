extends "res://src/Game/main/MainDemos2.gd"
## 拆分自 src/Game/Main.gd(叶子层);高层逻辑(调用下面各层的函数)。
func _ready() -> void:
	DisplayServer.window_set_title("Utopia · M2 中期种田(GDScript 表现层)")
	_parse_args()
	if _asset_selftest:
		get_tree().quit(AssetSelfTest.run())
		return
	_create_bridge()
	if bridge == null:
		return
	_create_views()
	# 法线派生自检:只验桥接与耗时,不创建世界。
	if _normal_demo:
		_run_normal_demo()
		return

	# 难度自检:只开新游戏界面检查难度表与噩梦出身过滤,不创建世界。
	if _difficulty_demo:
		_run_difficulty_demo()
		return

	# 自检/演示直接进游戏(默认种族/职业);普通启动停在主菜单,
	# 世界在“开始冒险”时才创建(避免开场生成区块造成卡顿)。
	var demo := _any_demo()
	if demo:
		if not bridge.start_new_game():
			push_error("SimCore 开档失败: " + bridge.get_fatal_error())
			return
		world.prime_visible_chunks()
		_session_started = true
		if _debug_tick >= 0:
			RENDER_BOOTSTRAP.advance_to_debug_tick(self)
		_apply_world_change(true)
		_close_menu()
	_world_version = bridge.get_world_version()
	_dispatch_demo()


## 演示/自检分派(从 _ready 拆出,控制单函数行数)。
func _dispatch_demo() -> void:
	if _rc_soak > 0:
		_run_rc_soak(_rc_soak)
	elif _rc_demo:
		_run_rc_demo()
	elif _village_demo:
		_run_village_demo()
	elif _water_demo:
		_run_water_demo()
	elif _load_demo:
		_run_load_demo()
	elif _drop_demo:
		_run_drop_demo()
	elif _weapon_demo:
		_run_weapon_demo()
	elif _spawn_demo:
		_run_spawn_demo()
	elif _dialogue_demo:
		_run_dialogue_demo()
	elif _m2_demo:
		_run_m2_demo()
	elif _m3_demo:
		_run_m3_demo()
	elif _light_demo:
		_run_light_demo()
	elif _pad_demo:
		_run_pad_demo()
	elif _settings_demo:
		_run_settings_demo()
	elif _ui_demo:
		_run_ui_demo()
	elif _death_demo:
		_run_death_demo()
	elif _input_demo:
		_run_input_demo()
	elif _workarea_demo:
		_run_workarea_demo()
	elif _m1_demo or _loadmark_demo:
		if _m1_demo:
			_run_m1_demo()
		else:
			_run_loadmark_demo()
	elif _demo:
		_run_demo()
	elif _shot_path != "":
		var timer := Timer.new()
		timer.wait_time = 4.0
		timer.one_shot = true
		add_child(timer)
		timer.timeout.connect(_capture_screenshot)
		timer.start()


## 是否任一自检/演示模式(要直接开档进游戏)。
func _any_demo() -> bool:
	return _demo or _input_demo or _death_demo or _m1_demo or _m2_demo or _m3_demo \
		or _light_demo or _pad_demo or _load_demo or _ui_demo or _drop_demo or _weapon_demo \
		or _spawn_demo or _dialogue_demo or _water_demo or _village_demo or _rc_demo \
		or _settings_demo or _rc_soak > 0 or _loadmark_demo or _workarea_demo


func _run_ui_demo() -> void:
	await _wait(1.2)
	await _ui_demo_inventory()
	await _ui_demo_equip()
	await _ui_demo_hotbar()
	await _ui_demo_craft()
	await _ui_demo_saves()
	await _ui_demo_player_panel()
	await _ui_demo_newgame()
	get_tree().quit()


func _ui_demo_inventory() -> void:
	var inv_path := _shot_path if _shot_path != "" else "Y:/Utopia/artifacts/gd_ui_inventory.png"
	hud.toggle_inventory()
	await _wait(0.4)
	print("[UiDemo] inventory -> %s" % _save_screenshot(inv_path))

	# 背包拖拽:左键拿起浆果 → 放入空快捷栏格。
	var player: int = bridge.get_player_id()
	bridge.grant_item(player, bridge.item_id("item:berry"), 10)
	hud._reload_inventory()
	await _wait(0.1)
	var from_hit := {}
	var to_hit := {}
	for hit in hud._item_hits:
		if from_hit.is_empty() and int(hit.get("item", 0)) == bridge.item_id("item:berry"):
			from_hit = hit
		if to_hit.is_empty() and int(hit.get("slot", -1)) < 5:
			to_hit = hit
	if not from_hit.is_empty() and int(from_hit.get("slot", -1)) == int(to_hit.get("slot", -2)):
		for hit in hud._item_hits:
			if int(hit.get("slot", -1)) < 5 and int(hit.get("slot", -1)) != int(from_hit.get("slot", -1)):
				to_hit = hit
				break
	print("[UiDemo] drag from=%s to=%s" % [from_hit.get("slot", -1), to_hit.get("slot", -1)])
	if not from_hit.is_empty() and not to_hit.is_empty():
		var drag := InputEventMouseButton.new()
		drag.button_index = MOUSE_BUTTON_LEFT
		drag.pressed = true
		drag.position = (from_hit["rect"] as Rect2).get_center()
		hud._gui_input(drag)
		drag.position = (to_hit["rect"] as Rect2).get_center()
		hud._gui_input(drag)
		drag.pressed = false
		hud._gui_input(drag)
		await _wait(0.1)
		var slot := int(to_hit["slot"])
		var moved := 0
		for s in JSON.parse_string(bridge.get_inventory_json(player)):
			if int(s["slot"]) == slot and int(s["item"]) == bridge.item_id("item:berry"):
				moved = int(s["count"])
		print("[UiDemo] 拖拽浆果 → 快捷栏%d: %d" % [slot + 1, moved])
	else:
		print("[UiDemo] 拖拽测试跳过(无空快捷栏)")


func _ui_demo_equip() -> void:
	# 装备槽拖拽:皮甲 → 护甲槽 → 卸下回手中。
	var player: int = bridge.get_player_id()
	bridge.grant_item(player, bridge.item_id("item:leather_armor"), 1)
	hud._reload_inventory()
	await _wait(0.1)
	var armor_hit := {}
	var equip_hit := {}
	for hit in hud._item_hits:
		if int(hit.get("item", 0)) == bridge.item_id("item:leather_armor"):
			armor_hit = hit
	for hit in hud._equip_hits:
		if int(hit.get("slot", 0)) == 2:
			equip_hit = hit
	if not armor_hit.is_empty() and not equip_hit.is_empty():
		var equip_click := InputEventMouseButton.new()
		equip_click.button_index = MOUSE_BUTTON_LEFT
		equip_click.pressed = true
		equip_click.position = (armor_hit["rect"] as Rect2).get_center()
		hud._gui_input(equip_click)
		equip_click.position = (equip_hit["rect"] as Rect2).get_center()
		hud._gui_input(equip_click)
		await _wait(0.15)
		print("[UiDemo] 装备槽 皮甲=%d" % bridge.get_equipped(2))
		equip_click.pressed = true
		hud._gui_input(equip_click)
		await _wait(0.15)
		print("[UiDemo] 卸下 皮甲=%d 手中=%s" % [bridge.get_equipped(2),
			JSON.stringify(hud._cursor)])
		equip_click.pressed = false
		hud._gui_input(equip_click)
	else:
		print("[UiDemo] 装备槽拖拽跳过")


func _ui_demo_hotbar() -> void:
	# 滚轮切换快捷栏(面板关闭时)。
	hud.close_panels()
	await _wait(0.1)
	var wheel := InputEventMouseButton.new()
	wheel.button_index = MOUSE_BUTTON_WHEEL_DOWN
	wheel.pressed = true
	var before: int = input_router._hotbar_selected
	input_router._unhandled_input(wheel)
	print("[UiDemo] 滚轮 %d -> %d" % [before + 1, int(input_router._hotbar_selected) + 1])


func _ui_demo_craft() -> void:
	var craft_path := (_shot_path.get_basename() + "_craft.png") if _shot_path != "" \
		else "Y:/Utopia/artifacts/gd_ui_craft.png"
	var player: int = bridge.get_player_id()
	hud.toggle_craft()
	await _wait(0.4)
	print("[UiDemo] craft -> %s" % _save_screenshot(craft_path))

	# 面板点击路径:合成篝火(第二行)
	bridge.grant_item(player, bridge.item_id("item:wood"), 3)
	bridge.grant_item(player, bridge.item_id("item:stone_ore"), 2)
	var click := InputEventMouseButton.new()
	click.button_index = MOUSE_BUTTON_LEFT
	click.pressed = true
	var target_rect := Rect2(400, 220, 1, 1)
	for hit in hud._focus_hits:
		if str(hit.get("kind", "")) == "recipe" and int(hit.get("recipe", 0)) == bridge.recipe_id("recipe:campfire"):
			target_rect = hit["rect"]
			break
	click.position = target_rect.position + target_rect.size * 0.5
	print("[UiDemo] wood=%d ore=%d recipes=%d click=%s" % [
		_count_item(bridge.item_id("item:wood")), _count_item(bridge.item_id("item:stone_ore")),
		JSON.parse_string(bridge.get_recipes_json()).size(), click.position])
	hud._gui_input(click)
	await _wait(2.5)
	print("[UiDemo] 点击合成 篝火=%d" % _count_item(bridge.item_id("item:campfire")))


func _ui_demo_saves() -> void:
	hud.close_panels()
	await _wait(0.3)
	var pause_path := (_shot_path.get_basename() + "_pause.png") if _shot_path != "" \
		else "Y:/Utopia/artifacts/gd_ui_pause.png"
	_open_menu("pause")
	await _wait(0.5)
	print("[UiDemo] pause -> %s" % _save_screenshot(pause_path))

	# 存档槽界面:写一个临时槽 5 → 列表截图 → 删除。
	bridge.save_slot(5)
	menu.open_slots("load")
	await _wait(0.4)
	var slots_path := (_shot_path.get_basename() + "_slots.png") if _shot_path != "" \
		else "Y:/Utopia/artifacts/gd_ui_slots.png"
	print("[UiDemo] slots -> %s" % _save_screenshot(slots_path))

	# 走一遍界面读档链路:槽 5 → 读档 → 校验 tick 恢复 → 删除临时槽。
	menu.load_slot_requested.emit(5)
	var waited := 0.0
	while _loading and waited < 4.0:
		await _wait(0.1)
		waited += 0.1
	await _wait(0.2)
	print("[UiDemo] 读档槽 5 tick=%d 菜单=%s 加载=%.1fs" % [
		int(bridge.get_tick_count()), menu.is_open, waited])
	print("[UiDemo] 删除临时槽 5 -> %s" % bridge.delete_slot(5))


func _ui_demo_player_panel() -> void:
	# 玩家面板(P):种族/职业/等级/属性/被动/技能
	_close_menu()
	await _wait(0.2)
	hud.toggle_player()
	await _wait(0.4)
	var sheet = JSON.parse_string(bridge.get_player_sheet_json())
	var sheet_path := (_shot_path.get_basename() + "_player.png") if _shot_path != "" \
		else "Y:/Utopia/artifacts/gd_ui_player.png"
	print("[UiDemo] sheet race=%s class=%s level=%d passives=%d skills=%d" % [
		str(sheet.get("race_id", "")), str(sheet.get("class_id", "")),
		int(sheet.get("level", 0)), (sheet.get("passives", []) as Array).size(),
		(sheet.get("skills", []) as Array).size()])
	print("[UiDemo] player panel -> %s" % _save_screenshot(sheet_path))
	hud.close_panels()


func _find_button_by_text(node: Node, text: String) -> Button:
	if node is Button and (node as Button).text == text:
		return node as Button
	for child in node.get_children():
		var found := _find_button_by_text(child, text)
		if found != null:
			return found
	return null


func _ui_demo_newgame() -> void:
	# 开档三步:难度+出身同屏 → 确认 → 开始(额外天赋由升级三选一提供)。
	menu.open_newgame()
	await _wait(0.3)
	await get_tree().process_frame
	await get_tree().process_frame
	assert(menu._scroll != null)
	assert(menu._actions.get_global_rect().end.y <= menu._panel.get_global_rect().end.y + 0.5)
	assert(menu._content.get_combined_minimum_size().y > menu._scroll.size.y)
	var origin_path := (_shot_path.get_basename() + "_origin.png") if _shot_path != "" 		else "Y:/Utopia/artifacts/gd_ui_origin.png"
	print("[UiDemo] origin scroll=%.0f content=%.0f actions.y=%.0f panel.end.y=%.0f -> %s" % [
		menu._scroll.size.y, menu._content.get_combined_minimum_size().y,
		menu._actions.get_global_rect().end.y, menu._panel.get_global_rect().end.y,
		_save_screenshot(origin_path)])
	# 回归:面板内滚轮滚动内容,但绝不缩放世界。
	var zoom_before: Vector2 = camera.zoom
	var scroll_before: int = menu._scroll.scroll_vertical
	var wheel := InputEventMouseButton.new()
	wheel.button_index = MOUSE_BUTTON_WHEEL_DOWN
	wheel.pressed = true
	wheel.position = menu._panel.get_global_rect().get_center()
	get_viewport().push_input(wheel)
	await get_tree().process_frame
	await get_tree().process_frame
	assert(menu._scroll.scroll_vertical > scroll_before)
	assert(camera.zoom == zoom_before)
	# 回归:右键选项 = 查看详情(选中并刷新摘要),不是返回。
	menu._scroll.scroll_vertical = 0
	await get_tree().process_frame
	var target_race: int = bridge.race_id("race:dwarf")
	if target_race == menu._new_race:
		target_race = bridge.race_id("race:elf")
	var race_label := GameText.race_name(bridge, target_race)
	var race_btn := _find_button_by_text(menu._content, race_label)
	print("[UiDemo] rc label=%s btn=%s before=%d target=%d" % [race_label, str(race_btn), menu._new_race, target_race])
	assert(race_btn != null)
	var rc := InputEventMouseButton.new()
	rc.button_index = MOUSE_BUTTON_RIGHT
	rc.pressed = true
	rc.position = race_btn.get_global_rect().get_center()
	get_viewport().push_input(rc)
	await get_tree().process_frame
	await get_tree().process_frame
	print("[UiDemo] rc after mode=%s race=%d" % [menu._mode, menu._new_race])
	assert(menu._mode == "newgame")
	assert(menu._new_race == target_race)
	assert(menu._detail_popup.visible)
	assert(not menu._detail_popup_label.text.is_empty())
	var detail_path := (_shot_path.get_basename() + "_detail.png") if _shot_path != "" 		else "Y:/Utopia/artifacts/gd_ui_detail.png"
	print("[UiDemo] 右键详情/滚轮隔离 OK -> %s" % _save_screenshot(detail_path))
	menu._go_step(1)
	await _wait(0.3)
	var confirm_path := (_shot_path.get_basename() + "_confirm.png") if _shot_path != "" 		else "Y:/Utopia/artifacts/gd_ui_confirm.png"
	print("[UiDemo] confirm -> %s" % _save_screenshot(confirm_path))
	bridge.start_new_game_with(menu._new_race, menu._new_class, menu._new_look, 0, 0,
		menu._new_difficulty)
	await _wait(0.3)
	print("[UiDemo] 开档 种族=%d 职业=%d 难度=%d" % [
		menu._new_race, menu._new_class, menu._new_difficulty])
	menu.close()
