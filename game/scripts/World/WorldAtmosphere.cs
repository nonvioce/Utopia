using Funfun.Sim;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 雨幕层：CanvasLayer 5 只覆盖世界，UI 在 CanvasLayer 10 之上，雨丝不会盖住按钮。
/// 昼夜/季节色调由 <see cref="WorldTint"/>（CanvasModulate）负责，这里只画雨和湿润感。
/// </summary>
public partial class WorldAtmosphere : Control
{
    private ISimulation? _sim;
    private int _weatherHandle = -1;
    private string _weatherId = "sunny";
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
        if (!IsRainy())
        {
            return;
        }

        Vector2 size = Size;
        if (size.X <= 0f || size.Y <= 0f)
        {
            return;
        }

        // 轻微地面湿润色：很淡的一层冷色，主要靠雨丝表达下雨。
        DrawRect(new Rect2(Vector2.Zero, size), new Color(0.12f, 0.18f, 0.30f, 0.06f));

        var rain = new Color(0.76f, 0.86f, 1f, 0.38f);
        int drops = Mathf.Max(20, Mathf.RoundToInt(size.X / 26f));
        for (int i = 0; i < drops; i++)
        {
            float x = Mathf.PosMod(i * 137f + _rainTime * 240f, size.X);
            float y = Mathf.PosMod(i * 53f + _rainTime * 620f, size.Y);
            DrawLine(new Vector2(x, y), new Vector2(x - 7f, y - 20f), rain, 2f);
        }
    }

    private void RefreshState()
    {
        if (_sim is null)
        {
            return;
        }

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
}
