using System.Collections.Generic;
using Funfun.Game.Assets;
using Funfun.Game.Sim;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 仓库面板：库存格子、选中态、估值与卖货入口。
/// 只读 Rules/Content 并发出「卖哪个、卖多少」的意图，不执行命令、不自己算价格。
/// </summary>
public partial class WarehousePanel : VBoxContainer
{
    [Signal]
    public delegate void SellRequestedEventHandler(string cropId, int units);

    private readonly Dictionary<string, Button> _buttons = new();
    private Label _title = null!;
    private Button _sellOne = null!;
    private Button _sellAll = null!;
    private GridContainer _grid = null!;
    private SimHost? _host;
    private string _cropId = string.Empty;

    public string SelectedCropId => _cropId;

    public override void _Ready()
    {
        _title = GetNode<Label>("WarehouseHeader/WarehouseTitle");
        _sellOne = GetNode<Button>("WarehouseHeader/SellOneButton");
        _sellAll = GetNode<Button>("WarehouseHeader/SellAllButton");
        _grid = GetNode<GridContainer>("WarehouseScroll/WarehouseGrid");
        _sellOne.Pressed += () => SellSelected(1);
        _sellAll.Pressed += () => SellSelected(SelectedStock());
    }

    public void Bind(SimHost host) => _host = host;

    /// <summary>HUD 主题统一入口：字体大小、颜色与按钮样式。</summary>
    public void ApplyStyles()
    {
        _title.AddThemeFontSizeOverride("font_size", 24);
        _title.AddThemeColorOverride("font_color", new Color(0.97f, 0.91f, 0.79f));
        // 估值 + 作物 + 单价挤在一行：裁切，避免撑高底栏或盖住卖货按钮。
        _title.ClipText = true;
        _sellOne.AddThemeFontSizeOverride("font_size", 26);
        _sellAll.AddThemeFontSizeOverride("font_size", 26);
        UiStyles.ApplyButtonStyle(_sellOne);
        UiStyles.ApplyButtonStyle(_sellAll);
    }

    /// <summary>重新读取库存并刷新格子；选中项尽量保留。</summary>
    public void Refresh()
    {
        ClearChildren(_grid);
        _buttons.Clear();
        if (_host is null)
        {
            _title.Text = "仓库";
            return;
        }

        IContentTable<CropDef> crops = _host.Simulation.Content.Crops;
        int firstStocked = -1;
        for (int i = 0; i < crops.Count; i++)
        {
            if (firstStocked < 0 && _host.Simulation.Rules.Inventory.CountUnits(i) > 0)
            {
                firstStocked = i;
            }
        }

        bool selectionValid = !string.IsNullOrEmpty(_cropId) && crops.TryGet(_cropId, out _, out _);
        if (!selectionValid)
        {
            _cropId = firstStocked >= 0
                ? crops[firstStocked].Id
                : (crops.Count > 0 ? crops[0].Id : string.Empty);
        }

        var group = new ButtonGroup { AllowUnpress = false };
        for (int i = 0; i < crops.Count; i++)
        {
            CropDef definition = crops[i];
            int units = _host.Simulation.Rules.Inventory.CountUnits(i);
            Button button = MakeCell(definition, units, group);
            _grid.AddChild(button);
            _buttons[definition.Id] = button;
        }

        SyncPress();
        UpdateHeader();
        UpdateButtons();
    }

    /// <summary>选中某个作物；只改表现层选中态，不发命令。</summary>
    public void SelectCrop(string cropId)
    {
        if (string.IsNullOrEmpty(cropId) || _cropId == cropId)
        {
            return;
        }

        _cropId = cropId;
        SyncPress();
        UpdateHeader();
        UpdateButtons();
    }

    /// <summary>请求卖出当前选中的作物；实际执行由 HUD/Main 转给 SimHost。</summary>
    public void SellSelected(int units)
    {
        if (units <= 0 || string.IsNullOrEmpty(_cropId))
        {
            return;
        }

        EmitSignal(SignalName.SellRequested, _cropId, units);
    }

    public int SelectedStock()
    {
        return TryGetCrop(out _, out int handle)
            ? _host!.Simulation.Rules.Inventory.CountUnits(handle)
            : 0;
    }

    private bool TryGetCrop(out CropDef? definition, out int handle)
    {
        definition = null;
        handle = -1;
        return _host is not null
            && !string.IsNullOrEmpty(_cropId)
            && _host.Simulation.Content.Crops.TryGet(_cropId, out definition, out handle);
    }

    private void SyncPress()
    {
        foreach ((string cropId, Button button) in _buttons)
        {
            button.SetPressedNoSignal(cropId == _cropId);
        }
    }

    private void UpdateHeader()
    {
        if (_host is null)
        {
            _title.Text = "仓库";
            return;
        }

        long value = _host.Simulation.Rules.Inventory.BarnValue();
        string text = "仓库 · 估值 " + value;
        if (TryGetCrop(out CropDef? definition, out int handle) && definition is not null)
        {
            int units = _host.Simulation.Rules.Inventory.CountUnits(handle);
            text += " · " + definition.Name + " ×" + units;
            if (units > 0)
            {
                text += " · 单价 " + _host.Simulation.Rules.Price.SellValue(handle, 1);
            }
        }

        _title.Text = text;
    }

    private void UpdateButtons()
    {
        int units = SelectedStock();
        bool hasSelection = units > 0 && TryGetCrop(out _, out _);
        _sellOne.Disabled = !hasSelection || !_host!.CanSell(_cropId, 1);
        _sellAll.Disabled = !hasSelection || !_host!.CanSell(_cropId, units);
    }

    private Button MakeCell(CropDef definition, int units, ButtonGroup group)
    {
        // 固定高度，保证「操作/仓库/种子」三块面板切换时底栏不改变高度。
        var button = new Button
        {
            CustomMinimumSize = new Vector2(100, 88),
            ToggleMode = true,
            ButtonGroup = group,
            ClipContents = true,
        };
        UiStyles.ApplyButtonStyle(button);
        // 选中态用更亮的米黄，避免和普通按下态混淆。
        button.AddThemeStyleboxOverride("pressed", UiStyles.MakeButtonBox(new Color(1f, 0.92f, 0.70f)));

        string cropId = definition.Id;
        button.Pressed += () => SelectCrop(cropId);

        var content = new VBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        content.AddThemeConstantOverride("separation", 0);
        button.AddChild(content);
        content.SetAnchorsPreset(LayoutPreset.FullRect);

        var icon = new TextureRect
        {
            Texture = ResourceCatalog.Instance.CropIcon(definition),
            CustomMinimumSize = new Vector2(36, 36),
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        content.AddChild(icon);

        var name = new Label
        {
            Text = definition.Name,
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.Off,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        name.AddThemeFontSizeOverride("font_size", 20);
        name.AddThemeColorOverride("font_color", new Color(0.22f, 0.13f, 0.08f));
        content.AddChild(name);

        var count = new Label
        {
            Text = "×" + units,
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        count.AddThemeFontSizeOverride("font_size", 22);
        // 格子是米黄按钮底色，数量用深色才不糊；0 库存压灰但仍可读。
        count.AddThemeColorOverride("font_color", units > 0
            ? new Color(0.36f, 0.18f, 0.02f)
            : new Color(0.45f, 0.40f, 0.36f));
        content.AddChild(count);
        return button;
    }

    private static void ClearChildren(Node parent)
    {
        foreach (Node child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }
}
