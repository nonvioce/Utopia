using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using SimCore.Infra;

namespace SimCore.Content
{
    public sealed partial class ContentDB
    {
        private FarmCostRulesDto _farmCosts = FarmCostRulesDto.Default;

        /// <summary>农业成本规则(缺表 = 默认值)。</summary>
        public FarmCostRulesDto FarmCosts => _farmCosts;

        private void LoadCosts(Dictionary<string, List<string>> files, List<string> errors)
        {
            _farmCosts = FarmCostRulesDto.Default;
            if (!files.TryGetValue("costs", out List<string>? list) || list.Count == 0) return;
            string file = list[0];
            try
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllBytes(file));
                JsonElement e = doc.RootElement;
                _farmCosts = new FarmCostRulesDto(
                    OptFp(e, "seed_cost", _farmCosts.SeedCost, errors, file),
                    OptFp(e, "feed_cost", _farmCosts.FeedCost, errors, file),
                    OptFp(e, "fertilizer_cost", _farmCosts.FertilizerCost, errors, file),
                    OptFp(e, "water_cost", _farmCosts.WaterCost, errors, file),
                    OptFp(e, "tool_wear_cost", _farmCosts.ToolWearCost, errors, file),
                    OptFp(e, "maintenance_cost", _farmCosts.MaintenanceCost, errors, file),
                    OptFp(e, "transport_per_day", _farmCosts.TransportPerDay, errors, file));
                if (_farmCosts.SeedCost.Raw < 0 || _farmCosts.FeedCost.Raw < 0
                    || _farmCosts.FertilizerCost.Raw < 0 || _farmCosts.WaterCost.Raw < 0
                    || _farmCosts.ToolWearCost.Raw < 0 || _farmCosts.MaintenanceCost.Raw < 0
                    || _farmCosts.TransportPerDay.Raw < 0)
                    errors.Add($"{file}: 成本项不能为负");
            }
            catch (JsonException ex)
            {
                errors.Add($"JSON 语法错误:{file}:{ex.Message}");
            }
        }
    }
}
