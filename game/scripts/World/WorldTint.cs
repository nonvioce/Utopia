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
    /// <summary>阴影浓度变化：Main 转给 WorldRoot，不经过事件总线。</summary>
    [Signal]
    public delegate void ShadowStrengthChangedEventHandler(float strength);

    private const float DayShadow = 0.55f;
    private const float RainShadow = 0.38f;
    private const float NightShadow = 0.20f;

    private static readonly Color Night = new(0.55f, 0.62f, 0.85f);
    private static readonly Color Spring = new(0.97f, 1.00f, 0.96f);
    private static readonly Color Summer = new(1.00f, 0.99f, 0.93f);
    private static readonly Color Autumn = new(1.00f, 0.95f, 0.86f);
    private static readonly Color Winter = new(0.93f, 0.97f, 1.00f);
    private static readonly Color Overcast = new(0.84f, 0.88f, 0.96f);

    private ISimulation? _sim;
    private int _weatherHandle = -1;
    private float _shadowStrength = DayShadow;

    /// <summary>当前阴影浓度：白天最清晰，雨天略淡，夜晚最淡。</summary>
    public float ShadowStrength => _shadowStrength;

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

        float shadow = IsNight() ? NightShadow : (IsRainy() ? RainShadow : DayShadow);
        if (!Mathf.IsEqualApprox(shadow, _shadowStrength))
        {
            _shadowStrength = shadow;
            EmitSignal(SignalName.ShadowStrengthChanged, shadow);
        }
    }

    private bool IsNight()
    {
        if (_sim is null)
        {
            return false;
        }

        int hour = _sim.Date.Hour;
        return hour >= _sim.Calendar.NightStartHour || hour < _sim.Calendar.NightEndHour;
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
