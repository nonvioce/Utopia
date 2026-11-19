extends Control
## 天气表现:全屏雨/雪/风暴粒子 + 实体闪电 + 程序化环境声。
## 强度来自 WeatherStage(平滑渐变),只读 SimHost 查询,不参与模拟。

const RAIN_LAYERS := 3
const RAIN_PER_LAYER := 70
const SNOW_COUNT := 110
const SPLASH_MAX := 40

var bridge = null
var stage = null
var shelter_enabled := true
var _time := 0.0
var _weather := 0
var _weather_seen := -1
var _audio: AudioStreamPlayer
var _playback: AudioStreamGeneratorPlayback
var _last_noise := 0.0
var _splashes: Array = []
var _bolt: PackedVector2Array = []
var _bolt_life := 0.0
var _rng := RandomNumberGenerator.new()


func setup(b, s = null) -> void:
	bridge = b
	stage = s


func _ready() -> void:
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	_rng.seed = 20261113
	set_process(true)
	_ensure_audio()


func _exit_tree() -> void:
	if _audio != null:
		_audio.stop()
	_playback = null


func _process(delta: float) -> void:
	if bridge == null or not bridge.is_ready() or stage == null:
		return
	_time += delta
	var w: int = stage.force_weather if stage.force_weather >= 0 else int(bridge.get_weather())
	if w != _weather_seen:
		_weather_seen = w
		_weather = w
		# 切天气:重启音频流。播放中 clear_buffer() 会触发引擎断言(active),改用 stop→play 重建缓冲。
		if _audio != null:
			_audio.stop()
			_audio.play()
			_playback = _audio.get_stream_playback() as AudioStreamGeneratorPlayback
	_update_lightning(delta)
	_update_splashes(delta)
	_fill_audio()
	queue_redraw()


func _draw() -> void:
	var sz := get_viewport_rect().size
	if sz.x <= 0.0 or sz.y <= 0.0:
		return
	var sheltered: bool = shelter_enabled and stage.player_sheltered()
	var rain_k: float = 0.0 if sheltered else stage.rain
	var snow_k: float = 0.0 if sheltered else stage.snow
	if rain_k > 0.02:
		_draw_rain(sz, rain_k)
	if snow_k > 0.02:
		_draw_snow(sz, snow_k)
	_draw_splashes()
	if not sheltered and stage.storm > 0.2:
		_draw_lightning(sz)


func _draw_rain(sz: Vector2, strength: float) -> void:
	var wind_x: float = -0.18 - stage.wind * 0.55
	for layer in range(RAIN_LAYERS):
		var count := int(RAIN_PER_LAYER * clampf(strength * (0.55 + layer * 0.25), 0.0, 1.0))
		var speed_mul := 0.75 + layer * 0.35
		var alpha := 0.22 + layer * 0.10
		var color := Color(0.62, 0.76, 1.0, alpha)
		var width := 1.0 if layer == 0 else 1.4
		for i in range(count):
			var h := _hash(i * 3 + layer * 101 + 1)
			var speed := (520.0 + h * 380.0) * speed_mul
			var x := fmod(h * 7919.0 + _time * (60.0 + layer * 25.0), sz.x)
			var y := fmod(_time * speed + h * sz.y * 1.7, sz.y)
			var length := (8.0 + h * 12.0) * (0.8 + strength * 0.4)
			var dir := Vector2(wind_x, 1.0).normalized()
			draw_line(Vector2(x, y), Vector2(x, y) + dir * length, color, width)


func _draw_snow(sz: Vector2, strength: float) -> void:
	var count := int(SNOW_COUNT * clampf(strength, 0.0, 1.0))
	var color := Color(0.95, 0.97, 1.0, 0.78)
	for i in range(count):
		var h := _hash(i * 5 + 2)
		var speed := 24.0 + h * 44.0
		var sway: float = sin(_time * 0.7 + h * 6.28) * 18.0 + stage.wind * sin(_time * 1.4 + i) * 26.0
		var x := fmod(h * 6151.0 + sway + _time * (10.0 + stage.wind * 30.0), sz.x)
		var y := fmod(_time * speed + h * sz.y * 1.3, sz.y)
		draw_circle(Vector2(x, y), 1.3 + h * 1.7, color)


func _draw_splashes() -> void:
	for s in _splashes:
		var t: float = 1.0 - float(s["life"]) / float(s["max"])
		var r := 1.5 + t * 5.0
		var a := maxf(0.0, 1.0 - t)
		draw_arc(s["pos"], r, 0.0, TAU, 10, Color(0.72, 0.85, 1.0, a * 0.35), 1.0)
		draw_line(s["pos"] + Vector2(-r * 0.5, -r), s["pos"] + Vector2(-r * 0.3, -r * 1.6),
			Color(0.72, 0.85, 1.0, a * 0.30), 1.0)


func _draw_lightning(sz: Vector2) -> void:
	if stage.flash > 0.02:
		draw_rect(Rect2(Vector2.ZERO, sz), Color(0.85, 0.90, 1.0, 0.10 * stage.flash))
	if _bolt_life > 0.0 and _bolt.size() >= 2:
		var a := clampf(_bolt_life, 0.0, 1.0)
		draw_polyline(_bolt, Color(0.85, 0.92, 1.0, a), 2.5)
		draw_polyline(_bolt, Color(1.0, 1.0, 1.0, a * 0.7), 1.0)


func _update_lightning(delta: float) -> void:
	_bolt_life = maxf(0.0, _bolt_life - delta * 3.0)
	if stage.flash > 0.85 and _bolt_life <= 0.0:
		_generate_bolt()
		_bolt_life = 1.0


func _generate_bolt() -> void:
	_bolt = PackedVector2Array()
	var x := _rng.randf_range(0.18, 0.82) * get_viewport_rect().size.x
	var y := 0.0
	var sz := get_viewport_rect().size
	var pts := 7
	for i in range(pts):
		_bolt.append(Vector2(x, y))
		x += _rng.randf_range(-26.0, 26.0)
		y += sz.y * 0.09
	if _bolt.size() >= 2:
		var bx: float = _bolt[3].x
		var by: float = _bolt[3].y
		_bolt.append(Vector2(bx + _rng.randf_range(-30.0, 30.0), by + 40.0))


func _update_splashes(delta: float) -> void:
	for i in range(_splashes.size() - 1, -1, -1):
		var s: Dictionary = _splashes[i]
		s["life"] = float(s["life"]) - delta
		if float(s["life"]) <= 0.0:
			_splashes.remove_at(i)
	if stage.rain > 0.15 and not (shelter_enabled and stage.player_sheltered()):
		var sz := get_viewport_rect().size
		var n := int(1.0 + stage.rain * 2.0)
		for k in range(n):
			if _splashes.size() >= SPLASH_MAX:
				break
			var life := _rng.randf_range(0.25, 0.45)
			_splashes.append({
				"pos": Vector2(_rng.randf_range(0.0, sz.x), _rng.randf_range(sz.y * 0.25, sz.y)),
				"life": life, "max": life,
			})


func _hash(v: int) -> float:
	return fposmod(sin(float(v) * 12.9898) * 43758.5453, 1.0)


func _ensure_audio() -> void:
	_audio = AudioStreamPlayer.new()
	var gen := AudioStreamGenerator.new()
	gen.mix_rate = 22050.0
	gen.buffer_length = 0.2
	_audio.stream = gen
	_audio.volume_db = -16.0
	add_child(_audio)
	_audio.play()
	_playback = _audio.get_stream_playback() as AudioStreamGeneratorPlayback


func _fill_audio() -> void:
	if _playback == null:
		return
	var frames := _playback.get_frames_available()
	if frames <= 0:
		return
	var gain: float = 0.16 * stage.storm + 0.10 * stage.rain + 0.045 * stage.snow
	var smoothing: float = 0.86 - 0.12 * stage.snow
	for i in range(frames):
		var noise := randf() * 2.0 - 1.0
		_last_noise = _last_noise * smoothing + noise * (1.0 - smoothing)
		var v: float = _last_noise * gain
		_playback.push_frame(Vector2(v, v))
