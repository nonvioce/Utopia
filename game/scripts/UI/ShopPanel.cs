using System;
using System.Collections.Generic;
using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 动物商店：遍历 Content.Animals 生成价目，只读 Rules 的已养数，
/// 按钮可用性走 SimHost.CanBuyAnimal；购买意图交给 HUD/Main，不自己算价格或数量。
/// </summary>
public partial class ShopPanel : PanelContainer
{
    /// <summary>固定面板高度（设计像素）：与信息面板一致，底部停靠、不挤压操作栏。</summary>
    public const float PanelHeight = 452f;

    private const float FilterRowHeight = 56f;
    private const float SearchRowHeight = 56f;

    [Signal]
    public delegate void BuyRequestedEventHandler(string animalId);

    [Signal]
    public delegate void AnimalDetailRequestedEventHandler(string animalId);

    [Signal]
    public delegate void CloseRequestedEventHandler();

    [Signal]
    public delegate void NextStepRequestedEventHandler(string target);

    private sealed class Row
    {
        public string AnimalId = string.Empty;
        public int AnimalHandle;
        public HBoxContainer Root = null!;
        public string Name = string.Empty;
        public bool NameMatched;
        public bool CanBuy;
        public Label Info = null!;
        public Button Buy = null!;
        public Button Detail = null!;
        public Label Count = null!;
    }

    private readonly List<Row> _rows = new();
    private readonly ButtonGroup _filterGroup = new() { AllowUnpress = false };
    private readonly List<Button> _filterButtons = new();
    private readonly List<string> _filterKeys = new();
    private Tween? _slideTween;
    private bool _shown;
    private Label _title = null!;
    private Label _goldLabel = null!;
    private VBoxContainer _rowBox = null!;
    private EmptyState _emptyState = null!;
    private HBoxContainer _filterRow = null!;
    private HBoxContainer _searchRow = null!;
    private LineEdit _searchEdit = null!;
    private Button _searchClear = null!;
    private EmptyState _searchEmpty = null!;
    private EmptyState _filterEmpty = null!;
    private string _filter = string.Empty;
    private bool _filterEmptyActive;
    private string _search = string.Empty;
    private bool _searchEmptyActive;
    private int _searchMatchCount;
    private int _visibleRows;
    private Label _guidance = null!;
    private Button _closeButton = null!;
    private SimHost? _host;
    private long _gold;

    public bool IsOpen => _shown;

    public int RowCount => _rows.Count;

    /// <summary>归一后的名称搜索词（Trim + ToLowerInvariant）；smoke 断言。</summary>
    public string Search => _search;

    /// <summary>搜索框原始文本（LineEdit.Text）；smoke 断言。</summary>
    public string SearchText => _searchEdit?.Text ?? string.Empty;

    /// <summary>最近一次 Refresh 按名称命中的行数（只看 AnimalDef.Name）。</summary>
    public int SearchMatchCount => _searchMatchCount;

    /// <summary>最近一次 Refresh 后名称命中且筛选通过的可见行数（Σ row.Root.Visible）。</summary>
    public int VisibleRowCount => _visibleRows;

    public bool RowVisible(string animalId) =>
        FindAnimalRow(animalId)?.Root.Visible ?? false;

    /// <summary>当前状态筛选；空字符串表示「全部」，"canBuy" 可买，"blocked" 不可买。</summary>
    public string Filter => _filter;

    /// <summary>状态筛选按钮数（全部 / 可买 / 不可买）。</summary>
    public int FilterTabCount => _filterButtons.Count;

    public HBoxContainer FilterRowNode => _filterRow;

    public string FilterButtonTextAt(int index) =>
        index >= 0 && index < _filterButtons.Count ? _filterButtons[index].Text : string.Empty;

    public bool FilterButtonPressedAt(int index) =>
        index >= 0 && index < _filterButtons.Count && _filterButtons[index].ButtonPressed;

    public Button FilterButtonNodeAt(int index) =>
        index >= 0 && index < _filterButtons.Count ? _filterButtons[index] : null!;

    /// <summary>状态筛选后无可见行（且内容表非空）时的筛选空态标记。</summary>
    public bool FilterEmpty => _filterEmptyActive;

    /// <summary>状态筛选空态节点当前是否显示。</summary>
    public bool FilterEmptyVisible => _filterEmpty is not null && _filterEmpty.Visible;

    public string FilterEmptyText => _filterEmpty?.MessageText ?? string.Empty;

    public string FilterEmptyActionText => _filterEmpty?.ActionText ?? string.Empty;

    public Button FilterEmptyActionNode =>
        _filterEmpty?.GetNodeOrNull<Button>("Action")!;

    public bool BuyEnabled(string animalId) =>
        FindAnimalRow(animalId) is Row r && !r.Buy.Disabled;

    public string RowInfoText(string animalId) =>
        FindAnimalRow(animalId)?.Info.Text ?? string.Empty;

    /// <summary>名称搜索非空且无命中行时的搜索空态标记。</summary>
    public bool SearchEmpty => _searchEmptyActive;

    /// <summary>搜索空态节点当前是否显示。</summary>
    public bool SearchEmptyVisible => _searchEmpty is not null && _searchEmpty.Visible;

    public string SearchEmptyText => _searchEmpty?.MessageText ?? string.Empty;

    public string SearchEmptyActionText => _searchEmpty?.ActionText ?? string.Empty;

    public Button SearchEmptyActionNode =>
        _searchEmpty?.GetNodeOrNull<Button>("Action")!;

    public LineEdit SearchFieldNode => _searchEdit;

    public Button SearchClearButtonNode => _searchClear;

    public HBoxContainer SearchRowNode => _searchRow;

    public override void _Ready()
    {
        _title = GetNode<Label>("ShopVBox/HeaderRow/ShopTitle");
        _goldLabel = GetNode<Label>("ShopVBox/HeaderRow/ShopGoldLabel");
        _closeButton = GetNode<Button>("ShopVBox/HeaderRow/ShopCloseButton");
        _filterRow = GetNode<HBoxContainer>("ShopVBox/ShopFilterRow");
        _searchRow = GetNode<HBoxContainer>("ShopVBox/ShopSearchRow");
        _searchEdit = GetNode<LineEdit>("ShopVBox/ShopSearchRow/ShopSearchEdit");
        _searchClear = GetNode<Button>("ShopVBox/ShopSearchRow/ShopSearchClearButton");
        _rowBox = GetNode<VBoxContainer>("ShopVBox/ShopScroll/ShopRows");
        _guidance = PanelChrome.AddGuidance((VBoxContainer)_title.GetParent().GetParent());
        _emptyState = PanelChrome.MakeEmptyState(
            "gift",
            "商店今天没有可卖的动物",
            "去种地",
            () => EmitSignal(SignalName.NextStepRequested, "seeds"));
        _emptyState.Visible = false;
        _rowBox.AddChild(_emptyState);
        _searchEmpty = PanelChrome.MakeEmptyState(
            "gift",
            "没有匹配的条目",
            "清除搜索",
            ClearSearch);
        _searchEmpty.Name = "EmptyStateSearch";
        _searchEmpty.Visible = false;
        AddChild(_searchEmpty);
        Modulate = new Color(1f, 1f, 1f, 0f);
        _closeButton.Pressed += () => EmitSignal(SignalName.CloseRequested);
        _searchEdit.TextChanged += OnSearchChanged;
        _searchEdit.TextSubmitted += OnSearchSubmitted;
        _searchClear.Pressed += ClearSearch;
    }

    public void Bind(SimHost host)
    {
        _host = host;
        _filter = string.Empty;
        _filterEmptyActive = false;
        _visibleRows = 0;
        _search = string.Empty;
        _searchEmptyActive = false;
        _searchMatchCount = 0;
        if (_searchEdit is not null && _searchEdit.Text.Length > 0)
        {
            _searchEdit.Text = string.Empty;
        }

        if (_filterEmpty is null)
        {
            _filterEmpty = PanelChrome.MakeEmptyState(
                "gift",
                "这一类还没有条目",
                "看全部",
                ResetFilterToAll);
            _filterEmpty.Name = "EmptyStateFilter";
            AddChild(_filterEmpty);
        }

        _filterEmpty.Visible = false;
        BuildRows();
        BuildFilterButtons();
        SyncFilterButtons();
        Refresh();
    }

    /// <summary>HUD 主题统一入口：标题、金币与关闭按钮。</summary>
    public void ApplyStyles()
    {
        UiStyles.ApplyPanelChrome(_title, _goldLabel, _closeButton);
        UiStyles.ApplyCompactButtonStyle(_searchClear);
        for (int i = 0; i < _filterButtons.Count; i++)
        {
            UiStyles.ApplyCompactButtonStyle(_filterButtons[i]);
        }
    }

    /// <summary>切到指定状态筛选档（"" / "canBuy" / "blocked"，其余归一为 ""）。</summary>
    public void SetFilter(string? key)
    {
        key ??= string.Empty;
        if (key != "canBuy" && key != "blocked")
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

    /// <summary>状态筛选复位回「全部」。</summary>
    public void ResetFilterToAll() => SetFilter(string.Empty);

    /// <summary>走某个筛选按钮的 Pressed 真实信号链路。</summary>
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

    private void BuildFilterButtons()
    {
        if (_filterButtons.Count > 0)
        {
            return;
        }

        AddFilterButton(string.Empty, "全部", 88f);
        AddFilterButton("canBuy", "可买", 120f);
        AddFilterButton("blocked", "不可买", 144f);
        _filterButtons[0].ButtonPressed = true;
    }

    private void AddFilterButton(string key, string label, float width)
    {
        var button = new TouchTarget
        {
            Name = "ShopFilterButton" + _filterButtons.Count,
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

    private bool RowMatchesFilter(Row row) =>
        _filter.Length == 0
        || (_filter == "canBuy" && row.CanBuy)
        || (_filter == "blocked" && !row.CanBuy);

    /// <summary>按名称搜索：归一后值变化才刷新；只改表现层可见性，不写盘、不发命令。</summary>
    public void SetSearch(string text)
    {
        string raw = text ?? string.Empty;
        if (_searchEdit is not null)
        {
            _searchEdit.Text = raw;
        }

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

    /// <summary>搜索词归一：两侧去空白 + 小写（不区分大小写子串匹配）。</summary>
    private static string NormalizeSearch(string? text) =>
        (text ?? string.Empty).Trim().ToLowerInvariant();

    /// <summary>动物名称子串匹配：空查询全通过；内容缺失行按空名不匹配处理。</summary>
    private static bool MatchesName(string? name, string normalizedSearch) =>
        normalizedSearch.Length == 0
        || (name ?? string.Empty).ToLowerInvariant()
            .Contains(normalizedSearch, StringComparison.Ordinal);

    public void SetGold(long gold)
    {
        _gold = gold;
        _goldLabel.Text = "金币 " + gold;
    }

    /// <summary>刷新已养数与按钮可用性；金币数值只显示，不参与任何规则判断。</summary>
    public void Refresh()
    {
        if (_host is null)
        {
            return;
        }

        _goldLabel.Text = "金币 " + _gold;
        string guidance = string.Empty;
        _searchMatchCount = 0;
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            int count = _host.Simulation.Rules.Production.AnimalCount(row.AnimalHandle);
            row.Count.Text = "已养 " + count;
            CommandResult check = _host.ValidateBuyAnimal(row.AnimalId);
            row.Buy.Disabled = !check.IsSuccess;
            row.CanBuy = check.IsSuccess;
            if (!check.IsSuccess
                && guidance.Length == 0
                && CommandErrorText.NeedsGuidance(check.Error))
            {
                guidance = check.Error == CommandError.NoFreeCell
                    ? "畜栏已满（满仓），先收获或扩建"
                    : CommandErrorText.Guidance(check);
            }

            bool nameMatched = MatchesName(row.Name, _search);
            row.NameMatched = nameMatched;
            if (nameMatched)
            {
                _searchMatchCount++;
            }

            row.Root.Visible = nameMatched && RowMatchesFilter(row);
        }

        int visible = 0;
        for (int i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].Root.Visible)
            {
                visible++;
            }
        }

        _visibleRows = visible;
        _emptyState.Visible = _rows.Count == 0;
        bool searchEmpty = _rows.Count > 0
            && _search.Length > 0
            && _searchMatchCount == 0;
        _searchEmptyActive = searchEmpty;
        _filterEmptyActive = _rows.Count > 0
            && _searchMatchCount > 0
            && _visibleRows == 0;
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

    /// <summary>0.15 秒下滑淡出，结束后才真正隐藏。</summary>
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
            if (child == _emptyState)
            {
                continue;
            }

            _rowBox.RemoveChild(child);
            child.QueueFree();
        }

        _rows.Clear();
        if (_host is null)
        {
            return;
        }

        IContentTable<AnimalDef> animals = _host.Simulation.Content.Animals;
        for (int i = 0; i < animals.Count; i++)
        {
            AnimalDef definition = animals[i];
            _rowBox.AddChild(MakeRow(definition, i));
        }

        _rowBox.MoveChild(_emptyState, _rowBox.GetChildCount() - 1);
    }

    private HBoxContainer MakeRow(AnimalDef definition, int handle)
    {
        var row = new HBoxContainer
        {
            CustomMinimumSize = new Vector2(0, 84),
        };
        row.AddThemeConstantOverride("separation", 8);

        var info = new Label
        {
            Text = definition.Name + " · " + ProductName(definition.Product)
                + "×" + definition.YieldUnits + " · " + definition.BuyCost + " 金",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
        };
        UiStyles.ApplyCaptionLabel(info);
        UiStyles.ApplyEllipsis(info);
        row.AddChild(info);

        var count = new Label
        {
            Text = "已养 0",
            CustomMinimumSize = new Vector2(130, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        UiStyles.ApplyCaptionLabel(count);
        row.AddChild(count);

        var detail = new TouchTarget
        {
            Text = "详情",
            CustomMinimumSize = new Vector2(96, 48),
        };
        UiStyles.ApplyCompactButtonStyle(detail);
        detail.Pressed += () => EmitSignal(SignalName.AnimalDetailRequested, definition.Id);
        row.AddChild(detail);

        var buy = new TouchTarget
        {
            Text = "购买",
            CustomMinimumSize = new Vector2(150, 72),
        };
        UiStyles.ApplyDenseButtonStyle(buy);
        buy.Pressed += () => EmitSignal(SignalName.BuyRequested, definition.Id);
        row.AddChild(buy);

        _rows.Add(new Row
        {
            AnimalId = definition.Id,
            AnimalHandle = handle,
            Root = row,
            Name = definition.Name ?? string.Empty,
            Info = info,
            Buy = buy,
            Detail = detail,
            Count = count,
        });
        return row;
    }

    private Row? FindAnimalRow(string animalId)
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].AnimalId == animalId)
            {
                return _rows[i];
            }
        }

        return null;
    }

    public bool AnimalDetailEnabled(string animalId) =>
        FindAnimalRow(animalId) is not null;

    /// <summary>smoke/演示用：走与点击「详情」按钮相同的信号链路，不受购买按钮禁用影响。</summary>
    public void PressAnimalDetail(string animalId)
    {
        if (FindAnimalRow(animalId) is null)
        {
            return;
        }

        EmitSignal(SignalName.AnimalDetailRequested, animalId);
    }

    private string ProductName(string productId)
    {
        return _host is not null
            && _host.Simulation.Content.Crops.TryGet(productId, out CropDef? crop, out _)
            && crop is not null
            ? crop.Name
            : productId;
    }
}
