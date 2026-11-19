class_name CatalogBase
## 表现目录基类（静态委托）：元数据条目 + 懒加载缓存 + 图集区域/条目覆盖贴图。
## GDScript 静态类无法继承实例状态，各 Catalog 以委托方式复用这里，避免重复实现。

## 解析后的 entries（Dictionary 或 Array）；缺失返回 {}。
static func raw_entries(meta_key: String) -> Variant:
	var parsed = AssetManager.meta(meta_key)
	if parsed is Dictionary:
		return parsed.get("entries", {})
	return {}


## 字典形 entries（键 = 句柄/ID 的字符串）；非字典返回 {}。
static func entries(meta_key: String) -> Dictionary:
	var list = raw_entries(meta_key)
	return list if list is Dictionary else {}


## 数组形 entries（如 player_sprites.json）。
static func array_entries(meta_key: String) -> Array:
	var list = raw_entries(meta_key)
	return list if list is Array else []


static func entry(meta_key: String, id: int) -> Dictionary:
	return entries(meta_key).get(str(id), {})


## 通用懒加载缓存：命中直接返回，否则调用 loader 并写回。
static func cached(cache: Dictionary, key: Variant, loader: Callable) -> Variant:
	if cache.has(key):
		return cache[key]
	var value = loader.call()
	cache[key] = value
	return value


## 条目级覆盖优先；否则按 rect 从图集取区域；都没有返回 null。
static func entry_texture(override_key: String, atlas_key: String, rect: Array) -> Texture2D:
	var override := AssetManager.override_texture(override_key)
	if override != null:
		return override
	if rect.size() != 4:
		return null
	var atlas := AssetManager.texture(atlas_key)
	if atlas == null:
		return null
	var region := AtlasTexture.new()
	region.atlas = atlas
	region.region = Rect2(float(rect[0]), float(rect[1]), float(rect[2]), float(rect[3]))
	region.filter_clip = true
	return region
