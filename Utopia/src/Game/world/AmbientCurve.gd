extends RefCounted
## 昼夜环境光曲线(纯函数,N-015c):tick -> CanvasModulate 颜色。
## 从 Lighting.gd 抽出,不含节点/状态,可在 headless 下直接自测(见 tests/lighting_ambient_selftest.gd)。
## 约定:1 游戏日 = 9000 tick,tick 0 = 黎明 06:00(与 HUD/DayCycle 一致)。

const TICKS_PER_DAY := 9000

## 关键帧:[tick, 原始环境色]。0/9000 = 黎明,1500 = 白天,5250 = 黄昏,6000+ = 夜。
## 注意:这里只描述"原始环境色";有方向光时会再经 apply_lighting 压成低强度底光。
## N-015c:深夜不再压到近黑(底光下限抬高),黎明段 06:00→07:00 快速爬升;
## 1500/5250 两个白天关键帧保持原值,正午观感不变。
const KEYS: Array = [
	[0, Color(0.80, 0.84, 0.92)],       # 黎明 06:00:底光抬高(夜景可辨)
	[375, Color(0.96, 0.97, 0.99)],     # 07:00:黎明段快速爬升,接近白天
	[1500, Color(1.0, 1.0, 1.0)],       # 白天:中性(与改动前一致)
	[5250, Color(1.0, 0.80, 0.58)],     # 黄昏:暖橙(与改动前一致)
	[6000, Color(0.19, 0.21, 0.31)],    # 入夜:保留底光
	[6375, Color(0.15, 0.17, 0.27)],    # 深夜:底光下限(不再压到近黑)
	[8250, Color(0.15, 0.17, 0.27)],    # 黎明前
	[9000, Color(0.80, 0.84, 0.92)],    # 下一次黎明
]


## 原始环境色:关键帧之间做 smoothstep 插值。
static func at(tod: int) -> Color:
	var t := ((tod % TICKS_PER_DAY) + TICKS_PER_DAY) % TICKS_PER_DAY
	for i in range(KEYS.size() - 1):
		var a: Array = KEYS[i]
		var b: Array = KEYS[i + 1]
		if t >= int(a[0]) and t < int(b[0]):
			var k := float(t - int(a[0])) / float(int(b[0]) - int(a[0]))
			k = k * k * (3.0 - 2.0 * k)  # smoothstep
			var ca: Color = a[1]
			var cb: Color = b[1]
			return ca.lerp(cb, k)
	return KEYS[0][1]


## 有方向光时,昼夜主要由 DirectionalLight2D 承担:环境只留低强度冷暖底光,
## 避免和太阳双重压暗(技术设计 12 §8.2)。天气再叠一层压暗。
static func apply_lighting(c: Color, sun_shading: bool, weather: int) -> Color:
	if sun_shading:
		c = Color(c.r * 0.55 + 0.100, c.g * 0.55 + 0.105, c.b * 0.55 + 0.135, 1.0)
	if weather != 0:
		var k := 0.78 if weather == 3 else 0.90
		c = Color(c.r * k, c.g * k, minf(1.0, c.b * k + 0.03), 1.0)
	return c


## 最终 CanvasModulate 颜色 = 曲线 + 方向光/天气变换。
static func final_ambient(tod: int, sun_shading: bool, weather: int) -> Color:
	return apply_lighting(at(tod), sun_shading, weather)


## 感知亮度(Rec.601),供夜间光源强度与自测共用。
static func luma(c: Color) -> float:
	return 0.299 * c.r + 0.587 * c.g + 0.114 * c.b
