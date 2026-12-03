extends Control
## HUD(07 §7.7):血蓝/生存条、时钟、技能槽、背包/装备、合成、悬停、toast、死亡提示。
## 只读 C2/C4 数据 + 表现状态;结果永远等模拟层事件回传。

const MUTATION_VIEW := preload("res://src/Game/ui/MutationView.gd")
const DECOR_BAR := preload("res://src/Game/ui/DecorBar.gd")

var bridge
var decor_bar
var _decor_bar_open := false
## 调试叠层(悬停选中框 + 坐标/距离文字)开关:截图模式由 MainRenderBootstrap 关掉。
var overlay_enabled := true
var _font: Font
var _inventory_open := false
var _craft_open := false
var _trade_open := false
var _quest_open := false
var _machine_open := false
var _dialogue_open := false
var _player_open := false
var _sheet: Dictionary = {}
var _dialogue: Dictionary = {}
var _dialogue_node := ""
var _dialogue_npc := 0
var _toasts: Array = []
var _stacks: Array = []
var _item_hits: Array = []
var _equip_hits: Array = []
var _recipe_hits: Array = []
var _shop: Array = []
var _market: Dictionary = {}
var _shop_town := 1
var _seen_village := false
var _seen_lair := false
var _quests: Dictionary = {}
var _achievements: Array = []
var _machines: Array = []
var _machine_details: Dictionary = {}
var _shop_poll := 0.0
var _inv_poll := 0.0
var _moral_poll := 0.0
var _ui_focus := 0
var _focus_hits: Array = []
var _ring_active := false
var _ring_index := 0
var _ring_count := 0
var _inv_counts: Dictionary = {}
var _slot_items: Dictionary = {}  # 背包槽位 → {item,count}
var _inv_page := 0
var _inv_pages := 1
var _inv_tab := 0
var _tab_hits: Array = []
var _hotbar_selected := 0
var _cursor: Dictionary = {}       # 手中堆(拖拽/放置;不进模拟库存)
var _drag_active := false
var _drag_last_slot := -1
var _mine_progress := -1.0
var _mine_label := ""
var _world_version := -1
var _hit_count := 0
var _kill_count := 0
var _gather_count := 0
var _seen_auto_tick := 0
var _last_morality := 0
var _morality_seen := false
var _cal_cache: Dictionary = {}
var _needs_cache: Dictionary = {}
var _morality_cache: Dictionary = {}
var _vital_poll := 0.0
var _draft: Dictionary = {}
var _draft_poll := 0.0
var _mutations_json := "[]"
var _mutation_ids: Dictionary = {}
var _mutation_seen := false
var _mutation_poll := 0.0

## 天赋三选一是否待选(弹窗模态)。
func draft_pending() -> bool:
	return int(_draft.get("pending", 0)) > 0



## 日历/需求/道德按 0.15s 轮询;HUD 每帧 _draw 不再解析 JSON。
func _refresh_vitals_cache(delta: float, force := false) -> void:
	if bridge == null or not bridge.is_ready():
		return
	_vital_poll -= delta
	if not force and _vital_poll > 0.0:
		return
	_vital_poll = 0.15
	var cal = JSON.parse_string(bridge.get_calendar_json())
	_cal_cache = cal if cal is Dictionary else {}
	var needs = JSON.parse_string(bridge.get_needs_json())
	_needs_cache = needs if needs is Dictionary else {}
	var moral = JSON.parse_string(bridge.get_morality_json())
	_morality_cache = moral if moral is Dictionary else {}
var _last_phase := -1
var _input_gamepad := false

# 背包 UI(素材包 UI_Premade,2x)
const INV_COLS := 5
const INV_ROWS := 5
const INV_PAGE_SLOTS := INV_COLS * INV_ROWS
const HOTBAR_SLOTS := 9
const MAX_INV_SLOTS := 96


func _draw_vitals() -> void:
	var card := Rect2(12, 12, 276, 118)
	_draw_card_frame(card)
	var hp := float(bridge.get_player_hp_raw()) / 65536.0
	var mp := float(bridge.get_player_mp_raw()) / 65536.0
	var hp_max := float(bridge.get_player_max_hp_raw()) / 65536.0
	var mp_max := float(bridge.get_player_max_mp_raw()) / 65536.0
	var day: int = bridge.get_day() + 1
	if _cal_cache.is_empty() or _needs_cache.is_empty():
		_refresh_vitals_cache(0.0, true)
	var cal: Dictionary = _cal_cache
	var term_index: int = int(cal.get("term_index", 0))
	var term_name: String = GameText.term_name(str(cal.get("term_name_key", "")), term_index)
	var x := card.position.x
	var y := card.position.y

	_text(Vector2(x + 14, y + 9), "冒险者", 16, UiStyle.TEXT)
	_text(Vector2(x + 78, y + 12), "第 %d 天 · %s" % [day, term_name], 11,
		UiStyle.TEXT_DIM)
	var hp_ratio := clampf(hp / maxf(hp_max, 1.0), 0.0, 1.0)
	var mp_ratio := clampf(mp / maxf(mp_max, 1.0), 0.0, 1.0)
	_bar(Rect2(x + 14, y + 34, 248, 14), hp_ratio, UiStyle.HP)
	_text(Vector2(x + 20, y + 35), "HP %d / %d" % [roundi(hp), roundi(hp_max)], 11, Color.WHITE)
	_bar(Rect2(x + 14, y + 52, 248, 9), mp_ratio, UiStyle.MP)
	_text(Vector2(x + 20, y + 51), "MP %d / %d" % [roundi(mp), roundi(mp_max)], 10,
		Color(0.92, 0.96, 1.0))

	var needs: Dictionary = _needs_cache
	var hunger := float(needs.get("hunger", 1.0))
	var thirst := float(needs.get("thirst", 1.0))
	var body_temp := float(needs.get("body_temp", 20.0))
	_draw_need_bar(Vector2(x + 14, y + 65), 118.0, "饥饿", hunger,
		UiStyle.NEED_HUNGER, hunger < 0.25)
	_draw_need_bar(Vector2(x + 144, y + 65), 118.0, "口渴", thirst,
		UiStyle.NEED_THIRST, thirst < 0.25)

	var ambient: float = bridge.get_player_ambient_temp()
	var moral := _morality_cache
	var mstate := int(moral.get("state", 0))
	var footer := "环境 %d℃" % roundi(ambient)
	var footer_color := UiStyle.TEXT_DIM
	if body_temp < 8.0 or body_temp > 34.0:
		footer = "体温 %d℃ · 环境 %d℃" % [roundi(body_temp), roundi(ambient)]
		footer_color = UiStyle.WARN
	elif bridge.is_player_sick():
		footer = "发热 · 环境 %d℃" % roundi(ambient)
		footer_color = UiStyle.WARN
	elif mstate != 0:
		footer = "道德 %d · %s" % [int(moral.get("value", 0)),
			GameText.morality_state_name(mstate)]
		footer_color = UiStyle.WARN if mstate >= 2 else UiStyle.GOLD
	_text(Vector2(x + 14, y + 95), footer, 10, footer_color)


## 简洁 HUD 卡片:深色底 + 细金边 + 左侧强调条(主界面信息面板统一走这里)。
func _draw_card_frame(r: Rect2) -> void:
	draw_rect(r, Color(0.055, 0.045, 0.07, 0.86))
	draw_rect(r, Color(0.72, 0.58, 0.36, 0.82), false, 1.0)
	draw_rect(Rect2(r.position + Vector2(0, 8), Vector2(3, r.size.y - 16)),
		Color(0.85, 0.65, 0.28, 0.9))


## 需求条:标签 + 进度条;低值时轻微脉冲描边。
func _draw_need_bar(pos: Vector2, width: float, label: String, value: float,
		color: Color, low: bool) -> void:
	_text(Vector2(pos.x, pos.y), "%s %d%%" % [label, roundi(clampf(value, 0.0, 1.0) * 100.0)],
		10, UiStyle.WARN if low else UiStyle.TEXT_DIM)
	var r := Rect2(pos.x, pos.y + 12, width, 7)
	draw_rect(r, Color(0.04, 0.03, 0.05, 0.9))
	draw_rect(Rect2(r.position.x + 1, r.position.y + 1,
		(width - 2) * clampf(value, 0.0, 1.0), 5), color)
	draw_rect(r, Color(0, 0, 0, 0.55), false, 1.0)
	if low:
		var pulse := 0.35 + 0.25 * sin(Time.get_ticks_msec() * 0.008)
		draw_rect(r.grow(2.0), Color(1.0, 0.4, 0.2, pulse), false, 1.0)


func _draw_clock(vp: Vector2) -> void:
	var tick: int = int(bridge.get_tick_count())
	# 世界约定 tick 0 = 黎明(与 Lighting 环境色、DayCycle 一致),所以显示上 +6 小时。
	var minutes := (int(float(tick % 9000) / 9000.0 * 1440.0) + 360) % 1440
	var hour := minutes / 60
	var minute := minutes % 60
	var card := Rect2(vp.x - 244, 12, 232, 86)
	_draw_card_frame(card)
	var x := card.position.x
	var y := card.position.y
	_text(Vector2(x + 14, y + 5), "%02d:%02d" % [hour, minute], 22, UiStyle.TEXT)
	_text(Vector2(x + 100, y + 13), GameText.phase_name(bridge.get_phase()), 12, UiStyle.TEXT_DIM)
	if _cal_cache.is_empty():
		_refresh_vitals_cache(0.0, true)
	var cal: Dictionary = _cal_cache
	var term_index: int = int(cal.get("term_index", 0))
	var term_name: String = GameText.term_name(str(cal.get("term_name_key", "")), term_index)
	_text(Vector2(x + 14, y + 36), "第 %d 天 · %s" % [
		bridge.get_day() + 1, term_name], 11, UiStyle.TEXT_DIM)
	var weather := int(bridge.get_weather())
	_draw_weather_icon(Vector2(x + 14, y + 55), weather, 18.0)
	_text(Vector2(x + 42, y + 57), GameText.weather_name(weather), 13, UiStyle.TEXT)


## 纯绘制天气图标(太阳/云雨/雪/风暴),不依赖额外贴图。
func _draw_weather_icon(pos: Vector2, weather: int, s: float) -> void:
	var c := pos + Vector2(s * 0.5, s * 0.5)
	match weather:
		0:
			draw_circle(c, s * 0.22, UiStyle.GOLD)
			for i in range(8):
				var a := TAU * float(i) / 8.0
				draw_line(c + Vector2(cos(a), sin(a)) * s * 0.30,
					c + Vector2(cos(a), sin(a)) * s * 0.40, UiStyle.GOLD, 1.0)
		1:
			_draw_cloud(c + Vector2(0, -s * 0.06), Color(0.58, 0.63, 0.70), s)
			for i in range(3):
				var dx := -s * 0.22 + i * s * 0.22
				draw_line(Vector2(c.x + dx, c.y + s * 0.14),
					Vector2(c.x + dx - s * 0.04, c.y + s * 0.30),
					Color(0.55, 0.75, 1.0, 0.95), 1.5)
		2:
			_draw_cloud(c + Vector2(0, -s * 0.06), Color(0.68, 0.73, 0.80), s)
			for i in range(3):
				var dx := -s * 0.22 + i * s * 0.22
				draw_circle(Vector2(c.x + dx, c.y + s * 0.22), 1.2,
					Color(0.95, 0.97, 1.0, 0.95))
		_:
			_draw_cloud(c + Vector2(0, -s * 0.06), Color(0.38, 0.42, 0.50), s)
			var bolt := PackedVector2Array([
				c + Vector2(-s * 0.08, s * 0.04), c + Vector2(s * 0.04, s * 0.04),
				c + Vector2(-s * 0.02, s * 0.18), c + Vector2(s * 0.08, s * 0.16),
				c + Vector2(-s * 0.05, s * 0.34)])
			draw_polyline(bolt, UiStyle.GOLD, 1.8)


func _draw_cloud(c: Vector2, color: Color, s: float) -> void:
	draw_circle(c + Vector2(-s * 0.20, s * 0.02), s * 0.16, color)
	draw_circle(c + Vector2(0, -s * 0.08), s * 0.20, color)
	draw_circle(c + Vector2(s * 0.20, s * 0.02), s * 0.15, color)
	draw_rect(Rect2(c.x - s * 0.28, c.y - s * 0.02, s * 0.56, s * 0.18), color)


func _draw_skills(vp: Vector2) -> void:
	var count: int = bridge.get_player_skill_count()
	if count <= 0:
		return
	var box := 54.0
	var gap := 8.0
	var total := count * box + maxf(0, count - 1) * gap
	var x := vp.x * 0.5 - total * 0.5
	var y := vp.y - 198.0  # 底部中央留给快捷栏 + 选中物品名称
	var keys := ["Q", "E", "R", "F"]
	var tick: int = int(bridge.get_tick_count())
	for i in range(count):
		var r := Rect2(x + i * (box + gap), y, box, box)
		_panel(r)
		var skill_ref: int = bridge.get_player_skill_ref(i)
		var ready_tick: int = int(bridge.get_player_skill_ready_tick(i))
		var cd := 0.0 if ready_tick <= tick else float(ready_tick - tick) / 30.0
		_text(Vector2(r.position.x + 6, r.position.y + 6), keys[mini(i, 3)], 15, UiStyle.GOLD)
		_text(Vector2(r.position.x + 6, r.position.y + 26), GameText.skill_name(bridge, skill_ref), 12,
			UiStyle.TEXT_DIM if cd > 0.0 else UiStyle.TEXT)
		if cd > 0.0:
			draw_rect(Rect2(r.position.x, r.position.y, r.size.x, r.size.y * minf(1.0, cd / 2.0)),
				Color(0, 0, 0, 0.45))
			_text(Vector2(r.position.x + 6, r.position.y + 40), "%.1fs" % cd, 11, UiStyle.WARN)


## 长按左键的挖掘进度(工具/空手共用)。
func _draw_mine_progress(vp: Vector2) -> void:
	if _mine_progress < 0.0:
		return
	var w := 180.0
	var r := Rect2(vp.x * 0.5 - w * 0.5, vp.y - 108.0, w, 9)
	draw_rect(r, Color(0, 0, 0, 0.65))
	draw_rect(Rect2(r.position + Vector2(1, 1),
		Vector2((w - 2) * clampf(_mine_progress, 0.0, 1.0), 7)), UiStyle.GOLD)
	_text(Vector2(r.position.x, r.position.y - 20), _mine_label, 12, UiStyle.TEXT,
		HORIZONTAL_ALIGNMENT_CENTER, w)


## 画一个已占用槽位(图标 + 数量);track 时登记点击/焦点命中。
func _draw_item_slot(rect: Rect2, slot_index: int, track: bool) -> void:
	var entry: Dictionary = _slot_items.get(slot_index, {})
	var item := int(entry.get("item", 0))
	var count := int(entry.get("count", 0))
	if item != 0:
		UiKit.draw_icon(self, ItemIcons.icon_for(bridge, item),
			Rect2(rect.position + Vector2(2, 1), Vector2(28, 28)))
		if count > 1:
			var text := str(count)
			draw_string(_font, Vector2(rect.position.x + 1, rect.position.y + 15), text,
				HORIZONTAL_ALIGNMENT_RIGHT, 30, 12, Color(0.1, 0.05, 0.04, 0.9))
			draw_string(_font, Vector2(rect.position.x, rect.position.y + 14), text,
				HORIZONTAL_ALIGNMENT_RIGHT, 30, 12, Color.WHITE)
		# 耐久条(仅受损时显示,MC 式)。
		var dur := int(entry.get("dur", 0))
		var dur_max := int(entry.get("dur_max", 0))
		if dur_max > 0 and dur > 0 and dur < dur_max:
			var ratio := clampf(float(dur) / float(dur_max), 0.0, 1.0)
			var bar := Rect2(rect.position.x + 2, rect.position.y + 27, 28, 2)
			draw_rect(bar, Color(0, 0, 0, 0.7))
			var color := Color(0.35, 0.9, 0.35) if ratio > 0.5 \
				else (Color(0.95, 0.65, 0.2) if ratio > 0.2 else Color(0.95, 0.25, 0.2))
			draw_rect(Rect2(bar.position, Vector2(28.0 * ratio, 2)), color)
	if track:
		_item_hits.append({"rect": rect, "item": item, "count": count, "slot": slot_index,
			"dur": int(entry.get("dur", 0)), "q": int(entry.get("q", 0))})
		if item != 0:
			_focus_hits.append({"kind": "item", "rect": rect, "item": item, "count": count,
				"slot": slot_index})


## 手中堆跟随鼠标(拖拽/放置)。
func _draw_cursor() -> void:
	if _cursor.is_empty():
		return
	var item := int(_cursor.get("item", 0))
	if item <= 0:
		return
	var mouse := get_local_mouse_position()
	var r := Rect2(mouse - Vector2(14, 14), Vector2(28, 28))
	UiKit.draw_icon(self, ItemIcons.icon_for(bridge, item), r)
	var count := int(_cursor.get("count", 1))
	if count > 1:
		var text := str(count)
		draw_string(_font, Vector2(r.position.x + 1, r.position.y + 15), text,
			HORIZONTAL_ALIGNMENT_RIGHT, 30, 12, Color(0.1, 0.05, 0.04, 0.9))
		draw_string(_font, Vector2(r.position.x, r.position.y + 14), text,
			HORIZONTAL_ALIGNMENT_RIGHT, 30, 12, Color.WHITE)



func _text_dark(pos: Vector2, text: String, size_px: int, color: Color) -> void:
	_text(pos, text, size_px, color)


func _text_shadow(pos: Vector2, text: String, size_px: int, color: Color,
		shadow: Color = Color(0, 0, 0, 0.8)) -> void:
	draw_string(_font, pos + Vector2(1, size_px * 0.82 + 1), text,
		HORIZONTAL_ALIGNMENT_LEFT, -1, size_px, shadow)
	draw_string(_font, pos + Vector2(0, size_px * 0.82), text,
		HORIZONTAL_ALIGNMENT_LEFT, -1, size_px, color)


## 背包/角色页签(两个面板共用同一套命中区)。
func _draw_inventory_tabs(pos: Vector2, active: int) -> void:
	_tab_hits.clear()
	var names := ["背包", "角色"]
	for i in range(2):
		var tr := Rect2(pos + Vector2(i * 104.0, 0), Vector2(96, 28))
		UiKit.draw_panel(self, tr, "brown",
			UiStyle.PANEL_BG if i == active else Color(0.05, 0.04, 0.06, 0.72))
		_text(Vector2(tr.position.x + 14, tr.position.y + 4), names[i], 16,
			UiStyle.GOLD if i == active else UiStyle.TEXT_DIM)
		_tab_hits.append({"rect": tr, "tab": i})


func _panel(r: Rect2) -> void:
	UiKit.draw_panel(self, r, "brown", UiStyle.PANEL_BG)


func _bar(r: Rect2, pct: float, color: Color) -> void:
	pct = clampf(pct, 0.0, 1.0)
	draw_rect(r, Color(0.05, 0.04, 0.06, 1.0))
	draw_rect(Rect2(r.position.x + 1, r.position.y + 1, (r.size.x - 2) * pct, r.size.y - 2), color)
	draw_rect(r, Color(0, 0, 0, 0.6), false, 1.0)


func _text(pos: Vector2, text: String, size_px: int, color: Color,
		align: HorizontalAlignment = HORIZONTAL_ALIGNMENT_LEFT, width: float = -1.0) -> void:
	draw_string(_font, pos + Vector2(0, size_px * 0.82), text, align, width, size_px, color)
func _hotbar_item_info() -> Dictionary:
	var entry: Dictionary = _slot_items.get(_hotbar_selected, {})
	if entry.is_empty():
		return {}
	return JSON.parse_string(bridge.get_item_json(int(entry["item"])))


func _monster_count() -> int:
	return maxi(0, int(bridge.get_snapshot_count()) - 1 - _npc_count())


func _npc_count() -> int:
	return bridge.get_npc_count()


# ==================== 玩家面板(P) ====================

func _reload_sheet() -> void:
	var parsed = JSON.parse_string(bridge.get_player_sheet_json())
	_sheet = parsed if parsed is Dictionary else {}


## B5-b:变异列表低频轮询;首次只建基线,之后新增一条就 toast 一次。
func _poll_mutations(delta: float) -> void:
	_mutation_poll -= delta
	if _mutation_poll > 0.0:
		return
	_mutation_poll = 0.3
	_mutations_json = bridge.get_player_mutations_json()
	var seen_now: Dictionary = {}
	for row in MUTATION_VIEW.rows(_mutations_json):
		if not (row is Dictionary):
			continue
		var mid := int(row.get("id", 0))
		if mid == 0:
			continue
		seen_now[mid] = true
		if _mutation_seen and not _mutation_ids.has(mid):
			var text: String = MUTATION_VIEW.gained_toast(_mutations_json, mid)
			if text != "":
				toast(text)
	_mutation_ids = seen_now
	_mutation_seen = true


## 换档/重开时清空变异基线,避免把旧档变异当成"新获得"。
func _reset_mutation_view() -> void:
	_mutations_json = "[]"
	_mutation_ids.clear()
	_mutation_seen = false
	_mutation_poll = 0.0


func _sheet_int(stats: Dictionary, key: String) -> int:
	return int(round(float(int(stats.get(key, 0))) / 65536.0))


func _sheet_num(stats: Dictionary, key: String, dec: int) -> String:
	return String.num(float(int(stats.get(key, 0))) / 65536.0, dec)


func _sheet_pct(stats: Dictionary, key: String) -> String:
	return "%d%%" % int(round(float(int(stats.get(key, 0))) / 65536.0 * 100.0))


func _multiline(pos: Vector2, text: String, size_px: int, color: Color, width: float) -> float:
	draw_multiline_string(_font, pos + Vector2(0, size_px * 0.82), text,
		HORIZONTAL_ALIGNMENT_LEFT, width, size_px, -1, color)
	var measured: Vector2 = _font.get_multiline_string_size(text, HORIZONTAL_ALIGNMENT_LEFT, width, size_px)
	return maxf(size_px, measured.y)


func toast(text: String, kind := "normal") -> void:
	_toasts.append({"text": text, "life": 3.2, "kind": kind})
	if _toasts.size() > 5:
		_toasts.remove_at(0)


