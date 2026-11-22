extends Node2D
## 实体视图(07 §7.1):C2 快照双缓冲插值 + C3 事件动画。

const ENTITY_VIEW := preload("res://src/Game/entities/EntityView.gd")
const MUTATION_TINT := preload("res://src/Game/shared/MutationTint.gd")
const APPEARANCE_TINT := preload("res://src/Game/shared/AppearanceTint.gd")
const NORMAL_ATLAS := preload("res://src/Game/assets/NormalAtlas.gd")
const SPRITE_LIGHT_SHADER := preload("res://shaders/decor.gdshader")

var bridge
var _player_sheet: Texture2D
var _goblin_sheet: Texture2D
var _goblin_race := 0
var _views: Dictionary = {}
var _sprite_materials: Dictionary = {}
var _world_version := -1
var _mutation_tint := Color.WHITE
var _mutation_poll := 0.0
var _appearance_preset := -1
var _appearance_tint := Color.WHITE


func initialize(b) -> void:
	bridge = b
	process_priority = 0
	y_sort_enabled = true
	_player_sheet = AssetManager.texture(AssetKeys.entity("swordman"))
	_goblin_sheet = AssetManager.texture(AssetKeys.entity("goblin"))
	_goblin_race = int(bridge.race_id("race:goblin"))


func _clear_all() -> void:
	for view in _views.values():
		view.queue_free()
	_views.clear()
	_mutation_tint = Color.WHITE
	_mutation_poll = 0.0
	_appearance_preset = -1
	_appearance_tint = Color.WHITE


## 变异染色低频轮询(与 HUD 的 0.3s 同频);换档后 _clear_all 会立即重取。
func _poll_mutation_tint(delta: float) -> void:
	_mutation_poll -= delta
	if _mutation_poll > 0.0:
		return
	_mutation_poll = 0.3
	_mutation_tint = MUTATION_TINT.from_json(bridge.get_player_mutations_json())


## 外观预设变化才重算乘色因子(B6-a);存档读回时 _clear_all 会把缓存重置。
func _poll_appearance_tint() -> void:
	var preset: int = bridge.get_player_appearance()
	if preset == _appearance_preset:
		return
	_appearance_preset = preset
	_appearance_tint = APPEARANCE_TINT.tint_of(preset)


func _process(delta: float) -> void:
	if bridge == null or not bridge.is_ready():
		return
	var version: int = bridge.get_world_version()
	if version != _world_version:
		_world_version = version
		_clear_all()

	_consume_events()
	_poll_mutation_tint(delta)
	_poll_appearance_tint()

	var snap: Dictionary = bridge.get_snapshot()
	var count := int(snap["count"])
	var cur_ids: PackedInt32Array = snap["cur_ids"]
	var cur_pos: PackedInt32Array = snap["cur_pos"]
	var cur_hpmp: PackedInt32Array = snap["cur_hpmp"]
	var cur_stat: PackedInt32Array = snap["cur_stat_hash"]
	var cur_flags: PackedInt32Array = snap["cur_flags"]
	var prev_ids: PackedInt32Array = snap["prev_ids"]
	var prev_pos: PackedInt32Array = snap["prev_pos"]
	var alpha := float(snap["alpha"])
	var player_id: int = bridge.get_player_id()

	var prev_index := {}
	for i in range(prev_ids.size()):
		prev_index[prev_ids[i]] = i

	var present := {}
	for i in range(count):
		var id := cur_ids[i]
		if id == 0:
			continue
		present[id] = true
		var pi: int = prev_index.get(id, i)
		var px: int
		var py: int
		if pi * 2 + 1 < prev_pos.size():
			px = prev_pos[pi * 2]
			py = prev_pos[pi * 2 + 1]
		else:
			px = cur_pos[i * 2]
			py = cur_pos[i * 2 + 1]
		var cx := cur_pos[i * 2]
		var cy := cur_pos[i * 2 + 1]
		var hp_pct := 1.0
		if bridge.is_entity_alive(id):
			var max_hp: int = bridge.get_entity_max_hp_raw(id)
			if max_hp > 0:
				hp_pct = clampf(float(cur_hpmp[i * 2]) / float(max_hp), 0.0, 1.0)
		var tamed: bool = bridge.is_tamed(id)
		var is_player := id == player_id
		var npc_role: int = bridge.get_npc_role(id)
		# 玩家按种族/开档外观选贴图;NPC 保持人形,怪物用哥布林图。
		var human_sheet: bool = (is_player and bridge.get_entity_race(id) != _goblin_race) \
			or (not is_player and npc_role != 0)
		var sheet: Texture2D = null
		if is_player:
			var skin := int(bridge.get_entity_sprite(id))
			if skin > 0:
				sheet = PlayerSpriteCatalog.texture(skin)
		if sheet == null:
			sheet = _player_sheet if human_sheet else _goblin_sheet
		if not _views.has(id):
			var view := ENTITY_VIEW.new()
			add_child(view)
			view.setup(is_player, sheet, cur_stat[i], tamed, npc_role, _sprite_material(sheet))
			_views[id] = view
		var facing := cur_flags[i] & 7
		var pos := PresentationMath.interpolate_entity(px, py, cx, cy, alpha)
		_views[id].sync(delta, pos, facing, px != cx or py != cy, hp_pct,
			cur_stat[i], is_player, tamed)
		_views[id].set_mutation_tint(_mutation_tint if is_player else Color.WHITE)
		_views[id].set_appearance_tint(_appearance_tint if is_player else Color.WHITE)

	_cull_stale_views(delta, present)


## 角色精灵法线(与装饰层共用图集法线 shader):按贴图路径缓存材质/法线图集。
## 帧尺寸从贴图尺寸 / (6×13) 推出(人形 48px、哥布林 32px);法线只算一次并写入
## user://normal_cache,后续启动直接读缓存。
func _sprite_material(sheet: Texture2D) -> Material:
	if sheet == null or bridge == null or not bridge.is_ready():
		return null
	var key: String = sheet.resource_path
	if key == "":
		key = "tex:%d" % sheet.get_instance_id()
	if _sprite_materials.has(key):
		return _sprite_materials[key]
	var mat: ShaderMaterial = null
	var img: Image = sheet.get_image()
	if img != null and img.get_width() > 0 and img.get_height() > 0:
		var tw: int = maxi(1, int(sheet.get_width() / 6))
		var th: int = maxi(1, int(sheet.get_height() / 13))
		var built: Dictionary = NORMAL_ATLAS.build(bridge, img, "default", key, tw, th, 0.8)
		var normal_tex: Texture2D = built.get("normal", null)
		if normal_tex != null:
			mat = ShaderMaterial.new()
			mat.shader = SPRITE_LIGHT_SHADER
			mat.set_shader_parameter("normal_atlas", normal_tex)
			mat.set_shader_parameter("normal_strength", 0.8)
	_sprite_materials[key] = mat
	return mat


## 离场视图:本帧快照里已消失的实体先播 linger,播完再回收。
func _cull_stale_views(delta: float, present: Dictionary) -> void:
	var stale: Array = []
	for id in _views.keys():
		if present.has(id):
			continue
		_views[id].begin_linger(delta)
		if _views[id].linger_done():
			stale.append(id)
	for id in stale:
		_views[id].queue_free()
		_views.erase(id)


func _consume_events() -> void:
	var parsed := EventFeed.events(bridge)
	if parsed.is_empty():
		return
	for ev in parsed:
		var kind := int(ev.get("k", -1))
		var source := int(ev.get("s", 0))
		var target := int(ev.get("t", 0))
		match kind:
			EventKind.HIT:
				if _views.has(source):
					_views[source].play_attack()
				if _views.has(target):
					_views[target].flash()
			EventKind.SKILL_CAST:
				if _views.has(source):
					_views[source].play_attack()
			EventKind.DEATH:
				if _views.has(target):
					_views[target].play_death()
