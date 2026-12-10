using Funfun.Sim.Ecs;

namespace Funfun.Sim.Commands;

/// <summary>
/// 按工人模板雇一名工人，出生在地图配置的工人出生点。
/// </summary>
/// <param name="WorkerId">工人模板 id。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.GoldDelta"/> = -雇佣费，<see cref="CommandResult.Entity"/> = 新工人。
/// 失败：<see cref="CommandError.UnknownContent"/>、<see cref="CommandError.HousingFull"/>、
/// <see cref="CommandError.InsufficientGold"/>。
/// </remarks>
public sealed record HireWorker(string WorkerId) : ICommand;

/// <summary>
/// 解雇一名工人（机器人同样可解雇）。正在作业的工人立即离岗，占用的地块随之释放。
/// </summary>
/// <param name="Worker">工人实体。</param>
/// <remarks>
/// 失败：<see cref="CommandError.NotAWorker"/>。
/// </remarks>
public sealed record FireWorker(EntityId Worker) : ICommand;

/// <summary>
/// 给工人买一件装备，装备的工量加成写入工人组件。
/// </summary>
/// <param name="Worker">工人实体。</param>
/// <param name="EquipmentId">装备 id。</param>
/// <remarks>
/// 成功：<see cref="CommandResult.GoldDelta"/> = -装备费。
/// 失败：<see cref="CommandError.NotAWorker"/>、<see cref="CommandError.UnknownContent"/>、
/// <see cref="CommandError.AlreadyEquipped"/>、<see cref="CommandError.InsufficientGold"/>。
/// </remarks>
public sealed record BuyEquipment(EntityId Worker, string EquipmentId) : ICommand;
