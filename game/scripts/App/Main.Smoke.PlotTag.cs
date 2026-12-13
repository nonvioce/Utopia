using System;
using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.World;
using Godot;

namespace Funfun.Game.App;

public partial class Main
{
    private const float PlotTagGap = 12f;

    /// <summary>
    /// 第 48 批 smoke：选中地块的世界层标签 + 四角框状态着色。
    /// 空地/生长中/成熟三种文案与颜色、标签投影位置、取消选中隐藏、
    /// 建筑/动物选中不出现地块标签。文案与颜色全部来自 PlotInfo/PlotView，不推算规则。
    /// </summary>
    private bool RunPlotTagSmoke(out string detail)
    {
        ISimulation live = _simHost.Simulation;

        // 1) 空地：标签可见、文案「可播种」、四角框草绿。
        int emptyPlot = FindCentralFallowFreePlot(live);
        bool emptyOk = false;
        string emptyText = string.Empty;
        Color emptyCorner = Colors.Transparent;
        if (emptyPlot != 0)
        {
            _world.SelectPlot(emptyPlot);
            emptyText = _hud.PlotTagText;
            emptyCorner = _world.PlotCornerColor(emptyPlot);
            emptyOk = _hud.PlotTagVisible
                && emptyText == "可播种"
                && SameColor(emptyCorner, PlotView.CornerEmpty);
        }

        // 2) 种下作物并推进一阶段：文案含作物名与「阶段 2/」，四角框暖白。
        int growPlot = TryPlantCentralPlot(live, out string cropName);
        bool growOk = false;
        string growText = string.Empty;
        Color growCorner = Colors.Transparent;
        int growStage = -1;
        if (growPlot != 0)
        {
            _world.RefreshPlot(growPlot);
            _world.SelectPlot(growPlot);
            _simHost.StepTicks(160);
            _hud.RefreshPlotTagFromWorld();
            PlotInfo growing = _world.GetPlotInfo(growPlot);
            growText = _hud.PlotTagText;
            growCorner = _world.PlotCornerColor(growPlot);
            growStage = growing.Stage;
            growOk = _hud.PlotTagVisible
                && growing.HasCrop
                && !growing.Mature
                && growing.Stage == 1
                && growText.Contains(cropName, StringComparison.Ordinal)
                && growText.Contains("阶段 " + (growing.Stage + 1) + "/", StringComparison.Ordinal)
                && SameColor(growCorner, PlotView.CornerGrowing);
        }

        // 3) 推进到成熟：文案含「可收获」、四角框金色；标签在地块矩形正上方 12px 居中。
        bool matureOk = false;
        string matureText = string.Empty;
        Color matureCorner = Colors.Transparent;
        bool aboveOk = false;
        float gap = -1f;
        float centerDx = -1f;
        if (growPlot != 0)
        {
            _simHost.StepTicks(600);
            _hud.RefreshPlotTagFromWorld();
            PlotInfo matured = _world.GetPlotInfo(growPlot);
            matureText = _hud.PlotTagText;
            matureCorner = _world.PlotCornerColor(growPlot);
            bool textOk = _hud.PlotTagVisible
                && matured.Mature
                && matureText.Contains("可收获", StringComparison.Ordinal)
                && SameColor(matureCorner, PlotView.CornerMature);

            Transform2D canvas = GetViewport().GetCanvasTransform();
            Vector2 center = canvas * new Vector2(
                (matured.X + 0.5f) * WorldRoot.CellSize,
                (matured.Y + 0.5f) * WorldRoot.CellSize);
            float halfCell = WorldRoot.CellSize * Mathf.Abs(canvas.Scale.Y) * 0.5f;
            Rect2 tagRect = _hud.PlotTagRect;
            float plotTop = center.Y - halfCell;
            gap = plotTop - tagRect.End.Y;
            centerDx = tagRect.Position.X + tagRect.Size.X * 0.5f - center.X;
            aboveOk = tagRect.Size.X > 0f
                && tagRect.Size.Y > 0f
                && Mathf.Abs(gap - PlotTagGap) <= 1.5f
                && Mathf.Abs(centerDx) <= 2f;
            matureOk = textOk && aboveOk;
        }

        // 4) 取消选中：标签立即隐藏。
        bool clearOk = false;
        if (growPlot != 0)
        {
            _world.ClearSelection();
            clearOk = !_hud.PlotTagVisible;
        }

        // 5) 建筑/动物/采集点/车辆选中路径不出现地块标签（防回归）。
        bool buildingOk = false;
        bool animalOk = false;
        bool gatheringOk = false;
        bool vehicleOk = false;
        int buildingId = 0;
        int animalId = 0;
        int gatheringId = 0;
        int vehicleId = 0;
        if (emptyPlot != 0)
        {
            _world.SelectPlot(emptyPlot);
            foreach (EntityId entity in live.World.EntitiesWith<Building, GridPosition>())
            {
                buildingId = entity.Value;
                break;
            }

            if (buildingId != 0)
            {
                _world.SelectBuilding(buildingId);
                buildingOk = _hud.BuildingPanelOpen && !_hud.PlotTagVisible;
            }

            _world.SelectPlot(emptyPlot);
            foreach (EntityId entity in live.World.EntitiesWith<Animal, GridPosition>())
            {
                animalId = entity.Value;
                break;
            }

            if (animalId != 0)
            {
                _world.SelectAnimal(animalId);
                animalOk = _hud.AnimalPanelOpen && !_hud.PlotTagVisible;
            }

            _world.SelectPlot(emptyPlot);
            foreach (EntityId entity in live.World.EntitiesWith<GatherNode>())
            {
                gatheringId = entity.Value;
                break;
            }

            if (gatheringId != 0)
            {
                _world.SelectGatheringNode(gatheringId);
                gatheringOk = _hud.GatherPanelOpen && !_hud.PlotTagVisible;
            }

            _world.SelectPlot(emptyPlot);
            foreach (EntityId entity in live.World.EntitiesWith<Vehicle>())
            {
                vehicleId = entity.Value;
                break;
            }

            if (vehicleId != 0)
            {
                _world.SelectVehicle(vehicleId);
                vehicleOk = _hud.VehiclePanelOpen && !_hud.PlotTagVisible;
            }
        }

        _world.ClearSelection();

        bool ok = emptyOk && growOk && matureOk && clearOk
            && buildingOk && animalOk && gatheringOk && vehicleOk;
        detail = "plotTag: empty=" + emptyPlot + " text=[" + emptyText + "]"
            + " corner=" + ColorText(emptyCorner) + " emptyOk=" + emptyOk
            + " grow=" + growPlot + " crop=" + cropName + " stage=" + growStage
            + " text=[" + growText + "]"
            + " corner=" + ColorText(growCorner) + " growOk=" + growOk
            + " matureText=[" + matureText + "]"
            + " corner=" + ColorText(matureCorner)
            + " gap=" + gap.ToString("0.0") + " centerDx=" + centerDx.ToString("0.0")
            + " aboveOk=" + aboveOk + " matureOk=" + matureOk
            + " clearOk=" + clearOk
            + " building=" + buildingId + " buildingOk=" + buildingOk
            + " animal=" + animalId + " animalOk=" + animalOk
            + " gathering=" + gatheringId + " gatheringOk=" + gatheringOk
            + " vehicle=" + vehicleId + " vehicleOk=" + vehicleOk
            + " allOk=" + ok + "\n";
        return ok;
    }

    /// <summary>挑离地图中心最近、未撂荒的空地；四角框口径固定为草绿。</summary>
    private static int FindCentralFallowFreePlot(ISimulation sim)
    {
        float cx = sim.Content.Map.Width * 0.5f;
        float cy = sim.Content.Map.Height * 0.5f;
        int best = 0;
        float bestDistance = float.MaxValue;
        foreach (EntityId entity in sim.World.EntitiesWith<Soil, GridPosition>())
        {
            if (sim.World.Has<Crop>(entity)
                || !sim.World.TryGet(entity, out Soil soil)
                || soil.Fallowed)
            {
                continue;
            }

            GridPosition at = sim.World.Get<GridPosition>(entity);
            float dx = at.X + 0.5f - cx;
            float dy = at.Y + 0.5f - cy;
            float distance = dx * dx + dy * dy;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = entity.Value;
            }
        }

        return best;
    }

    /// <summary>从中心向外试种空地块；只走契约 Validate/Execute，作物名取内容表。</summary>
    private static int TryPlantCentralPlot(ISimulation sim, out string cropName)
    {
        cropName = string.Empty;
        float cx = sim.Content.Map.Width * 0.5f;
        float cy = sim.Content.Map.Height * 0.5f;
        var candidates = new List<(float Distance, EntityId Entity)>();
        foreach (EntityId entity in sim.World.EntitiesWith<Soil, GridPosition>())
        {
            if (sim.World.Has<Crop>(entity))
            {
                continue;
            }

            GridPosition at = sim.World.Get<GridPosition>(entity);
            float dx = at.X + 0.5f - cx;
            float dy = at.Y + 0.5f - cy;
            candidates.Add((dx * dx + dy * dy, entity));
        }

        candidates.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        for (int c = 0; c < candidates.Count; c++)
        {
            for (int i = 0; i < sim.Content.Crops.Count; i++)
            {
                CropDef definition = sim.Content.Crops[i];
                if (!definition.Plantable)
                {
                    continue;
                }

                var plant = new PlantCrop(candidates[c].Entity, definition.Id);
                if (!sim.Validate(plant).IsSuccess)
                {
                    continue;
                }

                if (sim.Execute(plant).IsSuccess)
                {
                    sim.DrainEvents();
                    cropName = definition.Name;
                    return candidates[c].Entity.Value;
                }
            }
        }

        return 0;
    }

    private static bool SameColor(Color left, Color right)
    {
        return Mathf.IsEqualApprox(left.R, right.R)
            && Mathf.IsEqualApprox(left.G, right.G)
            && Mathf.IsEqualApprox(left.B, right.B)
            && Mathf.IsEqualApprox(left.A, right.A);
    }

    private static string ColorText(Color color)
    {
        return color.R.ToString("0.00") + "/"
            + color.G.ToString("0.00") + "/"
            + color.B.ToString("0.00");
    }
}
