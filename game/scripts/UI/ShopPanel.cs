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
    public const float PanelHeight = 324f;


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
        public Button Buy = null!;
        public Button Detail = null!;
        public Label Count = null!;
    }

    private readonly List<Row> _rows = new();
    private Tween? _slideTween;
    private bool _shown;
    private Label _title = null!;
    private Label _goldLabel = null!;
    private VBoxContainer _rowBox = null!;
    private EmptyState _emptyState = null!;
    private Label _guidance = null!;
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
        _guidance = PanelChrome.AddGuidance((VBoxContainer)_title.GetParent().GetParent());
        _emptyState = PanelChrome.MakeEmptyState(
            "gift",
            "商店今天没有可卖的动物",
            "去种地",
            () => EmitSignal(SignalName.NextStepRequested, "seeds"));
        _emptyState.Visible = false;
        _rowBox.AddChild(_emptyState);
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
        UiStyles.ApplyPanelChrome(_title, _goldLabel, _closeButton);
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
        string guidance = string.Empty;
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            int count = _host.Simulation.Rules.Production.AnimalCount(row.AnimalHandle);
            row.Count.Text = "已养 " + count;
            CommandResult check = _host.ValidateBuyAnimal(row.AnimalId);
            row.Buy.Disabled = !check.IsSuccess;
            if (!check.IsSuccess
                && guidance.Length == 0
                && CommandErrorText.NeedsGuidance(check.Error))
            {
                guidance = check.Error == CommandError.NoFreeCell
                    ? "畜栏已满（满仓），先收获或扩建"
                    : CommandErrorText.Guidance(check);
            }
        }

        _emptyState.Visible = _rows.Count == 0;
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
