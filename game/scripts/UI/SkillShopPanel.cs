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

    private readonly List<Row> _rows = new();
    private Tween? _slideTween;
    private bool _shown;
    private Label _title = null!;
    private Label _goldLabel = null!;
    private Label _refreshInfo = null!;
    private Button _refreshButton = null!;
    private Button _closeButton = null!;
    private VBoxContainer _rowBox = null!;
    private EmptyState _emptyState = null!;
    private Label _guidance = null!;
    private SimHost? _host;
    private long _gold;

    public bool IsOpen => _shown;

    public int RowCount => _rows.Count;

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
        _rowBox = GetNode<VBoxContainer>("SkillShopVBox/SkillShopScroll/SkillShopRows");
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
        UiStyles.ApplyCloseButton(_closeButton);
    }

    public void SetGold(long gold)
    {
        _gold = gold;
        _goldLabel.Text = "金币 " + gold;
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

    private void OnRefreshPressed()
    {
        if (_host is not null && _host.CanRefreshSkillShop())
        {
            EmitSignal(SignalName.RefreshRequested);
        }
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

        int slots = _host.Simulation.Rules.Skills.ShopSlotCount;
        for (int slot = 0; slot < slots; slot++)
        {
            _rowBox.AddChild(MakeRow(slot));
        }

        _rowBox.MoveChild(_emptyState, _rowBox.GetChildCount() - 1);
    }

    private HBoxContainer MakeRow(int slot)
    {
        var outer = new HBoxContainer
        {
            CustomMinimumSize = new Vector2(0, 70),
        };
        outer.AddThemeConstantOverride("separation", 8);

        var info = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        info.AddThemeConstantOverride("separation", 0);

        var titleLine = new HBoxContainer();
        titleLine.AddThemeConstantOverride("separation", 8);

        var name = new Label
        {
            Text = "—",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
        };
        UiStyles.ApplyLabel(name, UiStyles.LabelTier.Body, UiStyles.LabelRole.Ink);
        UiStyles.ApplyEllipsis(name);
        titleLine.AddChild(name);

        var rarity = new Label
        {
            Text = string.Empty,
            CustomMinimumSize = new Vector2(76, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        UiStyles.ApplyTag(rarity, UiStyles.TagTone.Common);
        titleLine.AddChild(rarity);

        var price = new Label
        {
            Text = "—",
            CustomMinimumSize = new Vector2(120, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        UiStyles.ApplyLabel(price, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        titleLine.AddChild(price);
        info.AddChild(titleLine);

        var description = new Label
        {
            Text = string.Empty,
            ClipText = true,
            VerticalAlignment = VerticalAlignment.Center,
        };
        UiStyles.ApplyLabel(description, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Muted);
        UiStyles.ApplyEllipsis(description);
        info.AddChild(description);
        outer.AddChild(info);

        var detail = new TouchTarget
        {
            Text = "详情",
            CustomMinimumSize = new Vector2(96, 60),
        };
        UiStyles.ApplyDenseButtonStyle(detail);

        var buy = new TouchTarget
        {
            Text = "购买",
            CustomMinimumSize = new Vector2(130, 66),
        };
        UiStyles.ApplyDenseButtonStyle(buy);

        var row = new Row
        {
            Slot = slot,
            Parent = outer,
            Name = name,
            Rarity = rarity,
            Description = description,
            Price = price,
            Detail = detail,
            Buy = buy,
        };
        detail.Pressed += () => OnDetailPressed(row);
        buy.Pressed += () => OnBuyPressed(row);
        outer.AddChild(detail);
        outer.AddChild(buy);
        _rows.Add(row);
        return outer;
    }

    /// <summary>详情只转发当前行技能 id；空槽位不打开浮层。</summary>
    private void OnDetailPressed(Row row)
    {
        if (string.IsNullOrEmpty(row.SkillId))
        {
            return;
        }

        EmitSignal(SignalName.DetailRequested, row.SkillId);
    }

    /// <summary>按钮意图只按当前货架内容发出；空槽/已售不产生命令。</summary>
    private void OnBuyPressed(Row row)
    {
        if (string.IsNullOrEmpty(row.SkillId))
        {
            return;
        }

        EmitSignal(SignalName.BuyRequested, row.SkillId);
    }

    private Row? FindRow(int slot)
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].Slot == slot)
            {
                return _rows[i];
            }
        }

        return null;
    }

    private static string RarityName(SkillRarity rarity)
    {
        return rarity switch
        {
            SkillRarity.Common => "普通",
            SkillRarity.Rare => "稀有",
            SkillRarity.Legendary => "传说",
            _ => string.Empty,
        };
    }

}
