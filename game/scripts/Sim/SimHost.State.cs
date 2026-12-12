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
    private void UpdateSingletons(bool force)
    {
        if (_sim is null)
        {
            return;
        }

        if (_sim.World.TryFirst<Wallet>(out EntityId wallet))
        {
            long gold = _sim.World.Get<Wallet>(wallet).Gold;
            if (force || gold != _lastGold)
            {
                _lastGold = gold;
                EmitSignal(SignalName.GoldChanged, gold);
            }
        }

        DateOnlyKey date = new(_sim.Date);
        if (force || date.Key != _lastDateKey)
        {
            _lastDateKey = date.Key;
            EmitSignal(SignalName.DateChanged, date.Year, date.Month, date.Week, date.Hour, date.Minute);
        }

        if (force || _sim.Speed != _lastSpeed)
        {
            _lastSpeed = _sim.Speed;
            EmitSignal(SignalName.SpeedChanged, _lastSpeed);
        }

        if (force || _sim.IsPaused != _lastPaused)
        {
            _lastPaused = _sim.IsPaused;
            EmitSignal(SignalName.PausedChanged, _lastPaused);
        }
    }

    private readonly struct DateOnlyKey
    {
        public DateOnlyKey(Funfun.Sim.Time.GameDate date)
        {
            Year = date.Year;
            Month = date.Month;
            Week = date.WeekOfMonth;
            Hour = date.Hour;
            Minute = date.Minute;
            Key = ((((long)Year * 12 + Month) * 8 + Week) * 24 + Hour) * 60 + Minute;
        }

        public int Year { get; }

        public int Month { get; }

        public int Week { get; }

        public int Hour { get; }

        public int Minute { get; }

        public long Key { get; }
    }
}
