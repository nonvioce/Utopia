extends SceneTree
## B5-b 变异可见性回归:JSON → 显示文本行 / 空状态 / 获得提示。
## CI 以 --headless --script 运行,不启动模拟/渲染。

func _init() -> void:
	var view = load("res://src/Game/ui/MutationView.gd")
	if view == null:
		_fail("MutationView.gd 缺失")
		return

	var json := '[{"id":5,"string_id":"mutation:thick_hide","name":"厚皮","source":1},' \
		+ '{"id":4,"string_id":"mutation:night_eyes","name":"夜眼","source":0}]'
	var lines: Array = view.display_lines(json)
	if lines.size() != 2:
		_fail("两条变异应生成 2 行,实际 %d" % lines.size())
		return
	if str(lines[0]) != "厚皮 ×1":
		_fail("第 1 行=%s" % str(lines[0]))
	if str(lines[1]) != "夜眼 ×1":
		_fail("第 2 行=%s" % str(lines[1]))

	# 空列表/坏 JSON 必须给出明确文案,不能返回空串或空数组。
	for raw in ["[]", "", "null", "{}"]:
		var empty: Array = view.display_lines(raw)
		if empty.size() != 1 or str(empty[0]) != "无变异":
			_fail("空状态(%s)=%s" % [raw, str(empty)])

	# 名称缺失的行不生成半截文本。
	var unnamed: Array = view.display_lines('[{"id":3,"name":""}]')
	if unnamed.size() != 1 or str(unnamed[0]) != "无变异":
		_fail("无名变异=%s" % str(unnamed))

	# 获得提示走现有 toast 文案。
	if view.gained_toast(json, 5) != "你长出了：厚皮":
		_fail("获得提示=%s" % view.gained_toast(json, 5))
	if view.gained_toast(json, 99) != "":
		_fail("未知变异不应生成提示")

	print("[MutationViewSelftest] OK")
	quit(0)


func _fail(msg: String) -> void:
	push_error("[MutationViewSelftest] FAIL " + msg)
	quit(1)
