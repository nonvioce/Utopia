extends RefCounted
## 消耗品使用(表现层接线):use_item 是 C1 命令,下一 tick 才结算。
## 这里在调用后比对背包件数,只有真的扣掉 1 件才播放进食/饮水音(失败静默)。

const TAG_EDIBLE := 1
const TAG_DRINKABLE := 2

const AUDIO_DIRECTOR := preload("res://src/Game/audio/AudioDirector.gd")


## 使用消耗品:成功后按物品标签播放进食(0)/饮水(1);药/知识书等不播。
static func use(bridge, node: Node, item: int) -> void:
	var kind := audio_kind(bridge, item)
	var before := count_item(bridge, item)
	bridge.use_item(item)
	if kind < 0:
		return
	# 30Hz 模拟:100ms 必然跨过至少一个 tick(命令在 tick 起始统一消费)。
	await node.get_tree().create_timer(0.1).timeout
	if count_item(bridge, item) >= before:
		return
	var audio := AUDIO_DIRECTOR.find(node)
	if audio != null:
		audio.play_consume(kind)


## 物品标签 → 0=食物 / 1=饮水 / -1=不放进食饮水音。
static func audio_kind(bridge, item: int) -> int:
	var info = JSON.parse_string(bridge.get_item_json(item))
	if not (info is Dictionary):
		return -1
	var tags := int(info.get("tags", 0))
	if (tags & TAG_EDIBLE) != 0:
		return 0
	if (tags & TAG_DRINKABLE) != 0:
		return 1
	return -1


## 玩家背包里某物品的总件数(消耗成功 = 调用后比调用前少)。
static func count_item(bridge, item: int) -> int:
	var stacks = JSON.parse_string(bridge.get_inventory_json(bridge.get_player_id()))
	if not (stacks is Array):
		return 0
	var total := 0
	for s in stacks:
		if int(s["item"]) == item:
			total += int(s["count"])
	return total
