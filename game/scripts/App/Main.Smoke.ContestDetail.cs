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
    /// 评鉴详情浮层 smoke：独立新档驱动，结束时重绑原实例，不污染后续断言。
    /// 覆盖评鉴行内详情入口、12 行只读字段与 Validate 状态同源、报名/提交前后文案刷新、
    /// 三条关闭路径、互斥/不改状态与纯函数。
    /// </summary>
    private bool RunContestDetailSmoke(out string report)
    {
        if (_factory is null || _content is null)
        {
            report = "contestdetail[smoke] contests=0 close=False back=False dim=True ok=False\n"
                + "contestdetailDetail: exception=missing factory/content\n";
            return false;
        }

        ISimulation liveSim = _simHost.Simulation;
        ISimulation sim = _factory.CreateNew(
            _content,
            new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        var detail = new StringBuilder();
        bool ok = true;
        int contestCount = sim.Content.Contests.Count;
        bool closeOk = false;
        bool backOk = false;
        bool dimOk = false;
        Control overlay = _hud.GetNode<Control>("ContestDetailOverlay");
        IContent content = sim.Content;

        string CropNameOf(string cropId) =>
            content.Crops.TryGet(cropId, out CropDef? crop, out _)
            && crop is not null
            && !string.IsNullOrEmpty(crop.Name)
                ? crop.Name
                : cropId;

        ContestDetailText.DetailRow[] ExpectedRows(ContestDef definition)
        {
            CommandResult enter = sim.Validate(new EnterContest(definition.Id));
            bool canEnter = enter.IsSuccess;
            string enterError = canEnter ? string.Empty : CommandErrorText.Describe(enter);
            CommandResult submit = sim.Validate(new SubmitContest(definition.Id));
            bool canSubmit = submit.IsSuccess;
            string submitError = canSubmit ? string.Empty : CommandErrorText.Describe(submit);
            return ContestDetailText.Rows(
                definition,
                CropNameOf(definition.Crop),
                canEnter,
                enterError,
                canSubmit,
                submitError);
        }

        bool RowsMatch(ContestDetailText.DetailRow[] expected)
        {
            int count = _hud.ContestDetailRowCount;
            bool match = count == expected.Length;
            for (int i = 0; i < count && i < expected.Length; i++)
            {
                match &= _hud.ContestDetailRowText(i)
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

            bool initialOk = !_hud.ContestDetailOpen && !overlay.Visible;
            detail.Append("initial=").Append(initialOk).Append('\n');
            ok &= initialOk;

            content.Contests.TryGet("egg_show", out ContestDef? eggDef, out _);
            content.Contests.TryGet("berry_show", out ContestDef? berryDef, out _);

            // —— 评鉴行内「详情」：鲜蛋品鉴 12 行只读字段，状态取 Validate ——
            _hud.OpenContests();
            bool detailEnabled = _hud.ContestDetailEnabled("egg_show")
                && _hud.ContestDetailEnabled("berry_show");
            _hud.PressContestDetail("egg_show");
            int eggRows = _hud.ContestDetailRowCount;
            string eggText = ContestDetailRowsText(eggRows);
            string eggSubmitError = CommandErrorText.Describe(
                sim.Validate(new SubmitContest("egg_show")));
            bool eggOk = eggDef is not null
                && detailEnabled
                && _hud.ContestDetailOpen
                && _hud.ContestsPanelOpen
                && overlay.Visible
                && _hud.ContestDetailTitle == "鲜蛋品鉴"
                && _hud.ContestDetailKind == ContestDetailText.KindText
                && _hud.ContestDetailKind == "评鉴"
                && eggRows == 12
                && RowsMatch(ExpectedRows(eggDef))
                && eggText.Contains("参赛 鸡蛋 × 2", StringComparison.Ordinal)
                && eggText.Contains("报名费 20 金", StringComparison.Ordinal)
                && eggText.Contains("头名奖金 220 金", StringComparison.Ordinal)
                && eggText.Contains(
                    "二三名奖金 亚军 6000 · 季军 3000（万分比）",
                    StringComparison.Ordinal)
                && eggText.Contains("每单位得分 25", StringComparison.Ordinal)
                && eggText.Contains("品质加成 2000（万分比）", StringComparison.Ordinal)
                && eggText.Contains("获奖线 60", StringComparison.Ordinal)
                && eggText.Contains("夺冠加成 售价 25% · 人气 3%", StringComparison.Ordinal)
                && eggText.Contains("对手 2 人 · 底分 40 · 浮动 8", StringComparison.Ordinal)
                && eggText.Contains("计分方式 四维口味之和", StringComparison.Ordinal)
                && eggText.Contains("报名状态 可报名", StringComparison.Ordinal)
                && eggSubmitError.Length > 0
                && eggText.Contains(
                    "提交状态 不可提交 · " + eggSubmitError,
                    StringComparison.Ordinal);
            detail.Append("eggOk=").Append(eggOk)
                .Append(" title=").Append(_hud.ContestDetailTitle)
                .Append(" kind=").Append(_hud.ContestDetailKind)
                .Append(" rows=").Append(eggRows).Append('\n');
            AppendContestDetailRows(detail, "eggRow", eggRows);
            ok &= eggOk;

            // —— 不关面板/浮层切到草莓品鉴会：字段随赛事切换 ——
            _hud.PressContestDetail("berry_show");
            int berryRows = _hud.ContestDetailRowCount;
            string berryText = ContestDetailRowsText(berryRows);
            bool berryOk = berryDef is not null
                && _hud.ContestDetailOpen
                && _hud.ContestsPanelOpen
                && overlay.Visible
                && _hud.ContestDetailTitle == "草莓品鉴会"
                && _hud.ContestDetailKind == ContestDetailText.KindText
                && berryRows == 12
                && RowsMatch(ExpectedRows(berryDef))
                && berryText.Contains(
                    "参赛 " + CropNameOf(berryDef.Crop) + " × 2",
                    StringComparison.Ordinal)
                && berryText.Contains("报名费 10 金", StringComparison.Ordinal)
                && berryText.Contains("头名奖金 180 金", StringComparison.Ordinal)
                && berryText.Contains(
                    "二三名奖金 亚军 6000 · 季军 3000（万分比）",
                    StringComparison.Ordinal)
                && berryText.Contains("每单位得分 30", StringComparison.Ordinal)
                && berryText.Contains("品质加成 0（万分比）", StringComparison.Ordinal)
                && berryText.Contains("获奖线 80", StringComparison.Ordinal)
                && berryText.Contains("夺冠加成 售价 3% · 人气 2%", StringComparison.Ordinal)
                && berryText.Contains("对手 1 人 · 底分 90 · 浮动 5", StringComparison.Ordinal);
            detail.Append("berryOk=").Append(berryOk)
                .Append(" title=").Append(_hud.ContestDetailTitle)
                .Append(" rows=").Append(berryRows).Append('\n');
            AppendContestDetailRows(detail, "berryRow", berryRows);
            ok &= berryOk;

            // —— 走契约命令报名/提交：报名状态/提交状态随 Validate 刷新 ——
            _hud.PressContestEnter("egg_show");
            _hud.PressContestDetail("egg_show");
            int enteredRows = _hud.ContestDetailRowCount;
            string enteredText = ContestDetailRowsText(enteredRows);
            string enteredEnterError = CommandErrorText.Describe(
                sim.Validate(new EnterContest("egg_show")));
            bool enteredOk = eggDef is not null
                && _hud.ContestDetailOpen
                && enteredRows == 12
                && RowsMatch(ExpectedRows(eggDef))
                && enteredEnterError.Length > 0
                && enteredText.Contains(
                    "报名状态 不可报名 · " + enteredEnterError,
                    StringComparison.Ordinal)
                && enteredText.Contains("提交状态 可提交", StringComparison.Ordinal);
            detail.Append("enteredOk=").Append(enteredOk)
                .Append(" enter=").Append(_hud.ContestDetailRowText(10))
                .Append(" submit=").Append(_hud.ContestDetailRowText(11)).Append('\n');
            ok &= enteredOk;

            _hud.PressContestSubmit("egg_show");
            _hud.PressContestDetail("egg_show");
            int judgedRows = _hud.ContestDetailRowCount;
            string judgedText = ContestDetailRowsText(judgedRows);
            string judgedEnterError = CommandErrorText.Describe(
                sim.Validate(new EnterContest("egg_show")));
            string judgedSubmitError = CommandErrorText.Describe(
                sim.Validate(new SubmitContest("egg_show")));
            bool judgedOk = eggDef is not null
                && _hud.ContestDetailOpen
                && judgedRows == 12
                && RowsMatch(ExpectedRows(eggDef))
                && judgedEnterError.Length > 0
                && judgedText.Contains(
                    "报名状态 不可报名 · " + judgedEnterError,
                    StringComparison.Ordinal)
                && judgedText.Contains(
                    "提交状态 不可提交 · " + judgedSubmitError,
                    StringComparison.Ordinal);
            detail.Append("judgedOk=").Append(judgedOk)
                .Append(" enter=").Append(_hud.ContestDetailRowText(10))
                .Append(" submit=").Append(_hud.ContestDetailRowText(11)).Append('\n');
            ok &= judgedOk;

            // —— 重复打开幂等：只换内容，不重复初始化 ——
            _hud.PressContestDetail("egg_show");
            _hud.PressContestDetail("egg_show");
            int repeatRows = _hud.ContestDetailRowCount;
            bool repeatOk = eggDef is not null
                && _hud.ContestDetailOpen
                && _hud.ContestsPanelOpen
                && overlay.Visible
                && _hud.ContestDetailTitle == "鲜蛋品鉴"
                && repeatRows == 12
                && RowsMatch(ExpectedRows(eggDef));
            detail.Append("repeatOk=").Append(repeatOk).Append('\n');
            ok &= repeatOk;

            // —— 三条关闭路径：关闭按钮 / 返回键 / 点遮罩；切 tab 与关面板也收起 ——
            _hud.CloseStory();
            _hud.PressContestDetailClose();
            closeOk = !_hud.ContestDetailOpen && _hud.ContestsPanelOpen && !overlay.Visible;

            _hud.CloseStory();
            _hud.PressContestDetail("egg_show");
            bool backConsumed = _hud.TryHandleBack();
            backOk = backConsumed
                && !_hud.ContestDetailOpen
                && _hud.ContestsPanelOpen
                && !overlay.Visible;

            _hud.PressContestDetail("egg_show");
            _hud.PressContestDetailBackdrop();
            dimOk = !_hud.ContestDetailOpen && _hud.ContestsPanelOpen && !overlay.Visible;

            _hud.PressContestDetail("egg_show");
            _hud.OpenWarehouse();
            bool modeCloseOk = !_hud.ContestDetailOpen && !overlay.Visible;

            _hud.OpenContests();
            _hud.PressContestDetail("egg_show");
            _hud.CloseContests();
            bool contestsCloseOk = !_hud.ContestDetailOpen && !overlay.Visible;
            detail.Append("close=").Append(closeOk)
                .Append(" back=").Append(backOk)
                .Append(" dim=").Append(dimOk)
                .Append(" mode=").Append(modeCloseOk)
                .Append(" contests=").Append(contestsCloseOk).Append('\n');
            ok &= closeOk && backOk && dimOk && modeCloseOk && contestsCloseOk;

            // —— 互斥/不穿透：评鉴面板未开、未知 id / 空 id 不打开；切面板收起；不改模拟状态 ——
            _hud.OpenActions();
            _hud.OpenContestDetail("egg_show");
            bool closedPanelOk = !_hud.ContestDetailOpen && !overlay.Visible;
            _hud.OpenContests();
            _hud.OpenContestDetail("no_such_contest");
            _hud.OpenContestDetail(string.Empty);
            _hud.PressContestDetail("no_such_contest");
            bool unknownIdOk = !_hud.ContestDetailOpen && !overlay.Visible;

            _hud.PressContestDetail("egg_show");
            bool detailBeforeGathering = _hud.ContestDetailOpen;
            _hud.OpenGathering();
            bool mutexGatheringOk = detailBeforeGathering
                && !_hud.ContestDetailOpen
                && !overlay.Visible
                && _hud.GatherPanelOpen;
            _hud.CloseGathering();

            int plotValue = FindBackKeyPlotValue(sim);
            _world.SelectPlot(plotValue);
            _hud.OpenContests();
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

            _hud.PressContestDetail("egg_show");
            _hud.PressContestDetail("berry_show");
            bool stateOk = _hud.ContestDetailOpen
                && _hud.ContestsPanelOpen
                && GoldOf(sim) == stateGold
                && sim.Tick == stateTick
                && sim.IsPaused == statePaused
                && sim.Speed == stateSpeed
                && _world.SelectedPlot == stateSelection
                && StockMatches(stockBefore);
            _hud.CloseContestDetail();
            _hud.CloseContests();
            _hud.OpenActions();
            detail.Append("closedPanel=").Append(closedPanelOk)
                .Append(" unknownId=").Append(unknownIdOk)
                .Append(" state=").Append(stateOk)
                .Append(" mutexGathering=").Append(mutexGatheringOk).Append('\n');
            ok &= closedPanelOk && unknownIdOk && stateOk && mutexGatheringOk;

            // —— 纯函数：探针定义 / 空值回退 / 类型 / 状态 ——
            var probeDef = new ContestDef
            {
                Id = "probe_contest",
                Name = "探针评鉴",
                Crop = string.Empty,
                RequiredUnits = 0,
                EntryFee = 0,
                PrizeGold = 0,
                ScorePerUnit = 0,
                QualityBonusBp = 0,
                MinScore = 0,
                SecondPrizeBp = 0,
                ThirdPrizeBp = 0,
                PriceBonusPercent = 0,
                PopularBonusPercent = 0,
                Type = ContestType.Element7,
                RivalCount = 0,
                RivalBaseScore = 0,
                RivalSpread = 0,
                Source = string.Empty,
            };
            ContestDetailText.DetailRow[] probeRows = ContestDetailText.Rows(
                probeDef,
                cropName: string.Empty,
                canEnter: false,
                enterError: string.Empty,
                canSubmit: false,
                submitError: string.Empty);
            bool probeOk = probeRows.Length == 12
                && probeRows[0].Label + " " + probeRows[0].Value == "参赛 无"
                && probeRows[1].Label + " " + probeRows[1].Value == "报名费 0 金"
                && probeRows[2].Label + " " + probeRows[2].Value == "头名奖金 0 金"
                && probeRows[3].Label + " " + probeRows[3].Value
                    == "二三名奖金 亚军 0 · 季军 0（万分比）"
                && probeRows[4].Label + " " + probeRows[4].Value == "每单位得分 0"
                && probeRows[5].Label + " " + probeRows[5].Value == "品质加成 0（万分比）"
                && probeRows[6].Label + " " + probeRows[6].Value == "获奖线 0"
                && probeRows[7].Label + " " + probeRows[7].Value == "夺冠加成 售价 0% · 人气 0%"
                && probeRows[8].Label + " " + probeRows[8].Value == "对手 0 人 · 底分 0 · 浮动 0"
                && probeRows[9].Label + " " + probeRows[9].Value == "计分方式 元素·口感"
                && probeRows[10].Label + " " + probeRows[10].Value == "报名状态 不可报名"
                && probeRows[11].Label + " " + probeRows[11].Value == "提交状态 不可提交"
                && ContestDetailText.StockText(string.Empty, 2) == "无"
                && ContestDetailText.StockText("鸡蛋", 0) == "无"
                && ContestDetailText.StockText("鸡蛋", 2) == "鸡蛋 × 2"
                && ContestDetailText.TypeText(ContestType.TasteSum) == "四维口味之和"
                && ContestDetailText.TypeText(ContestType.TasteSumAlt) == "四维口味之和"
                && ContestDetailText.TypeText(ContestType.Taste2) == "香气"
                && ContestDetailText.TypeText(ContestType.Taste3) == "外观"
                && ContestDetailText.TypeText(ContestType.Element0) == "元素·甜"
                && ContestDetailText.EnterStatusText(true, string.Empty) == "可报名"
                && ContestDetailText.EnterStatusText(false, "这个赛事还没开放")
                    == "不可报名 · 这个赛事还没开放"
                && ContestDetailText.SubmitStatusText(false, string.Empty) == "不可提交";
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

        report = "contestdetail[smoke] contests=" + contestCount
            + " close=" + closeOk
            + " back=" + backOk
            + " dim=" + dimOk
            + " ok=" + ok + "\n"
            + "contestdetailDetail: " + detail.ToString().TrimEnd('\n')
            + "\n";
        return ok;
    }

    private string ContestDetailRowsText(int count)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            builder.Append(_hud.ContestDetailRowText(i)).Append('\n');
        }

        return builder.ToString();
    }

    private void AppendContestDetailRows(StringBuilder builder, string prefix, int count)
    {
        for (int i = 0; i < count; i++)
        {
            builder.Append(prefix).Append(i).Append(": ")
                .Append(_hud.ContestDetailRowText(i)).Append('\n');
        }
    }
}
