#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""N-014a PhaseMap 数值验收。

真跑三条需求池验收 + 两条鲁棒性：
  ① 顺滑推进：p=0.00..1.00 每 0.05 一档，覆盖数单调不减、相邻增量 <= 总量 25%、
     至少 12 档非零增量。
  ② 悬挑下方不误积雪：被上方不透明像素遮挡的像素带在 p=0.5 覆盖率为 0。
  ③ 迎风/背风差异：wind-angle 135 与 315 在 p=0.5 的覆盖率差 >= 5 个百分点，
     且两侧覆盖重心沿风向相反。
  鲁棒性：全透明输入、1x1 输入不崩。

用法： python -I tools/phase_bake_test.py
"""

import importlib.util
import json
import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)

_spec = importlib.util.spec_from_file_location("phase_bake", os.path.join(HERE, "phase_bake.py"))
pb = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(pb)

PRESET = pb.PRESETS["snow"]
RESULTS = []


def record(name, ok, detail):
    RESULTS.append((name, ok, detail))
    print(("PASS " if ok else "FAIL ") + name + "  " + detail)


def entry_rect(name):
    with open(os.path.join(ROOT, "assets", "terrain", "gatherables.json"), encoding="utf-8") as f:
        data = json.load(f)
    for entry in data["entries"].values():
        if entry["id"] == name:
            return tuple(entry["rect"])
    raise SystemExit("gatherables.json 里找不到 " + name)


def acceptance_smooth(label, mask, phase):
    counts = [pb.coverage_count(mask, phase, i / 20.0) for i in range(21)]
    total = counts[-1]
    mono = all(counts[i] <= counts[i + 1] for i in range(20))
    incs = [counts[i + 1] - counts[i] for i in range(20)]
    max_inc = max(incs) if incs else 0
    nonzero = sum(1 for v in incs if v > 0)
    min_nonzero = min((v for v in incs if v > 0), default=0)
    ok = mono and total > 0 and max_inc <= 0.25 * total and nonzero >= 12
    detail = ("总覆盖=%d 单调=%s 最大增量=%d(%.1f%% of total) 非零档=%d 最小非零增量=%d"
              % (total, mono, max_inc, 100.0 * max_inc / max(1, total), nonzero, min_nonzero))
    record("① 顺滑推进 [" + label + "]", ok, detail)
    print("     p=0.00..1.00 覆盖序列: " + " ".join(str(c) for c in counts))
    return counts


def build_overhang(w=32, h=32):
    def gen(x, y):
        roof = 6 <= y <= 11 and 4 <= x <= 27
        pillar = 12 <= y <= 31 and (4 <= x <= 5 or 26 <= x <= 27)
        floor = 14 <= y <= 31 and 4 <= x <= 27
        return (70, 110, 90, 255) if (roof or pillar or floor) else (0, 0, 0, 0)

    data = [gen(x, y) for y in range(h) for x in range(w)]
    return w, h, data


def acceptance_overhang(label, w, h, data):
    mask = pb.mask_of(data)
    _w, _h, phase, _stats, fields = pb.bake_layer(w, h, data, PRESET, 135, 0.35)
    occ = fields["occ"]
    band = [i for i in range(w * h) if mask[i] and occ[i]]
    covered = sum(1 for i in band
                  if (phase[i][2] & 7) and phase[i][0] > 0 and 0.5 >= phase[i][0] / 254.0)
    ok = len(band) > 0 and covered == 0
    record("② 悬挑下方 p=0.5 覆盖率 [" + label + "]", ok,
           "遮挡带=%d 覆盖=%d (%.2f%%)" % (len(band), covered, 100.0 * covered / max(1, len(band))))
    return fields


def coverage_centroid(mask, w, phase, progress):
    sx = sy = n = 0
    for i, m in enumerate(mask):
        if not m:
            continue
        r, _g, b, _a = phase[i]
        if (b & 7) and r > 0 and r < 255 and progress >= r / 254.0:
            sx += i % w
            sy += i // w
            n += 1
    if n == 0:
        return None, 0
    return (sx / n, sy / n), n


def acceptance_wind(label, w, h, data):
    mask = pb.mask_of(data)
    opaque = sum(mask)
    out = {}
    for ang in (135, 315):
        _w, _h, phase, _stats, _f = pb.bake_layer(w, h, data, PRESET, ang, 0.35)
        cov = pb.coverage_count(mask, phase, 0.5)
        cen, n = coverage_centroid(mask, w, phase, 0.5)
        out[ang] = (cov, cen, phase, n)
    cov_a, cen_a, _pa, _na = out[135]
    cov_b, cen_b, _pbh, _nb = out[315]
    pct_a = 100.0 * cov_a / opaque
    pct_b = 100.0 * cov_b / opaque
    diff = abs(pct_a - pct_b)
    wf_a = (math.cos(math.radians(135)), math.sin(math.radians(135)))
    wf_b = (math.cos(math.radians(315)), math.sin(math.radians(315)))
    assert cen_a is not None and cen_b is not None
    dx = cen_a[0] - cen_b[0]
    dy = cen_a[1] - cen_b[1]
    axis = (wf_a[0] - wf_b[0], wf_a[1] - wf_b[1])
    aligned = dx * axis[0] + dy * axis[1] > 0
    ok = diff >= 5.0 and aligned
    record("③ 迎风/背风差异 [" + label + "]", ok,
           "p=0.5 覆盖 135=%.2f%%(N=%d) 315=%.2f%%(N=%d) 差=%.2fpp 重心135=(%.2f,%.2f) "
           "315=(%.2f,%.2f) 沿风向相反=%s"
           % (pct_a, cov_a, pct_b, cov_b, diff, cen_a[0], cen_a[1], cen_b[0], cen_b[1], aligned))
    return diff


def acceptance_robustness():
    w, h = 8, 8
    data = [(0, 0, 0, 0)] * (w * h)
    _w, _h, phase, _s, _f = pb.bake_layer(w, h, data, PRESET, 135, 0.35)
    record("鲁棒性 全透明 8x8", all(p == (0, 0, 0, 0) for p in phase)
           and pb.coverage_count(pb.mask_of(data), phase, 1.0) == 0,
           "phase 全 0")
    data = [(90, 160, 80, 255)]
    _w, _h, phase, _s, _f = pb.bake_layer(1, 1, data, PRESET, 135, 0.35)
    record("鲁棒性 1x1", len(phase) == 1, "phase len=%d" % len(phase))


def main():
    print("== N-014a PhaseMap 数值验收 ==")
    # 地面：terrain_atlas 2x2 个 16x16 草地瓦片（原图高 16，32x32 rect 会被裁剪为 32x16）
    gw, gh, gdata = pb.load_layer(os.path.join(ROOT, "assets", "terrain", "terrain_atlas.png"),
                                  (0, 0, 32, 32))
    gmask = pb.mask_of(gdata)
    _w, _h, gphase, gstats, _gf = pb.bake_layer(gw, gh, gdata, PRESET, 135, 0.35)
    print("地面输入 %dx%d mode=%s opaque=%d" % (gw, gh, gstats["mode"], gstats["opaque"]))
    acceptance_smooth("ground %dx%d" % (gw, gh), gmask, gphase)

    # 物件：birch_big（rect 来自 gatherables.json；轮廓左右不对称，能体现迎风/背风差）
    rect = entry_rect("gatherable:birch_big")
    tw, th, tdata = pb.load_layer(os.path.join(ROOT, "assets", "terrain", "gatherable_atlas.png"), rect)
    tmask = pb.mask_of(tdata)
    _w, _h, tphase, tstats, tfields = pb.bake_layer(tw, th, tdata, PRESET, 135, 0.35)
    print("树输入 rect=%r %dx%d mode=%s opaque=%d occluded=%d eligible=%d"
          % (rect, tw, th, tstats["mode"], tstats["opaque"], tstats["occluded"], tstats["eligible"]))
    acceptance_smooth("tree %dx%d" % (tw, th), tmask, tphase)

    # ② 悬挑：真实树 + 合成拱形件
    acceptance_overhang("tree birch_big", tw, th, tdata)
    ow, oh, odata = build_overhang()
    acceptance_overhang("synthetic arch", ow, oh, odata)

    # bit6 垂挂物自证：bit6 像素必须是「空气 + 正上方 1..4px 有不透明支撑」
    drip = [i for i in range(tw * th) if (tphase[i][2] & pb.BIT_DRIP)]
    bad = 0
    for i in drip:
        x, y = i % tw, i // tw
        if tmask[i]:
            bad += 1
            continue
        if not any(0 <= y - k and tmask[(y - k) * tw + x] for k in range(1, 5)):
            bad += 1
    record("② bit6 垂挂物合法性 [tree]", len(drip) > 0 and bad == 0,
           "bit6=%d 非法=%d" % (len(drip), bad))

    # ③ 迎风/背风：真实树（非对称）+ 合成拱形件
    acceptance_wind("tree birch_big", tw, th, tdata)
    acceptance_wind("synthetic arch", ow, oh, odata)
    # 参考对照（不参与判定）：oak_big 轮廓接近左右对称，覆盖率差天然偏小。
    ow2 = entry_rect("gatherable:oak_big")
    w2, h2, d2 = pb.load_layer(os.path.join(ROOT, "assets", "terrain", "gatherable_atlas.png"), ow2)
    m2 = pb.mask_of(d2)
    diffs = []
    for ang in (135, 315):
        _w, _h, ph2, _s2, _f2 = pb.bake_layer(w2, h2, d2, PRESET, ang, 0.35)
        diffs.append(100.0 * pb.coverage_count(m2, ph2, 0.5) / sum(m2))
    print("参考 oak_big（不判定）: p=0.5 135=%.2f%% 315=%.2f%% 差=%.2fpp"
          % (diffs[0], diffs[1], abs(diffs[0] - diffs[1])))

    acceptance_robustness()

    failed = [r for r in RESULTS if not r[1]]
    print("\n== 汇总: %d/%d 通过 ==" % (len(RESULTS) - len(failed), len(RESULTS)))
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
