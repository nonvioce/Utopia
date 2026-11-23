using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using SimCore.Components;
using SimCore.Infra;
using SimCore.Mech;

namespace SimCore.Content
{
    public sealed partial class ContentDB : IContent, IClockConfig
    {
        /// <summary>职业每级成长(M5):stat_growth.per_level 为 属性键 → 每级加值。</summary>
        private static StatModifier[] ParseClassGrowth(JsonElement e, List<string> errors, string file)
        {
            if (!e.TryGetProperty("stat_growth", out JsonElement sg) || sg.ValueKind != JsonValueKind.Object
                || !sg.TryGetProperty("per_level", out JsonElement pl) || pl.ValueKind != JsonValueKind.Object)
                return Array.Empty<StatModifier>();
            var mods = new List<StatModifier>();
            foreach (JsonProperty p in pl.EnumerateObject())
            {
                if (!StatKeys.TryGet(p.Name, out ushort key))
                {
                    errors.Add($"{file}:stat_growth 未知属性键 {p.Name}");
                    continue;
                }
                Fp32 value;
                try
                {
                    value = p.Value.ValueKind switch
                    {
                        JsonValueKind.String => Fp32.Parse(p.Value.GetString()!),
                        JsonValueKind.Number => Fp32.FromDecimal(p.Value.GetDecimal()),
                        _ => throw new FormatException(),
                    };
                }
                catch (Exception)
                {
                    errors.Add($"{file}:stat_growth.{p.Name} 不是有效数值");
                    continue;
                }
                if (value.Raw != 0) mods.Add(new StatModifier(key, value, StatMode.Add));
            }
            return mods.ToArray();
        }

        private static RawCrop? ParseCrop(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var c = new RawCrop { Id = id };
            c.GeneTable = OptString(e, "gene_table");
            c.SeedItem = OptString(e, "seed_item");
            var stages = new List<CropStageSpec>();
            if (e.TryGetProperty("growth_stages", out JsonElement arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement s in arr.EnumerateArray())
                {
                    int ticks = OptInt(s, "stage_ticks", 0);
                    int days = OptInt(s, "stage_days", 0);
                    if (ticks > 0 && days > 0)
                        errors.Add($"{file}:作物 {id} 阶段同时配置 stage_ticks 与 stage_days");
                    else if (days > 0)
                        ticks = days * SimClock.TicksPerDay;
                    stages.Add(new CropStageSpec(ticks));
                }
            }
            c.Stages = stages.ToArray();
            var yields = new List<CropYieldSpec>();
            var yieldItems = new List<string>();
            if (e.TryGetProperty("yields", out JsonElement yArr) && yArr.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement y in yArr.EnumerateArray())
                {
                    string itemStr = OptString(y, "item");
                    if (itemStr.Length == 0) errors.Add($"{file}:作物产出缺 item");
                    yieldItems.Add(itemStr);
                    yields.Add(new CropYieldSpec(0, OptInt(y, "count_min", 1), OptInt(y, "count_max", 1)));
                }
            }
            c.Yields = yields.ToArray();
            c.YieldItemIds = yieldItems.ToArray();
            if (e.TryGetProperty("env_requirements", out JsonElement env) && env.ValueKind == JsonValueKind.Object)
            {
                c.Env = new EnvRange(OptFp(env, "temp_min", Fp32.Zero, errors, file),
                    OptFp(env, "temp_max", Fp32.Zero, errors, file),
                    OptFp(env, "hum_min", Fp32.Zero, errors, file),
                    OptFp(env, "hum_max", Fp32.One, errors, file));
            }
            else
            {
                c.Env = new EnvRange(Fp32.FromInt(-100), Fp32.FromInt(100), Fp32.Zero, Fp32.One);
            }
            c.PestResistanceBase = OptFp(e, "pest_resistance_base", Fp32.Zero, errors, file);
            var terms = new List<byte>();
            if (e.TryGetProperty("planting_terms", out JsonElement termArr) && termArr.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement t in termArr.EnumerateArray())
                {
                    if (!t.TryGetInt32(out int term))
                    {
                        errors.Add($"{file}:作物 {id} planting_terms 元素不是整数");
                        continue;
                    }
                    if (term < 0 || term > 23) errors.Add($"{file}:作物 {id} planting_terms 越界 {term}");
                    else terms.Add((byte)term);
                }
            }
            c.PlantingTerms = terms.ToArray();
            c.GrowthDays = OptInt(e, "growth_days", 0);
            c.RegrowDays = OptInt(e, "regrow_days", 0);
            c.OffSeasonYieldMult = OptFp(e, "off_season_yield_mult", c.OffSeasonYieldMult, errors, file);
            c.OffSeasonQualityMult = OptFp(e, "off_season_quality_mult", c.OffSeasonQualityMult, errors, file);
            c.OffSeasonPestAdd = OptFp(e, "off_season_pest_add", c.OffSeasonPestAdd, errors, file);
            c.OffSeasonInputMult = OptFp(e, "off_season_input_mult", c.OffSeasonInputMult, errors, file);
            ParseCropExtras(e, file, id, c, errors);
            return c;
        }

        /// <summary>种田 v2 作物字段:水/稻田/品质/额外产出/留种/科属 + 范围校验。</summary>
        private static void ParseCropExtras(JsonElement e, string file, string id, RawCrop c,
            List<string> errors)
        {
            c.SuitabilityFalloffTerms = OptInt(e, "suitability_falloff_terms", 6);
            c.NeedsWatering = !e.TryGetProperty("needs_watering", out JsonElement nw)
                              || nw.ValueKind != JsonValueKind.False;
            c.IsPaddy = e.TryGetProperty("is_paddy", out JsonElement ip)
                        && ip.ValueKind == JsonValueKind.True;
            string method = OptString(e, "harvest_method");
            c.HarvestMethod = method == "scythe" ? (byte)1 : (byte)0;
            if (method.Length > 0 && method != "grab" && method != "scythe")
                errors.Add($"{file}:作物 {id} harvest_method 非法 {method}");
            c.HarvestMinQuality = (byte)Math.Clamp(OptInt(e, "harvest_min_quality", 0), 0, 3);
            c.HarvestMaxQuality = (byte)Math.Clamp(OptInt(e, "harvest_max_quality", 255), 0, 255);
            c.ExtraHarvestChance = OptFp(e, "extra_harvest_chance", Fp32.Zero, errors, file);
            c.HarvestMaxIncreasePerFarmingLevel = OptFp(e,
                "harvest_max_increase_per_farming_level", Fp32.Zero, errors, file);
            c.HarvestExp = OptInt(e, "harvest_exp", 5);
            c.SeedReturnChance = OptFp(e, "seed_return_chance", Fp32.FromRatio(3, 5), errors, file);
            c.SeedReturnMin = OptInt(e, "seed_return_min", 1);
            c.SeedReturnMax = OptInt(e, "seed_return_max", 1);
            c.Family = ParseCropFamily(OptString(e, "family"));
            ValidateCropExtras(file, id, c, errors);
        }

        private static void ValidateCropExtras(string file, string id, RawCrop c, List<string> errors)
        {
            if (c.GrowthDays < 0) errors.Add($"{file}:作物 {id} growth_days 必须 >= 0");
            if (c.RegrowDays < 0) errors.Add($"{file}:作物 {id} regrow_days 必须 >= 0");
            long totalTicks = 0;
            for (int i = 0; i < c.Stages.Length; i++) totalTicks += c.Stages[i].StageTicks;
            if (c.GrowthDays == 0 && totalTicks < SimClock.TicksPerDay)
                errors.Add($"{file}:作物 {id} 阶段合计必须 >= 1 游戏日");
            if (c.SuitabilityFalloffTerms < 1 || c.SuitabilityFalloffTerms > 12)
                errors.Add($"{file}:作物 {id} suitability_falloff_terms 必须在 1..12");
            if (c.ExtraHarvestChance.Raw < 0 || c.ExtraHarvestChance > Fp32.FromRatio(9, 10))
                errors.Add($"{file}:作物 {id} extra_harvest_chance 必须在 0..0.9");
            if (c.SeedReturnChance.Raw < 0 || c.SeedReturnChance > Fp32.FromRatio(19, 20))
                errors.Add($"{file}:作物 {id} seed_return_chance 必须在 0..0.95");
            if (c.SeedReturnMin < 0 || c.SeedReturnMax < c.SeedReturnMin)
                errors.Add($"{file}:作物 {id} seed_return_min/max 非法");
            if (c.HarvestMinQuality > 3 || (c.HarvestMaxQuality != 255 && c.HarvestMaxQuality > 3))
                errors.Add($"{file}:作物 {id} 品质上下限必须在 0..3");
            if (c.HarvestMaxQuality != 255 && c.HarvestMaxQuality < c.HarvestMinQuality)
                errors.Add($"{file}:作物 {id} harvest_max_quality < harvest_min_quality");
        }

        private static RawFertilizer? ParseFertilizer(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            if (!TryString(e, "item", out string item, errors, file)) return null;
            var f = new RawFertilizer
            {
                Id = id,
                Item = item,
                SpeedPct = OptFp(e, "speed_pct", Fp32.Zero, errors, file),
                QualityBoost = (byte)Math.Clamp(OptInt(e, "quality_boost", 0), 0, 3),
                RetainPct = OptFp(e, "retain_pct", Fp32.Zero, errors, file),
                YieldPct = OptFp(e, "yield_pct", Fp32.Zero, errors, file),
                FertilityAdd = OptFp(e, "fertility_add", Fp32.Zero, errors, file),
                DurationDays = OptInt(e, "duration_days", 0),
                ApplyAfterPlant = OptBool(e, "apply_after_plant"),
                Organic = OptBool(e, "organic"),
            };
            if (f.RetainPct.Raw < 0 || f.RetainPct > Fp32.FromRatio(9, 10))
                errors.Add($"{file}:肥料 {id} retain_pct 必须在 0..0.9");
            if (f.DurationDays < 0) errors.Add($"{file}:肥料 {id} duration_days 必须 >= 0");
            return f;
        }

        /// <summary>作物科属(轮作用):leafy/root/grain/fruit/flower;未知 = 0。</summary>
        private static byte ParseCropFamily(string text) => text switch
        {
            "leafy" => 1,
            "root" => 2,
            "grain" => 3,
            "fruit" => 4,
            "flower" => 5,
            _ => 0,
        };

        private static RawGene? ParseGene(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var g = new RawGene { Id = id };
            g.Loci = ParseGeneLoci(e, errors, file);
            var perturbs = new List<byte>();
            if (e.TryGetProperty("cross_perturb", out JsonElement pArr) && pArr.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement p in pArr.EnumerateArray())
                {
                    // 扰动率条目:整数(0-100),按其它基因表句柄下标排列(构建期契约)
                    if (p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out int v))
                        perturbs.Add((byte)Math.Clamp(v, 0, 100));
                }
            }
            g.CrossPerturb = perturbs.ToArray();
            g.CrossCompat = ParseGeneCrossCompat(e, id, errors, file);
            return g;
        }

        private static LocusDto[] ParseGeneLoci(JsonElement e, List<string> errors, string file)
        {
            var loci = new List<LocusDto>();
            if (!e.TryGetProperty("loci", out JsonElement arr) || arr.ValueKind != JsonValueKind.Array)
                return loci.ToArray();
            byte index = 0;
            foreach (JsonElement locusEl in arr.EnumerateArray())
            {
                var alleles = new List<AlleleDto>();
                if (locusEl.TryGetProperty("alleles", out JsonElement aArr) && aArr.ValueKind == JsonValueKind.Array)
                {
                    byte ai = 0;
                    foreach (JsonElement a in aArr.EnumerateArray())
                        alleles.Add(new AlleleDto(ai++, ParseAlleleMods(a, errors, file)));
                }
                string dom = OptString(locusEl, "dominance");
                byte dominance = dom switch
                {
                    "recessive" => (byte)1,
                    "codominant" => (byte)2,
                    _ => (byte)0,
                };
                Fp32 rate = OptFp(locusEl, "mutation_rate", Fp32.Zero, errors, file);
                loci.Add(new LocusDto(index++, alleles.ToArray(), dominance, rate));
            }
            return loci.ToArray();
        }

        private static StatModifier[] ParseAlleleMods(JsonElement a, List<string> errors, string file)
        {
            var mods = new List<StatModifier>();
            if (!a.TryGetProperty("trait_mods", out JsonElement mArr) || mArr.ValueKind != JsonValueKind.Array)
                return mods.ToArray();
            foreach (JsonElement m in mArr.EnumerateArray())
            {
                if (!TryString(m, "stat", out string statName, errors, file)) continue;
                if (!StatKeys.TryGet(statName, out ushort statKey))
                {
                    errors.Add($"{file}:未知属性键 {statName}");
                    continue;
                }
                Fp32 add = OptFp(m, "add", Fp32.Zero, errors, file);
                Fp32 mult = OptFp(m, "mult", Fp32.Zero, errors, file);
                if (add.Raw != 0) mods.Add(new StatModifier(statKey, add, StatMode.Add));
                if (mult.Raw != 0) mods.Add(new StatModifier(statKey, mult, StatMode.Mult));
            }
            return mods.ToArray();
        }

        private static (string, byte[])[] ParseGeneCrossCompat(JsonElement e, string id, List<string> errors, string file)
        {
            // M4 跨种族位点映射:cross_compat: [{species:"genes:x", locus_map:[0,1,...]}]
            var compat = new List<(string, byte[])>();
            if (!e.TryGetProperty("cross_compat", out JsonElement compatArr)
                || compatArr.ValueKind != JsonValueKind.Array)
                return compat.ToArray();
            foreach (JsonElement c in compatArr.EnumerateArray())
            {
                string species = OptString(c, "species");
                if (species.Length == 0)
                {
                    errors.Add($"{file}:基因表 {id} cross_compat 缺 species");
                    continue;
                }
                var map = new List<byte>();
                if (c.TryGetProperty("locus_map", out JsonElement mapArr)
                    && mapArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement m in mapArr.EnumerateArray())
                    {
                        if (m.ValueKind != JsonValueKind.Number || !m.TryGetInt32(out int v))
                        {
                            errors.Add($"{file}:基因表 {id} locus_map 含非法值");
                            map.Add(0xFF);
                            continue;
                        }
                        map.Add((byte)Math.Clamp(v, 0, 255));
                    }
                }
                if (map.Count == 0) errors.Add($"{file}:基因表 {id} cross_compat {species} 缺 locus_map");
                compat.Add((species, map.ToArray()));
            }
            return compat.ToArray();
        }

        /// <summary>解析 ports 数组(如 ["n_in","e_out"]);缺省按角色/类别在 BuildA 补。</summary>
        private static byte ParseMachinePorts(JsonElement e, string file, List<string> errors)
        {
            if (!e.TryGetProperty("ports", out JsonElement arr) || arr.ValueKind != JsonValueKind.Array)
                return 0;
            byte ports = 0;
            foreach (JsonElement p in arr.EnumerateArray())
            {
                if (p.ValueKind != JsonValueKind.String)
                {
                    errors.Add($"{file}:ports 元素必须是字符串");
                    continue;
                }
                string? name = p.GetString();
                if (name == null) continue;
                ports |= name switch
                {
                    "n_in" => MachinePorts.NIn, "n_out" => MachinePorts.NOut,
                    "e_in" => MachinePorts.EIn, "e_out" => MachinePorts.EOut,
                    "s_in" => MachinePorts.SIn, "s_out" => MachinePorts.SOut,
                    "w_in" => MachinePorts.WIn, "w_out" => MachinePorts.WOut,
                    _ => (byte)UnknownPort(name, file, errors),
                };
            }
            return ports;
        }

        private static int UnknownPort(string name, string file, List<string> errors)
        {
            errors.Add($"{file}:未知端口 {name}");
            return 0;
        }

        private static RawMachine? ParseMachine(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var m = new RawMachine { Id = id };
            m.Category = ParseEnum(e, "category", MachineCategory.Crafter, errors, file);
            if (m.Category == MachineCategory.Wire && e.TryGetProperty("energy_io", out _))
                errors.Add($"{file}:{id} 仍配置 energy_io(能源已删除)");
            m.WaterIntakeRadius = Math.Clamp(OptInt(e, "water_intake_radius", 0), 0, 16);
            m.KnowledgeReq = OptString(e, "knowledge_req");
            m.FarmRadius = OptInt(e, "farm_radius", 2);
            m.SpawnRace = OptString(e, "spawn_race");
            m.SpawnInterval = OptInt(e, "spawn_interval_ticks", 900);
            m.SpawnMax = OptInt(e, "spawn_max", 4);
            m.Interval = Math.Max(0, OptInt(e, "interval", 0));
            m.Range = Math.Max(1, OptInt(e, "range", 1));
            m.Threshold = Math.Max(1, OptInt(e, "threshold", 3)); // B4-e 计数器阈值
            m.DefaultRot = (byte)Math.Clamp(OptInt(e, "rot", 0), 0, 3);
            m.ToolTier = (byte)Math.Clamp(OptInt(e, "tool_tier", 0), 0, 3);
            m.Ports = ParseMachinePorts(e, file, errors);
            if (e.TryGetProperty("farm_actions", out JsonElement farmArr) && farmArr.ValueKind == JsonValueKind.Array)
            {
                var actions = new List<string>();
                foreach (JsonElement a in farmArr.EnumerateArray())
                    if (a.ValueKind == JsonValueKind.String) actions.Add(a.GetString()!);
                m.FarmActions = actions.ToArray();
            }
            if (e.TryGetProperty("logic_fn", out JsonElement logic) && logic.ValueKind == JsonValueKind.Object)
            {
                string role = OptString(logic, "role");
                m.LogicRole = role switch
                {
                    "switch" => LogicRole.Switch,
                    "lamp" => LogicRole.Lamp,
                    "and" => LogicRole.And,
                    "or" => LogicRole.Or,
                    "not" => LogicRole.Not,
                    "mos" => LogicRole.Mos,
                    "clock" => LogicRole.Clock,
                    "detector" => LogicRole.Detector,
                    "counter" => LogicRole.Counter,
                    _ => LogicRole.None,
                };
            }
            if (e.TryGetProperty("process", out JsonElement proc) && proc.ValueKind == JsonValueKind.Object)
            {
                var inputs = new List<string>();
                var outputs = new List<string>();
                if (proc.TryGetProperty("inputs", out JsonElement inArr) && inArr.ValueKind == JsonValueKind.Array)
                    foreach (JsonElement x in inArr.EnumerateArray())
                        if (x.ValueKind == JsonValueKind.String) inputs.Add(x.GetString()!);
                if (proc.TryGetProperty("outputs", out JsonElement outArr) && outArr.ValueKind == JsonValueKind.Array)
                    foreach (JsonElement x in outArr.EnumerateArray())
                        if (x.ValueKind == JsonValueKind.String) outputs.Add(x.GetString()!);
                m.ProcessInputs = inputs.ToArray();
                m.ProcessOutputs = outputs.ToArray();
                m.ProcessDuration = OptInt(proc, "duration_ticks", 30);
            }
            return m;
        }

        private static RawQuest? ParseQuest(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var q = new RawQuest { Id = id };
            q.Chain = ParseEnum(e, "chain", QuestChain.Side, errors, file);
            q.Prerequisites = ReqStringArray(e, "prerequisites", errors, file);
            q.NpcRef = OptString(e, "npc_ref");
            var stages = new List<RawQuestStage>();
            if (e.TryGetProperty("stages", out JsonElement arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement st in arr.EnumerateArray())
                {
                    var objectives = new List<RawQuestObjective>();
                    if (st.TryGetProperty("objectives", out JsonElement oArr) && oArr.ValueKind == JsonValueKind.Array)
                    {
                        foreach (JsonElement o in oArr.EnumerateArray())
                        {
                            string type = OptString(o, "type");
                            QuestObjectiveType ot = type switch
                            {
                                "kill" => QuestObjectiveType.Kill,
                                "collect" => QuestObjectiveType.Collect,
                                "talk" => QuestObjectiveType.Talk,
                                "build" => QuestObjectiveType.Build,
                                "reach" => QuestObjectiveType.Reach,
                                "gather" => QuestObjectiveType.Gather,
                                _ => (QuestObjectiveType)0xFF,
                            };
                            if ((byte)ot == 0xFF) errors.Add($"{file}:未知任务目标类型 {type}");
                            objectives.Add(new RawQuestObjective { Type = ot, Target = OptString(o, "target"), Count = OptInt(o, "count", 1) });
                        }
                    }
                    var rewardItems = new List<string>();
                    int rewardExp = 0;
                    string rewardPassive = string.Empty;
                    if (st.TryGetProperty("reward", out JsonElement rw) && rw.ValueKind == JsonValueKind.Object)
                    {
                        if (rw.TryGetProperty("items", out JsonElement itArr) && itArr.ValueKind == JsonValueKind.Array)
                            foreach (JsonElement it in itArr.EnumerateArray())
                                if (it.ValueKind == JsonValueKind.String) rewardItems.Add(it.GetString()!);
                        rewardExp = OptInt(rw, "exp", 0);
                        rewardPassive = OptString(rw, "passive_id");
                    }
                    stages.Add(new RawQuestStage
                    {
                        Objectives = objectives.ToArray(),
                        RewardItems = rewardItems.ToArray(),
                        RewardExp = rewardExp,
                        RewardPassive = rewardPassive,
                    });
                }
            }
            q.Stages = stages.ToArray();
            if (e.TryGetProperty("dynamic_params", out JsonElement dyn) && dyn.ValueKind == JsonValueKind.Object)
            {
                var pool = new List<string>();
                var rewards = new List<string>();
                if (dyn.TryGetProperty("targets_pool", out JsonElement tArr) && tArr.ValueKind == JsonValueKind.Array)
                    foreach (JsonElement t in tArr.EnumerateArray())
                        if (t.ValueKind == JsonValueKind.String) pool.Add(t.GetString()!);
                if (dyn.TryGetProperty("reward_pool", out JsonElement rArr) && rArr.ValueKind == JsonValueKind.Array)
                    foreach (JsonElement r in rArr.EnumerateArray())
                        if (r.ValueKind == JsonValueKind.String) rewards.Add(r.GetString()!);
                q.Dynamic = new RawQuestDynamic
                {
                    TargetPool = pool.ToArray(),
                    CountMin = OptInt(dyn, "count_min", 1),
                    CountMax = OptInt(dyn, "count_max", 1),
                    RewardPool = rewards.ToArray(),
                };
            }
            return q;
        }

        private static RawMutation? ParseMutation(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var m = new RawMutation { Id = id };
            m.Name = OptString(e, "name");
            m.Category = ParseEnum(e, "trigger_category", MutationCategory.Random, errors, file);
            m.Weight = OptInt(e, "weight", 1);
            m.HeredityProb = OptFp(e, "heredity_prob", Fp32.Zero, errors, file);
            var mods = new List<StatModifier>();
            if (e.TryGetProperty("stat_effects", out JsonElement mArr) && mArr.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement x in mArr.EnumerateArray())
                {
                    if (!TryString(x, "stat", out string statName, errors, file)) continue;
                    if (!StatKeys.TryGet(statName, out ushort statKey))
                    {
                        errors.Add($"{file}:未知属性键 {statName}");
                        continue;
                    }
                    Fp32 add = OptFp(x, "add", Fp32.Zero, errors, file);
                    Fp32 mult = OptFp(x, "mult", Fp32.Zero, errors, file);
                    if (add.Raw != 0) mods.Add(new StatModifier(statKey, add, StatMode.Add));
                    if (mult.Raw != 0) mods.Add(new StatModifier(statKey, mult, StatMode.Mult));
                }
            }
            m.StatEffects = mods.ToArray();
            m.Passives = OptStringArray(e, "passives");
            m.CureItem = OptString(e, "cure_item");
            m.Direction = ParseDirection(e, errors, file);
            if (e.TryGetProperty("condition", out JsonElement cond) && cond.ValueKind == JsonValueKind.Object)
                m.HpBelowPercent = OptInt(cond, "hp_below_percent", 0);
            m.ReachBonus = OptInt(e, "reach_bonus", 0);
            return m;
        }

        private static RawEconomyRow? ParseEconomy(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var r = new RawEconomyRow { Id = id };
            r.ItemId = OptString(e, "item_id");
            r.Base = OptFp(e, "base", Fp32.Zero, errors, file);
            r.K = OptFp(e, "k", Fp32.Zero, errors, file);
            r.Min = OptFp(e, "min", Fp32.One, errors, file);
            r.Max = OptFp(e, "max", Fp32.One, errors, file);
            return r;
        }

        private static RawMoralityAct? ParseMoralityAct(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var a = new RawMoralityAct { Id = id };
            a.ActType = (ushort)ReqInt(e, "act_type", errors, file);
            a.Delta = ReqInt(e, "delta", errors, file);
            return a;
        }

        private static RawCurve? ParseCurve(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var c = new RawCurve { Id = id };
            c.Type = OptString(e, "type");
            c.MaxLevel = OptInt(e, "max_level", 1);
            if (e.TryGetProperty("params", out JsonElement p) && p.ValueKind == JsonValueKind.Object)
            {
                c.A = OptFp(p, "a", Fp32.Zero, errors, file);
                c.B = OptFp(p, "b", Fp32.Zero, errors, file);
                c.C = OptFp(p, "c", Fp32.Zero, errors, file);
            }
            return c;
        }

        // ==================== Effect/Condition DSL 解析 ====================

        /// <summary>取数组字段的原始 JSON 文本(句柄分配完成后二次解析引用)。</summary>
        private static string RawArrayText(JsonElement e, string prop)
        {
            return e.TryGetProperty(prop, out JsonElement el) && el.ValueKind == JsonValueKind.Array
                ? el.GetRawText() : string.Empty;
        }

        /// <summary>效果列表解析(05 §5.2 Effect,与技能/被动共用)。resolveRef:字符串 ID → 句柄。</summary>
        private static EffectSpec[] ParseEffects(string jsonText, Func<string, ushort> resolveRef, List<string> errors, string file)
        {
            if (jsonText.Length == 0) return Array.Empty<EffectSpec>();
            var result = new List<EffectSpec>();
            using JsonDocument doc = JsonDocument.Parse(jsonText);
            foreach (JsonElement item in doc.RootElement.EnumerateArray())
            {
                if (!TryString(item, "primitive", out string name, errors, file)) continue;
                if (Array.IndexOf(EffectRegistry.PrimitiveNames, name) < 0)
                {
                    errors.Add($"{file}:未知效果原语 {name}");
                    continue;
                }
                EffectPrimitive prim = PrimitiveByName(name);
                Fp32 value = OptFp(item, "value", Fp32.Zero, errors, file);

                // 引用解析:status / skill 任一
                ushort refId = 0;
                if (OptString(item, "status").Length > 0) refId = resolveRef(OptString(item, "status"));
                else if (OptString(item, "skill").Length > 0) refId = resolveRef(OptString(item, "skill"));

                ushort statKey = 0;
                if (OptString(item, "stat").Length > 0)
                {
                    if (StatKeys.TryGet(OptString(item, "stat"), out ushort sk)) statKey = sk;
                    else errors.Add($"{file}:未知属性键 {OptString(item, "stat")}");
                }
                int duration = OptInt(item, "duration_ticks", -1);
                byte dmgType = DamageType.Physical;
                if (OptString(item, "damage_type") == "magic") dmgType = DamageType.Magic;
                else if (OptString(item, "damage_type") == "true") dmgType = DamageType.True;

                EffectSpec[]? children = null;
                if (item.TryGetProperty("effects", out JsonElement childrenEl) && childrenEl.ValueKind == JsonValueKind.Array)
                    children = ParseEffects(childrenEl.GetRawText(), resolveRef, errors, file);

                result.Add(new EffectSpec(prim, value, refId, statKey, duration, dmgType, children));
            }
            return result.ToArray();
        }

        /// <summary>条件列表解析(05 passives.conditions DSL)。</summary>
        private static ConditionSpec[]? ParseConditions(string jsonText, Func<string, ushort> resolveRef, List<string> errors, string file)
        {
            if (jsonText.Length == 0) return null;
            var result = new List<ConditionSpec>();
            using JsonDocument doc = JsonDocument.Parse(jsonText);
            foreach (JsonElement item in doc.RootElement.EnumerateArray())
            {
                if (!TryString(item, "op", out string opName, errors, file)) continue;
                if (!ConditionOps.TryGetValue(opName, out ConditionOp op))
                {
                    errors.Add($"{file}:未知条件 op {opName}");
                    continue;
                }
                Fp32 value = OptFp(item, "value", Fp32.Zero, errors, file);
                ushort refId = 0;
                if (OptString(item, "status").Length > 0) refId = resolveRef(OptString(item, "status"));
                else if (OptString(item, "skill").Length > 0) refId = resolveRef(OptString(item, "skill"));
                result.Add(new ConditionSpec(op, value, refId));
            }
            return result.Count == 0 ? null : result.ToArray();
        }

        /// <summary>字符串 ID → 句柄解析(效果/条件引用:状态 → 技能 → 种族 → 物品;未找到返回 0 并记错)。</summary>
        private ushort ResolveRefString(string id, List<string> errors, string ownerId)
        {
            if (_statusIdByName.TryGetValue(id, out ushort h)) return h;
            if (_skillIdByName.TryGetValue(id, out h)) return h;
            if (_raceIdByName.TryGetValue(id, out h)) return h;
            if (_itemIdByName.TryGetValue(id, out h)) return h;
            errors.Add($"{ownerId} 引用的 ID 不存在:{id}");
            return 0;
        }

    }
}
