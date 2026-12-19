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

    private ISimulation? _sim;
    private long _lastGold = long.MinValue;
    private long _lastDateKey = long.MinValue;
    private int _lastSpeed = int.MinValue;
    private bool _lastPaused;

    /// <summary>true = 每帧用真实时间 Update；false = 只按 StepTicks 固定步推进。</summary>
    public bool Realtime { get; set; }

    public ISimulation Simulation => _sim!;

    public bool IsBound => _sim is not null;

    public override void _Process(double delta)
    {
        if (!Realtime || _sim is null)
        {
            return;
        }

        _sim.Update(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        ProcessFrame();
    }

    public void Bind(ISimulation sim)
    {
        _sim = sim ?? throw new ArgumentNullException(nameof(sim));
        UpdateSingletons(force: true);
    }

    /// <summary>固定步推进（headless 自测 / 主动快进）。</summary>
    public void StepTicks(int ticks)
    {
        if (_sim is null)
        {
            return;
        }

        _sim.Step(ticks);
        ProcessFrame();
    }



    private bool Can(ICommand command)
    {
        return _sim is not null && _sim.Validate(command).IsSuccess;
    }

    private bool Run(ICommand command)
    {
        if (_sim is null)
        {
            return false;
        }

        CommandResult check = _sim.Validate(command);
        if (!check.IsSuccess)
        {
            EmitSignal(SignalName.CommandRejected, CommandErrorText.Describe(check));
            return false;
        }

        CommandResult result = _sim.Execute(command);
        if (!result.IsSuccess)
        {
            EmitSignal(SignalName.CommandRejected, CommandErrorText.Describe(result));
            return false;
        }

        ProcessFrame();
        return true;
    }

    private void ProcessFrame()
    {
        if (_sim is null)
        {
            return;
        }

        ProcessEvents();
        UpdateSingletons(force: false);
        EmitSignal(SignalName.Ticked, _sim.Tick);
    }

    private void ProcessEvents()
    {
        if (_sim is null)
        {
            return;
        }

        IReadOnlyList<ISimEvent> events = _sim.DrainEvents();
        for (int i = 0; i < events.Count; i++)
        {
            if (!DispatchWorldEvent(events[i]))
            {
                DispatchSystemEvent(events[i]);
            }
        }
    }


}
