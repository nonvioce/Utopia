extends "res://src/Game/ui/HudDraw.gd"
## 拆分自 src/Game/Hud.gd(层 2);这里只放底层可复用的函数。
var _dur_cache: Dictionary = {}  # 物品句柄 → 最大耐久(避免每帧解析 item_json)

func _reload_inventory() -> void:
	var parsed = JSON.parse_string(bridge.get_inventory_json(bridge.get_player_id()))
	_stacks = parsed if parsed is Array else []
	_slot_items.clear()
	_inv_counts.clear()
	for s in _stacks:
		var item := int(s["item"])
		var dur_max := int(_dur_cache.get(item, -1))
		if dur_max < 0:
			var info = JSON.parse_string(bridge.get_item_json(item))
			dur_max = int(info.get("durability", 0)) if info is Dictionary else 0
			_dur_cache[item] = dur_max
		_slot_items[int(s["slot"])] = {
			"item": item,
			"count": int(s["count"]),
			"dur": int(s.get("dur", 0)),
			"dur_max": dur_max,
		}
		_inv_counts[item] = int(_inv_counts.get(item, 0)) + int(s["count"])


func _cursor_json() -> String:
	return JSON.stringify(_cursor)


func _set_cursor_json(raw: String) -> void:
	var parsed = JSON.parse_string(raw)
	if parsed is Dictionary and int(parsed.get("item", 0)) > 0 and int(parsed.get("count", 0)) > 0:
		_cursor = parsed
	else:
		_cursor = {}


## 收起面板/切页前把手中物品放回可合并堆或空槽,绝不与已有物品交换。
func _return_cursor() -> void:
	if _cursor.is_empty() or bridge == null:
		return
	_set_cursor_json(bridge.return_inventory_stack(_cursor_json()))
	_drag_active = false
	_reload_inventory()
	if not _cursor.is_empty():
		toast("背包已满,手中物品未放回")


## 点击背包外丢弃(Minecraft 式):左键整堆,右键 1 件。
func _drop_cursor(one: bool) -> void:
	if _cursor.is_empty():
		return
	var stack: Dictionary = _cursor.duplicate(true)
	if one and int(stack.get("count", 0)) > 1:
		stack["count"] = 1
	if not bridge.drop_inventory_stack(JSON.stringify(stack)):
		return
	if one and int(_cursor.get("count", 0)) > 1:
		_cursor["count"] = int(_cursor["count"]) - 1
	else:
		_cursor = {}
	_drag_active = false
	_reload_inventory()
	toast("已丢弃 %s ×%d" % [GameText.item_name(bridge, int(stack["item"])), int(stack["count"])])


func _slot_at(pos: Vector2) -> Dictionary:
	for hit in _item_hits:
		if (hit["rect"] as Rect2).has_point(pos):
			return hit
	return {}


## 装备槽拖拽:拖入 → 装备;空手点已装备槽 → 卸下并把物品抓到手中拖出。
func _click_equip(slot: int) -> void:
	var equipped := int(bridge.get_equipped(slot))
	if not _cursor.is_empty():
		var item := int(_cursor.get("item", 0))
		var info = JSON.parse_string(bridge.get_item_json(item))
		if not (info is Dictionary) or int(info.get("equip_slot", 0)) != slot:
			toast("该物品不能放入此装备槽")
			return
		_return_cursor()
		if bridge.equip(item):
			toast("已装备 %s" % GameText.item_name(bridge, item))
		_reload_inventory()
		return
	if equipped == 0:
		return
	bridge.unequip(slot)
	for s in _stacks:
		if int(s["item"]) == equipped:
			_set_cursor_json(bridge.take_inventory_slot(int(s["slot"]), 0))
			break
	_drag_active = not _cursor.is_empty()
	_drag_last_slot = -1
	_reload_inventory()
	toast("已卸下 %s" % GameText.item_name(bridge, equipped))


func _click_slot(slot: int, button: int) -> void:
	var entry: Dictionary = _slot_items.get(slot, {})
	var is_right := button == MOUSE_BUTTON_RIGHT
	if _cursor.is_empty():
		if entry.is_empty():
			return
		var take_qty := 0
		if is_right:
			take_qty = maxi(1, ceili(float(int(entry["count"])) / 2.0))
		_set_cursor_json(bridge.take_inventory_slot(slot, take_qty))
	else:
		var place_qty := 1 if is_right else 0
		_set_cursor_json(bridge.place_inventory_slot(slot, _cursor_json(), place_qty))
	_reload_inventory()
	_drag_active = not _cursor.is_empty()
	_drag_last_slot = slot


## 拖过多个格子时每格放 1 件(Minecraft 拖拽分配);松开后余量留在手中。
func _drag_to(pos: Vector2) -> void:
	if _cursor.is_empty():
		_drag_active = false
		return
	var hit := _slot_at(pos)
	if hit.is_empty():
		return
	var slot := int(hit["slot"])
	if slot == _drag_last_slot:
		return
	_drag_last_slot = slot
	_set_cursor_json(bridge.place_inventory_slot(slot, _cursor_json(), 1))
	_reload_inventory()
	if _cursor.is_empty():
		_drag_active = false


func _consume_events(delta: float = 0.0) -> void:
	_refresh_vitals_cache(delta)
	var parsed := EventFeed.events(bridge)
	if parsed.is_empty():
		return
	for ev in parsed:
		_handle_event(ev)


func _handle_event(ev: Dictionary) -> void:
	match int(ev.get("k", -1)):
		EventKind.HIT, EventKind.DEATH, EventKind.GATHERED, EventKind.TAMED, \
		EventKind.KNOWLEDGE_UNLOCKED, EventKind.CRAFTED, EventKind.EQUIPPED:
			_event_progress(ev)
		EventKind.SEASON_CHANGED, EventKind.WEATHER_CHANGED, EventKind.NEED_CRITICAL:
			_event_world(ev)
		EventKind.CROP_PLANTED, EventKind.CROP_HARVESTED, EventKind.CROP_PEST, \
		EventKind.CROP_WITHERED, EventKind.CROP_REGROWN, \
		EventKind.CROP_CROSSED, EventKind.EGG_LAID, EventKind.EGG_HATCHED, \
		EventKind.FERTILIZED, EventKind.PESTICIDE_APPLIED:
			_event_farm(ev)
		EventKind.QUEST_ACCEPTED, EventKind.QUEST_COMPLETED, EventKind.REWARD_GRANTED, \
		EventKind.QUEST_BOARD_UPDATED, EventKind.MORALITY_CHANGED, EventKind.TRADE_COMPLETED, \
		EventKind.TASK_COMPLETED, EventKind.ACHIEVEMENT_UNLOCKED:
			_event_quest(ev)
		EventKind.MACHINE_STATE, EventKind.MACHINE_REMOVED, EventKind.MUTATION_CURED:
			_event_machine(ev)
		EventKind.WORK_FAILED:
			_event_work(ev)
		_:
			pass


## B2b:队友生产失败提示(缺工具/等级不足/走不到)。
func _event_work(ev: Dictionary) -> void:
	var reason := int(ev.get("q", 0))
	var why := ""
	match reason:
		EventKind.WORK_NO_TOOL:
			why = "缺工具"
		EventKind.WORK_TOOL_TIER:
			why = "工具等级不足"
		EventKind.WORK_TOOL_TYPE:
			why = "工具类型不符"
		EventKind.WORK_PROFICIENCY:
			why = "采集熟练度不足"
		EventKind.WORK_OUT_OF_REACH:
			why = "距离太远"
		EventKind.WORK_UNREACHABLE:
			why = "走不到"
		_:
			why = "无法执行"
	var task := "采集" if int(ev.get("i", 0)) == EventKind.WORK_TASK_GATHER else "农活"
	toast("队友%s失败:%s(格 %d,%d)" % [task, why, int(ev.get("x", 0)), int(ev.get("y", 0))],
		"warn")


func _event_progress(ev: Dictionary) -> void:
	match int(ev.get("k", -1)):
		EventKind.HIT:
			_hit_count += 1
		EventKind.DEATH:
			_kill_count += 1
		EventKind.GATHERED:
			_gather_count += 1
			if int(ev.get("s", 0)) == int(bridge.get_player_id()):
				toast("采集:%s ×%d" % [GameText.item_name(bridge, int(ev.get("i", 0))),
					int(ev.get("q", 0))])
		EventKind.TAMED:
			toast("抓捕成功:它现在是你的伙伴")
		EventKind.KNOWLEDGE_UNLOCKED:
			toast("解锁知识 #%d" % int(ev.get("i", 0)))
		EventKind.CRAFTED:
			toast("合成完成:%s ×%d" % [GameText.item_name(bridge, int(ev.get("i", 0))),
				int(ev.get("q", 0))])
		EventKind.EQUIPPED:
			var item := int(ev.get("i", 0))
			toast("已卸下装备" if item == 0 else "已装备:%s" % GameText.item_name(bridge, item))


func _event_world(ev: Dictionary) -> void:
	match int(ev.get("k", -1)):
		EventKind.SEASON_CHANGED:
			pass  # 主界面只展示节气;季节切换不再单独弹提示。
		EventKind.WEATHER_CHANGED:
			toast("天气变化:%s" % GameText.weather_name(int(ev.get("v", 0))))
		EventKind.NEED_CRITICAL:
			var what := "需求告急"
			match int(ev.get("v", 0)):
				0: what = "饥饿"
				1: what = "脱水"
				2: what = "失温"
				3: what = "中暑"
			toast("警告:%s!(进食/饮水/取暖)" % what)


func _event_farm(ev: Dictionary) -> void:
	match int(ev.get("k", -1)):
		EventKind.CROP_PLANTED:
			if int(ev.get("s", 0)) == int(bridge.get_player_id()):
				toast("播种:%s" % GameText.crop_name(bridge, int(ev.get("i", 0))))
		EventKind.CROP_HARVESTED:
			if int(ev.get("s", 0)) == int(bridge.get_player_id()):
				var qn := int(ev.get("e", 0))
				if qn == 255:
					toast("清理:%s" % GameText.crop_name(bridge, int(ev.get("i", 0))))
				else:
					var prefix := ""
					if qn > 0:
						prefix = ["", "良品 ", "上品 ", "极品 "][clampi(qn, 0, 3)]
					toast("收获:%s%s ×%d" % [prefix,
						GameText.crop_name(bridge, int(ev.get("i", 0))), int(ev.get("q", 0))])
		EventKind.CROP_PEST:
			toast("虫害爆发:作物生长受损(右键浇水/尽快收获)")
		EventKind.CROP_WITHERED:
			toast("作物枯萎:%s" % GameText.crop_name(bridge, int(ev.get("i", 0))))
		EventKind.CROP_REGROWN:
			toast("作物可再收:%s" % GameText.crop_name(bridge, int(ev.get("i", 0))))
		EventKind.CROP_CROSSED:
			toast("选种成功:%s 产量 %+d%%(下次播种继承)" % [
				GameText.crop_name(bridge, int(ev.get("i", 0))),
				roundi(float(ev.get("v", 0)) * 100.0 / 65536.0)])
		EventKind.EGG_LAID:
			if int(ev.get("s", 0)) == int(bridge.get_player_id()):
				toast("伙伴产蛋:等待孵化")
		EventKind.EGG_HATCHED:
			if int(ev.get("s", 0)) == int(bridge.get_player_id()):
				toast("新子代诞生:已归属并跟随")
		EventKind.FERTILIZED:
			toast("施肥完成:肥力 %d%%" % roundi(float(ev.get("e", 0)) / 65536.0 * 100.0))
		EventKind.PESTICIDE_APPLIED:
			toast("除虫完成:虫害已清除")


func _event_quest(ev: Dictionary) -> void:
	match int(ev.get("k", -1)):
		EventKind.QUEST_ACCEPTED:
			toast("接取任务 #%d" % int(ev.get("i", 0)))
		EventKind.QUEST_COMPLETED:
			toast("任务完成 #%d(道德 +)" % int(ev.get("i", 0)))
		EventKind.REWARD_GRANTED:
			toast("任务奖励:+%d 经验" % int(ev.get("v", 0)))
		EventKind.QUEST_BOARD_UPDATED:
			if int(ev.get("q", 0)) > 0:
				toast("公告板已刷新:%d 条委托" % int(ev.get("q", 0)))
		EventKind.MORALITY_CHANGED:
			pass # 深度守卫可能丢弃;HUD 每帧轮询道德值并提示(见 _process)
		EventKind.TRADE_COMPLETED:
			if int(ev.get("s", 0)) == int(bridge.get_player_id()):
				var kind := int(ev.get("e", 0))
				var gold := roundi(float(ev.get("v", 0)) * int(ev.get("q", 0)) / 65536.0)
				toast("%s %s ×%d(%d 金币)" % ["买入" if kind == 0 else "卖出",
					GameText.item_name(bridge, int(ev.get("i", 0))), int(ev.get("q", 0)), gold])
		EventKind.TASK_COMPLETED:
			if int(ev.get("s", 0)) == int(bridge.get_player_id()):
				toast("伙伴任务完成:%s" % GameText.task_name(int(ev.get("i", 0))))
		EventKind.ACHIEVEMENT_UNLOCKED:
			var achs = JSON.parse_string(bridge.get_achievements_json())
			_achievements = achs if achs is Array else _achievements
			toast(_achievement_name(int(ev.get("i", 0))), "achievement")


func _achievement_name(handle: int) -> String:
	for a in _achievements:
		if int(a.get("handle", 0)) == handle:
			return str(a.get("name", "???"))
	return "???"


## M5 地标提示:首次进入村庄/巢穴附近时提示一次(不打断操作)。
func _poll_landmarks() -> void:
	var p: Vector2i = bridge.get_player_cell()
	if not _seen_village:
		var towns = JSON.parse_string(bridge.get_towns_json())
		if towns is Array:
			for t in towns:
				if _near_cell(p, int(t.get("x", 0)), int(t.get("y", 0)), 10):
					_seen_village = true
					toast("发现村郭:寻行商/田户/戍卫接委托")
					break
	if not _seen_lair:
		var lair = JSON.parse_string(bridge.get_boss_lair_json())
		if lair is Dictionary and lair.has("x"):
			if _near_cell(p, int(lair["x"]), int(lair["y"]), 10):
				_seen_lair = true
				toast("发现遗迹巢穴:巨魔王就在里面")


func _near_cell(p: Vector2i, x: int, y: int, radius: int) -> bool:
	return maxi(abs(x - p.x), abs(y - p.y)) <= radius


func _event_machine(ev: Dictionary) -> void:
	match int(ev.get("k", -1)):
		EventKind.MACHINE_STATE:
			var state := int(ev.get("q", 0))
			if state == 2:
				toast("机器 #%d 缺能" % int(ev.get("i", 0)))
			elif state == 3:
				toast("机器 #%d 输出堵塞" % int(ev.get("i", 0)))
		EventKind.MACHINE_REMOVED:
			toast("机器 #%d 已拆除" % int(ev.get("i", 0)))
		EventKind.MUTATION_CURED:
			toast("变异已治愈")
