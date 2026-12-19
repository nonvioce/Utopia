using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Rules;
using Funfun.Sim.State;
using Funfun.Sim.Time;
using Funfun.Game.Assets;
using Funfun.Game.Audio;
using Funfun.Game.Camera;
using Funfun.Game.Input;
using Funfun.Game.Sim;
using Funfun.Game.UI;
using Funfun.Game.World;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 顶栏/面板/详情浮层/优化期专项 smoke（第 46–66 批中由 RunSmoke 直接编排的部分）。
    /// 由 RunSmoke 调用，每个子项的断言与报告文本原样搬自 Main.Smoke.cs。
    /// </summary>
    private bool RunAuxSmokes(out string report)
    {
        // —— 顶栏待收获徽标与一键收获（第 46 批）——
        bool harvestBadgeAllOk;
        string harvestBadgeDetail;
        try
        {
            harvestBadgeAllOk = RunHarvestBadgeSmoke(out harvestBadgeDetail);
        }
        catch (Exception exception)
        {
            harvestBadgeAllOk = false;
            harvestBadgeDetail = "harvestBadge: exception=" + exception.Message + "\n";
        }

        // —— 地块信息面板生长进度条与剩余时间（第 47 批）——
        bool plotGrowthAllOk;
        string plotGrowthDetail;
        try
        {
            plotGrowthAllOk = RunPlotGrowthSmoke(out plotGrowthDetail);
        }
        catch (Exception exception)
        {
            plotGrowthAllOk = false;
            plotGrowthDetail = "plotGrowth: exception=" + exception.Message + "\n";
        }

        // —— 选中地块世界层标签与四角框状态着色（第 48 批）——
        bool plotTagAllOk;
        string plotTagDetail;
        try
        {
            plotTagAllOk = RunPlotTagSmoke(out plotTagDetail);
        }
        catch (Exception exception)
        {
            plotTagAllOk = false;
            plotTagDetail = "plotTag: exception=" + exception.Message + "\n";
        }

        // —— 顶栏限时机会红点（第 49 批）——
        bool opportunitiesAllOk;
        string opportunitiesDetail;
        try
        {
            opportunitiesAllOk = RunOpportunitiesSmoke(out opportunitiesDetail);
        }
        catch (Exception exception)
        {
            opportunitiesAllOk = false;
            opportunitiesDetail = "opportunities: exception=" + exception.Message + "\n";
        }

        // —— 顶栏饥饿动物徽标与一键喂食（第 50 批）——
        bool feedBadgeAllOk;
        string feedBadgeDetail;
        try
        {
            feedBadgeAllOk = RunFeedBadgeSmoke(out feedBadgeDetail);
        }
        catch (Exception exception)
        {
            feedBadgeAllOk = false;
            feedBadgeDetail = "feedBadge: exception=" + exception.Message + "\n";
        }

        // —— 顶栏极限文案兜底：4 位徽标 / 多字天气（第 57 批）——
        bool topBarTextAllOk;
        string topBarTextDetail;
        try
        {
            topBarTextAllOk = RunTopBarTextSmoke(out topBarTextDetail);
        }
        catch (Exception exception)
        {
            topBarTextAllOk = false;
            topBarTextDetail = "topBarText: exception=" + exception.Message + "\n";
        }

        // —— 种子面板信息补齐：种子价 / 当季 / 未解锁（本批）——
        bool seedsAllOk;
        string seedsDetail;
        try
        {
            seedsAllOk = RunSeedsSmoke(out seedsDetail);
        }
        catch (Exception exception)
        {
            seedsAllOk = false;
            seedsDetail = "seeds[smoke] cells=0 locked=0 ok=False\n"
                + "seedsDetail: exception=" + exception.Message + "\n";
        }

        // —— 地块种植计划世界层图标（第 51 批）——
        bool plotPlanMarkAllOk;
        string plotPlanMarkDetail;
        try
        {
            plotPlanMarkAllOk = RunPlotPlanMarkSmoke(out plotPlanMarkDetail);
        }
        catch (Exception exception)
        {
            plotPlanMarkAllOk = false;
            plotPlanMarkDetail = "plotPlanMark: exception=" + exception.Message + "\n";
        }

        // —— 暂停态、动效开关与飘字/音效收口（第 53 批）——
        bool motionAllOk;
        string motionDetail;
        try
        {
            motionAllOk = RunMotionSmoke(out motionDetail);
        }
        catch (Exception exception)
        {
            motionAllOk = false;
            motionDetail = "motion: exception=" + exception.Message + "\n";
        }

        // —— 系统面板帮助入口与玩法说明浮层（本批）——
        bool helpAllOk;
        string helpDetail;
        try
        {
            helpAllOk = RunHelpSmoke(out helpDetail);
        }
        catch (Exception exception)
        {
            helpAllOk = false;
            helpDetail = "help[smoke] sections=0 rows=0 close_btn=False back=False dim=False ok=False\n"
                + "helpDetail: exception=" + exception.Message + "\n";
        }

        // —— 帮助内重看新手引导（第 71 批）——
        bool helpReplayAllOk;
        string helpReplayDetail;
        try
        {
            helpReplayAllOk = RunHelpReplaySmoke(out helpReplayDetail);
        }
        catch (Exception exception)
        {
            helpReplayAllOk = false;
            helpReplayDetail = "helpReplay[smoke] button=False open=False complete=False"
                + " skip=False old_save=False reopen=False echo=False back=False sim=False ok=False\n"
                + "helpReplayDetail: exception=" + exception.Message + "\n";
        }

        // —— 新手引导与首次进入（第 58 批）——
        bool onboardingAllOk;
        string onboardingDetail;
        try
        {
            onboardingAllOk = RunOnboardingSmoke(out onboardingDetail);
        }
        catch (Exception exception)
        {
            onboardingAllOk = false;
            onboardingDetail = "onboarding[smoke] steps=3 file=False reload=False"
                + " skip=False complete=False old_save=False passthrough=False help=False"
                + " spotlight=False ok=False\n"
                + "onboardingDetail: exception=" + exception.Message + "\n";
        }

        // —— 城镇场所 / 投资详情浮层（本批）——
        bool townDetailAllOk;
        string townDetailDetail;
        try
        {
            townDetailAllOk = RunTownDetailSmoke(out townDetailDetail);
        }
        catch (Exception exception)
        {
            townDetailAllOk = false;
            townDetailDetail = "towndetail[smoke] places=0 investments=0"
                + " close=False back=False dim=True ok=False\n"
                + "towndetailDetail: exception=" + exception.Message + "\n";
        }

        // —— 观光点详情浮层（本批）——
        bool tourDetailAllOk;
        string tourDetailDetail;
        try
        {
            tourDetailAllOk = RunTourDetailSmoke(out tourDetailDetail);
        }
        catch (Exception exception)
        {
            tourDetailAllOk = false;
            tourDetailDetail = "tourdetail[smoke] tours=0"
                + " close=False back=False dim=True ok=False\n"
                + "tourdetailDetail: exception=" + exception.Message + "\n";
        }

        // —— 采集点详情浮层（本批）——
        bool gatherDetailAllOk;
        string gatherDetailDetail;
        try
        {
            gatherDetailAllOk = RunGatherDetailSmoke(out gatherDetailDetail);
        }
        catch (Exception exception)
        {
            gatherDetailAllOk = false;
            gatherDetailDetail = "gatherdetail[smoke] nodes=0"
                + " close=False back=False dim=True ok=False\n"
                + "gatherdetailDetail: exception=" + exception.Message + "\n";
        }

        // —— 车辆详情浮层（本批）——
        bool vehicleDetailAllOk;
        string vehicleDetailDetail;
        try
        {
            vehicleDetailAllOk = RunVehicleDetailSmoke(out vehicleDetailDetail);
        }
        catch (Exception exception)
        {
            vehicleDetailAllOk = false;
            vehicleDetailDetail = "vehicledetail[smoke] vehicles=0"
                + " close=False back=False dim=True ok=False\n"
                + "vehicledetailDetail: exception=" + exception.Message + "\n";
        }

        // —— 工人详情浮层（本批）——
        bool workerDetailAllOk;
        string workerDetailDetail;
        try
        {
            workerDetailAllOk = RunWorkerDetailSmoke(out workerDetailDetail);
        }
        catch (Exception exception)
        {
            workerDetailAllOk = false;
            workerDetailDetail = "workerdetail[smoke] workers=0"
                + " close=False back=False dim=True ok=False\n"
                + "workerdetailDetail: exception=" + exception.Message + "\n";
        }

        // —— 加工/组合配方详情浮层 ——
        bool recipeDetailAllOk;
        string recipeDetailDetail;
        try
        {
            recipeDetailAllOk = RunRecipeDetailSmoke(out recipeDetailDetail);
        }
        catch (Exception exception)
        {
            recipeDetailAllOk = false;
            recipeDetailDetail = "recipedetail[smoke] factory=0 combine=0"
                + " close=False back=False dim=True ok=False\n"
                + "recipedetailDetail: exception=" + exception.Message + "\n";
        }

        // —— 动物详情浮层 ——
        bool animalDetailAllOk;
        string animalDetailDetail;
        try
        {
            animalDetailAllOk = RunAnimalDetailSmoke(out animalDetailDetail);
        }
        catch (Exception exception)
        {
            animalDetailAllOk = false;
            animalDetailDetail = "animaldetail[smoke] animals=0"
                + " close=False back=False dim=True ok=False\n"
                + "animaldetailDetail: exception=" + exception.Message + "\n";
        }

        // —— 评鉴详情浮层 ——
        bool contestDetailAllOk;
        string contestDetailDetail;
        try
        {
            contestDetailAllOk = RunContestDetailSmoke(out contestDetailDetail);
        }
        catch (Exception exception)
        {
            contestDetailAllOk = false;
            contestDetailDetail = "contestdetail[smoke] contests=0"
                + " close=False back=False dim=True ok=False\n"
                + "contestdetailDetail: exception=" + exception.Message + "\n";
        }

        // —— 委托详情浮层 ——
        bool requestDetailAllOk;
        string requestDetailDetail;
        try
        {
            requestDetailAllOk = RunRequestDetailSmoke(out requestDetailDetail);
        }
        catch (Exception exception)
        {
            requestDetailAllOk = false;
            requestDetailDetail = "requestdetail[smoke] requests=0"
                + " close=False back=False dim=True ok=False\n"
                + "requestdetailDetail: exception=" + exception.Message + "\n";
        }

        // —— 建筑详情浮层 ——
        bool buildDetailAllOk;
        string buildDetailDetail;
        try
        {
            buildDetailAllOk = RunBuildDetailSmoke(out buildDetailDetail);
        }
        catch (Exception exception)
        {
            buildDetailAllOk = false;
            buildDetailDetail = "builddetail[smoke] buildings=0 close=False back=False dim=True ok=False\n"
                + "builddetailDetail: exception=" + exception.Message + "\n";
        }

        // —— 作物详情浮层 ——
        bool cropDetailAllOk;
        string cropDetailDetail;
        try
        {
            cropDetailAllOk = RunCropDetailSmoke(out cropDetailDetail);
        }
        catch (Exception exception)
        {
            cropDetailAllOk = false;
            cropDetailDetail = "cropdetail[smoke] crops=0 close=False back=False dim=True ok=False\n"
                + "cropdetailDetail: exception=" + exception.Message + "\n";
        }

        // —— 成长详情浮层 ——
        bool growthDetailAllOk;
        string growthDetailDetail;
        try
        {
            growthDetailAllOk = RunGrowthDetailSmoke(out growthDetailDetail);
        }
        catch (Exception exception)
        {
            growthDetailAllOk = false;
            growthDetailDetail = "growthdetail[smoke] licenses=0 research=0 close=False back=False dim=True ok=False\n"
                + "growthdetailDetail: exception=" + exception.Message + "\n";
        }

        // —— 道具详情浮层 ——
        bool itemDetailAllOk;
        string itemDetailDetail;
        try
        {
            itemDetailAllOk = RunItemDetailSmoke(out itemDetailDetail);
        }
        catch (Exception exception)
        {
            itemDetailAllOk = false;
            itemDetailDetail = "itemdetail[smoke] items=0 close=False back=False dim=True ok=False\n"
                + "itemdetailDetail: exception=" + exception.Message + "\n";
        }

        // —— 优化期动画细化（第 60 批）——
        bool animationAllOk;
        string animationDetail;
        try
        {
            animationAllOk = RunAnimationSmoke(out animationDetail);
        }
        catch (Exception exception)
        {
            animationAllOk = false;
            animationDetail = "anim: exception=" + exception.Message + "\n";
        }

        // —— 优化期快捷操作与快捷键（第 61 批）——
        bool quickActionsAllOk;
        string quickActionsDetail;
        try
        {
            quickActionsAllOk = RunQuickActionsSmoke(out quickActionsDetail);
        }
        catch (Exception exception)
        {
            quickActionsAllOk = false;
            quickActionsDetail = "quickActions: exception=" + exception.Message + "\n";
        }

        // —— 优化期空态与失败态：阻塞引导（第 64 批）——
        bool guidanceAllOk;
        string guidanceDetail;
        try
        {
            guidanceAllOk = RunGuidanceSmoke(out guidanceDetail);
        }
        catch (Exception exception)
        {
            guidanceAllOk = false;
            guidanceDetail = "guidance: exception=" + exception.Message + "\n";
        }

        // —— 优化期仓库筛选排序 / 地块状态标签 / 只读分类标签（第 65 批）——
        bool visualAllOk;
        string visualDetail;
        try
        {
            visualAllOk = RunVisualInfoSmoke(out visualDetail);
        }
        catch (Exception exception)
        {
            visualAllOk = false;
            visualDetail = "visualInfo: exception=" + exception.Message + "\n";
        }

        // —— 优化期季节与天气场景表现（第 66 批）——
        bool environmentAllOk;
        string environmentDetail;
        try
        {
            environmentAllOk = RunEnvironmentSmoke(out environmentDetail);
        }
        catch (Exception exception)
        {
            environmentAllOk = false;
            environmentDetail = "environment: exception=" + exception.Message + "\n";
        }

        string details = harvestBadgeDetail + plotGrowthDetail + plotTagDetail + opportunitiesDetail + feedBadgeDetail + topBarTextDetail + seedsDetail + plotPlanMarkDetail + motionDetail + helpDetail + helpReplayDetail + onboardingDetail + townDetailDetail + tourDetailDetail + gatherDetailDetail + vehicleDetailDetail + workerDetailDetail + recipeDetailDetail + animalDetailDetail + contestDetailDetail + requestDetailDetail + buildDetailDetail + cropDetailDetail + growthDetailDetail + itemDetailDetail + animationDetail + quickActionsDetail + guidanceDetail + visualDetail + environmentDetail;
        report = details;
        return harvestBadgeAllOk && plotGrowthAllOk && plotTagAllOk && opportunitiesAllOk && feedBadgeAllOk && topBarTextAllOk && seedsAllOk && plotPlanMarkAllOk && motionAllOk && helpAllOk && helpReplayAllOk && onboardingAllOk && townDetailAllOk && tourDetailAllOk && gatherDetailAllOk && vehicleDetailAllOk && workerDetailAllOk && recipeDetailAllOk && animalDetailAllOk && contestDetailAllOk && requestDetailAllOk && buildDetailAllOk && cropDetailAllOk && growthDetailAllOk && itemDetailAllOk && animationAllOk && quickActionsAllOk && guidanceAllOk && visualAllOk && environmentAllOk;
    }
}
