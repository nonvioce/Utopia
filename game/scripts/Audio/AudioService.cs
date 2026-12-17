using System;
using System.IO;
using System.Text;
using System.Text.Json;
using Funfun.Game.Assets;
using Godot;

namespace Funfun.Game.Audio;

/// <summary>
/// 表现层音频服务：三条 AudioServer 总线、四条短音效、音量设置持久化。
/// 只做「把线性音量换算成总线 dB」与播放/落盘，不读写任何游戏状态。
/// </summary>
public partial class AudioService : Node
{
    public const string MasterBus = "Master";
    public const string SfxBus = "SFX";
    public const string MusicBus = "Music";

    public const string SettingsPath = "user://settings.json";

    public const int SchemaVersion = 3;
    public const float DefaultMaster = 0.8f;
    public const float DefaultSfx = 0.8f;
    public const float DefaultMusic = 0.5f;
    public const bool DefaultReducedMotion = false;
    public const bool DefaultOnboardingDone = false;

    /// <summary>Godot 的实用静音底；线性 0 直接落到这里，避免 -inf 写进总线。</summary>
    private const float SilentDb = -80f;
    private const string ClickHookMeta = "funfun_sfx_click";

    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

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
    private Godot.Timer _saveTimer = null!;
    private Node? _uiRoot;

    public float MasterVolume => _settings.Master;

    public float SfxVolume => _settings.Sfx;

    public float MusicVolume => _settings.Music;

    /// <summary>减少动效开关；与音量共用 settings.json，不进入模拟存档。</summary>
    public bool ReducedMotion => _settings.ReducedMotion;

    /// <summary>新手引导是否已完成/跳过；只存在 settings.json，不进入模拟存档。</summary>
    public bool OnboardingDone => _settings.OnboardingDone;

    /// <summary>落盘路径的绝对形式；smoke 直接读这个文件验证往返。</summary>
    public string SettingsFilePath => ProjectSettings.GlobalizePath(SettingsPath);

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

        _click.Stream = ResourceCatalog.Instance.ClickSound;
        _harvest.Stream = ResourceCatalog.Instance.HarvestSound;
        _coin.Stream = ResourceCatalog.Instance.CoinSound;
        _fail.Stream = ResourceCatalog.Instance.FailSound;
        _confirm.Stream = ResourceCatalog.Instance.CoinSound;

        _saveTimer = GetNode<Godot.Timer>("SaveTimer");
        _saveTimer.Timeout += SaveToDisk;
        LoadSettings();
    }

    public override void _ExitTree()
    {
        // 退出时还有音效在播会留下 AudioStreamPlayback 实例；先停掉再释放。
        StopAll();

        // 滑条刚动完就退出时，防抖计时器可能还没到点；这里补最后一次落盘。
        if (_saveTimer is not null && _saveTimer.TimeLeft > 0d)
        {
            SaveToDisk();
        }
    }

    /// <summary>smoke / 场景切换用：立即停掉四条音效，不改变音量设置。</summary>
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
        ScheduleSave();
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

    private void LoadSettings()
    {
        SettingsData? data = ReadSettingsFile();
        _settings.Version = SchemaVersion;
        _settings.Master = data?.Master ?? DefaultMaster;
        _settings.Sfx = data?.Sfx ?? DefaultSfx;
        _settings.Music = data?.Music ?? DefaultMusic;
        _settings.ReducedMotion = data?.ReducedMotion ?? DefaultReducedMotion;
        _settings.OnboardingDone = data?.OnboardingDone ?? DefaultOnboardingDone;

        ApplyBus(MasterBus, _settings.Master);
        ApplyBus(SfxBus, _settings.Sfx);
        ApplyBus(MusicBus, _settings.Music);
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

    private static void ApplyBus(string bus, float linear)
    {
        int index = AudioServer.GetBusIndex(bus);
        if (index < 0)
        {
            return;
        }

        AudioServer.SetBusVolumeDb(
            index,
            linear <= 0.0001f ? SilentDb : Mathf.LinearToDb(linear));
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
    }
}
