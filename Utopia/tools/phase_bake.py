#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""N-014a: PhaseMap 离线烘焙器（单图层最小验证）。

把一张精灵 / 地面瓦片烘焙成 4 通道 PhaseMap（与 xprite-phase 的
`shaders/godot/phase_surface.gdshader` 协议一致）：

    R = 连续到达 rank (1..254；0 = 永不覆盖)
    G = 2.5D 法线色调档 0..4（4 = 最朝上）
    B = bitflags（bit0-2 离散阶段 1..4；bit4 轮廓外抬；bit5 顶盖；bit6 悬挑垂挂）
    A = 有效掩码

只依赖 PIL + 标准库，禁止 numpy。用法：

    python -I tools/phase_bake.py --input <png> [--rect x,y,w,h] --preset snow \
        --wind-angle 135 --wind-strength 0.35 --out-dir <dir> \
        --progress 0.1,0.3,0.5,0.7,0.9
    python -I tools/phase_bake.py --selftest
"""

import argparse
import math
import os
import sys

from PIL import Image

INF = 1e12
BIT_LIFT = 16   # bit4: 轮廓外抬（暗描边）
BIT_CAP = 32    # bit5: 轮廓外抬 1px 雪帽
BIT_DRIP = 64   # bit6: 悬挑 / 遮挡下方 1-3px 垂挂
EXT_MASK = BIT_LIFT | BIT_CAP | BIT_DRIP

# 预览 / shader 默认调色板由调用方传入；这里给 snow 一份参考色。
SNOW_TONES = [
    (0.62, 0.72, 0.86),
    (0.72, 0.81, 0.92),
    (0.82, 0.89, 0.96),
    (0.90, 0.94, 0.99),
    (0.97, 0.99, 1.00),
]
OUTLINE_COLOR = (0.13, 0.14, 0.20)
OVERHANG_COLOR = (0.75, 0.87, 0.96)

PRESETS = {
    "snow": {
        "top_depth_ratio": 0.30,
        "min_top_depth": 5.0,
        "max_top_depth": 24.0,
        "wind_depth": 10.0,
        "rim_depth": 2.0,
        "occlusion_depth": 3,
        "drip_prob": 0.34,
        "drip_max": 3,
        "ground_base": 0.30,
        "ground_wind": 0.55,
        "ground_rim": 0.15,
    },
}


# ---------------------------------------------------------------- 基础工具
def clamp(v, lo=0.0, hi=1.0):
    return lo if v < lo else hi if v > hi else v


def clamp01(v):
    return clamp(v, 0.0, 1.0)


def hash01(x, y, salt):
    n = (x * 374761393 + y * 668265263 + salt * 1442695040888963407) & 0xFFFFFFFF
    n = ((n ^ (n >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((n ^ (n >> 16)) & 0xFFFFFFFF) / 4294967295.0


def value_noise(x, y, salt):
    x0 = math.floor(x)
    y0 = math.floor(y)
    fx = x - x0
    fy = y - y0
    fx = fx * fx * (3.0 - 2.0 * fx)
    fy = fy * fy * (3.0 - 2.0 * fy)
    a = hash01(x0, y0, salt)
    b = hash01(x0 + 1, y0, salt)
    c = hash01(x0, y0 + 1, salt)
    d = hash01(x0 + 1, y0 + 1, salt)
    return (a * (1.0 - fx) + b * fx) * (1.0 - fy) + (c * (1.0 - fx) + d * fx) * fy


def pixels_rgba(img):
    """统一像素访问口径：tobytes() + 显式 RGBA 步长 4。

    不用 Image.getdata()（Pillow 14 将移除）；本工具与 phase_bake_test.py
    都走这一函数，保证同一张图的像素序只有一种解释，换 Pillow 版本不会分叉。
    """
    raw = img.tobytes()
    return [tuple(raw[i:i + 4]) for i in range(0, len(raw), 4)]


def load_layer(path, rect=None):
    img = Image.open(path).convert("RGBA")
    iw, ih = img.size
    if rect:
        x, y, w, h = rect
        x0, y0 = max(0, x), max(0, y)
        x1, y1 = min(iw, x + w), min(ih, y + h)
        if x1 <= x0 or y1 <= y0:
            raise ValueError("rect %r 与图像 %dx%d 无交集" % (rect, iw, ih))
        if (x0, y0, x1 - x0, y1 - y0) != (x, y, w, h):
            print("note: rect 越界已裁剪 -> %d,%d,%d,%d (原图 %dx%d)"
                  % (x0, y0, x1 - x0, y1 - y0, iw, ih), file=sys.stderr)
        img = img.crop((x0, y0, x1, y1))
    w, h = img.size
    return w, h, pixels_rgba(img)


def mask_of(data):
    return [1 if p[3] > 0 else 0 for p in data]


def luminance_of(data):
    return [(0.3 * p[0] + 0.59 * p[1] + 0.11 * p[2]) / 255.0 for p in data]


def box_blur(field, w, h, r):
    if r <= 0:
        return list(field)
    tmp = [0.0] * (w * h)
    for y in range(h):
        row = y * w
        for x in range(w):
            s = 0.0
            n = 0
            for dx in range(-r, r + 1):
                xx = x + dx
                if 0 <= xx < w:
                    s += field[row + xx]
                    n += 1
            tmp[row + x] = s / n
    out = [0.0] * (w * h)
    for y in range(h):
        for x in range(w):
            s = 0.0
            n = 0
            for dy in range(-r, r + 1):
                yy = y + dy
                if 0 <= yy < h:
                    s += tmp[yy * w + x]
                    n += 1
            out[y * w + x] = s / n
    return out


# ---------------------------------------------------------------- 距离场
def _edt1d(f):
    n = len(f)
    d = [0.0] * n
    v = [0] * n
    z = [0.0] * (n + 1)
    k = 0
    v[0] = 0
    z[0] = -INF
    z[1] = INF
    for q in range(1, n):
        s = ((f[q] + q * q) - (f[v[k]] + v[k] * v[k])) / (2 * q - 2 * v[k])
        while s <= z[k]:
            k -= 1
            s = ((f[q] + q * q) - (f[v[k]] + v[k] * v[k])) / (2 * q - 2 * v[k])
        k += 1
        v[k] = q
        z[k] = s
        z[k + 1] = INF
    k = 0
    for q in range(n):
        while z[k + 1] < q:
            k += 1
        dx = q - v[k]
        d[q] = dx * dx + f[v[k]]
    return d


def edt(w, h, is_seed):
    """精确欧氏距离变换（Felzenszwalb 可分离抛物线包络，O(W*H)）。"""
    grid = [0.0 if is_seed(i) else INF for i in range(w * h)]
    if all(v > 0.0 for v in grid):
        return [99.0] * (w * h)
    for x in range(w):
        col = [grid[y * w + x] for y in range(h)]
        d = _edt1d(col)
        for y in range(h):
            grid[y * w + x] = d[y]
    out = [0.0] * (w * h)
    for y in range(h):
        row = [grid[y * w + x] for x in range(w)]
        d = _edt1d(row)
        for x in range(w):
            out[y * w + x] = math.sqrt(min(d[x], INF))
    return out


def chamfer(w, h, seeds, cost, passable):
    """2D 势能扩散：两遍 8 邻域 Chamfer 传播（不是逐列扫描）。"""
    d = [0.0 if seeds[i] else INF for i in range(w * h)]

    def relax(i, j, mul):
        if not passable[j] or d[j] >= INF:
            return
        cand = d[j] + cost[i] * mul
        if cand < d[i]:
            d[i] = cand

    for _ in range(2):
        for y in range(h):
            for x in range(w):
                i = y * w + x
                if not passable[i] or cost[i] >= 90.0:
                    continue
                if y > 0:
                    relax(i, i - w, 1.0)
                    if x > 0:
                        relax(i, i - w - 1, 1.4142)
                    if x < w - 1:
                        relax(i, i - w + 1, 1.4142)
                if x > 0:
                    relax(i, i - 1, 1.0)
        for y in range(h - 1, -1, -1):
            for x in range(w - 1, -1, -1):
                i = y * w + x
                if not passable[i] or cost[i] >= 90.0:
                    continue
                if y < h - 1:
                    relax(i, i + w, 1.0)
                    if x < w - 1:
                        relax(i, i + w + 1, 1.4142)
                    if x > 0:
                        relax(i, i + w - 1, 1.4142)
                if x < w - 1:
                    relax(i, i + 1, 1.0)
    return d


def silhouette_distance(mask, w, h):
    """到轮廓（图像外 1px 视为空气）的欧氏距离。"""
    W, H = w + 2, h + 2
    padded = [0] * (W * H)
    for y in range(h):
        for x in range(w):
            padded[(y + 1) * W + x + 1] = mask[y * w + x]
    d = edt(W, H, lambda i: padded[i] == 0)
    return [d[(y + 1) * W + x + 1] for y in range(h) for x in range(w)]


def components(mask, w, h):
    labels = [-1] * (w * h)
    cur = 0
    for start in range(w * h):
        if not mask[start] or labels[start] >= 0:
            continue
        stack = [start]
        labels[start] = cur
        while stack:
            i = stack.pop()
            y, x = divmod(i, w)
            for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                nx, ny = x + dx, y + dy
                if 0 <= nx < w and 0 <= ny < h:
                    j = ny * w + nx
                    if mask[j] and labels[j] < 0:
                        labels[j] = cur
                        stack.append(j)
        cur += 1
    return labels, cur


# ---------------------------------------------------------------- 几何场
def compute_normals(lum, mask, w, h):
    sm = box_blur(box_blur(lum, w, h, 1), w, h, 1)
    nx = [0.0] * (w * h)
    ny = [0.0] * (w * h)
    gain = 7.0
    for y in range(h):
        for x in range(w):
            i = y * w + x
            if not mask[i]:
                continue
            left = sm[i - 1] if x > 0 and mask[i - 1] else sm[i]
            right = sm[i + 1] if x < w - 1 and mask[i + 1] else sm[i]
            up = sm[i - w] if y > 0 and mask[i - w] else sm[i]
            down = sm[i + w] if y < h - 1 and mask[i + w] else sm[i]
            gx = (right - left) * 0.5
            gy = (down - up) * 0.5
            # 亮度当高度：下方更亮 => 面朝下；ny > 0 表示朝上。
            ny[i] = clamp(-gy * gain, -1.0, 1.0)
            nx[i] = clamp(-gx * gain, -1.0, 1.0)
    return nx, ny


def outward_normals(dist, mask, w, h):
    nx = [0.0] * (w * h)
    ny = [0.0] * (w * h)
    for y in range(h):
        for x in range(w):
            i = y * w + x
            if not mask[i]:
                continue
            left = dist[i - 1] if x > 0 else dist[i]
            right = dist[i + 1] if x < w - 1 else dist[i]
            up = dist[i - w] if y > 0 else dist[i]
            down = dist[i + w] if y < h - 1 else dist[i]
            # dist 向内增大 -> 外法线 = -grad
            ox = -(right - left) * 0.5
            oy = -(down - up) * 0.5
            ln = math.hypot(ox, oy)
            if ln > 1e-6:
                nx[i] = ox / ln
                ny[i] = oy / ln
    return nx, ny


def top_run_map(mask, w, h):
    tr = [0] * (w * h)
    for x in range(w):
        run = 0
        for y in range(h):
            i = y * w + x
            if mask[i]:
                tr[i] = run
                run += 1
            else:
                run = 0
    return tr


def sky_occlusion(mask, comp, w, h, depth):
    """悬挑自遮挡：同一连通块内，空气缺口下方 1..depth px 判为被遮挡。"""
    occ = [0] * (w * h)
    for x in range(w):
        gap = 0
        last_comp = -1
        block = 0
        block_comp = -1
        for y in range(h):
            i = y * w + x
            if not mask[i]:
                gap += 1
                block = 0
                continue
            c = comp[i]
            if gap > 0 and last_comp == c:
                block = depth
                block_comp = c
            elif block > 1 and block_comp == c:
                block -= 1
            else:
                block = 0
            if block > 0:
                occ[i] = 1
            gap = 0
            last_comp = c
    return occ


def detect_mode(mask, w, h):
    area = w * h
    if area == 0:
        return "object"
    n = sum(mask)
    if n < 0.92 * area:
        return "object"
    edge = 0
    edge_n = 0
    for x in range(w):
        edge += mask[x] + mask[(h - 1) * w + x]
        edge_n += 2
    for y in range(h):
        edge += mask[y * w] + mask[y * w + w - 1]
        edge_n += 2
    return "ground" if edge >= 0.9 * edge_n else "object"


# ---------------------------------------------------------------- 势能
def wind_potential(dist, onx, ony, mask, occ, w, h, wind_from, preset, strength, depth):
    align = [0.0] * (w * h)
    for i in range(w * h):
        if mask[i]:
            align[i] = max(0.0, onx[i] * wind_from[0] + ony[i] * wind_from[1])
    seeds = [False] * (w * h)
    cost = [99.0] * (w * h)
    passable = [False] * (w * h)
    for i in range(w * h):
        if not mask[i] or occ[i]:
            continue
        passable[i] = True
        cost[i] = 1.0 + 1.8 * (1.0 - align[i])
        if align[i] > 0.25 and dist[i] <= 1.6:
            seeds[i] = True
    wd = chamfer(w, h, seeds, cost, passable)
    scale = clamp(strength / 0.35, 0.0, 2.0)
    out = [0.0] * (w * h)
    for i in range(w * h):
        if not mask[i] or occ[i]:
            continue
        out[i] = max(0.0, 1.0 - wd[i] / depth) * clamp01(align[i] * 1.7) * scale
    return out


def top_potential(mask, occ, upness, cost_extra, w, h, preset):
    seeds = [False] * (w * h)
    cost = [99.0] * (w * h)
    passable = [False] * (w * h)
    for y in range(h):
        for x in range(w):
            i = y * w + x
            if not mask[i] or occ[i]:
                continue
            above_air = y == 0 or not mask[i - w]
            below_air = y == h - 1 or not mask[i + w]
            seeds[i] = above_air or below_air
            passable[i] = True
            c = 1.0 + 2.2 * (1.0 - upness[i])
            if upness[i] < 0.12:
                c = 6.0
            cost[i] = c + cost_extra[i]
    sd = chamfer(w, h, seeds, cost, passable)
    md = clamp(preset["top_depth_ratio"] * h,
               preset["min_top_depth"], preset["max_top_depth"])
    out = [0.0] * (w * h)
    for i in range(w * h):
        if not mask[i] or occ[i]:
            continue
        out[i] = max(0.0, 1.0 - sd[i] / md) * (0.55 + 0.45 * upness[i])
    return out


def score_fields(mask, comp, occ, dist, upness, lum, onx, ony, w, h, preset,
                 wind_from, wind_strength, mode, salt):
    # 俯视地面整块都在风程内：风程取整块对角线，避免中心出现同分平台 -> 进度跳变。
    wind_depth = (max(preset["wind_depth"], 1.5 * (w + h))
                  if mode == "ground" else preset["wind_depth"])
    p_wind = wind_potential(dist, onx, ony, mask, occ, w, h, wind_from, preset,
                            wind_strength, wind_depth)
    if mode == "ground":
        # 俯视瓦片是一整块水平面：迎风势能用沿风向的平面波，而不是轮廓外法线
        # （瓦片中心没有「面」，用外法线会在对角线上产生同分平台，进度就会跳变）。
        scale = clamp(wind_strength / 0.35, 0.0, 2.0)
        cx, cy = (w - 1) * 0.5, (h - 1) * 0.5
        half = max(1.0, 0.5 * math.hypot(w, h))
        for y in range(h):
            for x in range(w):
                i = y * w + x
                if not mask[i]:
                    continue
                proj = ((x - cx) * wind_from[0] + (y - cy) * wind_from[1]) / half
                p_wind[i] = clamp01(0.5 + 0.5 * proj) * scale
    p_top = top_potential(mask, occ, upness, [0.0] * (w * h), w, h, preset)
    smooth_lum = box_blur(lum, w, h, 2)
    p_conc = [0.0] * (w * h)
    p_rim = [0.0] * (w * h)
    for i in range(w * h):
        if not mask[i]:
            continue
        p_conc[i] = clamp01(-(lum[i] - smooth_lum[i]) * 10.0) * 0.65
        p_rim[i] = clamp01(1.0 - dist[i] / preset["rim_depth"]) * upness[i] * 0.5
    # 背风面吹蚀：外法线朝下风向的面被风刮走，积雪显著减少（不是简单调参，是另一路物理场）。
    wind_to = (-wind_from[0], -wind_from[1])
    score = [0.0] * (w * h)
    for y in range(h):
        for x in range(w):
            i = y * w + x
            if not mask[i] or occ[i]:
                continue
            leeward = clamp01(onx[i] * wind_to[0] + ony[i] * wind_to[1])
            if mode == "ground":
                # 俯视地面是一整块水平面：风只改变先后顺序，不把背风半区判死。
                s = (preset["ground_base"] + preset["ground_wind"] * p_wind[i]
                     + preset["ground_rim"] * p_rim[i])
                s *= (1.0 - 0.25 * leeward)
            else:
                # 只有「顶面薄毯」区域内的凹陷/外缘参与；否则侧面轮廓会被误当成积雪外框。
                gate = clamp01(p_top[i] * 2.5)
                s = max(p_top[i], p_wind[i], p_conc[i] * gate, p_rim[i] * gate)
                s *= (1.0 - 0.55 * leeward)
                if leeward > 0.55 and p_wind[i] < 0.05:
                    s = 0.0
            s *= 0.85 + 0.30 * value_noise(x * 0.6, y * 0.6, salt)
            score[i] = clamp(s, 0.0, 1.0)
    return score, p_top, p_wind, p_conc, p_rim


# ---------------------------------------------------------------- 打包
def rank_to_stage(rank):
    if rank <= 0 or rank >= 255:
        return 0
    return 1 if rank <= 64 else 2 if rank <= 128 else 3 if rank <= 192 else 4


def assign_ranks(score, eligible):
    """势能 -> 连续到达 rank 的直接映射（与上游 writeDirectArrival 同构）。

    势能越高 -> rank 越小 -> 越早到达（shader: accumulation >= rank/254 即激活）。
    不做全图直方图均衡：均衡会让 p=0.5 恒等于「合格像素的一半」，把迎风/背风的
    真实势能差抹平。
    """
    ranks = [0] * len(score)
    for i in eligible:
        ranks[i] = 1 + int(round((1.0 - clamp01(score[i])) * 253.0))
    return ranks


def apply_extrusions(w, h, mask, rank, tone, flags, upness, lum, preset, salt):
    for y in range(1, h):
        for x in range(w):
            i = y * w + x
            if not mask[i] or mask[i - w] or rank[i] <= 0:
                continue
            j = i - w
            if rank[i] <= 210 and flags[j] == 0:
                if lum[i] < 0.30:
                    r = min(254, rank[i] + 8)
                    flags[j] = BIT_LIFT | rank_to_stage(r)
                else:
                    r = min(254, rank[i] + 6)
                    flags[j] = BIT_CAP | rank_to_stage(r)
                    tone[j] = 4
                rank[j] = r
    for y in range(h - 1):
        for x in range(w):
            i = y * w + x
            if not mask[i] or mask[i + w] or rank[i] <= 0 or upness[i] >= 0.55:
                continue
            if x % 3 != 0 or hash01(x, y, salt + 107) >= preset["drip_prob"]:
                continue
            length = 1 + int(hash01(x, y, salt + 109) * preset["drip_max"])
            for dy in range(1, length + 1):
                ty = y + dy
                if ty >= h:
                    break
                j = ty * w + x
                if mask[j] or flags[j] != 0:
                    break
                r = min(254, rank[i] + 10 + dy * 12)
                rank[j] = r
                tone[j] = 4 if dy == length else 3
                flags[j] = BIT_DRIP | rank_to_stage(r)


def coverage_count(mask, phase, progress):
    stage = 0
    total = 0
    for i, m in enumerate(mask):
        if not m:
            continue
        rank, tone, flags, _a = phase[i]
        st = flags & 7
        if rank > 0:
            active = progress >= rank / 254.0 and progress > 0.001
        else:
            active = st > 0 and st <= stage
        if st > 0 and rank < 255 and active:
            total += 1
    return total


def shade(base, phase, w, h, progress, tones, cool_amount=0.0):
    out = [None] * (w * h)
    for i in range(w * h):
        br, bg, bb, ba = base[i]
        rank, g, flags, _pa = phase[i]
        st = flags & 7
        tone = min(4, max(0, g))
        if rank > 0:
            active = progress >= rank / 254.0 and progress > 0.001
        else:
            active = st > 0 and st <= 0
        if ba == 0:
            if (flags & EXT_MASK) != 0 and active:
                if flags & BIT_LIFT:
                    col = OUTLINE_COLOR
                elif flags & BIT_DRIP:
                    col = OVERHANG_COLOR
                else:
                    col = tones[tone]
                out[i] = (int(col[0] * 255), int(col[1] * 255), int(col[2] * 255), 255)
            else:
                out[i] = (0, 0, 0, 0)
            continue
        grey = 0.3 * br + 0.59 * bg + 0.11 * bb
        cr = (br + (grey - br) * 0.32 * cool_amount) * (1.0 - 0.11 * cool_amount)
        cg = (bg + (grey - bg) * 0.32 * cool_amount) * (1.0 - 0.04 * cool_amount)
        cb = (bb + (grey - bb) * 0.32 * cool_amount) * (1.0 + 0.11 * cool_amount)
        if st > 0 and rank < 255 and active:
            t = tones[tone]
            cr, cg, cb = t[0] * 255.0, t[1] * 255.0, t[2] * 255.0
        out[i] = (int(clamp(cr, 0, 255)), int(clamp(cg, 0, 255)),
                  int(clamp(cb, 0, 255)), ba)
    return out


def bake_layer(w, h, data, preset, wind_angle, wind_strength, salt=1337, mode=None,
               occlusion=True):
    """烘焙单图层。

    occlusion=False 只用于测试自证：仍计算其余场，但把遮挡掩码置零，
    用来验证「关掉遮挡后悬挑下方覆盖数反转」，不影响默认烘焙行为。
    """
    mask = mask_of(data)
    lum = luminance_of(data)
    mode = mode or detect_mode(mask, w, h)
    stats = {"mode": mode, "width": w, "height": h, "pixels": w * h,
             "opaque": sum(mask), "occluded": 0, "eligible": 0}
    fields = {"mask": mask, "mode": mode}
    if stats["opaque"] == 0:
        phase = [(0, 0, 0, 0)] * (w * h)
        fields["score"] = [0.0] * (w * h)
        fields["occ"] = [0] * (w * h)
        fields["rank"] = [0] * (w * h)
        return w, h, phase, stats, fields

    comp, _n = components(mask, w, h)
    dist = silhouette_distance(mask, w, h)
    tr = top_run_map(mask, w, h)
    _nx, ny = compute_normals(lum, mask, w, h)
    onx, ony = outward_normals(dist, mask, w, h)
    occ = (sky_occlusion(mask, comp, w, h, preset["occlusion_depth"])
           if occlusion else [0] * (w * h))
    stats["occluded"] = sum(occ)

    lum_up = [clamp01(0.5 + 0.5 * ny[i]) for i in range(w * h)]
    upness = [0.0] * (w * h)
    for i in range(w * h):
        if not mask[i]:
            continue
        if mode == "ground":
            upness[i] = 0.78 + 0.22 * value_noise((i % w) * 0.5, (i // w) * 0.5, salt + 31)
        else:
            shape_up = clamp01(1.0 - tr[i] / 12.0)
            upness[i] = 0.80 * shape_up + 0.20 * lum_up[i]

    rad = math.radians(wind_angle)
    wind_from = (math.cos(rad), math.sin(rad))
    score, _pt, _pw, _pc, _pr = score_fields(
        mask, comp, occ, dist, upness, lum, onx, ony, w, h, preset,
        wind_from, wind_strength, mode, salt)

    eligible = [i for i in range(w * h) if mask[i] and not occ[i] and score[i] >= 0.08]
    stats["eligible"] = len(eligible)
    rank = assign_ranks(score, eligible)

    tone = [0] * (w * h)
    flags = [0] * (w * h)
    for i in range(w * h):
        if not mask[i] or rank[i] <= 0:
            continue
        tone[i] = int(clamp(round(upness[i] * 4.0), 0, 4))
        flags[i] = rank_to_stage(rank[i])

    if mode != "ground":
        apply_extrusions(w, h, mask, rank, tone, flags, upness, lum, preset, salt)

    phase = []
    for i in range(w * h):
        ext = flags[i] & EXT_MASK
        a = 255 if (mask[i] or ext) else 0
        phase.append((rank[i], tone[i], flags[i], a))

    fields.update({"score": score, "occ": occ, "rank": rank,
                   "comp": comp, "dist": dist, "upness": upness})
    return w, h, phase, stats, fields


# ---------------------------------------------------------------- 输出
def save_rgba(path, w, h, data, scale=1):
    img = Image.new("RGBA", (w, h))
    img.putdata(data)
    if scale > 1:
        img = img.resize((w * scale, h * scale), Image.NEAREST)
    img.save(path)
    return img.size


def bake_file(args):
    preset = PRESETS[args.preset]
    rect = tuple(int(v) for v in args.rect.split(",")) if args.rect else None
    w, h, data = load_layer(args.input, rect)
    if args.scale > 1:
        img = Image.new("RGBA", (w, h))
        img.putdata(data)
        img = img.resize((w * args.scale, h * args.scale), Image.NEAREST)
        w, h = img.size
        data = pixels_rgba(img)
    w, h, phase, stats, _fields = bake_layer(
        w, h, data, preset, args.wind_angle, args.wind_strength, args.salt)
    os.makedirs(args.out_dir, exist_ok=True)
    name = args.name or os.path.splitext(os.path.basename(args.input))[0]
    phase_path = os.path.join(args.out_dir, name + ".phase.png")
    save_rgba(phase_path, w, h, phase)
    mask = mask_of(data)
    cover = []
    for p in args.progress:
        cover.append((p, coverage_count(mask, phase, p)))
        save_rgba(os.path.join(args.out_dir, "preview_p%.2f.png" % p),
                  w, h, shade(data, phase, w, h, p, SNOW_TONES))
    print("phase: %s  (%dx%d, mode=%s, opaque=%d, occluded=%d, eligible=%d)"
          % (phase_path, w, h, stats["mode"], stats["opaque"],
             stats["occluded"], stats["eligible"]))
    print("coverage:", " ".join("p=%.2f:%d" % (p, n) for p, n in cover))
    return phase_path, stats, cover


def parse_progress(text):
    out = []
    for part in text.split(","):
        part = part.strip()
        if part:
            out.append(float(part))
    return out


# ---------------------------------------------------------------- 自检
def _make(w, h, gen):
    data = []
    for y in range(h):
        for x in range(w):
            data.append(gen(x, y))
    return w, h, data


def _self_arch(w, h):
    """自检合成拱的几何前提：坐标全部由 w/h 推出，不读烘焙器输出。

    顶板在顶部、左右支柱直落到底、地板从 h//2 开始；顶板与地板之间是空气缺口。
    """
    m = max(1, w // 8)
    return {
        "roof_y0": h // 6, "roof_y1": h // 3, "floor_y0": h // 2,
        "x0": m, "x1": w - 1 - m,
        "lx0": m, "lx1": m + 1,
        "rx0": w - 2 - m, "rx1": w - 1 - m,
    }


def _self_arch_data(w, h, g, with_roof):
    def gen(x, y):
        roof = (with_roof and g["roof_y0"] <= y <= g["roof_y1"]
                and g["x0"] <= x <= g["x1"])
        pillar = (y > g["roof_y1"]
                  and (g["lx0"] <= x <= g["lx1"] or g["rx0"] <= x <= g["rx1"]))
        floor = y >= g["floor_y0"] and g["x0"] <= x <= g["x1"]
        return (70, 110, 90, 255) if (roof or pillar or floor) else (0, 0, 0, 0)
    return _make(w, h, gen)[2]


def selftest():
    ok = True
    preset = PRESETS["snow"]

    def check(name, cond, detail=""):
        nonlocal ok
        print(("PASS " if cond else "FAIL ") + name + ("  " + detail if detail else ""))
        ok = ok and cond

    # 1) 全不透明小块：覆盖随进度单调、有连续档位
    w, h, data = _make(16, 16, lambda x, y: (60, 130, 70, 255))
    _w, _h, phase, stats, _f = bake_layer(w, h, data, preset, 135, 0.35)
    cover = [coverage_count(mask_of(data), phase, i / 20.0) for i in range(21)]
    mono = all(cover[i] <= cover[i + 1] for i in range(20))
    steps = sum(1 for i in range(20) if cover[i + 1] > cover[i])
    check("ground monotonic", mono, str(cover))
    check("ground smooth steps>=12", steps >= 12, "steps=%d" % steps)

    # 2) 全透明：必须与同尺寸全不透明在掩码通道可区分，且门槛通道无有效值。
    w, h = 4, 4
    clear = _make(w, h, lambda x, y: (0, 0, 0, 0))[2]
    solid = _make(w, h, lambda x, y: (90, 160, 80, 255))[2]
    _w, _h, ph_t, _s, _f = bake_layer(w, h, clear, preset, 135, 0.35)
    _w, _h, ph_o, _s, _f = bake_layer(w, h, solid, preset, 135, 0.35)
    gate = [p[0] for p in ph_t] + [p[2] for p in ph_t]
    check("transparent distinguishable from solid",
          all(p[3] == 0 for p in ph_t) and all(p[3] == 255 for p in ph_o)
          and all(v == 0 for v in gate)
          and coverage_count(mask_of(clear), ph_t, 1.0) == 0,
          "transparent_alpha=%d solid_alpha=%d gate_max=%d"
          % (ph_t[0][3], ph_o[0][3], max(gate)))

    # 3) 小尺寸 / 不等尺寸：长度==w*h，通道取值合法；非方阵验证行优先布局。
    bad = []
    for cw, ch in ((1, 1), (2, 2), (3, 1), (1, 3)):
        d = _make(cw, ch, lambda x, y: (90, 160, 80, 255))[2]
        _w, _h, ph, _s, _f = bake_layer(cw, ch, d, preset, 135, 0.35)
        if len(ph) != cw * ch:
            bad.append("%dx%d len=%d" % (cw, ch, len(ph)))
        elif any(p[3] != 255 or not 0 <= p[1] <= 4 or not 0 <= p[0] <= 254
                 for p in ph):
            bad.append("%dx%d channel" % (cw, ch))
    cw, ch = 5, 3
    d = _make(cw, ch, lambda x, y: ((90, 160, 80, 255) if (x, y) == (3, 2)
                                    else (0, 0, 0, 0)))[2]
    _w, _h, ph, _s, _f = bake_layer(cw, ch, d, preset, 135, 0.35)
    if (len(ph) != cw * ch or ph[2 * cw + 3][3] != 255 or ph[0][3] != 0):
        bad.append("5x3 row-major layout")
    check("tiny size layout", not bad, ",".join(bad) if bad else "ok")

    # 4) 悬挑件：顶板 + 左右支柱 + 地板（同一连通块），顶板与地板间留空气缺口。
    #    檐下带由几何直接推出（floor_y0 起 occlusion_depth 行、避开支柱），
    #    不读 fields["occ"] 反推——否则就是拿被测输出当输入验证被测输出。
    w, h = 32, 32
    g = _self_arch(w, h)
    data = _self_arch_data(w, h, g, True)
    mask = mask_of(data)
    _w, _h, phase, stats, _f = bake_layer(w, h, data, preset, 135, 0.35)
    band = [y * w + x
            for y in range(g["floor_y0"], g["floor_y0"] + preset["occlusion_depth"])
            for x in range(g["lx1"] + 1, g["rx0"])]
    covered = sum(1 for i in band if phase[i][2] & 7 and phase[i][0] > 0
                  and 0.5 >= phase[i][0] / 254.0)
    check("overhang band from geometry",
          len(band) > 0 and all(mask[i] for i in band), "band=%d" % len(band))
    check("overhang band uncovered at p=0.5", covered == 0,
          "covered=%d/%d" % (covered, len(band)))

    # 5) 迎风侧由合成几何固定：135° 来向 = 屏幕左下（x 小、y 大），315° = 右上。
    #    135 的覆盖重心必须相对 315 沿 (x 减小, y 增大) 方向偏移。
    cents = []
    for ang in (135, 315):
        _w, _h, ph, _s, _f = bake_layer(w, h, data, preset, ang, 0.35)
        sx = sy = n = 0
        for i in range(w * h):
            r, _g, b, _a = ph[i]
            if b & 7 and r > 0 and 0.5 >= r / 254.0:
                sx += i % w
                sy += i // w
                n += 1
        cents.append((sx / max(1, n), sy / max(1, n)))
    shift = (cents[1][0] - cents[0][0]) + (cents[0][1] - cents[1][1])
    check("wind centroid toward windward (135=left-down)", shift > 0,
          "shift=%.2f c135=(%.2f,%.2f) c315=(%.2f,%.2f)"
          % (shift, cents[0][0], cents[0][1], cents[1][0], cents[1][1]))

    print("SELFTEST " + ("OK" if ok else "FAILED"))
    return 0 if ok else 1


# ---------------------------------------------------------------- CLI
def build_parser():
    p = argparse.ArgumentParser(description="PhaseMap 离线烘焙（N-014a 最小验证）")
    p.add_argument("--input")
    p.add_argument("--rect", default=None, help="x,y,w,h（越界自动裁剪）")
    p.add_argument("--preset", default="snow", choices=sorted(PRESETS))
    p.add_argument("--wind-angle", type=float, default=135.0,
                   help="风的来向（度，屏幕 y 向下；135 = 从右下吹来）")
    p.add_argument("--wind-strength", type=float, default=0.35)
    p.add_argument("--out-dir", default="artifacts/phase")
    p.add_argument("--progress", default="0.1,0.3,0.5,0.7,0.9")
    p.add_argument("--name", default=None)
    p.add_argument("--scale", type=int, default=1, help="最近邻放大倍数")
    p.add_argument("--salt", type=int, default=1337)
    p.add_argument("--selftest", action="store_true")
    return p


def main(argv=None):
    args = build_parser().parse_args(argv)
    if args.selftest:
        return selftest()
    if not args.input:
        print("error: 需要 --input 或 --selftest", file=sys.stderr)
        return 2
    args.progress = parse_progress(args.progress)
    bake_file(args)
    return 0


if __name__ == "__main__":
    sys.exit(main())
