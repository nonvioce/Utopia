extends Node2D
## 雪地脚印:玩家移动时在上一格留下渐隐脚印;积雪越厚越明显。
## 只表现,不写存档。

const MAX_PRINTS := 64
const LIFE := 14.0

var bridge = null
var stage = null
var _prints: Array = []
var _last_cell := Vector2i(2147483647, 2147483647)
var _timer := 0.0
var _side := 1.0


func setup(b, s) -> void:
	bridge = b
	stage = s
	z_index = 4
	set_process(true)


func _process(delta: float) -> void:
	if bridge == null or not bridge.is_ready() or stage == null:
		return
	for i in range(_prints.size() - 1, -1, -1):
		var p: Dictionary = _prints[i]
		p["life"] = float(p["life"]) - delta
		if float(p["life"]) <= 0.0:
			_prints.remove_at(i)
	_timer -= delta
	if _timer > 0.0:
		queue_redraw()
		return
	_timer = 0.16
	var cell: Vector2i = bridge.get_player_cell()
	if cell != _last_cell and stage.snow_cover > 0.12:
		if _last_cell.x != 2147483647:
			_add_print(_last_cell)
		_last_cell = cell
	elif cell != _last_cell:
		_last_cell = cell
	queue_redraw()


func _add_print(cell: Vector2i) -> void:
	if _prints.size() >= MAX_PRINTS:
		_prints.remove_at(0)
	_side = -_side
	_prints.append({"pos": Vector2(cell.x * 16 + 8 + _side * 3.0, cell.y * 16 + 12),
		"life": LIFE, "max": LIFE, "side": _side})


func _draw() -> void:
	var cover: float = clampf(stage.snow_cover, 0.0, 1.0)
	if cover <= 0.05:
		return
	for p in _prints:
		var a := clampf(float(p["life"]) / float(p["max"]), 0.0, 1.0) * cover
		var pos: Vector2 = p["pos"]
		var c := Color(0.52, 0.58, 0.70, 0.30 * a)
		draw_circle(pos, 2.2, c)
		draw_circle(pos + Vector2(0, -2), 1.1, Color(0.62, 0.68, 0.78, 0.22 * a))
