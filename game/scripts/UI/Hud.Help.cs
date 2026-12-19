using Godot;

namespace Funfun.Game.UI;

/// <summary>Hud 的帮助浮层：静态操作说明，只开合与渲染 HelpText，不改任何模拟状态。</summary>
public partial class Hud
{
    private Control _helpOverlay = null!;
    private Control _helpPanel = null!;
    private Label _helpTitle = null!;
    private VBoxContainer _helpRows = null!;
    private Button _helpCloseButton = null!;
    private Button _helpReplayButton = null!;
    private Button _helpButton = null!;
    private bool _helpReady;
    private bool _helpOpen;
    private int _helpSectionCount;
    private int _helpRowCount;

    public bool HelpOpen => _helpReady && _helpOpen;

    public bool HelpOverlayVisible => _helpReady && _helpOverlay.Visible;

    public int HelpSectionCount => _helpSectionCount;

    public int HelpRowCount => _helpRowCount;

    public string HelpReplayButtonText => _helpReplayButton?.Text ?? string.Empty;

    public bool HelpReplayButtonVisible =>
        _helpReplayButton is not null && _helpReplayButton.IsVisibleInTree();

    /// <summary>HUD 就绪时取节点并一次性构建静态说明行；HelpOverlay 与系统面板同场景。</summary>
    private void ReadyHelp()
    {
        _helpOverlay = GetNode<Control>("HelpOverlay");
        _helpPanel = GetNode<Control>("HelpOverlay/HelpPanel");
        _helpTitle = GetNode<Label>("HelpOverlay/HelpPanel/HelpVBox/HeaderRow/HelpTitle");
        _helpRows = GetNode<VBoxContainer>(
            "HelpOverlay/HelpPanel/HelpVBox/HelpScroll/HelpRows");
        _helpCloseButton = GetNode<Button>(
            "HelpOverlay/HelpPanel/HelpVBox/HeaderRow/HelpCloseButton");
        _helpReplayButton = GetNode<Button>(
            "HelpOverlay/HelpPanel/HelpVBox/HelpFooterRow/ReplayOnboardingButton");
        Control dim = GetNode<Control>("HelpOverlay/HelpDim");
        _helpButton = GetNode<Button>(
            "SystemOverlay/SystemPanel/SystemVBox/SystemButtons/HelpButton");
        _helpButton.Pressed += OnHelpMenuPressed;
        _helpCloseButton.Pressed += CloseHelp;
        _helpReplayButton.Pressed += OnHelpReplayOnboardingPressed;
        dim.GuiInput += OnHelpDimInput;
        UiStyles.ApplyLabel(_helpTitle, UiStyles.LabelTier.Heading, UiStyles.LabelRole.Ink);
        UiStyles.ApplyButtonStyle(_helpReplayButton);
        _helpReplayButton.Text = HelpText.ReplayOnboardingText;
        _helpOverlay.Visible = false;
        _helpOpen = false;
        _helpReady = true;
        BuildHelpRows();
    }

    /// <summary>打开帮助浮层；与系统/Mod/剧情/天气浮层互斥，重复调用幂等。</summary>
    public void OpenHelp()
    {
        if (!_helpReady)
        {
            return;
        }

        CloseSystemPanel();
        CloseMods();
        CloseStory();
        CloseWeatherDetail();
        if (_helpOpen)
        {
            return;
        }

        _helpOpen = true;
        UiMotionHost.For(_helpOverlay).ShowOverlay(_helpOverlay, _helpPanel);
    }

    public void CloseHelp()
    {
        if (!_helpReady || (!_helpOpen && !_helpOverlay.Visible))
        {
            return;
        }

        _helpOpen = false;
        if (_helpOverlay.Visible)
        {
            UiMotionHost.For(_helpOverlay).HideOverlay(_helpOverlay, _helpPanel);
            return;
        }

        _helpOverlay.Visible = false;
    }

    /// <summary>smoke/演示用：走与点击系统面板「帮助」按钮相同的信号链路。</summary>
    public void PressHelpButton() => _helpButton.EmitSignal(BaseButton.SignalName.Pressed);

    /// <summary>smoke/演示用：走与点击「关闭」按钮相同的信号链路。</summary>
    public void PressHelpClose() => _helpCloseButton.EmitSignal(BaseButton.SignalName.Pressed);

    /// <summary>smoke/演示用：走与点击「重看新手引导」按钮相同的信号链路。</summary>
    public void PressHelpReplayOnboarding() =>
        _helpReplayButton.EmitSignal(BaseButton.SignalName.Pressed);

    /// <summary>smoke/演示用：走与点击遮罩相同的处理函数。</summary>
    public void PressHelpBackdrop() =>
        OnHelpDimInput(new InputEventMouseButton
        {
            Pressed = true,
            ButtonIndex = MouseButton.Left,
        });

    private void BuildHelpRows()
    {
        foreach (Node child in _helpRows.GetChildren())
        {
            _helpRows.RemoveChild(child);
            child.QueueFree();
        }

        _helpSectionCount = HelpText.Sections.Length;
        _helpRowCount = 0;
        for (int i = 0; i < HelpText.Sections.Length; i++)
        {
            HelpText.HelpSection section = HelpText.Sections[i];
            AddHelpRow(
                string.Format(HelpText.SectionTitleFormat, section.Title),
                heading: true);
            _helpRowCount++;
            for (int row = 0; row < section.Rows.Length; row++)
            {
                AddHelpRow(section.Rows[row], heading: false);
                _helpRowCount++;
            }
        }
    }

    private void AddHelpRow(string text, bool heading)
    {
        var label = new Label
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        UiStyles.ApplyLabel(
            label,
            heading ? UiStyles.LabelTier.Body : UiStyles.LabelTier.Caption,
            heading ? UiStyles.LabelRole.Ink : UiStyles.LabelRole.Muted);
        _helpRows.AddChild(label);
    }

    private void OnHelpMenuPressed()
    {
        CloseSystemPanel();
        EmitSignal(SignalName.HelpRequested);
    }

    /// <summary>
    /// 帮助内「重看新手引导」：直接隐藏帮助（不播退场动效），再打开引导并回到第 1 步；
    /// 引导完成/跳过走既有 OnboardingClosed 链路，不改 settings 字段、不碰模拟状态。
    /// </summary>
    private void OnHelpReplayOnboardingPressed()
    {
        if (!_helpReady)
        {
            return;
        }

        _helpOpen = false;
        UiMotionHost.For(_helpOverlay).HideOverlayImmediate(_helpOverlay, _helpPanel);
        OpenOnboarding();
    }

    private void OnHelpDimInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mouse
                && mouse.Pressed
                && mouse.ButtonIndex == MouseButton.Left)
        {
            CloseHelp();
            AcceptEvent();
        }
        else if (@event is InputEventScreenTouch touch && touch.Pressed)
        {
            CloseHelp();
            AcceptEvent();
        }
    }
}
