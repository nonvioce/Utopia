extends Node2D
## 飘字/特效(07 §7.4):C3 事件驱动,程序绘制,零额外素材。

var bridge
var _font: Font
var _texts: Array = []
var _sparks: Array = []
var _rng := RandomNumberGenerator.new()
var _world_version := -1


func initialize(b) -> void:
	bridge = b
	process_priority = 20
	z_index = 20
	_font = UiStyle.create_font()
	_rng.seed = 20261023


func _clear() -> void:
	_texts.clear()
	_sparks.clear()
	queue_redraw()


func _process(delta: float) -> void:
	if bridge == null or not bridge.is_ready() or _font == null:
		return
	var version: int = bridge.get_world_version()
	if version != _world_version:
		_world_version = version
		_clear()
	_consume_events()

	for i in range(_texts.size() - 1, -1, -1):
		var t: Dictionary = _texts[i]
		t["life"] = float(t["life"]) - delta
		if float(t["life"]) <= 0.0:
			_texts.remove_at(i)
			continue
		t["pos"] = Vector2(t["pos"]) + Vector2(t["velocity"]) * delta
	for i in range(_sparks.size() - 1, -1, -1):
		var s: Dictionary = _sparks[i]
		s["life"] = float(s["life"]) - delta
		if float(s["life"]) <= 0.0:
			_sparks.remove_at(i)
	queue_redraw()


func _consume_events() -> void:
	var parsed := EventFeed.events(bridge)
	if parsed.is_empty():
		return
	for ev in parsed:
		var kind := int(ev.get("k", -1))
		match kind:
			EventKind.HIT:
				var p := PresentationMath.cell_center(Vector2i(int(ev["x"]), int(ev["y"]))) + Vector2(0, -14)
				var crit := bool(ev.get("c", false))
				_add_text(p, str(int(ev.get("v", 0))), UiStyle.WARN if crit else Color.WHITE, 20 if crit else 16)
				_add_spark(p, Color(1.0, 0.6, 0.2) if crit else Color(1.0, 0.95, 0.8), 9.0)
			EventKind.SKILL_CAST:
				_add_spark(PresentationMath.cell_center(Vector2i(int(ev["x"]), int(ev["y"]))),
					Color(1.0, 0.5, 0.15), 16.0)
			EventKind.PROJECTILE_HIT:
				_add_spark(PresentationMath.cell_center(Vector2i(int(ev["x"]), int(ev["y"]))),
					Color(1.0, 0.62, 0.2), 14.0)
			EventKind.DEATH:
				_add_spark(PresentationMath.cell_center(Vector2i(int(ev["x"]), int(ev["y"]))),
					Color(0.7, 0.7, 0.75), 18.0)
			EventKind.GATHERED:
				_add_spark(PresentationMath.cell_center(Vector2i(int(ev["x"]), int(ev["y"]))),
					Color(0.5, 0.95, 0.5), 12.0)
			EventKind.ITEM_TRANSFERRED:
				var target := int(ev.get("t", 0))
				var qty := int(ev.get("q", 0))
				var reason := int(ev.get("e", -1))
				if target != bridge.get_player_id() or qty <= 0:
					continue
				if not (reason in [EventKind.TRANSFER_PICKUP, EventKind.TRANSFER_GATHER,
						EventKind.TRANSFER_REWARD, EventKind.TRANSFER_CRAFT, EventKind.TRANSFER_TRADE]):
					continue
				var item_name := GameText.item_name(bridge, int(ev.get("i", 0)))
				var item_cell: Vector2i = bridge.get_player_cell()
				var item_pos := PresentationMath.cell_center(item_cell) + Vector2(0, -28.0 - (_texts.size() % 5) * 14.0)
				_add_text(item_pos, "+%d %s" % [qty, item_name], UiStyle.GOLD, 15)
			EventKind.LEVEL_UP:
				var lvl_cell: Vector2i = bridge.get_player_cell()
				var lvl_pos := PresentationMath.cell_center(lvl_cell) + Vector2(0, -44)
				_add_text(lvl_pos, "升级！Lv.%d" % int(ev.get("v", 0)), Color(0.55, 1.0, 0.75), 20)
				_add_spark(lvl_pos, Color(0.6, 1.0, 0.8), 22.0)


func _add_text(pos: Vector2, text: String, color: Color, size: int) -> void:
	if _texts.size() >= 200:
		_texts.remove_at(0)
	_texts.append({
		"pos": pos,
		"velocity": Vector2(_rng.randf_range(-5.0, 5.0), -26.0),
		"text": text, "color": color, "life": 0.9, "max_life": 0.9, "size": size,
	})


func _add_spark(pos: Vector2, color: Color, radius: float) -> void:
	if _sparks.size() >= 200:
		_sparks.remove_at(0)
	_sparks.append({"pos": pos, "color": color, "life": 0.35, "max_life": 0.35, "radius": radius})


func _draw() -> void:
	if _font == null:
		return
	for spark in _sparks:
		var s: Dictionary = spark
		var t := 1.0 - float(s["life"]) / float(s["max_life"])
		var r := float(s["radius"]) * (0.35 + t * 1.2)
		var a := maxf(0.0, float(s["life"]) / float(s["max_life"]))
		var c: Color = s["color"]
		c.a = a * 0.9
		draw_arc(s["pos"], r, 0.0, TAU, 18, c, 2.0)
		for k in range(4):
			var ang := k * PI * 0.5 + t
			var d := Vector2(cos(ang), sin(ang))
			draw_line(s["pos"] + d * r * 0.4, s["pos"] + d * r * 1.05, c, 1.5)

	for text in _texts:
		var t: Dictionary = text
		var a := minf(1.0, float(t["life"]) / (float(t["max_life"]) * 0.35))
		var color: Color = t["color"]
		color.a = a
		var pos: Vector2 = t["pos"]
		var text_str: String = t["text"]
		var size: int = int(t["size"])
		draw_string(_font, pos + Vector2(-40, 1.5), text_str, HORIZONTAL_ALIGNMENT_CENTER, 80, size,
			Color(0, 0, 0, a * 0.8))
		draw_string(_font, pos + Vector2(-40, 0), text_str, HORIZONTAL_ALIGNMENT_CENTER, 80, size, color)
