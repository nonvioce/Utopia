extends "res://src/Game/main/MainCore.gd"
## 启动装配（参数/宿主/视图/退出清理，从 MainCore 拆出）。

const SHOT_POLICY := preload("res://src/Game/main/ShotPolicy.gd")

## `--shot-debug`:截图模式下显式保留调试叠层(默认隐藏,见 ShotPolicy)。
var _shot_debug := false


func _parse_args() -> void:
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--shot="):
			_shot_path = arg.substr("--shot=".length())
		elif arg == "--shot-debug":
			_shot_debug = true
		elif arg == "--demo":
			_demo = true
		elif arg == "--input-demo":
			_input_demo = true
		elif arg == "--death-demo":
			_death_demo = true
		elif arg == "--m1-demo":
			_m1_demo = true
		elif arg == "--loadmark-demo":
			_loadmark_demo = true
		elif arg == "--workarea-demo":
			_workarea_demo = true
		elif arg == "--m2-demo":
			_m2_demo = true
		elif arg == "--m3-demo":
			_m3_demo = true
		elif arg == "--light-demo":
			_light_demo = true
		elif arg == "--pad-demo":
			_pad_demo = true
		elif arg == "--load-demo":
			_load_demo = true
		elif arg == "--ui-demo":
			_ui_demo = true
		elif arg == "--settings-demo":
			_settings_demo = true
		elif arg == "--drop-demo":
			_drop_demo = true
		elif arg == "--weapon-demo":
			_weapon_demo = true
		elif arg == "--spawn-demo":
			_spawn_demo = true
		elif arg == "--dialogue-demo":
			_dialogue_demo = true
		elif arg == "--water-demo":
			_water_demo = true
		elif arg == "--village-demo":
			_village_demo = true
		elif arg == "--normal-demo":
			_normal_demo = true
		elif arg == "--rc-demo":
			_rc_demo = true
		elif arg.begins_with("--rc-view="):
			_rc_view = arg.substr("--rc-view=".length())
		elif arg.begins_with("--tick="):
			_debug_tick = int(arg.substr("--tick=".length()))
		elif arg.begins_with("--weather="):
			_force_weather = int(arg.substr("--weather=".length()))
		elif arg.begins_with("--wet="):
			_force_wet = float(arg.substr("--wet=".length()))
		elif arg == "--difficulty-demo":
			_difficulty_demo = true
		elif arg == "--asset-selftest":
			_asset_selftest = true
		elif arg == "--print-fps":
			_print_fps = true
			DisplayServer.window_set_vsync_mode(DisplayServer.VSYNC_DISABLED)
		elif arg.begins_with("--rc-soak="):
			_rc_soak = int(arg.substr("--rc-soak=".length()))

## 调试叠层是否可见(悬停选中框 + 坐标/距离文字)。视图创建时由
## MainRenderBootstrap 注入 HUD/输入路由;判定规则见 ShotPolicy。
func shot_overlay_visible() -> bool:
	return SHOT_POLICY.overlay_visible(_shot_path, _shot_debug)


func _create_bridge() -> void:
	var script: Script = load("res://src/Bridge/SimHost.cs")
	if script == null:
		push_error("无法加载 C# SimHost 脚本(请先 dotnet build Utopia.csproj)")
		get_tree().quit(1)
		return
	bridge = script.new()
	bridge.name = "SimBridge"
	add_child(bridge)
	if not bridge.create(_seed):
		push_error("SimCore 启动失败: " + bridge.get_fatal_error())
		return
	print("[Utopia] 引擎就绪 seed=%d(世界在开始冒险时创建)" % _seed)

func _create_views() -> void:
	_create_world_views()
	_create_world_layers()
	RENDER_BOOTSTRAP.create_hud_and_input(self)
	_create_main_menu()

func _exit_tree() -> void:
	# 退出时释放静态资产缓存，避免退出报告资源仍在使用。
	AssetManager.clear_cache()
	ItemIcons.clear_cache()
	GatherableCatalog.clear_cache()
	PlayerSpriteCatalog.clear_cache()
	UiKit.clear_cache()
