extends "res://src/Game/ui/MainMenuBase.gd"
## 菜单布局/按钮控件（从 MainMenuBase 拆出）。

func _add_action_row(items: Array) -> void:
	var row := HBoxContainer.new()
	row.alignment = BoxContainer.ALIGNMENT_CENTER
	row.add_theme_constant_override("separation", 10)
	_actions.add_child(row)
	for item in items:
		var button := _make_button(str(item[0]), item[1], 220, 44, 16)
		button.disabled = bool(item[2])
		row.add_child(button)

func _split_columns() -> Array:
	var box := HBoxContainer.new()
	box.alignment = BoxContainer.ALIGNMENT_CENTER
	box.add_theme_constant_override("separation", 20)
	_content.add_child(box)
	var left := VBoxContainer.new()
	left.add_theme_constant_override("separation", 6)
	left.custom_minimum_size = Vector2(250, 0)
	box.add_child(left)
	var right := VBoxContainer.new()
	right.add_theme_constant_override("separation", 6)
	right.custom_minimum_size = Vector2(380, 0)
	box.add_child(right)
	return [left, right]

func _add_detail(parent: Node, text: String) -> Label:
	var label := Label.new()
	label.text = text
	label.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	label.custom_minimum_size = Vector2(380, 120)
	label.vertical_alignment = VERTICAL_ALIGNMENT_TOP
	label.add_theme_font_override("font", UiStyle.create_font())
	label.add_theme_font_size_override("font_size", 13)
	label.add_theme_color_override("font_color", Color(0.78, 0.72, 0.62))
	parent.add_child(label)
	return label

func _add_section_label(text: String) -> void:
	var label := Label.new()
	label.text = text
	label.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	label.add_theme_font_override("font", UiStyle.create_font())
	label.add_theme_font_size_override("font_size", 16)
	label.add_theme_color_override("font_color", Color(0.95, 0.78, 0.42))
	_content.add_child(label)

func _info_label(text: String) -> Label:
	var label := Label.new()
	label.text = text
	label.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	label.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	label.custom_minimum_size = Vector2(520, 44)
	label.add_theme_font_override("font", UiStyle.create_font())
	label.add_theme_font_size_override("font_size", 13)
	label.add_theme_color_override("font_color", Color(0.78, 0.72, 0.62))
	return label

func _choice_button(text: String, selected: bool, callback: Callable,
		width := 150, height := 42, font_size := 16, detail_kind := "") -> Button:
	var button := Button.new()
	button.text = ("● " + text) if selected else text
	button.custom_minimum_size = Vector2(width, height)
	button.alignment = HORIZONTAL_ALIGNMENT_CENTER
	button.add_theme_font_override("font", UiStyle.create_font())
	button.add_theme_font_size_override("font_size", font_size)
	_apply_button_style(button)
	if selected:
		button.add_theme_stylebox_override("normal", UiStyle.button_style(2))
		button.add_theme_stylebox_override("focus", UiStyle.button_style(2))
	button.pressed.connect(callback)
	# 右键由 MainMenuControls._input 命中测试后调用(选项详情入口),不依赖 Button 的 gui_input。
	button.set_meta("pick_cb", callback)
	button.set_meta("detail_kind", detail_kind)
	return button

func _reset_confirm() -> void:
	_confirm_delete = 0
	_confirm_overwrite = 0
	_status = ""

func _open(grab_focus := true) -> void:
	is_open = true
	_root.visible = true
	# 加载界面用不透明背景盖住尚未生成完的世界。
	if _bg != null:
		_bg.color = Color(0.02, 0.02, 0.04, 1.0 if _mode == "loading" else 0.74)
	if not grab_focus:
		return
	# 打开/切步骤时回到顶部;面板内选择重建时不抢焦点、不跳滚动位置。
	if _scroll != null:
		_scroll.set_deferred("scroll_vertical", 0)
	var first := _first_button(_actions)
	if first == null:
		first = _first_button(_content)
	if first != null:
		first.grab_focus()


## 构建右键选项详情浮层。
func _build_detail_popup() -> void:
		# 右键选项详情浮层(不挡输入;下一次鼠标按下即隐藏)。
		_detail_popup = PanelContainer.new()
		_detail_popup.visible = false
		_detail_popup.mouse_filter = Control.MOUSE_FILTER_IGNORE
		var pop_style := StyleBoxFlat.new()
		pop_style.bg_color = Color(0.08, 0.06, 0.05, 0.98)
		pop_style.border_color = Color(0.95, 0.78, 0.42, 0.9)
		pop_style.set_border_width_all(2)
		pop_style.set_corner_radius_all(4)
		_detail_popup.add_theme_stylebox_override("panel", pop_style)
		var pad := MarginContainer.new()
		pad.add_theme_constant_override("margin_left", 14)
		pad.add_theme_constant_override("margin_right", 14)
		pad.add_theme_constant_override("margin_top", 10)
		pad.add_theme_constant_override("margin_bottom", 10)
		_detail_popup.add_child(pad)
		_detail_popup_label = Label.new()
		_detail_popup_label.custom_minimum_size = Vector2(400, 0)
		_detail_popup_label.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		_detail_popup_label.add_theme_font_override("font", UiStyle.create_font())
		_detail_popup_label.add_theme_font_size_override("font_size", 13)
		_detail_popup_label.add_theme_color_override("font_color", Color(0.88, 0.82, 0.72))
		pad.add_child(_detail_popup_label)
		_root.add_child(_detail_popup)




## 右键选项详情浮层:显示在光标旁,下一次鼠标按下/返回时隐藏。
func _show_detail_popup(text: String, pos: Vector2) -> void:
	if _detail_popup == null or _detail_popup_label == null:
		return
	_detail_popup_label.text = text
	_detail_popup.visible = true
	_detail_popup.reset_size()
	var vp := _root.get_viewport_rect().size
	var sz := _detail_popup.get_combined_minimum_size()
	var p := Vector2(pos.x + 14, pos.y + 14)
	p.x = clampf(p.x, 8, maxf(8, vp.x - sz.x - 8))
	p.y = clampf(p.y, 8, maxf(8, vp.y - sz.y - 8))
	_detail_popup.position = p



