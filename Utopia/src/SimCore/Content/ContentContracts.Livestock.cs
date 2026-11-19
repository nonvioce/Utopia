using SimCore.Infra;

namespace SimCore.Content
{
    /// <summary>家畜产物(data/livestock/*.json)。</summary>
    public readonly struct LivestockProductSpec
    {
        public readonly ushort ItemId;
        public readonly int IntervalDays;

        public LivestockProductSpec(ushort itemId, int intervalDays)
        {
            ItemId = itemId;
            IntervalDays = intervalDays;
        }
    }

    /// <summary>家畜表(M7):绑定种族,定义成长期、繁殖节气窗口、产物与价格。</summary>
    public readonly struct LivestockDto
    {
        public readonly ushort RaceRef;
        public readonly int MaturityDays;
        public readonly byte[] BreedingTerms;
        public readonly LivestockProductSpec[] Products;
        public readonly Fp32 AdultPrice;
        public readonly Fp32 AccelerateRate;

        public LivestockDto(ushort raceRef, int maturityDays, byte[] breedingTerms,
            LivestockProductSpec[] products, Fp32 adultPrice, Fp32 accelerateRate)
        {
            RaceRef = raceRef;
            MaturityDays = maturityDays;
            BreedingTerms = breedingTerms;
            Products = products;
            AdultPrice = adultPrice;
            AccelerateRate = accelerateRate;
        }
    }

    /// <summary>家畜时令纯函数。</summary>
    public static class LivestockCalendar
    {
        /// <summary>空窗口 = 不限(兼容旧数据);否则当前节气必须在窗口内。</summary>
        public static bool IsBreedingTerm(in LivestockDto dto, byte term)
        {
            if (dto.BreedingTerms.Length == 0) return true;
            for (int i = 0; i < dto.BreedingTerms.Length; i++)
                if (dto.BreedingTerms[i] == term) return true;
            return false;
        }
    }
}
