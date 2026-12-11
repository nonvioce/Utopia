using System;
using System.Collections.Generic;
using Funfun.Game.Sim;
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

    private const float SlideDistance = 28f;
    private const float SlideSeconds = 0.15f;

    [Signal]
    public delegate void BuyRequestedEventHandler(string skillId);

    [Signal]
    public delegate void RefreshRequestedEventHandler();

    [Signal]
    public delegate void CloseRequestedEventHandler();

    /// <summary>点「详情」只转发技能 id；详情内容由 Hud 从 Content/Rules 读取。</summary>
    [Signal]
    public delegate void DetailRequestedEventHandler(string skillId);

    private sealed class Row
    {
        public int Slot;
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
    private SimHost? _host;
    private long _gold;

    public bool IsOpen => _shown;

    public int RowCount => _rows.Count;

    public override void _Ready()
    {
        _title = GetNode<Label>("SkillShopVBox/HeaderRow/SkillShopTitle");
        _refreshInfo = GetNode<Label>("SkillShopVBox/HeaderRow/SkillShopRefreshInfo");
        _goldLabel = GetNode<Label>("SkillShopVBox/HeaderRow/SkillShopGoldLabel");
        _refreshButton = GetNode<Button>("SkillShopVBox/HeaderRow/SkillShopRefreshButton");
        _closeButton = GetNode<Button>("SkillShopVBox/HeaderRow/SkillShopCloseButton");
        _rowBox = GetNode<VBoxContainer>("SkillShopVBox/SkillShopScroll/SkillShopRows");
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
        Color text = new(0.97f, 0.91f, 0.79f);
        _title.AddThemeColorOverride("font_color", text);
        _title.AddThemeFontSizeOverride("font_size", 28);
        _refreshInfo.AddThemeColorOverride("font_color", text);
        _refreshInfo.AddThemeFontSizeOverride("font_size", 19);
        _goldLabel.AddThemeColorOverride("font_color", text);
        _goldLabel.AddThemeFontSizeOverride("font_size", 24);
        UiStyles.ApplyButtonStyle(_refreshButton);
        _refreshButton.AddThemeFontSizeOverride("font_size", 22);
        UiStyles.ApplyButtonStyle(_closeButton);
        _closeButton.AddThemeFontSizeOverride("font_size", 24);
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
        _refreshButton.Disabled = !_host.CanRefreshSkillShop();

        int ticksPerDay = Math.Max(1, content.Time.TicksPerDay);
        long until = rules.TicksUntilShopRefresh();
        long days = (until + ticksPerDay - 1) / ticksPerDay;
        _refreshInfo.Text = "下次自动刷新 " + days + " 天";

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
                row.Description.Text = "本期没有可上架的技能。";
                row.Price.Text = "—";
                row.Buy.Text = "购买";
                row.Buy.Disabled = true;
                row.Detail.Disabled = true;
                continue;
            }

            row.SkillId = definition.Id;
            row.Detail.Disabled = false;
            row.Name.Text = definition.Name;
            row.Rarity.Text = RarityName(definition.Rarity);
            row.Rarity.AddThemeColorOverride("font_color", UiStyles.RarityColor(definition.Rarity));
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
                row.Buy.Disabled = !_host.CanBuySkill(definition.Id);
            }
        }
    }

    /// <summary>0.15 秒从操作栏后方向上滑入并淡入；已打开时只刷新内容。</summary>
    public void OpenPanel()
    {
        Refresh();
        if (_shown)
        {
            return;
        }

        _shown = true;
        Visible = true;
        RestartSlide(-PanelHeight + SlideDistance, 0f, -PanelHeight, 1f);
    }

    /// <summary>0.15 秒下滑淡出，结束后才真正隐藏。</summary>
    public void ClosePanel()
    {
        if (!Visible || !_shown)
        {
            Visible = false;
            return;
        }

        _shown = false;
        RestartSlide(Position.Y, Modulate.A, -PanelHeight + SlideDistance, 0f);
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
    }

    private HBoxContainer MakeRow(int slot)
    {
        var outer = new HBoxContainer
        {
            CustomMinimumSize = new Vector2(0, 70),
        };
        outer.AddThemeConstantOverride("separation", 10);

        var info = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        info.AddThemeConstantOverride("separation", 2);

        var titleLine = new HBoxContainer();
        titleLine.AddThemeConstantOverride("separation", 10);

        var name = new Label
        {
            Text = "—",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
        };
        name.AddThemeFontSizeOverride("font_size", 23);
        name.AddThemeColorOverride("font_color", new Color(0.97f, 0.91f, 0.79f));
        titleLine.AddChild(name);

        var rarity = new Label
        {
            Text = string.Empty,
            CustomMinimumSize = new Vector2(84, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        rarity.AddThemeFontSizeOverride("font_size", 19);
        rarity.AddThemeColorOverride("font_color", new Color(0.97f, 0.91f, 0.79f));
        titleLine.AddChild(rarity);

        var price = new Label
        {
            Text = "—",
            CustomMinimumSize = new Vector2(120, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        price.AddThemeFontSizeOverride("font_size", 22);
        price.AddThemeColorOverride("font_color", new Color(0.97f, 0.91f, 0.79f));
        titleLine.AddChild(price);
        info.AddChild(titleLine);

        var description = new Label
        {
            Text = string.Empty,
            ClipText = true,
            VerticalAlignment = VerticalAlignment.Center,
        };
        description.AddThemeFontSizeOverride("font_size", 18);
        description.AddThemeColorOverride("font_color", new Color(0.85f, 0.82f, 0.74f));
        info.AddChild(description);
        outer.AddChild(info);

        var detail = new Button
        {
            Text = "详情",
            CustomMinimumSize = new Vector2(96, 60),
        };
        UiStyles.ApplyButtonStyle(detail);
        detail.AddThemeFontSizeOverride("font_size", 22);

        var buy = new Button
        {
            Text = "购买",
            CustomMinimumSize = new Vector2(130, 66),
        };
        UiStyles.ApplyButtonStyle(buy);
        buy.AddThemeFontSizeOverride("font_size", 24);

        var row = new Row
        {
            Slot = slot,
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

    private void RestartSlide(float fromY, float fromAlpha, float toY, float toAlpha)
    {
        _slideTween?.Kill();
        _slideTween = null;
        Position = new Vector2(Position.X, fromY);
        Modulate = new Color(1f, 1f, 1f, fromAlpha);

        _slideTween = CreateTween();
        _slideTween.SetParallel(true);
        _slideTween.TweenProperty(this, "position:y", toY, SlideSeconds)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        _slideTween.TweenProperty(this, "modulate:a", toAlpha, SlideSeconds);
        _slideTween.Chain().TweenCallback(Callable.From(FinishSlide));
    }

    private void FinishSlide()
    {
        _slideTween = null;
        if (_shown)
        {
            Position = new Vector2(Position.X, -PanelHeight);
            Modulate = Colors.White;
            return;
        }

        Visible = false;
        Modulate = new Color(1f, 1f, 1f, 0f);
    }
}
