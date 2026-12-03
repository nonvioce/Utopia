extends Node2D
## 世界视图(07 §7.1):SDF 地形区块 + 采集物装饰 + 悬停高亮。
## GDScript 构建掩码/纹理;距离场在 C# C7 工作线程(GameCore.SdfJobSystem,经 SimHost)。
## 性能要点:整块地形由 SimHost.get_chunk_cells 一次跨语言调用取回;区块按帧预算生成;
## 采集物用单个 CanvasItem 批量绘制(不创建成千上万 Sprite2D);远处区块回收。

const RENDER_RADIUS := 2
const KEEP_RADIUS := RENDER_RADIUS + 2
const CHUNK_CELLS := 32
const CHUNK_PX := 512.0
const ATLAS_TILES := 48  # 4 草色系 + 12 草点缀 + 2 鹅卵石 + 2 木地板 + 2 岩壁 + 16 群系 + 3 道具 + 2 工作台/任务板 + 5 耕地(干/湿/播种/幼苗/成熟)
const FARM_TILES := preload("res://src/Game/world/FarmTileLogic.gd")
const STYLE_ARRAY_SIZE := 16  # 着色器 style_* 数组长度(群系句柄索引)

## 每帧区块构建预算(微秒):超出后留到下一帧,避免开场一次性生成造成长卡顿。
const BUILD_BUDGET_USEC := 6000
const SDF_DRAIN_MAX := 8

const HOVER_SCRIPT := preload("res://src/Game/world/HoverLayer.gd")
const DECOR_LAYER_SCRIPT := preload("res://src/Game/world/DecorLayer.gd")
const DECOR_RENDER_SCRIPT := preload("res://src/Game/world/DecorRender.gd")
const OCCLUDER_BUILDER := preload("res://src/Game/world/OccluderBuilder.gd")
const NORMAL_ATLAS := preload("res://src/Game/assets/NormalAtlas.gd")

var bridge
var _shader: Shader
var _atlas: Texture2D
var _rects: Array = []
var _biome_catalog: Dictionary = {}  # 群系句柄 → 地面样式键
var _white: ImageTexture
var _hover
var _decor_layer
var _decor_render
var _chunks: Dictionary = {}
var _dirty: Dictionary = {}
var _decor: Dictionary = {}  # 格 → 采集物方块 ID(与 DecorLayer 共享同一字典)
var _rescan := 0.0
var _debug_redraw := 0.0
var _debug := false
var _ready_count := 0
var _world_version := -1
var _last_weather := -1
var _last_rain := -1.0
var _last_center := Vector2i(2147483647, 2147483647)
var _loading_active := false
var _loading_queue: Array = []
var _loading_total := 9
var mode := 0
var _sun_push_timer := 0.0
var _occluder_heights := PackedInt32Array()
var _normal_tex: Texture2D = null
var _painted_tiles := PackedVector4Array()


func _chunk_of(cell: Vector2i) -> Vector2i:
	return Vector2i(floori(cell.x / float(CHUNK_CELLS)), floori(cell.y / float(CHUNK_CELLS)))


func _chunk_origin(cp: Vector2i) -> Vector2i:
	return cp * CHUNK_CELLS


## 群系地面样式:按内容表句柄索引,给出底色瓦片 / 点缀起始瓦片 / 点缀数量。
## 温带(temperate)跟随季节(0 春 / 1 夏 / 2 秋 / 3 冬),其余群系固定使用 DLC 地面。
func _ground_style() -> Dictionary:
	var season := clampi(bridge.get_season(), 0, 3)
	var tile := PackedInt32Array()
	var clump := PackedInt32Array()
	var count := PackedInt32Array()
	tile.resize(STYLE_ARRAY_SIZE)
	clump.resize(STYLE_ARRAY_SIZE)
	count.resize(STYLE_ARRAY_SIZE)
	for i in range(STYLE_ARRAY_SIZE):
		tile[i] = season
		clump[i] = 4 + season * 3
		count[i] = 3
	for handle in _biome_catalog.keys():
		var h := int(handle)
		if h < 0 or h >= STYLE_ARRAY_SIZE:
			continue
		match str(_biome_catalog[handle]):
			"desert":
				tile[h] = 22; clump[h] = 23; count[h] = 2
			"shroom":
				tile[h] = 25; clump[h] = 26; count[h] = 2
			"volcano":
				tile[h] = 28; clump[h] = 29; count[h] = 2
			"snow":
				tile[h] = 31; clump[h] = 32; count[h] = 2
			"autumn":
				tile[h] = 34; clump[h] = 35; count[h] = 2
			"ruins":
				tile[h] = 37; clump[h] = 0; count[h] = 0
			_:
				pass  # temperate:保持季节样式
	return {"tile": tile, "clump": clump, "count": count}


## 季节更替:所有已建区块更新样式数组(只改材质参数,不重算 SDF 纹理)。
func _refresh_ground_style() -> void:
	var style := _ground_style()
	for cp in _chunks.keys():
		_apply_ground_style(_chunks[cp]["material"], style)


func _apply_ground_style(mat: ShaderMaterial, style: Dictionary) -> void:
	mat.set_shader_parameter("style_tile", style["tile"])
	mat.set_shader_parameter("style_clump", style["clump"])
	mat.set_shader_parameter("style_count", style["count"])


## 开始带进度条的世界加载:保证玩家周围 3×3 区块先加载,再逐帧建块并等待 SDF 完成。
func _create_chunk(cp: Vector2i) -> Dictionary:
	var mat := ShaderMaterial.new()
	mat.shader = _shader
	mat.set_shader_parameter("atlas_tex", _atlas)
	mat.set_shader_parameter("tile_rect", _rects)
	# 点缀哈希按世界格算,相邻区块不会重复同一图案。
	mat.set_shader_parameter("chunk_cell_origin", Vector2(cp.x * CHUNK_CELLS, cp.y * CHUNK_CELLS))
	# 群系字段:32×32 R8 纹理,着色器按格选群系地面。
	var biome_image := Image.create_from_data(CHUNK_CELLS, CHUNK_CELLS, false, Image.FORMAT_R8,
		bridge.get_biome_field(cp.x, cp.y))
	mat.set_shader_parameter("biome_tex", ImageTexture.create_from_image(biome_image))
	_apply_ground_style(mat, _ground_style())
	_ensure_normal_atlas()
	mat.set_shader_parameter("normal_atlas", _normal_tex)
	mat.set_shader_parameter("painted_tile", _painted_tiles)
	var sprite := Sprite2D.new()
	sprite.name = "Chunk_%d_%d" % [cp.x, cp.y]
	sprite.texture = _white
	sprite.centered = false
	sprite.material = mat
	sprite.texture_filter = CanvasItem.TEXTURE_FILTER_NEAREST
	sprite.position = Vector2(cp.x * CHUNK_PX, cp.y * CHUNK_PX)
	sprite.scale = Vector2(CHUNK_PX, CHUNK_PX)
	sprite.z_index = -100
	sprite.visible = false
	add_child(sprite)
	mat.set_shader_parameter("weather", float(bridge.get_weather()))
	mat.set_shader_parameter("rain",
		_last_rain if _last_rain >= 0.0 else float(bridge.get_rain_strength()))
	var view := {
		"sprite": sprite, "material": mat, "sdf_tex": null, "edit_tex": null,
		"water_tex": null, "sand_tex": null, "request_id": 0, "ready": false,
		"in_range": true, "sdf_failed": false, "decor_cells": [],
	}
	var data: Dictionary = bridge.get_chunk_cells(cp.x, cp.y)
	view["mask"] = data.get("mask", PackedByteArray())
	view["edit"] = data.get("edit", PackedByteArray())
	view["farm"] = FARM_TILES.initial_bytes(view["edit"], _chunk_origin(cp), bridge)
	view["water"] = data.get("water", PackedByteArray())
	view["sand"] = data.get("sand", PackedByteArray())
	view["blocks"] = data.get("blocks", PackedInt32Array())
	view["mixed"] = bool(data.get("mixed", false))
	view["first_type"] = int(data.get("first_type", 1))
	view["decor_idx"] = data.get("decor_idx", PackedInt32Array())
	view["decor_block"] = data.get("decor_block", PackedInt32Array())
	if _occluder_heights.is_empty():
		_occluder_heights = _load_occluder_heights()
	view["occluders"] = OCCLUDER_BUILDER.rebuild(self,
		Vector2(cp.x * CHUNK_PX, cp.y * CHUNK_PX), [], bridge,
		view["blocks"], _occluder_heights, CHUNK_CELLS)
	_submit_chunk(cp, view)
	return view


func _evict_chunk(cp: Vector2i, view: Dictionary) -> void:
	for cell in view.get("decor_cells", []):
		_decor.erase(cell)
	for occ in view.get("occluders", []):
		if is_instance_valid(occ):
			occ.queue_free()
	view["sprite"].queue_free()
	_chunks.erase(cp)
	_dirty.erase(cp)
	if _decor_layer != null:
		_decor_layer.invalidate()


func _submit_chunk(cp: Vector2i, view: Dictionary) -> void:
	_apply_water_texture(view, view["water"])
	_apply_sand_texture(view, view["sand"])
	# 编辑掩码必须始终存在:同质区块不做 SDF,但玩家放置/挖空仍要显示。
	_apply_edit_texture(view, view["edit"])
	FARM_TILES.apply_texture(view, view.get("farm", PackedByteArray()))
	var mat: ShaderMaterial = view["material"]
	if not bool(view["mixed"]):
		# 同质区块:不做 SDF,直接平铺当前地表(性能优化)。
		mat.set_shader_parameter("mixed", 0.0)
		mat.set_shader_parameter("uniform_type", float(view["first_type"]))
		view["request_id"] = 0
		view["ready"] = true
		_update_visible(view)
		return
	if view["sdf_tex"] != null:
		# 已有距离场:保留旧纹理,等新结果覆盖,避免脏块闪一下平铺色。
		mat.set_shader_parameter("mixed", 1.0)
		mat.set_shader_parameter("uniform_type", 0.0)
	else:
		# 首次建块:SDF 未回投前先按主导地表平铺,保证视野不出现黑块。
		mat.set_shader_parameter("mixed", 0.0)
		mat.set_shader_parameter("uniform_type", float(view["first_type"]))
	view["ready"] = true
	_update_visible(view)
	# 传副本:缓存数组会在后续方块变更时就地修改,避免与 SDF 工作线程共享缓冲。
	var mask: PackedByteArray = view["mask"].duplicate()
	var edit: PackedByteArray = view["edit"].duplicate()
	view["request_id"] = bridge.request_sdf(cp.x, cp.y, mask, edit)


## 单格补丁(方块变更事件):只查/改一个格,避免整块 1024 格重算。
func _update_cell(cell: Vector2i) -> void:
	var cp := _chunk_of(cell)
	if not _chunks.has(cp):
		return
	var view: Dictionary = _chunks[cp]
	var data: Dictionary = bridge.get_cell_data(cell.x, cell.y)
	var lx := cell.x - cp.x * CHUNK_CELLS
	var ly := cell.y - cp.y * CHUNK_CELLS
	if lx < 0 or ly < 0 or lx >= CHUNK_CELLS or ly >= CHUNK_CELLS:
		return
	var i := ly * CHUNK_CELLS + lx
	var mask: PackedByteArray = view["mask"]
	var edit: PackedByteArray = view["edit"]
	var water: PackedByteArray = view["water"]
	var sand: PackedByteArray = view["sand"]
	var blocks: PackedInt32Array = view["blocks"]
	mask[i] = int(data.get("mask", 1))
	edit[i] = int(data.get("edit", 0))
	water[i] = int(data.get("water", 0))
	sand[i] = int(data.get("sand", 0))
	var block := int(data.get("block", 0))
	blocks[i] = block
	# 重算同质标记(1024 次比较,远低于整块地形计算)。
	var first := int(mask[0])
	var mixed := false
	for j in range(mask.size()):
		if int(mask[j]) != first:
			mixed = true
			break
	view["mixed"] = mixed
	view["first_type"] = first
	view["occluders"] = OCCLUDER_BUILDER.rebuild(self,
		Vector2(cp.x * CHUNK_PX, cp.y * CHUNK_PX), view.get("occluders", []), bridge,
		blocks, _occluder_heights, CHUNK_CELLS)
	_refresh_decor(cell, block)


## 法线图集 + 每 tile 预烘焙光:整局只算一次,挂到每个区块材质的 uniform。
func _ensure_normal_atlas() -> void:
	if _normal_tex != null or _atlas == null:
		return
	if bridge == null or not bridge.is_ready():
		return
	var img: Image = _atlas.get_image()
	if img == null:
		return
	if img.get_format() != Image.FORMAT_RGBA8:
		img = img.duplicate()
		img.convert(Image.FORMAT_RGBA8)
	var built := NORMAL_ATLAS.build(bridge, img, "res://assets",
		"res://assets/terrain/terrain_atlas.png", 16, 16)
	_normal_tex = built["normal"]
	# 装饰层:采集物图集 96px 一格,单独再算一张法线图集。
	var decor_tex: Texture2D = GatherableCatalog.atlas_texture()
	if decor_tex != null and _decor_layer != null:
		var dimg: Image = decor_tex.get_image()
		if dimg != null:
			if dimg.get_format() != Image.FORMAT_RGBA8:
				dimg = dimg.duplicate()
				dimg.convert(Image.FORMAT_RGBA8)
			var dbuilt := NORMAL_ATLAS.build(bridge, dimg, "res://assets",
				"res://assets/terrain/gatherable_atlas.png", 96, 96)
			_decor_layer.set_normal_atlas(dbuilt["normal"])
	var painted: PackedByteArray = built["painted"]
	var tiles := painted.size() / 4
	_painted_tiles = PackedVector4Array()
	for i in range(ATLAS_TILES):
		if i < tiles:
			_painted_tiles.append(Vector4(
				painted[i * 4] / 255.0, painted[i * 4 + 1] / 255.0,
				painted[i * 4 + 2] / 255.0, painted[i * 4 + 3] / 255.0))
		else:
			_painted_tiles.append(Vector4(0.5, 0.5, 0.0, 0.0))


## 遮挡高度表:方块 ID → 百分比(0 = 不遮挡),由内容数据推出(树=斧/矿=镐)。
func _load_occluder_heights() -> PackedInt32Array:
	var heights := PackedInt32Array()
	heights.resize(256)
	if bridge == null or not bridge.is_ready():
		return heights
	var parsed = JSON.parse_string(bridge.get_light_occluders_json())
	if parsed is Dictionary:
		for key in parsed.keys():
			var idx := int(key)
			if idx > 0 and idx < 256:
				heights[idx] = int(parsed[key])
	return heights


func _apply_sand_texture(view: Dictionary, sand: PackedByteArray) -> void:
	var image := Image.create_from_data(CHUNK_CELLS, CHUNK_CELLS, false, Image.FORMAT_R8, sand)
	if view["sand_tex"] == null:
		view["sand_tex"] = ImageTexture.create_from_image(image)
		view["material"].set_shader_parameter("sand_tex", view["sand_tex"])
	else:
		view["sand_tex"].update(image)


func _apply_edit_texture(view: Dictionary, edit: PackedByteArray) -> void:
	var image := Image.create_from_data(CHUNK_CELLS, CHUNK_CELLS, false, Image.FORMAT_R8, edit)
	if view["edit_tex"] == null:
		view["edit_tex"] = ImageTexture.create_from_image(image)
		view["material"].set_shader_parameter("edit_tex", view["edit_tex"])
	else:
		view["edit_tex"].update(image)


func _apply_water_texture(view: Dictionary, water: PackedByteArray) -> void:
	var image := Image.create_from_data(CHUNK_CELLS, CHUNK_CELLS, false, Image.FORMAT_R8, water)
	if view["water_tex"] == null:
		view["water_tex"] = ImageTexture.create_from_image(image)
		view["material"].set_shader_parameter("water_tex", view["water_tex"])
	else:
		view["water_tex"].update(image)


func _apply_weather() -> void:
	var weather := float(bridge.get_weather())
	for view in _chunks.values():
		view["material"].set_shader_parameter("weather", weather)


func _apply_rain(rain: float) -> void:
	for view in _chunks.values():
		view["material"].set_shader_parameter("rain", rain)


func _drain_sdf() -> void:
	var results: Array = bridge.drain_sdf(SDF_DRAIN_MAX)
	for result in results:
		var cp := Vector2i(int(result["chunk_x"]), int(result["chunk_y"]))
		if not _chunks.has(cp):
			continue
		var view: Dictionary = _chunks[cp]
		if not bridge.is_latest_sdf(cp.x, cp.y, int(result["request_id"])):
			continue
		var err := str(result.get("error", ""))
		if err != "":
			push_warning("SDF 区块 %s: %s" % [cp, err])
			view["sdf_failed"] = true
			continue
		var sdf_image := Image.create_from_data(64, 64, false, Image.FORMAT_RGBA8, result["rgba"])
		if view["sdf_tex"] == null:
			view["sdf_tex"] = ImageTexture.create_from_image(sdf_image)
			view["material"].set_shader_parameter("sdf_tex", view["sdf_tex"])
		else:
			view["sdf_tex"].update(sdf_image)
		view["material"].set_shader_parameter("mixed", 1.0)
		view["material"].set_shader_parameter("uniform_type", 0.0)
		view["ready"] = true
		_update_visible(view)
		_ready_count += 1
		if _ready_count == 1 or _ready_count % 50 == 0:
			print("[Utopia] SDF 区块就绪 %d(最新 %s)" % [_ready_count, cp])


func _scan_decor(cp: Vector2i, view: Dictionary) -> void:
	var origin := _chunk_origin(cp)
	var idx: PackedInt32Array = view.get("decor_idx", PackedInt32Array())
	var blocks: PackedInt32Array = view.get("decor_block", PackedInt32Array())
	var cells: Array = []
	for k in range(idx.size()):
		var i := int(idx[k])
		var cell := Vector2i(origin.x + i % CHUNK_CELLS, origin.y + i / CHUNK_CELLS)
		_decor[cell] = int(blocks[k])
		cells.append(cell)
	view["decor_cells"] = cells
	if _decor_layer != null:
		_decor_layer.invalidate()


## 单格装饰更新(方块变更):采集物被覆盖/挖出时同步。
func _refresh_decor(cell: Vector2i, block: int) -> void:
	if bridge.is_gatherable_block(block):
		_decor[cell] = block
	else:
		_decor.erase(cell)
	if _decor_layer != null:
		_decor_layer.invalidate()


func _mark_dirty(cp: Vector2i, delay: float) -> void:
	if not _chunks.has(cp):
		return
	if not _dirty.has(cp) or float(_dirty[cp]) < delay:
		_dirty[cp] = delay


## 水面碎金用的太阳参数:由世界层每 0.1s 推一次,不依赖 RC 开关。
## 夜里把天光压暗,避免水面发灰像在发光。
func _push_sun_to_chunks(delta: float) -> void:
	if bridge == null or not bridge.is_ready():
		return
	_sun_push_timer -= delta
	if _sun_push_timer > 0.0:
		return
	_sun_push_timer = 0.1

	var s = JSON.parse_string(bridge.get_sun_state_json(int(bridge.get_tick_count())))
	if not (s is Dictionary) or s.is_empty():
		return
	var az := deg_to_rad(float(s.get("azimuth", 0.0)) + 90.0)
	var dir := Vector2(sin(az), -cos(az))
	var energy := clampf(float(s.get("energy", 0.0)), 0.0, 1.0)
	var col := Color(float(s.get("r", 1.0)), float(s.get("g", 1.0)), float(s.get("b", 1.0)))
	var sky := Color(0.55, 0.62, 0.78) * (0.25 + 0.75 * energy)

	for view in _chunks.values():
		var mat: ShaderMaterial = view.get("material")
		if mat == null:
			continue
		mat.set_shader_parameter("sun_dir", dir)
		mat.set_shader_parameter("sun_color", col)
		mat.set_shader_parameter("sky_color", sky)
		mat.set_shader_parameter("sun_glint", energy)


func _tick_dirty(delta: float) -> void:
	_push_sun_to_chunks(delta)
	FARM_TILES.tick(_chunks, bridge, delta)
	if _dirty.is_empty():
		return
	var ready: Array = []
	for cp in _dirty.keys():
		var t := float(_dirty[cp]) - delta
		if t <= 0.0:
			ready.append(cp)
		else:
			_dirty[cp] = t
	for cp in ready:
		_dirty.erase(cp)
		if _chunks.has(cp):
			_submit_chunk(cp, _chunks[cp])


## 用缓存的整块数组提交 SDF(建块或脏块时调用)。
## 遮挡体必须同步可见性:保留半径内的远区块虽不可见,阴影仍是无限长,
## 不关掉会在视野里投出"没有树却有影子"的幽灵条带。
func _update_visible(view: Dictionary) -> void:
	var visible_now := bool(view["in_range"]) and bool(view["ready"])
	view["sprite"].visible = visible_now
	for occ in view.get("occluders", []):
		if is_instance_valid(occ):
			occ.visible = visible_now


func _ensure_chunks() -> void:
	var pc: Vector2i = bridge.get_player_cell()
	var center := _chunk_of(pc)
	var missing: Array = []
	for dx in range(-RENDER_RADIUS, RENDER_RADIUS + 1):
		for dy in range(-RENDER_RADIUS, RENDER_RADIUS + 1):
			if dx * dx + dy * dy > RENDER_RADIUS * RENDER_RADIUS:
				continue
			var cp := Vector2i(center.x + dx, center.y + dy)
			var origin := _chunk_origin(cp)
			if not bridge.is_cell_loaded(origin.x, origin.y):
				continue
			if not _chunks.has(cp):
				missing.append(cp)
	missing.sort_custom(func(a, b):
		return (a - center).length_squared() < (b - center).length_squared())

	var t0 := Time.get_ticks_usec()
	var built := 0
	for cp in missing:
		# 每帧最多一块:单块 ~7ms,避免连续建块把一帧拉长到 30ms+。
		if built >= 1 or Time.get_ticks_usec() - t0 > BUILD_BUDGET_USEC:
			break
		var view := _create_chunk(cp)
		_chunks[cp] = view
		_scan_decor(cp, view)
		built += 1
	if built < missing.size():
		_rescan = 0.0  # 还有缺口:下一帧继续(受预算保护)

	for cp in _chunks.keys():
		var view: Dictionary = _chunks[cp]
		var dx := absi(cp.x - center.x)
		var dy := absi(cp.y - center.y)
		var in_range := dx <= RENDER_RADIUS and dy <= RENDER_RADIUS
		if bool(view["in_range"]) != in_range:
			view["in_range"] = in_range
			_update_visible(view)
		if dx > KEEP_RADIUS or dy > KEEP_RADIUS:
			_evict_chunk(cp, view)


