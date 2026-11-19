using System;
using System.Collections.Generic;
using System.Text.Json;
using SimCore.Infra;

namespace SimCore.Content
{
    public sealed partial class ContentDB
    {
        /// <summary>解析主动/被动共用的统一技能字段(未出现 = 保持传入默认)。</summary>
        private static void ParseSkillCommon(JsonElement e, RawSkill s, string file, List<string> errors,
            SkillKind defaultKind = SkillKind.Active, SkillTier defaultTier = SkillTier.Special)
        {
            s.NameKey = OptString(e, "name_key");
            s.Description = OptString(e, "description");
            if (e.TryGetProperty("kind", out JsonElement kindEl) && kindEl.ValueKind == JsonValueKind.String)
            {
                string kind = kindEl.GetString() ?? string.Empty;
                s.Kind = kind switch
                {
                    "active" => SkillKind.Active,
                    "passive" => SkillKind.Passive,
                    "aura" => SkillKind.Aura,
                    "trigger" => SkillKind.Trigger,
                    _ => ErrorKind(kind, file, errors, defaultKind),
                };
            }
            else s.Kind = defaultKind;

            if (e.TryGetProperty("tier", out JsonElement tierEl) && tierEl.ValueKind == JsonValueKind.String)
            {
                string tier = tierEl.GetString() ?? string.Empty;
                s.Tier = tier switch
                {
                    "special" => SkillTier.Special,
                    "general" => SkillTier.General,
                    _ => ErrorTier(tier, file, errors, defaultTier),
                };
            }
            else s.Tier = defaultTier;

            if (e.TryGetProperty("source", out JsonElement sourceEl) && sourceEl.ValueKind == JsonValueKind.String)
                s.Source = ParseSkillSource(sourceEl.GetString() ?? string.Empty);
            else if (defaultKind != SkillKind.Active)
                s.Source = SkillSource.Level;

            int maxLevel = OptInt(e, "base_max_level", OptInt(e, "max_level", s.BaseMaxLevel == 0 ? 1 : s.BaseMaxLevel));
            if (maxLevel < 1 || maxLevel > 6) errors.Add($"{file}:{s.Id} base_max_level 越界 {maxLevel}(1..6)");
            s.BaseMaxLevel = (byte)Math.Clamp(maxLevel, 1, 6);

            if (e.TryGetProperty("scaling", out JsonElement sc) && sc.ValueKind == JsonValueKind.Object)
            {
                if (TryString(sc, "mode", out string mode, errors, file))
                {
                    s.ScalingMode = mode switch
                    {
                        "linear" => SkillScalingMode.Linear,
                        "multiplicative" => SkillScalingMode.Multiplicative,
                        "table" => SkillScalingMode.Table,
                        _ => SkillScalingMode.Linear,
                    };
                }
                s.BaseScale = OptFp(sc, "base", Fp32.One, errors, file);
                s.PerLevel = OptFp(sc, "per_level", Fp32.Zero, errors, file);
                s.Growth = OptFp(sc, "growth", Fp32.One, errors, file);
                if (sc.TryGetProperty("levels", out JsonElement lv) && lv.ValueKind == JsonValueKind.Array)
                    s.LevelValues = ParseFpArray(lv, errors, file);
            }
            if (e.TryGetProperty("levels", out JsonElement levels) && levels.ValueKind == JsonValueKind.Array)
                s.LevelValues = ParseFpArray(levels, errors, file);
            if (e.TryGetProperty("level_costs", out JsonElement costs) && costs.ValueKind == JsonValueKind.Array)
                s.LevelCosts = ParseLevelCosts(costs, s.Id, file, errors);
            s.StackGroup = (ushort)OptInt(e, "stack_group", 0);
            s.Priority = OptInt(e, "priority", s.Priority);
            s.Unique = OptBool(e, "unique");
            s.Flags = ParseSkillFlags(e, file, errors);
            if (e.TryGetProperty("trigger", out JsonElement trig) && trig.ValueKind == JsonValueKind.String
                && TriggerNames.TryGetValue(trig.GetString() ?? string.Empty, out TriggerPoint tp))
                s.Trigger = tp;
        }

        private static int[] ParseLevelCosts(JsonElement costs, string skillId, string file, List<string> errors)
        {
            var arr = new List<int>();
            foreach (JsonElement c in costs.EnumerateArray())
            {
                if (c.ValueKind != JsonValueKind.Number || !c.TryGetInt32(out int value))
                {
                    errors.Add($"{file}:技能 {skillId} level_costs 元素必须是整数");
                    value = 0;
                }
                arr.Add(value);
            }
            return arr.ToArray();
        }

        private static bool HasAnyLevelField(JsonElement e)
            => e.TryGetProperty("base_max_level", out _) || e.TryGetProperty("max_level", out _)
               || e.TryGetProperty("scaling", out _) || e.TryGetProperty("levels", out _);

        private static SkillKind ErrorKind(string value, string file, List<string> errors, SkillKind fallback)
        {
            errors.Add($"{file}:未知技能种类 {value}");
            return fallback;
        }

        private static SkillTier ErrorTier(string value, string file, List<string> errors, SkillTier fallback)
        {
            errors.Add($"{file}:未知技能层级 {value}");
            return fallback;
        }

        private static SkillTier SourceTierOf(string source)
        {
            if (source.StartsWith("talent:", StringComparison.Ordinal)) return SkillTier.General;
            return SkillTier.Special;
        }

        private static SkillSource ParseSkillSource(string source)
        {
            if (source.StartsWith("race:", StringComparison.Ordinal)) return SkillSource.Race;
            if (source.StartsWith("class:", StringComparison.Ordinal)) return SkillSource.Class;
            if (source.StartsWith("opening:", StringComparison.Ordinal)) return SkillSource.Opening;
            if (source.StartsWith("quest:", StringComparison.Ordinal)) return SkillSource.Quest;
            if (source.StartsWith("level:", StringComparison.Ordinal)
                || source.StartsWith("talent:", StringComparison.Ordinal)) return SkillSource.Level;
            if (source.StartsWith("weapon:", StringComparison.Ordinal)) return SkillSource.Weapon;
            if (source.StartsWith("boss:", StringComparison.Ordinal)) return SkillSource.Boss;
            if (source.StartsWith("mutation:", StringComparison.Ordinal)) return SkillSource.Mutation;
            return SkillSource.Level;
        }

        private static Fp32[] ParseFpArray(JsonElement arr, List<string> errors, string file)
        {
            var list = new List<Fp32>();
            foreach (JsonElement v in arr.EnumerateArray())
            {
                if (v.ValueKind == JsonValueKind.String && Fp32.TryParse(v.GetString() ?? "", out Fp32 fp)) list.Add(fp);
                else if (v.ValueKind == JsonValueKind.Number) list.Add(Fp32.FromDecimal(v.GetDecimal()));
                else { errors.Add($"{file}:等级数值非法"); list.Add(Fp32.One); }
            }
            return list.ToArray();
        }

        private static ushort ParseSkillFlags(JsonElement e, string file, List<string> errors)
        {
            ushort flags = 0;
            if (!e.TryGetProperty("flags", out JsonElement arr) || arr.ValueKind != JsonValueKind.Array)
                return flags;
            foreach (JsonElement f in arr.EnumerateArray())
            {
                string? name = f.GetString();
                if (name == null) continue;
                flags |= name switch
                {
                    "no_mana" => (ushort)SkillFlagBits.NoMana,
                    "mana_cost_to_hp" => (ushort)SkillFlagBits.ManaCostToHp,
                    "mp_regen_to_hp" => (ushort)SkillFlagBits.MpRegenToHp,
                    "death_no_drop" => (ushort)SkillFlagBits.DeathNoDrop,
                    "auto_harvest" => (ushort)SkillFlagBits.AutoHarvest,
                    "auto_burn" => (ushort)SkillFlagBits.AutoBurn,
                    "gather_area" => (ushort)SkillFlagBits.GatherArea,
                    "auto_herd" => (ushort)SkillFlagBits.AutoHerd,
                    "remote_storage" => (ushort)SkillFlagBits.RemoteStorage,
                    "seed_keep" => (ushort)SkillFlagBits.SeedKeep,
                    _ => UnknownFlag(name, file, errors),
                };
            }
            return flags;
        }

        private static ushort UnknownFlag(string name, string file, List<string> errors)
        {
            errors.Add($"{file}:未知技能标志 {name}");
            return 0;
        }

        private static RawLootTable? ParseLootTable(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var t = new RawLootTable { Id = id };
            var entries = new List<RawLootEntry>();
            if (e.TryGetProperty("entries", out JsonElement arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement en in arr.EnumerateArray())
                {
                    entries.Add(new RawLootEntry
                    {
                        ItemId = ReqString(en, "item_id", errors, file),
                        Weight = OptInt(en, "weight", 1),
                        CountMin = OptInt(en, "count_min", 1),
                        CountMax = OptInt(en, "count_max", 1),
                        Rare = OptBool(en, "rare"),
                        NestedTableId = OptString(en, "nested_table"),
                    });
                }
            }
            t.Entries = entries.ToArray();
            return t;
        }

    }
}
