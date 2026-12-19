using System.Collections.Generic;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Sim;
using Funfun.Game.World;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 世界信息条：地块 / 建筑 / 动物三种互斥模式。
/// 只读 World/Rules 并显示按钮可用性（Validate），实际命令由 Hud 转发给 Main。
/// </summary>
public partial class InfoPanel : PanelContainer
{

    public void ShowPlot(PlotInfo info)
    {
        if (info.IsEmpty)
        {
            Clear();
            return;
        }

        _mode = Mode.Plot;
        _selectedPlot = info.PlotValue;
        _selectedBuilding = 0;
        _selectedAnimal = 0;
        ShowPanel();
        _action.Visible = false;
        _actionKind = string.Empty;
        _plotOps.Visible = true;
        RefreshPlotOps(info);
        _title.Text = $"地块 ({info.X},{info.Y}) · {info.CropName}";
        ApplyPlotStatusTag(info);
        if (!info.HasCrop)
        {
            _progress.Visible = false;
            _state.Text = info.Fallowed ? "空地 · 撂荒" : "空地 · 可播种";
            _value.Text = "无作物：选好种子后点「播种」";
            return;
        }

        if (info.Mature)
        {
            _progress.Visible = true;
            _progress.Value = 100f;
            _state.Text = $"阶段 {info.Stage + 1}/{info.StageCount} · 已成熟 · 水分 {info.Water}";
            _value.Text = $"预计 {info.HarvestUnits} 单位 · 约 {info.SellValue} 金";
            return;
        }

        // 只在表现层做契约差额的百分比与小时换算：进度/需求都来自 Rules.Growth。
        long requirement = Math.Max(1, info.StageRequirement);
        float percent = Mathf.Clamp(info.StageProgress * 100f / requirement, 0f, 100f);
        _progress.Visible = true;
        _progress.Value = percent;
        _state.Text = $"阶段 {info.Stage + 1}/{info.StageCount} · 本轮 {Mathf.RoundToInt(percent)}%"
            + $" · 水分 {info.Water}";
        long remaining = Math.Max(0, info.StageRequirement - info.StageProgress);
        int ticksPerHour = _host is null
            ? 1
            : Math.Max(1, _host.Simulation.Calendar.TicksPerHour);
        string remainingText = remaining < ticksPerHour
            ? "本阶段还差不到 1 小时"
            : "本阶段还差约 " + ((remaining + ticksPerHour - 1) / ticksPerHour) + " 小时";
        _value.Text = $"预计 {info.HarvestUnits} 单位 · 约 {info.SellValue} 金 · {remainingText}";
    }

    /// <summary>建筑模式：名称、状态、加工进度与「开工」按钮。</summary>
    public void ShowBuilding(BuildingInfo info)
    {
        if (info.IsEmpty)
        {
            Clear();
            return;
        }

        _mode = Mode.Building;
        HideStatusTag();
        _selectedPlot = 0;
        _selectedBuilding = info.BuildingValue;
        _selectedAnimal = 0;
        _plotOps.Visible = false;
        ShowPanel();
        _title.Text = $"建筑 · {info.BuildingName} ({info.X},{info.Y}) {info.WidthCells}×{info.HeightCells}";
        _progress.Visible = info.HasRecipe;
        _progress.Value = info.Progress * 100f;

        if (!info.HasRecipe)
        {
            _state.Text = "暂无可执行配方";
            _value.Text = "这栋建筑不提供加工配方";
            _actionKind = string.Empty;
            _action.Visible = false;
            return;
        }

        string percent = Mathf.RoundToInt(info.Progress * 100f) + "%";
        _state.Text = info.IsWorking
            ? $"加工中 · {info.RecipeName} · {percent}"
            : $"空闲 · 可开工 {info.RecipeName}";
        _value.Text = $"原料 {info.InputSummary} → {info.OutputName}×{info.OutputUnits}";
        _actionKind = "factory";
        _action.Visible = true;
        // 加工中不再显示「可开工」语义：文案切成加工中并禁用，进度条只表达进度。
        _action.Text = info.IsWorking ? "加工中…" : "开工";
        _action.Disabled = info.IsWorking
            || _host is null
            || !_host.CanStartFactoryJob(info.RecipeId);
    }

    /// <summary>动物模式：饥饿状态、产出周期与「喂食」按钮。</summary>
    public void ShowAnimal(AnimalInfo info)
    {
        if (info.IsEmpty)
        {
            Clear();
            return;
        }

        _mode = Mode.Animal;
        HideStatusTag();
        _selectedPlot = 0;
        _selectedBuilding = 0;
        _selectedAnimal = info.AnimalValue;
        _plotOps.Visible = false;
        ShowPanel();
        _title.Text = $"动物 · {info.AnimalName} ({info.X},{info.Y}) · 存栏 {info.Stock}";
        _progress.Visible = true;
        _progress.Value = info.Progress * 100f;

        if (!info.NeedsFeed)
        {
            _state.Text = "无需喂食";
            _value.Text = $"每 {info.TicksToProduce} tick 产出 {info.ProductName}×{info.YieldUnits}";
        }
        else if (info.Hungry)
        {
            _state.Text = $"饥饿 · 停止产出 · 饥饿 {info.HungryStock}/{info.Stock}";
            _value.Text = $"喂食 {info.FeedName}×{info.FeedUnits}/头 可恢复一次产出";
        }
        else
        {
            _state.Text = $"已喂食 · 剩余 {info.FeedCycles} 次产出 · 饥饿 {info.HungryStock}/{info.Stock}";
            _value.Text = $"下次产出 {info.ProductName}×{info.YieldUnits} · 还需 {info.TicksToProduce} tick";
        }

        // 喂过一轮后 FeedCycles > 0，按钮按状态禁用，避免重复点同一次喂食。
        bool canFeed = _host is not null && _host.CanFeedAnimals(info.AnimalId);
        _actionKind = info.NeedsFeed ? "feed" : string.Empty;
        _action.Text = info.Hungry ? "喂食" : "已喂食";
        _action.Visible = info.NeedsFeed;
        _action.Disabled = !info.Hungry || !canFeed;
    }

    public void Clear()
    {
        _mode = Mode.None;
        HideStatusTag();
        _selectedPlot = 0;
        _selectedBuilding = 0;
        _selectedAnimal = 0;
        HidePanel();
        _progress.Visible = false;
        _action.Visible = false;
        _plotOps.Visible = false;
        _actionKind = string.Empty;
    }
}
