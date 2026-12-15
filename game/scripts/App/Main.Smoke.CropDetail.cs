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
    /// 作物详情浮层 smoke：独立新档驱动，结束时重绑原实例，不污染后续断言。
    /// 覆盖种子标题行「详情」入口、12 行只读字段、切换/未解锁/幂等、关闭路径、
    /// 面板互斥、不改模拟状态与纯文案函数。
    /// </summary>
    private bool RunCropDetailSmoke(out string report)
    {
        if (_factory is null || _content is null)
        {
            report = "cropdetail[smoke] crops=0 close=False back=False dim=True ok=False\n"
                + "cropdetailDetail: exception=missing factory/content\n";
            return false;
        }

        ISimulation liveSim = _simHost.Simulation;
        ISimulation sim = _factory.CreateNew(
            _content,
            new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        var detail = new StringBuilder();
        bool ok = true;
        IContent content = sim.Content;
        int cropCount = 0;
        for (int i = 0; i < content.Crops.Count; i++)
        {
            if (content.Crops[i].Plantable)
            {
                cropCount++;
            }
        }

        bool closeOk = false;
        bool backOk = false;
        bool dimOk = false;
        Control overlay = _hud.GetNode<Control>("CropDetailOverlay");

        var seasonNames = new List<string>();
        IReadOnlyList<SeasonDef> seasons = content.Calendar.Seasons;
        for (int i = 0; i < seasons.Count; i++)
        {
            seasonNames.Add(seasons[i].Name ?? string.Empty);
        }

        bool IsUnlocked(string cropId) =>
            content.Crops.TryGetHandle(cropId, out int handle)
            && sim.Rules.Unlocks.IsCropAllowed(handle);

        CropDetailText.DetailRow[] ExpectedRows(
            CropDef definition,
            bool unlocked,
            string unlockHint) =>
            CropDetailText.Rows(
                definition,
                sim.Calendar.TicksPerHour,
                unlocked,
                unlockHint,
                seasonNames);

        bool RowsMatch(CropDetailText.DetailRow[] expected)
        {
            int count = _hud.CropDetailRowCount;
            bool match = count == expected.Length;
            for (int i = 0; i < count && i < expected.Length; i++)
            {
                match &= _hud.CropDetailRowText(i)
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
            _hud.CloseCropDetail();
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

            bool initialOk = !_hud.CropDetailOpen && !overlay.Visible;
            detail.Append("initial=").Append(initialOk).Append('\n');
            ok &= initialOk;

            content.Crops.TryGet("carrot", out CropDef? carrotDef, out _);
            content.Crops.TryGet("corn", out CropDef? cornDef, out _);
            content.Crops.TryGet("strawberry", out CropDef? strawberryDef, out _);

            // —— 种子标题行「详情」：胡萝卜 12 行只读字段 ——
            _hud.OpenSeeds();
            bool seedDetailEnabled = _hud.SeedDetailEnabled;
            string cropBefore = _hud.CurrentCropId;
            _hud.PressSeedDetail();
            int carrotRows = _hud.CropDetailRowCount;
            string carrotText = CropDetailRowsText(carrotRows);
            bool carrotOk = false;
            if (carrotDef is not null)
            {
                string[] carrotExpected =
                {
                    "可播种 是",
                    "种子价 " + carrotDef.SeedCost + " 金",
                    "基础售价 30 金",
                    "生长时长 40 小时",
                    "生长阶段 4",
                    "单次产量 5",
                    "最多收获 1",
                    "可种季节 全季",
                    "需水区间 10 ~ 90",
                    "丰收概率 无",
                    "解锁 已解锁",
                    "四维口味 12 · 8 · 6 · 10",
                };
                string carrotExpectedText = string.Join("\n", carrotExpected) + "\n";
                carrotOk = seedDetailEnabled
                    && cropBefore == "carrot"
                    && _hud.CropDetailOpen
                    && _hud.SeedPanelOpen
                    && overlay.Visible
                    && _hud.CropDetailTitle == "胡萝卜"
                    && _hud.CropDetailTitle == carrotDef.Name
                    && _hud.CropDetailKind == CropDetailText.KindText
                    && _hud.CropDetailKind == "作物"
                    && carrotRows == 12
                    && RowsMatch(ExpectedRows(carrotDef, IsUnlocked("carrot"), string.Empty))
                    && carrotText == carrotExpectedText;
            }

            detail.Append("carrotOk=").Append(carrotOk)
                .Append(" title=").Append(_hud.CropDetailTitle)
                .Append(" kind=").Append(_hud.CropDetailKind)
                .Append(" rows=").Append(carrotRows).Append('\n');
            AppendCropDetailRows(detail, "carrotRow", carrotRows);
            ok &= carrotOk;

            // —— 不关浮层直接点玉米格：SelectSeed 收起种子面板，再打开详情切到玉米 ——
            _hud.SeedCellButton("corn")?.EmitSignal(BaseButton.SignalName.Pressed);
            bool selectedCorn = _hud.CurrentCropId == "corn"
                && !_hud.CropDetailOpen
                && !_hud.SeedPanelOpen
                && !overlay.Visible;
            _hud.OpenSeeds();
            _hud.PressSeedDetail();
            int cornRows = _hud.CropDetailRowCount;
            string cornText = CropDetailRowsText(cornRows);
            bool cornOk = false;
            if (cornDef is not null)
            {
                string[] cornExpected =
                {
                    "可播种 是",
                    "种子价 14 金",
                    "基础售价 55 金",
                    "生长时长 40 小时",
                    "生长阶段 4",
                    "单次产量 7",
                    "最多收获 1",
                    "可种季节 全季",
                    "需水区间 10 ~ 90",
                    "丰收概率 无",
                    "解锁 已解锁",
                    "四维口味 9 · 11 · 7 · 6",
                };
                string cornExpectedText = string.Join("\n", cornExpected) + "\n";
                cornOk = selectedCorn
                    && _hud.CropDetailOpen
                    && _hud.SeedPanelOpen
                    && overlay.Visible
                    && _hud.CropDetailTitle == "玉米"
                    && _hud.CropDetailTitle == cornDef.Name
                    && _hud.CropDetailKind == CropDetailText.KindText
                    && cornRows == 12
                    && RowsMatch(ExpectedRows(cornDef, IsUnlocked("corn"), string.Empty))
                    && cornText == cornExpectedText;
            }

            detail.Append("cornOk=").Append(cornOk)
                .Append(" title=").Append(_hud.CropDetailTitle)
                .Append(" rows=").Append(cornRows).Append('\n');
            AppendCropDetailRows(detail, "cornRow", cornRows);
            ok &= cornOk;

            // —— 未解锁草莓：解锁行显示执照提示，「详情」按钮回到当前选中种子 ——
            _hud.OpenCropDetail("strawberry");
            int strawberryRows = _hud.CropDetailRowCount;
            string strawberryText = CropDetailRowsText(strawberryRows);
            bool strawberryOk = false;
            if (strawberryDef is not null)
            {
                const string strawberryHint = "草莓执照（160 金）";
                string[] strawberryExpected =
                {
                    "可播种 是",
                    "种子价 22 金",
                    "基础售价 95 金",
                    "生长时长 40 小时",
                    "生长阶段 4",
                    "单次产量 9",
                    "最多收获 1",
                    "可种季节 全季",
                    "需水区间 10 ~ 90",
                    "丰收概率 无",
                    "解锁 " + strawberryHint,
                    "四维口味 20 · 15 · 13 · 22",
                };
                string strawberryExpectedText = string.Join("\n", strawberryExpected) + "\n";
                strawberryOk = _hud.CropDetailOpen
                    && _hud.SeedPanelOpen
                    && overlay.Visible
                    && _hud.CropDetailTitle == "草莓"
                    && _hud.CropDetailTitle == strawberryDef.Name
                    && strawberryRows == 12
                    && RowsMatch(ExpectedRows(
                        strawberryDef,
                        IsUnlocked("strawberry"),
                        strawberryHint))
                    && strawberryText == strawberryExpectedText;
            }

            detail.Append("strawberryOk=").Append(strawberryOk)
                .Append(" title=").Append(_hud.CropDetailTitle)
                .Append(" rows=").Append(strawberryRows).Append('\n');
            AppendCropDetailRows(detail, "strawberryRow", strawberryRows);

            _hud.PressSeedDetail();
            bool switchBackOk = cornDef is not null
                && _hud.CropDetailOpen
                && _hud.CropDetailTitle == "玉米"
                && _hud.CropDetailTitle == cornDef.Name
                && _hud.CropDetailRowCount == 12;
            detail.Append("switchBack=").Append(switchBackOk)
                .Append(" title=").Append(_hud.CropDetailTitle)
                .Append(" rows=").Append(_hud.CropDetailRowCount).Append('\n');
            ok &= strawberryOk && switchBackOk;

            // —— 重复打开幂等：只换内容，不重复初始化 ——
            _hud.OpenCropDetail("carrot");
            _hud.OpenCropDetail("carrot");
            int repeatRows = _hud.CropDetailRowCount;
            bool repeatOk = carrotDef is not null
                && _hud.CropDetailOpen
                && _hud.SeedPanelOpen
                && overlay.Visible
                && _hud.CropDetailTitle == "胡萝卜"
                && _hud.CropDetailTitle == carrotDef.Name
                && repeatRows == 12
                && RowsMatch(ExpectedRows(carrotDef, IsUnlocked("carrot"), string.Empty));
            detail.Append("repeatOk=").Append(repeatOk).Append('\n');
            ok &= repeatOk;

            // —— 五条关闭路径：关闭按钮 / 返回键 / 点遮罩 / 切 tab / 切回操作栏 ——
            _hud.CloseStory();
            _hud.PressCropDetailClose();
            closeOk = !_hud.CropDetailOpen && _hud.SeedPanelOpen && !overlay.Visible;

            _hud.CloseStory();
            _hud.OpenCropDetail("carrot");
            bool backConsumed = _hud.TryHandleBack();
            backOk = backConsumed
                && !_hud.CropDetailOpen
                && _hud.SeedPanelOpen
                && !overlay.Visible;

            _hud.OpenCropDetail("carrot");
            _hud.PressCropDetailBackdrop();
            dimOk = !_hud.CropDetailOpen && _hud.SeedPanelOpen && !overlay.Visible;

            _hud.OpenCropDetail("carrot");
            _hud.OpenWarehouse();
            bool modeCloseOk = !_hud.CropDetailOpen && !overlay.Visible;

            _hud.OpenSeeds();
            _hud.OpenCropDetail("carrot");
            _hud.OpenActions();
            bool actionsCloseOk = !_hud.CropDetailOpen
                && !overlay.Visible;
            detail.Append("close=").Append(closeOk)
                .Append(" back=").Append(backOk)
                .Append(" dim=").Append(dimOk)
                .Append(" mode=").Append(modeCloseOk)
                .Append(" actions=").Append(actionsCloseOk).Append('\n');
            ok &= closeOk && backOk && dimOk && modeCloseOk && actionsCloseOk;

            // —— 互斥/不穿透：种子面板未开 / 未知 id / 空 id / 采集面板 / 建造 tab ——
            _hud.OpenActions();
            _hud.OpenCropDetail("carrot");
            bool closedPanelOk = !_hud.CropDetailOpen && !overlay.Visible;

            _hud.OpenSeeds();
            _hud.OpenCropDetail("no_such_crop");
            _hud.OpenCropDetail(string.Empty);
            bool unknownIdOk = !_hud.CropDetailOpen && !overlay.Visible;

            _hud.PressSeedDetail();
            bool detailBeforeGathering = _hud.CropDetailOpen;
            _hud.OpenGathering();
            bool mutexGatheringOk = detailBeforeGathering
                && !_hud.CropDetailOpen
                && !overlay.Visible
                && _hud.GatherPanelOpen;
            _hud.CloseGathering();

            _hud.OpenSeeds();
            _hud.OpenCropDetail("carrot");
            bool detailBeforeBuilds = _hud.CropDetailOpen;
            _hud.OpenBuilds();
            bool mutexBuildsOk = detailBeforeBuilds
                && !_hud.CropDetailOpen
                && !overlay.Visible
                && _hud.BuildPanelOpen;
            _hud.OpenActions();

            // —— 打开/切换详情不改模拟状态与选中 ——
            int plotValue = FindBackKeyPlotValue(sim);
            _world.SelectPlot(plotValue);
            _hud.OpenSeeds();
            long stateGold = GoldOf(sim);
            long stateTick = sim.Tick;
            bool statePaused = sim.IsPaused;
            int stateSpeed = sim.Speed;
            int stateSelection = _world.SelectedPlot;
            string stateCrop = _hud.CurrentCropId;
            int unitCount = content.Crops.Count;
            var stockBefore = new int[unitCount];
            for (int i = 0; i < unitCount; i++)
            {
                stockBefore[i] = sim.Rules.Inventory.CountUnits(i);
            }

            _hud.PressSeedDetail();
            bool openStateOk = _hud.CropDetailOpen
                && _hud.SeedPanelOpen
                && overlay.Visible
                && GoldOf(sim) == stateGold
                && sim.Tick == stateTick
                && sim.IsPaused == statePaused
                && sim.Speed == stateSpeed
                && _world.SelectedPlot == stateSelection
                && _hud.CurrentCropId == stateCrop
                && StockMatches(stockBefore);
            _hud.OpenCropDetail("corn");
            bool switchStateOk = _hud.CropDetailOpen
                && GoldOf(sim) == stateGold
                && sim.Tick == stateTick
                && sim.IsPaused == statePaused
                && sim.Speed == stateSpeed
                && _world.SelectedPlot == stateSelection
                && _hud.CurrentCropId == stateCrop
                && StockMatches(stockBefore);
            _hud.CloseCropDetail();

            detail.Append("closedPanel=").Append(closedPanelOk)
                .Append(" unknownId=").Append(unknownIdOk)
                .Append(" state=").Append(openStateOk && switchStateOk)
                .Append(" mutexGathering=").Append(mutexGatheringOk)
                .Append(" mutexBuilds=").Append(mutexBuildsOk).Append('\n');
            ok &= closedPanelOk && unknownIdOk && openStateOk && switchStateOk
                && mutexGatheringOk && mutexBuildsOk;

            _hud.OpenActions();

            // —— 纯函数：默认探针 / 产物探针 / 满值探针 / helper ——
            string[] names = { "春", "夏", "秋", "冬" };

            // 契约 CropDef.MaxHarvests 默认 1；这里显式置 0 覆盖「无」回退。
            var probeDef = new CropDef
            {
                Id = "probe_crop",
                Name = "探针作物",
                MaxHarvests = 0,
            };
            CropDetailText.DetailRow[] probeRows = CropDetailText.Rows(
                probeDef,
                15,
                true,
                string.Empty,
                names);
            string probeExpected = string.Join(
                "\n",
                new[]
                {
                    "可播种 是",
                    "种子价 无",
                    "基础售价 无",
                    "生长时长 无",
                    "生长阶段 无",
                    "单次产量 无",
                    "最多收获 无",
                    "可种季节 全季",
                    "需水区间 无",
                    "丰收概率 无",
                    "解锁 已解锁",
                    "四维口味 无",
                }) + "\n";
            bool probeOk = probeRows.Length == 12
                && RowsText(probeRows) == probeExpected;

            var productDef = new CropDef
            {
                Id = "probe_product",
                Name = "探针产物",
                Plantable = false,
                StageCount = 1,
                YieldUnits = 1,
                MaxHarvests = 1,
                SellPrice = 35,
                WaterRangeMin = 0,
                WaterRangeMax = 100,
                Seasons = Array.Empty<int>(),
            };
            CropDetailText.DetailRow[] productRows = CropDetailText.Rows(
                productDef,
                15,
                true,
                string.Empty,
                names);
            string productExpected = string.Join(
                "\n",
                new[]
                {
                    "可播种 否",
                    "种子价 无",
                    "基础售价 35 金",
                    "生长时长 无",
                    "生长阶段 1",
                    "单次产量 1",
                    "最多收获 1",
                    "可种季节 无",
                    "需水区间 无",
                    "丰收概率 无",
                    "解锁 已解锁",
                    "四维口味 无",
                }) + "\n";
            bool productOk = productRows.Length == 12
                && RowsText(productRows) == productExpected;

            var valueDef = new CropDef
            {
                Id = "probe_value",
                Name = "探针满值",
                Plantable = true,
                GrowTicks = 600,
                StageCount = 4,
                YieldUnits = 5,
                MaxHarvests = 3,
                SellPrice = 30,
                SeedCost = 12,
                WaterRangeMin = 10,
                WaterRangeMax = 90,
                Seasons = new[] { 0, 2 },
                BumperCropRatio = 8,
                Taste = new[] { 12, 8, 6, 10 },
            };
            CropDetailText.DetailRow[] valueRows = CropDetailText.Rows(
                valueDef,
                15,
                false,
                "草莓执照（160 金）",
                names);
            string valueExpected = string.Join(
                "\n",
                new[]
                {
                    "可播种 是",
                    "种子价 12 金",
                    "基础售价 30 金",
                    "生长时长 40 小时",
                    "生长阶段 4",
                    "单次产量 5",
                    "最多收获 3",
                    "可种季节 春 · 秋",
                    "需水区间 10 ~ 90",
                    "丰收概率 1/8",
                    "解锁 草莓执照（160 金）",
                    "四维口味 12 · 8 · 6 · 10",
                }) + "\n";
            bool valueOk = valueRows.Length == 12
                && RowsText(valueRows) == valueExpected;

            bool helperOk = CropDetailText.DurationText(7, 15) == "7 tick"
                && CropDetailText.DurationText(7, 0) == "7 tick"
                && CropDetailText.DurationText(0, 15) == "无"
                && CropDetailText.GoldText(0) == "无"
                && CropDetailText.CountText(0) == "无"
                && CropDetailText.BoolText(false) == "否"
                && CropDetailText.SeasonsText(Array.Empty<int>(), names, true) == "全季"
                && CropDetailText.SeasonsText(Array.Empty<int>(), names, false) == "无"
                && CropDetailText.SeasonsText(new[] { 9, -1 }, names, true) == "无"
                && CropDetailText.SeasonsText(new[] { 3 }, names, true) == "冬"
                && CropDetailText.WaterRangeText(true, 50, 10) == "无"
                && CropDetailText.UnlockText(false, "  ") == "未解锁"
                && CropDetailText.BumperCropText(0) == "无"
                && CropDetailText.TasteText(Array.Empty<int>()) == "无";
            detail.Append("pure probe=").Append(probeOk)
                .Append(" product=").Append(productOk)
                .Append(" value=").Append(valueOk)
                .Append(" helper=").Append(helperOk).Append('\n');
            ok &= probeOk && productOk && valueOk && helperOk;
        }
        catch (Exception exception)
        {
            ok = false;
            detail.Append("exception=").Append(exception.Message).Append('\n');
        }
        finally
        {
            _hud.CloseCropDetail();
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

        report = "cropdetail[smoke] crops=" + cropCount
            + " close=" + closeOk
            + " back=" + backOk
            + " dim=" + dimOk
            + " ok=" + ok + "\n"
            + "cropdetailDetail: " + detail.ToString().TrimEnd('\n')
            + "\n";
        return ok;
    }

    private static string RowsText(IReadOnlyList<CropDetailText.DetailRow> rows)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < rows.Count; i++)
        {
            builder.Append(rows[i].Label).Append(' ').Append(rows[i].Value).Append('\n');
        }

        return builder.ToString();
    }

    private string CropDetailRowsText(int count)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            builder.Append(_hud.CropDetailRowText(i)).Append('\n');
        }

        return builder.ToString();
    }

    private void AppendCropDetailRows(StringBuilder builder, string prefix, int count)
    {
        for (int i = 0; i < count; i++)
        {
            builder.Append(prefix).Append(i).Append(": ")
                .Append(_hud.CropDetailRowText(i)).Append('\n');
        }
    }
}
