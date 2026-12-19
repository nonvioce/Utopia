using System.Collections.Generic;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 底栏「播种 / 浇水 / 收获」的快捷手势层：只识别长按与点击，发出意图信号；
/// 连续队列与命令执行全部由 Main 负责，这里不读世界规则、不执行任何命令。
/// </summary>
public partial class Hud
{
    /// <summary>按住多久算长按：达到后立即请求对同状态地块串行执行。</summary>
    public const float HoldTriggerSeconds = 0.45f;

    /// <summary>长按蓄力分格数：0.45s 分 4 格，25%/50%/75% 各响一声，100% 由触发音负责。</summary>
    public const int PlotActionHoldTickSteps = 4;

    [Signal]
    public delegate void PlotActionChainRequestedEventHandler(string action);

    [Signal]
    public delegate void PlotActionContinuationCancelledEventHandler();

    /// <summary>长按蓄力跨过 25%/50%/75% 格时发一次节拍信号（每次推进至多一次）。</summary>
    [Signal]
    public delegate void PlotActionHoldTickEventHandler();

    private readonly Dictionary<string, Button> _plotActionButtons = new();
    private readonly Dictionary<string, ProgressBar> _holdProgress = new();
    private string _pressAction = string.Empty;
    private float _pressElapsed;
    private bool _pressLongFired;
    private int _holdTickStep;
    private string _suppressClickAction = string.Empty;
    private string _continuationAction = string.Empty;
    private int _continuationRemaining;

    /// <summary>连续队列是否处于已武装状态（仅用于按钮保持可按与测试读数）。</summary>
    public bool PlotActionContinuationActive =>
        _continuationAction.Length > 0 && _continuationRemaining > 0;

    public string PlotActionContinuationAction => _continuationAction;

    public int PlotActionContinuationRemaining => _continuationRemaining;

    public bool PlotActionButtonEnabled(string action) =>
        _plotActionButtons.TryGetValue(action, out Button? button) && button is not null && !button.Disabled;

    private void ReadyPlotActions()
    {
        HookPlotAction("plant", _plantButton);
        HookPlotAction("water", _waterButton);
        HookPlotAction("harvest", _harvestButton);
    }

    private void HookPlotAction(string action, Button button)
    {
        _plotActionButtons[action] = button;
        ProgressBar holdProgress = button.GetNode<ProgressBar>("HoldProgress");
        UiStyles.ApplyHoldProgressStyle(holdProgress);
        holdProgress.Visible = false;
        holdProgress.Value = 0.0;
        _holdProgress[action] = holdProgress;
        button.Pressed += () => OnPlotActionPressed(action);
        button.ButtonDown += () => OnPlotActionDown(action);
        button.ButtonUp += () => OnPlotActionUp(action);
    }

    private void HideHoldProgress()
    {
        foreach (KeyValuePair<string, ProgressBar> pair in _holdProgress)
        {
            if (pair.Value is null)
            {
                continue;
            }

            pair.Value.Visible = false;
            pair.Value.Value = 0.0;
        }
    }

    private void OnPlotActionDown(string action)
    {
        HideHoldProgress();
        if (_holdProgress.TryGetValue(action, out ProgressBar? holdBar) && holdBar is not null)
        {
            holdBar.Value = 0.0;
            holdBar.Visible = true;
        }

        _pressAction = action;
        _pressElapsed = 0f;
        _pressLongFired = false;
        _holdTickStep = 0;
        _suppressClickAction = string.Empty;
    }

    private void OnPlotActionUp(string action)
    {
        if (_pressAction == action)
        {
            _pressAction = string.Empty;
            _pressElapsed = 0f;
        }

        HideHoldProgress();
    }

    private void OnPlotActionPressed(string action)
    {
        if (_suppressClickAction == action)
        {
            _suppressClickAction = string.Empty;
            return;
        }

        EmitSignal(SignalName.ActionRequested, action);
    }

    /// <summary>每帧推进长按计时；按住达到阈值时只触发一次连续操作。</summary>
    public void AdvancePlotActionGesture(float delta)
    {
        if (delta <= 0f || _pressAction.Length == 0 || _pressLongFired)
        {
            return;
        }

        _pressElapsed += delta;
        if (_holdProgress.TryGetValue(_pressAction, out ProgressBar? holdBar) && holdBar is not null)
        {
            holdBar.Value = Mathf.Clamp(_pressElapsed / HoldTriggerSeconds, 0.0, 1.0);
        }

        int step = Mathf.Clamp(
            (int)Mathf.Floor(_pressElapsed / HoldTriggerSeconds * PlotActionHoldTickSteps),
            0,
            PlotActionHoldTickSteps);
        if (step > _holdTickStep)
        {
            _holdTickStep = step;
            if (step < PlotActionHoldTickSteps)
            {
                EmitSignal(SignalName.PlotActionHoldTick);
            }
        }

        if (_pressElapsed < HoldTriggerSeconds)
        {
            return;
        }

        _pressLongFired = true;
        _suppressClickAction = _pressAction;
        EmitSignal(SignalName.PlotActionChainRequested, _pressAction);
    }

    /// <summary>Main 在单击成功后武装剩余队列；期间该操作按钮保持可按以接受连点/长按。</summary>
    public void SetPlotActionContinuation(string action, int remaining)
    {
        _continuationAction = remaining > 0 ? action : string.Empty;
        _continuationRemaining = Mathf.Max(0, remaining);
        UpdateButtons();
    }

    public void ClearPlotActionContinuation()
    {
        if (_continuationAction.Length == 0 && _continuationRemaining == 0)
        {
            return;
        }

        _continuationAction = string.Empty;
        _continuationRemaining = 0;
        UpdateButtons();
    }

    private bool ContinuationAllows(string action) =>
        _continuationAction == action && _continuationRemaining > 0;

    private void CancelPlotActionContinuation()
    {
        if (_continuationAction.Length == 0 && _continuationRemaining == 0)
        {
            return;
        }

        _continuationAction = string.Empty;
        _continuationRemaining = 0;
        EmitSignal(SignalName.PlotActionContinuationCancelled);
    }

    /// <summary>刷新底栏按钮可用性（Main 清除连续队列后调用）。</summary>
    public void RefreshActionButtons() => UpdateButtons();

    /// <summary>smoke/演示用：走与真实点击相同的 Pressed 链路；按钮禁用时返回 false。</summary>
    public bool PressPlotAction(string action)
    {
        if (!_plotActionButtons.TryGetValue(action, out Button? button)
            || button is null
            || button.Disabled)
        {
            return false;
        }

        OnPlotActionDown(action);
        button.EmitSignal(BaseButton.SignalName.Pressed);
        OnPlotActionUp(action);
        return true;
    }

    /// <summary>smoke 用：模拟按下某个操作按钮（开始长按计时）。</summary>
    public bool BeginPlotActionHold(string action)
    {
        if (!_plotActionButtons.TryGetValue(action, out Button? button)
            || button is null
            || button.Disabled)
        {
            return false;
        }

        OnPlotActionDown(action);
        return true;
    }

    /// <summary>smoke 用：固定步推进长按计时，不依赖引擎帧率。</summary>
    public void AdvancePlotActionHold(float delta) => AdvancePlotActionGesture(delta);

    /// <summary>smoke 用：模拟松开按钮；真实长按后的 Pressed 由 _suppressClickAction 吞掉。</summary>
    public void EndPlotActionHold(string action) => OnPlotActionUp(action);

    /// <summary>smoke 用：走真实 Pressed 信号，验证长按抬手后不会补发一次单块操作。</summary>
    public void EmitPlotActionPressedForSmoke(string action)
    {
        if (_plotActionButtons.TryGetValue(action, out Button? button) && button is not null)
        {
            button.EmitSignal(BaseButton.SignalName.Pressed);
        }
    }

    /// <summary>三条按住进度条节点数（smoke/fontcheck 只读探针）。</summary>
    public int PlotActionHoldProgressCount => _holdProgress.Count;

    public bool PlotActionHoldProgressVisible(string action) =>
        _holdProgress.TryGetValue(action, out ProgressBar? bar) && bar is not null && bar.Visible;

    public double PlotActionHoldProgressValue(string action) =>
        _holdProgress.TryGetValue(action, out ProgressBar? bar) && bar is not null ? bar.Value : 0.0;

    /// <summary>当前长按已跨过的蓄力格号（0..4）；smoke/fontcheck 只读探针。</summary>
    public int PlotActionHoldTickStep => _holdTickStep;

    /// <summary>
    /// 演示/自测预制定格：只把该按钮进度条置可见并写值，不开始长按、不发信号、不执行命令。
    /// </summary>
    public void ShowPlotActionHoldPreview(string action, float progress)
    {
        HideHoldProgress();
        if (_holdProgress.TryGetValue(action, out ProgressBar? bar) && bar is not null)
        {
            bar.Value = Mathf.Clamp(progress, 0.0, 1.0);
            bar.Visible = true;
        }
    }

    /// <summary>清掉本批全部进度条（归 0 隐藏）；不动 _pressAction 与连续队列状态。</summary>
    public void ClearPlotActionHoldPreview() => HideHoldProgress();
}
