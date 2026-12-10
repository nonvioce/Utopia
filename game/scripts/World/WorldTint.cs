using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 世界色调：用 CanvasModulate 只压世界画布（默认 CanvasLayer 0），
/// UI 在 CanvasLayer 10、雨幕在 5，不会被染暗。
/// 只读日历/天气，不改变任何模拟状态。
/// </summary>
public partial class WorldTint : CanvasModulate
{
    private static readonly Color Night = new(0.55f, 0.62f, 0.85f);
    private static readonly Color Spring = new(0.97f, 1.00f, 0.96f);
    private static readonly Color Summer = new(1.00f, 0.99f, 0.93f);
    private static readonly Color Autumn = new(1.00f, 0.95f, 0.86f);
    private static readonly Color Winter = new(0.93f, 0.97f, 1.00f);
    private static readonly Color Overcast = new(0.84f, 0.88f, 0.96f);

    private ISimulation? _sim;
    private int _weatherHandle = -1;

    public void Bind(ISimulation sim)
    {
        _sim = sim;
        _weatherHandle = CurrentWeatherHandle();
        Apply();
    }

    public void OnTicked(long tick)
    {
        if (_sim is null || tick % 10 != 0)
        {
            return;
        }

        _weatherHandle = CurrentWeatherHandle();
        Apply();
    }

    public void SetWeather(int weatherHandle)
    {
        _weatherHandle = weatherHandle;
        Apply();
    }

    private void Apply()
    {
        if (_sim is null)
        {
            return;
        }

        Color color = _sim.Date.SeasonIndex switch
        {
            0 => Spring,
            1 => Summer,
            2 => Autumn,
            _ => Winter,
        };

        if (IsRainy())
        {
            color = new Color(color.R * Overcast.R, color.G * Overcast.G, color.B * Overcast.B, color.A);
        }

        int nightStart = _sim.Calendar.NightStartHour;
        int nightEnd = _sim.Calendar.NightEndHour;
        int hour = _sim.Date.Hour;
        if (hour >= nightStart || hour < nightEnd)
        {
            color = Night;
        }

        Color = color;
        Visible = true;
    }

    private int CurrentWeatherHandle()
    {
        return _sim is not null && _sim.World.TryFirst<WeatherState>(out EntityId entity)
            ? _sim.World.Get<WeatherState>(entity).WeatherHandle
            : -1;
    }

    private bool IsRainy()
    {
        return _sim is not null
            && _sim.Content.Weathers.Contains(_weatherHandle)
            && _sim.Content.Weathers[_weatherHandle].Rain;
    }
}
