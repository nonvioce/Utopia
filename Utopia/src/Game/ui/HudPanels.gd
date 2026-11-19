extends "res://src/Game/ui/HudPlayerPanel.gd"
## 拆分自 src/Game/Hud.gd(层 3);这里只放底层可复用的函数。
func _draw_inventory_panel(vp: Vector2) -> void:
	_item_hits.clear()
	_equip_hits.clear()

	var total_w := 240.0 + 24.0 + 244.0
	var x0 := roundf(vp.x * 0.5 - total_w * 0.5)
	var y0 := roundf(vp.y * 0.5 - 196.0)
	_draw_inventory_tabs(Vector2(x0, y0 - 34), 0)

	# ---- 左:装备(书页边框 + 浅木底 + 预制格子) ----
	var equip_panel := Rect2(x0, y0, 240, 220)
	UiKit.draw_panel(self, equip_panel, "brown", UiStyle.PANEL_TAN)
	_text_dark(Vector2(equip_panel.position.x + 14, equip_panel.position.y + 10), "装备", 20, UiStyle.TEXT_DARK)
	var slot_names := ["武器", "护甲", "饰品"]
	for slot in range(1, 4):
		var y := equip_panel.position.y + 46 + (slot - 1) * 56
		var slot_pos := Vector2(equip_panel.position.x + 14, y)
		UiKit.draw_slot(self, slot_pos)
		var item: int = bridge.get_equipped(slot)
		if item != 0:
			UiKit.draw_icon(self, ItemIcons.icon_for(bridge, item),
				Rect2(slot_pos + Vector2(2, 1), Vector2(28, 28)))
		_text_dark(Vector2(slot_pos.x + 42, y + 5), slot_names[slot - 1], 15, UiStyle.TEXT_DARK_DIM)
		var item_name := GameText.item_name(bridge, item) if item != 0 else "空"
		_text_dark(Vector2(slot_pos.x + 96, y + 5), item_name, 15,
			UiStyle.TEXT_DARK if item != 0 else UiStyle.TEXT_DARK_DIM)
		var hit_rect := Rect2(slot_pos, Vector2(212, 30))
		_equip_hits.append({"rect": hit_rect, "slot": slot, "item": item})
		if item != 0:
			_focus_hits.append({"kind": "equip", "rect": hit_rect, "slot": slot})

	# ---- 左:属性(预制金币/剑/盾三条) ----
	var stats_panel := Rect2(x0, y0 + 232, 120, 114)
	UiKit.draw_stats(self, stats_panel)
	var alive: bool = bridge.is_player_alive()
	var gold := int(_inv_counts.get(bridge.item_id("item:gold"), 0))
	var attack: int = bridge.get_player_stat_raw(9) / 65536 if alive else 0
	var armor: int = bridge.get_player_stat_raw(10) / 65536 if alive else 0
	_text_dark(Vector2(stats_panel.position.x + 46, stats_panel.position.y + 9), "金币 %d" % gold, 12, UiStyle.TEXT_DARK)
	_text_dark(Vector2(stats_panel.position.x + 46, stats_panel.position.y + 45), "攻击 %d" % attack, 12, UiStyle.TEXT_DARK)
	_text_dark(Vector2(stats_panel.position.x + 46, stats_panel.position.y + 81), "护甲 %d" % armor, 12, UiStyle.TEXT_DARK)

	# ---- 右:背包网格(每页 25 格,槽位 9 起;滚轮翻页) ----
	var max_slot := HOTBAR_SLOTS - 1
	for s in _stacks:
		max_slot = maxi(max_slot, int(s["slot"]))
	_inv_pages = maxi(1, ceili(float(max_slot - HOTBAR_SLOTS + 1) / float(INV_PAGE_SLOTS)))
	_inv_page = clampi(_inv_page, 0, _inv_pages - 1)

	var grid_panel := Rect2(x0 + 264, y0, 244, 240)
	UiKit.draw_grid(self, grid_panel)
	var page_base := HOTBAR_SLOTS + _inv_page * INV_PAGE_SLOTS
	for i in range(INV_PAGE_SLOTS):
		var col := i % INV_COLS
		var row := i / INV_COLS
		var pos := grid_panel.position + UiRegions.GRID_SLOT_OFFSET + Vector2(col, row) * UiRegions.SLOT_PITCH
		_draw_item_slot(Rect2(pos, Vector2(32, 30)), page_base + i, true)

	# ---- 右:快捷栏(槽位 0-8 / 数字键 1-9) ----
	var hotbar_panel := Rect2(x0 + 44, y0 + 356, UiRegions.HOTBAR_WIDTH, UiRegions.HOTBAR_HEIGHT)
	UiKit.draw_hotbar(self, hotbar_panel)
	for i in range(HOTBAR_SLOTS):
		var pos := hotbar_panel.position + UiRegions.HOTBAR_SLOT_OFFSET + Vector2(i * UiRegions.SLOT_PITCH.x, 0)
		var r := Rect2(pos, Vector2(32, 30))
		_text(Vector2(r.position.x + 2, r.position.y - 12), str(i + 1), 12,
			UiStyle.GOLD if i == _hotbar_selected else UiStyle.TEXT_DIM)
		if i == _hotbar_selected:
			draw_rect(r.grow(2.0), Color(1.0, 0.84, 0.35, 0.95), false, 2.0)
		_draw_item_slot(r, i, true)

	var page := "%d/%d 页 · 滚轮翻页 · 左键拿起/放下 · 右键拿一半/放 1 · Shift+左键 快速移动 · 面板外丢弃" % [
		_inv_page + 1, _inv_pages]
	_text_shadow(Vector2(x0 + 44, y0 + 416), page, 13, UiStyle.TEXT)
	_draw_farm_summary(Vector2(x0 + 44, y0 + 436))
	_draw_slot_tooltip()
	_draw_cursor()


## 底部快捷栏(9 格;背包槽位 0-8 / 数字键 1-9;物品名称仅在鼠标悬停时显示)。
func _draw_hotbar(vp: Vector2) -> void:
	var panel := Rect2(roundf(vp.x * 0.5 - UiRegions.HOTBAR_WIDTH * 0.5), vp.y - 84.0,
		UiRegions.HOTBAR_WIDTH, UiRegions.HOTBAR_HEIGHT)
	UiKit.draw_hotbar(self, panel)
	_item_hits.clear()
	_equip_hits.clear()
	for i in range(HOTBAR_SLOTS):
		var pos := panel.position + UiRegions.HOTBAR_SLOT_OFFSET + Vector2(i * UiRegions.SLOT_PITCH.x, 0)
		var r := Rect2(pos, Vector2(32, 30))
		_text(Vector2(r.position.x + 2, r.position.y - 13), str(i + 1), 11,
			UiStyle.GOLD if i == _hotbar_selected else UiStyle.TEXT_DIM)
		if i == _hotbar_selected:
			draw_rect(r.grow(2.0), Color(1.0, 0.84, 0.35, 0.95), false, 2.0)
		_draw_item_slot(r, i, true)
	_draw_slot_tooltip()


func _draw_craft_panel(vp: Vector2) -> void:
	_recipe_hits.clear()
	var r := Rect2(vp.x * 0.5 - 350, vp.y * 0.5 - 290, 700, 580)
	_panel(r)
	_text(Vector2(r.position.x + 20, r.position.y + 14), "制作(靠近工坊台)", 20, UiStyle.GOLD)
	_text(Vector2(r.position.x + 20, r.position.y + 44), "左键制作 · 带「台」的配方需携带锻造工具 · 进阶配方需靠近工坊台", 12, UiStyle.TEXT_DIM)
	var recipes = JSON.parse_string(bridge.get_recipes_json())
	if not (recipes is Array):
		return
	var shown := 0
	for recipe in recipes:
		if shown >= 20:
			break
		var can := _can_craft(recipe)
		var y := r.position.y + 76 + shown * 24
		_recipe_hits.append({"rect": Rect2(r.position.x + 16, y - 2, r.size.x - 32, 23),
			"recipe": int(recipe["id"]), "can": can})
		_focus_hits.append({"kind": "recipe", "rect": Rect2(r.position.x + 16, y - 2, r.size.x - 32, 23),
			"recipe": int(recipe["id"]), "can": can})
		var station := ""
		if int(recipe.get("station_block", 0)) != 0:
			station = " [工坊台]" if bool(recipe.get("station_ok", false)) else " [需要工坊台]"
		elif int(recipe.get("station", 0)) != 0:
			station = " [台:%s]" % GameText.item_name(bridge, int(recipe["station"]))
		_text(Vector2(r.position.x + 24, y), GameText.recipe_name(bridge, int(recipe["output_item"])) + station, 13,
			UiStyle.TEXT if can else UiStyle.TEXT_DIM)
		_text(Vector2(r.position.x + 300, y), _inputs_text(recipe), 12,
			UiStyle.TEXT if can else UiStyle.TEXT_DIM)
		_text(Vector2(r.position.x + 570, y), "可制作" if can else "缺材料/知识", 12,
			UiStyle.GOOD if can else UiStyle.WARN)
		shown += 1


func _inputs_text(recipe: Dictionary) -> String:
	var text := ""
	var inputs: Array = recipe.get("inputs", [])
	for i in range(inputs.size()):
		if i > 0:
			text += " + "
		text += "%s×%d" % [GameText.item_name(bridge, int(inputs[i]["item"])), int(inputs[i]["count"])]
	text += " → %s×%d" % [GameText.item_name(bridge, int(recipe["output_item"])), int(recipe["output_count"])]
	return text


func _can_craft(recipe: Dictionary) -> bool:
	var kid := int(recipe.get("knowledge_req", 0))
	if kid != 0 and not bridge.has_knowledge_id(kid):
		return false
	var station := int(recipe.get("station", 0))
	if station != 0 and int(_inv_counts.get(station, 0)) <= 0:
		return false
	var station_block := int(recipe.get("station_block", 0))
	if station_block != 0 and not bool(recipe.get("station_ok", false)):
		return false
	var inputs: Array = recipe.get("inputs", [])
	for input in inputs:
		if int(_inv_counts.get(int(input["item"]), 0)) < int(input["count"]):
			return false
	return true


func _draw_trade_panel(vp: Vector2) -> void:
	var r := Rect2(vp.x * 0.5 - 380, vp.y * 0.5 - 250, 760, 500)
	_panel(r)
	_text(Vector2(r.position.x + 20, r.position.y + 14), "城镇商铺(与行商对话)", 20, UiStyle.GOLD)
	var open: bool = bridge.can_trade_at(_shop_town)
	var moral = JSON.parse_string(bridge.get_morality_json())
	_text(Vector2(r.position.x + 20, r.position.y + 42), "道德 %d · %s" % [
		int(moral.get("value", 0)), GameText.morality_state_name(int(moral.get("state", 0)))], 13,
		UiStyle.TEXT_DIM if open else UiStyle.WARN)
	if not open:
		_text(Vector2(r.position.x + 250, r.position.y + 42), "商店拒绝交易(敌视/通缉)", 14, UiStyle.WARN)
	else:
		_text(Vector2(r.position.x + 250, r.position.y + 42),
			"左键/A 买入 1 · 右键/X 卖出 1 · 警惕状态价格翻倍", 12, UiStyle.TEXT_DIM)
	var demand := int(_market.get("demand_pct", 100))
	_text(Vector2(r.position.x + 20, r.position.y + 62),
		"本节气需求 %d%%(100 = 基准;节气越旺价越高)" % demand, 12,
		UiStyle.WARN if demand >= 115 else (UiStyle.GOOD if demand <= 90 else UiStyle.TEXT_DIM))

	var y := r.position.y + 88
	_text(Vector2(r.position.x + 24, y), "商品", 14, UiStyle.GOLD)
	_text(Vector2(r.position.x + 330, y), "库存", 14, UiStyle.GOLD)
	_text(Vector2(r.position.x + 430, y), "买价", 14, UiStyle.GOLD)
	_text(Vector2(r.position.x + 530, y), "卖价", 14, UiStyle.GOLD)
	y += 24
	var shown := 0
	for row in _shop:
		if shown >= 16:
			break
		var item := int(row.get("item", 0))
		var hit := Rect2(r.position.x + 16, y - 3, r.size.x - 32, 24)
		_focus_hits.append({"kind": "trade", "rect": hit, "item": item})
		_text(Vector2(r.position.x + 24, y), GameText.item_name(bridge, item), 13, UiStyle.TEXT)
		_text(Vector2(r.position.x + 330, y), "%d" % int(row.get("stock", 0)), 13, UiStyle.TEXT_DIM)
		_text(Vector2(r.position.x + 430, y), "%d" % roundi(float(row.get("buy", 0)) / 65536.0), 13, UiStyle.GOLD)
		_text(Vector2(r.position.x + 530, y), "%d" % roundi(float(row.get("sell", 0)) / 65536.0), 13, UiStyle.TEXT)
		y += 24
		shown += 1
	if shown == 0:
		_text(Vector2(r.position.x + 24, y + 4), "(城镇暂无库存)", 14, UiStyle.TEXT_DIM)


func _draw_quest_panel(vp: Vector2) -> void:
	var r := Rect2(vp.x * 0.5 - 420, vp.y * 0.5 - 270, 840, 540)
	_panel(r)
	_text(Vector2(r.position.x + 20, r.position.y + 14), "旅者手记 · 任务 / 成就(悬赏牌)", 20, UiStyle.GOLD)
	var board: Array = _quests.get("board", [])
	var active: Array = _quests.get("active", [])
	var y := r.position.y + 52
	_text(Vector2(r.position.x + 24, y), "公告板(每日刷新 · A/左键接取)", 15, UiStyle.GOLD)
	y += 24
	var shown := 0
	for offer in board:
		if shown >= 6:
			break
		var index := int(offer.get("index", 0))
		var taken := bool(offer.get("taken", false))
		var hit := Rect2(r.position.x + 16, y - 3, r.size.x - 32, 24)
		_focus_hits.append({"kind": "board", "rect": hit, "index": index, "taken": taken})
		var target := _target_text(int(offer.get("type", 1)), int(offer.get("target", 0)))
		var reward := GameText.item_name(bridge, int(offer.get("reward", 0)))
		var line := "%s %s ×%d → %s + %d 经验" % [
			GameText.quest_type_name(int(offer.get("type", 1))), target,
			int(offer.get("count", 0)), reward, int(offer.get("exp", 0))]
		_text(Vector2(r.position.x + 24, y), line + ("(已接取)" if taken else ""), 13,
			UiStyle.TEXT_DIM if taken else UiStyle.TEXT)
		y += 24
		shown += 1
	if shown == 0:
		_text(Vector2(r.position.x + 24, y), "(暂无委托,明日再来)", 13, UiStyle.TEXT_DIM)
		y += 24

	# 右栏:成就(M5)
	_draw_achievement_column(r, board.size())

	y += 18
	_text(Vector2(r.position.x + 24, y), "进行中", 15, UiStyle.GOLD)
	y += 24
	if active.is_empty():
		_text(Vector2(r.position.x + 24, y), "(无)", 13, UiStyle.TEXT_DIM)
	else:
		for q in active:
			var done := bool(q.get("done", false))
			var target := _target_text(int(q.get("type", 1)), int(q.get("target", 0)))
			var line := "任务 #%d · 阶段 %d · %s %d/%d" % [
				int(q.get("ref", 0)), int(q.get("stage", 0)) + 1, target,
				int(q.get("current", 0)), int(q.get("need", 0))]
			if done:
				line = "任务 #%d · 已完成" % int(q.get("ref", 0))
			_text(Vector2(r.position.x + 28, y), line, 13, UiStyle.GOOD if done else UiStyle.TEXT)
			y += 22


func _draw_achievement_column(r: Rect2, board_count: int) -> void:
	var x := r.position.x + 470
	var y := r.position.y + 52
	var unlocked := 0
	for a in _achievements:
		if bool(a.get("unlocked", false)):
			unlocked += 1
	_text(Vector2(x, y), "成就 %d/%d" % [unlocked, _achievements.size()], 15, UiStyle.GOLD)
	y += 24
	# 60 条成就:右栏两列、每列 30 行(12px 紧凑排版),不需要翻页。
	var per_column := 30
	var shown := 0
	for a in _achievements:
		if shown >= per_column * 2:
			break
		var col := shown / per_column
		var row := shown % per_column
		var done := bool(a.get("unlocked", false))
		var line := str(a.get("name", "?"))
		if not done and int(a.get("target", 0)) > 0:
			line += " %d/%d" % [int(a.get("progress", 0)), int(a.get("target", 0))]
		_text(Vector2(x + col * 175, y + row * 16), ("★" if done else "·") + line, 12,
			UiStyle.GOOD if done else UiStyle.TEXT_DIM)
		shown += 1
	if shown == 0:
		_text(Vector2(x, y), "(暂无成就)", 13, UiStyle.TEXT_DIM)
	if _achievements.size() > per_column * 2:
		_text(Vector2(x, y + per_column * 16 + 4), "(仅显示前 %d 条)" % (per_column * 2), 11,
			UiStyle.TEXT_DIM)
	if board_count > 6:
		_text(Vector2(x, y + per_column * 16 + 4), "(公告板仅显示前 6 条)", 11, UiStyle.TEXT_DIM)


func _target_text(type: int, target: int) -> String:
	match type:
		0:
			return GameText.race_name(bridge, target)
		1:
			return GameText.item_name(bridge, target)
		5:
			var terrain: int = bridge.gatherable_terrain(target)
			return GameText.terrain_name(terrain) if terrain != 0 else "采集物 #%d" % target
		3:
			return GameText.terrain_name(target)
		_:
			return "目标 #%d" % target


func _draw_dialogue_panel(vp: Vector2) -> void:
	var node := _dialogue_node_data()
	if node.is_empty():
		call("close_dialogue")
		return
	var options: Array = node.get("options", [])
	var width := 640.0
	var height := 150.0 + options.size() * 46.0
	var r := Rect2(vp.x * 0.5 - width * 0.5, vp.y * 0.5 - height * 0.5, width, height)
	_panel(r)
	_text(Vector2(r.position.x + 24, r.position.y + 14), GameText.npc_role_name(int(_dialogue.get("role", 0))),
		20, UiStyle.GOLD)
	var text := str(node.get("text", ""))
	if text == "":
		text = str(node.get("text_key", ""))
	_text(Vector2(r.position.x + 24, r.position.y + 52), text, 16, UiStyle.TEXT)
	var mouse := get_local_mouse_position()
	var y := r.position.y + 86
	for i in range(options.size()):
		var opt: Dictionary = options[i]
		var label := str(opt.get("text", ""))
		if label == "":
			label = str(opt.get("text_key", ""))
		var row := Rect2(r.position.x + 24, y, width - 48, 38)
		var hovered := row.has_point(mouse)
		draw_rect(row, Color(0.30, 0.22, 0.14, 0.98) if hovered else Color(0.16, 0.12, 0.13, 0.95))
		draw_rect(row, UiStyle.BORDER, false, 1.0)
		_text(Vector2(row.position.x + 12, row.position.y + 8), "%d. %s" % [i + 1, label], 15, UiStyle.TEXT)
		_focus_hits.append({"kind": "dialogue", "rect": row, "index": i})
		y += 46
	_text(Vector2(r.position.x + 24, r.position.y + height - 28), "左键/A 选择 · B/Esc 关闭", 12, UiStyle.TEXT_DIM)


func _draw_machine_panel(vp: Vector2) -> void:
	var r := Rect2(vp.x * 0.5 - 430, vp.y * 0.5 - 280, 860, 560)
	_panel(r)
	_text(Vector2(r.position.x + 20, r.position.y + 14), "自动化(靠近机器)", 20, UiStyle.GOLD)
	_text(Vector2(r.position.x + 20, r.position.y + 42),
		"左键/A 投料 1 · 右键/X 取货 1 · 逻辑开关:A 切换 · M 放置机器 / N 换机器", 12, UiStyle.TEXT_DIM)
	var y := r.position.y + 74
	if _machines.is_empty():
		_text(Vector2(r.position.x + 24, y), "(附近 12 格内没有机器)", 14, UiStyle.TEXT_DIM)
		return
	for row in _machines:
		var mid := int(row.get("id", 0))
		var detail: Dictionary = _machine_details.get(mid, {})
		var ref := int(row.get("ref", 0))
		var state := int(row.get("state", 0))
		var logic := int(detail.get("logic_role", 0)) != 0
		var hit := Rect2(r.position.x + 16, y - 3, r.size.x - 32, 24)
		_focus_hits.append({"kind": "machine", "rect": hit, "machine": mid, "logic": logic})
		_text(Vector2(r.position.x + 24, y), "%d · %s" % [mid, GameText.machine_name(bridge, ref)], 13,
			UiStyle.TEXT)
		_text(Vector2(r.position.x + 230, y), GameText.machine_state_name(state), 13,
			UiStyle.GOOD if state == 1 else (UiStyle.WARN if state >= 2 else UiStyle.TEXT_DIM))
		var signal_on := bool(row.get("signal", false))
		_text(Vector2(r.position.x + 300, y), "信号:%s 朝向:%s" % [
			"1" if signal_on else "0", ["北", "东", "南", "西"][clampi(int(row.get("rot", 0)), 0, 3)]], 12,
			UiStyle.GOOD if signal_on else UiStyle.TEXT_DIM)
		_text(Vector2(r.position.x + 380, y), "入%d 出%d" % [int(row.get("in", 0)), int(row.get("out", 0))], 12,
			UiStyle.TEXT_DIM)
		var inputs: Array = detail.get("process_inputs", [])
		var outputs: Array = detail.get("process_outputs", [])
		var recipe := ""
		for i in range(inputs.size()):
			if i > 0: recipe += "+"
			recipe += GameText.item_name(bridge, int(inputs[i]))
		if outputs.size() > 0:
			recipe += "→" + GameText.item_name(bridge, int(outputs[0]))
		_text(Vector2(r.position.x + 470, y), recipe, 12, UiStyle.TEXT_DIM)
		var role := int(detail.get("logic_role", 0))
		if role == 7:
			_text(Vector2(r.position.x + 700, y), "周期:%d" % int(row.get("clock_period", 60)), 12, UiStyle.GOLD)
		if logic:
			_text(Vector2(r.position.x + 760, y), "开" if bool(row.get("logic", false)) else "关", 12,
				UiStyle.GOLD)
		y += 24
		if y > r.position.y + r.size.y - 30:
			break









func _dialogue_node_data() -> Dictionary:
	var nodes: Array = _dialogue.get("nodes", [])
	for row in nodes:
		if str(row.get("id", "")) == _dialogue_node:
			return row
	return {}




## 农事汇总(并入背包面板,不新增快捷键)。
func _draw_farm_summary(pos: Vector2) -> void:
	var farm = JSON.parse_string(bridge.get_farm_summary_json())
	if not (farm is Dictionary):
		return
	_text_shadow(pos, "农事：待浇水 %d · 可收 %d · 虫害 %d · 枯死 %d" % [
		int(farm.get("need_water", 0)), int(farm.get("mature", 0)),
		int(farm.get("pest", 0)), int(farm.get("dead", 0))],
		13, UiStyle.GOLD if int(farm.get("mature", 0)) > 0 else UiStyle.TEXT_DIM)
