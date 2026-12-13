#!/usr/bin/env python3
"""Assert UI textures are imported for pixel art.

Checks:
  - project.godot default canvas texture filter is Nearest (0);
  - every game/assets/ui/**/*.import disables mipmaps and compression.

Usage:
    python3 -I tools/check_pixel_imports.py
"""
from __future__ import annotations

import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PROJECT = ROOT / "game" / "project.godot"
UI_ASSETS = ROOT / "game" / "assets" / "ui"


def main() -> int:
    errors: list[str] = []
    project = PROJECT.read_text(encoding="utf-8")
    if "textures/canvas_textures/default_texture_filter=0" not in project:
        errors.append("project.godot: default_texture_filter must be 0 (Nearest)")

    # 只查像素纹理；font.ttf.import 是 FontFile，没有 mipmap/compress 参数。
    imports = sorted(UI_ASSETS.rglob("*.png.import"))
    if not imports:
        errors.append("no .png.import files found under game/assets/ui")

    for path in imports:
        text = path.read_text(encoding="utf-8")
        rel = path.relative_to(ROOT)
        if "mipmaps/generate=false" not in text:
            errors.append(f"{rel}: mipmaps/generate must be false")
        if "compress/mode=0" not in text:
            errors.append(f"{rel}: compress/mode must be 0")

    print(f"pixel_imports: checked={len(imports)} errors={len(errors)}")
    for error in errors:
        print("  FAIL", error)
    return 1 if errors else 0


if __name__ == "__main__":
    raise SystemExit(main())
