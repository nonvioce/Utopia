#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""尺寸门禁(代码质量守则 §2):文件与函数只许变小,不许变大。

用法:
    python -I tools/check_size.py                 # CI 用:超上限或比基线更长 = 非 0 退出
    python -I tools/check_size.py --write-baseline  # 仅用于给存量超标代码建档(拆小后重跑即可清掉)
    python -I tools/check_size.py --selftest      # 脚本自检

规则:新文件 .cs ≤800 / .gd ≤500;单函数 ≤80 行。存量超标文件记在
tools/size_baseline.json(棘轮),只允许保持或变小。
"""
import json
import os
import re
import sys
import tempfile

CAPS = {".cs": 800, ".gd": 500}
FUNC_CAP = 80
BASELINE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "size_baseline.json")
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ROOTS = tuple(os.path.join(ROOT, d) for d in ("src", "tests", "tools"))
SKIP_DIRS = {"obj", "bin", ".godot", "legacy", ".git", "node_modules", "artifacts", "DataEditor"}  # E-03:编辑器不并入主 CI

CS_DECL = re.compile(
    r"^\s*(?:\[[^\]]*\]\s*)*"
    r"(?:(?:public|private|protected|internal|static|virtual|override|sealed|abstract|async|unsafe|extern|partial|new)\s+)*"
    r"(?:[\w<>\[\],\?\.]+\s+)?[A-Za-z_]\w*\s*(?:<[^>]*>)?\s*\("
)
GD_FUNC = re.compile(r"^(\s*)func\s+([A-Za-z_]\w*)")
STRING_RE = re.compile(r'"(?:\\.|[^"\\])*"' r"|'(?:\\.|[^'\\])*'")


def iter_files():
    for root in ROOTS:
        for dirpath, dirnames, filenames in os.walk(root):
            dirnames[:] = sorted(d for d in dirnames if d not in SKIP_DIRS)
            for name in sorted(filenames):
                ext = os.path.splitext(name)[1]
                if ext in CAPS:
                    yield os.path.join(dirpath, name).replace(os.sep, "/"), ext


def read_lines(path):
    with open(path, "r", encoding="utf-8", errors="replace") as f:
        return [ln.rstrip("\n") for ln in f]


def strip_code(line):
    return STRING_RE.sub('""', line.split("//")[0])


def gd_functions(lines):
    """GDScript:按缩进判定函数体结束。"""
    found = []
    for i, line in enumerate(lines):
        m = GD_FUNC.match(line)
        if not m:
            continue
        indent = len(m.group(1).expandtabs(4))
        end = i
        for j in range(i + 1, len(lines)):
            s = lines[j]
            if not s.strip():
                continue
            if len(s) - len(s.lstrip()) <= indent:
                break
            end = j
        found.append((m.group(2), i + 1, end - i + 1))
    return found


def cs_name(line):
    """取第一个 '(' 之前的最后一个标识符(泛型/返回类型都剥掉)。"""
    head = line.split("(", 1)[0].split("<", 1)[0]
    tokens = re.findall(r"[A-Za-z_]\w*", head)
    return tokens[-1] if tokens else "?"


def cs_functions(lines):
    """C#:从声明行起做大括号配平(粗略,字符串已屏蔽)。"""
    found = []
    for i, line in enumerate(lines):
        if not CS_DECL.match(line):
            continue
        code = strip_code(line)
        if code.rstrip().endswith(";") or "=>" in code:
            continue  # 抽象/接口声明或表达式体,长度无关
        depth = 0
        started = False
        end = i
        for j in range(i, len(lines)):
            code = strip_code(lines[j])
            depth += code.count("{") - code.count("}")
            if "{" in code:
                started = True
            if started and depth <= 0:
                end = j
                break
            end = j
        if not started:
            continue
        name = cs_name(line)
        if name in {"if", "for", "foreach", "while", "switch", "using", "lock",
                    "catch", "return", "new", "do", "else", "case"}:
            continue
        found.append((name, i + 1, end - i + 1))
    return found


def functions_of(path, ext, lines):
    return gd_functions(lines) if ext == ".gd" else cs_functions(lines)


def load_baseline():
    if not os.path.exists(BASELINE):
        return {}
    with open(BASELINE, "r", encoding="utf-8") as f:
        return json.load(f)


def scan():
    files = []
    funcs = []
    for path, ext in iter_files():
        lines = read_lines(path)
        # 基线键统一用仓库相对路径:换机器/checkout 后仍能命中
        key = os.path.relpath(path, ROOT).replace(os.sep, "/")
        files.append((key, len(lines), CAPS[ext]))
        for name, line, size in functions_of(path, ext, lines):
            funcs.append((f"{key}::{name}", line, size))
    return files, funcs


def report(files, funcs, baseline):
    problems = []
    base_files = baseline.get("files", {})
    base_funcs = baseline.get("functions", {})

    for path, size, cap in files:
        limit = base_files.get(path, cap)
        if size > limit:
            kind = "超过基线" if path in base_files else f"超过上限 {cap}"
            problems.append(f"文件 {kind}: {path} = {size} 行 (允许 {limit})")

    for key, line, size in funcs:
        limit = base_funcs.get(key, FUNC_CAP)
        if size > limit:
            kind = "超过基线" if key in base_funcs else f"超过上限 {FUNC_CAP}"
            problems.append(f"函数 {kind}: {key}:{line} = {size} 行 (允许 {limit})")

    return problems


def write_baseline(files, funcs):
    data = {
        "files": {p: s for p, s, cap in files if s > cap},
        "functions": {k: s for k, line, s in funcs if s > FUNC_CAP},
    }
    with open(BASELINE, "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, indent=2, sort_keys=True)
        f.write("\n")
    print(f"baseline: {len(data['files'])} 个超标文件, {len(data['functions'])} 个超长函数 -> {BASELINE}")


def selftest():
    with tempfile.TemporaryDirectory() as tmp:
        cs = os.path.join(tmp, "big.cs")
        with open(cs, "w", encoding="utf-8") as f:
            f.write("public class A\n{\n")
            f.write("    public void Long()\n    {\n")
            f.write("".join(f"        x = {i};\n" for i in range(100)))
            f.write("    }\n}\n")
        gd = os.path.join(tmp, "big.gd")
        with open(gd, "w", encoding="utf-8") as f:
            f.write("func long() -> void:\n" + "".join(f"\tprint({i})\n" for i in range(100)))
        cs_funcs = cs_functions(read_lines(cs))
        gd_funcs = gd_functions(read_lines(gd))
        ok = (len(cs_funcs) == 1 and cs_funcs[0][2] > FUNC_CAP
              and len(gd_funcs) == 1 and gd_funcs[0][2] > FUNC_CAP)
        print("selftest:", "OK" if ok else "FAIL", cs_funcs, gd_funcs)
        return 0 if ok else 1


def main():
    if "--selftest" in sys.argv:
        return selftest()

    files, funcs = scan()
    if "--write-baseline" in sys.argv:
        write_baseline(files, funcs)
        return 0

    problems = report(files, funcs, load_baseline())
    oversized = [p for p, s, cap in files if s > cap]
    print(f"size: {len(files)} 文件 / {len(funcs)} 函数, 存量超标 {len(oversized)} 文件")

    if problems:
        print(f"FAIL: {len(problems)} 处超限(新代码必须拆;存量只许变小)")
        for p in problems[:40]:
            print("  -", p)
        if len(problems) > 40:
            print(f"  ... 其余 {len(problems) - 40} 处省略")
        print("修复:拆文件/拆函数;确属存量可用 --write-baseline 建档(不得用于新代码)")
        return 1
    print("size OK")
    return 0


if __name__ == "__main__":
    sys.exit(main())
