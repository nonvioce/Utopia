using System.Collections.Generic;
using Funfun.Game.Sim;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 道具面板：按内容表逐条列出道具，显示效果、说明、持有数与单价。
/// 只读 Content.Items、Rules.Inventory.CountItems 与选中地块 id，按钮可用性一律取 SimHost；
/// 买/用/用在此地块只发信号，实际命令由 Hud/Main 转给 SimHost。
/// </summary>
public partial class ItemPanel : VBoxContainer
{
    [Signal]
    public delegate void ItemBuyRequestedEventHandler(string itemId);

    [Signal]
    public delegate void ItemUseRequestedEventHandler(string itemId);

    [Signal]
    public delegate void ItemUseAtRequestedEventHandler(string itemId, int plotValue);

    private sealed class Row
    {
        public HBoxContainer Parent = null!;
        public string ItemId = string.Empty;
        public Label Name = null!;
        public Label Effect = null!;
        public Label Description = null!;
        public Label Hold = null!;
        public Label Price = null!;
        public Button Buy = null!;
        public Button Use = null!;
        public Button UseAt = null!;
    }

    private const string NoTargetText = "未选中地块";

    private readonly List<Row> _rows = new();
    private Label _title = null!;
    private Label _goldLabel = null!;
    private Label _targetLabel = null!;
    private VBoxContainer _rowBox = null!;
    private SimHost? _host;
    private long _gold;
    private int _targetPlot;

    public int RowCount => _rows.Count;

    public override void _Ready()
    {
        _title = GetNode<Label>("ItemHeader/ItemTitle");
        _goldLabel = GetNode<Label>("ItemHeader/ItemGold");
        _targetLabel = GetNode<Label>("ItemHeader/ItemTarget");
        _rowBox = GetNode<VBoxContainer>("ItemScroll/ItemRows");
        SetTargetPlot(_targetPlot);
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

    /// <summary>
    /// 同步选中地块：0 表示未选中。目标标签立即更新，按钮灰化随 Refresh 跟手；
    /// 这里只读选中 id，不判定该地块能不能用。
    /// </summary>
    public void SetTargetPlot(int plotValue)
    {
        _targetPlot = plotValue;
        if (_targetLabel is not null)
        {
            _targetLabel.Text = plotValue == 0 ? NoTargetText : "目标 #" + plotValue;
        }

        if (_host is not null)
        {
            Refresh();
        }
    }

    public string TargetLabel => _targetLabel?.Text ?? string.Empty;

    /// <summary>HUD 主题统一入口：标题、金币、行文字与买/用按钮。</summary>
    public void ApplyStyles()
    {
        Color text = new(0.97f, 0.91f, 0.79f);
        Color muted = new(0.78f, 0.74f, 0.66f);
        _title.AddThemeColorOverride("font_color", text);
        _title.AddThemeFontSizeOverride("font_size", 24);
        _goldLabel.AddThemeColorOverride("font_color", text);
        _goldLabel.AddThemeFontSizeOverride("font_size", 22);
        _targetLabel.AddThemeColorOverride("font_color", muted);
        _targetLabel.AddThemeFontSizeOverride("font_size", 18);

        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            row.Name.AddThemeColorOverride("font_color", text);
            row.Name.AddThemeFontSizeOverride("font_size", 20);
            row.Effect.AddThemeColorOverride("font_color", new Color(1f, 0.83f, 0.38f));
            row.Effect.AddThemeFontSizeOverride("font_size", 16);
            row.Description.AddThemeColorOverride("font_color", muted);
            row.Description.AddThemeFontSizeOverride("font_size", 16);
            row.Hold.AddThemeColorOverride("font_color", text);
            row.Hold.AddThemeFontSizeOverride("font_size", 18);
            row.Price.AddThemeColorOverride("font_color", muted);
            row.Price.AddThemeFontSizeOverride("font_size", 18);
            UiStyles.ApplyCompactButtonStyle(row.Buy);
            UiStyles.ApplyCompactButtonStyle(row.Use);
            UiStyles.ApplyCompactButtonStyle(row.UseAt);
        }
    }

    /// <summary>重新读取内容与持有数并刷新按钮可用性；选中/开合状态不在这里改。</summary>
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
            if (!content.Items.TryGet(row.ItemId, out ItemDef? definition, out int handle)
                || definition is null)
            {
                row.Name.Text = "—";
                row.Effect.Text = string.Empty;
                row.Description.Text = "内容缺失";
                row.Hold.Text = string.Empty;
                row.Price.Text = string.Empty;
                row.Buy.Disabled = true;
                row.Use.Disabled = true;
                row.UseAt.Disabled = true;
                continue;
            }

            int units = _host.Simulation.Rules.Inventory.CountItems(handle);
            row.Name.Text = definition.Name;
            row.Effect.Text = EffectLabel(definition);
            row.Description.Text = definition.Description;
            row.Hold.Text = definition.HaveMax > 0
                ? "持有 " + units + "/" + definition.HaveMax
                : "持有 " + units;
            row.Price.Text = "单价 " + definition.Price;
            row.Buy.Disabled = !_host.CanBuyItem(definition.Id);
            row.Use.Disabled = !_host.CanUseItem(definition.Id);
            row.UseAt.Disabled = _targetPlot == 0
                || !_host.CanUseItemAt(definition.Id, _targetPlot);
        }
    }

    public bool BuyEnabled(string itemId) => FindRow(itemId)?.Buy.Disabled == false;

    public bool UseEnabled(string itemId) => FindRow(itemId)?.Use.Disabled == false;

    public bool UseAtEnabled(string itemId) => FindRow(itemId)?.UseAt.Disabled == false;

    public string InventoryLabel(string itemId) => FindRow(itemId)?.Hold.Text ?? string.Empty;

    private Row? FindRow(string itemId)
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].ItemId == itemId)
            {
                return _rows[i];
            }
        }

        return null;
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

        IContentTable<ItemDef> items = _host.Simulation.Content.Items;
        for (int handle = 0; handle < items.Count; handle++)
        {
            Row row = MakeRow(items[handle].Id);
            _rows.Add(row);
            _rowBox.AddChild(row.Parent);
        }
    }

    private Row MakeRow(string itemId)
    {
        var parent = new HBoxContainer
        {
            CustomMinimumSize = new Vector2(0, 32),
        };
        parent.AddThemeConstantOverride("separation", 8);

        var row = new Row
        {
            ItemId = itemId,
            Name = MakeLabel(140, 20),
            Effect = MakeLabel(130, 16),
            Description = MakeLabel(0, 16),
            Hold = MakeLabel(120, 18),
            Price = MakeLabel(100, 18),
            Buy = MakeButton("买"),
            Use = MakeButton("用"),
            UseAt = MakeButton("用在此地块", 104),
        };
        row.Description.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.Description.ClipText = true;
        row.Hold.HorizontalAlignment = HorizontalAlignment.Right;
        row.Price.HorizontalAlignment = HorizontalAlignment.Right;

        parent.AddChild(row.Name);
        parent.AddChild(row.Effect);
        parent.AddChild(row.Description);
        parent.AddChild(row.Hold);
        parent.AddChild(row.Price);
        parent.AddChild(row.Buy);
        parent.AddChild(row.Use);
        parent.AddChild(row.UseAt);

        string id = itemId;
        row.Buy.Pressed += () => EmitSignal(SignalName.ItemBuyRequested, id);
        row.Use.Pressed += () => EmitSignal(SignalName.ItemUseRequested, id);
        row.UseAt.Pressed += () => EmitSignal(SignalName.ItemUseAtRequested, id, _targetPlot);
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

    private static Button MakeButton(string text, float minWidth = 64)
    {
        return new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(minWidth, 32),
        };
    }

    private static string EffectLabel(ItemDef definition)
    {
        return definition.Kind switch
        {
            ItemKind.Water => "浇水",
            ItemKind.Work => "工量+" + definition.Value,
            ItemKind.Price => "加价+" + definition.Value + "/单位",
            ItemKind.Quantity => "增产+" + definition.Value,
            _ => definition.Kind.ToString(),
        };
    }
}
