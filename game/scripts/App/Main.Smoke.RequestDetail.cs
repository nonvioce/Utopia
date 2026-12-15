using System;
using System.Collections.Generic;
using System.Text;
using Funfun.Game.Sim;
using Funfun.Game.UI;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 委托详情浮层 smoke：独立新档驱动，结束时重绑原实例，不污染后续断言。
    /// 覆盖委托行内详情入口、11 行只读字段与 Validate 状态同源、接单/交齐前后文案刷新、
    /// 五条关闭路径、互斥/不改状态与纯函数。
    /// </summary>
    private bool RunRequestDetailSmoke(out string report)
    {
        if (_factory is null || _content is null)
        {
            report = "requestdetail[smoke] requests=0 close=False back=False dim=True ok=False\n"
                + "requestdetailDetail: exception=missing factory/content\n";
            return false;
        }

        ISimulation liveSim = _simHost.Simulation;
        ISimulation sim = _factory.CreateNew(
            _content,
            new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        var detail = new StringBuilder();
        bool ok = true;
        int requestCount = sim.Content.Requests.Count;
        bool closeOk = false;
        bool backOk = false;
        bool dimOk = false;
        Control overlay = _hud.GetNode<Control>("RequestDetailOverlay");
        IContent content = sim.Content;

        string CropNameOf(string cropId) =>
            content.Crops.TryGet(cropId, out CropDef? crop, out _)
            && crop is not null
            && !string.IsNullOrEmpty(crop.Name)
                ? crop.Name
                : cropId;

        List<string> RequirementLinesOf(RequestDef definition)
        {
            var lines = new List<string>();
            for (int i = 0; i < definition.Requirements.Count; i++)
            {
                RequestRequirementDef requirement = definition.Requirements[i];
                lines.Add(
                    RequestDetailText.RequirementText(
                        CropNameOf(requirement.Crop),
                        requirement.Units));
            }

            return lines;
        }

        RequestDetailText.DetailRow[] ExpectedRows(RequestDef definition, int handle)
        {
            int progressPercent = sim.Rules.Economy.RequestProgressPercent(handle);
            int remainingMonths = sim.Rules.Economy.RequestRemainingMonths(handle);
            bool completed = sim.Rules.Economy.IsRequestCompleted(handle);
            CommandResult accept = sim.Validate(new AcceptRequest(definition.Id));
            bool canAccept = accept.IsSuccess;
            string acceptError = canAccept ? string.Empty : CommandErrorText.Describe(accept);
            CommandResult deliver = sim.Validate(new DeliverRequestAll(definition.Id));
            bool canDeliver = deliver.IsSuccess;
            string deliverError = canDeliver ? string.Empty : CommandErrorText.Describe(deliver);
            return RequestDetailText.Rows(
                definition,
                RequirementLinesOf(definition),
                progressPercent,
                remainingMonths,
                completed,
                canAccept,
                acceptError,
                canDeliver,
                deliverError);
        }

        bool RowsMatch(RequestDetailText.DetailRow[] expected)
        {
            int count = _hud.RequestDetailRowCount;
            bool match = count == expected.Length;
            for (int i = 0; i < count && i < expected.Length; i++)
            {
                match &= _hud.RequestDetailRowText(i)
                    == expected[i].Label + " " + expected[i].Value;
            }

            return match;
        }

        bool StockMatches(int[] before)
        {
            for (int i = 0; i < before.Length; i++)
            {
                if (sim.Rules.Inventory.CountUnits(i) != before[i])
                {
                    return false;
                }
            }

            return true;
        }

        try
        {
            _simHost.Bind(sim);
            _hud.Bind(_simHost, _world);
            _hud.CloseRequestDetail();
            _hud.CloseRequests();
            _hud.CloseContestDetail();
            _hud.CloseContests();
            _hud.CloseAnimalDetail();
            _hud.CloseShop();
            _hud.CloseRecipeDetail();
            _hud.CloseWorkerDetail();
            _hud.CloseWorkers();
            _hud.CloseVehicleDetail();
            _hud.CloseVehicles();
            _hud.CloseGatherDetail();
            _hud.CloseGathering();
            _hud.CloseTourDetail();
            _hud.CloseTours();
            _hud.CloseTownDetail();
            _hud.CloseTown();
            _hud.CloseSystemPanel();
            _hud.CloseResumePrompt();
            _hud.CloseMods();
            _hud.CloseHelp();
            _hud.CloseStory();
            _hud.CloseWeatherDetail();
            _hud.CloseSkillDetail();
            _hud.CloseSkillShop();
            _hud.OpenActions();

            bool initialOk = !_hud.RequestDetailOpen && !overlay.Visible;
            detail.Append("initial=").Append(initialOk).Append('\n');
            ok &= initialOk;

            content.Requests.TryGet("carrot_order", out RequestDef? carrotDef, out int carrotHandle);
            content.Requests.TryGet("harvest_fair", out RequestDef? harvestDef, out int harvestHandle);

            // —— 委托行内「详情」：农场早餐 11 行只读字段，状态取 Validate ——
            _hud.OpenRequests();
            bool detailEnabled = _hud.RequestDetailEnabled("carrot_order")
                && _hud.RequestDetailEnabled("harvest_fair");
            _hud.PressRequestDetail("carrot_order");
            int carrotRows = _hud.RequestDetailRowCount;
            string carrotText = RequestDetailRowsText(carrotRows);
            string carrotDeliverError = CommandErrorText.Describe(
                sim.Validate(new DeliverRequestAll("carrot_order")));
            bool carrotOk = carrotDef is not null
                && detailEnabled
                && _hud.RequestDetailOpen
                && _hud.RequestPanelOpen
                && overlay.Visible
                && _hud.RequestDetailTitle == "农场早餐"
                && _hud.RequestDetailKind == RequestDetailText.KindText
                && _hud.RequestDetailKind == "委托"
                && carrotRows == 11
                && RowsMatch(ExpectedRows(carrotDef, carrotHandle))
                && carrotText.Contains("状态 待接单", StringComparison.Ordinal)
                && carrotText.Contains(
                    "需求 " + CropNameOf("carrot") + " × 6 · " + CropNameOf("corn") + " × 4",
                    StringComparison.Ordinal)
                && carrotText.Contains("进度 0%", StringComparison.Ordinal)
                && carrotText.Contains("剩余期限 未接单", StringComparison.Ordinal)
                && carrotText.Contains("期限 1 月", StringComparison.Ordinal)
                && carrotText.Contains("奖励 150 金", StringComparison.Ordinal)
                && carrotText.Contains("复接间隔 不复接", StringComparison.Ordinal)
                && carrotText.Contains("上架 开局可接", StringComparison.Ordinal)
                && carrotText.Contains(
                    "说明 早餐店要一批胡萝卜和玉米，接单后一个月内交齐。",
                    StringComparison.Ordinal)
                && carrotText.Contains("接单状态 可接单", StringComparison.Ordinal)
                && carrotDeliverError.Length > 0
                && carrotText.Contains(
                    "交付状态 不可交付 · " + carrotDeliverError,
                    StringComparison.Ordinal);
            detail.Append("carrotOk=").Append(carrotOk)
                .Append(" title=").Append(_hud.RequestDetailTitle)
                .Append(" kind=").Append(_hud.RequestDetailKind)
                .Append(" rows=").Append(carrotRows).Append('\n');
            AppendRequestDetailRows(detail, "carrotRow", carrotRows);
            ok &= carrotOk;

            // —— 不关面板/浮层切到丰收集市：字段随委托切换 ——
            _hud.PressRequestDetail("harvest_fair");
            int harvestRows = _hud.RequestDetailRowCount;
            string harvestText = RequestDetailRowsText(harvestRows);
            bool harvestOk = harvestDef is not null
                && _hud.RequestDetailOpen
                && _hud.RequestPanelOpen
                && overlay.Visible
                && _hud.RequestDetailTitle == "丰收集市"
                && _hud.RequestDetailKind == RequestDetailText.KindText
                && harvestRows == 11
                && RowsMatch(ExpectedRows(harvestDef, harvestHandle))
                && harvestText.Contains("状态 待接单", StringComparison.Ordinal)
                && harvestText.Contains(
                    "需求 " + CropNameOf("pumpkin") + " × 3 · " + CropNameOf("tomato") + " × 6",
                    StringComparison.Ordinal)
                && harvestText.Contains("进度 0%", StringComparison.Ordinal)
                && harvestText.Contains("剩余期限 未接单", StringComparison.Ordinal)
                && harvestText.Contains("期限 2 月", StringComparison.Ordinal)
                && harvestText.Contains("奖励 220 金", StringComparison.Ordinal)
                && harvestText.Contains("复接间隔 不复接", StringComparison.Ordinal)
                && harvestText.Contains("上架 开局可接", StringComparison.Ordinal)
                && harvestText.Contains(
                    "说明 " + harvestDef.Comment,
                    StringComparison.Ordinal)
                && harvestText.Contains("接单状态 可接单", StringComparison.Ordinal);
            detail.Append("harvestOk=").Append(harvestOk)
                .Append(" title=").Append(_hud.RequestDetailTitle)
                .Append(" rows=").Append(harvestRows).Append('\n');
            AppendRequestDetailRows(detail, "harvestRow", harvestRows);
            ok &= harvestOk;

            // —— 走契约命令接单/交齐：状态、进度、剩余期限与 Validate 文案刷新 ——
            _simHost.TryAcceptRequest("carrot_order");
            _hud.PressRequestDetail("carrot_order");
            int acceptedRows = _hud.RequestDetailRowCount;
            string acceptedText = RequestDetailRowsText(acceptedRows);
            string acceptedAcceptError = CommandErrorText.Describe(
                sim.Validate(new AcceptRequest("carrot_order")));
            bool acceptedOk = carrotDef is not null
                && _hud.RequestDetailOpen
                && acceptedRows == 11
                && RowsMatch(ExpectedRows(carrotDef, carrotHandle))
                && acceptedText.Contains("状态 进行中", StringComparison.Ordinal)
                && acceptedText.Contains("进度 0%", StringComparison.Ordinal)
                && acceptedText.Contains("剩余期限 1 月", StringComparison.Ordinal)
                && acceptedAcceptError.Length > 0
                && acceptedText.Contains(
                    "接单状态 不可接单 · " + acceptedAcceptError,
                    StringComparison.Ordinal)
                && acceptedText.Contains("交付状态 可交付", StringComparison.Ordinal);
            detail.Append("acceptedOk=").Append(acceptedOk)
                .Append(" accept=").Append(_hud.RequestDetailRowText(9))
                .Append(" deliver=").Append(_hud.RequestDetailRowText(10)).Append('\n');
            AppendRequestDetailRows(detail, "acceptedRow", acceptedRows);
            ok &= acceptedOk;

            _simHost.TryDeliverRequestAll("carrot_order");
            _hud.PressRequestDetail("carrot_order");
            int deliveredRows = _hud.RequestDetailRowCount;
            string deliveredText = RequestDetailRowsText(deliveredRows);
            string deliveredAcceptError = CommandErrorText.Describe(
                sim.Validate(new AcceptRequest("carrot_order")));
            string deliveredDeliverError = CommandErrorText.Describe(
                sim.Validate(new DeliverRequestAll("carrot_order")));
            bool deliveredOk = carrotDef is not null
                && _hud.RequestDetailOpen
                && deliveredRows == 11
                && RowsMatch(ExpectedRows(carrotDef, carrotHandle))
                && deliveredText.Contains("状态 已完成", StringComparison.Ordinal)
                && deliveredText.Contains("进度 100%", StringComparison.Ordinal)
                && deliveredText.Contains("剩余期限 已交齐", StringComparison.Ordinal)
                && deliveredAcceptError.Length > 0
                && deliveredText.Contains(
                    "接单状态 不可接单 · " + deliveredAcceptError,
                    StringComparison.Ordinal)
                && deliveredDeliverError.Length > 0
                && deliveredText.Contains(
                    "交付状态 不可交付 · " + deliveredDeliverError,
                    StringComparison.Ordinal);
            detail.Append("deliveredOk=").Append(deliveredOk)
                .Append(" accept=").Append(_hud.RequestDetailRowText(9))
                .Append(" deliver=").Append(_hud.RequestDetailRowText(10)).Append('\n');
            AppendRequestDetailRows(detail, "deliveredRow", deliveredRows);
            ok &= deliveredOk;

            // —— 重复打开幂等：只换内容，不重复初始化 ——
            _hud.PressRequestDetail("carrot_order");
            _hud.PressRequestDetail("carrot_order");
            int repeatRows = _hud.RequestDetailRowCount;
            bool repeatOk = carrotDef is not null
                && _hud.RequestDetailOpen
                && _hud.RequestPanelOpen
                && overlay.Visible
                && _hud.RequestDetailTitle == "农场早餐"
                && repeatRows == 11
                && RowsMatch(ExpectedRows(carrotDef, carrotHandle));
            detail.Append("repeatOk=").Append(repeatOk).Append('\n');
            ok &= repeatOk;

            // —— 五条关闭路径：关闭按钮 / 返回键 / 点遮罩 / 切 tab / 关面板 ——
            _hud.CloseStory();
            _hud.PressRequestDetailClose();
            closeOk = !_hud.RequestDetailOpen && _hud.RequestPanelOpen && !overlay.Visible;

            _hud.CloseStory();
            _hud.PressRequestDetail("carrot_order");
            bool backConsumed = _hud.TryHandleBack();
            backOk = backConsumed
                && !_hud.RequestDetailOpen
                && _hud.RequestPanelOpen
                && !overlay.Visible;

            _hud.PressRequestDetail("carrot_order");
            _hud.PressRequestDetailBackdrop();
            dimOk = !_hud.RequestDetailOpen && _hud.RequestPanelOpen && !overlay.Visible;

            _hud.PressRequestDetail("carrot_order");
            _hud.OpenWarehouse();
            bool modeCloseOk = !_hud.RequestDetailOpen && !overlay.Visible;

            _hud.OpenRequests();
            _hud.PressRequestDetail("carrot_order");
            _hud.CloseRequests();
            bool requestsCloseOk = !_hud.RequestDetailOpen && !overlay.Visible;
            detail.Append("close=").Append(closeOk)
                .Append(" back=").Append(backOk)
                .Append(" dim=").Append(dimOk)
                .Append(" mode=").Append(modeCloseOk)
                .Append(" requests=").Append(requestsCloseOk).Append('\n');
            ok &= closeOk && backOk && dimOk && modeCloseOk && requestsCloseOk;

            // —— 互斥/不穿透：委托面板未开、未知 id / 空 id 不打开；切面板收起；不改模拟状态 ——
            _hud.OpenActions();
            _hud.OpenRequestDetail("carrot_order");
            bool closedPanelOk = !_hud.RequestDetailOpen && !overlay.Visible;
            _hud.OpenRequests();
            _hud.OpenRequestDetail("no_such_request");
            _hud.OpenRequestDetail(string.Empty);
            _hud.PressRequestDetail("no_such_request");
            bool unknownIdOk = !_hud.RequestDetailOpen && !overlay.Visible;

            _hud.PressRequestDetail("carrot_order");
            bool detailBeforeGathering = _hud.RequestDetailOpen;
            _hud.OpenGathering();
            bool mutexGatheringOk = detailBeforeGathering
                && !_hud.RequestDetailOpen
                && !overlay.Visible
                && _hud.GatherPanelOpen;
            _hud.CloseGathering();

            int plotValue = FindBackKeyPlotValue(sim);
            _world.SelectPlot(plotValue);
            _hud.OpenRequests();
            long stateGold = GoldOf(sim);
            long stateTick = sim.Tick;
            bool statePaused = sim.IsPaused;
            int stateSpeed = sim.Speed;
            int stateSelection = _world.SelectedPlot;
            int cropCount = content.Crops.Count;
            var stockBefore = new int[cropCount];
            for (int i = 0; i < cropCount; i++)
            {
                stockBefore[i] = sim.Rules.Inventory.CountUnits(i);
            }

            _hud.PressRequestDetail("carrot_order");
            _hud.PressRequestDetail("harvest_fair");
            bool stateOk = _hud.RequestDetailOpen
                && _hud.RequestPanelOpen
                && GoldOf(sim) == stateGold
                && sim.Tick == stateTick
                && sim.IsPaused == statePaused
                && sim.Speed == stateSpeed
                && _world.SelectedPlot == stateSelection
                && StockMatches(stockBefore);
            _hud.CloseRequestDetail();
            _hud.CloseRequests();
            _hud.OpenActions();
            detail.Append("closedPanel=").Append(closedPanelOk)
                .Append(" unknownId=").Append(unknownIdOk)
                .Append(" state=").Append(stateOk)
                .Append(" mutexGathering=").Append(mutexGatheringOk).Append('\n');
            ok &= closedPanelOk && unknownIdOk && stateOk && mutexGatheringOk;

            // —— 纯函数：探针定义 / 空值回退 / 状态文案 ——
            var probeDef = new RequestDef
            {
                Id = "probe_request",
                Name = "探针委托",
                Requirements = [],
                Months = 0,
                RewardGold = 0,
                AvailableAtStart = false,
                AvailableMonth = 0,
                RepeatMonths = 0,
                Comment = string.Empty,
            };
            RequestDetailText.DetailRow[] probeRows = RequestDetailText.Rows(
                probeDef,
                Array.Empty<string>(),
                progressPercent: 0,
                remainingMonths: 0,
                completed: false,
                canAccept: true,
                acceptError: string.Empty,
                canDeliver: false,
                deliverError: string.Empty);
            bool probeOk = probeRows.Length == 11
                && probeRows[0].Label + " " + probeRows[0].Value == "状态 待接单"
                && probeRows[1].Label + " " + probeRows[1].Value == "需求 无"
                && probeRows[2].Label + " " + probeRows[2].Value == "进度 0%"
                && probeRows[3].Label + " " + probeRows[3].Value == "剩余期限 未接单"
                && probeRows[4].Label + " " + probeRows[4].Value == "期限 0 月"
                && probeRows[5].Label + " " + probeRows[5].Value == "奖励 0 金"
                && probeRows[6].Label + " " + probeRows[6].Value == "复接间隔 不复接"
                && probeRows[7].Label + " " + probeRows[7].Value == "上架 第 0 月开放"
                && probeRows[8].Label + " " + probeRows[8].Value == "说明 无"
                && probeRows[9].Label + " " + probeRows[9].Value == "接单状态 可接单"
                && probeRows[10].Label + " " + probeRows[10].Value == "交付状态 不可交付"
                && RequestDetailText.RequirementText(string.Empty, 2) == "无"
                && RequestDetailText.RequirementText("胡萝卜", 0) == "无"
                && RequestDetailText.RequirementText("胡萝卜", 6) == "胡萝卜 × 6"
                && RequestDetailText.RequirementsText(Array.Empty<string>()) == "无"
                && RequestDetailText.RequirementsText(new[] { "胡萝卜 × 6", "玉米 × 4" })
                    == "胡萝卜 × 6 · 玉米 × 4"
                && RequestDetailText.RequirementsText(new[] { string.Empty, " ", "无" }) == "无"
                && RequestDetailText.ProgressText(0) == "0%"
                && RequestDetailText.ProgressText(100) == "100%"
                && RequestDetailText.MonthsText(1) == "1 月"
                && RequestDetailText.RewardText(150) == "150 金"
                && RequestDetailText.RepeatText(0) == "不复接"
                && RequestDetailText.RepeatText(2) == "2 个月"
                && RequestDetailText.AvailabilityText(true, 0) == "开局可接"
                && RequestDetailText.AvailabilityText(false, 3) == "第 3 月开放"
                && RequestDetailText.CommentText(string.Empty) == "无"
                && RequestDetailText.CommentText("x") == "x"
                && RequestDetailText.RemainingMonthsText(0, false, false) == "已到期"
                && RequestDetailText.RemainingMonthsText(1, false, false) == "1 月"
                && RequestDetailText.RemainingMonthsText(0, true, false) == "未接单"
                && RequestDetailText.RemainingMonthsText(0, false, true) == "已交齐"
                && RequestDetailText.StatusText(true, false, 0) == "待接单"
                && RequestDetailText.StatusText(false, true, 0) == "已完成"
                && RequestDetailText.StatusText(false, false, 1) == "进行中"
                && RequestDetailText.StatusText(false, false, 0) == "不可接单"
                && RequestDetailText.AcceptStatusText(true, string.Empty) == "可接单"
                && RequestDetailText.AcceptStatusText(false, "这条委托现在不能接")
                    == "不可接单 · 这条委托现在不能接"
                && RequestDetailText.AcceptStatusText(false, string.Empty) == "不可接单"
                && RequestDetailText.DeliverStatusText(true, string.Empty) == "可交付"
                && RequestDetailText.DeliverStatusText(false, "先接这条委托")
                    == "不可交付 · 先接这条委托"
                && RequestDetailText.DeliverStatusText(false, string.Empty) == "不可交付";
            detail.Append("pure probe=").Append(probeOk).Append('\n');
            ok &= probeOk;
        }
        catch (Exception exception)
        {
            ok = false;
            detail.Append("exception=").Append(exception.Message).Append('\n');
        }
        finally
        {
            _hud.CloseRequestDetail();
            _hud.CloseRequests();
            _hud.CloseContestDetail();
            _hud.CloseContests();
            _hud.CloseAnimalDetail();
            _hud.CloseShop();
            _hud.CloseRecipeDetail();
            _hud.CloseWorkerDetail();
            _hud.CloseWorkers();
            _hud.CloseVehicleDetail();
            _hud.CloseVehicles();
            _hud.CloseGatherDetail();
            _hud.CloseGathering();
            _hud.CloseTourDetail();
            _hud.CloseTours();
            _hud.CloseTown();
            _world.ClearSelection();
            _hud.ClearSelection();
            _simHost.Bind(liveSim);
            _hud.Bind(_simHost, _world);
            _hud.OpenActions();
        }

        report = "requestdetail[smoke] requests=" + requestCount
            + " close=" + closeOk
            + " back=" + backOk
            + " dim=" + dimOk
            + " ok=" + ok + "\n"
            + "requestdetailDetail: " + detail.ToString().TrimEnd('\n')
            + "\n";
        return ok;
    }

    private string RequestDetailRowsText(int count)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            builder.Append(_hud.RequestDetailRowText(i)).Append('\n');
        }

        return builder.ToString();
    }

    private void AppendRequestDetailRows(StringBuilder builder, string prefix, int count)
    {
        for (int i = 0; i < count; i++)
        {
            builder.Append(prefix).Append(i).Append(": ")
                .Append(_hud.RequestDetailRowText(i)).Append('\n');
        }
    }
}
