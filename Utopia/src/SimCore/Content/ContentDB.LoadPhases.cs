using System;
using System.Collections.Generic;
using System.IO;
using SimCore.Infra;

namespace SimCore.Content
{
    // 由 ContentDB.cs 拆出的 Load 分段(扫描 / 解析 / 句柄分配 / 构建),仅拆方法,语句顺序与行为未变。
    public sealed partial class ContentDB : IContent, IClockConfig
    {
        // ==================== 加载分段(原 Load 函数体,按段拆出) ====================

        /// <summary>加载段 1:扫描 dataDir 下各表目录的 JSON 文件(路径序数排序 → 句柄分配确定性);数据目录缺失 = 记错误。</summary>
        private static bool CollectTableFiles(string dataDir, List<string> errors,
            out Dictionary<string, List<string>> files)
        {
            files = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (string table in TableDirs)
                files[table] = new List<string>();
            if (!Directory.Exists(dataDir))
            {
                errors.Add($"数据目录不存在:{dataDir}");
                return false;
            }
            CollectJson(dataDir, dataDir, files);
            return true;
        }

        /// <summary>加载段 2:逐表解析为原始记录(字符串引用;句柄在段 3 分配)。</summary>
        private static LoadState ParseAllTables(Dictionary<string, List<string>> files, List<string> errors)
        {
            var s = new LoadState();
            s.Races = ParseTable<RawRace>(files, "races", ParseRace, errors);
            s.Classes = ParseTable<RawClass>(files, "classes", ParseClass, errors);
            s.Statuses = ParseTable<RawStatus>(files, "statuses", ParseStatus, errors);
            s.Skills = ParseTable<RawSkill>(files, "skills", ParseSkill, errors);
            s.Passives = ParseTable<RawPassive>(files, "passives", ParsePassive, errors);
            // 统一技能表(S-01):passives 目录在加载期合并为 kind=passive/aura/trigger 的技能。
            MergePassivesIntoSkills(s, errors);
            s.Loot = ParseTable<RawLootTable>(files, "loot_tables", ParseLootTable, errors);
            s.Items = ParseTable<RawItem>(files, "items", ParseItem, errors);
            s.Recipes = ParseTable<RawRecipe>(files, "recipes", ParseRecipe, errors);
            s.Gatherables = ParseTable<RawGatherable>(files, "gatherables", ParseGatherable, errors);
            s.Blocks = ParseTable<RawBlock>(files, "blocks", ParseBlock, errors);
            s.Biomes = ParseTable<RawBiome>(files, "biomes", ParseBiome, errors);
            s.Crops = ParseTable<RawCrop>(files, "crops", ParseCrop, errors);
            s.Genes = ParseTable<RawGene>(files, "genes", ParseGene, errors);
            s.Fertilizers = ParseTable<RawFertilizer>(files, "fertilizers", ParseFertilizer, errors);
            s.Machines = ParseTable<RawMachine>(files, "machines", ParseMachine, errors);
            s.Quests = ParseTable<RawQuest>(files, "quests", ParseQuest, errors);
            s.Mutations = ParseTable<RawMutation>(files, "mutations", ParseMutation, errors);
            s.Economy = ParseTable<RawEconomyRow>(files, "economy", ParseEconomy, errors);
            s.Morality = ParseTable<RawMoralityAct>(files, "morality", ParseMoralityAct, errors);
            s.DamageTags = ParseTable<RawDamageTag>(files, "damage_tags", ParseDamageTag, errors);
            s.DamageRules = ParseTable<RawDamageRule>(files, "damage_rules", ParseDamageRule, errors);
            s.Dialogues = ParseTable<RawDialogue>(files, "dialogues", ParseDialogue, errors);
            s.Factions = ParseTable<RawFaction>(files, "factions", ParseFaction, errors);
            s.Towns = ParseTable<RawTown>(files, "towns", ParseTown, errors);
            s.Achievements = ParseTable<RawAchievement>(files, "achievements", ParseAchievement, errors);
            s.Brains = ParseTable<RawBrain>(files, "brains", ParseBrain, errors);
            s.Schedules = ParseTable<RawSchedule>(files, "schedules", ParseSchedule, errors);
            s.Parts = ParseTable<RawPart>(files, "parts", ParsePart, errors);
            s.WorldGen = ParseTable<RawWorldGen>(files, "worldgen", ParseWorldGen, errors);
            s.Curves = ParseTable<RawCurve>(files, "curves", ParseCurve, errors);
            s.CombatRules = ParseTable<RawCombatRules>(files, "rules", ParseCombatRules, errors);
            s.ProgressionRules = ParseTable<RawProgressionRules>(files, "rules", ParseProgressionRules, errors);
            s.AutomationRules = ParseTable<RawAutomationRules>(files, "rules", ParseAutomationRules, errors);
            s.Difficulties = ParseTable<RawDifficulty>(files, "difficulties", ParseDifficulty, errors);
            // N-012a:装饰物注册表支持单对象/对象数组根(单文件 decor.json)。
            s.Decor = ParseDecorFiles(files, errors);
            // knowledge 目录含 fusions.json(数组根),从条目解析中剔除后单独加载
            s.FusionFiles = SplitFusionFiles(files);
            s.Knowledge = ParseTable<RawKnowledge>(files, "knowledge", ParseKnowledge, errors);
            return s;
        }

        /// <summary>加载段 3:句柄分配 + ID 唯一性 + 前缀校验。</summary>
        private static void AssignAllHandles(LoadState s, List<string> errors)
        {
            AssignTableHandles(s, errors);
            AssignSpecialHandles(s, errors);
        }

        /// <summary>加载段 3a:普通表句柄分配(原 Load 的 AssignHandles 序列)。</summary>
        private static void AssignTableHandles(LoadState s, List<string> errors)
        {
            s.RaceIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
            s.ClassIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
            s.StatusIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
            s.SkillIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
            s.ItemIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
            s.KnowledgeIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
            s.GatherableIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
            s.BiomeIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
            s.DamageTagIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
            s.DamageRuleIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
            s.DialogueIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
            s.CropIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
            s.GeneIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
            s.FertilizerIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
            s.MachineIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
            s.QuestIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
            s.MutationIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
            s.RecipeIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
            AssignHandles(s.Races, _ => _.Id, "race:", errors, s.RaceIdByName);
            AssignHandles(s.Classes, _ => _.Id, "class:", errors, s.ClassIdByName);
            AssignHandles(s.Statuses, _ => _.Id, "status:", errors, s.StatusIdByName);
            AssignUnifiedSkillHandles(s, errors);
            AssignHandles(s.Items, _ => _.Id, "item:", errors, s.ItemIdByName);
            AssignHandles(s.Knowledge, _ => _.Id, "knowledge:", errors, s.KnowledgeIdByName);
            AssignHandles(s.Gatherables, _ => _.Id, "gatherable:", errors, s.GatherableIdByName);
            AssignHandles(s.Biomes, _ => _.Id, "biome:", errors, s.BiomeIdByName);
            AssignHandles(s.DamageTags, _ => _.Id, "damage_tag:", errors, s.DamageTagIdByName);
            AssignHandles(s.DamageRules, _ => _.Id, "damage_rule:", errors, s.DamageRuleIdByName);
            AssignHandles(s.Dialogues, _ => _.Id, "dialogue:", errors, s.DialogueIdByName);
            s.FactionIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
            AssignHandles(s.Factions, _ => _.Id, "faction:", errors, s.FactionIdByName);
            s.TownIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
            AssignHandles(s.Towns, _ => _.Id, "town:", errors, s.TownIdByName);
            s.AchievementIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
            AssignHandles(s.Achievements, _ => _.Id, "ach:", errors, s.AchievementIdByName);
            s.BrainIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
            AssignHandles(s.Brains, _ => _.Id, "brain:", errors, s.BrainIdByName);
            s.ScheduleIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
            AssignHandles(s.Schedules, _ => _.Id, "schedule:", errors, s.ScheduleIdByName);
            s.PartIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
            AssignHandles(s.Parts, _ => _.Id, "part:", errors, s.PartIdByName);
            AssignHandles(s.Crops, _ => _.Id, "crop:", errors, s.CropIdByName);
            AssignHandles(s.Genes, _ => _.Id, "genes:", errors, s.GeneIdByName);
            AssignHandles(s.Fertilizers, _ => _.Id, "fertilizer:", errors, s.FertilizerIdByName);
            AssignHandles(s.Machines, _ => _.Id, "machine:", errors, s.MachineIdByName);
            AssignHandles(s.Quests, _ => _.Id, "quest:", errors, s.QuestIdByName);
            AssignHandles(s.Mutations, _ => _.Id, "mutation:", errors, s.MutationIdByName);
            AssignHandles(s.Recipes, _ => _.Id, "recipe:", errors, s.RecipeIdByName);
            s.DifficultyIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
            AssignHandles(s.Difficulties, _ => _.Id, "difficulty:", errors, s.DifficultyIdByName);
            s.DecorIdByName = new Dictionary<string, ushort>(StringComparer.Ordinal);
            AssignHandles(s.Decor, _ => _.Id, "decor:", errors, s.DecorIdByName);
        }

        /// <summary>
        /// 加载段 3b:合并被动为技能条目(S-01/S-15)。保留原 <c>passive:*</c> ID 与显式 handle,
        /// 使种族/职业/任务/变异引用与旧句柄不中断;运行时只保留一张 <see cref="SkillDto"/> 表。
        /// </summary>
        private static void MergePassivesIntoSkills(LoadState s, List<string> errors)
        {
            foreach (RawPassive p in s.Passives.Values)
            {
                if (s.Skills.ContainsKey(p.Id))
                {
                    errors.Add($"技能 ID 重复:{p.Id}(passives 与 skills 同名)");
                    continue;
                }
                s.Skills.Add(p.Id, new RawSkill
                {
                    Id = p.Id,
                    Handle = p.Handle,
                    NameKey = p.NameKey,
                    Description = p.Description,
                    Kind = p.Kind,
                    Tier = p.Tier,
                    Source = ParseSkillSource(p.Source),
                    BaseMaxLevel = p.BaseMaxLevel,
                    ScalingMode = p.ScalingMode,
                    BaseScale = p.BaseScale,
                    PerLevel = p.PerLevel,
                    Growth = p.Growth,
                    LevelValues = p.LevelValues,
                    LevelCosts = p.LevelCosts,
                    StackGroup = p.StackGroup,
                    Priority = p.Priority,
                    Unique = p.Unique,
                    Flags = p.Flags,
                    Trigger = p.Trigger,
                    CooldownTicks = 0,
                    ManaCost = Fp32.Zero,
                    CastTimeTicks = 0,
                    Targeting = SkillTargeting.Self,
                    RangeCells = 0,
                    ProjectileSpeed = Fp32.Zero,
                    EffectsJson = p.EffectsJson,
                    ConditionsJson = p.ConditionsJson,
                    Direction = p.Direction,
                });
                s.PassiveSourceByName[p.Id] = ParsePassiveSourceKind(p.Source);
            }
        }

        private static PassiveSourceKind ParsePassiveSourceKind(string source)
        {
            if (source.StartsWith("class:", StringComparison.Ordinal)) return PassiveSourceKind.Class;
            if (source.StartsWith("race:", StringComparison.Ordinal)) return PassiveSourceKind.Race;
            if (source.StartsWith("weapon:", StringComparison.Ordinal)) return PassiveSourceKind.Weapon;
            if (source.StartsWith("boss:", StringComparison.Ordinal)) return PassiveSourceKind.Boss;
            if (source.StartsWith("mutation:", StringComparison.Ordinal)) return PassiveSourceKind.Mutation;
            return PassiveSourceKind.Talent;
        }

        /// <summary>
        /// 统一技能句柄分配:显式 handle 优先(旧内容冻结),其余按 ID 字典序占用剩余句柄;
        /// 旧被动 1..N 保持不变,新技能追加到末尾。
        /// </summary>
        private static void AssignUnifiedSkillHandles(LoadState s, List<string> errors)
        {
            List<RawSkill> sorted = new List<RawSkill>(s.Skills.Values);
            sorted.Sort(static (a, b) => string.CompareOrdinal(a.Id, b.Id));
            var used = new HashSet<ushort>();
            var implicitRows = new List<RawSkill>();
            for (int i = 0; i < sorted.Count; i++)
            {
                RawSkill row = sorted[i];
                string id = row.Id;
                bool passive = id.StartsWith("passive:", StringComparison.Ordinal);
                bool skill = id.StartsWith("skill:", StringComparison.Ordinal);
                if (!passive && !skill)
                    errors.Add($"ID 前缀非法:{id}(应为 skill:* 或 passive:*)");
                if (s.SkillIdByName.ContainsKey(id)) errors.Add($"ID 重复:{id}");
                if (row.Handle > 0 && row.Handle <= ushort.MaxValue)
                {
                    ushort h = (ushort)row.Handle;
                    if (!used.Add(h)) errors.Add($"{id}:handle {h} 重复");
                    if (!s.SkillIdByName.ContainsKey(id)) s.SkillIdByName.Add(id, h);
                }
                else
                {
                    implicitRows.Add(row);
                }
            }
            ushort next = 1;
            for (int i = 0; i < implicitRows.Count; i++)
            {
                string id = implicitRows[i].Id;
                if (s.SkillIdByName.ContainsKey(id)) continue;
                while (used.Contains(next)) next++;
                s.SkillIdByName[id] = next;
                used.Add(next);
                next++;
            }
            s.PassiveByName = new Dictionary<string, uint>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, ushort> kv in s.SkillIdByName)
            {
                if (kv.Key.StartsWith("passive:", StringComparison.Ordinal))
                    s.PassiveByName[kv.Key] = kv.Value;
            }
        }

        /// <summary>加载段 3b:掉落表(uint)句柄分配。</summary>
        private static void AssignSpecialHandles(LoadState s, List<string> errors)
        {
            s.LootByName = new Dictionary<string, uint>(StringComparer.Ordinal);
            AssignUintHandles(s.Loot, errors, s.LootByName);
        }

        /// <summary>加载段 4:句柄化 DTO 构建 + 各表索引(调用顺序同原 Load)。</summary>
        private static void BuildContent(ContentDB db, LoadState s,
            Dictionary<string, List<string>> files, List<string> errors)
        {
            foreach (KeyValuePair<string, uint> kv in s.LootByName) db._lootIdByName.Add(kv.Key, kv.Value);
            db.BuildRaces(s.Races, s.PassiveByName, errors);
            db.BuildClasses(s.Classes, db, s.PassiveByName, errors);
            db.BuildStatuses(s.Statuses, db, errors);
            db.BuildDamageRules(s.DamageRules, errors);
            db.BuildSkills(s.Skills, db, errors);
            db.BuildPassives(s.Passives, s.PassiveByName, db, errors);
            foreach (KeyValuePair<string, uint> kv in s.PassiveByName)
            {
                db._passiveSourceKinds[kv.Value] = s.PassiveSourceByName.TryGetValue(kv.Key, out PassiveSourceKind kind)
                    ? kind : PassiveSourceKind.Talent;
            }
            db.BuildLoot(s.Loot, s.LootByName, db, errors);
            foreach (KeyValuePair<string, ushort> kv in s.PartIdByName) db._partIdByName[kv.Key] = kv.Value;
            db.BuildParts(s.Parts, s.PartIdByName, errors);
            db.BuildWorldGen(s.WorldGen, errors);
            // 方块先于配方:配方的 station 可引用 block:<id>(工作台/任务板)。
            db.BuildBlocks(s.Blocks, errors);
            db.BuildItems(s.Items, db, errors);
            db.BuildKnowledge(s.Knowledge, db, errors);
            db.BuildRecipes(s.Recipes, db, errors);
            db.BuildGatherables(s.Gatherables, db, errors);
            db.BuildBiomes(s.Biomes, db, errors);
            db.BuildCrops(s.Crops, db, errors);
            db.BuildGenes(s.Genes, errors);
            db.BuildFertilizers(s.Fertilizers, s.FertilizerIdByName, db, errors);
            db.BuildMachines(s.Machines, db, errors);
            db.BuildQuests(s.Quests, db, errors);
            db.BuildDialogues(s.Dialogues, s.DialogueIdByName, errors);
            db.ValidateQuestNpcRefs(errors);
            db.BuildMutations(s.Mutations, db, errors);
            db.BuildFusions(s.FusionFiles, db, errors);
            db.BuildEconomy(s.Economy, db, errors);
            db.BuildMoralityActs(s.Morality, errors);
            foreach (KeyValuePair<string, ushort> kv in s.FactionIdByName) db._factionIdByName[kv.Key] = kv.Value;
            db.BuildFactions(s.Factions, s.FactionIdByName, errors);
            foreach (KeyValuePair<string, ushort> kv in s.TownIdByName) db._townIdByName[kv.Key] = kv.Value;
            db.BuildTowns(s.Towns, s.TownIdByName, errors);
            db.BuildAchievements(s.Achievements, s.AchievementIdByName, errors);
            foreach (KeyValuePair<string, ushort> kv in s.BrainIdByName) db._brainIdByName[kv.Key] = kv.Value;
            db.BuildBrains(s.Brains, s.BrainIdByName, errors);
            foreach (KeyValuePair<string, ushort> kv in s.ScheduleIdByName) db._scheduleIdByName[kv.Key] = kv.Value;
            db.BuildSchedules(s.Schedules, s.ScheduleIdByName, errors);
            db.BuildExpCurves(s.Curves, s.Classes, db, errors);
            db.BuildDifficulties(s.Difficulties, errors);
            foreach (KeyValuePair<string, ushort> kv in s.DecorIdByName) db._decorIdByName[kv.Key] = kv.Value;
            db.BuildDecor(s.Decor, s.DecorIdByName, errors);
            db.BuildCombatRules(s.CombatRules, errors);
            db.BuildProgressionRules(s.ProgressionRules, errors);
            db.BuildAutomationRules(s.AutomationRules, errors);
            db._solarTerms = LoadSolarTerms(files, errors);
            db.LoadLivestock(files, errors);
            db.LoadMarket(files, errors);
            db.LoadCosts(files, errors);
            db.LoadNewspaper(files, errors);
            db.LoadNpcInfo(files, errors);
        }

        /// <summary>Load 中间态:段 2 的解析产物 + 段 3 的句柄映射(仅 Load 期存活,一次分配)。</summary>
        private sealed class LoadState
        {
            public Dictionary<string, RawRace> Races = null!;
            public Dictionary<string, RawClass> Classes = null!;
            public Dictionary<string, RawStatus> Statuses = null!;
            public Dictionary<string, RawSkill> Skills = null!;
            public Dictionary<string, RawPassive> Passives = null!;
            public Dictionary<string, RawLootTable> Loot = null!;
            public Dictionary<string, RawItem> Items = null!;
            public Dictionary<string, RawRecipe> Recipes = null!;
            public Dictionary<string, RawGatherable> Gatherables = null!;
            public Dictionary<string, RawBlock> Blocks = null!;
            public Dictionary<string, RawBiome> Biomes = null!;
            public Dictionary<string, RawCrop> Crops = null!;
            public Dictionary<string, RawGene> Genes = null!;
            public Dictionary<string, RawFertilizer> Fertilizers = null!;
            public Dictionary<string, RawMachine> Machines = null!;
            public Dictionary<string, RawQuest> Quests = null!;
            public Dictionary<string, RawMutation> Mutations = null!;
            public Dictionary<string, RawEconomyRow> Economy = null!;
            public Dictionary<string, RawMoralityAct> Morality = null!;
            public Dictionary<string, RawDamageTag> DamageTags = null!;
            public Dictionary<string, RawDamageRule> DamageRules = null!;
            public Dictionary<string, RawDialogue> Dialogues = null!;
            public Dictionary<string, RawFaction> Factions = null!;
            public Dictionary<string, RawTown> Towns = null!;
            public Dictionary<string, RawAchievement> Achievements = null!;
            public Dictionary<string, RawBrain> Brains = null!;
            public Dictionary<string, RawSchedule> Schedules = null!;
            public Dictionary<string, RawPart> Parts = null!;
            public Dictionary<string, RawWorldGen> WorldGen = null!;
            public Dictionary<string, RawCurve> Curves = null!;
            public Dictionary<string, RawCombatRules> CombatRules = null!;
            public Dictionary<string, RawProgressionRules> ProgressionRules = null!;
            public Dictionary<string, RawAutomationRules> AutomationRules = null!;
            public Dictionary<string, RawDifficulty> Difficulties = null!;
            public Dictionary<string, RawDecor> Decor = null!;
            public Dictionary<string, RawKnowledge> Knowledge = null!;
            public List<string> FusionFiles = new List<string>();
            public Dictionary<string, uint> PassiveByName = null!;
            public Dictionary<string, PassiveSourceKind> PassiveSourceByName = new Dictionary<string, PassiveSourceKind>(StringComparer.Ordinal);
            public Dictionary<string, uint> LootByName = null!;
            public Dictionary<string, ushort> RaceIdByName = null!;
            public Dictionary<string, ushort> ClassIdByName = null!;
            public Dictionary<string, ushort> StatusIdByName = null!;
            public Dictionary<string, ushort> SkillIdByName = null!;
            public Dictionary<string, ushort> ItemIdByName = null!;
            public Dictionary<string, ushort> KnowledgeIdByName = null!;
            public Dictionary<string, ushort> GatherableIdByName = null!;
            public Dictionary<string, ushort> BiomeIdByName = null!;
            public Dictionary<string, ushort> DamageTagIdByName = null!;
            public Dictionary<string, ushort> DamageRuleIdByName = null!;
            public Dictionary<string, ushort> DialogueIdByName = null!;
            public Dictionary<string, ushort> CropIdByName = null!;
            public Dictionary<string, ushort> GeneIdByName = null!;
            public Dictionary<string, ushort> FertilizerIdByName = null!;
            public Dictionary<string, ushort> MachineIdByName = null!;
            public Dictionary<string, ushort> QuestIdByName = null!;
            public Dictionary<string, ushort> MutationIdByName = null!;
            public Dictionary<string, ushort> RecipeIdByName = null!;
            public Dictionary<string, ushort> FactionIdByName = null!;
            public Dictionary<string, ushort> TownIdByName = null!;
            public Dictionary<string, ushort> AchievementIdByName = null!;
            public Dictionary<string, ushort> BrainIdByName = null!;
            public Dictionary<string, ushort> ScheduleIdByName = null!;
            public Dictionary<string, ushort> PartIdByName = null!;
            public Dictionary<string, ushort> DifficultyIdByName = null!;
            public Dictionary<string, ushort> DecorIdByName = null!;
        }
    }
}
