extends "res://src/Game/input/InputRouterActions.gd"
## 拆分自 src/Game/InputRouter.gd(叶子层);高层逻辑(调用下面各层的函数)。

## 轻点只发 1 格目标;按住超过 HOLD_DELAY 后改发 6 格前瞻目标,松开时 StopMove
## 取消剩余路径。这样轻点=1 格,按住=连续移动,不会出现"松手还滑 5–6 格"。
const MOVE_HOLD_DELAY := 0.18
const MOVE_LOOKAHEAD := 6
const MOVE_REPEAT := 0.35


func initialize(b, w, h) -> void:
	bridge = b
	world = w
	hud = h
	process_priority = 10
	hud.set_hotbar_selection(_hotbar_selected)


func set_enabled(value: bool) -> void:
	enabled = value
	if not value:
		_stop_move(true)
		if world != null:
			world.clear_hover()


func _process(delta: float) -> void:
	if not enabled:
		_end_left_action()
		return
	if bridge == null or not bridge.is_ready():
		_end_left_action()
		return
	if not bridge.is_player_alive():
		_end_left_action()
		world.clear_hover()
		world.clear_decor_preview()
		return
	if hud.has_panel_open():
		_end_left_action()
		_stop_move(true)
		world.clear_hover()
		world.clear_decor_preview()
		_lt_down = false
		_rt_down = false
		return
	if Input.is_mouse_button_pressed(MOUSE_BUTTON_LEFT) or _debug_hold_left:
		_advance_mine()
	elif not (_attack_held and Time.get_ticks_msec() < _attack_release_at):
		_end_left_action()

	if _ring_held:
		_update_ring_from_stick()



	# 扳机是轴而非按钮:做上升沿检测(LT 农活 / RT 攻击)
	var lt := Input.get_joy_axis(0, JOY_AXIS_TRIGGER_LEFT)
	var rt := Input.get_joy_axis(0, JOY_AXIS_TRIGGER_RIGHT)
	if lt > 0.5 and not _lt_down:
		_using_gamepad = true
		_pad_farm()
	_lt_down = lt > 0.5
	if rt > 0.5 and not _rt_down:
		_using_gamepad = true
		_pad_attack()
	_rt_down = rt > 0.5

	var dx := 0
	var dy := 0
	if Input.is_physical_key_pressed(KEY_W) or Input.is_physical_key_pressed(KEY_UP):
		dy -= 1
	if Input.is_physical_key_pressed(KEY_S) or Input.is_physical_key_pressed(KEY_DOWN):
		dy += 1
	if Input.is_physical_key_pressed(KEY_A) or Input.is_physical_key_pressed(KEY_LEFT):
		dx -= 1
	if Input.is_physical_key_pressed(KEY_D) or Input.is_physical_key_pressed(KEY_RIGHT):
		dx += 1
	var jx := Input.get_joy_axis(0, JOY_AXIS_LEFT_X)
	var jy := Input.get_joy_axis(0, JOY_AXIS_LEFT_Y)
	if absf(jx) > 0.4:
		dx = 1 if jx > 0.0 else -1
	if absf(jy) > 0.4:
		dy = 1 if jy > 0.0 else -1

	_update_movement(dx, dy, delta)

	var mouse := get_global_mouse_position()
	_update_hover_highlight(mouse)
	_update_decor_preview(Vector2i(PresentationMath.pixel_to_cell(mouse.x),
		PresentationMath.pixel_to_cell(mouse.y)))


func _update_movement(dx: int, dy: int, delta: float) -> void:
	if dx == 0 and dy == 0:
		_stop_move()
		return

	var dir := PresentationMath.dir8_from_vector(dx, dy)
	var cell: Vector2i = bridge.get_player_cell()
	if dir != _last_move_dir:
		# 新方向第一帧:只发 1 格目标。轻点松开时不 StopMove,让这一格走完。
		_last_move_dir = dir
		_move_hold_time = 0.0
		_move_lookahead = false
		_move_timer = 0.0
		bridge.move_to(cell.x + signi(dx), cell.y + signi(dy))
		return

	_move_hold_time += delta
	if _move_hold_time < MOVE_HOLD_DELAY:
		return
	_move_timer -= delta
	if _move_timer > 0.0:
		return
	_move_timer = MOVE_REPEAT
	_move_lookahead = true
	bridge.move_to(cell.x + signi(dx) * MOVE_LOOKAHEAD, cell.y + signi(dy) * MOVE_LOOKAHEAD)


## force=true 用于面板打开/禁用输入:取消所有剩余路径;
## force=false 用于松开方向键:轻点的 1 格目标保留,只有 6 格前瞻才 StopMove。
func _stop_move(force: bool = false) -> void:
	if _last_move_dir != -1 and bridge != null and (force or _move_lookahead):
		bridge.stop_move()
	_last_move_dir = -1
	_move_hold_time = 0.0
	_move_lookahead = false
	_move_timer = 0.0


## N-009:面板打开且面板控件持焦时,Tab 会被 Godot 焦点遍历(ui_focus_next)在 GUI 阶段
## 消费,到不了 _unhandled_input。这里在 _input 阶段(早于焦点导航)接手:
## Tab 是全局热键;方向键/数字键只在面板打开时交给 ui_nav / 快捷栏,关着时不动。
func _input(event: InputEvent) -> void:
	if not enabled or hud == null:
		return
	if bridge == null or not bridge.is_ready():
		return
	var key := event as InputEventKey
	if key == null or not key.pressed or key.echo or key.ctrl_pressed:
		return
	var code: int = key.keycode if key.keycode != KEY_NONE else key.physical_keycode
	if code == KEY_TAB:
		_handle_key(KEY_TAB)
		get_viewport().set_input_as_handled()
		return
	if not hud.has_panel_open():
		return
	match code:
		KEY_UP:
			hud.ui_nav(0, -1)
		KEY_DOWN:
			hud.ui_nav(0, 1)
		KEY_LEFT:
			hud.ui_nav(-1, 0)
		KEY_RIGHT:
			hud.ui_nav(1, 0)
		KEY_1, KEY_2, KEY_3, KEY_4, KEY_5, KEY_6, KEY_7, KEY_8, KEY_9:
			_handle_key(code)
		_:
			return
	get_viewport().set_input_as_handled()


func _unhandled_input(event: InputEvent) -> void:
	if not enabled:
		return
	if bridge == null or not bridge.is_ready():
		return
	if hud.has_panel_open():
		var pkey := event as InputEventKey
		if pkey != null:
			if pkey.pressed and not pkey.echo 					and (pkey.keycode == KEY_ESCAPE or pkey.physical_keycode == KEY_ESCAPE):
				_handle_key(KEY_ESCAPE)
			return
		# 手柄事件继续往下走:面板内的 A/B/X/方向/Y 由 _handle_pad_button 处理。
		# (旧代码在这里一律 return,导致面板开着时 Y 收不起背包。)
		if not (event is InputEventJoypadButton):
			return
	var pad := event as InputEventJoypadButton
	if pad != null:
		_using_gamepad = true
		hud.set_input_device(true)
		if pad.button_index == JOY_BUTTON_LEFT_SHOULDER and not pad.pressed:
			_release_ring()
			return
		if pad.pressed:
			_handle_pad_button(pad.button_index)
		return
	var key := event as InputEventKey
	if key != null and key.pressed and not key.echo:
		_using_gamepad = false
		hud.set_input_device(false)
		if key.ctrl_pressed:
			var code: int = key.keycode if key.keycode != KEY_NONE else key.physical_keycode
			if code == KEY_S:
				_save_slot(1)
				return
			if code == KEY_L:
				_load_slot(1)
				return
		_handle_key(key.physical_keycode if key.physical_keycode != KEY_NONE else key.keycode)
		return
	var mb := event as InputEventMouseButton
	if mb == null:
		return
	_using_gamepad = false
	hud.set_input_device(false)
	if not mb.pressed:
		if mb.button_index == MOUSE_BUTTON_LEFT:
			if _attack_held:
				# 单击也要给模拟层一个 tick 的窗口,不能松开立刻清目标。
				_attack_release_at = Time.get_ticks_msec() + 250
			else:
				_end_left_action()
		return
	if not bridge.is_player_alive():
		return
	if mb.button_index == MOUSE_BUTTON_WHEEL_UP or mb.button_index == MOUSE_BUTTON_WHEEL_DOWN:
		if not hud.has_panel_open():
			var step := -1 if mb.button_index == MOUSE_BUTTON_WHEEL_UP else 1
			_select_hotbar((_hotbar_selected + step + HOTBAR_SLOTS) % HOTBAR_SLOTS, true)
		get_viewport().set_input_as_handled()
		return
	if mb.button_index == MOUSE_BUTTON_LEFT:
		_handle_left_click()
	elif mb.button_index == MOUSE_BUTTON_RIGHT:
		_handle_right_click()


func _handle_key(key: int) -> void:
	match key:
		KEY_F5:
			_save_slot(1)
			return
		KEY_F9:
			_load_slot(1)
			return
		KEY_F8:
			_load_slot(2)
			return
		KEY_F10:
			_restart()
			return
		KEY_F3:
			world.toggle_debug()
			return
		KEY_G:
			_cycle_appearance()
			return
		KEY_B:
			hud.toggle_decor_bar()
			return
		KEY_TAB:
			hud.toggle_inventory()
			return
		KEY_M:
			_set_mode(WorldMode.NORMAL if mode == WorldMode.MACHINE else WorldMode.MACHINE)
			return
		KEY_N:
			if mode == WorldMode.MACHINE:
				_cycle_machine()
				return
		KEY_ENTER:
			if not bridge.is_player_alive():
				if bridge.respawn_player():
					hud.toast("你在复活点醒来,背包掉在了原地")
				elif not bridge.can_respawn():
					hud.toast("噩梦模式:永久死亡,请读取存档或返回主菜单")
			return
		KEY_ESCAPE:
			if not hud.has_panel_open() and hud.decor_active():
				hud.cancel_decor()
				return
			hud.close_panels()
			_set_mode(WorldMode.NORMAL)
			return

	if not bridge.is_player_alive():
		return

	match key:
		KEY_Q:
			_cast_skill(0)
		KEY_E:
			_cast_skill(1)
		KEY_R:
			if hud.decor_active():
				hud.rotate_decor()
				return
			if mode == WorldMode.MACHINE:
				_machine_rot = (_machine_rot + 1) % 4
				hud.toast("放置朝向:%s" % ["北", "东", "南", "西"][_machine_rot])
		KEY_SHIFT:
			_dodge()
		KEY_1, KEY_2, KEY_3, KEY_4:
			# 装饰栏展开时 1–4 切分类;其余情况仍是快捷栏选择。
			if hud.decor_bar_open():
				hud.set_decor_category(key - KEY_1)
				return
			_select_hotbar(key - KEY_1)
		KEY_5, KEY_6, KEY_7, KEY_8, KEY_9:
			_select_hotbar(key - KEY_1)


func _open_shop() -> void:
	var p: Vector2i = bridge.get_player_cell()
	hud.set_shop_town(bridge.get_nearest_town_id(p.x, p.y))
	hud.toggle_trade()


func _dodge() -> void:
	var dx := 0
	var dy := 0
	if Input.is_physical_key_pressed(KEY_W) or Input.is_physical_key_pressed(KEY_UP):
		dy -= 1
	if Input.is_physical_key_pressed(KEY_S) or Input.is_physical_key_pressed(KEY_DOWN):
		dy += 1
	if Input.is_physical_key_pressed(KEY_A) or Input.is_physical_key_pressed(KEY_LEFT):
		dx -= 1
	if Input.is_physical_key_pressed(KEY_D) or Input.is_physical_key_pressed(KEY_RIGHT):
		dx += 1
	bridge.dodge(dx, dy)


func _handle_pad_button(button: int) -> void:
	if hud.has_panel_open():
		match button:
			JOY_BUTTON_A:
				hud.ui_confirm()
			JOY_BUTTON_B:
				hud.ui_cancel()
			JOY_BUTTON_X:
				hud.ui_secondary()
			JOY_BUTTON_DPAD_UP:
				hud.ui_nav(0, -1)
			JOY_BUTTON_DPAD_DOWN:
				hud.ui_nav(0, 1)
			JOY_BUTTON_DPAD_LEFT:
				hud.ui_nav(-1, 0)
			JOY_BUTTON_DPAD_RIGHT:
				hud.ui_nav(1, 0)
			JOY_BUTTON_Y:
				hud.toggle_inventory()
		return

	if not bridge.is_player_alive():
		if button == JOY_BUTTON_A:
			_restart()
		return

	match button:
		JOY_BUTTON_A:
			_pad_interact()
		JOY_BUTTON_B:
			_close_modes()
		JOY_BUTTON_X:
			_pad_attack()
		JOY_BUTTON_Y:
			hud.toggle_inventory()
		JOY_BUTTON_LEFT_SHOULDER:
			_ring_held = true
			_ring_index = 0
			hud.set_ring(true, 0)
		JOY_BUTTON_DPAD_LEFT:
			_select_hotbar((_hotbar_selected + HOTBAR_SLOTS - 1) % HOTBAR_SLOTS)
		JOY_BUTTON_DPAD_RIGHT:
			_select_hotbar((_hotbar_selected + 1) % HOTBAR_SLOTS)



