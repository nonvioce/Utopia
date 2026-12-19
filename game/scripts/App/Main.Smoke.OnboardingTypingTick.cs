using Funfun.Game.UI;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 80 项 smoke：引导正文逐字节拍音（每 4 字一声；收口/减少动效/跳过/取消后不再发）。
    /// 只驱动真实的 OpenOnboarding / PressOnboardingSkip / CancelOnboarding /
    /// StepOnboardingTypewriterForSmoke，每段开始前重置现场。
    /// </summary>
    private bool RunOnboardingTypingTickSmoke(out string detail)
    {
        bool previousMotion = UiMotion.ReducedMotion;
        bool ready = false;
        bool throttle = false;
        bool stopsOnFinish = false;
        bool silentReduced = false;
        bool silentSkip = false;
        bool stopsOnCancel = false;

        try
        {
            _hud.CancelOnboarding();
            _hud.ClearNotices();
            UiMotion.ReducedMotion = false;

            // 1) 播放器已挂流并在 SFX 总线（静音/音量由总线与静音开关统一生效）。
            ready = _audioService.TypeTickReady
                && _audioService.TypeTickOnSfxBus
                && _hud.OnboardingTypingTickArmed;

            // 2) 节拍闸门：启动帧不响；跨过 4 字桶至多一声；收口帧不额外发。
            int before = _audioService.TypeTickPlayCount;
            _hud.OpenOnboarding(0);
            int opened = _audioService.TypeTickPlayCount;
            bool startSilent = opened == before;

            _hud.StepOnboardingTypewriterForSmoke(0.06f);
            int afterFirst = _audioService.TypeTickPlayCount;
            bool firstTicked = afterFirst > opened && afterFirst <= opened + 4;

            _hud.StepOnboardingTypewriterForSmoke(0.02f);
            int afterShort = _audioService.TypeTickPlayCount;
            bool shortSilent = afterShort == afterFirst;

            _hud.StepOnboardingTypewriterForSmoke(0.13f);
            int afterStepA = _audioService.TypeTickPlayCount;
            bool stepAAtMostOne = afterStepA <= afterShort + 1;

            _hud.StepOnboardingTypewriterForSmoke(0.13f);
            int afterStepB = _audioService.TypeTickPlayCount;
            bool stepBAtMostOne = afterStepB <= afterStepA + 1;
            bool stepAtLeastOne = afterStepA > afterShort || afterStepB > afterStepA;

            _hud.StepOnboardingTypewriterForSmoke(5f);
            int afterFull = _audioService.TypeTickPlayCount;
            bool bounded = afterFull
                <= OnboardingText.Steps[0].Description.Length / Hud.OnboardingTypeTickChars + 1
                && _hud.OnboardingTypewriterVisibleChars == _hud.OnboardingTypewriterTotalChars
                && !_hud.OnboardingTypewriterActive;
            throttle = startSilent && firstTicked && shortSilent
                && stepAAtMostOne && stepBAtMostOne && stepAtLeastOne && bounded;

            // 3) 收口后继续推进不再发节拍。
            _hud.StepOnboardingTypewriterForSmoke(1f);
            _hud.StepOnboardingTypewriterForSmoke(1f);
            stopsOnFinish = _audioService.TypeTickPlayCount == afterFull;

            // 4) 减少动效：不启动打字机、不发声，正文直接全文可见。
            _hud.CancelOnboarding();
            _hud.ClearNotices();
            UiMotion.ReducedMotion = true;
            int beforeReduced = _audioService.TypeTickPlayCount;
            _hud.OpenOnboarding(0);
            _hud.StepOnboardingTypewriterForSmoke(0.5f);
            silentReduced = _audioService.TypeTickPlayCount == beforeReduced
                && _hud.OnboardingTypewriterVisibleChars == _hud.OnboardingTypewriterTotalChars
                && !_hud.OnboardingTypewriterActive;
            UiMotion.ReducedMotion = false;

            // 5) 跳过：不发节拍；关闭收口。
            _hud.CancelOnboarding();
            _hud.ClearNotices();
            UiMotion.ReducedMotion = false;
            int beforeSkip = _audioService.TypeTickPlayCount;
            _hud.OpenOnboarding(0);
            _hud.PressOnboardingSkip();
            silentSkip = _audioService.TypeTickPlayCount == beforeSkip
                && !_hud.OnboardingOpen;

            // 6) 中途取消：取消前已起拍，取消后再推进不再发。
            _hud.CancelOnboarding();
            _hud.ClearNotices();
            UiMotion.ReducedMotion = false;
            int beforeCancel = _audioService.TypeTickPlayCount;
            _hud.OpenOnboarding(2);
            _hud.StepOnboardingTypewriterForSmoke(0.05f);
            int afterMid = _audioService.TypeTickPlayCount;
            bool midTicked = afterMid > beforeCancel;
            _hud.CancelOnboarding();
            _hud.StepOnboardingTypewriterForSmoke(0.5f);
            _hud.StepOnboardingTypewriterForSmoke(0.5f);
            stopsOnCancel = midTicked
                && _audioService.TypeTickPlayCount == afterMid
                && !_hud.OnboardingTypewriterActive;
        }
        finally
        {
            _hud.CancelOnboarding();
            _hud.ClearNotices();
            UiMotion.ReducedMotion = previousMotion;
        }

        bool ok = ready && throttle && stopsOnFinish
            && silentReduced && silentSkip && stopsOnCancel;
        detail = "onboardingTypingTick: ready=" + ready
            + " throttle=" + throttle
            + " stopsOnFinish=" + stopsOnFinish
            + " silentReduced=" + silentReduced
            + " silentSkip=" + silentSkip
            + " stopsOnCancel=" + stopsOnCancel
            + " ok=" + ok + "\n";
        return ok;
    }
}
