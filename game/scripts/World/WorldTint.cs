using Funfun.Game.UI;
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

    /// <summary>昼夜/雨天切换：Main 转给 AudioService，不复制第二份天气口径。</summary>
    [Signal]
    public delegate void AtmosphereChangedEventHandler(bool isNight, bool isRainy);

    /// <summary>季节切换：Main 转给 WorldRoot 更新丰收季装饰，不建事件总线。</summary>
    [Signal]
    public delegate void SeasonChangedEventHandler(int seasonIndex);

    /// <summary>季节换色过渡时长（秒）。</summary>
    public const float SeasonTransitionSeconds = 0.5f;

    private const float DayShadow = 0.55f;
    private const float RainShadow = 0.38f;
    private const float NightShadow = 0.20f;

    private static readonly Color Night = new(0.55f, 0.62f, 0.85f);
    private static readonly Color Spring = new(0.92f, 1.00f, 0.90f);
    private static readonly Color Summer = new(0.90f, 0.98f, 0.82f);
    private static readonly Color Autumn = new(1.00f, 0.91f, 0.74f);
    private static readonly Color Winter = new(0.88f, 0.94f, 1.00f);
    private static readonly Color Overcast = new(0.84f, 0.88f, 0.96f);

    private ISimulation? _sim;
    private int _weatherHandle = -1;
    private float _shadowStrength = DayShadow;
    private bool _atmosphereAnnounced;
    private bool _night;
    private bool _rainy;
    private int _seasonIndex = -1;
    private Color _seasonCurrent = Spring;
    private Color _seasonFrom = Spring;
    private Color _seasonTo = Spring;
    private float _transitionElapsed;
    private bool _transitioning;

    /// <summary>当前阴影浓度：白天最清晰，雨天略淡，夜晚最淡。</summary>
    public float ShadowStrength => _shadowStrength;

    /// <summary>当前是否夜晚（夜晚开始小时 ~ 次日清晨结束小时）。</summary>
    public bool IsNightNow { get; private set; }

    /// <summary>当前天气是否雨天（只读 WeatherDef.Rain）。</summary>
    public bool IsRainNow { get; private set; }

    /// <summary>最近一次 Apply 读取到的季节索引；未绑定时为 -1。</summary>
    public int SeasonIndex => _seasonIndex;

    /// <summary>季节色过渡是否仍在进行；smoke 只读断言。</summary>
    public bool SeasonTransitionActive => _transitioning;

    /// <summary>当前季节目标色（不含天气/夜晚修饰）；smoke 只读断言。</summary>
    public Color SeasonTargetColor => _seasonTo;

    /// <summary>夜晚调制色（供季节粒子等层沿用同一昼夜色板）。</summary>
    public static Color NightTint => Night;

    /// <summary>雨天叠乘色（供季节粒子等层沿用同一雨天色板）。</summary>
    public static Color OvercastTint => Overcast;

    /// <summary>四季目标色：春绿、夏浓、秋黄、冬淡。</summary>
    public static Color SeasonTint(int seasonIndex)
    {
        int index = ((seasonIndex % 4) + 4) % 4;
        return index switch
        {
            0 => Spring,
            1 => Summer,
            2 => Autumn,
            _ => Winter,
        };
    }

    public void Bind(ISimulation sim)
    {
        _sim = sim;
        _weatherHandle = CurrentWeatherHandle();
        _seasonIndex = -1;
        _seasonCurrent = SeasonTint(sim.Date.SeasonIndex);
        _seasonFrom = _seasonCurrent;
        _seasonTo = _seasonCurrent;
        _transitionElapsed = 0f;
        _transitioning = false;
        _atmosphereAnnounced = false;
        Apply();
    }

    public void OnTicked(long tick)
    {
        if (_sim is null)
        {
            return;
        }

        int season = ((_sim.Date.SeasonIndex % 4) + 4) % 4;
        if (tick % 10 != 0 && season == _seasonIndex)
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

    /// <summary>
    /// 截图/自测入口：批量 StepTicks 后立即按当前日期与天气对账，
    /// 避免末 tick 不整除 10 时错过季节/昼夜切换。
    /// </summary>
    public void RefreshNow()
    {
        _weatherHandle = CurrentWeatherHandle();
        Apply();
    }

    /// <summary>推进季节换色过渡；正常由 _Process 每帧调用，smoke 可用固定步长断言。</summary>
    public void AdvanceSeasonTransition(float delta)
    {
        if (!_transitioning || _sim is null)
        {
            return;
        }

        if (delta > 0f)
        {
            _transitionElapsed += delta;
        }

        float t = Mathf.Clamp(_transitionElapsed / SeasonTransitionSeconds, 0f, 1f);
        float eased = Mathf.SmoothStep(0f, 1f, t);
        _seasonCurrent = _seasonFrom.Lerp(_seasonTo, eased);
        if (t >= 1f)
        {
            _seasonCurrent = _seasonTo;
            _transitioning = false;
        }

        ApplyColor();
    }

    public override void _Process(double delta)
    {
        if (!_transitioning)
        {
            return;
        }

        AdvanceSeasonTransition((float)delta);
    }

    private void Apply()
    {
        if (_sim is null)
        {
            return;
        }

        int season = ((_sim.Date.SeasonIndex % 4) + 4) % 4;
        Color seasonTarget = SeasonTint(season);
        if (_seasonIndex < 0)
        {
            _seasonIndex = season;
            _seasonCurrent = seasonTarget;
            _seasonFrom = seasonTarget;
            _seasonTo = seasonTarget;
            _transitionElapsed = 0f;
            _transitioning = false;
        }
        else if (season != _seasonIndex)
        {
            _seasonIndex = season;
            _seasonFrom = _seasonCurrent;
            _seasonTo = seasonTarget;
            _transitionElapsed = 0f;
            if (UiMotion.ReducedMotion)
            {
                _seasonCurrent = seasonTarget;
                _transitioning = false;
            }
            else
            {
                _transitioning = true;
            }

            EmitSignal(SignalName.SeasonChanged, season);
        }

        bool night = IsNight();
        bool rainy = IsRainy();
        _night = night;
        _rainy = rainy;
        ApplyColor();

        float shadow = night ? NightShadow : (rainy ? RainShadow : DayShadow);
        if (!Mathf.IsEqualApprox(shadow, _shadowStrength))
        {
            _shadowStrength = shadow;
            EmitSignal(SignalName.ShadowStrengthChanged, shadow);
        }

        if (!_atmosphereAnnounced || night != IsNightNow || rainy != IsRainNow)
        {
            _atmosphereAnnounced = true;
            IsNightNow = night;
            IsRainNow = rainy;
            EmitSignal(SignalName.AtmosphereChanged, night, rainy);
        }
    }

    private void ApplyColor()
    {
        Color color = _seasonCurrent;
        if (_rainy)
        {
            color = new Color(color.R * Overcast.R, color.G * Overcast.G, color.B * Overcast.B, color.A);
        }

        if (_night)
        {
            color = Night;
        }

        Color = color;
        Visible = true;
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
