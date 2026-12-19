using System.Collections.Generic;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Assets;
using Funfun.Game.Sim;
using Funfun.Game.World;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// HUD：顶部金币/日期/天气/季节，底部操作/仓库/种子三块可切换面板。
/// 只显示与转发意图；数值取 Rules，可用性取 Validate。
/// </summary>
public partial class Hud : Control
{

    public void Bind(SimHost host, WorldRoot world)
    {
        _host = host;
        _world = world;

        _cropIds.Clear();
        IContentTable<CropDef> crops = host.Simulation.Content.Crops;
        for (int i = 0; i < crops.Count; i++)
        {
            if (crops[i].Plantable)
            {
                _cropIds.Add(crops[i].Id);
            }
        }

        if (_cropIds.Count > 0)
        {
            _currentCropId = _cropIds[0];
        }

        _infoPanel.Bind(host, world);
        _shopPanel.Bind(host);
        _requestPanel.Bind(host);
        _skillShopPanel.Bind(host);
        _biblePanel.Bind(host);
        _logPanel.Bind(host);
        // 新开档 / 读档后未读从 0 起算，不做跨档未读。
        MarkLogsSeen();
        _warehouse.Bind(host);
        _warehouse.Refresh();
        _weatherPanel.Bind(host);
        BindItems(host);
        BindBuild(host);
        BindWorkers(host);
        BindGather(host);
        BindVehicles(host);
        BindGrowth(host);
        BindTown(host);
        BindTours(host);
        BindContests(host);
        BindStory(host);
        SetItemTarget(_selectedPlot);
        RefreshItems();
        BuildSeedGrid();
        UpdateSeedButton();
        SetSpeed(host.Simulation.Speed);
        SetPaused(host.Simulation.IsPaused);
        SetDate(
            host.Simulation.Date.Year,
            host.Simulation.Date.Month,
            host.Simulation.Date.WeekOfMonth,
            host.Simulation.Date.Hour,
            host.Simulation.Date.Minute);
        UpdateButtons();
        ApplyBottomLayout();
        ScheduleTabIndicator(animate: false);
        RefreshOrder();
        RefreshHarvestBadge();
        RefreshFeedBadge();
        RefreshWaterBadge();
        RefreshOpportunities();
    }
}
