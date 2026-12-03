extends Control
## N-012b HUD 装饰栏:顶部 4 个分类标签(全部/功能/观赏/主题)+ 两列缩略图。
## 只负责选择/展示;放置预览与命令由 InputRouter 读 active()/selected_*() 后处理。
## 目录来自 SimHost.get_decor_catalog_json,图集来自 assets/decor。
## 分类筛选走 DecorFilter.gd 的纯函数;键盘 1–4 由 InputRouter 转给 set_category()。
## 切换分类时选中项按 **id** 保留;若新分类里没有该 id,自动清空选中(预览随下一帧清)。

const ATLAS_JSON := "res://assets/decor/decor_atlas.json"
const ATLAS_PNG := "res://assets/decor/decor_atlas.png"
const DECOR_FILTER := preload("res://src/Game/ui/DecorFilter.gd")
const BAR_W := 320.0
const PAD := 10.0
const ROW_H := 26.0
const TITLE_H := 26.0
const TAB_H := 22.0
const LIST_GAP := 8.0
const COLUMNS := 2
const COL_GAP := 4.0
const ICON := 22.0
const FOOTER_H := 34.0

var bridge
var hud
var catalog: Array = []
var atlas_rects: Dictionary = {}

var _atlas: Texture2D
var _font: Font
var _by_id: Dictionary = {}
var _visible: Array = []
var _tab_hits: Array = []
var _row_hits: Array = []
var _category := 0
var _selected_id := ""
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
	_by_id.clear()
	for entry in catalog:
		if entry is Dictionary:
			_by_id[str(entry.get("id", ""))] = entry
	_loaded = true
	_rebuild_visible()
	_resize()


## 分类标签定义(供 UI/输入层读取标签数)。
func tabs() -> Array:
	return DECOR_FILTER.TABS


func category_index() -> int:
	return _category


## 切换分类(0 全部 / 1 功能 / 2 观赏 / 3 主题)。超出范围夹取。
func set_category(index: int) -> void:
	index = clampi(index, 0, DECOR_FILTER.TABS.size() - 1)
	if index == _category:
		return
	_category = index
	_rebuild_visible()
	if _selected_id != "" and not _visible_has(_selected_id):
		_selected_id = ""
		_rotation = 0
	_resize()
	queue_redraw()


func active() -> bool:
	return visible and _selected_id != "" and _visible_has(_selected_id)


func selected_handle() -> int:
	if not active():
		return 0
	return int(_by_id[_selected_id].get("handle", 0))


func selected_id() -> String:
	return _selected_id if active() else ""


func selected_rotatable() -> bool:
	if not active():
		return false
	return bool(_by_id[_selected_id].get("rotatable", false))


func rotation() -> int:
	return _rotation


func rotate() -> bool:
	if not active() or not selected_rotatable():
		return false
	_rotation = (_rotation + 1) % 4
	queue_redraw()
	return true


func cancel() -> void:
	_selected_id = ""
	_rotation = 0
	queue_redraw()


func visible_count() -> int:
	return _visible.size()


func _process(_delta: float) -> void:
	if visible:
		_resize()


func _rebuild_visible() -> void:
	_visible = DECOR_FILTER.filter_entries(catalog,
		str(DECOR_FILTER.TABS[_category]["key"]))


func _visible_has(id: String) -> bool:
	for entry in _visible:
		if str(entry.get("id", "")) == id:
			return true
	return false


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


func _list_top() -> float:
	return TITLE_H + TAB_H + LIST_GAP


func _rows() -> int:
	return maxi(1, ceili(float(_visible.size()) / float(COLUMNS)))


func _resize() -> void:
	var height := _list_top() + _rows() * ROW_H + FOOTER_H
	var vp := get_viewport_rect().size
	position = Vector2(vp.x - BAR_W - 16.0, 96.0)
	size = Vector2(BAR_W, height)


func _col_width() -> float:
	return (BAR_W - PAD * 2.0 - COL_GAP * float(COLUMNS - 1)) / float(COLUMNS)


func _gui_input(event: InputEvent) -> void:
	var mb := event as InputEventMouseButton
	if mb == null or not mb.pressed or mb.button_index != MOUSE_BUTTON_LEFT:
		return
	for hit in _tab_hits:
		if (hit["rect"] as Rect2).has_point(mb.position):
			set_category(int(hit["tab"]))
			accept_event()
			return
	for hit in _row_hits:
		if (hit["rect"] as Rect2).has_point(mb.position):
			_select_id(str(hit["id"]))
			accept_event()
			return
	accept_event()


func _select_id(id: String) -> void:
	if id == _selected_id:
		_selected_id = ""
	else:
		_selected_id = id
	_rotation = 0
	queue_redraw()


func _draw() -> void:
	var height := size.y
	draw_rect(Rect2(Vector2.ZERO, Vector2(BAR_W, height)), UiStyle.PANEL_BG)
	draw_rect(Rect2(Vector2.ZERO, Vector2(BAR_W, height)), UiStyle.BORDER, false, 1.0)
	_text(Vector2(PAD, 4), "装饰", 16, UiStyle.GOLD)
	_text(Vector2(BAR_W - 82, 8), "B 关闭", 11, UiStyle.TEXT_DIM)
	_draw_tabs()
	_draw_rows()
	_draw_footer()


func _draw_tabs() -> void:
	var tab_w := (BAR_W - PAD * 2.0) / float(DECOR_FILTER.TABS.size())
	_tab_hits.clear()
	for i in range(DECOR_FILTER.TABS.size()):
		var rect := Rect2(PAD + i * tab_w, TITLE_H + 2.0, tab_w - 2.0, TAB_H - 2.0)
		_tab_hits.append({"rect": rect, "tab": i})
		var selected := i == _category
		draw_rect(rect, Color(1.0, 0.84, 0.35, 0.16) if selected
			else Color(0.0, 0.0, 0.0, 0.18))
		if selected:
			draw_rect(rect, UiStyle.GOLD, false, 1.0)
		_text(rect.position + Vector2(6, 3), str(DECOR_FILTER.TABS[i]["label"]), 11,
			UiStyle.TEXT if selected else UiStyle.TEXT_DIM)


func _draw_rows() -> void:
	var list_top := _list_top()
	var col_w := _col_width()
	_row_hits.clear()
	for i in range(_visible.size()):
		var entry: Dictionary = _visible[i]
		var id := str(entry.get("id", ""))
		var col := i % COLUMNS
		var row := int(i / float(COLUMNS))
		var rect := Rect2(PAD + col * (col_w + COL_GAP), list_top + row * ROW_H,
			col_w, ROW_H - 2.0)
		_row_hits.append({"rect": rect, "id": id})
		if id == _selected_id:
			draw_rect(rect, Color(1.0, 0.84, 0.35, 0.16))
			draw_rect(rect, UiStyle.GOLD, false, 1.0)
		_draw_icon(id, Rect2(rect.position + Vector2(3, 2), Vector2(ICON, ICON)))
		var color := UiStyle.TEXT if id == _selected_id else UiStyle.TEXT_DIM
		_text(Vector2(rect.position.x + ICON + 8, rect.position.y + 5),
			str(entry.get("name", "")), 12, color)
		if int(entry.get("size_h", 1)) > 1:
			_text(Vector2(rect.end.x - 26, rect.position.y + 7), "1×2", 9,
				UiStyle.TEXT_DIM)


func _draw_footer() -> void:
	var y := _list_top() + _rows() * ROW_H + 4.0
	if active():
		var hint := "R 旋转 %d° · 左键放置" % (_rotation * 90)
		if not selected_rotatable():
			hint = "不可旋转 · 左键放置"
		_text(Vector2(PAD, y), hint, 10, UiStyle.GOLD)
		_text(Vector2(PAD, y + 14), "右键拆除 · Esc 取消", 10, UiStyle.TEXT_DIM)
	elif _visible.is_empty():
		_text(Vector2(PAD, y), "该分类暂无装饰", 10, UiStyle.TEXT_DIM)
	else:
		_text(Vector2(PAD, y), "点击装饰开始放置 · 1–4 切分类", 10, UiStyle.TEXT_DIM)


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
