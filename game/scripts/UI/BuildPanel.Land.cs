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

    private void BuildLandRows()
    {
        for (int i = _landBox.GetChildCount() - 1; i >= 0; i--)
        {
            Node child = _landBox.GetChild(i);
            if (child == _landTitle)
            {
                continue;
            }

            _landBox.RemoveChild(child);
            child.QueueFree();
        }

        _landRows.Clear();
        if (_host is null)
        {
            return;
        }

        IContentTable<LandParcelDef> lands = _host.Simulation.Content.LandParcels;
        for (int handle = 0; handle < lands.Count; handle++)
        {
            LandRow row = MakeLandRow(lands[handle].Id);
            _landRows.Add(row);
            _landBox.AddChild(row.Parent);
        }

        if (_landEmpty is not null && IsInstanceValid(_landEmpty))
        {
            _landBox.RemoveChild(_landEmpty);
            _landEmpty.QueueFree();
            _landEmpty = null;
        }

        if (lands.Count == 0)
        {
            _landEmpty = PanelChrome.MakeEmptyState(
                "home",
                "还没有待售土地",
                "去种地",
                () => EmitSignal(SignalName.NextStepRequested, "seeds"));
            _landBox.AddChild(_landEmpty);
        }
    }

    private LandRow MakeLandRow(string landId)
    {
        var parent = new HBoxContainer
        {
            CustomMinimumSize = new Vector2(0, 30),
        };
        parent.AddThemeConstantOverride("separation", 8);

        var row = new LandRow
        {
            LandId = landId,
            Name = MakeLabel(150, 18),
            Price = MakeLabel(74, 16),
            Status = MakeLabel(52, 16),
            Obstacle = MakeLabel(150, 16),
            Buy = new TouchTarget
            {
                Text = "购买",
                CustomMinimumSize = new Vector2(64, 30),
            },
            Clear = new TouchTarget
            {
                Text = "清障",
                CustomMinimumSize = new Vector2(64, 30),
            },
        };
        row.Name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.Price.HorizontalAlignment = HorizontalAlignment.Right;
        row.Status.HorizontalAlignment = HorizontalAlignment.Center;
        row.Buy.Pressed += () => PressLandBuy(landId);
        row.Clear.Pressed += () => PressLandClear(landId);

        parent.AddChild(row.Name);
        parent.AddChild(row.Price);
        parent.AddChild(row.Status);
        parent.AddChild(row.Obstacle);
        parent.AddChild(row.Buy);
        parent.AddChild(row.Clear);
        row.Parent = parent;
        return row;
    }

    /// <summary>只读 LandParcelState / ObstacleState 与内容表，不回写任何状态。</summary>
    private void RefreshLandRows(IContent content, Action<CommandResult, string?> consider)
    {
        if (_host is null)
        {
            return;
        }

        ISimulation sim = _host.Simulation;
        for (int i = 0; i < _landRows.Count; i++)
        {
            LandRow row = _landRows[i];
            if (!content.LandParcels.TryGet(row.LandId, out LandParcelDef? definition, out int handle)
                || definition is null)
            {
                row.Name.Text = "—";
                row.Price.Text = string.Empty;
                row.Status.Text = string.Empty;
                row.Obstacle.Text = string.Empty;
                row.Buy.Disabled = true;
                row.Clear.Visible = false;
                continue;
            }

            bool purchased = IsLandPurchased(sim, handle);
            bool cleared = IsObstacleCleared(sim, handle);
            row.Name.Text = definition.Name;
            row.Price.Text = definition.Cost + " 金";
            row.Status.Text = purchased ? "已购" : "待售";
            row.Obstacle.Text = definition.Obstacle
                ? (cleared ? "已清障" : definition.ObstacleName + " · " + definition.ClearCost + " 金")
                : "无障碍";
            row.Buy.Text = purchased ? "已购" : "购买";
            CommandResult buyCheck = _host.ValidateBuyLand(definition.Id);
            row.Buy.Disabled = purchased || !buyCheck.IsSuccess;
            if (!purchased)
            {
                consider(buyCheck, null);
            }

            row.Clear.Visible = definition.Obstacle && !cleared;
            CommandResult clearCheck = _host.ValidateClearObstacle(definition.Id);
            row.Clear.Disabled = !clearCheck.IsSuccess;
            if (definition.Obstacle && !cleared)
            {
                consider(clearCheck, null);
            }
            row.Parent.Modulate = purchased ? new Color(0.66f, 0.66f, 0.66f) : Colors.White;
        }
    }

    private static bool IsLandPurchased(ISimulation sim, int handle)
    {
        return sim.World.TryFind<LandParcelState>(handle, out EntityId entity)
            && sim.World.TryGet(entity, out LandParcelState state)
            && state.Purchased;
    }

    private static bool IsObstacleCleared(ISimulation sim, int handle)
    {
        return sim.World.TryFind<ObstacleState>(handle, out EntityId entity)
            && sim.World.TryGet(entity, out ObstacleState state)
            && state.Cleared;
    }

    private LandRow? FindLandRow(string landId)
    {
        for (int i = 0; i < _landRows.Count; i++)
        {
            if (_landRows[i].LandId == landId)
            {
                return _landRows[i];
            }
        }

        return null;
    }
}
