using SimCore.Infra;

namespace SimCore.Content
{
    /// <summary>农业成本规则(data/costs/costs.json;缺表 = 默认值)。</summary>
    public readonly struct FarmCostRulesDto
    {
        public readonly Fp32 SeedCost;
        public readonly Fp32 FeedCost;
        public readonly Fp32 FertilizerCost;
        public readonly Fp32 WaterCost;
        public readonly Fp32 ToolWearCost;
        public readonly Fp32 MaintenanceCost;
        public readonly Fp32 TransportPerDay;

        public FarmCostRulesDto(Fp32 seedCost, Fp32 feedCost, Fp32 fertilizerCost,
            Fp32 waterCost, Fp32 toolWearCost, Fp32 maintenanceCost, Fp32 transportPerDay)
        {
            SeedCost = seedCost;
            FeedCost = feedCost;
            FertilizerCost = fertilizerCost;
            WaterCost = waterCost;
            ToolWearCost = toolWearCost;
            MaintenanceCost = maintenanceCost;
            TransportPerDay = transportPerDay;
        }

        public static readonly FarmCostRulesDto Default = new FarmCostRulesDto(
            Fp32.FromRatio(2, 10), Fp32.FromRatio(3, 10), Fp32.FromRatio(1, 10),
            Fp32.FromRatio(1, 20), Fp32.FromRatio(1, 10), Fp32.FromRatio(1, 10),
            Fp32.FromInt(5));
    }

    /// <summary>单季农业成本账本(七项)。</summary>
    public readonly struct FarmCostQuote
    {
        public readonly Fp32 Seed;
        public readonly Fp32 Feed;
        public readonly Fp32 Fertilizer;
        public readonly Fp32 Water;
        public readonly Fp32 ToolWear;
        public readonly Fp32 Maintenance;
        public readonly Fp32 Transport;

        public FarmCostQuote(Fp32 seed, Fp32 feed, Fp32 fertilizer, Fp32 water,
            Fp32 toolWear, Fp32 maintenance, Fp32 transport)
        {
            Seed = seed;
            Feed = feed;
            Fertilizer = fertilizer;
            Water = water;
            ToolWear = toolWear;
            Maintenance = maintenance;
            Transport = transport;
        }

        public Fp32 Total => Seed + Feed + Fertilizer + Water + ToolWear + Maintenance + Transport;
    }

    /// <summary>成本账本纯函数。</summary>
    public static class FarmCostModel
    {
        public static FarmCostQuote Quote(in FarmCostRulesDto rules, int travelDays = 1)
        {
            int days = travelDays < 0 ? 0 : travelDays;
            return new FarmCostQuote(rules.SeedCost, rules.FeedCost, rules.FertilizerCost,
                rules.WaterCost, rules.ToolWearCost, rules.MaintenanceCost,
                rules.TransportPerDay * Fp32.FromInt(days));
        }
    }
}
