using Funfun.Sim;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.World;

/// <summary>
/// 雨幕层：CanvasLayer 5 只覆盖世界，UI 在 CanvasLayer 10 之上，雨丝不会盖住按钮。
/// 昼夜/季节色调由 <see cref="WorldTint"/>（CanvasModulate）负责，这里只画雨和湿润感。
/// 地面湿润度下雨为 1，雨停后按 <see cref="WetFadeSeconds"/> 线性淡出。
/// </summary>
public partial class WorldAtmosphere : Control
{
    /// <summary>雨停后地面湿润色淡出时长（秒）。</summary>
    public const float WetFadeSeconds = 2f;

    /// <summary>雨天地面湿润色最大不透明度（轻量冷色，不压过地形细节）。</summary>
    public const float WetAlpha = 0.07f;

    private ISimulation? _sim;
    private int _weatherHandle = -1;
    private bool _rainy;
    private bool _weatherDirty;
    private float _rainTime;
    private float _wetness;

    /// <summary>当前天气是否雨天（只读 WeatherDef.Rain）；smoke 只读断言。</summary>
    public bool IsRainingNow => _rainy;

    /// <summary>地面湿润度 0..1；雨天为 1，雨停后 2 秒线性淡出到 0。</summary>
    public float Wetness => _wetness;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        SetProcess(false);
    }

    public void Bind(ISimulation sim)
    {
        _sim = sim;
        _weatherHandle = -1;
        _rainy = false;
        _weatherDirty = false;
        _rainTime = 0f;
        _wetness = 0f;
        RefreshState();
    }

    public void OnTicked(long tick)
    {
        if (_sim is null)
        {
            return;
        }

        if (!_weatherDirty && tick % 10 != 0)
        {
            return;
        }

        _weatherDirty = false;
        RefreshState();
    }

    /// <summary>
    /// 天气事件只标记待对账；同一帧事件排空后的 OnTicked 统一读最终 WeatherState，
    /// 避免批量 StepTicks 跨过「下雨 → 放晴」时被中间事件留下晴天湿地面。
    /// </summary>
    public void SetWeather(int weatherHandle)
    {
        _weatherHandle = weatherHandle;
        _weatherDirty = true;
    }

    /// <summary>
    /// 截图/自测入口：立即按模拟层当前天气对账；snapWetness=true 时湿润度直接对齐
    /// 当前天气（雨天 1、晴天 0），供批量推进后的确定性画面使用。
    /// </summary>
    public void RefreshNow(bool snapWetness = false)
    {
        _weatherDirty = false;
        RefreshState();
        if (snapWetness)
        {
            _wetness = _rainy ? 1f : 0f;
            UpdateProcess();
            QueueRedraw();
        }
    }

    /// <summary>推进雨丝/湿润淡出；正常由 _Process 每帧调用，smoke 可用固定步长断言。</summary>
    public void AdvanceFx(float delta)
    {
        if (delta <= 0f)
        {
            return;
        }

        if (_rainy)
        {
            _rainTime += delta;
            QueueRedraw();
            return;
        }

        if (_wetness <= 0f)
        {
            UpdateProcess();
            return;
        }

        _wetness = Mathf.Max(0f, _wetness - delta / WetFadeSeconds);
        UpdateProcess();
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        AdvanceFx((float)delta);
    }

    public override void _Draw()
    {
        if (!_rainy && _wetness <= 0f)
        {
            return;
        }

        Vector2 size = Size;
        if (size.X <= 0f || size.Y <= 0f)
        {
            return;
        }

        // 轻微地面湿润色：很淡的一层冷色，随 Wetness 在雨停后 2 秒内淡出。
        if (_wetness > 0f)
        {
            DrawRect(
                new Rect2(Vector2.Zero, size),
                new Color(0.12f, 0.18f, 0.30f, WetAlpha * _wetness));
        }

        if (!_rainy)
        {
            return;
        }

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

        int handle = _weatherHandle;
        if (_sim.World.TryFirst<WeatherState>(out EntityId weather))
        {
            handle = _sim.World.Get<WeatherState>(weather).WeatherHandle;
        }

        _weatherHandle = handle;
        bool rainy = _sim.Content.Weathers.Contains(handle)
            && _sim.Content.Weathers[handle].Rain;
        if (rainy)
        {
            if (!_rainy)
            {
                _wetness = 1f;
            }

            _rainy = true;
        }
        else
        {
            _rainy = false;
        }

        UpdateProcess();
        QueueRedraw();
    }

    private void UpdateProcess() => SetProcess(_rainy || _wetness > 0f);
}
