extends Node2D
## 设备无关输入(07 §7.3,ADR-0016):键鼠/手柄统一翻译为 C1 命令。
## 只做"输入 → 意图",合法性由模拟层校验。

enum WorldMode { NORMAL, BUILD, DIG, MACHINE }

## 床方块 ID(与世界 BlockIds.Bed 一致)。
const BED_BLOCK := 86

var bridge
var world
var hud
var mode := WorldMode.NORMAL
var _move_timer := 0.0
var _move_hold_time := 0.0
var _move_lookahead := false
var _last_move_dir := -1
var _hotbar_selected := 0
var _ring_held := false
var _ring_index := 0
var _using_gamepad := false
var _lt_down := false
var _rt_down := false
var _attack_held := false
var _attack_release_at := 0
var _mine_cell := Vector2i(-999999, -999999)
var _mine_kind := ""
var _mine_needed := 0
var _mine_elapsed := 0
var _mine_last_tick := 0
var _mine_tool := 0
var _mine_label := ""
var _debug_hold_left := false
var _machine_index := 0
var _machine_rot := 0  # 放置朝向(0=N/1=E/2=S/3=W;R 旋转)
var _machine_ids := [
	"machine:smelter", "machine:assembler", "machine:pipe", "machine:wire",
	"machine:irrigator", "machine:sprinkler", "machine:collector", "machine:incubator",
	"machine:goblin_spawner", "machine:logic_switch", "machine:logic_lamp",
	"machine:logic_and", "machine:logic_or", "machine:logic_not", "machine:logic_mos",
	"machine:logic_clock", "machine:piston", "machine:detector", "machine:counter",
]


var enabled := true  # 主菜单/暂停菜单打开时关闭世界输入
## 悬停格高亮开关:截图模式由 MainRenderBootstrap 关掉,避免选中框进画面证据。
var overlay_enabled := true

const HOTBAR_SLOTS := 9
const CAT_EQUIPMENT := 0
const CAT_TOOL := 1
const CAT_CONSUMABLE := 2
const CAT_PLACEABLE := 3
const TAG_EDIBLE := 1 << 0
const TAG_DRINKABLE := 1 << 1
const TAG_CAPTURE := 1 << 5
const TAG_MEDICINE := 1 << 7
const TAG_SEED := 1 << 8
const TAG_FERTILIZER := 1 << 9
const TAG_PESTICIDE := 1 << 10
const TAG_WATERING_CAN := 1 << 11
var _info_cache: Dictionary = {}  # 物品句柄 → get_item_json 解析结果


func _is_placeable_now(cell: Vector2i, place_block: int = 0) -> bool:
	if not bridge.is_cell_loaded(cell.x, cell.y):
		return false
	var p: Vector2i = bridge.get_player_cell()
	if maxi(absi(cell.x - p.x), absi(cell.y - p.y)) > 3:
		return false
	if bridge.get_override_code(cell.x, cell.y) >= 0:
		return false
	var block: int = bridge.get_block(cell.x, cell.y)
	# 桥(90/91)允许铺水面;其余仍禁止水面/石头。
	var bridge_on_water := (place_block == 90 or place_block == 91) and block == 83
	if bridge_on_water:
		return true
	return block != 2 and block != 83


## 关闭时立刻清掉已有高亮,后续鼠标移动也不再设置(截图模式下 world 仍是活的,
## 玩家可能被演示脚本传送,残留的旧高亮同样会进画面)。
func set_overlay_enabled(value: bool) -> void:
	overlay_enabled = value
	if not value and world != null:
		world.clear_hover()


## 鼠标所在格的高亮(N-015a 抽出便于 headless 自测)。
func _update_hover_highlight(mouse: Vector2) -> void:
	if not overlay_enabled or world == null:
		return
	var cell := Vector2i(PresentationMath.pixel_to_cell(mouse.x), PresentationMath.pixel_to_cell(mouse.y))
	world.set_hover_cell(cell, _is_cell_valid(cell))


func _is_cell_valid(cell: Vector2i) -> bool:
	if not bridge.is_cell_loaded(cell.x, cell.y):
		return false
	var p: Vector2i = bridge.get_player_cell()
	var dist := maxi(absi(cell.x - p.x), absi(cell.y - p.y))
	if mode == WorldMode.MACHINE:
		if _selected_machine_kit_item() == 0 or dist > 3:
			return false
		if bridge.machine_at(cell.x, cell.y) != 0:
			return false
		if bridge.get_block(cell.x, cell.y) == 2 or bridge.get_block(cell.x, cell.y) == 7:
			return false
		var plot = JSON.parse_string(bridge.get_plot_at_json(cell.x, cell.y))
		return plot.is_empty()
	return true


func _close_modes() -> void:
	hud.close_panels()
	_set_mode(WorldMode.NORMAL)


func _nearest_plot(range_cells: int, player_only: bool = true):
	var parsed = JSON.parse_string(bridge.get_plots_json())
	if not (parsed is Array):
		return null
	var p: Vector2i = bridge.get_player_cell()
	var best = null
	var best_dist := range_cells + 1
	for plot in parsed:
		if player_only and int(plot.get("owner", 0)) != int(bridge.get_player_id()):
			continue
		var cell := Vector2i(int(plot.get("x", 0)), int(plot.get("y", 0)))
		var d := maxi(absi(cell.x - p.x), absi(cell.y - p.y))
		if d < best_dist:
			best_dist = d
			best = plot
	return best


func _find_plant_cell_local() -> Vector2i:
	var p: Vector2i = bridge.get_player_cell()
	for r in range(1, 4):
		for dy in range(-r, r + 1):
			for dx in range(-r, r + 1):
				if maxi(absi(dx), absi(dy)) != r:
					continue
				var c := Vector2i(p.x + dx, p.y + dy)
				if not bridge.is_cell_loaded(c.x, c.y):
					continue
				if int(bridge.natural_base(c.x, c.y)) != 1 or int(bridge.get_block(c.x, c.y)) != 1:
					continue
				var plot = JSON.parse_string(bridge.get_plot_at_json(c.x, c.y))
				if not plot.is_empty():
					continue
				return c
	return Vector2i(2147483647, 2147483647)


func _find_gatherable(around: Vector2i, radius: int) -> Vector2i:
	var best := Vector2i(2147483647, 2147483647)
	var best_dist := 1 << 30
	for dx in range(-radius, radius + 1):
		for dy in range(-radius, radius + 1):
			var c := Vector2i(around.x + dx, around.y + dy)
			if not bridge.is_gatherable_block(bridge.get_block(c.x, c.y)):
				continue
			var d := dx * dx + dy * dy
			if d < best_dist:
				best_dist = d
				best = c
	return best


func _count_item(item: int) -> int:
	var stacks = JSON.parse_string(bridge.get_inventory_json(bridge.get_player_id()))
	if not (stacks is Array):
		return 0
	var total := 0
	for s in stacks:
		if int(s["item"]) == item:
			total += int(s["count"])
	return total


# ==================== 快捷栏选择(Minecraft 式) ====================

func _select_hotbar(index: int, silent := false) -> void:
	_hotbar_selected = clampi(index, 0, HOTBAR_SLOTS - 1)
	hud.set_hotbar_selection(_hotbar_selected)
	if silent:
		return
	var item := _selected_item()
	hud.toast("快捷栏 %d:%s" % [_hotbar_selected + 1,
		GameText.item_name(bridge, item) if item != 0 else "空"])


## 开档/读档后自动选一个可用于操作的热键物品(工具 > 种子 > 方块 > 消耗品),避免默认选中金币。
func select_default_hotbar() -> void:
	if _hotbar_item_usable():
		return
	# 武器优先(开局木剑在槽 0),其次工具/种子/方块/消耗品。
	for i in range(HOTBAR_SLOTS):
		_hotbar_selected = i
		if _selected_weapon_item() != 0:
			hud.set_hotbar_selection(i)
			return
	for i in range(HOTBAR_SLOTS):
		_hotbar_selected = i
		if _selected_tool_item() != 0:
			hud.set_hotbar_selection(i)
			return
	for i in range(HOTBAR_SLOTS):
		_hotbar_selected = i
		if _selected_seed_item() != 0 or not _selected_placeable().is_empty() \
				or _selected_consumable() != 0 or _selected_watering_can() != 0 \
				or _selected_capture_net() != 0:
			hud.set_hotbar_selection(i)
			return
	_hotbar_selected = 0
	hud.set_hotbar_selection(0)


func _hotbar_item_usable() -> bool:
	return _selected_weapon_item() != 0 or _selected_tool_item() != 0 or _selected_seed_item() != 0 \
		or not _selected_placeable().is_empty() or _selected_consumable() != 0 \
		or _selected_watering_can() != 0 or _selected_capture_net() != 0


## 选中且为武器(装备槽 1)的物品;用于开局默认选中木剑。
func _selected_weapon_item() -> int:
	var item := _selected_item()
	var info := _item_info(item)
	if item == 0 or info.is_empty():
		return 0
	if int(info.get("main_category", -1)) != CAT_EQUIPMENT:
		return 0
	return item if int(info.get("equip_slot", 0)) == 1 else 0


func _selected_stack() -> Dictionary:
	var stacks = JSON.parse_string(bridge.get_inventory_json(bridge.get_player_id()))
	if not (stacks is Array):
		return {}
	for s in stacks:
		if int(s.get("slot", -1)) == _hotbar_selected:
			return s
	return {}


func _selected_item() -> int:
	return int(_selected_stack().get("item", 0))


func _item_info(item: int) -> Dictionary:
	if item <= 0:
		return {}
	if _info_cache.has(item):
		return _info_cache[item]
	var info: Dictionary = JSON.parse_string(bridge.get_item_json(item))
	_info_cache[item] = info
	return info


func _selected_info() -> Dictionary:
	return _item_info(_selected_item())


func _selected_has_tag(tag: int) -> bool:
	var info := _selected_info()
	return not info.is_empty() and (int(info.get("tags", 0)) & tag) != 0


## 当前选中且可用于采集的工具(镐类:Tool + 有等级,排除捕兽网/浇水壶)。
func _selected_tool_item() -> int:
	var item := _selected_item()
	var info := _item_info(item)
	if item == 0 or info.is_empty():
		return 0
	if int(info.get("main_category", -1)) != CAT_TOOL:
		return 0
	if int(info.get("tool_tier", 0)) <= 0:
		return 0
	if (int(info.get("tags", 0)) & (TAG_CAPTURE | TAG_WATERING_CAN)) != 0:
		return 0
	return item


func _selected_seed_item() -> int:
	if _selected_has_tag(TAG_SEED):
		return _selected_item()
	return 0


func _selected_watering_can() -> int:
	return _selected_item() if _selected_has_tag(TAG_WATERING_CAN) else 0


func _selected_capture_net() -> int:
	return _selected_item() if _selected_has_tag(TAG_CAPTURE) else 0


func _selected_machine_kit_item() -> int:
	var item := _selected_item()
	return item if item != 0 and item == bridge.item_id("item:machine_kit") else 0


func _selected_placeable() -> Dictionary:
	var item := _selected_item()
	var info := _item_info(item)
	if item == 0 or info.is_empty():
		return {}
	if int(info.get("main_category", -1)) != CAT_PLACEABLE:
		return {}
	var block := int(info.get("block_id", 0))
	return {"item": item, "block": block} if block != 0 else {}


func _selected_consumable() -> int:
	var item := _selected_item()
	var info := _item_info(item)
	if item == 0 or info.is_empty():
		return 0
	if int(info.get("main_category", -1)) != CAT_CONSUMABLE:
		return 0
	var tags := int(info.get("tags", 0))
	if (tags & (TAG_EDIBLE | TAG_DRINKABLE | TAG_MEDICINE)) != 0:
		return item
	if int(info.get("knowledge_req", 0)) != 0:
		return item  # 知识书
	return 0








## 挖掘耗时(Minecraft 式:方块硬度表 + 正确工具类型/等级加速)。












func _set_mode(new_mode: int) -> void:
	mode = new_mode
	world.set_mode(new_mode)
	match new_mode:
		WorldMode.MACHINE:
			var ref: int = bridge.machine_id(str(_machine_ids[_machine_index]))
			hud.toast("机器模式:%s(M 退出 / N 换机器 / R 旋转 / 左键放置 / 右键拆除)" % GameText.machine_name(bridge, ref))
		_:
			hud.toast("常规模式")










## 开发自检入口:按格触发与鼠标一致的选择/建造/采集逻辑。


## 开发自检:松开左键(结束长按挖掘/攻击)。






