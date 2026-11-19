class_name AssetSelfTest
## 阶段 1/4 自检（headless）：默认解析 + user:// 包覆盖 + 优先级 + 条目覆盖 + zip + 回退 + 版本跳过。
## 运行：godot --headless --path . -- --asset-selftest

const TEST_ROOT := "user://packs_selftest"
const TEST_SETTINGS := "user://settings_selftest.json"

static var _failed := false


static func run() -> int:
	_failed = false
	_cleanup()
	_check_defaults()
	_check_packs()
	_check_zip()
	_check_fallback()
	_cleanup()
	ResourcePackManager.reset_paths()
	AssetManager.clear_cache()
	print("[AssetSelfTest] %s" % ("PASS" if not _failed else "FAIL"))
	return 0 if not _failed else 1


static func _check_defaults() -> void:
	_check(AssetManager.texture(AssetKeys.UI_PREMADE) != null, "默认 ui/premade 可加载")
	_check(AssetManager.texture(AssetKeys.TERRAIN_ATLAS) != null, "默认 terrain/atlas 可加载")
	_check(not CatalogBase.entries(AssetKeys.GATHERABLE_META).is_empty(), "默认采集物元数据非空")
	_check(AssetManager.audio_stream(AssetKeys.audio("hit")) != null, "默认命中音效可加载")
	var blocks := CatalogBase.entries(AssetKeys.GATHERABLE_META)
	if not blocks.is_empty():
		var first := int(blocks.keys()[0])
		_check(GatherableCatalog.texture_for(first) != null, "采集物贴图可构建（CatalogBase.cached）")
	_check(not PlayerSpriteCatalog.entries().is_empty(), "玩家外观元数据非空")
	_check(PlayerSpriteCatalog.texture(1) != null, "玩家外观贴图可构建（entity/<id>）")
	# 物品图标名实对应:工具/食物/饮品/捕捉网必须有专属或兜底贴图,不能回退到 UI 扳手/红心。
	var icon_names := ["stone_pickaxe", "iron_pickaxe", "stone_axe", "iron_axe",
		"stone_shovel", "iron_shovel", "watering_can", "capture_net",
		"_tool", "_food", "_drink", "_block", "bread"]
	for icon_name in icon_names:
		_check(AssetManager.has(AssetKeys.icon_item(icon_name)), "物品图标 %s 可加载" % icon_name)


static func _check_packs() -> void:
	_make_pack("pack_a", Color(1, 0, 0), 2, 1)
	_make_pack("pack_b", Color(0, 1, 0), 4, 1)
	_make_pack("pack_future", Color(0, 0, 1), 8, 99)
	_write_settings(["pack_a", "pack_b", "pack_future"])
	ResourcePackManager.configure_paths(TEST_ROOT, TEST_SETTINGS)
	AssetManager.clear_cache()
	var resolved := ResourcePackManager.resolve(AssetKeys.UI_PREMADE)
	_check(str(resolved.get("from_pack", "")) == "pack_a", "优先级：靠上的 pack_a 命中")
	var tex := AssetManager.texture(AssetKeys.UI_PREMADE)
	_check(tex != null and tex.get_width() == 2, "覆盖贴图尺寸来自 pack_a")
	_check(AssetManager.override_texture(AssetKeys.gatherable(7)) != null, "条目级覆盖 gatherable/7 命中")
	_check(AssetManager.override_texture(AssetKeys.gatherable(8)) == null, "无覆盖条目返回 null")
	_check(not ResourcePackManager.enabled_packs().has("pack_future"), "格式版本过高的包被跳过")


static func _check_fallback() -> void:
	_write_settings([])
	ResourcePackManager.refresh()
	AssetManager.clear_cache()
	var fallback := ResourcePackManager.resolve(AssetKeys.UI_PREMADE)
	_check(str(fallback.get("from_pack", "")) == "", "禁用后回退默认包")
	_check(str(fallback.get("path", "")).begins_with("res://"), "回退路径为 res://")


static func _check_zip() -> void:
	_make_zip_pack("pack_zip", Color(0, 0, 1), 3)
	ResourcePackManager.save_selection(["pack_zip"])
	ResourcePackManager.refresh()
	AssetManager.clear_cache()
	var resolved := ResourcePackManager.resolve(AssetKeys.UI_PREMADE)
	_check(str(resolved.get("from_pack", "")) == "pack_zip", "zip 包：ui/premade 命中")
	var tex := AssetManager.texture(AssetKeys.UI_PREMADE)
	_check(tex != null and tex.get_width() == 3, "zip 包：覆盖贴图尺寸正确")
	_check(AssetManager.override_texture(AssetKeys.ui_region("premade", "slot")) != null,
		"UI 条目覆盖：ui/premade/slot 命中")
	_check(AssetManager.override_texture(AssetKeys.ui_region("premade", "grid")) == null,
		"UI 条目：未覆盖区域返回 null")
	_check(ResourcePackManager.enabled_packs().has("pack_zip"), "settings 保存后可重新读取")


static func _make_zip_pack(id: String, color: Color, premade_size: int) -> void:
	_ensure_dir(TEST_ROOT)
	var zip_path := TEST_ROOT.path_join(id + ".zip")
	var packer := ZIPPacker.new()
	if packer.open(zip_path) != OK:
		_check(false, "zip 包创建")
		return
	_zip_add(packer, "pack.json",
		JSON.stringify({"format_version": 1, "name": id}).to_utf8_buffer())
	_zip_add(packer, "ui/premade.png", _png_bytes(premade_size, color))
	_zip_add(packer, "ui/premade/slot.png", _png_bytes(1, color))
	packer.close()
	_check(FileAccess.file_exists(zip_path), "zip 包创建")


static func _zip_add(packer: ZIPPacker, path: String, bytes: PackedByteArray) -> void:
	packer.start_file(path)
	packer.write_file(bytes)
	packer.close_file()


static func _png_bytes(size: int, color: Color) -> PackedByteArray:
	var img := Image.create_empty(size, size, false, Image.FORMAT_RGBA8)
	img.fill(color)
	return img.save_png_to_buffer()


static func _ensure_dir(path: String) -> void:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(path))


static func _check(cond: bool, label: String) -> void:
	if cond:
		print("  ok  ", label)
	else:
		_failed = true
		push_error("  FAIL " + label)


static func _make_pack(id: String, color: Color, size: int, fmt: int) -> void:
	var rel := "packs_selftest/" + id
	var user_dir := DirAccess.open("user://")
	_check(user_dir != null, "user:// 可打开")
	if user_dir != null:
		user_dir.make_dir_recursive(rel.path_join("ui"))
		user_dir.make_dir_recursive(rel.path_join("gatherable"))
	var dir := TEST_ROOT.path_join(id)
	var manifest := FileAccess.open(dir.path_join("pack.json"), FileAccess.WRITE)
	if manifest != null:
		manifest.store_string(JSON.stringify({"format_version": fmt, "name": id}))
		manifest.close()
	var img := Image.create_empty(size, size, false, Image.FORMAT_RGBA8)
	img.fill(color)
	img.save_png(dir.path_join("ui").path_join("premade.png"))
	var gimg := Image.create_empty(1, 1, false, Image.FORMAT_RGBA8)
	gimg.fill(color)
	gimg.save_png(dir.path_join("gatherable").path_join("7.png"))
	_check(FileAccess.file_exists(dir.path_join("ui").path_join("premade.png")), "测试包贴图写入成功")


static func _write_settings(ids: Array) -> void:
	var f := FileAccess.open(TEST_SETTINGS, FileAccess.WRITE)
	f.store_string(JSON.stringify({"resource_packs": ids}))
	f.close()


static func _cleanup() -> void:
	_remove_dir(TEST_ROOT)
	_remove_dir(TEST_ROOT + "_cache")
	if FileAccess.file_exists(TEST_SETTINGS):
		var d := DirAccess.open("user://")
		if d != null:
			d.remove("settings_selftest.json")


static func _remove_dir(path: String) -> void:
	var dir := DirAccess.open(path)
	if dir == null:
		return
	for name in dir.get_files():
		dir.remove(name)
	for name in dir.get_directories():
		_remove_dir(path.path_join(name))
	var parent := DirAccess.open(path.get_base_dir())
	if parent != null:
		parent.remove(path.get_file())
