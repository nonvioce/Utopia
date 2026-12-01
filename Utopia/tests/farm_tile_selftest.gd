extends SceneTree
## N-015b 耕地四态瓦片选择回归:纯函数 farm_tile_index + 区块状态纹理过滤。
## 索引契约来自 src/Game/world/FarmTileLogic.gd(41/42/45/46/47),由本测锁定。
## CI 以 --headless --script 运行,不启动模拟/渲染。

const LOGIC := "res://src/Game/world/FarmTileLogic.gd"


func _init() -> void:
	var logic = load(LOGIC)
	if logic == null:
		_fail("FarmTileLogic.gd 缺失")
		return
	if not _case_dry_tilled(logic):
		return
	if not _case_wet_tilled(logic):
		return
	if not _case_seeded(logic):
		return
	if not _case_seedling(logic):
		return
	if not _case_mature(logic):
		return
	if not _case_chunk_bytes(logic):
		return
	print("[FarmTileSelftest] OK")
	quit(0)


## 1) 未种植 + 干土 → 41。删掉 farm_tile_index 的 `return TILLED_DRY`(三元的 else)本条红。
func _case_dry_tilled(logic) -> bool:
	var got: int = logic.farm_tile_index(0.0, false, 0, 0)
	if got != 41:
		return _fail("干翻耕=41", "got=%d" % got)
	print("[FarmTileSelftest] 干翻耕_41 OK")
	return true


## 2) 未种植 + 湿土 → 42。把 `>= WET_MOISTURE` 改成 `>` 或删掉湿分支本条红。
func _case_wet_tilled(logic) -> bool:
	var got: int = logic.farm_tile_index(0.8, false, 0, 0)
	if got != 42:
		return _fail("湿翻耕=42", "got=%d" % got)
	print("[FarmTileSelftest] 湿翻耕_42 OK")
	return true


## 3) 已种 + stage 0 → 45。删掉 `if stage <= 0: return SEEDED` 本条红(会落到 46)。
func _case_seeded(logic) -> bool:
	var got: int = logic.farm_tile_index(0.0, true, 0, 4)
	if got != 45:
		return _fail("已播种=45", "got=%d" % got)
	print("[FarmTileSelftest] 已播种_45 OK")
	return true


## 4) 已种 + 中间阶段 → 46。把 `return SEEDLING` 改成 MATURE 或删掉本条红。
func _case_seedling(logic) -> bool:
	var got: int = logic.farm_tile_index(0.0, true, 1, 4)
	if got != 46:
		return _fail("幼苗=46", "got=%d" % got)
	print("[FarmTileSelftest] 幼苗_46 OK")
	return true


## 5) 已种 + 末阶(stage >= stages-1) → 47。删掉 `return MATURE` 本条红。
func _case_mature(logic) -> bool:
	var got: int = logic.farm_tile_index(0.0, true, 3, 4)
	if got != 47:
		return _fail("成熟=47", "got=%d" % got)
	print("[FarmTileSelftest] 成熟_47 OK")
	return true


## 6) 区块纹理只给 edit==5 的格写状态,其余保持 0(着色器回退旧干/湿)。
##    把 build_bytes 的 `if int(edit[i]) != 5: continue` 改成 != 4,或去掉耕地判断,本条红。
func _case_chunk_bytes(logic) -> bool:
	var edit := PackedByteArray()
	edit.resize(32 * 32)
	edit[0] = 5          # (0,0) 耕地
	edit[1] = 1          # (1,0) 木地板
	var plots := {Vector2i(0, 0): 47}
	var out: PackedByteArray = logic.build_bytes(edit, Vector2i.ZERO, plots, 0.0)
	if out.size() != 1024 or int(out[0]) != 47 or int(out[1]) != 0 or int(out[2]) != 0:
		return _fail("区块纹理_只标耕地", "size=%d [0]=%d [1]=%d [2]=%d"
			% [out.size(), int(out[0]), int(out[1]), int(out[2])])
	print("[FarmTileSelftest] 区块纹理_只标耕地 OK")
	return true


func _fail(title: String, detail: String = "") -> bool:
	push_error("[FarmTileSelftest] FAIL %s %s" % [title, detail])
	quit(1)
	return false
