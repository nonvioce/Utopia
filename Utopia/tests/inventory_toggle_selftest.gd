extends SceneTree
## B4-i / N-009 回归:背包(或任一 HUD 面板)开着时,Tab 被面板控件的焦点遍历吞掉,
## 到不了 InputRouter._unhandled_input,所以收不起来。
## 本自测走真实输入管线(Input.parse_input_event → _input → GUI 焦点 → _unhandled_input),
## 并真的放一个 FOCUS_ALL 的 Control 持焦,复现「Tab 被吞」。
## CI 以 --headless --script 运行,不启动模拟/渲染。
##
## 可证伪点(删哪行会红):
##   - 删掉 InputRouter.gd `_input` 里 `if code == KEY_TAB:` 分支(或整个 `_input`)
##     → 焦点遍历先吃掉 Tab,用例 1 的 toggles 保持 0,立即红。
##   - 删掉 `_input` 里方向键/数字键分支 → 用例 2 的 ui_nav/快捷栏断言立即红。
##   - 恢复 `_unhandled_input` 面板分支对所有事件 return(吞掉手柄) → 用例 3 红。
##   - 删掉 `_handle_key` 里 `if hud.decor_bar_open():` 分支(InputRouter.gd:299)
##     → 用例 4/6 的 decor_category_calls 恒空,立即红;改成恒真 → 用例 5 红。

const ROUTER_SCRIPT := "res://src/Game/input/InputRouter.gd"


class FakeBridge:
	var inventory := "[]"

	func is_ready() -> bool:
		return true

	func is_player_alive() -> bool:
		return true

	func get_player_id() -> int:
		return 1

	func get_player_cell() -> Vector2i:
		return Vector2i(10, 10)

	func get_inventory_json(_player: int) -> String:
		return inventory

	func is_cell_loaded(_x: int, _y: int) -> bool:
		return true

	func get_block(_x: int, _y: int) -> int:
		return 0

	func move_to(_x: int, _y: int) -> void:
		pass

	func stop_attack() -> void:
		pass

	func stop_move() -> void:
		pass


class FakeWorld:
	func clear_hover() -> void:
		pass

	func set_hover_cell(_cell: Vector2i, _valid: bool) -> void:
		pass

	func clear_decor_preview() -> void:
		pass

	func set_decor_preview(_id: String, _rot: int, _cell: Vector2i, _valid: bool) -> void:
		pass

	func invalidate_decor() -> void:
		pass


class FakeHud:
	var panel_open := false
	var inventory_open := false
	var toggles := 0
	var nav_calls: Array = []
	var hotbar := -1
	var decor_bar := false                 # 装饰栏是否展开(可控)
	var decor_category_calls: Array = []  # 记录 set_decor_category 的入参

	func set_panel(open: bool) -> void:
		inventory_open = open
		panel_open = open

	func has_panel_open() -> bool:
		return panel_open

	func toggle_inventory() -> void:
		toggles += 1
		inventory_open = not inventory_open
		panel_open = inventory_open

	func close_panels() -> void:
		inventory_open = false
		panel_open = false

	func set_hotbar_selection(index: int) -> void:
		hotbar = index

	func set_input_device(_gamepad: bool) -> void:
		pass

	func ui_nav(dx: int, dy: int) -> void:
		nav_calls.append(Vector2i(dx, dy))

	func toast(_msg: String) -> void:
		pass

	# 装饰栏(B)接口:InputRouter 的 _process 与按键分支会调用。
	# decor_active 恒 false(未选中具体装饰);decor_bar_open 由 decor_bar 控制,默认 false,
	# 保证原有用例 1–3 的方向键走 ui_nav、数字键切快捷栏,装饰逻辑不抢占原有路由。
	func decor_active() -> bool:
		return false

	func decor_bar_open() -> bool:
		return decor_bar

	func decor_handle() -> int:
		return 0

	func decor_id() -> String:
		return ""

	func decor_rot() -> int:
		return 0

	func toggle_decor_bar() -> void:
		pass

	func rotate_decor() -> bool:
		return false

	func cancel_decor() -> void:
		pass

	func set_decor_category(index: int) -> void:
		decor_category_calls.append(index)

	func decor_cycle_category() -> void:
		pass


var _router
var _hud: FakeHud
var _focus_ctl: Control


func _init() -> void:
	_run.call_deferred()


func _run() -> void:
	var script = load(ROUTER_SCRIPT)
	if script == null:
		_fail("背包Tab_开着时再按Tab必须收到toggle", "InputRouter.gd 缺失")
		return
	_router = script.new()
	_hud = FakeHud.new()
	root.add_child(_router)
	_router.initialize(FakeBridge.new(), FakeWorld.new(), _hud)
	_router.set_enabled(true)
	# 复现「面板开着 + 有控件持焦」:焦点遍历会把 Tab 当成 ui_focus_next 消费。
	_focus_ctl = Control.new()
	_focus_ctl.focus_mode = Control.FOCUS_ALL
	root.add_child(_focus_ctl)
	_focus_ctl.grab_focus()
	await process_frame
	if not _focus_ctl.has_focus():
		_fail("背包Tab_开着时再按Tab必须收到toggle", "前置条件失败:控件没能持焦")
		return

	if not await _case_tab_closes_open_panel():
		return
	if not await _case_nav_and_hotbar_while_open():
		return
	if not await _case_gamepad_y_toggles():
		return
	if not await _case_decor_keys_open():
		return
	if not await _case_decor_keys_closed():
		return
	if not await _case_decor_keys_priority():
		return
	print("[InventoryToggleSelftest] OK")
	quit(0)


## 1) 开着背包(面板 + 控件持焦)按 Tab:必须到达 toggle,开→关;再按一次关→开。
func _case_tab_closes_open_panel() -> bool:
	var title := "背包Tab_开着时再按Tab必须收到toggle"
	_hud.set_panel(true)
	_hud.toggles = 0
	await _send_key(KEY_TAB)
	if _hud.inventory_open or _hud.toggles != 1:
		return _fail(title, "开着时按 Tab 没收到 toggle: open=%s toggles=%d"
			% [_hud.inventory_open, _hud.toggles])
	await _send_key(KEY_TAB)
	if not _hud.inventory_open or _hud.toggles != 2:
		return _fail(title, "关着时按 Tab 没重新打开: open=%s toggles=%d"
			% [_hud.inventory_open, _hud.toggles])
	print("[InventoryToggleSelftest] %s OK" % title)
	return true


## 2) 面板开着时方向键仍走 ui_nav、数字键仍切快捷栏(修 Tab 不得禁掉导航)。
func _case_nav_and_hotbar_while_open() -> bool:
	var title := "背包Tab_开着时方向键与数字键ui_nav不回归"
	_hud.set_panel(true)
	_hud.nav_calls.clear()
	_hud.hotbar = -1
	_router._hotbar_selected = 0
	await _send_key(KEY_RIGHT)
	await _send_key(KEY_UP)
	if _hud.nav_calls != [Vector2i(1, 0), Vector2i(0, -1)]:
		return _fail(title, "方向键没走 ui_nav: %s" % str(_hud.nav_calls))
	await _send_key(KEY_3)
	if _hud.hotbar != 2 or _router._hotbar_selected != 2:
		return _fail(title, "数字键没切快捷栏: hotbar=%s selected=%s"
			% [_hud.hotbar, _router._hotbar_selected])
	# 面板关着时方向键不得被路由劫持(只有开面板才交给 ui_nav)。
	_hud.set_panel(false)
	var before := _hud.nav_calls.size()
	await _send_key(KEY_LEFT)
	if _hud.nav_calls.size() != before:
		return _fail(title, "面板关着时方向键仍被 ui_nav 劫持")
	print("[InventoryToggleSelftest] %s OK" % title)
	return true


## 3) 手柄 Y 开合不回归:面板开着时 Y 也要能收起,再按一次重新打开。
func _case_gamepad_y_toggles() -> bool:
	var title := "背包Tab_手柄Y键开合不回归"
	_hud.set_panel(true)
	_hud.toggles = 0
	await _send_pad(JOY_BUTTON_Y)
	if _hud.inventory_open or _hud.toggles != 1:
		return _fail(title, "开着时按 Y 没收到 toggle: open=%s toggles=%d"
			% [_hud.inventory_open, _hud.toggles])
	await _send_pad(JOY_BUTTON_Y)
	if not _hud.inventory_open or _hud.toggles != 2:
		return _fail(title, "关着时按 Y 没重新打开: open=%s toggles=%d"
			% [_hud.inventory_open, _hud.toggles])
	print("[InventoryToggleSelftest] %s OK" % title)
	return true


## 4) 装饰栏展开时 1–4 切分类:KEY_1→0 / KEY_2→1 / KEY_3→2 / KEY_4→3,
##    且不改动快捷栏(装饰分支优先于默认快捷栏选择)。
## 注:FakeHud 把 decor_bar_open() 与 has_panel_open() 解耦,只为隔离 _handle_key 的
##    KEY_1–4 分支;开面板是走用例 2 已验证的 _input 数字键投递路径。
## 可证伪点:删掉 InputRouter.gd `if hud.decor_bar_open():` 分支(改成无条件
##    _select_hotbar)→ decor_category_calls 恒空,本用例立即红。
func _case_decor_keys_open() -> bool:
	var title := "装饰栏展开_1到4切分类"
	_hud.set_panel(true)
	_hud.decor_bar = true
	_hud.decor_category_calls.clear()
	_hud.hotbar = -1
	_router._hotbar_selected = 0
	for k in [KEY_1, KEY_2, KEY_3, KEY_4]:
		await _send_key(k)
	if _hud.decor_category_calls != [0, 1, 2, 3]:
		return _fail(title, "1–4 未切分类: %s" % str(_hud.decor_category_calls))
	if _hud.hotbar != -1 or _router._hotbar_selected != 0:
		return _fail(title, "装饰栏展开时 1–4 不应改动快捷栏: hotbar=%s selected=%s"
			% [_hud.hotbar, _router._hotbar_selected])
	print("[InventoryToggleSelftest] %s OK" % title)
	return true


## 5) 装饰栏关闭时 1–4 仍走原快捷栏选择,不进入装饰分类分支(原行为不回归)。
## 可证伪点:把 `if hud.decor_bar_open():` 改成恒真(无条件切分类)
##    → 快捷栏断言立即红。
func _case_decor_keys_closed() -> bool:
	var title := "装饰栏关闭_1到4仍切快捷栏"
	_hud.set_panel(true)
	_hud.decor_bar = false
	_hud.decor_category_calls.clear()
	_hud.hotbar = -1
	_router._hotbar_selected = 0
	for k in [KEY_1, KEY_2, KEY_3, KEY_4]:
		await _send_key(k)
		if _hud.hotbar != k - KEY_1 or _router._hotbar_selected != k - KEY_1:
			return _fail(title, "KEY_%d 未切到快捷栏 %d: hotbar=%s selected=%s"
				% [k - KEY_1 + 1, k - KEY_1, _hud.hotbar, _router._hotbar_selected])
	if _hud.decor_category_calls.size() != 0:
		return _fail(title, "装饰栏关闭时不应调用 set_decor_category: %s"
			% str(_hud.decor_category_calls))
	print("[InventoryToggleSelftest] %s OK" % title)
	return true


## 6) 装饰优先于机器模式:两者同时激活时 1–4 仍切分类,机器模式不抢按键。
##    (实现里 KEY_1–4 分支不检查 mode,本用例锁住这一优先级不回归。)
func _case_decor_keys_priority() -> bool:
	var title := "装饰栏展开且机器模式_1到4仍切分类"
	_hud.set_panel(true)
	_hud.decor_bar = true
	_hud.decor_category_calls.clear()
	_hud.hotbar = -1
	_router._hotbar_selected = 0
	# InputRouterBase.gd: `enum WorldMode { NORMAL, BUILD, DIG, MACHINE }` → MACHINE = 3。
	_router.mode = 3
	await _send_key(KEY_2)
	_router.mode = 0
	if _hud.decor_category_calls != [1]:
		return _fail(title, "机器模式抢走了 1–4: %s" % str(_hud.decor_category_calls))
	if _hud.hotbar != -1 or _router._hotbar_selected != 0:
		return _fail(title, "机器模式下装饰分类不应改动快捷栏")
	print("[InventoryToggleSelftest] %s OK" % title)
	return true


func _send_key(code: int) -> void:
	var event := InputEventKey.new()
	event.keycode = code
	event.physical_keycode = code
	event.pressed = true
	Input.parse_input_event(event)
	await process_frame
	await process_frame
	# 松开,避免 _process 的轮询把测试按键当成真实按住(污染后续用例)。
	var release := InputEventKey.new()
	release.keycode = code
	release.physical_keycode = code
	release.pressed = false
	Input.parse_input_event(release)
	await process_frame


func _send_pad(button: int) -> void:
	var event := InputEventJoypadButton.new()
	event.button_index = button
	event.pressed = true
	Input.parse_input_event(event)
	await process_frame
	await process_frame
	var release := InputEventJoypadButton.new()
	release.button_index = button
	release.pressed = false
	Input.parse_input_event(release)
	await process_frame


func _fail(case_name: String, msg: String) -> bool:
	push_error("[InventoryToggleSelftest] FAIL %s: %s" % [case_name, msg])
	quit(1)
	return false
