extends SceneTree
## B4-f 机器通电配色回归:断电/通电因子 / 染色线缆本色系 / 未配置机器不改色。
## 颜色契约来自 data/appearance/machine_tint.json;测试用具体期望值锁定,不做「不相等」了事。
## CI 以 --headless --script 运行,不启动模拟/渲染。

const TINT_SCRIPT := "res://src/Game/shared/MachineTint.gd"
const DATA_PATH := "res://data/appearance/machine_tint.json"
const EPS := 0.0001


func _init() -> void:
	var tint = load(TINT_SCRIPT)
	if tint == null:
		_fail("机器变色_通电与断电颜色不同", "MachineTint.gd 缺失")
		return
	if not _case_power_differs(tint):
		return
	if not _case_dyed_wire_keeps_hue(tint):
		return
	if not _case_unknown_unchanged(tint):
		return
	if not _case_all_rows_channels_differ(tint):
		return
	if not _case_loaded_set_after_parse():
		return
	print("[MachineTintSelftest] OK")
	quit(0)


## 1) 明灯:断电/通电因子逐通道不同,且乘到底色上的结果等于具体期望值。
func _case_power_differs(tint) -> bool:
	var title := "机器变色_通电与断电颜色不同"
	var off: Color = tint.factor_for("lamp", false)
	var on: Color = tint.factor_for("lamp", true)
	var want_off := Color(0.50, 0.55, 0.60)
	var want_on := Color(1.00, 0.95, 0.70)
	if not _near(off, want_off) or not _near(on, want_on):
		return _fail(title, "lamp off=%s on=%s 期望 off=%s on=%s"
			% [str(off), str(on), str(want_off), str(want_on)])
	if is_equal_approx(off.r, on.r) or is_equal_approx(off.g, on.g) \
			or is_equal_approx(off.b, on.b):
		return _fail(title, "存在同通道同值: off=%s on=%s" % [str(off), str(on)])

	var base := Color(0.45, 0.65, 0.95)  # 逻辑机类别底色
	var dark: Color = tint.apply(base, "lamp", false)
	var lit: Color = tint.apply(base, "lamp", true)
	var want_dark := Color(0.225, 0.3575, 0.57)
	var want_lit := Color(0.45, 0.6175, 0.665)
	if not _near(dark, want_dark) or not _near(lit, want_lit):
		return _fail(title, "底色×因子 dark=%s lit=%s 期望 dark=%s lit=%s"
			% [str(dark), str(lit), str(want_dark), str(want_lit)])

	# 配置同时支持 id 键:取表中该 role 的 id,验证 id 查询与 role 查询一致。
	var lamp_id := _entry_id("lamp")
	if lamp_id == "" or not _near(tint.factor_for(lamp_id, true), want_on):
		return _fail(title, "id 查询不一致: id=%s factor=%s want=%s"
			% [lamp_id, str(tint.factor_for(lamp_id, true)), str(want_on)])
	print("[MachineTintSelftest] %s OK" % title)
	return true


## 2) 红/蓝/黄染色线缆:通电前后保持本色系,且三色可区分。
##    排序规则(逐通道,功率因子对所有线缆同通道同乘,故顺序不变):
##      R 通道: 黄 > 红 > 蓝
##      G 通道: 黄 > 蓝 > 红
##      B 通道: 蓝 > 红 > 黄
func _case_dyed_wire_keeps_hue(tint) -> bool:
	var title := "机器变色_染色线缆保留本色系"
	var red: Color = tint.wire_base("red")
	var blue: Color = tint.wire_base("blue")
	var yellow: Color = tint.wire_base("yellow")
	if not _near(red, Color(0.85, 0.20, 0.25)) \
			or not _near(blue, Color(0.20, 0.35, 0.90)) \
			or not _near(yellow, Color(0.90, 0.80, 0.20)):
		return _fail(title, "线缆基色 red=%s blue=%s yellow=%s"
			% [str(red), str(blue), str(yellow)])

	for powered in [false, true]:
		var r: Color = tint.apply(red, "wire", powered)
		var b: Color = tint.apply(blue, "wire", powered)
		var y: Color = tint.apply(yellow, "wire", powered)
		if not (y.r > r.r and r.r > b.r):
			return _fail(title, "powered=%s R 排序非 黄>红>蓝: %s/%s/%s"
				% [str(powered), str(y), str(r), str(b)])
		if not (y.g > b.g and b.g > r.g):
			return _fail(title, "powered=%s G 排序非 黄>蓝>红: %s/%s/%s"
				% [str(powered), str(y), str(b), str(r)])
		if not (b.b > r.b and r.b > y.b):
			return _fail(title, "powered=%s B 排序非 蓝>红>黄: %s/%s/%s"
				% [str(powered), str(b), str(r), str(y)])
		if r == b or b == y or r == y:
			return _fail(title, "powered=%s 三色不可区分" % str(powered))

	var on_red: Color = tint.apply(red, "wire", true)
	var on_blue: Color = tint.apply(blue, "wire", true)
	var on_yellow: Color = tint.apply(yellow, "wire", true)
	var want_red := Color(0.85, 0.176, 0.1125)
	var want_blue := Color(0.20, 0.308, 0.405)
	var want_yellow := Color(0.90, 0.704, 0.09)
	if not _near(on_red, want_red) or not _near(on_blue, want_blue) \
			or not _near(on_yellow, want_yellow):
		return _fail(title, "通电期望值 red=%s blue=%s yellow=%s 期望 %s/%s/%s"
			% [str(on_red), str(on_blue), str(on_yellow),
			str(want_red), str(want_blue), str(want_yellow)])
	print("[MachineTintSelftest] %s OK" % title)
	return true


## 3) 未配置的机器/线缆颜色:因子 = WHITE(相乘后原色不变),不是刷成灰色。
func _case_unknown_unchanged(tint) -> bool:
	var title := "机器变色_未知机器不改色"
	for powered in [false, true]:
		if not _near(tint.factor_for("machine:__missing__", powered), Color.WHITE, 0.0):
			return _fail(title, "未知机器 powered=%s 因子=%s"
				% [str(powered), str(tint.factor_for("machine:__missing__", powered))])
		if not _near(tint.factor_for("role:__missing__", powered), Color.WHITE, 0.0):
			return _fail(title, "未知 role powered=%s 因子=%s"
				% [str(powered), str(tint.factor_for("role:__missing__", powered))])
	var base := Color(0.35, 0.33, 0.30)
	if not _near(tint.apply(base, "machine:__missing__", true), base, 0.0):
		return _fail(title, "未知机器改变了原色: %s" % str(tint.apply(base, "machine:__missing__", true)))
	if not _near(tint.wire_base("__missing__"), Color.WHITE, 0.0):
		return _fail(title, "未知线缆颜色不是白: %s" % str(tint.wire_base("__missing__")))
	# 反证:不是整张表都刷白 —— 已配置的明灯通电因子必须不是白。
	if _near(tint.factor_for("lamp", true), Color.WHITE, 0.0):
		return _fail(title, "已配置的 lamp 通电因子为白,配置未生效")
	print("[MachineTintSelftest] %s OK" % title)
	return true


## 4) 全表循环:每一行配色的通电/断电因子都必须逐通道不同。
##    新增一行忘记区分时(某通道 off == on)自动变红,不再只锁 lamp 一行。
func _case_all_rows_channels_differ(tint) -> bool:
	var title := "机器变色_全表逐通道区分"
	var rows = _load_def().get("machines", null)
	if not (rows is Array) or rows.is_empty():
		return _fail(title, "machine_tint.json 缺 machines 或为空")
	for row in rows:
		if not (row is Dictionary):
			return _fail(title, "存在非对象行: %s" % str(row))
		var key := str(row.get("id", ""))
		if key == "":
			key = str(row.get("role", ""))
		if key == "":
			return _fail(title, "行缺少 id/role: %s" % str(row))
		var off: Color = tint.factor_for(key, false)
		var on: Color = tint.factor_for(key, true)
		if is_equal_approx(off.r, on.r) or is_equal_approx(off.g, on.g) \
				or is_equal_approx(off.b, on.b):
			return _fail(title, "%s 存在同通道同值: off=%s on=%s"
				% [key, str(off), str(on)])
	print("[MachineTintSelftest] %s OK(%d 行)" % [title, rows.size()])
	return true


## 5) 源码级时序:_loaded = true 必须出现在 JSON.parse_string 之后。
## 防的回归:解析前就置位 → 首帧读文件失败/读到半截即把空表缓存成「已加载」,
## 配色整个生命周期失效(且纯函数用例在其它场景仍可能全绿)。B4-f 评审非阻塞 3。
func _case_loaded_set_after_parse() -> bool:
	var title := "机器变色_解析成功后才标记已加载"
	var src := FileAccess.get_file_as_string(TINT_SCRIPT)
	if src == "":
		return _fail(title, "读不到 MachineTint.gd 源码")
	var parse_at := src.find("JSON.parse_string(")
	var loaded_at := src.find("_loaded = true")
	if parse_at < 0 or loaded_at < 0:
		return _fail(title, "缺少 parse_string 或 _loaded 置位: parse=%d loaded=%d"
			% [parse_at, loaded_at])
	if loaded_at < parse_at:
		return _fail(title, "_loaded 在解析前置位,读文件失败会永久缓存空表")
	print("[MachineTintSelftest] %s OK" % title)
	return true


func _entry_id(role: String) -> String:
	var def := _load_def()
	var rows = def.get("machines", null)
	if not (rows is Array):
		return ""
	for row in rows:
		if row is Dictionary and str(row.get("role", "")) == role:
			return str(row.get("id", ""))
	return ""


func _load_def() -> Dictionary:
	if not FileAccess.file_exists(DATA_PATH):
		return {}
	var parsed = JSON.parse_string(FileAccess.get_file_as_string(DATA_PATH))
	return parsed if parsed is Dictionary else {}


func _near(a: Color, b: Color, eps: float = EPS) -> bool:
	return absf(a.r - b.r) <= eps and absf(a.g - b.g) <= eps \
		and absf(a.b - b.b) <= eps and absf(a.a - b.a) <= eps


func _fail(case_name: String, msg: String) -> bool:
	push_error("[MachineTintSelftest] FAIL %s: %s" % [case_name, msg])
	quit(1)
	return false
