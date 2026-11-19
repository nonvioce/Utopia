extends Node2D
## 日月方向光(技术设计 12 §8)。
## 方位角直接驱动 DirectionalLight2D 的旋转;阴影方向随昼夜扫过地面。
## 不负责环境色:环境底光仍由 Lighting.gd 的 CanvasModulate 提供(只做低强度冷暖偏移)。

var bridge
var cast_shadows := true
## 天气平滑状态(由 MainCore 在创建 WeatherStage 后注入);为空时按晴天处理。
var stage = null
var _light: DirectionalLight2D


func setup(b) -> void:
	bridge = b
	_light = DirectionalLight2D.new()
	_light.name = "SunLight"
	_light.shadow_enabled = cast_shadows
	_light.shadow_filter = Light2D.SHADOW_FILTER_PCF5
	_light.shadow_filter_smooth = 1.0
	_light.shadow_item_cull_mask = 1
	_light.max_distance = 1600.0
	_light.height = 0.35
	_light.energy = 1.0
	add_child(_light)


## 原生方向光阴影开关。RC 接管阴影时必须关掉:
## DirectionalLight2D 的阴影是**无限长**的,不关就会和 RC 的有限长软影叠在一起。
func set_cast_shadows(enabled: bool) -> void:
	cast_shadows = enabled
	if _light != null:
		_light.shadow_enabled = enabled


func _process(_delta: float) -> void:
	if bridge == null or not bridge.is_ready():
		return
	var tod := int(bridge.get_tick_count())
	var state = JSON.parse_string(bridge.get_sun_state_json(tod))
	if not (state is Dictionary) or state.is_empty():
		return

	# 方位角 0 = 东:光从东边来 → 向 (-1,0) 发射。DirectionalLight2D 默认向 +Y,
	# 因此旋转 = 方位角 + 90。
	_light.rotation_degrees = float(state.get("azimuth", 0.0)) + 90.0
	_light.color = Color(float(state.get("r", 1.0)), float(state.get("g", 1.0)),
		float(state.get("b", 1.0)))
	_light.energy = float(state.get("energy", 1.0)) * weather_energy_scale()
	_light.visible = _light.energy > 0.02


## 直射日月光的天气衰减:雨/雪/风暴被云层遮挡,雪天几乎只剩环境光。
## RC 光照也复用同一系数,避免方向光与环境光/软影的阴天表现不一致。
func weather_energy_scale() -> float:
	if stage == null:
		return 1.0
	return PresentationMath.weather_sun_scale(stage.rain, stage.snow, stage.storm)
