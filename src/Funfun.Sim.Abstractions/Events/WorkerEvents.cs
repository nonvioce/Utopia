using Funfun.Sim.Ecs;
using Funfun.Sim.State;

namespace Funfun.Sim.Events;

/// <summary>雇了一名工人。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Worker">工人实体。</param>
/// <param name="WorkerHandle">工人模板句柄。</param>
public readonly record struct WorkerHired(long Tick, long Seq, EntityId Worker, int WorkerHandle) : ISimEvent;

/// <summary>解雇了一名工人。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Worker">已销毁的工人实体 id（销毁后 id 不复用）。</param>
/// <param name="WorkerHandle">工人模板句柄。</param>
public readonly record struct WorkerFired(long Tick, long Seq, EntityId Worker, int WorkerHandle) : ISimEvent;

/// <summary>工人接到一项作业并开始干。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Worker">工人实体。</param>
/// <param name="Plot">作业地块。</param>
/// <param name="Task">作业类型。</param>
public readonly record struct WorkerTaskStarted(
    long Tick,
    long Seq,
    EntityId Worker,
    EntityId Plot,
    WorkKind Task) : ISimEvent;

/// <summary>工人完成了一项作业。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Worker">工人实体。</param>
/// <param name="Plot">作业地块。</param>
/// <param name="Task">作业类型。</param>
public readonly record struct WorkerTaskCompleted(
    long Tick,
    long Seq,
    EntityId Worker,
    EntityId Plot,
    WorkKind Task) : ISimEvent;

/// <summary>工人吃了午饭。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Worker">工人实体。</param>
/// <param name="LunchHandle">菜单句柄；-1 表示没有可用的菜单。</param>
/// <param name="StaminaGain">体力恢复量。</param>
/// <param name="PowerGain">力量增加量。</param>
/// <param name="BrainGain">脑力增加量。</param>
/// <param name="SatisfactionGain">满意度增加量。</param>
public readonly record struct WorkerAteLunch(
    long Tick,
    long Seq,
    EntityId Worker,
    int LunchHandle,
    int StaminaGain,
    int PowerGain,
    int BrainGain,
    int SatisfactionGain) : ISimEvent;

/// <summary>工人买了装备。</summary>
/// <param name="Tick">事件发生时的绝对 tick。</param>
/// <param name="Seq">事件的全局序号（从 1 起单调递增）。</param>
/// <param name="Worker">工人实体。</param>
/// <param name="EquipmentHandle">装备句柄。</param>
public readonly record struct WorkerEquipmentBought(long Tick, long Seq, EntityId Worker, int EquipmentHandle) : ISimEvent;
