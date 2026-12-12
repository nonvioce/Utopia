using System;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;


namespace Funfun.Game.Sim;

public partial class SimHost : Node
{
    private string CropName(int cropHandle)
    {
        return _sim is not null && _sim.Content.Crops.Contains(cropHandle)
            ? _sim.Content.Crops[cropHandle].Name
            : "作物";
    }

    private string BuildingName(int buildingHandle)
    {
        return _sim is not null && _sim.Content.Buildings.Contains(buildingHandle)
            ? _sim.Content.Buildings[buildingHandle].Name
            : "建筑";
    }

    private string LandName(int landHandle)
    {
        return _sim is not null && _sim.Content.LandParcels.Contains(landHandle)
            ? _sim.Content.LandParcels[landHandle].Name
            : "土地";
    }

    /// <summary>金币变化的小后缀：0 不显示，正数带 +，负数原样带 -。</summary>
    private static string GoldDeltaText(long delta)
    {
        return delta == 0 ? string.Empty : " " + (delta > 0 ? "+" : string.Empty) + delta + " 金";
    }

    private string AnimalName(int animalHandle)
    {
        return _sim is not null && _sim.Content.Animals.Contains(animalHandle)
            ? _sim.Content.Animals[animalHandle].Name
            : "动物";
    }

    private string WorkerName(int workerHandle)
    {
        return _sim is not null && _sim.Content.Workers.Contains(workerHandle)
            ? _sim.Content.Workers[workerHandle].Name
            : "工人";
    }

    private string EquipmentName(int equipmentHandle)
    {
        return _sim is not null && _sim.Content.Equipment.Contains(equipmentHandle)
            ? _sim.Content.Equipment[equipmentHandle].Name
            : "装备";
    }

    private string SkillName(int skillHandle)
    {
        return _sim is not null && _sim.Content.Skills.Contains(skillHandle)
            ? _sim.Content.Skills[skillHandle].Name
            : "技能";
    }

    private string LicenseName(int licenseHandle)
    {
        return _sim is not null && _sim.Content.Licenses.Contains(licenseHandle)
            ? _sim.Content.Licenses[licenseHandle].Name
            : "执照";
    }

    private string ResearchName(int researchHandle)
    {
        return _sim is not null && _sim.Content.Research.Contains(researchHandle)
            ? _sim.Content.Research[researchHandle].Name
            : "研究";
    }

    private string PlaceName(int placeHandle)
    {
        return _sim is not null && _sim.Content.Places.Contains(placeHandle)
            ? _sim.Content.Places[placeHandle].Name
            : "场所";
    }

    private string InvestmentName(int investmentHandle)
    {
        return _sim is not null && _sim.Content.Investments.Contains(investmentHandle)
            ? _sim.Content.Investments[investmentHandle].Name
            : "投资";
    }

    private string VehicleName(int vehicleHandle)
    {
        return _sim is not null && _sim.Content.Vehicles.Contains(vehicleHandle)
            ? _sim.Content.Vehicles[vehicleHandle].Name
            : "车辆";
    }

    private string TourName(int tourHandle)
    {
        return _sim is not null && _sim.Content.Tours.Contains(tourHandle)
            ? _sim.Content.Tours[tourHandle].Name
            : "观光点";
    }

    private string ContestName(int contestHandle)
    {
        return _sim is not null && _sim.Content.Contests.Contains(contestHandle)
            ? _sim.Content.Contests[contestHandle].Name
            : "评鉴";
    }

    private string StoryName(int storyHandle)
    {
        return _sim is not null && _sim.Content.Stories.Contains(storyHandle)
            ? _sim.Content.Stories[storyHandle].Title
            : "剧情";
    }

    private string CustomerName(int customerHandle)
    {
        return _sim is not null && _sim.Content.Customers.Contains(customerHandle)
            ? _sim.Content.Customers[customerHandle].Name
            : "顾客";
    }

    private string ItemName(int itemHandle)
    {
        return _sim is not null && _sim.Content.Items.Contains(itemHandle)
            ? _sim.Content.Items[itemHandle].Name
            : "道具";
    }

    /// <summary>升级事件只带实体 id；名称按实体的 VehicleHandle 回查内容表。</summary>
    private string VehicleNameOf(EntityId entity)
    {
        return _sim is not null && _sim.World.TryGet(entity, out Vehicle vehicle)
            ? VehicleName(vehicle.VehicleHandle)
            : "车辆";
    }

    private string RequestName(int requestHandle)
    {
        return _sim is not null && _sim.Content.Requests.Contains(requestHandle)
            ? _sim.Content.Requests[requestHandle].Name
            : "委托";
    }

    private string FeedName(int animalHandle)
    {
        if (_sim is null || !_sim.Content.Animals.Contains(animalHandle))
        {
            return "饲料";
        }

        string feed = _sim.Content.Animals[animalHandle].FeedCrop;
        if (string.IsNullOrEmpty(feed) || !_sim.Content.Crops.TryGet(feed, out CropDef? definition, out _)
            || definition is null)
        {
            return "饲料";
        }

        return definition.Name;
    }
}
