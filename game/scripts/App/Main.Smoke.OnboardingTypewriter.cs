using System;
using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 78 项 smoke：引导正文逐字显示（打字机）与引导完成确认音。
    /// 只驱动真实的 OpenOnboarding / AdvanceOnboarding / PressOnboardingNext /
    /// PressOnboardingSkip / CancelOnboarding / SettleOnboardingMotion 与同步推进辅助。
    /// </summary>
    private bool RunOnboardingTypewriterSmoke(out string detail)
    {
        bool previousMotion = UiMotion.ReducedMotion;
        int closedCount = 0;
        bool lastSkipped = true;
        Hud.OnboardingClosedEventHandler onClosed = skipped =>
        {
            closedCount++;
            lastSkipped = skipped;
        };

        bool startZero = false;
        bool mid = false;
        bool full = false;
        bool inactive = false;
        bool stepReset = false;
        bool reducedFull = false;
        bool finishSound = false;
        bool skipSilent = false;
        bool closeCleared = false;

        _hud.OnboardingClosed += onClosed;
        try
        {
            // 1) 打开第 0 步：同帧处于逐字显示起点（0 字，总字数 == 该步正文长度）。
            _hud.CancelOnboarding();
            _hud.ClearNotices();
            UiMotion.ReducedMotion = false;

            _hud.OpenOnboarding(0);
            startZero = _hud.OnboardingTypewriterActive
                && _hud.OnboardingTypewriterVisibleChars == 0
                && _hud.OnboardingTypewriterTotalChars
                    == OnboardingText.Steps[0].Description.Length;

            // 2) 中段：推进一小段后已出字且未满；再推 0.2s 仍未满。
            _hud.StepOnboardingTypewriterForSmoke(0.05f);
            bool midFirst = _hud.OnboardingTypewriterActive
                && _hud.OnboardingTypewriterVisibleChars >= 1
                && _hud.OnboardingTypewriterVisibleChars < _hud.OnboardingTypewriterTotalChars;
            _hud.StepOnboardingTypewriterForSmoke(0.2f);
            bool midSecond = _hud.OnboardingTypewriterActive
                && _hud.OnboardingTypewriterVisibleChars < _hud.OnboardingTypewriterTotalChars;
            mid = midFirst && midSecond;

            // 3) 推满：全文可见且停止（inactive）。
            _hud.StepOnboardingTypewriterForSmoke(5f);
            full = _hud.OnboardingTypewriterVisibleChars == _hud.OnboardingTypewriterTotalChars;
            inactive = !_hud.OnboardingTypewriterActive;

            // 4) 切步重置：第 1 步与第 2 步重新从 0 字开始，总字数随步变化；末步按钮文案不回归。
            _hud.AdvanceOnboarding();
            bool step1Start = _hud.OnboardingTypewriterActive
                && _hud.OnboardingTypewriterVisibleChars == 0
                && _hud.OnboardingTypewriterTotalChars
                    == OnboardingText.Steps[1].Description.Length;
            _hud.StepOnboardingTypewriterForSmoke(5f);
            bool step1Full = !_hud.OnboardingTypewriterActive
                && _hud.OnboardingTypewriterVisibleChars
                    == OnboardingText.Steps[1].Description.Length;
            _hud.AdvanceOnboarding();
            bool step2Start = _hud.OnboardingTypewriterActive
                && _hud.OnboardingTypewriterVisibleChars == 0
                && _hud.OnboardingTypewriterTotalChars
                    == OnboardingText.Steps[2].Description.Length
                && _hud.OnboardingNextText == OnboardingText.FinishButtonText;
            _hud.StepOnboardingTypewriterForSmoke(5f);
            stepReset = step1Start && step1Full && step2Start;

            // 5) 减少动效：打开/切步直接全文可见且不启动；还原后重新逐字显示。
            _hud.CancelOnboarding();
            _hud.ClearNotices();
            UiMotion.ReducedMotion = true;
            _hud.OpenOnboarding(0);
            bool reducedOpen = !_hud.OnboardingTypewriterActive
                && _hud.OnboardingTypewriterVisibleChars == _hud.OnboardingTypewriterTotalChars
                && _hud.OnboardingTypewriterTotalChars
                    == OnboardingText.Steps[0].Description.Length;
            _hud.AdvanceOnboarding();
            bool reducedAdvance = !_hud.OnboardingTypewriterActive
                && _hud.OnboardingTypewriterVisibleChars == _hud.OnboardingTypewriterTotalChars
                && _hud.OnboardingTypewriterTotalChars
                    == OnboardingText.Steps[1].Description.Length;
            UiMotion.ReducedMotion = false;
            _hud.CancelOnboarding();
            _hud.ClearNotices();
            _hud.OpenOnboarding(0);
            bool restored = _hud.OnboardingTypewriterActive
                && _hud.OnboardingTypewriterVisibleChars == 0;
            reducedFull = reducedOpen && reducedAdvance && restored;

            // 6) 完成音：推进到第 2 步并推满正文后点「开始经营」→ 完成信号 + 提示 + 确认音 +1。
            _hud.CancelOnboarding();
            _hud.ClearNotices();
            UiMotion.ReducedMotion = false;
            int beforeFinish = _audioService.ConfirmPlayCount;
            closedCount = 0;
            lastSkipped = true;
            _hud.OpenOnboarding(0);
            _hud.AdvanceOnboarding();
            _hud.AdvanceOnboarding();
            if (_hud.OnboardingTypewriterActive)
            {
                _hud.StepOnboardingTypewriterForSmoke(5f);
            }

            _hud.PressOnboardingNext();
            finishSound = closedCount == 1
                && !lastSkipped
                && !_hud.OnboardingOpen
                && _audioService.ConfirmPlayCount == beforeFinish + 1
                && _hud.HasNotice(OnboardingText.FinishNoticeText);

            // 7) 跳过不响确认音、不发完成提示。
            _hud.CancelOnboarding();
            _hud.ClearNotices();
            UiMotion.ReducedMotion = false;
            int beforeSkip = _audioService.ConfirmPlayCount;
            closedCount = 0;
            lastSkipped = false;
            _hud.OpenOnboarding(2);
            _hud.PressOnboardingSkip();
            skipSilent = closedCount == 1
                && lastSkipped
                && _audioService.ConfirmPlayCount == beforeSkip
                && !_hud.HasNotice(OnboardingText.FinishNoticeText);

            // 8) 中途取消/Settle：停止逐字并把正文落回全文可见。
            _hud.CancelOnboarding();
            _hud.ClearNotices();
            UiMotion.ReducedMotion = false;
            _hud.OpenOnboarding(0);
            _hud.StepOnboardingTypewriterForSmoke(0.02f);
            bool midBeforeCancel = _hud.OnboardingTypewriterActive
                && _hud.OnboardingTypewriterVisibleChars < _hud.OnboardingTypewriterTotalChars;
            _hud.CancelOnboarding();
            bool cancelled = !_hud.OnboardingTypewriterActive
                && _hud.OnboardingTypewriterVisibleChars == _hud.OnboardingTypewriterTotalChars;
            _hud.OpenOnboarding(0);
            _hud.SettleOnboardingMotion();
            bool settled = !_hud.OnboardingTypewriterActive
                && _hud.OnboardingTypewriterVisibleChars == _hud.OnboardingTypewriterTotalChars;
            closeCleared = midBeforeCancel && cancelled && settled;
        }
        finally
        {
            _hud.OnboardingClosed -= onClosed;
            _hud.CancelOnboarding();
            _hud.ClearNotices();
            UiMotion.ReducedMotion = previousMotion;
        }

        bool slideOk = RunOnboardingSlideSmoke(out string slideDetail);
        bool tickOk = RunOnboardingTypingTickSmoke(out string tickDetail);
        bool ok = startZero && mid && full && inactive && stepReset
            && reducedFull && finishSound && skipSilent && closeCleared && slideOk && tickOk;
        detail = "onboardingTypewriter: startZero=" + startZero
            + " mid=" + mid
            + " full=" + full
            + " inactive=" + inactive
            + " stepReset=" + stepReset
            + " reducedFull=" + reducedFull
            + " finishSound=" + finishSound
            + " skipSilent=" + skipSilent
            + " closeCleared=" + closeCleared
            + " ok=" + ok + "\n";
        detail += slideDetail;
        detail += tickDetail;
        return ok;
    }
}
