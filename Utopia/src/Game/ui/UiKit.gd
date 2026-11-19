class_name UiKit
## UI 绘制工具：图集绘制、图标/作物帧、等比缩放。区域常量见 UiRegions，样式见 UiStyle。
## 图集统一经 AssetManager 取（键见 AssetKeys），资源包可覆盖。

static func clear_cache() -> void:
	UiStyle.clear_cache()


## 带深色底的世界面板(现有 HUD 面板统一走这里)。
static func draw_panel(ci: CanvasItem, rect: Rect2, color := "brown",
		fill := Color(0.07, 0.055, 0.09, 0.92)) -> void:
	ci.draw_rect(rect, fill)
	ci.draw_style_box(UiStyle.panel_style(color), rect)


## 条目级 UI 覆盖优先（ui/<name>/<region>.png），否则从图集取区域。
static func draw_piece(ci: CanvasItem, name: String, region: String, atlas_key: String,
		dst: Rect2, src: Rect2) -> void:
	var over := AssetManager.override_texture(AssetKeys.ui_region(name, region))
	if over != null:
		ci.draw_texture_rect(over, dst, false)
	else:
		ci.draw_texture_rect_region(AssetManager.texture(atlas_key), dst, src)


static func draw_slot(ci: CanvasItem, pos: Vector2) -> void:
	draw_piece(ci, "premade", "slot", AssetKeys.UI_PREMADE,
		Rect2(pos, UiRegions.R_SLOT.size), UiRegions.R_SLOT)


static func draw_grid(ci: CanvasItem, panel: Rect2) -> void:
	draw_piece(ci, "premade", "grid", AssetKeys.UI_PREMADE, panel, UiRegions.R_GRID)


## 9 格快捷栏:深色底 + 预制格子贴图(不再依赖旧 5 格贴图)。
static func draw_hotbar(ci: CanvasItem, panel: Rect2) -> void:
	ci.draw_rect(panel, Color(0.06, 0.05, 0.09, 0.76))
	ci.draw_rect(panel, Color(0.55, 0.42, 0.25, 0.95), false, 2.0)
	for i in range(9):
		draw_slot(ci, panel.position + UiRegions.HOTBAR_SLOT_OFFSET
			+ Vector2(i * UiRegions.SLOT_PITCH.x, 0))


static func draw_stats(ci: CanvasItem, panel: Rect2) -> void:
	draw_piece(ci, "premade", "stats", AssetKeys.UI_PREMADE, panel, UiRegions.R_STATS)


## UI_Icons 图标(16px 源 → 32px 网格),返回 {texture, rect}。
static func ui_icon(col: int, row: int) -> Dictionary:
	return {"texture": AssetManager.texture(AssetKeys.UI_ICONS),
		"rect": Rect2(col * 32 + 2, row * 32 + 2, 28, 28)}


## 作物图集帧:种子用第 2 帧(种子袋;首帧是告示牌),成熟/产物用末帧。
## 单帧作物(果树/浆果丛)没有种子袋帧,回退首帧。
static func crop_frame(crop_id: int, mature: bool) -> Dictionary:
	var entry := CatalogBase.entry(AssetKeys.CROP_META, crop_id)
	var frames: Array = entry.get("frames", [])
	if frames.is_empty():
		return {}
	var index := frames.size() - 1
	if not mature:
		index = PresentationMath.crop_seed_frame_index(frames.size())
	var f: Array = frames[index]
	return {"texture": AssetManager.texture(AssetKeys.CROP_ATLAS),
		"rect": Rect2(float(f[0]), float(f[1]), float(f[2]), float(f[3]))}


## 把图标等比缩放居中画进 area。
static func draw_icon(ci: CanvasItem, icon: Dictionary, area: Rect2) -> void:
	if icon.is_empty():
		return
	var tex: Texture2D = icon.get("texture")
	var src: Rect2 = icon.get("rect", Rect2())
	if tex == null or src.size.x <= 0.0 or src.size.y <= 0.0:
		return
	var scale := minf(area.size.x / src.size.x, area.size.y / src.size.y)
	var size := src.size * scale
	var pos := area.position + (area.size - size) * 0.5
	ci.draw_texture_rect_region(tex, Rect2(pos, size), src)
