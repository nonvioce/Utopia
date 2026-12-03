extends SceneTree
## N-012a 装饰物图集回归:atlas rect 条目与注册表一一对应 / rect 落在图集内 /
## 尺寸与 size 一致(1×1=16×16、1×2=16×32)/ 旋转后取 rect 的宽高规则。
## 数据来源:assets/decor/decor_atlas.json + assets/decor/decor_atlas.png + data/decor/decor.json。
## 旋转规则与 DecorDto.FootprintW/H 一致:可旋转件的 90°/270°(rotation 为奇数)交换宽高。
## CI 以 --headless --script 运行,不启动模拟/渲染。

const ATLAS_JSON := "res://assets/decor/decor_atlas.json"
const ATLAS_PNG := "res://assets/decor/decor_atlas.png"
const DECOR_JSON := "res://data/decor/decor.json"
const CELL_PX := 16


func _init() -> void:
	var atlas = _load_json(ATLAS_JSON)
	if not (atlas is Dictionary):
		_fail("加载图集 JSON", ATLAS_JSON)
		return
	var entries = _load_json(DECOR_JSON)
	if not (entries is Array):
		_fail("加载注册表 JSON", DECOR_JSON)
		return
	var img := Image.load_from_file(ATLAS_PNG)
	if img == null or img.is_empty():
		_fail("加载图集 PNG", ATLAS_PNG)
		return

	if not _case_count(atlas, entries):
		return
	if not _case_bounds(atlas, img):
		return
	if not _case_sizes(atlas, entries):
		return
	if not _case_rotation(atlas, entries):
		return

	print("[DecorViewSelftest] OK")
	quit(0)


## 1) 图集 rect 条目数 == 注册表装饰条目数,且 id 集合完全一致。
func _case_count(atlas: Dictionary, entries: Array) -> bool:
	if atlas.size() != entries.size():
		return _fail("条目数一致", "atlas=%d registry=%d" % [atlas.size(), entries.size()])
	for entry in entries:
		var id := _entry_id(entry)
		if id == "" or not atlas.has(id):
			return _fail("条目数一致", "注册表 id 缺 rect: %s" % id)
	print("[DecorViewSelftest] 条目数一致_%d OK" % atlas.size())
	return true


## 2) 每个 rect 都在图集尺寸内:x/y 非负,且 x+w / y+h 不越界。
func _case_bounds(atlas: Dictionary, img: Image) -> bool:
	var width := img.get_width()
	var height := img.get_height()
	for id in atlas.keys():
		var rect = _rect_of(atlas, id)
		if rect == null:
			return _fail("rect 在图集内", "%s rect 非法" % id)
		var x: int = rect[0]
		var y: int = rect[1]
		var w: int = rect[2]
		var h: int = rect[3]
		if x < 0 or y < 0 or w <= 0 or h <= 0 \
				or x + w > width or y + h > height:
			return _fail("rect 在图集内", "%s rect=(%d,%d,%d,%d) atlas=%dx%d"
				% [id, x, y, w, h, width, height])
	print("[DecorViewSelftest] rect 在图集内_%dx%d OK" % [width, height])
	return true


## 3) rect 宽高与注册表 size 一致:1×1 = 16×16,1×2 = 16×32。
func _case_sizes(atlas: Dictionary, entries: Array) -> bool:
	var checked := 0
	for entry in entries:
		var id := _entry_id(entry)
		var grid = _grid_size(entry)
		if grid == null:
			return _fail("尺寸一致", "%s size 非法" % id)
		var rect = _rect_of(atlas, id)
		if rect == null:
			return _fail("尺寸一致", "%s rect 非法" % id)
		var want_w: int = int(grid[0]) * CELL_PX
		var want_h: int = int(grid[1]) * CELL_PX
		if int(rect[2]) != want_w or int(rect[3]) != want_h:
			return _fail("尺寸一致", "%s size=%s rect=%dx%d want=%dx%d"
				% [id, str(entry.get("size", "")), int(rect[2]), int(rect[3]),
					want_w, want_h])
		checked += 1
	print("[DecorViewSelftest] 尺寸一致_%d件 OK" % checked)
	return true


## 4) 旋转后取 rect:1×1 旋转不变;可旋转 1×2 的 90°/270° 宽高互换。
##    注册表必须真的有可旋转的 1×2 件,否则本用例无意义(落回 1 条可证伪断言)。
func _case_rotation(atlas: Dictionary, entries: Array) -> bool:
	var rots_1x2 := 0
	var rots_1x1 := 0
	var seen_1x2 := ""
	for entry in entries:
		var id := _entry_id(entry)
		var grid = _grid_size(entry)
		if grid == null:
			return _fail("旋转取 rect", "%s size 非法" % id)
		var rect = _rect_of(atlas, id)
		if rect == null:
			return _fail("旋转取 rect", "%s rect 非法" % id)
		var rotatable: bool = bool(entry.get("rotatable", false))
		var base_w: int = int(rect[2])
		var base_h: int = int(rect[3])
		for rot in range(4):
			var got = _rotated_rect(rect, rotatable, rot)
			var swap: bool = rotatable and (rot & 1) == 1
			var want_w: int = base_h if swap else base_w
			var want_h: int = base_w if swap else base_h
			if int(got[2]) != want_w or int(got[3]) != want_h:
				return _fail("旋转取 rect", "%s rot=%d got=%dx%d want=%dx%d"
					% [id, rot, int(got[2]), int(got[3]), want_w, want_h])
		if int(grid[0]) == 1 and int(grid[1]) == 2 and rotatable:
			rots_1x2 += 1
			if seen_1x2 == "":
				seen_1x2 = id
		if int(grid[0]) == 1 and int(grid[1]) == 1 and rotatable:
			rots_1x1 += 1
	if rots_1x2 == 0:
		return _fail("旋转取 rect", "注册表没有可旋转的 1×2 件")
	if rots_1x1 == 0:
		return _fail("旋转取 rect", "注册表没有可旋转的 1×1 件")
	# 显式锁定一件可旋转 1×2:竖放 16×32,横放 32×16,转两次回到 16×32。
	var base = _rect_of(atlas, seen_1x2)
	if int(base[2]) != 16 or int(base[3]) != 32:
		return _fail("旋转取 rect", "%s 基础 rect 应为 16×32" % seen_1x2)
	if int(_rotated_rect(base, true, 1)[2]) != 32 \
			or int(_rotated_rect(base, true, 1)[3]) != 16:
		return _fail("旋转取 rect", "%s rot=1 应交换为 32×16" % seen_1x2)
	if int(_rotated_rect(base, true, 2)[2]) != 16 \
			or int(_rotated_rect(base, true, 2)[3]) != 32:
		return _fail("旋转取 rect", "%s rot=2 应回到 16×32" % seen_1x2)
	print("[DecorViewSelftest] 旋转取 rect_1×2=%d/1×1=%d OK" % [rots_1x2, rots_1x1])
	return true


## 与 DecorDto.FootprintW/H 同规则:可旋转且 rotation 为奇数时交换宽高。
func _rotated_rect(rect: Array, rotatable: bool, rotation: int) -> Array:
	if rotatable and (rotation & 1) == 1:
		return [rect[0], rect[1], rect[3], rect[2]]
	return [rect[0], rect[1], rect[2], rect[3]]


func _load_json(path: String):
	var text := FileAccess.get_file_as_string(path)
	if text == "":
		return null
	return JSON.parse_string(text)


func _entry_id(entry) -> String:
	if not (entry is Dictionary):
		return ""
	return str(entry.get("id", ""))


## "1x2" → [1, 2];非法返回 null。
func _grid_size(entry):
	if not (entry is Dictionary):
		return null
	var size := str(entry.get("size", ""))
	var parts := size.split("x")
	if parts.size() != 2 or not parts[0].is_valid_int() or not parts[1].is_valid_int():
		return null
	return [int(parts[0]), int(parts[1])]


## 取出 [x, y, w, h];字段缺失或非整数返回 null。
func _rect_of(atlas: Dictionary, id: String):
	if not atlas.has(id) or not (atlas[id] is Dictionary):
		return null
	var r: Dictionary = atlas[id]
	for key in ["x", "y", "w", "h"]:
		if not r.has(key):
			return null
		var v = r[key]
		if typeof(v) != TYPE_INT and typeof(v) != TYPE_FLOAT:
			return null
	return [int(r["x"]), int(r["y"]), int(r["w"]), int(r["h"])]


func _fail(title: String, detail: String = "") -> bool:
	push_error("[DecorViewSelftest] FAIL %s: %s" % [title, detail])
	quit(1)
	return false
