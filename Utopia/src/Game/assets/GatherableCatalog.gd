class_name GatherableCatalog
## 采集物表现目录(assets/terrain/gatherables.json,由 tools/build_assets.py 生成)。
## 键 = 地形方块 ID;运行时只读。名称/工具等级与 data/gatherables 同源(构建期校验)。

const ATLAS_KEY := AssetKeys.GATHERABLE_ATLAS
const META_KEY := AssetKeys.GATHERABLE_META

static var _textures: Dictionary = {}
static var _warned := false


static func _all() -> Dictionary:
	var entries := CatalogBase.entries(META_KEY)
	if entries.is_empty() and not _warned:
		_warned = true
		push_warning("采集物元数据缺失：%s（请运行 tools/build_assets.py）" % META_KEY)
	return entries


static func clear_cache() -> void:
	_textures.clear()
	_warned = false


static func info(block: int) -> Dictionary:
	return _all().get(str(block), {})


## 原始图集(DecorLayer 批量绘制用;按 entries.rect 取区域)。
static func atlas_texture() -> Texture2D:
	return AssetManager.texture(ATLAS_KEY)


static func has(block: int) -> bool:
	return not info(block).is_empty()


## 按中文名片段反查方块 ID(物品图标借用采集物贴图时用);找不到返回 0。
static func find_by_name(part: String) -> int:
	var entries := _all()
	for key in entries.keys():
		if part in str(entries[key].get("name", "")):
			return int(key)
	return 0


## 按 gatherable:<suffix> 的完整 id 反查方块 ID(比中文名片段稳定)。
static func find_by_suffix(suffix: String) -> int:
	var wanted := "gatherable:" + suffix
	var entries := _all()
	for key in entries.keys():
		if str(entries[key].get("id", "")) == wanted:
			return int(key)
	return 0


static func display_name(block: int) -> String:
	return str(info(block).get("name", ""))


static func tool_tier(block: int) -> int:
	return int(info(block).get("tool_tier", 0))


static func harvest_charges(block: int) -> int:
	return int(info(block).get("charges", 1))


static func rarity(block: int) -> String:
	return str(info(block).get("rarity", "common"))


static func is_stone_base(block: int) -> bool:
	return str(info(block).get("base", "grass")) == "stone"


static func texture_for(block: int) -> Texture2D:
	return CatalogBase.cached(_textures, block, func() -> Texture2D: return _build_texture(block))


static func _build_texture(block: int) -> Texture2D:
	var entry := info(block)
	if entry.is_empty():
		return null
	return CatalogBase.entry_texture(AssetKeys.gatherable(block), ATLAS_KEY, entry.get("rect", []))


static func offset(block: int) -> Vector2:
	var entry := info(block)
	return Vector2(float(entry.get("ox", 0.0)), float(entry.get("oy", 0.0)))


static func tint(block: int) -> Color:
	var tint_values: Array = info(block).get("tint", [])
	if tint_values.size() == 4:
		return Color(tint_values[0], tint_values[1], tint_values[2], tint_values[3])
	return Color.WHITE
