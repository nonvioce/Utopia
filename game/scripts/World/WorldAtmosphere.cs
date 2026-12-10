using Funfun.Sim;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 世界氛围层：全屏色带做昼夜/季节轻量色调，雨天叠加斜线雨幕。
/// 只读日历与天气状态，不改变任何模拟数据；UI 在更高层，不受影响。
/// </summary>
public partial class WorldAtmosphere : Control
{
    private ISimulation? _sim;
    private int _weatherHandle = -1;
    private string _weatherId = "sunny";
    private int _hour;
    private int _season;
    private float _rainTime;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        SetProcess(false);
    }

    public void Bind(ISimulation sim)
    {
        _sim = sim;
        RefreshState();
        UpdateRainProcess();
        QueueRedraw();
    }

    public void OnTicked(long tick)
    {
        if (_sim is null || tick % 10 != 0)
        {
            return;
        }

        RefreshState();
        UpdateRainProcess();
        QueueRedraw();
    }

    public void SetWeather(int weatherHandle)
    {
        _weatherHandle = weatherHandle;
        _weatherId = WeatherId(weatherHandle);
        UpdateRainProcess();
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        _rainTime += (float)delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        Vector2 size = Size;
        if (size.X <= 0f || size.Y <= 0f)
        {
            return;
        }

        DrawRect(new Rect2(Vector2.Zero, size), AmbientColor());

        if (!IsRainy())
        {
            return;
        }

        var rain = new Color(0.76f, 0.86f, 1f, 0.42f);
        int drops = Mathf.Max(24, Mathf.RoundToInt(size.X / 18f));
        for (int i = 0; i < drops; i++)
        {
            float x = Mathf.PosMod(i * 137f + _rainTime * 260f, size.X);
            float y = Mathf.PosMod(i * 53f + _rainTime * 640f, size.Y);
            DrawLine(new Vector2(x, y), new Vector2(x - 8f, y - 22f), rain, 2f);
        }
    }

    private void RefreshState()
    {
        if (_sim is null)
        {
            return;
        }

        _hour = _sim.Date.Hour;
        _season = _sim.Date.SeasonIndex;
        if (_sim.World.TryFirst<WeatherState>(out EntityId weather))
        {
            int handle = _sim.World.Get<WeatherState>(weather).WeatherHandle;
            if (handle != _weatherHandle)
            {
                _weatherHandle = handle;
                _weatherId = WeatherId(handle);
            }
        }
    }

    private string WeatherId(int handle)
    {
        return _sim is not null && _sim.Content.Weathers.Contains(handle)
            ? _sim.Content.Weathers[handle].Id
            : "sunny";
    }

    private bool IsRainy()
    {
        if (_sim is not null && _sim.Content.Weathers.Contains(_weatherHandle))
        {
            return _sim.Content.Weathers[_weatherHandle].Rain;
        }

        return _weatherId == "rainy";
    }

    private void UpdateRainProcess() => SetProcess(IsRainy());

    private Color AmbientColor()
    {
        var seasonTint = _season switch
        {
            0 => new Color(0.58f, 1f, 0.66f, 0.05f),
            1 => new Color(1f, 0.93f, 0.62f, 0.05f),
            2 => new Color(1f, 0.66f, 0.32f, 0.06f),
            _ => new Color(0.72f, 0.86f, 1f, 0.07f),
        };

        int nightStart = _sim?.Calendar.NightStartHour ?? 20;
        int nightEnd = _sim?.Calendar.NightEndHour ?? 6;
        bool night = _hour >= nightStart || _hour < nightEnd;
        if (!night)
        {
            return seasonTint;
        }

        return new Color(0.18f, 0.28f, 0.66f, 0.30f);
    }
}
