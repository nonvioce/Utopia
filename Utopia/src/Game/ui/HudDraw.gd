extends "res://src/Game/ui/HudBase.gd"
## HUD 覆盖层绘制（tooltip/悬停信息/提示/提示条/技能环/焦点/死亡遮罩）。
## 从 HudBase 拆出以控制单文件尺寸；状态与基础绘制仍由 HudBase 提供。

func _draw_tooltip(text: String, mouse: Vector2) -> void:
	var width := _font.get_string_size(text, HORIZONTAL_ALIGNMENT_LEFT, -1, 14).x + 16.0
	var r := Rect2(mouse + Vector2(14, 16), Vector2(width, 24))
	draw_rect(r, Color(0.06, 0.04, 0.05, 0.95))
	draw_rect(r, UiStyle.BORDER, false, 1.0)
	_text(Vector2(r.position.x + 8, r.position.y + 4), text, 14, UiStyle.TEXT)


func _draw_slot_tooltip() -> void:
	var mouse := get_local_mouse_position()
	for hit in _item_hits:
		if (hit["rect"] as Rect2).has_point(mouse):
			var item := int(hit["item"])
			if item <= 0:
				continue
			var label := GameText.item_name(bridge, item)
			var quality := int(hit.get("q", 0))
			if quality > 0:
				label = ["", "良品 ", "上品 ", "极品 "][clampi(quality, 0, 3)] + label
			var info = JSON.parse_string(bridge.get_item_json(item))
			if info is Dictionary:
				var tool_type := int(info.get("tool_type", 0))
				if tool_type > 0:
					label += " · " + GameText.tool_type_name(tool_type)
			var dur := int(hit.get("dur", 0))
			if dur > 0 and info is Dictionary:
				label += " · 耐久 %d/%d" % [dur, int(info.get("durability", 0))]
			_draw_tooltip(label, mouse)
			return
	for hit in _equip_hits:
		if (hit["rect"] as Rect2).has_point(mouse):
			var item: int = bridge.get_equipped(int(hit["slot"]))
			if item == 0:
				_draw_tooltip("空装备槽 · 拖入装备", mouse)
			else:
				_draw_tooltip("左键卸下/拖出 · " + GameText.item_name(bridge, item), mouse)
			return



## 作物悬停:阶段/湿度/虫害/肥力/节气适宜度/操作提示。
func _hover_plot_text(plot: Dictionary) -> String:
	var crop := int(plot.get("crop", 0))
	var stages := maxi(1, int(plot.get("stages", 1)))
	var stage := mini(int(plot.get("stage", 0)), stages)
	var text := "%s %d/%d · 湿度 %d%% · 虫害 %d%% · 肥力 %d%%" % [
		GameText.crop_name(bridge, crop), stage, stages,
		roundi(float(plot.get("moisture", 0)) / 65536.0 * 100.0),
		roundi(float(plot.get("pest", 0)) / 65536.0 * 100.0),
		roundi(float(plot.get("fertility", 65536)) / 65536.0 * 100.0)]
	if bool(plot.get("farmland", false)):
		text += " · 耕地"
	var fertItem := int(plot.get("fert_item", 0))
	if fertItem != 0:
		text += " · 肥料:%s" % GameText.item_name(bridge, fertItem)
	if bool(plot.get("near_water", false)):
		text += " · 近水(免浇水)"
	elif not bool(plot.get("watered_today", false)):
		text += " · 今日未浇水"
	var regrow := int(plot.get("regrow_left", 0))
	if regrow > 0:
		text += " · 再生 %d 日" % regrow
	var suit := roundi(float(plot.get("suitability", 65536)) / 65536.0 * 100.0)
	text += " · 节气适宜 %d%%" % suit
	if suit < 70:
		text += "(错季,减产/病害↑)"
	if bool(plot.get("dead", false)):
		var reason := int(plot.get("death_reason", 0))
		var reasonText := "枯死"
		if reason == 1:
			reasonText = "冻害"
		elif reason == 2:
			reasonText = "乌鸦"
		elif reason == 3:
			reasonText = "虫害"
		text += " · %s · 左键清理" % reasonText
	elif bool(plot.get("mature", false)):
		text += " · 左键收获"
	else:
		text += " · 右键使用浇水壶/肥料/农药"
	return text


## 机器悬停:名称/状态/信号/朝向/缓冲。
func _hover_machine_text(detail: Dictionary) -> String:
	var rot := clampi(int(detail.get("rot", 0)), 0, 3)
	return "%s · %s · 信号:%s 朝向:%s · 入%d 出%d" % [
		GameText.machine_name(bridge, int(detail.get("ref", 0))),
		GameText.machine_state_name(int(detail.get("state", 0))),
		"1" if bool(detail.get("signal", false)) else "0", ["北", "东", "南", "西"][rot],
		int(detail.get("inputs", []).size()), int(detail.get("outputs", []).size())]

func _draw_hover_info(_vp: Vector2) -> void:
	# 截图模式(--shot)默认隐藏:选中格白框与坐标/距离文字会污染画面证据(N-015a)。
	if not overlay_enabled: return
	# 鼠标在快捷栏/背包槽上时,只显示物品 tooltip,不要再叠一层世界格信息。
	if _inventory_open or _craft_open or _trade_open or _quest_open or _machine_open or _dialogue_open or _player_open: return
	var local := get_local_mouse_position()
	for hit in _item_hits:
		if (hit["rect"] as Rect2).has_point(local): return
	var screen := get_viewport().get_mouse_position()
	var world := get_viewport().get_canvas_transform().affine_inverse() * screen
	var cell := Vector2i(PresentationMath.pixel_to_cell(world.x), PresentationMath.pixel_to_cell(world.y))
	if not bridge.is_cell_loaded(cell.x, cell.y):
		return
	var block: int = bridge.get_block(cell.x, cell.y)
	var terrain := GameText.terrain_name(block)
	var extra := ""
	var plot = JSON.parse_string(bridge.get_plot_at_json(cell.x, cell.y))
	var entity: int = bridge.get_entity_at_cell(cell.x, cell.y)
	if not plot.is_empty():
		extra = _hover_plot_text(plot)
	elif bridge.machine_at(cell.x, cell.y) != 0:
		var detail = JSON.parse_string(bridge.get_machine_json(bridge.machine_at(cell.x, cell.y)))
		extra = _hover_machine_text(detail)
	elif entity != 0:
		extra = GameText.race_name(bridge, bridge.get_entity_race(entity))
		extra += " %d%%" % roundi(float(bridge.get_entity_hp_pct_raw(entity)) / 65536.0 * 100.0)
		if bridge.is_npc(entity):
			extra += " · " + GameText.npc_role_name(bridge.get_npc_role(entity))
		elif bridge.is_tamed(entity):
			extra += " · 伙伴"
		else:
			extra += " · 右键抓捕(需捕兽网)"
	elif bridge.is_gatherable_block(block):
		var required := int(bridge.get_block_tool_tier(block))
		var required_type := int(bridge.get_block_tool_type(block))
		var selected := _hotbar_item_info()
		var tier := int(selected.get("tool_tier", 0))
		var type_ok := required_type == 0 or int(selected.get("tool_type", 0)) == required_type
		var left := int(bridge.get_block_charges(cell.x, cell.y))
		var suffix := " · 剩余 %d 次" % left if left > 1 else ""
		if required > tier or (required > 0 and not type_ok):
			extra = "左键采集 · 需%s%s" % [GameText.tool_requirement_name(required_type, required), suffix]
		else:
			extra = "左键采集%s" % suffix
	else:
		var override: int = bridge.get_override_code(cell.x, cell.y)
		if override >= 0:
			extra = "玩家铺设" if override == 5 else "已改造"
		elif int(bridge.natural_base(cell.x, cell.y)) == 1 and block == 1:
			var selected := _hotbar_item_info()
			if int(selected.get("crop", 0)) > 0:
				extra = "右键播种:%s" % GameText.item_name(bridge, int(selected.get("id", 0)))
	var pc: Vector2i = bridge.get_player_cell()
	var dist := maxi(absi(cell.x - pc.x), absi(cell.y - pc.y))
	var line := "%d,%d · %s%s · 距离 %d" % [cell.x, cell.y, terrain,
		(" · " + extra) if extra != "" else "", dist]
	var width := minf(460.0, 20.0 + line.length() * 13.0)
	var r := Rect2(screen.x + 18, screen.y + 14, width, 24)
	draw_rect(r, UiStyle.PANEL_BG_SOFT)
	draw_rect(r, Color(1, 1, 1, 0.18), false, 1.0)
	_text(Vector2(r.position.x + 8, r.position.y + 4), line, 12, UiStyle.TEXT)


func _draw_hints(vp: Vector2) -> void:
	var hint := ""
	if _dialogue_open:
		hint = "左键/A 选择 · B/Esc 关闭"
	elif _inventory_open:
		hint = "左键 拿起/放下 · 右键 拿一半/放 1 · Shift+左键 快速移动 · 点击面板外丢弃 · 滚轮翻页 · Tab/B 收起"
	elif _craft_open:
		hint = "左键/A 制作(材料/知识/工坊台需满足) · B/Esc 收起"
	elif _trade_open:
		hint = "A/左键 买入 1 · X/右键 卖出 1 · 十字键选择 · B/Esc 收起"
	elif _quest_open:
		hint = "A/左键 接取委托 · 十字键选择 · B/Esc 收起"
	elif _machine_open:
		hint = "A/左键 投料 · X/右键 取货 · 十字键选择 · B/Esc 收起"
	elif _player_open:
		hint = "TAB 背包 → 角色页签 · Esc 收起"
	elif _input_gamepad:
		hint = "左摇杆 移动 · 十字键左右 选快捷栏 · A 交互(工坊台/悬赏牌/机器/行商) · X/RT 攻击 · Y 背包 · LB 技能环 · LT 农活 · B 取消"
	else:
		hint = "WASD 移动 · Shift 翻滚 · 1-9/滚轮 选快捷栏 · 左键长按 攻击/采集 · 右键使用/放置/播种/浇水/施肥/除虫/对话/工坊台/悬赏牌/机器 · QERF 技能 · G 外观 · Tab 背包/角色 · M/N 机器放置"
	var r := Rect2(vp.x * 0.5 - 380, vp.y - 26, 900, 20)
	draw_rect(r, Color(0, 0, 0, 0.35))
	_text(Vector2(r.position.x + 10, r.position.y + 2), hint, 12, UiStyle.TEXT_DIM)


func _draw_toasts(vp: Vector2) -> void:
	var y := 100.0
	for t in _toasts:
		var life := float(t["life"])
		var a := minf(1.0, life / 0.5)
		var text: String = t["text"]
		if str(t.get("kind", "normal")) == "achievement":
			# 成就横幅:金色脉冲边框 + 星星 + 两行文字。
			var r := Rect2(vp.x * 0.5 - 220.0, y, 440, 56)
			var pulse := 0.65 + 0.35 * sin(Time.get_ticks_msec() * 0.008)
			draw_rect(r, Color(0.10, 0.07, 0.02, 0.92 * a))
			draw_rect(r, Color(1.0, 0.78, 0.25, 0.95 * a), false, 2.0)
			draw_rect(r.grow(3.0), Color(1.0, 0.78, 0.25, 0.22 * a * pulse), false, 2.0)
			UiKit.draw_icon(self, UiKit.ui_icon(3, 0), Rect2(r.position + Vector2(14, 13), Vector2(30, 30)))
			_text(Vector2(r.position.x + 54, r.position.y + 7), "成就解锁", 12, UiStyle.GOLD)
			_text(Vector2(r.position.x + 54, r.position.y + 25), text, 18, UiStyle.TEXT)
			y += 64.0
			continue
		var text_width := _font.get_string_size(text, HORIZONTAL_ALIGNMENT_LEFT, -1, 14).x
		var width := minf(vp.x - 40.0, text_width + 28.0)
		var r := Rect2(vp.x * 0.5 - width * 0.5, y, width, 26)
		draw_rect(r, Color(0.05, 0.04, 0.07, 0.82 * a))
		draw_rect(r, Color(UiStyle.BORDER.r, UiStyle.BORDER.g, UiStyle.BORDER.b, 0.6 * a), false, 1.0)
		_text(Vector2(r.position.x, r.position.y + 4), text, 14, Color(1, 1, 1, a),
			HORIZONTAL_ALIGNMENT_CENTER, width)
		y += 30.0


func _draw_ring_menu(vp: Vector2) -> void:
	var count: int = bridge.get_player_skill_count()
	if count <= 0:
		return
	var center := vp * 0.5
	var radius := 96.0
	draw_circle(center, radius + 26.0, Color(0.03, 0.03, 0.05, 0.55))
	for i in range(count):
		var angle := -PI * 0.5 + TAU * float(i) / float(count)
		var pos := center + Vector2(cos(angle), sin(angle)) * radius
		var focused := i == _ring_index
		draw_circle(pos, 33.0, Color(0.15, 0.12, 0.16, 0.95) if not focused else Color(0.4, 0.32, 0.18, 0.98))
		draw_arc(pos, 33.0, 0.0, TAU, 28, UiStyle.GOLD if focused else UiStyle.BORDER, 2.0)
		var skill_ref: int = bridge.get_player_skill_ref(i)
		_text(Vector2(pos.x - 30, pos.y - 12), GameText.skill_name(bridge, skill_ref), 12,
			UiStyle.TEXT if focused else UiStyle.TEXT_DIM, HORIZONTAL_ALIGNMENT_CENTER, 60)
		_text(Vector2(pos.x - 30, pos.y + 4), "QERF".substr(mini(i, 3), 1), 11, UiStyle.GOLD,
			HORIZONTAL_ALIGNMENT_CENTER, 60)
	_text(Vector2(center.x - 100, center.y - 8), "松开 LB 施放", 13, UiStyle.TEXT_DIM,
		HORIZONTAL_ALIGNMENT_CENTER, 200)


func _draw_focus(_vp: Vector2) -> void:
	if _focus_hits.is_empty():
		_ui_focus = 0
		return
	_ui_focus = clampi(_ui_focus, 0, _focus_hits.size() - 1)
	var hit: Dictionary = _focus_hits[_ui_focus]
	var rect: Rect2 = hit.get("rect", Rect2())
	draw_rect(Rect2(rect.position - Vector2(2, 2), rect.size + Vector2(4, 4)), UiStyle.GOLD, false, 2.0)


func _draw_death(vp: Vector2) -> void:
	draw_rect(Rect2(0, 0, vp.x, vp.y), Color(0.15, 0.02, 0.03, 0.55))
	_text(Vector2(vp.x * 0.5 - 200, vp.y * 0.5 - 60), "你死了", 48, Color(1.0, 0.4, 0.35),
		HORIZONTAL_ALIGNMENT_CENTER, 400)
	_text(Vector2(vp.x * 0.5 - 200, vp.y * 0.5 + 10), "Enter 重生 · F9 读取存档", 18, UiStyle.TEXT,
		HORIZONTAL_ALIGNMENT_CENTER, 400)


func _draw_fatal(vp: Vector2) -> void:
	draw_rect(Rect2(0, 0, vp.x, vp.y), Color(0, 0, 0, 0.8))
	_text(Vector2(60, 80), "SimCore 启动失败", 26, UiStyle.WARN)
	_text(Vector2(60, 130), bridge.get_fatal_error(), 14, UiStyle.TEXT)


