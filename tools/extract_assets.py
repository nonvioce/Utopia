#!/usr/bin/env python3
"""Extract the minimal Cute_Fantasy asset set used by the presentation layer.

Usage:
    python3 tools/extract_assets.py <素材目录> <game/assets 目录>

Only image files are read; nothing from the archives is executed.
"""
from __future__ import annotations

import io
import os
import sys
import zipfile

from PIL import Image

CUTE = "Cute_Fantasy.zip"
UI = "Cute_Fantasy_UI.zip"
ICONS_FARMING = "Cute_Fantasy_Icons_Farming.zip"

# target relative path -> (archive, member)
FILES = {
    "tiles/grass.png": (CUTE, "Cute_Fantasy/Tiles/Grass/Grass_1_Middle.png"),
    "tiles/farmland.png": (CUTE, "Cute_Fantasy/Tiles/FarmLand/FarmLand_Tile.png"),
    "tiles/farmland_wet.png": (CUTE, "Cute_Fantasy/Tiles/FarmLand/FarmLand_Wet_Tile.png"),
    "tiles/road.png": (CUTE, "Cute_Fantasy/Tiles/Cobble_Road/Cobble_Road_1.png"),
    # 土路/草地过渡砖：7×7 blob，按四邻接掩码取 tile（见 ResourceCatalog.RoadTile）。
    "tiles/path_blob.png": (CUTE, "Cute_Fantasy/Tiles/Grass/Grass_Tiles_1_Blob_TEST.png"),
    "tiles/water.png": (CUTE, "Cute_Fantasy/Tiles/Water/Water_Tile_1.png"),
    "crops/crops.png": (CUTE, "Cute_Fantasy/Crops/Crops.png"),
    "crops/crops2.png": (CUTE, "Cute_Fantasy/Crops/Crops_2.png"),
    "decor/tree_small.png": (CUTE, "Cute_Fantasy/Trees/Small_Oak_Tree.png"),
    "decor/rock.png": (CUTE,
                       "Cute_Fantasy/Outdoor decoration/Outdoor_Decor_Animations/"
                       "Rock_Animations/Cave_Rock_1_Anim.png"),
    "decor/flowers.png": (CUTE, "Cute_Fantasy/Outdoor decoration/Flowers.png"),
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
    }
    for rel, (archive, member) in FILES.items():
        out = os.path.join(dst, rel)
        os.makedirs(os.path.dirname(out), exist_ok=True)
        with open(out, "wb") as fh:
            fh.write(archives[archive].read(member))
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
