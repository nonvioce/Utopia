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
    private void AdvanceToDaytime(ISimulation sim)
    {
        int hour = sim.Date.Hour;
        if (hour >= 6 && hour < 19)
        {
            return;
        }

        StepToHour(sim, 9);
    }

    /// <summary>
    /// 截图用：按固定优先级挑一栋能放下的建筑进入放置模式，并把半透明虚影停在
    /// 地图中心附近的可落子格。只调 Hud 的按钮入口与 WorldRoot 的预览入口，
    /// 不直接摸世界节点，也不执行任何建造命令。
    /// </summary>
    private void EnterBuildPlacementDemo()
    {
        string[] candidates = { "shop", "granary", "coop", "house_a", "house_b", "workshop", "warehouse", "barn" };
        ISimulation sim = _simHost.Simulation;
        for (int i = 0; i < candidates.Length; i++)
        {
            _hud.PressBuildBuilding(candidates[i]);
            if (!_world.PlacementActive || _world.PlacementHighlightCount <= 0)
            {
                continue;
            }

            int centerX = sim.Content.Map.Width / 2;
            int centerY = sim.Content.Map.Height / 2;
            if (_world.TryGetPlacementHighlightNear(centerX, centerY, out Vector2I cell)
                && sim.Content.Buildings.TryGet(candidates[i], out BuildingDef? definition, out _)
                && definition is not null)
            {
                _world.SetPlacementHover(cell.X, cell.Y);
                var footprintCenter = new Vector2(
                    (cell.X + definition.WidthCells * 0.5f) * WorldRoot.CellSize,
                    (cell.Y + definition.HeightCells * 0.5f) * WorldRoot.CellSize);
                _cameraRig.FocusOn(footprintCenter, 2.4f);
            }

            return;
        }

        GD.PushWarning("[Funfun] build-place 演示没有找到可放建筑");
    }

    /// <summary>截图用：按内容表顺序找第一块当前 Validate 可买的土地，并返回槽位格。</summary>
    private static bool TryFindBuyableLand(
        ISimulation sim,
        out string landId,
        out int x,
        out int y)
    {
        IContentTable<LandParcelDef> lands = sim.Content.LandParcels;
        for (int handle = 0; handle < lands.Count; handle++)
        {
            LandParcelDef definition = lands[handle];
            if (!sim.Validate(new BuyLand(definition.Id)).IsSuccess)
            {
                continue;
            }

            if (definition.PlotIndex < 0 || definition.PlotIndex >= sim.Content.Map.Plots.Count)
            {
                continue;
            }

            PlotSlotDef slot = sim.Content.Map.Plots[definition.PlotIndex];
            landId = definition.Id;
            x = slot.X;
            y = slot.Y;
            return true;
        }

        landId = string.Empty;
        x = 0;
        y = 0;
        return false;
    }

    /// <summary>截图用：按内容表顺序找第一个 Validate 可雇的普通工人（优先占住房的人类）。</summary>
    private static bool TryFindHireableWorker(ISimulation sim, out string workerId)
    {
        IContentTable<WorkerDef> workers = sim.Content.Workers;
        for (int pass = 0; pass < 2; pass++)
        {
            for (int handle = 0; handle < workers.Count; handle++)
            {
                WorkerDef definition = workers[handle];
                if ((pass == 0 && definition.IsRobot) || (pass == 1 && !definition.IsRobot))
                {
                    continue;
                }

                if (sim.Validate(new HireWorker(definition.Id)).IsSuccess)
                {
                    workerId = definition.Id;
                    return true;
                }
            }
        }

        workerId = string.Empty;
        return false;
    }

    /// <summary>截图用：按内容 id 找采集点实体，并返回格中心世界坐标。</summary>
    private static bool TryFindGatheringEntity(
        ISimulation sim,
        string nodeId,
        out int entityValue,
        out Vector2 worldPosition)
    {
        if (sim.Content.GatheringNodes.TryGet(nodeId, out GatheringNodeDef? definition, out int handle)
            && definition is not null
            && sim.World.TryFind<GatherNode>(handle, out EntityId entity))
        {
            entityValue = entity.Value;
            worldPosition = new Vector2(
                (definition.X + 0.5f) * WorldRoot.CellSize,
                (definition.Y + 0.5f) * WorldRoot.CellSize);
            return true;
        }

        entityValue = 0;
        worldPosition = Vector2.Zero;
        return false;
    }

    /// <summary>截图用：按实体 id 顺序找一块空地，返回格中心的世界坐标。</summary>
    private static bool TryFindEmptyPlot(
        ISimulation sim,
        out int plotValue,
        out Vector2 worldPosition)
    {
        foreach (EntityId entity in sim.World.EntitiesWith<Soil, GridPosition>())
        {
            if (sim.World.Has<Crop>(entity))
            {
                continue;
            }

            GridPosition at = sim.World.Get<GridPosition>(entity);
            plotValue = entity.Value;
            worldPosition = new Vector2(
                (at.X + 0.5f) * WorldRoot.CellSize,
                (at.Y + 0.5f) * WorldRoot.CellSize);
            return true;
        }

        plotValue = 0;
        worldPosition = Vector2.Zero;
        return false;
    }

    /// <summary>截图用：找离目标位置最近、且不是 exclude 的另一块空地。</summary>
    private static bool TryFindOtherEmptyPlotNear(
        ISimulation sim,
        int excludePlot,
        Vector2 nearPosition,
        out int plotValue)
    {
        plotValue = 0;
        float best = float.MaxValue;
        foreach (EntityId entity in sim.World.EntitiesWith<Soil, GridPosition>())
        {
            if (entity.Value == excludePlot || sim.World.Has<Crop>(entity))
            {
                continue;
            }

            GridPosition at = sim.World.Get<GridPosition>(entity);
            float dx = (at.X + 0.5f) * WorldRoot.CellSize - nearPosition.X;
            float dy = (at.Y + 0.5f) * WorldRoot.CellSize - nearPosition.Y;
            float distance = dx * dx + dy * dy;
            if (distance < best)
            {
                best = distance;
                plotValue = entity.Value;
            }
        }

        return plotValue != 0;
    }

    /// <summary>截图用：挑第一个「能设计划且能立即播种」的作物，避免截到不可种的计划。</summary>
    private static string FindPlanCrop(ISimulation sim, int plotValue)
    {
        for (int handle = 0; handle < sim.Content.Crops.Count; handle++)
        {
            CropDef definition = sim.Content.Crops[handle];
            if (definition.Plantable
                && sim.Validate(new SetPlotPlan(new EntityId(plotValue), definition.Id, true)).IsSuccess
                && sim.Validate(new PlantCrop(new EntityId(plotValue), definition.Id)).IsSuccess)
            {
                return definition.Id;
            }
        }

        return string.Empty;
    }

    /// <summary>截图用：按实体 id 找第一个在岗工人。</summary>
    private static bool TryFirstWorker(ISimulation sim, out int workerValue)
    {
        int best = 0;
        foreach (EntityId entity in sim.World.EntitiesWith<Worker>())
        {
            if (best == 0 || entity.Value < best)
            {
                best = entity.Value;
            }
        }

        workerValue = best;
        return best != 0;
    }

    /// <summary>截图用：找该工人当前 Validate 可买的第一个装备。</summary>
    private static bool TryFindEquipmentFor(ISimulation sim, int workerValue, out string equipmentId)
    {
        IContentTable<EquipmentDef> equipment = sim.Content.Equipment;
        for (int handle = 0; handle < equipment.Count; handle++)
        {
            EquipmentDef definition = equipment[handle];
            if (sim.Validate(new BuyEquipment(new EntityId(workerValue), definition.Id)).IsSuccess)
            {
                equipmentId = definition.Id;
                return true;
            }
        }

        equipmentId = string.Empty;
        return false;
    }

    /// <summary>按日历推进到目标小时（同小时不推进）。</summary>
    private void StepToHour(ISimulation sim, int targetHour)
    {
        int hour = sim.Date.Hour;
        int delta = ((targetHour - hour + 24) % 24) * sim.Calendar.TicksPerHour;
        if (delta > 0)
        {
            _simHost.StepTicks(delta);
        }
    }

    /// <summary>
    /// 截图用：只推进 tick 到目标季节的指定小时（不写日期/季节字段）。
    /// 月份 → 季节按契约 <see cref="Funfun.Sim.Time.ICalendar.SeasonOfMonth"/> 的
    /// 「month * 4 / months_per_year」口径定位；默认内容一年 12 个月。
    /// </summary>
    private void StepToSeason(ISimulation sim, int targetSeason, int targetHour)
    {
        int monthsPerYear = Mathf.Max(1, sim.Calendar.MonthsPerYear);
        int normalized = ((targetSeason % 4) + 4) % 4;
        int targetMonth = normalized * monthsPerYear / 4;
        long ticksPerMonth = Mathf.Max(1, sim.Calendar.TicksPerMonth);
        long ticksPerYear = Mathf.Max(1, sim.Calendar.TicksPerYear);
        long tick = sim.Tick;
        int currentMonth = (int)((tick % ticksPerYear) / ticksPerMonth);
        int monthsAhead = (targetMonth - currentMonth + monthsPerYear) % monthsPerYear;
        long monthStart = tick - (tick % ticksPerMonth) + monthsAhead * ticksPerMonth;
        int hoursPerDay = Mathf.Max(1, sim.Calendar.HoursPerDay);
        int hour = ((targetHour % hoursPerDay) + hoursPerDay) % hoursPerDay;
        long targetTick = monthStart + hour * sim.Calendar.TicksPerHour;
        if (monthsAhead == 0 && targetTick <= tick)
        {
            return;
        }

        int delta = (int)Math.Clamp(targetTick - tick, 0L, int.MaxValue);
        if (delta > 0)
        {
            _simHost.StepTicks(delta);
        }
    }

    /// <summary>
    /// 截图用：把环境层定到批量推进后的终态——季节过渡直接走完 0.5s，
    /// 湿润度按当前天气对齐（雨天 1 / 晴天 0），不在 30 帧窗口里留半截过渡。
    /// </summary>
    private void SettleEnvironmentForShot()
    {
        _tint.RefreshNow();
        _tint.AdvanceSeasonTransition(WorldTint.SeasonTransitionSeconds + 0.01f);
        _atmosphere.RefreshNow(snapWetness: true);
    }

    /// <summary>截图用：把相机聚焦到地图水池中心（读 MapDef 水面块，不改世界状态）。</summary>
    private void FocusWaterPondForDemo(ISimulation sim)
    {
        Vector2 center = new(5f * WorldRoot.CellSize, 21f * WorldRoot.CellSize);
        IReadOnlyList<MapBlockDef> blocks = sim.Content.Map.Blocks;
        for (int i = 0; i < blocks.Count; i++)
        {
            MapBlockDef block = blocks[i];
            if (block.Kind != MapBlockKind.Water)
            {
                continue;
            }

            center = new Vector2(
                (block.X + block.Width * 0.5f) * WorldRoot.CellSize,
                (block.Y + block.Height * 0.5f) * WorldRoot.CellSize);
            break;
        }

        _cameraRig.FocusOn(center, 2.2f);
    }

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

    /// <summary>
    /// 中文字形 + 竖屏布局自检。任何一项失败都以非 0 退出码结束，让 CI 直接红。
    /// 只检查本项目 HUD/提示实际用到的字符，不做泛化的字体覆盖报告。
    /// </summary>
}
