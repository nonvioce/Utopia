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

    private void BuildRows()
    {
        ClearRows(_licenseList, _licenseRows);
        ClearRows(_researchList, _researchRows);
        if (_host is null)
        {
            return;
        }

        IContent content = _host.Simulation.Content;
        for (int handle = 0; handle < content.Licenses.Count; handle++)
        {
            LicenseDef definition = content.Licenses[handle];
            _licenseList.AddChild(MakeRow(definition.Id, research: false));
        }

        List<int> researchOrder = ResearchOrder(content);
        for (int i = 0; i < researchOrder.Count; i++)
        {
            ResearchDef definition = content.Research[researchOrder[i]];
            _researchList.AddChild(MakeRow(definition.Id, research: true));
        }

        if (content.Licenses.Count == 0)
        {
            _licenseList.AddChild(PanelChrome.MakeEmptyState(
                "crown",
                "还没有可解锁的执照",
                "去种地",
                () => EmitSignal(SignalName.NextStepRequested, "seeds")));
        }

        if (researchOrder.Count == 0)
        {
            _researchList.AddChild(PanelChrome.MakeEmptyState(
                "book",
                "还没有可研究的项目",
                "去种地",
                () => EmitSignal(SignalName.NextStepRequested, "seeds")));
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

    private HBoxContainer MakeRow(string id, bool research)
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
            if (research)
            {
                EmitSignal(SignalName.ResearchDetailRequested, id);
            }
            else
            {
                EmitSignal(SignalName.LicenseDetailRequested, id);
            }
        };
        var action = new TouchTarget { Text = "购买", CustomMinimumSize = new Vector2(112, 48) };
        action.Pressed += () =>
        {
            if (research)
            {
                EmitSignal(SignalName.BuyResearchRequested, id);
            }
            else
            {
                EmitSignal(SignalName.BuyLicenseRequested, id);
            }
        };

        parent.AddChild(info);
        parent.AddChild(detail);
        parent.AddChild(action);
        if (research)
        {
            _researchRows.Add(new Row
            {
                Id = id,
                Research = true,
                Info = info,
                Detail = detail,
                Action = action,
            });
        }
        else
        {
            _licenseRows.Add(new Row
            {
                Id = id,
                Info = info,
                Detail = detail,
                Action = action,
            });
        }

        return parent;
    }

    /// <summary>按前置深度排序，浅层在前；同层按内容表句柄序。</summary>
    private static List<int> ResearchOrder(IContent content)
    {
        var order = new List<int>();
        var depths = new Dictionary<int, int>();
        for (int handle = 0; handle < content.Research.Count; handle++)
        {
            depths[handle] = ResearchDepth(content, handle, 0);
            order.Add(handle);
        }

        order.Sort((a, b) =>
        {
            int depth = depths[a].CompareTo(depths[b]);
            return depth != 0 ? depth : a.CompareTo(b);
        });
        return order;
    }

    private static int ResearchDepth(IContent content, int handle, int guard)
    {
        if (guard > content.Research.Count)
        {
            return 0;
        }

        string requires = content.Research[handle].Requires;
        if (string.IsNullOrEmpty(requires)
            || !content.Research.TryGet(requires, out _, out int parent))
        {
            return 0;
        }

        return ResearchDepth(content, parent, guard + 1) + 1;
    }

    private static string ResearchIndent(IContent content, int handle)
    {
        int depth = ResearchDepth(content, handle, 0);
        return depth <= 0 ? string.Empty : new string('·', depth) + " ";
    }

    private static string PrerequisiteText(IContent content, ResearchDef definition, bool met)
    {
        if (string.IsNullOrEmpty(definition.Requires))
        {
            return "无前置";
        }

        string name = content.Research.TryGet(definition.Requires, out ResearchDef? required, out _)
            && required is not null
            ? required.Name
            : definition.Requires;
        return "前置 " + name + (met ? " 已满足" : " 未满足");
    }

    private static string EffectText(IContent content, ResearchDef definition)
    {
        return definition.Effect switch
        {
            ResearchEffect.SellBp => "全局售价 " + Percent(definition.Value),
            ResearchEffect.CropSellBp => CropName(content, definition.Target)
                + "售价 " + Percent(definition.Value),
            ResearchEffect.UnlockCrop => "解锁作物 " + CropName(content, definition.Target),
            _ => definition.Effect.ToString(),
        };
    }

    private static string Percent(int bp) =>
        (bp / 100.0).ToString("+0.#;-0.#;0") + "%";

    private static string CropName(IContent content, string cropId) =>
        content.Crops.TryGet(cropId, out CropDef? definition, out _) && definition is not null
            ? definition.Name
            : cropId;

    private static string CoverageText(IContent content, LicenseDef definition)
    {
        var names = new List<string>();
        for (int i = 0; i < definition.Targets.Count; i++)
        {
            names.Add(TargetName(content, definition.Kind, definition.Targets[i]));
        }

        string label = definition.Kind switch
        {
            LicenseKind.Building => "覆盖建筑 ",
            LicenseKind.Recipe => "覆盖配方 ",
            _ => "覆盖作物 ",
        };
        return label + (names.Count == 0 ? "无" : string.Join("/", names));
    }

    internal static string TargetName(IContent content, LicenseKind kind, string id)
    {
        switch (kind)
        {
            case LicenseKind.Crop:
                return content.Crops.TryGet(id, out CropDef? crop, out _) && crop is not null
                    ? crop.Name
                    : id;

            case LicenseKind.Building:
                return content.Buildings.TryGet(id, out BuildingDef? building, out _)
                    && building is not null
                    ? building.Name
                    : id;

            case LicenseKind.Recipe:
                if (content.FactoryRecipes.TryGet(id, out FactoryRecipeDef? factory, out _)
                    && factory is not null)
                {
                    return factory.Name;
                }

                return content.CombinationRecipes.TryGet(
                        id,
                        out CombinationRecipeDef? combination,
                        out _)
                    && combination is not null
                    ? combination.Name
                    : id;

            default:
                return id;
        }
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
        UiStyles.ApplyLabel(_licenseTitle, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Gold);
        UiStyles.ApplyLabel(_researchTitle, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Gold);
        UiStyles.ApplyCloseButton(_closeButton);
        UiStyles.ApplyCompactButtonStyle(_searchClear);

        StyleRows(_licenseRows);
        StyleRows(_researchRows);
        for (int i = 0; i < _filterButtons.Count; i++)
        {
            UiStyles.ApplyCompactButtonStyle(_filterButtons[i]);
        }

        if (_sortButton is not null)
        {
            UiStyles.ApplyCompactButtonStyle(_sortButton);
        }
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
