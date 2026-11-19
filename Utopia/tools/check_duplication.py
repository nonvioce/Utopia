#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""重复率棘轮门禁(代码质量守则 §5):全仓重复行占比只许变小,不许变大。

用法:
    python -I tools/check_duplication.py                    # CI 用:超过基线 = 非 0 退出(只读)
    python -I tools/check_duplication.py --write-baseline   # 给存量建档(需输入 yes 确认,--force 跳过)
    python -I tools/check_duplication.py --selftest         # 脚本自检
    python -I tools/check_duplication.py --threshold 0.03   # 目标阈值(默认 3%)
    python -I tools/check_duplication.py --strict-threshold # 阈值也直接判红(见下)

口径(必须与 文档/代码质量守则.md §5 一起读):
    守则原文是「改动行重复率 ≤3%」。仓库目前没有 diff 级重复检测基础设施,
    本脚本落地的是**全仓代理指标**:受扫描文件里被 8 行窗口判为重复的有效行 /
    总有效行。它不等于「本次改动行」的重复率,数值天然偏大(首次建档高于 3%),
    因此默认按棘轮判定:只允许 ≤ 基线,基线只降不涨。存量降到 3% 以下后,
    3% 目标自然成为上限。--strict-threshold 可立即按 3% 判红
    (存量未达标时会导致 CI 常红,仅用于收尾阶段)。diff 级检测留待 Task 9。
    输出会把重复行拆成「头部脚手架(using/namespace/花括号/partial 声明)」与
    「其他(逻辑等)」:脚手架计入分子(口径不变),但治理方式是合并 using/收敛
    partial 头,不是抽函数;当前存量里脚手架约占 64%,不能读成「4% 逻辑复制」。

    门禁同时看分子与占比(防稀释):基线存 dup_lines / total / ratio / windows。
    只比 ratio 时,新增大量不重复的代码会把占比摊薄,等于凭空给重复行发预算;
    因此 dup_lines ≤ 基线 dup_lines **且** ratio ≤ 基线 ratio,任一超出即判红。
    缺少 dup_lines 的旧基线视为不可比(exit 2),与缺少 windows 同规格。

扫描根:固定在仓库根(Utopia/,由本脚本所在目录的上一级推导),与当前工作目录无关;
    从任何子目录运行都扫全仓,不会拿局部扫描去比全仓基线。

算法(固定、可复现):
    1. 逐行规范化:去首尾空白、内部连续空白合并为单个空格;丢弃空行、
       `//`(含 `///`) 注释行,以及 `#` 开头的行(GDScript 的 `#` 注释;
       C# 的 `#if` / `#region` / `#pragma` 预处理行也按同一口径一并丢弃 ——
       它们不是注释,只是不参与比较,见守则 §5)。
    2. 同一文件内以 8 行(规范化后)为窗口滚动,窗口文本的 sha1 作为键;
       窗口不跨文件(避免把相邻文件的无关行拼成假重复),但哈希跨文件比较,
       所以跨文件复制同样能被发现。
    3. 同一哈希出现 ≥2 次 -> 该哈希对应窗口内所有行标记为重复行。
    4. 占比 = 重复行数 / 有效行总数。
    不使用「最长公共子串」/模糊匹配:结果会随文件顺序漂移,无法做棘轮。
"""
import argparse
import datetime
import hashlib
import json
import math
import os
import re
import sys
import tempfile

WINDOW = 8
DEFAULT_THRESHOLD = 0.03
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))  # 仓库根 = tools/ 的上一级
ROOTS = ("src", "tests", "tools")
EXTS = (".cs", ".gd")
SKIP_DIRS = {"obj", "bin", ".godot", "legacy", ".git", "node_modules", "artifacts", "DataEditor"}  # E-03:编辑器不并入主 CI
COMMENT_PREFIXES = ("//", "#")
WHITESPACE = re.compile(r"\s+")
BASELINE = os.path.join(ROOT, "tools", "duplication_baseline.json")
EPS = 1e-12
SCAFFOLD_KINDS = ("using", "namespace", "braces", "decl")
KIND_LABELS = {"using": "using", "namespace": "namespace", "braces": "花括号",
               "decl": "partial 声明/特性", "other": "其他(逻辑等)"}


# ---------------------------------------------------------------- 实现


def normalize(line):
    """去首尾空白、合并内部连续空白;空行/纯注释行返回 None(不计入有效行)。"""
    text = WHITESPACE.sub(" ", line.strip())
    if not text or text.startswith(COMMENT_PREFIXES):
        return None
    return text


def _display_path(full):
    """一律输出相对仓库根的路径,与 cwd 无关;跨盘符(自检临时目录)退回绝对路径。"""
    try:
        return os.path.relpath(full, ROOT).replace(os.sep, "/")
    except ValueError:
        return full.replace(os.sep, "/")


def iter_files(roots=ROOTS):
    """roots 相对仓库根解析;产出绝对路径,与当前工作目录无关。"""
    for name in roots:
        root = name if os.path.isabs(name) else os.path.join(ROOT, name)
        for dirpath, dirnames, filenames in os.walk(root):
            dirnames[:] = sorted(d for d in dirnames if d not in SKIP_DIRS)
            for fname in sorted(filenames):
                if os.path.splitext(fname)[1] in EXTS:
                    yield os.path.abspath(os.path.join(dirpath, fname))


def read_normalized(path):
    """-> [(原始行号, 规范化文本)];空行与纯注释行已剔除,行号保留原始值。"""
    rows = []
    with open(path, "r", encoding="utf-8", errors="replace") as f:
        for no, raw in enumerate(f, 1):
            text = normalize(raw)
            if text:
                rows.append((no, text))
    return rows


def scan(roots=ROOTS):
    """扫全部受检文件,返回统计。窗口只在文件内滚动,哈希跨文件比较。"""
    files = []
    total = 0
    for path in iter_files(roots):
        rows = read_normalized(path)
        if not rows:
            continue
        files.append((_display_path(path), rows))
        total += len(rows)

    windows = {}
    for fi, (_, rows) in enumerate(files):
        texts = [text for _, text in rows]
        for start in range(len(texts) - WINDOW + 1):
            key = hashlib.sha1("\n".join(texts[start:start + WINDOW]).encode("utf-8")).hexdigest()
            windows.setdefault(key, []).append((fi, start))

    duplicated = {}
    repeated = 0
    for occurrences in windows.values():
        if len(occurrences) < 2:
            continue
        repeated += 1
        for fi, start in occurrences:
            duplicated.setdefault(fi, set()).update(range(start, start + WINDOW))

    dup_lines = sum(len(marks) for marks in duplicated.values())
    return {
        "files": files,
        "total": total,
        "windows": len(windows),
        "repeated": repeated,
        "duplicated": duplicated,
        "dup_lines": dup_lines,
        "ratio": (dup_lines / total) if total else 0.0,
    }


def blocks(stats):
    """重复行按文件合并成最大连续段;first/last 是原始行号,key 用于识别同一段文本。"""
    found = []
    for fi, (path, rows) in enumerate(stats["files"]):
        marks = sorted(stats["duplicated"].get(fi, ()))
        if not marks:
            continue
        begin = marks[0]
        for pos in range(1, len(marks) + 1):
            if pos < len(marks) and marks[pos] == marks[pos - 1] + 1:
                continue
            last = marks[pos - 1]
            text = "\n".join(rows[i][1] for i in range(begin, last + 1))
            found.append({
                "path": path,
                "first": rows[begin][0],
                "last": rows[last][0],
                "size": last - begin + 1,
                "key": hashlib.sha1(text.encode("utf-8")).hexdigest(),
            })
            if pos < len(marks):
                begin = marks[pos]
    found.sort(key=lambda b: (-b["size"], b["path"], b["first"]))
    return found


def classify(text):
    """重复行归类:头部脚手架(using/namespace/整行花括号/partial 声明与特性) 或 其他。"""
    if text.startswith("using "):
        return "using"
    if text.startswith("namespace "):
        return "namespace"
    if text in ("{", "}", "};"):
        return "braces"
    if text.startswith("[") or "partial class" in text:
        return "decl"
    return "other"


def breakdown(stats):
    """重复行按类别计数(每行只算一次),用于解释占比里有多少是头部脚手架。"""
    counts = {kind: 0 for kind in ("using", "namespace", "braces", "decl", "other")}
    for fi, marks in stats["duplicated"].items():
        rows = stats["files"][fi][1]
        for idx in marks:
            counts[classify(rows[idx][1])] += 1
    return counts


def print_breakdown(stats):
    """占比的构成。脚手架计入分子(口径不变),但治理方式与逻辑重复不同。"""
    if not stats["dup_lines"]:
        return
    counts = breakdown(stats)
    scaffold = sum(counts[kind] for kind in SCAFFOLD_KINDS)
    other = counts["other"]
    parts = " / ".join("%s %d" % (KIND_LABELS[kind], counts[kind])
                       for kind in SCAFFOLD_KINDS)
    print("  重复行构成: 头部脚手架 %d 行(%.1f%%):%s"
          % (scaffold, scaffold * 100.0 / stats["dup_lines"], parts))
    print("              其他(逻辑等) %d 行(%.1f%%),占总有效行 %.2f%%"
          % (other, other * 100.0 / stats["dup_lines"],
             other * 100.0 / stats["total"]))


def top_groups(runs, limit=5):
    """把文本相同的重复段归为一组(同一份复制粘贴的多处)。"""
    buckets = {}
    for run in runs:
        buckets.setdefault(run["key"], []).append(run)
    ordered = sorted(buckets.values(),
                     key=lambda g: (-g[0]["size"], g[0]["path"], g[0]["first"]))
    return ordered[:limit]


def print_top(stats, limit=5):
    runs = blocks(stats)
    if not runs:
        return
    print("重复块(按行数,Top %d):" % limit)
    for rank, group in enumerate(top_groups(runs, limit), 1):
        head = group[0]
        print("  %d) %d 行 x%d  %s:%d-%d"
              % (rank, head["size"], len(group), head["path"], head["first"], head["last"]))
        for other in group[1:4]:
            print("       = %s:%d-%d" % (other["path"], other["first"], other["last"]))
        if len(group) > 4:
            print("       ... 另 %d 处" % (len(group) - 4))


def load_baseline(path=BASELINE):
    """读基线;不存在返回 {};损坏/窗口不一致返回 None(调用方 exit 2)。"""
    if not os.path.exists(path):
        return {}
    try:
        with open(path, "r", encoding="utf-8") as f:
            data = json.load(f)
    except (ValueError, OSError) as exc:
        print("基线文件损坏: %s (%s)" % (path, exc))
        return None
    if not isinstance(data, dict) or "ratio" not in data:
        print("基线文件损坏: %s (缺少 ratio)" % path)
        return None
    if "dup_lines" not in data:
        print("基线文件损坏: %s (缺少 dup_lines,无法确认分子口径)" % path)
        return None
    if "windows" not in data:
        print("基线文件损坏: %s (缺少 windows,无法确认窗口口径)" % path)
        return None
    try:
        windows = int(data["windows"])
    except (TypeError, ValueError):
        windows = -1
    if windows != WINDOW:
        print("基线窗口大小 %s 与本脚本 WINDOW=%d 不一致,拒绝比较。"
              % (data["windows"], WINDOW))
        return None
    try:
        ratio = float(data["ratio"])
        dup_lines = int(data["dup_lines"])
    except (TypeError, ValueError, OverflowError):
        print("基线文件损坏: %s (ratio/dup_lines 非数值)" % path)
        return None
    if not math.isfinite(ratio) or not (0.0 <= ratio <= 1.0) or dup_lines < 0:
        print("基线文件损坏: %s (ratio/dup_lines 超出取值范围)" % path)
        return None
    return data


def stats_error(stats):
    """扫描结果异常(一个文件都没扫到)时返回错误文本,拒绝静默通过。"""
    if stats["total"] == 0:
        return ("扫描不到 .cs/.gd 文件(ROOT=%s, ROOTS=%s),拒绝静默通过"
                % (ROOT, ROOTS))
    return None


def baseline_error(baseline):
    """基线缺失/不可用时返回错误文本;CI 路径不允许拿 0% 当基线。"""
    if not baseline or "ratio" not in baseline:
        return "缺少基线: 先运行 python -I tools/check_duplication.py --write-baseline(需确认)"
    return None


def gate(stats, baseline, threshold, strict_threshold=False):
    """返回 (problems, notes)。默认棘轮:分子(dup_lines)与占比都不许涨;阈值仅提示,除非 --strict-threshold。"""
    base_ratio = float(baseline.get("ratio", 0.0))
    base_dup = int(baseline.get("dup_lines", 0))
    ratio = float(stats["ratio"])
    dup_lines = int(stats["dup_lines"])
    problems = []
    notes = []
    if dup_lines > base_dup:
        problems.append("重复行 %d > 基线 %d 行(分子只许变小):新增唯一代码不得稀释占比"
                        % (dup_lines, base_dup))
    if ratio > base_ratio + EPS:
        problems.append("重复率 %.2f%% > 基线 %.2f%%(存量只许变小)"
                        % (ratio * 100, base_ratio * 100))
    if strict_threshold and ratio > threshold + EPS:
        problems.append("重复率 %.2f%% > 目标阈值 %.2f%%(--strict-threshold)"
                        % (ratio * 100, threshold * 100))
    if base_ratio > threshold + EPS:
        notes.append("存量 %.2f%% 高于守则目标 %.2f%%:本门禁对全仓代理指标做棘轮,"
                     "目标在存量降到该线以下后自动成为上限;--strict-threshold 可立即按目标判红。"
                     % (base_ratio * 100, threshold * 100))
    return problems, notes


def write_baseline(stats, force, threshold):
    old = load_baseline()
    if old is None:
        print("拒绝覆盖损坏/不可比的基线文件;请先修复或删除它。")
        return 2
    ratio = stats["ratio"]
    dup_lines = stats["dup_lines"]
    base_ratio = float(old.get("ratio", 0.0))
    base_dup = int(old.get("dup_lines", 0))
    print("当前: 总有效行 %d / 重复行 %d / 占比 %.2f%%(既有基线:重复行 %d / 占比 %.2f%%)"
          % (stats["total"], dup_lines, ratio * 100, base_dup, base_ratio * 100))
    print_breakdown(stats)
    print_top(stats)
    rose = []
    if dup_lines > base_dup:
        rose.append("重复行 %d > 旧基线 %d 行" % (dup_lines, base_dup))
    if ratio > base_ratio + EPS:
        rose.append("占比 %.2f%% > 旧基线 %.2f%%" % (ratio * 100, base_ratio * 100))
    if old and rose:
        print("!! 基线只降不涨:%s。" % ";".join(rose))
        if not force:
            print("拒绝写入:先消除新增重复;确属窗口/口径调整需 --write-baseline --force。")
            return 1
    if not old:
        print("!! 注意:这是首次建档,之后只允许保持或变小。")
    if ratio > threshold + EPS:
        print("提示:当前 %.2f%% 高于守则目标 %.2f%%(全仓代理口径,见 文档/代码质量守则.md §5)。"
              % (ratio * 100, threshold * 100))
    if not force:
        try:
            answer = input("确认写入 %s 吗?输入 yes 确认:" % BASELINE)
        except EOFError:
            answer = ""
        if answer.strip().lower() != "yes":
            print("已取消,未写入基线。")
            return 1
    data = {"dup_lines": dup_lines, "total": stats["total"], "ratio": ratio,
            "windows": WINDOW, "at": datetime.date.today().isoformat()}
    with open(BASELINE, "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, indent=2, sort_keys=True)
        f.write("\n")
    print("baseline: 重复行 %d / 总有效行 %d / 占比 %.2f%% -> %s"
          % (dup_lines, stats["total"], ratio * 100, BASELINE))
    return 0


# ---------------------------------------------------------------- selftest

_BLOCK = ["var value%02d = compute(%d);" % (i, i) for i in range(WINDOW)]


def _write_tree(root, mapping):
    for rel, lines in mapping.items():
        path = os.path.join(root, rel)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "w", encoding="utf-8") as f:
            f.write("\n".join(lines) + "\n")


def selftest():
    results = []

    def check(name, cond, extra=""):
        results.append(bool(cond))
        print("selftest [%s] %s%s" % (name, "OK" if cond else "FAIL", extra))

    with tempfile.TemporaryDirectory() as tmp:
        case = os.path.join(tmp, "clean")
        _write_tree(case, {
            "src/A.cs": ["// a"] + ["int a%d = %d;" % (i, i) for i in range(20)],
            "tests/B.cs": ["// b"] + ["int b%d = %d;" % (i, i) for i in range(20)],
        })
        stats = scan([case])
        check("无重复 -> 0%", stats["ratio"] == 0.0 and stats["dup_lines"] == 0
              and stats["total"] == 40, "(total=%d, ratio=%.4f)"
              % (stats["total"], stats["ratio"]))

        case = os.path.join(tmp, "eight")
        _write_tree(case, {
            "src/A.cs": ["// a"] + ["pre_a%d" % i for i in range(3)] + _BLOCK + ["post_a"],
            "src/C.cs": ["// c"] + ["pre_c%d" % i for i in range(2)] + _BLOCK
                        + ["post_c", "tail_c"],
        })
        stats = scan([case])
        check("8 行复制两次 -> 报出 16 行", stats["dup_lines"] == 16 and bool(blocks(stats)),
              "(dup=%d, ratio=%.3f)" % (stats["dup_lines"], stats["ratio"]))
        counts = breakdown(stats)
        check("重复行构成分类覆盖全部重复行 -> 逻辑类 16",
              sum(counts.values()) == stats["dup_lines"] == 16
              and counts["other"] == 16, "(%s)" % counts)

        seven = _BLOCK[:WINDOW - 1]
        case = os.path.join(tmp, "seven")
        _write_tree(case, {
            "src/A.cs": ["pre_a%d" % i for i in range(3)] + seven
                        + ["post_a%d" % i for i in range(2)],
            "src/C.cs": ["pre_c%d" % i for i in range(3)] + seven
                        + ["post_c%d" % i for i in range(2)],
        })
        stats = scan([case])
        check("7 行复制 -> 不报出", stats["ratio"] == 0.0 and stats["dup_lines"] == 0,
              "(dup=%d, ratio=%.4f)" % (stats["dup_lines"], stats["ratio"]))

        case = os.path.join(tmp, "normalized")
        variant = ["\t" + line.replace(" = ", "  =   ") for line in _BLOCK]
        _write_tree(case, {
            "src/A.cs": ["// a"] + ["    " + line for line in _BLOCK] + ["post_a"],
            "src/C.cs": ["# c", "", "// c"] + variant + ["post_c"],
        })
        stats = scan([case])
        check("规范化(缩进/空白/注释)后仍判重复", stats["dup_lines"] == 16,
              "(dup=%d)" % stats["dup_lines"])

    base = {"dup_lines": 100, "total": 2000, "ratio": 0.05,
            "windows": WINDOW, "at": "2026-01-01"}
    probs_same, _ = gate({"dup_lines": 100, "total": 2000, "ratio": 0.05},
                         base, DEFAULT_THRESHOLD)
    check("等于基线 -> 通过", not probs_same, "(problems=%d)" % len(probs_same))
    # 只比 ratio 时这一例会溜过去:分子翻倍,但分母也翻倍,占比仍是 5%。
    probs_diluted, _ = gate({"dup_lines": 200, "total": 4000, "ratio": 0.05},
                            base, DEFAULT_THRESHOLD)
    check("占比相同但分子变大 -> 判红(防稀释)", bool(probs_diluted),
          "(problems=%d)" % len(probs_diluted))
    probs_grown, _ = gate({"dup_lines": 100, "total": 4000, "ratio": 0.025},
                          base, DEFAULT_THRESHOLD)
    check("分子不变、分母变大(新增唯一代码) -> 通过", not probs_grown,
          "(problems=%d)" % len(probs_grown))
    probs_more, _ = gate({"dup_lines": 101, "total": 2000, "ratio": 0.0505},
                         base, DEFAULT_THRESHOLD)
    check("高于基线 -> 判红", bool(probs_more))
    probs_strict, _ = gate({"dup_lines": 100, "total": 2000, "ratio": 0.05},
                           base, DEFAULT_THRESHOLD, strict_threshold=True)
    check("--strict-threshold:高于 3% 目标 -> 判红", bool(probs_strict))
    low = {"dup_lines": 40, "total": 2000, "ratio": 0.02,
           "windows": WINDOW, "at": "2026-01-01"}
    probs_low, _ = gate({"dup_lines": 40, "total": 2000, "ratio": 0.02},
                        low, DEFAULT_THRESHOLD)
    check("基线已低于目标 -> 按基线通过", not probs_low)

    with tempfile.TemporaryDirectory() as empty_dir:
        check("扫不到文件 -> 拒绝静默通过", bool(stats_error(scan([empty_dir]))))
    check("缺少基线 -> 拒绝静默通过", bool(baseline_error({})))
    check("基线可用 -> 无错误", baseline_error(low) is None)

    handle, path = tempfile.mkstemp(suffix=".json", text=True)
    try:
        with os.fdopen(handle, "w", encoding="utf-8") as f:
            f.write('{"ratio": 0.01, "windows": %d, "at": "2026-01-01"}' % WINDOW)
        check("基线缺 dup_lines 键 -> 拒绝比较(exit 2)", load_baseline(path) is None)
    finally:
        os.unlink(path)

    handle, path = tempfile.mkstemp(suffix=".json", text=True)
    try:
        with os.fdopen(handle, "w", encoding="utf-8") as f:
            f.write('{"dup_lines": 1, "total": 100, "ratio": 0.01, "at": "2026-01-01"}')
        check("基线缺 windows 键 -> 拒绝比较(exit 2)", load_baseline(path) is None)
    finally:
        os.unlink(path)

    if all(results):
        print("selftest OK (%d 项)" % len(results))
        return 0
    print("selftest FAIL (%d/%d 项失败)" % (results.count(False), len(results)))
    return 1


def main(argv=None):
    argv = sys.argv[1:] if argv is None else argv
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(errors="replace")
    parser = argparse.ArgumentParser(description="重复率棘轮门禁(全仓代理指标,存量只许变小)")
    parser.add_argument("--write-baseline", action="store_true", help="给存量重复率建档(需确认)")
    parser.add_argument("--force", action="store_true", help="跳过确认/允许抬升基线(危险)")
    parser.add_argument("--selftest", action="store_true", help="脚本自检")
    parser.add_argument("--threshold", type=float, default=DEFAULT_THRESHOLD,
                        help="守则目标阈值,默认 0.03(3%%)")
    parser.add_argument("--strict-threshold", action="store_true",
                        help="阈值也直接判红(默认仅提示)")
    args = parser.parse_args(argv)

    if args.selftest:
        return selftest()
    if args.force and not args.write_baseline:
        print("--force 只能与 --write-baseline 一起用")
        return 2
    if not 0.0 < args.threshold <= 1.0:
        print("--threshold 必须在 (0, 1] 内")
        return 2

    stats = scan()
    error = stats_error(stats)
    if error:
        print("FAIL(扫描异常): %s" % error)
        return 2
    if args.write_baseline:
        return write_baseline(stats, args.force, args.threshold)

    baseline = load_baseline()
    if baseline is None:
        return 2
    error = baseline_error(baseline)
    if error:
        print("FAIL: %s" % error)
        return 2
    base = float(baseline.get("ratio", 0.0))
    base_dup = int(baseline.get("dup_lines", 0))
    problems, notes = gate(stats, baseline, args.threshold, args.strict_threshold)

    print("duplication: 总有效行 %d / 重复行 %d / 占比 %.2f%%"
          "(基线 %d 行 / %.2f%%, 目标 %.2f%%)"
          % (stats["total"], stats["dup_lines"], stats["ratio"] * 100,
             base_dup, base * 100, args.threshold * 100))
    print("  扫描 %d 文件 / %d 个窗口,其中 %d 个窗口重复"
          % (len(stats["files"]), stats["windows"], stats["repeated"]))
    print_breakdown(stats)
    print_top(stats)
    for note in notes:
        print("提示:", note)

    if problems:
        print("FAIL: 重复率门禁未通过(存量只许变小):")
        for problem in problems:
            print("  -", problem)
        print("修复:重复行(含头部脚手架)或占比上升 —— 门禁同时比分子与占比,"
              "新增唯一代码不能把重复行「摊薄」过去。先看上面的构成:"
              "逻辑重复抽函数/复用实现;头部重复合并 using、收敛 partial 头"
              "(合法的 partial 拆分会复制文件头,应共用同一份头)。"
              "确属口径调整可用 --write-baseline 收紧(不得抬高基线)。")
        return 1

    reduced = base - stats["ratio"]
    if reduced > 0:
        print("存量比基线低 %.2f 个百分点,可用 --write-baseline 收紧棘轮。"
              % (reduced * 100))
    print("duplication OK")
    return 0


if __name__ == "__main__":
    sys.exit(main())
