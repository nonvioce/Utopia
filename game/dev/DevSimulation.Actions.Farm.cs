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

    private CommandResult ValidateTill(TillPlot till)
    {
        if (!_world.TryGet(till.Plot, out Soil soil))
        {
            return CommandResult.Fail(CommandError.NotAPlot, entity: till.Plot);
        }

        if (!soil.Fallowed)
        {
            return CommandResult.Fail(CommandError.PlotNotFallowed, entity: till.Plot);
        }

        long cost = _content.Constants.TillCost;
        return _gold < cost
            ? CommandResult.Fail(CommandError.InsufficientGold, cost - _gold, entity: till.Plot)
            : CommandResult.Ok(-cost, till.Plot);
    }

    private CommandResult Till(TillPlot till)
    {
        _world.TryGet(till.Plot, out Soil soil);
        long cost = _content.Constants.TillCost;
        soil.Fallowed = false;
        soil.TilledTick = _tick;
        _world.Set(till.Plot, soil);
        SetGold(_gold - cost);
        Emit(new PlotTilled(_tick, ++_seq, till.Plot));
        return CommandResult.Ok(-cost, till.Plot);
    }

    private CommandResult ValidateFallow(FallowPlot fallow)
    {
        if (!_world.TryGet(fallow.Plot, out Soil soil))
        {
            return CommandResult.Fail(CommandError.NotAPlot, entity: fallow.Plot);
        }

        if (soil.Fallowed)
        {
            return CommandResult.Fail(CommandError.PlotFallowed, entity: fallow.Plot);
        }

        if (_world.Has<Crop>(fallow.Plot))
        {
            return CommandResult.Fail(CommandError.PlotOccupied, entity: fallow.Plot);
        }

        if (_world.TryGet(fallow.Plot, out FieldWork work) && !work.Worker.IsNone)
        {
            return CommandResult.Fail(CommandError.PlotClaimed, entity: fallow.Plot);
        }

        return CommandResult.Ok(entity: fallow.Plot);
    }

    private CommandResult Fallow(FallowPlot fallow)
    {
        _world.TryGet(fallow.Plot, out Soil soil);
        soil.Fallowed = true;
        _world.Set(fallow.Plot, soil);
        Emit(new PlotFallowed(_tick, ++_seq, fallow.Plot));
        return CommandResult.Ok(entity: fallow.Plot);
    }

    private CommandResult ValidateSetPlan(SetPlotPlan plan)
    {
        if (!_world.TryGet(plan.Plot, out Soil _))
        {
            return CommandResult.Fail(CommandError.NotAPlot, entity: plan.Plot);
        }

        if (plan.Enabled && !_content.Crops.TryGet(plan.CropId, out _, out _))
        {
            return CommandResult.Fail(CommandError.UnknownContent, entity: plan.Plot);
        }

        return CommandResult.Ok(entity: plan.Plot);
    }

    private CommandResult SetPlan(SetPlotPlan command)
    {
        if (!_world.TryGet(command.Plot, out PlotPlan plan))
        {
            plan = default;
        }

        if (command.Enabled)
        {
            _content.Crops.TryGet(command.CropId, out _, out int handle);
            plan.CropHandle = handle;
            plan.Enabled = true;
        }
        else
        {
            plan.CropHandle = -1;
            plan.Enabled = false;
        }

        _world.Set(command.Plot, plan);
        return CommandResult.Ok(entity: command.Plot);
    }

    private CommandResult ValidateSetPreferredWorker(SetPreferredWorker preferred)
    {
        if (!_world.TryGet(preferred.Plot, out Soil _))
        {
            return CommandResult.Fail(CommandError.NotAPlot, entity: preferred.Plot);
        }

        if (!preferred.Worker.IsNone && !_world.Has<Worker>(preferred.Worker))
        {
            return CommandResult.Fail(CommandError.NotAWorker, entity: preferred.Worker);
        }

        return CommandResult.Ok(entity: preferred.Plot);
    }

    private CommandResult SetPreferredWorker(SetPreferredWorker command)
    {
        if (!_world.TryGet(command.Plot, out PlotPlan plan))
        {
            plan = default;
        }

        plan.PreferredWorker = command.Worker;
        _world.Set(command.Plot, plan);
        return CommandResult.Ok(entity: command.Plot);
    }

    private CommandResult Harvest(HarvestPlot harvest)
    {
        _world.TryGet(harvest.Plot, out Crop crop);
        CropDef def = _content.Crops[crop.CropHandle];
        int units = def.YieldUnits;
        AddToBarn(def.Id, units);
        Emit(new CropHarvested(_tick, ++_seq, harvest.Plot, crop.CropHandle, units, 0, 0, false, EntityId.None));
        AppendLog(LogTrigger.CropHarvested, units);
        RegisterBibleFor("crop", def.Id);

        if (def.MaxHarvests <= 1)
        {
            _world.Remove<Crop>(harvest.Plot.Value);
        }
        else
        {
            crop.Stage = 0;
            crop.StageProgress = 0;
            crop.Mature = false;
            crop.Harvests++;
            _world.Set(harvest.Plot, crop);
        }

        return CommandResult.Ok(0, harvest.Plot, units);
    }

    private CommandResult Sell(SellCrop sell)
    {
        _content.Crops.TryGetHandle(sell.CropId, out int handle);
        CropDef def = _content.Crops[handle];
        long income = def.SellPrice * sell.Units;
        AddToBarn(def.Id, -sell.Units);
        SetGold(_gold + income);
        Emit(new CropSold(_tick, ++_seq, handle, sell.Units, income));
        AppendLog(LogTrigger.CropSold, income);
        return CommandResult.Ok(income, EntityId.None, sell.Units);
    }

    // —— 第 23 批：建造 / 拆除 / 道路（dev 最小实现，规则数值只走内容表）——
}
