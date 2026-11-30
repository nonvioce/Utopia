class_name GameText
## 临时本地化映射(与 M1 C# GameText 对齐);未收录回退 "物品 #句柄"。

static var _items: Dictionary = {}
static var _skills: Dictionary = {}
static var _races: Dictionary = {}
static var _classes: Dictionary = {}
static var _machines: Dictionary = {}
static var _passives: Dictionary = {}
static var _cache_bridge_id: int = 0

## 24 节气中文名(data/calendar/solar_terms.json 的 name_key → 中文)。
const TERM_NAMES := {
	"term.lichun": "立春", "term.yushui": "雨水", "term.jingzhe": "惊蛰",
	"term.chunfen": "春分", "term.qingming": "清明", "term.guyu": "谷雨",
	"term.lixia": "立夏", "term.xiaoman": "小满", "term.mangzhong": "芒种",
	"term.xiazhi": "夏至", "term.xiaoshu": "小暑", "term.dashu": "大暑",
	"term.liqiu": "立秋", "term.chushu": "处暑", "term.bailu": "白露",
	"term.qiufen": "秋分", "term.hanlu": "寒露", "term.shuangjiang": "霜降",
	"term.lidong": "立冬", "term.xiaoxue": "小雪", "term.daxue": "大雪",
	"term.dongzhi": "冬至", "term.xiaohan": "小寒", "term.dahan": "大寒",
}


static func term_name(key: String, index: int) -> String:
	return TERM_NAMES.get(key, "第%d节气" % (index + 1))


static func _ensure(bridge) -> void:
	if bridge == null:
		return
	var bid := int(bridge.get_instance_id())
	if bid == _cache_bridge_id and not _items.is_empty():
		return
	_cache_bridge_id = bid
	_items.clear()
	_skills.clear()
	_races.clear()
	_classes.clear()
	_machines.clear()
	_passives.clear()
	var items := {
		"item:berry": "浆果",
		"item:berry_seed": "浆果种子",
		"item:gold": "金币",
		"item:iron_ingot": "铁锭",
		"item:stone_ore": "石块",
		"item:stone_pickaxe": "石镐",
		"item:stone_axe": "石斧",
		"item:stone_shovel": "石铲",
		"item:iron_axe": "铁斧",
		"item:iron_shovel": "铁铲",
		"item:capture_net": "捕兽网",
		"item:wood": "木材",
		"item:fiber": "纤维",
		"item:iron_ore": "铁矿石",
		"item:wooden_sword": "木剑",
		"item:iron_sword": "铁剑",
		"item:iron_armor": "铁甲",
		"item:leather_armor": "皮甲",
		"item:forge_kit": "锻造工具",
		"item:book_smithing": "《锻造入门》",
		"item:book_herbalism": "《草药学》",
		"item:wood_floor": "木地板",
		"item:bridge_wood": "木桥",
		"item:bridge_stone": "石桥",
		"item:stone_block": "石砖",
		"item:campfire": "篝火",
		"item:bandage": "绷带",
		"item:spring_water": "泉水",
		"item:lucky_charm": "幸运护符",
		"item:herbal_salve": "草药膏",
	}
	for id in items:
		_items[bridge.item_id(id)] = items[id]
	# 新增采集内容的中文名由 tools/gen_gather_content.py 生成(旧条目保留在上表)
	var overlay = AssetManager.meta(AssetKeys.lang("items_zh"))
	if overlay is Dictionary:
		for id in overlay:
			var handle := int(bridge.item_id(str(id)))
			if handle > 0:
				_items[handle] = str(overlay[id])
	var skills := {
		# 生活主动(S 批新增;旧 9 主动已删除)
		"skill:qin_geng": "勤耕诀",
		"skill:cai_ji": "采撷术",
		"skill:shou_huo": "收获诀",
		"skill:xu_mu": "畜牧诀",
		"skill:qiao_shou": "巧手",
		"skill:shang_yi": "商意",
		"skill:man_gong": "慢工",
		# 基础战技(战斗内容批次重做前的引擎覆盖内容)
		"skill:pi_kan": "劈砍",
		"skill:hui_zhan": "回斩",
		"skill:xu_li": "蓄力斩",
		"skill:fei_shi": "飞石",
		"skill:bu_ke": "不渴",
		"skill:bu_e": "不饿",
		"skill:bu_bing": "不病",
		"skill:bu_leng": "不冷",
		"skill:bu_zhong_shu": "不中暑",
		# 方向熟练度载体(不再作为主动技能)
		"skill:gathering": "采集",
		"skill:farming": "耕作",
		"skill:herding": "畜牧",
		"skill:tinkering": "工匠",
		"skill:trading": "交易",
	}
	for id in skills:
		_skills[bridge.skill_id(id)] = skills[id]
	var races := {
		"race:human": "人类",
		"race:goblin": "山魈",
		"race:ogre_king": "巨魔王",
		"race:dragonkin": "龙胤",
		"race:dwarf": "矮人",
		"race:elf": "精灵",
		"race:gnome": "侏儒",
		"race:half_giant": "巨人后裔",
		"race:halfling": "半身人",
		"race:myconid": "蕈人",
		"race:orc": "兽人",
		"race:ratfolk": "鼠人",
		"race:undead": "亡灵",
	}
	for id in races:
		_races[bridge.race_id(id)] = races[id]
	var classes := {
		"class:arcanist": "术士",
		"class:farmer": "田家",
		"class:guardian": "守御",
		"class:herder": "牧人",
		"class:merchant": "行商",
		"class:miner": "矿户",
		"class:ranger": "游侠",
		"class:swordsman": "剑客",
		"class:tinker": "工匠",
		"class:vagrant": "游方",
	}
	for id in classes:
		_classes[bridge.class_id(id)] = classes[id]
	var machines := {
		"machine:smelter": "熔炉",
		"machine:wire": "灵脉",
		"machine:pipe": "物脉",
		"machine:irrigator": "润田枢",
		"machine:sprinkler": "布雨器",
		"machine:collector": "取物臂",
		"machine:goblin_spawner": "妖巢塔",
		"machine:logic_switch": "机括",
		"machine:logic_lamp": "明灯",
		"machine:logic_and": "合契",
		"machine:logic_or": "通契",
		"machine:logic_not": "逆契",
		"machine:logic_mos": "玄关",
		"machine:logic_clock": "司辰仪",
		"machine:piston": "推山臂",
		"machine:detector": "侦测器",
		"machine:counter": "计数器",
		"machine:assembler": "合器台",
		"machine:incubator": "孵卵匣",
	}
	for id in machines:
		var handle := int(bridge.machine_id(id))
		if handle > 0:
			_machines[handle] = machines[id]
	# 被动中文名由 tools/gen_passive_content.py 生成;按 handle 索引(目录 JSON 里 id → handle)
	var names = AssetManager.meta(AssetKeys.lang("passives_zh"))
	if names is Dictionary:
		var catalog = JSON.parse_string(bridge.get_passive_catalog_json())
		if catalog is Array:
			for row in catalog:
				var pid := str(row.get("id", ""))
				if names.has(pid):
					_passives[int(row.get("handle", 0))] = str(names[pid])


static func item_name(bridge, item_id: int) -> String:
	if item_id <= 0:
		return "物品"
	_ensure(bridge)
	if _items.has(item_id):
		return _items[item_id]
	return "物品 #%d" % item_id


static func skill_name(bridge, skill_id: int) -> String:
	if skill_id <= 0:
		return "技能"
	_ensure(bridge)
	if _skills.has(skill_id):
		return _skills[skill_id]
	return "技能 #%d" % skill_id


static func passive_name(bridge, passive_id: int) -> String:
	if passive_id <= 0:
		return "被动"
	_ensure(bridge)
	if _passives.has(passive_id):
		return _passives[passive_id]
	return "被动 #%d" % passive_id


## 统一技能表:先查主动名,再查被动名(被动也是技能)。
static func any_skill_name(bridge, skill_id: int) -> String:
	if skill_id <= 0:
		return "技能"
	_ensure(bridge)
	if _skills.has(skill_id):
		return _skills[skill_id]
	if _passives.has(skill_id):
		return _passives[skill_id]
	return "技能 #%d" % skill_id


static func race_name(bridge, race_id: int) -> String:
	if race_id <= 0:
		return "生物"
	_ensure(bridge)
	if _races.has(race_id):
		return _races[race_id]
	return "种族 #%d" % race_id


static func class_display_name(bridge, class_id: int) -> String:
	if class_id <= 0:
		return "无职业"
	_ensure(bridge)
	if _classes.has(class_id):
		return _classes[class_id]
	return "职业 #%d" % class_id


static func recipe_name(bridge, output_item: int) -> String:
	return item_name(bridge, output_item) + "配方"


static func crop_name(bridge, crop_id: int) -> String:
	if crop_id <= 0 or bridge == null:
		return "作物"
	var info: Dictionary = JSON.parse_string(bridge.get_crop_json(crop_id))
	if info.is_empty():
		return "作物 #%d" % crop_id
	var produce := int(info.get("yield_item", 0))
	var seed := int(info.get("seed", 0))
	if produce > 0:
		return item_name(bridge, produce)
	if seed > 0:
		return item_name(bridge, seed)
	return "作物 #%d" % crop_id


static func morality_state_name(state: int) -> String:
	match state:
		0: return "正常"
		1: return "警惕"
		2: return "敌视"
		3: return "通缉"
	return "正常"


static func npc_role_name(role: int) -> String:
	match role:
		1: return "田户"
		2: return "行商"
		3: return "戍卫"
	return "镇民"


static func quest_type_name(type: int) -> String:
	match type:
		0: return "讨伐"
		1: return "收集"
		2: return "对话"
		3: return "建造"
		4: return "抵达"
		5: return "采集"
	return "目标"


static func phase_name(phase: int) -> String:
	match phase:
		0: return "黎明"
		1: return "白天"
		2: return "黄昏"
		3: return "夜晚"
	return "白天"


static func terrain_name(block: int) -> String:
	var gatherable := GatherableCatalog.display_name(block)
	if gatherable != "":
		return gatherable
	match block:
		0: return "空地"
		1: return "草地"
		2: return "石头"
		5: return "木地板"
		6: return "篝火"
		7: return "石砖"
		82: return "耕地"
		83: return "水域"
		90: return "木桥"
		91: return "石桥"
	return "地面"


static func tool_tier_name(tier: int) -> String:
	match tier:
		1: return "石镐"
		2: return "铁镐"
	return "徒手"


static func tool_type_name(kind: int) -> String:
	match kind:
		1: return "镐"
		2: return "斧"
		3: return "铲"
	return "徒手"


static func tool_requirement_name(kind: int, tier: int) -> String:
	if kind == 0:
		return tool_tier_name(tier)
	if tier <= 0:
		return tool_type_name(kind)
	return "%d级%s" % [tier, tool_type_name(kind)]


static func season_name(season: int) -> String:
	match season:
		0: return "春"
		1: return "夏"
		2: return "秋"
		3: return "冬"
	return "春"


static func weather_name(weather: int) -> String:
	match weather:
		1: return "雨"
		2: return "雪"
		3: return "风暴"
	return "晴"


static func machine_name(bridge, machine_ref: int) -> String:
	if machine_ref <= 0:
		return "机器"
	_ensure(bridge)
	return _machines.get(machine_ref, "机器 #%d" % machine_ref)


static func machine_state_name(state: int) -> String:
	match state:
		0: return "空闲"
		1: return "工作"
		2: return "堵塞"
		3: return "失效"
		4: return "待信号"
		5: return "缺输入"
		6: return "缺工具"
		7: return "缺水源"
	return "?"


static func task_name(task_type: int) -> String:
	match task_type:
		0: return "跟随"
		1: return "战斗"
		2: return "采集"
		3: return "农活"
		4: return "戍卫"
	return "跟随"


static func squad_order_name(order: int) -> String:
	match order:
		0: return "跟随"
		1: return "停留"
		2: return "攻击"
		3: return "移动"
	return "无"


static func category_label(item_json: Dictionary) -> String:
	if item_json.is_empty():
		return "·"
	var category := int(item_json.get("main_category", 2))
	var knowledge_req := int(item_json.get("knowledge_req", 0))
	match category:
		0: return "装"
		1: return "具"
		3: return "放"
	if knowledge_req != 0:
		return "书"
	return "材"
