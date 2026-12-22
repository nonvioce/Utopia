using System.Collections.Generic;
using Funfun.Game.Sim;
using Funfun.Sim;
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

    [Signal]
    public delegate void ItemDetailRequestedEventHandler(string itemId);

    [Signal]
    public delegate void NextStepRequestedEventHandler(string target);

    private sealed class Row
    {
        public HBoxContainer Parent = null!;
        public string ItemId = string.Empty;
        public string NameText = string.Empty;
        public long Cost;
        public Label Name = null!;
        public Label Effect = null!;
        public Label Description = null!;
        public Label Hold = null!;
        public Label Price = null!;
        public Button Buy = null!;
        public Button Use = null!;
        public Button UseAt = null!;
        public Button Detail = null!;
    }

    private const string NoTargetText = "未选中地块";
    private const float FilterRowHeight = 56f;

    /// <summary>排序档：默认（内容表原序）、名称、单价升序、单价降序。</summary>
    public const string SortDefault = "";

    public const string SortName = "name";

    public const string SortPriceAsc = "priceAsc";

    public const string SortPriceDesc = "priceDesc";

    private readonly List<Row> _rows = new();
    private readonly ButtonGroup _filterGroup = new() { AllowUnpress = false };
    private readonly List<Button> _filterButtons = new();
    private readonly List<string> _filterKeys = new();
    private Label _title = null!;
    private Label _goldLabel = null!;
    private Label _targetLabel = null!;
    private VBoxContainer _rowBox = null!;
    private HBoxContainer _filterRow = null!;
    private Label _guidance = null!;
    private LineEdit _searchEdit = null!;
    private Button _searchClear = null!;
    private EmptyState _searchEmpty = null!;
    private EmptyState _filterEmpty = null!;
    private SimHost? _host;
    private long _gold;
    private int _targetPlot;
    private string _search = string.Empty;
    private bool _searchEmptyActive;
    private string _filter = string.Empty;
    private bool _filterEmptyActive;
    private int _searchMatchCount;
    private Button _sortButton = null!;
    private string _sort = string.Empty;

    public int RowCount => _rows.Count;

    public int VisibleRowCount
    {
        get
        {
            int visible = 0;
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].Parent.Visible)
                {
                    visible++;
                }
            }

            return visible;
        }
    }

    /// <summary>归一后的搜索词（Trim + ToLowerInvariant）；smoke 断言。</summary>
    public string ActiveSearch => _search;

    /// <summary>搜索框原始文本（LineEdit.Text）；smoke 断言。</summary>
    public string SearchText => _searchEdit?.Text ?? string.Empty;

    /// <summary>搜索词非空且无可见行时的搜索空态标记。</summary>
    public bool SearchEmpty => _searchEmptyActive;

    /// <summary>搜索空态节点当前是否显示。</summary>
    public bool SearchEmptyVisible => _searchEmpty is not null && _searchEmpty.Visible;

    public string SearchEmptyText => _searchEmpty?.MessageText ?? string.Empty;

    public string SearchEmptyActionText => _searchEmpty?.ActionText ?? string.Empty;

    public LineEdit SearchFieldNode => _searchEdit;

    public Button SearchClearButtonNode => _searchClear;

    public bool RowVisible(string itemId) => FindRow(itemId)?.Parent.Visible ?? false;

    /// <summary>当前道具类型筛选；空字符串表示「全部」，"water" / "work" / "price" / "quantity" 对应四种 ItemKind。</summary>
    public string Filter => _filter;

    /// <summary>类型筛选按钮数（全部 + 内容表里实际出现过的类型）。</summary>
    public int FilterTabCount => _filterButtons.Count;

    public HBoxContainer FilterRowNode => _filterRow;

    public string FilterButtonTextAt(int index) =>
        index >= 0 && index < _filterButtons.Count ? _filterButtons[index].Text : string.Empty;

    public bool FilterButtonPressedAt(int index) =>
        index >= 0 && index < _filterButtons.Count && _filterButtons[index].ButtonPressed;

    public Button FilterButtonNodeAt(int index) =>
        index >= 0 && index < _filterButtons.Count ? _filterButtons[index] : null!;

    /// <summary>类型筛选后无可见行（且名称有命中）时的筛选空态标记。</summary>
    public bool FilterEmpty => _filterEmptyActive;

    /// <summary>类型筛选空态节点当前是否显示。</summary>
    public bool FilterEmptyVisible => _filterEmpty is not null && _filterEmpty.Visible;

    public string FilterEmptyText => _filterEmpty?.MessageText ?? string.Empty;

    public string FilterEmptyActionText => _filterEmpty?.ActionText ?? string.Empty;

    public Button FilterEmptyActionNode =>
        _filterEmpty?.GetNodeOrNull<Button>("Action")!;

    /// <summary>最近一次 Refresh 只按名称命中的行数（不含类型筛选）。</summary>
    public int SearchMatchCount => _searchMatchCount;

    /// <summary>当前排序档（"" / "name" / "priceAsc" / "priceDesc"）；smoke 断言。</summary>
    public string Sort => _sort;

    /// <summary>排序按钮当前文案；smoke/fontcheck 断言。</summary>
    public string SortLabel => _sortButton?.Text ?? string.Empty;

    /// <summary>排序按钮节点（smoke/fontcheck 检查矩形与信号用）。</summary>
    public Button SortButtonNode => _sortButton;

    /// <summary>视觉第 index 位（从 0 起）的道具 Id；越界或该位不是行节点返回空串。</summary>
    public string ItemRowIdAt(int index)
    {
        if (_rowBox is null || index < 0 || index >= _rowBox.GetChildCount())
        {
            return string.Empty;
        }

        Node child = _rowBox.GetChild(index);
        for (int i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].Parent == child)
            {
                return _rows[i].ItemId;
            }
        }

        return string.Empty;
    }

    public override void _Ready()
    {
        _title = GetNode<Label>("ItemHeader/ItemTitle");
        _goldLabel = GetNode<Label>("ItemHeader/ItemGold");
        _targetLabel = GetNode<Label>("ItemHeader/ItemTarget");
        _rowBox = GetNode<VBoxContainer>("ItemScroll/ItemRows");
        _filterRow = GetNode<HBoxContainer>("ItemFilterRow");
        _searchEdit = GetNode<LineEdit>("ItemSearchRow/ItemSearchEdit");
        _searchClear = GetNode<Button>("ItemSearchRow/ItemSearchClearButton");
        _guidance = PanelChrome.AddGuidance(this);
        _searchEdit.TextChanged += OnSearchChanged;
        _searchEdit.TextSubmitted += OnSearchSubmitted;
        _searchClear.Pressed += ClearSearch;
        SetTargetPlot(_targetPlot);
    }

    public void Bind(SimHost host)
    {
        _host = host;
        _search = string.Empty;
        _searchEmptyActive = false;
        _filter = string.Empty;
        _searchMatchCount = 0;
        _filterEmptyActive = false;
        _sort = string.Empty;
        if (_searchEdit.Text.Length > 0)
        {
            _searchEdit.Text = string.Empty;
        }

        if (_searchEmpty is null)
        {
            _searchEmpty = PanelChrome.MakeEmptyState(
                "bag",
                "没有匹配的道具",
                "清除搜索",
                ClearSearch);
            _searchEmpty.Name = "EmptyStateSearch";
            AddChild(_searchEmpty);
        }

        if (_filterEmpty is null)
        {
            _filterEmpty = PanelChrome.MakeEmptyState(
                "bag",
                "这一类的道具还没有",
                "看全部",
                ResetFilterToAll);
            _filterEmpty.Name = "EmptyStateFilter";
            AddChild(_filterEmpty);
        }

        _searchEmpty.Visible = false;
        _filterEmpty.Visible = false;
        BuildRows();
        BuildFilterButtons();
        SyncSortButton();
        ApplyStyles();
        Refresh();
    }

    /// <summary>切到指定道具类型筛选档（"" / "water" / "work" / "price" / "quantity"，其余归一为 ""）。</summary>
    public void SetFilter(string key)
    {
        key ??= string.Empty;
        if (key != "water" && key != "work" && key != "price" && key != "quantity")
        {
            key = string.Empty;
        }

        if (key == _filter)
        {
            SyncFilterButtons();
            return;
        }

        _filter = key;
        SyncFilterButtons();
        Refresh();
    }

    /// <summary>类型筛选复位回「全部」，不清搜索词。</summary>
    public void ResetFilterToAll() => SetFilter(string.Empty);

    /// <summary>走某个类型筛选按钮的 Pressed 真实信号链路。</summary>
    public void PressFilter(int index)
    {
        if (index < 0 || index >= _filterButtons.Count)
        {
            return;
        }

        _filterButtons[index].EmitSignal(Button.SignalName.Pressed);
    }

    /// <summary>走筛选空态「看全部」按钮的 Pressed 真实信号链路。</summary>
    public void PressFilterEmptyAction()
    {
        FilterEmptyActionNode?.EmitSignal(Button.SignalName.Pressed);
    }

    /// <summary>四档循环：默认 → 名称 → 单价↑ → 单价↓ → 默认。</summary>
    public void CycleSort()
    {
        string next = _sort switch
        {
            SortDefault => SortName,
            SortName => SortPriceAsc,
            SortPriceAsc => SortPriceDesc,
            _ => SortDefault,
        };
        SetSort(next);
    }

    /// <summary>
    /// 切换排序档：只改 _rowBox 子节点顺序，保留搜索 / 筛选 / 行文案与可用性；
    /// 空值或未知模式归一为默认（内容表原序）。
    /// </summary>
    public void SetSort(string? sort)
    {
        string normalized = NormalizeSort(sort);
        if (normalized == _sort)
        {
            SyncSortButton();
            return;
        }

        _sort = normalized;
        SyncSortButton();
        Refresh();
    }

    /// <summary>排序键归一：Trim + 小写；仅 name / priceasc / pricedesc 有效，其余一律默认。</summary>
    private static string NormalizeSort(string? sort)
    {
        string key = (sort ?? string.Empty).Trim().ToLowerInvariant();
        return key switch
        {
            "name" => SortName,
            "priceasc" => SortPriceAsc,
            "pricedesc" => SortPriceDesc,
            _ => SortDefault,
        };
    }

    private void SyncSortButton()
    {
        if (_sortButton is null)
        {
            return;
        }

        string label = _sort switch
        {
            SortName => "名称",
            SortPriceAsc => "单价↑",
            SortPriceDesc => "单价↓",
            _ => "默认",
        };
        string text = "排序：" + label;
        if (_sortButton.Text != text)
        {
            _sortButton.Text = text;
        }
    }

    /// <summary>
    /// 行全序比较：最终用原内容索引 ia.CompareTo(ib) 兜底，保证等值行顺序确定；
    /// 只读内容表既有 Name / Price，不重算任何规则数值。
    /// </summary>
    private int CompareRows(int ia, int ib)
    {
        Row left = _rows[ia];
        Row right = _rows[ib];
        int primary = _sort switch
        {
            SortName => string.CompareOrdinal(
                left.NameText.ToLowerInvariant(),
                right.NameText.ToLowerInvariant()),
            SortPriceAsc => left.Cost.CompareTo(right.Cost),
            SortPriceDesc => right.Cost.CompareTo(left.Cost),
            _ => 0,
        };
        if (primary != 0)
        {
            return primary;
        }

        if (_sort == SortName)
        {
            int nameTie = string.CompareOrdinal(left.NameText, right.NameText);
            if (nameTie != 0)
            {
                return nameTie;
            }
        }

        return ia.CompareTo(ib);
    }

    /// <summary>按 _sort 重排 _rowBox 子节点顺序；_rows 保持内容表原序，不重建行、不动可见性。</summary>
    private void ApplySortOrder()
    {
        if (_rowBox is null || _rows.Count == 0)
        {
            return;
        }

        var order = new List<int>(_rows.Count);
        for (int i = 0; i < _rows.Count; i++)
        {
            order.Add(i);
        }

        order.Sort(CompareRows);
        for (int pos = 0; pos < order.Count; pos++)
        {
            _rowBox.MoveChild(_rows[order[pos]].Parent, pos);
        }
    }

    private void BuildFilterButtons()
    {
        if (_sortButton is not null)
        {
            _filterRow.RemoveChild(_sortButton);
            _sortButton.QueueFree();
            _sortButton = null!;
        }

        for (int i = 0; i < _filterButtons.Count; i++)
        {
            Button old = _filterButtons[i];
            _filterRow.RemoveChild(old);
            old.QueueFree();
        }

        _filterButtons.Clear();
        _filterKeys.Clear();
        AddFilterButton(string.Empty, KindLabel(string.Empty), 88f);
        ItemKind[] kinds =
        {
            ItemKind.Water,
            ItemKind.Work,
            ItemKind.Price,
            ItemKind.Quantity,
        };
        IContentTable<ItemDef> items = _host?.Simulation.Content.Items!;
        for (int k = 0; k < kinds.Length; k++)
        {
            bool present = false;
            if (items is not null)
            {
                for (int handle = 0; handle < items.Count; handle++)
                {
                    if (items[handle].Kind == kinds[k])
                    {
                        present = true;
                        break;
                    }
                }
            }

            if (!present)
            {
                continue;
            }

            string key = KindKey(kinds[k]);
            AddFilterButton(key, KindLabel(key), 112f);
        }

        if (_filterButtons.Count > 0)
        {
            _filterButtons[0].ButtonPressed = true;
        }

        _sortButton = new TouchTarget
        {
            Name = "ItemSortButton",
            Text = "排序：默认",
            CustomMinimumSize = new Vector2(170f, FilterRowHeight),
            ClipText = true,
        };
        UiStyles.ApplyCompactButtonStyle(_sortButton);
        _sortButton.Pressed += CycleSort;
        _filterRow.AddChild(_sortButton);
        SyncSortButton();
    }

    private void AddFilterButton(string key, string label, float width)
    {
        var button = new TouchTarget
        {
            Name = "ItemFilterButton" + _filterButtons.Count,
            Text = label,
            ToggleMode = true,
            ButtonGroup = _filterGroup,
            CustomMinimumSize = new Vector2(width, FilterRowHeight),
            ClipText = true,
        };
        UiStyles.ApplyCompactButtonStyle(button);
        button.Pressed += () => SetFilter(key);
        _filterRow.AddChild(button);
        _filterButtons.Add(button);
        _filterKeys.Add(key);
    }

    private void SyncFilterButtons()
    {
        for (int i = 0; i < _filterButtons.Count; i++)
        {
            bool pressed = _filterKeys[i] == _filter;
            if (_filterButtons[i].ButtonPressed != pressed)
            {
                _filterButtons[i].ButtonPressed = pressed;
            }
        }
    }

    private static string KindKey(ItemKind kind) => kind switch
    {
        ItemKind.Water => "water",
        ItemKind.Work => "work",
        ItemKind.Price => "price",
        ItemKind.Quantity => "quantity",
        _ => string.Empty,
    };

    private static string KindLabel(string key) => key switch
    {
        "water" => "浇水",
        "work" => "工量",
        "price" => "加价",
        "quantity" => "增产",
        _ => "全部",
    };

    /// <summary>按道具名搜索：归一后值变化才刷新；只改表现层可见性，不写盘、不发命令。</summary>
    public void SetSearch(string text)
    {
        string raw = text ?? string.Empty;
        _searchEdit.Text = raw;
        SyncSearchFrom(raw);
    }

    /// <summary>清空搜索词（等同输入空串），走 SetSearch 同一刷新路径。</summary>
    public void ClearSearch() => SetSearch(string.Empty);

    /// <summary>走搜索清除按钮 Pressed 真实信号链路清空搜索。</summary>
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
        UiStyles.ApplyLabel(_title, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_goldLabel, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_targetLabel, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Muted);
        UiStyles.ApplyCompactButtonStyle(_searchClear);
        for (int i = 0; i < _filterButtons.Count; i++)
        {
            UiStyles.ApplyCompactButtonStyle(_filterButtons[i]);
        }

        if (_sortButton is not null)
        {
            UiStyles.ApplyCompactButtonStyle(_sortButton);
        }

        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            UiStyles.ApplyLabel(row.Name, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);
            UiStyles.ApplyLabel(row.Effect, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Gold);
            UiStyles.ApplyLabel(row.Description, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Muted);
            UiStyles.ApplyLabel(row.Hold, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);
            UiStyles.ApplyLabel(row.Price, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Muted);
            UiStyles.ApplyCompactButtonStyle(row.Detail);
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
        _searchMatchCount = 0;
        string guidance = string.Empty;
        int bestPriority = int.MaxValue;
        void Consider(CommandResult check, string? text = null)
        {
            if (check.IsSuccess || !CommandErrorText.NeedsGuidance(check.Error))
            {
                return;
            }

            int priority = CommandErrorText.GuidancePriority(check.Error);
            if (priority > bestPriority || (priority == bestPriority && guidance.Length > 0))
            {
                return;
            }

            bestPriority = priority;
            guidance = text ?? CommandErrorText.Guidance(check);
        }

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
                bool missingNameMatched = MatchesName(string.Empty, _search);
                if (missingNameMatched)
                {
                    _searchMatchCount++;
                }

                row.Parent.Visible = missingNameMatched && _filter.Length == 0;
                continue;
            }

            int units = _host.Simulation.Rules.Inventory.CountItems(handle);
            bool nameMatched = MatchesName(definition.Name ?? string.Empty, _search);
            if (nameMatched)
            {
                _searchMatchCount++;
            }

            string kindKey = KindKey(definition.Kind);
            row.Parent.Visible = nameMatched && (_filter.Length == 0 || kindKey == _filter);
            row.Name.Text = definition.Name;
            row.Effect.Text = EffectLabel(definition);
            row.Description.Text = definition.Description;
            row.Hold.Text = definition.HaveMax > 0
                ? "持有 " + units + "/" + definition.HaveMax
                : "持有 " + units;
            row.Price.Text = "单价 " + definition.Price;
            CommandResult buyCheck = _host.ValidateBuyItem(definition.Id);
            row.Buy.Disabled = !buyCheck.IsSuccess;
            Consider(buyCheck);
            CommandResult useCheck = _host.ValidateUseItem(definition.Id);
            row.Use.Disabled = !useCheck.IsSuccess;
            Consider(useCheck);
            if (_targetPlot == 0)
            {
                row.UseAt.Disabled = true;
                Consider(CommandResult.Fail(CommandError.NotAPlot), "先在田里选中一块土地，再用在此地块");
            }
            else
            {
                CommandResult useAtCheck = _host.ValidateUseItemAt(definition.Id, _targetPlot);
                row.UseAt.Disabled = !useAtCheck.IsSuccess;
                Consider(useAtCheck);
            }
        }

        ApplySortOrder();
        bool searchEmpty = _rows.Count > 0
            && _search.Length > 0
            && _searchMatchCount == 0;
        _searchEmptyActive = searchEmpty;
        _filterEmptyActive = _rows.Count > 0
            && _searchMatchCount > 0
            && VisibleRowCount == 0;
        if (_searchEmpty is not null)
        {
            _searchEmpty.Visible = searchEmpty;
        }

        if (_filterEmpty is not null)
        {
            _filterEmpty.Visible = !searchEmpty && _filterEmptyActive;
        }

        PanelChrome.SetGuidance(_guidance, guidance);
    }

    public string GuidanceText => _guidance.Text;

    public bool GuidanceVisible => _guidance.Visible;

    public bool BuyEnabled(string itemId) => FindRow(itemId)?.Buy.Disabled == false;

    public bool UseEnabled(string itemId) => FindRow(itemId)?.Use.Disabled == false;

    public bool UseAtEnabled(string itemId) => FindRow(itemId)?.UseAt.Disabled == false;

    public bool ItemDetailEnabled(string itemId) => FindRow(itemId) is not null;

    public void PressItemDetail(string itemId)
    {
        Row? row = FindRow(itemId);
        if (row is not null)
        {
            EmitSignal(SignalName.ItemDetailRequested, row.ItemId);
        }
    }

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
            Row row = MakeRow(items[handle]);
            _rows.Add(row);
            _rowBox.AddChild(row.Parent);
        }

        if (items.Count == 0)
        {
            _rowBox.AddChild(PanelChrome.MakeEmptyState(
                "bag",
                "商店还没有上架道具",
                "去种地",
                () => EmitSignal(SignalName.NextStepRequested, "seeds")));
        }
    }

    private Row MakeRow(ItemDef definition)
    {
        string itemId = definition.Id;
        var parent = new HBoxContainer
        {
            CustomMinimumSize = new Vector2(0, 32),
        };
        parent.AddThemeConstantOverride("separation", 8);

        var row = new Row
        {
            ItemId = itemId,
            NameText = definition.Name ?? string.Empty,
            Cost = definition.Price,
            Name = MakeLabel(120, 20),
            Effect = MakeLabel(110, 16),
            Description = MakeLabel(0, 16),
            Hold = MakeLabel(100, 18),
            Price = MakeLabel(90, 18),
            Detail = MakeButton("详情", 96),
            Buy = MakeButton("买"),
            Use = MakeButton("用"),
            UseAt = MakeButton("用在此地块", 104),
        };
        row.Description.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        UiStyles.ApplyEllipsis(row.Description);
        UiStyles.ApplyEllipsis(row.Name);
        UiStyles.ApplyEllipsis(row.Effect);
        row.Hold.HorizontalAlignment = HorizontalAlignment.Right;
        row.Price.HorizontalAlignment = HorizontalAlignment.Right;

        parent.AddChild(row.Name);
        parent.AddChild(row.Effect);
        parent.AddChild(row.Description);
        parent.AddChild(row.Hold);
        parent.AddChild(row.Price);
        parent.AddChild(row.Detail);
        parent.AddChild(row.Buy);
        parent.AddChild(row.Use);
        parent.AddChild(row.UseAt);

        string id = itemId;
        row.Detail.Pressed += () => EmitSignal(SignalName.ItemDetailRequested, id);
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
        UiStyles.ApplyLabel(label, fontSize <= 22 ? UiStyles.LabelTier.Dense : UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        return label;
    }

    private static Button MakeButton(string text, float minWidth = 64)
    {
        return new TouchTarget
        {
            Text = text,
            CustomMinimumSize = new Vector2(minWidth, 32),
        };
    }

    private static string EffectLabel(ItemDef definition)
    {
        return ItemDetailText.EffectText(definition.Kind, definition.Value);
    }

    /// <summary>搜索词归一：两侧去空白 + 小写（不区分大小写子串匹配）。</summary>
    private static string NormalizeSearch(string? text) =>
        (text ?? string.Empty).Trim().ToLowerInvariant();

    /// <summary>道具名子串匹配：空查询全通过；内容缺失行按空名不匹配处理。</summary>
    private static bool MatchesName(string? name, string normalizedSearch)
    {
        if (normalizedSearch.Length == 0)
        {
            return true;
        }

        return (name ?? string.Empty).ToLowerInvariant()
            .Contains(normalizedSearch, StringComparison.Ordinal);
    }
}
