#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""为既有内容写入显式句柄(冻结旧存档句柄)。一次性/可重复执行(已有 handle 跳过)。

M1.5 采集扩展时运行过一次:物品 1–23 / 采集物 1–4 / 掉落表 1–5 / 配方 1–13。
新增内容请用 tools/gen_gather_content.py(从现有最大句柄之后连续分配)。
"""
import json, os
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

def freeze(table, max_prefix):
    d = os.path.join(ROOT, "data", table)
    files = sorted(f for f in os.listdir(d) if f.endswith(".json"))
    ids = [f[:-5] for f in files]
    # knowledge 表含 fusions.json(数组根,不属于表),排除
    if table == "knowledge":
        ids = [i for i in ids if i != "fusions"]
    for i, name in enumerate(sorted(ids), 1):
        path = os.path.join(d, name + ".json")
        with open(path, encoding="utf-8") as f:
            obj = json.load(f)
        if "handle" in obj:
            continue
        out = {}
        for k, v in obj.items():
            out[k] = v
            if k == "id":
                out["handle"] = i
        if "handle" not in out:
            out["handle"] = i
        with open(path, "w", encoding="utf-8", newline="\n") as f:
            json.dump(out, f, ensure_ascii=False, indent=2)
            f.write("\n")
        print(f"{table}/{name} -> {i}")

for table in ["items", "gatherables", "loot_tables", "recipes"]:
    freeze(table, "")
