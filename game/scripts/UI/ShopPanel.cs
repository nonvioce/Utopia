using System.Collections.Generic;
using Funfun.Game.Sim;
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
    public const float PanelHeight = 324f;

    private const float SlideDistance = 28f;
    private const float SlideSeconds = 0.15f;

    [Signal]
    public delegate void BuyRequestedEventHandler(string animalId);

    [Signal]
    public delegate void CloseRequestedEventHandler();

    private sealed class Row
    {
        public string AnimalId = string.Empty;
        public int AnimalHandle;
        public Button Buy = null!;
        public Label Count = null!;
    }

    private readonly List<Row> _rows = new();
    private Tween? _slideTween;
    private bool _shown;
    private Label _title = null!;
    private Label _goldLabel = null!;
    private VBoxContainer _rowBox = null!;
    private Button _closeButton = null!;
    private SimHost? _host;
    private long _gold;

    public bool IsOpen => _shown;

    public int RowCount => _rows.Count;

    public override void _Ready()
    {
        _title = GetNode<Label>("ShopVBox/HeaderRow/ShopTitle");
        _goldLabel = GetNode<Label>("ShopVBox/HeaderRow/ShopGoldLabel");
        _closeButton = GetNode<Button>("ShopVBox/HeaderRow/ShopCloseButton");
        _rowBox = GetNode<VBoxContainer>("ShopVBox/ShopScroll/ShopRows");
        Modulate = new Color(1f, 1f, 1f, 0f);
        _closeButton.Pressed += () => EmitSignal(SignalName.CloseRequested);
    }

    public void Bind(SimHost host)
    {
        _host = host;
        BuildRows();
        Refresh();
    }

    /// <summary>HUD 主题统一入口：标题、金币与关闭按钮。</summary>
    public void ApplyStyles()
    {
        Color text = new(0.97f, 0.91f, 0.79f);
        _title.AddThemeColorOverride("font_color", text);
        _title.AddThemeFontSizeOverride("font_size", 30);
        _goldLabel.AddThemeColorOverride("font_color", text);
        _goldLabel.AddThemeFontSizeOverride("font_size", 26);
        UiStyles.ApplyButtonStyle(_closeButton);
        _closeButton.AddThemeFontSizeOverride("font_size", 26);
    }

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
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            int count = _host.Simulation.Rules.Production.AnimalCount(row.AnimalHandle);
            row.Count.Text = "已养 " + count;
            row.Buy.Disabled = !_host.CanBuyAnimal(row.AnimalId);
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

        IContentTable<AnimalDef> animals = _host.Simulation.Content.Animals;
        for (int i = 0; i < animals.Count; i++)
        {
            AnimalDef definition = animals[i];
            _rowBox.AddChild(MakeRow(definition, i));
        }
    }

    private HBoxContainer MakeRow(AnimalDef definition, int handle)
    {
        var row = new HBoxContainer
        {
            CustomMinimumSize = new Vector2(0, 84),
        };
        row.AddThemeConstantOverride("separation", 10);

        var info = new Label
        {
            Text = definition.Name + " · " + ProductName(definition.Product)
                + "×" + definition.YieldUnits + " · " + definition.BuyCost + " 金",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
        };
        info.AddThemeFontSizeOverride("font_size", 26);
        info.AddThemeColorOverride("font_color", new Color(0.97f, 0.91f, 0.79f));
        row.AddChild(info);

        var count = new Label
        {
            Text = "已养 0",
            CustomMinimumSize = new Vector2(130, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        count.AddThemeFontSizeOverride("font_size", 24);
        count.AddThemeColorOverride("font_color", new Color(0.97f, 0.91f, 0.79f));
        row.AddChild(count);

        var buy = new Button
        {
            Text = "购买",
            CustomMinimumSize = new Vector2(150, 72),
        };
        UiStyles.ApplyButtonStyle(buy);
        buy.AddThemeFontSizeOverride("font_size", 26);
        buy.Pressed += () => EmitSignal(SignalName.BuyRequested, definition.Id);
        row.AddChild(buy);

        _rows.Add(new Row
        {
            AnimalId = definition.Id,
            AnimalHandle = handle,
            Buy = buy,
            Count = count,
        });
        return row;
    }

    private string ProductName(string productId)
    {
        return _host is not null
            && _host.Simulation.Content.Crops.TryGet(productId, out CropDef? crop, out _)
            && crop is not null
            ? crop.Name
            : productId;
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
