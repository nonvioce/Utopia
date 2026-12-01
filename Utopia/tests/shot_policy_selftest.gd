extends SceneTree
## 截图叠层策略回归(N-015a):带 `--shot` 时默认隐藏悬停叠层,`--shot-debug` 显式打开,
## 普通玩法保持可见。CI 以 --headless --script 运行,不启动模拟/渲染。

func _init() -> void:
	var policy = load("res://src/Game/main/ShotPolicy.gd")

	# 1) 普通玩法(无 --shot):叠层必须可见。删掉 ShotPolicy.overlay_visible 的
	#    `if shot_path == "": return true` 这两行(或改成 return false)本条会红。
	if policy.overlay_visible("", false) != true:
		_fail("普通玩法叠层应可见")
	print("[ShotPolicySelftest] 普通玩法_叠层可见 OK")

	# 2) 截图模式默认:叠层必须隐藏。删掉结尾的 `return shot_debug`(改成 return true)
	#    或删掉前面的 return true 之外的分支逻辑,本条会红。
	if policy.overlay_visible("/tmp/a.png", false) != false:
		_fail("截图模式默认应隐藏叠层")
	print("[ShotPolicySelftest] 截图模式_默认隐藏叠层 OK")

	# 3) 截图 + --shot-debug:显式打开。把 `return shot_debug` 改成 `return false`
	#    或忽略 shot_debug 参数,本条会红。
	if policy.overlay_visible("/tmp/a.png", true) != true:
		_fail("截图模式显式开调试应可见")
	print("[ShotPolicySelftest] 截图模式_显式开调试可见 OK")

	print("OK")
	quit(0)


func _fail(msg: String) -> void:
	push_error("[ShotPolicySelftest] FAIL " + msg)
	quit(1)
