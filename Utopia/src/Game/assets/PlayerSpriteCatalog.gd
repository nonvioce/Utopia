class_name PlayerSpriteCatalog
## 玩家开局外观目录(assets/characters/player_sprites.json)。
## handle 会写入存档(EntityState.SpriteRef),必须保持稳定;新增外观请分配 max+1。
## 所有贴图均为 6 列 × 13 行的人形动画表(48×48 或 32×32 帧)。

const META_KEY := AssetKeys.PLAYER_SPRITES_META
const HFRAMES := 6
const VFRAMES := 13

static var _loaded := false
static var _entries: Array = []
static var _by_handle: Dictionary = {}
static var _textures: Dictionary = {}


static func _ensure() -> void:
	if _loaded:
		return
	_loaded = true
	var list := CatalogBase.array_entries(META_KEY)
	if list.is_empty():
		push_warning("玩家外观元数据解析失败：%s" % META_KEY)
		return
	for row in list:
		if not (row is Dictionary):
			continue
		var handle := int(row.get("handle", 0))
		if handle <= 0 or _by_handle.has(handle):
			continue
		_entries.append(row)
		_by_handle[handle] = row


static func clear_cache() -> void:
	_loaded = false
	_entries.clear()
	_by_handle.clear()
	_textures.clear()


static func entries() -> Array:
	_ensure()
	return _entries


static func has(handle: int) -> bool:
	_ensure()
	return _by_handle.has(handle)


static func entry(handle: int) -> Dictionary:
	_ensure()
	return _by_handle.get(handle, {})


static func name_of(handle: int) -> String:
	var row := entry(handle)
	if row.is_empty():
		return "外观 #%d" % handle
	return str(row.get("name", "外观 #%d" % handle))


static func default_handle() -> int:
	_ensure()
	return int(_entries[0].get("handle", 0)) if not _entries.is_empty() else 0


static func texture(handle: int) -> Texture2D:
	return CatalogBase.cached(_textures, handle, func() -> Texture2D: return _build_texture(handle))


static func _build_texture(handle: int) -> Texture2D:
	var row := entry(handle)
	var id := str(row.get("id", ""))
	if id == "":
		id = str(row.get("sheet", "")).get_file().get_basename()
	if id == "":
		return null
	return AssetManager.texture(AssetKeys.entity(id))


## 待机首帧(第 0 行第 0 列),用于开档界面预览。
static func preview_texture(handle: int) -> Texture2D:
	var tex := texture(handle)
	if tex == null:
		return null
	var frame_w := int(tex.get_width() / HFRAMES)
	var frame_h := int(tex.get_height() / VFRAMES)
	if frame_w <= 0 or frame_h <= 0:
		return null
	var atlas := AtlasTexture.new()
	atlas.atlas = tex
	atlas.region = Rect2(0, 0, frame_w, frame_h)
	atlas.filter_clip = true
	return atlas
