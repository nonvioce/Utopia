#!/usr/bin/env python3
"""N-012a 装饰物图集生成器(程序化像素画,可复现)。

读 data/decor/decor.json,按 art 参数为每件装饰绘制 16×16(1×2 为 16×32),
横向拼成 assets/decor/decor_atlas.png,并输出 assets/decor/decor_atlas.json:

    { "decor:torch": {"x": 0, "y": 0, "w": 16, "h": 16}, ... }

可复现约定:
  * 只用整数色板与整数矩形/点,无抗锯齿、无随机、无字体;
  * 输出顺序 = decor.json 顺序;JSON 键排序固定;
  * PNG 不写时间戳等元数据。同输入两次运行 md5 必一致。

用法(从 Utopia/ 执行):  python3 -I tools/gen_decor_atlas.py
"""

import json
import os
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DECOR_JSON = os.path.join(ROOT, "data", "decor", "decor.json")
OUT_DIR = os.path.join(ROOT, "assets", "decor")
OUT_PNG = os.path.join(OUT_DIR, "decor_atlas.png")
OUT_JSON = os.path.join(OUT_DIR, "decor_atlas.json")

CELL_W = 16
GAP = 1
TRANSPARENT = (0, 0, 0, 0)


def parse_color(text):
    """#RRGGBB -> (r, g, b, 255);严格 7 字符,失败抛 ValueError。"""
    if not isinstance(text, str) or len(text) != 7 or text[0] != "#":
        raise ValueError("颜色必须为 #RRGGBB: %r" % (text,))
    value = int(text[1:], 16)
    return ((value >> 16) & 0xFF, (value >> 8) & 0xFF, value & 0xFF, 255)


def blend(base, other, factor):
    """整数混合:factor/8,偶数除法,无浮点。"""
    return tuple((base[i] * (8 - factor) + other[i] * factor) // 8 for i in range(4))


def fill(img, x0, y0, x1, y1, color):
    """闭区间整数矩形填充(不做 alpha 混合)。"""
    for y in range(max(0, y0), min(img.height, y1 + 1)):
        for x in range(max(0, x0), min(img.width, x1 + 1)):
            img.putpixel((x, y), color)


def dot(img, x, y, color):
    if 0 <= x < img.width and 0 <= y < img.height:
        img.putpixel((x, y), color)


def draw_torch(img, base, accent, detail):
    fill(img, 7, 6, 8, 15, base)
    fill(img, 6, 4, 9, 6, accent)
    fill(img, 7, 2, 8, 3, blend(accent, (255, 255, 255, 255), 3))
    dot(img, 6, 5, detail)
    dot(img, 9, 5, detail)


def draw_bench(img, base, accent, detail):
    # 1×2:上半为靠背,下半为坐面与两腿
    fill(img, 2, 3, 13, 5, accent)
    fill(img, 2, 8, 13, 10, base)
    fill(img, 2, 11, 4, 29, detail)
    fill(img, 11, 11, 13, 29, detail)
    fill(img, 3, 12, 12, 14, base)


def draw_painting(img, base, accent, detail):
    fill(img, 2, 2, 13, 13, base)
    fill(img, 3, 3, 12, 12, detail)
    fill(img, 5, 5, 10, 9, accent)
    dot(img, 6, 6, (255, 255, 255, 255))


def draw_shelf(img, base, accent, detail):
    fill(img, 1, 1, 2, 30, base)
    fill(img, 13, 1, 14, 30, base)
    fill(img, 1, 4, 14, 5, accent)
    fill(img, 1, 14, 14, 15, accent)
    fill(img, 1, 24, 14, 25, accent)
    for y in (7, 9, 11, 17, 19, 21, 27, 29):
        dot(img, 4, y, detail)
        dot(img, 8, y, accent)
        dot(img, 11, y, detail)


def draw_flower_bed(img, base, accent, detail):
    fill(img, 1, 8, 14, 14, base)
    fill(img, 1, 8, 14, 9, blend(base, detail, 3))
    for x in (3, 6, 9, 12):
        fill(img, x, 5, x + 1, 8, detail)
    dot(img, 3, 4, accent)
    dot(img, 6, 3, accent)
    dot(img, 9, 4, accent)
    dot(img, 12, 3, accent)
    dot(img, 5, 6, blend(accent, (255, 255, 255, 255), 2))
    dot(img, 10, 6, blend(accent, (255, 255, 255, 255), 2))


def draw_stone_lantern(img, base, accent, detail):
    fill(img, 4, 12, 11, 14, base)
    fill(img, 6, 7, 9, 12, base)
    fill(img, 3, 3, 12, 6, detail)
    fill(img, 5, 4, 10, 5, accent)
    fill(img, 2, 1, 13, 2, detail)
    dot(img, 7, 3, blend(accent, (255, 255, 255, 255), 3))
    dot(img, 8, 3, blend(accent, (255, 255, 255, 255), 3))


def draw_banner(img, base, accent, detail):
    fill(img, 2, 0, 3, 15, detail)
    fill(img, 4, 1, 12, 8, base)
    for i in range(4):
        fill(img, 4 + i, 9 + i, 12 - i, 9 + i, base)
    fill(img, 7, 3, 9, 6, accent)
    dot(img, 2, 0, accent)


def draw_haystack(img, base, accent, detail):
    fill(img, 1, 7, 14, 14, base)
    fill(img, 3, 4, 12, 7, base)
    fill(img, 5, 2, 10, 4, base)
    fill(img, 2, 12, 13, 13, detail)
    for x in (4, 7, 10, 12):
        dot(img, x, 6, accent)
    dot(img, 6, 3, accent)
    dot(img, 9, 5, accent)


def draw_sign(img, base, accent, detail):
    fill(img, 7, 8, 8, 15, detail)
    fill(img, 2, 2, 13, 9, base)
    fill(img, 4, 4, 11, 5, accent)
    fill(img, 4, 7, 9, 8, accent)
    dot(img, 12, 2, detail)


def draw_wind_chime(img, base, accent, detail):
    fill(img, 2, 0, 13, 1, detail)
    for x in (4, 7, 10):
        fill(img, x, 1, x, 6, detail)
        fill(img, x - 1, 7, x + 1, 9, base)
        fill(img, x - 1, 10, x + 1, 10, accent)
    dot(img, 7, 4, accent)
    dot(img, 7, 8, blend(base, (255, 255, 255, 255), 4))


PATTERNS = {
    "torch": draw_torch,
    "bench": draw_bench,
    "painting": draw_painting,
    "shelf": draw_shelf,
    "flower_bed": draw_flower_bed,
    "stone_lantern": draw_stone_lantern,
    "banner": draw_banner,
    "haystack": draw_haystack,
    "sign": draw_sign,
    "wind_chime": draw_wind_chime,
}


def sprite_size(entry):
    size = entry.get("size")
    if size == "1x1":
        return 16, 16
    if size == "1x2":
        return 16, 32
    raise ValueError("%s: size 非法 %r" % (entry.get("id"), size))


def render_sprite(entry):
    art = entry.get("art")
    if not isinstance(art, dict):
        raise ValueError("%s: art 缺失" % entry.get("id"))
    pattern = art.get("pattern")
    painter = PATTERNS.get(pattern)
    if painter is None:
        raise ValueError("%s: art.pattern 未知 %r" % (entry.get("id"), pattern))
    width, height = sprite_size(entry)
    img = Image.new("RGBA", (width, height), TRANSPARENT)
    base = parse_color(art.get("base"))
    accent = parse_color(art.get("accent"))
    detail = parse_color(art.get("detail"))
    painter(img, base, accent, detail)
    return img


def main():
    with open(DECOR_JSON, "r", encoding="utf-8") as fh:
        entries = json.load(fh)
    if not isinstance(entries, list):
        raise ValueError("decor.json 根必须是对象数组")

    sprites = []
    for entry in entries:
        ident = entry.get("id")
        if not isinstance(ident, str) or not ident:
            raise ValueError("装饰缺少 id: %r" % (entry,))
        sprites.append((ident, render_sprite(entry)))

    if not sprites:
        raise ValueError("decor.json 没有任何装饰条目,无法生成图集")
    total_w = sum(img.width for _, img in sprites) + GAP * max(0, len(sprites) - 1)
    total_h = max(img.height for _, img in sprites)
    atlas = Image.new("RGBA", (total_w, total_h), TRANSPARENT)

    mapping = {}
    x = 0
    for ident, img in sprites:
        atlas.paste(img, (x, 0))
        mapping[ident] = {"x": x, "y": 0, "w": img.width, "h": img.height}
        x += img.width + GAP

    os.makedirs(OUT_DIR, exist_ok=True)
    atlas.save(OUT_PNG, format="PNG", optimize=False)
    with open(OUT_JSON, "w", encoding="utf-8", newline="\n") as fh:
        json.dump(mapping, fh, ensure_ascii=False, sort_keys=True, indent=2)
        fh.write("\n")

    print("atlas: %dx%d, %d sprites" % (total_w, total_h, len(sprites)))
    print("png:   %s" % OUT_PNG)
    print("json:  %s" % OUT_JSON)


if __name__ == "__main__":
    main()
