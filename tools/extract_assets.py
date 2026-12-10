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

# target relative path -> (archive, member)
FILES = {
    "tiles/grass.png": (CUTE, "Cute_Fantasy/Tiles/Grass/Grass_1_Middle.png"),
    "tiles/farmland.png": (CUTE, "Cute_Fantasy/Tiles/FarmLand/FarmLand_Tile.png"),
    "tiles/farmland_wet.png": (CUTE, "Cute_Fantasy/Tiles/FarmLand/FarmLand_Wet_Tile.png"),
    "tiles/road.png": (CUTE, "Cute_Fantasy/Tiles/Cobble_Road/Cobble_Road_1.png"),
    "tiles/water.png": (CUTE, "Cute_Fantasy/Tiles/Water/Water_Tile_1.png"),
    "crops/crops.png": (CUTE, "Cute_Fantasy/Crops/Crops.png"),
    "crops/crops2.png": (CUTE, "Cute_Fantasy/Crops/Crops_2.png"),
    "decor/tree_small.png": (CUTE, "Cute_Fantasy/Trees/Small_Oak_Tree.png"),
    "decor/flowers.png": (CUTE, "Cute_Fantasy/Outdoor decoration/Flowers.png"),
    "buildings/barn.png": (CUTE, "Cute_Fantasy/Buildings/Buildings/Unique_Buildings/Barn/Barn_Base_Red.png"),
    "buildings/house.png": (CUTE, "Cute_Fantasy/Buildings/Buildings/Houses/Wood/House_1_Wood_Base_Red.png"),
    "actors/farmer.png": (CUTE, "Cute_Fantasy/NPCs (Premade)/Farmer_Bob.png"),
    "ui/icons.png": (CUTE, "Cute_Fantasy/Icons/Outline/Food_Icons_Outline.png"),
    "ui/other_icons.png": (CUTE, "Cute_Fantasy/Icons/Outline/Other_Icons_Outline.png"),
    "ui/resources_icons.png": (CUTE, "Cute_Fantasy/Icons/Outline/Resources_Icons_Outline.png"),
    "ui/premade.png": (UI, "Cute_Fantasy_UI/UI/UI_Premade.png"),
    "ui/font.ttf": (UI, "Cute_Fantasy_UI/Fonts/CuteFantasy-5x9.ttf"),
}

# UI_Premade.png (512x256): the plain bottom bar, used as a 9-slice panel.
PANEL_REGION = (112, 112, 224, 128)


def main() -> int:
    if len(sys.argv) != 3:
        print(__doc__)
        return 2
    src, dst = sys.argv[1], sys.argv[2]
    archives = {
        CUTE: zipfile.ZipFile(os.path.join(src, CUTE)),
        UI: zipfile.ZipFile(os.path.join(src, UI)),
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
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
