extends SceneTree
## 表现层纯数学回归:种子图标帧选择 + 雪天/雨天/风暴的直射光与体积光束衰减。
## CI 以 --headless --script 运行,不启动模拟/渲染。

func _init() -> void:
	var math = load("res://src/Game/shared/PresentationMath.gd")

	# 1) 7 帧作物:种子取第 2 帧(种子袋),首帧是告示牌,不能再用。
	if math.crop_seed_frame_index(7) != 1:
		_fail("7 帧种子帧=%d" % math.crop_seed_frame_index(7))
	# 2) 单帧作物(果树/浆果丛):没有种子袋帧,回退首帧。
	if math.crop_seed_frame_index(1) != 0:
		_fail("单帧种子帧=%d" % math.crop_seed_frame_index(1))
	# 3) 无帧:返回 -1,由调用方跳过绘制。
	if math.crop_seed_frame_index(0) != -1:
		_fail("空帧种子帧=%d" % math.crop_seed_frame_index(0))

	# 4) 晴天不衰减;雪天只剩 15% 直射光;风暴几乎全暗。
	if not is_equal_approx(math.weather_sun_scale(0.0, 0.0, 0.0), 1.0):
		_fail("晴天直射光=%.3f" % math.weather_sun_scale(0.0, 0.0, 0.0))
	if not is_equal_approx(math.weather_sun_scale(0.0, 1.0, 0.0), 0.15):
		_fail("雪天直射光=%.3f" % math.weather_sun_scale(0.0, 1.0, 0.0))
	if not is_equal_approx(math.weather_sun_scale(1.0, 0.0, 0.0), 0.45):
		_fail("雨天直射光=%.3f" % math.weather_sun_scale(1.0, 0.0, 0.0))
	if math.weather_sun_scale(1.0, 1.0, 1.0) != 0.0:
		_fail("极端天气直射光=%.3f" % math.weather_sun_scale(1.0, 1.0, 1.0))

	# 5) 雪天云量高,但云隙光必须归零;晴天保留光束。
	if math.light_shaft_factor(0.72, 0.0, 1.0, 0.0) != 0.0:
		_fail("雪天光束=%.3f" % math.light_shaft_factor(0.72, 0.0, 1.0, 0.0))
	if math.light_shaft_factor(1.0, 1.0, 0.0, 1.0) != 0.0:
		_fail("风暴光束=%.3f" % math.light_shaft_factor(1.0, 1.0, 0.0, 1.0))
	if math.light_shaft_factor(0.12, 0.0, 0.0, 0.0) <= 0.0:
		_fail("晴天光束=%.3f" % math.light_shaft_factor(0.12, 0.0, 0.0, 0.0))

	# 6) 截图时钟(CI 用 --tick=2250 = HUD 12:00 把演示对到正午):
	#    已在目标返回 0 / 黎明→正午 2100 / 夜间→次日正午绕回 5000,不得为负。
	if math.day_tick_delta(2250, 2250) != 0:
		_fail("同一时刻 delta=%d" % math.day_tick_delta(2250, 2250))
	if math.day_tick_delta(2250, 150) != 2100:
		_fail("黎明→正午 delta=%d" % math.day_tick_delta(2250, 150))
	if math.day_tick_delta(2250, 6250) != 5000:
		_fail("夜间→次日正午 delta=%d" % math.day_tick_delta(2250, 6250))
	# 未传 --tick(-1)或日长非法:返回 0 = 不推进,避免把玩法时钟带跑。
	if math.day_tick_delta(-1, 150) != 0:
		_fail("未传 --tick delta=%d" % math.day_tick_delta(-1, 150))
	if math.day_tick_delta(2250, 150, 0) != 0:
		_fail("日长 0 delta=%d" % math.day_tick_delta(2250, 150, 0))

	print("[PresentationMathSelftest] OK")
	quit(0)


func _fail(msg: String) -> void:
	push_error("[PresentationMathSelftest] FAIL " + msg)
	quit(1)
