class_name AssetKeys
## 表现层逻辑资产键（唯一真实来源）。
## 资源包按「键 + 扩展名」覆盖：<pack>/<key>.<ext>；禁止在别处散落 res://assets 路径。

# —— 地形 / 采集 / 作物 ——
const TERRAIN_ATLAS := "terrain/atlas"
const GATHERABLE_ATLAS := "terrain/gatherable_atlas"
const GATHERABLE_META := "terrain/gatherable_meta"
const CROP_ATLAS := "terrain/crop_atlas"
const CROP_META := "terrain/crop_meta"

# —— 实体 / 外观 ——
const PLAYER_SPRITES_META := "entity/player_sprites"

# —— UI 图集（ui/<name>）——
const UI_PREMADE := "ui/premade"
const UI_BUTTONS := "ui/buttons"
const UI_BOOK := "ui/book"
const UI_ICONS := "ui/icons"
const UI_BARS := "ui/bars"
const UI_FRAMES := "ui/frames"
const UI_SELECTORS := "ui/selectors"
const UI_SLIDERS := "ui/sliders"
const UI_RIBBONS := "ui/ribbons"
const UI_LOADING := "ui/loading"

# —— 字体 ——
const FONT_MAIN := "font/main"


## 角色/怪物动画表：entity/<sprite_id>（player_sprites.json 的 id）。
static func entity(sprite_id: String) -> String:
	return "entity/" + sprite_id


## 物品专属图标：icon/item/<string_id 去 item: 前缀>。
static func icon_item(string_id: String) -> String:
	return "icon/item/" + string_id.trim_prefix("item:")


## 音效：audio/<name>。
static func audio(name: String) -> String:
	return "audio/" + name


## 语言/名称文本：lang/<name>。
static func lang(name: String) -> String:
	return "lang/" + name


## 单个采集物条目覆盖（无默认文件，缺省回退采集物图集区域）。
static func gatherable(block: int) -> String:
	return "gatherable/%d" % block


## 单个作物帧条目覆盖（无默认文件，缺省回退作物图集区域）。
static func crop(crop_id: int, mature: bool) -> String:
	return "crop/%d/%s" % [crop_id, "mature" if mature else "seed"]


## 单个 UI 元素条目覆盖（如 ui/premade/slot、ui/book/brown、ui/buttons/0）。
static func ui_region(name: String, region: String) -> String:
	return "ui/%s/%s" % [name, region]
