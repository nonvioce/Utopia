extends Node2D
## 作物视图(M2):轮询 SimHost 地块表,按作物图集绘制生长阶段。
## 地块/作物状态只读;逻辑结果仍由模拟层事件回传。

var bridge
var _atlas: Texture2D
var _meta: Dictionary = {}
var _sprites: Dictionary = {}
var _poll := 0.0
var _world_version := -1


func initialize(b) -> void:
	bridge = b
	z_index = -5
	y_sort_enabled = true
	_atlas = AssetManager.texture(AssetKeys.CROP_ATLAS)
	_meta = CatalogBase.entries(AssetKeys.CROP_META)


func _process(delta: float) -> void:
	if bridge == null or not bridge.is_ready():
		return
	var version: int = bridge.get_world_version()
	if version != _world_version:
		_world_version = version
		_clear()
	_poll -= delta
	if _poll <= 0.0:
		_poll = 0.25
		_refresh()


func _clear() -> void:
	for sprite in _sprites.values():
		sprite.queue_free()
	_sprites.clear()


func _refresh() -> void:
	var parsed = JSON.parse_string(bridge.get_plots_json())
	if not (parsed is Array):
		return
	var present := {}
	for plot in parsed:
		var plot_id := int(plot.get("id", 0))
		var crop := int(plot.get("crop", 0))
		if plot_id == 0 or crop == 0:
			continue
		var entry: Dictionary = _meta.get(str(crop), {})
		if entry.is_empty():
			continue
		var frames: Array = entry.get("frames", [])
		if frames.is_empty():
			continue
		# Crops.png 每行前 2 帧是“种子袋/告示牌”图标(用于种子物品图标),
		# 不是生长阶段;种植后从第 3 帧(幼苗)开始显示。
		var visual_frames: Array = frames.slice(2) if frames.size() == 7 else frames
		if visual_frames.is_empty():
			continue
		present[plot_id] = true
		if not _sprites.has(plot_id):
			var sprite := Sprite2D.new()
			sprite.texture = _atlas
			sprite.centered = false
			sprite.texture_filter = CanvasItem.TEXTURE_FILTER_NEAREST
			sprite.region_enabled = true
			add_child(sprite)
			_sprites[plot_id] = sprite
		var spr: Sprite2D = _sprites[plot_id]
		var growth := float(plot.get("growth", 0)) / 65536.0
		var stage := int(plot.get("stage", 0))
		var mature := bool(plot.get("mature", false))
		var frame_index := 0
		if visual_frames.size() > 1:
			frame_index = clampi(floori(growth * float(visual_frames.size())), 0, visual_frames.size() - 1)
			if mature:
				frame_index = visual_frames.size() - 1
		else:
			var scale := 0.65 + 0.35 * clampf(growth, 0.0, 1.0)
			spr.scale = Vector2(scale, scale)
		var rect: Array = visual_frames[frame_index]
		var w := int(rect[2])
		var h := int(rect[3])
		spr.region_rect = Rect2(int(rect[0]), int(rect[1]), w, h)
		var cell := Vector2i(int(plot.get("x", 0)), int(plot.get("y", 0)))
		spr.position = Vector2(
			PresentationMath.cell_to_pixel(cell.x) + PresentationMath.CELL_SIZE * 0.5 - w * 0.5,
			PresentationMath.cell_to_pixel(cell.y) + PresentationMath.CELL_SIZE - h)
		var pest := float(plot.get("pest", 0)) / 65536.0
		spr.modulate = Color(1.0, 1.0 - pest * 0.25, 1.0 - pest * 0.35, 1.0)
		spr.visible = true

	for plot_id in _sprites.keys():
		if not present.has(plot_id):
			_sprites[plot_id].queue_free()
			_sprites.erase(plot_id)
