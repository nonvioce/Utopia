using System;

namespace Funfun.Game.UI;

/// <summary>
/// 新手引导的静态文案与纯判定：只描述操作入口与首次进入状态，
/// 不读世界、不写模拟状态。节点构建、smoke、fontcheck 与 demo 共用这一份口径。
/// </summary>
public static class OnboardingText
{
    public readonly record struct OnboardingStep(string Title, string Description);

    public const int StepCount = 3;
    public const string StepLabelFormat = "步骤 {0} / {1}";
    public const string NextButtonText = "下一步";
    public const string FinishButtonText = "开始经营";
    public const string FinishNoticeText = "引导完成，开始经营吧";
    public const string SkipButtonText = "跳过";
    public const string HelpEntryText = "?";
    public const string HelpEntryTooltip = "帮助";

    public static readonly OnboardingStep[] Steps =
    {
        new(
            "点地块",
            "点地图上的任意地块，底部会出现可做的操作。"),
        new(
            "选种子播种",
            "点底栏「种子」选种子，再点地块，在操作栏点「播种」。"),
        new(
            "看顶栏和底栏",
            "顶栏看金币、日期、天气与事件；底栏切种子、仓库、道具和建造。"),
    };

    /// <summary>首次进入（新档）才弹：已完成/跳过不弹，任一存档存在（老档）不弹。</summary>
    public static bool ShouldShow(bool onboardingDone, bool hasAnySave) =>
        !onboardingDone && !hasAnySave;

    public static OnboardingStep StepAt(int index)
    {
        int clamped = Math.Clamp(index, 0, Steps.Length - 1);
        return Steps[clamped];
    }

    public static string StepLabel(int index) =>
        string.Format(StepLabelFormat, Math.Clamp(index, 0, Steps.Length - 1) + 1, StepCount);

    /// <summary>主按钮文案：末步显示「开始经营」，其余步骤「下一步」；越界 clamp 0..StepCount-1。</summary>
    public static string NextButtonLabel(int index)
    {
        int clamped = Math.Clamp(index, 0, StepCount - 1);
        return clamped == StepCount - 1 ? FinishButtonText : NextButtonText;
    }
}
