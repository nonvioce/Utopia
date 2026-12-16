using System;
using Funfun.Game.World;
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
    /// 第 23 / 24 批 smoke：建造 / 拆除 / 道路 / 土地购买 / 清障。
    /// 由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs。
    /// </summary>
    private bool RunBuildLandSmoke(out string report)
    {
        // —— 第 23 批：建造 / 拆除 / 道路（真实命令 + 放置模式高亮）——
        bool buildOk = false;
        bool buildPanelOk = false;
        bool buildModeOk = false;
        bool buildCancelOk = false;
        bool buildCategoryOk = false;
        bool buildDangerOk = false;
        bool buildCompactOk = false;
        bool buildPreviewOk = false;
        int buildInvalidCount = 0;
        bool demolishOk = false;
        bool roadOk = false;
        bool roadRemoveOk = false;
        bool buildInvalidOk = false;
        int buildRows = 0;
        string buildBuildingId = string.Empty;
        int buildCellX = -1;
        int buildCellY = -1;
        long buildCost = 0;
        long buildRemoval = 0;
        long buildGoldBefore = 0;
        long buildGoldAfterPlace = 0;
        long buildGoldAfterDemolish = 0;
        int placeBuildingsBefore = 0;
        int placeBuildingsAfterPlace = 0;
        int placeBuildingsAfterDemolish = 0;
        int placeWorldBuildingsBefore = 0;
        int placeWorldBuildingsAfter = 0;
        int placeHighlights = 0;
        int roadCellX = -1;
        int roadCellY = -1;
        int roadCountBefore = 0;
        int roadCountAfterPlace = 0;
        int roadCountAfterRemove = 0;
        // 前面的读档测试已把 SimHost/World 换到新实例；建造链路必须读 SimHost 当前模拟。
        ISimulation buildSim = _simHost.Simulation;
        long roadCost = buildSim.Content.Constants.RoadCost;
        long roadRemovalCost = buildSim.Content.Constants.RoadRemovalCost;
        long roadGoldBefore = 0;
        long roadGoldAfterPlace = 0;
        long roadGoldAfterRemove = 0;

        _hud.OpenBuilds();
        buildRows = _hud.BuildRowCount;
        buildPanelOk = _hud.BuildPanelOpen && buildRows == buildSim.Content.Buildings.Count;

        // 分类栏：4 个明确分类，默认「全部」，不再有「点左上角」占位文案。
        buildCategoryOk = _hud.BuildCategoryCount == 4
            && _hud.BuildSelectedCategory == "all"
            && _hud.BuildCategoryText == "房屋/道路/装饰/全部";
        _hud.SelectBuildCategory("house");
        buildCategoryOk &= _hud.BuildSelectedCategory == "house";
        _hud.SelectBuildCategory("road");
        buildCategoryOk &= _hud.BuildSelectedCategory == "road";
        _hud.SelectBuildCategory("decor");
        buildCategoryOk &= _hud.BuildSelectedCategory == "decor";
        _hud.SelectBuildCategory("all");
        buildCategoryOk &= _hud.BuildSelectedCategory == "all";

        // 危险操作：第一次只进入确认态，第二次才真正进入拆除模式。
        _hud.PressBuildDemolish();
        buildDangerOk = _hud.BuildDangerArmed && !_hud.BuildModeActive;
        _hud.PressBuildDemolish();
        buildDangerOk &= _hud.BuildModeActive
            && _world.PlacementKind == BuildPlacementKind.DemolishBuilding
            && !_hud.BuildDangerArmed;
        _hud.CancelBuildMode();
        buildDangerOk &= !_hud.BuildModeActive
            && _world.PlacementKind == BuildPlacementKind.None;

        _hud.PressBuildRemoveRoad();
        buildDangerOk &= _hud.BuildDangerArmed && !_hud.BuildModeActive;
        _hud.PressBuildRemoveRoad();
        buildDangerOk &= _hud.BuildModeActive
            && _world.PlacementKind == BuildPlacementKind.RemoveRoad
            && !_hud.BuildDangerArmed;
        _hud.CancelBuildMode();
        buildDangerOk &= !_hud.BuildModeActive
            && _world.PlacementKind == BuildPlacementKind.None;

        if (TryFindBuildCell(buildSim, out buildBuildingId, out buildCellX, out buildCellY))
        {
            buildSim.Content.Buildings.TryGet(buildBuildingId, out BuildingDef? buildDef, out int buildHandle);
            buildCost = buildDef!.BuildCost;
            buildRemoval = buildDef.Removal;
            placeBuildingsBefore = buildSim.World.Count<Building>();
            placeWorldBuildingsBefore = _world.BuildingCount;
            buildGoldBefore = GoldOf(buildSim);

            // 放置模式：面板点建筑 → Main 开始高亮；此时还没落子，必须能算出可放格。
            _hud.PressBuildBuilding(buildBuildingId);
            placeHighlights = _world.PlacementHighlightCount;
            buildModeOk = _hud.BuildModeActive
                && _world.PlacementActive
                && _world.PlacementKind == BuildPlacementKind.Building
                && _world.PlacementBuildingId == buildBuildingId
                && placeHighlights > 0
                && !_hud.BuildModeLabel.Contains("点左上角", StringComparison.Ordinal);

            // 悬停预览：虚影停在最近的可落子格，绿格/红格/占地轮廓都由 Validate 得出。
            int mapCenterX = buildSim.Content.Map.Width / 2;
            int mapCenterY = buildSim.Content.Map.Height / 2;
            if (_world.TryGetPlacementHighlightNear(mapCenterX, mapCenterY, out Vector2I previewCell))
            {
                _world.SetPlacementHover(previewCell.X, previewCell.Y);
                buildPreviewOk = _world.PlacementHoverActive && _world.PlacementHoverValid;
            }

            buildInvalidCount = _world.PlacementInvalidCount;
            buildPreviewOk &= buildInvalidCount > 0;

            // 放置模式半收起底栏：滚动区隐藏，退出后恢复。
            buildCompactOk = _hud.BuildCompact && !_hud.BuildScrollVisible;
            _hud.CancelBuildMode();
            buildCancelOk = !_hud.BuildModeActive && !_world.PlacementActive;
            buildCompactOk &= !_hud.BuildCompact && _hud.BuildScrollVisible;
            buildPreviewOk &= !_world.PlacementHoverActive;

            buildOk = _simHost.TryPlaceBuilding(buildBuildingId, buildCellX, buildCellY);
            placeBuildingsAfterPlace = buildSim.World.Count<Building>();
            placeWorldBuildingsAfter = _world.BuildingCount;
            buildGoldAfterPlace = GoldOf(buildSim);
            buildOk &= buildHandle >= 0
                && placeBuildingsAfterPlace == placeBuildingsBefore + 1
                && placeWorldBuildingsAfter == placeWorldBuildingsBefore + 1
                && buildGoldBefore - buildGoldAfterPlace == buildCost
                && HasBuildingAt(buildSim, buildHandle, buildCellX, buildCellY);

            demolishOk = _simHost.TryDemolishBuilding(buildCellX, buildCellY);
            placeBuildingsAfterDemolish = buildSim.World.Count<Building>();
            buildGoldAfterDemolish = GoldOf(buildSim);
            demolishOk &= placeBuildingsAfterDemolish == placeBuildingsBefore
                && _world.BuildingCount == placeWorldBuildingsBefore
                && buildGoldAfterDemolish - buildGoldAfterPlace == -buildRemoval
                && !HasBuildingAt(buildSim, buildHandle, buildCellX, buildCellY);
        }

        if (TryFindRoadCell(buildSim, out roadCellX, out roadCellY))
        {
            roadCountBefore = buildSim.Rules.Map.RoadCount();
            roadGoldBefore = GoldOf(buildSim);
            roadOk = _simHost.TryPlaceRoad(roadCellX, roadCellY);
            roadCountAfterPlace = buildSim.Rules.Map.RoadCount();
            roadGoldAfterPlace = GoldOf(buildSim);
            roadOk &= roadCountAfterPlace == roadCountBefore + 1
                && buildSim.Rules.Map.IsRoad(roadCellX, roadCellY)
                && roadGoldBefore - roadGoldAfterPlace == roadCost;

            roadRemoveOk = _simHost.TryRemoveRoad(roadCellX, roadCellY);
            roadCountAfterRemove = buildSim.Rules.Map.RoadCount();
            roadGoldAfterRemove = GoldOf(buildSim);
            roadRemoveOk &= roadCountAfterRemove == roadCountBefore
                && !buildSim.Rules.Map.IsRoad(roadCellX, roadCellY)
                && roadGoldAfterPlace - roadGoldAfterRemove == roadRemovalCost;
        }

        // 失败码必须来自契约：拆空地 → NoBuildingAtCell；拆已恢复的草地 → NotARoad。
        CommandResult buildNoBuilding = buildCellX >= 0
            ? buildSim.Validate(new DemolishBuilding(buildCellX, buildCellY))
            : CommandResult.Fail(CommandError.NoBuildingAtCell);
        CommandResult buildNoRoad = roadCellX >= 0
            ? buildSim.Validate(new RemoveRoad(roadCellX, roadCellY))
            : CommandResult.Fail(CommandError.NotARoad);
        buildInvalidOk = buildNoBuilding.Error == CommandError.NoBuildingAtCell
            && buildNoRoad.Error == CommandError.NotARoad;

        bool buildAllOk = buildOk
            && buildPanelOk
            && buildModeOk
            && buildCancelOk
            && buildCategoryOk
            && buildDangerOk
            && buildCompactOk
            && buildPreviewOk
            && demolishOk
            && roadOk
            && roadRemoveOk
            && buildInvalidOk
            && buildRows == buildSim.Content.Buildings.Count;

        // —— 第 24 批：土地购买 / 清障（面板信号 → Validate → Execute → 地块/地图增量刷新）——
        bool landPanelOk = false;
        bool landBuyOk = false;
        bool landObstacleBlockedOk = false;
        bool landPreviousOk = false;
        bool landClearOk = false;
        bool landInvalidOk = false;
        bool landSaveOk = false;
        int landRows = 0;
        int landPlotsBefore = 0;
        int landPlotsAfter = 0;
        int landNodesBefore = 0;
        int landNodesAfter = 0;
        long landGoldBefore = 0;
        long landGoldAfterBuy = 0;
        long landGoldAfterClear = 0;
        long landCost = 0;
        long landClearCost = 0;
        int landObstaclesBefore = 0;
        int landObstaclesAfter = 0;
        string landBuyId = string.Empty;
        string landClearId = string.Empty;
        int landPurchasedHandle = -1;
        int landClearHandle = -1;
        CommandResult landBuyAgain = CommandResult.Fail(CommandError.AlreadyPurchased);
        CommandResult landClearAgain = CommandResult.Fail(CommandError.AlreadyCleared);
        CommandResult landNoObstacle = CommandResult.Fail(CommandError.NoObstacle);

        if (buildSim.Content.LandParcels.Count > 0)
        {
            _hud.OpenBuilds();
            landRows = _hud.LandRowCount;
            landPanelOk = _hud.BuildPanelOpen && landRows == buildSim.Content.LandParcels.Count;

            // 第一块：无山石、无前置，按钮可用；走面板信号 → Main → SimHost 的完整链路。
            for (int handle = 0; handle < buildSim.Content.LandParcels.Count && landBuyId.Length == 0; handle++)
            {
                LandParcelDef parcel = buildSim.Content.LandParcels[handle];
                if (buildSim.Validate(new BuyLand(parcel.Id)).IsSuccess
                    && _hud.LandBuyEnabled(parcel.Id))
                {
                    landBuyId = parcel.Id;
                    landPurchasedHandle = handle;
                }
            }

            // 再找一块带山石且未清障的地，验证 ObstacleInTheWay 与清障按钮消失。
            for (int handle = 0; handle < buildSim.Content.LandParcels.Count && landClearId.Length == 0; handle++)
            {
                LandParcelDef parcel = buildSim.Content.LandParcels[handle];
                if (parcel.Obstacle && _hud.LandClearVisible(parcel.Id))
                {
                    landClearId = parcel.Id;
                    landClearHandle = handle;
                }
            }

            if (landBuyId.Length > 0 && landClearId.Length > 0)
            {
                LandParcelDef buyDefinition = buildSim.Content.LandParcels[landPurchasedHandle];
                PlotSlotDef buySlot = buildSim.Content.Map.Plots[buyDefinition.PlotIndex];
                landCost = buyDefinition.Cost;
                landPlotsBefore = buildSim.World.Count<Soil>();
                landNodesBefore = _world.PlotCount;
                landGoldBefore = GoldOf(buildSim);

                _hud.PressLandBuy(landBuyId);
                landPlotsAfter = buildSim.World.Count<Soil>();
                landNodesAfter = _world.PlotCount;
                landGoldAfterBuy = GoldOf(buildSim);
                bool boughtState = buildSim.World.TryFind<LandParcelState>(
                        landPurchasedHandle, out EntityId landState)
                    && buildSim.World.TryGet(landState, out LandParcelState parcelState)
                    && parcelState.Purchased;
                bool plotAtSlot = TryFindPlotAt(buildSim, buySlot.X, buySlot.Y, out _);
                landBuyOk = !_hud.LandBuyEnabled(landBuyId)
                    && boughtState
                    && plotAtSlot
                    && landPlotsAfter == landPlotsBefore + 1
                    && landNodesAfter == landNodesBefore + 1
                    && landGoldBefore - landGoldAfterBuy == landCost;

                landBuyAgain = buildSim.Validate(new BuyLand(landBuyId));
                for (int handle = 0; handle < buildSim.Content.LandParcels.Count; handle++)
                {
                    if (buildSim.Validate(new BuyLand(buildSim.Content.LandParcels[handle].Id)).Error
                        == CommandError.PreviousPlotMissing)
                    {
                        landPreviousOk = true;
                        break;
                    }
                }

                landObstacleBlockedOk = buildSim.Validate(new BuyLand(landClearId)).Error
                    == CommandError.ObstacleInTheWay;

                LandParcelDef clearDefinition = buildSim.Content.LandParcels[landClearHandle];
                landClearCost = clearDefinition.ClearCost;
                landObstaclesBefore = _world.LandObstacleCount;
                _hud.PressLandClear(landClearId);
                landGoldAfterClear = GoldOf(buildSim);
                landObstaclesAfter = _world.LandObstacleCount;
                bool clearedState = buildSim.World.TryFind<ObstacleState>(
                        landClearHandle, out EntityId obstacleState)
                    && buildSim.World.TryGet(obstacleState, out ObstacleState obstacle)
                    && obstacle.Cleared;
                landClearOk = clearedState
                    && !_hud.LandClearVisible(landClearId)
                    && landObstaclesBefore >= 1
                    && landObstaclesAfter == landObstaclesBefore - 1
                    && landGoldAfterBuy - landGoldAfterClear == landClearCost;

                landClearAgain = buildSim.Validate(new ClearObstacle(landClearId));
                landNoObstacle = buildSim.Validate(new ClearObstacle(landBuyId));
                landInvalidOk = landBuyAgain.Error == CommandError.AlreadyPurchased
                    && landClearAgain.Error == CommandError.AlreadyCleared
                    && landNoObstacle.Error == CommandError.NoObstacle;

                if (_factory is not null && _content is not null)
                {
                    SimulationLoadResult landLoaded = _factory.Load(
                        _content,
                        buildSim.Save(),
                        DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    if (landLoaded.IsSuccess && landLoaded.Simulation is not null)
                    {
                        ISimulation loaded = landLoaded.Simulation;
                        bool loadedPurchased = loaded.World.TryFind<LandParcelState>(
                                landPurchasedHandle, out EntityId loadedLand)
                            && loaded.World.TryGet(loadedLand, out LandParcelState loadedLandState)
                            && loadedLandState.Purchased;
                        bool loadedCleared = loaded.World.TryFind<ObstacleState>(
                                landClearHandle, out EntityId loadedObstacle)
                            && loaded.World.TryGet(loadedObstacle, out ObstacleState loadedObstacleState)
                            && loadedObstacleState.Cleared;
                        landSaveOk = loaded.World.Count<Soil>() == landPlotsAfter
                            && loadedPurchased
                            && loadedCleared;
                    }
                }
            }
        }

        bool landAllOk = landPanelOk
            && landBuyOk
            && landObstacleBlockedOk
            && landPreviousOk
            && landClearOk
            && landInvalidOk
            && landSaveOk;

        string buildLandReport = "build: id=" + buildBuildingId + " cell=" + buildCellX + "," + buildCellY
            + " cost=" + buildCost + " gold=" + buildGoldBefore + "->" + buildGoldAfterPlace
            + " buildings=" + placeBuildingsBefore + "->" + placeBuildingsAfterPlace
            + " world=" + placeWorldBuildingsBefore + "->" + placeWorldBuildingsAfter
            + " placeOk=" + buildOk + "\n"
            + "buildMode: rows=" + buildRows + "/" + buildSim.Content.Buildings.Count
            + " highlights=" + placeHighlights + " invalid=" + buildInvalidCount
            + " panelOk=" + buildPanelOk + " modeOk=" + buildModeOk
            + " cancelOk=" + buildCancelOk
            + " categoryOk=" + buildCategoryOk + " dangerOk=" + buildDangerOk
            + " compactOk=" + buildCompactOk + " previewOk=" + buildPreviewOk + "\n"
            + "demolish: buildings=" + placeBuildingsAfterDemolish
            + " world=" + _world.BuildingCount
            + " gold=" + buildGoldAfterDemolish + " removal=" + buildRemoval
            + " ok=" + demolishOk + "\n"
            + "road: cell=" + roadCellX + "," + roadCellY
            + " cost=" + roadCost + " removeCost=" + roadRemovalCost
            + " count=" + roadCountBefore + "->" + roadCountAfterPlace + "->" + roadCountAfterRemove
            + " gold=" + roadGoldBefore + "->" + roadGoldAfterPlace + "->" + roadGoldAfterRemove
            + " placeOk=" + roadOk + " removeOk=" + roadRemoveOk + "\n"
            + "buildInvalid: noBuilding=" + buildNoBuilding.Error
            + " noRoad=" + buildNoRoad.Error + " ok=" + buildInvalidOk
            + " allOk=" + buildAllOk + "\n"
            + "land: rows=" + landRows + "/" + buildSim.Content.LandParcels.Count
            + " panelOk=" + landPanelOk
            + " buy=" + landBuyId + " cost=" + landCost
            + " plots=" + landPlotsBefore + "->" + landPlotsAfter
            + " nodes=" + landNodesBefore + "->" + landNodesAfter
            + " gold=" + landGoldBefore + "->" + landGoldAfterBuy
            + " buyOk=" + landBuyOk + "\n"
            + "landClear: id=" + landClearId + " cost=" + landClearCost
            + " gold=" + landGoldAfterBuy + "->" + landGoldAfterClear
            + " obstacles=" + landObstaclesBefore + "->" + landObstaclesAfter
            + " clearOk=" + landClearOk + "\n"
            + "landInvalid: alreadyPurchased=" + landBuyAgain.Error
            + " alreadyCleared=" + landClearAgain.Error
            + " noObstacle=" + landNoObstacle.Error
            + " previous=" + landPreviousOk
            + " obstacleInTheWay=" + landObstacleBlockedOk
            + " saveOk=" + landSaveOk
            + " allOk=" + landAllOk + "\n";
        report = buildLandReport;
        return buildAllOk && landAllOk;
    }
}
