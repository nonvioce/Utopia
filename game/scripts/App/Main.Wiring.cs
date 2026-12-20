using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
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
    private void ConnectSignals()
    {
        _simHost.Ticked += _world.OnTicked;
        _simHost.Ticked += _atmosphere.OnTicked;
        _simHost.Ticked += _tint.OnTicked;
        _simHost.Ticked += _hud.OnTicked;
        _simHost.GoldChanged += OnGoldChanged;
        _simHost.DateChanged += _hud.SetDate;
        _simHost.SpeedChanged += _hud.SetSpeed;
        _simHost.PausedChanged += _hud.SetPaused;
        _simHost.WeatherChanged += _hud.SetWeather;
        _simHost.WeatherChanged += _atmosphere.SetWeather;
        _simHost.WeatherChanged += _tint.SetWeather;
        _tint.ShadowStrengthChanged += _world.SetShadowStrength;
        _tint.SeasonChanged += _world.SetSeason;
        _tint.SeasonChanged += _particles.SetSeason;
        _tint.AtmosphereChanged += _particles.SetAtmosphere;
        _tint.AtmosphereChanged += _rainSplash.SetAtmosphere;
        _tint.AtmosphereChanged += _audioService.SetAtmosphere;
        _audioService.BgmChanged += _hud.SetBgmName;
        _simHost.Notice += _hud.ShowNotice;
        _simHost.CommandRejected += OnCommandRejected;
        _hud.AudioVolumeChanged += _audioService.SetVolume;
        _hud.MutePreferenceChanged += _audioService.SetMuted;
        _hud.MotionPreferenceChanged += OnMotionPreferenceChanged;
        _hud.ScreenShakePreferenceChanged += OnScreenShakePreferenceChanged;
        _hud.OnboardingClosed += OnOnboardingClosed;
        _hud.OnboardingStepChanged += OnOnboardingStepChanged;
        _hud.OnboardingTypingTick += () => _audioService.PlayTypeTick();
        _hud.PlotActionHoldTick += () => _audioService.PlayHoldTick();

        _simHost.CropPlanted += (plotId, cropHandle) =>
        {
            _world.RefreshPlot(plotId);
            _hud.RefreshWaterBadge();
        };
        _simHost.CropStageAdvanced += (plotId, cropHandle, stage) =>
        {
            _world.RefreshPlot(plotId);
            _world.OnCropStageChanged(plotId);
        };
        _simHost.CropMatured += (plotId, cropHandle) =>
        {
            _world.RefreshPlot(plotId);
            _world.OnCropMatured(plotId);
            _hud.RefreshHarvestBadge();
            _hud.RefreshWaterBadge();
        };
        _simHost.CropWatered += (plotId, cropHandle) =>
        {
            _world.RefreshPlot(plotId);
            _hud.RefreshWaterBadge();
        };
        _simHost.CropHarvested += (plotId, cropHandle, units, quality) =>
        {
            _world.RefreshPlot(plotId);
            _world.OnCropHarvested(plotId, units);
            _hud.RefreshHarvestBadge();
            _hud.RefreshWaterBadge();
            _audioService.PlayHarvest();
        };
        _simHost.CropDied += (plotId, cropHandle, cause) =>
        {
            _world.RefreshPlot(plotId);
            _hud.RefreshHarvestBadge();
            _hud.RefreshWaterBadge();
        };
        _simHost.VisitorArrived += (visitorId, visitorIndex, satisfaction) => _world.OnVisitorArrived(visitorId);
        _simHost.VisitorDeparted += visitorId => _world.OnVisitorDeparted(visitorId);
        _simHost.FactoryJobStarted += (jobId, recipeHandle) =>
        {
            _world.RefreshJobs();
            _hud.RefreshBuild();
        };
        _simHost.FactoryJobCompleted += (cropHandle, units) =>
        {
            _world.RefreshJobs();
            _hud.RefreshBuild();
        };
        _simHost.Combined += (recipeHandle, cropHandle, units, quality) => _hud.RefreshBuild();
        _simHost.Gathered += (nodeHandle, cropHandle, units, gold) => _hud.RefreshGathering();
        _simHost.VehicleBought += (vehicleValue, vehicleHandle) =>
        {
            _world.RefreshVehicles();
            _hud.RefreshVehicles();
        };
        _simHost.VehicleUpgraded += (vehicleValue, level) => _hud.RefreshVehicles();
        _simHost.AnimalBought += OnAnimalBought;
        _simHost.AnimalProduced += (animalHandle, cropHandle, units, quality) =>
            _world.OnAnimalProduced(animalHandle, cropHandle, units);
        _simHost.RequestsChanged += _hud.RefreshRequests;
        _simHost.RequestsChanged += _hud.RefreshOpportunities;
        _simHost.SkillGranted += (skillHandle, paid, price) => _hud.RefreshSkillShop();
        _simHost.SkillShopRefreshed += (paid, cost, offers) => _hud.RefreshSkillShop();
        _simHost.LicensePurchased += licenseHandle => _hud.RefreshGrowth();
        _simHost.ResearchPurchased += researchHandle => _hud.RefreshGrowth();
        _simHost.PlaceOpened += placeHandle => _hud.RefreshTown();
        _simHost.InvestmentPurchased += (investmentHandle, shares, cost) => _hud.RefreshTown();
        _simHost.TourDiscovered += tourHandle => _hud.RefreshTours();
        _simHost.TourExecuted += (tourHandle, score, gold, research, itemHandle, itemUnits) =>
            _hud.RefreshTours();
        _simHost.ContestOpened += contestHandle =>
        {
            _hud.RefreshContests();
            _hud.RefreshOpportunities();
        };
        _simHost.ContestEntered += (contestHandle, fee) =>
        {
            _hud.RefreshContests();
            _hud.RefreshOpportunities();
        };
        _simHost.ContestJudged += (contestHandle, score, quality, rank, prize, rivalCount, won) =>
        {
            _hud.RefreshContests();
            _hud.RefreshOpportunities();
        };
        _simHost.StoryAvailable += OnStoryAvailable;
        _simHost.StoryChoiceMade += (storyHandle, nodeIndex, choiceIndex, gold, gift, units, watered) =>
        {
            _hud.RefreshStory();
            _hud.RefreshOpportunities();
            _hud.RefreshWaterBadge();
        };
        _simHost.StoryResolved += storyHandle =>
        {
            // 选项执行完毕：先刷新，再关闭弹窗；当前节点仍可从「事件」入口回看。
            _hud.RefreshStory();
            _hud.RefreshOpportunities();
            _hud.CloseStory();
        };
        _simHost.DeliveryOrderCreated += (customerHandle, cropHandle, units) =>
        {
            _hud.RefreshOrder();
            _hud.RefreshOpportunities();
        };
        _simHost.DeliveryOrderExpired += customerHandle =>
        {
            _hud.RefreshOrder();
            _hud.RefreshOpportunities();
        };
        _simHost.DeliveryOrderFulfilled += (customerHandle, cropHandle, units, gold) =>
        {
            _hud.RefreshOrder();
            _hud.RefreshOpportunities();
        };
        _simHost.BibleDiscovered += OnBibleDiscovered;
        _simHost.ItemBought += OnItemBought;
        _simHost.ItemUsed += OnItemUsed;

        // 工人增删只做节点层增量对账；规则状态以模拟层 Worker 组件为准。
        _simHost.WorkerHired += (workerId, workerHandle) => OnWorkersChanged();
        _simHost.WorkerFired += (workerId, workerHandle) => OnWorkersChanged();
        _simHost.WorkerEquipmentBought += (workerId, equipmentId) => _hud.RefreshWorkers();

        // 建造 / 拆除 / 道路事件驱动世界层增量刷新；命令仍由 Main 在点格时转发。
        _simHost.BuildingPlaced += (entityId, buildingHandle, x, y, finishTick) =>
        {
            _world.RefreshBuildings();
            _world.RefreshPlacement();
            _world.OnBuildingPlaced(buildingHandle, x, y);
        };
        _simHost.BuildingCompleted += (entityId, buildingHandle) => _world.RefreshBuildings();
        _simHost.BuildingDemolished += (buildingHandle, x, y, goldDelta) =>
        {
            _world.RefreshBuildings();
            _world.RefreshPlacement();
            _world.OnBuildingDemolished(buildingHandle, x, y);
        };
        _simHost.RoadPlaced += (x, y) => _world.RefreshRoads();
        _simHost.RoadRemoved += (x, y, goldDelta) => _world.RefreshRoads();
        _simHost.LandPurchased += (landHandle, plotId) =>
        {
            _world.OnLandPurchased(plotId);
            _hud.RefreshBuild();
        };
        _simHost.ObstacleCleared += landHandle =>
        {
            _world.RefreshLandObstacles();
            _hud.RefreshBuild();
        };

        _world.ScreenShakeRequested += (amplitude, duration) => _cameraRig.Shake(amplitude, duration);
        _picker.BindPickSource(_world.PickCell);
        _picker.CellPicked += OnCellPicked;
        _picker.EntityPicked += OnEntityPicked;
        _picker.CellHovered += (x, y) => _world.SetPlacementHover(x, y);
        _picker.DragDelta += delta => _cameraRig.Pan(delta);
        _picker.ZoomAt += (position, factor) => _cameraRig.ZoomAt(position, factor);
        _picker.RightClicked += OnWorldRightClicked;

        _world.PlotSelected += OnPlotSelected;
        _world.BuildingSelected += OnBuildingSelected;
        _world.AnimalSelected += OnAnimalSelected;
        _world.GatheringNodeSelected += OnGatheringNodeSelected;
        _world.VehicleSelected += OnVehicleSelected;
        _hud.ActionRequested += OnActionRequested;
        _hud.PlotActionChainRequested += OnPlotActionChainRequested;
        _hud.PlotActionContinuationCancelled += ClearPlotActionContinuation;
        _hud.HarvestAllRequested += OnHarvestAllRequested;
        _hud.FeedAllRequested += OnFeedAllRequested;
        _hud.WaterAllRequested += OnWaterAllRequested;
        _hud.TillPlotRequested += OnTillPlotRequested;
        _hud.FallowPlotRequested += OnFallowPlotRequested;
        _hud.SetPlotPlanRequested += OnSetPlotPlanRequested;
        _hud.SetPreferredWorkerRequested += OnSetPreferredWorkerRequested;
        _hud.SellRequested += OnSellRequested;
        _hud.SpeedRequested += _simHost.RequestSpeed;
        _hud.PauseRequested += _simHost.SetPaused;
        _hud.SystemMenuRequested += OnSystemMenuRequested;
        _hud.ShopRequested += OnShopRequested;
        _hud.RequestsRequested += OnRequestsRequested;
        _hud.AcceptRequestRequested += requestId => _simHost.TryAcceptRequest(requestId);
        _hud.DeliverRequestAllRequested += requestId => _simHost.TryDeliverRequestAll(requestId);
        _hud.DeliverOneRequested += OnDeliverOneRequested;
        _hud.BuyAnimalRequested += animalId => _simHost.TryBuyAnimal(animalId);
        _hud.SkillShopRequested += OnSkillShopRequested;
        _hud.BibleRequested += () => _hud.OpenBible();
        _hud.ModsRequested += () => _hud.OpenMods();
        _hud.HelpRequested += () => _hud.OpenHelp();
        _hud.LogRequested += () => _hud.OpenLog();
        _hud.BuySkillRequested += skillId => _simHost.TryBuySkill(skillId);
        _hud.RefreshSkillShopRequested += () => _simHost.TryRefreshSkillShop();
        _hud.GrowthRequested += () => _hud.OpenGrowth();
        _hud.BuyLicenseRequested += licenseId => _simHost.TryBuyLicense(licenseId);
        _hud.BuyResearchRequested += researchId => _simHost.TryBuyResearch(researchId);
        _hud.TownRequested += () => _hud.OpenTown();
        _hud.OpenPlaceRequested += placeId => _simHost.TryOpenPlace(placeId);
        _hud.BuyInvestmentRequested += investmentId =>
            _simHost.TryPurchaseInvestment(investmentId);
        _hud.ToursRequested += () => _hud.OpenTours();
        _hud.DiscoverToursRequested += () =>
        {
            if (_simHost.TryDiscoverTours())
            {
                _hud.RefreshTours();
            }
        };
        _hud.ExecuteTourRequested += tourId =>
        {
            if (_simHost.TryExecuteTour(tourId))
            {
                _hud.RefreshTours();
            }
        };
        _hud.ContestsRequested += () => _hud.OpenContests();
        _hud.EnterContestRequested += contestId =>
        {
            if (_simHost.TryEnterContest(contestId))
            {
                _hud.RefreshContests();
            }
        };
        _hud.SubmitContestRequested += contestId =>
        {
            if (_simHost.TrySubmitContest(contestId))
            {
                _hud.RefreshContests();
            }
        };
        _hud.StoryChoiceRequested += (storyId, choiceIndex) =>
        {
            if (_simHost.TryChooseStory(storyId, choiceIndex))
            {
                _hud.RefreshStory();
            }
        };
        _hud.DeliveryRequested += () =>
        {
            if (_simHost.TryFulfillDelivery())
            {
                _hud.RefreshOrder();
            }
        };
        _hud.ItemBuyRequested += itemId => _simHost.TryBuyItem(itemId);
        _hud.ItemUseRequested += itemId => _simHost.TryUseItem(itemId);
        _hud.ItemUseAtRequested += OnItemUseAtRequested;
        _hud.BuildRequested += buildingId => _world.BeginBuildingPlacement(buildingId);
        _hud.BuildRoadRequested += _world.BeginRoadPlacement;
        _hud.BuildRemoveRoadRequested += _world.BeginRemoveRoadPlacement;
        _hud.BuildDemolishRequested += _world.BeginDemolishPlacement;
        _hud.BuildCancelRequested += _world.CancelPlacement;
        _hud.BuyLandRequested += landId => _simHost.TryBuyLand(landId);
        _hud.ClearLandObstacleRequested += landId => _simHost.TryClearObstacle(landId);
        _hud.StartFactoryJobRequested += recipeId =>
        {
            if (_simHost.TryStartFactoryJob(recipeId))
            {
                _hud.RefreshBuild();
            }
        };
        _hud.CombineRequested += recipeId =>
        {
            if (_simHost.TryCombine(recipeId))
            {
                _hud.RefreshBuild();
            }
        };
        _hud.WorkerRequested += () => _hud.OpenWorkers();
        _hud.HireWorkerRequested += workerId => _simHost.TryHireWorker(workerId);
        _hud.FireWorkerRequested += workerValue => _simHost.TryFireWorker(workerValue);
        _hud.BuyEquipmentRequested += (workerValue, equipmentId) =>
            _simHost.TryBuyEquipment(workerValue, equipmentId);
        _hud.WorkerLocateRequested += FocusWorker;
        _hud.GatherRequested += () => _hud.OpenGathering();
        _hud.GatherNodeRequested += nodeId =>
        {
            if (_simHost.TryGather(nodeId))
            {
                _hud.RefreshGathering();
            }
        };
        _hud.GatherAllRequested += OnGatherAllRequested;
        _hud.VehiclesRequested += () => _hud.OpenVehicles();
        _hud.BuyVehicleRequested += vehicleId => _simHost.TryBuyVehicle(vehicleId);
        _hud.UpgradeVehicleRequested += vehicleValue => _simHost.TryUpgradeVehicle(vehicleValue);
        _hud.SaveSlotRequested += OnSaveSlotRequested;
        _hud.LoadSlotRequested += OnLoadSlotRequested;
        _hud.DeleteSlotRequested += OnDeleteSlotRequested;
        _hud.AutoLoadRequested += OnAutoLoadRequested;
        _hud.ResumeAutoSaveRequested += OnResumeAutoSaveRequested;
        _hud.ResumeNewGameRequested += OnResumeNewGameRequested;
    }
}
