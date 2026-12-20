using System;
using System.Collections.Generic;
using Funfun.Game.Assets;
using Funfun.Game.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 图鉴：只读 Content.Bibles 与 World 里的 BibleEntry，按 Rank 升序展示
/// 「已发现 N/M」与每条累计次数；发现判定与数值全部由模拟层产生，面板不自行计算。
/// </summary>
public partial class BiblePanel : PanelContainer
{
    /// <summary>固定面板高度（设计像素）：与信息/商店/委托/技能面板一致，底部停靠。</summary>
    public const float PanelHeight = 324f;

    /// <summary>分类 tab 行高（设计像素）：与日志面板一致。</summary>
    public const float FilterRowHeight = 64f;

    /// <summary>排序模式：稀有度升序（现状默认）、稀有度降序、名称序数升序。</summary>
    public const string SortRarity = "rarity";

    public const string SortRarityDesc = "rarity_desc";

    public const string SortName = "name";

    // 复用 HUD 正文金与仓库面板的灰色，不引入新配色。
    private static readonly Color TextColor = UiStyles.Ink;
    private static readonly Color MutedColor = UiStyles.Muted;

    [Signal]
    public delegate void CloseRequestedEventHandler();

    /// <summary>点「详情」只转发图鉴句柄；详情内容由 Hud 从 Content/World 读取。</summary>
    [Signal]
    public delegate void DetailRequestedEventHandler(int bibleHandle);

    [Signal]
    public delegate void NextStepRequestedEventHandler(string target);

    private sealed class Row
    {
        public int Handle;
        public string Name = string.Empty;
        public string Kind = string.Empty;
        public string Target = string.Empty;
        public bool Found;
        public Control Outer = null!;
        public Label NameLabel = null!;
        public Label KindLabel = null!;
        public Label CountLabel = null!;
        public Button DetailButton = null!;
        public TextureRect Icon = null!;
    }

    private readonly List<Row> _rows = new();
    private readonly List<Button> _filterButtons = new();
    private readonly List<string> _filterKinds = new();
    private readonly ButtonGroup _filterGroup = new() { AllowUnpress = false };
    private Tween? _slideTween;
    private bool _shown;
    private Label _title = null!;
    private Button _closeButton = null!;
    private Button _sortButton = null!;
    private Button _undiscoveredButton = null!;
    private EmptyState _filterEmpty = null!;
    private EmptyState _searchEmpty = null!;
    private LineEdit _searchEdit = null!;
    private Button _searchClear = null!;
    private HBoxContainer _filterRow = null!;
    private VBoxContainer _rowBox = null!;
    private SimHost? _host;
    private string _filter = string.Empty;
    private string _search = string.Empty;
    private string _sort = SortRarity;
    private bool _onlyUndiscovered;

    public bool IsOpen => _shown;

    public int RowCount => _rows.Count;

    /// <summary>当前分类；空字符串表示「全部」。</summary>
    public string Filter => _filter;

    /// <summary>分类 tab 数（含「全部」）。</summary>
    public int FilterTabCount => _filterButtons.Count;

    /// <summary>分类 tab 行节点（fontcheck 检查矩形用）。</summary>
    public HBoxContainer FilterRowNode => _filterRow;

    /// <summary>当前排序模式。</summary>
    public string Sort => _sort;

    /// <summary>排序按钮当前文案。</summary>
    public string SortLabel => _sortButton.Text;

    /// <summary>排序按钮节点（fontcheck 检查矩形用）。</summary>
    public Control SortButtonNode => _sortButton;

    /// <summary>当前是否只看未发现条目（纯展示过滤）。</summary>
    public bool OnlyUndiscovered => _onlyUndiscovered;

    /// <summary>「只看未发现」开关文案。</summary>
    public string UndiscoveredButtonLabel => _undiscoveredButton.Text;

    /// <summary>「只看未发现」开关当前是否按下。</summary>
    public bool UndiscoveredButtonPressed => _undiscoveredButton.ButtonPressed;

    /// <summary>「只看未发现」开关节点（fontcheck 检查矩形用）。</summary>
    public Control UndiscoveredButtonNode => _undiscoveredButton;

    /// <summary>筛选叠加后零可见行时的列表空态是否显示。</summary>
    public bool FilterEmptyVisible => _filterEmpty.Visible;

    /// <summary>筛选空态说明文案。</summary>
    public string FilterEmptyText => _filterEmpty.MessageText;

    /// <summary>归一后的搜索词（Trim + ToLowerInvariant）；smoke 断言。</summary>
    public string ActiveSearch => _search;

    /// <summary>搜索框原始文本（LineEdit.Text）；smoke 断言。</summary>
    public string SearchText => _searchEdit.Text;

    /// <summary>搜索空态说明文案。</summary>
    public string SearchEmptyText => _searchEmpty.MessageText;

    /// <summary>筛选叠加后零可见行且由搜索无命中导致时的空态是否显示。</summary>
    public bool SearchEmptyVisible => _searchEmpty.Visible;

    public LineEdit SearchFieldNode => _searchEdit;

    public Button SearchClearButtonNode => _searchClear;

    /// <summary>全表 handle 按当前展示顺序逗号拼接，不筛可见性；空表为空串。</summary>
    public string HandlesText
    {
        get
        {
            var parts = new List<string>(_rows.Count);
            for (int i = 0; i < _rows.Count; i++)
            {
                parts.Add(_rows[i].Handle.ToString());
            }

            return string.Join(",", parts);
        }
    }

    /// <summary>当前筛选下可见的行数。</summary>
    public int VisibleRowCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].Outer.Visible)
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// <summary>可见行 handle 按展示顺序逗号拼接；无可见行为空串。</summary>
    public string VisibleHandlesText
    {
        get
        {
            var parts = new List<string>();
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].Outer.Visible)
                {
                    parts.Add(_rows[i].Handle.ToString());
                }
            }

            return string.Join(",", parts);
        }
    }

    /// <summary>smoke/fontcheck 用：指定条目行当前是否可见。</summary>
    public bool RowVisible(int handle) => FindRow(handle)?.Outer.Visible ?? false;

    /// <summary>smoke 用：未发现条目的「详情」按钮必须是禁用态。</summary>
    public bool DetailButtonDisabled(int handle)
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].Handle == handle)
            {
                return _rows[i].DetailButton.Disabled;
            }
        }

        return true;
    }

    /// <summary>smoke/fontcheck 用：指定条目的分类标签文案。</summary>
    public string KindTextAt(int handle) => FindRow(handle)?.KindLabel.Text ?? string.Empty;

    /// <summary>smoke 用：指定条目分类标签的主题变体名。</summary>
    public string KindVariationAt(int handle) => FindRow(handle)?.KindLabel.ThemeTypeVariation ?? string.Empty;

    public override void _Ready()
    {
        _title = GetNode<Label>("BibleVBox/HeaderRow/BibleTitle");
        _closeButton = GetNode<Button>("BibleVBox/HeaderRow/BibleCloseButton");
        _sortButton = GetNode<Button>("BibleVBox/HeaderRow/BibleSortButton");
        _undiscoveredButton = GetNode<Button>("BibleVBox/HeaderRow/BibleUndiscoveredButton");
        _filterRow = GetNode<HBoxContainer>("BibleVBox/BibleFilterRow");
        _searchEdit = GetNode<LineEdit>("BibleVBox/BibleSearchRow/BibleSearchEdit");
        _searchClear = GetNode<Button>("BibleVBox/BibleSearchRow/BibleSearchClearButton");
        _rowBox = GetNode<VBoxContainer>("BibleVBox/BibleScroll/BibleRows");
        Modulate = new Color(1f, 1f, 1f, 0f);
        _closeButton.Pressed += () => EmitSignal(SignalName.CloseRequested);
        UiStyles.ApplyDenseButtonStyle(_sortButton);
        _sortButton.Pressed += CycleSort;
        SyncSortButton();
        UiStyles.ApplyDenseButtonStyle(_undiscoveredButton);
        _undiscoveredButton.Toggled += OnUndiscoveredToggled;
        SyncUndiscoveredButton();
        _searchEdit.TextChanged += OnSearchChanged;
        _searchEdit.TextSubmitted += OnSearchSubmitted;
        _searchClear.Pressed += ClearSearch;
    }

    public void Bind(SimHost host)
    {
        _host = host;
        _search = string.Empty;
        if (_searchEdit.Text.Length > 0)
        {
            _searchEdit.Text = string.Empty;
        }

        if (_filterEmpty is null)
        {
            _filterEmpty = PanelChrome.MakeEmptyState(
                "book",
                "这一类还没有记录",
                "看全部",
                ResetFiltersToAll);
            _rowBox.AddChild(_filterEmpty);
            _filterEmpty.Visible = false;
        }

        if (_searchEmpty is null)
        {
            _searchEmpty = PanelChrome.MakeEmptyState(
                "book",
                "没有匹配的条目",
                "清除搜索",
                ClearSearch);
            _searchEmpty.Name = "EmptyStateSearch";
            _rowBox.AddChild(_searchEmpty);
        }

        _searchEmpty.Visible = false;
        BuildRows();
        BuildFilterTabs();
        Refresh();
    }

    /// <summary>按条目定义名搜索：归一后值变化才刷新；只改表现层可见集合，不写盘、不发命令。</summary>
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

    /// <summary>
    /// 切换分类：空字符串表示「全部」。筛选只切换行显隐，不重建行、不改发现判定与标题口径。
    /// 同步按下态不触发 Pressed，避免按钮回调与 SetFilter 递归。
    /// </summary>
    public void SetFilter(string kind)
    {
        kind ??= string.Empty;
        if (kind == _filter)
        {
            SyncFilterButtons();
            return;
        }

        _filter = kind;
        SyncFilterButtons();
        Refresh();
    }

    private void OnUndiscoveredToggled(bool on) => SetOnlyUndiscovered(on);

    /// <summary>
    /// 只看未发现：独立于分类与排序的展示过滤，只切可见性，不重建行、不改发现判定与标题口径。
    /// </summary>
    public void SetOnlyUndiscovered(bool on)
    {
        if (on == _onlyUndiscovered)
        {
            SyncUndiscoveredButton();
            return;
        }

        _onlyUndiscovered = on;
        SyncUndiscoveredButton();
        Refresh();
    }

    public void ToggleOnlyUndiscovered() => SetOnlyUndiscovered(!_onlyUndiscovered);

    /// <summary>复位于「全部 + 不限发现状态」，不触碰排序。</summary>
    public void ResetFiltersToAll()
    {
        _filter = string.Empty;
        _onlyUndiscovered = false;
        SyncFilterButtons();
        SyncUndiscoveredButton();
        Refresh();
    }

    private void SyncUndiscoveredButton()
    {
        _undiscoveredButton.SetPressedNoSignal(_onlyUndiscovered);
    }

    /// <summary>三态循环：稀有度 → 稀有度↓ → 名称 → 稀有度。</summary>
    public void CycleSort()
    {
        string next = _sort switch
        {
            SortRarity => SortRarityDesc,
            SortRarityDesc => SortName,
            _ => SortRarity,
        };
        SetSort(next);
    }

    /// <summary>
    /// 切换排序：只重建展示顺序，保留筛选、发现判定、标题与详情口径；
    /// 空值或未知模式直接忽略（仅同步按钮文案）。
    /// </summary>
    public void SetSort(string sort)
    {
        if (sort != SortRarity && sort != SortRarityDesc && sort != SortName)
        {
            SyncSortButton();
            return;
        }

        if (sort == _sort)
        {
            SyncSortButton();
            return;
        }

        _sort = sort;
        SyncSortButton();
        BuildRows();
        Refresh();
    }

    private void SyncSortButton()
    {
        string label = _sort switch
        {
            SortRarityDesc => "稀有度↓",
            SortName => "名称",
            _ => "稀有度",
        };
        _sortButton.Text = "排序：" + label;
    }

    /// <summary>HUD 主题统一入口：标题与关闭按钮。</summary>
    public void ApplyStyles()
    {
        UiStyles.ApplyLabel(_title, UiStyles.LabelTier.Body, UiStyles.LabelRole.Ink);
        UiStyles.ApplyCloseButton(_closeButton);
        UiStyles.ApplyCompactButtonStyle(_searchClear);
    }

    /// <summary>重新读取条目状态；只刷新标签与图标明暗，不增删行。</summary>
    public void Refresh()
    {
        if (_host is null)
        {
            return;
        }

        int discovered = 0;
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            bool found = _host.Simulation.World.TryFind<BibleEntry>(row.Handle, out EntityId entity)
                && _host.Simulation.World.Get<BibleEntry>(entity).Discovered;
            if (!found)
            {
                row.Found = false;
                row.NameLabel.Text = "？？？";
                row.KindLabel.Text = "未发现";
                UiStyles.ApplyTag(row.KindLabel, UiStyles.TagTone.DenseMuted);
                row.CountLabel.Text = string.Empty;
                row.DetailButton.Disabled = true;
                ApplyRowColor(row, MutedColor);
                row.Icon.Modulate = new Color(1f, 1f, 1f, 0f);
                continue;
            }

            discovered++;
            BibleEntry entry = _host.Simulation.World.Get<BibleEntry>(entity);
            row.Found = true;
            row.NameLabel.Text = row.Name;
            row.KindLabel.Text = KindName(row.Kind);
            UiStyles.ApplyTag(row.KindLabel, row.Kind switch
            {
                "crop" => UiStyles.TagTone.DenseSuccess,
                "product" => UiStyles.TagTone.DenseGold,
                _ => UiStyles.TagTone.DenseMuted,
            });
            row.CountLabel.Text = "×" + entry.Count;
            row.DetailButton.Disabled = false;
            ApplyRowColor(row, TextColor);
            row.Icon.Modulate = Colors.White;
        }

        _title.Text = "图鉴 已发现 " + discovered + "/" + _rows.Count;
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            row.Outer.Visible = MatchesRow(row, _filter, _search, _onlyUndiscovered);
        }

        bool anyVisible = VisibleRowCount > 0;
        bool searchEmpty = _rows.Count > 0 && !anyVisible && _search.Length > 0;
        bool filterEmpty = _rows.Count > 0 && !anyVisible && _search.Length == 0;
        _searchEmpty.Visible = searchEmpty;
        _filterEmpty.Visible = filterEmpty;
    }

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
            if (child == _filterEmpty || child == _searchEmpty)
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

        IContentTable<BibleDef> bibles = _host.Simulation.Content.Bibles;
        var order = new List<int>(bibles.Count);
        for (int handle = 0; handle < bibles.Count; handle++)
        {
            order.Add(handle);
        }

        // 展示顺序：稀有度升序 / 稀有度降序 / 名称序数升序；同键按 id 序数，保证每次构建顺序稳定。
        order.Sort((a, b) =>
        {
            BibleDef left = bibles[a];
            BibleDef right = bibles[b];
            int primary = _sort switch
            {
                SortRarityDesc => right.Rank.CompareTo(left.Rank),
                SortName => string.CompareOrdinal(
                    left.Name ?? string.Empty,
                    right.Name ?? string.Empty),
                _ => left.Rank.CompareTo(right.Rank),
            };
            return primary != 0
                ? primary
                : string.CompareOrdinal(left.Id, right.Id);
        });

        for (int i = 0; i < order.Count; i++)
        {
            _rowBox.AddChild(MakeRow(order[i], bibles[order[i]]));
        }

        if (order.Count == 0)
        {
            _rowBox.AddChild(PanelChrome.MakeEmptyState(
                "book",
                "图鉴还没有条目",
                "去种地",
                () => EmitSignal(SignalName.NextStepRequested, "seeds")));
        }

        if (_filterEmpty is not null)
        {
            _rowBox.MoveChild(_filterEmpty, _rowBox.GetChildCount() - 1);
        }

        if (_searchEmpty is not null)
        {
            _rowBox.MoveChild(_searchEmpty, _rowBox.GetChildCount() - 1);
        }
    }

    /// <summary>
    /// tab 必须等 Bind 拿到内容表后才能建：第一个固定「全部」，其余按
    /// Content.Bibles 的声明顺序收集首次出现的非空 Kind。
    /// </summary>
    private void BuildFilterTabs()
    {
        foreach (Node child in _filterRow.GetChildren())
        {
            _filterRow.RemoveChild(child);
            child.QueueFree();
        }

        _filterButtons.Clear();
        _filterKinds.Clear();
        if (_host is null)
        {
            return;
        }

        AddFilterButton(string.Empty, "全部");

        IContentTable<BibleDef> bibles = _host.Simulation.Content.Bibles;
        for (int i = 0; i < bibles.Count; i++)
        {
            string kind = bibles[i].Kind ?? string.Empty;
            if (kind.Length == 0 || _filterKinds.Contains(kind))
            {
                continue;
            }

            AddFilterButton(kind, KindName(kind));
        }

        _filterButtons[0].ButtonPressed = true;
    }

    private void AddFilterButton(string kind, string label)
    {
        var button = new TouchTarget
        {
            Text = label,
            ToggleMode = true,
            ButtonGroup = _filterGroup,
            CustomMinimumSize = new Vector2(120f, FilterRowHeight),
            ClipText = true,
        };
        UiStyles.ApplyDenseButtonStyle(button);
        button.Pressed += () => SetFilter(kind);
        _filterRow.AddChild(button);
        _filterButtons.Add(button);
        _filterKinds.Add(kind);
    }

    private void SyncFilterButtons()
    {
        for (int i = 0; i < _filterButtons.Count; i++)
        {
            bool pressed = _filterKinds[i] == _filter;
            if (_filterButtons[i].ButtonPressed != pressed)
            {
                _filterButtons[i].ButtonPressed = pressed;
            }
        }
    }

    private HBoxContainer MakeRow(int handle, BibleDef definition)
    {
        var outer = new HBoxContainer
        {
            CustomMinimumSize = new Vector2(0, 32),
        };
        outer.AddThemeConstantOverride("separation", 8);

        var icon = new TextureRect
        {
            CustomMinimumSize = new Vector2(32, 32),
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            MouseFilter = MouseFilterEnum.Ignore,
            Modulate = new Color(1f, 1f, 1f, 0f),
        };

        // 只有 Kind=="crop" 且 Target 能在作物表找到时才出小图标；产物条目保持纯文字。
        if (definition.Kind == "crop"
            && _host is not null
            && _host.Simulation.Content.Crops.TryGet(definition.Target, out CropDef? crop, out _)
            && crop is not null)
        {
            icon.Texture = ResourceCatalog.Instance.CropIcon(crop);
        }

        outer.AddChild(icon);

        var name = new Label
        {
            Text = "？？？",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        UiStyles.ApplyLabel(name, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);
        UiStyles.ApplyEllipsis(name);
        outer.AddChild(name);

        var kind = new Label
        {
            Text = "未发现",
            CustomMinimumSize = new Vector2(76, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        UiStyles.ApplyTag(kind, UiStyles.TagTone.DenseMuted);
        outer.AddChild(kind);

        var count = new Label
        {
            Text = string.Empty,
            CustomMinimumSize = new Vector2(84, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        UiStyles.ApplyLabel(count, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);
        outer.AddChild(count);

        // 未发现条目默认禁用；Refresh 会按发现状态逐个解锁。
        var detail = new TouchTarget
        {
            Text = "详情",
            CustomMinimumSize = new Vector2(72, 26),
            Disabled = true,
        };
        UiStyles.ApplyCompactButtonStyle(detail);
        detail.Pressed += () => EmitSignal(SignalName.DetailRequested, handle);
        outer.AddChild(detail);

        var row = new Row
        {
            Handle = handle,
            Name = definition.Name ?? string.Empty,
            Kind = definition.Kind ?? string.Empty,
            Target = definition.Target ?? string.Empty,
            Outer = outer,
            NameLabel = name,
            KindLabel = kind,
            CountLabel = count,
            DetailButton = detail,
            Icon = icon,
        };
        _rows.Add(row);
        return outer;
    }

    private static void ApplyRowColor(Row row, Color color)
    {
        UiStyles.ApplyStateLabel(row.NameLabel, color, UiStyles.LabelTier.Dense);
        UiStyles.ApplyStateLabel(row.CountLabel, color, UiStyles.LabelTier.Dense);
    }

    private Row? FindRow(int handle)
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].Handle == handle)
            {
                return _rows[i];
            }
        }

        return null;
    }

    private static string KindName(string kind)
    {
        return kind switch
        {
            "crop" => "作物",
            "product" => "产物",
            _ => kind,
        };
    }

    /// <summary>搜索词归一：两侧去空白 + 小写（不区分大小写子串匹配）。</summary>
    private static string NormalizeSearch(string? text) =>
        (text ?? string.Empty).Trim().ToLowerInvariant();

    /// <summary>条目定义名子串匹配：空查询全通过；未发现行也按定义名参与（不看「？？？」）。</summary>
    private static bool MatchesSearch(string name, string normalizedQuery)
    {
        if (normalizedQuery.Length == 0)
        {
            return true;
        }

        return (name ?? string.Empty).ToLowerInvariant()
            .Contains(normalizedQuery, StringComparison.Ordinal);
    }

    private static bool MatchesRow(Row row, string kind, string normalizedSearch, bool onlyUndiscovered)
    {
        return (kind.Length == 0 || row.Kind == kind)
            && (!onlyUndiscovered || !row.Found)
            && MatchesSearch(row.Name, normalizedSearch);
    }

}
