using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Assets;
using Funfun.Game.Sim;
using Funfun.Game.World;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// HUD：顶部金币/日期/天气/季节，底部操作/仓库/种子三块可切换面板。
/// 只显示与转发意图；数值取 Rules，可用性取 Validate。
/// </summary>
public partial class Hud : Control
{

    public void SetGold(long gold)
    {
        bool first = _lastGold == long.MinValue;
        if (!first && gold != _lastGold)
        {
            ShowGoldFloat(gold - _lastGold);
        }

        _lastGold = gold;
        AnimateGold(gold, first);
        _shopPanel.SetGold(gold);
        _requestPanel.SetGold(gold);
        _skillShopPanel.SetGold(gold);
        _itemPanel.SetGold(gold);
        _buildPanel.SetGold(gold);
        _workerPanel.SetGold(gold);
        _gatherPanel.SetGold(gold);
        _vehiclePanel.SetGold(gold);
        _growthPanel.SetGold(gold);
        if (_growthPanel.Visible)
        {
            _growthPanel.Refresh();
        }

        _townPanel.SetGold(gold);
        if (_townPanel.Visible)
        {
            _townPanel.Refresh();
        }

        _tourPanel.SetGold(gold);
        if (_tourPanel.Visible)
        {
            _tourPanel.Refresh();
        }

        _contestPanel.SetGold(gold);
        if (_contestPanel.Visible)
        {
            _contestPanel.Refresh();
        }
    }

    /// <summary>顶栏金币 0.2s 滚动；首次绑定与 reduced motion 直接写目标值。</summary>
    private void AnimateGold(long target, bool first)
    {
        _goldTween?.Kill();
        _goldTween = null;
        if (first || UiMotion.ReducedMotion || _goldShown == target)
        {
            _goldShown = target;
            _goldLabel.Text = "金币 " + target;
            return;
        }

        long from = _goldShown;
        _goldTween = CreateTween();
        _goldTween.TweenMethod(
                Callable.From<double>(value =>
                {
                    _goldShown = (long)Math.Round(value);
                    _goldLabel.Text = "金币 " + _goldShown;
                }),
                from,
                target,
                0.2f)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        _goldTween.TweenCallback(Callable.From(() =>
        {
            _goldShown = target;
            _goldLabel.Text = "金币 " + target;
            _goldTween = null;
        }));
    }

    public void SetDate(int year, int month, int week, int hour, int minute)
    {
        _dateLabel.Text = $"Y{year + 1} M{month + 1} W{week + 1} {hour:00}:{minute:00}";
        _seasonLabel.Text = SeasonName();
        if (_weatherPanel.IsOpen)
        {
            _weatherPanel.Refresh();
        }
    }

    public void SetWeather(int weatherHandle)
    {
        if (_host is null || weatherHandle < 0 || !_host.Simulation.Content.Weathers.Contains(weatherHandle))
        {
            ApplyWeatherName(null);
            _weatherIcon.SetWeather("unknown");
            if (_weatherPanel.IsOpen)
            {
                _weatherPanel.Refresh();
            }

            return;
        }

        WeatherDef definition = _host.Simulation.Content.Weathers[weatherHandle];
        ApplyWeatherName(definition.Name);
        _weatherIcon.SetWeather(definition.Id);
        if (_weatherPanel.IsOpen)
        {
            _weatherPanel.Refresh();
        }
    }

    /// <summary>
    /// fontcheck 用：只改顶栏单行天气显示，不读世界、不改模拟状态、不动天气图标。
    /// 结束后可调 <see cref="RefreshWeather"/> 从当前模拟恢复现场。
    /// </summary>
    public void PreviewWeatherName(string name)
    {
        ApplyWeatherName(name);
    }

    /// <summary>从当前模拟重读天气并恢复顶栏文案/图标；不预测天气、不改状态。</summary>
    public void RefreshWeather()
    {
        if (_host is not null
            && _host.Simulation.World.TryFirst<WeatherState>(out EntityId weather))
        {
            SetWeather(_host.Simulation.World.Get<WeatherState>(weather).WeatherHandle);
            return;
        }

        ApplyWeatherName(null);
        _weatherIcon.SetWeather("unknown");
        if (_weatherPanel.IsOpen)
        {
            _weatherPanel.Refresh();
        }
    }

    /// <summary>顶栏天气单行只显示首字；完整名始终进 Tooltip，WeatherPanel 不受影响。</summary>
    private void ApplyWeatherName(string? name)
    {
        _weatherLabel.Text = "天气 " + TopBarText.WeatherInline(name);
        _weatherBox.TooltipText = TopBarText.WeatherTooltip(name);
    }

    public void SetSpeed(int speed)
    {
        _speed = speed;
        _speedButton.Text = "速度 " + speed + "×";
    }

    public void SetPaused(bool paused)
    {
        _pauseButton.Text = paused ? "继续" : "暂停";
        _speedButton.Disabled = paused;
        _pauseOverlay.Visible = paused;
    }
}
