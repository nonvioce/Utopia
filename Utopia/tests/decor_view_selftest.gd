extends SceneTree
## N-012a 装饰物图集/表现层回归:图集 rect 条目与注册表一一对应 / rect 落在图集内 /
## 尺寸与 size 一致(1×1=16×16、1×2=16×32)/ DecorRender.atlas_rect 四向取 rect。
## 数据来源:assets/decor/decor_atlas.json + assets/decor/decor_atlas.png + data/decor/decor.json。
## 旋转规则与 DecorDto.FootprintW/H 一致:可旋转件的 90°/270°(rotation 为奇数)交换宽高。
## 注意:atlas_rect 的 rotation 参数是四分之一圈 0..3(与 SimCore 朝向一致),
## 0/1/2/3 分别对应 0°/90°/180°/270°;这里直接调用生产函数,不复制旋转规则。
## CI 以 --headless --script 运行,不启动模拟/渲染。

const ATLAS_JSON := "res://assets/decor/decor_atlas.json"
const ATLAS_PNG := "res://assets/decor/decor_atlas.png"
const DECOR_JSON := "res://data/decor/decor.json"
const VIEW_SCRIPT := "res://src/Game/world/DecorRender.gd"
const DECOR_FILTER := preload("res://src/Game/ui/DecorFilter.gd")
const AMBIENT_CURVE := preload("res://src/Game/world/AmbientCurve.gd")
const CELL_PX := 16
const EXPECTED_DECOR := 22  # N-012b:10 + 12
## 夜间柔光阈值「规格值」:写死在本文件,绝不由被测脚本反查——
## 用实现自己的常量当输入再断言输出为 0 是恒真的伪断言(Q5)。
## 注释写 0.45,DecorRender.gd 的 GLOW_DARK_LUMA 就必须是 0.45。
const GLOW_DARK_LUMA := 0.45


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
	var view_script = load(VIEW_SCRIPT)
	if view_script == null:
		_fail("加载 DecorRender.gd", VIEW_SCRIPT)
		return
	var render = view_script.new()
	render.setup(null) # 绑定 z_index=Z_DECOR 并载入图集/注册表

	if not _case_layer_order(render, view_script):
		return
	if not _case_count(atlas, entries, render):
		return
	if not _case_bounds(atlas, img):
		return
	if not _case_sizes(entries, render):
		return
	if not _case_rotation(render, entries):
		return
	if not _case_filter(entries):
		return
	if not _case_glow(render):
		return

	render.free()
	print("[DecorViewSelftest] OK")
	quit(0)


## 0) 层序:生产函数 layer_order_ok() 必须为真,且脚本常量本身满足
##    地形 < 装饰 < 采集物、装饰 < 角色;实例 z_index 绑定 Z_DECOR(不是别的层)。
## 可证伪性:把 Z_DECOR 改成 -200(低于地形)后,layer_order_ok() 与常量断言同时失败。
func _case_layer_order(render, view_script) -> bool:
	if not render.layer_order_ok():
		return _fail("层序", "DecorRender.layer_order_ok() 为 false")
	var consts: Dictionary = view_script.get_script_constant_map()
	for key in ["Z_BLOCK", "Z_DECOR", "Z_GATHERABLE", "Z_ACTOR"]:
		if not consts.has(key):
			return _fail("层序", "缺少常量 %s" % key)
	var zb := int(consts["Z_BLOCK"])
	var zd := int(consts["Z_DECOR"])
	var zg := int(consts["Z_GATHERABLE"])
	var za := int(consts["Z_ACTOR"])
	if not (zb < zd and zd < zg and zd < za):
		return _fail("层序", "常量顺序错误: block=%d decor=%d gatherable=%d actor=%d"
			% [zb, zd, zg, za])
	if render.z_index != zd:
		return _fail("层序", "实例 z_index=%d 未绑定 Z_DECOR=%d" % [render.z_index, zd])
	print("[DecorViewSelftest] 层序 block=%d < decor=%d < gatherable=%d/actor=%d OK"
		% [zb, zd, zg, za])
	return true


## 1) 图集 rect 条目数 == 注册表装饰条目数,id 集合完全一致,且 DecorRender 真载入。
func _case_count(atlas: Dictionary, entries: Array, render) -> bool:
	if entries.size() != EXPECTED_DECOR:
		return _fail("条目数一致", "registry=%d expected=%d" % [entries.size(), EXPECTED_DECOR])
	if atlas.size() != entries.size():
		return _fail("条目数一致", "atlas=%d registry=%d" % [atlas.size(), entries.size()])
	if render.rect_count() != entries.size():
		return _fail("条目数一致", "DecorRender rect=%d registry=%d"
			% [render.rect_count(), entries.size()])
	for entry in entries:
		var id := _entry_id(entry)
		if id == "" or not atlas.has(id):
			return _fail("条目数一致", "注册表 id 缺 rect: %s" % id)
		if render.source_rect(id).size == Vector2.ZERO:
			return _fail("条目数一致", "DecorRender 未载入 rect: %s" % id)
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


## 3) DecorRender 载入的 rect 宽高与注册表 size 一致:1×1 = 16×16,1×2 = 16×32。
func _case_sizes(entries: Array, render) -> bool:
	var checked := 0
	for entry in entries:
		var id := _entry_id(entry)
		var grid = _grid_size(entry)
		if grid == null:
			return _fail("尺寸一致", "%s size 非法" % id)
		var src: Rect2 = render.source_rect(id)
		if src.size == Vector2.ZERO:
			return _fail("尺寸一致", "%s DecorRender 未载入 rect" % id)
		var want_w: int = int(grid[0]) * CELL_PX
		var want_h: int = int(grid[1]) * CELL_PX
		if int(src.size.x) != want_w or int(src.size.y) != want_h:
			return _fail("尺寸一致", "%s size=%s rect=%dx%d want=%dx%d"
				% [id, str(entry.get("size", "")), int(src.size.x), int(src.size.y),
					want_w, want_h])
		checked += 1
	print("[DecorViewSelftest] 尺寸一致_%d件 OK" % checked)
	return true


## 4) 直接调 DecorRender.atlas_rect 取四向(0/1/2/3 = 0°/90°/180°/270°):
##    1×1 四向完全相同;可旋转 1×2 在 90°/270° 宽高互换,0°/180° 保持 16×32。
##    注册表必须真的有可旋转的 1×2 与 1×1 件,否则本用例无意义。
## 可证伪性:删掉 DecorRender.atlas_rect 里的旋转分支后,1×2 的 rot=1/3 会返回
## 16×32 而不是 32×16,下面的 r90/r270 断言立即失败。
func _case_rotation(render, entries: Array) -> bool:
	var rots_1x2 := 0
	var rots_1x1 := 0
	var seen_1x2 := ""
	for entry in entries:
		var id := _entry_id(entry)
		var grid = _grid_size(entry)
		if grid == null:
			return _fail("旋转取 rect", "%s size 非法" % id)
		var rotatable: bool = bool(entry.get("rotatable", false))
		var base: Rect2 = render.atlas_rect(id, 0)
		if base.size == Vector2.ZERO:
			return _fail("旋转取 rect", "%s rect 非法" % id)
		var r90: Rect2 = render.atlas_rect(id, 1)
		var r180: Rect2 = render.atlas_rect(id, 2)
		var r270: Rect2 = render.atlas_rect(id, 3)
		var want_w: int = int(grid[0]) * CELL_PX
		var want_h: int = int(grid[1]) * CELL_PX
		if want_w == CELL_PX and want_h == CELL_PX:
			# 1×1:四个方向 rect 完全相同(位置与尺寸都不变)。
			if r90 != base or r180 != base or r270 != base:
				return _fail("旋转取 rect", "%s 1×1 四向应完全相同: base=%s r90=%s r180=%s r270=%s"
					% [id, str(base), str(r90), str(r180), str(r270)])
			if rotatable:
				rots_1x1 += 1
		elif want_w == CELL_PX and want_h == CELL_PX * 2:
			var want_v := Rect2(base.position, Vector2(CELL_PX, CELL_PX * 2))
			var want_h_rect := Rect2(base.position, Vector2(CELL_PX * 2, CELL_PX))
			if base != want_v:
				return _fail("旋转取 rect", "%s 基础 rect 应为 16×32: %s" % [id, str(base)])
			if r180 != want_v:
				return _fail("旋转取 rect", "%s rot=2(180°)应保持 16×32: %s"
					% [id, str(r180)])
			if rotatable:
				if r90 != want_h_rect or r270 != want_h_rect:
					return _fail("旋转取 rect",
						"%s 可旋转 1×2 的 90°/270° 应交换为 32×16: r90=%s r270=%s"
						% [id, str(r90), str(r270)])
				rots_1x2 += 1
				if seen_1x2 == "":
					seen_1x2 = id
			elif r90 != want_v or r270 != want_v:
				return _fail("旋转取 rect", "%s 不可旋转 1×2 四向应不变: r90=%s r270=%s"
					% [id, str(r90), str(r270)])
		else:
			return _fail("旋转取 rect", "%s 未预期 size=%s" % [id, str(entry.get("size", ""))])
	if rots_1x2 == 0:
		return _fail("旋转取 rect", "注册表没有可旋转的 1×2 件")
	if rots_1x1 == 0:
		return _fail("旋转取 rect", "注册表没有可旋转的 1×1 件")
	# 显式锁定一件可旋转 1×2:竖放 16×32,横放 32×16,转两次回到 16×32。
	var lock: Rect2 = render.atlas_rect(seen_1x2, 0)
	if int(lock.size.x) != 16 or int(lock.size.y) != 32:
		return _fail("旋转取 rect", "%s 基础 rect 应为 16×32" % seen_1x2)
	if int(render.atlas_rect(seen_1x2, 1).size.x) != 32 \
			or int(render.atlas_rect(seen_1x2, 1).size.y) != 16:
		return _fail("旋转取 rect", "%s rot=1(90°)应交换为 32×16" % seen_1x2)
	if int(render.atlas_rect(seen_1x2, 2).size.x) != 16 \
			or int(render.atlas_rect(seen_1x2, 2).size.y) != 32:
		return _fail("旋转取 rect", "%s rot=2(180°)应回到 16×32" % seen_1x2)
	# N-012b 新件锁:可旋转 1×2 市集棚横竖互换,不可旋转 1×1 烛台四向不变。
	var stall: Rect2 = render.atlas_rect("decor:market_stall", 0)
	if stall.size != Vector2(16, 32):
		return _fail("旋转取 rect", "decor:market_stall 基础 rect 应为 16×32: %s" % str(stall))
	if render.atlas_rect("decor:market_stall", 1).size != Vector2(32, 16):
		return _fail("旋转取 rect", "decor:market_stall rot=1 应交换为 32×16")
	var candle: Rect2 = render.atlas_rect("decor:candlestick", 0)
	for rot in [1, 2, 3]:
		if render.atlas_rect("decor:candlestick", rot) != candle:
			return _fail("旋转取 rect", "decor:candlestick 1×1 四向应相同(rot=%d)" % rot)
	print("[DecorViewSelftest] 旋转取 rect_1×2=%d/1×1=%d OK" % [rots_1x2, rots_1x1])
	return true


## 5) 分类筛选纯函数:全部 22;功能/观赏/主题分别为 7/8/7;
##    主题包含通用 theme 与镇子 theme_town;三类互不重叠且并集 == 全部。
## 可证伪性:把 theme 分支改成只匹配 "theme" 后,主题只剩 2 件,断言立即失败。
func _case_filter(entries: Array) -> bool:
	var all_ids: Array = DECOR_FILTER.filter_by_category(entries, "all")
	if all_ids.size() != EXPECTED_DECOR:
		return _fail("分类筛选", "all=%d expected=%d" % [all_ids.size(), EXPECTED_DECOR])
	var seen := {}
	for id in all_ids:
		if seen.has(id):
			return _fail("分类筛选", "all 含重复 id: %s" % id)
		seen[id] = true
	var func_ids: Array = DECOR_FILTER.filter_by_category(entries, "functional")
	var dec_ids: Array = DECOR_FILTER.filter_by_category(entries, "decorative")
	var theme_ids: Array = DECOR_FILTER.filter_by_category(entries, "theme")
	if func_ids.size() != 7 or dec_ids.size() != 8 or theme_ids.size() != 7:
		return _fail("分类筛选", "功能/观赏/主题=%d/%d/%d,期望 7/8/7"
			% [func_ids.size(), dec_ids.size(), theme_ids.size()])
	for pair in [["decor:candlestick", func_ids], ["decor:water_vat", dec_ids],
			["decor:wood_sign", theme_ids], ["decor:market_stall", theme_ids]]:
		if not (pair[1] as Array).has(pair[0]):
			return _fail("分类筛选", "%s 应在对应分类里" % pair[0])
	if theme_ids.has("decor:torch"):
		return _fail("分类筛选", "decor:torch 不应出现在主题分类")
	var union := {}
	for group in [func_ids, dec_ids, theme_ids]:
		for id in group:
			if union.has(id):
				return _fail("分类筛选", "分类重叠: %s" % id)
			union[id] = true
	if union.size() != all_ids.size():
		return _fail("分类筛选", "三类并集 %d != 全部 %d" % [union.size(), all_ids.size()])
	print("[DecorViewSelftest] 分类筛选 all=22 功能=7 观赏=8 主题=7 OK")
	return true


## 6) 夜间柔光:阈值 0.45 是白天/夜间的唯一开关;所有期望值写死在本文件,
##    不再「调用被测函数取阈值再与自身比较」(那是恒真的伪断言,Q5)。
## 可证伪性(改坏哪一行 → 哪条断言红):
##   - 被测点 A:DecorRender.gd `const GLOW_DARK_LUMA := 0.45` 改成 `0.0`
##     → 「实现常量 == 0.45」「glow_visible(0.2) 应为 true」「luma=0.2 应 >0」
##       「真实深夜 >0」全红。
##   - 被测点 B:DecorRender.gd `glow_visible()` 的
##     `return luma < GLOW_DARK_LUMA` 改坏成 `return luma < 0.0`
##     (即评审示例「luma < 0.35 → luma < 0.0」,本分支实际阈值是 0.45)
##     → 同上,夜间断言全红。
##   - 旧注释称「去掉阈值后白天会 >0,第一条断言失败」与 clampf 实现矛盾(白天仍为 0),
##     本用例已更正:改坏阈值会让「夜间」塌成 0,而不是让白天 >0。
## 注释与实现一致:注释写 0.45,DecorRender.gd:26 的常量就必须是 0.45(断言 ① 守护)。
func _case_glow(render) -> bool:
	# ① 实现常量必须等于写死的规格值(读实现来「核对」,不是拿它当期望值)。
	var impl_threshold := float(render.get_script().get_script_constant_map()["GLOW_DARK_LUMA"])
	if impl_threshold != GLOW_DARK_LUMA:
		return _fail("夜间柔光", "DecorRender GLOW_DARK_LUMA=%.3f,规格为 %.2f"
			% [impl_threshold, GLOW_DARK_LUMA])
	# ② 阈值判断两侧:0.45 以下启用、阈值处/白天关闭;越暗越强;energy=0 恒 0。
	#    被测点 B:DecorRender.gd glow_visible() 的 `return luma < GLOW_DARK_LUMA`。
	if not render.glow_visible(0.2):
		return _fail("夜间柔光", "glow_visible(0.2) 应为 true(0.2 < 0.45)")
	if render.glow_visible(GLOW_DARK_LUMA) or render.glow_visible(1.0):
		return _fail("夜间柔光", "阈值 0.45 与白天 1.0 不应启用柔光")
	if render.glow_strength(1.0, 80) != 0.0:
		return _fail("夜间柔光", "白天 luma=1.0 应为 0")
	if render.glow_strength(GLOW_DARK_LUMA, 80) != 0.0:
		return _fail("夜间柔光", "阈值 0.45 处应恰为 0")
	var night: float = render.glow_strength(0.2, 80)
	if night <= 0.0:
		return _fail("夜间柔光", "luma=0.2(<0.45)应 >0:阈值判断改坏会让柔光恒为 0")
	if render.glow_strength(0.1, 80) < night:
		return _fail("夜间柔光", "更暗时强度不应下降")
	if render.glow_strength(0.1, 0) != 0.0:
		return _fail("夜间柔光", "energy=0 应恒为 0")
	# ③ 真实昼夜曲线复核(期望符号写死,不拿被测函数输出当期望值):
	#    白天 1500 tick / 深夜 6375 tick 的 luma 必须落在 0.45 两侧,断言才有意义。
	var day_luma := AMBIENT_CURVE.luma(AMBIENT_CURVE.final_ambient(1500, true, 0))
	var night_luma := AMBIENT_CURVE.luma(AMBIENT_CURVE.final_ambient(6375, true, 0))
	if day_luma <= GLOW_DARK_LUMA or night_luma >= GLOW_DARK_LUMA:
		return _fail("夜间柔光", "真实昼夜 luma 未跨越阈值 %.2f: day=%.3f night=%.3f"
			% [GLOW_DARK_LUMA, day_luma, night_luma])
	if render.glow_strength(day_luma, 80) != 0.0:
		return _fail("夜间柔光", "真实白天 luma=%.3f 应为 0" % day_luma)
	if render.glow_strength(night_luma, 80) <= 0.0:
		return _fail("夜间柔光", "真实深夜 luma=%.3f 应 >0:阈值改坏后塌成 0" % night_luma)
	print("[DecorViewSelftest] 夜间柔光 阈值=%.2f day=%.3f night=%.3f OK"
		% [GLOW_DARK_LUMA, day_luma, night_luma])
	return true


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
