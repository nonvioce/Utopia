using System.Collections.Generic;
using Funfun.Game.Assets;
using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 建造面板：分类（房屋 / 道路 / 装饰 / 全部）+ 建筑列表 + 危险操作（拆除 / 拆路）。
/// 只读内容表并调 SimHost 的 Validate 包决定按钮可用性；进入放置模式只发信号，
/// 真正的命令由 Main 在点格时转发。
/// </summary>
public partial class BuildPanel : VBoxContainer
{

    /// <summary>只有模式未结束时才发取消信号，避免 tab 切换重复触发。</summary>
    public void Cancel()
    {
        DisarmDanger();
        if (_mode == Mode.None)
        {
            return;
        }

        _mode = Mode.None;
        _buildingId = string.Empty;
        SetCompact(false);
        UpdateModeLabel();
        EmitSignal(SignalName.CancelRequested);
    }

    public void PressBuilding(string buildingId)
    {
        DisarmDanger();
        if (_mode == Mode.Building && _buildingId == buildingId)
        {
            return;
        }

        _mode = Mode.Building;
        _buildingId = buildingId;
        SetCompact(true);
        UpdateModeLabel();
        EmitSignal(SignalName.BuildRequested, buildingId);
    }

    public void PressRoad()
    {
        DisarmDanger();
        _mode = Mode.Road;
        _buildingId = string.Empty;
        SetCompact(true);
        UpdateModeLabel();
        EmitSignal(SignalName.RoadRequested);
    }

    /// <summary>拆路是危险操作：第一次按下只进入确认态，第二次才进入模式。</summary>
    public void PressRemoveRoad()
    {
        if (_mode == Mode.RemoveRoad)
        {
            return;
        }

        if (!_removeRoadArmed)
        {
            _removeRoadArmed = true;
            _demolishArmed = false;
            UpdateDangerButtons();
            return;
        }

        _removeRoadArmed = false;
        _mode = Mode.RemoveRoad;
        _buildingId = string.Empty;
        SetCompact(true);
        UpdateDangerButtons();
        UpdateModeLabel();
        EmitSignal(SignalName.RemoveRoadRequested);
    }

    /// <summary>拆除建筑是危险操作：第一次按下只进入确认态，第二次才进入模式。</summary>
    public void PressDemolish()
    {
        if (_mode == Mode.Demolish)
        {
            return;
        }

        if (!_demolishArmed)
        {
            _demolishArmed = true;
            _removeRoadArmed = false;
            UpdateDangerButtons();
            return;
        }

        _demolishArmed = false;
        _mode = Mode.Demolish;
        _buildingId = string.Empty;
        SetCompact(true);
        UpdateDangerButtons();
        UpdateModeLabel();
        EmitSignal(SignalName.DemolishRequested);
    }

    public bool BuildEnabled(string buildingId) => FindRow(buildingId)?.Place.Disabled == false;

    /// <summary>详情按钮只对当前分类下可见的建筑行可点；按钮本身永不禁用。</summary>
    public bool BuildDetailEnabled(string buildingId) =>
        (_category == Category.All || _category == Category.House)
        && FindRow(buildingId) is not null;

    public void PressBuildDetail(string buildingId)
    {
        if (!BuildDetailEnabled(buildingId))
        {
            return;
        }

        EmitSignal(SignalName.BuildDetailRequested, buildingId);
    }

    public bool LandBuyEnabled(string landId) => FindLandRow(landId)?.Buy.Disabled == false;

    public bool LandClearVisible(string landId) => FindLandRow(landId)?.Clear.Visible == true;

    public void PressLandBuy(string landId) => EmitSignal(SignalName.BuyLandRequested, landId);

    public void PressLandClear(string landId) => EmitSignal(SignalName.ClearObstacleRequested, landId);
}
