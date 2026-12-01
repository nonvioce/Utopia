extends "res://src/Game/main/MainRcDemo.gd"
## 拆分自 src/Game/Main.gd(层 4);这里只放底层可复用的函数。

const NORMAL_ATLAS := preload("res://src/Game/assets/NormalAtlas.gd")

## 村庄看景:传送到村南侧,等区块加载后截图并留在游戏里(可直接 WASD 逛)。
func _run_village_demo() -> void:
	await _wait(1.0)
	if not bridge.is_ready():
		push_error("[VillageDemo] SimCore 未启动")
		get_tree().quit(1)
		return
	bridge.debug_teleport(0, 46)
	await _wait(3.5)
	# 演示:在村屋内放一张工作台,方便同时看到任务板与工作台瓦片。
	bridge.grant_item(bridge.get_player_id(), bridge.item_id("item:workbench"), 1)
	bridge.place_block(2, 44, 88)
	await _wait(0.5)
	var path := _shot_path if _shot_path != "" else "user://artifacts/village.png"
	var err := _save_screenshot(path)
	print("[VillageDemo] 玩家=%s 截图=%s(错误码 %d)" % [bridge.get_player_cell(), path, err])
	print("[VillageDemo] 村中心 (0,42):屋内木地板=%d 篝火=%d 北墙=%d" % [
		bridge.get_block(1, 42), bridge.get_block(0, 42), bridge.get_block(-6, 37)])
	print("[VillageDemo] 任务板=%d 工作台=%d" % [
		bridge.get_block(-4, 44), bridge.get_block(2, 44)])
	print("[VillageDemo] NPC总数=%d(商人在屋内,农民在农田边,守卫在门口)" % _npc_total_debug())
	print("[VillageDemo] 遮挡体=%d" % get_tree().get_nodes_in_group("light_occluders").size())
	var achs = JSON.parse_string(bridge.get_achievements_json())
	var unlocked := 0
	if achs is Array:
		for a in achs:
			if bool(a.get("unlocked", false)):
				unlocked += 1
	print("[VillageDemo] 成就 %d/%d(J 面板右栏)" % [unlocked, (achs as Array).size() if achs is Array else 0])
	var weapon := int(bridge.get_equipped(1))
	print("[VillageDemo] 装备武器=%s(句柄 %d)" % [
		GameText.item_name(bridge, weapon) if weapon != 0 else "空", weapon])
	print("[VillageDemo] 留在游戏里:WASD 移动,A 左键采集/攻击,靠近任务板/工作台右键交互,TAB 背包")

## 设置页演示:打开主菜单 → 设置,截图后退出(用于验收效果开关 UI)。
func _run_settings_demo() -> void:
	await _wait(0.5)
	_open_menu("main")
	menu._on_open_settings()
	await _wait(0.5)
	var path := _shot_path if _shot_path != "" else "user://artifacts/settings.png"
	var err := _save_screenshot(path)
	print("[SettingsDemo] 截图=%s(错误码 %d)" % [path, err])
	get_tree().quit(0)


func _run_water_demo() -> void:
	await _wait(1.0)
	if not bridge.is_ready():
		push_error("[WaterDemo] SimCore 未启动")
		get_tree().quit(1)
		return
	# 在世界中寻找一处水域,再找它旁边 3 格内的草地传送过去(干燥出生半径内没有水)。
	var water := Vector2i(999999, 999999)
	var land := Vector2i(999999, 999999)
	var found := false
	for r in range(1, 200):
		for dy in range(-r, r + 1):
			for dx in range(-r, r + 1):
				if maxi(absi(dx), absi(dy)) != r:
					continue
				var c := Vector2i(dx, dy)
				if bridge.natural_base(c.x, c.y) != 83:
					continue
				water = c
				found = true
				break
			if found: break
		if found: break
	if not found:
		push_error("[WaterDemo] 200 格内未找到水域")
		get_tree().quit(1)
		return
	for dy in range(-3, 4):
		for dx in range(-3, 4):
			var c := Vector2i(water.x + dx, water.y + dy)
			if bridge.natural_base(c.x, c.y) == 1 and c != water:
				land = c
				break
		if land.x != 999999: break
	if land.x == 999999:
		land = water
	bridge.debug_teleport(land.x, land.y)
	await _wait(1.2)
	print("[WaterDemo] 水域=(%d,%d) 传送=(%d,%d) 天气=%d" % [water.x, water.y, land.x, land.y,
		bridge.get_weather()])
	var around := ""
	for dy in range(-2, 3):
		for dx in range(-2, 3):
			around += "%d " % int(bridge.natural_base(water.x + dx, water.y + dy))
		around += "| "
	print("[WaterDemo] 邻域自然基底: " + around)
	print("[WaterDemo] 截图 %s -> %s" % [_shot_path, _save_screenshot(
		_shot_path if _shot_path != "" else "Y:/Utopia/artifacts/gd_water.png")])
	get_tree().quit()


func _run_light_demo() -> void:
	await _wait(1.2)
	if not bridge.is_ready():
		push_error("[LightDemo] SimCore 未启动")
		get_tree().quit(1)
		return
	var player: int = bridge.get_player_id()
	bridge.grant_item(player, bridge.item_id("item:campfire"), 1)
	bridge.grant_item(player, bridge.item_id("item:wood_floor"), 20)

	# 铺一块 3×3 木地板,验证图集内部块(9,7)平铺无黑边。
	var center := _find_flat_3x3()
	for dy in range(-1, 2):
		for dx in range(-1, 2):
			bridge.place_block(center.x + dx, center.y + dy, 5)
	await _wait(0.4)
	var floor_count := 0
	for dy in range(-1, 2):
		for dx in range(-1, 2):
			if bridge.get_block(center.x + dx, center.y + dy) == 5:
				floor_count += 1

	var fire_cell := _find_campfire_cell(center)
	bridge.place_block(fire_cell.x, fire_cell.y, 6)
	await _wait(0.4)
	bridge.debug_set_hp(player, bridge.get_entity_max_hp_raw(player))

	# 快进到深夜(游戏日 9000 tick;7500 tick 在 HUD 上显示为 02:00)。
	var tod := int(bridge.get_tick_count()) % 9000
	var delta := (7500 - tod + 9000) % 9000
	if delta > 0:
		bridge.debug_farm_advance(delta)
	await _wait(0.8)
	print("[LightDemo] 木地板=%d/9 中心=%s 篝火=%s tick=%d 阶段=%s HP=%d/%d" % [
		floor_count, center, fire_cell, int(bridge.get_tick_count()),
		GameText.phase_name(bridge.get_phase()),
		int(bridge.get_entity_hp_pct_raw(player)) * 120 / 65536,
		bridge.get_entity_max_hp_raw(player) / 65536])
	print("[LightDemo] 截图 %s -> %s" % [_shot_path, _save_screenshot(
		_shot_path if _shot_path != "" else "artifacts/gd_light.png")])
	get_tree().quit()


func _run_m2_demo() -> void:
	await _wait(1.2)
	if not bridge.is_ready():
		push_error("[M2Demo] SimCore 未启动")
		get_tree().quit(1)
		return
	var player: int = bridge.get_player_id()
	var wheat_seed: int = bridge.item_id("item:wheat_seed")
	var wheat_item: int = bridge.item_id("item:wheat")
	bridge.grant_item(player, wheat_seed, 12)

	# 1. 先铺耕地再播种:只有耕地在 shader 里是专门的“耕地”瓦片,
	#    草地上的作物不能当种田画面证据(N-015a-2)。
	var cells: Array = await _m2_till_cells(5)
	if cells.size() < 2:
		push_error("[M2Demo] 附近可铺耕地不足 2 块")
		get_tree().quit(1)
		return
	var cell: Vector2i = cells[0]
	var cell_b: Vector2i = cells[1]
	for c in cells:
		bridge.plant(c.x, c.y, wheat_seed)
		await _wait(0.2)
	var plot = JSON.parse_string(bridge.get_plot_at_json(cell.x, cell.y))
	print("[M2Demo] 播种 cell=%s plot=%s / second=%s / tilled=%d" % [
		cell, plot.get("id", 0), cell_b, cells.size()])
	for c in cells:
		bridge.water(c.x, c.y)
	await _wait(0.2)
	bridge.debug_farm_advance(40000)
	await _wait(0.4)
	plot = JSON.parse_string(bridge.get_plot_at_json(cell.x, cell.y))
	var plot_b = JSON.parse_string(bridge.get_plot_at_json(cell_b.x, cell_b.y))
	var mature := bool(plot.get("mature", false))
	print("[M2Demo] 生长 mature=%s stage=%s/%s moisture=%d pest=%d" % [
		mature, int(plot.get("stage", 0)), int(plot.get("stages", 0)),
		int(plot.get("moisture", 0)), int(plot.get("pest", 0))])
	# 2. 两块成熟地块杂交 → 品种性状
	if not plot.is_empty() and not plot_b.is_empty():
		bridge.cross_plots(int(plot["id"]), int(plot_b["id"]))
		await _wait(0.4)
		print("[M2Demo] 杂交品种 %s" % bridge.get_cultivar_json(int(plot["crop"])))
	else:
		print("[M2Demo] 可杂交地块不足")

	var before := _count_item(wheat_item)
	bridge.harvest(cell.x, cell.y)
	await _wait(0.4)
	print("[M2Demo] 收获 小麦 %d->%d 种子=%d" % [before, _count_item(wheat_item),
		_count_item(wheat_seed)])

	# 3. 交易(买种子 / 卖小麦)
	var gold_before := _count_item(bridge.item_id("item:gold"))
	bridge.trade_buy(wheat_seed, 2)
	await _wait(0.3)
	bridge.trade_sell(wheat_item, 2)
	await _wait(0.3)
	print("[M2Demo] 交易 金币 %d->%d 可交易=%s" % [gold_before,
		_count_item(bridge.item_id("item:gold")), bridge.can_trade()])

	# 4. 动态任务板
	var quests = JSON.parse_string(bridge.get_quests_json())
	var board: Array = quests.get("board", []) if quests is Dictionary else []
	if not board.is_empty():
		bridge.quest_accept_board(0)
		await _wait(0.3)
		print("[M2Demo] 接取委托 index=0 ref=%d" % int(board[0].get("ref", 0)))
	else:
		print("[M2Demo] 任务板为空")

	# 5. NPC / 蛋 / 道德快照
	print("[M2Demo] NPC=%d/%d 存活实体=%d 蛋=%d 道德=%s" % [bridge.get_npc_count(),
		_npc_total_debug(), int(bridge.get_snapshot_count()),
		JSON.parse_string(bridge.get_eggs_json()).size(), bridge.get_morality_json()])
	# 上面快进了 40000 tick(模 9000 = +4000),不重对会落到夜里;CI 用 --tick 指定正午截图。
	_align_shot_tick()
	await _wait(0.6)
	print("[M2Demo] 截图 %s -> %s" % [_shot_path, _save_screenshot(
		_shot_path if _shot_path != "" else "Y:/Utopia/artifacts/gd_m2.png")])
	get_tree().quit()


## 演示专用:在玩家周围用正常放置入口铺一块小耕地(消耗 item:farmland,
## 不改任何农田数据)。返回成功铺下的格子;调用方随后在这些格上播种。
func _m2_till_cells(count: int) -> Array:
	var cells: Array = []
	var player: int = bridge.get_player_id()
	var farmland: int = bridge.item_id("item:farmland")
	if farmland == 0:
		return cells
	bridge.grant_item(player, farmland, count)
	for _i in range(count):
		var c := _find_plant_cell()
		if int(bridge.get_block(c.x, c.y)) != 1:
			break
		bridge.place_block(c.x, c.y, 82)  # DomainWorld.BlockIds.Farmland
		# 等放置命令在 tick 开始被消费;否则下一次搜索还会选中同一格。
		await _wait(0.2)
		if int(bridge.get_block(c.x, c.y)) != 82:
			break
		cells.append(c)
	return cells


func _run_m3_demo() -> void:
	await _wait(1.2)
	if not bridge.is_ready():
		push_error("[M3Demo] SimCore 未启动")
		get_tree().quit(1)
		return
	var player: int = bridge.get_player_id()
	bridge.grant_item(player, bridge.item_id("item:machine_kit"), 12)
	bridge.grant_item(player, bridge.item_id("item:stone_ore"), 8)
	bridge.grant_item(player, bridge.item_id("item:wood"), 8)
	var gen: int = await _m3_machines()
	await _m3_logic()
	await _m3_irrigation(gen)
	await _m3_spawner(gen)
	await _m3_pet(player)

	hud.toggle_machines()
	await _wait(0.5)
	print("[M3Demo] 截图 %s -> %s" % [_shot_path, _save_screenshot(
		_shot_path if _shot_path != "" else "Y:/Utopia/artifacts/gd_m3.png")])
	get_tree().quit()


func _m3_machines() -> int:
	# 1. 放置 熔炉/管道/装配机 并连接(命令下一 tick 生效;能源已删除)
	var smelter: int = await _machine_place(_find_machine_cell(), "machine:smelter")
	var pipe: int = await _machine_place(_find_machine_cell(), "machine:pipe")
	var asm: int = await _machine_place(_find_machine_cell(), "machine:assembler")
	print("[M3Demo] 机器 smelter=%d pipe=%d asm=%d" % [smelter, pipe, asm])
	var ore: int = bridge.item_id("item:stone_ore")
	var wood: int = bridge.item_id("item:wood")
	bridge.machine_connect(smelter, pipe, 2)
	bridge.machine_connect(pipe, asm, 2)
	bridge.machine_insert(smelter, ore, 4)
	bridge.machine_insert(asm, wood, 4)
	await _wait(0.3)
	bridge.debug_farm_advance(400)
	await _wait(0.4)
	var line = JSON.parse_string(bridge.get_machine_json(asm))
	print("[M3Demo] 装配机 id=%d state=%s out=%s" % [asm,
		GameText.machine_state_name(int(line.get("state", 0))),
		str(line.get("outputs", []))])
	bridge.machine_extract(asm, bridge.item_id("item:iron_sword"), 1)
	await _wait(0.3)
	print("[M3Demo] 取货 铁剑=%d" % _count_item(bridge.item_id("item:iron_sword")))
	return smelter


func _m3_logic() -> void:
	# 2. 逻辑开关 + 灯
	var sw: int = await _machine_place(_find_machine_cell(), "machine:logic_switch")
	var lamp: int = await _machine_place(_find_machine_cell(), "machine:logic_lamp")
	bridge.machine_connect(sw, lamp, 3)
	await _wait(0.2)
	bridge.machine_toggle(sw)
	await _wait(0.3)
	print("[M3Demo] 逻辑灯 state=%s" % GameText.machine_state_name(int(
		JSON.parse_string(bridge.get_machine_json(lamp)).get("state", 0))))


func _m3_irrigation(_gen: int) -> void:
	# 3. 灌溉机:种一块地后快进
	var seed: int = bridge.item_id("item:wheat_seed")
	var farm_cell := _find_plant_cell()
	bridge.plant(farm_cell.x, farm_cell.y, seed)
	await _wait(0.2)
	var irrigator: int = await _machine_place(_find_machine_cell_near(farm_cell), "machine:irrigator")
	await _wait(0.2)
	bridge.debug_farm_advance(40000)
	await _wait(0.4)
	var irr_json = JSON.parse_string(bridge.get_machine_json(irrigator))
	print("[M3Demo] 灌溉机 id=%d state=%s 小麦=%d" % [irrigator,
		GameText.machine_state_name(int(irr_json.get("state", 0))),
		_count_item(bridge.item_id("item:wheat"))])


func _m3_spawner(_gen: int) -> void:
	# 4. 刷怪塔(夜晚快进)
	var spawn_cell := _find_machine_cell()
	var spawner: int = await _machine_place(spawn_cell, "machine:goblin_spawner")
	await _wait(0.2)
	bridge.debug_farm_advance(30000)
	await _wait(0.4)
	print("[M3Demo] 刷怪塔 id=%d state=%s 实体总数=%d" % [spawner,
		GameText.machine_state_name(int(JSON.parse_string(bridge.get_machine_json(spawner)).get("state", 0))),
		int(bridge.get_snapshot_count())])


func _m3_pet(player: int) -> void:
	# 5. 宠物劳动:抓捕新怪并指派采集
	var net: int = bridge.item_id("item:capture_net")
	bridge.grant_item(player, net, 10)
	var pc: Vector2i = bridge.get_player_cell()
	var monster: int = bridge.spawn_monster(pc.x + 2, pc.y)
	await _wait(0.3)
	if monster != 0:
		bridge.debug_set_hp(monster, 65536)
		for i in range(10):
			if bridge.is_tamed(monster): break
			bridge.tame(monster, net)
			await _wait(0.15)
		bridge.assign_task(monster, 2, 0)
		await _wait(0.3)
		print("[M3Demo] 宠物 task=%s" % GameText.task_name(bridge.get_pet_task(monster)))

func _run_pad_demo() -> void:
	await _wait(1.0)
	if not bridge.is_ready():
		push_error("[PadDemo] SimCore 未启动")
		get_tree().quit(1)
		return
	print("[PadDemo] 起始 面板=%s NPC=%d" % [hud.has_panel_open(), bridge.get_npc_count()])
	input_router.debug_pad(JOY_BUTTON_Y)
	await _wait(0.2)
	print("[PadDemo] Y 背包=%s" % hud.has_panel_open())
	input_router.debug_pad(JOY_BUTTON_DPAD_DOWN)
	input_router.debug_pad(JOY_BUTTON_DPAD_DOWN)
	await _wait(0.1)
	input_router.debug_pad(JOY_BUTTON_B)
	await _wait(0.2)
	print("[PadDemo] B 关闭=%s" % (not hud.has_panel_open()))

	input_router.debug_pad(JOY_BUTTON_BACK)
	await _wait(0.3)
	print("[PadDemo] Back 商铺=%s" % hud.has_panel_open())
	input_router.debug_pad(JOY_BUTTON_B)
	input_router.debug_pad(JOY_BUTTON_START)
	await _wait(0.3)
	print("[PadDemo] Start 任务=%s" % hud.has_panel_open())
	input_router.debug_pad(JOY_BUTTON_B)
	await _wait(0.2)

	input_router.debug_pad(JOY_BUTTON_LEFT_SHOULDER)
	await _wait(0.2)
	input_router.debug_pad(JOY_BUTTON_LEFT_SHOULDER)
	input_router.debug_pad_release_ring()
	await _wait(0.4)
	print("[PadDemo] LB 技能环已释放 技能数=%d" % bridge.get_player_skill_count())
	input_router.debug_pad(JOY_BUTTON_A)
	await _wait(0.4)
	print("[PadDemo] A 交互完成 存活=%s" % bridge.is_player_alive())
	await _wait(0.4)
	print("[PadDemo] 截图 %s" % _save_screenshot(
		_shot_path if _shot_path != "" else "Y:/Utopia/artifacts/gd_pad.png"))
	get_tree().quit()


func _run_load_demo() -> void:
	await _wait(1.2)
	if not bridge.is_ready():
		push_error("[LoadDemo] SimCore 未启动: " + bridge.get_fatal_error())
		get_tree().quit(1)
		return
	var ok: bool = bridge.load_slot(1)
	await _wait(0.5)
	print("[LoadDemo] ok=%s tick=%d player=%d cell=%s alive=%s error=%s" % [ok,
		int(bridge.get_tick_count()), bridge.get_player_id(), bridge.get_player_cell(),
		bridge.is_player_alive(), bridge.get_last_load_error()])
	get_tree().quit(0 if ok else 1)


## 难度自检:开新游戏界面 → 校验 4 个难度 → 选噩梦 → 校验可见出身全部为劣势。
func _run_difficulty_demo() -> void:
	menu.open_newgame()
	await _wait(0.2)
	print("[DifficultyDemo] 难度数=%d" % menu._difficulties.size())
	assert(menu._difficulties.size() == 4)
	var names: Array = []
	var normal := 0
	var hard := 0
	var nightmare := 0
	for row in menu._difficulties:
		names.append(str(row.get("name", "?")))
		match str(row.get("id", "")):
			"difficulty:normal":
				normal = int(row.get("handle", 0))
			"difficulty:hard":
				hard = int(row.get("handle", 0))
			"difficulty:nightmare":
				nightmare = int(row.get("handle", 0))
	print("[DifficultyDemo] 顺序=%s 默认句柄=%d" % [", ".join(names), menu._new_difficulty])
	assert(names == ["简单", "普通", "困难", "噩梦"])
	assert(normal > 0 and menu._new_difficulty == normal)
	assert(nightmare > 0 and hard > 0 and normal != hard)
	menu._pick_difficulty(nightmare)
	for row in menu._visible_races():
		assert(str(row.get("power_tier", "")) == "weak")
	for row in menu._visible_classes():
		assert(str(row.get("power_tier", "")) == "weak")
	print("[DifficultyDemo] 噩梦种族=%d 职业=%d" % [
		menu._visible_races().size(), menu._visible_classes().size()])
	get_tree().quit()


## 法线派生自检:对地形图集与采集物图集各跑一次,打印尺寸/耗时/采样值。
## 门禁见计划 Task 5:地形 ≤1200 ms、角色/采集物表 ≤3000 ms。
func _run_normal_demo() -> void:
	await _wait(0.2)
	if not bridge.is_ready():
		push_error("[NormalDemo] SimCore 未启动")
		get_tree().quit(1)
		return

	var targets := [
		["res://assets/terrain/terrain_atlas.png", 16, 16, 1200],
		["res://assets/terrain/gatherable_atlas.png", 96, 96, 3000],
	]
	var failed := false
	for row in targets:
		var path: String = row[0]
		var tw: int = row[1]
		var th: int = row[2]
		var budget_ms: int = row[3]
		var tex := load(path) as Texture2D
		if tex == null:
			push_error("[NormalDemo] 贴图缺失: " + path)
			failed = true
			continue
		var img := tex.get_image()
		var t0 := Time.get_ticks_msec()
		var built := NORMAL_ATLAS.build(bridge, img, "res://assets", path, tw, th)
		var dt := Time.get_ticks_msec() - t0
		var normal: ImageTexture = built["normal"]
		var painted: PackedByteArray = built["painted"]
		var expect_tiles := NORMAL_ATLAS.tile_count(img.get_width(), img.get_height(), tw, th)
		print("[NormalDemo] %s %dx%d tile=%dx%d 法线=%s tiles=%d 耗时=%dms(预算 %d)" % [
			path.get_file(), img.get_width(), img.get_height(), tw, th,
			normal.get_size(), painted.size() / 4, dt, budget_ms])
		if painted.size() != expect_tiles * 4:
			push_error("[NormalDemo] painted 长度异常: %s" % path)
			failed = true
		if dt > budget_ms:
			push_error("[NormalDemo] 超时预算: %s %dms" % [path, dt])
			failed = true

	print("[NormalDemo] %s" % ("FAIL" if failed else "OK"))
	get_tree().quit(1 if failed else 0)
