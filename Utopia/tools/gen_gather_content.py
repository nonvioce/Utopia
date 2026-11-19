#!/usr/bin/env python3
# -*- coding: utf-8 -*-
r"""
采集内容批量生成(M1.5):物品/掉落表/采集物/配方/中文本地化。

设计要点:
- 句柄稳定:既有内容已经写入显式 handle(1..N);本脚本只为新内容分配
  N+1 起的连续句柄,并把 handle 写进每个 JSON。旧存档里的物品/配方/掉落表/
  采集物句柄因此不会因新增内容而漂移。
- 采集物散布基底(草/石)与 WorldCore 的加权散布一致。
- 只写本脚本负责的新文件;不覆盖既有内容文件(除新生成文件自身的重生)。

运行:python -I tools/gen_gather_content.py
然后:python -I tools/build_assets.py
"""
import json
import os

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


def load_dir(table):
    d = os.path.join(ROOT, "data", table)
    rows = {}
    for name in os.listdir(d):
        if not name.endswith(".json"):
            continue
        with open(os.path.join(d, name), encoding="utf-8") as f:
            obj = json.load(f)
        if isinstance(obj, dict):
            rows[obj["id"]] = obj
    return rows


def assign_handles(table, new_ids, prefix):
    """保留既有 handle;新 ID 按字典序占用 max+1 起的连续句柄。"""
    existing = load_dir(table)
    used = {int(o.get("handle", 0)) for o in existing.values() if int(o.get("handle", 0)) > 0}
    next_handle = max(used) + 1 if used else 1
    result = {}
    for suffix in sorted(new_ids):
        full = prefix + suffix
        if full in existing and int(existing[full].get("handle", 0)) > 0:
            result[suffix] = int(existing[full]["handle"])
            continue
        while next_handle in used:
            next_handle += 1
        result[suffix] = next_handle
        used.add(next_handle)
        next_handle += 1
    return result


def write_json(path, obj):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(obj, f, ensure_ascii=False, indent=2)
        f.write("\n")


def merge_existing(path, obj):
    """保留既有 JSON 里本生成器不负责的字段(如 items 的 material/durability、
    gatherables 的 tool_type/hardness)。生成字段覆盖旧值,旧字段不丢失。"""
    if not os.path.exists(path):
        return obj
    with open(path, encoding="utf-8") as f:
        old = json.load(f)
    if isinstance(old, dict):
        old.update(obj)
        return old
    return obj


# ==================== 物品定义 ====================

# suffix, 中文名, 分类, tags, direction, price, heal, stack
ITEMS = []


def add_item(suffix, cn, category="consumable", tags=(), direction="gather",
             price=2, heal=0, stack=99, effects=None,
             tool_tier=0, equip_slot="none", knowledge="", stat_contrib=None, warmth=0):
    ITEMS.append(dict(suffix=suffix, cn=cn, category=category, tags=list(tags),
                      direction=direction, price=price, heal=heal, stack=stack,
                      effects=effects or [], tool_tier=tool_tier, equip_slot=equip_slot,
                      knowledge=knowledge, stat_contrib=stat_contrib or [], warmth=warmth))


def add_seed(suffix, cn, price=3):
    add_item(suffix + "_seed", cn + "种子", tags=["seed"], direction="farm", price=price)


# 果树果实
add_item("apple", "苹果", tags=["edible"], direction="farm", price=4, heal=4)
add_item("cherry", "樱桃", tags=["edible"], direction="farm", price=5, heal=3)
add_item("pear", "梨", tags=["edible"], direction="farm", price=5, heal=4)
add_item("peach", "桃子", tags=["edible"], direction="farm", price=5, heal=4)
add_item("grapes", "葡萄", tags=["edible"], direction="farm", price=6, heal=3)
add_seed("apple", "苹果", 4)
add_seed("cherry", "樱桃", 4)
add_seed("pear", "梨", 4)
add_seed("peach", "桃子", 4)
add_seed("grapes", "葡萄", 4)

# 浆果
add_item("blueberry", "蓝莓", tags=["edible"], direction="farm", price=4, heal=3)
add_item("blackberry", "黑莓", tags=["edible"], direction="farm", price=4, heal=3)
add_item("strawberry", "草莓", tags=["edible"], direction="farm", price=5, heal=3)
add_seed("blueberry", "蓝莓", 3)
add_seed("blackberry", "黑莓", 3)
add_seed("strawberry", "草莓", 3)

# 22 种作物(索引与 Crops.png 一致;17 草莓单独用采集物,21 葡萄复用果物)
CROPS = [
    ("wheat", "小麦"), ("tomato", "番茄"), ("carrot", "胡萝卜"), ("eggplant", "茄子"),
    ("corn", "玉米"), ("pumpkin", "南瓜"), ("turnip", "芜菁"), ("cabbage", "卷心菜"),
    ("cucumber", "黄瓜"), ("chili", "辣椒"), ("red_bell_pepper", "红甜椒"),
    ("yellow_bell_pepper", "黄甜椒"), ("blackberry", "黑莓"), ("broccoli", "西兰花"),
    ("sunflower", "向日葵"), ("onion", "洋葱"), ("potato", "土豆"), ("strawberry", "草莓"),
    ("beet", "甜菜"), ("rutabaga", "芜菁甘蓝"), ("leek", "韭葱"), ("grapes", "葡萄"),
]
CROP_HEAL = {
    "wheat": 0, "tomato": 3, "carrot": 3, "eggplant": 3, "corn": 4, "pumpkin": 6,
    "turnip": 3, "cabbage": 4, "cucumber": 2, "chili": 1, "red_bell_pepper": 3,
    "yellow_bell_pepper": 3, "broccoli": 4, "sunflower": 0, "onion": 2, "potato": 4,
    "beet": 3, "rutabaga": 4, "leek": 3,
}
for suffix, cn in CROPS:
    if suffix in ("blackberry", "strawberry", "grapes"):
        continue  # 果物与种子已在上面统一加入
    edible = suffix not in ("sunflower", "wheat")
    add_item(suffix, cn, tags=["edible"] if edible else [], direction="farm",
             price=4, heal=CROP_HEAL.get(suffix, 0))
    add_seed(suffix, cn, 3)
# 补上草莓/葡萄/黑莓的种子(上面已按分支加过,这里不会重复)
for s, c in (("blackberry", "黑莓"), ("strawberry", "草莓"), ("grapes", "葡萄")):
    if not any(i["suffix"] == s + "_seed" for i in ITEMS):
        add_seed(s, c, 3)

# 树木产物
add_item("acorn", "橡实", price=2, tags=["seed"], direction="gather")
add_item("pinecone", "松果", price=2, tags=["seed"], direction="gather")
add_item("birch_bark", "桦树皮", price=2)
add_item("resin", "树脂", price=5, tags=["fuel"])

# 蘑菇/草药/花
add_item("mushroom", "蘑菇", tags=["edible"], price=4, heal=3)
add_item("red_cap", "红伞菇", tags=["edible"], price=5, heal=2)
add_item("glowcap", "荧光菇", tags=["edible"], price=8, heal=2,
         effects=[{"primitive": "apply_status", "status": "status:regeneration", "duration_ticks": -1}])
add_item("violet_mushroom", "紫晶菇", tags=["edible"], price=6, heal=3)
add_item("truffle", "松露", tags=["edible"], price=20, heal=6)
add_item("wildflower", "野花", price=3)
add_item("herb", "草药", price=6, direction="farm")
add_item("lavender", "薰衣草", price=8)

# 蜂/鸟
add_item("honey", "蜂蜜", tags=["edible"], price=8, heal=4)
add_item("beeswax", "蜂蜡", price=6)
add_item("honeycomb", "蜂巢", price=5)
add_item("feather", "羽毛", price=3)
add_item("egg", "鸟蛋", tags=["edible"], price=6, heal=4)

# 石/矿
add_item("flint", "燧石", direction="tech", price=4)
add_item("clay", "黏土", direction="tech", price=3)
add_item("coal", "煤炭", direction="tech", price=8, tags=["fuel"])
add_item("copper_ore", "铜矿石", direction="tech", price=12)
add_item("gold_ore", "金矿石", direction="tech", price=30)
add_item("crystal", "水晶", direction="tech", price=40)
add_item("amber", "琥珀", direction="tech", price=25)
add_item("emerald", "绿宝石", direction="tech", price=50)
add_item("ruby", "红宝石", direction="tech", price=60)
add_item("amethyst", "紫水晶", direction="tech", price=45)
add_item("copper_ingot", "铜锭", direction="tech", price=25)
add_item("gold_ingot", "金锭", direction="tech", price=70)
add_item("obsidian", "黑曜石", direction="tech", price=25)
add_item("firebloom", "火焰花", direction="gather", price=12)
add_item("frostbloom", "霜焰花", direction="gather", price=12)

# 工具/装备
add_item("iron_pickaxe", "铁镐", category="tool", direction="gather", price=90,
         stack=1, tool_tier=2)
add_item("gem_amulet", "宝石护符", category="equipment", direction="tech", price=150,
         stack=1, equip_slot="accessory", knowledge="knowledge:smithing",
         stat_contrib=[{"stat": "luck", "add": "0.3"}, {"stat": "crit", "add": "0.02"}])

# ==================== 采集物定义 ====================
# id, 中文名, terrain, base, category, tool, prof, respawn, weight, loot, seed
GATHERABLES = []


def add_g(suffix, cn, terrain, base, category, tool, prof, respawn, weight, loot, seed="", sprite=None,
          charges=1, rarity="common"):
    GATHERABLES.append(dict(suffix=suffix, cn=cn, terrain=terrain, base=base,
                            category=category, tool=tool, prof=prof, respawn=respawn,
                            weight=weight, loot=loot, seed=seed, sprite=sprite or suffix,
                            charges=charges, rarity=rarity))


# 石材(石基底)
add_g("rock_boulder", "巨岩", 10, "stone", "vein", 1, 0, 0, 120, "rock_boulder",
      charges=2)
add_g("flint_node", "燧石堆", 11, "stone", "vein", 0, 0, 0, 60, "flint_node")
add_g("coal_deposit", "煤矿", 12, "stone", "vein", 1, 0, 0, 30, "coal_deposit",
      charges=3)
add_g("copper_vein", "铜矿脉", 13, "stone", "vein", 1, 5, 0, 20, "copper_vein",
      charges=3)
add_g("gold_vein", "金矿脉", 14, "stone", "vein", 2, 30, 0, 6, "gold_vein",
      charges=3, rarity="rare")
add_g("emerald_vein", "绿宝石矿脉", 15, "stone", "vein", 2, 50, 0, 3, "emerald_vein",
      charges=3, rarity="rare")
add_g("crystal_vein", "水晶矿脉", 16, "stone", "vein", 2, 50, 0, 3, "crystal_vein",
      charges=3, rarity="rare")
add_g("amber_vein", "琥珀矿脉", 17, "stone", "vein", 2, 30, 0, 4, "amber_vein",
      charges=3, rarity="rare")
add_g("ruby_vein", "红宝石矿脉", 18, "stone", "vein", 2, 50, 0, 2, "ruby_vein",
      charges=3, rarity="rare")
add_g("amethyst_vein", "紫水晶矿脉", 19, "stone", "vein", 2, 50, 0, 2, "amethyst_vein",
      charges=3, rarity="rare")

# 树木(草基底)
add_g("oak_small", "小橡树", 20, "grass", "renewable", 0, 0, 72000, 30, "oak_small",
      charges=2)
add_g("oak_medium", "橡树", 21, "grass", "renewable", 0, 0, 108000, 14, "oak_medium",
      charges=3)
add_g("oak_big", "大橡树", 22, "grass", "renewable", 0, 0, 180000, 3, "oak_big",
      charges=4)
add_g("birch_small", "小桦树", 23, "grass", "renewable", 0, 0, 72000, 26, "birch_small",
      charges=2)
add_g("birch_medium", "桦树", 24, "grass", "renewable", 0, 0, 108000, 12, "birch_medium",
      charges=3)
add_g("birch_big", "大桦树", 25, "grass", "renewable", 0, 0, 180000, 2, "birch_big",
      charges=4)
add_g("spruce_small", "小云杉", 26, "grass", "renewable", 0, 0, 72000, 26, "spruce_small",
      charges=2)
add_g("spruce_medium", "云杉", 27, "grass", "renewable", 0, 0, 108000, 12, "spruce_medium",
      charges=3)
add_g("spruce_big", "大云杉", 28, "grass", "renewable", 0, 0, 180000, 2, "spruce_big",
      charges=4)
add_g("apple_tree", "苹果树", 29, "grass", "renewable", 0, 0, 108000, 8, "apple_tree", "item:apple_seed")
add_g("cherry_tree", "樱桃树", 30, "grass", "renewable", 0, 0, 108000, 8, "cherry_tree", "item:cherry_seed")
add_g("pear_tree", "梨树", 31, "grass", "renewable", 0, 0, 108000, 8, "pear_tree", "item:pear_seed")
add_g("peach_tree", "桃树", 32, "grass", "renewable", 0, 0, 108000, 8, "peach_tree", "item:peach_seed")
add_g("wild_fruit_tree", "野果树", 33, "grass", "renewable", 0, 0, 144000, 6, "wild_fruit_tree",
      rarity="uncommon")
add_g("grapes_bower", "葡萄藤架", 34, "grass", "renewable", 0, 0, 144000, 2, "grapes_bower", "item:grapes_seed",
      rarity="uncommon")

# 倒木/树桩/灌木/浆果
add_g("stump", "树桩", 35, "grass", "renewable", 0, 0, 72000, 25, "stump")
add_g("mushroom_log", "蘑菇倒木", 36, "grass", "renewable", 0, 0, 36000, 20, "mushroom_log")
add_g("bush", "灌木丛", 37, "grass", "renewable", 0, 0, 36000, 60, "bush")
add_g("blueberry_bush", "蓝莓丛", 38, "grass", "renewable", 0, 0, 36000, 30, "blueberry_bush", "item:blueberry_seed")
add_g("strawberry_plant", "野草莓", 39, "grass", "renewable", 0, 0, 36000, 25, "strawberry_plant", "item:strawberry_seed", "crop:17")

# 21 种野生作物(40..60;草莓用上面的 39,葡萄复用 60)
WILD_CROP_TERRAIN = {
    "wheat": 40, "tomato": 41, "carrot": 42, "eggplant": 43, "corn": 44,
    "pumpkin": 45, "turnip": 46, "cabbage": 47, "cucumber": 48, "chili": 49,
    "red_bell_pepper": 50, "yellow_bell_pepper": 51, "blackberry": 52,
    "broccoli": 53, "sunflower": 54, "onion": 55, "potato": 56, "beet": 57,
    "rutabaga": 58, "leek": 59, "grapes": 60,
}
for suffix, cn in CROPS:
    if suffix == "strawberry":
        continue
    add_g("wild_" + suffix, "野" + cn, WILD_CROP_TERRAIN[suffix], "grass", "renewable",
          0, 0, 36000, 6 if suffix == "grapes" else 10, "wild_" + suffix,
          "item:" + suffix + "_seed", "crop:" + str([s for s, _ in CROPS].index(suffix)))

# 花草/草药
add_g("red_flower", "红花", 61, "grass", "renewable", 0, 0, 36000, 15, "red_flower")
add_g("pink_flower", "粉花", 62, "grass", "renewable", 0, 0, 36000, 15, "pink_flower")
add_g("yellow_flower", "黄花", 63, "grass", "renewable", 0, 0, 36000, 15, "yellow_flower")
add_g("purple_flower", "紫花", 64, "grass", "renewable", 0, 0, 36000, 15, "purple_flower")
add_g("blue_flower", "蓝花", 65, "grass", "renewable", 0, 0, 36000, 15, "blue_flower")
add_g("herb_patch", "草药丛", 66, "grass", "renewable", 0, 0, 36000, 30, "herb_patch")
add_g("lavender", "薰衣草丛", 67, "grass", "renewable", 0, 0, 54000, 18, "lavender", rarity="uncommon")

# 蘑菇
add_g("brown_mushroom", "棕蘑菇", 68, "grass", "renewable", 0, 0, 36000, 15, "brown_mushroom")
add_g("red_mushroom", "红伞菇", 69, "grass", "renewable", 0, 0, 36000, 12, "red_mushroom")
add_g("glow_mushroom", "荧光菇", 70, "grass", "renewable", 0, 0, 36000, 8, "glow_mushroom", rarity="uncommon")
add_g("violet_mushroom", "紫晶菇", 71, "grass", "renewable", 0, 0, 36000, 6, "violet_mushroom", rarity="uncommon")
add_g("truffle", "松露", 72, "grass", "renewable", 0, 0, 72000, 4, "truffle", rarity="rare")

# 蜂巢/鸟巢
add_g("beehive", "野蜂巢", 73, "grass", "renewable", 0, 0, 72000, 4, "beehive", rarity="rare")
add_g("bird_nest", "鸟巢", 74, "grass", "renewable", 0, 0, 72000, 3, "bird_nest")

# DLC 珍稀层(Cute Fantasy ShroomLands / Volcano):巨型蘑菇、菌晶、黑曜石、火焰花
add_g("giant_blue_mushroom", "巨型蓝蘑菇", 75, "grass", "renewable", 0, 0, 144000, 2, "giant_blue_mushroom",
      charges=2, rarity="rare")
add_g("giant_red_mushroom", "巨型红蘑菇", 76, "grass", "renewable", 0, 0, 144000, 2, "giant_red_mushroom",
      charges=2, rarity="rare")
add_g("giant_brown_mushroom", "巨型棕蘑菇", 77, "grass", "renewable", 0, 0, 144000, 3, "giant_brown_mushroom",
      charges=2, rarity="rare")
add_g("shroom_crystal_vein", "菌晶矿脉", 78, "stone", "vein", 2, 40, 0, 3, "shroom_crystal_vein",
      charges=3, rarity="uncommon")
add_g("obsidian_vein", "黑曜石矿脉", 79, "stone", "vein", 2, 40, 0, 4, "obsidian_vein",
      charges=3, rarity="uncommon")
add_g("firebloom", "火焰花", 80, "grass", "renewable", 0, 0, 72000, 5, "firebloom")
add_g("frostbloom", "霜焰花", 81, "grass", "renewable", 0, 0, 72000, 5, "frostbloom")

# ==================== 掉落表 ====================
# 一次采集只抽一条(与 LootTable.Roll 语义一致),因此主产物权重 100,副产物更低。
LOOT = {}


def loot(suffix, entries):
    LOOT[suffix] = entries


# 石材
loot("rock_boulder", [("item:stone_ore", 100, 1, 3, False), ("item:flint", 35, 1, 2, False), ("item:clay", 15, 1, 1, False)])
loot("flint_node", [("item:flint", 100, 1, 2, False), ("item:stone_ore", 50, 1, 1, False)])
loot("coal_deposit", [("item:coal", 100, 1, 3, False), ("item:stone_ore", 40, 1, 1, False)])
loot("copper_vein", [("item:copper_ore", 100, 1, 2, False), ("item:stone_ore", 60, 1, 1, False)])
loot("gold_vein", [("item:gold_ore", 100, 1, 2, False), ("item:stone_ore", 40, 1, 1, False)])
for suffix, item in (("emerald_vein", "item:emerald"), ("crystal_vein", "item:crystal"),
                     ("ruby_vein", "item:ruby"), ("amethyst_vein", "item:amethyst")):
    loot(suffix, [(item, 100, 1, 1, False), ("item:stone_ore", 30, 1, 1, False)])
loot("amber_vein", [("item:amber", 100, 1, 2, False), ("item:stone_ore", 30, 1, 1, False)])

# 树木
secondary = {"oak": "item:acorn", "birch": "item:birch_bark", "spruce": "item:pinecone"}
for species in ("oak", "birch", "spruce"):
    for size, wood_max, sec_w, sec_max, fiber in (
            ("small", 2, 35, 1, 20), ("medium", 3, 50, 2, 30), ("big", 5, 70, 3, 40)):
        entries = [("item:wood", 100, 1, wood_max, False), (secondary[species], sec_w, 1, sec_max, False),
                   ("item:fiber", fiber, 1, 2, False)]
        if species == "spruce":
            entries.append(("item:resin", 25, 1, 1, False))
        loot(f"{species}_{size}", entries)

for suffix, fruit, seed in (("apple_tree", "item:apple", "item:apple_seed"),
                            ("cherry_tree", "item:cherry", "item:cherry_seed"),
                            ("pear_tree", "item:pear", "item:pear_seed"),
                            ("peach_tree", "item:peach", "item:peach_seed")):
    loot(suffix, [("item:wood", 100, 1, 2, False), (fruit, 90, 1, 2, False), (seed, 22, 1, 1, True)])
loot("wild_fruit_tree", [("item:wood", 100, 1, 3, False), ("item:apple", 22, 1, 2, False),
                         ("item:cherry", 22, 1, 2, False), ("item:pear", 22, 1, 2, False),
                         ("item:peach", 22, 1, 2, False)])
loot("grapes_bower", [("item:grapes", 100, 1, 3, False), ("item:wood", 60, 1, 2, False),
                      ("item:grapes_seed", 22, 1, 1, True)])

# 倒木/树桩/灌木/浆果
loot("stump", [("item:wood", 80, 1, 2, False), ("item:resin", 25, 1, 1, False), ("item:fiber", 20, 1, 2, False)])
loot("mushroom_log", [("item:wood", 70, 1, 2, False), ("item:mushroom", 80, 1, 2, False), ("item:glowcap", 12, 1, 1, True)])
loot("bush", [("item:fiber", 100, 1, 3, False), ("item:wildflower", 15, 1, 1, False)])
loot("blueberry_bush", [("item:blueberry", 100, 1, 3, False), ("item:fiber", 20, 1, 1, False), ("item:blueberry_seed", 15, 1, 1, True)])
loot("strawberry_plant", [("item:strawberry", 100, 1, 2, False), ("item:strawberry_seed", 15, 1, 1, True)])

# 野生作物
for suffix, cn in CROPS:
    if suffix == "strawberry":
        continue
    count_max = 1 if suffix in ("pumpkin", "sunflower") else 2
    loot("wild_" + suffix, [("item:" + suffix, 100, 1, count_max, False),
                            ("item:" + suffix + "_seed", 22, 1, 1, True)])

# 花草/草药
for suffix in ("red_flower", "pink_flower", "yellow_flower", "purple_flower", "blue_flower"):
    loot(suffix, [("item:wildflower", 100, 1, 2, False), ("item:fiber", 30, 1, 1, False),
                  ("item:herb", 8, 1, 1, True)])
loot("herb_patch", [("item:herb", 100, 1, 2, False), ("item:fiber", 30, 1, 1, False)])
loot("lavender", [("item:lavender", 100, 1, 2, False), ("item:wildflower", 30, 1, 1, False)])

# 蘑菇
loot("brown_mushroom", [("item:mushroom", 100, 1, 2, False)])
loot("red_mushroom", [("item:red_cap", 100, 1, 2, False)])
loot("glow_mushroom", [("item:glowcap", 100, 1, 1, False)])
loot("violet_mushroom", [("item:violet_mushroom", 100, 1, 1, False)])
loot("truffle", [("item:truffle", 100, 1, 1, False)])

# 蜂巢/鸟巢
loot("beehive", [("item:honey", 100, 1, 2, False), ("item:honeycomb", 50, 1, 1, False), ("item:beeswax", 35, 1, 1, False)])
loot("bird_nest", [("item:feather", 100, 1, 2, False), ("item:egg", 60, 1, 1, False)])

# DLC 珍稀层
loot("giant_blue_mushroom", [("item:glowcap", 100, 2, 4, False), ("item:mushroom", 30, 1, 2, False)])
loot("giant_red_mushroom", [("item:red_cap", 100, 2, 4, False), ("item:mushroom", 30, 1, 2, False)])
loot("giant_brown_mushroom", [("item:mushroom", 100, 2, 4, False), ("item:truffle", 12, 1, 1, True)])
loot("shroom_crystal_vein", [("item:crystal", 100, 1, 2, False), ("item:amethyst", 30, 1, 1, False), ("item:emerald", 20, 1, 1, False)])
loot("obsidian_vein", [("item:obsidian", 100, 1, 3, False), ("item:stone_ore", 40, 1, 1, False)])
loot("firebloom", [("item:firebloom", 100, 1, 2, False), ("item:wildflower", 20, 1, 1, False)])
loot("frostbloom", [("item:frostbloom", 100, 1, 2, False), ("item:wildflower", 20, 1, 1, False)])

# ==================== 配方 ====================
RECIPES = [
    dict(suffix="copper_ingot", inputs=[("item:copper_ore", 2), ("item:stone_ore", 1)],
         output=("item:copper_ingot", 1), station="item:forge_kit", knowledge="", ticks=150, direction="tech"),
    dict(suffix="gold_ingot", inputs=[("item:gold_ore", 3), ("item:coal", 1)],
         output=("item:gold_ingot", 1), station="item:forge_kit", knowledge="knowledge:smithing", ticks=240, direction="tech"),
    dict(suffix="iron_pickaxe", inputs=[("item:iron_ingot", 2), ("item:wood", 1)],
         output=("item:iron_pickaxe", 1), station="item:forge_kit", knowledge="knowledge:smithing", ticks=180, direction="gather"),
    dict(suffix="gem_amulet", inputs=[("item:gold_ingot", 1), ("item:ruby", 1), ("item:fiber", 1)],
         output=("item:gem_amulet", 1), station="item:forge_kit", knowledge="knowledge:smithing", ticks=300, direction="tech"),
]

# ==================== 写出 ====================

def main():
    # 物品
    item_ids = [i["suffix"] for i in ITEMS]
    handles = assign_handles("items", item_ids, "item:")
    for spec in ITEMS:
        suffix = spec["suffix"]
        obj = {
            "id": "item:" + suffix,
            "handle": handles[suffix],
            "name_key": "item." + suffix,
            "main_category": spec["category"],
        }
        if spec["tags"]:
            obj["tags"] = spec["tags"]
        obj.update({
            "direction": spec["direction"],
            "stack_size": spec["stack"],
            "tool_tier": spec["tool_tier"],
            "equip_slot": spec["equip_slot"],
            "knowledge_req": spec["knowledge"],
            "price_base": str(spec["price"]),
            "capture_power": 0,
        })
        if spec["effects"]:
            obj["use_effects"] = spec["effects"]
        elif spec["heal"] > 0:
            obj["use_effects"] = [{"primitive": "heal", "value": str(spec["heal"])}]
        if spec["stat_contrib"]:
            obj["stat_contrib"] = spec["stat_contrib"]
        if spec["warmth"]:
            obj["warmth"] = spec["warmth"]
        item_path = os.path.join(ROOT, "data", "items", suffix + ".json")
        write_json(item_path, merge_existing(item_path, obj))

    # 散布完全由 data/biomes/*.json 决定；全局权重归零，防止未来缺表群系乱散。
    for g in GATHERABLES:
        g["weight"] = 0

    # 采集物
    g_ids = [g["suffix"] for g in GATHERABLES]
    g_handles = assign_handles("gatherables", g_ids, "gatherable:")
    for g in GATHERABLES:
        obj = {
            "id": "gatherable:" + g["suffix"],
            "handle": g_handles[g["suffix"]],
            "name_key": "gatherable." + g["suffix"],
            "category": g["category"],
            "scatter_base": g["base"],
            "terrain_id": g["terrain"],
            "tool_tier": g["tool"],
            "proficiency_req": g["prof"],
            "loot_table": "loot:" + g["loot"],
            "respawn_ticks": g["respawn"],
            "seed_item": g["seed"],
            "scatter_weight": g["weight"],
            "harvest_charges": int(g["charges"]),
            "rarity": g["rarity"],
        }
        gather_path = os.path.join(ROOT, "data", "gatherables", g["suffix"] + ".json")
        write_json(gather_path, merge_existing(gather_path, obj))

    # 掉落表
    loot_ids = sorted(LOOT)
    l_handles = assign_handles("loot_tables", loot_ids, "loot:")
    for suffix in loot_ids:
        entries = []
        for item, weight, cmin, cmax, rare in LOOT[suffix]:
            entries.append({
                "item_id": item, "weight": weight, "count_min": cmin, "count_max": cmax,
                "rare": rare, "conditions": [], "nested_table": "",
            })
        write_json(os.path.join(ROOT, "data", "loot_tables", suffix + ".json"),
                   {"id": "loot:" + suffix, "handle": l_handles[suffix], "entries": entries})

    # 配方
    r_ids = [r["suffix"] for r in RECIPES]
    r_handles = assign_handles("recipes", r_ids, "recipe:")
    for r in RECIPES:
        write_json(os.path.join(ROOT, "data", "recipes", r["suffix"] + ".json"), {
            "id": "recipe:" + r["suffix"],
            "handle": r_handles[r["suffix"]],
            "inputs": [{"item": i, "count": c} for i, c in r["inputs"]],
            "output": {"item": r["output"][0], "count": r["output"][1]},
            "station": r["station"],
            "knowledge_req": r["knowledge"],
            "time_ticks": r["ticks"],
            "direction": r["direction"],
        })

    # 中文本地化
    items_zh = {"item:" + i["suffix"]: i["cn"] for i in ITEMS}
    zh_path = os.path.join(ROOT, "assets", "lang", "items_zh.json")
    write_json(zh_path, merge_existing(zh_path, items_zh))
    gatherables_zh = {
        "gatherable:berry_bush": "浆果丛", "gatherable:fallen_log": "倒木",
        "gatherable:ore_vein": "矿脉", "gatherable:spring": "泉水",
    }
    for g in GATHERABLES:
        gatherables_zh["gatherable:" + g["suffix"]] = g["cn"]
    gatherables_zh_path = os.path.join(ROOT, "assets", "lang", "gatherables_zh.json")
    write_json(gatherables_zh_path, merge_existing(gatherables_zh_path, gatherables_zh))

    print(f"items={len(ITEMS)} gatherables={len(GATHERABLES)} loot={len(LOOT)} recipes={len(RECIPES)}")


if __name__ == "__main__":
    main()
