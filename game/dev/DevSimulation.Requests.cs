using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Events;
using Funfun.Sim.Rules;
using Funfun.Sim.Spatial;
using Funfun.Sim.State;
using Funfun.Sim.Time;

namespace Funfun.Game.DevSim;

/// <summary>
/// dev-only 的最小模拟：8×8 地块、钱包、时间推进、作物阶段生长、事件队列与最小命令集。
/// 只用于给表现层喂数据，不代表真实玩法规则。
/// </summary>
public sealed partial class DevSimulation : ISimulation
{

    private CommandResult Accept(AcceptRequest accept)
    {
        _content.Requests.TryGet(accept.RequestId, out RequestDef def, out int handle);
        RequestRuntime runtime = _requests[handle];
        runtime.Phase = RequestPhase.Accepted;
        runtime.AcceptedTick = _tick;
        runtime.DeadlineTick = _tick + (long)Math.Max(0, def.Months) * _calendar.TicksPerMonth;
        runtime.Delivered.Clear();
        Emit(new RequestAccepted(_tick, ++_seq, handle, runtime.DeadlineTick));
        return CommandResult.Ok(amount: def.Months);
    }

    private CommandResult DeliverAll(DeliverRequestAll deliver)
    {
        _content.Requests.TryGet(deliver.RequestId, out RequestDef def, out int handle);
        RequestRuntime runtime = _requests[handle];
        int total = 0;
        for (int i = 0; i < def.Requirements.Count; i++)
        {
            RequestRequirementDef requirement = def.Requirements[i];
            if (!_content.Crops.TryGetHandle(requirement.Crop, out int cropHandle))
            {
                continue;
            }

            int delivered = runtime.Delivered.TryGetValue(cropHandle, out int units) ? units : 0;
            int remaining = Math.Max(0, requirement.Units - delivered);
            int handIn = Math.Min(remaining, StockOf(requirement.Crop));
            if (handIn <= 0)
            {
                continue;
            }

            AddToBarn(requirement.Crop, -handIn);
            runtime.Delivered[cropHandle] = delivered + handIn;
            total += handIn;
            Emit(new RequestDelivered(_tick, ++_seq, handle, cropHandle, handIn));
        }

        long reward = 0;
        if (IsRequestSatisfied(def, runtime))
        {
            runtime.Phase = RequestPhase.Finished;
            reward = def.RewardGold;
            SetGold(_gold + reward);
            Emit(new RequestCompleted(_tick, ++_seq, handle, reward));
        }

        return CommandResult.Ok(reward, default, total);
    }

    /// <summary>
    /// 单项交付的校验：只处理「已接委托里的某一种作物」，数量超需求时截断到剩余量。
    /// 与一键交齐共用 RequestRuntime.Delivered / StockOf / IsRequestSatisfied，不新增数值。
    /// </summary>
    private CommandResult ValidateDeliverRequest(DeliverRequest deliver)
    {
        if (!_content.Requests.TryGet(deliver.RequestId, out RequestDef def, out int handle))
        {
            return CommandResult.Fail(CommandError.UnknownContent);
        }

        if (deliver.Units <= 0)
        {
            return CommandResult.Fail(CommandError.InvalidArgument);
        }

        RequestRuntime runtime = _requests[handle];
        if (runtime.Phase == RequestPhase.Finished)
        {
            return CommandResult.Fail(CommandError.NothingToDeliver);
        }

        if (runtime.Phase != RequestPhase.Accepted)
        {
            return CommandResult.Fail(CommandError.RequestNotAccepted);
        }

        if (!TryFindRequirement(def, deliver.CropId, out RequestRequirementDef requirement)
            || !_content.Crops.TryGetHandle(deliver.CropId, out int cropHandle))
        {
            return CommandResult.Fail(CommandError.CropNotRequested);
        }

        int delivered = runtime.Delivered.TryGetValue(cropHandle, out int units) ? units : 0;
        int remaining = Math.Max(0, requirement.Units - delivered);
        if (remaining == 0)
        {
            return CommandResult.Fail(CommandError.NothingToDeliver);
        }

        int handIn = Math.Min(deliver.Units, remaining);
        int stock = StockOf(deliver.CropId);
        if (stock < handIn)
        {
            return CommandResult.Fail(CommandError.NotEnoughStock, handIn - stock);
        }

        return CommandResult.Ok(amount: handIn);
    }

    /// <summary>只交这一种作物的指定数量；交齐全部需求时沿用一键交齐的结算路径。</summary>
    private CommandResult DeliverOne(DeliverRequest deliver)
    {
        if (!_content.Requests.TryGet(deliver.RequestId, out RequestDef def, out int handle)
            || !TryFindRequirement(def, deliver.CropId, out RequestRequirementDef requirement)
            || !_content.Crops.TryGetHandle(deliver.CropId, out int cropHandle))
        {
            // Execute 约定在 Validate 成功后调用；这里兜底防止直接 Execute 时越界。
            return CommandResult.Fail(CommandError.CropNotRequested);
        }

        RequestRuntime runtime = _requests[handle];
        int delivered = runtime.Delivered.TryGetValue(cropHandle, out int units) ? units : 0;
        int remaining = Math.Max(0, requirement.Units - delivered);
        int handIn = Math.Min(deliver.Units, remaining);

        AddToBarn(deliver.CropId, -handIn);
        runtime.Delivered[cropHandle] = delivered + handIn;
        Emit(new RequestDelivered(_tick, ++_seq, handle, cropHandle, handIn));

        long reward = 0;
        if (IsRequestSatisfied(def, runtime))
        {
            runtime.Phase = RequestPhase.Finished;
            reward = def.RewardGold;
            SetGold(_gold + reward);
            Emit(new RequestCompleted(_tick, ++_seq, handle, reward));
        }

        return CommandResult.Ok(reward, default, handIn);
    }

    private static bool TryFindRequirement(
        RequestDef def,
        string cropId,
        out RequestRequirementDef requirement)
    {
        for (int i = 0; i < def.Requirements.Count; i++)
        {
            if (string.Equals(def.Requirements[i].Crop, cropId, StringComparison.Ordinal))
            {
                requirement = def.Requirements[i];
                return true;
            }
        }

        requirement = null;
        return false;
    }

    private bool IsRequestSatisfied(RequestDef def, RequestRuntime runtime)
    {
        for (int i = 0; i < def.Requirements.Count; i++)
        {
            RequestRequirementDef requirement = def.Requirements[i];
            if (!_content.Crops.TryGetHandle(requirement.Crop, out int cropHandle))
            {
                return false;
            }

            int delivered = runtime.Delivered.TryGetValue(cropHandle, out int units) ? units : 0;
            if (delivered < requirement.Units)
            {
                return false;
            }
        }

        return true;
    }
}
