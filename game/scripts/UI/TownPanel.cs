using System;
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
/// 城镇面板：上半区场所、下半区投资。开放条件、已开放与已入股状态只读
/// <c>Rules.Unlocks</c> / <c>Rules.Economy</c> 与契约状态组件；
/// 按钮可用性全部来自 SimHost 的 Validate 包装，点按钮只发信号。
/// </summary>
public partial class TownPanel : PanelContainer
{
    /// <summary>与成长 / 工人 / 车库面板同一停靠位：固定高度，靠滚动容纳场所 + 投资。</summary>
    public const float PanelHeight = 380f;

    [Signal]
    public delegate void OpenPlaceRequestedEventHandler(string placeId);

    [Signal]
    public delegate void BuyInvestmentRequestedEventHandler(string investmentId);

    [Signal]
    public delegate void PlaceDetailRequestedEventHandler(string placeId);

    [Signal]
    public delegate void InvestmentDetailRequestedEventHandler(string investmentId);

    [Signal]
    public delegate void CloseRequestedEventHandler();

    [Signal]
    public delegate void NextStepRequestedEventHandler(string target);

    private sealed class Row
    {
        public string Id = string.Empty;
        public Label Info = null!;
        public Button Detail = null!;
        public Button Action = null!;
    }

    private readonly List<Row> _placeRows = new();
    private readonly List<Row> _investmentRows = new();
    private Label _title = null!;
    private Label _goldLabel = null!;
    private Label _placeTitle = null!;
    private Label _investmentTitle = null!;
    private ScrollContainer _scroll = null!;
    private VBoxContainer _placeList = null!;
    private VBoxContainer _investmentList = null!;
    private Label _guidance = null!;
    private Button _closeButton = null!;
    private Tween? _slideTween;
    private bool _shown;
    private SimHost? _host;
    private long _gold;

    public int PlaceRowCount => _placeRows.Count;

    public int InvestmentRowCount => _investmentRows.Count;

    public override void _Ready()
    {
        _title = GetNode<Label>("TownVBox/HeaderRow/TownTitle");
        _goldLabel = GetNode<Label>("TownVBox/HeaderRow/TownGoldLabel");
        _closeButton = GetNode<Button>("TownVBox/HeaderRow/TownCloseButton");
        _scroll = GetNode<ScrollContainer>("TownVBox/TownScroll");
        _placeTitle = GetNode<Label>("TownVBox/TownScroll/TownRows/PlaceTitle");
        _placeList = GetNode<VBoxContainer>("TownVBox/TownScroll/TownRows/PlaceList");
        _investmentTitle = GetNode<Label>("TownVBox/TownScroll/TownRows/InvestmentTitle");
        _investmentList = GetNode<VBoxContainer>("TownVBox/TownScroll/TownRows/InvestmentList");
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

    /// <summary>重读场所与投资；按钮可用性全部来自 Validate，不在面板里判金币。</summary>
    public void Refresh()
    {
        if (_host is null)
        {
            return;
        }

        _goldLabel.Text = "金币 " + _gold;
        ISimulation simulation = _host.Simulation;
        IUnlockRules unlocks = simulation.Rules.Unlocks;
        IEconomyRules economy = simulation.Rules.Economy;
        int monthIndex = simulation.Date.Year * 12 + simulation.Date.Month;
        int opened = 0;
        string guidance = string.Empty;
        for (int i = 0; i < _placeRows.Count; i++)
        {
            Row row = _placeRows[i];
            if (!simulation.Content.Places.TryGet(row.Id, out PlaceDef? definition, out int handle)
                || definition is null)
            {
                row.Info.Text = "—";
                row.Action.Disabled = true;
                continue;
            }

            bool isOpened = unlocks.IsPlaceOpened(handle);
            bool conditionsMet = unlocks.ArePlaceConditionsMet(handle);
            if (isOpened)
            {
                opened++;
            }

            string condition = string.IsNullOrEmpty(definition.TermExplain)
                ? ConditionText(simulation.Content, definition)
                : definition.TermExplain;
            row.Info.Text = definition.Name
                + " · " + condition
                + (conditionsMet ? "（已满足）" : "（未满足）")
                + " · " + (isOpened ? "已开放" : definition.Cost + " 金");
            row.Action.Text = isOpened ? "已开放" : "开放";
            CommandResult placeCheck = _host.ValidateOpenPlace(definition.Id);
            row.Action.Disabled = isOpened || !placeCheck.IsSuccess;
            if (!isOpened
                && !placeCheck.IsSuccess
                && guidance.Length == 0
                && CommandErrorText.NeedsGuidance(placeCheck.Error))
            {
                guidance = CommandErrorText.Guidance(placeCheck);
            }
        }

        int invested = 0;
        for (int i = 0; i < _investmentRows.Count; i++)
        {
            Row row = _investmentRows[i];
            if (!simulation.Content.Investments.TryGet(
                    row.Id,
                    out InvestmentDef? definition,
                    out int handle)
                || definition is null)
            {
                row.Info.Text = "—";
                row.Action.Disabled = true;
                continue;
            }

            int shares = SharesOf(simulation, handle);
            long cost = economy.InvestmentCost(handle);
            long dividend = economy.InvestmentDividend(handle, monthIndex);
            if (shares > 0)
            {
                invested++;
                row.Info.Text = definition.Name
                    + " · 份额 " + shares
                    + " · 月分红 " + dividend + " 金"
                    + (definition.CostUpPercent > 0
                        ? " · 追加 " + cost + " 金"
                        : " · 已满额");
                row.Action.Text = definition.CostUpPercent > 0 ? "追加" : "已满额";
            }
            else
            {
                row.Info.Text = definition.Name
                    + " · 未入股"
                    + " · 首次 " + cost + " 金"
                    + " · 月分红 " + definition.MonthlyDividend + " 金";
                row.Action.Text = "入股";
            }

            CommandResult investmentCheck = _host.ValidatePurchaseInvestment(definition.Id);
            row.Action.Disabled = !investmentCheck.IsSuccess;
            if (!investmentCheck.IsSuccess
                && guidance.Length == 0
                && CommandErrorText.NeedsGuidance(investmentCheck.Error))
            {
                guidance = CommandErrorText.Guidance(investmentCheck);
            }
        }

        _title.Text = "城镇 · 场所 " + opened + "/" + _placeRows.Count
            + " · 投资 " + invested + "/" + _investmentRows.Count;
        PanelChrome.SetGuidance(_guidance, guidance);
    }

    public string GuidanceText => _guidance.Text;

    public bool GuidanceVisible => _guidance.Visible;

    public string PlaceRowText(string placeId) =>
        FindRow(_placeRows, placeId)?.Info.Text ?? string.Empty;

    public string InvestmentRowText(string investmentId) =>
        FindRow(_investmentRows, investmentId)?.Info.Text ?? string.Empty;

    public bool PlaceOpenEnabled(string placeId) =>
        FindRow(_placeRows, placeId)?.Action.Disabled == false;

    public bool InvestmentBuyEnabled(string investmentId) =>
        FindRow(_investmentRows, investmentId)?.Action.Disabled == false;

    /// <summary>行内详情按钮永远可看，只要该行存在就不禁用。</summary>
    public bool PlaceDetailEnabled(string placeId) => FindRow(_placeRows, placeId) is not null;

    public bool InvestmentDetailEnabled(string investmentId) =>
        FindRow(_investmentRows, investmentId) is not null;

    public void PressPlaceOpen(string placeId)
    {
        if (FindRow(_placeRows, placeId) is not null)
        {
            EmitSignal(SignalName.OpenPlaceRequested, placeId);
        }
    }

    public void PressInvestmentBuy(string investmentId)
    {
        if (FindRow(_investmentRows, investmentId) is not null)
        {
            EmitSignal(SignalName.BuyInvestmentRequested, investmentId);
        }
    }

    public void PressPlaceDetail(string placeId)
    {
        if (FindRow(_placeRows, placeId) is not null)
        {
            EmitSignal(SignalName.PlaceDetailRequested, placeId);
        }
    }

    public void PressInvestmentDetail(string investmentId)
    {
        if (FindRow(_investmentRows, investmentId) is not null)
        {
            EmitSignal(SignalName.InvestmentDetailRequested, investmentId);
        }
    }

    /// <summary>投资区滚到标题位置；截图模式用，不改变任何游戏状态。</summary>
    public void ScrollToInvestments()
    {
        _scroll.ScrollVertical = (int)_investmentTitle.Position.Y;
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

    private void BuildRows()
    {
        ClearRows(_placeList, _placeRows);
        ClearRows(_investmentList, _investmentRows);
        if (_host is null)
        {
            return;
        }

        IContent content = _host.Simulation.Content;
        for (int handle = 0; handle < content.Places.Count; handle++)
        {
            PlaceDef definition = content.Places[handle];
            _placeList.AddChild(MakeRow(definition.Id, investment: false));
        }

        for (int handle = 0; handle < content.Investments.Count; handle++)
        {
            InvestmentDef definition = content.Investments[handle];
            _investmentList.AddChild(MakeRow(definition.Id, investment: true));
        }

        if (content.Places.Count == 0)
        {
            _placeList.AddChild(PanelChrome.MakeEmptyState(
                "home",
                "还没有可开放的场所",
                "去建造",
                () => EmitSignal(SignalName.NextStepRequested, "build")));
        }

        if (content.Investments.Count == 0)
        {
            _investmentList.AddChild(PanelChrome.MakeEmptyState(
                "coin",
                "还没有可入股的项目",
                "去仓库",
                () => EmitSignal(SignalName.NextStepRequested, "warehouse")));
        }
    }

    private static void ClearRows(VBoxContainer list, List<Row> rows)
    {
        foreach (Node child in list.GetChildren())
        {
            list.RemoveChild(child);
            child.QueueFree();
        }

        rows.Clear();
    }

    private HBoxContainer MakeRow(string id, bool investment)
    {
        var parent = new HBoxContainer { CustomMinimumSize = new Vector2(0, 54) };
        parent.AddThemeConstantOverride("separation", 8);

        var info = new Label
        {
            CustomMinimumSize = new Vector2(0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        UiStyles.ApplyEllipsis(info);
        var detail = new TouchTarget { Text = "详情", CustomMinimumSize = new Vector2(96, 48) };
        detail.Pressed += () =>
        {
            if (investment)
            {
                EmitSignal(SignalName.InvestmentDetailRequested, id);
            }
            else
            {
                EmitSignal(SignalName.PlaceDetailRequested, id);
            }
        };
        var action = new TouchTarget { Text = investment ? "入股" : "开放", CustomMinimumSize = new Vector2(112, 48) };
        action.Pressed += () =>
        {
            if (investment)
            {
                EmitSignal(SignalName.BuyInvestmentRequested, id);
            }
            else
            {
                EmitSignal(SignalName.OpenPlaceRequested, id);
            }
        };

        parent.AddChild(info);
        parent.AddChild(detail);
        parent.AddChild(action);
        if (investment)
        {
            _investmentRows.Add(new Row { Id = id, Info = info, Detail = detail, Action = action });
        }
        else
        {
            _placeRows.Add(new Row { Id = id, Info = info, Detail = detail, Action = action });
        }

        return parent;
    }

    /// <summary>份额直接读契约 InvestmentState 组件；不在表现层算股份规则。</summary>
    internal static int SharesOf(ISimulation simulation, int investmentHandle)
    {
        IReadOnlyList<EntityId> entities = simulation.World.EntitiesWith<InvestmentState>();
        for (int i = 0; i < entities.Count; i++)
        {
            InvestmentState state = simulation.World.Get<InvestmentState>(entities[i]);
            if (state.InvestmentHandle == investmentHandle)
            {
                return state.ExecCount;
            }
        }

        return 0;
    }

    internal static string ConditionText(IContent content, PlaceDef definition)
    {
        var parts = new List<string>();
        if (definition.RequiresBuildings > 0)
        {
            parts.Add("建筑 " + definition.RequiresBuildings + " 栋");
        }

        if (!string.IsNullOrEmpty(definition.RequiresBuilding))
        {
            parts.Add(content.Buildings.TryGet(
                    definition.RequiresBuilding,
                    out BuildingDef? building,
                    out _)
                && building is not null
                    ? building.Name
                    : definition.RequiresBuilding);
        }

        if (!string.IsNullOrEmpty(definition.RequiresResearch))
        {
            parts.Add("研究 " + (content.Research.TryGet(
                    definition.RequiresResearch,
                    out ResearchDef? research,
                    out _)
                && research is not null
                    ? research.Name
                    : definition.RequiresResearch));
        }

        return parts.Count == 0 ? "无条件" : string.Join("、", parts);
    }

    private Row? FindRow(List<Row> rows, string id)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            if (string.Equals(rows[i].Id, id, StringComparison.Ordinal))
            {
                return rows[i];
            }
        }

        return null;
    }

    private void ApplyStyles()
    {
        UiStyles.ApplyLabel(_title, UiStyles.LabelTier.Body, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_goldLabel, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_placeTitle, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Gold);
        UiStyles.ApplyLabel(_investmentTitle, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Gold);
        UiStyles.ApplyCloseButton(_closeButton);

        StyleRows(_placeRows);
        StyleRows(_investmentRows);
    }

    private static void StyleRows(List<Row> rows)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            UiStyles.ApplyLabel(rows[i].Info, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);
            UiStyles.ApplyCompactButtonStyle(rows[i].Detail);
            UiStyles.ApplyCompactButtonStyle(rows[i].Action);
        }
    }

}
