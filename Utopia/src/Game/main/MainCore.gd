extends Node
## 表现层入口(GDScript)。C# 仅保留 SimHost(SimCore 宿主 + SDF 工作线程)与 SimCore/GameCore。

const WORLD_VIEW := preload("res://src/Game/world/WorldView.gd")
const ENTITIES_VIEW := preload("res://src/Game/entities/EntitiesView.gd")
const CROPS_VIEW := preload("res://src/Game/entities/CropsView.gd")
const EGGS_VIEW := preload("res://src/Game/entities/EggsView.gd")
const MACHINES_VIEW := preload("res://src/Game/entities/MachinesView.gd")
const GROUND_ITEMS_VIEW := preload("res://src/Game/entities/GroundItemsView.gd")
const LIGHTING := preload("res://src/Game/world/Lighting.gd")
const SUN_RIG := preload("res://src/Game/world/SunRig.gd")
const RC_LIGHTING := preload("res://src/Game/render/RcLighting.gd")
const COLOR_GRADE := preload("res://src/Game/world/ColorGrade.gd")
const VFX_LAYER := preload("res://src/Game/world/VfxLayer.gd")
const CAMERA_RIG := preload("res://src/Game/world/CameraRig.gd")
const AUDIO_DIRECTOR := preload("res://src/Game/audio/AudioDirector.gd")
const HUD := preload("res://src/Game/ui/Hud.gd")
const MAIN_MENU := preload("res://src/Game/ui/MainMenu.gd")
const INPUT_ROUTER := preload("res://src/Game/input/InputRouter.gd")
const WEATHER_VIEW := preload("res://src/Game/world/WeatherView.gd")
const WEATHER_STAGE := preload("res://src/Game/world/WeatherStage.gd")
const FOG_LAYER := preload("res://src/Game/world/FogLayer.gd")
const LIGHT_SHAFTS := preload("res://src/Game/world/LightShafts.gd")
const AMBIENT_FX := preload("res://src/Game/world/fx/AmbientFx.gd")
const SMOKE_FX := preload("res://src/Game/world/fx/SmokeFx.gd")
const FOOTPRINT_FX := preload("res://src/Game/world/fx/FootprintFx.gd")
const RESOURCE_PACK_PANEL := preload("res://src/Game/ui/ResourcePackPanel.gd")
const RENDER_BOOTSTRAP := preload("res://src/Game/main/MainRenderBootstrap.gd")

var bridge: Node
var world
var entities_view
var crops_view
var eggs_view
var machines_view
var camera
var audio
var hud
var input_router
var menu
var weather_stage
var lighting_view
var color_grade
var fog_layer
var shafts_layer
var weather_view
var ambient_fx
var smoke_fx
var environment_node
var _pack_panel
var _menu_mode := "main"
var _session_started := false
var _seed := 20261023
var _world_version := 0
var _chosen_race := 0
var _chosen_class := 0
var _chosen_sprite := 0
var _chosen_passive_a := 0
var _chosen_passive_b := 0
var _chosen_difficulty := 0
var _loading := false
var _loading_first := false
var _loading_start := 0
var _loading_deadline := 0

var _shot_path := ""
var _demo := false
var _input_demo := false
var _death_demo := false
var _m1_demo := false
var _loadmark_demo := false
var _workarea_demo := false
var _m2_demo := false
var _m3_demo := false
var _light_demo := false
var _normal_demo := false
var _rc_demo := false
var _rc_soak := 0
var _rc_view := "light"
var _debug_tick := -1
var _force_weather := -1
var _force_wet := -1.0
var _pad_demo := false
var _load_demo := false
var _ui_demo := false
var _settings_demo := false
var _drop_demo := false
var _weapon_demo := false
var _spawn_demo := false
var _dialogue_demo := false
var _water_demo := false
var _village_demo := false
var _difficulty_demo := false
var _asset_selftest := false
var _print_fps := false
var _fps_clock := 0.0
var _fps_frames := 0
var _fps_min := 9999.0










func _create_world_views() -> void:
	world = WORLD_VIEW.new()
	world.name = "WorldView"
	add_child(world)
	world.initialize(bridge)

	crops_view = CROPS_VIEW.new()
	crops_view.name = "CropsView"
	add_child(crops_view)
	crops_view.initialize(bridge)

	eggs_view = EGGS_VIEW.new()
	eggs_view.name = "EggsView"
	add_child(eggs_view)
	eggs_view.initialize(bridge)

	machines_view = MACHINES_VIEW.new()
	machines_view.name = "MachinesView"
	add_child(machines_view)
	machines_view.initialize(bridge)

	var ground_items = GROUND_ITEMS_VIEW.new()
	ground_items.name = "GroundItemsView"
	add_child(ground_items)
	ground_items.initialize(bridge)

	entities_view = ENTITIES_VIEW.new()
	entities_view.name = "EntitiesView"
	add_child(entities_view)
	entities_view.initialize(bridge)

	lighting_view = LIGHTING.new()
	lighting_view.name = "Lighting"
	lighting_view.sun_shading = sun_shading_enabled()
	add_child(lighting_view)
	lighting_view.initialize(bridge)

	if lighting_view.sun_shading:
		var sun = SUN_RIG.new()
		sun.name = "SunRig"
		add_child(sun)
		sun.setup(bridge)
		# RC 接管阴影:原生 DirectionalLight2D 的阴影无限长,必须关掉。
		sun.set_cast_shadows(not rc_enabled())

	var vfx = VFX_LAYER.new()
	vfx.name = "VfxLayer"
	add_child(vfx)
	vfx.initialize(bridge)


## 表现层开关:user://settings.json 的布尔项(缺省按 fallback)。
func _setting_bool(key: String, fallback: bool) -> bool:
	return bool(_read_settings().get(key, fallback))


## 整数项(隔帧渲染等):缺省按 fallback,负值按 0。
func _setting_int(key: String, fallback: int) -> int:
	return maxi(int(_read_settings().get(key, fallback)), 0)


func _read_settings() -> Dictionary:
	const PATH := "user://settings.json"
	if not FileAccess.file_exists(PATH):
		return {}
	var f := FileAccess.open(PATH, FileAccess.READ)
	if f == null:
		return {}
	var parsed = JSON.parse_string(f.get_as_text())
	return parsed if parsed is Dictionary else {}


## 日月方向光开关:关掉时不建 SunRig,Lighting 回退到环境色承担昼夜。
func sun_shading_enabled() -> bool:
	return _setting_bool("render_sun_shading", true)


## 辐射级联开关:默认开(夜间不再有原生 DirectionalLight2D 的无限长条影)。
## 无渲染设备的 headless 冒烟强制关掉;想完全退出这一层就设 "render_rc": false。
func rc_enabled() -> bool:
	if DisplayServer.get_name() == "headless":
		return false
	return _setting_bool("render_rc", true)


## 隔帧开关(P9):0 = 每帧,1 = 隔帧,2 = 每 3 帧。掉帧时调大即可。
func rc_interval() -> int:
	return mini(_setting_int("render_rc_interval", 0), 100000)


func _create_world_layers() -> void:
	# 世界色彩分级:必须排在 HUD(layer=2)之前、世界之后。
	color_grade = COLOR_GRADE.new()
	color_grade.name = "ColorGrade"
	add_child(color_grade)
	color_grade.setup(bridge)
	color_grade.set_enabled(_setting_bool("render_post", true))

	# 天气平滑状态机:所有天气表现共用同一组连续强度。
	weather_stage = WEATHER_STAGE.new()
	weather_stage.name = "WeatherStage"
	add_child(weather_stage)
	weather_stage.setup(bridge, world)
	weather_stage.wind_enabled = _setting_bool("render_wind", true)
	# 方向光(含 RC 软影)跟随同一套平滑天气强度,雪天不再保留晴天的直射天光。
	var sun_rig := get_node_or_null("SunRig")
	if sun_rig != null:
		sun_rig.stage = weather_stage
	if _force_weather >= 0:
		weather_stage.force_weather = _force_weather
		if _force_weather == 1:
			weather_stage.force_rain = 0.8
	if _force_wet >= 0.0:
		weather_stage.wetness = _force_wet

	# 分层雾 + 光束(各自建 CanvasLayer 3,位于 HUD 之下)。
	fog_layer = FOG_LAYER.new()
	fog_layer.name = "Fog"
	add_child(fog_layer)
	fog_layer.setup(bridge, weather_stage)
	fog_layer.set_enabled(_setting_bool("render_fog", true))

	shafts_layer = LIGHT_SHAFTS.new()
	shafts_layer.name = "LightShafts"
	add_child(shafts_layer)
	shafts_layer.setup(bridge, weather_stage)
	shafts_layer.set_enabled(_setting_bool("render_light_shafts", true))

	# 天气层(layer=3):雨/雪/风暴粒子 + 程序化环境声,位于色彩分级之上、HUD(layer=4)之下。
	var weather_layer := CanvasLayer.new()
	weather_layer.name = "WeatherLayer"
	weather_layer.layer = 3
	add_child(weather_layer)
	var weather = WEATHER_VIEW.new()
	weather.name = "Weather"
	weather_layer.add_child(weather)
	weather_view = weather
	weather.setup(bridge, weather_stage)
	weather.shelter_enabled = _setting_bool("render_rain_shelter", true)
	weather.visible = _setting_bool("render_weather_particles", true)

	RENDER_BOOTSTRAP.create_weather_fx(self)

	camera = CAMERA_RIG.new()
	camera.name = "Camera"
	add_child(camera)
	camera.initialize(bridge)

	RENDER_BOOTSTRAP.create_rc_lighting(self)
	if _setting_bool("render_glow", true):
		RENDER_BOOTSTRAP.create_environment(self)

	audio = AUDIO_DIRECTOR.new()
	audio.name = "Audio"
	add_child(audio)
	audio.initialize(bridge)


func _create_main_menu() -> void:
	# 主菜单:开场暂停在标题界面(Cute Fantasy UI 素材)。
	menu = MAIN_MENU.new()
	menu.name = "MainMenu"
	add_child(menu)
	menu.initialize(bridge)
	menu.new_game_requested.connect(_on_menu_new_game)
	menu.continue_game.connect(_on_menu_continue)
	menu.quit_game.connect(_on_menu_quit)
	menu.resume_game.connect(_on_menu_resume)
	menu.back_to_menu.connect(_on_menu_back)
	menu.settings_changed.connect(func() -> void: RENDER_BOOTSTRAP.apply_settings(self))
	menu.load_slot_requested.connect(_on_menu_load_slot)
	_pack_panel = RESOURCE_PACK_PANEL.new()
	_pack_panel.name = "ResourcePackPanel"
	add_child(_pack_panel)
	_pack_panel.initialize()
	menu.resource_packs_requested.connect(_pack_panel.open_panel)
	_open_menu("main")

func _open_menu(mode: String) -> void:
	_menu_mode = mode
	bridge.set_sim_paused(true)
	input_router.set_enabled(false)
	hud.close_panels()
	hud.visible = false
	if mode == "pause":
		menu.open_pause()
	else:
		menu.open_main()


func _close_menu() -> void:
	menu.close()
	hud.visible = true
	input_router.set_enabled(true)
	bridge.set_sim_paused(false)


func _on_menu_new_game(race_ref: int, class_ref: int, sprite_ref: int,
		passive_a: int = 0, passive_b: int = 0, difficulty_ref: int = 0) -> void:
	var first := not _session_started
	_chosen_race = race_ref
	_chosen_class = class_ref
	_chosen_sprite = sprite_ref
	_chosen_passive_a = passive_a
	_chosen_passive_b = passive_b
	_chosen_difficulty = difficulty_ref
	var ok: bool
	if _session_started:
		# 从暂停菜单回到主菜单后重新开档:换种子重开(自动存档槽 2 会被新进度覆盖)。
		ok = bridge.restart_with(race_ref, class_ref, sprite_ref, passive_a, passive_b, difficulty_ref)
	else:
		ok = bridge.start_new_game_with(race_ref, class_ref, sprite_ref, passive_a, passive_b, difficulty_ref)
	if not ok:
		menu.show_status("开档失败:" + bridge.get_fatal_error())
		return
	print("[Utopia] 开档 seed=%d 种族=%d 职业=%d 外观=%d 难度=%d 玩家=%d 出生格=%s 怪物=%d NPC=%d" % [
		int(bridge.get_seed()), race_ref, class_ref, sprite_ref, difficulty_ref,
		bridge.get_player_id(), bridge.get_player_cell(), bridge.get_monster_id(),
		bridge.get_npc_count()])
	# 先显示加载进度条,等视野区块与 SDF 就绪后再进入游戏(避免半屏黑)。
	_loading = true
	_loading_first = first
	_loading_start = Time.get_ticks_msec()
	_loading_deadline = _loading_start + 5000
	menu.open_loading("正在生成世界", "正在准备地形…")
	# 加载遮罩不透明;提前让 HUD 在遮罩下绘制,进入游戏时不再触发首帧编译卡顿。
	hud.visible = true
	world.begin_loading_prime()


func _on_menu_continue() -> void:
	_load_slot(2)


func _on_menu_load_slot(slot: int) -> void:
	_load_slot(slot)


func _load_slot(slot: int) -> void:
	if bridge.load_slot(slot):
		# 记住读档角色的种族/职业/外观,后续“重开”沿用同一出身。
		_chosen_race = int(bridge.get_entity_race(bridge.get_player_id()))
		_chosen_class = int(bridge.get_entity_class_id(bridge.get_player_id()))
		_chosen_sprite = int(bridge.get_entity_sprite(bridge.get_player_id()))
		_chosen_passive_a = 0
		_chosen_passive_b = 0
		_chosen_difficulty = int(bridge.get_difficulty_handle())
		_loading = true
		_loading_first = true
		_loading_start = Time.get_ticks_msec()
		_loading_deadline = _loading_start + 5000
		menu.open_loading("正在读取存档", "正在准备地形…")
		hud.visible = true
		world.begin_loading_prime()
	else:
		menu.show_status("读取失败(槽 %d):%s" % [slot, bridge.get_last_load_error()])


func _on_menu_quit() -> void:
	get_tree().quit()


func _on_menu_resume() -> void:
	_close_menu()


func _on_menu_back() -> void:
	_open_menu("main")


func _unhandled_input(event: InputEvent) -> void:
	if _loading:
		return
	var key := event as InputEventKey
	if key == null or not key.pressed or key.echo:
		return
	if key.physical_keycode != KEY_ESCAPE and key.keycode != KEY_ESCAPE:
		return
	if _pack_panel != null and _pack_panel.is_open():
		_pack_panel.close_panel()
		get_viewport().set_input_as_handled()
		return
	if not menu.is_open:
		_open_menu("pause")
	elif menu.in_slots():
		menu.close_slots()
	elif menu.in_newgame():
		menu.back_from_newgame()
	elif _menu_mode == "pause":
		_close_menu()
	get_viewport().set_input_as_handled()


func _process(delta: float) -> void:
	if _print_fps:
		_fps_clock += delta
		_fps_frames += 1
		if _fps_clock >= 1.0:
			var fps := float(_fps_frames) / _fps_clock
			_fps_min = minf(_fps_min, fps)
			print("[Fps] %.0f (min %.0f)" % [fps, _fps_min])
			_fps_clock = 0.0
			_fps_frames = 0
	if bridge == null or not bridge.is_ready():
		return
	if _loading:
		var now := Time.get_ticks_msec()
		var elapsed := now - _loading_start
		var done: bool = world.loading_finished()
		var real_progress := 1.0 if done else float(world.loading_progress())
		# 进度条至少用 0.9s 走到 100%,避免"一闪而过";不会超过真实进度。
		var shown := minf(real_progress, float(elapsed) / 900.0)
		var status: String = world.loading_status()
		if done:
			status = "即将进入…" if shown >= 0.99 else "正在完成加载…"
		menu.set_loading_progress(shown, status)
		# 至少展示 1s,让进度条可读;5s 超时兜底。
		if (done and elapsed >= 1000) or now > _loading_deadline:
			_finish_loading()
		return
	var version: int = bridge.get_world_version()
	if version != _world_version:
		_world_version = version
		_apply_world_change(false)
	# 自然刷怪已移入模拟层(EntityCore.TrySpawnWild,按群系 spawn_rules)。


func _finish_loading() -> void:
	_loading = false
	world.end_loading()
	_session_started = true
	_apply_world_change(_loading_first)
	_loading_first = false
	_world_version = bridge.get_world_version()
	_close_menu()


func _apply_world_change(initial: bool) -> void:
	var reason: String = bridge.get_last_world_reason()
	if reason == "new" or reason == "restart":
		_grant_starter_items()
		hud.toast("木剑已装备 · 左键长按攻击/采集 · 1-9 选快捷栏 · Tab 背包")
	input_router.select_default_hotbar()
	if not initial:
		hud.toast("世界已重置(%s)" % ("读档" if reason == "load" else "新档"))


func _grant_starter_items() -> void:
	var player: int = bridge.get_player_id()
	# 顺序即快捷栏顺序(槽 0-8 = 数字键 1-9):木剑/镐子/种子/方块/捕兽网可直接选中。
	# 开档金币先落在槽 0;先冲刷转移并把它挪进背包,避免货币占快捷栏首格。
	bridge.flush_items()
	bridge.quick_move_inventory_slot(0)
	_grant("item:wooden_sword", 1)
	var sword: int = bridge.item_id("item:wooden_sword")
	if sword != 0:
		bridge.equip_now(sword)
	_grant("item:stone_pickaxe", 1)
	_grant("item:wheat_seed", 6)
	_grant("item:wood_floor", 20)
	_grant("item:capture_net", 3)
	_grant("item:bandage", 2)
	_grant("item:wood", 5)
	_grant("item:stone_ore", 5)
	_grant("item:berry", 3)
	_grant("item:spring_water", 2)
	_grant("item:carrot_seed", 4)
	_grant("item:berry_seed", 4)


func _grant(id: String, count: int) -> void:
	var item: int = bridge.item_id(id)
	if item != 0:
		bridge.grant_item(bridge.get_player_id(), item, count)


func restart_game() -> void:
	if bridge == null:
		return
	if not bridge.restart_with(_chosen_race, _chosen_class, _chosen_sprite,
			_chosen_passive_a, _chosen_passive_b, _chosen_difficulty):
		hud.toast("重开失败:" + bridge.get_last_load_error())
		return
	world.prime_visible_chunks()
	_world_version = bridge.get_world_version()
	_apply_world_change(false)


# ==================== 自检 ====================

