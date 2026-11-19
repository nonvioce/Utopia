extends Camera2D
## 相机:平滑跟随玩家 + 滚轮缩放(1.5–4×)。

var bridge
var _world_version := -1


func initialize(b) -> void:
	bridge = b
	position_smoothing_enabled = true
	position_smoothing_speed = 8.0
	zoom = Vector2(2.5, 2.5)
	make_current()
	_snap_to_player()


func _snap_to_player() -> void:
	if bridge == null or not bridge.is_ready():
		return
	var cell: Vector2i = bridge.get_player_cell()
	global_position = PresentationMath.cell_center(cell)
	reset_smoothing()


func _process(_delta: float) -> void:
	if bridge == null or not bridge.is_ready():
		return
	var version: int = bridge.get_world_version()
	if version != _world_version:
		_world_version = version
		_snap_to_player()
		return
	var cell: Vector2i = bridge.get_player_cell()
	global_position = PresentationMath.cell_center(cell)


func _unhandled_input(event: InputEvent) -> void:
	# 主菜单/暂停/加载期间不缩放世界(GUI 面板的滚轮不应漏到这里)。
	if bridge == null or not bridge.is_ready() or bridge.is_sim_paused():
		return
	var mb := event as InputEventMouseButton
	if mb == null or not mb.pressed:
		return
	var z := zoom.x
	if mb.button_index == MOUSE_BUTTON_WHEEL_UP:
		z = minf(4.0, z + 0.25)
	elif mb.button_index == MOUSE_BUTTON_WHEEL_DOWN:
		z = maxf(1.5, z - 0.25)
	else:
		return
	zoom = Vector2(z, z)
