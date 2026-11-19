class_name ItemIcons
## 物品 → 图标(UI_Icons 图标 + 作物图集种子/成熟帧)。首次查询时按内容懒加载并缓存。

const TAG_EDIBLE := 1
const TAG_DRINKABLE := 2
const TAG_MEDICINE := 128
const TAG_CURRENCY := 64

## 物品专属图标:assets/icons/items/<string_id 去掉 item: 前缀>.png(经 AssetManager，资源包可覆盖)

static var _cache: Dictionary = {}
static var _produce: Dictionary = {}  # 作物产出物品 ID → 作物句柄
static var _special: Dictionary = {}  # 常见材料物品 ID → 图标(借用采集物贴图)
static var _override: Dictionary = {} # 物品 string_id → 专属图标({} = 没有)
static var _generic: Dictionary = {}  # 通用兜底图标(_food/_drink/_tool/_block)
static var _crops_ready := false
static var _special_ready := false

# 常见材料 → 采集物完整 id 后缀(取自 assets/terrain/gatherables.json)。
# 用完整后缀而不是中文名片段:中文名一改(如"红蘑菇"→"红伞菇")片段匹配就静默失效。
const SPECIAL_MATERIALS := {
	"item:wood": "fallen_log",
	"item:stone_ore": "ore_vein",
	"item:copper_ore": "copper_vein",
	"item:iron_ore": "ore_vein",
	"item:gold_ore": "gold_vein",
	"item:coal": "coal_deposit",
	"item:crystal": "crystal_vein",
	"item:amber": "amber_vein",
	"item:amethyst": "amethyst_vein",
	"item:emerald": "emerald_vein",
	"item:ruby": "ruby_vein",
	"item:obsidian": "obsidian_vein",
	"item:flint": "flint_node",
	"item:fiber": "herb_patch",
	"item:herb": "herb_patch",
	"item:lavender": "lavender",
	"item:birch_bark": "birch_medium",
	"item:beeswax": "beehive",
	"item:honeycomb": "beehive",
	"item:honey": "beehive",
	"item:mushroom": "red_mushroom",
	"item:red_cap": "red_mushroom",
	"item:glowcap": "glow_mushroom",
	"item:violet_mushroom": "violet_mushroom",
	"item:truffle": "truffle",
	"item:feather": "bird_nest",
	"item:acorn": "oak_big",
	"item:pinecone": "spruce_big",
	"item:resin": "oak_medium",
	"item:firebloom": "firebloom",
	"item:frostbloom": "frostbloom",
	"item:spring_water": "spring",
}


static func icon_for(bridge, item_id: int) -> Dictionary:
	if item_id <= 0 or bridge == null:
		return {}
	if _cache.has(item_id):
		return _cache[item_id]
	var icon := {}
	var info = JSON.parse_string(bridge.get_item_json(item_id))
	if info is Dictionary and not info.is_empty():
		_ensure_crops(bridge)
		_ensure_special(bridge)
		var tags := int(info.get("tags", 0))
		var category := int(info.get("main_category", 2))
		var seed_crop := int(info.get("crop", 0))
		var equip_slot := int(info.get("equip_slot", 0))
		var string_id := str(info.get("string_id", ""))
		var override := _icon_override(string_id)
		if not override.is_empty():
			icon = override
		elif string_id.begins_with("item:book_"):
			icon = UiKit.ui_icon(9, 1)  # 知识书:蓝色书本
		elif tags & TAG_CURRENCY != 0:
			icon = UiKit.ui_icon(6, 0)  # 金币
		elif _special.has(item_id):
			icon = _special[item_id]
		elif seed_crop > 0:
			icon = UiKit.crop_frame(seed_crop, false)  # 种子包
		elif _produce.has(item_id):
			icon = UiKit.crop_frame(int(_produce[item_id]), true)  # 成熟作物
		elif category == 0:
			if equip_slot == 1:
				icon = UiKit.ui_icon(1, 1)  # 剑
			elif equip_slot == 2:
				icon = UiKit.ui_icon(12, 0)  # 护甲:完整盾牌(14,0 是空盾)
			else:
				icon = UiKit.ui_icon(3, 0)  # 饰品:星
		elif category == 1:
			icon = _generic_icon("_tool")  # 工具兜底:镐形(旧 (3,1) 实际是扳手)
			if icon.is_empty():
				icon = UiKit.ui_icon(3, 0)
		elif category == 3:
			icon = _generic_icon("_block")  # 可放置方块兜底
			if icon.is_empty():
				icon = UiKit.ui_icon(12, 0)
		elif tags & TAG_EDIBLE != 0:
			icon = _generic_icon("_food")  # 食物兜底:米饭/餐食(旧 (0,0) 是红心)
			if icon.is_empty():
				icon = UiKit.ui_icon(6, 0)
		elif tags & TAG_DRINKABLE != 0:
			icon = _generic_icon("_drink")  # 饮品兜底:水壶(旧 (9,2) 是布袋)
			if icon.is_empty():
				icon = UiKit.ui_icon(9, 0)
		elif tags & TAG_MEDICINE != 0:
			icon = UiKit.ui_icon(4, 2)  # 药物:十字
		else:
			icon = UiKit.ui_icon(2, 1)  # 通用材料/零件:齿轮(原星形)
	_cache[item_id] = icon
	return icon


static func clear_cache() -> void:
	_cache.clear()
	_produce.clear()
	_special.clear()
	_override.clear()
	_generic.clear()
	_crops_ready = false
	_special_ready = false


## 专属图标:物品 string_id → assets/icons/items/<名>.png;没有文件返回 {}。
static func _icon_override(string_id: String) -> Dictionary:
	if string_id.is_empty():
		return {}
	if _override.has(string_id):
		return _override[string_id]
	var icon := {}
	var key := AssetKeys.icon_item(string_id)
	if AssetManager.has(key):
		var tex := AssetManager.texture(key)
		if tex != null:
			icon = {"texture": tex, "rect": Rect2(Vector2.ZERO, tex.get_size())}
	_override[string_id] = icon
	return icon


## 通用兜底图标(_food/_drink/_tool/_block),由 tools/build_assets.py 生成。
static func _generic_icon(name: String) -> Dictionary:
	if _generic.has(name):
		return _generic[name]
	var icon := {}
	var key := AssetKeys.icon_item(name)
	if AssetManager.has(key):
		var tex := AssetManager.texture(key)
		if tex != null:
			icon = {"texture": tex, "rect": Rect2(Vector2.ZERO, tex.get_size())}
	_generic[name] = icon
	return icon


static func _ensure_special(bridge) -> void:
	if _special_ready:
		return
	_special_ready = true
	_special.clear()
	for item_key in SPECIAL_MATERIALS:
		var item: int = bridge.item_id(item_key)
		if item == 0:
			continue
		var block := GatherableCatalog.find_by_suffix(SPECIAL_MATERIALS[item_key])
		if block == 0:
			continue
		var tex := GatherableCatalog.texture_for(block)
		if tex != null:
			_special[item] = {"texture": tex, "rect": Rect2(Vector2.ZERO, tex.get_size())}


## 扫描作物表,建立"产出物品 → 作物"反向映射(种子由 get_item_json 的 crop 字段直出)。
static func _ensure_crops(bridge) -> void:
	if _crops_ready:
		return
	_crops_ready = true
	_produce.clear()
	for h in range(1, 128):
		var info = JSON.parse_string(bridge.get_crop_json(h))
		if not (info is Dictionary) or info.is_empty():
			continue
		var yielded := int(info.get("yield_item", 0))
		if yielded > 0:
			_produce[yielded] = h
