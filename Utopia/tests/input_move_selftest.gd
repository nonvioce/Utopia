extends SceneTree
## 输入移动回归:轻点 1 格、按住 6 格前瞻、松开只取消前瞻、面板强制停步。
## 用 stub bridge 记录命令,不启动模拟/渲染;CI 以 --headless --script 运行。

class Stub:
	var cell := Vector2i(10, 10)
	var calls: Array = []

	func get_player_cell() -> Vector2i:
		return cell

	func move_to(x: int, y: int) -> void:
		calls.append(Vector2i(x, y))

	func stop_move() -> void:
		calls.append(Vector2i(-999999, -999999))


func _init() -> void:
	var router = load("res://src/Game/input/InputRouter.gd").new()
	var stub := Stub.new()
	router.bridge = stub

	# 1) 轻点:只发 1 格;松开不 StopMove。
	router._update_movement(1, 0, 0.0)
	router._update_movement(0, 0, 0.0)
	if stub.calls.size() != 1 or stub.calls[0] != Vector2i(11, 10):
		_fail("tap calls=%s" % [stub.calls])

	# 2) 按住:先 1 格,超过 hold delay 发 6 格前瞻;松开 StopMove。
	stub.calls.clear()
	router._last_move_dir = -1
	router._update_movement(1, 0, 0.0)
	router._update_movement(1, 0, 0.2)
	router._update_movement(0, 0, 0.0)
	if stub.calls.size() != 3 \
			or stub.calls[0] != Vector2i(11, 10) \
			or stub.calls[1] != Vector2i(16, 10) \
			or stub.calls[2] != Vector2i(-999999, -999999):
		_fail("hold calls=%s" % [stub.calls])

	# 3) 面板打开/禁用输入:force StopMove 必须取消前瞻路径。
	stub.calls.clear()
	router._last_move_dir = 1
	router._move_lookahead = true
	router._stop_move(true)
	if stub.calls.size() != 1 or stub.calls[0] != Vector2i(-999999, -999999):
		_fail("panel stop calls=%s" % [stub.calls])

	print("[InputMoveSelftest] OK")
	quit(0)


func _fail(msg: String) -> void:
	push_error("[InputMoveSelftest] FAIL " + msg)
	quit(1)
