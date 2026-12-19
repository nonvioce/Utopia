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

    /// <summary>仓库面板发起的卖货：执行成功后立刻刷新库存与估值，不等下一次 Ticked 对账。</summary>
    private void OnSellRequested(string cropId, int units)
    {
        if (_simHost.TrySell(cropId, units))
        {
            _hud.RefreshWarehouse();
        }
    }

    /// <summary>
    /// 一键收获：逐块走 SimHost.CanHarvest + HarvestPlot 命令；单块失败不中断，
    /// 全批只补一条红色失败提示与一条汇总飘字，金币/库存都由模拟层结算。
    /// </summary>
    private void OnHarvestAllRequested()
    {
        if (!_simHost.IsBound)
        {
            return;
        }

        ISimulation sim = _simHost.Simulation;
        List<int> plots = _world.MaturePlotIds();
        if (plots.Count == 0)
        {
            _hud.RefreshHarvestBadge();
            return;
        }

        int stockBefore = TotalStock(sim);
        int harvested = 0;
        bool hasFailure = false;
        CommandError firstError = CommandError.None;

        // 逐块命令会翻译每条 CropHarvested 飘字；批量期间先静音，结束只报汇总。
        _hud.BeginNoticeBatch();
        try
        {
            for (int i = 0; i < plots.Count; i++)
            {
                int plot = plots[i];
                if (!_simHost.CanHarvest(plot))
                {
                    if (!hasFailure)
                    {
                        firstError = _simHost.ValidateHarvest(plot).Error;
                        hasFailure = true;
                    }

                    continue;
                }

                if (_simHost.TryHarvest(plot))
                {
                    harvested++;
                }
                else if (!hasFailure)
                {
                    firstError = _simHost.ValidateHarvest(plot).Error;
                    hasFailure = true;
                }
            }
        }
        finally
        {
            _hud.EndNoticeBatch();
        }

        int gained = TotalStock(sim) - stockBefore;
        if (hasFailure)
        {
            _hud.ShowNotice(
                CommandErrorText.Describe(CommandResult.Fail(firstError)),
                ToastKind.Failure);
        }

        _hud.ShowNotice(
            "收获 " + harvested + " 块 · +" + gained + " 作物",
            ToastKind.Success);
        _hud.RefreshHarvestBadge();
    }

    /// <summary>
    /// 一键喂食：逐模板走 SimHost.CanFeedAnimals + FeedAnimals；单模板失败不中断，
    /// 全批只补一条红色失败提示与一条汇总飘字，饲料/金币都由模拟层结算。
    /// </summary>
    private void OnFeedAllRequested()
    {
        if (!_simHost.IsBound)
        {
            return;
        }

        ISimulation sim = _simHost.Simulation;
        IReadOnlyList<int> types = _world.HungryAnimalTypes();
        if (types.Count == 0)
        {
            _hud.RefreshFeedBadge();
            return;
        }

        int fedTemplates = 0;
        int fedHeads = 0;
        bool hasFailure = false;
        CommandError firstError = CommandError.None;

        // 每个模板成功喂食都会发一条 AnimalsFed；批量期间先静音逐条飘字，只在结束汇总。
        SimHost.AnimalsFedEventHandler onFed = (animalHandle, animals, feedUnits) =>
        {
            fedHeads += animals;
        };

        _hud.BeginNoticeBatch();
        _simHost.AnimalsFed += onFed;
        try
        {
            for (int i = 0; i < types.Count; i++)
            {
                int handle = types[i];
                if (!sim.Content.Animals.Contains(handle))
                {
                    continue;
                }

                string animalId = sim.Content.Animals[handle].Id;
                if (!_simHost.CanFeedAnimals(animalId))
                {
                    if (!hasFailure)
                    {
                        firstError = _simHost.ValidateFeedAnimals(animalId).Error;
                        hasFailure = true;
                    }

                    continue;
                }

                if (_simHost.TryFeedAnimals(animalId))
                {
                    fedTemplates++;
                }
                else if (!hasFailure)
                {
                    firstError = _simHost.ValidateFeedAnimals(animalId).Error;
                    hasFailure = true;
                }
            }
        }
        finally
        {
            _simHost.AnimalsFed -= onFed;
            _hud.EndNoticeBatch();
        }

        if (hasFailure)
        {
            _hud.ShowNotice(
                CommandErrorText.Describe(CommandResult.Fail(firstError)),
                ToastKind.Failure);
        }

        _hud.ShowNotice(
            "喂了 " + fedTemplates + " 种 · " + fedHeads + " 头",
            ToastKind.Success);
        _hud.RefreshFeedBadge();
    }

    private void OnActionRequested(string action)
    {
        int plot = _world.SelectedPlot;
        switch (action)
        {
            case "plant":
            case "water":
            case "harvest":
                OnPlotActionRequested(action);
                break;

            case "sell":
                _simHost.TrySell(_hud.CurrentCropId, 1);
                break;

            case "factory":
            {
                int building = _world.SelectedBuilding;
                if (building != 0)
                {
                    BuildingInfo info = _world.GetBuildingInfo(building);
                    if (info.HasRecipe && _simHost.TryStartFactoryJob(info.RecipeId))
                    {
                        _hud.ShowBuilding(_world.GetBuildingInfo(building));
                    }
                }

                break;
            }

            case "feed":
            {
                int animal = _world.SelectedAnimal;
                if (animal != 0)
                {
                    AnimalInfo info = _world.GetAnimalInfo(animal);
                    if (_simHost.TryFeedAnimals(info.AnimalId))
                    {
                        _hud.ShowAnimal(_world.GetAnimalInfo(animal));
                    }
                }

                break;
            }

            case "deselect":
                _world.ClearSelection();
                break;
        }
    }

    /// <summary>复耕/撂荒：执行后立即刷新地块节点与信息面板，不等下一次 20-tick 对账。</summary>
    private void OnTillPlotRequested()
    {
        int plot = _world.SelectedPlot;
        if (plot != 0 && _simHost.TryTillPlot(plot))
        {
            _world.RefreshPlot(plot);
            _hud.ShowPlot(_world.GetPlotInfo(plot));
        }
    }

    private void OnFallowPlotRequested()
    {
        int plot = _world.SelectedPlot;
        if (plot != 0 && _simHost.TryFallowPlot(plot))
        {
            _world.RefreshPlot(plot);
            _hud.ShowPlot(_world.GetPlotInfo(plot));
        }
    }

    /// <summary>种植计划/指定工人没有对应事件，成功后就地重读契约组件刷新下拉选中项。</summary>
    private void OnSetPlotPlanRequested(string cropId, bool enabled)
    {
        int plot = _world.SelectedPlot;
        if (plot != 0 && _simHost.TrySetPlotPlan(plot, cropId, enabled))
        {
            _world.RefreshPlot(plot);
            _hud.ShowPlot(_world.GetPlotInfo(plot));
        }
    }

    private void OnSetPreferredWorkerRequested(int workerId)
    {
        int plot = _world.SelectedPlot;
        if (plot != 0 && _simHost.TrySetPreferredWorker(plot, workerId))
        {
            _world.RefreshPlot(plot);
            _hud.ShowPlot(_world.GetPlotInfo(plot));
        }
    }
}
