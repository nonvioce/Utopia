using System;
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
    /// 车辆详情浮层 smoke：独立新档驱动，结束时重绑原实例，不污染后续断言。
    /// 覆盖行内详情入口、内容与规则/状态同源、购买/升级后刷新、三条关闭路径、
    /// 互斥/不改状态与纯函数。
    /// </summary>
    private bool RunVehicleDetailSmoke(out string report)
    {
        if (_factory is null || _content is null)
        {
            report = "vehicledetail[smoke] vehicles=0 close=False back=False dim=True ok=False\n";
            return false;
        }

        ISimulation liveSim = _simHost.Simulation;
        ISimulation sim = _factory.CreateNew(
            _content,
            new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        var detail = new StringBuilder();
        bool ok = true;
        int vehicles = sim.Content.Vehicles.Count;
        bool closeOk = false;
        bool backOk = false;
        bool dimOk = false;
        Control overlay = _hud.GetNode<Control>("VehicleDetailOverlay");

        bool TryFindVehicle(int handle, out EntityId entity, out Vehicle state)
        {
            foreach (EntityId candidate in sim.World.EntitiesWith<Vehicle>())
            {
                Vehicle candidateState = sim.World.Get<Vehicle>(candidate);
                if (candidateState.VehicleHandle == handle)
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

        int CountVehicles()
        {
            int count = 0;
            foreach (EntityId _ in sim.World.EntitiesWith<Vehicle>())
            {
                count++;
            }

            return count;
        }

        VehicleDetailText.DetailRow[] ExpectedRows(
            VehicleDef definition,
            int handle)
        {
            if (!TryFindVehicle(handle, out EntityId entity, out Vehicle state))
            {
                return VehicleDetailText.Rows(
                    definition,
                    owned: false,
                    level: 0,
                    capacity: 0,
                    upgradeCost: -1,
                    phase: VehiclePhase.Idle,
                    gridX: -1,
                    gridY: -1);
            }

            return VehicleDetailText.Rows(
                definition,
                owned: true,
                level: state.Level,
                capacity: sim.Rules.Production.VehicleCapacity(entity),
                upgradeCost: sim.Rules.Production.VehicleUpgradeCost(entity),
                phase: state.Phase,
                gridX: state.GridX,
                gridY: state.GridY);
        }

        bool RowsMatch(VehicleDetailText.DetailRow[] expected)
        {
            int count = _hud.VehicleDetailRowCount;
            bool match = count == expected.Length;
            for (int i = 0; i < count && i < expected.Length; i++)
            {
                match &= _hud.VehicleDetailRowText(i)
                    == expected[i].Label + " " + expected[i].Value;
            }

            return match;
        }

        try
        {
            _simHost.Bind(sim);
            _hud.Bind(_simHost, _world);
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

            bool initialOk = !_hud.VehicleDetailOpen && !overlay.Visible;
            detail.Append("initial=").Append(initialOk).Append('\n');
            ok &= initialOk;

            sim.Content.Vehicles.TryGet(
                "handcart",
                out VehicleDef? handcartDef,
                out int handcartHandle);
            sim.Content.Vehicles.TryGet(
                "wagon",
                out VehicleDef? wagonDef,
                out int wagonHandle);

            // —— 手推车（新档未拥有）：行内「详情」入口与 12 行只读字段 ——
            _hud.OpenVehicles();
            bool handcartDetailEnabled = _hud.VehicleDetailEnabled("handcart");
            VehicleDetailText.DetailRow[] handcartExpected =
                handcartDef is null || handcartHandle < 0
                    ? Array.Empty<VehicleDetailText.DetailRow>()
                    : ExpectedRows(handcartDef, handcartHandle);
            _hud.PressVehicleDetail("handcart");
            int handcartRows = _hud.VehicleDetailRowCount;
            string handcartText = VehicleDetailRowsText(handcartRows);
            bool handcartOk = handcartDef is not null
                && handcartDetailEnabled
                && _hud.VehicleDetailOpen
                && _hud.VehiclePanelOpen
                && overlay.Visible
                && handcartDef.Name == "手推车"
                && _hud.VehicleDetailTitle == handcartDef.Name
                && _hud.VehicleDetailKind == VehicleDetailText.KindText
                && _hud.VehicleDetailKind == "车辆"
                && handcartRows == 12
                && RowsMatch(handcartExpected)
                && handcartText.Contains("160 金", StringComparison.Ordinal)
                && handcartText.Contains("4 单位", StringComparison.Ordinal)
                && handcartText.Contains("9000（万分比）", StringComparison.Ordinal)
                && handcartText.Contains("装运加成 无", StringComparison.Ordinal)
                && handcartText.Contains("120 金", StringComparison.Ordinal)
                && handcartText.Contains("+3 单位", StringComparison.Ordinal)
                && handcartText.Contains("3 级", StringComparison.Ordinal)
                && _hud.VehicleDetailRowText(0) == "购车费 160 金"
                && _hud.VehicleDetailRowText(1) == "基础载重 4 单位"
                && _hud.VehicleDetailRowText(2) == "速度 9000（万分比）"
                && _hud.VehicleDetailRowText(3) == "装运加成 无"
                && _hud.VehicleDetailRowText(4) == "升级费 120 金"
                && _hud.VehicleDetailRowText(5) == "每级载重 +3 单位"
                && _hud.VehicleDetailRowText(6) == "最高等级 3 级"
                && _hud.VehicleDetailRowText(7) == "当前等级 无"
                && _hud.VehicleDetailRowText(8) == "当前载重 无"
                && _hud.VehicleDetailRowText(9) == "下一级费用 无"
                && _hud.VehicleDetailRowText(10) == "所在位置 无"
                && _hud.VehicleDetailRowText(11) == "当前状态 未拥有";
            detail.Append("handcartOk=").Append(handcartOk)
                .Append(" title=").Append(_hud.VehicleDetailTitle)
                .Append(" kind=").Append(_hud.VehicleDetailKind)
                .Append(" rows=").Append(handcartRows).Append('\n');
            AppendVehicleDetailRows(detail, "handcartRow", handcartRows);
            ok &= handcartOk;

            // —— 不关面板/浮层切到货运马车：数值取 VehicleDef ——
            VehicleDetailText.DetailRow[] wagonExpected =
                wagonDef is null || wagonHandle < 0
                    ? Array.Empty<VehicleDetailText.DetailRow>()
                    : ExpectedRows(wagonDef, wagonHandle);
            _hud.PressVehicleDetail("wagon");
            int wagonRows = _hud.VehicleDetailRowCount;
            string wagonText = VehicleDetailRowsText(wagonRows);
            bool wagonOk = wagonDef is not null
                && _hud.VehicleDetailOpen
                && _hud.VehiclePanelOpen
                && overlay.Visible
                && wagonDef.Name == "货运马车"
                && _hud.VehicleDetailTitle == wagonDef.Name
                && _hud.VehicleDetailKind == VehicleDetailText.KindText
                && wagonRows == 12
                && RowsMatch(wagonExpected)
                && wagonText.Contains("320 金", StringComparison.Ordinal)
                && wagonText.Contains("8 单位", StringComparison.Ordinal)
                && wagonText.Contains("8000（万分比）", StringComparison.Ordinal)
                && wagonText.Contains("+1000（万分比）", StringComparison.Ordinal)
                && wagonText.Contains("200 金", StringComparison.Ordinal)
                && wagonText.Contains("+4 单位", StringComparison.Ordinal)
                && wagonText.Contains("2 级", StringComparison.Ordinal)
                && _hud.VehicleDetailRowText(0) == "购车费 " + wagonDef.BuyCost + " 金"
                && _hud.VehicleDetailRowText(1)
                    == "基础载重 " + wagonDef.Capacity + " 单位"
                && _hud.VehicleDetailRowText(2)
                    == "速度 " + wagonDef.SpeedBp + "（万分比）"
                && _hud.VehicleDetailRowText(3)
                    == "装运加成 " + VehicleDetailText.CargoText(wagonDef.CargoBp)
                && _hud.VehicleDetailRowText(4)
                    == "升级费 " + wagonDef.UpgradeCost + " 金"
                && _hud.VehicleDetailRowText(5)
                    == "每级载重 +" + wagonDef.UpgradeCapacity + " 单位"
                && _hud.VehicleDetailRowText(6)
                    == "最高等级 " + wagonDef.MaxLevel + " 级"
                && _hud.VehicleDetailRowText(11) == "当前状态 未拥有";
            detail.Append("wagonOk=").Append(wagonOk)
                .Append(" title=").Append(_hud.VehicleDetailTitle)
                .Append(" rows=").Append(wagonRows).Append('\n');
            AppendVehicleDetailRows(detail, "wagonRow", wagonRows);
            ok &= wagonOk;

            // —— 购买手推车后再开详情：等级 / 载重 / 下一级费用 / 位置 / 状态同源 ——
            _hud.PressBuyVehicle("handcart");
            bool handcartBought = TryFindVehicle(
                handcartHandle,
                out EntityId handcartEntity,
                out Vehicle handcartState);
            VehicleDetailText.DetailRow[] ownedExpected =
                handcartDef is null || handcartHandle < 0
                    ? Array.Empty<VehicleDetailText.DetailRow>()
                    : ExpectedRows(handcartDef, handcartHandle);
            _hud.PressVehicleDetail("handcart");
            int ownedRows = _hud.VehicleDetailRowCount;
            string ownedText = VehicleDetailRowsText(ownedRows);
            bool ownedOk = handcartDef is not null
                && handcartBought
                && _hud.VehicleDetailOpen
                && _hud.VehiclePanelOpen
                && overlay.Visible
                && _hud.VehicleDetailTitle == handcartDef.Name
                && _hud.VehicleDetailKind == VehicleDetailText.KindText
                && ownedRows == 12
                && RowsMatch(ownedExpected)
                && handcartState.Level == 1
                && _hud.VehicleDetailRowText(7) == "当前等级 1 级"
                && _hud.VehicleDetailRowText(8)
                    == "当前载重 "
                        + sim.Rules.Production.VehicleCapacity(handcartEntity)
                        + " 单位"
                && _hud.VehicleDetailRowText(9)
                    == "下一级费用 "
                        + sim.Rules.Production.VehicleUpgradeCost(handcartEntity)
                        + " 金"
                && _hud.VehicleDetailRowText(10)
                    == "所在位置 "
                        + VehicleDetailText.PositionText(
                            handcartState.GridX,
                            handcartState.GridY)
                && handcartState.GridX >= 0
                && handcartState.GridY >= 0
                && _hud.VehicleDetailRowText(10) != "所在位置 未定位"
                && _hud.VehicleDetailRowText(11) == "当前状态 空闲"
                && ownedText.Contains("4 单位", StringComparison.Ordinal)
                && ownedText.Contains("120 金", StringComparison.Ordinal);
            detail.Append("ownedOk=").Append(ownedOk)
                .Append(" title=").Append(_hud.VehicleDetailTitle)
                .Append(" rows=").Append(ownedRows).Append('\n');
            AppendVehicleDetailRows(detail, "handcartOwnedRow", ownedRows);
            ok &= ownedOk;

            // —— 升到 2 级：当前等级 / 载重 / 下一级费用（UpgradeCost * 2）——
            _hud.PressUpgradeVehicle("handcart");
            bool level2Bought = TryFindVehicle(
                handcartHandle,
                out handcartEntity,
                out handcartState);
            int level2Capacity = sim.Rules.Production.VehicleCapacity(handcartEntity);
            long level2Cost = sim.Rules.Production.VehicleUpgradeCost(handcartEntity);
            VehicleDetailText.DetailRow[] level2Expected =
                handcartDef is null || handcartHandle < 0
                    ? Array.Empty<VehicleDetailText.DetailRow>()
                    : ExpectedRows(handcartDef, handcartHandle);
            _hud.PressVehicleDetail("handcart");
            bool level2Ok = handcartDef is not null
                && level2Bought
                && handcartState.Level == 2
                && level2Cost == handcartDef.UpgradeCost * 2
                && _hud.VehicleDetailOpen
                && _hud.VehiclePanelOpen
                && overlay.Visible
                && RowsMatch(level2Expected)
                && _hud.VehicleDetailRowText(7) == "当前等级 2 级"
                && _hud.VehicleDetailRowText(8)
                    == "当前载重 " + level2Capacity + " 单位"
                && _hud.VehicleDetailRowText(9)
                    == "下一级费用 " + level2Cost + " 金";
            detail.Append("level2Ok=").Append(level2Ok)
                .Append(" level=").Append(handcartState.Level)
                .Append(" capacity=").Append(level2Capacity)
                .Append(" cost=").Append(level2Cost).Append('\n');
            ok &= level2Ok;

            // —— 补金币升到满级 3 级：下一级费用显示已满级 ——
            sim.Execute(new GrantGold(5000));
            _hud.RefreshVehicles();
            _hud.PressUpgradeVehicle("handcart");
            bool maxBought = TryFindVehicle(
                handcartHandle,
                out handcartEntity,
                out handcartState);
            int maxCapacity = sim.Rules.Production.VehicleCapacity(handcartEntity);
            VehicleDetailText.DetailRow[] maxExpected =
                handcartDef is null || handcartHandle < 0
                    ? Array.Empty<VehicleDetailText.DetailRow>()
                    : ExpectedRows(handcartDef, handcartHandle);
            _hud.PressVehicleDetail("handcart");
            bool maxOk = handcartDef is not null
                && maxBought
                && handcartState.Level == handcartDef.MaxLevel
                && handcartState.Level == 3
                && _hud.VehicleDetailOpen
                && _hud.VehiclePanelOpen
                && overlay.Visible
                && RowsMatch(maxExpected)
                && _hud.VehicleDetailRowText(7) == "当前等级 3 级"
                && _hud.VehicleDetailRowText(8)
                    == "当前载重 " + maxCapacity + " 单位"
                && _hud.VehicleDetailRowText(9) == "下一级费用 已满级";
            detail.Append("maxOk=").Append(maxOk)
                .Append(" level=").Append(handcartState.Level)
                .Append(" capacity=").Append(maxCapacity).Append('\n');
            AppendVehicleDetailRows(detail, "handcartMaxRow", _hud.VehicleDetailRowCount);
            ok &= maxOk;

            // —— 三条关闭路径：关详情不关车库面板 ——
            _hud.CloseStory();
            _hud.PressVehicleDetailClose();
            closeOk = !_hud.VehicleDetailOpen && _hud.VehiclePanelOpen && !overlay.Visible;

            _hud.CloseStory();
            _hud.PressVehicleDetail("handcart");
            bool backConsumed = _hud.TryHandleBack();
            backOk = backConsumed
                && !_hud.VehicleDetailOpen
                && _hud.VehiclePanelOpen
                && !overlay.Visible;

            _hud.PressVehicleDetail("handcart");
            _hud.PressVehicleDetailBackdrop();
            dimOk = !_hud.VehicleDetailOpen && _hud.VehiclePanelOpen && !overlay.Visible;

            _hud.PressVehicleDetail("handcart");
            bool detailBeforeCloseVehicles = _hud.VehicleDetailOpen;
            _hud.CloseVehicles();
            bool closeVehiclesOk = detailBeforeCloseVehicles
                && !_hud.VehicleDetailOpen
                && !_hud.VehiclePanelOpen
                && !overlay.Visible;
            detail.Append("close=").Append(closeOk)
                .Append(" back=").Append(backOk)
                .Append(" dim=").Append(dimOk)
                .Append(" closeVehicles=").Append(closeVehiclesOk).Append('\n');
            ok &= closeOk && backOk && dimOk && closeVehiclesOk;

            // —— 未开面板 / 未知 id 不打开；打开详情不改变任何模拟状态 ——
            _hud.OpenVehicleDetail("handcart");
            bool closedPanelOk = !_hud.VehicleDetailOpen && !overlay.Visible;
            _hud.OpenVehicles();
            _hud.OpenVehicleDetail("no_such_vehicle");
            bool unknownIdOk = !_hud.VehicleDetailOpen && !overlay.Visible;

            _hud.PressVehicleDetail("handcart");
            bool detailBeforeGathering = _hud.VehicleDetailOpen;
            _hud.OpenGathering();
            bool mutexGatheringOk = detailBeforeGathering
                && !_hud.VehicleDetailOpen
                && !overlay.Visible
                && _hud.GatherPanelOpen;
            _hud.CloseGathering();

            int plotValue = FindBackKeyPlotValue(sim);
            _world.SelectPlot(plotValue);
            _hud.OpenVehicles();
            long stateGold = GoldOf(sim);
            long stateTick = sim.Tick;
            bool statePaused = sim.IsPaused;
            int stateSpeed = sim.Speed;
            int stateSelection = _world.SelectedPlot;
            int vehiclesBefore = CountVehicles();
            bool hasHandcartBefore = TryFindVehicle(
                handcartHandle,
                out _,
                out Vehicle handcartBeforeState);
            int handcartLevelBefore = hasHandcartBefore ? handcartBeforeState.Level : -1;
            VehicleDetailText.DetailRow[] stateExpected =
                handcartDef is null || handcartHandle < 0
                    ? Array.Empty<VehicleDetailText.DetailRow>()
                    : ExpectedRows(handcartDef, handcartHandle);
            _hud.PressVehicleDetail("handcart");
            bool hasHandcartAfter = TryFindVehicle(
                handcartHandle,
                out _,
                out Vehicle handcartAfterState);
            int handcartLevelAfter = hasHandcartAfter ? handcartAfterState.Level : -1;
            bool stateOk = _hud.VehicleDetailOpen
                && _hud.VehiclePanelOpen
                && RowsMatch(stateExpected)
                && GoldOf(sim) == stateGold
                && sim.Tick == stateTick
                && sim.IsPaused == statePaused
                && sim.Speed == stateSpeed
                && _world.SelectedPlot == stateSelection
                && CountVehicles() == vehiclesBefore
                && handcartLevelAfter == handcartLevelBefore;
            _hud.CloseVehicleDetail();
            _hud.CloseVehicles();
            detail.Append("closedPanel=").Append(closedPanelOk)
                .Append(" unknownId=").Append(unknownIdOk)
                .Append(" state=").Append(stateOk)
                .Append(" mutexGathering=").Append(mutexGatheringOk).Append('\n');
            ok &= closedPanelOk && unknownIdOk && stateOk && mutexGatheringOk;

            // —— 纯函数：探针定义 / 零加成 / 四状态 / 未定位 / 满级与未拥有 ——
            var probeDef = new VehicleDef
            {
                Id = "probe_vehicle",
                Name = "探针",
                Type = string.Empty,
                CargoBp = 0,
                UpgradeCost = 0,
                UpgradeCapacity = 0,
                MaxLevel = 1,
            };
            VehicleDetailText.DetailRow[] probeRows = VehicleDetailText.Rows(
                probeDef,
                owned: false,
                level: 9,
                capacity: 99,
                upgradeCost: 999,
                phase: VehiclePhase.ToBarn,
                gridX: 4,
                gridY: 5);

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

            bool probeOk = probeRows.Length == 12
                && probeRows[0].Value == "0 金"
                && ProbeValue("当前等级") == VehicleDetailText.EmptyText
                && ProbeValue("当前载重") == VehicleDetailText.EmptyText
                && ProbeValue("下一级费用") == VehicleDetailText.EmptyText
                && ProbeValue("所在位置") == VehicleDetailText.EmptyText
                && ProbeValue("当前状态") == "未拥有"
                && VehicleDetailText.CargoText(0) == "无"
                && VehicleDetailText.CargoText(1000) == "+1000（万分比）"
                && VehicleDetailText.PhaseText(VehiclePhase.Idle) == "空闲"
                && VehicleDetailText.PhaseText(VehiclePhase.ToPickup) == "已装货"
                && VehicleDetailText.PhaseText(VehiclePhase.ToBarn) == "运往谷仓"
                && VehicleDetailText.PhaseText(VehiclePhase.Returning) == "回车库"
                && VehicleDetailText.PositionText(-1, 5) == "未定位"
                && VehicleDetailText.NextUpgradeText(true, -1) == "已满级"
                && VehicleDetailText.NextUpgradeText(false, 999) == "无";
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

        report = "vehicledetail[smoke] vehicles=" + vehicles
            + " close=" + closeOk
            + " back=" + backOk
            + " dim=" + dimOk
            + " ok=" + ok + "\n"
            + "vehicledetailDetail: " + detail.ToString().TrimEnd('\n')
            + "\n";
        return ok;
    }

    private string VehicleDetailRowsText(int count)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            builder.Append(_hud.VehicleDetailRowText(i)).Append('\n');
        }

        return builder.ToString();
    }

    private void AppendVehicleDetailRows(StringBuilder builder, string prefix, int count)
    {
        for (int i = 0; i < count; i++)
        {
            builder.Append(prefix).Append(i).Append(": ")
                .Append(_hud.VehicleDetailRowText(i)).Append('\n');
        }
    }
}
