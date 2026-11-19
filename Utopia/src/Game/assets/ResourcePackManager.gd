class_name ResourcePackManager
## 资源包扫描 + 逻辑键解析。
## 优先级（高→低）：user:// 启用包（按 settings 顺序，靠上优先）→ res://assets 默认包。
## 只处理表现资产；data/ 与存档不参与（设计 C1/C2）。

const SUPPORTED_FORMAT := 1
const DEFAULT_SETTINGS := "user://settings.json"
const DEFAULT_PACKS_ROOT := "user://packs"
const DEFAULT_PACKS_CACHE := "user://packs_cache"

## C2：外观 handle 契约写入存档，禁止资源包覆盖该元数据（只能换 entity/<id> 贴图）。
const DEFAULT_ONLY_KEYS := ["entity/player_sprites"]

## UI 键名 → 默认图集文件名（2x）。
const UI_FILES := {
	"premade": "ui_premade_2x.png",
	"buttons": "ui_buttons_2x.png",
	"book": "book_ui_2x.png",
	"icons": "ui_icons_2x.png",
	"bars": "ui_bars_2x.png",
	"frames": "ui_frames_2x.png",
	"selectors": "ui_selectors_2x.png",
	"sliders": "ui_sliders_2x.png",
	"ribbons": "ui_ribbons_2x.png",
	"loading": "loading_icon_2x.png",
}

# 可测试接缝：自检脚本会临时改写；生产默认值即上面常量。
static var settings_path := DEFAULT_SETTINGS
static var packs_root := DEFAULT_PACKS_ROOT
static var packs_cache_root := DEFAULT_PACKS_CACHE

static var _enabled: Array = []          # 有序包 id（高优先级在前）
static var _pack_dirs: Dictionary = {}   # id → 包目录
static var _resolved: Dictionary = {}    # key → { path, from_pack, ext }
static var _ready := false


static func ensure() -> void:
	if _ready:
		return
	_ready = true
	_rescan()


## 重新读 settings 并重建解析表（改包/自检/开发期热重载用）。
## 不要命名为 reload()：会被内置 Script.reload() 遮蔽，导致脚本重载、静态变量复位。
static func refresh() -> void:
	_ready = false
	_resolved.clear()
	ensure()


## 测试/开发期改写包根与 settings 路径（自检用；生产不调用）。
static func configure_paths(root: String, settings: String) -> void:
	packs_root = root
	settings_path = settings
	packs_cache_root = root + "_cache"
	refresh()


static func reset_paths() -> void:
	configure_paths(DEFAULT_PACKS_ROOT, DEFAULT_SETTINGS)


static func _rescan() -> void:
	_enabled.clear()
	_pack_dirs.clear()
	_resolved.clear()
	_read_settings()
	for id in _enabled:
		var dir: String = _materialize_pack(str(id))
		if dir != "" and _valid_pack(dir):
			_pack_dirs[str(id)] = dir
	var valid: Array = []
	for id in _enabled:
		if _pack_dirs.has(str(id)):
			valid.append(str(id))
	_enabled = valid


static func _read_settings() -> void:
	if not FileAccess.file_exists(settings_path):
		return
	var parsed = JSON.parse_string(FileAccess.get_file_as_string(settings_path))
	if parsed is Dictionary and parsed.get("resource_packs") is Array:
		for id in parsed["resource_packs"]:
			_enabled.append(str(id))


static func _valid_pack(dir: String) -> bool:
	var manifest: String = dir.path_join("pack.json")
	if not FileAccess.file_exists(manifest):
		push_warning("资源包缺少 pack.json：%s" % dir)
		return false
	var parsed = JSON.parse_string(FileAccess.get_file_as_string(manifest))
	if not (parsed is Dictionary):
		push_warning("资源包 pack.json 解析失败：%s" % dir)
		return false
	var fmt := int(parsed.get("format_version", 1))
	if fmt > SUPPORTED_FORMAT:
		push_warning("资源包格式版本过高（%d > %d）：%s" % [fmt, SUPPORTED_FORMAT, dir])
		return false
	return true


## 解析键 → { path, from_pack, ext }；无任何来源返回 {}。
static func resolve(key: String) -> Dictionary:
	ensure()
	if _resolved.has(key):
		return _resolved[key]
	var ext := _ext_for(key)
	var result: Dictionary = {}
	if not DEFAULT_ONLY_KEYS.has(key):
		for id in _enabled:
			var candidate: String = str(_pack_dirs[id]).path_join(key + "." + ext)
			if FileAccess.file_exists(candidate):
				result = {"path": candidate, "from_pack": str(id), "ext": ext}
				break
	if result.is_empty():
		var default := _default_path(key)
		if default != "":
			result = {"path": default, "from_pack": "", "ext": ext}
	_resolved[key] = result
	return result


## 资源包提供的条目覆盖文件路径（无默认回退）；无覆盖返回 ""。
static func override_path(key: String) -> String:
	ensure()
	if DEFAULT_ONLY_KEYS.has(key):
		return ""
	var ext := _ext_for(key)
	for id in _enabled:
		var candidate: String = str(_pack_dirs[id]).path_join(key + "." + ext)
		if FileAccess.file_exists(candidate):
			return candidate
	return ""


## 当前启用的包 id（高优先级在前）。
static func enabled_packs() -> Array:
	ensure()
	return _enabled.duplicate()


## 扫描 packs_root 下已安装的包 id（目录或 .zip；不要求已启用）。
static func installed_packs() -> Array:
	var found: Array = []
	var dir := DirAccess.open(packs_root)
	if dir == null:
		return found
	for name in dir.get_directories():
		if FileAccess.file_exists(packs_root.path_join(name).path_join("pack.json")):
			found.append(name)
	for name in dir.get_files():
		if name.ends_with(".zip"):
			found.append(name.get_basename())
	found.sort()
	return found


## 包清单信息（供设置界面展示）；失败时回退 id。
static func pack_info(id: String) -> Dictionary:
	var info := {
		"id": id, "name": id, "description": "", "format": 0,
		"zip": FileAccess.file_exists(packs_root.path_join(id + ".zip")),
	}
	var dir: String = _materialize_pack(id)
	if dir == "":
		return info
	var manifest: String = dir.path_join("pack.json")
	if not FileAccess.file_exists(manifest):
		return info
	var parsed = JSON.parse_string(FileAccess.get_file_as_string(manifest))
	if parsed is Dictionary:
		info["name"] = str(parsed.get("name", id))
		info["description"] = str(parsed.get("description", ""))
		info["format"] = int(parsed.get("format_version", 1))
	return info


## 保存启用顺序（高优先级在前）；下次启动由 _read_settings 读取。
static func save_selection(ids: Array) -> void:
	_ensure_dir(settings_path.get_base_dir())
	var f := FileAccess.open(settings_path, FileAccess.WRITE)
	if f == null:
		push_warning("无法写入资源包设置：%s" % settings_path)
		return
	f.store_string(JSON.stringify({"resource_packs": ids}, "  "))
	f.close()


## 目录包直接用；zip 包解压到 packs_cache_root/<id> 后按目录包处理（带 mtime 失效）。
static func _materialize_pack(id: String) -> String:
	var dir: String = packs_root.path_join(id)
	if DirAccess.open(dir) != null:
		return dir
	var zip_path: String = packs_root.path_join(id + ".zip")
	if not FileAccess.file_exists(zip_path):
		return ""
	var cache_dir: String = packs_cache_root.path_join(id)
	if not _cache_fresh(zip_path, cache_dir):
		_extract_zip(zip_path, cache_dir)
		_write_marker(zip_path, cache_dir)
	return cache_dir


static func _extract_zip(zip_path: String, cache_dir: String) -> void:
	var reader := ZIPReader.new()
	if reader.open(zip_path) != OK:
		push_warning("资源包 zip 打开失败：%s" % zip_path)
		return
	for entry in reader.get_files():
		if entry.ends_with("/"):
			continue
		if not _safe_entry(entry):
			push_warning("资源包 zip 跳过可疑条目：%s" % entry)
			continue
		var dst: String = cache_dir.path_join(entry)
		_ensure_dir(dst.get_base_dir())
		var f := FileAccess.open(dst, FileAccess.WRITE)
		if f == null:
			continue
		f.store_buffer(reader.read_file(entry))
		f.close()
	reader.close()


## 防 zip-slip：拒绝绝对路径、上跳、盘符/协议冒号。
static func _safe_entry(entry: String) -> bool:
	if entry == "" or entry.ends_with("/"):
		return false
	if entry.begins_with("/") or entry.begins_with("\\"):
		return false
	return not entry.contains("..") and not entry.contains(":")


static func _cache_fresh(zip_path: String, cache_dir: String) -> bool:
	var marker: String = cache_dir.path_join(".source_mtime")
	if not FileAccess.file_exists(marker):
		return false
	return FileAccess.get_file_as_string(marker).strip_edges() == str(FileAccess.get_modified_time(zip_path))


static func _write_marker(zip_path: String, cache_dir: String) -> void:
	_ensure_dir(cache_dir)
	var f := FileAccess.open(cache_dir.path_join(".source_mtime"), FileAccess.WRITE)
	if f != null:
		f.store_string(str(FileAccess.get_modified_time(zip_path)))
		f.close()


static func _ensure_dir(path: String) -> void:
	if path != "":
		DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(path))


static func _ext_for(key: String) -> String:
	if key.begins_with("audio/"):
		return "ogg" if key == "audio/theme" else "wav"
	if key.begins_with("font/"):
		return "ttf"
	if key.ends_with("_meta") or key.begins_with("lang/") or key == "entity/player_sprites":
		return "json"
	return "png"


static func _default_path(key: String) -> String:
	match key:
		"terrain/atlas":
			return "res://assets/terrain/terrain_atlas.png"
		"terrain/gatherable_atlas":
			return "res://assets/terrain/gatherable_atlas.png"
		"terrain/gatherable_meta":
			return "res://assets/terrain/gatherables.json"
		"terrain/crop_atlas":
			return "res://assets/terrain/crop_atlas.png"
		"terrain/crop_meta":
			return "res://assets/terrain/crops.json"
		"entity/player_sprites":
			return "res://assets/characters/player_sprites.json"
		"font/main":
			return "res://assets/fonts/CuteFantasy-5x9.ttf"
	if key.begins_with("ui/"):
		var ui_file: String = UI_FILES.get(key.trim_prefix("ui/"), "")
		return "res://assets/ui/" + ui_file if ui_file != "" else ""
	if key.begins_with("entity/"):
		return "res://assets/characters/" + key.trim_prefix("entity/") + ".png"
	if key.begins_with("icon/item/"):
		return "res://assets/icons/items/" + key.trim_prefix("icon/item/") + ".png"
	if key.begins_with("audio/"):
		return "res://assets/audio/" + key.trim_prefix("audio/") + "." + _ext_for(key)
	if key.begins_with("lang/"):
		return "res://assets/lang/" + key.trim_prefix("lang/") + ".json"
	return ""
