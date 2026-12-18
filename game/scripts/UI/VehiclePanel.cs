using System.Collections.Generic;
using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.Rules;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 车库面板：按 <c>Content.Vehicles</c> 列出每个车型。未拥有显示售价与 1 级载重，
/// 已拥有显示等级 / 载重 / 升级费；按钮可用性走 SimHost 的 Validate 包装，
/// 点按钮只发信号，不直接执行命令、不改车辆状态。
/// </summary>
public partial class VehiclePanel : PanelContainer
{
    /// <summary>与工人面板同一停靠位：固定高度，不挤压底部操作栏。</summary>
    public const float PanelHeight = 300f;

    [Signal]
    public delegate void BuyRequestedEventHandler(string vehicleId);

    [Signal]
    public delegate void UpgradeRequestedEventHandler(int vehicleValue);

    [Signal]
    public delegate void VehicleDetailRequestedEventHandler(string vehicleId);

    [Signal]
    public delegate void CloseRequestedEventHandler();

    [Signal]
    public delegate void NextStepRequestedEventHandler(string target);

    private sealed class Row
    {
        public string VehicleId = string.Empty;
        public int OwnedValue;
        public Label Info = null!;
        public Button Detail = null!;
        public Button Action = null!;
    }

    private readonly List<Row> _rows = new();
    private Label _title = null!;
    private Label _goldLabel = null!;
    private VBoxContainer _rowBox = null!;
    private Label _guidance = null!;
    private Button _closeButton = null!;
    private Tween? _slideTween;
    private bool _shown;
    private SimHost? _host;
    private long _gold;

    public int RowCount => _rows.Count;

    public override void _Ready()
    {
        _title = GetNode<Label>("VehicleVBox/HeaderRow/VehicleTitle");
        _goldLabel = GetNode<Label>("VehicleVBox/HeaderRow/VehicleGoldLabel");
        _closeButton = GetNode<Button>("VehicleVBox/HeaderRow/VehicleCloseButton");
        _rowBox = GetNode<VBoxContainer>("VehicleVBox/VehicleScroll/VehicleRows");
        _guidance = PanelChrome.AddGuidance((VBoxContainer)_title.GetParent().GetParent());
        Modulate = new Color(1f, 1f, 1f, 0f);
        _closeButton.Pressed += () => EmitSignal(SignalName.CloseRequested);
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

    /// <summary>重读车辆实体与只读规则；同一车型已拥有时按钮自动切到「升级」。</summary>
    public void Refresh()
    {
        if (_host is null)
        {
            return;
        }

        _goldLabel.Text = "金币 " + _gold;
        IContent content = _host.Simulation.Content;
        var owned = new Dictionary<int, int>();
        foreach (EntityId entity in _host.Simulation.World.EntitiesWith<Vehicle>())
        {
            owned[_host.Simulation.World.Get<Vehicle>(entity).VehicleHandle] = entity.Value;
        }

        _title.Text = "车库 · 已购 " + owned.Count + "/" + content.Vehicles.Count;
        string guidance = string.Empty;
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            if (!content.Vehicles.TryGet(row.VehicleId, out VehicleDef? definition, out int handle)
                || definition is null)
            {
                row.Info.Text = "—";
                row.Action.Disabled = true;
                continue;
            }

            if (owned.TryGetValue(handle, out int vehicleValue))
            {
                RefreshOwnedRow(row, definition, new EntityId(vehicleValue));
                CommandResult upgradeCheck = _host.ValidateUpgradeVehicle(vehicleValue);
                row.Action.Disabled = !upgradeCheck.IsSuccess;
                if (!upgradeCheck.IsSuccess
                    && guidance.Length == 0
                    && CommandErrorText.NeedsGuidance(upgradeCheck.Error))
                {
                    guidance = CommandErrorText.Guidance(upgradeCheck);
                }
            }
            else
            {
                row.OwnedValue = 0;
                row.Info.Text = definition.Name
                    + " · 载重 " + definition.Capacity
                    + " · 售价 " + definition.BuyCost + " 金";
                row.Action.Text = "购买";
                CommandResult check = _host.ValidateBuyVehicle(definition.Id);
                row.Action.Disabled = !check.IsSuccess;
                if (!check.IsSuccess
                    && guidance.Length == 0
                    && CommandErrorText.NeedsGuidance(check.Error))
                {
                    guidance = CommandErrorText.Guidance(check);
                }
            }
        }

        PanelChrome.SetGuidance(_guidance, guidance);
    }

    public string GuidanceText => _guidance.Text;

    public bool GuidanceVisible => _guidance.Visible;

    private void RefreshOwnedRow(Row row, VehicleDef definition, EntityId vehicle)
    {
        Vehicle state = _host!.Simulation.World.Get<Vehicle>(vehicle);
        int capacity = _host.Simulation.Rules.Production.VehicleCapacity(vehicle);
        long cost = _host.Simulation.Rules.Production.VehicleUpgradeCost(vehicle);
        row.OwnedValue = vehicle.Value;
        row.Info.Text = definition.Name
            + " · Lv " + state.Level
            + " · 载重 " + capacity
            + (cost >= 0 ? " · 升级 " + cost + " 金" : " · 满级");
        row.Action.Text = cost >= 0 ? "升级" : "满级";
    }

    public bool BuyEnabled(string vehicleId)
    {
        Row? row = FindRow(vehicleId);
        return row is not null && row.OwnedValue == 0 && !row.Action.Disabled;
    }

    public bool UpgradeEnabled(string vehicleId)
    {
        Row? row = FindRow(vehicleId);
        return row is not null && row.OwnedValue != 0 && !row.Action.Disabled;
    }

    public int OwnedValue(string vehicleId) => FindRow(vehicleId)?.OwnedValue ?? 0;

    /// <summary>行内详情按钮永远可看，不随未拥有/满级禁用。</summary>
    public bool VehicleDetailEnabled(string vehicleId) => true;

    public void PressBuy(string vehicleId) => EmitSignal(SignalName.BuyRequested, vehicleId);

    public void PressVehicleDetail(string vehicleId) =>
        EmitSignal(SignalName.VehicleDetailRequested, vehicleId);

    public void PressUpgrade(string vehicleId)
    {
        int value = OwnedValue(vehicleId);
        if (value != 0)
        {
            EmitSignal(SignalName.UpgradeRequested, value);
        }
    }

    public string RowText(string vehicleId) => FindRow(vehicleId)?.Info.Text ?? string.Empty;

    /// <summary>0.15 秒从操作栏后方向上滑入并淡入；已打开时只刷新内容。</summary>
    public void OpenPanel()
    {
        Refresh();
        if (_shown)
        {
            return;
        }

        PanelChrome.Open(this, ref _slideTween, PanelHeight, ref _shown);
    }

    public void ClosePanel()
    {
        if (!Visible || !_shown)
        {
            Visible = false;
            return;
        }

        PanelChrome.Close(this, ref _slideTween, PanelHeight, ref _shown);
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

        IContentTable<VehicleDef> vehicles = _host.Simulation.Content.Vehicles;
        for (int handle = 0; handle < vehicles.Count; handle++)
        {
            _rowBox.AddChild(MakeRow(vehicles[handle]));
        }

        if (vehicles.Count == 0)
        {
            _rowBox.AddChild(PanelChrome.MakeEmptyState(
                "wrench",
                "车库里还没有车型",
                "去仓库",
                () => EmitSignal(SignalName.NextStepRequested, "warehouse")));
        }
    }

    private HBoxContainer MakeRow(VehicleDef definition)
    {
        var parent = new HBoxContainer { CustomMinimumSize = new Vector2(0, 60) };
        parent.AddThemeConstantOverride("separation", 8);

        var info = new Label
        {
            CustomMinimumSize = new Vector2(0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        UiStyles.ApplyEllipsis(info);
        string vehicleId = definition.Id;
        var detail = new TouchTarget { Text = "详情", CustomMinimumSize = new Vector2(96, 52) };
        detail.Pressed += () => EmitSignal(SignalName.VehicleDetailRequested, vehicleId);
        var action = new TouchTarget { Text = "购买", CustomMinimumSize = new Vector2(104, 52) };
        var row = new Row
        {
            VehicleId = definition.Id,
            Info = info,
            Detail = detail,
            Action = action,
        };
        action.Pressed += () =>
        {
            if (row.OwnedValue != 0)
            {
                EmitSignal(SignalName.UpgradeRequested, row.OwnedValue);
            }
            else
            {
                EmitSignal(SignalName.BuyRequested, row.VehicleId);
            }
        };

        parent.AddChild(info);
        parent.AddChild(detail);
        parent.AddChild(action);
        _rows.Add(row);
        return parent;
    }

    private Row? FindRow(string vehicleId)
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].VehicleId == vehicleId)
            {
                return _rows[i];
            }
        }

        return null;
    }

    private void ApplyStyles()
    {
        UiStyles.ApplyLabel(_title, UiStyles.LabelTier.Body, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_goldLabel, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        UiStyles.ApplyCloseButton(_closeButton);

        for (int i = 0; i < _rows.Count; i++)
        {
            UiStyles.ApplyLabel(_rows[i].Info, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);
            UiStyles.ApplyCompactButtonStyle(_rows[i].Detail);
            UiStyles.ApplyCompactButtonStyle(_rows[i].Action);
        }
    }

}
