extends Node
## 辐射级联 GPU 宿主(技术设计 12 §6.5)。
## 主 RenderingDevice + Texture2DRD + call_on_render_thread:
## **零 CPU 回读、零帧同步**——不要照抄参考实现里的 texture_get_data + rd.sync。
##
## 资源创建/纹理更新/dispatch 全部在渲染线程回调里做;`Texture2DRD.texture_rd_rid`
## 通过 call_deferred 回到主线程设置。

const SHADER_PASSTHROUGH := "res://shaders/rc/passthrough.glsl"
const SHADER_SEED := "res://shaders/rc/seed.glsl"
const SHADER_JFA := "res://shaders/rc/jump_flood.glsl"
const SHADER_DISTANCE := "res://shaders/rc/distance.glsl"
const SHADER_COPY16 := "res://shaders/rc/copy16.glsl"
const SHADER_RC := "res://shaders/rc/radiance_cascades.glsl"

## 给"没有 push constant"的 pass 用的占位数据(set_push_constant 需要非空指针)。
var ZERO_PC := PackedByteArray([0, 0, 0, 0])

var width := 96
var height := 54
var distance_texture: Texture2DRD = null
## 最近一次提交的遮挡缓冲(0/1,w*h),供 LightShafts 转成普通 ImageTexture 采样。
var last_occluder_cpu: PackedByteArray = PackedByteArray()
var _view_a: Texture2DRD = null
var _view_b: Texture2DRD = null
var view_mode := "light"          # light | distance | off
var max_cells := 24.0
var merge_weight := 1.0
var sky_energy := 1.0
var sky_color := Color(0.05, 0.06, 0.08)
var sun_dir := Vector2(1.0, 0.0)
var sun_cos := 0.97
var sun_energy := 0.0
var sun_color := Color(1.0, 1.0, 1.0)
var last_dispatch_usec := 0
var distance_usec := 0
var gpu_ready := false

var _rd: RenderingDevice = null
var _shader_files := {}
var _pipe := {}
var _set := {}
var _tex_albedo: RID
var _tex_emissive: RID
var _tex_out: RID
var _tex_out_b: RID
var _tex_occluder: RID
var _tex_seed_a: RID
var _tex_seed_b: RID
var _tex_distance: RID
var _tex_coarse: RID
var _tex_dummy: RID
var _coarse_sampler: RID
var _coarse_w := 1
var _coarse_h := 1
var _write_is_a := true
var submits := 0
var frames_rendered := 0

# 上传缓存:太阳每 tick 变化时只重算光图,世界方块没变就不重传输入纹理。
var _last_occluder := PackedByteArray()
var _last_emissive := PackedByteArray()
var _last_albedo := PackedByteArray()
var _expanded_occluder := PackedByteArray()


func setup(w: int, h: int) -> void:
	width = maxi(w, 1)
	height = maxi(h, 1)
	distance_texture = Texture2DRD.new()
	# 两张固定的纹理视图:RID 只在初始化时绑一次,之后靠"选哪张"做双缓冲。
	_view_a = Texture2DRD.new()
	_view_b = Texture2DRD.new()
	_shader_files = {
		"passthrough": load(SHADER_PASSTHROUGH),
		"seed": load(SHADER_SEED),
		"jfa": load(SHADER_JFA),
		"distance": load(SHADER_DISTANCE),
		"copy": load(SHADER_COPY16),
		"rc": load(SHADER_RC),
	}
	RenderingServer.call_on_render_thread(_init_gpu)


## occluder 是 w*h 单通道;emissive/albedo 是 w*h*4。
func submit(occluder: PackedByteArray, emissive: PackedByteArray, albedo: PackedByteArray) -> void:
	if not gpu_ready:
		return
	# 渲染线程只接收不可变快照;主线程独占 _write_is_a/submits 等调度状态。
	var params := {
		"width": width, "height": height, "view_mode": view_mode,
		"max_cells": max_cells, "merge_weight": merge_weight, "sky_energy": sky_energy,
		"sun_dir": sun_dir, "sun_cos": sun_cos, "sun_energy": sun_energy,
		"sun_color": sun_color, "sky_color": sky_color,
	}
	var write_a := _write_is_a
	last_occluder_cpu = occluder
	RenderingServer.call_on_render_thread(
		_dispatch.bind(occluder, emissive, albedo, write_a, params))
	_write_is_a = not write_a
	submits += 1


func _exit_tree() -> void:
	for view in [_view_a, _view_b, distance_texture]:
		if view != null:
			view.texture_rd_rid = RID()
	if _rd != null:
		RenderingServer.call_on_render_thread(_free_gpu)


func _init_gpu() -> void:
	_rd = RenderingServer.get_rendering_device()
	if _rd == null or _shader_files.is_empty():
		push_error("[RcHost] RenderingDevice 不可用(需要 Forward+ 渲染器)")
		return

	_tex_albedo = _make_texture(RenderingDevice.DATA_FORMAT_A8B8G8R8_UNORM_PACK32)
	_tex_occluder = _make_texture(RenderingDevice.DATA_FORMAT_A8B8G8R8_UNORM_PACK32)
	_tex_emissive = _make_texture(RenderingDevice.DATA_FORMAT_A8B8G8R8_UNORM_PACK32)
	_tex_out = _make_texture(RenderingDevice.DATA_FORMAT_R16G16B16A16_SFLOAT)
	_tex_out_b = _make_texture(RenderingDevice.DATA_FORMAT_R16G16B16A16_SFLOAT)
	_tex_seed_a = _make_texture(RenderingDevice.DATA_FORMAT_R16G16B16A16_SFLOAT)
	_tex_seed_b = _make_texture(RenderingDevice.DATA_FORMAT_R16G16B16A16_SFLOAT)
	_tex_distance = _make_texture(RenderingDevice.DATA_FORMAT_R16G16B16A16_SFLOAT)
	# 多级联:粗级 48×27,探针每 2 格一个、射线距离翻倍。
	_coarse_w = maxi(width / 2, 1)
	_coarse_h = maxi(height / 2, 1)
	_tex_coarse = _make_texture(RenderingDevice.DATA_FORMAT_R16G16B16A16_SFLOAT, _coarse_w, _coarse_h)
	# 粗级 pass 不采样粗级自己,但 set 里必须有 binding 4 → 绑 1×1 哑纹理。
	_tex_dummy = _make_texture(RenderingDevice.DATA_FORMAT_R16G16B16A16_SFLOAT, 1, 1)
	var ss := RDSamplerState.new()
	ss.min_filter = RenderingDevice.SAMPLER_FILTER_LINEAR
	ss.mag_filter = RenderingDevice.SAMPLER_FILTER_LINEAR
	ss.repeat_u = RenderingDevice.SAMPLER_REPEAT_MODE_CLAMP_TO_EDGE
	ss.repeat_v = RenderingDevice.SAMPLER_REPEAT_MODE_CLAMP_TO_EDGE
	_coarse_sampler = _rd.sampler_create(ss)

	for key in _shader_files.keys():
		var shader := _rd.shader_create_from_spirv(_shader_files[key].get_spirv())
		_pipe[key] = _rd.compute_pipeline_create(shader)
		_shader_files[key] = shader  # 复用槽位存 RID,便于释放

	_set["seed"] = _make_set("seed", [_img(_tex_occluder, 0), _img(_tex_seed_a, 1)])
	_set["jfa_ab"] = _make_set("jfa", [_img(_tex_seed_a, 0), _img(_tex_seed_b, 1)])
	_set["jfa_ba"] = _make_set("jfa", [_img(_tex_seed_b, 0), _img(_tex_seed_a, 1)])
	_set["dist_a"] = _make_set("distance", [_img(_tex_seed_a, 0), _img(_tex_distance, 1)])
	_set["dist_b"] = _make_set("distance", [_img(_tex_seed_b, 0), _img(_tex_distance, 1)])
	_set["copy_a"] = _make_set("copy", [_img(_tex_distance, 0), _img(_tex_out, 1)])
	_set["copy_b"] = _make_set("copy", [_img(_tex_distance, 0), _img(_tex_out_b, 1)])
	_set["passthrough_a"] = _make_set("passthrough", [_img(_tex_albedo, 0), _img(_tex_out, 1)])
	_set["passthrough_b"] = _make_set("passthrough", [_img(_tex_albedo, 0), _img(_tex_out_b, 1)])
	_set["rc_a"] = _make_set("rc", [
		_img(_tex_distance, 0), _img(_tex_emissive, 1),
		_img(_tex_albedo, 2), _img(_tex_out, 3),
		_sampler_img(_coarse_sampler, _tex_coarse, 4),
	])
	_set["rc_b"] = _make_set("rc", [
		_img(_tex_distance, 0), _img(_tex_emissive, 1),
		_img(_tex_albedo, 2), _img(_tex_out_b, 3),
		_sampler_img(_coarse_sampler, _tex_coarse, 4),
	])
	# 粗级 pass:写 _tex_coarse;binding 4 绑哑纹理(避免同一纹理同时是 storage 和 sampler)。
	_set["rc_coarse"] = _make_set("rc", [
		_img(_tex_distance, 0), _img(_tex_emissive, 1),
		_img(_tex_albedo, 2), _img(_tex_coarse, 3),
		_sampler_img(_coarse_sampler, _tex_dummy, 4),
	])

	# 不调用 texture_clear(4.7 的签名有 6 个参数):前两帧 strength=0 直接输出白色,
	# 之后两张缓冲都至少被完整写过一次,不会采到未初始化值。
	# RID 只在初始化时绑一次;双缓冲靠 current_texture() 交替选对象。

	# 关键:RID 无效时**不能**置 gpu_ready。否则合成层会去乘一张从没写过的
	# FP16 纹理(整屏黑),而玩家侧没有任何症状可查。交给 RcLighting 的超时回退。
	if not _all_valid():
		return
	_set_rid.call_deferred(_view_a, _tex_out)
	_set_rid.call_deferred(_view_b, _tex_out_b)
	_set_rid.call_deferred(distance_texture, _tex_distance)
	gpu_ready = true


## pipeline / uniform set 任一无效就整层不启用。
func _all_valid() -> bool:
	for key in ["seed", "jfa", "distance", "copy", "passthrough", "rc"]:
		var pipe: RID = _pipe.get(key, RID())
		if not pipe.is_valid():
			push_error("[RcHost] compute pipeline 创建失败:%s(光照退回原生阴影)" % key)
			return false
	for key in _set.keys():
		var uset: RID = _set[key]
		if not uset.is_valid():
			push_error("[RcHost] uniform set 创建失败:%s(光照退回原生阴影)" % key)
			return false
	return true


func _make_texture(format: int, w := -1, h := -1) -> RID:
	var fmt := RDTextureFormat.new()
	fmt.width = w if w > 0 else width
	fmt.height = h if h > 0 else height
	fmt.format = format
	fmt.usage_bits = RenderingDevice.TEXTURE_USAGE_STORAGE_BIT \
		| RenderingDevice.TEXTURE_USAGE_SAMPLING_BIT \
		| RenderingDevice.TEXTURE_USAGE_CAN_UPDATE_BIT
	return _rd.texture_create(fmt, RDTextureView.new())


func _img(tex: RID, binding: int) -> RDUniform:
	var u := RDUniform.new()
	u.uniform_type = RenderingDevice.UNIFORM_TYPE_IMAGE
	u.binding = binding
	u.add_id(tex)
	return u


func _sampler_img(sampler: RID, tex: RID, binding: int) -> RDUniform:
	var u := RDUniform.new()
	u.uniform_type = RenderingDevice.UNIFORM_TYPE_SAMPLER_WITH_TEXTURE
	u.binding = binding
	u.add_id(sampler)
	u.add_id(tex)
	return u


func _make_set(key: String, uniforms: Array) -> RID:
	return _rd.uniform_set_create(uniforms, _shader_files[key], 0)


func _set_rid(view: Texture2DRD, rid: RID) -> void:
	if view != null:
		view.texture_rd_rid = rid


## 主线程每帧调用:本帧写 A 就取 B(上一帧的完整结果),反之亦然。
func current_texture() -> Texture2DRD:
	return _view_b if _write_is_a else _view_a


func _free_gpu() -> void:
	if _rd == null:
		return
	for key in _set.keys():
		if _set[key].is_valid():
			_rd.free_rid(_set[key])
	for key in _pipe.keys():
		if _pipe[key].is_valid():
			_rd.free_rid(_pipe[key])
	for key in _shader_files.keys():
		var shader_rid: RID = _shader_files[key]
		if shader_rid.is_valid():
			_rd.free_rid(shader_rid)
	for rid in [_tex_albedo, _tex_emissive, _tex_out, _tex_out_b, _tex_occluder,
			_tex_seed_a, _tex_seed_b, _tex_distance, _tex_coarse, _tex_dummy,
			_coarse_sampler]:
		if rid.is_valid():
			_rd.free_rid(rid)
	_rd = null
	gpu_ready = false


func _dispatch(occluder: PackedByteArray, emissive: PackedByteArray, albedo: PackedByteArray,
		write_a: bool, params: Dictionary) -> void:
	var t0 := Time.get_ticks_usec()
	var w: int = int(params["width"])
	var h: int = int(params["height"])
	var n := w * h
	# 输入缓冲只在世界方块变化时变;太阳每 tick 变化时省掉三张纹理的上传。
	if albedo.size() == n * 4 and albedo != _last_albedo:
		_rd.texture_update(_tex_albedo, 0, albedo)
		_last_albedo = albedo
	if emissive.size() == n * 4 and emissive != _last_emissive:
		_rd.texture_update(_tex_emissive, 0, emissive)
		_last_emissive = emissive
	if occluder.size() == n and occluder != _last_occluder:
		_expanded_occluder = _expand_gray(occluder, n)
		_rd.texture_update(_tex_occluder, 0, _expanded_occluder)
		_last_occluder = occluder

	var cl := _rd.compute_list_begin()
	_pipe_dispatch(cl, "seed", _set["seed"])
	_rd.compute_list_add_barrier(cl)

	var t1 := Time.get_ticks_usec()
	var steps := int(ceil(log(maxi(w, h)) / log(2.0)))
	var front_is_a := true
	for i in range(steps - 1, -1, -1):
		var pc := PackedInt32Array([1 << i]).to_byte_array()
		_pipe_dispatch(cl, "jfa", _set["jfa_ab" if front_is_a else "jfa_ba"], pc)
		_rd.compute_list_add_barrier(cl)
		front_is_a = not front_is_a
	_pipe_dispatch(cl, "distance", _set["dist_a" if front_is_a else "dist_b"])
	# distance → rc 是跨 pass 的写后读,不加屏障会读到未写完的距离场(实测影子逐帧闪)。
	_rd.compute_list_add_barrier(cl)
	distance_usec = Time.get_ticks_usec() - t1
	var cl2 := cl

	# 双缓冲:主线程已决定本帧写哪张;渲染线程只按传入的 write_a 执行。
	var suffix := "a" if write_a else "b"
	var mode := str(params["view_mode"])
	var max_cells_value := float(params["max_cells"])

	if mode == "distance":
		_pipe_dispatch(cl2, "copy", _set["copy_" + suffix])
	elif mode == "off":
		_pipe_dispatch(cl2, "passthrough", _set["passthrough_" + suffix])
	else:
		# 多级联:粗级(48×27,射线更长)先算,细级再 merge。
		_pipe_dispatch_sized(cl2, "rc", _set["rc_coarse"], _coarse_w, _coarse_h,
			_rc_push_constants(params, 0.0, 2.0, max_cells_value,
				max_cells_value, max_cells_value * 2.0))
		_rd.compute_list_add_barrier(cl2)
		_pipe_dispatch(cl2, "rc", _set["rc_" + suffix],
			_rc_push_constants(params, 1.0, 1.0, max_cells_value, 0.0, max_cells_value))
	_rd.compute_list_end()

	frames_rendered += 1
	last_dispatch_usec = Time.get_ticks_usec() - t0


## 6 个 vec4 = 96 字节:p4 = (merge, scale, fine_w, fine_h),
## p5 = (interval_start, interval_end, merge_weight, 0)。
## 距离图按细级对角线归一化,粗级 pass 必须知道细级尺寸才能换回格单位。
func _rc_push_constants(params: Dictionary, merge: float, scale: float, cells: float,
		interval_start: float, interval_end: float) -> PackedByteArray:
	var sun: Vector2 = params["sun_dir"]
	var sun_color: Color = params["sun_color"]
	var sky_color: Color = params["sky_color"]
	return PackedFloat32Array([
		float(params["width"]), float(params["height"]), cells, float(params["sky_energy"]),
		sun.x, sun.y, float(params["sun_cos"]), float(params["sun_energy"]),
		sun_color.r, sun_color.g, sun_color.b, 0.0,
		sky_color.r, sky_color.g, sky_color.b, 0.0,
		merge, scale, float(params["width"]), float(params["height"]),
		interval_start, interval_end, float(params["merge_weight"]), 0.0,
	]).to_byte_array()


func _pipe_dispatch_sized(cl: int, key: String, set: RID, w: int, h: int,
		pc := PackedByteArray()) -> void:
	_rd.compute_list_bind_compute_pipeline(cl, _pipe[key])
	_rd.compute_list_bind_uniform_set(cl, set, 0)
	# 每次都同步 push constant 大小(没有就设 0)。4.7.2 的 compute_list_add_barrier 会把
	# 上一个 pass 残留的 state.push_constant_size 重新设一遍;JFA 的 4 字节留在状态里,
	# 下一个 0 字节 pipeline 就会报 "requires (0) bytes ... supplied (4)"。
	_rd.compute_list_set_push_constant(cl, pc if pc.size() > 0 else ZERO_PC, pc.size())
	_rd.compute_list_dispatch(cl, int(ceil(w / 16.0)), int(ceil(h / 16.0)), 1)


func _pipe_dispatch(cl: int, key: String, set: RID, pc := PackedByteArray()) -> void:
	_pipe_dispatch_sized(cl, key, set, width, height, pc)


## 0/1 掩码 → UNORM8:必须放大到 0/255。
## 直接写 0/1 会让纹理值只有 1/255≈0.004,着色器里 `> 0.5` 永远不成立。
func _expand_gray(gray: PackedByteArray, n: int) -> PackedByteArray:
	var out := PackedByteArray()
	out.resize(n * 4)
	var count := mini(n, gray.size())
	for i in range(count):
		var v := 255 if gray[i] > 0 else 0
		out[i * 4] = v
		out[i * 4 + 1] = v
		out[i * 4 + 2] = v
		out[i * 4 + 3] = 255
	return out
