extends "res://src/Game/main/MainDemos.gd"
## 辐射级联自检(从 MainDemos2 拆出,保持单文件/单函数门禁)。
## 先验调色板/缓冲形状/格收集,再验 GPU 链路;后续任务在这里加 pass 与可视化。

const RC_GRID := preload("res://src/Game/render/LightGrid.gd")
const RC_HOST := preload("res://src/Game/render/RcHost.gd")

const LW := 96
const LH := 54

var _soak_tick0 := 0


## 辐射级联自检入口。
func _run_rc_demo() -> void:
	await _wait(1.2)
	if not bridge.is_ready():
		push_error("[RcDemo] SimCore 未启动")
		get_tree().quit(1)
		return

	print("[RcDemo] palette=%s" % bridge.light_palette_json())
	# 搬去村庄:那里有墙、树与篝火,才能看出遮挡与反弹。
	bridge.debug_teleport(0, 49)
	await _wait(3.0)
	var failed := _check_frame()
	var gathered: Dictionary = RC_GRID.gather(world, bridge.get_player_cell(), LW, LH, 32)
	failed = _check_grid(gathered) or failed

	var host = RC_HOST.new()
	host.name = "RcHost"
	add_child(host)
	host.setup(LW, LH)
	host.view_mode = _rc_view
	if _rc_view != "distance":
		# 自检时给一个可读的"白天"参数,便于肉眼核对遮挡结构;真实值由 SunRig 注入(Task 8)。
		host.sky_color = Color(0.35, 0.40, 0.50)
		host.sun_color = Color(1.0, 0.95, 0.85)
		host.sun_dir = Vector2(1.0, -0.3)
		host.sun_energy = 1.0
		host.sun_cos = 0.5
	var gpu_failed: bool = await _check_gpu(host, gathered["blocks"])
	failed = gpu_failed or failed
	var view_ok: bool = await _show_view(host)
	failed = (not view_ok) or failed

	print("[RcDemo] %s" % ("FAIL" if failed else "OK"))
	get_tree().quit(1 if failed else 0)


## 黑闪 + 影子闪烁的客观验证。
## 1) 连续 N 帧回读整屏平均亮度,低于中位数 60% = 黑帧。
## 2) 对中央区域做**逐像素时间方差**:冻结模拟后,画面里任何逐帧变化只可能来自渲染链路。
##    安静场景下 std 应接近 0;影子在闪 = 影子边缘的 std 明显 > 0。
func _run_rc_soak(frames: int) -> void:
	await _wait(1.5)
	bridge.debug_teleport(0, 49)
	await _wait(2.0)
	# 冻结模拟:NPC/时钟/天气都停,剩下的逐帧差异只可能来自渲染。
	bridge.set_sim_paused(true)
	await _wait(0.5)
	if camera != null:
		camera.reset_smoothing()
	await _wait(0.3)
	_soak_tick0 = int(bridge.get_tick_count())

	const STEP := 8
	var sum := PackedFloat64Array()
	var sumsq := PackedFloat64Array()
	var lums: Array[float] = []
	for i in range(frames):
		await RenderingServer.frame_post_draw
		var img: Image = get_viewport().get_texture().get_image()
		if img == null:
			continue
		if sum.is_empty():
			sum.resize(_grid_count(img, STEP))
			sumsq.resize(sum.size())
		var n := 0
		for y in range(int(img.get_height() * 0.28), int(img.get_height() * 0.88), STEP):
			for x in range(int(img.get_width() * 0.25), int(img.get_width() * 0.75), STEP):
				var l := _lum(img.get_pixel(x, y))
				sum[n] += l
				sumsq[n] += l * l
				n += 1
		lums.append(_mean_lum(img))
	_report_soak(lums, sum, sumsq)


func _grid_count(img: Image, step: int) -> int:
	var cols := (int(img.get_width() * 0.75) - int(img.get_width() * 0.25)) / step
	var rows := (int(img.get_height() * 0.88) - int(img.get_height() * 0.28)) / step
	return maxi(cols * rows, 1)


func _lum(c: Color) -> float:
	return 0.299 * c.r + 0.587 * c.g + 0.114 * c.b


func _report_soak(lums: Array[float], sum: PackedFloat64Array,
		sumsq: PackedFloat64Array) -> void:
	if lums.is_empty():
		print("[RcSoak] FAIL 没有采到帧")
		get_tree().quit(1)
		return
	var used := float(lums.size())
	var stds: Array[float] = []
	for i in range(sum.size()):
		var m := sum[i] / used
		stds.append(sqrt(maxf(sumsq[i] / used - m * m, 0.0)))
	stds.sort()
	var flick := 0
	for s in stds:
		if s > 0.02:  # ≈ 5/255,肉眼可见
			flick += 1
	var sorted_lums := lums.duplicate()
	sorted_lums.sort()
	var median: float = sorted_lums[sorted_lums.size() / 2]
	var dark := 0
	for v in lums:
		if median > 1.0 and v < median * 0.6:
			dark += 1
	print("[RcSoak] frames=%d min=%.3f median=%.3f dark=%d" % [
		lums.size(), sorted_lums[0], median, dark])
	print("[RcSoak] tick %d -> %d" % [_soak_tick0, int(bridge.get_tick_count())])
	print("[RcSoak] flicker cells=%d/%d p50=%.4f p99=%.4f max=%.4f" % [
		flick, stds.size(), stds[stds.size() / 2],
		stds[int(stds.size() * 0.99)], stds[stds.size() - 1]])
	# 基线不是 0:NPC 待机动画/水面等本身就在动,实测静置约 40–100 个格点。
	# 判据取 200:再高就是渲染链路在逐帧变(实测缺屏障时 800+)。
	var ok := dark == 0 and flick < 200
	print("[RcSoak] %s" % ("OK 稳定" if ok else "FAIL 有闪烁/黑帧"))
	get_tree().quit(0 if ok else 1)


## 隔 16 像素采样,避免每帧回读 90 万像素。
func _mean_lum(img: Image) -> float:
	var w: int = img.get_width()
	var h: int = img.get_height()
	var sum := 0.0
	var count := 0
	for y in range(0, h, 16):
		for x in range(0, w, 16):
			sum += _lum(img.get_pixel(x, y))
			count += 1
	return sum / maxf(float(count), 1.0)


## 2×2 采样帧:形状与"树遮挡 / 篝火自发光"。
func _check_frame() -> bool:
	var sample := PackedInt32Array([1, 22, 6, 83])
	var frame: Array = bridge.build_light_frame(sample, 2, 2)
	if frame.size() != 3:
		push_error("[RcDemo] build_light_frame 返回 %d 张缓冲(应为 3)" % frame.size())
		return true
	var occluder: PackedByteArray = frame[0]
	var emissive: PackedByteArray = frame[1]
	var albedo: PackedByteArray = frame[2]
	print("[RcDemo] frame occluder=%d emissive=%d albedo=%d" % [
		occluder.size(), emissive.size(), albedo.size()])
	var failed := occluder.size() != 4 or emissive.size() != 16 or albedo.size() != 16
	failed = failed or occluder[1] != 1 or occluder[0] != 0
	return failed or emissive[2 * 4] == 0


## 可见格收集:抽样与 get_block 比对(只比已建出来的区块)。
func _check_grid(gathered: Dictionary) -> bool:
	var origin: Vector2i = gathered["origin"]
	var blocks: PackedInt32Array = gathered["blocks"]
	if blocks.size() != LW * LH:
		push_error("[RcDemo] blocks 尺寸 %d(应为 %d)" % [blocks.size(), LW * LH])
		return true

	var checked := 0
	var mismatched := 0
	for i in range(12):
		var c := origin + Vector2i((i * 7) % LW, (i * 5) % LH)
		if not bridge.is_cell_loaded(c.x, c.y):
			continue
		if not world._chunks.has(world._chunk_of(c)):
			continue
		var got := int(blocks[(c.y - origin.y) * LW + (c.x - origin.x)])
		var want := int(bridge.get_block(c.x, c.y))
		checked += 1
		if got != want:
			mismatched += 1
			print("[RcDemo] mismatch cell=%s got=%d want=%d" % [c, got, want])
	print("[RcDemo] grid origin=%s checked=%d mismatched=%d" % [origin, checked, mismatched])
	return checked == 0 or mismatched > 0


## GPU 链路:喂一次真实网格,等若干帧后断言输出纹理尺寸。
func _check_gpu(host, blocks: PackedInt32Array) -> bool:
	var whole: Array = bridge.build_light_frame(blocks, LW, LH)
	var occ: PackedByteArray = whole[0]
	var emi: PackedByteArray = whole[1]
	var occ_count := 0
	var emi_count := 0
	for i in range(occ.size()):
		if occ[i] != 0:
			occ_count += 1
	for i in range(emi.size() / 4):
		if emi[i * 4] != 0 or emi[i * 4 + 1] != 0:
			emi_count += 1
	print("[RcDemo] grid stats occluders=%d emitters=%d" % [occ_count, emi_count])
	for i in range(8):
		host.submit(whole[0], whole[1], whole[2])
		await get_tree().process_frame
	var tex: Texture2DRD = host.current_texture()
	if tex == null or not host.gpu_ready:
		push_error("[RcDemo] GPU 链路未就绪")
		return true
	if tex.get_width() != LW or tex.get_height() != LH:
		push_error("[RcDemo] light_texture 尺寸 %dx%d(应为 %dx%d)" % [
			tex.get_width(), tex.get_height(), LW, LH])
		return true
	print("[RcDemo] link OK %dx%d dispatch=%dus distance=%dus" % [
		tex.get_width(), tex.get_height(),
		host.last_dispatch_usec, host.distance_usec])
	return false


## 可视化:非 light 模式把光图铺满屏幕并截图;light 模式顺带断言明暗结构。
func _show_view(host) -> bool:
	if _rc_view == "off":
		return true
	var tex: Texture2DRD = host.current_texture()
	if tex == null:
		push_error("[RcDemo] 光图纹理为空,无法做像素断言")
		return false
	var layer := CanvasLayer.new()
	layer.layer = 5
	add_child(layer)
	var rect := TextureRect.new()
	rect.texture = tex
	rect.set_anchors_preset(Control.PRESET_FULL_RECT)
	rect.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
	rect.stretch_mode = TextureRect.STRETCH_SCALE
	rect.texture_filter = CanvasItem.TEXTURE_FILTER_NEAREST
	layer.add_child(rect)
	await get_tree().process_frame
	await get_tree().process_frame
	var ok := true
	if _rc_view == "light":
		ok = _check_light_pixels(get_viewport().get_texture().get_image())
	if _shot_path != "":
		print("[RcDemo] shot -> %s" % _save_screenshot(_shot_path))
	print("[RcDemo] view ok=%s" % ok)
	return ok


## 光图不能只是“非黑非白”:上下区域必须有明显亮度差(方向不固定,取决于相机/太阳),
## 全图均匀说明 shader/距离场/坐标映射已经错了。
func _check_light_pixels(img: Image) -> bool:
	if img == null or img.get_width() < 32 or img.get_height() < 32:
		push_error("[RcDemo] 无法读取屏幕图像")
		return false
	var w := img.get_width()
	var h := img.get_height()
	var top := _region_luma(img, w / 2, h / 5)
	var bottom := _region_luma(img, w / 2, h * 4 / 5)
	print("[RcDemo] light pixels top=%.3f bottom=%.3f" % [top, bottom])
	if absf(bottom - top) < 0.10:
		push_error("[RcDemo] 光图缺乏明暗结构(top=%.3f bottom=%.3f)" % [top, bottom])
		return false
	return true


func _region_luma(img: Image, cx: int, cy: int) -> float:
	var total := 0.0
	var n := 0
	for y in range(cy - 4, cy + 5):
		for x in range(cx - 4, cx + 5):
			if x < 0 or y < 0 or x >= img.get_width() or y >= img.get_height():
				continue
			var c := img.get_pixel(x, y)
			total += 0.299 * c.r + 0.587 * c.g + 0.114 * c.b
			n += 1
	return total / maxf(float(n), 1.0)
