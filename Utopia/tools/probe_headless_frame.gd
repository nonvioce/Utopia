extends SceneTree

## 无头帧探针：验证当前运行环境能不能从根视口读回一帧真实画面。
##
## 用法（headless，本 NAS 的默认场景）：
##   cd Utopia && godot --headless --path . --script res://tools/probe_headless_frame.gd
## 用法（有显示设备的真窗口）：
##   cd Utopia && godot --path . --script res://tools/probe_headless_frame.gd
##
## 输出一行机器可读结果：
##   PROBE_RESULT={"has_texture":...,"image_null":...,"empty":...,"size":"WxH",
##                 "verdict":"frame_ok|no_texture|image_null|empty_image","engine":"x.y.z"}
## 退出码：verdict == frame_ok → 0；其余 → 2，并额外打印一行 PROBE_REASON=人类可读原因。
##
## 注意：Godot 的 --headless 使用 dummy 渲染驱动，不产生真实帧。本探针只如实报告
## 根视口纹理/图像的可读状态，不做任何渲染设置改动；headless 下必须正常走到 quit(2)，
## 不允许空引用崩溃。

const MAX_WAIT_FRAMES := 60

var _frames := 0
var _has_texture := false
var _finished := false


func _initialize() -> void:
	# 首帧前先探一次：headless 下这里就能判定；真窗口下纹理可能还没画完。
	var result := _probe()
	_has_texture = bool(result["has_texture"])
	if result["verdict"] == "frame_ok":
		_finish(result)
	elif not _has_texture:
		# 没有纹理就没有等待的意义（headless 的典型结果）。
		_finish(result)
	# 纹理在、图还没画好：留给 _process 再等几帧（真窗口首次运行的情况）。


func _process(_delta: float) -> bool:
	if _finished:
		return true
	_frames += 1
	var result := _probe()
	if result["verdict"] == "frame_ok" or _frames >= MAX_WAIT_FRAMES:
		_finish(result)
	return _finished


func _probe() -> Dictionary:
	var result := {
		"has_texture": false,
		"image_null": true,
		"empty": true,
		"size": "0x0",
		"verdict": "no_texture",
		"engine": _engine_version(),
	}
	var viewport: Viewport = get_root()
	if viewport == null:
		result["reason"] = "根视口不可用（get_root() 返回 null）。"
		return result
	var texture: Texture2D = viewport.get_texture()
	if texture == null:
		result["reason"] = "根视口没有纹理（headless 使用 dummy 渲染驱动，没有可读回的帧）。"
		return result
	result["has_texture"] = true
	var image: Image = texture.get_image()
	if image == null:
		result["verdict"] = "image_null"
		result["reason"] = "视口纹理存在，但 get_image() 返回 null（当前帧尚未渲染完成）。"
		return result
	result["image_null"] = false
	var width := image.get_width()
	var height := image.get_height()
	result["size"] = "%dx%d" % [width, height]
	var empty := image.is_empty()
	result["empty"] = empty
	if empty or width <= 0 or height <= 0:
		result["verdict"] = "empty_image"
		result["reason"] = "取到的帧为空（尺寸 %dx%d）。" % [width, height]
	else:
		result["verdict"] = "frame_ok"
	return result


func _finish(result: Dictionary) -> void:
	_finished = true
	# reason 只是给人看的，不混进机器可读行。
	var printable := result.duplicate()
	printable.erase("reason")
	print("PROBE_RESULT=" + JSON.stringify(printable))
	if result["verdict"] == "frame_ok":
		quit(0)
	else:
		print("PROBE_REASON=" + str(result.get("reason", "未能取到非空帧。")))
		quit(2)


func _engine_version() -> String:
	var version := Engine.get_version_info()
	return "%d.%d.%d" % [int(version.get("major", 0)), int(version.get("minor", 0)), int(version.get("patch", 0))]
