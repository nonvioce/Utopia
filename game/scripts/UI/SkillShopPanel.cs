using System;
using System.Collections.Generic;
using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Rules;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 技能商店：按 Rules.Skills 的货架槽位生成行，技能名/稀有度/说明/售价全部来自内容与规则；
/// 购买与刷新意图交给 HUD/Main，表现层不自己判金币、拥有状态或货架内容。
/// </summary>
public partial class SkillShopPanel : PanelContainer
{
    /// <summary>固定面板高度（设计像素）：与信息/商店/委托面板一致，底部停靠。</summary>
    public const float PanelHeight = 324f;

    /// <summary>tab 行高度（设计像素）：与日志筛选 tab 同一触控档。</summary>
    public const float TabRowHeight = 64f;

    private const string ModeShelf = "shelf";
    private const string ModeOwned = "owned";

    /// <summary>已习得列表排序模式：获得顺序（默认）、稀有度降序、名称序数升序。</summary>
    public const string OwnedSortGranted = "granted";

    public const string OwnedSortRarity = "rarity";

    public const string OwnedSortName = "name";

    public const string OwnedRarityCommon = "common";

    public const string OwnedRarityRare = "rare";

    public const string OwnedRarityLegendary = "legendary";

    [Signal]
    public delegate void BuyRequestedEventHandler(string skillId);

    [Signal]
    public delegate void RefreshRequestedEventHandler();

    [Signal]
    public delegate void CloseRequestedEventHandler();

    /// <summary>点「详情」只转发技能 id；详情内容由 Hud 从 Content/Rules 读取。</summary>
    [Signal]
    public delegate void DetailRequestedEventHandler(string skillId);

    [Signal]
    public delegate void NextStepRequestedEventHandler(string target);

    private sealed class Row
    {
        public int Slot;
        public Control Parent = null!;
        public string SkillId = string.Empty;
        public Label Name = null!;
        public Label Rarity = null!;
        public Label Description = null!;
        public Label Price = null!;
        public Button Detail = null!;
        public Button Buy = null!;
    }

    private sealed class OwnedRow
    {
        public Control Parent = null!;
        public string SkillId = string.Empty;
        public Label Name = null!;
        public Label Rarity = null!;
        public Label Description = null!;
        public Button Detail = null!;
    }

    private readonly List<Row> _rows = new();
    private readonly List<OwnedRow> _ownedRows = new();
    private readonly List<Button> _tabButtons = new();
    private readonly ButtonGroup _tabGroup = new() { AllowUnpress = false };
    private Tween? _slideTween;
    private bool _shown;
    private Label _title = null!;
    private Label _goldLabel = null!;
    private Label _refreshInfo = null!;
    private Button _refreshButton = null!;
    private Button _closeButton = null!;
    private HBoxContainer _tabRow = null!;
    private Button _shelfTab = null!;
    private Button _ownedTab = null!;
    private Button _ownedSortButton = null!;
    private string _mode = ModeShelf;
    private string _ownedSort = OwnedSortGranted;
    private string _ownedSearch = string.Empty;
    private bool _ownedSearchEmpty;
    private string _ownedRarity = string.Empty;
    private bool _ownedRarityEmpty;
    private OptionButton _ownedRarityOption = null!;
    private HBoxContainer _ownedSearchRow = null!;
    private LineEdit _ownedSearchEdit = null!;
    private Button _ownedSearchClear = null!;
    private VBoxContainer _rowBox = null!;
    private VBoxContainer _ownedBox = null!;
    private EmptyState _ownedEmpty = null!;
    private EmptyState _emptyState = null!;
    private Label _guidance = null!;
    private SimHost? _host;
    private long _gold;

    public bool IsOpen => _shown;

    public int RowCount => _rows.Count;

    public string Mode => _mode;

    public int TabCount => _tabButtons.Count;

    public string ShelfTabLabel => _shelfTab.Text;

    public string OwnedTabLabel => _ownedTab.Text;

    public bool ShelfTabPressed => _shelfTab.ButtonPressed;

    public bool OwnedTabPressed => _ownedTab.ButtonPressed;

    public HBoxContainer TabRow => _tabRow;

    public string OwnedSort => _ownedSort;

    public string OwnedSortLabel => _ownedSortButton.Text;

    public Control OwnedSortButtonNode => _ownedSortButton;

    public string OwnedSearch => _ownedSearch;

    public string OwnedSearchText => _ownedSearchEdit is null ? string.Empty : _ownedSearchEdit.Text;

    public bool OwnedSearchEmpty => _ownedSearchEmpty;

    public LineEdit OwnedSearchFieldNode => _ownedSearchEdit;

    public Button OwnedSearchClearButtonNode => _ownedSearchClear;

    public Control OwnedSearchRowNode => _ownedSearchRow;

    public string OwnedRarity => _ownedRarity;

    public string OwnedRarityOptionText =>
        _ownedRarityOption.ItemCount > 0
        && _ownedRarityOption.Selected >= 0
        && _ownedRarityOption.Selected < _ownedRarityOption.ItemCount
            ? _ownedRarityOption.GetItemText(_ownedRarityOption.Selected)
            : string.Empty;

    public int OwnedRarityOptionCount => _ownedRarityOption.ItemCount;

    public string OwnedRarityOptionTextAt(int index) =>
        index >= 0 && index < _ownedRarityOption.ItemCount
            ? _ownedRarityOption.GetItemText(index)
            : string.Empty;

    public Control OwnedRarityOptionNode => _ownedRarityOption;

    public bool OwnedRarityEmpty => _ownedRarityEmpty;

    public int OwnedRowCount => _ownedRows.Count;

    public string OwnedHandlesText
    {
        get
        {
            var ids = new List<string>(_ownedRows.Count);
            for (int i = 0; i < _ownedRows.Count; i++)
            {
                ids.Add(_ownedRows[i].SkillId);
            }

            return string.Join(",", ids);
        }
    }

    public string OwnedRowName(int index) =>
        index >= 0 && index < _ownedRows.Count ? _ownedRows[index].Name.Text : string.Empty;

    public string OwnedRowRarityVariation(int index) =>
        index >= 0 && index < _ownedRows.Count
            ? _ownedRows[index].Rarity.ThemeTypeVariation
            : string.Empty;

    public bool OwnedRowDetailDisabled(int index) =>
        index < 0 || index >= _ownedRows.Count || _ownedRows[index].Detail.Disabled;

    public bool OwnedEmptyVisible => _ownedEmpty.Visible && _ownedBox.Visible;

    public string OwnedEmptyText => _ownedEmpty.MessageText;

    public string OwnedEmptyActionText => _ownedEmpty.ActionText;

    public bool PressOwnedEmptyAction() => _ownedEmpty.PressAction();

    public bool PressOwnedDetail(int index)
    {
        if (index < 0 || index >= _ownedRows.Count)
        {
            return false;
        }

        _ownedRows[index].Detail.EmitSignal(Button.SignalName.Pressed);
        return true;
    }

    /// <summary>smoke 用：指定槽位稀有度文案（空槽返回空串）。</summary>
    public string RowRarityText(int slot) => FindRow(slot)?.Rarity.Text ?? string.Empty;

    /// <summary>smoke 用：指定槽位稀有度标签的主题变体名。</summary>
    public string RowRarityVariation(int slot) => FindRow(slot)?.Rarity.ThemeTypeVariation ?? string.Empty;

    public override void _Ready()
    {
        _title = GetNode<Label>("SkillShopVBox/HeaderRow/SkillShopTitle");
        _refreshInfo = GetNode<Label>("SkillShopVBox/HeaderRow/SkillShopRefreshInfo");
        _goldLabel = GetNode<Label>("SkillShopVBox/HeaderRow/SkillShopGoldLabel");
        _refreshButton = GetNode<Button>("SkillShopVBox/HeaderRow/SkillShopRefreshButton");
        _closeButton = GetNode<Button>("SkillShopVBox/HeaderRow/SkillShopCloseButton");
        _tabRow = GetNode<HBoxContainer>("SkillShopVBox/SkillShopTabRow");
        _ownedSearchRow = GetNode<HBoxContainer>("SkillShopVBox/SkillShopOwnedSearchRow");
        _ownedRarityOption = _ownedSearchRow.GetNode<OptionButton>("OwnedRarityOption");
        _ownedRarityOption.Clear();
        _ownedRarityOption.AddItem("全部稀有度", 0);
        _ownedRarityOption.AddItem("普通", 1);
        _ownedRarityOption.AddItem("稀有", 2);
        _ownedRarityOption.AddItem("传说", 3);
        _ownedRarityOption.ItemSelected += index => SetOwnedRarity(index switch
        {
            1 => OwnedRarityCommon,
            2 => OwnedRarityRare,
            3 => OwnedRarityLegendary,
            _ => string.Empty,
        });
        _ownedRarityOption.Selected = 0;
        _ownedSearchEdit = _ownedSearchRow.GetNode<LineEdit>("OwnedSearchEdit");
        _ownedSearchClear = _ownedSearchRow.GetNode<Button>("OwnedSearchClearButton");
        _ownedSearchClear.Pressed += ClearOwnedSearch;
        _ownedSearchEdit.TextChanged += OnOwnedSearchChanged;
        _ownedSearchEdit.TextSubmitted += OnOwnedSearchSubmitted;
        _ownedSearchRow.Visible = _mode == ModeOwned;
        _rowBox = GetNode<VBoxContainer>("SkillShopVBox/SkillShopScroll/SkillShopRows");
        _shelfTab = AddTab("货架", ModeShelf);
        _ownedTab = AddTab("已习得 0", ModeOwned);
        _tabRow.AddChild(new Control
        {
            Name = "SkillShopTabSpacer",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        });
        _ownedSortButton = new TouchTarget
        {
            Name = "SkillShopOwnedSortButton",
            Text = "排序：获得顺序",
            CustomMinimumSize = new Vector2(220f, 56f),
            ClipText = true,
            FocusMode = FocusModeEnum.None,
        };
        UiStyles.ApplyDenseButtonStyle(_ownedSortButton);
        _ownedSortButton.Pressed += CycleOwnedSort;
        _tabRow.AddChild(_ownedSortButton);
        _shelfTab.ButtonPressed = true;
        _ownedBox = new VBoxContainer
        {
            Name = "SkillShopOwnedRows",
            Visible = false,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _ownedBox.AddThemeConstantOverride("separation", 8);
        GetNode<ScrollContainer>("SkillShopVBox/SkillShopScroll").AddChild(_ownedBox);
        _ownedEmpty = PanelChrome.MakeEmptyState(
            "star",
            "还没有习得技能",
            "看货架",
            () => SetMode(ModeShelf));
        _ownedEmpty.Visible = false;
        _ownedBox.AddChild(_ownedEmpty);
        _guidance = PanelChrome.AddGuidance((VBoxContainer)_title.GetParent().GetParent());
        _emptyState = PanelChrome.MakeEmptyState(
            "star",
            "货架暂时空了，稍后再来看看",
            "去仓库",
            () => EmitSignal(SignalName.NextStepRequested, "warehouse"));
        _emptyState.Visible = false;
        _rowBox.AddChild(_emptyState);
        Modulate = new Color(1f, 1f, 1f, 0f);
        _refreshButton.Pressed += OnRefreshPressed;
        _closeButton.Pressed += () => EmitSignal(SignalName.CloseRequested);
    }

    public void Bind(SimHost host)
    {
        _host = host;
        BuildRows();
        Refresh();
    }

    /// <summary>HUD 主题统一入口：标题、金币、刷新与关闭按钮。</summary>
    public void ApplyStyles()
    {
        Color text = UiStyles.Ink;
        UiStyles.ApplyLabel(_title, UiStyles.LabelTier.Heading, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_refreshInfo, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_goldLabel, UiStyles.LabelTier.Body, UiStyles.LabelRole.Ink);
        UiStyles.ApplyCompactButtonStyle(_refreshButton);
        UiStyles.ApplyCompactButtonStyle(_ownedRarityOption);
        UiStyles.ApplyCompactButtonStyle(_ownedSearchClear);
        UiStyles.ApplyCloseButton(_closeButton);
    }

    public void SetGold(long gold)
    {
        _gold = gold;
        _goldLabel.Text = "金币 " + gold;
    }

    /// <summary>切换货架/已习得 tab：只切展示，不发任何命令、不改金币或货架状态。</summary>
    public void SetMode(string mode)
    {
        string normalized = mode == ModeOwned ? ModeOwned : ModeShelf;
        _ownedSearchRow.Visible = normalized == ModeOwned;
        if (_mode == normalized)
        {
            SyncTabs();
            return;
        }

        _mode = normalized;
        _rowBox.Visible = _mode == ModeShelf;
        _ownedBox.Visible = _mode == ModeOwned;
        SyncTabs();
        Refresh();
    }

    /// <summary>已习得搜索词归一：两侧去空白 + 小写（不区分大小写子串匹配）。</summary>
    private static string NormalizeOwnedSearch(string? text) =>
        (text ?? string.Empty).Trim().ToLowerInvariant();

    /// <summary>已习得名称子串匹配：空查询全通过；只匹配 SkillDef.Name（不匹配 Id/稀有度/说明）。</summary>
    private static bool MatchesOwnedSearch(SkillDef definition, string normalizedQuery)
    {
        if (normalizedQuery.Length == 0)
        {
            return true;
        }

        return (definition.Name ?? string.Empty)
            .ToLowerInvariant()
            .Contains(normalizedQuery, StringComparison.Ordinal);
    }

    private void OnOwnedSearchChanged(string newText) => SyncOwnedSearchFrom(newText);

    private void OnOwnedSearchSubmitted(string newText) => SyncOwnedSearchFrom(newText);

    private void SyncOwnedSearchFrom(string? text)
    {
        string normalized = NormalizeOwnedSearch(text);
        if (normalized == _ownedSearch)
        {
            return;
        }

        _ownedSearch = normalized;
        if (_mode == ModeOwned)
        {
            RefreshOwned();
        }
    }

    /// <summary>按名称搜索已习得技能：只改表现层可见集合，不发命令、不写盘、不改排序。</summary>
    public void SetOwnedSearch(string text)
    {
        _ownedSearchEdit.Text = text ?? string.Empty;
        SyncOwnedSearchFrom(text);
    }

    /// <summary>清空已习得搜索词（等同输入空串），走 SetOwnedSearch 同一刷新路径。</summary>
    public void ClearOwnedSearch() => SetOwnedSearch(string.Empty);

    /// <summary>走 OwnedSearchClearButton.Pressed 真实信号链路清空搜索。</summary>
    public void PressOwnedSearchClear() =>
        _ownedSearchClear.EmitSignal(Button.SignalName.Pressed);

    /// <summary>已习得稀有度筛选值归一：仅 common/rare/legendary，其余（含空）归一为空串（全部）。</summary>
    private static string NormalizeOwnedRarity(string? rarity) =>
        (rarity ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            OwnedRarityCommon => OwnedRarityCommon,
            OwnedRarityRare => OwnedRarityRare,
            OwnedRarityLegendary => OwnedRarityLegendary,
            _ => string.Empty,
        };

    /// <summary>
    /// 按稀有度筛选已习得技能：只改表现层可见集合，不发命令、不写盘、不清搜索词/排序。
    /// 非 owned 模式只换状态与下拉选中，切回时再建行。
    /// </summary>
    public void SetOwnedRarity(string rarity)
    {
        string normalized = NormalizeOwnedRarity(rarity);
        if (normalized == _ownedRarity)
        {
            SyncOwnedRarityOption();
            return;
        }

        _ownedRarity = normalized;
        SyncOwnedRarityOption();
        if (_mode == ModeOwned)
        {
            RefreshOwned();
        }
    }

    /// <summary>复位稀有度筛选到全部稀有度。</summary>
    public void ResetOwnedRarity() => SetOwnedRarity(string.Empty);

    /// <summary>按索引选稀有度下拉项并走真实 ItemSelected 信号；索引钳到 0..ItemCount-1。</summary>
    public void SelectOwnedRarityOption(int index)
    {
        if (_ownedRarityOption.ItemCount <= 0)
        {
            return;
        }

        int clamped = Mathf.Clamp(index, 0, _ownedRarityOption.ItemCount - 1);
        _ownedRarityOption.Selected = clamped;
        _ownedRarityOption.EmitSignal(OptionButton.SignalName.ItemSelected, clamped);
    }

    /// <summary>把稀有度状态回填到下拉选中项；直接改 Selected，不触发 ItemSelected。</summary>
    private void SyncOwnedRarityOption()
    {
        _ownedRarityOption.Selected = _ownedRarity switch
        {
            OwnedRarityCommon => 1,
            OwnedRarityRare => 2,
            OwnedRarityLegendary => 3,
            _ => 0,
        };
    }

    private Button AddTab(string label, string mode)
    {
        var button = new TouchTarget
        {
            Text = label,
            ToggleMode = true,
            ButtonGroup = _tabGroup,
            CustomMinimumSize = new Vector2(120f, TabRowHeight),
            ClipText = true,
        };
        UiStyles.ApplyDenseButtonStyle(button);
        button.Pressed += () => SetMode(mode);
        _tabRow.AddChild(button);
        _tabButtons.Add(button);
        return button;
    }

    private void SyncTabs()
    {
        _shelfTab.SetPressedNoSignal(_mode == ModeShelf);
        _ownedTab.SetPressedNoSignal(_mode == ModeOwned);
        int grantedCount = _host is null ? 0 : _host.Simulation.Rules.Skills.Granted.Count;
        _ownedTab.Text = "已习得 " + grantedCount;
    }

    /// <summary>三态循环：获得顺序 → 稀有度↓ → 名称 → 获得顺序。</summary>
    public void CycleOwnedSort()
    {
        SetOwnedSort(_ownedSort switch
        {
            OwnedSortGranted => OwnedSortRarity,
            OwnedSortRarity => OwnedSortName,
            _ => OwnedSortGranted,
        });
    }

    /// <summary>
    /// 切换已习得列表排序：只改展示顺序，不发命令、不刷新货架、不改金币/售价/已售状态；
    /// 非法/空值（大小写不敏感）归一为获得顺序；非 owned 模式只换状态与文案，切回时再建行。
    /// </summary>
    public void SetOwnedSort(string sort)
    {
        string normalized = string.Equals(sort, OwnedSortRarity, StringComparison.OrdinalIgnoreCase)
            ? OwnedSortRarity
            : string.Equals(sort, OwnedSortName, StringComparison.OrdinalIgnoreCase)
                ? OwnedSortName
                : OwnedSortGranted;
        if (normalized == _ownedSort)
        {
            SyncOwnedSortButton();
            return;
        }

        _ownedSort = normalized;
        SyncOwnedSortButton();
        if (_mode == ModeOwned)
        {
            RefreshOwned();
        }
    }

    private void SyncOwnedSortButton()
    {
        _ownedSortButton.Text = _ownedSort switch
        {
            OwnedSortRarity => "排序：稀有度↓",
            OwnedSortName => "排序：名称",
            _ => "排序：获得顺序",
        };
    }

    /// <summary>刷新货架、售价、已售状态与按钮可用性；金币数值只显示，不参与规则判断。</summary>
    public void Refresh()
    {
        if (_host is null)
        {
            return;
        }

        _goldLabel.Text = "金币 " + _gold;
        IContent content = _host.Simulation.Content;
        ISkillRules rules = _host.Simulation.Rules.Skills;

        _refreshButton.Text = "刷新（" + rules.ShopRefreshCost + " 金）";
        CommandResult refreshCheck = _host.ValidateRefreshSkillShop();
        _refreshButton.Disabled = !refreshCheck.IsSuccess;
        string guidance = !refreshCheck.IsSuccess
            && CommandErrorText.NeedsGuidance(refreshCheck.Error)
            ? CommandErrorText.Guidance(refreshCheck)
            : string.Empty;

        int ticksPerDay = Math.Max(1, content.Time.TicksPerDay);
        long until = rules.TicksUntilShopRefresh();
        long days = (until + ticksPerDay - 1) / ticksPerDay;
        _refreshInfo.Text = "下次自动刷新 " + days + " 天";

        int filled = 0;
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            int handle = rules.ShopSkillAt(row.Slot);
            SkillDef? definition = handle >= 0 && content.Skills.Contains(handle)
                ? content.Skills[handle]
                : null;
            if (definition is null)
            {
                row.SkillId = string.Empty;
                row.Name.Text = "—";
                row.Rarity.Text = string.Empty;
                row.Rarity.Visible = false;
                row.Description.Text = "本期没有可上架的技能。";
                row.Price.Text = "—";
                row.Buy.Text = "购买";
                row.Buy.Disabled = true;
                row.Detail.Disabled = true;
                continue;
            }

            filled++;
            row.SkillId = definition.Id;
            row.Detail.Disabled = false;
            row.Name.Text = definition.Name;
            row.Rarity.Text = RarityName(definition.Rarity);
            row.Rarity.Visible = true;
            UiStyles.ApplyRarityTag(row.Rarity, definition.Rarity);
            row.Description.Text = definition.Description;
            row.Price.Text = rules.ShopPriceAt(row.Slot) + " 金";

            if (rules.IsShopSlotSold(row.Slot))
            {
                row.Buy.Text = "已售";
                row.Buy.Disabled = true;
            }
            else
            {
                row.Buy.Text = "购买";
                CommandResult buyCheck = _host.ValidateBuySkill(definition.Id);
                row.Buy.Disabled = !buyCheck.IsSuccess;
                if (!buyCheck.IsSuccess
                    && guidance.Length == 0
                    && CommandErrorText.NeedsGuidance(buyCheck.Error))
                {
                    guidance = CommandErrorText.Guidance(buyCheck);
                }
            }
        }

        bool hasOffers = filled > 0;
        for (int i = 0; i < _rows.Count; i++)
        {
            _rows[i].Parent.Visible = hasOffers;
        }

        _emptyState.Visible = !hasOffers;
        PanelChrome.SetGuidance(_guidance, guidance);
        SyncTabs();
        if (_mode == ModeOwned)
        {
            RefreshOwned();
        }

        SyncOwnedSortButton();
        SyncOwnedRarityOption();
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


}
