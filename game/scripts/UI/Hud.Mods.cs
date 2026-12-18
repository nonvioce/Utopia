using Funfun.Game.App;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的 mod 面板：只读 ModFeatureHost 的扫描结果，不执行脚本、不改游戏状态。</summary>
public partial class Hud
{
    private const string ModsEmptyText = "未找到 Mod（user://mods）";

    private ModFeatureHost? _modsHost;
    private Control _modsOverlay = null!;
    private Control _modsPanel = null!;
    private Label _modsSummary = null!;
    private VBoxContainer _modsRows = null!;
    private Button _modsCloseButton = null!;
    private Button _modsButton = null!;
    private bool _modsReady;
    private bool _modsOpen;

    public bool ModsOpen => _modsReady && _modsOpen;

    public int ModsRowCount => _modsReady ? _modsRows.GetChildCount() : 0;

    public string ModsSummaryText => _modsReady ? _modsSummary.Text : string.Empty;

    /// <summary>HUD 就绪时取节点；ModsOverlay 与系统面板同场景，始终存在。</summary>
    private void ReadyMods()
    {
        _modsOverlay = GetNode<Control>("ModsOverlay");
        _modsPanel = GetNode<Control>("ModsOverlay/ModsPanel");
        _modsSummary = GetNode<Label>("ModsOverlay/ModsPanel/ModsVBox/ModsSummary");
        _modsRows = GetNode<VBoxContainer>("ModsOverlay/ModsPanel/ModsVBox/ModsScroll/ModsRows");
        _modsCloseButton = GetNode<Button>(
            "ModsOverlay/ModsPanel/ModsVBox/HeaderRow/ModsCloseButton");
        Control dim = GetNode<Control>("ModsOverlay/ModsDim");
        _modsCloseButton.Pressed += CloseMods;
        dim.GuiInput += OnModsDimInput;
        _modsOverlay.Visible = false;
        _modsOpen = false;
        _modsReady = true;
        RefreshMods();
    }

    /// <summary>绑定扫描结果并订阅完成信号；重复绑定同一 host 不会重复挂脚本。</summary>
    public void BindMods(ModFeatureHost host)
    {
        if (_modsHost is not null)
        {
            _modsHost.ScanCompleted -= OnModsScanCompleted;
        }

        _modsHost = host;
        _modsHost.ScanCompleted += OnModsScanCompleted;
        RefreshMods();
    }

    /// <summary>打开 mod 面板；与系统/剧情/天气浮层互斥。</summary>
    public void OpenMods()
    {
        if (!_modsReady)
        {
            return;
        }

        CloseSystemPanel();
        CloseStory();
        CloseWeatherDetail();
        CloseHelp();
        RefreshMods();
        if (_modsOpen)
        {
            return;
        }

        _modsOpen = true;
        UiMotionHost.For(_modsOverlay).ShowOverlay(_modsOverlay, _modsPanel);
    }

    public void CloseMods()
    {
        if (!_modsReady || (!_modsOpen && !_modsOverlay.Visible))
        {
            return;
        }

        _modsOpen = false;
        if (_modsOverlay.Visible)
        {
            UiMotionHost.For(_modsOverlay).HideOverlay(_modsOverlay, _modsPanel);
            return;
        }

        _modsOverlay.Visible = false;
    }

    /// <summary>重建行：摘要 → 每个 mod 一行 → 每条功能/隔离日志一行。</summary>
    public void RefreshMods()
    {
        if (!_modsReady)
        {
            return;
        }

        foreach (Node child in _modsRows.GetChildren())
        {
            _modsRows.RemoveChild(child);
            child.QueueFree();
        }

        if (_modsHost is null)
        {
            _modsSummary.Text = "Mod 0 · 功能 0 · 已加载 0";
            AddModsEmptyState();
            return;
        }

        _modsSummary.Text = "Mod " + _modsHost.ModCount
            + " · 功能 " + _modsHost.FeatureCount
            + " · 已加载 " + _modsHost.LoadedCount
            + " · 跳过 " + _modsHost.SkippedCount
            + " · 失败 " + _modsHost.FailedCount;

        if (_modsHost.ModCount == 0 && _modsHost.Entries.Count == 0)
        {
            AddModsEmptyState();
            return;
        }

        for (int i = 0; i < _modsHost.Mods.Count; i++)
        {
            ModInfo mod = _modsHost.Mods[i];
            AddRow(mod.Id + " · " + mod.Name + " v" + mod.Version
                + " · api " + mod.ApiVersion, muted: false);
        }

        for (int i = 0; i < _modsHost.Entries.Count; i++)
        {
            ModFeatureHost.ModEntry entry = _modsHost.Entries[i];
            if (entry.Status == "隔离")
            {
                AddRow("[隔离] " + entry.Message, muted: true);
                continue;
            }

            string type = entry.Type.Length > 0 ? " · " + entry.Type : string.Empty;
            AddRow("[" + entry.Status + "] " + entry.FeatureId + type + " · " + entry.Message,
                muted: entry.Status != "已加载");
        }
    }

    private void AddModsEmptyState()
    {
        _modsRows.AddChild(PanelChrome.MakeEmptyState(
            "gear",
            "还没有安装 Mod",
            "关闭",
            CloseMods));
    }

    private void AddRow(string text, bool muted)
    {
        var label = new Label
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        UiStyles.ApplyLabel(label, UiStyles.LabelTier.Dense, muted ? UiStyles.LabelRole.Muted : UiStyles.LabelRole.Ink);
        _modsRows.AddChild(label);
    }

    private void OnModsScanCompleted(int mods, int features, int loaded) => RefreshMods();

    private void OnModsMenuPressed()
    {
        CloseSystemPanel();
        EmitSignal(SignalName.ModsRequested);
    }

    private void OnModsDimInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mouse
                && mouse.Pressed
                && mouse.ButtonIndex == MouseButton.Left)
        {
            CloseMods();
            AcceptEvent();
        }
        else if (@event is InputEventScreenTouch touch && touch.Pressed)
        {
            CloseMods();
            AcceptEvent();
        }
    }
}
