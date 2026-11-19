extends Node2D
## 篝火/火把烟雾与火星:读取 Lighting 已扫描到的光源格,按 0.12s 生成。
## 只表现,复用 Lighting 的 0.5s 扫描结果,不做额外全图查询。

const EMIT_INTERVAL := 0.12
const MAX_PUFFS := 90

var bridge = null
var lighting = null
var _puffs: Array = []
var _rng := RandomNumberGenerator.new()
var _emit := 0.0


func setup(b, l) -> void:
	bridge = b
	lighting = l
	_rng.seed = 20261114
	z_index = 12
	set_process(true)


func _process(delta: float) -> void:
	if bridge == null or lighting == null or not bridge.is_ready():
		return
	_emit -= delta
	if _emit <= 0.0:
		_emit = EMIT_INTERVAL
		_spawn_from_lights()
	for i in range(_puffs.size() - 1, -1, -1):
		var p: Dictionary = _puffs[i]
		p["life"] = float(p["life"]) - delta
		if float(p["life"]) <= 0.0:
			_puffs.remove_at(i)
			continue
		var pos: Vector2 = p["pos"]
		var vel: Vector2 = p["vel"]
		pos += vel * delta
		vel += Vector2(_rng.randf_range(-2.0, 2.0), -3.0) * delta
		p["pos"] = pos
		p["vel"] = vel
		p["radius"] = float(p["radius"]) + delta * 3.0
	queue_redraw()


func _spawn_from_lights() -> void:
	var sources: Array = lighting.light_sources()
	if sources.is_empty():
		return
	var pick: Dictionary = sources[_rng.randi_range(0, sources.size() - 1)]
	var cell: Vector2i = pick.get("cell", Vector2i.ZERO)
	var base := Vector2(cell.x * 16 + 8, cell.y * 16 + 4)
	if _puffs.size() < MAX_PUFFS:
		_puffs.append({"pos": base + Vector2(_rng.randf_range(-3.0, 3.0), 0.0),
			"vel": Vector2(_rng.randf_range(-4.0, 4.0), _rng.randf_range(-16.0, -8.0)),
			"radius": _rng.randf_range(1.0, 2.2), "life": _rng.randf_range(1.2, 2.4),
			"max": 2.4, "color": Color(0.55, 0.55, 0.58, 0.28)})
	if _rng.randf() < 0.45 and _puffs.size() < MAX_PUFFS:
		_puffs.append({"pos": base + Vector2(_rng.randf_range(-4.0, 4.0), -2.0),
			"vel": Vector2(_rng.randf_range(-8.0, 8.0), _rng.randf_range(-26.0, -14.0)),
			"radius": 0.8, "life": _rng.randf_range(0.6, 1.4), "max": 1.4,
			"color": Color(1.0, 0.55, 0.18, 0.9)})


func _draw() -> void:
	for p in _puffs:
		var a := clampf(float(p["life"]) / float(p["max"]), 0.0, 1.0)
		var c: Color = p["color"]
		c.a *= a
		draw_circle(p["pos"], float(p["radius"]), c)
