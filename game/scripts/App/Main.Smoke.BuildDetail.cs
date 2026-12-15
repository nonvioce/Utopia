using System;
using System.Collections.Generic;
using System.Text;
using Funfun.Game.Sim;
using Funfun.Game.UI;
using Funfun.Sim;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 建筑详情浮层 smoke：独立新档驱动，结束时重绑原实例，不污染后续断言。
    /// 覆盖建筑行「详情」入口、15 行只读字段、切换/幂等、五条关闭路径、
    /// 分类/面板/放置模式互斥、不改模拟状态与纯文案函数。
    /// </summary>
    private bool RunBuildDetailSmoke(out string report)
    {
        if (_factory is null || _content is null)
        {
            report = "builddetail[smoke] buildings=0 close=False back=False dim=True ok=False\n"
                + "builddetailDetail: exception=missing factory/content\n";
            return false;
        }

        ISimulation liveSim = _simHost.Simulation;
        ISimulation sim = _factory.CreateNew(
            _content,
            new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        var detail = new StringBuilder();
        bool ok = true;
        int buildingCount = sim.Content.Buildings.Count;
        bool closeOk = false;
        bool backOk = false;
        bool dimOk = false;
        Control overlay = _hud.GetNode<Control>("BuildDetailOverlay");
        IContent content = sim.Content;

        List<string> ChipItemNamesOf(BuildingDef definition)
        {
            var names = new List<string>();
            for (int i = 0; i < definition.ChipItems.Count; i++)
            {
                string id = definition.ChipItems[i];
                names.Add(
                    content.ChipItems.TryGet(id, out ChipItemDef? item, out _)
                    && item is not null
                    && !string.IsNullOrEmpty(item.Name)
                        ? item.Name
                        : id);
            }

            return names;
        }

        BuildDetailText.DetailRow[] ExpectedRows(BuildingDef definition) =>
            BuildDetailText.Rows(
                definition,
                sim.Calendar.TicksPerHour,
                ChipItemNamesOf(definition));

        bool RowsMatch(BuildDetailText.DetailRow[] expected)
        {
            int count = _hud.BuildDetailRowCount;
            bool match = count == expected.Length;
            for (int i = 0; i < count && i < expected.Length; i++)
            {
                match &= _hud.BuildDetailRowText(i)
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
            _hud.CloseBuildDetail();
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

            bool initialOk = !_hud.BuildDetailOpen && !overlay.Visible;
            detail.Append("initial=").Append(initialOk).Append('\n');
            ok &= initialOk;

            content.Buildings.TryGet("house_a", out BuildingDef? houseDef, out _);
            content.Buildings.TryGet("workshop", out BuildingDef? workshopDef, out _);

            // —— 建筑行「详情」：住宅 15 行只读字段，点详情不进放置模式 ——
            _hud.OpenBuilds();
            bool detailEnabled = _hud.BuildDetailEnabled("house_a")
                && _hud.BuildDetailEnabled("workshop");
            _hud.PressBuildDetail("house_a");
            int houseRows = _hud.BuildDetailRowCount;
            string houseText = BuildDetailRowsText(houseRows);
            bool houseOk = false;
            if (houseDef is not null)
            {
                string[] houseExpected =
                {
                    "说明 无",
                    "造价 " + houseDef.BuildCost + " 金",
                    "工期 立即",
                    "占地 " + houseDef.WidthCells + " × " + houseDef.HeightCells,
                    "住房 " + houseDef.Housing,
                    "月维护 " + houseDef.Upkeep + " 金",
                    "拆除费 " + houseDef.Removal + " 金",
                    "特殊效果 无",
                    "移动加成 无",
                    "收获加成 无",
                    "人气 " + houseDef.Popular,
                    "吸引力 " + houseDef.Appeal,
                    "地力 " + houseDef.GroundPower,
                    "四季产量 无",
                    "内置物件 无",
                };
                string houseExpectedText = string.Join("\n", houseExpected) + "\n";
                houseOk = detailEnabled
                    && _hud.BuildDetailOpen
                    && _hud.BuildPanelOpen
                    && overlay.Visible
                    && !_hud.BuildModeActive
                    && _hud.BuildDetailTitle == "住宅"
                    && _hud.BuildDetailTitle == houseDef.Name
                    && _hud.BuildDetailKind == BuildDetailText.KindText
                    && _hud.BuildDetailKind == "建筑"
                    && houseRows == 15
                    && RowsMatch(ExpectedRows(houseDef))
                    && houseText == houseExpectedText
                    && houseText.Contains("说明 无", StringComparison.Ordinal)
                    && houseText.Contains("造价 100 金", StringComparison.Ordinal)
                    && houseText.Contains("工期 立即", StringComparison.Ordinal)
                    && houseText.Contains("占地 5 × 8", StringComparison.Ordinal)
                    && houseText.Contains("住房 2", StringComparison.Ordinal)
                    && houseText.Contains("月维护 0 金", StringComparison.Ordinal)
                    && houseText.Contains("拆除费 0 金", StringComparison.Ordinal)
                    && houseText.Contains("特殊效果 无", StringComparison.Ordinal)
                    && houseText.Contains("移动加成 无", StringComparison.Ordinal)
                    && houseText.Contains("收获加成 无", StringComparison.Ordinal)
                    && houseText.Contains("人气 0", StringComparison.Ordinal)
                    && houseText.Contains("吸引力 0", StringComparison.Ordinal)
                    && houseText.Contains("地力 0", StringComparison.Ordinal)
                    && houseText.Contains("四季产量 无", StringComparison.Ordinal)
                    && houseText.Contains("内置物件 无", StringComparison.Ordinal);
            }

            detail.Append("houseOk=").Append(houseOk)
                .Append(" title=").Append(_hud.BuildDetailTitle)
                .Append(" kind=").Append(_hud.BuildDetailKind)
                .Append(" rows=").Append(houseRows).Append('\n');
            AppendBuildDetailRows(detail, "houseRow", houseRows);
            ok &= houseOk;

            // —— 不关面板/浮层切到加工坊：字段随建筑切换 ——
            _hud.PressBuildDetail("workshop");
            int workshopRows = _hud.BuildDetailRowCount;
            string workshopText = BuildDetailRowsText(workshopRows);
            bool workshopOk = false;
            if (workshopDef is not null)
            {
                string[] workshopExpected =
                {
                    "说明 无",
                    "造价 " + workshopDef.BuildCost + " 金",
                    "工期 立即",
                    "占地 " + workshopDef.WidthCells + " × " + workshopDef.HeightCells,
                    "住房 无",
                    "月维护 " + workshopDef.Upkeep + " 金",
                    "拆除费 " + workshopDef.Removal + " 金",
                    "特殊效果 无",
                    "移动加成 无",
                    "收获加成 无",
                    "人气 " + workshopDef.Popular,
                    "吸引力 " + workshopDef.Appeal,
                    "地力 " + workshopDef.GroundPower,
                    "四季产量 无",
                    "内置物件 无",
                };
                string workshopExpectedText = string.Join("\n", workshopExpected) + "\n";
                workshopOk = _hud.BuildDetailOpen
                    && _hud.BuildPanelOpen
                    && overlay.Visible
                    && !_hud.BuildModeActive
                    && _hud.BuildDetailTitle == "加工坊"
                    && _hud.BuildDetailTitle == workshopDef.Name
                    && _hud.BuildDetailKind == BuildDetailText.KindText
                    && workshopRows == 15
                    && RowsMatch(ExpectedRows(workshopDef))
                    && workshopText == workshopExpectedText
                    && workshopText.Contains("占地 4 × 8", StringComparison.Ordinal)
                    && workshopText.Contains("住房 无", StringComparison.Ordinal);
            }

            detail.Append("workshopOk=").Append(workshopOk)
                .Append(" title=").Append(_hud.BuildDetailTitle)
                .Append(" rows=").Append(workshopRows).Append('\n');
            AppendBuildDetailRows(detail, "workshopRow", workshopRows);
            ok &= workshopOk;

            // —— 重复打开幂等：只换内容，不重复初始化 ——
            _hud.PressBuildDetail("house_a");
            _hud.PressBuildDetail("house_a");
            int repeatRows = _hud.BuildDetailRowCount;
            bool repeatOk = houseDef is not null
                && _hud.BuildDetailOpen
                && _hud.BuildPanelOpen
                && overlay.Visible
                && _hud.BuildDetailTitle == "住宅"
                && _hud.BuildDetailTitle == houseDef.Name
                && repeatRows == 15
                && RowsMatch(ExpectedRows(houseDef));
            detail.Append("repeatOk=").Append(repeatOk).Append('\n');
            ok &= repeatOk;

            // —— 五条关闭路径：关闭按钮 / 返回键 / 点遮罩 / 切 tab / 切回操作栏 ——
            _hud.CloseStory();
            _hud.PressBuildDetailClose();
            closeOk = !_hud.BuildDetailOpen && _hud.BuildPanelOpen && !overlay.Visible;

            _hud.CloseStory();
            _hud.PressBuildDetail("house_a");
            bool backConsumed = _hud.TryHandleBack();
            backOk = backConsumed
                && !_hud.BuildDetailOpen
                && _hud.BuildPanelOpen
                && !overlay.Visible;

            _hud.PressBuildDetail("house_a");
            _hud.PressBuildDetailBackdrop();
            dimOk = !_hud.BuildDetailOpen && _hud.BuildPanelOpen && !overlay.Visible;

            _hud.PressBuildDetail("house_a");
            _hud.OpenWarehouse();
            bool modeCloseOk = !_hud.BuildDetailOpen && !overlay.Visible;

            _hud.OpenBuilds();
            _hud.PressBuildDetail("house_a");
            _hud.OpenActions();
            bool actionsCloseOk = !_hud.BuildDetailOpen
                && !overlay.Visible
                && !_hud.BuildModeActive;
            detail.Append("close=").Append(closeOk)
                .Append(" back=").Append(backOk)
                .Append(" dim=").Append(dimOk)
                .Append(" mode=").Append(modeCloseOk)
                .Append(" actions=").Append(actionsCloseOk).Append('\n');
            ok &= closeOk && backOk && dimOk && modeCloseOk && actionsCloseOk;

            // —— 互斥/不穿透：建造 tab 未开 / 未知 id / 空 id / 分类 / 采集面板 / 放置模式 ——
            _hud.OpenActions();
            _hud.OpenBuildDetail("house_a");
            bool closedPanelOk = !_hud.BuildDetailOpen && !overlay.Visible;
            _hud.OpenBuilds();
            _hud.OpenBuildDetail("no_such_building");
            _hud.OpenBuildDetail(string.Empty);
            _hud.PressBuildDetail("no_such_building");
            bool unknownIdOk = !_hud.BuildDetailOpen && !overlay.Visible;

            _hud.SelectBuildCategory("road");
            bool roadCategoryOk = !_hud.BuildDetailEnabled("house_a");
            _hud.SelectBuildCategory("all");
            bool allCategoryOk = _hud.BuildDetailEnabled("house_a");

            _hud.PressBuildDetail("house_a");
            bool detailBeforeGathering = _hud.BuildDetailOpen;
            _hud.OpenGathering();
            bool mutexGatheringOk = detailBeforeGathering
                && !_hud.BuildDetailOpen
                && !overlay.Visible
                && _hud.GatherPanelOpen;
            _hud.CloseGathering();

            int plotValue = FindBackKeyPlotValue(sim);
            _world.SelectPlot(plotValue);
            _hud.OpenBuilds();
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

            _hud.PressBuildDetail("house_a");
            bool openStateOk = _hud.BuildDetailOpen
                && _hud.BuildPanelOpen
                && overlay.Visible
                && GoldOf(sim) == stateGold
                && sim.Tick == stateTick
                && sim.IsPaused == statePaused
                && sim.Speed == stateSpeed
                && _world.SelectedPlot == stateSelection
                && StockMatches(stockBefore);
            _hud.PressBuildDetail("workshop");
            bool switchStateOk = _hud.BuildDetailOpen
                && GoldOf(sim) == stateGold
                && sim.Tick == stateTick
                && sim.IsPaused == statePaused
                && sim.Speed == stateSpeed
                && _world.SelectedPlot == stateSelection
                && StockMatches(stockBefore);
            _hud.CloseBuildDetail();

            _hud.PressBuildBuilding("house_a");
            bool placementActive = _hud.BuildModeActive;
            _hud.OpenBuildDetail("house_a");
            bool placementBlocksOk = placementActive
                && _hud.BuildModeActive
                && !_hud.BuildDetailOpen
                && !overlay.Visible;
            _hud.CancelBuildMode();
            _hud.OpenBuildDetail("house_a");
            bool afterCancelOk = !_hud.BuildModeActive
                && _hud.BuildDetailOpen
                && overlay.Visible;

            detail.Append("closedPanel=").Append(closedPanelOk)
                .Append(" unknownId=").Append(unknownIdOk)
                .Append(" roadCategory=").Append(roadCategoryOk)
                .Append(" allCategory=").Append(allCategoryOk)
                .Append(" state=").Append(openStateOk && switchStateOk)
                .Append(" mutexGathering=").Append(mutexGatheringOk)
                .Append(" placement=").Append(placementBlocksOk)
                .Append(" afterCancel=").Append(afterCancelOk).Append('\n');
            ok &= closedPanelOk && unknownIdOk && roadCategoryOk && allCategoryOk
                && openStateOk && switchStateOk && mutexGatheringOk
                && placementBlocksOk && afterCancelOk;

            _hud.CloseBuildDetail();
            _hud.OpenActions();

            // —— 纯函数：默认探针 / 满值探针 / 空值回退 ——
            var probeDef = new BuildingDef
            {
                Id = "probe_building",
                Name = "探针建筑",
            };
            BuildDetailText.DetailRow[] probeRows = BuildDetailText.Rows(
                probeDef,
                ticksPerHour: 15,
                Array.Empty<string>());
            bool probeOk = probeRows.Length == 15
                && probeRows[0].Label + " " + probeRows[0].Value == "说明 无"
                && probeRows[1].Label + " " + probeRows[1].Value == "造价 0 金"
                && probeRows[2].Label + " " + probeRows[2].Value == "工期 立即"
                && probeRows[3].Label + " " + probeRows[3].Value == "占地 无"
                && probeRows[4].Label + " " + probeRows[4].Value == "住房 无"
                && probeRows[5].Label + " " + probeRows[5].Value == "月维护 0 金"
                && probeRows[6].Label + " " + probeRows[6].Value == "拆除费 0 金"
                && probeRows[7].Label + " " + probeRows[7].Value == "特殊效果 无"
                && probeRows[8].Label + " " + probeRows[8].Value == "移动加成 无"
                && probeRows[9].Label + " " + probeRows[9].Value == "收获加成 无"
                && probeRows[10].Label + " " + probeRows[10].Value == "人气 0"
                && probeRows[11].Label + " " + probeRows[11].Value == "吸引力 0"
                && probeRows[12].Label + " " + probeRows[12].Value == "地力 0"
                && probeRows[13].Label + " " + probeRows[13].Value == "四季产量 无"
                && probeRows[14].Label + " " + probeRows[14].Value == "内置物件 无";

            var valueDef = new BuildingDef
            {
                Id = "probe_value",
                Name = "探针满值",
                Description = " 说明 ",
                BuildCost = 250,
                BuildTicks = 600,
                WidthCells = 3,
                HeightCells = 4,
                Housing = 3,
                Upkeep = 12,
                Removal = 34,
                Effect = BuildingEffect.AutoWater,
                MoveBonus = 2,
                HarvestBonusBp = 2000,
                Popular = 5,
                Appeal = 6,
                GroundPower = 7,
                SeasonBonusPercent = new[] { 10, 0, 0, 0 },
            };
            BuildDetailText.DetailRow[] valueRows = BuildDetailText.Rows(
                valueDef,
                ticksPerHour: 15,
                new[] { "木牌", "" });
            bool valueOk = valueRows.Length == 15
                && valueRows[0].Label + " " + valueRows[0].Value == "说明 说明"
                && valueRows[1].Label + " " + valueRows[1].Value == "造价 250 金"
                && valueRows[2].Label + " " + valueRows[2].Value == "工期 40 小时"
                && valueRows[3].Label + " " + valueRows[3].Value == "占地 3 × 4"
                && valueRows[4].Label + " " + valueRows[4].Value == "住房 3"
                && valueRows[5].Label + " " + valueRows[5].Value == "月维护 12 金"
                && valueRows[6].Label + " " + valueRows[6].Value == "拆除费 34 金"
                && valueRows[7].Label + " " + valueRows[7].Value == "特殊效果 自动浇水"
                && valueRows[8].Label + " " + valueRows[8].Value == "移动加成 +2 格"
                && valueRows[9].Label + " " + valueRows[9].Value == "收获加成 2000（万分比）"
                && valueRows[10].Label + " " + valueRows[10].Value == "人气 5"
                && valueRows[11].Label + " " + valueRows[11].Value == "吸引力 6"
                && valueRows[12].Label + " " + valueRows[12].Value == "地力 7"
                && valueRows[13].Label + " " + valueRows[13].Value
                    == "四季产量 春 10% · 夏 0% · 秋 0% · 冬 0%"
                && valueRows[14].Label + " " + valueRows[14].Value == "内置物件 木牌";

            bool helperOk = BuildDetailText.DurationText(7, 15) == "7 tick"
                && BuildDetailText.DurationText(7, 0) == "7 tick"
                && BuildDetailText.DurationText(0, 15) == "立即"
                && BuildDetailText.SizeText(0, 8) == "无"
                && BuildDetailText.HousingText(0) == "无"
                && BuildDetailText.EffectText(BuildingEffect.None) == "无"
                && BuildDetailText.EffectText(BuildingEffect.AutoWater) == "自动浇水"
                && BuildDetailText.MoveBonusText(0) == "无"
                && BuildDetailText.BonusBpText(0) == "无"
                && BuildDetailText.SeasonBonusText(Array.Empty<int>()) == "无"
                && BuildDetailText.SeasonBonusText(new[] { 5 })
                    == "春 5% · 夏 0% · 秋 0% · 冬 0%"
                && BuildDetailText.ChipItemsText(Array.Empty<string>()) == "无"
                && BuildDetailText.ChipItemsText(new[] { "", " " }) == "无"
                && BuildDetailText.CommentText("   ") == "无";
            detail.Append("pure probe=").Append(probeOk)
                .Append(" value=").Append(valueOk)
                .Append(" helper=").Append(helperOk).Append('\n');
            ok &= probeOk && valueOk && helperOk;
        }
        catch (Exception exception)
        {
            ok = false;
            detail.Append("exception=").Append(exception.Message).Append('\n');
        }
        finally
        {
            _hud.CloseBuildDetail();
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

        report = "builddetail[smoke] buildings=" + buildingCount
            + " close=" + closeOk
            + " back=" + backOk
            + " dim=" + dimOk
            + " ok=" + ok + "\n"
            + "builddetailDetail: " + detail.ToString().TrimEnd('\n')
            + "\n";
        return ok;
    }

    private string BuildDetailRowsText(int count)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            builder.Append(_hud.BuildDetailRowText(i)).Append('\n');
        }

        return builder.ToString();
    }

    private void AppendBuildDetailRows(StringBuilder builder, string prefix, int count)
    {
        for (int i = 0; i < count; i++)
        {
            builder.Append(prefix).Append(i).Append(": ")
                .Append(_hud.BuildDetailRowText(i)).Append('\n');
        }
    }
}
