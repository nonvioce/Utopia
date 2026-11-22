extends RefCounted
## B6-a 外观 v0:把 data/appearance/presets.json 的预设配色合成为乘色因子。
## 纯函数实现,不持有 SimCore 对象;预设顺序即轮换顺序(0 = 默认/无换色)。
##
## 合成规则(与测试/文档一致):
##   1. 每条预设含 hair/skin/cloth 三个 RGB 0–255;v0 不做分层美术,
##      取三者的逐通道平均值作为整张精灵的乘色;
##   2. 乘色公式 = 四舍五入(base * c / 255),逐通道独立;
##   3. 预设 0 三部分全 255 → 因子为白,乘上去不改变原色。

const PRESETS_PATH := "res://data/appearance/presets.json"
const WHITE_RGB := [255, 255, 255]

static var _presets: Array = []
static var _loaded := false


## 预设总数(数据表驱动;缺表/坏表 = 0)。
static func preset_count() -> int:
	_ensure_catalog()
	return _presets.size()


## 预设古风名;未知下标/缺名回退为「预设 N」。
static func preset_name(index: int) -> String:
	_ensure_catalog()
	if index < 0 or index >= _presets.size():
		return "预设 %d" % index
	var name: String = str(_presets[index].get("name", ""))
	if name != "":
		return name
	var id: String = str(_presets[index].get("id", ""))
	return id if id != "" else "预设 %d" % index


## 预设的合成 RGB(三部分逐通道平均,0–255 整数);未知下标 = 白。
static func preset_rgb(index: int) -> Array:
	_ensure_catalog()
	if index < 0 or index >= _presets.size():
		return WHITE_RGB.duplicate()
	return (_presets[index]["rgb"] as Array).duplicate()


## 预设的乘色因子(Color,0–1);未知下标 = Color.WHITE。
static func tint_of(index: int) -> Color:
	var rgb := preset_rgb(index)
	return Color(float(rgb[0]) / 255.0, float(rgb[1]) / 255.0, float(rgb[2]) / 255.0)


## 单通道乘色:base * c / 255 四舍五入。
static func mix_channel(base: int, c: int) -> int:
	return roundi(float(clampi(base, 0, 255) * clampi(c, 0, 255)) / 255.0)


## 逐通道乘色(base/preset 均为长度 3 的 0–255 数组)。
static func compose_rgb(base: Array, preset: Array) -> Array:
	var out: Array = []
	for i in range(3):
		out.append(mix_channel(int(base[i]), int(preset[i])))
	return out


## 基础色 × 乘色因子(相乘,不是覆盖);alpha 跟随基底。
static func apply_color(base: Color, tint: Color) -> Color:
	return Color(base.r * tint.r, base.g * tint.g, base.b * tint.b, base.a)


## 基础色 × 指定预设;预设 0 原样返回基底。
static func apply_to(base: Color, index: int) -> Color:
	return apply_color(base, tint_of(index))


## 首次调用读取 presets.json;坏行按下标保留为白色,保证轮换下标稳定。
static func _ensure_catalog() -> void:
	if _loaded:
		return
	_loaded = true
	if not FileAccess.file_exists(PRESETS_PATH):
		return
	var parsed = JSON.parse_string(FileAccess.get_file_as_string(PRESETS_PATH))
	if not (parsed is Dictionary):
		return
	var rows = parsed.get("presets", null)
	if not (rows is Array):
		return
	for row in rows:
		if not (row is Dictionary):
			_presets.append({"id": "", "name": "", "rgb": WHITE_RGB.duplicate()})
			continue
		_presets.append({
			"id": str(row.get("id", "")),
			"name": str(row.get("name", "")),
			"rgb": _derive_rgb(row),
		})


## hair/skin/cloth 逐通道平均;任一缺失/非法则该部分按白色处理。
static func _derive_rgb(def: Dictionary) -> Array:
	var hair := _part_rgb(def, "hair")
	var skin := _part_rgb(def, "skin")
	var cloth := _part_rgb(def, "cloth")
	var out: Array = []
	for i in range(3):
		out.append(roundi(float(hair[i] + skin[i] + cloth[i]) / 3.0))
	return out


static func _part_rgb(def: Dictionary, key: String) -> Array:
	var raw = def.get(key, null)
	if not (raw is Array) or raw.size() != 3:
		return WHITE_RGB.duplicate()
	var out: Array = []
	for v in raw:
		if not (v is float or v is int):
			return WHITE_RGB.duplicate()
		out.append(clampi(int(v), 0, 255))
	return out
