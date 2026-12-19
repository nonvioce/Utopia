using System;
using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 77 项 smoke：引导收尾体验——末步按钮「开始经营」、切步卡片/进度点淡入、
    /// 完成成功提示（跳过不发）、减少动效直接落终态、关闭/取消清 Tween 与 Modulate。
    /// </summary>
    private bool RunOnboardingFinishSmoke(out string detail)
    {
        bool previousMotion = UiMotion.ReducedMotion;
        Control card = _hud.GetNode<Control>("OnboardingOverlay/OnboardingCard");
        Control dot0 = _hud.GetNode<Control>(
            "OnboardingOverlay/OnboardingCard/OnboardingVBox/OnboardingDots/Dot0");
        Control dot1 = _hud.GetNode<Control>(
            "OnboardingOverlay/OnboardingCard/OnboardingVBox/OnboardingDots/Dot1");
        Control dot2 = _hud.GetNode<Control>(
            "OnboardingOverlay/OnboardingCard/OnboardingVBox/OnboardingDots/Dot2");
        int closedCount = 0;
        bool lastSkipped = true;
        Hud.OnboardingClosedEventHandler onClosed = skipped =>
        {
            closedCount++;
            lastSkipped = skipped;
        };

        bool step0Next = false;
        bool step1Next = false;
        bool step2Finish = false;
        bool fadeStart = false;
        bool fadeMid = false;
        bool fadeRest = false;
        bool dotFade = false;
        bool reduced = false;
        bool skipNoNotice = false;
        bool finishNotice = false;
        bool closeCleared = false;

        _hud.OnboardingClosed += onClosed;
        try
        {
            _hud.CancelOnboarding();
            _hud.ClearNotices();
            UiMotion.ReducedMotion = false;

            // 1) 文案随步切换：第 0/1 步「下一步」，第 2 步「开始经营」；纯静态口径 clamp。
            _hud.OpenOnboarding();
            step0Next = _hud.OnboardingOpen
                && _hud.OnboardingStep == 0
                && _hud.OnboardingNextText == OnboardingText.NextButtonText
                && _hud.OnboardingNextText == OnboardingText.NextButtonLabel(0)
                && OnboardingText.NextButtonLabel(-5) == OnboardingText.NextButtonText;
            _hud.StepOnboardingCardFadeForSmoke(0.3f);

            _hud.AdvanceOnboarding();
            step1Next = _hud.OnboardingOpen
                && _hud.OnboardingStep == 1
                && _hud.OnboardingNextText == OnboardingText.NextButtonText
                && _hud.OnboardingNextText == OnboardingText.NextButtonLabel(1);

            // 2) 切步同帧：卡片 alpha≈0.35、新活动点 alpha≈0.4 且 <1，其余点保持 1。
            fadeStart = _hud.OnboardingCardFading
                && Math.Abs(_hud.OnboardingCardAlpha - Hud.OnboardingCardFadeFrom) <= 0.05f
                && _hud.OnboardingActiveDot == 1
                && Math.Abs(_hud.OnboardingActiveDotAlpha - 0.4f) <= 0.05f
                && _hud.OnboardingActiveDotAlpha < 1f;
            dotFade = Math.Abs(dot0.Modulate.A - 1f) <= 0.001f
                && Math.Abs(dot1.Modulate.A - 0.4f) <= 0.05f
                && Math.Abs(dot2.Modulate.A - 1f) <= 0.001f;

            // 3) 推进到淡入中段：仍在跑且两段 alpha 都在起终之间。
            _hud.StepOnboardingCardFadeForSmoke(0.08f);
            fadeMid = _hud.OnboardingCardFading
                && _hud.OnboardingCardAlpha > Hud.OnboardingCardFadeFrom + 0.05f
                && _hud.OnboardingCardAlpha < 0.999f
                && _hud.OnboardingActiveDotAlpha > 0.45f
                && _hud.OnboardingActiveDotAlpha < 0.999f;

            // 4) 推进到收尾：Tween 结束、卡片与三点 alpha 全 1。
            _hud.StepOnboardingCardFadeForSmoke(0.3f);
            fadeRest = !_hud.OnboardingCardFading
                && Math.Abs(_hud.OnboardingCardAlpha - 1f) <= 0.001f
                && Math.Abs(_hud.OnboardingActiveDotAlpha - 1f) <= 0.001f
                && Math.Abs(card.Modulate.A - 1f) <= 0.001f
                && Math.Abs(dot0.Modulate.A - 1f) <= 0.001f
                && Math.Abs(dot1.Modulate.A - 1f) <= 0.001f
                && Math.Abs(dot2.Modulate.A - 1f) <= 0.001f;

            _hud.AdvanceOnboarding();
            step2Finish = _hud.OnboardingOpen
                && _hud.OnboardingStep == 2
                && _hud.OnboardingNextText == OnboardingText.FinishButtonText
                && _hud.OnboardingNextText == OnboardingText.NextButtonLabel(2)
                && _hud.OnboardingNextText != OnboardingText.NextButtonText
                && OnboardingText.NextButtonLabel(99) == OnboardingText.FinishButtonText;
            _hud.StepOnboardingCardFadeForSmoke(0.3f);

            // 5) 末步完成后：关闭、OnboardingClosed(false)、成功提示，帮助入口恢复。
            _hud.ClearNotices();
            closedCount = 0;
            lastSkipped = true;
            _hud.PressOnboardingNext();
            finishNotice = closedCount == 1
                && !lastSkipped
                && !_hud.OnboardingOpen
                && _hud.OnboardingHelpEntryVisible
                && _hud.HasNotice(OnboardingText.FinishNoticeText)
                && _hud.CurrentNoticeKind == ToastKind.Success;

            // 6) 跳过不发完成提示；再次打开第 3 步跳过只发 OnboardingClosed(true)。
            _hud.ClearNotices();
            closedCount = 0;
            lastSkipped = false;
            _hud.OpenOnboarding(2);
            _hud.PressOnboardingSkip();
            skipNoNotice = closedCount == 1
                && lastSkipped
                && !_hud.OnboardingOpen
                && _hud.OnboardingHelpEntryVisible
                && !_hud.HasNotice(OnboardingText.FinishNoticeText);

            // 7) 减少动效：打开/切步不建 Tween，alpha 立即为 1；还原后恢复正常淡入。
            UiMotion.ReducedMotion = true;
            _hud.OpenOnboarding(0);
            bool reducedOpen = !_hud.OnboardingCardFading
                && Math.Abs(_hud.OnboardingCardAlpha - 1f) <= 0.001f
                && Math.Abs(dot0.Modulate.A - 1f) <= 0.001f
                && Math.Abs(dot1.Modulate.A - 1f) <= 0.001f
                && Math.Abs(dot2.Modulate.A - 1f) <= 0.001f;
            _hud.AdvanceOnboarding();
            bool reducedAdvance = _hud.OnboardingStep == 1
                && !_hud.OnboardingCardFading
                && Math.Abs(_hud.OnboardingCardAlpha - 1f) <= 0.001f
                && Math.Abs(_hud.OnboardingActiveDotAlpha - 1f) <= 0.001f
                && Math.Abs(dot0.Modulate.A - 1f) <= 0.001f
                && Math.Abs(dot1.Modulate.A - 1f) <= 0.001f
                && Math.Abs(dot2.Modulate.A - 1f) <= 0.001f;
            UiMotion.ReducedMotion = false;
            _hud.OpenOnboarding(0);
            _hud.AdvanceOnboarding();
            bool restoredNormal = _hud.OnboardingCardFading
                && _hud.OnboardingCardAlpha < 0.999f
                && _hud.OnboardingActiveDotAlpha < 0.999f;
            reduced = reducedOpen && reducedAdvance && restoredNormal;

            // 8) 关闭收口：CancelOnboarding kill Tween 并把卡片与三枚点 alpha 复位为 1。
            _hud.StepOnboardingCardFadeForSmoke(0.05f);
            bool tweenBeforeCancel = _hud.OnboardingCardFading
                && _hud.OnboardingCardAlpha < 0.999f;
            _hud.CancelOnboarding();
            closeCleared = tweenBeforeCancel
                && !_hud.OnboardingCardFading
                && Math.Abs(_hud.OnboardingCardAlpha - 1f) <= 0.001f
                && Math.Abs(_hud.OnboardingActiveDotAlpha - 1f) <= 0.001f
                && Math.Abs(card.Modulate.A - 1f) <= 0.001f
                && Math.Abs(dot0.Modulate.A - 1f) <= 0.001f
                && Math.Abs(dot1.Modulate.A - 1f) <= 0.001f
                && Math.Abs(dot2.Modulate.A - 1f) <= 0.001f
                && !_hud.OnboardingOpen;
        }
        finally
        {
            _hud.OnboardingClosed -= onClosed;
            _hud.CancelOnboarding();
            _hud.ClearNotices();
            UiMotion.ReducedMotion = previousMotion;
        }

        bool typewriterOk = RunOnboardingTypewriterSmoke(out string typewriterDetail);
        bool ok = step0Next && step1Next && step2Finish
            && fadeStart && fadeMid && fadeRest && dotFade
            && reduced && skipNoNotice && finishNotice && closeCleared && typewriterOk;
        detail = "onboardingFinish: step0Next=" + step0Next
            + " step1Next=" + step1Next
            + " step2Finish=" + step2Finish
            + " fadeStart=" + fadeStart
            + " fadeMid=" + fadeMid
            + " fadeRest=" + fadeRest
            + " dotFade=" + dotFade
            + " reduced=" + reduced
            + " skipNoNotice=" + skipNoNotice
            + " finishNotice=" + finishNotice
            + " closeCleared=" + closeCleared
            + " ok=" + ok + "\n";
        detail += typewriterDetail;
        return ok;
    }
}
