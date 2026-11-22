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
        // ==================== 表解析器 ====================

        private static RawAchievement? ParseAchievement(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var a = new RawAchievement
            {
                Id = id,
                Name = OptString(e, "name"),
                Description = OptString(e, "description"),
                Hidden = OptBool(e, "hidden"),
            };
            string cat = OptString(e, "category");
            a.Category = cat switch
            {
                "life" => AchievementCategory.Life,
                "explore" => AchievementCategory.Explore,
                _ => AchievementCategory.Main,
            };
            var objectives = new List<RawQuestObjective>();
            if (e.TryGetProperty("objectives", out JsonElement oArr) && oArr.ValueKind == JsonValueKind.Array)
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
                    if ((byte)ot == 0xFF) errors.Add($"{file}:成就 {id} 未知目标类型 {type}");
                    objectives.Add(new RawQuestObjective { Type = ot, Target = OptString(o, "target"), Count = OptInt(o, "count", 1) });
                }
            }
            if (objectives.Count == 0) errors.Add($"{file}:成就 {id} 至少需要一个 objectives");
            a.Objectives = objectives.ToArray();
            if (e.TryGetProperty("reward", out JsonElement rw) && rw.ValueKind == JsonValueKind.Object)
            {
                var items = new List<string>();
                if (rw.TryGetProperty("items", out JsonElement itArr) && itArr.ValueKind == JsonValueKind.Array)
                    foreach (JsonElement it in itArr.EnumerateArray())
                        if (it.ValueKind == JsonValueKind.String) items.Add(it.GetString()!);
                a.RewardItems = items.ToArray();
                a.RewardExp = OptInt(rw, "exp", 0);
                a.RewardPassive = OptString(rw, "passive_id");
            }
            return a;
        }

        private static RawItem? ParseItem(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var r = new RawItem { Id = id };
            r.MainCategory = ParseEnum(e, "main_category", ItemCategory.Consumable, errors, file);
            r.Tags = ParseItemTags(e, errors, file);
            r.Direction = ParseDirection(e, errors, file);
            r.StackSize = OptInt(e, "stack_size", 99);
            r.ToolTier = (byte)OptInt(e, "tool_tier", 0);
            r.EquipSlot = ParseEquipSlot(e, errors, file);
            r.BlockId = (ushort)OptInt(e, "block_id", 0);
            r.InteractKind = ParseEnum(e, "interact_kind", ItemInteractKind.None, errors, file);
            r.KnowledgeReq = OptString(e, "knowledge_req");
            r.PriceBase = OptFp(e, "price_base", Fp32.Zero, errors, file);
            r.CapturePower = OptInt(e, "capture_power", 0);
            r.UseEffectsJson = RawArrayText(e, "use_effects");
            r.StatContrib = ParseStatMods(e, errors, file, "stat_contrib");
            r.Warmth = OptInt(e, "warmth", 0);
            r.WeaponSkills = OptStringArray(e, "weapon_skills");
            r.Material = OptString(e, "material");
            r.Durability = OptInt(e, "durability", 0);
            r.Parts = OptStringArray(e, "parts");
            r.ToolType = ParseToolKind(OptString(e, "tool_type"), file, id, errors);
            r.AttackRange = Math.Max(1, OptInt(e, "attack_range", 1));
            r.AmmoItem = OptString(e, "ammo_item");
            return r;
        }

        /// <summary>工具类型字符串 → ToolKind(空 = 任意;未知记错)。</summary>
        private static byte ParseToolKind(string text, string file, string id, List<string> errors)
        {
            if (text.Length == 0) return ToolKind.None;
            byte kind = ToolKind.Parse(text);
            if (kind == ToolKind.None)
                errors.Add($"{file}: {id} 未知 tool_type '{text}'(允许 pickaxe/axe/shovel)");
            return kind;
        }

        /// <summary>tags 数组 → 位集(05 items.tags;未知标签记错)。</summary>
        private static ItemTags ParseItemTags(JsonElement e, List<string> errors, string file)
        {
            ItemTags tags = ItemTags.None;
            if (!e.TryGetProperty("tags", out JsonElement arr) || arr.ValueKind != JsonValueKind.Array) return tags;
            foreach (JsonElement t in arr.EnumerateArray())
            {
                if (t.ValueKind != JsonValueKind.String) continue;
                tags |= t.GetString() switch
                {
                    "edible" => ItemTags.Edible,
                    "drinkable" => ItemTags.Drinkable,
                    "throwable" => ItemTags.Throwable,
                    "fuel" => ItemTags.Fuel,
                    "interactable" => ItemTags.Interactable,
                    "capture" => ItemTags.Capture,
                    "currency" => ItemTags.Currency,
                    "medicine" => ItemTags.Medicine,
                    "seed" => ItemTags.Seed,
                    "fertilizer" => ItemTags.Fertilizer,
                    "pesticide" => ItemTags.Pesticide,
                    "watering_can" => ItemTags.WateringCan, "mutagen" => ItemTags.Mutagen,
                    _ => ItemTags.None,
                };
                if (t.GetString() is string s && !TagNames.Contains(s))
                    errors.Add($"{file}:未知用途标签 {s}");
            }
            return tags;
        }

        /// <summary>合法用途标签名集合(校验用)。</summary>
        private static readonly System.Collections.Generic.HashSet<string> TagNames =
            new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal)
            { "edible", "drinkable", "throwable", "fuel", "interactable", "capture", "currency", "medicine", "seed",
              "fertilizer", "pesticide", "watering_can", "mutagen" };

        /// <summary>equip_slot 字符串 → 槽位编号(0 = none)。</summary>
        private static byte ParseEquipSlot(JsonElement e, List<string> errors, string file)
        {
            string slot = OptString(e, "equip_slot");
            return slot switch
            {
                "" or "none" => (byte)0,
                "weapon" => (byte)1,
                "armor" => (byte)2,
                "accessory" => (byte)3,
                _ => (byte)0,
            };
        }

        /// <summary>direction 字符串 → 枚举(05 direction 字段;缺失/空 = 中立 0xFF;未知值记错)。</summary>
        private static byte ParseDirection(JsonElement e, List<string> errors, string file)
        {
            if (!e.TryGetProperty("direction", out JsonElement el) || el.ValueKind != JsonValueKind.String)
                return 0xFF;
            string dir = el.GetString() ?? string.Empty;
            if (dir.Length == 0) return 0xFF;
            byte d = dir switch
            {
                "gather" => (byte)Direction.Gather,
                "farm" => (byte)Direction.Farm,
                "herd" => (byte)Direction.Herd,
                "combat" => (byte)Direction.Combat,
                "economy" => (byte)Direction.Economy,
                "tech" => (byte)Direction.Tech,
                _ => (byte)0xFF,
            };
            if (d == 0xFF) errors.Add($"{file}:未知方向 {dir}");
            return d;
        }

        private static RawPart? ParsePart(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            return new RawPart
            {
                Id = id,
                NameKey = OptString(e, "name_key"),
                Slot = OptString(e, "slot"),
                Material = OptString(e, "material"),
                StatContrib = ParseStatMods(e, errors, file, "stat_contrib"),
            };
        }

        private static byte ReqByte(JsonElement e, string prop, List<string> errors, string file)
        {
            int v = ReqInt(e, prop, errors, file);
            if (v is < 0 or > 255)
            {
                errors.Add($"{file}:字段 {prop} 越界 {v}(应为 0..255)");
                return (byte)Math.Clamp(v, 0, 255);
            }
            return (byte)v;
        }

        private static RawRace? ParseRace(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var r = new RawRace { Id = id };
            if (!e.TryGetProperty("stat_base", out JsonElement sb) || sb.ValueKind != JsonValueKind.Object)
            {
                errors.Add($"{file}:种族 {id} 缺少 stat_base 对象");
                return null;
            }
            r.Str = ReqByte(sb, "strength", errors, file);
            r.Agi = ReqByte(sb, "agility", errors, file);
            r.Int = ReqByte(sb, "intellect", errors, file);
            r.Vit = ReqByte(sb, "constitution", errors, file);
            r.Passives = ReqStringArray(e, "passives", errors, file);
            r.InitialSkills = ReqStringArray(e, "initial_skills", errors, file);
            r.Direction = ParseDirection(e, errors, file);
            r.EggLaying = e.TryGetProperty("egg_laying", out JsonElement egg) && egg.ValueKind == JsonValueKind.True;
            r.NameKey = OptString(e, "name_key");
            r.Description = OptString(e, "description");
            r.MaxChaseDistance = Math.Clamp(OptInt(e, "max_chase_distance", 0), 0, 255);
            r.PlayerSelectable = e.TryGetProperty("player_selectable", out JsonElement pick)
                && pick.ValueKind == JsonValueKind.True;
            r.Tier = ParseEnum(e, "power_tier", PowerTier.Standard, errors, file);
            if (r.PlayerSelectable && !e.TryGetProperty("power_tier", out _))
                errors.Add($"{file}:player_selectable=true 时必须提供 power_tier");
            return r;
        }

        private static RawClass? ParseClass(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var c = new RawClass { Id = id };
            c.SkillSlots = ReqStringArray(e, "skill_slots", errors, file);
            c.Passives = ReqStringArray(e, "passives", errors, file);
            c.Direction = ParseDirection(e, errors, file);
            c.ExpCurve = OptString(e, "exp_curve");
            c.NameKey = OptString(e, "name_key");
            c.Description = OptString(e, "description");
            c.PlayerSelectable = e.TryGetProperty("player_selectable", out JsonElement pick)
                && pick.ValueKind == JsonValueKind.True;
            c.Tier = ParseEnum(e, "power_tier", PowerTier.Standard, errors, file);
            if (c.PlayerSelectable && !e.TryGetProperty("power_tier", out _))
                errors.Add($"{file}:player_selectable=true 时必须提供 power_tier");
            c.StatGrowth = ParseClassGrowth(e, errors, file);
            return c;
        }

        private static RawStatus? ParseStatus(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var s = new RawStatus { Id = id };
            s.MaxStacks = (byte)ReqInt(e, "max_stacks", errors, file);
            s.StackRule = ParseEnum(e, "stack_rule", StatusStackRule.Refresh, errors, file);
            s.DurationTicks = ReqInt(e, "duration_ticks", errors, file);
            s.ShieldPerStack = OptFp(e, "shield_per_stack", Fp32.Zero, errors, file);
            s.ControlType = ParseEnum(e, "control_type", ControlType.None, errors, file);
            // M0:conflict_group 一律 0(冲突组注册表 M1 随状态铺量引入;数据字段保留)
            s.ConflictGroup = 0;

            s.StatMods = ParseStatMods(e, errors, file);
            s.TickEffectsJson = RawArrayText(e, "tick_effects");
            s.DamageTag = OptString(e, "damage_tag");
            return s;
        }

        private static RawDialogue? ParseDialogue(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var d = new RawDialogue
            {
                Id = id,
                NpcRole = OptString(e, "npc_role"),
                Start = OptString(e, "start"),
            };
            if (e.TryGetProperty("nodes", out JsonElement nodes) && nodes.ValueKind == JsonValueKind.Array)
            {
                var list = new List<RawDialogueNode>();
                foreach (JsonElement n in nodes.EnumerateArray())
                {
                    var node = new RawDialogueNode
                    {
                        Id = OptString(n, "id"),
                        TextKey = OptString(n, "text_key"),
                        Text = OptString(n, "text"),
                    };
                    if (n.TryGetProperty("options", out JsonElement opts) && opts.ValueKind == JsonValueKind.Array)
                    {
                        var oList = new List<RawDialogueOption>();
                        foreach (JsonElement o in opts.EnumerateArray())
                        {
                            oList.Add(new RawDialogueOption
                            {
                                TextKey = OptString(o, "text_key"),
                                Text = OptString(o, "text"),
                                Action = OptString(o, "action"),
                                Quest = OptString(o, "quest"),
                                Next = OptString(o, "next"),
                            });
                        }
                        node.Options = oList.ToArray();
                    }
                    list.Add(node);
                }
                d.Nodes = list.ToArray();
            }
            return d;
        }

        private static RawFaction? ParseFaction(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var f = new RawFaction
            {
                Id = id,
                NameKey = OptString(e, "name_key"),
                DefaultReputation = OptInt(e, "default_reputation", 0),
                HostileThreshold = OptInt(e, "hostile_threshold", -100),
            };
            var deltas = new List<(ushort, int)>();
            if (e.TryGetProperty("act_deltas", out JsonElement arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement d in arr.EnumerateArray())
                {
                    int actType = OptInt(d, "act_type", -1);
                    if (actType < 0 || actType > ushort.MaxValue)
                    {
                        errors.Add($"{file}:派系 {id} act_deltas 的 act_type 非法");
                        continue;
                    }
                    deltas.Add(((ushort)actType, OptInt(d, "delta", 0)));
                }
            }
            f.ActDeltas = deltas.ToArray();
            return f;
        }

        private static RawTown? ParseTown(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var t = new RawTown
            {
                Id = id,
                NameKey = OptString(e, "name_key"),
                X = OptInt(e, "x", 0),
                Y = OptInt(e, "y", 0),
                Faction = OptString(e, "faction"),
            };
            var stock = new List<(string, int)>();
            if (e.TryGetProperty("stock", out JsonElement stockArr) && stockArr.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement s in stockArr.EnumerateArray())
                {
                    string item = OptString(s, "item");
                    if (item.Length == 0)
                    {
                        errors.Add($"{file}:城镇 {id} stock 条目缺 item");
                        continue;
                    }
                    stock.Add((item, OptInt(s, "count", 1)));
                }
            }
            t.Stock = stock.ToArray();
            t.Produce = OptStringArray(e, "produce");
            t.Seeds = OptStringArray(e, "seeds");
            t.Supplies = OptStringArray(e, "supplies");
            var buildings = new List<(int, int, int, int, int)>();
            if (e.TryGetProperty("buildings", out JsonElement bArr) && bArr.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement b in bArr.EnumerateArray())
                {
                    int block = OptInt(b, "block", 0);
                    int w = OptInt(b, "w", 1);
                    int h = OptInt(b, "h", 1);
                    if (block <= 0 || block > 255)
                    {
                        errors.Add($"{file}:城镇 {id} buildings 条目 block 越界 {block}");
                        continue;
                    }
                    if (w <= 0 || h <= 0 || w > 64 || h > 64)
                    {
                        errors.Add($"{file}:城镇 {id} buildings 条目尺寸非法 {w}x{h}");
                        continue;
                    }
                    buildings.Add((block, OptInt(b, "x", 0), OptInt(b, "y", 0), w, h));
                }
            }
            t.Buildings = buildings.ToArray();
            var npcs = new List<(int, int, int, int)>();
            if (e.TryGetProperty("npcs", out JsonElement nArr) && nArr.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement n in nArr.EnumerateArray())
                {
                    int role = OptInt(n, "role", 0);
                    if (role <= 0 || role > 3)
                    {
                        errors.Add($"{file}:城镇 {id} npcs 条目 role 非法 {role}(1 农民/2 商人/3 守卫)");
                        continue;
                    }
                    npcs.Add((role, OptInt(n, "dx", 0), OptInt(n, "dy", 0), OptInt(n, "name", 0)));
                }
            }
            t.Npcs = npcs.ToArray();
            return t;
        }

        private static RawBrain? ParseBrain(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var b = new RawBrain
            {
                Id = id,
                NameKey = OptString(e, "name_key"),
                Race = OptString(e, "race"),
                VisionRadius = OptInt(e, "vision", 0),
            };
            string role = OptString(e, "npc_role");
            if (role.Length > 0)
            {
                b.NpcRole = role switch
                {
                    "none" => 0,
                    "farmer" => 1,
                    "merchant" => 2,
                    "guard" => 3,
                    _ => (sbyte)-2,
                };
                if (b.NpcRole == -2)
                {
                    errors.Add($"{file}:大脑 {id} 未知 npc_role \"{role}\"");
                    b.NpcRole = -1;
                }
            }
            if (e.TryGetProperty("weights", out JsonElement w) && w.ValueKind == JsonValueKind.Object)
            {
                b.Weights[0] = OptInt(w, "combat", 0);
                b.Weights[1] = OptInt(w, "guard", 0);
                b.Weights[2] = OptInt(w, "farm", 0);
                b.Weights[3] = OptInt(w, "gather", 0);
                b.Weights[4] = OptInt(w, "flee", 0);
                b.Weights[5] = OptInt(w, "wander", 0);
            }
            for (int i = 0; i < b.Weights.Length; i++)
                if (b.Weights[i] < 0)
                {
                    errors.Add($"{file}:大脑 {id} 权重为负");
                    b.Weights[i] = 0;
                }
            if (b.VisionRadius < 0)
            {
                errors.Add($"{file}:大脑 {id} vision 为负");
                b.VisionRadius = 0;
            }
            return b;
        }

        private static RawSchedule? ParseSchedule(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var s = new RawSchedule
            {
                Id = id,
                NameKey = OptString(e, "name_key"),
                WorkStart = OptInt(e, "work_start", 6000),
                WorkEnd = OptInt(e, "work_end", 21000),
                HomeWhenOffDuty = !e.TryGetProperty("home_when_off_duty", out JsonElement h)
                                  || h.ValueKind == JsonValueKind.True,
            };
            string role = OptString(e, "npc_role");
            if (role.Length > 0)
            {
                s.NpcRole = role switch
                {
                    "none" => 0,
                    "farmer" => 1,
                    "merchant" => 2,
                    "guard" => 3,
                    _ => (sbyte)-2,
                };
                if (s.NpcRole == -2)
                {
                    errors.Add($"{file}:作息 {id} 未知 npc_role \"{role}\"");
                    s.NpcRole = -1;
                }
            }
            return s;
        }

        private static RawDamageTag? ParseDamageTag(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            return new RawDamageTag { Id = id, NameKey = OptString(e, "name_key") };
        }

        private static RawDamageRule? ParseDamageRule(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var rule = new RawDamageRule
            {
                Id = id,
                DamageType = OptString(e, "damage_type"),
                DefenderTag = OptString(e, "defender_tag"),
            };
            rule.Multiplier = OptFp(e, "multiplier", Fp32.One, errors, file);
            return rule;
        }

        /// <summary>
        /// 解析 stat_mods / stat_contrib 数组(05 两表共用结构):{stat, add?, mult?}。
        /// 未知属性键记错并跳过;add/mult 均为 0 的条目忽略。
        /// </summary>
        private static StatModifier[] ParseStatMods(JsonElement e, List<string> errors, string file,
            string property = "stat_mods")
        {
            if (!e.TryGetProperty(property, out JsonElement modsEl) || modsEl.ValueKind != JsonValueKind.Array)
                return Array.Empty<StatModifier>();
            var mods = new List<StatModifier>();
            foreach (JsonElement m in modsEl.EnumerateArray())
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

        private static RawSkill? ParseSkill(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var s = new RawSkill { Id = id, Kind = SkillKind.Active, BaseMaxLevel = 1 };
            s.CooldownTicks = OptInt(e, "cooldown_ticks", 0);
            s.ManaCost = OptFp(e, "mana_cost", Fp32.Zero, errors, file);
            s.CastTimeTicks = OptInt(e, "cast_time_ticks", 0);
            s.Targeting = ParseEnum(e, "targeting", SkillTargeting.Self, errors, file);
            s.RangeCells = OptInt(e, "range_cells", 1);
            if (e.TryGetProperty("projectile", out JsonElement pj) && pj.ValueKind == JsonValueKind.Object)
                s.ProjectileSpeed = OptFp(pj, "speed", Fp32.Zero, errors, file);
            s.EffectsJson = RawArrayText(e, "effects");
            s.ConditionsJson = RawArrayText(e, "conditions");
            s.Direction = ParseDirection(e, errors, file);
            ParseSkillCommon(e, s, file, errors);
            return s;
        }

        private static RawPassive? ParsePassive(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var p = new RawPassive { Id = id, BaseMaxLevel = 3, PerLevel = Fp32.FromDecimal(0.5m) };
            p.Source = ReqString(e, "source", errors, file);
            if (!TryString(e, "trigger", out string trigger, errors, file)) return null;
            if (!TriggerNames.TryGetValue(trigger, out TriggerPoint tp))
            {
                errors.Add($"{file}:未知触发点 {trigger}");
                return null;
            }
            p.Trigger = tp;
            p.Priority = OptInt(e, "priority", 0);
            p.ConditionsJson = RawArrayText(e, "conditions");
            p.EffectsJson = RawArrayText(e, "effects");
            p.Direction = ParseDirection(e, errors, file);
            p.Description = OptString(e, "description");
            p.NameKey = OptString(e, "name_key");

            // 统一技能字段(缺省保持旧被动行为:general/3 级/线性 +50%/级)
            var common = new RawSkill();
            ParseSkillCommon(e, common, file, errors, defaultKind: SkillKind.Passive,
                defaultTier: SourceTierOf(p.Source));
            p.Kind = common.Kind;
            p.Tier = common.Tier;
            p.BaseMaxLevel = common.BaseMaxLevel == 1 && !HasAnyLevelField(e)
                ? (byte)3 : common.BaseMaxLevel;
            p.ScalingMode = common.ScalingMode;
            p.BaseScale = common.BaseScale;
            p.PerLevel = HasAnyLevelField(e) ? common.PerLevel : Fp32.FromDecimal(0.5m);
            p.Growth = common.Growth;
            p.LevelValues = common.LevelValues;
            p.LevelCosts = common.LevelCosts;
            p.StackGroup = common.StackGroup;
            p.Unique = common.Unique;
            p.Flags = common.Flags;
            return p;
        }

        // ==================== v0.3 新表解析器 ====================

        private static RawKnowledge? ParseKnowledge(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var k = new RawKnowledge { Id = id };
            var paths = new List<(KnowledgeUnlockType, int, string)>();
            if (e.TryGetProperty("unlock_paths", out JsonElement arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement p in arr.EnumerateArray())
                {
                    string type = OptString(p, "type");
                    int param = OptInt(p, "param", 0);
                    string paramRef = OptString(p, "param_ref");
                    KnowledgeUnlockType t = type switch
                    {
                        "book" => KnowledgeUnlockType.Book,
                        "proficiency" => KnowledgeUnlockType.Proficiency,
                        "npc" => KnowledgeUnlockType.Npc,
                        "quest" => KnowledgeUnlockType.Quest,
                        _ => (KnowledgeUnlockType)0xFF,
                    };
                    if ((byte)t == 0xFF) errors.Add($"{file}:未知解锁途径 {type}");
                    paths.Add((t, param, paramRef));
                }
            }
            k.Paths = paths.ToArray();
            k.RecipesUnlocked = ReqStringArray(e, "recipes_unlocked", errors, file);
            return k;
        }

        private static RawRecipe? ParseRecipe(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var r = new RawRecipe { Id = id };
            var inputs = new List<(string, int)>();
            if (e.TryGetProperty("inputs", out JsonElement inArr) && inArr.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in inArr.EnumerateArray())
                {
                    string itemId = OptString(item, "item");
                    if (itemId.Length == 0) { errors.Add($"{file}:配方输入缺 item"); continue; }
                    inputs.Add((itemId, OptInt(item, "count", 1)));
                }
            }
            r.Inputs = inputs.ToArray();
            if (e.TryGetProperty("output", out JsonElement o) && o.ValueKind == JsonValueKind.Object)
            {
                r.OutputItem = OptString(o, "item");
                r.OutputCount = OptInt(o, "count", 1);
            }
            r.Station = OptString(e, "station");
            r.StationBlock = OptString(e, "station_block");
            r.KnowledgeReq = OptString(e, "knowledge_req");
            r.TimeTicks = OptInt(e, "time_ticks", 0);
            r.Direction = ParseDirection(e, errors, file);
            return r;
        }

        private static RawGatherable? ParseGatherable(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var g = new RawGatherable { Id = id };
            g.Category = ParseEnum(e, "category", GatherableCategory.Renewable, errors, file);
            string scatterBase = OptString(e, "scatter_base");
            g.ScatterBase = scatterBase switch
            {
                "" or "grass" => GatherableScatterBase.Grass,
                "stone" => GatherableScatterBase.Stone,
                _ => GatherableScatterBase.Grass,
            };
            if (scatterBase.Length > 0 && scatterBase != "grass" && scatterBase != "stone")
                errors.Add($"{file}:未知散布基底 {scatterBase}");
            g.TerrainId = (ushort)ReqInt(e, "terrain_id", errors, file);
            g.ToolTier = (byte)OptInt(e, "tool_tier", 0);
            g.ProficiencyReq = OptInt(e, "proficiency_req", 0);
            g.LootTable = OptString(e, "loot_table");
            g.RespawnTicks = OptInt(e, "respawn_ticks", 0);
            g.SeedItem = OptString(e, "seed_item");
            g.ScatterWeight = OptInt(e, "scatter_weight", 0);
            int charges = OptInt(e, "harvest_charges", 1);
            if (charges < 1 || charges > 9)
                errors.Add($"{file}:采集物 {id} harvest_charges 必须在 1..9 之间");
            else
                g.HarvestCharges = (byte)charges;
            g.ToolType = ParseToolKind(OptString(e, "tool_type"), file, id, errors);
            g.Hardness = OptInt(e, "hardness", 12 + g.ToolTier * 15);
            if (g.Hardness <= 0) errors.Add($"{file}:采集物 {id} hardness 必须 > 0");
            return g;
        }

        private static RawBlock? ParseBlock(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var b = new RawBlock { Id = id };
            b.BlockId = ReqInt(e, "block_id", errors, file);
            b.Hardness = OptInt(e, "hardness", 12);
            b.ToolTier = (byte)OptInt(e, "tool_tier", 0);
            b.ToolType = ParseToolKind(OptString(e, "tool_type"), file, id, errors);
            if (b.BlockId <= 0 || b.BlockId > 255) errors.Add($"{file}:方块 {id} block_id {b.BlockId} 越界");
            if (b.Hardness <= 0) errors.Add($"{file}:方块 {id} hardness 必须 > 0");
            return b;
        }

        private static RawBiome? ParseBiome(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var b = new RawBiome { Id = id };
            b.NameKey = OptString(e, "name_key");
            b.Category = OptString(e, "category");
            b.Ground = OptString(e, "ground");
            b.Weight = OptInt(e, "weight", 1);
            if (e.TryGetProperty("terrain_weights", out JsonElement tw) && tw.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty p in tw.EnumerateObject())
                {
                    int v = p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt32(out int n) ? n : 0;
                    switch (p.Name)
                    {
                        case "grass": case "1": b.GrassWeight += Math.Max(0, v); break;
                        case "stone": case "2": b.StoneWeight += Math.Max(0, v); break;
                        case "water": case "83": b.WaterWeight += Math.Max(0, v); break;
                        default:
                            errors.Add($"{file}:群系 {id} 未知 terrain_weights 键 {p.Name}");
                            break;
                    }
                }
            }
            if (e.TryGetProperty("climate", out JsonElement climate) && climate.ValueKind == JsonValueKind.Object)
            {
                b.TempBand = (byte)Math.Clamp(OptInt(climate, "temp", 1), 0, 2);
                b.HumBand = (byte)Math.Clamp(OptInt(climate, "humidity", 1), 0, 2);
            }
            if (e.TryGetProperty("gatherable_scatter", out JsonElement arr) && arr.ValueKind == JsonValueKind.Array)
            {
                b.HasScatter = true;
                var ids = new List<string>();
                var weights = new List<int>();
                foreach (JsonElement s in arr.EnumerateArray())
                {
                    string gid = OptString(s, "id");
                    if (gid.Length == 0) gid = OptString(s, "gatherable_id");
                    if (gid.Length == 0)
                    {
                        errors.Add($"{file}:群系 {id} 散布条目缺 id");
                        continue;
                    }
                    int w = OptInt(s, "weight", 0);
                    if (w < 0)
                    {
                        errors.Add($"{file}:群系 {id} 散布权重为负:{gid}");
                        w = 0;
                    }
                    ids.Add(gid);
                    weights.Add(w);
                }
                b.ScatterIds = ids.ToArray();
                b.ScatterWeights = weights.ToArray();
            }
            if (e.TryGetProperty("spawn_rules", out JsonElement spawns) && spawns.ValueKind == JsonValueKind.Array)
            {
                var specs = new List<SpawnRuleSpec>();
                foreach (JsonElement s in spawns.EnumerateArray())
                {
                    string race = OptString(s, "race");
                    if (race.Length == 0)
                    {
                        errors.Add($"{file}:群系 {id} 刷怪规则缺 race");
                        continue;
                    }
                    specs.Add(new SpawnRuleSpec
                    {
                        Race = race,
                        Class = OptString(s, "class"),
                        Weight = OptInt(s, "weight", 100),
                        NightOnly = OptBool(s, "night_only"),
                        MinDistance = OptInt(s, "min_distance", 8),
                        MaxDistance = OptInt(s, "max_distance", 24),
                    });
                }
                b.SpawnRuleSpecs = specs.ToArray();
            }
            return b;
        }

        private static RawWorldGen? ParseWorldGen(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            return new RawWorldGen
            {
                Id = id,
                SeaLevel = OptFp(e, "sea_level", Fp32.FromRatio(34, 100), errors, file),
                StoneThreshold = OptFp(e, "stone_threshold", Fp32.FromRatio(60, 100), errors, file),
                ContinentScale = Math.Clamp(OptInt(e, "continent_scale", 256), 8, 4096),
                ContinentWeight = OptFp(e, "continent_weight", Fp32.FromRatio(7, 10), errors, file),
                RiverScale = Math.Clamp(OptInt(e, "river_scale", 64), 4, 1024),
                RiverWidth = Math.Clamp(OptInt(e, "river_width", 2), 1, 64),
                RiverDepth = OptFp(e, "river_depth", Fp32.FromRatio(6, 100), errors, file),
                LakeScale = Math.Clamp(OptInt(e, "lake_scale", 96), 8, 2048),
                LakeThreshold = OptFp(e, "lake_threshold", Fp32.FromRatio(18, 100), errors, file),
                LakeDepth = OptFp(e, "lake_depth", Fp32.FromRatio(8, 100), errors, file),
                WaterBlock = (ushort)Math.Clamp(OptInt(e, "water_block", 83), 1, 65535),
                SpawnDryRadius = Math.Clamp(OptInt(e, "spawn_dry_radius", 24), 0, 256),
                StoneScale = Math.Clamp(OptInt(e, "stone_scale", 32), 4, 512),
                WaterScale = Math.Clamp(OptInt(e, "water_scale", 48), 4, 512),
                BeachWidth = Math.Clamp(OptInt(e, "beach_width", 1), 0, 8),
            };
        }

    }
}
