using SimCore.Infra;

namespace SimCore.Content
{
    /// <summary>肥料表(data/fertilizers;种田 v2):一地块一槽,效果数据化。</summary>
    public readonly struct FertilizerDto
    {
        /// <summary>句柄。</summary>
        public readonly ushort Id;
        /// <summary>对应物品句柄(必须带 fertilizer 标签)。</summary>
        public readonly ushort ItemId;
        /// <summary>生长加速(加到 growthFactor)。</summary>
        public readonly Fp32 SpeedPct;
        /// <summary>品质概率权重 0..3。</summary>
        public readonly byte QualityBoost;
        /// <summary>蒸发减少 0..0.9。</summary>
        public readonly Fp32 RetainPct;
        /// <summary>产量加成。</summary>
        public readonly Fp32 YieldPct;
        /// <summary>施用瞬间提升地力。</summary>
        public readonly Fp32 FertilityAdd;
        /// <summary>持续天数(0 = 持续到收获)。</summary>
        public readonly int DurationDays;
        /// <summary>种植后是否可补施。</summary>
        public readonly bool ApplyAfterPlant;
        /// <summary>是否有机肥。</summary>
        public readonly bool Organic;

        public FertilizerDto(ushort id, ushort itemId, Fp32 speedPct, byte qualityBoost,
            Fp32 retainPct, Fp32 yieldPct, Fp32 fertilityAdd, int durationDays,
            bool applyAfterPlant, bool organic)
        {
            Id = id;
            ItemId = itemId;
            SpeedPct = speedPct;
            QualityBoost = qualityBoost;
            RetainPct = retainPct;
            YieldPct = yieldPct;
            FertilityAdd = fertilityAdd;
            DurationDays = durationDays;
            ApplyAfterPlant = applyAfterPlant;
            Organic = organic;
        }
    }
}
