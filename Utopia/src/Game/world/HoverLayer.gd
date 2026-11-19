extends Node2D
## 悬停格高亮覆盖层(零资产,07 §7.5/ADR-0011 修订)。

var _cell := Vector2i.ZERO
var _visible := false
var _valid := true
var _mode := 0


func set_mode(mode: int) -> void:
	_mode = mode
	queue_redraw()


func set_cell(cell: Vector2i, valid: bool) -> void:
	var changed := (not _visible) or cell != _cell or valid != _valid
	_cell = cell
	_valid = valid
	_visible = true
	if changed:
		queue_redraw()


func hide_highlight() -> void:
	_visible = false
	queue_redraw()


func _draw() -> void:
	if not _visible:
		return
	var rect := Rect2(_cell.x * PresentationMath.CELL_SIZE, _cell.y * PresentationMath.CELL_SIZE,
		PresentationMath.CELL_SIZE, PresentationMath.CELL_SIZE)
	var fill: Color
	var border: Color
	if not _valid:
		fill = Color(1.0, 0.25, 0.2, 0.16)
		border = Color(1.0, 0.35, 0.3, 0.85)
	elif _mode == 1:
		fill = Color(0.4, 1.0, 0.45, 0.16)
		border = Color(0.5, 1.0, 0.55, 0.9)
	elif _mode == 2:
		fill = Color(1.0, 0.65, 0.2, 0.16)
		border = Color(1.0, 0.7, 0.25, 0.9)
	elif _mode == 3:
		fill = Color(0.4, 0.65, 1.0, 0.16)
		border = Color(0.45, 0.7, 1.0, 0.9)
	else:
		fill = Color(1.0, 1.0, 1.0, 0.07)
		border = Color(1.0, 1.0, 1.0, 0.55)
	draw_rect(rect, fill)
	draw_rect(rect, border, false, 1.0)
