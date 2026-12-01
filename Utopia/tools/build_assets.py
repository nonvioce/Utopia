#!/usr/bin/env python3
# -*- coding: utf-8 -*-
r"""
Utopia 素材装配脚本(可重复执行)。

输入:Y:\素材(或环境变量 UTOPIA_ASSET_SRC;非 Windows 下自动回退 ../素材)
      下的 Cute Fantasy / Cute Fantasy Characters / Cute Fantasy UI /
      Ninja Adventure 原始压缩包(用户已购买,read_me 允许用于游戏,禁止再分发)。
输出:Y:\Utopia\assets 下的游戏就绪素材:
  - terrain/terrain_atlas.png       48 个 16px 地形瓦片(草地/点缀/鹅卵石/木地板/岩壁/群系/道具/耕地四态)
  - terrain/gatherable_atlas.png    采集物图集(树木/作物/矿石/花草/蘑菇/蜂巢/鸟巢)
  - terrain/gatherables.json        地形 ID → 图集区域/名称/工具等级(与 data/gatherables 对齐)
  - ui/*.png                        素材包 UI 图集 + 2x 放大版(主菜单/背包/按钮/图标)
  - characters/swordman.png         玩家(骑士剑士,48px 帧,6 列)
  - characters/goblin.png           哥布林(32px 帧,6 列)
  - audio/*.wav|ogg                 事件音效与背景乐(采集补 chop/mine)
  - fonts/CuteFantasy-5x9.ttf       像素字体(ASCII;中文由 SystemFont 兜底)
运行:python -I tools/build_assets.py
"""
import io
import json
import os
import sys
import zipfile

from PIL import Image, ImageDraw

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
_default_src = r"Y:\素材"
if not os.path.isdir(_default_src):
    _default_src = os.path.join(ROOT, "..", "素材")
SRC = os.environ.get("UTOPIA_ASSET_SRC", _default_src)
DST = os.path.join(ROOT, "assets")

CF = os.path.join(SRC, "Cute_Fantasy.zip")
CFC = os.path.join(SRC, "Cute_Fantasy_Characters.zip")
CFU = os.path.join(SRC, "Cute_Fantasy_UI.zip")
CFS = os.path.join(SRC, "Cute_Fantasy_ShroomLands.zip")
CFV = os.path.join(SRC, "Cute_Fantasy_Volcano.zip")
CFD = os.path.join(SRC, "Cute_Fantasy_Desert.zip")
CFX = os.path.join(SRC, "Cute_Fantasy_Christmas.zip")
CFH = os.path.join(SRC, "Cute_Fantasy_Halloween.zip")
CFDun = os.path.join(SRC, "Cute_Fantasy_Dungeons.zip")
NA = os.path.join(SRC, "Ninja Adventure - Asset Pack.zip")
CFIFood = os.path.join(SRC, "Cute_Fantasy_Icons_Food.zip")
CFIFree = os.path.join(SRC, "Cute_Fantasy_Icons_Free.zip")
CFIFarm = os.path.join(SRC, "Cute_Fantasy_Icons_Farming.zip")
CFITools = os.path.join(SRC, "Cute_Fantasy_Icons_Tools.zip")

GATHER_CELL = 96          # 图集单元(容纳最大 72×69 的树冠)
GATHER_COLS = 16
GATHER_BOTTOM_PAD = 2

CROP_CELL = 64            # 作物图集单元(7 帧成熟序列 / 树苗单帧缩放)
CROP_ATLAS_COLS = 7
CROP_FRAMES = 7


def read_png(zip_path, member):
    with zipfile.ZipFile(zip_path) as zf:
        return Image.open(io.BytesIO(zf.read(member))).convert("RGBA")


def tile(sheet, tx, ty, size=16):
    return sheet.crop((tx * size, ty * size, (tx + 1) * size, (ty + 1) * size))


def ensure(*parts):
    path = os.path.join(DST, *parts)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    return path


def trimmed(img):
    box = img.getbbox()
    return img.crop(box) if box else img


def cell(member, col, row, w=16, h=16):
    return lambda: trimmed(read_png(CF, "Cute_Fantasy/" + member).crop(
        (col * 16, row * 16, col * 16 + w, row * 16 + h)))


def region(member, x, y, w, h):
    return lambda: trimmed(read_png(CF, "Cute_Fantasy/" + member).crop((x, y, x + w, y + h)))


def frame(member, index=0, frame_h=None):
    def build():
        img = read_png(CF, "Cute_Fantasy/" + member)
        fh = frame_h or img.height
        return trimmed(img.crop((index * fh, 0, (index + 1) * fh, img.height)))
    return build


def region_zip(zip_path, member, x, y, w, h):
    return lambda: trimmed(read_png(zip_path, member).crop((x, y, x + w, y + h)))


def component_zip(zip_path, member, index=0):
    def build():
        return components(read_png(zip_path, member))[index]
    return build


def components(img):
    """8 连通 alpha 分割,返回按 (y,x) 排序的组件图。"""
    from collections import deque
    alpha = img.getchannel("A")
    w, h = img.size
    pix = alpha.load()
    seen = [[False] * w for _ in range(h)]
    out = []
    for y in range(h):
        for x in range(w):
            if seen[y][x] or pix[x, y] == 0:
                continue
            q = deque([(x, y)])
            seen[y][x] = True
            minx = maxx = x
            miny = maxy = y
            while q:
                cx, cy = q.popleft()
                minx, maxx = min(minx, cx), max(maxx, cx)
                miny, maxy = min(miny, cy), max(maxy, cy)
                for dx in (-1, 0, 1):
                    for dy in (-1, 0, 1):
                        nx, ny = cx + dx, cy + dy
                        if 0 <= nx < w and 0 <= ny < h and not seen[ny][nx] and pix[nx, ny] > 0:
                            seen[ny][nx] = True
                            q.append((nx, ny))
            out.append(((miny, minx), img.crop((minx, miny, maxx + 1, maxy + 1))))
    out.sort(key=lambda item: item[0])
    return [item[1] for item in out]


def tree_component(member, index=0):
    def build():
        img = read_png(CF, "Cute_Fantasy/" + member)
        return components(img)[index]
    return build


def crop_mature(index):
    return lambda: trimmed(read_png(CF, "Cute_Fantasy/Crops/Crops.png").crop(
        (5 * 16, index * 32, 6 * 16, index * 32 + 32)))


def spring_composite():
    def build():
        water = read_png(CF, "Cute_Fantasy/Tiles/Water/Water_Middle.png")
        cat = frame("Outdoor decoration/Outdoor_Decor_Animations/Water_Decor_Animations/"
                    "Water_Plants/Cattail_1_Anim.png", 0)()
        out = water.copy()
        out.alpha_composite(cat)
        return trimmed(out)
    return build


# ==================== 采集物贴图映射 ====================
# 只在此处维护"数据 ID → Cute Fantasy 源图"的对应关系;缺失会在构建时报错。

CROP_MATURE = {
    "wheat": 0, "tomato": 1, "carrot": 2, "eggplant": 3, "corn": 4, "pumpkin": 5,
    "turnip": 6, "cabbage": 7, "cucumber": 8, "chili": 9, "red_bell_pepper": 10,
    "yellow_bell_pepper": 11, "blackberry": 12, "broccoli": 13, "sunflower": 14,
    "onion": 15, "potato": 16, "strawberry": 17, "beet": 18, "rutabaga": 19,
    "leek": 20, "grapes": 21,
}

SPRITE_SPECS = {
    # 浆果
    "berry_bush": cell("Crops/Berries.png", 0, 0),
    "blueberry_bush": cell("Crops/Berries.png", 2, 0),
    "strawberry_plant": crop_mature(17),
    # 倒木/树桩/灌木
    "fallen_log": region("Outdoor decoration/Outdoor_Decor.png", 36, 112, 25, 16),
    "mushroom_log": region("Outdoor decoration/Outdoor_Decor.png", 3, 131, 26, 11),
    "stump": region("Outdoor decoration/Outdoor_Decor.png", 0, 146, 19, 14),
    "bush": region("Outdoor decoration/Outdoor_Decor.png", 114, 145, 12, 14),
    "herb_patch": region("Outdoor decoration/Outdoor_Decor.png", 97, 146, 14, 13),
    "lavender": region("Outdoor decoration/Outdoor_Decor.png", 86, 345, 20, 22),
    # 泉水(水面 + 香蒲)
    "spring": spring_composite(),
    # 石/矿
    "rock_boulder": region("Outdoor decoration/Outdoor_Decor.png", 97, 180, 30, 24),
    "flint_node": frame("Outdoor decoration/Outdoor_Decor_Animations/Rock_Animations/Rock_1_Anim.png"),
    "coal_deposit": frame("Outdoor decoration/Outdoor_Decor_Animations/Rock_Animations/Rock_9_Anim.png"),
    "ore_vein": cell("Outdoor decoration/Ores.png", 0, 0),
    "copper_vein": cell("Outdoor decoration/Ores.png", 0, 1),
    "gold_vein": cell("Outdoor decoration/Ores.png", 0, 2),
    "emerald_vein": cell("Outdoor decoration/Ores.png", 0, 3),
    "crystal_vein": cell("Outdoor decoration/Ores.png", 0, 4),
    "amber_vein": cell("Outdoor decoration/Ores.png", 0, 5),
    "ruby_vein": cell("Outdoor decoration/Ores.png", 0, 6),
    "amethyst_vein": cell("Outdoor decoration/Ores.png", 0, 7),
    # 树
    "oak_small": tree_component("Trees/Small_Oak_Tree.png"),
    "oak_medium": tree_component("Trees/Medium_Oak_Tree.png"),
    "oak_big": tree_component("Trees/Big_Oak_Tree.png"),
    "birch_small": tree_component("Trees/Small_Birch_Tree.png"),
    "birch_medium": tree_component("Trees/Medium_Birch_Tree.png"),
    "birch_big": tree_component("Trees/Big_Birch_Tree.png"),
    "spruce_small": tree_component("Trees/Small_Spruce_Tree.png"),
    "spruce_medium": tree_component("Trees/Medium_Spruce_Tree.png"),
    "spruce_big": tree_component("Trees/Big_Spruce_tree.png"),
    "apple_tree": lambda: trimmed(read_png(CF, "Cute_Fantasy/Crops/Apple_Tree.png")),
    "cherry_tree": lambda: trimmed(read_png(CF, "Cute_Fantasy/Crops/Cherry_Tree.png")),
    "pear_tree": lambda: trimmed(read_png(CF, "Cute_Fantasy/Crops/Pear_Tree.png")),
    "peach_tree": lambda: trimmed(read_png(CF, "Cute_Fantasy/Crops/Peach_Tree.png")),
    "wild_fruit_tree": tree_component("Trees/Big_Fruit_Tree.png"),
    "grapes_bower": region("Crops/Grapes_Bower.png", 108, 93, 72, 56),
    # 花
    # Flowers.png 每行 5 个裸花 + 5 个花盆;前五列按红/洋红/黄/紫/蓝排列。
    "red_flower": cell("Outdoor decoration/Flowers.png", 0, 0),
    "pink_flower": cell("Outdoor decoration/Flowers.png", 1, 0),
    "yellow_flower": cell("Outdoor decoration/Flowers.png", 2, 1),
    "purple_flower": cell("Outdoor decoration/Flowers.png", 3, 0),
    "blue_flower": cell("Outdoor decoration/Flowers.png", 4, 0),
    # 蘑菇
    "brown_mushroom": frame("Outdoor decoration/Outdoor_Decor_Animations/Muschroom_Animations/muschroom_7_Anim.png"),
    "red_mushroom": frame("Outdoor decoration/Outdoor_Decor_Animations/Muschroom_Animations/muschroom_1_Anim.png"),
    "glow_mushroom": frame("Outdoor decoration/Outdoor_Decor_Animations/Muschroom_Animations/muschroom_3_Anim.png"),
    "violet_mushroom": frame("Outdoor decoration/Outdoor_Decor_Animations/Muschroom_Animations/muschroom_5_Anim.png"),
    "truffle": frame("Outdoor decoration/Outdoor_Decor_Animations/Muschroom_Animations/muschroom_8_Anim.png"),
    # 蜂巢/鸟巢
    "beehive": lambda: trimmed(read_png(CF, "Cute_Fantasy/Animals/Bee/Bee_Hive.png")),
    "bird_nest": cell("Outdoor decoration/Nests.png", 2, 1),
    # DLC 珍稀层(Cute Fantasy ShroomLands / Volcano)
    "giant_blue_mushroom": component_zip(CFS, "Cute_Fantasy_ShroomLands/Props/Mushrooms_Blue.png", 0),
    "giant_red_mushroom": component_zip(CFS, "Cute_Fantasy_ShroomLands/Props/Mushrooms_Red.png", 0),
    "giant_brown_mushroom": component_zip(CFS, "Cute_Fantasy_ShroomLands/Props/Mushrooms_Brown.png", 0),
    "shroom_crystal_vein": region_zip(CFS, "Cute_Fantasy_ShroomLands/Props/Shroomlands_Rocks.png", 89, 8, 13, 15),
    # 黑曜石用无熔岩底的黑岩石丘;旧区域带红色熔岩边,缩小后像红宝石矿。
    "obsidian_vein": region_zip(CFV, "Cute_Fantasy_Volcano/Volcano_Props/Volcano_Rocks.png", 0, 112, 30, 26),
    "firebloom": region_zip(CFV, "Cute_Fantasy_Volcano/Volcano_Props/Volcano_Plants.png", 0, 48, 16, 16),
    "frostbloom": region_zip(CFV, "Cute_Fantasy_Volcano/Volcano_Props/Volcano_Plants.png", 0, 64, 16, 16),
}
for _suffix, _idx in CROP_MATURE.items():
    SPRITE_SPECS["wild_" + _suffix] = crop_mature(_idx)

# 贴图色调(可选;煤堆压暗)
TINTS = {
    "coal_deposit": [0.45, 0.45, 0.52, 1.0],
}


def load_data_gatherables():
    rows = {}
    base = os.path.join(ROOT, "data", "gatherables")
    for name in sorted(os.listdir(base)):
        if not name.endswith(".json"):
            continue
        with open(os.path.join(base, name), encoding="utf-8") as f:
            obj = json.load(f)
        if isinstance(obj, dict):
            rows[obj["id"]] = obj
    return rows


def load_zh_names():
    path = os.path.join(DST, "lang", "gatherables_zh.json")
    if not os.path.exists(path):
        return {}
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def fit_cell(img, cell=CROP_CELL, pad=4):
    """等比缩放到单元内(不放大超过 2 倍),返回 (图, 偏移x, 偏移y)。"""
    max_w = cell - pad
    max_h = cell - pad
    scale = min(max_w / img.width, max_h / img.height, 2.0)
    if scale < 1.0:
        img = img.resize((max(1, round(img.width * scale)), max(1, round(img.height * scale))),
                         Image.LANCZOS)
    return img


def crop_stage_frames(suffix):
    """返回作物各阶段图(成熟序列);果树/灌木为单帧。

    Crops.png 每行 7 帧:前 2 帧是“种子袋/告示牌”图标(种子物品图标用),
    后 5 帧才是幼苗→成熟。全部写入图集/元数据;CropsView 渲染地块时跳过前 2 帧。
    """
    if suffix in CROP_MATURE:
        row = CROP_MATURE[suffix]
        sheet = read_png(CF, "Cute_Fantasy/Crops/Crops.png")
        frames = []
        for col in range(CROP_FRAMES):
            frame = sheet.crop((col * 16, row * 32, (col + 1) * 16, row * 32 + 32))
            frames.append(trimmed(frame))
        return frames
    if suffix == "berry":
        return [trimmed(read_png(CF, "Cute_Fantasy/Crops/Berries.png").crop((0, 0, 16, 16)))]
    if suffix == "blueberry":
        return [trimmed(read_png(CF, "Cute_Fantasy/Crops/Berries.png").crop((32, 0, 48, 16)))]
    trees = {
        "apple": "Cute_Fantasy/Crops/Apple_Tree.png",
        "cherry": "Cute_Fantasy/Crops/Cherry_Tree.png",
        "pear": "Cute_Fantasy/Crops/Pear_Tree.png",
        "peach": "Cute_Fantasy/Crops/Peach_Tree.png",
    }
    if suffix in trees:
        return [trimmed(read_png(CF, trees[suffix]))]
    raise SystemExit(f"作物缺少贴图映射:{suffix}")


def load_data_crops():
    rows = {}
    base = os.path.join(ROOT, "data", "crops")
    for name in sorted(os.listdir(base)):
        if not name.endswith(".json"):
            continue
        with open(os.path.join(base, name), encoding="utf-8") as f:
            obj = json.load(f)
        if isinstance(obj, dict):
            rows[int(obj["handle"])] = obj
    return rows


def build_crop_atlas():
    data = load_data_crops()
    entries = {}
    cells = []
    for handle in sorted(data):
        row = data[handle]
        suffix = row["id"].split(":", 1)[1]
        frames = crop_stage_frames(suffix)
        frame_rects = []
        for img in frames:
            img = fit_cell(img)
            cells.append((handle, img, len(frame_rects)))
            frame_rects.append(None)  # 写图后回填
        entries[str(handle)] = {"id": row["id"], "stages": len(row["growth_stages"]),
                                "frames": [None] * len(frames), "single": len(frames) == 1}

    # 7 列 × N 行布局:每行存放同一作物的所有阶段
    rows = len(data)
    sheet = Image.new("RGBA", (CROP_ATLAS_COLS * CROP_CELL, rows * CROP_CELL), (0, 0, 0, 0))
    row_index = {handle: i for i, handle in enumerate(sorted(data))}
    for handle, img, frame_index in cells:
        r = row_index[handle]
        col = frame_index
        x = col * CROP_CELL + (CROP_CELL - img.width) // 2
        y = r * CROP_CELL + CROP_CELL - img.height - 2
        sheet.alpha_composite(img, (x, y))
        entries[str(handle)]["frames"][frame_index] = [x, y, img.width, img.height]

    out = ensure("terrain", "crop_atlas.png")
    sheet.save(out)
    meta = {
        "version": 1,
        "atlas": "res://assets/terrain/crop_atlas.png",
        "cell": CROP_CELL,
        "cols": CROP_ATLAS_COLS,
        "entries": entries,
    }
    meta_path = ensure("terrain", "crops.json")
    with open(meta_path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(meta, f, ensure_ascii=False, indent=2)
        f.write("\n")
    print("crop_atlas", sheet.size, out, "entries", len(entries))


def build_gatherable_atlas():
    data = load_data_gatherables()
    names = load_zh_names()
    missing = []
    sprites = []
    for full_id, row in sorted(data.items(), key=lambda kv: kv[1]["terrain_id"]):
        suffix = full_id.split(":", 1)[1]
        if suffix not in SPRITE_SPECS:
            missing.append(suffix)
            continue
        img = SPRITE_SPECS[suffix]()
        if img.width > GATHER_CELL - 4 or img.height > GATHER_CELL - 4:
            raise SystemExit(f"贴图过大({suffix}): {img.size}")
        sprites.append((row, suffix, img))
    if missing:
        raise SystemExit("以下采集物缺少贴图映射:" + ", ".join(missing))

    rows = (len(sprites) + GATHER_COLS - 1) // GATHER_COLS
    sheet = Image.new("RGBA", (GATHER_COLS * GATHER_CELL, rows * GATHER_CELL), (0, 0, 0, 0))
    entries = {}
    for i, (row, suffix, img) in enumerate(sprites):
        col = i % GATHER_COLS
        line = i // GATHER_COLS
        x = col * GATHER_CELL + (GATHER_CELL - img.width) // 2
        y = line * GATHER_CELL + GATHER_CELL - img.height - GATHER_BOTTOM_PAD
        sheet.alpha_composite(img, (x, y))
        terrain = int(row["terrain_id"])
        entry = {
            "terrain_id": terrain,
            "id": row["id"],
            "name_key": row.get("name_key", "gatherable." + suffix),
            "name": names.get(row["id"], suffix),
            "tool_tier": int(row.get("tool_tier", 0)),
            "base": row.get("scatter_base", "grass"),
            "category": row.get("category", "renewable"),
            "charges": int(row.get("harvest_charges", 1)),
            "rarity": row.get("rarity", "common"),
            "rect": [x, y, img.width, img.height],
            "ox": 0,
            "oy": 0,
        }
        if suffix in TINTS:
            entry["tint"] = TINTS[suffix]
        entries[str(terrain)] = entry
    out = ensure("terrain", "gatherable_atlas.png")
    sheet.save(out)
    meta = {
        "version": 1,
        "atlas": "res://assets/terrain/gatherable_atlas.png",
        "cell": GATHER_CELL,
        "entries": entries,
    }
    meta_path = ensure("terrain", "gatherables.json")
    with open(meta_path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(meta, f, ensure_ascii=False, indent=2)
        f.write("\n")
    print("gatherable_atlas", sheet.size, out, "entries", len(entries))


GRASS_DIR = "Cute_Fantasy/Tiles/Grass/"


def keyed(img, bg):
    """把与 bg 完全相同的像素键成透明(草丛点缀块是实心底的)。"""
    out = img.copy()
    px = out.load()
    for y in range(out.height):
        for x in range(out.width):
            if px[x, y] == bg:
                px[x, y] = (0, 0, 0, 0)
    return out


def quest_board_tile(signs):
    """告示牌素材 + 三张告示纸(任务板 16px)。"""
    img = tile(signs, 0, 0)
    d = ImageDraw.Draw(img)
    d.rectangle((4, 4, 8, 6), fill=(242, 234, 208, 255))
    d.rectangle((5, 7, 11, 9), fill=(242, 234, 208, 255))
    d.rectangle((4, 10, 9, 12), fill=(220, 208, 180, 255))
    return img


# 耕地四态(N-015b):41/42 干/湿翻耕,45 已播种,46 幼苗,47 成熟土面。
# 素材包耕地只有纯土块(2,1),没有垄沟/种子/幼苗;这里用 16px 硬边程序化叠加,
# 属**占位**,待美术按同一网格替换(坐标与色板保持像素对齐)。
def farmland_furrows(base, wet):
    """在纯土块上画 4 行垄沟(1px 亮边 + 1px 暗沟),干湿各一套色板。"""
    img = base.copy()
    d = ImageDraw.Draw(img)
    if wet:
        hi, lo = (158, 88, 64, 255), (112, 56, 42, 255)
    else:
        hi, lo = (205, 132, 98, 255), (150, 86, 60, 255)
    for y in range(0, 16, 4):
        d.line((0, y, 15, y), fill=hi)
        d.line((0, y + 2, 15, y + 2), fill=lo)
    return img


def farmland_seeded(base):
    """已播种未出苗:垄沟土面 + 4 粒种子点(占位)。"""
    img = base.copy()
    d = ImageDraw.Draw(img)
    seed, shadow = (228, 196, 146, 255), (116, 64, 42, 255)
    for x, y in ((4, 5), (11, 5), (4, 11), (11, 11)):
        d.rectangle((x, y, x + 1, y + 1), fill=seed)
        d.point((x + 1, y + 1), fill=shadow)
    return img


def farmland_seedling(base):
    """幼苗:垄沟土面 + 3 株低矮小苗(占位)。"""
    img = base.copy()
    d = ImageDraw.Draw(img)
    leaf, dark = (104, 166, 78, 255), (58, 112, 52, 255)
    for x, y in ((4, 12), (8, 10), (12, 12)):
        d.point((x, y), fill=dark)          # 茎
        d.point((x, y - 1), fill=leaf)      # 顶芽
        d.point((x - 1, y - 1), fill=leaf)  # 左叶
        d.point((x + 1, y - 1), fill=leaf)  # 右叶
    return img


def farmland_mature(base):
    """成熟土面:垄沟土面 + 贴底金色麦茬(占位;高秆麦穗仍由作物精灵绘制,避免重复)。"""
    img = base.copy()
    d = ImageDraw.Draw(img)
    stalk, dark, ear = (214, 176, 90, 255), (166, 126, 58, 255), (238, 210, 136, 255)
    for x in range(1, 16, 3):
        h = 4 if x % 2 else 3
        for k in range(h):
            d.point((x, 15 - k), fill=stalk)
        d.point((x, 15 - h), fill=ear)
        d.point((x + 1, 15 - h + 1), fill=dark)
    return img


def build_terrain_atlas():
    cobble = read_png(CF, "Cute_Fantasy/Tiles/Cobble_Road/Cobble_Road_1.png")
    # 草地四套色系(套装 i = 纯色中块 Grass_i_Middle + 同色 Grass_Tiles_i 点缀块):
    #   1 标准绿 / 2 亮绿 / 3 橄榄 / 4 冷青;运行时按季节(春/夏/秋/冬)或群系选用。
    # 底色用纯色中块(全平铺无缝/无重复图案);点缀块 (5,9)/(6,9)/(7,9) 键出该套底色后
    # 作为稀疏叠加,由 terrain.gdshader 按世界格哈希选择(约 15% 的格子),不能直接
    # 当底色——旧版逐格铺点缀块,整片草地会呈现整齐的深色波点。
    bases = [read_png(CF, GRASS_DIR + "Grass_%d_Middle.png" % i) for i in range(1, 5)]
    sheets = [read_png(CF, GRASS_DIR + "Grass_Tiles_%d.png" % i) for i in range(1, 5)]
    clumps = []
    for i, sheet in enumerate(sheets):
        bg = bases[i].getpixel((0, 0))  # 纯色中块即该套底色
        clumps.extend(keyed(tile(sheet, x, 9), bg) for x in (5, 6, 7))
    # 岩壁(不可通行的天然石区):Cliff 图 (2,3) 是唯一四边可无缝平铺的圆石壁块,
    #   1,3/3,3 边缘带透明缝,2,4 底边带草须。四套 Cliff 的岩石色相同,取一套即可;
    #   第二变体旋转 180° 打散重复。鹅卵石只留给"石砖"(玩家建造)与挖空后的石地。
    cliff = read_png(CF, "Cute_Fantasy/Tiles/Cliff/Stone_Cliff_1_Tile.png")
    # 图集布局(48 格):0-3 草地底色(色系 0-3)/ 4-15 草丛点缀(每色系 3 个)/
    #   16-17 鹅卵石(第二变体旋转 90°)/ 18-19 木地板内部块(9,7)/ 20-21 岩壁(+旋转)/
    #   22-37 群系地面 / 38 火把 / 39 床 / 40 木栅栏(后三者透明底,着色器按 edit 码叠加)
    #   / 41 干耕地 / 42 湿耕地(M5)/ 43 工作台 / 44 村庄任务板
    #   / 45 已播种 / 46 幼苗 / 47 成熟土面(N-015b 占位程序化,待美术替换)。
    # 注意 8,7 是同一木地板图案的左边缘块(带暗边),平铺时会出现规则竖缝,必须取内部块。
    stone = tile(cobble, 1, 1)
    rock = tile(cliff, 2, 3)
    # 木地板来自室内 Wood_Floor_Tiles(1,0)/(2,0) 的两套无缝板面;
    # 旧实现误从 Grass_Tiles_1 取块,会把草地/透明块当成木地板。
    wood_floor = read_png(CF, "Cute_Fantasy/Buildings/Houses_Interiors/Wood_Floor_Tiles.png")
    wood_a = tile(wood_floor, 1, 0)
    wood_b = tile(wood_floor, 2, 0)
    # 群系地面(DLC 包):每群系 1 个底色 + 2 个稀疏点缀(遗迹无点缀)。
    # 底色取自各包 blob 图集的纯色/细纹理中块;点缀取透明底的小草丛/碎石块。
    desert = read_png(CFD, "Cute_Fantasy_Desert/Tiles/Desert_Cliff_Tiles_1.png")
    desert_grass = read_png(CFD, "Cute_Fantasy_Desert/Tiles/Desert_Grass.png")
    shroom = read_png(CFS, "Cute_Fantasy_ShroomLands/Tiles/ShroomLands_Grass_Green_Tiles.png")
    volcano = read_png(CFV, "Cute_Fantasy_Volcano/Tiles/Volcano_Tiles.png")
    snow = read_png(CFX, "Cute_Fantasy_Christmass/Decorations/Christmass_Grass.png")
    autumn = read_png(CFH, "Cute_Fantasy_Halloween/Decorations/Autumn_TileSet.png")
    dungeon = read_png(CFDun, "Cute_Fantasy_Dungeons/Dungeon_1/Dungeon_1.png")
    biome_tiles = [
        tile(desert, 11, 5), tile(desert_grass, 0, 3), tile(desert_grass, 1, 3),       # 22-24 沙漠
        tile(shroom, 1, 1), tile(shroom, 0, 3), tile(shroom, 2, 3),                     # 25-27 蘑菇地
        tile(volcano, 12, 3), tile(volcano, 5, 6), tile(volcano, 4, 7),                 # 28-30 火山
        tile(snow, 5, 4), tile(snow, 0, 3), tile(snow, 1, 3),                           # 31-33 雪原
        tile(autumn, 2, 3), tile(autumn, 0, 3), tile(autumn, 1, 3),                     # 34-36 秋林
        tile(dungeon, 10, 0),                                                           # 37 遗迹
    ]
    # 玩家放置道具(38-40):单格 16px,透明底;着色器按 edit 码叠加到地面之上。
    torch_sheet = read_png(
        CF, "Cute_Fantasy/Outdoor decoration/Outdoor_Decor_Animations/Other_Animations/Torch_small_anim.png")
    beds = read_png(CF, "Cute_Fantasy/Buildings/House_Decor/Beds.png")
    fences = read_png(CF, "Cute_Fantasy/Outdoor decoration/Fences.png")
    anvil_sheet = read_png(CF, "Cute_Fantasy/Buildings/House_Decor/Anvil_Anim.png")
    signs_sheet = read_png(CF, "Cute_Fantasy/Outdoor decoration/Signs.png")
    prop_tiles = [tile(torch_sheet, 0, 0), tile(beds, 0, 0), tile(fences, 1, 1)]  # 38-40
    # 耕地(M5/N-015b):素材包只有纯土块(2,1),在其上程序化叠 4 行垄沟;
    #   41 干翻耕 / 42 湿翻耕 / 45 已播种 / 46 幼苗 / 47 成熟土面。
    #   45-47 是**占位**程序化纹理,索引必须与 terrain.gdshader 常量一致。
    farmland = read_png(CF, "Cute_Fantasy/Tiles/FarmLand/FarmLand_Tile.png")
    farmland_wet = read_png(CF, "Cute_Fantasy/Tiles/FarmLand/FarmLand_Wet_Tile.png")
    farm_dry = farmland_furrows(tile(farmland, 2, 1), wet=False)
    farm_wet = farmland_furrows(tile(farmland_wet, 2, 1), wet=True)
    farmland_tiles = [
        farm_dry, farm_wet,             # 41-42 翻耕干/湿
    ]
    placeable_tiles = [tile(anvil_sheet, 0, 0), quest_board_tile(signs_sheet)]  # 43-44
    farmland_states = [
        farmland_seeded(farm_dry),      # 45 已播种
        farmland_seedling(farm_dry),    # 46 幼苗
        farmland_mature(farm_dry),      # 47 成熟
    ]
    tiles = bases + clumps + [stone, stone.rotate(90), wood_a, wood_b, rock, rock.rotate(180)] \
        + biome_tiles + prop_tiles + farmland_tiles + placeable_tiles + farmland_states
    sheet = Image.new("RGBA", (16 * len(tiles), 16), (0, 0, 0, 0))
    for i, t in enumerate(tiles):
        sheet.alpha_composite(t, (i * 16, 0))
    out = ensure("terrain", "terrain_atlas.png")
    sheet.save(out)
    print("terrain_atlas", sheet.size, out)


# 物品图标:16px 单格,来源 = 图标包 "all" 网格 (行, 列) 或单图文件;床/木栅栏取地形图集同名瓦片。
# 工具图标按 tool_type 取 Cute Fantasy 工具包的同形状帧,禁止再用 UI_Icons 的扳手帧顶替。
ITEM_ICON_SOURCES = {
    "workbench": (CF, "Cute_Fantasy/Buildings/House_Decor/Anvil_Anim.png", 0, 0),
    # (行, 列):Food_all 第 1 行第 2 列是奶酪,面包在 (1,4) 的圆面包。
    "bread": (CFIFood, "Cute_Fantasy_Icons_Food/16x16/Food_all_16x16.png", 1, 4),
    "flour": (CFIFarm, "Cute_Fantasy_Icons_Farming/16x16/Farming_all_16x16.png", 5, 8),
    "torch": (CFIFree, "Cute_Fantasy_Icons_Free/16x16/Free_Icons_all_16x16.png", 7, 5),
    "bow": (CFIFree, "Cute_Fantasy_Icons_Free/16x16/Free_Icons_all_16x16.png", 5, 2),
    "arrow": (CFIFree, "Cute_Fantasy_Icons_Free/16x16/Free_Icons_all_16x16.png", 5, 3),
    "baked_potato": (CFIFarm, "Cute_Fantasy_Icons_Farming/16x16/Farming_all_16x16.png", 3, 6),
    "baked_carrot": (CFIFarm, "Cute_Fantasy_Icons_Farming/16x16/Farming_all_16x16.png", 1, 2),
    "stone_pickaxe": (CFITools, "Cute_Fantasy_Icons_Tools/16x16/single_icons_16x16/Tools_16x16_Icon_141.png", 0, 0),
    "iron_pickaxe": (CFITools, "Cute_Fantasy_Icons_Tools/16x16/single_icons_16x16/Tools_16x16_Icon_142.png", 0, 0),
    "stone_axe": (CFITools, "Cute_Fantasy_Icons_Tools/16x16/single_icons_16x16/Tools_16x16_Icon_100.png", 0, 0),
    "iron_axe": (CFITools, "Cute_Fantasy_Icons_Tools/16x16/single_icons_16x16/Tools_16x16_Icon_101.png", 0, 0),
    "stone_shovel": (CFITools, "Cute_Fantasy_Icons_Tools/16x16/single_icons_16x16/Tools_16x16_Icon_161.png", 0, 0),
    "iron_shovel": (CFITools, "Cute_Fantasy_Icons_Tools/16x16/single_icons_16x16/Tools_16x16_Icon_162.png", 0, 0),
    "_tool": (CFITools, "Cute_Fantasy_Icons_Tools/16x16/single_icons_16x16/Tools_16x16_Icon_141.png", 0, 0),
    "watering_can": (NA, "Ninja Adventure - Asset Pack/Items/Tool/WateringCan.png", 0, 0),
    "_food": (NA, "Ninja Adventure - Asset Pack/Items/Food/Onigiri.png", 0, 0),
    "_drink": (NA, "Ninja Adventure - Asset Pack/Items/Potion/WaterPot.png", 0, 0),
    "forge_kit": (CF, "Cute_Fantasy/Buildings/House_Decor/Anvil_Anim.png", 0, 0),
}
# 木地板/石地板必须各有专属图标:两者都曾落到通用 _block(鹅卵石),看起来一模一样。
# 16 = 鹅卵石内部块(石地板),18 = 木地板内部无缝块(19 是第二变体;8/7 带暗边不可用)。
ITEM_ICON_ATLAS = {"bed": 39, "fence": 40, "_block": 16, "stone_floor": 16, "wood_floor": 18}


def _pad_icon(img):
    """小于 16px 的单图居中放进 16×16 透明底;避免左上角贴边。"""
    if img.size == (16, 16):
        return img
    canvas = Image.new("RGBA", (16, 16), (0, 0, 0, 0))
    canvas.alpha_composite(img, ((16 - img.width) // 2, (16 - img.height) // 2))
    return canvas


def build_capture_net_icon():
    """捕捉网:取 Ninja Adventure 网武器的首帧剪影,裁掉大块空白后居中成 16px 图标。"""
    src = read_png(NA, "Ninja Adventure - Asset Pack/Actor/CharacterAnimated/Weapon/Net.png")
    frame = src.crop((0, 0, 64, 64)).convert("RGBA")
    box = frame.getbbox()
    if box is None:
        raise SystemExit("捕捉网素材为空:Net.png 首帧")
    img = frame.crop(box)
    if img.width > 16 or img.height > 16:
        img = img.resize((min(16, img.width), min(16, img.height)), Image.LANCZOS)
    out = ensure("icons", "items", "capture_net.png")
    _pad_icon(img).save(out)
    print("icon capture_net", out)


def build_item_icons():
    """物品背包图标:assets/icons/items/<物品名>.png(与 ItemIcons.gd 的替身图标目录对齐)。"""
    for name, (zip_path, member, row, col) in ITEM_ICON_SOURCES.items():
        img = read_png(zip_path, member).crop((col * 16, row * 16, col * 16 + 16, row * 16 + 16))
        out = ensure("icons", "items", name + ".png")
        _pad_icon(img).save(out)
        print("icon", name, out)
    atlas = Image.open(ensure("terrain", "terrain_atlas.png")).convert("RGBA")
    for name, idx in ITEM_ICON_ATLAS.items():
        out = ensure("icons", "items", name + ".png")
        atlas.crop((idx * 16, 0, idx * 16 + 16, 16)).save(out)
        print("icon", name, "terrain tile", idx, out)
    build_capture_net_icon()


UI_DIR = "Cute_Fantasy_UI/UI/"
UI_FILES = [
    "UI_Premade", "UI_Buttons", "UI_Frames", "UI_Icons", "UI_Bars",
    "UI_Selectors", "UI_Sliders", "UI_Ribbons", "UI_Pop_Up",
    "UI_Button_Icons", "Book_UI", "Loading_Icon",
]


def build_ui_assets():
    """复制 UI 图集到 assets/ui/,并输出 2x 最近邻放大版(UI 统一按 2x 绘制)。"""
    with zipfile.ZipFile(CFU) as zf:
        for name in UI_FILES:
            img = Image.open(io.BytesIO(zf.read(UI_DIR + name + ".png"))).convert("RGBA")
            img.save(ensure("ui", name.lower() + ".png"))
            big = img.resize((img.width * 2, img.height * 2), Image.NEAREST)
            out = ensure("ui", name.lower() + "_2x.png")
            big.save(out)
            print("ui", name, img.size, "->", out)


def copy_character(zip_path, member, name):
    img = read_png(zip_path, member)
    out = ensure("characters", name)
    img.save(out)
    print("character", name, img.size, out)


def copy_audio(zip_path, members):
    with zipfile.ZipFile(zip_path) as zf:
        for member, out_name in members:
            data = zf.read(member)
            out = ensure("audio", out_name)
            with open(out, "wb") as f:
                f.write(data)
            print("audio", out_name, len(data))


def copy_font(zip_path, member, name):
    with zipfile.ZipFile(zip_path) as zf:
        data = zf.read(member)
    out = ensure("fonts", name)
    with open(out, "wb") as f:
        f.write(data)
    print("font", name, len(data), out)


def main():
    os.makedirs(DST, exist_ok=True)
    build_terrain_atlas()
    if "--terrain-only" in sys.argv:
        return
    build_item_icons()
    build_gatherable_atlas()
    build_crop_atlas()
    build_ui_assets()
    # 玩家可选外观:贴图由本脚本复制;assets/characters/player_sprites.json 手工维护
    # (handle 会写入存档,必须稳定,故不自动生成)。
    copy_character(CFC, "Cute_Fantasy_Characters/Knights/Swordman.png", "swordman.png")
    copy_character(CFC, "Cute_Fantasy_Characters/Knights/Spearman.png", "spearman.png")
    copy_character(CFC, "Cute_Fantasy_Characters/Knights/Archer.png", "archer.png")
    copy_character(CFC, "Cute_Fantasy_Characters/Knights/Templar.png", "templar.png")
    copy_character(CFC, "Cute_Fantasy_Characters/Orcs/Orc_Archer.png", "orc_archer.png")
    copy_character(CFC, "Cute_Fantasy_Characters/Goblins/Goblin_Maceman.png", "goblin.png")
    copy_character(CFC, "Cute_Fantasy_Characters/Goblins/Goblin_Spearman.png", "goblin_spearman.png")
    copy_font(CFU, "Cute_Fantasy_UI/Fonts/CuteFantasy-5x9.ttf", "CuteFantasy-5x9.ttf")
    copy_audio(NA, [
        ("Ninja Adventure - Asset Pack/Audio/Sounds/Whoosh & Slash/Slash.wav", "slash.wav"),
        ("Ninja Adventure - Asset Pack/Audio/Sounds/Hit & Impact/Hit3.wav", "hit.wav"),
        ("Ninja Adventure - Asset Pack/Audio/Sounds/Hit & Impact/Impact4.wav", "chop.wav"),
        ("Ninja Adventure - Asset Pack/Audio/Sounds/Hit & Impact/Impact2.wav", "mine.wav"),
        ("Ninja Adventure - Asset Pack/Audio/Sounds/Elemental/Fireball.wav", "fireball.wav"),
        ("Ninja Adventure - Asset Pack/Audio/Sounds/Bonus/Coin.wav", "coin.wav"),
        ("Ninja Adventure - Asset Pack/Audio/Sounds/Bonus/Bonus2.wav", "pickup.wav"),
        ("Ninja Adventure - Asset Pack/Audio/Sounds/Magic & Skill/Heal2.wav", "heal.wav"),
        ("Ninja Adventure - Asset Pack/Audio/Jingles/LevelUp1.wav", "levelup.wav"),
        ("Ninja Adventure - Asset Pack/Audio/Jingles/GameOver.wav", "gameover.wav"),
        ("Ninja Adventure - Asset Pack/Audio/Musics/1 - Adventure Begin.ogg", "theme.ogg"),
    ])


if __name__ == "__main__":
    main()
