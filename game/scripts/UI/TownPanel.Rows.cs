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

        // 排序键只读内容表既有静态字段（名称 / 开放费 / 首次入股金额），不读 Rules。
        string nameText = string.Empty;
        long cost = 0;
        ISimulation? simulation = _host?.Simulation;
        if (simulation is not null)
        {
            if (investment)
            {
                if (simulation.Content.Investments.TryGet(
                        id,
                        out InvestmentDef? definition,
                        out _)
                    && definition is not null)
                {
                    nameText = definition.Name ?? string.Empty;
                    cost = definition.Cost;
                }
            }
            else if (simulation.Content.Places.TryGet(
                    id,
                    out PlaceDef? placeDefinition,
                    out _)
                && placeDefinition is not null)
            {
                nameText = placeDefinition.Name ?? string.Empty;
                cost = placeDefinition.Cost;
            }
        }

        if (investment)
        {
            _investmentRows.Add(new Row
            {
                Id = id,
                NameText = nameText,
                Cost = cost,
                Info = info,
                Detail = detail,
                Action = action,
            });
        }
        else
        {
            _placeRows.Add(new Row
            {
                Id = id,
                NameText = nameText,
                Cost = cost,
                Info = info,
                Detail = detail,
                Action = action,
            });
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
        UiStyles.ApplyCompactButtonStyle(_searchClear);
        for (int i = 0; i < _filterButtons.Count; i++)
        {
            UiStyles.ApplyCompactButtonStyle(_filterButtons[i]);
        }

        if (_sortButton is not null)
        {
            UiStyles.ApplyCompactButtonStyle(_sortButton);
        }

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
