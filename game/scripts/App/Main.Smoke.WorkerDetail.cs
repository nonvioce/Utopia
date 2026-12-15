using System;
using System.Collections.Generic;
using System.Text;
using Funfun.Game.UI;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 工人详情浮层 smoke：独立新档驱动，结束时重绑原实例，不污染后续断言。
    /// 覆盖行内详情入口、内容与状态同源、雇佣/装备后刷新、三条关闭路径、
    /// 互斥/不改状态与纯函数。
    /// </summary>
    private bool RunWorkerDetailSmoke(out string report)
    {
        if (_factory is null || _content is null)
        {
            report = "workerdetail[smoke] workers=0 close=False back=False dim=True ok=False\n";
            return false;
        }

        ISimulation liveSim = _simHost.Simulation;
        ISimulation sim = _factory.CreateNew(
            _content,
            new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        var detail = new StringBuilder();
        bool ok = true;
        int workers = sim.Content.Workers.Count;
        bool closeOk = false;
        bool backOk = false;
        bool dimOk = false;
        Control overlay = _hud.GetNode<Control>("WorkerDetailOverlay");
        IContent content = sim.Content;

        bool TryFindWorker(int handle, out EntityId entity, out Worker state)
        {
            foreach (EntityId candidate in sim.World.EntitiesWith<Worker>())
            {
                if (sim.World.TryGet(candidate, out Worker candidateState)
                    && candidateState.WorkerHandle == handle)
                {
                    entity = candidate;
                    state = candidateState;
                    return true;
                }
            }

            entity = default;
            state = default;
            return false;
        }

        int CountWorkers()
        {
            int count = 0;
            foreach (EntityId _ in sim.World.EntitiesWith<Worker>())
            {
                count++;
            }

            return count;
        }

        string LunchCropName(WorkerDef definition)
        {
            if (string.IsNullOrEmpty(definition.LunchCrop))
            {
                return string.Empty;
            }

            return content.Crops.TryGet(
                    definition.LunchCrop,
                    out CropDef? crop,
                    out _)
                && crop is not null
                ? crop.Name ?? string.Empty
                : definition.LunchCrop;
        }

        WorkerDetailText.DetailRow[] ExpectedRows(WorkerDef definition, int handle)
        {
            if (!TryFindWorker(handle, out _, out Worker state))
            {
                return WorkerDetailText.Rows(
                    definition,
                    LunchCropName(definition),
                    owned: false,
                    power: 0,
                    brain: 0,
                    satisfaction: 0,
                    stamina: 0,
                    staminaMax: 0,
                    activity: WorkerActivity.Idle,
                    task: WorkKind.None,
                    gridX: -1,
                    gridY: -1,
                    plotValue: 0,
                    hasEquipment: false,
                    equipmentName: string.Empty,
                    equipmentBonusBp: 0);
            }

            bool hasEquipment = state.EquipmentHandle >= 0
                && content.Equipment.Contains(state.EquipmentHandle);
            string equipmentName = hasEquipment
                ? content.Equipment[state.EquipmentHandle].Name ?? string.Empty
                : string.Empty;
            int equipmentBonusBp = hasEquipment ? state.WorkBonusBp : 0;
            return WorkerDetailText.Rows(
                definition,
                LunchCropName(definition),
                owned: true,
                state.Power,
                state.Brain,
                state.Satisfaction,
                state.Stamina,
                state.StaminaMax,
                state.Activity,
                state.Task,
                state.GridX,
                state.GridY,
                state.Plot.Value,
                hasEquipment,
                equipmentName,
                equipmentBonusBp);
        }

        bool RowsMatch(WorkerDetailText.DetailRow[] expected)
        {
            int count = _hud.WorkerDetailRowCount;
            bool match = count == expected.Length;
            for (int i = 0; i < count && i < expected.Length; i++)
            {
                match &= _hud.WorkerDetailRowText(i)
                    == expected[i].Label + " " + expected[i].Value;
            }

            return match;
        }

        try
        {
            _simHost.Bind(sim);
            _hud.Bind(_simHost, _world);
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

            bool initialOk = !_hud.WorkerDetailOpen && !overlay.Visible;
            detail.Append("initial=").Append(initialOk).Append('\n');
            ok &= initialOk;

            // dev 新档自带 2 农夫 + 1 机器人；先解雇全部，覆盖「未拥有 7 行」路径。
            var starters = new List<EntityId>();
            foreach (EntityId starter in sim.World.EntitiesWith<Worker>())
            {
                starters.Add(starter);
            }

            for (int i = 0; i < starters.Count; i++)
            {
                _simHost.TryFireWorker(starters[i].Value);
            }

            content.Workers.TryGet("farmer", out WorkerDef? farmerDef, out int farmerHandle);
            content.Workers.TryGet("farmer_strong", out WorkerDef? strongDef, out int strongHandle);
            content.Workers.TryGet("robot", out WorkerDef? robotDef, out int robotHandle);
            string cornName = content.Crops.TryGet("corn", out CropDef? cornCrop, out _)
                && cornCrop is not null
                ? cornCrop.Name ?? string.Empty
                : string.Empty;

            // —— 农夫（新档未拥有）：7 行只读字段 ——
            _hud.OpenWorkers();
            bool farmerDetailEnabled = _hud.WorkerDetailEnabled("farmer");
            WorkerDetailText.DetailRow[] farmerExpected =
                farmerDef is null || farmerHandle < 0
                    ? Array.Empty<WorkerDetailText.DetailRow>()
                    : ExpectedRows(farmerDef, farmerHandle);
            _hud.PressWorkerDetail("farmer");
            int farmerRows = _hud.WorkerDetailRowCount;
            string farmerText = WorkerDetailRowsText(farmerRows);
            bool farmerOk = farmerDef is not null
                && farmerDetailEnabled
                && _hud.WorkerDetailOpen
                && _hud.WorkerPanelOpen
                && overlay.Visible
                && farmerDef.Name == "农夫"
                && _hud.WorkerDetailTitle == farmerDef.Name
                && _hud.WorkerDetailKind == WorkerDetailText.KindText
                && _hud.WorkerDetailKind == "工人"
                && farmerRows == 7
                && RowsMatch(farmerExpected)
                && farmerText.Contains("类型 工人", StringComparison.Ordinal)
                && farmerText.Contains("初始力量 100", StringComparison.Ordinal)
                && farmerText.Contains("初始脑力 10", StringComparison.Ordinal)
                && farmerText.Contains("体力上限 100", StringComparison.Ordinal)
                && farmerText.Contains("雇佣费 120 金", StringComparison.Ordinal)
                && farmerText.Contains("月薪 30 金", StringComparison.Ordinal)
                && _hud.WorkerDetailRowText(6)
                    == "午饭 " + WorkerDetailText.LunchText(cornName, 1, 12)
                && _hud.WorkerDetailRowText(6).Contains(
                    cornName + " × 1 · 12 时",
                    StringComparison.Ordinal);
            detail.Append("farmerOk=").Append(farmerOk)
                .Append(" title=").Append(_hud.WorkerDetailTitle)
                .Append(" kind=").Append(_hud.WorkerDetailKind)
                .Append(" rows=").Append(farmerRows).Append('\n');
            AppendWorkerDetailRows(detail, "farmerRow", farmerRows);
            ok &= farmerOk;

            // —— 不关面板/浮层切到机器人：类型/月薪/午饭取定义 ——
            WorkerDetailText.DetailRow[] robotExpected =
                robotDef is null || robotHandle < 0
                    ? Array.Empty<WorkerDetailText.DetailRow>()
                    : ExpectedRows(robotDef, robotHandle);
            _hud.PressWorkerDetail("robot");
            int robotRows = _hud.WorkerDetailRowCount;
            bool robotOk = robotDef is not null
                && _hud.WorkerDetailOpen
                && _hud.WorkerPanelOpen
                && overlay.Visible
                && robotDef.Name == "机器人"
                && _hud.WorkerDetailTitle == robotDef.Name
                && _hud.WorkerDetailKind == WorkerDetailText.KindText
                && robotRows == 7
                && RowsMatch(robotExpected)
                && _hud.WorkerDetailRowText(0) == "类型 机器人"
                && _hud.WorkerDetailRowText(4) == "雇佣费 300 金"
                && _hud.WorkerDetailRowText(5) == "月薪 无"
                && _hud.WorkerDetailRowText(6) == "午饭 不吃午饭"
                && _hud.WorkerDetailRowText(1) == "初始力量 80"
                && _hud.WorkerDetailRowText(2) == "初始脑力 40";
            detail.Append("robotOk=").Append(robotOk)
                .Append(" title=").Append(_hud.WorkerDetailTitle)
                .Append(" rows=").Append(robotRows).Append('\n');
            AppendWorkerDetailRows(detail, "robotRow", robotRows);
            ok &= robotOk;

            // —— 不关面板/浮层切到壮农夫：雇佣费/月薪/初始力量取定义 ——
            WorkerDetailText.DetailRow[] strongExpected =
                strongDef is null || strongHandle < 0
                    ? Array.Empty<WorkerDetailText.DetailRow>()
                    : ExpectedRows(strongDef, strongHandle);
            _hud.PressWorkerDetail("farmer_strong");
            int strongRows = _hud.WorkerDetailRowCount;
            bool strongOk = strongDef is not null
                && _hud.WorkerDetailOpen
                && _hud.WorkerPanelOpen
                && overlay.Visible
                && _hud.WorkerDetailTitle == strongDef.Name
                && strongRows == 7
                && RowsMatch(strongExpected)
                && _hud.WorkerDetailRowText(4) == "雇佣费 220 金"
                && _hud.WorkerDetailRowText(5) == "月薪 45 金"
                && _hud.WorkerDetailRowText(1) == "初始力量 160";
            detail.Append("strongOk=").Append(strongOk)
                .Append(" title=").Append(_hud.WorkerDetailTitle)
                .Append(" rows=").Append(strongRows).Append('\n');
            ok &= strongOk;

            // —— 雇下农夫后再开详情：16 行，实体字段与模板入口一致 ——
            _hud.PressWorkerHire("farmer");
            bool farmerHired = TryFindWorker(farmerHandle, out EntityId hiredEntity, out Worker hiredState);
            int hiredId = farmerHired ? hiredEntity.Value : 0;
            WorkerDetailText.DetailRow[] ownedExpected =
                farmerDef is null || farmerHandle < 0
                    ? Array.Empty<WorkerDetailText.DetailRow>()
                    : ExpectedRows(farmerDef, farmerHandle);
            _hud.PressWorkerDetail("farmer");
            int ownedRows = _hud.WorkerDetailRowCount;
            bool ownedOk = farmerDef is not null
                && farmerHired
                && _hud.WorkerDetailOpen
                && _hud.WorkerPanelOpen
                && overlay.Visible
                && _hud.WorkerDetailTitle == farmerDef.Name
                && _hud.WorkerDetailKind == WorkerDetailText.KindText
                && ownedRows == 16
                && RowsMatch(ownedExpected)
                && _hud.WorkerDetailRowText(7) == "当前力量 " + hiredState.Power
                && _hud.WorkerDetailRowText(8) == "当前脑力 " + hiredState.Brain
                && _hud.WorkerDetailRowText(9) == "满意度 " + hiredState.Satisfaction
                && _hud.WorkerDetailRowText(10)
                    == "当前体力 " + hiredState.Stamina + " / " + hiredState.StaminaMax
                && _hud.WorkerDetailRowText(11)
                    == "行为状态 " + WorkerDetailText.ActivityText(hiredState.Activity)
                && _hud.WorkerDetailRowText(12)
                    == "所在位置 " + WorkerDetailText.PositionText(
                        hiredState.GridX,
                        hiredState.GridY)
                && _hud.WorkerDetailRowText(13) == "当前装备 无装备"
                && _hud.WorkerDetailRowText(14) == "当前作业 无"
                && _hud.WorkerDetailRowText(15) == "当前地块 无";
            detail.Append("ownedOk=").Append(ownedOk)
                .Append(" title=").Append(_hud.WorkerDetailTitle)
                .Append(" rows=").Append(ownedRows).Append('\n');
            AppendWorkerDetailRows(detail, "farmerOwnedRow", ownedRows);
            ok &= ownedOk;

            string templateTitle = _hud.WorkerDetailTitle;
            string templateRows = WorkerDetailRowsText(ownedRows);
            _hud.PressWorkerEntityDetail(hiredId);
            int entityRows = _hud.WorkerDetailRowCount;
            bool entityOk = farmerHired
                && _hud.WorkerDetailOpen
                && _hud.WorkerPanelOpen
                && overlay.Visible
                && _hud.WorkerDetailTitle == templateTitle
                && entityRows == ownedRows
                && WorkerDetailRowsText(entityRows) == templateRows;
            detail.Append("entityOk=").Append(entityOk).Append('\n');
            ok &= entityOk;

            // —— 戴上装备后再开详情：当前装备带万分比标注 ——
            _hud.PressWorkerEquip(hiredId, "cart");
            content.Equipment.TryGet("cart", out EquipmentDef? cartDef, out int cartHandle);
            bool equipBought = TryFindWorker(farmerHandle, out _, out Worker equippedState)
                && equippedState.EquipmentHandle == cartHandle;
            string equippedName = cartDef is null ? string.Empty : cartDef.Name ?? string.Empty;
            string equippedText = WorkerDetailText.EquipmentText(
                true,
                equippedName,
                equippedState.WorkBonusBp);
            WorkerDetailText.DetailRow[] equippedExpected =
                farmerDef is null || farmerHandle < 0
                    ? Array.Empty<WorkerDetailText.DetailRow>()
                    : ExpectedRows(farmerDef, farmerHandle);
            _hud.PressWorkerDetail("farmer");
            bool equipOk = farmerDef is not null
                && cartDef is not null
                && equipBought
                && equippedState.WorkBonusBp == cartDef.WorkBonusBp
                && _hud.WorkerDetailOpen
                && _hud.WorkerPanelOpen
                && overlay.Visible
                && _hud.WorkerDetailRowCount == 16
                && RowsMatch(equippedExpected)
                && _hud.WorkerDetailRowText(13) == "当前装备 " + equippedText
                && equippedText == equippedName + " +" + equippedState.WorkBonusBp + "（万分比）";
            detail.Append("equipOk=").Append(equipOk)
                .Append(" equip=").Append(_hud.WorkerDetailRowText(13)).Append('\n');
            ok &= equipOk;

            // —— 三条关闭路径：关详情不关工人面板 ——
            _hud.CloseStory();
            _hud.PressWorkerDetailClose();
            closeOk = !_hud.WorkerDetailOpen && _hud.WorkerPanelOpen && !overlay.Visible;

            _hud.CloseStory();
            _hud.PressWorkerDetail("farmer");
            bool backConsumed = _hud.TryHandleBack();
            backOk = backConsumed
                && !_hud.WorkerDetailOpen
                && _hud.WorkerPanelOpen
                && !overlay.Visible;

            _hud.PressWorkerDetail("farmer");
            _hud.PressWorkerDetailBackdrop();
            dimOk = !_hud.WorkerDetailOpen && _hud.WorkerPanelOpen && !overlay.Visible;

            _hud.PressWorkerDetail("farmer");
            bool detailBeforeCloseWorkers = _hud.WorkerDetailOpen;
            _hud.CloseWorkers();
            bool closeWorkersOk = detailBeforeCloseWorkers
                && !_hud.WorkerDetailOpen
                && !_hud.WorkerPanelOpen
                && !overlay.Visible;
            detail.Append("close=").Append(closeOk)
                .Append(" back=").Append(backOk)
                .Append(" dim=").Append(dimOk)
                .Append(" closeWorkers=").Append(closeWorkersOk).Append('\n');
            ok &= closeOk && backOk && dimOk && closeWorkersOk;

            // —— 未开面板 / 未知 id 不打开；互斥；打开详情不改变任何模拟状态 ——
            _hud.OpenWorkerDetail("farmer");
            _hud.OpenWorkerEntityDetail(hiredId);
            bool closedPanelOk = !_hud.WorkerDetailOpen && !overlay.Visible;
            _hud.OpenWorkers();
            _hud.OpenWorkerDetail("no_such_worker");
            _hud.OpenWorkerEntityDetail(999999);
            bool unknownIdOk = !_hud.WorkerDetailOpen && !overlay.Visible;

            _hud.PressWorkerDetail("farmer");
            bool detailBeforeGathering = _hud.WorkerDetailOpen;
            _hud.OpenGathering();
            bool mutexGatheringOk = detailBeforeGathering
                && !_hud.WorkerDetailOpen
                && !overlay.Visible
                && _hud.GatherPanelOpen;
            _hud.CloseGathering();

            int plotValue = FindBackKeyPlotValue(sim);
            _world.SelectPlot(plotValue);
            _hud.OpenWorkers();
            long stateGold = GoldOf(sim);
            long stateTick = sim.Tick;
            bool statePaused = sim.IsPaused;
            int stateSpeed = sim.Speed;
            int stateSelection = _world.SelectedPlot;
            int workersBefore = CountWorkers();
            bool hasHiredBefore = TryFindWorker(
                farmerHandle,
                out _,
                out Worker hiredBeforeState);
            int hiredPowerBefore = hasHiredBefore ? hiredBeforeState.Power : -1;
            int hiredSatisfactionBefore = hasHiredBefore ? hiredBeforeState.Satisfaction : -1;
            WorkerDetailText.DetailRow[] stateExpected =
                farmerDef is null || farmerHandle < 0
                    ? Array.Empty<WorkerDetailText.DetailRow>()
                    : ExpectedRows(farmerDef, farmerHandle);
            _hud.PressWorkerDetail("farmer");
            bool hasHiredAfter = TryFindWorker(
                farmerHandle,
                out _,
                out Worker hiredAfterState);
            int hiredPowerAfter = hasHiredAfter ? hiredAfterState.Power : -1;
            int hiredSatisfactionAfter = hasHiredAfter ? hiredAfterState.Satisfaction : -1;
            bool stateOk = _hud.WorkerDetailOpen
                && _hud.WorkerPanelOpen
                && RowsMatch(stateExpected)
                && GoldOf(sim) == stateGold
                && sim.Tick == stateTick
                && sim.IsPaused == statePaused
                && sim.Speed == stateSpeed
                && _world.SelectedPlot == stateSelection
                && CountWorkers() == workersBefore
                && hiredPowerAfter == hiredPowerBefore
                && hiredSatisfactionAfter == hiredSatisfactionBefore;
            _hud.CloseWorkerDetail();
            _hud.CloseWorkers();
            detail.Append("closedPanel=").Append(closedPanelOk)
                .Append(" unknownId=").Append(unknownIdOk)
                .Append(" state=").Append(stateOk)
                .Append(" mutexGathering=").Append(mutexGatheringOk).Append('\n');
            ok &= closedPanelOk && unknownIdOk && stateOk && mutexGatheringOk;

            // —— 纯函数：探针定义 / 零值 / 四状态 / 未定位 / 装备 / 地块 ——
            var probeDef = new WorkerDef
            {
                Id = "probe_worker",
                Name = "探针",
                IsRobot = false,
                Power = 0,
                Brain = 0,
                Stamina = 0,
                HireCost = 0,
                Salary = 0,
                LunchCrop = string.Empty,
                LunchUnits = 0,
                LunchHour = 0,
            };
            WorkerDetailText.DetailRow[] probeRows = WorkerDetailText.Rows(
                probeDef,
                lunchCropName: string.Empty,
                owned: false,
                power: 9,
                brain: 9,
                satisfaction: 9,
                stamina: 9,
                staminaMax: 9,
                activity: WorkerActivity.Working,
                task: WorkKind.Harvest,
                gridX: 4,
                gridY: 5,
                plotValue: 7,
                hasEquipment: true,
                equipmentName: "锄头",
                equipmentBonusBp: 1500);

            string ProbeValue(string label)
            {
                for (int i = 0; i < probeRows.Length; i++)
                {
                    if (probeRows[i].Label == label)
                    {
                        return probeRows[i].Value;
                    }
                }

                return "<missing>";
            }

            bool probeOk = WorkerDetailText.KindText == "工人"
                && WorkerDetailText.CloseButtonText == "关闭"
                && WorkerDetailText.EmptyText == "无"
                && probeRows.Length == 7
                && ProbeValue("类型") == "工人"
                && ProbeValue("雇佣费") == "0 金"
                && ProbeValue("月薪") == "0 金"
                && ProbeValue("午饭") == "不吃午饭"
                && ProbeValue("当前力量") == "<missing>"
                && WorkerDetailText.KindOf(true) == "机器人"
                && WorkerDetailText.KindOf(false) == "工人"
                && WorkerDetailText.SalaryText(true, 999) == "无"
                && WorkerDetailText.SalaryText(false, 0) == "0 金"
                && WorkerDetailText.LunchText("玉米", 2, 12) == "玉米 × 2 · 12 时"
                && WorkerDetailText.LunchText(string.Empty, 2, 12) == "不吃午饭"
                && WorkerDetailText.LunchText("玉米", 0, 12) == "不吃午饭"
                && WorkerDetailText.ActivityText(WorkerActivity.Idle) == "空闲"
                && WorkerDetailText.ActivityText(WorkerActivity.Working) == "作业中"
                && WorkerDetailText.ActivityText(WorkerActivity.Resting) == "休息"
                && WorkerDetailText.ActivityText(WorkerActivity.Moving) == "移动"
                && WorkerDetailText.ActivityText((WorkerActivity)99) == "未知"
                && WorkerDetailText.TaskText(WorkKind.None) == "无"
                && WorkerDetailText.TaskText(WorkKind.Sow) == "播种"
                && WorkerDetailText.TaskText(WorkKind.Grow) == "打理"
                && WorkerDetailText.TaskText(WorkKind.Harvest) == "收获"
                && WorkerDetailText.TaskText((WorkKind)99) == "未知"
                && WorkerDetailText.PositionText(-1, 5) == "未定位"
                && WorkerDetailText.PositionText(3, 4) == "第 3 列 · 第 4 行"
                && WorkerDetailText.EquipmentText(false, string.Empty, 0) == "无装备"
                && WorkerDetailText.EquipmentText(true, "锄头", 0) == "锄头"
                && WorkerDetailText.EquipmentText(true, "锄头", 1500)
                    == "锄头 +1500（万分比）"
                && WorkerDetailText.PlotText(0) == "无"
                && WorkerDetailText.PlotText(7) == "地块 #7";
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

        report = "workerdetail[smoke] workers=" + workers
            + " close=" + closeOk
            + " back=" + backOk
            + " dim=" + dimOk
            + " ok=" + ok + "\n"
            + "workerdetailDetail: " + detail.ToString().TrimEnd('\n')
            + "\n";
        return ok;
    }

    private string WorkerDetailRowsText(int count)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            builder.Append(_hud.WorkerDetailRowText(i)).Append('\n');
        }

        return builder.ToString();
    }

    private void AppendWorkerDetailRows(StringBuilder builder, string prefix, int count)
    {
        for (int i = 0; i < count; i++)
        {
            builder.Append(prefix).Append(i).Append(": ")
                .Append(_hud.WorkerDetailRowText(i)).Append('\n');
        }
    }
}
