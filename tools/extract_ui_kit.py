#!/usr/bin/env python3
"""Extract the 3x UI kit slices used by the presentation layer.

Usage:
    python3 tools/extract_ui_kit.py <素材目录> <game/assets 目录>

Source: Cute_Fantasy_UI.zip (commercial-use asset pack, no redistribution).
Only image files are read; nothing from the archive is executed.

Every slice is upscaled exactly 3x with nearest-neighbour so the UI shares the
world's pixel scale. Slice rectangles are documented in design/42-视觉规范.md.
"""
from __future__ import annotations

import io
import os
import sys
import zipfile

from PIL import Image

UI = "Cute_Fantasy_UI.zip"
SCALE = 3

# Frame sheet: 48px cell, 7 colour rows, art starts at (8, row*48+8).
FRAME_ROWS = {
    "panel_wood": 0,
    "panel_steel": 1,
    "panel_green": 2,
    "panel_blue": 3,
    "panel_gold": 4,
    "panel_red": 5,
    "panel_rare": 6,
}

# Button sheet: 3 state rows per colour, 48px colour group, art at x=1 / 33 / 65.
BUTTON_ROWS = {
    "btn_cream": 0,
    "btn_steel": 1,
    "btn_green": 2,
    "btn_blue": 3,
    "btn_gold": 4,
    "btn_red": 5,
    "btn_rare": 6,
    "btn_light": 7,
    "btn_gray": 8,
}

# 16x16 icon cells: (sheet, column, row).
ICONS = {
    "icon_coin": ("UI_Icons", 6, 0),
    "icon_star": ("UI_Icons", 3, 0),
    "icon_heart": ("UI_Icons", 0, 0),
    "icon_shield": ("UI_Icons", 12, 0),
    "icon_gear": ("UI_Icons", 2, 1),
    "icon_wrench": ("UI_Icons", 3, 1),
    "icon_crown": ("UI_Icons", 4, 1),
    "icon_trophy": ("UI_Icons", 5, 1),
    "icon_gift": ("UI_Icons", 7, 1),
    "icon_bag": ("UI_Icons", 8, 1),
    "icon_book": ("UI_Icons", 9, 1),
    "icon_log": ("UI_Icons", 14, 1),
    "icon_chat": ("UI_Icons", 0, 1),
    "icon_sword": ("UI_Icons", 1, 1),
    "icon_plus": ("UI_Icons", 0, 2),
    "icon_seed": ("UI_Icons", 9, 2),
    "icon_close": ("UI_Button_Icons", 12, 2),
    "icon_pause": ("UI_Button_Icons", 0, 2),
    "icon_play": ("UI_Button_Icons", 1, 2),
    "icon_music": ("UI_Button_Icons", 2, 2),
    "icon_clock": ("UI_Button_Icons", 3, 2),
    "icon_alert": ("UI_Button_Icons", 5, 2),
    "icon_home": ("UI_Button_Icons", 6, 2),
    "icon_help": ("UI_Button_Icons", 7, 2),
    "icon_check": ("UI_Icons", 12, 5),
}


def _open(archive: zipfile.ZipFile, member: str) -> Image.Image:
    return Image.open(io.BytesIO(archive.read(member))).convert("RGBA")


def _save(im: Image.Image, box: tuple[int, int, int, int], path: str) -> None:
    crop = im.crop(box)
    crop = crop.resize((crop.width * SCALE, crop.height * SCALE), Image.Resampling.NEAREST)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    crop.save(path)
    print("slice", os.path.basename(path), box, "->", crop.size)


def main() -> int:
    if len(sys.argv) != 3:
        print(__doc__)
        return 2
    src, dst = sys.argv[1], sys.argv[2]
    archive = zipfile.ZipFile(os.path.join(src, UI))
    frames = _open(archive, "Cute_Fantasy_UI/UI/UI_Frames.png")
    buttons = _open(archive, "Cute_Fantasy_UI/UI/UI_Buttons.png")
    ribbons = _open(archive, "Cute_Fantasy_UI/UI/UI_Ribbons.png")
    bars = _open(archive, "Cute_Fantasy_UI/UI/UI_Bars.png")
    sheets = {
        "UI_Icons": _open(archive, "Cute_Fantasy_UI/UI/UI_Icons.png"),
        "UI_Button_Icons": _open(archive, "Cute_Fantasy_UI/UI/UI_Button_Icons.png"),
    }

    out = os.path.join(dst, "ui", "kit")
    for name, row in FRAME_ROWS.items():
        _save(frames, (8, row * 48 + 8, 40, row * 48 + 42), os.path.join(out, name + ".png"))

    for name, group in BUTTON_ROWS.items():
        y = group * 48
        _save(buttons, (1, y + 1, 31, y + 15), os.path.join(out, name + ".png"))
        _save(buttons, (65, y + 1, 95, y + 15), os.path.join(out, name + "_pressed.png"))

    _save(ribbons, (8, 1, 72, 21), os.path.join(out, "ribbon.png"))
    _save(bars, (0, 14, 32, 22), os.path.join(out, "bar_bg.png"))
    _save(bars, (64, 0, 96, 8), os.path.join(out, "bar_fill.png"))

    for name, (sheet, column, row) in ICONS.items():
        _save(sheets[sheet], (column * 16, row * 16, column * 16 + 16, row * 16 + 16),
              os.path.join(out, name + ".png"))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
