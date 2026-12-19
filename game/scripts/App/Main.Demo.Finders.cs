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

    private static bool TryFindBuilding(
        ISimulation sim,
        string buildingId,
        out int buildingValue,
        out Vector2 worldPosition)
    {
        buildingValue = 0;
        worldPosition = Vector2.Zero;
        if (!sim.Content.Buildings.TryGetHandle(buildingId, out int handle))
        {
            return false;
        }

        foreach (EntityId entity in sim.World.EntitiesWith<Building, GridPosition>())
        {
            Building building = sim.World.Get<Building>(entity);
            if (building.BuildingHandle != handle)
            {
                continue;
            }

            BuildingDef definition = sim.Content.Buildings[handle];
            GridPosition grid = sim.World.Get<GridPosition>(entity);
            buildingValue = entity.Value;
            worldPosition = new Vector2(
                (grid.X + definition.WidthCells * 0.5f) * WorldRoot.CellSize,
                (grid.Y + definition.HeightCells * 0.5f) * WorldRoot.CellSize);
            return true;
        }

        return false;
    }

    private static bool TryFindAnimal(
        ISimulation sim,
        string animalId,
        out int animalValue,
        out Vector2 worldPosition)
    {
        animalValue = 0;
        worldPosition = Vector2.Zero;
        if (!sim.Content.Animals.TryGetHandle(animalId, out int handle))
        {
            return false;
        }

        foreach (EntityId entity in sim.World.EntitiesWith<Animal, GridPosition>())
        {
            Animal animal = sim.World.Get<Animal>(entity);
            if (animal.AnimalHandle != handle)
            {
                continue;
            }

            GridPosition grid = sim.World.Get<GridPosition>(entity);
            animalValue = entity.Value;
            worldPosition = new Vector2(
                (grid.X + 0.5f) * WorldRoot.CellSize,
                (grid.Y + 1f) * WorldRoot.CellSize);
            return true;
        }

        return false;
    }

    private static bool TryFindCropPlot(
        ISimulation sim,
        bool matureOnly,
        out int plotId,
        out Vector2 worldPosition)
    {
        plotId = 0;
        worldPosition = Vector2.Zero;
        foreach (EntityId entity in sim.World.EntitiesWith<Soil, GridPosition>())
        {
            if (!sim.World.TryGet(entity, out Crop crop) || (matureOnly && !crop.Mature))
            {
                continue;
            }

            GridPosition grid = sim.World.Get<GridPosition>(entity);
            plotId = entity.Value;
            worldPosition = new Vector2(
                (grid.X + 0.5f) * WorldRoot.CellSize,
                (grid.Y + 0.5f) * WorldRoot.CellSize);
            return true;
        }

        return false;
    }

    /// <summary>
    /// 截图用：找一块成熟、且作物能在图鉴里登记（<c>Kind == "crop"</c>）的地块。
    /// 产物类作物（egg 等）的图鉴 Kind 是 product，收获不会登记，必须排除。
    /// </summary>
    private static bool TryFindMatureBibleCropPlot(
        ISimulation sim,
        string excludeCropId,
        out int plotValue,
        out string cropId)
    {
        plotValue = 0;
        cropId = string.Empty;
        foreach (EntityId entity in sim.World.EntitiesWith<Soil, GridPosition>())
        {
            if (!sim.World.TryGet(entity, out Crop crop)
                || !crop.Mature
                || !sim.Content.Crops.Contains(crop.CropHandle))
            {
                continue;
            }

            string id = sim.Content.Crops[crop.CropHandle].Id;
            if (id.Length == 0 || id == excludeCropId || !HasCropBibleEntry(sim, id))
            {
                continue;
            }

            plotValue = entity.Value;
            cropId = id;
            return true;
        }

        return false;
    }

    private static bool HasCropBibleEntry(ISimulation sim, string cropId)
    {
        for (int handle = 0; handle < sim.Content.Bibles.Count; handle++)
        {
            BibleDef definition = sim.Content.Bibles[handle];
            if (definition.Kind == "crop" && definition.Target == cropId)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 截图用：用契约命令登记一条与已收获作物不同的 crop 图鉴，制造第二次「新图鉴」事件。
    /// 只调 <c>sim.Execute</c>；事件由调用方随后的 <c>StepTicks(0)</c> 排空。
    /// </summary>
    private static bool TryRegisterAnotherCropBible(
        ISimulation sim,
        string excludeCropId,
        out string registeredCropId)
    {
        for (int handle = 0; handle < sim.Content.Bibles.Count; handle++)
        {
            BibleDef definition = sim.Content.Bibles[handle];
            if (definition.Kind == "crop" && definition.Target != excludeCropId)
            {
                registeredCropId = definition.Target;
                return sim.Execute(new DiscoverBibleEntry(definition.Id)).IsSuccess;
            }
        }

        registeredCropId = string.Empty;
        return false;
    }

    /// <summary>返回第一个已发现图鉴的句柄；没有已发现条目时返回 -1。</summary>
    private static int FindDiscoveredBibleHandle(ISimulation sim)
    {
        for (int handle = 0; handle < sim.Content.Bibles.Count; handle++)
        {
            if (sim.World.TryFind<BibleEntry>(handle, out EntityId entity)
                && sim.World.Get<BibleEntry>(entity).Discovered)
            {
                return handle;
            }
        }

        return -1;
    }
}
