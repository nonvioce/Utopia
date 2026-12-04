extends Node2D
## N-012a/N-012b 装饰物表现层:绘制 SimCore 的装饰放置 + 半透明放置预览。
## 数据只经 SimHost 查询(get_decor_placements_json),本脚本不维护权威列表。
## 图集为 tools/gen_decor_atlas.py 程序生成;本文件只读,不新增位图。
## N-012b:light>0 的装饰在夜间叠加径向柔光(纯表现,不参与模拟)。

const ATLAS_JSON := "res://assets/decor/decor_atlas.json"
const ATLAS_PNG := "res://assets/decor/decor_atlas.png"
const DECOR_JSON := "res://data/decor/decor.json"
const AMBIENT_CURVE := preload("res://src/Game/world/AmbientCurve.gd")
const CELL_PX := 16

## 绘制顺序(同一 WorldView 下):地形区块 -100 < 装饰 -50 < 采集物 -40 < 角色/实体 0。
const Z_BLOCK := -100
const Z_DECOR := -50
const Z_GATHERABLE := -40
const Z_ACTOR := 0
const PREVIEW_ALPHA := 0.55
const POLL_INTERVAL := 0.2

## 夜间柔光阈值:环境光 luma < 0.45 才显示柔光,>= 0.45(白天)不显示。
## 阈值由纯函数 glow_visible() 唯一持有;headless 自测写死 0.45 核对此常量
## (见 tests/decor_view_selftest.gd 用例 6)。注释写 0.45,代码就必须是 0.45。
## 被测点:把它改成 0.0,或把 glow_visible 里 `luma < GLOW_DARK_LUMA` 改坏成 `luma < 0.0`,
## 自测的夜间断言立即变红。
const GLOW_DARK_LUMA := 0.45
const GLOW_LAYERS := 5

var bridge
var _atlas: Texture2D
var _rects: Dictionary = {}      # 字符串 ID → 未旋转图集 Rect2
var _rotatable: Dictionary = {}  # 字符串 ID → bool(注册表)
var _light_info: Dictionary = {} # 字符串 ID → {color:Color, radius:int, energy:int}
var _placements: Array = []
var _last_json := ""
var _dirty := true
var _poll := 0.0
var _last_transform := Transform2D()
var _ambient_luma := 1.0
var _preview_on := false
var _preview_id := ""
var _preview_rot := 0
var _preview_cell := Vector2i.ZERO
var _preview_valid := true
var _preview_key := ""


## 装饰层必须画在方块之上、采集物/角色之下(headless 自测断言此常量)。
static func layer_order_ok() -> bool:
	return Z_BLOCK < Z_DECOR and Z_DECOR < Z_GATHERABLE and Z_DECOR < Z_ACTOR


## 夜间是否启用柔光:全局唯一的阈值判断(_draw 绘制开关与 glow_strength 共用,
## 不另写第二份,避免两处阈值漂移)。headless 自测直接断言本函数。
## 被测点就是下面这一行:把 `luma < GLOW_DARK_LUMA` 改坏成 `luma < 0.0`,
## 自测「luma=0.2 应启用 / 夜间 >0 / 真实深夜 >0」立即变红。
static func glow_visible(luma: float) -> bool:
	return luma < GLOW_DARK_LUMA


## 夜间柔光强度(0..1):白天(luma >= 0.45)为 0;越暗越强,再线性乘 light.energy/100。
## 阈值判断委托给 glow_visible()。纯函数,headless 自测直接断言。
static func glow_strength(luma: float, energy: int) -> float:
	if not glow_visible(luma):
		return 0.0
	var darkness := (GLOW_DARK_LUMA - luma) / GLOW_DARK_LUMA
	return clampf(darkness, 0.0, 1.0) * clampf(float(energy) / 100.0, 0.0, 1.0)


func setup(b, atlas_texture: Texture2D = null) -> void:
	bridge = b
	texture_filter = CanvasItem.TEXTURE_FILTER_NEAREST
	z_index = Z_DECOR
	_atlas = atlas_texture if atlas_texture != null else load(ATLAS_PNG)
	_load_atlas()
	set_process(true)


## 图集 rect 条数(自测用:必须等于注册表条数)。
func rect_count() -> int:
	return _rects.size()


## 未旋转图集 rect;缺失返回空 Rect2。
func source_rect(id: String) -> Rect2:
	var r: Rect2 = _rects.get(id, Rect2())
	return r


## 旋转后逻辑 rect:1×1 不变;可旋转 1×2 的 90°/270° 宽高互换。
## 图集只存未旋转图,绘制由 _draw_sprite 用 draw_set_transform 真正旋转。
func atlas_rect(id: String, rotation: int) -> Rect2:
	var base: Rect2 = source_rect(id)
	if base.size == Vector2.ZERO:
		return base
	if posmod(rotation, 4) % 2 == 1 and bool(_rotatable.get(id, false)):
		return Rect2(base.position, Vector2(base.size.y, base.size.x))
	return base


func invalidate() -> void:
	_poll = 0.0
	_last_json = ""
	_dirty = true


func set_preview(id: String, rotation: int, cell: Vector2i, valid: bool) -> void:
	var key := "%s|%d|%d,%d|%s" % [id, posmod(rotation, 4), cell.x, cell.y, str(valid)]
	if _preview_on and key == _preview_key:
		return
	_preview_on = true
	_preview_id = id
	_preview_rot = posmod(rotation, 4)
	_preview_cell = cell
	_preview_valid = valid
	_preview_key = key
	_dirty = true


func clear_preview() -> void:
	if not _preview_on:
		return
	_preview_on = false
	_preview_key = ""
	_dirty = true


func _load_atlas() -> void:
	_rects.clear()
	_rotatable.clear()
	_light_info.clear()
	var text := FileAccess.get_file_as_string(ATLAS_JSON)
	var parsed = JSON.parse_string(text) if text != "" else null
	if not (parsed is Dictionary):
		push_warning("装饰图集 JSON 缺失/非法: " + ATLAS_JSON)
	else:
		for id in parsed.keys():
			var r = parsed[id]
			if r is Dictionary and r.has("x") and r.has("y") and r.has("w") and r.has("h"):
				_rects[str(id)] = Rect2(float(r["x"]), float(r["y"]),
					float(r["w"]), float(r["h"]))
	var registry = JSON.parse_string(FileAccess.get_file_as_string(DECOR_JSON))
	if registry is Array:
		for entry in registry:
			if not (entry is Dictionary):
				continue
			var id := str(entry.get("id", ""))
			_rotatable[id] = bool(entry.get("rotatable", false))
			var light = entry.get("light")
			if light is Dictionary:
				_light_info[id] = {
					"color": Color(str(light.get("color", "#ffffff"))),
					"radius": int(light.get("radius", 0)),
					"energy": int(light.get("energy", 0)),
				}


func _process(delta: float) -> void:
	if bridge == null or not bridge.is_ready():
		return
	_ambient_luma = _compute_ambient_luma()
	var ct := get_viewport().get_canvas_transform()
	if ct != _last_transform:
		_last_transform = ct
		_dirty = true
	_poll -= delta
	if _poll <= 0.0:
		_poll = POLL_INTERVAL
		_refresh()
	if _dirty:
		_dirty = false
		queue_redraw()


## 当前环境光 luma:与 Lighting 同一曲线(默认开方向光)。bridge 未就绪按白天处理。
func _compute_ambient_luma() -> float:
	if bridge == null or not bridge.is_ready():
		return 1.0
	var tod := int(bridge.get_tick_count())
	var weather := int(bridge.get_weather())
	return AMBIENT_CURVE.luma(AMBIENT_CURVE.final_ambient(tod, true, weather))


func _refresh() -> void:
	var text: String = bridge.get_decor_placements_json()
	if text == _last_json:
		return
	_last_json = text
	var parsed = JSON.parse_string(text)
	_placements = parsed if parsed is Array else []
	# 画家顺序:先上后下(x/y 升序),下方装饰覆盖上方。
	_placements.sort_custom(func(a, b):
		var ay := int(a.get("y", 0))
		var by := int(b.get("y", 0))
		if ay != by:
			return ay < by
		return int(a.get("x", 0)) < int(b.get("x", 0)))
	_dirty = true


func _draw() -> void:
	if _atlas == null:
		return
	var view_rect := _visible_world_rect()
	# 夜间先铺柔光,再画所有装饰精灵(光源在物件下方,不遮挡本体)。
	# 阈值判断见 glow_visible()(被测点),本行与纯函数共用同一判断。
	if glow_visible(_ambient_luma):
		for p in _placements:
			var lid := str(p.get("id", ""))
			if lid != "":
				_draw_glow(lid, Vector2i(int(p.get("x", 0)), int(p.get("y", 0))), view_rect)
	for p in _placements:
		var id := str(p.get("id", ""))
		if id == "":
			continue
		var cell := Vector2i(int(p.get("x", 0)), int(p.get("y", 0)))
		_draw_sprite(id, cell, int(p.get("rot", 0)), Color.WHITE, view_rect)
	if _preview_on:
		var tint := Color(0.55, 1.0, 0.55, PREVIEW_ALPHA) if _preview_valid \
			else Color(1.0, 0.35, 0.35, PREVIEW_ALPHA)
		_draw_sprite(_preview_id, _preview_cell, _preview_rot, tint, Rect2())


## 按格左上锚点绘制;1×2 的 90°/270° 通过画布旋转得到 32×16。
## 径向柔光:多层同心圆,外圈低 alpha、内圈高 alpha。强度只由纯函数决定。
func _draw_glow(id: String, cell: Vector2i, view_rect: Rect2) -> void:
	var info = _light_info.get(id)
	if info == null:
		return
	var strength := glow_strength(_ambient_luma, int(info["energy"]))
	var radius := float(info["radius"]) * CELL_PX
	if strength <= 0.0 or radius <= 0.0:
		return
	var center := Vector2(cell.x * CELL_PX + CELL_PX * 0.5,
		cell.y * CELL_PX + CELL_PX * 0.5)
	if view_rect.size != Vector2.ZERO \
			and not view_rect.intersects(Rect2(center - Vector2(radius, radius),
				Vector2(radius, radius) * 2.0)):
		return
	var color: Color = info["color"]
	for i in range(GLOW_LAYERS, 0, -1):
		var t := float(i) / float(GLOW_LAYERS)
		var alpha := strength * 0.09 * (1.0 - t + 0.15)
		draw_circle(center, radius * t, Color(color.r, color.g, color.b, alpha))


func _draw_sprite(id: String, cell: Vector2i, rotation: int, tint: Color,
		view_rect: Rect2) -> void:
	var src := source_rect(id)
	if src.size == Vector2.ZERO:
		return
	var logical := atlas_rect(id, rotation)
	var pos := Vector2(cell.x * CELL_PX, cell.y * CELL_PX)
	if view_rect.size != Vector2.ZERO and not view_rect.intersects(Rect2(pos, logical.size)):
		return
	var pivot := pos
	var angle := 0.0
	match posmod(rotation, 4):
		1:
			pivot = pos + Vector2(src.size.y, 0.0)
			angle = PI * 0.5
		2:
			pivot = pos + src.size
			angle = PI
		3:
			pivot = pos + Vector2(0.0, src.size.x)
			angle = -PI * 0.5
	draw_set_transform(pivot, angle, Vector2.ONE)
	draw_texture_rect_region(_atlas, Rect2(Vector2.ZERO, src.size), src, tint)
	draw_set_transform(Vector2.ZERO, 0.0, Vector2.ONE)


func _visible_world_rect() -> Rect2:
	var inv := get_viewport().get_canvas_transform().affine_inverse()
	var size: Vector2 = get_viewport_rect().size
	var top_left: Vector2 = inv * Vector2.ZERO
	var bottom_right: Vector2 = inv * size
	return Rect2(top_left, bottom_right - top_left).grow(48.0)
