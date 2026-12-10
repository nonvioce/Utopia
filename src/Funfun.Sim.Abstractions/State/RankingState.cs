using Funfun.Sim.Ecs;

namespace Funfun.Sim.State;

/// <summary>农场价值分的历史记录（单例）。</summary>
public struct RankingState : IComponent
{
    /// <summary>最近一次对齐的年序号；-1 表示从未对齐。</summary>
    public int LastYearIndex;

    /// <summary>历史最佳价值分。</summary>
    public long BestScore;

    /// <summary>历史最佳所在的年序号；-1 表示没有记录。</summary>
    public int BestYearIndex;
}

/// <summary>作物产量榜状态。</summary>
public struct RankingCropState : IComponent, IKeyedComponent
{
    /// <summary>榜单句柄。</summary>
    public int RankingHandle;

    /// <summary>历史最佳名次（1..100）。</summary>
    public int BestRank;

    /// <summary>已发放的档位奖励位掩码（1 = 前 30，2 = 前 10，4 = 第一）。</summary>
    public int BonusFlag;

    /// <summary>本年累计收获量。</summary>
    public int YearQuantity;

    /// <summary>历史最佳年产量。</summary>
    public int BestYearQuantity;

    /// <summary>最近一次对齐的年序号；-1 表示从未对齐。</summary>
    public int LastYearIndex;

    /// <inheritdoc />
    public int Key => RankingHandle;
}

/// <summary>农场榜的历史最佳名次。</summary>
public struct RankingFarmBest : IComponent, IKeyedComponent
{
    /// <summary>榜单句柄。</summary>
    public int RankingHandle;

    /// <summary>历史最佳名次（1..999）。</summary>
    public int Best;

    /// <inheritdoc />
    public int Key => RankingHandle;
}
