using System;
using System.Collections.Generic;
using Funfun.Game.Assets;
using Funfun.Game.Sim;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 仓库面板：库存格子、名称搜索、分类筛选（全部/作物/产物）、排序（数量/单价升降序）、选中态、估值与卖货入口。
/// 只读 Rules/Content 并发出「卖哪个、卖多少」的意图，不执行命令、不自己算价格；
/// 分类只看 CropDef.Plantable，名称匹配只读 CropDef.Name，单价只取 Rules.Price.SellValue(handle, 1)。
/// </summary>
public partial class WarehousePanel : VBoxContainer
{

    private bool TryGetCrop(out CropDef? definition, out int handle)
    {
        definition = null;
        handle = -1;
        return _host is not null
            && !string.IsNullOrEmpty(_cropId)
            && _host.Simulation.Content.Crops.TryGet(_cropId, out definition, out handle);
    }

    private void PopulateSelectors()
    {
        _filterOption.Clear();
        _filterOption.AddItem("全部", 0);
        _filterOption.AddItem("作物", 1);
        _filterOption.AddItem("产物", 2);
        _filterOption.ItemSelected += index => SetFilter(index switch
        {
            1 => "crop",
            2 => "product",
            _ => "all",
        });

        _sortOption.Clear();
        _sortOption.AddItem("数量↓", 0);
        _sortOption.AddItem("数量↑", 1);
        _sortOption.AddItem("单价↓", 2);
        _sortOption.AddItem("单价↑", 3);
        _sortOption.ItemSelected += index => SetSort(index switch
        {
            1 => "qtyAsc",
            2 => "price",
            3 => "priceAsc",
            _ => "qty",
        });
        SyncSelectorSelection();
    }

    private void SyncSelectorSelection()
    {
        if (_filterOption is not null)
        {
            _filterOption.Selected = _filter switch
            {
                "crop" => 1,
                "product" => 2,
                _ => 0,
            };
        }

        if (_sortOption is not null)
        {
            _sortOption.Selected = _sort switch
            {
                "qtyAsc" => 1,
                "price" => 2,
                "priceAsc" => 3,
                _ => 0,
            };
        }
    }

    private static string NormalizeFilter(string? filter) => filter switch
    {
        "crop" => "crop",
        "product" => "product",
        _ => "all",
    };

    private static string NormalizeSort(string? sort) => (sort ?? string.Empty)
        .Trim()
        .ToLowerInvariant() switch
    {
        "qty" => "qty",
        "qtyasc" => "qtyAsc",
        "price" => "price",
        "priceasc" => "priceAsc",
        _ => "qty",
    };

    private static bool MatchesFilter(CropDef definition, string filter) => filter switch
    {
        "crop" => definition.Plantable,
        "product" => !definition.Plantable,
        _ => true,
    };

    /// <summary>搜索词归一：两侧去空白 + 小写（不区分大小写子串匹配）。</summary>
    private static string NormalizeSearch(string? text) =>
        (text ?? string.Empty).Trim().ToLowerInvariant();

    /// <summary>名称子串匹配：空查询全通过；只匹配 CropDef.Name（不匹配 Id/价格/数量）。</summary>
    private static bool MatchesSearch(CropDef definition, string normalizedQuery)
    {
        if (normalizedQuery.Length == 0)
        {
            return true;
        }

        return definition.Name.ToLowerInvariant()
            .Contains(normalizedQuery, StringComparison.Ordinal);
    }

    private int CompareEntries(Entry a, Entry b)
    {
        int primary = _sort switch
        {
            "qtyAsc" => a.Units.CompareTo(b.Units),
            "price" => b.UnitPrice.CompareTo(a.UnitPrice),
            "priceAsc" => a.UnitPrice.CompareTo(b.UnitPrice),
            _ => b.Units.CompareTo(a.Units),
        };
        if (primary != 0)
        {
            return primary;
        }

        int secondary = _sort == "price" || _sort == "priceAsc"
            ? b.Units.CompareTo(a.Units)
            : b.UnitPrice.CompareTo(a.UnitPrice);
        if (secondary != 0)
        {
            return secondary;
        }

        return string.CompareOrdinal(a.Definition.Id, b.Definition.Id);
    }

    private void ConfigureEmptyState(bool contentEmpty, bool searchEmpty, bool filterEmpty)
    {
        if (contentEmpty)
        {
            _emptyState.Configure(
                ResourceCatalog.Instance.KitIcon("bag"),
                "仓库里还没有作物，先去播种吧",
                "去选种子",
                () => EmitSignal(SignalName.NextStepRequested, "seeds"));
            return;
        }

        if (searchEmpty)
        {
            _emptyState.Configure(
                ResourceCatalog.Instance.KitIcon("bag"),
                "没有匹配的物品",
                "清除搜索",
                ClearSearch);
            return;
        }

        if (filterEmpty)
        {
            _emptyState.Configure(
                ResourceCatalog.Instance.KitIcon("bag"),
                "该分类暂无物品",
                "看全部",
                () => SetFilter("all"));
            return;
        }

        // 无空态时保持既有内容空默认文案（空态节点隐藏）。
        _emptyState.Configure(
            ResourceCatalog.Instance.KitIcon("bag"),
            "仓库里还没有作物，先去播种吧",
            "去选种子",
            () => EmitSignal(SignalName.NextStepRequested, "seeds"));
    }

    private static string OptionText(OptionButton option)
    {
        if (option is null || option.Selected < 0 || option.Selected >= option.ItemCount)
        {
            return string.Empty;
        }

        return option.GetItemText(option.Selected);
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

    private void SyncQuantity()
    {
        int stock = SelectedStock();
        int max = Mathf.Max(1, stock);
        _slider.MinValue = 1;
        _slider.MaxValue = max;
        _slider.Value = Mathf.Clamp((int)_slider.Value, 1, max);
        _slider.Editable = stock > 0;
        OnQuantityChanged();
    }

    private void OnQuantityChanged()
    {
        int quantity = Mathf.Max(1, SelectedQuantity);
        _quantityValue.Text = "×" + quantity;
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        if (_host is null)
        {
            return;
        }

        int stock = SelectedStock();
        int quantity = Mathf.Max(1, SelectedQuantity);
        bool hasSelection = stock > 0 && TryGetCrop(out _, out _);
        _sell.Disabled = !hasSelection || !_host!.CanSell(_cropId, Mathf.Min(quantity, stock));
        _qtyOne.Disabled = stock <= 0;
        _qtyTen.Disabled = stock <= 0;
        _qtyAll.Disabled = stock <= 0;
    }

    private Button MakeCell(Entry entry, ButtonGroup group)
    {
        CropDef definition = entry.Definition;
        int units = entry.Units;
        // 固定高度，保证「操作/仓库/种子」三块面板切换时底栏不改变高度。
        var button = new TouchTarget
        {
            CustomMinimumSize = new Vector2(120, 88),
            ToggleMode = true,
            ButtonGroup = group,
            ClipContents = true,
            TooltipText = definition.Name
                + " · 单价 " + PriceText(entry)
                + " · 库存 " + units,
        };
        // 选中态走主题 pressed 样式（金色），不再给单个格子挂 StyleBoxFlat。
        button.ThemeTypeVariation = "GridCellButton";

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
            CustomMinimumSize = new Vector2(48, 48),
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
        UiStyles.ApplyCaptionLabel(name);
        UiStyles.ApplyEllipsis(name);
        content.AddChild(name);

        // 行内小图标 + 名称 + 单价/库存：单价只显示 Rules.Price 结果（无库存退回 BasePrice）。
        var stats = new HBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        stats.AddThemeConstantOverride("separation", 8);
        content.AddChild(stats);

        var price = new Label
        {
            Text = PriceText(entry),
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        UiStyles.ApplyLabel(
            price,
            UiStyles.LabelTier.Dense,
            units > 0 ? UiStyles.LabelRole.Gold : UiStyles.LabelRole.Muted);
        stats.AddChild(price);

        var count = new Label
        {
            Text = "×" + units,
            HorizontalAlignment = HorizontalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        // 格子是米黄按钮底色，数量用深色才不糊；0 库存压灰但仍可读。
        UiStyles.ApplyLabel(
            count,
            UiStyles.LabelTier.Dense,
            units > 0 ? UiStyles.LabelRole.Ink : UiStyles.LabelRole.Muted);
        stats.AddChild(count);
        _priceLabels[definition.Id] = price;
        _countLabels[definition.Id] = count;
        return button;
    }

    private static string PriceText(Entry entry) => entry.UnitPrice + "金";

    private static void ClearChildren(Node parent)
    {
        foreach (Node child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }

    private readonly struct Entry
    {
        public Entry(CropDef definition, int units, long unitPrice)
        {
            Definition = definition;
            Units = units;
            UnitPrice = unitPrice;
        }

        public CropDef Definition { get; }

        public int Units { get; }

        public long UnitPrice { get; }
    }
}
