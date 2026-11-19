extends Node
## 世界色彩分级(表现层):动态调色 + 暗角 + 提亮/提饱和。
## 放在独立 CanvasLayer(layer=2):光图(1)已乘完、天气(3)/HUD(4)尚未画,
## 所以只处理游戏世界,存档/背包等 UI 不受影响。
## 目标值随昼夜相位与天气平滑过渡;参数改这里即可。

const BRIGHTNESS := 1.15
const CONTRAST := 1.06
const SATURATION := 1.45

var bridge = null
var _material: ShaderMaterial
var _layer: CanvasLayer
var _enabled := true
var _cur := {
	"brightness": BRIGHTNESS, "contrast": CONTRAST, "saturation": SATURATION,
	"tint": Vector3(1, 1, 1), "lift": Vector3(0, 0, 0), "vignette": 0.16,
}
var _tint := Vector3(1, 1, 1)
var _lift := Vector3(0, 0, 0)
var _vignette := 0.16


func setup(b = null) -> void:
	bridge = b
	_material = null
	var layer := CanvasLayer.new()
	layer.name = "ColorGradeLayer"
	layer.layer = 2
	add_child(layer)
	_layer = layer

	# 2D 里采样屏幕纹理需要先复制后台缓冲(BackBufferCopy 放在同一层、次序在前)。
	var copy := BackBufferCopy.new()
	copy.name = "Copy"
	copy.copy_mode = BackBufferCopy.COPY_MODE_VIEWPORT
	layer.add_child(copy)

	var rect := ColorRect.new()
	rect.name = "Grade"
	rect.mouse_filter = Control.MOUSE_FILTER_IGNORE
	rect.set_anchors_preset(Control.PRESET_FULL_RECT)
	_material = ShaderMaterial.new()
	_material.shader = load("res://shaders/color_grade.gdshader")
	_material.set_shader_parameter("brightness", BRIGHTNESS)
	_material.set_shader_parameter("contrast", CONTRAST)
	_material.set_shader_parameter("saturation", SATURATION)
	rect.material = _material
	layer.add_child(rect)
	set_process(true)


func set_enabled(enabled: bool) -> void:
	_enabled = enabled
	if _layer != null:
		_layer.visible = enabled


func _process(delta: float) -> void:
	if _material == null or not _enabled:
		return
	var phase := 1
	var weather := 0
	if bridge != null and bridge.is_ready():
		phase = _phase()
		weather = int(bridge.get_weather())
	var target := _targets(phase, weather)
	var k := 1.0 - exp(-delta / 2.0)
	_cur["brightness"] = lerpf(float(_cur["brightness"]), float(target["brightness"]), k)
	_cur["contrast"] = lerpf(float(_cur["contrast"]), float(target["contrast"]), k)
	_cur["saturation"] = lerpf(float(_cur["saturation"]), float(target["saturation"]), k)
	_tint = _tint.lerp(target["tint"], k)
	_lift = _lift.lerp(target["lift"], k)
	_vignette = lerpf(_vignette, float(target["vignette"]), k)
	_material.set_shader_parameter("brightness", float(_cur["brightness"]))
	_material.set_shader_parameter("contrast", float(_cur["contrast"]))
	_material.set_shader_parameter("saturation", float(_cur["saturation"]))
	_material.set_shader_parameter("tint", _tint)
	_material.set_shader_parameter("lift", _lift)
	_material.set_shader_parameter("vignette_strength", _vignette)


func _phase() -> int:
	var tod := int(bridge.get_tick_count()) % 9000
	if tod < 1500:
		return 0
	if tod < 5250:
		return 1
	if tod < 6000:
		return 2
	return 3


func _targets(phase: int, weather: int) -> Dictionary:
	var bright := BRIGHTNESS
	var contrast := CONTRAST
	var sat := SATURATION
	var tint := Vector3(1.0, 1.0, 1.0)
	var lift := Vector3(0.0, 0.0, 0.0)
	var vig := 0.16
	match phase:
		0:
			tint = Vector3(1.06, 0.98, 0.92)
			lift = Vector3(0.01, 0.0, 0.0)
			vig = 0.18
		2:
			tint = Vector3(1.10, 0.94, 0.82)
			lift = Vector3(0.02, 0.0, 0.0)
			vig = 0.20
		3:
			tint = Vector3(0.86, 0.92, 1.10)
			lift = Vector3(0.0, 0.0, 0.02)
			sat = 1.25
			bright = 1.10
			vig = 0.24
	match weather:
		1:
			tint = tint * Vector3(0.94, 0.99, 1.05)
			sat = minf(sat, 1.30)
			contrast = 1.04
			bright = minf(bright, 1.08)
			vig = maxf(vig, 0.18)
		2:
			tint = tint * Vector3(1.04, 1.06, 1.10)
			sat = minf(sat, 1.18)
			contrast = 0.98
			bright = 1.06
		3:
			tint = tint * Vector3(0.88, 0.93, 1.02)
			sat = 1.05
			contrast = 1.12
			bright = 0.95
			vig = 0.30
	return {"brightness": bright, "contrast": contrast, "saturation": sat,
		"tint": tint, "lift": lift, "vignette": vig}
