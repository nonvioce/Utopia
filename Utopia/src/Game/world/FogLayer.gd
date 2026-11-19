extends Node
## 分层全屏雾:密度 = 节气湿度 + 天气 + 时段;只影响世界层(CanvasLayer 3)。
## 开关由 MainCore 的 render_fog 控制。

var bridge = null
var stage = null
var _layer: CanvasLayer
var _rect: ColorRect
var _mat: ShaderMaterial
var _density := 0.0
var _cal_timer := 0.0
var _term_hum := 0.55
var _enabled := true


func setup(b, s) -> void:
	bridge = b
	stage = s
	_layer = CanvasLayer.new()
	_layer.name = "FogLayer"
	_layer.layer = 3
	add_child(_layer)
	_rect = ColorRect.new()
	_rect.name = "Fog"
	_rect.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_rect.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	_mat = ShaderMaterial.new()
	_mat.shader = load("res://shaders/fog.gdshader")
	_rect.material = _mat
	_layer.add_child(_rect)
	set_process(true)


func set_enabled(enabled: bool) -> void:
	_enabled = enabled
	if _rect != null:
		_rect.visible = enabled


func _process(delta: float) -> void:
	if not _enabled or bridge == null or not bridge.is_ready() or stage == null:
		return
	_cal_timer -= delta
	if _cal_timer <= 0.0:
		_cal_timer = 0.5
		var cal = JSON.parse_string(bridge.get_calendar_json())
		if cal is Dictionary:
			_term_hum = clampf(float(cal.get("term_hum", 0.55)), 0.0, 1.0)

	var ph: int = stage.phase()
	var time_factor := 0.55
	match ph:
		0: time_factor = 1.55   # 黎明:最浓
		1: time_factor = 0.38   # 白天:最淡
		2: time_factor = 0.95   # 黄昏
		3: time_factor = 1.20   # 夜晚

	# 雾只由湿度 + 雨/风暴驱动;雪不额外加雾(雪天由粒子与积雪表现)。
	var target := 0.06 + 0.18 * _term_hum
	target += 0.18 * stage.rain + 0.30 * stage.storm
	target *= time_factor
	target = clampf(target, 0.0, 0.55)
	_density = lerpf(_density, target, 1.0 - exp(-delta / 2.5))
	_mat.set_shader_parameter("density", _density)
	_mat.set_shader_parameter("wind", Vector2(0.010 + 0.020 * stage.wind, 0.004 * stage.wind))
	_mat.set_shader_parameter("fog_color", _fog_color(ph))
	# 世界锚定:用相机变换把屏幕 UV 映射到世界像素,雾随世界滚动而不是跟着玩家屏幕走。
	var inv := get_viewport().get_canvas_transform().affine_inverse()
	var vp := get_viewport().get_visible_rect().size
	var top_left: Vector2 = inv * Vector2.ZERO
	var bottom_right: Vector2 = inv * vp
	_mat.set_shader_parameter("world_origin", top_left)
	_mat.set_shader_parameter("world_size", bottom_right - top_left)


func _fog_color(ph: int) -> Color:
	var c := Color(0.62, 0.70, 0.80)
	match ph:
		0: c = Color(0.80, 0.82, 0.90)
		1: c = Color(0.74, 0.82, 0.92)
		2: c = Color(0.84, 0.75, 0.70)
		3: c = Color(0.62, 0.70, 0.88)
	if stage.storm > 0.2:
		c = c.lerp(Color(0.42, 0.47, 0.55), stage.storm * 0.7)
	elif stage.rain > 0.2:
		c = c.lerp(Color(0.55, 0.62, 0.70), stage.rain * 0.4)
	elif stage.snow > 0.2:
		# 雪不加密度,只把残余湿雾调成冷白,避免"雪天蓝雾"。
		c = c.lerp(Color(0.86, 0.90, 0.95), stage.snow * 0.35)
	return c
