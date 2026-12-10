using Funfun.Sim.Ecs;

namespace Funfun.Sim.State;

/// <summary>土壤：可耕种地块的耕作状态。</summary>
public struct Soil : IComponent
{
    /// <summary>是否撂荒（撂荒期间不接活、不可播种）。</summary>
    public bool Fallowed;

    /// <summary>肥力（万分比）。</summary>
    public int FertilityBp;

    /// <summary>大地块产量加成（百分比）。</summary>
    public int LargeBlockPercent;

    /// <summary>开垦时的 tick。</summary>
    public long TilledTick;
}

/// <summary>
/// 一株作物。生长进度只有一份：<see cref="StageProgress"/> 以
/// <see cref="Funfun.Sim.Rules.RuleUnits.ProgressPerTick"/> 为单位，工量与自然生长共用。
/// </summary>
public struct Crop : IComponent
{
    /// <summary>作物句柄。</summary>
    public int CropHandle;

    /// <summary>播种时的 tick。</summary>
    public long PlantedTick;

    /// <summary>当前生长阶段（0..阶段数-1）。</summary>
    public int Stage;

    /// <summary>当前阶段已完成的进度。</summary>
    public long StageProgress;

    /// <summary>是否成熟。</summary>
    public bool Mature;

    /// <summary>本株已收获次数（连作作物据此回到第 0 阶段）。</summary>
    public int Harvests;

    /// <summary>水分。</summary>
    public int Water;

    /// <summary>浇水窗口起点 tick。</summary>
    public long WateredFromTick;

    /// <summary>浇水窗口终点 tick（不含）。</summary>
    public long WateredUntilTick;

    /// <summary>连续干旱累计的 tick。</summary>
    public int DryTicks;

    /// <summary>连续涝害累计的 tick。</summary>
    public int FloodTicks;

    /// <summary>道具叠加的售价加价（金额）。</summary>
    public int BonusPrice;

    /// <summary>售价加价的衰减计时（tick）。</summary>
    public int BonusPriceAge;

    /// <summary>道具叠加的产量加成（单位）。</summary>
    public int BonusQuantity;

    /// <summary>产量加成的衰减计时（tick）。</summary>
    public int BonusQuantityAge;
}

/// <summary>地块上的虫害状态。</summary>
public struct Pest : IComponent
{
    /// <summary>害虫句柄；-1 表示当天已判定但没有匹配的害虫。</summary>
    public int PestHandle;

    /// <summary>虫害开始的游戏日序号。</summary>
    public int SinceDay;

    /// <summary>最近一次判定的游戏日序号。</summary>
    public int LastRollDay;
}

/// <summary>地块的种植计划与派工。</summary>
public struct PlotPlan : IComponent
{
    /// <summary>计划播种的作物句柄；-1 表示未指定。</summary>
    public int CropHandle;

    /// <summary>计划是否启用。</summary>
    public bool Enabled;

    /// <summary>指定负责的工人；<see cref="EntityId.None"/> 表示不限定。</summary>
    public EntityId PreferredWorker;
}

/// <summary>地块作业占位：同一地块同一时刻只允许一个工人。</summary>
public struct FieldWork : IComponent
{
    /// <summary>占用该地块的工人；<see cref="EntityId.None"/> 表示空闲。</summary>
    public EntityId Worker;
}

/// <summary>工人的作业类型。</summary>
public enum WorkKind
{
    /// <summary>没有作业。</summary>
    None = 0,

    /// <summary>播种。</summary>
    Sow = 1,

    /// <summary>打理当前生长阶段。</summary>
    Grow = 2,

    /// <summary>收获。</summary>
    Harvest = 3,
}
