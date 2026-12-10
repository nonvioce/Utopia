using Funfun.Sim.Ecs;

namespace Funfun.Sim.Events;

/// <summary>放置了一座建筑（开工）。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Building">工地或建筑实体。</param>
/// <param name="BuildingHandle">建筑句柄。</param>
/// <param name="X">占地左上角列。</param>
/// <param name="Y">占地左上角行。</param>
/// <param name="FinishTick">完工 tick；立即建成的建筑等于 <see cref="ISimEvent.Tick"/>。</param>
public readonly record struct BuildingPlaced(
    long Tick,
    long Seq,
    EntityId Building,
    int BuildingHandle,
    int X,
    int Y,
    long FinishTick) : ISimEvent;

/// <summary>一座工地完工，开始提供效果。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Building">建筑实体（与原工地是同一个实体）。</param>
/// <param name="BuildingHandle">建筑句柄。</param>
public readonly record struct BuildingCompleted(long Tick, long Seq, EntityId Building, int BuildingHandle) : ISimEvent;

/// <summary>一座建筑或工地被拆除。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="BuildingHandle">建筑句柄。</param>
/// <param name="X">占地左上角列。</param>
/// <param name="Y">占地左上角行。</param>
/// <param name="GoldDelta">退款（正）或拆除费（负）。</param>
public readonly record struct BuildingDemolished(
    long Tick,
    long Seq,
    int BuildingHandle,
    int X,
    int Y,
    long GoldDelta) : ISimEvent;

/// <summary>铺了一段路。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="X">列。</param>
/// <param name="Y">行。</param>
public readonly record struct RoadPlaced(long Tick, long Seq, int X, int Y) : ISimEvent;

/// <summary>拆了一段路。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="X">列。</param>
/// <param name="Y">行。</param>
/// <param name="GoldDelta">拆除费（负数）。</param>
public readonly record struct RoadRemoved(long Tick, long Seq, int X, int Y, long GoldDelta) : ISimEvent;

/// <summary>买下了一块待售土地。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="LandHandle">土地句柄。</param>
/// <param name="Plot">新开垦的地块实体。</param>
public readonly record struct LandPurchased(long Tick, long Seq, int LandHandle, EntityId Plot) : ISimEvent;

/// <summary>清理了一块土地上的山石。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="LandHandle">土地句柄。</param>
public readonly record struct ObstacleCleared(long Tick, long Seq, int LandHandle) : ISimEvent;
