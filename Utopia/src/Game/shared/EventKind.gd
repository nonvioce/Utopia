class_name EventKind
## C3 表现事件种类(与 src/Bridge/SimHost.cs 常量一一对应)。

const HIT := 0
const DEATH := 1
const SPAWN := 2
const LEVEL_UP := 3
const SKILL_CAST := 4
const LOOT_DROPPED := 5
const ITEM_TRANSFERRED := 6
const GATHERED := 7
const TERRAIN_CHANGED := 8
const BLOCK_CHANGED := 9
const PHASE_CHANGED := 10
const PROJECTILE_HIT := 11
const NEED_CRITICAL := 12
const SEASON_CHANGED := 13
const WEATHER_CHANGED := 14
const TAMED := 15
const KNOWLEDGE_UNLOCKED := 16
const CRAFTED := 17
const EQUIPPED := 18
const CROP_PLANTED := 19
const CROP_GROWN := 20
const CROP_HARVESTED := 21
const CROP_PEST := 22
const CROP_CROSSED := 23
const EGG_LAID := 24
const EGG_HATCHED := 25
const QUEST_ACCEPTED := 26
const QUEST_PROGRESSED := 27
const QUEST_COMPLETED := 28
const REWARD_GRANTED := 29
const QUEST_BOARD_UPDATED := 30
const MORALITY_CHANGED := 31
const TRADE_COMPLETED := 32
const MACHINE_STATE := 33
const MACHINE_REMOVED := 34
const ITEM_THROUGH_PIPE := 35
const TASK_COMPLETED := 36
const NETWORK_CHANGED := 37
const MUTATION_CURED := 38
const FERTILIZED := 39
const PESTICIDE_APPLIED := 40
const ACHIEVEMENT_UNLOCKED := 41
const CROP_WITHERED := 42
const CROP_REGROWN := 43
const WORK_FAILED := 44

## B2b:WorkFailed 生产类别(与 SimCore.Infra.WorkTaskKinds 一一对应)
const WORK_TASK_GATHER := 1
const WORK_TASK_FARM := 2

## B2b:WorkFailed 失败原因(与 SimCore.Infra.WorkFailureReasons 一一对应)
const WORK_NO_TOOL := 1
const WORK_TOOL_TIER := 2
const WORK_TOOL_TYPE := 3
const WORK_PROFICIENCY := 4
const WORK_OUT_OF_REACH := 5
const WORK_UNREACHABLE := 6

const TRANSFER_PICKUP := 0
const TRANSFER_CONSUME := 1
const TRANSFER_DROP := 2
const TRANSFER_TRADE := 3
const TRANSFER_CRAFT := 4
const TRANSFER_REWARD := 5
const TRANSFER_GATHER := 6
const TRANSFER_MACHINE := 7
