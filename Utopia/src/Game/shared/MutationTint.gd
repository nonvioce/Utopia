extends RefCounted
## B5-d 变异外观:把 data/mutations/*.json 的 tint 合成为颜色因子。
## 纯函数实现,不持有 SimCore 对象;变异名/句柄一律来自数据表,本文件不写死任何一条。
##
## 叠加规则(与测试/文档一致):
##   1. 只取带 tint 的变异,按 handle 升序依次相乘(排序保证任意传入顺序结果一致);
##   2. 逐分量相乘,alpha 保持基底不变;无变异/无 tint 返回 Color.WHITE;
##   3. 同一 handle 重复出现只算一次(SimCore 本身不会给出重复变异)。

const DATA_DIR := "res://data/mutations"

static var _tints: Dictionary = {}
static var _loaded := false


## 单条变异的颜色因子;未知句柄或该条未配置 tint 返回 WHITE(不影响底色)。
static func tint_of(handle: int) -> Color:
	_ensure_catalog()
	return _tints.get(handle, Color.WHITE)


## 多条变异合成因子:按 handle 升序逐分量相乘。
static func compose(handles: Array) -> Color:
	var sorted: Array = []
	var seen: Dictionary = {}
	for raw in handles:
		var handle := int(raw)
		if handle <= 0 or seen.has(handle):
			continue
		seen[handle] = true
		sorted.append(handle)
	sorted.sort()
	var out := Color.WHITE
	for handle in sorted:
		out = apply_color(out, tint_of(handle))
	return out


## Bridge 的 get_player_mutations_json() → 合成因子;坏 JSON/空列表 = WHITE。
static func from_json(raw: String) -> Color:
	if raw.strip_edges() == "":
		return Color.WHITE
	var parsed = JSON.parse_string(raw)
	if not (parsed is Array):
		return Color.WHITE
	var handles: Array = []
	for row in parsed:
		if row is Dictionary:
			handles.append(int(row.get("id", 0)))
	return compose(handles)


## 阵营底色 × 变异色(相乘,不是覆盖);空变异列表原样返回基底。
static func apply_to(base: Color, handles: Array) -> Color:
	return apply_color(base, compose(handles))


## 逐分量相乘;alpha 跟随基底,避免染色改变死亡淡出。
static func apply_color(base: Color, tint: Color) -> Color:
	return Color(base.r * tint.r, base.g * tint.g, base.b * tint.b, base.a)


## 首次调用扫描 data/mutations;tint 缺省/格式错误的行按无色处理。
static func _ensure_catalog() -> void:
	if _loaded:
		return
	_loaded = true
	for file in DirAccess.get_files_at(DATA_DIR):
		if not file.ends_with(".json"):
			continue
		var parsed = JSON.parse_string(
			FileAccess.get_file_as_string(DATA_DIR.path_join(file)))
		if not (parsed is Dictionary):
			continue
		var handle := int(parsed.get("handle", 0))
		var rgb = parsed.get("tint", null)
		if handle <= 0 or not (rgb is Array) or rgb.size() != 3:
			continue
		if not (rgb[0] is float or rgb[0] is int) \
				or not (rgb[1] is float or rgb[1] is int) \
				or not (rgb[2] is float or rgb[2] is int):
			continue
		_tints[handle] = Color(float(rgb[0]), float(rgb[1]), float(rgb[2]))
