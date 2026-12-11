using System;
using System.Collections.Generic;
using Funfun.Sim.Content;
using Funfun.Sim.Ecs;
using Funfun.Sim.State;
using Funfun.Game.Sim;
using Godot;

namespace Funfun.Game.UI;

/// <summary>
/// 事件日志：只读 Content.EventLogs 模板与 World 里的 EventLogEntry，
/// 按 Seq 降序展示最近 MaxRows 条；文本与数值全部来自模拟层，面板不拼业务文案。
/// </summary>
public partial class EventLogPanel : PanelContainer
{
    /// <summary>固定面板高度（设计像素）：与图鉴等底部停靠面板一致。</summary>
    public const float PanelHeight = 324f;

    private const int MaxRows = 20;
    private const float SlideDistance = 28f;
    private const float SlideSeconds = 0.15f;

    // 复用 HUD 正文金与仓库/图鉴面板的灰色，不引入新配色。
    private static readonly Color TextColor = new(0.97f, 0.91f, 0.79f);
    private static readonly Color MutedColor = new(0.45f, 0.40f, 0.36f);

    [Signal]
    public delegate void CloseRequestedEventHandler();

    private readonly List<Label> _rows = new();
    private Tween? _slideTween;
    private bool _shown;
    private Label _title = null!;
    private Button _closeButton = null!;
    private VBoxContainer _rowBox = null!;
    private SimHost? _host;

    public bool IsOpen => _shown;

    public int RowCount => _rows.Count;

    /// <summary>首行文案（最新一条）；空表为空字符串，供 smoke/fontcheck 断言。</summary>
    public string TopText => _rows.Count > 0 ? _rows[0].Text : string.Empty;

    public override void _Ready()
    {
        _title = GetNode<Label>("LogVBox/HeaderRow/LogTitle");
        _closeButton = GetNode<Button>("LogVBox/HeaderRow/LogCloseButton");
        _rowBox = GetNode<VBoxContainer>("LogVBox/LogScroll/LogRows");
        Modulate = new Color(1f, 1f, 1f, 0f);
        _closeButton.Pressed += () => EmitSignal(SignalName.CloseRequested);
    }

    public void Bind(SimHost host)
    {
        _host = host;
        Refresh();
    }

    /// <summary>HUD 主题统一入口：标题与关闭按钮。</summary>
    public void ApplyStyles()
    {
        _title.AddThemeColorOverride("font_color", TextColor);
        _title.AddThemeFontSizeOverride("font_size", 28);
        UiStyles.ApplyButtonStyle(_closeButton);
        _closeButton.AddThemeFontSizeOverride("font_size", 24);
    }

    /// <summary>重新读取日志实体并按 Seq 降序重建行；每次清空重建，不累积旧行。</summary>
    public void Refresh()
    {
        ClearRows();
        if (_host is null)
        {
            return;
        }

        IReadOnlyList<EntityId> entities = _host.Simulation.World.EntitiesWith<EventLogEntry>();
        var entries = new List<EventLogEntry>(entities.Count);
        for (int i = 0; i < entities.Count; i++)
        {
            if (_host.Simulation.World.TryGet(entities[i], out EventLogEntry entry))
            {
                entries.Add(entry);
            }
        }

        entries.Sort((a, b) => b.Seq.CompareTo(a.Seq));
        if (entries.Count == 0)
        {
            AddRow("还没有记录", MutedColor);
            return;
        }

        int count = Math.Min(MaxRows, entries.Count);
        for (int i = 0; i < count; i++)
        {
            EventLogEntry entry = entries[i];
            AddRow("第 " + (entry.DayIndex + 1) + " 天 · " + ResolveText(entry), TextColor);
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

    private string ResolveText(EventLogEntry entry)
    {
        if (_host is null)
        {
            return string.Empty;
        }

        IContentTable<EventLogDef> defs = _host.Simulation.Content.EventLogs;
        if (!defs.Contains(entry.LogHandle))
        {
            return "记录 #" + entry.Seq;
        }

        EventLogDef definition = defs[entry.LogHandle];
        string text = string.IsNullOrEmpty(definition.Text) ? definition.Name : definition.Text;
        return (text ?? string.Empty).Replace("{0}", entry.Value.ToString());
    }

    private void AddRow(string text, Color color)
    {
        var label = new Label
        {
            Text = text,
            ClipText = true,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", 24);
        label.AddThemeColorOverride("font_color", color);
        _rowBox.AddChild(label);
        _rows.Add(label);
    }

    private void ClearRows()
    {
        foreach (Node child in _rowBox.GetChildren())
        {
            _rowBox.RemoveChild(child);
            child.QueueFree();
        }

        _rows.Clear();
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
