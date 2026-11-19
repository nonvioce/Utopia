class_name AssetManager
## 表现层资产统一入口（叶子层）：逻辑键 → 资源，带缓存。
## 只读资源包；不依赖 world/ui/audio/input，也不碰 SimCore。

static var _textures: Dictionary = {}
static var _streams: Dictionary = {}
static var _fonts: Dictionary = {}
static var _metas: Dictionary = {}


## 逻辑键 → 贴图（资源包覆盖优先，否则默认文件；都没有返回 null）。
static func texture(key: String) -> Texture2D:
	if _textures.has(key):
		return _textures[key]
	var tex := _load_texture_path(str(ResourcePackManager.resolve(key).get("path", "")))
	_textures[key] = tex
	return tex


## 仅资源包提供的条目覆盖贴图（无默认回退）；无覆盖返回 null。
static func override_texture(key: String) -> Texture2D:
	var cache_key := "@override:" + key
	if _textures.has(cache_key):
		return _textures[cache_key]
	var tex := _load_texture_path(ResourcePackManager.override_path(key))
	_textures[cache_key] = tex
	return tex


## 逻辑键 → 音频流；缺失返回 null。
static func audio_stream(key: String) -> AudioStream:
	if _streams.has(key):
		return _streams[key]
	var stream := _load_audio(str(ResourcePackManager.resolve(key).get("path", "")))
	_streams[key] = stream
	return stream


## 逻辑键 → 字体；缺失返回 null。
static func font(key: String) -> Font:
	if _fonts.has(key):
		return _fonts[key]
	var res := _load_font(str(ResourcePackManager.resolve(key).get("path", "")))
	_fonts[key] = res
	return res


## 逻辑键 → 解析后的 JSON（Dictionary/Array）；缺失/解析失败返回 {}。
static func meta(key: String) -> Variant:
	if _metas.has(key):
		return _metas[key]
	var value: Variant = {}
	var path := str(ResourcePackManager.resolve(key).get("path", ""))
	if path != "" and FileAccess.file_exists(path):
		var parsed = JSON.parse_string(FileAccess.get_file_as_string(path))
		if parsed != null:
			value = parsed
	_metas[key] = value
	return value


## 键是否有可加载来源（资源包覆盖或默认文件）。
static func has(key: String) -> bool:
	var resolved := ResourcePackManager.resolve(key)
	if resolved.is_empty():
		return false
	if str(resolved.get("from_pack", "")) != "":
		return true
	var path := str(resolved.get("path", ""))
	if path == "":
		return false
	if path.ends_with(".json"):
		return FileAccess.file_exists(path)
	return ResourceLoader.exists(path)


## 清空所有缓存（开发期热重载 / 自检）。
static func clear_cache() -> void:
	_textures.clear()
	_streams.clear()
	_fonts.clear()
	_metas.clear()


static func _load_texture_path(path: String) -> Texture2D:
	if path == "":
		return null
	if path.begins_with("res://"):
		return load(path) as Texture2D
	var img := Image.load_from_file(path)
	if img == null:
		push_warning("资源包贴图加载失败：%s" % path)
		return null
	return ImageTexture.create_from_image(img)


static func _load_audio(path: String) -> AudioStream:
	if path == "":
		return null
	if path.begins_with("res://"):
		return load(path) as AudioStream
	if path.ends_with(".ogg"):
		return AudioStreamOggVorbis.load_from_file(path)
	return AudioStreamWAV.load_from_file(path)


static func _load_font(path: String) -> Font:
	if path == "":
		return null
	if path.begins_with("res://"):
		return load(path) as Font
	var font := FontFile.new()
	var err := font.load_dynamic_font(path)
	if err != OK:
		push_warning("资源包字体加载失败：%s" % path)
		return null
	return font
