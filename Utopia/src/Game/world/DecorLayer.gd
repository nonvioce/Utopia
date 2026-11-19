extends Node2D
## 采集物装饰层:用单个 CanvasItem 批量绘制,替代每格一个 Sprite2D。
## 共享 WorldView 的 `_decor` 字典(格 → 方块 ID);只读,不修改。
## 绘制时按当前相机可见矩形裁剪,只画屏幕附近的采集物。

const MARGIN_PX := 48.0

var items: Dictionary = {}
var _atlas: Texture2D
var _normal: Texture2D
var _mat: ShaderMaterial
var _last_transform := Transform2D()
var _dirty := true
var _wind := 0.0


func setup(shared_items: Dictionary, normal_atlas: Texture2D = null) -> void:
	items = shared_items
	texture_filter = CanvasItem.TEXTURE_FILTER_NEAREST
	_atlas = GatherableCatalog.atlas_texture()
	_mat = ShaderMaterial.new()
	_mat.shader = load("res://shaders/decor.gdshader")
	set_normal_atlas(normal_atlas)
	material = _mat
	set_process(true)


## 法线图集可能比装饰图集晚就绪(启动期生成),两处都可调用。
func set_normal_atlas(tex: Texture2D) -> void:
	if tex == null or _mat == null:
		return
	_normal = tex
	_mat.set_shader_parameter("normal_atlas", tex)
	queue_redraw()


func invalidate() -> void:
	_dirty = true


## 风摆强度(0..1),由 WeatherStage 经 WorldView 推送。
func set_wind(w: float) -> void:
	_wind = clampf(w, 0.0, 1.0)
	if _mat != null:
		_mat.set_shader_parameter("wind", _wind)


func _process(_delta: float) -> void:
	# 相机移动/缩放后重绘;装饰本身变化由 invalidate() 触发。
	var ct := get_viewport().get_canvas_transform()
	if ct != _last_transform:
		_last_transform = ct
		_dirty = true
	if _dirty:
		_dirty = false
		queue_redraw()


func _draw() -> void:
	if _atlas == null:
		_atlas = GatherableCatalog.atlas_texture()
	if _atlas == null or items.is_empty():
		return
	var inv := get_viewport().get_canvas_transform().affine_inverse()
	var size: Vector2 = get_viewport_rect().size
	var top_left: Vector2 = inv * Vector2.ZERO
	var bottom_right: Vector2 = inv * size
	var view_rect := Rect2(top_left, bottom_right - top_left).grow(MARGIN_PX)
	for cell in items.keys():
		var block := int(items[cell])
		var entry := GatherableCatalog.info(block)
		if entry.is_empty():
			continue
		var rect_values: Array = entry.get("rect", [])
		if rect_values.size() != 4:
			continue
		var src := Rect2(float(rect_values[0]), float(rect_values[1]),
			float(rect_values[2]), float(rect_values[3]))
		var offset := Vector2(float(entry.get("ox", 0.0)), float(entry.get("oy", 0.0)))
		# 底部中心锚定:树干/作物根部落在格底,树冠向上覆盖相邻格(与旧 Sprite2D 版一致)。
		var pos := Vector2(
			PresentationMath.cell_to_pixel(cell.x) + 8.0 - src.size.x * 0.5 + offset.x,
			PresentationMath.cell_to_pixel(cell.y) + 16.0 - src.size.y + offset.y)
		if not view_rect.intersects(Rect2(pos, src.size)):
			continue
		# draw_primitive 才能把**图集空间 UV** 交给 shader,从而采样法线图集。
		var atlas_size: Vector2 = _atlas.get_size()
		var uv0 := src.position / atlas_size
		var uv1 := src.end / atlas_size
		var pts := PackedVector2Array([
			pos,
			pos + Vector2(src.size.x, 0.0),
			pos + src.size,
			pos + Vector2(0.0, src.size.y),
		])
		var uvs := PackedVector2Array([
			uv0, Vector2(uv1.x, uv0.y), uv1, Vector2(uv0.x, uv1.y),
		])
		var tint := GatherableCatalog.tint(block)
		# 顶点色 alpha 给 shader 当风摆权重:顶部 1、根部 0(位置顺序见 pts)。
		var top := Color(tint.r, tint.g, tint.b, 1.0)
		var bottom := Color(tint.r, tint.g, tint.b, 0.0)
		draw_primitive(pts, PackedColorArray([top, top, bottom, bottom]), uvs, _atlas)
