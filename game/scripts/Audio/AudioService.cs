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
    public const string MasterBus = "Master";
    public const string SfxBus = "SFX";
    public const string MusicBus = "Music";

    public const string BgmDayKey = "day";
    public const string BgmNightKey = "night";

    /// <summary>昼夜切换 BGM 的交叉淡入淡出时长（秒）。</summary>
    public const float CrossfadeSeconds = 1f;

    /// <summary>Godot 的实用静音底；线性 0 直接落到这里，避免 -inf 写进总线。</summary>
    public const float SilentDb = -80f;

    public const string SettingsPath = "user://settings.json";

    public const int SchemaVersion = 5;
    public const float DefaultMaster = 0.8f;
    public const float DefaultSfx = 0.8f;
    public const float DefaultMusic = 0.5f;
    public const bool DefaultReducedMotion = false;
    public const bool DefaultOnboardingDone = false;
    public const bool DefaultMuted = false;
    public const bool DefaultScreenShake = true;

    private const string ClickHookMeta = "funfun_sfx_click";
    private const float SilentLinear = 0.0001f;

    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    /// <summary>BGM 显示名变化（白昼/夜晚）只发这一个信号，由 Main 转给 HUD。</summary>
    [Signal]
    public delegate void BgmChangedEventHandler(string name);

    private readonly JsonSerializerOptions _json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    private readonly SettingsData _settings = new();
    private AudioStreamPlayer _click = null!;
    private AudioStreamPlayer _harvest = null!;
    private AudioStreamPlayer _coin = null!;
    private AudioStreamPlayer _fail = null!;
    private AudioStreamPlayer _confirm = null!;
    private AudioStreamPlayer _bgmA = null!;
    private AudioStreamPlayer _bgmB = null!;
    private AudioStreamPlayer _rain = null!;
    private Godot.Timer _saveTimer = null!;
    private Node? _uiRoot;

    private AudioStreamPlayer? _currentBgm;
    private AudioStreamPlayer? _fadingOutBgm;
    private string _activeBgmKey = string.Empty;
    private string _crossfadeFromKey = string.Empty;
    private string _crossfadeToKey = string.Empty;
    private float _crossfadeElapsed;
    private bool _crossfadeActive;
    private bool _isNight;
    private bool _isRainy;
    private bool _atmosphereSet;

    public float MasterVolume => _settings.Master;

    public float SfxVolume => _settings.Sfx;

    public float MusicVolume => _settings.Music;

    /// <summary>静音开关；与音量共用 settings.json，不进入模拟存档。</summary>
    public bool Muted => _settings.Muted;

    /// <summary>减少动效开关；与音量共用 settings.json，不进入模拟存档。</summary>
    public bool ReducedMotion => _settings.ReducedMotion;

    /// <summary>新手引导是否已完成/跳过；只存在 settings.json，不进入模拟存档。</summary>
    public bool OnboardingDone => _settings.OnboardingDone;

    /// <summary>屏幕震动开关；与减少动效独立，默认开。</summary>
    public bool ScreenShakeEnabled => _settings.ScreenShake;

    /// <summary>落盘路径的绝对形式；smoke 直接读这个文件验证往返。</summary>
    public string SettingsFilePath => ProjectSettings.GlobalizePath(SettingsPath);

    /// <summary>当前昼夜对应的目标 BGM key（不依赖是否已加载/静音）。</summary>
    public string CurrentBgmKey => _isNight ? BgmNightKey : BgmDayKey;

    /// <summary>设置面板显示的当前 BGM 名。</summary>
    public string CurrentBgmName =>
        _isNight ? ResourceCatalog.BgmNightDisplayName : ResourceCatalog.BgmDayDisplayName;

    /// <summary>实际正在播放/交叉目标 BGM 的 key；不可听时为空。</summary>
    public string ActiveBgmKey => _activeBgmKey;

    public bool Crossfading => _crossfadeActive;

    public float CrossfadeProgress =>
        _crossfadeActive ? Mathf.Clamp(_crossfadeElapsed / CrossfadeSeconds, 0f, 1f) : 1f;

    public string CrossfadeFromKey => _crossfadeFromKey;

    public string CrossfadeToKey => _crossfadeToKey;

    public float CurrentBgmGainDb => _currentBgm is null ? SilentDb : _currentBgm.VolumeDb;

    public float FadingOutBgmGainDb => _fadingOutBgm is null ? SilentDb : _fadingOutBgm.VolumeDb;

    public int LoadedBgmPlayers =>
        (_bgmA.Stream is not null ? 1 : 0) + (_bgmB.Stream is not null ? 1 : 0);

    public bool BgmLoaded => _bgmA.Stream is not null || _bgmB.Stream is not null;

    public bool BgmPlaying => _bgmA.Playing || _bgmB.Playing;

    public bool RainLoaded => _rain.Stream is not null;

    public bool RainPlaying => _rain.Playing;

    public bool BgmOnMusicBus => _bgmA.Bus == MusicBus && _bgmB.Bus == MusicBus;

    public bool RainOnSfxBus => _rain.Bus == SfxBus;

    /// <summary>已加载的 BGM 流必须是 Forward 循环。</summary>
    public bool LoadedBgmStreamsLooping
    {
        get
        {
            bool any = false;
            if (_bgmA.Stream is not null)
            {
                any = true;
                if (!IsLooping(_bgmA.Stream))
                {
                    return false;
                }
            }

            if (_bgmB.Stream is not null)
            {
                any = true;
                if (!IsLooping(_bgmB.Stream))
                {
                    return false;
                }
            }

            return any;
        }
    }

    public bool RainStreamLooping => IsLooping(_rain.Stream);

    public bool HasSoundStreams =>
        _click.Stream is not null
        && _harvest.Stream is not null
        && _coin.Stream is not null
        && _fail.Stream is not null
        && _confirm.Stream is not null;

    public bool SfxPlayersOnBus =>
        _click.Bus == SfxBus
        && _harvest.Bus == SfxBus
        && _coin.Bus == SfxBus
        && _fail.Bus == SfxBus
        && _confirm.Bus == SfxBus;

    /// <summary>smoke/fontcheck 用：确认音已挂流并落在 SFX 总线。</summary>
    public bool ConfirmReady => _confirm.Stream is not null && _confirm.Bus == SfxBus;

    public override void _Ready()
    {
        EnsureBus(MasterBus);
        EnsureBus(SfxBus);
        EnsureBus(MusicBus);

        _click = GetNode<AudioStreamPlayer>("Click");
        _harvest = GetNode<AudioStreamPlayer>("Harvest");
        _coin = GetNode<AudioStreamPlayer>("Coin");
        _fail = GetNode<AudioStreamPlayer>("Fail");
        _confirm = GetNode<AudioStreamPlayer>("Confirm");
        _bgmA = GetNode<AudioStreamPlayer>("BgmA");
        _bgmB = GetNode<AudioStreamPlayer>("BgmB");
        _rain = GetNode<AudioStreamPlayer>("Rain");

        _click.Stream = ResourceCatalog.Instance.ClickSound;
        _harvest.Stream = ResourceCatalog.Instance.HarvestSound;
        _coin.Stream = ResourceCatalog.Instance.CoinSound;
        _fail.Stream = ResourceCatalog.Instance.FailSound;
        _confirm.Stream = ResourceCatalog.Instance.CoinSound;

        _saveTimer = GetNode<Godot.Timer>("SaveTimer");
        _saveTimer.Timeout += SaveToDisk;
        LoadSettings();
    }

    public override void _Process(double delta)
    {
        if (_crossfadeActive)
        {
            AdvanceCrossfade((float)delta);
        }
    }

    public override void _ExitTree()
    {
        // 退出时还有音效/音乐在播会留下 AudioStreamPlayback 实例；先停掉再释放。
        StopAll();

        // 滑条刚动完就退出时，防抖计时器可能还没到点；这里补最后一次落盘。
        if (_saveTimer is not null && _saveTimer.TimeLeft > 0d)
        {
            SaveToDisk();
        }
    }

    /// <summary>smoke / 场景切换用：立即停掉全部播放器，不改变音量/静音设置。</summary>
    public void StopAll()
    {
        if (_click is null)
        {
            return;
        }

        _click.Stop();
        _harvest.Stop();
        _coin.Stop();
        _fail.Stop();
        _confirm.Stop();
        _bgmA.Stop();
        _bgmB.Stop();
        _rain.Stop();
        _currentBgm = null;
        _fadingOutBgm = null;
        _crossfadeActive = false;
        _activeBgmKey = string.Empty;
    }

    /// <summary>把 HUD 节点树里已有的 BaseButton 和后续动态加入的按钮都挂上点击音。</summary>
    public void AttachUi(Node root)
    {
        _uiRoot = root;
        HookButtons(root);
        GetTree().NodeAdded += OnNodeAdded;
    }

    /// <summary>线性音量 0–1；Hud 滑条只发线性值，换算只在本服务里做。</summary>
    public void SetVolume(string bus, float linear)
    {
        float value = Mathf.Clamp(linear, 0f, 1f);
        switch (bus)
        {
            case MasterBus:
                _settings.Master = value;
                break;
            case SfxBus:
                _settings.Sfx = value;
                break;
            case MusicBus:
                _settings.Music = value;
                break;
            default:
                return;
        }

        ApplyBus(bus, value);
        RefreshDynamicAudio();
        ScheduleSave();
    }

    /// <summary>静音开关：总线静音 + 释放 BGM/雨声流；取消后按当前昼夜/天气恢复。</summary>
    public void SetMuted(bool muted)
    {
        if (_settings.Muted == muted)
        {
            return;
        }

        _settings.Muted = muted;
        ApplyMute();
        RefreshDynamicAudio();
        ScheduleSave();
    }

    /// <summary>
    /// 由 Main 在绑定/读档/WorldTint 状态变化时调用；只决定 BGM 曲目与雨声开关，
    /// 不读取模拟状态，不重算任何规则。
    /// </summary>
    public void SetAtmosphere(bool isNight, bool isRainy)
    {
        bool changed = !_atmosphereSet || isNight != _isNight;
        _atmosphereSet = true;
        _isNight = isNight;
        _isRainy = isRainy;
        if (changed)
        {
            EmitSignal(SignalName.BgmChanged, CurrentBgmName);
        }

        RefreshDynamicAudio();
    }

    /// <summary>smoke/运行时共用：推进交叉淡入淡出；正常帧由 _Process 驱动。</summary>
    public void AdvanceCrossfade(float delta)
    {
        if (!_crossfadeActive)
        {
            return;
        }

        if (delta > 0f)
        {
            _crossfadeElapsed = Mathf.Min(_crossfadeElapsed + delta, CrossfadeSeconds);
        }

        float t = Mathf.Clamp(_crossfadeElapsed / CrossfadeSeconds, 0f, 1f);
        if (_currentBgm is not null)
        {
            _currentBgm.VolumeDb = VolumeToBusDb(t);
        }

        if (_fadingOutBgm is not null)
        {
            _fadingOutBgm.VolumeDb = VolumeToBusDb(1f - t);
        }

        if (t >= 1f)
        {
            CompleteCrossfade();
        }
    }

    /// <summary>线性 0–1 到总线 dB：0 落到 -80 dB 静音底，不做额外 mute 状态。</summary>
    public static float VolumeToBusDb(float linear)
    {
        float value = Mathf.Clamp(linear, 0f, 1f);
        return value <= SilentLinear ? SilentDb : Mathf.LinearToDb(value);
    }

    public void PlayClick() => Play(_click);

    public void PlayHarvest() => Play(_harvest);

    public void PlayCoin() => Play(_coin);

    public void PlayFailure() => Play(_fail);

    /// <summary>确认音：手动保存/读取/删除等成功动作；与长音效共用 SFX 总线。</summary>
    public void PlayConfirm() => Play(_confirm);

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

    /// <summary>完成或跳过引导后置真；与音量/动效共用 settings.json 落盘。</summary>
    public void SetOnboardingDone(bool done)
    {
        if (_settings.OnboardingDone == done)
        {
            return;
        }

        _settings.OnboardingDone = done;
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

    private sealed class SettingsData
    {
        public int Version { get; set; } = SchemaVersion;

        public float Master { get; set; } = DefaultMaster;

        public float Sfx { get; set; } = DefaultSfx;

        public float Music { get; set; } = DefaultMusic;

        public bool ReducedMotion { get; set; } = DefaultReducedMotion;

        public bool OnboardingDone { get; set; } = DefaultOnboardingDone;

        public bool Muted { get; set; } = DefaultMuted;

        public bool ScreenShake { get; set; } = DefaultScreenShake;
    }
}
