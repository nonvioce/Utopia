#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""黄金截图门禁(技术设计 02 §截图冒烟):截图必须真的画出了东西。

用法:
    python -I tools/check_shot.py <png> [<png>...]   # CI 用:有任一张不合格 = 非 0 退出
    python -I tools/check_shot.py --selftest         # 脚本自检(现场生成纯黑/纯白/近纯色/渐变图)

判定:文件存在、可解码、尺寸 ≥100×100,且不是纯黑/纯白。
用 Pillow 的逐通道 getextrema():三个通道都 min == max 说明整张图只有一种颜色,
取该颜色判黑/白。**不做像素比对** —— 不同显卡/驱动/窗口尺寸渲染结果本就不同,
比像素只会变成假红。只把「整幅纯黑」和「整幅纯白」当硬失败(渲染失败/窗口空白)。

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


def judge(extrema):
    """逐通道 extrema -> (ok, reason)。全通道 min == max = 整幅单色。"""
    if not all(lo == hi for lo, hi in extrema):
        return True, "有内容(逐通道全距 %s)" % ", ".join(
            "%d-%d" % (lo, hi) for lo, hi in extrema)
    colour = tuple(lo for lo, _ in extrema)
    if colour == BLACK:
        return False, "整幅纯黑(渲染失败:窗口没画东西)"
    if colour == WHITE:
        return False, "整幅纯白(窗口没画任何东西)"
    # brief 只把纯黑/纯白当硬失败;其它单色(如纯灰)只提示,避免驱动差异误伤。
    return True, "整幅单色 %s(可疑但不判红)" % (colour,)


def check_one(path):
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
    ok, reason = judge(image.getextrema())
    return ok, "%dx%d %d 字节 — %s" % (width, height, size, reason)


def run(paths):
    """逐张校验并打印;全部通过返回 0,否则 1。"""
    if not paths:
        print("FAIL: 没有传入任何截图路径(CI 不得静默跳过截图校验)")
        return 2
    failures = []
    for path in paths:
        ok, message = check_one(path)
        print("%s %s: %s" % ("OK  " if ok else "FAIL", path, message))
        if not ok:
            failures.append(path)
    if failures:
        print("FAIL: %d/%d 张截图不合格(缺失/纯黑/纯白/尺寸过小)。" % (len(failures), len(paths)))
        print("修复:去掉 Godot 的 --headless(headless 下不生成截图文件),确认窗口能开且 --shot= 路径可写。")
        return 1
    print("shot OK: %d 张截图均非纯黑/纯白" % len(paths))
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
    """1280×720 纯白,只在左下角点几个深色像素(模拟「几乎全白但确实画了东西」)。"""
    from PIL import Image

    frame = Image.new("RGB", (1280, 720), WHITE)
    for x in range(40, 48):
        for y in range(600, 620):
            frame.putpixel((x, y), BLACK)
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
        tiny = _make_png(tmp, "tiny.png", Image.new("RGB", (1, 1), (128, 128, 128)))
        empty = os.path.join(tmp, "empty.png")
        with open(empty, "wb"):
            pass
        missing = os.path.join(tmp, "no_such.png")

        check("纯黑图 -> 失败", run([black]) == 1)
        check("纯白图 -> 失败", run([white]) == 1)
        check("正常渐变图 -> 通过", run([gradient]) == 0)
        check("1280×720 近全白(几个深色像素) -> 通过", run([near_flat]) == 0)
        check("0 字节文件 -> 失败", run([empty]) == 1)
        check("文件不存在 -> 失败", run([missing]) == 1)
        check("1×1 纯灰(尺寸过小) -> 失败", run([tiny]) == 1)
        check("空路径列表 -> 拒绝静默通过", run([]) == 2)
        check("纯灰图 -> 通过(只提示)", run([grey]) == 0)
        check("多张里夹一张纯黑/纯白 -> 判红", run([gradient, black, white]) == 1)
        check("多张全通过 -> 通过", run([gradient, near_flat]) == 0)

    if all(results):
        print("selftest OK (%d 项)" % len(results))
        return 0
    print("selftest FAIL (%d/%d 项失败)" % (results.count(False), len(results)))
    return 1


# ---------------------------------------------------------------- main

def main(argv=None):
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(errors="replace")
    parser = argparse.ArgumentParser(description="黄金截图门禁(存在/≥100×100/非纯黑非纯白)")
    parser.add_argument("paths", nargs="*", metavar="PNG", help="待校验的截图路径")
    parser.add_argument("--selftest", action="store_true", help="脚本自检")
    args = parser.parse_args(argv)
    if args.selftest:
        return selftest()
    return run(args.paths)


if __name__ == "__main__":
    sys.exit(main())
