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

    private const float SlideDistance = 28f;
    private const float SlideSeconds = 0.15f;

    [Signal]
    public delegate void GatherRequestedEventHandler(string nodeId);

    [Signal]
    public delegate void CloseRequestedEventHandler();

    private sealed class Row
    {
        public string NodeId = string.Empty;
        public Label Info = null!;
        public Button Gather = null!;
    }

    private readonly List<Row> _rows = new();
    private Label _title = null!;
    private Label _goldLabel = null!;
    private VBoxContainer _rowBox = null!;
    private Button _closeButton = null!;
    private Tween? _slideTween;
    private bool _shown;
    private SimHost? _host;
    private long _gold;

    public int RowCount => _rows.Count;

    public override void _Ready()
    {
        _title = GetNode<Label>("GatherVBox/HeaderRow/GatherTitle");
        _goldLabel = GetNode<Label>("GatherVBox/HeaderRow/GatherGoldLabel");
        _closeButton = GetNode<Button>("GatherVBox/HeaderRow/GatherCloseButton");
        _rowBox = GetNode<VBoxContainer>("GatherVBox/GatherScroll/GatherRows");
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
                + " · " + KindText(definition.Kind)
                + " · " + StateText(check, definition, handle);
            row.Gather.Disabled = !check.IsSuccess;
        }

        _title.Text = "采集 · 可采 " + ready + "/" + _rows.Count;
    }

    public bool GatherEnabled(string nodeId) => FindRow(nodeId)?.Gather.Disabled == false;

    public void PressGather(string nodeId) => EmitSignal(SignalName.GatherRequested, nodeId);

    public string RowText(string nodeId) => FindRow(nodeId)?.Info.Text ?? string.Empty;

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

    private static string KindText(GatheringKind kind) =>
        kind == GatheringKind.Mountain ? "山石" : "树木";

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
        var gather = new Button { Text = "采集", CustomMinimumSize = new Vector2(104, 48) };
        string nodeId = definition.Id;
        gather.Pressed += () => PressGather(nodeId);

        parent.AddChild(info);
        parent.AddChild(gather);
        _rows.Add(new Row { NodeId = nodeId, Info = info, Gather = gather });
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
        Color text = new(0.97f, 0.91f, 0.79f);
        _title.AddThemeColorOverride("font_color", text);
        _title.AddThemeFontSizeOverride("font_size", 28);
        _goldLabel.AddThemeColorOverride("font_color", text);
        _goldLabel.AddThemeFontSizeOverride("font_size", 24);
        UiStyles.ApplyButtonStyle(_closeButton);
        _closeButton.AddThemeFontSizeOverride("font_size", 24);

        for (int i = 0; i < _rows.Count; i++)
        {
            _rows[i].Info.AddThemeColorOverride("font_color", text);
            _rows[i].Info.AddThemeFontSizeOverride("font_size", 20);
            UiStyles.ApplyCompactButtonStyle(_rows[i].Gather);
        }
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
