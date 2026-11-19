extends Node2D
## 地面掉落物视图(M4):轮询 SimHost 地面物品,按物品图标绘制在格内。
## 拾取/消失由模拟层 TickEnd 处理;这里只读。

var bridge
var _items: Array = []
var _poll := 0.0
var _world_version := -1


func initialize(b) -> void:
	bridge = b
	z_index = -2
	texture_filter = CanvasItem.TEXTURE_FILTER_NEAREST


func _process(delta: float) -> void:
	if bridge == null or not bridge.is_ready():
		return
	var version: int = bridge.get_world_version()
	if version != _world_version:
		_world_version = version
		_items.clear()
	_poll -= delta
	if _poll <= 0.0:
		_poll = 0.15
		var parsed = JSON.parse_string(bridge.get_ground_items_json())
		_items = parsed if parsed is Array else []
		queue_redraw()


func _draw() -> void:
	for row in _items:
		var item := int(row.get("item", 0))
		if item <= 0:
			continue
		var icon := ItemIcons.icon_for(bridge, item)
		if icon.is_empty():
			continue
		var cell := Vector2i(int(row.get("x", 0)), int(row.get("y", 0)))
		var pos := Vector2(cell.x * 16.0, cell.y * 16.0)
		draw_texture_rect_region(icon["texture"], Rect2(pos, Vector2(16, 16)), icon["rect"])
