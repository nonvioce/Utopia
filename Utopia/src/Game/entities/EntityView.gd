extends Node2D
## 单个实体视图:精灵 + 血条 + 受击/攻击/死亡表现(与 M1 C# EntityView 对齐)。

const MUTATION_TINT := preload("res://src/Game/shared/MutationTint.gd")
const APPEARANCE_TINT := preload("res://src/Game/shared/AppearanceTint.gd")

var _sprite: Sprite2D
var _base_self_modulate := Color.WHITE
var _mutation_tint := Color.WHITE
var _appearance_tint := Color.WHITE
var _is_player := false
var _npc_role := 0
var _tamed := false
var _sprite_offset_y := -2.0
var _anim_clock := 0.0
var _move_hold := 0.0
var _attack_timer := 0.0
var _flash_timer := 0.0
var _linger_timer := 0.0
var _death_timer := 0.0
var _dying := false
var _lingering := false
var _last_stat_hash := 0
var _hp_pct := 1.0
var _dir8 := 4
var _moving := false


func setup(is_player: bool, sheet: Texture2D, stat_hash: int, tamed: bool,
		npc_role: int = 0, material: Material = null) -> void:
	_is_player = is_player
	_npc_role = npc_role
	_tamed = tamed
	_sprite_offset_y = -10.0 if (is_player or npc_role != 0) else -2.0
	_last_stat_hash = stat_hash
	_sprite = Sprite2D.new()
	_sprite.texture = sheet
	_sprite.hframes = 6
	_sprite.vframes = 13
	_sprite.centered = true
	_sprite.texture_filter = CanvasItem.TEXTURE_FILTER_NEAREST
	if material != null:
		_sprite.material = material
	_sprite.position = Vector2(0, _sprite_offset_y)
	if _npc_role != 0:
		# NPC 与玩家同素材:用轻色调区分(商人暖、守卫冷、农民绿)
		match _npc_role:
			1: _sprite.self_modulate = Color(0.85, 1.0, 0.82)
			2: _sprite.self_modulate = Color(1.0, 0.9, 0.7)
			3: _sprite.self_modulate = Color(0.8, 0.9, 1.0)
			_: _sprite.self_modulate = Color(0.9, 0.95, 1.0)
	# B5-d:阵营底色先记下,变异色在其上相乘;受击闪红/死亡淡出走 modulate,不受影响。
	_base_self_modulate = _sprite.self_modulate
	_apply_tints()
	add_child(_sprite)
	z_index = 0


## 染色因子由 MutationTint.compose 得出(B5-d);WHITE = 保持原观感。
func set_mutation_tint(tint: Color) -> void:
	if tint == _mutation_tint:
		return
	_mutation_tint = tint
	_apply_tints()


## 外观预设乘色(B6-a);只乘在阵营底色 + 变异色之上,不碰 modulate 的受击/淡出。
func set_appearance_tint(tint: Color) -> void:
	if tint == _appearance_tint:
		return
	_appearance_tint = tint
	_apply_tints()


func _apply_tints() -> void:
	var color: Color = MUTATION_TINT.apply_color(_base_self_modulate, _mutation_tint)
	_sprite.self_modulate = APPEARANCE_TINT.apply_color(color, _appearance_tint)


func play_attack() -> void:
	_attack_timer = 0.42


func flash() -> void:
	_flash_timer = 0.12


func play_death() -> void:
	_dying = true
	_death_timer = 0.0


func begin_linger(dt: float) -> void:
	if not _lingering:
		_lingering = true
		_dying = true
		_death_timer = 0.0
		_linger_timer = 1.1
	else:
		_linger_timer -= dt
	_death_timer += dt
	_sprite.frame = 9 * 6 + mini(3, int(_death_timer * 8.0))
	var alpha := 1.0 if _death_timer < 0.5 else maxf(0.0, 1.0 - (_death_timer - 0.5) * 1.8)
	modulate = Color(1, 1, 1, alpha)
	visible = alpha > 0.02


func linger_done() -> bool:
	return _lingering and _linger_timer <= 0.0


func sync(dt: float, world_pos: Vector2, dir8: int, moved: bool, hp_pct: float,
		stat_hash: int, is_player: bool, tamed: bool) -> void:
	position = world_pos
	_dir8 = dir8
	_hp_pct = hp_pct
	_last_stat_hash = stat_hash
	_tamed = tamed
	_anim_clock += dt
	if moved:
		_move_hold = 0.22
	elif _move_hold > 0.0:
		_move_hold -= dt
	_moving = _move_hold > 0.0
	if _attack_timer > 0.0:
		_attack_timer -= dt
	if _flash_timer > 0.0:
		_flash_timer -= dt
	if _dying:
		_death_timer += dt

	var row_group := PresentationMath.facing_row_group(_dir8)
	var row: int
	var frame: int
	if _dying:
		row = 9
		frame = mini(3, int(_death_timer * 8.0))
	elif _attack_timer > 0.0:
		row = 6 + row_group
		frame = mini(5, int((0.42 - _attack_timer) * 16.0))
	elif _moving:
		row = 3 + row_group
		frame = int(_anim_clock * 9.0) % 6
	else:
		row = row_group
		frame = int(_anim_clock * 3.0) % 4
	_sprite.frame = row * 6 + frame
	_sprite.flip_h = PresentationMath.facing_flip(_dir8)
	_sprite.modulate = Color(1.7, 1.3, 1.3) if _flash_timer > 0.0 else Color.WHITE

	if _lingering and _death_timer > 0.6:
		modulate = Color(1, 1, 1, maxf(0.0, 1.0 - (_death_timer - 0.6) * 1.6))
	elif not _dying:
		modulate = Color.WHITE
	queue_redraw()
	visible = true
	if not is_player and _dying and _death_timer > 1.4:
		visible = false


func _draw() -> void:
	if _is_player:
		return
	var bar_y := _sprite_offset_y - 22.0
	var width := 22.0
	var height := 3.0
	draw_rect(Rect2(-width * 0.5, bar_y, width, height), Color(0.08, 0.06, 0.1, 0.9))
	draw_rect(Rect2(-width * 0.5 + 1.0, bar_y + 1.0, (width - 2.0) * _hp_pct, height - 2.0),
		Color(0.85, 0.2, 0.22))
	if _tamed:
		var ty := _sprite_offset_y - 30.0
		draw_colored_polygon(PackedVector2Array([
			Vector2(0, ty), Vector2(4, ty + 4), Vector2(0, ty + 8), Vector2(-4, ty + 4),
		]), Color(0.45, 0.9, 0.45))
	elif _npc_role != 0:
		var ny := _sprite_offset_y - 30.0
		var tint := Color(0.75, 0.9, 1.0) if _npc_role == 3 else Color(0.95, 0.85, 0.55)
		draw_colored_polygon(PackedVector2Array([
			Vector2(0, ny), Vector2(3.5, ny + 3.5), Vector2(0, ny + 7), Vector2(-3.5, ny + 3.5),
		]), tint)
