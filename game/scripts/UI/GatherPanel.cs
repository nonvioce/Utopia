using System.Collections.Generic;
using Funfun.Game.Sim;
using Funfun.Sim;
using Funfun.Sim.Commands;
using Funfun.Sim.Content;
using Funfun.Sim.Rules;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 采集点面板：按 <c>Content.GatheringNodes</c> 列出每个采集点的可采 / 冷却 / 季节关闭状态。
/// 状态文案来自 <see cref="SimHost.ValidateGather"/> 与 <c>Rules.Production</c>，
/// 点按钮只发信号，不直接执行命令、不改采集点状态。
/// </summary>
public partial class GatherPanel : PanelContainer
{
    /// <summary>与工人面板同一停靠位：固定高度，不挤压底部操作栏。</summary>
    public const float PanelHeight = 300f;

    [Signal]
    public delegate void GatherRequestedEventHandler(string nodeId);

    [Signal]
    public delegate void GatherDetailRequestedEventHandler(string nodeId);

    [Signal]
    public delegate void GatherAllRequestedEventHandler();

    [Signal]
    public delegate void CloseRequestedEventHandler();

    [Signal]
    public delegate void NextStepRequestedEventHandler(string target);

    private sealed class Row
    {
        public string NodeId = string.Empty;
        public Label Info = null!;
        public Button Detail = null!;
        public Button Gather = null!;
    }

    private readonly List<Row> _rows = new();
    private Label _title = null!;
    private Label _goldLabel = null!;
    private VBoxContainer _rowBox = null!;
    private Button _closeButton = null!;
    private Button _gatherAllButton = null!;
    private Tween? _slideTween;
    private bool _shown;
    private SimHost? _host;
    private long _gold;
    private int _readyCount;

    public int RowCount => _rows.Count;

    public int ReadyCount => _readyCount;

    public Button GatherAllButtonNode => _gatherAllButton;

    public string GatherAllLabel => _gatherAllButton.Text;

    public bool GatherAllEnabled => _gatherAllButton.Disabled == false;

    public override void _Ready()
    {
        _title = GetNode<Label>("GatherVBox/HeaderRow/GatherTitle");
        _goldLabel = GetNode<Label>("GatherVBox/HeaderRow/GatherGoldLabel");
        _gatherAllButton = GetNode<Button>("GatherVBox/HeaderRow/GatherAllButton");
        _closeButton = GetNode<Button>("GatherVBox/HeaderRow/GatherCloseButton");
        _rowBox = GetNode<VBoxContainer>("GatherVBox/GatherScroll/GatherRows");
        Modulate = new Color(1f, 1f, 1f, 0f);
        UiStyles.ApplyDenseButtonStyle(_gatherAllButton);
        _gatherAllButton.Pressed += () => EmitSignal(SignalName.GatherAllRequested);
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

    /// <summary>按 Validate 与只读规则重读每一行；不缓存本地可用性判断。</summary>
    public void Refresh()
    {
        if (_host is null)
        {
            return;
        }

        _goldLabel.Text = "金币 " + _gold;
        IContent content = _host.Simulation.Content;
        int ready = 0;
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            if (!content.GatheringNodes.TryGet(row.NodeId, out GatheringNodeDef? definition, out int handle)
                || definition is null)
            {
                row.Info.Text = "—";
                row.Gather.Disabled = true;
                continue;
            }

            CommandResult check = _host.ValidateGather(definition.Id);
            if (check.IsSuccess)
            {
                ready++;
            }

            row.Info.Text = definition.Name
                + " · " + GatherDetailText.KindTextOf(definition.Kind)
                + " · " + StateText(check, definition, handle);
            row.Gather.Disabled = !check.IsSuccess;
        }

        _readyCount = ready;
        _title.Text = "采集 · 可采 " + ready + "/" + _rows.Count;
        _gatherAllButton.Disabled = _readyCount == 0;
    }

    public bool GatherEnabled(string nodeId) => FindRow(nodeId)?.Gather.Disabled == false;

    /// <summary>行内详情按钮永远可看，不随采集可用性禁用。</summary>
    public bool GatherDetailEnabled(string nodeId) => true;

    public void PressGather(string nodeId) => EmitSignal(SignalName.GatherRequested, nodeId);

    public void PressGatherDetail(string nodeId) =>
        EmitSignal(SignalName.GatherDetailRequested, nodeId);

    /// <summary>smoke/演示用：走与点击「全部采集」完全相同的按下信号链路。</summary>
    public void PressGatherAll() => _gatherAllButton.EmitSignal(Button.SignalName.Pressed);

    public string RowText(string nodeId) => FindRow(nodeId)?.Info.Text ?? string.Empty;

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

    private string StateText(CommandResult check, GatheringNodeDef definition, int handle)
    {
        if (check.IsSuccess)
        {
            int remaining = _host!.Simulation.Rules.Production.NodeRemaining(handle);
            return "可采 " + remaining + "/" + definition.MaxUnits;
        }

        if (check.Error == CommandError.SeasonClosed)
        {
            return "季节关闭";
        }

        if (check.Error == CommandError.NodeNotReady)
        {
            long ticks = _host!.Simulation.Rules.Production.NodeTicksUntilRegrow(handle);
            return ticks >= 0 ? "冷却 " + ticks + " tick" : "已采空";
        }

        return CommandErrorText.Describe(check);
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

        IContentTable<GatheringNodeDef> nodes = _host.Simulation.Content.GatheringNodes;
        for (int handle = 0; handle < nodes.Count; handle++)
        {
            _rowBox.AddChild(MakeRow(nodes[handle]));
        }

        if (nodes.Count == 0)
        {
            _rowBox.AddChild(PanelChrome.MakeEmptyState(
                "seed",
                "附近没有可采集的点",
                "去种地",
                () => EmitSignal(SignalName.NextStepRequested, "seeds")));
        }
    }

    private HBoxContainer MakeRow(GatheringNodeDef definition)
    {
        var parent = new HBoxContainer { CustomMinimumSize = new Vector2(0, 52) };
        parent.AddThemeConstantOverride("separation", 8);

        var info = new Label
        {
            CustomMinimumSize = new Vector2(0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        UiStyles.ApplyEllipsis(info);
        string nodeId = definition.Id;
        var detail = new TouchTarget { Text = "详情", CustomMinimumSize = new Vector2(96, 48) };
        detail.Pressed += () => EmitSignal(SignalName.GatherDetailRequested, nodeId);
        var gather = new TouchTarget { Text = "采集", CustomMinimumSize = new Vector2(104, 48) };
        gather.Pressed += () => PressGather(nodeId);

        parent.AddChild(info);
        parent.AddChild(detail);
        parent.AddChild(gather);
        _rows.Add(new Row
        {
            NodeId = nodeId,
            Info = info,
            Detail = detail,
            Gather = gather,
        });
        return parent;
    }

    private Row? FindRow(string nodeId)
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].NodeId == nodeId)
            {
                return _rows[i];
            }
        }

        return null;
    }

    private void ApplyStyles()
    {
        Color text = UiStyles.Ink;
        UiStyles.ApplyLabel(_title, UiStyles.LabelTier.Body, UiStyles.LabelRole.Ink);
        UiStyles.ApplyLabel(_goldLabel, UiStyles.LabelTier.Caption, UiStyles.LabelRole.Ink);
        UiStyles.ApplyDenseButtonStyle(_gatherAllButton);
        UiStyles.ApplyCloseButton(_closeButton);

        for (int i = 0; i < _rows.Count; i++)
        {
            UiStyles.ApplyLabel(_rows[i].Info, UiStyles.LabelTier.Dense, UiStyles.LabelRole.Ink);
            UiStyles.ApplyCompactButtonStyle(_rows[i].Detail);
            UiStyles.ApplyCompactButtonStyle(_rows[i].Gather);
        }
    }

}
