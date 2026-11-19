# -*- coding: utf-8 -*-
"""v0.3 内容数据生成/更新脚本(一次性工具,幂等):方向标签、采集物、融合规则、基因、作物、机器、任务、状态、道德、经济。"""
import io, json, os

def w(path, obj):
    # 幂等:已存在文件的显式 handle 是存档依赖,重写时不能丢
    if os.path.exists(path):
        try:
            old = json.load(io.open(path, encoding='utf-8'))
            if isinstance(old, dict) and 'handle' in old and 'handle' not in obj:
                obj = dict(obj)
                obj['handle'] = old['handle']
        except (OSError, ValueError):
            pass
    os.makedirs(os.path.dirname(path), exist_ok=True)
    io.open(path, 'w', encoding='utf-8').write(json.dumps(obj, ensure_ascii=False, indent=2) + '\n')

def upd(path, **kv):
    obj = json.load(io.open(path, encoding='utf-8'))
    obj.update(kv)
    w(path, obj)

# ---- 更新既有表:方向标签 + 曲线 max_level ----
upd('data/races/goblin.json', direction='combat')
upd('data/classes/warrior.json', direction='combat')
upd('data/skills/firebolt.json', direction='combat')
upd('data/passives/goblin_ferocity.json', direction='combat')
upd('data/curves/exp_standard.json', max_level=50)

# ---- 采集熟练度技能(0x105 proficiencyStatKey = skill:gathering) ----
w('data/skills/gathering.json', {
  "id": "skill:gathering", "name_key": "skill.gathering",
  "cooldown_ticks": 0, "mana_cost": "0", "cast_time_ticks": 0,
  "targeting": "self", "range_cells": 0, "effects": [], "conditions": [],
  "direction": "gather"
})

# ---- 物品(四分类 schema) ----
w('data/items/berry.json', {
  "id": "item:berry", "name_key": "item.berry",
  "main_category": "consumable", "tags": ["edible"],
  "direction": "farm", "stack_size": 99, "tool_tier": 0, "equip_slot": "none",
  "knowledge_req": "", "price_base": "2", "capture_power": 0,
  "use_effects": [ { "primitive": "heal", "value": "3" } ]
})
w('data/items/berry_seed.json', {
  "id": "item:berry_seed", "name_key": "item.berry_seed",
  "main_category": "consumable", "tags": ["seed"],
  "direction": "farm", "stack_size": 99, "tool_tier": 0, "equip_slot": "none",
  "knowledge_req": "", "price_base": "5", "capture_power": 0
})
w('data/items/stone_ore.json', {
  "id": "item:stone_ore", "name_key": "item.stone_ore",
  "main_category": "consumable",
  "direction": "tech", "stack_size": 99, "tool_tier": 0, "equip_slot": "none",
  "knowledge_req": "", "price_base": "10", "capture_power": 0
})
w('data/items/iron_ingot.json', {
  "id": "item:iron_ingot", "name_key": "item.iron_ingot",
  "main_category": "consumable",
  "direction": "tech", "stack_size": 99, "tool_tier": 0, "equip_slot": "none",
  "knowledge_req": "", "price_base": "30", "capture_power": 0
})
w('data/items/stone_pickaxe.json', {
  "id": "item:stone_pickaxe", "name_key": "item.stone_pickaxe",
  "main_category": "tool", "tags": [],
  "direction": "gather", "stack_size": 1, "tool_tier": 1, "equip_slot": "none",
  "knowledge_req": "", "price_base": "20", "capture_power": 0
})
w('data/items/capture_net.json', {
  "id": "item:capture_net", "name_key": "item.capture_net",
  "main_category": "tool", "tags": ["capture"],
  "direction": "herd", "stack_size": 16, "tool_tier": 1, "equip_slot": "none",
  "knowledge_req": "", "price_base": "25", "capture_power": 1
})

# ---- 掉落表 ----
w('data/loot_tables/berry.json', {
  "id": "loot:berry",
  "entries": [
    { "item_id": "item:berry", "weight": 90, "count_min": 1, "count_max": 2, "rare": False, "conditions": [], "nested_table": "" },
    { "item_id": "item:berry_seed", "weight": 10, "count_min": 1, "count_max": 1, "rare": True, "conditions": [], "nested_table": "" }
  ]
})
w('data/loot_tables/ore.json', {
  "id": "loot:ore",
  "entries": [ { "item_id": "item:stone_ore", "weight": 100, "count_min": 1, "count_max": 3, "rare": False, "conditions": [], "nested_table": "" } ]
})

# ---- 采集物(双轨:可再生散布 + 不可再生矿脉;terrain_id 3/4) ----
w('data/gatherables/berry_bush.json', {
  "id": "gatherable:berry_bush", "name_key": "gatherable.berry_bush",
  "category": "renewable", "terrain_id": 3,
  "tool_tier": 0, "proficiency_req": 0,
  "loot_table": "loot:berry", "respawn_ticks": 36000,
  "seed_item": "item:berry_seed", "scatter_weight": 10
})
w('data/gatherables/ore_vein.json', {
  "id": "gatherable:ore_vein", "name_key": "gatherable.ore_vein",
  "category": "vein", "terrain_id": 4,
  "tool_tier": 1, "proficiency_req": 0,
  "loot_table": "loot:ore", "respawn_ticks": 0,
  "seed_item": "", "scatter_weight": 5
})

# ---- 知识与融合(ADR-0015 第五途径:农业×采集 → 种子化) ----
w('data/knowledge/wild_seed.json', {
  "id": "knowledge:wild_seed", "name_key": "knowledge.wild_seed",
  "unlock_paths": [], "directions": ["gather", "farm"],
  "recipes_unlocked": []
})
w('data/knowledge/fusions.json', [
  { "id": "fusion:gather_farm_seed", "dir_a": "gather", "dir_b": "farm",
    "min_a": 50, "min_b": 50, "unlock_knowledge": "knowledge:wild_seed" }
])

# ---- 生存需求状态(SurvivalCore 装配期解析) ----
for sid in ['starving', 'dehydrated', 'cold', 'heat']:
    w('data/statuses/' + sid + '.json', {
      "id": "status:" + sid, "name_key": "status." + sid + ".name",
      "max_stacks": 1, "stack_rule": "refresh", "duration_ticks": 0,
      "tick_effects": [], "stat_mods": [], "shield_per_stack": "0",
      "conflict_group": "", "control_type": "none"
    })

# ---- 基因表(与 races 句柄对齐:goblin=1, human=2;每表 2 位点 x 2 等位基因,M1 子集) ----
def gene(rid, loci):
    return { "id": rid, "name_key": rid + ".name", "loci": loci, "cross_perturb": [] }

def locus(idx, alleles, dominance, mutation_rate):
    return { "locus_id": str(idx), "alleles": alleles, "dominance": dominance, "mutation_rate": mutation_rate }

def allele(ai, mods):
    return { "id": ai, "trait_mods": mods }

w('data/genes/goblin.json', gene('genes:goblin', [
  locus(0, [allele('a0',[{'stat':'hp_max','add':'0'}]), allele('a1',[{'stat':'hp_max','add':'15'}])], 'dominant', '0.05'),
  locus(1, [allele('a0',[{'stat':'attack','add':'0'}]), allele('a1',[{'stat':'attack','add':'2'}])], 'dominant', '0.05'),
]))
w('data/genes/human.json', gene('genes:human', [
  locus(0, [allele('a0',[{'stat':'hp_max','add':'0'}]), allele('a1',[{'stat':'hp_max','add':'20'}])], 'dominant', '0.02'),
  locus(1, [allele('a0',[{'stat':'attack','add':'0'}]), allele('a1',[{'stat':'attack','add':'2'}])], 'dominant', '0.02'),
]))
w('data/genes/wheat.json', gene('genes:wheat', [
  locus(0, [allele('a0',[{'stat':'attack','add':'0'}]), allele('a1',[{'stat':'attack','add':'1'}])], 'dominant', '0.1'),
]))

# ---- 作物(农业) ----
w('data/crops/wheat.json', {
  "id": "crop:wheat", "name_key": "crop.wheat",
  "gene_table": "genes:wheat",
  "seed_item": "item:wheat_seed",
  "growth_stages": [ { "stage_ticks": 9000, "sprite_ref": "wheat_0" }, { "stage_ticks": 9000, "sprite_ref": "wheat_1" }, { "stage_ticks": 9000, "sprite_ref": "wheat_2" } ],
  "yields": [ { "item": "item:wheat", "count_min": 2, "count_max": 4 } ],
  "env_requirements": { "temp_min": "2", "temp_max": "32", "hum_min": "0.15", "hum_max": "1.0" },
  "pest_resistance_base": "0.12"
})

# ---- 机器(科技:冶炼) ----
w('data/machines/smelter.json', {
  "id": "machine:smelter", "name_key": "machine.smelter",
  "category": "crafter",
  "energy_io": {},
  "pipe_ports": [],
  "process": { "inputs": ["item:stone_ore"], "outputs": ["item:iron_ingot"], "duration_ticks": 60 },
  "farm_actions": [], "knowledge_req": ""
})

# ---- 任务(主线纯引导 + 动态模板) ----
w('data/quests/main_tutorial.json', {
  "id": "quest:main_tutorial", "name_key": "quest.main_tutorial",
  "chain": "main", "prerequisites": [],
  "stages": [
    { "objectives": [ { "type": "gather", "target": "gatherable:berry_bush", "count": 3 } ],
      "reward": { "items": ["item:capture_net"], "exp": 50, "passive_id": "" } },
    { "objectives": [ { "type": "kill", "target": "race:goblin", "count": 1 } ],
      "reward": { "items": [], "exp": 100, "passive_id": "" } }
  ],
  "npc_ref": ""
})
w('data/quests/dynamic_berry_delivery.json', {
  "id": "quest:dynamic_berry_delivery", "name_key": "quest.dynamic_berry_delivery",
  "chain": "dynamic", "prerequisites": [],
  "stages": [
    { "objectives": [ { "type": "collect", "target": "item:berry", "count": 5 } ],
      "reward": { "items": ["item:gold"], "exp": 30, "passive_id": "" } }
  ],
  "dynamic_params": {
    "targets_pool": ["item:berry", "item:stone_ore"],
    "count_min": 3, "count_max": 8,
    "reward_pool": ["item:gold", "item:capture_net"]
  },
  "npc_ref": ""
})

# ---- 道德行为表(内容设计三节涨跌规则) ----
w('data/morality/acts.json', {
  "id": "act:steal", "name_key": "act.steal", "act_type": 1, "delta": -50
})
w('data/morality/acts_break.json', {
  "id": "act:break", "name_key": "act.break", "act_type": 2, "delta": -30
})
w('data/morality/acts_kill_npc.json', {
  "id": "act:kill_npc", "name_key": "act.kill_npc", "act_type": 3, "delta": -80
})
w('data/morality/acts_breed_humanoid.json', {
  "id": "act:breed_humanoid", "name_key": "act.breed_humanoid", "act_type": 4, "delta": -100
})
w('data/morality/acts_help.json', {
  "id": "act:help", "name_key": "act.help", "act_type": 5, "delta": 20
})
w('data/morality/acts_donate.json', {
  "id": "act:donate", "name_key": "act.donate", "act_type": 6, "delta": 10
})

# ---- 经济表(金币) ----
w('data/economy/gold.json', {
  "id": "econ:gold", "item_id": "item:gold", "base": "1", "k": "0", "min": "1", "max": "1"
})

print('data files written')
