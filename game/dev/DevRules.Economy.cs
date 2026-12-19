using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Rules;
using Funfun.Sim.Spatial;
using Funfun.Sim.State;
using Funfun.Sim.Time;

namespace Funfun.Game.DevSim;

/// <summary>dev-only 规则查询分片：只实现表现层与假模拟器自身用得到的部分，其余返回 0 / false / 空。</summary>
public sealed partial class DevRules
{
    // —— IEconomyRules ——

    public long Gold => _owner.Gold;

    /// <summary>当前份额下的再入股金额：每次按成本上涨百分比线性加价。</summary>
    public long InvestmentCost(int investmentHandle)
    {
        if (!Content.Investments.Contains(investmentHandle))
        {
            return 0;
        }

        InvestmentDef def = Content.Investments[investmentHandle];
        int shares = _owner.InvestmentShares(investmentHandle);
        long cost = def.Cost
            * (100L + Math.Max(0, def.CostUpPercent) * (long)shares)
            / 100L;
        return Math.Max(0, cost);
    }

    /// <summary>
    /// 某公司某月的分红：基础月分红 × 份额，再按波动万分比做确定性偏移。
    /// dev 不在月末真正结算，只供面板展示。
    /// </summary>
    public long InvestmentDividend(int investmentHandle, int monthIndex)
    {
        if (!Content.Investments.Contains(investmentHandle))
        {
            return 0;
        }

        int shares = _owner.InvestmentShares(investmentHandle);
        if (shares <= 0)
        {
            return 0;
        }

        InvestmentDef def = Content.Investments[investmentHandle];
        long amount = def.MonthlyDividend * shares;
        if (def.VolatilityBp <= 0 || amount <= 0)
        {
            return amount;
        }

        long span = amount * def.VolatilityBp / 10000;
        if (span <= 0)
        {
            return amount;
        }

        long hash = ((long)(investmentHandle + 1) * 73856093L)
            ^ ((long)(monthIndex + 1) * 19349663L);
        hash &= 0x7fffffffL;
        long offset = hash % (2 * span + 1) - span;
        return Math.Max(0, amount + offset);
    }

    public long MonthlyInvestmentIncome()
    {
        int monthIndex = (int)_owner.Calendar.MonthIndex(Tick);
        long total = 0;
        for (int handle = 0; handle < Content.Investments.Count; handle++)
        {
            total += InvestmentDividend(handle, monthIndex);
        }

        return total;
    }

    public long MonthlyTourismIncome() => 0;

    public int MonthlyVisitors() => 0;

    public int DailyVisitors() => 0;

    public int VisitorSatisfaction() => 0;

    public int AverageVisitorSatisfaction() => 0;

    public int RequestProgressPercent(int requestHandle)
    {
        if (!Content.Requests.Contains(requestHandle))
        {
            return 0;
        }

        RequestDef def = Content.Requests[requestHandle];
        int required = 0;
        int delivered = 0;
        for (int i = 0; i < def.Requirements.Count; i++)
        {
            RequestRequirementDef requirement = def.Requirements[i];
            if (!Content.Crops.TryGetHandle(requirement.Crop, out int cropHandle))
            {
                continue;
            }

            required += requirement.Units;
            delivered += Math.Min(
                requirement.Units,
                _owner.RequestDeliveredUnits(requestHandle, cropHandle));
        }

        return required <= 0 ? 0 : (int)((long)delivered * 100 / required);
    }

    public int RequestRemaining(int requestHandle, int cropHandle)
    {
        if (!Content.Requests.Contains(requestHandle) || !Content.Crops.Contains(cropHandle))
        {
            return 0;
        }

        string cropId = Content.Crops[cropHandle].Id;
        RequestDef def = Content.Requests[requestHandle];
        for (int i = 0; i < def.Requirements.Count; i++)
        {
            if (string.Equals(def.Requirements[i].Crop, cropId, StringComparison.Ordinal))
            {
                return Math.Max(
                    0,
                    def.Requirements[i].Units - _owner.RequestDeliveredUnits(requestHandle, cropHandle));
            }
        }

        return 0;
    }

    public bool IsRequestCompleted(int requestHandle) =>
        _owner.RequestPhaseOf(requestHandle) == RequestPhase.Finished;

    public int RequestRemainingMonths(int requestHandle)
    {
        if (!Content.Requests.Contains(requestHandle)
            || _owner.RequestPhaseOf(requestHandle) != RequestPhase.Accepted)
        {
            return 0;
        }

        long remaining = _owner.RequestDeadlineTick(requestHandle) - _owner.Tick;
        if (remaining <= 0)
        {
            return 0;
        }

        int ticksPerMonth = Math.Max(1, _owner.Calendar.TicksPerMonth);
        return (int)((remaining + ticksPerMonth - 1) / ticksPerMonth);
    }

    // —— IRankingRules ——

    public long FarmScore() => 0;

    public int FarmRank() => 0;

    public int TotalRanked() => 0;

    public long BestFarmScore() => 0;

    public int CropRankingRank(int rankingHandle) => 0;

    public int CropRankingBest(int rankingHandle) => 0;

    public long FarmRankingValue(int rankingHandle) => -1;

    public int FarmRankingRank(int rankingHandle) => 0;

    public int FarmRankingBest(int rankingHandle) => 0;
}
