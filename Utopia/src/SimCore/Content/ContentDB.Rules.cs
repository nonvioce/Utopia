using System.Collections.Generic;
using System.Text.Json;
using SimCore.Infra;

namespace SimCore.Content
{
    public sealed partial class ContentDB : IContent, IClockConfig
    {
        private static RawProgressionRules? ParseProgressionRules(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            if (id != "rules:progression") return null;
            var r = new RawProgressionRules
            {
                Id = id,
                MaxLevel = ReqInt(e, "max_level", errors, file),
                BaseSkillMax = ReqInt(e, "base_skill_max", errors, file),
                SkillMaxCap = ReqInt(e, "skill_max_cap", errors, file),
                ActiveSlots = ReqInt(e, "active_slots", errors, file),
                RespecUnitCost = ReqInt(e, "respec_unit_cost", errors, file),
                DraftEveryLevels = ReqInt(e, "draft_every_levels", errors, file),
            };
            if (r.MaxLevel < 1) errors.Add($"{file}: max_level 必须 >= 1");
            if (r.BaseSkillMax < 1) errors.Add($"{file}: base_skill_max 必须 >= 1");
            if (r.SkillMaxCap < r.BaseSkillMax) errors.Add($"{file}: skill_max_cap 必须 >= base_skill_max");
            if (r.ActiveSlots < 0) errors.Add($"{file}: active_slots 必须 >= 0");
            if (r.DraftEveryLevels < 1) errors.Add($"{file}: draft_every_levels 必须 >= 1");
            return r;
        }

        private static RawAutomationRules? ParseAutomationRules(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            if (id != "rules:automation") return null;
            var r = new RawAutomationRules
            {
                Id = id,
                SimDistanceChunks = ReqInt(e, "sim_distance_chunks", errors, file),
                MachineBudgetPerTick = ReqInt(e, "machine_budget_per_tick", errors, file),
                PipeBudgetPerTick = ReqInt(e, "pipe_budget_per_tick", errors, file),
                SignalIterations = ReqInt(e, "signal_iterations", errors, file),
                PistonChain = ReqInt(e, "piston_chain", errors, file),
                WireColors = ParseWireColors(e, file, errors),
            };
            if (r.SimDistanceChunks < 0) errors.Add($"{file}: sim_distance_chunks 必须 >= 0");
            if (r.MachineBudgetPerTick < 1) errors.Add($"{file}: machine_budget_per_tick 必须 >= 1");
            if (r.PipeBudgetPerTick < 1) errors.Add($"{file}: pipe_budget_per_tick 必须 >= 1");
            if (r.SignalIterations < 1) errors.Add($"{file}: signal_iterations 必须 >= 1");
            if (r.PistonChain < 1) errors.Add($"{file}: piston_chain 必须 >= 1");
            return r;
        }

        /// <summary>
        /// 线缆颜色表(B4-c1):<c>wire_colors</c> 数组,id 从 1 起连续、key 唯一。
        /// 缺省 = 空表(只有默认色 0,行为与旧版一致)。
        /// </summary>
        private static WireColorDto[] ParseWireColors(JsonElement e, string file, List<string> errors)
        {
            if (!e.TryGetProperty("wire_colors", out JsonElement arr)) return System.Array.Empty<WireColorDto>();
            if (arr.ValueKind != JsonValueKind.Array)
            {
                errors.Add($"{file}: wire_colors 必须是数组");
                return System.Array.Empty<WireColorDto>();
            }
            var colors = new List<WireColorDto>();
            var keys = new HashSet<string>(System.StringComparer.Ordinal);
            foreach (JsonElement row in arr.EnumerateArray())
            {
                if (row.ValueKind != JsonValueKind.Object)
                {
                    errors.Add($"{file}: wire_colors 每行必须是对象");
                    continue;
                }
                int id = ReqInt(row, "id", errors, file);
                if (id != colors.Count + 1)
                    errors.Add($"{file}: wire_colors.id 必须从 1 起连续(期望 {colors.Count + 1},实际 {id})");
                if (id < 1 || id > 255)
                {
                    errors.Add($"{file}: wire_colors.id 超出 1..255");
                    continue;
                }
                if (!TryString(row, "key", out string key, errors, file) || key.Length == 0)
                {
                    errors.Add($"{file}: wire_colors[{id}].key 不能为空");
                    continue;
                }
                if (!keys.Add(key))
                {
                    errors.Add($"{file}: wire_colors key 重复:{key}");
                    continue;
                }
                string nameKey = OptString(row, "name_key");
                if (nameKey.Length == 0) nameKey = "wire_color." + key;
                colors.Add(new WireColorDto((byte)id, key, nameKey));
            }
            return colors.ToArray();
        }

        private static RawCombatRules? ParseCombatRules(JsonElement e, string file, List<string> errors)
        {
            if (!TryString(e, "id", out string id, errors, file)) return null;
            if (id == "rules:progression" || id == "rules:automation") return null;
            var r = new RawCombatRules
            {
                Id = id,
                HpBase = ReqInt(e, "hp_base", errors, file),
                HpPerConstitution = ReqInt(e, "hp_per_constitution", errors, file),
                MpBase = ReqInt(e, "mp_base", errors, file),
                MpPerIntellect = ReqInt(e, "mp_per_intellect", errors, file),
                AttackBase = ReqInt(e, "attack_base", errors, file),
                AttackPerStrength = ReqInt(e, "attack_per_strength", errors, file),
                ArmorDivisor = ReqInt(e, "armor_divisor", errors, file),
                ResistDivisor = ReqInt(e, "resist_divisor", errors, file),
                MovePerAgilityDivisor = ReqInt(e, "move_per_agility_divisor", errors, file),
                BasicAttackIntervalTicks = ReqInt(e, "basic_attack_interval_ticks", errors, file),
                MoveBase = OptFp(e, "move_base", CombatRulesDto.Default.MoveBase, errors, file),
                CritBase = OptFp(e, "crit_base", CombatRulesDto.Default.CritBase, errors, file),
                CritMult = OptFp(e, "crit_mult", CombatRulesDto.Default.CritMult, errors, file),
                CooldownMultMin = OptFp(e, "cooldown_mult_min", CombatRulesDto.Default.CooldownMultMin, errors, file),
                CooldownMultMax = OptFp(e, "cooldown_mult_max", CombatRulesDto.Default.CooldownMultMax, errors, file),
                CostMultMin = OptFp(e, "cost_mult_min", CombatRulesDto.Default.CostMultMin, errors, file),
                CostMultMax = OptFp(e, "cost_mult_max", CombatRulesDto.Default.CostMultMax, errors, file),
            };
            if (r.ArmorDivisor <= 0) errors.Add($"{file}: armor_divisor 必须 > 0");
            if (r.ResistDivisor <= 0) errors.Add($"{file}: resist_divisor 必须 > 0");
            if (r.MovePerAgilityDivisor <= 0) errors.Add($"{file}: move_per_agility_divisor 必须 > 0");
            return r;
        }

        private void BuildProgressionRules(Dictionary<string, RawProgressionRules> raw, List<string> errors)
        {
            if (raw.Count == 0) { _progressionRules = ProgressionRulesDto.Default; return; }
            if (raw.Count > 1) errors.Add("rules/progression.json 只允许一行配置");
            foreach (KeyValuePair<string, RawProgressionRules> kv in OrderById(raw))
            {
                RawProgressionRules r = kv.Value;
                _progressionRules = new ProgressionRulesDto(r.MaxLevel, r.BaseSkillMax, r.SkillMaxCap,
                    r.ActiveSlots, r.RespecUnitCost, r.DraftEveryLevels);
                return;
            }
        }

        private void BuildAutomationRules(Dictionary<string, RawAutomationRules> raw, List<string> errors)
        {
            if (raw.Count == 0) { _automationRules = AutomationRulesDto.Default; return; }
            if (raw.Count > 1) errors.Add("rules/automation.json 只允许一行配置");
            foreach (KeyValuePair<string, RawAutomationRules> kv in OrderById(raw))
            {
                RawAutomationRules r = kv.Value;
                _automationRules = new AutomationRulesDto(r.SimDistanceChunks, r.MachineBudgetPerTick,
                    r.PipeBudgetPerTick, r.SignalIterations, r.PistonChain, r.WireColors);
                return;
            }
        }

        /// <summary>战斗规则表:只允许一行,多行报错,缺省用默认值。</summary>
        private void BuildCombatRules(Dictionary<string, RawCombatRules> raw, List<string> errors)
        {
            if (raw.Count == 0)
            {
                _combatRules = CombatRulesDto.Default;
                return;
            }
            if (raw.Count > 1)
            {
                errors.Add("rules/combat.json 只允许一行配置");
            }
            foreach (KeyValuePair<string, RawCombatRules> kv in OrderById(raw))
            {
                RawCombatRules r = kv.Value;
                _combatRules = new CombatRulesDto(
                    r.HpBase, r.HpPerConstitution, r.MpBase, r.MpPerIntellect,
                    r.AttackBase, r.AttackPerStrength, r.ArmorDivisor, r.ResistDivisor,
                    r.MovePerAgilityDivisor, r.BasicAttackIntervalTicks,
                    r.MoveBase, r.CritBase, r.CritMult,
                    r.CooldownMultMin, r.CooldownMultMax, r.CostMultMin, r.CostMultMax);
                return;
            }
        }

        /// <summary>当前加载的战斗调参表(缺表 = 默认值)。</summary>
        public CombatRulesDto CombatRules => _combatRules;

        /// <summary>当前加载的进度规则(缺表 = 默认值)。</summary>
        public ProgressionRulesDto Progression => _progressionRules;

        /// <summary>当前加载的自动化规则(缺表 = 默认值)。</summary>
        public AutomationRulesDto Automation => _automationRules;
    }
}
