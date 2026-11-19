#!/usr/bin/env python3
# -*- coding: utf-8 -*-
r"""
生成 M2/M7 种田内容(可重复执行):
  - data/crops/*.json     28 种作物(种子→作物映射 / 生长阶段 / 产物 / 环境 / 时令)
  - data/genes/*.json     作物基因表(4 位点:生长/产量/抗虫/耐候)
  - assets/lang/crops_zh.json  作物中文名(取产物物品中文名)

句柄策略(存档兼容):
  - 作物 1..28 与基因 1..30 已冻结;新增只能追加到末尾(29+/31+)。
  - 显式映射,禁止按文件名排序重算;--check 只校验不写文件。
运行:python -I tools/gen_farm_content.py
      python -I tools/gen_farm_content.py --check
"""
import json
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

# 冻结句柄:与 2026-10 现状一致,禁止重排。
CROP_HANDLES = {
    "wheat": 1, "apple": 2, "beet": 3, "berry": 4, "blackberry": 5,
    "blueberry": 6, "broccoli": 7, "cabbage": 8, "carrot": 9, "cherry": 10,
    "chili": 11, "corn": 12, "cucumber": 13, "eggplant": 14, "grapes": 15,
    "leek": 16, "onion": 17, "peach": 18, "pear": 19, "potato": 20,
    "pumpkin": 21, "red_bell_pepper": 22, "rutabaga": 23, "strawberry": 24,
    "sunflower": 25, "tomato": 26, "turnip": 27, "yellow_bell_pepper": 28,
}
GENE_HANDLES = {
    "goblin": 1, "human": 2, "wheat": 3, "apple": 4, "beet": 5, "berry": 6,
    "blackberry": 7, "blueberry": 8, "broccoli": 9, "cabbage": 10, "carrot": 11,
    "cherry": 12, "chili": 13, "corn": 14, "cucumber": 15, "eggplant": 16,
    "grapes": 17, "leek": 18, "onion": 19, "peach": 20, "pear": 21,
    "potato": 22, "pumpkin": 23, "red_bell_pepper": 24, "rutabaga": 25,
    "strawberry": 26, "sunflower": 27, "tomato": 28, "turnip": 29,
    "yellow_bell_pepper": 30,
}

LOCI = [
    ("crop_growth", "-0.10", "0", "0.15"),
    ("crop_yield", "-0.20", "0", "0.25"),
    ("crop_pest_resist", "-0.05", "0", "0.10"),
    ("crop_hardiness", "-2", "0", "4"),
]

# suffix: (产物, 阶段天数, 产量 min/max, 温度下限/上限, 湿度下限, 基础抗虫,
#          种植节气, 再生天数, 科属, 额外产出概率)
# 阶段天数合计 = 现实节奏锚:快菜 6-8 日、根茎 10-20 日、主粮 20-40 日、长周期 45-60 日。
CROPS = [
    ("wheat", "wheat", [2, 2, 1], 2, 4, 2, 32, "0.15", "0.12", [2, 3, 8], 0, "grain", "0"),
    ("tomato", "tomato", [7, 7, 6], 2, 3, 8, 34, "0.20", "0.10", [6, 7, 8], 6, "fruit", "0.05"),
    ("carrot", "carrot", [4, 3, 3], 2, 4, 4, 28, "0.18", "0.10", [2, 3, 4], 0, "root", "0"),
    ("eggplant", "eggplant", [7, 7, 6], 2, 3, 12, 36, "0.22", "0.08", [7, 8, 9], 6, "fruit", "0.03"),
    ("corn", "corn", [10, 10, 10], 2, 3, 10, 35, "0.20", "0.10", [7, 8, 9], 0, "grain", "0"),
    ("pumpkin", "pumpkin", [15, 15, 15], 1, 2, 8, 32, "0.22", "0.10", [14, 15, 16], 0, "fruit", "0"),
    ("turnip", "turnip", [2, 2, 2], 2, 4, 0, 26, "0.18", "0.12", [0, 1, 2], 0, "root", "0"),
    ("cabbage", "cabbage", [3, 2, 2], 2, 3, 2, 26, "0.20", "0.12", [1, 2, 3], 0, "leafy", "0"),
    ("cucumber", "cucumber", [4, 4, 4], 2, 4, 10, 34, "0.24", "0.08", [6, 7, 8], 4, "fruit", "0.05"),
    ("chili", "chili", [7, 7, 6], 2, 3, 14, 38, "0.16", "0.12", [8, 9, 10], 6, "fruit", "0.03"),
    ("red_bell_pepper", "red_bell_pepper", [7, 7, 6], 2, 3, 12, 36, "0.20", "0.10", [8, 9, 10], 6, "fruit", "0.03"),
    ("yellow_bell_pepper", "yellow_bell_pepper", [7, 7, 6], 2, 3, 12, 36, "0.20", "0.10", [8, 9, 10], 6, "fruit", "0.03"),
    ("blackberry", "blackberry", [2, 2, 2], 2, 4, 0, 30, "0.20", "0.14", [6, 7, 8], 3, "fruit", "0.10"),
    ("broccoli", "broccoli", [2, 3, 2], 2, 3, 4, 28, "0.20", "0.12", [1, 2, 3], 0, "leafy", "0"),
    ("sunflower", "sunflower", [8, 8, 8], 2, 3, 8, 34, "0.16", "0.10", [6, 7, 8], 0, "flower", "0"),
    ("onion", "onion", [4, 4, 4], 2, 4, 2, 30, "0.16", "0.12", [2, 3, 4], 0, "root", "0"),
    ("potato", "potato", [4, 4, 4], 2, 4, 0, 28, "0.18", "0.12", [1, 2, 3], 0, "root", "0"),
    ("strawberry", "strawberry", [2, 2, 2], 2, 4, 4, 30, "0.22", "0.10", [2, 3, 4], 3, "fruit", "0.05"),
    ("beet", "beet", [4, 4, 4], 2, 3, 4, 28, "0.20", "0.10", [3, 4, 5], 0, "root", "0"),
    ("rutabaga", "rutabaga", [5, 5, 5], 1, 3, 0, 24, "0.18", "0.12", [18, 19, 20], 0, "root", "0"),
    ("leek", "leek", [3, 2, 2], 2, 3, 0, 28, "0.18", "0.12", [20, 21, 22], 0, "leafy", "0"),
    ("grapes", "grapes", [10, 10, 10], 2, 4, 10, 34, "0.20", "0.10", [8, 9, 10], 10, "fruit", "0.03"),
    ("berry", "berry", [2, 2, 2], 2, 4, 0, 30, "0.20", "0.14", [6, 7, 8], 3, "fruit", "0.10"),
    ("blueberry", "blueberry", [3, 2, 2], 2, 4, 2, 30, "0.22", "0.12", [6, 7, 8], 4, "fruit", "0.08"),
    ("apple", "apple", [15, 15, 15, 15], 2, 5, 0, 32, "0.18", "0.12", [13, 14, 15], 20, "fruit", "0.05"),
    ("cherry", "cherry", [15, 15, 15, 15], 2, 5, 2, 32, "0.18", "0.12", [13, 14, 15], 20, "fruit", "0.05"),
    ("pear", "pear", [15, 15, 15, 15], 2, 5, 2, 32, "0.18", "0.12", [13, 14, 15], 20, "fruit", "0.05"),
    ("peach", "peach", [15, 15, 15, 15], 2, 5, 6, 34, "0.18", "0.12", [13, 14, 15], 20, "fruit", "0.05"),
]


def write_json(path, obj):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(obj, f, ensure_ascii=False, indent=2)
        f.write("\n")


def gene_table(suffix):
    loci = []
    for i, (trait, low, mid, high) in enumerate(LOCI):
        loci.append({
            "locus_id": str(i),
            "alleles": [
                {"id": "a0", "trait_mods": [{"stat": trait, "add": low}]},
                {"id": "a1", "trait_mods": [{"stat": trait, "add": mid}]},
                {"id": "a2", "trait_mods": [{"stat": trait, "add": high}]},
            ],
            "dominance": "codominant",
            "mutation_rate": "0.02",
        })
    return {
        "id": f"genes:{suffix}",
        "handle": GENE_HANDLES[suffix],
        "name_key": f"genes.{suffix}.name",
        "loci": loci,
        "cross_perturb": [],
    }


def ensure_seed_item(suffix):
    path = os.path.join(ROOT, "data", "items", f"{suffix}_seed.json")
    if not os.path.exists(path):
        raise SystemExit(f"缺少种子物品:{path}")
    with open(path, encoding="utf-8") as f:
        item = json.load(f)
    if "seed" not in item.get("tags", []):
        raise SystemExit(f"{path} 缺 seed 标签")


def crop_json(spec):
    suffix, produce, stages, ymin, ymax, tmin, tmax, hmin, pest, terms, regrow, family, extra = spec
    return {
        "id": f"crop:{suffix}",
        "handle": CROP_HANDLES[suffix],
        "name_key": f"crop.{suffix}",
        "gene_table": f"genes:{suffix}",
        "seed_item": f"item:{suffix}_seed",
        "growth_stages": [
            {"stage_days": d, "sprite_ref": f"{suffix}_{i}"} for i, d in enumerate(stages)
        ],
        "yields": [{"item": f"item:{produce}", "count_min": ymin, "count_max": ymax}],
        "env_requirements": {"temp_min": str(tmin), "temp_max": str(tmax), "hum_min": hmin, "hum_max": "1.0"},
        "pest_resistance_base": pest,
        "planting_terms": terms,
        "suitability_falloff_terms": 6,
        "regrow_days": regrow,
        "needs_watering": True,
        "is_paddy": False,
        "harvest_method": "grab",
        "harvest_min_quality": 0,
        "harvest_max_quality": 3,
        "extra_harvest_chance": extra,
        "harvest_max_increase_per_farming_level": "0.2" if regrow > 0 else "0",
        "harvest_exp": 5,
        "seed_return_chance": "0.6",
        "seed_return_min": 1,
        "seed_return_max": 1,
        "family": family,
    }


def check_existing():
    errors = []
    for suffix, handle in CROP_HANDLES.items():
        path = os.path.join(ROOT, "data", "crops", f"{suffix}.json")
        if not os.path.exists(path):
            errors.append(f"缺少作物 {path}")
            continue
        with open(path, encoding="utf-8") as f:
            obj = json.load(f)
        if obj.get("handle") != handle:
            errors.append(f"作物 {suffix} 句柄 {obj.get('handle')} != 冻结 {handle}")
    for suffix, handle in GENE_HANDLES.items():
        path = os.path.join(ROOT, "data", "genes", f"{suffix}.json")
        if not os.path.exists(path):
            errors.append(f"缺少基因表 {path}")
            continue
        with open(path, encoding="utf-8") as f:
            obj = json.load(f)
        if obj.get("handle") != handle:
            errors.append(f"基因 {suffix} 句柄 {obj.get('handle')} != 冻结 {handle}")
    if errors:
        print("\n".join(errors))
        return 1
    print(f"句柄检查通过:crops={len(CROP_HANDLES)} genes={len(GENE_HANDLES)}")
    return 0


def main():
    if "--check" in sys.argv:
        return check_existing()

    names = {}
    lang_path = os.path.join(ROOT, "assets", "lang", "items_zh.json")
    if os.path.exists(lang_path):
        with open(lang_path, encoding="utf-8") as f:
            names = json.load(f)

    crops_zh = {}
    for spec in CROPS:
        suffix, produce = spec[0], spec[1]
        ensure_seed_item(suffix)
        write_json(os.path.join(ROOT, "data", "crops", f"{suffix}.json"), crop_json(spec))
        write_json(os.path.join(ROOT, "data", "genes", f"{suffix}.json"), gene_table(suffix))
        crops_zh[f"crop:{suffix}"] = names.get(f"item:{produce}", suffix)

    write_json(os.path.join(ROOT, "assets", "lang", "crops_zh.json"), crops_zh)

    # 角色基因表补显式句柄(与 race 句柄对齐,BreedCore 以种族句柄查基因表)
    for race in ("goblin", "human"):
        path = os.path.join(ROOT, "data", "genes", f"{race}.json")
        with open(path, encoding="utf-8") as f:
            obj = json.load(f)
        obj["handle"] = GENE_HANDLES[race]
        write_json(path, obj)

    print(f"crops={len(CROPS)} crops_zh={len(crops_zh)} crops_max={max(CROP_HANDLES.values())} genes_max={max(GENE_HANDLES.values())}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
