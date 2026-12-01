#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""黄金截图门禁(技术设计 02 §截图冒烟):截图必须真的画出了东西。

用法:
    python -I tools/check_shot.py <png> [<png>...]   # CI 用:有任一张不合格 = 非 0 退出
    python -I tools/check_shot.py --selftest         # 脚本自检(现场生成 5 类样本)

判据(B7d 起,任一条不合格即该图不合格):
    1. 文件存在、可解码、尺寸 ≥100×100,且不是整幅纯黑/纯白;
    2. 主色占比 ≤ --max-dominant(默认 0.92):出现最多的颜色像素占比过高 = 近乎空白;
    3. 不同颜色数 ≥ --min-colors(默认 64):纯色块/白底黑块远达不到;
    4. 边缘比例 ≥ --min-edge(默认 0.02):灰度图相邻像素差 >8 的比例,纯色/近纯色图低于此值。

阈值都可以用命令行覆盖,便于对不同画面(如纯 UI 标题页)单独标定。默认值针对真实玩法帧。
**不做像素比对** —— 不同显卡/驱动/窗口尺寸渲染结果本就不同,比像素只会变成假红。

注意:Godot `--headless` 不渲染,运行时连截图文件都不会生成
(`MainDemoHelpers._save_screenshot()` 在 headless 下直接返回 ERR_UNAVAILABLE,文件根本不存在,
不是「生成一张黑图」);因此 CI 必须用非 headless 运行(`--path . -- --shot=<png>`),
无显示设备时只能用 UTOPIA_SKIP_SHOTS=1 显式跳过。

本脚本只校验产物,不负责启动 Godot;`--quit-after` 数的是**帧**不是墙钟,窗口卡住时
永远到不了帧预算,所以 CI(ci.ps1 / ci.sh)对每条截图另加 120 秒墙钟超时,
超时直接判红并提示 `UTOPIA_SKIP_SHOTS=1`——否则截图步骤能把 CI 挂死。
"""
import argparse
import os
import sys
import tempfile

BLACK = (0, 0, 0)
WHITE = (255, 255, 255)
MIN_SIZE = 100  # 1×1 之类的图能被 Pillow 正常读出,但不可能是真实窗口截图

# 三条硬判据的默认阈值(B7d)。均可用命令行覆盖。
MAX_DOMINANT = 0.92   # 单个颜色像素占比上限;超过 = 近乎空白
MIN_COLORS = 64       # 不同颜色数下限;纯色/近纯色/白底黑块远达不到
MIN_EDGE = 0.02       # 相邻像素差 > EDGE_DELTA 的比例下限;纯色/近纯色低于此值
EDGE_DELTA = 8
MAX_COLORS_SCAN = 1 << 20


def load_image(path):
    """返回 (image, 错误描述)。Pillow 缺失/解码失败都折算成错误描述。"""
    try:
        from PIL import Image
    except ImportError:
        return None, "缺少 Pillow(请 pip install pillow)"
    try:
        image = Image.open(path)
        image.load()
        return image.convert("RGB"), ""
    except (OSError, ValueError) as exc:
        return None, "无法解码为图片: %s" % exc


def colour_stats(image):
    """-> (不同颜色数, 主色像素占比)。颜色数超过扫描上限时按上限记,主色占比按 0 记。"""
    width, height = image.size
    total = width * height
    if total <= 0:
        return 0, 0.0
    colours = image.getcolors(maxcolors=MAX_COLORS_SCAN)
    if colours is None:
        # 颜色数超过扫描上限(只可能是超大图),不可能是「近乎空白」。
        return MAX_COLORS_SCAN, 0.0
    if not colours:
        return 0, 0.0
    return len(colours), max(count for count, _ in colours) / float(total)


def edge_ratio(image):
    """灰度图上横向+纵向「相邻像素差 > EDGE_DELTA」的像素对占比。"""
    from PIL import ImageChops

    gray = image.convert("L")
    width, height = gray.size
    edges = 0
    pairs = 0
    if width >= 2:
        diff = ImageChops.difference(gray.crop((1, 0, width, height)),
                                     gray.crop((0, 0, width - 1, height)))
        edges += sum(diff.histogram()[EDGE_DELTA + 1:])
        pairs += (width - 1) * height
    if height >= 2:
        diff = ImageChops.difference(gray.crop((0, 1, width, height)),
                                     gray.crop((0, 0, width, height - 1)))
        edges += sum(diff.histogram()[EDGE_DELTA + 1:])
        pairs += width * (height - 1)
    return edges / float(pairs) if pairs else 0.0


def judge(image, max_dominant=MAX_DOMINANT, min_colors=MIN_COLORS, min_edge=MIN_EDGE):
    """-> (ok, reason)。先保留纯黑/纯白硬失败,再套三条新判据。"""
    extrema = image.getextrema()
    if all(lo == hi for lo, hi in extrema):
        colour = tuple(lo for lo, _ in extrema)
        if colour == BLACK:
            return False, "整幅纯黑(渲染失败:窗口没画东西)"
        if colour == WHITE:
            return False, "整幅纯白(窗口没画任何东西)"
        # 其它单色不再「只提示」:主色占比 100% 会被下一条判红。

    distinct, dominant = colour_stats(image)
    edge = edge_ratio(image)
    stats = "主色 %.1f%%, 颜色 %d, 边缘 %.2f%%" % (
        dominant * 100.0, distinct, edge * 100.0)

    problems = []
    if dominant > max_dominant:
        problems.append("主色占比 %.1f%% > %.1f%%(近乎空白)" % (
            dominant * 100.0, max_dominant * 100.0))
    if distinct < min_colors:
        problems.append("颜色数 %d < %d" % (distinct, min_colors))
    if edge < min_edge:
        problems.append("边缘比例 %.2f%% < %.2f%%(细节不足)" % (
            edge * 100.0, min_edge * 100.0))
    if problems:
        return False, "%s — %s" % (stats, "; ".join(problems))
    return True, "%s — 有内容" % stats


def check_one(path, max_dominant=MAX_DOMINANT, min_colors=MIN_COLORS, min_edge=MIN_EDGE):
    """校验单张截图 -> (ok, 消息)。"""
    if not os.path.exists(path):
        return False, "文件不存在"
    if os.path.isdir(path):
        return False, "是目录,不是图片"
    size = os.path.getsize(path)
    if size <= 0:
        return False, "文件 0 字节"
    image, err = load_image(path)
    if image is None:
        return False, err
    width, height = image.size
    if width < MIN_SIZE or height < MIN_SIZE:
        return False, "尺寸过小: %dx%d(要求 ≥%d×%d)" % (width, height, MIN_SIZE, MIN_SIZE)
    ok, reason = judge(image, max_dominant, min_colors, min_edge)
    return ok, "%dx%d %d 字节 — %s" % (width, height, size, reason)


def run(paths, max_dominant=MAX_DOMINANT, min_colors=MIN_COLORS, min_edge=MIN_EDGE):
    """逐张校验并打印;全部通过返回 0,否则 1。"""
    if not paths:
        print("FAIL: 没有传入任何截图路径(CI 不得静默跳过截图校验)")
        return 2
    failures = []
    for path in paths:
        ok, message = check_one(path, max_dominant, min_colors, min_edge)
        print("%s %s: %s" % ("OK  " if ok else "FAIL", path, message))
        if not ok:
            failures.append(path)
    if failures:
        print("FAIL: %d/%d 张截图不合格(缺失/纯黑/纯白/尺寸过小/近乎空白/细节不足)。" % (
            len(failures), len(paths)))
        print("修复:去掉 Godot 的 --headless(headless 下不生成截图文件),确认窗口能开且 --shot= 路径可写;"
              "若该画面确实是纯 UI 或低色彩画面,再用 --max-dominant/--min-colors/--min-edge 单独标定。")
        return 1
    print("shot OK: %d 张截图均通过(非纯黑/纯白,主色/颜色数/边缘均达标)" % len(paths))
    return 0


# ---------------------------------------------------------------- selftest

def _make_png(directory, name, image):
    from PIL import Image

    path = os.path.join(directory, name)
    if isinstance(image, tuple):
        # 必须 ≥ MIN_SIZE,否则「纯色」用例会因为尺寸过小而失败,测不到颜色判定。
        Image.new("RGB", (MIN_SIZE * 2, MIN_SIZE * 2), image).save(path)
    else:
        image.save(path)
    return path


def _near_flat_frame():
    """99% 单色的近纯色图:模拟「渲染基本没画东西,只剩背景/残留」。"""
    from PIL import Image

    width, height = 400, 300
    frame = Image.new("RGB", (width, height), (90, 90, 90))
    pixels = frame.load()
    for i in range((width * height) // 100):
        pixels[(i * 37) % width, (i * 91) % height] = (200, 30, 30)
    return frame


def _white_with_block_frame():
    """大片白底 + 一块黑色长方体 + 抖动条纹:模拟 B7c 的 13KB 光照异常图。"""
    from PIL import Image

    width, height = 1280, 720
    frame = Image.new("RGB", (width, height), WHITE)
    for y in range(220, 420):
        for x in range(300, 900):
            frame.putpixel((x, y), BLACK)
    for y in range(0, height, 9):
        for x in range((y * 3) % 7, width, 7):
            frame.putpixel((x, y), (40, 45, 60))
    return frame


def _gradient_noise_frame():
    """真实画面近似:渐变 + 逐像素噪声(颜色多、主色低、边缘足)。"""
    from PIL import Image

    width, height = 320, 240
    frame = Image.new("RGB", (width, height))
    pixels = frame.load()
    for y in range(height):
        base = (y * 255) // max(height - 1, 1)
        for x in range(width):
            noise = ((x * 73856093) ^ (y * 19349663)) & 0xFF
            value = min(255, base // 2 + noise // 2)
            pixels[x, y] = (value, value, value)
    return frame


def selftest():
    from PIL import Image

    size = (160, 120)

    results = []

    def check(name, cond, extra=""):
        results.append(bool(cond))
        print("selftest [%s] %s%s" % (name, "OK" if cond else "FAIL", extra))

    with tempfile.TemporaryDirectory() as tmp:
        black = _make_png(tmp, "black.png", BLACK)
        white = _make_png(tmp, "white.png", WHITE)
        grey = _make_png(tmp, "grey.png", (128, 128, 128))
        gradient = _make_png(
            tmp, "gradient.png", Image.linear_gradient("L").convert("RGB").resize(size))
        near_flat = _make_png(tmp, "near_flat.png", _near_flat_frame())
        white_block = _make_png(tmp, "white_block.png", _white_with_block_frame())
        noise = _make_png(tmp, "gradient_noise.png", _gradient_noise_frame())
        tiny = _make_png(tmp, "tiny.png", Image.new("RGB", (1, 1), (128, 128, 128)))
        empty = os.path.join(tmp, "empty.png")
        with open(empty, "wb"):
            pass
        missing = os.path.join(tmp, "no_such.png")

        check("① 纯黑图 -> 不合格", run([black]) == 1)
        check("② 纯白图 -> 不合格", run([white]) == 1)
        check("③ 99% 单色 -> 不合格", run([near_flat]) == 1)
        check("④ 白底+黑块(模拟 13KB) -> 不合格", run([white_block]) == 1)
        check("⑤ 渐变+噪声(真实画面) -> 合格", run([noise]) == 0)
        check("灰度渐变无噪声 -> 不合格(细节不足)", run([gradient]) == 1)
        check("纯灰单色 -> 不合格(主色 100%)", run([grey]) == 1)
        check("0 字节文件 -> 不合格", run([empty]) == 1)
        check("文件不存在 -> 不合格", run([missing]) == 1)
        check("1×1 纯灰(尺寸过小) -> 不合格", run([tiny]) == 1)
        check("空路径列表 -> 拒绝静默通过", run([]) == 2)
        check("阈值可覆盖(③ 放宽后通过)", run(
            [near_flat], max_dominant=1.0, min_colors=1, min_edge=0.0) == 0)
        check("多张里夹一张纯黑/纯白 -> 判红", run([noise, black, white]) == 1)
        check("多张全通过 -> 通过", run([noise, white_block], min_colors=1, min_edge=0.0) == 0)

    if all(results):
        print("selftest OK (%d 项)" % len(results))
        return 0
    print("selftest FAIL (%d/%d 项失败)" % (results.count(False), len(results)))
    return 1


# ---------------------------------------------------------------- main

def main(argv=None):
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(errors="replace")
    parser = argparse.ArgumentParser(
        description="黄金截图门禁(存在/≥100×100/非纯黑非纯白/主色/颜色数/边缘)")
    parser.add_argument("paths", nargs="*", metavar="PNG", help="待校验的截图路径")
    parser.add_argument("--selftest", action="store_true", help="脚本自检")
    parser.add_argument("--max-dominant", type=float, default=MAX_DOMINANT,
                        help="主色像素占比上限(默认 %.2f)" % MAX_DOMINANT)
    parser.add_argument("--min-colors", type=int, default=MIN_COLORS,
                        help="不同颜色数下限(默认 %d)" % MIN_COLORS)
    parser.add_argument("--min-edge", type=float, default=MIN_EDGE,
                        help="相邻像素差 >%d 的比例下限(默认 %.2f)" % (EDGE_DELTA, MIN_EDGE))
    args = parser.parse_args(argv)
    if args.selftest:
        return selftest()
    return run(args.paths, args.max_dominant, args.min_colors, args.min_edge)


if __name__ == "__main__":
    sys.exit(main())
