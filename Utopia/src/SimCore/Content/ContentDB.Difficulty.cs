using System;
using System.Collections.Generic;
using System.Text.Json;
using SimCore.Infra;

namespace SimCore.Content
{
    public sealed partial class ContentDB : IContent, IClockConfig
    {
        private static RawDifficulty? ParseDifficulty(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            var d = new RawDifficulty
            {
                Id = id,
                Order = ReqInt(e, "order", errors, file),
                IsDefault = e.TryGetProperty("default", out JsonElement def) && def.ValueKind == JsonValueKind.True,
                Name = OptString(e, "name"),
                NameKey = OptString(e, "name_key"),
                Description = OptString(e, "description"),
                Features = ReqStringArray(e, "features", errors, file),
                SurvivalDecayMult = OptFp(e, "survival_decay_mult", Fp32.One, errors, file),
                MonsterStatMult = OptFp(e, "monster_stat_mult", Fp32.One, errors, file),
                MonsterSpawnIntervalMult = OptFp(e, "monster_spawn_interval_mult", Fp32.One, errors, file),
                MonsterMaxCount = ReqInt(e, "monster_max_count", errors, file),
                SpawnDay = !e.TryGetProperty("spawn_day", out JsonElement spawnDay) || spawnDay.ValueKind == JsonValueKind.True,
                SpawnNight = !e.TryGetProperty("spawn_night", out JsonElement spawnNight) || spawnNight.ValueKind == JsonValueKind.True,
                MonsterMinDistanceBonus = OptInt(e, "monster_min_distance_bonus", 0),
                MonsterMaxDistanceBonus = OptInt(e, "monster_max_distance_bonus", 0),
                PlayerDamageTakenMult = OptFp(e, "player_damage_taken_mult", Fp32.One, errors, file),
                LootBonus = OptFp(e, "loot_bonus", Fp32.Zero, errors, file),
                ExpRateMult = OptFp(e, "exp_rate_mult", Fp32.One, errors, file),
                NodeDensityMult = OptFp(e, "node_density_mult", Fp32.One, errors, file),
                NodeRespawnMult = OptFp(e, "node_respawn_mult", Fp32.One, errors, file),
                DeathKeepsItems = e.TryGetProperty("death_keeps_items", out JsonElement keep) && keep.ValueKind == JsonValueKind.True,
                Ironman = e.TryGetProperty("ironman", out JsonElement iron) && iron.ValueKind == JsonValueKind.True,
                SleepAllowed = !e.TryGetProperty("sleep_allowed", out JsonElement sleep) || sleep.ValueKind == JsonValueKind.True,
                HealMult = OptFp(e, "heal_mult", Fp32.One, errors, file),
                GoldLossPct = Math.Clamp(OptInt(e, "gold_loss", 0), 0, 100),
                PlayerPassives = ReqStringArray(e, "player_passives", errors, file),
                MonsterPassives = ReqStringArray(e, "monster_passives", errors, file),
                AllowedPowerTiers = ReqStringArray(e, "allowed_power_tiers", errors, file),
            };
            d.StartingItems = ParseStartingItems(e, id, errors, file);
            return d;
        }

        private static (string ItemId, int Count)[] ParseStartingItems(JsonElement e, string id,
            List<string> errors, string file)
        {
            if (!e.TryGetProperty("starting_items", out JsonElement arr) || arr.ValueKind != JsonValueKind.Array)
            {
                errors.Add($"{file}:难度 {id} 缺少 starting_items 数组");
                return Array.Empty<(string, int)>();
            }
            var list = new List<(string, int)>();
            foreach (JsonElement item in arr.EnumerateArray())
            {
                string itemId = OptString(item, "item");
                if (itemId.Length == 0)
                {
                    errors.Add($"{file}:难度 {id} starting_items 条目缺 item");
                    continue;
                }
                list.Add((itemId, OptInt(item, "count", 1)));
            }
            return list.ToArray();
        }

        private void BuildDifficulties(Dictionary<string, RawDifficulty> raw, List<string> errors)
        {
            int defaultCount = 0;
            var orderSet = new HashSet<int>();
            int maxOrder = 0;
            var list = new List<DifficultyDto>();
            foreach (KeyValuePair<string, RawDifficulty> kv in OrderById(raw))
            {
                RawDifficulty r = kv.Value;
                if (r.IsDefault) defaultCount++;
                if (r.Order < 1)
                    errors.Add($"难度 {kv.Key}:order {r.Order} 必须 ≥ 1");
                else if (!orderSet.Add(r.Order))
                    errors.Add($"难度 {kv.Key}:order {r.Order} 重复");
                else
                    maxOrder = Math.Max(maxOrder, r.Order);
                ValidatePositiveMult(r.SurvivalDecayMult, kv.Key, "survival_decay_mult", errors);
                ValidatePositiveMult(r.MonsterStatMult, kv.Key, "monster_stat_mult", errors);
                ValidatePositiveMult(r.MonsterSpawnIntervalMult, kv.Key, "monster_spawn_interval_mult", errors);
                ValidatePositiveMult(r.PlayerDamageTakenMult, kv.Key, "player_damage_taken_mult", errors);
                ValidatePositiveMult(r.ExpRateMult, kv.Key, "exp_rate_mult", errors);
                ValidatePositiveMult(r.NodeDensityMult, kv.Key, "node_density_mult", errors);
                ValidatePositiveMult(r.NodeRespawnMult, kv.Key, "node_respawn_mult", errors);
                ValidatePositiveMult(r.HealMult, kv.Key, "heal_mult", errors);
                if (r.GoldLossPct < 0 || r.GoldLossPct > 100)
                    errors.Add($"难度 {kv.Key}:gold_loss {r.GoldLossPct} 越界(0..100)");
                if (r.LootBonus.Raw < 0)
                    errors.Add($"难度 {kv.Key}:loot_bonus 必须 ≥ 0");
                if (r.MonsterMaxCount < 0 || r.MonsterMaxCount > 64)
                    errors.Add($"难度 {kv.Key}:monster_max_count {r.MonsterMaxCount} 越界(0..64)");
                PowerTier tiers = ParseAllowedTiers(r.AllowedPowerTiers, kv.Key, errors);
                ushort id = _difficultyIdByName[kv.Key];
                StartingItem[] startingItems = ResolveStartingItems(r.StartingItems, kv.Key, errors);
                uint[] playerPassives = ResolvePassiveRefs(r.PlayerPassives, _passiveIdByName, errors, kv.Key);
                uint[] monsterPassives = ResolvePassiveRefs(r.MonsterPassives, _passiveIdByName, errors, kv.Key);
                list.Add(new DifficultyDto(id, kv.Key, r.IsDefault, r.Order,
                    r.Name, r.NameKey, r.Description, r.Features,
                    r.SurvivalDecayMult, r.MonsterStatMult, r.MonsterSpawnIntervalMult,
                    r.MonsterMaxCount, r.SpawnDay, r.SpawnNight,
                    r.MonsterMinDistanceBonus, r.MonsterMaxDistanceBonus,
                    r.PlayerDamageTakenMult, r.LootBonus, r.ExpRateMult,
                    r.NodeDensityMult, r.NodeRespawnMult,
                    r.DeathKeepsItems, r.Ironman,
                    startingItems, playerPassives, monsterPassives, tiers, r.SleepAllowed,
                    (int)(r.HealMult * Fp32.FromInt(100)).ToIntRounded(), r.GoldLossPct));
            }
            if (raw.Count > 0 && maxOrder != raw.Count)
                errors.Add($"难度表 order 必须从 1 连续到 {raw.Count}(当前最大 {maxOrder})");
            if (defaultCount != 1)
                errors.Add($"难度表必须恰好有一个 default=true(当前 {defaultCount})");
            if (!_difficultyIdByName.ContainsKey("difficulty:hard"))
                errors.Add("难度表必须包含 difficulty:hard");
            _difficulties = ToHandleArray(list, x => x.Id);
            DefaultDifficultyId = PickDefaultDifficultyId(list);
        }

        private static void ValidatePositiveMult(Fp32 value, string id, string field, List<string> errors)
        {
            if (value.Raw <= 0)
                errors.Add($"难度 {id}:{field} 必须 > 0");
        }

        private static PowerTier ParseAllowedTiers(string[] tiers, string id, List<string> errors)
        {
            if (tiers.Length == 0)
                errors.Add($"难度 {id}:allowed_power_tiers 不能为空");
            PowerTier result = PowerTier.None;
            for (int i = 0; i < tiers.Length; i++)
            {
                PowerTier t = tiers[i] switch
                {
                    "weak" => PowerTier.Weak,
                    "standard" => PowerTier.Standard,
                    "strong" => PowerTier.Strong,
                    _ => PowerTier.None,
                };
                if (t == PowerTier.None)
                {
                    errors.Add($"难度 {id}:未知 allowed_power_tiers '{tiers[i]}'");
                    continue;
                }
                result |= t;
            }
            return result;
        }

        private StartingItem[] ResolveStartingItems((string ItemId, int Count)[] items, string id, List<string> errors)
        {
            var result = new List<StartingItem>();
            for (int i = 0; i < items.Length; i++)
            {
                (string itemId, int count) = items[i];
                if (!_itemIdByName.TryGetValue(itemId, out ushort itemHandle) || itemHandle == 0)
                {
                    errors.Add($"难度 {id}:starting_items 引用未知物品 {itemId}");
                    continue;
                }
                result.Add(new StartingItem(itemHandle, Math.Max(1, count)));
            }
            return result.ToArray();
        }

        private static ushort PickDefaultDifficultyId(List<DifficultyDto> list)
        {
            for (int i = 0; i < list.Count; i++)
                if (list[i].IsDefault)
                    return list[i].Id;
            int bestOrder = int.MaxValue;
            ushort bestId = 0;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Order < bestOrder)
                {
                    bestOrder = list[i].Order;
                    bestId = list[i].Id;
                }
            }
            return bestId;
        }
    }
}
