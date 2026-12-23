using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 58 批：三档分辨率下检查「?」帮助入口与 3 步新手引导。
    /// 每步断言高亮/卡片/文案/按钮在安全区与视口内、卡片不压顶栏底栏、
    /// 按钮热区 ≥88 且不重叠、覆盖层与高亮不接收输入（不阻塞输入）。
    /// </summary>
    private async Task<bool> CheckTierOnboardingAsync(
        LayoutTier tier,
        Rect2 safeRect,
        StringBuilder report)
    {
        _hud.CancelOnboarding();
        _hud.CloseHelp();
        _hud.OpenActions();
        await TwoLayoutFramesAsync();

        Vector2 viewport = GetViewport().GetVisibleRect().Size;
        var viewportBounds = new Rect2(Vector2.Zero, viewport);
        Control topBar = _hud.GetNode<Control>("SafeMargin/VBox/TopBar");
        Control actionBar = _hud.GetNode<Control>("SafeMargin/VBox/ActionBar");
        Control helpEntry = _hud.GetNode<Control>("HelpEntryButton");
        Rect2 topRect = topBar.GetGlobalRect();
        Rect2 actionRect = actionBar.GetGlobalRect();
        Rect2 helpRect = helpEntry.GetGlobalRect();
        bool entryVisible = helpEntry.IsVisibleInTree() && _hud.OnboardingHelpEntryVisible;
        bool entryInside = RectInside(helpRect, safeRect, 0.5f)
            && RectInside(helpRect, viewportBounds, 0.5f);
        bool entrySize = Math.Abs(helpRect.Size.X - 88f) <= 0.5f
            && Math.Abs(helpRect.Size.Y - 88f) <= 0.5f;
        bool entryBelowTop = helpRect.Position.Y >= topRect.End.Y
            && !helpRect.Intersects(topRect)
            && !helpRect.Intersects(actionRect);
        bool entryApart = true;
        foreach (Control button in VisibleButtons(_hud))
        {
            if (button == helpEntry)
            {
                continue;
            }

            entryApart &= !helpRect.Intersects(button.GetGlobalRect());
        }

        bool entryHitOk = helpEntry is BaseButton helpBase
            && helpBase._HasPoint(new Vector2(44f, 44f));
        bool entryOk = entryVisible && entryInside && entrySize && entryBelowTop
            && entryApart && entryHitOk;

        bool stepsOk = true;
        bool layoutOk = true;
        bool cardOkAll = true;
        bool clearOkAll = true;
        bool highlightOkAll = true;
        bool secondaryAll = true;
        bool descAll = true;
        bool labelsAll = true;
        bool buttonsInsideAll = true;
        bool buttonsTextAll = true;
        bool buttonsHitAll = true;
        bool inputOk = true;
        bool hiddenEntryOk = true;
        bool spotlightAllOk = true;
        bool morphAllOk = true;
        bool dotsAllOk = true;
        bool finishButtonOk = true;
        bool cardFadeOk = true;
        bool typewriterAllOk = true;
        bool slideAllOk = true;
        bool typingSoundOk = _audioService.TypeTickReady && _audioService.TypeTickOnSfxBus;
        Control overlay = _hud.GetNode<Control>("OnboardingOverlay");
        Control spotlight = _hud.GetNode<Control>("OnboardingOverlay/OnboardingSpotlight");
        Control card = _hud.GetNode<Control>("OnboardingOverlay/OnboardingCard");
        Control highlight = _hud.GetNode<Control>("OnboardingOverlay/OnboardingHighlight");
        Control highlightSecondary = _hud.GetNode<Control>(
            "OnboardingOverlay/OnboardingHighlightSecondary");
        Control dots = _hud.GetNode<Control>(
            "OnboardingOverlay/OnboardingCard/OnboardingVBox/OnboardingDots");
        Control dot0 = _hud.GetNode<Control>(
            "OnboardingOverlay/OnboardingCard/OnboardingVBox/OnboardingDots/Dot0");
        Control dot1 = _hud.GetNode<Control>(
            "OnboardingOverlay/OnboardingCard/OnboardingVBox/OnboardingDots/Dot1");
        Control dot2 = _hud.GetNode<Control>(
            "OnboardingOverlay/OnboardingCard/OnboardingVBox/OnboardingDots/Dot2");
        Control desc = _hud.GetNode<Control>(
            "OnboardingOverlay/OnboardingCard/OnboardingVBox/OnboardingDesc");
        Control stepLabel = _hud.GetNode<Control>(
            "OnboardingOverlay/OnboardingCard/OnboardingVBox/HeaderRow/OnboardingStepLabel");
        Control title = _hud.GetNode<Control>(
            "OnboardingOverlay/OnboardingCard/OnboardingVBox/HeaderRow/OnboardingTitle");
        Control skipButton = _hud.GetNode<Control>(
            "OnboardingOverlay/OnboardingCard/OnboardingVBox/OnboardingButtons/SkipButton");
        Control nextButton = _hud.GetNode<Control>(
            "OnboardingOverlay/OnboardingCard/OnboardingVBox/OnboardingButtons/NextButton");

        // 第 78 项：逐字显示受 UiMotion.ReducedMotion 门控；fontcheck 全局以减少动效保证
        // 其它布局确定性，这里仅在本段引导检查内临时关闭，结束立即还原。
        bool previousReducedMotion = UiMotion.ReducedMotion;
        UiMotion.ReducedMotion = false;
        _hud.OpenOnboarding();
        bool slideStartOk = _hud.OnboardingCardSliding
            && _hud.OnboardingCardSlideOffsetY > 0f;
        slideAllOk &= slideStartOk;
        bool typewriterStartOk = _hud.OnboardingTypewriterActive
            && _hud.OnboardingTypewriterVisibleChars == 0
            && _hud.OnboardingTypewriterTotalChars
                == OnboardingText.Steps[0].Description.Length;
        typewriterAllOk &= typewriterStartOk;
        _hud.SettleOnboardingMotion();
        bool slideSettleOk = !_hud.OnboardingCardSliding
            && _hud.OnboardingCardSlideOffsetY == 0f;
        slideAllOk &= slideSettleOk;
        await TwoLayoutFramesAsync();
        for (int step = 0; step < OnboardingText.StepCount; step++)
        {
            if (step > 0)
            {
                _hud.PressOnboardingNext();
                // 入场位移 Tween 仅 0.30s：切步后立即采样起始态（与 slideStartOk 同口径），
                // 避免低帧率/首档冷启动时两帧布局等待超过 Tween 时长而误判未滑动。
                bool slideStepOk = _hud.OnboardingCardSliding
                    && _hud.OnboardingCardSlideOffsetY > 0f;
                slideAllOk &= slideStepOk;
                await TwoLayoutFramesAsync();
            }

            // 第 79 项：入场位移走独立 Tween，中途采样的卡片矩形会带 Y 偏移，
            // 因此落终态后再取比对基准（各步 resting rect），断言口径不弱化。
            _hud.SettleOnboardingMotion();
            Rect2 cardRectWhileTyping = _hud.OnboardingCardRect;
            OnboardingText.OnboardingStep expected = OnboardingText.Steps[step];
            bool typewriterStepOk = !_hud.OnboardingTypewriterActive
                && _hud.OnboardingTypewriterVisibleChars == expected.Description.Length
                && _hud.OnboardingCardRect == cardRectWhileTyping;
            typewriterAllOk &= typewriterStepOk;
            bool textOk = _hud.OnboardingOpen
                && _hud.OnboardingStep == step
                && _hud.OnboardingStepText == OnboardingText.StepLabel(step)
                && _hud.OnboardingTitleText == expected.Title
                && _hud.OnboardingDescriptionText == expected.Description
                && _hud.OnboardingNextText == OnboardingText.NextButtonLabel(step)
                && _hud.OnboardingSkipText == OnboardingText.SkipButtonText;
            stepsOk &= textOk;
            bool cardFadeOkStep = !_hud.OnboardingCardFading
                && Math.Abs(_hud.OnboardingCardAlpha - 1f) <= 0.001f
                && Math.Abs(_hud.OnboardingActiveDotAlpha - 1f) <= 0.001f
                && Math.Abs(card.Modulate.A - 1f) <= 0.001f
                && Math.Abs(dot0.Modulate.A - 1f) <= 0.001f
                && Math.Abs(dot1.Modulate.A - 1f) <= 0.001f
                && Math.Abs(dot2.Modulate.A - 1f) <= 0.001f;
            cardFadeOk &= cardFadeOkStep;

            Rect2 cardRect = _hud.OnboardingCardRect;
            Rect2 highlightRect = _hud.OnboardingHighlightRect;
            bool cardInside = RectInside(cardRect, safeRect, 0.5f)
                && RectInside(cardRect, viewportBounds, 0.5f);
            bool cardClearBars = !cardRect.Intersects(topRect)
                && !cardRect.Intersects(actionRect)
                && cardRect.Position.Y >= topRect.End.Y
                && cardRect.End.Y <= actionRect.Position.Y;
            bool highlightInside = RectInside(highlightRect, safeRect, 0.5f)
                && highlightRect.Size.X > 0f
                && highlightRect.Size.Y > 0f;
            bool secondaryOk = true;
            Rect2 secondaryRect = default;
            if (step == 2)
            {
                secondaryRect = _hud.OnboardingHighlightSecondaryRect;
                secondaryOk = _hud.OnboardingHighlightSecondaryVisible
                    && highlightSecondary.IsVisibleInTree()
                    && RectInside(secondaryRect, safeRect, 0.5f)
                    && Math.Abs(secondaryRect.Position.Y - actionRect.Position.Y) <= 0.5f;
            }
            else
            {
                secondaryOk = !_hud.OnboardingHighlightSecondaryVisible
                    && !highlightSecondary.IsVisibleInTree();
            }

            // 聚光遮罩：满屏、在卡片之前绘制（卡片不被压暗）、MouseFilter=Ignore；
            // 挖空矩形 = 高亮矩形外扩 8px 裁到遮罩内，主/次两边都与高亮一致且不越屏。
            Rect2 spotRect = spotlight.GetGlobalRect();
            bool spotlightOn = spotlight.IsVisibleInTree()
                && _hud.OnboardingSpotlightVisible
                && Math.Abs(_hud.OnboardingSpotlightAlpha - OnboardingSpotlight.DimColor.A) <= 0.001f
                && !_hud.OnboardingSpotlightFading
                && _hud.OnboardingHighlightPulseResting;
            bool spotlightCovers = Math.Abs(spotRect.Position.X) <= 0.5f
                && Math.Abs(spotRect.Position.Y) <= 0.5f
                && Math.Abs(spotRect.Size.X - viewport.X) <= 0.5f
                && Math.Abs(spotRect.Size.Y - viewport.Y) <= 0.5f;
            bool spotlightBelowCard = spotlight.GetIndex() == 0
                && spotlight.GetIndex() < highlight.GetIndex()
                && spotlight.GetIndex() < card.GetIndex();
            bool spotlightPass = spotlight.MouseFilter == Control.MouseFilterEnum.Ignore;
            Rect2 primaryCutoutExpected = OnboardingSpotlight.CutoutFor(highlightRect, spotRect);
            Rect2 primaryCutout = _hud.OnboardingSpotlightCutoutRect;
            bool primaryCutoutOk = primaryCutoutExpected.HasArea()
                && primaryCutout.IsEqualApprox(primaryCutoutExpected)
                && primaryCutout.Encloses(highlightRect)
                && RectInside(primaryCutout, viewportBounds, 0.5f);
            Rect2 secondaryCutout = _hud.OnboardingSpotlightCutoutSecondaryRect;
            bool secondaryCutoutOk;
            if (step == 2)
            {
                Rect2 secondaryExpected = OnboardingSpotlight.CutoutFor(secondaryRect, spotRect);
                secondaryCutoutOk = secondaryExpected.HasArea()
                    && secondaryCutout.IsEqualApprox(secondaryExpected)
                    && secondaryCutout.Encloses(secondaryRect)
                    && RectInside(secondaryCutout, viewportBounds, 0.5f);
            }
            else
            {
                secondaryCutoutOk = !secondaryCutout.HasArea();
            }

            bool spotlightOk = spotlightOn && spotlightCovers && spotlightBelowCard
                && spotlightPass && primaryCutoutOk && secondaryCutoutOk;
            spotlightAllOk &= spotlightOk;

            // 形变收口：Settle 后已无形变、当前挖空 == 目标挖空（主/次）。
            bool morphOk = !_hud.OnboardingSpotlightMorphing
                && !_hud.OnboardingSpotlightMorphTweenActive
                && _hud.OnboardingSpotlightCutoutRect == _hud.OnboardingSpotlightTargetCutoutRect
                && _hud.OnboardingSpotlightCutoutSecondaryRect
                    == _hud.OnboardingSpotlightTargetCutoutSecondaryRect;
            morphAllOk &= morphOk;

            // 步骤进度点：3 个都在卡片矩形与竖屏内，当前步高亮随 0→1→2 变化。
            Rect2 dot0Rect = dot0.GetGlobalRect();
            Rect2 dot1Rect = dot1.GetGlobalRect();
            Rect2 dot2Rect = dot2.GetGlobalRect();
            Vector2 dotSize = new(16f, 16f);
            bool dotsOk = dots.IsVisibleInTree()
                && dots.GetChildCount() == OnboardingText.StepCount
                && _hud.OnboardingDotCount == OnboardingText.StepCount
                && _hud.OnboardingActiveDot == step
                && dot0.IsVisibleInTree() && dot1.IsVisibleInTree() && dot2.IsVisibleInTree()
                && dot0Rect.Size == dotSize && dot1Rect.Size == dotSize && dot2Rect.Size == dotSize
                && RectInside(dot0Rect, cardRect, 1f)
                && RectInside(dot1Rect, cardRect, 1f)
                && RectInside(dot2Rect, cardRect, 1f)
                && RectInside(dot0Rect, viewportBounds, 0.5f)
                && RectInside(dot1Rect, viewportBounds, 0.5f)
                && RectInside(dot2Rect, viewportBounds, 0.5f)
                && DotColorMatches(dot0, step == 0)
                && DotColorMatches(dot1, step == 1)
                && DotColorMatches(dot2, step == 2);
            dotsAllOk &= dotsOk;

            bool descOk = desc.IsVisibleInTree()
                && RectInside(desc.GetGlobalRect(), cardRect, 1f)
                && desc is Label descLabel
                && descLabel.AutowrapMode == TextServer.AutowrapMode.WordSmart
                && descLabel.Text == expected.Description
                && descLabel.Size.Y + 0.5f >= descLabel.GetCombinedMinimumSize().Y;
            bool labelsOk = title.IsVisibleInTree()
                && stepLabel.IsVisibleInTree()
                && RectInside(title.GetGlobalRect(), cardRect, 1f)
                && RectInside(stepLabel.GetGlobalRect(), cardRect, 1f);

            Rect2 skipRect = skipButton.GetGlobalRect();
            Rect2 nextRect = nextButton.GetGlobalRect();
            bool buttonsInside = RectInside(skipRect, cardRect, 1f)
                && RectInside(nextRect, cardRect, 1f)
                && skipRect.Size.Y >= 88f
                && nextRect.Size.Y >= 88f
                && !skipRect.Intersects(nextRect);
            bool buttonsTextOk = ButtonsFitText(skipButton)
                && ButtonsFitText(nextButton);
            bool buttonsHitOk = skipButton is BaseButton skipBase
                && skipBase._HasPoint(new Vector2(skipRect.Size.X * 0.5f, skipRect.Size.Y * 0.5f))
                && nextButton is BaseButton nextBase
                && nextBase._HasPoint(new Vector2(nextRect.Size.X * 0.5f, nextRect.Size.Y * 0.5f));

            bool stepLayout = cardInside && cardClearBars && highlightInside
                && secondaryOk && descOk && labelsOk
                && buttonsInside && buttonsTextOk && buttonsHitOk;
            if (step == OnboardingText.StepCount - 1)
            {
                bool finishTextOk = _hud.OnboardingNextText == OnboardingText.FinishButtonText
                    && _hud.OnboardingNextText == OnboardingText.NextButtonLabel(step);
                bool finishInside = RectInside(nextRect, cardRect, 1f)
                    && RectInside(nextRect, safeRect, 0.5f)
                    && RectInside(nextRect, viewportBounds, 0.5f)
                    && ButtonsFitText(nextButton);
                finishButtonOk &= finishTextOk && finishInside;
            }

            layoutOk &= stepLayout;
            cardOkAll &= cardInside;
            clearOkAll &= cardClearBars;
            highlightOkAll &= highlightInside;
            secondaryAll &= secondaryOk;
            descAll &= descOk;
            labelsAll &= labelsOk;
            buttonsInsideAll &= buttonsInside;
            buttonsTextAll &= buttonsTextOk;
            buttonsHitAll &= buttonsHitOk;

            bool stepInput = _hud.OnboardingInputPassthrough
                && overlay.Visible
                && overlay.MouseFilter == Control.MouseFilterEnum.Ignore
                && highlight.MouseFilter == Control.MouseFilterEnum.Ignore
                && highlightSecondary.MouseFilter == Control.MouseFilterEnum.Ignore;
            inputOk &= stepInput;
            hiddenEntryOk &= !_hud.OnboardingHelpEntryVisible;
        }

        _hud.SettleOnboardingMotion();
        await TwoLayoutFramesAsync();
        _hud.CancelOnboarding();
        UiMotion.ReducedMotion = previousReducedMotion;
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        bool spotlightClosed = !spotlight.IsVisibleInTree()
            && !_hud.OnboardingSpotlightVisible
            && _hud.OnboardingSpotlightAlpha == 0f
            && _hud.OnboardingHighlightPulseResting
            && !_hud.OnboardingSpotlightMorphing;
        bool closedOk = !_hud.OnboardingOpen
            && !overlay.Visible
            && _hud.OnboardingHelpEntryVisible
            && spotlightClosed;

        bool ok = entryOk && stepsOk && layoutOk && inputOk && hiddenEntryOk && closedOk
            && spotlightAllOk && morphAllOk && dotsAllOk && finishButtonOk && cardFadeOk
            && typewriterAllOk && slideAllOk && typingSoundOk;
        report.AppendLine(
            "onboarding[" + tier.Name + "]"
            + " entry=" + entryOk + "(in=" + entryInside
            + " size=" + entrySize + " below=" + entryBelowTop
            + " apart=" + entryApart + " hit=" + entryHitOk + ")"
            + " steps=" + stepsOk
            + " layout=" + layoutOk
            + "(card=" + cardOkAll
            + " clear=" + clearOkAll
            + " hl=" + highlightOkAll
            + " sec=" + secondaryAll
            + " desc=" + descAll
            + " labels=" + labelsAll
            + " btn_in=" + buttonsInsideAll
            + " btn_text=" + buttonsTextAll
            + " btn_hit=" + buttonsHitAll + ")"
            + " input=" + inputOk
            + " hiddenEntry=" + hiddenEntryOk
            + " closed=" + closedOk
            + " spotlight=" + spotlightAllOk
            + " morph=" + morphAllOk
            + " dots=" + dotsAllOk
            + " finish_button=" + finishButtonOk
            + " card_fade=" + cardFadeOk
            + " typewriter=" + typewriterAllOk
            + " slide=" + slideAllOk
            + " typing_sound=" + typingSoundOk
            + " ok=" + ok);
        return ok;
    }

    private static bool DotColorMatches(Control dot, bool active)
    {
        Color expected = active ? UiStyles.Gold : UiStyles.Muted;
        return dot.GetThemeStylebox("panel") is StyleBoxFlat flat
            && flat.BgColor.IsEqualApprox(expected);
    }

    private static bool ButtonsFitText(Control control)
    {
        if (control is not Button button)
        {
            return false;
        }

        Font? font = button.GetThemeFont("font");
        int fontSize = button.GetThemeFontSize("font_size");
        if (font is null)
        {
            return false;
        }

        float need = font.GetStringSize(
            button.Text,
            HorizontalAlignment.Left,
            -1,
            fontSize).X;
        StyleBox? style = button.GetThemeStylebox("normal");
        float horizontalMargins = style is null
            ? 0f
            : style.ContentMarginLeft + style.ContentMarginRight;
        return need <= button.Size.X - horizontalMargins + 0.5f;
    }
}
