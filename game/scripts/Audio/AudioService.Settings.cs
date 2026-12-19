using System;
using System.IO;
using System.Text;
using System.Text.Json;
using Funfun.Game.Assets;
using Godot;

namespace Funfun.Game.Audio;

/// <summary>
/// 表现层音频服务：三条 AudioServer 总线、短音效、昼夜 BGM（1s 交叉淡入淡出）、
/// 雨天环境音、静音开关与 settings.json 持久化。
/// 只做「把线性音量换算成总线 dB」与播放/淡入淡出/落盘，不读写任何游戏状态。
/// </summary>
public partial class AudioService : Node
{

    /// <summary>减少动效只落盘一个布尔值；不发声音、不重播动画。</summary>
    public void SetReducedMotion(bool reduced)
    {
        if (_settings.ReducedMotion == reduced)
        {
            return;
        }

        _settings.ReducedMotion = reduced;
        ScheduleSave();
    }

    /// <summary>屏幕震动开关只落盘布尔值；震动门控仍由 UiMotion 统一判断。</summary>
    public void SetScreenShake(bool enabled)
    {
        if (_settings.ScreenShake == enabled)
        {
            return;
        }

        _settings.ScreenShake = enabled;
        ScheduleSave();
    }

    /// <summary>
    /// 完成或跳过引导后置真，同时把分步进度归 0（完成/跳过不再续看）；
    /// 与音量/动效共用 settings.json 落盘。置 false 不动分步进度。
    /// </summary>
    public void SetOnboardingDone(bool done)
    {
        bool doneChanged = _settings.OnboardingDone != done;
        bool stepReset = done && _settings.OnboardingStep != DefaultOnboardingStep;
        if (!doneChanged && !stepReset)
        {
            return;
        }

        _settings.OnboardingDone = done;
        if (done)
        {
            _settings.OnboardingStep = DefaultOnboardingStep;
        }

        ScheduleSave();
    }

    /// <summary>引导断点续看进度落盘（clamp 到 0..2）；值未变不写盘，走既有防抖。</summary>
    public void SetOnboardingStep(int step)
    {
        int clamped = Math.Clamp(step, 0, MaxOnboardingStep);
        if (_settings.OnboardingStep == clamped)
        {
            return;
        }

        _settings.OnboardingStep = clamped;
        ScheduleSave();
    }

    /// <summary>立即落盘并停掉防抖计时器；smoke 与退出兜底共用。</summary>
    public void FlushSave()
    {
        _saveTimer.Stop();
        SaveToDisk();
    }

    /// <summary>重新读 settings.json 并应用到总线；文件缺失/损坏时回落默认值。</summary>
    public void ReloadSettings()
    {
        _saveTimer.Stop();
        LoadSettings();
    }

    /// <summary>smoke 用：只读文件，不改变当前总线状态。</summary>
    public bool TryReadSavedVolumes(out float master, out float sfx, out float music)
    {
        master = DefaultMaster;
        sfx = DefaultSfx;
        music = DefaultMusic;
        SettingsData? data = ReadSettingsFile();
        if (data is null)
        {
            return false;
        }

        master = data.Master;
        sfx = data.Sfx;
        music = data.Music;
        return true;
    }

    /// <summary>smoke 用：只读文件里的 reducedMotion，不改变当前设置。</summary>
    public bool TryReadSavedReducedMotion(out bool reduced)
    {
        reduced = DefaultReducedMotion;
        SettingsData? data = ReadSettingsFile();
        if (data is null)
        {
            return false;
        }

        reduced = data.ReducedMotion;
        return true;
    }

    /// <summary>smoke 用：只读文件里的 onboardingDone，不改变当前设置。</summary>
    public bool TryReadSavedOnboardingDone(out bool done)
    {
        done = DefaultOnboardingDone;
        SettingsData? data = ReadSettingsFile();
        if (data is null)
        {
            return false;
        }

        done = data.OnboardingDone;
        return true;
    }

    /// <summary>smoke 用：只读文件里的引导分步进度；缺字段/坏文件回落 0，不改当前设置。</summary>
    public bool TryReadSavedOnboardingStep(out int step)
    {
        step = DefaultOnboardingStep;
        SettingsData? data = ReadSettingsFile();
        if (data is null)
        {
            return false;
        }

        step = Math.Clamp(data.OnboardingStep, 0, MaxOnboardingStep);
        return true;
    }

    /// <summary>smoke 用：只读文件里的静音开关，不改变当前设置。</summary>
    public bool TryReadSavedMuted(out bool muted)
    {
        muted = DefaultMuted;
        SettingsData? data = ReadSettingsFile();
        if (data is null)
        {
            return false;
        }

        muted = data.Muted;
        return true;
    }

    /// <summary>smoke 用：只读文件里的屏幕震动开关，不改变当前设置。</summary>
    public bool TryReadSavedScreenShake(out bool enabled)
    {
        enabled = DefaultScreenShake;
        SettingsData? data = ReadSettingsFile();
        if (data is null)
        {
            return false;
        }

        enabled = data.ScreenShake;
        return true;
    }

    private void LoadSettings()
    {
        SettingsData? data = ReadSettingsFile();
        _settings.Version = SchemaVersion;
        _settings.Master = data?.Master ?? DefaultMaster;
        _settings.Sfx = data?.Sfx ?? DefaultSfx;
        _settings.Music = data?.Music ?? DefaultMusic;
        _settings.ReducedMotion = data?.ReducedMotion ?? DefaultReducedMotion;
        _settings.OnboardingDone = data?.OnboardingDone ?? DefaultOnboardingDone;
        // v5 旧文件缺 onboardingStep 时按默认 0 处理（v5 <= v6 照常接受，不丢数据）。
        _settings.OnboardingStep = Math.Clamp(
            data?.OnboardingStep ?? DefaultOnboardingStep,
            0,
            MaxOnboardingStep);
        _settings.Muted = data?.Muted ?? DefaultMuted;
        _settings.ScreenShake = data?.ScreenShake ?? DefaultScreenShake;

        ApplyBus(MasterBus, _settings.Master);
        ApplyBus(SfxBus, _settings.Sfx);
        ApplyBus(MusicBus, _settings.Music);
        ApplyMute();
        RefreshDynamicAudio();
    }

    private SettingsData? ReadSettingsFile()
    {
        string path = SettingsFilePath;
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            SettingsData? data = JsonSerializer.Deserialize<SettingsData>(
                File.ReadAllText(path, Encoding.UTF8),
                _json);
            if (data is null || data.Version <= 0 || data.Version > SchemaVersion)
            {
                return null;
            }

            data.Master = Mathf.Clamp(data.Master, 0f, 1f);
            data.Sfx = Mathf.Clamp(data.Sfx, 0f, 1f);
            data.Music = Mathf.Clamp(data.Music, 0f, 1f);
            return data;
        }
        catch (Exception exception)
        {
            GD.PushWarning("[Funfun] settings.json 读取失败，使用默认音量：" + exception.Message);
            return null;
        }
    }

    private void ScheduleSave()
    {
        _saveTimer.Start();
    }

    private void SaveToDisk()
    {
        try
        {
            string path = SettingsFilePath;
            string? directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(_settings, _json), Utf8NoBom);
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception exception)
        {
            // 音量是体验项，写失败不能打断游戏；下一次滑条变化会再试。
            GD.PushWarning("[Funfun] settings.json 写入失败：" + exception.Message);
        }
    }
}
