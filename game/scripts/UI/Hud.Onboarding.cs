using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// Hud 的新手引导与「?」帮助入口：纯表现层，只读布局矩形与 UI 状态；
/// 不读写模拟世界、不发命令、不改相机。引导不阻塞输入（根/高亮 Ignore）。
/// </summary>
public partial class Hud
{
    [Signal]
    public delegate void OnboardingClosedEventHandler(bool skipped);

    private const float OnboardingCardWidth = 840f;
    private const float OnboardingCardMinHeight = 280f;
    private const float OnboardingGap = 24f;
    private const float HelpEntrySize = 88f;
    private const float HelpEntryGap = 16f;

    private Control _onboardingOverlay = null!;
    private Panel _onboardingHighlight = null!;
    private Panel _onboardingHighlightSecondary = null!;
    private PanelContainer _onboardingCard = null!;
    private Label _onboardingStepLabel = null!;
    private Label _onboardingTitle = null!;
    private Label _onboardingDesc = null!;
    private Button _onboardingSkipButton = null!;
    private Button _onboardingNextButton = null!;
    private Button _helpEntryButton = null!;
    private Control _onboardingTopBar = null!;
    private Control _onboardingActionBar = null!;
    private bool _onboardingReady;
    private bool _onboardingOpen;
    private int _onboardingStep;
    private Vector2 _lastHelpEntryPosition = new(float.NaN, float.NaN);

    public bool OnboardingOpen => _onboardingReady && _onboardingOpen;

    public int OnboardingStep => _onboardingStep;

    public string OnboardingTitleText => _onboardingTitle?.Text ?? string.Empty;

    public string OnboardingDescriptionText => _onboardingDesc?.Text ?? string.Empty;

    public string OnboardingStepText => _onboardingStepLabel?.Text ?? string.Empty;

    public string OnboardingNextText => _onboardingNextButton?.Text ?? string.Empty;

    public string OnboardingSkipText => _onboardingSkipButton?.Text ?? string.Empty;

    public bool OnboardingHelpEntryVisible => _helpEntryButton is not null && _helpEntryButton.Visible;

    public bool OnboardingInputPassthrough =>
        _onboardingOverlay is not null
        && _onboardingOverlay.MouseFilter == MouseFilterEnum.Ignore
        && _onboardingHighlight.MouseFilter == MouseFilterEnum.Ignore
        && _onboardingHighlightSecondary.MouseFilter == MouseFilterEnum.Ignore;

    public Rect2 OnboardingCardRect => _onboardingCard?.GetGlobalRect() ?? default;

    public Rect2 OnboardingHighlightRect => _onboardingHighlight?.GetGlobalRect() ?? default;

    public Rect2 OnboardingHighlightSecondaryRect =>
        _onboardingHighlightSecondary?.GetGlobalRect() ?? default;

    public bool OnboardingHighlightSecondaryVisible =>
        _onboardingHighlightSecondary is not null && _onboardingHighlightSecondary.Visible;

    /// <summary>HUD 就绪时取节点与样式；引导层与帮助入口始终存在，默认隐藏。</summary>
    private void ReadyOnboarding()
    {
        _onboardingTopBar = GetNode<Control>("SafeMargin/VBox/TopBar");
        _onboardingActionBar = GetNode<Control>("SafeMargin/VBox/ActionBar");
        _onboardingOverlay = GetNode<Control>("OnboardingOverlay");
        _onboardingHighlight = GetNode<Panel>("OnboardingOverlay/OnboardingHighlight");
        _onboardingHighlightSecondary = GetNode<Panel>(
            "OnboardingOverlay/OnboardingHighlightSecondary");
        _onboardingCard = GetNode<PanelContainer>("OnboardingOverlay/OnboardingCard");
        _onboardingStepLabel = GetNode<Label>(
            "OnboardingOverlay/OnboardingCard/OnboardingVBox/HeaderRow/OnboardingStepLabel");
        _onboardingTitle = GetNode<Label>(
            "OnboardingOverlay/OnboardingCard/OnboardingVBox/HeaderRow/OnboardingTitle");
        _onboardingDesc = GetNode<Label>(
            "OnboardingOverlay/OnboardingCard/OnboardingVBox/OnboardingDesc");
        _onboardingSkipButton = GetNode<Button>(
            "OnboardingOverlay/OnboardingCard/OnboardingVBox/OnboardingButtons/SkipButton");
        _onboardingNextButton = GetNode<Button>(
            "OnboardingOverlay/OnboardingCard/OnboardingVBox/OnboardingButtons/NextButton");
        _helpEntryButton = GetNode<Button>("HelpEntryButton");

        _helpEntryButton.Text = OnboardingText.HelpEntryText;
        _helpEntryButton.TooltipText = OnboardingText.HelpEntryTooltip;
        UiStyles.ApplyButtonStyle(_helpEntryButton);
        UiStyles.ApplyButtonStyle(_onboardingSkipButton);
        UiStyles.ApplyPrimaryButtonStyle(_onboardingNextButton);
        UiStyles.ApplyLabel(_onboardingStepLabel, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Muted);
        UiStyles.ApplyLabel(_onboardingTitle, UiStyles.LabelTier.Body, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_onboardingDesc, UiStyles.LabelTier.Body, UiStyles.LabelRole.Muted);
        _onboardingDesc.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _onboardingSkipButton.Text = OnboardingText.SkipButtonText;
        _onboardingNextButton.Text = OnboardingText.NextButtonText;

        _helpEntryButton.Pressed += OnHelpMenuPressed;
        _onboardingSkipButton.Pressed += SkipOnboarding;
        _onboardingNextButton.Pressed += AdvanceOnboarding;
        _onboardingOverlay.Visible = false;
        _onboardingHighlightSecondary.Visible = false;
        _onboardingOpen = false;
        _onboardingStep = 0;
        _onboardingReady = true;
        ApplyOnboardingStep();
    }

    /// <summary>打开引导并回到第 1 步；不写 settings、不改任何模拟状态。</summary>
    public void OpenOnboarding()
    {
        if (!_onboardingReady)
        {
            return;
        }

        _onboardingOpen = true;
        _onboardingStep = 0;
        _onboardingOverlay.Visible = true;
        _onboardingOverlay.Modulate = Colors.White;
        _onboardingCard.Modulate = Colors.White;
        _helpEntryButton.Visible = false;
        ApplyOnboardingStep();
        SyncOnboardingLayout();
    }

    /// <summary>下一步；第 3 步点完关闭并发 OnboardingClosed(false)。</summary>
    public void AdvanceOnboarding()
    {
        if (!_onboardingOpen)
        {
            return;
        }

        if (_onboardingStep + 1 < OnboardingText.StepCount)
        {
            _onboardingStep++;
            ApplyOnboardingStep();
            SyncOnboardingLayout();
            return;
        }

        FinishOnboarding(skipped: false);
    }

    /// <summary>跳过引导；关闭并发 OnboardingClosed(true)。</summary>
    public void SkipOnboarding()
    {
        if (!_onboardingOpen)
        {
            return;
        }

        FinishOnboarding(skipped: true);
    }

    /// <summary>仅隐藏，不发完成/跳过信号；测试与读档重绑清理现场用。</summary>
    public void CancelOnboarding()
    {
        if (!_onboardingReady)
        {
            return;
        }

        _onboardingOpen = false;
        _onboardingOverlay.Visible = false;
        _onboardingHighlightSecondary.Visible = false;
        _helpEntryButton.Visible = true;
    }

    /// <summary>smoke/演示用：走与点击按钮相同的信号链路。</summary>
    public void PressOnboardingNext() =>
        _onboardingNextButton.EmitSignal(BaseButton.SignalName.Pressed);

    public void PressOnboardingSkip() =>
        _onboardingSkipButton.EmitSignal(BaseButton.SignalName.Pressed);

    /// <summary>smoke/演示用：「?」入口走与点击相同的信号链路。</summary>
    public void PressHelpEntry() =>
        _helpEntryButton.EmitSignal(BaseButton.SignalName.Pressed);

    private void FinishOnboarding(bool skipped)
    {
        _onboardingOpen = false;
        _onboardingOverlay.Visible = false;
        _onboardingHighlightSecondary.Visible = false;
        _helpEntryButton.Visible = true;
        EmitSignal(SignalName.OnboardingClosed, skipped);
    }

    private void ApplyOnboardingStep()
    {
        OnboardingText.OnboardingStep step = OnboardingText.StepAt(_onboardingStep);
        _onboardingStepLabel.Text = OnboardingText.StepLabel(_onboardingStep);
        _onboardingTitle.Text = step.Title;
        _onboardingDesc.Text = step.Description;
        _onboardingSkipButton.Text = OnboardingText.SkipButtonText;
        _onboardingNextButton.Text = OnboardingText.NextButtonText;
    }

    /// <summary>
    /// 每帧按实际顶栏/底栏矩形同步「?」入口与引导高亮/卡片；只在目标值变化时写入，
    /// 全部取整，满足整数像素审计与安全区/多分辨率跟随。
    /// </summary>
    private void SyncOnboardingLayout()
    {
        if (!_onboardingReady)
        {
            return;
        }

        Rect2 top = _onboardingTopBar.GetGlobalRect();
        Rect2 bottom = _onboardingActionBar.GetGlobalRect();
        Vector2 viewport = GetViewport().GetVisibleRect().Size;

        Vector2 helpPosition = new(
            Mathf.Round(top.End.X - HelpEntrySize),
            Mathf.Round(top.End.Y + HelpEntryGap));
        if (helpPosition != _lastHelpEntryPosition)
        {
            _lastHelpEntryPosition = helpPosition;
            _helpEntryButton.Position = helpPosition;
            _helpEntryButton.Size = new Vector2(HelpEntrySize, HelpEntrySize);
        }

        if (!_onboardingOpen)
        {
            return;
        }

        Rect2 primary;
        Rect2 secondary = default;
        bool showSecondary = false;
        if (_onboardingStep == 0)
        {
            float x0 = Mathf.Round(top.Position.X);
            float y0 = Mathf.Round(top.End.Y + 12f);
            float x1 = Mathf.Round(top.End.X);
            float y1 = Mathf.Round(bottom.Position.Y - 12f);
            primary = new Rect2(
                x0,
                y0,
                Mathf.Max(88f, x1 - x0),
                Mathf.Max(88f, y1 - y0));
        }
        else if (_onboardingStep == 1)
        {
            primary = RoundRect(bottom);
        }
        else
        {
            primary = RoundRect(top);
            secondary = RoundRect(bottom);
            showSecondary = true;
        }

        ApplyRect(_onboardingHighlight, primary);
        _onboardingHighlight.Visible = true;
        _onboardingHighlightSecondary.Visible = showSecondary;
        if (showSecondary)
        {
            ApplyRect(_onboardingHighlightSecondary, secondary);
        }

        float width = Mathf.Min(OnboardingCardWidth, Mathf.Max(320f, viewport.X - 72f));
        float height = Mathf.Max(
            OnboardingCardMinHeight,
            _onboardingCard.GetCombinedMinimumSize().Y);
        width = Mathf.Round(width);
        height = Mathf.Round(height);
        Vector2 cardSize = new(width, height);
        if (_onboardingCard.Size != cardSize)
        {
            _onboardingCard.Size = cardSize;
        }

        float x = Mathf.Round((viewport.X - width) * 0.5f);
        float y = Mathf.Round(bottom.Position.Y - OnboardingGap - height);
        float minY = Mathf.Round(top.End.Y + OnboardingGap);
        if (y < minY)
        {
            y = minY;
        }

        Vector2 cardPosition = new(x, y);
        if (_onboardingCard.Position != cardPosition)
        {
            _onboardingCard.Position = cardPosition;
        }
    }

    private static Rect2 RoundRect(Rect2 rect) =>
        new(
            Mathf.Round(rect.Position.X),
            Mathf.Round(rect.Position.Y),
            Mathf.Round(rect.Size.X),
            Mathf.Round(rect.Size.Y));

    private static void ApplyRect(Control control, Rect2 rect)
    {
        control.Position = rect.Position;
        control.Size = rect.Size;
    }
}
