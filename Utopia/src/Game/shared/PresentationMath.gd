class_name PresentationMath
## 表现层纯数学(07 §7.2):格/像素换算、方向映射、插值。与 C# PresentationMath 对齐。

const CELL_SIZE := 16


static func cell_to_pixel(cell: int) -> float:
	return cell * float(CELL_SIZE)


static func cell_center_pixel(cell: int) -> float:
	return cell * float(CELL_SIZE) + CELL_SIZE * 0.5


static func pixel_to_cell(pixel: float) -> int:
	return floori(pixel / float(CELL_SIZE))


static func cell_center(cell: Vector2i) -> Vector2:
	return Vector2(cell_center_pixel(cell.x), cell_center_pixel(cell.y))


static func dir8_from_vector(dx: int, dy: int) -> int:
	var sx := signi(dx)
	var sy := signi(dy)
	if sx == 0 and sy == 0:
		return -1
	match Vector2i(sx, sy):
		Vector2i(0, -1): return 0
		Vector2i(1, -1): return 1
		Vector2i(1, 0): return 2
		Vector2i(1, 1): return 3
		Vector2i(0, 1): return 4
		Vector2i(-1, 1): return 5
		Vector2i(-1, 0): return 6
		Vector2i(-1, -1): return 7
	return -1


## 精灵行组:0 = 下,1 = 上,2 = 侧
static func facing_row_group(dir8: int) -> int:
	match dir8:
		0: return 1
		1: return 1
		2: return 2
		3: return 0
		4: return 0
		5: return 2
		6: return 2
		7: return 1
	return 0


static func facing_flip(dir8: int) -> bool:
	return dir8 == 5 or dir8 == 6


static func lerp_value(a: float, b: float, t: float) -> float:
	if t <= 0.0:
		return a
	if t >= 1.0:
		return b
	return a + (b - a) * t


## 作物种子图标帧:7 帧作物第 2 帧是种子袋(首帧是告示牌);
## 单帧作物(果树/浆果丛)没有种子袋帧,回退首帧;无帧返回 -1。
static func crop_seed_frame_index(frame_count: int) -> int:
	if frame_count <= 0:
		return -1
	return mini(1, frame_count - 1)


## 直射日月光的天气衰减:雨/雪/风暴被云层遮挡,雪天几乎只剩环境光。
static func weather_sun_scale(rain: float, snow: float, storm: float) -> float:
	return clampf(1.0 - 0.55 * rain - 0.85 * snow - 0.90 * storm, 0.0, 1.0)


## 体积光束强度系数(在太阳能量之上再乘):雪天云量高但不应出现云隙光。
static func light_shaft_factor(cloud: float, rain: float, snow: float, storm: float) -> float:
	var weather_fade: float = 1.0 - 0.55 * cloud - 0.35 * rain - 0.70 * snow - 0.55 * storm
	var cloud_rays: float = 0.80 + 1.20 * cloud * (1.0 - snow)
	return clampf(weather_fade * cloud_rays, 0.0, 1.0)


static func interpolate_entity(prev_x: int, prev_y: int, cur_x: int, cur_y: int, alpha: float) -> Vector2:
	return Vector2(
		lerp_value(cell_center_pixel(prev_x), cell_center_pixel(cur_x), alpha),
		lerp_value(cell_center_pixel(prev_y), cell_center_pixel(cur_y), alpha))


## 演示/截图时钟:从当前当日 tick 走到目标当日 tick 需要向前推进的 tick 数 [0, ticks_per_day)。
## 只走正方向(跨天自动绕回),已在目标时刻返回 0;目标 < 0(未传 --tick)或日长非法也返回 0 = 不推进。
## 注意:这是调试快进的步长计算,不进模拟哈希;单测见 tests/presentation_math_selftest.gd。
static func day_tick_delta(target_tod: int, current_tod: int, ticks_per_day: int = 9000) -> int:
	if ticks_per_day <= 0 or target_tod < 0:
		return 0
	return posmod(target_tod - current_tod, ticks_per_day)
