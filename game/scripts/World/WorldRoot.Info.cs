using System;
using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.World;

/// <summary>信息条数据组装：只读契约组件与 Rules，不重算规则数值。</summary>
public partial class WorldRoot
{
    /// <summary>建筑信息条数据：名称、占地、当前作业进度与可执行配方。</summary>
    public BuildingInfo GetBuildingInfo(int buildingValue)
    {
        if (_sim is null || buildingValue == 0)
        {
            return BuildingInfo.Empty;
        }

        var entity = new EntityId(buildingValue);
        if (!_view.TryGet(entity, out Building building)
            || !_view.TryGet(entity, out GridPosition position)
            || !_sim.Content.Buildings.Contains(building.BuildingHandle))
        {
            return BuildingInfo.Empty;
        }

        BuildingDef definition = _sim.Content.Buildings[building.BuildingHandle];
        bool working = false;
        float progress = 0f;
        int activeRecipe = -1;
        IReadOnlyList<EntityId> jobs = _view.EntitiesWith<FactoryJob, GridPosition>();
        for (int i = 0; i < jobs.Count; i++)
        {
            if (!_view.TryGet(jobs[i], out FactoryJob job)
                || !_view.TryGet(jobs[i], out GridPosition at)
                || job.Done
                || at.X != position.X || at.Y != position.Y)
            {
                continue;
            }

            working = true;
            activeRecipe = job.RecipeHandle;
            long duration = job.EndTick - job.StartTick;
            progress = duration <= 0
                ? 1f
                : Mathf.Clamp((_sim.Tick - job.StartTick) / (float)duration, 0f, 1f);
            break;
        }

        int recipeHandle = -1;
        if (activeRecipe >= 0 && _sim.Content.FactoryRecipes.Contains(activeRecipe))
        {
            recipeHandle = activeRecipe;
        }
        else
        {
            for (int i = 0; i < _sim.Content.FactoryRecipes.Count; i++)
            {
                if (_sim.Content.FactoryRecipes[i].Building == definition.Id)
                {
                    recipeHandle = i;
                    break;
                }
            }
        }

        string recipeId = string.Empty;
        string recipeName = string.Empty;
        string outputName = string.Empty;
        int outputUnits = 0;
        string inputSummary = string.Empty;
        if (recipeHandle >= 0)
        {
            FactoryRecipeDef recipe = _sim.Content.FactoryRecipes[recipeHandle];
            recipeId = recipe.Id;
            recipeName = recipe.Name;
            outputUnits = recipe.OutputUnits;
            outputName = _sim.Content.Crops.TryGet(recipe.OutputCrop, out CropDef? output, out _)
                && output is not null
                ? output.Name
                : recipe.OutputCrop;
            var parts = new List<string>();
            for (int i = 0; i < recipe.Inputs.Count; i++)
            {
                FactoryInputDef input = recipe.Inputs[i];
                string cropName = _sim.Content.Crops.TryGet(input.Crop, out CropDef? crop, out _)
                    && crop is not null
                    ? crop.Name
                    : input.Crop;
                parts.Add(cropName + "×" + input.Units);
            }

            inputSummary = string.Join(" + ", parts);
        }

        return new BuildingInfo(
            buildingValue,
            position.X,
            position.Y,
            definition.WidthCells,
            definition.HeightCells,
            definition.Name,
            working,
            progress,
            recipeId,
            recipeName,
            outputName,
            outputUnits,
            inputSummary);
    }

    /// <summary>动物信息条数据：饥饿状态、产出周期与饲料配置。</summary>
    public AnimalInfo GetAnimalInfo(int animalValue)
    {
        if (_sim is null || animalValue == 0)
        {
            return AnimalInfo.Empty;
        }

        var entity = new EntityId(animalValue);
        if (!_view.TryGet(entity, out Animal animal)
            || !_view.TryGet(entity, out GridPosition position)
            || !_sim.Content.Animals.Contains(animal.AnimalHandle))
        {
            return AnimalInfo.Empty;
        }

        AnimalDef definition = _sim.Content.Animals[animal.AnimalHandle];
        bool needsFeed = !string.IsNullOrEmpty(definition.FeedCrop) && definition.FeedUnits > 0;
        bool hungry = needsFeed && animal.FeedCycles <= 0;
        long remaining = Math.Max(0, animal.NextProduceTick - _sim.Tick);
        float progress = hungry || definition.ProduceTicks <= 0
            ? (hungry ? 0f : 1f)
            : Mathf.Clamp(1f - remaining / (float)definition.ProduceTicks, 0f, 1f);

        string productName = _sim.Content.Crops.TryGet(definition.Product, out CropDef? product, out _)
            && product is not null
            ? product.Name
            : definition.Product;
        string feedName = _sim.Content.Crops.TryGet(definition.FeedCrop, out CropDef? feed, out _)
            && feed is not null
            ? feed.Name
            : definition.FeedCrop;

        return new AnimalInfo(
            animalValue,
            position.X,
            position.Y,
            definition.Id,
            animal.AnimalHandle,
            definition.Name,
            animal.FeedCycles,
            hungry,
            needsFeed,
            _sim.Rules.Production.AnimalCount(animal.AnimalHandle),
            _sim.Rules.Production.HungryAnimalCount(animal.AnimalHandle),
            progress,
            remaining,
            productName,
            definition.YieldUnits,
            feedName,
            definition.FeedUnits);
    }

    public PlotInfo GetPlotInfo(int plotId)
    {
        if (_sim is null || plotId == 0)
        {
            return PlotInfo.Empty;
        }

        var entity = new EntityId(plotId);
        if (!_view.Exists(entity) || !_view.TryGet(entity, out GridPosition position))
        {
            return PlotInfo.Empty;
        }

        bool hasCrop = _view.TryGet(entity, out Crop crop);
        _view.TryGet(entity, out Soil soil);
        string cropName = hasCrop ? _sim.Content.Crops[crop.CropHandle].Name : "空地";
        int stageCount = hasCrop ? _sim.Content.Crops[crop.CropHandle].StageCount : 0;
        int units = hasCrop ? _sim.Rules.Crops.HarvestUnits(entity, crop.CropHandle) : 0;
        long sellValue = hasCrop ? _sim.Rules.Price.SellValue(crop.CropHandle, units) : 0;
        long stageProgress = hasCrop ? crop.StageProgress : 0;
        // 已成熟不再需要生长进度，也不向 Rules 询问本阶段需求量。
        long stageRequirement = hasCrop && !crop.Mature
            ? _sim.Rules.Growth.StageRequirement(crop.CropHandle, crop.Stage)
            : 0;
        // 缺水口径与 PlotView / WorldRoot.PlotSets 一致：浇水窗口到期且未成熟。
        bool waterNeeded = hasCrop && !crop.Mature && crop.WateredUntilTick <= _sim.Tick;

        string planCropId = string.Empty;
        bool planEnabled = false;
        int preferredWorkerId = 0;
        string preferredWorkerName = string.Empty;
        if (_view.TryGet(entity, out PlotPlan plan))
        {
            planEnabled = plan.Enabled;
            if (plan.CropHandle >= 0 && _sim.Content.Crops.Contains(plan.CropHandle))
            {
                planCropId = _sim.Content.Crops[plan.CropHandle].Id;
            }

            if (!plan.PreferredWorker.IsNone)
            {
                preferredWorkerId = plan.PreferredWorker.Value;
                if (_view.TryGet(plan.PreferredWorker, out Worker worker)
                    && _sim.Content.Workers.Contains(worker.WorkerHandle))
                {
                    preferredWorkerName = _sim.Content.Workers[worker.WorkerHandle].Name;
                }
            }
        }

        return new PlotInfo(
            plotId,
            position.X,
            position.Y,
            hasCrop,
            cropName,
            crop.Stage,
            stageCount,
            crop.Mature,
            crop.Water,
            soil.Fallowed,
            units,
            sellValue,
            planCropId,
            planEnabled,
            preferredWorkerId,
            preferredWorkerName,
            stageProgress,
            stageRequirement,
            waterNeeded);
    }

    public int MaturePlotCount()
    {
        if (_sim is null)
        {
            return 0;
        }

        int count = 0;
        foreach (int plotId in _cellToPlot.Values)
        {
            if (_view.TryGet(new EntityId(plotId), out Crop crop) && crop.Mature)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>成熟地块 id 快照；批量收获逐块走 SimHost 的 Validate / 命令，不在这里结算。</summary>
    public List<int> MaturePlotIds()
    {
        var plots = new List<int>();
        if (_sim is null)
        {
            return plots;
        }

        foreach (int plotId in _cellToPlot.Values)
        {
            if (_view.TryGet(new EntityId(plotId), out Crop crop) && crop.Mature)
            {
                plots.Add(plotId);
            }
        }

        return plots;
    }

    /// <summary>
    /// 饥饿动物模板句柄（去重、升序）：只收需要喂食且 FeedCycles == 0 的模板。
    /// FeedCycles == -1 表示不需要喂食，必须排除；与信息面板的 hungry 口径一致。
    /// </summary>
    public IReadOnlyList<int> HungryAnimalTypes()
    {
        CollectHungryAnimals(out List<int> types);
        return types;
    }

    /// <summary>饥饿动物头数；与 <see cref="HungryAnimalTypes"/> 共用一次遍历口径。</summary>
    public int HungryAnimalCount()
    {
        return CollectHungryAnimals(out _);
    }

    /// <summary>
    /// 一次遍历同时得到饥饿头数与去重升序模板句柄；供顶栏徽标复用，避免重复查 ECS。
    /// </summary>
    public int CollectHungryAnimals(out List<int> types)
    {
        types = new List<int>();
        if (_sim is null)
        {
            return 0;
        }

        int heads = 0;
        var seen = new HashSet<int>();
        IReadOnlyList<EntityId> animals = _view.EntitiesWith<Animal, GridPosition>();
        for (int i = 0; i < animals.Count; i++)
        {
            if (!_view.TryGet(animals[i], out Animal animal))
            {
                continue;
            }

            int handle = animal.AnimalHandle;
            if (handle < 0 || !_sim.Content.Animals.Contains(handle))
            {
                continue;
            }

            AnimalDef definition = _sim.Content.Animals[handle];
            bool needsFeed = !string.IsNullOrEmpty(definition.FeedCrop) && definition.FeedUnits > 0;
            if (!needsFeed || animal.FeedCycles != 0)
            {
                continue;
            }

            heads++;
            if (seen.Add(handle))
            {
                types.Add(handle);
            }
        }

        types.Sort();
        return heads;
    }
}
