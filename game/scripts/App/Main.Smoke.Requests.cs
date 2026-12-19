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
    /// 委托闭环 smoke：AcceptRequest / DeliverRequestAll、进度、奖励与失败分支。
    /// 由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs。
    /// </summary>
    private bool RunRequestsSmoke(
        ISimulation active,
        out string report,
        out bool requestOneHudOk,
        out string requestOneDetail)
    {
        requestOneHudOk = false;
        requestOneDetail = string.Empty;
        // 委托闭环：真实 AcceptRequest / DeliverRequestAll 命令走 Validate → Execute → 事件；
        // 断言库存差额、金币奖励、进度、重复接单、未接交付与存档往返，失败分支逐项验证。
        bool requestAcceptOk = false;
        bool requestDeliverOk = false;
        bool requestRewardOk = false;
        bool requestRetryOk = false;
        bool requestUnknownOk = false;
        bool requestNotAcceptedOk = false;
        bool requestSaveOk = false;
        int requestAcceptedEvents = 0;
        int requestCompletedEvents = 0;
        int requestMonths = 0;
        int requestProgressBefore = -1;
        int requestProgressAfter = -1;
        int requestCarrotBefore = 0;
        int requestCarrotAfter = 0;
        int requestCornBefore = 0;
        int requestCornAfter = 0;
        int requestAcceptRetryCode = 0;
        int requestUnknownCode = 0;
        int requestNotAcceptedCode = 0;
        long requestGoldBefore = 0;
        long requestGoldAfter = 0;
        long requestGoldDelta = 0;
        long requestReward = 0;
        if (active.Content.Requests.TryGet("carrot_order", out RequestDef? carrotRequest, out int carrotRequestHandle)
            && carrotRequest is not null
            && active.Content.Crops.TryGetHandle("carrot", out int carrotHandle)
            && active.Content.Crops.TryGetHandle("corn", out int cornHandle))
        {
            requestGoldBefore = GoldOf(active);
            requestCarrotBefore = active.Rules.Inventory.CountUnits(carrotHandle);
            requestCornBefore = active.Rules.Inventory.CountUnits(cornHandle);
            requestProgressBefore = active.Rules.Economy.RequestProgressPercent(carrotRequestHandle);
            bool requestCompletedBefore = active.Rules.Economy.IsRequestCompleted(carrotRequestHandle);

            SimHost.RequestAcceptedEventHandler onAccepted = (requestHandle, deadlineTick) =>
            {
                if (requestHandle == carrotRequestHandle)
                {
                    requestAcceptedEvents++;
                }
            };
            _simHost.RequestAccepted += onAccepted;
            CommandResult acceptResult = active.Execute(new AcceptRequest("carrot_order"));
            _simHost.StepTicks(0);
            _simHost.RequestAccepted -= onAccepted;
            requestMonths = active.Rules.Economy.RequestRemainingMonths(carrotRequestHandle);

            CommandResult retry = active.Validate(new AcceptRequest("carrot_order"));
            requestAcceptRetryCode = (int)retry.Error;
            requestRetryOk = !retry.IsSuccess && retry.Error == CommandError.RequestNotAvailable;
            requestAcceptOk = acceptResult.IsSuccess
                && requestAcceptedEvents == 1
                && requestProgressBefore == 0
                && !requestCompletedBefore
                && requestMonths >= 1
                && requestRetryOk;

            // 面板需求行：接受后「交 1」可用性与 Validate 一致，文案取 Rules 的剩余量。
            _hud.OpenRequests();
            int expectedCropRows = 0;
            for (int i = 0; i < active.Content.Requests.Count; i++)
            {
                expectedCropRows += active.Content.Requests[i].Requirements.Count;
            }

            bool hudRowsOk = _hud.RequestCropRowCount == expectedCropRows;
            bool hudEnabledOk =
                _hud.RequestHandInEnabled("carrot_order", "carrot")
                    == active.Validate(new DeliverRequest("carrot_order", "carrot", 1)).IsSuccess
                && _hud.RequestHandInText("carrot_order", "carrot") == "胡萝卜 0/6";

            SimHost.RequestCompletedEventHandler onCompleted = (requestHandle, rewardGold) =>
            {
                if (requestHandle == carrotRequestHandle)
                {
                    requestCompletedEvents++;
                    requestReward = rewardGold;
                }
            };
            _simHost.RequestCompleted += onCompleted;
            CommandResult deliverResult = active.Execute(new DeliverRequestAll("carrot_order"));
            _simHost.StepTicks(0);
            _simHost.RequestCompleted -= onCompleted;
            requestGoldDelta = deliverResult.GoldDelta;
            requestGoldAfter = GoldOf(active);
            requestCarrotAfter = active.Rules.Inventory.CountUnits(carrotHandle);
            requestCornAfter = active.Rules.Inventory.CountUnits(cornHandle);
            requestProgressAfter = active.Rules.Economy.RequestProgressPercent(carrotRequestHandle);
            bool completedAfter = active.Rules.Economy.IsRequestCompleted(carrotRequestHandle);

            requestDeliverOk = deliverResult.IsSuccess
                && requestCompletedEvents == 1
                && requestCarrotBefore - requestCarrotAfter == 6
                && requestCornBefore - requestCornAfter == 4
                && completedAfter
                && requestProgressAfter == 100;
            requestRewardOk = requestGoldDelta == carrotRequest.RewardGold
                && requestReward == carrotRequest.RewardGold
                && requestGoldAfter - requestGoldBefore == carrotRequest.RewardGold;
            requestUnknownCode = (int)active.Validate(new AcceptRequest("no_such_request")).Error;
            requestUnknownOk = requestUnknownCode == (int)CommandError.UnknownContent;
            requestNotAcceptedCode = (int)active.Validate(new DeliverRequestAll("harvest_fair")).Error;
            requestNotAcceptedOk = requestNotAcceptedCode == (int)CommandError.RequestNotAccepted;

            // 交齐后两行「交 1」必须自动 disabled；关面板再开也不泄漏上一帧的可用态。
            bool hudDisabledOk = !_hud.RequestHandInEnabled("carrot_order", "carrot")
                && !_hud.RequestHandInEnabled("carrot_order", "corn")
                && _hud.RequestHandInText("carrot_order", "carrot") == "胡萝卜 6/6"
                && _hud.RequestHandInText("carrot_order", "corn") == "玉米 4/4";
            _hud.CloseRequests();
            bool hudClosedOk = !_hud.RequestPanelShown;
            _hud.OpenRequests();
            bool hudReopenOk = !_hud.RequestHandInEnabled("carrot_order", "carrot");
            _hud.CloseRequests();
            requestOneHudOk = hudRowsOk && hudEnabledOk && hudDisabledOk && hudClosedOk && hudReopenOk;
            requestOneDetail = "rows=" + _hud.RequestCropRowCount + "/" + expectedCropRows
                + " enabled=" + hudEnabledOk + " disabled=" + hudDisabledOk
                + " closed=" + hudClosedOk + " reopen=" + hudReopenOk;

            if (_factory is not null && _content is not null)
            {
                long goldBeforeSave = GoldOf(active);
                SimulationLoadResult loadedRequest = _factory.Load(
                    _content,
                    active.Save(),
                    DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                if (loadedRequest.IsSuccess && loadedRequest.Simulation is not null)
                {
                    ISimulation copy = loadedRequest.Simulation;
                    requestSaveOk = copy.Rules.Economy.IsRequestCompleted(carrotRequestHandle)
                        && copy.Validate(new AcceptRequest("harvest_fair")).IsSuccess
                        && GoldOf(copy) == goldBeforeSave;
                }
            }
        }

        report = "request: months=" + requestMonths
            + " progress=" + requestProgressBefore + "->" + requestProgressAfter
            + " carrot=" + requestCarrotBefore + "->" + requestCarrotAfter
            + " corn=" + requestCornBefore + "->" + requestCornAfter
            + " gold=" + requestGoldBefore + "->" + requestGoldAfter
            + " goldDelta=" + requestGoldDelta + " reward=" + requestReward
            + " events=" + requestAcceptedEvents + "/" + requestCompletedEvents
            + " acceptOk=" + requestAcceptOk + " deliverOk=" + requestDeliverOk
            + " rewardOk=" + requestRewardOk + "\n"
            + "requestFail: retry=" + requestRetryOk + "(code " + requestAcceptRetryCode + ")"
            + " unknown=" + requestUnknownOk + "(code " + requestUnknownCode + ")"
            + " notAccepted=" + requestNotAcceptedOk + "(code " + requestNotAcceptedCode + ")"
            + " saveOk=" + requestSaveOk + "\n";
        return requestAcceptOk
            && requestDeliverOk
            && requestRewardOk
            && requestRetryOk
            && requestUnknownOk
            && requestNotAcceptedOk
            && requestSaveOk;
    }

    /// <summary>
    /// 第 19 批 smoke：委托单项交付（部分交付、库存不足、完成奖励与面板行）。
    /// 由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs。
    /// </summary>
    private bool RunRequestSingleDeliverySmoke(
        ISimulation active,
        bool requestOneHudOk,
        string requestOneDetail,
        out string report)
    {
        bool requestOneValidateOk = false;
        bool requestOnePartialOk = false;
        bool requestOneStockShortOk = false;
        bool requestOneCompleteOk = false;
        long requestOneShortRequired = -1;
        int requestOneCompletedEvents = 0;
        // 委托单项交付（第 19 批）：独立新档走真实 DeliverRequest，避免消耗主实例库存，
        // 保持上面的「一键交齐 6 胡萝卜 + 4 玉米」奖励断言原样成立。
        if (_factory is not null && _content is not null
            && active.Content.Crops.TryGetHandle("carrot", out int carrotOneHandle)
            && active.Content.Crops.TryGetHandle("corn", out int cornOneHandle)
            && active.Content.Requests.TryGet("carrot_order", out RequestDef? oneRequest, out int oneHandle)
            && oneRequest is not null)
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            ISimulation one = _factory.CreateNew(_content, new NewGameOptions(now));
            bool unacceptedOk = one.Validate(new DeliverRequest("harvest_fair", "corn", 1)).Error
                == CommandError.RequestNotAccepted;
            one.Execute(new AcceptRequest("carrot_order"));
            one.DrainEvents();
            bool cropNotRequestedOk = one.Validate(new DeliverRequest("carrot_order", "pumpkin", 1)).Error
                == CommandError.CropNotRequested;

            int carrotBeforeOne = one.Rules.Inventory.CountUnits(carrotOneHandle);
            int cornBeforeOne = one.Rules.Inventory.CountUnits(cornOneHandle);
            int remainingBeforeOne = one.Rules.Economy.RequestRemaining(oneHandle, carrotOneHandle);

            CommandResult partial = one.Execute(new DeliverRequest("carrot_order", "carrot", 3));
            IReadOnlyList<ISimEvent> partialEvents = one.DrainEvents();
            int partialCompleted = 0;
            for (int i = 0; i < partialEvents.Count; i++)
            {
                if (partialEvents[i] is Funfun.Sim.Events.RequestCompleted)
                {
                    partialCompleted++;
                }
            }

            requestOnePartialOk = partial.IsSuccess
                && partial.Amount == 3
                && one.Rules.Inventory.CountUnits(carrotOneHandle) == carrotBeforeOne - 3
                && one.Rules.Inventory.CountUnits(cornOneHandle) == cornBeforeOne
                && one.Rules.Economy.RequestRemaining(oneHandle, carrotOneHandle) == remainingBeforeOne - 3
                && !one.Rules.Economy.IsRequestCompleted(oneHandle)
                && partialCompleted == 0;

            long goldBeforeOne = GoldOf(one);
            CommandResult restCarrot = one.Execute(new DeliverRequest("carrot_order", "carrot", 3));
            CommandResult cornAll = one.Execute(new DeliverRequest("carrot_order", "corn", 4));
            IReadOnlyList<ISimEvent> doneEvents = one.DrainEvents();
            long doneReward = 0;
            for (int i = 0; i < doneEvents.Count; i++)
            {
                if (doneEvents[i] is Funfun.Sim.Events.RequestCompleted completed)
                {
                    requestOneCompletedEvents++;
                    doneReward = completed.RewardGold;
                }
            }

            bool sameAgainOk = one.Validate(new DeliverRequest("carrot_order", "carrot", 1)).Error
                == CommandError.NothingToDeliver;
            requestOneCompleteOk = restCarrot.IsSuccess
                && cornAll.IsSuccess
                && requestOneCompletedEvents == 1
                && doneReward == oneRequest.RewardGold
                && GoldOf(one) - goldBeforeOne == oneRequest.RewardGold
                && one.Rules.Economy.IsRequestCompleted(oneHandle)
                && sameAgainOk;
            requestOneValidateOk = unacceptedOk && cropNotRequestedOk;

            // 库存不足分支单独起一档：玉米 8 → 1 后，剩余需求 4，handIn=4，缺口 3。
            ISimulation shortSim = _factory.CreateNew(_content, new NewGameOptions(now));
            shortSim.Execute(new AcceptRequest("carrot_order"));
            shortSim.DrainEvents();
            shortSim.Execute(new SellCrop("corn", 7));
            CommandResult shortResult = shortSim.Validate(new DeliverRequest("carrot_order", "corn", 9999));
            requestOneShortRequired = shortResult.Required;
            requestOneStockShortOk = !shortResult.IsSuccess
                && shortResult.Error == CommandError.NotEnoughStock
                && shortResult.Required == 3;
        }

        report = "requestOne: validateOk=" + requestOneValidateOk
            + " partialOk=" + requestOnePartialOk
            + " stockShortOk=" + requestOneStockShortOk + "(required " + requestOneShortRequired + ")"
            + " completeOk=" + requestOneCompleteOk + "(events " + requestOneCompletedEvents + ")"
            + " hudOk=" + requestOneHudOk + " [" + requestOneDetail + "]\n";
        return requestOneValidateOk
            && requestOnePartialOk
            && requestOneStockShortOk
            && requestOneCompleteOk
            && requestOneHudOk;
    }
}
