#!/usr/bin/env python3
"""Assert every CommandError enum value has a player-facing Chinese message.

Parses enum names from src/Funfun.Sim.Abstractions/CommandError.cs and switch
arms of CommandError.<Name> from game/scripts/Sim/CommandErrorText.cs. Requires:
  * zero missing arms for every enum name except None;
  * no translated arm text contains the raw-code marker "错误码".
The `_ =>` fallback is intentionally allowed to mention the code (it must stay
for forward compatibility); only named enum arms are checked here.

Pure standard library; exit code 0 = PASS, 1 = FAIL.
"""

from __future__ import annotations

import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
ENUM_FILE = ROOT / "src" / "Funfun.Sim.Abstractions" / "CommandError.cs"
TEXT_FILE = ROOT / "game" / "scripts" / "Sim" / "CommandErrorText.cs"
FORBIDDEN = "错误码"


def enum_names(path: Path) -> list[str]:
    text = path.read_text(encoding="utf-8")
    match = re.search(r"public\s+enum\s+CommandError\s*\{(?P<body>.*?)\}", text, re.S)
    if not match:
        raise ValueError(f"CommandError enum not found in {path}")
    names: list[str] = []
    for line in match.group("body").splitlines():
        stripped = line.strip()
        if stripped.startswith("//") or stripped.startswith("///"):
            continue
        arm = re.match(r"([A-Za-z_][A-Za-z0-9_]*)\s*=\s*-?\d+", stripped)
        if arm:
            names.append(arm.group(1))
    return names


def switch_arms(path: Path) -> dict[str, str]:
    text = path.read_text(encoding="utf-8")
    pattern = re.compile(
        r"^\s*CommandError\.([A-Za-z_][A-Za-z0-9_]*)\s*=>", re.M
    )
    matches = list(pattern.finditer(text))
    arms: dict[str, str] = {}
    for index, match in enumerate(matches):
        start = match.end()
        end = matches[index + 1].start() if index + 1 < len(matches) else len(text)
        fallback = re.search(r"^\s*_\s*=>", text[start:end], re.M)
        if fallback:
            end = start + fallback.start()
        arms[match.group(1)] = text[start:end]
    return arms


def main() -> int:
    names = enum_names(ENUM_FILE)
    arms = switch_arms(TEXT_FILE)
    missing = [name for name in names if name != "None" and name not in arms]
    forbidden = [
        name for name, body in arms.items() if FORBIDDEN in body
    ]
    translated = sum(1 for name in names if name != "None" and name in arms)
    if missing or forbidden:
        if missing:
            print("error_text: missing arms: " + ", ".join(missing))
        if forbidden:
            print("error_text: forbidden raw code text in: " + ", ".join(forbidden))
        print(
            f"error_text: FAIL enum={len(names)} translated={translated} "
            f"missing={len(missing)} forbidden={len(forbidden)}"
        )
        return 1
    print(
        f"error_text: PASS enum={len(names)} translated={translated} missing=0"
    )
    return 0


if __name__ == "__main__":
    sys.exit(main())
