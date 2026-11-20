extends "res://src/Game/main/MainDemoHelpers.gd"
## 拆分自 src/Game/Main.gd(层 3);这里只放底层可复用的函数。
func _run_demo() -> void:
	await _wait(1.5)
	if not bridge.is_ready():
		push_error("[Demo] SimCore 未启动: " + bridge.get_fatal_error())
		get_tree().quit(1)
		return
	print("[Demo] 开始 玩家=%s 怪物=%d 金币=%d" % [bridge.get_player_cell(), bridge.get_monster_id(),
		_count_item(bridge.item_id("item:gold"))])

	var gather := _find_gatherable(bridge.get_player_cell(), 10)
	if gather != Vector2i(2147483647, 2147483647):
		await _move_within(gather, 2, 6.0)
		bridge.gather(gather.x, gather.y, bridge.best_tool(bridge.get_player_id()))
		await _wait(1.2)
		print("[Demo] 采集 cell=%s 浆果=%d 石头=%d" % [gather,
			_count_item(bridge.item_id("item:berry")), _count_item(bridge.item_id("item:stone_ore"))])
	else:
		print("[Demo] 附近无采集物")

	var target: int = bridge.find_nearest_attackable(bridge.get_player_cell().x, bridge.get_player_cell().y, 8)
	if target == 0:
		target = bridge.spawn_monster(bridge.get_player_cell().x + 4, bridge.get_player_cell().y)
		await _wait(0.3)
	print("[Demo] 目标=%d" % target)
	var i := 0
	while i < 24 and bridge.is_entity_alive(target):
		var tp: Vector2i = bridge.get_entity_cell(target)
		var pp: Vector2i = bridge.get_player_cell()
		var dist := maxi(absi(tp.x - pp.x), absi(tp.y - pp.y))
		if dist > 1:
			bridge.move_to(tp.x, tp.y)
		else:
			bridge.basic_attack(target)
			if i % 6 == 3:
				bridge.cast_skill(0, bridge.get_player_facing())
		i += 1
		await _wait(0.25)
	print("[Demo] 战斗结束 存活=%s 金币=%d" % [bridge.is_entity_alive(target),
		_count_item(bridge.item_id("item:gold"))])

	var build := _find_placeable()
	bridge.place_block(build.x, build.y, 5)
	await _wait(0.4)
	print("[Demo] 建造 cell=%s block=%d override=%d" % [build, bridge.get_block(build.x, build.y),
		bridge.get_override_code(build.x, build.y)])

	input_router.debug_key(KEY_F5)
	await _wait(0.3)
	input_router.debug_key(KEY_F9)
	await _wait(0.6)
	print("[Demo] 存读档完成 金币=%d tick=%d" % [_count_item(bridge.item_id("item:gold")),
		int(bridge.get_tick_count())])
	await _wait(0.8)
	print("[Demo] 截图 %s -> %s" % [_shot_path, _save_screenshot(_shot_path if _shot_path != "" else "Y:/Utopia/artifacts/gd_demo.png")])
	get_tree().quit()


func _run_input_demo() -> void:
	await _wait(1.5)
	if not bridge.is_ready():
		get_tree().quit(1)
		return
	var build := _find_placeable()
	input_router.debug_key(KEY_4)  # 快捷栏 4 = 木地板(槽位 0 是初始金币)
	await _wait(0.1)
	input_router.debug_click_at(build, true)
	await _wait(0.4)
	print("[InputDemo] 右键放置 点击=%s block=%d" % [build, bridge.get_block(build.x, build.y)])
	input_router.debug_key(KEY_2)  # 快捷栏 2 = 石镐
	input_router.debug_click_at(build, false)
	await _wait(1.0)
	input_router.debug_release_left()
	await _wait(0.4)
	print("[InputDemo] 左键挖掘 点击=%s override=%d" % [build, bridge.get_override_code(build.x, build.y)])

	var gather := _find_gatherable(bridge.get_player_cell(), 10)
	if gather != Vector2i(2147483647, 2147483647):
		await _move_within(gather, 2, 6.0)
		input_router.debug_click_at(gather, false)
		await _wait(1.5)
		input_router.debug_release_left()
		await _wait(0.3)
		print("[InputDemo] 左键采集 cell=%s" % gather)

	# 选中的种子 + 右键草地播种。
	var plant_cell := _find_plant_cell()
	input_router.debug_key(KEY_3)  # 快捷栏 3 = 小麦种子(槽位 0 金币)
	await _wait(0.1)
	input_router.debug_click_at(plant_cell, true)
	await _wait(0.4)
	var plot = JSON.parse_string(bridge.get_plot_at_json(plant_cell.x, plant_cell.y))
	print("[InputDemo] 右键播种 cell=%s plot=%s" % [plant_cell, plot.get("id", 0)])

	var target: int = bridge.find_nearest_attackable(bridge.get_player_cell().x, bridge.get_player_cell().y, 8)
	if target == 0:
		target = bridge.spawn_monster(bridge.get_player_cell().x + 4, bridge.get_player_cell().y)
	if target != 0:
		await _move_within(bridge.get_entity_cell(target), 1, 8.0)
		for i in range(20):
			if not bridge.is_entity_alive(target):
				break
			input_router.debug_click_at(bridge.get_entity_cell(target), false)
			await _wait(0.4)
		input_router.debug_release_left()
		print("[InputDemo] 左键攻击 目标=%d 存活=%s" % [target, bridge.is_entity_alive(target)])
	await _wait(0.5)
	print("[InputDemo] 截图 %s -> %s" % [_shot_path, _save_screenshot(_shot_path if _shot_path != "" else "Y:/Utopia/artifacts/gd_input.png")])
	get_tree().quit()


func _run_death_demo() -> void:
	await _wait(1.2)
	bridge.debug_damage(bridge.get_player_id(), 9999)
	await _wait(0.5)
	print("[DeathDemo] 死亡后 alive=%s" % bridge.is_player_alive())
	input_router.debug_key(KEY_ENTER)
	await _wait(1.0)
	print("[DeathDemo] 重生后 alive=%s cell=%s tick=%d" % [bridge.is_player_alive(),
		bridge.get_player_cell(), int(bridge.get_tick_count())])
	await _wait(0.5)
	print("[DeathDemo] 截图 %s -> %s" % [_shot_path, _save_screenshot(_shot_path if _shot_path != "" else "Y:/Utopia/artifacts/gd_death.png")])
	get_tree().quit()


func _run_m1_demo() -> void:
	await _wait(1.2)
	if not bridge.is_ready():
		push_error("[M1Demo] SimCore 未启动")
		get_tree().quit(1)
		return
	var player: int = bridge.get_player_id()
	var book: int = bridge.item_id("item:book_smithing")
	var sword: int = bridge.item_id("item:iron_sword")
	bridge.grant_item(player, book, 1)
	bridge.grant_item(player, sword, 1)
	bridge.use_item(book)
	await _wait(0.3)
	var knows: bool = bridge.has_knowledge_id(bridge.knowledge_id("knowledge:smithing"))
	bridge.equip(sword)
	await _wait(0.3)
	print("[M1Demo] 知识=%s 武器=%d 攻击=%d" % [knows, bridge.get_equipped(1),
		bridge.get_player_stat_raw(9) / 65536])

	var wood: int = bridge.item_id("item:wood")
	var ore: int = bridge.item_id("item:stone_ore")
	var campfire: int = bridge.item_id("item:campfire")
	bridge.grant_item(player, wood, 6)
	bridge.grant_item(player, ore, 4)
	bridge.craft(bridge.recipe_id("recipe:campfire"), 1)
	await _wait(3.2)
	var campfires := _count_item(campfire)
	var fire_cell := _find_placeable()
	bridge.place_block(fire_cell.x, fire_cell.y, 6)
	await _wait(0.5)
	print("[M1Demo] 篝火合成=%d 放置格=%s 方块=%d 剩余=%d 体感=%.1f℃" % [campfires, fire_cell,
		bridge.get_block(fire_cell.x, fire_cell.y), _count_item(campfire), bridge.get_player_ambient_temp()])

	var floor_item: int = bridge.item_id("item:wood_floor")
	var before := _count_item(floor_item)
	var floor_cell := _find_placeable()
	bridge.place_block(floor_cell.x, floor_cell.y, 5)
	await _wait(0.4)
	print("[M1Demo] 建造 格=%s 方块=%d 地板 %d->%d" % [floor_cell,
		bridge.get_block(floor_cell.x, floor_cell.y), before, _count_item(floor_item)])
	bridge.remove_block(floor_cell.x, floor_cell.y, 0)
	await _wait(0.4)
	print("[M1Demo] 拆除 方块=%d 地板=%d" % [bridge.get_block(floor_cell.x, floor_cell.y),
		_count_item(floor_item)])

	var net: int = bridge.item_id("item:capture_net")
	bridge.grant_item(player, net, 10)
	var monster: int = bridge.get_monster_id()
	if monster != 0:
		bridge.debug_set_hp(monster, 65536)
		for i in range(10):
			if bridge.is_tamed(monster):
				break
			bridge.tame(monster, net)
			await _wait(0.15)
		print("[M1Demo] 抓捕 目标=%d 结果=%s" % [monster, bridge.is_tamed(monster)])

	var tick := int(bridge.get_tick_count())
	var cell: Vector2i = bridge.get_player_cell()
	input_router.debug_key(KEY_F5)
	await _wait(0.4)
	input_router.debug_key(KEY_F9)
	await _wait(0.8)
	print("[M1Demo] 存读档 tick %d->%d 位置 %s->%s 武器=%d 知识=%s" % [tick,
		int(bridge.get_tick_count()), cell, bridge.get_player_cell(), bridge.get_equipped(1),
		bridge.has_knowledge_id(bridge.knowledge_id("knowledge:smithing"))])
	await _wait(0.5)
	print("[M1Demo] 截图 %s -> %s" % [_shot_path, _save_screenshot(_shot_path if _shot_path != "" else "Y:/Utopia/artifacts/gd_m1.png")])
	get_tree().quit()


func _run_dialogue_demo() -> void:
	await _wait(1.0)
	if not bridge.is_ready():
		push_error("[DialogueDemo] SimCore 未启动")
		get_tree().quit(1)
		return
	var p: Vector2i = bridge.get_player_cell()
	var npc: int = bridge.find_nearest_npc(p.x, p.y, 40, 2)
	if npc == 0:
		npc = bridge.find_nearest_npc(p.x, p.y, 40, 0)
	if npc == 0:
		print("[DialogueDemo] 附近没有 NPC")
		get_tree().quit()
		return
	var dlg = JSON.parse_string(bridge.get_dialogue_json(npc))
	print("[DialogueDemo] npc=%d role=%d dialogue=%s" % [npc, bridge.get_npc_role(npc), dlg])
	if dlg is Dictionary and not dlg.is_empty():
		hud.open_dialogue(npc, dlg)
	await _wait(0.5)
	print("[DialogueDemo] 截图 %s -> %s" % [_shot_path, _save_screenshot(
		_shot_path if _shot_path != "" else "Y:/Utopia/artifacts/gd_dialogue.png")])
	get_tree().quit()


func _run_spawn_demo() -> void:
	await _wait(1.0)
	if not bridge.is_ready():
		push_error("[SpawnDemo] SimCore 未启动")
		get_tree().quit(1)
		return
	# 自然刷怪每 120 tick 尝试一次(约 4 秒),观察 8 秒。
	for i in range(8):
		await _wait(1.0)
		print("[SpawnDemo] t=%d 野生=%d 实体=%d" % [int(bridge.get_tick_count()),
			bridge.get_wild_monster_count(), int(bridge.get_snapshot_count())])
	print("[SpawnDemo] 截图 %s -> %s" % [_shot_path, _save_screenshot(
		_shot_path if _shot_path != "" else "Y:/Utopia/artifacts/gd_spawn.png")])
	get_tree().quit()


func _run_weapon_demo() -> void:
	await _wait(1.0)
	if not bridge.is_ready():
		push_error("[WeaponDemo] SimCore 未启动")
		get_tree().quit(1)
		return
	var player: int = bridge.get_player_id()
	var book: int = bridge.item_id("item:book_smithing")
	bridge.grant_item(player, book, 1)
	bridge.use_item(book)
	await _wait(0.3)
	var sword: int = bridge.item_id("item:iron_sword")
	bridge.grant_item(player, sword, 1)
	bridge.equip(sword)
	await _wait(0.5)
	var slots := []
	for i in range(bridge.get_player_skill_count()):
		slots.append(bridge.get_player_skill_ref(i))
	print("[WeaponDemo] 职业槽=%d 总槽=%d 技能=%s" % [
		bridge.get_player_class_skill_count(), bridge.get_player_skill_count(), slots])
	print("[WeaponDemo] 截图 %s -> %s" % [_shot_path, _save_screenshot(
		_shot_path if _shot_path != "" else "Y:/Utopia/artifacts/gd_weapon.png")])
	get_tree().quit()


func _run_drop_demo() -> void:
	await _wait(1.0)
	if not bridge.is_ready():
		push_error("[DropDemo] SimCore 未启动")
		get_tree().quit(1)
		return
	var gold: int = bridge.item_id("item:gold")
	var pc: Vector2i = bridge.get_player_cell()
	bridge.drop_item(gold, 3)
	await _wait(0.3)
	bridge.move_to(pc.x + 2, pc.y)
	await _wait(0.6)
	print("[DropDemo] 地面物品=%s" % bridge.get_ground_items_json())
	print("[DropDemo] 截图 %s -> %s" % [_shot_path, _save_screenshot(
		_shot_path if _shot_path != "" else "Y:/Utopia/artifacts/gd_drop.png")])
	bridge.move_to(pc.x, pc.y)
	await _wait(1.4)
	print("[DropDemo] 拾取后地面=%s 金币=%d" % [bridge.get_ground_items_json(),
		_count_item(gold)])
	get_tree().quit()


## B1 常加载区块 v0:放置标记 → 走远 → 区块仍被 tick → 存档恢复 → 拆除。
func _run_loadmark_demo() -> void:
	await _wait(1.2)
	if not bridge.is_ready():
		push_error("[LoadMarkDemo] SimCore 未启动")
		get_tree().quit(1)
		return
	var player: int = bridge.get_player_id()
	var item: int = bridge.item_id("item:loadmark")
	var block: int = bridge.block_id("block:loadmark")
	bridge.grant_item(player, item, 2)
	var cell: Vector2i = bridge.get_player_cell()
	bridge.place_block(cell.x, cell.y, block)
	await _wait(0.4)
	var before := int(bridge.get_pinned_chunk_tick(cell.x, cell.y))
	print("[LoadMarkDemo] 放置 cell=%s block=%d pinned=%d 区块常加载=%s tick=%d err=%s" % [
		cell, int(bridge.get_block(cell.x, cell.y)), bridge.get_pinned_chunk_count(),
		bridge.is_chunk_pinned(cell.x, cell.y), before, bridge.get_loadmark_error()])

	# 走远到加载半径之外(6 区块 = 192 格),常加载区块仍应继续 tick。
	var far := Vector2i(cell.x + 200, cell.y)
	bridge.debug_teleport(far.x, far.y)
	await _wait(1.0)
	var after := int(bridge.get_pinned_chunk_tick(cell.x, cell.y))
	print("[LoadMarkDemo] 走远 player=%s pinned=%d tick %d->%d 仍常加载=%s" % [
		bridge.get_player_cell(), bridge.get_pinned_chunk_count(), before, after,
		bridge.is_chunk_pinned(cell.x, cell.y)])

	input_router.debug_key(KEY_F5)
	await _wait(0.3)
	input_router.debug_key(KEY_F9)
	await _wait(0.8)
	print("[LoadMarkDemo] 存读档后 pinned=%d 常加载=%s json=%s" % [
		bridge.get_pinned_chunk_count(), bridge.is_chunk_pinned(cell.x, cell.y),
		bridge.get_pinned_chunks_json()])

	# 回到标记旁拆除,集合应清空。
	bridge.debug_teleport(cell.x, cell.y)
	await _wait(0.3)
	bridge.remove_block(cell.x, cell.y, 0)
	await _wait(0.4)
	print("[LoadMarkDemo] 拆除 block=%d pinned=%d err=%s" % [
		int(bridge.get_block(cell.x, cell.y)), bridge.get_pinned_chunk_count(),
		bridge.get_loadmark_error()])
	get_tree().quit()


## B2a 工作区 v0:放工作区 → 绑一个队友 → 打印区域内外目标数与实际接活数 → 拆卸解绑。
func _run_workarea_demo() -> void:
	await _wait(1.2)
	if not bridge.is_ready():
		push_error("[WorkAreaDemo] SimCore 未启动")
		get_tree().quit(1)
		return
	var player: int = bridge.get_player_id()
	var item: int = bridge.item_id("item:workarea")
	var block: int = bridge.block_id("block:workarea")
	var cell: Vector2i = bridge.get_player_cell()
	bridge.grant_item(player, item, 2)
	bridge.place_block(cell.x, cell.y, block)
	await _wait(0.4)
	print("[WorkAreaDemo] 放置 block=%d area=%d err=%s json=%s" % [
		int(bridge.get_block(cell.x, cell.y)), bridge.get_workarea_count(),
		bridge.get_workarea_error(), bridge.get_workareas_json()])

	# 生成一名农民队友(区域半径内),由玩家入口按锚点显式指派(不再路过即绑)。
	# 注意:单参 debug_bind_workarea 要求 NPC 站在锚点格上,这里 NPC 不在锚点格,
	# 必须用带锚点的重载,否则必定指派失败。
	var npc: int = bridge.debug_spawn_npc(cell.x + 2, cell.y, 1)
	await _wait(0.2)
	var bound: bool = bridge.bind_npc_to_workarea(npc, cell.x, cell.y)
	await _wait(2.0)
	print("[WorkAreaDemo] 队友=%d 指派=%s 已绑定=%s" % [
		npc, bound, bridge.has_workarea(npc)])
	print("[WorkAreaDemo] 区域内目标数/区域外目标数/接活数 -> %s" %
		bridge.debug_workarea_report(npc))
	print("[WorkAreaDemo] 区内格=%s 区外格=%s" % [
		bridge.is_cell_in_workarea(npc, cell.x, cell.y),
		bridge.is_cell_in_workarea(npc, cell.x + 40, cell.y)])

	# 拆卸标记:区域销毁,队友回到「无工作区」。
	bridge.remove_block(cell.x, cell.y, 0)
	await _wait(0.4)
	print("[WorkAreaDemo] 拆卸 area=%d 绑定=%s err=%s" % [
		bridge.get_workarea_count(), bridge.has_workarea(npc),
		bridge.get_workarea_error()])
	get_tree().quit()


