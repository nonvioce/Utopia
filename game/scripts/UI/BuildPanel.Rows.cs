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


    private void BuildRows()
    {
        foreach (Node child in _rowBox.GetChildren())
        {
            _rowBox.RemoveChild(child);
            child.QueueFree();
        }

        _rows.Clear();
        if (_host is null)
        {
            return;
        }

        IContentTable<BuildingDef> buildings = _host.Simulation.Content.Buildings;
        var ids = new List<string>(buildings.Count);
        for (int handle = 0; handle < buildings.Count; handle++)
        {
            ids.Add(buildings[handle].Id);
        }

        ids.Sort(System.StringComparer.Ordinal);
        for (int i = 0; i < ids.Count; i++)
        {
            Row row = MakeRow(ids[i]);
            _rows.Add(row);
            _rowBox.AddChild(row.Parent);
        }

        if (_buildingEmpty is not null && IsInstanceValid(_buildingEmpty))
        {
            _buildingEmpty.GetParent().RemoveChild(_buildingEmpty);
            _buildingEmpty.QueueFree();
        }

        _buildingEmpty = PanelChrome.MakeEmptyState(
            "wrench",
            "该分类还没有可用建筑",
            "看全部建筑",
            () => SelectCategory("all"));
        _buildingEmpty.Name = "BuildEmptyState";
        _buildingEmpty.Visible = ids.Count == 0;
        ((VBoxContainer)_rowBox.GetParent()).AddChild(_buildingEmpty);
    }

    private Row MakeRow(string buildingId)
    {
        var parent = new HBoxContainer
        {
            CustomMinimumSize = new Vector2(0, 32),
        };
        parent.AddThemeConstantOverride("separation", 8);

        var row = new Row
        {
            BuildingId = buildingId,
            Name = MakeLabel(210, 20),
            Size = MakeLabel(130, 18),
            Price = MakeLabel(110, 18),
            Place = new TouchTarget
            {
                Text = "放置",
                CustomMinimumSize = new Vector2(84, 32),
            },
        };
        row.Name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.Size.HorizontalAlignment = HorizontalAlignment.Right;
        row.Price.HorizontalAlignment = HorizontalAlignment.Right;
        row.Place.Pressed += () => PressBuilding(buildingId);

        parent.AddChild(row.Name);
        parent.AddChild(row.Size);
        parent.AddChild(row.Price);
        parent.AddChild(row.Place);

        var detail = new TouchTarget
        {
            Text = "详情",
            CustomMinimumSize = new Vector2(84, 32),
        };
        detail.Pressed += () =>
            EmitSignal(SignalName.BuildDetailRequested, buildingId);
        parent.AddChild(detail);
        row.Detail = detail;

        row.Parent = parent;
        return row;
    }

    private static Label MakeLabel(float minWidth, int fontSize)
    {
        var label = new Label
        {
            CustomMinimumSize = new Vector2(minWidth, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        UiStyles.ApplyLabel(label, fontSize <= 22 ? UiStyles.LabelTier.Dense : UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        UiStyles.ApplyEllipsis(label);
        return label;
    }

    private Row? FindRow(string buildingId)
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].BuildingId == buildingId)
            {
                return _rows[i];
            }
        }

        return null;
    }
}
