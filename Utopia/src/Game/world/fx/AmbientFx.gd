extends Node2D
## 节气环境粒子:春花瓣/蝴蝶、夏夜萤火虫、秋落叶、晴天浮尘。
## 世界锚定在玩家周围,少量屏幕补充;只表现,不影响模拟。

const COUNT := 80
const RADIUS_CELLS := 13

var bridge = null
var stage = null
var _kind := -1
var _items: Array = []
var _rng := RandomNumberGenerator.new()
var _spawn_timer := 0.0


func setup(b, s) -> void:
	bridge = b
	stage = s
	_rng.seed = 20261113
	z_index = 15
	set_process(true)


func _process(delta: float) -> void:
	if bridge == null or not bridge.is_ready() or stage == null:
		return
	var kind := _pick_kind()
	if kind != _kind:
		_kind = kind
		_items.clear()
		_spawn_timer = 0.0
	if _kind < 0:
		return
	_spawn_timer -= delta
	if _spawn_timer <= 0.0:
		_spawn_timer = 0.12
		_spawn_batch()
	for i in range(_items.size() - 1, -1, -1):
		var p: Dictionary = _items[i]
		p["life"] = float(p["life"]) - delta
		if float(p["life"]) <= 0.0:
			_items.remove_at(i)
			continue
		p["pos"] = Vector2(p["pos"]) + Vector2(p["vel"]) * delta
		p["vel"] = Vector2(p["vel"]) + Vector2(0.0, float(p["gravity"]) * delta)
		p["t"] = float(p["t"]) + delta
	queue_redraw()


func _pick_kind() -> int:
	var season: int = int(bridge.get_season())
	var ph: int = stage.phase()
	if season == 0:
		return 0  # 花瓣/蝴蝶
	if season == 1:
		return 1 if ph == 3 else 3  # 夏夜萤火虫 / 白天浮尘
	if season == 2:
		return 2  # 落叶
	return -1


func _spawn_batch() -> void:
	if _items.size() >= COUNT:
		return
	var center: Vector2i = bridge.get_player_cell()
	var n := 2 if _kind != 1 else 1
	for k in range(n):
		if _items.size() >= COUNT:
			return
		var cx := center.x + _rng.randi_range(-RADIUS_CELLS, RADIUS_CELLS)
		var cy := center.y + _rng.randi_range(-RADIUS_CELLS, RADIUS_CELLS)
		var pos := Vector2(cx * 16 + _rng.randf_range(0.0, 16.0), cy * 16 + _rng.randf_range(0.0, 16.0))
		var color := Color(1, 1, 1)
		var vel := Vector2.ZERO
		var gravity := 0.0
		var life := 6.0
		match _kind:
			0:
				color = Color(1.0, 0.72, 0.82, 0.85)
				vel = Vector2(_rng.randf_range(-10.0, 10.0), _rng.randf_range(8.0, 18.0))
				gravity = 1.5
				life = _rng.randf_range(4.0, 8.0)
			1:
				color = Color(0.85, 1.0, 0.45, 0.95)
				vel = Vector2(_rng.randf_range(-6.0, 6.0), _rng.randf_range(-4.0, 4.0))
				gravity = 0.0
				life = _rng.randf_range(5.0, 10.0)
			2:
				color = Color(0.95, 0.58, 0.22, 0.9)
				vel = Vector2(_rng.randf_range(-18.0, -4.0), _rng.randf_range(10.0, 22.0))
				gravity = 2.0
				life = _rng.randf_range(4.0, 7.0)
			3:
				color = Color(1.0, 0.96, 0.82, 0.35)
				vel = Vector2(_rng.randf_range(-8.0, 8.0), _rng.randf_range(-4.0, 4.0))
				gravity = 0.0
				life = _rng.randf_range(3.0, 6.0)
		_items.append({"pos": pos, "vel": vel, "gravity": gravity, "color": color,
			"life": life, "max": life, "t": _rng.randf_range(0.0, 6.28)})


func _draw() -> void:
	for p in _items:
		var t: float = float(p["t"])
		var a := clampf(float(p["life"]) / float(p["max"]), 0.0, 1.0)
		var c: Color = p["color"]
		c.a *= a
		var pos: Vector2 = p["pos"]
		match _kind:
			1:
				var pulse := 0.55 + 0.45 * sin(t * 3.0)
				c.a *= pulse
				draw_circle(pos, 1.6, c)
				draw_circle(pos, 3.2, Color(c.r, c.g, c.b, c.a * 0.25))
			_:
				var w := 2.4 if _kind == 0 else 2.8
				draw_rect(Rect2(pos, Vector2(w, 1.2)), c)
