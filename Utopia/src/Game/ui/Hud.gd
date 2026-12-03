extends "res://src/Game/ui/HudActions.gd"
## 拆分自 src/Game/Hud.gd(叶子层);高层逻辑(调用下面各层的函数)。








## M4 多城镇:打开商店前由 InputRouter 设为最近城镇(无 towns 数据 = 1)。






## 玩家面板(P):种族/职业/等级/属性/被动/技能。




## 打开 NPC 对话(数据来自 data/dialogues,由 SimHost.get_dialogue_json 提供)。
























func _process(delta: float) -> void:
	if bridge != null and bridge.is_ready():
		var version: int = bridge.get_world_version()
		if version != _world_version:
			_world_version = version
			_inventory_open = false
			_craft_open = false
			_trade_open = false
			_quest_open = false
			_machine_open = false
			_dialogue_open = false
			_player_open = false
			_return_cursor()
			_cursor.clear()
			_drag_active = false
			_dialogue = {}
			_dialogue_node = ""
			_toasts.clear()
			_hit_count = 0
			_kill_count = 0
			_gather_count = 0
			_seen_auto_tick = int(bridge.get_last_auto_save_tick())
			_morality_seen = false
			_last_phase = -1
			_reset_mutation_view()
		_consume_events(delta)
		var phase_now := int(bridge.get_phase())
		if _last_phase >= 0 and phase_now != _last_phase:
			match phase_now:
				1: toast("天亮了")
				2: toast("黄昏降临,天色渐暗")
				3: toast("夜晚降临,寻找火光")
		_last_phase = phase_now
		_poll_world_services(delta)
		var auto_tick := int(bridge.get_last_auto_save_tick())
		if auto_tick != 0 and auto_tick != _seen_auto_tick:
			_seen_auto_tick = auto_tick
			toast("自动存档完成(槽 2,tick %d)" % auto_tick)
	if decor_bar != null:
		decor_bar.visible = _decor_bar_open and not has_panel_open()
	for i in range(_toasts.size() - 1, -1, -1):
		var t: Dictionary = _toasts[i]
		t["life"] = float(t["life"]) - delta
		if float(t["life"]) <= 0.0:
			_toasts.remove_at(i)
	mouse_filter = Control.MOUSE_FILTER_STOP if has_panel_open() else Control.MOUSE_FILTER_IGNORE
	queue_redraw()




## 道德/商店/任务/成就/背包/天赋待选的低频轮询(每帧解析 JSON 没必要)。
func _poll_world_services(delta: float) -> void:
	_poll_mutations(delta)
	_moral_poll -= delta
	if _moral_poll <= 0.0:
		_moral_poll = 0.25
		var moral_now := _morality_cache
		var moral_value := int(moral_now.get("value", 0)) if moral_now is Dictionary else 0
		if _morality_seen and moral_value != _last_morality:
			toast("道德 %s%d → %d · %s" % ["+" if moral_value >= _last_morality else "",
				moral_value - _last_morality, moral_value,
				GameText.morality_state_name(int(moral_now.get("state", 0)))])
		_last_morality = moral_value
		_morality_seen = true
	_shop_poll -= delta
	if _shop_poll <= 0.0:
		_shop_poll = 0.3
		var shop = JSON.parse_string(bridge.get_shop_json_at(_shop_town))
		_shop = shop if shop is Array else []
		var market = JSON.parse_string(bridge.get_market_summary_json())
		_market = market if market is Dictionary else {}
		var quests = JSON.parse_string(bridge.get_quests_json())
		_quests = quests if quests is Dictionary else {}
		var achs = JSON.parse_string(bridge.get_achievements_json())
		_achievements = achs if achs is Array else []
		_poll_landmarks()
		if _machine_open:
			var pc: Vector2i = bridge.get_player_cell()
			var ms = JSON.parse_string(bridge.get_machines_near_json(pc.x, pc.y, 12))
			_machines = ms if ms is Array else []
			_machine_details.clear()
			for row in _machines:
				var mid := int(row.get("id", 0))
				var detail = JSON.parse_string(bridge.get_machine_json(mid))
				if detail is Dictionary:
					_machine_details[mid] = detail
	_inv_poll -= delta
	if _inv_poll <= 0.0:
		_inv_poll = 0.1
		_reload_inventory()
		if _player_open:
			_reload_sheet()
	_draft_poll -= delta
	if _draft_poll <= 0.0:
		_draft_poll = 0.3
		var draft = JSON.parse_string(bridge.get_talent_draft_json())
		_draft = draft if draft is Dictionary else {}
		if draft_pending() and _player_open:
			_reload_sheet()


func _draw() -> void:
	if _font == null:
		return
	var vp := size
	if bridge != null and bridge.get_fatal_error() != "":
		_draw_fatal(vp)
		return
	if bridge == null or not bridge.is_ready():
		return
	_draw_vitals()
	_draw_clock(vp)
	_draw_skills(vp)
	if not _inventory_open:
		_draw_hotbar(vp)
	_draw_mine_progress(vp)
	_draw_hover_info(vp)
	_draw_hints(vp)
	_draw_toasts(vp)
	_focus_hits.clear()
	if _inventory_open:
		_draw_inventory_panel(vp)
	if _craft_open:
		_draw_craft_panel(vp)
	if _trade_open:
		_draw_trade_panel(vp)
	if _quest_open:
		_draw_quest_panel(vp)
	if _machine_open:
		_draw_machine_panel(vp)
	if _dialogue_open:
		_draw_dialogue_panel(vp)
	if _player_open:
		_draw_player_panel(vp)
	_draw_talent_draft(vp)
	if _ring_active:
		_draw_ring_menu(vp)
	_draw_focus(vp)
	if not bridge.is_player_alive():
		_draw_death(vp)


func _gui_input(event: InputEvent) -> void:
	var motion := event as InputEventMouseMotion
	if motion != null:
		_handle_drag_input(motion)
		return
	var mb := event as InputEventMouseButton
	if mb == null:
		return
	if not mb.pressed:
		if mb.button_index == MOUSE_BUTTON_LEFT or mb.button_index == MOUSE_BUTTON_RIGHT:
			_drag_active = false
		return
	var pos := mb.position
	if draft_pending():
		_handle_panel_input("draft", mb, pos)
		return
	if _inventory_open or _player_open:
		for hit in _tab_hits:
			if (hit["rect"] as Rect2).has_point(pos):
				var tab := int(hit["tab"])
				if tab == 1 and _inventory_open:
					_return_cursor()
					_inventory_open = false
					_player_open = true
				elif tab == 0 and _player_open:
					_player_open = false
					_inventory_open = true
				accept_event()
				return
	if _dialogue_open:
		_handle_panel_input("dialogue", mb, pos)
		return
	if (mb.button_index == MOUSE_BUTTON_WHEEL_UP
			or mb.button_index == MOUSE_BUTTON_WHEEL_DOWN) and has_panel_open():
		if _inventory_open:
			_inv_page += -1 if mb.button_index == MOUSE_BUTTON_WHEEL_UP else 1
			_inv_page = clampi(_inv_page, 0, _inv_pages - 1)
		accept_event()
		return
	if _inventory_open:
		_handle_slot_input(mb, pos)
	elif _craft_open:
		_handle_panel_input("recipe", mb, pos)
	elif _trade_open:
		_handle_panel_input("trade", mb, pos)
	elif _quest_open:
		_handle_panel_input("board", mb, pos)
	elif _machine_open:
		_handle_panel_input("machine", mb, pos)
	elif _player_open:
		_handle_panel_input("skill", mb, pos)
		_handle_panel_input("skill_active", mb, pos)
		_handle_panel_input("respec", mb, pos)


func _handle_drag_input(motion: InputEventMouseMotion) -> void:
	if _inventory_open and _drag_active:
		_drag_to(motion.position)


## 背包面板:物品格 → 装备槽 → 光标堆落下(顺序即命中优先级)。
func _handle_slot_input(mb: InputEventMouseButton, pos: Vector2) -> void:
	var slot_hit := _slot_at(pos)
	if not slot_hit.is_empty():
		var slot := int(slot_hit["slot"])
		if mb.button_index == MOUSE_BUTTON_LEFT and mb.shift_pressed and _cursor.is_empty():
			if bridge.quick_move_inventory_slot(slot):
				toast("已快速移动")
			_reload_inventory()
			accept_event()
			return
		if mb.button_index == MOUSE_BUTTON_LEFT or mb.button_index == MOUSE_BUTTON_RIGHT:
			_click_slot(slot, mb.button_index)
			accept_event()
			return
	for equip_hit in _equip_hits:
		if (equip_hit["rect"] as Rect2).has_point(pos):
			if mb.button_index == MOUSE_BUTTON_LEFT:
				if mb.shift_pressed:
					bridge.unequip(int(equip_hit["slot"]))
				else:
					_click_equip(int(equip_hit["slot"]))
			accept_event()
			return
	if not _cursor.is_empty() and mb.button_index == MOUSE_BUTTON_LEFT:
		_drop_cursor(false)
		accept_event()
		return
	if not _cursor.is_empty() and mb.button_index == MOUSE_BUTTON_RIGHT:
		_drop_cursor(true)
		accept_event()
		return


## 面板焦点命中:kind 与 _focus_hits 里登记的类型一致(对话/配方/交易/委托/机器)。
func _handle_panel_input(kind: String, mb: InputEventMouseButton, pos: Vector2) -> void:
	for i in range(_focus_hits.size()):
		var hit: Dictionary = _focus_hits[i]
		if str(hit.get("kind", "")) != kind:
			continue
		if not (hit["rect"] as Rect2).has_point(pos):
			continue
		_ui_focus = i
		match kind:
			"dialogue":
				if mb.button_index == MOUSE_BUTTON_LEFT:
					_dialogue_choose(int(hit["index"]))
			"recipe":
				if mb.button_index == MOUSE_BUTTON_LEFT:
					if bool(hit["can"]):
						bridge.craft(int(hit["recipe"]), 1)
					else:
						toast("材料/知识/工作站不足")
			"trade":
				if mb.button_index == MOUSE_BUTTON_LEFT:
					bridge.trade_buy_at(_shop_town, int(hit["item"]), 1)
				elif mb.button_index == MOUSE_BUTTON_RIGHT:
					bridge.trade_sell_at(_shop_town, int(hit["item"]), 1)
			"board":
				if mb.button_index == MOUSE_BUTTON_LEFT:
					if bool(hit.get("taken", false)):
						toast("该委托已被接取")
					else:
						bridge.quest_accept_board(int(hit["index"]))
			"machine":
				if mb.button_index == MOUSE_BUTTON_LEFT:
					_activate_focus(false)
				elif mb.button_index == MOUSE_BUTTON_RIGHT:
					_activate_focus(true)
			"skill":
				if mb.button_index == MOUSE_BUTTON_LEFT:
					if not bridge.upgrade_skill(int(hit["skill"])):
						toast("天赋点不足或已达上限")
					_reload_sheet()
			"skill_active":
				if mb.button_index == MOUSE_BUTTON_LEFT:
					if not bridge.upgrade_skill(int(hit["skill"])):
						toast("天赋点不足或已达上限")
					_reload_sheet()
				elif mb.button_index == MOUSE_BUTTON_RIGHT:
					var slots: Array = _sheet.get("active_slots", [0, 0])
					var slot := 0 if int(slots[0]) == 0 else (1 if int(slots[1]) == 0 else 0)
					if bridge.set_active_skill(slot, int(hit["skill"])):
						toast("已放入主动槽 %s" % ("Q" if slot == 0 else "E"))
					_reload_sheet()
			"respec":
				if mb.button_index == MOUSE_BUTTON_LEFT:
					if bridge.respec_skills():
						toast("洗点完成,天赋点已返还")
					else:
						toast("洗点失败:金币不足或噩梦难度")
					_reload_sheet()
			"draft_choice":
				if mb.button_index == MOUSE_BUTTON_LEFT and bridge.choose_talent_draft(int(hit["index"])):
					_draft = {}
					toast("已获得新技能")
					_reload_sheet()
			"draft_skip":
				if mb.button_index == MOUSE_BUTTON_LEFT and bridge.skip_talent_draft():
					_draft = {}
					toast("已跳过,天赋点 +1")
					_reload_sheet()
		accept_event()
		return
