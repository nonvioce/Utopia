namespace Funfun.Sim.Content;

/// <summary>观光参数（<c>tourism.json</c>）。</summary>
public sealed record TourismDef
{
    /// <summary>每月门票结算的基础人数。</summary>
    public int BaseVisitors { get; init; }

    /// <summary>每月门票结算时每栋建筑增加的人数。</summary>
    public int VisitorsPerBuilding { get; init; }

    /// <summary>每月门票结算时每个生效组合增加的人数。</summary>
    public int VisitorsPerCombo { get; init; }

    /// <summary>每人门票价。</summary>
    public long TicketPrice { get; init; }

    /// <summary>每天开园的基础到访人数（默认 2）。</summary>
    public int DailyVisitors { get; init; } = 2;

    /// <summary>每天每栋建筑增加的到访人数（默认 1）。</summary>
    public int DailyVisitorsPerBuilding { get; init; } = 1;

    /// <summary>每天每个生效组合增加的到访人数（默认 1）。</summary>
    public int DailyVisitorsPerCombo { get; init; } = 1;

    /// <summary>每天到访人数上限（默认 12）。</summary>
    public int MaxDailyVisitors { get; init; } = 12;

    /// <summary>每天开园的小时（默认 9）。</summary>
    public int OpenHour { get; init; } = 9;

    /// <summary>游客停留时长下限（tick，默认 15）。</summary>
    public int StayTicksMin { get; init; } = 15;

    /// <summary>游客停留时长上限（tick，默认 45）。</summary>
    public int StayTicksMax { get; init; } = 45;

    /// <summary>游客到队首时的购买概率（万分比，默认 6000）。</summary>
    public int PurchaseChanceBp { get; init; } = 6000;

    /// <summary>游客零售加价（万分比，默认 3000）。</summary>
    public int RetailMarkupBp { get; init; } = 3000;

    /// <summary>数据来源标记（原样透传）。</summary>
    public string Source { get; init; } = string.Empty;
}
