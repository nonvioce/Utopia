using System.Text;
using System.Threading.Tasks;
using Funfun.Game.UI;
using Godot;

namespace Funfun.Game.App;

/// <summary>13 个详情浮层在三档分辨率下的布局检查入口（公共断言见 DetailCommon）。</summary>
public partial class Main
{
    private async Task<bool> CheckTierCropDetailAsync(
        LayoutTier tier,
        Rect2 safeRect,
        StringBuilder report)
    {
        _hud.OpenSeeds();
        await TwoLayoutFramesAsync();
        DetailSampleOutcome result = await CheckDetailSampleAsync(new DetailCheckSample
        {
            Prefix = "Crop",
            Open = () => _hud.OpenCropDetail("carrot"),
            IsOpen = () => _hud.CropDetailOpen,
            ParentOpen = () => _hud.SeedPanelOpen,
            Close = () => _hud.CloseCropDetail(),
            RowCount = () => _hud.CropDetailRowCount,
            AcceptRows = rows => rows == 12,
        }, safeRect);
        _hud.OpenActions();
        await TwoLayoutFramesAsync();
        AppendDetailReport(report, "cropdetail", tier, result);
        return result.Ok;
    }

    private async Task<bool> CheckTierBuildDetailAsync(
        LayoutTier tier,
        Rect2 safeRect,
        StringBuilder report)
    {
        _hud.OpenBuilds();
        await TwoLayoutFramesAsync();
        DetailSampleOutcome result = await CheckDetailSampleAsync(new DetailCheckSample
        {
            Prefix = "Build",
            Open = () => _hud.OpenBuildDetail("house_a"),
            IsOpen = () => _hud.BuildDetailOpen,
            ParentOpen = () => _hud.BuildPanelOpen,
            Close = () => _hud.CloseBuildDetail(),
            RowCount = () => _hud.BuildDetailRowCount,
            AcceptRows = rows => rows == 15,
        }, safeRect);
        _hud.OpenActions();
        await TwoLayoutFramesAsync();
        AppendDetailReport(report, "builddetail", tier, result);
        return result.Ok;
    }

    private async Task<bool> CheckTierRecipeDetailAsync(
        LayoutTier tier,
        Rect2 safeRect,
        StringBuilder report)
    {
        _hud.OpenBuilds();
        await TwoLayoutFramesAsync();
        DetailSampleOutcome result = await CheckDetailSampleAsync(new DetailCheckSample
        {
            Prefix = "Recipe",
            Open = () => _hud.OpenFactoryRecipeDetail("stew_pot"),
            IsOpen = () => _hud.RecipeDetailOpen,
            ParentOpen = () => _hud.BuildPanelOpen,
            Close = () => _hud.CloseRecipeDetail(),
            RowCount = () => _hud.RecipeDetailRowCount,
            AcceptRows = rows => rows == 8,
        }, safeRect);
        _hud.OpenActions();
        await TwoLayoutFramesAsync();
        AppendDetailReport(report, "recipedetail", tier, result);
        return result.Ok;
    }

    private async Task<bool> CheckTierAnimalDetailAsync(
        LayoutTier tier,
        Rect2 safeRect,
        StringBuilder report)
    {
        _hud.OpenShop();
        await TwoLayoutFramesAsync();
        DetailSampleOutcome result = await CheckDetailSampleAsync(new DetailCheckSample
        {
            Prefix = "Animal",
            Open = () => _hud.OpenAnimalDetail("cow"),
            IsOpen = () => _hud.AnimalDetailOpen,
            ParentOpen = () => _hud.ShopOpen,
            Close = () => _hud.CloseAnimalDetail(),
            RowCount = () => _hud.AnimalDetailRowCount,
            AcceptRows = rows => rows == 7,
        }, safeRect);
        _hud.CloseShop();
        _hud.OpenActions();
        await TwoLayoutFramesAsync();
        AppendDetailReport(report, "animaldetail", tier, result);
        return result.Ok;
    }

    private async Task<bool> CheckTierContestDetailAsync(
        LayoutTier tier,
        Rect2 safeRect,
        StringBuilder report)
    {
        _hud.OpenContests();
        await TwoLayoutFramesAsync();
        DetailSampleOutcome result = await CheckDetailSampleAsync(new DetailCheckSample
        {
            Prefix = "Contest",
            Open = () => _hud.OpenContestDetail("egg_show"),
            IsOpen = () => _hud.ContestDetailOpen,
            ParentOpen = () => _hud.ContestsPanelOpen,
            Close = () => _hud.CloseContestDetail(),
            RowCount = () => _hud.ContestDetailRowCount,
            AcceptRows = rows => rows == 12,
        }, safeRect);
        _hud.CloseContests();
        _hud.OpenActions();
        await TwoLayoutFramesAsync();
        AppendDetailReport(report, "contestdetail", tier, result);
        return result.Ok;
    }

    private async Task<bool> CheckTierRequestDetailAsync(
        LayoutTier tier,
        Rect2 safeRect,
        StringBuilder report)
    {
        _hud.OpenRequests();
        await TwoLayoutFramesAsync();
        DetailSampleOutcome result = await CheckDetailSampleAsync(new DetailCheckSample
        {
            Prefix = "Request",
            Open = () => _hud.OpenRequestDetail("carrot_order"),
            IsOpen = () => _hud.RequestDetailOpen,
            ParentOpen = () => _hud.RequestPanelOpen,
            Close = () => _hud.CloseRequestDetail(),
            RowCount = () => _hud.RequestDetailRowCount,
            AcceptRows = rows => rows == 11,
        }, safeRect);
        _hud.CloseRequests();
        _hud.OpenActions();
        await TwoLayoutFramesAsync();
        AppendDetailReport(report, "requestdetail", tier, result);
        return result.Ok;
    }

    private async Task<bool> CheckTierGatherDetailAsync(
        LayoutTier tier,
        Rect2 safeRect,
        StringBuilder report)
    {
        _hud.OpenGathering();
        await TwoLayoutFramesAsync();
        bool headerOk = GatherAllHeaderOk(out string headerDetail);
        report.AppendLine(
            "gatherall_header[" + tier.Name + "] " + headerDetail + " ok=" + headerOk);
        DetailSampleOutcome result = await CheckDetailSampleAsync(new DetailCheckSample
        {
            Prefix = "Gather",
            Open = () => _hud.OpenGatherDetail("maple_grove"),
            IsOpen = () => _hud.GatherDetailOpen,
            ParentOpen = () => _hud.GatherPanelOpen,
            Close = () => _hud.CloseGatherDetail(),
            RowCount = () => _hud.GatherDetailRowCount,
            AcceptRows = rows => rows >= 1,
        }, safeRect);
        _hud.CloseGathering();
        await TwoLayoutFramesAsync();
        AppendDetailReport(report, "gatherdetail", tier, result);
        return headerOk && result.Ok;
    }

    private async Task<bool> CheckTierTourDetailAsync(
        LayoutTier tier,
        Rect2 safeRect,
        StringBuilder report)
    {
        _hud.OpenTours();
        await TwoLayoutFramesAsync();
        DetailSampleOutcome result = await CheckDetailSampleAsync(new DetailCheckSample
        {
            Prefix = "Tour",
            Open = () => _hud.OpenTourDetail("starlight"),
            IsOpen = () => _hud.TourDetailOpen,
            ParentOpen = () => _hud.ToursPanelOpen,
            Close = () => _hud.CloseTourDetail(),
            RowCount = () => _hud.TourDetailRowCount,
            AcceptRows = rows => rows >= 1,
        }, safeRect);
        _hud.CloseTours();
        await TwoLayoutFramesAsync();
        AppendDetailReport(report, "tourdetail", tier, result);
        return result.Ok;
    }

    private async Task<bool> CheckTierTownDetailAsync(
        LayoutTier tier,
        Rect2 safeRect,
        StringBuilder report)
    {
        _hud.OpenTown();
        await TwoLayoutFramesAsync();
        DetailSampleOutcome result = await CheckDetailSampleAsync(new DetailCheckSample
        {
            Prefix = "Town",
            Open = () => _hud.OpenTownDetailPlace("farmers_market"),
            IsOpen = () => _hud.TownDetailOpen,
            ParentOpen = () => _hud.TownPanelOpen,
            Close = () => _hud.CloseTownDetail(),
            RowCount = () => _hud.TownDetailRowCount,
            AcceptRows = rows => rows >= 1,
            AllowWrap = true,
            CheckDescriptionRow = true,
            BodyInsideByY = true,
        }, safeRect);
        _hud.CloseTown();
        await TwoLayoutFramesAsync();
        AppendDetailReport(report, "towndetail", tier, result);
        return result.Ok;
    }

    private async Task<bool> CheckTierVehicleDetailAsync(
        LayoutTier tier,
        Rect2 safeRect,
        StringBuilder report)
    {
        _hud.OpenVehicles();
        await TwoLayoutFramesAsync();
        DetailSampleOutcome result = await CheckDetailSampleAsync(new DetailCheckSample
        {
            Prefix = "Vehicle",
            Open = () => _hud.OpenVehicleDetail("handcart"),
            IsOpen = () => _hud.VehicleDetailOpen,
            ParentOpen = () => _hud.VehiclePanelOpen,
            Close = () => _hud.CloseVehicleDetail(),
            RowCount = () => _hud.VehicleDetailRowCount,
            AcceptRows = rows => rows >= 1,
        }, safeRect);
        _hud.CloseVehicles();
        await TwoLayoutFramesAsync();
        AppendDetailReport(report, "vehicledetail", tier, result);
        return result.Ok;
    }

    private async Task<bool> CheckTierWorkerDetailAsync(
        LayoutTier tier,
        Rect2 safeRect,
        StringBuilder report)
    {
        _hud.OpenWorkers();
        await TwoLayoutFramesAsync();
        DetailSampleOutcome result = await CheckDetailSampleAsync(new DetailCheckSample
        {
            Prefix = "Worker",
            Open = () => _hud.OpenWorkerDetail("farmer"),
            IsOpen = () => _hud.WorkerDetailOpen,
            ParentOpen = () => _hud.WorkerPanelOpen,
            Close = () => _hud.CloseWorkerDetail(),
            RowCount = () => _hud.WorkerDetailRowCount,
            AcceptRows = rows => rows >= 7,
        }, safeRect);
        _hud.CloseWorkers();
        await TwoLayoutFramesAsync();
        AppendDetailReport(report, "workerdetail", tier, result);
        return result.Ok;
    }

    private async Task<bool> CheckTierGrowthDetailAsync(
        LayoutTier tier,
        Rect2 safeRect,
        StringBuilder report)
    {
        _hud.OpenGrowth();
        await TwoLayoutFramesAsync();
        DetailSampleOutcome license = await CheckDetailSampleAsync(new DetailCheckSample
        {
            Prefix = "Growth",
            Open = () => _hud.OpenGrowthDetailLicense("strawberry_license"),
            IsOpen = () => _hud.GrowthDetailOpen,
            ParentOpen = () => _hud.GrowthPanelOpen,
            Close = () => _hud.PressGrowthDetailClose(),
            RowCount = () => _hud.GrowthDetailRowCount,
            AcceptRows = rows => rows == 6,
            Kind = () => _hud.GrowthDetailKind,
            ExpectedKind = GrowthDetailText.KindLicense,
            RequireParentAfterClose = true,
        }, safeRect);
        DetailSampleOutcome research = await CheckDetailSampleAsync(new DetailCheckSample
        {
            Prefix = "Growth",
            Open = () => _hud.OpenGrowthDetailResearch("carrot_breed"),
            IsOpen = () => _hud.GrowthDetailOpen,
            ParentOpen = () => _hud.GrowthPanelOpen,
            Close = () => _hud.CloseGrowthDetail(),
            RowCount = () => _hud.GrowthDetailRowCount,
            AcceptRows = rows => rows == 6,
            Kind = () => _hud.GrowthDetailKind,
            ExpectedKind = GrowthDetailText.KindResearch,
        }, safeRect);
        _hud.OpenActions();
        await TwoLayoutFramesAsync();
        var combined = new DetailSampleOutcome(
            license.Ok && research.Ok,
            research.Rows,
            research.Inside);
        AppendDetailReport(report, "growthdetail", tier, combined);
        return combined.Ok;
    }

    private async Task<bool> CheckTierItemDetailAsync(
        LayoutTier tier,
        Rect2 safeRect,
        StringBuilder report)
    {
        _hud.OpenItems();
        await TwoLayoutFramesAsync();
        DetailSampleOutcome first = await CheckDetailSampleAsync(new DetailCheckSample
        {
            Prefix = "Item",
            Open = () => _hud.OpenItemDetail("fertilizer"),
            IsOpen = () => _hud.ItemDetailOpen,
            ParentOpen = () => _hud.ItemPanelOpen,
            Close = () => _hud.PressItemDetailClose(),
            RowCount = () => _hud.ItemDetailRowCount,
            AcceptRows = rows => rows == 6,
            Kind = () => _hud.ItemDetailKind,
            ExpectedKind = ItemDetailText.KindText,
            RequireParentAfterClose = true,
        }, safeRect);
        DetailSampleOutcome second = await CheckDetailSampleAsync(new DetailCheckSample
        {
            Prefix = "Item",
            Open = () => _hud.OpenItemDetail("price_tag"),
            IsOpen = () => _hud.ItemDetailOpen,
            ParentOpen = () => _hud.ItemPanelOpen,
            Close = () => _hud.CloseItemDetail(),
            RowCount = () => _hud.ItemDetailRowCount,
            AcceptRows = rows => rows == 6,
            Kind = () => _hud.ItemDetailKind,
            ExpectedKind = ItemDetailText.KindText,
        }, safeRect);
        _hud.OpenActions();
        await TwoLayoutFramesAsync();
        var combined = new DetailSampleOutcome(
            first.Ok && second.Ok,
            second.Rows,
            second.Inside);
        AppendDetailReport(report, "itemdetail", tier, combined);
        return combined.Ok;
    }
}
