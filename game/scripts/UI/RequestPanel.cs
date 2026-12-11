using System.Collections.Generic;
using System.Text;
using Funfun.Game.Sim;
using Funfun.Sim.Content;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 委托面板：名称、需求、期限与奖励全部来自 Content.Requests；
/// 进度与剩余月数只调 Rules.Economy，按钮可用性只走 SimHost 的 Validate 包装。
/// </summary>
public partial class RequestPanel : PanelContainer
{
    /// <summary>固定面板高度（设计像素）：与信息面板/商店一致，底部停靠、不挤压操作栏。</summary>
    public const float PanelHeight = 324f;

    private const float SlideDistance = 28f;
    private const float SlideSeconds = 0.15f;

    [Signal]
    public delegate void AcceptRequestedEventHandler(string requestId);

    [Signal]
    public delegate void DeliverAllRequestedEventHandler(string requestId);

    [Signal]
    public delegate void CloseRequestedEventHandler();

    private sealed class Row
    {
        public string RequestId = string.Empty;
        public int RequestHandle;
        public Label Info = null!;
        public Label Status = null!;
        public Button Action = null!;
    }

    private readonly List<Row> _rows = new();
    private Tween? _slideTween;
    private bool _shown;
    private Label _title = null!;
    private Label _goldLabel = null!;
    private VBoxContainer _rowBox = null!;
    private Button _closeButton = null!;
    private SimHost? _host;
    private long _gold;

    public bool IsOpen => _shown;

    public int RowCount => _rows.Count;

    public override void _Ready()
    {
        _title = GetNode<Label>("RequestVBox/HeaderRow/RequestTitle");
        _goldLabel = GetNode<Label>("RequestVBox/HeaderRow/RequestGoldLabel");
        _closeButton = GetNode<Button>("RequestVBox/HeaderRow/RequestCloseButton");
        _rowBox = GetNode<VBoxContainer>("RequestVBox/RequestScroll/RequestRows");
        Modulate = new Color(1f, 1f, 1f, 0f);
        _closeButton.Pressed += () => EmitSignal(SignalName.CloseRequested);
    }

    public void Bind(SimHost host)
    {
        _host = host;
        BuildRows();
        Refresh();
    }

    /// <summary>HUD 主题统一入口：标题、金币与关闭按钮。</summary>
    public void ApplyStyles()
    {
        Color text = new(0.97f, 0.91f, 0.79f);
        _title.AddThemeColorOverride("font_color", text);
        _title.AddThemeFontSizeOverride("font_size", 30);
        _goldLabel.AddThemeColorOverride("font_color", text);
        _goldLabel.AddThemeFontSizeOverride("font_size", 26);
        UiStyles.ApplyButtonStyle(_closeButton);
        _closeButton.AddThemeFontSizeOverride("font_size", 26);
    }

    public void SetGold(long gold)
    {
        _gold = gold;
        _goldLabel.Text = "金币 " + gold;
    }

    /// <summary>刷新需求进度、剩余月数与按钮；金币数值只显示，不参与规则判断。</summary>
    public void Refresh()
    {
        if (_host is null)
        {
            return;
        }

        _goldLabel.Text = "金币 " + _gold;
        IContent content = _host.Simulation.Content;
        for (int i = 0; i < _rows.Count; i++)
        {
            Row row = _rows[i];
            if (!content.Requests.Contains(row.RequestHandle))
            {
                continue;
            }

            RequestDef definition = content.Requests[row.RequestHandle];
            int progress = _host.Simulation.Rules.Economy.RequestProgressPercent(row.RequestHandle);
            int remainingMonths = _host.Simulation.Rules.Economy.RequestRemainingMonths(row.RequestHandle);
            bool completed = _host.Simulation.Rules.Economy.IsRequestCompleted(row.RequestHandle);
            row.Info.Text = BuildInfo(content, definition, row.RequestHandle);

            bool canAccept = _host.CanAcceptRequest(definition.Id);
            bool canDeliver = _host.CanDeliverRequestAll(definition.Id);
            string text;
            bool disabled;
            if (canAccept)
            {
                text = "接单";
                disabled = false;
            }
            else if (canDeliver)
            {
                text = "交付";
                disabled = false;
            }
            else if (completed)
            {
                text = "已完成";
                disabled = true;
            }
            else if (remainingMonths == 0)
            {
                text = "已过期";
                disabled = true;
            }
            else
            {
                text = "缺货";
                disabled = true;
            }

            row.Action.Text = text;
            row.Action.Disabled = disabled;
            row.Status.Text = canAccept
                ? "待接单"
                : completed
                    ? "进度 100%"
                    : remainingMonths > 0
                        ? "进度 " + progress + "% · 剩 " + remainingMonths + " 月"
                        : "进度 " + progress + "%";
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

    /// <summary>0.15 秒下滑淡出，结束后才真正隐藏。</summary>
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

    private string BuildInfo(IContent content, RequestDef definition, int requestHandle)
    {
        var info = new StringBuilder();
        info.Append(definition.Name).Append(" · ");
        for (int i = 0; i < definition.Requirements.Count; i++)
        {
            RequestRequirementDef requirement = definition.Requirements[i];
            int remaining = _host!.Simulation.Rules.Economy.RequestRemaining(requestHandle, CropHandleOf(content, requirement.Crop));
            int delivered = requirement.Units - remaining;
            info.Append(CropName(content, requirement.Crop))
                .Append(' ')
                .Append(delivered)
                .Append('/')
                .Append(requirement.Units);
            if (i + 1 < definition.Requirements.Count)
            {
                info.Append(" · ");
            }
        }

        info.Append(" · ").Append(definition.Months).Append(" 月 · ")
            .Append(definition.RewardGold).Append(" 金");
        return info.ToString();
    }

    private static int CropHandleOf(IContent content, string cropId) =>
        content.Crops.TryGetHandle(cropId, out int handle) ? handle : -1;

    private static string CropName(IContent content, string cropId) =>
        content.Crops.TryGet(cropId, out CropDef? crop, out _) && crop is not null
            ? crop.Name
            : cropId;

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

        IContentTable<RequestDef> requests = _host.Simulation.Content.Requests;
        for (int i = 0; i < requests.Count; i++)
        {
            _rowBox.AddChild(MakeRow(requests[i], i));
        }
    }

    private HBoxContainer MakeRow(RequestDef definition, int handle)
    {
        var row = new HBoxContainer
        {
            CustomMinimumSize = new Vector2(0, 104),
        };
        row.AddThemeConstantOverride("separation", 10);

        var info = new Label
        {
            Text = definition.Name,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
        };
        info.AddThemeFontSizeOverride("font_size", 25);
        info.AddThemeColorOverride("font_color", new Color(0.97f, 0.91f, 0.79f));
        row.AddChild(info);

        var status = new Label
        {
            Text = "待接单",
            CustomMinimumSize = new Vector2(230, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
        };
        status.AddThemeFontSizeOverride("font_size", 23);
        status.AddThemeColorOverride("font_color", new Color(0.97f, 0.91f, 0.79f));
        row.AddChild(status);

        var action = new Button
        {
            Text = "接单",
            CustomMinimumSize = new Vector2(150, 72),
        };
        UiStyles.ApplyButtonStyle(action);
        action.AddThemeFontSizeOverride("font_size", 26);
        string requestId = definition.Id;
        action.Pressed += () => OnActionPressed(requestId);
        row.AddChild(action);

        _rows.Add(new Row
        {
            RequestId = definition.Id,
            RequestHandle = handle,
            Info = info,
            Status = status,
            Action = action,
        });
        return row;
    }

    /// <summary>按钮意图只按 Validate 结果选择命令；两个都不可用时什么也不做。</summary>
    private void OnActionPressed(string requestId)
    {
        if (_host is null)
        {
            return;
        }

        if (_host.CanAcceptRequest(requestId))
        {
            EmitSignal(SignalName.AcceptRequested, requestId);
        }
        else if (_host.CanDeliverRequestAll(requestId))
        {
            EmitSignal(SignalName.DeliverAllRequested, requestId);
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
