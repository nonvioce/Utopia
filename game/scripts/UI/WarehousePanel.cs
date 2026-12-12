using System.Collections.Generic;
using Funfun.Game.Assets;
using Funfun.Game.Sim;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 仓库面板：库存格子、选中态、估值与卖货入口。
/// 只读 Rules/Content 并发出「卖哪个、卖多少」的意图，不执行命令、不自己算价格。
/// </summary>
public partial class WarehousePanel : VBoxContainer
{
    [Signal]
    public delegate void SellRequestedEventHandler(string cropId, int units);

    private readonly Dictionary<string, Button> _buttons = new();
    private Label _title = null!;
    private Label _quantityValue = null!;
    private Button _qtyOne = null!;
    private Button _qtyTen = null!;
    private Button _qtyAll = null!;
    private Button _sell = null!;
    private HSlider _slider = null!;
    private GridContainer _grid = null!;
    private SimHost? _host;
    private string _cropId = string.Empty;

    public string SelectedCropId => _cropId;

    public int SelectedQuantity => (int)_slider.Value;

    public string QuantityText => _quantityValue.Text;

    public override void _Ready()
    {
        _title = GetNode<Label>("WarehouseHeader/WarehouseTitle");
        _quantityValue = GetNode<Label>("WarehouseHeader/QuantityValue");
        _qtyOne = GetNode<Button>("WarehouseHeader/QtyOneButton");
        _qtyTen = GetNode<Button>("WarehouseHeader/QtyTenButton");
        _qtyAll = GetNode<Button>("WarehouseHeader/QtyAllButton");
        _slider = GetNode<HSlider>("WarehouseHeader/QuantitySlider");
        _sell = GetNode<Button>("WarehouseHeader/SellButton");
        _grid = GetNode<GridContainer>("WarehouseScroll/WarehouseGrid");
        _qtyOne.Pressed += () => SetQuantity(1);
        _qtyTen.Pressed += () => SetQuantity(10);
        _qtyAll.Pressed += () => SetQuantity(SelectedStock());
        _slider.ValueChanged += _ => OnQuantityChanged();
        _sell.Pressed += SellChosen;
    }

    public void Bind(SimHost host) => _host = host;

    /// <summary>HUD 主题统一入口：字体大小、颜色与按钮样式。</summary>
    public void ApplyStyles()
    {
        _title.AddThemeFontSizeOverride("font_size", 24);
        _title.AddThemeColorOverride("font_color", new Color(0.97f, 0.91f, 0.79f));
        // 估值 + 作物 + 单价挤在一行：裁切，避免撑高底栏或盖住数量控件。
        _title.ClipText = true;
        _quantityValue.AddThemeFontSizeOverride("font_size", 24);
        _quantityValue.AddThemeColorOverride("font_color", new Color(0.97f, 0.91f, 0.79f));
        _qtyOne.AddThemeFontSizeOverride("font_size", 22);
        _qtyTen.AddThemeFontSizeOverride("font_size", 22);
        _qtyAll.AddThemeFontSizeOverride("font_size", 22);
        _sell.AddThemeFontSizeOverride("font_size", 24);
        UiStyles.ApplyButtonStyle(_qtyOne);
        UiStyles.ApplyButtonStyle(_qtyTen);
        UiStyles.ApplyButtonStyle(_qtyAll);
        UiStyles.ApplyButtonStyle(_sell);
    }

    /// <summary>重新读取库存并刷新格子；选中项尽量保留。</summary>
    public void Refresh()
    {
        ClearChildren(_grid);
        _buttons.Clear();
        if (_host is null)
        {
            _title.Text = "仓库";
            return;
        }

        IContentTable<CropDef> crops = _host.Simulation.Content.Crops;
        int firstStocked = -1;
        for (int i = 0; i < crops.Count; i++)
        {
            if (firstStocked < 0 && _host.Simulation.Rules.Inventory.CountUnits(i) > 0)
            {
                firstStocked = i;
            }
        }

        bool selectionValid = !string.IsNullOrEmpty(_cropId) && crops.TryGet(_cropId, out _, out _);
        if (!selectionValid)
        {
            _cropId = firstStocked >= 0
                ? crops[firstStocked].Id
                : (crops.Count > 0 ? crops[0].Id : string.Empty);
        }

        var group = new ButtonGroup { AllowUnpress = false };
        for (int i = 0; i < crops.Count; i++)
        {
            CropDef definition = crops[i];
            int units = _host.Simulation.Rules.Inventory.CountUnits(i);
            Button button = MakeCell(definition, units, group);
            _grid.AddChild(button);
            _buttons[definition.Id] = button;
        }

        SyncPress();
        UpdateHeader();
        SyncQuantity();
        UpdateButtons();
    }

    /// <summary>选中某个作物；只改表现层选中态，不发命令。</summary>
    public void SelectCrop(string cropId)
    {
        if (string.IsNullOrEmpty(cropId) || _cropId == cropId)
        {
            return;
        }

        _cropId = cropId;
        SyncPress();
        UpdateHeader();
        SyncQuantity();
        UpdateButtons();
    }

    /// <summary>请求卖出当前选中的作物；实际执行由 HUD/Main 转给 SimHost。</summary>
    public void SellSelected(int units)
    {
        if (units <= 0 || string.IsNullOrEmpty(_cropId))
        {
            return;
        }

        EmitSignal(SignalName.SellRequested, _cropId, units);
    }

    /// <summary>按滑条当前数量卖出；单位数再按库存上限钳一次。</summary>
    public void SellChosen() => SellSelected(SelectedQuantity);

    /// <summary>设置数量并钳到 1..当前库存；库存为 0 时保持 1 但卖出按钮禁用。</summary>
    public void SetQuantity(int units)
    {
        int max = Mathf.Max(1, SelectedStock());
        _slider.Value = Mathf.Clamp(units, 1, max);
    }

    public void PressSell() => _sell.EmitSignal(Button.SignalName.Pressed);

    public void PressQuantityOne() => _qtyOne.EmitSignal(Button.SignalName.Pressed);

    public void PressQuantityTen() => _qtyTen.EmitSignal(Button.SignalName.Pressed);

    public void PressQuantityAll() => _qtyAll.EmitSignal(Button.SignalName.Pressed);

    public int SelectedStock()
    {
        return TryGetCrop(out _, out int handle)
            ? _host!.Simulation.Rules.Inventory.CountUnits(handle)
            : 0;
    }

    private bool TryGetCrop(out CropDef? definition, out int handle)
    {
        definition = null;
        handle = -1;
        return _host is not null
            && !string.IsNullOrEmpty(_cropId)
            && _host.Simulation.Content.Crops.TryGet(_cropId, out definition, out handle);
    }

    private void SyncPress()
    {
        foreach ((string cropId, Button button) in _buttons)
        {
            button.SetPressedNoSignal(cropId == _cropId);
        }
    }

    private void UpdateHeader()
    {
        if (_host is null)
        {
            _title.Text = "仓库";
            return;
        }

        long value = _host.Simulation.Rules.Inventory.BarnValue();
        string text = "仓库 · 估值 " + value;
        if (TryGetCrop(out CropDef? definition, out int handle) && definition is not null)
        {
            int units = _host.Simulation.Rules.Inventory.CountUnits(handle);
            text += " · " + definition.Name + " ×" + units;
            if (units > 0)
            {
                text += " · 单价 " + _host.Simulation.Rules.Price.SellValue(handle, 1);
            }
        }

        _title.Text = text;
    }

    private void SyncQuantity()
    {
        int stock = SelectedStock();
        int max = Mathf.Max(1, stock);
        _slider.MinValue = 1;
        _slider.MaxValue = max;
        _slider.Value = Mathf.Clamp((int)_slider.Value, 1, max);
        _slider.Editable = stock > 0;
        OnQuantityChanged();
    }

    private void OnQuantityChanged()
    {
        int quantity = Mathf.Max(1, SelectedQuantity);
        _quantityValue.Text = "×" + quantity;
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        if (_host is null)
        {
            return;
        }

        int stock = SelectedStock();
        int quantity = Mathf.Max(1, SelectedQuantity);
        bool hasSelection = stock > 0 && TryGetCrop(out _, out _);
        _sell.Disabled = !hasSelection || !_host!.CanSell(_cropId, Mathf.Min(quantity, stock));
        _qtyOne.Disabled = stock <= 0;
        _qtyTen.Disabled = stock <= 0;
        _qtyAll.Disabled = stock <= 0;
    }

    private Button MakeCell(CropDef definition, int units, ButtonGroup group)
    {
        // 固定高度，保证「操作/仓库/种子」三块面板切换时底栏不改变高度。
        var button = new Button
        {
            CustomMinimumSize = new Vector2(100, 88),
            ToggleMode = true,
            ButtonGroup = group,
            ClipContents = true,
        };
        UiStyles.ApplyButtonStyle(button);
        // 选中态用更亮的米黄，避免和普通按下态混淆。
        button.AddThemeStyleboxOverride("pressed", UiStyles.MakeButtonBox(new Color(1f, 0.92f, 0.70f)));

        string cropId = definition.Id;
        button.Pressed += () => SelectCrop(cropId);

        var content = new VBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        content.AddThemeConstantOverride("separation", 0);
        button.AddChild(content);
        content.SetAnchorsPreset(LayoutPreset.FullRect);

        var icon = new TextureRect
        {
            Texture = ResourceCatalog.Instance.CropIcon(definition),
            CustomMinimumSize = new Vector2(36, 36),
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        content.AddChild(icon);

        var name = new Label
        {
            Text = definition.Name,
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.Off,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        name.AddThemeFontSizeOverride("font_size", 20);
        name.AddThemeColorOverride("font_color", new Color(0.22f, 0.13f, 0.08f));
        content.AddChild(name);

        var count = new Label
        {
            Text = "×" + units,
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        count.AddThemeFontSizeOverride("font_size", 22);
        // 格子是米黄按钮底色，数量用深色才不糊；0 库存压灰但仍可读。
        count.AddThemeColorOverride("font_color", units > 0
            ? new Color(0.36f, 0.18f, 0.02f)
            : new Color(0.45f, 0.40f, 0.36f));
        content.AddChild(count);
        return button;
    }

    private static void ClearChildren(Node parent)
    {
        foreach (Node child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }
}
