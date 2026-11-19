#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""警告棘轮门禁(代码质量守则 §2):构建告警只许变少,不许变多。

用法:
    python -I tools/check_warnings.py                      # CI 用:超过基线 = 非 0 退出(只读,不写文件)
    python -I tools/check_warnings.py --input <log>        # 解析已保存的构建输出(离线复核/自检)
    python -I tools/check_warnings.py --strict-locations    # 告警位置搬移也算失败(默认只提示)
    python -I tools/check_warnings.py --write-baseline      # 给存量告警建档(需输入 yes 确认,--force 跳过)
    python -I tools/check_warnings.py --selftest            # 脚本自检

规则:只统计 `path(line,col): warning ID: message` 形式(`error` 不计,路径可含括号);
同一诊断在 MSBuild 的两遍输出里会重复出现,按 (路径, 行, 列, 规则, 消息) 唯一化。
路径统一转 `/` 并去掉 `Utopia/` 前缀,保证两台设备/不同 `-v q` 前缀下结果一致。
退出码由总量与逐规则条数(基线既有形状)决定,`文件:规则` 位置默认只作提示;
解析结果必须与日志尾部 dotnet 自己打印的 `N 个警告` 对账,解析不到就拒绝静默通过。
存量记在 tools/warnings_baseline.json(棘轮),只允许保持或变小。
"""
import argparse
import collections
import json
import os
import re
import subprocess
import sys
import tempfile

BASELINE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "warnings_baseline.json")
PROJECT_ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BUILD_CMD = ["dotnet", "build", "Utopia.sln", "-v", "q", "--nologo", "--no-incremental"]

# 拆行:左边是 `path(line,col)`(路径可含括号),右边是 `ID: message [proj.csproj]`
WARN_TAIL = re.compile(r"^(?P<rule>[A-Za-z]+\d+): (?P<msg>.*)$")
WARN_POS = re.compile(r"^(?P<path>.*)\((?P<line>\d+),(?P<col>\d+)\)$")
PROJECT_SUFFIX = re.compile(r"\s+\[[^\[\]]*\.(?:csproj|vbproj|fsproj|proj)\]$", re.IGNORECASE)
# dotnet 自己的汇总行:`    20 个警告` / `20 Warning(s)`
SUMMARY_RES = (
    re.compile(r"(\d+)\s*个警告"),
    re.compile(r"(\d+)\s+Warning\(s\)", re.IGNORECASE),
)

Warning = collections.namedtuple("Warning", "path line col rule msg")


def normalize_path(path):
    """统一 `/` 并去掉 `Utopia/` 前缀(兼容绝对/相对路径)。"""
    path = path.strip().replace("\\", "/")
    low = path.lower()
    marker = "/utopia/"
    idx = low.rfind(marker)  # 取最后一段:兼容父目录也叫 utopia 的机器
    if idx >= 0:
        return path[idx + len(marker):]
    if low.startswith("utopia/"):
        return path[len("utopia/"):]
    if path.startswith("./"):
        return path[2:]
    return path


def parse_warnings(text):
    """构建日志文本 -> 唯一告警列表(按路径/行/列/规则/消息去重)。"""
    unique = {}
    for raw in text.splitlines():
        line = raw.rstrip()
        if ": warning " not in line:
            continue
        head, rest = line.split(": warning ", 1)  # 消息里再出现 ": warning " 不影响
        tail = WARN_TAIL.match(rest)
        if not tail:
            continue
        pos = WARN_POS.match(head)  # 贪婪回溯:路径里的 `(1)` 不会被误当位置
        if pos:
            line_no, col = int(pos.group("line")), int(pos.group("col"))
            path = pos.group("path")
        else:
            line_no, col, path = 0, 0, head  # 程序集级/`CSC : warning CS8032`
        msg = PROJECT_SUFFIX.sub("", tail.group("msg")).strip()
        warn = Warning(normalize_path(path), line_no, col, tail.group("rule"), msg)
        unique[warn] = None  # 同一诊断在两遍输出里重复出现,只算一次
    return sorted(unique)


def build_summary(text):
    """日志里 dotnet 自己打印的告警汇总(多行取最大;没有汇总行返回 None)。"""
    total = None
    for line in text.splitlines():
        for rx in SUMMARY_RES:
            match = rx.search(line)
            if match:
                value = int(match.group(1))
                total = value if total is None else max(total, value)
    return total


def summary_mismatch(warnings, summary):
    """解析结果与 dotnet 汇总对账,返回 (fatal, note)。fatal = 解析器整段失配。"""
    if summary is None:
        return True, "日志缺少 dotnet 告警汇总行(日志被截断或构建未完成)"
    if summary <= 0:
        return False, ""
    if not warnings:
        return True, "dotnet 报告 %d 条告警,本脚本解析到 0 条" % summary
    if summary > len(warnings):
        return True, ("dotnet 汇总 %d 条告警,本脚本只解析到 %d 条;"
                      "拒绝在解析不完整时放行/写基线" % (summary, len(warnings)))
    return False, ""


def summarize(warnings):
    by_rule = collections.Counter(w.rule for w in warnings)
    by_file_rule = collections.Counter("%s:%s" % (w.path, w.rule) for w in warnings)
    return {
        "total": len(warnings),
        "by_rule": {k: by_rule[k] for k in sorted(by_rule)},
        "by_file_rule": {k: by_file_rule[k] for k in sorted(by_file_rule)},
    }


def load_baseline(path=None):
    """读基线;不存在返回 {},损坏返回 None(调用方负责 exit 2)。"""
    path = path or BASELINE
    if not os.path.exists(path):
        return {}
    try:
        with open(path, "r", encoding="utf-8") as f:
            data = json.load(f)
    except (ValueError, OSError) as exc:
        print("基线文件损坏: %s (%s)" % (path, exc))
        return None
    if not isinstance(data, dict):
        print("基线文件损坏: %s (顶层不是 JSON 对象)" % path)
        return None
    return data


def read_log(path):
    with open(path, "rb") as f:
        return decode(f.read())


def decode(data):
    for enc in ("utf-8-sig", "gbk"):
        try:
            return data.decode(enc)
        except UnicodeDecodeError:
            continue
    return data.decode("utf-8", errors="replace")


def run_build():
    try:
        proc = subprocess.run(BUILD_CMD, cwd=PROJECT_ROOT,
                              stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    except OSError as exc:
        return "无法执行 %s: %s" % (" ".join(BUILD_CMD), exc), 127
    return decode(proc.stdout), proc.returncode


def diff_against(current, baseline):
    """返回超基线的描述列表(总量 + 逐规则);空 = 未超。"""
    base_total = int(baseline.get("total", 0))
    base_rules = baseline.get("by_rule") or {}
    problems = []

    if current["total"] > base_total:
        problems.append("总告警 %d 条 > 基线 %d 条(超出 %d)"
                        % (current["total"], base_total, current["total"] - base_total))

    for rule in sorted(set(current["by_rule"]) | set(base_rules)):
        cur = current["by_rule"].get(rule, 0)
        base = base_rules.get(rule, 0)
        if cur > base:
            problems.append("规则 %s: %d 条 > 基线 %d 条" % (rule, cur, base))

    return problems


def detail_overflow(warnings, baseline):
    """基线里没有/搬移的告警位置(文件:行:列:规则,同位置去重)。纯提示,不影响退出码。"""
    if "by_file_rule" not in baseline:
        return []  # 老基线没有该维度 -> 跳过,避免全量误报
    base_file_rules = baseline.get("by_file_rule") or {}
    grouped = collections.defaultdict(list)
    for w in warnings:
        grouped["%s:%s" % (w.path, w.rule)].append(w)
    lines = []
    for key in sorted(grouped):
        if len(grouped[key]) <= base_file_rules.get(key, 0):
            continue
        seen = {}
        for w in grouped[key]:
            seen.setdefault("%s:%d:%d:%s" % (w.path, w.line, w.col, w.rule), None)
        lines.extend(sorted(seen))
    return lines


def gate(warnings, baseline, strict_locations=False):
    """返回 (current, problems, details, failed)。退出码只由 problems 决定,除非 --strict-locations。"""
    current = summarize(warnings)
    problems = diff_against(current, baseline)
    details = detail_overflow(warnings, baseline)
    failed = bool(problems) or (strict_locations and bool(details))
    return current, problems, details, failed


def format_rules(counts, base):
    rows = []
    for rule in sorted(set(counts) | set(base)):
        cur = counts.get(rule, 0)
        old = base.get(rule, 0)
        mark = "" if cur <= old else "  <- 超出"
        rows.append("  %-8s %3d (基线 %3d)%s" % (rule, cur, old, mark))
    return rows


def print_details(details, limit=40):
    for d in details[:limit]:
        print("    -", d)
    if len(details) > limit:
        print("    ... 其余 %d 条省略" % (len(details) - limit))


def write_baseline(warnings, force):
    old = load_baseline()
    if old is None:
        print("拒绝覆盖损坏的基线文件;请先修复或删除它。")
        return 2
    old_total = int(old.get("total", 0))
    current = summarize(warnings)
    data = {k: current[k] for k in ("total", "by_rule", "by_file_rule")}

    print("当前唯一告警 %d 条(既有基线 %d 条),逐规则明细:" % (data["total"], old_total))
    for row in format_rules(data["by_rule"], old.get("by_rule") or {}):
        print(row)
    details = detail_overflow(warnings, old)
    if details:
        print("相对旧基线的新增/搬移位置(文件:行:列:规则):")
        print_details(details)
    if old and data["total"] > old_total:
        print("!! 注意:基线将从 %d 条升高到 %d 条。新增告警应修复,不得靠刷新基线掩盖。"
              % (old_total, data["total"]))
    if not old:
        print("!! 注意:这是首次建档,之后只允许保持或变小。")

    if not force:
        try:
            answer = input("确认写入 %s 吗?输入 yes 确认:" % BASELINE)
        except EOFError:
            answer = ""
        if answer.strip().lower() != "yes":
            print("已取消,未写入基线。")
            return 1

    with open(BASELINE, "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, indent=2, sort_keys=True)
        f.write("\n")
    print("baseline: %d 条唯一告警 -> %s" % (data["total"], BASELINE))
    return 0


# ---------------------------------------------------------------- selftest

_SELFTEST_WARNINGS = [
    ("src/SimCore/Domain/EconomyCore/EconomyCore.cs", 647, 21, "CA1822", "成员“OnFactionHostilityChanged”不访问实例数据，可标记为 static"),
    ("src/SimCore/Domain/WorldCore/WorldCore.cs", 372, 21, "CA1822", "成员“DistSqToPlayer”不访问实例数据，可标记为 static"),
    ("src/SimCore/Domain/WorldCore/WorldCore.Part2.cs", 254, 21, "CA1822", "成员“PassageJitter”不访问实例数据，可标记为 static"),
    ("src/SimCore/Mech/EffectPrimitives.cs", 393, 22, "CA1822", "成员“SendAttr”不访问实例数据，可标记为 static"),
    ("src/SimCore/Domain/EntityCore/EntityCore.Part2.cs", 638, 22, "CA1822", "成员“AddPassiveRefs”不访问实例数据，可标记为 static"),
    ("tests/SimCore.Tests/Infra/Fp32Tests.cs", 142, 25, "CS1718", "对同一变量进行比较;是否希望进行其他比较?"),
    ("tests/SimCore.Tests/Infra/Fp32Tests.cs", 144, 25, "CS1718", "对同一变量进行比较;是否希望进行其他比较?"),
    ("src/SimCore/Content/ContentContracts.cs", 6, 5, "CS1587", "XML 注释没有放在有效语言元素上"),
    ("src/SimCore/Content/ContentDB.BuildA.cs", 702, 9, "CS1587", "XML 注释没有放在有效语言元素上"),
    ("src/SimCore/Domain/MoralityCore/MoralityCore.cs", 232, 34, "CS1570", "XML 注释包含 XML 格式错误 --应为标识符"),
    ("src/SimCore/Domain/MoralityCore/MoralityCore.cs", 232, 34, "CS1570", "XML 注释包含 XML 格式错误 --为“0”"),
    ("src/SimCore/Infra/SimLog.cs", 25, 46, "CA2211", "非常量字段应当可见"),
    ("src/SimCore/Infra/SimLog.cs", 22, 29, "CA2211", "非常量字段应当可见"),
    ("src/SimCore/Domain/CombatCore/CombatCore.cs", 627, 45, "CA2014", "潜在的低栈空间限制: stackalloc 移出循环外。"),
    ("src/SimCore/Mech/GridMath.cs", 188, 40, "CA2014", "潜在的低栈空间限制: stackalloc 移出循环外。"),
    ("src/SaveSqlite/SqliteSaveBackend.cs", 68, 59, "CA1305", "为“ulong.ToString(string)”提供的参数不符合当前用户区域设置"),
    ("src/Bridge/SimHost.Queries.cs", 263, 25, "CA1305", "为“byte.ToString()”提供的参数不符合当前用户区域设置"),
    ("src/SimCore/Domain/QuestCore/QuestCore.cs", 117, 26, "CS8618", "不可为 null 的字段“Counts”必须包含非 null 值"),
    ("src/SimCore/Domain/WorldCore/WorldCore.Towns.cs", 14, 27, "CS0419", "cref 特性中有不明确的引用"),
    ("src/SimCore/Infra/SimException.cs", 15, 25, "CA1032", "应为所有构造函数添加 SimException: public SimException()"),
]


def _fixture_build_log():
    """真实 `dotnet build -v q` 形状:同一批告警打印两遍,再跟一行 dotnet 汇总。

    第一遍绝对路径 + `[proj.csproj]`,第二遍相对路径无后缀(覆盖 `-v q` 的路径前缀差异)。
    """
    first = ["C:\\work\\Utopia\\%s(%d,%d): warning %s: %s [C:\\work\\Utopia\\SimCore.csproj]"
             % (p.replace("/", "\\"), ln, col, rule, msg)
             for p, ln, col, rule, msg in _SELFTEST_WARNINGS]
    second = ["%s(%d,%d): warning %s: %s" % (p, ln, col, rule, msg)
              for p, ln, col, rule, msg in _SELFTEST_WARNINGS]
    return "\n".join(
        ["  正在确定要还原的项目…", ""] + first + second
        + ["", "已成功生成。", "", "    20 个警告", "    0 个错误",
           "src/Broken.cs(1,1): error CS1002: 应输入 ;"]
    )


_PAREN_LOG = "\n".join([
    "C:\\Users\\x\\Desktop\\Proj (1)\\Utopia\\src\\A.cs(10,5): warning CA1822: 甲 [C:\\Users\\x\\Desktop\\Proj (1)\\Utopia\\src\\SimCore\\SimCore.csproj]",
    "C:\\Users\\x\\Desktop\\Proj (1)\\Utopia\\src\\A.cs(10,5): warning CA1822: 甲 [C:\\Users\\x\\Desktop\\Proj (1)\\Utopia\\src\\SimCore\\SimCore.csproj]",
    "C:\\Users\\x\\Desktop\\Proj (1)\\Utopia\\src\\B.cs(20,7): warning CS0168: 乙",
    "    2 个警告",
])

_UNPARSEABLE_LOG = "\n".join([
    "src/A.cs(10,5): warning: 没有规则 ID 的怪格式",
    "src/B.cs(20,7): 提示: 另一种非标准行",
    "    3 个警告",
])

_SELFTEST_CASES = [
    ("真实日志两遍重复+路径前缀差异", _fixture_build_log(), 20),
    ("重复行只算一次+error 不计", "\n".join([
        "src/A.cs(10,5): warning CA1000: 甲",
        "src/A.cs(10,5): warning CA1000: 甲",
        "C:\\w\\Utopia\\src\\B.cs(20,7): warning CA2000: 乙 [C:\\w\\Utopia\\B.csproj]",
        "src/C.cs(30,9): warning CS0168: 丙",
        "src/D.cs(40,1): error CS0103: 丁",
        "    3 个警告",
    ]), 3),
    ("无告警", "\n".join([
        "    0 个警告",
        "    0 个错误",
        "src/D.cs(40,1): error CS1002: 甲",
        "MSBUILD : error MSB1009: 项目文件不存在。",
    ]), 0),
    ("路径含括号+汇总对账", _PAREN_LOG, 2),
]


def selftest():
    results = []

    def check(name, cond, extra=""):
        results.append(bool(cond))
        print("selftest [%s] %s%s" % (name, "OK" if cond else "FAIL", extra))

    for name, text, expected in _SELFTEST_CASES:
        found = parse_warnings(text)
        summary = build_summary(text)
        fatal, _ = summary_mismatch(found, summary)
        check("%s: 期望 %d 条" % (name, expected),
              len(found) == expected and not fatal,
              "(实际 %d 条,汇总 %s)" % (len(found), summary if summary is not None else "无"))

    base_warnings = parse_warnings(_fixture_build_log())
    base = summarize(base_warnings)

    extra = Warning("src/SimCore/Mech/BrandNew.cs", 10, 20, "CA1822", "新告警")
    _, probs_more, _, failed_more = gate(list(base_warnings) + [extra], base)
    check("+1 条 -> 判红", failed_more and bool(probs_more),
          "(problems=%d)" % len(probs_more))

    moved = [w for w in base_warnings
             if not (w.path == "src/SimCore/Infra/SimLog.cs" and w.rule == "CA2211")]
    moved += [Warning("src/SimCore/Infra/OtherLog.cs", 8, 12, "CA2211", "非常量字段应当可见"),
              Warning("src/SimCore/Infra/OtherLog.cs", 9, 12, "CA2211", "非常量字段应当可见")]
    _, probs_same, det_same, failed_same = gate(moved, base)
    check("同总数搬文件 -> 只提示不判红",
          not failed_same and not probs_same and bool(det_same),
          "(problems=%d, details=%d)" % (len(probs_same), len(det_same)))
    _, _, det_strict, failed_strict = gate(moved, base, strict_locations=True)
    check("同总数搬文件 -> --strict-locations 判红", failed_strict and bool(det_strict))

    no_dim = {"total": base["total"], "by_rule": base["by_rule"]}
    _, _, det_no_dim, failed_no_dim = gate(moved, no_dim)
    check("基线缺 by_file_rule -> 跳过位置维度", not det_no_dim and not failed_no_dim)

    fatal, _ = summary_mismatch(parse_warnings(_UNPARSEABLE_LOG), build_summary(_UNPARSEABLE_LOG))
    check("汇总非 0 但解析 0 条 -> 解析异常(拒绝静默通过)", fatal)

    handle, broken = tempfile.mkstemp(suffix=".json", text=True)
    try:
        with os.fdopen(handle, "w", encoding="utf-8") as f:
            f.write("{not json")
        check("损坏基线 -> 返回 None(exit 2)", load_baseline(broken) is None)
    finally:
        os.unlink(broken)

    if all(results):
        print("selftest OK (%d 项)" % len(results))
        return 0
    print("selftest FAIL (%d/%d 项失败)" % (results.count(False), len(results)))
    return 1


# ---------------------------------------------------------------- main

def main(argv=None):
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(errors="replace")
    parser = argparse.ArgumentParser(description="构建告警棘轮门禁(存量只许变小)")
    parser.add_argument("--write-baseline", action="store_true", help="给存量告警建档(需确认)")
    parser.add_argument("--force", action="store_true", help="--write-baseline 时跳过确认")
    parser.add_argument("--selftest", action="store_true", help="脚本自检")
    parser.add_argument("--input", metavar="FILE", help="解析已保存的构建日志,不执行构建")
    parser.add_argument("--strict-locations", action="store_true",
                        help="告警位置(文件:规则)变化也计入失败;默认只提示")
    args = parser.parse_args(argv)

    if args.selftest:
        return selftest()
    if args.force and not args.write_baseline:
        print("--force 只能与 --write-baseline 一起用")
        return 2

    if args.input:
        if not os.path.exists(args.input):
            print("找不到日志文件: %s" % args.input)
            return 2
        try:
            text = read_log(args.input)
        except OSError as exc:
            print("读取日志失败: %s" % exc)
            return 2
        # --input 也必须看到 dotnet 汇总行,否则视为失败/截断构建
        build_rc = 0 if build_summary(text) is not None else 2
    else:
        print("构建(强制全量 --no-incremental,增量构建不产生告警): dotnet build Utopia.sln …")
        text, build_rc = run_build()

    warnings = parse_warnings(text)
    summary = build_summary(text)

    if build_rc != 0:
        if args.write_baseline:
            print("构建失败(退出码 %d),拒绝用残缺日志写基线。" % build_rc)
            return 2
        print("构建失败(退出码 %d),告警门禁无法判定:" % build_rc)
        for line in text.splitlines()[-30:]:
            print("  |", line)
        return 2

    fatal, note = summary_mismatch(warnings, summary)
    if fatal:
        print("FAIL(解析异常): 解析器与构建汇总不一致 —— %s。" % note)
        print("拒绝静默通过:请检查告警行格式(路径括号/编码/`-v q` 前缀)并修好解析器。")
        return 2

    if args.write_baseline:
        if note:
            print("拒绝写基线:" + note)
            return 2
        return write_baseline(warnings, args.force)

    baseline = load_baseline()
    if baseline is None:
        return 2
    current, problems, details, failed = gate(warnings, baseline, args.strict_locations)
    base_total = int(baseline.get("total", 0))
    print("warnings: %d 条唯一告警(基线 %d 条)" % (current["total"], base_total))
    for row in format_rules(current["by_rule"], baseline.get("by_rule") or {}):
        print(row)
    if note:
        print(note)

    if failed:
        print("FAIL: 告警超过基线(存量只许变小):")
        if not problems:
            print("  - --strict-locations:出现基线里没有的告警位置 %d 处" % len(details))
        for p in problems:
            print("  -", p)
        if details:
            print("  基线里没有/搬移的告警位置(文件:行:列:规则):")
            print_details(details)
        print("修复:消除新增告警;确属存量可用 --write-baseline 建档(需确认,不得用于新代码)")
        return 1

    if details:
        print("提示:有 %d 处告警位置与基线不同(总数/逐规则未变,不计失败;"
              "--strict-locations 可计入):" % len(details))
        print_details(details)

    reduced = base_total - current["total"]
    if reduced > 0:
        print("存量比基线少 %d 条,可用 --write-baseline 收紧棘轮。" % reduced)
    print("warnings OK")
    return 0


if __name__ == "__main__":
    sys.exit(main())
