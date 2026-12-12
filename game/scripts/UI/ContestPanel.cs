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
/// 评鉴面板：按 Content.Contests 列出本月赛事、参赛作物与数量、报名费与头名奖金。
/// 「报名 / 提交」只发信号；可用性只读 SimHost 的 Validate 包装，
/// 不把阶段或库存判定复制到表现层。
/// </summary>
public partial class ContestPanel : PanelContainer
{
    /// <summary>与观光 / 城镇 / 成长面板同一停靠位：固定高度，靠滚动容纳赛事。</summary>
    public const float PanelHeight = 380f;

    private const float SlideDistance = 28f;
    private const float SlideSeconds = 0.15f;

    [Signal]
    public delegate void EnterRequestedEventHandler(string contestId);

    [Signal]
    public delegate void SubmitRequestedEventHandler(string contestId);

    [Signal]
    public delegate void CloseRequestedEventHandler();

    private sealed class Row
    {
        public string Id = string.Empty;
        public Label Title = null!;
        public Label Detail = null!;
        public Button Enter = null!;
        public Button Submit = null!;
    }

    private readonly List<Row> _rows = new();
    private Label _title = null!;
    private Label _goldLabel = null!;
    private VBoxContainer _list = null!;
    private Button _closeButton = null!;
    private Tween? _slideTween;
    private bool _shown;
    private SimHost? _host;
    private long _gold;

    public int RowCount => _rows.Count;

    public override void _Ready()
    {
        _title = GetNode<Label>("ContestVBox/HeaderRow/ContestTitle");
        _goldLabel = GetNode<Label>("ContestVBox/HeaderRow/ContestGoldLabel");
        _closeButton = GetNode<Button>("ContestVBox/HeaderRow/ContestCloseButton");
        _list = GetNode<VBoxContainer>("ContestVBox/ContestScroll/ContestRows/ContestList");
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

    /// <summary>重读赛事状态；阶段、得分、名次、奖金全部取契约状态，按钮可用性取 Validate。</summary>
    public void Refresh()
    {
        if (_host is null)
        {
            return;
        }

        _goldLabel.Text = "金币 " + _gold;
        ISimulation simulation = _host.Simulation;
        IContestRules contests = simulation.Rules.Contests;
        int openCount = 0;
        int judgedCount = 0;
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            if (!simulation.Content.Contests.TryGet(
                    row.Id,
                    out ContestDef? definition,
                    out int handle)
                || definition is null)
            {
                row.Title.Text = "—";
                row.Detail.Text = string.Empty;
                row.Enter.Disabled = true;
                row.Submit.Disabled = true;
                continue;
            }

            ContestState state = StateOf(simulation, handle);
            bool open = contests.IsOpen(handle);
            bool entered = contests.IsEntered(handle);
            bool judged = contests.IsJudged(handle);
            if (open)
            {
                openCount++;
            }

            if (judged)
            {
                judgedCount++;
            }

            string phase = judged ? "已评" : entered ? "已报名" : open ? "开放" : "未开放";
            row.Title.Text = definition.Name + " · " + phase;
            string cropName = simulation.Content.Crops.TryGet(
                    definition.Crop,
                    out CropDef? crop,
                    out _)
                && crop is not null
                    ? crop.Name
                    : definition.Crop;
            string detail = "参赛 " + cropName + "×" + Math.Max(0, definition.RequiredUnits)
                + " · 报名费 " + definition.EntryFee + " 金"
                + " · 头名 " + definition.PrizeGold + " 金";
            if (entered)
            {
                detail += " · 已付 " + definition.EntryFee + " 金";
            }

            if (judged)
            {
                int total = Math.Max(1, state.RivalCount + 1);
                detail += " · 得分 " + state.Score
                    + " · 名次 " + state.Rank + "/" + total
                    + " · 奖金 " + state.PrizeGold + " 金";
                if (state.Won)
                {
                    detail += " · 夺冠";
                }
            }

            row.Detail.Text = detail;
            row.Enter.Disabled = !_host.CanEnterContest(definition.Id);
            row.Submit.Disabled = !_host.CanSubmitContest(definition.Id);
            // 按钮置灰由 Validate 决定；文案只反映阶段，不代替拒绝原因。
            row.Submit.Text = judged ? "已评" : "提交";
        }

        _title.Text = "评鉴 · 开放 " + openCount + " · 已评 " + judgedCount
            + " / 共 " + _rows.Count + " 场";
    }

    public string ContestRowText(string contestId) =>
        FindRow(contestId) is { } row ? row.Title.Text + " · " + row.Detail.Text : string.Empty;

    public bool ContestEnterEnabled(string contestId) =>
        FindRow(contestId)?.Enter.Disabled == false;

    public bool ContestSubmitEnabled(string contestId) =>
        FindRow(contestId)?.Submit.Disabled == false;

    public void PressContestEnter(string contestId)
    {
        Row? row = FindRow(contestId);
        if (row is not null && !row.Enter.Disabled)
        {
            EmitSignal(SignalName.EnterRequested, contestId);
        }
    }

    public void PressContestSubmit(string contestId)
    {
        Row? row = FindRow(contestId);
        if (row is not null && !row.Submit.Disabled)
        {
            EmitSignal(SignalName.SubmitRequested, contestId);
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
        for (int handle = 0; handle < content.Contests.Count; handle++)
        {
            ContestDef definition = content.Contests[handle];
            _list.AddChild(MakeRow(definition.Id));
        }
    }

    private HBoxContainer MakeRow(string id)
    {
        var parent = new HBoxContainer { CustomMinimumSize = new Vector2(0, 76) };
        parent.AddThemeConstantOverride("separation", 8);

        var info = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.Center,
        };
        info.AddThemeConstantOverride("separation", 2);
        var title = new Label
        {
            ClipText = true,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var detail = new Label
        {
            ClipText = true,
            VerticalAlignment = VerticalAlignment.Center,
        };
        info.AddChild(title);
        info.AddChild(detail);

        var actions = new HBoxContainer();
        actions.AddThemeConstantOverride("separation", 6);
        var enter = new Button { Text = "报名", CustomMinimumSize = new Vector2(88, 48) };
        var submit = new Button { Text = "提交", CustomMinimumSize = new Vector2(88, 48) };
        enter.Pressed += () => EmitSignal(SignalName.EnterRequested, id);
        submit.Pressed += () => EmitSignal(SignalName.SubmitRequested, id);
        actions.AddChild(enter);
        actions.AddChild(submit);

        parent.AddChild(info);
        parent.AddChild(actions);
        _rows.Add(new Row { Id = id, Title = title, Detail = detail, Enter = enter, Submit = submit });
        return parent;
    }

    /// <summary>显示用的本月得分/名次/奖金；从不参与可用性判定。</summary>
    private static ContestState StateOf(ISimulation simulation, int contestHandle)
    {
        IReadOnlyList<EntityId> entities = simulation.World.EntitiesWith<ContestState>();
        for (int i = 0; i < entities.Count; i++)
        {
            ContestState state = simulation.World.Get<ContestState>(entities[i]);
            if (state.ContestHandle == contestHandle)
            {
                return state;
            }
        }

        return default;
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
        Color text = new(0.97f, 0.91f, 0.79f);
        _title.AddThemeColorOverride("font_color", text);
        _title.AddThemeFontSizeOverride("font_size", 26);
        _goldLabel.AddThemeColorOverride("font_color", text);
        _goldLabel.AddThemeFontSizeOverride("font_size", 24);
        UiStyles.ApplyButtonStyle(_closeButton);
        _closeButton.AddThemeFontSizeOverride("font_size", 24);

        for (int i = 0; i < _rows.Count; i++)
        {
            _rows[i].Title.AddThemeColorOverride("font_color", text);
            _rows[i].Title.AddThemeFontSizeOverride("font_size", 20);
            _rows[i].Detail.AddThemeColorOverride("font_color", text);
            _rows[i].Detail.AddThemeFontSizeOverride("font_size", 15);
            UiStyles.ApplyCompactButtonStyle(_rows[i].Enter);
            UiStyles.ApplyCompactButtonStyle(_rows[i].Submit);
            _rows[i].Enter.AddThemeFontSizeOverride("font_size", 18);
            _rows[i].Submit.AddThemeFontSizeOverride("font_size", 18);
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
