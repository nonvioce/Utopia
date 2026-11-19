extends RefCounted
## 运行时法线图集派生(技术设计 12 §4.3)。
## 不落地资产:结果只存在于内存与 user://normal_cache。
## 数值计算在 C# 侧(SimHost.bake_normal_atlas / bake_painted_light),
## 这里只做取图集、建纹理、读写缓存。

const CACHE_DIR := "user://normal_cache"
const MAGIC := "UN1"


## 返回 {"normal": ImageTexture, "painted": PackedByteArray}。
## painted 是逐 tile 的 4 字节(RG 方向 / B 强度 / A 置信度),按 tile 行优先排列。
## tile_w/tile_h 必须与实际图集单元一致(地形 16、采集物 96),否则缓存与采样都会错。
## 失败(图集为空/桥未就绪)时返回平坦法线 + 全零置信度。
static func build(bridge, atlas: Image, pack_id: String, texture_path: String,
		tile_w := 16, tile_h := 16, strength := 1.0) -> Dictionary:
	var w := atlas.get_width()
	var h := atlas.get_height()
	if bridge == null or not bridge.is_ready() or w <= 0 or h <= 0:
		return _fallback(w, h)

	var key: String = bridge.normal_cache_key(pack_id, texture_path, hash(atlas.get_data()))
	var cached := _load_cache(key, w, h, tile_w, tile_h)
	if not cached.is_empty():
		return cached

	var normal_bytes: PackedByteArray = bridge.bake_normal_atlas(atlas.get_data(), w, h, tile_w, tile_h, strength)
	var painted: PackedByteArray = bridge.bake_painted_light(atlas.get_data(), w, h, tile_w, tile_h)
	if normal_bytes.size() != w * h * 3:
		return _fallback(w, h)

	var result := {
		"normal": _to_texture(normal_bytes, w, h),
		"painted": painted,
	}
	_save_cache(key, w, h, tile_w, tile_h, normal_bytes, painted)
	return result


## 平坦法线兜底(法线朝上),用于主线程先挂、后台算完再替换。
static func flat_normal(width: int, height: int) -> ImageTexture:
	var img := Image.create_empty(maxi(width, 1), maxi(height, 1), false, Image.FORMAT_RGB8)
	img.fill(Color(0.5, 0.5, 1.0))
	return ImageTexture.create_from_image(img)


static func _fallback(width: int, height: int) -> Dictionary:
	return {
		"normal": flat_normal(width, height),
		"painted": PackedByteArray([128, 128, 0, 0]),
	}


static func _to_texture(bytes: PackedByteArray, width: int, height: int) -> ImageTexture:
	var img := Image.create_from_data(width, height, false, Image.FORMAT_RGB8, bytes)
	return ImageTexture.create_from_image(img)


static func _cache_path(key: String) -> String:
	# Windows 文件名不能含 ':'(res:// 会带出来)与 '/'。
	return "%s/%s.bin" % [CACHE_DIR, key.replace("/", "_").replace(":", "_")]


static func _load_cache(key: String, width: int, height: int,
		tile_w: int, tile_h: int) -> Dictionary:
	var path := _cache_path(key)
	if not FileAccess.file_exists(path):
		return {}
	var f := FileAccess.open(path, FileAccess.READ)
	if f == null:
		return {}
	var magic := f.get_buffer(3).get_string_from_ascii()
	var w := f.get_32()
	var h := f.get_32()
	var tw := f.get_32()
	var th := f.get_32()
	if magic != MAGIC or w != width or h != height or tw != tile_w or th != tile_h:
		return {}
	var normal_bytes := f.get_buffer(width * height * 3)
	var painted := f.get_buffer(tile_count(width, height, tile_w, tile_h) * 4)
	if normal_bytes.size() != width * height * 3:
		return {}
	return {"normal": _to_texture(normal_bytes, width, height), "painted": painted}


static func _save_cache(key: String, width: int, height: int, tile_w: int, tile_h: int,
		normal_bytes: PackedByteArray, painted: PackedByteArray) -> void:
	DirAccess.make_dir_recursive_absolute(CACHE_DIR)
	var f := FileAccess.open(_cache_path(key), FileAccess.WRITE)
	if f == null:
		return
	f.store_buffer(MAGIC.to_ascii_buffer())
	f.store_32(width)
	f.store_32(height)
	f.store_32(tile_w)
	f.store_32(tile_h)
	f.store_buffer(normal_bytes)
	f.store_buffer(painted)


## 与 C# 侧 EstimatePaintedLightTiles 的网格保持一致(末尾不足一格按一格算)。
static func tile_count(width: int, height: int, tile_w: int, tile_h: int) -> int:
	var cols := (width + tile_w - 1) / tile_w
	var rows := (height + tile_h - 1) / tile_h
	return cols * rows
