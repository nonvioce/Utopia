using System;
using System.Collections.Generic;
using Funfun.Game.Assets;
using Funfun.Game.Sim;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 仓库面板：库存格子、名称搜索、分类筛选（全部/作物/产物）、排序（数量/单价升降序）、选中态、估值与卖货入口。
/// 只读 Rules/Content 并发出「卖哪个、卖多少」的意图，不执行命令、不自己算价格；
/// 分类只看 CropDef.Plantable，名称匹配只读 CropDef.Name，单价只取 Rules.Price.SellValue(handle, 1)。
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
    private LineEdit _searchEdit = null!;
    private Button _searchClear = null!;
    private GridContainer _grid = null!;
    private EmptyState _emptyState = null!;
    private SimHost? _host;
    private string _cropId = string.Empty;
    private string _filter = "all";
    private string _sort = "qty";
    private string _search = string.Empty;
    private bool _searchEmpty;

    public string SelectedCropId => _cropId;

    public string ActiveFilter => _filter;

    public string ActiveSort => _sort;

    /// <summary>归一后的搜索词（Trim + ToLowerInvariant）；smoke 断言。</summary>
    public string ActiveSearch => _search;

    /// <summary>搜索框原始文本（LineEdit.Text）；smoke 断言。</summary>
    public string SearchText => _searchEdit is null ? string.Empty : _searchEdit.Text;

    /// <summary>当前空态是否由搜索无命中触发（内容空 > 搜索空 > 筛选空）。</summary>
    public bool SearchEmpty => _searchEmpty;

    public LineEdit SearchFieldNode => _searchEdit;

    public Button SearchClearButtonNode => _searchClear;

    /// <summary>当前筛选下拉显示文案；smoke 断言控件与状态一致。</summary>
    public string FilterOptionText => OptionText(_filterOption);

    /// <summary>当前排序下拉显示文案；smoke 断言控件与状态一致。</summary>
    public string SortOptionText => OptionText(_sortOption);

    /// <summary>排序下拉选项数（4：数量↓/数量↑/单价↓/单价↑）；smoke 断言。</summary>
    public int SortOptionCount => _sortOption.ItemCount;

    /// <summary>排序下拉第 index 项文案；越界返回空串。</summary>
    public string SortOptionTextAt(int index) => index >= 0 && index < _sortOption.ItemCount
        ? _sortOption.GetItemText(index)
        : string.Empty;

    /// <summary>按索引选排序下拉项并走真实 ItemSelected 信号；索引钳到 0..ItemCount-1。</summary>
    public void SelectSortOption(int index)
    {
        if (_sortOption.ItemCount <= 0)
        {
            return;
        }

        int clamped = Mathf.Clamp(index, 0, _sortOption.ItemCount - 1);
        _sortOption.Selected = clamped;
        _sortOption.EmitSignal(OptionButton.SignalName.ItemSelected, clamped);
    }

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
        _searchEdit = GetNode<LineEdit>("WarehouseSearchRow/SearchEdit");
        _searchClear = GetNode<Button>("WarehouseSearchRow/SearchClearButton");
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
        _searchEdit.TextChanged += OnSearchChanged;
        _searchEdit.TextSubmitted += OnSearchSubmitted;
        _searchClear.Pressed += ClearSearch;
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
        UiStyles.ApplyCompactButtonStyle(_searchClear);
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

    /// <summary>切换排序：qty/qtyAsc=库存数量降/升序 / price/priceAsc=规则单价降/升序；同值按另一项降序与 id 稳定兜底。</summary>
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

    /// <summary>按名称搜索：归一后值变化才刷新；只改表现层可见集合，不写盘、不发命令。</summary>
    public void SetSearch(string text)
    {
        string raw = text ?? string.Empty;
        _searchEdit.Text = raw;
        SyncSearchFrom(raw);
    }

    /// <summary>清空搜索词（等同输入空串），走 SetSearch 同一刷新路径。</summary>
    public void ClearSearch() => SetSearch(string.Empty);

    /// <summary>走 SearchClearButton.Pressed 真实信号链路清空搜索。</summary>
    public void PressSearchClear() => _searchClear.EmitSignal(Button.SignalName.Pressed);

    private void OnSearchChanged(string newText) => SyncSearchFrom(newText);

    private void OnSearchSubmitted(string newText) => SyncSearchFrom(newText);

    private void SyncSearchFrom(string? text)
    {
        string normalized = NormalizeSearch(text);
        if (normalized == _search)
        {
            return;
        }

        _search = normalized;
        Refresh();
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
            _searchEmpty = false;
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
            if (!MatchesFilter(definition, _filter) || !MatchesSearch(definition, _search))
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
        bool searchEmpty = !contentEmpty && _search.Length > 0 && entries.Count == 0;
        bool filterEmpty = !contentEmpty && !searchEmpty && entries.Count == 0;
        bool empty = contentEmpty || searchEmpty || filterEmpty;
        _searchEmpty = searchEmpty;
        _grid.Visible = !empty;
        ConfigureEmptyState(contentEmpty, searchEmpty, filterEmpty);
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

}
