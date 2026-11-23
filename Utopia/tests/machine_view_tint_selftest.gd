extends SceneTree
## B4-f 接线回归:不测 MachineTint 纯函数,而是用假 bridge 走一遍
## MachinesView.initialize → _catalog/_wire_keys → resolve_machine_color。
## 删掉 apply_color(...)、role 查表或 wire_color 取用,本自测立即变红。
## B4-g(N-008):追加电源点决策用例,锁住「只有 signal 为真才画」。
## CI 以 --headless --script 运行,不启动模拟/渲染。

const VIEW_SCRIPT := "res://src/Game/entities/MachinesView.gd"
const EPS := 0.0001


## 假 bridge:只实现 MachinesView.initialize 需要的两条查询。
class FakeBridge:
	var catalog: Array = []
	var wire_colors: Array = []

	func get_machine_catalog_json() -> String:
		return JSON.stringify(catalog)

	func get_wire_colors_json() -> String:
		return JSON.stringify(wire_colors)


func _init() -> void:
	var script = load(VIEW_SCRIPT)
	if script == null:
		_fail("机器接线_role 接入颜色", "MachinesView.gd 缺失")
		return
	var view = script.new()
	var bridge := FakeBridge.new()
	bridge.catalog = [
		{"handle": 1, "category": 0, "role": "lamp"},
		{"handle": 2, "category": 1, "role": "wire"},
		{"handle": 3, "category": 0, "role": "__missing__"},
	]
	bridge.wire_colors = [{"id": 1, "key": "red", "name_key": "wire_color.red"}]
	view.initialize(bridge)
	if not _case_role_reaches_color(view, bridge):
		return
	if not _case_wire_color_reaches_base(view):
		return
	if not _case_unknown_role_keeps_base(view):
		return
	if not _case_power_dot_follows_signal(view):
		return
	if not _case_draw_consumes_power_dot():
		return
	print("[MachineViewTintSelftest] OK")
	quit(0)


## 1) 目录 JSON 里的 role 必须真的参与乘色:明灯断电/通电 = 逻辑蓝 × lamp off/on。
func _case_role_reaches_color(view, bridge: FakeBridge) -> bool:
	var title := "机器接线_role 接入颜色"
	if bridge.catalog.size() != 3 or not view._catalog.has(1) \
			or str(view._catalog[1].get("role", "")) != "lamp":
		return _fail(title, "目录未解析出 role: %s" % str(view._catalog))
	var machine := {"ref": 1, "x": 0, "y": 0}
	var off: Color = view.resolve_machine_color(_with_signal(machine, false))
	var on: Color = view.resolve_machine_color(_with_signal(machine, true))
	var want_off := Color(0.225, 0.3575, 0.57)
	var want_on := Color(0.45, 0.6175, 0.665)
	if not _near(off, want_off) or not _near(on, want_on):
		return _fail(title, "off=%s on=%s 期望 off=%s on=%s"
			% [str(off), str(on), str(want_off), str(want_on)])
	# 反证:没乘色时应是逻辑蓝底色;相等说明 apply_color/role 任一环被删。
	var base := Color(0.45, 0.65, 0.95)
	if _near(off, base) or _near(on, base):
		return _fail(title, "颜色等于未乘色底色,role 接线未生效")
	print("[MachineViewTintSelftest] %s OK" % title)
	return true


## 2) 快照 wire_color → _wire_keys → 线缆基色:红色线缆通电 = 红基色 × wire on。
func _case_wire_color_reaches_base(view) -> bool:
	var title := "机器接线_wire_color 接入基色"
	var machine := {"ref": 2, "x": 0, "y": 0, "wire_color": 1}
	var off: Color = view.resolve_machine_color(_with_signal(machine, false))
	var on: Color = view.resolve_machine_color(_with_signal(machine, true))
	var want_off := Color(0.4675, 0.11, 0.1625)
	var want_on := Color(0.85, 0.176, 0.1125)
	if not _near(off, want_off) or not _near(on, want_on):
		return _fail(title, "off=%s on=%s 期望 off=%s on=%s"
			% [str(off), str(on), str(want_off), str(want_on)])
	# 反证:若 wire_color 没接进基色,会落到能源黄 (0.85,0.7,0.2) × wire on。
	var energy_on := Color(0.85, 0.616, 0.09)
	if _near(on, energy_on):
		return _fail(title, "颜色等于能源黄,wire_color 接线未生效")
	print("[MachineViewTintSelftest] %s OK" % title)
	return true


## 3) 未知 role 不抛异常、不染色:底色原样返回(因子 WHITE)。
func _case_unknown_role_keeps_base(view) -> bool:
	var title := "机器接线_未知 role 不改色"
	var base := Color(0.45, 0.65, 0.95)
	var got: Color = view.resolve_machine_color(
		_with_signal({"ref": 3, "x": 0, "y": 0}, true))
	if not _near(got, base):
		return _fail(title, "未知 role 改了底色: got=%s want=%s" % [str(got), str(base)])
	print("[MachineViewTintSelftest] %s OK" % title)
	return true


## 4) N-008 电源点:机器当前信号为真才画;无信号/字段缺失保持旧观感(不画)。
## 可证伪性:
##   - 删掉 power_dot_color 里的 `bool(m.get("signal", false))` 判断,或把无信号分支改成
##     返回亮色 → 下方「无信号仍画」断言立即红;
##   - 删掉 power_dot_color 方法本身 → has_method 检查立即红。
## _draw 里的 `if dot.a > 0.0` 是同一决策的消费点(alpha=0 即不画),headless 拦不到
## draw_circle,故由本用例锁住决策函数、_draw 只消费它的返回值。
func _case_power_dot_follows_signal(view) -> bool:
	var title := "电源点决策_有信号才亮"
	if not view.has_method("power_dot_color"):
		return _fail(title, "MachinesView 缺少 power_dot_color(电源点未接入绘制决策)")
	var on: Color = view.power_dot_color(
		{"ref": 2, "x": 0, "y": 0, "state": 1, "signal": true})
	if on.a <= 0.0:
		return _fail(title, "有信号的机器没画电源点: %s" % str(on))
	# 精确颜色断言:亮色必须是固定值;漂成背景色/半透明/任意色都立即红。
	if on != Color(1.0, 0.95, 0.5):
		return _fail(title, "电源点亮色不是约定值 %s: got=%s"
			% [str(Color(1.0, 0.95, 0.5)), str(on)])
	var off: Color = view.power_dot_color(
		{"ref": 2, "x": 0, "y": 0, "state": 0, "signal": false})
	var missing: Color = view.power_dot_color({"ref": 2, "x": 0, "y": 0, "state": 0})
	if off.a > 0.0 or missing.a > 0.0:
		return _fail(title, "无信号/缺字段仍画电源点: off=%s missing=%s"
			% [str(off), str(missing)])
	print("[MachineViewTintSelftest] %s OK" % title)
	return true


## 5) 源码级断言:_draw 必须真的调用 power_dot_color。
## 防的回归:只删掉 _draw 里的 `var dot := power_dot_color(m)` 消费点,决策函数本身
## 仍然返回正确颜色 → 上面第 4 条纯函数用例照旧全绿,但画面上电源点消失。
## headless 拦不到 draw_circle,只能直接读源码断言 _draw 函数体内存在该调用。
func _case_draw_consumes_power_dot() -> bool:
	var title := "电源点绘制_源码确实消费"
	var src := FileAccess.get_file_as_string(VIEW_SCRIPT)
	if src == "":
		return _fail(title, "读不到 MachinesView.gd 源码")
	var draw_at := src.find("func _draw(")
	if draw_at < 0:
		return _fail(title, "MachinesView.gd 缺少 _draw")
	var next_func := src.find("\nfunc ", draw_at + 1)
	var draw_body := src.substr(draw_at, -1 if next_func < 0 else next_func - draw_at)
	if draw_body.find("power_dot_color(") < 0:
		return _fail(title, "_draw 函数体缺少 power_dot_color( 调用(绘制消费被删)")
	print("[MachineViewTintSelftest] %s OK" % title)
	return true


func _with_signal(machine: Dictionary, signal_on: bool) -> Dictionary:
	var copy := machine.duplicate()
	copy["signal"] = signal_on
	return copy


func _near(a: Color, b: Color, eps: float = EPS) -> bool:
	return absf(a.r - b.r) <= eps and absf(a.g - b.g) <= eps \
		and absf(a.b - b.b) <= eps and absf(a.a - b.a) <= eps


func _fail(case_name: String, msg: String) -> bool:
	push_error("[MachineViewTintSelftest] FAIL %s: %s" % [case_name, msg])
	quit(1)
	return false
