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
/// 观光面板：按 Content.Tours 列出评分、发现条件、执行费与状态。
/// 发现与执行都只发信号；是否可执行只读 SimHost 的 Validate 包装，
/// 不把发现条件或冷却判定复制到表现层。
/// </summary>
public partial class TourPanel : PanelContainer
{
    /// <summary>与城镇 / 成长面板同一停靠位：固定高度，靠滚动容纳观光点。</summary>
    public const float PanelHeight = 380f;

    [Signal]
    public delegate void DiscoverRequestedEventHandler();

    [Signal]
    public delegate void TourRequestedEventHandler(string tourId);

    [Signal]
    public delegate void TourDetailRequestedEventHandler(string tourId);

    [Signal]
    public delegate void CloseRequestedEventHandler();

    [Signal]
    public delegate void NextStepRequestedEventHandler(string target);

    private sealed class Row
    {
        public string Id = string.Empty;
        public Label Info = null!;
        public Button Detail = null!;
        public Button Action = null!;
    }

    private readonly List<Row> _rows = new();
    private Label _title = null!;
    private Label _goldLabel = null!;
    private VBoxContainer _list = null!;
    private Button _discoverButton = null!;
    private Button _closeButton = null!;
    private Tween? _slideTween;
    private bool _shown;
    private SimHost? _host;
    private long _gold;

    public int RowCount => _rows.Count;

    public bool DiscoverEnabled => !_discoverButton.Disabled;

    public override void _Ready()
    {
        _title = GetNode<Label>("TourVBox/HeaderRow/TourTitle");
        _goldLabel = GetNode<Label>("TourVBox/HeaderRow/TourGoldLabel");
        _discoverButton = GetNode<Button>("TourVBox/HeaderRow/TourDiscoverButton");
        _closeButton = GetNode<Button>("TourVBox/HeaderRow/TourCloseButton");
        _list = GetNode<VBoxContainer>("TourVBox/TourScroll/TourRows/TourList");
        Modulate = new Color(1f, 1f, 1f, 0f);
        _discoverButton.Pressed += () => EmitSignal(SignalName.DiscoverRequested);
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

    /// <summary>重读观光点状态；评分 / 发现 / 冷却全部取 Rules.Tours，按钮可用性取 Validate。</summary>
    public void Refresh()
    {
        if (_host is null)
        {
            return;
        }

        _goldLabel.Text = "金币 " + _gold;
        ISimulation simulation = _host.Simulation;
        ITourRules tours = simulation.Rules.Tours;
        int discovered = tours.FoundCount();
        int finished = tours.FinishedCount();
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            if (!simulation.Content.Tours.TryGet(row.Id, out TourDef? definition, out int handle)
                || definition is null)
            {
                row.Info.Text = "—";
                row.Action.Disabled = true;
                continue;
            }

            bool isDiscovered = tours.IsTourDiscovered(handle);
            bool cooldown = tours.IsTourOnCooldown(handle);
            TourState state = StateOf(simulation, handle);
            string status;
            if (!isDiscovered)
            {
                status = "未发现";
            }
            else
            {
                string history = state.ExecNum > 0
                    ? "已执行 " + state.ExecNum + " 次 · 最佳 " + state.BestScore
                    : "已发现";
                status = cooldown ? "冷却中 · " + history : history;
            }

            row.Info.Text = definition.Name
                + " · 评分 " + tours.TourScore(handle)
                + " · " + ConditionText(simulation.Content, definition)
                + " · 执行 " + definition.ExecCost + " 金 · " + status;
            row.Action.Text = !isDiscovered ? "未发现" : cooldown ? "冷却中" : "观光";
            row.Action.Disabled = !isDiscovered || cooldown || !_host.CanExecuteTour(definition.Id);
        }

        _title.Text = "观光 · 已发现 " + discovered + "/" + _rows.Count
            + " · 已执行 " + finished + "/" + _rows.Count;
        _discoverButton.Disabled = _rows.Count == 0 || discovered >= _rows.Count;
    }

    public string TourRowText(string tourId) =>
        FindRow(tourId)?.Info.Text ?? string.Empty;

    public bool TourActionEnabled(string tourId) =>
        FindRow(tourId)?.Action.Disabled == false;

    /// <summary>行内详情按钮永远可看，只要该行存在就不禁用。</summary>
    public bool TourDetailEnabled(string tourId) => FindRow(tourId) is not null;

    public void PressTour(string tourId)
    {
        if (FindRow(tourId) is not null)
        {
            EmitSignal(SignalName.TourRequested, tourId);
        }
    }

    public void PressTourDetail(string tourId)
    {
        if (FindRow(tourId) is not null)
        {
            EmitSignal(SignalName.TourDetailRequested, tourId);
        }
    }

    public void PressDiscover()
    {
        if (!_discoverButton.Disabled)
        {
            EmitSignal(SignalName.DiscoverRequested);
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
        foreach (Node child in _list.GetChildren())
        {
            _list.RemoveChild(child);
            child.QueueFree();
        }

        _rows.Clear();
        if (_host is null)
        {
            return;
        }

        IContent content = _host.Simulation.Content;
        for (int handle = 0; handle < content.Tours.Count; handle++)
        {
            TourDef definition = content.Tours[handle];
            _list.AddChild(MakeRow(definition.Id));
        }

        if (content.Tours.Count == 0)
        {
            _list.AddChild(PanelChrome.MakeEmptyState(
                "star",
                "还没有发现观光点",
                "去建造",
                () => EmitSignal(SignalName.NextStepRequested, "build")));
        }
    }

    private HBoxContainer MakeRow(string id)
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
        detail.Pressed += () => EmitSignal(SignalName.TourDetailRequested, id);
        var action = new TouchTarget { Text = "观光", CustomMinimumSize = new Vector2(112, 48) };
        action.Pressed += () => EmitSignal(SignalName.TourRequested, id);

        parent.AddChild(info);
        parent.AddChild(detail);
        parent.AddChild(action);
        _rows.Add(new Row { Id = id, Info = info, Detail = detail, Action = action });
        return parent;
    }

    /// <summary>显示用的执行次数与最佳评分；从不参与可用性判定。</summary>
    internal static TourState StateOf(ISimulation simulation, int tourHandle)
    {
        IReadOnlyList<EntityId> entities = simulation.World.EntitiesWith<TourState>();
        for (int i = 0; i < entities.Count; i++)
        {
            TourState state = simulation.World.Get<TourState>(entities[i]);
            if (state.TourHandle == tourHandle)
            {
                return state;
            }
        }

        return default;
    }

    public static string ConditionText(IContent content, TourDef definition)
    {
        var parts = new List<string>();
        if (definition.MinBuildings > 0)
        {
            parts.Add("建筑 " + definition.MinBuildings + " 栋");
        }

        if (!string.IsNullOrEmpty(definition.DiscoverBuilding))
        {
            parts.Add(content.Buildings.TryGet(
                    definition.DiscoverBuilding,
                    out BuildingDef? building,
                    out _)
                && building is not null
                    ? building.Name
                    : definition.DiscoverBuilding);
        }

        if (!string.IsNullOrEmpty(definition.DiscoverCrop))
        {
            parts.Add("仓库有 " + (content.Crops.TryGet(
                    definition.DiscoverCrop,
                    out CropDef? crop,
                    out _)
                && crop is not null
                    ? crop.Name
                    : definition.DiscoverCrop));
        }

        return parts.Count == 0 ? "无条件" : "发现：" + string.Join("、", parts);
    }

    private Row? FindRow(string id)
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            if (string.Equals(_rows[i].Id, id, StringComparison.Ordinal))
            {
                return _rows[i];
            }
        }

        return null;
    }

    private void ApplyStyles()
    {
        UiStyles.ApplyLabel(_title, UiStyles.LabelTier.Body, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_goldLabel, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        UiStyles.ApplyCloseButton(_closeButton);
        UiStyles.ApplyCompactButtonStyle(_discoverButton);

        for (int i = 0; i < _rows.Count; i++)
        {
            UiStyles.ApplyLabel(_rows[i].Info, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);
            UiStyles.ApplyCompactButtonStyle(_rows[i].Detail);
            UiStyles.ApplyCompactButtonStyle(_rows[i].Action);
        }
    }

}
