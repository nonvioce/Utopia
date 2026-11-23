# 05 · 内容数据表 Schema

> **打磨阶段提示（2026-10-30）**：本文是设计稿，字段可能落后于实现；**现行 as-built 字段以 `../数据驱动配置手册.md` 为准**，新增/修改内容表前先读该手册。

> v0.3 同步（2026-10-23）：各内容表新增 `direction` 方向标签；物品四分类（main_category+tags）；新增 gatherables 表与 `knowledge/fusions.json` 融合规则表；StatKey 增 luck；quests 增动态模板。

全部内容走 JSON 数据表（架构 ADR-0008/0013）。本文件定义每种表的字段与校验规则。目标是：**新增种族/职业/作物/机器/任务/被动/融合规则 = 只加 JSON，零代码**（架构 1.3 目标 3、QA-MAINT-001/003/004）。

## 5.1 data/ 目录结构

```
data/
  races/*.json  classes/*.json  talents/*.json  skills/*.json
  passives/*.json  statuses/*.json  items/*.json  recipes/*.json
  knowledge/*.json（条目 + 融合规则 fusions.json）  gatherables/*.json  crops/*.json
  genes/*.json  machines/*.json  quests/*.json  biomes/*.json  mutations/*.json
  loot_tables/*.json
  curves/*.json  economy/*.json  weather.json  world_options.json  constants.json
```

- 一文件一条目；`id` 带命名空间前缀（`race:orc`、`class:berserker`、`passive:berserker_rage`…）。
- 数值字段允许字符串小数（`"0.5"`），ContentDB 用 decimal 精确解析为 Fp32（02 §2.1）。
- 全部 ID 引用由 ContentDB 校验器在启动与 CI 双重检查（02 §2.6）。

## 5.2 各表字段

### races 种族

| 字段 | 类型 | 必填 | 说明 |
|---|---|---|---|
| id | string | ✓ | `race:*` |
| name_key | string | ✓ | 本地化键 |
| stat_base | {strength, agility, intellect, constitution: int} | ✓ | 基础主属性 |
| passives | string[] | ✓ | 种族被动（必带，可多条，允许负面——架构 4.2） |
| egg_laying | bool | ✓ | 卵生/胎生，种族特性（架构 8.2 已确认） |
| evolution_tree | {branches: [{node_id, name_key, passives[], requirements[]}]} | — | 种族进化树（草案） |
| trait_categories | string[] | ✓ | 跨种族遗传的位点兼容分类（GeneticsEngine 映射用） |
| initial_skills | string[] | — | 初始技能 |
| ai_brains | string[] | ✓ | NPC 该种族的可用 AI 大脑（AICore） |
| direction | enum: gather / farm / herd / combat / economy / tech | — | 方向标签（v0.3 ADR-0015）；中立种族可空 |
| player_selectable | bool | — | 玩家新建存档时可选（主菜单开档界面）；缺省 false |
| description | string | — | 开档界面的种族介绍文本 |
| max_chase_distance | int | — | 野生怪最大追击距离（格，距巢穴；0 = 不限）；宠物/NPC 不适用 |

### classes 职业

| 字段 | 类型 | 必填 | 说明 |
|---|---|---|---|
| id / name_key | string | ✓ | `class:*` |
| stat_growth | {per_level: {…}} | ✓ | 升级成长 |
| exp_curve | string | ✓ | 引用 curves 条目 |
| skill_slots | string[] | ✓ | 职业技能组（MOBA 技能轨之一） |
| passives | string[] | ✓ | 职业技能被动 |
| talent_pool | string[] | — | 转职可选方向（架构 4.3 已确认转职多选） |
| job_tasks | string[] | ✓ | NPC 自主行为能力（farm/hunt/trade…） |
| direction | enum(6) | — | 方向标签（v0.3）；中立可空 |
| player_selectable | bool | — | 玩家新建存档时可选（主菜单开档界面）；缺省 false |
| description | string | — | 开档界面的职业介绍文本 |

### talents 天赋（额外/Boss 天赋，架构 4.4/4.5）

| 字段 | 类型 | 必填 | 说明 |
|---|---|---|---|
| id / name_key | string | ✓ | `talent:*` |
| source | enum: boss / special | ✓ | Boss 天赋（主线随机获取）/ 特殊人物天赋（稀有物品获取） |
| passives | string[] | ✓ | 天赋承载的被动列表 |
| exclusive_with | string[] | — | 互斥天赋 |
| direction | enum(6) | — | 方向标签（v0.3）；中立可空 |

### skills 主动技能（架构 2.2 双技能轨：职业 + 武器）

| 字段 | 类型 | 必填 | 说明 |
|---|---|---|---|
| id / name_key | string | ✓ | `skill:*` |
| cooldown_ticks | int | ✓ | 冷却（tick） |
| mana_cost | Fp32 | ✓ | 蓝耗 |
| cast_time_ticks | int | — | 0 = 瞬发 |
| targeting | enum: self / direction / locked / area | ✓ | 指向性/锁定/范围 |
| range_cells | int | — | 射程（格） |
| projectile | {speed, sprite_ref} | — | 投射物技能 |
| effects | Effect[] | ✓ | **与被动共用效果列表结构**（见 5.3） |
| conditions | Condition[] | — | 施放条件（同被动条件 DSL） |
| upgrade_levels | [{level, effects_add[]}] | — | 技能等级成长 |
| direction | enum(6) | — | 方向标签（v0.3，技能熟练度聚合进方向进度）；中立可空 |

### passives 被动技能（完整 DSL，架构 ADR-0013 —— 本表为权威规范）

```json
{
  "id": "passive:berserker_rage",
  "name_key": "passive.berserker.rage",
  "source": "class:berserker",
  "trigger": "on_damaged",
  "priority": 100,
  "conditions": [{ "op": "hp_pct_lt", "value": 30 }],
  "effects": [
    { "primitive": "stat_mult", "stat": "attack", "value": "1.2" },
    { "primitive": "apply_status", "status": "status:rage", "duration_ticks": 300 }
  ]
}
```

| 字段 | 类型 | 必填 | 说明 |
|---|---|---|---|
| id / name_key | string | ✓ | `passive:*`，前缀须与 source 主体匹配（`class:berserker` → `passive:berserker_*`） |
| source | string | ✓ | 六来源：`class:` / `race:` / `talent:` / `weapon:` / `boss:` / `mutation:` |
| trigger | enum(16) | ✓ | `stat_mod`（静态型→修饰器栈）或事件型/周期型触发点（01 §1.7 映射表） |
| priority | int | ✓ | 同触发点求值顺序第一键（第二键 = id 字典序），架构 ADR-0013 |
| conditions | Condition[] | — | 条件 DSL，见下 |
| effects | Effect[] | ✓ | 效果列表，见下 |
| direction | enum(6) | — | 方向标签（v0.3）；中立可空 |

**条件 DSL（Condition）**：

| op | 参数 | 说明 |
|---|---|---|
| hp_pct_lt / hp_pct_gt | value | 目标血量百分比（Fp32） |
| mp_pct_lt / mp_pct_gt | value | 蓝量百分比 |
| distance_lt | value | 与来源实体距离（格） |
| random_p | value | 概率条件（走来源实体 RNG 流） |
| has_status / status_stacks | status, stacks? | 状态检查 |
| is_race / is_class / is_faction | value | 目标身份检查 |
| cooldown_ready | skill | 指定技能冷却就绪 |
| time_of_day / season | value | 时机检查 |

**效果列表（Effect）**：`{primitive, 参数…}`，原语全集见 03 §EffectPrimitives（约 24 个），与主动技能共用。

**被动校验规则（ContentDB 强制）**：
1. trigger 必须存在于触发点枚举；2. 每个 primitive 及参数必须过原语注册表的参数校验；3. `stat_mod` 静态被动禁止携带事件型原语（control/displace/summon/revive 等）；4. 同 source 主体下被动 ID 前缀匹配；5. 概率 0-1、priority 整数域、duration ≥0；6. 条件引用的 status/skill 必须存在。

### statuses 状态效果

| 字段 | 类型 | 必填 | 说明 |
|---|---|---|---|
| id / name_key | string | ✓ | `status:*` |
| max_stacks | int | ✓ | 层数上限 |
| stack_rule | enum: refresh / replace / independent | ✓ | 重复施加规则（03 §StatusEffectStack） |
| duration_ticks | int | ✓ | 0 = 永久（手动移除） |
| tick_effects | Effect[] | — | 每 tick 效果（dot/hot） |
| stat_mods | [{stat, add?, mult?}] | — | 携带的属性修正（进修饰器栈） |
| shield_per_stack | Fp32 | — | 每层护盾量（03 §3.4 ShieldPerStack） |
| conflict_group | string | — | 冲突组互斥（如"减速"组） |
| control_type | enum: stun / slow / root / none | ✓ | 控制类型（免疫状态检查用） |

### items 物品/装备/部件（架构五）

| 字段 | 类型 | 必填 | 说明 |
|---|---|---|---|
| id / name_key | string | ✓ | `item:*` |
| main_category | enum: equipment / tool / consumable / placeable | ✓ | 互斥主类（v0.3 已确认：装备/工具/消耗品/可放置） |
| tags | string[] | — | 用途标签：edible/throwable/fuel/interactable/capture/currency…；可放置方块是否可交互由 `interactable` 标签决定（v0.3 已确认不再二分） |
| direction | enum(6) | — | 方向标签（v0.3）；中立可空 |
| stack_size | int | ✓ | 堆叠上限 |
| equip_slot | enum: weapon / armor / accessory / none | ✓ | 装备槽（非装备=none） |
| block_id | string | 仅 placeable | 放置后对应的地形 ID（MC 式方块入世界格，0x110 应用） |
| interact_kind | enum: container / crafter / bed / machine / none | — | 交互类型（表现层按此注册交互逻辑；需带 interactable 标签） |
| material | string | — | 部件材料（匠魂式材料差异） |
| stat_contrib | [{stat, add?, mult?}] | — | 装备属性 → 0x101 |
| weapon_skills | string[] | — | 武器专属技能（第二技能轨） |
| knowledge_req | string | — | 使用需解锁的知识 |
| price_base | Fp32 | ✓ | 物价基准 |
| capture_power | int | — | 抓捕道具强度（抓捕道具 = tool 主类 + capture 标签） |
| usable | {effects: Effect[], on_use} | — | 消耗品效果（药/食物） |

### recipes 配方

| 字段 | 类型 | 必填 | 说明 |
|---|---|---|---|
| id | string | ✓ | `recipe:*` |
| inputs | [{item, count}] | ✓ | 材料（含材料差异占位符） |
| output | {item, count} | ✓ | 产物 |
| station | string | — | 工作站（锻造台/合成台…） |
| knowledge_req | string | — | 知识解锁（KnowledgeGate） |
| time_ticks | int | ✓ | 制作时长 |
| direction | enum(6) | — | 方向标签（v0.3）；中立可空 |

### knowledge 知识条目（架构 5.2 四途径已确认）

| 字段 | 类型 | 必填 | 说明 |
|---|---|---|---|
| id / name_key | string | ✓ | `knowledge:*` |
| unlock_paths | [{type: book / proficiency / npc / quest, param}] | ✓ | 四途径；**第五途径（方向融合）不在本表定义，见 `knowledge/fusions.json`（v0.3）** |
| directions | string[] | — | 跨界融合知识的方向对标记（1-2 个，v0.3） |
| recipes_unlocked | string[] | — | 解锁的配方 |

**knowledge/fusions.json 融合规则表（v0.3，ADR-0015）**：

| 字段 | 类型 | 必填 | 说明 |
|---|---|---|---|
| id | string | ✓ | `fusion:*` |
| dir_a / dir_b | enum(6) | ✓ | 方向对（无序；校验器按（a,b）去重） |
| min_a / min_b | int | ✓ | 双方方向进度阈值（熟练度点数，≥0） |
| unlock_knowledge | string | ✓ | 达阈值自动解锁的知识 ID（0x163 source=fusion） |

**方向标签约定（v0.3）**：上列各表新增 `direction` 字段（可空=中立）；未列出的表方向自明不设字段——crops→farm、machines→tech、gatherables→gather、loot_tables→中立。

### crops 作物（架构七）

| 字段 | 类型 | 必填 | 说明 |
|---|---|---|---|
| id / name_key | string | ✓ | `crop:*` |
| gene_table | string | ✓ | 引用 genes 物种基因表 |
| growth_stages | [{stage_ticks, sprite_ref}] | ✓ | 阶段时长与贴图 |
| yields | [{item, count_min, count_max}] | ✓ | 收获物 |
| env_requirements | {temp_range, humidity, soil} | ✓ | 环境要求（基因×环境：基因可放宽范围） |
| pest_resistance_base | Fp32 | ✓ | 基础抗虫（基因可提升） |

> **种田 v2（2026-11-16）**：本节是早期 schema。`planting_terms`、`stage_days`、`regrow_days`、品质上下限、留种/收获经验等扩展字段，以及新表 `fertilizers`、`rules/farm.json`、品质实例字段，见 `13-种田系统.md` §11；as-built 字段以 `../数据驱动配置手册.md` §3.12/§3.13a 为准。

### genes 基因表（架构 7.4/8.2 孟德尔）

| 字段 | 类型 | 必填 | 说明 |
|---|---|---|---|
| id | string | ✓ | `genes:*`（物种基因表，作物与角色共用） |
| loci | [{locus_id, name_key, alleles: [Allele], dominance, mutation_rate}] | ✓ | 位点与等位基因；dominance = 显性/隐性/共显；mutation_rate = 该位点每代变异率（GeneticsEngine 逐位点使用） |
| Allele | {id, trait_mods: [{trait, add?, mult?}]} | — | 等位基因效应 |
| trait_map | {trait → 位点集合} | ✓ | 表型性状→位点映射 |
| — | — | — | （变异率移至 loci 每位点独立配置，见上） |
| cross_compat | {species_id → {category_map}} | — | 跨种族兼容映射（同分类位点拼接） |

### machines 机器（架构 2.3 自动化）

| 字段 | 类型 | 必填 | 说明 |
|---|---|---|---|
| id / name_key | string | ✓ | `machine:*` |
| category | enum: logic / energy / pipe / crafter / farm / spawner | ✓ | 机器类别 |
| energy_io | {produce?, consume?} | — | 能源（后期能源线，架构 2.3 已确认） |
| pipe_ports | [{dir, role: in/out}] | — | 管道口 |
| logic_fn | {truth_table} | — | 逻辑电路真值表（红石式） |
| process | {inputs, outputs, duration_ticks} | — | 加工型机器 |
| farm_actions | string[] | — | 自动浇水/收获（星露谷式） |
| knowledge_req | string | — | 建造需知识 |

### quests 任务（架构 2.6 主线 + 支线）

| 字段 | 类型 | 必填 | 说明 |
|---|---|---|---|
| id / name_key | string | ✓ | `quest:*` |
| chain | enum: main / side / dynamic | ✓ | 主线（纯引导无强制，v0.3）/ 手写支线 / 动态模板（公告板/委托） |
| prerequisites | string[] | — | 前置任务（主线仅作教学顺序指引，不卡内容——v0.3） |
| stages | [{objectives: [{type: kill/collect/talk/build/reach/gather, target, count}], reward: {items[], exp, passive_id?, talent_id?}}] | ✓ | 阶段目标与奖励（**主线 Boss 天赋发放点**；objectives 增 gather 型，订阅 0x1C8，v0.3） |
| dynamic_params | {targets_pool[], count_range, npc_pool[], reward_pool[]} | 仅 dynamic | 动态任务模板参数（QuestCore 公告板每游戏日按权重抽参数刷新，v0.3） |
| npc_ref | string | — | 相关 NPC（dynamic 可为空，由 npc_pool 指定） |

### biomes 群系（架构 6.4 四大类）

| 字段 | 类型 | 必填 | 说明 |
|---|---|---|---|
| id / name_key | string | ✓ | `biome:*` |
| category | enum: temperate / extreme / special / magic | ✓ | 温带/极端/特殊/魔法污染 |
| terrain_weights | {TerrainId → weight} | ✓ | 地形生成权重 |
| climate | {temp, humidity} | ✓ | 气候（温度生存压力/作物适配） |
| palette_lut | string | — | 调色板换色 LUT【暂定】 |
| spawn_rules | [{entity, weight, conditions}] | ✓ | 刷怪规则（亮度/距离/方块条件——架构 2.3 已确认） |
| gatherable_scatter | [{gatherable_id, weight, conditions}] | — | 采集物散布规则（v0.3，WorldCore 生成时与 gatherables.scatter 合并） |
| crops_bonus | {crop → bonus} | — | 适种作物加成 |
| mutation_env | string | — | 环境变异诱因（污染/辐射） |

### mutations 变异表（架构 4.6）

| 字段 | 类型 | 必填 | 说明 |
|---|---|---|---|
| id / name_key | string | ✓ | `mutation:*` |
| trigger_category | enum: random / env / drug / heredity | ✓ | 四触发途径（已确认） |
| weight | int | ✓ | 抽取权重 |
| heredity_prob | Fp32 | ✓ | 每条变异自身的遗传概率；所有 trigger_category 均参与遗传判定（03 §3.15） |
| stat_effects | [{stat, add?, mult?}] | — | 好/坏变异 |
| passives | string[] | — | 变异承载的被动 |
| cure_item | string | — | 治疗道具（伊洛纳式） |
| direction | enum(6) | — | 方向标签（v0.3）；中立可空 |

### curves / economy 数值曲线

| 表 | 字段 | 说明 |
|---|---|---|
| curves | {id, type: exp/price/proficiency/utility, params: {a,b,c}} | 成长曲线参数（GrowthCurves） |
| economy | {item_id, base, k, min, max} | 物价供需曲线参数（PricingModel） |

### loot_tables 掉落表

| 字段 | 类型 | 必填 | 说明 |
|---|---|---|---|
| id | string | ✓ | `loot:*` |
| entries | [{item_id, weight, count_min, count_max, rare, conditions[], nested_table}] | ✓ | 对应 03 §3.12 LootEntry；嵌套深度 ≤3 且无环（校验器保证） |

### gatherables 采集物（v0.3 新增，内容设计第七章）

| 字段 | 类型 | 必填 | 说明 |
|---|---|---|---|
| id / name_key | string | ✓ | `gatherable:*` |
| category | enum: renewable / vein | ✓ | 可再生散布类（定时再生、可种子化）/ 不可再生矿脉类 |
| terrain_id | string | ✓ | 散布时写入世界格的地形 ID（WorldCore 生成与 0x110 恢复共用） |
| scatter | [{biome, weight, density, conditions[]}] | ✓ | 区块生成散布规则（与 biomes.gatherable_scatter 权重合并） |
| tool_requirement | {tool_tier, item_id?} | — | 空 = 徒手可采；高级资源需工具等级（IItemQuery 校验） |
| proficiency_req | int | — | 采集熟练度门槛 |
| loot_table | string | ✓ | 产出掉落表（loot_tables 引用；luck 作用见 03 §3.12） |
| respawn_ticks | int | 仅 renewable | 再生时长（tick）；vein = 不复生（GatheringCore 不写再生计时） |
| seed_item | string | — | 种子化产物（农业×采集融合知识解锁后掉落） |

### weather.json 天气转移矩阵

| 字段 | 类型 | 必填 | 说明 |
|---|---|---|---|
| matrix | {season → {climate_band → {weather → [4 态概率]}}} | ✓ | 1 tick 马尔可夫转移矩阵，每行和为 10000（03 §3.14 Advance 使用） |

### 代码级枚举表（非 JSON，供 ContentDB 校验引用）

**StatKey 统一枚举**（属性键唯一真源，statuses/skills/passives/equipment/mutations/curves 共用）：`strength, agility, intellect, constitution, hp_max, mp_max, attack, defense, attack_speed, crit, lifesteal, reflect, cooldown_mult, cost_mult, damage_out, drop_rate, luck, exp_rate, movement_speed, exp, proficiency`——前 4 主属性 + 衍生属性 + 修正项 + 进度资源；`luck`（v0.3 新增，衍生属性，仅影响掉落稀有件权重，03 §3.12）；新增须经深度审查。

**TimerId 段**（03 §3.3）：1-8 引擎内建（Cooldown/BreedCooldown/Tame/DiseaseIncubation/MachineCycle/CropStage/ImmunityWindow/EscapeCooldown）；0x0100+ 由 ContentDB 按需分配、全局唯一。

### world_options.json 开档选项（架构 4.7 已确认）

```json
{
  "difficulty_presets": [
    { "id": "normal", "survival_mult": "1.0", "monster_strength": "1.0", "ironman": false },
    { "id": "hardcore", "survival_mult": "1.5", "monster_strength": "1.3", "ironman": true }
  ],
  "lock_rules": { "ironman": "on_first_save", "survival_mult": "never" }
}
```

开档时写入存档 save_info；锁定规则：`on_first_save`（首次存档后锁定）/ `never`（随时可改）。

### constants.json 全局常量

```json
{ "ticks_per_second": 30, "ticks_per_day": 36000, "season_len_days": 10,
  "chunk_size": 32, "region_chunks": 16, "load_radius_chunks": 8,
  "max_passives_per_entity": 20, "max_event_depth": 3 }
```

## 5.3 校验规则引擎（ContentDB Validator，02 §2.6）

优先级从高到低，全部错误累积输出（一次报全，不带错运行）：

1. JSON 语法 + schema 字段类型校验；
2. ID 前缀与唯一性；
3. 引用完整性（被动/技能 → status/item/skill/recipe/quest/gene 全链路；融合规则 → dir 枚举合法与 unlock_knowledge 存在、方向对无序去重；gatherables → terrain_id/loot_table 存在）；
4. 触发点/原语/条件 op 枚举合法性 + 原语参数域；
5. 数值范围与互斥规则（静态被动禁事件原语）；
6. 同 source 前缀约定。

**CI 用法**：`dotnet run --project tools/content-validate -- --data data/`（无头，退出码非 0 = 构建失败）。新增一张表条目后必须能通过——这是 QA-MAINT-001/003 的机器形态。
