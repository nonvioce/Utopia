#!/usr/bin/env python3
# -*- coding: utf-8 -*-
r"""
生成素材清单文档(重新扫描 素材/ 下所有压缩包)。

输出:../文档/素材清单.md
  - 每个压缩包一节,按目录分组,每个文件一个勾选框;
  - [x] 表示已由 tools/build_assets.py 装配进 assets/ 并被游戏引用,
    备注里写用途;[ ] 表示尚未使用。
  - 顶部有总览与"已用素材速查"。

用法:
  python -I Utopia/tools/gen_asset_manifest.py
  UTOPIA_ASSET_SRC=Y:\素材 python -I Utopia/tools/gen_asset_manifest.py

素材包增删/换用后重跑本脚本即可;素材本体不入库(.gitignore)。
"""
import datetime
import os
import re
import zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
_default_src = r"Y:\素材"
if not os.path.isdir(_default_src):
    _default_src = os.path.join(ROOT, "素材")
SRC = os.environ.get("UTOPIA_ASSET_SRC", _default_src)
OUT = os.path.join(ROOT, "文档", "素材清单.md")

# 超过该文件数的包只按目录汇总,避免图标库把清单撑到 MB 级。
SUMMARY_FILE_LIMIT = 800

# ==================== 已用素材映射(路径 → 用途) ====================
# 与 tools/build_assets.py 保持同步;新增装配项时在这里补一行。
USED = {
    # ---- 地形 ----
    "Cute_Fantasy/Tiles/Grass/Grass_1_Middle.png": "草地图集 色系 0 底色(春/标准绿)",
    "Cute_Fantasy/Tiles/Grass/Grass_2_Middle.png": "草地图集 色系 1 底色(夏/亮绿)",
    "Cute_Fantasy/Tiles/Grass/Grass_3_Middle.png": "草地图集 色系 2 底色(秋/橄榄)",
    "Cute_Fantasy/Tiles/Grass/Grass_4_Middle.png": "草地图集 色系 3 底色(冬/冷青)",
    "Cute_Fantasy/Tiles/Grass/Grass_Tiles_1.png": "草地图集 色系 0 点缀 (5,9)(6,9)(7,9)+木地板 (9,7)",
    "Cute_Fantasy/Tiles/Grass/Grass_Tiles_2.png": "草地图集 色系 1 点缀 (5,9)(6,9)(7,9)",
    "Cute_Fantasy/Tiles/Grass/Grass_Tiles_3.png": "草地图集 色系 2 点缀 (5,9)(6,9)(7,9)",
    "Cute_Fantasy/Tiles/Grass/Grass_Tiles_4.png": "草地图集 色系 3 点缀 (5,9)(6,9)(7,9)",
    "Cute_Fantasy/Tiles/Cobble_Road/Cobble_Road_1.png": "草地图集 鹅卵石瓦片 (1,1)+旋转(石砖/挖空石地)",
    "Cute_Fantasy/Tiles/Cliff/Stone_Cliff_1_Tile.png": "草地图集 岩壁瓦片 (2,3)+180°(天然不可通行石区)",
    # ---- 群系地面(DLC) ----
    "Cute_Fantasy_Desert/Tiles/Desert_Cliff_Tiles_1.png": "地形图集 沙漠地面 (11,5)",
    "Cute_Fantasy_Desert/Tiles/Desert_Grass.png": "地形图集 沙漠草点缀 (0,3)(1,3)",
    "Cute_Fantasy_ShroomLands/Tiles/ShroomLands_Grass_Green_Tiles.png": "地形图集 蘑菇地地面 (1,1)+点缀 (0,3)(2,3)",
    "Cute_Fantasy_Volcano/Tiles/Volcano_Tiles.png": "地形图集 火山地面 (12,3)+碎石点缀 (5,6)(4,7)",
    "Cute_Fantasy_Christmass/Decorations/Christmass_Grass.png": "地形图集 雪原地面 (5,4)+雪簇点缀 (0,3)(1,3)",
    "Cute_Fantasy_Halloween/Decorations/Autumn_TileSet.png": "地形图集 秋林地面 (2,3)+落叶点缀 (0,3)(1,3)",
    "Cute_Fantasy_Dungeons/Dungeon_1/Dungeon_1.png": "地形图集 遗迹地面 (10,0)",
    "Cute_Fantasy/Tiles/Water/Water_Middle.png": "采集物图集 泉水(水面底)",
    # ---- 作物 ----
    "Cute_Fantasy/Crops/Crops.png": "作物图集 22 种作物 7 帧 + 野生作物",
    "Cute_Fantasy/Crops/Berries.png": "采集物图集 浆果/蓝莓灌木",
    "Cute_Fantasy/Crops/Apple_Tree.png": "采集物图集 苹果树",
    "Cute_Fantasy/Crops/Cherry_Tree.png": "采集物图集 樱桃树",
    "Cute_Fantasy/Crops/Pear_Tree.png": "采集物图集 梨树",
    "Cute_Fantasy/Crops/Peach_Tree.png": "采集物图集 桃树",
    "Cute_Fantasy/Crops/Grapes_Bower.png": "采集物图集 葡萄棚",
    # ---- 室外装饰 ----
    "Cute_Fantasy/Outdoor decoration/Outdoor_Decor.png": "采集物图集 倒木/树桩/灌木/草药/薰衣草/巨岩",
    "Cute_Fantasy/Outdoor decoration/Ores.png": "采集物图集 8 种金属/宝石矿脉",
    "Cute_Fantasy/Outdoor decoration/Flowers.png": "采集物图集 5 种花",
    "Cute_Fantasy/Outdoor decoration/Nests.png": "采集物图集 鸟巢",
    "Cute_Fantasy/Outdoor decoration/Outdoor_Decor_Animations/Rock_Animations/Rock_1_Anim.png": "采集物图集 燧石",
    "Cute_Fantasy/Outdoor decoration/Outdoor_Decor_Animations/Rock_Animations/Rock_9_Anim.png": "采集物图集 煤矿",
    "Cute_Fantasy/Outdoor decoration/Outdoor_Decor_Animations/Muschroom_Animations/muschroom_1_Anim.png": "采集物图集 红蘑菇",
    "Cute_Fantasy/Outdoor decoration/Outdoor_Decor_Animations/Muschroom_Animations/muschroom_3_Anim.png": "采集物图集 发光蘑菇",
    "Cute_Fantasy/Outdoor decoration/Outdoor_Decor_Animations/Muschroom_Animations/muschroom_5_Anim.png": "采集物图集 紫蘑菇",
    "Cute_Fantasy/Outdoor decoration/Outdoor_Decor_Animations/Muschroom_Animations/muschroom_7_Anim.png": "采集物图集 棕蘑菇",
    "Cute_Fantasy/Outdoor decoration/Outdoor_Decor_Animations/Muschroom_Animations/muschroom_8_Anim.png": "采集物图集 松露",
    "Cute_Fantasy/Outdoor decoration/Outdoor_Decor_Animations/Water_Decor_Animations/Water_Plants/Cattail_1_Anim.png": "采集物图集 泉水香蒲",
    # ---- 树 ----
    "Cute_Fantasy/Trees/Small_Oak_Tree.png": "采集物图集 小橡树",
    "Cute_Fantasy/Trees/Medium_Oak_Tree.png": "采集物图集 中橡树",
    "Cute_Fantasy/Trees/Big_Oak_Tree.png": "采集物图集 大橡树",
    "Cute_Fantasy/Trees/Small_Birch_Tree.png": "采集物图集 小桦树",
    "Cute_Fantasy/Trees/Medium_Birch_Tree.png": "采集物图集 中桦树",
    "Cute_Fantasy/Trees/Big_Birch_Tree.png": "采集物图集 大桦树",
    "Cute_Fantasy/Trees/Small_Spruce_Tree.png": "采集物图集 小云杉",
    "Cute_Fantasy/Trees/Medium_Spruce_Tree.png": "采集物图集 中云杉",
    "Cute_Fantasy/Trees/Big_Spruce_tree.png": "采集物图集 大云杉",
    "Cute_Fantasy/Trees/Big_Fruit_Tree.png": "采集物图集 野果树",
    "Cute_Fantasy/Animals/Bee/Bee_Hive.png": "采集物图集 蜂巢",
    # ---- 角色 ----
    "Cute_Fantasy_Characters/Knights/Swordman.png": "assets/characters/swordman.png 玩家",
    "Cute_Fantasy_Characters/Goblins/Goblin_Maceman.png": "assets/characters/goblin.png 哥布林",
    # ---- UI ----
    "Cute_Fantasy_UI/Fonts/CuteFantasy-5x9.ttf": "assets/fonts/CuteFantasy-5x9.ttf 像素字体",
    "Cute_Fantasy_UI/UI/UI_Premade.png": "assets/ui 背包/快捷栏/三属性条预制面板",
    "Cute_Fantasy_UI/UI/Book_UI.png": "assets/ui 书页九宫格面板边框",
    "Cute_Fantasy_UI/UI/UI_Buttons.png": "assets/ui 主菜单/暂停菜单按钮",
    "Cute_Fantasy_UI/UI/UI_Icons.png": "assets/ui 物品/界面图标",
    "Cute_Fantasy_UI/UI/UI_Bars.png": "assets/ui 血蓝/经验条(备用)",
    "Cute_Fantasy_UI/UI/UI_Frames.png": "assets/ui 方形边框(备用)",
    "Cute_Fantasy_UI/UI/UI_Selectors.png": "assets/ui 选择角标(备用)",
    "Cute_Fantasy_UI/UI/UI_Sliders.png": "assets/ui 滑条(备用)",
    "Cute_Fantasy_UI/UI/UI_Ribbons.png": "assets/ui 缎带(备用)",
    "Cute_Fantasy_UI/UI/UI_Pop_Up.png": "assets/ui 弹窗(备用)",
    "Cute_Fantasy_UI/UI/UI_Button_Icons.png": "assets/ui 按钮图标(备用)",
    "Cute_Fantasy_UI/UI/Loading_Icon.png": "assets/ui 加载图标(备用)",
    # ---- DLC:ShroomLands ----
    "Cute_Fantasy_ShroomLands/Props/Mushrooms_Blue.png": "采集物图集 巨型蓝蘑菇",
    "Cute_Fantasy_ShroomLands/Props/Mushrooms_Red.png": "采集物图集 巨型红蘑菇",
    "Cute_Fantasy_ShroomLands/Props/Mushrooms_Brown.png": "采集物图集 巨型棕蘑菇",
    "Cute_Fantasy_ShroomLands/Props/Shroomlands_Rocks.png": "采集物图集 蘑菇岩晶矿",
    # ---- DLC:Volcano ----
    "Cute_Fantasy_Volcano/Volcano_Props/Volcano_Rocks.png": "采集物图集 黑曜石矿",
    "Cute_Fantasy_Volcano/Volcano_Props/Volcano_Plants.png": "采集物图集 火/霜花",
    # ---- 物品图标(工具/食物/饮品/捕捉网) ----
    "Cute_Fantasy_Icons_Tools/16x16/single_icons_16x16/Tools_16x16_Icon_141.png": "assets/icons/items 石镐(工具兜底)",
    "Cute_Fantasy_Icons_Tools/16x16/single_icons_16x16/Tools_16x16_Icon_142.png": "assets/icons/items 铁镐",
    "Cute_Fantasy_Icons_Tools/16x16/single_icons_16x16/Tools_16x16_Icon_100.png": "assets/icons/items 石斧",
    "Cute_Fantasy_Icons_Tools/16x16/single_icons_16x16/Tools_16x16_Icon_101.png": "assets/icons/items 铁斧",
    "Cute_Fantasy_Icons_Tools/16x16/single_icons_16x16/Tools_16x16_Icon_161.png": "assets/icons/items 石铲",
    "Cute_Fantasy_Icons_Tools/16x16/single_icons_16x16/Tools_16x16_Icon_162.png": "assets/icons/items 铁铲",
    "Cute_Fantasy_Icons_Food/16x16/Food_all_16x16.png": "assets/icons/items 面包图标",
    "Cute_Fantasy_Icons_Farming/16x16/Farming_all_16x16.png": "assets/icons/items 烤土豆/烤胡萝卜/面粉图标",
    "Cute_Fantasy_Icons_Free/16x16/Free_Icons_all_16x16.png": "assets/icons/items 火把/弓/箭图标",
    "Ninja Adventure - Asset Pack/Items/Tool/WateringCan.png": "assets/icons/items 浇水壶图标",
    "Ninja Adventure - Asset Pack/Items/Food/Onigiri.png": "assets/icons/items 食物兜底图标",
    "Ninja Adventure - Asset Pack/Items/Potion/WaterPot.png": "assets/icons/items 饮品兜底图标",
    "Ninja Adventure - Asset Pack/Actor/CharacterAnimated/Weapon/Net.png": "assets/icons/items 捕捉网图标",
    # ---- 音频(Ninja Adventure) ----
    "Ninja Adventure - Asset Pack/Audio/Sounds/Whoosh & Slash/Slash.wav": "assets/audio/slash.wav 挥砍",
    "Ninja Adventure - Asset Pack/Audio/Sounds/Hit & Impact/Hit3.wav": "assets/audio/hit.wav 受击",
    "Ninja Adventure - Asset Pack/Audio/Sounds/Hit & Impact/Impact4.wav": "assets/audio/chop.wav 砍伐",
    "Ninja Adventure - Asset Pack/Audio/Sounds/Hit & Impact/Impact2.wav": "assets/audio/mine.wav 采矿",
    "Ninja Adventure - Asset Pack/Audio/Sounds/Elemental/Fireball.wav": "assets/audio/fireball.wav 火球",
    "Ninja Adventure - Asset Pack/Audio/Sounds/Bonus/Coin.wav": "assets/audio/coin.wav 金币",
    "Ninja Adventure - Asset Pack/Audio/Sounds/Bonus/Bonus2.wav": "assets/audio/pickup.wav 拾取",
    "Ninja Adventure - Asset Pack/Audio/Sounds/Magic & Skill/Heal2.wav": "assets/audio/heal.wav 治疗",
    "Ninja Adventure - Asset Pack/Audio/Jingles/LevelUp1.wav": "assets/audio/levelup.wav 升级",
    "Ninja Adventure - Asset Pack/Audio/Jingles/GameOver.wav": "assets/audio/gameover.wav 死亡",
    "Ninja Adventure - Asset Pack/Audio/Musics/1 - Adventure Begin.ogg": "assets/audio/theme.ogg 背景乐",
}

# 素材包的用途说明(总览表)。
PACK_NOTES = {
    "Cute_Fantasy.zip": "主素材包:地形/采集物/作物/树/装饰",
    "Cute_Fantasy_Characters.zip": "角色(玩家/哥布林等)",
    "Cute_Fantasy_UI.zip": "UI 与字体",
    "Cute_Fantasy_Icons_Armor.zip": "图标库:护甲",
    "Cute_Fantasy_Icons_Farming.zip": "图标库:农业",
    "Cute_Fantasy_Icons_Food.zip": "图标库:食物",
    "Cute_Fantasy_Icons_Free.zip": "图标库:免费样例",
    "Cute_Fantasy_Icons_Monster_Drops.zip": "图标库:怪物掉落",
    "Cute_Fantasy_Icons_Potions.zip": "图标库:药水",
    "Cute_Fantasy_Icons_Premium.zip": "图标库:高级合集",
    "Cute_Fantasy_Icons_Resources.zip": "图标库:资源",
    "Cute_Fantasy_Icons_Tools.zip": "图标库:工具",
    "Cute_Fantasy_Icons_Treasure&Keys.zip": "图标库:宝物与钥匙",
    "Cute_Fantasy_Icons_Weapons.zip": "图标库:武器",
    "Cute_Fantasy_ShroomLands.zip": "DLC:蘑菇之地(珍稀采集物)",
    "Cute_Fantasy_Volcano.zip": "DLC:火山(珍稀采集物)",
    "Cute_Fantasy_Christmas.zip": "DLC:圣诞(未规划)",
    "Cute_Fantasy_Desert.zip": "DLC:沙漠(未规划)",
    "Cute_Fantasy_Dungeons.zip": "DLC:地牢(未规划)",
    "Cute_Fantasy_Halloween.zip": "DLC:万圣节(未规划)",
    "Cute_Fantasy_MilitaryCamp.zip": "DLC:军营(未规划)",
    "Ninja Adventure - Asset Pack.zip": "综合包:音效/音乐/角色/物品/UI/背景",
    "Kenney_Tiny_Farm_CC0.zip": "农场主素材:16×16 地块/作物/牲畜/建筑/围栏",
    "Kenney_Tiny_Town_CC0.zip": "村庄外景:16×16 房屋/道路/水域/城堡",
    "Kenney_Roguelike_RPG_Pack_CC0.zip": "综合 RPG:16×16 图集/示例地图/室内外",
    "Kenney_RPG_Audio_CC0.zip": "RPG 音效:51 个开门/金币/金属等",
}

# 已知素材包的许可与来源(写入每个包的小节标题下)。
PACK_LICENSES = {
    "Ninja Adventure - Asset Pack.zip": (
        "CC0-1.0", "可商用/可修改/无需署名",
        "https://pixel-boy.itch.io/ninja-adventure-asset-pack"),
    "Kenney_Tiny_Farm_CC0.zip": (
        "CC0-1.0", "可商用/可修改/无需署名",
        "https://kenney.nl/assets/tiny-farm"),
    "Kenney_Tiny_Town_CC0.zip": (
        "CC0-1.0", "可商用/可修改/无需署名",
        "https://kenney.nl/assets/tiny-town"),
    "Kenney_Roguelike_RPG_Pack_CC0.zip": (
        "CC0-1.0", "可商用/可修改/无需署名",
        "https://kenney.nl/assets/roguelike-rpg-pack"),
    "Kenney_RPG_Audio_CC0.zip": (
        "CC0-1.0", "可商用/可修改/无需署名",
        "https://kenney.nl/assets/rpg-audio"),
}

# 外部开源资产(不含大体积压缩包的字体/已装配资源也记录在这里)。
EXTERNAL_ASSETS = [
    ("Ark Pixel 12px monospaced zh_hans", "2026.11.10", "SIL OFL 1.1", "✅",
     "全 UI 中文像素字体;缺字回退系统字体",
     "https://github.com/TakWolf/ark-pixel-font",
     "已入库 `Utopia/assets/fonts/ArkPixel-OFL.txt`"),
    ("Kenney Tiny Farm", "1.0 (2026)", "CC0-1.0", "✅",
     "16×16 农场主素材:地块/作物生长/牲畜/建筑/围栏",
     "https://kenney.nl/assets/tiny-farm",
     "`Kenney_Tiny_Farm_CC0.zip`"),
    ("Kenney Tiny Town", "1.1 (2023)", "CC0-1.0", "✅",
     "16×16 村庄外景:房屋/道路/水域/城堡",
     "https://kenney.nl/assets/tiny-town",
     "`Kenney_Tiny_Town_CC0.zip`"),
    ("Kenney Roguelike/RPG Pack", "1.0 (2015)", "CC0-1.0", "✅",
     "16×16 综合 RPG:地面/城镇/室内/道具/UI,1700 瓦片",
     "https://kenney.nl/assets/roguelike-rpg-pack",
     "`Kenney_Roguelike_RPG_Pack_CC0.zip`"),
    ("Kenney RPG Audio", "1.0 (2014)", "CC0-1.0", "✅",
     "51 个 RPG 音效:开门/金币/金属/衣物等",
     "https://kenney.nl/assets/rpg-audio",
     "`Kenney_RPG_Audio_CC0.zip`"),
    ("Ninja Adventure Asset Pack", "—", "CC0-1.0", "✅",
     "四方向角色/怪物/UI/VFX/100+ 音效/37 音乐",
     "https://pixel-boy.itch.io/ninja-adventure-asset-pack",
     "`Ninja Adventure - Asset Pack.zip`"),
]

EXTERNAL_NOTES = [
    "> 许可核验日期:2026-11-17(逐个读取包内 `LICENSE.txt` / `README.md`)。",
    "> 上述 CC0 素材均可商用、修改、再分发,无需署名;建议在游戏致谢中注明来源。",
    "> GitHub 原始仓库:Ninja Adventure https://github.com/pixel-boy/NinjaAdventure ;"
    "Kenney 素材没有官方 GitHub,以上为 kenney.nl 官方下载。",
    "> 未收录:Sprout Lands / LimeZu / Mana Seed / Farm RPG 等 itch 免费包——"
    "免费版许可常限制商用或需单独购买授权,使用前逐包核对。",
    "> 注意:GitHub 上带 Sprout Lands / Stardew 素材的仓库,代码的 MIT 许可不覆盖美术素材;"
    "以素材包自身的 LICENSE 为准。",
    "> 除上述素材外,雾/雨/雪/溅水/脚印纹理均由代码或 shader 程序化生成;"
    "工作台/任务板瓦片取自已有 Cute Fantasy(`Anvil_Anim` / `Signs`)。",
]


def natural_key(path):
    return [int(t) if t.isdigit() else t.lower() for t in re.split(r"(\d+)", path)]


def scan():
    packs = []
    for name in sorted(os.listdir(SRC), key=natural_key):
        if not name.endswith(".zip"):
            continue
        with zipfile.ZipFile(os.path.join(SRC, name)) as zf:
            files = sorted((n for n in zf.namelist() if not n.endswith("/")), key=natural_key)
        packs.append((name, files))
    return packs


def group_by_dir(files):
    groups = {}
    for path in files:
        d = os.path.dirname(path) or "."
        groups.setdefault(d, []).append(path)
    return [(d, sorted(paths, key=natural_key)) for d, paths in sorted(
        groups.items(), key=lambda kv: natural_key(kv[0]))]


def pack_root(files):
    """包内统一的顶层目录(用于章节标题去掉冗余前缀);没有统一根时返回 None。"""
    roots = {f.split("/", 1)[0] for f in files if "/" in f}
    if len(roots) == 1 and all("/" in f for f in files):
        return roots.pop()
    return None


def main():
    packs = scan()
    missing = {p for p in USED if not any(p in files for _, files in packs)}
    if missing:
        raise SystemExit("USED 中有素材包里不存在的路径:\n" + "\n".join(sorted(missing)))

    total = sum(len(files) for _, files in packs)
    used_total = sum(1 for _, files in packs for f in files if f in USED)
    today = datetime.date.today().isoformat()

    lines = [
        "# 素材清单",
        "",
        "> 生成：{} · 扫描 `素材/`（{} 个压缩包，{} 个文件）".format(today, len(packs), total),
        "> 勾选：`[x]` = 已装配进 `Utopia/assets/` 并被游戏引用；`[ ]` = 尚未使用。",
        "> 超大包（>{} 个文件）仅按目录汇总，避免清单膨胀。".format(SUMMARY_FILE_LIMIT),
        "> 重新生成：`python -I Utopia/tools/gen_asset_manifest.py`（素材包增删后重跑）。",
        "> 素材本体未入库（`.gitignore`），本文件只记录路径。",
        "",
        "## 总览",
        "",
        "| 素材包 | 文件数 | 已用 | 未用 | 用途 |",
        "|---|---:|---:|---:|---|",
    ]
    for name, files in packs:
        used = sum(1 for f in files if f in USED)
        lines.append("| `{}` | {} | {} | {} | {} |".format(
            name, len(files), used, len(files) - used, PACK_NOTES.get(name, "")))
    lines += ["| **合计** | **{}** | **{}** | **{}** | |".format(
        total, used_total, total - used_total), ""]

    # 外部开源资产(许可与来源;商用前以包内 LICENSE 为准)
    lines += ["## 外部开源资产", "",
              "| 资产 | 版本 | 许可 | 商用 | 用途 | 来源 | 本地文件 |",
              "|---|---|---|---|---|---|---|"]
    for asset, ver, lic, commercial, use, source, local in EXTERNAL_ASSETS:
        lines.append("| {} | {} | {} | {} | {} | {} | {} |".format(
            asset, ver, lic, commercial, use, source, local))
    lines += ["", *EXTERNAL_NOTES, ""]

    # 已用素材速查
    lines += ["## 已用素材速查", "",
              "| 源文件 | 用途 |", "|---|---|"]
    for path in sorted(USED, key=natural_key):
        lines.append("| `{}` | {} |".format(path, USED[path]))
    lines.append("")

    # 逐包明细
    for name, files in packs:
        used = sum(1 for f in files if f in USED)
        root = pack_root(files)
        lines += ["## {}".format(name), "",
                  "> {} 个文件 · 已用 {} · 未用 {}".format(len(files), used, len(files) - used), ""]
        if name in PACK_LICENSES:
            lic, note, src = PACK_LICENSES[name]
            lines += ["> 许可:{} · {} · 来源:{}".format(lic, note, src), ""]
        if len(files) > SUMMARY_FILE_LIMIT:
            counts = {}
            for path in files:
                d = os.path.dirname(path) or "."
                if root and (d == root or d.startswith(root + "/")):
                    d = d[len(root) + 1:]
                d = d or "(根目录)"
                counts[d] = counts.get(d, 0) + 1
            lines += ["> 文件过多,仅按目录汇总(不逐文件列出)。", "",
                      "| 目录 | 文件数 |", "|---|---:|"]
            for d, count in sorted(counts.items(), key=lambda kv: natural_key(kv[0])):
                lines.append("| `{}` | {} |".format(d, count))
            lines.append("")
            continue
        for d, paths in group_by_dir(files):
            # 去掉包根目录前缀,章节标题只保留包内相对目录
            short = d
            if root and (d == root or d.startswith(root + "/")):
                short = d[len(root) + 1:]
            if short in ("", "."):
                short = "(根目录)"
            lines.append("### `{}`".format(short))
            lines.append("")
            for path in paths:
                label = path.split("/")[-1]
                if path in USED:
                    lines.append("- [x] `{}` — {}".format(label, USED[path]))
                else:
                    lines.append("- [ ] `{}`".format(label))
            lines.append("")

    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines).rstrip() + "\n")
    print("素材清单 -> {} ({} 包 / {} 文件 / 已用 {})".format(OUT, len(packs), total, used_total))


if __name__ == "__main__":
    main()
