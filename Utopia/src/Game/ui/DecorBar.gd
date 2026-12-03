extends Control
## N-012a HUD 装饰栏:一列 10 件程序生成装饰的缩略图 + 名称。
## 只负责选择/展示;放置预览与命令由 InputRouter 读 active()/selected_*() 后处理。
## 目录来自 SimHost.get_decor_catalog_json,图集来自 assets/decor。

const ATLAS_JSON := "res://assets/decor/decor_atlas.json"
const ATLAS_PNG := "res://assets/decor/decor_atlas.png"
const BAR_W := 236.0
const PAD := 10.0
const ROW_H := 26.0
const TITLE_H := 28.0
const ICON := 22.0
const MAX_ROWS := 10
const FOOTER_H := 34.0

var bridge
var hud
var catalog: Array = []
var atlas_rects: Dictionary = {}

var _atlas: Texture2D
var _font: Font
var _hits: Array = []
var _selected := -1
var _rotation := 0
var _loaded := false


func initialize(b, owner_hud) -> void:
	bridge = b
	hud = owner_hud
	mouse_filter = Control.MOUSE_FILTER_STOP
	visible = false
	_font = UiStyle.create_font()
	_load_atlas()


func ensure_catalog() -> void:
	if _loaded or bridge == null or not bridge.is_ready():
		return
	var parsed = JSON.parse_string(bridge.get_decor_catalog_json())
	if not (parsed is Array):
		return
	catalog = parsed
	catalog.sort_custom(func(a, b): return int(a.get("sort", 0)) < int(b.get("sort", 0)))
	_loaded = true
	_resize()


func active() -> bool:
	return visible and _selected >= 0 and _selected < catalog.size()


func selected_handle() -> int:
	if not active():
		return 0
	return int(catalog[_selected].get("handle", 0))


func selected_id() -> String:
	if not active():
		return ""
	return str(catalog[_selected].get("id", ""))


func selected_rotatable() -> bool:
	if not active():
		return false
	return bool(catalog[_selected].get("rotatable", false))


func rotation() -> int:
	return _rotation


func rotate() -> bool:
	if not active() or not selected_rotatable():
		return false
	_rotation = (_rotation + 1) % 4
	queue_redraw()
	return true


func cancel() -> void:
	_selected = -1
	_rotation = 0
	queue_redraw()


func _process(_delta: float) -> void:
	if visible:
		_resize()


func _load_atlas() -> void:
	_atlas = load(ATLAS_PNG)
	atlas_rects.clear()
	var parsed = JSON.parse_string(FileAccess.get_file_as_string(ATLAS_JSON))
	if not (parsed is Dictionary):
		return
	for id in parsed.keys():
		var r = parsed[id]
		if r is Dictionary and r.has("x") and r.has("y") and r.has("w") and r.has("h"):
			var w := float(r["w"])
			var h := float(r["h"])
			# 单维为 0 的 rect 会在 _draw_icon 的等比例缩放里除零,直接丢弃。
			if w > 0.0 and h > 0.0:
				atlas_rects[str(id)] = Rect2(float(r["x"]), float(r["y"]), w, h)


func _resize() -> void:
	var rows := mini(catalog.size(), MAX_ROWS)
	var height := TITLE_H + PAD + maxi(1, rows) * ROW_H + FOOTER_H
	var vp := get_viewport_rect().size
	position = Vector2(vp.x - BAR_W - 16.0, 96.0)
	size = Vector2(BAR_W, height)


func _gui_input(event: InputEvent) -> void:
	var mb := event as InputEventMouseButton
	if mb == null or not mb.pressed or mb.button_index != MOUSE_BUTTON_LEFT:
		return
	for hit in _hits:
		if (hit["rect"] as Rect2).has_point(mb.position):
			var index := int(hit["index"])
			if index == _selected:
				_selected = -1
				_rotation = 0
			else:
				_selected = index
				_rotation = 0
			queue_redraw()
			accept_event()
			return
	accept_event()


func _draw() -> void:
	var rows := mini(catalog.size(), MAX_ROWS)
	var height := size.y
	draw_rect(Rect2(Vector2.ZERO, Vector2(BAR_W, height)), UiStyle.PANEL_BG)
	draw_rect(Rect2(Vector2.ZERO, Vector2(BAR_W, height)), UiStyle.BORDER, false, 1.0)
	_text(Vector2(PAD, 6), "装饰", 16, UiStyle.GOLD)
	_text(Vector2(BAR_W - 82, 10), "B 关闭", 11, UiStyle.TEXT_DIM)
	_hits.clear()
	for i in range(rows):
		var row := Rect2(PAD, TITLE_H + i * ROW_H, BAR_W - PAD * 2.0, ROW_H - 2.0)
		_hits.append({"rect": row, "index": i})
		if i == _selected:
			draw_rect(row, Color(1.0, 0.84, 0.35, 0.16))
			draw_rect(row, UiStyle.GOLD, false, 1.0)
		_draw_icon(str(catalog[i].get("id", "")), Rect2(row.position + Vector2(4, 2),
			Vector2(ICON, ICON)))
		var color := UiStyle.TEXT if i == _selected else UiStyle.TEXT_DIM
		_text(Vector2(row.position.x + ICON + 10, row.position.y + 5),
			str(catalog[i].get("name", "")), 13, color)
		var tag := "%dx%d" % [int(catalog[i].get("size_w", 1)),
			int(catalog[i].get("size_h", 1))]
		_text(Vector2(row.end.x - 34, row.position.y + 6), tag, 10, UiStyle.TEXT_DIM)
	_draw_footer(rows)


func _draw_footer(rows: int) -> void:
	var y := TITLE_H + maxi(1, rows) * ROW_H + 4
	if active():
		var hint := "R 旋转 %d° · 左键放置" % (_rotation * 90)
		if not selected_rotatable():
			hint = "不可旋转 · 左键放置"
		_text(Vector2(PAD, y), hint, 10, UiStyle.GOLD)
		_text(Vector2(PAD, y + 14), "右键拆除 · Esc 取消", 10, UiStyle.TEXT_DIM)
	else:
		_text(Vector2(PAD, y), "点击装饰开始放置", 10, UiStyle.TEXT_DIM)


func _draw_icon(id: String, box: Rect2) -> void:
	var raw = atlas_rects.get(id, Rect2())
	var src: Rect2 = raw
	if _atlas == null or src.size.x <= 0.0 or src.size.y <= 0.0:
		return
	var fit := minf(box.size.x / src.size.x, box.size.y / src.size.y)
	var draw_size := src.size * fit
	var dst := Rect2(box.position + (box.size - draw_size) * 0.5, draw_size)
	draw_texture_rect_region(_atlas, dst, src)


func _text(pos: Vector2, text: String, size_px: int, color: Color) -> void:
	draw_string(_font, pos + Vector2(0, size_px * 0.82), text,
		HORIZONTAL_ALIGNMENT_LEFT, -1, size_px, color)
