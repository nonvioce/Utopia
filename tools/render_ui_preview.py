#!/usr/bin/env python3
"""Offline UI preview renderer (not a game screenshot).

Usage:
    python3 tools/render_ui_preview.py <game/assets dir> <output dir>

The host has no Xvfb/GL, so Godot's --shot cannot render here. This script
composes the *actual* 3x kit slices, FusionPixel font and theme metrics into
1080x1920 previews for visual self-check. Real screenshots are produced by the
GitHub Actions xvfb job.

Batch 44-52: preview follows the information hierarchy — 8px chip gaps,
Harvest/Feed chip buttons, 9-slice order card, a collapsed bottom bar that only
expands its action row after selection, and the 2px solid hard shadow used by
the runtime UI (wood_dark 40%, no blur).
"""
from __future__ import annotations

import os
import sys

from PIL import Image, ImageDraw, ImageFont

W, H = 1080, 1920
INK = (63, 40, 50, 255)
INK_DEEP = (24, 20, 37, 255)
PANEL = (228, 166, 114, 255)
PANEL_LIGHT = (246, 202, 159, 255)
TEXT_LIGHT = (255, 244, 184, 255)
GOLD = (254, 174, 52, 255)
SUCCESS = (62, 137, 72, 255)
WARNING = (247, 118, 34, 255)
DANGER = (228, 59, 68, 255)
INFO = (0, 149, 233, 255)
RARE = (181, 80, 136, 255)
MUTED = (116, 63, 57, 255)

# Theme CardPanel modulate_color = Color(1, 1, 1, 0.95).
CARD_ALPHA = 242

# Runtime HardShadow: wood_dark #743F39 at 40% alpha, offset (2, 2), radius 6.
HARD_SHADOW = (116, 63, 57, 102)
HARD_SHADOW_OFFSET = 2
HARD_SHADOW_RADIUS = 6

ASSETS = ""
FONT_PATH = ""
FONT = None


def font(size: int) -> ImageFont.FreeTypeFont:
    return ImageFont.truetype(FONT_PATH, size)


def load(name: str) -> Image.Image:
    return Image.open(os.path.join(ASSETS, "ui", "kit", name)).convert("RGBA")


def hard_shadow(dst: Image.Image, rect) -> None:
    """右下 2px 纯色硬阴影，不 blur；与运行时 HardShadow 同参数。"""
    x0, y0, x1, y1 = [int(v) for v in rect]
    layer = Image.new("RGBA", dst.size, (0, 0, 0, 0))
    ImageDraw.Draw(layer).rounded_rectangle(
        [x0 + HARD_SHADOW_OFFSET, y0 + HARD_SHADOW_OFFSET,
         x1 + HARD_SHADOW_OFFSET, y1 + HARD_SHADOW_OFFSET],
        radius=HARD_SHADOW_RADIUS, fill=HARD_SHADOW)
    dst.alpha_composite(layer)


def nine(dst: Image.Image, src: Image.Image, rect, margins, alpha: int = 255) -> None:
    """Draw a 9-slice; rect/margins are in 3x display pixels."""
    x0, y0, x1, y1 = [int(v) for v in rect]
    ml, mt, mr, mb = [int(v) for v in margins]
    sw, sh = src.size
    tw, th = x1 - x0, y1 - y0
    if tw <= 0 or th <= 0:
        return
    # clamp margins to the target so tiny chips never invert.
    ml, mr = min(ml, tw // 2), min(mr, tw // 2)
    mt, mb = min(mt, th // 2), min(mb, th // 2)
    pieces = [
        ((0, 0, ml, mt), (x0, y0, x0 + ml, y0 + mt)),
        ((ml, 0, sw - mr, mt), (x0 + ml, y0, x1 - mr, y0 + mt)),
        ((sw - mr, 0, sw, mt), (x1 - mr, y0, x1, y0 + mt)),
        ((0, mt, ml, sh - mb), (x0, y0 + mt, x0 + ml, y1 - mb)),
        ((ml, mt, sw - mr, sh - mb), (x0 + ml, y0 + mt, x1 - mr, y1 - mb)),
        ((sw - mr, mt, sw, sh - mb), (x1 - mr, y0 + mt, x1, y1 - mb)),
        ((0, sh - mb, ml, sh), (x0, y1 - mb, x0 + ml, y1)),
        ((ml, sh - mb, sw - mr, sh), (x0 + ml, y1 - mb, x1 - mr, y1)),
        ((sw - mr, sh - mb, sw, sh), (x1 - mr, y1 - mb, x1, y1)),
    ]
    for sbox, dbox in pieces:
        if sbox[2] <= sbox[0] or sbox[3] <= sbox[1] or dbox[2] <= dbox[0] or dbox[3] <= dbox[1]:
            continue
        piece = src.crop(sbox)
        dw, dh = dbox[2] - dbox[0], dbox[3] - dbox[1]
        if (dw, dh) != piece.size:
            piece = piece.resize((dw, dh), Image.Resampling.NEAREST)
        if alpha < 255:
            piece = piece.copy()
            alpha_band = piece.getchannel("A").point(lambda v: int(v * alpha / 255))
            piece.putalpha(alpha_band)
        dst.alpha_composite(piece, (dbox[0], dbox[1]))


def text(dst, xy, s, size, color=INK, anchor="lm", outline=0):
    ImageDraw.Draw(dst).text(
        xy, s, font=font(size), fill=color, anchor=anchor,
        stroke_width=outline, stroke_fill=INK)


def icon(dst, name, x, y, size=48):
    im = load(name if name.endswith(".png") else name + ".png")
    if im.size != (size, size):
        im = im.resize((size, size), Image.Resampling.NEAREST)
    dst.alpha_composite(im, (x, y))


def button(dst, rect, label, color="cream", size=32, icon_name=None):
    name = "btn_gold" if color == "gold" else "btn_red" if color == "red" else "btn_cream"
    hard_shadow(dst, rect)
    nine(dst, load(name + ".png"), rect, (18, 18, 18, 18))
    x0, y0, x1, y1 = rect
    fg = TEXT_LIGHT if color == "red" else INK
    cx = (x0 + x1) // 2
    if icon_name:
        icon(dst, icon_name, x0 + 18, (y0 + y1) // 2 - 24, 48)
        text(dst, (x0 + 18 + 48 + 8, (y0 + y1) // 2), label, size, fg, "lm")
    else:
        text(dst, (cx, (y0 + y1) // 2), label, size, fg, "mm")


def chip(dst, rect, icon_name, label, size=28):
    nine(dst, load("panel_steel.png"), rect, (24, 24, 24, 33))
    x0, y0, x1, y1 = rect
    icon(dst, icon_name, x0 + 24, (y0 + y1) // 2 - 24, 48)
    text(dst, (x0 + 84, (y0 + y1) // 2), label, size, INK, "lm")


def chip_text(dst, rect, label, size=24):
    nine(dst, load("panel_steel.png"), rect, (24, 24, 24, 33))
    text(dst, ((rect[0] + rect[2]) // 2, (rect[1] + rect[3]) // 2),
         label, size, INK, "mm")


def card(dst, rect, margins=(24, 24, 24, 33)):
    hard_shadow(dst, rect)
    nine(dst, load("panel_wood.png"), rect, margins, CARD_ALPHA)


def inner_stroke(dst, rect):
    """1px dark-brown inner stroke, same color as UiStyles.WoodDark."""
    x0, y0, x1, y1 = rect
    ImageDraw.Draw(dst).rectangle(
        [x0 + 1, y0 + 1, x1 - 2, y1 - 2], outline=MUTED, width=1)


def ribbon(dst, rect, label, size=48):
    nine(dst, load("ribbon.png"), rect, (54, 15, 54, 15))
    text(dst, ((rect[0] + rect[2]) // 2, (rect[1] + rect[3]) // 2), label, size, INK, "mm")


def grass_background(dst):
    grass = Image.open(os.path.join(ASSETS, "tiles", "grass.png")).convert("RGBA")
    grass = grass.resize((48, 48), Image.Resampling.NEAREST)
    for y in range(0, H, 48):
        for x in range(0, W, 48):
            dst.alpha_composite(grass, (x, y))
    # light vignette: transparent centre, inked corners.
    veil = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(veil)
    for i in range(120):
        a = int(70 * (i / 119) ** 2)
        d.rectangle([i, i, W - i, H - i], outline=(24, 20, 37, a), width=1)
    dst.alpha_composite(veil)


def top_bar(dst, order: bool = False):
    bottom = 416 if order else 300
    rect = (36, 40, 1044, bottom)
    card(dst, rect)
    inner_stroke(dst, rect)
    ribbon(dst, (64, 56, 360, 136), "FUNFUN", 40)
    labels = [("icon_gear", "菜单"), ("icon_play", "速度"), ("icon_pause", "暂停"),
              ("icon_log", "日志"), ("icon_chat", "事件")]
    x = 540
    for icon_name, label in labels:
        hard_shadow(dst, (x, 56, x + 96, 152))
        nine(dst, load("panel_wood.png"), (x, 56, x + 96, 152), (24, 24, 24, 33))
        icon(dst, icon_name, x + 24, 64, 48)
        text(dst, (x + 48, 136), label, 22, INK, "mm")
        x += 104

    chips = [("icon_coin", "金币 1280", 210), ("icon_clock", "Y1 M1 W1 09:00", 260),
             ("icon_help", "天气 晴", 150), ("icon_star", "春季", 125)]
    x = 64
    for icon_name, label, w in chips:
        chip(dst, (x, 180, x + w, 276), icon_name, label, 20)
        x += w + 8
    chip_text(dst, (x, 180, x + 108, 276), "待收获 9", 20)
    x += 108 + 8
    chip_text(dst, (x, 180, x + 86, 276), "喂食 2", 20)

    if order:
        ord_rect = (64, 292, 1032, 396)
        hard_shadow(dst, ord_rect)
        nine(dst, load("panel_wood.png"), ord_rect, (24, 24, 24, 33), CARD_ALPHA)
        inner_stroke(dst, ord_rect)
        icon(dst, "icon_seed", 82, 320, 48)
        text(dst, (142, 344), "早餐店·鸡蛋×2", 28, INK, "lm")
        text(dst, (540, 344), "单价 12 金 · 剩余 1 天", 18, INK, "lm")
        button(dst, (760, 300, 1014, 388), "交付", "gold", 32)


def bottom_card(dst, top: int, bottom: int = 1832):
    rect = (36, top, 1044, bottom)
    card(dst, rect)
    inner_stroke(dst, rect)


def bottom_tabs(dst, selected=0, y=1586):
    labels = [("icon_plus", "操作"), ("icon_bag", "仓库"), ("icon_seed", "种子"),
              ("icon_book", "道具"), ("icon_wrench", "建造")]
    x = 64
    w = (952 - 4 * 8) // 5
    for i, (icon_name, label) in enumerate(labels):
        rect = (x, y, x + w, y + 88)
        button(dst, rect, label, "gold" if i == selected else "cream", 24, icon_name)
        x += w + 8


def footer(dst, name):
    text(dst, (540, 1892), "UI PREVIEW · " + name + " · 非游戏截图", 22, (255, 255, 255, 150), "mm")


def render_main():
    im = Image.new("RGBA", (W, H), (0, 0, 0, 255))
    grass_background(im)
    top_bar(im)
    bottom_card(im, 1562)
    bottom_tabs(im, 0, 1586)
    text(im, (540, 1740), "点地块进行操作", 28, MUTED, "mm")
    nine(im, load("panel_gold.png"), (240, 1040, 840, 1136), (24, 24, 24, 33))
    text(im, (540, 1088), "收获 番茄 ×3  ·  金币 +36", 32, INK, "mm")
    footer(im, "main")
    return im


def render_order():
    im = Image.new("RGBA", (W, H), (0, 0, 0, 255))
    grass_background(im)
    top_bar(im, order=True)
    bottom_card(im, 1562)
    bottom_tabs(im, 0, 1586)
    text(im, (540, 1740), "点地块进行操作", 28, MUTED, "mm")
    footer(im, "order")
    return im


def render_warehouse():
    im = Image.new("RGBA", (W, H), (0, 0, 0, 255))
    grass_background(im)
    top_bar(im)
    bottom_card(im, 1430)
    bottom_tabs(im, 1, 1454)
    text(im, (64, 1580), "仓库 · 估值 1240 金", 30, INK)
    button(im, (700, 1552, 800, 1628), "1", "cream", 22)
    button(im, (808, 1552, 916, 1628), "10", "cream", 22)
    button(im, (924, 1552, 1032, 1628), "全部", "cream", 20)
    crops = ["番茄", "土豆", "胡萝卜", "草莓", "玉米", "南瓜", "小麦", "蓝莓"]
    for i, name in enumerate(crops):
        col, row = i % 4, i // 4
        x = 64 + col * 244
        y = 1660 + row * 84
        hard_shadow(im, (x, y, x + 230, y + 78))
        nine(im, load("btn_cream.png"), (x, y, x + 230, y + 78), (18, 18, 18, 18))
        text(im, (x + 20, y + 38), name, 28, INK)
        text(im, (x + 210, y + 38), "×12", 28, INK, "rm")
    footer(im, "warehouse")
    return im


def render_build():
    im = Image.new("RGBA", (W, H), (0, 0, 0, 255))
    grass_background(im)
    top_bar(im)
    bottom_card(im, 1460)
    bottom_tabs(im, 4, 1484)
    text(im, (64, 1606), "建造 · 金币 1280", 30, INK)
    button(im, (840, 1578, 1032, 1640), "取消建造", "cream", 22)
    rows = [("谷仓", 320), ("鸡舍", 180), ("温室", 540), ("风车", 680)]
    for i, (name, price) in enumerate(rows):
        y = 1660 + i * 40
        text(im, (64, y + 16), name, 26, INK)
        text(im, (320, y + 16), str(price) + " 金", 24, MUTED)
        button(im, (760, y, 900, y + 34), "放置", "cream", 20)
    button(im, (64, 1790, 300, 1836), "拆路", "red", 20)
    button(im, (316, 1790, 552, 1836), "拆除", "red", 20)
    footer(im, "build")
    return im


def render_skills():
    im = Image.new("RGBA", (W, H), (0, 0, 0, 255))
    grass_background(im)
    top_bar(im)
    rect = (36, 1060, 1044, 1400)
    card(im, rect)
    inner_stroke(im, rect)
    text(im, (64, 1104), "技能商店 · 金币 1280", 34, INK)
    button(im, (900, 1080, 1020, 1136), "关闭", "red", 24)
    rows = [("疾跑", "移动速度 +15%", "Rare", 220, INFO), ("丰收", "收获量 +1", "Legendary", 480, GOLD),
            ("节水", "浇水消耗 -20%", "Common", 120, INK)]
    for i, (name, desc, rarity, price, color) in enumerate(rows):
        y = 1160 + i * 76
        text(im, (64, y + 24), name, 30, color, outline=2)
        text(im, (220, y + 24), desc, 24, MUTED)
        text(im, (700, y + 24), "稀有度 " + rarity, 22, color, outline=2)
        button(im, (860, y, 1020, y + 60), str(price) + " 金", "gold" if i == 1 else "cream", 22)
    footer(im, "skills")
    return im


def main() -> int:
    global ASSETS, FONT_PATH
    if len(sys.argv) != 3:
        print(__doc__)
        return 2
    ASSETS, out = sys.argv[1], sys.argv[2]
    FONT_PATH = os.path.join(ASSETS, "fonts", "FusionPixel-12px-zh_hans.woff2")
    os.makedirs(out, exist_ok=True)
    for name, fn in [
        ("main", render_main), ("order", render_order),
        ("warehouse", render_warehouse), ("build", render_build),
        ("skills", render_skills),
    ]:
        im = fn().convert("RGB")
        path = os.path.join(out, name + ".png")
        im.save(path)
        print("preview", path, im.size)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
