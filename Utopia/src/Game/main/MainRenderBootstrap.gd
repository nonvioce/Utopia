extends RefCounted
## 渲染/表现装配(从 MainCore 拆出,控制单文件尺寸):
## 环境泛光、辐射级联、天气特效、HUD/输入、设置页即时应用、调试快进。
## 全部函数接收 MainCore 实例,避免基类/派生类循环调用。

const RC_LIGHTING := preload("res://src/Game/render/RcLighting.gd")
const HUD := preload("res://src/Game/ui/Hud.gd")
const INPUT_ROUTER := preload("res://src/Game/input/InputRouter.gd")
const AMBIENT_FX := preload("res://src/Game/world/fx/AmbientFx.gd")
const SMOKE_FX := preload("res://src/Game/world/fx/SmokeFx.gd")
const FOOTPRINT_FX := preload("res://src/Game/world/fx/FootprintFx.gd")


## HDR 2D + Glow:只让高亮部(篝火核心/水面碎金)发光,不整屏提亮。
static func create_environment(main) -> void:
	var we := WorldEnvironment.new()
	we.name = "WorldEnvironment"
	var env := Environment.new()
	env.background_mode = Environment.BG_CANVAS
	env.glow_enabled = true
	env.glow_intensity = 0.45
	env.glow_bloom = 0.05
	env.glow_hdr_threshold = 0.85
	we.environment = env
	main.environment_node = we
	main.add_child(we)


## 设置页切换后即时应用(不重建世界)。
static func apply_settings(main) -> void:
	if main.color_grade != null:
		main.color_grade.set_enabled(main._setting_bool("render_post", true))
	if main.fog_layer != null:
		main.fog_layer.set_enabled(main._setting_bool("render_fog", true))
	if main.shafts_layer != null:
		main.shafts_layer.set_enabled(main._setting_bool("render_light_shafts", true))
	if main.weather_view != null:
		main.weather_view.visible = main._setting_bool("render_weather_particles", true)
		main.weather_view.shelter_enabled = main._setting_bool("render_rain_shelter", true)
	if main.ambient_fx != null:
		main.ambient_fx.visible = main._setting_bool("render_ambient_fx", true)
	if main.smoke_fx != null:
		main.smoke_fx.visible = main._setting_bool("render_smoke", true)
	if main.weather_stage != null:
		main.weather_stage.wind_enabled = main._setting_bool("render_wind", true)
	var glow_on: bool = main._setting_bool("render_glow", true)
	if glow_on and main.environment_node == null:
		create_environment(main)
	if main.environment_node != null and main.environment_node.environment != null:
		main.environment_node.environment.glow_enabled = glow_on


## 辐射级联:间接光 + 乘算合成。世界与相机就绪后才能建。
static func create_rc_lighting(main) -> void:
	if not main.rc_enabled():
		return
	var rc = RC_LIGHTING.new()
	rc.name = "RcLighting"
	main.add_child(rc)
	rc.setup(main.bridge, main.world, main.camera, main.world.CHUNK_CELLS,
		main.get_node_or_null("SunRig"))
	rc.interval = main.rc_interval()


## 节气环境粒子 / 火烟 / 雪地脚印(世界坐标 Node2D)。
static func create_weather_fx(main) -> void:
	main.ambient_fx = AMBIENT_FX.new()
	main.ambient_fx.name = "AmbientFx"
	main.add_child(main.ambient_fx)
	main.ambient_fx.setup(main.bridge, main.weather_stage)
	main.ambient_fx.visible = main._setting_bool("render_ambient_fx", true)

	main.smoke_fx = SMOKE_FX.new()
	main.smoke_fx.name = "SmokeFx"
	main.add_child(main.smoke_fx)
	main.smoke_fx.setup(main.bridge, main.lighting_view)
	main.smoke_fx.visible = main._setting_bool("render_smoke", true)

	var prints = FOOTPRINT_FX.new()
	prints.name = "FootprintFx"
	main.add_child(prints)
	prints.setup(main.bridge, main.weather_stage)


static func create_hud_and_input(main) -> void:
	var ui_layer := CanvasLayer.new()
	ui_layer.name = "UI"
	ui_layer.layer = 4  # 高于光图(1)/调色(2)/天气(3),HUD 不受它们影响
	main.add_child(ui_layer)
	main.hud = HUD.new()
	main.hud.name = "Hud"
	ui_layer.add_child(main.hud)
	main.hud.initialize(main.bridge)

	main.input_router = INPUT_ROUTER.new()
	main.input_router.name = "InputRouter"
	main.add_child(main.input_router)
	main.input_router.initialize(main.bridge, main.world, main.hud)

	# N-015a:`--shot` 默认关掉悬停叠层(选中框 + 坐标/距离文字),避免污染画面证据;
	# 普通游玩(--shot 缺省)保持 true,与改动前完全一致。
	var overlay: bool = main.shot_overlay_visible()
	main.hud.set_overlay_enabled(overlay)
	main.input_router.set_overlay_enabled(overlay)


## 调试:把游戏时钟快进到指定 tick(光照/截图验收用;不改存档结构)。
## 步长计算在 PresentationMath.day_tick_delta(纯函数,有单测),这里只负责推进。
static func advance_to_debug_tick(main) -> void:
	var day := 9000
	var tod: int = int(main.bridge.get_tick_count()) % day
	var delta: int = PresentationMath.day_tick_delta(main._debug_tick, tod, day)
	if delta > 0:
		main.bridge.debug_farm_advance(delta)
