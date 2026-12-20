using System;
using System.Collections.Generic;
using System.Linq;
using Funfun.Game.Assets;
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

    /// <summary>
    /// 已习得列表：只读 Rules.Skills.Granted 与 Content.Skills，按当前排序构建；
    /// 稀有度降序/名称排序均保持同键的获得顺序（稳定），不重建货架行。
    /// </summary>
    private void RefreshOwned()
    {
        foreach (Node child in _ownedBox.GetChildren())
        {
            if (child == _ownedEmpty)
            {
                continue;
            }

            _ownedBox.RemoveChild(child);
            child.QueueFree();
        }

        _ownedRows.Clear();
        if (_host is null)
        {
            _ownedSearchEmpty = false;
            _ownedRarityEmpty = false;
            return;
        }

        IContent content = _host.Simulation.Content;
        IReadOnlyList<int> granted = _host.Simulation.Rules.Skills.Granted;
        var definitions = new List<SkillDef>(granted.Count);
        for (int i = 0; i < granted.Count; i++)
        {
            int handle = granted[i];
            if (!content.Skills.Contains(handle))
            {
                continue;
            }

            definitions.Add(content.Skills[handle]);
        }

        bool hasGranted = definitions.Count > 0;
        var rarityFiltered = new List<SkillDef>(definitions.Count);
        for (int i = 0; i < definitions.Count; i++)
        {
            if (MatchesOwnedRarity(definitions[i], _ownedRarity))
            {
                rarityFiltered.Add(definitions[i]);
            }
        }

        var filtered = new List<SkillDef>(rarityFiltered.Count);
        for (int i = 0; i < rarityFiltered.Count; i++)
        {
            if (MatchesOwnedSearch(rarityFiltered[i], _ownedSearch))
            {
                filtered.Add(rarityFiltered[i]);
            }
        }

        _ownedSearchEmpty = hasGranted && _ownedSearch.Length > 0 && filtered.Count == 0;
        _ownedRarityEmpty = hasGranted
            && !_ownedSearchEmpty
            && _ownedRarity.Length > 0
            && rarityFiltered.Count == 0;
        List<SkillDef> ordered = _ownedSort switch
        {
            OwnedSortRarity => filtered.OrderByDescending(definition => definition.Rarity).ToList(),
            OwnedSortName => filtered
                .OrderBy(definition => definition.Name ?? string.Empty, StringComparer.Ordinal)
                .ThenBy(definition => definition.Id ?? string.Empty, StringComparer.Ordinal)
                .ToList(),
            _ => filtered,
        };
        for (int i = 0; i < ordered.Count; i++)
        {
            OwnedRow row = MakeOwnedRow(ordered[i]);
            _ownedRows.Add(row);
            _ownedBox.AddChild(row.Parent);
        }

        _ownedBox.MoveChild(_ownedEmpty, _ownedBox.GetChildCount() - 1);
        if (!hasGranted)
        {
            _ownedEmpty.Configure(
                ResourceCatalog.Instance.KitIcon("star"),
                "还没有习得技能",
                "看货架",
                () => SetMode(ModeShelf));
            _ownedEmpty.Visible = true;
        }
        else if (_ownedSearchEmpty)
        {
            _ownedEmpty.Configure(
                ResourceCatalog.Instance.KitIcon("star"),
                "没有匹配的技能",
                "清除搜索",
                ClearOwnedSearch);
            _ownedEmpty.Visible = true;
        }
        else if (_ownedRarityEmpty)
        {
            _ownedEmpty.Configure(
                ResourceCatalog.Instance.KitIcon("star"),
                "这一稀有度还没有习得",
                "看全部稀有度",
                ResetOwnedRarity);
            _ownedEmpty.Visible = true;
        }
        else
        {
            _ownedEmpty.Configure(
                ResourceCatalog.Instance.KitIcon("star"),
                "还没有习得技能",
                "看货架",
                () => SetMode(ModeShelf));
            _ownedEmpty.Visible = false;
        }
    }

    private OwnedRow MakeOwnedRow(SkillDef definition)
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
            Text = definition.Name,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
        };
        UiStyles.ApplyLabel(name, UiStyles.LabelTier.Body, UiStyles.LabelRole.Ink);
        UiStyles.ApplyEllipsis(name);
        titleLine.AddChild(name);

        string rarityText = RarityName(definition.Rarity);
        var rarity = new Label
        {
            Text = rarityText,
            CustomMinimumSize = new Vector2(76, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = rarityText.Length > 0,
        };
        UiStyles.ApplyRarityTag(rarity, definition.Rarity);
        titleLine.AddChild(rarity);

        info.AddChild(titleLine);

        var description = new Label
        {
            Text = definition.Description,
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

        var row = new OwnedRow
        {
            Parent = outer,
            SkillId = definition.Id,
            Name = name,
            Rarity = rarity,
            Description = description,
            Detail = detail,
        };
        detail.Pressed += () => EmitSignal(SignalName.DetailRequested, definition.Id);
        outer.AddChild(detail);
        return row;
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

    private static bool MatchesOwnedRarity(SkillDef definition, string rarity)
    {
        if (rarity.Length == 0)
        {
            return true;
        }

        string mapped = definition.Rarity switch
        {
            SkillRarity.Common => OwnedRarityCommon,
            SkillRarity.Rare => OwnedRarityRare,
            SkillRarity.Legendary => OwnedRarityLegendary,
            _ => string.Empty,
        };
        return string.Equals(mapped, rarity, StringComparison.Ordinal);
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
