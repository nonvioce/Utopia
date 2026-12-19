using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Rules;
using Funfun.Sim.Spatial;
using Funfun.Sim.State;
using Funfun.Sim.Time;

namespace Funfun.Game.DevSim;

/// <summary>dev-only 规则查询分片：只实现表现层与假模拟器自身用得到的部分，其余返回 0 / false / 空。</summary>
public sealed partial class DevRules
{
    // —— IWorkerRules ——

    /// <summary>住房容量 = 已建成建筑的 Housing 之和；dev 开局两栋住宅共 3 个床位。</summary>
    public int HousingCapacity()
    {
        int capacity = 0;
        foreach (EntityId entity in World.EntitiesWith<Building>())
        {
            Building building = World.Get<Building>(entity);
            if (Content.Buildings.Contains(building.BuildingHandle))
            {
                capacity += Content.Buildings[building.BuildingHandle].Housing;
            }
        }

        return capacity;
    }

    /// <summary>只有非机器人占住房；模板缺失时按占住房处理，避免容量被静默放大。</summary>
    public int HousingUsed()
    {
        int used = 0;
        foreach (EntityId entity in World.EntitiesWith<Worker>())
        {
            Worker worker = World.Get<Worker>(entity);
            if (!Content.Workers.Contains(worker.WorkerHandle)
                || !Content.Workers[worker.WorkerHandle].IsRobot)
            {
                used++;
            }
        }

        return used;
    }

    public bool HasHousingCapacity() => HousingUsed() < HousingCapacity();

    public int WorkerCount() => _owner.WorkerCount;

    public long TotalWages()
    {
        long wages = 0;
        foreach (EntityId entity in World.EntitiesWith<Worker>())
        {
            Worker worker = World.Get<Worker>(entity);
            if (Content.Workers.Contains(worker.WorkerHandle)
                && !Content.Workers[worker.WorkerHandle].IsRobot)
            {
                wages += Content.Workers[worker.WorkerHandle].Salary;
            }
        }

        return wages;
    }

    public long TotalUpkeep() => 0;

    public int PullPower(int power) => power;

    // —— IUnlockRules ——

    /// <summary>
    /// dev 口径：作物只要被某张 Crop 执照列进 Targets，就必须先解锁该执照；
    /// 没有任何执照列它的作物不受执照限制。研究同理：
    /// 显式 <see cref="CropDef.RequiresResearch"/> 必须完成；若有 UnlockCrop 研究指向它，
    /// 至少完成其中一项。两条都满足才可种。
    /// </summary>
    public bool IsCropAllowed(int cropHandle)
    {
        if (!Content.Crops.Contains(cropHandle))
        {
            return false;
        }

        CropDef def = Content.Crops[cropHandle];
        return LicenseAllows(LicenseKind.Crop, def.Id) && ResearchAllowsCrop(def);
    }

    public bool IsBuildingAllowed(int buildingHandle) =>
        Content.Buildings.Contains(buildingHandle)
        && LicenseAllows(LicenseKind.Building, Content.Buildings[buildingHandle].Id);

    public bool IsRecipeAllowed(int recipeHandle) =>
        Content.FactoryRecipes.Contains(recipeHandle)
        && LicenseAllows(LicenseKind.Recipe, Content.FactoryRecipes[recipeHandle].Id);

    public bool IsCombinationAllowed(int recipeHandle) =>
        Content.CombinationRecipes.Contains(recipeHandle)
        && LicenseAllows(LicenseKind.Recipe, Content.CombinationRecipes[recipeHandle].Id);

    public bool IsLicenseUnlocked(int licenseHandle) =>
        Content.Licenses.Contains(licenseHandle)
        && _owner.IsLicenseStateUnlocked(licenseHandle);

    public bool IsResearchUnlocked(int researchHandle) =>
        Content.Research.Contains(researchHandle)
        && _owner.IsResearchStateUnlocked(researchHandle);

    public bool IsResearchPrerequisiteMet(int researchHandle)
    {
        if (!Content.Research.Contains(researchHandle))
        {
            return false;
        }

        string requires = Content.Research[researchHandle].Requires;
        return string.IsNullOrEmpty(requires)
            || (Content.Research.TryGet(requires, out _, out int required)
                && IsResearchUnlocked(required));
    }

    public bool IsPlaceOpened(int placeHandle) =>
        Content.Places.Contains(placeHandle)
        && _owner.PlacePhaseOf(placeHandle) == PlacePhase.Opened;

    /// <summary>
    /// 场所开放条件：建筑总数、指定建筑、指定研究三项都满足。
    /// 只读世界组件与内容表，不缓存判定结果。
    /// </summary>
    public bool ArePlaceConditionsMet(int placeHandle)
    {
        if (!Content.Places.Contains(placeHandle))
        {
            return false;
        }

        PlaceDef def = Content.Places[placeHandle];
        if (def.RequiresBuildings > 0 && World.Count<Building>() < def.RequiresBuildings)
        {
            return false;
        }

        if (!string.IsNullOrEmpty(def.RequiresBuilding) && !HasBuilding(def.RequiresBuilding))
        {
            return false;
        }

        if (!string.IsNullOrEmpty(def.RequiresResearch))
        {
            if (!Content.Research.TryGet(def.RequiresResearch, out _, out int researchHandle)
                || !IsResearchUnlocked(researchHandle))
            {
                return false;
            }
        }

        return true;
    }

    public int UnlockedLicenseCount()
    {
        int count = 0;
        for (int handle = 0; handle < Content.Licenses.Count; handle++)
        {
            if (IsLicenseUnlocked(handle))
            {
                count++;
            }
        }

        return count;
    }

    public int UnlockedResearchCount()
    {
        int count = 0;
        for (int handle = 0; handle < Content.Research.Count; handle++)
        {
            if (IsResearchUnlocked(handle))
            {
                count++;
            }
        }

        return count;
    }

    public int OpenedPlaceCount()
    {
        int count = 0;
        for (int handle = 0; handle < Content.Places.Count; handle++)
        {
            if (IsPlaceOpened(handle))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>世界里是否已有指定 id 的已建成建筑（工地不算）。</summary>
    private bool HasBuilding(string buildingId)
    {
        if (!Content.Buildings.TryGetHandle(buildingId, out int expected))
        {
            return false;
        }

        IReadOnlyList<EntityId> buildings = World.EntitiesWith<Building>();
        for (int i = 0; i < buildings.Count; i++)
        {
            if (World.Get<Building>(buildings[i]).BuildingHandle == expected)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 执照覆盖：目标 id 没被任何同类别执照列出 → 不设门；被列出 → 任一执照已解锁即可。
    /// </summary>
    private bool LicenseAllows(LicenseKind kind, string targetId)
    {
        bool gated = false;
        for (int handle = 0; handle < Content.Licenses.Count; handle++)
        {
            LicenseDef def = Content.Licenses[handle];
            if (def.Kind != kind || !TargetsContains(def, targetId))
            {
                continue;
            }

            gated = true;
            if (IsLicenseUnlocked(handle))
            {
                return true;
            }
        }

        return !gated;
    }

    private static bool TargetsContains(LicenseDef def, string targetId)
    {
        for (int i = 0; i < def.Targets.Count; i++)
        {
            if (string.Equals(def.Targets[i], targetId, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private bool ResearchAllowsCrop(CropDef def)
    {
        bool directOk = true;
        if (!string.IsNullOrEmpty(def.RequiresResearch))
        {
            directOk = Content.Research.TryGet(def.RequiresResearch, out _, out int required)
                && IsResearchUnlocked(required);
        }

        bool unlockGated = false;
        bool unlockOk = false;
        for (int handle = 0; handle < Content.Research.Count; handle++)
        {
            ResearchDef research = Content.Research[handle];
            if (research.Effect != ResearchEffect.UnlockCrop
                || !string.Equals(research.Target, def.Id, StringComparison.Ordinal))
            {
                continue;
            }

            unlockGated = true;
            if (IsResearchUnlocked(handle))
            {
                unlockOk = true;
            }
        }

        return directOk && (!unlockGated || unlockOk);
    }

    // —— ISkillRules ——

    // 本批只做「买技能 / 刷货架」闭环；技能数值加成尚未接入种植、收获与售价公式。
    public SkillModifiers Modifiers => SkillModifiers.None;

    public bool IsGranted(int skillHandle) => _owner.IsSkillGranted(skillHandle);

    public IReadOnlyList<int> Granted => _owner.GrantedSkillHandles;

    public int ShopSlotCount => Content.SkillShop.SlotCount;

    public int ShopSkillAt(int slot) => _owner.SkillOfferAt(slot).SkillHandle;

    public long ShopPriceAt(int slot) => _owner.SkillOfferAt(slot).Price;

    public bool IsShopSlotSold(int slot) => _owner.SkillOfferAt(slot).Sold;

    public long ShopRefreshCost => Content.SkillShop.RefreshCost;

    public long TicksUntilShopRefresh()
    {
        long until = _owner.ShopStateTyped.NextRefreshTick - Tick;
        return until > 0 ? until : 0;
    }

    // —— IInventoryRules ——

    public int CountUnits(int cropHandle)
    {
        if (!Content.Crops.Contains(cropHandle))
        {
            return 0;
        }

        return _owner.Barn.TryGetValue(Content.Crops[cropHandle].Id, out int units) ? units : 0;
    }

    public int CountUnits(int cropHandle, int quality) => quality == 0 ? CountUnits(cropHandle) : 0;

    public int CountItems(int itemHandle) =>
        Content.Items.Contains(itemHandle) ? _owner.ItemUnitsOf(itemHandle) : 0;

    public long BarnValue()
    {
        long total = 0;
        foreach (KeyValuePair<string, int> pair in _owner.Barn)
        {
            if (Content.Crops.TryGet(pair.Key, out CropDef def, out _))
            {
                total += def.SellPrice * pair.Value;
            }
        }

        return total;
    }

    public int BarnSlotCount()
    {
        int count = 0;
        foreach (int units in _owner.Barn.Values)
        {
            if (units > 0)
            {
                count++;
            }
        }

        return count;
    }
}
