#!/usr/bin/env python3
"""Extract the minimal Cute_Fantasy / Kenney asset set used by the presentation layer.

Usage:
    python3 tools/extract_assets.py <素材目录> <game/assets 目录>

Only image and audio files are read; nothing from the archives is executed.
Audio is transcoded with ffmpeg (ogg -> mono 44.1kHz PCM16 wav) because the
Godot 4.7.2 arm64 headless ogg importer crashes on this host.
"""
from __future__ import annotations

import io
import os
import subprocess
import sys
import zipfile

from PIL import Image

CUTE = "Cute_Fantasy.zip"
UI = "Cute_Fantasy_UI.zip"
ICONS_FARMING = "Cute_Fantasy_Icons_Farming.zip"
RPG_AUDIO = "Kenney_RPG_Audio_CC0.zip"
# Kenney_RPG_Audio 只有短音效与试听拼盘，没有 BGM/雨声；曲目与雨声来自同目录 CC0 包。
NINJA_AUDIO = "Ninja Adventure - Asset Pack.zip"
NINJA_ROOT = "Ninja Adventure - Asset Pack/Audio"

# target relative path -> (archive, member)
FILES = {
    "tiles/grass.png": (CUTE, "Cute_Fantasy/Tiles/Grass/Grass_1_Middle.png"),
    # 草地变体：同一图集四张 16×16 中段砖，TerrainView 按位置哈希选变体。
    "tiles/grass_2.png": (CUTE, "Cute_Fantasy/Tiles/Grass/Grass_2_Middle.png"),
    "tiles/grass_3.png": (CUTE, "Cute_Fantasy/Tiles/Grass/Grass_3_Middle.png"),
    "tiles/grass_4.png": (CUTE, "Cute_Fantasy/Tiles/Grass/Grass_4_Middle.png"),
    "tiles/farmland.png": (CUTE, "Cute_Fantasy/Tiles/FarmLand/FarmLand_Tile.png"),
    "tiles/farmland_wet.png": (CUTE, "Cute_Fantasy/Tiles/FarmLand/FarmLand_Wet_Tile.png"),
    "tiles/road.png": (CUTE, "Cute_Fantasy/Tiles/Cobble_Road/Cobble_Road_1.png"),
    # 土路/草地过渡砖：7×7 blob，按四邻接掩码取 tile（见 ResourceCatalog.RoadTile）。
    "tiles/path_blob.png": (CUTE, "Cute_Fantasy/Tiles/Grass/Grass_Tiles_1_Blob_TEST.png"),
    "tiles/water.png": (CUTE, "Cute_Fantasy/Tiles/Water/Water_Tile_1.png"),
    # 水面中心砖：水岸过渡用 Water_Tile_1 的 3×3 池塘切片，内部大片水面用它。
    "tiles/water_middle.png": (CUTE, "Cute_Fantasy/Tiles/Water/Water_Middle.png"),
    "crops/crops.png": (CUTE, "Cute_Fantasy/Crops/Crops.png"),
    "crops/crops2.png": (CUTE, "Cute_Fantasy/Crops/Crops_2.png"),
    "decor/tree_small.png": (CUTE, "Cute_Fantasy/Trees/Small_Oak_Tree.png"),
    "decor/rock.png": (CUTE,
                       "Cute_Fantasy/Outdoor decoration/Outdoor_Decor_Animations/"
                       "Rock_Animations/Cave_Rock_1_Anim.png"),
    "decor/flowers.png": (CUTE, "Cute_Fantasy/Outdoor decoration/Flowers.png"),
    # 装饰簇素材：木箱/木桶、篱笆、干草垛，按簇摆放（DecorView）。
    "decor/barrels.png": (CUTE, "Cute_Fantasy/Outdoor decoration/barrels.png"),
    "decor/fences.png": (CUTE, "Cute_Fantasy/Outdoor decoration/Fences.png"),
    "decor/hay_bales.png": (CUTE, "Cute_Fantasy/Outdoor decoration/Hay_Bales.png"),
    # 草丛/花丛动画图集第一帧，用于草地细节（128×16 = 8 帧）。
    "decor/grass_tufts.png": (CUTE,
                              "Cute_Fantasy/Outdoor decoration/Outdoor_Decor_Animations/"
                              "Grass_Animations/Grass_1_Anim.png"),
    "decor/flower_tufts.png": (CUTE,
                               "Cute_Fantasy/Outdoor decoration/Outdoor_Decor_Animations/"
                               "Grass_Animations/Flower_Grass_1_Anim.png"),
    "vehicles/minecart.png": (CUTE, "Cute_Fantasy/Outdoor decoration/Minecrats.png"),
    "buildings/barn.png": (CUTE, "Cute_Fantasy/Buildings/Buildings/Unique_Buildings/Barn/Barn_Base_Red.png"),
    "buildings/house.png": (CUTE, "Cute_Fantasy/Buildings/Buildings/Houses/Wood/House_1_Wood_Base_Red.png"),
    "buildings/house2.png": (CUTE, "Cute_Fantasy/Buildings/Buildings/Houses/Wood/House_2_Wood_Base_Red.png"),
    "buildings/coop.png": (CUTE, "Cute_Fantasy/Buildings/Buildings/Unique_Buildings/Coop/Coop_Base_Red.png"),
    "buildings/shed.png": (CUTE, "Cute_Fantasy/Buildings/Buildings/Unique_Buildings/Shed/Shed_Base_Red.png"),
    "buildings/silo.png": (CUTE, "Cute_Fantasy/Buildings/Buildings/Unique_Buildings/Silo/Silo.png"),
    "buildings/windmill.png": (CUTE, "Cute_Fantasy/Buildings/Buildings/Unique_Buildings/Windmill/Windmill.png"),
    "actors/farmer.png": (CUTE, "Cute_Fantasy/NPCs (Premade)/Farmer_Bob.png"),
    "actors/farmer_buba.png": (CUTE, "Cute_Fantasy/NPCs (Premade)/Farmer_Buba.png"),
    "actors/visitor_katy.png": (CUTE, "Cute_Fantasy/NPCs (Premade)/Bartender_Katy.png"),
    "actors/visitor_chloe.png": (CUTE, "Cute_Fantasy/NPCs (Premade)/Chef_Chloe.png"),
    "animals/chicken.png": (CUTE, "Cute_Fantasy/Animals/Chicken/Chicken_01.png"),
    "animals/cow.png": (CUTE, "Cute_Fantasy/Animals/Cow/Cow_01.png"),
    "ui/icons.png": (CUTE, "Cute_Fantasy/Icons/Outline/Food_Icons_Outline.png"),
    "ui/other_icons.png": (CUTE, "Cute_Fantasy/Icons/Outline/Other_Icons_Outline.png"),
    "ui/resources_icons.png": (CUTE, "Cute_Fantasy/Icons/Outline/Resources_Icons_Outline.png"),
    "ui/farming_icons.png": (ICONS_FARMING, "Cute_Fantasy_Icons_Farming/16x16/Farming_all_16x16.png"),
    "ui/premade.png": (UI, "Cute_Fantasy_UI/UI/UI_Premade.png"),
    "ui/font.ttf": (UI, "Cute_Fantasy_UI/Fonts/CuteFantasy-5x9.ttf"),
    # Kenney · RPG Audio（CC0）；语义名由 AudioService 使用。
    # Godot 4.7.2 的 ogg 导入在本机 arm64 headless 下会崩溃，统一转成
    # 44.1kHz / 单声道 / PCM16 wav，源文件仍是包内 ogg。
    "audio/click.wav": (RPG_AUDIO, "Audio/metalClick.ogg"),
    "audio/harvest.wav": (RPG_AUDIO, "Audio/knifeSlice.ogg"),
    "audio/coin.wav": (RPG_AUDIO, "Audio/handleCoins.ogg"),
    "audio/fail.wav": (RPG_AUDIO, "Audio/doorClose_2.ogg"),
    # 循环 BGM 与雨声环境音：Ninja Adventure（CC0，详见 ATTRIBUTION.md）。
    "audio/bgm_day.wav": (NINJA_AUDIO, f"{NINJA_ROOT}/Musics/31 - Sunny.ogg"),
    "audio/bgm_night.wav": (NINJA_AUDIO, f"{NINJA_ROOT}/Musics/5 - Peaceful.ogg"),
    "audio/rain.wav": (NINJA_AUDIO, f"{NINJA_ROOT}/Sounds/Ambient/Rain.wav"),
}

# UI_Premade.png (512x256): the plain bottom bar, used as a 9-slice panel.
PANEL_REGION = (112, 112, 224, 128)

# Market_Stalls.png: four 48x48 stalls; take the red/white one for the shop.
STALL_REGION = (0, 0, 48, 48)


def main() -> int:
    if len(sys.argv) != 3:
        print(__doc__)
        return 2
    src, dst = sys.argv[1], sys.argv[2]
    archives = {
        CUTE: zipfile.ZipFile(os.path.join(src, CUTE)),
        UI: zipfile.ZipFile(os.path.join(src, UI)),
        ICONS_FARMING: zipfile.ZipFile(os.path.join(src, ICONS_FARMING)),
        RPG_AUDIO: zipfile.ZipFile(os.path.join(src, RPG_AUDIO)),
        NINJA_AUDIO: zipfile.ZipFile(os.path.join(src, NINJA_AUDIO)),
    }
    for rel, (archive, member) in FILES.items():
        out = os.path.join(dst, rel)
        os.makedirs(os.path.dirname(out), exist_ok=True)
        data = archives[archive].read(member)
        if rel.endswith(".wav"):
            # 用 ffmpeg 从内存里的源音频转 wav；不写中间文件，也不执行包内脚本。
            # BGM/雨声保留双声道 22050Hz 控制仓库体积，短音效仍单声道 44.1kHz。
            fmt = "wav" if member.lower().endswith(".wav") else "ogg"
            if rel.startswith("audio/bgm_"):
                codec = ["-ac", "2", "-ar", "22050", "-c:a", "pcm_s16le"]
            elif rel == "audio/rain.wav":
                codec = ["-ac", "1", "-ar", "22050", "-c:a", "pcm_s16le"]
            else:
                codec = ["-ac", "1", "-ar", "44100", "-c:a", "pcm_s16le"]
            subprocess.run(
                ["ffmpeg", "-y", "-loglevel", "error", "-f", fmt, "-i", "pipe:0"]
                + codec
                + [out],
                input=data,
                check=True,
            )
            print("converted", rel, "<-", member)
        else:
            with open(out, "wb") as fh:
                fh.write(data)
            print("extracted", rel)

    panel = Image.open(io.BytesIO(archives[UI].read("Cute_Fantasy_UI/UI/UI_Premade.png")))
    panel.crop(PANEL_REGION).save(os.path.join(dst, "ui/panel.png"))
    print("cropped ui/panel.png", PANEL_REGION)

    stalls = Image.open(io.BytesIO(archives[CUTE].read(
        "Cute_Fantasy/Buildings/Buildings/Unique_Buildings/Stalls/Market_Stalls.png")))
    stalls.crop(STALL_REGION).save(os.path.join(dst, "buildings/stall.png"))
    print("cropped buildings/stall.png", STALL_REGION)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
