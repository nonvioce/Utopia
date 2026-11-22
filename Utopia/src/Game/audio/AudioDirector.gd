extends Node
## 事件驱动音频(07 §7.8):C3 → 音效;同帧同类型合并,并发上限 6;背景乐独立。
## 只有玩家参与的战斗/采集/物品事件发声;远处怪物/NPC 互相攻击与农民劳作不再全屏播放。

const VOICES := 6

var bridge
var _players: Array = []
var _music: AudioStreamPlayer
var _voice := 0
var _streams := {}
var _played_this_frame := {}
var _last_play_ms := {}
var _world_version := -1
var _chop_items: Dictionary = {}
var _mine_items: Dictionary = {}


func initialize(b) -> void:
	bridge = b
	process_priority = 15
	for i in range(VOICES):
		var player := AudioStreamPlayer.new()
		player.volume_db = -10.0
		add_child(player)
		_players.append(player)
	for sound in ["slash", "hit", "chop", "mine", "fireball", "coin", "pickup", "heal", "levelup", "gameover", "eat", "drink"]:
		_streams[sound] = AssetManager.audio_stream(AssetKeys.audio(sound))
	# 采集音效分流:Ninja Adventure 补充的砍伐/采矿音效(其余仍用 pickup)
	for item in ["item:wood", "item:birch_bark", "item:resin", "item:pinecone", "item:acorn"]:
		var chop_id := int(bridge.item_id(item))
		if chop_id > 0:
			_chop_items[chop_id] = true
	for item in ["item:stone_ore", "item:flint", "item:clay", "item:coal", "item:copper_ore",
			"item:iron_ore", "item:gold_ore", "item:crystal", "item:amber", "item:emerald",
			"item:ruby", "item:amethyst"]:
		var mine_id := int(bridge.item_id(item))
		if mine_id > 0:
			_mine_items[mine_id] = true
	var theme: AudioStream = AssetManager.audio_stream(AssetKeys.audio("theme"))
	if theme is AudioStreamOggVorbis:
		theme.loop = true
	_music = AudioStreamPlayer.new()
	_music.stream = theme
	_music.volume_db = -16.0
	add_child(_music)
	_music.play()


func _process(_delta: float) -> void:
	if bridge == null or not bridge.is_ready():
		return
	var version: int = bridge.get_world_version()
	if version != _world_version:
		_world_version = version
		_played_this_frame.clear()
		_last_play_ms.clear()

	_played_this_frame.clear()
	var player := int(bridge.get_player_id())
	var parsed := EventFeed.events(bridge)
	if not parsed.is_empty():
		for ev in parsed:
			var kind := int(ev.get("k", -1))
			var source := int(ev.get("s", 0))
			var target := int(ev.get("t", 0))
			match kind:
				EventKind.HIT:
					# 只有玩家参与的攻击才发声;怪物/NPC 互殴不再持续播放命中音。
					if source != player and target != player:
						continue
					var crit := bool(ev.get("c", false))
					_play_once("hit", _streams.get("hit"), -8.0, 60)
					if crit:
						_play_once("crit", _streams.get("slash"), -8.0, 120)
				EventKind.SKILL_CAST:
					if source != player:
						continue
					_play_once("fireball", _streams.get("fireball"), -10.0, 80)
				EventKind.PROJECTILE_HIT:
					if source != player and target != player:
						continue
					_play_once("projhit", _streams.get("hit"), -12.0, 80)
				EventKind.ITEM_TRANSFERRED:
					if target != player:
						continue
					var reason := int(ev.get("e", -1))
					# 买卖/合成/奖励用金币音;地面/采集自动拾取降为很轻的拾取音。
					if reason == EventKind.TRANSFER_TRADE or reason == EventKind.TRANSFER_CRAFT \
							or reason == EventKind.TRANSFER_REWARD:
						_play_once("coin", _streams.get("coin"), -12.0, 120)
					elif reason == EventKind.TRANSFER_PICKUP:
						_play_once("pickup_auto", _streams.get("pickup"), -22.0, 280)
				EventKind.GATHERED:
					# 只播玩家自己的采集;NPC 农民收获不再出声。
					if source != player:
						continue
					var gathered_item := int(ev.get("i", 0))
					if _mine_items.has(gathered_item):
						_play_once("gather", _streams.get("mine"), -12.0, 120)
					elif _chop_items.has(gathered_item):
						_play_once("gather", _streams.get("chop"), -12.0, 120)
					else:
						_play_once("gather", _streams.get("pickup"), -14.0, 120)
				EventKind.LEVEL_UP:
					if source != player and target != player:
						continue
					_play_once("levelup", _streams.get("levelup"), -8.0, 200)
				EventKind.DEATH:
					if target == player:
						_play_once("gameover", _streams.get("gameover"), -8.0, 500)
				EventKind.ACHIEVEMENT_UNLOCKED:
					if target == player:
						# 成就专属:升级音升调 + 金币音高音点缀。
						_play_once("achievement", _streams.get("levelup"), -4.0, 0, 1.25)
						_play_once("achievement_coin", _streams.get("coin"), -9.0, 0, 1.15)

	if not bridge.is_player_alive():
		if _music.playing:
			_music.stop()
	elif not _music.playing:
		_music.play()


## 消耗品使用成功音(kind: 0=进食 1=饮水);走现有 _players 通道,不新建音轨。
func play_consume(kind: int) -> void:
	if kind == 0:
		_play_once("eat_at", _streams.get("eat"), -10.0, 80)
	elif kind == 1:
		_play_once("drink_at", _streams.get("drink"), -10.0, 80)


## 场景内 AudioDirector(不建单例):从表现层节点沿祖先链找持有 audio 的 MainCore。
static func find(node: Node) -> Node:
	var n := node
	while n != null:
		var held = n.get("audio")
		if held is Node:
			return held
		n = n.get_parent()
	return null


func _play_once(key: String, stream: AudioStream, volume_db: float = -10.0,
		min_interval_ms: int = 0, pitch: float = 1.0) -> void:
	if stream == null or _played_this_frame.has(key):
		return
	var now := Time.get_ticks_msec()
	if min_interval_ms > 0 and now - int(_last_play_ms.get(key, -100000)) < min_interval_ms:
		return
	_played_this_frame[key] = true
	_last_play_ms[key] = now
	_play(stream, volume_db, pitch)


func _play(stream: AudioStream, volume_db: float, pitch: float = 1.0) -> void:
	if stream == null:
		return
	var player: AudioStreamPlayer = _players[_voice]
	_voice = (_voice + 1) % VOICES
	player.stop()
	player.stream = stream
	player.volume_db = volume_db
	player.pitch_scale = pitch
	player.play()
