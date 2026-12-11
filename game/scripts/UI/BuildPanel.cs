using System.Collections.Generic;
using Funfun.Game.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 建造面板：建筑列表（按 id 序、名称/价格/占地）+ 铺路 / 拆路 / 拆除入口。
/// 只读内容表并调 SimHost 的 Validate 包（CanPlace*）决定按钮可用性；
/// 进入放置模式只发信号，真正的命令由 Main 在点格时转发。
/// </summary>
public partial class BuildPanel : VBoxContainer
{
    private enum Mode
    {
        None,
        Building,
        Road,
        Demolish,
        RemoveRoad,
    }

    private sealed class Row
    {
        public HBoxContainer Parent = null!;
        public string BuildingId = string.Empty;
        public Label Name = null!;
        public Label Size = null!;
        public Label Price = null!;
        public Button Place = null!;
    }

    [Signal]
    public delegate void BuildRequestedEventHandler(string buildingId);

    [Signal]
    public delegate void RoadRequestedEventHandler();

    [Signal]
    public delegate void RemoveRoadRequestedEventHandler();

    [Signal]
    public delegate void DemolishRequestedEventHandler();

    [Signal]
    public delegate void CancelRequestedEventHandler();

    private readonly List<Row> _rows = new();
    private Label _title = null!;
    private Label _goldLabel = null!;
    private Label _modeLabel = null!;
    private Button _roadButton = null!;
    private Button _removeRoadButton = null!;
    private Button _demolishButton = null!;
    private Button _cancelButton = null!;
    private VBoxContainer _rowBox = null!;
    private SimHost? _host;
    private long _gold;
    private Mode _mode = Mode.None;
    private string _buildingId = string.Empty;

    public int RowCount => _rows.Count;

    public bool ModeActive => _mode != Mode.None;

    public string ModeText => _modeLabel?.Text ?? string.Empty;

    public override void _Ready()
    {
        _title = GetNode<Label>("BuildHeader/BuildTitle");
        _goldLabel = GetNode<Label>("BuildHeader/BuildGold");
        _modeLabel = GetNode<Label>("BuildHeader/BuildMode");
        _cancelButton = GetNode<Button>("BuildHeader/BuildCancelButton");
        _roadButton = GetNode<Button>("BuildActions/RoadButton");
        _removeRoadButton = GetNode<Button>("BuildActions/RemoveRoadButton");
        _demolishButton = GetNode<Button>("BuildActions/DemolishButton");
        _rowBox = GetNode<VBoxContainer>("BuildScroll/BuildRows");

        _cancelButton.Pressed += Cancel;
        _roadButton.Pressed += PressRoad;
        _removeRoadButton.Pressed += PressRemoveRoad;
        _demolishButton.Pressed += PressDemolish;
        UpdateModeLabel();
    }

    public void Bind(SimHost host)
    {
        _host = host;
        BuildRows();
        ApplyStyles();
        Refresh();
    }

    public void SetGold(long gold)
    {
        _gold = gold;
        _goldLabel.Text = "金币 " + gold;
    }

    /// <summary>只有模式未结束时才发取消信号，避免 tab 切换重复触发。</summary>
    public void Cancel()
    {
        if (_mode == Mode.None)
        {
            return;
        }

        _mode = Mode.None;
        _buildingId = string.Empty;
        UpdateModeLabel();
        EmitSignal(SignalName.CancelRequested);
    }

    public void PressBuilding(string buildingId)
    {
        if (_mode == Mode.Building && _buildingId == buildingId)
        {
            return;
        }

        _mode = Mode.Building;
        _buildingId = buildingId;
        UpdateModeLabel();
        EmitSignal(SignalName.BuildRequested, buildingId);
    }

    public void PressRoad()
    {
        _mode = Mode.Road;
        _buildingId = string.Empty;
        UpdateModeLabel();
        EmitSignal(SignalName.RoadRequested);
    }

    public void PressRemoveRoad()
    {
        _mode = Mode.RemoveRoad;
        _buildingId = string.Empty;
        UpdateModeLabel();
        EmitSignal(SignalName.RemoveRoadRequested);
    }

    public void PressDemolish()
    {
        _mode = Mode.Demolish;
        _buildingId = string.Empty;
        UpdateModeLabel();
        EmitSignal(SignalName.DemolishRequested);
    }

    public bool BuildEnabled(string buildingId) => FindRow(buildingId)?.Place.Disabled == false;

    /// <summary>重新读取内容并刷新价格、占地与按钮可用性；模式状态不在这里改。</summary>
    public void Refresh()
    {
        if (_host is null)
        {
            return;
        }

        _goldLabel.Text = "金币 " + _gold;
        IContent content = _host.Simulation.Content;
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            if (!content.Buildings.TryGet(row.BuildingId, out BuildingDef? definition, out _)
                || definition is null)
            {
                row.Name.Text = "—";
                row.Size.Text = string.Empty;
                row.Price.Text = string.Empty;
                row.Place.Disabled = true;
                continue;
            }

            row.Name.Text = definition.Name;
            row.Size.Text = "占地 " + definition.WidthCells + "×" + definition.HeightCells;
            row.Price.Text = definition.BuildCost + " 金";
            row.Place.Disabled = !_host.CanPlaceBuildingAtNextFree(definition.Id);
        }

        _roadButton.Disabled = !_host.CanPlaceRoadAny();
        _removeRoadButton.Disabled = !_host.CanRemoveRoadAny();
        _demolishButton.Disabled = !HasDemolishableBuilding();

        if (_mode == Mode.Building
            && content.Buildings.TryGet(_buildingId, out BuildingDef? active, out _)
            && active is not null)
        {
            _modeLabel.Text = "放置 " + active.Name + "（" + active.WidthCells + "×"
                + active.HeightCells + "）· 点左上角";
        }
    }

    public void ApplyStyles()
    {
        Color text = new(0.97f, 0.91f, 0.79f);
        Color muted = new(0.78f, 0.74f, 0.66f);
        _title.AddThemeColorOverride("font_color", text);
        _title.AddThemeFontSizeOverride("font_size", 24);
        _goldLabel.AddThemeColorOverride("font_color", text);
        _goldLabel.AddThemeFontSizeOverride("font_size", 22);
        _modeLabel.AddThemeColorOverride("font_color", new Color(1f, 0.83f, 0.38f));
        _modeLabel.AddThemeFontSizeOverride("font_size", 18);

        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            row.Name.AddThemeColorOverride("font_color", text);
            row.Name.AddThemeFontSizeOverride("font_size", 20);
            row.Size.AddThemeColorOverride("font_color", muted);
            row.Size.AddThemeFontSizeOverride("font_size", 18);
            row.Price.AddThemeColorOverride("font_color", muted);
            row.Price.AddThemeFontSizeOverride("font_size", 18);
            UiStyles.ApplyCompactButtonStyle(row.Place);
        }

        UiStyles.ApplyCompactButtonStyle(_roadButton);
        UiStyles.ApplyCompactButtonStyle(_removeRoadButton);
        UiStyles.ApplyCompactButtonStyle(_demolishButton);
        UiStyles.ApplyCompactButtonStyle(_cancelButton);
    }

    private bool HasDemolishableBuilding()
    {
        if (_host is null)
        {
            return false;
        }

        foreach (EntityId entity in _host.Simulation.World.EntitiesWith<Building, GridPosition>())
        {
            GridPosition at = _host.Simulation.World.Get<GridPosition>(entity);
            if (_host.CanDemolishBuilding(at.X, at.Y))
            {
                return true;
            }
        }

        return false;
    }

    private void UpdateModeLabel()
    {
        if (_modeLabel is null)
        {
            return;
        }

        _modeLabel.Text = _mode switch
        {
            Mode.Building => "放置 · 点左上角",
            Mode.Road => "铺路 · 点草地",
            Mode.Demolish => "拆除建筑 · 点建筑",
            Mode.RemoveRoad => "拆路 · 点道路",
            _ => "选择建筑或道路",
        };
    }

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
            Place = new Button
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
        label.AddThemeFontSizeOverride("font_size", fontSize);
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
