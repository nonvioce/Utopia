using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的减少动效开关：只发偏好信号，落盘与全局门控由 Main/AudioService 收口。</summary>
public partial class Hud
{
    [Signal]
    public delegate void MotionPreferenceChangedEventHandler(bool reduced);

    private Button _motionToggle = null!;

    public bool ReducedMotionEnabled => _motionToggle is not null && _motionToggle.ButtonPressed;

    public string MotionText => _motionToggle?.Text ?? string.Empty;

    /// <summary>_Ready 期间取节点并接 Toggled；初始值由 Main 用 BindMotion 回填。</summary>
    private void ReadyMotion()
    {
        _motionToggle = GetNode<Button>(
            "SystemOverlay/SystemPanel/SystemVBox/MotionToggle");
        _motionToggle.Toggled += OnMotionToggled;
        UiStyles.ApplyButtonStyle(_motionToggle);
        ApplyMotionText(false);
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
}
