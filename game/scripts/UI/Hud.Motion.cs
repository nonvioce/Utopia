using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的减少动效 / 屏幕震动开关：只发偏好信号，落盘与全局门控由 Main/AudioService 收口。</summary>
public partial class Hud
{
    [Signal]
    public delegate void MotionPreferenceChangedEventHandler(bool reduced);

    /// <summary>屏幕震动开关：只发意图，UiMotion 门控与 settings.json 由 Main/AudioService 收口。</summary>
    [Signal]
    public delegate void ScreenShakePreferenceChangedEventHandler(bool enabled);

    private Button _motionToggle = null!;
    private Button _screenShakeToggle = null!;

    public bool ReducedMotionEnabled => _motionToggle is not null && _motionToggle.ButtonPressed;

    public string MotionText => _motionToggle?.Text ?? string.Empty;

    public bool ScreenShakeToggleReady => _screenShakeToggle is not null;

    public bool ScreenShakeEnabled => _screenShakeToggle is not null && _screenShakeToggle.ButtonPressed;

    public string ScreenShakeText => _screenShakeToggle?.Text ?? string.Empty;

    /// <summary>_Ready 期间取节点并接 Toggled；初始值由 Main 用 BindMotion / BindScreenShake 回填。</summary>
    private void ReadyMotion()
    {
        _motionToggle = GetNode<Button>(
            "SystemOverlay/SystemPanel/SystemVBox/MotionToggle");
        _motionToggle.Toggled += OnMotionToggled;
        UiStyles.ApplyButtonStyle(_motionToggle);
        ApplyMotionText(false);
        _screenShakeToggle = GetNode<Button>(
            "SystemOverlay/SystemPanel/SystemVBox/ScreenShakeToggle");
        _screenShakeToggle.Toggled += OnScreenShakeToggled;
        UiStyles.ApplyButtonStyle(_screenShakeToggle);
        ApplyScreenShakeText(true);
    }

    /// <summary>启动/设置恢复后回填；不触发信号，避免启动即写文件。</summary>
    public void BindMotion(bool reduced)
    {
        if (_motionToggle is null)
        {
            return;
        }

        _motionToggle.SetPressedNoSignal(reduced);
        ApplyMotionText(reduced);
    }

    /// <summary>smoke/演示用：与点击开关走同一条信号链路。</summary>
    public void SetMotionPreference(bool reduced)
    {
        if (_motionToggle is null)
        {
            return;
        }

        _motionToggle.SetPressedNoSignal(reduced);
        ApplyMotionText(reduced);
        EmitSignal(SignalName.MotionPreferenceChanged, reduced);
    }

    private void OnMotionToggled(bool reduced)
    {
        ApplyMotionText(reduced);
        EmitSignal(SignalName.MotionPreferenceChanged, reduced);
    }

    private void ApplyMotionText(bool reduced)
    {
        _motionToggle.Text = reduced ? "减少动效：开" : "减少动效：关";
    }

    /// <summary>启动/读档/设置恢复后回填；不触发信号，避免启动即写文件。</summary>
    public void BindScreenShake(bool enabled)
    {
        if (_screenShakeToggle is null)
        {
            return;
        }

        _screenShakeToggle.SetPressedNoSignal(enabled);
        ApplyScreenShakeText(enabled);
    }

    /// <summary>smoke/演示用：与点击开关走同一条信号链路。</summary>
    public void SetScreenShakePreference(bool enabled)
    {
        if (_screenShakeToggle is null)
        {
            return;
        }

        _screenShakeToggle.SetPressedNoSignal(enabled);
        ApplyScreenShakeText(enabled);
        EmitSignal(SignalName.ScreenShakePreferenceChanged, enabled);
    }

    private void OnScreenShakeToggled(bool enabled)
    {
        ApplyScreenShakeText(enabled);
        EmitSignal(SignalName.ScreenShakePreferenceChanged, enabled);
    }

    private void ApplyScreenShakeText(bool enabled)
    {
        if (_screenShakeToggle is not null)
        {
            _screenShakeToggle.Text = enabled ? "屏幕震动：开" : "屏幕震动：关";
        }
    }
}
