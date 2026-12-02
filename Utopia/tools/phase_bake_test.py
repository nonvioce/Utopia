#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""N-014a PhaseMap 数值验收（自包含合成场景）。

本轮把验收从「读真实素材 + 恒真断言」改成「代码生成合成输入 + 可证伪对照」：

  ① 顺滑推进：p=0.00..1.00 每 0.05 一档，覆盖数单调不减；每个非零增量
     ∈ [1, 25% 总覆盖]；至少 12 档非零增量。只断言性质，不写死期望值。
  ② 悬挑下方不误积雪（A/B 对照）：
     A = 同一段墙/地板，上方无悬挑；B = 完全相同的墙/地板，正上方加悬挑。
     断言 A 的檐下带在 p=0.5 全覆盖、B 的同一带覆盖为 0。
     自证：把遮挡计算关掉（bake_layer(occlusion=False)）后，B 的覆盖数必须
     回到 A 的数值（0 -> N）。若删掉遮挡实现，B 的覆盖会变成 N>0，② 必红。
  ③ 迎风/背风差异：同一合成物件，wind-angle 135 与 315 在 p=0.5 的覆盖率
     差 >= 5 个百分点，且覆盖重心沿风向相反。
  附加：bit6 垂挂物合法性；全透明 / 1x1 鲁棒性；CLI 在临时目录烘焙合成输入。

所有输入由 make_* 函数按 w/h 程序化生成，写入 tempfile.TemporaryDirectory，
不读 assets/ 或仓库外任何素材；断言里不出现外部素材尺寸常量。

用法： python3 tools/phase_bake_test.py
"""

import importlib.util
import math
import os
import subprocess
import sys
import tempfile

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))

_spec = importlib.util.spec_from_file_location("phase_bake", os.path.join(HERE, "phase_bake.py"))
pb = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(pb)

PRESET = pb.PRESETS["snow"]
RESULTS = []


def record(name, ok, detail):
    RESULTS.append((name, ok, detail))
    print(("PASS " if ok else "FAIL ") + name + "  " + detail)


# ---------------------------------------------------------------- 合成场景
def make(w, h, gen):
    return [gen(x, y) for y in range(h) for x in range(w)]


def save_png(path, w, h, data):
    img = Image.new("RGBA", (w, h))
    img.putdata(data)
    img.save(path)


def scene_ground(w=24, h=24):
    """整块不透明地面，带程序化明暗，不依赖任何素材。"""
    def gen(x, y):
        n = pb.value_noise(x * 0.7, y * 0.7, 11)
        v = int(60 + 70 * n)
        return (v // 2, v, v // 3, 255)
    return make(w, h, gen)


def arch_geometry(w, h):
    """拱形场景的几何参数，全部由 w/h 推导。"""
    margin = max(1, w // 12)
    roof_y0, roof_y1 = h // 6, h // 3
    return {
        "roof_y0": roof_y0, "roof_y1": roof_y1,
        "pillar_y0": roof_y1 + 1, "floor_y0": h // 2 - 1,
        "x0": margin, "x1": w - 1 - margin,
        "px0": margin, "px1": margin + 1,
        "px2": w - 2 - margin, "px3": w - 1 - margin,
    }


def scene_arch(w=24, h=24, with_roof=True):
    """一段墙 + 地板 + 左右支柱；with_roof 控制正上方是否加悬挑。

    所有坐标由 w/h 推导，A/B 两版的墙/地板像素完全一致，只差顶板。
    """
    g = arch_geometry(w, h)

    def gen(x, y):
        roof = with_roof and g["roof_y0"] <= y <= g["roof_y1"] and g["x0"] <= x <= g["x1"]
        pillar = (g["pillar_y0"] <= y <= h - 1
                  and (g["px0"] <= x <= g["px1"] or g["px2"] <= x <= g["px3"]))
        floor = g["floor_y0"] <= y <= h - 1 and g["x0"] <= x <= g["x1"]
        return (70, 110, 90, 255) if (roof or pillar or floor) else (0, 0, 0, 0)
    return make(w, h, gen)


def arch_under_eave_band(w, h):
    """檐下带：顶板与地板之间的空气缺口下方 occlusion_depth 行。

    纯几何推导，不参考烘焙器算出的 occ 掩码；这样即使删掉遮挡实现，
    带子仍在，B 的覆盖会变成 N>0，② 会在「B覆盖==0」上直接变红。
    """
    g = arch_geometry(w, h)
    depth = PRESET["occlusion_depth"]
    return [y * w + x
            for y in range(g["floor_y0"], g["floor_y0"] + depth)
            for x in range(g["px1"] + 1, g["px2"])]


def scene_hanging_bar(w=24, h=24):
    """悬空竖板：底边下方是空气，用来触发 bit6 垂挂物。"""
    x0, x1 = w // 2 - 2, w // 2 + 1
    y0, y1 = h // 6, h // 2 + 2

    def gen(x, y):
        return (70, 110, 90, 255) if (x0 <= x <= x1 and y0 <= y <= y1) else (0, 0, 0, 0)
    return make(w, h, gen)


# ---------------------------------------------------------------- 烘焙 / 统计
def bake(w, h, data, angle=135.0, occlusion=True):
    return pb.bake_layer(w, h, data, PRESET, angle, 0.35, occlusion=occlusion)


def covered_at(phase, indices, progress=0.5):
    return sum(1 for i in indices
               if (phase[i][2] & 7) and phase[i][0] > 0
               and progress >= phase[i][0] / 254.0)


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


# ---------------------------------------------------------------- ① 顺滑推进
def acceptance_smooth(label, mask, phase):
    counts = [pb.coverage_count(mask, phase, i / 20.0) for i in range(21)]
    incs = [counts[i + 1] - counts[i] for i in range(20)]
    total = counts[-1]
    nonzero = [v for v in incs if v > 0]
    max_inc = max(incs) if incs else 0
    cap = 0.25 * total
    mono = all(v >= 0 for v in incs)
    within = total > 0 and all(0 < v <= cap for v in nonzero)
    smooth = len(nonzero) >= 12
    ok = mono and within and smooth
    detail = ("总覆盖=%d 单调=%s 非零档=%d 最大增量=%d(%.1f%% of total) "
              "每个非零增量∈(0,25%%]=%s"
              % (total, mono, len(nonzero), max_inc,
                 100.0 * max_inc / max(1, total), within))
    record("① 顺滑推进 [" + label + "]", ok, detail)
    print("     p=0.00..1.00 覆盖序列: " + " ".join(str(c) for c in counts))
    print("     相邻档增量: " + " ".join(str(v) for v in incs))
    return counts


# ---------------------------------------------------------------- ② 悬挑 A/B
def acceptance_overhang(label, w, h, data_a, data_b, band):
    mask_a, mask_b = pb.mask_of(data_a), pb.mask_of(data_b)
    _w, _h, phase_a, stats_a, _fa = bake(w, h, data_a, angle=315)
    _w, _h, phase_b, stats_b, fields_b = bake(w, h, data_b, angle=315)
    occ_band = [i for i in range(w * h) if mask_b[i] and fields_b["occ"][i]]
    same_geometry = all(data_a[i] == data_b[i] for i in band)
    occ_matches = set(occ_band) == set(band)
    cov_a = covered_at(phase_a, band)
    cov_b = covered_at(phase_b, band)

    # 自证：关掉遮挡计算，B 的同一带必须重新获得覆盖。
    _w, _h, phase_b2, stats_b2, _fb2 = bake(w, h, data_b, angle=315, occlusion=False)
    cov_b2 = covered_at(phase_b2, band)

    ok = (len(band) > 0 and same_geometry and occ_matches
          and stats_a["occluded"] == 0
          and stats_b["occluded"] == len(band)
          and cov_a == len(band)
          and cov_b == 0
          and cov_b2 == cov_a and cov_b2 > 0
          and stats_b2["occluded"] == 0)
    detail = ("几何带=%d 同几何=%s occ一致=%s A覆盖=%d/%d B覆盖=%d/%d "
              "关遮挡后B覆盖=%d/%d (正常差异=%d -> 关遮挡差异=%d)"
              % (len(band), same_geometry, occ_matches, cov_a, len(band),
                 cov_b, len(band), cov_b2, len(band),
                 cov_a - cov_b, cov_a - cov_b2))
    record("② 悬挑下方 p=0.5 A/B 对照 [" + label + "]", ok, detail)
    print("     自证：遮挡关掉后 B 覆盖 %d -> %d；若删掉遮挡实现，B==0 的断言必红"
          % (cov_b, cov_b2))
    return band, phase_a, phase_b, phase_b2


# ---------------------------------------------------------------- ③ 迎风/背风
def acceptance_wind(label, w, h, data):
    mask = pb.mask_of(data)
    opaque = sum(mask)
    out = {}
    for ang in (135, 315):
        _w, _h, phase, _stats, _f = bake(w, h, data, angle=ang)
        cov = pb.coverage_count(mask, phase, 0.5)
        cen, n = coverage_centroid(mask, w, phase, 0.5)
        out[ang] = (cov, cen, n)
    cov_a, cen_a, _na = out[135]
    cov_b, cen_b, _nb = out[315]
    pct_a = 100.0 * cov_a / opaque
    pct_b = 100.0 * cov_b / opaque
    diff = abs(pct_a - pct_b)
    wf_a = (math.cos(math.radians(135)), math.sin(math.radians(135)))
    wf_b = (math.cos(math.radians(315)), math.sin(math.radians(315)))
    aligned = False
    if cen_a is not None and cen_b is not None:
        dx = cen_a[0] - cen_b[0]
        dy = cen_a[1] - cen_b[1]
        axis = (wf_a[0] - wf_b[0], wf_a[1] - wf_b[1])
        aligned = dx * axis[0] + dy * axis[1] > 0
    ok = diff >= 5.0 and aligned
    record("③ 迎风/背风差异 [" + label + "]", ok,
           "p=0.5 覆盖 135=%.2f%%(N=%d) 315=%.2f%%(N=%d) 差=%.2fpp 重心135=(%.2f,%.2f) "
           "315=(%.2f,%.2f) 沿风向相反=%s"
           % (pct_a, cov_a, pct_b, cov_b, diff, cen_a[0], cen_a[1],
              cen_b[0], cen_b[1], aligned))
    return diff


# ---------------------------------------------------------------- bit6 附加
def acceptance_drip(label, w, h, data, angle=135):
    mask = pb.mask_of(data)
    _w, _h, phase, _stats, _f = bake(w, h, data, angle=angle)
    drip = [i for i in range(w * h) if phase[i][2] & pb.BIT_DRIP]
    bad = 0
    for i in drip:
        x, y = i % w, i // w
        if mask[i] or not any(0 <= y - k and mask[(y - k) * w + x] for k in range(1, 5)):
            bad += 1
    record("bit6 垂挂物合法性 [" + label + "]", len(drip) > 0 and bad == 0,
           "bit6=%d 非法=%d" % (len(drip), bad))


# ---------------------------------------------------------------- 鲁棒性
def acceptance_robustness():
    w, h = 8, 8
    data = [(0, 0, 0, 0)] * (w * h)
    _w, _h, phase, _s, _f = bake(w, h, data)
    record("鲁棒性 全透明 8x8", all(p == (0, 0, 0, 0) for p in phase)
           and pb.coverage_count(pb.mask_of(data), phase, 1.0) == 0,
           "phase 全 0")
    data = [(90, 160, 80, 255)]
    _w, _h, phase, _s, _f = bake(1, 1, data)
    record("鲁棒性 1x1", len(phase) == 1, "phase len=%d" % len(phase))


# ---------------------------------------------------------------- CLI 自包含
def acceptance_cli(temp_dir, w, h, data):
    in_path = os.path.join(temp_dir, "cli_ground.png")
    save_png(in_path, w, h, data)
    out_dir = os.path.join(temp_dir, "cli_out")
    progress = (0.1, 0.5, 0.9)
    cmd = [sys.executable, "-I", os.path.join(HERE, "phase_bake.py"),
           "--input", in_path, "--out-dir", out_dir, "--name", "cli_ground",
           "--progress", ",".join("%.2f" % p for p in progress)]
    proc = subprocess.run(cmd, capture_output=True, text=True)
    phase_path = os.path.join(out_dir, "cli_ground.phase.png")
    previews = [os.path.join(out_dir, "preview_p%.2f.png" % p) for p in progress]
    files_ok = os.path.isfile(phase_path) and all(os.path.isfile(p) for p in previews)
    decoded_ok = False
    if files_ok:
        img = Image.open(phase_path).convert("RGBA")
        raw = img.tobytes()  # RGBA 顺序；避免 Pillow 14 将移除的 getdata()
        decoded_ok = img.size == (w, h) and any(raw[i] > 0 for i in range(0, len(raw), 4))
    ok = proc.returncode == 0 and files_ok and decoded_ok
    record("CLI 临时目录烘焙合成输入", ok,
           "rc=%d phase=%s previews=%d 解码=%s"
           % (proc.returncode, os.path.basename(phase_path), len(previews), decoded_ok))
    if not ok:
        print(proc.stdout)
        print(proc.stderr, file=sys.stderr)


# ---------------------------------------------------------------- 主流程
def main():
    print("== N-014a PhaseMap 数值验收（自包含合成场景） ==")
    with tempfile.TemporaryDirectory(prefix="n014a_") as td:
        scenes = {
            "ground": scene_ground(),
            "arch": scene_arch(with_roof=True),
            "arch_noroof": scene_arch(with_roof=False),
            "bar": scene_hanging_bar(),
        }
        paths = {}
        for name, data in scenes.items():
            path = os.path.join(td, name + ".png")
            save_png(path, 24, 24, data)
            paths[name] = path

        # 从临时目录读回，证明输入全部来自合成 PNG，不依赖 assets/。
        gw, gh, gdata = pb.load_layer(paths["ground"])
        aw, ah, adata = pb.load_layer(paths["arch"])
        nw, nh, ndata = pb.load_layer(paths["arch_noroof"])
        bw, bh, bdata = pb.load_layer(paths["bar"])
        print("合成场景（临时目录）: ground %dx%d, arch %dx%d, arch_noroof %dx%d, bar %dx%d"
              % (gw, gh, aw, ah, nw, nh, bw, bh))

        # ① 地面
        gmask = pb.mask_of(gdata)
        _w, _h, gphase, gstats, _gf = bake(gw, gh, gdata)
        print("地面 mode=%s opaque=%d" % (gstats["mode"], gstats["opaque"]))
        acceptance_smooth("ground %dx%d" % (gw, gh), gmask, gphase)

        # ① 物件
        amask = pb.mask_of(adata)
        _w, _h, aphase, astats, _af = bake(aw, ah, adata)
        print("拱形物件 mode=%s opaque=%d occluded=%d eligible=%d"
              % (astats["mode"], astats["opaque"], astats["occluded"], astats["eligible"]))
        acceptance_smooth("arch %dx%d" % (aw, ah), amask, aphase)

        # ② 悬挑 A/B：A 无顶板，B 同墙同地板 + 正上方顶板
        eave_band = arch_under_eave_band(aw, ah)
        acceptance_overhang("synthetic arch %dx%d" % (aw, ah), aw, ah, ndata, adata,
                            eave_band)

        # bit6 附加
        acceptance_drip("hanging bar", bw, bh, bdata)

        # ③ 迎风/背风
        acceptance_wind("synthetic arch", aw, ah, adata)

        # 鲁棒性 + CLI
        acceptance_robustness()
        acceptance_cli(td, gw, gh, gdata)

    failed = [r for r in RESULTS if not r[1]]
    print("\n== 汇总: %d/%d 通过 ==" % (len(RESULTS) - len(failed), len(RESULTS)))
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
