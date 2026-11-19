#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
覆盖率门禁(08 §8.4/§8.5):解析 Cobertura XML,检查 SimCore 总行覆盖率与 Mech 行覆盖率。
用法:python -I tools/check_coverage.py <coverage.cobertura.xml> [min_total=0.70] [min_mech=0.90]
"""
import sys
import xml.etree.ElementTree as ET


def main():
    if len(sys.argv) < 2:
        print("usage: check_coverage.py <cobertura.xml> [min_total] [min_mech]")
        return 2
    path = sys.argv[1]
    min_total = float(sys.argv[2]) if len(sys.argv) > 2 else 0.70
    min_mech = float(sys.argv[3]) if len(sys.argv) > 3 else 0.90

    root = ET.parse(path).getroot()
    # Cobertura 的嵌套类会复用行号:按 (文件, 行号) 去重,避免重复计数。
    lines = {}
    mech = set()
    for cls in root.iter("class"):
        name = cls.get("name", "")
        filename = cls.get("filename", "")
        # 报告含测试程序集自身:排除后总覆盖率与 Mech 门禁才反映被测代码。
        if ".Tests." in name or not name.startswith("SimCore."):
            continue
        is_mech = name.startswith("SimCore.Mech.")
        for line in cls.findall("lines/line"):
            key = (filename, line.get("number"))
            hit = int(line.get("hits", "0")) > 0
            lines[key] = lines.get(key, False) or hit
            if is_mech:
                mech.add(key)

    total_lines = len(lines)
    total_hit = sum(1 for v in lines.values() if v)
    mech_lines = len(mech)
    mech_hit = sum(1 for k in mech if lines.get(k, False))

    total_rate = total_hit / total_lines if total_lines else 0.0
    mech_rate = mech_hit / mech_lines if mech_lines else 1.0
    print(f"coverage: total {total_rate*100:.2f}% ({total_hit}/{total_lines}), "
          f"Mech {mech_rate*100:.2f}% ({mech_hit}/{mech_lines})")

    ok = True
    if total_rate < min_total:
        print(f"FAIL: total < {min_total*100:.0f}%")
        ok = False
    if mech_rate < min_mech:
        print(f"FAIL: Mech < {min_mech*100:.0f}%")
        ok = False
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
