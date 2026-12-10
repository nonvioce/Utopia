using Funfun.Sim.Ecs;

namespace Funfun.Sim.Events;

/// <summary>加工厂开工。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Job">作业实体。</param>
/// <param name="RecipeHandle">加工配方句柄。</param>
/// <param name="EndTick">完工 tick。</param>
public readonly record struct FactoryJobStarted(long Tick, long Seq, EntityId Job, int RecipeHandle, long EndTick) : ISimEvent;

/// <summary>加工成品入仓。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Job">作业实体。</param>
/// <param name="RecipeHandle">加工配方句柄。</param>
/// <param name="CropHandle">成品作物句柄。</param>
/// <param name="Units">成品单位数。</param>
/// <param name="Quality">成品品质（0..4）。</param>
public readonly record struct FactoryJobCompleted(
    long Tick,
    long Seq,
    EntityId Job,
    int RecipeHandle,
    int CropHandle,
    int Units,
    int Quality) : ISimEvent;

/// <summary>完成一次组合配方。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="RecipeHandle">组合配方句柄。</param>
/// <param name="CropHandle">成品作物句柄。</param>
/// <param name="Units">成品单位数。</param>
/// <param name="Quality">成品品质（两组原料的较低者）。</param>
public readonly record struct Combined(
    long Tick,
    long Seq,
    int RecipeHandle,
    int CropHandle,
    int Units,
    int Quality) : ISimEvent;

/// <summary>买了一件道具。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="ItemHandle">道具句柄。</param>
/// <param name="Units">买后的持有数。</param>
public readonly record struct ItemBought(long Tick, long Seq, int ItemHandle, int Units) : ISimEvent;

/// <summary>使用了一件道具。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="ItemHandle">道具句柄。</param>
/// <param name="Plot">目标地块；<see cref="EntityId.None"/> 表示全田生效。</param>
/// <param name="AffectedPlots">受影响的地块数。</param>
public readonly record struct ItemUsed(
    long Tick,
    long Seq,
    int ItemHandle,
    EntityId Plot,
    int AffectedPlots) : ISimEvent;

/// <summary>买了一头动物。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Animal">动物实体。</param>
/// <param name="AnimalHandle">动物句柄。</param>
public readonly record struct AnimalBought(long Tick, long Seq, EntityId Animal, int AnimalHandle) : ISimEvent;

/// <summary>给动物喂了食。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="AnimalHandle">动物句柄。</param>
/// <param name="Animals">喂到的头数。</param>
/// <param name="FeedUnits">消耗的饲料单位数。</param>
public readonly record struct AnimalsFed(long Tick, long Seq, int AnimalHandle, int Animals, int FeedUnits) : ISimEvent;

/// <summary>动物产出并入仓。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="AnimalHandle">动物句柄。</param>
/// <param name="CropHandle">产物作物句柄。</param>
/// <param name="Units">产出单位数。</param>
/// <param name="Quality">产物品质（0..4）。</param>
public readonly record struct AnimalProduced(
    long Tick,
    long Seq,
    int AnimalHandle,
    int CropHandle,
    int Units,
    int Quality) : ISimEvent;

/// <summary>在采集点采了一次。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="NodeHandle">采集点句柄。</param>
/// <param name="CropHandle">采到的作物句柄；-1 表示这次只拿到金币。</param>
/// <param name="Units">采到的单位数。</param>
/// <param name="Gold">采集金币。</param>
public readonly record struct Gathered(long Tick, long Seq, int NodeHandle, int CropHandle, int Units, long Gold) : ISimEvent;

/// <summary>买了一辆车。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Vehicle">车辆实体。</param>
/// <param name="VehicleHandle">车辆句柄。</param>
public readonly record struct VehicleBought(long Tick, long Seq, EntityId Vehicle, int VehicleHandle) : ISimEvent;

/// <summary>升级了一辆车。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Vehicle">车辆实体。</param>
/// <param name="Level">升级后的等级。</param>
public readonly record struct VehicleUpgraded(long Tick, long Seq, EntityId Vehicle, int Level) : ISimEvent;

/// <summary>收获的货物装上了车。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Vehicle">车辆实体。</param>
/// <param name="CropHandle">车载作物句柄。</param>
/// <param name="Units">车载单位数。</param>
/// <param name="Quality">车载货物品质。</param>
/// <param name="PriceBonus">车载货物的冻结加价。</param>
public readonly record struct VehicleLoaded(
    long Tick,
    long Seq,
    EntityId Vehicle,
    int CropHandle,
    int Units,
    int Quality,
    int PriceBonus) : ISimEvent;

/// <summary>车把货物卸进了谷仓。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Vehicle">车辆实体。</param>
/// <param name="CropHandle">卸下的作物句柄。</param>
/// <param name="Units">卸下的单位数。</param>
public readonly record struct VehicleUnloaded(long Tick, long Seq, EntityId Vehicle, int CropHandle, int Units) : ISimEvent;

/// <summary>按标价直接卖出了作物。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="CropHandle">作物句柄。</param>
/// <param name="Units">卖出的单位数。</param>
/// <param name="Gold">收入。</param>
public readonly record struct CropSold(long Tick, long Seq, int CropHandle, int Units, long Gold) : ISimEvent;
