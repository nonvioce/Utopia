#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""被动天赋内容生成器(幂等):data/passives/*.json + assets/lang/passives_zh.json。

只负责"天赋池"被动(source = talent:content)与 6 条纯负面诅咒(source = mutation:curse)。
种族/职业自带的 4 个被动是手写文件,本脚本不碰。

设计约束(见《数据驱动配置手册》§3.4 / §4):
- stat_mod 静态被动只能用静态原语,且**不参与条件求值**(条件写在 stat_mod 上无效);
  需要条件的被动一律挂事件触发点。
- 被动效果目标恒为持有者自身(0x129/0x12A 的 Target=0 回落到 Source),
  所以事件被动只能"增益自己",不能直伤敌人;反伤用 reflect 属性。
- 属性键只有 28 个;hp_regen/mp_regen 单位 = 每秒回复量,drop_rate = 额外掉落概率,
  cooldown_mult/cost_mult 为技能冷却/蓝耗倍率。
- 句柄:写显式 handle 并冻结(手写 1-4;生成条目按 ID 序数从 5 起)。新增条目只能
  追加到末尾,绝不能重排已有 handle(旧存档依赖稳定)。
"""

import json
import glob
import os

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
PASSIVE_DIR = os.path.join(ROOT, "data", "passives")
LANG_PATH = os.path.join(ROOT, "assets", "lang", "passives_zh.json")

TALENT = "talent:content"
CURSE = "mutation:curse"


# ---------- 效果构造 ----------
def add(stat, value, dur=-1):
    """静态/临时加法修正。"""
    e = {"primitive": "stat_add", "stat": stat, "value": str(value)}
    if dur >= 0:
        e["duration_ticks"] = dur
    return e


def mult(stat, value, dur=-1):
    e = {"primitive": "stat_mult", "stat": stat, "value": str(value)}
    if dur >= 0:
        e["duration_ticks"] = dur
    return e


def heal(value):
    return {"primitive": "heal", "value": str(value)}


def buff(primitive, value, dur=-1):
    """damage_mod / cooldown_reduce / cost_mod / drop_mod / exp_mod / lifesteal /
    reflect / crit_mod / attack_speed_mod。"""
    e = {"primitive": primitive, "value": str(value)}
    if dur >= 0:
        e["duration_ticks"] = dur
    return e


def status(status_id, stacks=1, dur=-1):
    e = {"primitive": "apply_status", "status": status_id, "value": str(stacks)}
    if dur >= 0:
        e["duration_ticks"] = dur
    return e


def shield(stacks=1):
    return {"primitive": "shield", "status": "status:shield", "value": str(stacks)}


def immunity(dur=60):
    return {"primitive": "immunity", "status": "status:immunity", "duration_ticks": dur}


def chance(p, *effects):
    return {"primitive": "chance", "value": str(p), "effects": list(effects)}


def lt(op, value):
    return {"op": op, "value": value}


def random_p(p):
    return {"op": "random_p", "value": p}


def night():
    return {"op": "time_of_day", "value": 3}


def dawn():
    return {"op": "time_of_day", "value": 0}


def season(i):
    return {"op": "season", "value": i}


# ---------- 条目:(slug, 中文名, 一句话描述, trigger, conditions, effects) ----------
# direction 由 slug 前缀决定:combat_/gather_/farm_/herd_/econ_/tech_/curse_
ENTRIES = [
    # ==================== 战斗 26 ====================
    ("combat_iron_skin", "铁皮", "皮糙肉厚,护甲 +1,但脚步更沉(移速 ×0.95)。",
     "stat_mod", [], [add("armor", 1), mult("movement_speed", 0.95)]),
    ("combat_bloodthirst", "嗜血", "伤害的 4% 转为生命,但体质更虚(最大生命 -10)。",
     "stat_mod", [], [add("lifesteal", 0.04), add("hp_max", -10)]),
    ("combat_duelist", "决斗者", "一对一更狠(攻击 +2),但护甲 -0.5。",
     "stat_mod", [], [add("attack", 2), add("armor", -0.5)]),
    ("combat_berserker", "狂战", "受伤且血量低于 40% 时,攻击 +4 持续 10 秒。",
     "on_damaged", [lt("hp_pct_lt", 40)], [add("attack", 4, 300)]),
    ("combat_last_stand", "背水一战", "血量低于 25% 时,受伤有 30% 概率回 6 点生命。",
     "on_damaged", [lt("hp_pct_lt", 25)], [chance(0.3, heal(6))]),
    ("combat_riposte", "反击", "受伤时有 6% 伤害反弹给攻击者,但最大生命 -10。",
     "stat_mod", [], [add("reflect", 0.06), add("hp_max", -10)]),
    ("combat_executioner", "处决者", "近身命中时 15% 概率暴击率 +10%(3 秒)。",
     "on_hit", [lt("distance_lt", 2)], [chance(0.15, buff("crit_mod", 0.1, 90))]),
    ("combat_giant_slayer", "巨人杀手", "近身命中时攻击 +2 持续 6 秒。",
     "on_hit", [lt("distance_lt", 2)], [add("attack", 2, 180)]),
    ("combat_cold_blood", "冷血", "暴击率 +4%,但出手更慢(攻速 ×0.95)。",
     "stat_mod", [], [buff("crit_mod", 0.04), buff("attack_speed_mod", 0.95)]),
    ("combat_frenzy", "狂热", "击杀后攻速 ×1.15 持续 10 秒。",
     "on_kill", [], [buff("attack_speed_mod", 1.15, 300)]),
    ("combat_reaper", "收割", "击杀回复 4 点生命。",
     "on_kill", [], [heal(4)]),
    ("combat_undying", "不死之躯", "最大生命 +25,但最大法力 -10。",
     "stat_mod", [], [add("hp_max", 25), add("mp_max", -10)]),
    ("combat_glass_cannon", "玻璃大炮", "造成伤害 ×1.15,但最大生命 -20。",
     "stat_mod", [], [buff("damage_mod", 1.15), add("hp_max", -20)]),
    ("combat_thick_hide", "厚皮", "法术抗性 +1,但移速 ×0.95。",
     "stat_mod", [], [add("resist", 1), mult("movement_speed", 0.95)]),
    ("combat_swift_blade", "快剑", "攻速 ×1.12,但攻击 -1。",
     "stat_mod", [], [buff("attack_speed_mod", 1.12), add("attack", -1)]),
    ("combat_deadly_eye", "致命之眼", "暴击率 +5%、暴伤 +0.1,但经验获取 ×0.95。",
     "stat_mod", [], [buff("crit_mod", 0.05), add("crit_mult", 0.1), buff("exp_mod", 0.95)]),
    ("combat_guardian", "守护者", "血量低于 50% 时,受伤有 20% 概率获得 1 层护盾。",
     "on_damaged", [lt("hp_pct_lt", 50)], [chance(0.2, shield(1))]),
    ("combat_second_wind", "回光", "血量低于 20% 时,受伤有 15% 概率获得再生(10 秒)。",
     "on_damaged", [lt("hp_pct_lt", 20)], [chance(0.15, status("status:regeneration", 1, 300))]),
    ("combat_night_stalker", "夜行者", "夜晚移速 +0.03。",
     "on_tick", [night()], [add("movement_speed", 0.03, 120)]),
    ("combat_adrenaline", "肾上腺素", "受伤时 20% 概率移速 +0.05(6 秒)。",
     "on_damaged", [], [chance(0.2, add("movement_speed", 0.05, 180))]),
    ("combat_shield_wall", "盾墙", "受伤时 30% 概率护甲 +1(4 秒)。",
     "on_damaged", [random_p(0.3)], [add("armor", 1, 120)]),
    ("combat_battle_trance", "战斗恍惚", "施放技能后攻击 +2 持续 6 秒。",
     "on_cast", [], [add("attack", 2, 180)]),
    ("combat_death_defy", "拒死", "血量低于 10% 时,受伤有 10% 概率获得 2 秒无敌。",
     "on_damaged", [lt("hp_pct_lt", 10)], [chance(0.1, immunity(60))]),
    ("combat_berserk_rage", "暴怒", "血量低于 50% 时命中,20% 概率攻击 +3(6 秒)。",
     "on_hit", [lt("hp_pct_lt", 50)], [chance(0.2, add("attack", 3, 180))]),
    ("combat_heavy_hand", "重手", "攻击 +3,但攻速 ×0.92。",
     "stat_mod", [], [add("attack", 3), buff("attack_speed_mod", 0.92)]),
    ("combat_warmonger", "好战", "升级后攻击 +2 持续 20 秒。",
     "on_level_up", [], [add("attack", 2, 600)]),

    # ==================== 采集 18 ====================
    ("gather_keen_eye", "慧眼", "幸运 +0.1(稀有掉落权重更高)。",
     "stat_mod", [], [add("luck", 0.1)]),
    ("gather_lucky_find", "幸运发现", "额外掉落概率 +12%,幸运 +0.05。",
     "stat_mod", [], [buff("drop_mod", 0.12), add("luck", 0.05)]),
    ("gather_steady_hands", "稳手", "额外掉落概率 +15%,但攻速 ×0.95。",
     "stat_mod", [], [buff("drop_mod", 0.15), buff("attack_speed_mod", 0.95)]),
    ("gather_burden_bearer", "负重者", "最大生命 +15,但移速 ×0.97。",
     "stat_mod", [], [add("hp_max", 15), mult("movement_speed", 0.97)]),
    ("gather_light_step", "轻步", "移速 ×1.12,但最大生命 -5。",
     "stat_mod", [], [mult("movement_speed", 1.12), add("hp_max", -5)]),
    ("gather_scavenger", "拾荒", "击杀后 25% 概率回 2 点生命。",
     "on_kill", [], [chance(0.25, heal(2))]),
    ("gather_vein_sense", "矿脉直觉", "幸运 +0.15,但经验获取 ×0.95。",
     "stat_mod", [], [add("luck", 0.15), buff("exp_mod", 0.95)]),
    ("gather_tireless", "不倦", "每秒回复 0.4 点生命。",
     "stat_mod", [], [add("hp_regen", 0.4)]),
    ("gather_night_shift", "夜采", "夜晚幸运 +0.1。",
     "on_tick", [night()], [add("luck", 0.1, 120)]),
    ("gather_endurance", "耐力", "最大生命 +10,每秒回复 0.2 点生命。",
     "stat_mod", [], [add("hp_max", 10), add("hp_regen", 0.2)]),
    ("gather_mule", "骡子", "最大生命 +20,但移速 ×0.94。",
     "stat_mod", [], [add("hp_max", 20), mult("movement_speed", 0.94)]),
    ("gather_lucky_streak", "连中", "收获后 30% 概率幸运 +0.08(10 秒)。",
     "on_harvest", [], [chance(0.3, add("luck", 0.08, 300))]),
    ("gather_field_ration", "干粮", "进食时回复 1.5 点生命。",
     "on_eat", [], [heal(1.5)]),
    ("gather_thick_boots", "厚靴", "护甲 +0.5,移速 ×1.02。",
     "stat_mod", [], [add("armor", 0.5), mult("movement_speed", 1.02)]),
    ("gather_nimble", "灵巧", "移速 ×1.06,但最大生命 -5。",
     "stat_mod", [], [mult("movement_speed", 1.06), add("hp_max", -5)]),
    ("gather_prospector", "探矿者", "额外掉落概率 +20%,但幸运 -0.05。",
     "stat_mod", [], [buff("drop_mod", 0.2), add("luck", -0.05)]),
    ("gather_bounty", "丰收之运", "击杀后 15% 概率额外掉落概率 +50%(10 秒)。",
     "on_kill", [], [chance(0.15, buff("drop_mod", 0.5, 300))]),
    ("gather_trailblazer", "开路者", "移动时有 5% 概率回复 0.5 点生命。",
     "on_move", [], [chance(0.05, heal(0.5))]),

    # ==================== 农业 18 ====================
    ("farm_green_thumb", "绿手指", "收获时回复 2 点生命。",
     "on_harvest", [], [heal(2)]),
    ("farm_early_riser", "早起", "黎明移速 +0.02。",
     "on_tick", [dawn()], [add("movement_speed", 0.02, 120)]),
    ("farm_harvest_feast", "收获宴", "收获时 30% 概率回复 4 点生命。",
     "on_harvest", [], [chance(0.3, heal(4))]),
    ("farm_steady_harvest", "稳收", "收获后护甲 +0.5(20 秒)。",
     "on_harvest", [], [add("armor", 0.5, 600)]),
    ("farm_seed_saver", "留种", "收获时 20% 概率幸运 +0.1(20 秒)。",
     "on_harvest", [], [chance(0.2, add("luck", 0.1, 600))]),
    ("farm_soil_sense", "土感", "幸运 +0.05,每秒回复 0.3 点生命。",
     "stat_mod", [], [add("luck", 0.05), add("hp_regen", 0.3)]),
    ("farm_patient", "耐心", "经验获取 ×1.1,但移速 ×0.96。",
     "stat_mod", [], [buff("exp_mod", 1.1), mult("movement_speed", 0.96)]),
    ("farm_strong_back", "壮劳力", "最大生命 +18、攻击 +1,但攻速 ×0.95。",
     "stat_mod", [], [add("hp_max", 18), add("attack", 1), buff("attack_speed_mod", 0.95)]),
    ("farm_summer_born", "夏日之子", "夏季护甲 +0.5。",
     "on_tick", [season(1)], [add("armor", 0.5, 120)]),
    ("farm_winter_stock", "越冬储备", "冬季护甲 +0.5。",
     "on_tick", [season(3)], [add("armor", 0.5, 120)]),
    ("farm_field_medic", "田间急救", "收获时 25% 概率获得再生(10 秒)。",
     "on_harvest", [], [chance(0.25, status("status:regeneration", 1, 300))]),
    ("farm_heart_land", "心系土地", "收获后经验获取 ×1.05(20 秒)。",
     "on_harvest", [], [buff("exp_mod", 1.05, 600)]),
    ("farm_herbalist", "草药师", "进食时 50% 概率回复 3 点生命。",
     "on_eat", [], [chance(0.5, heal(3))]),
    ("farm_thrift", "节俭", "最大法力 +10,技能蓝耗 ×0.95。",
     "stat_mod", [], [add("mp_max", 10), buff("cost_mod", 0.95)]),
    ("farm_dawn_worker", "黎明劳作", "黎明时 50% 概率回复 0.5 点生命。",
     "on_tick", [dawn()], [chance(0.5, heal(0.5))]),
    ("farm_pest_ward", "驱虫", "抗性 +0.5,最大生命 +5。",
     "stat_mod", [], [add("resist", 0.5), add("hp_max", 5)]),
    ("farm_harvest_vigor", "收获之力", "收获后攻击 +1(20 秒)。",
     "on_harvest", [], [add("attack", 1, 600)]),
    ("farm_land_tiller", "耕作不倦", "收获后 40% 概率移速 +0.02(20 秒)。",
     "on_harvest", [], [chance(0.4, add("movement_speed", 0.02, 600))]),

    # ==================== 牧业 14 ====================
    ("herd_beast_bond", "兽缘", "繁殖时回复 3 点生命。",
     "on_breed", [], [heal(3)]),
    ("herd_gentle_hand", "温柔之手", "繁殖时 50% 概率最大生命 +10(40 秒)。",
     "on_breed", [], [chance(0.5, add("hp_max", 10, 1200))]),
    ("herd_pack_leader", "群首", "最大生命 +12、攻击 +1。",
     "stat_mod", [], [add("hp_max", 12), add("attack", 1)]),
    ("herd_herdsman", "牧人", "移速 ×1.05,最大生命 +8。",
     "stat_mod", [], [mult("movement_speed", 1.05), add("hp_max", 8)]),
    ("herd_night_watch", "守夜", "夜晚护甲 +0.5。",
     "on_tick", [night()], [add("armor", 0.5, 120)]),
    ("herd_shepherd_pipe", "牧笛", "繁殖后幸运 +0.08(20 秒)。",
     "on_breed", [], [add("luck", 0.08, 600)]),
    ("herd_thick_coat", "厚毛", "护甲 +1,但移速 ×0.95。",
     "stat_mod", [], [add("armor", 1), mult("movement_speed", 0.95)]),
    ("herd_feed_master", "饲料行家", "繁殖后经验获取 ×1.05(20 秒)。",
     "on_breed", [], [buff("exp_mod", 1.05, 600)]),
    ("herd_birthing_vigor", "接生之力", "繁殖时 30% 概率获得再生(10 秒)。",
     "on_breed", [], [chance(0.3, status("status:regeneration", 1, 300))]),
    ("herd_grazer", "食草者", "进食时回复 2 点生命。",
     "on_eat", [], [heal(2)]),
    ("herd_stamina", "耐力", "每秒回复 0.5 点生命,最大生命 +5。",
     "stat_mod", [], [add("hp_regen", 0.5), add("hp_max", 5)]),
    ("herd_wild_instinct", "野性直觉", "血量低于 30% 时,受伤有 25% 概率移速 +0.05(6 秒)。",
     "on_damaged", [lt("hp_pct_lt", 30)], [chance(0.25, add("movement_speed", 0.05, 180))]),
    ("herd_herd_guard", "群护", "受伤时 20% 概率护甲 +0.5(6 秒)。",
     "on_damaged", [], [chance(0.2, add("armor", 0.5, 180))]),
    ("herd_calm_beast", "安抚", "繁殖时 25% 概率回复 5 点生命。",
     "on_breed", [], [chance(0.25, heal(5))]),

    # ==================== 经济 12 ====================
    ("econ_haggler", "讨价", "幸运 +0.08,技能蓝耗 ×0.95。",
     "stat_mod", [], [add("luck", 0.08), buff("cost_mod", 0.95)]),
    ("econ_merchant_eye", "商人之眼", "交易后幸运 +0.1(20 秒)。",
     "on_trade", [], [add("luck", 0.1, 600)]),
    ("econ_coin_purse", "钱袋", "最大生命 +8,幸运 +0.05。",
     "stat_mod", [], [add("hp_max", 8), add("luck", 0.05)]),
    ("econ_frugal", "俭省", "技能蓝耗 ×0.92,但攻击 -1。",
     "stat_mod", [], [buff("cost_mod", 0.92), add("attack", -1)]),
    ("econ_traveling_trader", "行商", "交易时回复 2 点生命。",
     "on_trade", [], [heal(2)]),
    ("econ_bargain", "议价", "技能蓝耗 ×0.9,但移速 ×0.97。",
     "stat_mod", [], [buff("cost_mod", 0.9), mult("movement_speed", 0.97)]),
    ("econ_lucky_deal", "幸运交易", "交易后 30% 概率额外掉落概率 +30%(20 秒)。",
     "on_trade", [], [chance(0.3, buff("drop_mod", 0.3, 600))]),
    ("econ_market_sense", "市感", "交易后经验获取 ×1.05(30 秒)。",
     "on_trade", [], [buff("exp_mod", 1.05, 900)]),
    ("econ_rich_diet", "富足", "进食时 50% 概率回复 3 点生命。",
     "on_eat", [], [chance(0.5, heal(3))]),
    ("econ_appraiser", "鉴定师", "幸运 +0.12,但最大生命 -5。",
     "stat_mod", [], [add("luck", 0.12), add("hp_max", -5)]),
    ("econ_caravan", "商队", "最大生命 +12,但移速 ×0.98。",
     "stat_mod", [], [add("hp_max", 12), mult("movement_speed", 0.98)]),
    ("econ_tip_jar", "小费罐", "交易后 20% 概率幸运 +0.05(40 秒)。",
     "on_trade", [], [chance(0.2, add("luck", 0.05, 1200))]),

    # ==================== 科技 12 ====================
    ("tech_tinkerer", "巧匠", "技能冷却 ×0.92。",
     "stat_mod", [], [buff("cooldown_reduce", 0.92)]),
    ("tech_efficient_cast", "惜元诀", "技能蓝耗 ×0.9,最大法力 +10。",
     "stat_mod", [], [buff("cost_mod", 0.9), add("mp_max", 10)]),
    ("tech_focus", "专注", "最大法力 +15,技能蓝耗 ×0.95。",
     "stat_mod", [], [add("mp_max", 15), buff("cost_mod", 0.95)]),
    ("tech_quick_study", "颖悟", "经验获取 ×1.12,但最大生命 -8。",
     "stat_mod", [], [buff("exp_mod", 1.12), add("hp_max", -8)]),
    ("tech_scholar", "博闻", "经验获取 ×1.1,但攻速 ×0.95。",
     "stat_mod", [], [buff("exp_mod", 1.1), buff("attack_speed_mod", 0.95)]),
    ("tech_arcane_flow", "奥流", "施放技能后蓝耗 ×0.8(10 秒)。",
     "on_cast", [], [buff("cost_mod", 0.8, 300)]),
    ("tech_haste", "疾速", "施放技能后冷却 ×0.85(10 秒)。",
     "on_cast", [], [buff("cooldown_reduce", 0.85, 300)]),
    ("tech_mana_battery", "聚灵玉匣", "最大法力 +20、每秒回复 0.6 点法力,但最大生命 -10。",
     "stat_mod", [], [add("mp_max", 20), add("mp_regen", 0.6), add("hp_max", -10)]),
    ("tech_precision", "精工", "暴击率 +3%,技能冷却 ×0.95。",
     "stat_mod", [], [buff("crit_mod", 0.03), buff("cooldown_reduce", 0.95)]),
    ("tech_self_repair", "自愈", "施放技能后 20% 概率回复 2 点生命。",
     "on_cast", [], [chance(0.2, heal(2))]),
    ("tech_spell_armor", "术甲", "抗性 +0.8、护甲 +0.4。",
     "stat_mod", [], [add("resist", 0.8), add("armor", 0.4)]),
    ("tech_night_owl", "夜行客", "夜晚每秒回复 0.5 点法力。",
     "on_tick", [night()], [add("mp_regen", 0.5, 120)]),

    # ==================== 纯负面诅咒 6(变异来源) ====================
    ("curse_weak_arms", "虚弱之臂", "攻击 -2。",
     "stat_mod", [], [add("attack", -2)]),
    ("curse_brittle_bones", "脆骨", "最大生命 -15。",
     "stat_mod", [], [add("hp_max", -15)]),
    ("curse_slow_blood", "血流迟缓", "移速 ×0.9,攻速 ×0.95。",
     "stat_mod", [], [mult("movement_speed", 0.9), buff("attack_speed_mod", 0.95)]),
    ("curse_dull_senses", "感官迟钝", "幸运 -0.15。",
     "stat_mod", [], [add("luck", -0.15)]),
    ("curse_fragile_mind", "心智脆弱", "最大法力 -15,技能蓝耗 ×1.1。",
     "stat_mod", [], [add("mp_max", -15), buff("cost_mod", 1.1)]),
    ("curse_heavy_limbs", "沉重四肢", "移速 ×0.88。",
     "stat_mod", [], [mult("movement_speed", 0.88)]),
]

DIRECTIONS = {
    "combat": "combat",
    "gather": "gather",
    "farm": "farm",
    "herd": "herd",
    "econ": "economy",
    "tech": "tech",
    "curse": "combat",
}

# 纯负面条目挂 mutation:curse;其余挂 talent:content(天赋池)
CURSE_SLUGS = {"curse_weak_arms", "curse_brittle_bones", "curse_slow_blood",
               "curse_dull_senses", "curse_fragile_mind", "curse_heavy_limbs"}


def direction_of(slug):
    return DIRECTIONS[slug.split("_")[0]]


def build(slug, name, desc, trigger, conds, effects, handle):
    return {
        "id": "passive:" + slug,
        "handle": handle,
        "name_key": "passive." + slug,
        "description": desc,
        "source": CURSE if slug in CURSE_SLUGS else TALENT,
        "trigger": trigger,
        "priority": 100,
        "conditions": conds,
        "effects": effects,
        "direction": direction_of(slug),
    }


BALANCE_OVERRIDES = {'combat_berserker': ('受伤且血量低于 40% 时,攻击 +6 持续 10 秒。', [{'primitive': 'stat_add', 'stat': 'attack', 'value': '6', 'duration_ticks': 300}]), 'combat_cold_blood': ('暴击率 +6%,但出手更慢(攻速 ×0.97)。', [{'primitive': 'crit_mod', 'value': '0.06'}, {'primitive': 'attack_speed_mod', 'value': '0.97'}]), 'combat_deadly_eye': ('暴击率 +8%、暴伤 +0.15,但经验获取 ×0.98。', [{'primitive': 'crit_mod', 'value': '0.08'}, {'primitive': 'stat_add', 'stat': 'crit_mult', 'value': '0.15'}, {'primitive': 'exp_mod', 'value': '0.98'}]), 'combat_heavy_hand': ('攻击 +5,但攻速 ×0.95。', [{'primitive': 'stat_add', 'stat': 'attack', 'value': '5'}, {'primitive': 'attack_speed_mod', 'value': '0.95'}]), 'combat_iron_skin': ('皮糙肉厚,护甲 +2,但脚步更沉(移速 ×0.97)。', [{'primitive': 'stat_add', 'stat': 'armor', 'value': '2'}, {'primitive': 'stat_mult', 'stat': 'movement_speed', 'value': '0.97'}]), 'combat_riposte': ('受伤时有 10% 伤害反弹给攻击者,但最大生命 -5。', [{'primitive': 'stat_add', 'stat': 'reflect', 'value': '0.1'}, {'primitive': 'stat_add', 'stat': 'hp_max', 'value': '-5'}]), 'combat_swift_blade': ('攻速 ×1.15。', [{'primitive': 'attack_speed_mod', 'value': '1.15'}, {'primitive': 'stat_add', 'stat': 'attack', 'value': '0'}]), 'combat_undying': ('最大生命 +35,但最大法力 -5。', [{'primitive': 'stat_add', 'stat': 'hp_max', 'value': '35'}, {'primitive': 'stat_add', 'stat': 'mp_max', 'value': '-5'}]), 'econ_haggler': ('幸运 +0.1,技能蓝耗 ×0.93。', [{'primitive': 'stat_add', 'stat': 'luck', 'value': '0.1'}, {'primitive': 'cost_mod', 'value': '0.93'}]), 'farm_green_thumb': ('收获时回复 4 点生命。', [{'primitive': 'heal', 'value': '4'}]), 'gather_keen_eye': ('幸运 +0.15(稀有掉落权重更高)。', [{'primitive': 'stat_add', 'stat': 'luck', 'value': '0.15'}]), 'gather_lucky_find': ('额外掉落概率 +16%,幸运 +0.08。', [{'primitive': 'drop_mod', 'value': '0.16'}, {'primitive': 'stat_add', 'stat': 'luck', 'value': '0.08'}]), 'gather_nimble': ('移速 ×1.08。', [{'primitive': 'stat_mult', 'stat': 'movement_speed', 'value': '1.08'}, {'primitive': 'stat_add', 'stat': 'hp_max', 'value': '0'}]), 'gather_tireless': ('每秒回复 0.6 点生命。', [{'primitive': 'stat_add', 'stat': 'hp_regen', 'value': '0.6'}]), 'herd_beast_bond': ('繁殖时回复 5 点生命。', [{'primitive': 'heal', 'value': '5'}]), 'herd_stamina': ('每秒回复 0.7 点生命,最大生命 +10。', [{'primitive': 'stat_add', 'stat': 'hp_regen', 'value': '0.7'}, {'primitive': 'stat_add', 'stat': 'hp_max', 'value': '10'}]), 'tech_mana_battery': ('最大法力 +30、每秒回复 0.8 点法力,但最大生命 -5。', [{'primitive': 'stat_add', 'stat': 'mp_max', 'value': '30'}, {'primitive': 'stat_add', 'stat': 'mp_regen', 'value': '0.8'}, {'primitive': 'stat_add', 'stat': 'hp_max', 'value': '-5'}]), 'tech_night_owl': ('夜晚每秒回复 0.8 点法力。', [{'primitive': 'stat_add', 'stat': 'mp_regen', 'value': '0.8', 'duration_ticks': 120}]), 'tech_spell_armor': ('抗性 +1.2、护甲 +0.6。', [{'primitive': 'stat_add', 'stat': 'resist', 'value': '1.2'}, {'primitive': 'stat_add', 'stat': 'armor', 'value': '0.6'}]), 'tech_tinkerer': ('技能冷却 ×0.88。', [{'primitive': 'cooldown_reduce', 'value': '0.88'}])}


def main():
    os.makedirs(PASSIVE_DIR, exist_ok=True)
    os.makedirs(os.path.dirname(LANG_PATH), exist_ok=True)

    # 保留手写被动的键(boss_ogre_might 等),本脚本只覆盖自己生成的 slug。
    lang = {}
    if os.path.exists(LANG_PATH):
        try:
            with open(LANG_PATH, encoding="utf-8") as f:
                loaded = json.load(f)
            if isinstance(loaded, dict):
                lang = loaded
        except (OSError, ValueError):
            lang = {}
    seen = set()
    # 显式 handle:保留既有 data/passives 的 handle;新条目追加到 data/skills + data/passives 最大 handle 之后。
    existing = {}
    for path in glob.glob(os.path.join(PASSIVE_DIR, "*.json")):
        try:
            with open(path, encoding="utf-8") as f:
                d = json.load(f)
            existing[d["id"].split(":", 1)[-1]] = int(d["handle"])
        except Exception:
            pass
    max_handle = max(existing.values(), default=0)
    skills_dir = os.path.join(ROOT, "data", "skills")
    for path in glob.glob(os.path.join(skills_dir, "*.json")):
        try:
            with open(path, encoding="utf-8") as f:
                max_handle = max(max_handle, int(json.load(f).get("handle", 0)))
        except Exception:
            pass
    next_handle = max(132, max_handle + 1)
    sorted_slugs = sorted(slug for slug, *_ in ENTRIES)
    handle_by_slug = {}
    for slug in sorted_slugs:
        if slug in existing:
            handle_by_slug[slug] = existing[slug]
        else:
            handle_by_slug[slug] = next_handle
            next_handle += 1
    for slug, name, desc, trigger, conds, effects in ENTRIES:
        if slug in seen:
            raise SystemExit("重复 slug:" + slug)
        seen.add(slug)
        data = build(slug, name, desc, trigger, conds, effects, handle_by_slug[slug])
        if slug in BALANCE_OVERRIDES:
            data["description"], data["effects"] = BALANCE_OVERRIDES[slug]
        path = os.path.join(PASSIVE_DIR, slug + ".json")
        with open(path, "w", encoding="utf-8", newline="\n") as f:
            json.dump(data, f, ensure_ascii=False, indent=2)
            f.write("\n")
        lang["passive:" + slug] = name

    with open(LANG_PATH, "w", encoding="utf-8", newline="\n") as f:
        json.dump(dict(sorted(lang.items())), f, ensure_ascii=False, indent=2)
        f.write("\n")

    by_dir = {}
    for slug, *_ in ENTRIES:
        by_dir[direction_of(slug)] = by_dir.get(direction_of(slug), 0) + 1
    print("生成 %d 个被动 → %s" % (len(ENTRIES), PASSIVE_DIR))
    print("方向分布:" + ", ".join("%s %d" % (k, by_dir[k]) for k in sorted(by_dir)))
    print("中文名 → %s" % LANG_PATH)


if __name__ == "__main__":
    main()
