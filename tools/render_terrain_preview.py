#!/usr/bin/env python3
"""Offline terrain autotile preview (not a game screenshot).

Usage:
    python3 tools/render_terrain_preview.py <game/assets dir> <output dir>

The host has no Xvfb/GL, so Godot's --shot cannot render here. This script
composes the *actual* terrain tiles into three deterministic proof sheets:

1. terrain_road_masks.png     - all 16 road masks, labeled with N/E/S/W bits;
2. terrain_farmland_block.png - an 8x8 tilled block autotiled against grass;
3. terrain_grass_hash.png     - a 24x24 swatch of the weighted grass hash.

Road/farmland coordinates are parsed from ResourceCatalog.cs so the preview
cannot drift from the runtime tables. Real screenshots are produced by the
GitHub Actions xvfb job.
"""
from __future__ import annotations

import os
import re
import sys

from PIL import Image, ImageDraw, ImageFont

ROAD_ARRAY = "RoadTileCoords"
FARM_ARRAY = "FarmlandTileCoords"

GRASS_FILES = ["grass.png", "grass_2.png", "grass_3.png", "grass_4.png"]
GRASS_WEIGHTS = (55, 90, 96)  # <55 -> 0, <90 -> 1, <96 -> 2, else 3


def parse_coords(source: str, name: str):
    match = re.search(name + r"\s*=\s*\{(.*?)\};", source, re.S)
    if not match:
        raise SystemExit("array not found: " + name)
    pairs = re.findall(r"new\((\d+),\s*(\d+)\)", match.group(1))
    coords = [(int(x), int(y)) for x, y in pairs]
    if len(coords) != 16:
        raise SystemExit(f"{name} has {len(coords)} entries, expected 16")
    return coords


def tile(atlas: Image.Image, col: int, row: int) -> Image.Image:
    return atlas.crop((col * 16, row * 16, col * 16 + 16, row * 16 + 16))


def grass_variant(x: int, y: int) -> int:
    mask = 0xFFFFFFFF
    h = ((x & mask) * 374761393 + (y & mask) * 668265263) & mask
    h ^= h >> 13
    h = (h * 1274126177) & mask
    h ^= h >> 16
    roll = h % 100
    if roll < GRASS_WEIGHTS[0]:
        return 0
    if roll < GRASS_WEIGHTS[1]:
        return 1
    if roll < GRASS_WEIGHTS[2]:
        return 2
    return 3


def label(draw, xy, text):
    draw.text(xy, text, fill=(255, 255, 0, 255), anchor="lt")


def render_road_sheet(assets: str, out: str, road_coords):
    atlas = Image.open(os.path.join(assets, "tiles", "path_blob.png")).convert("RGBA")
    zoom = 6
    cell = 16 * zoom
    pad = 34
    sheet = Image.new("RGBA", (4 * (cell + 10), 4 * (cell + pad)), (40, 40, 40, 255))
    draw = ImageDraw.Draw(sheet)
    for mask, (col, row) in enumerate(road_coords):
        x = (mask % 4) * (cell + 10) + 4
        y = (mask // 4) * (cell + pad) + pad
        art = tile(atlas, col, row).resize((cell, cell), Image.Resampling.NEAREST)
        sheet.alpha_composite(art, (x, y))
        sides = "".join(s for i, s in enumerate("NESW") if mask & (1 << i))
        label(draw, (x, y - 26), f"mask {mask:02d} ({col},{row}) grass:{sides or '-'}")
    sheet.save(os.path.join(out, "terrain_road_masks.png"))


def render_farmland(assets: str, out: str, farm_coords):
    grass = Image.open(os.path.join(assets, "tiles", "grass.png")).convert("RGBA")
    atlas = Image.open(os.path.join(assets, "tiles", "farmland.png")).convert("RGBA")
    zoom = 5
    cell = 16 * zoom
    cols = rows = 8
    origin = 2
    image = Image.new("RGBA", ((cols + origin * 2) * cell, (rows + origin * 2) * cell))
    for y in range(rows + origin * 2):
        for x in range(cols + origin * 2):
            image.alpha_composite(grass.resize((cell, cell), Image.Resampling.NEAREST),
                                  (x * cell, y * cell))
    for y in range(rows):
        for x in range(cols):
            mask = 0
            if y == 0:
                mask |= 1
            if x == cols - 1:
                mask |= 2
            if y == rows - 1:
                mask |= 4
            if x == 0:
                mask |= 8
            col, row = farm_coords[mask]
            art = tile(atlas, col, row).resize((cell, cell), Image.Resampling.NEAREST)
            image.alpha_composite(art, ((x + origin) * cell, (y + origin) * cell))
    image.save(os.path.join(out, "terrain_farmland_block.png"))


def render_grass(assets: str, out: str):
    tiles = [Image.open(os.path.join(assets, "tiles", name)).convert("RGBA")
             for name in GRASS_FILES]
    zoom = 4
    cell = 16 * zoom
    cols = rows = 24
    image = Image.new("RGBA", (cols * cell, rows * cell))
    counts = [0, 0, 0, 0]
    for y in range(rows):
        for x in range(cols):
            variant = grass_variant(x, y)
            counts[variant] += 1
            image.alpha_composite(
                tiles[variant].resize((cell, cell), Image.Resampling.NEAREST),
                (x * cell, y * cell))
    image.save(os.path.join(out, "terrain_grass_hash.png"))
    total = cols * rows
    print("grass variant shares:", ", ".join(
        f"{i}={counts[i] / total:.0%}" for i in range(4)))


def main() -> int:
    if len(sys.argv) != 3:
        print(__doc__)
        return 2

    assets, out = sys.argv[1], sys.argv[2]
    os.makedirs(out, exist_ok=True)
    with open(os.path.join(os.path.dirname(__file__), "..", "game", "scripts",
                           "Assets", "ResourceCatalog.cs"), encoding="utf-8") as handle:
        source = handle.read()

    road_coords = parse_coords(source, ROAD_ARRAY)
    farm_coords = parse_coords(source, FARM_ARRAY)
    render_road_sheet(assets, out, road_coords)
    render_farmland(assets, out, farm_coords)
    render_grass(assets, out)
    print("wrote 3 previews to", out)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
