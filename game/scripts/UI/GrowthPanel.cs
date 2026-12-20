using System;
using System.Collections.Generic;
using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Content;
using Funfun.Sim.Rules;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 成长面板：上半区执照、下半区研究树。所有状态与可用性只读
/// <c>Rules.Unlocks</c> 与 SimHost 的 Validate 包装；点按钮只发信号，
/// 不直接执行命令、不把解锁判定复制到表现层。
/// </summary>
public partial class GrowthPanel : PanelContainer
{
    /// <summary>与工人 / 车库面板同一停靠位：固定高度，靠滚动容纳执照 + 研究。</summary>
    public const float PanelHeight = 444f;

    private const float FilterRowHeight = 56f;

    [Signal]
    public delegate void BuyLicenseRequestedEventHandler(string licenseId);

    [Signal]
    public delegate void BuyResearchRequestedEventHandler(string researchId);

    [Signal]
    public delegate void LicenseDetailRequestedEventHandler(string licenseId);

    [Signal]
    public delegate void ResearchDetailRequestedEventHandler(string researchId);

    [Signal]
    public delegate void CloseRequestedEventHandler();

    [Signal]
    public delegate void NextStepRequestedEventHandler(string target);

    private sealed class Row
    {
        public string Id = string.Empty;
        public bool Research;
        public bool Done;
        public bool CanBuy;
        public Label Info = null!;
        public Button Detail = null!;
        public Button Action = null!;
    }

    private readonly List<Row> _licenseRows = new();
    private readonly List<Row> _researchRows = new();
    private readonly ButtonGroup _filterGroup = new() { AllowUnpress = false };
    private readonly List<Button> _filterButtons = new();
    private readonly List<string> _filterKeys = new();
    private Label _title = null!;
    private Label _goldLabel = null!;
    private Label _licenseTitle = null!;
    private Label _researchTitle = null!;
    private ScrollContainer _scroll = null!;
    private VBoxContainer _licenseList = null!;
    private VBoxContainer _researchList = null!;
    private HBoxContainer _filterRow = null!;
    private EmptyState _filterEmpty = null!;
    private Label _guidance = null!;
    private Button _closeButton = null!;
    private Tween? _slideTween;
    private bool _shown;
    private SimHost? _host;
    private long _gold;
    private string _filter = string.Empty;
    private bool _filterEmptyActive;

    public int LicenseRowCount => _licenseRows.Count;

    public int ResearchRowCount => _researchRows.Count;

    /// <summary>当前状态筛选；空字符串表示「全部」，"buy" 可买，"done" 已完成。</summary>
    public string Filter => _filter;

    /// <summary>状态筛选按钮数（全部 / 可买 / 已完成）。</summary>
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

    public int VisibleLicenseRowCount
    {
        get
        {
            int visible = 0;
            for (int i = 0; i < _licenseRows.Count; i++)
            {
                if (IsRowVisible(_licenseRows[i]))
                {
                    visible++;
                }
            }

            return visible;
        }
    }

    public int VisibleResearchRowCount
    {
        get
        {
            int visible = 0;
            for (int i = 0; i < _researchRows.Count; i++)
            {
                if (IsRowVisible(_researchRows[i]))
                {
                    visible++;
                }
            }

            return visible;
        }
    }

    /// <summary>状态筛选后的两段可见行合计。</summary>
    public int VisibleRowCount => VisibleLicenseRowCount + VisibleResearchRowCount;

    public bool LicenseTitleVisible => _licenseTitle.Visible;

    public bool ResearchTitleVisible => _researchTitle.Visible;

    private static bool IsRowVisible(Row row) =>
        row.Info.GetParent() is Control parent && parent.Visible;

    public bool LicenseRowVisible(string licenseId) =>
        FindRow(_licenseRows, licenseId) is Row row && IsRowVisible(row);

    public bool ResearchRowVisible(string researchId) =>
        FindRow(_researchRows, researchId) is Row row && IsRowVisible(row);

    public override void _Ready()
    {
        _title = GetNode<Label>("GrowthVBox/HeaderRow/GrowthTitle");
        _goldLabel = GetNode<Label>("GrowthVBox/HeaderRow/GrowthGoldLabel");
        _closeButton = GetNode<Button>("GrowthVBox/HeaderRow/GrowthCloseButton");
        _filterRow = GetNode<HBoxContainer>("GrowthVBox/GrowthFilterRow");
        _scroll = GetNode<ScrollContainer>("GrowthVBox/GrowthScroll");
        _licenseTitle = GetNode<Label>("GrowthVBox/GrowthScroll/GrowthRows/LicenseTitle");
        _licenseList = GetNode<VBoxContainer>("GrowthVBox/GrowthScroll/GrowthRows/LicenseList");
        _researchTitle = GetNode<Label>("GrowthVBox/GrowthScroll/GrowthRows/ResearchTitle");
        _researchList = GetNode<VBoxContainer>("GrowthVBox/GrowthScroll/GrowthRows/ResearchList");
        _guidance = PanelChrome.AddGuidance((VBoxContainer)_title.GetParent().GetParent());
        Modulate = new Color(1f, 1f, 1f, 0f);
        _closeButton.Pressed += () => EmitSignal(SignalName.CloseRequested);
    }

    public void Bind(SimHost host)
    {
        _host = host;
        _filter = string.Empty;
        _filterEmptyActive = false;
        if (_filterEmpty is null)
        {
            _filterEmpty = PanelChrome.MakeEmptyState(
                "crown",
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
        ApplyStyles();
        Refresh();
    }

    /// <summary>切到指定状态筛选档（"" / "buy" / "done"，其余归一为 ""）。</summary>
    public void SetFilter(string key)
    {
        key ??= string.Empty;
        if (key != "buy" && key != "done")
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
        AddFilterButton("buy", "可买", 120f);
        AddFilterButton("done", "已完成", 144f);
        _filterButtons[0].ButtonPressed = true;
    }

    private void AddFilterButton(string key, string label, float width)
    {
        var button = new TouchTarget
        {
            Name = "GrowthFilterButton" + _filterButtons.Count,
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

    public void SetGold(long gold)
    {
        _gold = gold;
        _goldLabel.Text = "金币 " + gold;
    }

    /// <summary>重读规则与研究树；按钮可用性全部来自 Validate，不在面板里判金币。</summary>
    public void Refresh()
    {
        if (_host is null)
        {
            return;
        }

        _goldLabel.Text = "金币 " + _gold;
        ISimulation simulation = _host.Simulation;
        IUnlockRules unlocks = simulation.Rules.Unlocks;
        int licensesUnlocked = 0;
        string guidance = string.Empty;
        for (int i = 0; i < _licenseRows.Count; i++)
        {
            Row row = _licenseRows[i];
            if (!simulation.Content.Licenses.TryGet(
                    row.Id,
                    out LicenseDef? definition,
                    out int handle)
                || definition is null)
            {
                row.Info.Text = "—";
                row.Action.Disabled = true;
                row.Done = false;
                row.CanBuy = false;
                continue;
            }

            bool unlocked = unlocks.IsLicenseUnlocked(handle);
            if (unlocked)
            {
                licensesUnlocked++;
            }

            row.Info.Text = definition.Name
                + " · " + CoverageText(simulation.Content, definition)
                + " · " + (unlocked ? "已解锁" : definition.Cost + " 金");
            row.Action.Text = unlocked ? "已解锁" : "购买";
            CommandResult licenseCheck = _host.ValidateBuyLicense(definition.Id);
            row.Action.Disabled = unlocked || !licenseCheck.IsSuccess;
            row.Done = unlocked;
            row.CanBuy = !unlocked && licenseCheck.IsSuccess;
            if (!unlocked
                && !licenseCheck.IsSuccess
                && guidance.Length == 0
                && CommandErrorText.NeedsGuidance(licenseCheck.Error))
            {
                guidance = CommandErrorText.Guidance(licenseCheck);
            }
        }

        int researchDone = 0;
        for (int i = 0; i < _researchRows.Count; i++)
        {
            Row row = _researchRows[i];
            if (!simulation.Content.Research.TryGet(
                    row.Id,
                    out ResearchDef? definition,
                    out int handle)
                || definition is null)
            {
                row.Info.Text = "—";
                row.Action.Disabled = true;
                row.Done = false;
                row.CanBuy = false;
                continue;
            }

            bool done = unlocks.IsResearchUnlocked(handle);
            bool prerequisiteMet = unlocks.IsResearchPrerequisiteMet(handle);
            if (done)
            {
                researchDone++;
            }

            row.Info.Text = ResearchIndent(simulation.Content, handle)
                + definition.Name
                + " · " + PrerequisiteText(simulation.Content, definition, prerequisiteMet)
                + " · " + EffectText(simulation.Content, definition)
                + " · " + (done ? "已完成" : definition.Cost + " 金");
            row.Action.Text = done ? "已完成" : "研究";
            CommandResult researchCheck = _host.ValidateBuyResearch(definition.Id);
            row.Action.Disabled = done || !researchCheck.IsSuccess;
            row.Done = done;
            row.CanBuy = !done && researchCheck.IsSuccess;
            if (!done
                && !researchCheck.IsSuccess
                && guidance.Length == 0
                && CommandErrorText.NeedsGuidance(researchCheck.Error))
            {
                guidance = CommandErrorText.Guidance(researchCheck);
            }
        }

        int visibleLicenses = 0;
        for (int i = 0; i < _licenseRows.Count; i++)
        {
            Row row = _licenseRows[i];
            bool visible = RowMatchesFilter(row);
            ((Control)row.Info.GetParent()).Visible = visible;
            if (visible)
            {
                visibleLicenses++;
            }
        }

        int visibleResearch = 0;
        for (int i = 0; i < _researchRows.Count; i++)
        {
            Row row = _researchRows[i];
            bool visible = RowMatchesFilter(row);
            ((Control)row.Info.GetParent()).Visible = visible;
            if (visible)
            {
                visibleResearch++;
            }
        }

        bool filtering = _filter.Length > 0;
        _licenseTitle.Visible = !filtering || _licenseRows.Count == 0 || visibleLicenses > 0;
        _researchTitle.Visible = !filtering || _researchRows.Count == 0 || visibleResearch > 0;
        _filterEmptyActive = _licenseRows.Count + _researchRows.Count > 0
            && visibleLicenses + visibleResearch == 0;
        if (_filterEmpty is not null)
        {
            _filterEmpty.Visible = _filterEmptyActive;
        }

        _title.Text = "成长 · 执照 " + licensesUnlocked + "/" + _licenseRows.Count
            + " · 研究 " + researchDone + "/" + _researchRows.Count;
        PanelChrome.SetGuidance(_guidance, guidance);
    }

    private bool RowMatchesFilter(Row row) =>
        _filter.Length == 0
        || (_filter == "done" && row.Done)
        || (_filter == "buy" && row.CanBuy);

    public string GuidanceText => _guidance.Text;

    public bool GuidanceVisible => _guidance.Visible;

    public string LicenseRowText(string licenseId) => FindRow(_licenseRows, licenseId)?.Info.Text ?? string.Empty;

    public string ResearchRowText(string researchId) => FindRow(_researchRows, researchId)?.Info.Text ?? string.Empty;

    public bool LicenseBuyEnabled(string licenseId) =>
        FindRow(_licenseRows, licenseId)?.Action.Disabled == false;

    public bool ResearchBuyEnabled(string researchId) =>
        FindRow(_researchRows, researchId)?.Action.Disabled == false;

    public void PressLicenseBuy(string licenseId)
    {
        if (FindRow(_licenseRows, licenseId) is not null)
        {
            EmitSignal(SignalName.BuyLicenseRequested, licenseId);
        }
    }

    public void PressResearchBuy(string researchId)
    {
        if (FindRow(_researchRows, researchId) is not null)
        {
            EmitSignal(SignalName.BuyResearchRequested, researchId);
        }
    }

    public bool LicenseDetailEnabled(string licenseId) =>
        FindRow(_licenseRows, licenseId) is not null;

    public bool ResearchDetailEnabled(string researchId) =>
        FindRow(_researchRows, researchId) is not null;

    public void PressLicenseDetail(string licenseId)
    {
        if (FindRow(_licenseRows, licenseId) is not null)
        {
            EmitSignal(SignalName.LicenseDetailRequested, licenseId);
        }
    }

    public void PressResearchDetail(string researchId)
    {
        if (FindRow(_researchRows, researchId) is not null)
        {
            EmitSignal(SignalName.ResearchDetailRequested, researchId);
        }
    }

    /// <summary>研究区滚到标题位置；截图模式用，不改变任何游戏状态。</summary>
    public void ScrollToResearch()
    {
        _scroll.ScrollVertical = (int)_researchTitle.Position.Y;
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
