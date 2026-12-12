using System;
using Funfun.Game.Audio;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的音量区：三条滑条只发线性音量意图，不直接摸 AudioServer。</summary>
public partial class Hud
{
    private const string AudioGridPath =
        "SystemOverlay/SystemPanel/SystemVBox/AudioGrid";

    [Signal]
    public delegate void AudioVolumeChangedEventHandler(string bus, float linear);

    private Label _audioTitle = null!;
    private HSlider _masterSlider = null!;
    private HSlider _sfxSlider = null!;
    private HSlider _musicSlider = null!;
    private Label _masterValue = null!;
    private Label _sfxValue = null!;
    private Label _musicValue = null!;

    /// <summary>系统面板音量滑条是否已就绪；fontcheck 用。</summary>
    public bool AudioControlsReady => _masterSlider is not null && _sfxSlider is not null;

    public float MasterVolumeValue => (float)(_masterSlider.Value / 100d);

    public float SfxVolumeValue => (float)(_sfxSlider.Value / 100d);

    public float MusicVolumeValue => (float)(_musicSlider.Value / 100d);

    public string VolumeText(string bus) => ValueLabelFor(bus)?.Text ?? string.Empty;

    /// <summary>_Ready 期间取节点并接 ValueChanged；不读存档、不调 AudioServer。</summary>
    private void ReadyAudio()
    {
        _audioTitle = GetNode<Label>(
            "SystemOverlay/SystemPanel/SystemVBox/AudioTitle");
        _masterSlider = GetNode<HSlider>(AudioGridPath + "/MasterSlider");
        _sfxSlider = GetNode<HSlider>(AudioGridPath + "/SfxSlider");
        _musicSlider = GetNode<HSlider>(AudioGridPath + "/MusicSlider");
        _masterValue = GetNode<Label>(AudioGridPath + "/MasterValue");
        _sfxValue = GetNode<Label>(AudioGridPath + "/SfxValue");
        _musicValue = GetNode<Label>(AudioGridPath + "/MusicValue");

        _masterSlider.ValueChanged += value => OnAudioSliderChanged(AudioService.MasterBus, value);
        _sfxSlider.ValueChanged += value => OnAudioSliderChanged(AudioService.SfxBus, value);
        _musicSlider.ValueChanged += value => OnAudioSliderChanged(AudioService.MusicBus, value);

        _audioTitle.AddThemeFontSizeOverride("font_size", 30);
        foreach (Label label in new[]
        {
            _audioTitle, _masterValue, _sfxValue, _musicValue,
            GetNode<Label>(AudioGridPath + "/MasterLabel"),
            GetNode<Label>(AudioGridPath + "/SfxLabel"),
            GetNode<Label>(AudioGridPath + "/MusicLabel"),
        })
        {
            label.AddThemeColorOverride("font_color", new Color(0.97f, 0.91f, 0.79f));
        }

        foreach (Label label in new[] { _masterValue, _sfxValue, _musicValue })
        {
            label.AddThemeFontSizeOverride("font_size", 24);
        }

        foreach (Label label in new[]
        {
            GetNode<Label>(AudioGridPath + "/MasterLabel"),
            GetNode<Label>(AudioGridPath + "/SfxLabel"),
            GetNode<Label>(AudioGridPath + "/MusicLabel"),
        })
        {
            label.AddThemeFontSizeOverride("font_size", 26);
        }
    }

    /// <summary>启动 / 读档后由 Main 回填服务里的音量；不回发信号。</summary>
    public void BindAudio(float master, float sfx, float music)
    {
        SetSliderNoSignal(AudioService.MasterBus, master);
        SetSliderNoSignal(AudioService.SfxBus, sfx);
        SetSliderNoSignal(AudioService.MusicBus, music);
    }

    /// <summary>smoke / 截图专用：与拖动滑条走同一条信号链路。</summary>
    public void SetAudioVolume(string bus, float linear)
    {
        HSlider? slider = SliderFor(bus);
        if (slider is null)
        {
            return;
        }

        double percent = Mathf.Clamp(linear, 0f, 1f) * 100d;
        slider.SetValueNoSignal(percent);
        UpdateVolumeLabel(bus, percent);
        EmitSignal(SignalName.AudioVolumeChanged, bus, (float)(percent / 100d));
    }

    private void OnAudioSliderChanged(string bus, double percent)
    {
        UpdateVolumeLabel(bus, percent);
        EmitSignal(SignalName.AudioVolumeChanged, bus, (float)(percent / 100d));
    }

    private void SetSliderNoSignal(string bus, float linear)
    {
        HSlider? slider = SliderFor(bus);
        if (slider is null)
        {
            return;
        }

        double percent = Mathf.Clamp(linear, 0f, 1f) * 100d;
        slider.SetValueNoSignal(percent);
        UpdateVolumeLabel(bus, percent);
    }

    private void UpdateVolumeLabel(string bus, double percent)
    {
        Label? label = ValueLabelFor(bus);
        if (label is not null)
        {
            label.Text = Mathf.RoundToInt(percent) + "%";
        }
    }

    private HSlider? SliderFor(string bus) => bus switch
    {
        AudioService.MasterBus => _masterSlider,
        AudioService.SfxBus => _sfxSlider,
        AudioService.MusicBus => _musicSlider,
        _ => null,
    };

    private Label? ValueLabelFor(string bus) => bus switch
    {
        AudioService.MasterBus => _masterValue,
        AudioService.SfxBus => _sfxValue,
        AudioService.MusicBus => _musicValue,
        _ => null,
    };
}
