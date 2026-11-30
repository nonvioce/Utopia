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
        // ==================== DTO 构建(引用解析) ====================

        private void BuildRaces(Dictionary<string, RawRace> raw, Dictionary<string, uint> passiveByName, List<string> errors)
        {
            List<RaceDto> list = new List<RaceDto>();
            foreach (KeyValuePair<string, RawRace> kv in OrderById(raw))
            {
                ushort id = _raceIdByName[kv.Key];
                uint[] passives = ResolvePassiveRefs(kv.Value.Passives, passiveByName, errors, kv.Key);
                ushort[] skills = new ushort[kv.Value.InitialSkills.Length];
                for (int i = 0; i < skills.Length; i++)
                {
                    skills[i] = _skillIdByName.TryGetValue(kv.Value.InitialSkills[i], out ushort h) ? h : (ushort)0;
                    if (skills[i] == 0) errors.Add($"种族 {kv.Key} 引用未知初始技能 {kv.Value.InitialSkills[i]}");
                }
                list.Add(new RaceDto(id, kv.Value.Str, kv.Value.Agi, kv.Value.Int, kv.Value.Vit, passives, skills,
                    kv.Value.Direction, kv.Value.EggLaying, kv.Key, kv.Value.NameKey, kv.Value.PlayerSelectable,
                    kv.Value.Description, kv.Value.MaxChaseDistance, kv.Value.Tier));
            }
            _races = ToHandleArray(list, x => x.Id);
        }

        private void BuildClasses(Dictionary<string, RawClass> raw, ContentDB db, Dictionary<string, uint> passiveByName, List<string> errors)
        {
            List<ClassDto> list = new List<ClassDto>();
            foreach (KeyValuePair<string, RawClass> kv in OrderById(raw))
            {
                ushort id = _classIdByName[kv.Key];
                uint[] passives = ResolvePassiveRefs(kv.Value.Passives, passiveByName, errors, kv.Key);
                ushort[] slots = new ushort[kv.Value.SkillSlots.Length];
                for (int i = 0; i < slots.Length; i++)
                {
                    slots[i] = _skillIdByName.TryGetValue(kv.Value.SkillSlots[i], out ushort h) ? h : (ushort)0;
                    if (slots[i] == 0) errors.Add($"职业 {kv.Key} 引用未知技能 {kv.Value.SkillSlots[i]}");
                }
                list.Add(new ClassDto(id, slots, passives, kv.Value.Direction,
                    kv.Key, kv.Value.NameKey, kv.Value.PlayerSelectable, kv.Value.Description,
                    kv.Value.StatGrowth, kv.Value.Tier));
            }
            _classes = ToHandleArray(list, x => x.Id);
        }

        private void BuildStatuses(Dictionary<string, RawStatus> raw, ContentDB db, List<string> errors)
        {
            List<StatusDto> list = new List<StatusDto>();
            foreach (KeyValuePair<string, RawStatus> kv in OrderById(raw))
            {
                RawStatus s = kv.Value;
                EffectSpec[]? tickEffects = s.TickEffectsJson.Length > 0
                    ? ParseEffects(s.TickEffectsJson, id => db.ResolveRefString(id, errors, kv.Key), errors, kv.Key)
                    : null;
                ushort damageTag = 0;
                if (s.DamageTag.Length > 0 && !_damageTagIdByName.TryGetValue(s.DamageTag, out damageTag))
                    errors.Add($"状态 {kv.Key} 引用未知伤害标签 {s.DamageTag}");
                list.Add(new StatusDto(_statusIdByName[kv.Key], s.MaxStacks, s.StackRule,
                    s.DurationTicks, s.ShieldPerStack, s.ConflictGroup, s.ControlType, s.StatMods,
                    tickEffects, damageTag));
            }
            _statuses = ToHandleArray(list, x => x.Id);
        }

        /// <summary>类型乘数规则构建(物理 0 / 法术 1 / 真实 2;真实在管线中跳过)。</summary>
        private void BuildDamageRules(Dictionary<string, RawDamageRule> raw, List<string> errors)
        {
            foreach (KeyValuePair<string, RawDamageRule> kv in OrderById(raw))
            {
                RawDamageRule r = kv.Value;
                byte type;
                switch (r.DamageType)
                {
                    case "physical": type = 0; break;
                    case "magic": type = 1; break;
                    case "true": type = 2; break;
                    default:
                        errors.Add($"伤害规则 {kv.Key}:未知伤害类型 {r.DamageType}");
                        continue;
                }
                if (!_damageTagIdByName.TryGetValue(r.DefenderTag, out ushort tag) || tag == 0)
                {
                    errors.Add($"伤害规则 {kv.Key}:引用未知防御标签 {r.DefenderTag}");
                    continue;
                }
                _damageRules.Add((type, tag, r.Multiplier));
            }
        }

        private void BuildSkills(Dictionary<string, RawSkill> raw, ContentDB db, List<string> errors)
        {
            List<SkillDto> list = new List<SkillDto>();
            foreach (KeyValuePair<string, RawSkill> kv in OrderById(raw))
            {
                RawSkill s = kv.Value;
                EffectSpec[] effects = ParseEffects(s.EffectsJson, id => db.ResolveRefString(id, errors, kv.Key), errors, kv.Key);
                ConditionSpec[]? conds = ParseConditions(s.ConditionsJson, id => db.ResolveRefString(id, errors, kv.Key), errors, kv.Key);
                list.Add(new SkillDto(_skillIdByName[kv.Key], kv.Key, s.NameKey, s.Description,
                    s.Kind, s.Tier, s.Source, s.BaseMaxLevel, s.ScalingMode, s.BaseScale, s.PerLevel,
                    s.Growth, s.LevelValues, s.LevelCosts, s.StackGroup, s.Priority, s.Unique,
                    s.Flags, s.Trigger, s.CooldownTicks, s.ManaCost, s.CastTimeTicks, s.Targeting,
                    s.RangeCells, s.ProjectileSpeed, effects, conds, s.Direction));
            }
            _skills = ToHandleArray(list, x => x.Id);
        }

        /// <summary>统一技能表的被动视图(兼容旧 IContent.TryGetPassive 调用点)。</summary>
        private PassiveDto ToPassiveView(in SkillDto s)
        {
            PassiveSourceKind kind = _passiveSourceKinds.TryGetValue(s.Id, out PassiveSourceKind k)
                ? k : PassiveSourceKind.Talent;
            return new PassiveDto(s.Id, s.StringId, s.Description, 0, kind, s.Trigger,
                s.Priority, s.Conditions, s.Effects, s.Direction);
        }

        private void BuildPassives(Dictionary<string, RawPassive> raw, Dictionary<string, uint> passiveByName, ContentDB db, List<string> errors)
        {
            _ = raw;
            _ = db;
            _ = errors;
            foreach (KeyValuePair<string, uint> kv in passiveByName) _passiveIdByName[kv.Key] = kv.Value;
        }

        private void BuildLoot(Dictionary<string, RawLootTable> raw, Dictionary<string, uint> lootByName, ContentDB db, List<string> errors)
        {
            List<LootTableDto> list = new List<LootTableDto>();
            foreach (KeyValuePair<string, RawLootTable> kv in OrderById(raw))
            {
                var entries = new LootEntrySpec[kv.Value.Entries.Length];
                for (int i = 0; i < entries.Length; i++)
                {
                    RawLootEntry e = kv.Value.Entries[i];
                    ushort itemId = _itemIdByName.TryGetValue(e.ItemId, out ushort ih) ? ih : (ushort)0;
                    if (itemId == 0) errors.Add($"掉落表 {kv.Key} 引用未知物品 {e.ItemId}");
                    uint nested = 0;
                    if (e.NestedTableId.Length > 0)
                    {
                        if (!lootByName.TryGetValue(e.NestedTableId, out nested))
                            errors.Add($"掉落表 {kv.Key} 引用未知嵌套表 {e.NestedTableId}");
                    }
                    entries[i] = new LootEntrySpec(itemId, e.Weight, e.CountMin, e.CountMax, e.Rare, null, nested);
                }
                list.Add(new LootTableDto(lootByName[kv.Key], entries));
            }
            _lootTables = ToHandleArray(list, x => (int)x.Id);
        }

        // ==================== v0.3 新表构建 ====================

        /// <summary>物品构建(05 items 四分类 schema;引用经 db 解析)。</summary>
        /// <summary>物品部件构建(M4):槽位/材料/属性修正;物品通过 parts 引用。</summary>
        private void BuildParts(Dictionary<string, RawPart> raw, Dictionary<string, ushort> partByName,
            List<string> errors)
        {
            var list = new List<PartDto>();
            foreach (KeyValuePair<string, RawPart> kv in OrderById(raw))
            {
                RawPart r = kv.Value;
                list.Add(new PartDto(partByName[kv.Key], r.NameKey, r.Slot, r.Material, r.StatContrib));
            }
            _parts = ToHandleArray(list, x => x.Id);
        }

        /// <summary>世界生成参数构建(M4):取最低 ID 一行;无数据 = 代码默认。</summary>
        private void BuildWorldGen(Dictionary<string, RawWorldGen> raw, List<string> errors)
        {
            if (raw.Count == 0) return;
            RawWorldGen? chosen = null;
            foreach (KeyValuePair<string, RawWorldGen> kv in OrderById(raw))
            {
                chosen = kv.Value;
                break;
            }
            if (chosen == null) return;
            _worldGen = new WorldGenDto(1, chosen.SeaLevel, chosen.StoneThreshold,
                chosen.ContinentScale, chosen.ContinentWeight, chosen.RiverScale, chosen.RiverWidth,
                chosen.RiverDepth, chosen.LakeScale, chosen.LakeThreshold, chosen.LakeDepth,
                chosen.WaterBlock, chosen.SpawnDryRadius, chosen.StoneScale, chosen.WaterScale,
                chosen.BeachWidth);
        }

        private void BuildItems(Dictionary<string, RawItem> raw, ContentDB db, List<string> errors)
        {
            List<ItemDto> list = new List<ItemDto>();
            foreach (KeyValuePair<string, RawItem> kv in OrderById(raw))
            {
                RawItem r = kv.Value;
                ushort knowledgeReq = r.KnowledgeReq.Length > 0
                    ? (_knowledgeIdByName.TryGetValue(r.KnowledgeReq, out ushort kh) ? kh : (ushort)0)
                    : (ushort)0;
                if (r.KnowledgeReq.Length > 0 && knowledgeReq == 0)
                    errors.Add($"物品 {kv.Key} 引用未知知识 {r.KnowledgeReq}");
                EffectSpec[]? useEffects = r.UseEffectsJson.Length > 0
                    ? ParseEffects(r.UseEffectsJson, id => db.ResolveRefString(id, errors, kv.Key), errors, kv.Key)
                    : null;
                var weaponSkills = new ushort[r.WeaponSkills.Length];
                for (int i = 0; i < weaponSkills.Length; i++)
                {
                    if (!_skillIdByName.TryGetValue(r.WeaponSkills[i], out weaponSkills[i]))
                        errors.Add($"物品 {kv.Key} 引用未知武器技能 {r.WeaponSkills[i]}");
                }
                // M4 部件:定义级 parts 引用,属性修正合并进 StatContrib(实例级材料后续扩展)。
                var partRefs = new List<ushort>();
                var statContrib = new List<StatModifier>(r.StatContrib);
                for (int i = 0; i < r.Parts.Length; i++)
                {
                    if (!_partIdByName.TryGetValue(r.Parts[i], out ushort partRef) || partRef == 0)
                    {
                        errors.Add($"物品 {kv.Key} 引用未知部件 {r.Parts[i]}");
                        continue;
                    }
                    partRefs.Add(partRef);
                    if (TryGetPart(partRef, out PartDto part))
                        statContrib.AddRange(part.StatContrib);
                }
                list.Add(new ItemDto(_itemIdByName[kv.Key], r.MainCategory, r.Tags, r.Direction,
                    r.StackSize, r.ToolTier, r.EquipSlot, r.BlockId, r.InteractKind, knowledgeReq,
                    r.PriceBase, r.CapturePower, useEffects, statContrib.ToArray(), r.Warmth, weaponSkills,
                    r.Material, r.Durability, partRefs.ToArray(), r.ToolType,
                    r.AttackRange, ResolveAmmoItem(r.AmmoItem, kv.Key, errors)));
            }
            _items = ToHandleArray(list, x => x.Id);
        }

        /// <summary>items.ammo_item 解析(空 = 0 不消耗;未知物品记错)。</summary>
        private ushort ResolveAmmoItem(string ammoItem, string owner, List<string> errors)
        {
            if (string.IsNullOrEmpty(ammoItem)) return 0;
            if (_itemIdByName.TryGetValue(ammoItem, out ushort h)) return h;
            errors.Add($"物品 {owner} 引用未知弹药 {ammoItem}");
            return 0;
        }

        /// <summary>对话树构建(M4):角色挂接 / 节点/选项动作 / 任务引用解析。</summary>
        private void BuildDialogues(Dictionary<string, RawDialogue> raw,
            Dictionary<string, ushort> dialogueIdByName, List<string> errors)
        {
            List<DialogueDto> list = new List<DialogueDto>();
            foreach (KeyValuePair<string, RawDialogue> kv in OrderById(raw))
            {
                RawDialogue d = kv.Value;
                byte role = d.NpcRole switch
                {
                    "none" => 0,
                    "farmer" => 1,
                    "merchant" => 2,
                    "guard" => 3,
                    _ => 0xFF,
                };
                if (role == 0xFF)
                {
                    errors.Add($"对话 {kv.Key}:未知 npc_role \"{d.NpcRole}\"");
                    continue;
                }
                var nodeIds = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < d.Nodes.Length; i++)
                {
                    if (d.Nodes[i].Id.Length == 0)
                        errors.Add($"对话 {kv.Key}:节点缺 id");
                    else
                        nodeIds.Add(d.Nodes[i].Id);
                }
                string start = d.Start.Length > 0 ? d.Start : (d.Nodes.Length > 0 ? d.Nodes[0].Id : string.Empty);
                if (start.Length > 0 && !nodeIds.Contains(start))
                    errors.Add($"对话 {kv.Key}:start 节点 {start} 不存在");

                var nodes = new DialogueNodeDto[d.Nodes.Length];
                for (int i = 0; i < d.Nodes.Length; i++)
                {
                    RawDialogueNode rn = d.Nodes[i];
                    var options = new DialogueOptionDto[rn.Options.Length];
                    for (int j = 0; j < rn.Options.Length; j++)
                    {
                        RawDialogueOption ro = rn.Options[j];
                        DialogueAction action = ro.Action switch
                        {
                            "close" or "" => DialogueAction.Close,
                            "trade" => DialogueAction.Trade,
                            "quest_accept" => DialogueAction.QuestAccept,
                            "next" => DialogueAction.Next,
                            _ => (DialogueAction)0xFF,
                        };
                        if ((byte)action == 0xFF)
                            errors.Add($"对话 {kv.Key}:未知动作 \"{ro.Action}\"");
                        ushort questRef = 0;
                        if (ro.Quest.Length > 0
                            && (!_questIdByName.TryGetValue(ro.Quest, out questRef) || questRef == 0))
                            errors.Add($"对话 {kv.Key}:引用未知任务 {ro.Quest}");
                        if (action == DialogueAction.Next
                            && ro.Next.Length > 0 && !nodeIds.Contains(ro.Next))
                            errors.Add($"对话 {kv.Key}:next 节点 {ro.Next} 不存在");
                        options[j] = new DialogueOptionDto(ro.TextKey, ro.Text, action, questRef, ro.Next);
                    }
                    nodes[i] = new DialogueNodeDto(rn.Id, rn.TextKey, rn.Text, options);
                }
                ushort id = dialogueIdByName[kv.Key];
                list.Add(new DialogueDto(id, role, start, nodes));
                _dialogueByRole[role] = id;
            }
            _dialogues = ToHandleArray(list, x => x.Id);
        }

        /// <summary>知识构建(四途径;param_ref 解析为知识句柄)。</summary>
        private void BuildKnowledge(Dictionary<string, RawKnowledge> raw, ContentDB db, List<string> errors)
        {
            List<KnowledgeDto> list = new List<KnowledgeDto>();
            foreach (KeyValuePair<string, RawKnowledge> kv in OrderById(raw))
            {
                RawKnowledge r = kv.Value;
                var paths = new KnowledgeUnlockPath[r.Paths.Length];
                for (int i = 0; i < r.Paths.Length; i++)
                {
                    ushort paramRef = 0;
                    if (r.Paths[i].ParamRef.Length > 0)
                    {
                        if (!_knowledgeIdByName.TryGetValue(r.Paths[i].ParamRef, out paramRef))
                            errors.Add($"知识 {kv.Key} 引用未知知识 {r.Paths[i].ParamRef}");
                    }
                    paths[i] = new KnowledgeUnlockPath(r.Paths[i].Type, r.Paths[i].Param, paramRef);
                }
                var recipes = new ushort[r.RecipesUnlocked.Length];
                for (int i = 0; i < recipes.Length; i++)
                {
                    if (!_recipeIdByName.TryGetValue(r.RecipesUnlocked[i], out recipes[i]))
                        errors.Add($"知识 {kv.Key} 引用未知配方 {r.RecipesUnlocked[i]}");
                }
                list.Add(new KnowledgeDto(_knowledgeIdByName[kv.Key], paths, recipes));
            }
            _knowledge = ToHandleArray(list, x => x.Id);
        }

        /// <summary>配方构建(材料/产物/工作站/知识引用解析)。</summary>
        private void BuildRecipes(Dictionary<string, RawRecipe> raw, ContentDB db, List<string> errors)
        {
            List<RecipeDto> list = new List<RecipeDto>();
            foreach (KeyValuePair<string, RawRecipe> kv in OrderById(raw))
            {
                RawRecipe r = kv.Value;
                var inputs = new RecipeInputSpec[r.Inputs.Length];
                for (int i = 0; i < r.Inputs.Length; i++)
                {
                    ushort itemId = _itemIdByName.TryGetValue(r.Inputs[i].ItemId, out ushort ih) ? ih : (ushort)0;
                    if (itemId == 0) errors.Add($"配方 {kv.Key} 引用未知物品 {r.Inputs[i].ItemId}");
                    inputs[i] = new RecipeInputSpec(itemId, r.Inputs[i].Count);
                }
                ushort output = _itemIdByName.TryGetValue(r.OutputItem, out ushort oh) ? oh : (ushort)0;
                if (output == 0) errors.Add($"配方 {kv.Key} 引用未知产物 {r.OutputItem}");
                // station = 携带物品/方块(兼容 block: 前缀);station_block = 邻近方块。
                // 两者可同时存在(如「锻造工具 + 工作台」),由 ItemCore 依次校验。
                ushort stationItem = 0;
                ushort stationBlock = 0;
                if (r.Station.Length > 0)
                {
                    if (r.Station.StartsWith("block:", StringComparison.Ordinal))
                    {
                        if (_blockIdByName.TryGetValue(r.Station, out ushort bh)) stationBlock = bh;
                        else errors.Add($"配方 {kv.Key} 引用未知工作站方块 {r.Station}");
                    }
                    else if (_itemIdByName.TryGetValue(r.Station, out ushort sh))
                    {
                        stationItem = sh;
                    }
                    else
                    {
                        errors.Add($"配方 {kv.Key} 引用未知工作站物品 {r.Station}");
                    }
                }
                if (r.StationBlock.Length > 0)
                {
                    if (stationBlock != 0)
                        errors.Add($"配方 {kv.Key} 同时配置了 station(block:) 与 station_block");
                    else if (_blockIdByName.TryGetValue(r.StationBlock, out ushort sbh))
                        stationBlock = sbh;
                    else
                        errors.Add($"配方 {kv.Key} 引用未知工作站方块 {r.StationBlock}");
                }
                ushort knowledgeReq = r.KnowledgeReq.Length > 0
                    ? (_knowledgeIdByName.TryGetValue(r.KnowledgeReq, out ushort kh) ? kh : (ushort)0)
                    : (ushort)0;
                if (r.KnowledgeReq.Length > 0 && knowledgeReq == 0)
                    errors.Add($"配方 {kv.Key} 引用未知知识 {r.KnowledgeReq}");
                list.Add(new RecipeDto(_recipeIdByName[kv.Key], inputs,
                    new RecipeOutputSpec(output, r.OutputCount), stationItem, knowledgeReq, r.TimeTicks, r.Direction,
                    stationBlock));
            }
            _recipes = ToHandleArray(list, x => x.Id);
        }

        /// <summary>采集物构建:loot_table/seed_item 引用解析 + 地形反查索引。</summary>
        private void BuildGatherables(Dictionary<string, RawGatherable> raw, ContentDB db, List<string> errors)
        {
            List<GatherableDto> list = new List<GatherableDto>();
            foreach (KeyValuePair<string, RawGatherable> kv in OrderById(raw))
            {
                RawGatherable r = kv.Value;
                uint lootTable = r.LootTable.Length > 0
                    ? (_lootIdByName.TryGetValue(r.LootTable, out uint lh) ? lh : 0)
                    : 0;
                if (r.LootTable.Length > 0 && lootTable == 0) errors.Add($"采集物 {kv.Key} 引用未知掉落表 {r.LootTable}");
                ushort seedItem = r.SeedItem.Length > 0
                    ? (_itemIdByName.TryGetValue(r.SeedItem, out ushort si) ? si : (ushort)0)
                    : (ushort)0;
                if (r.SeedItem.Length > 0 && seedItem == 0) errors.Add($"采集物 {kv.Key} 引用未知种子 {r.SeedItem}");
                if (r.Category == GatherableCategory.Vein && r.RespawnTicks > 0)
                    errors.Add($"采集物 {kv.Key}:矿脉类不得配置 respawn_ticks");
                ushort id = _gatherableIdByName[kv.Key];
                list.Add(new GatherableDto(id, r.Category, r.ScatterBase, r.TerrainId, r.ToolTier,
                    r.ProficiencyReq, lootTable, r.RespawnTicks, seedItem, r.ScatterWeight,
                    r.Hardness, r.ToolType, r.HarvestCharges));
                // 地形反查索引(重复地形 ID = 错误;同一地形只能对应一个采集物)
                if (_terrainToGatherable.ContainsKey(r.TerrainId))
                    errors.Add($"采集物 {kv.Key}:地形 ID {r.TerrainId} 已被 {_terrainToGatherable[r.TerrainId]} 占用");
                else
                    _terrainToGatherable[r.TerrainId] = id;
            }
            _gatherables = ToHandleArray(list, x => x.Id);
        }

        /// <summary>方块硬度表构建(M5):按方块 ID 索引;重复/越界 = 错误。</summary>
        private void BuildBlocks(Dictionary<string, RawBlock> raw, List<string> errors)
        {
            var blocks = new BlockDto[256];
            foreach (KeyValuePair<string, RawBlock> kv in OrderById(raw))
            {
                RawBlock r = kv.Value;
                if (r.BlockId <= 0 || r.BlockId >= blocks.Length) continue;
                if (blocks[r.BlockId].BlockId != 0)
                {
                    errors.Add($"方块 {kv.Key}:block_id {r.BlockId} 重复");
                    continue;
                }
                blocks[r.BlockId] = new BlockDto((ushort)r.BlockId, r.Hardness, r.ToolType, r.ToolTier);
                _blockIdByName[kv.Key] = (ushort)r.BlockId;
            }
            _blocks = blocks;
        }

        /// <summary>作物构建:基因表/产物引用解析(产物物品 ID 串在 Parse 期保存于 YieldItemIds)。</summary>
        /// <summary>群系构建:分类/气候带/地面样式 + 采集物散布引用解析。</summary>
        private void BuildBiomes(Dictionary<string, RawBiome> raw, ContentDB db, List<string> errors)
        {
            List<BiomeDto> list = new List<BiomeDto>();
            foreach (KeyValuePair<string, RawBiome> kv in OrderById(raw))
            {
                RawBiome r = kv.Value;
                BiomeCategory category = r.Category switch
                {
                    "temperate" => BiomeCategory.Temperate,
                    "extreme" => BiomeCategory.Extreme,
                    "special" => BiomeCategory.Special,
                    "magic" => BiomeCategory.Magic,
                    _ => (BiomeCategory)0xFF,
                };
                if ((byte)category == 0xFF) errors.Add($"群系 {kv.Key}:未知 category \"{r.Category}\"");
                if (r.Ground.Length == 0) errors.Add($"群系 {kv.Key}:缺少 ground(表现层地面样式)");
                var entries = new List<BiomeScatterEntry>();
                if (r.HasScatter)
                {
                    for (int i = 0; i < r.ScatterIds.Length; i++)
                    {
                        if (!_gatherableIdByName.TryGetValue(r.ScatterIds[i], out ushort gh) || gh == 0)
                        {
                            errors.Add($"群系 {kv.Key}:引用未知采集物 {r.ScatterIds[i]}");
                            continue;
                        }
                        if (r.ScatterWeights[i] > 0)
                            entries.Add(new BiomeScatterEntry(gh, r.ScatterWeights[i]));
                    }
                }
                var spawnRules = new List<BiomeSpawnRule>();
                for (int i = 0; i < r.SpawnRuleSpecs.Length; i++)
                {
                    SpawnRuleSpec spec = r.SpawnRuleSpecs[i];
                    if (!_raceIdByName.TryGetValue(spec.Race, out ushort race) || race == 0)
                    {
                        errors.Add($"群系 {kv.Key}:刷怪规则引用未知种族 {spec.Race}");
                        continue;
                    }
                    ushort cls = 0;
                    if (spec.Class.Length > 0
                        && (!_classIdByName.TryGetValue(spec.Class, out cls) || cls == 0))
                    {
                        errors.Add($"群系 {kv.Key}:刷怪规则引用未知职业 {spec.Class}");
                        continue;
                    }
                    if (spec.Weight <= 0) continue;
                    spawnRules.Add(new BiomeSpawnRule(race, cls, spec.Weight, spec.NightOnly,
                        spec.MinDistance, spec.MaxDistance));
                }
                ushort id = _biomeIdByName[kv.Key];
                list.Add(new BiomeDto(id, r.NameKey, category, r.TempBand, r.HumBand,
                    r.Ground, entries.ToArray(), r.HasScatter, spawnRules.ToArray(),
                    r.Weight, r.GrassWeight, r.StoneWeight, r.WaterWeight));
            }
            _biomes = ToHandleArray(list, x => x.Id);
        }

        private void BuildCrops(Dictionary<string, RawCrop> raw, ContentDB db, List<string> errors)
        {
            List<CropDto> list = new List<CropDto>();
            foreach (KeyValuePair<string, RawCrop> kv in OrderById(raw))
            {
                RawCrop r = kv.Value;
                ushort geneTable = r.GeneTable.Length > 0
                    ? (_geneIdByName.TryGetValue(r.GeneTable, out ushort gh) ? gh : (ushort)0)
                    : (ushort)0;
                if (r.GeneTable.Length > 0 && geneTable == 0) errors.Add($"作物 {kv.Key} 引用未知基因表 {r.GeneTable}");
                var yields = new CropYieldSpec[r.Yields.Length];
                for (int i = 0; i < r.Yields.Length; i++)
                {
                    string itemStr = i < r.YieldItemIds.Length ? r.YieldItemIds[i] : string.Empty;
                    ushort itemId = itemStr.Length > 0
                        ? (_itemIdByName.TryGetValue(itemStr, out ushort ih) ? ih : (ushort)0)
                        : (ushort)0;
                    if (itemId == 0) errors.Add($"作物 {kv.Key} 引用未知产物 {itemStr}");
                    yields[i] = new CropYieldSpec(itemId, r.Yields[i].CountMin, r.Yields[i].CountMax);
                }
                ushort seedItem = 0;
                if (r.SeedItem.Length > 0)
                {
                    if (!_itemIdByName.TryGetValue(r.SeedItem, out seedItem))
                    {
                        errors.Add($"作物 {kv.Key} 引用未知种子 {r.SeedItem}");
                        seedItem = 0;
                    }
                    else if (TryGetItem(seedItem, out ItemDto seed) && (seed.Tags & ItemTags.Seed) == 0)
                    {
                        errors.Add($"作物 {kv.Key} 种子 {r.SeedItem} 缺 seed 标签");
                    }
                }
                ushort cropId = _cropIdByName[kv.Key];
                if (seedItem != 0)
                {
                    if (_cropBySeed.ContainsKey(seedItem))
                        errors.Add($"种子 {r.SeedItem} 已映射到作物 #{_cropBySeed[seedItem]},不允许重复");
                    else
                        _cropBySeed[seedItem] = cropId;
                }
                list.Add(new CropDto(cropId, geneTable, r.Stages, yields, r.Env, r.PestResistanceBase,
                    seedItem, r.PlantingTerms, r.GrowthDays,
                    r.OffSeasonYieldMult, r.OffSeasonQualityMult,
                    r.OffSeasonPestAdd, r.OffSeasonInputMult, r.RegrowDays,
                    r.SuitabilityFalloffTerms, r.NeedsWatering, r.IsPaddy, r.HarvestMethod,
                    r.HarvestMinQuality, r.HarvestMaxQuality, r.ExtraHarvestChance,
                    r.HarvestMaxIncreasePerFarmingLevel, r.HarvestExp, r.SeedReturnChance,
                    r.SeedReturnMin, r.SeedReturnMax, r.Family));
            }
            _crops = ToHandleArray(list, x => x.Id);
        }

        /// <summary>基因表构建:位点/等位基因已含解析后的 stat 修正;跨种族扰动率直接入表。</summary>
        private void BuildGenes(Dictionary<string, RawGene> raw, List<string> errors)
        {
            List<GeneDto> list = new List<GeneDto>();
            foreach (KeyValuePair<string, RawGene> kv in OrderById(raw))
            {
                ushort id = _geneIdByName[kv.Key];
                // CompGenome.Buf512 每位点 4 字节:最多 128 位点,超出会截断/越界。
                int maxLoci = Buf512<byte>.Capacity / 4;
                if (kv.Value.Loci.Length > maxLoci)
                    errors.Add($"基因表 {kv.Key} 位点数超限({kv.Value.Loci.Length} > {maxLoci})");
                var crossCompat = new List<GeneCrossCompat>();
                for (int i = 0; i < kv.Value.CrossCompat.Length; i++)
                {
                    (string species, byte[] map) = kv.Value.CrossCompat[i];
                    if (!_geneIdByName.TryGetValue(species, out ushort other) || other == 0)
                    {
                        errors.Add($"基因表 {kv.Key} cross_compat 引用未知父系基因表 {species}");
                        continue;
                    }
                    crossCompat.Add(new GeneCrossCompat(other, map));
                }
                list.Add(new GeneDto(id, kv.Value.Loci, kv.Value.CrossPerturb, crossCompat.ToArray()));
            }
            _genes = ToHandleArray(list, x => x.Id);
        }

        /// <summary>机器构建:加工配方物品引用解析(原始物品 ID 串 → 句柄)。</summary>
        private void BuildMachines(Dictionary<string, RawMachine> raw, ContentDB db, List<string> errors)
        {
            List<MachineDto> list = new List<MachineDto>();
            foreach (KeyValuePair<string, RawMachine> kv in OrderById(raw))
            {
                RawMachine r = kv.Value;
                MachineProcessSpec? process = null;
                if (r.ProcessInputs.Length > 0 || r.ProcessOutputs.Length > 0)
                {
                    var inputs = new ushort[r.ProcessInputs.Length];
                    for (int i = 0; i < r.ProcessInputs.Length; i++)
                    {
                        inputs[i] = _itemIdByName.TryGetValue(r.ProcessInputs[i], out ushort ih) ? ih : (ushort)0;
                        if (inputs[i] == 0) errors.Add($"机器 {kv.Key} 引用未知输入物品 {r.ProcessInputs[i]}");
                    }
                    var outputs = new ushort[r.ProcessOutputs.Length];
                    for (int i = 0; i < r.ProcessOutputs.Length; i++)
                    {
                        outputs[i] = _itemIdByName.TryGetValue(r.ProcessOutputs[i], out ushort oh) ? oh : (ushort)0;
                        if (outputs[i] == 0) errors.Add($"机器 {kv.Key} 引用未知输出物品 {r.ProcessOutputs[i]}");
                    }
                    process = new MachineProcessSpec(inputs, outputs, Math.Max(1, r.ProcessDuration));
                }
                ushort knowledgeReq = 0;
                if (r.KnowledgeReq.Length > 0
                    && !_knowledgeIdByName.TryGetValue(r.KnowledgeReq, out knowledgeReq))
                    errors.Add($"机器 {kv.Key} 引用未知知识 {r.KnowledgeReq}");
                ushort spawnRace = 0;
                if (r.SpawnRace.Length > 0
                    && !_raceIdByName.TryGetValue(r.SpawnRace, out spawnRace))
                    errors.Add($"机器 {kv.Key} 引用未知刷怪种族 {r.SpawnRace}");
                MachineFarmActions farmActions = MachineFarmActions.None;
                for (int i = 0; i < r.FarmActions.Length; i++)
                {
                    farmActions |= r.FarmActions[i] switch
                    {
                        "water" => MachineFarmActions.Water,
                        "harvest" => MachineFarmActions.Harvest,
                        "plant" => MachineFarmActions.Plant,
                        "hatch" => MachineFarmActions.Hatch,
                        _ => MachineFarmActions.None,
                    };
                }
                byte ports = r.Ports != 0 ? r.Ports : DefaultPorts(r.Category, r.LogicRole);
                list.Add(new MachineDto(_machineIdByName[kv.Key], r.Category, process, knowledgeReq,
                    farmActions, r.FarmRadius, spawnRace, Math.Max(1, r.SpawnInterval),
                    Math.Max(0, r.SpawnMax), r.LogicRole, r.WaterIntakeRadius, r.Interval,
                    r.Range, ports, r.DefaultRot, r.ToolTier, r.Threshold));
            }
            _machines = ToHandleArray(list, x => x.Id);
        }

        /// <summary>未显式配置 ports 时按类别/逻辑角色给默认端口。</summary>
        private static byte DefaultPorts(MachineCategory category, LogicRole role)
        {
            if (category == MachineCategory.Wire) return MachinePorts.All;
            if (category != MachineCategory.Logic) return MachinePorts.AllIn | MachinePorts.AllOut;
            return role switch
            {
                LogicRole.Switch or LogicRole.Clock or LogicRole.Detector => MachinePorts.AllOut,
                LogicRole.Lamp => MachinePorts.AllIn,
                _ => MachinePorts.AllIn | MachinePorts.AllOut,
            };
        }

        /// <summary>任务构建:目标引用按类型解析(race → item → gatherable → knowledge),奖励引用解析。</summary>
        private void BuildQuests(Dictionary<string, RawQuest> raw, ContentDB db, List<string> errors)
        {
            List<QuestDto> list = new List<QuestDto>();
            foreach (KeyValuePair<string, RawQuest> kv in OrderById(raw))
            {
                RawQuest r = kv.Value;
                var stages = new QuestStageSpec[r.Stages.Length];
                for (int s = 0; s < r.Stages.Length; s++)
                {
                    RawQuestStage rs = r.Stages[s];
                    var objectives = new QuestObjectiveSpec[rs.Objectives.Length];
                    for (int i = 0; i < rs.Objectives.Length; i++)
                    {
                        RawQuestObjective ro = rs.Objectives[i];
                        ushort target = ResolveQuestTarget(ro.Type, ro.Target, kv.Key, errors);
                        objectives[i] = new QuestObjectiveSpec(ro.Type, target, Math.Max(1, ro.Count));
                    }
                    var rewardItems = new ushort[rs.RewardItems.Length];
                    for (int i = 0; i < rewardItems.Length; i++)
                    {
                        rewardItems[i] = _itemIdByName.TryGetValue(rs.RewardItems[i], out ushort ih) ? ih : (ushort)0;
                        if (rewardItems[i] == 0) errors.Add($"任务 {kv.Key} 引用未知奖励物品 {rs.RewardItems[i]}");
                    }
                    uint rewardPassive = rs.RewardPassive.Length > 0
                        ? (_passiveIdByName.TryGetValue(rs.RewardPassive, out uint ph) ? ph : 0)
                        : 0;
                    if (rs.RewardPassive.Length > 0 && rewardPassive == 0)
                        errors.Add($"任务 {kv.Key} 引用未知奖励被动 {rs.RewardPassive}");
                    stages[s] = new QuestStageSpec(objectives,
                        new QuestRewardSpec(rewardItems, rs.RewardExp, rewardPassive));
                }
                var dynamic = new QuestDynamicParams(Array.Empty<ushort>(), 0, 0, Array.Empty<ushort>());
                if (r.Chain == QuestChain.Dynamic)
                {
                    var pool = new ushort[r.Dynamic.TargetPool.Length];
                    for (int i = 0; i < pool.Length; i++)
                    {
                        // M5:动态目标池按首目标类型解析(collect 物品 / gather 采集物 /
                        // kill 种族 / build 方块),不能只查 item 表。
                        pool[i] = ResolveQuestTargetRef(r.Dynamic.TargetPool[i]);
                        if (pool[i] == 0) errors.Add($"任务 {kv.Key} 动态模板引用未知目标 {r.Dynamic.TargetPool[i]}");
                    }
                    var rewards = new ushort[r.Dynamic.RewardPool.Length];
                    for (int i = 0; i < rewards.Length; i++)
                    {
                        rewards[i] = _itemIdByName.TryGetValue(r.Dynamic.RewardPool[i], out ushort ih) ? ih : (ushort)0;
                        if (rewards[i] == 0) errors.Add($"任务 {kv.Key} 动态模板引用未知奖励 {r.Dynamic.RewardPool[i]}");
                    }
                    dynamic = new QuestDynamicParams(pool, r.Dynamic.CountMin, r.Dynamic.CountMax, rewards);
                }
                var prereqs = new ushort[r.Prerequisites.Length];
                for (int i = 0; i < prereqs.Length; i++)
                {
                    if (_questIdByName.TryGetValue(r.Prerequisites[i], out ushort qh))
                        prereqs[i] = qh;
                    else
                        errors.Add($"任务 {kv.Key} 引用未知前置任务 {r.Prerequisites[i]}");
                }
                list.Add(new QuestDto(_questIdByName[kv.Key], r.Chain, stages, dynamic, prereqs, r.NpcRef));
            }
            _quests = ToHandleArray(list, x => x.Id);
        }

        /// <summary>
        /// M8:主/支线任务的 npc_ref 与 data/dialogues 的 quest_accept 选项一致性校验。
        /// 不改变运行期接取路径(仍由对话数据驱动),只防止两边漂移。
        /// </summary>
        private void ValidateQuestNpcRefs(List<string> errors)
        {
            var offered = new HashSet<(ushort Quest, byte Role)>();
            for (int d = 1; d <= _dialogues.Length; d++)
            {
                if (!TryGetDialogue((ushort)d, out DialogueDto dlg)) continue; // 稀疏句柄不能提前终止
                for (int n = 0; n < dlg.Nodes.Length; n++)
                {
                    DialogueOptionDto[] opts = dlg.Nodes[n].Options;
                    for (int i = 0; i < opts.Length; i++)
                        if (opts[i].Action == DialogueAction.QuestAccept && opts[i].QuestRef != 0)
                            offered.Add((opts[i].QuestRef, dlg.NpcRole));
                }
            }

            for (int q = 1; q <= _quests.Length; q++)
            {
                if (!TryGetQuest((ushort)q, out QuestDto quest)) continue; // 稀疏句柄不能提前终止
                if (quest.Chain != QuestChain.Main && quest.Chain != QuestChain.Side) continue;
                if (string.IsNullOrEmpty(quest.NpcRef))
                {
                    errors.Add($"任务 {q} 缺少 npc_ref(主/支线必须指定发布者角色)");
                    continue;
                }
                byte role = quest.NpcRef switch
                {
                    "farmer" => 1,
                    "merchant" => 2,
                    "guard" => 3,
                    _ => 0,
                };
                if (role == 0)
                {
                    errors.Add($"任务 {q} 的 npc_ref {quest.NpcRef} 非法(只允许 farmer/merchant/guard)");
                    continue;
                }
                if (!offered.Contains(((ushort)q, role)))
                    errors.Add($"任务 {q} 的 npc_ref {quest.NpcRef} 与对话表不一致(没有对应角色提供该任务)");
            }
        }

    }
}
