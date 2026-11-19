extends CanvasLayer
## 资源包设置界面：列出 user://packs 下已装包（目录/zip），启用/禁用 + 上移/下移排序。
## 选择写入 user://settings.json；资源包在启动时选定，改完需重启生效。

const PANEL_W := 760.0
const PANEL_H := 640.0

var _root: Control
var _list: VBoxContainer
var _status: Label
var _all: Array = []     # 所有已安装包 id（稳定顺序）
var _order: Array = []   # 启用的包 id（高优先级在前）


func initialize() -> void:
	layer = 31
	_build()


func _build() -> void:
	_root = Control.new()
	_root.name = "PackRoot"
	_root.set_anchors_preset(Control.PRESET_FULL_RECT)
	_root.mouse_filter = Control.MOUSE_FILTER_STOP
	_root.visible = false
	add_child(_root)

	var bg := ColorRect.new()
	bg.color = Color(0.02, 0.02, 0.04, 0.8)
	bg.set_anchors_preset(Control.PRESET_FULL_RECT)
	_root.add_child(bg)

	var center := CenterContainer.new()
	center.set_anchors_preset(Control.PRESET_FULL_RECT)
	_root.add_child(center)

	var panel := Panel.new()
	panel.custom_minimum_size = Vector2(PANEL_W, PANEL_H)
	panel.add_theme_stylebox_override("panel", UiStyle.panel_style("brown"))
	center.add_child(panel)

	var margin := MarginContainer.new()
	margin.set_anchors_preset(Control.PRESET_FULL_RECT)
	margin.add_theme_constant_override("margin_left", 30)
	margin.add_theme_constant_override("margin_right", 30)
	margin.add_theme_constant_override("margin_top", 24)
	margin.add_theme_constant_override("margin_bottom", 20)
	panel.add_child(margin)

	var box := VBoxContainer.new()
	box.add_theme_constant_override("separation", 10)
	margin.add_child(box)

	box.add_child(_label("资源包", UiStyle.GOLD, 26, HORIZONTAL_ALIGNMENT_CENTER))
	box.add_child(_label(
		"启用/禁用 + 上移/下移排序（靠上优先覆盖）；保存后重启游戏生效。",
		UiStyle.TEXT_DIM, 13, HORIZONTAL_ALIGNMENT_CENTER))

	var scroll := ScrollContainer.new()
	scroll.custom_minimum_size = Vector2(PANEL_W - 64, PANEL_H - 210)
	scroll.size_flags_vertical = Control.SIZE_EXPAND_FILL
	box.add_child(scroll)
	_list = VBoxContainer.new()
	_list.add_theme_constant_override("separation", 6)
	_list.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	scroll.add_child(_list)

	_status = _label("", UiStyle.GOOD, 14, HORIZONTAL_ALIGNMENT_CENTER)
	box.add_child(_status)

	var close := _button("关闭", Vector2(360, 42))
	close.pressed.connect(close_panel)
	box.add_child(close)


## 右键关闭资源包面板;优先级高于主菜单的右键返回(后添加节点先收 _input)。
func _input(event: InputEvent) -> void:
	if not is_open():
		return
	var mb := event as InputEventMouseButton
	if mb == null or not mb.pressed or mb.button_index != MOUSE_BUTTON_RIGHT:
		return
	get_viewport().set_input_as_handled()
	close_panel()


func open_panel() -> void:
	_all = ResourcePackManager.installed_packs()
	_order = []
	for id in ResourcePackManager.enabled_packs():
		_order.append(str(id))
	_status.text = ""
	_root.visible = true
	_refresh()


func close_panel() -> void:
	_root.visible = false


func is_open() -> bool:
	return _root.visible


func _refresh() -> void:
	for child in _list.get_children():
		_list.remove_child(child)
		child.queue_free()
	if _all.is_empty():
		_list.add_child(_label("（没有已安装的资源包；把包放到 user://packs/）", UiStyle.TEXT_DIM, 14))
		return
	for id in _all:
		_list.add_child(_row(str(id)))


func _row(id: String) -> HBoxContainer:
	var info := ResourcePackManager.pack_info(id)
	var enabled := _order.has(id)
	var idx := _order.find(id)
	var row := HBoxContainer.new()
	row.add_theme_constant_override("separation", 8)

	row.add_child(_label(str(info.get("name", id)), UiStyle.TEXT, 15, HORIZONTAL_ALIGNMENT_LEFT, Vector2(200, 0)))
	var desc := _label(str(info.get("description", "")), UiStyle.TEXT_DIM, 12)
	desc.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	desc.clip_text = true
	row.add_child(desc)
	row.add_child(_label("zip" if bool(info.get("zip", false)) else "目录",
		UiStyle.TEXT_DIM, 12, HORIZONTAL_ALIGNMENT_LEFT, Vector2(44, 0)))

	var toggle := _button("禁用" if enabled else "启用", Vector2(72, 34))
	toggle.pressed.connect(_toggle.bind(id))
	row.add_child(toggle)

	var up := _button("↑", Vector2(40, 34))
	up.disabled = not enabled or idx <= 0
	up.pressed.connect(_move.bind(id, -1))
	row.add_child(up)

	var down := _button("↓", Vector2(40, 34))
	down.disabled = not enabled or idx >= _order.size() - 1
	down.pressed.connect(_move.bind(id, 1))
	row.add_child(down)
	return row


func _toggle(id: String) -> void:
	if _order.has(id):
		_order.erase(id)
	else:
		_order.append(id)
	_save()


func _move(id: String, delta: int) -> void:
	var i := _order.find(id)
	if i < 0:
		return
	var j := i + delta
	if j < 0 or j >= _order.size():
		return
	var tmp = _order[i]
	_order[i] = _order[j]
	_order[j] = tmp
	_save()


func _save() -> void:
	ResourcePackManager.save_selection(_order)
	_status.text = "已保存 · 重启游戏后生效"
	_refresh()


func _label(text: String, color: Color, size_px: int,
		align := HORIZONTAL_ALIGNMENT_LEFT, min_size := Vector2.ZERO) -> Label:
	var l := Label.new()
	l.text = text
	l.add_theme_font_override("font", UiStyle.create_font())
	l.add_theme_font_size_override("font_size", size_px)
	l.add_theme_color_override("font_color", color)
	l.horizontal_alignment = align
	if min_size != Vector2.ZERO:
		l.custom_minimum_size = min_size
	return l


func _button(text: String, min_size: Vector2) -> Button:
	var b := Button.new()
	b.text = text
	b.custom_minimum_size = min_size
	b.add_theme_font_override("font", UiStyle.create_font())
	b.add_theme_font_size_override("font_size", 15)
	UiStyle.apply_button(b)
	return b
