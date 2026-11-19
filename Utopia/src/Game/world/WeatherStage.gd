extends Node
## 天气平滑状态机(表现层):把 SimHost 的离散天气(晴/雨/雪/风暴)转成
## 连续强度,驱动雾、粒子、光照、调色、湿度与积雪。不写存档、不进 SimCore。
##
## 雨/雪/风暴在 10–30 秒内渐变;wetness 随雨累积、雨停后 30–60 秒晾干;
## snow_cover 随降雪累积、停雪后缓慢融化。所有值 0..1。

var bridge = null
var world = null
var rain := 0.0
var snow := 0.0
var storm := 0.0
var cloud := 0.12
var wind := 0.12
var wetness := 0.0
var snow_cover := 0.0
var lightning := 0.0
var flash := 0.0
var wind_enabled := true

## 调试/演示:>=0 时覆盖 SimHost 天气(0 晴 / 1 雨 / 2 雪 / 3 风暴)。
var force_weather := -1
## 调试/演示:覆盖降雨强度(0..1);<0 时用 SimHost。
var force_rain := -1.0

var _lightning_timer := 4.0
var _rng := RandomNumberGenerator.new()
var _last_sync := 0.0


func setup(b, w = null) -> void:
	bridge = b
	world = w
	_rng.seed = 20261113
	_last_sync = 0.0


func _process(delta: float) -> void:
	if bridge == null or not bridge.is_ready():
		return
	var weather := force_weather if force_weather >= 0 else int(bridge.get_weather())
	var rain_strength := force_rain if force_rain >= 0.0 else float(bridge.get_rain_strength())
	var target_rain := 0.0
	var target_snow := 0.0
	var target_storm := 0.0
	var target_cloud := 0.12
	var target_wind := 0.12
	match weather:
		1:
			target_rain = clampf(rain_strength, 0.0, 1.0)
			target_cloud = 0.72 + 0.22 * target_rain
			target_wind = 0.32 + 0.25 * target_rain
		2:
			target_snow = 1.0
			target_cloud = 0.72
			target_wind = 0.30
		3:
			target_rain = 1.0
			target_storm = 1.0
			target_cloud = 1.0
			target_wind = 1.0
		_:
			target_cloud = 0.10
			target_wind = 0.10

	rain = _approach(rain, target_rain, delta, 8.0)
	snow = _approach(snow, target_snow, delta, 10.0)
	storm = _approach(storm, target_storm, delta, 9.0)
	cloud = _approach(cloud, target_cloud, delta, 12.0)
	wind = _approach(wind, 0.0 if not wind_enabled else target_wind, delta, 10.0)

	var wet_target := 1.0 if rain > 0.03 else 0.0
	var wet_tau := 30.0 if wet_target > wetness else 48.0
	wetness = _approach(wetness, wet_target, delta, wet_tau)

	var snow_target := 1.0 if snow > 0.35 else 0.0
	var snow_tau := 80.0 if snow_target > snow_cover else 150.0
	snow_cover = _approach(snow_cover, snow_target, delta, snow_tau)

	_update_lightning(delta)

	_last_sync -= delta
	if _last_sync <= 0.0:
		_last_sync = 0.1
		if world != null and world.has_method("apply_weather_stage"):
			world.apply_weather_stage(self)


func _update_lightning(delta: float) -> void:
	if storm > 0.45:
		_lightning_timer -= delta
		if _lightning_timer <= 0.0:
			_lightning_timer = _rng.randf_range(4.5, 9.5)
			flash = 1.0
	flash = maxf(0.0, flash - delta * 3.2)
	lightning = flash


func _approach(current: float, target: float, delta: float, tau: float) -> float:
	if tau <= 0.001:
		return target
	return lerpf(current, target, 1.0 - exp(-delta / tau))


## 玩家是否在屋檐/建筑内(雨雪隐藏用)。
func player_sheltered() -> bool:
	if bridge == null or not bridge.is_ready():
		return false
	var p: Vector2i = bridge.get_player_cell()
	return bool(bridge.is_sheltered(p.x, p.y))


## 当前昼夜相位(0 黎明 / 1 白天 / 2 黄昏 / 3 夜晚),供雾/环境粒子使用。
func phase() -> int:
	if bridge == null or not bridge.is_ready():
		return 1
	var tod := int(bridge.get_tick_count()) % 9000
	if tod < 1500:
		return 0
	if tod < 5250:
		return 1
	if tod < 6000:
		return 2
	return 3
