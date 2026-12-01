extends RefCounted
## N-015b 耕地四态:把 SimCore 地块状态映射到地形图集瓦片,并维护区块状态纹理。
## 索引必须与 tools/build_assets.py、shaders/terrain.gdshader、文档/素材清单.md 一致。
## 纯函数部分(不摸节点/纹理)供 tests/farm_tile_selftest.gd 在 headless 下锁定。

const TILLED_DRY := 41
const TILLED_WET := 42
const SEEDED := 45
const SEEDLING := 46
const MATURE := 47
const WET_MOISTURE := 0.25  # 与旧版 shader 的 rain > 0.25 切湿土保持一致
const POLL_INTERVAL := 0.5
const CHUNK_CELLS := 32

static var _poll := 0.0


## 状态 → 瓦片索引(纯函数)。
## 未种植:按湿度切干/湿翻耕;已种植:stage 0 = 已播种,中间 = 幼苗,末阶 = 成熟土面。
static func farm_tile_index(moisture: float, has_seed: bool, stage: int, stages: int) -> int:
	if not has_seed:
		return TILLED_WET if moisture >= WET_MOISTURE else TILLED_DRY
	if stage <= 0:
		return SEEDED
	if stages <= 1 or stage >= stages - 1:
		return MATURE
	return SEEDLING


## get_plots_json() → {Vector2i 格: 瓦片索引};只收已种植(crop != 0)的地块。
static func plot_states(json_text: String) -> Dictionary:
	var out := {}
	var parsed = JSON.parse_string(json_text)
	if not (parsed is Array):
		return out
	for plot in parsed:
		if int(plot.get("crop", 0)) == 0:
			continue
		var cell := Vector2i(int(plot.get("x", 0)), int(plot.get("y", 0)))
		out[cell] = farm_tile_index(
			float(plot.get("moisture", 0)) / 65536.0, true,
			int(plot.get("stage", 0)), int(plot.get("stages", 1)))
	return out


## 区块 R8 状态纹理:非耕地写 0(着色器回退旧干/湿);耕地写 41/42/45/46/47。
static func build_bytes(edit: PackedByteArray, origin: Vector2i, plots: Dictionary,
		unplanted_moisture: float) -> PackedByteArray:
	var out := PackedByteArray()
	out.resize(CHUNK_CELLS * CHUNK_CELLS)
	var tilled := farm_tile_index(unplanted_moisture, false, 0, 0)
	for i in range(edit.size()):
		if int(edit[i]) != 5:  # 5 = 表现层耕地编辑码(EditCodeFor)
			continue
		var cell := Vector2i(origin.x + i % CHUNK_CELLS, origin.y + i / CHUNK_CELLS)
		out[i] = int(plots.get(cell, tilled))
	return out


static func initial_bytes(edit: PackedByteArray, origin: Vector2i, bridge) -> PackedByteArray:
	var rain := 0.0
	if bridge != null and bridge.is_ready():
		rain = float(bridge.get_rain_strength())
	return build_bytes(edit, origin, plot_states(bridge.get_plots_json()), rain)


## 把状态字节写进区块材质;纹理按区块缓存,内容不变时不重复上传。
static func apply_texture(view: Dictionary, farm: PackedByteArray) -> void:
	if farm.is_empty():
		return
	var image := Image.create_from_data(CHUNK_CELLS, CHUNK_CELLS, false, Image.FORMAT_R8, farm)
	var tex: ImageTexture = view.get("farm_tex")
	if tex == null:
		tex = ImageTexture.create_from_image(image)
		view["farm_tex"] = tex
		view["material"].set_shader_parameter("farm_tex", tex)
	else:
		tex.update(image)


## 每帧推进轮询:作物生长/收获不发 BLOCK_CHANGED,只能定期把地块状态刷进纹理。
static func tick(chunks: Dictionary, bridge, delta: float) -> void:
	_poll -= delta
	if _poll > 0.0 or bridge == null or not bridge.is_ready():
		return
	_poll = POLL_INTERVAL
	var plots := plot_states(bridge.get_plots_json())
	var rain := float(bridge.get_rain_strength())
	for cp in chunks.keys():
		var view: Dictionary = chunks[cp]
		if not view.has("edit"):
			continue
		var origin := Vector2i(cp.x * CHUNK_CELLS, cp.y * CHUNK_CELLS)
		var farm := build_bytes(view["edit"], origin, plots, rain)
		if farm == view.get("farm", PackedByteArray()):
			continue
		view["farm"] = farm
		apply_texture(view, farm)
