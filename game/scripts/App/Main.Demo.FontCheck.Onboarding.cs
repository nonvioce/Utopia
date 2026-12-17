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
        Control overlay = _hud.GetNode<Control>("OnboardingOverlay");
        Control highlight = _hud.GetNode<Control>("OnboardingOverlay/OnboardingHighlight");
        Control highlightSecondary = _hud.GetNode<Control>(
            "OnboardingOverlay/OnboardingHighlightSecondary");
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

        _hud.OpenOnboarding();
        await TwoLayoutFramesAsync();
        for (int step = 0; step < OnboardingText.StepCount; step++)
        {
            if (step > 0)
            {
                _hud.PressOnboardingNext();
                await TwoLayoutFramesAsync();
            }

            OnboardingText.OnboardingStep expected = OnboardingText.Steps[step];
            bool textOk = _hud.OnboardingOpen
                && _hud.OnboardingStep == step
                && _hud.OnboardingStepText == OnboardingText.StepLabel(step)
                && _hud.OnboardingTitleText == expected.Title
                && _hud.OnboardingDescriptionText == expected.Description
                && _hud.OnboardingNextText == OnboardingText.NextButtonText
                && _hud.OnboardingSkipText == OnboardingText.SkipButtonText;
            stepsOk &= textOk;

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
            if (step == 2)
            {
                Rect2 secondaryRect = _hud.OnboardingHighlightSecondaryRect;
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

        _hud.CancelOnboarding();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        bool closedOk = !_hud.OnboardingOpen
            && !overlay.Visible
            && _hud.OnboardingHelpEntryVisible;

        bool ok = entryOk && stepsOk && layoutOk && inputOk && hiddenEntryOk && closedOk;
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
            + " ok=" + ok);
        return ok;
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
