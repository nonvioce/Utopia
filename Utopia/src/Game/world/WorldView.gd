extends "res://src/Game/world/WorldViewBase.gd"
## 拆分自 src/Game/WorldView.gd(叶子层);高层逻辑(调用下面各层的函数)。
func initialize(b) -> void:
	bridge = b
	process_priority = 0
	_shader = load("res://shaders/terrain.gdshader")
	_atlas = AssetManager.texture(AssetKeys.TERRAIN_ATLAS)
	for i in range(ATLAS_TILES):
		_rects.append(Vector4(float(i) / ATLAS_TILES, 0.0, 1.0 / ATLAS_TILES, 1.0))
	var catalog = JSON.parse_string(bridge.get_biome_catalog_json())
	if catalog is Array:
		for row in catalog:
			_biome_catalog[int(row.get("handle", 0))] = str(row.get("ground", "temperate"))
	var img := Image.create_empty(1, 1, false, Image.FORMAT_RGBA8)
	img.set_pixel(0, 0, Color.WHITE)
	_white = ImageTexture.create_from_image(img)
	_decor_layer = DECOR_LAYER_SCRIPT.new()
	_decor_layer.name = "DecorLayer"
	_decor_layer.z_index = -40
	add_child(_decor_layer)
	_decor_layer.setup(_decor)
	_decor_render = DECOR_RENDER_SCRIPT.new()
	_decor_render.name = "DecorRender"
	add_child(_decor_render)
	_decor_render.setup(bridge)
	_hover = HOVER_SCRIPT.new()
	_hover.name = "HoverHighlight"
	_hover.z_index = 10
	add_child(_hover)
	_reset_world()


func _reset_world() -> void:
	for view in _chunks.values():
		view["sprite"].queue_free()
		for occ in view.get("occluders", []):
			if is_instance_valid(occ):
				occ.queue_free()
	_chunks.clear()
	_dirty.clear()
	_decor.clear()
	if _decor_layer != null:
		_decor_layer.invalidate()
	if _decor_render != null:
		_decor_render.invalidate()
	_rescan = 0.0
	_ready_count = 0
	_last_rain = -1.0
	_last_center = Vector2i(2147483647, 2147483647)
	_loading_active = false
	_loading_queue.clear()


func set_mode(new_mode: int) -> void:
	mode = new_mode
	_hover.set_mode(new_mode)


func set_hover_cell(cell: Vector2i, valid: bool) -> void:
	_hover.set_cell(cell, valid)


func clear_hover() -> void:
	_hover.hide_highlight()


## 放置预览:数据来自 HUD 选中项,由 InputRouter 每帧推送。
func set_decor_preview(id: String, rotation: int, cell: Vector2i, valid: bool) -> void:
	if _decor_render != null:
		_decor_render.set_preview(id, rotation, cell, valid)


func clear_decor_preview() -> void:
	if _decor_render != null:
		_decor_render.clear_preview()


## 放置/拆除/读档后立即重查装饰,不必等下一次轮询。
func invalidate_decor() -> void:
	if _decor_render != null:
		_decor_render.invalidate()


func toggle_debug() -> void:
	_debug = not _debug
	_debug_redraw = 0.0
	queue_redraw()


func _process(delta: float) -> void:
	if bridge == null or not bridge.is_ready():
		return
	var version: int = bridge.get_world_version()
	if version != _world_version:
		_world_version = version
		_reset_world()

	var weather: int = bridge.get_weather()
	if weather != _last_weather:
		_last_weather = weather
		_apply_weather()
	var rain := float(bridge.get_rain_strength())
	if absf(rain - _last_rain) > 0.01:
		_last_rain = rain
		_apply_rain(rain)
	_process_events()
	if _loading_active:
		_advance_loading()
	# 玩家跨区块时立即补建,避免视野边缘短暂黑边。
	var center := _chunk_of(bridge.get_player_cell())
	if center != _last_center:
		_last_center = center
		_rescan = 0.0
	_rescan -= delta
	if not _loading_active and _rescan <= 0.0:
		_rescan = 0.2
		_ensure_chunks()
	_tick_dirty(delta)
	_drain_sdf()
	if _debug:
		_debug_redraw -= delta
		if _debug_redraw <= 0.0:
			_debug_redraw = 0.25
			queue_redraw()


func _process_events() -> void:
	var parsed := EventFeed.events(bridge)
	if parsed.is_empty():
		return
	for ev in parsed:
		var kind := int(ev.get("k", -1))
		if kind == EventKind.BLOCK_CHANGED:
			var cell := Vector2i(int(ev["x"]), int(ev["y"]))
			_update_cell(cell)
			_mark_dirty(_chunk_of(cell), 0.04)
		elif kind == EventKind.SEASON_CHANGED:
			_refresh_ground_style()


func begin_loading_prime() -> void:
	if bridge == null or not bridge.is_ready():
		return
	# 法线图集首次烘焙放到加载进度条期间,避免进入世界后首个区块出现长帧。
	_ensure_normal_atlas()
	var version: int = bridge.get_world_version()
	if version != _world_version:
		_world_version = version
		_reset_world()
	var center := _chunk_of(bridge.get_player_cell())
	_last_center = center
	_loading_queue.clear()
	_loading_total = 9
	_loading_active = true
	for dx in range(-1, 2):
		for dy in range(-1, 2):
			var cp := Vector2i(center.x + dx, center.y + dy)
			bridge.ensure_chunk_loaded(cp.x, cp.y)
			if not _chunks.has(cp):
				_loading_queue.append(cp)


func _advance_loading() -> void:
	if _loading_queue.is_empty():
		return
	var cp: Vector2i = _loading_queue.pop_front()
	if not _chunks.has(cp):
		var view := _create_chunk(cp)
		_chunks[cp] = view
		_scan_decor(cp, view)


## 0..1:前 80% 表示区块已建好,后 20% 表示 SDF 细节就绪。
func loading_progress() -> float:
	if not _loading_active:
		return 1.0
	var total := float(maxi(1, _loading_total))
	var built := _loading_total - _loading_queue.size()
	if not _loading_queue.is_empty():
		return clampf(0.8 * float(built) / total, 0.0, 0.8)
	return clampf(0.8 + 0.2 * float(_loading_ready_count()) / total, 0.8, 1.0)


func loading_finished() -> bool:
	if not _loading_active:
		return true
	if not _loading_queue.is_empty():
		return false
	return _loading_ready_count() >= _loading_total


func loading_status() -> String:
	if not _loading_active:
		return ""
	if not _loading_queue.is_empty():
		return "正在准备地形 %d/%d" % [_loading_total - _loading_queue.size(), _loading_total]
	return "正在生成地形细节…"


func end_loading() -> void:
	_loading_active = false
	_loading_queue.clear()
	_rescan = 0.0


func _loading_ready_count() -> int:
	var center := _chunk_of(bridge.get_player_cell())
	var ready_count := 0
	for dx in range(-1, 2):
		for dy in range(-1, 2):
			var cp := Vector2i(center.x + dx, center.y + dy)
			if not _chunks.has(cp):
				continue
			var view: Dictionary = _chunks[cp]
			if not bool(view["ready"]):
				continue
			# 混合区块要等 SDF 真正回投;失败则按平铺兜底算就绪。
			if bool(view["mixed"]) and view["sdf_tex"] == null and not bool(view["sdf_failed"]):
				continue
			ready_count += 1
	return ready_count


## 开档/读档后立即建好玩家周围 3×3 区块(含视野),避免"半屏黑"等待。
## 会强制加载这些区块(不同步模拟加载队列),约 9 × 单块耗时;演示自检用。
func prime_visible_chunks() -> void:
	if bridge == null or not bridge.is_ready():
		return
	var version: int = bridge.get_world_version()
	if version != _world_version:
		_world_version = version
		_reset_world()
	var center := _chunk_of(bridge.get_player_cell())
	_last_center = center
	for dx in range(-1, 2):
		for dy in range(-1, 2):
			var cp := Vector2i(center.x + dx, center.y + dy)
			bridge.ensure_chunk_loaded(cp.x, cp.y)
			if _chunks.has(cp):
				continue
			var view := _create_chunk(cp)
			_chunks[cp] = view
			_scan_decor(cp, view)
	_rescan = 0.2


## 按帧预算补齐玩家周围区块(最近优先);远处区块回收,避免节点/纹理无限增长。
func _draw() -> void:
	if not _debug:
		return
	for cp in _chunks.keys():
		var view: Dictionary = _chunks[cp]
		var color := Color(1.0, 0.8, 0.2, 0.8) if not bool(view["ready"]) else Color(0.3, 1.0, 0.4, 0.35)
		draw_rect(Rect2(cp.x * CHUNK_PX, cp.y * CHUNK_PX, CHUNK_PX, CHUNK_PX), color, false, 1.0)


## 天气平滑状态(WeatherStage)推送:湿度/积雪/风力/风暴同时写进所有已建区块。
func apply_weather_stage(stage) -> void:
	var wet: float = stage.wetness
	var snow: float = stage.snow_cover
	var wind: float = stage.wind
	var storm: float = stage.storm
	for view in _chunks.values():
		var mat: ShaderMaterial = view.get("material")
		if mat == null:
			continue
		mat.set_shader_parameter("wetness", wet)
		mat.set_shader_parameter("snow_cover", snow)
		mat.set_shader_parameter("wind", wind)
		mat.set_shader_parameter("storm", storm)
	if _decor_layer != null:
		_decor_layer.set_wind(wind)
