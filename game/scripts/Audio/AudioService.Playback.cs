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

    private void RefreshDynamicAudio()
    {
        if (!_atmosphereSet || _bgmA is null || _rain is null)
        {
            return;
        }

        RefreshBgm();
        RefreshRain();
    }

    private void RefreshBgm()
    {
        if (!CanPlayMusic)
        {
            StopAndReleaseBgm();
            return;
        }

        string desired = _isNight ? BgmNightKey : BgmDayKey;
        if (_crossfadeActive)
        {
            if (_crossfadeToKey == desired)
            {
                return;
            }

            // 交叉过程中切回另一首：先收掉正在淡出的播放器，再从当前曲目向新目标交叉。
            ReleaseFadingOutBgm();
            _crossfadeActive = false;
            if (_currentBgm is null || _currentBgm.Stream is null || !_currentBgm.Playing)
            {
                StartBgmImmediate(desired);
                return;
            }

            StartCrossfade(desired);
            return;
        }

        if (_activeBgmKey == desired
            && _currentBgm is not null
            && _currentBgm.Stream is not null
            && _currentBgm.Playing)
        {
            return;
        }

        if (_currentBgm is not null
            && _currentBgm.Stream is not null
            && _currentBgm.Playing
            && _activeBgmKey.Length > 0)
        {
            StartCrossfade(desired);
            return;
        }

        StartBgmImmediate(desired);
    }

    private void RefreshRain()
    {
        if (!CanPlayAmbient || !_isRainy)
        {
            StopAndReleaseRain();
            return;
        }

        if (_rain.Stream is not null && _rain.Playing)
        {
            return;
        }

        AudioStream? stream = ResourceCatalog.Instance.RainSound;
        if (stream is null)
        {
            return;
        }

        _rain.Stream = stream;
        _rain.VolumeDb = 0f;
        _rain.Play();
    }

    private void StartBgmImmediate(string key)
    {
        StopAndReleaseBgm();
        AudioStream? stream = LoadBgmStream(key);
        if (stream is null)
        {
            return;
        }

        _bgmA.VolumeDb = 0f;
        _bgmA.Stream = stream;
        _bgmA.Play();
        _currentBgm = _bgmA;
        _activeBgmKey = key;
        _crossfadeFromKey = key;
        _crossfadeToKey = key;
        _crossfadeElapsed = CrossfadeSeconds;
        _crossfadeActive = false;
    }

    private void StartCrossfade(string key)
    {
        AudioStream? stream = LoadBgmStream(key);
        if (stream is null || _currentBgm is null || _currentBgm.Stream is null)
        {
            StartBgmImmediate(key);
            return;
        }

        AudioStreamPlayer old = _currentBgm;
        AudioStreamPlayer target = old == _bgmA ? _bgmB : _bgmA;
        target.Stop();
        target.VolumeDb = SilentDb;
        target.Stream = stream;
        target.Play();
        old.VolumeDb = 0f;
        _fadingOutBgm = old;
        _currentBgm = target;
        _crossfadeFromKey = _activeBgmKey;
        _crossfadeToKey = key;
        _activeBgmKey = key;
        _crossfadeElapsed = 0f;
        _crossfadeActive = true;
    }

    private void CompleteCrossfade()
    {
        ReleaseFadingOutBgm();
        if (_currentBgm is not null)
        {
            _currentBgm.VolumeDb = 0f;
        }

        _crossfadeActive = false;
        _crossfadeElapsed = CrossfadeSeconds;
    }

    private void ReleaseFadingOutBgm()
    {
        if (_fadingOutBgm is null)
        {
            return;
        }

        string oldKey = _crossfadeFromKey;
        _fadingOutBgm.Stop();
        _fadingOutBgm.Stream = null;
        _fadingOutBgm.VolumeDb = 0f;
        _fadingOutBgm = null;
        if (oldKey == _activeBgmKey)
        {
            return;
        }

        if (oldKey == BgmDayKey)
        {
            ResourceCatalog.Instance.ReleaseBgmDay();
        }
        else if (oldKey == BgmNightKey)
        {
            ResourceCatalog.Instance.ReleaseBgmNight();
        }
    }

    private void StopAndReleaseBgm()
    {
        _bgmA.Stop();
        _bgmA.Stream = null;
        _bgmA.VolumeDb = 0f;
        _bgmB.Stop();
        _bgmB.Stream = null;
        _bgmB.VolumeDb = 0f;
        _currentBgm = null;
        _fadingOutBgm = null;
        _crossfadeActive = false;
        _activeBgmKey = string.Empty;
        _crossfadeFromKey = string.Empty;
        _crossfadeToKey = string.Empty;
        _crossfadeElapsed = 0f;
        ResourceCatalog.Instance.ReleaseBgm();
    }

    private void StopAndReleaseRain()
    {
        _rain.Stop();
        _rain.Stream = null;
        _rain.VolumeDb = 0f;
        ResourceCatalog.Instance.ReleaseRain();
    }

    private bool CanPlayMusic =>
        !_settings.Muted
        && _settings.Master > SilentLinear
        && _settings.Music > SilentLinear;

    private bool CanPlayAmbient =>
        !_settings.Muted
        && _settings.Master > SilentLinear
        && _settings.Sfx > SilentLinear;

    private static AudioStream? LoadBgmStream(string key) => key switch
    {
        BgmDayKey => ResourceCatalog.Instance.BgmDaySound,
        BgmNightKey => ResourceCatalog.Instance.BgmNightSound,
        _ => null,
    };

    private static bool IsLooping(AudioStream? stream) =>
        stream is AudioStreamWav wav && wav.LoopMode == AudioStreamWav.LoopModeEnum.Forward;

    private static void ApplyMuteToMaster(bool muted)
    {
        int index = AudioServer.GetBusIndex(MasterBus);
        if (index >= 0)
        {
            AudioServer.SetBusMute(index, muted);
        }
    }

    private void ApplyMute() => ApplyMuteToMaster(_settings.Muted);

    private static void ApplyBus(string bus, float linear)
    {
        int index = AudioServer.GetBusIndex(bus);
        if (index < 0)
        {
            return;
        }

        AudioServer.SetBusVolumeDb(index, VolumeToBusDb(linear));
    }

    private static void EnsureBus(string name)
    {
        if (AudioServer.GetBusIndex(name) >= 0)
        {
            return;
        }

        AudioServer.AddBus();
        int index = AudioServer.BusCount - 1;
        AudioServer.SetBusName(index, name);
        if (name != MasterBus)
        {
            AudioServer.SetBusSend(index, MasterBus);
        }
    }

    private void HookButtons(Node node)
    {
        HookButton(node as BaseButton);
        foreach (Node child in node.GetChildren())
        {
            HookButtons(child);
        }
    }

    private void OnNodeAdded(Node node)
    {
        if (_uiRoot is not null && node is BaseButton button && _uiRoot.IsAncestorOf(button))
        {
            HookButton(button);
        }
    }

    private void HookButton(BaseButton? button)
    {
        if (button is null || button.HasMeta(ClickHookMeta))
        {
            return;
        }

        button.SetMeta(ClickHookMeta, true);
        button.Pressed += PlayClick;
    }

    private static void Play(AudioStreamPlayer player)
    {
        if (player.Stream is not null)
        {
            player.Play();
        }
    }
}
