extends "res://src/Game/ui/MainMenuControls.gd"
## 拆分自 src/Game/MainMenu.gd(叶子层);高层逻辑(调用下面各层的函数)。
func _add_choice_row(rows: Array, selected: int, is_race: bool) -> void:
	var flow := HFlowContainer.new()
	flow.alignment = FlowContainer.ALIGNMENT_CENTER
	flow.add_theme_constant_override("h_separation", 8)
	flow.add_theme_constant_override("v_separation", 6)
	_content.add_child(flow)
	for row in rows:
		var h := int(row.get("handle", 0))
		var label := GameText.race_name(bridge, h) if is_race else GameText.class_display_name(bridge, h)
		var cb := _pick_race.bind(h) if is_race else _pick_class.bind(h)
		flow.add_child(_choice_button(label, selected == h, cb, 150, 42, 16,
			"race" if is_race else "class"))


func _add_look_row(rows: Array) -> void:
	var flow := HFlowContainer.new()
	flow.alignment = FlowContainer.ALIGNMENT_CENTER
	flow.add_theme_constant_override("h_separation", 8)
	flow.add_theme_constant_override("v_separation", 6)
	_content.add_child(flow)
	for row in rows:
		var h := int(row.get("handle", 0))
		flow.add_child(_choice_button(
			str(row.get("name", "外观 #%d" % h)), _new_look == h, _pick_look.bind(h),
			112, 38, 14, "look"))


func _build_newgame() -> void:
	_title.text = "新的冒险"
	match _newgame_step:
		1:
			_build_confirm_step()
		_:
			_build_origin_step()


## P2:开档 3 步(难度 + 出身同屏 → 确认 → 开始);额外天赋延后到升级三选一。
func _build_origin_step() -> void:
	_subtitle.text = "第 1 步 / 3 · 难度与出身(左选右详,可随时改)"
	_add_section_label("难度")
	var diff_flow := HFlowContainer.new()
	diff_flow.alignment = FlowContainer.ALIGNMENT_CENTER
	diff_flow.add_theme_constant_override("h_separation", 8)
	_content.add_child(diff_flow)
	for row in _difficulties:
		var dh := int(row.get("handle", 0))
		diff_flow.add_child(_choice_button(str(row.get("name", "难度 #%d" % dh)),
			_new_difficulty == dh, _pick_difficulty.bind(dh), 180, 34, 14, "difficulty"))
	_add_section_label("种族")
	_add_choice_row(_visible_races(), _new_race, true)
	_add_section_label("职业")
	_add_choice_row(_visible_classes(), _new_class, false)
	_add_section_label("外观")
	_add_look_row(PlayerSpriteCatalog.entries())
	_content.add_child(_info_label(_origin_summary_text()))
	_add_action_row([
		["返回", _on_back_to_main, false],
		["下一步:确认", _go_step.bind(1), _difficulties.is_empty() or _visible_races().is_empty() or _visible_classes().is_empty()],
	])


func _build_confirm_step() -> void:
	_subtitle.text = "第 2 步 / 3 · 确认出身"
	_add_section_label("确认")
	_content.add_child(_info_label(
		"%s · %s\n难度:%s\n%s\n\n额外天赋不再在开档时选择:升级后的三选一会提供同样的一般技能。" % [
			GameText.race_name(bridge, _new_race), GameText.class_display_name(bridge, _new_class),
			str(_difficulty_row().get("name", "普通")), str(_look_info_text())]))
	var preview := TextureRect.new()
	preview.texture = PlayerSpriteCatalog.preview_texture(_new_look)
	preview.custom_minimum_size = Vector2(120, 120)
	preview.size_flags_horizontal = Control.SIZE_SHRINK_CENTER
	preview.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
	preview.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
	preview.texture_filter = CanvasItem.TEXTURE_FILTER_NEAREST
	_content.add_child(preview)
	_add_action_row([
		["上一步", _go_step.bind(0), false],
		["开始冒险", _on_new_game_start, false],
	])


## 同屏出身摘要(难度特性 + 种族/职业一行 + 外观)。
func _origin_summary_text() -> String:
	var lines := PackedStringArray()
	var diff := _difficulty_row()
	if not diff.is_empty():
		lines.append("难度:%s" % str(diff.get("name", "普通")))
		lines.append(str(diff.get("description", "")))
	lines.append("")
	lines.append("%s · %s" % [
		GameText.race_name(bridge, _new_race), GameText.class_display_name(bridge, _new_class)])
	lines.append(str(_race_info_text()))
	lines.append(str(_class_info_text()))
	lines.append(str(_look_info_text()))
	return "\n".join(lines)


## 左右分栏:左 = 选项列表,右 = 详情。返回 [left, right] 两个 VBox。
func _go_step(step: int) -> void:
	_newgame_step = clampi(step, 0, 1)
	_rebuild()
	_open()


## 当前难度允许的出身列表(按 allowed_tiers 过滤)。
func _visible_races() -> Array:
	var out: Array = []
	for row in _choices.get("races", []):
		if _difficulty_allows(row):
			out.append(row)
	return out


func _visible_classes() -> Array:
	var out: Array = []
	for row in _choices.get("classes", []):
		if _difficulty_allows(row):
			out.append(row)
	return out


func _difficulty_row() -> Dictionary:
	for row in _difficulties:
		if int(row.get("handle", 0)) == _new_difficulty:
			return row
	return {}


## 难度是否允许该出身行:allowed_tiers 为空 = 全允许。
func _difficulty_allows(row: Dictionary) -> bool:
	# D.2:噩梦禁止带生存免疫的种族。
	if bool(_difficulty_row().get("ironman", false)) and bool(row.get("survival_immunity", false)):
		return false
	var allowed: Array = _difficulty_row().get("allowed_tiers", [])
	if allowed.is_empty():
		return true
	return allowed.has(str(row.get("power_tier", "standard")))


func _pick_difficulty(handle: int) -> void:
	_new_difficulty = handle
	_ensure_choices_for_difficulty()
	_rebuild()
	_open(false)


## 难度/出身变化后:不合法出身回退到可见列表第一项,并强制重抽被动。
func _ensure_choices_for_difficulty() -> void:
	var races := _visible_races()
	if not _choice_exists(races, _new_race):
		_new_race = int(races[0].get("handle", 0)) if not races.is_empty() else 0
	var classes := _visible_classes()
	if not _choice_exists(classes, _new_class):
		_new_class = int(classes[0].get("handle", 0)) if not classes.is_empty() else 0
	_passive_key = ""


func _difficulty_detail_text() -> String:
	var row := _difficulty_row()
	if row.is_empty():
		return "没有可选难度(检查 data/difficulties/*.json)"
	var lines := PackedStringArray()
	var desc := str(row.get("description", ""))
	if desc != "":
		lines.append(desc)
	var features: Array = row.get("features", [])
	if not features.is_empty():
		lines.append("")
		lines.append("特性:")
		for f in features:
			lines.append("· " + str(f))
	if bool(row.get("ironman", false)):
		lines.append("")
		lines.append("可用出身:劣势种族/职业")
	return "\n".join(lines)


func _race_info_text() -> String:
	var row := _choice_row(_choices.get("races", []), _new_race)
	if row.is_empty():
		return "没有可选种族(请在 data/races/*.json 标记 player_selectable)"
	var desc := str(row.get("description", ""))
	var stats := "力量 %d · 敏捷 %d · 智力 %d · 体质 %d\n生命 %d · 法力 %d · 攻击 %d%s" % [
		int(row.get("str", 0)), int(row.get("agi", 0)), int(row.get("int", 0)),
		int(row.get("vit", 0)),
		50 + int(row.get("vit", 0)) * 5, 20 + int(row.get("int", 0)) * 5,
		5 + int(row.get("str", 0)),
		" · 卵生" if bool(row.get("egg_laying", false)) else ""]
	var lines := PackedStringArray()
	if desc != "":
		lines.append(desc)
	lines.append(stats)
	lines.append("")
	lines.append("种族被动:")
	lines.append_array(_passive_lines(row.get("passives", [])))
	return "\n".join(lines)


func _class_info_text() -> String:
	var row := _choice_row(_choices.get("classes", []), _new_class)
	if row.is_empty():
		return "没有可选职业(请在 data/classes/*.json 标记 player_selectable)"
	var names := PackedStringArray()
	for skill in row.get("skills", []):
		names.append(GameText.skill_name(bridge, int(skill)))
	var lines := PackedStringArray()
	var desc := str(row.get("description", ""))
	if desc != "":
		lines.append(desc)
	lines.append("初始技能:" + ("、".join(names) if not names.is_empty() else "无"))
	lines.append("")
	lines.append("职业被动:")
	lines.append_array(_passive_lines(row.get("passives", [])))
	return "\n".join(lines)


## 被动 id 列表 → ["· 名字 —— 效果"] 行。
func _passive_lines(ids: Array) -> PackedStringArray:
	var lines := PackedStringArray()
	for pid in ids:
		var row := _catalog_by_id(str(pid))
		if row.is_empty():
			continue
		lines.append("· %s —— %s" % [GameText.passive_name(bridge, int(row.get("handle", 0))),
			str(row.get("description", ""))])
	if lines.is_empty():
		lines.append("· 无")
	return lines


func _catalog_by_id(pid: String) -> Dictionary:
	for row in _passive_catalog:
		if str(row.get("id", "")) == pid:
			return row
	return {}


## 抽签:排除纯负面诅咒 + 当前种族/职业已带的被动;种族或职业变化才重抽。
func _ensure_passive_draw() -> void:
	var key := "%d-%d" % [_new_race, _new_class]
	if _passive_key == key and _passive_draw.size() > 0:
		return
	_passive_key = key
	_draw_passives()


func _draw_passives() -> void:
	_passive_picked.clear()
	_passive_draw.clear()
	var exclude := {}
	for pid in _choice_row(_choices.get("races", []), _new_race).get("passives", []):
		exclude[str(pid)] = true
	for pid in _choice_row(_choices.get("classes", []), _new_class).get("passives", []):
		exclude[str(pid)] = true
	var pool: Array = []
	for row in _passive_catalog:
		if bool(row.get("curse", false)):
			continue
		if exclude.has(str(row.get("id", ""))):
			continue
		pool.append(row)
	pool.shuffle()
	for i in mini(10, pool.size()):
		_passive_draw.append(pool[i])
	_passive_focus = int(_passive_draw[0].get("handle", 0)) if not _passive_draw.is_empty() else 0


func _passive_row_text(row: Dictionary) -> String:
	var h := int(row.get("handle", 0))
	var mark := "●" if _passive_picked.has(h) else "○"
	return "%s %s" % [mark, GameText.passive_name(bridge, h)]


func _passive_detail_text(handle: int) -> String:
	var row := _catalog_row(handle)
	if row.is_empty():
		return "没有可选的额外天赋"
	var lines := PackedStringArray()
	lines.append(GameText.passive_name(bridge, handle))
	lines.append(str(row.get("description", "")))
	lines.append("")
	lines.append("方向:" + _direction_name(str(row.get("direction", ""))))
	lines.append("")
	lines.append("点击左侧名字选择,最多 2 个。")
	return "\n".join(lines)


func _catalog_row(handle: int) -> Dictionary:
	for row in _passive_catalog:
		if int(row.get("handle", 0)) == handle:
			return row
	return {}


func _direction_name(dir: String) -> String:
	match dir:
		"gather": return "采集"
		"farm": return "农业"
		"herd": return "牧业"
		"combat": return "战斗"
		"economy": return "经济"
		"tech": return "科技"
	return "通用"


func _set_passive_focus(handle: int) -> void:
	_passive_focus = handle
	if _detail_label != null:
		_detail_label.text = _passive_detail_text(handle)


func _toggle_passive(handle: int) -> void:
	if _passive_picked.has(handle):
		_passive_picked.erase(handle)
	elif _passive_picked.size() < 2:
		_passive_picked.append(handle)
	else:
		_status = "最多只能选 2 个额外天赋"
		_update_footer()
		return
	_rebuild()
	_open()


func _reroll_passives() -> void:
	if _passive_rerolls <= 0:
		return
	_passive_rerolls -= 1
	_draw_passives()
	_rebuild()
	_open()


func _look_info_text() -> String:
	if _new_look == 0:
		return "未选择外观:将按种族自动选择贴图"
	return "外观:%s(可随时在开档界面更换;不影响属性)" % PlayerSpriteCatalog.name_of(_new_look)


func _on_start() -> void:
	open_newgame()


func _on_new_game_start() -> void:
	if _difficulty_row().is_empty():
		_status = "没有可用的难度(检查 data/difficulties 数据)"
		_update_footer()
		return
	if _visible_races().is_empty() or _visible_classes().is_empty():
		_status = "没有可用的种族/职业(当前难度限制出身,检查 player_selectable 数据)"
		_update_footer()
		return
	if _new_race == 0 or _new_class == 0:
		_status = "没有可用的种族/职业(检查 player_selectable 数据)"
		_update_footer()
		return
	# P2:开档不再选额外天赋;首次升级三选一提供同样的一般技能。
	new_game_requested.emit(_new_race, _new_class, _new_look, 0, 0, _new_difficulty)


func _on_back_to_main() -> void:
	open_main()


func _on_continue() -> void:
	continue_game.emit()


func _on_quit() -> void:
	quit_game.emit()


func _on_resume() -> void:
	resume_game.emit()


func _on_back() -> void:
	back_to_menu.emit()


func _on_open_load() -> void:
	open_slots("load")


func _on_open_save() -> void:
	open_slots("save")


func _on_close_slots() -> void:
	if _slots_origin == "main":
		open_main()
	else:
		open_pause()
