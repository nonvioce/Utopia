using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 无帧 smoke 环境下强制完成一次卡片容器布局，使首帧前的卡片最小尺寸
    /// 与真实运行首帧后一致（仅测试夹具，不改生产几何/落点口径）。
    /// </summary>
    private void SettleOnboardingCardLayoutForSmoke()
    {
        bool wasOpen = _hud.OnboardingOpen;
        if (!wasOpen)
        {
            _hud.OpenOnboarding(0);
        }

        Control card = _hud.GetNode<Control>("OnboardingOverlay/OnboardingCard");
        Control vbox = card.GetNode<Control>("OnboardingVBox");
        Control desc = vbox.GetNode<Control>("OnboardingDesc");
        card.Notification((int)Container.NotificationSortChildren);
        vbox.Notification((int)Container.NotificationSortChildren);
        desc.UpdateMinimumSize();
        vbox.UpdateMinimumSize();
        card.UpdateMinimumSize();
        _hud.SettleOnboardingMotion();
        if (!wasOpen)
        {
            _hud.CancelOnboarding();
        }
    }

    /// <summary>
    /// 第 79 项 smoke：引导卡片入场位移与轻微过冲缓动。
    /// 只驱动真实的 OpenOnboarding / AdvanceOnboarding / CancelOnboarding /
    /// SettleOnboardingMotion 与同步推进辅助。
    /// </summary>
    private bool RunOnboardingSlideSmoke(out string detail)
    {
        bool previousMotion = UiMotion.ReducedMotion;
        bool startLower = false;
        bool midRising = false;
        bool overshoot = false;
        bool restZero = false;
        bool inactive = false;
        bool stepReset = false;
        bool reducedSnap = false;
        bool layoutStable = false;
        bool closeCleared = false;

        try
        {
            // 1) 打开第 0 步：同帧滑入起点为落点下方 24px。
            _hud.CancelOnboarding();
            _hud.ClearNotices();
            UiMotion.ReducedMotion = false;
            SettleOnboardingCardLayoutForSmoke();

            _hud.OpenOnboarding(0);
            startLower = _hud.OnboardingCardSliding
                && _hud.OnboardingCardSlideOffsetY == Hud.OnboardingCardSlideOffset;
            float baseY = _hud.OnboardingCardRect.Position.Y;

            // 2) 中段：推进 0.03s 仍在上升，偏移严格介于 0 与起始偏移之间。
            _hud.StepOnboardingCardSlideForSmoke(0.03f);
            midRising = _hud.OnboardingCardSliding
                && _hud.OnboardingCardSlideOffsetY > 0f
                && _hud.OnboardingCardSlideOffsetY < Hud.OnboardingCardSlideOffset;

            // 3) 过冲：Back Out 越过落点形成轻微负偏移，且幅度不超过起始偏移一半；末态精确落位。
            float minOffset = Hud.OnboardingCardSlideOffset;
            bool neverTooFar = true;
            for (int i = 0; i < 12; i++)
            {
                _hud.StepOnboardingCardSlideForSmoke(0.025f);
                float offset = _hud.OnboardingCardSlideOffsetY;
                if (offset < minOffset)
                {
                    minOffset = offset;
                }

                if (offset < -Hud.OnboardingCardSlideOffset * 0.5f)
                {
                    neverTooFar = false;
                }

                if (!_hud.OnboardingCardSliding)
                {
                    break;
                }
            }

            _hud.StepOnboardingCardSlideForSmoke(1f);
            overshoot = minOffset < -0.5f
                && neverTooFar
                && !_hud.OnboardingCardSliding
                && _hud.OnboardingCardSlideOffsetY == 0f
                && _hud.OnboardingCardRect.Position.Y
                    == baseY - Hud.OnboardingCardSlideOffset;

            // 4) Settle 后落静：无位移/淡入 Tween，alpha 复位为 1；记录后续比对的落终态矩形。
            _hud.SettleOnboardingMotion();
            restZero = !_hud.OnboardingCardSliding
                && _hud.OnboardingCardSlideOffsetY == 0f
                && !_hud.OnboardingCardFading
                && Mathf.Abs(_hud.OnboardingCardAlpha - 1f) <= 0.001f;
            Rect2 restingRect = _hud.OnboardingCardRect;

            // 5) 未打开引导时探针安全归零。
            _hud.CancelOnboarding();
            inactive = !_hud.OnboardingCardSliding
                && _hud.OnboardingCardSlideOffsetY == 0f;

            // 6) 切步重置：第 1 / 2 步立即重新进入起始偏移，落终态后落点矩形不变；末步按钮文案不回归。
            _hud.CancelOnboarding();
            _hud.ClearNotices();
            UiMotion.ReducedMotion = false;
            _hud.OpenOnboarding(0);
            _hud.SettleOnboardingMotion();
            bool step0Rest = _hud.OnboardingCardRect == restingRect;

            _hud.AdvanceOnboarding();
            bool step1Start = _hud.OnboardingCardSliding
                && _hud.OnboardingCardSlideOffsetY == Hud.OnboardingCardSlideOffset;
            _hud.StepOnboardingCardSlideForSmoke(1f);
            _hud.SettleOnboardingMotion();
            bool step1Rest = _hud.OnboardingCardRect == restingRect;

            _hud.AdvanceOnboarding();
            bool step2Start = _hud.OnboardingCardSliding
                && _hud.OnboardingCardSlideOffsetY == Hud.OnboardingCardSlideOffset;
            bool step2Text = _hud.OnboardingNextText == OnboardingText.FinishButtonText
                && _hud.OnboardingNextText == "开始经营";
            _hud.StepOnboardingCardSlideForSmoke(1f);
            _hud.SettleOnboardingMotion();
            bool step2Rest = _hud.OnboardingCardRect == restingRect;
            stepReset = step1Start && step1Rest && step2Start && step2Text && step2Rest;

            // 7) 减少动效：打开/切步直接落位（无位移 Tween）；还原后重新滑入。
            _hud.CancelOnboarding();
            _hud.ClearNotices();
            UiMotion.ReducedMotion = true;
            _hud.OpenOnboarding(0);
            bool reducedOpen = !_hud.OnboardingCardSliding
                && _hud.OnboardingCardSlideOffsetY == 0f
                && _hud.OnboardingCardRect == restingRect;
            _hud.AdvanceOnboarding();
            bool reducedStep = !_hud.OnboardingCardSliding
                && _hud.OnboardingCardSlideOffsetY == 0f
                && _hud.OnboardingCardRect == restingRect;
            UiMotion.ReducedMotion = false;
            _hud.CancelOnboarding();
            _hud.OpenOnboarding(0);
            bool restored = _hud.OnboardingCardSliding
                && _hud.OnboardingCardSlideOffsetY == Hud.OnboardingCardSlideOffset;
            reducedSnap = reducedOpen && reducedStep && restored;

            // 8) 几何稳定：三步正常模式落终态后的卡片矩形均等于 restingRect。
            layoutStable = step0Rest && step1Rest && step2Rest;

            // 9) 关闭收口：中途 Cancel 与 Settle 都把位移 Tween 与偏移清零。
            _hud.CancelOnboarding();
            _hud.ClearNotices();
            UiMotion.ReducedMotion = false;
            _hud.OpenOnboarding(0);
            _hud.StepOnboardingCardSlideForSmoke(0.04f);
            bool midBeforeCancel = _hud.OnboardingCardSliding
                && _hud.OnboardingCardSlideOffsetY > 0f
                && _hud.OnboardingCardSlideOffsetY < Hud.OnboardingCardSlideOffset;
            _hud.CancelOnboarding();
            bool cancelled = !_hud.OnboardingCardSliding
                && _hud.OnboardingCardSlideOffsetY == 0f;
            _hud.OpenOnboarding(0);
            _hud.SettleOnboardingMotion();
            bool settled = !_hud.OnboardingCardSliding
                && _hud.OnboardingCardSlideOffsetY == 0f;
            closeCleared = midBeforeCancel && cancelled && settled;
        }
        finally
        {
            _hud.CancelOnboarding();
            _hud.ClearNotices();
            UiMotion.ReducedMotion = previousMotion;
        }

        bool ok = startLower && midRising && overshoot && restZero && inactive
            && stepReset && reducedSnap && layoutStable && closeCleared;
        detail = "onboardingSlide: startLower=" + startLower
            + " midRising=" + midRising
            + " overshoot=" + overshoot
            + " restZero=" + restZero
            + " inactive=" + inactive
            + " stepReset=" + stepReset
            + " reducedSnap=" + reducedSnap
            + " layoutStable=" + layoutStable
            + " closeCleared=" + closeCleared
            + " ok=" + ok + "\n";
        return ok;
    }
}
