using System;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.Sim;

/// <summary>
/// 表现层里唯一持有 <see cref="ISimulation"/> 的节点：按契约帧序推进、翻译事件、转发命令。
/// 不做规则计算，不判断按钮可用性（一律走 Validate）。
/// </summary>
public partial class SimHost : Node
{

    /// <summary>事件翻译分组：由 ProcessEvents 统一派发，未命中返回 false。</summary>
    private bool DispatchWorldEvent(ISimEvent simEvent)
    {
        switch (simEvent)
        {
            case Funfun.Sim.Events.DayStarted day:
                EmitSignal(SignalName.DayStarted, day.DayIndex);
                return true;

            case Funfun.Sim.Events.SpeedChanged speed:
                EmitSignal(SignalName.SpeedChanged, speed.Speed);
                return true;

            case Funfun.Sim.Events.WeatherChanged weather:
                EmitSignal(SignalName.WeatherChanged, weather.WeatherHandle);
                return true;

            case Funfun.Sim.Events.CropPlanted planted:
                EmitSignal(SignalName.CropPlanted, planted.Plot.Value, planted.CropHandle);
                return true;

            case Funfun.Sim.Events.CropStageAdvanced advanced:
                EmitSignal(SignalName.CropStageAdvanced, advanced.Plot.Value, advanced.CropHandle, advanced.Stage);
                return true;

            case Funfun.Sim.Events.CropMatured matured:
                EmitSignal(SignalName.CropMatured, matured.Plot.Value, matured.CropHandle);
                return true;

            case Funfun.Sim.Events.CropWatered watered:
                EmitSignal(SignalName.CropWatered, watered.Plot.Value, watered.CropHandle);
                return true;

            case Funfun.Sim.Events.CropHarvested harvested:
                EmitSignal(SignalName.CropHarvested, harvested.Plot.Value, harvested.CropHandle, harvested.Units, harvested.Quality);
                EmitSignal(SignalName.Notice, "收获 " + harvested.Units + " 单位");
                return true;

            case Funfun.Sim.Events.CropDied died:
                EmitSignal(SignalName.CropDied, died.Plot.Value, died.CropHandle, (int)died.Cause);
                return true;

            case Funfun.Sim.Events.PlotTilled tilled:
                EmitSignal(SignalName.PlotTilled, tilled.Plot.Value);
                EmitSignal(SignalName.Notice, "已复耕");
                return true;

            case Funfun.Sim.Events.PlotFallowed fallowed:
                EmitSignal(SignalName.PlotFallowed, fallowed.Plot.Value);
                EmitSignal(SignalName.Notice, "已撂荒");
                return true;

            case Funfun.Sim.Events.CropSold sold:
                EmitSignal(SignalName.Notice, "卖出 " + sold.Units + " 单位 +" + sold.Gold + " 金");
                return true;

            case Funfun.Sim.Events.VisitorArrived arrived:
                EmitSignal(SignalName.VisitorArrived, arrived.Visitor.Value, arrived.VisitorIndex, arrived.Satisfaction);
                return true;

            case Funfun.Sim.Events.VisitorDeparted departed:
                EmitSignal(SignalName.VisitorDeparted, departed.Visitor.Value);
                return true;

            case Funfun.Sim.Events.AnimalProduced produced:
                EmitSignal(SignalName.AnimalProduced, produced.AnimalHandle, produced.CropHandle, produced.Units, produced.Quality);
                EmitSignal(SignalName.Notice, "动物产出 " + produced.Units + " " + CropName(produced.CropHandle));
                return true;

            case Funfun.Sim.Events.WorkerTaskStarted started:
                EmitSignal(SignalName.WorkerTaskStarted, started.Worker.Value, (int)started.Task);
                return true;

            case Funfun.Sim.Events.WorkerTaskCompleted completed:
                EmitSignal(SignalName.WorkerTaskCompleted, completed.Worker.Value, (int)completed.Task);
                return true;

            case Funfun.Sim.Events.WorkerAteLunch lunch:
                EmitSignal(SignalName.WorkerAteLunch, lunch.Worker.Value);
                return true;

            case Funfun.Sim.Events.WorkerHired hired:
                EmitSignal(SignalName.WorkerHired, hired.Worker.Value, hired.WorkerHandle);
                EmitSignal(SignalName.Notice, "雇到 " + WorkerName(hired.WorkerHandle));
                return true;

            case Funfun.Sim.Events.WorkerFired fired:
                EmitSignal(SignalName.WorkerFired, fired.Worker.Value, fired.WorkerHandle);
                EmitSignal(SignalName.Notice, "解雇 " + WorkerName(fired.WorkerHandle));
                return true;

            case Funfun.Sim.Events.WorkerEquipmentBought equipment:
                EmitSignal(
                    SignalName.WorkerEquipmentBought,
                    equipment.Worker.Value,
                    equipment.EquipmentHandle);
                EmitSignal(SignalName.Notice, "装备 " + EquipmentName(equipment.EquipmentHandle));
                return true;

            case Funfun.Sim.Events.FactoryJobStarted started:
                EmitSignal(SignalName.FactoryJobStarted, started.Job.Value, started.RecipeHandle);
                // 配方名与进度已在信息面板里，飘字只保留一条「已开工」，不重复播报。
                EmitSignal(SignalName.Notice, "已开工");
                return true;

            case Funfun.Sim.Events.FactoryJobCompleted factory:
                EmitSignal(SignalName.FactoryJobCompleted, factory.CropHandle, factory.Units);
                EmitSignal(SignalName.Notice, "加工完成 +" + factory.Units + " " + CropName(factory.CropHandle));
                return true;

            case Funfun.Sim.Events.Combined combined:
                EmitSignal(
                    SignalName.Combined,
                    combined.RecipeHandle,
                    combined.CropHandle,
                    combined.Units,
                    combined.Quality);
                EmitSignal(
                    SignalName.Notice,
                    "组合完成 +" + combined.Units + " " + CropName(combined.CropHandle));
                return true;

            case Funfun.Sim.Events.Gathered gathered:
            {
                EmitSignal(
                    SignalName.Gathered,
                    gathered.NodeHandle,
                    gathered.CropHandle,
                    gathered.Units,
                    gathered.Gold);
                string suffix = gathered.Units > 0
                    ? "+" + gathered.Units + " " + CropName(gathered.CropHandle)
                    : "+" + gathered.Gold + " 金";
                EmitSignal(SignalName.Notice, "采集 " + suffix);
                return true;
            }

            case Funfun.Sim.Events.VehicleBought vehicleBought:
                EmitSignal(
                    SignalName.VehicleBought,
                    vehicleBought.Vehicle.Value,
                    vehicleBought.VehicleHandle);
                EmitSignal(SignalName.Notice, "买入 " + VehicleName(vehicleBought.VehicleHandle));
                return true;

            case Funfun.Sim.Events.VehicleUpgraded upgraded:
                EmitSignal(
                    SignalName.VehicleUpgraded,
                    upgraded.Vehicle.Value,
                    upgraded.Level);
                EmitSignal(
                    SignalName.Notice,
                    "升级 " + VehicleNameOf(upgraded.Vehicle) + " Lv " + upgraded.Level);
                return true;

            case Funfun.Sim.Events.AnimalsFed fed:
                EmitSignal(SignalName.AnimalsFed, fed.AnimalHandle, fed.Animals, fed.FeedUnits);
                EmitSignal(SignalName.Notice, "喂食 " + fed.Animals + " 头 · 消耗 "
                    + fed.FeedUnits + " " + FeedName(fed.AnimalHandle));
                return true;

            case Funfun.Sim.Events.AnimalBought bought:
                EmitSignal(SignalName.AnimalBought, bought.Animal.Value, bought.AnimalHandle);
                EmitSignal(SignalName.Notice, "买入 " + AnimalName(bought.AnimalHandle));
                return true;

            default:
                return false;
        }
    }
}
