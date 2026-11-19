extends "res://src/Game/ui/MainMenuWidgets.gd"
## 拆分自 src/Game/MainMenu.gd(层 2);这里只放底层可复用的函数。
func open_main() -> void:
	_mode = "main"
	_reset_confirm()
	_rebuild()
	_open()


func open_newgame() -> void:
	_mode = "newgame"
	_newgame_step = 0
	_new_difficulty = 0
	_passive_picked.clear()
	_passive_draw.clear()
	_passive_rerolls = 1
	_passive_key = ""
	_reset_confirm()
	_load_choices()
	_rebuild()
	_open()


func open_loading(title: String, detail: String) -> void:
	_mode = "loading"
	_reset_confirm()
	_rebuild()
	_title.text = title
	_subtitle.text = detail
	_open()


func set_loading_progress(value: float, detail: String = "") -> void:
	var v := clampf(value, 0.0, 1.0)
	if _loading_bar != null:
		_loading_bar.value = v
	if _loading_label != null:
		_loading_label.text = "%d%%" % int(v * 100.0)
	if detail != "":
		_subtitle.text = detail


func in_loading() -> bool:
	return _mode == "loading"


func open_pause() -> void:
	_mode = "pause"
	_reset_confirm()
	_rebuild()
	_open()


func open_slots(action: String) -> void:
	_slots_origin = _mode if _mode != "slots" else _slots_origin
	_mode = "slots"
	_slot_action = action
	_reset_confirm()
	_rebuild()
	_open()


## 选项右键 = 查看详情(选中并刷新摘要),不是全局返回。用 _input 命中测试,
## 因为 STOP 控件会吞右键,按钮自身的 gui_input 不可靠。
func _input(event: InputEvent) -> void:
	if not is_open:
		return
	var mb := event as InputEventMouseButton
	if mb == null or not mb.pressed:
		return
	# 任意鼠标按下先收起详情浮层(下一次右键再显示)。
	_hide_detail_popup()
	if _mode != "newgame" or mb.button_index != MOUSE_BUTTON_RIGHT:
		return
	if not _scroll.get_global_rect().has_point(mb.position):
		return
	var button := _option_button_at(_content, mb.position)
	if button == null:
		return
	get_viewport().set_input_as_handled()
	var callback: Callable = button.get_meta("pick_cb", Callable())
	if callback.is_valid():
		callback.call()
	var kind := str(button.get_meta("detail_kind", ""))
	var detail := _detail_text_for(kind)
	if detail != "":
		_show_detail_popup(detail, mb.position)


func _detail_text_for(kind: String) -> String:
	match kind:
		"race":
			return str(call("_race_info_text"))
		"class":
			return str(call("_class_info_text"))
		"difficulty":
			return str(call("_difficulty_detail_text"))
		"look":
			return str(call("_look_info_text"))
	return ""


func _option_button_at(node: Node, pos: Vector2) -> Button:
	for child in node.get_children():
		if child is Button:
			var button := child as Button
			if not button.disabled and button.has_meta("pick_cb") 					and button.get_global_rect().has_point(pos):
				return button
		var found := _option_button_at(child, pos)
		if found != null:
			return found
	return null


## 滚轮:先让 ScrollContainer 在 GUI 阶段滚动;若事件仍漏到这里,
## 只截断,绝不能落到 CameraRig 缩放世界。
func _unhandled_input(event: InputEvent) -> void:
	if not is_open:
		return
	var mb := event as InputEventMouseButton
	if mb == null:
		return
	if mb.button_index == MOUSE_BUTTON_WHEEL_UP or mb.button_index == MOUSE_BUTTON_WHEEL_DOWN:
		get_viewport().set_input_as_handled()


func close() -> void:
	is_open = false
	_root.visible = false


func in_slots() -> bool:
	return _mode == "slots"


func in_newgame() -> bool:
	return _mode == "newgame"


## Esc/返回:先回到上一开档步骤,再回主菜单。
func back_from_newgame() -> void:
	if _newgame_step > 0:
		_newgame_step -= 1
		_rebuild()
		_open()
	else:
		open_main()


func close_slots() -> void:
	if _mode == "slots":
		call("_on_close_slots")


func show_status(text: String) -> void:
	_status = text
	_update_footer()


func _load_choices() -> void:
	var parsed = JSON.parse_string(bridge.get_player_choices_json())
	_choices = parsed if parsed is Dictionary else {}
	var catalog = JSON.parse_string(bridge.get_passive_catalog_json())
	_passive_catalog = catalog if catalog is Array else []
	var diff = JSON.parse_string(bridge.get_difficulties_json())
	_difficulties = diff if diff is Array else []
	# 句柄按 ID 序数分配,不等于展示顺序;UI 按内容表 order 排序(简单→普通→困难→噩梦)。
	_difficulties.sort_custom(func(a, b): return int(a.get("order", 0)) < int(b.get("order", 0)))
	# 默认难度:取 default==true 的行,否则第一行(开档前选中)。
	if _new_difficulty == 0:
		_new_difficulty = _default_difficulty()
	# 校验/回退当前出身到可见列表,并强制重抽被动(_ensure_choices_for_difficulty 在叶子层 MainMenu 定义)。
	call("_ensure_choices_for_difficulty")
	if not PlayerSpriteCatalog.has(_new_look):
		_new_look = PlayerSpriteCatalog.default_handle()


func _default_difficulty() -> int:
	for row in _difficulties:
		if bool(row.get("default", false)):
			return int(row.get("handle", 0))
	if not _difficulties.is_empty():
		return int(_difficulties[0].get("handle", 0))
	return 0


func _choice_exists(rows: Array, handle: int) -> bool:
	for row in rows:
		if int(row.get("handle", 0)) == handle:
			return true
	return false


func _choice_row(rows: Array, handle: int) -> Dictionary:
	for row in rows:
		if int(row.get("handle", 0)) == handle:
			return row
	return {}


func _pick_race(handle: int) -> void:
	_new_race = handle
	_rebuild()
	_open(false)


func _pick_class(handle: int) -> void:
	_new_class = handle
	_rebuild()
	_open(false)


func _pick_look(handle: int) -> void:
	_new_look = handle
	_rebuild()
	_open(false)


