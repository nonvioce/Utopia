extends Node
## 间接光总装(技术设计 12 §6/§7/§8):格空间光图 + 乘算合成 + 日月注入。
## 相机中心/太阳 tick/世界方块任一变化时:收集可见格 → 桥建三张缓冲 → GPU 级联;
## 合成层每帧更新,用光图乘到世界之上(静止时跳过 GPU dispatch)。

const RC_HOST := preload("res://src/Game/render/RcHost.gd")
const RC_GRID := preload("res://src/Game/render/LightGrid.gd")

const CELL_PX := 16.0
const LIGHT_W := 96
const LIGHT_H := 54

var bridge
var world
var camera
var chunk_cells := 32

var enabled := true
var strength := 1.0
var interval := 0          # 0 = 每帧;1 = 隔帧;2 = 每 3 帧
var host = null
## 供 LightShafts 采样遮挡:与 RcApply 完全同一套屏幕→光图映射。
var light_origin_cell := Vector2.ZERO
var light_cells_on_screen := Vector2(32.0, 18.0)
var light_size := Vector2(LIGHT_W, LIGHT_H)
var light_ready := false

var _layer: CanvasLayer
var _mat: ShaderMaterial
var _frame := 0
var _sun_tick := -1
var _last_center := Vector2i.ZERO   # 上次提交的光图中心(合成 origin 用)
var _has_center := false
var _submitted_sun_tick := -999
var _last_frame: Array = []
var _sun = null
var _handover_done := false
var _frames_seen := 0


func setup(b, w, cam, cells_per_chunk: int, sun_rig = null) -> void:
	bridge = b
	world = w
	camera = cam
	chunk_cells = maxi(cells_per_chunk, 1)
	_sun = sun_rig

	host = RC_HOST.new()
	host.name = "RcHost"
	add_child(host)
	host.setup(LIGHT_W, LIGHT_H)
	host.max_cells = 5.0
	# 诊断开关:与 --rc-view 一致,便于在同一条真实路径上看距离场/光图。
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--rc-view="):
			host.view_mode = arg.substr("--rc-view=".length())

	_layer = CanvasLayer.new()
	_layer.name = "LightLayer"
	_layer.layer = 1  # 必须在世界之后、调色(2)与 HUD(4)之前:同层靠插入顺序会闪黑
	add_child(_layer)

	var rect := ColorRect.new()
	rect.name = "LightApply"
	rect.mouse_filter = Control.MOUSE_FILTER_IGNORE
	rect.set_anchors_preset(Control.PRESET_FULL_RECT)
	_mat = ShaderMaterial.new()
	_mat.shader = load("res://shaders/light_apply.gdshader")
	_mat.set_shader_parameter("light_size", Vector2(LIGHT_W, LIGHT_H))
	# 进游戏前(_process 还没跑过)必须是不乘:否则采样未绑定的纹理可能整屏黑。
	_mat.set_shader_parameter("strength", 0.0)
	# 不在 setup 里绑 light_tex:此时 texture_rd_rid 还是空的,
	# 绑上去会让 Godot 每帧报 "version is null"。等 submits>=2 再绑。
	rect.material = _mat
	_layer.add_child(rect)


func _process(_delta: float) -> void:
	_watch_handover()
	if not enabled or bridge == null or not bridge.is_ready() or host == null:
		return
	# 主菜单/加载页没有区块:别提交半空的网格,也别把合成层打开。
	if world == null or world._chunks.is_empty():
		return
	_frame += 1
	_sync_sun()

	# 以**相机中心**取格:光图是中心对齐的,用玩家格会在相机平滑时错位。
	# 取整格给 collect,小数部分留给合成着色器,否则整片光会在格与格之间跳。
	var cc := _camera_center_cells()
	var center := Vector2i(floori(cc.x), floori(cc.y))
	var cells_now := _cells_on_screen()

	# 合成层每帧都按**当前**相机更新。隔帧/跳过提交时采样纹理仍是上次提交的,
	# 但屏幕随相机移动;origin 必须用当前中心减去**上次提交**的光图中心。
	var ready_now: bool = host.gpu_ready and host.submits >= 2 and _has_center
	if ready_now:
		light_origin_cell = cc - Vector2(_last_center)
		light_cells_on_screen = cells_now
		light_ready = true
		_mat.set_shader_parameter("light_tex", host.current_texture())
		_mat.set_shader_parameter("origin_cell", light_origin_cell)
		_mat.set_shader_parameter("cells_on_screen", cells_now)
		_mat.set_shader_parameter("strength", strength)
	else:
		light_ready = false
		_mat.set_shader_parameter("strength", 0.0)

	if interval > 0 and _frame % (interval + 1) != 0:
		return

	var gathered: Dictionary = RC_GRID.gather(world, center, LIGHT_W, LIGHT_H, chunk_cells)
	var frame: Array = bridge.build_light_frame(gathered["blocks"], LIGHT_W, LIGHT_H)
	# 相机中心、太阳 tick、世界方块三者都没变时,光图完全一样,不必再 dispatch。
	var dirty := not _has_center or center != _last_center \
		or _sun_tick != _submitted_sun_tick or _frame_differs(frame)
	# 前两帧必须提交,否则双缓冲没有完整结果可采。
	if not dirty and host.submits >= 2:
		return

	host.submit(frame[0], frame[1], frame[2])
	_last_center = center
	_has_center = true
	_submitted_sun_tick = _sun_tick
	_last_frame = frame


## 光输入缓冲是否变化(世界方块变了才会变;太阳在 uniform 里,不在这里)。
func _frame_differs(frame: Array) -> bool:
	if _last_frame.size() != 3:
		return true
	return frame[0] != _last_frame[0] or frame[1] != _last_frame[1] \
		or frame[2] != _last_frame[2]


## 原生方向光的阴影在 RC 开启时就被关掉了。如果 RC 一直没出图(RD 不可用、pipeline 创建失败),
## 必须把阴影还回去:否则玩家会同时失去 GI 和影子。
func _watch_handover() -> void:
	if _handover_done or bridge == null or not bridge.is_ready():
		return
	if world == null or world._chunks.is_empty():
		return
	_frames_seen += 1
	if host != null and host.gpu_ready and host.submits >= 2:
		_handover_done = true
		return
	if _frames_seen < 45:
		return
	_handover_done = true
	enabled = false
	if _mat != null:
		_mat.set_shader_parameter("strength", 0.0)
	if _sun != null:
		_sun.set_cast_shadows(true)
	push_warning("[RcLighting] RC 45 帧内未出图,已关闭合成层并恢复原生阴影")


## 相机中心在**连续格坐标**里的位置(带小数),用于消除光图游动。
func _camera_center_cells() -> Vector2:
	if camera == null:
		return Vector2(bridge.get_player_cell())
	return camera.get_screen_center_position() / CELL_PX


## 屏幕覆盖多少格:视口像素 / (缩放 × 16px)。
## 必须钳到光图尺寸以内:超宽窗口下覆盖格数会大于 96,采样 repeat_disable 会在两侧拉出竖条纹。
func _cells_on_screen() -> Vector2:
	var zoom := 1.0
	if camera != null:
		zoom = maxf(minf(camera.zoom.x, camera.zoom.y), 0.01)
	var vp := get_viewport().get_visible_rect().size
	var cells := vp / maxf(zoom * CELL_PX, 1.0)
	return Vector2(minf(cells.x, float(LIGHT_W)), minf(cells.y, float(LIGHT_H)))


## 太阳/天空只随 tick 变化,不必每帧解析 JSON。
func _sync_sun() -> void:
	var tick := int(bridge.get_tick_count())
	if tick == _sun_tick:
		return
	_sun_tick = tick

	var s = JSON.parse_string(bridge.get_sun_state_json(tick))
	if not (s is Dictionary) or s.is_empty():
		return

	# 与 DirectionalLight2D 同一套角度:节点旋转 = 方位角 + 90,发射方向 (-sin,cos)。
	# 太阳在发射方向的反侧,所以 sun_dir = (sin, -cos)。
	var az := deg_to_rad(float(s.get("azimuth", 0.0)) + 90.0)
	host.sun_dir = Vector2(sin(az), -cos(az))
	host.sun_color = Color(float(s.get("r", 1.0)), float(s.get("g", 1.0)), float(s.get("b", 1.0)))
	var weather_scale := 1.0
	if _sun != null and _sun.has_method("weather_energy_scale"):
		weather_scale = _sun.weather_energy_scale()
	host.sun_energy = float(s.get("energy", 0.0)) * 1.2 * weather_scale
	host.sun_cos = 0.5
	# 影子长度 ≈ 物体高度 / tan(太阳高度角)。像素画里树/墙的视觉高度约 2–3 格,
	# 基准取 2.5 格:早/晚钳到 5 格(只比物体略长),正午 1 格(很短)。
	var alt := absf(float(s.get("altitude", 70.0)))
	var tan_alt := tan(deg_to_rad(clampf(alt, 1.0, 89.0)))
	host.max_cells = clampf(2.5 / maxf(tan_alt, 0.35), 1.0, 5.0)
	# 区间合并后天空只计一次(旧版细级 + 粗级 = 1.5×);0.45 与旧版实得亮度对齐。
	host.sky_energy = 0.45
	host.sky_color = Color(0.55, 0.62, 0.78)
