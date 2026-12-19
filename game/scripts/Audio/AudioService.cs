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

    public const int SchemaVersion = 6;
    public const float DefaultMaster = 0.8f;
    public const float DefaultSfx = 0.8f;
    public const float DefaultMusic = 0.5f;
    public const bool DefaultReducedMotion = false;
    public const bool DefaultOnboardingDone = false;

    /// <summary>引导分步进度默认从第 1 步（索引 0）开始。</summary>
    public const int DefaultOnboardingStep = 0;

    /// <summary>引导进度上限（0..2，与 OnboardingText.StepCount - 1 对齐；Audio 层不引 UI 命名空间）。</summary>
    public const int MaxOnboardingStep = 2;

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
    private AudioStreamPlayer _typeTick = null!;
    private AudioStreamPlayer _holdTick = null!;
    private AudioStreamPlayer _holdDone = null!;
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
    private int _confirmPlayCount;
    private int _typeTickPlayCount;
    private int _holdTickPlayCount;
    private int _holdDonePlayCount;

    public float MasterVolume => _settings.Master;

    public float SfxVolume => _settings.Sfx;

    public float MusicVolume => _settings.Music;

    /// <summary>静音开关；与音量共用 settings.json，不进入模拟存档。</summary>
    public bool Muted => _settings.Muted;

    /// <summary>减少动效开关；与音量共用 settings.json，不进入模拟存档。</summary>
    public bool ReducedMotion => _settings.ReducedMotion;

    /// <summary>新手引导是否已完成/跳过；只存在 settings.json，不进入模拟存档。</summary>
    public bool OnboardingDone => _settings.OnboardingDone;

    /// <summary>新手引导断点续看的当前步（0..2）；只存在 settings.json，不进入模拟存档。</summary>
    public int OnboardingStep => _settings.OnboardingStep;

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

    /// <summary>确认音累计播放次数（smoke 检测引导完成是否响过一次）。</summary>
    public int ConfirmPlayCount => _confirmPlayCount;

    /// <summary>smoke/fontcheck 用：逐字节拍音已挂流并落在 SFX 总线。</summary>
    public bool TypeTickReady => _typeTick.Stream is not null && _typeTick.Bus == SfxBus;

    /// <summary>逐字节拍音播放器在 SFX 总线上（静音/音量由总线统一生效）。</summary>
    public bool TypeTickOnSfxBus => _typeTick.Bus == SfxBus;

    /// <summary>逐字节拍音累计播放次数（smoke 检测逐字节拍与收口静音）。</summary>
    public int TypeTickPlayCount => _typeTickPlayCount;

    /// <summary>smoke/fontcheck 用：底栏长按蓄力节拍已挂流并落在 SFX 总线。</summary>
    public bool HoldTickReady => _holdTick.Stream is not null && _holdTick.Bus == SfxBus;

    /// <summary>底栏长按蓄力节拍播放器在 SFX 总线上（静音/音量由总线统一生效）。</summary>
    public bool HoldTickOnSfxBus => _holdTick.Bus == SfxBus;

    /// <summary>底栏长按蓄力节拍累计播放次数（smoke 检测分格发拍与松手静音）。</summary>
    public int HoldTickPlayCount => _holdTickPlayCount;

    /// <summary>smoke/fontcheck 用：底栏长按触发确认音已挂流并落在 SFX 总线。</summary>
    public bool HoldDoneReady => _holdDone.Stream is not null && _holdDone.Bus == SfxBus;

    /// <summary>底栏长按触发确认音播放器在 SFX 总线上（静音/音量由总线统一生效）。</summary>
    public bool HoldDoneOnSfxBus => _holdDone.Bus == SfxBus;

    /// <summary>底栏长按触发确认音累计播放次数（smoke 检测满格触发与屏幕震动开关）。</summary>
    public int HoldDonePlayCount => _holdDonePlayCount;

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
        _typeTick = GetNode<AudioStreamPlayer>("TypeTick");
        _holdTick = GetNode<AudioStreamPlayer>("HoldTick");
        _holdDone = GetNode<AudioStreamPlayer>("HoldDone");
        _bgmA = GetNode<AudioStreamPlayer>("BgmA");
        _bgmB = GetNode<AudioStreamPlayer>("BgmB");
        _rain = GetNode<AudioStreamPlayer>("Rain");

        _click.Stream = ResourceCatalog.Instance.ClickSound;
        _harvest.Stream = ResourceCatalog.Instance.HarvestSound;
        _coin.Stream = ResourceCatalog.Instance.CoinSound;
        _fail.Stream = ResourceCatalog.Instance.FailSound;
        _confirm.Stream = ResourceCatalog.Instance.CoinSound;
        _typeTick.Stream = ResourceCatalog.Instance.ClickSound;
        _typeTick.PitchScale = 1.25f;
        _typeTick.VolumeDb = -14f;
        _holdTick.Stream = ResourceCatalog.Instance.ClickSound;
        _holdTick.PitchScale = 1.1f;
        _holdTick.VolumeDb = -16f;
        _holdDone.Stream = ResourceCatalog.Instance.CoinSound;
        _holdDone.PitchScale = 1.0f;
        _holdDone.VolumeDb = -10f;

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
        _typeTick.Stop();
        _holdTick.Stop();
        _holdDone.Stop();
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

    /// <summary>确认音：手动保存/读取/删除等成功动作及新手引导完成；与长音效共用 SFX 总线。</summary>
    public void PlayConfirm()
    {
        _confirmPlayCount++;
        Play(_confirm);
    }

    /// <summary>引导逐字节拍音；音量/静音由 SFX 总线与静音开关统一生效，不在此处判。</summary>
    public void PlayTypeTick()
    {
        _typeTickPlayCount++;
        Play(_typeTick);
    }

    /// <summary>底栏长按蓄力节拍；音量与静音由 SFX 总线与静音开关统一生效，不在此处判。</summary>
    public void PlayHoldTick()
    {
        _holdTickPlayCount++;
        Play(_holdTick);
    }

    /// <summary>底栏长按触发确认；音量与静音由 SFX 总线与静音开关统一生效，不在此处判。</summary>
    public void PlayHoldDone()
    {
        _holdDonePlayCount++;
        Play(_holdDone);
    }

    private sealed class SettingsData
    {
        public int Version { get; set; } = SchemaVersion;

        public float Master { get; set; } = DefaultMaster;

        public float Sfx { get; set; } = DefaultSfx;

        public float Music { get; set; } = DefaultMusic;

        public bool ReducedMotion { get; set; } = DefaultReducedMotion;

        public bool OnboardingDone { get; set; } = DefaultOnboardingDone;

        public int OnboardingStep { get; set; } = DefaultOnboardingStep;

        public bool Muted { get; set; } = DefaultMuted;

        public bool ScreenShake { get; set; } = DefaultScreenShake;
    }
}
