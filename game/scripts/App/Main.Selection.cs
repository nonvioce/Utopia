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

/// <summary>唯一装配点：创建模拟、绑定各层、连接信号、处理 headless 自测。</summary>
public partial class Main : Node
{

    /// <summary>
    /// 点格：建造模式优先消费，命令只走 SimHost；成功后的世界刷新由事件回调完成，
    /// 失败时重算一次高亮，避免金币不足等原因留下的旧高亮。
    /// </summary>
    private void OnCellPicked(int x, int y)
    {
        if (!_world.PlacementActive)
        {
            return;
        }

        _cameraRig.SkipIntro();
        bool executed = _world.PlacementKind switch
        {
            BuildPlacementKind.Building => _world.PlacementBuildingId.Length > 0
                && _simHost.TryPlaceBuilding(_world.PlacementBuildingId, x, y),
            BuildPlacementKind.Road => _simHost.TryPlaceRoad(x, y),
            BuildPlacementKind.DemolishBuilding => _simHost.TryDemolishBuilding(x, y),
            BuildPlacementKind.RemoveRoad => _simHost.TryRemoveRoad(x, y),
            _ => false,
        };

        if (!executed)
        {
            _world.RefreshPlacement();
        }
    }

    private void OnEntityPicked(int entityId, int kind)
    {
        // 建造模式下的点击已经被 OnCellPicked 消费，不能再穿透成选中建筑/地块。
        if (_world.PlacementActive)
        {
            return;
        }

        _cameraRig.SkipIntro();
        switch ((WorldPickKind)kind)
        {
            case WorldPickKind.Animal:
                _world.SelectAnimal(entityId);
                break;

            case WorldPickKind.Building:
                _world.SelectBuilding(entityId);
                break;

            case WorldPickKind.GatheringNode:
                _world.SelectGatheringNode(entityId);
                break;

            case WorldPickKind.Vehicle:
                _world.SelectVehicle(entityId);
                break;

            case WorldPickKind.Plot:
                _world.SelectPlot(entityId);
                break;

            default:
                // 工人没有面板；点中工人时只清选中，避免穿透到脚下的地块。
                _world.ClearSelection();
                break;
        }
    }

    private void OnPlotSelected(int plotId)
    {
        if (_continuationAction.Length > 0 && plotId != _continuationOriginPlot)
        {
            ClearPlotActionContinuation();
        }

        if (plotId == 0)
        {
            _hud.ClearSelection();
        }
        else
        {
            _hud.ShowPlot(_world.GetPlotInfo(plotId));
            RevealSelection();
        }
    }

    private void OnBuildingSelected(int buildingId)
    {
        ClearPlotActionContinuation();
        if (buildingId == 0)
        {
            _hud.ClearSelection();
        }
        else
        {
            _hud.ShowBuilding(_world.GetBuildingInfo(buildingId));
            RevealSelection();
        }
    }

    private void OnAnimalSelected(int animalId)
    {
        ClearPlotActionContinuation();
        if (animalId == 0)
        {
            _hud.ClearSelection();
        }
        else
        {
            _hud.ShowAnimal(_world.GetAnimalInfo(animalId));
            RevealSelection();
        }
    }

    /// <summary>点中采集点：打开采集面板并让相机把该格带进可视带；不自动采集。</summary>
    private void OnGatheringNodeSelected(int entityId)
    {
        ClearPlotActionContinuation();
        if (entityId == 0)
        {
            _hud.ClearSelection();
            return;
        }

        _hud.OpenGathering();
        RevealSelection();
    }

    /// <summary>点中车辆：打开车库面板并让相机把该格带进可视带；不自动购买/升级。</summary>
    private void OnVehicleSelected(int entityId)
    {
        ClearPlotActionContinuation();
        if (entityId == 0)
        {
            _hud.ClearSelection();
            return;
        }

        _hud.OpenVehicles();
        RevealSelection();
    }

    /// <summary>
    /// 选中物让位：底部信息面板固定停靠，相机只沿 Y 轻推，
    /// 保证建筑/动物/地块完整落在顶栏与面板之间的可视带内。
    /// </summary>
    private void RevealSelection(bool instant = false)
    {
        if (!TryGetSelectedWorldRect(out Rect2 rect))
        {
            return;
        }

        (float top, _) = _hud.GetSafeBand();
        _cameraRig.RevealRect(
            rect,
            top + 8f,
            _hud.GetInfoPanelTop() - 12f,
            instant);
    }

    private bool TryGetSelectedWorldRect(out Rect2 rect)
    {
        float cell = WorldRoot.CellSize;
        if (_world.SelectedGathering != 0
            && _world.TryGetGatheringCell(_world.SelectedGathering, out int gx, out int gy))
        {
            // 树木贴图约两格高，矩形向上多留一格。
            rect = new Rect2(gx * cell, (gy - 1) * cell, cell, cell * 2f);
            return true;
        }

        if (_world.SelectedVehicle != 0
            && _world.TryGetVehicleCell(_world.SelectedVehicle, out int vx, out int vy))
        {
            rect = new Rect2(vx * cell, vy * cell, cell, cell);
            return true;
        }

        if (_world.SelectedBuilding != 0)
        {
            BuildingInfo building = _world.GetBuildingInfo(_world.SelectedBuilding);
            if (!building.IsEmpty)
            {
                rect = new Rect2(
                    building.X * cell,
                    building.Y * cell,
                    building.WidthCells * cell,
                    building.HeightCells * cell);
                return true;
            }
        }

        if (_world.SelectedAnimal != 0)
        {
            AnimalInfo animal = _world.GetAnimalInfo(_world.SelectedAnimal);
            if (!animal.IsEmpty)
            {
                // 动物脚底在格底边，贴图向上约两格，矩形留出头顶空间。
                rect = new Rect2(animal.X * cell, (animal.Y - 1) * cell, cell, cell * 2f);
                return true;
            }
        }

        if (_world.SelectedPlot != 0)
        {
            PlotInfo plot = _world.GetPlotInfo(_world.SelectedPlot);
            if (!plot.IsEmpty)
            {
                rect = new Rect2(plot.X * cell, plot.Y * cell, cell, cell);
                return true;
            }
        }

        rect = default;
        return false;
    }
}
