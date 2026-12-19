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

    public void ShowPlot(PlotInfo info)
    {
        CancelBuildMode();
        CloseItems();
        _shopPanel.ClosePanel();
        _requestPanel.ClosePanel();
        _skillShopPanel.ClosePanel();
        CloseBible();
        _logPanel.ClosePanel();
        _workerPanel.ClosePanel();
        CloseGrowthDetail();
        CloseItemDetail();
        _growthPanel.ClosePanel();
        _townPanel.ClosePanel();
        _tourPanel.ClosePanel();
        _contestPanel.ClosePanel();
        _selectedPlot = info.IsEmpty ? 0 : info.PlotValue;
        _itemPanel.SetTargetPlot(_selectedPlot);
        _infoPanel.ShowPlot(info);
        ShowPlotTag(info);
        ApplyBottomLayout();
        UpdateButtons();
    }

    /// <summary>建筑信息条：委托给 InfoPanel，Hud 只负责底栏地块按钮状态。</summary>
    public void ShowBuilding(BuildingInfo info)
    {
        CancelBuildMode();
        CloseItems();
        _shopPanel.ClosePanel();
        _requestPanel.ClosePanel();
        _skillShopPanel.ClosePanel();
        CloseBible();
        _logPanel.ClosePanel();
        _workerPanel.ClosePanel();
        CloseGrowthDetail();
        CloseItemDetail();
        _growthPanel.ClosePanel();
        _townPanel.ClosePanel();
        _tourPanel.ClosePanel();
        _contestPanel.ClosePanel();
        _selectedPlot = 0;
        _itemPanel.SetTargetPlot(0);
        _infoPanel.ShowBuilding(info);
        HidePlotTag();
        ApplyBottomLayout();
        UpdateButtons();
    }

    /// <summary>动物信息条：委托给 InfoPanel，Hud 只负责底栏地块按钮状态。</summary>
    public void ShowAnimal(AnimalInfo info)
    {
        CancelBuildMode();
        CloseItems();
        _shopPanel.ClosePanel();
        _requestPanel.ClosePanel();
        _skillShopPanel.ClosePanel();
        CloseBible();
        _logPanel.ClosePanel();
        _workerPanel.ClosePanel();
        CloseGrowthDetail();
        CloseItemDetail();
        _growthPanel.ClosePanel();
        _townPanel.ClosePanel();
        _tourPanel.ClosePanel();
        _contestPanel.ClosePanel();
        _selectedPlot = 0;
        _itemPanel.SetTargetPlot(0);
        _infoPanel.ShowAnimal(info);
        HidePlotTag();
        ApplyBottomLayout();
        UpdateButtons();
    }

    public void ClearSelection()
    {
        CancelBuildMode();
        _selectedPlot = 0;
        _itemPanel.SetTargetPlot(0);
        _infoPanel.Clear();
        HidePlotTag();
        ApplyBottomLayout();
        UpdateButtons();
    }

    /// <summary>smoke/演示用：走与点击按钮完全相同的信号链路。</summary>
    public void PressInfoAction() => _infoPanel.PressAction();

    public void ShowNotice(string text) => ShowNotice(text, ToastKind.Info);

    /// <summary>按语义色入队飘字；批量操作用 Failure 只报一条，不刷屏。</summary>
    public void ShowNotice(string text, ToastKind kind)
    {
        if (_noticeMuted || string.IsNullOrEmpty(text))
        {
            return;
        }

        _noticeTotal++;
        if (_noticeTimer > 0f)
        {
            if (_notices.Count >= MaxNoticeQueue)
            {
                _notices.Dequeue();
            }

            _notices.Enqueue((text, kind));
            return;
        }

        ShowNoticeNow(text, kind);
    }

    /// <summary>批量命令期间屏蔽逐条飘字，结束后只由调用方补汇总与失败提示。</summary>
    public void BeginNoticeBatch() => _noticeMuted = true;

    public void EndNoticeBatch() => _noticeMuted = false;

    public void OnTicked(long tick)
    {
        if (tick % 10 != 0)
        {
            return;
        }

        if (SoakDebugMask == -1)
        {
            return;
        }

        if ((SoakDebugMask & 1) == 0) UpdateButtons();
        // 订单条每 10 tick 对账一次：跨天后的剩余天数与过期状态要跟着走。
        if ((SoakDebugMask & 2) == 0) RefreshOrder();
        if ((SoakDebugMask & 4) == 0) RefreshHarvestBadge();
        if ((SoakDebugMask & 8) == 0) RefreshFeedBadge();
        if ((SoakDebugMask & 16) == 0) RefreshWaterBadge();
        if ((SoakDebugMask & 32) == 0) RefreshOpportunities();
        if ((SoakDebugMask & 64) == 0) RefreshSeedGridIfNeeded();
        if ((SoakDebugMask & 128) == 0) _infoPanel.OnTicked();
        if ((SoakDebugMask & 256) == 0) ApplyBottomLayout();
        if ((SoakDebugMask & 512) == 0) RefreshPlotTagFromWorld();

        if (_shopPanel.Visible)
        {
            _shopPanel.Refresh();
        }

        if (_requestPanel.Visible)
        {
            _requestPanel.Refresh();
        }

        if (_skillShopPanel.Visible)
        {
            _skillShopPanel.Refresh();
        }

        if (_biblePanel.Visible)
        {
            _biblePanel.Refresh();
        }

        if (_logPanel.Visible && tick % 20 == 0)
        {
            RefreshLog();
        }

        // 面板开着也要更新：命令推进产生的新记录不能漏算（开面板那一刻已清零）。
        if (tick % 20 == 0 && (SoakDebugMask & 1024) == 0)
        {
            RefreshLogBadge();
        }

        if (_mode == BottomMode.Warehouse && tick % 20 == 0)
        {
            RefreshWarehouse();
        }

        if (_mode == BottomMode.Items && tick % 20 == 0)
        {
            RefreshItems();
        }

        if (_mode == BottomMode.Build && tick % 20 == 0)
        {
            RefreshBuild();
        }

        if (_workerPanel.Visible && tick % 20 == 0)
        {
            RefreshWorkers();
        }

        if (_gatherPanel.Visible && tick % 20 == 0)
        {
            RefreshGathering();
        }

        if (_vehiclePanel.Visible && tick % 20 == 0)
        {
            RefreshVehicles();
        }

        if (_tourPanel.Visible && tick % 20 == 0)
        {
            RefreshTours();
        }

        if (_contestPanel.Visible && tick % 20 == 0)
        {
            RefreshContests();
        }

        if (_storyPanel.IsOpen && tick % 20 == 0)
        {
            RefreshStory();
        }
    }
}
