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

    /// <summary>切步成功进入下一步（1/2）时发出；Main 订阅后落盘 settings.json。</summary>
    [Signal]
    public delegate void OnboardingStepChangedEventHandler(int step);

    /// <summary>正文逐字节拍：每显示 4 字发出一次，由 Main 接线到 AudioService 播放短促轻音。</summary>
    [Signal]
    public delegate void OnboardingTypingTickEventHandler();

    private const float OnboardingCardWidth = 840f;
    private const float OnboardingCardMinHeight = 280f;
    private const float OnboardingGap = 24f;
    private const float HelpEntrySize = 88f;
    private const float HelpEntryGap = 16f;

    /// <summary>聚光遮罩淡入时长（秒）：0 → 0.45，不阻塞输入。</summary>
    public const float OnboardingSpotlightFadeSeconds = 0.18f;

    /// <summary>高亮框脉冲单程时长（秒）：1.0 ↔ 0.8 一个往返约 0.9s。</summary>
    public const float OnboardingHighlightPulseHalfSeconds = 0.45f;

    /// <summary>高亮框脉冲亮度下限（中性灰系数，不改色相/矩形）。</summary>
    public const float OnboardingHighlightPulseDim = 0.8f;

    /// <summary>切步时挖空矩形形变时长（秒，Cubic Out）。</summary>
    public const float OnboardingSpotlightMorphSeconds = 0.24f;

    /// <summary>切步卡片/当前进度点淡入时长（秒，Cubic Out）。</summary>
    public const float OnboardingCardFadeSeconds = 0.18f;

    /// <summary>切步卡片淡入起始 alpha；当前活动进度点从 0.4 提亮到 1。</summary>
    public const float OnboardingCardFadeFrom = 0.35f;

    /// <summary>切步卡片入场位移时长（秒，Back Out 带轻微过冲）。</summary>
    public const float OnboardingCardSlideSeconds = 0.30f;

    /// <summary>切步卡片入场起始偏移（落点下方 24px，向上滑入）。</summary>
    public const float OnboardingCardSlideOffset = 24f;

    /// <summary>引导正文逐字显示速度（字/秒）；三步说明均 20–30 字，总时长 &lt; 1s。</summary>
    public const float OnboardingTypewriterCharsPerSecond = 32f;

    /// <summary>逐字节拍间隔：每显示 4 字响一次；三步正文 20–30 字 → 约 5–8 声。</summary>
    public const int OnboardingTypeTickChars = 4;

    private Control _onboardingOverlay = null!;
    private OnboardingSpotlight _onboardingSpotlight = null!;
    private Panel _onboardingHighlight = null!;
    private Panel _onboardingHighlightSecondary = null!;
    private PanelContainer _onboardingCard = null!;
    private Label _onboardingStepLabel = null!;
    private Label _onboardingTitle = null!;
    private Label _onboardingDesc = null!;
    private HBoxContainer _onboardingDots = null!;
    private Panel[] _onboardingDotPanels = System.Array.Empty<Panel>();
    private StyleBoxFlat _onboardingDotActiveStyle = null!;
    private StyleBoxFlat _onboardingDotInactiveStyle = null!;
    private int _onboardingActiveDot;
    private Button _onboardingSkipButton = null!;
    private Button _onboardingNextButton = null!;
    private Button _helpEntryButton = null!;
    private Control _onboardingTopBar = null!;
    private Control _onboardingActionBar = null!;
    private bool _onboardingReady;
    private bool _onboardingOpen;
    private int _onboardingStep;
    private Tween? _onboardingSpotlightFadeTween;
    private Tween? _onboardingPulseTween;
    private Tween? _onboardingPulseSecondaryTween;
    private Tween? _onboardingMorphTween;
    private Tween? _onboardingCardTween;
    private Tween? _onboardingCardSlideTween;
    private float _onboardingCardSlideOffsetY;
    private bool _onboardingSpotlightTargetSet;
    private bool _onboardingSpotlightTargetHasPrimary;
    private bool _onboardingSpotlightTargetHasSecondary;
    private Rect2 _onboardingSpotlightTargetPrimary;
    private Rect2 _onboardingSpotlightTargetSecondary;
    private Vector2 _lastHelpEntryPosition = new(float.NaN, float.NaN);
    private bool _onboardingTypewriterActive;
    private float _onboardingTypewriterElapsed;
    private int _onboardingTypeTickShown;

    public bool OnboardingOpen => _onboardingReady && _onboardingOpen;

    public int OnboardingStep => _onboardingStep;

    /// <summary>步骤进度点数量（3，与 OnboardingText.StepCount 一致）；未就绪为 0。</summary>
    public int OnboardingDotCount => _onboardingReady ? _onboardingDotPanels.Length : 0;

    /// <summary>当前高亮进度点索引（0..2）；未就绪为 -1。</summary>
    public int OnboardingActiveDot => _onboardingReady ? _onboardingActiveDot : -1;

    public string OnboardingTitleText => _onboardingTitle?.Text ?? string.Empty;

    public string OnboardingDescriptionText => _onboardingDesc?.Text ?? string.Empty;

    public string OnboardingStepText => _onboardingStepLabel?.Text ?? string.Empty;

    public string OnboardingNextText => _onboardingNextButton?.Text ?? string.Empty;

    public string OnboardingSkipText => _onboardingSkipButton?.Text ?? string.Empty;

    /// <summary>卡片淡入 Tween 是否在跑；减少动效或已落终态时 false。</summary>
    public bool OnboardingCardFading => _onboardingCardTween is not null;

    /// <summary>卡片入场位移 Tween 是否在跑；减少动效或已落终态时 false。</summary>
    public bool OnboardingCardSliding => _onboardingReady && _onboardingCardSlideTween is not null;

    /// <summary>卡片当前入场 Y 偏移（落点下方为正）；未就绪安全返回 0。</summary>
    public float OnboardingCardSlideOffsetY => _onboardingReady ? _onboardingCardSlideOffsetY : 0f;

    /// <summary>卡片当前 Modulate alpha；未就绪安全返回 1。</summary>
    public float OnboardingCardAlpha =>
        _onboardingReady && _onboardingCard is not null ? _onboardingCard.Modulate.A : 1f;

    /// <summary>当前活动进度点 Modulate alpha；未就绪或越界安全返回 1。</summary>
    public float OnboardingActiveDotAlpha =>
        _onboardingReady
        && _onboardingDotPanels.Length > 0
        && _onboardingActiveDot >= 0
        && _onboardingActiveDot < _onboardingDotPanels.Length
        && _onboardingDotPanels[_onboardingActiveDot] is not null
            ? _onboardingDotPanels[_onboardingActiveDot].Modulate.A
            : 1f;

    /// <summary>正文逐字显示是否进行中；未就绪为 false。</summary>
    public bool OnboardingTypewriterActive => _onboardingReady && _onboardingTypewriterActive;

    /// <summary>当前引导正文总字数；未就绪/节点缺失为 0。</summary>
    public int OnboardingTypewriterTotalChars =>
        _onboardingDesc is not null && GodotObject.IsInstanceValid(_onboardingDesc)
            ? _onboardingDesc.Text.Length
            : 0;

    /// <summary>当前已显示字数（VisibleCharacters &lt; 0 视为全文可见）；安全 clamp 0..total。</summary>
    public int OnboardingTypewriterVisibleChars
    {
        get
        {
            int total = OnboardingTypewriterTotalChars;
            if (_onboardingDesc is null
                || !GodotObject.IsInstanceValid(_onboardingDesc)
                || _onboardingDesc.VisibleCharacters < 0)
            {
                return total;
            }

            return Mathf.Clamp(_onboardingDesc.VisibleCharacters, 0, total);
        }
    }

    /// <summary>逐字节拍闸门可用（引导就绪且描述节点存在）；smoke/fontcheck 只读探针。</summary>
    public bool OnboardingTypingTickArmed => _onboardingReady && _onboardingDesc is not null;

    public bool OnboardingHelpEntryVisible => _helpEntryButton is not null && _helpEntryButton.Visible;

    public bool OnboardingInputPassthrough =>
        _onboardingOverlay is not null
        && _onboardingOverlay.MouseFilter == MouseFilterEnum.Ignore
        && _onboardingSpotlight is not null
        && _onboardingSpotlight.MouseFilter == MouseFilterEnum.Ignore
        && _onboardingHighlight.MouseFilter == MouseFilterEnum.Ignore
        && _onboardingHighlightSecondary.MouseFilter == MouseFilterEnum.Ignore;

    /// <summary>聚光遮罩当前可见（引导打开且节点可见）；smoke/fontcheck 用。</summary>
    public bool OnboardingSpotlightVisible =>
        _onboardingReady
        && _onboardingOpen
        && _onboardingOverlay.Visible
        && _onboardingSpotlight.Visible;

    /// <summary>聚光遮罩有效不透明度（0..0.45）；终态 0.45，关闭 0。</summary>
    public float OnboardingSpotlightAlpha =>
        _onboardingReady && _onboardingSpotlight.Visible && _onboardingOverlay.Visible
            ? OnboardingSpotlight.DimColor.A * _onboardingSpotlight.Modulate.A
            : 0f;

    /// <summary>聚光遮罩颜色（与 DetailOverlay Backdrop 同一色值/token）。</summary>
    public Color OnboardingSpotlightColor => OnboardingSpotlight.DimColor;

    /// <summary>主高亮当前挖空矩形（全局坐标，高亮外扩 8px 并裁到遮罩范围）。</summary>
    public Rect2 OnboardingSpotlightCutoutRect =>
        _onboardingSpotlight?.PrimaryCutoutGlobal ?? default;

    /// <summary>次高亮当前挖空矩形（全局坐标）；次高亮不可见时为空矩形。</summary>
    public Rect2 OnboardingSpotlightCutoutSecondaryRect =>
        _onboardingSpotlight?.SecondaryCutoutGlobal ?? default;

    /// <summary>遮罩淡入 Tween 是否在跑；减少动效或已落终态时 false。</summary>
    public bool OnboardingSpotlightFading =>
        _onboardingReady && _onboardingSpotlightFadeTween is not null;

    /// <summary>挖空矩形是否正在形变中（进度未落终态）。</summary>
    public bool OnboardingSpotlightMorphing =>
        _onboardingReady && _onboardingSpotlight is not null && _onboardingSpotlight.IsMorphing;

    /// <summary>形变 Tween 是否在跑；减少动效或已落终态时 false。</summary>
    public bool OnboardingSpotlightMorphTweenActive =>
        _onboardingReady && _onboardingMorphTween is not null;

    /// <summary>形变终点主挖空矩形（全局坐标）；无目标时为空矩形。</summary>
    public Rect2 OnboardingSpotlightTargetCutoutRect =>
        _onboardingSpotlight?.MorphTargetPrimaryGlobal ?? default;

    /// <summary>形变终点次挖空矩形（全局坐标）；无目标时为空矩形。</summary>
    public Rect2 OnboardingSpotlightTargetCutoutSecondaryRect =>
        _onboardingSpotlight?.MorphTargetSecondaryGlobal ?? default;

    /// <summary>高亮脉冲是否停在定相位（无脉冲 Tween 且两框为原亮度 1.0）。</summary>
    public bool OnboardingHighlightPulseResting =>
        _onboardingReady
        && _onboardingPulseTween is null
        && _onboardingPulseSecondaryTween is null
        && _onboardingHighlight.Modulate == Colors.White
        && _onboardingHighlightSecondary.Modulate == Colors.White;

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
        _onboardingSpotlight = GetNode<OnboardingSpotlight>(
            "OnboardingOverlay/OnboardingSpotlight");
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
        _onboardingDots = GetNode<HBoxContainer>(
            "OnboardingOverlay/OnboardingCard/OnboardingVBox/OnboardingDots");
        _onboardingDotPanels = new Panel[OnboardingText.StepCount];
        for (int i = 0; i < OnboardingText.StepCount; i++)
        {
            _onboardingDotPanels[i] = _onboardingDots.GetNode<Panel>("Dot" + i);
        }

        _onboardingDotActiveStyle = UiStyles.MakeOnboardingDotStyle(active: true);
        _onboardingDotInactiveStyle = UiStyles.MakeOnboardingDotStyle(active: false);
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
        _onboardingSpotlight.Visible = false;
        _onboardingSpotlight.Modulate = Colors.White;
        _onboardingSpotlight.ClearCutouts();
        ResetOnboardingSpotlightTarget();
        _onboardingHighlightSecondary.Visible = false;
        _onboardingOpen = false;
        _onboardingStep = 0;
        _onboardingReady = true;
        ApplyOnboardingStep();
    }

    /// <summary>打开引导并回到第 1 步；不写 settings、不改任何模拟状态。</summary>
    public void OpenOnboarding() => OpenOnboarding(0);

    /// <summary>
    /// 从指定步（clamp 0..2）打开引导用于断点续看：文案/进度点/高亮/聚光一次落对，
    /// 形变/淡入/脉冲走既有门控；不写 settings、不改任何模拟状态。
    /// </summary>
    public void OpenOnboarding(int startStep)
    {
        if (!_onboardingReady)
        {
            return;
        }

        _onboardingOpen = true;
        _onboardingStep = Mathf.Clamp(startStep, 0, OnboardingText.StepCount - 1);
        _onboardingOverlay.Visible = true;
        _onboardingOverlay.Modulate = Colors.White;
        _onboardingCard.Modulate = Colors.White;
        _helpEntryButton.Visible = false;
        _onboardingSpotlight.Visible = true;
        ApplyOnboardingStep();
        SyncOnboardingLayout();
        StartOnboardingCardFade();
        StartOnboardingTypewriter();
        StartOnboardingCardSlide();
        StartOnboardingSpotlightFade();
        StartOnboardingHighlightPulse();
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
            StartOnboardingCardFade();
            StartOnboardingTypewriter();
            StartOnboardingCardSlide();
            StartOnboardingSpotlightFade();
            StartOnboardingHighlightPulse();
            EmitSignal(SignalName.OnboardingStepChanged, _onboardingStep);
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
        CloseOnboardingSpotlightAndPulse();
        FinishOnboardingTypewriter();
        ResetOnboardingCardSlide();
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
        CloseOnboardingSpotlightAndPulse();
        FinishOnboardingTypewriter();
        ResetOnboardingCardSlide();
        _helpEntryButton.Visible = true;
        EmitSignal(SignalName.OnboardingClosed, skipped);
        if (!skipped)
        {
            ShowNotice(OnboardingText.FinishNoticeText, ToastKind.Success);
        }
    }

    /// <summary>
    /// 截图/自检与减少动效收口：停掉遮罩淡入、高亮脉冲、卡片淡入与卡片入场位移 Tween，
    /// 遮罩落到完全不透明（有效 0.45）、脉冲停在 1.0 固定相位、卡片与进度点 alpha 落回 1、位移归零落回落点。
    /// </summary>
    public void SettleOnboardingMotion()
    {
        if (!_onboardingReady)
        {
            return;
        }

        KillOnboardingTween(ref _onboardingSpotlightFadeTween);
        KillOnboardingTween(ref _onboardingPulseTween);
        KillOnboardingTween(ref _onboardingPulseSecondaryTween);
        KillOnboardingTween(ref _onboardingMorphTween);
        KillOnboardingTween(ref _onboardingCardTween);
        _onboardingSpotlight.SetMorphProgress(1f);
        _onboardingSpotlight.Modulate = Colors.White;
        _onboardingHighlight.Modulate = Colors.White;
        _onboardingHighlightSecondary.Modulate = Colors.White;
        ResetOnboardingCardModulate();
        FinishOnboardingTypewriter();
        ResetOnboardingCardSlide();
    }

    /// <summary>smoke 用：同步推进卡片淡入 Tween（不等真实帧），只驱动既有 Modulate 补间。</summary>
    internal void StepOnboardingCardFadeForSmoke(float deltaSeconds)
    {
        if (_onboardingCardTween is null || !_onboardingCardTween.IsValid())
        {
            return;
        }

        _onboardingCardTween.CustomStep(deltaSeconds);
    }

    /// <summary>
    /// 切步卡片淡入 + 新激活进度点提亮：只动 Modulate alpha，不碰任何几何/样式；
    /// 减少动效或不在场景树时直接落终态，不建 Tween。
    /// </summary>
    private void StartOnboardingCardFade()
    {
        KillOnboardingTween(ref _onboardingCardTween);
        ResetOnboardingCardModulate();
        if (UiMotion.ReducedMotion || !_onboardingCard.IsInsideTree())
        {
            return;
        }

        _onboardingCard.Modulate = new Color(1f, 1f, 1f, OnboardingCardFadeFrom);
        bool hasActiveDot = _onboardingDotPanels.Length > 0
            && _onboardingActiveDot >= 0
            && _onboardingActiveDot < _onboardingDotPanels.Length
            && _onboardingDotPanels[_onboardingActiveDot] is not null;
        if (hasActiveDot)
        {
            _onboardingDotPanels[_onboardingActiveDot].Modulate = new Color(1f, 1f, 1f, 0.4f);
        }

        Tween tween = _onboardingCard.CreateTween();
        tween.TweenProperty(_onboardingCard, "modulate:a", 1f, OnboardingCardFadeSeconds)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        if (hasActiveDot)
        {
            tween.Parallel().TweenProperty(
                    _onboardingDotPanels[_onboardingActiveDot],
                    "modulate:a",
                    1f,
                    OnboardingCardFadeSeconds)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.Out);
        }

        tween.TweenCallback(Callable.From(FinishOnboardingCardFade));
        _onboardingCardTween = tween;
    }

    private void FinishOnboardingCardFade()
    {
        _onboardingCardTween = null;
        ResetOnboardingCardModulate();
    }

    private void ResetOnboardingCardModulate()
    {
        if (_onboardingCard is not null && GodotObject.IsInstanceValid(_onboardingCard))
        {
            _onboardingCard.Modulate = Colors.White;
        }

        for (int i = 0; i < _onboardingDotPanels.Length; i++)
        {
            if (_onboardingDotPanels[i] is not null
                && GodotObject.IsInstanceValid(_onboardingDotPanels[i]))
            {
                _onboardingDotPanels[i].Modulate = Colors.White;
            }
        }
    }

    /// <summary>
    /// 切步卡片入场位移 + 轻微过冲：只动卡片节点 Y 偏移（落点下方 24px → 0，Back Out）；
    /// 独立于淡入 Tween，减少动效或不在场景树时直接落终态，不建 Tween。
    /// </summary>
    private void StartOnboardingCardSlide()
    {
        KillOnboardingTween(ref _onboardingCardSlideTween);
        SetOnboardingCardSlideOffsetY(0f);
        if (UiMotion.ReducedMotion || !_onboardingCard.IsInsideTree())
        {
            return;
        }

        SetOnboardingCardSlideOffsetY(OnboardingCardSlideOffset);
        Tween tween = _onboardingCard.CreateTween();
        tween.TweenMethod(
                Callable.From<float>(SetOnboardingCardSlideOffsetY),
                OnboardingCardSlideOffset,
                0f,
                OnboardingCardSlideSeconds)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
        tween.TweenCallback(Callable.From(FinishOnboardingCardSlide));
        _onboardingCardSlideTween = tween;
    }

    private void FinishOnboardingCardSlide()
    {
        _onboardingCardSlideTween = null;
        SetOnboardingCardSlideOffsetY(0f);
    }

    private void ResetOnboardingCardSlide()
    {
        KillOnboardingTween(ref _onboardingCardSlideTween);
        SetOnboardingCardSlideOffsetY(0f);
    }

    /// <summary>写入卡片入场 Y 偏移并当帧重排位置；非有限数按 0 处理。</summary>
    private void SetOnboardingCardSlideOffsetY(float offsetY)
    {
        _onboardingCardSlideOffsetY = float.IsFinite(offsetY) ? offsetY : 0f;
        if (_onboardingReady)
        {
            SyncOnboardingLayout();
        }
    }

    /// <summary>smoke 用：同步推进入场位移 Tween（不等真实帧）。</summary>
    internal void StepOnboardingCardSlideForSmoke(float deltaSeconds)
    {
        if (_onboardingCardSlideTween is null || !_onboardingCardSlideTween.IsValid())
        {
            return;
        }

        _onboardingCardSlideTween.CustomStep(deltaSeconds);
    }

    private void StartOnboardingSpotlightFade()
    {
        KillOnboardingTween(ref _onboardingSpotlightFadeTween);
        if (!_onboardingSpotlight.Visible)
        {
            return;
        }

        if (UiMotion.ReducedMotion || !_onboardingSpotlight.IsInsideTree())
        {
            _onboardingSpotlight.Modulate = Colors.White;
            return;
        }

        _onboardingSpotlight.Modulate = new Color(1f, 1f, 1f, 0f);
        Tween tween = _onboardingSpotlight.CreateTween();
        tween.TweenProperty(_onboardingSpotlight, "modulate:a", 1f, OnboardingSpotlightFadeSeconds)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tween.TweenCallback(Callable.From(FinishOnboardingSpotlightFade));
        _onboardingSpotlightFadeTween = tween;
    }

    private void FinishOnboardingSpotlightFade()
    {
        _onboardingSpotlightFadeTween = null;
        if (GodotObject.IsInstanceValid(_onboardingSpotlight))
        {
            _onboardingSpotlight.Modulate = Colors.White;
        }
    }

    private void StartOnboardingHighlightPulse()
    {
        KillOnboardingTween(ref _onboardingPulseTween);
        KillOnboardingTween(ref _onboardingPulseSecondaryTween);
        _onboardingHighlight.Modulate = Colors.White;
        _onboardingHighlightSecondary.Modulate = Colors.White;
        if (UiMotion.ReducedMotion || !_onboardingHighlight.IsInsideTree())
        {
            return;
        }

        _onboardingPulseTween = CreateOnboardingPulseTween(_onboardingHighlight);
        if (_onboardingHighlightSecondary.Visible && _onboardingHighlightSecondary.IsInsideTree())
        {
            _onboardingPulseSecondaryTween = CreateOnboardingPulseTween(
                _onboardingHighlightSecondary);
        }
    }

    private static Tween CreateOnboardingPulseTween(Control target)
    {
        Color dim = new(
            OnboardingHighlightPulseDim,
            OnboardingHighlightPulseDim,
            OnboardingHighlightPulseDim,
            1f);
        Tween tween = target.CreateTween();
        tween.SetLoops();
        tween.TweenProperty(target, "modulate", dim, OnboardingHighlightPulseHalfSeconds)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.InOut);
        tween.TweenProperty(target, "modulate", Colors.White, OnboardingHighlightPulseHalfSeconds)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.InOut);
        return tween;
    }

    private void CloseOnboardingSpotlightAndPulse()
    {
        KillOnboardingTween(ref _onboardingSpotlightFadeTween);
        KillOnboardingTween(ref _onboardingPulseTween);
        KillOnboardingTween(ref _onboardingPulseSecondaryTween);
        KillOnboardingTween(ref _onboardingMorphTween);
        KillOnboardingTween(ref _onboardingCardTween);
        ResetOnboardingSpotlightTarget();
        if (_onboardingSpotlight is not null)
        {
            _onboardingSpotlight.Visible = false;
            _onboardingSpotlight.Modulate = Colors.White;
            _onboardingSpotlight.ClearCutouts();
        }

        if (_onboardingHighlight is not null)
        {
            _onboardingHighlight.Modulate = Colors.White;
        }

        if (_onboardingHighlightSecondary is not null)
        {
            _onboardingHighlightSecondary.Modulate = Colors.White;
        }

        ResetOnboardingCardModulate();
    }

    private static void KillOnboardingTween(ref Tween? tween)
    {
        if (tween is not null && tween.IsValid())
        {
            tween.Kill();
        }

        tween = null;
    }

    private void ApplyOnboardingStep()
    {
        OnboardingText.OnboardingStep step = OnboardingText.StepAt(_onboardingStep);
        _onboardingStepLabel.Text = OnboardingText.StepLabel(_onboardingStep);
        _onboardingTitle.Text = step.Title;
        _onboardingDesc.Text = step.Description;
        _onboardingDesc.VisibleCharacters = -1;
        _onboardingSkipButton.Text = OnboardingText.SkipButtonText;
        _onboardingNextButton.Text = OnboardingText.NextButtonLabel(_onboardingStep);
        if (_onboardingDotPanels.Length > 0)
        {
            _onboardingActiveDot = Mathf.Clamp(_onboardingStep, 0, _onboardingDotPanels.Length - 1);
            for (int i = 0; i < _onboardingDotPanels.Length; i++)
            {
                _onboardingDotPanels[i].AddThemeStyleboxOverride(
                    "panel",
                    i == _onboardingActiveDot
                        ? _onboardingDotActiveStyle
                        : _onboardingDotInactiveStyle);
            }
        }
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

        if (UiMotion.ReducedMotion && !OnboardingMotionAtRest)
        {
            SettleOnboardingMotion();
        }

        Vector2 spotlightSize = new(Mathf.Round(viewport.X), Mathf.Round(viewport.Y));
        if (_onboardingSpotlight.Position != Vector2.Zero)
        {
            _onboardingSpotlight.Position = Vector2.Zero;
        }

        if (_onboardingSpotlight.Size != spotlightSize)
        {
            _onboardingSpotlight.Size = spotlightSize;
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

        SyncOnboardingSpotlight(
            _onboardingHighlight.GetGlobalRect(),
            showSecondary ? _onboardingHighlightSecondary.GetGlobalRect() : null);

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

        Vector2 cardPosition = new(x, Mathf.Round(y) + _onboardingCardSlideOffsetY);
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

    private bool OnboardingMotionAtRest =>
        _onboardingSpotlightFadeTween is null
        && _onboardingPulseTween is null
        && _onboardingPulseSecondaryTween is null
        && _onboardingMorphTween is null
        && _onboardingCardTween is null
        && _onboardingCardSlideTween is null
        && _onboardingCardSlideOffsetY == 0f
        && !_onboardingSpotlight.IsMorphing
        && _onboardingSpotlight.Modulate == Colors.White
        && _onboardingHighlight.Modulate == Colors.White
        && _onboardingHighlightSecondary.Modulate == Colors.White
        && _onboardingCard.Modulate == Colors.White
        && OnboardingCardDotsAtWhite()
        && !_onboardingTypewriterActive;

    /// <summary>
    /// 正文逐字显示：只写 Label.VisibleCharacters（不改文字/字号/换行/几何/颜色）；
    /// 减少动效或不在场景树时直接落全文可见终态，不启动。
    /// </summary>
    private void StartOnboardingTypewriter()
    {
        FinishOnboardingTypewriter();
        if (_onboardingDesc is null || !GodotObject.IsInstanceValid(_onboardingDesc))
        {
            return;
        }

        if (UiMotion.ReducedMotion || !_onboardingDesc.IsInsideTree())
        {
            return;
        }

        _onboardingDesc.VisibleCharacters = 0;
        _onboardingTypewriterElapsed = 0f;
        _onboardingTypewriterActive = true;
        _onboardingTypeTickShown = 0;
    }

    /// <summary>每帧推进正文逐字显示；显示满全文后收口为 -1（全部可见）。</summary>
    internal void AdvanceOnboardingTypewriter(float deltaSeconds)
    {
        if (!_onboardingTypewriterActive
            || _onboardingDesc is null
            || !GodotObject.IsInstanceValid(_onboardingDesc))
        {
            return;
        }

        _onboardingTypewriterElapsed += Mathf.Max(0f, deltaSeconds);
        int total = _onboardingDesc.Text.Length;
        int visible = Mathf.Clamp(
            Mathf.FloorToInt(_onboardingTypewriterElapsed * OnboardingTypewriterCharsPerSecond),
            0,
            total);
        if (_onboardingDesc.VisibleCharacters != visible)
        {
            _onboardingDesc.VisibleCharacters = visible;
        }

        // 逐字节拍闸门：第 1 字起拍、此后每显示 4 字一声（向上取整桶号，每字约 31ms）；
        // 每次调用至多一次信号；收口帧（visible >= total）不额外发。
        if (visible < total)
        {
            int bucket = (visible + OnboardingTypeTickChars - 1) / OnboardingTypeTickChars;
            if (bucket > _onboardingTypeTickShown / OnboardingTypeTickChars)
            {
                _onboardingTypeTickShown = bucket * OnboardingTypeTickChars;
                EmitSignal(SignalName.OnboardingTypingTick);
            }
        }

        if (visible >= total)
        {
            FinishOnboardingTypewriter();
        }
    }

    private void FinishOnboardingTypewriter()
    {
        _onboardingTypewriterActive = false;
        _onboardingTypewriterElapsed = 0f;
        _onboardingTypeTickShown = 0;
        if (_onboardingDesc is not null && GodotObject.IsInstanceValid(_onboardingDesc))
        {
            _onboardingDesc.VisibleCharacters = -1;
        }
    }

    /// <summary>smoke 用：同步推进逐字显示进度（不等真实帧）。</summary>
    internal void StepOnboardingTypewriterForSmoke(float deltaSeconds) =>
        AdvanceOnboardingTypewriter(deltaSeconds);

    private bool OnboardingCardDotsAtWhite()
    {
        for (int i = 0; i < _onboardingDotPanels.Length; i++)
        {
            if (_onboardingDotPanels[i] is not null && _onboardingDotPanels[i].Modulate != Colors.White)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 每帧对账挖空：目标未变且形变进行中时不打断进度；目标变化（切步/尺寸/安全区）
    /// 或首次打开时按新目标重启形变（减少动效则直接落位）。
    /// </summary>
    private void SyncOnboardingSpotlight(Rect2 primaryHighlight, Rect2? secondaryHighlight)
    {
        Rect2 bounds = new(_onboardingSpotlight.GlobalPosition, _onboardingSpotlight.Size);
        Rect2 primaryTarget = OnboardingSpotlight.CutoutFor(primaryHighlight, bounds);
        bool hasPrimaryTarget = primaryTarget.HasArea();
        Rect2 secondaryTarget = secondaryHighlight.HasValue
            ? OnboardingSpotlight.CutoutFor(secondaryHighlight.Value, bounds)
            : default;
        bool hasSecondaryTarget = secondaryTarget.HasArea();

        bool targetChanged = !_onboardingSpotlightTargetSet
            || _onboardingSpotlightTargetHasPrimary != hasPrimaryTarget
            || _onboardingSpotlightTargetHasSecondary != hasSecondaryTarget
            || (hasPrimaryTarget && _onboardingSpotlightTargetPrimary != primaryTarget)
            || (hasSecondaryTarget && _onboardingSpotlightTargetSecondary != secondaryTarget);

        if (!targetChanged)
        {
            if (_onboardingSpotlight.IsMorphing || _onboardingMorphTween is not null)
            {
                return;
            }

            _onboardingSpotlight.SetHighlightRects(primaryHighlight, secondaryHighlight);
            return;
        }

        _onboardingSpotlightTargetSet = true;
        _onboardingSpotlightTargetHasPrimary = hasPrimaryTarget;
        _onboardingSpotlightTargetHasSecondary = hasSecondaryTarget;
        _onboardingSpotlightTargetPrimary = primaryTarget;
        _onboardingSpotlightTargetSecondary = secondaryTarget;

        if (UiMotion.ReducedMotion || !_onboardingSpotlight.IsInsideTree())
        {
            KillOnboardingTween(ref _onboardingMorphTween);
            _onboardingSpotlight.SetHighlightRects(primaryHighlight, secondaryHighlight);
            return;
        }

        StartOnboardingSpotlightMorph(primaryHighlight, secondaryHighlight);
    }

    private void StartOnboardingSpotlightMorph(Rect2 primaryHighlight, Rect2? secondaryHighlight)
    {
        KillOnboardingTween(ref _onboardingMorphTween);
        _onboardingSpotlight.BeginMorph(primaryHighlight, secondaryHighlight);
        if (!_onboardingSpotlight.IsMorphing)
        {
            return;
        }

        Tween tween = _onboardingSpotlight.CreateTween();
        tween.TweenMethod(
                Callable.From<float>(t => _onboardingSpotlight.SetMorphProgress(t)),
                0f,
                1f,
                OnboardingSpotlightMorphSeconds)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tween.TweenCallback(Callable.From(FinishOnboardingMorph));
        _onboardingMorphTween = tween;
    }

    private void FinishOnboardingMorph()
    {
        _onboardingMorphTween = null;
        if (_onboardingSpotlight is not null && GodotObject.IsInstanceValid(_onboardingSpotlight))
        {
            _onboardingSpotlight.SetMorphProgress(1f);
        }
    }

    private void ResetOnboardingSpotlightTarget()
    {
        _onboardingSpotlightTargetSet = false;
        _onboardingSpotlightTargetHasPrimary = false;
        _onboardingSpotlightTargetHasSecondary = false;
        _onboardingSpotlightTargetPrimary = default;
        _onboardingSpotlightTargetSecondary = default;
    }

    private static void ApplyRect(Control control, Rect2 rect)
    {
        control.Position = rect.Position;
        control.Size = rect.Size;
    }
}
