extends SceneTree
## B6-a 外观乘色回归:预设色 × 基础色逐通道相乘(四舍五入)/ 边界 0 与 255 / 预设 0 不改色。
## 颜色与名称全部来自 data/appearance/presets.json,本测试只写死期望的整数结果。
## CI 以 --headless --script 运行,不启动模拟/渲染。

const TINT_SCRIPT := "res://src/Game/shared/AppearanceTint.gd"
const PRESETS_PATH := "res://data/appearance/presets.json"


func _init() -> void:
	var tint = load(TINT_SCRIPT)
	if tint == null:
		_fail("外观乘色_三通道正确", "AppearanceTint.gd 缺失")
		return
	var parsed = JSON.parse_string(FileAccess.get_file_as_string(PRESETS_PATH))
	if not (parsed is Dictionary) or not (parsed.get("presets", null) is Array):
		_fail("外观乘色_三通道正确", "presets.json 缺 presets 数组")
		return
	var count: int = tint.preset_count()
	if count != 5:
		_fail("外观乘色_三通道正确", "预设数 got=%d want=5" % count)
		return

	# 1) 三通道:两组具体数值,逐通道 base*c/255 四舍五入。
	if not _expect_rgb(tint, "外观乘色_三通道正确", 1, [200, 100, 50], [166, 87, 46]):
		return
	if not _expect_rgb(tint, "外观乘色_三通道正确", 2, [17, 128, 254], [16, 89, 159]):
		return
	if not _expect_rgb(tint, "外观乘色_三通道正确", 3, [255, 255, 255], [137, 135, 143]):
		return
	print("[AppearanceTintSelftest] 外观乘色_三通道正确 OK")

	# 2) 边界:0 恒为 0,255×255 仍为 255,255×0 为 0,1×128 四舍五入到 1。
	var cases := [
		[0, 123, 0], [255, 255, 255], [255, 0, 0], [1, 128, 1], [1, 127, 0],
	]
	for row in cases:
		var got: int = tint.mix_channel(row[0], row[1])
		if got != row[2]:
			_fail("外观乘色_边界0与255", "mix_channel(%d,%d)=%d want=%d"
				% [row[0], row[1], got, row[2]])
			return
	print("[AppearanceTintSelftest] 外观乘色_边界0与255 OK")

	# 3) 预设 0 = 默认/无换色:乘色结果逐通道等于基础色。
	var base := [200, 100, 50]
	var preset0: Array = tint.preset_rgb(0)
	if preset0 != [255, 255, 255]:
		_fail("外观乘色_默认不改色", "预设 0 应为白色,got=%s" % str(preset0))
		return
	if tint.compose_rgb(base, preset0) != base:
		_fail("外观乘色_默认不改色", "compose_rgb 改变了基础色: %s"
			% str(tint.compose_rgb(base, preset0)))
		return
	var color := Color(0.8, 0.4, 0.2)
	var applied: Color = tint.apply_to(color, 0)
	if not _near(applied, color, 0.000001):
		_fail("外观乘色_默认不改色", "apply_to 改变了基础色: %s" % str(applied))
		return
	# 非零预设必须真的改变颜色(证明走的是乘色,不是空操作)。
	if _near(tint.apply_to(color, 3), color, 0.000001):
		_fail("外观乘色_默认不改色", "预设 3 未改变颜色")
		return
	if tint.preset_name(3).strip_edges() == "":
		_fail("外观乘色_默认不改色", "预设 3 缺古风名")
		return
	print("[AppearanceTintSelftest] 外观乘色_默认不改色 OK")

	print("[AppearanceTintSelftest] OK")
	quit(0)


func _expect_rgb(tint, case_name: String, preset: int, base: Array, want: Array) -> bool:
	var preset_rgb: Array = tint.preset_rgb(preset)
	var got: Array = tint.compose_rgb(base, preset_rgb)
	if got != want:
		_fail(case_name, "预设 %d base=%s preset=%s got=%s want=%s"
			% [preset, str(base), str(preset_rgb), str(got), str(want)])
		return false
	return true


func _near(a: Color, b: Color, eps: float) -> bool:
	return absf(a.r - b.r) <= eps and absf(a.g - b.g) <= eps \
		and absf(a.b - b.b) <= eps and absf(a.a - b.a) <= eps


func _fail(case_name: String, msg: String) -> void:
	push_error("[AppearanceTintSelftest] FAIL %s: %s" % [case_name, msg])
	quit(1)
