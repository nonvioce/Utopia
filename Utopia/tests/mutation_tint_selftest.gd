extends SceneTree
## B5-d 变异外观回归:json tint → 单条生效 / 多条叠加顺序无关 / 空列表不改原色。
## 颜色完全来自 data/mutations/*.json,本测试不维护任何变异名或句柄常量。
## CI 以 --headless --script 运行,不启动模拟/渲染。

const TINT_SCRIPT := "res://src/Game/shared/MutationTint.gd"
const TINT_DIR := "res://data/mutations"


func _init() -> void:
	var tint = load(TINT_SCRIPT)
	if tint == null:
		_fail("变异染色_单条生效", "MutationTint.gd 缺失")
		return

	# 1) 单条:夜眼(handle/ tint 均从 json 读取)→ 合成色 == json 配置色。
	var night := _load_def("night_eyes.json")
	var night_tint := _tint_array(night)
	if night_tint.is_empty():
		_fail("变异染色_单条生效", "night_eyes.json 缺 tint[3]")
		return
	var night_handle := int(night.get("handle", 0))
	if night_handle <= 0:
		_fail("变异染色_单条生效", "night_eyes.json 缺 handle")
		return
	var want_single := _to_color(night_tint)
	var got_single: Color = tint.compose([night_handle])
	if not _near(got_single, want_single, 0.001):
		_fail("变异染色_单条生效", "handle=%d got=%s want=%s"
			% [night_handle, str(got_single), str(want_single)])
	print("[MutationTintSelftest] 变异染色_单条生效 OK")

	# 2) 多条:取 3 条带 tint 的变异,任意顺序结果一致(实现按 handle 升序相乘)。
	var handles: Array = []
	for file in ["feral_fury.json", "iron_blood.json", "night_eyes.json"]:
		var def := _load_def(file)
		if _tint_array(def).is_empty():
			_fail("变异染色_多条叠加顺序无关", "%s 缺 tint[3]" % file)
			return
		var h := int(def.get("handle", 0))
		if h <= 0:
			_fail("变异染色_多条叠加顺序无关", "%s 缺 handle" % file)
			return
		handles.append(h)
	var base: Color = tint.compose(handles)
	for order in [
		[handles[2], handles[0], handles[1]],
		[handles[1], handles[2], handles[0]],
	]:
		var other: Color = tint.compose(order)
		if not _near(other, base, 0.0):
			_fail("变异染色_多条叠加顺序无关", "order=%s got=%s base=%s"
				% [str(order), str(other), str(base)])
	print("[MutationTintSelftest] 变异染色_多条叠加顺序无关 OK")

	# 3) 空列表 = Color.WHITE(乘上去不改变阵营底色);并证明是相乘而非覆盖。
	var empty: Color = tint.compose([])
	var empty_json: Color = tint.from_json("[]")
	if not _near(empty, Color.WHITE, 0.0) or not _near(empty_json, Color.WHITE, 0.0):
		_fail("变异染色_无变异不改变原色", "compose([])=%s from_json([])=%s"
			% [str(empty), str(empty_json)])
		return
	var faction := Color(1.0, 0.9, 0.7)
	var applied: Color = tint.apply_to(faction, [night_handle])
	var want_applied := faction * want_single
	if not _near(applied, want_applied, 0.001):
		_fail("变异染色_无变异不改变原色", "阵营色×变异色 got=%s want=%s"
			% [str(applied), str(want_applied)])
	if _near(applied, want_single, 0.001):
		_fail("变异染色_无变异不改变原色", "实现了覆盖而非相乘: %s" % str(applied))
	if not _near(tint.apply_to(faction, []), faction, 0.0):
		_fail("变异染色_无变异不改变原色", "空变异改变了阵营色")
	print("[MutationTintSelftest] 变异染色_无变异不改变原色 OK")

	print("[MutationTintSelftest] OK")
	quit(0)


func _load_def(file: String) -> Dictionary:
	if not FileAccess.file_exists(TINT_DIR.path_join(file)):
		return {}
	var parsed = JSON.parse_string(FileAccess.get_file_as_string(TINT_DIR.path_join(file)))
	return parsed if parsed is Dictionary else {}


func _tint_array(def: Dictionary) -> Array:
	var raw = def.get("tint", null)
	if not (raw is Array) or raw.size() != 3:
		return []
	for v in raw:
		if not (v is float or v is int):
			return []
	return raw


func _to_color(rgb: Array) -> Color:
	return Color(float(rgb[0]), float(rgb[1]), float(rgb[2]))


func _near(a: Color, b: Color, eps: float) -> bool:
	return absf(a.r - b.r) <= eps and absf(a.g - b.g) <= eps \
		and absf(a.b - b.b) <= eps and absf(a.a - b.a) <= eps


func _fail(case_name: String, msg: String) -> void:
	push_error("[MutationTintSelftest] FAIL %s: %s" % [case_name, msg])
	quit(1)
