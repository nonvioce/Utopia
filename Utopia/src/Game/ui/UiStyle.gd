class_name UiStyle
## UI 配色、字体与九宫格/按钮样式(与 M0/M1 视觉一致)。

const PANEL_BG := Color(0.07, 0.055, 0.09, 0.88)
const PANEL_BG_SOFT := Color(0.07, 0.055, 0.09, 0.62)
const BORDER := Color(0.72, 0.58, 0.36, 0.95)
const TEXT := Color(0.95, 0.92, 0.84)
const TEXT_DIM := Color(0.68, 0.64, 0.6)
const HP := Color(0.84, 0.22, 0.24)
const MP := Color(0.25, 0.48, 0.9)
const GOLD := Color(1.0, 0.84, 0.35)
const GOOD := Color(0.45, 0.85, 0.45)
const WARN := Color(1.0, 0.55, 0.25)
const NEED_HUNGER := Color(0.55, 0.7, 0.3)
const NEED_THIRST := Color(0.3, 0.62, 0.78)
# 浅木面板(UI_Premade)上的深色文字
const PANEL_TAN := Color(0.894, 0.651, 0.447)
const TEXT_DARK := Color(0.247, 0.157, 0.196)
const TEXT_DARK_DIM := Color(0.43, 0.29, 0.24)

static var _font: Font = null
static var _panel_styles: Dictionary = {}
static var _button_styles: Dictionary = {}


## 全局共享字体资源:优先中文像素字体(Ark Pixel 12px,OFL),缺字回退系统字体。
## 菜单每次重建会创建大量 Label/Button,复用可避免重复字体查找。
static func create_font() -> Font:
	if _font != null:
		return _font
	var pixel := load("res://assets/fonts/ArkPixel-12px-zh_hans.woff2") as FontFile
	if pixel != null:
		pixel.antialiasing = TextServer.FONT_ANTIALIASING_NONE
		pixel.hinting = TextServer.HINTING_NONE
		pixel.subpixel_positioning = TextServer.SUBPIXEL_POSITIONING_DISABLED
		var fallback := SystemFont.new()
		fallback.font_names = PackedStringArray([
			"Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Noto Sans CJK SC",
		])
		pixel.fallbacks = [fallback]
		_font = pixel
		return _font
	var font := SystemFont.new()
	font.font_names = PackedStringArray([
		"Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Noto Sans CJK SC",
	])
	_font = font
	return _font


static func clear_cache() -> void:
	_panel_styles.clear()
	_button_styles.clear()


## 书页细边框九宫格(棕/绿/蓝/红/灰)。
static func panel_style(color := "brown") -> StyleBoxTexture:
	if _panel_styles.has(color):
		return _panel_styles[color]
	var sb := StyleBoxTexture.new()
	var over := AssetManager.override_texture(AssetKeys.ui_region("book", color))
	if over != null:
		sb.texture = over
		sb.region_rect = Rect2()
	else:
		sb.texture = AssetManager.texture(AssetKeys.UI_BOOK)
		sb.region_rect = UiRegions.BOOK_FRAMES.get(color, UiRegions.BOOK_FRAMES["brown"])
	sb.texture_margin_left = 16
	sb.texture_margin_right = 16
	sb.texture_margin_top = 16
	sb.texture_margin_bottom = 16
	_panel_styles[color] = sb
	return sb


## 灰色按钮三态(普通/悬停/按下)。
static func button_style(state := 0) -> StyleBoxTexture:
	state = clampi(state, 0, 2)
	if _button_styles.has(state):
		return _button_styles[state]
	var sb := StyleBoxTexture.new()
	var over := AssetManager.override_texture(AssetKeys.ui_region("buttons", str(state)))
	if over != null:
		sb.texture = over
		sb.region_rect = Rect2()
	else:
		sb.texture = AssetManager.texture(AssetKeys.UI_BUTTONS)
		sb.region_rect = UiRegions.BTN_FRAMES[state]
	sb.texture_margin_left = 10
	sb.texture_margin_right = 10
	sb.texture_margin_top = 8
	sb.texture_margin_bottom = 8
	_button_styles[state] = sb
	return sb


## 统一按钮样式（主菜单/暂停菜单/资源包面板共用）。
static func apply_button(button: Button) -> void:
	button.add_theme_stylebox_override("normal", button_style(0))
	button.add_theme_stylebox_override("hover", button_style(1))
	button.add_theme_stylebox_override("pressed", button_style(2))
	button.add_theme_stylebox_override("focus", button_style(1))
	button.add_theme_stylebox_override("disabled", button_style(2))
	button.add_theme_color_override("font_color", TEXT_DARK)
	button.add_theme_color_override("font_hover_color", TEXT_DARK)
	button.add_theme_color_override("font_pressed_color", Color(0.08, 0.05, 0.06))
	button.add_theme_color_override("font_focus_color", TEXT_DARK)
	button.add_theme_color_override("font_disabled_color", Color(0.45, 0.42, 0.42))
