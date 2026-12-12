using System;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;


namespace Funfun.Game.Sim;

public partial class SimHost : Node
{
    public void RequestSpeed(int speed)
    {
        if (_sim is null)
        {
            return;
        }

        Run(new SetSpeed(speed));
    }

    public void SetPaused(bool paused)
    {
        if (_sim is null)
        {
            return;
        }

        _sim.SetPaused(paused);
        UpdateSingletons(force: false);
    }

    public void TogglePause()
    {
        if (_sim is not null)
        {
            SetPaused(!_sim.IsPaused);
        }
    }

    public IReadOnlyList<int> SpeedOptions => _sim?.Content.Time.SpeedMultipliers ?? Array.Empty<int>();
}
