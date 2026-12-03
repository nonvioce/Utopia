extends "res://src/Game/ui/HudPanels.gd"
## HUD 面板开关 / 对话 / 焦点导航（从 Hud 拆出）。

const CONSUME_ACTION := preload("res://src/Game/shared/ConsumeAction.gd")

func initialize(b) -> void:
	bridge = b
	process_priority = 30
	_font = UiStyle.create_font()
	mouse_filter = Control.MOUSE_FILTER_IGNORE
	set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	decor_bar = DECOR_BAR.new()
	decor_bar.name = "DecorBar"
	add_child(decor_bar)
	decor_bar.initialize(bridge, self)


## 装饰栏(B):选择 → 半透明预览 → 左键放置 / R 旋转 / 右键拆除 / Esc 取消。
func toggle_decor_bar() -> void:
	_decor_bar_open = not _decor_bar_open
	if decor_bar == null:
		return
	if _decor_bar_open:
		decor_bar.ensure_catalog()
		decor_bar.visible = not has_panel_open()
		toast("装饰栏:B 关闭 · 点击装饰选中")
	else:
		decor_bar.cancel()
		decor_bar.visible = false
		toast("装饰栏已关闭")


func decor_active() -> bool:
	return _decor_bar_open and decor_bar != null and decor_bar.active()


## 装饰栏是否展开(键盘 1–4 切分类的入口条件)。
func decor_bar_open() -> bool:
	return _decor_bar_open and decor_bar != null and decor_bar.visible


## 切换装饰分类标签(0 全部 / 1 功能 / 2 观赏 / 3 主题)。
func set_decor_category(index: int) -> void:
	if decor_bar != null:
		decor_bar.set_category(index)


func decor_handle() -> int:
	return decor_bar.selected_handle() if decor_bar != null else 0


func decor_id() -> String:
	return decor_bar.selected_id() if decor_bar != null else ""


func decor_rot() -> int:
	return decor_bar.rotation() if decor_bar != null else 0


func rotate_decor() -> bool:
	return decor_bar != null and decor_bar.rotate()


func cancel_decor() -> void:
	if decor_bar != null:
		decor_bar.cancel()

func set_hotbar_selection(index: int) -> void:
	_hotbar_selected = clampi(index, 0, HOTBAR_SLOTS - 1)
	queue_redraw()

## 截图模式关掉悬停叠层(选中框 + 「x,y · 地形 · 距离 N」);普通玩法不动。
func set_overlay_enabled(value: bool) -> void:
	overlay_enabled = value
	queue_redraw()

func toggle_inventory() -> void:
	_return_cursor()
	_dialogue_open = false
	_inventory_open = not _inventory_open
	if _inventory_open:
		_craft_open = false
		_trade_open = false
		_quest_open = false
	_ui_focus = 0

func toggle_craft() -> void:
	_return_cursor()
	_dialogue_open = false
	_craft_open = not _craft_open
	if _craft_open:
		_inventory_open = false
		_trade_open = false
		_quest_open = false
	_ui_focus = 0

func set_shop_town(town_id: int) -> void:
	_shop_town = maxi(1, town_id)
	_shop_poll = 0.0

func toggle_trade() -> void:
	_return_cursor()
	_dialogue_open = false
	_trade_open = not _trade_open
	if _trade_open:
		_inventory_open = false
		_craft_open = false
		_quest_open = false
	_ui_focus = 0

func toggle_quest() -> void:
	_return_cursor()
	_dialogue_open = false
	_quest_open = not _quest_open
	if _quest_open:
		_inventory_open = false
		_craft_open = false
		_trade_open = false
		_machine_open = false
	_ui_focus = 0

func toggle_player() -> void:
	_return_cursor()
	_dialogue_open = false
	_player_open = not _player_open
	if _player_open:
		_inventory_open = false
		_craft_open = false
		_trade_open = false
		_quest_open = false
		_machine_open = false
		_reload_sheet()
	_ui_focus = 0

func toggle_machines() -> void:
	_return_cursor()
	_dialogue_open = false
	_machine_open = not _machine_open
	if _machine_open:
		_inventory_open = false
		_craft_open = false
		_trade_open = false
		_quest_open = false
	_ui_focus = 0

func open_dialogue(npc: int, data: Dictionary) -> void:
	if data.is_empty():
		return
	_dialogue = data
	_dialogue_npc = npc
	_dialogue_node = str(data.get("start", ""))
	if _dialogue_node == "":
		var nodes: Array = data.get("nodes", [])
		if not nodes.is_empty():
			_dialogue_node = str(nodes[0].get("id", ""))
	close_panels()
	_dialogue_open = true
	_ui_focus = 0
	queue_redraw()

func close_dialogue() -> void:
	_dialogue_open = false
	_dialogue = {}
	_dialogue_node = ""

func _dialogue_choose(index: int) -> void:
	var node := _dialogue_node_data()
	var options: Array = node.get("options", [])
	if index < 0 or index >= options.size():
		return
	var opt: Dictionary = options[index]
	match int(opt.get("action", 0)):
		0:
			close_dialogue()
		1:
			close_dialogue()
			if not _trade_open:
				toggle_trade()
		2:
			var quest := int(opt.get("quest", 0))
			if quest != 0:
				bridge.quest_accept_ref(quest)
				toast("已接取任务")
		3:
			_dialogue_node = str(opt.get("next", ""))
			_ui_focus = 0
			queue_redraw()

func close_panels() -> void:
	_return_cursor()
	_inventory_open = false
	_craft_open = false
	_trade_open = false
	_quest_open = false
	_machine_open = false
	_dialogue_open = false
	_player_open = false
	_ring_active = false

func has_panel_open() -> bool:
	return _inventory_open or _craft_open or _trade_open or _quest_open or _machine_open \
		or _dialogue_open or _player_open or draft_pending()

func set_ring(active: bool, index: int) -> void:
	_ring_active = active
	_ring_index = index
	_ring_count = bridge.get_player_skill_count() if bridge != null and bridge.is_ready() else 0

func set_input_device(gamepad: bool) -> void:
	_input_gamepad = gamepad

func ui_nav(dx: int, dy: int) -> void:
	if _focus_hits.is_empty():
		return
	if _inventory_open:
		# 网格 5 列:左右走 1 格,上下走 1 行。
		var step := INV_COLS if dy != 0 else 1
		var d := dy if dy != 0 else dx
		if d == 0:
			return
		_ui_focus = clampi(_ui_focus + signi(d) * step, 0, _focus_hits.size() - 1)
		return
	var d2 := dy if dy != 0 else dx
	if d2 == 0:
		return
	_ui_focus = clampi(_ui_focus + signi(d2), 0, _focus_hits.size() - 1)

func ui_confirm() -> void:
	_activate_focus(false)

func ui_secondary() -> void:
	_activate_focus(true)

func ui_cancel() -> void:
	if has_panel_open():
		close_panels()
		return
	close_panels()

func _activate_focus(secondary: bool) -> void:
	if _ui_focus < 0 or _ui_focus >= _focus_hits.size():
		return
	var hit: Dictionary = _focus_hits[_ui_focus]
	match str(hit.get("kind", "")):
		"dialogue":
			_dialogue_choose(int(hit["index"]))
		"item":
			if secondary:
				bridge.drop_item(int(hit["item"]), 1)
			else:
				CONSUME_ACTION.use(bridge, self, int(hit["item"]))
		"equip":
			bridge.unequip(int(hit["slot"]))
		"recipe":
			if bool(hit.get("can", false)):
				bridge.craft(int(hit["recipe"]), 1)
			else:
				toast("材料/知识/工作站不足")
		"trade":
			if secondary:
				bridge.trade_sell_at(_shop_town, int(hit["item"]), 1)
			else:
				bridge.trade_buy_at(_shop_town, int(hit["item"]), 1)
		"board":
			if not bool(hit.get("taken", false)):
				bridge.quest_accept_board(int(hit["index"]))
			else:
				toast("该委托已被接取")
		"machine":
			_activate_machine(hit, secondary)
		"skill":
			if not bridge.upgrade_skill(int(hit["skill"])):
				toast("天赋点不足或已达上限")
			_reload_sheet()
		"skill_active":
			if secondary:
				var slots: Array = _sheet.get("active_slots", [0, 0])
				var slot := 0 if int(slots[0]) == 0 else (1 if int(slots[1]) == 0 else 0)
				if bridge.set_active_skill(slot, int(hit["skill"])):
					toast("已放入主动槽 %s" % ("Q" if slot == 0 else "E"))
			elif not bridge.upgrade_skill(int(hit["skill"])):
				toast("天赋点不足或已达上限")
			_reload_sheet()
		"respec":
			if bridge.respec_skills():
				toast("洗点完成,天赋点已返还")
			else:
				toast("洗点失败:金币不足或噩梦难度")
			_reload_sheet()
		"draft_choice":
			if bridge.choose_talent_draft(int(hit["index"])):
				_draft = {}
				toast("已获得新技能")
				_reload_sheet()
		"draft_skip":
			if bridge.skip_talent_draft():
				_draft = {}
				toast("已跳过,天赋点 +1")
				_reload_sheet()

## 机器焦点:开关/时钟点击切换;无配方机器点击旋转;否则投料/取货。
func _activate_machine(hit: Dictionary, secondary: bool) -> void:
	var mid := int(hit.get("machine", 0))
	var detail: Dictionary = _machine_details.get(mid, {})
	if bool(hit.get("logic", false)):
		bridge.machine_toggle(mid)
		return
	var inputs: Array = detail.get("process_inputs", [])
	var outputs: Array = detail.get("process_outputs", [])
	if not secondary and inputs.is_empty():
		bridge.set_machine_rotation(mid, (int(detail.get("rot", 0)) + 1) % 4)
		return
	if secondary:
		if outputs.is_empty():
			toast("该机器没有产物")
		else:
			bridge.machine_extract(mid, int(outputs[0]), 1)
		return
	if inputs.is_empty():
		toast("该机器不需要投料")
		return
	var item := int(inputs[0])
	if int(_inv_counts.get(item, 0)) <= 0:
		toast("缺少投料:" + GameText.item_name(bridge, item))
	else:
		bridge.machine_insert(mid, item, 1)


func set_mine_progress(progress: float, label: String) -> void:
	_mine_progress = progress
	_mine_label = label
	queue_redraw()
