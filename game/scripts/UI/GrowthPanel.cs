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
    /// <summary>与工人 / 车库面板同一停靠位：固定高度，靠滚动容纳执照 + 研究。</summary>
    public const float PanelHeight = 380f;

    [Signal]
    public delegate void BuyLicenseRequestedEventHandler(string licenseId);

    [Signal]
    public delegate void BuyResearchRequestedEventHandler(string researchId);

    [Signal]
    public delegate void LicenseDetailRequestedEventHandler(string licenseId);

    [Signal]
    public delegate void ResearchDetailRequestedEventHandler(string researchId);

    [Signal]
    public delegate void CloseRequestedEventHandler();

    [Signal]
    public delegate void NextStepRequestedEventHandler(string target);

    private sealed class Row
    {
        public string Id = string.Empty;
        public bool Research;
        public Label Info = null!;
        public Button Detail = null!;
        public Button Action = null!;
    }

    private readonly List<Row> _licenseRows = new();
    private readonly List<Row> _researchRows = new();
    private Label _title = null!;
    private Label _goldLabel = null!;
    private Label _licenseTitle = null!;
    private Label _researchTitle = null!;
    private ScrollContainer _scroll = null!;
    private VBoxContainer _licenseList = null!;
    private VBoxContainer _researchList = null!;
    private Label _guidance = null!;
    private Button _closeButton = null!;
    private Tween? _slideTween;
    private bool _shown;
    private SimHost? _host;
    private long _gold;

    public int LicenseRowCount => _licenseRows.Count;

    public int ResearchRowCount => _researchRows.Count;

    public override void _Ready()
    {
        _title = GetNode<Label>("GrowthVBox/HeaderRow/GrowthTitle");
        _goldLabel = GetNode<Label>("GrowthVBox/HeaderRow/GrowthGoldLabel");
        _closeButton = GetNode<Button>("GrowthVBox/HeaderRow/GrowthCloseButton");
        _scroll = GetNode<ScrollContainer>("GrowthVBox/GrowthScroll");
        _licenseTitle = GetNode<Label>("GrowthVBox/GrowthScroll/GrowthRows/LicenseTitle");
        _licenseList = GetNode<VBoxContainer>("GrowthVBox/GrowthScroll/GrowthRows/LicenseList");
        _researchTitle = GetNode<Label>("GrowthVBox/GrowthScroll/GrowthRows/ResearchTitle");
        _researchList = GetNode<VBoxContainer>("GrowthVBox/GrowthScroll/GrowthRows/ResearchList");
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

    /// <summary>重读规则与研究树；按钮可用性全部来自 Validate，不在面板里判金币。</summary>
    public void Refresh()
    {
        if (_host is null)
        {
            return;
        }

        _goldLabel.Text = "金币 " + _gold;
        ISimulation simulation = _host.Simulation;
        IUnlockRules unlocks = simulation.Rules.Unlocks;
        int licensesUnlocked = 0;
        string guidance = string.Empty;
        for (int i = 0; i < _licenseRows.Count; i++)
        {
            Row row = _licenseRows[i];
            if (!simulation.Content.Licenses.TryGet(
                    row.Id,
                    out LicenseDef? definition,
                    out int handle)
                || definition is null)
            {
                row.Info.Text = "—";
                row.Action.Disabled = true;
                continue;
            }

            bool unlocked = unlocks.IsLicenseUnlocked(handle);
            if (unlocked)
            {
                licensesUnlocked++;
            }

            row.Info.Text = definition.Name
                + " · " + CoverageText(simulation.Content, definition)
                + " · " + (unlocked ? "已解锁" : definition.Cost + " 金");
            row.Action.Text = unlocked ? "已解锁" : "购买";
            CommandResult licenseCheck = _host.ValidateBuyLicense(definition.Id);
            row.Action.Disabled = unlocked || !licenseCheck.IsSuccess;
            if (!unlocked
                && !licenseCheck.IsSuccess
                && guidance.Length == 0
                && CommandErrorText.NeedsGuidance(licenseCheck.Error))
            {
                guidance = CommandErrorText.Guidance(licenseCheck);
            }
        }

        int researchDone = 0;
        for (int i = 0; i < _researchRows.Count; i++)
        {
            Row row = _researchRows[i];
            if (!simulation.Content.Research.TryGet(
                    row.Id,
                    out ResearchDef? definition,
                    out int handle)
                || definition is null)
            {
                row.Info.Text = "—";
                row.Action.Disabled = true;
                continue;
            }

            bool done = unlocks.IsResearchUnlocked(handle);
            bool prerequisiteMet = unlocks.IsResearchPrerequisiteMet(handle);
            if (done)
            {
                researchDone++;
            }

            row.Info.Text = ResearchIndent(simulation.Content, handle)
                + definition.Name
                + " · " + PrerequisiteText(simulation.Content, definition, prerequisiteMet)
                + " · " + EffectText(simulation.Content, definition)
                + " · " + (done ? "已完成" : definition.Cost + " 金");
            row.Action.Text = done ? "已完成" : "研究";
            CommandResult researchCheck = _host.ValidateBuyResearch(definition.Id);
            row.Action.Disabled = done || !researchCheck.IsSuccess;
            if (!done
                && !researchCheck.IsSuccess
                && guidance.Length == 0
                && CommandErrorText.NeedsGuidance(researchCheck.Error))
            {
                guidance = CommandErrorText.Guidance(researchCheck);
            }
        }

        _title.Text = "成长 · 执照 " + licensesUnlocked + "/" + _licenseRows.Count
            + " · 研究 " + researchDone + "/" + _researchRows.Count;
        PanelChrome.SetGuidance(_guidance, guidance);
    }

    public string GuidanceText => _guidance.Text;

    public bool GuidanceVisible => _guidance.Visible;

    public string LicenseRowText(string licenseId) => FindRow(_licenseRows, licenseId)?.Info.Text ?? string.Empty;

    public string ResearchRowText(string researchId) => FindRow(_researchRows, researchId)?.Info.Text ?? string.Empty;

    public bool LicenseBuyEnabled(string licenseId) =>
        FindRow(_licenseRows, licenseId)?.Action.Disabled == false;

    public bool ResearchBuyEnabled(string researchId) =>
        FindRow(_researchRows, researchId)?.Action.Disabled == false;

    public void PressLicenseBuy(string licenseId)
    {
        if (FindRow(_licenseRows, licenseId) is not null)
        {
            EmitSignal(SignalName.BuyLicenseRequested, licenseId);
        }
    }

    public void PressResearchBuy(string researchId)
    {
        if (FindRow(_researchRows, researchId) is not null)
        {
            EmitSignal(SignalName.BuyResearchRequested, researchId);
        }
    }

    public bool LicenseDetailEnabled(string licenseId) =>
        FindRow(_licenseRows, licenseId) is not null;

    public bool ResearchDetailEnabled(string researchId) =>
        FindRow(_researchRows, researchId) is not null;

    public void PressLicenseDetail(string licenseId)
    {
        if (FindRow(_licenseRows, licenseId) is not null)
        {
            EmitSignal(SignalName.LicenseDetailRequested, licenseId);
        }
    }

    public void PressResearchDetail(string researchId)
    {
        if (FindRow(_researchRows, researchId) is not null)
        {
            EmitSignal(SignalName.ResearchDetailRequested, researchId);
        }
    }

    /// <summary>研究区滚到标题位置；截图模式用，不改变任何游戏状态。</summary>
    public void ScrollToResearch()
    {
        _scroll.ScrollVertical = (int)_researchTitle.Position.Y;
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

        StyleRows(_licenseRows);
        StyleRows(_researchRows);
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
