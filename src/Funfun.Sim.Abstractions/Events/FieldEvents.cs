using Funfun.Sim.Ecs;

namespace Funfun.Sim.Events;

/// <summary>作物死亡原因。</summary>
public enum CropDeathCause
{
    /// <summary>连续干旱达到致死时长。</summary>
    Dry = 0,

    /// <summary>连续涝害达到致死时长。</summary>
    Flood = 1,

    /// <summary>被周灾害清除。</summary>
    Disaster = 2,
}

/// <summary>浇水来源。</summary>
public enum WaterSource
{
    /// <summary>玩家手动浇水。</summary>
    Manual = 0,

    /// <summary>建筑或技能的自动浇水。</summary>
    Auto = 1,
}

/// <summary>本周天气改变。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="WeatherHandle">新的天气句柄；-1 表示没有配置。</param>
/// <param name="PreviousWeatherHandle">上一周的天气句柄；-1 表示没有。</param>
public readonly record struct WeatherChanged(long Tick, long Seq, int WeatherHandle, int PreviousWeatherHandle) : ISimEvent;

/// <summary>本周发生灾害。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="WeatherHandle">灾害对应的天气句柄。</param>
/// <param name="KilledCrops">被灾害清除的作物株数。</param>
public readonly record struct DisasterStarted(long Tick, long Seq, int WeatherHandle, int KilledCrops) : ISimEvent;

/// <summary>一株作物被种下。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Plot">地块实体。</param>
/// <param name="CropHandle">作物句柄。</param>
/// <param name="ByWorker">是否由工人播种（否则是玩家手动播种）。</param>
public readonly record struct CropPlanted(long Tick, long Seq, EntityId Plot, int CropHandle, bool ByWorker) : ISimEvent;

/// <summary>一株作物进入下一个生长阶段。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Plot">地块实体。</param>
/// <param name="CropHandle">作物句柄。</param>
/// <param name="Stage">新的阶段下标。</param>
public readonly record struct CropStageAdvanced(long Tick, long Seq, EntityId Plot, int CropHandle, int Stage) : ISimEvent;

/// <summary>一株作物成熟。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Plot">地块实体。</param>
/// <param name="CropHandle">作物句柄。</param>
public readonly record struct CropMatured(long Tick, long Seq, EntityId Plot, int CropHandle) : ISimEvent;

/// <summary>一株作物的浇水窗口被刷新。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Plot">地块实体。</param>
/// <param name="CropHandle">作物句柄。</param>
/// <param name="WateredUntilTick">窗口终点 tick（不含）。</param>
/// <param name="Source">浇水来源。</param>
public readonly record struct CropWatered(
    long Tick,
    long Seq,
    EntityId Plot,
    int CropHandle,
    long WateredUntilTick,
    WaterSource Source) : ISimEvent;

/// <summary>一株作物死亡并从地块上移除。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Plot">地块实体。</param>
/// <param name="CropHandle">作物句柄。</param>
/// <param name="Cause">死亡原因。</param>
public readonly record struct CropDied(long Tick, long Seq, EntityId Plot, int CropHandle, CropDeathCause Cause) : ISimEvent;

/// <summary>一株作物被收获。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Plot">地块实体。</param>
/// <param name="CropHandle">作物句柄。</param>
/// <param name="Units">收获单位数。</param>
/// <param name="Quality">品质（0..4）。</param>
/// <param name="PriceBonus">冻结进仓库的每单位加价（金额）。</param>
/// <param name="ByWorker">是否由工人收获（否则是玩家手动收获）。</param>
/// <param name="Vehicle">装货的车辆；<see cref="EntityId.None"/> 表示直接入仓。</param>
public readonly record struct CropHarvested(
    long Tick,
    long Seq,
    EntityId Plot,
    int CropHandle,
    int Units,
    int Quality,
    int PriceBonus,
    bool ByWorker,
    EntityId Vehicle) : ISimEvent;

/// <summary>地块出现虫害。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Plot">地块实体。</param>
/// <param name="PestHandle">害虫句柄。</param>
public readonly record struct PestAppeared(long Tick, long Seq, EntityId Plot, int PestHandle) : ISimEvent;

/// <summary>地块虫害结束。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Plot">地块实体。</param>
/// <param name="PestHandle">害虫句柄；-1 表示到期时没有匹配的害虫。</param>
public readonly record struct PestCleared(long Tick, long Seq, EntityId Plot, int PestHandle) : ISimEvent;

/// <summary>地块进入撂荒。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Plot">地块实体。</param>
public readonly record struct PlotFallowed(long Tick, long Seq, EntityId Plot) : ISimEvent;

/// <summary>地块复耕。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Plot">地块实体。</param>
public readonly record struct PlotTilled(long Tick, long Seq, EntityId Plot) : ISimEvent;
