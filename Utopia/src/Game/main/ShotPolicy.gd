extends RefCounted
## 截图模式策略(N-015a):纯函数,便于 headless 自测。
##
## `--shot` 的产物是给评审看的画面证据,默认隐藏调试叠层(悬停选中框 +
## 「x,y · 地形 · 距离 N」文字),否则鼠标停在玩家身上时会把白框和“距离 0”
## 一起拍进图里。排查截图问题时用 `--shot-debug` 显式打开。
## 不带 `--shot` 的普通玩法一律保持叠层可见——PC 上原来能看到的调试信息不消失。


static func overlay_visible(shot_path: String, shot_debug: bool) -> bool:
	if shot_path == "":
		return true
	return shot_debug
