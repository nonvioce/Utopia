extends CanvasLayer
## 主菜单 / 暂停菜单 / 存档槽界面(Cute Fantasy UI 素材)。
## 只负责界面与信号;暂停模拟、隐藏 HUD、启停输入、真正读档由 Main 统一处理。

signal new_game_requested(race_ref: int, class_ref: int, sprite_ref: int, passive_a: int, passive_b: int, difficulty_ref: int)
signal continue_game
signal quit_game
signal resume_game
signal back_to_menu
signal load_slot_requested(slot: int)
signal resource_packs_requested
signal settings_changed

var bridge
var is_open := false

var _mode := "main"        # main / newgame / pause / slots
var _slot_action := "load" # load / save
var _slots_origin := "main" # slots 界面返回去向(main / pause)
var _settings_origin := "main"
var _confirm_delete := 0
var _confirm_overwrite := 0
var _status := ""

var _choices: Dictionary = {}  # {races:[...], classes:[...]}(仅 player_selectable)
var _difficulties: Array = []   # 全部难度行(get_difficulties_json)
var _new_difficulty := 0        # 当前选择的难度句柄(0 = 未选)
var _new_race := 0
var _new_class := 0
var _new_look := 0
var _newgame_step := 0  # 0 难度 / 1 种族 / 2 职业 / 3 额外被动 / 4 外观
var _passive_catalog: Array = []
var _passive_draw: Array = []      # 本次抽到的 10 条(条目 = 目录行)
var _passive_picked: Array = []    # 已选被动句柄(≤2)
var _passive_focus := 0
var _passive_rerolls := 1
var _passive_key := ""             # 抽签对应的种族+职业;变化才重抽
var _detail_label: Label
var _passive_buttons: Dictionary = {}

var _root: Control
var _bg: ColorRect
var _panel: Panel
var _scroll: ScrollContainer
var _content: VBoxContainer
var _actions: HBoxContainer
var _title: Label
var _subtitle: Label
var _footer: Label
var _loading_bar: ProgressBar
var _loading_label: Label
var _detail_popup: PanelContainer
var _detail_popup_label: Label


func initialize(b) -> void:
	bridge = b
	layer = 30
	_build()


func _build() -> void:
	_root = Control.new()
	_root.name = "MenuRoot"
	_root.set_anchors_preset(Control.PRESET_FULL_RECT)
	_root.mouse_filter = Control.MOUSE_FILTER_STOP
	_root.visible = false
	add_child(_root)

	var bg := ColorRect.new()
	bg.color = Color(0.02, 0.02, 0.04, 0.74)
	bg.set_anchors_preset(Control.PRESET_FULL_RECT)
	bg.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_root.add_child(bg)
	_bg = bg

	var center := CenterContainer.new()
	center.set_anchors_preset(Control.PRESET_FULL_RECT)
	center.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_root.add_child(center)

	_panel = Panel.new()
	_panel.custom_minimum_size = Vector2(900, 620)
	_panel.add_theme_stylebox_override("panel", UiStyle.panel_style("brown"))
	center.add_child(_panel)

	var fill := ColorRect.new()
	fill.color = Color(0.10, 0.075, 0.07, 0.97)
	fill.set_anchors_preset(Control.PRESET_FULL_RECT)
	# 内缩,露出书页边框(边框 16px)
	fill.offset_left = 10
	fill.offset_top = 10
	fill.offset_right = -10
	fill.offset_bottom = -10
	fill.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_panel.add_child(fill)

	var margin := MarginContainer.new()
	margin.set_anchors_preset(Control.PRESET_FULL_RECT)
	margin.add_theme_constant_override("margin_left", 56)
	margin.add_theme_constant_override("margin_right", 56)
	margin.add_theme_constant_override("margin_top", 36)
	margin.add_theme_constant_override("margin_bottom", 26)
	_panel.add_child(margin)

	var box := VBoxContainer.new()
	box.alignment = BoxContainer.ALIGNMENT_CENTER
	box.add_theme_constant_override("separation", 10)
	margin.add_child(box)

	_build_header(box)
	# 内容可滚动;动作行固定在底部,不再被长列表推到屏幕外。
	_scroll = ScrollContainer.new()
	_scroll.custom_minimum_size = Vector2(0, 340)
	_scroll.size_flags_vertical = Control.SIZE_EXPAND_FILL
	_scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	_scroll.vertical_scroll_mode = ScrollContainer.SCROLL_MODE_AUTO
	_scroll.follow_focus = false
	box.add_child(_scroll)

	_content = VBoxContainer.new()
	_content.alignment = BoxContainer.ALIGNMENT_CENTER
	_content.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_content.add_theme_constant_override("separation", 10)
	_scroll.add_child(_content)

	_actions = HBoxContainer.new()
	_actions.alignment = BoxContainer.ALIGNMENT_CENTER
	_actions.add_theme_constant_override("separation", 10)
	box.add_child(_actions)
	_build_footer(box)

	call("_build_detail_popup")


func _build_header(box: VBoxContainer) -> void:
	_title = Label.new()
	_title.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	_title.add_theme_font_override("font", UiStyle.create_font())
	_title.add_theme_font_size_override("font_size", 46)
	_title.add_theme_color_override("font_color", Color(1.0, 0.84, 0.35))
	_title.add_theme_color_override("font_shadow_color", Color(0, 0, 0, 0.75))
	_title.add_theme_constant_override("shadow_offset_x", 3)
	_title.add_theme_constant_override("shadow_offset_y", 3)
	box.add_child(_title)

	_subtitle = Label.new()
	_subtitle.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	_subtitle.add_theme_font_override("font", UiStyle.create_font())
	_subtitle.add_theme_font_size_override("font_size", 15)
	_subtitle.add_theme_color_override("font_color", Color(0.82, 0.74, 0.62))
	box.add_child(_subtitle)

	var spacer := Control.new()
	spacer.custom_minimum_size = Vector2(0, 10)
	box.add_child(spacer)


func _build_footer(box: VBoxContainer) -> void:
	var spacer2 := Control.new()
	spacer2.custom_minimum_size = Vector2(0, 10)
	box.add_child(spacer2)

	_footer = Label.new()
	_footer.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	_footer.add_theme_font_override("font", UiStyle.create_font())
	_footer.add_theme_font_size_override("font_size", 12)
	_footer.add_theme_color_override("font_color", Color(0.62, 0.56, 0.48))
	box.add_child(_footer)

func _rebuild() -> void:
	_hide_detail_popup()
	_loading_bar = null
	_loading_label = null
	var keep_scroll := _scroll.scroll_vertical if _scroll != null else 0
	for child in _content.get_children():
		_content.remove_child(child)
		child.queue_free()
	if _actions != null:
		for child in _actions.get_children():
			_actions.remove_child(child)
			child.queue_free()
	match _mode:
		"slots":
			_build_slots()
		"settings":
			_build_settings()
		"pause":
			_build_pause()
		"newgame":
			call("_build_newgame")
		"loading":
			_build_loading()
		_:
			_build_main()
	_update_footer()
	if _scroll != null:
		_scroll.set_deferred("scroll_vertical", keep_scroll)


func _build_loading() -> void:
	_title.text = "正在加载"
	_subtitle.text = "正在准备世界…"
	var bar := ProgressBar.new()
	bar.min_value = 0.0
	bar.max_value = 1.0
	bar.step = 0.001
	bar.value = 0.0
	bar.show_percentage = false
	bar.custom_minimum_size = Vector2(420, 26)
	bar.size_flags_horizontal = Control.SIZE_SHRINK_CENTER
	var bg := StyleBoxFlat.new()
	bg.bg_color = Color(0.10, 0.075, 0.07, 0.95)
	bg.border_color = Color(0.55, 0.42, 0.28)
	bg.set_border_width_all(2)
	bg.set_corner_radius_all(4)
	var fill := StyleBoxFlat.new()
	fill.bg_color = Color(0.88, 0.65, 0.28)
	fill.set_corner_radius_all(3)
	bar.add_theme_stylebox_override("background", bg)
	bar.add_theme_stylebox_override("fill", fill)
	_content.add_child(bar)
	_loading_bar = bar

	_loading_label = Label.new()
	_loading_label.text = "0%"
	_loading_label.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	_loading_label.add_theme_font_override("font", UiStyle.create_font())
	_loading_label.add_theme_font_size_override("font_size", 14)
	_loading_label.add_theme_color_override("font_color", Color(0.82, 0.74, 0.62))
	_content.add_child(_loading_label)


func _build_main() -> void:
	_title.text = "乌托邦"
	_subtitle.text = "UTOPIA · 冒险与建造"
	_add_button("开始新游戏", Callable(self, "_on_start"))
	var cont := _add_button("继续游戏(自动存档)", Callable(self, "_on_continue"))
	cont.disabled = not _slot_loadable(2)
	_add_button("读取存档", Callable(self, "_on_open_load"))
	_add_button("设置", Callable(self, "_on_open_settings"))
	_add_button("资源包", Callable(self, "_on_open_packs"))
	_add_button("退出游戏", Callable(self, "_on_quit"))


## 新游戏设置分五步:难度 → 种族 → 职业 → 额外被动 → 外观;种族/职业按难度出身过滤。
func _build_pause() -> void:
	_title.text = "已暂停"
	var diff = JSON.parse_string(bridge.get_difficulty_json())
	var diff_name := str(diff.get("name", "")) if diff is Dictionary else ""
	_subtitle.text = ("乌托邦 · 难度:%s" % diff_name) if diff_name != "" else "乌托邦 · UTOPIA"
	_add_button("返回游戏", Callable(self, "_on_resume"))
	_add_button("保存游戏", Callable(self, "_on_open_save"))
	_add_button("读取存档", Callable(self, "_on_open_load"))
	_add_button("设置", Callable(self, "_on_open_settings"))
	_add_button("返回主菜单", Callable(self, "_on_back"))
	_add_button("资源包", Callable(self, "_on_open_packs"))
	_add_button("退出游戏", Callable(self, "_on_quit"))


func _on_open_settings() -> void:
	_settings_origin = "pause" if _mode == "pause" else "main"
	_mode = "settings"
	_rebuild()


## 设置页:画面效果开关,写入 user://settings.json 并即时通知 MainCore 应用。
func _build_settings() -> void:
	_title.text = "设置"
	_subtitle.text = "画面效果 · 即时生效"
	var rows := [
		["render_fog", "分层雾", "清晨/雨天/夜间的大气雾"],
		["render_light_shafts", "体积光束", "阳光/月光穿过树林的束状光"],
		["render_weather_particles", "雨雪粒子", "雨、雪、风暴与溅水"],
		["render_ambient_fx", "节气环境粒子", "花瓣、萤火虫、落叶、浮尘"],
		["render_smoke", "火与烟", "篝火/火把的烟与火星"],
		["render_wind", "植被风摆", "草地与树冠随风摇动"],
		["render_rain_shelter", "雨雪遮蔽", "屋内/屋檐下不落雨雪"],
		["render_post", "动态调色/暗角", "时段与天气驱动的色彩分级"],
		["render_glow", "泛光", "篝火/水面高光的柔光"],
	]
	var current := _read_settings_all()
	for row in rows:
		var key: String = row[0]
		var cb := CheckBox.new()
		cb.text = "%s — %s" % [row[1], row[2]]
		cb.button_pressed = bool(current.get(key, true))
		cb.add_theme_font_override("font", UiStyle.create_font())
		cb.add_theme_font_size_override("font_size", 13)
		cb.add_theme_color_override("font_color", UiStyle.TEXT)
		cb.add_theme_color_override("font_hover_color", UiStyle.GOLD)
		cb.toggled.connect(func(pressed: bool) -> void: _toggle_setting(key, pressed))
		_content.add_child(cb)
	_add_button("返回", Callable(self, "_on_close_settings"))


func _on_close_settings() -> void:
	_mode = _settings_origin
	_rebuild()


func _read_settings_all() -> Dictionary:
	const PATH := "user://settings.json"
	if not FileAccess.file_exists(PATH):
		return {}
	var f := FileAccess.open(PATH, FileAccess.READ)
	if f == null:
		return {}
	var parsed = JSON.parse_string(f.get_as_text())
	return parsed if parsed is Dictionary else {}


func _toggle_setting(key: String, pressed: bool) -> void:
	const PATH := "user://settings.json"
	var data := _read_settings_all()
	data[key] = pressed
	var f := FileAccess.open(PATH, FileAccess.WRITE)
	if f != null:
		f.store_string(JSON.stringify(data, "  "))
	settings_changed.emit()


func _on_open_packs() -> void:
	resource_packs_requested.emit()


func _build_slots() -> void:
	_title.text = "保存游戏" if _slot_action == "save" else "读取存档"
	_subtitle.text = "5 个存档槽 · 槽 2 为自动存档"
	var parsed = JSON.parse_string(bridge.get_save_slots_json())
	var rows: Array = parsed if parsed is Array else []
	for row in rows:
		var slot := int(row.get("slot", 0))
		_add_slot_row(row, slot)
	_add_button("返回", Callable(self, "_on_close_slots"))


func _add_slot_row(row: Dictionary, slot: int) -> void:
	var exists := bool(row.get("exists", false))
	var valid := bool(row.get("valid", false))
	var h := HBoxContainer.new()
	h.add_theme_constant_override("separation", 8)
	h.alignment = BoxContainer.ALIGNMENT_CENTER

	var label := Label.new()
	label.text = _slot_text(row)
	label.custom_minimum_size = Vector2(400, 38)
	label.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	label.add_theme_font_override("font", UiStyle.create_font())
	label.add_theme_font_size_override("font_size", 15)
	label.add_theme_color_override("font_color",
		Color(0.85, 0.78, 0.66) if valid else Color(0.6, 0.55, 0.5))
	h.add_child(label)

	if _slot_action == "save":
		var text := "确认覆盖" if _confirm_overwrite == slot else "保存"
		h.add_child(_small_button(text, func(): _do_save(slot), true))
	else:
		h.add_child(_small_button("读取", func(): load_slot_requested.emit(slot), exists and valid))
	var del_text := "确认删除" if _confirm_delete == slot else "删除"
	h.add_child(_small_button(del_text, func(): _do_delete(slot), exists))
	_content.add_child(h)


func _slot_text(row: Dictionary) -> String:
	var slot := int(row.get("slot", 0))
	var exists := bool(row.get("exists", false))
	var valid := bool(row.get("valid", false))
	var auto_tag := " · 自动存档" if bool(row.get("auto", false)) else ""
	if not exists:
		return "槽 %d%s · 空" % [slot, auto_tag]
	if not valid:
		return "槽 %d%s · 存档损坏(可回退备份)" % [slot, auto_tag]
	var diff_name := str(row.get("difficulty_name", ""))
	var diff_tag := (" · 难度:%s" % diff_name) if diff_name != "" else ""
	return "槽 %d%s · 种子 %d · 第 %d 天%s" % [
		slot, auto_tag, int(row.get("seed", 0)), int(row.get("day", 1)), diff_tag]


func _slot_loadable(slot: int) -> bool:
	var parsed = JSON.parse_string(bridge.get_save_slots_json())
	if not (parsed is Array):
		return false
	for row in parsed:
		if int(row.get("slot", 0)) == slot:
			return bool(row.get("exists", false)) and bool(row.get("valid", false))
	return false


func _do_save(slot: int) -> void:
	if bridge.save_exists(slot) and _confirm_overwrite != slot:
		_confirm_overwrite = slot
		_status = "槽 %d 已有存档;再次点击「确认覆盖」" % slot
		_rebuild()
		return
	_confirm_overwrite = 0
	var ok: bool = bridge.save_slot(slot)
	_status = ("已保存到槽 %d" % slot) if ok else ("保存失败(槽 %d)" % slot)
	_rebuild()


func _do_delete(slot: int) -> void:
	if _confirm_delete != slot:
		_confirm_delete = slot
		_status = "再次点击「确认删除」删除槽 %d" % slot
		_rebuild()
		return
	_confirm_delete = 0
	var ok: bool = bridge.delete_slot(slot)
	_status = ("已删除槽 %d" % slot) if ok else ("删除失败(槽 %d)" % slot)
	_rebuild()


func _update_footer() -> void:
	if _status != "":
		_footer.text = _status
		return
	var seed_value: int = bridge.get_seed() if bridge != null else 0
	_footer.text = "种子 %d · 存档槽 1-5(槽 2 自动存档)" % seed_value


## 一行并排动作按钮:[[文本, Callable, disabled], ...]。


func _make_button(text: String, callback: Callable, width: int, height: int,
		font_size: int) -> Button:
	var button := Button.new()
	button.text = text
	button.custom_minimum_size = Vector2(width, height)
	button.alignment = HORIZONTAL_ALIGNMENT_CENTER
	button.add_theme_font_override("font", UiStyle.create_font())
	button.add_theme_font_size_override("font_size", font_size)
	_apply_button_style(button)
	button.pressed.connect(callback)
	return button


func _add_button(text: String, callback: Callable) -> Button:
	var button := _make_button(text, callback, 360, 46, 18)
	_content.add_child(button)
	return button


func _small_button(text: String, callback: Callable, enabled: bool = true) -> Button:
	var button := Button.new()
	button.text = text
	button.custom_minimum_size = Vector2(96, 38)
	button.alignment = HORIZONTAL_ALIGNMENT_CENTER
	button.add_theme_font_override("font", UiStyle.create_font())
	button.add_theme_font_size_override("font_size", 14)
	_apply_button_style(button)
	button.disabled = not enabled
	button.pressed.connect(callback)
	return button


func _apply_button_style(button: Button) -> void:
	UiStyle.apply_button(button)












func _first_button(node: Node) -> Button:
	for child in node.get_children():
		if child is Button:
			return child
		var nested := _first_button(child)
		if nested != null:
			return nested
	return null








func _hide_detail_popup() -> void:
	if _detail_popup != null:
		_detail_popup.visible = false
