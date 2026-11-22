extends "res://src/Game/ui/HudInventory.gd"
## 玩家面板绘制（属性/被动/技能，从 HudPanels 拆出）。

func _draw_player_panel(vp: Vector2) -> void:
	var r := Rect2(vp.x * 0.5 - 450, vp.y * 0.5 - 285, 900, 570)
	_panel(r)
	_draw_inventory_tabs(Vector2(r.position.x, r.position.y - 34), 1)
	_text(Vector2(r.position.x + 20, r.position.y + 14), "角色", 20, UiStyle.GOLD)
	var stats: Dictionary = _sheet.get("stats", {})
	if stats.is_empty():
		_text(Vector2(r.position.x + 24, r.position.y + 60), "(尚未就绪)", 13, UiStyle.TEXT_DIM)
		return
	_draw_player_stats(r, stats)
	_draw_player_mutations(r)
	_draw_player_passives(r)
	_draw_player_skills(r)


## B5-b:左栏底部的变异显示区(名称来自 Bridge JSON;空状态有文案)。
func _draw_player_mutations(r: Rect2) -> void:
	var x := r.position.x + 24
	var y := r.position.y + 330
	var rows: Array = MUTATION_VIEW.rows(_mutations_json)
	_text(Vector2(x, y), "变异(%d)" % rows.size(), 15, UiStyle.GOLD)
	y += 20
	for line in MUTATION_VIEW.display_lines(_mutations_json):
		_text(Vector2(x + 8, y), str(line), 13,
			UiStyle.TEXT if not rows.is_empty() else UiStyle.TEXT_DIM)
		y += 18

func _draw_player_stats(r: Rect2, stats: Dictionary) -> void:
	# ---- 左栏:种族/职业/等级/属性 ----
	var x := r.position.x + 24
	var y := r.position.y + 50
	var race := GameText.race_name(bridge, int(_sheet.get("race", 0)))
	var job := GameText.class_display_name(bridge, int(_sheet.get("class", 0)))
	_text(Vector2(x, y), "%s · %s" % [race, job], 16, UiStyle.TEXT)
	y += 24
	_text(Vector2(x, y), "等级 %d · 经验 %d" % [
		int(_sheet.get("level", 1)), int(_sheet.get("exp", 0))], 13, UiStyle.TEXT_DIM)
	y += 26
	_text(Vector2(x, y), "四维", 15, UiStyle.GOLD)
	y += 20
	_text(Vector2(x, y), "力量 %d   敏捷 %d" % [
		_sheet_int(stats, "strength"), _sheet_int(stats, "agility")], 13, UiStyle.TEXT)
	y += 18
	_text(Vector2(x, y), "智力 %d   体质 %d" % [
		_sheet_int(stats, "intellect"), _sheet_int(stats, "constitution")], 13, UiStyle.TEXT)
	y += 26
	_text(Vector2(x, y), "战斗", 15, UiStyle.GOLD)
	y += 20
	_text(Vector2(x, y), "生命 %d   法力 %d" % [
		_sheet_int(stats, "hp_max"), _sheet_int(stats, "mp_max")], 13, UiStyle.TEXT)
	y += 18
	_text(Vector2(x, y), "攻击 %d   护甲 %s" % [
		_sheet_int(stats, "attack"), _sheet_num(stats, "armor", 1)], 13, UiStyle.TEXT)
	y += 18
	_text(Vector2(x, y), "抗性 %s   移速 %s 格/秒" % [
		_sheet_num(stats, "resist", 1),
		String.num(float(int(stats.get("movement_speed", 0))) / 65536.0 * 30.0, 1)], 13, UiStyle.TEXT)
	y += 18
	_text(Vector2(x, y), "攻速 %s   暴击 %s" % [
		_sheet_pct(stats, "attack_speed"), _sheet_pct(stats, "crit")], 13, UiStyle.TEXT)
	y += 18
	_text(Vector2(x, y), "暴伤 %s   增伤 %s" % [
		_sheet_pct(stats, "crit_mult"), _sheet_pct(stats, "damage_out")], 13, UiStyle.TEXT)
	y += 18
	_text(Vector2(x, y), "吸血 %s   反伤 %s" % [
		_sheet_pct(stats, "lifesteal"), _sheet_pct(stats, "reflect")], 13, UiStyle.TEXT)
	y += 18
	_text(Vector2(x, y), "幸运 %s   回血 %s/s   回蓝 %s/s" % [
		_sheet_num(stats, "luck", 2), _sheet_num(stats, "hp_regen", 1),
		_sheet_num(stats, "mp_regen", 1)], 13, UiStyle.TEXT)

func _draw_player_passives(r: Rect2) -> void:
	# ---- 中栏:被动(按来源分组) ----
	var px := r.position.x + 320
	var py := r.position.y + 50
	var passive_rows: Array = _sheet.get("passives", [])
	var talent_points := int(_sheet.get("talent_points", 0))
	_text(Vector2(px, py), "技能书 · 被动(%d)" % passive_rows.size(), 15, UiStyle.GOLD)
	py += 20
	_text(Vector2(px, py), "天赋点 %d · 已花 %d · 上限 %d 级 · 左键升级" % [
		talent_points, int(_sheet.get("talent_spent", 0)), int(_sheet.get("skill_max_level", 3))],
		12, UiStyle.TEXT_DIM)
	py += 20
	var groups := [["race", "种族自带"], ["class", "职业自带"], ["talent", "自选天赋"]]
	var any := false
	for group in groups:
		var rows: Array = []
		for row in passive_rows:
			if str(row.get("origin", "")) == str(group[0]):
				rows.append(row)
		if rows.is_empty():
			continue
		any = true
		_text(Vector2(px, py), str(group[1]), 13, Color(0.95, 0.78, 0.42, 0.85))
		py += 18
		for row in rows:
			var handle := int(row.get("handle", 0))
			var lv := int(row.get("level", 1))
			var mx := int(row.get("max_level", 3))
			_text(Vector2(px + 8, py), "· %s  Lv%d/%d" % [
				GameText.any_skill_name(bridge, handle), lv, mx], 13, UiStyle.TEXT)
			_focus_hits.append({"kind": "skill", "rect": Rect2(px + 4, py - 13, 280, 17), "skill": handle})
			py += 17
			var desc := str(row.get("description", ""))
			if desc != "":
				py += _multiline(Vector2(px + 16, py), desc, 12, UiStyle.TEXT_DIM, 270.0) + 4
	if not any:
		_text(Vector2(px + 8, py), "(无)", 13, UiStyle.TEXT_DIM)

func _draw_player_skills(r: Rect2) -> void:
	# ---- 右栏:主动技能书(只有 Q/E 两槽) ----
	var sx := r.position.x + 640
	var sy := r.position.y + 50
	var skills: Array = _sheet.get("skills", [])
	_text(Vector2(sx, sy), "主动技能(%d) · 左键升级 / 右键入槽" % skills.size(), 15, UiStyle.GOLD)
	sy += 22
	var slots: Array = _sheet.get("active_slots", [0, 0])
	_text(Vector2(sx, sy), "Q: %s    E: %s" % [
		GameText.any_skill_name(bridge, int(slots[0])) if int(slots[0]) > 0 else "空",
		GameText.any_skill_name(bridge, int(slots[1])) if int(slots[1]) > 0 else "空"],
		12, UiStyle.TEXT_DIM)
	sy += 20
	if skills.is_empty():
		_text(Vector2(sx + 8, sy), "(无)", 13, UiStyle.TEXT_DIM)
	for row in skills:
		var handle := int(row.get("handle", 0))
		var lv := int(row.get("level", 1))
		var mx := int(row.get("max_level", 1))
		var mark := "★" if bool(row.get("equipped", false)) else "·"
		_text(Vector2(sx, sy), "%s %s  Lv%d/%d" % [
			mark, GameText.any_skill_name(bridge, handle), lv, mx], 13, UiStyle.TEXT)
		_focus_hits.append({"kind": "skill_active", "rect": Rect2(sx - 4, sy - 13, 250, 17), "skill": handle})
		sy += 18
		var cd := String.num(float(int(row.get("cooldown_ticks", 0))) / 30.0, 1)
		var mp := String.num(float(int(row.get("mana_cost_raw", 0))) / 65536.0, 1)
		var desc := str(row.get("description", ""))
		_text(Vector2(sx + 16, sy), "冷却 %s 秒 · 蓝耗 %s" % [cd, mp], 12, UiStyle.TEXT_DIM)
		sy += 17
		if desc != "":
			sy += _multiline(Vector2(sx + 16, sy), desc, 12, UiStyle.TEXT_DIM, 240.0) + 4
	# 洗点按钮
	var respec := int(_sheet.get("respec_cost", 0))
	var label := "金币洗点(%d 金币)" % respec if respec > 0 else "无需洗点"
	_text(Vector2(sx, sy + 8), label, 13, UiStyle.GOLD if respec > 0 else UiStyle.TEXT_DIM)
	_focus_hits.append({"kind": "respec", "rect": Rect2(sx - 4, sy - 6, 220, 22), "cost": respec})

## 天赋三选一弹窗(升级时模态;选择或跳过)。
func _draw_talent_draft(vp: Vector2) -> void:
	if not draft_pending():
		return
	var choices: Array = _draft.get("choices", [])
	var r := Rect2(vp.x * 0.5 - 300, vp.y * 0.5 - 170, 600, 340)
	_panel(r)
	_text(Vector2(r.position.x + 24, r.position.y + 26), "天赋三选一 · 第 %d 级" % int(_draft.get("pending", 0)),
		20, UiStyle.GOLD)
	_text(Vector2(r.position.x + 24, r.position.y + 52), "选择一项免费获得 1 级,或跳过换 1 天赋点。",
		13, UiStyle.TEXT_DIM)
	var y := r.position.y + 78
	for i in range(choices.size()):
		var row: Dictionary = choices[i]
		var rect := Rect2(r.position.x + 20, y - 16, r.size.x - 40, 62)
		_text(Vector2(rect.position.x + 8, rect.position.y + 16), "%d. %s" % [
			i + 1, GameText.any_skill_name(bridge, int(row.get("handle", 0)))], 15, UiStyle.TEXT)
		_multiline(Vector2(rect.position.x + 24, rect.position.y + 36),
			str(row.get("description", "")), 12, UiStyle.TEXT_DIM, rect.size.x - 40)
		_focus_hits.append({"kind": "draft_choice", "rect": rect, "index": i})
		y += 70
	var skip := Rect2(r.position.x + r.size.x - 170, r.position.y + r.size.y - 48, 140, 28)
	_text(Vector2(skip.position.x + 10, skip.position.y + 19), "跳过(+1 点)", 14, UiStyle.GOLD)
	_focus_hits.append({"kind": "draft_skip", "rect": skip})
