#!/usr/bin/env python3
"""WCAG contrast check for the runtime UI theme.

Samples the actual 9-slice/texture center pixels from game/assets/ui/kit and
the colors in FunfunTheme.tres, then checks:
  * body/list/button/toast text vs its background >= 4.5:1;
  * disabled button text vs its disabled background >= 4.5:1;
  * outlined semantic labels: fill vs outline >= 2.5:1 and outline vs card >= 4.5:1.

Pure standard library (no Pillow): decodes RGBA PNGs with zlib.
Exit code 0 = all sampled pairs pass, 1 = any pair fails.
"""

from __future__ import annotations

import re
import struct
import sys
import zlib
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
THEME = ROOT / "game" / "assets" / "ui" / "FunfunTheme.tres"

BODY_MIN = 4.5
OUTLINE_FILL_MIN = 2.5
OUTLINE_EDGE_MIN = 4.5


def parse_color(text: str) -> tuple[float, float, float, float]:
    match = re.search(r"Color\(([^)]+)\)", text)
    if not match:
        raise ValueError(f"not a Color: {text!r}")
    parts = [float(p.strip()) for p in match.group(1).split(",")]
    if len(parts) != 4:
        raise ValueError(f"expected rgba: {text!r}")
    return parts[0], parts[1], parts[2], parts[3]


def srgb_to_linear(channel: float) -> float:
    return channel / 12.92 if channel <= 0.04045 else ((channel + 0.055) / 1.055) ** 2.4


def luminance(rgb: tuple[float, float, float]) -> float:
    r, g, b = (srgb_to_linear(c) for c in rgb)
    return 0.2126 * r + 0.7152 * g + 0.0722 * b


def contrast(a: tuple[float, float, float], b: tuple[float, float, float]) -> float:
    la, lb = luminance(a), luminance(b)
    if la < lb:
        la, lb = lb, la
    return (la + 0.05) / (lb + 0.05)


def blend(
    fg: tuple[float, float, float],
    bg: tuple[float, float, float],
    alpha: float,
) -> tuple[float, float, float]:
    return tuple(fg[i] * alpha + bg[i] * (1.0 - alpha) for i in range(3))


def png_center_rgb(path: Path) -> tuple[int, int, int]:
    """Decode an 8-bit RGBA/RGB PNG and return the RGB of its center pixel."""
    data = path.read_bytes()
    if not data.startswith(b"\x89PNG\r\n\x1a\n"):
        raise ValueError(f"not a PNG: {path}")
    pos = 8
    width = height = color_type = bit_depth = 0
    idat = bytearray()
    palette: bytes | None = None
    while pos < len(data):
        length = struct.unpack(">I", data[pos : pos + 4])[0]
        kind = data[pos + 4 : pos + 8]
        chunk = data[pos + 8 : pos + 8 + length]
        pos += 12 + length
        if kind == b"IHDR":
            width, height, bit_depth, color_type, _, _, _ = struct.unpack(
                ">IIBBBBB", chunk
            )
        elif kind == b"PLTE":
            palette = chunk
        elif kind == b"IDAT":
            idat.extend(chunk)
        elif kind == b"IEND":
            break
    if bit_depth != 8:
        raise ValueError(f"unsupported bit depth {bit_depth}: {path}")
    channels = {0: 1, 2: 3, 3: 1, 4: 2, 6: 4}.get(color_type)
    if channels is None:
        raise ValueError(f"unsupported PNG color type {color_type}: {path}")
    raw = zlib.decompress(bytes(idat))
    stride = width * channels
    prev = bytearray(stride)
    rows: list[bytearray] = []
    offset = 0
    for _ in range(height):
        filter_type = raw[offset]
        offset += 1
        row = bytearray(raw[offset : offset + stride])
        offset += stride
        if filter_type == 1:
            for i in range(channels, stride):
                row[i] = (row[i] + row[i - channels]) & 0xFF
        elif filter_type == 2:
            for i in range(stride):
                row[i] = (row[i] + prev[i]) & 0xFF
        elif filter_type == 3:
            for i in range(stride):
                left = row[i - channels] if i >= channels else 0
                row[i] = (row[i] + ((left + prev[i]) >> 1)) & 0xFF
        elif filter_type == 4:
            for i in range(stride):
                a = row[i - channels] if i >= channels else 0
                b = prev[i]
                c = prev[i - channels] if i >= channels else 0
                p = a + b - c
                pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
                predictor = a if pa <= pb and pa <= pc else (b if pb <= pc else c)
                row[i] = (row[i] + predictor) & 0xFF
        elif filter_type != 0:
            raise ValueError(f"unsupported PNG filter {filter_type}: {path}")
        rows.append(row)
        prev = row
    y = height // 2
    x = width // 2
    pixel = rows[y][x * channels : (x + 1) * channels]
    if color_type == 6:
        return pixel[0], pixel[1], pixel[2]
    if color_type == 2:
        return pixel[0], pixel[1], pixel[2]
    if color_type == 3:
        assert palette is not None
        idx = pixel[0] * 3
        return palette[idx], palette[idx + 1], palette[idx + 2]
    raise ValueError(f"center sampling unsupported for color type {color_type}: {path}")


class Theme:
    def __init__(self, path: Path):
        text = path.read_text(encoding="utf-8")
        self.ext_paths: dict[str, Path] = {}
        self.styles: dict[str, dict] = {}
        self.colors: dict[tuple[str, str], tuple[float, float, float, float]] = {}
        self.resource_colors: dict[str, tuple[float, float, float, float]] = {}
        current_style: str | None = None
        in_resource = False
        for raw_line in text.splitlines():
            line = raw_line.strip()
            if line.startswith("[ext_resource"):
                path_match = re.search(r'path="res://([^"]+)"', line)
                id_match = re.search(r'id="([^"]+)"', line)
                if path_match and id_match:
                    self.ext_paths[id_match.group(1)] = ROOT / "game" / path_match.group(1)
                continue
            if line.startswith("[sub_resource"):
                id_match = re.search(r'id="([^"]+)"', line)
                current_style = id_match.group(1) if id_match else None
                if current_style is not None:
                    self.styles[current_style] = {"kind": line}
                in_resource = False
                continue
            if line.startswith("["):
                current_style = None
                in_resource = line == "[resource]"
                continue
            if current_style is not None and "=" in line:
                key, value = (part.strip() for part in line.split("=", 1))
                style = self.styles[current_style]
                if key == "texture":
                    tex_match = re.search(r'ExtResource\("([^"]+)"\)', value)
                    if tex_match:
                        style["texture"] = tex_match.group(1)
                elif key in ("modulate_color", "bg_color"):
                    style[key] = parse_color(value)
                continue
            if in_resource and "=" in line:
                key, value = (part.strip() for part in line.split("=", 1))
                if key.startswith("Label/colors/"):
                    self.colors[("Label", key.split("/", 2)[2])] = parse_color(value)
                elif "/colors/" in key:
                    type_name, prop = key.split("/colors/", 1)
                    self.colors[(type_name, prop)] = parse_color(value)
                elif key.startswith("Label/"):
                    pass
                continue

        # Cache sampled texture center colors.
        self._tex_cache: dict[Path, tuple[float, float, float]] = {}

    def texture_rgb(self, style_id: str) -> tuple[float, float, float]:
        style = self.styles[style_id]
        if "bg_color" in style:
            r, g, b, _ = style["bg_color"]
            return (r, g, b)
        path = self.ext_paths[style["texture"]]
        if path not in self._tex_cache:
            rgb8 = png_center_rgb(path)
            self._tex_cache[path] = tuple(c / 255.0 for c in rgb8)
        return self._tex_cache[path]

    def style_bg(
        self,
        style_id: str,
        under: tuple[float, float, float] | None = None,
    ) -> tuple[float, float, float]:
        style = self.styles[style_id]
        rgb = self.texture_rgb(style_id)
        mod = style.get("modulate_color", (1.0, 1.0, 1.0, 1.0))
        rgb = tuple(rgb[i] * mod[i] for i in range(3))
        alpha = mod[3]
        if alpha < 0.999:
            # 0.95 不透明卡片叠在草地底色上（project.godot default_clear_color）。
            base = under if under is not None else (0.290196, 0.45098, 0.258824)
            rgb = blend(rgb, base, alpha)
        return rgb  # type: ignore[return-value]

    def color(
        self,
        type_name: str,
        prop: str,
        fallback_type: str | None = None,
    ) -> tuple[float, float, float, float]:
        if (type_name, prop) in self.colors:
            return self.colors[(type_name, prop)]
        if fallback_type is not None and (fallback_type, prop) in self.colors:
            return self.colors[(fallback_type, prop)]
        raise KeyError(f"missing {type_name}.{prop}")


def main() -> int:
    theme = Theme(THEME)
    panel_bg = theme.style_bg("StyleBoxTexture_card")
    checks: list[tuple[str, tuple, tuple, float]] = []

    def add_body(name: str, fg_type: str, prop: str, bg: tuple, fallback: str | None = None):
        r, g, b, a = theme.color(fg_type, prop, fallback)
        fg = blend((r, g, b), bg, a) if a < 0.999 else (r, g, b)
        checks.append((name, fg, bg, BODY_MIN))

    def add_outlined(fg_type: str, bg: tuple):
        fr, fg_, fb, _ = theme.color(fg_type, "font_color")
        or_, og, ob, _ = theme.color(fg_type, "font_outline_color")
        fill = (fr, fg_, fb)
        outline = (or_, og, ob)
        checks.append((fg_type + " fill/outline", fill, outline, OUTLINE_FILL_MIN))
        checks.append((fg_type + " outline/card", outline, bg, OUTLINE_EDGE_MIN))

    # Body and list text on wooden cards.
    for type_name in (
        "LabelBodyInk",
        "LabelCaptionInk",
        "LabelDenseInk",
        "LabelHeadingInk",
        "RarityCommonLabel",
    ):
        add_body(f"{type_name}.font_color / card", type_name, "font_color", panel_bg, "Label")
    add_body("Label.font_color / card", "Label", "font_color", panel_bg)
    for type_name in (
        "MutedLabel",
        "DenseMutedLabel",
        "EmptyStateLabel",
        "LabelBodyMuted",
        "LabelCaptionMuted",
        "LabelDenseMuted",
        "LabelHeadingMuted",
    ):
        add_body(f"{type_name}.font_color / card", type_name, "font_color", panel_bg, "Label")

    # Buttons: normal / hover / pressed / primary / danger / chip / toast.
    secondary = theme.style_bg("StyleBoxTexture_btn_secondary")
    secondary_hover = theme.style_bg("StyleBoxTexture_btn_secondary_hover", secondary)
    secondary_pressed = theme.style_bg("StyleBoxTexture_btn_secondary_pressed", secondary)
    primary = theme.style_bg("StyleBoxTexture_btn_primary")
    primary_hover = theme.style_bg("StyleBoxTexture_btn_primary_hover", primary)
    primary_pressed = theme.style_bg("StyleBoxTexture_btn_primary_pressed", primary)
    danger = theme.style_bg("StyleBoxTexture_btn_danger")
    danger_pressed = theme.style_bg("StyleBoxTexture_btn_danger_pressed", danger)
    chip = theme.style_bg("StyleBoxTexture_chip_tight")
    add_body("Button.font_color / secondary", "Button", "font_color", secondary)
    add_body("Button.font_hover / secondary", "Button", "font_hover_color", secondary_hover)
    add_body("Button.font_pressed / secondary", "Button", "font_pressed_color", secondary_pressed)
    add_body("PrimaryButton.font_color / primary", "Button", "font_color", primary)
    add_body("PrimaryButton.font_hover / primary", "Button", "font_hover_color", primary_hover)
    add_body("PrimaryButton.font_pressed / primary", "Button", "font_pressed_color", primary_pressed)
    add_body("DangerButton.font_color / danger", "DangerButton", "font_color", danger)
    add_body("DangerButton.font_pressed / danger", "DangerButton", "font_pressed_color", danger_pressed)
    add_body("ChipButton.font_color / chip", "ChipButton", "font_color", chip)

    for toast_type, style_id in (
        ("ToastInfo", "StyleBoxTexture_card_blue"),
        ("ToastSuccess", "StyleBoxTexture_card_green"),
        ("ToastFailure", "StyleBoxTexture_card_red"),
    ):
        bg = theme.style_bg(style_id, panel_bg)
        add_body(f"{toast_type}.font_color / style", toast_type, "font_color", bg,
                 "ToastLabel")

    # Disabled text must remain readable on gray/compact-disabled surfaces.
    disabled_bg = theme.style_bg("StyleBoxTexture_btn_disabled", panel_bg)
    compact_disabled_bg = theme.style_bg("StyleBoxFlat_compact_disabled")
    add_body("Button.font_disabled / gray", "Button", "font_disabled_color", disabled_bg)
    add_body("ChipButton.font_disabled / gray", "ChipButton", "font_disabled_color", disabled_bg)
    add_body("DangerButton.font_disabled / gray", "DangerButton", "font_disabled_color", disabled_bg)
    add_body("CompactButton.font_disabled / compact",
             "Button", "font_disabled_color", compact_disabled_bg)

    # Outlined semantic labels: fill is separated by the ink stroke; the ink
    # stroke itself must clear the card background.
    for type_name in (
        "SectionTitle",
        "GoldLabel",
        "LabelBodyGold",
        "LabelCaptionGold",
        "LabelDenseGold",
        "LabelHeadingGold",
        "LabelBodySuccess",
        "LabelCaptionSuccess",
        "LabelDenseSuccess",
        "LabelHeadingSuccess",
        "LabelBodyDanger",
        "LabelCaptionDanger",
        "LabelDenseDanger",
        "LabelHeadingDanger",
        "LabelBodyInfo",
        "LabelCaptionInfo",
        "LabelDenseInfo",
        "LabelHeadingInfo",
        "RarityRareLabel",
        "RarityLegendaryLabel",
    ):
        add_outlined(type_name, panel_bg)

    failed = 0
    print(f"theme={THEME.relative_to(ROOT)} samples={len(checks)}")
    for name, fg, bg, threshold in checks:
        ratio = contrast(fg, bg)
        ok = ratio + 1e-9 >= threshold
        if not ok:
            failed += 1
        print(
            f"{'PASS' if ok else 'FAIL'} {ratio:5.2f} >= {threshold:.2f}  {name}"
            f"  fg={tuple(round(c * 255) for c in fg)} bg={tuple(round(c * 255) for c in bg)}"
        )

    if failed:
        print(f"contrast: FAIL ({failed}/{len(checks)} pairs below threshold)")
        return 1
    minimum = min(contrast(fg, bg) for _, fg, bg, _ in checks)
    body_min = min(
        contrast(fg, bg) for _, fg, bg, threshold in checks if threshold >= BODY_MIN
    )
    print(
        f"contrast: PASS checks={len(checks)} min={minimum:.2f} "
        f"min_body={body_min:.2f}"
    )
    return 0


if __name__ == "__main__":
    sys.exit(main())
