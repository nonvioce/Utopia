extends SceneTree
## N-015c 夜间/黎明可辨识度回归:环境光曲线(纯函数)的亮度下限、正午不变、无状态泄漏。
## CI 以 --headless --script 运行,不启动模拟/渲染。
##
## 可证伪点:
## - 把 AmbientCurve.KEYS 的黎明/深夜关键帧改回旧值(0.62,0.70,0.88)/(0.075,0.085,0.15),
##   黎明亮度下限 0.4947 / 深夜 0.1561 会低于 0.56 / 0.19,本条变红。
## - 把 1500/5250 白天关键帧改成别的值,正午一致性断言变红。

const CURVE_PATH := "res://src/Game/world/AmbientCurve.gd"

## 改动前实测(旧曲线,sun_shading=true,weather=0):06:24=0.494727,06:45=0.505429。
const DAWN_MIN_LUMA := 0.56
## 改动前实测:00:00=0.156106。
const NIGHT_MIN_LUMA := 0.19
## 改动前实测正午(12:00,luma):0.647471。
const NOON_BEFORE_LUMA := 0.647471
const NOON_TOLERANCE := 0.002

## 报告用采样表(显示时刻 -> tick;tick 0 = 06:00)。
const SAMPLES := [
	["00:00", 6750], ["05:00", 8625], ["06:30", 188], ["08:00", 750],
	["12:00", 2250], ["18:00", 4500], ["22:00", 6000],
]


func _init() -> void:
	var curve = load(CURVE_PATH)
	if curve == null:
		_fail("加载 AmbientCurve 失败")
		return

	# 0) 打印采样表(证据留档)。
	for s in SAMPLES:
		var c: Color = curve.final_ambient(int(s[1]), true, 0)
		print("[LightingAmbientSelftest] %s tod=%d rgb=(%.4f,%.4f,%.4f) luma=%.6f"
			% [s[0], int(s[1]), c.r, c.g, c.b, curve.luma(c)])

	# 1) 黎明 06:24–06:45:环境光亮度下限必须高于改动前(旧值约 0.495/0.505)。
	for tod in [150, 281]:
		var l: float = curve.luma(curve.final_ambient(tod, true, 0))
		if l < DAWN_MIN_LUMA:
			_fail("黎明 tod=%d luma=%.6f < %.2f" % [tod, l, DAWN_MIN_LUMA])
			return

	# 2) 深夜保留一层底光:00:00 不低于 0.19(旧值 0.156)。
	var night_l: float = curve.luma(curve.final_ambient(6750, true, 0))
	if night_l < NIGHT_MIN_LUMA:
		_fail("深夜 00:00 luma=%.6f < %.2f" % [night_l, NIGHT_MIN_LUMA])
		return

	# 3) 正午观感基本不变:与改动前实测只在容差内浮动。
	var noon: Color = curve.final_ambient(2250, true, 0)
	var noon_l: float = curve.luma(noon)
	if absf(noon_l - NOON_BEFORE_LUMA) > NOON_TOLERANCE:
		_fail("正午 luma=%.6f 偏离改动前 %.6f 超过 %.3f"
			% [noon_l, NOON_BEFORE_LUMA, NOON_TOLERANCE])
		return
	# 正午 RGB 也逐通道对齐旧值(旧:0.6500,0.6436,0.6610)。
	for ch in [[noon.r, 0.6500], [noon.g, 0.6436], [noon.b, 0.6610]]:
		if absf(float(ch[0]) - float(ch[1])) > NOON_TOLERANCE:
			_fail("正午通道 %.4f 偏离旧值 %.4f" % [float(ch[0]), float(ch[1])])
			return

	# 4) 纯函数无状态泄漏:同一 tod 多次调用结果完全一致。
	for tod in [0, 150, 281, 750, 2250, 4500, 6000, 6750, 8625]:
		var first: Color = curve.final_ambient(tod, true, 0)
		for _i in range(3):
			if curve.final_ambient(tod, true, 0) != first:
				_fail("tod=%d 多次调用结果不一致" % tod)
				return
	# 环绕:9000 与 0 等价。
	if curve.at(9000) != curve.at(0):
		_fail("tod=9000 未环绕到 0")
		return

	print("[LightingAmbientSelftest] OK")
	quit(0)


func _fail(msg: String) -> void:
	push_error("[LightingAmbientSelftest] FAIL " + msg)
	quit(1)
