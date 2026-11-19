class_name UiRegions
## UI 图集区域常量（2x 图集像素；1x 源坐标见 tools/build_assets.py）。
## 与绘制/样式分离：改图集布局只动这里，绘制工具在 UiKit、配色/样式在 UiStyle。

# ---- 预制面板(UI_Premade,2x) ----
const R_GRID := Rect2(212, 56, 244, 240)     # 5×5 背包格
const R_HOTBAR := Rect2(216, 308, 240, 56)   # 旧 5 格快捷栏贴图(保留兼容;新绘制走 draw_hotbar)
const R_STATS := Rect2(84, 224, 120, 114)    # 金币/攻击/护甲三条
const R_SLOT := Rect2(228, 70, 32, 30)       # 单个格子
const SLOT_PITCH := Vector2(46, 46)          # 格距(2x)
const GRID_SLOT_OFFSET := Vector2(16, 14)    # 网格首格相对面板
const HOTBAR_SLOT_OFFSET := Vector2(10, 14)  # 快捷栏首格相对面板(9 格)
const HOTBAR_WIDTH := 420.0                  # 9 格快捷栏面板宽
const HOTBAR_HEIGHT := 56.0

# ---- Book_UI 细边框(2x) ----
const BOOK_FRAMES := {
	"brown": Rect2(16, 310, 448, 256),
	"green": Rect2(496, 310, 448, 256),
	"blue": Rect2(976, 310, 448, 256),
	"red": Rect2(1456, 310, 448, 256),
	"gray": Rect2(1936, 310, 448, 256),
}

# ---- 灰色按钮三态(UI_Buttons,2x) ----
const BTN_FRAMES := [Rect2(2, 98, 60, 28), Rect2(66, 100, 60, 26), Rect2(130, 102, 60, 24)]
