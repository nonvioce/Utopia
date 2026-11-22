extends RefCounted
## B4-f 机器通电可视化:把 data/appearance/machine_tint.json 的配色合成为乘色因子。
## 纯函数实现,不持有 SimCore 对象;机器 id/role 一律来自数据表,本文件不写死任何一条。
##
## 规则(与测试/文档一致):
##   1. 按 id 或 role 查表,id 优先;两者都没命中 → Color.WHITE;
##   2. off/on 为 RGB 乘色因子(0..2,超出裁剪),逐分量相乘,alpha 跟随基底;
##   3. 线缆颜色表 wire_colors 给出「基色」(绝对值,不是因子),未知 key → WHITE。

const DATA_PATH := "res://data/appearance/machine_tint.json"

static var _by_id: Dictionary = {}
static var _by_role: Dictionary = {}
static var _wire_colors: Dictionary = {}
static var _loaded := false


## 机器断电/通电的乘色因子;未配置的 id/role 返回 WHITE(不改原色)。
static func factor_for(key: String, powered: bool) -> Color:
	_ensure_catalog()
	var entry = _by_id.get(key, null)
	if entry == null:
		entry = _by_role.get(key, null)
	if entry == null:
		return Color.WHITE
	return entry["on"] if powered else entry["off"]


## 底色 × 通电因子(相乘,不是覆盖);alpha 跟随基底。
static func apply(base: Color, key: String, powered: bool) -> Color:
	return apply_color(base, factor_for(key, powered))


## 逐分量相乘;alpha 跟随基底,避免染色改变状态边框/淡出。
static func apply_color(base: Color, tint: Color) -> Color:
	return Color(base.r * tint.r, base.g * tint.g, base.b * tint.b, base.a)


## 染色线缆的基色(绝对值);未知颜色 key 返回 WHITE。
static func wire_base(key: String) -> Color:
	_ensure_catalog()
	return _wire_colors.get(key, Color.WHITE)


## 该线缆颜色是否有配置基色(用于避免缺配置时把默认线缆刷白)。
static func has_wire_color(key: String) -> bool:
	_ensure_catalog()
	return _wire_colors.has(key)


## 首次调用读取配置;坏行跳过,不影响其它机器,也不把整张表刷成灰色。
## 只有整表解析完成才置 _loaded:文件缺失/解析失败时下次调用重试,不把空表缓存成「已加载」。
static func _ensure_catalog() -> void:
	if _loaded:
		return
	if not FileAccess.file_exists(DATA_PATH):
		return
	var parsed = JSON.parse_string(FileAccess.get_file_as_string(DATA_PATH))
	if not (parsed is Dictionary):
		return
	var machines = parsed.get("machines", null)
	if machines is Array:
		for row in machines:
			if not (row is Dictionary):
				continue
			var off := _rgb(row.get("off", null))
			var on := _rgb(row.get("on", null))
			if off.is_empty() or on.is_empty():
				continue
			var entry := {"off": _to_color(off), "on": _to_color(on)}
			var id := str(row.get("id", ""))
			if id != "":
				_by_id[id] = entry
			var role := str(row.get("role", ""))
			if role != "":
				_by_role[role] = entry
	var wires = parsed.get("wire_colors", null)
	if wires is Array:
		for row in wires:
			if not (row is Dictionary):
				continue
			var key := str(row.get("key", ""))
			var base := _rgb(row.get("base", null))
			if key == "" or base.is_empty():
				continue
			_wire_colors[key] = _to_color(base)
	_loaded = true


## 长度 3 的数字数组 → 裁剪后的 0..2 浮点数组;非法返回空数组。
static func _rgb(raw) -> Array:
	if not (raw is Array) or raw.size() != 3:
		return []
	var out: Array = []
	for v in raw:
		if not (v is float or v is int):
			return []
		out.append(clampf(float(v), 0.0, 2.0))
	return out


static func _to_color(rgb: Array) -> Color:
	return Color(float(rgb[0]), float(rgb[1]), float(rgb[2]))
