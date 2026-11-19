extends Node2D
## 昼夜光照(模仿 Don't Starve 的"环境色 + 径向火光"):
## - CanvasModulate 负责全局环境色:黎明偏蓝、白天中性、黄昏暖橙、夜晚近黑。
## - PointLight2D 负责篝火/逻辑灯的暖色径向光,带轻微闪烁;夜里光源外只剩很暗的环境。
## - HUD 在独立 CanvasLayer,不受 CanvasModulate 影响。
##
## Don't Starve 的光源参数语义(radius/intensity/falloff/colour)对应到这里:
## radius = texture_scale(格), intensity = energy, falloff = 光照贴图 alpha 曲线,
## colour = light.color。篝火是暖橙,逻辑灯是冷蓝。

const TICKS_PER_DAY := 9000
const CAMPFIRE_BLOCK := 6
const TORCH_BLOCK := 85
const LIGHT_SCAN_MIN := 16
const LIGHT_SCAN_MARGIN := 4
const LIGHT_SCAN_MAX := 48
const LIGHT_SCAN_INTERVAL := 0.5
const CAMPFIRE_RADIUS_CELLS := 7.0
const CAMPFIRE_ENERGY := 1.45
const TORCH_RADIUS_CELLS := 3.5
const TORCH_ENERGY := 1.0
const LAMP_RADIUS_CELLS := 4.5
const LAMP_ENERGY := 1.0
const PLAYER_RADIUS_CELLS := 2.4
const PLAYER_ENERGY := 0.22

const CAMPFIRE_COLOR := Color(1.0, 0.72, 0.38)
const LAMP_COLOR := Color(0.55, 0.8, 1.0)
const PLAYER_COLOR := Color(0.55, 0.68, 1.0)

var bridge
var sun_shading := true
var _modulate: CanvasModulate
var _light_texture: Texture2D
var _lights: Dictionary = {}        # Vector2i -> PointLight2D
var _player_light: PointLight2D
var _lamp_ref := 0
var _scan_timer := 0.0
var _flicker_t := 0.0
var _ambient_keys: Array = []


func initialize(b) -> void:
	bridge = b
	process_priority = 10
	_ambient_keys = [
		[0, Color(0.62, 0.70, 0.88)],       # 黎明:冷蓝(保留可读性)
		[1500, Color(1.0, 1.0, 1.0)],       # 白天:中性
		[5250, Color(1.0, 0.80, 0.58)],     # 黄昏:暖橙
		[6000, Color(0.16, 0.17, 0.26)],    # 入夜
		[6375, Color(0.075, 0.085, 0.15)],  # 深夜
		[8250, Color(0.075, 0.085, 0.15)],  # 黎明前
		[9000, Color(0.62, 0.70, 0.88)],    # 下一次黎明
	]
	_light_texture = _make_light_texture()
	_modulate = CanvasModulate.new()
	_modulate.name = "Ambient"
	add_child(_modulate)
	_lamp_ref = int(bridge.machine_id("machine:logic_lamp"))
	_player_light = _make_light("PlayerLight", PLAYER_COLOR, PLAYER_ENERGY, PLAYER_RADIUS_CELLS)
	_update_ambient()
	_update_player_light()


func _process(delta: float) -> void:
	if bridge == null or not bridge.is_ready():
		return
	_flicker_t += delta
	_update_ambient()
	_update_player_light()
	_scan_timer -= delta
	if _scan_timer <= 0.0:
		_scan_timer = LIGHT_SCAN_INTERVAL
		_scan_lights()
	_animate_lights()


func _update_ambient() -> void:
	var tod := int(bridge.get_tick_count()) % TICKS_PER_DAY
	var c := _ambient_at(tod)
	# 有方向光时,昼夜主要由 DirectionalLight2D 承担:环境只留低强度冷暖底光,
	# 避免和太阳双重压暗(技术设计 12 §8.2)。
	if sun_shading:
		c = Color(c.r * 0.55 + 0.100, c.g * 0.55 + 0.105, c.b * 0.55 + 0.135, 1.0)
	# 天气压暗:雨/雪略暗,风暴更暗并偏冷。
	var weather := int(bridge.get_weather())
	if weather != 0:
		var k := 0.78 if weather == 3 else 0.90
		c = Color(c.r * k, c.g * k, minf(1.0, c.b * k + 0.03), 1.0)
	_modulate.color = c


func _ambient_at(tod: int) -> Color:
	for i in range(_ambient_keys.size() - 1):
		var a: Array = _ambient_keys[i]
		var b: Array = _ambient_keys[i + 1]
		if tod >= int(a[0]) and tod < int(b[0]):
			var t := float(tod - int(a[0])) / float(int(b[0]) - int(a[0]))
			t = t * t * (3.0 - 2.0 * t)  # smoothstep
			var ca: Color = a[1]
			var cb: Color = b[1]
			return ca.lerp(cb, t)
	return _ambient_keys[0][1]


func _light_factor() -> float:
	# 环境越暗,光源越明显;白天几乎不额外加光。
	var c := _modulate.color
	var luma := 0.299 * c.r + 0.587 * c.g + 0.114 * c.b
	return clampf((1.0 - luma) * 1.15, 0.0, 1.0)


## 扫描半径必须盖住整个可见矩形:相机最远 zoom=1.5 时 1280 宽可见约 53 格。
func _scan_radius_cells() -> int:
	var cam := get_viewport().get_camera_2d()
	var zoom := 1.0
	if cam != null:
		zoom = maxf(minf(cam.zoom.x, cam.zoom.y), 0.01)
	var vp := get_viewport().get_visible_rect().size
	var half := int(ceil(vp.x / (zoom * 16.0) * 0.5))
	return clampi(half + LIGHT_SCAN_MARGIN, LIGHT_SCAN_MIN, LIGHT_SCAN_MAX)


func _scan_lights() -> void:
	var p: Vector2i = bridge.get_player_cell()
	var radius := _scan_radius_cells()
	var seen := {}

	for dy in range(-radius, radius + 1):
		for dx in range(-radius, radius + 1):
			var c := Vector2i(p.x + dx, p.y + dy)
			var block := int(bridge.get_block(c.x, c.y))
			if block == CAMPFIRE_BLOCK:
				_ensure_light(c, "campfire", CAMPFIRE_COLOR, CAMPFIRE_ENERGY, CAMPFIRE_RADIUS_CELLS)
				seen[c] = true
			elif block == TORCH_BLOCK:
				_ensure_light(c, "torch", CAMPFIRE_COLOR, TORCH_ENERGY, TORCH_RADIUS_CELLS)
				seen[c] = true

	if _lamp_ref != 0:
		var rows = JSON.parse_string(bridge.get_machines_near_json(p.x, p.y, radius))
		if rows is Array:
			for row in rows:
				if int(row.get("ref", 0)) != _lamp_ref:
					continue
				if not bool(row.get("logic", false)):
					continue
				var c := Vector2i(int(row["x"]), int(row["y"]))
				_ensure_light(c, "lamp", LAMP_COLOR, LAMP_ENERGY, LAMP_RADIUS_CELLS)
				seen[c] = true

	for c in _lights.keys():
		if not seen.has(c):
			_lights[c].queue_free()
			_lights.erase(c)


func _ensure_light(cell: Vector2i, kind: String, color: Color, energy: float, radius_cells: float) -> void:
	if _lights.has(cell):
		var existing: PointLight2D = _lights[cell]
		existing.color = color
		existing.set_meta("base_energy", energy)
		existing.set_meta("radius", radius_cells)
		return
	var light := _make_light("%s_%d_%d" % [kind, cell.x, cell.y], color, energy, radius_cells)
	light.position = Vector2(cell.x * 16 + 8, cell.y * 16 + 8)
	light.set_meta("base_energy", energy)
	light.set_meta("radius", radius_cells)
	light.set_meta("phase", float((cell.x * 7 + cell.y * 13) % 100) * 0.17)
	_lights[cell] = light


func _update_player_light() -> void:
	var p: Vector2i = bridge.get_player_cell()
	_player_light.position = Vector2(p.x * 16 + 8, p.y * 16 + 8)
	var e := PLAYER_ENERGY * _light_factor()
	_player_light.energy = e
	_player_light.enabled = e > 0.01


## 供 SmokeFx 复用的光源格快照(篝火/火把/逻辑灯;不含玩家随身光)。
func light_sources() -> Array:
	var out: Array = []
	for c in _lights.keys():
		var light: PointLight2D = _lights[c]
		if is_instance_valid(light) and light.enabled:
			out.append({"cell": c})
	return out


func _animate_lights() -> void:
	var factor := _light_factor()
	for c in _lights:
		var light: PointLight2D = _lights[c]
		var base := float(light.get_meta("base_energy", 1.0)) * factor
		var phase := float(light.get_meta("phase", 0.0))
		# 双频闪烁:低频呼吸 + 高频小火苗抖动。
		var flick := 0.90 + 0.08 * sin(_flicker_t * 7.0 + phase) \
			+ 0.03 * sin(_flicker_t * 17.0 + phase * 3.0)
		light.energy = maxf(0.0, base * flick)
		light.enabled = light.energy > 0.01


func _make_light(light_name: String, color: Color, energy: float, radius_cells: float) -> PointLight2D:
	var light := PointLight2D.new()
	light.name = light_name
	light.texture = _light_texture
	light.texture_filter = CanvasItem.TEXTURE_FILTER_LINEAR
	light.texture_scale = radius_cells * 16.0 / 32.0
	light.color = color
	light.energy = energy
	light.blend_mode = Light2D.BLEND_MODE_ADD
	light.shadow_enabled = false
	light.enabled = true
	add_child(light)
	return light


func _make_light_texture() -> Texture2D:
	# 64×64 径向灰度:中心 1、边缘 0,alpha 指数衰减模拟 falloff。
	var size := 64
	var img := Image.create_empty(size, size, false, Image.FORMAT_RGBA8)
	var center := Vector2(size * 0.5, size * 0.5)
	var max_d := size * 0.5
	for y in range(size):
		for x in range(size):
			var d := Vector2(x + 0.5, y + 0.5).distance_to(center) / max_d
			var a := clampf(1.0 - d, 0.0, 1.0)
			a = pow(a, 1.6)
			img.set_pixel(x, y, Color(1.0, 1.0, 1.0, a))
	return ImageTexture.create_from_image(img)
