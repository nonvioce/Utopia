using System;
using System.Collections.Generic;
using Funfun.Game.Assets;
using Funfun.Game.Sim;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 仓库面板：库存格子、分类筛选（全部/作物/产物）、排序（数量/单价）、选中态、估值与卖货入口。
/// 只读 Rules/Content 并发出「卖哪个、卖多少」的意图，不执行命令、不自己算价格；
/// 分类只看 CropDef.Plantable，单价只取 Rules.Price.SellValue(handle, 1)。
/// </summary>
public partial class WarehousePanel : VBoxContainer
{
    [Signal]
    public delegate void SellRequestedEventHandler(string cropId, int units);

    [Signal]
    public delegate void NextStepRequestedEventHandler(string target);

    private readonly Dictionary<string, Button> _buttons = new();
    private readonly Dictionary<string, Label> _priceLabels = new();
    private readonly Dictionary<string, Label> _countLabels = new();
    private readonly List<string> _orderedIds = new();
    private Label _title = null!;
    private Label _quantityValue = null!;
    private OptionButton _filterOption = null!;
    private OptionButton _sortOption = null!;
    private Button _qtyOne = null!;
    private Button _qtyTen = null!;
    private Button _qtyAll = null!;
    private Button _sell = null!;
    private HSlider _slider = null!;
    private GridContainer _grid = null!;
    private EmptyState _emptyState = null!;
    private SimHost? _host;
    private string _cropId = string.Empty;
    private string _filter = "all";
    private string _sort = "qty";

    public string SelectedCropId => _cropId;

    public string ActiveFilter => _filter;

    public string ActiveSort => _sort;

    /// <summary>当前筛选下拉显示文案；smoke 断言控件与状态一致。</summary>
    public string FilterOptionText => OptionText(_filterOption);

    /// <summary>当前排序下拉显示文案；smoke 断言控件与状态一致。</summary>
    public string SortOptionText => OptionText(_sortOption);

    public int CellCount => _buttons.Count;

    /// <summary>当前筛选/排序后的格子顺序（id 逗号串）；smoke 断言排序。</summary>
    public string CellOrderText => string.Join(",", _orderedIds);

    public string CellPriceText(string cropId) =>
        _priceLabels.TryGetValue(cropId, out Label? label) ? label.Text : string.Empty;

    public string CellCountText(string cropId) =>
        _countLabels.TryGetValue(cropId, out Label? label) ? label.Text : string.Empty;

    public int SelectedQuantity => (int)_slider.Value;

    public string QuantityText => _quantityValue.Text;

    public override void _Ready()
    {
        _title = GetNode<Label>("WarehouseHeader/WarehouseTitle");
        _filterOption = GetNode<OptionButton>("WarehouseHeader/FilterOption");
        _sortOption = GetNode<OptionButton>("WarehouseHeader/SortOption");
        _quantityValue = GetNode<Label>("WarehouseHeader/QuantityValue");
        _qtyOne = GetNode<Button>("WarehouseHeader/QtyOneButton");
        _qtyTen = GetNode<Button>("WarehouseHeader/QtyTenButton");
        _qtyAll = GetNode<Button>("WarehouseHeader/QtyAllButton");
        _slider = GetNode<HSlider>("WarehouseHeader/QuantitySlider");
        _sell = GetNode<Button>("WarehouseHeader/SellButton");
        _grid = GetNode<GridContainer>("WarehouseScroll/WarehouseGrid");
        _emptyState = PanelChrome.MakeEmptyState(
            "bag",
            "仓库里还没有作物，先去播种吧",
            "去选种子",
            () => EmitSignal(SignalName.NextStepRequested, "seeds"));
        _emptyState.Visible = false;
        AddChild(_emptyState);
        PopulateSelectors();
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
        UiStyles.ApplyLabel(_title, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        // 估值 + 作物 + 单价挤在一行：省略号裁切，避免撑高底栏或盖住数量控件。
        UiStyles.ApplyEllipsis(_title);
        UiStyles.ApplyLabel(_quantityValue, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        UiStyles.ApplyCompactButtonStyle(_filterOption);
        UiStyles.ApplyCompactButtonStyle(_sortOption);
        UiStyles.ApplyCompactButtonStyle(_qtyOne);
        UiStyles.ApplyCompactButtonStyle(_qtyTen);
        UiStyles.ApplyCompactButtonStyle(_qtyAll);
        UiStyles.ApplyDenseButtonStyle(_sell);
    }

    /// <summary>切换分类：all=全部 / crop=可播种作物 / product=非播种产物；只改表现层筛选。</summary>
    public void SetFilter(string filter)
    {
        string normalized = NormalizeFilter(filter);
        bool changed = normalized != _filter;
        _filter = normalized;
        SyncSelectorSelection();
        if (changed)
        {
            Refresh();
        }
    }

    /// <summary>切换排序：qty=库存数量降序 / price=规则单价降序；同值按另一项与 id 稳定兜底。</summary>
    public void SetSort(string sort)
    {
        string normalized = NormalizeSort(sort);
        bool changed = normalized != _sort;
        _sort = normalized;
        SyncSelectorSelection();
        if (changed)
        {
            Refresh();
        }
    }

    /// <summary>重新读取库存并刷新格子；选中项尽量保留，被筛掉时回落到首个可见项。</summary>
    public void Refresh()
    {
        ClearChildren(_grid);
        _buttons.Clear();
        _priceLabels.Clear();
        _countLabels.Clear();
        _orderedIds.Clear();
        if (_host is null)
        {
            _title.Text = "仓库";
            return;
        }

        IContentTable<CropDef> crops = _host.Simulation.Content.Crops;
        int totalUnits = 0;
        var entries = new List<Entry>(crops.Count);
        for (int i = 0; i < crops.Count; i++)
        {
            CropDef definition = crops[i];
            int units = _host.Simulation.Rules.Inventory.CountUnits(i);
            totalUnits += units;
            if (!MatchesFilter(definition, _filter))
            {
                continue;
            }

            // 单价只取规则返回值：有库存用 SellValue(1) 的成交单价；
            // 库存为 0 时 SellValue 返回 0，退回 Rules.Price.BasePrice 展示基础价，不拿内容表自算。
            long unitPrice = units > 0
                ? _host.Simulation.Rules.Price.SellValue(i, 1)
                : _host.Simulation.Rules.Price.BasePrice(i);
            entries.Add(new Entry(definition, units, unitPrice));
        }

        entries.Sort(CompareEntries);

        bool contentEmpty = crops.Count == 0 || totalUnits == 0;
        bool filterEmpty = !contentEmpty && entries.Count == 0;
        bool empty = contentEmpty || filterEmpty;
        _grid.Visible = !empty;
        ConfigureEmptyState(filterEmpty);
        _emptyState.Visible = empty;

        bool selectionVisible = false;
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].Definition.Id == _cropId)
            {
                selectionVisible = true;
                break;
            }
        }

        if (!selectionVisible)
        {
            _cropId = entries.Count > 0 ? entries[0].Definition.Id : string.Empty;
        }

        var group = new ButtonGroup { AllowUnpress = false };
        for (int i = 0; i < entries.Count; i++)
        {
            Entry entry = entries[i];
            _orderedIds.Add(entry.Definition.Id);
            Button button = MakeCell(entry, group);
            _grid.AddChild(button);
            _buttons[entry.Definition.Id] = button;
        }

        SyncPress();
        UpdateHeader();
        SyncQuantity();
        UpdateButtons();
    }

    /// <summary>选中某个作物；只改表现层选中态，不发命令；被当前筛选隐藏的项忽略。</summary>
    public void SelectCrop(string cropId)
    {
        if (string.IsNullOrEmpty(cropId) || _cropId == cropId || !_buttons.ContainsKey(cropId))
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

    private void PopulateSelectors()
    {
        _filterOption.Clear();
        _filterOption.AddItem("全部", 0);
        _filterOption.AddItem("作物", 1);
        _filterOption.AddItem("产物", 2);
        _filterOption.ItemSelected += index => SetFilter(index switch
        {
            1 => "crop",
            2 => "product",
            _ => "all",
        });

        _sortOption.Clear();
        _sortOption.AddItem("数量", 0);
        _sortOption.AddItem("单价", 1);
        _sortOption.ItemSelected += index => SetSort(index == 1 ? "price" : "qty");
        SyncSelectorSelection();
    }

    private void SyncSelectorSelection()
    {
        if (_filterOption is not null)
        {
            _filterOption.Selected = _filter switch
            {
                "crop" => 1,
                "product" => 2,
                _ => 0,
            };
        }

        if (_sortOption is not null)
        {
            _sortOption.Selected = _sort == "price" ? 1 : 0;
        }
    }

    private static string NormalizeFilter(string? filter) => filter switch
    {
        "crop" => "crop",
        "product" => "product",
        _ => "all",
    };

    private static string NormalizeSort(string? sort) => sort == "price" ? "price" : "qty";

    private static bool MatchesFilter(CropDef definition, string filter) => filter switch
    {
        "crop" => definition.Plantable,
        "product" => !definition.Plantable,
        _ => true,
    };

    private int CompareEntries(Entry a, Entry b)
    {
        int primary = _sort == "price"
            ? b.UnitPrice.CompareTo(a.UnitPrice)
            : b.Units.CompareTo(a.Units);
        if (primary != 0)
        {
            return primary;
        }

        int secondary = _sort == "price"
            ? b.Units.CompareTo(a.Units)
            : b.UnitPrice.CompareTo(a.UnitPrice);
        if (secondary != 0)
        {
            return secondary;
        }

        return string.CompareOrdinal(a.Definition.Id, b.Definition.Id);
    }

    private void ConfigureEmptyState(bool filterEmpty)
    {
        if (filterEmpty)
        {
            _emptyState.Configure(
                ResourceCatalog.Instance.KitIcon("bag"),
                "该分类暂无物品",
                "看全部",
                () => SetFilter("all"));
            return;
        }

        _emptyState.Configure(
            ResourceCatalog.Instance.KitIcon("bag"),
            "仓库里还没有作物，先去播种吧",
            "去选种子",
            () => EmitSignal(SignalName.NextStepRequested, "seeds"));
    }

    private static string OptionText(OptionButton option)
    {
        if (option is null || option.Selected < 0 || option.Selected >= option.ItemCount)
        {
            return string.Empty;
        }

        return option.GetItemText(option.Selected);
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

    private Button MakeCell(Entry entry, ButtonGroup group)
    {
        CropDef definition = entry.Definition;
        int units = entry.Units;
        // 固定高度，保证「操作/仓库/种子」三块面板切换时底栏不改变高度。
        var button = new TouchTarget
        {
            CustomMinimumSize = new Vector2(120, 88),
            ToggleMode = true,
            ButtonGroup = group,
            ClipContents = true,
            TooltipText = definition.Name
                + " · 单价 " + PriceText(entry)
                + " · 库存 " + units,
        };
        // 选中态走主题 pressed 样式（金色），不再给单个格子挂 StyleBoxFlat。
        button.ThemeTypeVariation = "GridCellButton";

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
            CustomMinimumSize = new Vector2(48, 48),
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
        UiStyles.ApplyCaptionLabel(name);
        UiStyles.ApplyEllipsis(name);
        content.AddChild(name);

        // 行内小图标 + 名称 + 单价/库存：单价只显示 Rules.Price 结果（无库存退回 BasePrice）。
        var stats = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        stats.AddThemeConstantOverride("separation", 8);
        content.AddChild(stats);

        var price = new Label
        {
            Text = PriceText(entry),
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        UiStyles.ApplyLabel(
            price,
            UiStyles.LabelTier.Dense,
            units > 0 ? UiStyles.LabelRole.Gold : UiStyles.LabelRole.Muted);
        stats.AddChild(price);

        var count = new Label
        {
            Text = "×" + units,
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        // 格子是米黄按钮底色，数量用深色才不糊；0 库存压灰但仍可读。
        UiStyles.ApplyLabel(
            count,
            UiStyles.LabelTier.Dense,
            units > 0 ? UiStyles.LabelRole.Ink : UiStyles.LabelRole.Muted);
        stats.AddChild(count);
        _priceLabels[definition.Id] = price;
        _countLabels[definition.Id] = count;
        return button;
    }

    private static string PriceText(Entry entry) => entry.UnitPrice + "金";

    private static void ClearChildren(Node parent)
    {
        foreach (Node child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }

    private readonly struct Entry
    {
        public Entry(CropDef definition, int units, long unitPrice)
        {
            Definition = definition;
            Units = units;
            UnitPrice = unitPrice;
        }

        public CropDef Definition { get; }

        public int Units { get; }

        public long UnitPrice { get; }
    }
}
