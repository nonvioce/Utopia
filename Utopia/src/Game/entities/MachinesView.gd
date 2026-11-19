extends Node2D
## 自动化视图(M3):机器方块/状态/网络连线。

var bridge
var _machines: Array = []
var _edges: Array = []
var _catalog: Dictionary = {}
var _font: Font
var _poll := 0.0
var _world_version := -1


func initialize(b) -> void:
	bridge = b
	z_index = -3
	_font = UiStyle.create_font()
	var catalog = JSON.parse_string(bridge.get_machine_catalog_json())
	if catalog is Array:
		for row in catalog:
			_catalog[int(row.get("handle", 0))] = row


func _process(delta: float) -> void:
	if bridge == null or not bridge.is_ready():
		return
	var version: int = bridge.get_world_version()
	if version != _world_version:
		_world_version = version
		_machines.clear()
		_edges.clear()
	_poll -= delta
	if _poll <= 0.0:
		_poll = 0.4
		var m = JSON.parse_string(bridge.get_machines_json())
		_machines = m if m is Array else []
		var e = JSON.parse_string(bridge.get_network_json())
		_edges = e if e is Array else []
		queue_redraw()


func _draw() -> void:
	# 网络连线
	for edge in _edges:
		var kind := int(edge.get("kind", 0))
		var color := Color(0.95, 0.78, 0.25, 0.5) if kind == 1 else (
			Color(0.65, 0.65, 0.7, 0.5) if kind == 2 else Color(0.35, 0.7, 1.0, 0.5))
		draw_line(PresentationMath.cell_center(Vector2i(int(edge["ax"]), int(edge["ay"]))),
			PresentationMath.cell_center(Vector2i(int(edge["bx"]), int(edge["by"]))), color, 1.5)

	for m in _machines:
		var ref := int(m.get("ref", 0))
		var info: Dictionary = _catalog.get(ref, {})
		var cat := int(info.get("category", 3))
		var state := int(m.get("state", 0))
		var center := PresentationMath.cell_center(Vector2i(int(m["x"]), int(m["y"])))
		var base := Color(0.35, 0.33, 0.3)
		match cat:
			1: base = Color(0.85, 0.7, 0.2)   # energy
			2: base = Color(0.55, 0.55, 0.58) # pipe
			3: base = Color(0.8, 0.45, 0.25)  # crafter
			4: base = Color(0.35, 0.75, 0.4)  # farm
			5: base = Color(0.8, 0.25, 0.3)   # spawner
			0: base = Color(0.45, 0.65, 0.95) # logic
		draw_rect(Rect2(center - Vector2(6, 6), Vector2(12, 12)), Color(0.05, 0.05, 0.07, 0.9))
		draw_rect(Rect2(center - Vector2(5, 5), Vector2(10, 10)), base)
		var state_color := Color(0.5, 0.5, 0.5)
		if state == 1: state_color = Color(0.4, 1.0, 0.4)
		elif state == 2: state_color = Color(1.0, 0.85, 0.25)
		elif state == 3: state_color = Color(1.0, 0.35, 0.25)
		draw_rect(Rect2(center - Vector2(5, 5), Vector2(10, 10)), state_color, false, 1.0)
		if bool(m.get("powered", false)):
			draw_circle(center + Vector2(5, -6), 1.5, Color(1.0, 0.95, 0.5))
		draw_string(_font, center + Vector2(-14, -9),
			GameText.machine_name(bridge, ref), HORIZONTAL_ALIGNMENT_CENTER, 28, 8,
			Color(0.9, 0.88, 0.8, 0.9))
