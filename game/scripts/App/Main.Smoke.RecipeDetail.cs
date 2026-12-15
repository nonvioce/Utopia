using System;
using System.Collections.Generic;
using System.Text;
using Funfun.Game.Sim;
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
    /// 加工/组合配方详情浮层 smoke：独立新档驱动，结束时重绑原实例，不污染后续断言。
    /// 覆盖行内详情入口、内容与 Validate 状态同源、补料/开工/组合后刷新、三条关闭路径、
    /// 互斥/不改状态与纯函数。
    /// </summary>
    private bool RunRecipeDetailSmoke(out string report)
    {
        if (_factory is null || _content is null)
        {
            report = "recipedetail[smoke] factory=0 combine=0 close=False back=False dim=True ok=False\n"
                + "recipedetailDetail: exception=missing factory/content\n";
            return false;
        }

        ISimulation liveSim = _simHost.Simulation;
        ISimulation sim = _factory.CreateNew(
            _content,
            new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        var detail = new StringBuilder();
        bool ok = true;
        int factoryCount = sim.Content.FactoryRecipes.Count;
        int combineCount = sim.Content.CombinationRecipes.Count;
        bool closeOk = false;
        bool backOk = false;
        bool dimOk = false;
        Control overlay = _hud.GetNode<Control>("RecipeDetailOverlay");
        IContent content = sim.Content;

        string CropName(string cropId) =>
            content.Crops.TryGet(cropId, out CropDef? crop, out _)
            && crop is not null
            && !string.IsNullOrEmpty(crop.Name)
                ? crop.Name
                : cropId;

        string BuildingName(FactoryRecipeDef definition) =>
            content.Buildings.TryGet(definition.Building, out BuildingDef? building, out _)
            && building is not null
                ? building.Name ?? string.Empty
                : string.Empty;

        RecipeDetailText.DetailRow[] ExpectedFactoryRows(FactoryRecipeDef definition)
        {
            CommandResult check = _simHost.ValidateStartFactoryJob(definition.Id);
            bool canRun = check.IsSuccess;
            string errorText = canRun ? string.Empty : CommandErrorText.Describe(check);
            return RecipeDetailText.FactoryRows(
                definition,
                BuildingName(definition),
                RecipeDetailText.InputsText(definition.Inputs, CropName),
                RecipeDetailText.OutputText(
                    CropName(definition.OutputCrop),
                    definition.OutputUnits),
                RecipeDetailText.DurationText(
                    definition.DurationTicks,
                    sim.Calendar.TicksPerHour),
                RecipeDetailText.ElementWeightsText(definition.ElementWeights),
                canRun,
                errorText);
        }

        RecipeDetailText.DetailRow[] ExpectedCombinationRows(
            CombinationRecipeDef definition)
        {
            CommandResult check = _simHost.ValidateCombine(definition.Id);
            bool canRun = check.IsSuccess;
            string errorText = canRun ? string.Empty : CommandErrorText.Describe(check);
            return RecipeDetailText.CombinationRows(
                definition,
                RecipeDetailText.InputsText(definition.Inputs, CropName),
                RecipeDetailText.OutputText(
                    CropName(definition.OutputCrop),
                    definition.OutputUnits),
                canRun,
                errorText);
        }

        bool RowsMatch(RecipeDetailText.DetailRow[] expected)
        {
            int count = _hud.RecipeDetailRowCount;
            bool match = count == expected.Length;
            for (int i = 0; i < count && i < expected.Length; i++)
            {
                match &= _hud.RecipeDetailRowText(i)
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

            // dev 新档实际带有胡萝卜/玉米/南瓜库存；走契约命令卖出清空，
            // 让详情覆盖「原料不够」状态，再走契约种植/收获补足。
            string[] clearCrops = { "carrot", "corn", "pumpkin" };
            for (int i = 0; i < clearCrops.Length; i++)
            {
                if (content.Crops.TryGetHandle(clearCrops[i], out int clearHandle))
                {
                    int units = sim.Rules.Inventory.CountUnits(clearHandle);
                    if (units > 0)
                    {
                        _simHost.TrySell(clearCrops[i], units);
                    }
                }
            }

            bool initialOk = !_hud.RecipeDetailOpen && !overlay.Visible;
            detail.Append("initial=").Append(initialOk).Append('\n');
            ok &= initialOk;

            content.FactoryRecipes.TryGet("stew_pot", out FactoryRecipeDef? stewDef, out _);
            content.FactoryRecipes.TryGet("mill_flour", out FactoryRecipeDef? millDef, out _);
            content.CombinationRecipes.TryGet(
                "veggie_stew",
                out CombinationRecipeDef? veggieDef,
                out _);
            content.Buildings.TryGet("workshop", out BuildingDef? workshopDef, out _);
            string workshopName = workshopDef?.Name ?? string.Empty;
            string carrotName = CropName("carrot");
            string pumpkinName = CropName("pumpkin");
            string cornName = CropName("corn");
            string flourName = CropName("flour");
            string stewName = CropName("stew");

            // —— 炖菜预制（加工）：8 行只读字段，当前状态来自 ValidateStartFactoryJob ——
            _hud.OpenBuilds();
            bool detailEnabled = _hud.FactoryRecipeDetailEnabled("stew_pot")
                && _hud.CombinationRecipeDetailEnabled("veggie_stew");
            _hud.PressFactoryRecipeDetail("stew_pot");
            int stewRows = _hud.RecipeDetailRowCount;
            string stewText = RecipeDetailRowsText(stewRows);
            bool stewOk = stewDef is not null
                && detailEnabled
                && _hud.RecipeDetailOpen
                && _hud.BuildPanelOpen
                && overlay.Visible
                && _hud.RecipeDetailTitle == stewDef.Name
                && _hud.RecipeDetailKind == RecipeDetailText.FactoryKindText
                && _hud.RecipeDetailKind == "加工"
                && stewRows == 8
                && RowsMatch(ExpectedFactoryRows(stewDef))
                && stewText.Contains("类型 加工", StringComparison.Ordinal)
                && stewText.Contains("所需建筑 " + workshopName, StringComparison.Ordinal)
                && stewText.Contains(
                    "原料 " + carrotName + " × 2 + " + pumpkinName + " × 1",
                    StringComparison.Ordinal)
                && stewText.Contains("成品 " + stewName + " × 1", StringComparison.Ordinal)
                && stewText.Contains("加工时长 8 小时", StringComparison.Ordinal)
                && stewText.Contains(
                    "元素权重 甜 5000 · 酸 5000（万分比）",
                    StringComparison.Ordinal)
                && stewText.Contains("说明 " + stewDef.Description, StringComparison.Ordinal)
                && stewText.Contains("炖菜", StringComparison.Ordinal)
                && stewText.Contains(
                    "当前状态 不可开工 · 原料不够",
                    StringComparison.Ordinal);
            detail.Append("stewOk=").Append(stewOk)
                .Append(" title=").Append(_hud.RecipeDetailTitle)
                .Append(" kind=").Append(_hud.RecipeDetailKind)
                .Append(" rows=").Append(stewRows).Append('\n');
            AppendRecipeDetailRows(detail, "stewRow", stewRows);
            ok &= stewOk;

            // —— 不关面板/浮层切到磨面粉：标题/原料/成品/时长/元素权重随配方切换 ——
            _hud.PressFactoryRecipeDetail("mill_flour");
            int millRows = _hud.RecipeDetailRowCount;
            string millText = RecipeDetailRowsText(millRows);
            bool millOk = millDef is not null
                && _hud.RecipeDetailOpen
                && _hud.BuildPanelOpen
                && overlay.Visible
                && _hud.RecipeDetailTitle == millDef.Name
                && _hud.RecipeDetailKind == RecipeDetailText.FactoryKindText
                && millRows == 8
                && RowsMatch(ExpectedFactoryRows(millDef))
                && millText.Contains("类型 加工", StringComparison.Ordinal)
                && millText.Contains(
                    "原料 " + cornName + " × 1",
                    StringComparison.Ordinal)
                && millText.Contains("成品 " + flourName + " × 1", StringComparison.Ordinal)
                && millText.Contains("加工时长 16 小时", StringComparison.Ordinal)
                && millText.Contains("元素权重 甜 10000（万分比）", StringComparison.Ordinal);
            detail.Append("millOk=").Append(millOk)
                .Append(" title=").Append(_hud.RecipeDetailTitle)
                .Append(" kind=").Append(_hud.RecipeDetailKind)
                .Append(" rows=").Append(millRows).Append('\n');
            AppendRecipeDetailRows(detail, "millRow", millRows);
            ok &= millOk;

            // —— 切换组合配方：6 行只读字段，手续费/说明/当前状态同源 ——
            _hud.PressCombinationRecipeDetail("veggie_stew");
            int veggieRows = _hud.RecipeDetailRowCount;
            string veggieText = RecipeDetailRowsText(veggieRows);
            bool veggieOk = veggieDef is not null
                && _hud.RecipeDetailOpen
                && _hud.BuildPanelOpen
                && overlay.Visible
                && _hud.RecipeDetailTitle == veggieDef.Name
                && _hud.RecipeDetailKind == RecipeDetailText.CombinationKindText
                && _hud.RecipeDetailKind == "组合"
                && veggieRows == 6
                && RowsMatch(ExpectedCombinationRows(veggieDef))
                && veggieText.Contains("类型 组合", StringComparison.Ordinal)
                && veggieText.Contains(
                    "原料 " + carrotName + " × 3 + " + pumpkinName + " × 2",
                    StringComparison.Ordinal)
                && veggieText.Contains("成品 " + stewName + " × 1", StringComparison.Ordinal)
                && veggieText.Contains(
                    "手续费 " + veggieDef.GoldCost + " 金",
                    StringComparison.Ordinal)
                && veggieText.Contains("说明 " + veggieDef.Description, StringComparison.Ordinal)
                && veggieText.Contains(
                    "当前状态 不可开工 · 原料不够",
                    StringComparison.Ordinal);
            detail.Append("veggieOk=").Append(veggieOk)
                .Append(" title=").Append(_hud.RecipeDetailTitle)
                .Append(" kind=").Append(_hud.RecipeDetailKind)
                .Append(" rows=").Append(veggieRows).Append('\n');
            AppendRecipeDetailRows(detail, "veggieRow", veggieRows);
            ok &= veggieOk;

            // —— 走契约命令补足原料（种植 → 推进 → 收获）后状态变可开工 ——
            int carrotPlot = FindEmptyPlotValue(sim);
            bool carrotPlanted = carrotPlot != 0
                && _simHost.TryPlant(carrotPlot, "carrot");
            int pumpkinPlot = FindEmptyPlotValue(sim);
            bool pumpkinPlanted = pumpkinPlot != 0
                && _simHost.TryPlant(pumpkinPlot, "pumpkin");
            _simHost.StepTicks(700);
            _simHost.TryHarvest(carrotPlot);
            _simHost.TryHarvest(pumpkinPlot);
            content.Crops.TryGetHandle("carrot", out int carrotHandle);
            content.Crops.TryGetHandle("pumpkin", out int pumpkinHandle);
            bool restocked = carrotPlanted
                && pumpkinPlanted
                && sim.Rules.Inventory.CountUnits(carrotHandle) >= 3
                && sim.Rules.Inventory.CountUnits(pumpkinHandle) >= 2;
            _hud.RefreshBuild();

            _hud.PressFactoryRecipeDetail("stew_pot");
            int restockRows = _hud.RecipeDetailRowCount;
            string restockText = RecipeDetailRowsText(restockRows);
            bool restockFactoryOk = restocked
                && stewDef is not null
                && _hud.RecipeDetailOpen
                && RowsMatch(ExpectedFactoryRows(stewDef))
                && restockText.Contains("当前状态 可开工", StringComparison.Ordinal);
            detail.Append("restockFactoryOk=").Append(restockFactoryOk)
                .Append(" carrots=").Append(sim.Rules.Inventory.CountUnits(carrotHandle))
                .Append(" pumpkins=").Append(sim.Rules.Inventory.CountUnits(pumpkinHandle))
                .Append('\n');
            ok &= restockFactoryOk;

            // 开工后重开详情：状态回到 RecipeLocked 对应文案。
            _hud.PressFactoryRecipe("stew_pot");
            _hud.PressFactoryRecipeDetail("stew_pot");
            int busyRows = _hud.RecipeDetailRowCount;
            string busyRowsText = RecipeDetailRowsText(busyRows);
            string factoryBusyError = CommandErrorText.Describe(
                sim.Validate(new StartFactoryJob("stew_pot")));
            bool factoryBusyOk = stewDef is not null
                && factoryBusyError.Length > 0
                && _hud.RecipeDetailOpen
                && RowsMatch(ExpectedFactoryRows(stewDef))
                && busyRowsText.Contains(
                    "当前状态 不可开工 · " + factoryBusyError,
                    StringComparison.Ordinal);
            detail.Append("factoryBusyOk=").Append(factoryBusyOk)
                .Append(" status=").Append(_hud.RecipeDetailRowText(7)).Append('\n');
            ok &= factoryBusyOk;

            // 组合：补足后先可开工，执行一次后回到原料不够。
            _hud.RefreshBuild();
            _hud.PressCombinationRecipeDetail("veggie_stew");
            int combineReadyRows = _hud.RecipeDetailRowCount;
            string combineReadyText = RecipeDetailRowsText(combineReadyRows);
            bool combineReadyOk = veggieDef is not null
                && _hud.RecipeDetailOpen
                && RowsMatch(ExpectedCombinationRows(veggieDef))
                && combineReadyText.Contains("当前状态 可开工", StringComparison.Ordinal);
            detail.Append("combineReadyOk=").Append(combineReadyOk).Append('\n');
            ok &= combineReadyOk;

            _hud.RefreshBuild();
            _hud.PressCombineRecipe("veggie_stew");
            _hud.PressCombinationRecipeDetail("veggie_stew");
            int combineDoneRows = _hud.RecipeDetailRowCount;
            string combineDoneText = RecipeDetailRowsText(combineDoneRows);
            string combineDoneError = CommandErrorText.Describe(
                sim.Validate(new Combine("veggie_stew")));
            bool combineDoneOk = veggieDef is not null
                && combineDoneError.Length > 0
                && _hud.RecipeDetailOpen
                && RowsMatch(ExpectedCombinationRows(veggieDef))
                && combineDoneText.Contains(
                    "当前状态 不可开工 · 原料不够",
                    StringComparison.Ordinal);
            detail.Append("combineDoneOk=").Append(combineDoneOk)
                .Append(" status=").Append(_hud.RecipeDetailRowText(5)).Append('\n');
            ok &= combineDoneOk;

            // —— 三条关闭路径：关详情不关建造 tab；切 tab 也收起浮层 ——
            _hud.CloseStory();
            _hud.PressRecipeDetailClose();
            closeOk = !_hud.RecipeDetailOpen && _hud.BuildPanelOpen && !overlay.Visible;

            _hud.CloseStory();
            _hud.PressFactoryRecipeDetail("stew_pot");
            bool backConsumed = _hud.TryHandleBack();
            backOk = backConsumed
                && !_hud.RecipeDetailOpen
                && _hud.BuildPanelOpen
                && !overlay.Visible;

            _hud.PressFactoryRecipeDetail("stew_pot");
            _hud.PressRecipeDetailBackdrop();
            dimOk = !_hud.RecipeDetailOpen && _hud.BuildPanelOpen && !overlay.Visible;

            _hud.PressFactoryRecipeDetail("stew_pot");
            _hud.OpenActions();
            bool modeCloseOk = !_hud.RecipeDetailOpen && !overlay.Visible;
            detail.Append("close=").Append(closeOk)
                .Append(" back=").Append(backOk)
                .Append(" dim=").Append(dimOk)
                .Append(" mode=").Append(modeCloseOk).Append('\n');
            ok &= closeOk && backOk && dimOk && modeCloseOk;

            // —— 未开面板 / 未知 id 不打开；互斥；打开详情不改变任何模拟状态 ——
            _hud.OpenActions();
            _hud.OpenFactoryRecipeDetail("stew_pot");
            _hud.OpenCombinationRecipeDetail("veggie_stew");
            bool closedPanelOk = !_hud.RecipeDetailOpen && !overlay.Visible;
            _hud.OpenBuilds();
            _hud.OpenFactoryRecipeDetail("no_such_recipe");
            _hud.OpenCombinationRecipeDetail("no_such_recipe");
            _hud.OpenFactoryRecipeDetail(string.Empty);
            _hud.OpenCombinationRecipeDetail(string.Empty);
            bool unknownIdOk = !_hud.RecipeDetailOpen && !overlay.Visible;

            _hud.PressFactoryRecipeDetail("stew_pot");
            bool detailBeforeGathering = _hud.RecipeDetailOpen;
            _hud.OpenGathering();
            bool mutexGatheringOk = detailBeforeGathering
                && !_hud.RecipeDetailOpen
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

            _hud.PressFactoryRecipeDetail("stew_pot");
            bool factoryStateOk = _hud.RecipeDetailOpen
                && _hud.BuildPanelOpen
                && GoldOf(sim) == stateGold
                && sim.Tick == stateTick
                && sim.IsPaused == statePaused
                && sim.Speed == stateSpeed
                && _world.SelectedPlot == stateSelection
                && StockMatches(stockBefore);
            _hud.PressCombinationRecipeDetail("veggie_stew");
            bool stateOk = factoryStateOk
                && _hud.RecipeDetailOpen
                && _hud.BuildPanelOpen
                && GoldOf(sim) == stateGold
                && sim.Tick == stateTick
                && sim.IsPaused == statePaused
                && sim.Speed == stateSpeed
                && _world.SelectedPlot == stateSelection
                && StockMatches(stockBefore);
            _hud.CloseRecipeDetail();
            _hud.OpenActions();
            detail.Append("closedPanel=").Append(closedPanelOk)
                .Append(" unknownId=").Append(unknownIdOk)
                .Append(" state=").Append(stateOk)
                .Append(" mutexGathering=").Append(mutexGatheringOk).Append('\n');
            ok &= closedPanelOk && unknownIdOk && stateOk && mutexGatheringOk;

            // —— 纯函数：探针定义 / 空值回退 / 元素权重 / 时长 / 状态 ——
            var probeDef = new FactoryRecipeDef
            {
                Id = "probe_recipe",
                Name = "探针配方",
                Description = " ",
                Building = string.Empty,
                Inputs = Array.Empty<FactoryInputDef>(),
                OutputCrop = string.Empty,
                OutputUnits = 0,
                DurationTicks = 7,
                ElementWeights = Array.Empty<int>(),
            };
            RecipeDetailText.DetailRow[] probeRows = RecipeDetailText.FactoryRows(
                probeDef,
                buildingName: "加工坊",
                inputsText: string.Empty,
                outputText: string.Empty,
                durationText: RecipeDetailText.DurationText(7, 15),
                elementText: RecipeDetailText.ElementWeightsText(probeDef.ElementWeights),
                canRun: false,
                errorText: string.Empty);
            bool probeOk = probeRows.Length == 8
                && probeRows[0].Label + " " + probeRows[0].Value == "类型 加工"
                && probeRows[1].Label + " " + probeRows[1].Value == "所需建筑 无"
                && probeRows[2].Label + " " + probeRows[2].Value == "原料 无"
                && probeRows[3].Label + " " + probeRows[3].Value == "成品 无"
                && probeRows[4].Label + " " + probeRows[4].Value == "加工时长 7 tick"
                && probeRows[5].Label + " " + probeRows[5].Value == "元素权重 无"
                && probeRows[6].Label + " " + probeRows[6].Value == "说明 无"
                && probeRows[7].Label + " " + probeRows[7].Value == "当前状态 不可开工"
                && RecipeDetailText.ElementWeightsText(new[] { 0, 0, 0, 0, 0, 0, 0, 0 }) == "无"
                && RecipeDetailText.ElementWeightsText(new[] { 0, 8000, 0, 0, 0, 0, 0, 60 })
                    == "酸 8000 · 口感 60（万分比）"
                && RecipeDetailText.DurationText(240, 15) == "16 小时"
                && RecipeDetailText.DurationText(7, 15) == "7 tick"
                && RecipeDetailText.BuildingText(string.Empty, "加工坊") == "无"
                && RecipeDetailText.BuildingText("workshop", string.Empty) == "workshop"
                && RecipeDetailText.StatusText(true, string.Empty) == "可开工"
                && RecipeDetailText.StatusText(false, "原料不够") == "不可开工 · 原料不够";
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

        report = "recipedetail[smoke] factory=" + factoryCount
            + " combine=" + combineCount
            + " close=" + closeOk
            + " back=" + backOk
            + " dim=" + dimOk
            + " ok=" + ok + "\n"
            + "recipedetailDetail: " + detail.ToString().TrimEnd('\n')
            + "\n";
        return ok;
    }

    private string RecipeDetailRowsText(int count)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            builder.Append(_hud.RecipeDetailRowText(i)).Append('\n');
        }

        return builder.ToString();
    }

    private void AppendRecipeDetailRows(StringBuilder builder, string prefix, int count)
    {
        for (int i = 0; i < count; i++)
        {
            builder.Append(prefix).Append(i).Append(": ")
                .Append(_hud.RecipeDetailRowText(i)).Append('\n');
        }
    }
}
