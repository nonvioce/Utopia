using SimCore.Infra;

namespace SimCore.Content
{
    /// <summary>24 节气行(data/calendar/solar_terms.json)。</summary>
    public readonly struct SolarTermDto
    {
        public readonly byte Index;
        public readonly string Id;
        public readonly string NameKey;
        public readonly int StartDay;
        public readonly byte Days;
        public readonly byte Season;
        public readonly Fp32 TempBase;
        public readonly Fp32 HumBase;
        /// <summary>雨天转移权重倍率(百分比,100 = 季节基准不变,25..200)。</summary>
        public readonly int RainPct;
        /// <summary>雪天转移权重倍率(百分比)。</summary>
        public readonly int SnowPct;
        /// <summary>风暴转移权重倍率(百分比)。</summary>
        public readonly int StormPct;

        public SolarTermDto(byte index, string id, string nameKey, int startDay, byte days,
            byte season, Fp32 tempBase, Fp32 humBase,
            int rainPct = 100, int snowPct = 100, int stormPct = 100)
        {
            Index = index;
            Id = id;
            NameKey = nameKey;
            StartDay = startDay;
            Days = days;
            Season = season;
            TempBase = tempBase;
            HumBase = humBase;
            RainPct = rainPct;
            SnowPct = snowPct;
            StormPct = stormPct;
        }
    }
}
