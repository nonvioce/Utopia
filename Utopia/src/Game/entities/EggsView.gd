extends Node2D
## 蛋视图(M2):读取 BreedCore 蛋记录,绘制蛋与孵化进度环。

var bridge
var _eggs: Array = []
var _poll := 0.0
var _world_version := -1


func initialize(b) -> void:
	bridge = b
	z_index = -4
	_poll = 0.0


func _process(delta: float) -> void:
	if bridge == null or not bridge.is_ready():
		return
	var version: int = bridge.get_world_version()
	if version != _world_version:
		_world_version = version
		_eggs.clear()
	_poll -= delta
	if _poll <= 0.0:
		_poll = 0.5
		var parsed = JSON.parse_string(bridge.get_eggs_json())
		_eggs = parsed if parsed is Array else []
		queue_redraw()


func _draw() -> void:
	var tick := 0
	if bridge != null and bridge.is_ready():
		tick = int(bridge.get_tick_count())
	for egg in _eggs:
		var cell := Vector2i(int(egg.get("x", 0)), int(egg.get("y", 0)))
		var center := PresentationMath.cell_center(cell) + Vector2(0, 4)
		# 蛋本体
		draw_circle(center, 4.0, Color(0.96, 0.93, 0.85))
		draw_arc(center, 4.0, 0.0, TAU, 16, Color(0.35, 0.28, 0.2), 1.0)
		draw_circle(center + Vector2(-1.5, -1.0), 0.9, Color(0.75, 0.62, 0.45))
		draw_circle(center + Vector2(1.5, 0.8), 0.8, Color(0.75, 0.62, 0.45))
		# 孵化进度:剩余时间按半个游戏日归一(无法从记录得到起始,展示呼吸光)
		var due := int(egg.get("due", 0))
		var remain := maxi(0, due - tick)
		var pulse := 0.5 + 0.5 * sin(float(tick) * 0.15)
		draw_arc(center, 6.0, -PI * 0.5, -PI * 0.5 + TAU * (pulse * 0.6 + 0.2),
			20, Color(1.0, 0.85, 0.35, 0.8), 1.2)
		if remain <= 600:
			draw_arc(center, 7.0, 0.0, TAU, 20, Color(1.0, 1.0, 0.6, 0.7), 1.0)
