#!/usr/bin/env python3
"""Check that every --demo case has a CI screenshot capture, and vice versa.

The screenshots job is the only place with a real display, so this script keeps the
demo dispatcher and the capture list from drifting apart.
"""

from __future__ import annotations

import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DEMO_SOURCE = ROOT / "game" / "scripts" / "App" / "Main.Demo.cs"
WORKFLOW = ROOT / ".github" / "workflows" / "ci.yml"

# A capture name can differ from the demo value when the image name reads better.
CAPTURE_ALIASES = {"select": "selected"}


def demo_cases() -> set[str]:
    text = DEMO_SOURCE.read_text(encoding="utf-8")
    return set(re.findall(r'case "([a-z0-9-]+)":', text))


def captures() -> list[tuple[str, str | None]]:
    text = WORKFLOW.read_text(encoding="utf-8")
    result: list[tuple[str, str | None]] = []
    for line in text.splitlines():
        match = re.search(r"\bcapture\s+([a-z0-9-]+)(?:\s+(.*))?$", line)
        if not match:
            continue
        name = match.group(1)
        rest = match.group(2) or ""
        demo = re.search(r"--demo=([a-z0-9-]+)", rest)
        result.append((name, demo.group(1) if demo else None))
    return result


def named_in_distinct_gate() -> set[str]:
    text = WORKFLOW.read_text(encoding="utf-8")
    match = re.search(r"for name in ([^;]+); do", text)
    if not match:
        raise SystemExit("ci.yml: screenshot distinct gate loop not found")
    return set(match.group(1).split())


def main() -> int:
    demos = demo_cases()
    shots = captures()
    shot_demos = {demo: name for name, demo in shots if demo}
    gate = named_in_distinct_gate()

    problems: list[str] = []
    for demo in sorted(demos):
        expected = CAPTURE_ALIASES.get(demo, demo)
        actual = shot_demos.get(demo)
        if actual is None:
            problems.append(f"demo '{demo}' has no CI capture")
        elif actual != expected:
            problems.append(
                f"demo '{demo}' captured as '{actual}', expected '{expected}'"
            )
    for name, demo in shots:
        if demo is None and name != "main":
            problems.append(f"capture '{name}' has no --demo and is not main")
        if name not in gate:
            problems.append(f"capture '{name}' missing from distinct gate loop")

    expected_shots = {"main"} | {name for name, _ in shots}
    missing_from_gate = expected_shots - gate
    extra_in_gate = gate - expected_shots
    for name in sorted(missing_from_gate):
        problems.append(f"distinct gate is missing '{name}'")
    for name in sorted(extra_in_gate):
        problems.append(f"distinct gate lists unknown capture '{name}'")

    if problems:
        print("demo coverage: FAIL")
        for problem in problems:
            print(" -", problem)
        return 1

    print(
        "demo coverage: PASS "
        f"demos={len(demos)} captures={len(shots)} gate={len(gate)}"
    )
    return 0


if __name__ == "__main__":
    sys.exit(main())
