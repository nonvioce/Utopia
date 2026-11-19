using SimCore.Infra;

namespace SimCore.Content
{
    /// <summary>节气行情需求倍率(data/market/terms.json)。</summary>
    public readonly struct MarketTermDto
    {
        public readonly byte Term;
        public readonly Fp32 DemandMult;

        public MarketTermDto(byte term, Fp32 demandMult)
        {
            Term = term;
            DemandMult = demandMult;
        }
    }

    /// <summary>行情时令纯函数。</summary>
    public static class MarketDemand
    {
        public static int Demand(int baseDemand, in MarketTermDto term)
            => (Fp32.FromInt(baseDemand) * term.DemandMult).ToIntRounded();
    }
}
