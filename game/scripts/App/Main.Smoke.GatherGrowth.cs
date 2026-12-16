using System;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;

namespace Funfun.Game.App;

public partial class Main
{
    /// <summary>
    /// 第 28 批 smoke：采集 / 车辆。
    /// 由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs。
    /// </summary>
    private bool RunGatherVehicleSmoke(ISimulation live, out string report)
    {
        // 面板行数直接等于内容表；行文案只读内容名与 Validate / Rules 结果。
        int gatherRowCount = _hud.GatherRowCount;
        int vehicleRowCount = _hud.VehicleRowCount;
        bool gatherPanelOk = gatherRowCount == live.Content.GatheringNodes.Count
            && vehicleRowCount == live.Content.Vehicles.Count
            && gatherRowCount == 3
            && vehicleRowCount == 2;
        live.Content.GatheringNodes.TryGet("oak_grove", out GatheringNodeDef? oakDef, out int oakHandle);
        live.Content.GatheringNodes.TryGet("stone_pit", out GatheringNodeDef? stoneDef, out _);
        live.Content.GatheringNodes.TryGet("maple_grove", out GatheringNodeDef? mapleDef, out int mapleHandle);
        live.Content.Vehicles.TryGet("handcart", out VehicleDef? cartDef, out int cartHandle);
        bool gatherTextOk = oakDef is not null && stoneDef is not null && mapleDef is not null
            && _hud.GatherRowText("oak_grove").Contains(oakDef.Name, StringComparison.Ordinal)
            && _hud.GatherRowText("stone_pit").Contains(stoneDef.Name, StringComparison.Ordinal)
            && _hud.GatherRowText("maple_grove").Contains(mapleDef.Name, StringComparison.Ordinal);
        bool vehicleTextOk = cartDef is not null
            && _hud.VehicleRowText("handcart").Contains(cartDef.Name, StringComparison.Ordinal)
            && _hud.VehicleRowText("handcart").Contains("载重", StringComparison.Ordinal);

        _hud.OpenGathering();
        bool gatherOpenOk = _hud.GatherPanelOpen && _hud.GatherEnabled("oak_grove");
        live.Content.Crops.TryGetHandle("apple", out int appleHandle);
        long gatherGoldBefore = GoldOf(live);
        int gatherEvents = 0;
        int gatherUnits = 0;
        long gatherGold = 0;
        void OnGathered(int nodeHandle, int cropHandle, int units, long gold)
        {
            if (nodeHandle == oakHandle)
            {
                gatherEvents++;
                gatherUnits = units;
                gatherGold = gold;
            }
        }

        int appleBefore = live.Rules.Inventory.CountUnits(appleHandle);
        _simHost.Gathered += OnGathered;
        _hud.PressGather("oak_grove");
        _simHost.Gathered -= OnGathered;
        int appleAfter = live.Rules.Inventory.CountUnits(appleHandle);
        bool gatherOneOk = oakDef is not null
            && gatherEvents == 1
            && gatherUnits == live.Content.Tuning.Gather.UnitsPerGather
            && appleAfter == appleBefore + gatherUnits
            && GoldOf(live) - gatherGoldBefore == oakDef.GatherGold
            && gatherGold == oakDef.GatherGold
            && _hud.GatherRowText("oak_grove").Contains("可采 2/3", StringComparison.Ordinal)
            && _hud.GatherEnabled("oak_grove");

        // 采空：Validate 报 NodeNotReady、按钮禁用、行显示冷却；推进再生 tick 后恢复可采。
        for (int i = 0; i < 8 && _hud.GatherEnabled("oak_grove"); i++)
        {
            _hud.PressGather("oak_grove");
        }

        CommandResult oakEmpty = live.Validate(new Gather("oak_grove"));
        long regrowTicks = live.Rules.Production.NodeTicksUntilRegrow(oakHandle);
        bool gatherEmptyOk = oakEmpty.Error == CommandError.NodeNotReady
            && !_hud.GatherEnabled("oak_grove")
            && live.Rules.Production.NodeRemaining(oakHandle) == 0
            && regrowTicks > 0
            && _hud.GatherRowText("oak_grove").Contains("冷却", StringComparison.Ordinal);
        _simHost.StepTicks((int)regrowTicks + 1);
        _hud.RefreshGathering();
        bool gatherRegrowOk = live.Rules.Production.IsNodeReady(oakHandle)
            && _hud.GatherEnabled("oak_grove")
            && _hud.GatherRowText("oak_grove").Contains("可采", StringComparison.Ordinal);

        // 季节闸门只由 Validate 表达：内容表声明不在当季时必须是 SeasonClosed。
        bool mapleClosed = mapleDef is not null
            && mapleDef.Seasons.Count > 0
            && !mapleDef.Seasons.Contains(live.Date.SeasonIndex);
        CommandResult mapleCheck = live.Validate(new Gather("maple_grove"));
        bool seasonOk = mapleClosed
            ? mapleCheck.Error == CommandError.SeasonClosed
                && !_hud.GatherEnabled("maple_grove")
                && _hud.GatherRowText("maple_grove").Contains("季节关闭", StringComparison.Ordinal)
            : mapleCheck.IsSuccess;
        CommandResult gatherUnknown = live.Validate(new Gather("no_such_node"));
        bool gatherInvalidOk = gatherUnknown.Error == CommandError.UnknownContent;
        _hud.CloseGathering();
        bool gatherAllOk = gatherPanelOk
            && gatherTextOk
            && gatherOpenOk
            && gatherOneOk
            && gatherEmptyOk
            && gatherRegrowOk
            && seasonOk
            && gatherInvalidOk;

        // 买车 → 重复购买 AlreadyOwned → 升级到 2 级；载重与费用全部取 Rules。
        _hud.OpenVehicles();
        int vehicleWorldBefore = _world.VehicleCount;
        long vehicleGoldBefore = GoldOf(live);
        int vehicleBuyEvents = 0;
        void OnVehicleBought(int vehicleValue, int vehicleHandle) => vehicleBuyEvents++;
        _simHost.VehicleBought += OnVehicleBought;
        _hud.PressBuyVehicle("handcart");
        _simHost.VehicleBought -= OnVehicleBought;
        int handcartValue = _hud.OwnedVehicleValue("handcart");
        CommandResult cartAgain = live.Validate(new BuyVehicle("handcart"));
        int cartCapacity = handcartValue != 0
            ? live.Rules.Production.VehicleCapacity(new EntityId(handcartValue))
            : 0;
        bool vehicleBuyOk = cartDef is not null
            && vehicleBuyEvents == 1
            && vehicleGoldBefore - GoldOf(live) == cartDef.BuyCost
            && _world.VehicleCount == vehicleWorldBefore + 1
            && cartCapacity == cartDef.Capacity
            && _hud.VehicleRowText("handcart").Contains("Lv 1", StringComparison.Ordinal)
            && !_hud.VehicleBuyEnabled("handcart")
            && _hud.VehicleUpgradeEnabled("handcart")
            && cartAgain.Error == CommandError.AlreadyOwned;

        long upgradeGoldBefore = GoldOf(live);
        long upgradeCost = handcartValue != 0
            ? live.Rules.Production.VehicleUpgradeCost(new EntityId(handcartValue))
            : -1;
        int vehicleUpgradeEvents = 0;
        int vehicleUpgradeLevel = 0;
        void OnVehicleUpgraded(int vehicleValue, int level)
        {
            if (vehicleValue == handcartValue)
            {
                vehicleUpgradeEvents++;
                vehicleUpgradeLevel = level;
            }
        }

        _simHost.VehicleUpgraded += OnVehicleUpgraded;
        _hud.PressUpgradeVehicle("handcart");
        _simHost.VehicleUpgraded -= OnVehicleUpgraded;
        int cartCapacityAfter = handcartValue != 0
            ? live.Rules.Production.VehicleCapacity(new EntityId(handcartValue))
            : 0;
        bool vehicleUpgradeOk = cartDef is not null
            && vehicleUpgradeEvents == 1
            && vehicleUpgradeLevel == 2
            && upgradeCost > 0
            && upgradeGoldBefore - GoldOf(live) == upgradeCost
            && cartCapacityAfter == cartCapacity + cartDef.UpgradeCapacity
            && _hud.VehicleRowText("handcart").Contains("Lv 2", StringComparison.Ordinal)
            && _hud.VehicleUpgradeEnabled("handcart")
            && !_hud.VehicleBuyEnabled("handcart");
        CommandResult vehicleUnknown = live.Validate(new BuyVehicle("no_such_vehicle"));
        bool vehicleInvalidOk = vehicleUnknown.Error == CommandError.UnknownContent;
        _hud.CloseVehicles();

        // 存档往返：采集点剩余次数与车辆等级都要保留。
        bool gatherSaveOk = false;
        if (_factory is not null && _content is not null)
        {
            SimulationLoadResult gatherLoaded = _factory.Load(
                _content,
                live.Save(),
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (gatherLoaded.IsSuccess && gatherLoaded.Simulation is not null)
            {
                bool vehicleSaved = false;
                foreach (EntityId entity in gatherLoaded.Simulation.World.EntitiesWith<Vehicle>())
                {
                    Vehicle loadedVehicle = gatherLoaded.Simulation.World.Get<Vehicle>(entity);
                    if (loadedVehicle.VehicleHandle == cartHandle && loadedVehicle.Level == 2)
                    {
                        vehicleSaved = true;
                    }
                }

                gatherSaveOk = gatherLoaded.Simulation.Rules.Production.NodeRemaining(oakHandle)
                        == live.Rules.Production.NodeRemaining(oakHandle)
                    && vehicleSaved;
            }
        }

        bool vehicleAllOk = vehicleTextOk
            && vehicleBuyOk
            && vehicleUpgradeOk
            && vehicleInvalidOk
            && gatherSaveOk;

        report = "gather: rows=" + gatherRowCount
            + "/" + live.Content.GatheringNodes.Count
            + " panelOk=" + gatherPanelOk + " textOk=" + gatherTextOk
            + " openOk=" + gatherOpenOk + "\n"
            + "gatherOne: events=" + gatherEvents + " units=" + gatherUnits
            + " gold=" + gatherGold + " apple=" + appleBefore + "->" + appleAfter
            + " ok=" + gatherOneOk + "\n"
            + "gatherEmpty: again=" + oakEmpty.Error + " regrowTicks=" + regrowTicks
            + " ok=" + gatherEmptyOk + " regrowOk=" + gatherRegrowOk + "\n"
            + "gatherSeason: season=@b74_season@ closed=" + mapleClosed
            + " check=" + mapleCheck.Error + " unknown=" + gatherUnknown.Error
            + " ok=" + seasonOk + " invalidOk=" + gatherInvalidOk + "\n"
            + "vehicle: rows=" + vehicleRowCount
            + "/" + live.Content.Vehicles.Count
            + " panelOk=" + gatherPanelOk + " textOk=" + vehicleTextOk + "\n"
            + "vehicleBuy: events=" + vehicleBuyEvents + " value=" + handcartValue
            + " world=" + vehicleWorldBefore + "->@b74_world@"
            + " capacity=" + cartCapacity + " again=" + cartAgain.Error
            + " ok=" + vehicleBuyOk + "\n"
            + "vehicleUpgrade: events=" + vehicleUpgradeEvents
            + " level=" + vehicleUpgradeLevel + " cost=" + upgradeCost
            + " capacity=" + cartCapacity + "->" + cartCapacityAfter
            + " unknown=" + vehicleUnknown.Error
            + " ok=" + vehicleUpgradeOk + " invalidOk=" + vehicleInvalidOk + "\n"
            + "gatherVehicleSave: saveOk=" + gatherSaveOk
            + " allOk=" + (gatherAllOk && vehicleAllOk) + "\n";
        return gatherAllOk && vehicleAllOk;
    }

    /// <summary>
    /// 第 29 批 smoke：执照 / 研究。
    /// 由 RunSmoke 调用，断言与报告文本原样搬自 Main.Smoke.cs。
    /// </summary>
    private bool RunGrowthSmoke(ISimulation live, out string report)
    {
        // 先补金币，避免前面的长链路把余额花光导致购买断言依赖运行顺序。
        live.Execute(new GrantGold(5000));
        int licenseRows = _hud.LicenseRowCount;
        int researchRows = _hud.ResearchRowCount;
        _hud.OpenGrowth();
        bool growthPanelOk = _hud.GrowthPanelOpen
            && licenseRows == live.Content.Licenses.Count
            && researchRows == live.Content.Research.Count
            && licenseRows == 3
            && researchRows == 4;
        live.Content.Crops.TryGet("strawberry", out CropDef? strawberryDef, out int strawberryHandle);
        live.Content.Licenses.TryGet(
            "strawberry_license",
            out LicenseDef? strawberryLicense,
            out int strawberryLicenseHandle);
        bool growthTextOk = strawberryDef is not null
            && strawberryLicense is not null
            && _hud.LicenseRowText("strawberry_license").Contains(
                strawberryLicense.Name,
                StringComparison.Ordinal)
            && _hud.LicenseRowText("strawberry_license").Contains(
                "覆盖作物 " + strawberryDef.Name,
                StringComparison.Ordinal)
            && _hud.LicenseRowText("strawberry_license").Contains(
                strawberryLicense.Cost + " 金",
                StringComparison.Ordinal);

        int licensePlot = FindEmptyPlotValue(live);
        CommandResult strawberryLocked = licensePlot != 0
            ? live.Validate(new PlantCrop(new EntityId(licensePlot), "strawberry"))
            : CommandResult.Fail(CommandError.NotAPlot);
        bool licenseLockedOk = strawberryDef is not null
            && strawberryLicense is not null
            && strawberryHandle >= 0
            && licensePlot != 0
            && strawberryLocked.Error == CommandError.CropLocked
            && _hud.LicenseBuyEnabled("strawberry_license");

        long licenseGoldBefore = GoldOf(live);
        int licenseEvents = 0;
        int licenseEventHandle = -1;
        void OnLicensePurchased(int licenseHandle)
        {
            if (licenseHandle == strawberryLicenseHandle)
            {
                licenseEvents++;
                licenseEventHandle = licenseHandle;
            }
        }

        _simHost.LicensePurchased += OnLicensePurchased;
        _hud.PressLicenseBuy("strawberry_license");
        _simHost.LicensePurchased -= OnLicensePurchased;
        long licenseGoldAfterBuy = GoldOf(live);
        bool licenseUnlocked = strawberryLicense is not null
            && live.Rules.Unlocks.IsLicenseUnlocked(strawberryLicenseHandle);
        CommandResult strawberryPlantAfter = licensePlot != 0 && licenseUnlocked
            ? live.Validate(new PlantCrop(new EntityId(licensePlot), "strawberry"))
            : CommandResult.Fail(CommandError.CropLocked);
        bool strawberryPlanted = licensePlot != 0
            && strawberryPlantAfter.IsSuccess
            && live.Execute(new PlantCrop(new EntityId(licensePlot), "strawberry")).IsSuccess;
        bool licenseBuyOk = strawberryLicense is not null
            && licenseEvents == 1
            && licenseEventHandle == strawberryLicenseHandle
            && licenseGoldBefore - licenseGoldAfterBuy == strawberryLicense.Cost
            && licenseUnlocked
            && strawberryPlanted
            && !_hud.LicenseBuyEnabled("strawberry_license")
            && _hud.LicenseRowText("strawberry_license").Contains(
                "已解锁",
                StringComparison.Ordinal);

        CommandResult researchPrerequisiteBlocked =
            live.Validate(new PurchaseResearch("carrot_breed"));
        bool researchPrerequisiteOk = researchPrerequisiteBlocked.Error
                == CommandError.PrerequisiteNotMet
            && !_hud.ResearchBuyEnabled("carrot_breed")
            && _hud.ResearchRowText("carrot_breed").Contains(
                "前置 土壤学 未满足",
                StringComparison.Ordinal)
            && _hud.ResearchBuyEnabled("soil_study");

        long researchGoldBefore = GoldOf(live);
        int soilEvents = 0;
        void OnSoilPurchased(int researchHandle)
        {
            if (live.Content.Research.TryGet("soil_study", out _, out int soilStudyHandle)
                && researchHandle == soilStudyHandle)
            {
                soilEvents++;
            }
        }

        _simHost.ResearchPurchased += OnSoilPurchased;
        _hud.PressResearchBuy("soil_study");
        _simHost.ResearchPurchased -= OnSoilPurchased;
        live.Content.Research.TryGet("soil_study", out ResearchDef? soilDefinition, out int soilHandle);
        bool soilUnlocked = live.Rules.Unlocks.IsResearchUnlocked(soilHandle);
        int carrotResearchEvents = 0;
        void OnCarrotResearchPurchased(int researchHandle)
        {
            if (live.Content.Research.TryGet("carrot_breed", out _, out int carrotHandle)
                && researchHandle == carrotHandle)
            {
                carrotResearchEvents++;
            }
        }

        _simHost.ResearchPurchased += OnCarrotResearchPurchased;
        _hud.PressResearchBuy("carrot_breed");
        _simHost.ResearchPurchased -= OnCarrotResearchPurchased;
        live.Content.Research.TryGet(
            "carrot_breed",
            out ResearchDef? carrotDefinition,
            out int carrotResearchHandle);
        long researchGoldAfterBuy = GoldOf(live);
        bool carrotUnlocked = live.Rules.Unlocks.IsResearchUnlocked(carrotResearchHandle);
        bool researchBuyOk = soilDefinition is not null
            && carrotDefinition is not null
            && soilEvents == 1
            && soilUnlocked
            && carrotResearchEvents == 1
            && carrotUnlocked
            && _hud.ResearchRowText("soil_study").Contains("已完成", StringComparison.Ordinal)
            && _hud.ResearchRowText("carrot_breed").Contains("已完成", StringComparison.Ordinal);

        bool growthSaveOk = false;
        if (_factory is not null && _content is not null)
        {
            SimulationLoadResult growthLoaded = _factory.Load(
                _content,
                live.Save(),
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (growthLoaded.IsSuccess && growthLoaded.Simulation is not null)
            {
                growthSaveOk = growthLoaded.Simulation.Content.Licenses.TryGetHandle(
                        "strawberry_license",
                        out int loadedLicense)
                    && growthLoaded.Simulation.Rules.Unlocks.IsLicenseUnlocked(loadedLicense)
                    && growthLoaded.Simulation.Content.Research.TryGetHandle(
                        "soil_study",
                        out int loadedSoil)
                    && growthLoaded.Simulation.Rules.Unlocks.IsResearchUnlocked(loadedSoil)
                    && growthLoaded.Simulation.Content.Research.TryGetHandle(
                        "carrot_breed",
                        out int loadedCarrot)
                    && growthLoaded.Simulation.Rules.Unlocks.IsResearchUnlocked(loadedCarrot);
            }
        }

        _hud.CloseGrowth();
        bool growthAllOk = growthPanelOk
            && growthTextOk
            && licenseLockedOk
            && licenseBuyOk
            && researchPrerequisiteOk
            && researchBuyOk
            && growthSaveOk;

        report = "growth: licenseRows=" + licenseRows + "/" + live.Content.Licenses.Count
            + " researchRows=" + researchRows + "/" + live.Content.Research.Count
            + " panelOk=" + growthPanelOk + " textOk=" + growthTextOk + "\n"
            + "license: id=strawberry_license cost="
            + (strawberryLicense is not null ? strawberryLicense.Cost : -1)
            + " locked=" + strawberryLocked.Error
            + " events=" + licenseEvents
            + " gold=" + licenseGoldBefore + "->" + licenseGoldAfterBuy
            + " unlocked=" + licenseUnlocked + " planted=" + strawberryPlanted
            + " lockedOk=" + licenseLockedOk + " buyOk=" + licenseBuyOk + "\n"
            + "research: prereq=" + researchPrerequisiteBlocked.Error
            + " prereqOk=" + researchPrerequisiteOk
            + " soilEvents=" + soilEvents + " carrotEvents=" + carrotResearchEvents
            + " gold=" + researchGoldBefore + "->" + researchGoldAfterBuy
            + " soil=" + soilUnlocked + " carrot=" + carrotUnlocked
            + " buyOk=" + researchBuyOk + "\n"
            + "growthSave: saveOk=" + growthSaveOk
            + " allOk=" + growthAllOk + "\n";
        return growthAllOk;
    }
}
