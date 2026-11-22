using System.Collections.Generic;
using SimCore.Infra;

namespace SimCore.Content
{
    /// <summary>
    /// ContentDB 校验规则引擎(02 §2.6 / 05 §5.3):跨表与语义规则,错误全量累积。
    /// 启动与 CI 无头校验器(`tools/content-validate`)共用同一代码路径——
    /// 新增一张表条目后必须能通过,这是 QA-MAINT-001/003 的机器形态。
    ///
    /// <para>优先级从高到低(05 §5.3):语法/schema → ID 前缀与唯一性 → 引用完整性 →
    /// 触发点/原语/条件 op 枚举 + 参数域 → 数值范围与互斥 → 同 source 前缀约定。</para>
    /// </summary>
    public static class Validator
    {
        /// <summary>跨表校验(ContentDB.Load 第 5 阶段调用;v0.3 扩展新表规则)。</summary>
        public static void CheckAll(ContentDB db, List<string> errors)
        {
            CheckPassives(db, errors);
            CheckSkills(db, errors);
            CheckStatuses(db, errors);
            CheckItems(db, errors);
            CheckGatherables(db, errors);
            CheckCrops(db, errors);
            CheckGenes(db, errors);
            CheckMachines(db, errors);
            CheckQuests(db, errors);
            CheckMutations(db, errors);
            CheckRecipes(db, errors);
        }

        /// <summary>物品规则(05 items):堆叠 ≥ 1、物价 ≥ 0、可放置必须带 block_id、interact_kind 需 interactable 标签。</summary>
        private static void CheckItems(ContentDB db, List<string> errors)
        {
            for (ushort h = 1; db.TryGetItem(h, out ItemDto it); h++)
            {
                string owner = $"item#{h}";
                if (it.StackSize < 1) errors.Add($"{owner}:stack_size < 1");
                if (it.PriceBase.Raw < 0) errors.Add($"{owner}:price_base 为负");
                if (it.MainCategory == ItemCategory.Placeable && it.BlockId == 0)
                    errors.Add($"{owner}:可放置物品缺 block_id");
                if (it.InteractKind != ItemInteractKind.None && (it.Tags & ItemTags.Interactable) == 0)
                    errors.Add($"{owner}:interact_kind 需 interactable 标签");
                if (it.MainCategory == ItemCategory.Equipment && it.EquipSlot == 0)
                    errors.Add($"{owner}:装备类物品缺 equip_slot");
                if (it.MainCategory != ItemCategory.Equipment && it.EquipSlot != 0)
                    errors.Add($"{owner}:非装备物品不得配置 equip_slot");
                if (it.StatContrib.Length > 0 && it.MainCategory != ItemCategory.Equipment)
                    errors.Add($"{owner}:stat_contrib 仅允许装备类物品");
                if (it.UseEffects != null) CheckEffectRanges(it.UseEffects, owner, errors);
                if (it.Warmth < 0) errors.Add($"{owner}:warmth 为负");
            }
        }

        /// <summary>采集物规则(05 gatherables):可再生必须 respawn_ticks > 0、掉落表必须存在(构建期已查)、散布权重 ≥ 0。</summary>
        private static void CheckGatherables(ContentDB db, List<string> errors)
        {
            int grassWeight = 0;
            int stoneWeight = 0;
            for (ushort h = 1; db.TryGetGatherable(h, out GatherableDto g); h++)
            {
                string owner = $"gatherable#{h}";
                if (g.Category == GatherableCategory.Renewable && g.RespawnTicks <= 0)
                    errors.Add($"{owner}:可再生采集物 respawn_ticks 必须 > 0");
                if (g.ScatterWeight < 0) errors.Add($"{owner}:scatter_weight 为负");
                if (g.ScatterBase == GatherableScatterBase.Stone) stoneWeight += g.ScatterWeight;
                else grassWeight += g.ScatterWeight;
            }
            // 散布 = 一次 0..9999 加权抽取,同一基底权重和超过 10000 会让尾部条目永不出现。
            if (grassWeight > 10000) errors.Add($"草基底采集物散布权重和 {grassWeight} > 10000");
            if (stoneWeight > 10000) errors.Add($"石基底采集物散布权重和 {stoneWeight} > 10000");
        }

        /// <summary>作物规则:阶段 ≥ 1 且时长 ≥ 0、产物非空、环境区间合法(min ≤ max)。</summary>
        private static void CheckCrops(ContentDB db, List<string> errors)
        {
            for (ushort h = 1; db.TryGetCrop(h, out CropDto c); h++)
            {
                string owner = $"crop#{h}";
                if (c.Stages.Length < 1) errors.Add($"{owner}:无生长阶段");
                for (int i = 0; i < c.Stages.Length; i++)
                    if (c.Stages[i].StageTicks < 0) errors.Add($"{owner}:阶段 {i} 时长为负");
                if (c.Yields.Length == 0) errors.Add($"{owner}:无收获物");
                if (c.Env.TempMin.Raw > c.Env.TempMax.Raw) errors.Add($"{owner}:温度区间非法");
                if (c.Env.HumMin.Raw > c.Env.HumMax.Raw) errors.Add($"{owner}:湿度区间非法");
            }
        }

        /// <summary>基因表规则:位点 ≥ 1、每位点等位基因 ≥ 1、变异率 0-1。</summary>
        private static void CheckGenes(ContentDB db, List<string> errors)
        {
            for (ushort h = 1; db.TryGetGene(h, out GeneDto g); h++)
            {
                string owner = $"genes#{h}";
                if (g.Loci.Length < 1) errors.Add($"{owner}:无位点");
                for (int i = 0; i < g.Loci.Length; i++)
                {
                    if (g.Loci[i].Alleles.Length < 1) errors.Add($"{owner}:位点 {i} 无等位基因");
                    if (g.Loci[i].MutationRate.Raw < 0 || g.Loci[i].MutationRate.Raw > Fp32.OneRaw)
                        errors.Add($"{owner}:位点 {i} 变异率越界");
                }
            }
        }

        /// <summary>机器规则:加工机必须有 process、时长 ≥ 1。</summary>
        private static void CheckMachines(ContentDB db, List<string> errors)
        {
            for (ushort h = 1; db.TryGetMachine(h, out MachineDto m); h++)
            {
                string owner = $"machine#{h}";
                if (m.Category == MachineCategory.Crafter && (m.Process == null || m.Process.Value.DurationTicks < 1))
                    errors.Add($"{owner}:加工机缺 process");
                if (m.Category == MachineCategory.Spawner && m.SpawnRaceRef == 0)
                    errors.Add($"{owner}:刷怪塔缺 spawn_race");
                if (m.Category == MachineCategory.Farm && m.FarmActions == MachineFarmActions.None)
                    errors.Add($"{owner}:农业机缺 farm_actions");
                if (m.Category == MachineCategory.Logic && m.LogicRole == LogicRole.None)
                    errors.Add($"{owner}:逻辑机缺 logic_fn.role");
                if (m.Category == MachineCategory.Movement && m.LogicRole != LogicRole.None)
                    errors.Add($"{owner}:活塞不应配置 logic_fn.role(由信号驱动)");
                if (m.Category == MachineCategory.Wire && m.LogicRole != LogicRole.None)
                    errors.Add($"{owner}:信号线不应配置 logic_fn.role");
            }
        }

        /// <summary>任务规则:阶段 ≥ 1、每阶段目标 ≥ 1、目标数量 ≥ 1。</summary>
        private static void CheckQuests(ContentDB db, List<string> errors)
        {
            for (ushort h = 1; db.TryGetQuest(h, out QuestDto q); h++)
            {
                string owner = $"quest#{h}";
                if (q.Stages.Length < 1) errors.Add($"{owner}:无阶段");
                for (int s = 0; s < q.Stages.Length; s++)
                {
                    if (q.Stages[s].Objectives.Length < 1) errors.Add($"{owner}:阶段 {s} 无目标");
                    for (int i = 0; i < q.Stages[s].Objectives.Length; i++)
                        if (q.Stages[s].Objectives[i].Count < 1)
                            errors.Add($"{owner}:阶段 {s} 目标 {i} 数量 < 1");
                }
            }
        }

        /// <summary>变异规则:权重 ≥ 0、遗传概率 0-1。</summary>
        private static void CheckMutations(ContentDB db, List<string> errors)
        {
            for (ushort h = 1; db.TryGetMutation(h, out MutationDto m); h++)
            {
                string owner = $"mutation#{h}";
                if (m.Weight < 0) errors.Add($"{owner}:weight 为负");
                if (m.HeredityProb.Raw < 0 || m.HeredityProb.Raw > Fp32.OneRaw)
                    errors.Add($"{owner}:heredity_prob 越界");
                if (m.HpBelowPercent < 0 || m.HpBelowPercent > 100)
                    errors.Add($"{owner}:condition.hp_below_percent 越界(0-100)");
                if (m.ReachBonus < 0)
                    errors.Add($"{owner}:reach_bonus 为负");
            }
        }

        /// <summary>配方规则:输入非空、数量 ≥ 1、时长 ≥ 0。</summary>
        private static void CheckRecipes(ContentDB db, List<string> errors)
        {
            for (ushort h = 1; db.TryGetRecipe(h, out RecipeDto r); h++)
            {
                string owner = $"recipe#{h}";
                if (r.Inputs.Length == 0) errors.Add($"{owner}:无输入材料");
                for (int i = 0; i < r.Inputs.Length; i++)
                    if (r.Inputs[i].Count < 1) errors.Add($"{owner}:输入 {i} 数量 < 1");
                if (r.TimeTicks < 0) errors.Add($"{owner}:time_ticks 为负");
            }
        }

        /// <summary>被动规则(05 §5.2 被动校验规则 1-6;统一技能表中 kind != active 的条目)。</summary>
        private static void CheckPassives(ContentDB db, List<string> errors)
        {
            // 枚举统一技能表:经句柄 1..N 探测(句柄序 = 显式 handle,确定性)
            for (ushort h = 1; db.TryGetSkill(h, out SkillDto skill); h++)
            {
                if (skill.Kind == SkillKind.Active) continue;
                string owner = $"passive#{h}";

                // 规则 3:stat_mod 静态被动禁止携带事件型原语
                if (skill.Trigger == TriggerPoint.StatMod)
                {
                    for (int i = 0; i < skill.Effects.Length; i++)
                    {
                        if (!IsStaticPrimitive(skill.Effects[i].Primitive))
                            errors.Add($"{owner}:stat_mod 静态被动携带事件型原语 {skill.Effects[i].Primitive}(规则 3)");
                    }
                }

                // 规则 5:概率 0-1、duration ≥ 0、priority 整数域(priority 已为 int,域校验略)
                CheckEffectRanges(skill.Effects, owner, errors);
                if (skill.Conditions != null)
                {
                    for (int i = 0; i < skill.Conditions.Length; i++)
                    {
                        ConditionSpec c = skill.Conditions[i];
                        if (c.Op == ConditionOp.RandomP && (c.Value.Raw < 0 || c.Value.Raw > Fp32.OneRaw))
                            errors.Add($"{owner}:random_p 概率越界 {c.Value}");
                    }
                }
            }
        }

        /// <summary>技能规则:等级/费用/数值域 + 主动技能冷却/蓝耗/射程。</summary>
        private static void CheckSkills(ContentDB db, List<string> errors)
        {
            for (ushort h = 1; db.TryGetSkill(h, out SkillDto s); h++)
            {
                string owner = $"skill#{h}";
                if (s.BaseMaxLevel < 1 || s.BaseMaxLevel > 6)
                    errors.Add($"{owner}:base_max_level 越界 {s.BaseMaxLevel}(1..6)");
                if (s.LevelValues != null && s.LevelValues.Length != s.BaseMaxLevel)
                    errors.Add($"{owner}:levels 长度 {s.LevelValues.Length} != base_max_level {s.BaseMaxLevel}");
                if (s.LevelCosts != null && s.LevelCosts.Length < s.BaseMaxLevel - 1)
                    errors.Add($"{owner}:level_costs 长度 {s.LevelCosts.Length} < {s.BaseMaxLevel - 1}");
                if (s.LevelCosts != null)
                    for (int i = 0; i < s.LevelCosts.Length; i++)
                        if (s.LevelCosts[i] < 1) errors.Add($"{owner}:level_costs[{i}] < 1");
                if (s.Kind == SkillKind.Active)
                {
                    if (s.CooldownTicks < 0) errors.Add($"{owner}:cooldown_ticks 为负");
                    if (s.ManaCost.Raw < 0) errors.Add($"{owner}:mana_cost 为负");
                    if (s.RangeCells < 0) errors.Add($"{owner}:range_cells 为负");
                }
                CheckEffectRanges(s.Effects, owner, errors);
            }
        }

        /// <summary>状态规则:max_stacks ≥ 1、duration ≥ 0。</summary>
        private static void CheckStatuses(ContentDB db, List<string> errors)
        {
            for (ushort h = 1; db.TryGetStatus(h, out StatusDto s); h++)
            {
                string owner = $"status#{h}";
                if (s.MaxStacks < 1) errors.Add($"{owner}:max_stacks < 1");
                if (s.DurationTicks < 0) errors.Add($"{owner}:duration_ticks 为负");
                if (s.TickEffects != null) CheckEffectRanges(s.TickEffects, owner, errors);
            }
        }

        /// <summary>效果参数域检查(递归子效果):概率 0-1、duration ≥ 0。</summary>
        private static void CheckEffectRanges(EffectSpec[] effects, string owner, List<string> errors)
        {
            for (int i = 0; i < effects.Length; i++)
            {
                EffectSpec e = effects[i];
                if (e.Primitive == EffectPrimitive.Chance && (e.Value.Raw < 0 || e.Value.Raw > Fp32.OneRaw))
                    errors.Add($"{owner}:chance 概率越界 {e.Value}");
                if (e.DurationTicks < -1)
                    errors.Add($"{owner}:duration_ticks 非法 {e.DurationTicks}");
                if (e.Children != null)
                    CheckEffectRanges(e.Children, owner, errors);
            }
        }

        /// <summary>静态被动(stat_mod)允许的原语:纯修饰器类,不产生事件副作用(05 规则 3)。</summary>
        private static bool IsStaticPrimitive(EffectPrimitive primitive) => primitive switch
        {
            EffectPrimitive.StatAdd or EffectPrimitive.StatMult or EffectPrimitive.DamageMod
                or EffectPrimitive.CooldownReduce or EffectPrimitive.CostMod or EffectPrimitive.DropMod
                or EffectPrimitive.ExpMod or EffectPrimitive.Lifesteal or EffectPrimitive.Reflect
                or EffectPrimitive.CritMod or EffectPrimitive.AttackSpeedMod
                or EffectPrimitive.FlagSet => true,
            _ => false,
        };
    }
}
