extends Node
## 阳光/月光体积光束:程序化放射束,按太阳高度角、天气与雾浓度淡入淡出。
## 只画在世界层(CanvasLayer 3),HUD(4) 不受影响。

var bridge = null
var stage = null
var _layer: CanvasLayer
var _rect: ColorRect
var _mat: ShaderMaterial
var _intensity := 0.0
var _sun_energy := 0.0
var _sun_color := Color(1, 0.95, 0.82)
var _azimuth := 0.0
var _enabled := true
var _rc = null
var _black_tex: Texture2D
var _occ_img: Image = null
var _occ_tex: ImageTexture = null
var _last_occ_data := PackedByteArray()


func setup(b, s) -> void:
	bridge = b
	stage = s
	_layer = CanvasLayer.new()
	_layer.name = "LightShaftLayer"
	_layer.layer = 3
	add_child(_layer)
	_rect = ColorRect.new()
	_rect.name = "LightShafts"
	_rect.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_rect.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	_mat = ShaderMaterial.new()
	_mat.shader = load("res://shaders/light_shafts.gdshader")
	var black := Image.create_empty(1, 1, false, Image.FORMAT_RGBA8)
	black.fill(Color(0.0, 0.0, 0.0, 1.0))
	_black_tex = ImageTexture.create_from_image(black)
	_mat.set_shader_parameter("occluder_tex", _black_tex)
	_mat.set_shader_parameter("use_occluder", 0.0)
	_rect.material = _mat
	_layer.add_child(_rect)
	set_process(true)


func set_enabled(enabled: bool) -> void:
	_enabled = enabled
	if _rect != null:
		_rect.visible = enabled


func _exit_tree() -> void:
	# 先解除对 RC 纹理的引用,避免 RcHost 释放 RID 后材质仍持有它。
	if _mat != null and _black_tex != null:
		_mat.set_shader_parameter("occluder_tex", _black_tex)
		_mat.set_shader_parameter("use_occluder", 0.0)


func _process(delta: float) -> void:
	if not _enabled or bridge == null or not bridge.is_ready() or stage == null:
		return
	var s = JSON.parse_string(bridge.get_sun_state_json(int(bridge.get_tick_count())))
	if s is Dictionary and not s.is_empty():
		_sun_energy = clampf(float(s.get("energy", 0.0)), 0.0, 1.5)
		_sun_color = Color(float(s.get("r", 1.0)), float(s.get("g", 0.95)), float(s.get("b", 0.82)))
		_azimuth = float(s.get("azimuth", 0.0))
	# 雨/雪/风暴都压低直射光;雪天云量高,云隙光不应穿透(云量只放大非雪天的光束)。
	var shaft_factor := PresentationMath.light_shaft_factor(
		stage.cloud, stage.rain, stage.snow, stage.storm)
	var target := clampf(_sun_energy * shaft_factor * 0.9, 0.0, 0.9)
	_intensity = lerpf(_intensity, target, 1.0 - exp(-delta / 1.8))
	var az := deg_to_rad(_azimuth)
	# 太阳在屏幕外上方:方位角决定光束从左边还是右边斜射。
	var sun_screen := Vector2(0.5 - sin(az) * 0.55, -0.22)
	_mat.set_shader_parameter("sun_screen", sun_screen)
	_mat.set_shader_parameter("beam_color", Vector3(_sun_color.r, _sun_color.g, _sun_color.b))
	_mat.set_shader_parameter("intensity", _intensity)
	_mat.set_shader_parameter("ray_count", (14.0 + 10.0 * stage.cloud) * (1.0 - stage.snow))
	# RC 就绪时用真实遮挡缓冲做光束;否则退回程序化光束。
	if _rc == null:
		var parent := get_parent()
		if parent != null:
			_rc = parent.get_node_or_null("RcLighting")
	var use_occ := 0.0
	if _rc != null and _rc.light_ready and _rc.host != null and _update_occluder_texture(_rc.host):
		use_occ = 1.0
		_mat.set_shader_parameter("occluder_tex", _occ_tex)
		_mat.set_shader_parameter("light_size", _rc.light_size)
		_mat.set_shader_parameter("light_origin", _rc.light_origin_cell)
		_mat.set_shader_parameter("cells_on_screen", _rc.light_cells_on_screen)
	else:
		_mat.set_shader_parameter("occluder_tex", _black_tex)
	_mat.set_shader_parameter("use_occluder", use_occ)


## RC 的遮挡缓冲是 0/1 单通道;转成普通 RGBA ImageTexture 供 shader 采样,
## 避免与 RcHost 的 Texture2DRD 共享 RID 造成生命周期竞争。
func _update_occluder_texture(host) -> bool:
	var w: int = int(host.width)
	var h: int = int(host.height)
	var data: PackedByteArray = host.last_occluder_cpu
	if w <= 0 or h <= 0 or data.size() != w * h:
		return false
	if _occ_tex != null and data == _last_occ_data:
		return true
	_last_occ_data = data
	var rgba := PackedByteArray()
	rgba.resize(w * h * 4)
	for i in range(w * h):
		var v := 255 if data[i] > 0 else 0
		rgba[i * 4] = v
		rgba[i * 4 + 1] = v
		rgba[i * 4 + 2] = v
		rgba[i * 4 + 3] = 255
	var img := Image.create_from_data(w, h, false, Image.FORMAT_RGBA8, rgba)
	if _occ_tex == null:
		_occ_img = img
		_occ_tex = ImageTexture.create_from_image(img)
	else:
		_occ_img = img
		_occ_tex.update(img)
	return true
